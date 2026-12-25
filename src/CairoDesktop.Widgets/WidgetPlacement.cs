using System;
using System.Collections.Generic;
using System.Linq;

namespace CairoDesktop.Widgets
{
    /// <summary>Screen pixels. Laid out like Win32's RECT.</summary>
    public struct PixelRect
    {
        public int Left, Top, Right, Bottom;

        public PixelRect(int left, int top, int width, int height)
        {
            Left = left;
            Top = top;
            Right = left + width;
            Bottom = top + height;
        }

        public int Width => Right - Left;
        public int Height => Bottom - Top;

        /// <summary>Whether they overlap or are closer than the gap.</summary>
        public bool Near(PixelRect other, int gap) =>
            Left < other.Right + gap && other.Left < Right + gap && Top < other.Bottom + gap && other.Top < Bottom + gap;
    }

    public static class WidgetPlacement
    {
        /// <summary>Moves the widget the least needed to be fully inside the area (its top left corner wins if it doesn't fit).</summary>
        public static PixelRect Clamp(PixelRect widget, PixelRect area) => new PixelRect(
            Math.Max(area.Left, Math.Min(widget.Left, area.Right - widget.Width)),
            Math.Max(area.Top, Math.Min(widget.Top, area.Bottom - widget.Height)),
            widget.Width, widget.Height);

        /// <summary>The first free spot for a new widget: down from the top right, then the next column to the left.</summary>
        public static PixelRect FirstFree(int width, int height, PixelRect area, IReadOnlyCollection<PixelRect> taken, int margin, int gap)
        {
            var corner = new PixelRect(area.Right - margin - width, area.Top + margin, width, height);
            PixelRect spot = corner;
            int nextColumn = spot.Left;
            while (spot.Left >= area.Left + margin)
            {
                List<PixelRect> blockers = taken.Where(t => t.Near(spot, gap)).ToList();
                if (blockers.Count == 0 && spot.Bottom <= area.Bottom - margin) return spot;
                if (blockers.Count > 0)
                {
                    nextColumn = Math.Min(nextColumn, blockers.Min(b => b.Left) - gap - width);
                    spot = new PixelRect(spot.Left, blockers.Max(b => b.Bottom) + gap, width, height);
                }
                if (spot.Bottom > area.Bottom - margin)
                {
                    if (nextColumn >= spot.Left) break; // doesn't fit even in an empty column
                    spot = new PixelRect(nextColumn, corner.Top, width, height);
                }
            }
            return Clamp(corner, area);
        }

        /// <summary>
        /// Lines a dropped widget up with whatever edge is within reach: the area's margins, another widget's edges, or a gap beside it.
        /// </summary>
        public static PixelRect Snap(PixelRect widget, PixelRect area, IReadOnlyCollection<PixelRect> others, int margin, int gap, int reach)
        {
            var x = new List<int> { area.Left + margin, area.Right - margin - widget.Width };
            var y = new List<int> { area.Top + margin, area.Bottom - margin - widget.Height };
            foreach (PixelRect o in others)
            {
                x.AddRange(new[] { o.Left, o.Right - widget.Width, o.Right + gap, o.Left - gap - widget.Width });
                y.AddRange(new[] { o.Top, o.Bottom - widget.Height, o.Bottom + gap, o.Top - gap - widget.Height });
            }
            return new PixelRect(Nearest(widget.Left, x, reach), Nearest(widget.Top, y, reach), widget.Width, widget.Height);
        }

        /// <summary>Where a widget goes when its size changed: it keeps the side that is closer to the edge of the area.</summary>
        public static PixelRect Resize(PixelRect before, int width, int height, PixelRect area)
        {
            bool rightSide = before.Left - area.Left > area.Right - before.Right;
            return Clamp(new PixelRect(rightSide ? before.Right - width : before.Left, before.Top, width, height), area);
        }

        /// <summary>Pushes down the widgets that one grew into, and those they are pushed into. Returns every other widget's spot, in the same order.</summary>
        public static PixelRect[] MakeRoom(PixelRect grown, IReadOnlyList<PixelRect> others, PixelRect area, int gap)
        {
            PixelRect[] spots = others.ToArray();
            var settled = new List<PixelRect> { grown };
            foreach (int i in Enumerable.Range(0, spots.Length).Where(i => spots[i].Top >= grown.Top).OrderBy(i => spots[i].Top))
            {
                List<PixelRect> blockers = settled.Where(s => s.Near(spots[i], gap)).ToList();
                if (blockers.Count > 0)
                    spots[i] = Clamp(new PixelRect(spots[i].Left, blockers.Max(b => b.Bottom) + gap, spots[i].Width, spots[i].Height), area);
                settled.Add(spots[i]);
            }
            return spots;
        }

        private static int Nearest(int value, List<int> lines, int reach)
        {
            int best = lines.OrderBy(l => Math.Abs(l - value)).First();
            return Math.Abs(best - value) <= reach ? best : value;
        }
    }
}
