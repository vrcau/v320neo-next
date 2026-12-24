#if UNITY_EDITOR && !COMPILER_UDONSHARP
using UdonSharp;
using UdonSharpEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;
using VAU.V320NeoNext.Runtime.Bus;
using VRC.Udon;

namespace VAU.V320NeoNext.Editor.InspectorEditor.AutoFlight
{
    internal static class AutoFlightEditorBusHelper
    {
        internal readonly struct BusHeapView
        {
            public readonly float[] Floats;
            public readonly byte[] Bytes;
            public readonly int[] Ints;
            public readonly bool[] Bools;
            public readonly Vector3[] Vector3s;

            public bool IsValid =>
                Floats != null &&
                Bytes != null &&
                Ints != null &&
                Bools != null &&
                Vector3s != null;

            public BusHeapView(float[] floats, byte[] bytes, int[] ints, bool[] bools, Vector3[] vector3s)
            {
                Floats = floats;
                Bytes = bytes;
                Ints = ints;
                Bools = bools;
                Vector3s = vector3s;
            }

            public float ReadFloat(AvionicsBusFloatDataIds id, float fallback = 0f)
            {
                int idx = (int)id;
                return Floats != null && idx >= 0 && idx < Floats.Length ? Floats[idx] : fallback;
            }

            public byte ReadByte(AvionicsBusByteDataIds id, byte fallback = 0)
            {
                int idx = (int)id;
                return Bytes != null && idx >= 0 && idx < Bytes.Length ? Bytes[idx] : fallback;
            }

            public int ReadInt(AvionicsBusIntDataIds id, int fallback = 0)
            {
                int idx = (int)id;
                return Ints != null && idx >= 0 && idx < Ints.Length ? Ints[idx] : fallback;
            }

            public bool ReadBool(AvionicsBusBoolDataIds id, bool fallback = false)
            {
                int idx = (int)id;
                return Bools != null && idx >= 0 && idx < Bools.Length ? Bools[idx] : fallback;
            }

            public Vector3 ReadVector3(AvionicsBusVector3DataIds id)
            {
                int idx = (int)id;
                return Vector3s != null && idx >= 0 && idx < Vector3s.Length ? Vector3s[idx] : Vector3.zero;
            }
        }

        internal static UdonBehaviour TryGetBackingUdonBehaviour(UdonSharpBehaviour proxy)
        {
            if (proxy == null) return null;

            UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (udon != null) return udon;

            UdonBehaviour[] candidates = proxy.GetComponents<UdonBehaviour>();
            for (int i = 0; i < candidates.Length; i++)
            {
                UdonBehaviour candidate = candidates[i];
                if (candidate != null && UdonSharpEditorUtility.GetProxyBehaviour(candidate) == proxy)
                {
                    return candidate;
                }
            }

            return null;
        }

        internal static UdonBehaviour TryResolveBusUdon(AbstractAvionicsBusClient client)
        {
            if (client == null) return null;

            UdonBehaviour clientUdon = TryGetBackingUdonBehaviour(client);
            object rawBus = clientUdon != null ? clientUdon.GetProgramVariable("_avionicsBus") : null;
            if (rawBus is UdonBehaviour busUdon && AvionicsBusUdonAccessor.HasBusVariables(busUdon))
            {
                return busUdon;
            }

            if (rawBus is AvionicsBus busProxy)
            {
                UdonBehaviour resolved = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(busProxy);
                if (AvionicsBusUdonAccessor.HasBusVariables(resolved))
                {
                    return resolved;
                }
            }

            AvionicsBus bus = client.GetComponentInParent<AvionicsBus>();
            if (bus == null && client.transform.root != null)
            {
                bus = client.transform.root.GetComponentInChildren<AvionicsBus>(true);
            }

            if (bus != null)
            {
                UdonBehaviour resolved = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(bus);
                if (AvionicsBusUdonAccessor.HasBusVariables(resolved))
                {
                    return resolved;
                }
            }

            return null;
        }

        internal static bool TryGetLiveBusHeap(AbstractAvionicsBusClient client, out BusHeapView view)
        {
            view = default;
            UdonBehaviour busUdon = TryResolveBusUdon(client);
            if (busUdon == null) return false;

            view = new BusHeapView(
                busUdon.GetProgramVariable(nameof(AvionicsBus.floatData)) as float[],
                busUdon.GetProgramVariable(nameof(AvionicsBus.byteData)) as byte[],
                busUdon.GetProgramVariable(nameof(AvionicsBus.intData)) as int[],
                busUdon.GetProgramVariable(nameof(AvionicsBus.boolData)) as bool[],
                busUdon.GetProgramVariable(nameof(AvionicsBus.vector3Data)) as Vector3[]
            );

            return view.IsValid;
        }
    }
}
#endif
