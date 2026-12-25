using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;

namespace CairoDesktop.SystemStats
{
    /// <summary>The menu bar item: network, CPU and memory, with graphs and the show/hide choices in its dropdown.</summary>
    internal sealed class StatsMenu : UserControl
    {
        private const double CardWidth = 260;

        private readonly StatsService _service;
        private readonly MenuItem _root = new MenuItem();
        private readonly Dictionary<Stat, HeaderPart> _header = new Dictionary<Stat, HeaderPart>();
        private readonly Dictionary<Stat, MenuItem> _toggles = new Dictionary<Stat, MenuItem>();
        private readonly Section _cpu = new Section("CPU"), _memory = new Section("MEMORY"), _network = new Section("NETWORK");
        private readonly MenuItem _widget = new MenuItem { Header = "Desktop widget", StaysOpenOnClick = true };
        private bool _subscribed;

        public StatsMenu(StatsService service)
        {
            _service = service;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;
            Style itemStyle = TryFindResource(typeof(MenuItem)) as Style;

            // Network first: menu extras grow to the left, so its changing width doesn't push CPU and memory around.
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (stat, label) in new[] { (Stat.Network, null), (Stat.Cpu, "CPU"), (Stat.Memory, "RAM") })
            {
                var part = new HeaderPart(label);
                _header[stat] = part;
                header.Children.Add(part.Text);
            }
            _root.Header = header;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            var card = new StackPanel { Width = CardWidth, Margin = new Thickness(14, 10, 14, 10) };
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            card.Children.Add(_cpu.Root);
            card.Children.Add(_memory.Root);
            card.Children.Add(_network.Root);
            _network.Root.Margin = new Thickness(0);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            var cardItem = new MenuItem { StaysOpenOnClick = true, Header = card, Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = presenter } };
            _root.Items.Add(cardItem);
            _root.Items.Add(new Separator());

            _widget.Style = itemStyle;
            _widget.Click += (s, e) => _service.Change(x => x.ShowWidget = !x.ShowWidget);
            AutomationProperties.SetAutomationId(_widget, "SystemStatsShowWidget");
            _root.Items.Add(_widget);
            _root.Items.Add(new Separator());
            foreach (var (stat, label) in new[] { (Stat.Cpu, "CPU in menu bar"), (Stat.Memory, "Memory in menu bar"), (Stat.Network, "Network in menu bar") })
            {
                var toggle = new MenuItem { Header = label, StaysOpenOnClick = true, Style = itemStyle };
                toggle.Click += (s, e) => _service.SetShown(stat, !_service.Settings.IsShown(stat));
                AutomationProperties.SetAutomationId(toggle, "SystemStatsShow" + stat);
                _toggles[stat] = toggle;
                _root.Items.Add(toggle);
            }
            _root.Items.Add(new Separator());
            var taskManager = new MenuItem { Header = "Open Task Manager", Style = itemStyle };
            taskManager.Click += (s, e) => OpenTaskManager();
            _root.Items.Add(taskManager);

            _root.SubmenuOpened += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) UpdateCard(); };
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "SystemStatsMenuItem");
            AutomationProperties.SetAutomationId(cardItem, "SystemStatsCard");

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
            UpdateAll();
        }

        // The service outlives the menu bars (they are recreated when displays change), so let go when unloaded.
        private void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on)
            {
                _service.Sampled += OnSampled;
                _service.SettingsChanged += OnSettingsChanged;
                UpdateAll();
            }
            else
            {
                _service.Sampled -= OnSampled;
                _service.SettingsChanged -= OnSettingsChanged;
            }
        }

        private void OnSampled(object sender, EventArgs e)
        {
            UpdateHeader();
            if (_root.IsSubmenuOpen) UpdateCard();
        }

        private void OnSettingsChanged(object sender, EventArgs e) => UpdateAll();

        private void UpdateAll()
        {
            StatsSettings settings = _service.Settings;
            Stat[] shown = _header.Keys.Where(settings.IsShown).ToArray();
            foreach (Stat stat in _header.Keys)
            {
                _header[stat].Text.Visibility = settings.IsShown(stat) ? Visibility.Visible : Visibility.Collapsed;
                _header[stat].Text.Margin = new Thickness(shown.Length > 0 && shown[0] == stat ? 0 : 12, 0, 0, 0);
                _toggles[stat].IsChecked = settings.IsShown(stat);
                _toggles[stat].IsEnabled = !(shown.Length == 1 && shown[0] == stat); // the last one stays
            }
            _widget.IsChecked = settings.ShowWidget;
            UpdateHeader();
            UpdateCard();
        }

        private void UpdateHeader()
        {
            Sample s = _service.History.Latest;
            _header[Stat.Network].Value.Text = s == null ? "↓ -- ↑ --" : "↓ " + Format.Rate(s.DownPerSecond) + "  ↑ " + Format.Rate(s.UpPerSecond);
            _header[Stat.Cpu].Value.Text = s == null ? "--%" : Format.Percent(s.CpuPercent);
            _header[Stat.Memory].Value.Text = s == null ? "--%" : Format.Percent(s.MemoryPercent);
            _root.ToolTip = s == null ? "Measuring..." : "Memory: " + MemoryText(s);
            // Expose what the bar shows to UI Automation (screen readers, tests).
            AutomationProperties.SetName(_root, string.Join("  ", _header.Where(h => _service.Settings.IsShown(h.Key)).Select(h => h.Value.PlainText)));
        }

        private void UpdateCard()
        {
            StatsHistory history = _service.History;
            Sample s = history.Latest;
            if (s == null)
            {
                foreach (Section section in new[] { _cpu, _memory, _network }) section.Value.Text = "Measuring...";
                return;
            }
            _cpu.Value.Text = Format.Percent(s.CpuPercent);
            _cpu.Graph.Show(history.Cpu(), 100);
            _memory.Value.Text = MemoryText(s);
            _memory.Graph.Show(history.Memory(), 100);
            _network.Value.Text = "↓ " + Format.Rate(s.DownPerSecond) + "   ↑ " + Format.Rate(s.UpPerSecond);
            _network.Graph.Show(history.Down(), history.NetworkScale(), history.Up());
        }

        private static string MemoryText(Sample s) => Format.Gigabytes(s.MemoryUsed) + " of " + Format.Gigabytes(s.MemoryTotal);

        private static void OpenTaskManager()
        {
            try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })?.Dispose(); }
            catch { /* blocked by policy, or the UAC prompt was declined */ }
        }

        /// <summary>One stat in the menu bar: a faint label and its value.</summary>
        private sealed class HeaderPart
        {
            private readonly string _label;

            public HeaderPart(string label)
            {
                _label = label;
                if (label != null)
                {
                    // A Run has no opacity of its own, so the label is a nested block.
                    Text.Inlines.Add(new InlineUIContainer(new TextBlock { Text = label + " ", Opacity = 0.65 }) { BaselineAlignment = BaselineAlignment.TextBottom });
                }
                Text.Inlines.Add(Value);
            }

            public TextBlock Text { get; } = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            public Run Value { get; } = new Run();
            public string PlainText => _label == null ? Value.Text : _label + " " + Value.Text;
        }

        /// <summary>One stat in the dropdown: name, current value and a graph of the last two minutes.</summary>
        private sealed class Section
        {
            public Section(string name)
            {
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                DockPanel.SetDock(Value, Dock.Right);
                top.Children.Add(Value);
                top.Children.Add(new TextBlock { Text = name, FontSize = 10, FontWeight = FontWeights.SemiBold, Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
                Root.Children.Add(top);
                Root.Children.Add(Graph);
            }

            public StackPanel Root { get; } = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            public TextBlock Value { get; } = new TextBlock { FontWeight = FontWeights.SemiBold };
            public Sparkline Graph { get; } = new Sparkline();
        }
    }
}
