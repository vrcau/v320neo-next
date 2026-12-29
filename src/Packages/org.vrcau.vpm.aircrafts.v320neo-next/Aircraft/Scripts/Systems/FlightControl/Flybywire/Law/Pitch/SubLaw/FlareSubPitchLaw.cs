using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlareSubPitchLaw : SubPitchLaw
    {
        [Header("Direct Stick")]
        public float stickGain = 0.85f;

        [Header("Attitude Memorization & Nose-Down Ramp")]
        public float memorizedPitchMinDeg = -2.0f;
        public float memorizedPitchMaxDeg = 10.0f;
        public float noseDownRampStartRaFt = 30.0f;
        public float noseDownTargetPitchDeg = -2.0f;
        public float noseDownRampDurationSec = 8.0f;
        public float attitudeFeedbackKp = 0.06f;
        public float attitudeFeedbackLimit = 0.35f;

        [Header("Pitch Rate & Load Factor Damping")]
        public float pitchRateDampingKq = 0.04f;
        public float loadFactorDampingKnz = 0.12f;
        public float dampingOutputLimit = 0.25f;
        public float dampingFilterTimeConstantSec = 0.08f;
        public float groundNzFadeOutSec = 0.15f;

        [Header("Bumpless Entry Bias")]
        public float entryBiasDecaySec = 4.0f;
        public float groundEntryBiasDecaySec = 0.5f;

        private float _memorizedPitchDeg;
        private float _noseDownTimer;
        private bool _noseDownRampStarted;

        private float _pendingEntryElevatorBias;
        private float _entryElevatorBias;

        private float _filteredPitchRate;
        private float _filteredNzAero;
        private float _groundNzScale = 1f;

        public void SetPendingEntryOutput(float elevatorOutput)
        {
            _pendingEntryElevatorBias = Mathf.Clamp(elevatorOutput, -1f, 1f);
        }

        protected override void OnLawActivated(float pilotPitchInput)
        {
            var currPitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currPitchRate = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);
            var isGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);

            _memorizedPitchDeg = Mathf.Clamp(currPitch, memorizedPitchMinDeg, memorizedPitchMaxDeg);
            _noseDownRampStarted = false;
            _noseDownTimer = 0f;
            _entryElevatorBias = _pendingEntryElevatorBias;
            _filteredPitchRate = currPitchRate;
            _filteredNzAero = GetNzAero();
            _groundNzScale = isGrounded ? 0f : 1f;
        }

        protected override float OnLawInactiveUpdate(float pilotPitchInput)
        {
            var currPitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currPitchRate = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);
            var isGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);

            _filteredPitchRate = currPitchRate;
            _filteredNzAero = GetNzAero();
            _groundNzScale = isGrounded ? 0f : 1f;

            WriteDebug(currPitch, currPitch, 0f, 0f, 0f);
            return 0f;
        }

        protected override void OnLawDeactivated()
        {
            ClearRuntimeState();
        }

        protected override void OnLawReset()
        {
            ClearRuntimeState();
            _pendingEntryElevatorBias = 0f;
            WriteDebug(0f, 0f, 0f, 0f, 0f);
        }

        protected override float LawUpdate(
            float pilotPitchInput,
            float activeWeight,
            bool isTarget,
            int innerLoopSaturation)
        {
            var dt = Time.fixedDeltaTime;
            var currPitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currPitchRate = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);
            var radioAltitude = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var isGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var nzAero = GetNzAero();

            if (!_noseDownRampStarted && (radioAltitude <= noseDownRampStartRaFt || isGrounded))
            {
                _noseDownRampStarted = true;
            }

            if (_noseDownRampStarted && dt > 0f)
            {
                _noseDownTimer = Mathf.Min(_noseDownTimer + dt, noseDownRampDurationSec);
            }

            var rampEndPitch = Mathf.Min(_memorizedPitchDeg, noseDownTargetPitchDeg);
            var rampProgress = noseDownRampDurationSec > 0.001f
                ? Mathf.Clamp01(_noseDownTimer / noseDownRampDurationSec)
                : 1f;
            var targetPitchDeg = _noseDownRampStarted
                ? Mathf.Lerp(_memorizedPitchDeg, rampEndPitch, rampProgress)
                : _memorizedPitchDeg;

            var filterAlpha = dt > 0f && dampingFilterTimeConstantSec > 0.0001f
                ? dt / (dampingFilterTimeConstantSec + dt)
                : 1f;
            _filteredPitchRate += (currPitchRate - _filteredPitchRate) * filterAlpha;
            _filteredNzAero += (nzAero - _filteredNzAero) * filterAlpha;

            var targetNzScale = isGrounded ? 0f : 1f;
            var nzScaleStep = dt > 0f && groundNzFadeOutSec > 0.0001f
                ? dt / groundNzFadeOutSec
                : 1f;
            _groundNzScale = Mathf.MoveTowards(_groundNzScale, targetNzScale, nzScaleStep);

            var decaySec = isGrounded ? groundEntryBiasDecaySec : entryBiasDecaySec;
            if (decaySec <= 0.0001f)
            {
                _entryElevatorBias = 0f;
            }
            else if (dt > 0f)
            {
                _entryElevatorBias *= Mathf.Exp(-dt / decaySec);
            }

            var attitudeCmd = Mathf.Clamp(
                -attitudeFeedbackKp * (targetPitchDeg - currPitch),
                -attitudeFeedbackLimit,
                attitudeFeedbackLimit);
            var dampingCmd = Mathf.Clamp(
                pitchRateDampingKq * _filteredPitchRate + loadFactorDampingKnz * _groundNzScale * _filteredNzAero,
                -dampingOutputLimit,
                dampingOutputLimit);
            var flareOutput = Mathf.Clamp(
                _entryElevatorBias + stickGain * pilotPitchInput + attitudeCmd + dampingCmd,
                -1f,
                1f);

            WriteDebug(_memorizedPitchDeg, targetPitchDeg, attitudeCmd, dampingCmd, flareOutput);
            return flareOutput;
        }

        private void ClearRuntimeState()
        {
            _memorizedPitchDeg = 0f;
            _noseDownTimer = 0f;
            _noseDownRampStarted = false;
            _entryElevatorBias = 0f;
            _filteredPitchRate = 0f;
            _filteredNzAero = 0f;
            _groundNzScale = 1f;
        }

        private float GetNzAero()
        {
            var gLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load);
            var lateralGLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Lateral_G_Load);
            var pitchRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch) * Mathf.Deg2Rad;
            var rollRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll) * Mathf.Deg2Rad;

            const float maxTurnCompensationBankRad = 33f * Mathf.Deg2Rad;
            var compensatedRollRad = Mathf.Clamp(rollRad, -maxTurnCompensationBankRad, maxTurnCompensationBankRad);
            var turnCompensationNz = Mathf.Cos(pitchRad) / Mathf.Cos(compensatedRollRad)
                                     + lateralGLoad * Mathf.Tan(compensatedRollRad);
            return gLoad - turnCompensationNz;
        }

        private void WriteDebug(
            float memorizedPitchDeg,
            float targetPitchDeg,
            float attitudeCmd,
            float dampingCmd,
            float flareOutput)
        {
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareMemorizedPitchDeg, memorizedPitchDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareTargetPitchDeg, targetPitchDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareAttitudeCmd, attitudeCmd);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareDampingCmd, dampingCmd);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareOutput, flareOutput);
        }
    }
}
