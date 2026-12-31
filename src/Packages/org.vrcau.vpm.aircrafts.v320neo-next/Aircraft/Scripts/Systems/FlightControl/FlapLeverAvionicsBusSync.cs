using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class FlapLeverAvionicsBusSync : AbstractAvionicsBusClient
    {
        private const AvionicsBusIntDataIds LeverIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex;

        [UdonSynced] private int _leverIndex;

        private bool _isApplyingRemoteData;

        protected override void _OnAvionicsBusPostStart()
        {
            _SubscribeInt(LeverIndexId, nameof(_OnLeverIndexChanged));
        }

        public void _OnLeverIndexChanged()
        {
            if (_isApplyingRemoteData) return;

            TakeOwnership();
            _leverIndex = _ReadInt(LeverIndexId);
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            _isApplyingRemoteData = true;
            _WriteAndNotifyInt(LeverIndexId, _leverIndex);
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
