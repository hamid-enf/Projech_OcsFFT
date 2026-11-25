// =====================================================================
// ENF OcsFFT — Core / Signals / MaskLibrary.cs
// ---------------------------------------------------------------------
// R194 (batch 4 of the scan harvest, gap A10): THE MASK LIBRARY + THE
// RUN STATISTICS. The scan's finding: Keysight ships automatic mask
// creation from an input standard with sigma-quality statistics and
// run-until; PicoScope standard and custom masks. We had custom
// segments + episode/verdict counters + actions (the scan itself calls
// our responses better than most) — but no library and no sigma-style
// metric.
//
// HONEST SCOPE (documented divergence): Keysight's industry masks are
// serial-standard eye templates; our library is the PARAMETRIC wave-
// shape kind — "automatic mask creation using input standard", re-read
// as from-shape generation: a reference SINE/TRIANGLE/SQUARE, a
// tolerance fraction of the amplitude, and segments-per-period. The
// evaluation stays the R119 WaveformMask engine's (unchanged).
//
// THE CONTRACT (the twin of mirror_r194.py's M pins):
//   * sine/triangle: each slice's bounds are the TRUE min/max of the
//     reference over the slice (the ANALYTIC extrema — a sampled peak
//     may fall between samples) ± tolerance·amplitude;
//   * square: the LEVEL zones are judged (level ± tolerance), the EDGE
//     zones are GAPS — never judged, counted (the industry's edge
//     exclusion; the engine's gap semantics do exactly this);
//   * MaskRunStats.FromVerdicts(N, fails): rate, the binomial sigma
//     sqrt(p(1-p)/N), the 3-sigma upper bound; ZERO fails in N reads
//     the approximate 95% RULE OF THREE — min(1, 3/N), never a lying 0.
//
// Refusals (ArgumentException, the messages exact — mirror_r194 M4):
//   "The sample rate must be positive."
//   "The mask frequency must sit below the Nyquist rate."
//   "The mask needs at least one cycle."
//   "The mask amplitude must be positive."
//   "The mask tolerance must not be negative."
//   "The mask needs at least 4 segments per period."
//   "The edge exclusion must be a fraction of the period strictly
//   between 0 and 0.25."
//   "The run needs at least one window."
//   "The fail count must sit between 0 and the window count."
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The parametric waveform-mask library: a reference
    /// shape plus a tolerance, emitted as WaveformMask segments (the
    /// R119 engine evaluates them unchanged).</summary>
    public static class MaskLibrary
    {
        // Masks are edited and rendered on the UI thread. Bound both the
        // generated text and its chart geometry before allocating/looping.
        public const int MaxGeneratedSegments = 4096;

        private static void ValidateSegmentBudget(int cycles, int perCycle)
        {
            if ((long)cycles * perCycle > MaxGeneratedSegments)
                throw new ArgumentException("The mask exceeds the 4096-segment generation limit.");
        }

        /// <summary>The piecewise envelope of a reference sine — each
        /// slice's bounds are the TRUE extrema of the sine over the
        /// slice (the analytic peaks, never a sampled miss) plus the
        /// tolerance fraction of the amplitude.</summary>
        public static List<MaskSegment> SineMask(double sampleRateHz,
            double frequencyHz, int cycles, double amplitude,
            double offset, double tolerance, int segmentsPerPeriod)
        {
            ValidateCommon(sampleRateHz, frequencyHz, cycles, amplitude,
                tolerance, segmentsPerPeriod);
            ValidateSegmentBudget(cycles, segmentsPerPeriod);
            ValidateGeneratedGeometry(frequencyHz, cycles, amplitude, offset, tolerance);
            double period = 1.0 / frequencyHz;
            double tol = tolerance * amplitude;
            double step = period / segmentsPerPeriod;
            var segments = new List<MaskSegment>();
            int total = cycles * segmentsPerPeriod;
            for (int s = 0; s < total; s++)
            {
                double t0 = s * step;
                // R194a (the machine catch): the shared boundary is the
                // SAME expression on both sides - (s+1)*step, never the
                // accumulation t0+step. On 8 of 48 boundaries the
                // accumulated end overlaps the next slice's start by
                // 1 ulp and the engine's constructor refuses the mask.
                double t1 = (s + 1) * step;
                double lo, hi;
                SineExtrema(frequencyHz, amplitude, offset, t0, t1,
                    out lo, out hi);
                segments.Add(Segment(t0, t1, lo - tol, hi + tol));
            }
            return segments;
        }

        /// <summary>The piecewise envelope of a reference triangle
        /// (linear pieces — include any corner inside each slice).</summary>
        public static List<MaskSegment> TriangleMask(double sampleRateHz,
            double frequencyHz, int cycles, double amplitude,
            double offset, double tolerance, int segmentsPerPeriod)
        {
            ValidateCommon(sampleRateHz, frequencyHz, cycles, amplitude,
                tolerance, segmentsPerPeriod);
            ValidateSegmentBudget(cycles, segmentsPerPeriod);
            ValidateGeneratedGeometry(frequencyHz, cycles, amplitude, offset, tolerance);
            double period = 1.0 / frequencyHz;
            double tol = tolerance * amplitude;
            double step = period / segmentsPerPeriod;
            var segments = new List<MaskSegment>();
            int total = cycles * segmentsPerPeriod;
            for (int s = 0; s < total; s++)
            {
                double t0 = s * step;
                // R194a: the same bit-exact shared boundary as SineMask
                // (the engine's no-overlap contract, touching allowed).
                double t1 = (s + 1) * step;
                double a = TriangleRef(frequencyHz, amplitude, offset, t0);
                double b = TriangleRef(frequencyHz, amplitude, offset, t1);
                double lo = Math.Min(a, b);
                double hi = Math.Max(a, b);
                // The slice can straddle a quarter-cycle corner when the
                // selected segment count is not divisible by four.
                double phase0 = t0 * frequencyHz, phase1 = t1 * frequencyHz;
                double peakCycle = Math.Ceiling(phase0 - 0.25);
                double troughCycle = Math.Ceiling(phase0 - 0.75);
                if (peakCycle + 0.25 <= phase1) hi = Math.Max(hi, offset + amplitude);
                if (troughCycle + 0.75 <= phase1) lo = Math.Min(lo, offset - amplitude);
                segments.Add(Segment(t0, t1, lo - tol, hi + tol));
            }
            return segments;
        }

        /// <summary>The reference square: the LEVEL zones are judged
        /// (level ± tolerance), the EDGE zones are GAPS — never judged
        /// (the engine's gap semantics; the industry's edge
        /// exclusion).</summary>
        public static List<MaskSegment> SquareMask(double sampleRateHz,
            double frequencyHz, int cycles, double amplitude,
            double offset, double tolerance, double edgeFraction)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(frequencyHz > 0) || !(frequencyHz < sampleRateHz / 2.0))
            {
                throw new ArgumentException("The mask frequency must sit "
                    + "below the Nyquist rate.");
            }
            if (cycles <= 0)
            {
                throw new ArgumentException(
                    "The mask needs at least one cycle.");
            }
            if (!(amplitude > 0))
            {
                throw new ArgumentException(
                    "The mask amplitude must be positive.");
            }
            if (tolerance < 0)
            {
                throw new ArgumentException(
                    "The mask tolerance must not be negative.");
            }
            if (!(edgeFraction > 0) || !(edgeFraction < 0.25))
            {
                throw new ArgumentException("The edge exclusion must be a "
                    + "fraction of the period strictly between 0 and 0.25.");
            }
            ValidateSegmentBudget(cycles, 2);
            ValidateGeneratedGeometry(frequencyHz, cycles, amplitude, offset, tolerance);
            double period = 1.0 / frequencyHz;
            double tol = tolerance * amplitude;
            double edge = edgeFraction * period;
            double high = offset + amplitude;
            double low = offset - amplitude;
            var segments = new List<MaskSegment>();
            for (int c = 0; c < cycles; c++)
            {
                double t = c * period;
                // HIGH first: the rising transition sits at t = 0 — the
                // TRIGGER point, the same phase-0 convention as the sine
                // (rising zero crossing) and the triangle (rising corner).
                segments.Add(Segment(t + edge,
                    t + period / 2.0 - edge, high - tol, high + tol));
                segments.Add(Segment(t + period / 2.0 + edge,
                    t + period - edge, low - tol, low + tol));
            }
            return segments;
        }

        /// <summary>The true min/max of offset + A·sin(2πft) over the
        /// CLOSED slice [t0, t1] — the endpoints plus every interior
        /// analytic extremum (t = (1/4 + k/2)/f).</summary>
        private static void SineExtrema(double frequencyHz, double amplitude,
            double offset, double t0, double t1, out double lo,
            out double hi)
        {
            double a = SineRef(frequencyHz, amplitude, offset, t0);
            double b = SineRef(frequencyHz, amplitude, offset, t1);
            lo = Math.Min(a, b);
            hi = Math.Max(a, b);
            int k0 = (int)Math.Floor(t0 * frequencyHz * 2.0 - 0.25);
            int k1 = (int)Math.Ceiling(t1 * frequencyHz * 2.0 - 0.25);
            for (int k = k0; k <= k1 + 1; k++)
            {
                double t = (0.25 + k * 0.5) / frequencyHz;
                if (t > t0 && t < t1)
                {
                    double v = SineRef(frequencyHz, amplitude, offset, t);
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                }
            }
        }

        private static double SineRef(double frequencyHz, double amplitude,
            double offset, double t)
        {
            return offset + amplitude * Math.Sin(2.0 * Math.PI * frequencyHz * t);
        }

        private static double TriangleRef(double frequencyHz,
            double amplitude, double offset, double t)
        {
            double phase = (t * frequencyHz) % 1.0;
            if (phase <= 0.25)
            {
                return offset + amplitude * (phase / 0.25);
            }
            if (phase <= 0.75)
            {
                return offset + amplitude
                    * (1.0 - 2.0 * (phase - 0.25) / 0.5);
            }
            return offset + amplitude * ((phase - 1.0) / 0.25);
        }

        private static void ValidateCommon(double sampleRateHz,
            double frequencyHz, int cycles, double amplitude,
            double tolerance, int segmentsPerPeriod)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(frequencyHz > 0) || !(frequencyHz < sampleRateHz / 2.0))
            {
                throw new ArgumentException("The mask frequency must sit "
                    + "below the Nyquist rate.");
            }
            if (cycles <= 0)
            {
                throw new ArgumentException(
                    "The mask needs at least one cycle.");
            }
            if (!(amplitude > 0))
            {
                throw new ArgumentException(
                    "The mask amplitude must be positive.");
            }
            if (tolerance < 0)
            {
                throw new ArgumentException(
                    "The mask tolerance must not be negative.");
            }
            if (segmentsPerPeriod < 4)
            {
                throw new ArgumentException("The mask needs at least 4 "
                    + "segments per period.");
            }
        }

        private static void ValidateGeneratedGeometry(double frequency, int cycles,
            double amplitude, double offset, double tolerance)
        {
            double period = 1.0 / frequency;
            double tol = tolerance * amplitude;
            double end = cycles * period;
            double lo = offset - amplitude - tol, hi = offset + amplitude + tol;
            if (double.IsNaN(period) || double.IsInfinity(period) || !(period > 0)
                || double.IsNaN(end) || double.IsInfinity(end)
                || double.IsNaN(lo) || double.IsInfinity(lo)
                || double.IsNaN(hi) || double.IsInfinity(hi))
                throw new ArgumentException("The mask duration or amplitude bounds are not finite.");
        }

        private static MaskSegment Segment(double start, double end,
            double min, double max)
        {
            var segment = new MaskSegment();
            segment.StartSeconds = start;
            segment.EndSeconds = end;
            segment.MinValue = min;
            segment.MaxValue = max;
            return segment;
        }
    }

    /// <summary>The binomial run statistics over a mask run's window
    /// verdicts — the sigma-style quality metric.</summary>
    public sealed class MaskRunStats
    {
        public int TotalWindows;
        public int FailWindows;
        /// <summary>The fail RATE (fails/N).</summary>
        public double FailRate;
        /// <summary>The binomial standard error sqrt(p(1-p)/N)
        /// (0 with zero fails — see Upper3Sigma).</summary>
        public double BinomialSigma;
        /// <summary>The 3-sigma UPPER BOUND on the fail rate. With
        /// zero fails this is instead the approximate 95% rule of three,
        /// min(1, 3/N), not a 3-sigma bound or a hard guarantee.</summary>
        public double Upper3Sigma;

        /// <summary>Compute the statistics. Throws ArgumentException
        /// with the contract message on a bad count.</summary>
        public static MaskRunStats FromVerdicts(int totalWindows,
            int failWindows)
        {
            if (totalWindows <= 0)
            {
                throw new ArgumentException(
                    "The run needs at least one window.");
            }
            if (failWindows < 0 || failWindows > totalWindows)
            {
                throw new ArgumentException("The fail count must sit "
                    + "between 0 and the window count.");
            }
            var stats = new MaskRunStats();
            stats.TotalWindows = totalWindows;
            stats.FailWindows = failWindows;
            stats.FailRate = failWindows / (double)totalWindows;
            if (failWindows == 0)
            {
                stats.BinomialSigma = 0;
                stats.Upper3Sigma = Math.Min(1.0, 3.0 / totalWindows); // approximate 95% rule of three
                return stats;
            }
            stats.BinomialSigma = Math.Sqrt(
                stats.FailRate * (1.0 - stats.FailRate) / totalWindows);
            stats.Upper3Sigma = Math.Min(1.0,
                stats.FailRate + 3.0 * stats.BinomialSigma);
            return stats;
        }
    }
}
