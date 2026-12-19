using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CairoDesktop.Mcp
{
    /// <summary>
    /// Transport-independent MCP (JSON-RPC 2.0) handling: initialize, ping, tools/list, tools/call.
    /// Returns the response JSON, or null for notifications (the HTTP layer answers those with 202).
    /// </summary>
    internal sealed class McpProtocol
    {
        public static readonly string[] SupportedVersions = { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

        private readonly Func<IEnumerable<McpTool>> _tools;
        private readonly Func<string, bool> _isEnabled;
        private readonly string _serverVersion;

        /// <param name="tools">All tools the server knows.</param>
        /// <param name="isEnabled">Whether the user turned a tool on. Disabled tools are hidden and refused.</param>
        public McpProtocol(Func<IEnumerable<McpTool>> tools, Func<string, bool> isEnabled, string serverVersion)
        {
            _tools = tools;
            _isEnabled = isEnabled;
            _serverVersion = serverVersion;
        }

        /// <summary>Called after every tools/call, for the activity log.</summary>
        public event Action<string, bool> ToolCalled;

        public string Handle(string requestJson)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(requestJson); }
            catch (JsonException) { return Error(null, -32700, "Parse error"); }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return Error(null, -32600, "Invalid Request: batches are not supported");

                JsonNode id = root.TryGetProperty("id", out var idEl) ? JsonNode.Parse(idEl.GetRawText()) : null;
                bool isNotification = !root.TryGetProperty("id", out _);

                if (!root.TryGetProperty("method", out var methodEl) || methodEl.ValueKind != JsonValueKind.String)
                    return isNotification ? null : Error(id, -32600, "Invalid Request");

                string method = methodEl.GetString();
                JsonElement prms = root.TryGetProperty("params", out var p) ? p : default;

                if (isNotification) return null; // notifications/initialized, notifications/cancelled, ...

                try
                {
                    switch (method)
                    {
                        case "initialize": return Result(id, Initialize(prms));
                        case "ping": return Result(id, new JsonObject());
                        case "tools/list": return Result(id, ListTools());
                        case "tools/call": return Result(id, CallTool(prms));
                        default: return Error(id, -32601, $"Method not found: {method}");
                    }
                }
                catch (McpProtocolException ex)
                {
                    return Error(id, ex.Code, ex.Message);
                }
            }
        }

        private JsonObject Initialize(JsonElement prms)
        {
            string requested = prms.ValueKind == JsonValueKind.Object && prms.TryGetProperty("protocolVersion", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() : null;
            string version = SupportedVersions.Contains(requested) ? requested : SupportedVersions[0];

            return new JsonObject
            {
                ["protocolVersion"] = version,
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
                ["serverInfo"] = new JsonObject { ["name"] = "cairo-desktop", ["title"] = "Cairo Desktop", ["version"] = _serverVersion },
                ["instructions"] = "Controls Cairo Desktop, a Windows shell replacement: its commands, themes and settings. " +
                                   "The user chooses which tools are enabled in Cairo's MCP Server window.",
            };
        }

        private JsonObject ListTools()
        {
            var list = new JsonArray();
            foreach (var t in _tools().Where(t => _isEnabled(t.Name)))
            {
                list.Add(new JsonObject
                {
                    ["name"] = t.Name,
                    ["title"] = t.Title,
                    ["description"] = t.Description,
                    ["inputSchema"] = t.InputSchema.DeepClone(),
                    ["annotations"] = new JsonObject
                    {
                        ["title"] = t.Title,
                        ["readOnlyHint"] = t.ReadOnly,
                        ["destructiveHint"] = t.Destructive,
                        ["openWorldHint"] = false,
                    },
                });
            }
            return new JsonObject { ["tools"] = list };
        }

        private JsonObject CallTool(JsonElement prms)
        {
            if (prms.ValueKind != JsonValueKind.Object || !prms.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                throw new McpProtocolException(-32602, "Invalid params: 'name' is required");

            string name = nameEl.GetString();
            var tool = _tools().FirstOrDefault(t => t.Name == name);
            if (tool == null || !_isEnabled(name))
                throw new McpProtocolException(-32602, $"Unknown or disabled tool: {name}");

            JsonElement args = prms.TryGetProperty("arguments", out var a) ? a : EmptyArgs;

            try
            {
                object value = tool.Handler(args);
                ToolCalled?.Invoke(name, true);
                return ToolResult(value is string s ? s : JsonSerializer.Serialize(value, JsonOptions), false);
            }
            catch (McpToolException ex)
            {
                ToolCalled?.Invoke(name, false);
                return ToolResult(ex.Message, true);
            }
            catch (Exception ex)
            {
                ToolCalled?.Invoke(name, false);
                return ToolResult($"{ex.GetType().Name}: {ex.Message}", true);
            }
        }

        private static JsonObject ToolResult(string text, bool isError) => new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = isError,
        };

        private static readonly JsonElement EmptyArgs = JsonDocument.Parse("{}").RootElement.Clone();

        internal static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

        private static string Result(JsonNode id, JsonNode result) =>
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString();

        private static string Error(JsonNode id, int code, string message) =>
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString();
    }

    internal sealed class McpProtocolException : Exception
    {
        public McpProtocolException(int code, string message) : base(message) => Code = code;
        public int Code { get; }
    }
}
