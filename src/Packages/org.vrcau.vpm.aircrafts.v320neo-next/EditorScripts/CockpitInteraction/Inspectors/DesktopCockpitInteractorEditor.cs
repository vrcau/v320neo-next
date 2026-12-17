using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors
{
    [CustomEditor(typeof(DesktopCockpitInteractor))]
    public sealed class DesktopCockpitInteractorEditor : UnityEditor.Editor
    {
        private List<string> _lastIssues;
        private bool _hasValidated;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;

            base.OnInspectorGUI();

            var interactor = (DesktopCockpitInteractor)target;
            EditorGUILayout.Space(6f);

            int effectiveLayer = interactor.registry != null ? interactor.registry.proxyLayer : interactor.proxyLayer;
            if (effectiveLayer < 22 || effectiveLayer > 31)
            {
                EditorGUILayout.HelpBox(
                    $"Layer {effectiveLayer} is reserved by Unity/VRChat. Please use a custom layer between 22 and 31 (e.g. Layer 30).",
                    MessageType.Error);
            }
            else
            {
                string layerName = LayerMask.LayerToName(effectiveLayer);
                string displayLayer = string.IsNullOrEmpty(layerName) ? $"Layer {effectiveLayer}" : $"{effectiveLayer} ({layerName})";
                EditorGUILayout.LabelField("Effective Proxy Raycast Layer", displayLayer, EditorStyles.miniLabel);
            }

            if (GUILayout.Button("校验桌面代理配置 (Validate Desktop Proxy Setup)"))
            {
                _lastIssues = DesktopProxyCockpitBuilder.ValidateAircraft(interactor.registry, interactor);
                _hasValidated = true;
            }

            if (_hasValidated && _lastIssues != null)
            {
                if (_lastIssues.Count == 0)
                {
                    EditorGUILayout.HelpBox("Desktop proxy validation passed with 0 issues.", MessageType.Info);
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
