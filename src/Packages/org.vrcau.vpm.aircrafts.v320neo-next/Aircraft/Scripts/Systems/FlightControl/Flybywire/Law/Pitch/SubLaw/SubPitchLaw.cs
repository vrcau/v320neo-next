using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class SubPitchLaw : AbstractAvionicsBusClient
    {
        private const float ActiveWeightThreshold = 0.0001f;

        private bool _isActive;

        public float RunLaw(float pilotPitchInput, float activeWeight, bool isTarget, int innerLoopSaturation)
        {
            var isActiveNow = activeWeight > ActiveWeightThreshold;
            if (isActiveNow != _isActive)
            {
                _isActive = isActiveNow;
                if (isActiveNow)
                {
                    OnLawActivated(pilotPitchInput);
                }
                else
                {
                    OnLawDeactivated();
                }
            }

            if (!isActiveNow)
            {
                return OnLawInactiveUpdate(pilotPitchInput);
            }

            return LawUpdate(pilotPitchInput, activeWeight, isTarget, innerLoopSaturation);
        }

        public void ResetLaw()
        {
            _isActive = false;
            OnLawReset();
        }

        protected virtual float OnLawInactiveUpdate(float pilotPitchInput)
        {
            return 0f;
        }

        protected abstract float LawUpdate(
            float pilotPitchInput,
            float activeWeight,
            bool isTarget,
            int innerLoopSaturation);

        protected virtual void OnLawActivated(float pilotPitchInput)
        {
        }

        protected virtual void OnLawDeactivated()
        {
        }

        protected virtual void OnLawReset()
        {
        }
    }
}