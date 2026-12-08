using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace VAU.V320NeoNext.Editor.HttpBridge.Server
{
    /// <summary>
    /// Generic HTTP request context wrapper providing query parsing, body reading, JSON/HTML responses, and SSE streaming.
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
                        throw new InvalidOperationException("Request body exceeds the size limit.");
                    }

                    memory.Write(buffer, 0, read);
                }

                Encoding encoding = _raw.Request.ContentEncoding ?? Utf8NoBom;
                return encoding.GetString(memory.ToArray());
            }
        }

        public Task WriteJsonAsync(object payload, int statusCode = 200)
        {
            string json = HttpJsonSerializer.Serialize(payload);
            return WriteRawJsonAsync(json, statusCode);
        }

        public Task WriteRawJsonAsync(string json, int statusCode = 200)
        {
            return WriteTextAsync(json ?? "{}", "application/json; charset=utf-8", statusCode);
        }

        public Task WriteHtmlAsync(string html, int statusCode = 200)
        {
            return WriteTextAsync(html ?? "", "text/html; charset=utf-8", statusCode);
        }

        public Task WriteErrorAsync(int statusCode, string message)
        {
            return WriteJsonAsync(new { ok = false, error = message ?? "Unknown error" }, statusCode);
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
    }
}
