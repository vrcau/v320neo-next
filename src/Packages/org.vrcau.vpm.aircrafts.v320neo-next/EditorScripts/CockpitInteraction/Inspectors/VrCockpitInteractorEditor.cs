using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors
{
    [CustomEditor(typeof(VrCockpitInteractor))]
    public sealed class VrCockpitInteractorEditor : UnityEditor.Editor
    {
        private List<string> _lastIssues;
        private bool _hasValidated;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;

            base.OnInspectorGUI();

            var vrInteractor = (VrCockpitInteractor)target;
            EditorGUILayout.Space(6f);

            if (vrInteractor.registry != null)
            {
                int layer = vrInteractor.registry.proxyLayer;
                if (layer < 22 || layer > 31)
                {
                    EditorGUILayout.HelpBox(
                        $"Registry proxyLayer {layer} is reserved by Unity/VRChat. Use a custom layer between 22 and 31.",
                        MessageType.Error);
                }
                else
                {
                    string layerName = LayerMask.LayerToName(layer);
                    string displayLayer = string.IsNullOrEmpty(layerName) ? $"Layer {layer}" : $"{layer} ({layerName})";
                    EditorGUILayout.LabelField("Shared Proxy Raycast Layer", displayLayer, EditorStyles.miniLabel);
                }
            }

            if (GUILayout.Button("校验 VR 交互配置 (Validate VR Cockpit Setup)"))
            {
                _lastIssues = DesktopProxyCockpitBuilder.ValidateAircraft(vrInteractor.registry, null, vrInteractor);
                AddVrSpecificChecks(vrInteractor, _lastIssues);
                _hasValidated = true;
            }

            if (_hasValidated && _lastIssues != null)
            {
                if (_lastIssues.Count == 0)
                {
                    EditorGUILayout.HelpBox("VR cockpit interaction validation passed with 0 issues.", MessageType.Info);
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

        private static void AddVrSpecificChecks(VrCockpitInteractor vrInteractor, List<string> issues)
        {
            if (vrInteractor.feedbackController == null)
            {
                issues.Add("[Warning] VrCockpitInteractor.feedbackController is not assigned (laser rays and world-space tooltips will be disabled).");
            }

            if (vrInteractor.highlightControllerLeft == null && vrInteractor.highlightControllerRight == null)
            {
                issues.Add("[Warning] Neither highlightControllerLeft nor highlightControllerRight is assigned.");
            }
            else if (vrInteractor.highlightControllerLeft == null || vrInteractor.highlightControllerRight == null)
            {
                issues.Add("[Warning] Only one hand CockpitHighlightController is assigned. Observer BothHands mode requires both Left and Right rigs.");
            }

            if (vrInteractor.brakeAndApTriggerAction == null)
            {
                issues.Add("[Warning] brakeAndApTriggerAction is not assigned (left-hand trigger clicks will not suppress BrakeAndAutoPilotDisconnectTriggerAction).");
            }

            if (vrInteractor.reverserTriggerAction == null)
            {
                issues.Add("[Warning] reverserTriggerAction is not assigned (right-hand trigger clicks will not suppress ReverserAndAutoThrustSpeedTriggerAction).");
            }
        }
    }
}
