// =====================================================================
// ENF OcsFFT — Core / LockMeter.cs
// ---------------------------------------------------------------------------
// GPT-F15 (the report's tap-lock item, STAGE 1 — MEASUREMENT FIRST): the
// report's own staged solution demands the INSTRUMENT before any redesign
// — "lock hold time p50/p95/p99/max for CopyIn, SnapshotLatest, ReadNew,
// correlated with overflowDropped, GapCount, pull latency". This meter is
// that instrument: a fixed 256-sample circular window of hold times plus
// running count/total/max, recorded UNDER THE CALLER'S GATE (the hub's
// per-channel lock — the only writer), snapshotted to an immutable
// report. The percentiles are NEAREST-RANK over the live window (the
// classic order-statistic definition — no interpolation, no bins: a
// p99 you can defend on a bench log).
//
// THE HONEST SCOPE (the report's own verdict): this meter does not
// redesign the ring. A redesign (sequence-stamped slots, per-subscriber
// cursors) is justified ONLY by numbers this instrument produces on a
// real bench — until then the lock stays and the numbers speak.
// =====================================================================

using System;
using System.Diagnostics;
using System.Globalization;   // GPT-F15: the bench form is culture-stable

namespace Enf.OcsFFT.Core
{
    /// <summary>The immutable reading of one lock meter — the numbers a
    /// bench log defends. All durations in nanoseconds.</summary>
    public sealed class LockMeterReport
    {
        /// <summary>How many operations were recorded (total, not just the window).</summary>
        public readonly long Count;
        /// <summary>The summed hold time of every recorded operation (ns).</summary>
        public readonly double TotalNs;
        /// <summary>The worst hold ever recorded (ns).</summary>
        public readonly double MaxNs;
        /// <summary>Nearest-rank p50 of the live window (ns).</summary>
        public readonly double P50Ns;
        /// <summary>Nearest-rank p95 of the live window (ns).</summary>
        public readonly double P95Ns;
        /// <summary>Nearest-rank p99 of the live window (ns).</summary>
        public readonly double P99Ns;
        /// <summary>TotalNs / Count (ns; 0 when Count is 0).</summary>
        public readonly double AvgNs;

        internal LockMeterReport(long count, double totalNs, double maxNs,
            double p50Ns, double p95Ns, double p99Ns)
        {
            Count = count;
            TotalNs = totalNs;
            MaxNs = maxNs;
            P50Ns = p50Ns;
            P95Ns = p95Ns;
            P99Ns = p99Ns;
            AvgNs = count > 0 ? totalNs / count : 0.0;
        }

        /// <summary>The one-line bench form: n / p50 / p95 / p99 / max in
        /// microseconds, culture-stable.</summary>
        public string DescribeUs()
        {
            return "n=" + Count.ToString(CultureInfo.InvariantCulture)
                + " p50=" + (P50Ns / 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + "us p95=" + (P95Ns / 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + "us p99=" + (P99Ns / 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + "us max=" + (MaxNs / 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + "us";
        }
    }

    /// <summary>GPT-F15: one lock's hold-time meter — a 256-sample circular
    /// window (the recent shape) plus running count/total/max (the whole
    /// story). Record and Snapshot BOTH run under the caller's gate (the
    /// hub's per-channel lock); the meter itself carries no lock — a meter
    /// that took its own lock would measure itself.</summary>
    public sealed class LockMeter
    {
        /// <summary>The percentile window — the last 256 holds. Small on
        /// purpose: the snapshot copies and sorts it UNDER the gate (a few
        /// microseconds), orders of magnitude under the copies it measures
        /// (a 2 MiB snapshot is hundreds of microseconds).</summary>
        public const int WindowCapacity = 256;

        private readonly long[] _window = new long[WindowCapacity];
        private int _next;
        private long _count;
        private long _totalTicks;
        private long _maxTicks;

        /// <summary>Record one hold (or wait), in Stopwatch ticks. Call
        /// under the caller's gate.</summary>
        public void Record(long ticks)
        {
            if (ticks < 0) ticks = 0;
            _window[_next] = ticks;
            _next = (_next + 1) % WindowCapacity;
            _count++;
            _totalTicks += ticks;
            if (ticks > _maxTicks) _maxTicks = ticks;
        }

        /// <summary>The immutable reading (call under the caller's gate;
        /// the sort of the 256-sample window rides the gate — a few
        /// microseconds, stated honestly).</summary>
        public LockMeterReport Snapshot()
        {
            int n = (int)(_count < WindowCapacity ? _count : WindowCapacity);
            if (n == 0)
            {
                return new LockMeterReport(0, 0.0, 0.0, 0.0, 0.0, 0.0);
            }
            var live = new long[n];
            // the live window is the OLDEST _next .. capacity-1 then 0 .. _next-1
            // (when full, _next is the oldest slot)
            int oldCount = _count < WindowCapacity ? 0 : WindowCapacity - _next;
            if (oldCount > 0) Array.Copy(_window, _next, live, 0, oldCount);
            Array.Copy(_window, 0, live, oldCount, n - oldCount);
            Array.Sort(live);
            // NEAREST-RANK (the classic order statistic): rank r =
            // ceil(p * n), value = sorted[r - 1] — no interpolation.
            int r50 = (int)Math.Ceiling(0.50 * n);
            int r95 = (int)Math.Ceiling(0.95 * n);
            int r99 = (int)Math.Ceiling(0.99 * n);
            return new LockMeterReport(_count, TicksToNs(_totalTicks), TicksToNs(_maxTicks),
                TicksToNs(live[r50 - 1]), TicksToNs(live[r95 - 1]), TicksToNs(live[r99 - 1]));
        }

        /// <summary>Forget everything (a new run is a new measurement).
        /// Call under the caller's gate.</summary>
        public void Reset()
        {
            Array.Clear(_window, 0, _window.Length);
            _next = 0;
            _count = 0;
            _totalTicks = 0;
            _maxTicks = 0;
        }

        /// <summary>Stopwatch ticks to nanoseconds — the one conversion
        /// every report rides (double precision; the frequency is a
        /// compile-of-the-machine constant).</summary>
        public static double TicksToNs(long ticks)
        {
            return (double)ticks * 1e9 / Stopwatch.Frequency;
        }
    }
}
