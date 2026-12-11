using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlightRollSubLateralLaw : SubLateralLaw
    {
        public float rollRateKp = 2f;
        public float rollRateKi = 0.2f;
        public float rollRateKd = 0.09f;

        public float spiralStaticStabilityKp = 5f;
        public float bankLimitKp = 5f;

        private float _rollRateIntegrator;
        private float _rollRateLastError;

        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            // Bank Angle Protection

            // Protection Calculation are run in abs, then copy sign to output
            var pilotRollInputAbs = Mathf.Abs(pilotRollInput);
            var bank = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);

            // Bank angle limit (and spiral static stability angle) calculation
            var ias = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protectionAoA = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);

            var isOverSpeedProtection = ias > vMax + 6;
            var isAoAProtection = aoa > protectionAoA - 0.2f;

            var bankAngleLimitAbs = isOverSpeedProtection ? 40 : isAoAProtection ? 45 : 67;
            var spiralStaticStabilityBankAngleAbs = isOverSpeedProtection ? 0 : 33;

            // Calculate roll rate target
            var bankAbs = Mathf.Abs(bank);
            var protectionRollRateAbs = 0f;

            if (bankAbs > bankAngleLimitAbs)
            {
                var bankAngleLimitError = bankAbs - bankAngleLimitAbs;
                protectionRollRateAbs += bankAngleLimitError * bankLimitKp;
            }
            else if (bankAbs > spiralStaticStabilityBankAngleAbs &&
                     pilotRollInputAbs < 0.01f)
            {
                var stabilityBankError = bankAbs - spiralStaticStabilityBankAngleAbs;
                protectionRollRateAbs += stabilityBankError * spiralStaticStabilityKp;
            }

            var pilotInputWeight = Mathf.Clamp01((bankAngleLimitAbs - 1 - bankAbs) / 2);

            // Roll Rate Law, NOT IN ABS
            var protectionRollRate = CopySign(protectionRollRateAbs, bank);
            var targetRollRate =
                pilotInputWeight * (15f * pilotRollInput) +
                protectionRollRate;

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWire_Internal_TargetRollRate, -targetRollRate);

            var rollRate = -_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_RollRateInDegPerSecond);
            rollOutput = Mathf.Clamp(FlightControlLaw.RunPid(
                targetRollRate, rollRate,
                ref _rollRateIntegrator, ref _rollRateLastError,
                rollRateKp, rollRateKi, rollRateKd,
                -1, 1
            ), -1, 1);

            yawOutput = 0;
        }

        private static float CopySign(float value, float reference)
        {
            var absValue = Mathf.Abs(value);
            return reference > 0 ? absValue : -absValue;
        }
    }
}