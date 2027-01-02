using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdOverlaySection : UdonSharpBehaviour
    {
        public GameObject coldDarkOverlayGo;
        public GameObject selfTestGroupGo;
        public GameObject mainContentGo;

        public GameObject hdgRedFlagGo;
        public GameObject vorRedFlagGo;
        public GameObject locRedFlagGo;
        public GameObject gsRedFlagGo;
        public GameObject modeChangeMsgGo;
        public GameObject rangeChangeMsgGo;
        public GameObject mapNotAvailMsgGo;

        private NdDataAdapter _data;
        private bool _initialized;

        private bool _lastColdDark;
        private bool _lastSelfTest;
        private bool _lastMain;
        private bool _lastHdgFlag;
        private bool _lastVorFlag;
        private bool _lastLocFlag;
        private bool _lastGsFlag;
        private bool _lastModeChange;
        private bool _lastRangeChange;
        private bool _lastMapNotAvail;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            _initialized = true;
            _ResetCache();
        }

        public void _ResetCache()
        {
        }

        public bool _Tick(bool powered, bool selfTest, bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            dirty |= NdUiHelpers.SetActiveIfChanged(coldDarkOverlayGo, ref _lastColdDark, !powered, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(selfTestGroupGo, ref _lastSelfTest, selfTest, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(mainContentGo, ref _lastMain, active, force);

            dirty |= NdUiHelpers.SetActiveIfChanged(hdgRedFlagGo, ref _lastHdgFlag, active && _data.hdgFlagVisible, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(vorRedFlagGo, ref _lastVorFlag, active && _data.vorFlagVisible, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(locRedFlagGo, ref _lastLocFlag, active && _data.locFlagVisible, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(gsRedFlagGo, ref _lastGsFlag, active && _data.gsFlagVisible, force);

            int msg = active ? _data.centerMsgState : 0;
            dirty |= NdUiHelpers.SetActiveIfChanged(modeChangeMsgGo, ref _lastModeChange, msg == 1, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(rangeChangeMsgGo, ref _lastRangeChange, msg == 2, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(mapNotAvailMsgGo, ref _lastMapNotAvail, msg == 3, force);

            return dirty;
        }
    }
}
