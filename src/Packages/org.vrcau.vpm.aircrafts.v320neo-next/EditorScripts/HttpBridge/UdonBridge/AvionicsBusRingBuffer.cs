using System;
using System.Collections.Generic;
using UnityEngine;
using VAU.V320NeoNext.Editor.InspectorEditor.Bus;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Editor.HttpBridge.UdonBridge
{
    /// <summary>
    /// Immutable metadata snapshot for a detected AvionicsBus instance in the scene.
    /// </summary>
    internal sealed class AvionicsBusInfo
    {
        public readonly int BusId;
        public readonly string Name;
        public readonly string Path;
        public readonly bool Ready;

        public AvionicsBusInfo(int busId, string name, string path, bool ready)
        {
            BusId = busId;
            Name = name ?? "";
            Path = path ?? "";
            Ready = ready;
        }
    }

    /// <summary>
    /// Immutable bus data snapshot captured on a single sampling tick.
    /// </summary>
    internal sealed class AvionicsBusFrame
    {
        public readonly long Seq;
        public readonly double Time;
        public readonly int UnityFrame;

        public readonly float[] Floats;
        public readonly byte[] Bytes;
        public readonly int[] Ints;
        public readonly bool[] Bools;
        public readonly string[] Strings;
        public readonly Vector3[] Vector3s;

        public AvionicsBusFrame(
            long seq,
            double time,
            int unityFrame,
            float[] floats,
            byte[] bytes,
            int[] ints,
            bool[] bools,
            string[] strings,
            Vector3[] vector3s)
        {
            Seq = seq;
            Time = time;
            UnityFrame = unityFrame;
            Floats = floats ?? Array.Empty<float>();
            Bytes = bytes ?? Array.Empty<byte>();
            Ints = ints ?? Array.Empty<int>();
            Bools = bools ?? Array.Empty<bool>();
            Strings = strings ?? Array.Empty<string>();
            Vector3s = vector3s ?? Array.Empty<Vector3>();
        }

        public bool AreEqualAt(AvionicsBusFrame other, int dataType, int id)
        {
            if (other == null || id < 0) return false;

            if (dataType == (int)AvionicsBusDataType.Float)
            {
                if (id >= Floats.Length || id >= other.Floats.Length) return false;
                float a = Floats[id];
                float b = other.Floats[id];
                return (float.IsNaN(a) && float.IsNaN(b)) || a.Equals(b);
            }

            if (dataType == (int)AvionicsBusDataType.Byte)
            {
                return id < Bytes.Length && id < other.Bytes.Length && Bytes[id] == other.Bytes[id];
            }

            if (dataType == (int)AvionicsBusDataType.Int)
            {
                return id < Ints.Length && id < other.Ints.Length && Ints[id] == other.Ints[id];
            }

            if (dataType == (int)AvionicsBusDataType.Bool)
            {
                return id < Bools.Length && id < other.Bools.Length && Bools[id] == other.Bools[id];
            }

            if (dataType == (int)AvionicsBusDataType.String)
            {
                return id < Strings.Length && id < other.Strings.Length &&
                       string.Equals(Strings[id], other.Strings[id], StringComparison.Ordinal);
            }

            if (dataType == (int)AvionicsBusDataType.Vector3)
            {
                if (id >= Vector3s.Length || id >= other.Vector3s.Length) return false;
                Vector3 a = Vector3s[id];
                Vector3 b = other.Vector3s[id];
                return FloatEquals(a.x, b.x) && FloatEquals(a.y, b.y) && FloatEquals(a.z, b.z);
            }

            return false;
        }

        private static bool FloatEquals(float a, float b)
        {
            return (float.IsNaN(a) && float.IsNaN(b)) || a.Equals(b);
        }
    }

    /// <summary>
    /// Parameter metadata entry backed by <see cref="AvionicsBusEditorUtil.GetCatalog"/>.
    /// </summary>
    internal sealed class AvionicsBusParamEntry
    {
        public readonly string Key;
        public readonly string TypeName;
        public readonly int DataType;
        public readonly int Id;
        public readonly string Name;

        public AvionicsBusParamEntry(int dataType, int id, string name)
        {
            DataType = dataType;
            Id = id;
            TypeName = AvionicsBusEditorUtil.TypeName(dataType);
            Key = TypeName + ":" + id;
            Name = name ?? "";
        }
    }

    /// <summary>
    /// Fast lookup catalog for AvionicsBus parameters by key (e.g. "Float:12") or enum name.
    /// </summary>
    internal static class AvionicsBusParamCatalog
    {
        private static readonly object SyncRoot = new object();
        private static AvionicsBusParamEntry[] _all;
        private static Dictionary<string, AvionicsBusParamEntry> _byKey;
        private static Dictionary<string, AvionicsBusParamEntry> _byName;

        public static AvionicsBusParamEntry[] GetAll()
        {
            EnsureInitialized();
            return _all;
        }

        public static bool TryResolve(string keyOrName, out AvionicsBusParamEntry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(keyOrName)) return false;

            EnsureInitialized();
            string trimmed = keyOrName.Trim();

            if (_byKey.TryGetValue(trimmed, out entry)) return true;
            if (_byName.TryGetValue(trimmed, out entry)) return true;

            return false;
        }

        private static void EnsureInitialized()
        {
            if (_all != null) return;

            lock (SyncRoot)
            {
                if (_all != null) return;

                List<AvionicsBusEditorUtil.DataIdInfo> rawCatalog = AvionicsBusEditorUtil.GetCatalog();
                var list = new List<AvionicsBusParamEntry>(rawCatalog.Count);
                var byKey = new Dictionary<string, AvionicsBusParamEntry>(rawCatalog.Count, StringComparer.OrdinalIgnoreCase);
                var byName = new Dictionary<string, AvionicsBusParamEntry>(rawCatalog.Count, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < rawCatalog.Count; i++)
                {
                    AvionicsBusEditorUtil.DataIdInfo info = rawCatalog[i];
                    var entry = new AvionicsBusParamEntry(info.DataType, info.Id, info.Name);
                    list.Add(entry);
                    byKey[entry.Key] = entry;
                    if (!string.IsNullOrEmpty(entry.Name))
                    {
                        byName[entry.Name] = entry;
                    }
                }

                _all = list.ToArray();
                _byKey = byKey;
                _byName = byName;
            }
        }
    }

    /// <summary>
    /// Thread-safe fixed-capacity ring buffer supporting main-thread sampling and concurrent multi-client reads by sequence number.
    /// </summary>
    internal sealed class AvionicsBusRingBuffer
    {
        public const int DefaultCapacity = 2048;

        private sealed class BusChannel
        {
            public readonly AvionicsBusFrame[] Slots;
            public int WriteIndex;
            public int Count;
            public long LatestSeq;
            public AvionicsBusFrame LatestFrame;

            public BusChannel(int capacity)
            {
                Slots = new AvionicsBusFrame[capacity];
            }
        }

        private readonly object _lock = new object();
        private readonly Dictionary<int, BusChannel> _channels = new Dictionary<int, BusChannel>();
        private AvionicsBusInfo[] _buses = Array.Empty<AvionicsBusInfo>();
        private int _capacity;

        public AvionicsBusRingBuffer(int capacity = DefaultCapacity)
        {
            _capacity = Math.Max(16, capacity);
        }

        public int Capacity
        {
            get
            {
                lock (_lock) return _capacity;
            }
        }

        public void SetCapacity(int capacity)
        {
            int clamped = Math.Max(16, Math.Min(65536, capacity));
            lock (_lock)
            {
                if (_capacity == clamped) return;
                _capacity = clamped;
                _channels.Clear();
            }
        }

        public void UpdateBuses(IReadOnlyList<AvionicsBusInfo> buses)
        {
            AvionicsBusInfo[] copy = buses == null || buses.Count == 0
                ? Array.Empty<AvionicsBusInfo>()
                : new AvionicsBusInfo[buses.Count];

            for (int i = 0; i < copy.Length; i++) copy[i] = buses[i];

            lock (_lock)
            {
                _buses = copy;
            }
        }

        public AvionicsBusInfo[] GetBuses()
        {
            lock (_lock) return _buses;
        }

        public bool TryResolveBusId(int? requestedBusId, out int resolvedBusId)
        {
            lock (_lock)
            {
                if (requestedBusId.HasValue)
                {
                    int target = requestedBusId.Value;
                    for (int i = 0; i < _buses.Length; i++)
                    {
                        if (_buses[i].BusId == target)
                        {
                            resolvedBusId = target;
                            return true;
                        }
                    }

                    // Also allow selecting a bus by 0-based index.
                    if (target >= 0 && target < _buses.Length)
                    {
                        resolvedBusId = _buses[target].BusId;
                        return true;
                    }

                    resolvedBusId = 0;
                    return false;
                }

                if (_buses.Length > 0)
                {
                    resolvedBusId = _buses[0].BusId;
                    return true;
                }

                resolvedBusId = 0;
                return false;
            }
        }

        public void Push(int busId, AvionicsBusFrame frame)
        {
            if (frame == null) return;

            lock (_lock)
            {
                if (!_channels.TryGetValue(busId, out BusChannel channel))
                {
                    channel = new BusChannel(_capacity);
                    _channels[busId] = channel;
                }

                channel.Slots[channel.WriteIndex] = frame;
                channel.WriteIndex = (channel.WriteIndex + 1) % channel.Slots.Length;
                if (channel.Count < channel.Slots.Length) channel.Count++;
                channel.LatestSeq = frame.Seq;
                channel.LatestFrame = frame;
            }
        }

        public AvionicsBusFrame GetLatest(int busId)
        {
            lock (_lock)
            {
                return _channels.TryGetValue(busId, out BusChannel channel) ? channel.LatestFrame : null;
            }
        }

        public long GetLatestSeq(int busId)
        {
            lock (_lock)
            {
                return _channels.TryGetValue(busId, out BusChannel channel) ? channel.LatestSeq : 0;
            }
        }

        /// <summary>
        /// Reads all frames captured after <paramref name="afterSeq"/> for the specified bus (up to <paramref name="maxFrames"/>).
        /// Reports the number of overwritten frames via <paramref name="dropped"/>.
        /// </summary>
        public List<AvionicsBusFrame> ReadSince(int busId, long afterSeq, int maxFrames, out int dropped)
        {
            dropped = 0;
            var result = new List<AvionicsBusFrame>();

            lock (_lock)
            {
                if (!_channels.TryGetValue(busId, out BusChannel channel) || channel.Count == 0)
                {
                    return result;
                }

                int cap = channel.Slots.Length;
                int count = channel.Count;
                int oldestIndex = (channel.WriteIndex - count + cap) % cap;
                AvionicsBusFrame oldest = channel.Slots[oldestIndex];

                if (oldest == null) return result;

                if (afterSeq > 0 && oldest.Seq > afterSeq + 1)
                {
                    long missed = oldest.Seq - (afterSeq + 1);
                    dropped = missed > int.MaxValue ? int.MaxValue : (int)missed;
                }

                for (int i = 0; i < count; i++)
                {
                    AvionicsBusFrame frame = channel.Slots[(oldestIndex + i) % cap];
                    if (frame == null || frame.Seq <= afterSeq) continue;

                    result.Add(frame);
                    if (maxFrames > 0 && result.Count >= maxFrames) break;
                }

                return result;
            }
        }

        public void ClearSamples()
        {
            lock (_lock)
            {
                _channels.Clear();
            }
        }

        public void ClearAll()
        {
            lock (_lock)
            {
                _channels.Clear();
                _buses = Array.Empty<AvionicsBusInfo>();
            }
        }
    }
}
