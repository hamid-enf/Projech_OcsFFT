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

    // =================================================================
    // R283-hang: the PROCESS-WIDE hang watchdog. The UI freeze watchdog
    // above only sees the dispatcher. This one judges TWO independent
    // liveness probes from OUTSIDE the suspect threads and names the
    // failure class instead of a silent "not responding":
    //   * UI probe   — the dispatcher heartbeat (the App feeds it at the
    //                  same tick that feeds UiFreezeWatchdog).
    //   * POOL probe — a no-op work item posted to the thread pool every
    //                  PostIntervalMs; a round trip must land within
    //                  PoolStaleMs or the pool itself is declared stalled.
    // Verdict ladder (transition-only events, hysteresis):
    //   Healthy      both probes fresh
    //   UiStalled    UI stale, pool fresh   — render/chart wedge; data may still flow
    //   PoolStalled  pool stale, UI fresh   — CPU convoy; UI pumps but nothing else runs
    //   ProcessWide  both stale             — deadlock/native wedge; the operator must act
    // HARD RULES (his 2026-12-08 directive — "ایمن باشه"):
    //   * NO verdict ever stops an acquisition, closes a window, exits
    //     the process or posts to the UI. Diagnostics ONLY — detection
    //     without authority.
    //   * An automatic process-exit escalation for ProcessWide is
    //     deliberately NOT implemented; it is a commercial product
    //     decision, not an engineering afterthought.
    //   * Probes are best-effort and never throw; a failure to post the
    //     probe IS the signal, not an exception.
    // =================================================================

    /// <summary>Whole-process hang verdict (R283-hang).</summary>
    public enum HangVerdict : byte
    {
        /// <summary>Both probes fresh.</summary>
        Healthy = 0,
        /// <summary>UI stale while the thread pool still answers.</summary>
        UiStalled = 1,
        /// <summary>Thread pool stale while the UI still pumps.</summary>
        PoolStalled = 2,
        /// <summary>Both stale — a deadlock or native wedge.</summary>
        ProcessWide = 3,
    }

    /// <summary>Transition payload for hang verdicts (R283-hang).</summary>
    public sealed class HangVerdictEventArgs : EventArgs
    {
        public readonly HangVerdict Verdict;
        public readonly double UiStaleMs;
        public readonly double PoolStaleMs;
        public HangVerdictEventArgs(HangVerdict verdict, double uiStaleMs, double poolStaleMs)
        {
            Verdict = verdict;
            UiStaleMs = uiStaleMs;
            PoolStaleMs = poolStaleMs;
        }
    }

    /// <summary>
    /// Judges the whole process from outside it. Thread-safe; never throws
    /// for state reasons; detection without authority (see rules above).
    /// </summary>
    public sealed class HangWatchdog
    {
        public const double DefaultUiStaleMs = 5000.0;
        public const double DefaultPoolStaleMs = 10000.0;
        public const double DefaultPostIntervalMs = 250.0;

        private readonly object _lock = new object();
        private readonly Func<long> _clockMillis;
        private readonly double _uiStaleMs;
        private readonly double _poolStaleMs;
        private readonly double _postIntervalMs;
        private double _uiLastBeatMs;     // 0 = no beat yet (NOT stale)
        private double _poolLastOkMs;     // initialized at construction
        private double _lastPostMs;
        private int _poolOutstanding;     // 0/1 — at most one probe in flight
        private HangVerdict _verdict;

        /// <summary>Fires once per verdict transition, outside the lock.</summary>
        public event EventHandler<HangVerdictEventArgs> VerdictChanged;

        public HangWatchdog() : this(null, DefaultUiStaleMs, DefaultPoolStaleMs, DefaultPostIntervalMs) { }

        /// <summary>Test seam: inject a monotonic millisecond clock.</summary>
        internal HangWatchdog(Func<long> clockMillis, double uiStaleMs, double poolStaleMs, double postIntervalMs)
        {
            if (double.IsNaN(uiStaleMs) || uiStaleMs <= 0.0) throw new ArgumentOutOfRangeException("uiStaleMs");
            if (double.IsNaN(poolStaleMs) || poolStaleMs <= 0.0) throw new ArgumentOutOfRangeException("poolStaleMs");
            if (double.IsNaN(postIntervalMs) || postIntervalMs <= 0.0) throw new ArgumentOutOfRangeException("postIntervalMs");
            _clockMillis = clockMillis ?? DefaultClockMillis;
            _uiStaleMs = uiStaleMs;
            _poolStaleMs = poolStaleMs;
            _postIntervalMs = postIntervalMs;
            _poolLastOkMs = _clockMillis();
            _lastPostMs = 0.0;
            _verdict = HangVerdict.Healthy;
        }

        /// <summary>The UI thread calls this every dispatcher tick (thread-safe).</summary>
        public void UiHeartbeat()
        {
            lock (_lock) { _uiLastBeatMs = _clockMillis(); }
        }

        /// <summary>
        /// Poll from OUTSIDE both the UI thread and the pool (e.g. a
        /// thread-pool timer). Transitions fire here, outside the lock.
        /// </summary>
        public void Check()
        {
            HangVerdictEventArgs ev = null;
            lock (_lock)
            {
                double now = _clockMillis();
                if (_poolOutstanding == 0 && now - _lastPostMs >= _postIntervalMs)
                {
                    _lastPostMs = now;
                    _poolOutstanding = 1;
                    try { System.Threading.ThreadPool.QueueUserWorkItem(PoolProbe); }
                    catch (Exception) { _poolOutstanding = 0; /* pool is full — that IS the signal */ }
                }
                double uiAge = _uiLastBeatMs <= 0.0 ? 0.0 : now - _uiLastBeatMs;
                double poolAge = now - _poolLastOkMs;
                bool uiStale = uiAge > _uiStaleMs;
                bool poolStale = poolAge > _poolStaleMs;
                HangVerdict next = uiStale && poolStale ? HangVerdict.ProcessWide
                    : uiStale ? HangVerdict.UiStalled
                    : poolStale ? HangVerdict.PoolStalled
                    : HangVerdict.Healthy;
                if (next != _verdict)
                {
                    _verdict = next;
                    ev = new HangVerdictEventArgs(next, uiAge, poolAge);
                }
            }
            if (ev != null)
            {
                EventHandler<HangVerdictEventArgs> handler = VerdictChanged;
                if (handler != null) handler(this, ev);
            }
        }

        private void PoolProbe(object state)
        {
            lock (_lock) { _poolLastOkMs = _clockMillis(); _poolOutstanding = 0; }
        }

        private static long DefaultClockMillis()
        {
            return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        }
    }
}
