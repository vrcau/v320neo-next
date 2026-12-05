using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class GroundSubLateralLaw : SubLateralLaw
    {
        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            // TODO: Limit roll/yaw input as speed increased
            rollOutput = pilotRollInput;
            yawOutput = pilotYawInput;
        }
    }
}