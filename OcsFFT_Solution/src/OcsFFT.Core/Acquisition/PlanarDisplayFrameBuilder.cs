using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Reusable, bounded frame preparation for an experimental direct planar chart.
    /// One publication boundary and hardware calibration serve all channels.
    /// Point mode preserves individual sample times and NaN gaps; envelope
    /// mode uses exact pyramid extrema and clears pixels containing gaps.
    /// This class does not draw, certify timing, apply stateful filters or
    /// replace the Scope's current processing/analysis path.
    /// </summary>
    public sealed class PlanarDisplayFrameBuilder
    {
        public enum FrameMode { Empty, Points, Envelope }
        /// <summary>Bounded retry count when concurrent page eviction races with
        /// a captured snapshot (G-e in the migration plan).</summary>
        public const int MaxSnapshotRetries = 3;
        /// <summary>Fixed upper bound for zero-allocation direct overview pyramids.</summary>
        public const int MaxOverviewBuckets = 320;
        private readonly PlanarAcquisitionStore _store;
        private readonly int _maxPoints, _maxBuckets;
        private readonly ChannelLinearMap[] _maps;
        private readonly double[] _times;
        private readonly double[][] _values, _x, _min, _max;
        private readonly bool[][] _has, _gap;
        private readonly int[] _filled;
        private readonly double[][] _ovX, _ovMin, _ovMax;
        private readonly bool[][] _ovHas, _ovGap;
        private readonly int[] _ovFilled;
        private readonly double[] _lineSkews;
        private readonly long[] _chFirst;
        private readonly int[] _chCounts;
        private readonly double[][] _pointTimes;

        // Reusable working buffers for TryBuildWithProcessing and TryEvaluateMath
        private double[] _procRawBuf;
        private double[] _procRawTimes;
        private double[] _procOutBuf;
        private double[] _procOutTimes;
        private double[] _sincSegIn;
        private double[] _sincSegOut;
        private double[] _sincOutBuf;
        private double[] _sincOutTimes;
        private double[] _mathX;
        private double[] _mathY;
        private double[] _mathMin;
        private double[] _mathMax;
        private bool[] _mathHas;
        private bool[] _mathGap;

        // Arrays are borrowed until the next Build call; one owner/thread.
        public PlanarAcquisitionStore Store { get { return _store; } }
        public FrameMode Mode { get; private set; }
        public int Count { get; private set; }
        public bool HasPerChannelPoints { get; private set; }
        public PlanarStoreSnapshot Snapshot { get; private set; }
        public long FirstIndex { get; private set; }
        public long EndIndexExclusive { get; private set; }
        public double EffectiveSampleRateHz { get; private set; }
        /// <summary>The requested window began before the oldest retained index.
        /// It does not identify the physical reason or amount of any loss.</summary>
        public bool BeforeRetainedRange { get; private set; }
        /// <summary>The requested window extended beyond the frozen publication
        /// boundary. Those times cannot be treated as received samples.</summary>
        public bool AfterPublishedRange { get; private set; }
        public double StoreFirstValidSeconds { get; private set; }
        public double StorePublishedLastSeconds { get; private set; }
        public int LastAttemptCount { get; private set; }
        public double[] Times { get { return _times; } }
        public double[][] Values { get { return _values; } }
        public double[] LineSkews { get { return _lineSkews; } }
        public int[] ChannelPointCounts { get { return _chCounts; } }
        public double[][] ChannelPointTimes { get { return _pointTimes; } }
        public double[][] BucketX { get { return _x; } }
        public double[][] BucketMin { get { return _min; } }
        public double[][] BucketMax { get { return _max; } }
        public bool[][] BucketHas { get { return _has; } }
        public bool[][] BucketGap { get { return _gap; } }
        public int[] Filled { get { return _filled; } }
        public double[][] OverviewX { get { return _ovX; } }
        public double[][] OverviewMin { get { return _ovMin; } }
        public double[][] OverviewMax { get { return _ovMax; } }
        public bool[][] OverviewHas { get { return _ovHas; } }
        public bool[][] OverviewGap { get { return _ovGap; } }
        public int[] OverviewFilled { get { return _ovFilled; } }
        public double OverviewMinSeconds { get; private set; }
        public double OverviewMaxSeconds { get; private set; }
        public int OverviewBucketCount { get; private set; }

        public PlanarDisplayFrameBuilder(PlanarAcquisitionStore store, int maxPoints, int maxBuckets)
        {
            if (store == null) throw new ArgumentNullException("store");
            if (maxPoints < 1 || maxPoints > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("maxPoints");
            if (maxBuckets < 1 || maxBuckets > 8192) throw new ArgumentOutOfRangeException("maxBuckets");
            _store = store; _maxPoints = maxPoints; _maxBuckets = maxBuckets;
            int n = store.ChannelCount;
            _maps = new ChannelLinearMap[n]; _times = new double[maxPoints];
            _values = new double[n][]; _x = new double[n][]; _min = new double[n][]; _max = new double[n][];
            _has = new bool[n][]; _gap = new bool[n][]; _filled = new int[n];
            _ovX = new double[n][]; _ovMin = new double[n][]; _ovMax = new double[n][];
            _ovHas = new bool[n][]; _ovGap = new bool[n][]; _ovFilled = new int[n];
            _lineSkews = new double[n];
            _chFirst = new long[n];
            _chCounts = new int[n];
            _pointTimes = new double[n][];
            for (int ch = 0; ch < n; ch++)
            {
                _values[ch] = new double[maxPoints];
                _pointTimes[ch] = new double[maxPoints];
                _x[ch] = new double[maxBuckets]; _min[ch] = new double[maxBuckets]; _max[ch] = new double[maxBuckets];
                _has[ch] = new bool[maxBuckets]; _gap[ch] = new bool[maxBuckets];
                _ovX[ch] = new double[MaxOverviewBuckets];
                _ovMin[ch] = new double[MaxOverviewBuckets];
                _ovMax[ch] = new double[MaxOverviewBuckets];
                _ovHas[ch] = new bool[MaxOverviewBuckets];
                _ovGap[ch] = new bool[MaxOverviewBuckets];
            }
            StoreFirstValidSeconds = double.NaN;
            StorePublishedLastSeconds = double.NaN;
            OverviewMinSeconds = double.NaN;
            OverviewMaxSeconds = double.NaN;
        }

        /// <summary>
        /// Build [leftSeconds,rightSeconds), with optional per-channel skew /
        /// horizontal position offsets (<paramref name="lineSkews"/>) and no
        /// stateful conditioning. With no displayMaps, results use hardware
        /// calibration only; with displayMaps (one valid ChannelLinearMap per
        /// store channel, typically the hardware calibration composed with the
        /// scope front-end), those coefficients are folded instead — the
        /// caller owns composing them and re-checking the front-end revision
        /// after the fold. Retries up to MaxSnapshotRetries on concurrent
        /// retention eviction before refusing.
        /// </summary>
        public bool TryBuild(double leftSeconds, double rightSeconds,
            ChannelLinearMap[] displayMaps = null, double[] lineSkews = null)
        {
            return TryBuild(leftSeconds, rightSeconds, displayMaps, lineSkews, false);
        }

        public bool TryBuild(double leftSeconds, double rightSeconds,
            ChannelLinearMap[] displayMaps, double[] lineSkews, bool preferEnvelope)
        {
            Mode = FrameMode.Empty; Count = 0; HasPerChannelPoints = false; Snapshot = default(PlanarStoreSnapshot);
            FirstIndex = EndIndexExclusive = 0;
            EffectiveSampleRateHz = 0.0;
            BeforeRetainedRange = AfterPublishedRange = false;
            StoreFirstValidSeconds = StorePublishedLastSeconds = double.NaN;
            LastAttemptCount = 0;
            Array.Clear(_chCounts, 0, _chCounts.Length);
            if (double.IsNaN(leftSeconds) || double.IsInfinity(leftSeconds)
                || double.IsNaN(rightSeconds) || double.IsInfinity(rightSeconds)
                || !(rightSeconds > leftSeconds) || double.IsInfinity(rightSeconds - leftSeconds)) return false;
            if (displayMaps != null)
            {
                if (displayMaps.Length < _store.ChannelCount) return false;
                for (int ch = 0; ch < _store.ChannelCount; ch++)
                    if (!displayMaps[ch].IsValid) return false;
            }
            bool hasNonZeroSkew = false;
            if (lineSkews != null)
            {
                if (lineSkews.Length < _store.ChannelCount) return false;
                for (int ch = 0; ch < _store.ChannelCount; ch++)
                {
                    double s = lineSkews[ch];
                    if (double.IsNaN(s) || double.IsInfinity(s)) return false;
                    double rL = leftSeconds - s;
                    double rR = rightSeconds - s;
                    if (double.IsNaN(rL) || double.IsInfinity(rL)
                        || double.IsNaN(rR) || double.IsInfinity(rR) || !(rR > rL))
                        return false;
                    _lineSkews[ch] = s;
                    if (s != 0.0) hasNonZeroSkew = true;
                }
            }
            else
            {
                Array.Clear(_lineSkews, 0, _lineSkews.Length);
            }
            for (int attempt = 0; attempt < MaxSnapshotRetries; attempt++)
            {
                LastAttemptCount = attempt + 1;
                ChannelLinearMap[] foldMaps;
                PlanarStoreSnapshot snapshot;
                if (displayMaps == null)
                {
                    foldMaps = _maps;
                    snapshot = _store.CaptureSnapshotWithHardwareMaps(_maps);
                }
                else
                {
                    foldMaps = displayMaps;
                    snapshot = _store.CaptureSnapshot();
                }
                if (!snapshot.IsSeeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG <= snapshot.FirstValidG) return false;
                double storeFirstSec = snapshot.TimeAxis.SecondsAt(snapshot.FirstValidG);
                double storeLastSec = snapshot.TimeAxis.SecondsAt(snapshot.PublishedG - 1L);
                if (double.IsNaN(storeFirstSec) || double.IsInfinity(storeFirstSec)
                    || double.IsNaN(storeLastSec) || double.IsInfinity(storeLastSec)) return false;

                long first = 0L, after = 0L;
                bool beforeRetained = false;
                bool afterPublished = false;
                long envelopeSpanSamples = 0L;
                if (!hasNonZeroSkew)
                {
                    if (!snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(leftSeconds, out first)
                        || !snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(rightSeconds, out after)) return false;
                    beforeRetained = first < snapshot.FirstValidG;
                    afterPublished = after > snapshot.PublishedG;
                    first = Math.Max(first, snapshot.FirstValidG);
                    after = Math.Min(after, snapshot.PublishedG);
                    if (after <= first)
                    {
                        if (!_store.IsSnapshotStillRetained(snapshot)) continue;
                        Snapshot = snapshot; BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        return true;
                    }
                    // Double-valued X cannot distinguish every integer index at or
                    // beyond 2^53. Refuse instead of silently merging adjacent points.
                    if (first >= 9007199254740992L || after > 9007199254740992L) return false;
                    long length = after - first;
                    envelopeSpanSamples = length;
                    if (!preferEnvelope && length <= _maxPoints)
                    {
                        int count = (int)length;
                        if (!_store.TryCopySynchronizedDisplayPoints(snapshot, first, count, foldMaps, _times, _values))
                            continue;
                        Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                        BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        Count = count; Mode = FrameMode.Points; return true;
                    }
                    if (preferEnvelope && length <= 3)
                    {
                        int count = (int)length;
                        if (!_store.TryCopySynchronizedDisplayPoints(snapshot, first, count, foldMaps, _times, _values))
                            continue;
                        Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                        BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        Count = count; Mode = FrameMode.Points; return true;
                    }
                }
                else
                {
                    long maxChLen = 0L;
                    long minChFirst = long.MaxValue;
                    long maxChAfter = long.MinValue;
                    for (int ch = 0; ch < _store.ChannelCount; ch++)
                    {
                        long fCh, aCh;
                        if (!snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(leftSeconds - _lineSkews[ch], out fCh)
                            || !snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(rightSeconds - _lineSkews[ch], out aCh))
                            return false;
                        if (fCh < snapshot.FirstValidG) beforeRetained = true;
                        if (aCh > snapshot.PublishedG) afterPublished = true;
                        fCh = Math.Max(fCh, snapshot.FirstValidG);
                        aCh = Math.Min(aCh, snapshot.PublishedG);
                        if (fCh >= 9007199254740992L || aCh > 9007199254740992L) return false;
                        if (aCh > fCh)
                        {
                            long chLen = aCh - fCh;
                            _chFirst[ch] = fCh;
                            _chCounts[ch] = chLen > int.MaxValue ? int.MaxValue : (int)chLen;
                            if (chLen > maxChLen) maxChLen = chLen;
                            if (fCh < minChFirst) minChFirst = fCh;
                            if (aCh > maxChAfter) maxChAfter = aCh;
                        }
                        else
                        {
                            _chFirst[ch] = snapshot.FirstValidG;
                            _chCounts[ch] = 0;
                        }
                    }
                    if (maxChLen == 0L)
                    {
                        if (!_store.IsSnapshotStillRetained(snapshot)) continue;
                        Snapshot = snapshot; BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        return true;
                    }
                    envelopeSpanSamples = maxChLen;
                    if (!preferEnvelope && maxChLen <= _maxPoints)
                    {
                        if (!_store.TryCopySkewedDisplayPoints(snapshot, _chFirst, _chCounts, foldMaps, _lineSkews, _pointTimes, _values))
                            continue;
                        HasPerChannelPoints = true;
                        Snapshot = snapshot; FirstIndex = minChFirst; EndIndexExclusive = maxChAfter;
                        BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        Count = (int)maxChLen; Mode = FrameMode.Points; return true;
                    }
                    if (preferEnvelope && maxChLen <= 3)
                    {
                        if (!_store.TryCopySkewedDisplayPoints(snapshot, _chFirst, _chCounts, foldMaps, _lineSkews, _pointTimes, _values))
                            continue;
                        HasPerChannelPoints = true;
                        Snapshot = snapshot; FirstIndex = minChFirst; EndIndexExclusive = maxChAfter;
                        BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = snapshot.SampleRateHz;
                        Count = (int)maxChLen; Mode = FrameMode.Points; return true;
                    }
                    first = minChFirst;
                    after = maxChAfter;
                }
                int bucketCount = preferEnvelope && envelopeSpanSamples > 3
                    ? (int)Math.Min(_maxBuckets, Math.Max(2L, envelopeSpanSamples / 2L))
                    : _maxBuckets;
                double bucketWidth = (rightSeconds - leftSeconds) / bucketCount;
                if (!(bucketWidth > 0.0) || !(leftSeconds + bucketWidth > leftSeconds)
                    || !(rightSeconds - bucketWidth < rightSeconds)) return false;
                if (!_store.TryFoldSynchronizedDisplayBuckets(snapshot, first, after - 1,
                    leftSeconds, rightSeconds - leftSeconds, foldMaps, hasNonZeroSkew ? _lineSkews : null,
                    bucketCount, _x, _min, _max, _has, _gap, _filled))
                    continue;
                Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                EffectiveSampleRateHz = snapshot.SampleRateHz;
                Count = bucketCount; Mode = FrameMode.Envelope; return true;
            }
            return false;
        }

        public bool TryBuildWithProcessing(
            double leftSeconds,
            double rightSeconds,
            ChannelLinearMap[] displayMaps,
            bool[] bwLimits,
            double[] lineSkews,
            AcquireMode acquireMode,
            int decimFactor,
            int avgCount,
            int sincFactor)
        {
            bool anyBw = false;
            int nCh = _store.ChannelCount;
            if (bwLimits != null)
            {
                for (int ch = 0; ch < nCh && ch < bwLimits.Length; ch++)
                    if (bwLimits[ch]) { anyBw = true; break; }
            }
            int d = decimFactor > 1 ? decimFactor : 1;
            int sf = sincFactor > 1 ? sincFactor : 1;

            if (!anyBw && d == 1 && sf == 1 && acquireMode == AcquireMode.Sample)
                return TryBuild(leftSeconds, rightSeconds, displayMaps, lineSkews, false);

            Mode = FrameMode.Empty; Count = 0; HasPerChannelPoints = false; Snapshot = default(PlanarStoreSnapshot);
            FirstIndex = EndIndexExclusive = 0;
            EffectiveSampleRateHz = 0.0;
            BeforeRetainedRange = AfterPublishedRange = false;
            StoreFirstValidSeconds = StorePublishedLastSeconds = double.NaN;
            LastAttemptCount = 0;
            Array.Clear(_chCounts, 0, _chCounts.Length);

            if (double.IsNaN(leftSeconds) || double.IsInfinity(leftSeconds)
                || double.IsNaN(rightSeconds) || double.IsInfinity(rightSeconds)
                || !(rightSeconds > leftSeconds) || double.IsInfinity(rightSeconds - leftSeconds)) return false;
            if (displayMaps != null)
            {
                if (displayMaps.Length < nCh) return false;
                for (int ch = 0; ch < nCh; ch++)
                    if (!displayMaps[ch].IsValid) return false;
            }
            bool hasNonZeroSkew = false;
            if (lineSkews != null)
            {
                if (lineSkews.Length < nCh) return false;
                for (int ch = 0; ch < nCh; ch++)
                {
                    double s = lineSkews[ch];
                    if (double.IsNaN(s) || double.IsInfinity(s)) return false;
                    double rL = leftSeconds - s;
                    double rR = rightSeconds - s;
                    if (double.IsNaN(rL) || double.IsInfinity(rL)
                        || double.IsNaN(rR) || double.IsInfinity(rR) || !(rR > rL))
                        return false;
                    _lineSkews[ch] = s;
                    if (s != 0.0) hasNonZeroSkew = true;
                }
            }
            else
            {
                Array.Clear(_lineSkews, 0, _lineSkews.Length);
            }

            long alignStep = (acquireMode == AcquireMode.HighRes
                || acquireMode == AcquireMode.PeakDetect
                || acquireMode == AcquireMode.Envelope)
                ? 2L * d : (long)d;
            long rawPerOut = PlanarConditioningTracker.RawSamplesPerOutputSample(acquireMode, d);
            bool preferBucketMean = acquireMode == AcquireMode.HighRes || acquireMode == AcquireMode.Average;

            for (int attempt = 0; attempt < MaxSnapshotRetries; attempt++)
            {
                LastAttemptCount = attempt + 1;
                ChannelLinearMap[] foldMaps;
                PlanarStoreSnapshot snapshot;
                if (displayMaps == null)
                {
                    foldMaps = _maps;
                    snapshot = _store.CaptureSnapshotWithHardwareMaps(_maps);
                }
                else
                {
                    foldMaps = displayMaps;
                    snapshot = _store.CaptureSnapshot();
                }
                if (!snapshot.IsSeeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG <= snapshot.FirstValidG) return false;

                double storeFirstSec = snapshot.TimeAxis.SecondsAt(snapshot.FirstValidG);
                double storeLastSec = snapshot.TimeAxis.SecondsAt(snapshot.PublishedG - 1L);
                if (double.IsNaN(storeFirstSec) || double.IsInfinity(storeFirstSec)
                    || double.IsNaN(storeLastSec) || double.IsInfinity(storeLastSec)) return false;

                double effRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(snapshot.SampleRateHz, acquireMode, d);
                if (!(effRateHz > 0.0)) return false;

                bool beforeRetained = false;
                bool afterPublished = false;
                long first = long.MaxValue;
                long after = long.MinValue;
                long maxChSpan = 0L;

                for (int ch = 0; ch < nCh; ch++)
                {
                    long fCh, aCh;
                    double sk = hasNonZeroSkew ? _lineSkews[ch] : 0.0;
                    if (!snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(leftSeconds - sk, out fCh)
                        || !snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(rightSeconds - sk, out aCh))
                        return false;
                    if (fCh < snapshot.FirstValidG) beforeRetained = true;
                    if (aCh > snapshot.PublishedG) afterPublished = true;
                    fCh = Math.Max(fCh, snapshot.FirstValidG);
                    aCh = Math.Min(aCh, snapshot.PublishedG);
                    if (fCh >= 9007199254740992L || aCh > 9007199254740992L) return false;

                    if (alignStep > 1L && aCh > fCh)
                    {
                        long rem = fCh % alignStep;
                        if (rem != 0L && fCh - rem >= snapshot.FirstValidG)
                            fCh -= rem;
                    }

                    long span = aCh > fCh ? (aCh - fCh) : 0L;
                    _chFirst[ch] = fCh;
                    _chCounts[ch] = span > int.MaxValue ? int.MaxValue : (int)span;
                    if (span > 0L)
                    {
                        if (span > maxChSpan) maxChSpan = span;
                        if (fCh < first) first = fCh;
                        if (aCh > after) after = aCh;
                    }
                }

                if (maxChSpan == 0L || after <= first)
                {
                    if (!_store.IsSnapshotStillRetained(snapshot)) continue;
                    Snapshot = snapshot; BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                    StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                    EffectiveSampleRateHz = effRateHz;
                    return true;
                }

                // Fast O(log N) pyramid path when raw span exceeds bounded contiguous window
                // or when unmodified Envelope wants full pyramid extrema buckets.
                long maxRawForContiguous = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints / 2L;
                bool wantContiguous = maxChSpan <= maxRawForContiguous;
                if (!anyBw && d == 1 && sf == 1 && acquireMode == AcquireMode.Envelope && maxChSpan > 3)
                    wantContiguous = false;

                if (wantContiguous)
                {
                    int warmOut = 0;
                    if (acquireMode == AcquireMode.Average) warmOut = Math.Max(16, Math.Min(avgCount, 512) * 3);
                    else if (acquireMode == AcquireMode.Envelope) warmOut = Math.Max(8, Math.Min(avgCount, 512));
                    if (sf > 1) warmOut += SincReconstruct.Taps + 2;
                    long warmRaw = warmOut * alignStep;

                    bool okAll = true;
                    bool evicted = false;
                    int maxFinalCount = 0;

                    for (int ch = 0; ch < nCh; ch++)
                    {
                        int visLen = _chCounts[ch];
                        if (visLen <= 0)
                        {
                            _chCounts[ch] = 0;
                            continue;
                        }
                        long visStart = _chFirst[ch];
                        long visEnd = visStart + visLen;
                        long readStart = visStart - warmRaw;
                        if (readStart < snapshot.FirstValidG) readStart = snapshot.FirstValidG;
                        if (alignStep > 1L)
                        {
                            long rem = readStart % alignStep;
                            if (rem != 0L)
                            {
                                long rounded = readStart + (alignStep - rem);
                                if (rounded <= visStart) readStart = rounded;
                                else if (readStart - rem >= snapshot.FirstValidG) readStart -= rem;
                            }
                        }
                        TimeAxisBreak seg;
                        if (snapshot.TimeAxis.TryGetSegmentAt(visEnd - 1L, out seg) && seg.StartIndex > readStart && seg.StartIndex < visEnd)
                            readStart = seg.StartIndex;
                        int totalRaw = (int)Math.Min((long)PlanarAcquisitionStore.MaxSynchronizedDisplayPoints, visEnd - readStart);
                        if (totalRaw <= 0) { _chCounts[ch] = 0; continue; }

                        EnsureProcBuffers(totalRaw, totalRaw * sf + 16);

                        bool chBw = bwLimits != null && ch < bwLimits.Length && bwLimits[ch];
                        bool unusedWarmup;
                        PlanarConditioningTracker.ReadConditionedWindow(
                            _store, ch, readStart, totalRaw, foldMaps[ch], chBw, snapshot.SampleRateHz, _procRawBuf, 0, out unusedWarmup);

                        int hint = -1;
                        double skew = hasNonZeroSkew ? _lineSkews[ch] : 0.0;
                        for (int i = 0; i < totalRaw; i++)
                            _procRawTimes[i] = snapshot.TimeAxis.SecondsAt(readStart + i, ref hint) + skew;

                        int outLen;
                        PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            _procRawBuf, totalRaw, acquireMode, d, avgCount, _procOutBuf, out outLen, _procRawTimes, _procOutTimes);

                        if (!_store.IsSnapshotRangeStillRetained(snapshot, readStart, visEnd - 1L))
                        {
                            evicted = true;
                            okAll = false;
                            break;
                        }

                        // Trim warmup prefix strictly before leftSeconds (keeping Sinc left guard if sf > 1).
                        int keepFrom = 0;
                        double minKeptTime = leftSeconds - (sf > 1 ? SincReconstruct.Taps / Math.Max(1.0, effRateHz) : 0.0);
                        while (keepFrom < outLen && _procOutTimes[keepFrom] < minKeptTime)
                            keepFrom++;
                        int keepCount = outLen - keepFrom;
                        if (keepCount <= 0) { _chCounts[ch] = 0; continue; }

                        double[] finalY;
                        double[] finalT;
                        int finalLen;

                        if (sf > 1 && keepCount >= 2)
                        {
                            ResampleWithGapPreservation(_procOutBuf, _procOutTimes, keepFrom, keepCount, sf,
                                out finalY, out finalT, out finalLen);
                        }
                        else
                        {
                            finalY = _procOutBuf;
                            finalT = _procOutTimes;
                            finalLen = keepCount;
                            if (keepFrom > 0)
                            {
                                Array.Copy(_procOutBuf, keepFrom, _procOutBuf, 0, keepCount);
                                Array.Copy(_procOutTimes, keepFrom, _procOutTimes, 0, keepCount);
                            }
                        }

                        // Trim residual warmup strictly < leftSeconds when sf > 1 overshot left edge.
                        int trimL = 0;
                        while (trimL < finalLen - 1 && finalT[trimL] < leftSeconds - 1e-12) trimL++;
                        if (trimL > 0)
                        {
                            finalLen -= trimL;
                            Array.Copy(finalY, trimL, finalY, 0, finalLen);
                            Array.Copy(finalT, trimL, finalT, 0, finalLen);
                        }

                        int fit = finalLen > _maxPoints ? _maxPoints : finalLen;
                        if (finalLen <= _maxPoints)
                        {
                            Array.Copy(finalY, 0, _values[ch], 0, fit);
                            Array.Copy(finalT, 0, _pointTimes[ch], 0, fit);
                            _chCounts[ch] = fit;
                            if (fit > maxFinalCount) maxFinalCount = fit;
                        }
                        else
                        {
                            // Output density exceeds _maxPoints (e.g. Sinc x8 on ~1k points): fold into buckets.
                            FoldMemorySeriesToBuckets(ch, finalT, finalY, finalLen, leftSeconds, rightSeconds, _maxBuckets);
                            maxFinalCount = -1; // Signal bucket fallback
                        }
                    }

                    if (evicted) continue;
                    if (!okAll) return false;

                    if (maxFinalCount < 0)
                    {
                        // Bucket path already folded each channel into _x/_min/_max/_has/_gap when finalLen > _maxPoints.
                        // Re-fold any short channel that wrote _values so all planes share Envelope mode cleanly.
                        for (int ch = 0; ch < nCh; ch++)
                        {
                            if (_chCounts[ch] > 0)
                                FoldMemorySeriesToBuckets(ch, _pointTimes[ch], _values[ch], _chCounts[ch], leftSeconds, rightSeconds, _maxBuckets);
                            else
                            {
                                Array.Clear(_has[ch], 0, _maxBuckets);
                                Array.Clear(_gap[ch], 0, _maxBuckets);
                                _filled[ch] = 0;
                            }
                        }
                        Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                        BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = effRateHz;
                        Count = _maxBuckets; Mode = FrameMode.Envelope; return true;
                    }

                    if (maxFinalCount == 0)
                    {
                        if (!_store.IsSnapshotStillRetained(snapshot)) continue;
                        Snapshot = snapshot; BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                        StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                        EffectiveSampleRateHz = effRateHz;
                        return true;
                    }

                    if (!hasNonZeroSkew && nCh > 0 && _chCounts[0] > 0)
                    {
                        bool allSameLen = true;
                        int c0 = _chCounts[0];
                        for (int ch = 1; ch < nCh; ch++)
                            if (_chCounts[ch] != c0) { allSameLen = false; break; }
                        if (allSameLen)
                        {
                            Array.Copy(_pointTimes[0], _times, c0);
                            HasPerChannelPoints = false;
                            Count = c0;
                        }
                        else
                        {
                            HasPerChannelPoints = true;
                            Count = maxFinalCount;
                        }
                    }
                    else
                    {
                        HasPerChannelPoints = true;
                        Count = maxFinalCount;
                    }
                    Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                    BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                    StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                    EffectiveSampleRateHz = effRateHz;
                    Mode = FrameMode.Points;
                    return true;
                }

                int bucketCount = acquireMode == AcquireMode.Envelope && maxChSpan > 3
                    ? (int)Math.Min(_maxBuckets, Math.Max(2L, maxChSpan / 2L))
                    : _maxBuckets;
                double bucketWidth = (rightSeconds - leftSeconds) / bucketCount;
                if (!(bucketWidth > 0.0) || !(leftSeconds + bucketWidth > leftSeconds)
                    || !(rightSeconds - bucketWidth < rightSeconds)) return false;
                if (!_store.TryFoldSynchronizedDisplayBuckets(snapshot, first, after - 1,
                    leftSeconds, rightSeconds - leftSeconds, foldMaps, hasNonZeroSkew ? _lineSkews : null,
                    bucketCount, _x, _min, _max, _has, _gap, _filled, preferBucketMean))
                    continue;
                Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                StoreFirstValidSeconds = storeFirstSec; StorePublishedLastSeconds = storeLastSec;
                EffectiveSampleRateHz = effRateHz;
                Count = bucketCount; Mode = FrameMode.Envelope; return true;
            }
            return false;
        }

        public bool TryEvaluateMath(
            string formula,
            int[] scopeChannelsByPlane,
            out FrameMode mathMode,
            out int mathCount,
            out double[] mathX,
            out double[] mathY,
            out double[] mathMin,
            out double[] mathMax,
            out bool[] mathHas,
            out bool[] mathGap,
            out string error)
        {
            mathMode = FrameMode.Empty;
            mathCount = 0;
            mathX = null; mathY = null; mathMin = null; mathMax = null;
            mathHas = null; mathGap = null; error = null;
            if (string.IsNullOrWhiteSpace(formula) || Count <= 0 || scopeChannelsByPlane == null) return false;
            int nCh = _store.ChannelCount;
            if (scopeChannelsByPlane.Length < nCh) return false;
            double evalRate = EffectiveSampleRateHz > 0.0 ? EffectiveSampleRateHz : 1.0;

            try
            {
                if (Mode == FrameMode.Points)
                {
                    int len = Count;
                    double[] baseX = !HasPerChannelPoints ? _times : _pointTimes[0];
                    if (HasPerChannelPoints)
                    {
                        len = int.MaxValue;
                        for (int p = 0; p < nCh; p++)
                        {
                            if (_chCounts[p] > 0 && _chCounts[p] < len)
                            {
                                len = _chCounts[p];
                                baseX = _pointTimes[p];
                            }
                        }
                        if (len == int.MaxValue || len <= 0) return false;
                    }

                    EnsureMathBuffers(len, len);
                    var dict = new Dictionary<string, double[]>(nCh, StringComparer.Ordinal);
                    bool anyNaN = false;
                    for (int p = 0; p < nCh; p++)
                    {
                        int sc = scopeChannelsByPlane[p];
                        if (sc < 0) continue;
                        var arr = new double[len];
                        Array.Copy(_values[p], 0, arr, 0, len);
                        for (int i = 0; i < len; i++)
                            if (double.IsNaN(arr[i]) || double.IsInfinity(arr[i])) { anyNaN = true; break; }
                        dict["CH" + (sc + 1)] = arr;
                    }
                    if (dict.Count == 0) { error = "no source channels"; return false; }

                    Array.Copy(baseX, 0, _mathX, 0, len);
                    if (!anyNaN)
                    {
                        double[] evaluated = MathEngine.Evaluate(formula, dict, evalRate);
                        int copyLen = Math.Min(len, evaluated.Length);
                        Array.Copy(evaluated, 0, _mathY, 0, copyLen);
                        mathCount = copyLen;
                    }
                    else
                    {
                        // Split across non-finite gap runs so IIR filter expressions do not smear NaN past a hole.
                        int idx = 0;
                        while (idx < len)
                        {
                            bool valid = true;
                            foreach (var kv in dict)
                            {
                                double v = kv.Value[idx];
                                if (double.IsNaN(v) || double.IsInfinity(v)) { valid = false; break; }
                            }
                            if (!valid)
                            {
                                _mathY[idx] = double.NaN;
                                idx++;
                                continue;
                            }
                            int end = idx + 1;
                            while (end < len)
                            {
                                bool okAtEnd = true;
                                foreach (var kv in dict)
                                {
                                    double v = kv.Value[end];
                                    if (double.IsNaN(v) || double.IsInfinity(v)) { okAtEnd = false; break; }
                                }
                                if (!okAtEnd) break;
                                end++;
                            }
                            int segLen = end - idx;
                            var subDict = new Dictionary<string, double[]>(dict.Count, StringComparer.Ordinal);
                            foreach (var kv in dict)
                            {
                                var sub = new double[segLen];
                                Array.Copy(kv.Value, idx, sub, 0, segLen);
                                subDict[kv.Key] = sub;
                            }
                            double[] evaluated = MathEngine.Evaluate(formula, subDict, evalRate);
                            Array.Copy(evaluated, 0, _mathY, idx, Math.Min(segLen, evaluated.Length));
                            idx = end;
                        }
                        mathCount = len;
                    }

                    mathMode = FrameMode.Points;
                    mathX = _mathX;
                    mathY = _mathY;
                    return mathCount > 0;
                }
                else if (Mode == FrameMode.Envelope)
                {
                    int bCount = Count;
                    EnsureMathBuffers(bCount, bCount);
                    Array.Copy(_x[0], 0, _mathX, 0, bCount);
                    Array.Clear(_mathHas, 0, bCount);
                    Array.Clear(_mathGap, 0, bCount);

                    int idx = 0;
                    while (idx < bCount)
                    {
                        bool allHave = true;
                        bool anyGap = false;
                        for (int p = 0; p < nCh; p++)
                        {
                            if (_gap[p][idx]) anyGap = true;
                            if (!_has[p][idx]) allHave = false;
                        }
                        if (!allHave || anyGap)
                        {
                            _mathGap[idx] = anyGap;
                            idx++;
                            continue;
                        }
                        int end = idx + 1;
                        while (end < bCount)
                        {
                            bool okAtEnd = true;
                            for (int p = 0; p < nCh; p++)
                                if (_gap[p][end] || !_has[p][end]) { okAtEnd = false; break; }
                            if (!okAtEnd) break;
                            end++;
                        }
                        int segLen = end - idx;
                        var dictMin = new Dictionary<string, double[]>(nCh, StringComparer.Ordinal);
                        var dictMax = new Dictionary<string, double[]>(nCh, StringComparer.Ordinal);
                        for (int p = 0; p < nCh; p++)
                        {
                            int sc = scopeChannelsByPlane[p];
                            if (sc < 0) continue;
                            var sMin = new double[segLen];
                            var sMax = new double[segLen];
                            Array.Copy(_min[p], idx, sMin, 0, segLen);
                            Array.Copy(_max[p], idx, sMax, 0, segLen);
                            string key = "CH" + (sc + 1);
                            dictMin[key] = sMin;
                            dictMax[key] = sMax;
                        }
                        if (dictMin.Count == 0) { error = "no source channels"; return false; }

                        double[] resMin = MathEngine.Evaluate(formula, dictMin, evalRate);
                        double[] resMax = MathEngine.Evaluate(formula, dictMax, evalRate);
                        int evalLen = Math.Min(segLen, Math.Min(resMin.Length, resMax.Length));
                        for (int k = 0; k < evalLen; k++)
                        {
                            double a = resMin[k];
                            double b = resMax[k];
                            if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
                            {
                                _mathGap[idx + k] = true;
                                _mathHas[idx + k] = false;
                            }
                            else
                            {
                                _mathMin[idx + k] = Math.Min(a, b);
                                _mathMax[idx + k] = Math.Max(a, b);
                                _mathHas[idx + k] = true;
                                _mathGap[idx + k] = false;
                            }
                        }
                        idx = end;
                    }

                    mathMode = FrameMode.Envelope;
                    mathCount = bCount;
                    mathX = _mathX;
                    mathMin = _mathMin;
                    mathMax = _mathMax;
                    mathHas = _mathHas;
                    mathGap = _mathGap;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            return false;
        }

        private void EnsureProcBuffers(int rawCap, int outCap)
        {
            if (_procRawBuf == null || _procRawBuf.Length < rawCap)
            {
                _procRawBuf = new double[rawCap];
                _procRawTimes = new double[rawCap];
            }
            if (_procOutBuf == null || _procOutBuf.Length < rawCap)
            {
                _procOutBuf = new double[rawCap];
                _procOutTimes = new double[rawCap];
            }
            if (_sincOutBuf == null || _sincOutBuf.Length < outCap)
            {
                _sincOutBuf = new double[outCap];
                _sincOutTimes = new double[outCap];
            }
        }

        private void EnsureMathBuffers(int ptCap, int bCap)
        {
            if (_mathX == null || _mathX.Length < Math.Max(ptCap, bCap))
            {
                int sz = Math.Max(ptCap, bCap);
                _mathX = new double[sz];
                _mathY = new double[sz];
                _mathMin = new double[sz];
                _mathMax = new double[sz];
                _mathHas = new bool[sz];
                _mathGap = new bool[sz];
            }
        }

        private void ResampleWithGapPreservation(double[] values, double[] times, int offset, int count, int factor,
            out double[] outValues, out double[] outTimes, out int outCount)
        {
            int maxNeeded = count * factor + 8;
            if (_sincOutBuf == null || _sincOutBuf.Length < maxNeeded)
            {
                _sincOutBuf = new double[maxNeeded];
                _sincOutTimes = new double[maxNeeded];
            }
            outValues = _sincOutBuf;
            outTimes = _sincOutTimes;
            outCount = 0;

            int i = 0;
            while (i < count)
            {
                double v = values[offset + i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    outValues[outCount] = double.NaN;
                    outTimes[outCount] = times[offset + i];
                    outCount++;
                    i++;
                    continue;
                }
                int j = i + 1;
                while (j < count)
                {
                    double vj = values[offset + j];
                    if (double.IsNaN(vj) || double.IsInfinity(vj)) break;
                    j++;
                }
                int segLen = j - i;
                if (segLen < 2)
                {
                    outValues[outCount] = v;
                    outTimes[outCount] = times[offset + i];
                    outCount++;
                }
                else
                {
                    if (_sincSegIn == null || _sincSegIn.Length < segLen)
                        _sincSegIn = new double[segLen];
                    Array.Copy(values, offset + i, _sincSegIn, 0, segLen);
                    int denseLen;
                    double[] dense = SincReconstruct.Resample(_sincSegIn, segLen, factor, ref _sincSegOut, out denseLen);
                    for (int k = 0; k < denseLen; k++)
                    {
                        int baseIdx = Math.Min(segLen - 2, k / factor);
                        int rem = k - baseIdx * factor;
                        double t0 = times[offset + i + baseIdx];
                        double t1 = times[offset + i + baseIdx + 1];
                        outValues[outCount] = dense[k];
                        outTimes[outCount] = t0 + (t1 - t0) * ((double)rem / factor);
                        outCount++;
                    }
                }
                i = j;
            }
        }

        private void FoldMemorySeriesToBuckets(int ch, double[] times, double[] values, int count,
            double leftSeconds, double rightSeconds, int bucketCount)
        {
            double span = rightSeconds - leftSeconds;
            double dtBucket = span / bucketCount;
            Array.Clear(_has[ch], 0, bucketCount);
            Array.Clear(_gap[ch], 0, bucketCount);
            _filled[ch] = 0;
            for (int b = 0; b < bucketCount; b++)
            {
                _x[ch][b] = leftSeconds + (b + 0.5) * dtBucket;
                _min[ch][b] = double.PositiveInfinity;
                _max[ch][b] = double.NegativeInfinity;
            }
            for (int i = 0; i < count; i++)
            {
                double t = times[i];
                if (t < leftSeconds || t >= rightSeconds) continue;
                int b = (int)((t - leftSeconds) / dtBucket);
                if (b < 0 || b >= bucketCount) continue;
                double v = values[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    _gap[ch][b] = true;
                    continue;
                }
                if (!_has[ch][b])
                {
                    _min[ch][b] = _max[ch][b] = v;
                    _has[ch][b] = true;
                }
                else
                {
                    if (v < _min[ch][b]) _min[ch][b] = v;
                    if (v > _max[ch][b]) _max[ch][b] = v;
                }
            }
            int filled = 0;
            for (int b = 0; b < bucketCount; b++)
            {
                if (_gap[ch][b]) _has[ch][b] = false;
                if (_has[ch][b]) filled++;
            }
            _filled[ch] = filled;
        }

        /// <summary>Fold the full currently retained store span into reusable
        /// overview buckets without touching the legacy mirror. Zero heap
        /// allocations in steady state.</summary>
        public bool TryBuildOverview(ChannelLinearMap[] displayMaps = null, int bucketCount = MaxOverviewBuckets)
        {
            OverviewBucketCount = 0;
            OverviewMinSeconds = OverviewMaxSeconds = double.NaN;
            if (displayMaps != null)
            {
                if (displayMaps.Length < _store.ChannelCount) return false;
                for (int ch = 0; ch < _store.ChannelCount; ch++)
                    if (!displayMaps[ch].IsValid) return false;
            }
            int buckets = bucketCount < 32 ? 32 : (bucketCount > MaxOverviewBuckets ? MaxOverviewBuckets : bucketCount);
            for (int attempt = 0; attempt < MaxSnapshotRetries; attempt++)
            {
                ChannelLinearMap[] foldMaps;
                PlanarStoreSnapshot snapshot;
                if (displayMaps == null)
                {
                    foldMaps = _maps;
                    snapshot = _store.CaptureSnapshotWithHardwareMaps(_maps);
                }
                else
                {
                    foldMaps = displayMaps;
                    snapshot = _store.CaptureSnapshot();
                }
                if (!snapshot.IsSeeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG - snapshot.FirstValidG < 2L) return false;
                long firstG = snapshot.FirstValidG;
                long lastG = snapshot.PublishedG - 1L;
                if (lastG > 9007199254740992L) return false;
                double ovMin = snapshot.TimeAxis.SecondsAt(firstG);
                double ovMax = snapshot.TimeAxis.SecondsAt(lastG);
                double ovSpan = ovMax - ovMin;
                double step = ovSpan / buckets;
                if (double.IsNaN(ovMin) || double.IsInfinity(ovMin)
                    || double.IsNaN(ovMax) || double.IsInfinity(ovMax)
                    || !(ovSpan > 0.0) || double.IsInfinity(ovSpan)
                    || !(step > 0.0) || !(ovMin + step > ovMin) || !(ovMax - step < ovMax))
                    return false;
                if (!_store.TryFoldSynchronizedDisplayBuckets(snapshot, firstG, lastG,
                    ovMin, ovSpan, foldMaps, null, buckets,
                    _ovX, _ovMin, _ovMax, _ovHas, _ovGap, _ovFilled))
                    continue;
                OverviewMinSeconds = ovMin;
                OverviewMaxSeconds = ovMax;
                OverviewBucketCount = buckets;
                return true;
            }
            return false;
        }
    }
}
