using System;
using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using VAU.V320NeoNext.CockpitInteraction.EditorOnly;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Desktop
{
    public static class DesktopProxyCockpitBuilder
    {
        public static readonly Vector3 DefaultProxyWorldOrigin = new Vector3(0f, -250f, 0f);
        private const float HighlightPadding = 0.002f;

        public struct BuildSummary
        {
            public int ControlCount;
            public int OccluderCount;
            public int DynamicControlCount;
            public int ErrorCount;
        }

        public static List<string> ValidateAircraft(
            CockpitControlRegistry registry,
            DesktopCockpitInteractor interactor,
            VrCockpitInteractor vrInteractor = null)
        {
            var issues = new List<string>();

            if (registry == null)
            {
                issues.Add("CockpitControlRegistry reference is missing.");
                return issues;
            }

            if (registry.proxyLayer < 22 || registry.proxyLayer > 31)
            {
                issues.Add($"{GetHierarchyPath(registry.transform)}: proxyLayer ({registry.proxyLayer}) must be in VRChat custom range [22, 31].");
            }

            if (registry.cockpitInteractionRoot == null)
            {
                issues.Add($"{GetHierarchyPath(registry.transform)}: CockpitControlRegistry.cockpitInteractionRoot is not assigned.");
                return issues;
            }

            if (interactor != null)
            {
                if (interactor.proxyLayer < 22 || interactor.proxyLayer > 31)
                {
                    issues.Add($"{GetHierarchyPath(interactor.transform)}: proxyLayer ({interactor.proxyLayer}) must be in VRChat custom range [22, 31].");
                }
                else if (interactor.proxyLayer != registry.proxyLayer)
                {
                    issues.Add($"[Warning] {GetHierarchyPath(interactor.transform)}: DesktopCockpitInteractor.proxyLayer ({interactor.proxyLayer}) differs from CockpitControlRegistry.proxyLayer ({registry.proxyLayer}). Registry layer is used at runtime.");
                }

                if (interactor.cockpitInteractionRoot != registry.cockpitInteractionRoot)
                {
                    issues.Add("DesktopCockpitInteractor.cockpitInteractionRoot does not match CockpitControlRegistry.cockpitInteractionRoot.");
                }
            }

            if (vrInteractor != null)
            {
                if (vrInteractor.registry != registry)
                {
                    issues.Add($"{GetHierarchyPath(vrInteractor.transform)}: VrCockpitInteractor.registry does not reference this CockpitControlRegistry.");
                }

                if (vrInteractor.cockpitInteractionRoot != registry.cockpitInteractionRoot)
                {
                    issues.Add($"{GetHierarchyPath(vrInteractor.transform)}: VrCockpitInteractor.cockpitInteractionRoot does not match CockpitControlRegistry.cockpitInteractionRoot.");
                }
            }

            var controls = registry.cockpitInteractionRoot.GetComponentsInChildren<CockpitControlAuthoring>(true);
            for (int i = 0; i < controls.Length; i++)
            {
                CockpitControlAuthoring auth = controls[i];
                if (!auth.enabled) continue;

                string path = GetHierarchyPath(auth.transform);
                Collider col = auth.GetComponent<Collider>();
                if (col == null)
                {
                    issues.Add($"[Control] {path}: Missing Collider on CockpitControlAuthoring GameObject.");
                }
                else if ((col is SphereCollider || col is CapsuleCollider) && !IsApproximatelyUniform(auth.transform.lossyScale))
                {
                    issues.Add($"[Warning] {path}: Non-uniform scale {auth.transform.lossyScale} on Sphere/CapsuleCollider may distort proxy shape.");
                }

                if (IsBusBinding(auth.bindingMode))
                {
                    if (!TryResolveBusKey(auth.bindingMode, auth.busDataKey, out _))
                    {
                        issues.Add($"[Control] {path}: Invalid or missing busDataKey '{auth.busDataKey}' for {auth.bindingMode}.");
                    }

                    if (IsBusEventBinding(auth.bindingMode) && !string.IsNullOrEmpty(auth.secondaryBusEventKey))
                    {
                        if (!TryResolveBusKey(auth.bindingMode, auth.secondaryBusEventKey, out _))
                        {
                            issues.Add($"[Control] {path}: Invalid secondaryBusEventKey '{auth.secondaryBusEventKey}' for {auth.bindingMode}.");
                        }
                    }
                }
                else if (auth.bindingMode == CockpitBindingMode.Handler && auth.handler == null)
                {
                    issues.Add($"[Control] {path}: bindingMode is Handler, but handler reference is null.");
                }
                else if (auth.bindingMode == CockpitBindingMode.LegacyEvents && auth.legacyTarget == null)
                {
                    issues.Add($"[Control] {path}: bindingMode is LegacyEvents, but legacyTarget is null.");
                }

                if (auth.controlKind == CockpitControlKind.GuardedButton && !string.IsNullOrEmpty(auth.guardBusDataKey))
                {
                    if (!TryResolveBusKey(CockpitBindingMode.BusBool, auth.guardBusDataKey, out _))
                    {
                        issues.Add($"[Control] {path}: Invalid guardBusDataKey '{auth.guardBusDataKey}' (must be AvionicsBusBoolDataIds).");
                    }
                }
            }

            var occluders = registry.cockpitInteractionRoot.GetComponentsInChildren<CockpitOcclusionAuthoring>(true);
            for (int i = 0; i < occluders.Length; i++)
            {
                CockpitOcclusionAuthoring occ = occluders[i];
                if (!occ.enabled) continue;
                if (occ.GetComponent<Collider>() == null)
                {
                    issues.Add($"[Occluder] {GetHierarchyPath(occ.transform)}: Missing Collider on CockpitOcclusionAuthoring GameObject.");
                }
            }

            return issues;
        }

        public static BuildSummary BuildForAircraft(
            CockpitControlRegistry registry,
            DesktopCockpitInteractor interactor,
            Transform globalProxiesParent,
            bool throwOnBuildError)
        {
            var summary = new BuildSummary();

            if (registry == null)
            {
                ReportError("DesktopCockpitInteractor.registry is null.", throwOnBuildError, ref summary);
                return summary;
            }

            Transform root = registry.cockpitInteractionRoot;
            if (root == null)
            {
                ReportError($"{GetHierarchyPath(registry.transform)}: cockpitInteractionRoot is null.", throwOnBuildError, ref summary);
                return summary;
            }

            int proxyLayer = registry.proxyLayer;
            if (interactor != null && proxyLayer == 30 && interactor.proxyLayer != 30 && interactor.proxyLayer >= 22 && interactor.proxyLayer <= 31)
            {
                proxyLayer = interactor.proxyLayer;
                registry.proxyLayer = proxyLayer;
            }
            if (proxyLayer < 22 || proxyLayer > 31)
            {
                ReportError($"proxyLayer ({proxyLayer}) must be in VRChat custom range 22-31.", throwOnBuildError, ref summary);
                proxyLayer = Mathf.Clamp(proxyLayer, 22, 31);
            }

            // Collect enabled authoring controls
            var allControls = root.GetComponentsInChildren<CockpitControlAuthoring>(true);
            var validControls = new List<CockpitControlAuthoring>(allControls.Length);
            var sourceColliders = new List<Collider>(allControls.Length);

            for (int i = 0; i < allControls.Length; i++)
            {
                CockpitControlAuthoring auth = allControls[i];
                if (!auth.enabled) continue;

                Collider col = auth.GetComponent<Collider>();
                if (col == null)
                {
                    ReportError($"{GetHierarchyPath(auth.transform)}: Missing Collider component.", throwOnBuildError, ref summary);
                    continue;
                }

                validControls.Add(auth);
                sourceColliders.Add(col);
            }

            int count = validControls.Count;
            summary.ControlCount = count;

            // Allocate SoA arrays for Registry
            var controlKinds = new byte[count];
            var bindingModes = new byte[count];
            var soundTypes = new byte[count];
            var flags = new byte[count];
            var displayNames = new string[count];
            var stateLabelTables = new string[count];
            var busDataIds = new int[count];
            var secondaryBusEventIds = new int[count];
            var guardBusDataIds = new int[count];
            var minValues = new float[count];
            var maxValues = new float[count];
            var stepValues = new float[count];
            var handlers = new AbstractCockpitControlHandler[count];
            var handlerControlIds = new int[count];
            var legacyTargets = new UdonSharpBehaviour[count];
            var legacyNetworkTargets = new byte[count];
            var legacyPrimaryEvents = new string[count];
            var legacyPrimaryReleaseEvents = new string[count];
            var legacySecondaryEvents = new string[count];
            var legacyIncrementEvents = new string[count];
            var legacyDecrementEvents = new string[count];
            var primaryPulseMotionIds = new string[count];
            var primaryPulsePeaks = new float[count];
            var secondaryPulseMotionIds = new string[count];
            var secondaryPulsePeaks = new float[count];

            var highlightShapes = new byte[count];
            var highlightLocalPositions = new Vector3[count];
            var highlightLocalRotations = new Quaternion[count];
            var highlightLocalScales = new Vector3[count];
            var highlightMeshes = new MeshFilter[count];
            var highlightFollowTargets = new Transform[count];
            var highlightTargetLocalPositions = new Vector3[count];
            var highlightTargetLocalRotations = new Quaternion[count];
            var highlightTargetLocalScales = new Vector3[count];
            var vrDragAxesLocal = new Vector3[count];

            // Create/replace unique Proxy_<AircraftName>_<Id> so duplicate aircraft names in a scene never collide
            string aircraftName = registry.transform.root != null ? registry.transform.root.name : registry.name;
            string proxyRootName = $"Proxy_{aircraftName}_{unchecked((uint)registry.GetInstanceID())}";

            if (globalProxiesParent != null)
            {
                Transform existing = globalProxiesParent.Find(proxyRootName);
                if (existing != null)
                {
                    UnityEngine.Object.DestroyImmediate(existing.gameObject);
                }
            }

            var proxyRootGo = new GameObject(proxyRootName);
            Transform proxyRoot = proxyRootGo.transform;
            if (globalProxiesParent != null)
            {
                proxyRoot.SetParent(globalProxiesParent, false);
                proxyRoot.localPosition = Vector3.zero;
                proxyRoot.localRotation = Quaternion.identity;
                proxyRoot.localScale = Vector3.one;
            }
            else
            {
                proxyRoot.SetPositionAndRotation(DefaultProxyWorldOrigin, Quaternion.identity);
                proxyRoot.localScale = Vector3.one;
            }

            var proxyColliders = new Collider[count];
            var dynamicIndices = new List<int>();
            var dynamicSources = new List<Transform>();
            var dynamicSourceLocalPositions = new List<Vector3>();
            var dynamicSourceLocalRotations = new List<Quaternion>();
            var dynamicProxies = new List<Transform>();

            for (int i = 0; i < count; i++)
            {
                CockpitControlAuthoring control = validControls[i];
                Collider srcCol = sourceColliders[i];

                controlKinds[i] = (byte)control.controlKind;
                soundTypes[i] = (byte)control.soundType;
                displayNames[i] = string.IsNullOrEmpty(control.displayName) ? control.name : control.displayName;
                stateLabelTables[i] = control.stateLabels ?? "";
                minValues[i] = control.minValue;
                maxValues[i] = control.maxValue;
                stepValues[i] = control.stepValue;

                byte f = CockpitControlFlags.None;
                if (control.wrapAround) f |= CockpitControlFlags.WrapAround;
                if (control.holdable) f |= CockpitControlFlags.Holdable;
                if (control.followTargetTransform) f |= CockpitControlFlags.FollowTargetTransform;
                if (control.vrTwistAcceleration) f |= CockpitControlFlags.VrTwistAcceleration;

                // Resolve Bus Keys
                int resolvedId = -1;
                CockpitBindingMode effectiveMode = control.bindingMode;
                if (IsBusBinding(control.bindingMode))
                {
                    if (TryResolveBusKey(control.bindingMode, control.busDataKey, out resolvedId))
                    {
                        busDataIds[i] = resolvedId;
                    }
                    else
                    {
                        ReportError(
                            $"{GetHierarchyPath(control.transform)}: Failed to resolve busDataKey '{control.busDataKey}' for {control.bindingMode}.",
                            throwOnBuildError,
                            ref summary);
                        effectiveMode = CockpitBindingMode.None;
                        busDataIds[i] = -1;
                    }
                }
                else
                {
                    busDataIds[i] = -1;
                }

                bindingModes[i] = (byte)effectiveMode;

                secondaryBusEventIds[i] = -1;
                if (IsBusEventBinding(effectiveMode) && !string.IsNullOrEmpty(control.secondaryBusEventKey))
                {
                    if (TryResolveBusKey(effectiveMode, control.secondaryBusEventKey, out int secId))
                    {
                        secondaryBusEventIds[i] = secId;
                    }
                    else
                    {
                        ReportError(
                            $"{GetHierarchyPath(control.transform)}: Failed to resolve secondaryBusEventKey '{control.secondaryBusEventKey}' for {effectiveMode}.",
                            throwOnBuildError,
                            ref summary);
                    }
                }

                // Guard Bus Key
                guardBusDataIds[i] = -1;
                if (control.controlKind == CockpitControlKind.GuardedButton && !string.IsNullOrEmpty(control.guardBusDataKey))
                {
                    if (TryResolveBusKey(CockpitBindingMode.BusBool, control.guardBusDataKey, out int guardId))
                    {
                        guardBusDataIds[i] = guardId;
                        f |= CockpitControlFlags.HasGuardBus;
                    }
                    else
                    {
                        ReportError(
                            $"{GetHierarchyPath(control.transform)}: Failed to resolve guardBusDataKey '{control.guardBusDataKey}'.",
                            throwOnBuildError,
                            ref summary);
                    }
                }

                flags[i] = f;

                // Handler & Legacy
                handlers[i] = control.handler;
                handlerControlIds[i] = control.handlerControlId;
                legacyTargets[i] = control.legacyTarget;
                legacyNetworkTargets[i] = (byte)control.legacyNetworkTarget;
                legacyPrimaryEvents[i] = control.legacyPrimaryEvent ?? "";
                legacyPrimaryReleaseEvents[i] = control.legacyPrimaryReleaseEvent ?? "";
                legacySecondaryEvents[i] = control.legacySecondaryEvent ?? "";
                legacyIncrementEvents[i] = control.legacyIncrementEvent ?? "";
                legacyDecrementEvents[i] = control.legacyDecrementEvent ?? "";
                primaryPulseMotionIds[i] = control.primaryPulseMotionId ?? "";
                primaryPulsePeaks[i] = control.primaryPulsePeak;
                secondaryPulseMotionIds[i] = control.secondaryPulseMotionId ?? "";
                secondaryPulsePeaks[i] = control.secondaryPulsePeak;

                // Create flattened Proxy Collider
                Collider dstCol = CreateFlattenedProxyCollider(
                    $"C_{i:000}_{control.name}",
                    srcCol,
                    root,
                    proxyRoot,
                    proxyLayer);

                proxyColliders[i] = dstCol;

                if (control.syncDynamicCollider && dstCol != null)
                {
                    Transform followSrc = control.dynamicFollowTarget != null
                        ? control.dynamicFollowTarget
                        : (control.overrideHighlightMesh != null ? control.overrideHighlightMesh.transform : control.transform);
                    dynamicIndices.Add(i);
                    dynamicSources.Add(followSrc);
                    dynamicSourceLocalPositions.Add(followSrc.InverseTransformPoint(control.transform.position));
                    dynamicSourceLocalRotations.Add(Quaternion.Inverse(followSrc.rotation) * control.transform.rotation);
                    dynamicProxies.Add(dstCol.transform);
                }

                if (control.disableSourceCollider)
                {
                    srcCol.enabled = false;
                }

                if (control.vrDragAxis.sqrMagnitude > 1e-6f)
                {
                    DecomposeRelativeTransform(root, control.transform, out _, out Quaternion ctrlRelRot, out _);
                    vrDragAxesLocal[i] = (ctrlRelRot * control.vrDragAxis).normalized;
                }
                else
                {
                    vrDragAxesLocal[i] = Vector3.forward;
                }

                // Precompute Highlight Geometry
                ComputeHighlightGeometry(
                    control,
                    srcCol,
                    root,
                    out highlightShapes[i],
                    out highlightLocalPositions[i],
                    out highlightLocalRotations[i],
                    out highlightLocalScales[i],
                    out highlightMeshes[i],
                    out highlightFollowTargets[i],
                    out highlightTargetLocalPositions[i],
                    out highlightTargetLocalRotations[i],
                    out highlightTargetLocalScales[i]);
            }

            summary.DynamicControlCount = dynamicIndices.Count;

            // Occlusion Colliders
            var allOccluders = root.GetComponentsInChildren<CockpitOcclusionAuthoring>(true);
            int occCount = 0;
            for (int i = 0; i < allOccluders.Length; i++)
            {
                CockpitOcclusionAuthoring occ = allOccluders[i];
                if (!occ.enabled) continue;

                Collider srcCol = occ.GetComponent<Collider>();
                if (srcCol == null)
                {
                    ReportError($"{GetHierarchyPath(occ.transform)}: Missing Collider on CockpitOcclusionAuthoring.", throwOnBuildError, ref summary);
                    continue;
                }

                CreateFlattenedProxyCollider(
                    $"OCC_{occCount:000}_{occ.name}",
                    srcCol,
                    root,
                    proxyRoot,
                    proxyLayer);

                if (occ.disableSourceCollider)
                {
                    srcCol.enabled = false;
                }

                occCount++;
            }
            summary.OccluderCount = occCount;

            // Keep proxy inactive by default; activated only when local desktop pilot enters cockpit
            proxyRootGo.SetActive(false);

            // Populate Registry fields
            registry.controlKinds = controlKinds;
            registry.bindingModes = bindingModes;
            registry.soundTypes = soundTypes;
            registry.flags = flags;
            registry.displayNames = displayNames;
            registry.stateLabelTables = stateLabelTables;
            registry.busDataIds = busDataIds;
            registry.secondaryBusEventIds = secondaryBusEventIds;
            registry.guardBusDataIds = guardBusDataIds;
            registry.minValues = minValues;
            registry.maxValues = maxValues;
            registry.stepValues = stepValues;
            registry.handlers = handlers;
            registry.handlerControlIds = handlerControlIds;
            registry.legacyTargets = legacyTargets;
            registry.legacyNetworkTargets = legacyNetworkTargets;
            registry.legacyPrimaryEvents = legacyPrimaryEvents;
            registry.legacyPrimaryReleaseEvents = legacyPrimaryReleaseEvents;
            registry.legacySecondaryEvents = legacySecondaryEvents;
            registry.legacyIncrementEvents = legacyIncrementEvents;
            registry.legacyDecrementEvents = legacyDecrementEvents;
            registry.primaryPulseMotionIds = primaryPulseMotionIds;
            registry.primaryPulsePeaks = primaryPulsePeaks;
            registry.secondaryPulseMotionIds = secondaryPulseMotionIds;
            registry.secondaryPulsePeaks = secondaryPulsePeaks;

            registry.highlightShapes = highlightShapes;
            registry.highlightLocalPositions = highlightLocalPositions;
            registry.highlightLocalRotations = highlightLocalRotations;
            registry.highlightLocalScales = highlightLocalScales;
            registry.highlightMeshes = highlightMeshes;
            registry.highlightFollowTargets = highlightFollowTargets;
            registry.highlightTargetLocalPositions = highlightTargetLocalPositions;
            registry.highlightTargetLocalRotations = highlightTargetLocalRotations;
            registry.highlightTargetLocalScales = highlightTargetLocalScales;

            registry.proxyRoot = proxyRoot;
            registry.proxyColliders = proxyColliders;
            registry.dynamicControlIndices = dynamicIndices.ToArray();
            registry.dynamicSourceTransforms = dynamicSources.ToArray();
            registry.dynamicSourceLocalPositions = dynamicSourceLocalPositions.ToArray();
            registry.dynamicSourceLocalRotations = dynamicSourceLocalRotations.ToArray();
            registry.dynamicProxyTransforms = dynamicProxies.ToArray();
            registry.vrDragAxesLocal = vrDragAxesLocal;

            EditorUtility.SetDirty(registry);
            UdonSharpEditorUtility.CopyProxyToUdon(registry);

            return summary;
        }

        public static bool TryResolveBusKey(CockpitBindingMode mode, string key, out int id)
        {
            id = -1;
            if (string.IsNullOrEmpty(key) || key == "Count") return false;

            Type enumType = GetBusEnumType(mode);
            if (enumType == null) return false;

            string[] names = Enum.GetNames(enumType);
            if (Array.IndexOf(names, key) < 0) return false;

            id = (int)Enum.Parse(enumType, key, false);
            return true;
        }

        public static Type GetBusEnumType(CockpitBindingMode mode)
        {
            switch (mode)
            {
                case CockpitBindingMode.BusBool: return typeof(AvionicsBusBoolDataIds);
                case CockpitBindingMode.BusInt: return typeof(AvionicsBusIntDataIds);
                case CockpitBindingMode.BusFloat: return typeof(AvionicsBusFloatDataIds);
                case CockpitBindingMode.BusByte: return typeof(AvionicsBusByteDataIds);
                case CockpitBindingMode.BusLocalEvent: return typeof(AvionicsBusLocalEventIds);
                case CockpitBindingMode.BusOwnerEvent: return typeof(AvionicsBusOwnerEventIds);
                default: return null;
            }
        }

        public static bool IsBusBinding(CockpitBindingMode mode)
        {
            return mode == CockpitBindingMode.BusBool ||
                   mode == CockpitBindingMode.BusInt ||
                   mode == CockpitBindingMode.BusFloat ||
                   mode == CockpitBindingMode.BusByte ||
                   mode == CockpitBindingMode.BusLocalEvent ||
                   mode == CockpitBindingMode.BusOwnerEvent;
        }

        public static bool IsBusEventBinding(CockpitBindingMode mode)
        {
            return mode == CockpitBindingMode.BusLocalEvent ||
                   mode == CockpitBindingMode.BusOwnerEvent;
        }

        private static Collider CreateFlattenedProxyCollider(
            string childName,
            Collider srcCol,
            Transform root,
            Transform proxyRoot,
            int proxyLayer)
        {
            var go = new GameObject(childName);
            go.layer = proxyLayer;
            Transform dstTr = go.transform;
            dstTr.SetParent(proxyRoot, false);

            DecomposeRelativeTransform(root, srcCol.transform, out Vector3 relPos, out Quaternion relRot, out Vector3 relScale);
            dstTr.localPosition = relPos;
            dstTr.localRotation = relRot;
            dstTr.localScale = relScale;

            Collider dstCol = null;
            if (srcCol is BoxCollider srcBox)
            {
                BoxCollider dstBox = go.AddComponent<BoxCollider>();
                dstBox.center = srcBox.center;
                dstBox.size = srcBox.size;
                dstCol = dstBox;
            }
            else if (srcCol is SphereCollider srcSphere)
            {
                SphereCollider dstSphere = go.AddComponent<SphereCollider>();
                dstSphere.center = srcSphere.center;
                dstSphere.radius = srcSphere.radius;
                dstCol = dstSphere;
            }
            else if (srcCol is CapsuleCollider srcCapsule)
            {
                CapsuleCollider dstCapsule = go.AddComponent<CapsuleCollider>();
                dstCapsule.center = srcCapsule.center;
                dstCapsule.radius = srcCapsule.radius;
                dstCapsule.height = srcCapsule.height;
                dstCapsule.direction = srcCapsule.direction;
                dstCol = dstCapsule;
            }
            else if (srcCol is MeshCollider srcMesh)
            {
                MeshCollider dstMesh = go.AddComponent<MeshCollider>();
                dstMesh.sharedMesh = srcMesh.sharedMesh;
                dstMesh.convex = true; // Unity requires convex=true for trigger MeshColliders
                dstCol = dstMesh;
            }

            if (dstCol != null)
            {
                dstCol.isTrigger = true;
            }

            return dstCol;
        }

        private static void ComputeHighlightGeometry(
            CockpitControlAuthoring auth,
            Collider srcCol,
            Transform root,
            out byte shape,
            out Vector3 localPos,
            out Quaternion localRot,
            out Vector3 localScale,
            out MeshFilter meshFilter,
            out Transform followTarget,
            out Vector3 targetLocalPos,
            out Quaternion targetLocalRot,
            out Vector3 targetLocalScale)
        {
            targetLocalPos = Vector3.zero;
            targetLocalRot = Quaternion.identity;
            targetLocalScale = Vector3.one;

            if (auth.overrideHighlightMesh != null)
            {
                shape = CockpitHighlightShapes.CustomMesh;
                meshFilter = auth.overrideHighlightMesh;
                Transform meshTr = meshFilter.transform;
                followTarget = auth.followTargetTransform ? meshTr : null;

                DecomposeRelativeTransform(root, meshTr, out localPos, out localRot, out localScale);
                if (auth.followTargetTransform)
                {
                    targetLocalPos = Vector3.zero;
                    targetLocalRot = Quaternion.identity;
                    targetLocalScale = localScale;
                }
                return;
            }

            meshFilter = null;
            followTarget = auth.followTargetTransform ? auth.transform : null;

            Vector3 colCenter = Vector3.zero;
            Vector3 colSize = Vector3.one;
            Quaternion colRotOffset = Quaternion.identity;

            if (srcCol is BoxCollider box)
            {
                shape = CockpitHighlightShapes.Box;
                colCenter = box.center;
                colSize = box.size + Vector3.one * HighlightPadding;
            }
            else if (srcCol is SphereCollider sphere)
            {
                shape = CockpitHighlightShapes.Sphere;
                colCenter = sphere.center;
                float d = sphere.radius * 2f + HighlightPadding;
                colSize = new Vector3(d, d, d);
            }
            else if (srcCol is CapsuleCollider cap)
            {
                shape = CockpitHighlightShapes.Cylinder;
                colCenter = cap.center;
                float d = cap.radius * 2f + HighlightPadding;
                float h = Mathf.Max(cap.height * 0.5f, cap.radius) + HighlightPadding * 0.5f;
                colSize = new Vector3(d, h, d);
                if (cap.direction == 0) colRotOffset = Quaternion.Euler(0f, 0f, 90f);
                else if (cap.direction == 2) colRotOffset = Quaternion.Euler(90f, 0f, 0f);
            }
            else if (srcCol is MeshCollider mc && mc.sharedMesh != null)
            {
                shape = CockpitHighlightShapes.Box;
                Bounds b = mc.sharedMesh.bounds;
                colCenter = b.center;
                colSize = b.size + Vector3.one * HighlightPadding;
            }
            else
            {
                shape = CockpitHighlightShapes.Box;
            }

            DecomposeRelativeTransform(root, auth.transform, out Vector3 trPos, out Quaternion trRot, out Vector3 trScale);
            localPos = trPos + trRot * Vector3.Scale(colCenter, trScale);
            localRot = trRot * colRotOffset;
            localScale = AbsVector(Vector3.Scale(colSize, trScale));

            if (auth.followTargetTransform)
            {
                targetLocalPos = colCenter;
                targetLocalRot = colRotOffset;
                targetLocalScale = localScale;
            }
        }

        private static void DecomposeRelativeTransform(
            Transform root,
            Transform target,
            out Vector3 localPosition,
            out Quaternion localRotation,
            out Vector3 localScale)
        {
            Matrix4x4 rel;
            if (target.IsChildOf(root))
            {
                rel = Matrix4x4.identity;
                Transform cur = target;
                while (cur != null && cur != root)
                {
                    rel = Matrix4x4.TRS(cur.localPosition, cur.localRotation, cur.localScale) * rel;
                    cur = cur.parent;
                }
            }
            else
            {
                rel = root.worldToLocalMatrix * target.localToWorldMatrix;
            }
            localPosition = rel.GetColumn(3);

            Vector3 col0 = rel.GetColumn(0);
            Vector3 col1 = rel.GetColumn(1);
            Vector3 col2 = rel.GetColumn(2);

            localScale = new Vector3(col0.magnitude, col1.magnitude, col2.magnitude);
            if (Vector3.Dot(Vector3.Cross(col0, col1), col2) < 0f)
            {
                localScale.x = -localScale.x;
            }

            if (col2.sqrMagnitude < 1e-8f || col1.sqrMagnitude < 1e-8f)
            {
                localRotation = Quaternion.identity;
            }
            else
            {
                localRotation = Quaternion.LookRotation(col2.normalized, col1.normalized);
            }
        }

        private static Vector3 AbsVector(Vector3 v)
        {
            return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        }

        private static bool IsApproximatelyUniform(Vector3 v)
        {
            return Mathf.Abs(v.x - v.y) < 0.001f && Mathf.Abs(v.y - v.z) < 0.001f;
        }

        private static void ReportError(string message, bool throwOnBuildError, ref BuildSummary summary)
        {
            summary.ErrorCount++;
            string full = "[CockpitInteraction] " + message;
            if (throwOnBuildError)
            {
                throw new BuildFailedException(full);
            }
            Debug.LogError(full);
        }

        public static string GetHierarchyPath(Transform t)
        {
            if (t == null) return "<null>";
            string path = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }
    }
}
