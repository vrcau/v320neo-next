using System;
using TMPro;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR
{
    /// <summary>
    /// Manages VR laser rays, hit dots, and world-space tooltips for Left (slot 0) and Right (slot 1) hands.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class VrInteractionFeedbackController : UdonSharpBehaviour
    {
        public const byte LaserStatePanelIdle = 0;
        public const byte LaserStateHover = 1;
        public const byte LaserStateLocked = 2;

        [Header("Laser Rays & Hit Dots")]
        public LineRenderer leftLaserLine;
        public LineRenderer rightLaserLine;
        public Transform leftHitDot;
        public Transform rightHitDot;

        [Header("World-Space Tooltips")]
        public Transform leftTooltipRoot;
        public Transform rightTooltipRoot;
        public TextMeshProUGUI leftTitleText;
        public TextMeshProUGUI leftValueText;
        public TextMeshProUGUI leftHintText;
        public TextMeshProUGUI rightTitleText;
        public TextMeshProUGUI rightValueText;
        public TextMeshProUGUI rightHintText;

        [Header("Laser Colors")]
        public Color idlePanelRayColor = new Color(1f, 1f, 1f, 0.25f);
        public Color hoverRayColor = new Color(0.25f, 0.85f, 1f, 0.85f);
        public Color lockedRayColor = new Color(1f, 0.72f, 0.2f, 0.95f);

        [Header("Tooltip Layout")]
        public float tooltipTowardHeadOffset = 0.05f;
        public float tooltipUpOffset = 0.025f;
        public float tooltipMinScale = 0.75f;
        public float tooltipMaxScale = 1.35f;
        public float tooltipReferenceDistance = 0.65f;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private bool _feedbackExplicitlySet;
        [NonSerialized] private LineRenderer[] _lasers;
        [NonSerialized] private Transform[] _dots;
        [NonSerialized] private Transform[] _tooltipRoots;
        [NonSerialized] private TextMeshProUGUI[] _titles;
        [NonSerialized] private TextMeshProUGUI[] _values;
        [NonSerialized] private TextMeshProUGUI[] _hints;
        [NonSerialized] private Vector3[] _baseTooltipScales;

        private void Start()
        {
            EnsureInitialized();
            if (!_feedbackExplicitlySet)
            {
                _HideAll();
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _lasers = new LineRenderer[2];
            _lasers[0] = leftLaserLine;
            _lasers[1] = rightLaserLine;

            _dots = new Transform[2];
            _dots[0] = leftHitDot;
            _dots[1] = rightHitDot;

            _tooltipRoots = new Transform[2];
            _tooltipRoots[0] = leftTooltipRoot;
            _tooltipRoots[1] = rightTooltipRoot;

            _titles = new TextMeshProUGUI[2];
            _titles[0] = leftTitleText;
            _titles[1] = rightTitleText;

            _values = new TextMeshProUGUI[2];
            _values[0] = leftValueText;
            _values[1] = rightValueText;

            _hints = new TextMeshProUGUI[2];
            _hints[0] = leftHintText;
            _hints[1] = rightHintText;

            _baseTooltipScales = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                if (_lasers[i] != null)
                {
                    _lasers[i].positionCount = 2;
                    _lasers[i].useWorldSpace = true;
                }

                _baseTooltipScales[i] = _tooltipRoots[i] != null ? _tooltipRoots[i].localScale : Vector3.one;
            }
        }

        public void _HideAll()
        {
            EnsureInitialized();
            _feedbackExplicitlySet = true;
            _HideHand(0);
            _HideHand(1);
        }

        public void _HideHand(int handSlot)
        {
            EnsureInitialized();
            _feedbackExplicitlySet = true;
            if (handSlot < 0 || handSlot > 1) return;

            if (_lasers[handSlot] != null) _lasers[handSlot].enabled = false;
            if (_dots[handSlot] != null) _dots[handSlot].gameObject.SetActive(false);
            if (_tooltipRoots[handSlot] != null) _tooltipRoots[handSlot].gameObject.SetActive(false);
        }

        public void _UpdateLaser(
            int handSlot,
            bool visible,
            Vector3 worldOrigin,
            Vector3 worldEnd,
            bool showDot,
            byte visualState)
        {
            EnsureInitialized();
            _feedbackExplicitlySet = true;
            if (handSlot < 0 || handSlot > 1) return;

            LineRenderer line = _lasers[handSlot];
            if (line != null)
            {
                line.enabled = visible;
                if (visible)
                {
                    line.SetPosition(0, worldOrigin);
                    line.SetPosition(1, worldEnd);

                    Color col = idlePanelRayColor;
                    if (visualState == LaserStateHover) col = hoverRayColor;
                    else if (visualState == LaserStateLocked) col = lockedRayColor;

                    line.startColor = col;
                    line.endColor = col;
                }
            }

            Transform dot = _dots[handSlot];
            if (dot != null)
            {
                bool dotVisible = visible && showDot;
                dot.gameObject.SetActive(dotVisible);
                if (dotVisible)
                {
                    dot.position = worldEnd;
                }
            }
        }

        public void _ShowTooltip(
            int handSlot,
            Vector3 anchorWorldPos,
            Vector3 headWorldPos,
            Vector3 headUp,
            string displayName,
            string valueDisplay,
            byte controlKind,
            bool guardOpen,
            string gestureOverrideHint)
        {
            EnsureInitialized();
            _feedbackExplicitlySet = true;
            if (handSlot < 0 || handSlot > 1) return;

            Transform root = _tooltipRoots[handSlot];
            if (root != null)
            {
                root.gameObject.SetActive(true);
                ApplyTooltipPose(handSlot, root, anchorWorldPos, headWorldPos, headUp);
            }

            TextMeshProUGUI title = _titles[handSlot];
            if (title != null)
            {
                title.text = string.IsNullOrEmpty(displayName) ? "CONTROL" : displayName;
            }

            TextMeshProUGUI val = _values[handSlot];
            if (val != null)
            {
                bool hasValue = !string.IsNullOrEmpty(valueDisplay);
                val.gameObject.SetActive(hasValue);
                val.text = hasValue ? valueDisplay : "";
            }

            TextMeshProUGUI hint = _hints[handSlot];
            if (hint != null)
            {
                hint.text = string.IsNullOrEmpty(gestureOverrideHint)
                    ? GetVrHintForKind(controlKind, guardOpen)
                    : gestureOverrideHint;
            }
        }

        public void _UpdateTooltipPose(int handSlot, Vector3 anchorWorldPos, Vector3 headWorldPos, Vector3 headUp)
        {
            EnsureInitialized();
            if (handSlot < 0 || handSlot > 1) return;

            Transform root = _tooltipRoots[handSlot];
            if (root != null && root.gameObject.activeSelf)
            {
                ApplyTooltipPose(handSlot, root, anchorWorldPos, headWorldPos, headUp);
            }
        }

        public void _HideTooltip(int handSlot)
        {
            EnsureInitialized();
            if (handSlot < 0 || handSlot > 1) return;

            if (_tooltipRoots[handSlot] != null)
            {
                _tooltipRoots[handSlot].gameObject.SetActive(false);
            }
        }

        private void ApplyTooltipPose(
            int handSlot,
            Transform root,
            Vector3 anchorWorldPos,
            Vector3 headWorldPos,
            Vector3 headUp)
        {
            Vector3 toHead = headWorldPos - anchorWorldPos;
            float dist = toHead.magnitude;
            Vector3 toHeadDir = dist > 0.001f ? (toHead / dist) : Vector3.back;
            Vector3 upDir = headUp.sqrMagnitude > 0.001f ? headUp.normalized : Vector3.up;

            Vector3 pos = anchorWorldPos + toHeadDir * tooltipTowardHeadOffset + upDir * tooltipUpOffset;
            root.position = pos;

            Vector3 awayFromHead = pos - headWorldPos;
            if (awayFromHead.sqrMagnitude > 1e-6f)
            {
                root.rotation = Quaternion.LookRotation(awayFromHead.normalized, upDir);
            }

            float refDist = Mathf.Max(tooltipReferenceDistance, 0.05f);
            float scaleFactor = Mathf.Clamp(dist / refDist, tooltipMinScale, tooltipMaxScale);
            root.localScale = _baseTooltipScales[handSlot] * scaleFactor;
        }

        private static string GetVrHintForKind(byte controlKind, bool guardOpen)
        {
            switch (controlKind)
            {
                case CockpitControlKinds.PushButton:
                    return "[Trigger] Press";
                case CockpitControlKinds.ToggleButton:
                    return "[Trigger] Toggle";
                case CockpitControlKinds.MultiSwitch:
                    return "[Twist] Switch  [Tap] Next";
                case CockpitControlKinds.RotaryEncoder:
                    return "[Hold + Twist] Adjust";
                case CockpitControlKinds.PushPullKnob:
                    return "[Twist] Turn  [Push / Pull]";
                case CockpitControlKinds.AxisLever:
                    return "[Hold + Drag] Move";
                case CockpitControlKinds.GuardedButton:
                    return guardOpen ? "[Tap] Activate  [Pull] Close Guard" : "[Trigger] Open Guard";
                default:
                    return "";
            }
        }
    }
}
