// =====================================================================
// ENF OcsFFT — Core / Acquisition / PlanarStftTap.cs
// Option B (M1-STFT): Direct lockstep-planar live STFT stream reader.
// Reads contiguous, conditioned, gap- and rate-boundary-accurate chunks
// directly from PlanarAcquisitionStore without waking the M2 Double[][]
// compatibility drain or allocating per-packet buffers.
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    public struct PlanarStftHeadInfo
    {
        public bool IsValid;
        public long FirstValidG;
        public long PublishedG;
        public double SampleRateHz;
        public long Generation;
        /// <summary>Identity of the immutable processing configuration, including same-rate mode changes.</summary>
        public long ProcessingRevision;
        /// <summary>Raw wire indices per acquired output sample.</summary>
        public long RawSamplesPerOutput;
    }

    /// <summary>Opaque software observation of one tap/channel's conditioning.
    /// Not a hardware clock or a reservation against future changes.</summary>
    public struct PlanarStftChannelEpoch : IEquatable<PlanarStftChannelEpoch>
    {
        internal PlanarStftTap Owner;
        internal int Plane;
        internal long Generation, FrontRevision, Calibration, RateTransitions, ProcessingRevision;
        public bool Equals(PlanarStftChannelEpoch other)
        {
            return object.ReferenceEquals(Owner, other.Owner) && Plane == other.Plane
                && Generation == other.Generation && FrontRevision == other.FrontRevision
                && Calibration == other.Calibration && RateTransitions == other.RateTransitions
                && ProcessingRevision == other.ProcessingRevision;
        }
        public override bool Equals(object obj) { return obj is PlanarStftChannelEpoch && Equals((PlanarStftChannelEpoch)obj); }
        public override int GetHashCode()
        {
            // Equality checks all fields; the hash is not an identity or epoch token.
            return (Owner != null ? Owner.GetHashCode() : 0) ^ Plane ^ Generation.GetHashCode()
                ^ FrontRevision.GetHashCode() ^ Calibration.GetHashCode()
                ^ RateTransitions.GetHashCode() ^ ProcessingRevision.GetHashCode();
        }
    }

    public struct PlanarStftReadResult
    {
        public int Copied;
        public long NextG;
        // Counts of acquired output-grid positions, rounded up where a raw
        // loss is not a whole output group. Not a raw cursor increment.
        public long SkippedFromOldest;
        public long GapMissing;
        // Raw wire-grid metadata. ReadStartG is after eviction and before
        // copied data / an intervening gap; NextG is the next raw cursor.
        public long ReadStartG;
        public long SkippedRawSamples;
        public long DiscardedRawSamples;
        // A known sample-rate boundary was reached. Feed Copied and any gap
        // first, then retire/rebuild the rate-dependent STFT state.
        public bool RateBoundaryReached;
        public double SampleRateHz;
        public long Generation;
        public bool RateMismatch;
        /// <summary>The processing configuration changed; discard any destination data and rebuild.</summary>
        public bool ProcessingMismatch;
        /// <summary>A previously consumed channel epoch is no longer current; rebuild the streamer.</summary>
        public bool ConditioningMismatch;
        /// <summary>Present when Copied is positive. Destination data is invalid on a failed read.</summary>
        public bool HasChannelEpoch;
        public PlanarStftChannelEpoch ChannelEpoch;
        public bool RetryOrEvicted;
    }

    /// <summary>
    /// Streaming contiguous reader over <see cref="PlanarLiveSession"/> for
    /// live waterfall / STFT analysis. Thread-safe per channel across concurrent
    /// UI and background STFT workers.
    /// </summary>
    public sealed class PlanarStftTap
    {
        private readonly PlanarLiveSession _session;
        private readonly ScopeChannel[] _scopeChannels;
        private readonly int _channelCount;
        private readonly PlanarConditioningTracker[] _trackers;
        private readonly object[] _planeGates;
        private readonly long[] _lagSamplesTotal;
        private readonly double[][] _procRawScratch;
        private readonly double[][] _procOutScratch;
        // Deterministic interleaving tests only; never set by production.
        internal Action TestBeforeReadValidation;
        // A single immutable reference makes mode, factor, count and revision
        // one observation, even while multiple threads change settings.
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

        public PlanarStftTap(PlanarLiveSession session, ScopeChannel[] scopeChannels, int channelCount)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (scopeChannels == null) throw new ArgumentNullException("scopeChannels");
            if (channelCount <= 0 || channelCount > scopeChannels.Length)
                throw new ArgumentOutOfRangeException("channelCount");
            _session = session;
            // Keep the channel-slot mapping stable for the lifetime of this
            // tap; each referenced channel's settings remain live.
            _scopeChannels = (ScopeChannel[])scopeChannels.Clone();
            _channelCount = channelCount;
            _trackers = new PlanarConditioningTracker[session.PlaneCount];
            _planeGates = new object[session.PlaneCount];
            _lagSamplesTotal = new long[session.PlaneCount];
            _procRawScratch = new double[session.PlaneCount][];
            _procOutScratch = new double[session.PlaneCount][];
            for (int p = 0; p < session.PlaneCount; p++)
            {
                _trackers[p] = new PlanarConditioningTracker();
                _planeGates[p] = new object();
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

        // Raw samples evicted before reads, across planes (not output-grid samples).
        public long TotalLagSamples
        {
            get
            {
                long sum = 0L;
                for (int p = 0; p < _lagSamplesTotal.Length; p++)
                    sum += Interlocked.Read(ref _lagSamplesTotal[p]);
                return sum;
            }
        }

        public bool TryGetHead(out PlanarStftHeadInfo head)
        {
            head = default(PlanarStftHeadInfo);
            if (_session.FaultCount > 0 || _session.Store.IsFaulted)
                return false;

            PlanarStoreSnapshot snap = _session.Store.CaptureSnapshot();
            if (!snap.IsSeeded || snap.PublishedG < snap.FirstValidG)
                return false;

            double rateHz = snap.SampleRateHz;
            if (snap.TimeAxis != null && snap.TimeAxis.IsSeeded && snap.PublishedG > 0L)
            {
                long probe = snap.PublishedG > snap.FirstValidG ? snap.PublishedG - 1L : snap.FirstValidG;
                TimeAxisBreak seg;
                if (snap.TimeAxis.TryGetSegmentAt(probe, out seg) && seg.SecondsPerSample > 0.0)
                    rateHz = 1.0 / seg.SecondsPerSample;
            }
            if (!(rateHz > 0.0) || double.IsNaN(rateHz) || double.IsInfinity(rateHz))
                return false;

            ProcessingConfig config = _processing;
            AcquireMode mode = config.Mode;
            int decim = config.Decim;
            double effRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(rateHz, mode, decim);
            if (!(effRateHz > 0.0) || double.IsNaN(effRateHz) || double.IsInfinity(effRateHz))
                return false;

            head = new PlanarStftHeadInfo
            {
                IsValid = true,
                FirstValidG = snap.FirstValidG,
                PublishedG = snap.PublishedG,
                SampleRateHz = effRateHz,
                Generation = snap.Generation,
                ProcessingRevision = config.Revision,
                RawSamplesPerOutput = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, decim)
            };
            return true;
        }

        private bool EpochMatchesBoundary(PlanarStftChannelEpoch epoch, int plane,
            ScopeChannel sc, PlanarStoreSnapshot boundary, long calibration, long rateTransitions, ProcessingConfig config)
        {
            return object.ReferenceEquals(epoch.Owner, this) && epoch.Plane == plane
                && epoch.Generation == boundary.Generation && epoch.Calibration == calibration
                && epoch.RateTransitions == rateTransitions && epoch.ProcessingRevision == config.Revision
                && (sc == null ? epoch.FrontRevision == 0L : sc.IsFrontEndObservationCurrent(epoch.FrontRevision))
                && object.ReferenceEquals(config, _processing)
                && _session.Store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions);
        }

        /// <summary>Instantaneous check only; this does not pin data or make a later UI commit atomic.</summary>
        public bool IsChannelEpochCurrent(int scopeChannelIndex, PlanarStftChannelEpoch epoch)
        {
            if (_session.FaultCount > 0 || _session.Store.IsFaulted
                || scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount) return false;
            int plane = _session.GetPlaneForScopeChannel(scopeChannelIndex);
            if (plane < 0) return false;
            ChannelLinearMap ignoredMap; long calibration, rateTransitions;
            PlanarStoreSnapshot boundary = _session.Store.CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions);
            ProcessingConfig config = _processing;
            return boundary.IsSeeded && EpochMatchesBoundary(epoch, plane, _scopeChannels[scopeChannelIndex],
                boundary, calibration, rateTransitions, config);
        }

        public bool TryReadNew(
            int scopeChannelIndex,
            long fromG,
            double expectedSampleRateHz,
            long expectedGeneration,
            double[] dest,
            out PlanarStftReadResult result)
        {
            return TryReadNewAtEnd(scopeChannelIndex, fromG, -1L,
                expectedSampleRateHz, expectedGeneration, dest, out result);
        }

        /// <summary>Bounded conversion from output-grid length to raw wire span.
        /// This is geometry only; it does not prove continuity or clock identity.</summary>
        public static long RawSpanForOutputSamples(long outputSamples, long rawPerOutput)
        {
            if (outputSamples < 0) throw new ArgumentOutOfRangeException("outputSamples");
            if (rawPerOutput <= 0) throw new ArgumentOutOfRangeException("rawPerOutput");
            return outputSamples > long.MaxValue / rawPerOutput ? long.MaxValue : outputSamples * rawPerOutput;
        }

        private static long CeilingOutputCount(long rawCount, long rawPerOutput)
        {
            return rawCount / rawPerOutput + (rawCount % rawPerOutput == 0 ? 0L : 1L);
        }

        // Compatibility overload: generation zero historically means no
        // generation constraint. Call the explicit overload when zero is a
        // real captured generation (the initial store generation).
        public bool TryReadNewAtEnd(
            int scopeChannelIndex, long fromG, long maxEndExclusiveG,
            double expectedSampleRateHz, long expectedGeneration, double[] dest,
            out PlanarStftReadResult result)
        {
            return TryReadNewAtEnd(scopeChannelIndex, fromG, maxEndExclusiveG,
                expectedSampleRateHz, expectedGeneration, dest, false, out result);
        }

        /// <summary>With requireGeneration=true, even generation zero is
        /// enforced. The result's NextG and ReadStartG are raw wire indices.</summary>
        public bool TryReadNewAtEnd(
            int scopeChannelIndex, long fromG, long maxEndExclusiveG,
            double expectedSampleRateHz, long expectedGeneration, double[] dest,
            bool requireGeneration, out PlanarStftReadResult result)
        {
            return TryReadNewAtEnd(scopeChannelIndex, fromG, maxEndExclusiveG, expectedSampleRateHz,
                expectedGeneration, dest, requireGeneration, -1L, out result);
        }

        /// <summary>Pass a revision from TryGetHead to require that exact processing
        /// configuration; -1 permits any configuration but still rejects an in-flight change.</summary>
        public bool TryReadNewAtEnd(
            int scopeChannelIndex, long fromG, long maxEndExclusiveG,
            double expectedSampleRateHz, long expectedGeneration, double[] dest,
            bool requireGeneration, long expectedProcessingRevision, out PlanarStftReadResult result)
        {
            return TryReadNewAtEnd(scopeChannelIndex, fromG, maxEndExclusiveG, expectedSampleRateHz,
                expectedGeneration, dest, requireGeneration, expectedProcessingRevision, null, out result);
        }

        /// <summary>Optionally enforce the last consumed channel epoch, including frontend,
        /// calibration and rate transitions, before appending to a stateful streamer.</summary>
        public bool TryReadNewAtEnd(
            int scopeChannelIndex, long fromG, long maxEndExclusiveG,
            double expectedSampleRateHz, long expectedGeneration, double[] dest,
            bool requireGeneration, long expectedProcessingRevision, PlanarStftChannelEpoch? expectedChannelEpoch,
            out PlanarStftReadResult result)
        {
            result = default(PlanarStftReadResult);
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
                if (expectedProcessingRevision >= 0L && config.Revision != expectedProcessingRevision)
                {
                    result = new PlanarStftReadResult { ProcessingMismatch = true };
                    return false;
                }
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    if (!object.ReferenceEquals(config, _processing))
                    {
                        result = new PlanarStftReadResult { ProcessingMismatch = true };
                        return false;
                    }
                    ChannelLinearMap ignoredMap; long calibration, rateTransitions;
                    PlanarStoreSnapshot boundary = store.CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions);
                    if ((requireGeneration || expectedGeneration != 0L) && boundary.Generation != expectedGeneration)
                    {
                        result = new PlanarStftReadResult
                        {
                            Generation = boundary.Generation,
                            SampleRateHz = boundary.SampleRateHz,
                            RateMismatch = true
                        };
                        return false;
                    }
                    if (!boundary.IsSeeded || boundary.PublishedG < boundary.FirstValidG)
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }
                    if (expectedChannelEpoch.HasValue && !EpochMatchesBoundary(expectedChannelEpoch.Value,
                        plane, sc, boundary, calibration, rateTransitions, config))
                    {
                        result = new PlanarStftReadResult { ConditioningMismatch = true };
                        return false;
                    }

                    long effectiveEndG = (maxEndExclusiveG >= 0L && maxEndExclusiveG < boundary.PublishedG)
                        ? maxEndExclusiveG
                        : boundary.PublishedG;
                    long cursor = fromG < 0L ? 0L : fromG;
                    long skippedFromOldest = 0L;
                    if (cursor < boundary.FirstValidG && cursor < effectiveEndG)
                    {
                        long advance = Math.Min(boundary.FirstValidG, effectiveEndG);
                        skippedFromOldest = advance - cursor;
                        cursor = advance;
                    }

                    AcquireMode mode = config.Mode;
                    int decim = config.Decim;
                    int avgCount = config.Average;
                    double segRateHz = boundary.SampleRateHz;
                    long nextRateBreakG = long.MaxValue;
                    if (boundary.TimeAxis != null && boundary.TimeAxis.IsSeeded)
                    {
                        long probe = cursor < effectiveEndG ? cursor : (effectiveEndG > 0L ? effectiveEndG - 1L : 0L);
                        TimeAxisBreak seg;
                        long nextBreak;
                        if (boundary.TimeAxis.TryGetSegmentSpanAt(probe, out seg, out nextBreak)
                            && seg.SecondsPerSample > 0.0)
                        {
                            segRateHz = 1.0 / seg.SecondsPerSample;
                            nextRateBreakG = nextBreak;
                        }
                    }
                    double effRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(segRateHz, mode, decim);
                    if (!(effRateHz > 0.0) || double.IsNaN(effRateHz) || double.IsInfinity(effRateHz))
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }
                    long rawPerOut = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, decim);
                    long alignStep = PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, decim);
                    long skipOut = CeilingOutputCount(skippedFromOldest, rawPerOut);

                    if (cursor >= effectiveEndG)
                    {
                        if (!object.ReferenceEquals(config, _processing))
                        {
                            result = new PlanarStftReadResult { ProcessingMismatch = true };
                            return false;
                        }
                        if (expectedChannelEpoch.HasValue && !EpochMatchesBoundary(expectedChannelEpoch.Value,
                            plane, sc, boundary, calibration, rateTransitions, config))
                        {
                            result = new PlanarStftReadResult { ConditioningMismatch = true };
                            return false;
                        }
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = cursor,
                            ReadStartG = cursor,
                            SkippedRawSamples = skippedFromOldest,
                            SkippedFromOldest = skipOut,
                            GapMissing = 0L,
                            SampleRateHz = effRateHz,
                            Generation = boundary.Generation
                        };
                        return true;
                    }

                    if (expectedSampleRateHz > 0.0
                        && Math.Abs(effRateHz - expectedSampleRateHz) > expectedSampleRateHz * 1e-6)
                    {
                        if (!object.ReferenceEquals(config, _processing))
                        {
                            result = new PlanarStftReadResult { ProcessingMismatch = true };
                            return false;
                        }
                        if (expectedChannelEpoch.HasValue && !EpochMatchesBoundary(expectedChannelEpoch.Value,
                            plane, sc, boundary, calibration, rateTransitions, config))
                        {
                            result = new PlanarStftReadResult { ConditioningMismatch = true };
                            return false;
                        }
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = cursor,
                            ReadStartG = cursor,
                            SkippedRawSamples = skippedFromOldest,
                            SkippedFromOldest = skipOut,
                            GapMissing = 0L,
                            SampleRateHz = effRateHz,
                            Generation = boundary.Generation,
                            RateMismatch = true
                        };
                        return true;
                    }

                    GapLedgerSnapshot gaps = boundary.Gaps;
                    int gi = gaps != null ? gaps.FirstEndingAfter(cursor) : 0;
                    if (gaps != null && gi < gaps.Count && gaps[gi].StartG <= cursor)
                    {
                        long holeEnd = gaps[gi].EndG;
                        if (holeEnd > effectiveEndG) holeEnd = effectiveEndG;
                        if (nextRateBreakG < holeEnd) holeEnd = nextRateBreakG;
                        long rawMissing = holeEnd > cursor ? (holeEnd - cursor) : 0L;
                        long gapOut = CeilingOutputCount(rawMissing, rawPerOut);
                        if (holeEnd > cursor)
                        {
                            Action hook = TestBeforeReadValidation;
                            if (hook != null) hook();
                            if (!store.IsSnapshotRangeStillRetained(boundary, cursor, holeEnd - 1L))
                            {
                                result = new PlanarStftReadResult { RetryOrEvicted = true };
                                continue;
                            }
                        }
                        if (!object.ReferenceEquals(config, _processing))
                        {
                            result = new PlanarStftReadResult { ProcessingMismatch = true };
                            return false;
                        }
                        if (expectedChannelEpoch.HasValue && !EpochMatchesBoundary(expectedChannelEpoch.Value,
                            plane, sc, boundary, calibration, rateTransitions, config))
                        {
                            result = new PlanarStftReadResult { ConditioningMismatch = true };
                            return false;
                        }
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = holeEnd,
                            ReadStartG = cursor,
                            SkippedRawSamples = skippedFromOldest,
                            SkippedFromOldest = skipOut,
                            GapMissing = gapOut,
                            RateBoundaryReached = nextRateBreakG != long.MaxValue && holeEnd == nextRateBreakG,
                            SampleRateHz = effRateHz,
                            Generation = boundary.Generation
                        };
                        return true;
                    }

                    long endLimit = effectiveEndG;
                    if (nextRateBreakG < endLimit) endLimit = nextRateBreakG;
                    long postGapMissing = 0L;
                    long postGapNextG = 0L;
                    if (gaps != null && gi < gaps.Count && gaps[gi].StartG < endLimit)
                    {
                        endLimit = gaps[gi].StartG;
                        long holeEnd = gaps[gi].EndG;
                        if (holeEnd > effectiveEndG) holeEnd = effectiveEndG;
                        if (nextRateBreakG < holeEnd) holeEnd = nextRateBreakG;
                        if (holeEnd > endLimit)
                        {
                            long rawMissing = holeEnd - endLimit;
                            postGapMissing = CeilingOutputCount(rawMissing, rawPerOut);
                            postGapNextG = holeEnd;
                        }
                    }

                    long avail = endLimit - cursor;
                    bool fastPath = mode == AcquireMode.Sample && decim <= 1;
                    bool rateAtLimit = nextRateBreakG != long.MaxValue && endLimit == nextRateBreakG;
                    if (avail <= 0L || (!fastPath && avail < alignStep))
                    {
                        // At an actual seam a partial group can never become
                        // complete within this epoch. Retire it explicitly;
                        // at a merely dry/frozen head retain it for retry.
                        bool gapEnd = avail > 0 && postGapMissing > 0L;
                        bool rateEnd = avail > 0 && rateAtLimit;
                        long next = gapEnd ? postGapNextG : rateEnd ? endLimit : cursor;
                        bool crossedRateInTail = (rateEnd || (gapEnd && postGapNextG == nextRateBreakG))
                            && nextRateBreakG != long.MaxValue;
                        if (next > cursor)
                        {
                            Action hook = TestBeforeReadValidation;
                            if (hook != null) hook();
                            if (!store.IsSnapshotRangeStillRetained(boundary, cursor, next - 1L))
                            {
                                result = new PlanarStftReadResult { RetryOrEvicted = true };
                                continue;
                            }
                        }
                        if (!object.ReferenceEquals(config, _processing))
                        {
                            result = new PlanarStftReadResult { ProcessingMismatch = true };
                            return false;
                        }
                        if (expectedChannelEpoch.HasValue && !EpochMatchesBoundary(expectedChannelEpoch.Value,
                            plane, sc, boundary, calibration, rateTransitions, config))
                        {
                            result = new PlanarStftReadResult { ConditioningMismatch = true };
                            return false;
                        }
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0, NextG = next, ReadStartG = cursor,
                            SkippedRawSamples = skippedFromOldest, SkippedFromOldest = skipOut,
                            DiscardedRawSamples = (gapEnd || rateEnd) ? avail : 0L,
                            RateBoundaryReached = crossedRateInTail,
                            GapMissing = gapEnd ? postGapMissing : 0L,
                            SampleRateHz = effRateHz, Generation = boundary.Generation
                        };
                        return true;
                    }

                    int want;
                    if (fastPath)
                    {
                        want = (int)Math.Min(avail, (long)dest.Length);
                    }
                    else
                    {
                        long rawCap = Math.Min(avail, (long)dest.Length * rawPerOut);
                        if (rawCap > 1048576L) rawCap = 1048576L;
                        rawCap = (rawCap / alignStep) * alignStep;
                        want = (int)rawCap;
                    }
                    // A Peak/Envelope pair needs two output slots. Do not
                    // issue a zero-length read or consume cursor/lag when the
                    // caller's destination cannot hold one full group.
                    if (want <= 0) return false;
                    long readEnd = cursor + want;
                    bool reachedLimit = readEnd == endLimit || (!fastPath && endLimit - readEnd < alignStep);
                    bool hitGapAtEnd = reachedLimit && postGapMissing > 0L;
                    bool hitRateAtEnd = reachedLimit && rateAtLimit;
                    bool crossedRate = hitRateAtEnd || (hitGapAtEnd && postGapNextG == nextRateBreakG
                        && nextRateBreakG != long.MaxValue);

                    // The live ScopeChannel uses the post-decimation, pre-mode
                    // rate. Direct window conditioning below is a separate
                    // algorithm; this setting alone does not prove filter parity.
                    if (sc != null) sc.SetSampleRate(segRateHz / Math.Max(1, decim));
                    long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
                    if ((frontRev & 1L) != 0L)
                    {
                        result = new PlanarStftReadResult { RetryOrEvicted = true };
                        continue;
                    }

                    // Condition against this frozen segment end, not a
                    // newer head appended during a multi-chunk drain.
                    ChannelLinearMap displayMap = _trackers[plane].UpdateAndGetDisplayMapAtBoundary(
                        store, plane, sc, boundary, calibration, rateTransitions, endLimit, segRateHz);
                    if (!displayMap.IsValid)
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }

                    bool bwLimit = sc != null && sc.BwLimit;
                    bool ignoredWarmup;
                    int valid;
                    int copiedOut;
                    if (fastPath)
                    {
                        valid = PlanarConditioningTracker.ReadConditionedWindow(
                            store, plane, cursor, want, displayMap, bwLimit, segRateHz, dest, 0, out ignoredWarmup);
                        copiedOut = want;
                    }
                    else
                    {
                        if (_procRawScratch[plane] == null || _procRawScratch[plane].Length < want)
                            _procRawScratch[plane] = new double[want];
                        if (_procOutScratch[plane] == null || _procOutScratch[plane].Length < want)
                            _procOutScratch[plane] = new double[want];
                        double[] rawBuf = _procRawScratch[plane];
                        double[] outBuf = _procOutScratch[plane];
                        valid = PlanarConditioningTracker.ReadConditionedWindow(
                            store, plane, cursor, want, displayMap, bwLimit, segRateHz, rawBuf, 0, out ignoredWarmup);
                        int outLen;
                        PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            rawBuf, want, mode, decim, avgCount, outBuf, out outLen);
                        copiedOut = outLen > dest.Length ? dest.Length : outLen;
                        if (copiedOut > 0)
                            Array.Copy(outBuf, 0, dest, 0, copiedOut);
                    }

                    Action beforeValidation = TestBeforeReadValidation;
                    if (beforeValidation != null) beforeValidation();
                    long commitEnd = hitGapAtEnd ? postGapNextG : hitRateAtEnd ? endLimit : readEnd;
                    if (!store.IsSnapshotRangeStillRetained(boundary, cursor, commitEnd - 1L)
                        || !store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions))
                    {
                        result = new PlanarStftReadResult { RetryOrEvicted = true };
                        continue;
                    }

                    ChannelFrontEndState ignoredFrontEnd;
                    if (sc != null && !sc.TryCompleteFrontEndObservation(frontRev, out ignoredFrontEnd))
                    {
                        result = new PlanarStftReadResult { RetryOrEvicted = true };
                        continue;
                    }

                    if (valid < 0)
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }

                    if (!object.ReferenceEquals(config, _processing))
                    {
                        result = new PlanarStftReadResult { ProcessingMismatch = true };
                        return false;
                    }
                    var channelEpoch = new PlanarStftChannelEpoch
                    {
                        Owner = this, Plane = plane, Generation = boundary.Generation,
                        FrontRevision = frontRev, Calibration = calibration, RateTransitions = rateTransitions,
                        ProcessingRevision = config.Revision
                    };
                    if (expectedChannelEpoch.HasValue && !expectedChannelEpoch.Value.Equals(channelEpoch))
                    {
                        result = new PlanarStftReadResult { ConditioningMismatch = true };
                        return false;
                    }
                    if (skippedFromOldest > 0L)
                        Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);

                    result = new PlanarStftReadResult
                    {
                        Copied = copiedOut,
                        HasChannelEpoch = copiedOut > 0,
                        ChannelEpoch = channelEpoch,
                        NextG = hitGapAtEnd ? postGapNextG : hitRateAtEnd ? endLimit : readEnd,
                        ReadStartG = cursor,
                        SkippedRawSamples = skippedFromOldest,
                        SkippedFromOldest = skipOut,
                        DiscardedRawSamples = (hitGapAtEnd || hitRateAtEnd) ? endLimit - readEnd : 0L,
                        RateBoundaryReached = crossedRate,
                        GapMissing = hitGapAtEnd ? postGapMissing : 0L,
                        SampleRateHz = effRateHz,
                        Generation = boundary.Generation,
                        RetryOrEvicted = false
                    };
                    return true;
                }
            }
            return false;
        }
    }
}
