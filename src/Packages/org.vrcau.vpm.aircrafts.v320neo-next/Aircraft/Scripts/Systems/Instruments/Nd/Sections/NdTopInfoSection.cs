using TMPro;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdTopInfoSection : UdonSharpBehaviour
    {
        [Header("Top-Left GS / TAS / Wind")]
        public GameObject topLeftGroupGo;
        public TextMeshProUGUI gsValText;
        public TextMeshProUGUI tasValText;
        public TextMeshProUGUI windDirText;
        public TextMeshProUGUI windSpdText;
        public GameObject windArrowGo;
        public Transform windArrowPivot;

        [Header("Top-Right ROSE NAV / ARC Waypoint (TODO bus)")]
        public GameObject navWptGroupGo;
        public TextMeshProUGUI navWptText;
        public TextMeshProUGUI navWptBrgText;
        public TextMeshProUGUI navWptEtaText;

        [Header("Top-Right ROSE VOR Block")]
        public GameObject vorGroupGo;
        public TextMeshProUGUI vorLabelText;
        public TextMeshProUGUI vorFreqText;
        public TextMeshProUGUI vorCrsValText;
        public TextMeshProUGUI vorIdentText;

        [Header("Top-Right ROSE LS Block (EIS2 Magenta)")]
        public GameObject lsGroupGo;
        public TextMeshProUGUI lsLabelText;
        public TextMeshProUGUI lsFreqText;
        public TextMeshProUGUI lsCrsValText;
        public TextMeshProUGUI lsIdentText;

        private NdDataAdapter _data;
        private bool _initialized;

        private string[] _int0To999;
        private string[] _pad3;
        private Color _colMagenta;

        private bool _lastTopLeftActive;
        private string _lastGs;
        private string _lastTas;
        private string _lastWindDir;
        private string _lastWindSpd;
        private bool _lastWindArrowActive;
        private float _lastWindArrowRot;

        private bool _lastNavWptActive;
        private string _lastNavWpt;
        private string _lastNavBrg;
        private string _lastNavEta;

        private bool _lastVorActive;
        private string _lastVorLabel;
        private string _lastVorFreq;
        private int _cachedVorFreqKhz;
        private string _cachedVorFreqStr;
        private string _lastVorCrs;
        private string _lastVorIdent;

        private bool _lastLsActive;
        private string _lastLsLabel;
        private string _lastLsFreq;
        private int _cachedLsFreqKhz;
        private string _cachedLsFreqStr;
        private string _lastLsCrs;
        private int _lastLsCrsCol;
        private string _lastLsIdent;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            if (_initialized) return;
            _initialized = true;

            _int0To999 = NdUiHelpers.BuildIntTable(1000);
            _pad3 = NdUiHelpers.BuildPadded3Table(360);
            _colMagenta = NdUiHelpers.GetLsMagenta();
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastGs = null;
            _lastTas = null;
            _lastWindDir = null;
            _lastWindSpd = null;
            _lastWindArrowRot = NdUiHelpers.InvalidFloat;
            _lastNavWpt = null;
            _lastNavBrg = null;
            _lastNavEta = null;
            _lastVorLabel = null;
            _lastVorFreq = null;
            _cachedVorFreqKhz = -1;
            _cachedVorFreqStr = "---.--";
            _lastVorCrs = null;
            _lastVorIdent = null;
            _lastLsLabel = null;
            _lastLsFreq = null;
            _cachedLsFreqKhz = -1;
            _cachedLsFreqStr = "---.--";
            _lastLsCrs = null;
            _lastLsCrsCol = 0;
            _lastLsIdent = null;
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            dirty |= NdUiHelpers.SetActiveIfChanged(topLeftGroupGo, ref _lastTopLeftActive, active, force);
            if (!active)
            {
                dirty |= NdUiHelpers.SetActiveIfChanged(navWptGroupGo, ref _lastNavWptActive, false, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(vorGroupGo, ref _lastVorActive, false, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(lsGroupGo, ref _lastLsActive, false, force);
                return dirty;
            }

            string gsStr = _data.gsValid ? _int0To999[Mathf.Clamp(_data.gsKt, 0, 999)] : "---";
            string tasStr = _data.tasValid ? _int0To999[Mathf.Clamp(_data.tasKt, 0, 999)] : "---";
            dirty |= NdUiHelpers.SetTmpIfChanged(gsValText, ref _lastGs, gsStr, force);
            dirty |= NdUiHelpers.SetTmpIfChanged(tasValText, ref _lastTas, tasStr, force);

            string wDirStr = _data.windValid ? _pad3[Mathf.Clamp(_data.windFromDeg, 0, 359)] : "---";
            string wSpdStr = _data.windValid ? _int0To999[Mathf.Clamp(_data.windSpeedKt, 0, 999)] : "--";
            dirty |= NdUiHelpers.SetTmpIfChanged(windDirText, ref _lastWindDir, wDirStr, force);
            dirty |= NdUiHelpers.SetTmpIfChanged(windSpdText, ref _lastWindSpd, wSpdStr, force);

            bool showArrow = _data.showWindArrow;
            dirty |= NdUiHelpers.SetActiveIfChanged(windArrowGo, ref _lastWindArrowActive, showArrow, force);
            if (showArrow)
            {
                float screenDeg = NdUiHelpers.Wrap360(_data.windFromDeg + 180f - _data.hdgDeg);
                dirty |= NdUiHelpers.SetRotIfChanged(windArrowPivot, ref _lastWindArrowRot, -screenDeg, force);
            }

            bool isVor = _data.isRoseVor;
            bool isLs = _data.isRoseLs;
            bool showNavWpt = !isVor && !isLs && !string.IsNullOrEmpty(_data.toWpt);
            dirty |= NdUiHelpers.SetActiveIfChanged(navWptGroupGo, ref _lastNavWptActive, showNavWpt, force);
            if (showNavWpt)
            {
                dirty |= NdUiHelpers.SetTmpIfChanged(navWptText, ref _lastNavWpt, _data.toWpt, force);
                dirty |= NdUiHelpers.SetTmpIfChanged(navWptBrgText, ref _lastNavBrg, _pad3[Mathf.Clamp(_data.toWptBrgDeg, 0, 359)], force);
                dirty |= NdUiHelpers.SetTmpIfChanged(navWptEtaText, ref _lastNavEta, _data.toWptEta, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(vorGroupGo, ref _lastVorActive, isVor, force);
            if (isVor)
            {
                dirty |= NdUiHelpers.SetTmpIfChanged(vorLabelText, ref _lastVorLabel, _data.vorSide == 2 ? "VOR2" : "VOR1", force);
                string freqStr = FormatFreqKhz(_data.vorFreqKhz, ref _cachedVorFreqKhz, ref _cachedVorFreqStr);
                dirty |= NdUiHelpers.SetTmpIfChanged(vorFreqText, ref _lastVorFreq, freqStr, force);
                string crsStr = _data.vorCrsValid ? _pad3[Mathf.Clamp(_data.vorCrsDeg, 0, 359)] : "---";
                dirty |= NdUiHelpers.SetTmpIfChanged(vorCrsValText, ref _lastVorCrs, crsStr, force);
                dirty |= NdUiHelpers.SetTmpIfChanged(vorIdentText, ref _lastVorIdent, _data.vorIdent, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(lsGroupGo, ref _lastLsActive, isLs, force);
            if (isLs)
            {
                dirty |= NdUiHelpers.SetTmpIfChanged(lsLabelText, ref _lastLsLabel, _data.ilsSide == 1 ? "ILS1" : "ILS2", force);
                string freqStr = FormatFreqKhz(_data.ilsFreqKhz, ref _cachedLsFreqKhz, ref _cachedLsFreqStr);
                dirty |= NdUiHelpers.SetTmpIfChanged(lsFreqText, ref _lastLsFreq, freqStr, force);

                string crsStr = _data.ilsCrsValid ? _pad3[Mathf.Clamp(_data.ilsCrsDeg, 0, 359)] : "---";
                dirty |= NdUiHelpers.SetTmpIfChanged(lsCrsValText, ref _lastLsCrs, crsStr, force);
                Color crsCol = _data.ilsCrsFail ? Color.red : _colMagenta;
                dirty |= NdUiHelpers.SetTmpColorIfChanged(lsCrsValText, ref _lastLsCrsCol, crsCol, force);
                dirty |= NdUiHelpers.SetTmpIfChanged(lsIdentText, ref _lastLsIdent, _data.ilsIdent, force);
            }

            return dirty;
        }

        private string FormatFreqKhz(int khz, ref int cachedKhz, ref string cachedStr)
        {
            if (khz <= 0) return "---.--";
            if (khz != cachedKhz)
            {
                cachedKhz = khz;
                int mhz = khz / 1000;
                int frac2 = (khz % 1000) / 10;
                string fStr = frac2 < 10 ? "0" + frac2.ToString() : frac2.ToString();
                cachedStr = mhz.ToString() + "<size=81%>." + fStr + "</size>";
            }
            return cachedStr;
        }
    }
}
