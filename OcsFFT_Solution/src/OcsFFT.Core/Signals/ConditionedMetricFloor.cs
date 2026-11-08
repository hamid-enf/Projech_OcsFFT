// =====================================================================
// ENF OcsFFT — Core / Signals / ConditionedMetricFloor.cs
// ---------------------------------------------------------------------
// R646 / MM-01 — raw and conditioned, told apart.
//
// The Measurement Suite has one wave: _samples, which is whatever
// IeeePulseMetrics.ConditionWave returned. Every panel reads it — Vtop,
// Vbase, mean, RMS, AND rise, fall, slew, overshoot, undershoot, TIE,
// period jitter, cycle-to-cycle jitter. Only the Rainflow panel ever
// said which wave it was looking at.
//
// For the amplitude panels that is tolerable: a filter changes them by
// a stated amount. For the EDGE panels it is not, because the numbers
// stop being the signal's at all:
//
//   * the 10-90% rise of a conditioned wave converges on the FILTER's
//     own step response. It scales with the cut-off (0.10 fs vs
//     0.02 fs is a factor of five) and stops scaling with the signal.
//   * a zero-phase forward-backward filter rings on BOTH sides of an
//     edge. The preshoot equals the overshoot to the last digit —
//     which is the proof it is the filter's, because no causal signal
//     can overshoot before its own transition.
//   * jitter on a smoothed wave is smaller than the jitter of the
//     signal, so the comfortable number is the wrong direction to be
//     wrong in.
//
// This class answers "how much of that number is the filter?" by
// MEASURING the product's own conditioning path on an ideal step,
// rather than quoting a textbook constant. If ConditionWave changes,
// this moves with it.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>What conditioning did to a wave, per metric family.</summary>
    public sealed class ConditionedMetricFloorReport
    {
        /// <summary>The mode this report describes.</summary>
        public DspConditionMode Mode;

        /// <summary>True when the samples are the acquired ones.</summary>
        public bool IsRaw;

        /// <summary>True when rise / fall / slew are bounded below by the
        /// filter and no longer describe the signal's own transition.</summary>
        public bool EdgeMetricsAreFilterLimited;

        /// <summary>True when the mode creates ringing that the signal
        /// does not have (any zero-phase low-pass does).</summary>
        public bool FabricatesRinging;

        /// <summary>True when the DC / mean level was altered.</summary>
        public bool RemovesOffset;

        /// <summary>True when a sinusoid was subtracted from the record.</summary>
        public bool RemovesTone;

        /// <summary>The 10-90% rise the conditioning alone produces from a
        /// perfect step, in seconds. Zero when nothing slows an edge.</summary>
        public double StepRiseSeconds;

        /// <summary>Overshoot (%) the conditioning alone produces from a
        /// perfect step that has none.</summary>
        public double StepOvershootPercent;

        /// <summary>Preshoot (%) the conditioning alone produces BEFORE a
        /// perfect step. Causally impossible in an acquired signal.</summary>
        public double StepPreshootPercent;

        /// <summary>One sentence for the panel, never empty.</summary>
        public string Verdict;
    }

    /// <summary>R646: measure what the Measurement Suite's conditioning
    /// does to an ideal edge, so an edge metric can say how much of
    /// itself is the filter.</summary>
    public static class ConditionedMetricFloor
    {
        /// <summary>Length of the synthetic step used to measure the floor.
        /// The tight mode settles inside 100 samples, so half of this is
        /// two orders of margin on either side of the edge.</summary>
        internal const int ProbeSamples = 4096;

        /// <summary>A measured rise within this factor of the filter's own
        /// is reported as the filter's, not the signal's.</summary>
        internal const double DominatedFactor = 1.35;

        /// <summary>Measure one conditioning mode by running the product's
        /// own ConditionWave over a perfect step.</summary>
        public static ConditionedMetricFloorReport Measure(DspConditionMode mode, double sampleRateHz)
        {
            ConditionedMetricFloorReport r = new ConditionedMetricFloorReport();
            r.Mode = mode;
            r.IsRaw = mode == DspConditionMode.Raw;
            r.RemovesOffset = mode == DspConditionMode.AcCoupled;
            r.RemovesTone = mode == DspConditionMode.ZeroPhaseNotch50Hz
                || mode == DspConditionMode.ZeroPhaseNotch60Hz;
            r.EdgeMetricsAreFilterLimited = mode == DspConditionMode.ZeroPhaseLpfWide
                || mode == DspConditionMode.ZeroPhaseLpfTight;
            r.FabricatesRinging = r.EdgeMetricsAreFilterLimited;
            r.StepRiseSeconds = 0.0;
            r.StepOvershootPercent = 0.0;
            r.StepPreshootPercent = 0.0;

            if (r.EdgeMetricsAreFilterLimited && sampleRateHz > 0.0)
            {
                int n = ProbeSamples;
                int edge = n / 2;
                double[] step = new double[n];
                for (int i = edge; i < n; i++) step[i] = 1.0;

                // The SAME call the Measurement Suite makes. The floor is
                // whatever this code does today, not what a table says.
                double[] y = IeeePulseMetrics.ConditionWave(step, sampleRateHz, mode);

                double t10 = Crossing(y, 0.1);
                double t90 = Crossing(y, 0.9);
                if (!double.IsNaN(t10) && !double.IsNaN(t90) && t90 > t10)
                {
                    r.StepRiseSeconds = (t90 - t10) / sampleRateHz;
                }

                double after = y[edge];
                for (int i = edge; i < n; i++) if (y[i] > after) after = y[i];
                double before = y[0];
                for (int i = 0; i < edge; i++) if (y[i] < before) before = y[i];
                r.StepOvershootPercent = (after - 1.0) * 100.0;
                r.StepPreshootPercent = (0.0 - before) * 100.0;
            }

            r.Verdict = BuildVerdict(r);
            return r;
        }

        /// <summary>First linearly interpolated crossing of a level.</summary>
        private static double Crossing(double[] y, double level)
        {
            for (int i = 1; i < y.Length; i++)
            {
                double a = y[i - 1];
                double b = y[i];
                if ((a < level && level <= b) || (a > level && level >= b))
                {
                    if (b == a) return i;
                    return (i - 1) + (level - a) / (b - a);
                }
            }
            return double.NaN;
        }

        /// <summary>True when a measured transition is so close to the
        /// filter's own that it carries no information about the signal.</summary>
        public static bool RiseIsTheFilters(ConditionedMetricFloorReport floor, double measuredSeconds)
        {
            if (floor == null || !floor.EdgeMetricsAreFilterLimited) return false;
            if (double.IsNaN(measuredSeconds) || measuredSeconds <= 0.0) return false;
            return measuredSeconds <= DominatedFactor * floor.StepRiseSeconds;
        }

        /// <summary>The sentence an edge panel must carry. Never silent.</summary>
        public static string EdgeNote(ConditionedMetricFloorReport floor, double measuredSeconds)
        {
            if (floor == null || floor.IsRaw) return "raw";
            if (!floor.EdgeMetricsAreFilterLimited) return "conditioned (edges intact)";
            string note = "conditioned \u00b7 filter floor "
                + FormatSeconds(floor.StepRiseSeconds);
            if (RiseIsTheFilters(floor, measuredSeconds))
            {
                note += " \u2014 this reading IS the filter, not the signal";
            }
            return note;
        }

        /// <summary>The sentence an overshoot panel must carry.</summary>
        public static string RingingNote(ConditionedMetricFloorReport floor)
        {
            if (floor == null || floor.IsRaw) return "raw";
            if (!floor.FabricatesRinging) return "conditioned (no ringing added)";
            return "conditioned \u00b7 the filter alone rings \u00b1"
                + floor.StepOvershootPercent.ToString("0.00",
                    System.Globalization.CultureInfo.InvariantCulture)
                + "% on a perfect step; preshoot equals overshoot, which no signal can do";
        }

        /// <summary>The sentence a jitter panel must carry.</summary>
        public static string JitterNote(ConditionedMetricFloorReport floor)
        {
            if (floor == null || floor.IsRaw) return "raw";
            if (!floor.EdgeMetricsAreFilterLimited) return "conditioned (edges intact)";
            return "conditioned \u00b7 a smoothed edge crosses later and steadier, "
                + "so this UNDERSTATES the signal's jitter";
        }

        private static string BuildVerdict(ConditionedMetricFloorReport r)
        {
            if (r.IsRaw) return "raw: every metric is the acquired signal's.";
            if (r.RemovesOffset)
            {
                return "AC coupled: the mean was removed, so DC and mean are no "
                    + "longer the signal's; edges and jitter are untouched.";
            }
            if (r.RemovesTone)
            {
                return "Notched: one sinusoid was subtracted from the record. "
                    + "Amplitude metrics moved by that tone; edges and jitter "
                    + "are untouched.";
            }
            return "Low-pass conditioned: rise, fall and slew are bounded by the "
                + "filter (" + FormatSeconds(r.StepRiseSeconds) + " on a perfect "
                + "step), overshoot and preshoot of \u00b1"
                + r.StepOvershootPercent.ToString("0.00",
                    System.Globalization.CultureInfo.InvariantCulture)
                + "% are the filter's own, and jitter is understated.";
        }

        private static string FormatSeconds(double s)
        {
            if (double.IsNaN(s) || double.IsInfinity(s)) return "\u2014";
            double a = Math.Abs(s);
            if (a >= 1.0) return s.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " s";
            if (a >= 1e-3) return (s * 1e3).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " ms";
            if (a >= 1e-6) return (s * 1e6).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " \u00b5s";
            return (s * 1e9).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " ns";
        }
    }
}
