using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CairoDesktop.Weather
{
    /// <summary>
    /// Line icons drawn as WPF paths in a 24x24 box, stroked with the surrounding text color so they follow the theme.
    /// Geometry from Lucide (https://lucide.dev, ISC license).
    /// </summary>
    internal static class WeatherIcons
    {
        private const string CloudBase = "M4 14.899A7 7 0 1 1 15.71 8h1.79a4.5 4.5 0 0 1 2.5 8.242";

        private static readonly Dictionary<IconKind, string[]> Paths = new Dictionary<IconKind, string[]>
        {
            [IconKind.Sun] = new[] { "M16 12A4 4 0 1 1 8 12A4 4 0 1 1 16 12Z", "M12 2v2", "M12 20v2", "M4.93 4.93l1.41 1.41", "M17.66 17.66l1.41 1.41",
                                     "M2 12h2", "M20 12h2", "M6.34 17.66l-1.41 1.41", "M19.07 4.93l-1.41 1.41" },
            [IconKind.Moon] = new[] { "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z" },
            [IconKind.PartlyDay] = new[] { "M12 2v2", "M4.93 4.93l1.41 1.41", "M20 12h2", "M19.07 4.93l-1.41 1.41",
                                           "M15.947 12.65a4 4 0 0 0-5.925-4.128", "M13 22H7a5 5 0 1 1 4.9-6H13a3 3 0 0 1 0 6Z" },
            [IconKind.PartlyNight] = new[] { "M13 16a3 3 0 1 1 0 6H7a5 5 0 1 1 4.9-6Z", "M10.1 9A6 6 0 0 1 16 4a4 4 0 0 0 6 6 6 6 0 0 1-3 5.197" },
            [IconKind.Cloud] = new[] { "M17.5 19H9a7 7 0 1 1 6.71-9h1.79a4.5 4.5 0 1 1 0 9Z" },
            [IconKind.Fog] = new[] { CloudBase, "M16 17H7", "M17 21H9" },
            [IconKind.Drizzle] = new[] { CloudBase, "M8 19v1", "M8 14v1", "M16 19v1", "M16 14v1", "M12 21v1", "M12 16v1" },
            [IconKind.Rain] = new[] { CloudBase, "M16 14v6", "M8 14v6", "M12 16v6" },
            [IconKind.Snow] = new[] { CloudBase, "M8 15h.01", "M8 19h.01", "M12 17h.01", "M12 21h.01", "M16 15h.01", "M16 19h.01" },
            [IconKind.Storm] = new[] { "M6 16.326A7 7 0 1 1 15.71 8h1.79a4.5 4.5 0 0 1 .5 8.973", "M13 12l-3 5h4l-3 5" },
        };

        private static readonly Dictionary<IconKind, Geometry> Cache = new Dictionary<IconKind, Geometry>();

        private static Geometry GeometryFor(IconKind kind)
        {
            if (Cache.TryGetValue(kind, out Geometry g)) return g;
            var group = new GeometryGroup();
            foreach (string p in Paths[kind]) group.Children.Add(Geometry.Parse(p));
            group.Freeze();
            Cache[kind] = group;
            return group;
        }

        /// <summary>An icon whose stroke follows the inherited TextElement.Foreground (via a TextBlock-like binding).</summary>
        public static FrameworkElement Create(IconKind kind, double size, double strokeWidth = 2)
        {
            var path = new Path
            {
                Data = GeometryFor(kind),
                StrokeThickness = strokeWidth,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 24,
                Height = 24,
                Stretch = Stretch.None,
                SnapsToDevicePixels = true,
            };
            // Track the text color of whatever contains the icon (menu header, dropdown, window).
            var host = new ContentControl { Width = size, Height = size, Focusable = false, IsTabStop = false };
            path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { Source = host });
            host.Content = new Viewbox { Child = path, Stretch = Stretch.Uniform };
            return host;
        }
    }
}
