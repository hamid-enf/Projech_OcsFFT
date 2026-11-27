// =====================================================================
// R646 — MM-01 (raw and conditioned, told apart) and MM-06 (a fixed
// notch and a fixed pad meeting a grid that moves).
//
// EVERY EXPECTED VALUE IN THIS FILE WAS MEASURED, NOT GUESSED.
// tools/mirrors/mirror_r646_conditioned_metrics.py transcribes
// ConditionWave, ZeroPhaseFiltFilt, the two biquads and the three-
// parameter sine fit into Python and executes them. If this battery and
// the mirror ever disagree, the mirror is the one that actually ran.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class ConditionedMetricTests
    {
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

        /// <summary>A record with a known, fast edge at its centre.</summary>
        private static double[] EdgeRecord(int n, double riseSamples)
        {
            double[] x = new double[n];
            int mid = n / 2;
            for (int i = 0; i < n; i++)
            {
                double k = i - mid;
                x[i] = k <= 0.0 ? 0.0 : (k >= riseSamples ? 1.0 : (k / riseSamples));
            }
            return x;
        }

        /// <summary>Mean-removed quadrature projection: how much of a tone
        /// at f0 is still standing in y.</summary>
        private static double ToneAmplitude(double[] y, double fs, double f0)
        {
            int n = y.Length;
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += y[i];
            mean /= n;
            double a = 0.0;
            double b = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ph = 2.0 * Math.PI * f0 * i / fs;
                a += (y[i] - mean) * Math.Cos(ph);
                b += (y[i] - mean) * Math.Sin(ph);
            }
            a *= 2.0 / n;
            b *= 2.0 / n;
            return Math.Sqrt(a * a + b * b);
        }

        public static void Run()
        {
            SelfTestHost.Section("Conditioned metric provenance (R646/MM-01, MM-06)");

            // --- 1. raw is raw -------------------------------------------
            ConditionedMetricFloorReport raw =
                ConditionedMetricFloor.Measure(DspConditionMode.Raw, 1.0);
            SelfTestHost.Check(raw.IsRaw && !raw.EdgeMetricsAreFilterLimited
                && !raw.FabricatesRinging && raw.StepRiseSeconds == 0.0,
                "R646/MM-01: the raw mode slows no edge and invents no ringing",
                "floor 0 s, filter-limited false");

            // --- 2. the two low-pass floors ------------------------------
            ConditionedMetricFloorReport wide =
                ConditionedMetricFloor.Measure(DspConditionMode.ZeroPhaseLpfWide, 1.0);
            ConditionedMetricFloorReport tight =
                ConditionedMetricFloor.Measure(DspConditionMode.ZeroPhaseLpfTight, 1.0);
            SelfTestHost.Check(Math.Abs(wide.StepRiseSeconds - 4.546633) < 1e-4,
                "R646/MM-01: the wide filter's own 10-90 rise on a perfect step",
                "4.546633 samples at fs = 1, measured " + wide.StepRiseSeconds.ToString("F6"));
            SelfTestHost.Check(Math.Abs(tight.StepRiseSeconds - 22.465723) < 1e-4,
                "R646/MM-01: the tight filter's own 10-90 rise on a perfect step",
                "22.465723 samples at fs = 1, measured " + tight.StepRiseSeconds.ToString("F6"));

            // --- 3. the rise scales with the cut-off, not the signal -----
            double ratio = tight.StepRiseSeconds / wide.StepRiseSeconds;
            SelfTestHost.Check(Math.Abs(ratio - 4.9412) < 1e-3,
                "R646/MM-01: a conditioned rise scales with the cut-off ratio "
                    + "(0.10 fs / 0.02 fs), which is the proof it is the filter's",
                "ratio 4.9412, measured " + ratio.ToString("F4"));

            // --- 4. preshoot equals overshoot, which no signal can do ----
            SelfTestHost.Check(Math.Abs(tight.StepOvershootPercent - 3.365196) < 1e-4
                && Math.Abs(tight.StepOvershootPercent - tight.StepPreshootPercent) < 1e-9,
                "R646/MM-01: the zero-phase filter rings equally BEFORE and "
                    + "after a perfect step; preshoot is causally impossible",
                "3.365196 % on both sides, measured "
                    + tight.StepOvershootPercent.ToString("F6"));
            SelfTestHost.Check(Math.Abs(wide.StepOvershootPercent - 3.650589) < 1e-4
                && Math.Abs(wide.StepOvershootPercent - wide.StepPreshootPercent) < 1e-9,
                "R646/MM-01: the same symmetry at the wide cut-off",
                "3.650589 % on both sides, measured "
                    + wide.StepOvershootPercent.ToString("F6"));

            // --- 5. a real 4-sample edge, read through the tight filter --
            double[] rec = EdgeRecord(4000, 4.0);
            double rawRise = Crossing(rec, 0.9) - Crossing(rec, 0.1);
            SelfTestHost.Check(Math.Abs(rawRise - 3.2) < 1e-9,
                "R646/MM-01 CONTROL: read raw, the 4-sample ramp measures its "
                    + "own 10-90 width",
                "3.2 samples, measured " + rawRise.ToString("F6"));

            double[] cond = IeeePulseMetrics.ConditionWave(rec, 1.0,
                DspConditionMode.ZeroPhaseLpfTight);
            double condRise = Crossing(cond, 0.9) - Crossing(cond, 0.1);
            SelfTestHost.Check(Math.Abs(condRise - 22.6019) < 1e-3,
                "R646/MM-01: the same edge, conditioned, reads as the filter's "
                    + "own length - a 7x inflation with nothing saying so",
                "22.6019 samples for a 3.2-sample edge, measured "
                    + condRise.ToString("F4"));
            SelfTestHost.Check(ConditionedMetricFloor.RiseIsTheFilters(tight, condRise)
                && !ConditionedMetricFloor.RiseIsTheFilters(raw, rawRise),
                "R646/MM-01: the product now SAYS that reading is the filter's, "
                    + "and does not say it about the raw one",
                "22.6019 <= 1.35 x 22.465723; raw mode never claims it");
            SelfTestHost.Check(ConditionedMetricFloor.EdgeNote(tight, condRise)
                    .IndexOf("IS the filter", StringComparison.Ordinal) >= 0
                && ConditionedMetricFloor.EdgeNote(raw, rawRise) == "raw"
                && ConditionedMetricFloor.RingingNote(tight)
                    .IndexOf("preshoot equals overshoot", StringComparison.Ordinal) >= 0
                && ConditionedMetricFloor.JitterNote(tight)
                    .IndexOf("UNDERSTATES", StringComparison.Ordinal) >= 0,
                "R646/MM-01: each panel carries its own sentence, never silent",
                "edge, ringing and jitter notes all present");

            // --- 6. MM-06a: the pad is the filter's settling length ------
            double b0, b1, b2, a1, a2;
            IeeePulseMetrics.ComputeButterworthLpfBiquad(0.02, 1.0,
                out b0, out b1, out b2, out a1, out a2);
            int padTight = IeeePulseMetrics.RequiredPadSamples(b0, b1, b2, a1, a2);
            IeeePulseMetrics.ComputeButterworthLpfBiquad(0.10, 1.0,
                out b0, out b1, out b2, out a1, out a2);
            int padWide = IeeePulseMetrics.RequiredPadSamples(b0, b1, b2, a1, a2);
            SelfTestHost.Check(padTight == 95 && padWide == 23 && padTight > 48,
                "R646/MM-06: the tight filter needs 95 samples of pad and had "
                    + "always been given 48",
                "tight 95, wide 23, old fixed pad 48");

            // --- 7. MM-06b: the grid drifts, the nameplate does not ------
            const double FsMains = 100000.0;
            const double Drift = 49.8;
            double[] mains = new double[30000];
            for (int i = 0; i < mains.Length; i++)
            {
                double t = i / FsMains;
                mains[i] = 5.0 + 0.05 * Math.Sin(2.0 * Math.PI * 1000.0 * t)
                    + 0.5 * Math.Sin(2.0 * Math.PI * Drift * t);
            }
            double estimated = IeeePulseMetrics.EstimateMainsHz(mains, FsMains, 50.0);
            SelfTestHost.Check(Math.Abs(estimated - Drift) < 1e-3,
                "R646/MM-06: the record is asked what its mains frequency is, "
                    + "and answers 49.8 Hz",
                "estimate " + estimated.ToString("F4") + " Hz for a 49.8 Hz grid");

            double before = ToneAmplitude(mains, FsMains, Drift);
            double[] notched = IeeePulseMetrics.ConditionWave(mains, FsMains,
                DspConditionMode.ZeroPhaseNotch50Hz);
            double after = ToneAmplitude(notched, FsMains, Drift);
            SelfTestHost.Check(Math.Abs(before - 0.501840) < 1e-4 && after < 1e-9,
                "R646/MM-06: the drifted tone is removed, not approximately "
                    + "removed - the nameplate projection used to leave 5.9 mV",
                "0.501840 V in, " + after.ToString("E3") + " V out");

            for (int i = 0; i < mains.Length; i++)
            {
                double t = i / FsMains;
                mains[i] = 5.0 + 0.05 * Math.Sin(2.0 * Math.PI * 1000.0 * t)
                    + 0.5 * Math.Sin(2.0 * Math.PI * 50.0 * t);
            }
            double exact = IeeePulseMetrics.EstimateMainsHz(mains, FsMains, 50.0);
            SelfTestHost.Check(exact == 50.0,
                "R646/MM-06 CONTROL: a record that really is at the nameplate "
                    + "frequency is left exactly where it was",
                "estimate " + exact.ToString("F6") + " Hz, bit-identical to 50.0");
        }
    }
}
