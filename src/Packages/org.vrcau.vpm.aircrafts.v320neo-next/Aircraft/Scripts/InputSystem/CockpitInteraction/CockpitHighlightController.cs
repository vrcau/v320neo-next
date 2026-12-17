using System;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction
{
    /// <summary>
    /// Drives the single shared HighlightRig parented under CockpitInteractionRoot.
    /// Switches between custom MeshFilter overlay and primitive collider-shape highlights.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CockpitHighlightController : UdonSharpBehaviour
    {
        public CockpitControlRegistry registry;
        public Transform cockpitInteractionRoot;

        [Header("Shared Highlight Rig Primitives")]
        public Transform highlightBox;
        public Transform highlightCylinder;
        public Transform highlightSphere;
        public MeshFilter highlightMeshOverlay;
        public MeshRenderer highlightMeshOverlayRenderer;

        [NonSerialized] private bool _highlightInitialized;
        [NonSerialized] private int _currentIndex = -1;
        [NonSerialized] private Transform _activeTransform;
        [NonSerialized] private bool _isDynamicFollow;

        private void Start()
        {
            if (!_highlightInitialized)
            {
                _HideHighlight();
            }
        }

        public void _ShowHighlight(int index)
        {
            _highlightInitialized = true;
            if (registry == null || cockpitInteractionRoot == null || index < 0 || index >= registry._GetControlCount())
            {
                _HideHighlight();
                return;
            }

            if (_currentIndex == index && _activeTransform != null) return;

            HideAllPrimitives();
            _currentIndex = index;

            byte shape = registry.highlightShapes[index];
            _isDynamicFollow = (registry.flags[index] & CockpitControlFlags.FollowTargetTransform) != 0
                               && registry.highlightFollowTargets != null
                               && registry.highlightFollowTargets[index] != null;

            if (shape == CockpitHighlightShapes.CustomMesh)
            {
                MeshFilter sourceMf = registry.highlightMeshes != null ? registry.highlightMeshes[index] : null;
                if (sourceMf != null && highlightMeshOverlay != null && highlightMeshOverlayRenderer != null)
                {
                    highlightMeshOverlay.sharedMesh = sourceMf.sharedMesh;
                    _activeTransform = highlightMeshOverlay.transform;
                    ApplyHighlightTransform(index, _activeTransform);
                    highlightMeshOverlayRenderer.enabled = true;
                    highlightMeshOverlay.gameObject.SetActive(true);
                    return;
                }

                // Fallback if mesh reference was missing
                shape = CockpitHighlightShapes.Box;
            }

            switch (shape)
            {
                case CockpitHighlightShapes.Box:
                    _activeTransform = highlightBox;
                    break;
                case CockpitHighlightShapes.Cylinder:
                    _activeTransform = highlightCylinder;
                    break;
                case CockpitHighlightShapes.Sphere:
                    _activeTransform = highlightSphere;
                    break;
                default:
                    _activeTransform = null;
                    break;
            }

            if (_activeTransform == null)
            {
                _currentIndex = -1;
                _isDynamicFollow = false;
                return;
            }

            ApplyHighlightTransform(index, _activeTransform);
            _activeTransform.gameObject.SetActive(true);
        }

        public void _HideHighlight()
        {
            _highlightInitialized = true;
            HideAllPrimitives();
            _currentIndex = -1;
            _activeTransform = null;
            _isDynamicFollow = false;
        }

        public void _UpdateDynamicHighlight()
        {
            if (!_isDynamicFollow || _currentIndex < 0 || _activeTransform == null || registry == null) return;
            ApplyHighlightTransform(_currentIndex, _activeTransform);
        }

        private void ApplyHighlightTransform(int index, Transform targetTransform)
        {
            if (_isDynamicFollow)
            {
                Transform follow = registry.highlightFollowTargets[index];
                if (follow != null)
                {
                    Vector3 worldPos = follow.TransformPoint(registry.highlightTargetLocalPositions[index]);
                    Quaternion worldRot = follow.rotation * registry.highlightTargetLocalRotations[index];

                    targetTransform.localPosition = cockpitInteractionRoot.InverseTransformPoint(worldPos);
                    targetTransform.localRotation = Quaternion.Inverse(cockpitInteractionRoot.rotation) * worldRot;
                    targetTransform.localScale = registry.highlightTargetLocalScales[index];
                    return;
                }
            }

            targetTransform.localPosition = registry.highlightLocalPositions[index];
            targetTransform.localRotation = registry.highlightLocalRotations[index];
            targetTransform.localScale = registry.highlightLocalScales[index];
        }

        private void HideAllPrimitives()
        {
            if (highlightBox != null) highlightBox.gameObject.SetActive(false);
            if (highlightCylinder != null) highlightCylinder.gameObject.SetActive(false);
            if (highlightSphere != null) highlightSphere.gameObject.SetActive(false);
            if (highlightMeshOverlay != null) highlightMeshOverlay.gameObject.SetActive(false);
            if (highlightMeshOverlayRenderer != null) highlightMeshOverlayRenderer.enabled = false;
        }
    }
}
