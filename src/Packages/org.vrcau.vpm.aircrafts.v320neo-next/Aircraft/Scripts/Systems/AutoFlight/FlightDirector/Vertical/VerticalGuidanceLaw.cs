using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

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
        public float altStarDecelG = 0.14f;
        public float altStarMaxAccelG = 0.25f;
        public float altStarMinSlopeKp = 10.0f;
        public float altStarMaxVsFpm = 4500f;

        [Header("--- OP CLB / OP DES (Pitch-for-Speed) ---")]
        public float speedToFpaKp = 0.45f;
        public float speedToFpaKi = 0.05f;
        public float speedToFpaKd = 0.15f;
        public float opClbMinFpaDeg = 0.5f;
        public float opClbMaxFpaDeg = 14.0f;
        public float opDesMinFpaDeg = -10.0f;
        public float opDesMaxFpaDeg = -0.5f;
        public float opFpaRateDegPerSec = 2.0f;

        [Header("--- Takeoff / Go-Around (SRS) ---")]
        public float srsSpeedToFpaKp = 0.50f;
        public float srsSpeedToFpaKi = 0.06f;
        public float srsSpeedToFpaKd = 0.18f;
        public float srsMinVsFpm = 120f;
        public float srsMaxFpaDeg = 16.0f;
        public float srsMaxPitchUpDeg = 18.0f;
        public float srsMinPitchDeg = 2.0f;
        public float srsInitialPitchDeg = 15.0f;
        public float srsFpaRateDegPerSec = 2.5f;

        [Header("--- ILS Glide Slope (G/S* / G/S / LAND) ---")]
        public float gsCaptureTimeConstantSec = 10.0f;
        public float gsTrackTimeConstantSec = 8.0f;
        public float gsFpaKi = 0.08f;
        public float gsMaxIntegratorDeg = 1.5f;
        public float gsMinFpaDeg = -6.0f;
        public float gsMaxFpaDeg = 0.0f;
        public float gsFpaRateDegPerSec = 1.5f;
        public float minGsDistanceM = 1000f;
        public float maxGsDistanceM = 18000f;

        [Header("--- Autoland Flare & Roll Out ---")]
        public float flareTimeConstantSec = 4.5f;
        public float flareTouchdownSinkFpm = 150f;
        public float flareBiasSinkFpm = 90f;
        public float flareMaxPitchUpDeg = 9.5f;
        public float flareMinPitchDeg = -2.0f;
        public float flareFpaRateDegPerSec = 2.5f;
        public float flareMaxPitchRateDegPerSec = 3.5f;
        public float rollOutTargetPitchDeg = 0f;
        public float rollOutNoseDownRateDegPerSec = 1.8f;

        private AutoFlightVerticalMode _lastMode = AutoFlightVerticalMode.None;
        private float _smoothedTargetVsFpm;
        private float _fpaIntegrator;
        private float _speedFpaIntegrator;
        private float _gsFpaIntegrator;
        private float _lastTargetPitchDeg;
        private float _lastTargetFpaDeg;
        private float _filteredEffectiveAoA;
        private float _altStarEntrySign;
        private float _altStarEntryCapVsFpm;
        private float _flareEntrySinkFpm;

        public void ResetLaw(float currentPitchDeg, float currentFpaDeg, float currentVsFpm)
        {
            _lastMode = AutoFlightVerticalMode.None;
            _smoothedTargetVsFpm = currentVsFpm;
            _fpaIntegrator = 0f;
            _speedFpaIntegrator = currentFpaDeg;
            _gsFpaIntegrator = 0f;
            _lastTargetPitchDeg = currentPitchDeg;
            _lastTargetFpaDeg = currentFpaDeg;
            _filteredEffectiveAoA = currentPitchDeg - currentFpaDeg;
            _altStarEntrySign = 0f;
            _altStarEntryCapVsFpm = altStarMaxVsFpm;
            _flareEntrySinkFpm = 700f;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM, 0f);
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

            // 模式切换无冲击初始化（Bumpless Transfer）；G/S* -> G/S -> LAND 保持积分连续
            if (mode != _lastMode)
            {
                var wasGsFamily = IsGsFamily(_lastMode);
                var isGsFamily = IsGsFamily(mode);
                _lastMode = mode;

                if (mode == AutoFlightVerticalMode.AltStar)
                {
                    _altStarEntrySign = currVsFpm >= 0f ? 1f : -1f;
                    _altStarEntryCapVsFpm = Mathf.Max(Mathf.Abs(currVsFpm), altHoldMaxVsFpm);
                }
                else
                {
                    _altStarEntrySign = 0f;
                    _altStarEntryCapVsFpm = altStarMaxVsFpm;
                }

                if (mode == AutoFlightVerticalMode.Flare)
                {
                    _flareEntrySinkFpm = Mathf.Clamp(-currVsFpm, flareTouchdownSinkFpm, 1200f);
                    _smoothedTargetVsFpm = currVsFpm;
                }

                if (!(wasGsFamily && isGsFamily))
                {
                    _smoothedTargetVsFpm = currVsFpm;
                    _fpaIntegrator = 0f;
                    _speedFpaIntegrator = currFpaDeg;
                    _gsFpaIntegrator = 0f;
                    _lastTargetPitchDeg = currPitchDeg;
                    _lastTargetFpaDeg = currFpaDeg;
                    _filteredEffectiveAoA = currPitchDeg - currFpaDeg;
                }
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
                _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM, 0f);
                return;
            }

            var debugTargetVsFpm = currVsFpm;
            var debugAltErrorFt = 0f;
            var debugSpeedErrorKt = 0f;
            var debugGsVertErrM = 0f;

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
                    var absAltErrFt = Mathf.Abs(debugAltErrorFt);
                    var decelFtPerSec2 = Mathf.Max(altStarDecelG, 0.04f) * GravityMps2 * UnitConverterUtils.FeetPerMeter;
                    var tauSec = 60f / Mathf.Max(altStarMinSlopeKp, 1f);
                    var kneeAltFt = decelFtPerSec2 * tauSec * tauSec;

                    float chosenVsFpm;
                    if (absAltErrFt <= kneeAltFt)
                    {
                        chosenVsFpm = debugAltErrorFt * altStarMinSlopeKp;
                    }
                    else
                    {
                        var vsFps = Mathf.Sqrt(Mathf.Max(
                            0f,
                            2f * decelFtPerSec2 * absAltErrFt - decelFtPerSec2 * decelFtPerSec2 * tauSec * tauSec
                        ));
                        chosenVsFpm = Mathf.Sign(debugAltErrorFt) * vsFps * 60f;
                    }

                    // 避免因 altCaptureResponseTimeSec 提前量导致刚进入 ALT* 时短暂反向加速垂直速率
                    if (_altStarEntrySign != 0f &&
                        chosenVsFpm * _altStarEntrySign > 0f &&
                        Mathf.Abs(chosenVsFpm) > _altStarEntryCapVsFpm)
                    {
                        chosenVsFpm = _altStarEntrySign * _altStarEntryCapVsFpm;
                    }

                    chosenVsFpm = Mathf.Clamp(chosenVsFpm, -altStarMaxVsFpm, altStarMaxVsFpm);

                    var altStarMaxVsRate = altStarMaxAccelG * GravityMps2 * UnitConverterUtils.FeetPerMeter * 60f;
                    _smoothedTargetVsFpm = Mathf.MoveTowards(_smoothedTargetVsFpm, chosenVsFpm, altStarMaxVsRate * dt);
                    targetFpaDeg = VsToFpaDeg(_smoothedTargetVsFpm, tasMps);
                    debugTargetVsFpm = _smoothedTargetVsFpm;
                    break;

                case AutoFlightVerticalMode.OpClb:
                case AutoFlightVerticalMode.OpDes:
                    var isClimb = mode == AutoFlightVerticalMode.OpClb;
                    var hasValidVlsOp = vls > 90f && vls < 300f;
                    var hasValidVmaxOp = vMax > 120f && vMax < 450f;
                    var minSafeSpeed = hasValidVlsOp ? vls + 5f : 120f;
                    var maxSafeSpeed = hasValidVmaxOp ? vMax - 4f : 320f;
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

                case AutoFlightVerticalMode.Srs:
                    var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
                    var srsTargetSpd = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt);
                    var minSrsFpaDeg = Mathf.Clamp(VsToFpaDeg(srsMinVsFpm, tasMps), 0.5f, srsMaxFpaDeg);

                    if (grounded)
                    {
                        targetFpaDeg = Mathf.Clamp(srsInitialPitchDeg - _filteredEffectiveAoA, minSrsFpaDeg, srsMaxFpaDeg);
                        targetPitchDeg = srsInitialPitchDeg;
                        _speedFpaIntegrator = targetFpaDeg;
                        _fpaIntegrator = 0f;
                        _lastTargetFpaDeg = targetFpaDeg;
                        _lastTargetPitchDeg = targetPitchDeg;
                        WriteDebug(0f, 0f, 0f);
                        _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM, 0f);
                        return;
                    }

                    var hasValidVlsSrs = vls > 90f && vls < 300f;
                    var hasValidVmaxSrs = vMax > 120f && vMax < 450f;
                    var safeSrsTarget = srsTargetSpd > 80f ? srsTargetSpd : 155f;
                    if (hasValidVlsSrs) safeSrsTarget = Mathf.Max(safeSrsTarget, vls + 5f);
                    if (hasValidVmaxSrs) safeSrsTarget = Mathf.Min(safeSrsTarget, vMax - 5f);

                    debugSpeedErrorKt = currIasKt - safeSrsTarget;
                    var clampedSrsTrend = Mathf.Clamp(currIasTrend10s, -30f, 30f);

                    var unsatSrsFpa = _speedFpaIntegrator + debugSpeedErrorKt * srsSpeedToFpaKp + clampedSrsTrend * srsSpeedToFpaKd;
                    var isSrsSatSameDir =
                        (unsatSrsFpa > srsMaxFpaDeg && debugSpeedErrorKt > 0f) ||
                        (unsatSrsFpa < minSrsFpaDeg && debugSpeedErrorKt < 0f);
                    if (!isSrsSatSameDir)
                    {
                        _speedFpaIntegrator = Mathf.Clamp(
                            _speedFpaIntegrator + debugSpeedErrorKt * srsSpeedToFpaKi * dt,
                            minSrsFpaDeg,
                            srsMaxFpaDeg
                        );
                    }

                    var rawSrsFpa = _speedFpaIntegrator + debugSpeedErrorKt * srsSpeedToFpaKp + clampedSrsTrend * srsSpeedToFpaKd;
                    var clampedSrsFpa = Mathf.Clamp(rawSrsFpa, minSrsFpaDeg, srsMaxFpaDeg);
                    targetFpaDeg = Mathf.MoveTowards(_lastTargetFpaDeg, clampedSrsFpa, srsFpaRateDegPerSec * dt);
                    debugTargetVsFpm = tasMps * Mathf.Sin(targetFpaDeg * Mathf.Deg2Rad) * 60f * UnitConverterUtils.FeetPerMeter;
                    break;

                case AutoFlightVerticalMode.GsStar:
                case AutoFlightVerticalMode.Gs:
                case AutoFlightVerticalMode.Land:
                    var nominalGsAngleDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_GlideSlopeAngleDeg);
                    if (nominalGsAngleDeg < 0.5f) nominalGsAngleDeg = RadioNavMath.GlideSlopeDefaultAngleDeg;
                    var gsDevDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg);
                    var dmeNm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm);
                    var mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
                    var radioAltFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
                    var gsKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt);

                    var dmeValid = (mmrFlags & (byte)MmrStatusFlags.DmeValid) != 0;
                    float gsDistM;
                    if (dmeValid && dmeNm > 0.1f)
                    {
                        gsDistM = dmeNm * RadioNavMath.MetersPerNauticalMile;
                    }
                    else
                    {
                        var raMeters = Mathf.Max(radioAltFt / UnitConverterUtils.FeetPerMeter, 30f);
                        gsDistM = raMeters / Mathf.Max(Mathf.Tan(nominalGsAngleDeg * Mathf.Deg2Rad), 0.02f);
                    }
                    gsDistM = Mathf.Clamp(gsDistM, minGsDistanceM, maxGsDistanceM);

                    // Fly-Up 为正：飞机在下滑道下方 -> 正 vertErrM -> 正修正量（抬高 FPA）
                    debugGsVertErrM = gsDistM * Mathf.Sin(gsDevDeg * Mathf.Deg2Rad);
                    var gsMps = Mathf.Max(gsKt / UnitConverterUtils.MetersPerSecondToKnots, 35f);
                    var tau = mode == AutoFlightVerticalMode.GsStar ? gsCaptureTimeConstantSec : gsTrackTimeConstantSec;
                    var deltaVsMps = debugGsVertErrM / Mathf.Max(tau, 2.0f);
                    var deltaFpaDeg = Mathf.Asin(Mathf.Clamp(deltaVsMps / gsMps, -0.15f, 0.15f)) * Mathf.Rad2Deg;

                    var unsatGsFpa = -nominalGsAngleDeg + deltaFpaDeg + _gsFpaIntegrator;
                    var isGsSatSameDir =
                        (unsatGsFpa > gsMaxFpaDeg && gsDevDeg > 0f) ||
                        (unsatGsFpa < gsMinFpaDeg && gsDevDeg < 0f);
                    if (!isGsSatSameDir)
                    {
                        _gsFpaIntegrator = Mathf.Clamp(
                            _gsFpaIntegrator + gsDevDeg * gsFpaKi * dt,
                            -gsMaxIntegratorDeg,
                            gsMaxIntegratorDeg
                        );
                    }

                    var rawGsFpa = -nominalGsAngleDeg + deltaFpaDeg + _gsFpaIntegrator;
                    var clampedGsFpa = Mathf.Clamp(rawGsFpa, gsMinFpaDeg, gsMaxFpaDeg);
                    targetFpaDeg = Mathf.MoveTowards(_lastTargetFpaDeg, clampedGsFpa, gsFpaRateDegPerSec * dt);
                    debugTargetVsFpm = gsMps * Mathf.Sin(targetFpaDeg * Mathf.Deg2Rad) * 60f * UnitConverterUtils.FeetPerMeter;
                    break;

                case AutoFlightVerticalMode.Flare:
                    var flareRaFt = Mathf.Max(0f, _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude));
                    var flareGsKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt);
                    var flareGsMps = Mathf.Max(flareGsKt / UnitConverterUtils.MetersPerSecondToKnots, 35f);
                    var rawSinkFpm = (flareRaFt / Mathf.Max(flareTimeConstantSec, 1.5f)) * 60f + flareBiasSinkFpm;
                    var targetSinkFpm = Mathf.Clamp(rawSinkFpm, flareTouchdownSinkFpm, _flareEntrySinkFpm);
                    var desiredVsFpm = -targetSinkFpm;
                    _smoothedTargetVsFpm = Mathf.MoveTowards(_smoothedTargetVsFpm, desiredVsFpm, maxVsRateFpmPerSec * dt);
                    var rawFlareFpa = VsToFpaDeg(_smoothedTargetVsFpm, flareGsMps);
                    targetFpaDeg = Mathf.MoveTowards(_lastTargetFpaDeg, rawFlareFpa, flareFpaRateDegPerSec * dt);
                    debugTargetVsFpm = _smoothedTargetVsFpm;
                    break;

                case AutoFlightVerticalMode.RollOut:
                    targetPitchDeg = Mathf.MoveTowards(_lastTargetPitchDeg, rollOutTargetPitchDeg, rollOutNoseDownRateDegPerSec * dt);
                    targetFpaDeg = 0f;
                    _lastTargetPitchDeg = targetPitchDeg;
                    _lastTargetFpaDeg = 0f;
                    WriteDebug(0f, 0f, 0f);
                    _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM, 0f);
                    return;

                default:
                    targetFpaDeg = currFpaDeg;
                    break;
            }

            // 内环：目标 FPA + 滤波有效迎角补偿 + 阻尼比例积分（带条件抗饱和）
            float activeMaxPitchUp;
            float activeMinPitch;
            float activePitchRate;
            if (mode == AutoFlightVerticalMode.Srs)
            {
                activeMaxPitchUp = srsMaxPitchUpDeg;
                activeMinPitch = srsMinPitchDeg;
                activePitchRate = maxPitchRateDegPerSec;
            }
            else if (mode == AutoFlightVerticalMode.Flare)
            {
                activeMaxPitchUp = flareMaxPitchUpDeg;
                activeMinPitch = flareMinPitchDeg;
                activePitchRate = flareMaxPitchRateDegPerSec;
            }
            else
            {
                activeMaxPitchUp = maxPitchUpDeg;
                activeMinPitch = maxPitchDownDeg;
                activePitchRate = maxPitchRateDegPerSec;
            }

            var fpaError = targetFpaDeg - currFpaDeg;
            var unsatPitchDeg = targetFpaDeg + _filteredEffectiveAoA + fpaError * fpaFeedbackKp + _fpaIntegrator * fpaPitchKi;
            var isPitchSaturatedSameDir =
                (unsatPitchDeg > activeMaxPitchUp && fpaError > 0f) ||
                (unsatPitchDeg < activeMinPitch && fpaError < 0f);

            if (!isPitchSaturatedSameDir)
            {
                _fpaIntegrator = Mathf.Clamp(_fpaIntegrator + fpaError * dt, -fpaMaxIntegrator, fpaMaxIntegrator);
            }

            var rawTargetPitchDeg = targetFpaDeg + _filteredEffectiveAoA + fpaError * fpaFeedbackKp + _fpaIntegrator * fpaPitchKi;
            var clampedPitchDeg = Mathf.Clamp(rawTargetPitchDeg, activeMinPitch, activeMaxPitchUp);
            targetPitchDeg = Mathf.MoveTowards(_lastTargetPitchDeg, clampedPitchDeg, activePitchRate * dt);

            _lastTargetFpaDeg = targetFpaDeg;
            _lastTargetPitchDeg = targetPitchDeg;

            WriteDebug(debugTargetVsFpm, debugAltErrorFt, debugSpeedErrorKt);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM, debugGsVertErrM);
        }

        private static bool IsGsFamily(AutoFlightVerticalMode mode)
        {
            return mode == AutoFlightVerticalMode.GsStar ||
                   mode == AutoFlightVerticalMode.Gs ||
                   mode == AutoFlightVerticalMode.Land ||
                   mode == AutoFlightVerticalMode.Flare;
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
