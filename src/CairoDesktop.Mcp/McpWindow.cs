using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CairoDesktop.ManagerCommon;

namespace CairoDesktop.Mcp
{
    /// <summary>Turns the server on/off, shows how to connect Claude, and lets the user switch tools and commands on/off.</summary>
    internal sealed class McpWindow : Window
    {
        private readonly McpShellExtension _ext;
        private readonly TextBlock _subtitle = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Button _toggle;
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        private readonly StackPanel _toolList = new StackPanel();
        private readonly TextBox _port = new TextBox { Width = 90 };
        private readonly System.Collections.Generic.Dictionary<string, Action> _modeRefreshers = new System.Collections.Generic.Dictionary<string, Action>();
        private readonly TextBox _log = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 110, FontFamily = new FontFamily("Consolas") };

        public McpWindow(McpShellExtension ext)
        {
            _ext = ext;
            Title = "Cairo MCP Server";
            Width = 720;
            Height = 680;
            MinWidth = 520;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");

            // ---- header ----
            var title = new TextBlock { Text = "MCP Server", FontSize = 22, FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            _subtitle.Opacity = 0.75;
            _subtitle.Margin = new Thickness(0, 2, 0, 0);
            _subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            var headerText = new StackPanel();
            headerText.Children.Add(title);
            headerText.Children.Add(_subtitle);
            _toggle = Accent("Turn on");
            _toggle.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(_toggle, "McpToggle");
            _toggle.Click += (s, e) => _ext.SetEnabled(!_ext.Config.Enabled);
            var headerDock = new DockPanel();
            DockPanel.SetDock(_toggle, Dock.Right);
            headerDock.Children.Add(_toggle);
            headerDock.Children.Add(headerText);
            var header = new Border { Padding = new Thickness(22, 16, 22, 14), BorderThickness = new Thickness(0, 0, 0, 2), Child = headerDock };
            header.SetResourceReference(Border.BackgroundProperty, "MenuBarBackground");
            header.SetResourceReference(Border.BorderBrushProperty, "MenuTopBorderBrush");
            DockPanel.SetDock(header, Dock.Top);

            // ---- body ----
            var body = new StackPanel { Margin = new Thickness(22, 14, 22, 14) };
            body.Children.Add(_status);

            var connect = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            var copyCode = Plain("Copy Claude Code command");
            copyCode.Click += (s, e) => Copy(
                $"claude mcp add --transport http cairo {_ext.Server.Url} --header \"Authorization: Bearer {_ext.Token}\"",
                "Claude Code command copied. Run it in a terminal.");
            var copyDesktop = Plain("Copy Claude Desktop config");
            copyDesktop.Click += (s, e) => Copy(DesktopConfig(), "Config copied. Merge it into claude_desktop_config.json (needs Node.js for mcp-remote).");
            var newToken = Plain("New token");
            newToken.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Clients using the current token will stop working until you reconnect them. Continue?",
                        "New token", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                _ext.RegenerateToken();
                Refresh();
            };
            var openLogs = Plain("Open log folder");
            openLogs.Click += (s, e) =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(McpSettings.Folder);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(McpSettings.Folder) { UseShellExecute = true });
                }
                catch (Exception ex) { _status.Text = "Couldn't open folder: " + ex.Message; }
            };
            foreach (var b in new[] { copyCode, copyDesktop, newToken, openLogs }) { b.Margin = new Thickness(0, 0, 8, 6); connect.Children.Add(b); }
            body.Children.Add(connect);

            var portRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            portRow.Children.Add(new TextBlock { Text = "Port", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            _port.Style = (Style)Resources["TmTextBox"];
            _port.Text = _ext.Config.Port.ToString();
            AutomationProperties.SetAutomationId(_port, "McpPort");
            var applyPort = Plain("Apply");
            applyPort.Margin = new Thickness(8, 0, 0, 0);
            applyPort.Click += (s, e) =>
            {
                if (int.TryParse(_port.Text.Trim(), out int port) && port >= 1024 && port <= 65535) _ext.SetPort(port);
                else _status.Text = "Port must be a number from 1024 to 65535.";
            };
            portRow.Children.Add(_port);
            portRow.Children.Add(applyPort);
            body.Children.Add(portRow);

            body.Children.Add(new TextBlock { Text = "TOOLS", Style = (Style)Resources["TmSectionLabel"] });
            body.Children.Add(new TextBlock
            {
                Text = "Off: hidden from clients.  Ask: a popup asks you before each call.  Allow: runs without asking.",
                Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
            });
            var presets = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            presets.Children.Add(new TextBlock { Text = "Set all:", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7, Margin = new Thickness(0, 0, 8, 0) });
            void Preset(string label, string id, Func<McpTool, ToolMode> mode)
            {
                var b = Plain(label);
                AutomationProperties.SetAutomationId(b, id);
                b.Click += (s, e) =>
                {
                    foreach (var t in _ext.Tools) _ext.Config.SetMode(t, mode(t));
                    _ext.SaveConfig();
                };
                presets.Children.Add(b);
            }
            Preset("Read only", "PresetReadOnly", t => t.ReadOnly ? ToolMode.Allow : ToolMode.Off);
            Preset("Ask before changes (default)", "PresetDefault", McpSettings.DefaultMode);
            Preset("Everything off", "PresetOff", t => ToolMode.Off);
            body.Children.Add(presets);
            body.Children.Add(_toolList);


            // ---- protected settings ----
            body.Children.Add(new TextBlock { Text = "PROTECTED SETTINGS", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(0, 14, 0, 0) });
            body.Children.Add(new TextBlock { Text = "Change a Cairo setting can't touch these unless you tick them.", Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6) });
            foreach (string name in McpSettings.SensitiveSettings)
            {
                var box = Check(McpSettings.SensitiveLabel(name), McpSettings.SensitiveReason(name) + "  (" + name + ")", _ext.Config.IsSettingAllowed(name), "Setting_" + name);
                string n = name;
                box.Checked += (s, e) => { _ext.Config.SetSettingAllowed(n, true); _ext.SaveConfig(); };
                box.Unchecked += (s, e) => { _ext.Config.SetSettingAllowed(n, false); _ext.SaveConfig(); };
                body.Children.Add(box);
            }

            // ---- blocked commands ----
            body.Children.Add(new TextBlock { Text = "BLOCKED COMMANDS", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(0, 14, 0, 0) });
            body.Children.Add(new TextBlock { Text = "Run a Cairo command refuses the ticked commands.", Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6) });
            var commandBoxes = new System.Collections.Generic.Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
            var sortedCommands = _ext.CommandInfos.OrderBy(c => string.IsNullOrEmpty(c.Label) ? c.Identifier : c.Label, StringComparer.OrdinalIgnoreCase).ToList();
            const int columns = 3;
            int perColumn = (sortedCommands.Count + columns - 1) / columns;
            var commandList = new StackPanel { Orientation = Orientation.Horizontal };
            StackPanel column = null;
            foreach (var cmd in sortedCommands)
            {
                if (column == null || column.Children.Count >= perColumn)
                {
                    column = new StackPanel();
                    commandList.Children.Add(column);
                }
                string label = string.IsNullOrEmpty(cmd.Label) ? cmd.Identifier : cmd.Label;
                var box = Check(label, null, _ext.Config.IsCommandBlocked(cmd.Identifier), "Command_" + cmd.Identifier);
                box.Width = 220;
                box.ToolTip = cmd.Identifier + (string.IsNullOrEmpty(cmd.Description) ? "" : ": " + cmd.Description);
                string id = cmd.Identifier;
                box.Checked += (s, e) => { _ext.Config.SetCommandBlocked(id, true); _ext.SaveConfig(); };
                box.Unchecked += (s, e) => { _ext.Config.SetCommandBlocked(id, false); _ext.SaveConfig(); };
                commandBoxes[id] = box;
                column.Children.Add(box);
            }
            body.Children.Add(commandList);
            var resetBlocked = Link("Reset to defaults");
            resetBlocked.HorizontalAlignment = HorizontalAlignment.Left;
            resetBlocked.Padding = new Thickness(0, 4, 8, 4);
            resetBlocked.Click += (s, e) =>
            {
                _ext.Config.BlockedCommands = McpSettings.DefaultBlockedCommands.ToList();
                foreach (var kv in commandBoxes) kv.Value.IsChecked = _ext.Config.IsCommandBlocked(kv.Key);
                _ext.SaveConfig();
            };
            body.Children.Add(resetBlocked);

            body.Children.Add(new TextBlock { Text = "ACTIVITY", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(0, 14, 0, 6) });
            // Not TmTextBox: its template centers the text vertically, which suits one-line inputs only.
            _log.Background = Brushes.Transparent;
            _log.BorderThickness = new Thickness(1);
            _log.Padding = new Thickness(6, 4, 6, 4);
            _log.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            _log.SetResourceReference(Control.BorderBrushProperty, "MenuTopBorderBrush");
            body.Children.Add(_log);

            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new DockPanel();
            root.Children.Add(header);
            root.Children.Add(scroll);
            bool dark = !(TryFindResource("EnableDarkMode") is bool d) || d;
            McpStyles.Apply(this, dark);
            Content = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)), Child = root };

            BuildToolList();
            Refresh();
            Action onChange = () => Dispatcher.BeginInvoke(new Action(Refresh));
            _ext.StateChanged += onChange;
            Closed += (s, e) => _ext.StateChanged -= onChange;
        }

        private void BuildToolList()
        {
            bool? group = null;
            foreach (var tool in _ext.Tools.OrderBy(t => t.ReadOnly ? 0 : 1))
            {
                if (group != tool.ReadOnly)
                {
                    group = tool.ReadOnly;
                    _toolList.Children.Add(new TextBlock
                    {
                        Text = tool.ReadOnly ? "Reads only" : "Makes changes",
                        FontWeight = FontWeights.SemiBold,
                        Opacity = 0.8,
                        Margin = new Thickness(0, _toolList.Children.Count == 0 ? 4 : 12, 0, 2),
                    });
                }
                var t = tool;
                var segment = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 14, 0) };
                var buttons = new System.Collections.Generic.Dictionary<ToolMode, Button>();
                foreach (ToolMode m in Enum.GetValues(typeof(ToolMode)))
                {
                    var mode = m;
                    var b = new Button { Content = m.ToString(), MinWidth = 54, Margin = new Thickness(0, 0, 4, 0) };
                    AutomationProperties.SetAutomationId(b, $"Tool_{tool.Name}_{m}");
                    AutomationProperties.SetName(b, $"{tool.Title}: {m}");
                    b.Click += (s, e) => { _ext.Config.SetMode(t, mode); _ext.SaveConfig(); Paint(); };
                    buttons[m] = b;
                    segment.Children.Add(b);
                }
                void Paint()
                {
                    var current = _ext.Config.GetMode(t);
                    foreach (var kv in buttons)
                    {
                        kv.Value.Style = (Style)Resources[kv.Key == current ? "TmAccentButton" : "TmButton"];
                        kv.Value.Padding = new Thickness(10, 4, 10, 4);
                        kv.Value.Margin = new Thickness(0, 0, 4, 0);
                    }
                }
                Paint();
                _modeRefreshers[tool.Name] = Paint;

                var text = new TextBlock
                {
                    Inlines =
                    {
                        new Run(tool.Title) { FontWeight = FontWeights.SemiBold },
                        new LineBreak(),
                        new Run(tool.Description) { FontSize = 12 },
                    },
                    TextWrapping = TextWrapping.Wrap,
                };
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
                DockPanel.SetDock(segment, Dock.Left);
                row.Children.Add(segment);
                row.Children.Add(text);
                _toolList.Children.Add(row);
            }
        }

        private CheckBox Check(string title, string detail, bool isChecked, string automationId)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            text.Inlines.Add(new Run(title));
            if (!string.IsNullOrEmpty(detail)) text.Inlines.Add(new Run("   " + detail) { FontSize = 12, Foreground = Brushes.Gray });
            var box = new CheckBox { Content = text, IsChecked = isChecked, Margin = new Thickness(0, 2, 0, 2) };
            box.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            AutomationProperties.SetAutomationId(box, automationId);
            return box;
        }

        private void Refresh()
        {
            bool on = _ext.Config.Enabled;
            bool running = _ext.Server.IsRunning;
            _toggle.Content = on ? "Turn off" : "Turn on";
            _subtitle.Text = running ? "Running at " + _ext.Server.Url : on ? "Not running" : "Off";
            _status.Text = _ext.LastError
                ?? (running
                    ? "Only programs on this PC that have the token can connect. Copy a command below to connect Claude. Every call is logged to audit.log."
                    : "Turn the server on to let Claude (or any MCP client) on this PC use Cairo through the tools checked below.");
            foreach (var paint in _modeRefreshers.Values) paint(); // e.g. after "Always allow" in a popup
            lock (_ext.Activity) _log.Text = string.Join(Environment.NewLine, _ext.Activity);
            _log.ScrollToEnd();
        }

        private string DesktopConfig() =>
            "{\n  \"mcpServers\": {\n    \"cairo\": {\n      \"command\": \"npx\",\n" +
            // No space inside the args entry: npx on Windows splits arguments at spaces, so "Bearer " lives in the env var.
            $"      \"args\": [\"-y\", \"mcp-remote\", \"{_ext.Server.Url}\", \"--header\", \"Authorization:${{CAIRO_MCP_TOKEN}}\"],\n" +
            $"      \"env\": {{ \"CAIRO_MCP_TOKEN\": \"Bearer {_ext.Token}\" }}\n    }}\n  }}\n}}";

        private void Copy(string text, string message)
        {
            try { Clipboard.SetText(text); _status.Text = message; }
            catch (Exception ex) { _status.Text = "Couldn't copy: " + ex.Message; }
        }

        private Button Accent(string text) => new Button { Content = text, Style = (Style)Resources["TmAccentButton"] };
        private Button Plain(string text) => new Button { Content = text, Style = (Style)Resources["TmButton"] };
        private Button Link(string text) => new Button { Content = text, Style = (Style)Resources["TmLinkButton"] };
    }
}
