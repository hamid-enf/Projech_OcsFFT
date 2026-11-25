// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureTraceProjection.cs
// A bounded, gap-conservative display projection for one full-rate window.
// It does not reconstruct missing time or authenticate file metadata.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>
    /// Exact-sized chart input. X uses retained-sample coordinates, not a
    /// reconstructed physical clock. NaN Y values are mandatory line breaks.
    /// The arrays belong to this result and may be consumed immediately.
    /// </summary>
    public sealed class CaptureTracePoints
    {
        public double[] X { get; internal set; }
        public double[] Y { get; internal set; }
        /// <summary>Entire coarse buckets hidden because they contain an
        /// internal declared seam or a non-finite sample.</summary>
        public int HiddenBuckets { get; internal set; }
        /// <summary>Declared seams at the start of a bucket represented by
        /// a NaN before that bucket's surviving extrema.</summary>
        public int EdgeBreakBuckets { get; internal set; }
    }

    /// <summary>
    /// Project a full-rate retained-sample window without joining either side
    /// of a declared internal seam or a non-finite source value. The consumer
    /// MUST draw NaN as a gap, retain every point, and disable later resampling
    /// that could remove a break. Mixed seam/hole buckets are suppressed in
    /// their entirety rather than inventing the location of a safe line.
    /// This is an extrema preview, not an analysis buffer or a raw waveform.
    /// Arrays and seam indices must remain unchanged during the call.
    /// </summary>
    public static class CaptureTraceProjection
    {
        // Four points per bucket, two exact-size double arrays: at most
        // 256 KiB of array payload, excluding headers and the chart's copy.
        public const int MaxBuckets = 4096;
        public const int PointsPerBucket = 4;

        public static bool ContainsNonFinite(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            for (int i = 0; i < samples.Length; i++)
                if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i])) return true;
            return false;
        }

        /// <summary>
        /// Map a distinct, strictly increasing set of full-array seam indices
        /// to the interior of a slice. A seam at either edge has no two
        /// samples on both sides in the slice and is not returned. Invalid
        /// input is refused rather than silently dropping an ambiguous seam.
        /// </summary>
        public static int[] SliceSeams(int[] seams, int sampleCount, int start, int length)
        {
            if (sampleCount < 0) throw new ArgumentOutOfRangeException("sampleCount");
            if (start < 0 || start > sampleCount) throw new ArgumentOutOfRangeException("start");
            if (length < 0 || length > sampleCount - start) throw new ArgumentOutOfRangeException("length");
            if (seams == null || seams.Length == 0) return new int[0];
            int previous = 0, count = 0;
            int end = start + length;
            for (int i = 0; i < seams.Length; i++)
            {
                int seam = seams[i];
                if (seam <= previous || seam >= sampleCount)
                    throw new ArgumentException("Seam indices must be distinct, ordered and internal to the source.", "seams");
                if (seam > start && seam < end) count++;
                previous = seam;
            }
            var result = new int[count];
            int w = 0;
            for (int i = 0; i < seams.Length; i++)
                if (seams[i] > start && seams[i] < end) result[w++] = seams[i] - start;
            return result;
        }

        /// <summary>
        /// At most four points per bucket, with true retained-sample X for
        /// its endpoints and extrema. For an edge seam the first point is
        /// NaN; for an internal seam or any non-finite value all four are
        /// NaN, intentionally hiding that bucket. Empty input yields no points.
        /// No approximation of the duration of a gap is made.
        /// </summary>
        public static CaptureTracePoints Create(double[] samples, int[] seams,
            double sampleRateHz, double t0Seconds, int maxBuckets)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            if (maxBuckets < 1 || maxBuckets > MaxBuckets) throw new ArgumentOutOfRangeException("maxBuckets");
            int previous = 0;
            if (seams != null)
            {
                for (int i = 0; i < seams.Length; i++)
                {
                    int seam = seams[i];
                    if (seam <= previous || seam >= samples.Length)
                        throw new ArgumentException("Seam indices must be distinct, ordered and internal to the window.", "seams");
                    previous = seam;
                }
            }
            if (samples.Length == 0)
                return new CaptureTracePoints { X = new double[0], Y = new double[0] };
            double lastTime = t0Seconds + (samples.Length - 1) / sampleRateHz;
            if (double.IsNaN(lastTime) || double.IsInfinity(lastTime))
                throw new ArgumentException("The retained-sample time axis is not finite.", "sampleRateHz");

            int stride = (int)(((long)samples.Length + maxBuckets - 1) / maxBuckets);
            int buckets = (int)(((long)samples.Length + stride - 1) / stride);
            var x = new double[buckets * PointsPerBucket];
            var y = new double[buckets * PointsPerBucket];
            int seamAt = 0, hidden = 0, edges = 0;
            for (int b = 0; b < buckets; b++)
            {
                int first = b * stride;
                int last = (int)Math.Min((long)samples.Length, (long)first + stride) - 1;
                bool edge = false, inside = false, nonFinite = false;
                while (seams != null && seamAt < seams.Length && seams[seamAt] <= last)
                {
                    if (seams[seamAt] == first) edge = true;
                    else if (seams[seamAt] > first) inside = true;
                    seamAt++;
                }
                int minAt = first, maxAt = first;
                double min = double.PositiveInfinity, max = double.NegativeInfinity;
                bool any = false;
                for (int i = first; i <= last; i++)
                {
                    double v = samples[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { nonFinite = true; continue; }
                    if (!any || v < min) { min = v; minAt = i; }
                    if (!any || v > max) { max = v; maxAt = i; }
                    any = true;
                }
                int w = b * PointsPerBucket;
                if (inside || nonFinite || !any)
                {
                    // There may be several unknown breaks in this bucket.
                    // Retain their existence, not a falsely connected trace.
                    x[w] = x[w + 1] = t0Seconds + first / sampleRateHz;
                    x[w + 2] = x[w + 3] = t0Seconds + last / sampleRateHz;
                    y[w] = y[w + 1] = y[w + 2] = y[w + 3] = double.NaN;
                    hidden++;
                    continue;
                }
                int a = Math.Min(minAt, maxAt), z = Math.Max(minAt, maxAt);
                x[w] = t0Seconds + first / sampleRateHz;
                y[w] = edge ? double.NaN : samples[first];
                x[w + 1] = t0Seconds + a / sampleRateHz; y[w + 1] = samples[a];
                x[w + 2] = t0Seconds + z / sampleRateHz; y[w + 2] = samples[z];
                x[w + 3] = t0Seconds + last / sampleRateHz; y[w + 3] = samples[last];
                if (edge) edges++;
            }
            return new CaptureTracePoints { X = x, Y = y, HiddenBuckets = hidden, EdgeBreakBuckets = edges };
        }
    }
}
