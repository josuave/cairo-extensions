using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CairoDesktop.Weather
{
    /// <summary>The desktop widget's content: conditions now and the next hours.</summary>
    internal sealed class WeatherWidget : StackPanel
    {
        private readonly WeatherService _service;

        public WeatherWidget(WeatherService service)
        {
            _service = service;
            Width = 220;
            Loaded += (s, e) => { _service.Changed += OnChanged; Build(); };
            Unloaded += (s, e) => _service.Changed -= OnChanged;
            Build();
        }

        private void OnChanged(object sender, EventArgs e) => Build();

        private void Build()
        {
            Children.Clear();
            Forecast f = _service.Forecast;
            if (_service.State == WeatherState.NoLocation || f == null)
            {
                Children.Add(new TextBlock { Text = _service.Settings.LocationName ?? "Weather", FontSize = 15, FontWeight = FontWeights.SemiBold });
                TextBlock note = Faint(_service.State == WeatherState.NoLocation ? "Right-click and open Settings to pick a place."
                    : _service.State == WeatherState.Error ? _service.Error : "Loading...");
                note.TextWrapping = TextWrapping.Wrap;
                Children.Add(note);
                return;
            }

            var now = new DockPanel();
            FrameworkElement icon = WeatherIcons.Create(WeatherCodes.Icon(f.Code, f.IsDay), 46, 1.6);
            icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Right);
            now.Children.Add(icon);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = _service.Settings.LocationName, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = Format.Temp(f.Temperature), FontSize = 40, FontWeight = FontWeights.Light, Margin = new Thickness(0, -4, 0, -2) });
            now.Children.Add(text);
            Children.Add(now);

            DayPoint today = BarText.Today(f);
            string line = WeatherCodes.Describe(f.Code);
            if (today != null) line += "  ·  H " + Format.Temp(today.High) + "  L " + Format.Temp(today.Low);
            Children.Add(Faint(line));

            // Every 2 hours, like the dropdown.
            DateTime hour = new DateTime(f.Time.Year, f.Time.Month, f.Time.Day, f.Time.Hour, 0, 0);
            HourPoint[] hours = f.Hours.Where(h => h.Time > hour).Where((h, i) => i % 2 == 0).Take(5).ToArray();
            if (hours.Length > 0)
            {
                var strip = new UniformGrid { Rows = 1, Columns = hours.Length, Margin = new Thickness(0, 12, 0, 0) };
                foreach (HourPoint h in hours)
                {
                    var column = new StackPanel();
                    TextBlock time = Faint(Format.Hour(h.Time));
                    time.FontSize = 10;
                    time.HorizontalAlignment = HorizontalAlignment.Center;
                    FrameworkElement small = WeatherIcons.Create(WeatherCodes.Icon(h.Code, h.IsDay), 18, 1.8);
                    small.Margin = new Thickness(0, 4, 0, 3);
                    column.Children.Add(time);
                    column.Children.Add(small);
                    column.Children.Add(new TextBlock { Text = Format.Temp(h.Temperature), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
                    strip.Children.Add(column);
                }
                Children.Add(strip);
            }
            Opacity = _service.State == WeatherState.Error ? 0.6 : 1; // dimmed = stale, like the menu bar
        }

        private static TextBlock Faint(string s) => new TextBlock { Text = s, FontSize = 12, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };
    }
}
