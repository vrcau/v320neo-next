using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.PFD.NavigationDisplay.Script
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NavigationDisplay : AbstractAvionicsBusClient
    {
        private const int UPDATE_STEP_COUNT = 4;

        [Tooltip("信息显示")]
        public Text NaviInfo;

        public int updateIntervalFrames = 10;

        private int _updateIntervalOffsetFrames;
        private bool _isReady;

        protected override void _OnAvionicsBusStart()
        {
            if (NaviInfo != null)
            {
                NaviInfo.text = "---\n---<size=14>.--</size>\n-.-";
            }

            _SubscribeString(AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity, nameof(_OnMmrMetadataChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz,
                nameof(_OnMmrMetadataChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags, nameof(_OnMmrMetadataChanged));
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _isReady = true;
            UpdateText();
        }

        private void OnEnable()
        {
            _updateIntervalOffsetFrames = Random.Range(0, UPDATE_STEP_COUNT);
        }

        private void Update()
        {
            if (!_isReady) return;

            var updateCount = (Time.renderedFrameCount + _updateIntervalOffsetFrames) %
                              (UPDATE_STEP_COUNT + updateIntervalFrames);
            if (updateCount == 0) UpdateText();
        }

        public void _OnMmrMetadataChanged()
        {
            if (!_isReady) return;
            UpdateText();
        }

        private void UpdateText()
        {
            if (NaviInfo == null) return;

            var freqKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz);
            var identity = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity);
            var flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);

            var displayIdentity = string.IsNullOrEmpty(identity) ? "---" : identity;
            var hasDme = (flags & (byte)MmrStatusFlags.DmeValid) != 0;

            if (freqKhz <= 0)
            {
                NaviInfo.text = "---\n---<size=14>.--</size>\n-.-";
                return;
            }

            var freqInt = freqKhz / 1000;
            var freqFrac = (freqKhz % 1000) / 10;

            if (hasDme)
            {
                var dmeNm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm);
                NaviInfo.text = string.Format("{0}\n{1:000}<size=14>.{2:00}</size>\n{3:f1}",
                    displayIdentity,
                    freqInt,
                    freqFrac,
                    dmeNm);
            }
            else
            {
                NaviInfo.text = string.Format("{0}\n{1:000}<size=14>.{2:00}</size>\n-.-",
                    displayIdentity,
                    freqInt,
                    freqFrac);
            }
        }
    }
}
