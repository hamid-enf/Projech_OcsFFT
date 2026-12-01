using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Drives a planar advanced scanner without using per-channel Generate.
    /// Caller must have exclusive ownership of the supplied source cursors
    /// until this method returns, including while cancellation is in flight.
    /// A null result means cancellation, not a complete or partial capture.
    /// Cursors advance together as scanning progresses, including on cancellation
    /// and on a recoverable discontinuity. The scope uses it in selected
    /// non-segmented planar trigger paths; other paths still use legacy readers.
    /// </summary>
    public static class PlanarAdvancedTriggerRunner
    {
        public static PlanarAdvancedTriggerCapture Capture(
            PlanarLiveSession session, PlanarChannelStreamSource[] sourcesByPlane,
            IStreamTrigger trigger, int triggerPlane, int dataPlane,
            int pre, int post, double expectedRate, int blockSize, Func<bool> cancel)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (sourcesByPlane == null || sourcesByPlane.Length != session.PlaneCount)
                throw new ArgumentException("Exactly one source per planar channel is required.", "sourcesByPlane");
            var sources = (PlanarChannelStreamSource[])sourcesByPlane.Clone();
            long? commonCursor = null, commonEpoch = null;
            object commonClock = null;
            for (int p = 0; p < sources.Length; p++)
            {
                var source = sources[p];
                if (source == null || !object.ReferenceEquals(source.Session, session) || source.PlaneIndex != p)
                    throw new ArgumentException("The sources must belong to the session in plane order.", "sourcesByPlane");
                object clock = source.WireClockIdentity;
                if (sources.Length > 1 && clock == null)
                    throw new ArgumentException("Planar capture needs a shared clock identity.", "sourcesByPlane");
                if (p == 0) commonClock = clock;
                else if (!object.ReferenceEquals(commonClock, clock))
                    throw new ArgumentException("Planar source clocks do not match.", "sourcesByPlane");
                long epoch = source.WireEpoch;
                if (!commonEpoch.HasValue) commonEpoch = epoch;
                else if (commonEpoch.Value != epoch)
                    throw new ArgumentException("Planar source reset epochs do not match.", "sourcesByPlane");
                long cursor = source.CursorGOrUninitialized;
                if (!commonCursor.HasValue) commonCursor = cursor;
                else if (commonCursor.Value != cursor)
                    throw new ArgumentException("Planar source cursors are not aligned; no data was skipped to align them.", "sourcesByPlane");
                RequireSourceHealthy(source, expectedRate, epoch, commonClock);
            }
            PlanarStoreSnapshot initial = session.Store.CaptureSnapshot();
            // Preserve the -1 sentinel even if the store seeded since the
            // source was created: the store must detect a missed prefix.
            long start = initial.IsSeeded ? commonCursor.Value : -1L;
            var scanner = new PlanarAdvancedTriggerScanner(session, trigger, triggerPlane, dataPlane,
                pre, post, expectedRate, start, blockSize);
            long waitFrames = 0;
            try
            {
                RequireGeneration(session, initial.Generation);
                while (true)
                {
                    if (cancel != null && cancel()) return null;
                    RequireGeneration(session, initial.Generation);
                    RequireIndexPolicy(session);
                    for (int p = 0; p < sources.Length; p++)
                        RequireSourceHealthy(sources[p], expectedRate, commonEpoch.Value, commonClock);
                    long before = scanner.Examined;
                    PlanarAdvancedTriggerStep step = scanner.Step();
                    for (int p = 0; p < sources.Length; p++)
                        RequireSourceHealthy(sources[p], expectedRate, commonEpoch.Value, commonClock);
                    RequireGeneration(session, initial.Generation);
                    RequireIndexPolicy(session);
                    if (scanner.CursorG >= 0)
                        for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(scanner.CursorG);
                    if (cancel != null && cancel()) return null;
                    if (step == PlanarAdvancedTriggerStep.Captured) return scanner.Capture;
                    if (step == PlanarAdvancedTriggerStep.WaitingForPost || scanner.Examined == before)
                        session.WaitForNewFrame(ref waitFrames, 20);
                }
            }
            finally
            {
                // Never use an old generation's index to advance a reset store.
                // The caller must also ensure that no successor owns these
                // cursors concurrently; the individual source locks do not
                // make this multi-source update atomic.
                if (scanner.CursorG >= 0 && session.Store.CaptureSnapshot().Generation == initial.Generation)
                {
                    bool sameEpoch = true;
                    for (int p = 0; p < sources.Length; p++)
                        if (sources[p].WireEpoch != commonEpoch.Value) sameEpoch = false;
                    if (sameEpoch)
                        for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(scanner.CursorG);
                }
            }
        }

        private static void RequireGeneration(PlanarLiveSession session, long generation)
        {
            if (session.Store.CaptureSnapshot().Generation != generation)
                throw new InvalidOperationException("Planar trigger store generation changed; capture was discarded.");
        }

        private static void RequireIndexPolicy(PlanarLiveSession session)
        {
            if (!TriggeredAcquisition.AllowApproximateTrigger
                && (session.SampleIndexEstimated || session.Store.SampleIndexEstimated))
                throw new InvalidOperationException("Planar trigger index is estimated; strict index policy requires a new verified acquisition.");
        }

        private static void RequireSourceHealthy(PlanarChannelStreamSource source,
            double expectedRate, long epoch, object clock)
        {
            double actual = source.SampleRateHz;
            if (!source.WireIndexApproximatelyVerified || source.WireEpoch != epoch
                || !object.ReferenceEquals(source.WireClockIdentity, clock)
                || !(expectedRate > 0) || double.IsInfinity(expectedRate)
                || !(actual > 0) || double.IsInfinity(actual)
                || Math.Abs(actual - expectedRate) > expectedRate * 1e-9)
                throw new InvalidOperationException("Planar trigger source index, rate, reset epoch, clock or ingress is no longer valid.");
        }
    }
}
