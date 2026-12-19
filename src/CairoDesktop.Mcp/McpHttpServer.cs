using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace CairoDesktop.Mcp
{
    /// <summary>
    /// MCP Streamable HTTP transport (JSON responses only, no SSE) on http://localhost:&lt;port&gt;/mcp.
    /// Guards: bound to localhost only, bearer token required, browser Origins other than localhost refused
    /// (DNS-rebinding protection), 1 MB body cap.
    /// </summary>
    internal sealed class McpHttpServer : IDisposable
    {
        private const int MaxBodyBytes = 1 << 20;

        private readonly McpProtocol _protocol;
        private readonly Func<string> _token;
        private HttpListener _listener;

        public McpHttpServer(McpProtocol protocol, Func<string> token)
        {
            _protocol = protocol;
            _token = token;
        }

        public int Port { get; private set; }
        public bool IsRunning => _listener?.IsListening == true;
        public string Url => $"http://localhost:{Port}/mcp";

        /// <summary>Raised from a worker thread for each refused or failed request.</summary>
        public event Action<string> Log;

        public void Start(int port)
        {
            Stop();
            Port = port;
            // "localhost" (not 127.0.0.1 or +) lets HttpListener register without admin rights or a URL ACL,
            // and http.sys then refuses requests whose Host header isn't localhost.
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();
            _listener = listener;
            Task.Run(() => AcceptLoop(listener));
        }

        public void Stop()
        {
            var l = _listener;
            _listener = null;
            if (l == null) return;
            try { l.Stop(); l.Close(); } catch { }
        }

        public void Dispose() => Stop();

        private async Task AcceptLoop(HttpListener listener)
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch { break; } // stopped
                _ = Task.Run(() => HandleSafe(ctx));
            }
        }

        private void HandleSafe(HttpListenerContext ctx)
        {
            try { Handle(ctx); }
            catch (Exception ex)
            {
                Log?.Invoke("Request failed: " + ex.Message);
                try { Respond(ctx, 500, null, null); } catch { }
            }
        }

        private void Handle(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            string path = req.Url.AbsolutePath.TrimEnd('/');
            if (!string.Equals(path, "/mcp", StringComparison.OrdinalIgnoreCase))
            {
                Respond(ctx, 404, null, null);
                return;
            }

            if (!IsAllowedOrigin(req.Headers["Origin"]))
            {
                Log?.Invoke("Refused request from origin " + req.Headers["Origin"]);
                Respond(ctx, 403, "text/plain", "Origin not allowed");
                return;
            }

            if (!IsAuthorized(req.Headers["Authorization"]))
            {
                Log?.Invoke("Refused request without a valid token");
                ctx.Response.AddHeader("WWW-Authenticate", "Bearer");
                Respond(ctx, 401, "text/plain", "Missing or invalid bearer token");
                return;
            }

            if (req.HttpMethod != "POST")
            {
                // No server-initiated stream (GET) and no sessions to end (DELETE).
                ctx.Response.AddHeader("Allow", "POST");
                Respond(ctx, 405, null, null);
                return;
            }

            if (req.ContentLength64 > MaxBodyBytes)
            {
                Respond(ctx, 413, null, null);
                return;
            }

            string body;
            using (var reader = new StreamReader(new LimitedStream(req.InputStream, MaxBodyBytes), Encoding.UTF8))
                body = reader.ReadToEnd();

            string response = _protocol.Handle(body);
            if (response == null)
                Respond(ctx, 202, null, null);
            else
                Respond(ctx, 200, "application/json", response);
        }

        internal static bool IsAllowedOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true; // not a browser
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
            return uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host == "[::1]";
        }

        private bool IsAuthorized(string header)
        {
            const string prefix = "Bearer ";
            if (header == null || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            return FixedTimeEquals(header.Substring(prefix.Length).Trim(), _token());
        }

        internal static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Encoding.UTF8.GetBytes(a), y = Encoding.UTF8.GetBytes(b);
            int diff = x.Length ^ y.Length;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }

        private static void Respond(HttpListenerContext ctx, int status, string contentType, string body)
        {
            var res = ctx.Response;
            res.StatusCode = status;
            if (body != null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                res.ContentType = contentType + "; charset=utf-8";
                res.ContentLength64 = bytes.Length;
                res.OutputStream.Write(bytes, 0, bytes.Length);
            }
            res.Close();
        }

        /// <summary>Stops reading after <c>max</c> bytes, for chunked bodies with no Content-Length.</summary>
        private sealed class LimitedStream : Stream
        {
            private readonly Stream _inner;
            private long _left;
            public LimitedStream(Stream inner, long max) { _inner = inner; _left = max; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_left <= 0)
                {
                    if (_inner.Read(new byte[1], 0, 1) == 0) return 0;
                    throw new IOException("Request body too large");
                }
                int n = _inner.Read(buffer, offset, (int)Math.Min(count, _left));
                _left -= n;
                return n;
            }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}
