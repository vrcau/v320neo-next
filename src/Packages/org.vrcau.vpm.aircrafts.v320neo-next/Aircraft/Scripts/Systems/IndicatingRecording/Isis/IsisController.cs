using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.Isis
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
        private const int ALT_HIGH_MIN_HUNDREDS = -20;
        private const int ALT_HIGH_MAX_HUNDREDS = 500;
        private const int MACH_MIN_HUNDREDTHS = 45;
        private const int MACH_MAX_HUNDREDTHS = 99;
        private const int QNH_MIN_HPA = 900;
        private const int QNH_MAX_HPA = 1099;

        private const float MACH_SHOW_THRESHOLD = 0.50f;
        private const float MACH_HIDE_THRESHOLD = 0.45f;

        private const float LOC_DEG_PER_DOT = 0.8f;
        private const float GS_DEG_PER_DOT = 0.4f;
        private const float LS_MAX_DOTS = 2.5f;
        private const float LS_PX_PER_DOT = 41.5f;
        private const float SLIP_MAX_PX = 20.0f;
        private const float ALT_LABEL_CLIP_Y = 146.0f;
        private const float ALT_BOX_MASK_MIN_Y = -42.0f;
        private const float ALT_BOX_MASK_MAX_Y = 22.0f;

        [Header("Data Source")]
        public IsisDataAdapter dataAdapter;

        [Header("Layer A — Shader Materials (unique per DU instance)")]
        public Material adiMaterial;
        public Material speedTapeMaterial;
        public Material altTapeMaterial;
        public Material altDrum20Material;

        [Header("3D Cockpit Screen Brightness (no Canvas rebuild)")]
        public Material screenMaterial;

        [Header("Layer B — Dirty-Checked Transforms")]
        public Transform rollIndexPivot;
        public Transform slipTrapezoid;
        public float slipBaseY = 125.5f;

        public Transform[] altLabelTransforms;
        public TextMeshProUGUI[] altLabelTexts;

        public GameObject lsLocGroup;
        public Transform lsLocDiamond;
        public GameObject lsGsGroup;
        public Transform lsGsDiamond;

        [Header("Layer C — Quantized / Event TMP & Flags")]
        public TextMeshProUGUI machText;
        public TextMeshProUGUI baroText;
        public TextMeshProUGUI altHighDigitsText;

        public GameObject flagAtt;
        public GameObject flagSpd;
        public GameObject flagAlt;
        public GameObject flagInit;
        public GameObject flagLoc;
        public GameObject flagGs;

        // Cached VRCShader property IDs (initialized once in EnsureInit)
        private bool _initialized;
        private int _idParams0;
        private int _idParams1;
        private int _idColor;

        // Pre-allocated lookup tables (instance fields; UdonSharp 1.x compliant)
        private string[] _altPadded3Table;
        private string[] _altHighDigitsTable;
        private string[] _machTable;
        private string[] _qnhTable;

        // Dirty-check sentinels
        private bool _hasLastState;
        private Vector4 _lastAdiParams0;
        private Vector4 _lastSpdParams0;
        private Vector4 _lastSpdParams1;
        private Vector4 _lastAltTapeParams0;
        private Vector4 _lastAltDrumParams0;

        private float _lastRollDeg;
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

        private bool _machVisible;
        private bool _lastMachActive;
        private int _lastMachIdx;

        private bool _lastBaroStd;
        private int _lastBaroQnhIdx;
        private bool _lastBaroActive;

        private int _lastAltHighIdx;
        private bool _lastAltHighNeg;
        private bool _lastAltHighActive;

        private bool _lastFlagAtt;
        private bool _lastFlagSpd;
        private bool _lastFlagAlt;
        private bool _lastFlagInit;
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

            _altPadded3Table = DisplayFormatCache.BuildPadded3Table(501);
            _altHighDigitsTable = DisplayFormatCache.BuildAltHighDigitsTable(ALT_HIGH_MIN_HUNDREDS, ALT_HIGH_MAX_HUNDREDS);
            _machTable = DisplayFormatCache.BuildMachTable(MACH_MIN_HUNDREDTHS, MACH_MAX_HUNDREDTHS);
            _qnhTable = DisplayFormatCache.BuildQnhTable(QNH_MIN_HPA, QNH_MAX_HPA);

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
            _lastAltHighNeg = false;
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

            // 1) Screen brightness on 3D cockpit material (intentionally does NOT mark RT dirty).
            float brt = dataAdapter.isPowered ? dataAdapter.brightness : 0f;
            if (screenMaterial != null && (force || Mathf.Abs(brt - _lastBrightness) > DIRTY_EPS))
            {
                _lastBrightness = brt;
                screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
            }

            bool init = dataAdapter.initializing;
            bool attValid = dataAdapter.attValid;
            bool spdValid = dataAdapter.spdValid;
            bool altValid = dataAdapter.altValid;
            bool lsOn = dataAdapter.lsActive;
            bool locValid = dataAdapter.locValid;
            bool gsValid = dataAdapter.gsValid;

            float pitchDeg = dataAdapter.pitchDeg;
            float rollDeg = dataAdapter.rollDeg;
            float slipNorm = dataAdapter.slipNorm;
            float iasKt = dataAdapter.iasKt;
            float mach = dataAdapter.mach;
            float altFt = dataAdapter.altFt;

            // 2) Layer A — ADI shader (_Params0: pitchDeg, rollRad, horizonThicknessPx, flags)
            float adiFlags = attValid ? 0f : 1f;
            Vector4 adiParams0 = new Vector4(pitchDeg, rollDeg * Mathf.Deg2Rad, 2.0f, adiFlags);
            if (adiMaterial != null && (force || (adiParams0 - _lastAdiParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAdiParams0 = adiParams0;
                adiMaterial.SetVector(_idParams0, adiParams0);
                rtDirty = true;
            }

            // 3) Layer A — Speed tape shader
            float clampedIas = Mathf.Clamp(iasKt, IsisTextureMetrics.SpdMinKt, IsisTextureMetrics.SpdMaxKt);
            float spdCenterV = IsisTextureMetrics.SpdUvAtMin + (clampedIas - IsisTextureMetrics.SpdMinKt) * IsisTextureMetrics.SpdUvPerKt;
            Vector4 spdParams0 = new Vector4(spdCenterV, IsisTextureMetrics.SpdVisibleSpanUv, 0.04f, 0.96f);
            float spdFlags = spdValid ? 0f : 1f;
            float spdUMin = (IsisTextureMetrics.SpdTexWidth - 101f) / IsisTextureMetrics.SpdTexWidth;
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

            // 4) Layer A — Altitude tape & 20 ft rolling drum shaders
            float tapePhaseV = Wrap01(altFt / IsisTextureMetrics.AltFeetPerRepeat);
            float drum20PhaseV = Wrap01(altFt / 100.0f);
            float altHundredFloor = Mathf.Floor(altFt / 100.0f);
            float rem100 = altFt - altHundredFloor * 100.0f;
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

            // 5) Layer B — Roll index & slip trapezoid
            if (rollIndexPivot != null)
            {
                if (force || rollIndexPivot.gameObject.activeSelf != attValid)
                {
                    rollIndexPivot.gameObject.SetActive(attValid);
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

            // 6) Layer B — 5 pooled 500 ft altitude labels (zero GC)
            if (altLabelTransforms != null && altLabelTexts != null)
            {
                int centerStep = Mathf.RoundToInt(altFt / 500.0f);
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
                    float labelY = (labelAltFt - altFt) * pxPerFt;
                    int labelHundreds = labelStep * 5;
                    bool inAltBox = labelY > ALT_BOX_MASK_MIN_Y && labelY < ALT_BOX_MASK_MAX_Y;
                    bool showLabel = altValid && !inAltBox && labelHundreds >= 0 && labelHundreds < _altPadded3Table.Length && Mathf.Abs(labelY) <= ALT_LABEL_CLIP_Y;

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

                    if (stepChanged || _lastAltLabelValueIdx[i] != labelHundreds)
                    {
                        _lastAltLabelValueIdx[i] = labelHundreds;
                        tmp.text = _altPadded3Table[labelHundreds];
                        rtDirty = true;
                    }
                }
            }

            // 7) Layer B — Landing System LOC / G/S scales & diamonds
            bool showLsScale = lsOn && !init && dataAdapter.isPowered;
            if (lsLocGroup != null && (force || _lastLocGroupActive != showLsScale))
            {
                _lastLocGroupActive = showLsScale;
                lsLocGroup.SetActive(showLsScale);
                rtDirty = true;
            }
            if (lsGsGroup != null && (force || _lastGsGroupActive != showLsScale))
            {
                _lastGsGroupActive = showLsScale;
                lsGsGroup.SetActive(showLsScale);
                rtDirty = true;
            }

            bool showLocDiamond = showLsScale && locValid;
            if (lsLocDiamond != null)
            {
                if (force || _lastLocDiamondActive != showLocDiamond)
                {
                    _lastLocDiamondActive = showLocDiamond;
                    lsLocDiamond.gameObject.SetActive(showLocDiamond);
                    rtDirty = true;
                }
                if (showLocDiamond)
                {
                    float locDots = Mathf.Clamp(dataAdapter.locDeg / LOC_DEG_PER_DOT, -LS_MAX_DOTS, LS_MAX_DOTS);
                    float locX = locDots * LS_PX_PER_DOT;
                    if (force || Mathf.Abs(locX - _lastLocX) > DIRTY_EPS)
                    {
                        _lastLocX = locX;
                        Vector3 lp = lsLocDiamond.localPosition;
                        lsLocDiamond.localPosition = new Vector3(locX, lp.y, lp.z);
                        rtDirty = true;
                    }
                }
            }

            bool showGsDiamond = showLsScale && gsValid;
            if (lsGsDiamond != null)
            {
                if (force || _lastGsDiamondActive != showGsDiamond)
                {
                    _lastGsDiamondActive = showGsDiamond;
                    lsGsDiamond.gameObject.SetActive(showGsDiamond);
                    rtDirty = true;
                }
                if (showGsDiamond)
                {
                    float gsDots = Mathf.Clamp(dataAdapter.gsDeg / GS_DEG_PER_DOT, -LS_MAX_DOTS, LS_MAX_DOTS);
                    float gsY = gsDots * LS_PX_PER_DOT;
                    if (force || Mathf.Abs(gsY - _lastGsY) > DIRTY_EPS)
                    {
                        _lastGsY = gsY;
                        Vector3 lp = lsGsDiamond.localPosition;
                        lsGsDiamond.localPosition = new Vector3(lp.x, gsY, lp.z);
                        rtDirty = true;
                    }
                }
            }

            // 8) Layer C — Mach readout with hysteresis (> 0.50 show, < 0.45 hide)
            if (mach > MACH_SHOW_THRESHOLD) _machVisible = true;
            else if (mach < MACH_HIDE_THRESHOLD) _machVisible = false;
            bool showMach = spdValid && _machVisible;
            if (machText != null)
            {
                if (force || _lastMachActive != showMach)
                {
                    _lastMachActive = showMach;
                    machText.gameObject.SetActive(showMach);
                    rtDirty = true;
                }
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

            // 9) Layer C — Baro readout ("STD" or QNH hPa)
            bool showBaro = altValid;
            if (baroText != null)
            {
                if (force || _lastBaroActive != showBaro)
                {
                    _lastBaroActive = showBaro;
                    baroText.gameObject.SetActive(showBaro);
                    rtDirty = true;
                }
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

            // 10) Layer C — Stepped altitude readout high digits (no leading zeros)
            if (altHighDigitsText != null)
            {
                if (force || _lastAltHighActive != altValid)
                {
                    _lastAltHighActive = altValid;
                    altHighDigitsText.gameObject.SetActive(altValid);
                    rtDirty = true;
                }
                if (altValid)
                {
                    int hundreds = Mathf.FloorToInt(altFt / 100.0f);
                    bool outNeg = hundreds < ALT_HIGH_MIN_HUNDREDS;
                    int clamped = Mathf.Clamp(hundreds, ALT_HIGH_MIN_HUNDREDS, ALT_HIGH_MAX_HUNDREDS);
                    int idx = clamped - ALT_HIGH_MIN_HUNDREDS;
                    if (force || outNeg != _lastAltHighNeg || idx != _lastAltHighIdx)
                    {
                        _lastAltHighNeg = outNeg;
                        _lastAltHighIdx = idx;
                        altHighDigitsText.text = outNeg ? "NEG" : _altHighDigitsTable[idx];
                        rtDirty = true;
                    }
                }
            }

            // 11) Layer C — Warning / Init flags (SetActiveIfChanged)
            bool showInit = dataAdapter.isPowered && init;
            bool showAttFlag = dataAdapter.isPowered && !init && !attValid;
            bool showSpdFlag = dataAdapter.isPowered && !init && !spdValid;
            bool showAltFlag = dataAdapter.isPowered && !init && !altValid;
            bool showLocFlag = showLsScale && !locValid;
            bool showGsFlag = showLsScale && !gsValid;

            if (SetActiveIfChanged(flagInit, ref _lastFlagInit, showInit, force)) rtDirty = true;
            if (SetActiveIfChanged(flagAtt, ref _lastFlagAtt, showAttFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagSpd, ref _lastFlagSpd, showSpdFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagAlt, ref _lastFlagAlt, showAltFlag, force)) rtDirty = true;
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
    }
}
