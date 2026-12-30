using System;
using System.Collections.Generic;
using Components.CockpitNext.Scripts.Runtime;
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
    public sealed class CockpitMotionBuildProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => -2000;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            BakeAllInScene(scene);
        }

        public static void BakeAllInScene(Scene scene)
        {
            if (!scene.IsValid())
            {
                return;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CockpitMotionAuthoring[] authorings = roots[i].GetComponentsInChildren<CockpitMotionAuthoring>(true);
                for (int j = 0; j < authorings.Length; j++)
                {
                    Bake(authorings[j], true);
                }
            }
        }

        public static bool Bake(CockpitMotionAuthoring authoring, bool logErrors)
        {
            if (authoring == null)
            {
                if (logErrors)
                {
                    Debug.LogError("CockpitMotionBuildProcessor: authoring is null.");
                }
                return false;
            }

            CockpitMotionController controller = authoring.controller;
            Transform rigRoot = authoring.rigRoot;
            CockpitMotionLibrary library = authoring.library;
            CockpitMotionProfile profile = authoring.profile;

            if (controller == null || rigRoot == null || library == null || profile == null)
            {
                if (logErrors)
                {
                    Debug.LogError("CockpitMotionBuildProcessor: missing controller, rigRoot, library, or profile.", authoring);
                }
                return false;
            }

            bool hadErrors = false;

            Dictionary<string, CockpitMotion> motionMap = new Dictionary<string, CockpitMotion>();
            if (library.motions != null)
            {
                for (int i = 0; i < library.motions.Length; i++)
                {
                    CockpitMotion motion = library.motions[i];
                    if (motion == null || string.IsNullOrEmpty(motion.id))
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: null or empty motion id at index " + i + ".", library);
                        }
                        hadErrors = true;
                        continue;
                    }

                    if (!motionMap.ContainsKey(motion.id))
                    {
                        motionMap.Add(motion.id, motion);
                    }
                    else
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: duplicate motion id '" + motion.id + "'.", library);
                        }
                        hadErrors = true;
                    }
                }
            }

            CockpitMotionBindingEntry[] entries = profile.entries ?? Array.Empty<CockpitMotionBindingEntry>();

            List<Transform> bones = new List<Transform>();
            List<Vector3> boneRestPositions = new List<Vector3>();
            List<Quaternion> boneRestRotations = new List<Quaternion>();
            List<Vector3> boneRestScales = new List<Vector3>();
            List<List<Vector2Int>> boneTrackRefs = new List<List<Vector2Int>>();
            Dictionary<Transform, int> boneToIndex = new Dictionary<Transform, int>();

            List<string> motionIds = new List<string>();
            List<byte> driveModes = new List<byte>();
            List<byte> busTypes = new List<byte>();
            List<int> busDataIds = new List<int>();
            List<byte> vector3Axes = new List<byte>();
            List<float> inMins = new List<float>();
            List<float> inMaxs = new List<float>();
            List<float> outMins = new List<float>();
            List<float> outMaxs = new List<float>();
            List<float> neutralValues = new List<float>();
            List<float> smoothSpeeds = new List<float>();
            List<float> pulseUpDurations = new List<float>();
            List<float> pulseDownDurations = new List<float>();
            List<float> rotaryStepsPerCycle = new List<float>();
            List<int> discreteOffsets = new List<int>();
            List<int> discreteCounts = new List<int>();
            List<int> discreteInputValues = new List<int>();
            List<float> discreteOutputValues = new List<float>();
            List<int> curveOffsets = new List<int>();
            List<int> curveCounts = new List<int>();
            List<float> curveInputValues = new List<float>();
            List<float> curveOutputValues = new List<float>();
            List<int> motionTrackOffsets = new List<int>();
            List<int> motionTrackCounts = new List<int>();

            List<int> trackBoneIndices = new List<int>();
            List<int> trackChannels = new List<int>();
            List<int> trackKeyOffsets = new List<int>();
            List<int> trackKeyCounts = new List<int>();
            List<float> keyTimes = new List<float>();
            List<Vector3> keyDisplacements = new List<Vector3>();
            List<Quaternion> keyRotations = new List<Quaternion>();
            List<Vector3> keyScaleFactors = new List<Vector3>();

            HashSet<int> subBoolSet = new HashSet<int>();
            HashSet<int> subIntSet = new HashSet<int>();
            HashSet<int> subByteSet = new HashSet<int>();
            HashSet<int> subFloatSet = new HashSet<int>();
            HashSet<int> subLocalEventSet = new HashSet<int>();
            HashSet<int> subOwnerEventSet = new HashSet<int>();
            List<int> continuousMotionIndices = new List<int>();
            List<int> infrequentMotionIndices = new List<int>();
            List<int> localEventMotionIndices = new List<int>();
            List<int> ownerEventMotionIndices = new List<int>();

            for (int e = 0; e < entries.Length; e++)
            {
                CockpitMotionBindingEntry entry = entries[e];
                if (entry == null || string.IsNullOrEmpty(entry.motionId))
                {
                    if (logErrors)
                    {
                        Debug.LogError("CockpitMotionBuildProcessor: null or empty binding entry at index " + e + ".", profile);
                    }
                    hadErrors = true;
                    continue;
                }

                CockpitMotion motion;
                if (!motionMap.TryGetValue(entry.motionId, out motion))
                {
                    if (logErrors)
                    {
                        Debug.LogError("CockpitMotionBuildProcessor: motion id '" + entry.motionId + "' not found in library.", profile);
                    }
                    hadErrors = true;
                    continue;
                }

                int motionIndex = motionIds.Count;
                bool isBusDriven = IsBusDrivenMode(entry.driveMode);
                CockpitMotionBusType resolvedBusType = isBusDriven ? entry.busType : CockpitMotionBusType.None;
                int resolvedBusId = -1;

                if (isBusDriven && resolvedBusType != CockpitMotionBusType.None)
                {
                    if (!TryResolveBusDataId(resolvedBusType, entry.busDataKey, out resolvedBusId))
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: invalid bus key '" + entry.busDataKey + "' for type " + resolvedBusType + " on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                        resolvedBusId = -1;
                    }
                }

                motionIds.Add(entry.motionId);
                driveModes.Add((byte)entry.driveMode);
                busTypes.Add((byte)resolvedBusType);
                busDataIds.Add(resolvedBusId);
                vector3Axes.Add((byte)entry.vector3Axis);
                inMins.Add(entry.inMin);
                inMaxs.Add(entry.inMax);
                outMins.Add(entry.outMin);
                outMaxs.Add(entry.outMax);
                neutralValues.Add(entry.useLibraryNeutral ? motion.neutral : entry.neutralValue);
                smoothSpeeds.Add(entry.smoothSpeed);
                pulseUpDurations.Add(entry.pulseUpDuration);
                pulseDownDurations.Add(entry.pulseDownDuration);
                rotaryStepsPerCycle.Add(entry.rotaryStepsPerCycle);

                int discreteStart = discreteInputValues.Count;
                int discreteCount = 0;
                if (entry.driveMode == CockpitMotionDriveMode.DiscreteState &&
                    entry.discreteInputs != null &&
                    entry.discreteOutputs != null)
                {
                    if (entry.discreteInputs.Length != entry.discreteOutputs.Length)
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: discrete table length mismatch on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                    }

                    int pairCount = Math.Min(entry.discreteInputs.Length, entry.discreteOutputs.Length);
                    for (int d = 0; d < pairCount; d++)
                    {
                        discreteInputValues.Add(entry.discreteInputs[d]);
                        discreteOutputValues.Add(entry.discreteOutputs[d]);
                        discreteCount++;
                    }
                }

                discreteOffsets.Add(discreteStart);
                discreteCounts.Add(discreteCount);

                int curveStart = curveInputValues.Count;
                int curveCount = 0;
                if (entry.driveMode == CockpitMotionDriveMode.Continuous &&
                    entry.curveInputs != null &&
                    entry.curveOutputs != null &&
                    (entry.curveInputs.Length > 0 || entry.curveOutputs.Length > 0))
                {
                    bool curveValid = true;
                    if (entry.curveInputs.Length != entry.curveOutputs.Length)
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: curve table length mismatch on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                        curveValid = false;
                    }

                    int pairCount = Math.Min(entry.curveInputs.Length, entry.curveOutputs.Length);
                    if (pairCount < 2)
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: curve table requires at least 2 points on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                        curveValid = false;
                    }

                    if (curveValid)
                    {
                        for (int c = 1; c < pairCount; c++)
                        {
                            if (!(entry.curveInputs[c] > entry.curveInputs[c - 1]))
                            {
                                if (logErrors)
                                {
                                    Debug.LogError("CockpitMotionBuildProcessor: curveInputs must be strictly increasing on motion '" + entry.motionId + "'.", profile);
                                }
                                hadErrors = true;
                                curveValid = false;
                                break;
                            }
                        }
                    }

                    if (curveValid)
                    {
                        for (int c = 0; c < pairCount; c++)
                        {
                            curveInputValues.Add(entry.curveInputs[c]);
                            curveOutputValues.Add(entry.curveOutputs[c]);
                            curveCount++;
                        }
                    }
                }

                curveOffsets.Add(curveStart);
                curveCounts.Add(curveCount);

                if (resolvedBusType == CockpitMotionBusType.LocalEvent ||
                    resolvedBusType == CockpitMotionBusType.OwnerEvent)
                {
                    if (entry.driveMode != CockpitMotionDriveMode.MomentaryPulse)
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: bus type " + resolvedBusType + " only supports MomentaryPulse on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                    }
                    else if (resolvedBusId >= 0)
                    {
                        if (resolvedBusType == CockpitMotionBusType.LocalEvent)
                        {
                            subLocalEventSet.Add(resolvedBusId);
                            localEventMotionIndices.Add(motionIndex);
                        }
                        else
                        {
                            subOwnerEventSet.Add(resolvedBusId);
                            ownerEventMotionIndices.Add(motionIndex);
                        }
                    }
                }
                else if (entry.driveMode == CockpitMotionDriveMode.Continuous)
                {
                    if (resolvedBusId >= 0)
                    {
                        continuousMotionIndices.Add(motionIndex);
                    }
                }
                else if (IsInfrequentBusMode(entry.driveMode) && resolvedBusId >= 0)
                {
                    if (resolvedBusType == CockpitMotionBusType.Bool)
                    {
                        subBoolSet.Add(resolvedBusId);
                        infrequentMotionIndices.Add(motionIndex);
                    }
                    else if (resolvedBusType == CockpitMotionBusType.Int)
                    {
                        subIntSet.Add(resolvedBusId);
                        infrequentMotionIndices.Add(motionIndex);
                    }
                    else if (resolvedBusType == CockpitMotionBusType.Byte)
                    {
                        subByteSet.Add(resolvedBusId);
                        infrequentMotionIndices.Add(motionIndex);
                    }
                    else if (resolvedBusType == CockpitMotionBusType.Float)
                    {
                        subFloatSet.Add(resolvedBusId);
                        infrequentMotionIndices.Add(motionIndex);
                    }
                    else
                    {
                        if (logErrors)
                        {
                            Debug.LogError("CockpitMotionBuildProcessor: bus type " + resolvedBusType + " is not supported for infrequent mode " + entry.driveMode + " on motion '" + entry.motionId + "'.", profile);
                        }
                        hadErrors = true;
                    }
                }

                int trackStart = trackBoneIndices.Count;
                int trackCount = 0;

                if (motion.tracks != null)
                {
                    for (int t = 0; t < motion.tracks.Length; t++)
                    {
                        CockpitMotionTrack track = motion.tracks[t];
                        if (track == null)
                        {
                            if (logErrors)
                            {
                                Debug.LogError("CockpitMotionBuildProcessor: null track at index " + t + " in motion '" + entry.motionId + "'.", library);
                            }
                            hadErrors = true;
                            continue;
                        }

                        if (track.time == null || track.time.Length == 0)
                        {
                            if (logErrors)
                            {
                                Debug.LogError("CockpitMotionBuildProcessor: empty track keys for '" + track.path + "' in motion '" + entry.motionId + "'.", library);
                            }
                            hadErrors = true;
                            continue;
                        }

                        Transform bone = string.IsNullOrEmpty(track.path) ? rigRoot : rigRoot.Find(track.path);
                        if (bone == null)
                        {
                            if (logErrors)
                            {
                                Debug.LogError("CockpitMotionBuildProcessor: bone path '" + track.path + "' not found under '" + rigRoot.name + "' for motion '" + entry.motionId + "'.", authoring);
                            }
                            hadErrors = true;
                            continue;
                        }

                        int boneIndex;
                        if (!boneToIndex.TryGetValue(bone, out boneIndex))
                        {
                            boneIndex = bones.Count;
                            boneToIndex.Add(bone, boneIndex);
                            bones.Add(bone);
                            boneRestPositions.Add(bone.localPosition);
                            boneRestRotations.Add(bone.localRotation);
                            boneRestScales.Add(bone.localScale);
                            boneTrackRefs.Add(new List<Vector2Int>());
                        }

                        int keyStart = keyTimes.Count;
                        int keyCount = track.time.Length;
                        bool hasDisp = track.displacement != null;
                        bool hasRot = track.rotation != null;
                        bool hasScale = track.scaleFactor != null;

                        for (int k = 0; k < keyCount; k++)
                        {
                            keyTimes.Add(track.time[k]);
                            keyDisplacements.Add(hasDisp && k < track.displacement.Length ? track.displacement[k] : Vector3.zero);
                            keyRotations.Add(hasRot && k < track.rotation.Length ? track.rotation[k] : Quaternion.identity);
                            keyScaleFactors.Add(hasScale && k < track.scaleFactor.Length ? track.scaleFactor[k] : Vector3.one);
                        }

                        int trackIndex = trackBoneIndices.Count;
                        trackBoneIndices.Add(boneIndex);
                        trackChannels.Add(track.channels);
                        trackKeyOffsets.Add(keyStart);
                        trackKeyCounts.Add(keyCount);
                        trackCount++;

                        boneTrackRefs[boneIndex].Add(new Vector2Int(motionIndex, trackIndex));
                    }
                }

                motionTrackOffsets.Add(trackStart);
                motionTrackCounts.Add(trackCount);
            }

            List<int> boneTrackRefOffsets = new List<int>(bones.Count);
            List<int> boneTrackRefCounts = new List<int>(bones.Count);
            List<int> boneTrackRefMotionIndices = new List<int>();
            List<int> boneTrackRefTrackIndices = new List<int>();

            for (int b = 0; b < bones.Count; b++)
            {
                List<Vector2Int> refs = boneTrackRefs[b];
                boneTrackRefOffsets.Add(boneTrackRefMotionIndices.Count);
                boneTrackRefCounts.Add(refs.Count);
                for (int r = 0; r < refs.Count; r++)
                {
                    boneTrackRefMotionIndices.Add(refs[r].x);
                    boneTrackRefTrackIndices.Add(refs[r].y);
                }
            }

            controller.bones = bones.ToArray();
            controller.boneRestPositions = boneRestPositions.ToArray();
            controller.boneRestRotations = boneRestRotations.ToArray();
            controller.boneRestScales = boneRestScales.ToArray();
            controller.boneTrackRefOffsets = boneTrackRefOffsets.ToArray();
            controller.boneTrackRefCounts = boneTrackRefCounts.ToArray();
            controller.boneTrackRefMotionIndices = boneTrackRefMotionIndices.ToArray();
            controller.boneTrackRefTrackIndices = boneTrackRefTrackIndices.ToArray();

            controller.motionIds = motionIds.ToArray();
            controller.driveModes = driveModes.ToArray();
            controller.busTypes = busTypes.ToArray();
            controller.busDataIds = busDataIds.ToArray();
            controller.vector3Axes = vector3Axes.ToArray();
            controller.inMins = inMins.ToArray();
            controller.inMaxs = inMaxs.ToArray();
            controller.outMins = outMins.ToArray();
            controller.outMaxs = outMaxs.ToArray();
            controller.neutralValues = neutralValues.ToArray();
            controller.smoothSpeeds = smoothSpeeds.ToArray();
            controller.pulseUpDurations = pulseUpDurations.ToArray();
            controller.pulseDownDurations = pulseDownDurations.ToArray();
            controller.rotaryStepsPerCycle = rotaryStepsPerCycle.ToArray();
            controller.discreteOffsets = discreteOffsets.ToArray();
            controller.discreteCounts = discreteCounts.ToArray();
            controller.discreteInputValues = discreteInputValues.ToArray();
            controller.discreteOutputValues = discreteOutputValues.ToArray();
            controller.curveOffsets = curveOffsets.ToArray();
            controller.curveCounts = curveCounts.ToArray();
            controller.curveInputValues = curveInputValues.ToArray();
            controller.curveOutputValues = curveOutputValues.ToArray();
            controller.motionTrackOffsets = motionTrackOffsets.ToArray();
            controller.motionTrackCounts = motionTrackCounts.ToArray();

            controller.subscribedBoolIds = ToSortedArray(subBoolSet);
            controller.subscribedIntIds = ToSortedArray(subIntSet);
            controller.subscribedByteIds = ToSortedArray(subByteSet);
            controller.subscribedFloatIds = ToSortedArray(subFloatSet);
            controller.subscribedLocalEventIds = ToSortedArray(subLocalEventSet);
            controller.subscribedOwnerEventIds = ToSortedArray(subOwnerEventSet);
            controller.continuousMotionIndices = continuousMotionIndices.ToArray();
            controller.infrequentMotionIndices = infrequentMotionIndices.ToArray();
            controller.localEventMotionIndices = localEventMotionIndices.ToArray();
            controller.ownerEventMotionIndices = ownerEventMotionIndices.ToArray();

            controller.trackBoneIndices = trackBoneIndices.ToArray();
            controller.trackChannels = trackChannels.ToArray();
            controller.trackKeyOffsets = trackKeyOffsets.ToArray();
            controller.trackKeyCounts = trackKeyCounts.ToArray();
            controller.keyTimes = keyTimes.ToArray();
            controller.keyDisplacements = keyDisplacements.ToArray();
            controller.keyRotations = keyRotations.ToArray();
            controller.keyScaleFactors = keyScaleFactors.ToArray();

            EditorUtility.SetDirty(controller);
            if (PrefabUtility.IsPartOfPrefabInstance(controller))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
            }

            if (!PrefabUtility.IsPartOfPrefabAsset(controller))
            {
                UdonSharpEditorUtility.CopyProxyToUdon(controller);
            }

            return !hadErrors;
        }

        private static bool IsBusDrivenMode(CockpitMotionDriveMode mode)
        {
            return mode == CockpitMotionDriveMode.Continuous ||
                   mode == CockpitMotionDriveMode.DiscreteState ||
                   mode == CockpitMotionDriveMode.MomentaryPulse ||
                   mode == CockpitMotionDriveMode.RotaryIncremental;
        }

        private static bool IsInfrequentBusMode(CockpitMotionDriveMode mode)
        {
            return mode == CockpitMotionDriveMode.DiscreteState ||
                   mode == CockpitMotionDriveMode.MomentaryPulse ||
                   mode == CockpitMotionDriveMode.RotaryIncremental;
        }

        private static int[] ToSortedArray(HashSet<int> set)
        {
            int[] arr = new int[set.Count];
            set.CopyTo(arr);
            Array.Sort(arr);
            return arr;
        }

        private static bool TryResolveBusDataId(CockpitMotionBusType busType, string key, out int id)
        {
            id = -1;
            if (string.IsNullOrEmpty(key) || key == "Count")
            {
                return false;
            }

            switch (busType)
            {
                case CockpitMotionBusType.Bool:
                {
                    AvionicsBusBoolDataIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusBoolDataIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusBoolDataIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.Int:
                {
                    AvionicsBusIntDataIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusIntDataIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusIntDataIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.Byte:
                {
                    AvionicsBusByteDataIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusByteDataIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusByteDataIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.Float:
                {
                    AvionicsBusFloatDataIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusFloatDataIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusFloatDataIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.Vector3:
                {
                    AvionicsBusVector3DataIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusVector3DataIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusVector3DataIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.LocalEvent:
                {
                    AvionicsBusLocalEventIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusLocalEventIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusLocalEventIds.Count;
                    }
                    return false;
                }
                case CockpitMotionBusType.OwnerEvent:
                {
                    AvionicsBusOwnerEventIds value;
                    if (Enum.TryParse(key, false, out value) && value != AvionicsBusOwnerEventIds.Count)
                    {
                        id = (int)value;
                        return id >= 0 && id < (int)AvionicsBusOwnerEventIds.Count;
                    }
                    return false;
                }
                default:
                    return false;
            }
        }
    }

    [CustomEditor(typeof(CockpitMotionAuthoring))]
    public sealed class CockpitMotionAuthoringEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();

            if (GUILayout.Button("Bake & Validate Now"))
            {
                CockpitMotionAuthoring authoring = (CockpitMotionAuthoring)target;
                bool ok = CockpitMotionBuildProcessor.Bake(authoring, true);
                if (ok)
                {
                    int motionCount = authoring.controller != null && authoring.controller.motionIds != null
                        ? authoring.controller.motionIds.Length
                        : 0;
                    int boneCount = authoring.controller != null && authoring.controller.bones != null
                        ? authoring.controller.bones.Length
                        : 0;
                    Debug.Log("CockpitMotionBuildProcessor: baked " + motionCount + " motions and " + boneCount + " bones.", authoring);
                }
            }
        }
    }
}
