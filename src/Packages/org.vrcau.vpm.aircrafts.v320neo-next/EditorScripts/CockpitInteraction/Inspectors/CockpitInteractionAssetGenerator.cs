using System;
using System.IO;
using TMPro;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors
{
    public static class CockpitInteractionAssetGenerator
    {
        private const string AssetsRoot = "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/InputSystem/CockpitInteractionAssets";
        private const string ScriptsRoot = "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/InputSystem/CockpitInteraction";

        [MenuItem("Tools/VAU/Cockpit Interaction/Ensure U# Program Assets & Compile")]
        public static void EnsureProgramAssetsAndCompile()
        {
            string[] scriptPaths =
            {
                ScriptsRoot + "/CockpitControlRegistry.cs",
                ScriptsRoot + "/CockpitHighlightController.cs",
                ScriptsRoot + "/CockpitInteractionSoundPlayer.cs",
                ScriptsRoot + "/Handlers/McduControlHandler.cs",
                ScriptsRoot + "/Handlers/FcuControlHandler.cs",
                ScriptsRoot + "/Desktop/DesktopCockpitInteractor.cs",
                ScriptsRoot + "/Desktop/DesktopInteractionHudController.cs",
                ScriptsRoot + "/Desktop/DesktopInteractionStationBinder.cs",
            };

            int created = 0;
            foreach (string scriptPath in scriptPaths)
            {
                string assetPath = Path.ChangeExtension(scriptPath, ".asset");
                if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(assetPath) != null) continue;

                MonoScript monoScript = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
                if (monoScript == null)
                {
                    throw new Exception("[CockpitInteraction] MonoScript not found at " + scriptPath);
                }

                UdonSharpProgramAsset programAsset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                programAsset.sourceCsScript = monoScript;

                string tempPath = $"Assets/pkgUdon_{Guid.NewGuid():N}.asset";
                AssetDatabase.CreateAsset(programAsset, tempPath);
                string moveErr = AssetDatabase.MoveAsset(tempPath, assetPath);
                if (!string.IsNullOrEmpty(moveErr))
                {
                    AssetDatabase.DeleteAsset(tempPath);
                    throw new Exception($"[CockpitInteraction] Failed to move UdonSharpProgramAsset to {assetPath}: {moveErr}");
                }

                created++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            UdonSharpCompilerV1.CompileSync(new UdonSharpCompileOptions { IsEditorBuild = true });
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Verify zero compile errors across UdonSharp
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
            {
                throw new Exception("[CockpitInteraction] UdonSharp compile error detected after CompileSync. Check Editor log.");
            }
            foreach (string scriptPath in scriptPaths)
            {
                string assetPath = Path.ChangeExtension(scriptPath, ".asset");
                var pa = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(assetPath);
                if (pa == null)
                {
                    throw new Exception("[CockpitInteraction] Missing UdonSharpProgramAsset at " + assetPath);
                }
                if (pa.CompiledVersion <= 0)
                {
                    throw new Exception($"[CockpitInteraction] UdonSharpProgramAsset not compiled (CompiledVersion={pa.CompiledVersion}) at {assetPath}");
                }
            }

            Debug.Log($"[CockpitInteraction] U# Program Assets ready (created {created}), CompileAllCsPrograms succeeded.");
        }

        [MenuItem("Tools/VAU/Cockpit Interaction/Generate Default Assets")]
        public static void GenerateDefaultAssets()
        {
            EnsureProgramAssetsAndCompile();

            EnsureFolder(AssetsRoot + "/Materials");
            EnsureFolder(AssetsRoot + "/Prefabs");
            EnsureFolder(AssetsRoot + "/Prefabs/Desktop");

            Material boxMat = CreateOrLoadMaterial(
                AssetsRoot + "/Materials/M_CockpitHighlightBox.mat",
                "VAU/CockpitInteraction/HighlightBox");

            Material meshMat = CreateOrLoadMaterial(
                AssetsRoot + "/Materials/M_CockpitHighlightMesh.mat",
                "VAU/CockpitInteraction/HighlightMesh");

            CreateHighlightRigPrefab(boxMat, meshMat);
            CreateDesktopHudPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CockpitInteraction] Generated default Materials and Prefabs in " + AssetsRoot);
        }

        private static Material CreateOrLoadMaterial(string assetPath, string shaderName)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[CockpitInteraction] Shader not found: {shaderName}");
                return mat;
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static void CreateHighlightRigPrefab(Material boxMat, Material meshMat)
        {
            string prefabPath = AssetsRoot + "/Prefabs/CockpitHighlightRig.prefab";
            var root = new GameObject("CockpitHighlightRig");

            try
            {
                var ctrl = root.AddUdonSharpComponent<CockpitHighlightController>();

                Transform boxTr = CreatePrimitiveChild(root.transform, "HighlightBox", PrimitiveType.Cube, boxMat);
                Transform cylTr = CreatePrimitiveChild(root.transform, "HighlightCylinder", PrimitiveType.Cylinder, boxMat);
                Transform sphTr = CreatePrimitiveChild(root.transform, "HighlightSphere", PrimitiveType.Sphere, boxMat);

                var overlayGo = new GameObject("HighlightMeshOverlay");
                overlayGo.transform.SetParent(root.transform, false);
                var overlayMf = overlayGo.AddComponent<MeshFilter>();
                var overlayMr = overlayGo.AddComponent<MeshRenderer>();
                overlayMr.sharedMaterial = meshMat;
                overlayMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                overlayMr.receiveShadows = false;
                overlayMr.enabled = false;
                overlayGo.SetActive(false);

                ctrl.highlightBox = boxTr;
                ctrl.highlightCylinder = cylTr;
                ctrl.highlightSphere = sphTr;
                ctrl.highlightMeshOverlay = overlayMf;
                ctrl.highlightMeshOverlayRenderer = overlayMr;
                UdonSharpEditorUtility.CopyProxyToUdon(ctrl);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static Transform CreatePrimitiveChild(Transform parent, string name, PrimitiveType type, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);

            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            go.SetActive(false);
            return go.transform;
        }

        private static void CreateDesktopHudPrefab()
        {
            string prefabPath = AssetsRoot + "/Prefabs/Desktop/DesktopInteractionHud.prefab";
            var root = new GameObject("DesktopInteractionHud");

            try
            {
                var ctrl = root.AddUdonSharpComponent<DesktopInteractionHudController>();

                var canvasGo = new GameObject("Canvas");
                canvasGo.transform.SetParent(root.transform, false);
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;

                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                var normalGo = CreateCrosshairDot(canvasGo.transform, "CrosshairNormal", 5f, new Color(1f, 1f, 1f, 0.55f));
                var activeGo = CreateCrosshairDot(canvasGo.transform, "CrosshairActive", 8f, new Color(0.25f, 0.85f, 1f, 0.95f));
                activeGo.SetActive(false);

                var tooltipGo = new GameObject("TooltipPanel");
                tooltipGo.transform.SetParent(canvasGo.transform, false);
                var tooltipRect = tooltipGo.AddComponent<RectTransform>();
                tooltipRect.anchorMin = new Vector2(0.5f, 0.5f);
                tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
                tooltipRect.pivot = new Vector2(0.5f, 1f);
                tooltipRect.anchoredPosition = new Vector2(0f, -28f);
                tooltipRect.sizeDelta = new Vector2(360f, 82f);

                var bg = tooltipGo.AddComponent<Image>();
                bg.color = new Color(0.05f, 0.08f, 0.12f, 0.78f);
                bg.raycastTarget = false;

                var vlg = tooltipGo.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(12, 12, 8, 8);
                vlg.spacing = 2f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandHeight = false;

                var csf = tooltipGo.AddComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                TextMeshProUGUI titleTmp = CreateTmpLabel(tooltipGo.transform, "TitleText", 18f, FontStyles.Bold, new Color(0.95f, 0.98f, 1f, 1f));
                TextMeshProUGUI valueTmp = CreateTmpLabel(tooltipGo.transform, "ValueText", 15f, FontStyles.Normal, new Color(0.30f, 0.88f, 1f, 1f));
                TextMeshProUGUI hintTmp = CreateTmpLabel(tooltipGo.transform, "HintText", 13f, FontStyles.Normal, new Color(0.75f, 0.80f, 0.86f, 1f));

                tooltipGo.SetActive(false);
                canvasGo.SetActive(false);

                ctrl.hudRoot = canvasGo;
                ctrl.crosshairNormal = normalGo;
                ctrl.crosshairActive = activeGo;
                ctrl.tooltipPanel = tooltipGo;
                ctrl.titleText = titleTmp;
                ctrl.valueText = valueTmp;
                ctrl.hintText = hintTmp;
                UdonSharpEditorUtility.CopyProxyToUdon(ctrl);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreateCrosshairDot(Transform parent, string name, float size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(size, size);

            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static TextMeshProUGUI CreateTmpLabel(Transform parent, string name, float fontSize, FontStyles style, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
            string folderName = Path.GetFileName(assetFolderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
