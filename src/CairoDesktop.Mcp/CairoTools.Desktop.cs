using CairoDesktop.AppGrabber;
using ManagedShell.WindowsTasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CairoDesktop.Mcp
{
    /// <summary>Open windows (from Cairo's taskbar tracking) and apps (from Cairo's programs list).</summary>
    internal static partial class CairoTools
    {
        private static IEnumerable<McpTool> WindowTools(CairoToolContext ctx, ToolFactory Tool)
        {
            Tasks Tasks() => ctx.Tasks?.Invoke()
                ?? throw new McpToolException("Cairo isn't tracking windows (is the taskbar turned off?).");

            IEnumerable<ApplicationWindow> Visible() =>
                (Tasks().GroupedWindows ?? throw new McpToolException("Cairo isn't tracking windows (is the taskbar turned off?)."))
                .Cast<object>().OfType<ApplicationWindow>().Where(w => w.ShowInTaskbar);

            ApplicationWindow Find(JsonElement args)
            {
                string handle = Schema.GetString(args, "handle");
                if (!long.TryParse(handle, out long h)) throw new McpToolException("'handle' must be a number from list_windows.");
                return Visible().FirstOrDefault(w => w.Handle.ToInt64() == h)
                       ?? throw new McpToolException($"No open window with handle {handle}. Call list_windows again.");
            }

            var handleSchema = Schema.Object(("handle", Schema.String("Window handle from list_windows."), true));

            yield return Tool("list_windows", "List open windows",
                "Lists the windows shown on Cairo's taskbar: handle, title, program file and state.",
                Schema.Object(), true, false,
                _ => Visible().Select(w => new
                {
                    handle = w.Handle.ToInt64().ToString(),
                    title = w.Title,
                    program = SafeGet(() => System.IO.Path.GetFileName(w.WinFileName)),
                    minimized = SafeGet(() => w.IsMinimized),
                    state = w.State.ToString(),
                }).ToList());

            string DescribeWindow(JsonElement args)
            {
                try
                {
                    var w = Find(args);
                    string program = SafeGet(() => System.IO.Path.GetFileName(w.WinFileName));
                    return string.IsNullOrEmpty(program) ? $"Window: {w.Title}" : $"Window: {w.Title} ({program})";
                }
                catch (McpToolException ex) { return ex.Message; }
            }

            var focus = Tool("focus_window", "Switch to a window",
                "Brings an open window to the front (restoring it if minimized).",
                handleSchema, false, false,
                args =>
                {
                    var w = Find(args);
                    w.BringToFront();
                    return new { handle = w.Handle.ToInt64().ToString(), title = w.Title };
                });
            focus.Describe = DescribeWindow;
            yield return focus;

            var minimize = Tool("minimize_window", "Minimize a window",
                "Minimizes an open window.",
                handleSchema, false, false,
                args =>
                {
                    var w = Find(args);
                    ShowWindowAsync(w.Handle, SW_MINIMIZE);
                    return new { handle = w.Handle.ToInt64().ToString(), title = w.Title };
                });
            minimize.Describe = DescribeWindow;
            yield return minimize;
        }

        private static IEnumerable<McpTool> AppTools(CairoToolContext ctx, ToolFactory Tool)
        {
            IAppGrabber Grabber() => ctx.AppGrabber ?? throw new McpToolException("Cairo's programs list isn't available.");

            yield return Tool("list_apps", "List apps",
                "Lists apps in Cairo's Programs menu. Pass 'filter' to match part of the name.",
                Schema.Object(("filter", Schema.String("Case-insensitive part of the app name."), false)),
                true, false,
                args =>
                {
                    string filter = Schema.GetString(args, "filter", required: false);
                    return Grabber().CategoryList
                        .SelectMany(c => c.Select(a => (category: c.Name, app: a)))
                        .Where(x => string.IsNullOrEmpty(filter) || (x.app.Name ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                        // The same app sits in "All", Quick Launch and its own category; list it once.
                        .GroupBy(x => x.app.Path ?? x.app.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(g => new
                        {
                            name = g.First().app.Name,
                            categories = g.Select(x => x.category).Distinct().ToList(),
                            storeApp = g.First().app.IsStoreApp,
                        })
                        .OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                });

            var launch = Tool("launch_app", "Launch an app",
                "Starts an app from Cairo's Programs menu by its exact name (see list_apps). Only apps in that menu can be started.",
                Schema.Object(("name", Schema.String("App name exactly as list_apps shows it."), true)),
                false, false,
                args =>
                {
                    string name = Schema.GetString(args, "name");
                    var matches = Grabber().CategoryList.SelectMany(c => c)
                        .Where(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                        .GroupBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                    if (matches.Count == 0) throw new McpToolException($"No app named '{name}'. Call list_apps to see what's there.");
                    if (matches.Count > 1) throw new McpToolException($"{matches.Count} apps are named '{name}'; rename one in Cairo's Programs menu.");
                    Grabber().LaunchProgram(matches[0]);
                    return new { launched = matches[0].Name };
                });
            launch.Describe = args => "App: " + Schema.GetString(args, "name", required: false);
            yield return launch;
        }

        private static T SafeGet<T>(Func<T> f)
        {
            try { return f(); } catch { return default; }
        }

        private const int SW_MINIMIZE = 6;

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    }
}
