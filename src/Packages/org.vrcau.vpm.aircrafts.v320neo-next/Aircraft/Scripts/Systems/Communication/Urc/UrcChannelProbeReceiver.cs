using UdonRadioCommunicationRedux;
using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Urc
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class UrcChannelProbeReceiver : UdonSharpBehaviour
    {
        public void _PulseChannel(VoiceBroadcastByChannel channelManager, int channel)
        {
            if (channelManager == null) return;
            channelManager.Subscribe(this, channel, 0.0001f);
            channelManager.UnSubscribe(this, channel);
        }

        public void ChannelTransmitting() { }

        public void ChannelNotTransmitting() { }
    }
}
