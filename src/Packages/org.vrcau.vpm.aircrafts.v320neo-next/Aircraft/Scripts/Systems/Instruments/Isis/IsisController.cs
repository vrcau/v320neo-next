using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Isis
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class IsisController : AbstractDisplayUnit
    {
        private const float DIRTY_EPS = 0.001f;
        private const float VEC_DIRTY_EPS_SQ = 1e-6f;
        private const float INVALID_FLOAT = -1e9f;

        private const int ALT_LABEL_COUNT = 5;
        private const float ALT_MIN_FT = -2000.0f;
        private const float ALT_MAX_FT = 50000.0f;
        private const int ALT_MIN_STEP = -4;
        private const int ALT_MAX_STEP = 100;
        private const int ALT_HIGH_MAX_HUNDREDS = 500;
        private const int METRIC_MIN_STEP = -61;
        private const int METRIC_MAX_STEP = 1600;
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
        private const float BUG_TAPE_CLIP_Y = 156.0f;
        private const float ALT_BUG_MATCH_FT = 100.0f;

        [Header("Data Source")]
        public IsisDataAdapter dataAdapter;

        [Header("Layer A — Shader Materials (unique per DU instance)")]
        public Material adiMaterial;
        public Material speedTapeMaterial;
        public Material altTapeMaterial;
        public Material altDrum20Material;

        [Header("3D Cockpit Screen Brightness (no Canvas rebuild)")]
        public Material screenMaterial;
        public MeshRenderer screenRenderer;
        public int screenMaterialIndex = -1;
        [ColorUsage(false, true)] public Color screenBaseEmissionColor = new Color(1.977f, 1.977f, 1.977f, 1f);

        [Header("Gated Static Symbol Groups")]
        public GameObject attStaticGroup;
        public GameObject spdStaticGroup;
        public GameObject altStaticGroup;

        [Header("Alt Box Frame Color")]
        public GameObject altBoxFrameYellow;
        public GameObject altBoxFrameCyan;

        [Header("Layer B — Dirty-Checked Transforms")]
        public Transform rollIndexPivot;
        public Transform slipTrapezoid;
        public float slipBaseY = 121.0f;

        public Transform[] altLabelTransforms;
        public TextMeshProUGUI[] altLabelTexts;

        public Transform[] spdBugTransforms;
        public Transform[] altBugDashTransforms;
        public Transform[] altBugBoxTransforms;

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
        public GameObject metricAltBox;
        public TextMeshProUGUI metricAltValueText;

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

        [Header("BUGS Menu Page")]
        public GameObject bugsGroup;
        public GameObject[] bugsSpdBoxFrames;
        public TextMeshProUGUI[] bugsSpdValueTexts;
        public GameObject[] bugsSpdOffLabels;
        public GameObject[] bugsAltBoxFrames;
        public TextMeshProUGUI[] bugsAltValueTexts;
        public GameObject[] bugsAltOffLabels;

        private bool _initialized;
        private int _idParams0;
        private int _idParams1;
        private int _idColor;
        private int _idEmissionColor;
        private MaterialPropertyBlock _screenMpb;

        private string[] _altPadded3Table;
        private string[] _spdBugTable;
        private string[] _altBugTable;
        private string[] _absHundredsTable;
        private string[] _metricAltTable;
        private string[] _machTable;
        private string[] _qnhTable;
        private string[] _initTimerTable;
        private string[] _attResetTable;

        private bool _hasLastState;
        private Vector4 _lastAdiParams0;
        private Vector4 _lastSpdParams0;
        private Vector4 _lastSpdParams1;
        private Vector4 _lastAltTapeParams0;
        private Vector4 _lastAltDrumParams0;

        private bool _lastAttStaticActive;
        private bool _lastSpdStaticActive;
        private bool _lastAltStaticActive;
        private bool _lastAltBoxYellowActive;
        private bool _lastAltBoxCyanActive;

        private float _lastRollDeg;
        private bool _lastRollPivotActive;
        private float _lastSlipX;
        private int _lastAltCenterStep;
        private float[] _lastAltLabelY;
        private bool[] _lastAltLabelActive;
        private int[] _lastAltLabelValueIdx;

        private bool[] _lastSpdBugActive;
        private float[] _lastSpdBugY;
        private bool[] _lastAltBugDashActive;
        private float[] _lastAltBugDashY;
        private bool[] _lastAltBugBoxActive;
        private float[] _lastAltBugBoxY;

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
        private bool _lastMetricAltActive;
        private int _lastMetricAltIdx;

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

        private bool _lastBugsGroupActive;
        private bool[] _lastBugsSpdBoxActive;
        private bool[] _lastBugsSpdOffActive;
        private int[] _lastBugsSpdValIdx;
        private bool[] _lastBugsAltBoxActive;
        private bool[] _lastBugsAltOffActive;
        private int[] _lastBugsAltValIdx;

        private float _lastBrightness;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            _idParams0 = VRCShader.PropertyToID("_Params0");
            _idParams1 = VRCShader.PropertyToID("_Params1");
            _idColor = VRCShader.PropertyToID("_Color");
            _idEmissionColor = VRCShader.PropertyToID("_EmissionColor");
            _screenMpb = new MaterialPropertyBlock();

            _altPadded3Table = BuildPadded3Table(501);
            _spdBugTable = BuildPadded3Table(IsisDataAdapter.SPD_BUG_MAX_KT + 1);
            _altBugTable = BuildAltBug5Table(IsisDataAdapter.ALT_BUG_MAX_HUNDREDS + 1);
            _absHundredsTable = BuildAbsHundredsTable(ALT_HIGH_MAX_HUNDREDS);
            _metricAltTable = BuildMetricValueTable(METRIC_MIN_STEP, METRIC_MAX_STEP);
            _machTable = BuildMachTable(MACH_MIN_HUNDREDTHS, MACH_MAX_HUNDREDTHS);
            _qnhTable = BuildQnhTable(QNH_MIN_HPA, QNH_MAX_HPA);
            _initTimerTable = BuildInitTimerTable(INIT_MAX_SEC);
            _attResetTable = BuildAttResetTable(ATT_RESET_MAX_SEC);

            _lastAltLabelY = new float[ALT_LABEL_COUNT];
            _lastAltLabelActive = new bool[ALT_LABEL_COUNT];
            _lastAltLabelValueIdx = new int[ALT_LABEL_COUNT];

            _lastSpdBugActive = new bool[IsisDataAdapter.SPD_BUG_COUNT];
            _lastSpdBugY = new float[IsisDataAdapter.SPD_BUG_COUNT];
            _lastAltBugDashActive = new bool[IsisDataAdapter.ALT_BUG_COUNT];
            _lastAltBugDashY = new float[IsisDataAdapter.ALT_BUG_COUNT];
            _lastAltBugBoxActive = new bool[IsisDataAdapter.ALT_BUG_COUNT];
            _lastAltBugBoxY = new float[IsisDataAdapter.ALT_BUG_COUNT];

            _lastBugsSpdBoxActive = new bool[IsisDataAdapter.SPD_BUG_COUNT];
            _lastBugsSpdOffActive = new bool[IsisDataAdapter.SPD_BUG_COUNT];
            _lastBugsSpdValIdx = new int[IsisDataAdapter.SPD_BUG_COUNT];
            _lastBugsAltBoxActive = new bool[IsisDataAdapter.ALT_BUG_COUNT];
            _lastBugsAltOffActive = new bool[IsisDataAdapter.ALT_BUG_COUNT];
            _lastBugsAltValIdx = new int[IsisDataAdapter.ALT_BUG_COUNT];

            ResetDirtySentinels();
        }

        private void ResetDirtySentinels()
        {
            _hasLastState = false;
            _lastRollDeg = INVALID_FLOAT;
            _lastSlipX = INVALID_FLOAT;
            _lastAltCenterStep = int.MinValue;
            _lastLocX = INVALID_FLOAT;
            _lastGsY = INVALID_FLOAT;
            _lastMachIdx = int.MinValue;
            _lastBaroQnhIdx = int.MinValue;
            _lastAltHighIdx = int.MinValue;
            _lastMetricAltIdx = int.MinValue;
            _lastInitSec = int.MinValue;
            _lastAttResetSec = int.MinValue;
            _lastBrightness = INVALID_FLOAT;

            if (_lastAltLabelY != null)
            {
                for (int i = 0; i < _lastAltLabelY.Length; i++)
                {
                    _lastAltLabelY[i] = INVALID_FLOAT;
                    _lastAltLabelValueIdx[i] = int.MinValue;
                }
            }

            if (_lastSpdBugY != null)
            {
                for (int i = 0; i < _lastSpdBugY.Length; i++)
                {
                    _lastSpdBugY[i] = INVALID_FLOAT;
                    _lastBugsSpdValIdx[i] = int.MinValue;
                }
            }

            if (_lastAltBugDashY != null)
            {
                for (int i = 0; i < _lastAltBugDashY.Length; i++)
                {
                    _lastAltBugDashY[i] = INVALID_FLOAT;
                    _lastAltBugBoxY[i] = INVALID_FLOAT;
                    _lastBugsAltValIdx[i] = int.MinValue;
                }
            }
        }

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsStdBaro, nameof(_OnIsisBusStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_ISIS_Sync_IsLsEnabled, nameof(_OnIsisBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_BaroQnhHpa, nameof(_OnIsisBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs01, nameof(_OnIsisBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_SpdBugs23, nameof(_OnIsisBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ISIS_Sync_AltBugs01, nameof(_OnIsisBusStateChanged));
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
            bool bugsActive = powered && !init && dataAdapter.bugsPageActive;
            bool attResetting = powered && !init && !bugsActive && dataAdapter.attResetting;
            bool attValid = powered && !init && !bugsActive && !attResetting && dataAdapter.attValid;
            bool spdValid = powered && !init && !bugsActive && dataAdapter.spdValid;
            bool altValid = powered && !init && !bugsActive && dataAdapter.altValid;
            bool machValid = spdValid && dataAdapter.machValid;
            bool lsOn = powered && !init && !bugsActive && dataAdapter.lsActive;
            bool locValid = lsOn && dataAdapter.locValid;
            bool gsValid = lsOn && dataAdapter.gsValid;

            float brt = powered ? dataAdapter.brightness : 0f;
            if (force || Mathf.Abs(brt - _lastBrightness) > DIRTY_EPS)
            {
                _lastBrightness = brt;
                if (screenRenderer != null && screenMaterialIndex >= 0 && _screenMpb != null)
                {
                    _screenMpb.Clear();
                    _screenMpb.SetColor(_idEmissionColor, new Color(
                        screenBaseEmissionColor.r * brt,
                        screenBaseEmissionColor.g * brt,
                        screenBaseEmissionColor.b * brt,
                        1f));
                    screenRenderer.SetPropertyBlock(_screenMpb, screenMaterialIndex);
                }
                else if (screenMaterial != null)
                {
                    screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
                }
            }

            float pitchDeg = dataAdapter.pitchDeg;
            float rollDeg = dataAdapter.rollDeg;
            float slipNorm = dataAdapter.slipNorm;
            float iasKt = dataAdapter.iasKt;
            float mach = dataAdapter.mach;
            float clampedAlt = Mathf.Clamp(dataAdapter.altFt, ALT_MIN_FT, ALT_MAX_FT);

            if (SetActiveIfChanged(attStaticGroup, ref _lastAttStaticActive, attValid, force)) rtDirty = true;
            if (SetActiveIfChanged(spdStaticGroup, ref _lastSpdStaticActive, spdValid, force)) rtDirty = true;
            if (SetActiveIfChanged(altStaticGroup, ref _lastAltStaticActive, altValid, force)) rtDirty = true;

            float adiFlags = attValid ? 0f : 1f;
            Vector4 adiParams0 = new Vector4(pitchDeg, rollDeg * Mathf.Deg2Rad, 2.0f, adiFlags);
            if (adiMaterial != null && (force || (adiParams0 - _lastAdiParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAdiParams0 = adiParams0;
                adiMaterial.SetVector(_idParams0, adiParams0);
                rtDirty = true;
            }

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

            bool showBaro = powered && !bugsActive && (altValid || init);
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

            if (SetActiveIfChanged(metricAltBox, ref _lastMetricAltActive, altValid, force)) rtDirty = true;
            if (altValid && metricAltValueText != null)
            {
                int mStep = Mathf.Clamp(Mathf.RoundToInt(clampedAlt * 0.3048f / 10.0f), METRIC_MIN_STEP, METRIC_MAX_STEP);
                int mIdx = mStep - METRIC_MIN_STEP;
                if (force || mIdx != _lastMetricAltIdx)
                {
                    _lastMetricAltIdx = mIdx;
                    metricAltValueText.text = _metricAltTable[mIdx];
                    rtDirty = true;
                }
            }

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

            bool showAttFlag = powered && !init && !bugsActive && !attResetting && !attValid;
            bool showSpdFlag = powered && !init && !bugsActive && !spdValid;
            bool showAltFlag = powered && !init && !bugsActive && !altValid;
            bool showMachFlag = powered && !init && !bugsActive && spdValid && !machValid;
            bool showLocFlag = lsOn && !locValid;
            bool showGsFlag = lsOn && !gsValid;

            if (SetActiveIfChanged(flagAtt, ref _lastFlagAtt, showAttFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagSpd, ref _lastFlagSpd, showSpdFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagAlt, ref _lastFlagAlt, showAltFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagMach, ref _lastFlagMach, showMachFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagLoc, ref _lastFlagLoc, showLocFlag, force)) rtDirty = true;
            if (SetActiveIfChanged(flagGs, ref _lastFlagGs, showGsFlag, force)) rtDirty = true;

            bool[] spdEn = dataAdapter.spdBugEnabled;
            int[] spdKt = dataAdapter.spdBugKt;
            bool[] altEn = dataAdapter.altBugEnabled;
            int[] altH = dataAdapter.altBugHundreds;

            if (SetActiveIfChanged(bugsGroup, ref _lastBugsGroupActive, bugsActive, force)) rtDirty = true;

            if (bugsActive)
            {
                int selIdx = dataAdapter.bugsSelectedIndex;
                bool flashOn = dataAdapter.bugsFlashBoxVisible;

                for (int i = 0; i < IsisDataAdapter.SPD_BUG_COUNT; i++)
                {
                    bool en = spdEn != null && i < spdEn.Length && spdEn[i];
                    int kt = (spdKt != null && i < spdKt.Length) ? Mathf.Clamp(spdKt[i], 0, IsisDataAdapter.SPD_BUG_MAX_KT) : 0;
                    bool boxVisible = (selIdx != i) || flashOn;
                    bool offVisible = !en;

                    if (bugsSpdBoxFrames != null && i < bugsSpdBoxFrames.Length)
                    {
                        if (SetActiveIfChanged(bugsSpdBoxFrames[i], ref _lastBugsSpdBoxActive[i], boxVisible, force)) rtDirty = true;
                    }
                    if (bugsSpdOffLabels != null && i < bugsSpdOffLabels.Length)
                    {
                        if (SetActiveIfChanged(bugsSpdOffLabels[i], ref _lastBugsSpdOffActive[i], offVisible, force)) rtDirty = true;
                    }
                    if (bugsSpdValueTexts != null && i < bugsSpdValueTexts.Length && bugsSpdValueTexts[i] != null)
                    {
                        if (force || _lastBugsSpdValIdx[i] != kt)
                        {
                            _lastBugsSpdValIdx[i] = kt;
                            bugsSpdValueTexts[i].text = _spdBugTable[kt];
                            rtDirty = true;
                        }
                    }
                }

                for (int i = 0; i < IsisDataAdapter.ALT_BUG_COUNT; i++)
                {
                    int slotSelIdx = i == 0 ? 5 : 4;
                    bool en = altEn != null && i < altEn.Length && altEn[i];
                    int h = (altH != null && i < altH.Length) ? Mathf.Clamp(altH[i], IsisDataAdapter.ALT_BUG_MIN_HUNDREDS, IsisDataAdapter.ALT_BUG_MAX_HUNDREDS) : 0;
                    bool boxVisible = (selIdx != slotSelIdx) || flashOn;
                    bool offVisible = !en;

                    if (bugsAltBoxFrames != null && i < bugsAltBoxFrames.Length)
                    {
                        if (SetActiveIfChanged(bugsAltBoxFrames[i], ref _lastBugsAltBoxActive[i], boxVisible, force)) rtDirty = true;
                    }
                    if (bugsAltOffLabels != null && i < bugsAltOffLabels.Length)
                    {
                        if (SetActiveIfChanged(bugsAltOffLabels[i], ref _lastBugsAltOffActive[i], offVisible, force)) rtDirty = true;
                    }
                    if (bugsAltValueTexts != null && i < bugsAltValueTexts.Length && bugsAltValueTexts[i] != null)
                    {
                        if (force || _lastBugsAltValIdx[i] != h)
                        {
                            _lastBugsAltValIdx[i] = h;
                            bugsAltValueTexts[i].text = _altBugTable[h];
                            rtDirty = true;
                        }
                    }
                }

                if (spdBugTransforms != null)
                {
                    for (int i = 0; i < spdBugTransforms.Length && i < IsisDataAdapter.SPD_BUG_COUNT; i++)
                    {
                        Transform tf = spdBugTransforms[i];
                        if (tf == null) continue;
                        if (force || _lastSpdBugActive[i])
                        {
                            _lastSpdBugActive[i] = false;
                            tf.gameObject.SetActive(false);
                            rtDirty = true;
                        }
                    }
                }

                for (int i = 0; i < IsisDataAdapter.ALT_BUG_COUNT; i++)
                {
                    if (altBugDashTransforms != null && i < altBugDashTransforms.Length && altBugDashTransforms[i] != null)
                    {
                        if (force || _lastAltBugDashActive[i])
                        {
                            _lastAltBugDashActive[i] = false;
                            altBugDashTransforms[i].gameObject.SetActive(false);
                            rtDirty = true;
                        }
                    }
                    if (altBugBoxTransforms != null && i < altBugBoxTransforms.Length && altBugBoxTransforms[i] != null)
                    {
                        if (force || _lastAltBugBoxActive[i])
                        {
                            _lastAltBugBoxActive[i] = false;
                            altBugBoxTransforms[i].gameObject.SetActive(false);
                            rtDirty = true;
                        }
                    }
                }

                if (SetActiveIfChanged(altBoxFrameYellow, ref _lastAltBoxYellowActive, false, force)) rtDirty = true;
                if (SetActiveIfChanged(altBoxFrameCyan, ref _lastAltBoxCyanActive, false, force)) rtDirty = true;
            }
            else
            {
                float spdPxPerKt = IsisTextureMetrics.SpdUvPerKt * IsisTextureMetrics.SpdTexHeight;
                if (spdBugTransforms != null)
                {
                    for (int i = 0; i < spdBugTransforms.Length && i < IsisDataAdapter.SPD_BUG_COUNT; i++)
                    {
                        Transform tf = spdBugTransforms[i];
                        if (tf == null) continue;

                        bool en = spdEn != null && i < spdEn.Length && spdEn[i];
                        int kt = (spdKt != null && i < spdKt.Length) ? spdKt[i] : 0;
                        float y = (kt - clampedIas) * spdPxPerKt;
                        bool show = spdValid && en && kt >= IsisDataAdapter.SPD_BUG_MIN_KT && Mathf.Abs(y) <= BUG_TAPE_CLIP_Y;

                        if (force || _lastSpdBugActive[i] != show)
                        {
                            _lastSpdBugActive[i] = show;
                            tf.gameObject.SetActive(show);
                            rtDirty = true;
                        }
                        if (show && (force || Mathf.Abs(y - _lastSpdBugY[i]) > DIRTY_EPS))
                        {
                            _lastSpdBugY[i] = y;
                            Vector3 lp = tf.localPosition;
                            tf.localPosition = new Vector3(lp.x, y, lp.z);
                            rtDirty = true;
                        }
                    }
                }

                float altPxPerFt = IsisTextureMetrics.AltPxPer100Ft * 0.01f;
                bool altBugMatched = false;
                for (int i = 0; i < IsisDataAdapter.ALT_BUG_COUNT; i++)
                {
                    bool en = altEn != null && i < altEn.Length && altEn[i];
                    int h = (altH != null && i < altH.Length) ? altH[i] : 0;
                    float bugFt = h * 100.0f;
                    float y = (bugFt - clampedAlt) * altPxPerFt;
                    bool on500 = (h % 5) == 0;
                    bool inAltBox = y > ALT_BOX_MASK_MIN_Y && y < ALT_BOX_MASK_MAX_Y;
                    bool showDash = altValid && en && !on500 && !inAltBox && Mathf.Abs(y) <= BUG_TAPE_CLIP_Y;
                    bool showBox = altValid && en && on500 && !inAltBox && Mathf.Abs(y) <= ALT_LABEL_CLIP_Y;

                    if (altValid && en && Mathf.Abs(clampedAlt - bugFt) <= ALT_BUG_MATCH_FT)
                    {
                        altBugMatched = true;
                    }

                    if (altBugDashTransforms != null && i < altBugDashTransforms.Length && altBugDashTransforms[i] != null)
                    {
                        Transform tf = altBugDashTransforms[i];
                        if (force || _lastAltBugDashActive[i] != showDash)
                        {
                            _lastAltBugDashActive[i] = showDash;
                            tf.gameObject.SetActive(showDash);
                            rtDirty = true;
                        }
                        if (showDash && (force || Mathf.Abs(y - _lastAltBugDashY[i]) > DIRTY_EPS))
                        {
                            _lastAltBugDashY[i] = y;
                            Vector3 lp = tf.localPosition;
                            tf.localPosition = new Vector3(lp.x, y, lp.z);
                            rtDirty = true;
                        }
                    }

                    if (altBugBoxTransforms != null && i < altBugBoxTransforms.Length && altBugBoxTransforms[i] != null)
                    {
                        Transform tf = altBugBoxTransforms[i];
                        if (force || _lastAltBugBoxActive[i] != showBox)
                        {
                            _lastAltBugBoxActive[i] = showBox;
                            tf.gameObject.SetActive(showBox);
                            rtDirty = true;
                        }
                        if (showBox && (force || Mathf.Abs(y - _lastAltBugBoxY[i]) > DIRTY_EPS))
                        {
                            _lastAltBugBoxY[i] = y;
                            Vector3 lp = tf.localPosition;
                            tf.localPosition = new Vector3(lp.x, y, lp.z);
                            rtDirty = true;
                        }
                    }
                }

                if (SetActiveIfChanged(altBoxFrameYellow, ref _lastAltBoxYellowActive, altValid && !altBugMatched, force)) rtDirty = true;
                if (SetActiveIfChanged(altBoxFrameCyan, ref _lastAltBoxCyanActive, altValid && altBugMatched, force)) rtDirty = true;
            }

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

        private static string[] BuildAltBug5Table(int count)
        {
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) table[i] = "00" + i.ToString() + "00";
                else if (i < 100) table[i] = "0" + i.ToString() + "00";
                else table[i] = i.ToString() + "00";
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

        private static string[] BuildMetricValueTable(int minStep, int maxStep)
        {
            int count = maxStep - minStep + 1;
            if (count <= 0) return new string[0];
            string[] table = new string[count];
            for (int i = 0; i < count; i++)
            {
                table[i] = ((minStep + i) * 10).ToString();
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
    }
}
