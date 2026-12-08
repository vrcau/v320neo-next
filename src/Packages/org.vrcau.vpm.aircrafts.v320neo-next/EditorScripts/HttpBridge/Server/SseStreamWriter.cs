using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VAU.V320NeoNext.Editor.HttpBridge.Server
{
    /// <summary>
    /// Server-Sent Events (SSE) stream writer.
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

        public Task<bool> SendJsonEventAsync(string eventName, object payload, string id, CancellationToken ct)
        {
            string json = HttpJsonSerializer.Serialize(payload);
            return SendEventAsync(eventName, json, id, ct);
        }

        public Task<bool> SendEventAsync(string eventName, string data, string id, CancellationToken ct)
        {
            if (_disposed) return Task.FromResult(false);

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

            return WriteRawAsync(sb.ToString(), ct);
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
