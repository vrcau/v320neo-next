using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlightYawLateralLaw : SubLateralLaw
    {
        public float turnCoordinationKff = 0.005f;
        public float turnCoordinationKp = 0.4f;
        public float turnCoordinationKi = 0.1f;
        public float turnCoordinationKd;

        private float _turnCoordinationIntegrator;
        private float _turnCoordinationLastError;

        protected override void LawUpdate(
            float pilotRollInput, float pilotYawInput, bool isPrimary,
            out float rollOutput, out float yawOutput)
        {
            rollOutput = 0;

            var beta = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Beta);
            var targetRollRate = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWire_Internal_TargetRollRate);
            var dynamicPressure = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frqeuent_ADIRS_ADR_1_DynamicPressure);

            var turnCoordinationForwardOutput =
                -turnCoordinationKff * targetRollRate * Mathf.Max(dynamicPressure, 1f);

            var turnCoordinationFeedbackOutput = -FlightControlLaw.RunPid(
                0, beta,
                ref _turnCoordinationIntegrator, ref _turnCoordinationLastError,
                turnCoordinationKp, turnCoordinationKi, turnCoordinationKd,
                -1, 1
            );

            yawOutput = Mathf.Clamp(
                turnCoordinationForwardOutput + turnCoordinationFeedbackOutput + pilotYawInput,
                -1, 1
            );
        }
    }
}