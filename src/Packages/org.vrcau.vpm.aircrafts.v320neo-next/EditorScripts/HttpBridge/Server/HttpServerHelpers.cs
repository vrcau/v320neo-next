using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VAU.V320NeoNext.Editor.HttpBridge.Server
{
    /// <summary>
    /// 通用 HTTP 请求上下文封装，提供 Query 解析、Body 读取、JSON/HTML 响应以及 SSE 推流辅助。
    /// </summary>
    internal sealed class HttpRequestContext
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly HttpListenerContext _raw;
        private readonly Dictionary<string, string> _query;

        public HttpRequestContext(HttpListenerContext raw)
        {
            _raw = raw ?? throw new ArgumentNullException(nameof(raw));
            Method = (raw.Request.HttpMethod ?? "GET").ToUpperInvariant();
            Path = NormalizePath(raw.Request.Url != null ? raw.Request.Url.AbsolutePath : "/");
            _query = ParseQuery(raw.Request.Url != null ? raw.Request.Url.Query : "");
        }

        public string Method { get; }
        public string Path { get; }
        public HttpListenerRequest RawRequest => _raw.Request;
        public HttpListenerResponse RawResponse => _raw.Response;

        public bool TryGetQuery(string name, out string value)
        {
            if (string.IsNullOrEmpty(name))
            {
                value = null;
                return false;
            }

            return _query.TryGetValue(name, out value);
        }

        public string GetQueryString(string name, string defaultValue = null)
        {
            return TryGetQuery(name, out string value) && !string.IsNullOrEmpty(value)
                ? value
                : defaultValue;
        }

        public int? GetQueryInt(string name)
        {
            if (!TryGetQuery(name, out string raw)) return null;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : (int?)null;
        }

        public double? GetQueryDouble(string name)
        {
            if (!TryGetQuery(name, out string raw)) return null;
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                ? parsed
                : (double?)null;
        }

        public bool GetQueryBool(string name, bool defaultValue = false)
        {
            if (!TryGetQuery(name, out string raw) || string.IsNullOrEmpty(raw)) return defaultValue;

            if (raw.Equals("1", StringComparison.Ordinal) || raw.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (raw.Equals("0", StringComparison.Ordinal) || raw.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return defaultValue;
        }

        public async Task<string> ReadBodyTextAsync(int maxBytes = 1024 * 1024)
        {
            if (!_raw.Request.HasEntityBody) return "";

            using (var memory = new MemoryStream())
            {
                byte[] buffer = new byte[8192];
                int total = 0;

                while (true)
                {
                    int read = await _raw.Request.InputStream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                    if (read <= 0) break;

                    total += read;
                    if (total > maxBytes)
                    {
                        throw new InvalidOperationException("请求体超过大小限制。");
                    }

                    memory.Write(buffer, 0, read);
                }

                Encoding encoding = _raw.Request.ContentEncoding ?? Utf8NoBom;
                return encoding.GetString(memory.ToArray());
            }
        }

        public async Task WriteJsonAsync(string json, int statusCode = 200)
        {
            await WriteTextAsync(json ?? "{}", "application/json; charset=utf-8", statusCode).ConfigureAwait(false);
        }

        public async Task WriteHtmlAsync(string html, int statusCode = 200)
        {
            await WriteTextAsync(html ?? "", "text/html; charset=utf-8", statusCode).ConfigureAwait(false);
        }

        public async Task WriteErrorAsync(int statusCode, string message)
        {
            string escaped = EscapeJsonString(message ?? "Unknown error");
            string payload = "{\"ok\":false,\"error\":\"" + escaped + "\"}";
            await WriteJsonAsync(payload, statusCode).ConfigureAwait(false);
        }

        public Task WriteEmptyAsync(int statusCode = 204)
        {
            _raw.Response.StatusCode = statusCode;
            _raw.Response.ContentLength64 = 0;
            _raw.Response.Close();
            return Task.CompletedTask;
        }

        public async Task WriteTextAsync(string content, string contentType, int statusCode = 200)
        {
            byte[] bytes = Utf8NoBom.GetBytes(content ?? "");
            _raw.Response.StatusCode = statusCode;
            _raw.Response.ContentType = contentType;
            _raw.Response.ContentEncoding = Utf8NoBom;
            _raw.Response.ContentLength64 = bytes.Length;

            using (Stream output = _raw.Response.OutputStream)
            {
                await output.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            }
        }

        public SseStreamWriter BeginSseStream()
        {
            _raw.Response.StatusCode = 200;
            _raw.Response.ContentType = "text/event-stream; charset=utf-8";
            _raw.Response.ContentEncoding = Utf8NoBom;
            _raw.Response.SendChunked = true;
            _raw.Response.Headers["Cache-Control"] = "no-cache, no-transform";
            _raw.Response.Headers["X-Accel-Buffering"] = "no";

            return new SseStreamWriter(_raw.Response);
        }

        internal static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";

            string normalized = path.Trim();
            if (!normalized.StartsWith("/", StringComparison.Ordinal))
            {
                normalized = "/" + normalized;
            }

            if (normalized.Length > 1 && normalized.EndsWith("/", StringComparison.Ordinal))
            {
                normalized = normalized.TrimEnd('/');
            }

            return normalized;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return dict;

            string trimmed = query[0] == '?' ? query.Substring(1) : query;
            if (string.IsNullOrEmpty(trimmed)) return dict;

            string[] pairs = trimmed.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (string.IsNullOrEmpty(pair)) continue;

                int eq = pair.IndexOf('=');
                if (eq < 0)
                {
                    string keyOnly = Uri.UnescapeDataString(pair.Replace('+', ' '));
                    if (!string.IsNullOrEmpty(keyOnly)) dict[keyOnly] = "";
                    continue;
                }

                string key = Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '));
                string val = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                if (!string.IsNullOrEmpty(key))
                {
                    dict[key] = val;
                }
            }

            return dict;
        }

        private static string EscapeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";

            var sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Server-Sent Events (SSE) 流式写入器。
    /// </summary>
    internal sealed class SseStreamWriter : IDisposable
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly HttpListenerResponse _response;
        private readonly Stream _stream;
        private bool _disposed;

        public SseStreamWriter(HttpListenerResponse response)
        {
            _response = response ?? throw new ArgumentNullException(nameof(response));
            _stream = response.OutputStream;
        }

        public async Task<bool> SendEventAsync(string eventName, string data, string id, CancellationToken ct)
        {
            if (_disposed) return false;

            var sb = new StringBuilder((data != null ? data.Length : 0) + 64);

            if (!string.IsNullOrEmpty(id))
            {
                sb.Append("id: ").Append(id).Append('\n');
            }

            if (!string.IsNullOrEmpty(eventName))
            {
                sb.Append("event: ").Append(eventName).Append('\n');
            }

            if (string.IsNullOrEmpty(data))
            {
                sb.Append("data:\n");
            }
            else
            {
                string[] lines = data.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].TrimEnd('\r');
                    sb.Append("data: ").Append(line).Append('\n');
                }
            }

            sb.Append('\n');

            return await WriteRawAsync(sb.ToString(), ct).ConfigureAwait(false);
        }

        public Task<bool> SendCommentAsync(string comment, CancellationToken ct)
        {
            if (_disposed) return Task.FromResult(false);
            return WriteRawAsync(": " + (comment ?? "ping") + "\n\n", ct);
        }

        private async Task<bool> WriteRawAsync(string text, CancellationToken ct)
        {
            try
            {
                byte[] bytes = Utf8NoBom.GetBytes(text);
                await _stream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
                await _stream.FlushAsync(ct).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (HttpListenerException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _stream.Dispose(); } catch { }
            try { _response.Close(); } catch { }
        }
    }
}
