using System;
using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using VAU.V320NeoNext.CockpitVisuals.EditorOnly;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;

namespace VAU.V320NeoNext.Editor.CockpitVisuals
{
    public sealed class CockpitAnnunciatorBuildProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => -2000;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            BakeAllInScene(scene);
        }

        public static void BakeAllInScene(Scene scene)
        {
            if (!scene.IsValid()) return;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CockpitAnnunciatorAuthoring[] authorings = roots[i].GetComponentsInChildren<CockpitAnnunciatorAuthoring>(true);
                for (int j = 0; j < authorings.Length; j++)
                {
                    Bake(authorings[j], true);
                }
            }
        }

        public static int AutoExtractMissingUvRects(CockpitAnnunciatorAuthoring authoring)
        {
            if (authoring == null || authoring.rigRoot == null || authoring.profile == null || authoring.profile.entries == null)
            {
                return 0;
            }

            CockpitAnnunciatorProfile profile = authoring.profile;
            CockpitAnnunciatorRendererEntry[] entries = profile.entries;
            int updatedCount = 0;
            bool recordedUndo = false;

            for (int i = 0; i < entries.Length; i++)
            {
                CockpitAnnunciatorRendererEntry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.rendererPath)) continue;

                bool needChan0 = IsEmptyRect(entry.chan0Rect);
                bool needChan1 = entry.chan1 != null && entry.chan1.enabled && IsEmptyRect(entry.chan1Rect);
                if (!needChan0 && !needChan1) continue;

                Transform target = authoring.rigRoot.Find(entry.rendererPath);
                MeshRenderer renderer = target != null ? target.GetComponent<MeshRenderer>() : null;
                if (renderer == null)
                {
                    Debug.LogWarning($"[CockpitAnnunciator] Renderer not found for path '{entry.rendererPath}'.", profile);
                    continue;
                }

                if (!CockpitAnnunciatorUvExtractor.TryExtract(
                        renderer,
                        entry.materialIndex,
                        out Vector4 extractedChan0,
                        out Vector4 extractedChan1,
                        out float suggestedBacklightScale))
                {
                    Debug.LogWarning($"[CockpitAnnunciator] Failed to extract UV rects for '{entry.rendererPath}' (submesh {entry.materialIndex}).", renderer);
                    continue;
                }

                if (!recordedUndo)
                {
                    Undo.RecordObject(profile, "Auto-Extract Cockpit Annunciator UV Rects");
                    recordedUndo = true;
                }

                bool entryChanged = false;
                if (needChan0)
                {
                    entry.chan0Rect = extractedChan0;
                    entry.backlightScale = suggestedBacklightScale;
                    entryChanged = true;
                }

                if (needChan1 || (needChan0 && IsEmptyRect(entry.chan1Rect) && !IsEmptyRect(extractedChan1)))
                {
                    entry.chan1Rect = extractedChan1;
                    entryChanged = true;
                }

                if (entryChanged)
                {
                    updatedCount++;
                }
            }

            if (updatedCount > 0)
            {
                EditorUtility.SetDirty(profile);
            }

            return updatedCount;
        }

        public static bool Bake(CockpitAnnunciatorAuthoring authoring, bool logErrors)
        {
            if (authoring == null)
            {
                if (logErrors) Debug.LogError("[CockpitAnnunciator] Authoring component is null.");
                return false;
            }

            if (authoring.controller == null)
            {
                if (logErrors) Debug.LogError($"[CockpitAnnunciator] Controller is not assigned on '{authoring.name}'.", authoring);
                return false;
            }

            if (authoring.rigRoot == null)
            {
                if (logErrors) Debug.LogError($"[CockpitAnnunciator] Rig root is not assigned on '{authoring.name}'.", authoring);
                return false;
            }

            if (authoring.profile == null)
            {
                if (logErrors) Debug.LogError($"[CockpitAnnunciator] Profile is not assigned on '{authoring.name}'.", authoring);
                return false;
            }

            CockpitAnnunciatorRendererEntry[] entries = authoring.profile.entries;
            int entryCount = entries != null ? entries.Length : 0;

            List<MeshRenderer> renderers = new List<MeshRenderer>(entryCount);
            List<int> materialIndices = new List<int>(entryCount);
            List<Vector4> chan0Rects = new List<Vector4>(entryCount);
            List<Vector4> chan1Rects = new List<Vector4>(entryCount);
            List<float> backlightScales = new List<float>(entryCount);

            List<string> ruleIds = new List<string>(entryCount * 2);
            List<int> ruleRendererIndices = new List<int>(entryCount * 2);
            List<byte> ruleChannelSlots = new List<byte>(entryCount * 2);
            List<byte> ruleBusTypes = new List<byte>(entryCount * 2);
            List<int> ruleBusDataIds = new List<int>(entryCount * 2);
            List<byte> ruleConditions = new List<byte>(entryCount * 2);
            List<int> ruleCompareInts = new List<int>(entryCount * 2);
            List<float> ruleCompareFloats = new List<float>(entryCount * 2);
            List<float> ruleOnIntensities = new List<float>(entryCount * 2);
            List<float> ruleOffIntensities = new List<float>(entryCount * 2);

            HashSet<int> subBools = new HashSet<int>();
            HashSet<int> subInts = new HashSet<int>();
            HashSet<int> subBytes = new HashSet<int>();
            HashSet<int> subFloats = new HashSet<int>();

            bool hasErrors = false;

            for (int i = 0; i < entryCount; i++)
            {
                CockpitAnnunciatorRendererEntry entry = entries[i];
                if (entry == null) continue;

                if (string.IsNullOrEmpty(entry.rendererPath))
                {
                    hasErrors = true;
                    if (logErrors) Debug.LogError($"[CockpitAnnunciator] Entry {i} has an empty rendererPath.", authoring.profile);
                    continue;
                }

                Transform target = authoring.rigRoot.Find(entry.rendererPath);
                MeshRenderer renderer = target != null ? target.GetComponent<MeshRenderer>() : null;
                if (renderer == null)
                {
                    hasErrors = true;
                    if (logErrors) Debug.LogError($"[CockpitAnnunciator] Entry {i}: MeshRenderer not found at '{entry.rendererPath}'.", authoring.profile);
                    continue;
                }

                Material[] mats = renderer.sharedMaterials;
                if (entry.materialIndex < 0 || mats == null || entry.materialIndex >= mats.Length)
                {
                    hasErrors = true;
                    if (logErrors) Debug.LogError($"[CockpitAnnunciator] Entry {i}: Invalid materialIndex {entry.materialIndex} on '{entry.rendererPath}'.", renderer);
                    continue;
                }

                int rendererIndex = renderers.Count;
                renderers.Add(renderer);
                materialIndices.Add(entry.materialIndex);
                chan0Rects.Add(entry.chan0Rect);
                chan1Rects.Add(entry.chan1Rect);
                backlightScales.Add(entry.backlightScale);

                if (entry.chan0 != null && entry.chan0.enabled && IsEmptyRect(entry.chan0Rect) && logErrors)
                {
                    Debug.LogWarning($"[CockpitAnnunciator] Entry {i} ('{entry.rendererPath}'): chan0 is enabled but chan0Rect is empty.", authoring.profile);
                }

                if (entry.chan1 != null && entry.chan1.enabled && IsEmptyRect(entry.chan1Rect) && logErrors)
                {
                    Debug.LogWarning($"[CockpitAnnunciator] Entry {i} ('{entry.rendererPath}'): chan1 is enabled but chan1Rect is empty.", authoring.profile);
                }

                if (!AppendBinding(
                        entry.chan0,
                        rendererIndex,
                        0,
                        entry.rendererPath,
                        authoring.profile,
                        logErrors,
                        ruleIds,
                        ruleRendererIndices,
                        ruleChannelSlots,
                        ruleBusTypes,
                        ruleBusDataIds,
                        ruleConditions,
                        ruleCompareInts,
                        ruleCompareFloats,
                        ruleOnIntensities,
                        ruleOffIntensities,
                        subBools,
                        subInts,
                        subBytes,
                        subFloats))
                {
                    hasErrors = true;
                }

                if (!AppendBinding(
                        entry.chan1,
                        rendererIndex,
                        1,
                        entry.rendererPath,
                        authoring.profile,
                        logErrors,
                        ruleIds,
                        ruleRendererIndices,
                        ruleChannelSlots,
                        ruleBusTypes,
                        ruleBusDataIds,
                        ruleConditions,
                        ruleCompareInts,
                        ruleCompareFloats,
                        ruleOnIntensities,
                        ruleOffIntensities,
                        subBools,
                        subInts,
                        subBytes,
                        subFloats))
                {
                    hasErrors = true;
                }
            }

            CockpitAnnunciatorController controller = authoring.controller;
            controller.renderers = renderers.ToArray();
            controller.materialIndices = materialIndices.ToArray();
            controller.chan0Rects = chan0Rects.ToArray();
            controller.chan1Rects = chan1Rects.ToArray();
            controller.backlightScales = backlightScales.ToArray();

            controller.ruleIds = ruleIds.ToArray();
            controller.ruleRendererIndices = ruleRendererIndices.ToArray();
            controller.ruleChannelSlots = ruleChannelSlots.ToArray();
            controller.ruleBusTypes = ruleBusTypes.ToArray();
            controller.ruleBusDataIds = ruleBusDataIds.ToArray();
            controller.ruleConditions = ruleConditions.ToArray();
            controller.ruleCompareInts = ruleCompareInts.ToArray();
            controller.ruleCompareFloats = ruleCompareFloats.ToArray();
            controller.ruleOnIntensities = ruleOnIntensities.ToArray();
            controller.ruleOffIntensities = ruleOffIntensities.ToArray();

            controller.subscribedBoolIds = ToSortedArray(subBools);
            controller.subscribedIntIds = ToSortedArray(subInts);
            controller.subscribedByteIds = ToSortedArray(subBytes);
            controller.subscribedFloatIds = ToSortedArray(subFloats);

            EditorUtility.SetDirty(controller);
            if (!PrefabUtility.IsPartOfPrefabAsset(controller))
            {
                UdonSharpEditorUtility.CopyProxyToUdon(controller);
            }
            if (PrefabUtility.IsPartOfPrefabInstance(controller))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
            }

            return !hasErrors;
        }

        private static bool AppendBinding(
            CockpitAnnunciatorChannelBinding binding,
            int rendererIndex,
            byte channelSlot,
            string rendererPath,
            UnityEngine.Object context,
            bool logErrors,
            List<string> ruleIds,
            List<int> ruleRendererIndices,
            List<byte> ruleChannelSlots,
            List<byte> ruleBusTypes,
            List<int> ruleBusDataIds,
            List<byte> ruleConditions,
            List<int> ruleCompareInts,
            List<float> ruleCompareFloats,
            List<float> ruleOnIntensities,
            List<float> ruleOffIntensities,
            HashSet<int> subBools,
            HashSet<int> subInts,
            HashSet<int> subBytes,
            HashSet<int> subFloats)
        {
            if (binding == null || !binding.enabled) return true;

            byte resolvedBusType = (byte)binding.busType;
            int resolvedBusDataId = -1;

            switch (binding.condition)
            {
                case CockpitAnnunciatorCondition.FcuLocArmedOrActive:
                case CockpitAnnunciatorCondition.FcuApprArmedOrActive:
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode);
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode);
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode);
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.FcuExpedActive:
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.FcuAthrActive:
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise);
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.AutoBrakeDecelForMode:
                    subInts.Add((int)AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_Active);
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_ReachDecelTarget);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.Rmp1SelectedRadioPowered:
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn);
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.Rmp2SelectedRadioPowered:
                    subBools.Add((int)AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn);
                    subBytes.Add((int)AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio);
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                case CockpitAnnunciatorCondition.ManualOnly:
                    resolvedBusType = CockpitAnnunciatorBusTypes.None;
                    break;
                default:
                    if (!TryParseBusKey(binding.busType, binding.busDataKey, out resolvedBusDataId))
                    {
                        if (logErrors)
                        {
                            Debug.LogError($"[CockpitAnnunciator] '{rendererPath}' chan{channelSlot}: Invalid busDataKey '{binding.busDataKey}' for busType {binding.busType}.", context);
                        }
                        return false;
                    }

                    switch (binding.busType)
                    {
                        case CockpitAnnunciatorBusType.Bool:
                            subBools.Add(resolvedBusDataId);
                            break;
                        case CockpitAnnunciatorBusType.Int:
                            subInts.Add(resolvedBusDataId);
                            break;
                        case CockpitAnnunciatorBusType.Byte:
                            subBytes.Add(resolvedBusDataId);
                            break;
                        case CockpitAnnunciatorBusType.Float:
                            subFloats.Add(resolvedBusDataId);
                            break;
                    }
                    break;
            }

            ruleIds.Add(binding.ruleId ?? string.Empty);
            ruleRendererIndices.Add(rendererIndex);
            ruleChannelSlots.Add(channelSlot);
            ruleBusTypes.Add(resolvedBusType);
            ruleBusDataIds.Add(resolvedBusDataId);
            ruleConditions.Add((byte)binding.condition);
            ruleCompareInts.Add(binding.compareInt);
            ruleCompareFloats.Add(binding.compareFloat);
            ruleOnIntensities.Add(binding.onIntensity);
            ruleOffIntensities.Add(binding.offIntensity);
            return true;
        }

        private static bool TryParseBusKey(CockpitAnnunciatorBusType busType, string key, out int id)
        {
            id = -1;
            if (string.IsNullOrEmpty(key) || key == "Count") return false;

            switch (busType)
            {
                case CockpitAnnunciatorBusType.Bool:
                    if (Enum.TryParse(key, out AvionicsBusBoolDataIds boolId) && boolId != AvionicsBusBoolDataIds.Count)
                    {
                        id = (int)boolId;
                        return true;
                    }
                    return false;
                case CockpitAnnunciatorBusType.Int:
                    if (Enum.TryParse(key, out AvionicsBusIntDataIds intId) && intId != AvionicsBusIntDataIds.Count)
                    {
                        id = (int)intId;
                        return true;
                    }
                    return false;
                case CockpitAnnunciatorBusType.Byte:
                    if (Enum.TryParse(key, out AvionicsBusByteDataIds byteId) && byteId != AvionicsBusByteDataIds.Count)
                    {
                        id = (int)byteId;
                        return true;
                    }
                    return false;
                case CockpitAnnunciatorBusType.Float:
                    if (Enum.TryParse(key, out AvionicsBusFloatDataIds floatId) && floatId != AvionicsBusFloatDataIds.Count)
                    {
                        id = (int)floatId;
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        private static int[] ToSortedArray(HashSet<int> set)
        {
            int[] arr = new int[set.Count];
            set.CopyTo(arr);
            Array.Sort(arr);
            return arr;
        }

        private static bool IsEmptyRect(Vector4 r)
        {
            return r.z <= r.x || r.w <= r.y;
        }
    }

    [CustomEditor(typeof(CockpitAnnunciatorAuthoring))]
    public sealed class CockpitAnnunciatorAuthoringEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            CockpitAnnunciatorAuthoring authoring = (CockpitAnnunciatorAuthoring)target;
            EditorGUILayout.Space();

            if (GUILayout.Button("Auto-Extract Missing UV Rects"))
            {
                int updated = CockpitAnnunciatorBuildProcessor.AutoExtractMissingUvRects(authoring);
                Debug.Log($"[CockpitAnnunciator] Auto-extracted UV rects for {updated} entry(ies).", authoring);
            }

            if (GUILayout.Button("Bake & Validate Now"))
            {
                bool ok = CockpitAnnunciatorBuildProcessor.Bake(authoring, true);
                int rendererCount = authoring.controller != null && authoring.controller.renderers != null ? authoring.controller.renderers.Length : 0;
                int ruleCount = authoring.controller != null && authoring.controller.ruleRendererIndices != null ? authoring.controller.ruleRendererIndices.Length : 0;
                if (ok)
                {
                    Debug.Log($"[CockpitAnnunciator] Baked successfully: {rendererCount} renderer(s), {ruleCount} rule(s).", authoring);
                }
                else
                {
                    Debug.LogWarning($"[CockpitAnnunciator] Baked with errors: {rendererCount} renderer(s), {ruleCount} rule(s).", authoring);
                }
            }
        }
    }
}
