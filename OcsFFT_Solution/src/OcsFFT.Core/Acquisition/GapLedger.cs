using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Half-open missing-sample interval [StartG, EndG) on the shared 64-bit timeline G.
    /// </summary>
    public struct GapInterval
    {
        public long StartG;
        public long EndG;

        public long Length
        {
            get { return EndG > StartG ? EndG - StartG : 0L; }
        }
    }

    /// <summary>
    /// Immutable snapshot of retained gap intervals for lock-free O(log K) render/metrology queries.
    /// </summary>
    public sealed class GapLedgerSnapshot
    {
        internal static readonly GapLedgerSnapshot Empty = new GapLedgerSnapshot(new GapInterval[0], 0L, 0L);

        private readonly GapInterval[] _intervals;
        public readonly long TotalGapEvents;
        public readonly long TotalMissingSamples;

        internal GapLedgerSnapshot(GapInterval[] intervals, long totalEvents, long totalMissing)
        {
            _intervals = intervals ?? new GapInterval[0];
            TotalGapEvents = totalEvents;
            TotalMissingSamples = totalMissing;
        }

        public int Count
        {
            get { return _intervals.Length; }
        }

        public GapInterval this[int index]
        {
            get { return _intervals[index]; }
        }

        /// <summary>Index of the first gap whose end lies after the given index,
        /// or Count when there is no such gap.</summary>
        public int FirstEndingAfter(long index)
        {
            int left = 0, right = _intervals.Length;
            while (left < right)
            {
                int mid = left + ((right - left) >> 1);
                if (_intervals[mid].EndG <= index) left = mid + 1;
                else right = mid;
            }
            return left;
        }

        /// <summary>
        /// Returns true if any recorded gap [StartG, EndG) overlaps inclusive sample span [g0, g1].
        /// Complexity: O(log K).
        /// </summary>
        public bool IntersectsInclusive(long g0, long g1)
        {
            if (g1 < g0 || _intervals.Length == 0)
            {
                return false;
            }
            int lo = 0;
            int hi = _intervals.Length - 1;
            int candidate = -1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (_intervals[mid].EndG > g0)
                {
                    candidate = mid;
                    hi = mid - 1;
                }
                else
                {
                    lo = mid + 1;
                }
            }
            if (candidate < 0)
            {
                return false;
            }
            return _intervals[candidate].StartG <= g1;
        }

        /// <summary>
        /// Counts exact missing samples inside inclusive sample range [g0, g1].
        /// </summary>
        public long CountMissingInclusive(long g0, long g1)
        {
            if (g1 < g0 || _intervals.Length == 0)
            {
                return 0L;
            }
            int lo = 0;
            int hi = _intervals.Length - 1;
            int first = -1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (_intervals[mid].EndG > g0)
                {
                    first = mid;
                    hi = mid - 1;
                }
                else
                {
                    lo = mid + 1;
                }
            }
            if (first < 0)
            {
                return 0L;
            }
            long missing = 0L;
            long endExclusive = g1 < long.MaxValue ? g1 + 1L : long.MaxValue;
            for (int i = first; i < _intervals.Length; i++)
            {
                GapInterval iv = _intervals[i];
                if (iv.StartG >= endExclusive)
                {
                    break;
                }
                long s = iv.StartG > g0 ? iv.StartG : g0;
                long e = iv.EndG < endExclusive ? iv.EndG : endExclusive;
                if (e > s)
                {
                    missing += (e - s);
                }
            }
            return missing;
        }
    }

    /// <summary>
    /// Ordered, bounded ledger of missing sample intervals on the shared int64 timeline.
    /// Eliminates O(gapSamples) NaN-fill stalls at multi-hundred-MS/s and GS/s rates.
    /// </summary>
    public sealed class GapLedger
    {
        public const int MaxRetainedIntervals = 16384;

        private readonly object _gate = new object();
        private readonly List<GapInterval> _intervals = new List<GapInterval>();
        private GapLedgerSnapshot _snapshot = GapLedgerSnapshot.Empty;
        // Construct immutable snapshots only when requested. In a gappy live
        // stream a prune and a record can happen in the same store write;
        // publishing both eagerly copies the entire retained ledger twice.
        private bool _snapshotDirty;
        private long _totalGapEvents;
        private long _totalMissingSamples;

        public long TotalGapEvents
        {
            get { lock (_gate) { return _totalGapEvents; } }
        }

        public long TotalMissingSamples
        {
            get { lock (_gate) { return _totalMissingSamples; } }
        }

        public int RetainedIntervalCount
        {
            get { lock (_gate) { return _intervals.Count; } }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _intervals.Clear();
                _totalGapEvents = 0L;
                _totalMissingSamples = 0L;
                _snapshot = GapLedgerSnapshot.Empty;
                _snapshotDirty = false;
            }
        }

        public void RecordGap(long startG, long endG)
        {
            if (endG <= startG)
            {
                return;
            }
            lock (_gate)
            {
                long len = endG - startG;
                _totalGapEvents++;
                if (_totalMissingSamples > long.MaxValue - len)
                {
                    _totalMissingSamples = long.MaxValue;
                }
                else
                {
                    _totalMissingSamples += len;
                }

                int n = _intervals.Count;
                if (n > 0 && _intervals[n - 1].EndG >= startG)
                {
                    GapInterval prev = _intervals[n - 1];
                    if (endG > prev.EndG)
                    {
                        prev.EndG = endG;
                        _intervals[n - 1] = prev;
                    }
                }
                else
                {
                    if (_intervals.Count >= MaxRetainedIntervals)
                    {
                        _intervals.RemoveAt(0);
                    }
                    GapInterval iv = new GapInterval();
                    iv.StartG = startG;
                    iv.EndG = endG;
                    _intervals.Add(iv);
                }
                _snapshotDirty = true;
            }
        }

        public void PruneBefore(long firstValidG)
        {
            lock (_gate)
            {
                if (_intervals.Count == 0 || _intervals[0].EndG > firstValidG)
                {
                    return;
                }
                int removeCount = 0;
                while (removeCount < _intervals.Count && _intervals[removeCount].EndG <= firstValidG)
                {
                    removeCount++;
                }
                if (removeCount > 0)
                {
                    _intervals.RemoveRange(0, removeCount);
                }
                if (_intervals.Count > 0 && _intervals[0].StartG < firstValidG)
                {
                    GapInterval head = _intervals[0];
                    head.StartG = firstValidG;
                    _intervals[0] = head;
                }
                _snapshotDirty = true;
            }
        }

        public GapLedgerSnapshot GetSnapshot()
        {
            lock (_gate)
            {
                if (_snapshotDirty)
                {
                    PublishSnapshotLocked();
                    _snapshotDirty = false;
                }
                return _snapshot;
            }
        }

        private void PublishSnapshotLocked()
        {
            if (_intervals.Count == 0)
            {
                _snapshot = new GapLedgerSnapshot(new GapInterval[0], _totalGapEvents, _totalMissingSamples);
                return;
            }
            _snapshot = new GapLedgerSnapshot(_intervals.ToArray(), _totalGapEvents, _totalMissingSamples);
        }
    }
}
