using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdAltitudeSection : UdonSharpBehaviour
    {
        private const int ALT_LABEL_COUNT = 7;
        private const float ALT_MIN_FT = -2000f;
        private const float ALT_MAX_FT = 50000f;
        private const int ALT_MIN_STEP = -4;
        private const int ALT_MAX_STEP = 100;
        private const int ALT_HIGH_MAX_HUNDREDS = 500;
        private const int QNH_MIN_HPA = 900;
        private const int QNH_MAX_HPA = 1099;
        private const int INHG_MIN_H = 2650;
        private const int INHG_MAX_H = 3250;
        private const int METRIC_MIN_STEP = -61;
        private const int METRIC_MAX_STEP = 1600;
        private const float ALT_TAPE_HALF_H = 138.33f;

        public RawImage altTapeRawImage;
        public RawImage altDrum20RawImage;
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

        private PfdDataAdapter _dataAdapter;
        private Material _altTapeMaterial;
        private Material _altDrum20Material;
        private bool _initialized;

        private int _idParams0;
        private int _idMdaBgParams;

        private Color _colGreen;
        private Color _colAmber;
        private Color _colCyan;
        private Color _colMagenta;
        private Color _colWhite;

        private string[] _altPadded3Table;
        private string[] _absHundredsTable;
        private string[] _flTable;
        private string[] _altTargetTable;
        private string[] _qnhTable;
        private string[] _inHgTable;
        private string[] _metricAltTable;

        private float _blinkAccum;

        private Vector4 _lastAltTapeParams0;
        private Vector4 _lastAltDrumParams0;
        private Vector4 _lastAltMdaParams;

        private bool _lastAltGroup;
        private bool _lastAltBordersAct;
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
        private bool _lastMetricBotAmber;
        private int _lastMetricIdx;
        private int _lastMetricTgtIdx;
        private int _lastMetricTgtColor;
        private bool _lastBaroStdAct;
        private bool _lastBaroQnhAct;
        private int _lastBaroQnhIdx;
        private bool _lastBaroInHg;

        public void _Initialize(PfdDataAdapter adapter, Material tapeMat, Material drumMat)
        {
            _dataAdapter = adapter;
            _altTapeMaterial = tapeMat;
            _altDrum20Material = drumMat;
            if (altTapeRawImage != null && tapeMat != null)
            {
                altTapeRawImage.material = tapeMat;
            }
            if (altDrum20RawImage != null && drumMat != null)
            {
                altDrum20RawImage.material = drumMat;
            }
            if (!_initialized)
            {
                _initialized = true;
                _idParams0 = VRCShader.PropertyToID("_Params0");
                _idMdaBgParams = VRCShader.PropertyToID("_MdaBgParams");
                _colGreen = new Color(0f, 1f, 0f, 1f);
                _colAmber = new Color(230f / 255f, 128f / 255f, 0f, 1f);
                _colCyan = new Color(0f, 1f, 1f, 1f);
                _colMagenta = new Color(201f / 255f, 117f / 255f, 201f / 255f, 1f);
                _colWhite = Color.white;
                _altPadded3Table = PfdUiHelpers.BuildPadded3Table(501);
                _absHundredsTable = PfdUiHelpers.BuildIntTable(0, ALT_HIGH_MAX_HUNDREDS);
                _flTable = PfdUiHelpers.BuildFlTable(ALT_HIGH_MAX_HUNDREDS);
                _altTargetTable = PfdUiHelpers.BuildAltTargetTable(ALT_HIGH_MAX_HUNDREDS);
                _qnhTable = PfdUiHelpers.BuildIntTable(QNH_MIN_HPA, QNH_MAX_HPA);
                _inHgTable = PfdUiHelpers.BuildInHgTable(INHG_MIN_H, INHG_MAX_H);
                _metricAltTable = PfdUiHelpers.BuildMetricValueTable(METRIC_MIN_STEP, METRIC_MAX_STEP);
                _lastAltLabelY = new float[ALT_LABEL_COUNT];
                _lastAltLabelAct = new bool[ALT_LABEL_COUNT];
                _lastAltLabelIdx = new int[ALT_LABEL_COUNT];
                _lastAltChevAct = new bool[ALT_LABEL_COUNT];
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastMetricTgtIdx = int.MinValue;
            _lastMetricTgtColor = -1;
            _lastAltBugY = PfdUiHelpers.InvalidFloat;
            _lastAltGndBarY = PfdUiHelpers.InvalidFloat;
            _lastAltGndBarH = PfdUiHelpers.InvalidFloat;
            _lastAltCenterStep = int.MinValue;
            _lastAltHighIdx = int.MinValue;
            _lastAltTargetIdx = int.MinValue;
            _lastMetricIdx = int.MinValue;
            _lastAltTgtOnIdx = int.MinValue;
            _lastAltTgtOnColor = -1;
            _lastAltTgtOnBgY = PfdUiHelpers.InvalidFloat;
            _lastAltBoxYellowAlpha = PfdUiHelpers.InvalidFloat;
            _lastAlertTargetAlt = PfdUiHelpers.InvalidFloat;
            _altAlertState = 0;
            _prevAltErr = PfdUiHelpers.InvalidFloat;
            _lastBaroQnhIdx = int.MinValue;

            if (_lastAltLabelY != null)
            {
                for (int i = 0; i < _lastAltLabelY.Length; i++)
                {
                    _lastAltLabelY[i] = PfdUiHelpers.InvalidFloat;
                    _lastAltLabelIdx[i] = int.MinValue;
                }
            }
        }

        public bool _Tick(bool active, float elapsed, bool force)
        {
            if (_dataAdapter == null) return false;
            if (elapsed > 0f)
            {
                _blinkAccum += elapsed;
            }
            bool blinkOn = (((int)Mathf.Floor(_blinkAccum * 2.0f)) & 1) == 0;
            bool altValid = active && _dataAdapter.altValid;
            bool dirty = false;

            if (PfdUiHelpers.SetActiveIfChanged(altGroup, ref _lastAltGroup, active, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(altBordersGroup, ref _lastAltBordersAct, altValid, force)) dirty = true;

            float altFt = Mathf.Clamp(_dataAdapter.altFt, ALT_MIN_FT, ALT_MAX_FT);
            bool isNeg = altFt < -0.5f;
            float absAlt = Mathf.Abs(altFt);

            float tapePhaseV = PfdUiHelpers.Wrap01(altFt / PfdTextureMetrics.AltFeetPerRepeat);
            float drum20PhaseV = PfdUiHelpers.Wrap01(absAlt / 100.0f);
            float altHundredFloor = Mathf.Floor(absAlt / 100.0f);
            float carry100 = Mathf.Clamp01((absAlt - altHundredFloor * 100.0f - 80.0f) / 20.0f);
            float drum100PhaseV = PfdUiHelpers.Wrap01((altHundredFloor + carry100) / 10.0f);

            Vector4 at0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, altValid ? 1f : 0f);
            Vector4 ad0 = new Vector4(tapePhaseV, drum20PhaseV, drum100PhaseV, altValid ? 2f : 0f);
            bool belowMda = altValid && _dataAdapter.mdaFt >= 0f && altFt <= _dataAdapter.mdaFt;
            Vector4 mda = new Vector4(belowMda ? 1f : 0f, 0.44942f, 0f, 0f);

            if (_altTapeMaterial != null)
            {
                if (force || (at0 - _lastAltTapeParams0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastAltTapeParams0 = at0; _altTapeMaterial.SetVector(_idParams0, at0); dirty = true; }
                if (force || (mda - _lastAltMdaParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastAltMdaParams = mda; _altTapeMaterial.SetVector(_idMdaBgParams, mda); dirty = true; }
            }
            if (_altDrum20Material != null)
            {
                if (force || (ad0 - _lastAltDrumParams0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastAltDrumParams0 = ad0; _altDrum20Material.SetVector(_idParams0, ad0); dirty = true; }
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
                        if (PfdUiHelpers.SetActiveIfChanged(tf.gameObject, ref _lastAltLabelAct[i], show, force)) dirty = true;
                        if (show)
                        {
                            if (force || Mathf.Abs(y - _lastAltLabelY[i]) > PfdUiHelpers.DirtyEps)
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
                        if (PfdUiHelpers.SetActiveIfChanged(altChevronObjects[i], ref _lastAltChevAct[i], show, force)) dirty = true;
                    }
                }
            }

            float tgtAlt = _dataAdapter.targetAltFt;
            float tgtY = (tgtAlt - altFt) * pxPerFt;
            float altErrRaw = Mathf.Abs(altFt - tgtAlt);
            bool onScale = altValid && Mathf.Abs(tgtY) <= ALT_TAPE_HALF_H;
            bool showBug = onScale;
            bool showOnScaleText = onScale;
            bool mag = _dataAdapter.targetAltManaged;
            bool gsCap = _dataAdapter.gsCaptured;
            bool inhibitAlert = !altValid || _dataAdapter.onGround || _dataAdapter.gearDown || gsCap || (_dataAdapter.slatsExtended && _dataAdapter.gearDown);
            bool alertApproach = false;
            bool alertDev = false;

            if (_dataAdapter.useTestOverride)
            {
                alertApproach = !inhibitAlert && altErrRaw > 200f && altErrRaw <= 750f;
                alertDev = !inhibitAlert && altErrRaw > 750f && _dataAdapter.altFt > 0f;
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
                alertDev = _altAlertState == 3;
            }

            if (altTargetBugCyan != null)
            {
                bool s = showBug && !mag && !gsCap;
                if (PfdUiHelpers.SetActiveIfChanged(altTargetBugCyan.gameObject, ref _lastAltBugCyan, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > PfdUiHelpers.DirtyEps)) { _lastAltBugY = tgtY; PfdUiHelpers.SetLocalY(altTargetBugCyan, tgtY); dirty = true; }
            }
            if (altTargetBugMagenta != null)
            {
                bool s = showBug && mag;
                if (PfdUiHelpers.SetActiveIfChanged(altTargetBugMagenta.gameObject, ref _lastAltBugMag, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > PfdUiHelpers.DirtyEps)) { _lastAltBugY = tgtY; PfdUiHelpers.SetLocalY(altTargetBugMagenta, tgtY); dirty = true; }
            }
            if (altTargetBugWhite != null)
            {
                bool s = showBug && !mag && gsCap;
                if (PfdUiHelpers.SetActiveIfChanged(altTargetBugWhite.gameObject, ref _lastAltBugWhite, s, force)) dirty = true;
                if (s && (force || Mathf.Abs(tgtY - _lastAltBugY) > PfdUiHelpers.DirtyEps)) { _lastAltBugY = tgtY; PfdUiHelpers.SetLocalY(altTargetBugWhite, tgtY); dirty = true; }
            }
            if (altTargetOnScaleBg != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(altTargetOnScaleBg, ref _lastAltTgtOnBg, showOnScaleText, force)) dirty = true;
                if (showOnScaleText)
                {
                    if (force || Mathf.Abs(tgtY - _lastAltTgtOnBgY) > PfdUiHelpers.DirtyEps) { _lastAltTgtOnBgY = tgtY; PfdUiHelpers.SetLocalY(altTargetOnScaleBg.transform, tgtY); dirty = true; }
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
                bool showGnd = altValid && _dataAdapter.raFt >= 0f && _dataAdapter.raFt < 570f;
                if (PfdUiHelpers.SetActiveIfChanged(altGroundRefBar.gameObject, ref _lastAltGndBar, showGnd, force)) dirty = true;
                if (showGnd)
                {
                    float gndTopY = Mathf.Clamp(-4.33f - _dataAdapter.raFt * pxPerFt, -142.67f, 134.0f);
                    float botY = -142.67f;
                    float h = Mathf.Max(0f, gndTopY - botY);
                    if (force || Mathf.Abs(gndTopY - _lastAltGndBarY) > PfdUiHelpers.DirtyEps || Mathf.Abs(h - _lastAltGndBarH) > PfdUiHelpers.DirtyEps)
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
            if (PfdUiHelpers.SetActiveIfChanged(altBoxBorderYellow, ref _lastAltBoxYellow, showYellowBox, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(altBoxBorderAmber, ref _lastAltBoxAmber, showAmberBox, force)) dirty = true;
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
                if (PfdUiHelpers.SetActiveIfChanged(altHighDigitsText.gameObject, ref _lastAltHighAct, altValid, force)) dirty = true;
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
            if (PfdUiHelpers.SetActiveIfChanged(altNegBadge, ref _lastAltNeg, altValid && isNeg, force)) dirty = true;

            bool showTgtTop = altValid && tgtY > ALT_TAPE_HALF_H;
            bool showTgtBot = altValid && tgtY < -ALT_TAPE_HALF_H;
            if (altTargetTopText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(altTargetTopText.gameObject, ref _lastAltTargetTopAct, showTgtTop, force)) dirty = true;
            }
            if (altTargetBottomText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(altTargetBottomText.gameObject, ref _lastAltTargetBotAct, showTgtBot, force)) dirty = true;
            }
            if (showTgtTop || showTgtBot)
            {
                bool isStd = _dataAdapter.baroIsStd;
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

            bool showMetric = altValid && _dataAdapter.metricAltOn;
            if (PfdUiHelpers.SetActiveIfChanged(metricAltTopGroup, ref _lastMetricTopAct, showMetric, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(metricAltBottomBox, ref _lastMetricBotAct, showMetric, force)) dirty = true;
            if (showMetric)
            {
                int mStep = Mathf.Clamp(Mathf.RoundToInt(altFt * 0.3048f / 10f), METRIC_MIN_STEP, METRIC_MAX_STEP);
                int mIdx = mStep - METRIC_MIN_STEP;
                if (force || mIdx != _lastMetricIdx)
                {
                    _lastMetricIdx = mIdx;
                    if (metricAltBottomText != null) metricAltBottomText.text = _metricAltTable[mIdx];
                    dirty = true;
                }
                if (metricAltBottomText != null && (force || belowMda != _lastMetricBotAmber))
                {
                    _lastMetricBotAmber = belowMda;
                    metricAltBottomText.color = belowMda ? _colAmber : _colGreen;
                    dirty = true;
                }
                int tgtMStep = Mathf.Clamp(Mathf.RoundToInt(tgtAlt * 0.3048f / 10f), METRIC_MIN_STEP, METRIC_MAX_STEP);
                int tgtMIdx = tgtMStep - METRIC_MIN_STEP;
                if (force || tgtMIdx != _lastMetricTgtIdx)
                {
                    _lastMetricTgtIdx = tgtMIdx;
                    if (metricAltTopText != null) metricAltTopText.text = _metricAltTable[tgtMIdx];
                    dirty = true;
                }
                int tgtColKey = mag ? 2 : (gsCap ? 1 : 0);
                if (metricAltTopText != null && (force || tgtColKey != _lastMetricTgtColor))
                {
                    _lastMetricTgtColor = tgtColKey;
                    metricAltTopText.color = tgtColKey == 2 ? _colMagenta : (tgtColKey == 1 ? _colWhite : _colCyan);
                    dirty = true;
                }
            }

            bool showBaro = altValid && !_dataAdapter.baroHide;
            bool isStdBaro = _dataAdapter.baroIsStd;
            if (PfdUiHelpers.SetActiveIfChanged(baroStdBox, ref _lastBaroStdAct, showBaro && isStdBaro, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(baroQnhBox, ref _lastBaroQnhAct, showBaro && !isStdBaro, force)) dirty = true;
            if (showBaro && !isStdBaro && baroQnhText != null)
            {
                bool inHg = _dataAdapter.baroIsInHg;
                int idx = inHg
                    ? Mathf.Clamp(Mathf.RoundToInt(_dataAdapter.baroQnhHpa * 2.952998f), INHG_MIN_H, INHG_MAX_H) - INHG_MIN_H
                    : Mathf.Clamp(_dataAdapter.baroQnhHpa, QNH_MIN_HPA, QNH_MAX_HPA) - QNH_MIN_HPA;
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
    }
}
