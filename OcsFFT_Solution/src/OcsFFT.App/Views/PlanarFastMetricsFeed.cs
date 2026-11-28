// =====================================================================
// ENF OcsFFT — App / Views / PlanarFastMetricsFeed.cs
// M4: the rolling measurement PANELS fed from the planar pyramid
// metrology engine (PlanarWindowMeasurements), replacing the
// per-sample RunningMeasurements machines when eligible (default ON;
// OCSFFT_FAST_METRICS=0 kill-switch restores legacy drain meters).
// 10 Hz recompute, cached between renders; every failure degrades to
// "no data" for the frame, never to a crash and never to a fake zero.
// =====================================================================
using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// UI-thread cache over <see cref="PlanarLiveSession.MeasurePlane"/>.
    /// Constructed per run when the planar session is live; released by
    /// the teardown (set to null there, like the session itself).
    /// All methods are render-thread only.
    /// </summary>
    internal sealed class PlanarFastMetricsFeed
    {
        // Never report a window shorter than 50 ms: two full cycles of a
        // ~40 Hz tone is the floor below which frequency honestly reads
        // as "not observed" (NaN -> the panel prints an em dash).
        internal const double MinWindowSeconds = 0.05;
        // 10 Hz recompute; the render path reads the cache in between.
        internal const double RecomputeIntervalSeconds = 0.10;
        private const long RecomputeIntervalMs = (long)(RecomputeIntervalSeconds * 1000.0);

        private readonly PlanarLiveSession _session;
        private readonly ScopeChannel[] _channels;
        private readonly Func<double> _windowSeconds;
        private readonly PlanarMeasurementSnapshot[] _cache;
        private long _lastComputeTicks = -1L;
        private int _warnedError;
        private int _warnedSlow;

        public PlanarFastMetricsFeed(PlanarLiveSession session, ScopeChannel[] channels,
            int channelCount, Func<double> windowSecondsProvider)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (channels == null) throw new ArgumentNullException("channels");
            if (channelCount <= 0 || channelCount > channels.Length)
                throw new ArgumentOutOfRangeException("channelCount");
            _session = session;
            _channels = channels;
            _cache = new PlanarMeasurementSnapshot[channelCount];
            _windowSeconds = windowSecondsProvider ?? (() => MinWindowSeconds);
        }

        /// <summary>Fresh-enough snapshot for ch, recomputing if the 100 ms
        /// recompute slot expired. Returns false when the pyramid cannot
        /// answer (not seeded, retention moved, refusal) — the caller
        /// prints an honest dash, never a zero.</summary>
        public bool TryGet(int ch, out PlanarMeasurementSnapshot snap)
        {
            snap = default(PlanarMeasurementSnapshot);
            if (ch < 0 || ch >= _cache.Length) return false;
            long now = Environment.TickCount64;
            if (_lastComputeTicks < 0 || (now - _lastComputeTicks) >= RecomputeIntervalMs)
            {
                _lastComputeTicks = now;
                Recompute();
            }
            snap = _cache[ch];
            return snap.HasData;
        }

        /// <summary>Return the last cached snapshot for ch without recomputing
        /// against the session (safe right before session detachment/stop).</summary>
        public bool TryGetCached(int ch, out PlanarMeasurementSnapshot snap)
        {
            snap = default(PlanarMeasurementSnapshot);
            if (ch < 0 || ch >= _cache.Length) return false;
            snap = _cache[ch];
            return snap.HasData;
        }

        private void Recompute()
        {
            double windowSeconds = _windowSeconds();
            if (!(windowSeconds > 0.0) || double.IsNaN(windowSeconds) || double.IsInfinity(windowSeconds)
                || windowSeconds < MinWindowSeconds)
                windowSeconds = MinWindowSeconds;
            long started = Environment.TickCount64;
            for (int ch = 0; ch < _cache.Length; ch++)
            {
                ScopeChannel scope = _channels[ch];
                if (scope == null) { _cache[ch] = default(PlanarMeasurementSnapshot); continue; }
                int plane = _session.GetPlaneForScopeChannel(ch);
                if (plane < 0) { _cache[ch] = default(PlanarMeasurementSnapshot); continue; }
                try
                {
                    _cache[ch] = _session.MeasurePlane(plane, windowSeconds, scope);
                }
                catch (Exception ex)
                {
                    // A refused read (retention moved, store fault) is an
                    // answer too: empty, never the previous frame's data.
                    _cache[ch] = default(PlanarMeasurementSnapshot);
                    if (Interlocked.Exchange(ref _warnedError, 1) == 0)
                        Log.Warn("FastMetrics feed: MeasurePlane refused (" + ex.GetType().Name + ": " + ex.Message
                            + ") — measurement cells read as not-observed until the store stabilises.");
                }
            }
            long tookMs = Environment.TickCount64 - started;
            if (tookMs > 250L && Interlocked.Exchange(ref _warnedSlow, 1) == 0)
                Log.Warn("FastMetrics feed: recompute took " + tookMs.ToString(CultureInfo.InvariantCulture)
                    + " ms — the 10 Hz slot may slip.");
        }
    }
}
