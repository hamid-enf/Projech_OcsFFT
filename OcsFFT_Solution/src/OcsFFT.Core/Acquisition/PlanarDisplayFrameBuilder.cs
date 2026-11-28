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
        private readonly PlanarAcquisitionStore _store;
        private readonly int _maxPoints, _maxBuckets;
        private readonly ChannelLinearMap[] _maps;
        private readonly double[] _times;
        private readonly double[][] _values, _x, _min, _max;
        private readonly bool[][] _has, _gap;
        private readonly int[] _filled;

        // Arrays are borrowed until the next Build call; one owner/thread.
        public PlanarAcquisitionStore Store { get { return _store; } }
        public FrameMode Mode { get; private set; }
        public int Count { get; private set; }
        public PlanarStoreSnapshot Snapshot { get; private set; }
        public long FirstIndex { get; private set; }
        public long EndIndexExclusive { get; private set; }
        /// <summary>The requested window began before the oldest retained index.
        /// It does not identify the physical reason or amount of any loss.</summary>
        public bool BeforeRetainedRange { get; private set; }
        /// <summary>The requested window extended beyond the frozen publication
        /// boundary. Those times cannot be treated as received samples.</summary>
        public bool AfterPublishedRange { get; private set; }
        public double[] Times { get { return _times; } }
        public double[][] Values { get { return _values; } }
        public double[][] BucketX { get { return _x; } }
        public double[][] BucketMin { get { return _min; } }
        public double[][] BucketMax { get { return _max; } }
        public bool[][] BucketHas { get { return _has; } }
        public bool[][] BucketGap { get { return _gap; } }
        public int[] Filled { get { return _filled; } }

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
            for (int ch = 0; ch < n; ch++)
            {
                _values[ch] = new double[maxPoints];
                _x[ch] = new double[maxBuckets]; _min[ch] = new double[maxBuckets]; _max[ch] = new double[maxBuckets];
                _has[ch] = new bool[maxBuckets]; _gap[ch] = new bool[maxBuckets];
            }
        }

        /// <summary>
        /// Build [leftSeconds,rightSeconds), with no per-channel skew or
        /// stateful conditioning. With no displayMaps, results use hardware
        /// calibration only; with displayMaps (one valid ChannelLinearMap per
        /// store channel, typically the hardware calibration composed with the
        /// scope front-end), those coefficients are folded instead — the
        /// caller owns composing them and re-checking the front-end revision
        /// after the fold. The entire result is invalid after false; callers
        /// must also handle successful empty windows. Estimated indices stay
        /// marked on Snapshot. Retention eviction/reset/fault during this
        /// call causes a refusal.
        /// </summary>
        public bool TryBuild(double leftSeconds, double rightSeconds,
            ChannelLinearMap[] displayMaps = null)
        {
            Mode = FrameMode.Empty; Count = 0; Snapshot = default(PlanarStoreSnapshot);
            FirstIndex = EndIndexExclusive = 0;
            BeforeRetainedRange = AfterPublishedRange = false;
            if (double.IsNaN(leftSeconds) || double.IsInfinity(leftSeconds)
                || double.IsNaN(rightSeconds) || double.IsInfinity(rightSeconds)
                || !(rightSeconds > leftSeconds) || double.IsInfinity(rightSeconds - leftSeconds)) return false;
            ChannelLinearMap[] foldMaps;
            PlanarStoreSnapshot snapshot;
            if (displayMaps == null)
            {
                foldMaps = _maps;
                snapshot = _store.CaptureSnapshotWithHardwareMaps(_maps);
            }
            else
            {
                if (displayMaps.Length < _store.ChannelCount) return false;
                for (int ch = 0; ch < _store.ChannelCount; ch++)
                    if (!displayMaps[ch].IsValid) return false;
                foldMaps = displayMaps;
                snapshot = _store.CaptureSnapshot();
            }
            if (!snapshot.IsSeeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                || snapshot.PublishedG <= snapshot.FirstValidG) return false;
            long first, after;
            if (!snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(leftSeconds, out first)
                || !snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(rightSeconds, out after)) return false;
            bool beforeRetained = first < snapshot.FirstValidG;
            bool afterPublished = after > snapshot.PublishedG;
            first = Math.Max(first, snapshot.FirstValidG);
            after = Math.Min(after, snapshot.PublishedG);
            if (after <= first)
            {
                if (!_store.IsSnapshotStillRetained(snapshot)) return false;
                Snapshot = snapshot; BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                return true;
            }
            // Double-valued X cannot distinguish every integer index at or
            // beyond 2^53. Refuse instead of silently merging adjacent points.
            if (first >= 9007199254740992L || after > 9007199254740992L) return false;
            long length = after - first;
            if (length <= _maxPoints)
            {
                int count = (int)length;
                if (!_store.TryCopySynchronizedDisplayPoints(snapshot, first, count, foldMaps, _times, _values)) return false;
                Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
                BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
                Count = count; Mode = FrameMode.Points; return true;
            }
            double bucketWidth = (rightSeconds - leftSeconds) / _maxBuckets;
            if (!(bucketWidth > 0.0) || !(leftSeconds + bucketWidth > leftSeconds)
                || !(rightSeconds - bucketWidth < rightSeconds)) return false;
            if (!_store.TryFoldSynchronizedDisplayBuckets(snapshot, first, after - 1,
                leftSeconds, rightSeconds - leftSeconds, foldMaps, null,
                _maxBuckets, _x, _min, _max, _has, _gap, _filled)) return false;
            Snapshot = snapshot; FirstIndex = first; EndIndexExclusive = after;
            BeforeRetainedRange = beforeRetained; AfterPublishedRange = afterPublished;
            Count = _maxBuckets; Mode = FrameMode.Envelope; return true;
        }
    }
}
