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
//   * R98 (S17a3-05, his V2 audit): the ring also bounds MEMORY — a byte
//     budget on the retained sample payload (default 2 GiB). The count
//     cap alone was a legal OOM (10000 captures x 50M samples); the law
//     evicts the OLDEST past the budget, and the ONE live capture that
//     alone busts it stays (the caller already owns its arrays — the
//     ring never keeps PAST captures alive beyond the budget; the drop
//     accounting tells the story). Strings and headers are not counted:
//     the count cap already bounds them; the channels were the
//     unbounded axis. Each entry's bytes count independently — a shared
//     array is the caller's business, the bound stays conservative;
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
        /// <summary>The documented default budget: 2 GiB of retained
        /// sample payload (the App's plain ring rides it).</summary>
        public const long DefaultBudgetBytes = 2L * 1024 * 1024 * 1024;

        private readonly object _gate = new object();
        private readonly List<HistoryEntry> _entries = new List<HistoryEntry>();   // [0] = newest
        private readonly int _capacity;
        private readonly long _budgetBytes;
        private long _bytes;          // retained sample bytes (R98)
        private int _lastId;
        private int _dropped;
        private int _totalAdded;

        /// <summary>Capacity 1..10000 (the documented bound), budgeted
        /// at the 2 GiB default.</summary>
        public HistoryStore(int capacity)
            : this(capacity, DefaultBudgetBytes)
        {
        }

        /// <summary>Capacity 1..10000 AND a byte budget on the retained
        /// sample payload — whichever bound trips first evicts (S17a3-05).</summary>
        public HistoryStore(int capacity, long budgetBytes)
        {
            if (capacity < 1 || capacity > 10000)
            {
                throw new ArgumentException("History capacity must be 1..10000 captures (got "
                    + capacity.ToString(CultureInfo.InvariantCulture) + ").");
            }
            if (budgetBytes < 1)
            {
                throw new ArgumentException("History budget must be positive (got "
                    + budgetBytes.ToString(CultureInfo.InvariantCulture) + " bytes).");
            }
            _capacity = capacity;
            _budgetBytes = budgetBytes;
        }

        public int Capacity { get { return _capacity; } }

        /// <summary>The retained-sample byte budget (S17a3-05).</summary>
        public long BudgetBytes { get { return _budgetBytes; } }

        /// <summary>Sample bytes currently retained (the conservative
        /// per-entry sum — sharing is the caller's business).</summary>
        public long RetainedBytes
        {
            get { lock (_gate) { return _bytes; } }
        }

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
            long entryBytes = EntryBytes(channels);
            lock (_gate)
            {
                var entry = new HistoryEntry(++_lastId, DateTime.UtcNow, label, sampleRateHz,
                    channels, detail);
                _entries.Insert(0, entry);
                _bytes += entryBytes;
                if (_entries.Count > _capacity)
                {
                    _bytes -= EntryBytes(_entries[_entries.Count - 1].Channels);
                    _entries.RemoveAt(_entries.Count - 1);
                    _dropped++;
                }
                // R98 (S17a3-05): then the byte budget — the ring may not
                // keep PAST captures alive beyond it. The ONE live capture
                // that alone busts the budget stays (the caller already
                // owns its arrays); everything older is evicted and the
                // drop accounting tells the story.
                while (_bytes > _budgetBytes && _entries.Count > 1)
                {
                    _bytes -= EntryBytes(_entries[_entries.Count - 1].Channels);
                    _entries.RemoveAt(_entries.Count - 1);
                    _dropped++;
                }
                _totalAdded++;
                return entry;
            }
        }

        private static long EntryBytes(double[][] channels)
        {
            long bytes = 0;
            foreach (double[] channel in channels)
            {
                bytes += (long)channel.Length * 8;
            }
            return bytes;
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
                _bytes = 0;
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
