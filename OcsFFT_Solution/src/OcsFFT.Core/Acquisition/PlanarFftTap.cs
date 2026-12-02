// =====================================================================
// ENF OcsFFT — Core / Acquisition / PlanarFftTap.cs
// M1: Direct lockstep-planar live FFT tail reader.
// Reads the newest contiguous post-gap, single-rate, front-end-conditioned
// tail straight from PlanarAcquisitionStore without waking the M2
// Double[][] compatibility bridge or allocating per-packet buffers.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Metadata associated with a successful <see cref="PlanarFftTap.TrySnapshotLatest"/> copy.
    /// Validation is instantaneous, not an atomic transaction with later consumers.
    /// </summary>
    public struct PlanarFftSnapshotInfo
    {
        public int Copied;
        public long EndPublishedG;
        /// <summary>Opaque process-local tap/plane observation token, not a sample index or device clock.</summary>
        public long EpochToken;
        public double SampleRateHz;
        public long LastHoleMissingSamples;
        public long LastHoleSeq;
        public ChannelFrontEndState ObservedFrontEnd;
        public bool WarmupSufficient;
        public bool RetryOrEvicted;
    }

    /// <summary>
    /// Lockstep-planar live FFT reader over <see cref="PlanarLiveSession"/>.
    /// Thread-safe per channel across concurrent UI and worker callers.
    /// </summary>
    public sealed class PlanarFftTap
    {
        private readonly PlanarLiveSession _session;
        private readonly ScopeChannel[] _scopeChannels;
        private readonly int _channelCount;
        private readonly PlanarConditioningTracker[] _trackers;
        private readonly object[] _planeGates;
        private readonly double[][] _procRawScratch;
        private readonly double[][] _procOutScratch;
        // Deterministic tests inject mutations just before validation.
        internal Action TestBeforeFftValidation;
        // Invoked after initial validation but before publishing an epoch stamp.
        internal Action TestBeforeEpochObservation;
        internal Action<int> TestAfterMsoPlane;
        private sealed class ProcessingConfig
        {
            internal readonly AcquireMode Mode;
            internal readonly int Decim, Average;
            internal readonly long Revision;
            internal ProcessingConfig(AcquireMode mode, int decim, int average, long revision)
            { Mode = mode; Decim = decim; Average = average; Revision = revision; }
        }
        private readonly object _processingGate = new object();
        private volatile ProcessingConfig _processing = new ProcessingConfig(AcquireMode.Sample, 1, 1, 0L);
        private sealed class EpochStamp
        {
            internal bool HasValue;
            internal long Generation, FrontRevision, Calibration, RateTransitions, ProcessingRevision, Token;
        }
        private readonly EpochStamp[] _epochStamps;
        // Tokens are opaque, process-unique for this tap type, and never
        // reused. Avoid compressing several counters into a collision-prone hash.
        private static readonly object EpochTokenGate = new object();
        private static long _nextEpochToken;

        public PlanarFftTap(PlanarLiveSession session, ScopeChannel[] scopeChannels, int channelCount)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (scopeChannels == null) throw new ArgumentNullException("scopeChannels");
            if (channelCount <= 0 || channelCount > scopeChannels.Length)
                throw new ArgumentOutOfRangeException("channelCount");
            _session = session;
            // Own the slots, while retaining the live channel objects. A
            // caller must not silently swap an equal-revision frontend into
            // an existing tap/epoch by mutating its source array.
            _scopeChannels = (ScopeChannel[])scopeChannels.Clone();
            _channelCount = channelCount;
            _trackers = new PlanarConditioningTracker[session.PlaneCount];
            _planeGates = new object[session.PlaneCount];
            _procRawScratch = new double[session.PlaneCount][];
            _procOutScratch = new double[session.PlaneCount][];
            _epochStamps = new EpochStamp[session.PlaneCount];
            for (int p = 0; p < session.PlaneCount; p++)
            {
                _trackers[p] = new PlanarConditioningTracker();
                _planeGates[p] = new object();
                _epochStamps[p] = new EpochStamp();
            }
        }

        public void SetAcquisitionProcessing(AcquireMode acquireMode, int decimFactor, int avgCount)
        {
            int d = decimFactor > 1 ? decimFactor : 1;
            int a = avgCount > 1 ? avgCount : 1;
            lock (_processingGate)
            {
                ProcessingConfig current = _processing;
                if (current.Mode == acquireMode && current.Decim == d && current.Average == a) return;
                _processing = new ProcessingConfig(acquireMode, d, a, checked(current.Revision + 1L));
            }
        }

        public ChannelFrontEndState FrontEndOf(int scopeChannelIndex)
        {
            if (scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount) return null;
            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            return sc != null ? sc.SnapshotFrontEnd() : null;
        }

        public bool TryGetCursor(int scopeChannelIndex, out long publishedG, out long epochToken)
        {
            publishedG = 0L;
            epochToken = 0L;
            if (_session.FaultCount > 0 || _session.Store.IsFaulted
                || scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount)
                return false;
            int plane = _session.GetPlaneForScopeChannel(scopeChannelIndex);
            if (plane < 0) return false;

            ChannelLinearMap ignoredMap; long calibration, rateTransitions;
            PlanarStoreSnapshot snap = _session.Store.CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions);
            if (!snap.IsSeeded || snap.PublishedG <= snap.FirstValidG || !(snap.SampleRateHz > 0.0))
                return false;

            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            ProcessingConfig config = _processing;
            long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
            if ((frontRev & 1L) != 0L || (sc != null && !sc.IsFrontEndObservationCurrent(frontRev))
                || !object.ReferenceEquals(config, _processing)) return false;
            Action hook = TestBeforeEpochObservation;
            if (hook != null) hook();
            long observedToken;
            if (!TryObserveEpoch(plane, sc, snap, frontRev, calibration, rateTransitions, config,
                snap.PublishedG - 1L, snap.PublishedG - 1L, out observedToken)) return false;
            publishedG = snap.PublishedG;
            epochToken = observedToken;
            return true;
        }

        public bool IsEpochCurrent(int scopeChannelIndex, long epochToken)
        {
            if (_session.FaultCount > 0 || _session.Store.IsFaulted
                || scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount)
                return false;
            int plane = _session.GetPlaneForScopeChannel(scopeChannelIndex);
            if (plane < 0) return false;
            ChannelLinearMap ignoredMap; long calibration, rateTransitions;
            PlanarStoreSnapshot snap = _session.Store.CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions);
            if (!snap.IsSeeded) return false;
            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            ProcessingConfig config = _processing;
            long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
            if ((frontRev & 1L) != 0L || (sc != null && !sc.IsFrontEndObservationCurrent(frontRev))
                || !object.ReferenceEquals(config, _processing)) return false;
            Action hook = TestBeforeEpochObservation;
            if (hook != null) hook();
            long observedToken;
            return TryObserveEpoch(plane, sc, snap, frontRev, calibration, rateTransitions, config,
                -1L, -1L, out observedToken) && observedToken == epochToken;
        }

        public bool TrySnapshotLatest(int scopeChannelIndex, double[] dest, out PlanarFftSnapshotInfo info)
        {
            return TrySnapshotAtEnd(scopeChannelIndex, dest, -1L, out info);
        }

        public bool TrySnapshotAtEnd(int scopeChannelIndex, double[] dest, long exactEndExclusive,
            out PlanarFftSnapshotInfo info)
        {
            info = default(PlanarFftSnapshotInfo);
            if (dest == null || dest.Length == 0 || _session.FaultCount > 0 || _session.Store.IsFaulted
                || scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount)
                return false;
            int plane = _session.GetPlaneForScopeChannel(scopeChannelIndex);
            if (plane < 0) return false;

            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            PlanarAcquisitionStore store = _session.Store;
            const int MaxAttempts = 2;

            lock (_planeGates[plane])
            {
                ProcessingConfig config = _processing;
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    if (!object.ReferenceEquals(config, _processing))
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        return false;
                    }
                    ChannelLinearMap ignoredMap; long calibration, rateTransitions;
                    PlanarStoreSnapshot boundary = store.CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions);
                    if (!boundary.IsSeeded || boundary.PublishedG <= boundary.FirstValidG)
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }

                    long endG = exactEndExclusive >= 0L ? exactEndExclusive : boundary.PublishedG;
                    long minStart = boundary.FirstValidG;
                    if (endG <= minStart || endG > boundary.PublishedG)
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }
                    double segRateHz = boundary.SampleRateHz;
                    if (boundary.TimeAxis != null)
                    {
                        TimeAxisBreak seg;
                        if (boundary.TimeAxis.TryGetSegmentAt(endG - 1L, out seg)
                            && seg.SecondsPerSample > 0.0)
                        {
                            segRateHz = 1.0 / seg.SecondsPerSample;
                            if (seg.StartIndex > minStart) minStart = seg.StartIndex;
                        }
                    }
                    if (!(segRateHz > 0.0) || double.IsNaN(segRateHz) || double.IsInfinity(segRateHz))
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }

                    long lastHoleMissing = 0L;
                    long lastHoleSeq = 0L;
                    GapLedgerSnapshot gaps = boundary.Gaps;
                    if (gaps != null && gaps.Count > 0)
                    {
                        int gi = gaps.FirstEndingAfter(minStart);
                        for (int i = gi; i < gaps.Count; i++)
                        {
                            GapInterval hole = gaps[i];
                            if (hole.StartG >= endG) break;
                            if (hole.EndG > minStart) minStart = hole.EndG;
                            lastHoleMissing = hole.EndG - hole.StartG;
                            lastHoleSeq = hole.EndG;
                        }
                    }

                    AcquireMode mode = config.Mode;
                    int decim = config.Decim;
                    int avgCount = config.Average;
                    double effRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(segRateHz, mode, decim);
                    if (!(effRateHz > 0.0))
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }
                    long rawPerOut = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, decim);
                    bool needPair = mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope || mode == AcquireMode.HighRes;
                    long alignStep = needPair ? 2L * Math.Max(1, decim) : Math.Max(1, decim);

                    long available = endG - minStart;
                    if (available < rawPerOut || available < alignStep)
                    {
                        info = new PlanarFftSnapshotInfo
                        {
                            EndPublishedG = endG,
                            SampleRateHz = effRateHz,
                            LastHoleMissingSamples = lastHoleMissing,
                            LastHoleSeq = lastHoleSeq
                        };
                        return false;
                    }

                    // The live ScopeChannel uses the post-decimation, pre-mode
                    // rate. Direct window conditioning below is a separate
                    // algorithm; this setting alone does not prove filter parity.
                    if (sc != null) sc.SetSampleRate(segRateHz / Math.Max(1, decim));
                    long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
                    if ((frontRev & 1L) != 0L)
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        continue;
                    }

                    ChannelLinearMap displayMap = _trackers[plane].UpdateAndGetDisplayMapAtBoundary(
                        store, plane, sc, boundary, calibration, rateTransitions, endG, segRateHz);
                    if (!displayMap.IsValid)
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }

                    bool bwLimit = sc != null && sc.BwLimit;
                    bool warmupSufficient;
                    bool completeFinite;
                    int valid;
                    int copiedOut;
                    long startG;

                    if (mode == AcquireMode.Sample && decim <= 1)
                    {
                        int take = (int)Math.Min(available, (long)dest.Length);
                        startG = endG - take;
                        valid = PlanarConditioningTracker.ReadConditionedWindow(
                            store, plane, startG, take, displayMap, bwLimit, segRateHz, dest, 0, out warmupSufficient);
                        copiedOut = take;
                        completeFinite = valid == take;
                    }
                    else
                    {
                        long maxRawCap = Math.Min(available, Math.Max((long)dest.Length, (long)dest.Length * rawPerOut));
                        if (maxRawCap > 4194304L) maxRawCap = 4194304L;
                        maxRawCap = (maxRawCap / alignStep) * alignStep;
                        if (maxRawCap < alignStep)
                        {
                            info = new PlanarFftSnapshotInfo
                            {
                                EndPublishedG = endG,
                                SampleRateHz = effRateHz,
                                LastHoleMissingSamples = lastHoleMissing,
                                LastHoleSeq = lastHoleSeq
                            };
                            return false;
                        }
                        int rawTake = (int)maxRawCap;
                        startG = endG - rawTake;
                        if (_procRawScratch[plane] == null || _procRawScratch[plane].Length < rawTake)
                            _procRawScratch[plane] = new double[rawTake];
                        if (_procOutScratch[plane] == null || _procOutScratch[plane].Length < rawTake)
                            _procOutScratch[plane] = new double[rawTake];
                        double[] rawBuf = _procRawScratch[plane];
                        double[] outBuf = _procOutScratch[plane];

                        int rawValid = PlanarConditioningTracker.ReadConditionedWindow(
                            store, plane, startG, rawTake, displayMap, bwLimit, segRateHz, rawBuf, 0, out warmupSufficient);
                        int outLen;
                        valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            rawBuf, rawTake, mode, decim, avgCount, outBuf, out outLen);
                        copiedOut = outLen > dest.Length ? dest.Length : outLen;
                        if (copiedOut > 0)
                            Array.Copy(outBuf, outLen - copiedOut, dest, 0, copiedOut);
                        completeFinite = rawValid == rawTake && valid == outLen;
                    }

                    Action fftHook = TestBeforeFftValidation;
                    if (fftHook != null) fftHook();
                    if (!store.IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L))
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        continue;
                    }

                    ChannelFrontEndState observed = null;
                    if (sc != null && !sc.TryCompleteFrontEndObservation(frontRev, out observed))
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        continue;
                    }

                    if (!object.ReferenceEquals(config, _processing))
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        return false;
                    }
                    // An FFT block must be entirely finite; valid counts
                    // positions, not a usable prefix after a NaN/Infinity.
                    if (!completeFinite || copiedOut <= 0)
                    {
                        info = new PlanarFftSnapshotInfo
                        {
                            EndPublishedG = endG,
                            SampleRateHz = effRateHz,
                            LastHoleMissingSamples = lastHoleMissing,
                            LastHoleSeq = lastHoleSeq
                        };
                        return false;
                    }

                    Action epochHook = TestBeforeEpochObservation;
                    if (epochHook != null) epochHook();
                    long epochToken;
                    if (!TryObserveEpoch(plane, sc, boundary, frontRev, calibration, rateTransitions, config,
                        startG, endG - 1L, out epochToken))
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        return false;
                    }
                    info = new PlanarFftSnapshotInfo
                    {
                        Copied = copiedOut,
                        EndPublishedG = endG,
                        EpochToken = epochToken,
                        SampleRateHz = effRateHz,
                        LastHoleMissingSamples = lastHoleMissing,
                        LastHoleSeq = lastHoleSeq,
                        ObservedFrontEnd = observed,
                        WarmupSufficient = warmupSufficient,
                        RetryOrEvicted = false
                    };
                    return true;
                }
            }
            return false;
        }

        public bool TrySnapshotSynchronizedTail(int maxSamples, double[][] buffersByScopeChannel,
            out int copiedPerChannel, out int channelMask, out long endPublishedG, out double sampleRateHz, out string refusal)
        {
            copiedPerChannel = 0;
            channelMask = 0;
            endPublishedG = 0L;
            sampleRateHz = 0.0;
            refusal = null;
            if (maxSamples <= 0)
            {
                refusal = "Scope Tap snapshot depth must be positive.";
                return false;
            }
            if (buffersByScopeChannel == null || buffersByScopeChannel.Length < _channelCount)
            {
                refusal = "Planar MSO buffer slots do not cover all scope channels.";
                return false;
            }
            if (_session.FaultCount > 0 || _session.Store.IsFaulted)
            {
                refusal = "Planar acquisition store faulted; wait for a fresh run.";
                return false;
            }

            int planeCount = _session.PlaneCount;
            if (planeCount <= 0) return false;
            // Every returned prefix must represent the same suffix. A shorter
            // slot constrains all channels before the raw window is selected.
            int commonCapacity = maxSamples;
            for (int p = 0; p < planeCount; p++)
            {
                int idx = _session.GetScopeChannelForPlane(p);
                if (idx < 0 || idx >= _channelCount || idx >= 32 || buffersByScopeChannel[idx] == null
                    || buffersByScopeChannel[idx].Length == 0)
                {
                    refusal = "Planar MSO channel buffer is missing or empty.";
                    return false;
                }
                for (int q = 0; q < p; q++)
                {
                    int previous = _session.GetScopeChannelForPlane(q);
                    if (object.ReferenceEquals(buffersByScopeChannel[idx], buffersByScopeChannel[previous]))
                    {
                        refusal = "Planar MSO channel buffers must not alias.";
                        return false;
                    }
                }
                commonCapacity = Math.Min(commonCapacity, buffersByScopeChannel[idx].Length);
            }
            Span<long> frontRevisions = planeCount <= 64 ? stackalloc long[planeCount] : new long[planeCount];
            PlanarAcquisitionStore store = _session.Store;
            const int MaxAttempts = 2;
            ProcessingConfig config = _processing;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                if (!object.ReferenceEquals(config, _processing))
                {
                    refusal = "Planar MSO processing changed during snapshot; wait and retry.";
                    return false;
                }
                ChannelLinearMap ignoredMap; long calibration, rateTransitions;
                PlanarStoreSnapshot boundary = store.CaptureConditioningBoundary(0, out ignoredMap, out calibration, out rateTransitions);
                if (!boundary.IsSeeded || boundary.PublishedG <= boundary.FirstValidG)
                    return false;

                long endG = boundary.PublishedG;
                long minStart = boundary.FirstValidG;
                double segRateHz = boundary.SampleRateHz;
                if (boundary.TimeAxis != null)
                {
                    TimeAxisBreak seg;
                    if (boundary.TimeAxis.TryGetSegmentAt(endG - 1L, out seg)
                        && seg.SecondsPerSample > 0.0)
                    {
                        segRateHz = 1.0 / seg.SecondsPerSample;
                        if (seg.StartIndex > minStart) minStart = seg.StartIndex;
                    }
                }
                if (!(segRateHz > 0.0) || double.IsNaN(segRateHz) || double.IsInfinity(segRateHz))
                {
                    refusal = "Planar sample rate must be positive and finite.";
                    return false;
                }

                GapLedgerSnapshot gaps = boundary.Gaps;
                if (gaps != null && gaps.Count > 0)
                {
                    int gi = gaps.FirstEndingAfter(minStart);
                    for (int i = gi; i < gaps.Count; i++)
                    {
                        GapInterval hole = gaps[i];
                        if (hole.StartG >= endG) break;
                        if (hole.EndG > minStart) minStart = hole.EndG;
                    }
                }

                AcquireMode mode = config.Mode;
                int decim = config.Decim;
                int avgCount = config.Average;
                double effRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(segRateHz, mode, decim);
                if (!(effRateHz > 0.0))
                {
                    refusal = "Planar effective sample rate must be positive and finite.";
                    return false;
                }
                long rawPerOut = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, decim);
                bool needPair = mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope || mode == AcquireMode.HighRes;
                long alignStep = needPair ? 2L * Math.Max(1, decim) : Math.Max(1, decim);

                long available = endG - minStart;
                if (available < rawPerOut || available < alignStep)
                {
                    refusal = "Planar MSO tail interrupted by a wire gap; wait for the next continuous frame.";
                    return false;
                }

                long startG;
                int rawTake;
                int expectedOutMax = commonCapacity;
                if (mode == AcquireMode.Sample && decim <= 1)
                {
                    rawTake = (int)Math.Min(available, (long)commonCapacity);
                    startG = endG - rawTake;
                }
                else
                {
                    long maxRawCap = Math.Min(available, Math.Max((long)commonCapacity, (long)commonCapacity * rawPerOut));
                    if (maxRawCap > 4194304L) maxRawCap = 4194304L;
                    maxRawCap = (maxRawCap / alignStep) * alignStep;
                    if (maxRawCap < alignStep)
                    {
                        refusal = "Planar MSO tail waiting for an aligned processing group.";
                        return false;
                    }
                    rawTake = (int)maxRawCap;
                    startG = endG - rawTake;
                }

                bool retry = false;
                int filledMask = 0;
                int minCopiedOut = int.MaxValue;

                for (int p = 0; p < planeCount; p++)
                {
                    int scIdx = _session.GetScopeChannelForPlane(p);
                    if (scIdx < 0 || scIdx >= buffersByScopeChannel.Length
                        || buffersByScopeChannel[scIdx] == null
                        || (mode == AcquireMode.Sample && decim <= 1 && buffersByScopeChannel[scIdx].Length < rawTake))
                    {
                        refusal = "Planar MSO channel buffer is undersized.";
                        return false;
                    }
                    ScopeChannel sc = _scopeChannels[scIdx];
                    lock (_planeGates[p])
                    {
                        // The vertical front-end runs before HighRes pair averaging.
                        if (sc != null) sc.SetSampleRate(segRateHz / Math.Max(1, decim));
                        long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
                        if ((frontRev & 1L) != 0L)
                        {
                            retry = true;
                            break;
                        }
                        ChannelLinearMap displayMap = _trackers[p].UpdateAndGetDisplayMapAtBoundary(
                            store, p, sc, boundary, calibration, rateTransitions, endG, segRateHz);
                        if (!displayMap.IsValid)
                        {
                            retry = true;
                            break;
                        }
                        bool bwLimit = sc != null && sc.BwLimit;
                        bool ignoredWarmup;
                        int valid;
                        int chCopied;
                        if (mode == AcquireMode.Sample && decim <= 1)
                        {
                            valid = PlanarConditioningTracker.ReadConditionedWindow(
                                store, p, startG, rawTake, displayMap, bwLimit, segRateHz,
                                buffersByScopeChannel[scIdx], 0, out ignoredWarmup);
                            chCopied = rawTake;
                            if (valid != rawTake) retry = true;
                        }
                        else
                        {
                            if (_procRawScratch[p] == null || _procRawScratch[p].Length < rawTake)
                                _procRawScratch[p] = new double[rawTake];
                            if (_procOutScratch[p] == null || _procOutScratch[p].Length < rawTake)
                                _procOutScratch[p] = new double[rawTake];
                            double[] rawBuf = _procRawScratch[p];
                            double[] outBuf = _procOutScratch[p];
                            int rawValid = PlanarConditioningTracker.ReadConditionedWindow(
                                store, p, startG, rawTake, displayMap, bwLimit, segRateHz,
                                rawBuf, 0, out ignoredWarmup);
                            int outLen;
                            valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                                rawBuf, rawTake, mode, decim, avgCount, outBuf, out outLen);
                            int cap = Math.Min(expectedOutMax, buffersByScopeChannel[scIdx].Length);
                            chCopied = outLen > cap ? cap : outLen;
                            if (chCopied > 0)
                                Array.Copy(outBuf, outLen - chCopied, buffersByScopeChannel[scIdx], 0, chCopied);
                            // MSO's success contract is a complete finite tail,
                            // just like the raw fast path; valid is a count, not a prefix.
                            if (rawValid != rawTake || valid != outLen || chCopied <= 0) retry = true;
                        }
                        ChannelFrontEndState ignoredFe;
                        if (retry || (sc != null && !sc.TryCompleteFrontEndObservation(frontRev, out ignoredFe)))
                        {
                            retry = true;
                            break;
                        }
                        frontRevisions[p] = frontRev;
                        if (chCopied < minCopiedOut) minCopiedOut = chCopied;
                    }
                    filledMask |= 1 << scIdx;
                    Action<int> msoHook = TestAfterMsoPlane;
                    if (msoHook != null) msoHook(p);
                }

                if (!object.ReferenceEquals(config, _processing))
                {
                    refusal = "Planar MSO processing changed during snapshot; wait and retry.";
                    return false;
                }
                if (retry) continue;
                if (minCopiedOut == int.MaxValue || minCopiedOut <= 0) continue;
                if (!store.IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L))
                    continue;
                // A previously completed plane may change while later planes
                // are being copied; revalidate every revision as one boundary.
                for (int p = 0; p < planeCount; p++)
                {
                    ScopeChannel channel = _scopeChannels[_session.GetScopeChannelForPlane(p)];
                    if (channel != null && channel.BeginFrontEndObservation() != frontRevisions[p])
                    { retry = true; break; }
                }
                if (retry) continue;
                if (!object.ReferenceEquals(config, _processing))
                {
                    refusal = "Planar MSO processing changed during snapshot; wait and retry.";
                    return false;
                }
                if (!store.IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L))
                    continue;

                copiedPerChannel = minCopiedOut;
                channelMask = filledMask;
                endPublishedG = endG;
                sampleRateHz = effRateHz;
                refusal = null;
                return true;
            }
            refusal = "Planar MSO tail is nonfinite or changed during snapshot; wait and retry.";
            return false;
        }

        // Serialize the *last validation* and stamp update together. An old
        // observer paused before this gate cannot overwrite an already newer
        // stamp. Validation remains instantaneous, not a reservation against
        // a future settings change or UI publication.
        private bool TryObserveEpoch(int plane, ScopeChannel sc, PlanarStoreSnapshot boundary,
            long frontRevision, long calibration, long rateTransitions, ProcessingConfig config,
            long rangeStart, long rangeEnd, out long token)
        {
            token = 0L;
            EpochStamp stamp = _epochStamps[plane];
            lock (stamp)
            {
                PlanarAcquisitionStore store = _session.Store;
                if (_session.FaultCount > 0 || !object.ReferenceEquals(config, _processing)
                    || (sc != null && !sc.IsFrontEndObservationCurrent(frontRevision))
                    || (rangeStart < 0L
                        ? !store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)
                        : !store.IsConditioningRangeCurrent(boundary, calibration, rateTransitions, rangeStart, rangeEnd))
                    || !object.ReferenceEquals(config, _processing)
                    || (sc != null && !sc.IsFrontEndObservationCurrent(frontRevision)))
                    return false;
                if (!stamp.HasValue || stamp.Generation != boundary.Generation || stamp.FrontRevision != frontRevision
                    || stamp.Calibration != calibration || stamp.RateTransitions != rateTransitions
                    || stamp.ProcessingRevision != config.Revision)
                {
                    long next;
                    lock (EpochTokenGate) { next = checked(_nextEpochToken + 1L); _nextEpochToken = next; }
                    stamp.Generation = boundary.Generation;
                    stamp.FrontRevision = frontRevision;
                    stamp.Calibration = calibration;
                    stamp.RateTransitions = rateTransitions;
                    stamp.ProcessingRevision = config.Revision;
                    stamp.Token = next;
                    stamp.HasValue = true;
                }
                token = stamp.Token;
                return true;
            }
        }
    }
}
