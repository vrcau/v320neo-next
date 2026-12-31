using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Audio
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class AcpStateBusSync : AbstractAvionicsBusClient
    {
        public float serializationThrottleSeconds = 0.08f;

        [NonSerialized] [UdonSynced] private byte _acp1Tx;
        [NonSerialized] [UdonSynced] private byte _acp2Tx;
        [NonSerialized] [UdonSynced] private byte _acp3Tx;
        [NonSerialized] [UdonSynced] private byte _acp1IntRad;
        [NonSerialized] [UdonSynced] private byte _acp2IntRad;
        [NonSerialized] [UdonSynced] private byte _acp3IntRad;
        [NonSerialized] [UdonSynced] private int _acp1RxMask;
        [NonSerialized] [UdonSynced] private int _acp2RxMask;
        [NonSerialized] [UdonSynced] private int _acp3RxMask;
        [NonSerialized] [UdonSynced] private int _acp1RxVol;
        [NonSerialized] [UdonSynced] private int _acp2RxVol;
        [NonSerialized] [UdonSynced] private int _acp3RxVol;
        [NonSerialized] [UdonSynced] private byte _audioSwitchingMode;
        [NonSerialized] [UdonSynced] private byte _captLoudspeakerVol;
        [NonSerialized] [UdonSynced] private byte _foLoudspeakerVol;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;
        private bool _isApplyingSyncedData;
        private bool _pendingSerialization;
        private float _lastSerializeTime = -999f;

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;

            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked, nameof(_OnAcpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol, nameof(_OnAcpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol, nameof(_OnAcpBusChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                ApplySyncedDataToBus();
            }
            else
            {
                SnapshotFromBus();
            }
        }

        public void _OnAcpBusChanged()
        {
            if (_isApplyingSyncedData) return;

            byte acp1Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel);
            byte acp2Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel);
            byte acp3Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel);
            byte acp1IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch);
            byte acp2IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch);
            byte acp3IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch);
            int acp1RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask);
            int acp2RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask);
            int acp3RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask);
            int acp1RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked);
            int acp2RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked);
            int acp3RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked);
            byte audioSwitch = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode);
            byte captSpkr = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol);
            byte foSpkr = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol);

            if (acp1Tx == _acp1Tx &&
                acp2Tx == _acp2Tx &&
                acp3Tx == _acp3Tx &&
                acp1IntRad == _acp1IntRad &&
                acp2IntRad == _acp2IntRad &&
                acp3IntRad == _acp3IntRad &&
                acp1RxMask == _acp1RxMask &&
                acp2RxMask == _acp2RxMask &&
                acp3RxMask == _acp3RxMask &&
                acp1RxVol == _acp1RxVol &&
                acp2RxVol == _acp2RxVol &&
                acp3RxVol == _acp3RxVol &&
                audioSwitch == _audioSwitchingMode &&
                captSpkr == _captLoudspeakerVol &&
                foSpkr == _foLoudspeakerVol)
            {
                return;
            }

            if (!Networking.IsOwner(gameObject))
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }

            _acp1Tx = acp1Tx;
            _acp2Tx = acp2Tx;
            _acp3Tx = acp3Tx;
            _acp1IntRad = acp1IntRad;
            _acp2IntRad = acp2IntRad;
            _acp3IntRad = acp3IntRad;
            _acp1RxMask = acp1RxMask;
            _acp2RxMask = acp2RxMask;
            _acp3RxMask = acp3RxMask;
            _acp1RxVol = acp1RxVol;
            _acp2RxVol = acp2RxVol;
            _acp3RxVol = acp3RxVol;
            _audioSwitchingMode = audioSwitch;
            _captLoudspeakerVol = captSpkr;
            _foLoudspeakerVol = foSpkr;

            if (serializationThrottleSeconds <= 0f || Time.time - _lastSerializeTime >= serializationThrottleSeconds)
            {
                _pendingSerialization = false;
                _lastSerializeTime = Time.time;
                RequestSerialization();
            }
            else if (!_pendingSerialization)
            {
                _pendingSerialization = true;
                SendCustomEventDelayedSeconds(nameof(_FlushPendingSerialization), serializationThrottleSeconds);
            }
        }

        public void _FlushPendingSerialization()
        {
            if (!_pendingSerialization) return;
            _pendingSerialization = false;

            if (Networking.IsOwner(gameObject))
            {
                _lastSerializeTime = Time.time;
                RequestSerialization();
            }
        }

        public override void OnDeserialization()
        {
            _pendingSerialization = false;

            if (!_isBusReady)
            {
                _hasPendingDeserialization = true;
                return;
            }

            ApplySyncedDataToBus();
        }

        private void SnapshotFromBus()
        {
            _acp1Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel);
            _acp2Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel);
            _acp3Tx = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel);
            _acp1IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch);
            _acp2IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch);
            _acp3IntRad = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch);
            _acp1RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask);
            _acp2RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask);
            _acp3RxMask = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask);
            _acp1RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked);
            _acp2RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked);
            _acp3RxVol = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked);
            _audioSwitchingMode = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode);
            _captLoudspeakerVol = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol);
            _foLoudspeakerVol = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol);
        }

        private void ApplySyncedDataToBus()
        {
            _isApplyingSyncedData = true;

            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel, _acp1Tx);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel, _acp2Tx);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel, _acp3Tx);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_1_Sync_IntRadSwitch, _acp1IntRad);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_2_Sync_IntRadSwitch, _acp2IntRad);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_ACP_3_Sync_IntRadSwitch, _acp3IntRad);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxEnabledMask, _acp1RxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxEnabledMask, _acp2RxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxEnabledMask, _acp3RxMask);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_1_Sync_RxVolumePacked, _acp1RxVol);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_2_Sync_RxVolumePacked, _acp2RxVol);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_ACP_3_Sync_RxVolumePacked, _acp3RxVol);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_AudioSwitchingMode, _audioSwitchingMode);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol, _captLoudspeakerVol);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol, _foLoudspeakerVol);

            _isApplyingSyncedData = false;
        }
    }
}
