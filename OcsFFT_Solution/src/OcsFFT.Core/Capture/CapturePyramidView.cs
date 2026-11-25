// =====================================================================
// ENF OcsFFT — Core / Capture / CapturePyramidView.cs
// An owned, budgeted capture snapshot and a conservative viewport projector.
// This is not a renderer, physical-continuity proof or a file verifier.
// =====================================================================
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>
    /// An opt-in, immutable-by-ownership display index for one retained
    /// analog capture. Samples and declared seam indices are copied; callers
    /// must keep both stable during the build. A complete ledger is required,
    /// but its absence or emptiness is not evidence of physical continuity.
    /// Only the typed Gaps fields are inspected; raw SourceParams are not
    /// parsed here. It does not verify a payload, authenticate a header or infer lost time.
    /// This Core type has no acquisition, WPF or SciChart dependency; a
    /// consumer may opt in to its display-only projection.
    /// </summary>
    public sealed class CapturePyramidView
    {
        private readonly EnvelopePyramid _index;
        private readonly int[] _seams;

        private CapturePyramidView(EnvelopePyramid index, int[] seams, long payloadBytes, bool interrupted)
        {
            _index = index;
            _seams = seams;
            AdditionalPayloadBytes = payloadBytes;
            Interrupted = interrupted;
        }

        public int SampleCount { get { return _index.SampleCount; } }
        /// <summary>Whether the input was marked as an interrupted prefix;
        /// consumers must preserve this warning. False is not proof of completeness.</summary>
        public bool Interrupted { get; private set; }
        /// <summary>Element payload for the owned source copy, summaries and
        /// seam indices only. Array headers, original input, output/scratch,
        /// runtime overhead and other owners/builds are excluded.</summary>
        public long AdditionalPayloadBytes { get; private set; }

        /// <summary>Build a private snapshot only when its estimated element
        /// payload fits the caller's budget. The caller must hold the input
        /// samples, ledger and metadata stable throughout the build. A
        /// budget is not a guarantee of total or peak process memory.</summary>
        public static CapturePyramidView BuildOwned(CaptureData capture, long maxAdditionalPayloadBytes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (capture.Samples == null) throw new ArgumentException("A retained sample array is required.", "capture");
            if (maxAdditionalPayloadBytes < 0) throw new ArgumentOutOfRangeException("maxAdditionalPayloadBytes");
            cancellationToken.ThrowIfCancellationRequested();
            double[] samples = capture.Samples;
            CaptureGap[] gaps = capture.Gaps;
            long expectedMissing = capture.GapsTotalMissing;
            if (samples.LongLength > CaptureFile.MaxSamples)
                throw new ArgumentOutOfRangeException("capture", "Capture exceeds the supported retained sample count.");
            if (capture.Recovered) throw new InvalidDataException("Recovered samples are checksum-unverified.");
            if (capture.GapsTruncated) throw new InvalidDataException("The capture's gap ledger is truncated.");
            int seamCount = CountSeams(gaps, samples.Length, expectedMissing, cancellationToken);
            long seamBytes = 4L * seamCount;
            long payload = checked(EnvelopePyramid.EstimateSnapshotPayloadBytes(samples.Length) + seamBytes);
            if (payload > maxAdditionalPayloadBytes)
                throw new InvalidOperationException("The capture snapshot, summaries and seams exceed the additional payload budget.");

            // No copy or summary allocation occurs before the combined
            // admission test. Duplicated and file-edge entries consume no
            // seam storage; no lost duration is synthesized.
            var seams = new int[seamCount];
            int written = 0; long previous = -1;
            if (gaps != null)
            {
                for (int i = 0; i < gaps.Length; i++)
                {
                    if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    long index = gaps[i].Index;
                    if (index > 0 && index < samples.Length && index != previous)
                        seams[written++] = (int)index;
                    previous = index;
                }
            }
            if (written != seamCount) throw new InvalidDataException("The gap ledger changed while building the snapshot.");
            EnvelopePyramid indexSnapshot = EnvelopePyramid.BuildSnapshotBounded(samples,
                maxAdditionalPayloadBytes - seamBytes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new CapturePyramidView(indexSnapshot, seams, payload, capture.Interrupted);
        }

        private static int CountSeams(CaptureGap[] gaps, int sampleCount, long expectedMissing,
            CancellationToken cancellationToken)
        {
            if (expectedMissing < 0) throw new InvalidDataException("The gap total must not be negative.");
            long previous = -1, total = 0; int count = 0;
            if (gaps != null)
            {
                for (int i = 0; i < gaps.Length; i++)
                {
                    if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    CaptureGap gap = gaps[i];
                    if (gap == null || gap.Index < 0 || gap.Index > sampleCount
                        || gap.Index < previous || gap.Missing <= 0)
                        throw new InvalidDataException("Capture gaps must be ordered, in range and have positive loss.");
                    if (gap.Missing > long.MaxValue - total)
                        throw new InvalidDataException("The gap total overflows Int64.");
                    total += gap.Missing;
                    if (gap.Index > 0 && gap.Index < sampleCount && gap.Index != previous) count++;
                    previous = gap.Index;
                }
            }
            if (total != expectedMissing) throw new InvalidDataException("The complete gap ledger disagrees with its total.");
            cancellationToken.ThrowIfCancellationRequested();
            return count;
        }

        /// <summary>Compare this snapshot's seams inside a retained-file
        /// window with a freshly validated, distinct, window-relative list.
        /// Window-edge entries do not separate two samples in the window.
        /// This compares seam positions only: it neither validates the source
        /// ledger nor detects sample or metadata mutation. Callers must first
        /// validate the full current ledger and keep the input stable.</summary>
        public bool MatchesWindowSeams(int startIndex, int length, int[] relativeSeams,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (startIndex < 0 || startIndex > SampleCount) throw new ArgumentOutOfRangeException("startIndex");
            if (length < 0 || length > SampleCount - startIndex) throw new ArgumentOutOfRangeException("length");
            if (relativeSeams == null) throw new ArgumentNullException("relativeSeams");
            cancellationToken.ThrowIfCancellationRequested();
            int end = startIndex + length, next = FirstSeamAfter(startIndex), previous = 0;
            bool equal = true;
            for (int i = 0; i < relativeSeams.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                int seam = relativeSeams[i];
                if (seam <= previous || seam >= length)
                    throw new ArgumentException("Window seams must be distinct, increasing and strictly interior.", "relativeSeams");
                if (next >= _seams.Length || _seams[next] >= end || _seams[next] != startIndex + seam)
                    equal = false;
                else next++;
                previous = seam;
            }
            cancellationToken.ThrowIfCancellationRequested();
            return equal && (next >= _seams.Length || _seams[next] >= end);
        }

        /// <summary>Reserve four chart points for every requested bucket.
        /// pointCap is an explicit positive cap, not a total memory budget.</summary>
        public static int LimitBucketsForPoints(int requested, int pointCap)
        {
            if (requested < 1) throw new ArgumentOutOfRangeException("requested");
            if (pointCap < CaptureTraceProjection.PointsPerBucket)
                throw new ArgumentOutOfRangeException("pointCap");
            return Math.Min(Math.Min(requested, CaptureTraceProjection.MaxBuckets),
                pointCap / CaptureTraceProjection.PointsPerBucket);
        }

        /// <summary>Project [startIndex,endExclusive) into caller-owned
        /// buffers. X is the retained-sample axis relative to startIndex with
        /// t0Seconds at its first sample. Y is (sample-offset)/scale. Each
        /// clean bucket contributes first, first-occurring extrema in their
        /// actual order, and last. Internal seams, source non-finites or
        /// transform overflows hide the whole bucket as NaNs; an edge seam
        /// breaks its first point. The consumer must draw NaNs as gaps and
        /// must not refold or resample away breaks. The method returns the
        /// number of points, not buckets. On failure or cancellation, buffers
        /// may be partially overwritten and must not be published. On an
        /// exception, hidden/edge counts remain zero. Concurrent readers must
        /// provide independent buffers.</summary>
        public int FillTrace(int startIndex, int endExclusive, int maxBuckets,
            double sampleRateHz, double t0Seconds, double offset, double scale,
            EnvelopeBucket[] bucketBuffer, double[] x, double[] y,
            out int hiddenBuckets, out int edgeBreakBuckets,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTraceControlled(startIndex, endExclusive, maxBuckets, sampleRateHz, t0Seconds,
                offset, scale, bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets,
                cancellationToken, null, null);
        }

        // Deterministic self-test barriers after real bucket computations and
        // projection writes. The public method uses this engine without hooks.
        internal int FillTraceControlled(int startIndex, int endExclusive, int maxBuckets,
            double sampleRateHz, double t0Seconds, double offset, double scale,
            EnvelopeBucket[] bucketBuffer, double[] x, double[] y,
            out int hiddenBuckets, out int edgeBreakBuckets, CancellationToken cancellationToken,
            Action<int> bucketFilled, Action<int> projected)
        {
            hiddenBuckets = 0; edgeBreakBuckets = 0;
            if (startIndex < 0 || endExclusive < startIndex || endExclusive > _index.SampleCount)
                throw new ArgumentOutOfRangeException("startIndex");
            if (maxBuckets < 1 || maxBuckets > CaptureTraceProjection.MaxBuckets)
                throw new ArgumentOutOfRangeException("maxBuckets");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            if (double.IsNaN(offset) || double.IsInfinity(offset)) throw new ArgumentOutOfRangeException("offset");
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
                throw new ArgumentOutOfRangeException("scale");
            if (bucketBuffer == null) throw new ArgumentNullException("bucketBuffer");
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (object.ReferenceEquals(x, y)) throw new ArgumentException("X and Y must be independent buffers.");
            int pointCapacity = maxBuckets * CaptureTraceProjection.PointsPerBucket;
            if (bucketBuffer.Length < maxBuckets || x.Length < pointCapacity || y.Length < pointCapacity)
                throw new ArgumentException("The caller buffers do not hold the requested bucket/point budget.");
            if (endExclusive > startIndex)
            {
                double lastTime = t0Seconds + (endExclusive - startIndex - 1) / sampleRateHz;
                if (double.IsNaN(lastTime) || double.IsInfinity(lastTime))
                    throw new ArgumentException("The retained-sample time axis is not finite.", "sampleRateHz");
            }
            cancellationToken.ThrowIfCancellationRequested();
            int buckets = _index.FillBucketsControlled(startIndex, endExclusive, maxBuckets, bucketBuffer,
                cancellationToken, bucketFilled);
            int seamAt = FirstSeamAfter(startIndex), written = 0, hidden = 0, edgeBreaks = 0;
            for (int b = 0; b < buckets; b++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnvelopeBucket item = bucketBuffer[b];
                bool edge = false, inside = false;
                if (seamAt < _seams.Length && _seams[seamAt] == item.StartIndex)
                { edge = true; seamAt++; }
                if (seamAt < _seams.Length && _seams[seamAt] < item.EndExclusive)
                {
                    inside = true;
                    // Once a bucket is hidden, the exact number of internal
                    // seams cannot make it safer. Skip to the next boundary
                    // with a binary search, retaining any seam at that edge.
                    seamAt = FirstSeamAtOrAfter(item.EndExclusive, seamAt);
                }
                int first = item.StartIndex, last = item.EndExclusive - 1;
                bool hide = inside || item.HasGap || double.IsNaN(item.Minimum) || double.IsNaN(item.Maximum);
                int a = first, z = first;
                double y0 = double.NaN, y1 = double.NaN, y2 = double.NaN, y3 = double.NaN;
                if (!hide)
                {
                    int minAt = _index.FindFirstExtremum(first, item.EndExclusive, item.Minimum, true);
                    int maxAt = _index.FindFirstExtremum(first, item.EndExclusive, item.Maximum, false);
                    a = Math.Min(minAt, maxAt); z = Math.Max(minAt, maxAt);
                    y0 = (_index.SampleAt(first) - offset) / scale;
                    y1 = (_index.SampleAt(a) - offset) / scale;
                    y2 = (_index.SampleAt(z) - offset) / scale;
                    y3 = (_index.SampleAt(last) - offset) / scale;
                    hide = !Finite(y0) || !Finite(y1) || !Finite(y2) || !Finite(y3);
                }
                double x0 = t0Seconds + (first - startIndex) / sampleRateHz;
                double x3 = t0Seconds + (last - startIndex) / sampleRateHz;
                if (hide)
                {
                    x[written] = x[written + 1] = x0;
                    x[written + 2] = x[written + 3] = x3;
                    y[written] = y[written + 1] = y[written + 2] = y[written + 3] = double.NaN;
                    hidden++;
                }
                else
                {
                    x[written] = x0; y[written] = edge ? double.NaN : y0;
                    x[written + 1] = t0Seconds + (a - startIndex) / sampleRateHz; y[written + 1] = y1;
                    x[written + 2] = t0Seconds + (z - startIndex) / sampleRateHz; y[written + 2] = y2;
                    x[written + 3] = x3; y[written + 3] = y3;
                    if (edge) edgeBreaks++;
                }
                written += CaptureTraceProjection.PointsPerBucket;
                if (projected != null) projected(b + 1);
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Counts are committed only with a complete, publishable result.
            hiddenBuckets = hidden; edgeBreakBuckets = edgeBreaks;
            return written;
        }

        private int FirstSeamAfter(int index)
        {
            int low = 0, high = _seams.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (_seams[middle] <= index) low = middle + 1; else high = middle;
            }
            return low;
        }

        private int FirstSeamAtOrAfter(int index, int low)
        {
            int high = _seams.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (_seams[middle] < index) low = middle + 1; else high = middle;
            }
            return low;
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
