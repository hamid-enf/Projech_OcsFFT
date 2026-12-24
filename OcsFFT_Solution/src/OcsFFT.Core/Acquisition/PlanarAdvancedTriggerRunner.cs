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
        /// <summary>Round-67: scanner frontier resyncs (evictions
        /// absorbed instead of faulting the capture).</summary>
        public long Resyncs { get; internal set; }
        public string Outcome { get; internal set; }

        internal void Reset()
        {
            InitialCursorG = LastReadCursorG = -1;
            InitialPublishedG = InitialFirstValidG = RetentionSamples = 0;
            FirstStepDelayMs = -1;
            TotalMs = MaxStepMs = 0;
            Steps = ReadCalls = Examined = LastPublishedG = LastSkippedSamples = MaxKnownLagSamples = Resyncs = 0;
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
            if (session.Trace != null) session.Trace.Record(ScopeDataTraceSite.AdvancedStart, start, pre, post);
            int traceStepCounter = 0;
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
                        if (session.Trace != null) session.Trace.Record(ScopeDataTraceSite.AdvancedCancel, scanner.CursorG, scanner.Examined, 0);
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
                            diagnostics.Resyncs = scanner.DiagnosticResyncs;
                        }
                    }
                    if (session.Trace != null && (traceStepCounter++ & 63) == 0)
                        session.Trace.Record(ScopeDataTraceSite.AdvancedStepSampled64, scanner.CursorG, scanner.Examined, (long)step);
                    for (int p = 0; p < sources.Length; p++)
                        RequireSourceHealthy(sources[p], expectedRate, commonEpoch.Value, commonClock);
                    RequireGeneration(session, initial.Generation);
                    RequireIndexPolicy(session);
                    if (scanner.CursorG >= 0)
                        for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(scanner.CursorG);
                    if (cancel != null && cancel())
                    {
                        if (diagnostics != null) diagnostics.Outcome = "cancelled";
                        if (session.Trace != null) session.Trace.Record(ScopeDataTraceSite.AdvancedCancel, scanner.CursorG, scanner.Examined, 0);
                        return null;
                    }
                    if (step == PlanarAdvancedTriggerStep.Captured)
                    {
                        if (diagnostics != null) diagnostics.Outcome = "captured";
                        if (session.Trace != null) session.Trace.Record(ScopeDataTraceSite.AdvancedCapture, scanner.CursorG, scanner.Examined, 0);
                        return scanner.Capture;
                    }
                    if (step == PlanarAdvancedTriggerStep.WaitingForPost || scanner.Examined == before)
                        session.WaitForNewFrame(ref waitFrames, 20);
                }
            }
            catch
            {
                if (session.Trace != null) session.Trace.Record(ScopeDataTraceSite.AdvancedException,
                    scanner != null ? scanner.CursorG : -1L, scanner != null ? scanner.Examined : 0L, 0);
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
        /// Feed the uncaptured post-trigger samples and a frozen retained tail
        /// through the same stateful trigger. This preserves AC filter history
        /// through the paced re-arm; decisions observed here are NOT captured.
        /// Caller owns all sources and the trigger exclusively. A failure or
        /// cancellation retires the trigger; it must not be reused.
        /// </summary>
        public static long FeedPacedRearm(PlanarLiveSession session, PlanarChannelStreamSource[] sources,
            IStreamTrigger trigger, int triggerPlane, int dataPlane, PlanarAdvancedTriggerCapture capture,
            double expectedRate, PlanarStoreSnapshot expectedBoundary, Func<bool> cancel, out long observedMatches)
        {
            observedMatches = 0;
            if (session == null || trigger == null || capture == null) throw new ArgumentNullException("session");
            if (sources == null || sources.Length != session.PlaneCount || capture.WindowsByPlane == null
                || capture.WindowsByPlane.Length != session.PlaneCount || triggerPlane < 0 || triggerPlane >= session.PlaneCount)
                throw new ArgumentException("Incomplete planar re-arm inputs.");
            var paired = trigger as IPairedStreamTrigger;
            if ((paired == null && dataPlane != -1) || (paired != null && (dataPlane < 0 || dataPlane >= session.PlaneCount || dataPlane == triggerPlane)))
                throw new ArgumentException("Invalid paired trigger plane.");
            if (capture.WindowsByPlane[triggerPlane] == null || !(expectedRate > 0) || double.IsInfinity(expectedRate)
                || !(capture.SampleRateHz > 0) || double.IsInfinity(capture.SampleRateHz)
                || Math.Abs(capture.SampleRateHz - expectedRate) > expectedRate * 1e-9)
                throw new ArgumentException("Invalid trigger window or sample rate.");
            int count = capture.WindowsByPlane[triggerPlane].Length;
            int start = capture.TriggerIndexInWindow + 1;
            if (start < 1 || start > count || capture.Examined < 1 || capture.TriggerG < 0)
                throw new ArgumentException("Invalid captured post-trigger range.");
            long cursor = checked(capture.TriggerG + count - capture.TriggerIndexInWindow);
            var boundary = session.Store.CaptureSnapshot();
            if (!expectedBoundary.HasSameStoreGeneration(boundary) || !object.ReferenceEquals(capture.Owner, session.Store)
                || capture.Generation != boundary.Generation)
                throw new InvalidOperationException("Planar re-arm refused: capture, store identity or generation changed.");
            if (!boundary.IsSeeded || cursor > boundary.PublishedG)
                throw new InvalidOperationException("Planar re-arm cursor is unseeded or ahead of published data.");
            if (cursor < boundary.FirstValidG)
            {
                // Round-67: the store lapped the re-arm tail — resume
                // at the oldest retained sample (filter history only;
                // decisions here are never captured) instead of
                // faulting the whole triggered run.
                cursor = boundary.FirstValidG;
                for (int p = 0; p < sources.Length; p++)
                    sources[p].SyncCursorTo(cursor);
            }
            if (cursor < boundary.PublishedG && boundary.Gaps.IntersectsInclusive(cursor, boundary.PublishedG - 1))
                throw new WireCaptureDiscontinuityException("Planar re-arm encountered a wire gap; this candidate was not published.");
            long epoch = -1; object clock = null;
            for (int p = 0; p < sources.Length; p++)
            {
                if (sources[p] == null || !object.ReferenceEquals(sources[p].Session, session) || sources[p].PlaneIndex != p
                    || sources[p].CursorGOrUninitialized != cursor || capture.WindowsByPlane[p] == null
                    || capture.WindowsByPlane[p].Length != count)
                    throw new InvalidOperationException("Planar re-arm source or captured window is misaligned.");
                if (p == 0) { epoch = sources[p].WireEpoch; clock = sources[p].WireClockIdentity; }
                else if (sources[p].WireEpoch != epoch || !object.ReferenceEquals(sources[p].WireClockIdentity, clock))
                    throw new InvalidOperationException("Planar re-arm clocks or epochs differ.");
                if (sources.Length > 1 && clock == null) throw new InvalidOperationException("Planar re-arm requires a shared clock.");
                RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
            }
            RequireIndexPolicy(session);
            long calibration = capture.CalibrationTransitions;
            long rateTransitions = capture.RateTransitions;
            if (session.Store.CalibrationTransitions != calibration || session.Store.RateTransitionsAccepted != rateTransitions)
                throw new InvalidOperationException("Planar re-arm calibration or rate changed since capture.");
            if (cancel != null && cancel()) throw new OperationCanceledException();
            long fed = 0, index = capture.Examined;
            for (int i = start; i < count; i++)
            {
                if ((i & 255) == 0 && cancel != null && cancel()) throw new OperationCanceledException();
                for (int p = 0; p < sources.Length; p++)
                    if (double.IsNaN(capture.WindowsByPlane[p][i]) || double.IsInfinity(capture.WindowsByPlane[p][i]))
                        throw new InvalidOperationException("Planar re-arm encountered invalid post-trigger data.");
                if (paired != null) paired.SetData(capture.WindowsByPlane[dataPlane][i]);
                if (trigger.Feed(index++, capture.WindowsByPlane[triggerPlane][i]) >= 0) observedMatches++;
                fed++;
            }
            var scratch = new double[sources.Length][];
            for (int p = 0; p < scratch.Length; p++) scratch[p] = new double[4096];
            while (cursor < boundary.PublishedG)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                RequireGeneration(session, boundary.Generation);
                RequireIndexPolicy(session);
                if (session.Store.CalibrationTransitions != calibration || session.Store.RateTransitionsAccepted != rateTransitions)
                    throw new InvalidOperationException("Planar re-arm calibration or rate changed.");
                for (int p = 0; p < sources.Length; p++) RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
                long before = cursor, wire, missing, published; int gaps; bool overflow, hole, estimated; double rate;
                int n = session.Store.TryCopySynchronizedContiguousSegment(ref cursor, scratch,
                    (int)Math.Min(4096L, boundary.PublishedG - cursor), out wire, out missing, out gaps,
                    out overflow, out hole, out rate, out estimated, out published);
                if (overflow || missing != 0 || gaps != 0 || n <= 0 || wire != before)
                    throw new InvalidOperationException("Planar re-arm encountered an ingress gap or eviction; no capture was published.");
                if (Math.Abs(rate - expectedRate) > expectedRate * 1e-9 || !(rate > 0))
                    throw new InvalidOperationException("Planar re-arm sample rate changed.");
                for (int i = 0; i < n; i++)
                {
                    for (int p = 0; p < sources.Length; p++)
                        if (double.IsNaN(scratch[p][i]) || double.IsInfinity(scratch[p][i]))
                            throw new InvalidOperationException("Planar re-arm encountered invalid data.");
                    if (paired != null) paired.SetData(scratch[dataPlane][i]);
                    if (trigger.Feed(index++, scratch[triggerPlane][i]) >= 0) observedMatches++;
                    fed++;
                }
                RequireGeneration(session, boundary.Generation);
                if (session.Store.CalibrationTransitions != calibration || session.Store.RateTransitionsAccepted != rateTransitions)
                    throw new InvalidOperationException("Planar re-arm calibration or rate changed.");
                for (int p = 0; p < sources.Length; p++)
                {
                    if (sources[p].CursorGOrUninitialized != before)
                        throw new InvalidOperationException("Planar re-arm source cursor changed during processing.");
                    RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
                }
                for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(cursor);
            }
            RequireGeneration(session, boundary.Generation);
            RequireIndexPolicy(session);
            if (session.Store.CalibrationTransitions != calibration || session.Store.RateTransitionsAccepted != rateTransitions)
                throw new InvalidOperationException("Planar re-arm calibration or rate changed.");
            for (int p = 0; p < sources.Length; p++) RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
            return fed;
        }

        /// <summary>
        /// Recover only the preflight wire-gap refusal of FeedPacedRearm. The
        /// candidate and trigger state must be discarded: the caller must make
        /// a new trigger and wait for fresh prehistory after this frontier.
        /// Returns skipped raw grid positions, including holes, not lost samples
        /// or trigger events. The caller exclusively owns all source cursors.
        /// Reset, eviction, changed calibration/rate, misaligned sources or an
        /// absent known gap remain fatal rather than being silently skipped.
        /// </summary>
        public static long RecoverPacedRearmGap(PlanarLiveSession session, PlanarChannelStreamSource[] sources,
            PlanarAdvancedTriggerCapture capture, double expectedRate, PlanarStoreSnapshot expectedBoundary)
        {
            if (session == null || capture == null) throw new ArgumentNullException("session");
            if (sources == null || sources.Length != session.PlaneCount || capture.WindowsByPlane == null
                || capture.WindowsByPlane.Length != session.PlaneCount || sources.Length == 0
                || capture.WindowsByPlane[0] == null || capture.TriggerIndexInWindow < 0
                || capture.TriggerIndexInWindow >= capture.WindowsByPlane[0].Length
                || capture.TriggerG < 0 || !(expectedRate > 0) || double.IsInfinity(expectedRate)
                || !(capture.SampleRateHz > 0) || double.IsInfinity(capture.SampleRateHz)
                || Math.Abs(capture.SampleRateHz - expectedRate) > expectedRate * 1e-9)
                throw new ArgumentException("Invalid planar gap recovery inputs.");
            int count = capture.WindowsByPlane[0].Length;
            long cursor = checked(capture.TriggerG + count - capture.TriggerIndexInWindow);
            var boundary = session.Store.CaptureSnapshot();
            if (!expectedBoundary.HasSameStoreGeneration(boundary) || !object.ReferenceEquals(capture.Owner, session.Store)
                || capture.Generation != boundary.Generation)
                throw new InvalidOperationException("Planar gap recovery refused: capture or store generation changed.");
            RequireIndexPolicy(session);
            if (session.Store.CalibrationTransitions != capture.CalibrationTransitions
                || session.Store.RateTransitionsAccepted != capture.RateTransitions)
                throw new InvalidOperationException("Planar gap recovery refused: calibration or rate changed.");
            if (!boundary.IsSeeded || cursor < boundary.FirstValidG || cursor >= boundary.PublishedG
                || !boundary.Gaps.IntersectsInclusive(cursor, boundary.PublishedG - 1))
                throw new InvalidOperationException("Planar gap recovery refused: no retained gap at the captured frontier.");
            long epoch = -1; object clock = null;
            for (int p = 0; p < sources.Length; p++)
            {
                var source = sources[p];
                if (source == null || !object.ReferenceEquals(source.Session, session) || source.PlaneIndex != p
                    || source.CursorGOrUninitialized != cursor || capture.WindowsByPlane[p] == null
                    || capture.WindowsByPlane[p].Length != count)
                    throw new InvalidOperationException("Planar gap recovery refused: source or capture alignment changed.");
                if (p == 0) { epoch = source.WireEpoch; clock = source.WireClockIdentity; }
                else if (source.WireEpoch != epoch || !object.ReferenceEquals(source.WireClockIdentity, clock))
                    throw new InvalidOperationException("Planar gap recovery refused: clocks or epochs differ.");
                if (sources.Length > 1 && clock == null)
                    throw new InvalidOperationException("Planar gap recovery requires a shared clock.");
                RequireSourceHealthy(source, expectedRate, epoch, clock);
            }
            RequireGeneration(session, boundary.Generation);
            if (session.Store.CalibrationTransitions != capture.CalibrationTransitions
                || session.Store.RateTransitionsAccepted != capture.RateTransitions
                || !session.Store.IsSnapshotRangeStillRetained(boundary, cursor, boundary.PublishedG - 1))
                throw new InvalidOperationException("Planar gap recovery refused: range, calibration or rate changed.");
            for (int p = 0; p < sources.Length; p++)
            {
                if (sources[p].CursorGOrUninitialized != cursor)
                    throw new InvalidOperationException("Planar gap recovery refused: source cursor changed.");
                RequireSourceHealthy(sources[p], expectedRate, epoch, clock);
            }
            RequireGeneration(session, boundary.Generation);
            for (int p = 0; p < sources.Length; p++) sources[p].SyncCursorTo(boundary.PublishedG);
            return boundary.PublishedG - cursor;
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
                throw new WireCaptureDiscontinuityException("Planar re-arm refused: a wire gap occurred during the unmonitored interval.");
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
