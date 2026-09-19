// =====================================================================
// ENF OcsFFT — Core / UiFreezeWatchdog.cs
// ---------------------------------------------------------------------------
// Stage 8.5: the UI-freeze watchdog. The UI thread heartbeats on every
// dispatcher tick; a NON-UI timer calls Check() — a frozen UI cannot
// detect its own freeze, so the monitor must live outside it. The
// monitor must poll FASTER than the threshold so a recovery is always
// observed (App wiring: 250 ms heartbeat, 1500 ms threshold, 500 ms
// monitor).
//
// Design rules:
//   * deterministic time: the clock is injectable (monotonic
//     milliseconds); production uses Stopwatch, the self-test a virtual
//     long — no sleeping in tests;
//   * events fire OUTSIDE the lock, exactly once per transition;
//   * the reported duration is the TRUE unresponsive interval: from the
//     last beat before the freeze to the recovery beat.
// =====================================================================

using System;
using System.Diagnostics;

namespace Enf.OcsFFT.Core
{
    /// <summary>Freeze transition payload.</summary>
    public sealed class UiFreezeEventArgs : EventArgs
    {
        /// <summary>Started: the observed gap. Ended: the full unresponsive interval.</summary>
        public readonly double DurationMs;
        public UiFreezeEventArgs(double durationMs) { DurationMs = durationMs; }
    }

    /// <summary>
    /// Detects a stalled UI thread from outside it. Thread-safe; never
    /// throws for state reasons.
    /// </summary>
    public sealed class UiFreezeWatchdog
    {
        private readonly object _lock = new object();
        private readonly double _thresholdMs;
        private readonly Func<long> _clockMillis;
        private double _lastBeatMs;
        private double _freezeStartMs;
        private bool _frozen;

        /// <summary>Fires once when the gap since the last beat passes the threshold.</summary>
        public event EventHandler<UiFreezeEventArgs> FrozenStarted;
        /// <summary>Fires once when a beat arrives after a freeze, carrying the full interval.</summary>
        public event EventHandler<UiFreezeEventArgs> FrozenEnded;

        public UiFreezeWatchdog(double thresholdMs) : this(thresholdMs, null) {}

        /// <summary>Test seam: inject a monotonic millisecond clock.</summary>
        internal UiFreezeWatchdog(double thresholdMs, Func<long> clockMillis)
        {
            if (double.IsNaN(thresholdMs) || thresholdMs <= 0.0)
            {
                throw new ArgumentOutOfRangeException("thresholdMs",
                    "Freeze threshold must be a positive number of milliseconds.");
            }
            _thresholdMs = thresholdMs;
            _clockMillis = clockMillis ?? DefaultClockMillis;
            _lastBeatMs = _clockMillis();
        }

        /// <summary>The UI thread calls this every tick (thread-safe).</summary>
        public void Heartbeat()
        {
            lock (_lock) { _lastBeatMs = _clockMillis(); }
        }

        /// <summary>Whether a freeze is currently announced.</summary>
        public bool IsFrozen
        {
            get { lock (_lock) { return _frozen; } }
        }

        /// <summary>
        /// Poll from a NON-UI timer. Transitions fire here, outside the
        /// lock, exactly once each.
        /// </summary>
        public void Check()
        {
            UiFreezeEventArgs started = null;
            UiFreezeEventArgs ended = null;
            lock (_lock)
            {
                double gap = _clockMillis() - _lastBeatMs;
                if (!_frozen)
                {
                    if (gap > _thresholdMs)
                    {
                        _frozen = true;
                        _freezeStartMs = _lastBeatMs;
                        started = new UiFreezeEventArgs(gap);
                    }
                }
                else if (gap <= _thresholdMs)
                {
                    // The recovery beat already happened — report the full
                    // unresponsive interval.
                    _frozen = false;
                    ended = new UiFreezeEventArgs(_lastBeatMs - _freezeStartMs);
                }
            }
            if (started != null)
            {
                EventHandler<UiFreezeEventArgs> handler = FrozenStarted;
                if (handler != null) handler(this, started);
            }
            if (ended != null)
            {
                EventHandler<UiFreezeEventArgs> handler = FrozenEnded;
                if (handler != null) handler(this, ended);
            }
        }

        private static long DefaultClockMillis()
        {
            return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        }
    }
}
