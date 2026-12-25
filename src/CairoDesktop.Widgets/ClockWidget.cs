using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CairoDesktop.Widgets
{
    /// <summary>The time and date, in the user's Windows formats.</summary>
    internal sealed class ClockWidget : StackPanel
    {
        private readonly TextBlock _time = new TextBlock { FontSize = 46, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -10, 0, 0) };
        private readonly TextBlock _date = new TextBlock { FontSize = 13, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };

        public ClockWidget()
        {
            Width = 220;
            Children.Add(_time);
            Children.Add(_date);
            _timer.Tick += (s, e) => Update();
            Loaded += (s, e) => _timer.Start();
            Unloaded += (s, e) => _timer.Stop();
            Update();
        }

        private void Update()
        {
            DateTime now = DateTime.Now;
            _time.Text = now.ToString("t", CultureInfo.CurrentCulture);
            _date.Text = now.ToString("dddd, ", CultureInfo.CurrentCulture) + now.ToString("M", CultureInfo.CurrentCulture);
        }
    }
}
