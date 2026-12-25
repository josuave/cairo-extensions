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
        public const string Remove = "M18 6L6 18 M6 6l12 12";

        public static FrameworkElement Create(string geometry, double size)
        {
            var path = new Path
            {
                Data = Geometry.Parse(geometry),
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
