// =====================================================================
// ENF OcsFFT — bounded, cancellable profiler chart preparation.
// The envelope is display-only; it is not a substitute for raw analysis.
// =====================================================================
using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>Prepared values for the chart's existing static envelope.
    /// The array belongs to this result and must not be changed before it is
    /// consumed. The original samples must stay unchanged during preparation.</summary>
    public sealed class PowerProfileTrace
    {
        public double[] Values { get; private set; }
        public int SourceCount { get; private set; }
        public int Stride { get; private set; }

        internal PowerProfileTrace(double[] values, int sourceCount, int stride)
        {
            Values = values;
            SourceCount = sourceCount;
            Stride = stride;
        }
    }

    public static class PowerProfileTraceBuilder
    {
        // At most 40,000 doubles (320,000 bytes of array payload), excluding
        // object headers, the original capture and the chart's own arrays.
        public const int MaxBuckets = 20000;

        public static PowerProfileTrace Prepare(double[] samples, int maxBuckets)
        {
            return Prepare(samples, maxBuckets, CancellationToken.None);
        }

        /// <summary>Prepare values for NativeFftChart's uniform or envelope mode:
        /// one point per sample for stride one, otherwise min then max for
        /// every bucket. It retains spikes but does not locate extrema within
        /// a bucket. Cancellation is cooperative; no partial array is returned.
        /// It does not prove the absence of unreported capture gaps.</summary>
        public static PowerProfileTrace Prepare(double[] samples, int maxBuckets,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (samples == null || samples.Length == 0)
                throw new ArgumentException("The current capture is empty.", "samples");
            if (maxBuckets < 1 || maxBuckets > MaxBuckets)
                throw new ArgumentOutOfRangeException("maxBuckets");
            int stride = (int)(((long)samples.Length + maxBuckets - 1) / maxBuckets);
            int buckets = (int)(((long)samples.Length + stride - 1) / stride);
            var values = new double[stride == 1 ? buckets : checked(buckets * 2)];
            if (stride == 1)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    double value = samples[i];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                        throw new ArgumentException("The trace contains a non-finite sample.", "samples");
                    values[i] = value;
                }
            }
            else
            {
                for (int bucket = 0; bucket < buckets; bucket++)
                {
                    int start = bucket * stride;
                    int end = (int)Math.Min((long)start + stride, samples.Length);
                    double lo = samples[start], hi = lo;
                    for (int i = start; i < end; i++)
                    {
                        if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                        double value = samples[i];
                        if (double.IsNaN(value) || double.IsInfinity(value))
                            throw new ArgumentException("The trace contains a non-finite sample.", "samples");
                        if (value < lo) lo = value;
                        if (value > hi) hi = value;
                    }
                    values[bucket * 2] = lo;
                    values[bucket * 2 + 1] = hi;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new PowerProfileTrace(values, samples.Length, stride);
        }
    }
}
