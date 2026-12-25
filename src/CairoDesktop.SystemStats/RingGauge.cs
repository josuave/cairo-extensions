using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CairoDesktop.SystemStats
{
    /// <summary>A ring that fills clockwise from the top. New values glide in.</summary>
    internal sealed class RingGauge : FrameworkElement
    {
        private const double Thickness = 7;

        public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
            nameof(Percent), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
            nameof(Track), typeof(Brush), typeof(RingGauge), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly Pen _fill;

        public RingGauge(Brush fill)
        {
            _fill = new Pen(fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _fill.Freeze();
            SetResourceReference(TrackProperty, "MenuItemForeground");
        }

        public double Percent
        {
            get => (double)GetValue(PercentProperty);
            set => SetValue(PercentProperty, value);
        }

        public Brush Track
        {
            get => (Brush)GetValue(TrackProperty);
            set => SetValue(TrackProperty, value);
        }

        public void GlideTo(double percent)
        {
            var glide = new DoubleAnimation(Math.Max(0, Math.Min(100, percent)), TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Timeline.SetDesiredFrameRate(glide, 30); // smooth enough, and a stats widget shouldn't show up in its own CPU number
            BeginAnimation(PercentProperty, glide);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            double radius = Math.Min(ActualWidth, ActualHeight) / 2 - Thickness / 2;
            if (radius <= 0) return;

            dc.PushOpacity(0.14);
            dc.DrawEllipse(null, new Pen(Track, Thickness), center, radius, radius);
            dc.Pop();
            if (Percent < 0.5) return;
            if (Percent > 99.9)
            {
                dc.DrawEllipse(null, _fill, center, radius, radius); // an arc can't end where it starts
                return;
            }

            double angle = Percent / 100 * 2 * Math.PI;
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            var arc = new StreamGeometry();
            using (StreamGeometryContext c = arc.Open())
            {
                c.BeginFigure(new Point(center.X, center.Y - radius), false, false);
                c.ArcTo(end, new Size(radius, radius), 0, Percent > 50, SweepDirection.Clockwise, true, false);
            }
            arc.Freeze();
            dc.DrawGeometry(null, _fill, arc);
        }
    }
}
