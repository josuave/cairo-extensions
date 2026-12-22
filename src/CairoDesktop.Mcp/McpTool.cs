using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CairoDesktop.Mcp
{
    /// <summary>One MCP tool. <see cref="Handler"/> gets the call's "arguments" object and returns the result
    /// (any value System.Text.Json can serialize). Throw <see cref="McpToolException"/> for an error the model should see.</summary>
    internal sealed class McpTool
    {
        public McpTool(string name, string title, string description, JsonObject inputSchema, bool readOnly, bool destructive, Func<JsonElement, object> handler)
        {
            Name = name;
            Title = title;
            Description = description;
            InputSchema = inputSchema ?? Schema.Object();
            ReadOnly = readOnly;
            Destructive = destructive;
            Handler = handler;
        }

        public string Name { get; }
        public string Title { get; }
        public string Description { get; }
        public JsonObject InputSchema { get; }
        /// <summary>Only reads Cairo state. Shown to clients as readOnlyHint.</summary>
        public bool ReadOnly { get; }
        public bool Destructive { get; }
        public Func<JsonElement, object> Handler { get; }

        /// <summary>Optional plain-language summary of a call for the confirm popup, e.g. the window's title
        /// instead of its handle. Runs on Cairo's UI thread.</summary>
        public Func<JsonElement, string> Describe { get; set; }

        /// <summary>Optional check that runs before the user is asked (e.g. "command is blocked"), so a call
        /// that would be refused anyway never shows a popup. Throw <see cref="McpToolException"/> to refuse.</summary>
        public Action<JsonElement> Precheck { get; set; }
    }

    /// <summary>A tool failure reported back to the model as a tool result with isError=true.</summary>
    internal sealed class McpToolException : Exception
    {
        public McpToolException(string message) : base(message) { }
    }

    /// <summary>Small helpers for writing JSON Schemas by hand.</summary>
    internal static class Schema
    {
        public static JsonObject Object(params (string name, JsonObject schema, bool required)[] props)
        {
            var properties = new JsonObject();
            var required = new JsonArray();
            foreach (var (name, schema, isRequired) in props)
            {
                properties[name] = schema;
                if (isRequired) required.Add(name);
            }
            var o = new JsonObject { ["type"] = "object", ["properties"] = properties };
            if (required.Count > 0) o["required"] = required;
            return o;
        }

        public static JsonObject String(string description) => new JsonObject { ["type"] = "string", ["description"] = description };

        public static JsonObject Any(string description) => new JsonObject { ["description"] = description };

        public static JsonObject StringMap(string description) => new JsonObject
        {
            ["type"] = "object",
            ["description"] = description,
            ["additionalProperties"] = new JsonObject { ["type"] = "string" },
        };

        public static string GetString(JsonElement args, string name, bool required = true)
        {
            if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v))
            {
                if (v.ValueKind == JsonValueKind.String) return v.GetString();
                if (v.ValueKind != JsonValueKind.Null && v.ValueKind != JsonValueKind.Undefined) return v.GetRawText();
            }
            if (required) throw new McpToolException($"Missing required argument '{name}'.");
            return null;
        }
    }
}
