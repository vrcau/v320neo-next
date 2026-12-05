using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlightYawLateralLaw : SubLateralLaw
    {
        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            // TODO: Turn coordination, Rudder Input Limit
            rollOutput = 0;
            yawOutput = pilotYawInput;
        }
    }
}