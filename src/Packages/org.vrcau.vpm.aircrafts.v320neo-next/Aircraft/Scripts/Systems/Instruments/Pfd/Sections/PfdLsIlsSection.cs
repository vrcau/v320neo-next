using TMPro;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdLsIlsSection : UdonSharpBehaviour
    {
        private const float LS_PX_PER_DOT = 48.5f;
        private const float LS_HALF_THRESHOLD_DOTS = 2.0f;
        private const float LS_PEG_DOTS = 2.05f;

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

        private PfdDataAdapter _dataAdapter;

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

        public void _Initialize(PfdDataAdapter adapter)
        {
            _dataAdapter = adapter;
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastLsLocX = PfdUiHelpers.InvalidFloat;
            _lastLsGsY = PfdUiHelpers.InvalidFloat;
            _lastIlsIdent = null;
            _lastIlsFreq = null;
            _lastIlsDme = null;
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool lsOn = active && _dataAdapter.lsActive;
            bool locValid = lsOn && _dataAdapter.locValid;
            bool gsValid = lsOn && _dataAdapter.gsValid;
            bool dirty = false;

            if (PfdUiHelpers.SetActiveIfChanged(lsLocGroup, ref _lastLsLocGrp, lsOn, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(lsGsGroup, ref _lastLsGsGrp, lsOn, force)) dirty = true;

            if (lsLocDiamond != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(lsLocDiamond.gameObject, ref _lastLsLocDiam, locValid, force)) dirty = true;
                if (locValid)
                {
                    float raw = _dataAdapter.locDevDots;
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
                    if (force || Mathf.Abs(x - _lastLsLocX) > PfdUiHelpers.DirtyEps) { _lastLsLocX = x; PfdUiHelpers.SetLocalX(lsLocDiamond, x); dirty = true; }
                }
            }

            if (lsGsDiamond != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(lsGsDiamond.gameObject, ref _lastLsGsDiam, gsValid, force)) dirty = true;
                if (gsValid)
                {
                    float raw = _dataAdapter.gsDevDots;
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
                    if (force || Mathf.Abs(y - _lastLsGsY) > PfdUiHelpers.DirtyEps) { _lastLsGsY = y; PfdUiHelpers.SetLocalY(lsGsDiamond, y); dirty = true; }
                }
            }

            bool showIls = lsOn && (_dataAdapter.ilsIdent.Length > 0 || _dataAdapter.ilsFreq.Length > 0 || _dataAdapter.ilsDme.Length > 0);
            if (PfdUiHelpers.SetActiveIfChanged(ilsBlockGroup, ref _lastIlsGrp, showIls, force)) dirty = true;
            if (showIls)
            {
                dirty |= PfdUiHelpers.SetTmpIfChanged(ilsIdentText, ref _lastIlsIdent, _dataAdapter.ilsIdent, force);
                dirty |= PfdUiHelpers.SetTmpIfChanged(ilsFreqText, ref _lastIlsFreq, _dataAdapter.ilsFreq, force);
                dirty |= PfdUiHelpers.SetTmpIfChanged(ilsDmeText, ref _lastIlsDme, _dataAdapter.ilsDme, force);
            }

            return dirty;
        }
    }
}
