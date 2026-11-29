namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    public sealed class DirectSubPitchLaw : SubPitchLaw
    {
        protected override float LawUpdate(float pilotPitchInput)
        {
            return pilotPitchInput;
        }
    }
}