// =====================================================================
// ENF OcsFFT — Core / Signals / SampleGrid.cs
// ---------------------------------------------------------------------------
// R647 (SL-09): WHERE A REPEATED BOUNDARY FALLS.
//
// A duration arrives in SECONDS and the hardware counts SAMPLES. The
// conversion is seconds * fs, and that is almost never a whole number.
// For FIFTY-SIX rounds the answer was `(long)count` — truncate once,
// then repeat the truncated count. The error does not cancel: every
// repetition inherits the SAME error, with the SAME sign, so it
// accumulates without bound.
//
//   a burst period of 1.00075 ms at 1 MS/s = 1000.75 samples
//     truncated   -> 1000 per burst -> after 1000 bursts the train is
//                    750 samples (0.75 ms) EARLY, and it keeps going
//     rounded     -> 1001 per burst -> 250 samples LATE after 1000, and
//                    it keeps going. Rounding is not a fix; it is the
//                    same bug with a different sign.
//
// The drift-free layout is a GRID. Lay the k-th boundary at
//
//     boundary(k) = floor(k * d + 0.5)
//
// and the k-th interval is boundary(k+1) - boundary(k). Then:
//
//   * the accumulated position is never more than HALF A SAMPLE from
//     the ideal — for k = 1, for k = 100,000, forever;
//   * every interval is still a whole number of samples, and only ever
//     floor(d) or ceil(d) — no sample is invented and none is dropped;
//   * when d IS a whole number the grid returns exactly k*d, so a
//     recipe that was already exact is bit-identical to the old path.
//
// THE HALF-SAMPLE CONTRACT: ties round UP (0.5 -> 1). It is stated here
// once so that every consumer of the grid shares it, and so that a
// reader can reproduce any boundary with a pocket calculator.
//
// WHAT THIS IS NOT: it is not a change to the REFUSAL boundary. A
// duration under one sample, or at or beyond 2^63 samples, is refused
// exactly as before (SignalRecipe.TryDurationSamples is untouched). The
// grid decides where a boundary falls, never whether a recipe is legal.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R647 (SL-09): the drift-free boundary grid for a
    /// repeated interval whose exact length is fractional.</summary>
    public static class SampleGrid
    {
        /// <summary>The largest exact interval the grid will accept. Beyond
        /// this the product of index and length stops being exactly
        /// representable in a double and the grid would quietly stop being
        /// a grid.</summary>
        public const double MaxExactSamples = 9007199254740992.0;   // 2^53

        /// <summary>The start of repetition <paramref name="index"/>,
        /// measured from the start of repetition 0, for an interval whose
        /// exact length is <paramref name="exactSamples"/> samples.
        /// Ties round up.</summary>
        public static long Boundary(long index, double exactSamples)
        {
            if (index < 0)
                throw new ArgumentOutOfRangeException("index", "A grid index starts at zero.");
            if (!(exactSamples > 0.0) || double.IsInfinity(exactSamples) || double.IsNaN(exactSamples))
                throw new ArgumentOutOfRangeException("exactSamples",
                    "The exact interval must be a positive finite number of samples.");
            double position = index * exactSamples;
            if (position >= MaxExactSamples)
                throw new ArgumentOutOfRangeException("index",
                    "The grid position must stay inside 2^53 samples to remain exact.");
            return (long)Math.Floor(position + 0.5);
        }

        /// <summary>The length of repetition <paramref name="index"/> —
        /// always floor(exact) or ceil(exact), never anything else.</summary>
        public static long Interval(long index, double exactSamples)
        {
            return Boundary(index + 1, exactSamples) - Boundary(index, exactSamples);
        }

        /// <summary>The signed distance, in samples, between where the grid
        /// puts boundary <paramref name="index"/> and where the ideal
        /// fractional boundary is. |Drift| never exceeds 0.5.</summary>
        public static double Drift(long index, double exactSamples)
        {
            return Boundary(index, exactSamples) - index * exactSamples;
        }

        /// <summary>What the OLD layout would have done: one truncated
        /// count, repeated. Kept so the product can SHOW the difference
        /// instead of asserting it.</summary>
        public static long TruncatedBoundary(long index, double exactSamples)
        {
            if (index < 0)
                throw new ArgumentOutOfRangeException("index", "A grid index starts at zero.");
            if (!(exactSamples > 0.0) || double.IsInfinity(exactSamples) || double.IsNaN(exactSamples))
                throw new ArgumentOutOfRangeException("exactSamples",
                    "The exact interval must be a positive finite number of samples.");
            return index * (long)exactSamples;
        }

        /// <summary>True when the exact length is already a whole number of
        /// samples, in which case the grid and the old truncation agree on
        /// every boundary.</summary>
        public static bool IsExactlyWhole(double exactSamples)
        {
            return exactSamples > 0.0 && !double.IsInfinity(exactSamples)
                && !double.IsNaN(exactSamples)
                && exactSamples == Math.Floor(exactSamples);
        }
    }
}
