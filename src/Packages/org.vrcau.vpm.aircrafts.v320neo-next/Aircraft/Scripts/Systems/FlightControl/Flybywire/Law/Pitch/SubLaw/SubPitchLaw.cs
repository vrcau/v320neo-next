using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class SubPitchLaw : AbstractAvionicsBusClient
    {
        private bool _lastIsPrimary;

        public float RunLaw(float pilotPitchInput, bool isPrimary)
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

            return LawUpdate(pilotPitchInput, isPrimary);
        }

        protected abstract float LawUpdate(float pilotPitchInput, bool isPrimary);

        protected virtual void OnLawActivated()
        {
        }

        protected virtual void OnLawDeactivated()
        {
        }
    }
}