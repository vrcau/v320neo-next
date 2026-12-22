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

        private const float ActiveWeightThreshold = 0.0001f;

        private float _pitchRateToSaccInputIntegrator;
        private float _pitchRateToSaccInputLastError;
        private int _lastOutputSaturation;
        private bool _isActive;

        public float RunLaw(
            float targetPitchRate,
            float pitchRateWeight,
            float directModeInput,
            out int outputSaturation)
        {
            var kp = pitchRateToSaccInputKp;
            var ki = pitchRateToSaccInputKi;
            var kd = pitchRateToSaccInputKd;

            var currentPitchRate =
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);

            if (pitchRateWeight <= ActiveWeightThreshold)
            {
                _isActive = false;
                _pitchRateToSaccInputIntegrator = Mathf.Approximately(ki, 0f)
                    ? 0f
                    : Mathf.Clamp(
                        directModeInput / ki,
                        pitchRateToSaccInputMinIntegrator,
                        pitchRateToSaccInputMaxIntegrator);
                _pitchRateToSaccInputLastError = 0f;
                _lastOutputSaturation = 0;
                outputSaturation = 0;
                return Mathf.Clamp(directModeInput, -1f, 1f);
            }

            if (!_isActive)
            {
                _isActive = true;
                _pitchRateToSaccInputLastError = targetPitchRate - currentPitchRate;
            }

            var error = targetPitchRate - currentPitchRate;
            var freezeIntegrator = (_lastOutputSaturation > 0 && error < 0f)
                                   || (_lastOutputSaturation < 0 && error > 0f);

            var pitchRateRawOutput = FlightControlLaw.RunPid(
                targetPitchRate, currentPitchRate,
                ref _pitchRateToSaccInputIntegrator, ref _pitchRateToSaccInputLastError, kp, ki, kd,
                pitchRateToSaccInputMinIntegrator, pitchRateToSaccInputMaxIntegrator,
                freezeIntegrator,
                Mathf.Clamp01(pitchRateWeight)
            );

            _lastOutputSaturation = pitchRateRawOutput > 1f
                ? 1
                : pitchRateRawOutput < -1f
                    ? -1
                    : 0;
            outputSaturation = _lastOutputSaturation;

            return Mathf.Clamp(pitchRateRawOutput, -1f, 1f);
        }

        public void ResetLaw()
        {
            _pitchRateToSaccInputIntegrator = 0f;
            _pitchRateToSaccInputLastError = 0f;
            _lastOutputSaturation = 0;
            _isActive = false;
        }
    }
}