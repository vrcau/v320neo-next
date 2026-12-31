using System;
using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Rmp
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class RmpStateBusSync : AbstractAvionicsBusClient
    {
        [NonSerialized] [UdonSynced] private int _vhf1ActiveKhz;
        [NonSerialized] [UdonSynced] private int _vhf1StandbyKhz;
        [NonSerialized] [UdonSynced] private int _vhf2ActiveKhz;
        [NonSerialized] [UdonSynced] private int _vhf2StandbyKhz;
        [NonSerialized] [UdonSynced] private int _vhf3ActiveKhz;
        [NonSerialized] [UdonSynced] private int _vhf3StandbyKhz;
        [NonSerialized] [UdonSynced] private byte _rmp1SelectedRadio;
        [NonSerialized] [UdonSynced] private byte _rmp2SelectedRadio;
        [NonSerialized] [UdonSynced] private bool _rmp1PowerOn;
        [NonSerialized] [UdonSynced] private bool _rmp2PowerOn;

        private bool _isBusReady;
        private bool _hasPendingDeserialization;
        private bool _isApplyingSyncedData;

        protected override void _OnAvionicsBusPostStart()
        {
            _isBusReady = true;

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz, nameof(_OnRmpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz, nameof(_OnRmpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz, nameof(_OnRmpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz, nameof(_OnRmpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz, nameof(_OnRmpBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz, nameof(_OnRmpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio, nameof(_OnRmpBusChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio, nameof(_OnRmpBusChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn, nameof(_OnRmpBusChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn, nameof(_OnRmpBusChanged));

            if (_hasPendingDeserialization)
            {
                _hasPendingDeserialization = false;
                ApplySyncedDataToBus();
            }
            else
            {
                SnapshotFromBus();
                UpdateSelIndicator(_rmp1PowerOn, _rmp1SelectedRadio, _rmp2PowerOn, _rmp2SelectedRadio);
            }
        }

        public void _OnRmpBusChanged()
        {
            if (_isApplyingSyncedData) return;

            int vhf1Active = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz);
            int vhf1Standby = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz);
            int vhf2Active = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz);
            int vhf2Standby = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz);
            int vhf3Active = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz);
            int vhf3Standby = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz);
            byte rmp1Selected = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio);
            byte rmp2Selected = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio);
            bool rmp1Power = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn);
            bool rmp2Power = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn);

            UpdateSelIndicator(rmp1Power, rmp1Selected, rmp2Power, rmp2Selected);

            if (vhf1Active == _vhf1ActiveKhz &&
                vhf1Standby == _vhf1StandbyKhz &&
                vhf2Active == _vhf2ActiveKhz &&
                vhf2Standby == _vhf2StandbyKhz &&
                vhf3Active == _vhf3ActiveKhz &&
                vhf3Standby == _vhf3StandbyKhz &&
                rmp1Selected == _rmp1SelectedRadio &&
                rmp2Selected == _rmp2SelectedRadio &&
                rmp1Power == _rmp1PowerOn &&
                rmp2Power == _rmp2PowerOn)
            {
                return;
            }

            if (!Networking.IsOwner(gameObject))
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }

            _vhf1ActiveKhz = vhf1Active;
            _vhf1StandbyKhz = vhf1Standby;
            _vhf2ActiveKhz = vhf2Active;
            _vhf2StandbyKhz = vhf2Standby;
            _vhf3ActiveKhz = vhf3Active;
            _vhf3StandbyKhz = vhf3Standby;
            _rmp1SelectedRadio = rmp1Selected;
            _rmp2SelectedRadio = rmp2Selected;
            _rmp1PowerOn = rmp1Power;
            _rmp2PowerOn = rmp2Power;

            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            if (!_isBusReady)
            {
                _hasPendingDeserialization = true;
                return;
            }

            ApplySyncedDataToBus();
        }

        private void SnapshotFromBus()
        {
            _vhf1ActiveKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz);
            _vhf1StandbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz);
            _vhf2ActiveKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz);
            _vhf2StandbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz);
            _vhf3ActiveKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz);
            _vhf3StandbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz);
            _rmp1SelectedRadio = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio);
            _rmp2SelectedRadio = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio);
            _rmp1PowerOn = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn);
            _rmp2PowerOn = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn);
        }

        private void ApplySyncedDataToBus()
        {
            _isApplyingSyncedData = true;

            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz, _vhf1ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz, _vhf1StandbyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz, _vhf2ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz, _vhf2StandbyKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz, _vhf3ActiveKhz);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz, _vhf3StandbyKhz);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio, _rmp1SelectedRadio);
            _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio, _rmp2SelectedRadio);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn, _rmp1PowerOn);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn, _rmp2PowerOn);

            _isApplyingSyncedData = false;

            UpdateSelIndicator(_rmp1PowerOn, _rmp1SelectedRadio, _rmp2PowerOn, _rmp2SelectedRadio);
        }

        private void UpdateSelIndicator(bool rmp1Power, byte rmp1Radio, bool rmp2Power, byte rmp2Radio)
        {
            bool selOn = (rmp1Power && rmp1Radio != CommChannels.Vhf1) ||
                         (rmp2Power && rmp2Radio != CommChannels.Vhf2);
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_SelIndicatorOn) != selOn)
            {
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_SelIndicatorOn, selOn);
            }
        }
    }
}
