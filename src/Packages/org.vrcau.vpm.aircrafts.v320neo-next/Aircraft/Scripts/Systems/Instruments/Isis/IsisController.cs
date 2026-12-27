using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    /// <summary>
    /// Modern ISIS display unit controller driven by <see cref="DisplayRenderScheduler"/>.
    /// Zero per-frame GC allocations, cached VRCShader property IDs, Vector4 packing, and dirty checking.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class IsisController : AbstractDisplayUnit
    {
        private const float DIRTY_EPS = 0.001f;
        private const float VEC_DIRTY_EPS_SQ = 1e-6f;

        private const int ALT_LABEL_COUNT = 5;
        private const float ALT_MIN_FT = -2000.0f;
        private const float ALT_MAX_FT = 50000.0f;
        private const int ALT_MIN_STEP = -4;     // -2000 ft
        private const int ALT_MAX_STEP = 100;    // 50000 ft
        private const int ALT_HIGH_MAX_HUNDREDS = 500;
        private const int MACH_MIN_HUNDREDTHS = 45;
        private const int MACH_MAX_HUNDREDTHS = 99;
        private const int QNH_MIN_HPA = 900;
        private const int QNH_MAX_HPA = 1099;
        private const int INIT_MAX_SEC = 90;
        private const int ATT_RESET_MAX_SEC = 10;

        private const float MACH_SHOW_THRESHOLD = 0.50f;
        private const float MACH_HIDE_THRESHOLD = 0.45f;

        private const float LOC_DEG_PER_DOT = 0.8f;
        private const float GS_DEG_PER_DOT = 0.4f;
        private const float LS_HALF_THRESHOLD_DOTS = 2.0f;
        private const float LS_PEG_DOTS = 2.05f;
        private const float LS_PX_PER_DOT = 41.5f;
        private const float SLIP_MAX_PX = 20.0f;
        private const float ALT_LABEL_CLIP_Y = 144.0f;
        private const float ALT_BOX_MASK_MIN_Y = -50.0f;
        private const float ALT_BOX_MASK_MAX_Y = 30.0f;

        [Header("Data Source")]
        public IsisDataAdapter dataAdapter;

        [Header("Layer A — Shader Materials (unique per DU instance)")]
        public Material adiMaterial;
        public Material speedTapeMaterial;
        public Material altTapeMaterial;
        public Material altDrum20Material;

        [Header("3D Cockpit Screen Brightness (no Canvas rebuild)")]
        public Material screenMaterial;

        [Header("Gated Static Symbol Groups")]
        public GameObject attStaticGroup;
        public GameObject spdStaticGroup;
        public GameObject altStaticGroup;

        [Header("Layer B — Dirty-Checked Transforms")]
        public Transform rollIndexPivot;
        public Transform slipTrapezoid;
        public float slipBaseY = 121.0f;

        public Transform[] altLabelTransforms;
        public TextMeshProUGUI[] altLabelTexts;

        public GameObject lsLocGroup;
        public Transform lsLocDiamond;
        public GameObject lsLocDiamondFull;
        public GameObject lsLocDiamondHalf;

        public GameObject lsGsGroup;
        public Transform lsGsDiamond;
        public GameObject lsGsDiamondFull;
        public GameObject lsGsDiamondHalf;

        [Header("Layer C — Quantized / Event TMP, Init & Flags")]
        public TextMeshProUGUI machText;
        public TextMeshProUGUI baroText;
        public TextMeshProUGUI altHighDigitsText;
        public GameObject altNegBadge;

        public GameObject initGroup;
        public TextMeshProUGUI initTimerText;

        public GameObject flagAttReset;
        public TextMeshProUGUI attResetText;

        public GameObject flagAtt;
        public GameObject flagSpd;
        public GameObject flagAlt;
        public GameObject flagMach;
        public GameObject flagLoc;
        public GameObject flagGs;

        // Cached VRCShader property IDs (initialized once in EnsureInit)
        private bool _initialized;
        private int _idParams0;
        private int _idParams1;
        private int _idColor;

        // Pre-allocated lookup tables (instance fields; UdonSharp 1.x compliant)
        private string[] _altPadded3Table;
        private string[] _absHundredsTable;
        private string[] _machTable;
        private string[] _qnhTable;
        private string[] _initTimerTable;
        private string[] _attResetTable;

        // Dirty-check sentinels
        private bool _hasLastState;
        private Vector4 _lastAdiParams0;
        private Vector4 _lastSpdParams0;
        private Vector4 _lastSpdParams1;
        private Vector4 _lastAltTapeParams0;
        private Vector4 _lastAltDrumParams0;

        private bool _lastAttStaticActive;
        private bool _lastSpdStaticActive;
        private bool _lastAltStaticActive;

        private float _lastRollDeg;
        private bool _lastRollPivotActive;
        private float _lastSlipX;
        private int _lastAltCenterStep;
        private float[] _lastAltLabelY;
        private bool[] _lastAltLabelActive;
        private int[] _lastAltLabelValueIdx;

        private float _lastLocX;
        private float _lastGsY;
        private bool _lastLocGroupActive;
        private bool _lastGsGroupActive;
        private bool _lastLocDiamondActive;
        private bool _lastGsDiamondActive;
        private bool _lastLocHalf;
        private bool _lastLocPegPositive;
        private bool _lastGsHalf;
        private bool _lastGsPegPositive;

        private bool _machVisible;
        private bool _lastMachActive;
        private int _lastMachIdx;

        private bool _lastBaroStd;
        private int _lastBaroQnhIdx;
        private bool _lastBaroActive;

        private int _lastAltHighIdx;
        private bool _lastAltHighActive;
        private bool _lastAltNegActive;

        private bool _lastInitActive;
        private int _lastInitSec;

        private bool _lastAttResetActive;
        private int _lastAttResetSec;

        private bool _lastFlagAtt;
        private bool _lastFlagSpd;
        private bool _lastFlagAlt;
        private bool _lastFlagMach;
        private bool _lastFlagLoc;
        private bool _lastFlagGs;

        private float _lastBrightness;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            _idParams0 = VRCShader.PropertyToID("_Params0");
            _idParams1 = VRCShader.PropertyToID("_Params1");
            _idColor = VRCShader.PropertyToID("_Color");

            _altPadded3Table = BuildPadded3Table(501);
            _absHundredsTable = BuildAbsHundredsTable(ALT_HIGH_MAX_HUNDREDS);
            _machTable = BuildMachTable(MACH_MIN_HUNDREDTHS, MACH_MAX_HUNDREDTHS);
            _qnhTable = BuildQnhTable(QNH_MIN_HPA, QNH_MAX_HPA);
            _initTimerTable = BuildInitTimerTable(INIT_MAX_SEC);
            _attResetTable = BuildAttResetTable(ATT_RESET_MAX_SEC);

            _lastAltLabelY = new float[ALT_LABEL_COUNT];
            _lastAltLabelActive = new bool[ALT_LABEL_COUNT];
            _lastAltLabelValueIdx = new int[ALT_LABEL_COUNT];

            ResetDirtySentinels();
        }

        private void ResetDirtySentinels()
        {
            _hasLastState = false;
            _lastRollDeg = float.NaN;
            _lastSlipX = float.NaN;
            _lastAltCenterStep = int.MinValue;
            _lastLocX = float.NaN;
            _lastGsY = float.NaN;
            _lastMachIdx = int.MinValue;
            _lastBaroQnhIdx = int.MinValue;
            _lastAltHighIdx = int.MinValue;
            _lastInitSec = int.MinValue;
            _lastAttResetSec = int.MinValue;
            _lastBrightness = float.NaN;

            if (_lastAltLabelY != null)
            {
                for (int i = 0; i < _lastAltLabelY.Length; i++)
                {
                    _lastAltLabelY[i] = float.NaN;
                    _lastAltLabelValueIdx[i] = int.MinValue;
                }
            }
        }

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, nameof(_OnIsisBusStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled, nameof(_OnIsisBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa, nameof(_OnIsisBusStateChanged));
        }

        public void _OnIsisBusStateChanged()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_TickDisplay(0f))
            {
                _NotifyDirty();
            }
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            HandleRespawn();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            HandleRespawn();
        }

        private void HandleRespawn()
        {
            _machVisible = false;
            _ForceRefresh();
            _NotifyDirty();
        }

        public override void _ForceRefresh()
        {
            EnsureInit();
            ResetDirtySentinels();
        }

        public override bool _TickDisplay(float elapsed)
        {
            EnsureInit();
            if (dataAdapter == null) return false;

            dataAdapter._Sample(elapsed);

            bool force = !_hasLastState;
            bool rtDirty = false;

            bool powered = dataAdapter.powered;
            bool init = powered && dataAdapter.initializing;
            bool attResetting = powered && !init && dataAdapter.attResetting;
            bool attValid = powered && !init && !attResetting && dataAdapter.attValid;
            bool spdValid = powered && !init && dataAdapter.spdValid;
            bool altValid = powered && !init && dataAdapter.altValid;
            bool machValid = spdValid && dataAdapter.machValid;
            bool lsOn = powered && !init && dataAdapter.lsActive;
            bool locValid = lsOn && dataAdapter.locValid;
            bool gsValid = lsOn && dataAdapter.gsValid;

            // 1) Screen brightness on 3D cockpit material (intentionally does NOT mark RT dirty).
            float brt = powered ? dataAdapter.brightness : 0f;
            if (screenMaterial != null && (force || Mathf.Abs(brt - _lastBrightness) > DIRTY_EPS))
            {
                _lastBrightness = brt;
                screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
            }

            float pitchDeg = dataAdapter.pitchDeg;
            float rollDeg = dataAdapter.rollDeg;
            float slipNorm = dataAdapter.slipNorm;
            float iasKt = dataAdapter.iasKt;
            float mach = dataAdapter.mach;
            float clampedAlt = Mathf.Clamp(dataAdapter.altFt, ALT_MIN_FT, ALT_MAX_FT);

            // 2) Gated static symbol groups
            if (SetActiveIfChanged(attStaticGroup, ref _lastAttStaticActive, attValid, force)) rtDirty = true;
            if (SetActiveIfChanged(spdStaticGroup, ref _lastSpdStaticActive, spdValid, force)) rtDirty = true;
            if (SetActiveIfChanged(altStaticGroup, ref _lastAltStaticActive, altValid, force)) rtDirty = true;

            // 3) Layer A — ADI shader (_Params0: pitchDeg, rollRad, horizonThicknessPx, flags)
            float adiFlags = attValid ? 0f : 1f;
            Vector4 adiParams0 = new Vector4(pitchDeg, rollDeg * Mathf.Deg2Rad, 2.0f, adiFlags);
            if (adiMaterial != null && (force || (adiParams0 - _lastAdiParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAdiParams0 = adiParams0;
                adiMaterial.SetVector(_idParams0, adiParams0);
                rtDirty = true;
            }

            // 4) Layer A — Speed tape shader
            float clampedIas = Mathf.Clamp(iasKt, IsisTextureMetrics.SpdMinKt, IsisTextureMetrics.SpdMaxKt);
            float spdCenterV = IsisTextureMetrics.SpdUvAtMin + (clampedIas - IsisTextureMetrics.SpdMinKt) * IsisTextureMetrics.SpdUvPerKt;
            Vector4 spdParams0 = new Vector4(spdCenterV, IsisTextureMetrics.SpdVisibleSpanUv, 0.04f, 0.96f);
            float spdFlags = spdValid ? 0f : 1f;
            float spdUMin = (IsisTextureMetrics.SpdTexWidth - (float)IsisTextureMetrics.SpdVisibleWidthPx) / IsisTextureMetrics.SpdTexWidth;
            float spdHalfTexelU = 0.5f / IsisTextureMetrics.SpdTexWidth;
            Vector4 spdParams1 = new Vector4(spdUMin, 1.0f, spdHalfTexelU, spdFlags);
            if (speedTapeMaterial != null)
            {
                if (force || (spdParams0 - _lastSpdParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ)
                {
                    _lastSpdParams0 = spdParams0;
                    speedTapeMaterial.SetVector(_idParams0, spdParams0);
                    rtDirty = true;
                }
                if (force || (spdParams1 - _lastSpdParams1).sqrMagnitude > VEC_DIRTY_EPS_SQ)
                {
                    _lastSpdParams1 = spdParams1;
                    speedTapeMaterial.SetVector(_idParams1, spdParams1);
                    rtDirty = true;
                }
            }

            // 5) Layer A — Altitude tape & 20 ft rolling drum shaders
            // At negative altitude, keep tape ticks aligned to true signed altitude while drum20 rolls unsigned magnitude.
            bool isNegAlt = clampedAlt < -0.5f;
            float absAlt = Mathf.Abs(clampedAlt);
            float tapePhaseV = Wrap01(clampedAlt / IsisTextureMetrics.AltFeetPerRepeat);
            float drum20PhaseV = Wrap01(absAlt / 100.0f);
            float altHundredFloor = Mathf.Floor(absAlt / 100.0f);
            float rem100 = absAlt - altHundredFloor * 100.0f;
            float carry100 = Mathf.Clamp01((rem100 - 80.0f) / 20.0f);
            float drum100PhaseV = Wrap01((altHundredFloor + carry100) / 10.0f);

            float tapeMode = altValid ? 1.0f : 0.0f;
            Vector4 altTapeParams0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, tapeMode);
            if (altTapeMaterial != null && (force || (altTapeParams0 - _lastAltTapeParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAltTapeParams0 = altTapeParams0;
                altTapeMaterial.SetVector(_idParams0, altTapeParams0);
                rtDirty = true;
            }

            float drumMode = altValid ? 2.0f : 0.0f;
            Vector4 altDrumParams0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, drumMode);
            if (altDrum20Material != null && (force || (altDrumParams0 - _lastAltDrumParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAltDrumParams0 = altDrumParams0;
                altDrum20Material.SetVector(_idParams0, altDrumParams0);
                rtDirty = true;
            }

            // 6) Layer B — Roll index & slip trapezoid
            if (rollIndexPivot != null)
            {
                if (SetActiveIfChanged(rollIndexPivot.gameObject, ref _lastRollPivotActive, attValid, force))
                {
                    rtDirty = true;
                }
                if (attValid && (force || Mathf.Abs(rollDeg - _lastRollDeg) > DIRTY_EPS))
                {
                    _lastRollDeg = rollDeg;
                    rollIndexPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg);
                    rtDirty = true;
                }
            }

            if (slipTrapezoid != null && attValid)
            {
                float slipX = Mathf.Clamp(slipNorm, -1f, 1f) * SLIP_MAX_PX;
                if (force || Mathf.Abs(slipX - _lastSlipX) > DIRTY_EPS)
                {
                    _lastSlipX = slipX;
                    slipTrapezoid.localPosition = new Vector3(slipX, slipBaseY, 0f);
                    rtDirty = true;
                }
            }

            // 7) Layer B — 5 pooled 500 ft altitude labels (symmetric magnitude below zero, zero GC)
            if (altLabelTransforms != null && altLabelTexts != null)
            {
                int centerStep = Mathf.RoundToInt(clampedAlt / 500.0f);
                bool stepChanged = force || centerStep != _lastAltCenterStep;
                if (stepChanged) _lastAltCenterStep = centerStep;

                float pxPerFt = IsisTextureMetrics.AltPxPer100Ft * 0.01f;
                int count = altLabelTransforms.Length;
                if (count > ALT_LABEL_COUNT) count = ALT_LABEL_COUNT;
                if (altLabelTexts.Length < count) count = altLabelTexts.Length;

                for (int i = 0; i < count; i++)
                {
                    Transform tf = altLabelTransforms[i];
                    TextMeshProUGUI tmp = altLabelTexts[i];
                    if (tf == null || tmp == null) continue;

                    int labelStep = centerStep + (i - 2);
                    float labelAltFt = labelStep * 500.0f;
                    float labelY = (labelAltFt - clampedAlt) * pxPerFt;
                    int labelHundredsAbs = Mathf.Abs(labelStep * 5);
                    bool inRange = labelStep >= ALT_MIN_STEP && labelStep <= ALT_MAX_STEP && labelHundredsAbs < _altPadded3Table.Length;
                    bool inAltBox = labelY > ALT_BOX_MASK_MIN_Y && labelY < ALT_BOX_MASK_MAX_Y;
                    bool showLabel = altValid && inRange && !inAltBox && Mathf.Abs(labelY) <= ALT_LABEL_CLIP_Y;

                    if (force || _lastAltLabelActive[i] != showLabel)
                    {
                        _lastAltLabelActive[i] = showLabel;
                        tf.gameObject.SetActive(showLabel);
                        rtDirty = true;
                    }

                    if (!showLabel) continue;

                    if (force || Mathf.Abs(labelY - _lastAltLabelY[i]) > DIRTY_EPS)
                    {
                        _lastAltLabelY[i] = labelY;
                        Vector3 lp = tf.localPosition;
                        tf.localPosition = new Vector3(lp.x, labelY, lp.z);
                        rtDirty = true;
                    }

                    if (stepChanged || _lastAltLabelValueIdx[i] != labelHundredsAbs)
                    {
                        _lastAltLabelValueIdx[i] = labelHundredsAbs;
                        tmp.text = _altPadded3Table[labelHundredsAbs];
                        rtDirty = true;
                    }
                }
            }

            // 8) Layer B — Landing System LOC / G/S scales & full/half diamonds
            if (SetActiveIfChanged(lsLocGroup, ref _lastLocGroupActive, lsOn, force)) rtDirty = true;
            if (SetActiveIfChanged(lsGsGroup, ref _lastGsGroupActive, lsOn, force)) rtDirty = true;

            if (lsLocDiamond != null)
            {
                if (SetActiveIfChanged(lsLocDiamond.gameObject, ref _lastLocDiamondActive, locValid, force)) rtDirty = true;
                if (locValid)
                {
                    float rawDots = dataAdapter.locDeg / LOC_DEG_PER_DOT;
                    bool isHalf = Mathf.Abs(rawDots) > LS_HALF_THRESHOLD_DOTS;
                    bool pegPos = rawDots >= 0f;
                    float locX = isHalf ? (pegPos ? LS_PEG_DOTS : -LS_PEG_DOTS) * LS_PX_PER_DOT : rawDots * LS_PX_PER_DOT;

                    if (force || isHalf != _lastLocHalf || pegPos != _lastLocPegPositive)
                    {
                        _lastLocHalf = isHalf;
                        _lastLocPegPositive = pegPos;
                        if (lsLocDiamondFull != null) lsLocDiamondFull.SetActive(!isHalf);
                        if (lsLocDiamondHalf != null)
                        {
                            lsLocDiamondHalf.SetActive(isHalf);
                            lsLocDiamondHalf.transform.localRotation = Quaternion.Euler(0f, 0f, pegPos ? 0f : 180f);
                        }
                        rtDirty = true;
                    }

                    if (force || Mathf.Abs(locX - _lastLocX) > DIRTY_EPS)
                    {
                        _lastLocX = locX;
                        Vector3 lp = lsLocDiamond.localPosition;
                        lsLocDiamond.localPosition = new Vector3(locX, lp.y, lp.z);
                        rtDirty = true;
                    }
                }
            }

            if (lsGsDiamond != null)
            {
                if (SetActiveIfChanged(lsGsDiamond.gameObject, ref _lastGsDiamondActive, gsValid, force)) rtDirty = true;
                if (gsValid)
                {
                    float rawDots = dataAdapter.gsDeg / GS_DEG_PER_DOT;
                    bool isHalf = Mathf.Abs(rawDots) > LS_HALF_THRESHOLD_DOTS;
                    bool pegPos = rawDots >= 0f;
                    float gsY = isHalf ? (pegPos ? LS_PEG_DOTS : -LS_PEG_DOTS) * LS_PX_PER_DOT : rawDots * LS_PX_PER_DOT;

                    if (force || isHalf != _lastGsHalf || pegPos != _lastGsPegPositive)
                    {
                        _lastGsHalf = isHalf;
                        _lastGsPegPositive = pegPos;
                        if (lsGsDiamondFull != null) lsGsDiamondFull.SetActive(!isHalf);
                        if (lsGsDiamondHalf != null)
                        {
                            lsGsDiamondHalf.SetActive(isHalf);
                            lsGsDiamondHalf.transform.localRotation = Quaternion.Euler(0f, 0f, pegPos ? 90f : -90f);
                        }
                        rtDirty = true;
                    }

                    if (force || Mathf.Abs(gsY - _lastGsY) > DIRTY_EPS)
                    {
                        _lastGsY = gsY;
                        Vector3 lp = lsGsDiamond.localPosition;
                        lsGsDiamond.localPosition = new Vector3(lp.x, gsY, lp.z);
                        rtDirty = true;
                    }
                }
            }

            // 9) Layer C — Mach readout with hysteresis (> 0.50 show, < 0.45 hide)
            if (mach > MACH_SHOW_THRESHOLD) _machVisible = true;
            else if (mach < MACH_HIDE_THRESHOLD) _machVisible = false;
            bool showMach = machValid && _machVisible;
            if (machText != null)
            {
                if (SetActiveIfChanged(machText.gameObject, ref _lastMachActive, showMach, force)) rtDirty = true;
                if (showMach)
                {
                    int machH = Mathf.Clamp(Mathf.RoundToInt(mach * 100f), MACH_MIN_HUNDREDTHS, MACH_MAX_HUNDREDTHS);
                    int idx = machH - MACH_MIN_HUNDREDTHS;
                    if (force || idx != _lastMachIdx)
                    {
                        _lastMachIdx = idx;
                        machText.text = _machTable[idx];
                        rtDirty = true;
                    }
                }
            }

            // 10) Layer C — Baro readout (visible during valid alt OR INIT, hidden on cold dark / ALT fail)
            bool showBaro = powered && (altValid || init);
            if (baroText != null)
            {
                if (SetActiveIfChanged(baroText.gameObject, ref _lastBaroActive, showBaro, force)) rtDirty = true;
                if (showBaro)
                {
                    bool isStd = dataAdapter.stdBaroActive;
                    int qnhIdx = Mathf.Clamp(dataAdapter.activeQnhHpa, QNH_MIN_HPA, QNH_MAX_HPA) - QNH_MIN_HPA;
                    if (force || isStd != _lastBaroStd || (!isStd && qnhIdx != _lastBaroQnhIdx))
                    {
                        _lastBaroStd = isStd;
                        _lastBaroQnhIdx = qnhIdx;
                        baroText.text = isStd ? "STD" : _qnhTable[qnhIdx];
                        rtDirty = true;
                    }
                }
            }

            // 11) Layer C — Stepped altitude readout high digits (unsigned magnitude, no leading zeros) + NEG badge
            if (altHighDigitsText != null)
            {
                if (SetActiveIfChanged(altHighDigitsText.gameObject, ref _lastAltHighActive, altValid, force)) rtDirty = true;
                if (altValid)
                {
                    int absHundreds = Mathf.Clamp(Mathf.FloorToInt(absAlt / 100.0f), 0, ALT_HIGH_MAX_HUNDREDS);
                    if (force || absHundreds != _lastAltHighIdx)
                    {
                        _lastAltHighIdx = absHundreds;
                        altHighDigitsText.text = _absHundredsTable[absHundreds];
                        rtDirty = true;
                    }
                }
            }
            if (SetActiveIfChanged(altNegBadge, ref _lastAltNegActive, altValid && isNegAlt, force)) rtDirty = true;

            // 12) Layer C — INIT screen & countdown timer
            if (SetActiveIfChanged(initGroup, ref _lastInitActive, init, force)) rtDirty = true;
            if (init && initTimerText != null)
            {
                int sec = Mathf.Clamp(dataAdapter.initSecondsCeil, 0, INIT_MAX_SEC);
                if (force || sec != _lastInitSec)
                {
                    _lastInitSec = sec;
                    initTimerText.text = _initTimerTable[sec];
                    rtDirty = true;
                }
            }

            // 13) Layer C — ATT RST countdown banner (10s..0s)
            if (SetActiveIfChanged(flagAttReset, ref _lastAttResetActive, attResetting, force)) rtDirty = true;
            if (attResetting && attResetText != null)
            {
                int sec = Mathf.Clamp(dataAdapter.attResetSecondsCeil, 0, ATT_RESET_MAX_SEC);
                if (force || sec != _lastAttResetSec)
                {
                    _lastAttResetSec = sec;
                    attResetText.text = _attResetTable[sec];
                    rtDirty = true;
                }
            }

            // 14) Layer C — Warning flags (all suppressed when unpowered or during INIT)
            bool showAttFlag = powered && !init && !attResetting && !attValid;
            bool showSpdFlag = powered && !init && !spdValid;
            bool showAltFlag = powered && !init && !altValid;
            bool showMachFlag = powered && !init && spdValid && !machValid;
            bool showLocFlag = lsOn && !locValid;
            bool showGsFlag = lsOn && !gsValid;

            if (SetActiveIfChanged(flagAtt, ref _lastFlagAtt, showAttFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagSpd, ref _lastFlagSpd, showSpdFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagAlt, ref _lastFlagAlt, showAltFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagMach, ref _lastFlagMach, showMachFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagLoc, ref _lastFlagLoc, showLocFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagGs, ref _lastFlagGs, showGsFlag, force)) rtDirty = true;

            _hasLastState = true;
            return rtDirty;
        }

        private static bool SetActiveIfChanged(GameObject go, ref bool cache, bool value, bool force)
        {
            if (go == null) return false;
            if (!force && cache == value) return false;
            cache = value;
            go.SetActive(value);
            return true;
        }

        private static float Wrap01(float value)
        {
            return value - Mathf.Floor(value);
        }

        #region Format Lookup Tables

        private static string[] BuildPadded3Table(int count)
        {
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "00" + i.ToString();
                else if (i < 100) table[i] = "0" + i.ToString();
                else table[i] = i.ToString();
            }
            return table;
        }

        private static string[] BuildMachTable(int minHundredths, int maxHundredths)
        {
            int count = maxHundredths - minHundredths + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minHundredths + i;
                if (v < 0) v = 0;
                if (v < 10) table[i] = ".0" + v.ToString();
                else if (v < 100) table[i] = "." + v.ToString();
                else
                {
                    int whole = v / 100;
                    int frac = v - whole * 100;
                    table[i] = frac < 10
                        ? whole.ToString() + ".0" + frac.ToString()
                        : whole.ToString() + "." + frac.ToString();
                }
            }
            return table;
        }

        private static string[] BuildQnhTable(int minHpa, int maxHpa)
        {
            int count = maxHpa - minHpa + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minHpa + i;
                table[i] = v.ToString();
            }
            return table;
        }

        private static string[] BuildAbsHundredsTable(int maxHundreds)
        {
            int count = maxHundreds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                table[i] = i.ToString();
            }
            return table;
        }

        private static string[] BuildInitTimerTable(int maxSeconds)
        {
            int count = maxSeconds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "INIT   " + i.ToString() + "s";
                else if (i < 100) table[i] = "INIT  " + i.ToString() + "s";
                else table[i] = "INIT " + i.ToString() + "s";
            }
            return table;
        }

        private static string[] BuildAttResetTable(int maxSeconds)
        {
            int count = maxSeconds + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "ATT  " + i.ToString() + "s";
                else table[i] = "ATT " + i.ToString() + "s";
            }
            return table;
        }

        #endregion
    }
}
