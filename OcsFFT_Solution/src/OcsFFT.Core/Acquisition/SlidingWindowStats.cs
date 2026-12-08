// =====================================================================
// ENF OcsFFT — Core / Acquisition / SlidingWindowStats.cs
// ---------------------------------------------------------------------------
// Report remediation (Phase 5, §5.1): a bounded 2.0-second sliding window
// with EWMA and an exact p99 over the retained samples. Used for the
// FastMetrics recompute-latency instrumentation (tookMs per publish) so the
// next bench run prints a mean/tail number instead of only a max — a single
// slow pass no longer masquerades as the steady state, and the tail is a
// measurement, not a bucket average.
//
// Design notes:
//   * Wall-clock window (Stopwatch ticks); samples older than WindowSeconds
//     are evicted lazily on Add/Read. No timer thread.
//   * Retention is bounded (MaxSamples); overflow drops the OLDEST.
//   * p99 is EXACT over the retained window (sorted copy), not an estimate.
//   * EWMA uses a fixed alpha derived from the nominal sample cadence the
//     caller declares (default: alpha for ~100 ms cadence, tau ~0.5 s).
//   * Thread-safe: a single short lock per Add/Read. Readers never block
//     producers beyond one window scan.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Immutable point-in-time copy of the sliding window.</summary>
    public readonly struct SlidingWindowSnapshot
    {
        public readonly long SampleCount;      // samples currently retained
        public readonly double Ewma;           // NaN when empty
        public readonly double P99;            // NaN when empty
        public readonly double Max;            // NaN when empty
        public readonly double Mean;           // NaN when empty
        public readonly double WindowSeconds;  // configured window
        public readonly long TotalSamples;     // lifetime samples ever added

        internal SlidingWindowSnapshot(long count, double ewma, double p99, double max,
            double mean, double windowSeconds, long totalSamples)
        {
            SampleCount = count; Ewma = ewma; P99 = p99; Max = max; Mean = mean;
            WindowSeconds = windowSeconds; TotalSamples = totalSamples;
        }
    }

    public sealed class SlidingWindowStats
    {
        public const double DefaultWindowSeconds = 2.0;
        public const int MaxSamples = 512;
        // alpha = 1 - exp(-dt/tau) with dt = 0.1 s (the FastMetrics cadence),
        // tau = 0.5 s.
        private const double DefaultAlpha = 0.1813;

        private readonly object _gate = new object();
        private readonly double[] _values = new double[MaxSamples];
        private readonly long[] _ticks = new long[MaxSamples];
        private readonly double _windowSeconds;
        private readonly double _alpha;
        private int _head;      // oldest sample index
        private int _count;
        private double _ewma;
        private bool _ewmaPrimed;
        private long _totalSamples;

        public SlidingWindowStats() : this(DefaultWindowSeconds, DefaultAlpha) { }

        public SlidingWindowStats(double windowSeconds, double ewmaAlpha)
        {
            if (!(windowSeconds > 0.0) || double.IsNaN(windowSeconds) || double.IsInfinity(windowSeconds))
                throw new ArgumentOutOfRangeException("windowSeconds");
            if (!(ewmaAlpha > 0.0) || ewmaAlpha > 1.0 || double.IsNaN(ewmaAlpha))
                throw new ArgumentOutOfRangeException("ewmaAlpha");
            _windowSeconds = windowSeconds;
            _alpha = ewmaAlpha;
        }

        public double WindowSeconds { get { return _windowSeconds; } }
        public long TotalSamples { get { lock (_gate) { return _totalSamples; } } }

        public void Add(double value)
        {
            AddAt(value, System.Diagnostics.Stopwatch.GetTimestamp());
        }

        /// <summary>Test hook: add with an explicit timestamp (Stopwatch ticks).</summary>
        internal void AddAt(double value, long ticks)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;   // never fold NaN into EWMA
            lock (_gate)
            {
                EvictLocked(ticks);
                if (_count == MaxSamples)
                {
                    // Drop the oldest: overwrite its slot, advance head.
                    _values[_head] = value;
                    _ticks[_head] = ticks;
                    _head = (_head + 1) % MaxSamples;
                    // count stays MaxSamples
                }
                else
                {
                    int tail = (_head + _count) % MaxSamples;
                    _values[tail] = value;
                    _ticks[tail] = ticks;
                    _count++;
                }
                _totalSamples = _totalSamples < long.MaxValue ? _totalSamples + 1 : long.MaxValue;
                _ewma = !_ewmaPrimed ? value : _ewma + _alpha * (value - _ewma);
                _ewmaPrimed = true;
            }
        }

        private void EvictLocked(long nowTicks)
        {
            long windowTicks = (long)(_windowSeconds * System.Diagnostics.Stopwatch.Frequency);
            while (_count > 0)
            {
                long oldest = _ticks[_head];
                if (nowTicks - oldest <= windowTicks) break;
                _head = (_head + 1) % MaxSamples;
                _count--;
            }
        }

        public SlidingWindowSnapshot GetSnapshot()
        {
            return GetSnapshotAt(System.Diagnostics.Stopwatch.GetTimestamp());
        }

        internal SlidingWindowSnapshot GetSnapshotAt(long nowTicks)
        {
            lock (_gate)
            {
                EvictLocked(nowTicks);
                if (_count == 0)
                    return new SlidingWindowSnapshot(0L, double.NaN, double.NaN, double.NaN,
                        double.NaN, _windowSeconds, _totalSamples);
                double[] copy = new double[_count];
                double sum = 0.0, max = double.MinValue;
                for (int i = 0; i < _count; i++)
                {
                    double v = _values[(_head + i) % MaxSamples];
                    copy[i] = v;
                    sum += v;
                    if (v > max) max = v;
                }
                Array.Sort(copy);
                // Nearest-rank p99.
                int rank = (int)Math.Ceiling(0.99 * copy.Length);
                if (rank < 1) rank = 1;
                double p99 = copy[rank - 1];
                return new SlidingWindowSnapshot(_count, _ewma, p99, max, sum / copy.Length,
                    _windowSeconds, _totalSamples);
            }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _head = 0; _count = 0; _ewma = 0.0; _ewmaPrimed = false;
                _totalSamples = 0L;
            }
        }
    }
}
