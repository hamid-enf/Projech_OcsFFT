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
    }

    public struct PlanarStftReadResult
    {
        public int Copied;
        public long NextG;
        public long SkippedFromOldest;
        public long GapMissing;
        public double SampleRateHz;
        public long Generation;
        public bool RateMismatch;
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

        public PlanarStftTap(PlanarLiveSession session, ScopeChannel[] scopeChannels, int channelCount)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (scopeChannels == null) throw new ArgumentNullException("scopeChannels");
            if (channelCount <= 0 || channelCount > scopeChannels.Length)
                throw new ArgumentOutOfRangeException("channelCount");
            _session = session;
            _scopeChannels = scopeChannels;
            _channelCount = channelCount;
            _trackers = new PlanarConditioningTracker[session.PlaneCount];
            _planeGates = new object[session.PlaneCount];
            _lagSamplesTotal = new long[session.PlaneCount];
            for (int p = 0; p < session.PlaneCount; p++)
            {
                _trackers[p] = new PlanarConditioningTracker();
                _planeGates[p] = new object();
            }
        }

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

            head = new PlanarStftHeadInfo
            {
                IsValid = true,
                FirstValidG = snap.FirstValidG,
                PublishedG = snap.PublishedG,
                SampleRateHz = rateHz,
                Generation = snap.Generation
            };
            return true;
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

        public bool TryReadNewAtEnd(
            int scopeChannelIndex,
            long fromG,
            long maxEndExclusiveG,
            double expectedSampleRateHz,
            long expectedGeneration,
            double[] dest,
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
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    PlanarStoreSnapshot boundary = store.CaptureSnapshot();
                    if (!boundary.IsSeeded || boundary.PublishedG < boundary.FirstValidG)
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }
                    if (expectedGeneration != 0L && boundary.Generation != expectedGeneration)
                    {
                        result = new PlanarStftReadResult
                        {
                            Generation = boundary.Generation,
                            SampleRateHz = boundary.SampleRateHz,
                            RateMismatch = true
                        };
                        return false;
                    }

                    long effectiveEndG = (maxEndExclusiveG >= 0L && maxEndExclusiveG < boundary.PublishedG)
                        ? maxEndExclusiveG
                        : boundary.PublishedG;
                    long cursor = fromG < 0L ? 0L : fromG;
                    long skippedFromOldest = 0L;
                    if (cursor < boundary.FirstValidG)
                    {
                        skippedFromOldest = boundary.FirstValidG - cursor;
                        cursor = boundary.FirstValidG;
                    }

                    if (cursor >= effectiveEndG)
                    {
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = effectiveEndG,
                            SkippedFromOldest = skippedFromOldest,
                            GapMissing = 0L,
                            SampleRateHz = boundary.SampleRateHz,
                            Generation = boundary.Generation
                        };
                        return true;
                    }

                    double segRateHz = boundary.SampleRateHz;
                    long nextRateBreakG = long.MaxValue;
                    if (boundary.TimeAxis != null && boundary.TimeAxis.IsSeeded)
                    {
                        TimeAxisBreak seg;
                        long nextBreak;
                        if (boundary.TimeAxis.TryGetSegmentSpanAt(cursor, out seg, out nextBreak)
                            && seg.SecondsPerSample > 0.0)
                        {
                            segRateHz = 1.0 / seg.SecondsPerSample;
                            nextRateBreakG = nextBreak;
                        }
                    }
                    if (!(segRateHz > 0.0) || double.IsNaN(segRateHz) || double.IsInfinity(segRateHz))
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }
                    if (expectedSampleRateHz > 0.0
                        && Math.Abs(segRateHz - expectedSampleRateHz) > expectedSampleRateHz * 1e-6)
                    {
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = cursor,
                            SkippedFromOldest = skippedFromOldest,
                            GapMissing = 0L,
                            SampleRateHz = segRateHz,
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
                        long missing = holeEnd > cursor ? (holeEnd - cursor) : 0L;
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = holeEnd,
                            SkippedFromOldest = skippedFromOldest,
                            GapMissing = missing,
                            SampleRateHz = segRateHz,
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
                            postGapMissing = holeEnd - endLimit;
                            postGapNextG = holeEnd;
                        }
                    }

                    long avail = endLimit - cursor;
                    if (avail <= 0L)
                    {
                        if (skippedFromOldest > 0L)
                            Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);
                        result = new PlanarStftReadResult
                        {
                            Copied = 0,
                            NextG = cursor,
                            SkippedFromOldest = skippedFromOldest,
                            GapMissing = 0L,
                            SampleRateHz = segRateHz,
                            Generation = boundary.Generation
                        };
                        return true;
                    }

                    int want = (int)Math.Min(avail, (long)dest.Length);
                    long readEnd = cursor + want;
                    bool hitGapAtEnd = (readEnd == endLimit) && postGapMissing > 0L;

                    if (sc != null) sc.SetSampleRate(segRateHz);
                    long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
                    if ((frontRev & 1L) != 0L)
                    {
                        result = new PlanarStftReadResult { RetryOrEvicted = true };
                        continue;
                    }

                    ChannelLinearMap displayMap = _trackers[plane].UpdateAndGetDisplayMap(store, plane, sc);
                    if (!displayMap.IsValid)
                    {
                        result = default(PlanarStftReadResult);
                        return false;
                    }

                    bool bwLimit = sc != null && sc.BwLimit;
                    bool ignoredWarmup;
                    int valid = PlanarConditioningTracker.ReadConditionedWindow(
                        store, plane, cursor, want, displayMap, bwLimit, segRateHz, dest, 0, out ignoredWarmup);

                    if (!store.IsSnapshotRangeStillRetained(boundary, cursor, readEnd - 1L))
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

                    if (skippedFromOldest > 0L)
                        Interlocked.Add(ref _lagSamplesTotal[plane], skippedFromOldest);

                    result = new PlanarStftReadResult
                    {
                        Copied = want,
                        NextG = hitGapAtEnd ? postGapNextG : readEnd,
                        SkippedFromOldest = skippedFromOldest,
                        GapMissing = hitGapAtEnd ? postGapMissing : 0L,
                        SampleRateHz = segRateHz,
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
