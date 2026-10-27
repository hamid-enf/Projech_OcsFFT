// =====================================================================
// ENF OcsFFT — Core / Streams / EnvelopePyramid.cs
// ---------------------------------------------------------------------
// Immutable-by-contract, dyadic min/max summaries for a retained waveform.
// Exact boundary buckets use the source and a small aligned tree query; no
// bucket can include values outside the requested half-open range.
// Snapshot-only Core primitive: not incremental and not yet integrated with
// acquisition, session seam metadata, WPF, or a renderer.
// =====================================================================
using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>An exact range of source samples in half-open coordinates.
    /// Minimum/Maximum are NaN only when the bucket has no finite values.
    /// HasGap marks NaN/infinite values even in a mixed bucket: a renderer
    /// must not claim continuity across an unknown hole just because extrema
    /// survived. Its exact position is not implied at this resolution.</summary>
    public struct EnvelopeBucket
    {
        public int StartIndex;
        public int EndExclusive;
        public double Minimum;
        public double Maximum;
        public bool HasGap;
    }

    /// <summary>Multiresolution extrema with exact viewport boundaries.
    /// Build off the UI thread; FillBuckets is allocation-free with a caller
    /// buffer. This is a numerical data structure, not a chart/render engine.</summary>
    public sealed class EnvelopePyramid
    {
        private const int LeafSamples = 16;
        private readonly double[] _samples;
        private readonly double[][] _minimum;
        private readonly double[][] _maximum;
        private readonly byte[][] _hasGap;

        /// <summary>The retained input length.</summary>
        public int SampleCount { get { return _samples.Length; } }
        /// <summary>Whether this instance cloned the input.</summary>
        public bool OwnsSampleSnapshot { get; private set; }
        /// <summary>Bytes of summary payload only; excludes arrays/GC overhead
        /// and the source/snapshot. Useful for honest memory-budget reporting.</summary>
        public long SummaryPayloadBytes { get; private set; }

        /// <summary>Copy the caller's samples before indexing. The caller must keep its
        /// array stable during the copy; later edits cannot invalidate this index.</summary>
        public static EnvelopePyramid BuildSnapshot(double[] samples, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (samples == null) throw new ArgumentNullException("samples");
            cancellationToken.ThrowIfCancellationRequested();
            return new EnvelopePyramid((double[])samples.Clone(), true, cancellationToken);
        }

        /// <summary>Avoid a potentially large copy by borrowing the array.
        /// Caller MUST keep every element unchanged for the whole lifetime,
        /// including while building/querying; violation produces stale extrema.
        /// Do not use with a live ring or a mutable acquisition buffer.</summary>
        public static EnvelopePyramid BuildBorrowed(double[] samples, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (samples == null) throw new ArgumentNullException("samples");
            cancellationToken.ThrowIfCancellationRequested();
            return new EnvelopePyramid(samples, false, cancellationToken);
        }

        private EnvelopePyramid(double[] samples, bool owns, CancellationToken cancellationToken)
        {
            _samples = samples;
            OwnsSampleSnapshot = owns;
            int blocks = (int)(((long)samples.Length + LeafSamples - 1) / LeafSamples);
            int levelCount = 0;
            for (int n = blocks; n > 0; n = n == 1 ? 0 : (n + 1) / 2) levelCount++;
            _minimum = new double[levelCount][];
            _maximum = new double[levelCount][];
            _hasGap = new byte[levelCount][];
            if (blocks == 0) return;
            _minimum[0] = new double[blocks];
            _maximum[0] = new double[blocks];
            _hasGap[0] = new byte[blocks];
            SummaryPayloadBytes = 17L * blocks;
            for (int b = 0; b < blocks; b++)
            {
                if ((b & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                int begin = b * LeafSamples;
                int end = (int)Math.Min((long)samples.Length, (long)begin + LeafSamples);
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                bool any = false, hole = false;
                for (int i = begin; i < end; i++)
                {
                    double v = samples[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { hole = true; continue; }
                    if (!any || v < lo) lo = v;
                    if (!any || v > hi) hi = v;
                    any = true;
                }
                _minimum[0][b] = any ? lo : double.NaN;
                _maximum[0][b] = any ? hi : double.NaN;
                _hasGap[0][b] = hole ? (byte)1 : (byte)0;
            }
            for (int level = 1; level < levelCount; level++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int prior = _minimum[level - 1].Length;
                int count = (prior + 1) / 2;
                _minimum[level] = new double[count];
                _maximum[level] = new double[count];
                _hasGap[level] = new byte[count];
                SummaryPayloadBytes += 17L * count;
                for (int j = 0; j < count; j++)
                {
                    if ((j & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    int left = j * 2, right = left + 1;
                    double lo = _minimum[level - 1][left], hi = _maximum[level - 1][left];
                    byte hole = _hasGap[level - 1][left];
                    if (right < prior)
                    {
                        double otherLo = _minimum[level - 1][right], otherHi = _maximum[level - 1][right];
                        hole |= _hasGap[level - 1][right];
                        if (double.IsNaN(lo)) { lo = otherLo; hi = otherHi; }
                        else if (!double.IsNaN(otherLo))
                        {
                            if (otherLo < lo) lo = otherLo;
                            if (otherHi > hi) hi = otherHi;
                        }
                    }
                    _minimum[level][j] = lo;
                    _maximum[level][j] = hi;
                    _hasGap[level][j] = hole;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
        }

        /// <summary>Write up to maxBuckets exact adjacent buckets covering
        /// [startIndex,endExclusive), returning the count written. The buffer
        /// must have at least maxBuckets slots. The source is never exposed.
        /// Empty ranges return zero. Pan/zoom should reuse the same buffer.
        /// Concurrent readers may share an immutable pyramid but must use
        /// separate buffers; borrowed samples must remain unchanged.</summary>
        public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer)
        {
            if (startIndex < 0 || endExclusive < startIndex || endExclusive > _samples.Length)
                throw new ArgumentOutOfRangeException("startIndex", "Viewport must lie inside the retained samples.");
            if (maxBuckets < 1) throw new ArgumentOutOfRangeException("maxBuckets");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (buffer.Length < maxBuckets) throw new ArgumentException("Buffer must have at least maxBuckets slots.", "buffer");
            if (startIndex == endExclusive) return 0;
            long span = (long)endExclusive - startIndex;
            if (maxBuckets == 1)
            {
                buffer[0] = Aggregate(startIndex, endExclusive);
                return 1;
            }
            // A span/stride <= (maxBuckets-1) permits one partial bucket
            // at either edge while keeping the total <= maxBuckets.
            long target = span <= maxBuckets ? 1 : (span + maxBuckets - 2L) / (maxBuckets - 1L);
            long stride = 1;
            while (stride < target) stride *= 2;
            int fullLevel = 0;
            for (long width = LeafSamples; width < stride; width *= 2) fullLevel++;
            int count = 0;
            int start = startIndex;
            while (start < endExclusive)
            {
                long next = ((start / stride) + 1) * stride;
                int end = (int)Math.Min((long)endExclusive, next);
                if (stride >= LeafSamples && end - (long)start == stride && start % stride == 0)
                {
                    int slot = (int)(start / stride);
                    buffer[count] = new EnvelopeBucket { StartIndex = start, EndExclusive = end,
                        Minimum = _minimum[fullLevel][slot], Maximum = _maximum[fullLevel][slot], HasGap = _hasGap[fullLevel][slot] != 0 };
                }
                else buffer[count] = Aggregate(start, end);
                count++;
                start = end;
            }
            return count;
        }

        private EnvelopeBucket Aggregate(int startIndex, int endExclusive)
        {
            int start = startIndex, end = endExclusive;
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            bool any = false, hole = false;
            while (start < end && (start % LeafSamples) != 0) AddSample(_samples[start++], ref lo, ref hi, ref any, ref hole);
            while (end > start && (end % LeafSamples) != 0) AddSample(_samples[--end], ref lo, ref hi, ref any, ref hole);
            int first = start / LeafSamples, last = end / LeafSamples;
            while (first < last)
            {
                int level = 0;
                int width = 1;
                while (level + 1 < _minimum.Length && width <= (last - first) / 2 && (first % (width * 2)) == 0)
                {
                    width *= 2;
                    level++;
                }
                int slot = first / width;
                hole |= _hasGap[level][slot] != 0;
                double nodeLo = _minimum[level][slot];
                if (!double.IsNaN(nodeLo))
                {
                    double nodeHi = _maximum[level][slot];
                    if (!any || nodeLo < lo) lo = nodeLo;
                    if (!any || nodeHi > hi) hi = nodeHi;
                    any = true;
                }
                first += width;
            }
            return new EnvelopeBucket { StartIndex = startIndex, EndExclusive = endExclusive,
                Minimum = any ? lo : double.NaN, Maximum = any ? hi : double.NaN, HasGap = hole };
        }

        private static void AddSample(double value, ref double lo, ref double hi, ref bool any, ref bool hole)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) { hole = true; return; }
            if (!any || value < lo) lo = value;
            if (!any || value > hi) hi = value;
            any = true;
        }
    }
}
