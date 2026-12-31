using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Rmp
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class RmpUnitController : AbstractAvionicsBusClient
    {
        public bool isRmp2;

        private AvionicsBusBoolDataIds _powerOnId;
        private AvionicsBusByteDataIds _selectedRadioId;
        private bool _isBusReady;

        protected override void _OnAvionicsBusStart()
        {
            _powerOnId = isRmp2
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn;
            _selectedRadioId = isRmp2
                ? AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio
                : AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio;
            _isBusReady = true;
        }

        public bool _IsPowerOn()
        {
            return _isBusReady && _ReadBool(_powerOnId);
        }

        public byte _GetSelectedRadio()
        {
            if (!_isBusReady) return isRmp2 ? CommChannels.Vhf2 : CommChannels.Vhf1;
            return _ReadByte(_selectedRadioId);
        }

        public bool _IsSelLightOn()
        {
            return _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_SelIndicatorOn);
        }

        public int _GetActiveFrequencyKhz()
        {
            if (!_isBusReady) return 0;
            byte radio = _GetSelectedRadio();
            if (!CommChannels.IsVhf(radio)) return 0;
            return VhfFrequencyTable.ClampValid(_ReadInt(GetActiveFreqId(radio)));
        }

        public int _GetStandbyFrequencyKhz()
        {
            if (!_isBusReady) return 0;
            byte radio = _GetSelectedRadio();
            if (!CommChannels.IsVhf(radio)) return 0;
            return VhfFrequencyTable.ClampValid(_ReadInt(GetStandbyFreqId(radio)));
        }

        public void _TogglePower()
        {
            _SetPower(!_IsPowerOn());
        }

        public void _SetPower(bool on)
        {
            if (!_isBusReady) return;
            _WriteAndNotifyBool(_powerOnId, on);
        }

        public void _SelectRadio(byte channel)
        {
            if (!_IsPowerOn() || !CommChannels.IsVhf(channel)) return;
            _WriteAndNotifyByte(_selectedRadioId, channel);
        }

        public void _SwapActiveStandby()
        {
            if (!_IsPowerOn()) return;
            byte radio = _GetSelectedRadio();
            if (!CommChannels.IsVhf(radio)) return;

            AvionicsBusIntDataIds activeId = GetActiveFreqId(radio);
            AvionicsBusIntDataIds standbyId = GetStandbyFreqId(radio);
            int active = VhfFrequencyTable.ClampValid(_ReadInt(activeId));
            int standby = VhfFrequencyTable.ClampValid(_ReadInt(standbyId));

            _WriteAndNotifyInt(standbyId, active);
            _WriteAndNotifyInt(activeId, standby);
        }

        public void _StepMhz(int delta)
        {
            if (!_IsPowerOn() || delta == 0) return;
            byte radio = _GetSelectedRadio();
            if (!CommChannels.IsVhf(radio)) return;

            AvionicsBusIntDataIds standbyId = GetStandbyFreqId(radio);
            int current = _ReadInt(standbyId);
            _WriteAndNotifyInt(standbyId, VhfFrequencyTable.StepMhz(current, delta));
        }

        public void _StepKhz(int delta)
        {
            if (!_IsPowerOn() || delta == 0) return;
            byte radio = _GetSelectedRadio();
            if (!CommChannels.IsVhf(radio)) return;

            AvionicsBusIntDataIds standbyId = GetStandbyFreqId(radio);
            int current = _ReadInt(standbyId);
            _WriteAndNotifyInt(standbyId, VhfFrequencyTable.StepKhz(current, delta));
        }

        private static AvionicsBusIntDataIds GetActiveFreqId(byte channel)
        {
            switch (channel)
            {
                case CommChannels.Vhf1: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz;
                case CommChannels.Vhf2: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz;
                default: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz;
            }
        }

        private static AvionicsBusIntDataIds GetStandbyFreqId(byte channel)
        {
            switch (channel)
            {
                case CommChannels.Vhf1: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz;
                case CommChannels.Vhf2: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz;
                default: return AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz;
            }
        }
    }
}
