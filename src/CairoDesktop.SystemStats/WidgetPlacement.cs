using System;

namespace CairoDesktop.SystemStats
{
    /// <summary>Screen pixels.</summary>
    public struct PixelRect
    {
        public int Left, Top, Right, Bottom;

        public PixelRect(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public static class WidgetPlacement
    {
        /// <summary>Moves the widget the least needed to be fully inside the monitor's work area (its top left corner wins if it doesn't fit).</summary>
        public static PixelRect Clamp(PixelRect widget, PixelRect area)
        {
            int left = Math.Max(area.Left, Math.Min(widget.Left, area.Right - widget.Width));
            int top = Math.Max(area.Top, Math.Min(widget.Top, area.Bottom - widget.Height));
            return new PixelRect(left, top, left + widget.Width, top + widget.Height);
        }
    }
}
