using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlareSubPitchLaw : SubPitchLaw
    {
        protected override float LawUpdate(
            float pilotPitchInput,
            float activeWeight,
            bool isTarget,
            int innerLoopSaturation)
        {
            // TODO: Actual Flare Law
            return 0;
        }
    }
}