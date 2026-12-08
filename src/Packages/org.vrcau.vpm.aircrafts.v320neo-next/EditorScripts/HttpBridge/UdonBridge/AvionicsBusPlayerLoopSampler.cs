using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace VAU.V320NeoNext.Editor.HttpBridge.UdonBridge
{
    internal enum AvionicsBusHttpSamplingPhase
    {
        FixedUpdate = 0,
        Update = 1,
        LateUpdate = 2
    }

    internal sealed class AvionicsBusWriteItem
    {
        public string RequestedKey;
        public int DataType;
        public int Id;
        public string ParamName;
        public object Value;
        public bool Notify;
    }

    internal sealed class AvionicsBusWriteItemResult
    {
        public string Key;
        public string Name;
        public bool Ok;
        public bool Notified;
        public int NotifiedCount;
        public string Error;
    }

    internal sealed class AvionicsBusWriteRequest
    {
        public int? BusId;
        public List<AvionicsBusWriteItem> Items = new List<AvionicsBusWriteItem>();
        public readonly TaskCompletionSource<AvionicsBusWriteBatchResult> Completion =
            new TaskCompletionSource<AvionicsBusWriteBatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal sealed class AvionicsBusWriteBatchResult
    {
        public bool Ok;
        public int BusId;
        public string Error;
        public List<AvionicsBusWriteItemResult> Results = new List<AvionicsBusWriteItemResult>();
    }

    /// <summary>
    /// Hooks into Unity's <see cref="PlayerLoop"/> at the end of FixedUpdate / Update / LateUpdate
    /// to sample <see cref="AvionicsBusRingBuffer"/> and drain external write requests on the main thread,
    /// without creating any scene GameObjects or MonoBehaviours.
    /// </summary>
    internal sealed class AvionicsBusPlayerLoopSampler : IDisposable
    {
        private struct FixedUpdateSamplerMarker { }
        private struct UpdateSamplerMarker { }
        private struct LateUpdateSamplerMarker { }

        private const double BusRefreshIntervalSeconds = 0.5;
        private const int MaxWriteLogEntries = 30;

        private readonly AvionicsBusRingBuffer _buffer;
        private readonly ConcurrentQueue<AvionicsBusWriteRequest> _writeQueue = new ConcurrentQueue<AvionicsBusWriteRequest>();
        private readonly object _logLock = new object();
        private readonly Queue<string> _recentLogs = new Queue<string>();

        private List<AvionicsBusUdonAccessor.BusBinding> _bindings = new List<AvionicsBusUdonAccessor.BusBinding>();
        private readonly Dictionary<int, long> _seqByBus = new Dictionary<int, long>();

        private AvionicsBusHttpSamplingPhase _samplingPhase = AvionicsBusHttpSamplingPhase.FixedUpdate;
        private bool _attached;
        private double _nextBusRefreshTime;
        private long _totalSamplesCaptured;

        public AvionicsBusPlayerLoopSampler(AvionicsBusRingBuffer buffer)
        {
            _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
        }

        public AvionicsBusHttpSamplingPhase SamplingPhase
        {
            get => _samplingPhase;
            set
            {
                if (_samplingPhase == value) return;
                _samplingPhase = value;
                if (_attached)
                {
                    ReinstallPlayerLoopHook();
                }
            }
        }

        public long TotalSamplesCaptured => Interlocked.Read(ref _totalSamplesCaptured);

        public void Start()
        {
            if (_attached) return;

            _attached = true;
            _nextBusRefreshTime = 0;
            RefreshBindings();
            InstallPlayerLoopHook();
            EditorApplication.update += OnEditorUpdate;
        }

        public void Stop()
        {
            if (!_attached) return;

            _attached = false;
            EditorApplication.update -= OnEditorUpdate;
            RemovePlayerLoopHook();
            FailPendingWrites("HTTP Bridge sampler stopped.");
        }

        public void ResetSamples()
        {
            _seqByBus.Clear();
            _buffer.ClearSamples();
            Interlocked.Exchange(ref _totalSamplesCaptured, 0);
        }

        public Task<AvionicsBusWriteBatchResult> EnqueueWriteAsync(AvionicsBusWriteRequest request, CancellationToken ct)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            if (!_attached)
            {
                request.Completion.TrySetResult(new AvionicsBusWriteBatchResult
                {
                    Ok = false,
                    Error = "HTTP Bridge sampler is not running."
                });
                return request.Completion.Task;
            }

            _writeQueue.Enqueue(request);

            if (ct.CanBeCanceled)
            {
                ct.Register(() => request.Completion.TrySetCanceled(ct));
            }

            return request.Completion.Task;
        }

        public string[] GetRecentLogs()
        {
            lock (_logLock)
            {
                return _recentLogs.ToArray();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void OnEditorUpdate()
        {
            if (!_attached) return;

            double now = EditorApplication.timeSinceStartup;
            if (now >= _nextBusRefreshTime)
            {
                _nextBusRefreshTime = now + BusRefreshIntervalSeconds;
                RefreshBindings();
            }

            // Drain writes even if Play Mode is paused or FixedUpdate has not ticked yet.
            ProcessWriteQueue();
        }

        private void OnSampleTick()
        {
            if (!_attached || !Application.isPlaying) return;

            ProcessWriteQueue();

            if (_bindings.Count == 0) return;

            double simTime = _samplingPhase == AvionicsBusHttpSamplingPhase.FixedUpdate
                ? Time.fixedTimeAsDouble
                : Time.timeAsDouble;
            int unityFrame = Time.frameCount;

            for (int i = 0; i < _bindings.Count; i++)
            {
                AvionicsBusUdonAccessor.BusBinding binding = _bindings[i];
                if (binding.Bus == null) continue;

                if (binding.Udon == null)
                {
                    binding.Udon = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(binding.Bus);
                    if (binding.Udon == null) continue;
                }

                long nextSeq = _seqByBus.TryGetValue(binding.BusId, out long prev) ? prev + 1 : 1;
                AvionicsBusFrame frame = AvionicsBusUdonAccessor.CaptureFrame(binding.Udon, nextSeq, simTime, unityFrame);
                if (frame == null) continue;

                _seqByBus[binding.BusId] = nextSeq;
                _buffer.Push(binding.BusId, frame);
                Interlocked.Increment(ref _totalSamplesCaptured);
            }
        }

        private void RefreshBindings()
        {
            _bindings = AvionicsBusUdonAccessor.FindSceneBuses();
            var infos = new List<AvionicsBusInfo>(_bindings.Count);

            for (int i = 0; i < _bindings.Count; i++)
            {
                AvionicsBusUdonAccessor.BusBinding b = _bindings[i];
                bool ready = Application.isPlaying && b.Udon != null && AvionicsBusUdonAccessor.HasBusVariables(b.Udon);
                infos.Add(new AvionicsBusInfo(b.BusId, b.Name, b.Path, ready));
            }

            _buffer.UpdateBuses(infos);
        }

        private void ProcessWriteQueue()
        {
            while (_writeQueue.TryDequeue(out AvionicsBusWriteRequest req))
            {
                if (req.Completion.Task.IsCompleted) continue;

                AvionicsBusWriteBatchResult result = ExecuteWriteRequest(req);
                req.Completion.TrySetResult(result);
            }
        }

        private AvionicsBusWriteBatchResult ExecuteWriteRequest(AvionicsBusWriteRequest req)
        {
            var batchResult = new AvionicsBusWriteBatchResult();

            if (!Application.isPlaying)
            {
                batchResult.Ok = false;
                batchResult.Error = "Not in Play Mode; cannot write runtime AvionicsBus data.";
                return batchResult;
            }

            if (_bindings.Count == 0) RefreshBindings();

            if (!_buffer.TryResolveBusId(req.BusId, out int resolvedBusId))
            {
                batchResult.Ok = false;
                batchResult.Error = "Target AvionicsBus not found.";
                return batchResult;
            }

            AvionicsBusUdonAccessor.BusBinding targetBinding = null;
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].BusId == resolvedBusId)
                {
                    targetBinding = _bindings[i];
                    break;
                }
            }

            if (targetBinding == null || targetBinding.Bus == null)
            {
                batchResult.Ok = false;
                batchResult.Error = "Target AvionicsBus has been destroyed or is unavailable.";
                return batchResult;
            }

            if (targetBinding.Udon == null)
            {
                targetBinding.Udon = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(targetBinding.Bus);
            }

            batchResult.BusId = resolvedBusId;
            bool allOk = true;

            for (int i = 0; i < req.Items.Count; i++)
            {
                AvionicsBusWriteItem item = req.Items[i];
                bool ok = AvionicsBusUdonAccessor.TryWriteValue(
                    targetBinding.Udon,
                    item.DataType,
                    item.Id,
                    item.Value,
                    item.Notify,
                    out int notifiedCount,
                    out string error);

                if (!ok) allOk = false;

                batchResult.Results.Add(new AvionicsBusWriteItemResult
                {
                    Key = item.RequestedKey,
                    Name = item.ParamName,
                    Ok = ok,
                    Notified = ok && item.Notify,
                    NotifiedCount = notifiedCount,
                    Error = error
                });

                AppendLog(ok
                    ? $"[Write] {item.ParamName} ({item.RequestedKey}) = {item.Value}" + (item.Notify ? $" (Notify x{notifiedCount})" : "")
                    : $"[Write Error] {item.RequestedKey}: {error}");
            }

            batchResult.Ok = allOk;
            return batchResult;
        }

        private void FailPendingWrites(string reason)
        {
            while (_writeQueue.TryDequeue(out AvionicsBusWriteRequest req))
            {
                req.Completion.TrySetResult(new AvionicsBusWriteBatchResult
                {
                    Ok = false,
                    Error = reason
                });
            }
        }

        private void AppendLog(string line)
        {
            string entry = $"[{DateTime.Now:HH:mm:ss.fff}] {line}";
            lock (_logLock)
            {
                _recentLogs.Enqueue(entry);
                while (_recentLogs.Count > MaxWriteLogEntries)
                {
                    _recentLogs.Dequeue();
                }
            }
        }

        #region PlayerLoop Hook

        private void ReinstallPlayerLoopHook()
        {
            RemovePlayerLoopHook();
            InstallPlayerLoopHook();
        }

        private void InstallPlayerLoopHook()
        {
            PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
            RemoveFromLoop(ref root);

            if (_samplingPhase == AvionicsBusHttpSamplingPhase.FixedUpdate)
            {
                var system = new PlayerLoopSystem
                {
                    type = typeof(FixedUpdateSamplerMarker),
                    updateDelegate = OnSampleTick
                };
                InsertIntoPhase(ref root, typeof(FixedUpdate), typeof(FixedUpdate.ScriptRunBehaviourFixedUpdate), system);
            }
            else if (_samplingPhase == AvionicsBusHttpSamplingPhase.Update)
            {
                var system = new PlayerLoopSystem
                {
                    type = typeof(UpdateSamplerMarker),
                    updateDelegate = OnSampleTick
                };
                InsertIntoPhase(ref root, typeof(Update), typeof(Update.ScriptRunBehaviourUpdate), system);
            }
            else
            {
                var system = new PlayerLoopSystem
                {
                    type = typeof(LateUpdateSamplerMarker),
                    updateDelegate = OnSampleTick
                };
                InsertIntoPhase(ref root, typeof(PreLateUpdate), typeof(PreLateUpdate.ScriptRunBehaviourLateUpdate), system);
            }

            PlayerLoop.SetPlayerLoop(root);
        }

        private void RemovePlayerLoopHook()
        {
            PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
            if (RemoveFromLoop(ref root))
            {
                PlayerLoop.SetPlayerLoop(root);
            }
        }

        private static bool InsertIntoPhase(
            ref PlayerLoopSystem root,
            Type phaseType,
            Type afterSubSystemType,
            PlayerLoopSystem newSystem)
        {
            if (root.subSystemList == null) return false;

            for (int i = 0; i < root.subSystemList.Length; i++)
            {
                if (root.subSystemList[i].type != phaseType) continue;

                PlayerLoopSystem phase = root.subSystemList[i];
                var list = phase.subSystemList != null
                    ? new List<PlayerLoopSystem>(phase.subSystemList)
                    : new List<PlayerLoopSystem>();

                int insertIndex = list.Count;
                for (int j = 0; j < list.Count; j++)
                {
                    if (list[j].type == afterSubSystemType)
                    {
                        insertIndex = j + 1;
                        break;
                    }
                }

                list.Insert(insertIndex, newSystem);
                phase.subSystemList = list.ToArray();
                root.subSystemList[i] = phase;
                return true;
            }

            return false;
        }

        private static bool RemoveFromLoop(ref PlayerLoopSystem system)
        {
            if (system.subSystemList == null || system.subSystemList.Length == 0) return false;

            bool changed = false;
            var kept = new List<PlayerLoopSystem>(system.subSystemList.Length);

            for (int i = 0; i < system.subSystemList.Length; i++)
            {
                PlayerLoopSystem child = system.subSystemList[i];
                if (IsSamplerMarker(child.type))
                {
                    changed = true;
                    continue;
                }

                if (RemoveFromLoop(ref child)) changed = true;
                kept.Add(child);
            }

            if (changed)
            {
                system.subSystemList = kept.ToArray();
            }

            return changed;
        }

        private static bool IsSamplerMarker(Type type)
        {
            return type == typeof(FixedUpdateSamplerMarker)
                   || type == typeof(UpdateSamplerMarker)
                   || type == typeof(LateUpdateSamplerMarker);
        }

        #endregion
    }
}
