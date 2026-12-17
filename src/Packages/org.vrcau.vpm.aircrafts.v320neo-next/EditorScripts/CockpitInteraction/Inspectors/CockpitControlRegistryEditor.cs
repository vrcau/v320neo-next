using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.CockpitInteraction.EditorOnly;
using VAU.V320NeoNext.Editor.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors
{
    [CustomEditor(typeof(CockpitControlRegistry))]
    public sealed class CockpitControlRegistryEditor : UnityEditor.Editor
    {
        private List<string> _lastIssues;
        private bool _hasValidated;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;

            base.OnInspectorGUI();

            var registry = (CockpitControlRegistry)target;
            EditorGUILayout.Space(6f);

            if (registry.cockpitInteractionRoot != null)
            {
                int authoredControls = registry.cockpitInteractionRoot.GetComponentsInChildren<CockpitControlAuthoring>(true).Length;
                int authoredOccluders = registry.cockpitInteractionRoot.GetComponentsInChildren<CockpitOcclusionAuthoring>(true).Length;
                EditorGUILayout.HelpBox(
                    $"Authored Controls: {authoredControls}   |   Authored Occluders: {authoredOccluders}\n" +
                    $"Baked Controls: {registry._GetControlCount()}",
                    MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("Assign cockpitInteractionRoot to enable build-time control baking.", MessageType.Warning);
            }

            if (registry.proxyLayer < 22 || registry.proxyLayer > 31)
            {
                EditorGUILayout.HelpBox(
                    $"Layer {registry.proxyLayer} is reserved by Unity/VRChat. Please use a custom layer between 22 and 31 (e.g. Layer 30).",
                    MessageType.Error);
            }
            else
            {
                string layerName = LayerMask.LayerToName(registry.proxyLayer);
                string displayLayer = string.IsNullOrEmpty(layerName) ? $"Layer {registry.proxyLayer}" : $"{registry.proxyLayer} ({layerName})";
                EditorGUILayout.LabelField("Shared Proxy Raycast Layer", displayLayer, EditorStyles.miniLabel);
            }

            if (GUILayout.Button("校验配置 (Validate Controls, Bus Keys & Interactors)"))
            {
                DesktopCockpitInteractor interactor = registry.transform.root != null
                    ? registry.transform.root.GetComponentInChildren<DesktopCockpitInteractor>(true)
                    : null;
                VrCockpitInteractor vrInteractor = registry.transform.root != null
                    ? registry.transform.root.GetComponentInChildren<VrCockpitInteractor>(true)
                    : null;
                _lastIssues = DesktopProxyCockpitBuilder.ValidateAircraft(registry, interactor, vrInteractor);
                _hasValidated = true;
            }

            if (_hasValidated && _lastIssues != null)
            {
                if (_lastIssues.Count == 0)
                {
                    EditorGUILayout.HelpBox("Validation passed with 0 issues.", MessageType.Info);
                }
                else
                {
                    for (int i = 0; i < _lastIssues.Count; i++)
                    {
                        MessageType mt = _lastIssues[i].StartsWith("[Warning]") ? MessageType.Warning : MessageType.Error;
                        EditorGUILayout.HelpBox(_lastIssues[i], mt);
                    }
                }
            }
        }
    }
}
