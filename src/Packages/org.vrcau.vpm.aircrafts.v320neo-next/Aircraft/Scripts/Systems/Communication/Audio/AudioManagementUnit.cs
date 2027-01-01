using System;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Audio
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AudioManagementUnit : AbstractAvionicsBusClient
    {
        public CommTransceiverBank transceiverBank;
        public CockpitMotionController cockpitMotionController;
        public float maxHeadsetUrcGain = 20f;
        public float cabinPaUrcGain = 15f;

        [NonSerialized] private bool _isBusReady;
        [NonSerialized] private int _localSeat = CommSeats.None;
        [NonSerialized] private bool _isInCabinZone;
        [NonSerialized] private bool _sidestickPttPressed;
        [NonSerialized] private int _lastPublishedSeat = CommSeats.None;
        [NonSerialized] private byte _lastPublishedTxChannel = CommChannels.None;
        [NonSerialized] private int _activeAcpIndex = AcpIndices.None;
        [NonSerialized] private int[] _rxPushMotionSlots;
        [NonSerialized] private int[] _rxKnobMotionSlots;
        [NonSerialized] private bool _rxMotionsInitialized;

        public int LocalSeat => _localSeat;
        public int ActiveAcpIndex => _activeAcpIndex;
        public byte ActiveTxChannel => _lastPublishedTxChannel;
        public bool IsInCabinZone => _isInCabinZone;
        public bool IsSidestickPttPressed => _sidestickPttPressed;

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked, nameof(_OnAudioBusStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked, nameof(_OnAudioBusStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode, nameof(_OnAudioBusStateChanged));

            _isBusReady = true;
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _RecomputeLocalRouting();
            UpdateAcpMotionTargets(true);
        }

        private void OnDisable()
        {
            ReleaseLocalState();
        }

        private void OnDestroy()
        {
            ReleaseLocalState();
        }

        private void ReleaseLocalState()
        {
            if (transceiverBank != null)
            {
                if (_lastPublishedSeat != CommSeats.None && _lastPublishedTxChannel != CommChannels.None)
                {
                    transceiverBank._SetSlotTransmitting(_lastPublishedTxChannel, _lastPublishedSeat, false);
                }
                transceiverBank._DisableAllReceivers();
            }

            _lastPublishedSeat = CommSeats.None;
            _lastPublishedTxChannel = CommChannels.None;
        }

        public void _OnLocalSeatEntered(int seatIndex)
        {
            if (_localSeat == seatIndex) return;
            _localSeat = seatIndex;
            _RecomputeLocalRouting();
        }

        public void _OnLocalSeatExited(int seatIndex)
        {
            if (_localSeat != seatIndex) return;
            _localSeat = CommSeats.None;
            _sidestickPttPressed = false;
            _RecomputeLocalRouting();
        }

        public void _SetLocalInCabin(bool inCabin)
        {
            if (_isInCabinZone == inCabin) return;
            _isInCabinZone = inCabin;
            _RecomputeLocalRouting();
        }

        public void _SetSidestickPtt(bool pressed)
        {
            if (_sidestickPttPressed == pressed) return;
            _sidestickPttPressed = pressed;
            _RecomputeLocalRouting();
        }

        public void _OnAudioBusStateChanged()
        {
            _RecomputeLocalRouting();
            UpdateAcpMotionTargets(false);
        }

        private void EnsureMotionSlots()
        {
            if (_rxMotionsInitialized || cockpitMotionController == null) return;
            _rxMotionsInitialized = true;

            string[] pushIds = new string[]
            {
                "PUSH_AUDIOL_VHF1", "PUSH_AUDIOL_VHF2", "PUSH_AUDIOL_VHF3", "PUSH_AUDIOL_INT", "PUSH_AUDIOL_PA1",
                "PUSH_AUDIOR_VHF1", "PUSH_AUDIOR_VHF2", "PUSH_AUDIOR_VHF3", "PUSH_AUDIOR_INT", "PUSH_AUDIOR_PA1",
                "PUSH_OVHD_RADIO_VHF1", "PUSH_OVHD_RADIO_VHF2", "PUSH_OVHD_RADIO_VHF3", "PUSH_OVHD_RADIO_INT", "PUSH_OVHD_RADIO_PA1"
            };
            string[] knobIds = new string[]
            {
                "KNOB_AUDIOL_VHF1", "KNOB_AUDIOL_VHF2", "KNOB_AUDIOL_VHF3", "KNOB_AUDIOL_INT", "KNOB_AUDIOL_PA",
                "KNOB_AUDIOR_VHF1", "KNOB_AUDIOR_VHF2", "KNOB_AUDIOR_VHF3", "KNOB_AUDIOR_INT", "KNOB_AUDIOR_PA",
                "KNOB_OVHD_RADIO_VHF1", "KNOB_OVHD_RADIO_VHF2", "KNOB_OVHD_RADIO_VHF3", "KNOB_OVHD_RADIO_INT", "KNOB_OVHD_RADIO_PA"
            };

            _rxPushMotionSlots = new int[15];
            _rxKnobMotionSlots = new int[15];
            for (int i = 0; i < 15; i++)
            {
                _rxPushMotionSlots[i] = cockpitMotionController._FindMotionSlot(pushIds[i]);
                _rxKnobMotionSlots[i] = cockpitMotionController._FindMotionSlot(knobIds[i]);
            }
        }

        private void UpdateAcpMotionTargets(bool immediate)
        {
            if (!_isBusReady || cockpitMotionController == null) return;
            EnsureMotionSlots();
            if (_rxPushMotionSlots == null || _rxKnobMotionSlots == null) return;

            for (int acp = AcpIndices.Acp1; acp <= AcpIndices.Acp3; acp++)
            {
                int rxMask = _ReadInt(GetRxMaskId(acp));
                int rxVolPacked = _ReadInt(GetRxVolumeId(acp));
                int baseIdx = acp * 5;

                for (int chIdx = 0; chIdx < 5; chIdx++)
                {
                    int idx = baseIdx + chIdx;
                    float popVal = (rxMask & (1 << chIdx)) != 0 ? 1f : 0f;
                    float rotVal = AcpVolumePack.GetVolumeStep(rxVolPacked, chIdx) / (float)AcpVolumePack.MaxStep;

                    int pushSlot = _rxPushMotionSlots[idx];
                    if (pushSlot >= 0)
                    {
                        if (immediate) cockpitMotionController._SetManualImmediate(pushSlot, popVal);
                        else cockpitMotionController._SetManualTarget(pushSlot, popVal);
                    }

                    int knobSlot = _rxKnobMotionSlots[idx];
                    if (knobSlot >= 0)
                    {
                        if (immediate) cockpitMotionController._SetManualImmediate(knobSlot, rotVal);
                        else cockpitMotionController._SetManualTarget(knobSlot, rotVal);
                    }
                }
            }
        }

        public void _RecomputeLocalRouting()
        {
            if (!_isBusReady || transceiverBank == null) return;

            byte audioSwitch = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode);
            _activeAcpIndex = AcpIndices.ResolveAcpForSeat(_localSeat, audioSwitch);

            byte targetTx = CommChannels.None;
            if (_localSeat != CommSeats.None && _activeAcpIndex != AcpIndices.None)
            {
                byte txSelected = _GetAcpTxChannel(_activeAcpIndex);
                byte intRad = _GetAcpIntRadSwitch(_activeAcpIndex);

                if (_sidestickPttPressed)
                {
                    targetTx = CommChannels.IsActiveTransceiverChannel(txSelected)
                        ? txSelected
                        : CommChannels.None;
                }
                else if (intRad == AcpIntRadPositions.Int)
                {
                    targetTx = CommChannels.Int;
                }
            }

            int desiredSeat = targetTx != CommChannels.None ? _localSeat : CommSeats.None;
            if (_lastPublishedSeat != desiredSeat || _lastPublishedTxChannel != targetTx)
            {
                if (_lastPublishedSeat != CommSeats.None && _lastPublishedTxChannel != CommChannels.None)
                {
                    transceiverBank._SetSlotTransmitting(_lastPublishedTxChannel, _lastPublishedSeat, false);
                }

                if (desiredSeat != CommSeats.None && targetTx != CommChannels.None)
                {
                    transceiverBank._SetSlotTransmitting(targetTx, desiredSeat, true);
                }

                _lastPublishedSeat = desiredSeat;
                _lastPublishedTxChannel = targetTx;
            }

            if (_localSeat != CommSeats.None && _activeAcpIndex != AcpIndices.None)
            {
                int rxMask = _ReadInt(GetRxMaskId(_activeAcpIndex));
                int rxVolPacked = _ReadInt(GetRxVolumeId(_activeAcpIndex));

                for (byte ch = CommChannels.Vhf1; ch <= CommChannels.Pa; ch++)
                {
                    int slotIdx = CommChannels.ToActiveSlotIndex(ch);
                    bool enabled = (rxMask & (1 << slotIdx)) != 0;
                    int step = AcpVolumePack.GetVolumeStep(rxVolPacked, slotIdx);
                    float gain = enabled ? AcpVolumePack.StepToUrcGain(step, maxHeadsetUrcGain) : 0f;
                    transceiverBank._SetChannelReceiveState(ch, enabled && gain > 0f, gain);
                }
            }
            else if (_isInCabinZone)
            {
                transceiverBank._SetChannelReceiveState(CommChannels.Vhf1, false, 0f);
                transceiverBank._SetChannelReceiveState(CommChannels.Vhf2, false, 0f);
                transceiverBank._SetChannelReceiveState(CommChannels.Vhf3, false, 0f);
                transceiverBank._SetChannelReceiveState(CommChannels.Int, false, 0f);
                transceiverBank._SetChannelReceiveState(CommChannels.Pa, cabinPaUrcGain > 0f, cabinPaUrcGain);
            }
            else
            {
                transceiverBank._DisableAllReceivers();
            }
        }

        public byte _GetAcpTxChannel(int acpIndex)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return CommChannels.None;
            return _ReadByte(GetTxId(acpIndex));
        }

        public byte _GetAcpIntRadSwitch(int acpIndex)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return AcpIntRadPositions.Off;
            return _ReadByte(GetIntRadId(acpIndex));
        }

        public bool _IsAcpRxEnabled(int acpIndex, byte channel)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return false;
            int slotIdx = CommChannels.ToActiveSlotIndex(channel);
            if (slotIdx < 0) return false;
            return (_ReadInt(GetRxMaskId(acpIndex)) & (1 << slotIdx)) != 0;
        }

        public int _GetAcpRxVolumeStep(int acpIndex, byte channel)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return 0;
            int slotIdx = CommChannels.ToActiveSlotIndex(channel);
            if (slotIdx < 0) return 0;
            return AcpVolumePack.GetVolumeStep(_ReadInt(GetRxVolumeId(acpIndex)), slotIdx);
        }

        public byte _GetAudioSwitchingMode()
        {
            if (!_isBusReady) return AudioSwitchingModes.Norm;
            return _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode);
        }

        public void _ToggleAcpTxChannel(int acpIndex, byte channel)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return;
            if (!CommChannels.IsActiveTransceiverChannel(channel)) return;

            AvionicsBusByteDataIds txId = GetTxId(acpIndex);
            AvionicsBusIntDataIds rxMaskId = GetRxMaskId(acpIndex);
            byte current = _ReadByte(txId);
            byte next = current == channel ? CommChannels.None : channel;

            _WriteAndNotifyByte(txId, next);

            if (next == channel)
            {
                int slotIdx = CommChannels.ToActiveSlotIndex(channel);
                int mask = _ReadInt(rxMaskId);
                int nextMask = mask | (1 << slotIdx);
                if (nextMask != mask)
                {
                    _WriteAndNotifyInt(rxMaskId, nextMask);
                }
            }
        }

        public void _ToggleAcpRxChannel(int acpIndex, byte channel)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return;
            int slotIdx = CommChannels.ToActiveSlotIndex(channel);
            if (slotIdx < 0) return;

            AvionicsBusIntDataIds rxMaskId = GetRxMaskId(acpIndex);
            int mask = _ReadInt(rxMaskId);
            _WriteAndNotifyInt(rxMaskId, mask ^ (1 << slotIdx));
        }

        public void _StepAcpRxVolume(int acpIndex, byte channel, int delta)
        {
            if (!_isBusReady || delta == 0 || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return;
            int slotIdx = CommChannels.ToActiveSlotIndex(channel);
            if (slotIdx < 0) return;

            AvionicsBusIntDataIds rxVolId = GetRxVolumeId(acpIndex);
            int packed = _ReadInt(rxVolId);
            int current = AcpVolumePack.GetVolumeStep(packed, slotIdx);
            int nextPacked = AcpVolumePack.SetVolumeStep(packed, slotIdx, current + delta);
            if (nextPacked != packed)
            {
                _WriteAndNotifyInt(rxVolId, nextPacked);
            }
        }

        public void _SetAcpIntRadSwitch(int acpIndex, byte position)
        {
            if (!_isBusReady || acpIndex < AcpIndices.Acp1 || acpIndex > AcpIndices.Acp3) return;
            if (position != AcpIntRadPositions.Int && position != AcpIntRadPositions.Off) return;

            AvionicsBusByteDataIds intRadId = GetIntRadId(acpIndex);
            if (_ReadByte(intRadId) != position)
            {
                _WriteAndNotifyByte(intRadId, position);
            }
        }

        public void _SetAudioSwitchingMode(byte mode)
        {
            if (!_isBusReady || mode > AudioSwitchingModes.Fo3) return;
            if (_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode) != mode)
            {
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode, mode);
            }
        }

        private static AvionicsBusByteDataIds GetTxId(int acpIndex)
        {
            switch (acpIndex)
            {
                case AcpIndices.Acp1: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel;
                case AcpIndices.Acp2: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel;
                default: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel;
            }
        }

        private static AvionicsBusByteDataIds GetIntRadId(int acpIndex)
        {
            switch (acpIndex)
            {
                case AcpIndices.Acp1: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch;
                case AcpIndices.Acp2: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch;
                default: return AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch;
            }
        }

        private static AvionicsBusIntDataIds GetRxMaskId(int acpIndex)
        {
            switch (acpIndex)
            {
                case AcpIndices.Acp1: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask;
                case AcpIndices.Acp2: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask;
                default: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask;
            }
        }

        private static AvionicsBusIntDataIds GetRxVolumeId(int acpIndex)
        {
            switch (acpIndex)
            {
                case AcpIndices.Acp1: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked;
                case AcpIndices.Acp2: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked;
                default: return AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked;
            }
        }
    }
}
