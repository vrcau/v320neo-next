using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdOverlaySection : UdonSharpBehaviour
    {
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

        private PfdDataAdapter _dataAdapter;

        private bool _lastColdDark;
        private bool _lastSelfTest;
        private bool _lastFlagAtt;
        private bool _lastFlagAttReset;
        private bool _lastFlagSpd;
        private bool _lastFlagAlt;
        private bool _lastFlagHdg;
        private bool _lastFlagVs;
        private bool _lastFlagLoc;
        private bool _lastFlagGs;

        public void _Initialize(PfdDataAdapter adapter)
        {
            _dataAdapter = adapter;
            _ResetCache();
        }

        public void _ResetCache()
        {
        }

        public bool _Tick(bool powered, bool selfTest, bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool lsOn = active && _dataAdapter.lsActive;
            bool dirty = false;

            if (PfdUiHelpers.SetActiveIfChanged(coldDarkOverlay, ref _lastColdDark, !powered, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(selfTestOverlay, ref _lastSelfTest, selfTest, force)) dirty = true;

            if (PfdUiHelpers.SetActiveIfChanged(flagAtt, ref _lastFlagAtt, active && !_dataAdapter.attValid && !_dataAdapter.attReset10s, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagAttReset, ref _lastFlagAttReset, active && _dataAdapter.attReset10s, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagSpd, ref _lastFlagSpd, active && !_dataAdapter.spdValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagAlt, ref _lastFlagAlt, active && !_dataAdapter.altValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagHdg, ref _lastFlagHdg, active && !_dataAdapter.hdgValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagVs, ref _lastFlagVs, active && !_dataAdapter.vsValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagLoc, ref _lastFlagLoc, lsOn && _dataAdapter.locReceiverFail, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(flagGs, ref _lastFlagGs, lsOn && _dataAdapter.gsReceiverFail, force)) dirty = true;

            return dirty;
        }
    }
}
