using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AutoPitchTrimLaw : AbstractAvionicsBusClient
    {
        [Header("Auto Pitch Trim")]
        public float autoTrimGainDegPerSec = 2.5f;
        public float filterTimeConstantSec = 0.35f;
        public float elevatorDeadband = 0.025f;
        public float maxRateCleanDegPerSec = 0.35f;
        public float maxRateFlapsDegPerSec = 0.70f;
        public float manualOverrideHoldSec = 0.20f;
        public float minAutoTrimDeg = -4.0f;
        public float maxAutoTrimDeg = 13.5f;

        private const float ActiveWeightThreshold = 0.01f;
        private const float ExternalTrimDeltaEpsilon = 0.001f;

        private const int FreezeReasonActive = 0;
        private const int FreezeReasonInactiveMode = 1;
        private const int FreezeReasonOnGround = 2;
        private const int FreezeReasonManualOverride = 3;

        private const AvionicsBusFloatDataIds TrimPositionId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_Sync_TrimPosition;

        private const AvionicsBusFloatDataIds ManualInputTimestampId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_ManualInputTimestamp;

        private float _filteredElevator;
        private float _lastWrittenTrim;
        private bool _hasLastWrittenTrim;

        public void ResetLaw()
        {
            _filteredElevator = 0f;
            _lastWrittenTrim = 0f;
            _hasLastWrittenTrim = false;

            WriteDebug(0f, 0f, FreezeReasonInactiveMode);
        }

        public void RunLaw(float elevatorOutput, float pitchRateWeight, bool isModeActive)
        {
            var dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;

            var currentTrim = _ReadFloat(TrimPositionId);
            var manualTimestamp = _ReadFloat(ManualInputTimestampId);
            var isManualRecent = manualTimestamp >= 0f && (Time.time - manualTimestamp) <= manualOverrideHoldSec;
            var isExternalTrimChanged = _hasLastWrittenTrim &&
                                        Mathf.Abs(currentTrim - _lastWrittenTrim) > ExternalTrimDeltaEpsilon;

            if (isManualRecent || isExternalTrimChanged)
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonManualOverride);
                return;
            }

            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded))
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonOnGround);
                return;
            }

            if (!isModeActive || pitchRateWeight <= ActiveWeightThreshold)
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonInactiveMode);
                return;
            }

            var alpha = filterTimeConstantSec > 0.0001f
                ? dt / (filterTimeConstantSec + dt)
                : 1f;
            _filteredElevator += (elevatorOutput - _filteredElevator) * alpha;

            var effectiveElevator = 0f;
            var absFiltered = Mathf.Abs(_filteredElevator);
            if (absFiltered > elevatorDeadband)
            {
                effectiveElevator = Mathf.Sign(_filteredElevator) * (absFiltered - elevatorDeadband);
            }

            var flapPosition = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition);
            var maxRate = flapPosition == 0 ? maxRateCleanDegPerSec : maxRateFlapsDegPerSec;

            var rawRate = -autoTrimGainDegPerSec * effectiveElevator * Mathf.Clamp01(pitchRateWeight);
            var trimRate = Mathf.Clamp(rawRate, -maxRate, maxRate);

            var newTrim = Mathf.Clamp(currentTrim + trimRate * dt, minAutoTrimDeg, maxAutoTrimDeg);
            _WriteFloat(TrimPositionId, newTrim);
            _lastWrittenTrim = newTrim;
            _hasLastWrittenTrim = true;

            WriteDebug(_filteredElevator, trimRate, FreezeReasonActive);
        }

        private void WriteDebug(float filteredElevator, float trimRateDegPerSec, int freezeReason)
        {
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimFilteredElevator, filteredElevator);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimRateDegPerSec, trimRateDegPerSec);
            _WriteInt(AvionicsBusIntDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimFreezeReason, freezeReason);
        }
    }
}
