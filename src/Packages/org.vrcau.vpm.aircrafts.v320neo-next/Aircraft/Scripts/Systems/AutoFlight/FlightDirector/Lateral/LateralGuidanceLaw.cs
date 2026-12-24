using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.Lateral
{
    /// <summary>
    /// 横向制导律：根据当前横向方式计算平滑后的目标坡度角（右倾为正）。
    /// Phase 1 支持 HDG / TRK；Phase 2 可在此扩展 LOC* / LOC。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class LateralGuidanceLaw : AbstractAvionicsBusClient
    {
        [Header("--- Heading / Track Gains ---")]
        public float headingToBankKp = 1.2f;
        public float maxBankAngleDeg = 25f;
        public float lowSpeedMaxBankAngleDeg = 18f;
        public float bankLimitLowTasKt = 160f;
        public float bankLimitHighTasKt = 220f;
        public float maxBankRateDegPerSec = 4.0f;

        private AutoFlightLateralMode _lastMode = AutoFlightLateralMode.None;
        private float _lastTargetBankDeg;

        public void ResetLaw(float currentRollDeg)
        {
            _lastMode = AutoFlightLateralMode.None;
            _lastTargetBankDeg = currentRollDeg;
        }

        public float ComputeTargetRoll(AutoFlightLateralMode mode, float dt)
        {
            var currentRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);

            if (mode != _lastMode)
            {
                _lastMode = mode;
                _lastTargetBankDeg = currentRollDeg;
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

                var rawTargetBank = Mathf.Clamp(angleErrorDeg * headingToBankKp, -bankLimitDeg, bankLimitDeg);
                _lastTargetBankDeg = Mathf.MoveTowards(_lastTargetBankDeg, rawTargetBank, maxBankRateDegPerSec * dt);
                return _lastTargetBankDeg;
            }

            _lastTargetBankDeg = currentRollDeg;
            return currentRollDeg;
        }
    }
}
