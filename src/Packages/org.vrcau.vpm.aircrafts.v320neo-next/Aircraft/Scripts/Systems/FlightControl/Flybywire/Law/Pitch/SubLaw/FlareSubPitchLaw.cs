using UdonSharp;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlareSubPitchLaw : SubPitchLaw
    {
        protected override float LawUpdate(float pilotPitchInput, bool isPrimary)
        {
            // TODO: Actual Flare Law
            return 0;
        }
    }
}