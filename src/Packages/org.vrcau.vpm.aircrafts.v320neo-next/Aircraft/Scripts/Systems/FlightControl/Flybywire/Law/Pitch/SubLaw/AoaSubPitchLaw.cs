using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AoaSubPitchLaw : SubPitchLaw
    {
        [Header("Aoa -> Pitch Rate")] public float aoaToPitchRateKp = 1;
        public float aoaToPitchRateKi = 10;
        public float aoaToPitchRateKd = 0.05f;
        public float aoaToPitchRateKdMaxIntegrator = 1;
        public float aoaToPitchRateKdMinIntegrator = -1;

        public float aoaToPitchRateMin = -5f;
        public float aoaToPitchRateMax = 5f;

        private float _lastAoaProtectionWeight;
        private float _aoaProtectionLastError;
        private float _aoaToPitchRateIntegrator;

        protected override float LawUpdate(float pilotPitchInput, bool isPrimary)
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var maxAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAoa);
            var protectionAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);

            var aoaTarget = protectionAoa + (protectionAoa - maxAoa) * pilotPitchInput;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionTargetAoA, aoaTarget);

            var output = Mathf.Clamp(FlightControlLaw.RunPid(
                aoaTarget, aoa,
                ref _aoaToPitchRateIntegrator, ref _aoaProtectionLastError,
                aoaToPitchRateKp, aoaToPitchRateKi, aoaToPitchRateKd,
                aoaToPitchRateKdMinIntegrator, aoaToPitchRateKdMaxIntegrator
            ), aoaToPitchRateMin, aoaToPitchRateMax);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionIntegrator,
                _aoaToPitchRateIntegrator);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_HighAoAProtectionOutput, output);
            return output;
        }

        protected override void OnLawActivated()
        {
            _aoaToPitchRateIntegrator = 0;
            _aoaProtectionLastError = 0;
        }
    }
}