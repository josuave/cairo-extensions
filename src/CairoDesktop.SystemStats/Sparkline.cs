using System;
using System.Windows;
using System.Windows.Media;

namespace CairoDesktop.SystemStats
{
    /// <summary>A small filled line graph in the theme's text color. The newest value is at the right edge.</summary>
    internal sealed class Sparkline : FrameworkElement
    {
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            nameof(Stroke), typeof(Brush), typeof(Sparkline), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        private double[] _values = new double[0];
        private double[] _second;
        private double _max = 100;

        public Sparkline()
        {
            Height = 34;
            SetResourceReference(StrokeProperty, "MenuItemForeground");
        }

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        /// <summary>Color of the second line. Without one it uses <see cref="Stroke"/>, dashed to tell them apart.</summary>
        public Brush SecondStroke { get; set; }

        /// <param name="second">An optional second line, unfilled.</param>
        public void Show(double[] values, double max, double[] second = null)
        {
            _values = values;
            _second = second;
            _max = max;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Stroke == null || w <= 0 || h <= 0) return;

            dc.PushOpacity(0.18);
            dc.DrawLine(new Pen(Stroke, 1), new Point(0, h - 0.5), new Point(w, h - 0.5));
            dc.Pop();
            if (_values.Length < 2) return;

            dc.PushOpacity(0.15);
            dc.DrawGeometry(Stroke, null, Line(_values, w, h, close: true));
            dc.Pop();
            dc.PushOpacity(0.85);
            dc.DrawGeometry(null, new Pen(Stroke, 1.4) { LineJoin = PenLineJoin.Round }, Line(_values, w, h, close: false));
            dc.Pop();
            if (_second == null || _second.Length < 2) return;
            dc.PushOpacity(SecondStroke == null ? 0.6 : 0.85);
            var pen = new Pen(SecondStroke ?? Stroke, 1.2) { LineJoin = PenLineJoin.Round };
            if (SecondStroke == null) pen.DashStyle = new DashStyle(new double[] { 2, 2 }, 0);
            dc.DrawGeometry(null, pen, Line(_second, w, h, close: false));
            dc.Pop();
        }

        private Geometry Line(double[] values, double w, double h, bool close)
        {
            double step = w / (StatsHistory.Capacity - 1), left = w - step * (values.Length - 1);
            Point At(int i) => new Point(left + i * step, 1 + (h - 2) * (1 - Math.Max(0, Math.Min(1, values[i] / _max))));

            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(close ? new Point(left, h) : At(0), close, close);
                for (int i = close ? 0 : 1; i < values.Length; i++) c.LineTo(At(i), true, true);
                if (close) c.LineTo(new Point(w, h), true, true);
            }
            g.Freeze();
            return g;
        }
    }
}
