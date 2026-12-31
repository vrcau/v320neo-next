using System;
using UdonRadioCommunicationRedux;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Urc
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class MultiUserUrcTransmitter : UdonSharpBehaviour
    {
        public VoiceBroadcastByChannel channelManager;
        public MultiUserUrcTxSlot[] slots;
        public GameObject interferenceHostGo;
        public UrcChannelProbeReceiver probeReceiver;
        public bool enableInterferenceAudio = true;

        [NonSerialized] private int _channel;
        [NonSerialized] private bool _isInitialized;
        [NonSerialized] private int _activeTransmitterCount;
        [NonSerialized] private bool _isInterferenceRegistered;
        [NonSerialized] private int _interferenceRegisteredChannel;

        public int Channel => _channel;
        public int ActiveTransmitterCount => _activeTransmitterCount;
        public bool IsInterfering => _activeTransmitterCount >= 2;

        public void _Initialize(VoiceBroadcastByChannel cm, int initialChannel)
        {
            UnregisterInterferenceIfNeeded();

            channelManager = cm;
            _channel = initialChannel;
            _isInitialized = true;

            if (interferenceHostGo != null)
            {
                interferenceHostGo.SetActive(false);
            }

            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null)
                    {
                        slots[i]._Initialize(this, i, cm, initialChannel);
                    }
                }
            }

            RecomputeActiveState();
        }

        public void _SetChannel(int nextChannel)
        {
            if (!_isInitialized)
            {
                _channel = nextChannel;
                return;
            }

            if (_channel == nextChannel) return;

            UnregisterInterferenceIfNeeded();
            _channel = nextChannel;

            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null)
                    {
                        slots[i]._SetChannel(nextChannel);
                    }
                }
            }

            RecomputeActiveState();
        }

        public void _SetSlotTransmitting(int slotIndex, bool active)
        {
            if (slots == null || slotIndex < 0 || slotIndex >= slots.Length) return;
            if (slots[slotIndex] != null)
            {
                slots[slotIndex]._SetTransmitting(active);
            }
        }

        public void _ReleaseAllLocalSlots()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i]._SetTransmitting(false);
                }
            }
        }

        public void _OnSlotStateChanged()
        {
            RecomputeActiveState();
        }

        private void RecomputeActiveState()
        {
            int count = 0;
            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].IsActiveForLocalView)
                    {
                        count++;
                    }
                }
            }

            _activeTransmitterCount = count;

            bool shouldInterfere = enableInterferenceAudio
                                   && _activeTransmitterCount >= 2
                                   && channelManager != null
                                   && interferenceHostGo != null;

            if (shouldInterfere)
            {
                if (_isInterferenceRegistered && _interferenceRegisteredChannel != _channel)
                {
                    UnregisterInterferenceIfNeeded();
                }

                if (!_isInterferenceRegistered)
                {
                    channelManager.AddLocalObject(_channel, interferenceHostGo);
                    _isInterferenceRegistered = true;
                    _interferenceRegisteredChannel = _channel;
                    if (probeReceiver != null)
                    {
                        probeReceiver._PulseChannel(channelManager, _channel);
                    }
                }
            }
            else
            {
                UnregisterInterferenceIfNeeded();
            }
        }

        private void UnregisterInterferenceIfNeeded()
        {
            if (_isInterferenceRegistered)
            {
                if (channelManager != null && interferenceHostGo != null)
                {
                    channelManager.RemoveLocalObject(_interferenceRegisteredChannel, interferenceHostGo);
                }
                _isInterferenceRegistered = false;
            }

            if (interferenceHostGo != null && interferenceHostGo.activeSelf)
            {
                interferenceHostGo.SetActive(false);
            }
        }

        private void OnDisable()
        {
            UnregisterInterferenceIfNeeded();
        }

        private void OnDestroy()
        {
            UnregisterInterferenceIfNeeded();
        }
    }
}
