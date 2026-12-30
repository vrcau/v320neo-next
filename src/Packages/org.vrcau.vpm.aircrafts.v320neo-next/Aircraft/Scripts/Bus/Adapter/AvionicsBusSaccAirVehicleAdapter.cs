using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Bus.Adapter
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.SaccAirVehicleBusAdapter)]
    public sealed class AvionicsBusSaccAirVehicleAdapter : AbstractAvionicsBusClient
    {
        // ReSharper disable once InconsistentNaming
        public SaccAirVehicle SAVControl;

        private void FixedUpdate()
        {
            _WriteBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded, SAVControl.Taxiing);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Engine_Both_ThrustLever, SAVControl.ThrottleInput);

            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                _WriteFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_IndicatedAirSpeedInMeter, SAVControl.AirSpeed);
                _WriteFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackPitch, SAVControl.AngleOfAttackPitch);
                _WriteFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackYaw, SAVControl.AngleOfAttackYaw);
            }
        }
    }
}