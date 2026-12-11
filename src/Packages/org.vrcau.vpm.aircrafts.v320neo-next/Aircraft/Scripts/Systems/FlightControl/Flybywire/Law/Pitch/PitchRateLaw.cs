using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PitchRateLaw : AbstractAvionicsBusClient
    {
        [Header("Pitch Rate -> Sacc Output")] public float pitchRateToSaccInputKp = -1;
        public float pitchRateToSaccInputKi = -1.15f;
        public float pitchRateToSaccInputKd = -0.1f;
        public float pitchRateToSaccInputMinIntegrator = -1;
        public float pitchRateToSaccInputMaxIntegrator = 1;

        private float _pitchRateToSaccInputIntegrator;
        private float _pitchRateToSaccInputLastError;

        public float RunLaw(float targetPitchRate)
        {
            var kp = pitchRateToSaccInputKp;
            var ki = pitchRateToSaccInputKi;
            var kd = pitchRateToSaccInputKd;

            var currentPitchRate =
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);

            var pitchRateRawOutput = FlightControlLaw.RunPid(
                targetPitchRate, currentPitchRate,
                ref _pitchRateToSaccInputIntegrator, ref _pitchRateToSaccInputLastError, kp, ki, kd,
                pitchRateToSaccInputMinIntegrator, pitchRateToSaccInputMaxIntegrator
            );

            return Mathf.Clamp(pitchRateRawOutput, -1f, 1f);
        }
    }
}