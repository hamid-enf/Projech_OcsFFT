// =====================================================================
// ENF OcsFFT — App / Views / PlanarFastMetricsFeed.cs
// Phase 2 & 3: Off-UI background pyramid metrology feed over
// PlanarLiveSession.TryMeasurePlanes (10 Hz single-flight worker).
// UI / render / census callers read an immutable cached snapshot in O(1)
// with zero UI-thread MeasurePlane blocking or allocation.
// =====================================================================
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Non-blocking snapshot cache over <see cref="PlanarLiveSession.TryMeasurePlanes"/>.
    /// Recomputations use one shared store boundary and execute on a background ThreadPool worker at up to 10 Hz
    /// and publish atomically for UI readouts and census lines.
    /// </summary>
    internal sealed class PlanarFastMetricsFeed
    {
        // Never report a window shorter than 50 ms: two full cycles of a
        // ~40 Hz tone is the floor below which frequency honestly reads
        // as "not observed" (NaN -> the panel prints an em dash).
        internal const double MinWindowSeconds = 0.05;
        // 10 Hz background recompute cadence; UI always returns immediately.
        internal const double RecomputeIntervalSeconds = 0.10;
        private const long RecomputeIntervalMs = (long)(RecomputeIntervalSeconds * 1000.0);

        private readonly PlanarLiveSession _session;
        private readonly ScopeChannel[] _channels;
        private readonly int[] _workerPlanes;
        private readonly Func<double> _windowSeconds;
        private readonly PlanarMeasurementSnapshot[] _workerScratch;
        private readonly PlanarMeasurementUnavailableReason[] _lastUnavailable;
        // Last tick at which each channel published a FRESH, valid snapshot.
        // -1 until the first valid publish; used by consumers to tell a live
        // feed apart from a silently-broken one (exception streak, fault).
        private readonly long[] _lastValidTicks;
        private volatile PlanarMeasurementSnapshot[] _publishedCache;
        // §5.1: 2 s sliding window (EWMA + exact p99) of the off-UI recompute latency.
        private readonly SlidingWindowStats _computeWindow = new SlidingWindowStats();
        // §5.3: immutable multi-plane bundle published atomically with the cache.
        private volatile PlaneBundleSnapshot _publishedBundle;
        private long _lastKickTicks = -1L;
        private int _workerBusy;
        private int _stopped;
        private int _warnedError;
        private int _warnedSlow;
        private volatile AcquireMode _acquireMode = AcquireMode.Sample;
        private volatile int _decimFactor = 1;
        private volatile int _avgCount = 1;

        // Phase 1 bottleneck instrumentation
        private double _lastComputeMs;
        private long _maxComputeMsBits;
        private long _completedCycles;
        private long _skippedBusy;

        public PlanarFastMetricsFeed(PlanarLiveSession session, ScopeChannel[] channels,
            int channelCount, Func<double> windowSecondsProvider)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (channels == null) throw new ArgumentNullException("channels");
            if (channelCount <= 0 || channelCount > channels.Length)
                throw new ArgumentOutOfRangeException("channelCount");
            _session = session;
            _channels = channels;
            _workerPlanes = new int[channelCount];
            for (int ch = 0; ch < channelCount; ch++)
                _workerPlanes[ch] = _session.GetPlaneForScopeChannel(ch);
            _workerScratch = new PlanarMeasurementSnapshot[channelCount];
            _lastUnavailable = new PlanarMeasurementUnavailableReason[channelCount];
            _lastValidTicks = new long[channelCount];
            for (int ch = 0; ch < _lastValidTicks.Length; ch++)
                _lastValidTicks[ch] = -1L;
            _publishedCache = new PlanarMeasurementSnapshot[channelCount];
            _windowSeconds = windowSecondsProvider ?? (() => MinWindowSeconds);
        }

        public void SetProcessing(AcquireMode acquireMode, int decimFactor, int avgCount)
        {
            int d = decimFactor > 1 ? decimFactor : 1;
            int a = avgCount > 1 ? avgCount : 1;
            _acquireMode = acquireMode;
            _decimFactor = d;
            _avgCount = a;
        }

        public double LastComputeMs { get { return Volatile.Read(ref _lastComputeMs); } }
        public double MaxComputeMs { get { return BitConverter.Int64BitsToDouble(Volatile.Read(ref _maxComputeMsBits)); } }
        public double TakeMaxComputeMs()
        {
            long bits = Interlocked.Exchange(ref _maxComputeMsBits, 0L);
            return bits == 0L ? 0.0 : BitConverter.Int64BitsToDouble(bits);
        }
        public long CompletedCycles { get { return Volatile.Read(ref _completedCycles); } }
        public long SkippedBusy { get { return Volatile.Read(ref _skippedBusy); } }
        /// <summary>§5.1: EWMA/p99/max/mean of the off-UI recompute latency over the last 2 s.</summary>
        public SlidingWindowSnapshot ComputeWindow { get { return _computeWindow.GetSnapshot(); } }
        /// <summary>§5.3: the last published multi-plane bundle with provenance, or null before the first publish.</summary>
        public PlaneBundleSnapshot Bundle { get { return _publishedBundle; } }

        public void MarkStopped()
        {
            Volatile.Write(ref _stopped, 1);
        }


        /// <summary>O(1) non-blocking snapshot read for ch. Schedules an off-UI
        /// background recompute whenever the 100 ms slot elapses. Never blocks
        /// the UI/render thread.</summary>
        public bool TryGet(int ch, out PlanarMeasurementSnapshot snap)
        {
            snap = default(PlanarMeasurementSnapshot);
            var cache = _publishedCache;
            if (cache == null || ch < 0 || ch >= cache.Length) return false;
            long now = Environment.TickCount64;
            if (Volatile.Read(ref _stopped) == 0
                && (_lastKickTicks < 0 || (now - _lastKickTicks) >= RecomputeIntervalMs))
            {
                _lastKickTicks = now;
                ScheduleBackgroundRecompute();
            }
            snap = cache[ch];
            return snap.HasData;
        }

        /// <summary>Force-queue a background refresh without waiting.</summary>
        public void RequestRefresh()
        {
            if (Volatile.Read(ref _stopped) != 0) return;
            _lastKickTicks = Environment.TickCount64;
            ScheduleBackgroundRecompute();
        }

        private long _lastRawDiagTickMs = -1L;
        private static readonly object RawDiagGate = new object();

        /// <summary>Throttled per-second raw endpoint-code diagnosis for a
        /// clipped channel (WO-E). Prints exactly the evidence needed to tell
        /// a 0 V-floor unipolar low (in-range) apart from a decode/map bug or
        /// a source that really goes below 0 V. Diagnostic only; never throws;
        /// at most one walk per 5 s across the feed.</summary>
        public bool TryFormatRawDiag(int ch, out string line)
        {
            line = null;
            var cache = _publishedCache;
            if (cache == null || ch < 0 || ch >= cache.Length) return false;
            var snap = cache[ch];
            if (!snap.HasData || !snap.IsClipped) return false;
            long now = Environment.TickCount64;
            long last = Volatile.Read(ref _lastRawDiagTickMs);
            if (last >= 0 && now - last < 5000L) return false;
            if (Interlocked.CompareExchange(ref _lastRawDiagTickMs, now, last) != last) return false;
            lock (RawDiagGate)
            {
                try
                {
                    var store = _session.Store;
                    if (store == null || !store.HasCodeRails) return false;
                    var boundary = store.CaptureSnapshot();
                    if (!(boundary.PublishedG > boundary.FirstValidG)) return false;
                    var survey = PlanarRailSurvey.Survey(store, boundary, ch);
                    if (!survey.Available) return false;
                    ScopeChannel scope = _channels[ch];
                    string coupling = scope == null ? "unknown" : scope.Coupling.ToString().ToUpperInvariant();
                    long span = survey.SamplesWalked;
                    double fs = store.SampleRateHz;
                    double windowMs = fs > 0.0 && span > 0 ? 1000.0 * span / fs : double.NaN;
                    double lowPct = survey.ValidSamples > 0 ? 100.0 * survey.LowRailCodes / survey.ValidSamples : double.NaN;
                    double highPct = survey.ValidSamples > 0 ? 100.0 * survey.HighRailCodes / survey.ValidSamples : double.NaN;
                    line = "RAW_DIAG ch=" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                        + " coupling=" + coupling
                        + " fs=" + (fs > 0.0 ? fs.ToString("F0", CultureInfo.InvariantCulture) : "unknown")
                        + " window_samples=" + span.ToString(CultureInfo.InvariantCulture)
                        + " window_ms=" + (double.IsNaN(windowMs) ? "nan" : windowMs.ToString("F1", CultureInfo.InvariantCulture))
                        + " volts_valid=" + survey.ValidSamples.ToString(CultureInfo.InvariantCulture)
                        + "/" + survey.SamplesWalked.ToString(CultureInfo.InvariantCulture)
                        + " volts_mean=" + (double.IsNaN(snap.Mean) ? "nan" : snap.Mean.ToString("R", CultureInfo.InvariantCulture))
                        + " min=" + (double.IsNaN(snap.Min) ? "nan" : snap.Min.ToString("R", CultureInfo.InvariantCulture))
                        + " max=" + (double.IsNaN(snap.Max) ? "nan" : snap.Max.ToString("R", CultureInfo.InvariantCulture))
                        + " lowerRail=" + survey.LowRailCodes.ToString(CultureInfo.InvariantCulture)
                        + " (" + lowPct.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                        + " upperRail=" + survey.HighRailCodes.ToString(CultureInfo.InvariantCulture)
                        + " (" + highPct.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                        + " longestLowRun=" + survey.MaxConsecutiveLowRail.ToString(CultureInfo.InvariantCulture)
                        + " longestHighRun=" + survey.MaxConsecutiveHighRail.ToString(CultureInfo.InvariantCulture)
                        + " (rail occupancy is a code observation; proof of analog clipping requires the pin to be below 0 V)";
                    return true;
                }
                catch { line = null; return false; }
            }
        }

        /// <summary>Tick of the last FRESH, valid publish for ch, or -1 if
        /// none yet. Consumers compare against their own staleness budget to
        /// dim a row whose feed has gone silently stale instead of showing an
        /// ever-older snapshot at full opacity.</summary>
        public long LastValidTickMs(int ch)
        {
            if (ch < 0 || ch >= _lastValidTicks.Length) return -1L;
            return Volatile.Read(ref _lastValidTicks[ch]);
        }

        /// <summary>Return the last cached snapshot for ch without scheduling
        /// against the session (safe right before session detachment/stop).</summary>
        public bool TryGetCached(int ch, out PlanarMeasurementSnapshot snap)
        {
            snap = default(PlanarMeasurementSnapshot);
            var cache = _publishedCache;
            if (cache == null || ch < 0 || ch >= cache.Length) return false;
            snap = cache[ch];
            return snap.HasData;
        }

        private void ScheduleBackgroundRecompute()
        {
            if (Interlocked.CompareExchange(ref _workerBusy, 1, 0) != 0)
            {
                Interlocked.Increment(ref _skippedBusy);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (Volatile.Read(ref _stopped) == 0)
                        RecomputeOffUi();
                }
                finally
                {
                    Volatile.Write(ref _workerBusy, 0);
                }
            });
        }

        private void RecomputeOffUi()
        {
            double windowSeconds;
            try { windowSeconds = _windowSeconds(); }
            catch { windowSeconds = MinWindowSeconds; }
            if (!(windowSeconds > 0.0) || double.IsNaN(windowSeconds) || double.IsInfinity(windowSeconds)
                || windowSeconds < MinWindowSeconds)
                windowSeconds = MinWindowSeconds;

            long t0 = Stopwatch.GetTimestamp();
            // Freeze the observed values for the complete worker pass and
            // its diagnostics; concurrent setters are not a transactional epoch.
            AcquireMode observedMode = _acquireMode;
            int observedDecim = _decimFactor;
            int observedAverage = _avgCount;
            int n = _workerScratch.Length;
            if (Volatile.Read(ref _stopped) != 0) return;
            try
            {
                // One session call captures the store/clock boundary once and
                // measures every plane against the same inclusive G range.
                _session.TryMeasurePlanes(_workerPlanes, _channels, n, windowSeconds,
                    observedMode, observedDecim, observedAverage, _workerScratch);
            }
            catch (Exception ex)
            {
                // Never blank every channel because ONE batch blew up: the
                // per-channel cache stays last-known-good and the panel dims
                // it after its 2 s staleness budget instead of em-dashing a
                // healthy CH1/CH2 just because CH3's pass faulted. Publishing
                // nothing this round is the honest answer; the staleness gate
                // in the panel turns silence into a dimmed hold-last, not a
                // fake fresh reading.
                if (Interlocked.Exchange(ref _warnedError, 1) == 0)
                    Log.Warn("FastMetrics feed: multi-plane measurement refused (" + ex.GetType().Name + ": " + ex.Message
                        + ") — per-channel cache preserved; no cells blanked by this exception.");
                return;
            }

            for (int ch = 0; ch < n; ch++)
            {
                if (Volatile.Read(ref _stopped) != 0) return;
                ScopeChannel scope = _channels[ch];
                if (scope == null || _workerPlanes[ch] < 0) continue;
                var measured = _workerScratch[ch];
                var reason = measured.UnavailableReason;
                // An empty/unseeded snapshot is not evidence that a
                // formerly unavailable measurement has recovered.
                if (reason != _lastUnavailable[ch]
                    && (reason != PlanarMeasurementUnavailableReason.None || measured.HasData))
                {
                    var previousReason = _lastUnavailable[ch];
                    _lastUnavailable[ch] = reason;
                    if (reason != PlanarMeasurementUnavailableReason.None)
                    {
                        try
                        {
                            Log.Warn("FastMetrics unavailable CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                                + " reason=" + reason.ToString()
                                + " rawWindow=" + measured.RawWindowSamples.ToString(CultureInfo.InvariantCulture)
                                + " requestedSeconds=" + windowSeconds.ToString("R", CultureInfo.InvariantCulture)
                                + " mode=" + observedMode.ToString()
                                + " decim=" + observedDecim.ToString(CultureInfo.InvariantCulture)
                                + " average=" + observedAverage.ToString(CultureInfo.InvariantCulture)
                                + " bw=" + scope.BwLimit.ToString()
                                + " (observed configuration; not a continuity guarantee)");
                        }
                        catch { /* Telemetry must not invalidate a measured snapshot. */ }
                    }
                    else if (previousReason != PlanarMeasurementUnavailableReason.None && measured.HasData)
                    {
                        try
                        {
                            Log.Info("FastMetrics available CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                                + " after=" + previousReason.ToString()
                                + " rawWindow=" + measured.RawWindowSamples.ToString(CultureInfo.InvariantCulture)
                                + " (complete-window measurement, not a continuity guarantee)");
                        }
                        catch { /* Telemetry must not invalidate a measured snapshot. */ }
                    }
                }
            }
            if (Volatile.Read(ref _stopped) != 0) return;

            long nowTicks = Environment.TickCount64;
            for (int ch = 0; ch < n; ch++)
            {
                var fresh = _workerScratch[ch];
                if (fresh.HasData && !fresh.ConditionedWindowUnavailable)
                    Volatile.Write(ref _lastValidTicks[ch], nowTicks);
            }

            // §5.3: one immutable bundle for the whole plane set, provenance
            // captured from the store's gap counters at the same instant.
            var bundleChannels = new PlaneBundleChannel[n];
            // _channels is indexed by scope-channel order (CH1..CHn).
            for (int bi = 0; bi < n; bi++)
                bundleChannels[bi] = new PlaneBundleChannel(bi, _workerScratch[bi]);
            long gapEvents = 0L, gapMissing = 0L;
            try
            {
                GapLedgerSnapshot gapSnap = _session.Store.Gaps.GetSnapshot();
                gapEvents = gapSnap.TotalGapEvents;
                gapMissing = gapSnap.TotalMissingSamples;
            }
            catch { /* provenance carries what it can; the bundle stays valid */ }
            _publishedBundle = new PlaneBundleSnapshot(bundleChannels, DateTime.UtcNow.Ticks, gapEvents, gapMissing);

            var published = new PlanarMeasurementSnapshot[n];
            Array.Copy(_workerScratch, published, n);
            _publishedCache = published;

            double tookMs = 1000.0 * (Stopwatch.GetTimestamp() - t0) / Stopwatch.Frequency;
            _computeWindow.Add(tookMs);
            Volatile.Write(ref _lastComputeMs, tookMs);
            long curBits = Volatile.Read(ref _maxComputeMsBits);
            while (tookMs > BitConverter.Int64BitsToDouble(curBits))
            {
                long nextBits = BitConverter.DoubleToInt64Bits(tookMs);
                long prev = Interlocked.CompareExchange(ref _maxComputeMsBits, nextBits, curBits);
                if (prev == curBits) break;
                curBits = prev;
            }
            Interlocked.Increment(ref _completedCycles);
            if (tookMs > 250.0 && Interlocked.Exchange(ref _warnedSlow, 1) == 0)
                Log.Warn("FastMetrics worker: recompute took " + tookMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms off-UI.");
        }
    }
}
