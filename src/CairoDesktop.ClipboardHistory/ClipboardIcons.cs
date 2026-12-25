using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// Line icons drawn as WPF paths in a 24x24 box, stroked with the surrounding text color so they follow the theme.
    /// Geometry from Lucide (https://lucide.dev, ISC license).
    /// </summary>
    internal static class ClipboardIcons
    {
        public const string Clipboard = "M9 2h6a1 1 0 0 1 1 1v2a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1Z "
            + "M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2";
        public const string Pin = "M12 17v5 M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.76"
            + "a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1z";
        /// <summary>Fits inside <see cref="Clipboard"/>.</summary>
        public const string InnerCheck = "M9 14l2 2l4-4";
        public const string Check = "M20 6L9 17l-5-5";
        public const string Text = "M17 6H3 M21 12H3 M15 18H3";
        public const string Globe = "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20Z M12 2a14.5 14.5 0 0 0 0 20a14.5 14.5 0 0 0 0-20 M2 12h20";
        public const string Mail = "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z M22 7l-8.97 5.7a1.94 1.94 0 0 1-2.06 0L2 7";
        public const string Code = "M16 18l6-6l-6-6 M8 6l-6 6l6 6";
        public const string File = "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4";
        public const string Pause = "M9 5v14 M15 5v14";
        public const string Play = "M6 4l14 8l-14 8Z";
        public const string Trash = "M3 6h18 M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2";
        public const string Remove = "M18 6L6 18 M6 6l12 12";

        public static FrameworkElement Create(string geometry, double size) => Create(Geometry.Parse(geometry), size);

        public static FrameworkElement Create(Geometry geometry, double size)
        {
            var path = new Path
            {
                Data = geometry,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 24,
                Height = 24,
            };
            var host = new ContentControl { Width = size, Height = size, Focusable = false, IsTabStop = false };
            path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { Source = host });
            host.Content = new Viewbox { Child = path };
            return host;
        }
    }
}
