using System;
using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Editor.Instruments
{
    [InitializeOnLoad]
    public sealed class InstrumentPlayModeMaterialCloner : IProcessSceneWithReport
    {
        private static readonly List<Material> ClonedMaterials = new List<Material>();

        static InstrumentPlayModeMaterialCloner()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public int callbackOrder => -1500;

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;

            for (int i = 0; i < ClonedMaterials.Count; i++)
            {
                Material mat = ClonedMaterials[i];
                if (mat != null)
                {
                    UnityEngine.Object.DestroyImmediate(mat);
                }
            }

            ClonedMaterials.Clear();
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null || BuildPipeline.isBuildingPlayer || !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            var scopedGroups = new Dictionary<Transform, List<AbstractDisplayUnit>>();
            var unscopedUnits = new List<AbstractDisplayUnit>();

            for (int i = 0; i < roots.Length; i++)
            {
                AbstractDisplayUnit[] units = roots[i].GetComponentsInChildren<AbstractDisplayUnit>(true);
                for (int j = 0; j < units.Length; j++)
                {
                    AbstractDisplayUnit du = units[j];
                    if (du == null) continue;

                    AvionicsBus bus = du.GetComponentInParent<AvionicsBus>(true);
                    if (bus != null)
                    {
                        Transform scope = bus.transform;
                        if (!scopedGroups.TryGetValue(scope, out List<AbstractDisplayUnit> list))
                        {
                            list = new List<AbstractDisplayUnit>();
                            scopedGroups.Add(scope, list);
                        }
                        list.Add(du);
                    }
                    else
                    {
                        unscopedUnits.Add(du);
                    }
                }
            }

            foreach (KeyValuePair<Transform, List<AbstractDisplayUnit>> pair in scopedGroups)
            {
                var cloneMap = new Dictionary<Material, Material>();
                List<AbstractDisplayUnit> units = pair.Value;
                for (int i = 0; i < units.Count; i++)
                {
                    CloneUnitMaterials(units[i], cloneMap);
                }

                if (cloneMap.Count > 0)
                {
                    RemapHierarchy(pair.Key, cloneMap);
                }
            }

            if (unscopedUnits.Count > 0)
            {
                var unscopedCloneMap = new Dictionary<Material, Material>();
                for (int i = 0; i < unscopedUnits.Count; i++)
                {
                    CloneUnitMaterials(unscopedUnits[i], unscopedCloneMap);
                }

                if (unscopedCloneMap.Count > 0)
                {
                    for (int i = 0; i < roots.Length; i++)
                    {
                        RemapHierarchy(roots[i].transform, unscopedCloneMap);
                    }
                }
            }
        }

        private static void CloneUnitMaterials(AbstractDisplayUnit du, Dictionary<Material, Material> cloneMap)
        {
            bool hasBackingUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(du) != null;
            if (hasBackingUdon)
            {
                UdonSharpEditorUtility.CopyUdonToProxy(du);
            }

            var so = new SerializedObject(du);
            SerializedProperty prop = so.GetIterator();
            bool enterChildren = true;
            bool changed = false;

            while (prop.Next(enterChildren))
            {
                enterChildren = prop.propertyType == SerializedPropertyType.Generic;
                if (prop.name == "m_Script") continue;

                if (prop.propertyType == SerializedPropertyType.ObjectReference &&
                    prop.objectReferenceValue is Material srcMat &&
                    IsCloneableMaterialAsset(srcMat))
                {
                    if (!cloneMap.TryGetValue(srcMat, out Material clone))
                    {
                        clone = new Material(srcMat);
                        clone.name = srcMat.name + " (PlayMode Clone)";
                        cloneMap.Add(srcMat, clone);
                        ClonedMaterials.Add(clone);
                    }

                    prop.objectReferenceValue = clone;
                    changed = true;
                }
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(du);
                if (hasBackingUdon)
                {
                    UdonSharpEditorUtility.CopyProxyToUdon(du);
                }
            }
        }

        private static bool IsCloneableMaterialAsset(Material mat)
        {
            if (mat == null || !EditorUtility.IsPersistent(mat)) return false;
            string assetPath = AssetDatabase.GetAssetPath(mat);
            return !string.IsNullOrEmpty(assetPath) && assetPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase);
        }

        private static void RemapHierarchy(Transform root, Dictionary<Material, Material> cloneMap)
        {
            Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic g = graphics[i];
                if (g == null) continue;
                Material m = g.material;
                if (m != null && cloneMap.TryGetValue(m, out Material cloned))
                {
                    g.material = cloned;
                }
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material[] shared = r.sharedMaterials;
                bool dirty = false;
                for (int j = 0; j < shared.Length; j++)
                {
                    Material m = shared[j];
                    if (m != null && cloneMap.TryGetValue(m, out Material cloned))
                    {
                        shared[j] = cloned;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    r.sharedMaterials = shared;
                }
            }
        }
    }
}
