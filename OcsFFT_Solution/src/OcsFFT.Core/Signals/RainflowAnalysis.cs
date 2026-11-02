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
            if (series == null || series.Length == 0)
                throw new ArgumentException("Rainflow needs a series.");
            if (start < 0 || count < 0 || start > series.Length - count)
                throw new ArgumentException("Rainflow gate is outside the series.");
            if (count < 3)
                throw new ArgumentException("Rainflow needs at least 3 points.");
            if (maxReversals < 2)
                throw new ArgumentOutOfRangeException("maxReversals");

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
