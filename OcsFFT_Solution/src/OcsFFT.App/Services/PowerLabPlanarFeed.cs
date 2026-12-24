// =====================================================================
// ENF OcsFFT — App / Services / PowerLabPlanarFeed.cs
// ---------------------------------------------------------------------------
// 2026-12-24 (1 MHz program, slice 1 — producer side only): publishes
// the Power Lab bench feed into a PlanarLiveSession through
// PowerLabPlanarDevice (Core), i.e. through the same door the physical
// board entrance uses (R286 law). The main scope still reads the
// legacy bench ring in this slice -- consumption moves to the planar
// sources in the next slice, after this producer is proven on the
// owner's machine. Publishing here therefore changes NOTHING the
// operator sees; it proves (via the SIMTICK planar= counters) that
// lockstep Float64 groups land in the planar store at the session
// rate, with the store's own retention/gap accounting.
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

        /// <summary>The lockstep source for scope channel 0..2 of the
        /// current planar session, or null before the first publish.
        /// Slice-2 consumption hook: the main scope will read these
        /// instead of the legacy rings once the producer is proven.</summary>
        public static PlanarChannelStreamSource TryGetPlanarSource(int channel)
        {
            if (channel < 0 || channel >= ChannelCount) return null;
            lock (Gate)
            {
                return _sources == null ? null : _sources[channel];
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
            if (channel < 0 || channel >= ChannelCount || count <= 0) return;
            if (count > MaxPiece) count = MaxPiece;
            lock (Gate)
            {
                StageOrZeroLocked(channel, chunk, count);
            }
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
                    EnsureSessionLocked(rateHz);
                    _device.PushFrame(Staging, count);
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
            _retentionSamples = plan.CapacitySamples;
            _retentionLimitedByBudget = plan.LimitedByBudget;
            Enf.OcsFFT.Core.Log.Info(
                "POWERLAB planar session open: rate=" + rateHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + " retention=" + _retentionSamples
                + " limitedByBudget=" + (_retentionLimitedByBudget ? "1" : "0")
                + " payloadBytes=" + plan.EstimatedPayloadBytes
                + " (producer only in this slice; scope still reads the legacy ring).");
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
