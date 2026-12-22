using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AoaSubPitchLaw : SubPitchLaw
    {
        [Header("Aoa -> Pitch Rate")] public float aoaToPitchRateKp = 1.5f;
        public float aoaToPitchRateKi = 1.6f;
        public float aoaToPitchRateKd = 0.05f;
        public float aoaToPitchRateKdMaxIntegrator = 1;
        public float aoaToPitchRateKdMinIntegrator = -1;

        public float aoaToPitchRateMin = -5f;
        public float aoaToPitchRateMax = 5f;

        [Header("Attitude Protection")] public float maxPitchLimit = 25;
        public float maxPitchLimitFlapFull = 15;
        public float minPitchLimit = -15;
        public float pitchAttitudeLimitKp = 1f;
        public float pitchAttitudeLimitMaxPitchRate = 5f;
        public float pitchAttitudeLimitMinPitchRate = -5f;

        private float _lastAoaProtectionWeight;
        private float _aoaProtectionLastError;
        private float _aoaToPitchRateIntegrator;

        protected override float OnLawInactiveUpdate(float pilotPitchInput)
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var aoaTarget = GetAoaTarget(pilotPitchInput);

            _aoaToPitchRateIntegrator = 0f;
            _aoaProtectionLastError = aoaTarget - aoa;

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionTargetAoA, aoaTarget);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionIntegrator, 0f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionOutput, 0f);
            return 0f;
        }

        protected override float LawUpdate(
            float pilotPitchInput,
            float activeWeight,
            bool isTarget,
            int innerLoopSaturation)
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var aoaTarget = GetAoaTarget(pilotPitchInput);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionTargetAoA, aoaTarget);

            var error = aoaTarget - aoa;
            var freezeIntegrator = !isTarget
                                   || (innerLoopSaturation > 0 && error < 0f)
                                   || (innerLoopSaturation < 0 && error > 0f);

            var output = Mathf.Clamp(FlightControlLaw.RunPid(
                aoaTarget, aoa,
                ref _aoaToPitchRateIntegrator, ref _aoaProtectionLastError,
                aoaToPitchRateKp, aoaToPitchRateKi, aoaToPitchRateKd,
                aoaToPitchRateKdMinIntegrator, aoaToPitchRateKdMaxIntegrator,
                freezeIntegrator,
                Mathf.Clamp01(activeWeight)
            ), aoaToPitchRateMin, aoaToPitchRateMax);

            var flapPosition = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var isFlapFull = flapPosition == 5;
            var maxPitchUpAngle = isFlapFull ? maxPitchLimitFlapFull : maxPitchLimit;
            if (pitch > maxPitchUpAngle || pitch < minPitchLimit)
            {
                var pitchLimit = pitch > 0 ? maxPitchUpAngle : minPitchLimit;
                var pitchLimitError = pitchLimit - pitch;
                output += Mathf.Clamp(
                    pitchLimitError * pitchAttitudeLimitKp,
                    pitchAttitudeLimitMinPitchRate,
                    pitchAttitudeLimitMaxPitchRate
                );
            }

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionIntegrator,
                _aoaToPitchRateIntegrator);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionOutput, output);
            return output;
        }

        protected override void OnLawActivated(float pilotPitchInput)
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            _aoaToPitchRateIntegrator = 0f;
            _aoaProtectionLastError = GetAoaTarget(pilotPitchInput) - aoa;
        }

        protected override void OnLawReset()
        {
            _aoaToPitchRateIntegrator = 0f;
            _aoaProtectionLastError = 0f;
        }

        private float GetAoaTarget(float pilotPitchInput)
        {
            var maxAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAoa);
            var protectionAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);
            return protectionAoa + (protectionAoa - maxAoa) * pilotPitchInput;
        }
    }
}