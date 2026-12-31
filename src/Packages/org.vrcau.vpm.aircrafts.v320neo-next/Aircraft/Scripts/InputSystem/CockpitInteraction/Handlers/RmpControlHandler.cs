using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.Communication;
using VAU.V320NeoNext.Runtime.Systems.Communication.Rmp;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class RmpControlHandler : AbstractCockpitControlHandler
    {
        public RmpUnitController rmpUnit;

        public const int IdPowerSwitch = 0;
        public const int IdTransferBtn = 1;
        public const int IdOuterKnobMhz = 2;
        public const int IdInnerKnobKhz = 3;
        public const int IdVhf1Btn = 10;
        public const int IdVhf2Btn = 11;
        public const int IdVhf3Btn = 12;
        public const int IdReservedInop = 99;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (rmpUnit == null) return;

            int mult = value != 0f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(value))) : 1;

            switch (controlId)
            {
                case IdPowerSwitch:
                    if (action == CockpitControlActions.PrimaryPress ||
                        action == CockpitControlActions.Increment ||
                        action == CockpitControlActions.Decrement)
                    {
                        rmpUnit._TogglePower();
                    }
                    break;
                case IdTransferBtn:
                    if (action == CockpitControlActions.PrimaryPress)
                    {
                        rmpUnit._SwapActiveStandby();
                    }
                    break;
                case IdOuterKnobMhz:
                    if (action == CockpitControlActions.Increment) rmpUnit._StepMhz(mult);
                    else if (action == CockpitControlActions.Decrement) rmpUnit._StepMhz(-mult);
                    break;
                case IdInnerKnobKhz:
                    if (action == CockpitControlActions.Increment) rmpUnit._StepKhz(mult);
                    else if (action == CockpitControlActions.Decrement) rmpUnit._StepKhz(-mult);
                    break;
                case IdVhf1Btn:
                    if (action == CockpitControlActions.PrimaryPress) rmpUnit._SelectRadio(CommChannels.Vhf1);
                    break;
                case IdVhf2Btn:
                    if (action == CockpitControlActions.PrimaryPress) rmpUnit._SelectRadio(CommChannels.Vhf2);
                    break;
                case IdVhf3Btn:
                    if (action == CockpitControlActions.PrimaryPress) rmpUnit._SelectRadio(CommChannels.Vhf3);
                    break;
            }
        }

        public override string _GetControlValueText(int controlId)
        {
            if (rmpUnit == null) return "";

            if (controlId == IdPowerSwitch) return rmpUnit._IsPowerOn() ? "ON" : "OFF";
            if (controlId == IdReservedInop) return "INOP";
            if (!rmpUnit._IsPowerOn()) return "OFF";

            switch (controlId)
            {
                case IdTransferBtn:
                    return VhfFrequencyTable.FormatFrequency(rmpUnit._GetActiveFrequencyKhz()) +
                           " <-> " +
                           VhfFrequencyTable.FormatFrequency(rmpUnit._GetStandbyFrequencyKhz());
                case IdOuterKnobMhz:
                case IdInnerKnobKhz:
                    return "STBY " + VhfFrequencyTable.FormatFrequency(rmpUnit._GetStandbyFrequencyKhz());
                case IdVhf1Btn:
                    return rmpUnit._GetSelectedRadio() == CommChannels.Vhf1 ? "SEL" : "";
                case IdVhf2Btn:
                    return rmpUnit._GetSelectedRadio() == CommChannels.Vhf2 ? "SEL" : "";
                case IdVhf3Btn:
                    return rmpUnit._GetSelectedRadio() == CommChannels.Vhf3 ? "SEL" : "";
                default:
                    return "";
            }
        }
    }
}
