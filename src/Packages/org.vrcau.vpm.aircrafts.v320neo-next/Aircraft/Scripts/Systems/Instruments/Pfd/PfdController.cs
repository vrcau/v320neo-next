using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdController : AbstractDisplayUnit
    {
        private const float DIRTY_EPS = 0.001f;
        private const float VEC_DIRTY_EPS_SQ = 1e-6f;
        private const float INVALID_FLOAT = -1e9f;

        private const int ALT_LABEL_COUNT = 7;
        private const float ALT_MIN_FT = -2000f;
        private const float ALT_MAX_FT = 50000f;
        private const int ALT_MIN_STEP = -4;
        private const int ALT_MAX_STEP = 100;
        private const int ALT_HIGH_MAX_HUNDREDS = 500;
        private const int SPD_MAX_INT = 540;
        private const int MACH_MIN_H = 45;
        private const int MACH_MAX_H = 99;
        private const int QNH_MIN_HPA = 900;
        private const int QNH_MAX_HPA = 1099;
        private const int INHG_MIN_H = 2650;
        private const int INHG_MAX_H = 3250;
        private const int HDG_COUNT = 360;
        private const int VS_MAX_H = 99;
        private const int RA_MAX_STEP = 250;
        private const int METRIC_MAX_STEP = 1600;
        private const int SELFTEST_MAX_SEC = 99;

        private const float MACH_SHOW = 0.50f;
        private const float MACH_HIDE = 0.45f;
        private const float TREND_SHOW_KT = 2.0f;
        private const float TREND_HIDE_KT = 1.0f;

        private const float DECLUTTER_PITCH_UP_ENTER = 25.0f;
        private const float DECLUTTER_PITCH_UP_EXIT = 22.0f;
        private const float DECLUTTER_PITCH_DN_ENTER = -13.0f;
        private const float DECLUTTER_PITCH_DN_EXIT = -10.0f;
        private const float DECLUTTER_BANK_ENTER = 45.0f;
        private const float DECLUTTER_BANK_EXIT = 40.0f;

        private const float LS_PX_PER_DOT = 48.5f;
        private const float LS_HALF_THRESHOLD_DOTS = 2.0f;
        private const float LS_PEG_DOTS = 2.05f;
        private const float ALT_TAPE_HALF_H = 138.33f;
        private const float SPD_TAPE_HALF_H = 137.66f;
        private const float HDG_TAPE_HALF_W = 119.66f;
        private const float ROLL_ARC_R = 112.5f;
        private const float SIDESTICK_MAX_X = 93.67f;
        private const float SIDESTICK_MAX_Y = 72.67f;
        private const float SLIP_MAX_PX = 28.0f;

        private const float VSI_PIVOT_X = 528.72f;
        private const float VSI_PIVOT_Y = 260.33f;
        private const float VSI_TIP_X = 485.0f;
        private const float VSI_ZERO_Y = 260.33f;

        [Header("Data Source")]
        public PfdDataAdapter dataAdapter;

        [Header("EFIS Panel Green LEDs (Optional)")]
        public GameObject flightDirectionIndicator;
        public GameObject landingSystemIndicator;

        [Header("Layer A — Shader Materials (unique per DU)")]
        public Material adiMaterial;
        public Material speedTapeMaterial;
        public Material altTapeMaterial;
        public Material altDrum20Material;
        public Material headingTapeMaterial;
        public Material vsiNeedleMaterial;
        public Material screenMaterial;

        [Header("FMA 5x3 Grid")]
        public TextMeshProUGUI fmaCol1Row1;
        public TextMeshProUGUI fmaCol1Row2;
        public TextMeshProUGUI fmaCol1FlexLeft;
        public TextMeshProUGUI fmaCol1FlexRight;
        public TextMeshProUGUI fmaCol1Row3;
        public TextMeshProUGUI fmaCol2Row1;
        public TextMeshProUGUI fmaCol2Row1Srs;
        public TextMeshProUGUI fmaCol2Row1Left;
        public TextMeshProUGUI fmaCol2Row1Val;
        public TextMeshProUGUI fmaCol2Row2;
        public TextMeshProUGUI fmaCol3Row1;
        public TextMeshProUGUI fmaCol3Row2;
        public TextMeshProUGUI fmaCol4Row1;
        public TextMeshProUGUI fmaCol4Row2;
        public TextMeshProUGUI fmaCol4BaroLabel;
        public TextMeshProUGUI fmaCol4BaroVal;
        public TextMeshProUGUI fmaCol5Row1;
        public TextMeshProUGUI fmaCol5Row2;
        public TextMeshProUGUI fmaCol5Row3;
        public TextMeshProUGUI fmaCommonText;
        public TextMeshProUGUI fmaSpecialMsg;
        public TextMeshProUGUI fmaBrkText;
        public GameObject fmaCol1Row1Box;
        public GameObject fmaCol1FlexBox;
        public GameObject fmaCol1TogaBox;
        public GameObject fmaCol2Row1Box;
        public GameObject fmaCol3Row1Box;
        public GameObject fmaCol4BaroBox;
        public GameObject fmaCol5Row1Box;
        public GameObject fmaCol5Row2Box;
        public GameObject fmaCol5Row3Box;
        public GameObject fmaCommonBox;
        public GameObject fmaDiv1;
        public GameObject fmaBrkBox;

        [Header("ADI Elements")]
        public GameObject adiGroup;
        public GameObject rollScaleGroup;
        public Transform rollIndexPivot;
        public Transform betaTrapezoid;
        public Transform betaTarget;
        public float betaBaseY = 93.0f;
        public GameObject aircraftWings;
        public GameObject aircraftFixedDim;
        public GameObject aircraftCenterBg;
        public GameObject aircraftCenterFrame;
        public GameObject protNormalGroup;
        public GameObject protAltGroup;
        public Transform protPitchUpLeft;
        public Transform protPitchUpRight;
        public Transform protPitchDnLeft;
        public Transform protPitchDnRight;
        public Transform protBankLeft;
        public Transform protBankRight;
        public Transform protAltPitchUpLeft;
        public Transform protAltPitchUpRight;
        public Transform protAltPitchDnLeft;
        public Transform protAltPitchDnRight;
        public Transform protAltBankLeft;
        public Transform protAltBankRight;
        public GameObject sidestickGroup;
        public Transform sidestickCross;
        public GameObject fdGroup;
        public Transform fdBarH;
        public Transform fdBarV;
        public Transform fdYawBar;
        public GameObject birdGroup;
        public Transform fpvBird;
        public Transform fpdCircle;
        public Transform raPivot;
        public TextMeshProUGUI raText;

        [Header("Speed Tape Elements")]
        public GameObject spdGroup;
        public Transform spdTargetBugCyan;
        public Transform spdTargetBugMagenta;
        public GameObject spdTrendGroup;
        public RectTransform spdTrendLine;
        public Transform spdTrendHead;
        public Transform spdV1Marker;
        public TextMeshProUGUI spdV1OverflowText;
        public Transform spdVrMarker;
        public Transform spdGreenDotMarker;
        public Transform spdVfeNextMarker;
        public Transform spdFMarker;
        public Transform spdSMarker;
        public TextMeshProUGUI spdOverflowTopText;
        public TextMeshProUGUI spdOverflowBotText;
        public TextMeshProUGUI machText;

        [Header("Altitude Tape Elements")]
        public GameObject altGroup;
        public GameObject altBordersGroup;
        public Transform[] altLabelTransforms;
        public TextMeshProUGUI[] altLabelTexts;
        public GameObject[] altChevronObjects;
        public Transform altTargetBugCyan;
        public Transform altTargetBugMagenta;
        public Transform altTargetBugWhite;
        public GameObject altTargetOnScaleBg;
        public TextMeshProUGUI altTargetOnScaleText;
        public RectTransform altGroundRefBar;
        public GameObject altBoxBg;
        public RawImage altDrum20RawImage;
        public GameObject altBoxBorderYellow;
        public Image altBoxBorderYellowImg;
        public GameObject altBoxBorderAmber;
        public TextMeshProUGUI altHighDigitsText;
        public GameObject altNegBadge;
        public TextMeshProUGUI altTargetTopText;
        public TextMeshProUGUI altTargetBottomText;
        public GameObject metricAltTopGroup;
        public TextMeshProUGUI metricAltTopText;
        public GameObject metricAltBottomBox;
        public TextMeshProUGUI metricAltBottomText;
        public GameObject baroStdBox;
        public GameObject baroQnhBox;
        public TextMeshProUGUI baroQnhText;

        [Header("VSI Elements")]
        public GameObject vsiGroup;
        public GameObject vsiReadoutGroup;
        public TextMeshProUGUI vsiReadoutText;

        [Header("Heading Tape Elements")]
        public GameObject hdgGroup;
        public Transform hdgBugCyan;
        public Transform hdgBugMagenta;
        public Transform hdgIlsDagger;
        public GameObject hdgLubber;
        public Transform hdgTrackDiamond;
        public TextMeshProUGUI hdgOverflowLeftText;
        public TextMeshProUGUI hdgOverflowRightText;

        [Header("LS Scales & ILS Block")]
        public GameObject lsLocGroup;
        public Transform lsLocDiamond;
        public GameObject lsLocDiamondFull;
        public GameObject lsLocDiamondHalf;
        public GameObject lsGsGroup;
        public Transform lsGsDiamond;
        public GameObject lsGsDiamondFull;
        public GameObject lsGsDiamondHalf;
        public GameObject ilsBlockGroup;
        public TextMeshProUGUI ilsIdentText;
        public TextMeshProUGUI ilsFreqText;
        public TextMeshProUGUI ilsDmeText;

        [Header("Flags & Overlays")]
        public GameObject flagAtt;
        public GameObject flagAttReset;
        public GameObject flagSpd;
        public GameObject flagAlt;
        public GameObject flagHdg;
        public GameObject flagVs;
        public GameObject flagLoc;
        public GameObject flagGs;
        public GameObject selfTestOverlay;
        public GameObject coldDarkOverlay;

        private bool _initialized;
        private int _idParams0;
        private int _idParams1;
        private int _idCapParams;
        private int _idLadderParams;
        private int _idHdgTickParams;
        private int _idBandParams0;
        private int _idBandParams1;
        private int _idBandFlags;
        private int _idMdaBgParams;
        private int _idNeedleColor;
        private int _idNeedleParams;
        private int _idStyleParams;
        private int _idColor;

        private Color _colGreen;
        private Color _colAmber;
        private Color _colYellow;
        private Color _colCyan;
        private Color _colMagenta;
        private Color _colWhite;

        private string[] _spd3Table;
        private string[] _altPadded3Table;
        private string[] _absHundredsTable;
        private string[] _flTable;
        private string[] _altTargetTable;
        private string[] _machTable;
        private string[] _qnhTable;
        private string[] _inHgTable;
        private string[] _hdg3Table;
        private string[] _vs2Table;
        private string[] _raTable;
        private string[] _raLowTable;
        private string[] _metricAltTable;
        private string[] _selfTestSecTable;

        private bool _hasLast;
        private bool _machVisible;
        private bool _trendVisible;
        private bool _pitchDecluttered;
        private bool _bankDecluttered;
        private float _blinkAccum;

        private Vector4 _lastAdiParams0;
        private Vector4 _lastAdiCapParams;
        private Vector4 _lastAdiLadderParams;
        private Vector4 _lastAdiHdgTickParams;
        private Vector4 _lastSpdParams0;
        private Vector4 _lastSpdParams1;
        private Vector4 _lastSpdBand0;
        private Vector4 _lastSpdBand1;
        private Vector4 _lastSpdBandFlags;
        private Vector4 _lastAltTapeParams0;
        private Vector4 _lastAltDrumParams0;
        private Vector4 _lastAltMdaParams;
        private Vector4 _lastHdgParams0;
        private Vector4 _lastVsiNeedleParams;
        private Vector4 _lastVsiStyleParams;
        private bool _lastVsiAmber;
        private float _lastBrightness;

        private bool _lastFdLed;
        private bool _lastLsLed;
        private bool _lastColdDark;
        private bool _lastSelfTest;
        private int _lastSelfTestSec;
        private bool _lastAdiGroup;
        private bool _lastSpdGroup;
        private bool _lastAltGroup;
        private bool _lastHdgGroup;
        private bool _lastVsiGroup;
        private bool _lastRollScale;
        private bool _lastProtNorm;
        private bool _lastProtAlt;
        private bool _lastSidestick;
        private bool _lastFdGroup;
        private bool _lastBirdGroup;
        private bool _lastFpdActive;
        private bool _lastRaActive;
        private int _lastRaIdx;
        private bool _lastRaAmber;
        private float _lastRaRollDeg;
        private float _lastRollDeg;
        private float _lastBetaX;
        private float _lastPitchForProt;
        private float _lastStickX;
        private float _lastStickY;
        private float _lastFdHY;
        private float _lastFdVX;
        private bool _lastFdHActive;
        private bool _lastFdVActive;
        private bool _lastFdYawActive;
        private float _lastFdYawX;
        private float _lastFpvX;
        private float _lastFpvY;
        private float _lastFpdX;
        private float _lastFpdY;
        private bool _lastWingsDim;
        private bool _lastWingsDimAlt;
        private bool _lastAcCenterBg;
        private bool _lastAcCenterFrame;
        private bool _lastProtUpVis;
        private bool _lastProtDnVis;

        private bool _lastSpdTrend;
        private float _lastSpdTrendPx;
        private bool _lastSpdTopActive;
        private bool _lastSpdBotActive;
        private int _lastSpdTopVal;
        private int _lastSpdBotVal;
        private bool _lastSpdBugCyan;
        private bool _lastSpdBugMag;
        private float _lastSpdBugY;
        private bool _lastMachActive;
        private int _lastMachIdx;
        private float _lastV1Y;
        private float _lastVrY;
        private float _lastGdY;
        private float _lastVfeY;
        private float _lastFY;
        private float _lastSY;
        private bool _lastV1Act;
        private bool _lastVrAct;
        private bool _lastV1OvfAct;
        private int _lastV1OvfVal;
        private bool _lastGdAct;
        private bool _lastVfeAct;
        private bool _lastFAct;
        private bool _lastSAct;

        private int _lastAltCenterStep;
        private float[] _lastAltLabelY;
        private bool[] _lastAltLabelAct;
        private int[] _lastAltLabelIdx;
        private bool[] _lastAltChevAct;
        private bool _lastAltBugCyan;
        private bool _lastAltBugMag;
        private bool _lastAltBugWhite;
        private bool _lastAltTgtOnBg;
        private int _lastAltTgtOnIdx;
        private int _lastAltTgtOnColor;
        private float _lastAltTgtOnBgY;
        private float _lastAltBugY;
        private bool _lastAltGndBar;
        private float _lastAltGndBarY;
        private float _lastAltGndBarH;
        private bool _lastAltBoxYellow;
        private bool _lastAltBoxAmber;
        private float _lastAltBoxYellowAlpha;
        private int _altAlertState;
        private float _lastAlertTargetAlt;
        private float _prevAltErr;
        private bool _lastAltHighAct;
        private bool _lastAltHighAmber;
        private bool _lastAltDrumAmber;
        private int _lastAltHighIdx;
        private bool _lastAltNeg;
        private bool _lastAltTargetTopAct;
        private bool _lastAltTargetBotAct;
        private bool _lastAltTargetStd;
        private bool _lastAltTargetGs;
        private bool _lastAltTargetMag;
        private int _lastAltTargetIdx;
        private bool _lastMetricTopAct;
        private bool _lastMetricBotAct;
        private int _lastMetricIdx;
        private int _lastMetricTgtIdx;
        private bool _lastFmaAthrActive;
        private bool _lastBaroStdAct;
        private bool _lastBaroQnhAct;
        private int _lastBaroQnhIdx;
        private bool _lastBaroInHg;

        private bool _lastVsiReadoutAct;
        private float _lastVsiReadoutY;
        private int _lastVsiIdx;
        private bool _lastVsiReadoutAmber;

        private bool _lastHdgBugCyan;
        private bool _lastHdgBugMag;
        private float _lastHdgBugX;
        private bool _lastHdgIlsAct;
        private float _lastHdgIlsX;
        private bool _lastHdgLubber;
        private bool _lastHdgTrkAct;
        private float _lastHdgTrkX;
        private bool _lastHdgOvfLAct;
        private bool _lastHdgOvfRAct;
        private int _lastHdgOvfVal;

        private bool _lastLsLocGrp;
        private bool _lastLsLocDiam;
        private bool _lastLsLocHalf;
        private bool _lastLsLocPegPos;
        private float _lastLsLocX;
        private bool _lastLsGsGrp;
        private bool _lastLsGsDiam;
        private bool _lastLsGsHalf;
        private bool _lastLsGsPegPos;
        private float _lastLsGsY;
        private bool _lastIlsGrp;
        private string _lastIlsIdent;
        private string _lastIlsFreq;
        private string _lastIlsDme;

        private bool _lastFlagAtt;
        private bool _lastFlagAttReset;
        private bool _lastFlagSpd;
        private bool _lastFlagAlt;
        private bool _lastFlagHdg;
        private bool _lastFlagVs;
        private bool _lastFlagLoc;
        private bool _lastFlagGs;

        private string _lastFmaC1R1;
        private string _lastFmaC1R2;
        private string _lastFmaFlexL;
        private string _lastFmaFlexR;
        private string _lastFmaC1R3;
        private string _lastFmaC2R1;
        private string _lastFmaC2R2;
        private string _lastFmaC3R1;
        private string _lastFmaC3R2;
        private string _lastFmaC4R1;
        private string _lastFmaC4R2;
        private string _lastFmaC4BL;
        private string _lastFmaC4BV;
        private string _lastFmaC5R1;
        private string _lastFmaC5R2;
        private string _lastFmaC5R3;
        private string _lastFmaCommon;
        private string _lastFmaSpecial;
        private string _lastFmaBrk;
        private bool _lastFmaC1Box;
        private bool _lastFmaFlexBox;
        private bool _lastFmaTogaBox;
        private bool _lastFmaC2Box;
        private bool _lastFmaC3Box;
        private bool _lastFmaC4Box;
        private bool _lastFmaC5R1Box;
        private bool _lastFmaC5R2Box;
        private bool _lastFmaC5R3Box;
        private bool _lastFmaCommonBox;
        private bool _lastFmaDiv1;
        private bool _lastFmaBrkBox;
        private int _lastFmaBrkRow;
        private bool _lastFmaC1R1White;
        private bool _lastFmaC2R1Srs;
        private bool _lastFmaC2R1Left;
        private string _lastFmaC2R1LeftText;
        private string _lastFmaC2R1Val;
        private bool _lastAltBordersAct;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            _idParams0 = VRCShader.PropertyToID("_Params0");
            _idParams1 = VRCShader.PropertyToID("_Params1");
            _idCapParams = VRCShader.PropertyToID("_CapParams");
            _idLadderParams = VRCShader.PropertyToID("_LadderParams");
            _idHdgTickParams = VRCShader.PropertyToID("_HdgTickParams");
            _idBandParams0 = VRCShader.PropertyToID("_BandParams0");
            _idBandParams1 = VRCShader.PropertyToID("_BandParams1");
            _idBandFlags = VRCShader.PropertyToID("_BandFlags");
            _idMdaBgParams = VRCShader.PropertyToID("_MdaBgParams");
            _idNeedleColor = VRCShader.PropertyToID("_NeedleColor");
            _idNeedleParams = VRCShader.PropertyToID("_NeedleParams");
            _idStyleParams = VRCShader.PropertyToID("_StyleParams");
            _idColor = VRCShader.PropertyToID("_Color");

            _colGreen = new Color(0f, 1f, 0f, 1f);
            _colAmber = new Color(230f / 255f, 128f / 255f, 0f, 1f);
            _colYellow = new Color(1f, 1f, 0f, 1f);
            _colCyan = new Color(0f, 1f, 1f, 1f);
            _colMagenta = new Color(201f / 255f, 117f / 255f, 201f / 255f, 1f);
            _colWhite = Color.white;

            _spd3Table = BuildPadded3Table(SPD_MAX_INT + 1);
            _altPadded3Table = BuildPadded3Table(501);
            _absHundredsTable = BuildIntTable(0, ALT_HIGH_MAX_HUNDREDS);
            _flTable = BuildFlTable(ALT_HIGH_MAX_HUNDREDS);
            _altTargetTable = BuildAltTargetTable(ALT_HIGH_MAX_HUNDREDS);
            _machTable = BuildMachTable(MACH_MIN_H, MACH_MAX_H);
            _qnhTable = BuildIntTable(QNH_MIN_HPA, QNH_MAX_HPA);
            _inHgTable = BuildInHgTable(INHG_MIN_H, INHG_MAX_H);
            _hdg3Table = BuildPadded3Table(HDG_COUNT);
            _vs2Table = BuildPadded2Table(VS_MAX_H + 1);
            _raTable = BuildRaTable(RA_MAX_STEP);
            _raLowTable = BuildIntTable(0, 50);
            _metricAltTable = BuildMetricTable(METRIC_MAX_STEP);
            _selfTestSecTable = BuildIntTable(0, SELFTEST_MAX_SEC);

            _lastAltLabelY = new float[ALT_LABEL_COUNT];
            _lastAltLabelAct = new bool[ALT_LABEL_COUNT];
            _lastAltLabelIdx = new int[ALT_LABEL_COUNT];
            _lastAltChevAct = new bool[ALT_LABEL_COUNT];

            ResetSentinels();
        }

        private void ResetSentinels()
        {
            _hasLast = false;
            _lastHasLastSentinel();
        }

        private void _lastHasLastSentinel()
        {
            _lastRaRollDeg = INVALID_FLOAT;
            _lastAdiLadderParams = new Vector4(-1f, -1f, -1f, -1f);
            _lastSpdBand0 = Vector4.zero;
            _lastSpdBand1 = Vector4.zero;
            _lastV1OvfVal = int.MinValue;
            _lastMetricTgtIdx = int.MinValue;
            _lastBrightness = INVALID_FLOAT;
            _lastRollDeg = INVALID_FLOAT;
            _lastBetaX = INVALID_FLOAT;
            _lastPitchForProt = INVALID_FLOAT;
            _lastStickX = INVALID_FLOAT;
            _lastStickY = INVALID_FLOAT;
            _lastFdHY = INVALID_FLOAT;
            _lastFdVX = INVALID_FLOAT;
            _lastFdYawX = INVALID_FLOAT;
            _lastFpvX = INVALID_FLOAT;
            _lastFpvY = INVALID_FLOAT;
            _lastFpdX = INVALID_FLOAT;
            _lastFpdY = INVALID_FLOAT;
            _lastSpdTrendPx = INVALID_FLOAT;
            _lastSpdBugY = INVALID_FLOAT;
            _lastV1Y = INVALID_FLOAT;
            _lastVrY = INVALID_FLOAT;
            _lastGdY = INVALID_FLOAT;
            _lastVfeY = INVALID_FLOAT;
            _lastFY = INVALID_FLOAT;
            _lastSY = INVALID_FLOAT;
            _lastAltBugY = INVALID_FLOAT;
            _lastAltGndBarY = INVALID_FLOAT;
            _lastAltGndBarH = INVALID_FLOAT;
            _lastVsiReadoutY = INVALID_FLOAT;
            _lastHdgBugX = INVALID_FLOAT;
            _lastHdgIlsX = INVALID_FLOAT;
            _lastHdgTrkX = INVALID_FLOAT;
            _lastLsLocX = INVALID_FLOAT;
            _lastLsGsY = INVALID_FLOAT;

            _lastSelfTestSec = int.MinValue;
            _lastRaIdx = int.MinValue;
            _lastSpdTopVal = int.MinValue;
            _lastSpdBotVal = int.MinValue;
            _lastMachIdx = int.MinValue;
            _lastAltCenterStep = int.MinValue;
            _lastAltHighIdx = int.MinValue;
            _lastAltTargetIdx = int.MinValue;
            _lastMetricIdx = int.MinValue;
            _lastAltTgtOnIdx = int.MinValue;
            _lastAltTgtOnColor = -1;
            _lastAltTgtOnBgY = INVALID_FLOAT;
            _lastAltBoxYellowAlpha = INVALID_FLOAT;
            _lastAlertTargetAlt = INVALID_FLOAT;
            _altAlertState = 0;
            _prevAltErr = INVALID_FLOAT;
            _lastBaroQnhIdx = int.MinValue;
            _lastVsiIdx = int.MinValue;
            _lastHdgOvfVal = int.MinValue;

            _lastIlsIdent = null;
            _lastIlsFreq = null;
            _lastIlsDme = null;
            _lastFmaC1R1 = null;
            _lastFmaC1R2 = null;
            _lastFmaFlexL = null;
            _lastFmaFlexR = null;
            _lastFmaC1R3 = null;
            _lastFmaBrkRow = -1;
            _lastFmaC2R1 = null;
            _lastFmaC2R2 = null;
            _lastFmaC3R1 = null;
            _lastFmaC3R2 = null;
            _lastFmaC4R1 = null;
            _lastFmaC4R2 = null;
            _lastFmaC4BL = null;
            _lastFmaC4BV = null;
            _lastFmaC5R1 = null;
            _lastFmaC5R2 = null;
            _lastFmaC5R3 = null;
            _lastFmaCommon = null;
            _lastFmaC2R1LeftText = null;
            _lastFmaC2R1Val = null;
            _lastFmaSpecial = null;
            _lastFmaBrk = null;

            if (_lastAltLabelY != null)
            {
                for (int i = 0; i < _lastAltLabelY.Length; i++)
                {
                    _lastAltLabelY[i] = INVALID_FLOAT;
                    _lastAltLabelIdx[i] = int.MinValue;
                }
            }
        }

        public override void _ForceRefresh()
        {
            EnsureInit();
            ResetSentinels();
        }

        public override bool _TickDisplay(float elapsed)
        {
            EnsureInit();
            if (dataAdapter == null) return false;

            if (elapsed > 0f)
            {
                _blinkAccum += elapsed;
            }
            bool blinkOn = (((int)Mathf.Floor(_blinkAccum * 2.0f)) & 1) == 0;

            dataAdapter._Sample(elapsed);

            bool force = !_hasLast;
            bool dirty = false;

            bool powered = dataAdapter.powered;
            bool selfTest = powered && dataAdapter.selfTestActive;
            bool active = powered && !selfTest;
            bool attValid = active && dataAdapter.attValid;
            bool spdValid = active && dataAdapter.spdValid;
            bool altValid = active && dataAdapter.altValid;
            bool hdgValid = active && dataAdapter.hdgValid;
            bool vsValid = active && dataAdapter.vsValid;
            bool lsOn = active && dataAdapter.lsActive;
            bool locValid = lsOn && dataAdapter.locValid;
            bool gsValid = lsOn && dataAdapter.gsValid;
            bool fdOn = active && dataAdapter.fdActive;

            if (SetActiveIfChanged(flightDirectionIndicator, ref _lastFdLed, powered && dataAdapter.fdActive, force)) dirty = true;
            if (SetActiveIfChanged(landingSystemIndicator, ref _lastLsLed, powered && dataAdapter.lsActive, force)) dirty = true;

            float brt = powered ? Mathf.Clamp(dataAdapter.brightness, 0.05f, 1.0f) : 0f;
            if (screenMaterial != null && (force || Mathf.Abs(brt - _lastBrightness) > DIRTY_EPS))
            {
                _lastBrightness = brt;
                screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
            }

            if (SetActiveIfChanged(coldDarkOverlay, ref _lastColdDark, !powered, force)) dirty = true;
            if (SetActiveIfChanged(selfTestOverlay, ref _lastSelfTest, selfTest, force)) dirty = true;

            dirty |= TickFma(active, force);
            dirty |= TickAdi(active, attValid, force);
            dirty |= TickSpeed(active, spdValid, force);
            dirty |= TickAltitude(active, altValid, blinkOn, force);
            dirty |= TickVsi(active, vsValid, force);
            dirty |= TickHeading(active, hdgValid, lsOn, force);
            dirty |= TickLsAndIls(lsOn, locValid, gsValid, force);

            if (SetActiveIfChanged(flagAtt, ref _lastFlagAtt, active && !dataAdapter.attValid && !dataAdapter.attReset10s, force)) dirty = true;
            if (SetActiveIfChanged(flagAttReset, ref _lastFlagAttReset, active && dataAdapter.attReset10s, force)) dirty = true;
            if (SetActiveIfChanged(flagSpd, ref _lastFlagSpd, active && !dataAdapter.spdValid, force)) dirty = true;
            if (SetActiveIfChanged(flagAlt, ref _lastFlagAlt, active && !dataAdapter.altValid, force)) dirty = true;
            if (SetActiveIfChanged(flagHdg, ref _lastFlagHdg, active && !dataAdapter.hdgValid, force)) dirty = true;
            if (SetActiveIfChanged(flagVs, ref _lastFlagVs, active && !dataAdapter.vsValid, force)) dirty = true;
            if (SetActiveIfChanged(flagLoc, ref _lastFlagLoc, lsOn && dataAdapter.locReceiverFail, force)) dirty = true;
            if (SetActiveIfChanged(flagGs, ref _lastFlagGs, lsOn && dataAdapter.gsReceiverFail, force)) dirty = true;

            _hasLast = true;
            return dirty;
        }

        private bool TickFma(bool active, bool force)
        {
            bool dirty = false;
            string c1r1 = active ? dataAdapter.fmaCol1Row1 : "";
            string c1r2 = active ? dataAdapter.fmaCol1Row2 : "";
            string flxL = (active && dataAdapter.fmaCol1FlexBox) ? dataAdapter.fmaFlexLeft : "";
            string flxR = (active && dataAdapter.fmaCol1FlexBox) ? dataAdapter.fmaFlexRight : "";
            string c1r3 = active ? dataAdapter.fmaCol1Row3 : "";
            string c2r1 = (active && !dataAdapter.fmaCommonMode) ? dataAdapter.fmaCol2Row1 : "";
            string c2r1Val = (active && !dataAdapter.fmaCommonMode) ? dataAdapter.fmaCol2Row1Val : "";
            string c2r2 = active ? dataAdapter.fmaCol2Row2 : "";
            string c3r1 = (active && !dataAdapter.fmaCommonMode) ? dataAdapter.fmaCol3Row1 : "";
            string c3r2 = active ? dataAdapter.fmaCol3Row2 : "";
            string c4r1 = active ? dataAdapter.fmaCol4Row1 : "";
            string c4r2 = active ? dataAdapter.fmaCol4Row2 : "";
            string c4bl = (active && dataAdapter.fmaCol4Row3.Length > 0) ? (dataAdapter.fmaBaroIsMin ? "BARO" : "RADIO") : "";
            string c4bv = active ? dataAdapter.fmaCol4Row3 : "";
            string c5r1 = active ? dataAdapter.fmaCol5Row1 : "";
            string c5r2 = active ? dataAdapter.fmaCol5Row2 : "";
            string c5r3 = active ? dataAdapter.fmaCol5Row3 : "";
            string common = (active && dataAdapter.fmaCommonMode) ? dataAdapter.fmaCommonText : "";
            string spec = active ? dataAdapter.fmaSpecialMsg : "";
            string brk = active ? dataAdapter.fmaBrkText : "";

            dirty |= SetTmpIfChanged(fmaCol1Row1, ref _lastFmaC1R1, c1r1, force);
            bool c1White = active && dataAdapter.fmaCol1FlexBox;
            if (fmaCol1Row1 != null && (force || c1White != _lastFmaC1R1White))
            {
                _lastFmaC1R1White = c1White;
                fmaCol1Row1.color = c1White ? _colWhite : _colGreen;
                dirty = true;
            }
            dirty |= SetTmpIfChanged(fmaCol1Row2, ref _lastFmaC1R2, flxL.Length > 0 ? "" : c1r2, force);
            dirty |= SetTmpIfChanged(fmaCol1FlexLeft, ref _lastFmaFlexL, flxL, force);
            dirty |= SetTmpIfChanged(fmaCol1FlexRight, ref _lastFmaFlexR, flxR, force);
            dirty |= SetTmpIfChanged(fmaCol1Row3, ref _lastFmaC1R3, c1r3, force);
            bool isSrs = active && c2r1 == "SRS";
            bool isC2Left = active && (c2r1 == "ALT CRZ" || c2r1Val.Length > 0 || c2r1.StartsWith("V/S ") || c2r1.StartsWith("FPA ") || c2r1.StartsWith("<size=83%>"));
            dirty |= SetTmpIfChanged(fmaCol2Row1, ref _lastFmaC2R1, (isSrs || isC2Left) ? "" : c2r1, force);
            if (fmaCol2Row1Srs != null && (force || isSrs != _lastFmaC2R1Srs))
            {
                _lastFmaC2R1Srs = isSrs;
                fmaCol2Row1Srs.gameObject.SetActive(isSrs);
                dirty = true;
            }
            if (fmaCol2Row1Left != null)
            {
                if (SetActiveIfChanged(fmaCol2Row1Left.gameObject, ref _lastFmaC2R1Left, isC2Left, force)) dirty = true;
                if (isC2Left) dirty |= SetTmpIfChanged(fmaCol2Row1Left, ref _lastFmaC2R1LeftText, c2r1, force);
            }
            dirty |= SetTmpIfChanged(fmaCol2Row1Val, ref _lastFmaC2R1Val, c2r1Val, force);
            dirty |= SetTmpIfChanged(fmaCol2Row2, ref _lastFmaC2R2, c2r2, force);
            dirty |= SetTmpIfChanged(fmaCol3Row1, ref _lastFmaC3R1, c3r1, force);
            dirty |= SetTmpIfChanged(fmaCol3Row2, ref _lastFmaC3R2, c3r2, force);
            dirty |= SetTmpIfChanged(fmaCol4Row1, ref _lastFmaC4R1, c4r1, force);
            dirty |= SetTmpIfChanged(fmaCol4Row2, ref _lastFmaC4R2, c4r2, force);
            dirty |= SetTmpIfChanged(fmaCol4BaroLabel, ref _lastFmaC4BL, c4bl, force);
            dirty |= SetTmpIfChanged(fmaCol4BaroVal, ref _lastFmaC4BV, c4bv, force);
            dirty |= SetTmpIfChanged(fmaCol5Row1, ref _lastFmaC5R1, c5r1, force);
            dirty |= SetTmpIfChanged(fmaCol5Row2, ref _lastFmaC5R2, c5r2, force);
            dirty |= SetTmpIfChanged(fmaCol5Row3, ref _lastFmaC5R3, c5r3, force);
            if (fmaCol5Row3 != null && (force || dataAdapter.fmaAthrActive != _lastFmaAthrActive))
            {
                _lastFmaAthrActive = dataAdapter.fmaAthrActive;
                fmaCol5Row3.color = _lastFmaAthrActive ? _colWhite : _colCyan;
                dirty = true;
            }
            dirty |= SetTmpIfChanged(fmaCommonText, ref _lastFmaCommon, common, force);
            dirty |= SetTmpIfChanged(fmaSpecialMsg, ref _lastFmaSpecial, spec, force);
            dirty |= SetTmpIfChanged(fmaBrkText, ref _lastFmaBrk, brk, force);
            int brkRow = dataAdapter.fmaBrkRow == 2 ? 2 : 3;
            if (fmaBrkText != null && (force || brkRow != _lastFmaBrkRow))
            {
                _lastFmaBrkRow = brkRow;
                float by = brkRow == 2 ? 217.3f : 194.5f;
                SetLocalY(fmaBrkText.transform, by);
                if (fmaBrkBox != null) SetLocalY(fmaBrkBox.transform, by);
                dirty = true;
            }

            dirty |= SetActiveIfChanged(fmaCol1Row1Box, ref _lastFmaC1Box, active && dataAdapter.fmaCol1Box, force);
            dirty |= SetActiveIfChanged(fmaCol1FlexBox, ref _lastFmaFlexBox, active && dataAdapter.fmaCol1FlexBox && flxL.Length > 0, force);
            dirty |= SetActiveIfChanged(fmaCol1TogaBox, ref _lastFmaTogaBox, active && dataAdapter.fmaCol1FlexBox && flxL.Length == 0, force);
            dirty |= SetActiveIfChanged(fmaCol2Row1Box, ref _lastFmaC2Box, active && dataAdapter.fmaCol2Box, force);
            dirty |= SetActiveIfChanged(fmaCol3Row1Box, ref _lastFmaC3Box, active && dataAdapter.fmaCol3Box, force);
            dirty |= SetActiveIfChanged(fmaCol4BaroBox, ref _lastFmaC4Box, active && dataAdapter.fmaCol4BaroBox, force);
            dirty |= SetActiveIfChanged(fmaCol5Row1Box, ref _lastFmaC5R1Box, active && dataAdapter.fmaCol5Row1Box, force);
            dirty |= SetActiveIfChanged(fmaCol5Row2Box, ref _lastFmaC5R2Box, active && dataAdapter.fmaCol5Row2Box, force);
            dirty |= SetActiveIfChanged(fmaCol5Row3Box, ref _lastFmaC5R3Box, active && dataAdapter.fmaCol5Row3Box, force);
            dirty |= SetActiveIfChanged(fmaCommonBox, ref _lastFmaCommonBox, active && dataAdapter.fmaCommonBox, force);
            dirty |= SetActiveIfChanged(fmaDiv1, ref _lastFmaDiv1, active && !dataAdapter.fmaCommonMode, force);
            dirty |= SetActiveIfChanged(fmaBrkBox, ref _lastFmaBrkBox, active && dataAdapter.fmaBrkBox, force);
            return dirty;
        }

        private bool TickAdi(bool active, bool attValid, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(adiGroup, ref _lastAdiGroup, active, force)) dirty = true;

            float pitchDeg = dataAdapter.pitchDeg;
            float rollDeg = dataAdapter.rollDeg;
            float raFt = dataAdapter.raFt;
            float hdgDeg = dataAdapter.hdgDeg;

            if (pitchDeg > DECLUTTER_PITCH_UP_ENTER || pitchDeg < DECLUTTER_PITCH_DN_ENTER) _pitchDecluttered = true;
            else if (pitchDeg < DECLUTTER_PITCH_UP_EXIT && pitchDeg > DECLUTTER_PITCH_DN_EXIT) _pitchDecluttered = false;

            float absRoll = Mathf.Abs(rollDeg);
            if (absRoll > DECLUTTER_BANK_ENTER) _bankDecluttered = true;
            else if (absRoll < DECLUTTER_BANK_EXIT) _bankDecluttered = false;

            bool decluttered = _pitchDecluttered || _bankDecluttered;

            float horizonPx = PfdPitchToPx(pitchDeg);
            float capTopPx = PfdTextureMetrics.AdiCapLimitPx;
            float botY = (raFt >= 0f && raFt < 250f)
                ? Mathf.Clamp(-horizonPx - raFt * PfdTextureMetrics.AdiRaPxPerFt, -PfdTextureMetrics.AdiCapLimitPx, PfdTextureMetrics.AdiCapLimitPx - 2f)
                : -PfdTextureMetrics.AdiCapLimitPx;
            float capBotPx = -botY;

            Vector4 p0 = new Vector4(pitchDeg, rollDeg * Mathf.Deg2Rad, 2.0f, attValid ? 0f : 1f);
            Vector4 cap = new Vector4(1.0f, capTopPx, capBotPx, PfdTextureMetrics.AdiCapLinePx);
            float hdgPhase10 = hdgDeg - Mathf.Floor(hdgDeg / 10f) * 10f;
            Vector4 htick = new Vector4(hdgPhase10, PfdTextureMetrics.HdgPxPerDeg, 6.0f, 1.5f);

            if (adiMaterial != null)
            {
                if (force || (p0 - _lastAdiParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ)
                {
                    _lastAdiParams0 = p0;
                    adiMaterial.SetVector(_idParams0, p0);
                    dirty = true;
                }
                if (force || (cap - _lastAdiCapParams).sqrMagnitude > VEC_DIRTY_EPS_SQ)
                {
                    _lastAdiCapParams = cap;
                    adiMaterial.SetVector(_idCapParams, cap);
                    dirty = true;
                }
                if (force || (htick - _lastAdiHdgTickParams).sqrMagnitude > VEC_DIRTY_EPS_SQ)
                {
                    _lastAdiHdgTickParams = htick;
                    adiMaterial.SetVector(_idHdgTickParams, htick);
                    dirty = true;
                }
            }

            bool showRoll = attValid;
            if (SetActiveIfChanged(rollScaleGroup, ref _lastRollScale, showRoll, force)) dirty = true;
            if (rollIndexPivot != null)
            {
                if (rollIndexPivot.gameObject.activeSelf != attValid)
                {
                    rollIndexPivot.gameObject.SetActive(attValid);
                    dirty = true;
                }
                if (attValid && (force || Mathf.Abs(rollDeg - _lastRollDeg) > DIRTY_EPS))
                {
                    _lastRollDeg = rollDeg;
                    rollIndexPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg);
                    dirty = true;
                }
            }

            if (betaTrapezoid != null && attValid)
            {
                float bx = Mathf.Clamp(dataAdapter.betaDeg / 20f, -1f, 1f) * SLIP_MAX_PX;
                if (force || Mathf.Abs(bx - _lastBetaX) > DIRTY_EPS)
                {
                    _lastBetaX = bx;
                    betaTrapezoid.localPosition = new Vector3(bx, betaBaseY, 0f);
                    dirty = true;
                }
            }

            bool isAlt = dataAdapter.isAltLaw;
            bool showProt = attValid;
            if (SetActiveIfChanged(protNormalGroup, ref _lastProtNorm, showProt && !isAlt, force)) dirty = true;
            if (SetActiveIfChanged(protAltGroup, ref _lastProtAlt, showProt && isAlt, force)) dirty = true;

            float protMode = !showProt ? 0f : (isAlt ? (dataAdapter.onGround ? 4f : 3f) : (dataAdapter.onGround ? 2f : 1f));
            Vector4 ladP = new Vector4(PfdTextureMetrics.PitchTexWidth, PfdTextureMetrics.PitchTexHeight, 0.0f, protMode);
            if (adiMaterial != null && (force || (ladP - _lastAdiLadderParams).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastAdiLadderParams = ladP;
                adiMaterial.SetVector(_idLadderParams, ladP);
                dirty = true;
            }

            if (force)
            {
                if (protPitchUpLeft != null) protPitchUpLeft.gameObject.SetActive(false);
                if (protPitchUpRight != null) protPitchUpRight.gameObject.SetActive(false);
                if (protPitchDnLeft != null) protPitchDnLeft.gameObject.SetActive(false);
                if (protPitchDnRight != null) protPitchDnRight.gameObject.SetActive(false);
                if (protAltPitchUpLeft != null) protAltPitchUpLeft.gameObject.SetActive(false);
                if (protAltPitchUpRight != null) protAltPitchUpRight.gameObject.SetActive(false);
                if (protAltPitchDnLeft != null) protAltPitchDnLeft.gameObject.SetActive(false);
                if (protAltPitchDnRight != null) protAltPitchDnRight.gameObject.SetActive(false);
            }

            bool showStick = attValid && dataAdapter.showSidestick && !decluttered;
            if (SetActiveIfChanged(sidestickGroup, ref _lastSidestick, showStick, force)) dirty = true;
            if (showStick && sidestickCross != null)
            {
                float sx = Mathf.Clamp(dataAdapter.sidestickX, -1f, 1f) * SIDESTICK_MAX_X;
                float sy = Mathf.Clamp(dataAdapter.sidestickY, -1f, 1f) * SIDESTICK_MAX_Y;
                if (force || Mathf.Abs(sx - _lastStickX) > DIRTY_EPS || Mathf.Abs(sy - _lastStickY) > DIRTY_EPS)
                {
                    _lastStickX = sx;
                    _lastStickY = sy;
                    sidestickCross.localPosition = new Vector3(sx, sy, 0f);
                    dirty = true;
                }
            }

            bool showFdPitch = dataAdapter.showFdPitchBar;
            bool showFdRoll = dataAdapter.showFdRollBar;
            bool showYaw = dataAdapter.showYawBar;
            bool showFdBars = attValid && dataAdapter.fdActive && !dataAdapter.isFpdBirdMode && !decluttered &&
                              (showFdPitch || showFdRoll || showYaw);
            bool showBird = attValid && dataAdapter.trkFpaMode && !decluttered;
            bool showFpd = showBird && dataAdapter.fdActive && dataAdapter.isFpdBirdMode &&
                           (showFdPitch || showFdRoll);
            bool wingsDim = showBird;
            if (SetActiveIfChanged(aircraftWings, ref _lastWingsDim, attValid, force)) dirty = true;
            if (SetActiveIfChanged(aircraftFixedDim, ref _lastWingsDimAlt, false, force)) dirty = true;
            if (SetActiveIfChanged(aircraftCenterBg, ref _lastAcCenterBg, attValid, force)) dirty = true;
            if (SetActiveIfChanged(aircraftCenterFrame, ref _lastAcCenterFrame, attValid, force)) dirty = true;

            if (SetActiveIfChanged(fdGroup, ref _lastFdGroup, showFdBars, force)) dirty = true;
            if (showFdBars)
            {
                if (fdBarH != null)
                {
                    if (SetActiveIfChanged(fdBarH.gameObject, ref _lastFdHActive, showFdPitch, force)) dirty = true;
                    if (showFdPitch)
                    {
                        float hy = Mathf.Abs(dataAdapter.fdPitchOffsetPx) > 0.01f
                            ? Mathf.Clamp(-dataAdapter.fdPitchOffsetPx, -100f, 100f)
                            : Mathf.Clamp(PfdPitchToPx(dataAdapter.fdPitchDeg) - horizonPx, -100f, 100f);
                        if (force || Mathf.Abs(hy - _lastFdHY) > DIRTY_EPS)
                        {
                            _lastFdHY = hy;
                            fdBarH.localPosition = new Vector3(0f, hy, 0f);
                            dirty = true;
                        }
                    }
                }
                if (fdBarV != null)
                {
                    if (SetActiveIfChanged(fdBarV.gameObject, ref _lastFdVActive, showFdRoll, force)) dirty = true;
                    if (showFdRoll)
                    {
                        float vx = Mathf.Clamp((dataAdapter.fdRollDeg - rollDeg) * 2.5f, -90f, 90f);
                        if (force || Mathf.Abs(vx - _lastFdVX) > DIRTY_EPS)
                        {
                            _lastFdVX = vx;
                            fdBarV.localPosition = new Vector3(vx, 0f, 0f);
                            dirty = true;
                        }
                    }
                }
                if (fdYawBar != null)
                {
                    if (SetActiveIfChanged(fdYawBar.gameObject, ref _lastFdYawActive, showYaw, force)) dirty = true;
                    float yx = Mathf.Clamp(dataAdapter.yawBarNorm, -1f, 1f) * 60f;
                    if (showYaw && (force || Mathf.Abs(yx - _lastFdYawX) > DIRTY_EPS))
                    {
                        _lastFdYawX = yx;
                        fdYawBar.localPosition = new Vector3(yx, 0f, 0f);
                        dirty = true;
                    }
                }
            }

            if (SetActiveIfChanged(birdGroup, ref _lastBirdGroup, showBird, force)) dirty = true;
            if (fpdCircle != null && SetActiveIfChanged(fpdCircle.gameObject, ref _lastFpdActive, showFpd, force)) dirty = true;
            if (showBird)
            {
                float fpvY = Mathf.Clamp(PfdPitchToPx(dataAdapter.fpvPitchDeg) - horizonPx, -100f, 100f);
                float fpvX = Mathf.Clamp(dataAdapter.fpvDriftDeg * 4.0f, -90f, 90f);
                if (fpvBird != null && (force || Mathf.Abs(fpvX - _lastFpvX) > DIRTY_EPS || Mathf.Abs(fpvY - _lastFpvY) > DIRTY_EPS))
                {
                    _lastFpvX = fpvX;
                    _lastFpvY = fpvY;
                    fpvBird.localPosition = new Vector3(fpvX, fpvY, 0f);
                    dirty = true;
                }
                if (fpdCircle != null && showFpd)
                {
                    float fpdY = Mathf.Clamp(PfdPitchToPx(dataAdapter.fpdPitchDeg) - horizonPx, -100f, 100f);
                    float fpdX = Mathf.Clamp(fpvX + dataAdapter.fpdBankDeg * 1.5f, -90f, 90f);
                    if (force || Mathf.Abs(fpdX - _lastFpdX) > DIRTY_EPS || Mathf.Abs(fpdY - _lastFpdY) > DIRTY_EPS)
                    {
                        _lastFpdX = fpdX;
                        _lastFpdY = fpdY;
                        fpdCircle.localPosition = new Vector3(fpdX, fpdY, 0f);
                        dirty = true;
                    }
                }
            }

            bool showRa = attValid && raFt >= -20f && raFt < 2500f;
            if (raText != null)
            {
                if (SetActiveIfChanged(raText.gameObject, ref _lastRaActive, showRa, force)) dirty = true;
                if (showRa)
                {
                    int raKey = raFt < 50f ? -(Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, raFt)), 0, 50) + 1) : Mathf.Clamp(Mathf.RoundToInt(raFt / 10f), 0, RA_MAX_STEP);
                    bool amber = raFt < 400f || (dataAdapter.dhFt >= 0f && raFt < dataAdapter.dhFt + 100f);
                    if (force || raKey != _lastRaIdx)
                    {
                        _lastRaIdx = raKey;
                        raText.text = raKey < 0 ? _raLowTable[-raKey - 1] : _raTable[raKey];
                        dirty = true;
                    }
                    if (force || amber != _lastRaAmber)
                    {
                        _lastRaAmber = amber;
                        raText.color = amber ? _colAmber : _colGreen;
                        dirty = true;
                    }
                    if (raPivot != null && (force || Mathf.Abs(rollDeg - _lastRaRollDeg) > DIRTY_EPS))
                    {
                        _lastRaRollDeg = rollDeg;
                        raPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg);
                        dirty = true;
                    }
                }
            }

            return dirty;
        }

        private bool TickSpeed(bool active, bool spdValid, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(spdGroup, ref _lastSpdGroup, active, force)) dirty = true;

            float ias = Mathf.Max(PfdTextureMetrics.SpdMinKt, dataAdapter.iasKt);
            float clampedIas = Mathf.Clamp(ias, PfdTextureMetrics.SpdMinKt, PfdTextureMetrics.SpdMaxKt);
            float centerV = PfdTextureMetrics.SpdUvAtMin + (clampedIas - PfdTextureMetrics.SpdMinKt) * PfdTextureMetrics.SpdUvPerKt;
            float uvAtMax = PfdTextureMetrics.SpdUvAtMin + (PfdTextureMetrics.SpdMaxKt - PfdTextureMetrics.SpdMinKt) * PfdTextureMetrics.SpdUvPerKt;
            float uMin = (PfdTextureMetrics.SpdTexWidth - (float)PfdTextureMetrics.SpdVisibleWidthPx) / PfdTextureMetrics.SpdTexWidth;
            float halfTexU = 0.5f / PfdTextureMetrics.SpdTexWidth;

            Vector4 sp0 = new Vector4(centerV, PfdTextureMetrics.SpdVisibleSpanUv, PfdTextureMetrics.SpdUvAtMin, uvAtMax);
            Vector4 sp1 = new Vector4(uMin, 1.0f, halfTexU, spdValid ? 0f : 1f);
            Vector4 sb0 = new Vector4(clampedIas, SanitizeFinite(dataAdapter.vmaxKt), SanitizeFinite(dataAdapter.vlsKt), SanitizeFinite(dataAdapter.vAlphaProtKt));
            Vector4 sb1 = new Vector4(SanitizeFinite(dataAdapter.vAlphaMaxKt), SanitizeFinite(dataAdapter.vswKt), PfdTextureMetrics.SpdMinKt, PfdTextureMetrics.SpdUvPerKt);
            Vector4 sbf = new Vector4(spdValid ? 1f : 0f, dataAdapter.onGround ? 1f : 0f, dataAdapter.isAltLaw ? 1f : 0f, 9.0f);

            if (speedTapeMaterial != null)
            {
                if (force || (sp0 - _lastSpdParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastSpdParams0 = sp0; speedTapeMaterial.SetVector(_idParams0, sp0); dirty = true; }
                if (force || (sp1 - _lastSpdParams1).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastSpdParams1 = sp1; speedTapeMaterial.SetVector(_idParams1, sp1); dirty = true; }
                if (force || (sb0 - _lastSpdBand0).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastSpdBand0 = sb0; speedTapeMaterial.SetVector(_idBandParams0, sb0); dirty = true; }
                if (force || (sb1 - _lastSpdBand1).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastSpdBand1 = sb1; speedTapeMaterial.SetVector(_idBandParams1, sb1); dirty = true; }
                if (force || (sbf - _lastSpdBandFlags).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastSpdBandFlags = sbf; speedTapeMaterial.SetVector(_idBandFlags, sbf); dirty = true; }
            }

            float pxPerKt = PfdTextureMetrics.SpdUvPerKt * PfdTextureMetrics.SpdTexHeight;

            float absTrend = Mathf.Abs(dataAdapter.spdTrendKt);
            if (absTrend > TREND_SHOW_KT) _trendVisible = true;
            else if (absTrend < TREND_HIDE_KT) _trendVisible = false;
            bool showTrend = spdValid && _trendVisible;
            if (SetActiveIfChanged(spdTrendGroup, ref _lastSpdTrend, showTrend, force)) dirty = true;
            if (showTrend && spdTrendLine != null)
            {
                float trendPx = Mathf.Clamp(dataAdapter.spdTrendKt * pxPerKt, -SPD_TAPE_HALF_H, SPD_TAPE_HALF_H);
                if (force || Mathf.Abs(trendPx - _lastSpdTrendPx) > DIRTY_EPS)
                {
                    _lastSpdTrendPx = trendPx;
                    float h = Mathf.Abs(trendPx);
                    spdTrendLine.sizeDelta = new Vector2(2f, h);
                    spdTrendLine.localPosition = new Vector3(0f, trendPx * 0.5f, 0f);
                    if (spdTrendHead != null)
                    {
                        spdTrendHead.localPosition = new Vector3(0f, trendPx, 0f);
                        spdTrendHead.localRotation = Quaternion.Euler(0f, 0f, trendPx >= 0f ? 0f : 180f);
                    }
                    dirty = true;
                }
            }

            float tgt = dataAdapter.targetSpdKt;
            bool hasTgt = spdValid && tgt >= PfdTextureMetrics.SpdMinKt;
            float tgtY = (tgt - clampedIas) * pxPerKt;
            bool onTape = hasTgt && Mathf.Abs(tgtY) <= SPD_TAPE_HALF_H;
            bool mag = dataAdapter.targetSpdManaged;

            if (spdTargetBugCyan != null)
            {
                if (SetActiveIfChanged(spdTargetBugCyan.gameObject, ref _lastSpdBugCyan, onTape && !mag, force)) dirty = true;
                if (onTape && !mag && (force || Mathf.Abs(tgtY - _lastSpdBugY) > DIRTY_EPS))
                {
                    _lastSpdBugY = tgtY;
                    Vector3 lp = spdTargetBugCyan.localPosition;
                    spdTargetBugCyan.localPosition = new Vector3(lp.x, tgtY, lp.z);
                    dirty = true;
                }
            }
            if (spdTargetBugMagenta != null)
            {
                if (SetActiveIfChanged(spdTargetBugMagenta.gameObject, ref _lastSpdBugMag, onTape && mag, force)) dirty = true;
                if (onTape && mag && (force || Mathf.Abs(tgtY - _lastSpdBugY) > DIRTY_EPS))
                {
                    _lastSpdBugY = tgtY;
                    Vector3 lp = spdTargetBugMagenta.localPosition;
                    spdTargetBugMagenta.localPosition = new Vector3(lp.x, tgtY, lp.z);
                    dirty = true;
                }
            }

            bool ovfTop = hasTgt && tgtY > SPD_TAPE_HALF_H;
            bool ovfBot = hasTgt && tgtY < -SPD_TAPE_HALF_H;
            if (spdOverflowTopText != null)
            {
                if (SetActiveIfChanged(spdOverflowTopText.gameObject, ref _lastSpdTopActive, ovfTop, force)) dirty = true;
                if (ovfTop)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(tgt), 0, SPD_MAX_INT);
                    if (force || iv != _lastSpdTopVal) { _lastSpdTopVal = iv; spdOverflowTopText.text = _spd3Table[iv]; spdOverflowTopText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }
            if (spdOverflowBotText != null)
            {
                if (SetActiveIfChanged(spdOverflowBotText.gameObject, ref _lastSpdBotActive, ovfBot, force)) dirty = true;
                if (ovfBot)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(tgt), 0, SPD_MAX_INT);
                    if (force || iv != _lastSpdBotVal) { _lastSpdBotVal = iv; spdOverflowBotText.text = _spd3Table[iv]; spdOverflowBotText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }

            float v1Kt = dataAdapter.v1Kt;
            bool v1Ovf = spdValid && v1Kt > 0f && (v1Kt - clampedIas) * pxPerKt > SPD_TAPE_HALF_H - 12f;
            if (spdV1OverflowText != null)
            {
                if (SetActiveIfChanged(spdV1OverflowText.gameObject, ref _lastV1OvfAct, v1Ovf, force)) dirty = true;
                if (v1Ovf)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(v1Kt), 0, SPD_MAX_INT);
                    if (force || iv != _lastV1OvfVal) { _lastV1OvfVal = iv; spdV1OverflowText.text = _spd3Table[iv]; dirty = true; }
                }
            }

            dirty |= UpdateSpdMarker(spdV1Marker, v1Kt, clampedIas, pxPerKt, spdValid && !v1Ovf, ref _lastV1Act, ref _lastV1Y, force);
            dirty |= UpdateSpdMarker(spdVrMarker, dataAdapter.vrKt, clampedIas, pxPerKt, spdValid, ref _lastVrAct, ref _lastVrY, force);
            dirty |= UpdateSpdMarker(spdGreenDotMarker, dataAdapter.greenDotKt, clampedIas, pxPerKt, spdValid && !dataAdapter.onGround, ref _lastGdAct, ref _lastGdY, force);
            dirty |= UpdateSpdMarker(spdVfeNextMarker, dataAdapter.vfeNextKt, clampedIas, pxPerKt, spdValid && !dataAdapter.onGround, ref _lastVfeAct, ref _lastVfeY, force);
            dirty |= UpdateSpdMarker(spdFMarker, dataAdapter.fSpdKt, clampedIas, pxPerKt, spdValid && !dataAdapter.onGround, ref _lastFAct, ref _lastFY, force);
            dirty |= UpdateSpdMarker(spdSMarker, dataAdapter.sSpdKt, clampedIas, pxPerKt, spdValid && !dataAdapter.onGround, ref _lastSAct, ref _lastSY, force);

            float mach = dataAdapter.mach;
            if (mach > MACH_SHOW) _machVisible = true;
            else if (mach < MACH_HIDE) _machVisible = false;
            bool showMach = spdValid && _machVisible;
            if (machText != null)
            {
                if (SetActiveIfChanged(machText.gameObject, ref _lastMachActive, showMach, force)) dirty = true;
                if (showMach)
                {
                    int idx = Mathf.Clamp(Mathf.RoundToInt(mach * 100f), MACH_MIN_H, MACH_MAX_H) - MACH_MIN_H;
                    if (force || idx != _lastMachIdx) { _lastMachIdx = idx; machText.text = _machTable[idx]; dirty = true; }
                }
            }

            return dirty;
        }

        private bool UpdateSpdMarker(Transform tf, float kt, float ias, float pxPerKt, bool allow, ref bool lastAct, ref float lastY, bool force)
        {
            if (tf == null) return false;
            float y = (kt - ias) * pxPerKt;
            bool show = allow && kt > PfdTextureMetrics.SpdMinKt && Mathf.Abs(y) <= SPD_TAPE_HALF_H;
            bool dirty = SetActiveIfChanged(tf.gameObject, ref lastAct, show, force);
            if (show && (force || Mathf.Abs(y - lastY) > DIRTY_EPS))
            {
                lastY = y;
                Vector3 lp = tf.localPosition;
                tf.localPosition = new Vector3(lp.x, y, lp.z);
                dirty = true;
            }
            return dirty;
        }

        private bool TickAltitude(bool active, bool altValid, bool blinkOn, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(altGroup, ref _lastAltGroup, active, force)) dirty = true;
            if (SetActiveIfChanged(altBordersGroup, ref _lastAltBordersAct, altValid, force)) dirty = true;

            float altFt = Mathf.Clamp(dataAdapter.altFt, ALT_MIN_FT, ALT_MAX_FT);
            bool isNeg = altFt < -0.5f;
            float absAlt = Mathf.Abs(altFt);

            float tapePhaseV = Wrap01(altFt / PfdTextureMetrics.AltFeetPerRepeat);
            float drum20PhaseV = Wrap01(absAlt / 100.0f);
            float altHundredFloor = Mathf.Floor(absAlt / 100.0f);
            float carry100 = Mathf.Clamp01((absAlt - altHundredFloor * 100.0f - 80.0f) / 20.0f);
            float drum100PhaseV = Wrap01((altHundredFloor + carry100) / 10.0f);

            Vector4 at0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, altValid ? 1f : 0f);
            Vector4 ad0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, altValid ? 2f : 0f);
            bool belowMda = altValid && dataAdapter.mdaFt >= 0f && altFt <= dataAdapter.mdaFt;
            Vector4 mda = new Vector4(belowMda ? 1f : 0f, 0.44942f, 0f, 0f);

            if (altTapeMaterial != null)
            {
                if (force || (at0 - _lastAltTapeParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastAltTapeParams0 = at0; altTapeMaterial.SetVector(_idParams0, at0); dirty = true; }
                if (force || (mda - _lastAltMdaParams).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastAltMdaParams = mda; altTapeMaterial.SetVector(_idMdaBgParams, mda); dirty = true; }
            }
            if (altDrum20Material != null)
            {
                if (force || (ad0 - _lastAltDrumParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastAltDrumParams0 = ad0; altDrum20Material.SetVector(_idParams0, ad0); dirty = true; }
            }

            float pxPerFt = PfdTextureMetrics.AltPxPer100Ft * 0.01f;
            if (altLabelTransforms != null && altLabelTexts != null)
            {
                int centerStep = Mathf.RoundToInt(altFt / 500.0f);
                bool stepChanged = force || centerStep != _lastAltCenterStep;
                if (stepChanged) _lastAltCenterStep = centerStep;

                int half = ALT_LABEL_COUNT / 2;
                for (int i = 0; i < ALT_LABEL_COUNT && i < altLabelTransforms.Length && i < altLabelTexts.Length; i++)
                {
                    int step = centerStep + (i - half);
                    float y = (step * 500.0f - altFt) * pxPerFt;
                    int absH = Mathf.Abs(step * 5);
                    bool inRange = step >= ALT_MIN_STEP && step <= ALT_MAX_STEP && absH < _altPadded3Table.Length;
                    bool show = altValid && inRange && Mathf.Abs(y) <= ALT_TAPE_HALF_H - 4f;

                    Transform tf = altLabelTransforms[i];
                    if (tf != null)
                    {
                        if (SetActiveIfChanged(tf.gameObject, ref _lastAltLabelAct[i], show, force)) dirty = true;
                        if (show)
                        {
                            if (force || Mathf.Abs(y - _lastAltLabelY[i]) > DIRTY_EPS)
                            {
                                _lastAltLabelY[i] = y;
                                Vector3 lp = tf.localPosition;
                                tf.localPosition = new Vector3(lp.x, y, lp.z);
                                dirty = true;
                            }
                            if (stepChanged || _lastAltLabelIdx[i] != absH)
                            {
                                _lastAltLabelIdx[i] = absH;
                                altLabelTexts[i].text = _altPadded3Table[absH];
                                dirty = true;
                            }
                        }
                    }
                    if (altChevronObjects != null && i < altChevronObjects.Length && altChevronObjects[i] != null)
                    {
                        if (SetActiveIfChanged(altChevronObjects[i], ref _lastAltChevAct[i], show, force)) dirty = true;
                    }
                }
            }

            float tgtAlt = dataAdapter.targetAltFt;
            float tgtY = (tgtAlt - altFt) * pxPerFt;
            float altErrRaw = Mathf.Abs(altFt - tgtAlt);
            bool onScale = altValid && Mathf.Abs(tgtY) <= ALT_TAPE_HALF_H;
            bool showBug = onScale;
            bool showOnScaleText = onScale;
            bool mag = dataAdapter.targetAltManaged;
            bool gsCap = dataAdapter.gsCaptured;
            bool inhibitAlert = !altValid || dataAdapter.onGround || dataAdapter.gearDown || gsCap || (dataAdapter.slatsExtended && dataAdapter.gearDown);
            bool alertSteady = false;
            bool alertApproach = false;
            bool alertDev = false;

            if (dataAdapter.useTestOverride)
            {
                alertSteady = !inhibitAlert && altErrRaw <= 200f;
                alertApproach = !inhibitAlert && altErrRaw > 200f && altErrRaw <= 750f;
                alertDev = !inhibitAlert && altErrRaw > 750f && dataAdapter.altFt > 0f;
            }
            else
            {
                if (Mathf.Abs(tgtAlt - _lastAlertTargetAlt) > 10f)
                {
                    _lastAlertTargetAlt = tgtAlt;
                    _altAlertState = 0;
                    _prevAltErr = altErrRaw;
                }

                if (inhibitAlert)
                {
                    _altAlertState = 0;
                }
                else
                {
                    if (_altAlertState == 0)
                    {
                        if (altErrRaw <= 200f) _altAlertState = 2;
                        else if (altErrRaw <= 750f && _prevAltErr > altErrRaw) _altAlertState = 1;
                    }
                    else if (_altAlertState == 1)
                    {
                        if (altErrRaw <= 200f) _altAlertState = 2;
                        else if (altErrRaw > 750f) _altAlertState = 3;
                    }
                    else if (_altAlertState == 2)
                    {
                        if (altErrRaw > 200f) _altAlertState = 3;
                    }
                    else if (_altAlertState == 3)
                    {
                        if (altErrRaw <= 200f) _altAlertState = 2;
                    }
                }
                _prevAltErr = altErrRaw;

                alertApproach = _altAlertState == 1;
                alertSteady = _altAlertState == 2;
                alertDev = _altAlertState == 3;
            }

            if (altTargetBugCyan != null)
            {
                bool s = showBug && !mag && !gsCap;
                if (SetActiveIfChanged(altTargetBugCyan.gameObject, ref _lastAltBugCyan, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > DIRTY_EPS)) { _lastAltBugY = tgtY; SetLocalY(altTargetBugCyan, tgtY); dirty = true; }
            }
            if (altTargetBugMagenta != null)
            {
                bool s = showBug && mag;
                if (SetActiveIfChanged(altTargetBugMagenta.gameObject, ref _lastAltBugMag, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > DIRTY_EPS)) { _lastAltBugY = tgtY; SetLocalY(altTargetBugMagenta, tgtY); dirty = true; }
            }
            if (altTargetBugWhite != null)
            {
                bool s = showBug && !mag && gsCap;
                if (SetActiveIfChanged(altTargetBugWhite.gameObject, ref _lastAltBugWhite, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > DIRTY_EPS)) { _lastAltBugY = tgtY; SetLocalY(altTargetBugWhite, tgtY); dirty = true; }
            }
            if (altTargetOnScaleBg != null)
            {
                if (SetActiveIfChanged(altTargetOnScaleBg, ref _lastAltTgtOnBg, showOnScaleText, force)) dirty = true;
                if (showOnScaleText)
                {
                    if (force || Mathf.Abs(tgtY - _lastAltTgtOnBgY) > DIRTY_EPS) { _lastAltTgtOnBgY = tgtY; SetLocalY(altTargetOnScaleBg.transform, tgtY); dirty = true; }
                    if (altTargetOnScaleText != null)
                    {
                        int tIdx = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(tgtAlt) / 100f), 0, 500);
                        if (force || tIdx != _lastAltTgtOnIdx)
                        {
                            _lastAltTgtOnIdx = tIdx;
                            altTargetOnScaleText.text = _altPadded3Table[tIdx];
                            dirty = true;
                        }
                        int colKey = mag ? 2 : (gsCap ? 1 : 0);
                        if (force || colKey != _lastAltTgtOnColor)
                        {
                            _lastAltTgtOnColor = colKey;
                            altTargetOnScaleText.color = colKey == 2 ? _colMagenta : (colKey == 1 ? _colWhite : _colCyan);
                            dirty = true;
                        }
                    }
                }
            }

            if (altGroundRefBar != null)
            {
                bool showGnd = altValid && dataAdapter.raFt >= 0f && dataAdapter.raFt < 570f;
                if (SetActiveIfChanged(altGroundRefBar.gameObject, ref _lastAltGndBar, showGnd, force)) dirty = true;
                if (showGnd)
                {
                    float gndTopY = Mathf.Clamp(-4.33f - dataAdapter.raFt * pxPerFt, -142.67f, 134.0f);
                    float botY = -142.67f;
                    float h = Mathf.Max(0f, gndTopY - botY);
                    if (force || Mathf.Abs(gndTopY - _lastAltGndBarY) > DIRTY_EPS || Mathf.Abs(h - _lastAltGndBarH) > DIRTY_EPS)
                    {
                        _lastAltGndBarY = gndTopY;
                        _lastAltGndBarH = h;
                        altGroundRefBar.sizeDelta = new Vector2(9.0f, h);
                        altGroundRefBar.anchoredPosition = new Vector2(171.0f, botY + h * 0.5f);
                        dirty = true;
                    }
                }
            }

            bool showAmberBox = alertDev && blinkOn;
            bool showYellowBox = altValid && !alertDev;
            if (SetActiveIfChanged(altBoxBorderYellow, ref _lastAltBoxYellow, showYellowBox, force)) dirty = true;
            if (SetActiveIfChanged(altBoxBorderAmber, ref _lastAltBoxAmber, showAmberBox, force)) dirty = true;
            if (showYellowBox && altBoxBorderYellowImg != null)
            {
                float targetAlpha = alertApproach ? (0.825f + 0.175f * Mathf.Cos(_blinkAccum * Mathf.PI * 2f)) : 1f;
                if (force || Mathf.Abs(targetAlpha - _lastAltBoxYellowAlpha) > 0.01f)
                {
                    _lastAltBoxYellowAlpha = targetAlpha;
                    altBoxBorderYellowImg.color = new Color(1f, 1f, 1f, targetAlpha);
                    dirty = true;
                }
            }

            if (altHighDigitsText != null)
            {
                if (SetActiveIfChanged(altHighDigitsText.gameObject, ref _lastAltHighAct, altValid, force)) dirty = true;
                if (altValid)
                {
                    int hIdx = Mathf.Clamp(Mathf.FloorToInt(absAlt / 100f), 0, ALT_HIGH_MAX_HUNDREDS);
                    if (force || hIdx != _lastAltHighIdx) { _lastAltHighIdx = hIdx; altHighDigitsText.text = _absHundredsTable[hIdx]; dirty = true; }
                    if (force || belowMda != _lastAltHighAmber) { _lastAltHighAmber = belowMda; altHighDigitsText.color = belowMda ? _colAmber : _colGreen; dirty = true; }
                }
            }
            if (altDrum20RawImage != null && (force || belowMda != _lastAltDrumAmber))
            {
                _lastAltDrumAmber = belowMda;
                altDrum20RawImage.color = belowMda ? _colAmber : _colGreen;
                dirty = true;
            }
            if (SetActiveIfChanged(altNegBadge, ref _lastAltNeg, altValid && isNeg, force)) dirty = true;

            bool showTgtTop = altValid && tgtY > ALT_TAPE_HALF_H;
            bool showTgtBot = altValid && tgtY < -ALT_TAPE_HALF_H;
            if (altTargetTopText != null)
            {
                if (SetActiveIfChanged(altTargetTopText.gameObject, ref _lastAltTargetTopAct, showTgtTop, force)) dirty = true;
            }
            if (altTargetBottomText != null)
            {
                if (SetActiveIfChanged(altTargetBottomText.gameObject, ref _lastAltTargetBotAct, showTgtBot, force)) dirty = true;
            }
            if (showTgtTop || showTgtBot)
            {
                bool isStd = dataAdapter.baroIsStd;
                int idx = Mathf.Clamp(Mathf.RoundToInt(tgtAlt / 100f), 0, ALT_HIGH_MAX_HUNDREDS);
                if (force || isStd != _lastAltTargetStd || idx != _lastAltTargetIdx || gsCap != _lastAltTargetGs || mag != _lastAltTargetMag)
                {
                    _lastAltTargetStd = isStd;
                    _lastAltTargetIdx = idx;
                    _lastAltTargetGs = gsCap;
                    _lastAltTargetMag = mag;
                    string txt = isStd ? _flTable[idx] : _altTargetTable[idx];
                    Color col = gsCap ? _colWhite : (mag ? _colMagenta : _colCyan);
                    if (altTargetTopText != null) { altTargetTopText.text = txt; altTargetTopText.color = col; }
                    if (altTargetBottomText != null) { altTargetBottomText.text = txt; altTargetBottomText.color = col; }
                    dirty = true;
                }
            }

            bool showMetric = altValid && dataAdapter.metricAltOn;
            if (SetActiveIfChanged(metricAltTopGroup, ref _lastMetricTopAct, showMetric, force)) dirty = true;
            if (SetActiveIfChanged(metricAltBottomBox, ref _lastMetricBotAct, showMetric, force)) dirty = true;
            if (showMetric)
            {
                int mIdx = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, altFt) * 0.3048f / 10f), 0, METRIC_MAX_STEP);
                if (force || mIdx != _lastMetricIdx)
                {
                    _lastMetricIdx = mIdx;
                    if (metricAltBottomText != null) metricAltBottomText.text = _metricAltTable[mIdx];
                    dirty = true;
                }
                int tgtMIdx = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, tgtAlt) * 0.3048f / 10f), 0, METRIC_MAX_STEP);
                if (force || tgtMIdx != _lastMetricTgtIdx)
                {
                    _lastMetricTgtIdx = tgtMIdx;
                    if (metricAltTopText != null) metricAltTopText.text = _metricAltTable[tgtMIdx];
                    dirty = true;
                }
            }

            bool showBaro = altValid && !dataAdapter.baroHide;
            bool isStdBaro = dataAdapter.baroIsStd;
            if (SetActiveIfChanged(baroStdBox, ref _lastBaroStdAct, showBaro && isStdBaro, force)) dirty = true;
            if (SetActiveIfChanged(baroQnhBox, ref _lastBaroQnhAct, showBaro && !isStdBaro, force)) dirty = true;
            if (showBaro && !isStdBaro && baroQnhText != null)
            {
                bool inHg = dataAdapter.baroIsInHg;
                int idx = inHg
                    ? Mathf.Clamp(Mathf.RoundToInt(dataAdapter.baroQnhHpa * 2.952998f), INHG_MIN_H, INHG_MAX_H) - INHG_MIN_H
                    : Mathf.Clamp(dataAdapter.baroQnhHpa, QNH_MIN_HPA, QNH_MAX_HPA) - QNH_MIN_HPA;
                if (force || inHg != _lastBaroInHg || idx != _lastBaroQnhIdx)
                {
                    _lastBaroInHg = inHg;
                    _lastBaroQnhIdx = idx;
                    baroQnhText.text = inHg ? _inHgTable[idx] : _qnhTable[idx];
                    dirty = true;
                }
            }

            return dirty;
        }

        private bool TickVsi(bool active, bool vsValid, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(vsiGroup, ref _lastVsiGroup, active, force)) dirty = true;

            float vs = dataAdapter.vsFpm;
            float absVs = Mathf.Abs(vs);
            float ra = dataAdapter.raFt;
            bool amber = (absVs > 6000f) || (ra > 1000f && ra < 2500f && vs < -2000f) || (ra >= 0f && ra < 1000f && vs < -1200f);

            float dy = VsiFpmToPx(vs);
            float tipY = VSI_ZERO_Y - dy;
            Vector4 np = new Vector4(VSI_PIVOT_X, VSI_PIVOT_Y, VSI_TIP_X, tipY);
            Vector4 sp = new Vector4(3.6f, 510.0f, 1.0f, vsValid ? 1.0f : 0.0f);

            if (vsiNeedleMaterial != null)
            {
                if (force || (np - _lastVsiNeedleParams).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastVsiNeedleParams = np; vsiNeedleMaterial.SetVector(_idNeedleParams, np); dirty = true; }
                if (force || (sp - _lastVsiStyleParams).sqrMagnitude > VEC_DIRTY_EPS_SQ) { _lastVsiStyleParams = sp; vsiNeedleMaterial.SetVector(_idStyleParams, sp); dirty = true; }
                if (force || amber != _lastVsiAmber) { _lastVsiAmber = amber; vsiNeedleMaterial.SetColor(_idNeedleColor, amber ? _colAmber : _colGreen); dirty = true; }
            }

            bool showReadout = vsValid && absVs >= 200f;
            if (SetActiveIfChanged(vsiReadoutGroup, ref _lastVsiReadoutAct, showReadout, force)) dirty = true;
            if (showReadout && vsiReadoutText != null)
            {
                int idx = Mathf.Clamp(Mathf.RoundToInt(absVs / 100f), 0, VS_MAX_H);
                if (force || idx != _lastVsiIdx) { _lastVsiIdx = idx; vsiReadoutText.text = _vs2Table[idx]; dirty = true; }
                if (force || amber != _lastVsiReadoutAmber) { _lastVsiReadoutAmber = amber; vsiReadoutText.color = amber ? _colAmber : _colGreen; dirty = true; }
                float ry = Mathf.Clamp(-4.33f + dy + (vs >= 0f ? 10f : -10f), -160f, 160f);
                if (force || Mathf.Abs(ry - _lastVsiReadoutY) > DIRTY_EPS)
                {
                    _lastVsiReadoutY = ry;
                    SetLocalY(vsiReadoutGroup.transform, ry);
                    dirty = true;
                }
            }

            return dirty;
        }

        private bool TickHeading(bool active, bool hdgValid, bool lsOn, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(hdgGroup, ref _lastHdgGroup, active, force)) dirty = true;

            float hdg = Wrap360(dataAdapter.hdgDeg);
            Vector4 hp0 = new Vector4(Wrap01(hdg / 360f), PfdTextureMetrics.HdgVisibleSpanU, 0.042f, hdgValid ? 1f : 0f);
            if (headingTapeMaterial != null && (force || (hp0 - _lastHdgParams0).sqrMagnitude > VEC_DIRTY_EPS_SQ))
            {
                _lastHdgParams0 = hp0;
                headingTapeMaterial.SetVector(_idParams0, hp0);
                dirty = true;
            }

            if (SetActiveIfChanged(hdgLubber, ref _lastHdgLubber, hdgValid, force)) dirty = true;

            float tgt = dataAdapter.targetHdgDeg;
            bool hasTgt = hdgValid && tgt >= 0f;
            float diff = hasTgt ? Mathf.DeltaAngle(hdg, tgt) : 0f;
            float bx = diff * PfdTextureMetrics.HdgPxPerDeg;
            bool onTape = hasTgt && Mathf.Abs(bx) <= HDG_TAPE_HALF_W;
            bool mag = dataAdapter.targetHdgManaged;

            if (hdgBugCyan != null)
            {
                if (SetActiveIfChanged(hdgBugCyan.gameObject, ref _lastHdgBugCyan, onTape && !mag, force)) dirty = true;
                if (onTape && !mag && (force || Mathf.Abs(bx - _lastHdgBugX) > DIRTY_EPS)) { _lastHdgBugX = bx; SetLocalX(hdgBugCyan, bx); dirty = true; }
            }
            if (hdgBugMagenta != null)
            {
                if (SetActiveIfChanged(hdgBugMagenta.gameObject, ref _lastHdgBugMag, onTape && mag, force)) dirty = true;
                if (onTape && mag && (force || Mathf.Abs(bx - _lastHdgBugX) > DIRTY_EPS)) { _lastHdgBugX = bx; SetLocalX(hdgBugMagenta, bx); dirty = true; }
            }

            bool ovfL = hasTgt && bx < -HDG_TAPE_HALF_W;
            bool ovfR = hasTgt && bx > HDG_TAPE_HALF_W;
            if (hdgOverflowLeftText != null)
            {
                if (SetActiveIfChanged(hdgOverflowLeftText.gameObject, ref _lastHdgOvfLAct, ovfL, force)) dirty = true;
                if (ovfL)
                {
                    int iv = ((Mathf.RoundToInt(tgt) % 360) + 360) % 360;
                    if (force || iv != _lastHdgOvfVal) { _lastHdgOvfVal = iv; hdgOverflowLeftText.text = _hdg3Table[iv]; hdgOverflowLeftText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }
            if (hdgOverflowRightText != null)
            {
                if (SetActiveIfChanged(hdgOverflowRightText.gameObject, ref _lastHdgOvfRAct, ovfR, force)) dirty = true;
                if (ovfR)
                {
                    int iv = ((Mathf.RoundToInt(tgt) % 360) + 360) % 360;
                    if (force || iv != _lastHdgOvfVal) { _lastHdgOvfVal = iv; hdgOverflowRightText.text = _hdg3Table[iv]; hdgOverflowRightText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }

            if (hdgIlsDagger != null)
            {
                bool showIls = hdgValid && lsOn && dataAdapter.ilsCrsDeg >= 0f;
                if (SetActiveIfChanged(hdgIlsDagger.gameObject, ref _lastHdgIlsAct, showIls, force)) dirty = true;
                if (showIls)
                {
                    float ix = Mathf.Clamp(Mathf.DeltaAngle(hdg, dataAdapter.ilsCrsDeg) * PfdTextureMetrics.HdgPxPerDeg, -HDG_TAPE_HALF_W, HDG_TAPE_HALF_W);
                    if (force || Mathf.Abs(ix - _lastHdgIlsX) > DIRTY_EPS) { _lastHdgIlsX = ix; SetLocalX(hdgIlsDagger, ix); dirty = true; }
                }
            }

            if (hdgTrackDiamond != null)
            {
                if (SetActiveIfChanged(hdgTrackDiamond.gameObject, ref _lastHdgTrkAct, hdgValid, force)) dirty = true;
                if (hdgValid)
                {
                    float tx = Mathf.Clamp(Mathf.DeltaAngle(hdg, dataAdapter.trkDeg) * PfdTextureMetrics.HdgPxPerDeg, -HDG_TAPE_HALF_W, HDG_TAPE_HALF_W);
                    if (force || Mathf.Abs(tx - _lastHdgTrkX) > DIRTY_EPS) { _lastHdgTrkX = tx; SetLocalX(hdgTrackDiamond, tx); dirty = true; }
                }
            }

            return dirty;
        }

        private bool TickLsAndIls(bool lsOn, bool locValid, bool gsValid, bool force)
        {
            bool dirty = false;
            if (SetActiveIfChanged(lsLocGroup, ref _lastLsLocGrp, lsOn, force)) dirty = true;
            if (SetActiveIfChanged(lsGsGroup, ref _lastLsGsGrp, lsOn, force)) dirty = true;

            if (lsLocDiamond != null)
            {
                if (SetActiveIfChanged(lsLocDiamond.gameObject, ref _lastLsLocDiam, locValid, force)) dirty = true;
                if (locValid)
                {
                    float raw = dataAdapter.locDevDots;
                    bool half = Mathf.Abs(raw) > LS_HALF_THRESHOLD_DOTS;
                    bool pegPos = raw >= 0f;
                    float x = (half ? (pegPos ? LS_PEG_DOTS : -LS_PEG_DOTS) : raw) * LS_PX_PER_DOT;
                    if (force || half != _lastLsLocHalf || pegPos != _lastLsLocPegPos)
                    {
                        _lastLsLocHalf = half;
                        _lastLsLocPegPos = pegPos;
                        if (lsLocDiamondFull != null) lsLocDiamondFull.SetActive(!half);
                        if (lsLocDiamondHalf != null)
                        {
                            lsLocDiamondHalf.SetActive(half);
                            lsLocDiamondHalf.transform.localRotation = Quaternion.Euler(0f, 0f, pegPos ? 0f : 180f);
                        }
                        dirty = true;
                    }
                    if (force || Mathf.Abs(x - _lastLsLocX) > DIRTY_EPS) { _lastLsLocX = x; SetLocalX(lsLocDiamond, x); dirty = true; }
                }
            }

            if (lsGsDiamond != null)
            {
                if (SetActiveIfChanged(lsGsDiamond.gameObject, ref _lastLsGsDiam, gsValid, force)) dirty = true;
                if (gsValid)
                {
                    float raw = dataAdapter.gsDevDots;
                    bool half = Mathf.Abs(raw) > LS_HALF_THRESHOLD_DOTS;
                    bool pegPos = raw >= 0f;
                    float y = (half ? (pegPos ? LS_PEG_DOTS : -LS_PEG_DOTS) : raw) * LS_PX_PER_DOT;
                    if (force || half != _lastLsGsHalf || pegPos != _lastLsGsPegPos)
                    {
                        _lastLsGsHalf = half;
                        _lastLsGsPegPos = pegPos;
                        if (lsGsDiamondFull != null) lsGsDiamondFull.SetActive(!half);
                        if (lsGsDiamondHalf != null)
                        {
                            lsGsDiamondHalf.SetActive(half);
                            lsGsDiamondHalf.transform.localRotation = Quaternion.Euler(0f, 0f, pegPos ? 0f : 180f);
                        }
                        dirty = true;
                    }
                    if (force || Mathf.Abs(y - _lastLsGsY) > DIRTY_EPS) { _lastLsGsY = y; SetLocalY(lsGsDiamond, y); dirty = true; }
                }
            }

            bool showIls = lsOn && (dataAdapter.ilsIdent.Length > 0 || dataAdapter.ilsFreq.Length > 0 || dataAdapter.ilsDme.Length > 0);
            if (SetActiveIfChanged(ilsBlockGroup, ref _lastIlsGrp, showIls, force)) dirty = true;
            if (showIls)
            {
                dirty |= SetTmpIfChanged(ilsIdentText, ref _lastIlsIdent, dataAdapter.ilsIdent, force);
                dirty |= SetTmpIfChanged(ilsFreqText, ref _lastIlsFreq, dataAdapter.ilsFreq, force);
                dirty |= SetTmpIfChanged(ilsDmeText, ref _lastIlsDme, dataAdapter.ilsDme, force);
            }

            return dirty;
        }

        private static float PfdPitchToPx(float deg)
        {
            if (deg >= 0f)
            {
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg1) return deg * (PfdTextureMetrics.PitchPosKnotPx1 / PfdTextureMetrics.PitchPosKnotDeg1);
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg2) return PfdTextureMetrics.PitchPosKnotPx1 + (deg - PfdTextureMetrics.PitchPosKnotDeg1) * ((PfdTextureMetrics.PitchPosKnotPx2 - PfdTextureMetrics.PitchPosKnotPx1) / (PfdTextureMetrics.PitchPosKnotDeg2 - PfdTextureMetrics.PitchPosKnotDeg1));
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg3) return PfdTextureMetrics.PitchPosKnotPx2 + (deg - PfdTextureMetrics.PitchPosKnotDeg2) * ((PfdTextureMetrics.PitchPosKnotPx3 - PfdTextureMetrics.PitchPosKnotPx2) / (PfdTextureMetrics.PitchPosKnotDeg3 - PfdTextureMetrics.PitchPosKnotDeg2));
                return PfdTextureMetrics.PitchPosKnotPx3 + (deg - PfdTextureMetrics.PitchPosKnotDeg3) * ((PfdTextureMetrics.PitchPosKnotPx4 - PfdTextureMetrics.PitchPosKnotPx3) / (PfdTextureMetrics.PitchPosKnotDeg4 - PfdTextureMetrics.PitchPosKnotDeg3));
            }
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg4) return deg * (PfdTextureMetrics.PitchNegKnotPx4 / PfdTextureMetrics.PitchNegKnotDeg4);
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg3) return PfdTextureMetrics.PitchNegKnotPx4 + (deg - PfdTextureMetrics.PitchNegKnotDeg4) * ((PfdTextureMetrics.PitchNegKnotPx3 - PfdTextureMetrics.PitchNegKnotPx4) / (PfdTextureMetrics.PitchNegKnotDeg3 - PfdTextureMetrics.PitchNegKnotDeg4));
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg2) return PfdTextureMetrics.PitchNegKnotPx3 + (deg - PfdTextureMetrics.PitchNegKnotDeg3) * ((PfdTextureMetrics.PitchNegKnotPx2 - PfdTextureMetrics.PitchNegKnotPx3) / (PfdTextureMetrics.PitchNegKnotDeg2 - PfdTextureMetrics.PitchNegKnotDeg3));
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg1) return PfdTextureMetrics.PitchNegKnotPx2 + (deg - PfdTextureMetrics.PitchNegKnotDeg2) * ((PfdTextureMetrics.PitchNegKnotPx1 - PfdTextureMetrics.PitchNegKnotPx2) / (PfdTextureMetrics.PitchNegKnotDeg1 - PfdTextureMetrics.PitchNegKnotDeg2));
            return PfdTextureMetrics.PitchNegKnotPx1 + (deg - PfdTextureMetrics.PitchNegKnotDeg1) * ((PfdTextureMetrics.PitchNegKnotPx0 - PfdTextureMetrics.PitchNegKnotPx1) / (PfdTextureMetrics.PitchNegKnotDeg0 - PfdTextureMetrics.PitchNegKnotDeg1));
        }

        private static float VsiFpmToPx(float fpm)
        {
            float sign = fpm < 0f ? -1f : 1f;
            float a = Mathf.Abs(fpm);
            float px;
            if (a <= 1000f) px = a * 0.088f;
            else if (a <= 2000f) px = 88.0f + (a - 1000f) * 0.032f;
            else if (a <= 6000f) px = 120.0f + (a - 2000f) * 0.00825f;
            else px = 153.0f;
            return px * sign;
        }

        private static float SanitizeFinite(float v) { return (v >= -1e9f && v <= 1e9f) ? v : 0f; }
        private static float Wrap01(float v) { return v - Mathf.Floor(v); }
        private static float Wrap360(float d) { float r = d - Mathf.Floor(d / 360f) * 360f; return r >= 360f ? 0f : r; }

        private static void SetLocalX(Transform tf, float x) { Vector3 lp = tf.localPosition; tf.localPosition = new Vector3(x, lp.y, lp.z); }
        private static void SetLocalY(Transform tf, float y) { Vector3 lp = tf.localPosition; tf.localPosition = new Vector3(lp.x, y, lp.z); }
        private static void SetLocalPos(Transform tf, float x, float y) { if (tf != null) tf.localPosition = new Vector3(x, y, 0f); }

        private static bool SetActiveIfChanged(GameObject go, ref bool cache, bool value, bool force)
        {
            if (go == null) return false;
            if (!force && cache == value) return false;
            cache = value;
            go.SetActive(value);
            return true;
        }

        private static bool SetTmpIfChanged(TextMeshProUGUI tmp, ref string cache, string value, bool force)
        {
            if (tmp == null) return false;
            if (!force && cache == value) return false;
            cache = value;
            tmp.text = value;
            return true;
        }

        #region Instance Lookup Table Builders
        private string[] BuildPadded2Table(int count)
        {
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = i < 10 ? "0" + i.ToString() : i.ToString();
            return t;
        }

        private string[] BuildPadded3Table(int count)
        {
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i < 10) t[i] = "00" + i.ToString();
                else if (i < 100) t[i] = "0" + i.ToString();
                else t[i] = i.ToString();
            }
            return t;
        }

        private string[] BuildIntTable(int min, int max)
        {
            int count = max - min + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++) t[i] = (min + i).ToString();
            return t;
        }

        private string[] BuildFlTable(int maxH)
        {
            string[] t = new string[maxH + 1];
            for (int i = 0; i <= maxH; i++)
            {
                if (i < 10) t[i] = "<size=79%>FL</size> 00" + i.ToString();
                else if (i < 100) t[i] = "<size=79%>FL</size> 0" + i.ToString();
                else t[i] = "<size=79%>FL</size> " + i.ToString();
            }
            return t;
        }

        private string[] BuildAltTargetTable(int maxH)
        {
            string[] t = new string[maxH + 1];
            for (int i = 0; i <= maxH; i++)
            {
                if (i == 0) t[i] = "000";
                else t[i] = (i * 100).ToString();
            }
            return t;
        }

        private string[] BuildMachTable(int minH, int maxH)
        {
            int count = maxH - minH + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minH + i;
                t[i] = v < 10 ? ".0" + v.ToString() + "0" : "." + v.ToString() + "0";
            }
            return t;
        }

        private string[] BuildInHgTable(int minH, int maxH)
        {
            int count = maxH - minH + 1;
            string[] t = new string[count];
            for (int i = 0; i < count; i++)
            {
                int v = minH + i;
                int w = v / 100;
                int f = v - w * 100;
                t[i] = f < 10 ? w.ToString() + ".0" + f.ToString() : w.ToString() + "." + f.ToString();
            }
            return t;
        }

        private string[] BuildRaTable(int maxStep)
        {
            string[] t = new string[maxStep + 1];
            for (int i = 0; i <= maxStep; i++) t[i] = (i * 10).ToString();
            return t;
        }

        private string[] BuildMetricTable(int maxStep)
        {
            string[] t = new string[maxStep + 1];
            for (int i = 0; i <= maxStep; i++) t[i] = (i * 10).ToString() + " M";
            return t;
        }
        #endregion
    }
}
