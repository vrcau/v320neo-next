using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.Lateral
{
    /// <summary>
    /// 横向制导律：根据当前横向方式计算平滑后的目标坡度角（右倾为正）。
    /// 支持 HDG / TRK 以及 ILS CAT 1 的 LOC* / LOC / LAND（距离自适应拦截航迹角律）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class LateralGuidanceLaw : AbstractAvionicsBusClient
    {
        private const float GravityMps2 = 9.80665f;

        [Header("--- Heading / Track Gains ---")]
        public float headingToBankKp = 1.2f;
        public float headingCaptureTimeConstantSec = 3.5f;
        public float maxBankAngleDeg = 25f;
        public float lowSpeedMaxBankAngleDeg = 18f;
        public float bankLimitLowTasKt = 160f;
        public float bankLimitHighTasKt = 220f;
        public float maxBankRateDegPerSec = 5.0f;

        [Header("--- ILS Localizer (LOC* / LOC / LAND) ---")]
        public float locCrossTrackKp = 0.12f;
        public float locCrossTrackKi = 0.008f;
        public float locMaxIntegratorDeg = 5.0f;
        public float locCaptureLeadSec = 2.5f;
        public float locStarMaxInterceptDeg = 30f;
        public float locTrackMaxInterceptDeg = 15f;
        public float landMaxInterceptDeg = 10f;
        public float locTrackMaxBankDeg = 18f;
        public float landMaxBankDeg = 10f;
        public float flareMaxInterceptDeg = 5f;
        public float flareMaxBankDeg = 5f;
        public float flareYawFullScaleDeg = 10f;
        public float flareYawLocDevGain = 2.0f;
        public float rollOutYawFullScaleDeg = 10f;
        public float rollOutLocDevToHdgGain = 4.0f;
        public float rollOutMaxLocHdgCorrDeg = 8.0f;
        public float minLocDistanceM = 1200f;
        public float maxLocDistanceM = 25000f;

        private AutoFlightLateralMode _lastMode = AutoFlightLateralMode.None;
        private float _lastTargetBankDeg;
        private float _locIntegrator;

        public void ResetLaw(float currentRollDeg)
        {
            _lastMode = AutoFlightLateralMode.None;
            _lastTargetBankDeg = currentRollDeg;
            _locIntegrator = 0f;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM, 0f);
        }

        public float ComputeTargetRoll(AutoFlightLateralMode mode, float dt)
        {
            var currentRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);

            if (mode != _lastMode)
            {
                var wasLocFamily = IsLocFamily(_lastMode);
                var isLocFamily = IsLocFamily(mode);
                _lastMode = mode;

                if (!(wasLocFamily && isLocFamily))
                {
                    _lastTargetBankDeg = currentRollDeg;
                    _locIntegrator = 0f;
                }
            }

            if (mode == AutoFlightLateralMode.Hdg || mode == AutoFlightLateralMode.Trk)
            {
                var referenceDeg = mode == AutoFlightLateralMode.Trk
                    ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg)
                    : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);

                var targetDeg = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
                var angleErrorDeg = Mathf.DeltaAngle(referenceDeg, targetDeg);

                var tasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt);
                var speedT = Mathf.InverseLerp(bankLimitLowTasKt, bankLimitHighTasKt, tasKt);
                var bankLimitDeg = Mathf.Lerp(lowSpeedMaxBankAngleDeg, maxBankAngleDeg, speedT);

                var tasMps = Mathf.Max(tasKt / UnitConverterUtils.MetersPerSecondToKnots, 45f);
                var captureTauSec = Mathf.Max(headingCaptureTimeConstantSec, 1.5f);
                var desiredTurnRateRadPerSec = (angleErrorDeg * Mathf.Deg2Rad) / captureTauSec;
                var rawTargetBank = Mathf.Clamp(
                    Mathf.Atan(tasMps * desiredTurnRateRadPerSec / GravityMps2) * Mathf.Rad2Deg,
                    -bankLimitDeg,
                    bankLimitDeg
                );
                _lastTargetBankDeg = Mathf.MoveTowards(_lastTargetBankDeg, rawTargetBank, maxBankRateDegPerSec * dt);
                _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM, 0f);
                return _lastTargetBankDeg;
            }

            if (mode == AutoFlightLateralMode.RollOut)
            {
                _lastTargetBankDeg = Mathf.MoveTowards(_lastTargetBankDeg, 0f, maxBankRateDegPerSec * dt);
                _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM, 0f);
                return _lastTargetBankDeg;
            }

            if (IsLocFamily(mode))
            {
                return ComputeLocalizerTargetRoll(mode, dt);
            }

            _lastTargetBankDeg = currentRollDeg;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM, 0f);
            return currentRollDeg;
        }

        private float ComputeLocalizerTargetRoll(AutoFlightLateralMode mode, float dt)
        {
            var locCourseDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_LocalizerCourseDeg);
            var locDevDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg);
            var currTrackDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg);
            var gsKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt);
            var dmeNm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm);
            var mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            var radioAltFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var nominalGsAngleDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_GlideSlopeAngleDeg);
            if (nominalGsAngleDeg < 0.5f) nominalGsAngleDeg = RadioNavMath.GlideSlopeDefaultAngleDeg;

            var dmeValid = (mmrFlags & (byte)MmrStatusFlags.DmeValid) != 0;
            float distM;
            if (dmeValid && dmeNm > 0.1f)
            {
                distM = dmeNm * RadioNavMath.MetersPerNauticalMile;
            }
            else
            {
                var raMeters = Mathf.Max(radioAltFt / UnitConverterUtils.FeetPerMeter, 30f);
                distM = raMeters / Mathf.Max(Mathf.Tan(nominalGsAngleDeg * Mathf.Deg2Rad), 0.02f);
            }
            distM = Mathf.Clamp(distM, minLocDistanceM, maxLocDistanceM);

            // Fly-Right 为正：飞机在航道左侧 -> 正 crossTrackM -> 需向右拦截（正向 intercept）
            var crossTrackM = distM * Mathf.Sin(locDevDeg * Mathf.Deg2Rad);
            var trackErrDeg = Mathf.DeltaAngle(locCourseDeg, currTrackDeg);
            var gsMps = Mathf.Max(gsKt / UnitConverterUtils.MetersPerSecondToKnots, 35f);
            var predictedCrossTrackM = crossTrackM - gsMps * Mathf.Sin(trackErrDeg * Mathf.Deg2Rad) * locCaptureLeadSec;

            float maxInterceptDeg;
            float bankLimitDeg;
            if (mode == AutoFlightLateralMode.LocStar)
            {
                maxInterceptDeg = locStarMaxInterceptDeg;
                var tasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt);
                var speedT = Mathf.InverseLerp(bankLimitLowTasKt, bankLimitHighTasKt, tasKt);
                bankLimitDeg = Mathf.Lerp(lowSpeedMaxBankAngleDeg, maxBankAngleDeg, speedT);
            }
            else if (mode == AutoFlightLateralMode.Loc)
            {
                maxInterceptDeg = locTrackMaxInterceptDeg;
                bankLimitDeg = locTrackMaxBankDeg;
            }
            else if (mode == AutoFlightLateralMode.Flare)
            {
                maxInterceptDeg = flareMaxInterceptDeg;
                bankLimitDeg = flareMaxBankDeg;
            }
            else // Land
            {
                maxInterceptDeg = landMaxInterceptDeg;
                bankLimitDeg = landMaxBankDeg;
            }

            if ((mode == AutoFlightLateralMode.Loc ||
                 mode == AutoFlightLateralMode.Land ||
                 mode == AutoFlightLateralMode.Flare) &&
                Mathf.Abs(crossTrackM) < 100f)
            {
                _locIntegrator = Mathf.Clamp(
                    _locIntegrator + crossTrackM * locCrossTrackKi * dt,
                    -locMaxIntegratorDeg,
                    locMaxIntegratorDeg
                );
            }

            var desiredInterceptDeg = Mathf.Clamp(
                predictedCrossTrackM * locCrossTrackKp + _locIntegrator,
                -maxInterceptDeg,
                maxInterceptDeg
            );
            var desiredTrackDeg = RadioNavMath.NormalizeAngle360(locCourseDeg + desiredInterceptDeg);
            var angleErrorDeg = Mathf.DeltaAngle(currTrackDeg, desiredTrackDeg);

            var rawTargetBank = Mathf.Clamp(angleErrorDeg * headingToBankKp, -bankLimitDeg, bankLimitDeg);
            _lastTargetBankDeg = Mathf.MoveTowards(_lastTargetBankDeg, rawTargetBank, maxBankRateDegPerSec * dt);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM, crossTrackM);
            return _lastTargetBankDeg;
        }

        public float ComputeYawGuidanceNormalized(AutoFlightLateralMode mode)
        {
            if (mode != AutoFlightLateralMode.Flare && mode != AutoFlightLateralMode.RollOut)
            {
                return 0f;
            }

            var mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            var ilsTuned = (mmrFlags & (byte)MmrStatusFlags.Tuned) != 0;
            if (!ilsTuned)
            {
                return 0f;
            }

            // FLARE/ROLL OUT 不排除 BackCourse：跑道入口处 LOC 台越台后 RadioNavMath 仍保留正确 Fly-Right 符号
            var locBeamValid = (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0;
            var locCourseDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_LocalizerCourseDeg);
            var locDevDeg = locBeamValid
                ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg)
                : 0f;
            var currHdgDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);

            if (mode == AutoFlightLateralMode.Flare)
            {
                var hdgErrDeg = Mathf.DeltaAngle(currHdgDeg, locCourseDeg);
                var yawErrDeg = hdgErrDeg + Mathf.Clamp(locDevDeg * flareYawLocDevGain, -3f, 3f);
                return Mathf.Clamp(yawErrDeg / Mathf.Max(flareYawFullScaleDeg, 1f), -1f, 1f);
            }

            var locCorrDeg = Mathf.Clamp(
                locDevDeg * rollOutLocDevToHdgGain,
                -rollOutMaxLocHdgCorrDeg,
                rollOutMaxLocHdgCorrDeg
            );
            var desiredHdgDeg = RadioNavMath.NormalizeAngle360(locCourseDeg + locCorrDeg);
            var rollOutYawErrDeg = Mathf.DeltaAngle(currHdgDeg, desiredHdgDeg);
            return Mathf.Clamp(rollOutYawErrDeg / Mathf.Max(rollOutYawFullScaleDeg, 1f), -1f, 1f);
        }

        private static bool IsLocFamily(AutoFlightLateralMode mode)
        {
            return mode == AutoFlightLateralMode.LocStar ||
                   mode == AutoFlightLateralMode.Loc ||
                   mode == AutoFlightLateralMode.Land ||
                   mode == AutoFlightLateralMode.Flare;
        }
    }
}
