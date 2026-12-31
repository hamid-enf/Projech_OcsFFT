// =====================================================================
// ENF OcsFFT — App / Services / PowerLabPlanarFeed.cs
// ---------------------------------------------------------------------------
// 2026-12-24 (1 MHz program, slices 1-3): publishes the Power Lab
// bench feed into a PlanarLiveSession through PowerLabPlanarDevice
// (Core), i.e. through the same door the physical board entrance uses
// (R286 law). Slice 1 was producer-only (owner-proven: session open at
// 10 MS/s, planar= counting, planarFail=0). Slice 2 added the AUTO
// sweep's NON-CONSUMING synchronized tail peek (TryPeekLatestBlock).
// Slice 3 (after the owner's rolling-mode log proved AutoSweep never
// runs in his bench workflow -- DrainTick counts, AutoSweepPath=0):
// rolling-latch CITIZENSHIP. When all three bench channels are
// enabled and the session is healthy, the scope latch borrows this
// feed's bundle (sources+session+device) wholesale and the existing
// planar block pump owns the rolling drain. Ownership never moves:
// the feed keeps publishing for popup/hub after a scope Stop (scope
// teardown exempts the borrowed device/session), and the drain tick
// head revalidates the session reference so a rate-change rebuild
// retires the run honestly. Partial enablement keeps the proven ring
// latch + slice-2 peek. Round-64: triggered runs latch the same
// borrowed bundle through TryBuildSources (the triggered engine is
// source-generic; the epoch retire lives in its capture loops).
// The hardware path remains untouched; direct-chart render
// citizenship is a later decision.
//
// Failure law: this feed must never break the existing hub/ring/
// popup path. Any planar failure is counted (Failures) and logged
// (first failure and every 1000th), never thrown into the bench
// worker, and never silently swallowed.
//
// Session law mirrors PowerLabScopeSource: the session facts (rate,
// buffer seconds) are read from there; a rate change rebuilds device
// + session + sources at the next publish (the rebuild-pending law),
// because a PlanarLiveSession is one rate epoch by construction.
// =====================================================================

using System;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>Producer-side planar session for the Power Lab feed.</summary>
    public static class PowerLabPlanarFeed
    {
        private const int ChannelCount = 3;

        // The bench feed publishes in <=65536-sample pieces (the
        // existing Round-33 piece law in PowerLabWindow); staging is
        // sized to exactly that piece maximum.
        private const int MaxPiece = 65536;

        private static readonly object Gate = new object();
        private static readonly double[][] Staging = new double[ChannelCount][];
        private static long _failures;

        private static PowerLabPlanarDevice _device;
        private static PlanarLiveSession _session;
        private static PlanarChannelStreamSource[] _sources;
        private static double _rateHz;
        private static long _retentionSamples;
        private static bool _retentionLimitedByBudget;
        private static double _stagingRateHz;
        private static int _stagingMask;
        private static bool _stagingEpochValid;
        private static long _epochDrops;

        static PowerLabPlanarFeed()
        {
            for (int ch = 0; ch < ChannelCount; ch++)
                Staging[ch] = new double[MaxPiece];
        }

        /// <summary>Samples published per channel into the planar
        /// store since the current session epoch began (0 before the
        /// first publish). Printed by SIMTICK as planar=.</summary>
        public static long PublishedSamplesPerChannel
        {
            get
            {
                PowerLabPlanarDevice device;
                lock (Gate) { device = _device; }
                return device == null ? 0L : device.PublishedSamplesPerChannel;
            }
        }

        /// <summary>Planar publish failures so far (counted, and the
        /// first/every-1000th logged). The legacy feed path is never
        /// affected by a failure here. Printed by SIMTICK.</summary>
        public static long Failures
        {
            get { return Volatile.Read(ref _failures); }
        }

        /// <summary>Staged pieces rejected because their rate epoch
        /// changed or their three-channel group was incomplete.</summary>
        public static long EpochDrops
        {
            get { return Volatile.Read(ref _epochDrops); }
        }

        /// <summary>Samples lost in the current planar epoch through
        /// source overflow or reported gaps.  This is separate from
        /// publish failures: a rejected publish and a missing sample
        /// are different telemetry facts.</summary>
        public static long TotalDroppedSamples()
        {
            lock (Gate)
            {
                if (_sources == null) return 0L;
                long total = 0L;
                for (int ch = 0; ch < _sources.Length; ch++)
                {
                    PlanarChannelStreamSource source = _sources[ch];
                    if (source == null) continue;
                    total += source.OverflowDroppedSamples;
                    total += source.GapSamples;
                }
                return total;
            }
        }

        /// <summary>The lockstep source for scope channel 0..2 of the
        /// current planar session, or null before the first publish.
        /// Kept for diagnostics/future citizenship; the scope's AUTO
        /// sweep consumes via TryPeekLatestBlock (non-consuming), NOT
        /// via these sources' cursors -- see the file header.</summary>
        public static PlanarChannelStreamSource TryGetPlanarSource(int channel)
        {
            if (channel < 0 || channel >= ChannelCount) return null;
            lock (Gate)
            {
                return _sources == null ? null : _sources[channel];
            }
        }

        /// <summary>The current planar session, or null before the first
        /// publish / during a rebuild. Slice-3 citizenship: the main
        /// scope's rolling latch BORROWS this session (and the device
        /// below) for the planar block drain; it never takes ownership
        /// -- scope Stop must not stop the device or dispose the
        /// session (the feed keeps publishing for the popup/hub), and
        /// the drain revalidates this reference every tick so a feed
        /// rate-change rebuild retires the run honestly instead of
        /// draining a disposed epoch.</summary>
        public static PlanarLiveSession TryGetPlanarSession()
        {
            lock (Gate) { return _session; }
        }

        /// <summary>The current bench planar device, or null before the
        /// first publish / during a rebuild. Borrowed by the scope's
        /// rolling latch under the same no-ownership law as
        /// TryGetPlanarSession.</summary>
        public static PowerLabPlanarDevice TryGetPlanarDevice()
        {
            lock (Gate) { return _device; }
        }

        // Slice 4: true while a scope rolling run has taken citizenship
        // (it drains this store directly). The bench feed then SKIPS
        // the legacy ring write: the ring has no consumer in that mode
        // (the AUTO peek reads the store too; the popup reads the hub
        // clone), and writing it only burned memcpy while inflating
        // SIMTICK drop= with overwrite counts that are not loss on the
        // live path (owner log: drop=127M during a healthy citizen run).
        // Set/cleared by the scope latch and stop prefix; volatile --
        // written on the UI thread, read on the bench worker.
        private static volatile bool _scopeCitizenActive;

        public static bool ScopeCitizenActive
        {
            get { return _scopeCitizenActive; }
        }

        public static void SetScopeCitizenActive(bool active)
        {
            _scopeCitizenActive = active;
        }

        /// <summary>One synchronized, non-consuming tail block peeked from
        /// the planar store: every plane covers the SAME G range, with the
        /// store's own gap/overflow accounting attached (never sewn over).</summary>
        public sealed class PeekBlock
        {
            /// <summary>Owned sample planes indexed by SCOPE channel
            /// (mapped via the session's plane->scope-channel law),
            /// each trimmed to Count samples.</summary>
            public double[][] PlanesByScopeChannel;
            public long StartG;
            public int Count;
            public long SkippedSamples;
            public int SkippedGapEvents;
            public bool Overflowed;
            public bool GapAfter;
            public double SampleRateHz;
        }

        private static long _peekFailures;
        private static bool _peekLogged;
        private static double[][] _peekScratch;

        /// <summary>Samples peek-failed so far (counted, first/every-1000th
        /// logged -- same law as Failures, separate counter so SIMTICK's
        /// planarFail stays a pure publish-health number).</summary>
        public static long PeekFailures
        {
            get { return Volatile.Read(ref _peekFailures); }
        }

        /// <summary>The newest `count` bench samples as one synchronized
        /// block, WITHOUT consuming any source cursor (a local G cursor is
        /// passed to the store's synchronized copy, so the rolling drain's
        /// ring cursor and the planar sources' cursors are both untouched
        /// -- the AUTO-peek ownership law). Returns false (never throws)
        /// when there is no healthy session/retained data yet; the caller
        /// falls back to the legacy ring peek. The copy runs under Gate so
        /// a concurrent session rebuild (rate change) cannot dispose the
        /// store mid-peek; the publisher waits at most one peek duration,
        /// once per AUTO sweep.</summary>
        public static bool TryPeekLatestBlock(int count, out PeekBlock peek)
        {
            peek = null;
            if (count <= 0) return false;
            // Same aggregate payload ceiling as PlanarSynchronizedReader
            // (64 MiB of doubles across all planes); larger windows take
            // the newest retained tail the ceiling admits, honestly short.
            long maxByPayload = (64L * 1024 * 1024 / sizeof(double)) / ChannelCount;
            if (count > maxByPayload) count = (int)maxByPayload;
            lock (Gate)
            {
                if (_session == null || _device == null) return false;
                try
                {
                    Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore store = _session.Store;
                    if (store.IsFaulted || _session.RejectedFrames != 0
                        || _session.FaultCount != 0 || store.RateTransitionsRejected != 0)
                        return false;
                    long published = store.PublishedG;
                    if (published <= 0L) return false;
                    long cursor = published - count;
                    if (cursor < 0L) cursor = 0L;
                    // Allocation hint only (the copy below re-derives the
                    // retained boundary under the store gate and reports
                    // any skip honestly): size the result planes to the
                    // snapshot's retained span, not the full request, so a
                    // fresh session does not allocate the payload ceiling.
                    Enf.OcsFFT.Core.Acquisition.PlanarStoreSnapshot snap = store.CaptureSnapshot();
                    long hintG = cursor > snap.FirstValidG ? cursor : snap.FirstValidG;
                    int hint = (int)Math.Min((long)count,
                        Math.Max(0L, snap.PublishedG - hintG));

                    if (_peekScratch == null)
                    {
                        _peekScratch = new double[ChannelCount][];
                        for (int p = 0; p < ChannelCount; p++)
                            _peekScratch[p] = new double[Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore.MaxSynchronizedDisplayPoints];
                    }
                    double[][] planes = new double[ChannelCount][];
                    for (int p = 0; p < ChannelCount; p++) planes[p] = new double[hint];

                    int total = 0;
                    long startG = -1L;
                    long skippedTotal = 0L;
                    int gapEventsTotal = 0;
                    bool overflowed = false;
                    bool gapAfter = false;
                    double rate = 0.0;
                    while (total < count)
                    {
                        int want = Math.Min(
                            Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore.MaxSynchronizedDisplayPoints,
                            count - total);
                        long wireStart, skipped;
                        int gaps;
                        bool ov, hole;
                        double r;
                        int got = store.TryCopySynchronizedContiguousSegment(
                            ref cursor, _peekScratch, want,
                            out wireStart, out skipped, out gaps, out ov, out hole,
                            out r, out _, out _);
                        if (got <= 0) break;
                        if (startG < 0L) startG = wireStart;
                        skippedTotal += skipped;
                        gapEventsTotal += gaps;
                        overflowed |= ov;
                        rate = r;
                        // The snapshot was only a hint: concurrent publish
                        // may offer more than the hinted capacity (bounded
                        // by the clamped count) -- grow, never overflow.
                        if (total + got > planes[0].Length)
                            for (int p = 0; p < ChannelCount; p++)
                                Array.Resize(ref planes[p], count);
                        for (int p = 0; p < ChannelCount; p++)
                            Array.Copy(_peekScratch[p], 0, planes[p], total, got);
                        total += got;
                        if (hole) { gapAfter = true; break; }
                        if (got < want) break;
                    }
                    if (total <= 0 || startG < 0L) return false;
                    if (total != count)
                        for (int p = 0; p < ChannelCount; p++) Array.Resize(ref planes[p], total);
                    double[][] byScope = new double[ChannelCount][];
                    for (int p = 0; p < ChannelCount; p++)
                    {
                        int sc = _session.GetScopeChannelForPlane(p);
                        if (sc < 0 || sc >= ChannelCount) return false;
                        byScope[sc] = planes[p];
                    }
                    peek = new PeekBlock
                    {
                        PlanesByScopeChannel = byScope,
                        StartG = startG,
                        Count = total,
                        SkippedSamples = skippedTotal,
                        SkippedGapEvents = gapEventsTotal,
                        Overflowed = overflowed,
                        GapAfter = gapAfter,
                        SampleRateHz = rate
                    };
                    if (!_peekLogged)
                    {
                        _peekLogged = true;
                        Enf.OcsFFT.Core.Log.Info(
                            "POWERLAB planar AUTO peek active: rate=" + rate.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                            + " retained=" + total
                            + " startG=" + startG
                            + " (non-consuming synchronized tail; rolling drain still owns the legacy ring cursor).");
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    long failures = Interlocked.Increment(ref _peekFailures);
                    if (failures == 1L || failures % 1000L == 0L)
                    {
                        Enf.OcsFFT.Core.Log.Warn(
                            "POWERLAB planar peek failed (count=" + failures
                            + "): " + ex.Message
                            + " -- AUTO sweep falls back to the legacy ring peek.");
                    }
                    return false;
                }
            }
        }

        /// <summary>Copy ONE channel's just-produced piece into
        /// staging (a null chunk stages zeros -- the lockstep group
        /// is always complete). The bench feed's chunk buffers are
        /// pooled and reused by the very next channel call, so the
        /// copy must happen immediately, inside the same piece --
        /// collecting chunk references across channels would stage
        /// the last channel's data into every plane. Called from the
        /// single bench feed worker thread; pieces are &lt;=65536 by
        /// the feed's piece law, and a larger count is clamped to
        /// the staging capacity rather than overflowing it.</summary>
        public static void StageChannel(int channel, double[] chunk, int count)
        {
            StageChannel(channel, chunk, count, PowerLabScopeSource.RateHz);
        }

        /// <summary>Rate-stamped variant used by the bench feed.  A
        /// rate change clears the old piece and starts a new channel
        /// mask; PublishStaged refuses an incomplete mask.</summary>
        public static void StageChannel(int channel, double[] chunk, int count,
            double rateHz)
        {
            if (channel < 0 || channel >= ChannelCount || count <= 0
                || double.IsNaN(rateHz) || double.IsInfinity(rateHz)
                || rateHz <= 0.0) return;
            if (count > MaxPiece) count = MaxPiece;
            lock (Gate)
            {
                if (!_stagingEpochValid
                    || Math.Abs(_stagingRateHz - rateHz)
                        > 1e-9 * rateHz)
                {
                    ClearStagingLocked();
                    _stagingRateHz = rateHz;
                    _stagingEpochValid = true;
                }
                StageOrZeroLocked(channel, chunk, count);
                _stagingMask |= 1 << channel;
            }
        }

        private static void ClearStagingLocked()
        {
            for (int ch = 0; ch < ChannelCount; ch++)
                Array.Clear(Staging[ch], 0, MaxPiece);
            _stagingMask = 0;
            _stagingEpochValid = false;
        }

        private static void RejectStagedEpochLocked(string reason)
        {
            ClearStagingLocked();
            long drops = Interlocked.Increment(ref _epochDrops);
            if (drops == 1L || drops % 1000L == 0L)
                Enf.OcsFFT.Core.Log.Warn(
                    "POWERLAB planar staged piece rejected (drops="
                    + drops + "): " + reason);
        }

        /// <summary>Publish the staged piece as one lockstep planar
        /// frame group. Called once per piece, after every channel
        /// has been staged. Failures are counted and logged here;
        /// they never throw into the bench worker.</summary>
        public static void PublishStaged(int count, double rateHz)
        {
            if (count <= 0) return;
            if (count > MaxPiece) count = MaxPiece;
            try
            {
                lock (Gate)
                {
                    if (!_stagingEpochValid
                        || Math.Abs(_stagingRateHz - rateHz)
                            > 1e-9 * rateHz
                        || _stagingMask != (1 << ChannelCount) - 1)
                    {
                        RejectStagedEpochLocked(
                            "rate epoch changed or channel group incomplete");
                        return;
                    }
                    EnsureSessionLocked(rateHz);
                    _device.PushFrame(Staging, count);
                    _stagingMask = 0;
                    _stagingEpochValid = false;
                }
            }
            catch (Exception ex)
            {
                long failures = Interlocked.Increment(ref _failures);
                if (failures == 1L || failures % 1000L == 0L)
                {
                    Enf.OcsFFT.Core.Log.Warn(
                        "POWERLAB planar publish failed (count=" + failures
                        + "): " + ex.Message
                        + " -- legacy bench feed continues unaffected.");
                }
            }
        }

        private static void StageOrZeroLocked(int channel, double[] src, int count)
        {
            if (src == null)
            {
                Array.Clear(Staging[channel], 0, count);
            }
            else
            {
                Array.Copy(src, 0, Staging[channel], 0, count);
            }
        }

        // Caller holds Gate. Rebuilds on rate change (one rate epoch
        // per session) and creates the session on first publish.
        private static void EnsureSessionLocked(double rateHz)
        {
            if (_session != null && _device != null
                && Math.Abs(_rateHz - rateHz) <= 1e-9 * rateHz)
            {
                return;
            }
            DisposeSessionLocked();

            long want = (long)Math.Round(rateHz * PowerLabScopeSource.SessionBufferSeconds);
            if (want < MaxPiece) want = MaxPiece;
            if (want > PlanarAcquisitionStore.MaxRetentionSamples)
                want = PlanarAcquisitionStore.MaxRetentionSamples;
            PlanarRetentionPlan plan = PlanarRetentionPlanner.Choose(
                ChannelCount, SampleCodeFormat.Float64, want,
                PlanarRetentionPlanner.DefaultPayloadBudgetBytes);

            PowerLabPlanarDevice device = new PowerLabPlanarDevice(ChannelCount);
            device.Open();
            AcquisitionRequest request = new AcquisitionRequest
            {
                SampleRateHz = rateHz,
                // 0 = the device's own domain. The bench feed is
                // Float64 exact volts (see PowerLabPlanarDevice);
                // no ADC quantization is claimed or applied.
                ResolutionBits = 0
            };
            for (int ch = 1; ch <= ChannelCount; ch++)
            {
                request.Channels.Add(new ChannelRequest
                {
                    ChannelId = "CH" + ch.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            }
            device.Configure(request);

            PlanarLiveSession session = new PlanarLiveSession(
                device, SampleCodeFormat.Float64, new int[] { 0, 1, 2 },
                plan.CapacitySamples, null, new string[] { "CH1", "CH2", "CH3" }, false);
            PlanarChannelStreamSource[] sources = new PlanarChannelStreamSource[ChannelCount];
            for (int p = 0; p < ChannelCount; p++)
            {
                sources[p] = new PlanarChannelStreamSource(
                    session, device, p, "CH" + (p + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), rateHz);
            }
            device.Start();

            _device = device;
            _session = session;
            _sources = sources;
            _rateHz = rateHz;
            _peekLogged = false;   // new epoch: the peek-active line may log again
            _retentionSamples = plan.CapacitySamples;
            _retentionLimitedByBudget = plan.LimitedByBudget;
            Enf.OcsFFT.Core.Log.Info(
                "POWERLAB planar session open: rate=" + rateHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + " retention=" + _retentionSamples
                + " limitedByBudget=" + (_retentionLimitedByBudget ? "1" : "0")
                + " payloadBytes=" + plan.EstimatedPayloadBytes
                + " (rolling latch may borrow this session in citizen mode).");
        }

        // Caller holds Gate.
        private static void DisposeSessionLocked()
        {
            try { if (_device != null) _device.Stop(); }
            finally
            {
                try { if (_session != null) _session.Dispose(); }
                finally
                {
                    try { if (_device != null) _device.Dispose(); }
                    finally
                    {
                        _device = null;
                        _session = null;
                        _sources = null;
                        _rateHz = 0.0;
                    }
                }
            }
        }
    }
}
