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
        private readonly TextBox _blocked = new TextBox { AcceptsReturn = false };
        private readonly TextBox _port = new TextBox { Width = 90 };
        private readonly System.Collections.Generic.Dictionary<string, ComboBox> _modeBoxes = new System.Collections.Generic.Dictionary<string, ComboBox>();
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
            body.Children.Add(_toolList);

            var allowAll = new CheckBox
            {
                Content = "Allow all settings (lets set_setting change " + string.Join(", ", McpSettings.SensitiveSettings) + ")",
                IsChecked = _ext.Config.AllowAllSettings,
                Margin = new Thickness(0, 10, 0, 0),
            };
            ((CheckBox)allowAll).SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            AutomationProperties.SetAutomationId(allowAll, "McpAllowAllSettings");
            allowAll.Checked += (s, e) => { _ext.Config.AllowAllSettings = true; _ext.SaveConfig(); };
            allowAll.Unchecked += (s, e) => { _ext.Config.AllowAllSettings = false; _ext.SaveConfig(); };
            body.Children.Add(allowAll);

            body.Children.Add(new TextBlock { Text = "BLOCKED COMMANDS", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(0, 14, 0, 0) });
            body.Children.Add(new TextBlock { Text = "invoke_command refuses these command identifiers (comma separated).", Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6) });
            _blocked.Style = (Style)Resources["TmTextBox"];
            _blocked.Text = string.Join(", ", _ext.Config.BlockedCommands);
            _blocked.LostFocus += (s, e) =>
            {
                _ext.Config.BlockedCommands = _blocked.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                _ext.SaveConfig();
            };
            var resetBlocked = Link("Reset to defaults");
            resetBlocked.HorizontalAlignment = HorizontalAlignment.Left;
            resetBlocked.Click += (s, e) =>
            {
                _ext.Config.BlockedCommands = McpSettings.DefaultBlockedCommands.ToList();
                _blocked.Text = string.Join(", ", _ext.Config.BlockedCommands);
                _ext.SaveConfig();
            };
            body.Children.Add(_blocked);
            body.Children.Add(resetBlocked);

            body.Children.Add(new TextBlock { Text = "ACTIVITY", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(0, 14, 0, 6) });
            body.Children.Add(_log);

            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new DockPanel();
            root.Children.Add(header);
            root.Children.Add(scroll);
            bool dark = !(TryFindResource("EnableDarkMode") is bool d) || d;
            Content = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)), Child = root };

            BuildToolList();
            Refresh();
            Action onChange = () => Dispatcher.BeginInvoke(new Action(Refresh));
            _ext.StateChanged += onChange;
            Closed += (s, e) => _ext.StateChanged -= onChange;
        }

        private void BuildToolList()
        {
            foreach (var tool in _ext.Tools)
            {
                var mode = new ComboBox { Width = 90, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
                foreach (ToolMode m in Enum.GetValues(typeof(ToolMode))) mode.Items.Add(m);
                mode.SelectedItem = _ext.Config.GetMode(tool);
                AutomationProperties.SetAutomationId(mode, "Tool_" + tool.Name);
                var t = tool;
                mode.SelectionChanged += (s, e) =>
                {
                    if (mode.SelectedItem is ToolMode m) { _ext.Config.SetMode(t, m); _ext.SaveConfig(); }
                };
                _modeBoxes[tool.Name] = mode;

                var text = new TextBlock
                {
                    Inlines =
                    {
                        new Run(tool.Title) { FontWeight = FontWeights.SemiBold },
                        new Run(tool.ReadOnly ? "   reads only" : "   makes changes") { Foreground = tool.ReadOnly ? Brushes.Gray : Brushes.DarkOrange },
                        new LineBreak(),
                        new Run(tool.Description) { FontSize = 12 },
                    },
                    TextWrapping = TextWrapping.Wrap,
                };
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
                DockPanel.SetDock(mode, Dock.Left);
                row.Children.Add(mode);
                row.Children.Add(text);
                _toolList.Children.Add(row);
            }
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
            foreach (var tool in _ext.Tools)
                if (_modeBoxes.TryGetValue(tool.Name, out var box) && !Equals(box.SelectedItem, _ext.Config.GetMode(tool)))
                    box.SelectedItem = _ext.Config.GetMode(tool);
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
