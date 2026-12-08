using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace VAU.V320NeoNext.Editor.HttpBridge.Server
{
    /// <summary>
    /// Generic loopback HTTP server backed by <see cref="HttpListener"/> (bound to 127.0.0.1 only).
    /// Handles listening, CORS headers, exact-match routing, and graceful shutdown without coupling to domain logic.
    /// </summary>
    internal sealed class LocalHttpServer : IDisposable
    {
        private readonly object _lifecycleLock = new object();
        private readonly Dictionary<string, Func<HttpRequestContext, CancellationToken, Task>> _routes =
            new Dictionary<string, Func<HttpRequestContext, CancellationToken, Task>>(StringComparer.OrdinalIgnoreCase);

        private HttpListener _listener;
        private CancellationTokenSource _cts;
        private int _port;
        private int _activeSseConnections;
        private long _totalRequests;
        private string _lastError = "";

        public bool IsRunning
        {
            get
            {
                lock (_lifecycleLock)
                {
                    return _listener != null && _listener.IsListening;
                }
            }
        }

        public int Port
        {
            get
            {
                lock (_lifecycleLock) return _port;
            }
        }

        public string BaseUrl => IsRunning ? $"http://127.0.0.1:{Port}" : "";
        public int ActiveSseConnections => Volatile.Read(ref _activeSseConnections);
        public long TotalRequests => Interlocked.Read(ref _totalRequests);
        public string LastError => Volatile.Read(ref _lastError);

        public void Map(string method, string path, Func<HttpRequestContext, CancellationToken, Task> handler)
        {
            if (string.IsNullOrEmpty(method)) throw new ArgumentNullException(nameof(method));
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            string routeKey = BuildRouteKey(method, path);
            _routes[routeKey] = handler;
        }

        public IDisposable TrackSseConnection()
        {
            Interlocked.Increment(ref _activeSseConnections);
            return new SseConnectionScope(this);
        }

        public bool Start(int port, out string error)
        {
            error = null;

            if (port < 1024 || port > 65535)
            {
                error = "Port must be between 1024 and 65535.";
                Volatile.Write(ref _lastError, error);
                return false;
            }

            lock (_lifecycleLock)
            {
                if (_listener != null && _listener.IsListening)
                {
                    return true;
                }

                var listener = new HttpListener();
                string prefix = $"http://127.0.0.1:{port}/";
                listener.Prefixes.Add(prefix);

                try
                {
                    listener.Start();
                }
                catch (Exception ex)
                {
                    try { listener.Close(); } catch { }
                    error = $"Failed to start listening on {prefix}: {ex.Message}";
                    Volatile.Write(ref _lastError, error);
                    return false;
                }

                _listener = listener;
                _port = port;
                _cts = new CancellationTokenSource();
                Volatile.Write(ref _lastError, "");

                CancellationToken token = _cts.Token;
                Task.Run(() => AcceptLoopAsync(listener, token), token);
                return true;
            }
        }

        public void Stop()
        {
            HttpListener listenerToClose;
            CancellationTokenSource ctsToCancel;

            lock (_lifecycleLock)
            {
                listenerToClose = _listener;
                ctsToCancel = _cts;
                _listener = null;
                _cts = null;
            }

            if (ctsToCancel != null)
            {
                try { ctsToCancel.Cancel(); } catch { }
                try { ctsToCancel.Dispose(); } catch { }
            }

            if (listenerToClose != null)
            {
                try { listenerToClose.Stop(); } catch { }
                try { listenerToClose.Close(); } catch { }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && listener.IsListening)
            {
                HttpListenerContext rawContext;

                try
                {
                    rawContext = await listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref _lastError, ex.Message);
                    if (ct.IsCancellationRequested) break;
                    continue;
                }

                _ = Task.Run(() => HandleRequestAsync(rawContext, ct), ct);
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext rawContext, CancellationToken ct)
        {
            Interlocked.Increment(ref _totalRequests);

            try
            {
                ApplyCorsHeaders(rawContext.Response);
                var ctx = new HttpRequestContext(rawContext);

                if (ctx.Method == "OPTIONS")
                {
                    await ctx.WriteEmptyAsync(204).ConfigureAwait(false);
                    return;
                }

                string routeKey = BuildRouteKey(ctx.Method, ctx.Path);
                if (_routes.TryGetValue(routeKey, out Func<HttpRequestContext, CancellationToken, Task> handler))
                {
                    await handler(ctx, ct).ConfigureAwait(false);
                    return;
                }

                await ctx.WriteErrorAsync(404, $"Route not found: {ctx.Method} {ctx.Path}").ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                SafeClose(rawContext.Response);
            }
            catch (HttpListenerException)
            {
                SafeClose(rawContext.Response);
            }
            catch (Exception ex)
            {
                Volatile.Write(ref _lastError, ex.Message);
                try
                {
                    var ctx = new HttpRequestContext(rawContext);
                    await ctx.WriteErrorAsync(500, ex.Message).ConfigureAwait(false);
                }
                catch
                {
                    SafeClose(rawContext.Response);
                }
            }
        }

        private static void ApplyCorsHeaders(HttpListenerResponse response)
        {
            response.Headers["Access-Control-Allow-Origin"] = "*";
            response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
            response.Headers["Access-Control-Allow-Headers"] = "Content-Type, Accept, Last-Event-ID";
        }

        private static string BuildRouteKey(string method, string path)
        {
            return method.ToUpperInvariant() + " " + HttpRequestContext.NormalizePath(path);
        }

        private static void SafeClose(HttpListenerResponse response)
        {
            try { response.Close(); } catch { }
        }

        private sealed class SseConnectionScope : IDisposable
        {
            private LocalHttpServer _owner;

            public SseConnectionScope(LocalHttpServer owner)
            {
                _owner = owner;
            }

            public void Dispose()
            {
                LocalHttpServer owner = Interlocked.Exchange(ref _owner, null);
                if (owner != null)
                {
                    Interlocked.Decrement(ref owner._activeSseConnections);
                }
            }
        }
    }
}
