// =====================================================================
// ENF OcsFFT — Core / Signals / RainflowAnalysis.cs
// ---------------------------------------------------------------------
// R195 (batch 5 of the scan harvest, gap B8): THE RAINFLOW FATIGUE
// COUNT. The scan's finding: Dewesoft ships rainflow counting; the
// machinery domain's standard cycle tally. Ours is the four-point
// extraction — the ASTM E1049 family (the classic Downing-Socie
// method): with [..., p1, p2, p3, p4] on the reversal stack, the
// middle pair (p2, p3) closes a FULL cycle when its range is the
// smallest of the three consecutive ranges; the residue pairs are
// HALF cycles. Equal ranges close (<=, not <).
//
// THE MIRROR'S OWN CATCH (before any C# existed): the first draft
// deleted stack[-3] twice — which removes p2 and the point BEFORE p1,
// corrupting the residue. The symmetric alternating block passed by
// coincidence (p1 == p3 there); the ASTM E1049 illustration sequence
// exposed it. The middle pair is stack[-2] TWICE (p3 then p2) — the
// C# RemoveAt(count - 2) twice, the same fix.
//
// HONEST SCOPE: the count only — (range, mean, count) triples plus the
// summary. No S-N curve, no damage integral (no material data is
// invented); the table is what the engineer brings to their own
// Basquin/Miner math.
//
// THE CONTRACT (the twin of mirror_r195.py's R pins):
//   * reversals: plateaus collapse to single points, the turning
//     points stay, the first and last points ALWAYS stay;
//   * [0,10,-10,10,-10,0] -> ONE full (range 20, mean 0) + THREE
//     halves (ranges 10, 20, 10) = 2.5 equivalent cycles;
//   * the ASTM E1049 illustration sequence (-2,1,-3,5,-1,3,-4,4,-2)
//     -> ONE full (range 4, mean 1) + SIX halves (ranges 3,4,8,9,8,6),
//     max range 9.
//
// Refusals (ArgumentException, the messages exact — mirror R3):
//   "Rainflow needs a series."
//   "Rainflow needs at least 3 points."
//   "The series values must be finite."
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One counted cycle: the range, the mean and the count
    /// (1.0 = a closed full cycle, 0.5 = a residue half).</summary>
    public sealed class RainflowCycle
    {
        public double Range;
        public double Mean;
        public double Count;
    }

    /// <summary>The rainflow count summary.</summary>
    public sealed class RainflowReport
    {
        /// <summary>The counted cycles — the full cycles first (in
        /// extraction order), then the residue halves.</summary>
        public List<RainflowCycle> Cycles = new List<RainflowCycle>();
        public int FullCycles;
        public int HalfCycles;
        /// <summary>Fulls + 0.5·halves.</summary>
        public double EquivalentCycles;
        public double MaxRange;
        /// <summary>The reversal count the count ran over.</summary>
        public int ReversalCount;
        /// <summary>R667 (MM-11): the amplitude gate this count was run
        /// with, in series units. Zero means no gate was applied and
        /// every direction change in the record was treated as a
        /// reversal.</summary>
        public double NoiseGate;
        /// <summary>R667 (MM-11): how many direction changes the gate
        /// absorbed. Zero when NoiseGate is zero.</summary>
        public int ReversalsRejectedByGate;
    }

    /// <summary>The four-point rainflow cycle count.</summary>
    public static class RainflowAnalysis
    {
        /// <summary>Count the fatigue cycles of a series.</summary>
        public static RainflowReport Analyze(double[] series)
        {
            if (series == null || series.Length == 0)
            {
                throw new ArgumentException("Rainflow needs a series.");
            }
            if (series.Length < 3)
            {
                throw new ArgumentException(
                    "Rainflow needs at least 3 points.");
            }
            for (int i = 0; i < series.Length; i++)
            {
                if (double.IsNaN(series[i]) || double.IsInfinity(series[i]))
                {
                    throw new ArgumentException(
                        "The series values must be finite.");
                }
            }

            return CountReversals(ReversalsOf(series));
        }

        /// <summary>Analyze an inclusive full-rate window without stride sampling.
        /// Reversals are retained up to maxReversals; if that bound is exceeded,
        /// no partial report is returned. The caller may also bound count to keep
        /// the synchronous scan within its own latency budget.</summary>
        public static RainflowReport AnalyzeBounded(double[] series, int start, int count, int maxReversals)
        {
            return AnalyzeBounded(series, start, count, maxReversals, 0.0);
        }

        /// <summary>R667 (MM-11): the same bounded count with an ASTM
        /// E1049 amplitude gate. A reversal must turn back by at least
        /// <paramref name="noiseGate"/> before it is counted as one.
        ///
        /// A gate of zero runs the original extractor untouched, so this
        /// overload cannot change an existing answer; a positive gate
        /// runs the hysteresis pass described on HysteresisReversals and
        /// the report says which gate it used and how many turns it
        /// absorbed. Use SampleJitterScale to measure a record's own
        /// floor rather than guessing one.</summary>
        public static RainflowReport AnalyzeBounded(double[] series, int start, int count,
            int maxReversals, double noiseGate)
        {
            if (double.IsNaN(noiseGate) || double.IsInfinity(noiseGate) || noiseGate < 0.0)
                throw new ArgumentOutOfRangeException("noiseGate",
                    "The rainflow noise gate must be a finite, non-negative amplitude.");
            if (series == null || series.Length == 0)
                throw new ArgumentException("Rainflow needs a series.");
            if (start < 0 || count < 0 || start > series.Length - count)
                throw new ArgumentException("Rainflow gate is outside the series.");
            if (count < 3)
                throw new ArgumentException("Rainflow needs at least 3 points.");
            if (maxReversals < 2)
                throw new ArgumentOutOfRangeException("maxReversals");

            if (noiseGate > 0.0)
            {
                // R667 (MM-11): gated extraction. Validate finiteness
                // first - the ungated path below does it inline, and a
                // gate must not become a way to smuggle a NaN past it.
                for (int i = start; i < start + count; i++)
                {
                    if (double.IsNaN(series[i]) || double.IsInfinity(series[i]))
                        throw new ArgumentException("The series values must be finite.");
                }
                int rejectedTurns;
                List<double> gated = HysteresisReversals(series, start, count, noiseGate, out rejectedTurns);
                if (gated.Count > maxReversals)
                    throw new ArgumentException(
                        "Too many reversals for the Rainflow limit; narrow the gate.");
                RainflowReport gatedReport = CountReversals(gated);
                gatedReport.NoiseGate = noiseGate;
                gatedReport.ReversalsRejectedByGate = rejectedTurns;
                return gatedReport;
            }

            // The same distinct-neighbor predicate as ReversalsOf, evaluated in
            // one pass. Every input point is checked, including plateau samples.
            // Only the peak/valley sequence is retained, not a decimated wave.
            var reversals = new List<double>(Math.Min(maxReversals, Math.Min(count, 1024)));
            double a = series[start];
            if (double.IsNaN(a) || double.IsInfinity(a))
                throw new ArgumentException("The series values must be finite.");
            AddBoundedReversal(reversals, a, maxReversals);
            double b = a;
            bool hasSecond = false;
            int end = start + count;
            for (int i = start + 1; i < end; i++)
            {
                double c = series[i];
                if (double.IsNaN(c) || double.IsInfinity(c))
                    throw new ArgumentException("The series values must be finite.");
                if (c == b) continue;
                if (!hasSecond)
                {
                    b = c;
                    hasSecond = true;
                    continue;
                }
                if (IsTurningPoint(a, b, c))
                    AddBoundedReversal(reversals, b, maxReversals);
                a = b;
                b = c;
            }
            // A constant series deliberately has two identical endpoints, as
            // does the original ReversalsOf implementation.
            AddBoundedReversal(reversals, b, maxReversals);
            return CountReversals(reversals);
        }

        /// <summary>R667 (MM-11): the ASTM E1049 amplitude discrimination
        /// (noise) gate, the piece this implementation never had.
        ///
        /// THE DEFECT. The extractor keeps EVERY direction change. ASTM
        /// E1049-85 is explicit that a cycle count is taken on a
        /// sequence of reversals, and §5.4.1 of the practice has you
        /// discard excursions too small to matter before counting them -
        /// exactly because a measured record is not a reversal sequence,
        /// it is a reversal sequence plus noise. One LSB of ADC dither
        /// on a slow ramp manufactures a reversal per sample. The
        /// consequences are not cosmetic:
        ///   * the cycle table fills with microcycles that no fatigue
        ///     model will use, burying the handful of real ones;
        ///   * EquivalentCycles is inflated by an amount set by the
        ///     noise floor rather than by the signal;
        ///   * AnalyzeBounded REFUSES - a clean refusal, but on a record
        ///     whose real reversal count is a few dozen. The ceiling
        ///     fires because of noise and the engineer is told to
        ///     "narrow the gate", which does not help.
        ///
        /// THE FILTER is the standard hysteresis (racetrack) pass: a new
        /// extreme is only committed once the series has turned back by
        /// at least `gate` from it. It is a single forward pass with no
        /// allocation beyond the output, it never invents a point - every
        /// value it emits is a sample of the input - and it keeps the
        /// first and last points, exactly as the ungated extractor does.
        ///
        /// A gate of zero is NOT a special case to be approximated: it
        /// returns the ungated behaviour bit for bit, because no turn can
        /// fail a zero threshold.</summary>
        internal static List<double> HysteresisReversals(
            double[] series, int start, int count, double gate, out int rejected)
        {
            var kept = new List<double>(Math.Min(count, 1024));
            rejected = 0;
            int end = start + count;

            double first = series[start];
            kept.Add(first);
            // `ext` is the most extreme point since the last committed
            // reversal; `dir` is 0 until the series has moved past the
            // gate at all, then +1 rising or -1 falling.
            double ext = first;
            int dir = 0;
            for (int i = start + 1; i < end; i++)
            {
                double v = series[i];
                if (dir == 0)
                {
                    if (v > ext + gate) { dir = 1; ext = v; }
                    else if (v < ext - gate) { dir = -1; ext = v; }
                    else if (v > ext && gate <= 0.0) { dir = 1; ext = v; }
                    else if (v < ext && gate <= 0.0) { dir = -1; ext = v; }
                    else if (v != ext) rejected++;
                    continue;
                }
                if (dir > 0)
                {
                    if (v > ext) { ext = v; continue; }
                    if (v < ext - gate)
                    {
                        kept.Add(ext);          // the peak is now confirmed
                        dir = -1;
                        ext = v;
                    }
                    else if (v != ext) rejected++;
                }
                else
                {
                    if (v < ext) { ext = v; continue; }
                    if (v > ext + gate)
                    {
                        kept.Add(ext);          // the valley is now confirmed
                        dir = 1;
                        ext = v;
                    }
                    else if (v != ext) rejected++;
                }
            }
            // The last extreme is a reversal by definition - the record
            // ends there - and the ungated extractor keeps it too.
            if (kept.Count == 0 || kept[kept.Count - 1] != ext) kept.Add(ext);
            else if (kept.Count == 1) kept.Add(ext);
            return kept;
        }

        /// <summary>R667 (MM-11): a MEASURED gate for a record whose noise
        /// floor nobody declared - the median absolute difference between
        /// consecutive samples, which is a robust scale estimate of the
        /// sample-to-sample jitter and is NOT dragged upward by the real
        /// excursions (they are a minority of the differences on any
        /// oversampled record). Returned as a bare scale: the caller
        /// decides how many of them to gate at, because that is a
        /// judgement about the material and the instrument, not something
        /// this file may make on their behalf. Zero when the record has
        /// no measurable jitter at all.</summary>
        public static double SampleJitterScale(double[] series, int start, int count)
        {
            if (series == null) throw new ArgumentException("Rainflow needs a series.");
            if (start < 0 || count < 0 || start > series.Length - count)
                throw new ArgumentException("Rainflow gate is outside the series.");
            if (count < 2) return 0.0;
            var diffs = new double[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                double d = series[start + i + 1] - series[start + i];
                if (double.IsNaN(d) || double.IsInfinity(d))
                    throw new ArgumentException("The series values must be finite.");
                diffs[i] = d < 0.0 ? -d : d;
            }
            Array.Sort(diffs);
            int m = diffs.Length;
            return (m & 1) == 1 ? diffs[m >> 1] : 0.5 * (diffs[(m >> 1) - 1] + diffs[m >> 1]);
        }

        private static void AddBoundedReversal(List<double> reversals, double point, int maxReversals)
        {
            if (reversals.Count >= maxReversals)
                throw new ArgumentException("Too many reversals for the Rainflow limit; narrow the gate.");
            reversals.Add(point);
        }

        private static RainflowReport CountReversals(List<double> reversals)
        {
            var report = new RainflowReport();
            report.ReversalCount = reversals.Count;

            var stack = new List<double>();
            for (int r = 0; r < reversals.Count; r++)
            {
                stack.Add(reversals[r]);
                while (stack.Count >= 4)
                {
                    double p1 = stack[stack.Count - 4];
                    double p2 = stack[stack.Count - 3];
                    double p3 = stack[stack.Count - 2];
                    double p4 = stack[stack.Count - 1];
                    double r1 = FiniteRange(p1, p2);
                    double r2 = FiniteRange(p2, p3);
                    double r3 = FiniteRange(p3, p4);
                    if (r2 <= r1 && r2 <= r3)
                    {
                        var cycle = new RainflowCycle();
                        cycle.Range = r2;
                        cycle.Mean = FiniteMean(p2, p3);
                        cycle.Count = 1.0;
                        report.Cycles.Add(cycle);
                        // remove the MIDDLE pair: p3 then p2 —
                        // stack[count-2] twice, never a third-from-last
                        // (the mirror's own ASTM pin caught that draft)
                        stack.RemoveAt(stack.Count - 2);
                        stack.RemoveAt(stack.Count - 2);
                    }
                    else
                    {
                        break;
                    }
                }
            }
            for (int i = 0; i + 1 < stack.Count; i++)
            {
                var cycle = new RainflowCycle();
                cycle.Range = FiniteRange(stack[i], stack[i + 1]);
                cycle.Mean = FiniteMean(stack[i], stack[i + 1]);
                cycle.Count = 0.5;
                report.Cycles.Add(cycle);
            }

            double maxRange = 0;
            for (int i = 0; i < report.Cycles.Count; i++)
            {
                if (report.Cycles[i].Count == 1.0)
                {
                    report.FullCycles++;
                }
                else
                {
                    report.HalfCycles++;
                }
                report.EquivalentCycles += report.Cycles[i].Count;
                if (report.Cycles[i].Range > maxRange)
                {
                    maxRange = report.Cycles[i].Range;
                }
            }
            report.MaxRange = maxRange;
            return report;
        }

        // Sign comparisons avoid an underflowing/overflowing product of
        // successive deltas. Consecutive plateau values are already collapsed.
        private static bool IsTurningPoint(double a, double b, double c)
        {
            return (b > a && b > c) || (b < a && b < c);
        }

        private static double FiniteRange(double a, double b)
        {
            double range = Math.Abs(b - a);
            if (double.IsInfinity(range) || double.IsNaN(range))
                throw new ArgumentException("A Rainflow range exceeds the finite numeric limit.");
            return range;
        }

        private static double FiniteMean(double a, double b)
        {
            double sum = a + b;
            // Same-sign large values can overflow the sum while their mean
            // is representable; scale the operands first in that case only.
            return double.IsInfinity(sum) ? a * 0.5 + b * 0.5 : sum * 0.5;
        }

        /// <summary>Peak/valley only: plateaus collapse, turning points
        /// stay, the first and last points always stay.</summary>
        private static List<double> ReversalsOf(double[] series)
        {
            var distinct = new List<double>();
            distinct.Add(series[0]);
            for (int i = 1; i < series.Length; i++)
            {
                if (series[i] != distinct[distinct.Count - 1])
                {
                    distinct.Add(series[i]);
                }
            }
            var reversals = new List<double>();
            reversals.Add(distinct[0]);
            if (distinct.Count > 2)
            {
                for (int i = 1; i + 1 < distinct.Count; i++)
                {
                    double a = distinct[i - 1];
                    double b = distinct[i];
                    double c = distinct[i + 1];
                    if (IsTurningPoint(a, b, c))
                    {
                        reversals.Add(b);
                    }
                }
            }
            reversals.Add(distinct[distinct.Count - 1]);
            return reversals;
        }
    }
}
