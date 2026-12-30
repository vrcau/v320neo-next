using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.Utils;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.Clock {
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class Clock : UdonSharpBehaviour {
        private readonly float UPDATE_INTERVAL = UpdateIntervalUtil.GetUpdateIntervalFromSeconds(1);

        [Header("Clock")]
        public Text hhmmText;

        public Text ssText;
        public DisplayRenderScheduler displayScheduler;
        private float _lastUpdate;

        private void Update() {
            if (!UpdateIntervalUtil.CanUpdate(ref _lastUpdate, UPDATE_INTERVAL)) return;

            DateTime utc = DateTime.UtcNow;
            hhmmText.text = utc.Hour.ToString("D2") + ":" + utc.Minute.ToString("D2");
            ssText.text = utc.Second.ToString("D2");
            if (displayScheduler != null) {
                displayScheduler._MarkDirty();
            }
        }
    }
}