using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    /// <summary>
    /// Handles the three separate Airbus AutoBrake pushbuttons (LO / MED / MAX) via AvionicsBus.
    /// Pressing an armed button disarms AutoBrake (0); MAX can only be armed when grounded.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AutoBrakeControlHandler : AbstractCockpitControlHandler
    {
        public const int IdLow = 1;
        public const int IdMed = 2;
        public const int IdMax = 3;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (_avionicsBus == null || action != CockpitControlActions.PrimaryPress) return;

            if (controlId != IdLow && controlId != IdMed && controlId != IdMax) return;

            int current = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
            if (controlId == IdMax && !_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded))
            {
                if (current != 0)
                {
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode, 0);
                }
                return;
            }

            int next = current == controlId ? 0 : controlId;
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode, next);
        }

        public override string _GetControlValueText(int controlId)
        {
            if (_avionicsBus == null) return "";

            int mode = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
            if (mode != controlId) return "OFF";

            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_Active))
            {
                return _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_ReachDecelTarget)
                    ? "DECEL"
                    : "ACTIVE";
            }

            return "ARM";
        }
    }
}
