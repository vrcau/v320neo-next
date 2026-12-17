using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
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

        [Header("Baked SoA Control Table (Populated by Build Processor)")]
        [HideInInspector] public byte[] controlKinds;
        [HideInInspector] public byte[] bindingModes;
        [HideInInspector] public byte[] soundTypes;
        [HideInInspector] public byte[] flags;
        [HideInInspector] public string[] displayNames;
        [HideInInspector] public string[] stateLabelTables;

        [HideInInspector] public int[] busDataIds;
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

        protected override void _OnAvionicsBusStart()
        {
            _busReady = true;
            var count = _GetControlCount();
            _localGuardOpen = new bool[count];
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
                        executed = action != CockpitControlActions.PrimaryRelease;
                    }
                    break;
                case CockpitBindingModes.LegacyEvents:
                    executed = ExecuteLegacyEvent(index, action);
                    break;
            }

            if (executed)
            {
                PlaySound(soundTypes[index]);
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
