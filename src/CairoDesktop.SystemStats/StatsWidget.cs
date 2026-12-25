using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CairoDesktop.SystemStats
{
    /// <summary>The desktop widget's content: CPU and memory rings over a network graph.</summary>
    internal sealed class StatsWidget : StackPanel
    {
        private static readonly Brush CpuBrush = Frozen(0x3F, 0xA7, 0xF5);
        private static readonly Brush MemoryBrush = Frozen(0xA0, 0x6B, 0xF0);
        private static readonly Brush DownBrush = Frozen(0x2F, 0xB9, 0x8A);
        private static readonly Brush UpBrush = Frozen(0xF0, 0x9A, 0x3E);

        private readonly StatsService _service;
        private readonly Gauge _cpu = new Gauge("CPU", CpuBrush), _memory = new Gauge("RAM", MemoryBrush);
        private readonly TextBlock _memoryDetail = new TextBlock { FontSize = 11, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        private readonly TextBlock _down = new TextBlock { Text = "--" }, _up = new TextBlock { Text = "--" };
        private readonly Sparkline _network = new Sparkline { Height = 44, Stroke = DownBrush, SecondStroke = UpBrush, Margin = new Thickness(0, 6, 0, 0) };

        public StatsWidget(StatsService service)
        {
            _service = service;
            Width = 220;

            var gauges = new Grid();
            gauges.ColumnDefinitions.Add(new ColumnDefinition());
            gauges.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(_memory.Root, 1);
            gauges.Children.Add(_cpu.Root);
            gauges.Children.Add(_memory.Root);

            var rates = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            FrameworkElement up = Rate("↑ ", _up, UpBrush);
            DockPanel.SetDock(up, Dock.Right);
            rates.Children.Add(up);
            rates.Children.Add(Rate("↓ ", _down, DownBrush));

            Children.Add(gauges);
            Children.Add(_memoryDetail);
            Children.Add(rates);
            Children.Add(_network);

            Loaded += (s, e) => { _service.Sampled += OnSampled; Update(); };
            Unloaded += (s, e) => _service.Sampled -= OnSampled;
        }

        private void OnSampled(object sender, EventArgs e) => Update();

        private void Update()
        {
            Sample s = _service.History.Latest;
            if (s == null) return;
            _cpu.Show(s.CpuPercent);
            _memory.Show(s.MemoryPercent);
            _memoryDetail.Text = Format.Gigabytes(s.MemoryUsed) + " of " + Format.Gigabytes(s.MemoryTotal) + " in use";
            _down.Text = Format.Rate(s.DownPerSecond);
            _up.Text = Format.Rate(s.UpPerSecond);
            _network.Show(_service.History.Down(), _service.History.NetworkScale(), _service.History.Up());
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static FrameworkElement Rate(string arrow, TextBlock value, Brush brush)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = arrow, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = brush });
            value.FontSize = 13;
            row.Children.Add(value);
            return row;
        }

        /// <summary>A ring with its number and name in the middle.</summary>
        private sealed class Gauge
        {
            private readonly RingGauge _ring;
            private readonly TextBlock _value = new TextBlock { Text = "--", FontSize = 22, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center };

            public Gauge(string name, Brush brush)
            {
                _ring = new RingGauge(brush);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(_value);
                text.Children.Add(new TextBlock { Text = name, FontSize = 10, FontWeight = FontWeights.SemiBold, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center });
                Root.Children.Add(_ring);
                Root.Children.Add(text);
            }

            public Grid Root { get; } = new Grid { Width = 96, Height = 96 };

            public void Show(double percent)
            {
                _value.Text = Format.Percent(percent);
                _ring.GlideTo(percent);
            }
        }
    }
}
