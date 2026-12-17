using System;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.CockpitInteraction.EditorOnly;
using VAU.V320NeoNext.Editor.CockpitInteraction.Inspectors;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers;
using VAU.V320NeoNext.Runtime.Systems.AuxiliaryPowerUnit;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.FCU.Scripts;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Desktop
{
    /// <summary>
    /// Idempotent Phase 4 setup tool that wires CockpitInteraction + Desktop Proxy
    /// and the first real cockpit panels into v320neo-next.prefab.
    /// </summary>
    public static class V320CockpitInteractionSetupTool
    {
        public const string AircraftPrefabPath = "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Prefab/v320neo-next.prefab";
        private const string HighlightRigPrefabPath = "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/InputSystem/CockpitInteractionAssets/Prefabs/CockpitHighlightRig.prefab";
        private const string DesktopHudPrefabPath = "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/InputSystem/CockpitInteractionAssets/Prefabs/Desktop/DesktopInteractionHud.prefab";
        private const string ThrottleDetentClipPath = "Packages/org.vrcau.vpm.aircrafts.v320neo-next.assets/Sounds/Cockpit/ThrottleLeveler/ThrottleDetend.wav";

        [MenuItem("Tools/VAU/Cockpit Interaction/Setup v320neo-next Prefab (Phase 4)")]
        public static void SetupV320Prefab()
        {
            CockpitInteractionAssetGenerator.EnsureProgramAssetsAndCompile();

            GameObject highlightRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HighlightRigPrefabPath);
            if (highlightRigPrefab == null)
            {
                throw new Exception("[CockpitInteraction] Missing HighlightRig prefab at " + HighlightRigPrefabPath);
            }

            GameObject desktopHudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DesktopHudPrefabPath);
            if (desktopHudPrefab == null)
            {
                throw new Exception("[CockpitInteraction] Missing DesktopHud prefab at " + DesktopHudPrefabPath);
            }

            GameObject root = PrefabUtility.LoadPrefabContents(AircraftPrefabPath);
            try
            {
                Transform saccEntity = root.transform.Find("SaccEntity");
                if (saccEntity == null) throw new Exception("SaccEntity not found in v320neo-next.prefab");

                Transform enableInVehicle = saccEntity.Find("EnableInVehicle");
                if (enableInVehicle == null) throw new Exception("SaccEntity/EnableInVehicle not found in v320neo-next.prefab");

                Transform seatPilot = saccEntity.Find("Seats/Cockpit/SeatPilot");
                if (seatPilot == null) throw new Exception("SaccEntity/Seats/Cockpit/SeatPilot not found in v320neo-next.prefab");

                Transform seatCopilot = saccEntity.Find("Seats/Cockpit/SeatCopilot");
                if (seatCopilot == null) throw new Exception("SaccEntity/Seats/Cockpit/SeatCopilot not found in v320neo-next.prefab");

                FCU fcu = root.GetComponentInChildren<FCU>(true);
                SFEXT_AuxiliaryPowerUnit apu = root.GetComponentInChildren<SFEXT_AuxiliaryPowerUnit>(true);
                Transform switchAudioTr = saccEntity.Find("EnableInVehicle/InteractSwitch/InteractSwitchAudioSource");
                AudioSource switchAudioSource = switchAudioTr != null ? switchAudioTr.GetComponent<AudioSource>() : null;

                // 1. Rebuild SaccEntity/CockpitInteractionRoot
                DestroyChildIfExists(saccEntity, "CockpitInteractionRoot");
                var cockpitInteractionRootGo = new GameObject("CockpitInteractionRoot");
                Transform cockpitRoot = cockpitInteractionRootGo.transform;
                cockpitRoot.SetParent(saccEntity, false);
                cockpitRoot.localPosition = Vector3.zero;
                cockpitRoot.localRotation = Quaternion.identity;
                cockpitRoot.localScale = Vector3.one;

                var highlightRigGo = (GameObject)PrefabUtility.InstantiatePrefab(highlightRigPrefab, cockpitRoot);
                highlightRigGo.name = "CockpitHighlightRig";
                CockpitHighlightController highlightController = highlightRigGo.GetComponent<CockpitHighlightController>();
                if (highlightController == null) throw new Exception("CockpitHighlightController missing on CockpitHighlightRig.prefab");

                Transform controlsRoot = CreateContainer(cockpitRoot, "Controls");
                Transform occludersRoot = CreateContainer(cockpitRoot, "Occluders");

                // 2. Rebuild SaccEntity/EnableInVehicle/CockpitInteraction
                DestroyChildIfExists(enableInVehicle, "CockpitInteraction");
                var interactionGo = new GameObject("CockpitInteraction");
                Transform interactionTr = interactionGo.transform;
                interactionTr.SetParent(enableInVehicle, false);
                interactionTr.localPosition = Vector3.zero;
                interactionTr.localRotation = Quaternion.identity;
                interactionTr.localScale = Vector3.one;

                CockpitControlRegistry registry = interactionGo.AddUdonSharpComponent<CockpitControlRegistry>();
                registry.cockpitInteractionRoot = cockpitRoot;

                var soundGo = new GameObject("SoundPlayer");
                soundGo.transform.SetParent(interactionTr, false);
                CockpitInteractionSoundPlayer soundPlayer = soundGo.AddUdonSharpComponent<CockpitInteractionSoundPlayer>();
                soundPlayer.audioSource = switchAudioSource;
                AudioClip detentClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ThrottleDetentClipPath);
                if (detentClip != null) soundPlayer.leverDetentClip = detentClip;
                registry.soundPlayer = soundPlayer;

                Transform handlersTr = CreateContainer(interactionTr, "PanelHandlers");
                FcuControlHandler fcuHandler = null;
                if (fcu != null)
                {
                    var fcuHandlerGo = new GameObject("FcuControlHandler");
                    fcuHandlerGo.transform.SetParent(handlersTr, false);
                    fcuHandler = fcuHandlerGo.AddUdonSharpComponent<FcuControlHandler>();
                    fcuHandler.fcu = fcu;
                }

                var desktopGo = new GameObject("Desktop");
                desktopGo.transform.SetParent(interactionTr, false);
                DesktopCockpitInteractor interactor = desktopGo.AddUdonSharpComponent<DesktopCockpitInteractor>();

                var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(desktopHudPrefab, desktopGo.transform);
                hudGo.name = "DesktopInteractionHud";
                DesktopInteractionHudController hudController = hudGo.GetComponent<DesktopInteractionHudController>();

                interactor.registry = registry;
                interactor.cockpitInteractionRoot = cockpitRoot;
                interactor.highlightController = highlightController;
                interactor.hudController = hudController;
                interactor.proxyLayer = 30;
                interactor.maxInteractDistance = 2.0f;

                highlightController.registry = registry;
                highlightController.cockpitInteractionRoot = cockpitRoot;

                // 3. Wire Station Binders on SeatPilot and SeatCopilot
                DesktopInteractionStationBinder pilotBinder = EnsureStationBinder(seatPilot, interactor);
                DesktopInteractionStationBinder copilotBinder = EnsureStationBinder(seatCopilot, interactor);

                // 4. Author first real cockpit control panels
                AuthorAutoBrakeControls(saccEntity, cockpitRoot, controlsRoot);
                AuthorFcuControls(saccEntity, fcu, fcuHandler, cockpitRoot, controlsRoot);
                AuthorEfisControls(saccEntity, cockpitRoot, controlsRoot);
                AuthorOverheadControls(saccEntity, apu, cockpitRoot, controlsRoot);
                AuthorOccluders(occludersRoot);

                // 5. Sync all UdonSharp components before saving prefab
                UdonSharpEditorUtility.CopyProxyToUdon(registry);
                UdonSharpEditorUtility.CopyProxyToUdon(soundPlayer);
                if (fcuHandler != null) UdonSharpEditorUtility.CopyProxyToUdon(fcuHandler);
                UdonSharpEditorUtility.CopyProxyToUdon(interactor);
                UdonSharpEditorUtility.CopyProxyToUdon(highlightController);
                if (hudController != null) UdonSharpEditorUtility.CopyProxyToUdon(hudController);
                UdonSharpEditorUtility.CopyProxyToUdon(pilotBinder);
                UdonSharpEditorUtility.CopyProxyToUdon(copilotBinder);

                // 6. Validate before save
                var issues = DesktopProxyCockpitBuilder.ValidateAircraft(registry, interactor);
                if (issues.Count > 0)
                {
                    throw new Exception("[CockpitInteraction] Validation failed for v320neo-next.prefab:\n" + string.Join("\n", issues));
                }

                PrefabUtility.SaveAsPrefabAsset(root, AircraftPrefabPath);
                AssetDatabase.SaveAssets();

                int controlCount = cockpitRoot.GetComponentsInChildren<CockpitControlAuthoring>(true).Length;
                int occluderCount = cockpitRoot.GetComponentsInChildren<CockpitOcclusionAuthoring>(true).Length;
                Debug.Log($"[CockpitInteraction] Phase 4 setup complete on {AircraftPrefabPath}: {controlCount} controls, {occluderCount} occluders.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AuthorAutoBrakeControls(Transform saccEntity, Transform cockpitRoot, Transform controlsRoot)
        {
            Transform group = CreateContainer(controlsRoot, "AutoBrake");
            Transform autoBrakeSrc = saccEntity.Find("EnableInVehicle/AutoBrakeIndicator");
            if (autoBrakeSrc == null) throw new Exception("AutoBrakeIndicator transform not found.");

            var auth = CreateBoxControlAt(group, "Ctrl_AutoBrake", cockpitRoot, autoBrakeSrc, new Vector3(0.11f, 0.045f, 0.035f));
            auth.displayName = "AUTO BRAKE";
            auth.controlKind = CockpitControlKind.MultiSwitch;
            auth.soundType = CockpitSoundType.PushButton;
            auth.bindingMode = CockpitBindingMode.BusInt;
            auth.busDataKey = nameof(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode);
            auth.minValue = 0f;
            auth.maxValue = 3f;
            auth.stepValue = 1f;
            auth.wrapAround = true;
            auth.stateLabels = "OFF|LOW|MED|MAX";
        }

        private static void AuthorFcuControls(
            Transform saccEntity,
            FCU fcu,
            FcuControlHandler fcuHandler,
            Transform cockpitRoot,
            Transform controlsRoot)
        {
            if (fcu == null || fcuHandler == null) return;

            Transform group = CreateContainer(controlsRoot, "FCU");
            Transform fcuSearchRoot = fcu.transform;

            Transform spdKnob = FindDescendantByName(fcuSearchRoot, "SpeedKnob");
            Transform hdgKnob = FindDescendantByName(fcuSearchRoot, "HeadingKnob");
            Transform altKnob = FindDescendantByName(fcuSearchRoot, "AltitudeKnob");
            Transform vsKnob = FindDescendantByName(fcuSearchRoot, "VSKnob");
            Transform ap1Btn = FindDescendantByName(fcuSearchRoot, "AutoPilot1Switch");
            Transform ap2Btn = FindDescendantByName(fcuSearchRoot, "AutoPilot2Switch");

            if (spdKnob == null || hdgKnob == null || altKnob == null || vsKnob == null || ap1Btn == null || ap2Btn == null)
            {
                throw new Exception("One or more FCU child transforms were not found under FCU.");
            }

            AddFcuKnob(group, "Ctrl_FCU_SpeedKnob", "SPD / MACH", FcuControlHandler.IdSpeedKnob, cockpitRoot, spdKnob, fcuHandler);
            AddFcuKnob(group, "Ctrl_FCU_HeadingKnob", "HDG / TRK", FcuControlHandler.IdHeadingKnob, cockpitRoot, hdgKnob, fcuHandler);
            AddFcuKnob(group, "Ctrl_FCU_AltitudeKnob", "ALTITUDE", FcuControlHandler.IdAltitudeKnob, cockpitRoot, altKnob, fcuHandler);
            AddFcuKnob(group, "Ctrl_FCU_VSKnob", "V/S - FPA", FcuControlHandler.IdVerticalSpeedKnob, cockpitRoot, vsKnob, fcuHandler);
            AddFcuPushButton(group, "Ctrl_FCU_AP1", "AP 1", FcuControlHandler.IdAp1Btn, cockpitRoot, ap1Btn, fcuHandler);
            AddFcuPushButton(group, "Ctrl_FCU_AP2", "AP 2", FcuControlHandler.IdAp2Btn, cockpitRoot, ap2Btn, fcuHandler);
        }

        private static void AddFcuKnob(
            Transform parent,
            string goName,
            string displayName,
            int controlId,
            Transform cockpitRoot,
            Transform sourceTransform,
            FcuControlHandler handler)
        {
            var auth = CreateCapsuleControlAt(parent, goName, cockpitRoot, sourceTransform, 0.018f, 0.04f, 2);
            auth.displayName = displayName;
            auth.controlKind = CockpitControlKind.PushPullKnob;
            auth.soundType = CockpitSoundType.RotaryClick;
            auth.bindingMode = CockpitBindingMode.Handler;
            auth.handler = handler;
            auth.handlerControlId = controlId;
        }

        private static void AddFcuPushButton(
            Transform parent,
            string goName,
            string displayName,
            int controlId,
            Transform cockpitRoot,
            Transform sourceTransform,
            FcuControlHandler handler)
        {
            var auth = CreateBoxControlAt(parent, goName, cockpitRoot, sourceTransform, new Vector3(0.025f, 0.025f, 0.025f));
            auth.displayName = displayName;
            auth.controlKind = CockpitControlKind.PushButton;
            auth.soundType = CockpitSoundType.PushButton;
            auth.bindingMode = CockpitBindingMode.Handler;
            auth.handler = handler;
            auth.handlerControlId = controlId;
        }

        private static void AuthorEfisControls(Transform saccEntity, Transform cockpitRoot, Transform controlsRoot)
        {
            Transform group = CreateContainer(controlsRoot, "EFIS");

            AddEfisBoolControl(
                group,
                "Ctrl_CAPT_FD",
                "CAPT FD",
                cockpitRoot,
                saccEntity.Find("EnableInVehicle/LegacyInstrument/CAPT/InteractSwitch_R/PFD-FD-L"),
                nameof(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn));

            AddEfisBoolControl(
                group,
                "Ctrl_CAPT_LS",
                "CAPT LS",
                cockpitRoot,
                saccEntity.Find("EnableInVehicle/LegacyInstrument/CAPT/InteractSwitch_R/PFD-LS-L"),
                nameof(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn));

            AddEfisBoolControl(
                group,
                "Ctrl_FO_FD",
                "FO FD",
                cockpitRoot,
                saccEntity.Find("EnableInVehicle/LegacyInstrument/FO/InteractSwitch_R/PFD-FD-R"),
                nameof(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn));

            AddEfisBoolControl(
                group,
                "Ctrl_FO_LS",
                "FO LS",
                cockpitRoot,
                saccEntity.Find("EnableInVehicle/LegacyInstrument/FO/InteractSwitch_R/PFD-LS-R"),
                nameof(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn));
        }

        private static void AddEfisBoolControl(
            Transform parent,
            string goName,
            string displayName,
            Transform cockpitRoot,
            Transform sourceTransform,
            string busKey)
        {
            if (sourceTransform == null) throw new Exception($"EFIS source transform missing for {goName}");

            var auth = CreateBoxControlAt(parent, goName, cockpitRoot, sourceTransform, new Vector3(0.022f, 0.022f, 0.022f));
            auth.displayName = displayName;
            auth.controlKind = CockpitControlKind.ToggleButton;
            auth.soundType = CockpitSoundType.PushButton;
            auth.bindingMode = CockpitBindingMode.BusBool;
            auth.busDataKey = busKey;
            auth.stateLabels = "OFF|ON";
        }

        private static void AuthorOverheadControls(
            Transform saccEntity,
            SFEXT_AuxiliaryPowerUnit apu,
            Transform cockpitRoot,
            Transform controlsRoot)
        {
            if (apu == null) return;

            Transform group = CreateContainer(controlsRoot, "Overhead");
            Transform apuMasterSrc = saccEntity.Find("EnableInVehicle/InteractSwitch/APUPanel/APUSwitch");
            Transform apuStartSrc = saccEntity.Find("EnableInVehicle/InteractSwitch/APUPanel/APUStartSwitch");

            if (apuMasterSrc != null)
            {
                var auth = CreateBoxControlAt(group, "Ctrl_OH_APU_Master", cockpitRoot, apuMasterSrc, new Vector3(0.03f, 0.03f, 0.03f));
                auth.displayName = "APU MASTER SW";
                auth.controlKind = CockpitControlKind.ToggleButton;
                auth.soundType = CockpitSoundType.PushButton;
                auth.bindingMode = CockpitBindingMode.LegacyEvents;
                auth.legacyTarget = apu;
                auth.legacyPrimaryEvent = nameof(SFEXT_AuxiliaryPowerUnit.ToggleAPU);
            }

            if (apuStartSrc != null)
            {
                var auth = CreateBoxControlAt(group, "Ctrl_OH_APU_Start", cockpitRoot, apuStartSrc, new Vector3(0.03f, 0.03f, 0.03f));
                auth.displayName = "APU START";
                auth.controlKind = CockpitControlKind.PushButton;
                auth.soundType = CockpitSoundType.PushButton;
                auth.bindingMode = CockpitBindingMode.LegacyEvents;
                auth.legacyTarget = apu;
                auth.legacyPrimaryEvent = nameof(SFEXT_AuxiliaryPowerUnit.StartAPU);
            }
        }

        private static void AuthorOccluders(Transform occludersRoot)
        {
            // Upper glareshield hood occluder positioned above FCU/EFIS (Y=2.00, Z=11.78)
            // Clears all downward rays to FCU/EFIS/AutoBrake and upward rays to Overhead APU.
            var occGo = new GameObject("Occ_Glareshield");
            occGo.transform.SetParent(occludersRoot, false);
            occGo.transform.localPosition = new Vector3(0f, 2.00f, 11.78f);
            occGo.transform.localRotation = Quaternion.identity;
            occGo.transform.localScale = Vector3.one;

            var box = occGo.AddComponent<BoxCollider>();
            box.size = new Vector3(1.40f, 0.03f, 0.24f);
            occGo.AddComponent<CockpitOcclusionAuthoring>();
        }

        private static CockpitControlAuthoring CreateBoxControlAt(
            Transform parent,
            string name,
            Transform cockpitRoot,
            Transform sourceTransform,
            Vector3 boxSize)
        {
            GameObject go = CreateAlignedControlObject(parent, name, cockpitRoot, sourceTransform);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = boxSize;
            return go.AddComponent<CockpitControlAuthoring>();
        }

        private static CockpitControlAuthoring CreateCapsuleControlAt(
            Transform parent,
            string name,
            Transform cockpitRoot,
            Transform sourceTransform,
            float radius,
            float height,
            int direction)
        {
            GameObject go = CreateAlignedControlObject(parent, name, cockpitRoot, sourceTransform);
            CapsuleCollider cap = go.AddComponent<CapsuleCollider>();
            cap.radius = radius;
            cap.height = height;
            cap.direction = direction;
            return go.AddComponent<CockpitControlAuthoring>();
        }

        private static GameObject CreateAlignedControlObject(
            Transform parent,
            string name,
            Transform cockpitRoot,
            Transform sourceTransform)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            // Place in clean 1:1 meter local space matching source world position
            Vector3 localPos = cockpitRoot.InverseTransformPoint(sourceTransform.position);
            go.transform.position = cockpitRoot.TransformPoint(localPos);
            go.transform.rotation = cockpitRoot.rotation;
            return go;
        }

        private static DesktopInteractionStationBinder EnsureStationBinder(
            Transform stationTransform,
            DesktopCockpitInteractor interactor)
        {
            DesktopInteractionStationBinder binder = stationTransform.GetComponent<DesktopInteractionStationBinder>();
            if (binder == null)
            {
                binder = stationTransform.gameObject.AddUdonSharpComponent<DesktopInteractionStationBinder>();
            }
            binder.interactor = interactor;
            return binder;
        }

        private static Transform CreateContainer(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static void DestroyChildIfExists(Transform parent, string childName)
        {
            Transform existing = parent.Find(childName);
            if (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendantByName(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
