using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>Drags an entry into another app, with a small picture of it following the pointer.</summary>
    internal static class ClipDrag
    {
        private const int VK_LBUTTON = 1, VK_RBUTTON = 2;

        /// <summary>The physical button, whichever window its messages go to. Negative while it is down.</summary>
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        /// <summary>
        /// Returns when the drag is over. Copy is the only effect offered: a target must not be able to move the original file.
        /// </summary>
        /// <param name="source">Must outlive the drag, so nothing inside the dropdown.</param>
        public static void Run(UIElement source, ClipEntry entry, bool plainText, FrameworkElement picture)
        {
            DataObject data = ToDataObject(entry, plainText);
            using (var ghost = new Ghost(picture))
            {
                GiveFeedbackEventHandler follow = (s, e) => ghost.Follow();
                source.GiveFeedback += follow;
                source.QueryContinueDrag += DropWhenReleased;
                try { DragDrop.DoDragDrop(source, data, DragDropEffects.Copy); }
                finally
                {
                    source.QueryContinueDrag -= DropWhenReleased;
                    source.GiveFeedback -= follow;
                }
            }
        }

        /// <summary>
        /// Started from the dropdown, the drag gets no more mouse messages once the pointer is over another app's window. Windows
        /// would never notice the release there and drag on forever, so look at the button itself.
        /// </summary>
        private static void DropWhenReleased(object sender, QueryContinueDragEventArgs e)
        {
            if (e.EscapePressed || GetAsyncKeyState(SystemParameters.SwapButtons ? VK_RBUTTON : VK_LBUTTON) < 0) return;
            e.Action = DragAction.Drop;
            e.Handled = true;
        }

        private static DataObject ToDataObject(ClipEntry entry, bool plainText)
        {
            if (entry.Kind != ClipKind.Image) return ClipboardWatcher.ToDataObject(entry, plainText);
            var data = new DataObject();
            string name = VirtualFile.ImageName(entry.CopiedUtc.ToLocalTime());
            data.SetData(VirtualFile.DescriptorFormat, new MemoryStream(VirtualFile.Descriptor(name, entry.Png.Length)), false);
            data.SetData(VirtualFile.ContentsFormat, new MemoryStream(entry.Png), false);
            data.SetData("PNG", new MemoryStream(entry.Png), false);
            // Not decoded until a target asks for it: this is the shell's UI thread.
            data.SetImage(BitmapFrame.Create(new MemoryStream(entry.Png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand));
            return data;
        }

        /// <summary>A window that follows the pointer and that the mouse (and so the drop) goes straight through.</summary>
        private sealed class Ghost : IDisposable
        {
            private const int GWL_EXSTYLE = -20;
            private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
            private const int Offset = 18;

            [StructLayout(LayoutKind.Sequential)]
            private struct POINT { public int X, Y; }

            [DllImport("user32.dll")]
            private static extern bool GetCursorPos(out POINT point);
            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
            [DllImport("user32.dll")]
            private static extern int GetWindowLong(IntPtr hwnd, int index);
            [DllImport("user32.dll")]
            private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

            private readonly Window _window;
            private readonly IntPtr _handle;

            public Ghost(FrameworkElement picture)
            {
                _window = new Window
                {
                    Title = "Clipboard drag",
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Focusable = false,
                    IsHitTestVisible = false,
                    Topmost = true,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    Content = picture,
                };
                try
                {
                    _handle = new WindowInteropHelper(_window).EnsureHandle();
                    SetWindowLong(_handle, GWL_EXSTYLE, GetWindowLong(_handle, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                    _window.Show();
                    Follow();
                    Motion.DriftIn(picture, 0);
                }
                catch
                {
                    _window.Close();
                    throw;
                }
            }

            public void Follow()
            {
                if (GetCursorPos(out POINT p))
                    SetWindowPos(_handle, IntPtr.Zero, p.X + Offset, p.Y + Offset, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }

            public void Dispose() => _window.Close();
        }
    }
}
