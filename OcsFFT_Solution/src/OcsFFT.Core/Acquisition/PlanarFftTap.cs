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
            for (int p = 0; p < session.PlaneCount; p++)
            {
                _trackers[p] = new PlanarConditioningTracker();
                _planeGates[p] = new object();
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

            PlanarStoreSnapshot snap = _session.Store.CaptureSnapshot();
            if (!snap.IsSeeded || snap.PublishedG <= snap.FirstValidG || !(snap.SampleRateHz > 0.0))
                return false;

            ScopeChannel sc = _scopeChannels[scopeChannelIndex];
            long frontRev = sc != null ? (sc.BeginFrontEndObservation() & ~1L) : 0L;
            publishedG = snap.PublishedG;
            epochToken = ComputeEpochToken(snap.Generation, frontRev);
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
            return ComputeEpochToken(snap.Generation, frontRev) == epochToken;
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

                    long available = endG - minStart;
                    if (available <= 0L)
                    {
                        info = new PlanarFftSnapshotInfo
                        {
                            EndPublishedG = endG,
                            SampleRateHz = segRateHz,
                            LastHoleMissingSamples = lastHoleMissing,
                            LastHoleSeq = lastHoleSeq
                        };
                        return false;
                    }

                    if (sc != null) sc.SetSampleRate(segRateHz);
                    long frontRev = sc != null ? sc.BeginFrontEndObservation() : 0L;
                    if ((frontRev & 1L) != 0L)
                    {
                        info = new PlanarFftSnapshotInfo { RetryOrEvicted = true };
                        continue;
                    }

                    int take = (int)Math.Min(available, (long)dest.Length);
                    long startG = endG - take;

                    ChannelLinearMap displayMap = _trackers[plane].UpdateAndGetDisplayMap(store, plane, sc);
                    if (!displayMap.IsValid)
                    {
                        info = default(PlanarFftSnapshotInfo);
                        return false;
                    }

                    bool bwLimit = sc != null && sc.BwLimit;
                    bool warmupSufficient;
                    int valid = PlanarConditioningTracker.ReadConditionedWindow(
                        store, plane, startG, take, displayMap, bwLimit, segRateHz, dest, 0, out warmupSufficient);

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

                    if (valid <= 0)
                    {
                        info = new PlanarFftSnapshotInfo
                        {
                            EndPublishedG = endG,
                            SampleRateHz = segRateHz,
                            LastHoleMissingSamples = lastHoleMissing,
                            LastHoleSeq = lastHoleSeq
                        };
                        return false;
                    }

                    info = new PlanarFftSnapshotInfo
                    {
                        Copied = take,
                        EndPublishedG = endG,
                        EpochToken = ComputeEpochToken(boundary.Generation, frontRev),
                        SampleRateHz = segRateHz,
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

                long available = endG - minStart;
                if (available <= 0L)
                {
                    refusal = "Planar MSO tail interrupted by a wire gap; wait for the next continuous frame.";
                    return false;
                }

                int take = (int)Math.Min(available, (long)maxSamples);
                long startG = endG - take;
                bool retry = false;
                int filledMask = 0;

                for (int p = 0; p < planeCount; p++)
                {
                    int scIdx = _session.GetScopeChannelForPlane(p);
                    if (scIdx < 0 || scIdx >= buffersByScopeChannel.Length
                        || buffersByScopeChannel[scIdx] == null || buffersByScopeChannel[scIdx].Length < take)
                    {
                        refusal = "Planar MSO channel buffer is undersized.";
                        return false;
                    }
                    ScopeChannel sc = _scopeChannels[scIdx];
                    lock (_planeGates[p])
                    {
                        if (sc != null) sc.SetSampleRate(segRateHz);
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
                        int valid = PlanarConditioningTracker.ReadConditionedWindow(
                            store, p, startG, take, displayMap, bwLimit, segRateHz,
                            buffersByScopeChannel[scIdx], 0, out ignoredWarmup);
                        ChannelFrontEndState ignoredFe;
                        if (valid != take || (sc != null && !sc.TryCompleteFrontEndObservation(frontRev, out ignoredFe)))
                        {
                            retry = true;
                            break;
                        }
                    }
                    filledMask |= 1 << scIdx;
                }

                if (retry) continue;
                if (!store.IsSnapshotRangeStillRetained(boundary, startG, endG - 1L))
                    continue;

                copiedPerChannel = take;
                channelMask = filledMask;
                endPublishedG = endG;
                sampleRateHz = segRateHz;
                refusal = null;
                return true;
            }
            refusal = "Planar MSO snapshot contended with retention wrap; wait and retry.";
            return false;
        }

        private static long ComputeEpochToken(long generation, long frontRev)
        {
            return unchecked((generation * 397L) ^ (frontRev & ~1L));
        }
    }
}
