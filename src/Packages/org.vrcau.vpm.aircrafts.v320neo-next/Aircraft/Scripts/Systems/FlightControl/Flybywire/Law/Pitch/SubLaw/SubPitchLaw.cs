using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class SubPitchLaw : AbstractAvionicsBusClient
    {
        public float weight = 1;
        private float _lastWeight;

        public float RunLaw(float pilotPitchInput)
        {
            if (!Mathf.Approximately(weight, _lastWeight))
            {
                if (weight > 0)
                {
                    OnLawActivated();
                }
                else
                {
                    OnLawDeactivated();
                }
            }

            return LawUpdate(pilotPitchInput) * weight;
        }

        protected abstract float LawUpdate(float pilotPitchInput);

        protected virtual void OnLawActivated()
        {
        }

        protected virtual void OnLawDeactivated()
        {
        }
    }
}