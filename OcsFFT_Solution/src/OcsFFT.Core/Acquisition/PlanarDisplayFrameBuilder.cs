using System;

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

        // Arrays are borrowed until the next Build call; one owner/thread.
        public PlanarAcquisitionStore Store { get { return _store; } }
        public FrameMode Mode { get; private set; }
        public int Count { get; private set; }
        public bool HasPerChannelPoints { get; private set; }
        public PlanarStoreSnapshot Snapshot { get; private set; }
        public long FirstIndex { get; private set; }
        public long EndIndexExclusive { get; private set; }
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
                Count = bucketCount; Mode = FrameMode.Envelope; return true;
            }
            return false;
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
