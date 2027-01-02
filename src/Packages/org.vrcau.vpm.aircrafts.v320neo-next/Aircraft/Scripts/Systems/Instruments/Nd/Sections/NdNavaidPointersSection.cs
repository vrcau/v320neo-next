using TMPro;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdNavaidPointersSection : UdonSharpBehaviour
    {
        [Header("Bearing Pointers (ROSE: r=83.25..166.5; ARC: r=245.5..327.85)")]
        public GameObject p1VorPointerGo;
        public Transform p1VorPivot;
        public GameObject p1VorRoseGo;
        public GameObject p1VorArcGo;

        public GameObject p1AdfPointerGo;
        public Transform p1AdfPivot;
        public GameObject p1AdfRoseGo;
        public GameObject p1AdfArcGo;

        public GameObject p2VorPointerGo;
        public Transform p2VorPivot;
        public GameObject p2VorRoseGo;
        public GameObject p2VorArcGo;

        public GameObject p2AdfPointerGo;
        public Transform p2AdfPivot;
        public GameObject p2AdfRoseGo;
        public GameObject p2AdfArcGo;

        [Header("Bottom-Left Block (Pointer 1)")]
        public GameObject blRootGo;
        public GameObject blVorIconGo;
        public GameObject blAdfIconGo;
        public TextMeshProUGUI blTypeText;
        public TextMeshProUGUI blIdentFreqText;
        public GameObject blTuningRGo;
        public GameObject blDmeGroupGo;
        public TextMeshProUGUI blDmeValText;
        public TextMeshProUGUI blRxFlagText;
        public GameObject blDmeFlagGo;

        [Header("Bottom-Right Block (Pointer 2)")]
        public GameObject brRootGo;
        public GameObject brVorIconGo;
        public GameObject brAdfIconGo;
        public TextMeshProUGUI brTypeVorText;
        public TextMeshProUGUI brTypeAdfText;
        public TextMeshProUGUI brIdentFreqVorText;
        public TextMeshProUGUI brIdentFreqAdfText;
        public GameObject brTuningRGo;
        public GameObject brDmeGroupGo;
        public TextMeshProUGUI brDmeValText;
        public TextMeshProUGUI brRxFlagText;
        public GameObject brDmeFlagGo;

        private NdDataAdapter _data;
        private bool _initialized;

        private string[] _int0To999;
        private string[] _dmeTenths;

        private bool _lastP1VorActive;
        private bool _lastP1AdfActive;
        private float _lastP1VorRot;
        private float _lastP1AdfRot;
        private bool _lastP2VorActive;
        private bool _lastP2AdfActive;
        private float _lastP2VorRot;
        private float _lastP2AdfRot;

        private bool _lastP1VorRose;
        private bool _lastP1VorArc;
        private bool _lastP1AdfRose;
        private bool _lastP1AdfArc;
        private bool _lastP2VorRose;
        private bool _lastP2VorArc;
        private bool _lastP2AdfRose;
        private bool _lastP2AdfArc;

        private Vector2 _lastP1VorPos;
        private Vector2 _lastP1AdfPos;
        private Vector2 _lastP2VorPos;
        private Vector2 _lastP2AdfPos;

        private bool _lastBlRootActive;
        private bool _lastBlVorIcon;
        private bool _lastBlAdfIcon;
        private string _lastBlType;
        private int _lastBlTypeCol;
        private string _lastBlIdentFreq;
        private int _lastBlIdentFreqCol;
        private bool _lastBlTuningR;
        private bool _lastBlDmeActive;
        private string _lastBlDmeVal;
        private bool _lastBlRxFlagActive;
        private string _lastBlRxFlagText;
        private bool _lastBlDmeFlagActive;
        private int _cachedP1Freq;
        private byte _cachedP1Sel;
        private string _cachedP1FreqStr;

        private bool _lastBrRootActive;
        private bool _lastBrVorIcon;
        private bool _lastBrAdfIcon;
        private bool _lastBrTypeVorActive;
        private bool _lastBrTypeAdfActive;
        private bool _lastBrFreqVorActive;
        private bool _lastBrFreqAdfActive;
        private string _lastBrFreqVor;
        private string _lastBrFreqAdf;
        private bool _lastBrTuningR;
        private bool _lastBrDmeActive;
        private string _lastBrDmeVal;
        private bool _lastBrRxFlagActive;
        private string _lastBrRxFlagText;
        private bool _lastBrDmeFlagActive;
        private int _cachedP2Freq;
        private byte _cachedP2Sel;
        private string _cachedP2FreqStr;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            if (_initialized) return;
            _initialized = true;

            _int0To999 = NdUiHelpers.BuildIntTable(1000);
            _dmeTenths = NdUiHelpers.BuildDmeTenthsTable(200);
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastP1VorRot = NdUiHelpers.InvalidFloat;
            _lastP1AdfRot = NdUiHelpers.InvalidFloat;
            _lastP2VorRot = NdUiHelpers.InvalidFloat;
            _lastP2AdfRot = NdUiHelpers.InvalidFloat;

            _lastP1VorPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastP1AdfPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastP2VorPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastP2AdfPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);

            _lastBlType = null;
            _lastBlIdentFreq = null;
            _lastBlDmeVal = null;
            _lastBlRxFlagText = null;
            _cachedP1Freq = -1;
            _cachedP1Sel = 255;
            _cachedP1FreqStr = "";

            _lastBrFreqVor = null;
            _lastBrFreqAdf = null;
            _lastBrDmeVal = null;
            _lastBrRxFlagText = null;
            _cachedP2Freq = -1;
            _cachedP2Sel = 255;
            _cachedP2FreqStr = "";
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool hdgValid = active && _data.hdgValid;
            bool isArc = _data.isArc;
            float pivX = isArc ? -0.5f : 0f;
            float pivY = isArc ? (256f - NdUiHelpers.ArcCy) : 0f;

            byte p1Sel = _data.p1Selector;
            byte p2Sel = _data.p2Selector;

            bool p1IsVor = p1Sel == (byte)NavigationDisplayVorAdfSelector.Vor;
            bool p1IsAdf = p1Sel == (byte)NavigationDisplayVorAdfSelector.Adf;
            bool p2IsVor = p2Sel == (byte)NavigationDisplayVorAdfSelector.Vor;
            bool p2IsAdf = p2Sel == (byte)NavigationDisplayVorAdfSelector.Adf;

            bool showP1VorPtr = hdgValid && p1IsVor && _data.p1SignalValid && !_data.p1RxFlagVisible;
            bool showP1AdfPtr = active && p1IsAdf && _data.p1SignalValid && !_data.p1RxFlagVisible;
            bool showP2VorPtr = hdgValid && p2IsVor && _data.p2SignalValid && !_data.p2RxFlagVisible;
            bool showP2AdfPtr = active && p2IsAdf && _data.p2SignalValid && !_data.p2RxFlagVisible;

            dirty |= NdUiHelpers.SetActiveIfChanged(p1VorPointerGo, ref _lastP1VorActive, showP1VorPtr, force);
            if (showP1VorPtr)
            {
                dirty |= NdUiHelpers.SetLocalPosIfChanged(p1VorPivot, ref _lastP1VorPos, pivX, pivY, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p1VorRoseGo, ref _lastP1VorRose, !isArc, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p1VorArcGo, ref _lastP1VorArc, isArc, force);
                dirty |= NdUiHelpers.SetRotIfChanged(p1VorPivot, ref _lastP1VorRot, -_data.p1RelBearingDeg, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(p1AdfPointerGo, ref _lastP1AdfActive, showP1AdfPtr, force);
            if (showP1AdfPtr)
            {
                dirty |= NdUiHelpers.SetLocalPosIfChanged(p1AdfPivot, ref _lastP1AdfPos, pivX, pivY, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p1AdfRoseGo, ref _lastP1AdfRose, !isArc, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p1AdfArcGo, ref _lastP1AdfArc, isArc, force);
                dirty |= NdUiHelpers.SetRotIfChanged(p1AdfPivot, ref _lastP1AdfRot, -_data.p1RelBearingDeg, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(p2VorPointerGo, ref _lastP2VorActive, showP2VorPtr, force);
            if (showP2VorPtr)
            {
                dirty |= NdUiHelpers.SetLocalPosIfChanged(p2VorPivot, ref _lastP2VorPos, pivX, pivY, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p2VorRoseGo, ref _lastP2VorRose, !isArc, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p2VorArcGo, ref _lastP2VorArc, isArc, force);
                dirty |= NdUiHelpers.SetRotIfChanged(p2VorPivot, ref _lastP2VorRot, -_data.p2RelBearingDeg, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(p2AdfPointerGo, ref _lastP2AdfActive, showP2AdfPtr, force);
            if (showP2AdfPtr)
            {
                dirty |= NdUiHelpers.SetLocalPosIfChanged(p2AdfPivot, ref _lastP2AdfPos, pivX, pivY, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p2AdfRoseGo, ref _lastP2AdfRose, !isArc, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(p2AdfArcGo, ref _lastP2AdfArc, isArc, force);
                dirty |= NdUiHelpers.SetRotIfChanged(p2AdfPivot, ref _lastP2AdfRot, -_data.p2RelBearingDeg, force);
            }

            bool showBl = active && (p1IsVor || p1IsAdf);
            dirty |= NdUiHelpers.SetActiveIfChanged(blRootGo, ref _lastBlRootActive, showBl, force);
            if (showBl)
            {
                Color col = p1IsVor ? Color.white : new Color(0f, 1f, 0f, 1f);
                dirty |= NdUiHelpers.SetActiveIfChanged(blVorIconGo, ref _lastBlVorIcon, p1IsVor, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(blAdfIconGo, ref _lastBlAdfIcon, p1IsAdf, force);
                dirty |= NdUiHelpers.SetTmpIfChanged(blTypeText, ref _lastBlType, p1IsVor ? "VOR1" : "ADF1", force);
                dirty |= NdUiHelpers.SetTmpColorIfChanged(blTypeText, ref _lastBlTypeCol, col, force);

                bool rxFlag = _data.p1RxFlagVisible;
                dirty |= NdUiHelpers.SetActiveIfChanged(blRxFlagText != null ? blRxFlagText.gameObject : null, ref _lastBlRxFlagActive, rxFlag, force);
                if (rxFlag)
                {
                    dirty |= NdUiHelpers.SetTmpIfChanged(blRxFlagText, ref _lastBlRxFlagText, p1IsVor ? "VOR 1" : "ADF 1", force);
                    dirty |= NdUiHelpers.SetTmpIfChanged(blIdentFreqText, ref _lastBlIdentFreq, "", force);
                }
                else
                {
                    string line2 = FormatLine2(_data.p1Ident, _data.p1Tuned, _data.p1FreqKhzOrHz, p1Sel, ref _cachedP1Freq, ref _cachedP1Sel, ref _cachedP1FreqStr);
                    dirty |= NdUiHelpers.SetTmpIfChanged(blIdentFreqText, ref _lastBlIdentFreq, line2, force);
                    dirty |= NdUiHelpers.SetTmpColorIfChanged(blIdentFreqText, ref _lastBlIdentFreqCol, col, force);
                }

                bool showR = !rxFlag && _data.p1TuningSource == (byte)RadioNavTuningSource.DraimsBackup;
                dirty |= NdUiHelpers.SetActiveIfChanged(blTuningRGo, ref _lastBlTuningR, showR, force);

                bool showDmeFlag = p1IsVor && _data.p1DmeFlagVisible;
                bool showDme = p1IsVor && !showDmeFlag;
                dirty |= NdUiHelpers.SetActiveIfChanged(blDmeFlagGo, ref _lastBlDmeFlagActive, showDmeFlag, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(blDmeGroupGo, ref _lastBlDmeActive, showDme, force);
                if (showDme)
                {
                    string dmeStr = FormatDme(_data.p1DmeValid, _data.p1DmeNm);
                    dirty |= NdUiHelpers.SetTmpIfChanged(blDmeValText, ref _lastBlDmeVal, dmeStr, force);
                }
            }

            bool showBr = active && (p2IsVor || p2IsAdf);
            dirty |= NdUiHelpers.SetActiveIfChanged(brRootGo, ref _lastBrRootActive, showBr, force);
            if (showBr)
            {
                dirty |= NdUiHelpers.SetActiveIfChanged(brVorIconGo, ref _lastBrVorIcon, p2IsVor, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(brAdfIconGo, ref _lastBrAdfIcon, p2IsAdf, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(brTypeVorText != null ? brTypeVorText.gameObject : null, ref _lastBrTypeVorActive, p2IsVor, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(brTypeAdfText != null ? brTypeAdfText.gameObject : null, ref _lastBrTypeAdfActive, p2IsAdf, force);

                bool rxFlag = _data.p2RxFlagVisible;
                dirty |= NdUiHelpers.SetActiveIfChanged(brRxFlagText != null ? brRxFlagText.gameObject : null, ref _lastBrRxFlagActive, rxFlag, force);
                if (rxFlag)
                {
                    dirty |= NdUiHelpers.SetTmpIfChanged(brRxFlagText, ref _lastBrRxFlagText, p2IsVor ? "VOR 2" : "ADF 2", force);
                    dirty |= NdUiHelpers.SetActiveIfChanged(brIdentFreqVorText != null ? brIdentFreqVorText.gameObject : null, ref _lastBrFreqVorActive, false, force);
                    dirty |= NdUiHelpers.SetActiveIfChanged(brIdentFreqAdfText != null ? brIdentFreqAdfText.gameObject : null, ref _lastBrFreqAdfActive, false, force);
                }
                else
                {
                    string line2 = FormatLine2(_data.p2Ident, _data.p2Tuned, _data.p2FreqKhzOrHz, p2Sel, ref _cachedP2Freq, ref _cachedP2Sel, ref _cachedP2FreqStr);
                    dirty |= NdUiHelpers.SetActiveIfChanged(brIdentFreqVorText != null ? brIdentFreqVorText.gameObject : null, ref _lastBrFreqVorActive, p2IsVor, force);
                    dirty |= NdUiHelpers.SetActiveIfChanged(brIdentFreqAdfText != null ? brIdentFreqAdfText.gameObject : null, ref _lastBrFreqAdfActive, p2IsAdf, force);
                    if (p2IsVor) dirty |= NdUiHelpers.SetTmpIfChanged(brIdentFreqVorText, ref _lastBrFreqVor, line2, force);
                    else dirty |= NdUiHelpers.SetTmpIfChanged(brIdentFreqAdfText, ref _lastBrFreqAdf, line2, force);
                }

                bool showR = !rxFlag && _data.p2TuningSource == (byte)RadioNavTuningSource.DraimsBackup;
                dirty |= NdUiHelpers.SetActiveIfChanged(brTuningRGo, ref _lastBrTuningR, showR, force);

                bool showDmeFlag = p2IsVor && _data.p2DmeFlagVisible;
                bool showDme = p2IsVor && !showDmeFlag;
                dirty |= NdUiHelpers.SetActiveIfChanged(brDmeFlagGo, ref _lastBrDmeFlagActive, showDmeFlag, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(brDmeGroupGo, ref _lastBrDmeActive, showDme, force);
                if (showDme)
                {
                    string dmeStr = FormatDme(_data.p2DmeValid, _data.p2DmeNm);
                    dirty |= NdUiHelpers.SetTmpIfChanged(brDmeValText, ref _lastBrDmeVal, dmeStr, force);
                }
            }

            return dirty;
        }

        private string FormatLine2(string ident, bool tuned, int rawFreq, byte sel, ref int cachedFreq, ref byte cachedSel, ref string cachedStr)
        {
            if (!string.IsNullOrEmpty(ident)) return ident;
            if (!tuned || rawFreq <= 0) return "";
            if (rawFreq != cachedFreq || sel != cachedSel)
            {
                cachedFreq = rawFreq;
                cachedSel = sel;
                if (sel == (byte)NavigationDisplayVorAdfSelector.Vor)
                {
                    int mhz = rawFreq / 1000;
                    int frac2 = (rawFreq % 1000) / 10;
                    string fStr = frac2 < 10 ? "0" + frac2.ToString() : frac2.ToString();
                    cachedStr = mhz.ToString() + "<size=81%>." + fStr + "</size>";
                }
                else
                {
                    int khz = rawFreq / 1000;
                    int frac1 = (rawFreq % 1000) / 100;
                    cachedStr = khz.ToString() + "<size=81%>." + frac1.ToString() + "</size>";
                }
            }
            return cachedStr;
        }

        private string FormatDme(bool dmeValid, float dmeNm)
        {
            if (!dmeValid || dmeNm < 0f) return "---";
            int tenths = Mathf.RoundToInt(dmeNm * 10f);
            if (tenths < 200)
            {
                return _dmeTenths[Mathf.Clamp(tenths, 0, 199)];
            }
            int whole = Mathf.Clamp(Mathf.RoundToInt(dmeNm), 0, 999);
            return _int0To999[whole];
        }
    }
}
