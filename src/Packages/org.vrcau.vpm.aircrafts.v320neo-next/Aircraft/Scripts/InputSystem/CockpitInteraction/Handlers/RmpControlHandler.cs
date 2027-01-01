using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;
using VAU.V320NeoNext.Runtime.Systems.Communication;
using VAU.V320NeoNext.Runtime.Systems.Communication.Rmp;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class RmpControlHandler : AbstractCockpitControlHandler
    {
        public RmpUnitController rmpUnit;
        public CockpitMotionController cockpitMotionController;
        public bool isRmp2;

        private int _outerKnobSlot = -1;
        private int _innerKnobSlot = -1;
        private bool _motionSlotsResolved;
        private float _outerKnobPhase;
        private float _innerKnobPhase;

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
                    if (action == CockpitControlActions.Increment)
                    {
                        rmpUnit._StepMhz(mult);
                        StepKnobMotion(true, mult);
                    }
                    else if (action == CockpitControlActions.Decrement)
                    {
                        rmpUnit._StepMhz(-mult);
                        StepKnobMotion(true, -mult);
                    }
                    break;
                case IdInnerKnobKhz:
                    if (action == CockpitControlActions.Increment)
                    {
                        rmpUnit._StepKhz(mult);
                        StepKnobMotion(false, mult);
                    }
                    else if (action == CockpitControlActions.Decrement)
                    {
                        rmpUnit._StepKhz(-mult);
                        StepKnobMotion(false, -mult);
                    }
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

        private void StepKnobMotion(bool isOuter, int delta)
        {
            if (cockpitMotionController == null || delta == 0) return;
            if (!_motionSlotsResolved)
            {
                _motionSlotsResolved = true;
                _outerKnobSlot = cockpitMotionController._FindMotionSlot(isRmp2 ? "KNOB_RADIOR_BIG" : "KNOB_RADIOL_BIG");
                _innerKnobSlot = cockpitMotionController._FindMotionSlot(isRmp2 ? "KNOB_RADIOR_SMALL" : "KNOB_RADIOL_SMALL");
            }

            if (isOuter)
            {
                _outerKnobPhase = (_outerKnobPhase + delta / 24f) % 1f;
                if (_outerKnobPhase < 0f) _outerKnobPhase += 1f;
                if (_outerKnobSlot >= 0) cockpitMotionController._SetManualTarget(_outerKnobSlot, _outerKnobPhase);
            }
            else
            {
                _innerKnobPhase = (_innerKnobPhase + delta / 24f) % 1f;
                if (_innerKnobPhase < 0f) _innerKnobPhase += 1f;
                if (_innerKnobSlot >= 0) cockpitMotionController._SetManualTarget(_innerKnobSlot, _innerKnobPhase);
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
