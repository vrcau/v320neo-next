using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using VAU.V320NeoNext.Editor.HttpBridge.Server;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;

namespace VAU.V320NeoNext.Editor.HttpBridge.Api
{
    /// <summary>
    /// Runtime contract exposed by the top-level bridge service to HTTP endpoints.
    /// </summary>
    internal interface IAvionicsBusBridgeRuntime
    {
        LocalHttpServer Server { get; }
        AvionicsBusRingBuffer Buffer { get; }
        AvionicsBusPlayerLoopSampler Sampler { get; }
        bool IsPlaying { get; }
        bool AllowWrite { get; }
        AvionicsBusHttpSamplingPhase SamplingPhase { get; }
    }

    /// <summary>
    /// AvionicsBus HTTP API layer: registers all /api/v1/* endpoints and the built-in diagnostics page.
    /// </summary>
    internal sealed class AvionicsBusHttpEndpoints
    {
        private const double DefaultStreamRateHz = 15.0;
        private const double MinStreamRateHz = 1.0;
        private const double MaxStreamRateHz = 60.0;
        private const int DefaultMaxBatchFrames = 256;
        private const int WriteTimeoutMs = 2000;
        private const int HeartbeatIntervalMs = 5000;

        private readonly IAvionicsBusBridgeRuntime _runtime;
        private readonly string _cachedSchemaJson;

        public AvionicsBusHttpEndpoints(IAvionicsBusBridgeRuntime runtime)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            SchemaResponse schema = AvionicsBusHttpModelMapper.ToSchemaResponse(AvionicsBusParamCatalog.GetAll());
            _cachedSchemaJson = HttpJsonSerializer.Serialize(schema);
        }

        public void Register(LocalHttpServer server)
        {
            if (server == null) throw new ArgumentNullException(nameof(server));

            server.Map("GET", "/", HandleDiagnosticsPageAsync);
            server.Map("GET", "/api/v1/status", HandleStatusAsync);
            server.Map("GET", "/api/v1/buses", HandleBusesAsync);
            server.Map("GET", "/api/v1/schema", HandleSchemaAsync);
            server.Map("GET", "/api/v1/snapshot", HandleSnapshotAsync);
            server.Map("GET", "/api/v1/stream", HandleStreamAsync);
            server.Map("POST", "/api/v1/write", HandleWriteAsync);
        }

        private Task HandleDiagnosticsPageAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            return ctx.WriteHtmlAsync(AvionicsBusDiagnosticsPage.Html, 200);
        }

        private Task HandleStatusAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            AvionicsBusInfo[] buses = _runtime.Buffer.GetBuses();
            var dto = new StatusResponse
            {
                IsPlaying = _runtime.IsPlaying,
                Sampling = _runtime.SamplingPhase.ToString(),
                BufferCapacity = _runtime.Buffer.Capacity,
                AllowWrite = _runtime.AllowWrite,
                BusCount = buses.Length,
                ActiveSseConnections = _runtime.Server.ActiveSseConnections,
                TotalSamples = _runtime.Sampler.TotalSamplesCaptured,
                ServerTimeUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };

            return ctx.WriteJsonAsync(dto, 200);
        }

        private Task HandleBusesAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            BusesResponse dto = AvionicsBusHttpModelMapper.ToBusesResponse(_runtime.Buffer.GetBuses());
            return ctx.WriteJsonAsync(dto, 200);
        }

        private Task HandleSchemaAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            return ctx.WriteRawJsonAsync(_cachedSchemaJson, 200);
        }

        private Task HandleSnapshotAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            if (!TryResolveBus(ctx, out int busId, out string busError))
            {
                return ctx.WriteErrorAsync(404, busError);
            }

            AvionicsBusFrame latest = _runtime.Buffer.GetLatest(busId);
            if (latest == null)
            {
                return ctx.WriteErrorAsync(503, "No samples captured yet. Enter Play Mode and ensure an AvionicsBus exists in the scene.");
            }

            if (!TryResolveRequestedEntries(ctx, out IReadOnlyList<AvionicsBusParamEntry> entries, out string keyError))
            {
                return ctx.WriteErrorAsync(400, keyError);
            }

            SnapshotResponse dto = AvionicsBusHttpModelMapper.ToSnapshotResponse(
                busId,
                _runtime.SamplingPhase.ToString(),
                latest,
                entries,
                null);

            return ctx.WriteJsonAsync(dto, 200);
        }

        private async Task HandleStreamAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            if (!TryResolveRequestedEntries(ctx, out IReadOnlyList<AvionicsBusParamEntry> entries, out string keyError))
            {
                await ctx.WriteErrorAsync(400, keyError).ConfigureAwait(false);
                return;
            }

            string mode = (ctx.GetQueryString("mode", "batch") ?? "batch").Trim().ToLowerInvariant();
            if (mode != "batch" && mode != "latest")
            {
                await ctx.WriteErrorAsync(400, "Invalid 'mode' query parameter. Expected 'batch' or 'latest'.").ConfigureAwait(false);
                return;
            }

            double rateHz = ctx.GetQueryDouble("rate") ?? DefaultStreamRateHz;
            if (double.IsNaN(rateHz) || double.IsInfinity(rateHz)) rateHz = DefaultStreamRateHz;
            rateHz = Math.Max(MinStreamRateHz, Math.Min(MaxStreamRateHz, rateHz));
            int intervalMs = Math.Max(16, (int)Math.Round(1000.0 / rateHz));

            bool diff = ctx.GetQueryBool("diff", false);
            int maxFrames = ctx.GetQueryInt("maxFrames") ?? DefaultMaxBatchFrames;
            maxFrames = Math.Max(1, Math.Min(2048, maxFrames));

            int? requestedBusId = ctx.GetQueryInt("bus") ?? ctx.GetQueryInt("busId");
            long lastSeq = ParseLastEventId(ctx);

            using (_runtime.Server.TrackSseConnection())
            using (SseStreamWriter sse = ctx.BeginSseStream())
            {
                // Send an immediate comment so EventSource.onopen fires right away.
                if (!await sse.SendCommentAsync("connected", ct).ConfigureAwait(false))
                {
                    return;
                }

                AvionicsBusFrame lastSentLatestFrame = null;
                int activeBusId = 0;
                bool hasActiveBus = false;
                long lastActivityTicks = Environment.TickCount;

                while (!ct.IsCancellationRequested)
                {
                    bool sentAnything = false;

                    if (_runtime.Buffer.TryResolveBusId(requestedBusId, out int resolvedBusId))
                    {
                        if (!hasActiveBus || activeBusId != resolvedBusId)
                        {
                            activeBusId = resolvedBusId;
                            hasActiveBus = true;
                            lastSentLatestFrame = null;

                            if (lastSeq == 0 && mode == "batch")
                            {
                                long currentSeq = _runtime.Buffer.GetLatestSeq(activeBusId);
                                lastSeq = currentSeq > 0 ? currentSeq - 1 : 0;
                            }
                        }

                        if (mode == "batch")
                        {
                            List<AvionicsBusFrame> frames = _runtime.Buffer.ReadSince(activeBusId, lastSeq, maxFrames, out int dropped);
                            if (frames.Count > 0)
                            {
                                long newestSeq = frames[frames.Count - 1].Seq;
                                BatchResponse dto = AvionicsBusHttpModelMapper.ToBatchResponse(
                                    activeBusId,
                                    _runtime.SamplingPhase.ToString(),
                                    frames,
                                    entries,
                                    dropped);

                                bool ok = await sse.SendJsonEventAsync(
                                    "batch",
                                    dto,
                                    newestSeq.ToString(CultureInfo.InvariantCulture),
                                    ct).ConfigureAwait(false);

                                if (!ok) break;
                                lastSeq = newestSeq;
                                sentAnything = true;
                            }
                        }
                        else
                        {
                            AvionicsBusFrame latest = _runtime.Buffer.GetLatest(activeBusId);
                            if (latest != null && latest.Seq > lastSeq)
                            {
                                AvionicsBusFrame diffBase = diff ? lastSentLatestFrame : null;
                                SnapshotResponse dto = AvionicsBusHttpModelMapper.ToSnapshotResponse(
                                    activeBusId,
                                    _runtime.SamplingPhase.ToString(),
                                    latest,
                                    entries,
                                    diffBase);

                                if (!diff || diffBase == null || dto.Values.Count > 0)
                                {
                                    bool ok = await sse.SendJsonEventAsync(
                                        "snapshot",
                                        dto,
                                        latest.Seq.ToString(CultureInfo.InvariantCulture),
                                        ct).ConfigureAwait(false);

                                    if (!ok) break;
                                    lastSentLatestFrame = latest;
                                    sentAnything = true;
                                }

                                lastSeq = latest.Seq;
                            }
                        }
                    }

                    int nowTicks = Environment.TickCount;
                    if (sentAnything)
                    {
                        lastActivityTicks = nowTicks;
                    }
                    else if (unchecked(nowTicks - lastActivityTicks) >= HeartbeatIntervalMs)
                    {
                        bool alive = await sse.SendCommentAsync("ping", ct).ConfigureAwait(false);
                        if (!alive) break;
                        lastActivityTicks = nowTicks;
                    }

                    try
                    {
                        await Task.Delay(intervalMs, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        private async Task HandleWriteAsync(HttpRequestContext ctx, CancellationToken ct)
        {
            if (!_runtime.AllowWrite)
            {
                await ctx.WriteErrorAsync(403, "External writes are disabled. Enable 'Allow External Writes' in the Avionics Bus HTTP Bridge window.").ConfigureAwait(false);
                return;
            }

            if (!_runtime.IsPlaying)
            {
                await ctx.WriteErrorAsync(503, "Not in Play Mode; cannot write runtime AvionicsBus data.").ConfigureAwait(false);
                return;
            }

            string body;
            try
            {
                body = await ctx.ReadBodyTextAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ctx.WriteErrorAsync(400, ex.Message).ConfigureAwait(false);
                return;
            }

            if (!AvionicsBusHttpModelMapper.TryParseWriteRequest(body, out AvionicsBusWriteRequest request, out string parseError))
            {
                await ctx.WriteErrorAsync(400, parseError).ConfigureAwait(false);
                return;
            }

            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeoutCts.CancelAfter(WriteTimeoutMs);

                try
                {
                    AvionicsBusWriteBatchResult result = await _runtime.Sampler
                        .EnqueueWriteAsync(request, timeoutCts.Token)
                        .ConfigureAwait(false);

                    int statusCode = result.Ok ? 200 : (result.Results.Count > 0 ? 207 : 400);
                    WriteResponse dto = AvionicsBusHttpModelMapper.ToWriteResponse(result);
                    await ctx.WriteJsonAsync(dto, statusCode).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    await ctx.WriteErrorAsync(504, "Timed out waiting for the Unity main thread to apply write request.").ConfigureAwait(false);
                }
            }
        }

        private bool TryResolveBus(HttpRequestContext ctx, out int busId, out string error)
        {
            int? requested = ctx.GetQueryInt("bus") ?? ctx.GetQueryInt("busId");
            if (_runtime.Buffer.TryResolveBusId(requested, out busId))
            {
                error = null;
                return true;
            }

            error = requested.HasValue
                ? "Target AvionicsBus not found: " + requested.Value
                : "No AvionicsBus detected in loaded scenes.";
            return false;
        }

        private static bool TryResolveRequestedEntries(
            HttpRequestContext ctx,
            out IReadOnlyList<AvionicsBusParamEntry> entries,
            out string error)
        {
            error = null;
            string rawKeys = ctx.GetQueryString("keys");

            if (string.IsNullOrWhiteSpace(rawKeys))
            {
                entries = AvionicsBusParamCatalog.GetAll();
                return true;
            }

            string[] parts = rawKeys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var resolved = new List<AvionicsBusParamEntry>(parts.Length);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (string.IsNullOrEmpty(token)) continue;

                if (!AvionicsBusParamCatalog.TryResolve(token, out AvionicsBusParamEntry entry))
                {
                    entries = null;
                    error = "Unknown parameter key/name: " + token;
                    return false;
                }

                if (seen.Add(entry.Key))
                {
                    resolved.Add(entry);
                }
            }

            if (resolved.Count == 0)
            {
                entries = AvionicsBusParamCatalog.GetAll();
                return true;
            }

            entries = resolved;
            return true;
        }

        private static long ParseLastEventId(HttpRequestContext ctx)
        {
            string header = ctx.RawRequest.Headers["Last-Event-ID"];
            if (!string.IsNullOrEmpty(header) &&
                long.TryParse(header, NumberStyles.Integer, CultureInfo.InvariantCulture, out long fromHeader) &&
                fromHeader > 0)
            {
                return fromHeader;
            }

            int? afterSeq = ctx.GetQueryInt("afterSeq");
            if (afterSeq.HasValue && afterSeq.Value > 0)
            {
                return afterSeq.Value;
            }

            return 0;
        }
    }
}
