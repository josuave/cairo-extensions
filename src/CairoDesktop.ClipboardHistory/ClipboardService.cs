using ManagedShell.Common.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>Connects the watcher, the history and the disk. Created and used on the UI thread.</summary>
    internal sealed class ClipboardService : IDisposable
    {
        private readonly ClipStorage _storage;
        private readonly ClipboardWatcher _watcher;
        private Task _saving = Task.CompletedTask;

        public ClipboardService(ClipStorage storage)
        {
            _storage = storage;
            try { History.LoadPins(_storage.LoadPins()); }
            catch (Exception e) { ShellLogger.Warning($"ClipboardHistory: couldn't load pins: {e.Message}"); }
            History.PinsChanged += (s, e) => SavePins();
            _watcher = new ClipboardWatcher(Dispatcher.CurrentDispatcher, History.Add, _storage.Paused);
        }

        public ClipHistory History { get; } = new ClipHistory();

        public event EventHandler PausedChanged;

        public bool Paused
        {
            get => _watcher.Paused;
            set
            {
                _watcher.Paused = value;
                try { _storage.Paused = value; }
                catch (Exception e) { ShellLogger.Warning($"ClipboardHistory: couldn't save the paused state: {e.Message}"); }
                PausedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Copy(ClipEntry entry, bool plainText) => _watcher.Copy(entry, plainText, () => History.Touch(entry));

        private void SavePins()
        {
            ClipEntry[] pins = History.Pinned.ToArray();
            // Off the UI thread (pinned images can be megabytes), one after the other so the last change wins.
            _saving = _saving.ContinueWith(_ =>
            {
                try { _storage.SavePins(pins); }
                catch (Exception e) { ShellLogger.Warning($"ClipboardHistory: couldn't save pins: {e.Message}"); }
            }, TaskScheduler.Default);
        }

        public void Dispose()
        {
            _watcher.Dispose();
            _saving.Wait(TimeSpan.FromSeconds(3));
        }
    }
}
