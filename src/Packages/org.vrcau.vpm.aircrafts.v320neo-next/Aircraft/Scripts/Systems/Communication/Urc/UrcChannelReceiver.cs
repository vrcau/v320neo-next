using System;
using UdonRadioCommunicationRedux;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Urc
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class UrcChannelReceiver : UdonSharpBehaviour
    {
        [NonSerialized] private VoiceBroadcastByChannel _channelManager;
        [NonSerialized] private int _channel;
        [NonSerialized] private bool _active;
        [NonSerialized] private float _gain;
        [NonSerialized] private bool _isSubscribed;
        [NonSerialized] private int _subscribedChannel;
        [NonSerialized] private float _subscribedGain;
        [NonSerialized] private bool _isChannelTransmitting;

        public int Channel => _channel;
        public bool Active => _active;
        public float Gain => _gain;
        public bool IsChannelTransmitting => _isChannelTransmitting;

        public void _Initialize(VoiceBroadcastByChannel channelManager, int initialChannel)
        {
            if (_isSubscribed && _channelManager != null)
            {
                _channelManager.UnSubscribe(this, _subscribedChannel);
                _isSubscribed = false;
                _isChannelTransmitting = false;
            }

            _channelManager = channelManager;
            _channel = initialChannel;
            ApplySubscription();
        }

        public void _SetChannel(int channel)
        {
            if (_channel == channel) return;
            _channel = channel;
            ApplySubscription();
        }

        public void _SetReceiveState(bool active, float gain)
        {
            if (_active == active && Mathf.Approximately(_gain, gain)) return;
            _active = active;
            _gain = gain;
            ApplySubscription();
        }

        public void _SetState(int channel, bool active, float gain)
        {
            if (_channel == channel && _active == active && Mathf.Approximately(_gain, gain)) return;
            _channel = channel;
            _active = active;
            _gain = gain;
            ApplySubscription();
        }

        public void ChannelTransmitting()
        {
            _isChannelTransmitting = true;
        }

        public void ChannelNotTransmitting()
        {
            _isChannelTransmitting = false;
        }

        private void ApplySubscription()
        {
            bool shouldSubscribe = _channelManager != null && _active && _gain > 0f;

            if (!shouldSubscribe)
            {
                if (_isSubscribed && _channelManager != null)
                {
                    _channelManager.UnSubscribe(this, _subscribedChannel);
                }
                _isSubscribed = false;
                _isChannelTransmitting = false;
                return;
            }

            if (_isSubscribed && _subscribedChannel != _channel)
            {
                _channelManager.UnSubscribe(this, _subscribedChannel);
                _isSubscribed = false;
                _isChannelTransmitting = false;
            }

            if (!_isSubscribed || !Mathf.Approximately(_subscribedGain, _gain))
            {
                _channelManager.Subscribe(this, _channel, _gain);
                _isSubscribed = true;
                _subscribedChannel = _channel;
                _subscribedGain = _gain;
            }
        }

        private void OnDisable()
        {
            if (_isSubscribed && _channelManager != null)
            {
                _channelManager.UnSubscribe(this, _subscribedChannel);
            }
            _isSubscribed = false;
            _isChannelTransmitting = false;
        }

        private void OnDestroy()
        {
            if (_isSubscribed && _channelManager != null)
            {
                _channelManager.UnSubscribe(this, _subscribedChannel);
            }
            _isSubscribed = false;
            _isChannelTransmitting = false;
        }
    }
}
