using System;
using System.Diagnostics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Optional per-attempt observations. Read only after Capture
    /// returns or throws; a caller must not share an instance across calls.
    /// Lag is in software store indices, not proof of physical continuity.</summary>
    public sealed class PlanarAdvancedTriggerDiagnostics
    {
        public long InitialCursorG { get; internal set; }
        public long InitialPublishedG { get; internal set; }
        public long InitialFirstValidG { get; internal set; }
        public long RetentionSamples { get; internal set; }
        public double FirstStepDelayMs { get; internal set; }
        public double TotalMs { get; internal set; }
        public double MaxStepMs { get; internal set; }
        public long Steps { get; internal set; }
        public long ReadCalls { get; internal set; }
        public long Examined { get; internal set; }
        public long LastReadCursorG { get; internal set; }
        public long LastPublishedG { get; internal set; }
        public long LastSkippedSamples { get; internal set; }
        public long MaxKnownLagSamples { get; internal set; }
        public bool HasKnownLag { get; internal set; }
        public string Outcome { get; internal set; }

        internal void Reset()
        {
            InitialCursorG = LastReadCursorG = -1;
            InitialPublishedG = InitialFirstValidG = RetentionSamples = 0;
            FirstStepDelayMs = -1;
            TotalMs = MaxStepMs = 0;
            Steps = ReadCalls = Examined = LastPublishedG = LastSkippedSamples = MaxKnownLagSamples = 0;
            HasKnownLag = false;
            Outcome = "initializing";
        }
    }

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
            return Capture(session, sourcesByPlane, trigger, triggerPlane, dataPlane,
                pre, post, expectedRate, blockSize, cancel, null);
        }

        public static PlanarAdvancedTriggerCapture Capture(
            PlanarLiveSession session, PlanarChannelStreamSource[] sourcesByPlane,
            IStreamTrigger trigger, int triggerPlane, int dataPlane,
            int pre, int post, double expectedRate, int blockSize, Func<bool> cancel,
            PlanarAdvancedTriggerDiagnostics diagnostics)
        {
            long started = diagnostics != null ? Stopwatch.GetTimestamp() : 0L;
            if (diagnostics != null) diagnostics.Reset();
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
            if (diagnostics != null)
            {
                diagnostics.InitialCursorG = start;
                diagnostics.InitialPublishedG = initial.PublishedG;
                diagnostics.InitialFirstValidG = initial.FirstValidG;
                diagnostics.RetentionSamples = session.Store.RetentionCapacitySamples;
                diagnostics.Outcome = "scanning";
            }
            PlanarAdvancedTriggerScanner scanner = null;
            long waitFrames = 0;
            try
            {
                scanner = new PlanarAdvancedTriggerScanner(session, trigger, triggerPlane, dataPlane,
                    pre, post, expectedRate, start, blockSize);
                RequireGeneration(session, initial.Generation);
                while (true)
                {
                    if (cancel != null && cancel())
                    {
                        if (diagnostics != null) diagnostics.Outcome = "cancelled";
                        return null;
                    }
                    RequireGeneration(session, initial.Generation);
                    RequireIndexPolicy(session);
                    for (int p = 0; p < sources.Length; p++)
                        RequireSourceHealthy(sources[p], expectedRate, commonEpoch.Value, commonClock);
                    long before = scanner.Examined;
                    PlanarAdvancedTriggerStep step;
                    if (diagnostics == null) step = scanner.Step();
                    else
                    {
                        long t0 = Stopwatch.GetTimestamp();
                        if (diagnostics.Steps == 0) diagnostics.FirstStepDelayMs = Milliseconds(t0 - started);
                        try { step = scanner.Step(); }
                        finally
                        {
                            double ms = Milliseconds(Stopwatch.GetTimestamp() - t0);
                            diagnostics.Steps++;
                            if (ms > diagnostics.MaxStepMs) diagnostics.MaxStepMs = ms;
                            diagnostics.ReadCalls = scanner.DiagnosticReadCalls;
                            diagnostics.Examined = scanner.Examined;
                            diagnostics.LastReadCursorG = scanner.DiagnosticLastReadCursor;
                            diagnostics.LastPublishedG = scanner.DiagnosticLastPublished;
                            diagnostics.LastSkippedSamples = scanner.DiagnosticLastSkipped;
                            diagnostics.MaxKnownLagSamples = scanner.DiagnosticMaxKnownLag;
                            diagnostics.HasKnownLag = scanner.DiagnosticHasKnownLag;
                        }
                    }
                    for (int p = 0; p < sources.Length; p++)
                        RequireSourceHealthy(sources[p], expectedRate, commonEpoch.Value, commonClock);
                    RequireGeneration(session, initial.Generation);
                    RequireIndexPolicy(session);
                    if (scanner.CursorG >= 0)
                        for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(scanner.CursorG);
                    if (cancel != null && cancel())
                    {
                        if (diagnostics != null) diagnostics.Outcome = "cancelled";
                        return null;
                    }
                    if (step == PlanarAdvancedTriggerStep.Captured)
                    {
                        if (diagnostics != null) diagnostics.Outcome = "captured";
                        return scanner.Capture;
                    }
                    if (step == PlanarAdvancedTriggerStep.WaitingForPost || scanner.Examined == before)
                        session.WaitForNewFrame(ref waitFrames, 20);
                }
            }
            catch
            {
                if (diagnostics != null) diagnostics.Outcome = "fault";
                throw;
            }
            finally
            {
                if (diagnostics != null) diagnostics.TotalMs = Milliseconds(Stopwatch.GetTimestamp() - started);
                // Never use an old generation's index to advance a reset store.
                // The caller must also ensure that no successor owns these
                // cursors concurrently; the individual source locks do not
                // make this multi-source update atomic.
                if (scanner != null && scanner.CursorG >= 0 && session.Store.CaptureSnapshot().Generation == initial.Generation)
                {
                    bool sameEpoch = true;
                    for (int p = 0; p < sources.Length; p++)
                        if (sources[p].WireEpoch != commonEpoch.Value) sameEpoch = false;
                    if (sameEpoch)
                        for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(scanner.CursorG);
                }
            }
        }

        /// <summary>
        /// End an explicitly unmonitored post-capture re-arm interval at the
        /// current published tail. Returns the number of raw grid positions
        /// not examined for triggers, NOT a count of lost samples or events.
        /// Caller must report this dead time and exclusively own all sources.
        /// Refuse a gap, eviction, invalid source or reset rather than hiding it.
        /// Caller must rebuild stateful conditioning (Reset alone may preserve
        /// AC filter state); the next scanner needs fresh state and prehistory.
        /// The expected boundary is an opaque store-and-generation token captured
        /// before the preceding scan, not a pinned range.
        /// </summary>
        public static long RearmAtPublishedTail(PlanarLiveSession session,
            PlanarChannelStreamSource[] sources, double expectedRate, PlanarStoreSnapshot expectedBoundary)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (sources == null || sources.Length != session.PlaneCount)
                throw new ArgumentException("Exactly one source per planar channel is required.", "sources");
            var boundary = session.Store.CaptureSnapshot();
            if (!expectedBoundary.HasSameStoreGeneration(boundary))
                throw new InvalidOperationException("Planar re-arm refused: store identity or generation changed since the capture.");
            RequireIndexPolicy(session);
            long cursor = -1, epoch = -1;
            object clock = null;
            for (int p = 0; p < sources.Length; p++)
            {
                var source = sources[p];
                if (source == null || !object.ReferenceEquals(source.Session, session) || source.PlaneIndex != p)
                    throw new ArgumentException("The sources must belong to the session in plane order.", "sources");
                if (p == 0) { cursor = source.CursorGOrUninitialized; epoch = source.WireEpoch; clock = source.WireClockIdentity; }
                else if (source.CursorGOrUninitialized != cursor || source.WireEpoch != epoch
                    || !object.ReferenceEquals(source.WireClockIdentity, clock))
                    throw new InvalidOperationException("Planar re-arm refused: source cursors, epochs or clocks do not match.");
                if (sources.Length > 1 && clock == null)
                    throw new InvalidOperationException("Planar re-arm requires a shared clock identity.");
                RequireSourceHealthy(source, expectedRate, epoch, clock);
            }
            if (!boundary.IsSeeded || cursor < 0 || cursor < boundary.FirstValidG || cursor > boundary.PublishedG)
                throw new InvalidOperationException("Planar re-arm refused: cursor was uninitialized or fell behind retained data; trigger events may have been missed.");
            long end = boundary.PublishedG;
            if (cursor < end && boundary.Gaps.IntersectsInclusive(cursor, end - 1))
                throw new InvalidOperationException("Planar re-arm refused: a wire gap occurred during the unmonitored interval.");
            RequireGeneration(session, boundary.Generation);
            RequireIndexPolicy(session);
            if (cursor < end && !session.Store.IsSnapshotRangeStillRetained(boundary, cursor, end - 1))
                throw new InvalidOperationException("Planar re-arm refused: unmonitored interval was evicted or reset.");
            for (int p = 0; p < sources.Length; p++)
            {
                if (sources[p].CursorGOrUninitialized != cursor)
                    throw new InvalidOperationException("Planar re-arm refused: source cursor changed.");
                RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
            }
            RequireGeneration(session, boundary.Generation);
            for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(end);
            return end - cursor;
        }

        private static double Milliseconds(long ticks)
        {
            return 1000.0 * ticks / Stopwatch.Frequency;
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
