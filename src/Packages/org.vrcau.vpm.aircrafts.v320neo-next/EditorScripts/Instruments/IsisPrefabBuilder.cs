using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Systems.Instruments.Isis;

namespace VAU.V320NeoNext.Editor.Instruments
{
    /// <summary>
    /// Builds ISIS materials and ISIS.prefab from generated contracts
    /// (IsisTextureMetrics + isis_layout.json + isis_import_manifest.json),
    /// and provides deterministic Editor RenderTexture QA capture.
    /// </summary>
    public static class IsisPrefabBuilder
    {
        private const string PkgRoot = "Packages/org.vrcau.vpm.aircrafts.v320neo-next";
        private const string InstrumentsRoot = PkgRoot + "/Aircraft/Scripts/Systems/Instruments";
        private const string IsisRoot = InstrumentsRoot + "/Isis";
        private const string TexDir = IsisRoot + "/Textures";
        private const string MatDir = IsisRoot + "/Materials";
        private const string PrefabPath = IsisRoot + "/ISIS.prefab";
        private const string SharedRtPath = PkgRoot + "/Aircraft/InstrumentInCamera/FlightInstrument/FlightInstrumentRenderTexture.renderTexture";
        private const string LayoutJsonPath = TexDir + "/isis_layout.json";
        private const string CommonFontsDir = InstrumentsRoot + "/Common/Fonts";
        private const string LegacyFontsDir = PkgRoot + "/Aircraft/Scripts/Systems/LegacyInstrument/Font";
        private const string FontGlyphCharset = "0123456789.-+ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz: /";

        // EIS2 palette matching instrument spec
        private static readonly Color EisGreen = new Color(0x3F / 255f, 0xFF / 255f, 0x43 / 255f, 1f);
        private static readonly Color EisCyan = new Color(0x30 / 255f, 0xFF / 255f, 0xFF / 255f, 1f);
        private static readonly Color EisYellow = new Color(0xFF / 255f, 0xE0 / 255f, 0x00 / 255f, 1f);
        private static readonly Color EisRed = new Color(1.0f, 0.0f, 0.0f, 1.0f);

        private const int InstrumentLayer = 12;

        [Serializable]
        private class LayoutRoot
        {
            public string instrument;
            public int schemaVersion;
            public LayoutCanvas canvas;
            public LayoutElements elements;
        }

        [Serializable]
        private class LayoutCanvas
        {
            public float width;
            public float height;
        }

        [Serializable]
        private class LayoutElements
        {
            public LayoutElement adi;
            public LayoutElement speedTape;
            public LayoutElement altTape;
            public LayoutElement altBox;
            public LayoutElement spdRefTri;
            public LayoutElement aircraftFixed;
            public LayoutElement rollScaleArc;
            public LayoutElement rollIndex;
            public LayoutElement slipTrapezoid;
            public LayoutElement locBar;
            public LayoutElement gsBar;
            public LayoutElement machLabel;
            public LayoutElement baroLabel;
            public LayoutElement initAtt;
            public LayoutElement initSpd;
            public LayoutElement initAlt;
            public LayoutElement initTimer;
        }

        [Serializable]
        private class LayoutElement
        {
            public LayoutRect topLeft;
            public LayoutUnityCenter unityCenter;
            public float arcRadius;
            public float sagitta;
            public float pivotX;
            public float pivotY;
            public float ladderTopClipPx;
        }

        [Serializable]
        private class LayoutRect
        {
            public float x;
            public float y;
            public float w;
            public float h;
        }

        [Serializable]
        private class LayoutUnityCenter
        {
            public float anchoredX;
            public float anchoredY;
            public float width;
            public float height;
        }

        [MenuItem("V320neo/Instruments/Build ISIS Prefab & Materials")]
        public static void BuildIsisPrefabAndMaterials()
        {
            EnsureFolder(IsisRoot);
            EnsureFolder(MatDir);

            // 1) Ensure textures are imported cleanly according to manifest (including dynamic 4096 height!)
            InstrumentTexturePostprocessor.ReimportAllFromManifests();

            LayoutRoot layout = LoadLayout();
            if (layout == null || layout.elements == null)
            {
                Debug.LogError("[IsisPrefabBuilder] Failed to parse layout contract: " + LayoutJsonPath);
                return;
            }

            // 2) Load textures and atlas sprites
            Texture2D pitchTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_PitchLadder.png");
            Texture2D speedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_SpeedTape.png");
            Texture2D altTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_AltTape_Drum.png");
            Dictionary<string, Sprite> atlas = LoadSprites(TexDir + "/ISIS_Symbols_Atlas.png");

            // 3) Create / update unique materials for this DU instance
            Material adiMat = CreateOrUpdateMaterial(MatDir + "/ISIS_ADI.mat", "V320neo/Instruments/ADI");
            Material speedMat = CreateOrUpdateMaterial(MatDir + "/ISIS_SpeedTape.mat", "V320neo/Instruments/LinearTape");
            Material altTapeMat = CreateOrUpdateMaterial(MatDir + "/ISIS_AltTapeDrum.mat", "V320neo/Instruments/AltTapeDrum");
            Material altDrum20Mat = CreateOrUpdateMaterial(MatDir + "/ISIS_AltDrum20.mat", "V320neo/Instruments/AltTapeDrum");
            Material screenMat = CreateOrUpdateMaterial(MatDir + "/ISIS_Screen.mat", "V320neo/Instruments/Screen");

            ConfigureAdiMaterial(adiMat, pitchTex, layout.elements.adi);
            ConfigureSpeedTapeMaterial(speedMat, speedTex);
            ConfigureAltTapeMaterial(altTapeMat, altTex);
            ConfigureAltDrum20Material(altDrum20Mat, altTex);
            ConfigureScreenMaterial(screenMat);

            // 4) Auto-bake or load static B612 / B612Mono TMP_FontAssets (includes lowercase 's' for INIT/ATT timers)
            TMP_FontAsset uiFont = GetOrBakeStaticFont("B612-Regular");
            TMP_FontAsset monoFont = GetOrBakeStaticFont("B612Mono-Regular");

            // 5) Build C2 Dual-Canvas hierarchy
            GameObject root = new GameObject("ISIS");
            try
            {
                root.layer = InstrumentLayer;
                RectTransform rootRt = root.AddComponent<RectTransform>();
                rootRt.sizeDelta = new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight);
                rootRt.anchorMin = new Vector2(0.5f, 0.5f);
                rootRt.anchorMax = new Vector2(0.5f, 0.5f);
                rootRt.pivot = new Vector2(0.5f, 0.5f);
                rootRt.anchoredPosition = Vector2.zero;

                // StaticCanvas (pure black background plate; zero runtime mutations)
                GameObject staticCanvasGo = CreateCanvasChild(root.transform, "StaticCanvas", 0);
                CreateSolidImage(staticCanvasGo.transform, "BgPlate", Vector2.zero,
                    new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight), Color.black);

                // DynamicCanvas (Layer A shaders, Layer B dirty-checked transforms, Layer C TMP/flags)
                GameObject dynamicCanvasGo = CreateCanvasChild(root.transform, "DynamicCanvas", 1);
                Transform dyn = dynamicCanvasGo.transform;

                // Layer A: ADI sphere
                CreateRawImage(dyn, "ADI_Sphere", layout.elements.adi.unityCenter, adiMat);

                // Gated static ATT group (RollScaleArc + AircraftFixed hidden during INIT, ATT fail, cold dark)
                GameObject attStaticGroup = CreateRectGo(dyn, "ATT_StaticGroup", Vector2.zero,
                    new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight));
                CreateSpriteImage(attStaticGroup.transform, "RollScaleArc", layout.elements.rollScaleArc.unityCenter, atlas, "sym_roll_scale_arc");

                // Layer B: Roll index pivot centered on ADI attitude pivot + child rollIndex & slipTrapezoid
                LayoutElement adiEl = layout.elements.adi;
                Vector2 adiPivotUnity = new Vector2(
                    adiEl.pivotX - IsisTextureMetrics.CanvasWidth * 0.5f,
                    IsisTextureMetrics.CanvasHeight * 0.5f - adiEl.pivotY);

                GameObject rollPivotGo = CreateRectGo(dyn, "RollIndexPivot", adiPivotUnity, Vector2.zero);
                LayoutElement rollIdxEl = layout.elements.rollIndex;
                Vector2 rollIdxRel = new Vector2(
                    rollIdxEl.unityCenter.anchoredX - adiPivotUnity.x,
                    rollIdxEl.unityCenter.anchoredY - adiPivotUnity.y);
                CreateSpriteImage(rollPivotGo.transform, "RollIndex", rollIdxRel,
                    new Vector2(rollIdxEl.unityCenter.width, rollIdxEl.unityCenter.height), atlas, "sym_roll_index");

                LayoutElement slipEl = layout.elements.slipTrapezoid;
                Vector2 slipRel = new Vector2(
                    slipEl.unityCenter.anchoredX - adiPivotUnity.x,
                    slipEl.unityCenter.anchoredY - adiPivotUnity.y - 4.5f);
                GameObject slipGo = CreateSpriteImage(rollPivotGo.transform, "SlipTrapezoid", slipRel,
                    new Vector2(slipEl.unityCenter.width, slipEl.unityCenter.height), atlas, "sym_slip_trapezoid");

                // Layer A: Speed Tape (pure black background)
                CreateSolidImage(dyn, "SpeedTapeBg",
                    new Vector2(layout.elements.speedTape.unityCenter.anchoredX, layout.elements.speedTape.unityCenter.anchoredY),
                    new Vector2(layout.elements.speedTape.unityCenter.width, layout.elements.speedTape.unityCenter.height),
                    Color.black);
                CreateRawImage(dyn, "SpeedTape", layout.elements.speedTape.unityCenter, speedMat);

                // Layer A + B: Altitude Tape container + ticks + 5 pooled 500 ft labels
                LayoutUnityCenter altTapeUc = layout.elements.altTape.unityCenter;
                GameObject altTapeRoot = CreateRectGo(dyn, "AltTape",
                    new Vector2(altTapeUc.anchoredX, altTapeUc.anchoredY),
                    new Vector2(altTapeUc.width, altTapeUc.height));
                CreateSolidImage(altTapeRoot.transform, "AltTapeBg", Vector2.zero,
                    new Vector2(altTapeUc.width, altTapeUc.height),
                    Color.black);

                // Strip 0 is 68px wide inside the 256px alt atlas -> 1:1 left-aligned tick strip
                float strip0W = IsisTextureMetrics.AltTexWidth * (IsisTextureMetrics.AltStrip0MaxU - IsisTextureMetrics.AltStrip0MinU);
                CreateRawImage(altTapeRoot.transform, "AltTapeTicks",
                    new Vector2(-altTapeUc.width * 0.5f + strip0W * 0.5f, 0f),
                    new Vector2(strip0W, altTapeUc.height), altTapeMat);

                // 500 ft labels: tight beside ADI right edge (x = 408..484 -> localX = -48..+28, left-aligned)
                Transform[] altLabelTransforms = new Transform[5];
                TextMeshProUGUI[] altLabelTexts = new TextMeshProUGUI[5];
                for (int i = 0; i < 5; i++)
                {
                    TextMeshProUGUI tmp = CreateTmpText(altTapeRoot.transform, "AltLabel_" + i,
                        new Vector2(-6f, 0f), new Vector2(76f, 34f), monoFont, 31f, Color.white,
                        TextAlignmentOptions.MidlineLeft, "000");
                    altLabelTransforms[i] = tmp.transform;
                    altLabelTexts[i] = tmp;
                }

                // Gated static SPD group (SpeedRefTri)
                GameObject spdStaticGroup = CreateRectGo(dyn, "SPD_StaticGroup", Vector2.zero,
                    new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight));
                CreateSpriteImage(spdStaticGroup.transform, "SpeedRefTri", layout.elements.spdRefTri.unityCenter, atlas, "sym_spd_ref_tri");

                // Fixed aircraft symbol inside ATT static group (drawn above ADI/tape edges)
                CreateSpriteImage(attStaticGroup.transform, "AircraftFixed", layout.elements.aircraftFixed.unityCenter, atlas, "sym_aircraft_fixed");
                attStaticGroup.transform.SetAsLastSibling();

                // Stepped Altitude Readout Box (160x64 at x=320..480, drawn over altitude tape)
                LayoutUnityCenter altBoxUc = layout.elements.altBox.unityCenter;
                GameObject altBoxGo = CreateRectGo(dyn, "AltBox",
                    new Vector2(altBoxUc.anchoredX, altBoxUc.anchoredY),
                    new Vector2(altBoxUc.width, altBoxUc.height));

                // Gated static ALT group inside AltBox (AltBoxFrame + AltDrum20)
                GameObject altStaticGroup = CreateRectGo(altBoxGo.transform, "ALT_StaticGroup", Vector2.zero,
                    new Vector2(altBoxUc.width, altBoxUc.height));
                CreateSpriteImage(altStaticGroup.transform, "AltBoxFrame", Vector2.zero,
                    new Vector2(altBoxUc.width, altBoxUc.height), atlas, "sym_alt_box_yellow");
                CreateRawImage(altStaticGroup.transform, "AltDrum20",
                    new Vector2(50f, 0f), new Vector2(50f, 54f), altDrum20Mat);

                // Overflowing white N/E/G indicator on far left of AltBox (N/G overflow above/below yellow borders)
                GameObject altNegBadge = CreateTmpText(altBoxGo.transform, "AltNegBadge",
                    new Vector2(-65f, 2f), new Vector2(32f, 130f), monoFont, 34f, Color.white,
                    TextAlignmentOptions.Center, "N\nE\nG").gameObject;
                TextMeshProUGUI negTmp = altNegBadge.GetComponent<TextMeshProUGUI>();
                negTmp.overflowMode = TextOverflowModes.Overflow;
                negTmp.lineSpacing = 22f;
                altNegBadge.SetActive(false);

                // Left stepped compartment holds unsigned hundreds/thousands digits (no leading zeros)
                TextMeshProUGUI altHighDigitsText = CreateTmpText(altBoxGo.transform, "AltHighDigits",
                    new Vector2(-20f, 0f), new Vector2(88f, 44f), monoFont, 36f, EisGreen,
                    TextAlignmentOptions.MidlineRight, "360");

                // Layer B: Landing System LOC & G/S scales and full/half diamonds
                LayoutUnityCenter locUc = layout.elements.locBar.unityCenter;
                GameObject lsLocGroup = CreateRectGo(dyn, "LS_LocGroup",
                    new Vector2(locUc.anchoredX, locUc.anchoredY),
                    new Vector2(locUc.width, locUc.height));
                CreateSpriteImage(lsLocGroup.transform, "LocBar", Vector2.zero,
                    new Vector2(locUc.width, locUc.height), atlas, "sym_ls_loc_bar");
                GameObject lsLocDiamondGo = CreateRectGo(lsLocGroup.transform, "LocDiamond", Vector2.zero, new Vector2(28f, 28f));
                GameObject lsLocDiamondFull = CreateSpriteImage(lsLocDiamondGo.transform, "Full", Vector2.zero,
                    new Vector2(28f, 28f), atlas, "sym_ls_diamond_full");
                GameObject lsLocDiamondHalf = CreateSpriteImage(lsLocDiamondGo.transform, "Half", Vector2.zero,
                    new Vector2(28f, 28f), atlas, "sym_ls_diamond_half");
                lsLocDiamondHalf.SetActive(false);
                lsLocGroup.SetActive(false);

                LayoutUnityCenter gsUc = layout.elements.gsBar.unityCenter;
                GameObject lsGsGroup = CreateRectGo(dyn, "LS_GsGroup",
                    new Vector2(gsUc.anchoredX, gsUc.anchoredY),
                    new Vector2(gsUc.width, gsUc.height));
                CreateSpriteImage(lsGsGroup.transform, "GsBar", Vector2.zero,
                    new Vector2(gsUc.width, gsUc.height), atlas, "sym_ls_gs_bar");
                GameObject lsGsDiamondGo = CreateRectGo(lsGsGroup.transform, "GsDiamond", Vector2.zero, new Vector2(28f, 28f));
                GameObject lsGsDiamondFull = CreateSpriteImage(lsGsDiamondGo.transform, "Full", Vector2.zero,
                    new Vector2(28f, 28f), atlas, "sym_ls_diamond_full");
                GameObject lsGsDiamondHalf = CreateSpriteImage(lsGsDiamondGo.transform, "Half", Vector2.zero,
                    new Vector2(28f, 28f), atlas, "sym_ls_diamond_half");
                lsGsDiamondHalf.SetActive(false);
                lsGsGroup.SetActive(false);

                // Layer C: Mach & Baro labels
                LayoutUnityCenter machUc = layout.elements.machLabel.unityCenter;
                TextMeshProUGUI machText = CreateTmpText(dyn, "MachText",
                    new Vector2(machUc.anchoredX, machUc.anchoredY),
                    new Vector2(machUc.width, machUc.height),
                    monoFont, 28f, EisGreen, TextAlignmentOptions.Center, ".78");

                LayoutUnityCenter baroUc = layout.elements.baroLabel.unityCenter;
                TextMeshProUGUI baroText = CreateTmpText(dyn, "BaroText",
                    new Vector2(baroUc.anchoredX, baroUc.anchoredY),
                    new Vector2(baroUc.width, baroUc.height),
                    monoFont, 28f, EisCyan, TextAlignmentOptions.Center, "STD");

                // Layer C: Exact INIT Screen (yellow boxes, black B612Mono text)
                GameObject initGroup = CreateRectGo(dyn, "InitGroup", Vector2.zero,
                    new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight));
                CreateBannerBox(initGroup.transform, "Init_ATT", layout.elements.initAtt.unityCenter, EisYellow, Color.black, monoFont, 28f, "ATT");
                CreateBannerBox(initGroup.transform, "Init_SPD", layout.elements.initSpd.unityCenter, EisYellow, Color.black, monoFont, 28f, "SPD");
                CreateBannerBox(initGroup.transform, "Init_ALT", layout.elements.initAlt.unityCenter, EisYellow, Color.black, monoFont, 28f, "ALT");
                GameObject initTimerBox = CreateBannerBox(initGroup.transform, "Init_Timer", layout.elements.initTimer.unityCenter, EisYellow, Color.black, monoFont, 26f, "INIT  89s");
                TextMeshProUGUI initTimerText = initTimerBox.GetComponentInChildren<TextMeshProUGUI>(true);
                initGroup.SetActive(false);

                // Layer C: ATT Reset Banner (yellow box, black B612Mono text "ATT 10s")
                GameObject flagAttReset = CreateBannerBox(dyn, "Flag_AttReset",
                    new Vector2(layout.elements.initAtt.unityCenter.anchoredX, layout.elements.initAtt.unityCenter.anchoredY),
                    new Vector2(142f, 39f), EisYellow, Color.black, monoFont, 24f, "ATT 10s");
                TextMeshProUGUI attResetText = flagAttReset.GetComponentInChildren<TextMeshProUGUI>(true);
                flagAttReset.SetActive(false);

                // Layer C: Failure Flags (red text on pure black box, zero overlap)
                GameObject flagAtt = CreateFlagBox(dyn, "Flag_ATT",
                    new Vector2(layout.elements.initAtt.unityCenter.anchoredX, layout.elements.initAtt.unityCenter.anchoredY),
                    new Vector2(96f, 36f), Color.black, EisRed, uiFont, 26f, "ATT");
                GameObject flagSpd = CreateFlagBox(dyn, "Flag_SPD",
                    new Vector2(layout.elements.speedTape.unityCenter.anchoredX, layout.elements.speedTape.unityCenter.anchoredY),
                    new Vector2(88f, 36f), Color.black, EisRed, uiFont, 26f, "SPD");
                GameObject flagAlt = CreateFlagBox(dyn, "Flag_ALT",
                    new Vector2(altTapeUc.anchoredX, altTapeUc.anchoredY),
                    new Vector2(92f, 36f), Color.black, EisRed, uiFont, 26f, "ALT");
                GameObject flagMach = CreateFlagBox(dyn, "Flag_M",
                    new Vector2(machUc.anchoredX, machUc.anchoredY),
                    new Vector2(56f, 34f), Color.black, EisRed, uiFont, 26f, "M");
                GameObject flagLoc = CreateFlagBox(dyn, "Flag_LOC",
                    new Vector2(locUc.anchoredX, locUc.anchoredY),
                    new Vector2(114f, 26f), Color.black, EisRed, uiFont, 22f, "LOC");
                GameObject flagGs = CreateFlagBox(dyn, "Flag_GS",
                    new Vector2(gsUc.anchoredX, gsUc.anchoredY),
                    new Vector2(26f, 114f), Color.black, EisRed, uiFont, 22f, "G\n/\nS");
                TextMeshProUGUI gsFlagTmp = flagGs.GetComponentInChildren<TextMeshProUGUI>(true);
                if (gsFlagTmp != null) gsFlagTmp.lineSpacing = -10f;

                // 6) Attach & wire UdonSharp components (IsisDataAdapter + IsisController)
                IsisDataAdapter adapter = root.AddUdonSharpComponent<IsisDataAdapter>();
                IsisController controller = root.AddUdonSharpComponent<IsisController>();

                controller.targetFps = 30f;
                controller.dataAdapter = adapter;
                controller.adiMaterial = adiMat;
                controller.speedTapeMaterial = speedMat;
                controller.altTapeMaterial = altTapeMat;
                controller.altDrum20Material = altDrum20Mat;
                controller.screenMaterial = screenMat;

                controller.attStaticGroup = attStaticGroup;
                controller.spdStaticGroup = spdStaticGroup;
                controller.altStaticGroup = altStaticGroup;

                controller.rollIndexPivot = rollPivotGo.transform;
                controller.slipTrapezoid = slipGo.transform;
                controller.slipBaseY = slipRel.y;

                controller.altLabelTransforms = altLabelTransforms;
                controller.altLabelTexts = altLabelTexts;

                controller.lsLocGroup = lsLocGroup;
                controller.lsLocDiamond = lsLocDiamondGo.transform;
                controller.lsLocDiamondFull = lsLocDiamondFull;
                controller.lsLocDiamondHalf = lsLocDiamondHalf;

                controller.lsGsGroup = lsGsGroup;
                controller.lsGsDiamond = lsGsDiamondGo.transform;
                controller.lsGsDiamondFull = lsGsDiamondFull;
                controller.lsGsDiamondHalf = lsGsDiamondHalf;

                controller.machText = machText;
                controller.baroText = baroText;
                controller.altHighDigitsText = altHighDigitsText;
                controller.altNegBadge = altNegBadge;

                controller.initGroup = initGroup;
                controller.initTimerText = initTimerText;

                controller.flagAttReset = flagAttReset;
                controller.attResetText = attResetText;

                controller.flagAtt = flagAtt;
                controller.flagSpd = flagSpd;
                controller.flagAlt = flagAlt;
                controller.flagMach = flagMach;
                controller.flagLoc = flagLoc;
                controller.flagGs = flagGs;

                UdonSharpEditorUtility.CopyProxyToUdon(adapter);
                UdonSharpEditorUtility.CopyProxyToUdon(controller);

                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[IsisPrefabBuilder] Built ISIS prefab and materials: " + PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [MenuItem("V320neo/Instruments/Capture ISIS RT QA")]
        public static void CaptureIsisRtQa()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                BuildIsisPrefabAndMaterials();
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }
            if (prefab == null)
            {
                Debug.LogError("[IsisPrefabBuilder] Could not load prefab at " + PrefabPath);
                return;
            }

            string qaDir = ResolveQaOutputDir();
            Directory.CreateDirectory(qaDir);

            GameObject instance = null;
            GameObject camGo = null;
            GameObject wrapperCanvasGo = null;
            RenderTexture rt = null;
            Texture2D readTex = null;
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                camGo = new GameObject("_ISIS_QA_TempCamera");
                camGo.hideFlags = HideFlags.HideAndDontSave;
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = IsisTextureMetrics.CanvasHeight * 0.5f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 100f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.cullingMask = 1 << InstrumentLayer;
                camGo.transform.position = new Vector3(0f, 0f, -10f);
                camGo.transform.rotation = Quaternion.identity;

                rt = new RenderTexture(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.antiAliasing = 1;
                rt.Create();
                cam.targetTexture = rt;

                wrapperCanvasGo = new GameObject("_ISIS_QA_TempRootCanvas");
                wrapperCanvasGo.hideFlags = HideFlags.HideAndDontSave;
                wrapperCanvasGo.layer = InstrumentLayer;
                Canvas wrapperCanvas = wrapperCanvasGo.AddComponent<Canvas>();
                wrapperCanvas.renderMode = RenderMode.WorldSpace;
                wrapperCanvas.worldCamera = cam;
                RectTransform wrapperRt = wrapperCanvasGo.GetComponent<RectTransform>();
                wrapperRt.sizeDelta = new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight);
                wrapperRt.position = Vector3.zero;
                wrapperRt.localScale = Vector3.one;

                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wrapperCanvasGo.transform);
                instance.hideFlags = HideFlags.HideAndDontSave;
                SetLayerRecursive(instance, InstrumentLayer);
                RectTransform instRt = instance.GetComponent<RectTransform>();
                instRt.anchoredPosition = Vector2.zero;
                instRt.localScale = Vector3.one;

                IsisDataAdapter adapter = instance.GetComponent<IsisDataAdapter>();
                IsisController controller = instance.GetComponent<IsisController>();
                if (adapter == null || controller == null)
                {
                    Debug.LogError("[IsisPrefabBuilder] Missing IsisDataAdapter or IsisController on prefab.");
                    return;
                }

                readTex = new Texture2D(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight, TextureFormat.RGB24, false);

                // 1) Normal flight & INIT suite (5 scenarios)
                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "cruise",
                    powered: true, pitch: 2.3f, roll: 0f, slip: 0f, ias: 265f, mach: 0.78f, alt: 36000f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: true, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ils_approach",
                    powered: true, pitch: 2.1f, roll: -10f, slip: 0.35f, ias: 138f, mach: 0.22f, alt: 2500f,
                    ls: true, locValid: true, locDeg: 0.4f, gsValid: true, gsDeg: -0.2f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1015, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ground_gate",
                    powered: true, pitch: 0f, roll: 0f, slip: 0f, ias: 0f, mach: 0f, alt: 20f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "takeoff",
                    powered: true, pitch: 15.0f, roll: 2.0f, slip: -0.1f, ias: 165f, mach: 0.25f, alt: 450f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1022, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "selftest_init",
                    powered: true, pitch: 0f, roll: 0f, slip: 0f, ias: 0f, mach: 0f, alt: 0f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: true, qnh: 1013, initSec: 89f, attResetSec: 0f);

                // 2) Extreme flight & failure regimes (7 scenarios)
                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_pitch_up",
                    powered: true, pitch: 48.0f, roll: 0f, slip: 0f, ias: 540f, mach: 0.85f, alt: 49980f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: true, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_pitch_down_neg_alt",
                    powered: true, pitch: -42.0f, roll: 55.0f, slip: 0f, ias: 180f, mach: 0.27f, alt: -460f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_pitch_down_70",
                    powered: true, pitch: -62.0f, roll: 0f, slip: 0f, ias: 140f, mach: 0.21f, alt: 41000f,
                    ls: true, locValid: true, locDeg: 0.4f, gsValid: true, gsDeg: 0.3f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1015, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_roll_85",
                    powered: true, pitch: 5.0f, roll: 85.0f, slip: 0f, ias: 250f, mach: 0.42f, alt: 10000f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: true, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_ls_full_peg",
                    powered: true, pitch: 0f, roll: 0f, slip: 0f, ias: 140f, mach: 0.21f, alt: 2500f,
                    ls: true, locValid: true, locDeg: 4.0f, gsValid: true, gsDeg: -2.0f,
                    attValid: true, spdValid: true, altValid: true, machValid: true,
                    std: false, qnh: 1015, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_sensor_fail",
                    powered: true, pitch: 0f, roll: 0f, slip: 0f, ias: 0f, mach: 0f, alt: 0f,
                    ls: true, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: false, spdValid: false, altValid: false, machValid: false,
                    std: true, qnh: 1013, initSec: 0f, attResetSec: 0f);

                CaptureScenario(cam, rt, readTex, adapter, controller, qaDir, "ext_cold_dark",
                    powered: false, pitch: 0f, roll: 0f, slip: 0f, ias: 0f, mach: 0f, alt: 0f,
                    ls: false, locValid: false, locDeg: 0f, gsValid: false, gsDeg: 0f,
                    attValid: false, spdValid: false, altValid: false, machValid: false,
                    std: true, qnh: 1013, initSec: 0f, attResetSec: 0f);

                Debug.Log("[IsisPrefabBuilder] Captured 12 ISIS RT QA PNGs to: " + qaDir);
            }
            finally
            {
                RenderTexture.active = prevActive;
                // Restore default active material state so running QA never leaves ext_cold_dark dirtied on disk.
                if (instance != null)
                {
                    IsisController qaCtrl = instance.GetComponent<IsisController>();
                    LayoutRoot restoreLayout = LoadLayout();
                    if (qaCtrl != null && restoreLayout != null && restoreLayout.elements != null)
                    {
                        if (qaCtrl.adiMaterial != null)
                            ConfigureAdiMaterial(qaCtrl.adiMaterial, AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_PitchLadder.png"), restoreLayout.elements.adi);
                        if (qaCtrl.speedTapeMaterial != null)
                            ConfigureSpeedTapeMaterial(qaCtrl.speedTapeMaterial, AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_SpeedTape.png"));
                        if (qaCtrl.altTapeMaterial != null)
                            ConfigureAltTapeMaterial(qaCtrl.altTapeMaterial, AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_AltTape_Drum.png"));
                        if (qaCtrl.altDrum20Material != null)
                            ConfigureAltDrum20Material(qaCtrl.altDrum20Material, AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/ISIS_AltTape_Drum.png"));
                        if (qaCtrl.screenMaterial != null)
                            ConfigureScreenMaterial(qaCtrl.screenMaterial);
                        AssetDatabase.SaveAssets();
                    }
                }
                if (readTex != null) UnityEngine.Object.DestroyImmediate(readTex);
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                if (wrapperCanvasGo != null) UnityEngine.Object.DestroyImmediate(wrapperCanvasGo);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                if (rt != null)
                {
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
            }
        }

        private static void CaptureScenario(
            Camera cam,
            RenderTexture rt,
            Texture2D readTex,
            IsisDataAdapter adapter,
            IsisController controller,
            string qaDir,
            string name,
            bool powered,
            float pitch,
            float roll,
            float slip,
            float ias,
            float mach,
            float alt,
            bool ls,
            bool locValid,
            float locDeg,
            bool gsValid,
            float gsDeg,
            bool attValid,
            bool spdValid,
            bool altValid,
            bool machValid,
            bool std,
            int qnh,
            float initSec,
            float attResetSec)
        {
            adapter.useTestOverride = true;
            adapter.testPowered = powered;
            adapter.testPitchDeg = pitch;
            adapter.testRollDeg = roll;
            adapter.testSlipNorm = slip;
            adapter.testIasKt = ias;
            adapter.testMach = mach;
            adapter.testAltFt = alt;
            adapter.testLsOn = ls;
            adapter.testLocValid = locValid;
            adapter.testLocDeg = locDeg;
            adapter.testGsValid = gsValid;
            adapter.testGsDeg = gsDeg;
            adapter.testAttValid = attValid;
            adapter.testSpdValid = spdValid;
            adapter.testAltValid = altValid;
            adapter.testMachValid = machValid;
            adapter.testIsStdBaro = std;
            adapter.testQnhHpa = qnh;
            adapter.testInitRemainingSec = initSec;
            adapter.testAttResetRemainingSec = attResetSec;

            controller._ForceRefresh();
            controller._TickDisplay(0.033f);
            Canvas.ForceUpdateCanvases();
            cam.Render();

            RenderTexture.active = rt;
            readTex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            readTex.Apply(false);

            byte[] png = readTex.EncodeToPNG();
            File.WriteAllBytes(Path.Combine(qaDir, name + ".png"), png);
        }

        private static string ResolveQaOutputDir()
        {
            var pkgInfo = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(PkgRoot);
            if (pkgInfo != null && !string.IsNullOrEmpty(pkgInfo.resolvedPath))
            {
                return Path.GetFullPath(Path.Combine(pkgInfo.resolvedPath, "../../../tools/instrument-texgen/.local/qa/unity_isis"));
            }
            return Path.GetFullPath(Path.Combine(Application.dataPath, "../../v320neo-next-repo/tools/instrument-texgen/.local/qa/unity_isis"));
        }

        private static void ConfigureAdiMaterial(Material mat, Texture2D pitchTex, LayoutElement adi)
        {
            mat.SetTexture("_MainTex", pitchTex);
            mat.SetColor("_SkyColor", new Color(0f, 112f / 255f, 184f / 255f, 1f));
            mat.SetColor("_GroundColor", new Color(150f / 255f, 60f / 255f, 26f / 255f, 1f));
            mat.SetColor("_HorizonColor", Color.white);
            mat.SetVector("_Params0", new Vector4(0f, 0f, 2.0f, 0f));

            float adiCenterX = adi.topLeft.x + adi.topLeft.w * 0.5f;
            float adiCenterY = adi.topLeft.y + adi.topLeft.h * 0.5f;
            float pivotOffNormX = (adi.pivotX - adiCenterX) / adi.topLeft.w;
            float pivotOffNormY = (adiCenterY - adi.pivotY) / adi.topLeft.h;

            mat.SetVector("_PitchUv", new Vector4(
                IsisTextureMetrics.PitchUvAtZero,
                IsisTextureMetrics.PitchUvPerDeg,
                pivotOffNormX,
                pivotOffNormY));
            mat.SetVector("_ClipParams", new Vector4(
                adi.topLeft.w * 0.5f,
                adi.topLeft.h * 0.5f,
                adi.arcRadius,
                1.25f));
            mat.SetVector("_LadderParams", new Vector4(
                IsisTextureMetrics.PitchTexWidth,
                IsisTextureMetrics.PitchTexHeight,
                adi.ladderTopClipPx > 0f ? adi.ladderTopClipPx : 84f,
                0f));
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureSpeedTapeMaterial(Material mat, Texture2D speedTex)
        {
            mat.SetTexture("_MainTex", speedTex);
            mat.SetColor("_BgColor", Color.black);
            float uMin = (IsisTextureMetrics.SpdTexWidth - (float)IsisTextureMetrics.SpdVisibleWidthPx) / IsisTextureMetrics.SpdTexWidth;
            float halfTexelU = 0.5f / IsisTextureMetrics.SpdTexWidth;
            mat.SetVector("_Params0", new Vector4(IsisTextureMetrics.SpdUvAtMin, IsisTextureMetrics.SpdVisibleSpanUv, 0.04f, 0.96f));
            mat.SetVector("_Params1", new Vector4(uMin, 1.0f, halfTexelU, 0f));
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureAltTapeMaterial(Material mat, Texture2D altTex)
        {
            mat.SetTexture("_MainTex", altTex);
            mat.SetColor("_BgColor", Color.black);
            mat.SetColor("_WindowBgColor", Color.black);
            mat.SetVector("_Params0", new Vector4(0f, 0f, 0f, 1f));
            mat.SetVector("_StripBoundsU", new Vector4(
                IsisTextureMetrics.AltStrip0MinU,
                IsisTextureMetrics.AltStrip0MaxU,
                IsisTextureMetrics.AltDrum20MinU,
                IsisTextureMetrics.AltDrum20MaxU));
            mat.SetVector("_Strip2BoundsU", new Vector4(
                IsisTextureMetrics.AltDrum100MinU,
                IsisTextureMetrics.AltDrum100MaxU,
                IsisTextureMetrics.AltTexInvW,
                IsisTextureMetrics.AltVisibleSpanRepeat));
            mat.SetVector("_Drum20Rect", new Vector4(2f, 3f, 2f, 3f));
            mat.SetVector("_Drum100Rect", new Vector4(2f, 3f, 2f, 3f));
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureAltDrum20Material(Material mat, Texture2D altTex)
        {
            mat.SetTexture("_MainTex", altTex);
            mat.SetColor("_BgColor", Color.black);
            mat.SetColor("_WindowBgColor", Color.black);
            mat.SetVector("_Params0", new Vector4(0f, 0f, 0f, 2f));
            mat.SetVector("_StripBoundsU", new Vector4(
                IsisTextureMetrics.AltStrip0MinU,
                IsisTextureMetrics.AltStrip0MaxU,
                IsisTextureMetrics.AltDrum20MinU,
                IsisTextureMetrics.AltDrum20MaxU));
            mat.SetVector("_Strip2BoundsU", new Vector4(
                IsisTextureMetrics.AltDrum100MinU,
                IsisTextureMetrics.AltDrum100MaxU,
                IsisTextureMetrics.AltTexInvW,
                0.26f));
            mat.SetVector("_Drum20Rect", new Vector4(0f, 1f, 0f, 1f));
            mat.SetVector("_Drum100Rect", new Vector4(2f, 3f, 2f, 3f));
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureScreenMaterial(Material mat)
        {
            RenderTexture sharedRt = AssetDatabase.LoadAssetAtPath<RenderTexture>(SharedRtPath);
            if (sharedRt != null)
            {
                mat.SetTexture("_MainTex", sharedRt);
            }
            mat.SetTextureScale("_MainTex", new Vector2(0.25f, 0.25f));
            mat.SetTextureOffset("_MainTex", Vector2.zero);
            mat.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(mat);
        }

        private static Material CreateOrUpdateMaterial(string assetPath, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException("[IsisPrefabBuilder] Shader not found: " + shaderName);
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static LayoutRoot LoadLayout()
        {
            string fullPath = Path.GetFullPath(LayoutJsonPath);
            if (!File.Exists(fullPath)) return null;
            return JsonUtility.FromJson<LayoutRoot>(File.ReadAllText(fullPath));
        }

        private static Dictionary<string, Sprite> LoadSprites(string assetPath)
        {
            Dictionary<string, Sprite> map = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                Sprite sp = assets[i] as Sprite;
                if (sp != null) map[sp.name] = sp;
            }
            return map;
        }

        private static TMP_FontAsset GetOrBakeStaticFont(string fontBaseName)
        {
            EnsureFolder(CommonFontsDir);
            string assetPath = CommonFontsDir + "/" + fontBaseName + "_SDF.asset";
            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                // Ensure lowercase 's' exists for INIT/ATT countdown banners; re-bake cleanly if missing.
                if (existing.HasCharacter('s'))
                {
                    return existing;
                }
                AssetDatabase.DeleteAsset(assetPath);
            }

            string ttfPath = LegacyFontsDir + "/" + fontBaseName + ".ttf";
            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (sourceFont == null)
            {
                Debug.LogError("[IsisPrefabBuilder] Source font not found: " + ttfPath);
                return TMP_Settings.defaultFontAsset;
            }

            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(sourceFont);
            if (fontAsset == null)
            {
                Debug.LogError("[IsisPrefabBuilder] Failed to create TMP_FontAsset for: " + ttfPath);
                return TMP_Settings.defaultFontAsset;
            }

            fontAsset.name = fontBaseName + "_SDF";
            fontAsset.TryAddCharacters(FontGlyphCharset, out string missing);
            if (!string.IsNullOrEmpty(missing))
            {
                Debug.LogWarning("[IsisPrefabBuilder] Missing glyphs while baking " + fontBaseName + ": '" + missing + "'");
            }

            AssetDatabase.CreateAsset(fontAsset, assetPath);

            if (fontAsset.atlasTextures != null)
            {
                for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
                {
                    Texture2D atlas = fontAsset.atlasTextures[i];
                    if (atlas == null) continue;
                    atlas.name = fontBaseName + "_SDF Atlas" + (i == 0 ? "" : " " + i);
                    AssetDatabase.AddObjectToAsset(atlas, fontAsset);
                }
            }

            if (fontAsset.material != null)
            {
                fontAsset.material.name = fontBaseName + "_SDF Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;
            fontAsset.ReadFontAssetDefinition();
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();

            Debug.Log("[IsisPrefabBuilder] Baked static TMP_FontAsset: " + assetPath);
            return fontAsset;
        }

        private static GameObject CreateCanvasChild(Transform parent, string name, int sortingOrder)
        {
            GameObject go = CreateRectGo(parent, name, Vector2.zero,
                new Vector2(IsisTextureMetrics.CanvasWidth, IsisTextureMetrics.CanvasHeight));
            Canvas c = go.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = sortingOrder;
            return go;
        }

        private static GameObject CreateRectGo(Transform parent, string name, Vector2 anchoredPos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.layer = InstrumentLayer;
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return go;
        }

        private static GameObject CreateSolidImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            GameObject go = CreateRectGo(parent, name, pos, size);
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static GameObject CreateRawImage(Transform parent, string name, LayoutUnityCenter uc, Material mat)
        {
            return CreateRawImage(parent, name, new Vector2(uc.anchoredX, uc.anchoredY), new Vector2(uc.width, uc.height), mat);
        }

        private static GameObject CreateRawImage(Transform parent, string name, Vector2 pos, Vector2 size, Material mat)
        {
            GameObject go = CreateRectGo(parent, name, pos, size);
            RawImage raw = go.AddComponent<RawImage>();
            raw.material = mat;
            raw.texture = mat != null ? mat.GetTexture("_MainTex") : null;
            raw.color = Color.white;
            raw.raycastTarget = false;
            return go;
        }

        private static GameObject CreateSpriteImage(Transform parent, string name, LayoutUnityCenter uc, Dictionary<string, Sprite> atlas, string spriteName)
        {
            return CreateSpriteImage(parent, name, new Vector2(uc.anchoredX, uc.anchoredY), new Vector2(uc.width, uc.height), atlas, spriteName);
        }

        private static GameObject CreateSpriteImage(Transform parent, string name, Vector2 pos, Vector2 size, Dictionary<string, Sprite> atlas, string spriteName)
        {
            GameObject go = CreateRectGo(parent, name, pos, size);
            Image img = go.AddComponent<Image>();
            img.raycastTarget = false;
            if (atlas != null && atlas.TryGetValue(spriteName, out Sprite sp))
            {
                img.sprite = sp;
                img.color = Color.white;
            }
            else
            {
                Debug.LogWarning("[IsisPrefabBuilder] Missing atlas sprite: " + spriteName);
                img.color = Color.clear;
            }
            return go;
        }

        private static TextMeshProUGUI CreateTmpText(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            TMP_FontAsset font,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            string initialText)
        {
            GameObject go = CreateRectGo(parent, name, pos, size);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.text = initialText;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static GameObject CreateFlagBox(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            Color bgColor,
            Color fgColor,
            TMP_FontAsset font,
            float fontSize,
            string label)
        {
            GameObject box = CreateSolidImage(parent, name, pos, size, bgColor);
            CreateTmpText(box.transform, "Label", Vector2.zero, size, font, fontSize, fgColor,
                TextAlignmentOptions.Center, label);
            box.SetActive(false);
            return box;
        }

        private static GameObject CreateBannerBox(
            Transform parent,
            string name,
            LayoutUnityCenter uc,
            Color bgColor,
            Color fgColor,
            TMP_FontAsset font,
            float fontSize,
            string label)
        {
            return CreateBannerBox(parent, name, new Vector2(uc.anchoredX, uc.anchoredY), new Vector2(uc.width, uc.height), bgColor, fgColor, font, fontSize, label);
        }

        private static GameObject CreateBannerBox(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            Color bgColor,
            Color fgColor,
            TMP_FontAsset font,
            float fontSize,
            string label)
        {
            GameObject box = CreateSolidImage(parent, name, pos, size, bgColor);
            CreateTmpText(box.transform, "Label", Vector2.zero, size, font, fontSize, fgColor,
                TextAlignmentOptions.Center, label);
            return box;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }
    }
}
