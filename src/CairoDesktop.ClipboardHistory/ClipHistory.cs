using System;
using System.Collections.Generic;
using System.Linq;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>The list behind the dropdown. Used from the UI thread only.</summary>
    public sealed class ClipHistory
    {
        public const int MaxEntries = 200;
        public const long MaxBytes = 64L * 1024 * 1024;

        private readonly List<ClipEntry> _pinned = new List<ClipEntry>();
        private readonly List<ClipEntry> _recent = new List<ClipEntry>(); // newest first
        private readonly int _maxEntries;
        private readonly long _maxBytes;

        public ClipHistory(int maxEntries = MaxEntries, long maxBytes = MaxBytes)
        {
            _maxEntries = maxEntries;
            _maxBytes = maxBytes;
        }

        public event EventHandler Changed;
        /// <summary>Something was copied, in another app or from the list. Never raised for copies that were skipped as private.</summary>
        public event EventHandler Copied;
        /// <summary>The set of pinned entries changed, so what is saved on disk is out of date.</summary>
        public event EventHandler PinsChanged;

        public IReadOnlyList<ClipEntry> Pinned => _pinned;
        public IReadOnlyList<ClipEntry> Recent => _recent;

        public void LoadPins(IEnumerable<ClipEntry> pins)
        {
            foreach (ClipEntry p in pins)
            {
                p.Pinned = true;
                _pinned.Add(p);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Adds a new copy at the top. A repeat of something already listed moves up instead of duplicating.</summary>
        public void Add(ClipEntry entry)
        {
            ClipEntry pin = _pinned.FirstOrDefault(p => p.SameContent(entry));
            if (pin != null)
            {
                pin.CopiedUtc = entry.CopiedUtc;
            }
            else
            {
                _recent.RemoveAll(r => r.SameContent(entry));
                _recent.Insert(0, entry);
                Trim();
            }
            Changed?.Invoke(this, EventArgs.Empty);
            Copied?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The entry was copied again from the list.</summary>
        public void Touch(ClipEntry entry)
        {
            entry.CopiedUtc = DateTime.UtcNow;
            if (_recent.Remove(entry)) _recent.Insert(0, entry);
            Changed?.Invoke(this, EventArgs.Empty);
            Copied?.Invoke(this, EventArgs.Empty);
        }

        public void SetPinned(ClipEntry entry, bool pinned)
        {
            if (!(pinned ? _recent : _pinned).Remove(entry)) return;
            entry.Pinned = pinned;
            (pinned ? _pinned : _recent).Insert(0, entry);
            // Back in time order, or an old pin would sit above newer copies.
            if (!pinned) _recent.Sort((a, b) => b.CopiedUtc.CompareTo(a.CopiedUtc));
            Trim();
            Changed?.Invoke(this, EventArgs.Empty);
            PinsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Remove(ClipEntry entry)
        {
            bool wasPinned = _pinned.Remove(entry);
            if (!wasPinned && !_recent.Remove(entry)) return;
            Changed?.Invoke(this, EventArgs.Empty);
            if (wasPinned) PinsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Forgets everything that is not pinned.</summary>
        public void ClearRecent()
        {
            _recent.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Pinned entries first, then the rest newest first.</summary>
        public List<ClipEntry> Search(string query) => _pinned.Concat(_recent).Where(e => e.Matches(query)).ToList();

        private void Trim()
        {
            long total = 0;
            int keep = 0;
            // The newest entry always stays, whatever its size.
            while (keep < _recent.Count && keep < _maxEntries && ((total += _recent[keep].Size) <= _maxBytes || keep == 0)) keep++;
            _recent.RemoveRange(keep, _recent.Count - keep);
        }
    }
}
