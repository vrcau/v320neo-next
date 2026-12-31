using System;
using UdonRadioCommunicationRedux;
using UdonSharp;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Urc
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class MultiUserUrcTxSlot : UdonSharpBehaviour
    {
        public MultiUserUrcTransmitter parentTransmitter;
        public int slotIndex;

        [UdonSynced, FieldChangeCallback(nameof(Transmitting))]
        private bool _transmitting;

        [NonSerialized] private VoiceBroadcastByChannel _channelManager;
        [NonSerialized] private int _currentChannel;
        [NonSerialized] private bool _isInitialized;
        [NonSerialized] private bool _localDesiredTransmitting;
        [NonSerialized] private bool _isPublished;
        [NonSerialized] private int _publishedPlayerId = -1;
        [NonSerialized] private int _publishedChannel;

        public bool Transmitting
        {
            get => _transmitting;
            private set
            {
                _transmitting = value;
                SyncPublishState();
                NotifyParent();
            }
        }

        public bool IsActiveForLocalView => _isPublished;

        public void _Initialize(
            MultiUserUrcTransmitter parent,
            int index,
            VoiceBroadcastByChannel channelManager,
            int channel)
        {
            parentTransmitter = parent;
            slotIndex = index;
            _channelManager = channelManager;
            _currentChannel = channel;
            _isInitialized = true;
            SyncPublishState();
        }

        public void _SetChannel(int nextChannel)
        {
            if (_isInitialized && _currentChannel == nextChannel) return;
            UnpublishIfNeeded();
            _currentChannel = nextChannel;
            if (_isInitialized)
            {
                SyncPublishState();
            }
        }

        public void _SetTransmitting(bool active)
        {
            VRCPlayerApi localPlayer = Networking.LocalPlayer;
            if (!Utilities.IsValid(localPlayer)) return;

            _localDesiredTransmitting = active;

            if (active)
            {
                if (!Networking.IsOwner(gameObject))
                {
                    Networking.SetOwner(localPlayer, gameObject);
                }
            }
            else
            {
                if (!Networking.IsOwner(gameObject))
                {
                    if (_publishedPlayerId != localPlayer.playerId) return;
                    Networking.SetOwner(localPlayer, gameObject);
                }
            }

            if (_transmitting != active)
            {
                Transmitting = active;
                RequestSerialization();
            }
        }

        private void SyncPublishState()
        {
            if (!_isInitialized || _channelManager == null) return;

            if (_transmitting)
            {
                VRCPlayerApi owner = Networking.GetOwner(gameObject);
                if (!Utilities.IsValid(owner))
                {
                    UnpublishIfNeeded();
                    return;
                }

                int ownerId = owner.playerId;
                if (_isPublished && (_publishedPlayerId != ownerId || _publishedChannel != _currentChannel))
                {
                    UnpublishIfNeeded();
                }

                if (!_isPublished)
                {
                    _channelManager.Publish(this, ownerId, _currentChannel);
                    _isPublished = true;
                    _publishedPlayerId = ownerId;
                    _publishedChannel = _currentChannel;
                }
            }
            else
            {
                UnpublishIfNeeded();
            }
        }

        private void UnpublishIfNeeded()
        {
            if (!_isPublished) return;

            if (_channelManager != null && _publishedPlayerId >= 0)
            {
                _channelManager.Unpublish(this, _publishedPlayerId, _publishedChannel);
            }

            _isPublished = false;
            _publishedPlayerId = -1;
        }

        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            if (_isPublished && (!Utilities.IsValid(player) || _publishedPlayerId != player.playerId))
            {
                UnpublishIfNeeded();
            }

            if (Utilities.IsValid(player) && player.isLocal)
            {
                if (_transmitting != _localDesiredTransmitting)
                {
                    Transmitting = _localDesiredTransmitting;
                    RequestSerialization();
                }
                else
                {
                    SyncPublishState();
                    NotifyParent();
                }
            }
            else
            {
                _localDesiredTransmitting = false;
                SyncPublishState();
                NotifyParent();
            }
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (_isPublished && Utilities.IsValid(player) && player.playerId == _publishedPlayerId)
            {
                UnpublishIfNeeded();
                NotifyParent();
            }
        }

        private void OnDisable()
        {
            UnpublishIfNeeded();
            NotifyParent();
        }

        private void OnDestroy()
        {
            UnpublishIfNeeded();
            NotifyParent();
        }

        private void NotifyParent()
        {
            if (parentTransmitter != null)
            {
                parentTransmitter._OnSlotStateChanged();
            }
        }
    }
}
