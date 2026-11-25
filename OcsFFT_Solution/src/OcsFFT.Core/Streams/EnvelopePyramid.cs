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

        /// <summary>Exact summary-array element payload for this length;
        /// excludes array/object headers, source and temporary/query buffers.</summary>
        public static long EstimateSummaryPayloadBytes(int sampleCount)
        {
            if (sampleCount < 0) throw new ArgumentOutOfRangeException("sampleCount");
            long blocks = ((long)sampleCount + LeafSamples - 1) / LeafSamples;
            long nodes = 0;
            for (long n = blocks; n > 0; n = n == 1 ? 0 : (n + 1) / 2) nodes += n;
            return checked(nodes * 17L);
        }

        /// <summary>Summary elements plus the owned double-array elements.
        /// This is an admission budget for payload, not a total RAM bound.</summary>
        public static long EstimateSnapshotPayloadBytes(int sampleCount)
        {
            return checked(EstimateSummaryPayloadBytes(sampleCount) + sampleCount * 8L);
        }

        /// <summary>Copy the caller's samples before indexing. The caller must keep its
        /// array stable during the copy; later edits cannot invalidate this index.
        /// Copying is cooperatively cancellable between bounded chunks.</summary>
        public static EnvelopePyramid BuildSnapshot(double[] samples, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (samples == null) throw new ArgumentNullException("samples");
            cancellationToken.ThrowIfCancellationRequested();
            return new EnvelopePyramid(CopySnapshot(samples, cancellationToken, null), true, cancellationToken);
        }

        /// <summary>Refuse an owned build before allocating the snapshot or
        /// summary arrays if their element payload exceeds maxPayloadBytes.
        /// This excludes headers, the caller's source, other allocations and
        /// concurrent builds; it is not an OutOfMemory or peak-RAM guarantee.</summary>
        public static EnvelopePyramid BuildSnapshotBounded(double[] samples, long maxPayloadBytes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (maxPayloadBytes < 0) throw new ArgumentOutOfRangeException("maxPayloadBytes");
            cancellationToken.ThrowIfCancellationRequested();
            if (EstimateSnapshotPayloadBytes(samples.Length) > maxPayloadBytes)
                throw new InvalidOperationException("The snapshot and summaries exceed the additional payload budget.");
            return new EnvelopePyramid(CopySnapshot(samples, cancellationToken, null), true, cancellationToken);
        }

        // The callback is internal and used by self-tests to cancel at an
        // actual chunk boundary; public builders do not provide a callback.
        internal static double[] CopySnapshot(double[] samples, CancellationToken cancellationToken, Action<int> chunkCopied)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            cancellationToken.ThrowIfCancellationRequested();
            var copy = new double[samples.Length];
            int offset = 0;
            while (offset < samples.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(65536, samples.Length - offset);
                Array.Copy(samples, offset, copy, offset, count);
                offset += count;
                if (chunkCopied != null) chunkCopied(offset);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return copy;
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

        /// <summary>Borrow unchanged samples, but refuse before allocating
        /// summaries above the stated element-payload budget. The caller is
        /// responsible for their immutable lifetime and all other memory.</summary>
        public static EnvelopePyramid BuildBorrowedBounded(double[] samples, long maxPayloadBytes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (maxPayloadBytes < 0) throw new ArgumentOutOfRangeException("maxPayloadBytes");
            cancellationToken.ThrowIfCancellationRequested();
            if (EstimateSummaryPayloadBytes(samples.Length) > maxPayloadBytes)
                throw new InvalidOperationException("The summaries exceed the additional payload budget.");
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
            return FillBuckets(startIndex, endExclusive, maxBuckets, buffer, CancellationToken.None);
        }

        /// <summary>As FillBuckets, with cooperative cancellation before and
        /// between bounded bucket computations. On cancellation the caller's
        /// buffer may contain a partial result and must not be published.</summary>
        public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer,
            CancellationToken cancellationToken)
        {
            return FillBucketsControlled(startIndex, endExclusive, maxBuckets, buffer, cancellationToken, null);
        }

        // Only self-tests inject a callback after an actual bucket is stored.
        // The public paths have no callback and use this same engine.
        internal int FillBucketsControlled(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer,
            CancellationToken cancellationToken, Action<int> bucketFilled)
        {
            if (startIndex < 0 || endExclusive < startIndex || endExclusive > _samples.Length)
                throw new ArgumentOutOfRangeException("startIndex", "Viewport must lie inside the retained samples.");
            if (maxBuckets < 1) throw new ArgumentOutOfRangeException("maxBuckets");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (buffer.Length < maxBuckets) throw new ArgumentException("Buffer must have at least maxBuckets slots.", "buffer");
            cancellationToken.ThrowIfCancellationRequested();
            if (startIndex == endExclusive) return 0;
            long span = (long)endExclusive - startIndex;
            if (maxBuckets == 1)
            {
                EnvelopeBucket single = Aggregate(startIndex, endExclusive);
                cancellationToken.ThrowIfCancellationRequested();
                buffer[0] = single;
                if (bucketFilled != null) bucketFilled(1);
                cancellationToken.ThrowIfCancellationRequested();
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
                cancellationToken.ThrowIfCancellationRequested();
                long next = ((start / stride) + 1) * stride;
                int end = (int)Math.Min((long)endExclusive, next);
                EnvelopeBucket item;
                if (stride >= LeafSamples && end - (long)start == stride && start % stride == 0)
                {
                    int slot = (int)(start / stride);
                    item = new EnvelopeBucket { StartIndex = start, EndExclusive = end,
                        Minimum = _minimum[fullLevel][slot], Maximum = _maximum[fullLevel][slot], HasGap = _hasGap[fullLevel][slot] != 0 };
                }
                else item = Aggregate(start, end);
                cancellationToken.ThrowIfCancellationRequested();
                buffer[count] = item;
                count++;
                if (bucketFilled != null) bucketFilled(count);
                start = end;
            }
            cancellationToken.ThrowIfCancellationRequested();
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

        // Recover the first real occurrence of an extremum in a clipped
        // bucket without storing two indices at every summary node. Aligned
        // nodes whose extrema cannot equal the target are skipped; qualifying
        // nodes descend left-first, with at most one small leaf scanned.
        internal int FindFirstExtremum(int startIndex, int endExclusive, double target, bool minimum)
        {
            if (startIndex < 0 || endExclusive <= startIndex || endExclusive > _samples.Length
                || double.IsNaN(target) || double.IsInfinity(target))
                throw new ArgumentOutOfRangeException("startIndex");
            int start = startIndex;
            while (start < endExclusive && start % LeafSamples != 0)
            {
                if (_samples[start] == target) return start;
                start++;
            }
            int first = start / LeafSamples, last = endExclusive / LeafSamples;
            double[][] summaries = minimum ? _minimum : _maximum;
            while (first < last)
            {
                int level = 0, width = 1;
                while (level + 1 < summaries.Length && width <= (last - first) / 2
                    && first % (width * 2) == 0)
                {
                    width *= 2;
                    level++;
                }
                int slot = first / width;
                if (summaries[level][slot] == target)
                {
                    while (level > 0)
                    {
                        int left = slot * 2;
                        int childLevel = level - 1;
                        if (summaries[childLevel][left] == target) slot = left;
                        else if (left + 1 < summaries[childLevel].Length
                            && summaries[childLevel][left + 1] == target) slot = left + 1;
                        else throw new InvalidOperationException("The pyramid's borrowed samples or summaries changed.");
                        level = childLevel;
                    }
                    int leaf = slot * LeafSamples;
                    int leafEnd = (int)Math.Min((long)endExclusive, (long)leaf + LeafSamples);
                    for (int i = leaf; i < leafEnd; i++)
                        if (_samples[i] == target) return i;
                    throw new InvalidOperationException("The pyramid's borrowed samples or summaries changed.");
                }
                first += width;
            }
            int tail = Math.Max(start, last * LeafSamples);
            for (int i = tail; i < endExclusive; i++)
                if (_samples[i] == target) return i;
            throw new InvalidOperationException("The pyramid's borrowed samples or summaries changed.");
        }

        internal double SampleAt(int index)
        {
            return _samples[index];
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
