using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.FlightControlComputer)]
    public sealed partial class FlightControlLaw : AbstractAvionicsBusClient
    {
        // Use variable in partial will mess up version control due to u# bugs.....
        private PitchLaw _pitchLaw;
        private LateralLaw _lateralLaw;

        private void Start()
        {
            _pitchLaw = GetComponentInChildren<PitchLaw>();
            _lateralLaw = GetComponentInChildren<LateralLaw>();

            _pitchLaw.InitLaw();
            _lateralLaw.InitLaw();
        }

        private void FixedUpdate()
        {
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
                return;

            var pilotInput = GetPilotInput();

            var pitchOutput = _pitchLaw.RunPitchLaw(pilotInput.x);
            _lateralLaw.RunLateralLaw(
                pilotInput.z, pilotInput.y,
                out var rollOutput, out var yawOutput
            );

            _WriteVector3(
                AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_FinalPilotInputToSacc,
                new Vector3(pitchOutput, yawOutput, rollOutput)
            );
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            _pitchLaw.ResetLaw();
            _lateralLaw.ResetLaw();
        }

        private Vector3 GetPilotInput()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged))
                return _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_AutoPilotInput);

            return _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_LocalPilotInput);
        }
    }
}