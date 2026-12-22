using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace CairoDesktop.Mcp.Tests
{
    public class McpHttpServerTests : IDisposable
    {
        private const string Token = "secret-token";
        private readonly McpHttpServer _server;
        private readonly HttpClient _http = new HttpClient();

        public McpHttpServerTests()
        {
            var tools = new List<McpTool> { new McpTool("ping_tool", "Ping", "Pong.", null, true, false, _ => "pong") };
            _server = new McpHttpServer(new McpProtocol(() => tools, _ => true, "test"), () => Token);
            _server.Start(FreePort());
        }

        public void Dispose()
        {
            _server.Dispose();
            _http.Dispose();
        }

        private static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private Task<HttpResponseMessage> Post(string body, string token = Token, string origin = null, string path = "/mcp")
        {
            var req = new HttpRequestMessage(HttpMethod.Post, $"http://localhost:{_server.Port}{path}")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            req.Headers.Accept.ParseAdd("application/json, text/event-stream");
            if (token != null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            if (origin != null) req.Headers.TryAddWithoutValidation("Origin", origin);
            return _http.SendAsync(req);
        }

        [Fact]
        public async Task ToolCall_WithToken_Works()
        {
            var res = await Post("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"ping_tool\"}}");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("application/json", res.Content.Headers.ContentType.MediaType);
            Assert.Contains("pong", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Notification_Returns202()
        {
            var res = await Post("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
            Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);
        }

        [Fact]
        public async Task MissingOrWrongToken_Returns401()
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Post("{}", token: null)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Post("{}", token: "wrong")).StatusCode);
        }

        [Fact]
        public async Task ForeignOrigin_Returns403()
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Post("{}", origin: "https://evil.example")).StatusCode);
            var ok = await Post("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", origin: "http://localhost:3000");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        [Fact]
        public async Task OtherPathsAndMethods_AreRefused()
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Post("{}", path: "/other")).StatusCode);
            var get = new HttpRequestMessage(HttpMethod.Get, _server.Url);
            get.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Token);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _http.SendAsync(get)).StatusCode);
        }

        [Fact]
        public async Task OversizedBody_IsRefused()
        {
            // The server answers 413 without reading the body, so the client may see the 413 or, if it was
            // still uploading when the connection closed, a reset. Either way the request was refused.
            try
            {
                var res = await Post(new string('x', (1 << 20) + 10));
                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
            }
            catch (HttpRequestException) { }
        }

        [Fact]
        public void TokenComparison()
        {
            Assert.True(McpHttpServer.FixedTimeEquals("abc", "abc"));
            Assert.False(McpHttpServer.FixedTimeEquals("abc", "abd"));
            Assert.False(McpHttpServer.FixedTimeEquals("abc", "abcd"));
            Assert.False(McpHttpServer.FixedTimeEquals(null, "abc"));
        }
    }
}
