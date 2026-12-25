using ManagedShell.Common.Logging;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// Reads and writes the clipboard on its own STA thread. The app that owns the clipboard can take seconds to hand over
    /// its data (or hang), and Cairo's UI thread is the user's shell, so it must never wait for that.
    /// </summary>
    internal sealed class ClipboardWatcher : IDisposable
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        /// <summary>Marks what we put on the clipboard ourselves, so it isn't recorded as a new copy.</summary>
        private const string OwnFormat = "CairoClipboardHistoryEntry";
        private const int MaxTextLength = 1000000;
        private const int MaxImageBytes = 20 * 1024 * 1024;
        private const int MaxAttempts = 5;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();

        private readonly Dispatcher _ui;
        private readonly Action<ClipEntry> _captured;
        private Dispatcher _dispatcher;
        private HwndSource _window;
        private DispatcherTimer _timer;
        private int _attempt;
        private volatile bool _paused;
        private volatile bool _disposed;

        /// <param name="captured">Called on <paramref name="ui"/> with each new copy.</param>
        public ClipboardWatcher(Dispatcher ui, Action<ClipEntry> captured, bool paused)
        {
            _ui = ui;
            _captured = captured;
            _paused = paused;
            using (var ready = new ManualResetEventSlim())
            {
                var thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Clipboard history" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                ready.Wait();
            }
        }

        public bool Paused
        {
            get => _paused;
            set => _paused = value;
        }

        private void Run(ManualResetEventSlim ready)
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            try
            {
                // A copy often arrives as several updates in a row; wait for them to settle.
                _timer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher);
                _timer.Tick += (s, e) => Capture();
                _window = new HwndSource(new HwndSourceParameters("CairoClipboardHistory") { ParentWindow = HWND_MESSAGE, WindowStyle = 0, Width = 0, Height = 0 });
                _window.AddHook(WndProc);
                if (!AddClipboardFormatListener(_window.Handle))
                    ShellLogger.Error($"ClipboardHistory: can't listen to the clipboard (error {Marshal.GetLastWin32Error()})");
                Dispatcher.Run();
            }
            catch (Exception e)
            {
                // An exception that leaves a thread would take Cairo down with it.
                ShellLogger.Error($"ClipboardHistory: stopped: {e.Message}");
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_CLIPBOARDUPDATE)
            {
                handled = true;
                _timer.Stop();
                if (!_paused)
                {
                    _attempt = 0;
                    Schedule(50);
                }
            }
            return IntPtr.Zero;
        }

        private void Schedule(int ms)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(ms);
            _timer.Start();
        }

        private void Capture()
        {
            _timer.Stop();
            if (_paused || _disposed) return;
            try
            {
                uint before = GetClipboardSequenceNumber();
                ClipEntry entry = Read(Clipboard.GetDataObject());
                // If the clipboard changed meanwhile, the privacy check and the content may be from different copies.
                // (An app rendering its data on demand counts as a change too, so look again rather than give up.)
                if (before == GetClipboardSequenceNumber())
                {
                    if (entry != null) _ui.BeginInvoke(new Action(() => { if (!_paused && !_disposed) _captured(entry); }));
                    return;
                }
            }
            catch (Exception e)
            {
                // Usually another app has the clipboard open.
                if (_attempt + 1 >= MaxAttempts) ShellLogger.Warning($"ClipboardHistory: couldn't read a copy: {e.GetType().Name}");
            }
            if (++_attempt < MaxAttempts) Schedule(100 * _attempt);
        }

        private static ClipEntry Read(IDataObject data)
        {
            if (data == null || data.GetDataPresent(OwnFormat, false)) return null;
            if (!ClipboardPrivacy.MayRecord(f => data.GetDataPresent(f, false), f => ReadBytes(data, f))) return null;

            if (data.GetDataPresent(DataFormats.FileDrop, false))
            {
                var files = new ClipEntry { Kind = ClipKind.Files, Files = data.GetData(DataFormats.FileDrop, false) as string[] };
                return files.IsValid ? files : null;
            }

            // Before images: spreadsheets and Word offer a picture of the text as well.
            if (data.GetDataPresent(DataFormats.UnicodeText, true) && data.GetData(DataFormats.UnicodeText, true) is string text
                && !string.IsNullOrWhiteSpace(text))
            {
                if (text.Length > MaxTextLength) return null;
                return new ClipEntry { Kind = ClipKind.Text, Text = text, Html = ReadFormatted(data, DataFormats.Html), Rtf = ReadFormatted(data, DataFormats.Rtf) };
            }

            return ReadImage(data);
        }

        private static string ReadFormatted(IDataObject data, string format)
        {
            if (!data.GetDataPresent(format, false)) return null;
            string s = data.GetData(format, false) as string;
            return string.IsNullOrEmpty(s) || s.Length > MaxTextLength ? null : s;
        }

        private static ClipEntry ReadImage(IDataObject data)
        {
            // Browsers and image editors offer PNG, which keeps transparency; the bitmap formats often lose or garble it.
            byte[] png = data.GetDataPresent("PNG", false) ? ReadBytes(data, "PNG") : null;
            if (png == null)
            {
                if (!data.GetDataPresent(DataFormats.Bitmap, true) || !(data.GetData(DataFormats.Bitmap, true) is BitmapSource bitmap)) return null;
                // Many apps leave the alpha channel zeroed, which would make the whole image invisible. Drop it.
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr32, null, 0)));
                using (var stream = new MemoryStream())
                {
                    encoder.Save(stream);
                    png = stream.ToArray();
                }
            }
            if (png.Length == 0 || png.Length > MaxImageBytes) return null;

            var entry = new ClipEntry { Kind = ClipKind.Image, Png = png };
            using (var stream = new MemoryStream(png))
            {
                BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                entry.Width = frame.PixelWidth;
                entry.Height = frame.PixelHeight;
            }
            entry.Thumbnail = CreateThumbnail(entry);
            return entry;
        }

        public static BitmapSource CreateThumbnail(ClipEntry entry)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(entry.Png);
            // Twice the size shown, so it stays sharp on high-DPI screens. Limit whichever side is longer.
            if (entry.Width > entry.Height * 4) image.DecodePixelWidth = Math.Min(entry.Width, 600);
            else image.DecodePixelHeight = Math.Min(entry.Height, 128);
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static byte[] ReadBytes(IDataObject data, string format)
        {
            object value = data.GetData(format, false);
            if (value is byte[] bytes) return bytes;
            if (value is MemoryStream stream) return stream.ToArray();
            return null;
        }

        /// <summary>Puts an entry back on the clipboard, then calls <paramref name="done"/> on the UI thread if it worked.</summary>
        public void Copy(ClipEntry entry, bool plainText, Action done)
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    // True: the data stays available after Cairo exits.
                    Clipboard.SetDataObject(ToDataObject(entry, plainText), true);
                    _ui.BeginInvoke(done);
                }
                catch (Exception e)
                {
                    ShellLogger.Warning($"ClipboardHistory: couldn't copy: {e.GetType().Name}");
                }
            }));
        }

        internal static DataObject ToDataObject(ClipEntry entry, bool plainText)
        {
            var data = new DataObject();
            switch (entry.Kind)
            {
                case ClipKind.Text:
                    data.SetText(entry.Text, TextDataFormat.UnicodeText);
                    if (!plainText && entry.Html != null) data.SetText(entry.Html, TextDataFormat.Html);
                    if (!plainText && entry.Rtf != null) data.SetText(entry.Rtf, TextDataFormat.Rtf);
                    break;
                case ClipKind.Files:
                    var files = new System.Collections.Specialized.StringCollection();
                    files.AddRange(entry.Files);
                    data.SetFileDropList(files);
                    break;
                default:
                    data.SetData("PNG", new MemoryStream(entry.Png), false);
                    data.SetImage(BitmapFrame.Create(new MemoryStream(entry.Png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                    break;
            }
            data.SetData(OwnFormat, new MemoryStream(new byte[] { 1 }), false);
            return data;
        }

        public void Dispose()
        {
            _disposed = true;
            _dispatcher.BeginInvoke(new Action(() =>
            {
                _timer?.Stop();
                if (_window != null)
                {
                    RemoveClipboardFormatListener(_window.Handle);
                    _window.Dispose();
                }
                _dispatcher.InvokeShutdown();
            }));
        }
    }
}
