using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;
using VRC.SDK3.Data;
using VRC.Udon.Common.Interfaces;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction
{
    /// <summary>
    /// Shared SoA registry for all cockpit controls on an aircraft.
    /// Input-device agnostic: Desktop (and future VR) drivers call _ExecuteAction / _GetValueDisplayText.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class CockpitControlRegistry : AbstractAvionicsBusClient
    {
        [Header("References")]
        public Transform cockpitInteractionRoot;
        public CockpitInteractionSoundPlayer soundPlayer;
        public CockpitMotionController motionController;

        [Header("Proxy Raycast Space")]
        [Tooltip("Dedicated Physics Layer for proxy colliders (VRChat custom layers 22-31).")]
        public int proxyLayer = 30;

        [Header("Baked Proxy Data (Populated by Build Processor)")]
        [HideInInspector] public Transform proxyRoot;
        [HideInInspector] public Collider[] proxyColliders;
        [HideInInspector] public int[] dynamicControlIndices;
        [HideInInspector] public Transform[] dynamicSourceTransforms;
        [HideInInspector] public Vector3[] dynamicSourceLocalPositions;
        [HideInInspector] public Quaternion[] dynamicSourceLocalRotations;
        [HideInInspector] public Transform[] dynamicProxyTransforms;
        [HideInInspector] public Vector3[] vrDragAxesLocal;

        [Header("Baked SoA Control Table (Populated by Build Processor)")]
        [HideInInspector] public byte[] controlKinds;
        [HideInInspector] public byte[] bindingModes;
        [HideInInspector] public byte[] soundTypes;
        [HideInInspector] public byte[] flags;
        [HideInInspector] public string[] displayNames;
        [HideInInspector] public string[] stateLabelTables;

        [HideInInspector] public int[] busDataIds;
        [HideInInspector] public int[] secondaryBusEventIds;
        [HideInInspector] public int[] guardBusDataIds;
        [HideInInspector] public float[] minValues;
        [HideInInspector] public float[] maxValues;
        [HideInInspector] public float[] stepValues;

        [HideInInspector] public AbstractCockpitControlHandler[] handlers;
        [HideInInspector] public int[] handlerControlIds;

        [HideInInspector] public UdonSharpBehaviour[] legacyTargets;
        [HideInInspector] public byte[] legacyNetworkTargets;
        [HideInInspector] public string[] legacyPrimaryEvents;
        [HideInInspector] public string[] legacyPrimaryReleaseEvents;
        [HideInInspector] public string[] legacySecondaryEvents;
        [HideInInspector] public string[] legacyIncrementEvents;
        [HideInInspector] public string[] legacyDecrementEvents;

        [HideInInspector] public string[] primaryPulseMotionIds;
        [HideInInspector] public float[] primaryPulsePeaks;
        [HideInInspector] public string[] secondaryPulseMotionIds;
        [HideInInspector] public float[] secondaryPulsePeaks;

        [Header("Baked Highlight Geometry (Relative to CockpitInteractionRoot or FollowTarget)")]
        [HideInInspector] public byte[] highlightShapes;
        [HideInInspector] public Vector3[] highlightLocalPositions;
        [HideInInspector] public Quaternion[] highlightLocalRotations;
        [HideInInspector] public Vector3[] highlightLocalScales;
        [HideInInspector] public MeshFilter[] highlightMeshes;
        [HideInInspector] public Transform[] highlightFollowTargets;
        [HideInInspector] public Vector3[] highlightTargetLocalPositions;
        [HideInInspector] public Quaternion[] highlightTargetLocalRotations;
        [HideInInspector] public Vector3[] highlightTargetLocalScales;

        [NonSerialized] private bool _busReady;
        [NonSerialized] private bool[] _localGuardOpen;
        [NonSerialized] private bool _proxyLookupInitialized;
        [NonSerialized] private DataDictionary _colliderToIndex;
        [NonSerialized] private bool _proxyActiveExplicitlySet;
        [NonSerialized] private int[] _primaryPulseMotionSlots;
        [NonSerialized] private int[] _secondaryPulseMotionSlots;

        [NonSerialized] public Vector3 lastHitLocalPoint;
        [NonSerialized] public Vector3 lastHitLocalNormal;
        [NonSerialized] public float lastHitDistance;
        [NonSerialized] public bool lastHitAnyProxy;

        private void Start()
        {
            if (!_proxyActiveExplicitlySet && proxyRoot != null)
            {
                proxyRoot.gameObject.SetActive(false);
            }
        }

        protected override void _OnAvionicsBusStart()
        {
            _busReady = true;
            var count = _GetControlCount();
            _localGuardOpen = new bool[count];
            EnsureProxyLookup();
        }

        protected override void _OnAvionicsBusPostStart()
        {
            int count = _GetControlCount();
            _primaryPulseMotionSlots = new int[count];
            _secondaryPulseMotionSlots = new int[count];
            for (int i = 0; i < count; i++)
            {
                _primaryPulseMotionSlots[i] = -1;
                _secondaryPulseMotionSlots[i] = -1;
                if (motionController == null) continue;

                if (primaryPulseMotionIds != null && i < primaryPulseMotionIds.Length && !string.IsNullOrEmpty(primaryPulseMotionIds[i]))
                {
                    _primaryPulseMotionSlots[i] = motionController._FindMotionSlot(primaryPulseMotionIds[i]);
                }

                if (secondaryPulseMotionIds != null && i < secondaryPulseMotionIds.Length && !string.IsNullOrEmpty(secondaryPulseMotionIds[i]))
                {
                    _secondaryPulseMotionSlots[i] = motionController._FindMotionSlot(secondaryPulseMotionIds[i]);
                }
            }
        }

        private void EnsureProxyLookup()
        {
            if (_proxyLookupInitialized) return;
            _proxyLookupInitialized = true;
            _colliderToIndex = new DataDictionary();
            if (proxyColliders == null) return;

            for (int i = 0; i < proxyColliders.Length; i++)
            {
                Collider col = proxyColliders[i];
                if (col != null)
                {
                    _colliderToIndex.SetValue(new DataToken((object)col), new DataToken(i));
                }
            }
        }

        public void _SetProxyActive(bool active)
        {
            _proxyActiveExplicitlySet = true;
            if (active)
            {
                EnsureProxyLookup();
            }

            if (proxyRoot != null)
            {
                proxyRoot.gameObject.SetActive(active);
            }
        }

        public void _SyncDynamicProxyColliders()
        {
            if (cockpitInteractionRoot == null || dynamicControlIndices == null || dynamicSourceTransforms == null || dynamicProxyTransforms == null)
            {
                return;
            }

            Quaternion invRootRot = Quaternion.Inverse(cockpitInteractionRoot.rotation);
            int len = dynamicControlIndices.Length;
            bool hasLocalOffsets = dynamicSourceLocalPositions != null && dynamicSourceLocalRotations != null;
            for (int i = 0; i < len; i++)
            {
                Transform src = dynamicSourceTransforms[i];
                Transform dst = dynamicProxyTransforms[i];
                if (src == null || dst == null) continue;

                if (hasLocalOffsets && i < dynamicSourceLocalPositions.Length && i < dynamicSourceLocalRotations.Length)
                {
                    Vector3 worldPos = src.TransformPoint(dynamicSourceLocalPositions[i]);
                    Quaternion worldRot = src.rotation * dynamicSourceLocalRotations[i];
                    dst.localPosition = cockpitInteractionRoot.InverseTransformPoint(worldPos);
                    dst.localRotation = invRootRot * worldRot;
                }
                else
                {
                    dst.localPosition = cockpitInteractionRoot.InverseTransformPoint(src.position);
                    dst.localRotation = invRootRot * src.rotation;
                }
            }
        }

        public int _RaycastControl(Vector3 localOrigin, Vector3 localDir, float maxDistance, float sphereFallbackRadius)
        {
            EnsureProxyLookup();

            lastHitAnyProxy = false;
            lastHitLocalPoint = Vector3.zero;
            lastHitLocalNormal = Vector3.up;
            lastHitDistance = maxDistance;

            if (proxyRoot == null || cockpitInteractionRoot == null) return -1;

            Vector3 proxyOrigin = proxyRoot.TransformPoint(localOrigin);
            Vector3 proxyDir = proxyRoot.TransformDirection(localDir).normalized;
            int layerMask = 1 << proxyLayer;
            float occluderLimit = maxDistance;

            if (Physics.Raycast(proxyOrigin, proxyDir, out RaycastHit hit, maxDistance, layerMask, QueryTriggerInteraction.Collide))
            {
                lastHitAnyProxy = true;
                lastHitLocalPoint = proxyRoot.InverseTransformPoint(hit.point);
                lastHitLocalNormal = proxyRoot.InverseTransformDirection(hit.normal);
                lastHitDistance = hit.distance;

                if (_colliderToIndex != null && _colliderToIndex.TryGetValue(new DataToken((object)hit.collider), out DataToken token))
                {
                    return token.Int;
                }

                occluderLimit = hit.distance;
            }

            if (sphereFallbackRadius > 0.0001f)
            {
                if (Physics.SphereCast(proxyOrigin, sphereFallbackRadius, proxyDir, out RaycastHit sHit, occluderLimit, layerMask, QueryTriggerInteraction.Collide))
                {
                    if (sHit.distance <= occluderLimit + 0.002f &&
                        _colliderToIndex != null &&
                        _colliderToIndex.TryGetValue(new DataToken((object)sHit.collider), out DataToken sToken))
                    {
                        lastHitAnyProxy = true;
                        lastHitLocalPoint = proxyRoot.InverseTransformPoint(sHit.point);
                        lastHitLocalNormal = proxyRoot.InverseTransformDirection(sHit.normal);
                        lastHitDistance = sHit.distance;
                        return sToken.Int;
                    }
                }
            }

            return -1;
        }

        public Vector3 _GetControlCenterLocal(int index)
        {
            if (index < 0 || index >= _GetControlCount()) return Vector3.zero;

            if ((flags[index] & CockpitControlFlags.FollowTargetTransform) != 0 &&
                highlightFollowTargets != null &&
                highlightFollowTargets[index] != null &&
                cockpitInteractionRoot != null)
            {
                Vector3 worldPos = highlightFollowTargets[index].TransformPoint(highlightTargetLocalPositions[index]);
                return cockpitInteractionRoot.InverseTransformPoint(worldPos);
            }

            return highlightLocalPositions != null ? highlightLocalPositions[index] : Vector3.zero;
        }

        public Vector3 _GetVrDragAxisLocal(int index)
        {
            if (vrDragAxesLocal != null && index >= 0 && index < vrDragAxesLocal.Length && vrDragAxesLocal[index].sqrMagnitude > 1e-6f)
            {
                return vrDragAxesLocal[index];
            }

            return Vector3.forward;
        }

        public int _GetControlCount()
        {
            return controlKinds == null ? 0 : controlKinds.Length;
        }

        public bool _IsGuardOpen(int index)
        {
            if (index < 0 || index >= _GetControlCount()) return false;
            if (controlKinds[index] != CockpitControlKinds.GuardedButton) return true;

            if ((flags[index] & CockpitControlFlags.HasGuardBus) != 0)
            {
                if (!_busReady || guardBusDataIds == null || guardBusDataIds[index] < 0) return false;
                return _ReadBool((AvionicsBusBoolDataIds)guardBusDataIds[index]);
            }

            if (_localGuardOpen == null || index >= _localGuardOpen.Length) return false;
            return _localGuardOpen[index];
        }

        public void _ExecuteAction(int index, byte action, float value)
        {
            if (index < 0 || index >= _GetControlCount()) return;

            byte kind = controlKinds[index];
            if (kind == CockpitControlKinds.GuardedButton)
            {
                if (action == CockpitControlActions.ToggleGuard || action == CockpitControlActions.SecondaryPress)
                {
                    ToggleGuardState(index);
                    PlaySound(CockpitSoundTypes.GuardCover);
                    return;
                }

                if (!_IsGuardOpen(index))
                {
                    return;
                }
            }

            bool executed = false;
            byte mode = bindingModes[index];

            switch (mode)
            {
                case CockpitBindingModes.BusBool:
                    executed = ExecuteBusBool(index, kind, action);
                    break;
                case CockpitBindingModes.BusInt:
                    executed = ExecuteBusInt(index, action, value);
                    break;
                case CockpitBindingModes.BusByte:
                    executed = ExecuteBusByte(index, action, value);
                    break;
                case CockpitBindingModes.BusFloat:
                    executed = ExecuteBusFloat(index, action, value);
                    break;
                case CockpitBindingModes.Handler:
                    if (handlers != null && handlers[index] != null)
                    {
                        handlers[index]._OnControlAction(handlerControlIds[index], action, value);
                        executed = action != CockpitControlActions.PrimaryRelease && action != CockpitControlActions.SetAxisDelta;
                    }
                    break;
                case CockpitBindingModes.LegacyEvents:
                    executed = ExecuteLegacyEvent(index, action);
                    break;
                case CockpitBindingModes.BusLocalEvent:
                    executed = ExecuteBusEvent(index, action, false);
                    break;
                case CockpitBindingModes.BusOwnerEvent:
                    executed = ExecuteBusEvent(index, action, true);
                    break;
            }

            if (executed)
            {
                PlaySound(soundTypes[index]);
                if (motionController != null)
                {
                    if (action == CockpitControlActions.PrimaryPress &&
                        _primaryPulseMotionSlots != null &&
                        index < _primaryPulseMotionSlots.Length &&
                        _primaryPulseMotionSlots[index] >= 0)
                    {
                        float peak = (primaryPulsePeaks != null && index < primaryPulsePeaks.Length) ? primaryPulsePeaks[index] : 1f;
                        motionController._TriggerPulseTo(_primaryPulseMotionSlots[index], peak);
                    }
                    else if (action == CockpitControlActions.SecondaryPress &&
                             _secondaryPulseMotionSlots != null &&
                             index < _secondaryPulseMotionSlots.Length &&
                             _secondaryPulseMotionSlots[index] >= 0)
                    {
                        float peak = (secondaryPulsePeaks != null && index < secondaryPulsePeaks.Length) ? secondaryPulsePeaks[index] : 0f;
                        motionController._TriggerPulseTo(_secondaryPulseMotionSlots[index], peak);
                    }
                }
            }
        }

        public string _GetValueDisplayText(int index)
        {
            if (index < 0 || index >= _GetControlCount()) return "";

            if (controlKinds[index] == CockpitControlKinds.GuardedButton && !_IsGuardOpen(index))
            {
                return "GUARD CLOSED";
            }

            byte mode = bindingModes[index];
            switch (mode)
            {
                case CockpitBindingModes.Handler:
                    if (handlers != null && handlers[index] != null)
                    {
                        return handlers[index]._GetControlValueText(handlerControlIds[index]);
                    }
                    return "";

                case CockpitBindingModes.BusBool:
                    if (!_busReady || busDataIds == null || busDataIds[index] < 0) return "";
                    bool boolVal = _ReadBool((AvionicsBusBoolDataIds)busDataIds[index]);
                    return LookupLabel(stateLabelTables[index], boolVal ? 1 : 0, boolVal ? "ON" : "OFF");

                case CockpitBindingModes.BusInt:
                    if (!_busReady || busDataIds == null || busDataIds[index] < 0) return "";
                    int intVal = _ReadInt((AvionicsBusIntDataIds)busDataIds[index]);
                    int minInt = Mathf.RoundToInt(minValues[index]);
                    return LookupLabel(stateLabelTables[index], intVal - minInt, intVal.ToString());

                case CockpitBindingModes.BusByte:
                    if (!_busReady || busDataIds == null || busDataIds[index] < 0) return "";
                    int byteVal = _ReadByte((AvionicsBusByteDataIds)busDataIds[index]);
                    int minByte = Mathf.RoundToInt(minValues[index]);
                    return LookupLabel(stateLabelTables[index], byteVal - minByte, byteVal.ToString());

                case CockpitBindingModes.BusFloat:
                    if (!_busReady || busDataIds == null || busDataIds[index] < 0) return "";
                    float floatVal = _ReadFloat((AvionicsBusFloatDataIds)busDataIds[index]);
                    return floatVal.ToString("F2");

                default:
                    return "";
            }
        }

        private void ToggleGuardState(int index)
        {
            if ((flags[index] & CockpitControlFlags.HasGuardBus) != 0)
            {
                if (!_busReady || guardBusDataIds == null || guardBusDataIds[index] < 0) return;
                var id = (AvionicsBusBoolDataIds)guardBusDataIds[index];
                _WriteAndNotifyBool(id, !_ReadBool(id));
                return;
            }

            if (_localGuardOpen == null) _localGuardOpen = new bool[_GetControlCount()];
            _localGuardOpen[index] = !_localGuardOpen[index];
        }

        private bool ExecuteBusBool(int index, byte kind, byte action)
        {
            if (!_busReady || busDataIds == null || busDataIds[index] < 0) return false;
            var id = (AvionicsBusBoolDataIds)busDataIds[index];
            bool holdable = (flags[index] & CockpitControlFlags.Holdable) != 0;

            if (kind == CockpitControlKinds.PushButton)
            {
                if (action == CockpitControlActions.PrimaryPress)
                {
                    _WriteAndNotifyBool(id, true);
                    return true;
                }

                if (action == CockpitControlActions.PrimaryRelease && holdable)
                {
                    _WriteAndNotifyBool(id, false);
                    return false;
                }

                return false;
            }

            if (action == CockpitControlActions.PrimaryPress)
            {
                _WriteAndNotifyBool(id, !_ReadBool(id));
                return true;
            }

            return false;
        }

        private bool ExecuteBusInt(int index, byte action, float value)
        {
            if (!_busReady || busDataIds == null || busDataIds[index] < 0) return false;

            int delta = ResolveDiscreteDelta(index, action, value);
            if (delta == 0) return false;

            var id = (AvionicsBusIntDataIds)busDataIds[index];
            int current = _ReadInt(id);
            int min = Mathf.RoundToInt(minValues[index]);
            int max = Mathf.RoundToInt(maxValues[index]);
            int next = ApplyDiscreteBounds(current + delta, min, max, (flags[index] & CockpitControlFlags.WrapAround) != 0);

            if (next == current) return false;
            _WriteAndNotifyInt(id, next);
            return true;
        }

        private bool ExecuteBusByte(int index, byte action, float value)
        {
            if (!_busReady || busDataIds == null || busDataIds[index] < 0) return false;

            int delta = ResolveDiscreteDelta(index, action, value);
            if (delta == 0) return false;

            var id = (AvionicsBusByteDataIds)busDataIds[index];
            int current = _ReadByte(id);
            int min = Mathf.Clamp(Mathf.RoundToInt(minValues[index]), 0, 255);
            int max = Mathf.Clamp(Mathf.RoundToInt(maxValues[index]), min, 255);
            int next = ApplyDiscreteBounds(current + delta, min, max, (flags[index] & CockpitControlFlags.WrapAround) != 0);

            if (next == current) return false;
            _WriteAndNotifyByte(id, (byte)next);
            return true;
        }

        private bool ExecuteBusFloat(int index, byte action, float value)
        {
            if (!_busReady || busDataIds == null || busDataIds[index] < 0) return false;

            float min = minValues[index];
            float max = maxValues[index];
            float step = stepValues[index];
            float delta = 0f;

            if (action == CockpitControlActions.Increment || action == CockpitControlActions.PrimaryPress)
            {
                float mult = value != 0f ? Mathf.Abs(value) : 1f;
                delta = step * mult;
            }
            else if (action == CockpitControlActions.Decrement || action == CockpitControlActions.SecondaryPress)
            {
                float mult = value != 0f ? Mathf.Abs(value) : 1f;
                delta = -step * mult;
            }
            else if (action == CockpitControlActions.SetAxisDelta)
            {
                delta = value * (max - min);
            }

            if (Mathf.Approximately(delta, 0f)) return false;

            var id = (AvionicsBusFloatDataIds)busDataIds[index];
            float current = _ReadFloat(id);
            float next = Mathf.Clamp(current + delta, min, max);
            if (Mathf.Approximately(next, current)) return false;

            _WriteAndNotifyFloat(id, next);
            return action != CockpitControlActions.SetAxisDelta;
        }

        private bool ExecuteBusEvent(int index, byte action, bool isOwnerEvent)
        {
            if (!_busReady) return false;

            int eventId = -1;
            if (action == CockpitControlActions.PrimaryPress)
            {
                if (busDataIds != null && index < busDataIds.Length) eventId = busDataIds[index];
            }
            else if (action == CockpitControlActions.SecondaryPress)
            {
                if (secondaryBusEventIds != null && index < secondaryBusEventIds.Length) eventId = secondaryBusEventIds[index];
            }

            if (eventId < 0) return false;

            if (isOwnerEvent)
            {
                _PublishOwnerEvent((AvionicsBusOwnerEventIds)eventId);
            }
            else
            {
                _PublishLocalEvent((AvionicsBusLocalEventIds)eventId);
            }

            return true;
        }

        private bool ExecuteLegacyEvent(int index, byte action)
        {
            if (legacyTargets == null || legacyTargets[index] == null) return false;

            string eventName = null;
            switch (action)
            {
                case CockpitControlActions.PrimaryPress:
                    eventName = legacyPrimaryEvents[index];
                    break;
                case CockpitControlActions.PrimaryRelease:
                    eventName = legacyPrimaryReleaseEvents[index];
                    break;
                case CockpitControlActions.SecondaryPress:
                    eventName = legacySecondaryEvents[index];
                    break;
                case CockpitControlActions.Increment:
                    eventName = legacyIncrementEvents[index];
                    break;
                case CockpitControlActions.Decrement:
                    eventName = legacyDecrementEvents[index];
                    break;
            }

            if (string.IsNullOrEmpty(eventName)) return false;

            byte netTarget = (legacyNetworkTargets != null && index < legacyNetworkTargets.Length)
                ? legacyNetworkTargets[index]
                : CockpitLegacyNetworkTargets.Local;

            if (netTarget == CockpitLegacyNetworkTargets.All)
            {
                legacyTargets[index].SendCustomNetworkEvent(NetworkEventTarget.All, eventName);
            }
            else if (netTarget == CockpitLegacyNetworkTargets.Owner)
            {
                legacyTargets[index].SendCustomNetworkEvent(NetworkEventTarget.Owner, eventName);
            }
            else
            {
                legacyTargets[index].SendCustomEvent(eventName);
            }

            return action != CockpitControlActions.PrimaryRelease;
        }

        private int ResolveDiscreteDelta(int index, byte action, float value)
        {
            int step = Mathf.Max(1, Mathf.RoundToInt(stepValues[index]));
            int mult = value != 0f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(value))) : 1;

            if (action == CockpitControlActions.Increment || action == CockpitControlActions.PrimaryPress)
            {
                return step * mult;
            }

            if (action == CockpitControlActions.Decrement || action == CockpitControlActions.SecondaryPress)
            {
                return -step * mult;
            }

            return 0;
        }

        private static int ApplyDiscreteBounds(int candidate, int min, int max, bool wrapAround)
        {
            if (max < min) return min;
            if (!wrapAround) return Mathf.Clamp(candidate, min, max);

            int span = max - min + 1;
            int offset = (candidate - min) % span;
            if (offset < 0) offset += span;
            return min + offset;
        }

        private static string LookupLabel(string table, int labelIndex, string fallback)
        {
            if (string.IsNullOrEmpty(table) || labelIndex < 0) return fallback;
            string[] parts = table.Split('|');
            if (labelIndex >= parts.Length) return fallback;
            return parts[labelIndex];
        }

        private void PlaySound(byte soundType)
        {
            if (soundPlayer != null && soundType != CockpitSoundTypes.None)
            {
                soundPlayer._PlaySound(soundType);
            }
        }
    }
}
