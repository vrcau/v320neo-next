using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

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
        [NonSerialized] private bool _hasGroundedState;
        [NonSerialized] private bool _wasGrounded;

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
            var isGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var releaseThreshold = isGrounded
                ? Mathf.Min(triggerReleaseThreshold, brakeReleaseThreshold)
                : triggerReleaseThreshold;

            if (_waitReleaseAfterSuppress)
            {
                if (triggerInput <= releaseThreshold)
                {
                    _waitReleaseAfterSuppress = false;
                }
                else
                {
                    return 0f;
                }
            }

            HandleGroundedModeTransition(isGrounded);

            var dt = Time.deltaTime;
            if (isGrounded)
            {
                return HandleGroundVrInput(triggerInput, dt);
            }

            return HandleAirVrInput(triggerInput, dt);
        }

        private void HandleGroundedModeTransition(bool isGrounded)
        {
            if (_hasGroundedState && _wasGrounded != isGrounded)
            {
                if (isGrounded)
                {
                    // Air -> Ground
                    if (_gestureState == StatePressPending || _gestureState == StateWaitSecondTap)
                    {
                        _DisconnectAutoPilot();
                    }
                }
                else
                {
                    // Ground -> Air
                    if (_gestureState == StatePressPending)
                    {
                        _gestureState = StateHoldingBrake;
                        _stateElapsed = 0f;
                    }
                    else if (_gestureState == StateWaitSecondTap)
                    {
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                    }
                }
            }

            _wasGrounded = isGrounded;
            _hasGroundedState = true;
        }

        private float HandleGroundVrInput(float triggerInput, float dt)
        {
            switch (_gestureState)
            {
                case StateIdle:
                    if (triggerInput >= triggerPressThreshold)
                    {
                        _DisconnectAutoPilot();
                        _gestureState = StatePressPending;
                        _stateElapsed = 0f;
                    }

                    break;

                case StatePressPending:
                    if (triggerInput <= triggerReleaseThreshold)
                    {
                        _gestureState = StateWaitSecondTap;
                        _stateElapsed = 0f;
                    }
                    else
                    {
                        _stateElapsed += dt;
                        if (_stateElapsed >= holdThresholdSeconds)
                        {
                            _gestureState = StateHoldingBrake;
                            _stateElapsed = 0f;
                        }
                    }

                    break;

                case StateHoldingBrake:
                    if (triggerInput <= brakeReleaseThreshold)
                    {
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                    }

                    break;

                case StateWaitSecondTap:
                    if (triggerInput >= triggerPressThreshold)
                    {
                        _ToggleParkBrake();
                        _gestureState = StateDoubleTapConsumed;
                        _stateElapsed = 0f;
                    }
                    else
                    {
                        _stateElapsed += dt;
                        if (_stateElapsed >= doubleTapWindowSeconds)
                        {
                            _gestureState = StateIdle;
                            _stateElapsed = 0f;
                        }
                    }

                    break;

                case StateDoubleTapConsumed:
                    if (triggerInput <= triggerReleaseThreshold)
                    {
                        _gestureState = StateIdle;
                        _stateElapsed = 0f;
                    }

                    break;
            }

            return triggerInput > brakeReleaseThreshold ? Mathf.Clamp01(triggerInput) : 0f;
        }

        private float HandleAirVrInput(float triggerInput, float dt)
        {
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
            _hasGroundedState = false;
            _wasGrounded = false;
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
            _PublishOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_AutoFlight_DisconnectAp);
        }

        private void _ToggleParkBrake()
        {
            var isParkBrakeSet = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Brake_Sync_ParkBrakeSet);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Brake_Sync_ParkBrakeSet, !isParkBrakeSet);
        }
    }
}
