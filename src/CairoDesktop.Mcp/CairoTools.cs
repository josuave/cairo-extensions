using CairoDesktop.AppGrabber;
using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CairoDesktop.Mcp
{
    internal sealed class CairoToolContext
    {
        public ICairoApplication App;
        public ICommandService Commands;
        public IThemeService Themes;
        public Settings Settings;
        public IAppGrabber AppGrabber;
        /// <summary>Null when Cairo's taskbar (and so its window tracking) is off.</summary>
        public Func<ManagedShell.WindowsTasks.Tasks> Tasks;
        public Func<McpSettings> Config;
        public Func<Func<object>, object> OnUiThread;
    }

    /// <summary>The tool set: info, commands, themes, settings, windows, apps. Every call runs on Cairo's UI thread.</summary>
    internal static partial class CairoTools
    {
        public static List<McpTool> Create(CairoToolContext ctx)
        {
            var app = ctx.App;
            var commands = ctx.Commands;
            var themes = ctx.Themes;
            var settings = ctx.Settings;
            var mcpSettings = ctx.Config;
            var onUiThread = ctx.OnUiThread;

            McpTool Tool(string name, string title, string description, JsonObject schema, bool readOnly, bool destructive, Func<JsonElement, object> handler) =>
                new McpTool(name, title, description, schema, readOnly, destructive, args => onUiThread(() => handler(args)));

            var tools = new List<McpTool>
            {
                Tool("get_cairo_info", "Get Cairo info",
                    "Cairo Desktop's version, .NET runtime, current theme and loaded shell extensions.",
                    Schema.Object(), true, false,
                    _ => new
                    {
                        version = app.AppVersion,
                        runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                        theme = settings.Theme,
                        extensions = app.Extensions.Select(e => e.GetType().FullName).ToList(),
                        menuBarExtensions = app.MenuBarExtensions.Select(e => e.GetType().FullName).ToList(),
                    }),

                Tool("list_commands", "List Cairo commands",
                    "Lists every command registered in Cairo (built-in and from extensions) with its parameters. " +
                    "Commands marked blocked can't be run through MCP.",
                    Schema.Object(), true, false,
                    _ => commands.Commands
                        .OrderBy(c => c.Identifier, StringComparer.OrdinalIgnoreCase)
                        .Select(c => new
                        {
                            identifier = c.Identifier,
                            label = c.Label,
                            description = c.Description,
                            available = SafeIsAvailable(c),
                            blocked = mcpSettings().IsCommandBlocked(c.Identifier),
                            parameters = (c.Parameters ?? Array.Empty<Application.Structs.CairoCommandParameter>())
                                .Select(p => new { name = p.Name, description = p.Description, required = p.IsRequired }).ToList(),
                        }).ToList()),

                Tool("invoke_command", "Run a Cairo command",
                    "Runs a Cairo command by identifier (see list_commands), e.g. OpenCairoSettings, ToggleSearch, " +
                    "OpenLocation with {\"Path\": \"C:\\\\Users\"}. Returns whether Cairo reported success.",
                    Schema.Object(
                        ("identifier", Schema.String("Command identifier from list_commands."), true),
                        ("parameters", new JsonObject
                        {
                            ["type"] = "object",
                            ["description"] = "Named parameters for the command. Strings, booleans and numbers are passed as-is.",
                        }, false)),
                    false, false,
                    args =>
                    {
                        string id = Schema.GetString(args, "identifier");
                        var info = commands.Commands.FirstOrDefault(c => string.Equals(c.Identifier, id, StringComparison.OrdinalIgnoreCase))
                                   ?? throw new McpToolException($"No command '{id}'. Call list_commands to see what exists.");
                        if (mcpSettings().IsCommandBlocked(info.Identifier))
                            throw new McpToolException($"'{info.Identifier}' is blocked for MCP. The user can unblock it in Cairo's MCP Server window.");
                        if (!SafeIsAvailable(info))
                            throw new McpToolException($"'{info.Identifier}' isn't available right now.");

                        var parameters = new List<(string, object)>();
                        if (args.TryGetProperty("parameters", out var p) && p.ValueKind == JsonValueKind.Object)
                            foreach (var prop in p.EnumerateObject())
                                parameters.Add((prop.Name, ToClr(prop.Value)));

                        bool ok = commands.InvokeCommand(info.Identifier, parameters.ToArray());
                        return new { identifier = info.Identifier, success = ok };
                    }),

                Tool("list_themes", "List themes",
                    "Lists installed Cairo themes and which one is current.",
                    Schema.Object(), true, false,
                    _ => new { current = settings.Theme, themes = themes.GetThemes() }),

                Tool("set_theme", "Set theme",
                    "Switches Cairo to an installed theme (see list_themes). Cairo reloads it live.",
                    Schema.Object(("theme", Schema.String("Theme name exactly as list_themes shows it."), true)),
                    false, false,
                    args =>
                    {
                        string name = Schema.GetString(args, "theme");
                        string match = themes.GetThemes().FirstOrDefault(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase))
                                       ?? throw new McpToolException($"No theme '{name}'. Call list_themes to see what's installed.");
                        settings.Theme = match;
                        return new { theme = match };
                    }),

                Tool("get_settings", "Get Cairo settings",
                    "Returns Cairo's settings (name, type, value). Pass 'filter' to only return names containing it, e.g. \"Taskbar\".",
                    Schema.Object(("filter", Schema.String("Case-insensitive substring of the setting name."), false)),
                    true, false,
                    args =>
                    {
                        string filter = Schema.GetString(args, "filter", required: false);
                        return SettingProperties()
                            .Where(p => string.IsNullOrEmpty(filter) || p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                            .Select(p => new
                            {
                                name = p.Name,
                                type = TypeName(p.PropertyType),
                                value = Describe(p.GetValue(settings)),
                                writable = IsSettable(p) && mcpSettings().IsSettingAllowed(p.Name),
                                options = p.PropertyType.IsEnum ? Enum.GetNames(p.PropertyType) : null,
                            }).ToList();
                    }),

                Tool("set_setting", "Change a Cairo setting",
                    "Changes one Cairo setting (see get_settings). Only bool, number, text and option settings can be set. " +
                    "Cairo applies most changes live; some need a restart.",
                    Schema.Object(
                        ("name", Schema.String("Setting name from get_settings."), true),
                        ("value", Schema.Any("New value: true/false, a number, text, or an option name."), true)),
                    false, false,
                    args =>
                    {
                        string name = Schema.GetString(args, "name");
                        var prop = SettingProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                                   ?? throw new McpToolException($"No setting '{name}'. Call get_settings to see them.");
                        if (!IsSettable(prop))
                            throw new McpToolException($"'{prop.Name}' ({TypeName(prop.PropertyType)}) can't be set through MCP.");
                        if (!mcpSettings().IsSettingAllowed(prop.Name))
                            throw new McpToolException($"'{prop.Name}' is protected. The user can allow it with \"Allow all settings\" in Cairo's MCP Server window.");
                        if (!args.TryGetProperty("value", out var raw))
                            throw new McpToolException("Missing required argument 'value'.");

                        object old = prop.GetValue(settings);
                        prop.SetValue(settings, Convert(raw, prop.PropertyType, prop.Name));
                        return new { name = prop.Name, oldValue = Describe(old), newValue = Describe(prop.GetValue(settings)) };
                    }),
            }
            .Concat(WindowTools(ctx, Tool))
            .Concat(AppTools(ctx, Tool))
            .ToList();

            // Refuse blocked commands and protected settings before any Ask popup.
            ICairoCommandInfo CheckCommand(JsonElement args)
            {
                string id = Schema.GetString(args, "identifier");
                var info = commands.Commands.FirstOrDefault(c => string.Equals(c.Identifier, id, StringComparison.OrdinalIgnoreCase))
                           ?? throw new McpToolException($"No command '{id}'. Call list_commands to see what exists.");
                if (mcpSettings().IsCommandBlocked(info.Identifier))
                    throw new McpToolException($"'{info.Identifier}' is blocked for MCP. The user can unblock it in Cairo's MCP Server window.");
                return info;
            }
            void CheckSetting(JsonElement args)
            {
                string name = Schema.GetString(args, "name");
                var prop = SettingProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                           ?? throw new McpToolException($"No setting '{name}'. Call get_settings to see them.");
                if (!IsSettable(prop))
                    throw new McpToolException($"'{prop.Name}' ({TypeName(prop.PropertyType)}) can't be set through MCP.");
                if (!mcpSettings().IsSettingAllowed(prop.Name))
                    throw new McpToolException($"'{prop.Name}' is protected. The user can allow it under Protected settings in Cairo's MCP Server window.");
            }
            var invoke = tools.First(t => t.Name == "invoke_command");
            invoke.Precheck = args => onUiThread(() => CheckCommand(args));
            invoke.Describe = args =>
            {
                var info = commands.Commands.FirstOrDefault(c => string.Equals(c.Identifier, Schema.GetString(args, "identifier", required: false), StringComparison.OrdinalIgnoreCase));
                return info == null ? null : "Command: " + (string.IsNullOrEmpty(info.Label) ? info.Identifier : info.Label);
            };
            var setSetting = tools.First(t => t.Name == "set_setting");
            setSetting.Precheck = args => onUiThread(() => { CheckSetting(args); return null; });
            setSetting.Describe = args => $"Setting: {Schema.GetString(args, "name", required: false)} = {Schema.GetString(args, "value", required: false)}";
            var setTheme = tools.First(t => t.Name == "set_theme");
            setTheme.Precheck = args => onUiThread(() =>
            {
                string name = Schema.GetString(args, "theme");
                return themes.GetThemes().FirstOrDefault(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase))
                       ?? throw new McpToolException($"No theme '{name}'. Call list_themes to see what's installed.");
            });
            setTheme.Describe = args => "Theme: " + Schema.GetString(args, "theme", required: false);
            return tools;
        }

        internal delegate McpTool ToolFactory(string name, string title, string description, JsonObject schema, bool readOnly, bool destructive, Func<JsonElement, object> handler);

        private static bool SafeIsAvailable(ICairoCommandInfo c)
        {
            try { return c.IsAvailable; } catch { return false; }
        }

        private static object ToClr(JsonElement v)
        {
            switch (v.ValueKind)
            {
                case JsonValueKind.String: return v.GetString();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Number: return v.TryGetInt32(out int i) ? i : (object)v.GetDouble();
                case JsonValueKind.Null: return null;
                default: return v.GetRawText();
            }
        }

        // ---- settings reflection ----

        private static readonly string[] HiddenSettings = { "IsFirstRun" };

        internal static IEnumerable<PropertyInfo> SettingProperties() =>
            typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && !HiddenSettings.Contains(p.Name))
                .OrderBy(p => p.Name);

        private static bool IsSettable(PropertyInfo p)
        {
            if (!p.CanWrite || p.GetSetMethod() == null) return false;
            var t = p.PropertyType;
            return t == typeof(bool) || t == typeof(int) || t == typeof(double) || t == typeof(string) || t.IsEnum;
        }

        private static string TypeName(Type t) =>
            t == typeof(bool) ? "bool" : t == typeof(int) ? "int" : t == typeof(double) ? "number" : t == typeof(string) ? "string" :
            t.IsEnum ? "option" : t.Name;

        private static object Describe(object value)
        {
            if (value == null) return null;
            var t = value.GetType();
            if (t.IsEnum) return value.ToString();
            if (value is bool || value is int || value is double || value is string) return value;
            if (value is string[] arr) return arr;
            return value.ToString();
        }

        internal static object Convert(JsonElement raw, Type type, string name)
        {
            try
            {
                if (type == typeof(bool))
                {
                    if (raw.ValueKind == JsonValueKind.True || raw.ValueKind == JsonValueKind.False) return raw.GetBoolean();
                    if (raw.ValueKind == JsonValueKind.String && bool.TryParse(raw.GetString(), out bool b)) return b;
                }
                else if (type == typeof(int))
                {
                    if (raw.ValueKind == JsonValueKind.Number && raw.TryGetInt32(out int i)) return i;
                    if (raw.ValueKind == JsonValueKind.String && int.TryParse(raw.GetString(), out i)) return i;
                }
                else if (type == typeof(double))
                {
                    if (raw.ValueKind == JsonValueKind.Number) return raw.GetDouble();
                    if (raw.ValueKind == JsonValueKind.String && double.TryParse(raw.GetString(), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double d)) return d;
                }
                else if (type == typeof(string))
                {
                    if (raw.ValueKind == JsonValueKind.String) return raw.GetString();
                }
                else if (type.IsEnum)
                {
                    if (raw.ValueKind == JsonValueKind.String)
                    {
                        string s = raw.GetString();
                        var match = Enum.GetNames(type).FirstOrDefault(n => string.Equals(n, s, StringComparison.OrdinalIgnoreCase));
                        if (match != null) return Enum.Parse(type, match);
                    }
                    if (raw.ValueKind == JsonValueKind.Number && raw.TryGetInt32(out int n) && Enum.IsDefined(type, n))
                        return Enum.ToObject(type, n);
                    throw new McpToolException($"'{name}' must be one of: {string.Join(", ", Enum.GetNames(type))}.");
                }
            }
            catch (FormatException) { }
            throw new McpToolException($"'{name}' needs a {TypeName(type)} value, got {raw.GetRawText()}.");
        }
    }
}
