using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace CairoDesktop.Mcp.Tests
{
    public class McpProtocolTests
    {
        private readonly HashSet<string> _disabled = new HashSet<string>();
        private bool _approveAnswer = true;
        private readonly List<string> _asked = new List<string>();
        private readonly List<(string tool, string args, bool ok, string text)> _calls = new List<(string, string, bool, string)>();
        private readonly McpProtocol _protocol;

        public McpProtocolTests()
        {
            var tools = new List<McpTool>
            {
                new McpTool("echo", "Echo", "Echoes 'text'.", Schema.Object(("text", Schema.String("Text"), true)), true, false,
                    args => new { text = Schema.GetString(args, "text") }),
                new McpTool("fail", "Fail", "Always fails.", null, false, false, _ => throw new McpToolException("nope")),
                new McpTool("crash", "Crash", "Throws.", null, false, true, _ => throw new System.InvalidOperationException("boom")),
                new McpTool("guarded", "Guarded", "Refused by its precheck.", null, false, false, _ => "ran")
                {
                    Precheck = _ => throw new McpToolException("blocked"),
                },
            };
            _protocol = new McpProtocol(() => tools, n => !_disabled.Contains(n), "1.2.3",
                (tool, args) => { _asked.Add(tool.Name); return _approveAnswer; });
            _protocol.ToolCalled += (t, a, ok, text) => _calls.Add((t, a, ok, text));
        }

        private JsonElement Call(string json) => JsonDocument.Parse(_protocol.Handle(json)).RootElement;

        [Fact]
        public void Initialize_EchoesSupportedVersion()
        {
            var r = Call("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}}");
            Assert.Equal(1, r.GetProperty("id").GetInt32());
            var result = r.GetProperty("result");
            Assert.Equal("2025-06-18", result.GetProperty("protocolVersion").GetString());
            Assert.Equal("cairo-desktop", result.GetProperty("serverInfo").GetProperty("name").GetString());
            Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));
        }

        [Fact]
        public void Initialize_UnknownVersion_FallsBackToLatest()
        {
            var r = Call("{\"jsonrpc\":\"2.0\",\"id\":\"a\",\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"1999-01-01\"}}");
            Assert.Equal("a", r.GetProperty("id").GetString());
            Assert.Equal(McpProtocol.SupportedVersions[0], r.GetProperty("result").GetProperty("protocolVersion").GetString());
        }

        [Fact]
        public void Notification_HasNoResponse()
        {
            Assert.Null(_protocol.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));
        }

        [Fact]
        public void ToolsList_HidesDisabledTools_AndHasAnnotations()
        {
            _disabled.Add("fail");
            var tools = Call("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}").GetProperty("result").GetProperty("tools");
            var names = tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            Assert.Equal(new[] { "echo", "crash", "guarded" }, names);
            var echo = tools[0];
            Assert.Equal("object", echo.GetProperty("inputSchema").GetProperty("type").GetString());
            Assert.True(echo.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
            Assert.True(tools[1].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        }

        [Fact]
        public void ToolsCall_ReturnsTextContent()
        {
            var result = Call("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"text\":\"hi\"}}}").GetProperty("result");
            Assert.False(result.GetProperty("isError").GetBoolean());
            string text = result.GetProperty("content")[0].GetProperty("text").GetString();
            Assert.Equal("hi", JsonDocument.Parse(text).RootElement.GetProperty("text").GetString());
        }

        [Fact]
        public void ToolsCall_ToolErrors_AreToolResults()
        {
            var missing = Call("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\"}}").GetProperty("result");
            Assert.True(missing.GetProperty("isError").GetBoolean());
            Assert.Contains("text", missing.GetProperty("content")[0].GetProperty("text").GetString());

            var fail = Call("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"fail\"}}").GetProperty("result");
            Assert.True(fail.GetProperty("isError").GetBoolean());
            Assert.Equal("nope", fail.GetProperty("content")[0].GetProperty("text").GetString());

            var crash = Call("{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"crash\"}}").GetProperty("result");
            Assert.True(crash.GetProperty("isError").GetBoolean());
        }

        [Fact]
        public void ToolsCall_DisabledTool_IsRefused()
        {
            _disabled.Add("echo");
            var r = Call("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"text\":\"hi\"}}}");
            Assert.Equal(-32602, r.GetProperty("error").GetProperty("code").GetInt32());
        }

        [Fact]
        public void BadInput_GivesJsonRpcErrors()
        {
            Assert.Equal(-32700, Call("{not json").GetProperty("error").GetProperty("code").GetInt32());
            Assert.Equal(-32600, Call("[]").GetProperty("error").GetProperty("code").GetInt32());
            Assert.Equal(-32601, Call("{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"nope\"}").GetProperty("error").GetProperty("code").GetInt32());
            Assert.Equal(-32602, Call("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"tools/call\",\"params\":{}}").GetProperty("error").GetProperty("code").GetInt32());
        }
    

        [Fact]
        public void ToolsCall_AsksForApproval_AndReportsDecline()
        {
            _approveAnswer = false;
            var result = Call("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"text\":\"hi\"}}}").GetProperty("result");
            Assert.Equal(new[] { "echo" }, _asked);
            Assert.True(result.GetProperty("isError").GetBoolean());
            Assert.Contains("declined", result.GetProperty("content")[0].GetProperty("text").GetString());
        }

        [Fact]
        public void ToolCalled_ReportsArgumentsAndOutcome()
        {
            Call("{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"text\":\"hi\"}}}");
            Call("{\"jsonrpc\":\"2.0\",\"id\":12,\"method\":\"tools/call\",\"params\":{\"name\":\"fail\"}}");
            Assert.Equal(2, _calls.Count);
            Assert.Equal("echo", _calls[0].tool);
            Assert.Contains("\"text\":\"hi\"", _calls[0].args);
            Assert.True(_calls[0].ok);
            Assert.False(_calls[1].ok);
            Assert.Equal("nope", _calls[1].text);
        }
    

        [Fact]
        public void Precheck_RefusesBeforeAskingTheUser()
        {
            var result = Call("{\"jsonrpc\":\"2.0\",\"id\":13,\"method\":\"tools/call\",\"params\":{\"name\":\"guarded\"}}").GetProperty("result");
            Assert.True(result.GetProperty("isError").GetBoolean());
            Assert.Equal("blocked", result.GetProperty("content")[0].GetProperty("text").GetString());
            Assert.Empty(_asked);
        }
    }
}
