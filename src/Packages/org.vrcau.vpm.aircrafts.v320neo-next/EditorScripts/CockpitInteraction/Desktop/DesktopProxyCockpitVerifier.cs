using System;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VAU.V320NeoNext.CockpitInteraction.EditorOnly;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Desktop
{
    /// <summary>
    /// Batchmode / Editor self-verification helper for the CockpitInteraction build pipeline.
    /// Run via: Unity.exe -batchmode -quit -projectPath ... -executeMethod VAU.V320NeoNext.Editor.CockpitInteraction.Desktop.DesktopProxyCockpitVerifier.RunBatchVerification
    /// </summary>
    public static class DesktopProxyCockpitVerifier
    {
        public static void RunBatchVerification()
        {
            UdonSharpCompilerV1.CompileSync(new UdonSharpCompileOptions { IsEditorBuild = true });
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
            {
                throw new Exception("[CockpitInteractionVerifier] UdonSharp compilation reported errors.");
            }

            var testRoot = new GameObject("CockpitInteraction_VerifyTemp");
            var proxiesParent = new GameObject("__TestProxies__");

            try
            {
                // Place aircraft at extreme world offset + arbitrary rotation
                testRoot.transform.SetPositionAndRotation(new Vector3(30000f, 10000f, -30000f), Quaternion.Euler(15f, -72f, 23f));
                proxiesParent.transform.SetPositionAndRotation(DesktopProxyCockpitBuilder.DefaultProxyWorldOrigin, Quaternion.identity);

                var cockpitRoot = new GameObject("CockpitInteractionRoot");
                cockpitRoot.transform.SetParent(testRoot.transform, false);
                cockpitRoot.transform.localPosition = new Vector3(0f, 1.2f, 12.5f);
                cockpitRoot.transform.localRotation = Quaternion.Euler(5f, 10f, -3f);

                // Control 1: BusInt (AutoBrake)
                var btn1 = new GameObject("Btn_AutoBrake");
                btn1.transform.SetParent(cockpitRoot.transform, false);
                btn1.transform.localPosition = new Vector3(-0.25f, 0.45f, 0.8f);
                btn1.transform.localRotation = Quaternion.Euler(-20f, 15f, 0f);
                var box1 = btn1.AddComponent<BoxCollider>();
                box1.center = new Vector3(0f, 0.01f, 0f);
                box1.size = new Vector3(0.04f, 0.02f, 0.04f);

                var auth1 = btn1.AddComponent<CockpitControlAuthoring>();
                auth1.displayName = "AUTO BRAKE";
                auth1.controlKind = CockpitControlKind.MultiSwitch;
                auth1.bindingMode = CockpitBindingMode.BusInt;
                auth1.busDataKey = nameof(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
                auth1.minValue = 0f;
                auth1.maxValue = 3f;
                auth1.stepValue = 1f;
                auth1.stateLabels = "OFF|LOW|MED|MAX";

                // Control 2: BusBool (LandingSystemOn)
                var btn2 = new GameObject("Btn_LS");
                btn2.transform.SetParent(cockpitRoot.transform, false);
                btn2.transform.localPosition = new Vector3(0.18f, 0.72f, 0.65f);
                var box2 = btn2.AddComponent<BoxCollider>();
                box2.size = new Vector3(0.03f, 0.03f, 0.03f);

                var auth2 = btn2.AddComponent<CockpitControlAuthoring>();
                auth2.displayName = "LS";
                auth2.controlKind = CockpitControlKind.ToggleButton;
                auth2.bindingMode = CockpitBindingMode.BusBool;
                auth2.busDataKey = nameof(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn);

                // Occluder
                var occ = new GameObject("Occ_Glareshield");
                occ.transform.SetParent(cockpitRoot.transform, false);
                occ.transform.localPosition = new Vector3(0f, 0.60f, 0.75f);
                occ.AddComponent<BoxCollider>().size = new Vector3(0.8f, 0.1f, 0.3f);
                occ.AddComponent<CockpitOcclusionAuthoring>();

                var hostGo = new GameObject("InteractionHost");
                hostGo.transform.SetParent(testRoot.transform, false);
                var registry = hostGo.AddUdonSharpComponent<CockpitControlRegistry>();
                registry.cockpitInteractionRoot = cockpitRoot.transform;

                var interactor = hostGo.AddUdonSharpComponent<DesktopCockpitInteractor>();
                interactor.registry = registry;
                interactor.cockpitInteractionRoot = cockpitRoot.transform;
                interactor.proxyLayer = 30;

                // 1. Validate passes
                var issues = DesktopProxyCockpitBuilder.ValidateAircraft(registry, interactor);
                if (issues.Count != 0)
                {
                    throw new Exception("Expected 0 validation issues, got: " + string.Join("; ", issues));
                }

                // 2. Build proxies & resolve string keys
                var summary = DesktopProxyCockpitBuilder.BuildForAircraft(registry, interactor, proxiesParent.transform, true);
                if (summary.ControlCount != 2 || summary.OccluderCount != 1 || summary.ErrorCount != 0)
                {
                    throw new Exception($"Unexpected build summary: Controls={summary.ControlCount}, Occluders={summary.OccluderCount}, Errors={summary.ErrorCount}");
                }

                if (registry.busDataIds[0] != (int)AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode)
                {
                    throw new Exception($"BusInt key mismatch: got {registry.busDataIds[0]}");
                }
                if (registry.busDataIds[1] != (int)AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn)
                {
                    throw new Exception($"BusBool key mismatch: got {registry.busDataIds[1]}");
                }

                // 3. Verify proxy inactive, trigger, layer, and relative transform preservation
                if (interactor.desktopProxyRoot.gameObject.activeSelf)
                {
                    throw new Exception("Expected desktopProxyRoot to start inactive.");
                }

                Collider p0 = interactor.proxyColliders[0];
                if (!p0.isTrigger || p0.gameObject.layer != 30)
                {
                    throw new Exception($"Proxy collider trigger/layer mismatch: isTrigger={p0.isTrigger}, layer={p0.gameObject.layer}");
                }

                float exactLocalErr = Vector3.Distance(p0.transform.localPosition, btn1.transform.localPosition);
                if (exactLocalErr > 1e-5f)
                {
                    throw new Exception($"Proxy localPosition mismatch: expected {btn1.transform.localPosition:F6}, got {p0.transform.localPosition:F6} (err={exactLocalErr})");
                }

                Vector3 worldDerivedLocalPos = cockpitRoot.transform.InverseTransformPoint(btn1.transform.position);
                float worldErr = Vector3.Distance(p0.transform.localPosition, worldDerivedLocalPos);
                if (worldErr > 0.01f)
                {
                    throw new Exception($"Proxy world-derived transform mismatch: expected {worldDerivedLocalPos:F4}, got {p0.transform.localPosition:F4} (err={worldErr})");
                }

                // 4. Verify UdonSharp backing sync succeeded
                UdonSharpEditorUtility.CopyUdonToProxy(registry);
                if (registry._GetControlCount() != 2)
                {
                    throw new Exception($"Udon heap sync failed: controlCount={registry._GetControlCount()}");
                }

                // 5. Verify invalid busDataKey throws BuildFailedException when throwOnBuildError=true
                auth2.busDataKey = "V32NN_NonExistent_Deleted_Key";
                bool threwBuildFailed = false;
                try
                {
                    DesktopProxyCockpitBuilder.BuildForAircraft(registry, interactor, proxiesParent.transform, true);
                }
                catch (BuildFailedException)
                {
                    threwBuildFailed = true;
                }

                if (!threwBuildFailed)
                {
                    throw new Exception("Expected BuildFailedException for invalid busDataKey.");
                }

                Debug.Log("[CockpitInteractionVerifier] ALL CHECKS PASSED (Keys, UdonSync, ExtremeCoords, Trigger/Layer, InvalidKeyFail).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(testRoot);
                UnityEngine.Object.DestroyImmediate(proxiesParent);
            }
        }

        [MenuItem("Tools/VAU/Cockpit Interaction/Verify Phase 4 (Prefab + Variants + Raycast)")]
        public static void RunPhase4PrefabAndVariantVerification()
        {
            UdonSharpCompilerV1.CompileSync(new UdonSharpCompileOptions { IsEditorBuild = true });
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
            {
                throw new Exception("[CockpitInteractionVerifier] UdonSharp compilation reported errors.");
            }

            const string variant1Path = "Assets/_TempCockpitVariant_ShiftRoot.prefab";
            const string variant2Path = "Assets/_TempCockpitVariant_ShiftBtn.prefab";

            GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(V320CockpitInteractionSetupTool.AircraftPrefabPath);
            if (basePrefab == null)
            {
                throw new Exception("Base aircraft prefab not found at " + V320CockpitInteractionSetupTool.AircraftPrefabPath);
            }

            Scene verifyScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            try
            {
                // Build Variant 1: CockpitInteractionRoot + SeatPilot shifted +2.5m forward
                GameObject var1Asset = CreateVariantPrefab(basePrefab, variant1Path, inst =>
                {
                    Transform rootTr = inst.transform.Find("SaccEntity/CockpitInteractionRoot");
                    Transform pilotTr = inst.transform.Find("SaccEntity/Seats/Cockpit/SeatPilot");
                    rootTr.localPosition += new Vector3(0f, 0f, 2.5f);
                    pilotTr.localPosition += new Vector3(0f, 0f, 2.5f);
                });

                // Build Variant 2: AutoBrake control moved +0.15m X, +0.05m Y inside CockpitInteractionRoot
                GameObject var2Asset = CreateVariantPrefab(basePrefab, variant2Path, inst =>
                {
                    Transform abTr = inst.transform.Find("SaccEntity/CockpitInteractionRoot/Controls/AutoBrake/Ctrl_AutoBrake");
                    abTr.localPosition += new Vector3(0.15f, 0.05f, 0f);
                });

                // Instantiate all 3 with identical names too, verifying no proxy collision
                var instBase = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, verifyScene);
                instBase.transform.SetPositionAndRotation(new Vector3(30000f, 10000f, -30000f), Quaternion.Euler(12f, -140f, 18f));

                var instVar1 = (GameObject)PrefabUtility.InstantiatePrefab(var1Asset, verifyScene);
                instVar1.transform.SetPositionAndRotation(new Vector3(-20000f, 5000f, 15000f), Quaternion.Euler(-8f, 65f, -22f));

                var instVar2 = (GameObject)PrefabUtility.InstantiatePrefab(var2Asset, verifyScene);
                instVar2.transform.SetPositionAndRotation(new Vector3(1000f, 200f, -1000f), Quaternion.Euler(0f, 180f, 0f));

                // Validate each aircraft pre-build
                GameObject[] aircraft = { instBase, instVar1, instVar2 };
                for (int i = 0; i < aircraft.Length; i++)
                {
                    ValidateAircraftWiring(aircraft[i], $"Aircraft[{i}]");
                }

                // Run the real scene build processor
                new CockpitInteractionBuildProcessor().OnProcessScene(verifyScene, null);

                // Verify proxy raycasts for all 3 aircraft sequentially
                VerifyAircraftRaycasts(instBase, "Base", verifyUnshiftedMiss: false);
                VerifyAircraftRaycasts(instVar1, "Variant1_ShiftRoot", verifyUnshiftedMiss: false);
                VerifyAircraftRaycasts(instVar2, "Variant2_ShiftBtn", verifyUnshiftedMiss: true);

                Debug.Log("[CockpitInteractionVerifier] PHASE 4 PREFAB + VARIANTS + RAYCAST VERIFICATION PASSED.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(variant1Path);
                AssetDatabase.DeleteAsset(variant2Path);
                AssetDatabase.Refresh();
            }
        }

        private static GameObject CreateVariantPrefab(GameObject basePrefab, string variantPath, Action<GameObject> mutate)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                mutate(inst);
                return PrefabUtility.SaveAsPrefabAsset(inst, variantPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        private static void ValidateAircraftWiring(GameObject aircraft, string label)
        {
            var registry = aircraft.GetComponentInChildren<CockpitControlRegistry>(true);
            var interactor = aircraft.GetComponentInChildren<DesktopCockpitInteractor>(true);
            var issues = DesktopProxyCockpitBuilder.ValidateAircraft(registry, interactor);
            if (issues.Count > 0)
            {
                throw new Exception($"{label} validation failed: " + string.Join("; ", issues));
            }

            var bus = aircraft.GetComponentInChildren<AvionicsBus>(true);
            if (bus == null) throw new Exception($"{label}: AvionicsBus not found.");
            var clients = bus.GetComponentsInChildren<AbstractAvionicsBusClient>(true);
            if (Array.IndexOf(clients, registry) < 0)
            {
                throw new Exception($"{label}: AvionicsBus did not discover CockpitControlRegistry.");
            }

            Transform pilot = aircraft.transform.Find("SaccEntity/Seats/Cockpit/SeatPilot");
            Transform copilot = aircraft.transform.Find("SaccEntity/Seats/Cockpit/SeatCopilot");
            var pilotBinder = pilot.GetComponent<DesktopInteractionStationBinder>();
            var copilotBinder = copilot.GetComponent<DesktopInteractionStationBinder>();
            if (pilotBinder == null || pilotBinder.interactor != interactor ||
                copilotBinder == null || copilotBinder.interactor != interactor)
            {
                throw new Exception($"{label}: StationBinder wiring mismatch.");
            }
        }

        private static void VerifyAircraftRaycasts(GameObject aircraft, string label, bool verifyUnshiftedMiss)
        {
            var registry = aircraft.GetComponentInChildren<CockpitControlRegistry>(true);
            var interactor = aircraft.GetComponentInChildren<DesktopCockpitInteractor>(true);
            UdonSharpEditorUtility.CopyUdonToProxy(registry);
            UdonSharpEditorUtility.CopyUdonToProxy(interactor);

            if (interactor.desktopProxyRoot == null)
            {
                throw new Exception($"{label}: desktopProxyRoot is null after build processor.");
            }

            if (interactor.desktopProxyRoot.gameObject.activeSelf)
            {
                throw new Exception($"{label}: desktopProxyRoot must start inactive.");
            }

            Transform cockpitRoot = registry.cockpitInteractionRoot;
            Transform targetEye = aircraft.transform.Find("SaccEntity/Seats/Cockpit/SeatPilot/TargetEyePosition");
            if (targetEye == null) throw new Exception($"{label}: TargetEyePosition missing.");

            interactor.desktopProxyRoot.gameObject.SetActive(true);
            Physics.SyncTransforms();

            try
            {
                int layerMask = 1 << interactor.proxyLayer;
                Vector3 eyeWorld = targetEye.position;

                AssertControlRaycastHit(cockpitRoot, interactor, registry, eyeWorld, "Controls/AutoBrake/Ctrl_AutoBrake", "AUTO BRAKE", layerMask, label);
                AssertControlRaycastHit(cockpitRoot, interactor, registry, eyeWorld, "Controls/FCU/Ctrl_FCU_HeadingKnob", "HDG / TRK", layerMask, label);
                AssertControlRaycastHit(cockpitRoot, interactor, registry, eyeWorld, "Controls/EFIS/Ctrl_CAPT_FD", "CAPT FD", layerMask, label);
                AssertControlRaycastHit(cockpitRoot, interactor, registry, eyeWorld, "Controls/Overhead/Ctrl_OH_APU_Master", "APU MASTER SW", layerMask, label);

                // Occluder test: ray aimed directly at Occ_Glareshield must hit an occluder (not a control collider)
                Transform occTr = cockpitRoot.Find("Occluders/Occ_Glareshield");
                if (occTr == null) throw new Exception($"{label}: Occ_Glareshield not found.");
                Vector3 occDir = (occTr.position - eyeWorld).normalized;
                if (!CastProxyRay(cockpitRoot, interactor.desktopProxyRoot, eyeWorld, occDir, interactor.maxInteractDistance, layerMask, out RaycastHit occHit))
                {
                    throw new Exception($"{label}: Ray aimed at Occ_Glareshield missed proxy collider.");
                }
                if (Array.IndexOf(interactor.proxyColliders, occHit.collider) >= 0)
                {
                    throw new Exception($"{label}: Ray aimed at Occ_Glareshield unexpectedly hit a control instead of occluder.");
                }

                if (verifyUnshiftedMiss)
                {
                    // Aiming at where AutoBrake used to be before Variant 2 shifted it (+0.15, +0.05, 0) must NOT hit AUTO BRAKE
                    Transform shiftedAb = cockpitRoot.Find("Controls/AutoBrake/Ctrl_AutoBrake");
                    Vector3 oldWorldPos = shiftedAb.TransformPoint(new Vector3(-0.15f, -0.05f, 0f));
                    Vector3 oldDir = (oldWorldPos - eyeWorld).normalized;
                    if (CastProxyRay(cockpitRoot, interactor.desktopProxyRoot, eyeWorld, oldDir, interactor.maxInteractDistance, layerMask, out RaycastHit oldHit))
                    {
                        int hitIdx = Array.IndexOf(interactor.proxyColliders, oldHit.collider);
                        if (hitIdx >= 0 && registry.displayNames[hitIdx] == "AUTO BRAKE")
                        {
                            throw new Exception($"{label}: Unshifted AutoBrake ray still hit AUTO BRAKE after variant move!");
                        }
                    }
                }
            }
            finally
            {
                interactor.desktopProxyRoot.gameObject.SetActive(false);
                Physics.SyncTransforms();
            }
        }

        private static void AssertControlRaycastHit(
            Transform cockpitRoot,
            DesktopCockpitInteractor interactor,
            CockpitControlRegistry registry,
            Vector3 eyeWorld,
            string controlRelPath,
            string expectedDisplayName,
            int layerMask,
            string label)
        {
            Transform ctrlTr = cockpitRoot.Find(controlRelPath);
            if (ctrlTr == null) throw new Exception($"{label}: Control not found at {controlRelPath}");

            Vector3 dirWorld = (ctrlTr.position - eyeWorld).normalized;
            if (!CastProxyRay(cockpitRoot, interactor.desktopProxyRoot, eyeWorld, dirWorld, interactor.maxInteractDistance, layerMask, out RaycastHit hit))
            {
                throw new Exception($"{label}: Raycast missed {controlRelPath}");
            }

            int idx = Array.IndexOf(interactor.proxyColliders, hit.collider);
            if (idx < 0)
            {
                throw new Exception($"{label}: Raycast toward {controlRelPath} was blocked by occluder {hit.collider.name}!");
            }

            if (registry.displayNames[idx] != expectedDisplayName)
            {
                throw new Exception($"{label}: Raycast toward {controlRelPath} hit wrong control '{registry.displayNames[idx]}' instead of '{expectedDisplayName}'.");
            }
        }

        private static bool CastProxyRay(
            Transform cockpitRoot,
            Transform proxyRoot,
            Vector3 worldOrigin,
            Vector3 worldDir,
            float maxDist,
            int layerMask,
            out RaycastHit hit)
        {
            Vector3 localOrigin = cockpitRoot.InverseTransformPoint(worldOrigin);
            Vector3 localDir = cockpitRoot.InverseTransformDirection(worldDir);
            Vector3 proxyOrigin = proxyRoot.TransformPoint(localOrigin);
            Vector3 proxyDir = proxyRoot.TransformDirection(localDir);
            return Physics.Raycast(proxyOrigin, proxyDir, out hit, maxDist, layerMask, QueryTriggerInteraction.Collide);
        }
    }
}
