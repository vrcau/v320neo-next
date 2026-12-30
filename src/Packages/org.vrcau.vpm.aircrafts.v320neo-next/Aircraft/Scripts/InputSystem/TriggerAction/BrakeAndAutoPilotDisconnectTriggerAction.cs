using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;

namespace VAU.V320NeoNext.Runtime.InputSystem.TriggerAction
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.VrTriggerAction)]
    public class BrakeAndAutoPilotDisconnectTriggerAction : AbstractAvionicsBusClient
    {
        private const byte StateIdle = 0;
        private const byte StatePressPending = 1;
        private const byte StateHoldingBrake = 2;
        private const byte StateWaitSecondTap = 3;
        private const byte StateDoubleTapConsumed = 4;

        public string triggerAxisName = "Oculus_CrossPlatform_PrimaryIndexTrigger";

        [Header("VR Trigger Gesture Thresholds")]
        public float triggerPressThreshold = 0.75f;
        public float triggerReleaseThreshold = 0.35f;
        public float brakeReleaseThreshold = 0.10f;
        public float holdThresholdSeconds = 0.25f;
        public float doubleTapWindowSeconds = 0.30f;

        [Header("Desktop Keys")]
        public KeyCode brakeKey = KeyCode.B;
        public KeyCode toggleParkBrakeKey = KeyCode.N;
        public KeyCode disconnectApKey = KeyCode.None;

        [NonSerialized] private bool _isBusReady;
        [NonSerialized] private bool _vrTriggerSuppressed;
        [NonSerialized] private bool _waitReleaseAfterSuppress;
        [NonSerialized] private byte _gestureState;
        [NonSerialized] private float _stateElapsed;

        protected override void _OnAvionicsBusStart()
        {
            _isBusReady = true;
        }

        private void OnDisable()
        {
            ResetVrGestureState();
            _waitReleaseAfterSuppress = false;

            if (_isBusReady)
            {
                _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Brake_Sync_PedalInput, 0f);
            }
        }

        public void _SetVrTriggerSuppressed(bool suppressed)
        {
            _vrTriggerSuppressed = suppressed;
            if (suppressed)
            {
                ResetVrGestureState();
                _waitReleaseAfterSuppress = true;
            }
        }

        public override void PostLateUpdate()
        {
            if (!_isBusReady) return;

            var vrInput = HandleVrControllerInput();
            var desktopInput = HandleDesktopInput();

            var finalBrakeInput = Mathf.Max(vrInput, desktopInput);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Brake_Sync_PedalInput, finalBrakeInput);
        }

        #region VR Controller

        private float HandleVrControllerInput()
        {
            if (_vrTriggerSuppressed)
            {
                ResetVrGestureState();
                _waitReleaseAfterSuppress = true;
                return 0f;
            }

            var triggerInput = Input.GetAxisRaw(triggerAxisName);
            if (_waitReleaseAfterSuppress)
            {
                if (triggerInput <= triggerReleaseThreshold)
                {
                    _waitReleaseAfterSuppress = false;
                }
                else
                {
                    return 0f;
                }
            }

            var dt = Time.deltaTime;
            switch (_gestureState)
            {
                case StateIdle:
                    if (triggerInput >= triggerPressThreshold)
                    {
                        _gestureState = StatePressPending;
                        _stateElapsed = 0f;
                    }

                    return 0f;

                case StatePressPending:
                    if (triggerInput <= triggerReleaseThreshold)
                    {
                        _gestureState = StateWaitSecondTap;
                        _stateElapsed = 0f;
                        return 0f;
                    }

                    _stateElapsed += dt;
                    if (_stateElapsed >= holdThresholdSeconds)
                    {
                        _gestureState = StateHoldingBrake;
                        _stateElapsed = 0f;
                        return Mathf.Clamp01(triggerInput);
                    }

                    return 0f;

                case StateHoldingBrake:
                    if (triggerInput <= brakeReleaseThreshold)
                    {
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                        return 0f;
                    }

                    return Mathf.Clamp01(triggerInput);

                case StateWaitSecondTap:
                    if (triggerInput >= triggerPressThreshold)
                    {
                        _ToggleParkBrake();
                        _gestureState = StateDoubleTapConsumed;
                        _stateElapsed = 0f;
                        return 0f;
                    }

                    _stateElapsed += dt;
                    if (_stateElapsed >= doubleTapWindowSeconds)
                    {
                        _DisconnectAutoPilot();
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                    }

                    return 0f;

                case StateDoubleTapConsumed:
                    if (triggerInput <= triggerReleaseThreshold)
                    {
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                    }

                    return 0f;
            }

            return 0f;
        }

        private void ResetVrGestureState()
        {
            _gestureState = StateIdle;
            _stateElapsed = 0f;
        }

        #endregion

        private float HandleDesktopInput()
        {
            if (disconnectApKey != KeyCode.None && Input.GetKeyDown(disconnectApKey))
            {
                _DisconnectAutoPilot();
            }

            if (toggleParkBrakeKey != KeyCode.None && Input.GetKeyDown(toggleParkBrakeKey))
            {
                _ToggleParkBrake();
            }

            if (brakeKey != KeyCode.None && Input.GetKey(brakeKey)) return 1f;
            return 0f;
        }

        private void _DisconnectAutoPilot()
        {
            _WriteByte(
                AvionicsBusByteDataIds.V32NN_Infrequent_FCU_PendingCommand,
                Convert.ToByte(FcuCommandType.DisconnectAp));
            var nextSeq = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_CommandSequence) + 1;
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_CommandSequence, nextSeq);
        }

        private void _ToggleParkBrake()
        {
            var isParkBrakeSet = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Brake_Sync_ParkBrakeSet);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Brake_Sync_ParkBrakeSet, !isParkBrakeSet);
        }
    }
}
