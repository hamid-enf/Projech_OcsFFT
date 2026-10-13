// =====================================================================
// ENF OcsFFT — Core / Capture / HistoryStore.cs
// ---------------------------------------------------------------------------
// Epoch 1.5 (R105): HISTORY MODE — a bounded, thread-safe ring of COMPLETED
// captures (windows/segments) with provenance. The scope's triggered views
// and the segmented collector push here; the capture browser (R106) reads.
// This is the "software ring over CaptureBuffer" of the roadmap, one level
// up: CaptureBuffer rings SAMPLES, HistoryStore rings CAPTURES.
//
//   * capacity 1..10000; when full the OLDEST entry is dropped and
//     DroppedCount says so — the bound is documented, the loss never silent;
//   * ids are sequential and never reused (a dropped id stays absent —
//     ById is an honest null, not a recycled entry);
//   * index 0 = NEWEST (the browser shows newest first); Entries() returns
//     a COPY — caller-side mutation cannot corrupt the ring;
//   * thread-safe: captures complete on worker tasks while the UI browses.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One completed capture in the history ring.</summary>
    public sealed class HistoryEntry
    {
        public readonly int Id;
        public readonly DateTime CapturedUtc;
        /// <summary>What the browser shows first ("CH1 window", "segment 3/8").</summary>
        public readonly string Label;
        public readonly double SampleRateHz;
        /// <summary>Raw volts per channel (1..N; the browser uses channel 0).</summary>
        public readonly double[][] Channels;
        /// <summary>Provenance line (trigger info, source).</summary>
        public readonly string Detail;

        internal HistoryEntry(int id, DateTime capturedUtc, string label,
            double sampleRateHz, double[][] channels, string detail)
        {
            Id = id;
            CapturedUtc = capturedUtc;
            Label = label ?? "";
            SampleRateHz = sampleRateHz;
            Channels = channels;
            Detail = detail ?? "";
        }
    }

    /// <summary>A bounded ring of completed captures (History Mode).</summary>
    public sealed class HistoryStore
    {
        private readonly object _gate = new object();
        private readonly List<HistoryEntry> _entries = new List<HistoryEntry>();   // [0] = newest
        private readonly int _capacity;
        private int _lastId;
        private int _dropped;
        private int _totalAdded;

        /// <summary>Capacity 1..10000 (the documented bound).</summary>
        public HistoryStore(int capacity)
        {
            if (capacity < 1 || capacity > 10000)
            {
                throw new ArgumentException("History capacity must be 1..10000 captures (got "
                    + capacity.ToString(CultureInfo.InvariantCulture) + ").");
            }
            _capacity = capacity;
        }

        public int Capacity { get { return _capacity; } }

        public int Count
        {
            get { lock (_gate) { return _entries.Count; } }
        }

        /// <summary>Entries dropped by the ring bound (cumulative since construction).</summary>
        public int DroppedCount
        {
            get { lock (_gate) { return _dropped; } }
        }

        /// <summary>Everything ever added (retained + dropped).</summary>
        public int TotalAdded
        {
            get { lock (_gate) { return _totalAdded; } }
        }

        public HistoryEntry MostRecent
        {
            get { lock (_gate) { return _entries.Count > 0 ? _entries[0] : null; } }
        }

        /// <summary>Add a completed capture; returns the stored entry (with its id).</summary>
        public HistoryEntry Add(double[][] channels, double sampleRateHz, string label, string detail)
        {
            if (channels == null || channels.Length == 0)
            {
                throw new ArgumentException("A history entry needs at least one channel.");
            }
            foreach (double[] channel in channels)
            {
                if (channel == null || channel.Length == 0)
                {
                    throw new ArgumentException("Every channel of a history entry needs at least one sample.");
                }
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            lock (_gate)
            {
                var entry = new HistoryEntry(++_lastId, DateTime.UtcNow, label, sampleRateHz,
                    channels, detail);
                _entries.Insert(0, entry);
                if (_entries.Count > _capacity)
                {
                    _entries.RemoveAt(_entries.Count - 1);
                    _dropped++;
                }
                _totalAdded++;
                return entry;
            }
        }

        /// <summary>A copy of the entries, NEWEST FIRST.</summary>
        public List<HistoryEntry> Entries()
        {
            lock (_gate) { return new List<HistoryEntry>(_entries); }
        }

        /// <summary>The entry with this id, or null (dropped or never added).</summary>
        public HistoryEntry ById(int id)
        {
            lock (_gate)
            {
                foreach (HistoryEntry entry in _entries)
                {
                    if (entry.Id == id) return entry;
                }
                return null;
            }
        }

        /// <summary>Full reset: entries, drop accounting and the id sequence.</summary>
        public void Clear()
        {
            lock (_gate)
            {
                _entries.Clear();
                _dropped = 0;
                _totalAdded = 0;
                _lastId = 0;
            }
        }

        /// <summary>The browser header line, e.g. "3 captures · 2 dropped (ring 5)".</summary>
        public string Summary()
        {
            lock (_gate)
            {
                string head = _entries.Count.ToString(CultureInfo.InvariantCulture) + " capture"
                    + (_entries.Count == 1 ? "" : "s");
                if (_dropped == 0) return head;
                return head + " · " + _dropped.ToString(CultureInfo.InvariantCulture)
                    + " dropped (ring " + _capacity.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }
    }
}
