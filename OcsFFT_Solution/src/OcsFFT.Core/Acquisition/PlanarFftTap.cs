// =====================================================================
// ENF OcsFFT — Core / Acquisition / PlanarFftTap.cs
// M1: Direct lockstep-planar live FFT tail reader.
// Reads the newest contiguous post-gap, single-rate, front-end-conditioned
// tail straight from PlanarAcquisitionStore without waking the M2
// Double[][] compatibility bridge or allocating per-packet buffers.
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Metadata returned atomically with a <see cref="PlanarFftTap.TrySnapshotLatest"/> copy.
    /// </summary>
    public struct PlanarFftSnapshotInfo
    {
        public int Copied;
        public long EndPublishedG;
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
        private volatile AcquireMode _acquireMode = AcquireMode.Sample;
        private volatile int _decimFactor = 1;
        private volatile int _avgCount = 1;
        private long _procEpoch;

        public PlanarFftTap(PlanarLiveSession session, ScopeChannel[] scopeChannels, int channelCount)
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
            if (_acquireMode == acquireMode && _decimFactor == d && _avgCount == a) return;
            _acquireMode = acquireMode;
            _decimFactor = d;
            _avgCount = a;
            Interlocked.Increment(ref _procEpoch);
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

            PlanarStoreSnapshot snap = _session.Store.CaptureSnapshot();
            if (!snap.IsSeeded || snap.PublishedG <= snap.FirstValidG || !(snap.SampleRateHz > 0.0))
                return false;

            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            long frontRev = sc != null ? (sc.BeginFrontEndObservation() & ~1L) : 0L;
            publishedG = snap.PublishedG;
            epochToken = ComputeEpochToken(snap.Generation, frontRev, Interlocked.Read(ref _procEpoch));
            return true;
        }

        public bool IsEpochCurrent(int scopeChannelIndex, long epochToken)
        {
            if (_session.FaultCount > 0 || _session.Store.IsFaulted
                || scopeChannelIndex < 0 || scopeChannelIndex >= _channelCount)
                return false;
            if (_session.GetPlaneForScopeChannel(scopeChannelIndex) < 0) return false;
            PlanarStoreSnapshot snap = _session.Store.CaptureSnapshot();
            if (!snap.IsSeeded) return false;
            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            long frontRev = sc != null ? (sc.BeginFrontEndObservation() & ~1L) : 0L;
            return ComputeEpochToken(snap.Generation, frontRev, Interlocked.Read(ref _procEpoch)) == epochToken;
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
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    PlanarStoreSnapshot boundary = store.CaptureSnapshot();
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

                    AcquireMode mode = _acquireMode;
                    int decim = _decimFactor;
                    int avgCount = _avgCount;
                    long procEpochSnap = Interlocked.Read(ref _procEpoch);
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

                    ChannelLinearMap displayMap = _trackers[plane].UpdateAndGetDisplayMap(store, plane, sc);
                    if (!displayMap.IsValid)
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }

                    bool bwLimit = sc != null && sc.BwLimit;
                    bool warmupSufficient;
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
                        if (rawValid <= 0) valid = 0;
                    }

                    if (!store.IsSnapshotRangeStillRetained(boundary, startG, endG - 1L))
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

                    if (valid <= 0 || copiedOut <= 0)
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

                    info = new PlanarFftSnapshotInfo
                    {
                        Copied = copiedOut,
                        EndPublishedG = endG,
                        EpochToken = ComputeEpochToken(boundary.Generation, frontRev, procEpochSnap),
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
            PlanarAcquisitionStore store = _session.Store;
            const int MaxAttempts = 2;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                PlanarStoreSnapshot boundary = store.CaptureSnapshot();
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

                AcquireMode mode = _acquireMode;
                int decim = _decimFactor;
                int avgCount = _avgCount;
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
                int expectedOutMax = maxSamples;
                if (mode == AcquireMode.Sample && decim <= 1)
                {
                    rawTake = (int)Math.Min(available, (long)maxSamples);
                    startG = endG - rawTake;
                }
                else
                {
                    long maxRawCap = Math.Min(available, Math.Max((long)maxSamples, (long)maxSamples * rawPerOut));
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
                        ChannelLinearMap displayMap = _trackers[p].UpdateAndGetDisplayMap(store, p, sc);
                        if (!displayMap.IsValid)
                        {
                            refusal = "Channel front-end calibration map is invalid.";
                            return false;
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
                            if (rawValid <= 0 || valid <= 0 || chCopied <= 0) retry = true;
                        }
                        ChannelFrontEndState ignoredFe;
                        if (retry || (sc != null && !sc.TryCompleteFrontEndObservation(frontRev, out ignoredFe)))
                        {
                            retry = true;
                            break;
                        }
                        if (chCopied < minCopiedOut) minCopiedOut = chCopied;
                    }
                    filledMask |= 1 << scIdx;
                }

                if (retry) continue;
                if (minCopiedOut == int.MaxValue || minCopiedOut <= 0) continue;
                if (!store.IsSnapshotRangeStillRetained(boundary, startG, endG - 1L))
                    continue;

                copiedPerChannel = minCopiedOut;
                channelMask = filledMask;
                endPublishedG = endG;
                sampleRateHz = effRateHz;
                refusal = null;
                return true;
            }
            refusal = "Planar MSO snapshot contended with retention wrap; wait and retry.";
            return false;
        }

        private static long ComputeEpochToken(long generation, long frontRev, long procEpoch)
        {
            return unchecked((generation * 397L) ^ (frontRev & ~1L) ^ (procEpoch * 65599L));
        }
    }
}
