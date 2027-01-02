using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.LegacFmgc;
using VAU.V320NeoNext.Runtime.Systems.LegacyAutoBrake;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdDataAdapter : AbstractAvionicsBusClient
    {
        public bool isRightSide;

        [Header("Local Display State")]
        public bool isPowered = true;
        [Range(0.05f, 1.0f)] public float brightness = 1.0f;
        public float defaultSelfTestSec = 0f;

        [Header("Optional Legacy Glue")]
        public DependenciesInjector dependenciesInjector;

        [Header("Placeholder Speeds (knots, <= 0 to hide)")]
        public float fallbackGreenDotKt = 0f;
        public float fallbackFSpdKt = 0f;
        public float fallbackSSpdKt = 0f;
        public float fallbackVfeNextKt = 0f;
        public float fallbackV1Kt = 0f;
        public float fallbackVrKt = 0f;
        public float fallbackMdaFt = -1f;
        // TODO: replace hardcoded RADIO 200 DH placeholder with FMGC PERF APPR signal
        public float fallbackDhFt = 200f;

        [Header("Editor / QA Test Override")]
        public bool useTestOverride = false;
        public bool testIsColdDark = false;
        public bool testSelfTestActive = false;
        public float testSelfTestRemainingSec = 0f;
        public bool testAttFail = false;
        public bool testSpdFail = false;
        public bool testAltFail = false;
        public bool testHdgFail = false;
        public bool testVsFail = false;
        public bool testLocFail = false;
        public bool testGsFail = false;
        public bool testAttReset10s = false;
        public bool testIsAltLaw = false;

        public float testPitchDeg = 0f;
        public float testRollDeg = 0f;
        public float testIasKt = 0f;
        public float testMach = 0f;
        public float testSpdTrendKt = 0f;
        public float testTargetSpdKt = 0f;
        public bool testTargetSpdManaged = false;
        public float testV1Kt = 0f;
        public float testVrKt = 0f;
        public float testVmaxKt = 350f;
        public float testVlsKt = 0f;
        public float testVAlphaProtKt = 0f;
        public float testVAlphaMaxKt = 0f;
        public float testVswKt = 0f;
        public float testVfeNextKt = 0f;
        public float testGreenDotKt = 0f;
        public float testFSpdKt = 0f;
        public float testSSpdKt = 0f;

        public float testAltFt = 0f;
        public float testTargetAltFt = 0f;
        public bool testTargetAltManaged = false;
        public float testMdaFt = -1f;
        public float testDhFt = -1f;
        public float testRaFt = 2600f;
        public float testVsFpm = 0f;
        public bool testGearDown = false;
        public bool testSlatsExtended = false;
        public bool testGsCaptured = false;

        public float testHdgDeg = 0f;
        public float testTrkDeg = 0f;
        public float testTargetHdgDeg = -1f;
        public bool testTargetHdgManaged = false;
        public float testIlsCrsDeg = -1f;

        public float testLocDevDots = 0f;
        public float testGsDevDots = 0f;
        public bool testLsActive = false;
        public bool testFdActive = false;
        public float testFdPitchDeg = 0f;
        public float testFdRollDeg = 0f;
        public float testFdPitchOffsetPx = 0f;
        public float testYawBarNorm = 0f;
        public bool testShowFdPitchBar = true;
        public bool testShowFdRollBar = true;
        public bool testShowYawBar = false;
        public bool testTrkFpaMode = false;
        public float testFpvPitchDeg = 0f;
        public float testFpvDriftDeg = 0f;
        public float testFpdPitchDeg = 0f;
        public float testFpdBankDeg = 0f;
        public float testSidestickX = 0f;
        public float testSidestickY = 0f;
        public float testBetaDeg = 0f;
        public float testBetaTarget = 0f;
        public bool testOnGround = false;

        public bool testMetricAltOn = false;
        public bool testBaroHide = false;
        public int testBaroQnhHpa = 1013;
        public bool testBaroIsStd = true;
        public bool testBaroIsInHg = false;

        public string testFmaCol1Row1 = "";
        public string testFmaCol1Row2 = "";
        public string testFmaCol1Row3 = "";
        public string testFmaCol2Row1 = "";
        public string testFmaCol2Row1Val = "";
        public string testFmaCol2Row2 = "";
        public string testFmaCol3Row1 = "";
        public string testFmaCol3Row2 = "";
        public string testFmaCol4Row1 = "";
        public string testFmaCol4Row2 = "";
        public string testFmaCol4Row3 = "";
        public string testFmaCol5Row1 = "";
        public string testFmaCol5Row2 = "";
        public string testFmaCol5Row3 = "";
        public bool testFmaCol1Box = false;
        public bool testFmaCol2Box = false;
        public bool testFmaCol3Box = false;
        public bool testFmaCol1FlexBox = false;
        public bool testFmaCol4BaroBox = false;
        public bool testFmaCol5Row1Box = false;
        public bool testFmaCol5Row2Box = false;
        public bool testFmaCol5Row3Box = false;
        public bool testFmaCommonMode = false;
        public bool testFmaCommonBox = false;
        public string testFmaCommonText = "";
        public string testFmaSpecialMsg = "";
        public string testFmaBrkText = "";
        public int testFmaBrkRow = 3;
        public bool testFmaBrkBox = false;
        public bool testFmaBaroIsMin = false;
        public bool testFmaAthrActive = true;
        public string testFmaFlexLeft = "";
        public string testFmaFlexRight = "";

        public string testIlsIdent = "";
        public string testIlsFreq = "";
        public string testIlsDme = "";

        [HideInInspector] public bool powered;
        [HideInInspector] public bool selfTestActive;
        [HideInInspector] public int selfTestSecCeil;
        [HideInInspector] public bool attValid;
        [HideInInspector] public bool spdValid;
        [HideInInspector] public bool altValid;
        [HideInInspector] public bool hdgValid;
        [HideInInspector] public bool vsValid;
        [HideInInspector] public bool locValid;
        [HideInInspector] public bool gsValid;
        [HideInInspector] public bool locReceiverFail;
        [HideInInspector] public bool gsReceiverFail;
        [HideInInspector] public bool attReset10s;
        [HideInInspector] public bool checkAtt;
        [HideInInspector] public bool isAltLaw;

        [HideInInspector] public float pitchDeg;
        [HideInInspector] public float rollDeg;
        [HideInInspector] public float iasKt;
        [HideInInspector] public float mach;
        [HideInInspector] public float spdTrendKt;
        [HideInInspector] public float targetSpdKt;
        [HideInInspector] public bool targetSpdManaged;
        [HideInInspector] public float v1Kt;
        [HideInInspector] public float vrKt;
        [HideInInspector] public float vmaxKt;
        [HideInInspector] public float vlsKt;
        [HideInInspector] public float vAlphaProtKt;
        [HideInInspector] public float vAlphaMaxKt;
        [HideInInspector] public float vswKt;
        [HideInInspector] public float vfeNextKt;
        [HideInInspector] public float greenDotKt;
        [HideInInspector] public float fSpdKt;
        [HideInInspector] public float sSpdKt;

        [HideInInspector] public float altFt;
        [HideInInspector] public float targetAltFt;
        [HideInInspector] public bool targetAltManaged;
        [HideInInspector] public float mdaFt;
        [HideInInspector] public float dhFt;
        [HideInInspector] public float raFt;
        [HideInInspector] public float vsFpm;
        [HideInInspector] public bool gearDown;
        [HideInInspector] public bool slatsExtended;
        [HideInInspector] public bool gsCaptured;

        [HideInInspector] public float hdgDeg;
        [HideInInspector] public float trkDeg;
        [HideInInspector] public float targetHdgDeg;
        [HideInInspector] public bool targetHdgManaged;
        [HideInInspector] public float ilsCrsDeg;

        [HideInInspector] public float locDevDots;
        [HideInInspector] public float gsDevDots;
        [HideInInspector] public bool lsActive;
        [HideInInspector] public bool fdActive;
        [HideInInspector] public float fdPitchDeg;
        [HideInInspector] public float fdRollDeg;
        [HideInInspector] public float fdPitchOffsetPx;
        [HideInInspector] public float yawBarNorm;
        [HideInInspector] public bool showFdPitchBar;
        [HideInInspector] public bool showFdRollBar;
        [HideInInspector] public bool showYawBar;
        [HideInInspector] public bool trkFpaMode;
        [HideInInspector] public bool isFpdBirdMode;
        [HideInInspector] public float fpvPitchDeg;
        [HideInInspector] public float fpvDriftDeg;
        [HideInInspector] public float fpdPitchDeg;
        [HideInInspector] public float fpdBankDeg;
        [HideInInspector] public float sidestickX;
        [HideInInspector] public float sidestickY;
        [HideInInspector] public float betaDeg;
        [HideInInspector] public float betaTarget;
        [HideInInspector] public bool onGround;
        [HideInInspector] public bool showSidestick;

        [HideInInspector] public bool metricAltOn;
        [HideInInspector] public bool baroHide;
        [HideInInspector] public int baroQnhHpa;
        [HideInInspector] public bool baroIsStd;
        [HideInInspector] public bool baroIsInHg;

        [HideInInspector] public string fmaCol1Row1 = "";
        [HideInInspector] public string fmaCol1Row2 = "";
        [HideInInspector] public string fmaCol1Row3 = "";
        [HideInInspector] public string fmaCol2Row1 = "";
        [HideInInspector] public string fmaCol2Row1Val = "";
        [HideInInspector] public string fmaCol2Row2 = "";
        [HideInInspector] public string fmaCol3Row1 = "";
        [HideInInspector] public string fmaCol3Row2 = "";
        [HideInInspector] public string fmaCol4Row1 = "";
        [HideInInspector] public string fmaCol4Row2 = "";
        [HideInInspector] public string fmaCol4Row3 = "";
        [HideInInspector] public string fmaCol5Row1 = "";
        [HideInInspector] public string fmaCol5Row2 = "";
        [HideInInspector] public string fmaCol5Row3 = "";
        [HideInInspector] public bool fmaCol1Box;
        [HideInInspector] public bool fmaCol2Box;
        [HideInInspector] public bool fmaCol3Box;
        [HideInInspector] public bool fmaCol1FlexBox;
        [HideInInspector] public bool fmaCol4BaroBox;
        [HideInInspector] public bool fmaCol5Row1Box;
        [HideInInspector] public bool fmaCol5Row2Box;
        [HideInInspector] public bool fmaCol5Row3Box;
        [HideInInspector] public bool fmaCommonMode;
        [HideInInspector] public bool fmaCommonBox;
        [HideInInspector] public string fmaCommonText = "";
        [HideInInspector] public string fmaSpecialMsg = "";
        [HideInInspector] public string fmaBrkText = "";
        [HideInInspector] public int fmaBrkRow = 3;
        [HideInInspector] public bool fmaBrkBox;
        [HideInInspector] public bool fmaBaroIsMin;
        [HideInInspector] public bool fmaAthrActive;
        [HideInInspector] public string fmaFlexLeft = "";
        [HideInInspector] public string fmaFlexRight = "";

        [HideInInspector] public string ilsIdent = "";
        [HideInInspector] public string ilsFreq = "";
        [HideInInspector] public string ilsDme = "";
        [HideInInspector] public int ilsFreqKhz;
        [HideInInspector] public float ilsDmeNm;
        [HideInInspector] public bool ilsDmeValid;

        private AircraftSystemData _aircraftSystemData;
        private AutoBrake _autoBrake;
        private FMGC _fmgc;
        private float _selfTestRemaining;
        private float _filteredSpdTrend;

        private string _prevCol1Text = "";
        private string _prevCol2Text = "";
        private string _prevCol3Text = "";
        private string _prevCol4Text = "";
        private string _prevCol5R1Text = "";
        private string _prevCol5R2Text = "";
        private string _prevCol5R3Text = "";
        private string _prevCommonText = "";
        private float _col1BoxTimer;
        private float _col2BoxTimer;
        private float _col3BoxTimer;
        private float _col4BoxTimer;
        private float _col5R1BoxTimer;
        private float _col5R2BoxTimer;
        private float _col5R3BoxTimer;
        private float _commonBoxTimer;
        private int _lastIlsFreqKhz = int.MinValue;
        private int _lastIlsDmeTenths = int.MinValue;
        private string _cachedIlsFreq = "";
        private string _cachedIlsDme = "";
        private int _lastSelVsFpm = int.MinValue;
        private int _lastSelFpaTenths = int.MinValue;
        private string _cachedVsValText = "";
        private string _cachedFpaValText = "";
        private int _lastMinAltFt = int.MinValue;
        private string _cachedMinAltText = "";

        private AvionicsBusBoolDataIds _fdOnId;
        private AvionicsBusBoolDataIds _lsOnId;
        private AvionicsBusIntDataIds _baroQnhId;
        private AvionicsBusBoolDataIds _baroStdId;
        private AvionicsBusBoolDataIds _baroInHgId;
        private AvionicsBusBoolDataIds _metricAltId;

        private void EnsureIds()
        {
            _fdOnId = isRightSide
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn;
            _lsOnId = isRightSide
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn;
            _baroQnhId = isRightSide
                ? AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroQnhHpa
                : AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroQnhHpa;
            _baroStdId = isRightSide
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsStd
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsStd;
            _baroInHgId = isRightSide
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsInHg
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsInHg;
            _metricAltId = isRightSide
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_MetricAltOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_MetricAltOn;
        }

        private void ResolveLegacyGlue()
        {
            if (dependenciesInjector == null)
            {
                dependenciesInjector = DependenciesInjector.GetInstance(this);
            }
            if (dependenciesInjector != null)
            {
                _aircraftSystemData = dependenciesInjector.equipmentData;
                _autoBrake = dependenciesInjector.autoBrake;
                _fmgc = dependenciesInjector.fmgc;
            }
        }

        private void ResetFmaTimers()
        {
            _prevCol1Text = "";
            _prevCol2Text = "";
            _prevCol3Text = "";
            _prevCol4Text = "";
            _prevCol5R1Text = "";
            _prevCol5R2Text = "";
            _prevCol5R3Text = "";
            _prevCommonText = "";
            _col1BoxTimer = 0f;
            _col2BoxTimer = 0f;
            _col3BoxTimer = 0f;
            _col4BoxTimer = 0f;
            _col5R1BoxTimer = 0f;
            _col5R2BoxTimer = 0f;
            _col5R3BoxTimer = 0f;
            _commonBoxTimer = 0f;
        }

        protected override void _OnAvionicsBusStart()
        {
            EnsureIds();
            ResolveLegacyGlue();
            _selfTestRemaining = defaultSelfTestSec;
            ResetFmaTimers();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            _selfTestRemaining = defaultSelfTestSec;
            _filteredSpdTrend = 0f;
            ResetFmaTimers();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            _selfTestRemaining = defaultSelfTestSec;
            _filteredSpdTrend = 0f;
            ResetFmaTimers();
        }

        public void _Sample(float elapsedSec)
        {
            EnsureIds();

            if (elapsedSec > 0f && _selfTestRemaining > 0f)
            {
                _selfTestRemaining -= elapsedSec;
                if (_selfTestRemaining < 0f) _selfTestRemaining = 0f;
            }

            if (useTestOverride)
            {
                SampleTestOverride();
                return;
            }

            if (!isPowered || _avionicsBus == null)
            {
                ClearSnapshot();
                return;
            }

            powered = true;
            selfTestActive = _selfTestRemaining > 0f;
            selfTestSecCeil = selfTestActive ? Mathf.CeilToInt(_selfTestRemaining) : 0;

            fdActive = _ReadBool(_fdOnId);
            lsActive = _ReadBool(_lsOnId);
            int qnh = _ReadInt(_baroQnhId);
            baroQnhHpa = qnh > 0 ? qnh : 1013;
            baroIsStd = _ReadBool(_baroStdId);
            baroIsInHg = _ReadBool(_baroInHgId);
            metricAltOn = _ReadBool(_metricAltId);
            baroHide = false;

            onGround = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            gearDown = !_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_LandingGear_Sync_GearLeverUp);
            slatsExtended = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle) > 0.5f;

            pitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            rollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
            betaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Beta);
            betaTarget = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_YawLawTargetBeta);

            iasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            mach = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_MachNumber);
            float rawTrend = Mathf.Clamp(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla), -60f, 60f);
            if (elapsedSec > 0f)
            {
                float alpha = 1f - Mathf.Exp(-elapsedSec / 0.5f);
                _filteredSpdTrend = Mathf.Lerp(_filteredSpdTrend, rawTrend, alpha);
            }
            spdTrendKt = _filteredSpdTrend;

            // TODO: replace with baro-corrected altitude once ADIRU publishes QNH/STD altitude separately
            altFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            vsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
            raFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);

            hdgDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
            trkDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg);

            targetSpdKt = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt);
            targetSpdManaged = false;
            targetAltFt = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            targetAltManaged = false;
            bool hdgDashed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed);
            targetHdgDeg = hdgDashed ? -1f : _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
            targetHdgManaged = false;

            vmaxKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            vlsKt = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            vAlphaProtKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_AlphaProtectionSpeed);
            vAlphaMaxKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAlphaSpeed);
            vswKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_Stall_Warning_Speed);

            // TODO: replace hardcoded fallback speeds with FAC/FMGC characteristic speed signals
            greenDotKt = fallbackGreenDotKt;
            fSpdKt = fallbackFSpdKt;
            sSpdKt = fallbackSSpdKt;
            float facVfeNext = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_VfeNext);
            vfeNextKt = facVfeNext > 0f ? facVfeNext : fallbackVfeNextKt;
            if ((onGround || raFt < 50f) && _fmgc != null && _fmgc.performance != null && _fmgc.performance.v1 > 0)
            {
                v1Kt = _fmgc.performance.v1;
            }
            else if (onGround || raFt < 50f)
            {
                v1Kt = fallbackV1Kt;
            }
            else
            {
                v1Kt = 0f;
            }
            if ((onGround || raFt < 50f) && _fmgc != null && _fmgc.performance != null && _fmgc.performance.vr > 0)
            {
                vrKt = _fmgc.performance.vr;
            }
            else if (onGround || raFt < 50f)
            {
                vrKt = fallbackVrKt;
            }
            else
            {
                vrKt = 0f;
            }

            // TODO: replace hardcoded MDA/DH placeholders with FMGC PERF APPR signals
            mdaFt = fallbackMdaFt;
            dhFt = fallbackDhFt;

            // TODO: wire alternate/direct law signal when available on bus
            isAltLaw = false;

            byte mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            bool backCourse = (mmrFlags & (byte)MmrStatusFlags.BackCourse) != 0;
            locValid = (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0 && !backCourse;
            gsValid = (mmrFlags & (byte)MmrStatusFlags.GlideSlopeValid) != 0 && !backCourse;
            // TODO: wire ILS receiver fail signal when available on bus
            locReceiverFail = false;
            gsReceiverFail = false;
            ilsDmeValid = (mmrFlags & (byte)MmrStatusFlags.DmeValid) != 0;
            ilsCrsDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_LocalizerCourseDeg);
            locDevDots = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg) / 0.8f;
            gsDevDots = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg) / 0.4f;
            ilsIdent = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity);
            ilsFreqKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz);
            ilsDmeNm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm);
            if (ilsFreqKhz != _lastIlsFreqKhz)
            {
                _lastIlsFreqKhz = ilsFreqKhz;
                if (ilsFreqKhz > 0)
                {
                    int mhz = ilsFreqKhz / 1000;
                    int khz2 = (ilsFreqKhz % 1000) / 10;
                    _cachedIlsFreq = khz2 < 10
                        ? mhz.ToString() + "<size=75%>.0" + khz2.ToString() + "</size>"
                        : mhz.ToString() + "<size=75%>." + khz2.ToString() + "</size>";
                }
                else _cachedIlsFreq = "";
            }
            ilsFreq = _cachedIlsFreq;

            int dmeTenths = ilsDmeValid ? Mathf.RoundToInt(Mathf.Max(0f, ilsDmeNm) * 10f) : -1;
            if (dmeTenths != _lastIlsDmeTenths)
            {
                _lastIlsDmeTenths = dmeTenths;
                if (dmeTenths >= 0)
                {
                    int whole = dmeTenths / 10;
                    int frac = dmeTenths % 10;
                    _cachedIlsDme = whole.ToString() + "<size=74%>." + frac.ToString() + "</size> <color=#00FFFF><size=74%>NM</size></color>";
                }
                else _cachedIlsDme = "";
            }
            ilsDme = _cachedIlsDme;

            trkFpaMode = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            fpvPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);
            fpvDriftDeg = Mathf.DeltaAngle(hdgDeg, trkDeg);
            fdPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg);
            fdRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg);
            fdPitchOffsetPx = 0f;
            fpdPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetFpaDeg);
            fpdBankDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollErrorDeg);
            yawBarNorm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_YawBarNormalized);
            byte fdFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags);
            showFdPitchBar = (fdFlags & FdCommandValidFlags.PitchBarValid) != 0;
            showFdRollBar = (fdFlags & FdCommandValidFlags.RollBarValid) != 0;
            showYawBar = (fdFlags & FdCommandValidFlags.YawBarValid) != 0;
            isFpdBirdMode = (fdFlags & FdCommandValidFlags.FpdBirdMode) != 0;

            Vector3 pilotIn = _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_LocalPilotInput);
            sidestickX = -Mathf.Clamp(pilotIn.z, -1f, 1f);
            sidestickY = -Mathf.Clamp(pilotIn.x, -1f, 1f);
            showSidestick = onGround && (_aircraftSystemData == null || _aircraftSystemData.isEngine1Avail || _aircraftSystemData.isEngine2Avail);

            int alignState = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_ADIRS_AlignmentState);
            // TODO: remove || true once ADIRU alignment publisher is wired
            bool irOk = alignState >= 2 || true;
            attValid = !selfTestActive && irOk;
            spdValid = !selfTestActive;
            altValid = !selfTestActive;
            hdgValid = !selfTestActive && irOk;
            vsValid = !selfTestActive;
            attReset10s = false;
            checkAtt = false;

            SampleFma(elapsedSec);
        }

        private static float StepBoxTimer(string current, ref string prev, ref float timer, float dt)
        {
            if (current != prev)
            {
                prev = current;
                timer = current.Length > 0 ? 10f : 0f;
            }
            else if (dt > 0f && timer > 0f)
            {
                timer -= dt;
                if (timer < 0f) timer = 0f;
            }
            return timer;
        }

        private string FormatSelectedVsVal(int vsFpm)
        {
            if (vsFpm != _lastSelVsFpm)
            {
                _lastSelVsFpm = vsFpm;
                int mag = Mathf.Clamp(Mathf.Abs(vsFpm), 0, 9999);
                if (vsFpm > 0) _cachedVsValText = "+" + mag.ToString();
                else if (vsFpm < 0) _cachedVsValText = "-" + mag.ToString();
                else _cachedVsValText = "0";
            }
            return _cachedVsValText;
        }

        private string FormatSelectedFpaVal(float fpaDeg)
        {
            int tenths = Mathf.Clamp(Mathf.RoundToInt(fpaDeg * 10f), -99, 99);
            if (tenths != _lastSelFpaTenths)
            {
                _lastSelFpaTenths = tenths;
                int mag = Mathf.Abs(tenths);
                int whole = mag / 10;
                int frac = mag % 10;
                string sign = tenths >= 0 ? "+" : "-";
                _cachedFpaValText = sign + whole.ToString() + "." + frac.ToString() + "°";
            }
            return _cachedFpaValText;
        }

        private string FormatMinAlt(float altFtVal)
        {
            int iv = Mathf.Max(0, Mathf.RoundToInt(altFtVal));
            if (iv != _lastMinAltFt)
            {
                _lastMinAltFt = iv;
                _cachedMinAltText = iv.ToString();
            }
            return _cachedMinAltText;
        }

        private void SampleFma(float elapsedSec)
        {
            byte latMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode);
            byte latArm = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode);
            byte vertMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode);
            byte vertArm = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode);
            byte athrMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode);
            byte apprCap = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability);

            bool athrActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise);
            bool athrArmed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);
            bool ap1 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            bool ap2 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            bool fd1 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn);
            bool fd2 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn);

            gsCaptured = vertMode == (byte)AutoFlightVerticalMode.Gs ||
                         vertMode == (byte)AutoFlightVerticalMode.GsStar ||
                         vertMode == (byte)AutoFlightVerticalMode.Flare ||
                         vertMode == (byte)AutoFlightVerticalMode.Land ||
                         vertMode == (byte)AutoFlightVerticalMode.RollOut;

            fmaCol1FlexBox = false;
            fmaFlexLeft = "";
            fmaFlexRight = "";
            fmaCol1Row1 = "";
            fmaCol1Row2 = "";
            fmaCol1Row3 = "";

            string abText = "";
            bool abActive = false;
            if (_autoBrake != null)
            {
                AutoBrakeMode abMode = _autoBrake.currentAutoBrakeMode;
                if (abMode == AutoBrakeMode.Max) abText = "BRK MAX";
                else if (abMode == AutoBrakeMode.Med) abText = "BRK MED";
                else if (abMode == AutoBrakeMode.Low) abText = "BRK LO";
                abActive = _autoBrake.isAutoBrakeActive && abText.Length > 0;
            }
            else
            {
                int ab = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
                if (ab == 3) abText = "BRK MAX";
                else if (ab == 2) abText = "BRK MED";
                else if (ab == 1) abText = "BRK LO";
                abActive = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_Active) && abText.Length > 0;
            }

            if (abActive)
            {
                fmaCol1Row1 = abText;
                fmaCol1FlexBox = false;
                fmaBrkText = "";
                fmaBrkBox = false;
            }
            else
            {
                if (_aircraftSystemData != null)
                {
                    ThrottleLevelerSlot slot = _aircraftSystemData.throttleLevelerSlot;
                    if (slot == ThrottleLevelerSlot.TOGA)
                    {
                        fmaCol1Row1 = "MAN";
                        fmaCol1Row2 = "TOGA";
                        fmaCol1FlexBox = true;
                    }
                    else if (slot == ThrottleLevelerSlot.FlexMct)
                    {
                        fmaCol1Row1 = "MAN";
                        // TODO: replace hardcoded FLEX temp +58 with MCDU/PERF TO value
                        fmaFlexLeft = "FLX";
                        fmaFlexRight = "+58";
                        fmaCol1FlexBox = true;
                    }
                }

                if (fmaCol1Row1.Length == 0 && athrActive)
                {
                    if (athrMode == (byte)AutoThrustRequestedMode.ThrustClimb) fmaCol1Row1 = "THR CLB";
                    else if (athrMode == (byte)AutoThrustRequestedMode.ThrustIdle) fmaCol1Row1 = "THR IDLE";
                    else fmaCol1Row1 = "SPEED";
                }

                fmaBrkText = abText;
                fmaBrkBox = false;
            }

            fmaCol2Row1 = VerticalModeText(vertMode);
            if (vertMode == (byte)AutoFlightVerticalMode.Vs)
            {
                fmaCol2Row1Val = FormatSelectedVsVal(_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm));
            }
            else if (vertMode == (byte)AutoFlightVerticalMode.Fpa)
            {
                fmaCol2Row1Val = FormatSelectedFpaVal(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg));
            }
            else
            {
                fmaCol2Row1Val = "";
            }
            fmaCol2Row2 = VerticalModeText(vertArm);
            fmaCol3Row1 = LateralModeText(latMode);
            fmaCol3Row2 = LateralModeText(latArm);

            fmaCommonMode = false;
            fmaCommonText = "";
            if (vertMode == (byte)AutoFlightVerticalMode.Land && latMode == (byte)AutoFlightLateralMode.Land)
            {
                fmaCommonMode = true;
                fmaCommonText = "LAND";
            }
            else if (vertMode == (byte)AutoFlightVerticalMode.Flare || latMode == (byte)AutoFlightLateralMode.Flare)
            {
                fmaCommonMode = true;
                fmaCommonText = "FLARE";
            }
            else if (latMode == (byte)AutoFlightLateralMode.RollOut || vertMode == (byte)AutoFlightVerticalMode.RollOut)
            {
                fmaCommonMode = true;
                fmaCommonText = "ROLL OUT";
            }

            if (apprCap == (byte)AutoFlightApproachCapability.Cat3Dual) { fmaCol4Row1 = "CAT 3"; fmaCol4Row2 = "DUAL"; }
            else if (apprCap == (byte)AutoFlightApproachCapability.Cat3Single) { fmaCol4Row1 = "CAT 3"; fmaCol4Row2 = "SINGLE"; }
            else if (apprCap == (byte)AutoFlightApproachCapability.Cat2) { fmaCol4Row1 = "CAT 2"; fmaCol4Row2 = ""; }
            else if (apprCap == (byte)AutoFlightApproachCapability.Cat1) { fmaCol4Row1 = "CAT 1"; fmaCol4Row2 = ""; }
            else { fmaCol4Row1 = ""; fmaCol4Row2 = ""; }

            if (dhFt >= 0f)
            {
                fmaBaroIsMin = false;
                fmaCol4Row3 = FormatMinAlt(dhFt);
            }
            else if (mdaFt >= 0f)
            {
                fmaBaroIsMin = true;
                fmaCol4Row3 = FormatMinAlt(mdaFt);
            }
            else
            {
                fmaBaroIsMin = false;
                fmaCol4Row3 = "";
            }
            fmaCol4BaroBox = false;

            if (ap1 && ap2) fmaCol5Row1 = "AP1+2";
            else if (ap1) fmaCol5Row1 = "AP1";
            else if (ap2) fmaCol5Row1 = "AP2";
            else fmaCol5Row1 = "";

            if (fd1 && fd2) fmaCol5Row2 = "1 FD 2";
            else if (fd1) fmaCol5Row2 = "1 FD -";
            else if (fd2) fmaCol5Row2 = "- FD 2";
            else fmaCol5Row2 = "";

            fmaCol5Row3 = (athrActive || athrArmed) ? "A/THR" : "";
            fmaAthrActive = athrActive;

            float c1T = StepBoxTimer(fmaCol1Row1, ref _prevCol1Text, ref _col1BoxTimer, elapsedSec);
            float c2T = StepBoxTimer(fmaCommonMode ? "" : fmaCol2Row1, ref _prevCol2Text, ref _col2BoxTimer, elapsedSec);
            float c3T = StepBoxTimer(fmaCommonMode ? "" : fmaCol3Row1, ref _prevCol3Text, ref _col3BoxTimer, elapsedSec);
            float c4T = StepBoxTimer(fmaCol4Row1, ref _prevCol4Text, ref _col4BoxTimer, elapsedSec);
            float c5R1T = StepBoxTimer(fmaCol5Row1, ref _prevCol5R1Text, ref _col5R1BoxTimer, elapsedSec);
            float c5R2T = StepBoxTimer(fmaCol5Row2, ref _prevCol5R2Text, ref _col5R2BoxTimer, elapsedSec);
            float c5R3T = StepBoxTimer(fmaCol5Row3, ref _prevCol5R3Text, ref _col5R3BoxTimer, elapsedSec);
            float comT = StepBoxTimer(fmaCommonMode ? fmaCommonText : "", ref _prevCommonText, ref _commonBoxTimer, elapsedSec);

            fmaCol1Box = !fmaCol1FlexBox && c1T > 0f && fmaCol1Row1.Length > 0;
            fmaCol2Box = !fmaCommonMode && c2T > 0f && fmaCol2Row1.Length > 0;
            fmaCol3Box = !fmaCommonMode && c3T > 0f && fmaCol3Row1.Length > 0;
            fmaCol4BaroBox = false;
            fmaCol5Row1Box = c5R1T > 0f && fmaCol5Row1.Length > 0;
            fmaCol5Row2Box = c5R2T > 0f && fmaCol5Row2.Length > 0;
            fmaCol5Row3Box = c5R3T > 0f && fmaCol5Row3.Length > 0;
            fmaCommonBox = fmaCommonMode && comT > 0f && fmaCommonText.Length > 0;
            fmaBrkRow = (fmaCol1Row2.Length == 0 && fmaFlexLeft.Length == 0 && fmaCol1Row1.Length > 0) ? 2 : 3;

            fmaSpecialMsg = "";
        }

        private string LateralModeText(byte mode)
        {
            switch ((AutoFlightLateralMode)mode)
            {
                case AutoFlightLateralMode.Hdg: return "HDG";
                case AutoFlightLateralMode.Trk: return "TRK";
                case AutoFlightLateralMode.Nav: return "NAV";
                case AutoFlightLateralMode.LocStar: return "LOC*";
                case AutoFlightLateralMode.Loc: return "LOC";
                case AutoFlightLateralMode.Rwy: return "RWY";
                case AutoFlightLateralMode.RwyTrk: return "RWY TRK";
                case AutoFlightLateralMode.GaTrk: return "GA TRK";
                case AutoFlightLateralMode.Land: return "LAND";
                case AutoFlightLateralMode.RollOut: return "ROLL OUT";
                case AutoFlightLateralMode.Flare: return "FLARE";
                default: return "";
            }
        }

        private string VerticalModeText(byte mode)
        {
            switch ((AutoFlightVerticalMode)mode)
            {
                case AutoFlightVerticalMode.Alt: return "ALT";
                case AutoFlightVerticalMode.AltStar: return "ALT*";
                case AutoFlightVerticalMode.Vs: return "V/S";
                case AutoFlightVerticalMode.Fpa: return "FPA";
                case AutoFlightVerticalMode.OpClb: return "OP CLB";
                case AutoFlightVerticalMode.OpDes: return "OP DES";
                case AutoFlightVerticalMode.Clb: return "CLB";
                case AutoFlightVerticalMode.Des: return "DES";
                case AutoFlightVerticalMode.GsStar: return "G/S*";
                case AutoFlightVerticalMode.Gs: return "G/S";
                case AutoFlightVerticalMode.Srs: return "SRS";
                case AutoFlightVerticalMode.Exped: return "EXP CLB";
                case AutoFlightVerticalMode.Flare: return "FLARE";
                case AutoFlightVerticalMode.Land: return "LAND";
                case AutoFlightVerticalMode.AltGs: return "ALT G/S";
                case AutoFlightVerticalMode.RollOut: return "ROLL OUT";
                default: return "";
            }
        }

        private void SampleTestOverride()
        {
            if (testIsColdDark)
            {
                ClearSnapshot();
                return;
            }

            powered = true;
            selfTestActive = testSelfTestActive;
            selfTestSecCeil = Mathf.CeilToInt(Mathf.Max(0f, testSelfTestRemainingSec));
            attValid = !selfTestActive && !testAttFail && !testAttReset10s;
            spdValid = !selfTestActive && !testSpdFail;
            altValid = !selfTestActive && !testAltFail;
            hdgValid = !selfTestActive && !testHdgFail;
            vsValid = !selfTestActive && !testVsFail;
            locValid = !selfTestActive && !testLocFail;
            gsValid = !selfTestActive && !testGsFail;
            locReceiverFail = testLocFail;
            gsReceiverFail = testGsFail;
            attReset10s = testAttReset10s;
            checkAtt = false;
            isAltLaw = testIsAltLaw;

            pitchDeg = testPitchDeg;
            rollDeg = testRollDeg;
            iasKt = testIasKt;
            mach = testMach;
            spdTrendKt = testSpdTrendKt;
            targetSpdKt = testTargetSpdKt;
            targetSpdManaged = testTargetSpdManaged;
            v1Kt = testV1Kt;
            vrKt = testVrKt;
            vmaxKt = testVmaxKt;
            vlsKt = testVlsKt;
            vAlphaProtKt = testVAlphaProtKt;
            vAlphaMaxKt = testVAlphaMaxKt;
            vswKt = testVswKt;
            vfeNextKt = testVfeNextKt;
            greenDotKt = testGreenDotKt;
            fSpdKt = testFSpdKt;
            sSpdKt = testSSpdKt;

            altFt = testAltFt;
            targetAltFt = testTargetAltFt;
            targetAltManaged = testTargetAltManaged;
            mdaFt = testMdaFt;
            dhFt = testDhFt;
            raFt = testRaFt;
            vsFpm = testVsFpm;
            gearDown = testGearDown;
            slatsExtended = testSlatsExtended;
            gsCaptured = testGsCaptured;

            hdgDeg = testHdgDeg;
            trkDeg = testTrkDeg;
            targetHdgDeg = testTargetHdgDeg;
            targetHdgManaged = testTargetHdgManaged;
            ilsCrsDeg = testIlsCrsDeg;

            locDevDots = testLocDevDots;
            gsDevDots = testGsDevDots;
            lsActive = testLsActive;
            fdActive = testFdActive;
            fdPitchDeg = testFdPitchDeg;
            fdRollDeg = testFdRollDeg;
            fdPitchOffsetPx = testFdPitchOffsetPx;
            yawBarNorm = testYawBarNorm;
            showFdPitchBar = testShowFdPitchBar;
            showFdRollBar = testShowFdRollBar;
            showYawBar = testShowYawBar;
            trkFpaMode = testTrkFpaMode;
            isFpdBirdMode = testTrkFpaMode;
            fpvPitchDeg = testFpvPitchDeg;
            fpvDriftDeg = testFpvDriftDeg;
            fpdPitchDeg = testFpdPitchDeg;
            fpdBankDeg = testFpdBankDeg;
            sidestickX = testSidestickX;
            sidestickY = testSidestickY;
            betaDeg = testBetaDeg;
            betaTarget = testBetaTarget;
            onGround = testOnGround;
            showSidestick = testOnGround;

            metricAltOn = testMetricAltOn;
            baroHide = testBaroHide;
            baroQnhHpa = testBaroQnhHpa;
            baroIsStd = testBaroIsStd;
            baroIsInHg = testBaroIsInHg;

            fmaCol1Row1 = testFmaCol1Row1;
            fmaCol1Row2 = testFmaCol1Row2;
            fmaCol1Row3 = testFmaCol1Row3;
            fmaCol2Row1 = testFmaCol2Row1;
            fmaCol2Row1Val = testFmaCol2Row1Val;
            fmaCol2Row2 = testFmaCol2Row2;
            fmaCol3Row1 = testFmaCol3Row1;
            fmaCol3Row2 = testFmaCol3Row2;
            fmaCol4Row1 = testFmaCol4Row1;
            fmaCol4Row2 = testFmaCol4Row2;
            fmaCol4Row3 = testFmaCol4Row3;
            fmaCol5Row1 = testFmaCol5Row1;
            fmaCol5Row2 = testFmaCol5Row2;
            fmaCol5Row3 = testFmaCol5Row3;
            fmaCol1Box = testFmaCol1Box;
            fmaCol2Box = testFmaCol2Box;
            fmaCol3Box = testFmaCol3Box;
            fmaCol1FlexBox = testFmaCol1FlexBox;
            fmaCol4BaroBox = testFmaCol4BaroBox;
            fmaCol5Row1Box = testFmaCol5Row1Box;
            fmaCol5Row2Box = testFmaCol5Row2Box;
            fmaCol5Row3Box = testFmaCol5Row3Box;
            fmaCommonMode = testFmaCommonMode;
            fmaCommonBox = testFmaCommonBox;
            fmaCommonText = testFmaCommonText;
            fmaSpecialMsg = testFmaSpecialMsg;
            fmaBrkText = testFmaBrkText;
            fmaBrkRow = testFmaBrkRow;
            fmaBrkBox = testFmaBrkBox;
            fmaBaroIsMin = testFmaBaroIsMin;
            fmaAthrActive = testFmaAthrActive;
            fmaFlexLeft = testFmaFlexLeft;
            fmaFlexRight = testFmaFlexRight;

            ilsIdent = testIlsIdent;
            ilsFreq = testIlsFreq;
            ilsDme = testIlsDme;
            ilsFreqKhz = 0;
            ilsDmeNm = 0f;
            ilsDmeValid = testIlsDme.Length > 0;
        }

        private void ClearSnapshot()
        {
            powered = false;
            selfTestActive = false;
            selfTestSecCeil = 0;
            attValid = false;
            spdValid = false;
            altValid = false;
            hdgValid = false;
            vsValid = false;
            locValid = false;
            gsValid = false;
            locReceiverFail = false;
            gsReceiverFail = false;
            showFdPitchBar = false;
            showFdRollBar = false;
            showYawBar = false;
            isFpdBirdMode = false;
            vfeNextKt = 0f;
            showSidestick = false;
            _filteredSpdTrend = 0f;
            vrKt = 0f;
            attReset10s = false;
            checkAtt = false;
            fmaCol1Row1 = "";
            fmaCol1Row2 = "";
            fmaCol1Row3 = "";
            fmaCol2Row1 = "";
            fmaCol2Row1Val = "";
            fmaCol2Row2 = "";
            fmaCol3Row1 = "";
            fmaCol3Row2 = "";
            fmaCol4Row1 = "";
            fmaCol4Row2 = "";
            fmaCol4Row3 = "";
            fmaCol5Row1 = "";
            fmaCol5Row2 = "";
            fmaCol5Row3 = "";
            fmaCommonMode = false;
            fmaCommonText = "";
            fmaSpecialMsg = "";
            fmaBrkText = "";
            fmaFlexLeft = "";
            fmaFlexRight = "";
            ilsIdent = "";
            ilsFreq = "";
            ilsDme = "";
        }
    }
}
