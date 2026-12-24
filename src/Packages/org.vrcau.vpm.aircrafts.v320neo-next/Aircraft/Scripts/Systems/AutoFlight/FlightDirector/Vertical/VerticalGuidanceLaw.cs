using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.Vertical
{
    /// <summary>
    /// 纵向制导律：采用统一的「外环模式 -> 目标 FPA -> 内环俯仰角（含迎角补偿）」级联结构。
    /// Phase 1 支持 ALT / ALT* / V/S / FPA / OP CLB / OP DES；Phase 2 可在此扩展 G/S* / G/S。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class VerticalGuidanceLaw : AbstractAvionicsBusClient
    {
        private const float GravityMps2 = 9.80665f;

        [Header("--- Inner FPA -> Pitch Guidance ---")]
        public float aoaFilterSpeed = 0.7f;
        public float fpaFeedbackKp = 0.65f;
        public float fpaPitchKi = 0.15f;
        public float fpaMaxIntegrator = 2.5f;
        public float maxPitchUpDeg = 20f;
        public float maxPitchDownDeg = -12f;
        public float maxPitchRateDegPerSec = 4.5f;
        public float fpaRateDegPerSec = 1.5f;

        [Header("--- Vertical Acceleration Limit ---")]
        public float maxVerticalAccelG = 0.15f;

        [Header("--- ALT Hold Outer Loop ---")]
        public float altHoldKp = 3.0f;
        public float altHoldMaxVsFpm = 1000f;

        [Header("--- ALT* Capture Loop ---")]
        public float altStarDecelG = 0.08f;
        public float altStarMaxAccelG = 0.25f;
        public float altStarMinSlopeKp = 4.0f;
        public float altStarMaxVsFpm = 4000f;

        [Header("--- OP CLB / OP DES (Pitch-for-Speed) ---")]
        public float speedToFpaKp = 0.45f;
        public float speedToFpaKi = 0.05f;
        public float speedToFpaKd = 0.15f;
        public float opClbMinFpaDeg = 0.5f;
        public float opClbMaxFpaDeg = 14.0f;
        public float opDesMinFpaDeg = -10.0f;
        public float opDesMaxFpaDeg = -0.5f;
        public float opFpaRateDegPerSec = 2.0f;

        private AutoFlightVerticalMode _lastMode = AutoFlightVerticalMode.None;
        private float _smoothedTargetVsFpm;
        private float _fpaIntegrator;
        private float _speedFpaIntegrator;
        private float _lastTargetPitchDeg;
        private float _lastTargetFpaDeg;
        private float _filteredEffectiveAoA;

        public void ResetLaw(float currentPitchDeg, float currentFpaDeg, float currentVsFpm)
        {
            _lastMode = AutoFlightVerticalMode.None;
            _smoothedTargetVsFpm = currentVsFpm;
            _fpaIntegrator = 0f;
            _speedFpaIntegrator = currentFpaDeg;
            _lastTargetPitchDeg = currentPitchDeg;
            _lastTargetFpaDeg = currentFpaDeg;
            _filteredEffectiveAoA = currentPitchDeg - currentFpaDeg;
        }

        public void ComputeTargetPitchAndFpa(
            AutoFlightVerticalMode mode,
            float dt,
            out float targetPitchDeg,
            out float targetFpaDeg)
        {
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var currVsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
            var currFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);
            var currPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currIasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var currIasTrend10s = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla);
            var currTasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt);
            var vls = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var capturedAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt);
            var selectedVsFpm = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
            var selectedFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);
            var selectedSpeedKt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt);

            var tasMps = Mathf.Max(currTasKt / UnitConverterUtils.MetersPerSecondToKnots, 45f);
            var maxVsRateFpmPerSec = maxVerticalAccelG * GravityMps2 * UnitConverterUtils.FeetPerMeter * 60f;

            // 模式切换无冲击初始化（Bumpless Transfer）
            if (mode != _lastMode)
            {
                _lastMode = mode;
                _smoothedTargetVsFpm = currVsFpm;
                _fpaIntegrator = 0f;
                _speedFpaIntegrator = currFpaDeg;
                _lastTargetPitchDeg = currPitchDeg;
                _lastTargetFpaDeg = currFpaDeg;
                _filteredEffectiveAoA = currPitchDeg - currFpaDeg;
            }

            // 平滑有效迎角（pitch - fpa），避免俯仰瞬态引起正反馈震荡
            var aoaAlpha = 1f - Mathf.Exp(-aoaFilterSpeed * dt);
            _filteredEffectiveAoA = Mathf.Lerp(_filteredEffectiveAoA, currPitchDeg - currFpaDeg, aoaAlpha);

            if (mode == AutoFlightVerticalMode.None)
            {
                targetFpaDeg = currFpaDeg;
                targetPitchDeg = currPitchDeg;
                _lastTargetFpaDeg = currFpaDeg;
                _lastTargetPitchDeg = currPitchDeg;
                WriteDebug(0f, 0f, 0f);
                return;
            }

            var debugTargetVsFpm = currVsFpm;
            var debugAltErrorFt = 0f;
            var debugSpeedErrorKt = 0f;

            switch (mode)
            {
                case AutoFlightVerticalMode.Fpa:
                    targetFpaDeg = Mathf.MoveTowards(_lastTargetFpaDeg, selectedFpaDeg, fpaRateDegPerSec * dt);
                    debugTargetVsFpm = tasMps * Mathf.Sin(targetFpaDeg * Mathf.Deg2Rad) * 60f * UnitConverterUtils.FeetPerMeter;
                    break;

                case AutoFlightVerticalMode.Vs:
                    _smoothedTargetVsFpm = Mathf.MoveTowards(_smoothedTargetVsFpm, selectedVsFpm, maxVsRateFpmPerSec * dt);
                    targetFpaDeg = VsToFpaDeg(_smoothedTargetVsFpm, tasMps);
                    debugTargetVsFpm = _smoothedTargetVsFpm;
                    break;

                case AutoFlightVerticalMode.Alt:
                    debugAltErrorFt = capturedAlt - currAlt;
                    var altHoldDesiredVs = Mathf.Clamp(debugAltErrorFt * altHoldKp, -altHoldMaxVsFpm, altHoldMaxVsFpm);
                    _smoothedTargetVsFpm = Mathf.MoveTowards(_smoothedTargetVsFpm, altHoldDesiredVs, maxVsRateFpmPerSec * dt);
                    targetFpaDeg = VsToFpaDeg(_smoothedTargetVsFpm, tasMps);
                    debugTargetVsFpm = _smoothedTargetVsFpm;
                    break;

                case AutoFlightVerticalMode.AltStar:
                    debugAltErrorFt = capturedAlt - currAlt;
                    var decelFtPerSec2 = altStarDecelG * GravityMps2 * UnitConverterUtils.FeetPerMeter;
                    var brakingVsFpm = Mathf.Sign(debugAltErrorFt) *
                                       Mathf.Sqrt(2f * decelFtPerSec2 * Mathf.Abs(debugAltErrorFt)) * 60f;
                    var linearVsFpm = debugAltErrorFt * altStarMinSlopeKp;
                    var chosenVsFpm = Mathf.Abs(brakingVsFpm) < Mathf.Abs(linearVsFpm) ? brakingVsFpm : linearVsFpm;
                    chosenVsFpm = Mathf.Clamp(chosenVsFpm, -altStarMaxVsFpm, altStarMaxVsFpm);

                    var altStarMaxVsRate = altStarMaxAccelG * GravityMps2 * UnitConverterUtils.FeetPerMeter * 60f;
                    _smoothedTargetVsFpm = Mathf.MoveTowards(_smoothedTargetVsFpm, chosenVsFpm, altStarMaxVsRate * dt);
                    targetFpaDeg = VsToFpaDeg(_smoothedTargetVsFpm, tasMps);
                    debugTargetVsFpm = _smoothedTargetVsFpm;
                    break;

                case AutoFlightVerticalMode.OpClb:
                case AutoFlightVerticalMode.OpDes:
                    var isClimb = mode == AutoFlightVerticalMode.OpClb;
                    var minSafeSpeed = vls > 80f ? vls + 5f : 120f;
                    var maxSafeSpeed = vMax > 120f ? vMax - 4f : 320f;
                    if (maxSafeSpeed < minSafeSpeed) maxSafeSpeed = minSafeSpeed;
                    var safeTargetSpeed = Mathf.Clamp(selectedSpeedKt, minSafeSpeed, maxSafeSpeed);

                    // speedError > 0 表示当前过快，需要抬头减速（增加 FPA）
                    debugSpeedErrorKt = currIasKt - safeTargetSpeed;
                    var clampedTrend = Mathf.Clamp(currIasTrend10s, -30f, 30f);

                    var minFpa = isClimb ? opClbMinFpaDeg : opDesMinFpaDeg;
                    var maxFpa = isClimb ? opClbMaxFpaDeg : opDesMaxFpaDeg;

                    _speedFpaIntegrator = Mathf.Clamp(
                        _speedFpaIntegrator + debugSpeedErrorKt * speedToFpaKi * dt,
                        minFpa,
                        maxFpa
                    );

                    var rawOpFpa = _speedFpaIntegrator + debugSpeedErrorKt * speedToFpaKp + clampedTrend * speedToFpaKd;
                    var clampedOpFpa = Mathf.Clamp(rawOpFpa, minFpa, maxFpa);
                    targetFpaDeg = Mathf.MoveTowards(_lastTargetFpaDeg, clampedOpFpa, opFpaRateDegPerSec * dt);
                    debugTargetVsFpm = tasMps * Mathf.Sin(targetFpaDeg * Mathf.Deg2Rad) * 60f * UnitConverterUtils.FeetPerMeter;
                    break;

                default:
                    targetFpaDeg = currFpaDeg;
                    break;
            }

            // 内环：目标 FPA + 滤波有效迎角补偿 + 阻尼比例积分（带条件抗饱和）
            var fpaError = targetFpaDeg - currFpaDeg;
            var unsatPitchDeg = targetFpaDeg + _filteredEffectiveAoA + fpaError * fpaFeedbackKp + _fpaIntegrator * fpaPitchKi;
            var isPitchSaturatedSameDir =
                (unsatPitchDeg > maxPitchUpDeg && fpaError > 0f) ||
                (unsatPitchDeg < maxPitchDownDeg && fpaError < 0f);

            if (!isPitchSaturatedSameDir)
            {
                _fpaIntegrator = Mathf.Clamp(_fpaIntegrator + fpaError * dt, -fpaMaxIntegrator, fpaMaxIntegrator);
            }

            var rawTargetPitchDeg = targetFpaDeg + _filteredEffectiveAoA + fpaError * fpaFeedbackKp + _fpaIntegrator * fpaPitchKi;
            var clampedPitchDeg = Mathf.Clamp(rawTargetPitchDeg, maxPitchDownDeg, maxPitchUpDeg);
            targetPitchDeg = Mathf.MoveTowards(_lastTargetPitchDeg, clampedPitchDeg, maxPitchRateDegPerSec * dt);

            _lastTargetFpaDeg = targetFpaDeg;
            _lastTargetPitchDeg = targetPitchDeg;

            WriteDebug(debugTargetVsFpm, debugAltErrorFt, debugSpeedErrorKt);
        }

        private static float VsToFpaDeg(float vsFpm, float tasMps)
        {
            var vsMps = vsFpm / (60f * UnitConverterUtils.FeetPerMeter);
            return Mathf.Asin(Mathf.Clamp(vsMps / tasMps, -0.5f, 0.5f)) * Mathf.Rad2Deg;
        }

        private void WriteDebug(float targetVsFpm, float altErrorFt, float speedErrorKt)
        {
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_TargetVsFpm, targetVsFpm);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_AltErrorFt, altErrorFt);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_SpeedErrorKt, speedErrorKt);
        }
    }
}
