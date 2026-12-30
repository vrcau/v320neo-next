using UdonSharp;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace VAU.V320NeoNext.Runtime.Bus
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public sealed class AvionicsBusOwnerEventRelay : AbstractAvionicsBusClient
    {
        protected override void _OnAvionicsBusInitialize()
        {
            _avionicsBus._RegisterOwnerEventRelay(this);
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeBool(
                AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership,
                nameof(_OnHaveAircraftOwnershipChanged));
            _OnHaveAircraftOwnershipChanged();
        }

        public void _OnHaveAircraftOwnershipChanged()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                TakeOwnership();
            }
        }

        public void _RouteOwnerEvent(int id)
        {
            if (id < 0 || id >= (int)AvionicsBusOwnerEventIds.Count) return;

            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                _avionicsBus._NotifyOwnerEvent(id);
                return;
            }

            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(_ReceiveOwnerEvent), id);
        }

        [NetworkCallable(30)]
        public void _ReceiveOwnerEvent(int id)
        {
            if (_avionicsBus == null) return;
            if (id < 0 || id >= (int)AvionicsBusOwnerEventIds.Count) return;
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership)) return;

            _avionicsBus._NotifyOwnerEvent(id);
        }

        private void TakeOwnership()
        {
            if (Networking.LocalPlayer == null) return;
            if (!Networking.IsOwner(gameObject))
            {
                Networking.SetOwner(Networking.LocalPlayer, gameObject);
            }
        }
    }
}
