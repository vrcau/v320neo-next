using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.CockpitInteraction.EditorOnly;
using VAU.V320NeoNext.Editor.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Editor.InspectorEditor.Bus;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors
{
    [CustomEditor(typeof(CockpitControlAuthoring))]
    [CanEditMultipleObjects]
    public sealed class CockpitControlAuthoringEditor : UnityEditor.Editor
    {
        private SerializedProperty _displayName;
        private SerializedProperty _controlKind;
        private SerializedProperty _soundType;
        private SerializedProperty _bindingMode;

        private SerializedProperty _busDataKey;
        private SerializedProperty _secondaryBusEventKey;
        private SerializedProperty _guardBusDataKey;
        private SerializedProperty _minValue;
        private SerializedProperty _maxValue;
        private SerializedProperty _stepValue;
        private SerializedProperty _wrapAround;
        private SerializedProperty _holdable;
        private SerializedProperty _stateLabels;

        private SerializedProperty _handler;
        private SerializedProperty _handlerControlId;

        private SerializedProperty _legacyTarget;
        private SerializedProperty _legacyNetworkTarget;
        private SerializedProperty _legacyPrimaryEvent;
        private SerializedProperty _legacyPrimaryReleaseEvent;
        private SerializedProperty _legacySecondaryEvent;
        private SerializedProperty _legacyIncrementEvent;
        private SerializedProperty _legacyDecrementEvent;

        private SerializedProperty _overrideHighlightMesh;
        private SerializedProperty _followTargetTransform;
        private SerializedProperty _syncDynamicCollider;
        private SerializedProperty _dynamicFollowTarget;
        private SerializedProperty _disableSourceCollider;
        private SerializedProperty _vrDragAxis;
        private SerializedProperty _vrTwistAcceleration;

        private string _busSearch = "";
        private bool _showBusPicker;
        private int _pickingSlot;

        private void OnEnable()
        {
            _displayName = serializedObject.FindProperty("displayName");
            _controlKind = serializedObject.FindProperty("controlKind");
            _soundType = serializedObject.FindProperty("soundType");
            _bindingMode = serializedObject.FindProperty("bindingMode");

            _busDataKey = serializedObject.FindProperty("busDataKey");
            _secondaryBusEventKey = serializedObject.FindProperty("secondaryBusEventKey");
            _guardBusDataKey = serializedObject.FindProperty("guardBusDataKey");
            _minValue = serializedObject.FindProperty("minValue");
            _maxValue = serializedObject.FindProperty("maxValue");
            _stepValue = serializedObject.FindProperty("stepValue");
            _wrapAround = serializedObject.FindProperty("wrapAround");
            _holdable = serializedObject.FindProperty("holdable");
            _stateLabels = serializedObject.FindProperty("stateLabels");

            _handler = serializedObject.FindProperty("handler");
            _handlerControlId = serializedObject.FindProperty("handlerControlId");

            _legacyTarget = serializedObject.FindProperty("legacyTarget");
            _legacyNetworkTarget = serializedObject.FindProperty("legacyNetworkTarget");
            _legacyPrimaryEvent = serializedObject.FindProperty("legacyPrimaryEvent");
            _legacyPrimaryReleaseEvent = serializedObject.FindProperty("legacyPrimaryReleaseEvent");
            _legacySecondaryEvent = serializedObject.FindProperty("legacySecondaryEvent");
            _legacyIncrementEvent = serializedObject.FindProperty("legacyIncrementEvent");
            _legacyDecrementEvent = serializedObject.FindProperty("legacyDecrementEvent");

            _overrideHighlightMesh = serializedObject.FindProperty("overrideHighlightMesh");
            _followTargetTransform = serializedObject.FindProperty("followTargetTransform");
            _syncDynamicCollider = serializedObject.FindProperty("syncDynamicCollider");
            _dynamicFollowTarget = serializedObject.FindProperty("dynamicFollowTarget");
            _disableSourceCollider = serializedObject.FindProperty("disableSourceCollider");
            _vrDragAxis = serializedObject.FindProperty("vrDragAxis");
            _vrTwistAcceleration = serializedObject.FindProperty("vrTwistAcceleration");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawColliderWarning();

            EditorGUILayout.PropertyField(_displayName);
            EditorGUILayout.PropertyField(_controlKind);
            EditorGUILayout.PropertyField(_soundType);
            EditorGUILayout.PropertyField(_bindingMode);

            var kind = (CockpitControlKind)_controlKind.enumValueIndex;
            var mode = (CockpitBindingMode)_bindingMode.enumValueIndex;

            EditorGUILayout.Space(4f);

            if (kind == CockpitControlKind.PushButton)
            {
                EditorGUILayout.PropertyField(_holdable);
            }

            if (kind == CockpitControlKind.GuardedButton)
            {
                DrawBusKeyField(_guardBusDataKey, CockpitBindingMode.BusBool, "Guard Bus Key (Optional)", true, 1);
            }

            if (DesktopProxyCockpitBuilder.IsBusBinding(mode))
            {
                DrawBusBindingSection(mode, kind);
            }
            else if (mode == CockpitBindingMode.Handler)
            {
                EditorGUILayout.PropertyField(_handler);
                EditorGUILayout.PropertyField(_handlerControlId);
            }
            else if (mode == CockpitBindingMode.LegacyEvents)
            {
                EditorGUILayout.PropertyField(_legacyTarget);
                EditorGUILayout.PropertyField(_legacyNetworkTarget);
                EditorGUILayout.PropertyField(_legacyPrimaryEvent);
                if (kind == CockpitControlKind.PushButton)
                {
                    EditorGUILayout.PropertyField(_legacyPrimaryReleaseEvent);
                }
                EditorGUILayout.PropertyField(_legacySecondaryEvent);
                EditorGUILayout.PropertyField(_legacyIncrementEvent);
                EditorGUILayout.PropertyField(_legacyDecrementEvent);
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(_overrideHighlightMesh);
            EditorGUILayout.PropertyField(_followTargetTransform);
            EditorGUILayout.PropertyField(_syncDynamicCollider);
            if (_syncDynamicCollider.boolValue)
            {
                EditorGUILayout.PropertyField(_dynamicFollowTarget);
            }
            EditorGUILayout.PropertyField(_disableSourceCollider);

            if (kind == CockpitControlKind.RotaryEncoder || kind == CockpitControlKind.PushPullKnob)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(_vrTwistAcceleration);
            }

            if (kind == CockpitControlKind.AxisLever)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(_vrDragAxis);
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawColliderWarning()
        {
            if (targets.Length != 1) return;
            var auth = (CockpitControlAuthoring)target;
            if (auth.GetComponent<Collider>() == null)
            {
                EditorGUILayout.HelpBox("Missing Collider on this GameObject! A Collider is required for raycast proxy generation.", MessageType.Error);
            }
        }

        private void DrawBusBindingSection(CockpitBindingMode mode, CockpitControlKind kind)
        {
            if (DesktopProxyCockpitBuilder.IsBusEventBinding(mode))
            {
                DrawBusKeyField(_busDataKey, mode, "Primary Event Key", false, 0);
                DrawBusKeyField(_secondaryBusEventKey, mode, "Secondary Event Key (Optional)", true, 2);
                return;
            }

            DrawBusKeyField(_busDataKey, mode, "Bus Data Key", false, 0);

            if (mode == CockpitBindingMode.BusInt || mode == CockpitBindingMode.BusByte || mode == CockpitBindingMode.BusFloat)
            {
                EditorGUILayout.PropertyField(_minValue);
                EditorGUILayout.PropertyField(_maxValue);
                EditorGUILayout.PropertyField(_stepValue);
                if (mode != CockpitBindingMode.BusFloat)
                {
                    EditorGUILayout.PropertyField(_wrapAround);
                }
            }

            if (mode == CockpitBindingMode.BusBool || mode == CockpitBindingMode.BusInt || mode == CockpitBindingMode.BusByte)
            {
                EditorGUILayout.PropertyField(_stateLabels);
            }
        }

        private void DrawBusKeyField(SerializedProperty prop, CockpitBindingMode mode, string label, bool optional, int slot)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(prop, new GUIContent(label));
            if (GUILayout.Button("Pick", GUILayout.Width(48f)))
            {
                if (_showBusPicker && _pickingSlot == slot)
                {
                    _showBusPicker = false;
                }
                else
                {
                    _showBusPicker = true;
                    _pickingSlot = slot;
                    _busSearch = "";
                }
            }
            EditorGUILayout.EndHorizontal();

            if (!prop.hasMultipleDifferentValues)
            {
                string key = prop.stringValue;
                bool optionalEmpty = optional && string.IsNullOrEmpty(key);
                if (!optionalEmpty && !DesktopProxyCockpitBuilder.TryResolveBusKey(mode, key, out int resolvedId))
                {
                    EditorGUILayout.HelpBox($"Key '{key}' not found in {DesktopProxyCockpitBuilder.GetBusEnumType(mode)?.Name}.", MessageType.Error);
                }
                else if (!optionalEmpty && DesktopProxyCockpitBuilder.TryResolveBusKey(mode, key, out int id))
                {
                    EditorGUILayout.LabelField("Resolved Bus Index", id.ToString(), EditorStyles.miniLabel);
                }
            }

            if (_showBusPicker && _pickingSlot == slot)
            {
                DrawInlineBusPicker(prop, mode);
            }
        }

        private void DrawInlineBusPicker(SerializedProperty prop, CockpitBindingMode mode)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            _busSearch = EditorGUILayout.TextField("Search Key", _busSearch);

            int shown = 0;
            if (DesktopProxyCockpitBuilder.IsBusEventBinding(mode))
            {
                Type enumType = DesktopProxyCockpitBuilder.GetBusEnumType(mode);
                string[] names = enumType != null ? Enum.GetNames(enumType) : Array.Empty<string>();
                for (int i = 0; i < names.Length; i++)
                {
                    string name = names[i];
                    if (name == "Count") continue;
                    if (!string.IsNullOrEmpty(_busSearch) &&
                        name.IndexOf(_busSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    int id = (int)Enum.Parse(enumType, name, false);
                    if (GUILayout.Button($"{name}  (#{id})", EditorStyles.miniButtonLeft))
                    {
                        prop.stringValue = name;
                        _showBusPicker = false;
                        GUI.FocusControl(null);
                        break;
                    }

                    shown++;
                    if (shown >= 15)
                    {
                        EditorGUILayout.LabelField("... narrow search to see more ...", EditorStyles.miniLabel);
                        break;
                    }
                }
            }
            else
            {
                int targetDataType = ToAvionicsDataType(mode);
                List<AvionicsBusEditorUtil.DataIdInfo> catalog = AvionicsBusEditorUtil.GetCatalog();

                for (int i = 0; i < catalog.Count; i++)
                {
                    AvionicsBusEditorUtil.DataIdInfo info = catalog[i];
                    if (info.DataType != targetDataType) continue;
                    if (!string.IsNullOrEmpty(_busSearch) &&
                        info.Name.IndexOf(_busSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    if (GUILayout.Button($"{info.Name}  (#{info.Id})", EditorStyles.miniButtonLeft))
                    {
                        prop.stringValue = info.Name;
                        _showBusPicker = false;
                        GUI.FocusControl(null);
                        break;
                    }

                    shown++;
                    if (shown >= 15)
                    {
                        EditorGUILayout.LabelField("... narrow search to see more ...", EditorStyles.miniLabel);
                        break;
                    }
                }
            }

            if (shown == 0)
            {
                EditorGUILayout.LabelField("No matching keys.", EditorStyles.miniLabel);
            }

            EditorGUILayout.EndVertical();
        }

        private static int ToAvionicsDataType(CockpitBindingMode mode)
        {
            switch (mode)
            {
                case CockpitBindingMode.BusFloat: return (int)AvionicsBusDataType.Float;
                case CockpitBindingMode.BusInt: return (int)AvionicsBusDataType.Int;
                case CockpitBindingMode.BusBool: return (int)AvionicsBusDataType.Bool;
                case CockpitBindingMode.BusByte: return (int)AvionicsBusDataType.Byte;
                default: return -1;
            }
        }
    }
}
