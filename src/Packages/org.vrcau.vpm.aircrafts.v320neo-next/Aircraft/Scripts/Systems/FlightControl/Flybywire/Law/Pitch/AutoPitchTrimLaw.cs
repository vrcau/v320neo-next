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

        [Header("FCOM Freeze & Protection Limits")]
        public float manualFreezeRadioAltFt = 50f;
        public float apFreezeRadioAltFt = 100f;
        public float lowLoadFactorFreezeG = 0.5f;
        public float highLoadFactorNoUpG = 1.25f;
        public float highBankNoUpDeg = 33f;
        public float highGOrBankMinTrimDeg = -3.5f;
        public float highAoAMinTrimDeg = -4.0f;
        public float highSpeedMaxTrimDeg = 11.0f;
        public float groundResetRateDegPerSec = 0.70f;

        private const float ActiveWeightThreshold = 0.01f;
        private const float ExternalTrimDeltaEpsilon = 0.001f;

        private const int FreezeReasonActive = 0;
        private const int FreezeReasonInactiveMode = 1;
        private const int FreezeReasonOnGround = 2;
        private const int FreezeReasonManualOverride = 3;
        private const int FreezeReasonLowRadioAltitude = 4;
        private const int FreezeReasonLowLoadFactor = 5;
        private const int FreezeReasonHighAoALimit = 6;
        private const int FreezeReasonHighGOrBankLimit = 7;
        private const int FreezeReasonHighSpeedLimit = 8;
        private const int FreezeReasonGroundResetting = 9;

        private const AvionicsBusFloatDataIds TrimPositionId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_Sync_TrimPosition;

        private const AvionicsBusFloatDataIds ManualInputTimestampId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_ManualInputTimestamp;

        private float _filteredElevator;
        private float _lastWrittenTrim;
        private bool _hasLastWrittenTrim;
        private bool _isGroundTrimResetting;
        private bool _wasHighAoAActive;
        private float _highAoAEntryTrimDeg;
        private bool _wasHighSpeedActive;
        private float _highSpeedEntryTrimDeg;

        public void ResetLaw()
        {
            _filteredElevator = 0f;
            _lastWrittenTrim = 0f;
            _hasLastWrittenTrim = false;
            _isGroundTrimResetting = false;
            _wasHighAoAActive = false;
            _highAoAEntryTrimDeg = 0f;
            _wasHighSpeedActive = false;
            _highSpeedEntryTrimDeg = 0f;

            WriteDebug(0f, 0f, FreezeReasonInactiveMode);
        }

        public void RequestLandingTrimReset()
        {
            _isGroundTrimResetting = true;
        }

        public void RunLaw(
            float elevatorOutput,
            float pitchRateWeight,
            bool isFlightModeTarget,
            bool isHighAoAActive,
            bool isHighSpeedActive)
        {
            var dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;

            var currentTrim = _ReadFloat(TrimPositionId);
            var isGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);

            if (!isHighAoAActive) _wasHighAoAActive = false;
            if (!isHighSpeedActive) _wasHighSpeedActive = false;

            var manualTimestamp = _ReadFloat(ManualInputTimestampId);
            var isManualRecent = manualTimestamp >= 0f && (Time.time - manualTimestamp) <= manualOverrideHoldSec;
            var isExternalTrimChanged = _hasLastWrittenTrim &&
                                        Mathf.Abs(currentTrim - _lastWrittenTrim) > ExternalTrimDeltaEpsilon;

            if (isManualRecent || isExternalTrimChanged)
            {
                _isGroundTrimResetting = false;
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                if (_wasHighAoAActive) _highAoAEntryTrimDeg = Mathf.Min(_highAoAEntryTrimDeg, currentTrim);
                if (_wasHighSpeedActive) _highSpeedEntryTrimDeg = Mathf.Max(_highSpeedEntryTrimDeg, currentTrim);
                WriteDebug(0f, 0f, FreezeReasonManualOverride);
                return;
            }

            if (isGrounded)
            {
                _filteredElevator = 0f;
                if (_isGroundTrimResetting)
                {
                    var nextTrim = Mathf.MoveTowards(currentTrim, 0f, groundResetRateDegPerSec * dt);
                    var resetRate = (nextTrim - currentTrim) / dt;
                    if (Mathf.Abs(nextTrim) < 0.001f)
                    {
                        nextTrim = 0f;
                        _isGroundTrimResetting = false;
                    }

                    _WriteFloat(TrimPositionId, nextTrim);
                    _lastWrittenTrim = nextTrim;
                    _hasLastWrittenTrim = true;
                    WriteDebug(0f, resetRate, FreezeReasonGroundResetting);
                    return;
                }

                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonOnGround);
                return;
            }

            _isGroundTrimResetting = false;

            var isModeAllowed = isFlightModeTarget || isHighAoAActive;
            if (!isModeAllowed || pitchRateWeight <= ActiveWeightThreshold)
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonInactiveMode);
                return;
            }

            var isApEngaged = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged);
            var radioAltitude = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var freezeRadioAlt = isApEngaged ? apFreezeRadioAltFt : manualFreezeRadioAltFt;
            if (radioAltitude < freezeRadioAlt)
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonLowRadioAltitude);
                return;
            }

            var gLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load);
            if (gLoad < lowLoadFactorFreezeG)
            {
                _filteredElevator = 0f;
                _lastWrittenTrim = currentTrim;
                _hasLastWrittenTrim = true;
                WriteDebug(0f, 0f, FreezeReasonLowLoadFactor);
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

            var effectiveMinTrim = minAutoTrimDeg;
            var effectiveMaxTrim = maxAutoTrimDeg;
            var freezeReason = FreezeReasonActive;

            if (isHighAoAActive)
            {
                if (!_wasHighAoAActive)
                {
                    _highAoAEntryTrimDeg = currentTrim;
                    _wasHighAoAActive = true;
                }

                effectiveMinTrim = Mathf.Max(effectiveMinTrim, highAoAMinTrimDeg);
                effectiveMaxTrim = Mathf.Min(effectiveMaxTrim, _highAoAEntryTrimDeg);
                if (trimRate > 0f) trimRate = 0f;
                freezeReason = FreezeReasonHighAoALimit;
            }

            var absRoll = Mathf.Abs(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll));
            if (gLoad > highLoadFactorNoUpG || absRoll > highBankNoUpDeg)
            {
                effectiveMinTrim = Mathf.Max(effectiveMinTrim, highGOrBankMinTrimDeg);
                effectiveMaxTrim = Mathf.Min(effectiveMaxTrim, currentTrim);
                if (trimRate > 0f) trimRate = 0f;
                if (freezeReason == FreezeReasonActive) freezeReason = FreezeReasonHighGOrBankLimit;
            }

            if (isHighSpeedActive)
            {
                if (!_wasHighSpeedActive)
                {
                    _highSpeedEntryTrimDeg = currentTrim;
                    _wasHighSpeedActive = true;
                }

                effectiveMinTrim = Mathf.Max(effectiveMinTrim, _highSpeedEntryTrimDeg);
                effectiveMaxTrim = Mathf.Min(effectiveMaxTrim, highSpeedMaxTrimDeg);
                if (trimRate < 0f) trimRate = 0f;
                freezeReason = FreezeReasonHighSpeedLimit;
            }

            var targetTrim = currentTrim + trimRate * dt;
            if (trimRate < 0f)
            {
                targetTrim = Mathf.Max(targetTrim, Mathf.Min(currentTrim, effectiveMinTrim));
            }
            else if (trimRate > 0f)
            {
                targetTrim = Mathf.Min(targetTrim, Mathf.Max(currentTrim, effectiveMaxTrim));
            }

            var newTrim = Mathf.Clamp(targetTrim, minAutoTrimDeg, maxAutoTrimDeg);
            var actualRate = (newTrim - currentTrim) / dt;
            _WriteFloat(TrimPositionId, newTrim);
            _lastWrittenTrim = newTrim;
            _hasLastWrittenTrim = true;

            WriteDebug(_filteredElevator, actualRate, freezeReason);
        }

        private void WriteDebug(float filteredElevator, float trimRateDegPerSec, int freezeReason)
        {
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimFilteredElevator, filteredElevator);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimRateDegPerSec, trimRateDegPerSec);
            _WriteInt(AvionicsBusIntDataIds.V32NN_Frequent_FlyByWireDebug_AutoTrimFreezeReason, freezeReason);
        }
    }
}
