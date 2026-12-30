using TMPro;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdFmaSection : UdonSharpBehaviour
    {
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

        private PfdDataAdapter _dataAdapter;
        private bool _initialized;

        private Color _colGreen;
        private Color _colCyan;
        private Color _colWhite;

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
        private bool _lastFmaAthrActive;

        public void _Initialize(PfdDataAdapter adapter)
        {
            _dataAdapter = adapter;
            if (!_initialized)
            {
                _initialized = true;
                _colGreen = new Color(0f, 1f, 0f, 1f);
                _colCyan = new Color(0f, 1f, 1f, 1f);
                _colWhite = Color.white;
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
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
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool dirty = false;
            string c1r1 = active ? _dataAdapter.fmaCol1Row1 : "";
            string c1r2 = active ? _dataAdapter.fmaCol1Row2 : "";
            string flxL = (active && _dataAdapter.fmaCol1FlexBox) ? _dataAdapter.fmaFlexLeft : "";
            string flxR = (active && _dataAdapter.fmaCol1FlexBox) ? _dataAdapter.fmaFlexRight : "";
            string c1r3 = active ? _dataAdapter.fmaCol1Row3 : "";
            string c2r1 = (active && !_dataAdapter.fmaCommonMode) ? _dataAdapter.fmaCol2Row1 : "";
            string c2r1Val = (active && !_dataAdapter.fmaCommonMode) ? _dataAdapter.fmaCol2Row1Val : "";
            string c2r2 = active ? _dataAdapter.fmaCol2Row2 : "";
            string c3r1 = (active && !_dataAdapter.fmaCommonMode) ? _dataAdapter.fmaCol3Row1 : "";
            string c3r2 = active ? _dataAdapter.fmaCol3Row2 : "";
            string c4r1 = active ? _dataAdapter.fmaCol4Row1 : "";
            string c4r2 = active ? _dataAdapter.fmaCol4Row2 : "";
            string c4bl = (active && _dataAdapter.fmaCol4Row3.Length > 0) ? (_dataAdapter.fmaBaroIsMin ? "BARO" : "RADIO") : "";
            string c4bv = active ? _dataAdapter.fmaCol4Row3 : "";
            string c5r1 = active ? _dataAdapter.fmaCol5Row1 : "";
            string c5r2 = active ? _dataAdapter.fmaCol5Row2 : "";
            string c5r3 = active ? _dataAdapter.fmaCol5Row3 : "";
            string common = (active && _dataAdapter.fmaCommonMode) ? _dataAdapter.fmaCommonText : "";
            string spec = active ? _dataAdapter.fmaSpecialMsg : "";
            string brk = active ? _dataAdapter.fmaBrkText : "";

            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol1Row1, ref _lastFmaC1R1, c1r1, force);
            bool c1White = active && _dataAdapter.fmaCol1FlexBox;
            if (fmaCol1Row1 != null && (force || c1White != _lastFmaC1R1White))
            {
                _lastFmaC1R1White = c1White;
                fmaCol1Row1.color = c1White ? _colWhite : _colGreen;
                dirty = true;
            }
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol1Row2, ref _lastFmaC1R2, flxL.Length > 0 ? "" : c1r2, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol1FlexLeft, ref _lastFmaFlexL, flxL, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol1FlexRight, ref _lastFmaFlexR, flxR, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol1Row3, ref _lastFmaC1R3, c1r3, force);
            bool isSrs = active && c2r1 == "SRS";
            bool isC2Left = active && (c2r1 == "ALT CRZ" || c2r1Val.Length > 0 || c2r1.StartsWith("V/S ") || c2r1.StartsWith("FPA ") || c2r1.StartsWith("<size=83%>"));
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol2Row1, ref _lastFmaC2R1, (isSrs || isC2Left) ? "" : c2r1, force);
            if (fmaCol2Row1Srs != null && (force || isSrs != _lastFmaC2R1Srs))
            {
                _lastFmaC2R1Srs = isSrs;
                fmaCol2Row1Srs.gameObject.SetActive(isSrs);
                dirty = true;
            }
            if (fmaCol2Row1Left != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(fmaCol2Row1Left.gameObject, ref _lastFmaC2R1Left, isC2Left, force)) dirty = true;
                if (isC2Left) dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol2Row1Left, ref _lastFmaC2R1LeftText, c2r1, force);
            }
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol2Row1Val, ref _lastFmaC2R1Val, c2r1Val, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol2Row2, ref _lastFmaC2R2, c2r2, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol3Row1, ref _lastFmaC3R1, c3r1, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol3Row2, ref _lastFmaC3R2, c3r2, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol4Row1, ref _lastFmaC4R1, c4r1, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol4Row2, ref _lastFmaC4R2, c4r2, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol4BaroLabel, ref _lastFmaC4BL, c4bl, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol4BaroVal, ref _lastFmaC4BV, c4bv, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol5Row1, ref _lastFmaC5R1, c5r1, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol5Row2, ref _lastFmaC5R2, c5r2, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCol5Row3, ref _lastFmaC5R3, c5r3, force);
            if (fmaCol5Row3 != null && (force || _dataAdapter.fmaAthrActive != _lastFmaAthrActive))
            {
                _lastFmaAthrActive = _dataAdapter.fmaAthrActive;
                fmaCol5Row3.color = _lastFmaAthrActive ? _colWhite : _colCyan;
                dirty = true;
            }
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaCommonText, ref _lastFmaCommon, common, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaSpecialMsg, ref _lastFmaSpecial, spec, force);
            dirty |= PfdUiHelpers.SetTmpIfChanged(fmaBrkText, ref _lastFmaBrk, brk, force);
            int brkRow = _dataAdapter.fmaBrkRow == 2 ? 2 : 3;
            if (fmaBrkText != null && (force || brkRow != _lastFmaBrkRow))
            {
                _lastFmaBrkRow = brkRow;
                float by = brkRow == 2 ? 217.3f : 194.5f;
                PfdUiHelpers.SetLocalY(fmaBrkText.transform, by);
                if (fmaBrkBox != null) PfdUiHelpers.SetLocalY(fmaBrkBox.transform, by);
                dirty = true;
            }

            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol1Row1Box, ref _lastFmaC1Box, active && _dataAdapter.fmaCol1Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol1FlexBox, ref _lastFmaFlexBox, active && _dataAdapter.fmaCol1FlexBox && flxL.Length > 0, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol1TogaBox, ref _lastFmaTogaBox, active && _dataAdapter.fmaCol1FlexBox && flxL.Length == 0, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol2Row1Box, ref _lastFmaC2Box, active && _dataAdapter.fmaCol2Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol3Row1Box, ref _lastFmaC3Box, active && _dataAdapter.fmaCol3Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol4BaroBox, ref _lastFmaC4Box, active && _dataAdapter.fmaCol4BaroBox, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol5Row1Box, ref _lastFmaC5R1Box, active && _dataAdapter.fmaCol5Row1Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol5Row2Box, ref _lastFmaC5R2Box, active && _dataAdapter.fmaCol5Row2Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCol5Row3Box, ref _lastFmaC5R3Box, active && _dataAdapter.fmaCol5Row3Box, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaCommonBox, ref _lastFmaCommonBox, active && _dataAdapter.fmaCommonBox, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaDiv1, ref _lastFmaDiv1, active && !_dataAdapter.fmaCommonMode, force);
            dirty |= PfdUiHelpers.SetActiveIfChanged(fmaBrkBox, ref _lastFmaBrkBox, active && _dataAdapter.fmaBrkBox, force);
            return dirty;
        }
    }
}
