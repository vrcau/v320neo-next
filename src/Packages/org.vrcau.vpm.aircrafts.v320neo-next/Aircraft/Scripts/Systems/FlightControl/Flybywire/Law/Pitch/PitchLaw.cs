using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PitchLaw : AbstractAvionicsBusClient
    {
        private PitchRateLaw _pitchRateLaw;

        private SubPitchLaw _normalSubPitchLaw;
        private SubPitchLaw _aoaSubPitchLaw;

        private bool _inAoAProtection;
        private float _lastAoaProtectionWeight;

        public void InitLaw()
        {
            _pitchRateLaw = GetComponentInChildren<PitchRateLaw>();

            _normalSubPitchLaw = GetComponentInChildren<NormalSubPitchLaw>();
            _aoaSubPitchLaw = GetComponentInChildren<AoaSubPitchLaw>();
        }

        public float RunPitchLaw(float pilotPitchInput)
        {
            var targetPitchRate = _normalSubPitchLaw.RunLaw(pilotPitchInput);

            var highAoaProtectionWeight = GetHighAoaProtectionWeight();
            if (highAoaProtectionWeight > 0)
            {
                targetPitchRate = targetPitchRate * (1 - highAoaProtectionWeight) +
                                  _aoaSubPitchLaw.RunLaw(pilotPitchInput) * highAoaProtectionWeight;
            }

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateTarget, targetPitchRate);
            var outputToSacc = _pitchRateLaw.RunLaw(targetPitchRate);

            if (!_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_LandingGear_Sync_GearLeverUp))
                return pilotPitchInput;
            return outputToSacc;
        }

        private float GetHighAoaProtectionWeight()
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protectionAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);

            if (!_inAoAProtection)
            {
                _inAoAProtection = aoa > protectionAoa;
            }
            else if (aoa < protectionAoa - 0.5f)
            {
                _inAoAProtection = false;
            }

            var weightTarget = _inAoAProtection ? 1 : 0;
            var weightMaxDelta = Time.fixedDeltaTime * 1.5f;

            var weight =
                Mathf.MoveTowards(_lastAoaProtectionWeight, weightTarget, weightMaxDelta);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionWeight, weight);
            _lastAoaProtectionWeight = weight;

            _normalSubPitchLaw.weight = 1 - weight;
            _aoaSubPitchLaw.weight = weight;

            return weight;
        }
    }
}