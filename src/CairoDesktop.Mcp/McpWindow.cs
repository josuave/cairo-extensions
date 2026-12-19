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
            foreach (var b in new[] { copyCode, copyDesktop, newToken }) { b.Margin = new Thickness(0, 0, 8, 6); connect.Children.Add(b); }
            body.Children.Add(connect);

            body.Children.Add(new TextBlock { Text = "TOOLS", Style = (Style)Resources["TmSectionLabel"] });
            body.Children.Add(new TextBlock { Text = "Claude can only see and use the tools that are checked.", Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(_toolList);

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
                var box = new CheckBox
                {
                    IsChecked = _ext.Config.IsToolEnabled(tool.Name),
                    Margin = new Thickness(0, 3, 0, 3),
                    Content = new TextBlock
                    {
                        Inlines =
                        {
                            new Run(tool.Title) { FontWeight = FontWeights.SemiBold },
                            new Run(tool.ReadOnly ? "   reads only" : "   makes changes") { Foreground = tool.ReadOnly ? Brushes.Gray : Brushes.DarkOrange },
                            new LineBreak(),
                            new Run(tool.Description) { FontSize = 12 },
                        },
                        TextWrapping = TextWrapping.Wrap,
                    },
                };
                box.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
                AutomationProperties.SetAutomationId(box, "Tool_" + tool.Name);
                string name = tool.Name;
                box.Checked += (s, e) => { _ext.Config.DisabledTools.Remove(name); _ext.SaveConfig(); };
                box.Unchecked += (s, e) => { if (!_ext.Config.DisabledTools.Contains(name)) _ext.Config.DisabledTools.Add(name); _ext.SaveConfig(); };
                _toolList.Children.Add(box);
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
                    ? "Only programs on this PC that have the token can connect. Copy a command below to connect Claude."
                    : "Turn the server on to let Claude (or any MCP client) on this PC use Cairo through the tools checked below.");
            lock (_ext.Activity) _log.Text = string.Join(Environment.NewLine, _ext.Activity);
            _log.ScrollToEnd();
        }

        private string DesktopConfig() =>
            "{\n  \"mcpServers\": {\n    \"cairo\": {\n      \"command\": \"npx\",\n" +
            $"      \"args\": [\"-y\", \"mcp-remote\", \"{_ext.Server.Url}\", \"--header\", \"Authorization: Bearer ${{CAIRO_MCP_TOKEN}}\"],\n" +
            $"      \"env\": {{ \"CAIRO_MCP_TOKEN\": \"{_ext.Token}\" }}\n    }}\n  }}\n}}";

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
