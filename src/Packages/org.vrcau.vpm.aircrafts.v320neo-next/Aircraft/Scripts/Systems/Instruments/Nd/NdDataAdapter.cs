using JetBrains.Annotations;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdDataAdapter : AbstractAvionicsBusClient
    {
        public bool isRightSide;

        [Header("Scene Dependencies")]
        public VAU320LocalAircraftSettings localAircraftSettings;

        [Header("Local Display State")]
        public bool isPowered = true;
        [Range(0.05f, 1.0f)] public float brightness = 1.0f;
        public float defaultSelfTestSec = 0f;
        public float modeChangeDurationSec = 0.5f;
        public float rangeChangeDurationSec = 0.5f;

        [Header("Editor / QA Test Override")]
        public bool useTestOverride = false;
        public bool testIsColdDark = false;
        public bool testSelfTestActive = false;
        public bool testIsRoseVor = false;
        public int testEfisPageOverride = -1;
        public int testRangeIndex = 1;
        public bool testShowInnerTicks = true;
        public bool testDisableDeviationFlash = false;
        public bool testDisableWindArrow = false;

        public bool testHdgFail = false;
        public bool testVorFail = false;
        public bool testVor1RxFail = false;
        public bool testVor2RxFail = false;
        public bool testAdf1RxFail = false;
        public bool testAdf2RxFail = false;
        public bool testDme1Fail = false;
        public bool testDme2Fail = false;
        public bool testLocFail = false;
        public bool testGsFail = false;
        public bool testModeChangeActive = false;
        public bool testRangeChangeActive = false;
        public bool testMapNotAvail = false;

        public float testHdgDeg = 300f;
        public float testTrkDeg = 305f;
        public float testSelHdgDeg = 320f;
        public bool testHeadingWindowDashed = false;

        public bool testGsValid = true;
        public float testGsKt = 390f;
        public bool testTasValid = true;
        public float testTasKt = 424f;

        public bool testWindValid = true;
        public float testWindFromDeg = 95f;
        public float testWindSpeedKt = 20f;

        public string testToWpt = "";
        public int testToWptBrgDeg = 0;
        public string testToWptEta = "";

        public int testVorSide = 1;
        public int testVorFreqKhz = 114200;
        public bool testVorCrsValid = true;
        public int testVorCrsDeg = 300;
        public float testVorDotsScreenDegOverride = -1f;
        public string testVorIdent = "SHA";
        public bool testVorSignalValid = true;
        public bool testVorTo = true;
        public bool testVorFrom = false;
        public float testVorCourseDevDeg = 0f;

        [Header("QA ROSE LS Overrides")]
        public int testIlsSide = 2;
        public int testIlsFreqKhz = 109500;
        public bool testIlsCrsValid = true;
        public bool testIlsCrsFail = false;
        public int testIlsCrsDeg = 348;
        public string testIlsIdent = "IAB";
        public bool testIlsBackCourse = false;
        public bool testIlsLocValid = true;
        public bool testIlsGsValid = true;
        public float testIlsLocDevDeg = 0.4f;
        public float testIlsGsDevDeg = -0.2f;
        public float testRaFt = 1000f;

        [Header("QA Bearing Pointers")]
        public byte testP1Selector = 2;
        public bool testP1Tuned = true;
        public bool testP1SignalValid = true;
        public bool testP1DmeValid = true;
        public int testP1FreqKhzOrHz = 114200;
        public string testP1Ident = "";
        public float testP1DmeNm = 18.4f;
        public float testP1RelBearingDeg = 0f;
        public byte testP1TuningSource = 1;

        public byte testP2Selector = 1;
        public bool testP2Tuned = true;
        public bool testP2SignalValid = true;
        public bool testP2DmeValid = false;
        public int testP2FreqKhzOrHz = 0;
        public string testP2Ident = "HS";
        public float testP2DmeNm = 0f;
        public float testP2RelBearingDeg = 305f;
        public byte testP2TuningSource = 1;

        [Header("QA Map Overlay Overrides")]
        public byte testFilterMode = 0;
        public bool testUseMapSymbolsOverride = false;
        // type: 0=vor, 1=vordme, 2=dme, 3=ndb, 4=wpt, 5=arpt
        public byte[] testMapSymbolTypes;
        public string[] testMapSymbolIdents;
        public float[] testMapSymbolXNm;
        public float[] testMapSymbolYNm;
        // color: 0=lsMagenta, 1=cyan, 2=white
        public byte[] testMapSymbolColors;

        // Runtime Output State
        [HideInInspector] public bool powered;
        [HideInInspector] public bool selfTestActive;
        [HideInInspector] public int pageMode;
        [HideInInspector] public bool isRoseNav;
        [HideInInspector] public bool isRoseVor;
        [HideInInspector] public bool isRoseLs;
        [HideInInspector] public bool isArc;
        [HideInInspector] public int rangeIndex;
        [HideInInspector] public float rangeNm;
        [HideInInspector] public bool showInnerTicks;
        [HideInInspector] public byte filterMode;

        [HideInInspector] public bool hdgValid;
        [HideInInspector] public float hdgDeg;
        [HideInInspector] public float trkDeg;
        [HideInInspector] public float selHdgDeg;
        [HideInInspector] public bool showHdgBug;

        [HideInInspector] public bool gsValid;
        [HideInInspector] public int gsKt;
        [HideInInspector] public bool tasValid;
        [HideInInspector] public int tasKt;

        [HideInInspector] public bool windValid;
        [HideInInspector] public int windFromDeg;
        [HideInInspector] public int windSpeedKt;
        [HideInInspector] public float windSpeedExactKt;
        [HideInInspector] public bool showWindArrow;

        [HideInInspector] public string toWpt = "";
        [HideInInspector] public int toWptBrgDeg;
        [HideInInspector] public string toWptEta = "";

        [HideInInspector] public int vorSide;
        [HideInInspector] public int vorFreqKhz;
        [HideInInspector] public bool vorCrsValid;
        [HideInInspector] public int vorCrsDeg;
        [HideInInspector] public float vorDotsScreenDegOverride;
        [HideInInspector] public string vorIdent = "";
        [HideInInspector] public bool vorSignalValid;
        [HideInInspector] public bool vorTo;
        [HideInInspector] public bool vorFrom;
        [HideInInspector] public float vorCourseDevDeg;
        [HideInInspector] public float vorCdiDotsClamped;

        [HideInInspector] public int ilsSide;
        [HideInInspector] public int ilsFreqKhz;
        [HideInInspector] public bool ilsCrsValid;
        [HideInInspector] public bool ilsCrsFail;
        [HideInInspector] public int ilsCrsDeg;
        [HideInInspector] public string ilsIdent = "";
        [HideInInspector] public bool ilsBackCourse;
        [HideInInspector] public bool ilsLocValid;
        [HideInInspector] public bool ilsGsValid;
        [HideInInspector] public float ilsLocDevDeg;
        [HideInInspector] public float ilsGsDevDeg;
        [HideInInspector] public float ilsLocDotsClamped;
        [HideInInspector] public float ilsGsDotsClamped;
        [HideInInspector] public bool ilsLocExcessFlashOn;
        [HideInInspector] public bool ilsGsExcessFlashOn;
        [HideInInspector] public float raFt;

        [HideInInspector] public byte p1Selector;
        [HideInInspector] public bool p1Tuned;
        [HideInInspector] public bool p1SignalValid;
        [HideInInspector] public bool p1DmeValid;
        [HideInInspector] public int p1FreqKhzOrHz;
        [HideInInspector] public string p1Ident = "";
        [HideInInspector] public float p1DmeNm;
        [HideInInspector] public float p1RelBearingDeg;
        [HideInInspector] public byte p1TuningSource;

        [HideInInspector] public byte p2Selector;
        [HideInInspector] public bool p2Tuned;
        [HideInInspector] public bool p2SignalValid;
        [HideInInspector] public bool p2DmeValid;
        [HideInInspector] public int p2FreqKhzOrHz;
        [HideInInspector] public string p2Ident = "";
        [HideInInspector] public float p2DmeNm;
        [HideInInspector] public float p2RelBearingDeg;
        [HideInInspector] public byte p2TuningSource;

        [HideInInspector] public int tunedVor1Idx = -1;
        [HideInInspector] public int tunedVor2Idx = -1;
        [HideInInspector] public int tunedAdf1Idx = -1;
        [HideInInspector] public float acftWorldX;
        [HideInInspector] public float acftWorldZ;

        [HideInInspector] public bool hdgFlagVisible;
        [HideInInspector] public bool vorFlagVisible;
        [HideInInspector] public bool locFlagVisible;
        [HideInInspector] public bool gsFlagVisible;
        [HideInInspector] public bool p1RxFlagVisible;
        [HideInInspector] public bool p2RxFlagVisible;
        [HideInInspector] public bool p1DmeFlagVisible;
        [HideInInspector] public bool p2DmeFlagVisible;
        [HideInInspector] public int centerMsgState;

        private bool _idsResolved;
        private AvionicsBusByteDataIds _pageId;
        private AvionicsBusByteDataIds _rangeId;
        private AvionicsBusByteDataIds _filterId;
        private AvionicsBusByteDataIds _vorAdf1Id;
        private AvionicsBusByteDataIds _vorAdf2Id;
        private AvionicsBusByteDataIds _mainVorStatusId;
        private AvionicsBusIntDataIds _mainVorFreqKhzId;
        private AvionicsBusIntDataIds _mainVorCourseId;
        private AvionicsBusStringDataIds _mainVorIdentId;
        private AvionicsBusFloatDataIds _mainVorCourseDevId;

        private float _selfTestRemaining;
        private bool _prevHdgFail;
        private float _hdgFailTimer;
        private bool _prevVorFail;
        private float _vorFailTimer;
        private bool _prevLocFail;
        private float _locFailTimer;
        private bool _prevGsFail;
        private float _gsFailTimer;
        private bool _prevP1RxFail;
        private float _p1RxFailTimer;
        private bool _prevP2RxFail;
        private float _p2RxFailTimer;
        private bool _prevP1DmeFail;
        private float _p1DmeFailTimer;
        private bool _prevP2DmeFail;
        private float _p2DmeFailTimer;

        private bool _prevLocExcess;
        private float _locExcessTimer;
        private bool _prevGsExcess;
        private float _gsExcessTimer;

        private bool _prevModeChangeActive;
        private float _modeChangeHoldSec;
        private bool _prevRangeChangeActive;
        private float _rangeChangeHoldSec;

        private bool _hasLivePrev;
        private byte _lastLivePage;
        private int _lastLiveRange;
        private float _liveModeChangeRemaining;
        private float _liveRangeChangeRemaining;

        protected override void _OnAvionicsBusStart()
        {
            ResolveIds();
            if (localAircraftSettings == null)
            {
                localAircraftSettings = GetComponentInParent<VAU320LocalAircraftSettings>();
            }
            _selfTestRemaining = defaultSelfTestSec;
        }

        private void ResolveIds()
        {
            if (_idsResolved) return;
            _idsResolved = true;

            if (isRightSide)
            {
                _pageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage;
                _rangeId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayRange;
                _filterId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayFilter;
                _vorAdf1Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector;
                _vorAdf2Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector2;

                _mainVorStatusId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags;
                _mainVorFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveFrequencyKhz;
                _mainVorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveCourseDeg;
                _mainVorIdentId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity;
                _mainVorCourseDevId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_CourseDeviationDeg;
            }
            else
            {
                _pageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage;
                _rangeId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayRange;
                _filterId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayFilter;
                _vorAdf1Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector;
                _vorAdf2Id = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector2;

                _mainVorStatusId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags;
                _mainVorFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveFrequencyKhz;
                _mainVorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveCourseDeg;
                _mainVorIdentId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity;
                _mainVorCourseDevId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_CourseDeviationDeg;
            }
        }

        public void _ResetTimers()
        {
            _prevHdgFail = false; _hdgFailTimer = 0f;
            _prevVorFail = false; _vorFailTimer = 0f;
            _prevLocFail = false; _locFailTimer = 0f;
            _prevGsFail = false; _gsFailTimer = 0f;
            _prevP1RxFail = false; _p1RxFailTimer = 0f;
            _prevP2RxFail = false; _p2RxFailTimer = 0f;
            _prevP1DmeFail = false; _p1DmeFailTimer = 0f;
            _prevP2DmeFail = false; _p2DmeFailTimer = 0f;
            _prevLocExcess = false; _locExcessTimer = 0f;
            _prevGsExcess = false; _gsExcessTimer = 0f;
            _prevModeChangeActive = false; _modeChangeHoldSec = 0f;
            _prevRangeChangeActive = false; _rangeChangeHoldSec = 0f;
            _hasLivePrev = false;
            _liveModeChangeRemaining = 0f;
            _liveRangeChangeRemaining = 0f;
        }

        private void ApplyPageMode(int efisPage)
        {
            if (efisPage == (int)NavigationDisplayPage.Ils)
            {
                pageMode = NdUiHelpers.PageRoseLs;
            }
            else if (efisPage == (int)NavigationDisplayPage.Vor)
            {
                pageMode = NdUiHelpers.PageRoseVor;
            }
            else if (efisPage == (int)NavigationDisplayPage.Arc)
            {
                pageMode = NdUiHelpers.PageArc;
            }
            else
            {
                // Nav (2) and Plan (4) fallback to ROSE NAV
                pageMode = NdUiHelpers.PageRoseNav;
            }

            isRoseNav = pageMode == NdUiHelpers.PageRoseNav;
            isRoseVor = pageMode == NdUiHelpers.PageRoseVor;
            isRoseLs = pageMode == NdUiHelpers.PageRoseLs;
            isArc = pageMode == NdUiHelpers.PageArc;
        }

        public void _Sample(float elapsedSec)
        {
            ResolveIds();
            float dt = elapsedSec > 0f ? elapsedSec : 0f;

            if (useTestOverride)
            {
                SampleTestOverride(dt);
                return;
            }

            if (_avionicsBus == null)
            {
                powered = false;
                selfTestActive = false;
                return;
            }

            powered = isPowered;
            if (!powered)
            {
                selfTestActive = false;
                _selfTestRemaining = defaultSelfTestSec;
                _hasLivePrev = false;
                _liveModeChangeRemaining = 0f;
                _liveRangeChangeRemaining = 0f;
                return;
            }

            if (_selfTestRemaining > 0f)
            {
                _selfTestRemaining -= dt;
                if (_selfTestRemaining < 0f) _selfTestRemaining = 0f;
            }
            selfTestActive = _selfTestRemaining > 0f;

            byte page = _ReadByte(_pageId);
            ApplyPageMode((int)page);

            filterMode = _ReadByte(_filterId);
            rangeIndex = Mathf.Clamp((int)_ReadByte(_rangeId), 0, 5);
            rangeNm = NdUiHelpers.RangeNmFromIndex(rangeIndex);
            showInnerTicks = isRoseVor || isRoseLs || rangeIndex <= 1;

            if (selfTestActive)
            {
                _hasLivePrev = false;
                _liveModeChangeRemaining = 0f;
                _liveRangeChangeRemaining = 0f;
            }
            else if (!_hasLivePrev)
            {
                _hasLivePrev = true;
                _lastLivePage = page;
                _lastLiveRange = rangeIndex;
            }
            else
            {
                if (_liveModeChangeRemaining > 0f)
                {
                    _liveModeChangeRemaining -= dt;
                    if (_liveModeChangeRemaining < 0f) _liveModeChangeRemaining = 0f;
                }
                if (_liveRangeChangeRemaining > 0f)
                {
                    _liveRangeChangeRemaining -= dt;
                    if (_liveRangeChangeRemaining < 0f) _liveRangeChangeRemaining = 0f;
                }
                if (page != _lastLivePage)
                {
                    _lastLivePage = page;
                    _liveModeChangeRemaining = modeChangeDurationSec;
                }
                if (rangeIndex != _lastLiveRange)
                {
                    _lastLiveRange = rangeIndex;
                    _liveRangeChangeRemaining = rangeChangeDurationSec;
                }
            }

            int alignState = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_ADIRS_AlignmentState);
            // TODO: remove || true once ADIRU alignment publisher is wired
            bool irOk = alignState >= 2 || true;
            bool hdgFail = !irOk;
            hdgValid = !selfTestActive && !hdgFail;
            hdgDeg = NdUiHelpers.Wrap360(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg)));
            trkDeg = NdUiHelpers.Wrap360(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg)));
            selHdgDeg = NdUiHelpers.Wrap360((float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg));
            bool hdgDashed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed);
            showHdgBug = hdgValid && !hdgDashed;

            gsValid = !selfTestActive;
            gsKt = Mathf.Clamp(Mathf.RoundToInt(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt))), 0, 999);
            tasValid = !selfTestActive;
            tasKt = Mathf.Clamp(Mathf.RoundToInt(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt))), 0, 999);

            Vector3 windMps = _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_ND_WindVector);
            float windHorizMps = Mathf.Sqrt(windMps.x * windMps.x + windMps.z * windMps.z);
            windSpeedExactKt = NdUiHelpers.SanitizeFinite(windHorizMps * NdUiHelpers.MetersPerSecondToKnots);
            windSpeedKt = Mathf.Clamp(Mathf.RoundToInt(windSpeedExactKt), 0, 999);
            windValid = !selfTestActive;
            if (windHorizMps > 0.01f)
            {
                windFromDeg = Mathf.RoundToInt(NdUiHelpers.Wrap360(Mathf.Atan2(windMps.x, windMps.z) * Mathf.Rad2Deg + 180f)) % 360;
            }
            else
            {
                windFromDeg = 0;
            }
            showWindArrow = hdgValid && windValid && windSpeedExactKt > 2.0f;

            // TODO: wire FMGC active waypoint (TO WPT / BRG / ETA) in LNAV phase
            toWpt = "";
            toWptBrgDeg = 0;
            toWptEta = "";

            vorSide = isRightSide ? 2 : 1;
            byte mainVorFlags = _ReadByte(_mainVorStatusId);
            vorFreqKhz = _ReadInt(_mainVorFreqKhzId);
            vorCrsDeg = Mathf.Clamp(_ReadInt(_mainVorCourseId), 0, 359);
            vorCrsValid = (mainVorFlags & (byte)VorStatusFlags.Tuned) != 0 && vorFreqKhz > 0;
            vorDotsScreenDegOverride = -1f;
            string mainIdent = _ReadString(_mainVorIdentId);
            vorIdent = mainIdent != null ? mainIdent : "";
            vorSignalValid = (mainVorFlags & (byte)VorStatusFlags.SignalValid) != 0;
            vorTo = (mainVorFlags & (byte)VorStatusFlags.To) != 0;
            vorFrom = (mainVorFlags & (byte)VorStatusFlags.From) != 0;
            vorCourseDevDeg = NdUiHelpers.SanitizeFinite(_ReadFloat(_mainVorCourseDevId));
            vorCdiDotsClamped = Mathf.Clamp(vorCourseDevDeg / NdUiHelpers.CdiDegPerDot, -NdUiHelpers.CdiMaxDotsFcom, NdUiHelpers.CdiMaxDotsFcom);

            // Cross-side ILS label (CAPT: ILS2, FO: ILS1); both temporarily read MMR_1
            // TODO: wire MMR_2 receiver for real cross-side ILS1/ILS2 routing
            ilsSide = isRightSide ? 1 : 2;
            byte mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            ilsFreqKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz);
            ilsCrsDeg = Mathf.Clamp(_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg), 0, 359);
            ilsCrsValid = (mmrFlags & (byte)MmrStatusFlags.Tuned) != 0 && ilsFreqKhz > 0;
            ilsCrsFail = false;
            string mmrIdent = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity);
            ilsIdent = mmrIdent != null ? mmrIdent : "";
            ilsBackCourse = (mmrFlags & (byte)MmrStatusFlags.BackCourse) != 0;
            ilsLocValid = !ilsBackCourse && (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0;
            ilsGsValid = !ilsBackCourse && (mmrFlags & (byte)MmrStatusFlags.GlideSlopeValid) != 0;
            ilsLocDevDeg = NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg));
            ilsGsDevDeg = NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg));
            ilsLocDotsClamped = Mathf.Clamp(ilsLocDevDeg / NdUiHelpers.LsLocDegPerDot, -NdUiHelpers.LsMaxDots, NdUiHelpers.LsMaxDots);
            ilsGsDotsClamped = Mathf.Clamp(ilsGsDevDeg / NdUiHelpers.LsGsDegPerDot, -NdUiHelpers.LsMaxDots, NdUiHelpers.LsMaxDots);
            raFt = NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude));

            p1Selector = _ReadByte(_vorAdf1Id);
            if (p1Selector == (byte)NavigationDisplayVorAdfSelector.Vor)
            {
                byte v1Flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags);
                p1Tuned = (v1Flags & (byte)VorStatusFlags.Tuned) != 0;
                p1SignalValid = (v1Flags & (byte)VorStatusFlags.SignalValid) != 0;
                p1DmeValid = (v1Flags & (byte)VorStatusFlags.DmeValid) != 0;
                p1FreqKhzOrHz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveFrequencyKhz);
                string v1Id = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity);
                p1Ident = v1Id != null ? v1Id : "";
                p1DmeNm = NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_DmeDistanceNm));
                p1RelBearingDeg = NdUiHelpers.Wrap360(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_RelativeBearingDeg)));
                p1TuningSource = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_ActiveTuningSource);
            }
            else if (p1Selector == (byte)NavigationDisplayVorAdfSelector.Adf)
            {
                byte a1Flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ADF_1_StatusFlags);
                p1Tuned = (a1Flags & (byte)AdfStatusFlags.Tuned) != 0;
                p1SignalValid = (a1Flags & (byte)AdfStatusFlags.SignalValid) != 0;
                p1DmeValid = false;
                p1FreqKhzOrHz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveFrequencyHz);
                string a1Id = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_ADF_1_Identity);
                p1Ident = a1Id != null ? a1Id : "";
                p1DmeNm = 0f;
                p1RelBearingDeg = NdUiHelpers.Wrap360(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADF_1_RelativeBearingDeg)));
                p1TuningSource = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ADF_1_ActiveTuningSource);
            }
            else
            {
                p1Tuned = false; p1SignalValid = false; p1DmeValid = false;
                p1FreqKhzOrHz = 0; p1Ident = ""; p1DmeNm = 0f; p1RelBearingDeg = 0f; p1TuningSource = 0;
            }

            p2Selector = _ReadByte(_vorAdf2Id);
            if (p2Selector == (byte)NavigationDisplayVorAdfSelector.Vor)
            {
                byte v2Flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags);
                p2Tuned = (v2Flags & (byte)VorStatusFlags.Tuned) != 0;
                p2SignalValid = (v2Flags & (byte)VorStatusFlags.SignalValid) != 0;
                p2DmeValid = (v2Flags & (byte)VorStatusFlags.DmeValid) != 0;
                p2FreqKhzOrHz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveFrequencyKhz);
                string v2Id = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity);
                p2Ident = v2Id != null ? v2Id : "";
                p2DmeNm = NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_DmeDistanceNm));
                p2RelBearingDeg = NdUiHelpers.Wrap360(NdUiHelpers.SanitizeFinite(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_RelativeBearingDeg)));
                p2TuningSource = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_ActiveTuningSource);
            }
            else
            {
                // TODO: wire ADF_2 receiver once added to AvionicsBus
                p2Tuned = false; p2SignalValid = false; p2DmeValid = false;
                p2FreqKhzOrHz = 0; p2Ident = ""; p2DmeNm = 0f; p2RelBearingDeg = 0f; p2TuningSource = 0;
            }

            tunedVor1Idx = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveNavaidIndex);
            tunedVor2Idx = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveNavaidIndex);
            tunedAdf1Idx = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveNavaidIndex);
            Vector3 wp = _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_ADIRS_IR_1_PositionWorld);
            acftWorldX = NdUiHelpers.SanitizeFinite(wp.x);
            acftWorldZ = NdUiHelpers.SanitizeFinite(wp.z);

            // TODO: wire discrete VOR/ADF/DME/LOC/G/S receiver fail flags on bus
            UpdateTimersAndFlags(dt, hdgFail, false, false, false, false, false, false, false,
                _liveModeChangeRemaining > 0f, _liveRangeChangeRemaining > 0f, false);
        }

        private void SampleTestOverride(float dt)
        {
            powered = !testIsColdDark;
            selfTestActive = powered && testSelfTestActive;
            if (!powered) return;

            if (testEfisPageOverride >= 0)
            {
                ApplyPageMode(testEfisPageOverride);
            }
            else if (testIsRoseVor)
            {
                ApplyPageMode((int)NavigationDisplayPage.Vor);
            }
            else
            {
                ApplyPageMode((int)NavigationDisplayPage.Nav);
            }

            filterMode = testFilterMode;
            rangeIndex = Mathf.Clamp(testRangeIndex, 0, 5);
            rangeNm = NdUiHelpers.RangeNmFromIndex(rangeIndex);
            showInnerTicks = isRoseVor || isRoseLs || (testShowInnerTicks && rangeIndex <= 1);

            hdgValid = !selfTestActive && !testHdgFail;
            hdgDeg = NdUiHelpers.Wrap360(testHdgDeg);
            trkDeg = NdUiHelpers.Wrap360(testTrkDeg);
            selHdgDeg = NdUiHelpers.Wrap360(testSelHdgDeg);
            showHdgBug = hdgValid && !testHeadingWindowDashed;

            gsValid = testGsValid;
            gsKt = Mathf.Clamp(Mathf.RoundToInt(testGsKt), 0, 999);
            tasValid = testTasValid;
            tasKt = Mathf.Clamp(Mathf.RoundToInt(testTasKt), 0, 999);

            windValid = testWindValid;
            windFromDeg = Mathf.RoundToInt(NdUiHelpers.Wrap360(testWindFromDeg)) % 360;
            windSpeedExactKt = testWindSpeedKt;
            windSpeedKt = Mathf.Clamp(Mathf.RoundToInt(testWindSpeedKt), 0, 999);
            showWindArrow = !testDisableWindArrow && hdgValid && windValid && windSpeedExactKt > 2.0f;

            toWpt = testToWpt != null ? testToWpt : "";
            toWptBrgDeg = Mathf.RoundToInt(NdUiHelpers.Wrap360(testToWptBrgDeg)) % 360;
            toWptEta = testToWptEta != null ? testToWptEta : "";

            vorSide = testVorSide == 2 ? 2 : 1;
            vorFreqKhz = testVorFreqKhz;
            vorCrsValid = testVorCrsValid;
            vorCrsDeg = Mathf.RoundToInt(NdUiHelpers.Wrap360(testVorCrsDeg)) % 360;
            vorDotsScreenDegOverride = testVorDotsScreenDegOverride;
            vorIdent = testVorIdent != null ? testVorIdent : "";
            vorSignalValid = testVorSignalValid;
            vorTo = testVorTo;
            vorFrom = testVorFrom;
            vorCourseDevDeg = testVorCourseDevDeg;
            vorCdiDotsClamped = Mathf.Clamp(vorCourseDevDeg / NdUiHelpers.CdiDegPerDot, -NdUiHelpers.CdiMaxDotsFcom, NdUiHelpers.CdiMaxDotsFcom);

            ilsSide = testIlsSide == 1 ? 1 : 2;
            ilsFreqKhz = testIlsFreqKhz;
            ilsCrsValid = testIlsCrsValid;
            ilsCrsFail = testIlsCrsFail;
            ilsCrsDeg = Mathf.RoundToInt(NdUiHelpers.Wrap360(testIlsCrsDeg)) % 360;
            ilsIdent = testIlsIdent != null ? testIlsIdent : "";
            ilsBackCourse = testIlsBackCourse;
            ilsLocValid = !ilsBackCourse && testIlsLocValid;
            ilsGsValid = !ilsBackCourse && testIlsGsValid;
            ilsLocDevDeg = testIlsLocDevDeg;
            ilsGsDevDeg = testIlsGsDevDeg;
            ilsLocDotsClamped = Mathf.Clamp(ilsLocDevDeg / NdUiHelpers.LsLocDegPerDot, -NdUiHelpers.LsMaxDots, NdUiHelpers.LsMaxDots);
            ilsGsDotsClamped = Mathf.Clamp(ilsGsDevDeg / NdUiHelpers.LsGsDegPerDot, -NdUiHelpers.LsMaxDots, NdUiHelpers.LsMaxDots);
            raFt = testRaFt;

            p1Selector = testP1Selector;
            p1Tuned = testP1Tuned;
            p1SignalValid = testP1SignalValid;
            p1DmeValid = p1Selector == (byte)NavigationDisplayVorAdfSelector.Vor && testP1DmeValid;
            p1FreqKhzOrHz = testP1FreqKhzOrHz;
            p1Ident = testP1Ident != null ? testP1Ident : "";
            p1DmeNm = testP1DmeNm;
            p1RelBearingDeg = NdUiHelpers.Wrap360(testP1RelBearingDeg);
            p1TuningSource = testP1TuningSource;

            p2Selector = testP2Selector;
            p2Tuned = testP2Tuned;
            p2SignalValid = testP2SignalValid;
            p2DmeValid = p2Selector == (byte)NavigationDisplayVorAdfSelector.Vor && testP2DmeValid;
            p2FreqKhzOrHz = testP2FreqKhzOrHz;
            p2Ident = testP2Ident != null ? testP2Ident : "";
            p2DmeNm = testP2DmeNm;
            p2RelBearingDeg = NdUiHelpers.Wrap360(testP2RelBearingDeg);
            p2TuningSource = testP2TuningSource;

            if (localAircraftSettings != null)
            {
                Vector3 wp = localAircraftSettings.transform.position;
                acftWorldX = wp.x;
                acftWorldZ = wp.z;
            }

            bool p1RxFail = p1Selector == (byte)NavigationDisplayVorAdfSelector.Vor ? testVor1RxFail
                          : p1Selector == (byte)NavigationDisplayVorAdfSelector.Adf ? testAdf1RxFail
                          : false;
            bool p2RxFail = p2Selector == (byte)NavigationDisplayVorAdfSelector.Vor ? testVor2RxFail
                          : p2Selector == (byte)NavigationDisplayVorAdfSelector.Adf ? testAdf2RxFail
                          : false;

            UpdateTimersAndFlags(
                dt,
                testHdgFail,
                testVorFail,
                testLocFail,
                testGsFail,
                p1RxFail,
                p2RxFail,
                p1Selector == (byte)NavigationDisplayVorAdfSelector.Vor && testDme1Fail,
                p2Selector == (byte)NavigationDisplayVorAdfSelector.Vor && testDme2Fail,
                testModeChangeActive,
                testRangeChangeActive,
                testMapNotAvail
            );
        }

        private void UpdateTimersAndFlags(
            float dt,
            bool hdgFail,
            bool vorFail,
            bool locFail,
            bool gsFail,
            bool p1RxFail,
            bool p2RxFail,
            bool p1DmeFail,
            bool p2DmeFail,
            bool modeChangeActive,
            bool rangeChangeActive,
            bool mapNotAvail)
        {
            StepTimer(hdgFail, ref _prevHdgFail, ref _hdgFailTimer, dt);
            StepTimer(vorFail, ref _prevVorFail, ref _vorFailTimer, dt);
            StepTimer(locFail, ref _prevLocFail, ref _locFailTimer, dt);
            StepTimer(gsFail, ref _prevGsFail, ref _gsFailTimer, dt);
            StepTimer(p1RxFail, ref _prevP1RxFail, ref _p1RxFailTimer, dt);
            StepTimer(p2RxFail, ref _prevP2RxFail, ref _p2RxFailTimer, dt);
            StepTimer(p1DmeFail, ref _prevP1DmeFail, ref _p1DmeFailTimer, dt);
            StepTimer(p2DmeFail, ref _prevP2DmeFail, ref _p2DmeFailTimer, dt);

            hdgFlagVisible = NdUiHelpers.IsFlagVisible(hdgFail, _hdgFailTimer);
            vorFlagVisible = isRoseVor && NdUiHelpers.IsFlagVisible(vorFail, _vorFailTimer);
            locFlagVisible = isRoseLs && NdUiHelpers.IsFlagVisible(locFail, _locFailTimer);
            gsFlagVisible = isRoseLs && NdUiHelpers.IsFlagVisible(gsFail, _gsFailTimer);
            p1RxFlagVisible = NdUiHelpers.IsFlagVisible(p1RxFail, _p1RxFailTimer);
            p2RxFlagVisible = NdUiHelpers.IsFlagVisible(p2RxFail, _p2RxFailTimer);
            p1DmeFlagVisible = NdUiHelpers.IsFlagVisible(p1DmeFail, _p1DmeFailTimer);
            p2DmeFlagVisible = NdUiHelpers.IsFlagVisible(p2DmeFail, _p2DmeFailTimer);

            bool locExcess = isRoseLs && ilsLocValid && Mathf.Abs(ilsLocDotsClamped) > NdUiHelpers.LsLocExcessDots && raFt > NdUiHelpers.LsLocExcessRaFt;
            bool gsExcess = isRoseLs && ilsGsValid && Mathf.Abs(ilsGsDotsClamped) > NdUiHelpers.LsGsExcessDots && raFt > NdUiHelpers.LsGsExcessRaFt;
            StepTimer(locExcess, ref _prevLocExcess, ref _locExcessTimer, dt);
            StepTimer(gsExcess, ref _prevGsExcess, ref _gsExcessTimer, dt);

            bool disableFlash = useTestOverride && testDisableDeviationFlash;
            ilsLocExcessFlashOn = (!locExcess || disableFlash) ? true : NdUiHelpers.IsFlashOn(true, _locExcessTimer);
            ilsGsExcessFlashOn = (!gsExcess || disableFlash) ? true : NdUiHelpers.IsFlashOn(true, _gsExcessTimer);

            StepTimer(modeChangeActive, ref _prevModeChangeActive, ref _modeChangeHoldSec, dt);
            StepTimer(rangeChangeActive, ref _prevRangeChangeActive, ref _rangeChangeHoldSec, dt);

            bool timedOut = (modeChangeActive && _modeChangeHoldSec > NdUiHelpers.TransitionFailSec)
                         || (rangeChangeActive && _rangeChangeHoldSec > NdUiHelpers.TransitionFailSec);

            if (mapNotAvail || timedOut) centerMsgState = 3;
            else if (modeChangeActive) centerMsgState = 1;
            else if (rangeChangeActive) centerMsgState = 2;
            else centerMsgState = 0;
        }

        private static void StepTimer(bool active, ref bool prevActive, ref float timer, float dt)
        {
            if (active && !prevActive)
            {
                timer = 0f;
            }
            else if (active)
            {
                timer += dt;
            }
            else
            {
                timer = 0f;
            }
            prevActive = active;
        }

        #region Legacy Cockpit Events

        private void SetNdPage(int pageIndex)
        {
            ResolveIds();
            if (_avionicsBus == null) return;
            int wrapped = ((pageIndex % 5) + 5) % 5;
            _WriteAndNotifyByte(_pageId, (byte)wrapped);
        }

        [PublicAPI]
        public void NDPageNextLocal()
        {
            ResolveIds();
            if (_avionicsBus == null) return;
            SetNdPage((int)_ReadByte(_pageId) + 1);
        }

        [PublicAPI]
        public void NDPagePrevLocal()
        {
            ResolveIds();
            if (_avionicsBus == null) return;
            SetNdPage((int)_ReadByte(_pageId) - 1);
        }

        [PublicAPI]
        public void NDPageChangeLocal()
        {
            ResolveIds();
            if (_avionicsBus == null) return;
            SetNdPage(((int)_ReadByte(_pageId) + 1) % 5);
        }

        [PublicAPI]
        public void ToggleVisibilityTypeCSTR() { ToggleFilter((byte)NavigationDisplayFilter.Constraint); }

        [PublicAPI]
        public void ToggleVisibilityTypeWPT() { ToggleFilter((byte)NavigationDisplayFilter.Waypoint); }

        [PublicAPI]
        public void ToggleVisibilityTypeVORD() { ToggleFilter((byte)NavigationDisplayFilter.VorDme); }

        [PublicAPI]
        public void ToggleVisibilityTypeNDB() { ToggleFilter((byte)NavigationDisplayFilter.Ndb); }

        [PublicAPI]
        public void ToggleVisibilityTypeAPPT() { ToggleFilter((byte)NavigationDisplayFilter.Airport); }

        private void ToggleFilter(byte target)
        {
            ResolveIds();
            if (_avionicsBus == null) return;
            byte cur = _ReadByte(_filterId);
            byte next = cur == target ? (byte)NavigationDisplayFilter.None : target;
            _WriteAndNotifyByte(_filterId, next);
        }

        #endregion
    }
}
