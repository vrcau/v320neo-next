using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.Serialization;
using VAU.V320NeoNext.Runtime.InputSystem.TriggerAction;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR
{
    /// <summary>
    /// VR cockpit interaction driver using near-origin proxy raycasts on CockpitControlRegistry.
    /// Supports CAPT (RightOnly), FO (LeftOnly), and Observer (BothHands) seat hand modes,
    /// wrist twist rotation for rotary controls, push/pull gestures, lever drag, and TriggerAction mutual exclusion.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.VrCockpitInteractor)]
    public sealed class VrCockpitInteractor : UdonSharpBehaviour
    {
        private const int HandLeft = 0;
        private const int HandRight = 1;

        private const byte GestureNone = 0;
        private const byte GesturePending = 1;
        private const byte GestureRotating = 2;
        private const byte GestureDraggingAxis = 3;
        private const byte GestureHoldButton = 4;
        private const byte GestureCompleted = 5;

        private const string LeftIndexAxis = "Oculus_CrossPlatform_PrimaryIndexTrigger";
        private const string RightIndexAxis = "Oculus_CrossPlatform_SecondaryIndexTrigger";
        private const string LeftGripAxis = "Oculus_CrossPlatform_PrimaryHandTrigger";
        private const string RightGripAxis = "Oculus_CrossPlatform_SecondaryHandTrigger";

        [Header("Shared References")]
        public CockpitControlRegistry registry;
        public Transform cockpitInteractionRoot;
        public CockpitHighlightController highlightControllerLeft;
        public CockpitHighlightController highlightControllerRight;
        public VrInteractionFeedbackController feedbackController;

        [Header("TriggerAction Conflict Suppression")]
        [FormerlySerializedAs("brakeTriggerAction")]
        public BrakeAndAutoPilotDisconnectTriggerAction brakeAndApTriggerAction;
        public ReverserAndAutoThrustSpeedTriggerAction reverserTriggerAction;

        [Header("Raycast & Calibration")]
        public float maxInteractDistance = 2.0f;
        public float sphereFallbackRadius = 0.008f;
        [Tooltip("Visual/ray origin offset in trigger-aligned local space (+X right, +Y up toward thumb, +Z forward toward trigger).")]
        public Vector3 leftRayPositionOffset = new Vector3(0f, 0.01f, 0.055f);
        [Tooltip("Rotation offset from VRChat TrackingData hand frame to trigger-forward frame (matches Sacc VRChat hand convention).")]
        public Vector3 leftRayEulerOffset = new Vector3(0f, 60f, 90f);
        public Vector3 rightRayPositionOffset = new Vector3(0f, 0.01f, 0.055f);
        public Vector3 rightRayEulerOffset = new Vector3(0f, 60f, 90f);
        [Tooltip("Raycast starts this far behind the trigger visual origin along -rayDir so close-up poking never clips past controls.")]
        public float raycastBackoffDistance = 0.04f;
        [Tooltip("Laser length shown in open air when calibration preview is active.")]
        public float calibrationPreviewLength = 1.0f;
        public float raySmoothMinRate = 12f;
        public float raySmoothMaxRate = 45f;

        [Header("Trigger & Grip Thresholds")]
        public float gripSuppressThreshold = 0.50f;
        public float aimLockTriggerThreshold = 0.20f;
        public float pressTriggerThreshold = 0.65f;
        public float releaseTriggerThreshold = 0.35f;
        public float fullReleaseThreshold = 0.10f;

        [Header("Wrist Rotation & Movement Thresholds")]
        public float twistEngageDegrees = 10f;
        public float twistStepDegrees = 15f;
        public float mediumTwistDegPerSec = 130f;
        public float mediumTwistMultiplier = 5f;
        public float fastTwistDegPerSec = 220f;
        public float fastTwistMultiplier = 10f;
        public float twistHoldTriggerThreshold = 0.55f;
        public float twistReleaseSlopePerSec = 4.0f;
        public float twistSmoothMinRate = 18f;
        public float twistSmoothMaxRate = 55f;
        public float twistVelAttackTau = 0.10f;
        public float twistVelReleaseTau = 0.025f;
        public int twistAccelMinSteps = 2;
        public float twistIdleVelDegPerSec = 6f;
        public float twistIdleRecenterDelay = 0.20f;
        public float twistIdleRecenterRate = 6f;
        public float pushPullThresholdMeters = 0.035f;
        public float guardClosePullMeters = 0.04f;
        public float leverDragSensitivity = 4.0f;
        public float leverDetentDistanceMeters = 0.035f;

        [Header("Haptics")]
        public float hoverHapticDuration = 0.015f;
        public float hoverHapticAmplitude = 0.10f;
        public float hoverHapticFrequency = 80f;
        public float clickHapticDuration = 0.025f;
        public float clickHapticAmplitude = 0.30f;
        public float clickHapticFrequency = 120f;
        public float detentHapticDuration = 0.040f;
        public float detentHapticAmplitude = 0.50f;
        public float detentHapticFrequency = 90f;

        [Header("Activation & Suppression")]
        public bool interactionSuppressed;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private VRCPlayerApi _localPlayer;
        [NonSerialized] private bool _isSeatedVr;
        [NonSerialized] private byte _activeHandMode = CockpitVrHandModes.None;

        [NonSerialized] private int[] _hoveredIndex;
        [NonSerialized] private int[] _aimLockedIndex;
        [NonSerialized] private int[] _lockedIndex;
        [NonSerialized] private byte[] _gestureState;
        [NonSerialized] private bool[] _triggerDown;
        [NonSerialized] private bool[] _triggerPressedBeforeHover;
        [NonSerialized] private bool[] _triggerSuppressLatched;
        [NonSerialized] private bool[] _hasSmoothRay;
        [NonSerialized] private Vector3[] _smoothedOriginLocal;
        [NonSerialized] private Vector3[] _smoothedDirLocal;
        [NonSerialized] private Vector3[] _lockOriginLocal;
        [NonSerialized] private Vector3[] _lockRayDirLocal;
        [NonSerialized] private Vector3[] _prevHandPosLocal;
        [NonSerialized] private Quaternion[] _prevHandRotLocal;
        [NonSerialized] private float[] _twistAccumDeg;
        [NonSerialized] private float[] _dragAccum;
        [NonSerialized] private float[] _prevTriggerValue;
        [NonSerialized] private float[] _rawTwistAngleDeg;
        [NonSerialized] private float[] _filteredTwistAngleDeg;
        [NonSerialized] private float[] _filteredTwistVelDegPerSec;
        [NonSerialized] private float[] _twistIdleTime;
        [NonSerialized] private int[] _twistStepDir;
        [NonSerialized] private int[] _twistConsecutiveSteps;
        [NonSerialized] private int[] _twistMultTier;
        [NonSerialized] private bool[] _twistReleaseFrozen;
        [NonSerialized] private string[] _lastHudValue;
        [NonSerialized] private string[] _activeGestureHint;
        [NonSerialized] private bool[] _lastSuppressedTriggerAction;
        [NonSerialized] private bool _forceShowCalibrationRay;
        [NonSerialized] private Vector3 _defaultLeftPosOffset;
        [NonSerialized] private Vector3 _defaultLeftEulerOffset;
        [NonSerialized] private Vector3 _defaultRightPosOffset;
        [NonSerialized] private Vector3 _defaultRightEulerOffset;

        private void Start()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _localPlayer = Networking.LocalPlayer;

            _hoveredIndex = new int[2] { -1, -1 };
            _aimLockedIndex = new int[2] { -1, -1 };
            _lockedIndex = new int[2] { -1, -1 };
            _gestureState = new byte[2];
            _triggerDown = new bool[2];
            _triggerPressedBeforeHover = new bool[2];
            _triggerSuppressLatched = new bool[2];
            _hasSmoothRay = new bool[2];
            _smoothedOriginLocal = new Vector3[2];
            _smoothedDirLocal = new Vector3[2];
            _lockOriginLocal = new Vector3[2];
            _lockRayDirLocal = new Vector3[2];
            _prevHandPosLocal = new Vector3[2];
            _prevHandRotLocal = new Quaternion[2];
            _twistAccumDeg = new float[2];
            _dragAccum = new float[2];
            _prevTriggerValue = new float[2];
            _rawTwistAngleDeg = new float[2];
            _filteredTwistAngleDeg = new float[2];
            _filteredTwistVelDegPerSec = new float[2];
            _twistIdleTime = new float[2];
            _twistStepDir = new int[2];
            _twistConsecutiveSteps = new int[2];
            _twistMultTier = new int[2];
            _twistReleaseFrozen = new bool[2];
            _lastHudValue = new string[2] { "", "" };
            _activeGestureHint = new string[2] { "", "" };
            _lastSuppressedTriggerAction = new bool[2];

            _defaultLeftPosOffset = leftRayPositionOffset;
            _defaultLeftEulerOffset = leftRayEulerOffset;
            _defaultRightPosOffset = rightRayPositionOffset;
            _defaultRightEulerOffset = rightRayEulerOffset;
        }

        public void _SetRayCalibration(float pitchDeg, float inwardYawDeg, float forwardDepthMeters)
        {
            EnsureInitialized();
            leftRayEulerOffset = new Vector3(-inwardYawDeg, pitchDeg, _defaultLeftEulerOffset.z);
            rightRayEulerOffset = new Vector3(inwardYawDeg, pitchDeg, _defaultRightEulerOffset.z);
            leftRayPositionOffset = new Vector3(_defaultLeftPosOffset.x, _defaultLeftPosOffset.y, forwardDepthMeters);
            rightRayPositionOffset = new Vector3(_defaultRightPosOffset.x, _defaultRightPosOffset.y, forwardDepthMeters);
        }

        public void _ResetRayCalibration()
        {
            EnsureInitialized();
            leftRayPositionOffset = _defaultLeftPosOffset;
            leftRayEulerOffset = _defaultLeftEulerOffset;
            rightRayPositionOffset = _defaultRightPosOffset;
            rightRayEulerOffset = _defaultRightEulerOffset;
        }

        public void _SetForceShowCalibrationRay(bool forceShow)
        {
            _forceShowCalibrationRay = forceShow;
        }

        public void _OnVrPilotEntered(byte handMode)
        {
            EnsureInitialized();
            if (!Utilities.IsValid(_localPlayer) || !_localPlayer.IsUserInVR()) return;

            _isSeatedVr = true;
            _activeHandMode = handMode;
            ResetAllHandStates();
            ApplyActiveState();
        }

        public void _OnVrPilotExited()
        {
            EnsureInitialized();
            _isSeatedVr = false;
            _activeHandMode = CockpitVrHandModes.None;
            _forceShowCalibrationRay = false;
            ResetAllHandStates();

            if (registry != null) registry._SetProxyActive(false);
            if (feedbackController != null) feedbackController._HideAll();
            if (highlightControllerLeft != null) highlightControllerLeft._HideHighlight();
            if (highlightControllerRight != null) highlightControllerRight._HideHighlight();
        }

        public void _SetInteractionSuppressed(bool suppressed)
        {
            EnsureInitialized();
            interactionSuppressed = suppressed;
            if (suppressed)
            {
                ResetAllHandStates();
                if (feedbackController != null) feedbackController._HideAll();
                if (highlightControllerLeft != null) highlightControllerLeft._HideHighlight();
                if (highlightControllerRight != null) highlightControllerRight._HideHighlight();
            }

            if (_isSeatedVr)
            {
                ApplyActiveState();
            }
        }

        private void ApplyActiveState()
        {
            bool active = _isSeatedVr && !interactionSuppressed && _activeHandMode != CockpitVrHandModes.None;
            if (registry != null) registry._SetProxyActive(active);
            if (!active)
            {
                if (feedbackController != null) feedbackController._HideAll();
                if (highlightControllerLeft != null) highlightControllerLeft._HideHighlight();
                if (highlightControllerRight != null) highlightControllerRight._HideHighlight();
            }
        }

        private void ResetAllHandStates()
        {
            if (!_initialized) return;
            ResetHandSlot(HandLeft);
            ResetHandSlot(HandRight);
        }

        private void ResetHandSlot(int h)
        {
            ReleaseHandLock(h);
            ClearHandHover(h);
            _aimLockedIndex[h] = -1;
            _triggerDown[h] = false;
            _triggerPressedBeforeHover[h] = false;
            _triggerSuppressLatched[h] = false;
            _hasSmoothRay[h] = false;
            _prevTriggerValue[h] = 0f;
            ApplyTriggerSuppression(h, false);
            if (feedbackController != null) feedbackController._HideHand(h);
        }

        public override void PostLateUpdate()
        {
            if (!_isSeatedVr) return;
            EnsureInitialized();
            if (!Utilities.IsValid(_localPlayer)) return;

            if (interactionSuppressed || _activeHandMode == CockpitVrHandModes.None || registry == null || cockpitInteractionRoot == null)
            {
                ResetAllHandStates();
                return;
            }

            registry._SyncDynamicProxyColliders();
            VRCPlayerApi.TrackingData headData = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);

            bool leftAllowed = _activeHandMode == CockpitVrHandModes.LeftHandOnly || _activeHandMode == CockpitVrHandModes.BothHands;
            bool rightAllowed = _activeHandMode == CockpitVrHandModes.RightHandOnly || _activeHandMode == CockpitVrHandModes.BothHands;

            if (leftAllowed)
            {
                UpdateHandSlot(HandLeft, headData);
            }
            else if (_hoveredIndex[HandLeft] >= 0 || _lockedIndex[HandLeft] >= 0 || _lastSuppressedTriggerAction[HandLeft])
            {
                ResetHandSlot(HandLeft);
            }

            if (rightAllowed)
            {
                UpdateHandSlot(HandRight, headData);
            }
            else if (_hoveredIndex[HandRight] >= 0 || _lockedIndex[HandRight] >= 0 || _lastSuppressedTriggerAction[HandRight])
            {
                ResetHandSlot(HandRight);
            }

            UpdateHandHighlights(leftAllowed, rightAllowed);
        }

        private void UpdateHandSlot(int h, VRCPlayerApi.TrackingData headData)
        {
            float grip = Input.GetAxisRaw(h == HandLeft ? LeftGripAxis : RightGripAxis);
            float trigger = Input.GetAxisRaw(h == HandLeft ? LeftIndexAxis : RightIndexAxis);

            if (grip > gripSuppressThreshold)
            {
                ReleaseHandLock(h);
                ClearHandHover(h);
                _aimLockedIndex[h] = -1;
                _triggerDown[h] = false;
                _triggerPressedBeforeHover[h] = false;
                _triggerSuppressLatched[h] = false;
                _hasSmoothRay[h] = false;
                _prevTriggerValue[h] = 0f;
                ApplyTriggerSuppression(h, false);
                if (feedbackController != null) feedbackController._HideHand(h);
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float triggerDropRate = (_prevTriggerValue[h] - trigger) / dt;
            _prevTriggerValue[h] = trigger;

            VRCPlayerApi.TrackingDataType trackingType = h == HandLeft
                ? VRCPlayerApi.TrackingDataType.LeftHand
                : VRCPlayerApi.TrackingDataType.RightHand;
            VRCPlayerApi.TrackingData handData = _localPlayer.GetTrackingData(trackingType);

            Vector3 posOffset = h == HandLeft ? leftRayPositionOffset : rightRayPositionOffset;
            Vector3 eulerOffset = h == HandLeft ? leftRayEulerOffset : rightRayEulerOffset;

            Quaternion rayWorldRot = handData.rotation * Quaternion.Euler(eulerOffset);
            Vector3 rayWorldOrigin = handData.position + rayWorldRot * posOffset;

            Quaternion invRootRot = Quaternion.Inverse(cockpitInteractionRoot.rotation);
            Vector3 rawOriginLocal = cockpitInteractionRoot.InverseTransformPoint(rayWorldOrigin);
            Quaternion localHandRot = invRootRot * rayWorldRot;
            Vector3 rawDirLocal = (localHandRot * Vector3.forward).normalized;
            Vector3 localHandPos = cockpitInteractionRoot.InverseTransformPoint(handData.position);

            UpdateSmoothedRay(h, rawOriginLocal, rawDirLocal);

            // Prevent grabbing cockpit controls if trigger was already held before hovering a control
            if (_lockedIndex[h] < 0 && _hoveredIndex[h] < 0 && _aimLockedIndex[h] < 0)
            {
                if (trigger >= aimLockTriggerThreshold)
                {
                    _triggerPressedBeforeHover[h] = true;
                }
            }

            if (trigger < fullReleaseThreshold)
            {
                _triggerPressedBeforeHover[h] = false;
                _triggerSuppressLatched[h] = false;
            }

            bool prevTriggerDown = _triggerDown[h];
            if (_triggerDown[h])
            {
                if (trigger <= releaseTriggerThreshold) _triggerDown[h] = false;
            }
            else
            {
                if (trigger >= pressTriggerThreshold) _triggerDown[h] = true;
            }

            bool triggerJustPressed = !_triggerPressedBeforeHover[h] && _triggerDown[h] && !prevTriggerDown;
            bool triggerJustReleased = !_triggerDown[h] && prevTriggerDown;

            if (_lockedIndex[h] >= 0)
            {
                ProcessLockedHand(h, localHandPos, localHandRot, trigger, triggerDropRate, dt, triggerJustReleased, headData);
                ApplyTriggerSuppression(h, true);
                return;
            }

            float backoff = Mathf.Max(0f, raycastBackoffDistance);
            Vector3 castOriginLocal = _smoothedOriginLocal[h] - _smoothedDirLocal[h] * backoff;
            int hitIndex = registry._RaycastControl(
                castOriginLocal,
                _smoothedDirLocal[h],
                maxInteractDistance + backoff,
                sphereFallbackRadius);
            bool hitAny = registry.lastHitAnyProxy;
            Vector3 hitLocalPoint = registry.lastHitLocalPoint;

            // Soft-trigger aim lock: stabilize target during initial trigger squeeze
            if (!_triggerPressedBeforeHover[h] && trigger >= aimLockTriggerThreshold)
            {
                if (_aimLockedIndex[h] < 0 && _hoveredIndex[h] >= 0)
                {
                    _aimLockedIndex[h] = _hoveredIndex[h];
                }
            }
            else if (trigger < aimLockTriggerThreshold)
            {
                _aimLockedIndex[h] = -1;
            }

            int effectiveHovered = _aimLockedIndex[h] >= 0 ? _aimLockedIndex[h] : hitIndex;
            int otherHand = 1 - h;
            if (effectiveHovered >= 0 && _lockedIndex[otherHand] == effectiveHovered)
            {
                effectiveHovered = -1;
                if (_aimLockedIndex[h] == _lockedIndex[otherHand]) _aimLockedIndex[h] = -1;
            }

            if (effectiveHovered != _hoveredIndex[h])
            {
                _hoveredIndex[h] = effectiveHovered;
                _activeGestureHint[h] = "";

                if (effectiveHovered >= 0)
                {
                    PlayHandHaptic(h, hoverHapticDuration, hoverHapticAmplitude, hoverHapticFrequency);
                    Vector3 anchorWorld = GetAnchorWorldForControl(effectiveHovered, hitAny && hitIndex == effectiveHovered, hitLocalPoint);
                    PushTooltip(h, effectiveHovered, anchorWorld, headData);
                }
                else
                {
                    _lastHudValue[h] = "";
                    if (feedbackController != null) feedbackController._HideTooltip(h);
                }
            }

            UpdateHoverVisuals(h, _hoveredIndex[h], hitIndex, hitAny, hitLocalPoint, headData);

            if (triggerJustPressed && _hoveredIndex[h] >= 0)
            {
                _triggerSuppressLatched[h] = true;
                _aimLockedIndex[h] = -1;
                BeginControlLock(h, _hoveredIndex[h], localHandPos, localHandRot, _smoothedDirLocal[h], headData);
            }

            bool shouldSuppress = !_triggerPressedBeforeHover[h] &&
                                  (_lockedIndex[h] >= 0 || _hoveredIndex[h] >= 0 || _aimLockedIndex[h] >= 0 || _triggerSuppressLatched[h]);
            ApplyTriggerSuppression(h, shouldSuppress);
        }

        private void UpdateSmoothedRay(int h, Vector3 rawOriginLocal, Vector3 rawDirLocal)
        {
            if (!_hasSmoothRay[h])
            {
                _smoothedOriginLocal[h] = rawOriginLocal;
                _smoothedDirLocal[h] = rawDirLocal;
                _hasSmoothRay[h] = true;
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float angDelta = Vector3.Angle(_smoothedDirLocal[h], rawDirLocal);
            float angSpeed = angDelta / dt;
            float speedT = Mathf.Clamp01((angSpeed - 15f) / 160f);
            float rate = Mathf.Lerp(raySmoothMinRate, raySmoothMaxRate, speedT);
            float alpha = 1f - Mathf.Exp(-rate * dt);

            _smoothedOriginLocal[h] = Vector3.Lerp(_smoothedOriginLocal[h], rawOriginLocal, alpha);
            _smoothedDirLocal[h] = Vector3.Slerp(_smoothedDirLocal[h], rawDirLocal, alpha).normalized;
        }

        private void BeginControlLock(
            int h,
            int idx,
            Vector3 localHandPos,
            Quaternion localHandRot,
            Vector3 localRayDir,
            VRCPlayerApi.TrackingData headData)
        {
            _lockedIndex[h] = idx;
            _lockOriginLocal[h] = localHandPos;
            _lockRayDirLocal[h] = localRayDir.normalized;
            _prevHandPosLocal[h] = localHandPos;
            _prevHandRotLocal[h] = localHandRot;
            _twistAccumDeg[h] = 0f;
            _dragAccum[h] = 0f;
            ResetTwistFilterState(h);
            _activeGestureHint[h] = "";

            byte kind = registry.controlKinds[idx];

            switch (kind)
            {
                case CockpitControlKinds.PushButton:
                    registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                    PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                    _gestureState[h] = (registry.flags[idx] & CockpitControlFlags.Holdable) != 0
                        ? GestureHoldButton
                        : GestureCompleted;
                    break;

                case CockpitControlKinds.ToggleButton:
                    registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                    PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                    _gestureState[h] = GestureCompleted;
                    break;

                case CockpitControlKinds.MultiSwitch:
                    _gestureState[h] = GesturePending;
                    _activeGestureHint[h] = "[Twist] Switch  [Release] Next";
                    break;

                case CockpitControlKinds.RotaryEncoder:
                    _gestureState[h] = GestureRotating;
                    _activeGestureHint[h] = "[Twist Wrist] Adjust";
                    break;

                case CockpitControlKinds.PushPullKnob:
                    _gestureState[h] = GesturePending;
                    _activeGestureHint[h] = "[Twist] Turn  [Push / Pull]";
                    break;

                case CockpitControlKinds.AxisLever:
                    _gestureState[h] = GestureDraggingAxis;
                    _activeGestureHint[h] = "[Move Hand] Adjust Lever";
                    break;

                case CockpitControlKinds.GuardedButton:
                    if (!registry._IsGuardOpen(idx))
                    {
                        registry._ExecuteAction(idx, CockpitControlActions.ToggleGuard, 1f);
                        PlayHandHaptic(h, detentHapticDuration, detentHapticAmplitude, detentHapticFrequency);
                        _gestureState[h] = GestureCompleted;
                        _activeGestureHint[h] = "GUARD OPENED";
                    }
                    else
                    {
                        _gestureState[h] = GesturePending;
                        _activeGestureHint[h] = "[Release] Activate  [Pull] Close Guard";
                    }
                    break;

                default:
                    _gestureState[h] = GestureCompleted;
                    break;
            }

            Vector3 controlCenterWorld = cockpitInteractionRoot.TransformPoint(registry._GetControlCenterLocal(idx));
            PushTooltip(h, idx, controlCenterWorld, headData);
            UpdateLockedLaser(h, controlCenterWorld);
        }

        private void ProcessLockedHand(
            int h,
            Vector3 localHandPos,
            Quaternion localHandRot,
            float trigger,
            float triggerDropRate,
            float dt,
            bool triggerJustReleased,
            VRCPlayerApi.TrackingData headData)
        {
            int idx = _lockedIndex[h];
            if (idx < 0 || idx >= registry._GetControlCount())
            {
                ReleaseHandLock(h);
                return;
            }

            byte kind = registry.controlKinds[idx];
            Vector3 controlCenterWorld = cockpitInteractionRoot.TransformPoint(registry._GetControlCenterLocal(idx));

            // Compute local wrist twist around ray +Z axis
            Quaternion dRot = Quaternion.Inverse(_prevHandRotLocal[h]) * localHandRot;
            _prevHandRotLocal[h] = localHandRot;
            float clockwiseDeg = ExtractClockwiseTwistDegrees(dRot);

            Vector3 handDispFromLock = localHandPos - _lockOriginLocal[h];
            float axialDelta = Vector3.Dot(handDispFromLock, _lockRayDirLocal[h]);

            Vector3 frameDispLocal = localHandPos - _prevHandPosLocal[h];
            _prevHandPosLocal[h] = localHandPos;

            if (triggerJustReleased || !_triggerDown[h])
            {
                _twistReleaseFrozen[h] = true;
            }
            else if (_gestureState[h] == GestureRotating)
            {
                if (trigger < twistHoldTriggerThreshold ||
                    (trigger < 0.85f && triggerDropRate >= twistReleaseSlopePerSec))
                {
                    _twistReleaseFrozen[h] = true;
                }
                else if (_twistReleaseFrozen[h] && trigger >= pressTriggerThreshold && triggerDropRate <= 0.5f)
                {
                    _twistReleaseFrozen[h] = false;
                    _rawTwistAngleDeg[h] = _filteredTwistAngleDeg[h];
                    _filteredTwistVelDegPerSec[h] = 0f;
                    _twistMultTier[h] = 0;
                    _twistConsecutiveSteps[h] = 0;
                }
            }

            bool allowSpeedMultiplier = (registry.flags[idx] & CockpitControlFlags.VrTwistAcceleration) != 0;

            switch (kind)
            {
                case CockpitControlKinds.MultiSwitch:
                    if (_gestureState[h] == GesturePending)
                    {
                        if (triggerJustReleased)
                        {
                            registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                            PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                            _gestureState[h] = GestureCompleted;
                            PushTooltip(h, idx, controlCenterWorld, headData);
                        }
                        else if (trigger >= twistHoldTriggerThreshold)
                        {
                            AdvanceFilteredTwist(h, clockwiseDeg, dt);
                            if (Mathf.Abs(_twistAccumDeg[h]) >= twistEngageDegrees)
                            {
                                _gestureState[h] = GestureRotating;
                                _activeGestureHint[h] = "[Twisting]";
                                _twistConsecutiveSteps[h] = 0;
                                _twistStepDir[h] = 0;
                                _twistMultTier[h] = 0;
                                StepTwistControl(h, idx, false);
                            }
                        }
                    }
                    else if (_gestureState[h] == GestureRotating)
                    {
                        if (!_twistReleaseFrozen[h])
                        {
                            AdvanceFilteredTwist(h, clockwiseDeg, dt);
                            StepTwistControl(h, idx, false);
                        }
                    }
                    break;

                case CockpitControlKinds.RotaryEncoder:
                    if (_gestureState[h] == GestureRotating)
                    {
                        if (!_twistReleaseFrozen[h])
                        {
                            AdvanceFilteredTwist(h, clockwiseDeg, dt);
                            StepTwistControl(h, idx, allowSpeedMultiplier);
                        }
                    }
                    break;

                case CockpitControlKinds.PushPullKnob:
                    if (_gestureState[h] == GesturePending)
                    {
                        if (!triggerJustReleased)
                        {
                            if (trigger >= twistHoldTriggerThreshold)
                            {
                                AdvanceFilteredTwist(h, clockwiseDeg, dt);
                            }

                            if (Mathf.Abs(_twistAccumDeg[h]) >= twistEngageDegrees)
                            {
                                _gestureState[h] = GestureRotating;
                                _activeGestureHint[h] = "[Twisting]";
                                _twistConsecutiveSteps[h] = 0;
                                _twistStepDir[h] = 0;
                                _twistMultTier[h] = 0;
                                StepTwistControl(h, idx, allowSpeedMultiplier);
                            }
                            else if (axialDelta >= pushPullThresholdMeters)
                            {
                                registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                                PlayHandHaptic(h, detentHapticDuration, detentHapticAmplitude, detentHapticFrequency);
                                _gestureState[h] = GestureCompleted;
                                _activeGestureHint[h] = "PUSHED";
                                PushTooltip(h, idx, controlCenterWorld, headData);
                            }
                            else if (axialDelta <= -pushPullThresholdMeters)
                            {
                                registry._ExecuteAction(idx, CockpitControlActions.SecondaryPress, 1f);
                                PlayHandHaptic(h, detentHapticDuration, detentHapticAmplitude, detentHapticFrequency);
                                _gestureState[h] = GestureCompleted;
                                _activeGestureHint[h] = "PULLED";
                                PushTooltip(h, idx, controlCenterWorld, headData);
                            }
                        }
                    }
                    else if (_gestureState[h] == GestureRotating)
                    {
                        if (!_twistReleaseFrozen[h])
                        {
                            AdvanceFilteredTwist(h, clockwiseDeg, dt);
                            StepTwistControl(h, idx, allowSpeedMultiplier);
                        }
                    }
                    break;

                case CockpitControlKinds.AxisLever:
                    if (_gestureState[h] == GestureDraggingAxis)
                    {
                        Vector3 dragAxis = registry._GetVrDragAxisLocal(idx);
                        float deltaProj = Vector3.Dot(frameDispLocal, dragAxis);
                        byte mode = registry.bindingModes[idx];

                        if (mode == CockpitBindingModes.BusFloat || mode == CockpitBindingModes.Handler)
                        {
                            if (Mathf.Abs(deltaProj) > 0.0001f)
                            {
                                registry._ExecuteAction(idx, CockpitControlActions.SetAxisDelta, deltaProj * leverDragSensitivity);
                                RefreshTooltipValueIfChanged(h, idx, controlCenterWorld, headData);
                            }
                        }
                        else
                        {
                            _dragAccum[h] += deltaProj;
                            float detent = Mathf.Max(leverDetentDistanceMeters, 0.005f);
                            while (_dragAccum[h] >= detent)
                            {
                                _dragAccum[h] -= detent;
                                registry._ExecuteAction(idx, CockpitControlActions.Increment, 1f);
                                PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                                PushTooltip(h, idx, controlCenterWorld, headData);
                            }
                            while (_dragAccum[h] <= -detent)
                            {
                                _dragAccum[h] += detent;
                                registry._ExecuteAction(idx, CockpitControlActions.Decrement, 1f);
                                PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                                PushTooltip(h, idx, controlCenterWorld, headData);
                            }
                        }
                    }
                    break;

                case CockpitControlKinds.GuardedButton:
                    if (_gestureState[h] == GesturePending)
                    {
                        if (axialDelta <= -guardClosePullMeters)
                        {
                            registry._ExecuteAction(idx, CockpitControlActions.ToggleGuard, 1f);
                            PlayHandHaptic(h, detentHapticDuration, detentHapticAmplitude, detentHapticFrequency);
                            _gestureState[h] = GestureCompleted;
                            _activeGestureHint[h] = "GUARD CLOSED";
                            PushTooltip(h, idx, controlCenterWorld, headData);
                        }
                        else if (triggerJustReleased)
                        {
                            registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                            PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                            _gestureState[h] = GestureCompleted;
                            PushTooltip(h, idx, controlCenterWorld, headData);
                        }
                    }
                    break;
            }

            if (triggerJustReleased || !_triggerDown[h])
            {
                ReleaseHandLock(h);
                _activeGestureHint[h] = "";
                if (_hoveredIndex[h] >= 0)
                {
                    PushTooltip(h, _hoveredIndex[h], controlCenterWorld, headData);
                }
                return;
            }

            UpdateLockedLaser(h, controlCenterWorld);
            if (feedbackController != null)
            {
                feedbackController._UpdateTooltipPose(h, controlCenterWorld, headData.position, headData.rotation * Vector3.up);
            }
            RefreshTooltipValueIfChanged(h, idx, controlCenterWorld, headData);
        }

        private void ResetTwistFilterState(int h)
        {
            _rawTwistAngleDeg[h] = 0f;
            _filteredTwistAngleDeg[h] = 0f;
            _filteredTwistVelDegPerSec[h] = 0f;
            _twistIdleTime[h] = 0f;
            _twistStepDir[h] = 0;
            _twistConsecutiveSteps[h] = 0;
            _twistMultTier[h] = 0;
            _twistReleaseFrozen[h] = false;
        }

        private void AdvanceFilteredTwist(int h, float rawClockwiseDeg, float dt)
        {
            _rawTwistAngleDeg[h] += rawClockwiseDeg;
            float speedT = Mathf.Clamp01((Mathf.Abs(_filteredTwistVelDegPerSec[h]) - 15f) / 180f);
            float smoothRate = Mathf.Lerp(twistSmoothMinRate, twistSmoothMaxRate, speedT);
            float angleAlpha = 1f - Mathf.Exp(-smoothRate * dt);
            float prevFiltered = _filteredTwistAngleDeg[h];
            float nextFiltered = Mathf.Lerp(prevFiltered, _rawTwistAngleDeg[h], angleAlpha);
            _filteredTwistAngleDeg[h] = nextFiltered;
            float filteredDeltaDeg = nextFiltered - prevFiltered;
            _twistAccumDeg[h] += filteredDeltaDeg;

            float instSignedVel = filteredDeltaDeg / dt;
            float prevVel = _filteredTwistVelDegPerSec[h];
            if (prevVel * instSignedVel < 0f)
            {
                prevVel = 0f;
                _twistMultTier[h] = 0;
                _twistConsecutiveSteps[h] = 0;
            }

            float tau = Mathf.Abs(instSignedVel) > Mathf.Abs(prevVel)
                ? Mathf.Max(twistVelAttackTau, 0.001f)
                : Mathf.Max(twistVelReleaseTau, 0.001f);
            float velAlpha = 1f - Mathf.Exp(-dt / tau);
            float nextVel = Mathf.Lerp(prevVel, instSignedVel, velAlpha);
            _filteredTwistVelDegPerSec[h] = nextVel;

            if (Mathf.Abs(nextVel) < twistIdleVelDegPerSec)
            {
                _twistIdleTime[h] += dt;
                if (_twistIdleTime[h] >= twistIdleRecenterDelay)
                {
                    _twistAccumDeg[h] *= Mathf.Exp(-Mathf.Max(twistIdleRecenterRate, 0.1f) * dt);
                    _twistMultTier[h] = 0;
                    _twistConsecutiveSteps[h] = 0;
                }
            }
            else
            {
                _twistIdleTime[h] = 0f;
            }
        }

        private void StepTwistControl(int h, int idx, bool allowSpeedMultiplier)
        {
            float stepDeg = Mathf.Max(twistStepDegrees, 2f);
            bool stepped = false;
            int guard = 0;
            while (Mathf.Abs(_twistAccumDeg[h]) >= stepDeg && guard < 8)
            {
                int dir = _twistAccumDeg[h] > 0f ? 1 : -1;
                _twistAccumDeg[h] -= dir * stepDeg;

                if (dir != _twistStepDir[h])
                {
                    _twistStepDir[h] = dir;
                    _twistConsecutiveSteps[h] = 0;
                    _twistMultTier[h] = 0;
                }

                _twistConsecutiveSteps[h]++;
                float mult = ResolveTwistMultiplier(h, allowSpeedMultiplier);
                byte action = dir > 0 ? CockpitControlActions.Increment : CockpitControlActions.Decrement;
                registry._ExecuteAction(idx, action, mult);
                PlayHandHaptic(h, clickHapticDuration, clickHapticAmplitude, clickHapticFrequency);
                stepped = true;
                guard++;
            }

            if (stepped)
            {
                Vector3 controlCenterWorld = cockpitInteractionRoot.TransformPoint(registry._GetControlCenterLocal(idx));
                VRCPlayerApi.TrackingData headData = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                PushTooltip(h, idx, controlCenterWorld, headData);
            }
        }

        private float ResolveTwistMultiplier(int h, bool allowSpeedMultiplier)
        {
            if (!allowSpeedMultiplier || _twistConsecutiveSteps[h] <= twistAccelMinSteps)
            {
                _twistMultTier[h] = 0;
                return 1f;
            }

            float absVel = Mathf.Abs(_filteredTwistVelDegPerSec[h]);
            float medExit = mediumTwistDegPerSec * 0.8f;
            float fastExit = fastTwistDegPerSec * 0.8f;
            int tier = _twistMultTier[h];

            if (tier == 2)
            {
                if (absVel < medExit) tier = 0;
                else if (absVel < fastExit) tier = 1;
            }
            else if (tier == 1)
            {
                if (absVel >= fastTwistDegPerSec) tier = 2;
                else if (absVel < medExit) tier = 0;
            }
            else
            {
                if (absVel >= fastTwistDegPerSec) tier = 2;
                else if (absVel >= mediumTwistDegPerSec) tier = 1;
            }

            _twistMultTier[h] = tier;
            if (tier == 2) return fastTwistMultiplier;
            if (tier == 1) return mediumTwistMultiplier;
            return 1f;
        }

        private static float ExtractClockwiseTwistDegrees(Quaternion dRot)
        {
            float twistSqr = dRot.z * dRot.z + dRot.w * dRot.w;
            if (twistSqr <= 1e-6f) return 0f;

            float invLen = 1f / Mathf.Sqrt(twistSqr);
            float tz = dRot.z * invLen;
            float tw = dRot.w * invLen;
            float twistRad = 2f * Mathf.Atan2(tz, tw);
            if (twistRad > Mathf.PI) twistRad -= 2f * Mathf.PI;
            else if (twistRad < -Mathf.PI) twistRad += 2f * Mathf.PI;

            // In Unity's left-handed frame, looking along +Z (outward ray), clockwise wrist rotation is -Z.
            return -twistRad * Mathf.Rad2Deg;
        }

        private void ReleaseHandLock(int h)
        {
            if (_lockedIndex[h] < 0) return;

            if (_gestureState[h] == GestureHoldButton && registry != null)
            {
                registry._ExecuteAction(_lockedIndex[h], CockpitControlActions.PrimaryRelease, 0f);
            }

            _lockedIndex[h] = -1;
            _gestureState[h] = GestureNone;
            _twistAccumDeg[h] = 0f;
            _dragAccum[h] = 0f;
            ResetTwistFilterState(h);
        }

        private void ClearHandHover(int h)
        {
            _hoveredIndex[h] = -1;
            _lastHudValue[h] = "";
            _activeGestureHint[h] = "";
            if (feedbackController != null) feedbackController._HideTooltip(h);
        }

        private void UpdateHoverVisuals(
            int h,
            int effectiveHovered,
            int rawHitIndex,
            bool hitAny,
            Vector3 hitLocalPoint,
            VRCPlayerApi.TrackingData headData)
        {
            if (feedbackController == null || cockpitInteractionRoot == null) return;

            if (effectiveHovered >= 0)
            {
                Vector3 endWorld = GetAnchorWorldForControl(
                    effectiveHovered,
                    hitAny && rawHitIndex == effectiveHovered,
                    hitLocalPoint);

                feedbackController._UpdateLaser(
                    h,
                    true,
                    GetLaserOriginWorld(h, endWorld),
                    endWorld,
                    true,
                    VrInteractionFeedbackController.LaserStateHover);

                feedbackController._UpdateTooltipPose(h, endWorld, headData.position, headData.rotation * Vector3.up);
                RefreshTooltipValueIfChanged(h, effectiveHovered, endWorld, headData);
            }
            else if (hitAny)
            {
                Vector3 endWorld = cockpitInteractionRoot.TransformPoint(hitLocalPoint);
                feedbackController._UpdateLaser(
                    h,
                    true,
                    GetLaserOriginWorld(h, endWorld),
                    endWorld,
                    false,
                    VrInteractionFeedbackController.LaserStatePanelIdle);
            }
            else if (_forceShowCalibrationRay)
            {
                Vector3 worldOrigin = cockpitInteractionRoot.TransformPoint(_smoothedOriginLocal[h]);
                Vector3 worldEnd = cockpitInteractionRoot.TransformPoint(
                    _smoothedOriginLocal[h] + _smoothedDirLocal[h] * Mathf.Max(0.2f, calibrationPreviewLength));
                feedbackController._UpdateLaser(
                    h,
                    true,
                    worldOrigin,
                    worldEnd,
                    false,
                    VrInteractionFeedbackController.LaserStateHover);
            }
            else
            {
                Vector3 worldOrigin = cockpitInteractionRoot.TransformPoint(_smoothedOriginLocal[h]);
                feedbackController._UpdateLaser(
                    h,
                    false,
                    worldOrigin,
                    worldOrigin,
                    false,
                    VrInteractionFeedbackController.LaserStatePanelIdle);
            }
        }

        private void UpdateLockedLaser(int h, Vector3 controlCenterWorld)
        {
            if (feedbackController == null || cockpitInteractionRoot == null) return;
            feedbackController._UpdateLaser(
                h,
                true,
                GetLaserOriginWorld(h, controlCenterWorld),
                controlCenterWorld,
                true,
                VrInteractionFeedbackController.LaserStateLocked);
        }

        private Vector3 GetLaserOriginWorld(int h, Vector3 endWorld)
        {
            Vector3 originLocal = _smoothedOriginLocal[h];
            Vector3 endLocal = cockpitInteractionRoot.InverseTransformPoint(endWorld);
            if (Vector3.Dot(endLocal - originLocal, _smoothedDirLocal[h]) < 0f)
            {
                originLocal -= _smoothedDirLocal[h] * Mathf.Max(0f, raycastBackoffDistance);
            }
            return cockpitInteractionRoot.TransformPoint(originLocal);
        }

        private Vector3 GetAnchorWorldForControl(int idx, bool useHitPoint, Vector3 hitLocalPoint)
        {
            if (useHitPoint)
            {
                return cockpitInteractionRoot.TransformPoint(hitLocalPoint);
            }
            return cockpitInteractionRoot.TransformPoint(registry._GetControlCenterLocal(idx));
        }

        private void PushTooltip(int h, int idx, Vector3 anchorWorld, VRCPlayerApi.TrackingData headData)
        {
            if (feedbackController == null || registry == null || idx < 0 || idx >= registry._GetControlCount()) return;

            string valueText = registry._GetValueDisplayText(idx);
            _lastHudValue[h] = valueText;
            feedbackController._ShowTooltip(
                h,
                anchorWorld,
                headData.position,
                headData.rotation * Vector3.up,
                registry.displayNames[idx],
                valueText,
                registry.controlKinds[idx],
                registry._IsGuardOpen(idx),
                _activeGestureHint[h]);
        }

        private void RefreshTooltipValueIfChanged(int h, int idx, Vector3 anchorWorld, VRCPlayerApi.TrackingData headData)
        {
            if (feedbackController == null || registry == null || idx < 0 || idx >= registry._GetControlCount()) return;

            string valueText = registry._GetValueDisplayText(idx);
            if (valueText != _lastHudValue[h])
            {
                _lastHudValue[h] = valueText;
                feedbackController._ShowTooltip(
                    h,
                    anchorWorld,
                    headData.position,
                    headData.rotation * Vector3.up,
                    registry.displayNames[idx],
                    valueText,
                    registry.controlKinds[idx],
                    registry._IsGuardOpen(idx),
                    _activeGestureHint[h]);
            }
        }

        private void UpdateHandHighlights(bool leftAllowed, bool rightAllowed)
        {
            int leftIdx = leftAllowed ? (_lockedIndex[HandLeft] >= 0 ? _lockedIndex[HandLeft] : _hoveredIndex[HandLeft]) : -1;
            int rightIdx = rightAllowed ? (_lockedIndex[HandRight] >= 0 ? _lockedIndex[HandRight] : _hoveredIndex[HandRight]) : -1;

            // Avoid Z-fighting when both hands highlight the exact same control in Observer mode
            if (leftIdx >= 0 && leftIdx == rightIdx)
            {
                leftIdx = -1;
            }

            if (highlightControllerLeft != null)
            {
                if (leftIdx >= 0)
                {
                    highlightControllerLeft._ShowHighlight(leftIdx);
                    highlightControllerLeft._UpdateDynamicHighlight();
                }
                else
                {
                    highlightControllerLeft._HideHighlight();
                }
            }

            if (highlightControllerRight != null)
            {
                if (rightIdx >= 0)
                {
                    highlightControllerRight._ShowHighlight(rightIdx);
                    highlightControllerRight._UpdateDynamicHighlight();
                }
                else
                {
                    highlightControllerRight._HideHighlight();
                }
            }
        }

        private void ApplyTriggerSuppression(int h, bool suppressed)
        {
            if (_lastSuppressedTriggerAction[h] == suppressed) return;
            _lastSuppressedTriggerAction[h] = suppressed;

            if (h == HandLeft)
            {
                if (brakeAndApTriggerAction != null) brakeAndApTriggerAction._SetVrTriggerSuppressed(suppressed);
            }
            else
            {
                if (reverserTriggerAction != null) reverserTriggerAction._SetVrTriggerSuppressed(suppressed);
            }
        }

        private void PlayHandHaptic(int h, float duration, float amplitude, float frequency)
        {
            if (!Utilities.IsValid(_localPlayer)) return;
            VRC_Pickup.PickupHand hand = h == HandLeft ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right;
            _localPlayer.PlayHapticEventInHand(hand, duration, amplitude, frequency);
        }
    }
}
