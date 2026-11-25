// =====================================================================
// R591 — the decimation group's GEOMETRY: where the averaged sample sits
// in time, and what the averaging buys.
//
// Two confirmed P1 entries from docs/BUG_INVENTORY_R271.md, both about
// the low-rate path being silent rather than wrong-by-accident:
//
//   C05  The group is stamped at its FIRST raw sample, but the mean of a
//        boxcar sits at the group's CENTROID. Every decimated sample is
//        (span-1)/2 raw samples EARLY -- a constant offset on the whole
//        trace: 0.405 ms at x4, 4.865 ms at the 100 S/s dial, 9.865 ms
//        at the 50 S/s floor.
//
//   C06  Boxcar averaging buys 0.5*log2(span) bits (Tek's HiRes
//        whitepaper) and the app never said so. The user could not see
//        what the mode is for.
//
// A REFINEMENT THE INVENTORY MISSED: the group is not `DecimFactor`
// wide. The scope's own wire-anchor arithmetic is
//
//     rawPerOutput = 1;
//     if (DecimFactor > 1)              rawPerOutput *= DecimFactor;
//     if (AcquireMode == HighRes)       rawPerOutput *= 2;
//
// so HighRes DOUBLES the averaging group, and C05's (D-1)/2 understates
// the offset whenever HighRes is on (x4 + HighRes is 0.946 ms, MORE than
// twice the x4 figure).
//
// WHY THIS IS A TIME ORIGIN AND NOT AN INDEX SHIFT: the scope's output
// anchor is an INTEGER output index governed by a deliberate continuity
// law (R26/V2 S6-03 -- "on a continuous raw stream the output start IS
// the previous output end"). Rounding that index previously produced
// false NoteGap(1)s on continuous streams and jittered the mirror's
// epochs. The group-center correction therefore belongs to the x0 in
// SECONDS, never to the index. This type carries the law so the
// correction can be applied and tested in one place.
//
// Every constant here is printed output from
// tools/mirrors/mirror_r591_decimation_geometry.py, not typed by eye.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R591: the low-rate path's group geometry.</summary>
    public static class DecimationGeometry
    {
        /// <summary>The ENF board's low-rate floor: the dial decimates
        /// from this raw grid (_decimFactor = ceil(3700 / fs)).</summary>
        public const double BoardLowRateGridHz = 3700.0;

        /// <summary>How many RAW samples land in one OUTPUT sample --
        /// the scope's own rawPerOutput arithmetic, HighRes included.</summary>
        public static int GroupSpan(int decimFactor, bool highRes)
        {
            int span = 1;
            if (decimFactor > 1) span *= decimFactor;
            if (highRes) span *= 2;
            return span;
        }

        /// <summary>C05: the seconds every decimated sample WOULD BE
        /// early if it were stamped at its group's first raw sample.
        /// R634 adds this to the live output grid's time origin, so the
        /// shipped trace is no longer early; the announcement still
        /// states the number, because a correction the user cannot see
        /// is one they cannot check.
        /// The boxcar's mass sits at the group centroid (span-1)/2, but
        /// the stream is stamped at the group's first raw sample. Add
        /// this to the output grid's time origin to put the samples where
        /// they were actually measured.</summary>
        public static double GroupCenterOffsetSeconds(int span, double rawRateHz)
        {
            if (span <= 1 || rawRateHz <= 0 || double.IsNaN(rawRateHz)
                || double.IsInfinity(rawRateHz))
            {
                return 0.0;
            }
            return (span - 1) / (2.0 * rawRateHz);
        }

        /// <summary>C06: the vertical payoff. Boxcar averaging `span`
        /// samples buys 0.5*log2(span) bits of resolution.</summary>
        public static double ResolutionGainBits(int span)
        {
            if (span <= 1) return 0.0;
            return 0.5 * Math.Log(span, 2.0);
        }

        /// <summary>The output grid's rate. The centering correction
        /// moves TIME, never the rate -- it is not a resampling.</summary>
        public static double OutputRateHz(double rawRateHz, int span)
        {
            if (span <= 0) return rawRateHz;
            return rawRateHz / span;
        }

        /// <summary>The sentence the low-rate announcement appends, so
        /// the instrument states both numbers instead of staying silent.
        /// Empty when there is nothing to declare.</summary>
        public static string Describe(int span, double rawRateHz)
        {
            if (span <= 1) return string.Empty;
            double ms = GroupCenterOffsetSeconds(span, rawRateHz) * 1000.0;
            double bits = ResolutionGainBits(span);
            return " Each output sample is the mean of " + span
                + " raw samples: that buys +" + bits.ToString("0.00")
                + " bits of resolution, and it is drawn at its true"
                + " measurement instant, the group centre, "
                + ms.ToString("0.000")
                + " ms after the group's first raw sample (R634 applies"
                + " this shift; before it the trace was that much early).";
        }
    }
}
