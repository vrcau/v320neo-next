using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class NormalSubPitchLaw : SubPitchLaw
    {
        [Header("C Star -> Pitch Rate")] public float cStarToPitchRateKp = 1.5f;
        public float cStarToPitchRateKi = 10;
        public float cStarToPitchRateKd = 0.0001f;
        public float cStarToPitchRateKdMinIntegrator = -1;
        public float cStarToPitchRateKdMaxIntegrator = 1;

        [Header("Pitch Attitude Limit")] public float pitchAttitudeLimitKp = 0.5f;
        [Header("High Speed Protection")] public float highSpeedProtectionKp = -0.3f;

        [Header("Attitude Protection")] public float maxPitchLimit = 25;
        public float maxPitchLimitFlapFull = 15;
        public float minPitchLimit = -15;

        private float _cStarToPitchRateIntegrator;
        private float _cStarToPitchRateLastError;

        protected override float LawUpdate(float pilotPitchInput, bool isPrimary)
        {
            var cStarTarget = GetCStarTarget(pilotPitchInput);
            return RunCStarToPitchRate(cStarTarget, isPrimary);
        }

        private float RunCStarToPitchRate(float cStarTarget, bool isPrimary)
        {
            var kp = cStarToPitchRateKp;
            var ki = cStarToPitchRateKi;
            var kd = cStarToPitchRateKd;

            var currentCStar = GetCStar();
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalLawTargetCStar, cStarTarget);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalLawCurrentCStar, currentCStar);

            var pitchRateOutput = FlightControlLaw.RunPid(
                cStarTarget, currentCStar,
                ref _cStarToPitchRateIntegrator, ref _cStarToPitchRateLastError, kp, ki, kd,
                cStarToPitchRateKdMinIntegrator, cStarToPitchRateKdMaxIntegrator
            );

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalLawIntegrator,
                _cStarToPitchRateIntegrator);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalLawOutput, pitchRateOutput);
            return pitchRateOutput;
        }

        private float GetCStarTarget(float pilotPitchInput)
        {
            var flapPosition = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var ias = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var isCleanConfig = flapPosition == 0;
            var isFlapFull = flapPosition == 5;

            var cStarTarget = -(isCleanConfig
                ? pilotPitchInput < 0 ? pilotPitchInput * 1.5f : pilotPitchInput
                : pilotPitchInput);

            float cStarMaxLimit;
            float cStarMinLimit;
            if (isCleanConfig)
            {
                cStarMaxLimit = 1.5f;
                cStarMinLimit = -2f;
            }
            else
            {
                cStarMaxLimit = 1f;
                cStarMinLimit = -1f;
            }

            // High Speed Protection
            if (ias > vMax + 6)
            {
                // Max Speed vMax+16
                var targetSpeed = vMax + pilotPitchInput * 10;
                var speedError = targetSpeed - ias;
                var output = speedError * highSpeedProtectionKp;

                cStarTarget += Mathf.Clamp(output, cStarMinLimit, cStarMaxLimit);
            }

            // Pitch Attitude Limit
            var maxPitchUpAngle = isFlapFull ? maxPitchLimitFlapFull : maxPitchLimit;
            if (pitch > maxPitchUpAngle || pitch < minPitchLimit)
            {
                var pitchLimit = pitch > 0 ? maxPitchUpAngle : minPitchLimit;
                var pitchLimitError = pitchLimit - pitch;
                cStarTarget += pitchLimitError * pitchAttitudeLimitKp;
            }

            return Mathf.Clamp(cStarTarget, cStarMinLimit, cStarMaxLimit);
        }

        private float GetCStar()
        {
            var gLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load);
            var lateralGLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Lateral_G_Load);
            var pitchRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch) * Mathf.Deg2Rad;
            var rollRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll) * Mathf.Deg2Rad;
            var pitchRateRad =
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond) * Mathf.Deg2Rad;

            const float crossSpeed = 121.92f; // m/s 400ft/s~
            const float gravity = 9.80665f;
            const float maxTurnCompensationBankRad = 33f * Mathf.Deg2Rad;

            var compensatedRollRad = Mathf.Clamp(rollRad, -maxTurnCompensationBankRad, maxTurnCompensationBankRad);
            var turnCompensationNz = Mathf.Cos(pitchRad) / Mathf.Cos(compensatedRollRad)
                                     + lateralGLoad * Mathf.Tan(compensatedRollRad);
            var nzAero = gLoad - turnCompensationNz;

            return nzAero + (crossSpeed / gravity) * pitchRateRad;
        }
    }
}