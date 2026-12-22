using CairoDesktop.ManagerCommon;
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace CairoDesktop.Mcp
{
    /// <summary>"Claude wants to ..." popup for tools set to Ask. Closes as Deny after a timeout.</summary>
    internal sealed class ConfirmWindow : Window
    {
        private readonly CheckBox _always;
        private readonly DispatcherTimer _timer;
        private int _secondsLeft;
        private readonly Button _deny;

        public bool Approved { get; private set; }
        public bool AlwaysAllow => _always.IsChecked == true;

        public ConfirmWindow(McpTool tool, string summary, string argumentsText, int timeoutSeconds)
        {
            Title = "Cairo MCP: allow action?";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            ShowInTaskbar = true;
            // Don't take keyboard focus: keys the user is typing elsewhere must not land on Allow or the checkbox.
            ShowActivated = false;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");

            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock { Text = "An MCP client wants to:", Opacity = 0.75 });
            panel.Children.Add(new TextBlock { Text = tool.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 8) });
            panel.Children.Add(new TextBlock { Text = tool.Description, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 8) });
            if (!string.IsNullOrWhiteSpace(summary))
                panel.Children.Add(new TextBlock { Text = summary, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            if (!string.IsNullOrWhiteSpace(argumentsText) && argumentsText.Trim() != "{}")
            {
                panel.Children.Add(new TextBox
                {
                    Text = argumentsText,
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 180,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = new FontFamily("Consolas"),
                    Style = (Style)Resources["TmTextBox"],
                    Margin = new Thickness(0, 0, 0, 10),
                });
            }

            _always = new CheckBox { Content = "Always allow this tool", Margin = new Thickness(0, 0, 0, 14) };
            _always.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            AutomationProperties.SetAutomationId(_always, "ConfirmAlways");
            panel.Children.Add(_always);

            var allow = new Button { Content = "Allow", Style = (Style)Resources["TmButton"], Margin = new Thickness(0, 0, 8, 0) };
            AutomationProperties.SetAutomationId(allow, "ConfirmAllow");
            allow.Click += (s, e) => { Approved = true; Close(); };
            // Deny is the safe choice, so it's the prominent button as well as the Enter/Esc default.
            _deny = new Button { Style = (Style)Resources["TmAccentButton"], IsCancel = true, IsDefault = true };
            AutomationProperties.SetAutomationId(_deny, "ConfirmDeny");
            _deny.Click += (s, e) => Close();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(allow);
            buttons.Children.Add(_deny);
            panel.Children.Add(buttons);

            bool dark = !(TryFindResource("EnableDarkMode") is bool d) || d;
            McpStyles.Apply(this, dark);
            Content = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)), Child = panel };

            _secondsLeft = timeoutSeconds;
            UpdateDenyText();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (s, e) =>
            {
                if (--_secondsLeft <= 0) Close();
                else UpdateDenyText();
            };
            Loaded += (s, e) => _timer.Start();
            Closed += (s, e) => _timer.Stop();
        }

        private void UpdateDenyText() => _deny.Content = $"Deny ({_secondsLeft})";
    }
}
