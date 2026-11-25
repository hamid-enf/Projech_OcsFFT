// =====================================================================
// ENF OcsFFT — Core / Signals / EresFilter.cs
// ---------------------------------------------------------------------
// Offline, non-overlapping block averaging. Known discontinuities split
// runs; only complete blocks are emitted. Input indices are retained-
// sample indices, not reconstructed wall time across missing samples.
// =====================================================================
using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One input run that produced at least one complete block.
    /// OutputStart and OutputCount address EresResult.Values. SourceRun is
    /// one-based and includes input runs that were too short to produce a
    /// value. InputEndExclusive includes this run's discarded tail.</summary>
    public struct EresRun
    {
        public int SourceRun { get; internal set; }
        public int InputStart { get; internal set; }
        public int InputEndExclusive { get; internal set; }
        public int OutputStart { get; internal set; }
        public int OutputCount { get; internal set; }
        public int DiscardedTailSamples { get; internal set; }
    }

    /// <summary>Block means and their input-run mapping. This is a derived
    /// waveform, not measured ENOB and not a uniformly timed trace across
    /// discontinuities. The caller must not mutate the input while filtering
    /// or modify these result arrays while another consumer uses them.</summary>
    public sealed class EresResult
    {
        public double[] Values { get; internal set; }
        public EresRun[] Runs { get; internal set; }
        public int InputSamples { get; internal set; }
        public int InputRuns { get; internal set; }
        public int RunsTooShort { get; internal set; }
        public int DiscardedTailSamples { get; internal set; }
        public int Factor { get; internal set; }
        public double InputSampleRateHz { get; internal set; }
        public double OutputSampleRateHz { get; internal set; }
        internal double[] SourceSamples;
        internal int[] SourceBoundaries;

        /// <summary>For equal-variance independent noise only. This is an
        /// ideal noise-reduction equivalent, not a measured ADC bit count.</summary>
        public double IdealNoiseBits { get { return 0.5 * Math.Log(Factor, 2.0); } }
        public double IdealNoiseStandardDeviationRatio { get { return 1.0 / Math.Sqrt(Factor); } }
        public double GroupDelayInputSamples { get { return (Factor - 1) / 2.0; } }

        /// <summary>Magnitude of the boxcar at fs_out/2, before sampling
        /// aliases are added. It is NOT a stopband attenuation guarantee.</summary>
        public double OutputNyquistMagnitude
        {
            get { return 1.0 / (Factor * Math.Sin(Math.PI / (2.0 * Factor))); }
        }
    }

    public static class EresFilter
    {
        /// <summary>Average non-overlapping factors 2, 4, 8, 16, 32 or 64.
        /// These correspond to +0.5 .. +3 ideal noise-equivalent bits.
        /// Boundaries must be strictly increasing indices in [1, length).
        /// Blocks restart after each boundary; each run's incomplete tail is
        /// discarded, not padded or joined to the next run. Only samples in
        /// complete blocks are inspected for finiteness. fs_out = fs_in/K;
        /// each output is located at the centre of its input block. The
        /// caller is responsible for source provenance and for naming every
        /// known discontinuity; an empty boundary list proves no continuity.
        /// The inputs are borrowed and must remain stable until return.</summary>
        public static EresResult Apply(double[] samples, double sampleRateHz, int factor,
            int[] boundaries, CancellationToken cancellationToken)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length == 0) throw new ArgumentException("At least one input sample is required.", "samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz", "The input sample rate must be positive and finite.");
            if (factor < 2 || factor > 64 || (factor & (factor - 1)) != 0)
                throw new ArgumentOutOfRangeException("factor", "The factor must be 2, 4, 8, 16, 32 or 64.");
            double outputRate = sampleRateHz / factor;
            if (outputRate <= 0.0 || outputRate / 2.0 <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz", "The output sample rate or Nyquist frequency is not representable.");
            cancellationToken.ThrowIfCancellationRequested();

            int seamCount = boundaries == null ? 0 : boundaries.Length;
            int previous = 0;
            for (int i = 0; i < seamCount; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                int seam = boundaries[i];
                if (seam <= previous || seam >= samples.Length)
                    throw new ArgumentException("Boundaries must be strictly increasing indices in [1, sample count).", "boundaries");
                previous = seam;
            }

            int valuesCount = 0, usedRuns = 0, shortRuns = 0, discarded = 0;
            int start = 0;
            for (int r = 0; r <= seamCount; r++)
            {
                if ((r & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                int end = r < seamCount ? boundaries[r] : samples.Length;
                int length = end - start;
                int complete = length / factor;
                valuesCount += complete;
                discarded += length - complete * factor;
                if (complete == 0) shortRuns++; else usedRuns++;
                start = end;
            }

            var values = new double[valuesCount];
            var runs = new EresRun[usedRuns];
            int valueAt = 0, runAt = 0;
            start = 0;
            for (int r = 0; r <= seamCount; r++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int end = r < seamCount ? boundaries[r] : samples.Length;
                int complete = (end - start) / factor;
                if (complete > 0)
                {
                    runs[runAt++] = new EresRun
                    {
                        SourceRun = r + 1,
                        InputStart = start,
                        InputEndExclusive = end,
                        OutputStart = valueAt,
                        OutputCount = complete,
                        DiscardedTailSamples = end - start - complete * factor
                    };
                    for (int block = 0; block < complete; block++)
                    {
                        if ((block & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                        int first = start + block * factor;
                        double sum = 0.0, compensation = 0.0;
                        for (int j = 0; j < factor; j++)
                        {
                            double x = samples[first + j];
                            if (double.IsNaN(x) || double.IsInfinity(x))
                                throw new ArgumentException("A complete block contains a non-finite input sample.", "samples");
                            // Scale before adding to avoid overflowing an
                            // otherwise representable mean. Compensated
                            // summation reduces cancellation error.
                            double term = x / factor - compensation;
                            double next = sum + term;
                            compensation = (next - sum) - term;
                            sum = next;
                        }
                        if (double.IsNaN(sum) || double.IsInfinity(sum))
                            throw new ArgumentException("The block mean is outside the numeric range.", "samples");
                        values[valueAt++] = sum;
                    }
                }
                start = end;
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new EresResult
            {
                Values = values,
                Runs = runs,
                InputSamples = samples.Length,
                InputRuns = seamCount + 1,
                RunsTooShort = shortRuns,
                DiscardedTailSamples = discarded,
                Factor = factor,
                InputSampleRateHz = sampleRateHz,
                OutputSampleRateHz = outputRate,
                SourceSamples = samples,
                SourceBoundaries = boundaries
            };
        }
    }
}
