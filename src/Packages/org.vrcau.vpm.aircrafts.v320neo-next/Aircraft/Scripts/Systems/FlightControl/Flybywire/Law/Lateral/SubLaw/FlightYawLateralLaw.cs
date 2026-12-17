using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlightYawLateralLaw : SubLateralLaw
    {
        [Header("Pedal Target Beta & Rudder Travel Limit")]
        public float rtlLowSpeedKt = 160f;
        public float rtlHighSpeedKt = 320f;
        public float maxTargetBetaLowSpeed = 8f;
        public float maxTargetBetaHighSpeed = 2f;
        public float rudderLimitLowSpeed = 1f;
        public float rudderLimitHighSpeed = 0.35f;

        [Header("Outer Loop: Beta -> Yaw Rate")]
        public float betaToYawRateKp = 0.5f;
        public float betaToYawRateKi = 0.15f;
        public float betaToYawRateKd = 0f;
        public float betaMaxIntegrator = 3f;
        public float maxTargetYawRate = 15f;

        [Header("Inner Loop: Yaw Rate -> Rudder Output")]
        public float yawRateToRudderKff = 0.068f;
        public float yawRateToRudderKp = 0.20f;
        public float yawRateToRudderKi = 0f;
        public float yawRateToRudderKd = 0.015f;
        public float yawRateMaxIntegrator = 1f;

        private float _betaIntegrator;
        private float _betaLastError;
        private float _yawRateIntegrator;
        private float _yawRateLastError;
        private int _lastRudderSaturation;

        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            rollOutput = 0f;

            const float gravity = 9.80665f;
            const float minCoordAirSpeedMps = 30f;

            var iasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var pitchRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch) * Mathf.Deg2Rad;
            var rollRad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll) * Mathf.Deg2Rad;
            var beta = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Beta);
            var yawRate = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_YawRate);

            var speedT = Mathf.InverseLerp(rtlLowSpeedKt, rtlHighSpeedKt, iasKt);
            var maxTargetBeta = Mathf.Lerp(maxTargetBetaLowSpeed, maxTargetBetaHighSpeed, speedT);
            var rudderTravelLimit = Mathf.Lerp(rudderLimitLowSpeed, rudderLimitHighSpeed, speedT);

            // Right pedal (+1) -> nose right -> airflow on left of nose -> negative beta
            var targetBeta = -pilotYawInput * maxTargetBeta;

            var airSpeedMps = Mathf.Max(iasKt / UnitConverterUtils.MetersPerSecondToKnots, minCoordAirSpeedMps);
            var turnCoordYawRateDeg =
                (gravity * Mathf.Sin(rollRad) * Mathf.Cos(pitchRad) / airSpeedMps) * Mathf.Rad2Deg;

            var freezeBetaIntegrator = !isPrimary
                                       || (_lastRudderSaturation > 0 && beta > targetBeta)
                                       || (_lastRudderSaturation < 0 && beta < targetBeta);

            // beta > targetBeta requires positive (+right) yaw rate; RunPid computes (targetBeta - beta)
            var betaYawRateAdjustment = -FlightControlLaw.RunPid(
                targetBeta, beta,
                ref _betaIntegrator, ref _betaLastError,
                betaToYawRateKp, betaToYawRateKi, betaToYawRateKd,
                -betaMaxIntegrator, betaMaxIntegrator,
                freezeBetaIntegrator
            );

            var targetYawRate = Mathf.Clamp(
                turnCoordYawRateDeg + betaYawRateAdjustment,
                -maxTargetYawRate,
                maxTargetYawRate
            );

            var freezeYawRateIntegrator = !isPrimary
                                          || (_lastRudderSaturation > 0 && targetYawRate > yawRate)
                                          || (_lastRudderSaturation < 0 && targetYawRate < yawRate);

            var yawRateFeedback = FlightControlLaw.RunPid(
                targetYawRate, yawRate,
                ref _yawRateIntegrator, ref _yawRateLastError,
                yawRateToRudderKp, yawRateToRudderKi, yawRateToRudderKd,
                -yawRateMaxIntegrator, yawRateMaxIntegrator,
                freezeYawRateIntegrator
            );
            var rawYawOutput = yawRateToRudderKff * targetYawRate + yawRateFeedback;

            yawOutput = Mathf.Clamp(rawYawOutput, -rudderTravelLimit, rudderTravelLimit);
            _lastRudderSaturation = rawYawOutput > rudderTravelLimit
                ? 1
                : rawYawOutput < -rudderTravelLimit
                    ? -1
                    : 0;

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_YawLawTargetBeta, targetBeta);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_YawLawTargetYawRate, targetYawRate);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_YawLawOutput, yawOutput);
        }

        protected override void OnLawActivated()
        {
            ResetIntegrators();
        }

        protected override void OnLawDeactivated()
        {
            ResetIntegrators();
        }

        private void ResetIntegrators()
        {
            _betaIntegrator = 0f;
            _betaLastError = 0f;
            _yawRateIntegrator = 0f;
            _yawRateLastError = 0f;
            _lastRudderSaturation = 0;
        }
    }
}