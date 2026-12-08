using System;
using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.Udon;

namespace VAU.V320NeoNext.Editor.HttpBridge.UdonBridge
{
    /// <summary>
    /// Main-thread Udon bridge: discovers <see cref="AvionicsBus"/> instances in loaded scenes,
    /// reads/writes their backing <see cref="UdonBehaviour"/> data arrays, and optionally dispatches subscriber events.
    /// <para>All methods must be called on the Unity main thread.</para>
    /// </summary>
    internal static class AvionicsBusUdonAccessor
    {
        private const string VarFloatData = nameof(AvionicsBus.floatData);
        private const string VarByteData = nameof(AvionicsBus.byteData);
        private const string VarIntData = nameof(AvionicsBus.intData);
        private const string VarBoolData = nameof(AvionicsBus.boolData);
        private const string VarStringData = nameof(AvionicsBus.stringData);
        private const string VarVector3Data = nameof(AvionicsBus.vector3Data);

        private const string VarFloatSubTargets = "_floatSubscriberTargets";
        private const string VarFloatSubEvents = "_floatSubscriberEvents";
        private const string VarByteSubTargets = "_byteSubscriberTargets";
        private const string VarByteSubEvents = "_byteSubscriberEvents";
        private const string VarIntSubTargets = "_intSubscriberTargets";
        private const string VarIntSubEvents = "_intSubscriberEvents";
        private const string VarBoolSubTargets = "_boolSubscriberTargets";
        private const string VarBoolSubEvents = "_boolSubscriberEvents";
        private const string VarStringSubTargets = "_stringSubscriberTargets";
        private const string VarStringSubEvents = "_stringSubscriberEvents";
        private const string VarVector3SubTargets = "_vector3SubscriberTargets";
        private const string VarVector3SubEvents = "_vector3SubscriberEvents";

        internal sealed class BusBinding
        {
            public int BusId;
            public string Name;
            public string Path;
            public AvionicsBus Bus;
            public UdonBehaviour Udon;
        }

        internal static List<BusBinding> FindSceneBuses()
        {
            var result = new List<BusBinding>();
            AvionicsBus[] buses = UnityEngine.Object.FindObjectsByType<AvionicsBus>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < buses.Length; i++)
            {
                AvionicsBus bus = buses[i];
                if (bus == null) continue;
                if (!bus.gameObject.scene.IsValid() || !bus.gameObject.scene.isLoaded) continue;

                UdonBehaviour udon = GetBackingUdonBehaviour(bus);
                result.Add(new BusBinding
                {
                    BusId = bus.GetInstanceID(),
                    Name = bus.gameObject.name,
                    Path = GetHierarchyPath(bus.transform),
                    Bus = bus,
                    Udon = udon
                });
            }

            result.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            return result;
        }

        internal static UdonBehaviour GetBackingUdonBehaviour(AvionicsBus bus)
        {
            if (bus == null) return null;

            UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(bus);
            if (udon != null && HasBusVariables(udon)) return udon;

            UdonBehaviour[] candidates = bus.GetComponents<UdonBehaviour>();
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null && HasBusVariables(candidates[i]))
                {
                    return candidates[i];
                }
            }

            return udon;
        }

        internal static bool HasBusVariables(UdonBehaviour udon)
        {
            if (udon == null) return false;
            return udon.GetProgramVariable(VarFloatData) is float[];
        }

        internal static AvionicsBusFrame CaptureFrame(UdonBehaviour udon, long seq, double simTime, int unityFrame)
        {
            if (udon == null) return null;

            float[] floats = udon.GetProgramVariable(VarFloatData) as float[];
            byte[] bytes = udon.GetProgramVariable(VarByteData) as byte[];
            int[] ints = udon.GetProgramVariable(VarIntData) as int[];
            bool[] bools = udon.GetProgramVariable(VarBoolData) as bool[];
            string[] strings = udon.GetProgramVariable(VarStringData) as string[];
            Vector3[] vector3s = udon.GetProgramVariable(VarVector3Data) as Vector3[];

            if (floats == null && bytes == null && ints == null && bools == null && strings == null && vector3s == null)
            {
                return null;
            }

            return new AvionicsBusFrame(
                seq,
                simTime,
                unityFrame,
                CloneArray(floats),
                CloneArray(bytes),
                CloneArray(ints),
                CloneArray(bools),
                CloneArray(strings),
                CloneArray(vector3s));
        }

        internal static bool TryWriteValue(
            UdonBehaviour udon,
            int dataType,
            int id,
            object value,
            bool notify,
            out int notifiedCount,
            out string error)
        {
            notifiedCount = 0;
            error = null;

            if (udon == null)
            {
                error = "Backing UdonBehaviour not found for the target AvionicsBus.";
                return false;
            }

            if (id < 0)
            {
                error = "Invalid data id: " + id;
                return false;
            }

            if (dataType == (int)AvionicsBusDataType.Float)
            {
                float[] array = udon.GetProgramVariable(VarFloatData) as float[];
                if (array == null || id >= array.Length)
                {
                    error = "Float array not initialized or id out of range: " + id;
                    return false;
                }

                array[id] = Convert.ToSingle(value);
                if (notify) notifiedCount = NotifySubscribers(udon, VarFloatSubTargets, VarFloatSubEvents, id);
                return true;
            }

            if (dataType == (int)AvionicsBusDataType.Byte)
            {
                byte[] array = udon.GetProgramVariable(VarByteData) as byte[];
                if (array == null || id >= array.Length)
                {
                    error = "Byte array not initialized or id out of range: " + id;
                    return false;
                }

                array[id] = Convert.ToByte(value);
                if (notify) notifiedCount = NotifySubscribers(udon, VarByteSubTargets, VarByteSubEvents, id);
                return true;
            }

            if (dataType == (int)AvionicsBusDataType.Int)
            {
                int[] array = udon.GetProgramVariable(VarIntData) as int[];
                if (array == null || id >= array.Length)
                {
                    error = "Int array not initialized or id out of range: " + id;
                    return false;
                }

                array[id] = Convert.ToInt32(value);
                if (notify) notifiedCount = NotifySubscribers(udon, VarIntSubTargets, VarIntSubEvents, id);
                return true;
            }

            if (dataType == (int)AvionicsBusDataType.Bool)
            {
                bool[] array = udon.GetProgramVariable(VarBoolData) as bool[];
                if (array == null || id >= array.Length)
                {
                    error = "Bool array not initialized or id out of range: " + id;
                    return false;
                }

                array[id] = Convert.ToBoolean(value);
                if (notify) notifiedCount = NotifySubscribers(udon, VarBoolSubTargets, VarBoolSubEvents, id);
                return true;
            }

            if (dataType == (int)AvionicsBusDataType.String)
            {
                string[] array = udon.GetProgramVariable(VarStringData) as string[];
                if (array == null || id >= array.Length)
                {
                    error = "String array not initialized or id out of range: " + id;
                    return false;
                }

                array[id] = value as string ?? "";
                if (notify) notifiedCount = NotifySubscribers(udon, VarStringSubTargets, VarStringSubEvents, id);
                return true;
            }

            if (dataType == (int)AvionicsBusDataType.Vector3)
            {
                Vector3[] array = udon.GetProgramVariable(VarVector3Data) as Vector3[];
                if (array == null || id >= array.Length)
                {
                    error = "Vector3 array not initialized or id out of range: " + id;
                    return false;
                }

                if (!(value is Vector3 vec))
                {
                    error = "Invalid Vector3 value type.";
                    return false;
                }

                array[id] = vec;
                if (notify) notifiedCount = NotifySubscribers(udon, VarVector3SubTargets, VarVector3SubEvents, id);
                return true;
            }

            error = "Unsupported data type: " + dataType;
            return false;
        }

        private static int NotifySubscribers(UdonBehaviour udon, string targetsVarName, string eventsVarName, int id)
        {
            Array targetsTable = udon.GetProgramVariable(targetsVarName) as Array;
            string[][] eventsTable = udon.GetProgramVariable(eventsVarName) as string[][];

            if (targetsTable == null || eventsTable == null) return 0;
            if (id < 0 || id >= targetsTable.Length || id >= eventsTable.Length) return 0;

            Array subscribers = targetsTable.GetValue(id) as Array;
            string[] eventNames = eventsTable[id];
            if (subscribers == null || eventNames == null) return 0;

            int count = subscribers.Length < eventNames.Length ? subscribers.Length : eventNames.Length;
            int notified = 0;

            for (int i = 0; i < count; i++)
            {
                object rawTarget = subscribers.GetValue(i);
                string eventName = eventNames[i];
                if (rawTarget == null || string.IsNullOrEmpty(eventName)) continue;

                UdonBehaviour targetUdon = ResolveUdonBehaviour(rawTarget);
                if (targetUdon == null) continue;

                targetUdon.SendCustomEvent(eventName);
                notified++;
            }

            return notified;
        }

        private static UdonBehaviour ResolveUdonBehaviour(object rawTarget)
        {
            if (rawTarget is UdonBehaviour directUdon) return directUdon;

            if (rawTarget is UdonSharpBehaviour udonSharp)
            {
                return UdonSharpEditorUtility.GetBackingUdonBehaviour(udonSharp);
            }

            if (rawTarget is Component component)
            {
                return component as UdonBehaviour;
            }

            return null;
        }

        private static T[] CloneArray<T>(T[] source)
        {
            if (source == null || source.Length == 0) return Array.Empty<T>();

            T[] copy = new T[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }

        private static string GetHierarchyPath(Transform transform)
        {
            if (transform == null) return "";

            var parts = new List<string>();
            Transform current = transform;

            while (current != null)
            {
                parts.Add(current.name);
                current = current.parent;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
