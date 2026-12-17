// =====================================================================
// ENF OcsFFT — Core / History.cs
// ---------------------------------------------------------------------------
// Bounded, de-duplicated send history with cursor navigation for the
// Up/Down keys. Ported from serial_console/core/history.py.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    public interface ISendHistory
    {
        int Limit { get; set; }
        int Count { get; }
        IReadOnlyList<string> Entries { get; }
        void Add(string item);
        void Clear();
        string NavigateUp();
        string NavigateDown();
        void ResetCursor();
    }

    /// <summary>
    /// Most-recent-first history. Adding an item that already exists moves it
    /// to the top instead of duplicating it; adding a repeat of the current
    /// top entry is ignored. Navigation is cursor based: Up walks older
    /// entries, Down walks back towards the newest, and returning to the
    /// bottom restores the draft (empty string).
    /// </summary>
    public sealed class SendHistory : ISendHistory
    {
        private readonly List<string> _entries = new List<string>();
        private int _cursor = -1; // -1 = at the "draft" position (bottom)

        public SendHistory(int limit = 200)
        {
            Limit = limit;
        }

        private int _limit;
        public int Limit
        {
            get { return _limit; }
            set
            {
                if(value<0) throw new ArgumentOutOfRangeException(nameof(value));
                _limit=value;
                if(_entries.Count>value) _entries.RemoveRange(value,_entries.Count-value);
                ResetCursor();
            }
        }

        public int Count
        {
            get { return _entries.Count; }
        }

        public IReadOnlyList<string> Entries
        {
            get { return _entries; }
        }

        public void Add(string item)
        {
            if(Limit==0) { ResetCursor();return; }
            if (string.IsNullOrEmpty(item)) return;

            int existing = _entries.IndexOf(item);
            if (existing == 0) return; // already the newest entry
            if (existing > 0) _entries.RemoveAt(existing);

            _entries.Insert(0, item);
            if (_entries.Count > Limit && Limit > 0)
            {
                _entries.RemoveRange(Limit, _entries.Count - Limit);
            }
            ResetCursor();
        }

        public void Clear()
        {
            _entries.Clear();
            ResetCursor();
        }

        public string NavigateUp()
        {
            if (_entries.Count == 0) return null;
            if (_cursor < 0) _cursor = 0;
            else if (_cursor < _entries.Count - 1) _cursor++;
            return _entries[_cursor];
        }

        public string NavigateDown()
        {
            if (_cursor < 0) return string.Empty; // already at the draft position
            _cursor--;
            return _cursor < 0 ? string.Empty : _entries[_cursor];
        }

        public void ResetCursor()
        {
            _cursor = -1;
        }
    }
}
