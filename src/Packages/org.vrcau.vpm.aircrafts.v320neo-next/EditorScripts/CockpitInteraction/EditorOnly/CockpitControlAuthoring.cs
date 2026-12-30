using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VRC.SDKBase;

namespace VAU.V320NeoNext.CockpitInteraction.EditorOnly
{
    /// <summary>
    /// Editor-only authoring marker placed on cockpit control GameObjects alongside a Collider.
    /// Automatically stripped by VRChat SDK on build; baked into CockpitControlRegistry and
    /// near-origin DesktopProxyRoot by CockpitInteractionBuildProcessor.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CockpitControlAuthoring : MonoBehaviour, IEditorOnly
    {
        [Header("Identity & UI")]
        public string displayName;
        public CockpitControlKind controlKind = CockpitControlKind.ToggleButton;
        public CockpitSoundType soundType = CockpitSoundType.PushButton;

        [Header("Binding")]
        public CockpitBindingMode bindingMode = CockpitBindingMode.BusBool;

        [Tooltip("Enum member name from AvionicsBus*DataIds (resolved to int at build time).")]
        public string busDataKey;

        public string secondaryBusEventKey;

        [Tooltip("Optional AvionicsBusBoolDataIds member name for GuardedButton cover state.")]
        public string guardBusDataKey;

        public float minValue;
        public float maxValue = 1f;
        public float stepValue = 1f;
        public bool wrapAround;
        public bool holdable;

        [Tooltip("Pipe-separated state labels for HUD display, e.g. OFF|LOW|MED|MAX")]
        public string stateLabels;

        [Header("Handler Binding")]
        public AbstractCockpitControlHandler handler;
        public int handlerControlId;

        [Header("Legacy Events Binding")]
        public UdonSharpBehaviour legacyTarget;
        public CockpitLegacyNetworkTarget legacyNetworkTarget = CockpitLegacyNetworkTarget.Local;
        public string legacyPrimaryEvent;
        public string legacyPrimaryReleaseEvent;
        public string legacySecondaryEvent;
        public string legacyIncrementEvent;
        public string legacyDecrementEvent;

        [Header("Highlight & Collider")]
        [Tooltip("Optional independent MeshFilter for silhouette highlight; leave empty to use Collider shape.")]
        public MeshFilter overrideHighlightMesh;

        [Tooltip("Enable if the visual mesh or highlight target animates/rotates/slides at runtime.")]
        public bool followTargetTransform;

        [Tooltip("Enable only for controls whose Collider moves significantly at runtime (e.g. Flaps/Speedbrake/Thrust levers).")]
        public bool syncDynamicCollider;

        public Transform dynamicFollowTarget;

        [Tooltip("Disable source Collider at build time so it adds zero physics cost to the moving aircraft Rigidbody.")]
        public bool disableSourceCollider = true;

        [Header("VR Interaction")]
        [Tooltip("Optional lever drag direction in this control's local space (for AxisLever). Zero = aircraft forward (+Z of CockpitInteractionRoot).")]
        public Vector3 vrDragAxis = Vector3.zero;
        [Tooltip("Allow VR wrist-twist speed multiplier (5x / 10x) on this RotaryEncoder / PushPullKnob. Leave false for 1x precision.")]
        public bool vrTwistAcceleration;

        public string primaryPulseMotionId;
        public float primaryPulsePeak = 1f;
        public string secondaryPulseMotionId;
        public float secondaryPulsePeak;
    }
}
