using System;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop
{
    /// <summary>
    /// Desktop-only cockpit interaction driver using a static near-origin proxy collider space.
    /// Converts player Head ray into CockpitInteractionRoot local space, raycasts against DesktopProxyRoot,
    /// and dispatches semantic actions to CockpitControlRegistry.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.DesktopCockpitInteractor)]
    public sealed class DesktopCockpitInteractor : UdonSharpBehaviour
    {
        [Header("Shared References")]
        public CockpitControlRegistry registry;
        public Transform cockpitInteractionRoot;
        public CockpitHighlightController highlightController;
        public DesktopInteractionHudController hudController;

        [Header("Desktop Raycast Settings")]
        [Tooltip("Mirrored/superseded by CockpitControlRegistry.proxyLayer (VRChat custom layers 22-31).")]
        public int proxyLayer = 30;
        public float maxInteractDistance = 2.0f;
        public float scrollCooldown = 0.04f;
        public float shiftScrollMultiplier = 10f;
        public float dragSensitivity = 0.015f;
        public float discreteDragThreshold = 0.15f;

        [Header("Activation & Suppression")]
        [Tooltip("Optional hotkey to toggle desktop cockpit interaction while seated. None = always active when seated.")]
        public KeyCode toggleInteractKey = KeyCode.None;
        public bool interactionSuppressed;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private VRCPlayerApi _localPlayer;
        [NonSerialized] private bool _isSeatedDesktop;
        [NonSerialized] private bool _isInteractEnabled = true;
        [NonSerialized] private int _hoveredIndex = -1;
        [NonSerialized] private int _lockedIndex = -1;
        [NonSerialized] private bool _isDraggingAxis;
        [NonSerialized] private float _dragAccum;
        [NonSerialized] private float _lastScrollTime;
        [NonSerialized] private string _lastHudValue = "";

        private void Start()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _localPlayer = Networking.LocalPlayer;
        }

        public void _OnDesktopPilotEntered()
        {
            EnsureInitialized();
            if (!Utilities.IsValid(_localPlayer) || _localPlayer.IsUserInVR()) return;

            _isSeatedDesktop = true;
            _isInteractEnabled = true;
            ApplyActiveState();
        }

        public void _OnDesktopPilotExited()
        {
            ReleaseLockedControl();
            _isSeatedDesktop = false;
            ClearHoverState();

            if (registry != null) registry._SetProxyActive(false);
            if (hudController != null) hudController._SetHudVisible(false);
        }

        public void _SetInteractionSuppressed(bool suppressed)
        {
            interactionSuppressed = suppressed;
            if (suppressed)
            {
                ReleaseLockedControl();
                ClearHoverState();
            }
        }

        public override void PostLateUpdate()
        {
            if (!_isSeatedDesktop) return;
            EnsureInitialized();

            if (toggleInteractKey != KeyCode.None && Input.GetKeyDown(toggleInteractKey))
            {
                _isInteractEnabled = !_isInteractEnabled;
                ApplyActiveState();
                return;
            }

            if (!_isInteractEnabled || interactionSuppressed)
            {
                if (_hoveredIndex >= 0 || _lockedIndex >= 0)
                {
                    ReleaseLockedControl();
                    ClearHoverState();
                }
                return;
            }

            if (registry == null || cockpitInteractionRoot == null) return;
            if (!Utilities.IsValid(_localPlayer)) return;

            registry._SyncDynamicProxyColliders();

            if (_lockedIndex >= 0)
            {
                ProcessLockedControl();
                if (highlightController != null) highlightController._UpdateDynamicHighlight();
                return;
            }

            UpdateHoverRaycast();

            if (_hoveredIndex >= 0)
            {
                ProcessHoveredInput();
                RefreshHudValueIfChanged(_hoveredIndex);
                if (highlightController != null) highlightController._UpdateDynamicHighlight();
            }
        }

        private void ApplyActiveState()
        {
            bool active = _isSeatedDesktop && _isInteractEnabled && !interactionSuppressed;
            if (registry != null) registry._SetProxyActive(active);
            if (hudController != null) hudController._SetHudVisible(active);

            if (!active)
            {
                ReleaseLockedControl();
                ClearHoverState();
            }
        }

        private void UpdateHoverRaycast()
        {
            VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 localOrigin = cockpitInteractionRoot.InverseTransformPoint(head.position);
            Vector3 localDir = cockpitInteractionRoot.InverseTransformDirection(head.rotation * Vector3.forward);

            int newHovered = registry._RaycastControl(localOrigin, localDir, maxInteractDistance, 0f);

            if (newHovered != _hoveredIndex)
            {
                _hoveredIndex = newHovered;
                if (_hoveredIndex >= 0)
                {
                    if (highlightController != null) highlightController._ShowHighlight(_hoveredIndex);
                    PushHudTarget(_hoveredIndex);
                }
                else
                {
                    if (highlightController != null) highlightController._HideHighlight();
                    if (hudController != null) hudController._ClearTarget();
                    _lastHudValue = "";
                }
            }
        }

        private void ProcessHoveredInput()
        {
            int idx = _hoveredIndex;
            byte kind = registry.controlKinds[idx];

            if (Input.GetKeyDown(KeyCode.Mouse0))
            {
                if (kind == CockpitControlKinds.AxisLever)
                {
                    byte mode = registry.bindingModes[idx];
                    if (mode == CockpitBindingModes.BusFloat || mode == CockpitBindingModes.Handler)
                    {
                        _lockedIndex = idx;
                        _isDraggingAxis = true;
                        _dragAccum = 0f;
                        return;
                    }

                    // Discrete AxisLever (e.g. Flaps BusInt): single click increments or supports drag
                    _lockedIndex = idx;
                    _isDraggingAxis = true;
                    _dragAccum = 0f;
                    return;
                }

                registry._ExecuteAction(idx, CockpitControlActions.PrimaryPress, 1f);
                if (kind == CockpitControlKinds.PushButton && (registry.flags[idx] & CockpitControlFlags.Holdable) != 0)
                {
                    _lockedIndex = idx;
                    _isDraggingAxis = false;
                }

                PushHudTarget(idx);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Mouse1))
            {
                if (kind == CockpitControlKinds.GuardedButton)
                {
                    registry._ExecuteAction(idx, CockpitControlActions.ToggleGuard, 1f);
                }
                else
                {
                    registry._ExecuteAction(idx, CockpitControlActions.SecondaryPress, 1f);
                }

                PushHudTarget(idx);
                return;
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f && Time.time - _lastScrollTime >= scrollCooldown)
            {
                if (kind == CockpitControlKinds.MultiSwitch ||
                    kind == CockpitControlKinds.RotaryEncoder ||
                    kind == CockpitControlKinds.PushPullKnob ||
                    kind == CockpitControlKinds.AxisLever)
                {
                    _lastScrollTime = Time.time;
                    float mult = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? shiftScrollMultiplier : 1f;
                    byte action = scroll > 0f ? CockpitControlActions.Increment : CockpitControlActions.Decrement;
                    registry._ExecuteAction(idx, action, mult);
                    PushHudTarget(idx);
                }
            }
        }

        private void ProcessLockedControl()
        {
            if (Input.GetKeyUp(KeyCode.Mouse0) || !Input.GetKey(KeyCode.Mouse0))
            {
                ReleaseLockedControl();
                return;
            }

            if (!_isDraggingAxis) return;

            float mouseDelta = Input.GetAxis("Mouse Y");
            if (Mathf.Abs(mouseDelta) < 0.001f) return;

            byte mode = registry.bindingModes[_lockedIndex];
            if (mode == CockpitBindingModes.BusFloat || mode == CockpitBindingModes.Handler)
            {
                registry._ExecuteAction(_lockedIndex, CockpitControlActions.SetAxisDelta, mouseDelta * dragSensitivity);
                RefreshHudValueIfChanged(_lockedIndex);
            }
            else
            {
                _dragAccum += mouseDelta * dragSensitivity;
                if (_dragAccum >= discreteDragThreshold)
                {
                    _dragAccum -= discreteDragThreshold;
                    registry._ExecuteAction(_lockedIndex, CockpitControlActions.Increment, 1f);
                    PushHudTarget(_lockedIndex);
                }
                else if (_dragAccum <= -discreteDragThreshold)
                {
                    _dragAccum += discreteDragThreshold;
                    registry._ExecuteAction(_lockedIndex, CockpitControlActions.Decrement, 1f);
                    PushHudTarget(_lockedIndex);
                }
            }
        }

        private void ReleaseLockedControl()
        {
            if (_lockedIndex < 0) return;

            if (!_isDraggingAxis && registry != null)
            {
                registry._ExecuteAction(_lockedIndex, CockpitControlActions.PrimaryRelease, 0f);
            }

            _lockedIndex = -1;
            _isDraggingAxis = false;
            _dragAccum = 0f;
        }

        private void ClearHoverState()
        {
            _hoveredIndex = -1;
            _lastHudValue = "";
            if (highlightController != null) highlightController._HideHighlight();
            if (hudController != null) hudController._ClearTarget();
        }

        private void PushHudTarget(int index)
        {
            if (hudController == null || registry == null) return;
            string valueText = registry._GetValueDisplayText(index);
            _lastHudValue = valueText;
            hudController._ShowTarget(
                registry.displayNames[index],
                valueText,
                registry.controlKinds[index],
                registry._IsGuardOpen(index));
        }

        private void RefreshHudValueIfChanged(int index)
        {
            if (hudController == null || registry == null) return;
            string valueText = registry._GetValueDisplayText(index);
            if (valueText != _lastHudValue)
            {
                _lastHudValue = valueText;
                hudController._ShowTarget(
                    registry.displayNames[index],
                    valueText,
                    registry.controlKinds[index],
                    registry._IsGuardOpen(index));
            }
        }
    }
}
