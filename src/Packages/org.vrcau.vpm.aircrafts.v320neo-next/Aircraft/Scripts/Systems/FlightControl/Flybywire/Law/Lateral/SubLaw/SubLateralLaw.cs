using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class SubLateralLaw : AbstractAvionicsBusClient
    {
        private bool _lastIsPrimary;

        public void RunLaw(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            if (isPrimary != _lastIsPrimary)
            {
                if (isPrimary)
                {
                    OnLawActivated();
                }
                else
                {
                    OnLawDeactivated();
                }
            }

            _lastIsPrimary = isPrimary;

            LawUpdate(pilotRollInput, pilotYawInput, isPrimary, out rollOutput, out yawOutput);
        }

        protected abstract void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput);

        protected virtual void OnLawActivated()
        {
        }

        protected virtual void OnLawDeactivated()
        {
        }
    }
}