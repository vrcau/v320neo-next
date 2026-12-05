using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlightRollSubLateralLaw : SubLateralLaw
    {
        public float rollRateKp = 0.1f;
        public float rollRateKi = 0.9f;
        public float rollRateKd = 0.1f;

        private float _rollRateIntegrator;
        private float _rollRateLastError;

        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            var rollRate = -_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_RollRateInDegPerSecond);
            var targetRollRate = 15f * pilotRollInput;

            rollOutput = Mathf.Clamp(FlightControlLaw.RunPid(
                targetRollRate, rollRate,
                ref _rollRateIntegrator, ref _rollRateLastError,
                rollRateKp, rollRateKi, rollRateKd,
                -1, 1
            ), -1, 1);

            yawOutput = 0;
        }
    }
}