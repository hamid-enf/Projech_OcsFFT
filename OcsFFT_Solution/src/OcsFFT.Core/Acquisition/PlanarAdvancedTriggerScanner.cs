using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    public enum PlanarAdvancedTriggerStep
    {
        Searching,
        WaitingForPost,
        Captured
    }

    /// <summary>A bounded capture indexed on the store grid. Estimated indices
    /// are marked, not certified as physical wire indices.</summary>
    public sealed class PlanarAdvancedTriggerCapture
    {
        public readonly double[][] WindowsByPlane;
        public readonly long TriggerG;
        public readonly int TriggerIndexInWindow;
        public readonly long Examined;
        public readonly double SampleRateHz;
        public readonly bool Estimated;
        internal readonly long CalibrationTransitions;
        internal readonly long RateTransitions;
        internal readonly long Generation;
        internal readonly PlanarAcquisitionStore Owner;

        internal PlanarAdvancedTriggerCapture(double[][] windows, long triggerG,
            int pre, long examined, double rate, bool estimated, long calibrationTransitions, long rateTransitions,
            long generation, PlanarAcquisitionStore owner)
        {
            WindowsByPlane = windows;
            TriggerG = triggerG;
            TriggerIndexInWindow = pre;
            Examined = examined;
            SampleRateHz = rate;
            Estimated = estimated;
            CalibrationTransitions = calibrationTransitions;
            RateTransitions = rateTransitions;
            Generation = generation;
            Owner = owner;
        }
    }

    /// <summary>
    /// Incremental, single-consumer advanced trigger over synchronized planar
    /// reads. The scope uses it via a runner in selected non-segmented paths.
    /// Each Step scans at most one block; the caller owns waiting and cancellation.
    /// An exception retires the scanner; it must not be reused. It neither pins
    /// store pages nor establishes physical continuity or certified wire indices.
    /// Ingress is checked around reads, not atomically with subsequent use of
    /// the result. Decimation, cancellation, timeouts and UI orchestration are
    /// outside the scanner; this alone is not a complete capture path.
    /// </summary>
    public sealed class PlanarAdvancedTriggerScanner
    {
        // Sample payload only: managed array overhead and other consumers are
        // outside this budget. Refuse before allocation, never truncate a window.
        public const long MaxSamplePayloadBytes = 128L * 1024 * 1024;
        private const int CaptureCopyChunkSamples = 16384;
        private readonly PlanarLiveSession _session;
        private readonly IStreamTrigger _trigger;
        private readonly IPairedStreamTrigger _paired;
        private readonly int _triggerPlane, _dataPlane, _pre, _post, _blockSize;
        private readonly double _expectedRate;
        private readonly double[][] _scratch, _windows;
        private readonly long _generation, _calibrationTransitions, _rateTransitions;
        private long _cursor, _examined, _triggerG = -1L, _triggerExamined;
        private bool _estimated, _failed;

        public long CursorG { get { return _cursor; } }
        // Observations are taken from the same locked read as the samples;
        // they do not require another store lock or imply physical continuity.
        internal long DiagnosticReadCalls { get; private set; }
        internal long DiagnosticLastReadCursor { get; private set; }
        internal long DiagnosticLastPublished { get; private set; }
        internal long DiagnosticLastSkipped { get; private set; }
        internal long DiagnosticMaxKnownLag { get; private set; }
        internal bool DiagnosticHasKnownLag { get; private set; }
        /// <summary>Round-67: times the scan fell behind retained
        /// data and resynced to the retained frontier instead of
        /// faulting (the fault looped forever on a borrowed bench
        /// session that laps the scan — 2026-12-25 log, gens 16-19).
        /// Evicted samples are lost; the trigger re-arms on fresh
        /// retained data, exactly like RecoverPacedRearmGap.</summary>
        internal long DiagnosticResyncs { get; private set; }
        /// <summary>Number of trigger samples fed, including a pending or completed firing sample.</summary>
        public long Examined { get { return _triggerG >= 0 ? _triggerExamined : _examined; } }
        public PlanarAdvancedTriggerCapture Capture { get; private set; }

        public PlanarAdvancedTriggerScanner(PlanarLiveSession session, IStreamTrigger trigger,
            int triggerPlane, int dataPlane, int pre, int post, double expectedRate,
            long startG, int blockSize)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (trigger == null) throw new ArgumentNullException("trigger");
            if (triggerPlane < 0 || triggerPlane >= session.PlaneCount)
                throw new ArgumentOutOfRangeException("triggerPlane");
            var paired = trigger as IPairedStreamTrigger;
            if (paired != null && (dataPlane < 0 || dataPlane >= session.PlaneCount || dataPlane == triggerPlane))
                throw new ArgumentException("A paired trigger requires a distinct data plane.", "dataPlane");
            if (paired == null && dataPlane != -1)
                throw new ArgumentException("A single-input trigger cannot have a data plane.", "dataPlane");
            long total = (long)pre + post;
            if (pre < 0 || post < 1 || total > int.MaxValue)
                throw new ArgumentOutOfRangeException("pre", "Trigger window cannot fit an indexed buffer.");
            if (blockSize < 1 || blockSize > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints
                || total + blockSize > session.Store.RetentionCapacitySamples)
                throw new ArgumentOutOfRangeException("blockSize", "Scan block and window must fit the retained store.");
            if ((total + blockSize) * session.PlaneCount > MaxSamplePayloadBytes / sizeof(double))
                throw new ArgumentOutOfRangeException("pre", "Planar trigger sample payload exceeds its budget.");
            if (!(expectedRate > 0) || double.IsInfinity(expectedRate))
                throw new ArgumentOutOfRangeException("expectedRate");
            if (startG < -1) throw new ArgumentOutOfRangeException("startG");

            _session = session;
            _trigger = trigger;
            _paired = paired;
            _triggerPlane = triggerPlane;
            _dataPlane = dataPlane;
            _pre = pre;
            _post = post;
            _blockSize = blockSize;
            _expectedRate = expectedRate;
            _cursor = startG;
            _scratch = new double[session.PlaneCount][];
            _windows = new double[session.PlaneCount][];
            for (int p = 0; p < session.PlaneCount; p++)
            {
                _scratch[p] = new double[blockSize];
                _windows[p] = new double[(int)total];
            }
            _generation = session.Store.CaptureSnapshot().Generation;
            _calibrationTransitions = session.Store.CalibrationTransitions;
            _rateTransitions = session.Store.RateTransitionsAccepted;
            RequireUnchangedIngress();
            _trigger.Reset();
        }

        private void RequireUnchangedIngress()
        {
            var store = _session.Store;
            if (_session.RejectedFrames != 0 || _session.FaultCount != 0 || store.IsFaulted)
                throw new InvalidOperationException("Planar trigger ingress was rejected or faulted.");
            if (store.CaptureSnapshot().Generation != _generation
                || store.CalibrationTransitions != _calibrationTransitions
                || store.RateTransitionsAccepted != _rateTransitions
                || store.RateTransitionsRejected != 0)
                throw new InvalidOperationException("Planar trigger store generation, calibration or rate changed; re-arm acquisition.");
        }

        private void RequireExpectedRate(double rate)
        {
            if (!(rate > 0.0) || double.IsInfinity(rate)
                || Math.Abs(rate - _expectedRate) > _expectedRate * 1e-9)
                throw new InvalidOperationException("Planar trigger data rate does not match the armed timebase.");
        }

        public PlanarAdvancedTriggerStep Step()
        {
            if (_failed) throw new InvalidOperationException("The planar trigger scanner has been retired.");
            if (Capture != null) return PlanarAdvancedTriggerStep.Captured;
            try
            {
                RequireUnchangedIngress();
                if (_triggerG >= 0) return CopyPendingWindow();

                long wireStart, missing, published;
                int gaps;
                bool overflow, holeCapped, estimated;
                double rate;
                long readCursor = _cursor;
                int got = _session.Store.TryCopySynchronizedContiguousSegment(ref _cursor, _scratch, _blockSize,
                    out wireStart, out missing, out gaps, out overflow, out holeCapped, out rate, out estimated, out published);
                DiagnosticReadCalls++;
                DiagnosticLastReadCursor = readCursor;
                DiagnosticLastPublished = published;
                DiagnosticLastSkipped = missing;
                if (readCursor >= 0 && published >= readCursor)
                {
                    long lag = published - readCursor;
                    if (!DiagnosticHasKnownLag || lag > DiagnosticMaxKnownLag) DiagnosticMaxKnownLag = lag;
                    DiagnosticHasKnownLag = true;
                }
                RequireUnchangedIngress();
                if (overflow)
                {
                    // Round-67: the producer lapped the scan (a borrowed
                    // bench session keeps writing) — the cursor is behind
                    // retained data. Resync to the first retained/copied
                    // sample, reset the trigger (its filter history now
                    // describes evicted data), and keep searching. The
                    // old throw retired the scanner and the scope's
                    // re-arm picked another stale cursor, faulting forever
                    // with no data shown (2026-12-25 log).
                    if (got > 0) _cursor = wireStart;
                    else
                    {
                        var snap = _session.Store.CaptureSnapshot();
                        _cursor = snap.IsSeeded ? snap.FirstValidG : published;
                    }
                    _trigger.Reset();
                    _examined = 0;
                    DiagnosticResyncs++;
                    return PlanarAdvancedTriggerStep.Searching;
                }
                if (missing > 0 || gaps > 0)
                {
                    // A re-arm may resume at the first copied sample after the
                    // discontinuity, not after a whole unread scratch block.
                    if (got > 0) _cursor = wireStart;
                    throw new WireCaptureDiscontinuityException("Planar trigger scan encountered a wire gap.", missing, gaps, 0);
                }
                if (got == 0) return PlanarAdvancedTriggerStep.Searching;
                RequireExpectedRate(rate);
                _estimated |= estimated;
                for (int i = 0; i < got; i++)
                {
                    for (int p = 0; p < _scratch.Length; p++)
                        if (double.IsNaN(_scratch[p][i]) || double.IsInfinity(_scratch[p][i]))
                            throw new InvalidOperationException("Planar trigger scan encountered invalid data or calibration.");
                    if (_paired != null) _paired.SetData(_scratch[_dataPlane][i]);
                    long fired = _trigger.Feed(_examined, _scratch[_triggerPlane][i]);
                    if (fired >= 0 && _examined >= _pre)
                    {
                        _triggerG = wireStart + i;
                        _triggerExamined = _examined + 1L;
                        _cursor = _triggerG + 1L;
                        return CopyPendingWindow();
                    }
                    _examined++;
                }
                return PlanarAdvancedTriggerStep.Searching;
            }
            catch
            {
                _failed = true;
                throw;
            }
        }

        private PlanarAdvancedTriggerStep CopyPendingWindow()
        {
            double rate;
            bool estimated;
            PlanarCaptureWindowStatus status = _session.Store.TryCopyPlanarCaptureWindowChunked(
                _triggerG - _pre, _pre + _post, _windows, CaptureCopyChunkSamples, out rate, out estimated);
            RequireUnchangedIngress();
            if (status == PlanarCaptureWindowStatus.WaitingForData)
                return PlanarAdvancedTriggerStep.WaitingForPost;
            if (status == PlanarCaptureWindowStatus.Gap)
                throw new WireCaptureDiscontinuityException("Planar trigger window crossed a wire gap.");
            if (status == PlanarCaptureWindowStatus.Evicted)
                throw new InvalidOperationException("Planar trigger window was evicted before completion; restart acquisition or reduce the rate/window.");
            if (status != PlanarCaptureWindowStatus.Success)
                throw new InvalidOperationException("Planar trigger window unavailable: " + status.ToString());
            RequireExpectedRate(rate);
            _cursor = checked(_triggerG + _post);
            Capture = new PlanarAdvancedTriggerCapture(_windows, _triggerG, _pre,
                _triggerExamined, rate, _estimated || estimated, _calibrationTransitions, _rateTransitions, _generation, _session.Store);
            return PlanarAdvancedTriggerStep.Captured;
        }
    }
}
