using System;
using UdonRadioCommunicationRedux;
using UdonSharp;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Communication.Urc;

namespace VAU.V320NeoNext.Runtime.Systems.Communication
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CommTransceiverBank : AbstractAvionicsBusClient
    {
        public VAU320LocalAircraftSettings localAircraftSettings;

        public MultiUserUrcTransmitter vhf1Transmitter;
        public MultiUserUrcTransmitter vhf2Transmitter;
        public MultiUserUrcTransmitter vhf3Transmitter;
        public MultiUserUrcTransmitter intTransmitter;
        public MultiUserUrcTransmitter paTransmitter;

        public UrcChannelReceiver vhf1Receiver;
        public UrcChannelReceiver vhf2Receiver;
        public UrcChannelReceiver vhf3Receiver;
        public UrcChannelReceiver intReceiver;
        public UrcChannelReceiver paReceiver;

        [NonSerialized] private int _vhf1ChannelKhz = VhfFrequencyTable.DefaultVhf1ActiveKhz;
        [NonSerialized] private int _vhf2ChannelKhz = VhfFrequencyTable.DefaultVhf2ActiveKhz;
        [NonSerialized] private int _vhf3ChannelKhz = VhfFrequencyTable.DefaultVhf3ActiveKhz;
        [NonSerialized] private int _intChannelId;
        [NonSerialized] private int _paChannelId;
        [NonSerialized] private bool _isInitialized;

        protected override void _OnAvionicsBusStart()
        {
            VoiceBroadcastByChannel cm = localAircraftSettings != null
                ? localAircraftSettings.RuntimeVoiceProtocolForVhf
                : null;
            int instanceId = localAircraftSettings != null
                ? localAircraftSettings.RuntimeAircraftCommInstanceId
                : 0;

            _intChannelId = CommChannelIsolation.GetInternalChannelId(instanceId, CommChannels.Int);
            _paChannelId = CommChannelIsolation.GetInternalChannelId(instanceId, CommChannels.Pa);

            int busVhf1 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz);
            int busVhf2 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz);
            int busVhf3 = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz);

            _vhf1ChannelKhz = busVhf1 > 0
                ? VhfFrequencyTable.ClampValid(busVhf1)
                : VhfFrequencyTable.DefaultVhf1ActiveKhz;
            _vhf2ChannelKhz = busVhf2 > 0
                ? VhfFrequencyTable.ClampValid(busVhf2)
                : VhfFrequencyTable.DefaultVhf2ActiveKhz;
            _vhf3ChannelKhz = busVhf3 > 0
                ? VhfFrequencyTable.ClampValid(busVhf3)
                : VhfFrequencyTable.DefaultVhf3ActiveKhz;

            InitializePair(vhf1Transmitter, vhf1Receiver, cm, _vhf1ChannelKhz);
            InitializePair(vhf2Transmitter, vhf2Receiver, cm, _vhf2ChannelKhz);
            InitializePair(vhf3Transmitter, vhf3Receiver, cm, _vhf3ChannelKhz);
            InitializePair(intTransmitter, intReceiver, cm, _intChannelId);
            InitializePair(paTransmitter, paReceiver, cm, _paChannelId);

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz, nameof(_OnVhf1FreqChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz, nameof(_OnVhf2FreqChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz, nameof(_OnVhf3FreqChanged));

            _isInitialized = true;
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _OnVhf1FreqChanged();
            _OnVhf2FreqChanged();
            _OnVhf3FreqChanged();
        }

        public void _OnVhf1FreqChanged()
        {
            if (!_isInitialized) return;
            int raw = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz);
            if (raw <= 0) return;
            _vhf1ChannelKhz = VhfFrequencyTable.ClampValid(raw);
            if (vhf1Transmitter != null) vhf1Transmitter._SetChannel(_vhf1ChannelKhz);
            if (vhf1Receiver != null) vhf1Receiver._SetChannel(_vhf1ChannelKhz);
        }

        public void _OnVhf2FreqChanged()
        {
            if (!_isInitialized) return;
            int raw = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz);
            if (raw <= 0) return;
            _vhf2ChannelKhz = VhfFrequencyTable.ClampValid(raw);
            if (vhf2Transmitter != null) vhf2Transmitter._SetChannel(_vhf2ChannelKhz);
            if (vhf2Receiver != null) vhf2Receiver._SetChannel(_vhf2ChannelKhz);
        }

        public void _OnVhf3FreqChanged()
        {
            if (!_isInitialized) return;
            int raw = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz);
            if (raw <= 0) return;
            _vhf3ChannelKhz = VhfFrequencyTable.ClampValid(raw);
            if (vhf3Transmitter != null) vhf3Transmitter._SetChannel(_vhf3ChannelKhz);
            if (vhf3Receiver != null) vhf3Receiver._SetChannel(_vhf3ChannelKhz);
        }

        public MultiUserUrcTransmitter _GetTransmitter(byte channelType)
        {
            switch (channelType)
            {
                case CommChannels.Vhf1: return vhf1Transmitter;
                case CommChannels.Vhf2: return vhf2Transmitter;
                case CommChannels.Vhf3: return vhf3Transmitter;
                case CommChannels.Int: return intTransmitter;
                case CommChannels.Pa: return paTransmitter;
                default: return null;
            }
        }

        public UrcChannelReceiver _GetReceiver(byte channelType)
        {
            switch (channelType)
            {
                case CommChannels.Vhf1: return vhf1Receiver;
                case CommChannels.Vhf2: return vhf2Receiver;
                case CommChannels.Vhf3: return vhf3Receiver;
                case CommChannels.Int: return intReceiver;
                case CommChannels.Pa: return paReceiver;
                default: return null;
            }
        }

        public int _GetChannelNumber(byte channelType)
        {
            switch (channelType)
            {
                case CommChannels.Vhf1: return _vhf1ChannelKhz;
                case CommChannels.Vhf2: return _vhf2ChannelKhz;
                case CommChannels.Vhf3: return _vhf3ChannelKhz;
                case CommChannels.Int: return _intChannelId;
                case CommChannels.Pa: return _paChannelId;
                default: return 0;
            }
        }

        public void _SetSlotTransmitting(byte channelType, int slotIndex, bool active)
        {
            MultiUserUrcTransmitter tx = _GetTransmitter(channelType);
            if (tx != null)
            {
                tx._SetSlotTransmitting(slotIndex, active);
            }
        }

        public void _ReleaseSeatFromAllTransmitters(int slotIndex)
        {
            if (vhf1Transmitter != null) vhf1Transmitter._SetSlotTransmitting(slotIndex, false);
            if (vhf2Transmitter != null) vhf2Transmitter._SetSlotTransmitting(slotIndex, false);
            if (vhf3Transmitter != null) vhf3Transmitter._SetSlotTransmitting(slotIndex, false);
            if (intTransmitter != null) intTransmitter._SetSlotTransmitting(slotIndex, false);
            if (paTransmitter != null) paTransmitter._SetSlotTransmitting(slotIndex, false);
        }

        public void _SetChannelReceiveState(byte channelType, bool active, float gain)
        {
            UrcChannelReceiver rx = _GetReceiver(channelType);
            if (rx != null)
            {
                rx._SetReceiveState(active, gain);
            }
        }

        public void _DisableAllReceivers()
        {
            if (vhf1Receiver != null) vhf1Receiver._SetReceiveState(false, 0f);
            if (vhf2Receiver != null) vhf2Receiver._SetReceiveState(false, 0f);
            if (vhf3Receiver != null) vhf3Receiver._SetReceiveState(false, 0f);
            if (intReceiver != null) intReceiver._SetReceiveState(false, 0f);
            if (paReceiver != null) paReceiver._SetReceiveState(false, 0f);
        }

        private static void InitializePair(
            MultiUserUrcTransmitter tx,
            UrcChannelReceiver rx,
            VoiceBroadcastByChannel cm,
            int channel)
        {
            if (tx != null) tx._Initialize(cm, channel);
            if (rx != null) rx._Initialize(cm, channel);
        }
    }
}
