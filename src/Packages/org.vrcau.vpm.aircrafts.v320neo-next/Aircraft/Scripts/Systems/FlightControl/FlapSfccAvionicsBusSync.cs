using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class FlapSfccAvionicsBusSync : AbstractAvionicsBusClient
    {
        private const AvionicsBusIntDataIds TargetDetentIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex;

        [UdonSynced] private int _targetDetentIndex;

        private bool _isApplyingRemoteData;

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeBool(
                AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership,
                nameof(_OnHaveAircraftOwnershipChanged));
            _SubscribeInt(TargetDetentIndexId, nameof(_OnTargetDetentIndexChanged));
            _OnHaveAircraftOwnershipChanged();
        }

        public void _OnHaveAircraftOwnershipChanged()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                TakeOwnership();
            }
        }

        public void _OnTargetDetentIndexChanged()
        {
            if (_isApplyingRemoteData) return;
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership)) return;

            TakeOwnership();
            _targetDetentIndex = _ReadInt(TargetDetentIndexId);
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership)) return;

            _isApplyingRemoteData = true;
            _WriteAndNotifyInt(TargetDetentIndexId, _targetDetentIndex);
            _isApplyingRemoteData = false;
        }

        private void TakeOwnership()
        {
            if (!Utilities.IsValid(Networking.LocalPlayer)) return;

            var owner = Networking.GetOwner(gameObject);
            if (!Utilities.IsValid(owner) || !owner.isLocal)
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }
    }
}
