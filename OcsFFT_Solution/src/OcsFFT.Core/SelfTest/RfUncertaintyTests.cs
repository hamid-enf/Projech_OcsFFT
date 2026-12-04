// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / RfUncertaintyTests.cs
// ---------------------------------------------------------------------
// Every expected value here is hand-computed from the GUM formula, not
// read back from the code it tests:
//   u_c = sqrt(sum((c*u)^2)),  U = k*u_c
//   d(RL)/d|S11| = 20/(ln10*|S11|)
//   dZ/d|Gamma|  = 2*Z0/(1-|Gamma|)^2
//   rectangular half-width a -> a/sqrt(3)
//   repeated measurements s -> s/sqrt(n)
// A failure means the uncertainty arithmetic changed, which is exactly
// the kind of change that must not pass silently in a lab record.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfUncertaintyTests
    {
        private static bool Near(double actual, double expected, double tolerance)
        {
            return Math.Abs(actual - expected) <= tolerance * Math.Max(1.0, Math.Abs(expected));
        }

        public static void Run()
        {
            SelfTestHost.Section("RF measurement record: GUM budget, sensitivities, honest absence");

            // 3-4-5 quadrature and the coverage factor.
            var rec = new RfMeasurementRecord { Measurand = "S21 magnitude", Unit = "dB", Value = -3.02 };
            rec.Terms.Add(new UncertaintyTerm { Quantity = "A", StandardUncertainty = 0.3, Unit = "dB" });
            rec.Terms.Add(new UncertaintyTerm { Quantity = "B", StandardUncertainty = 0.4, Unit = "dB" });
            SelfTestHost.Check(Near(rec.CombinedStandardUncertainty, 0.5, 1e-12)
                && Near(rec.ExpandedUncertainty, 1.0, 1e-12),
                "RF-U1: u_c = sqrt(0.3^2+0.4^2) = 0.5 dB and U = k*u_c = 1.0 dB",
                "uc=" + rec.CombinedStandardUncertainty.ToString("G6"));

            // The sensitivity coefficient must multiply the term, not decorate it.
            var sens = new RfMeasurementRecord { Unit = "dB", Value = 0.0 };
            sens.Terms.Add(new UncertaintyTerm { Quantity = "scaled", StandardUncertainty = 0.2, Sensitivity = 3.0 });
            SelfTestHost.Check(Near(sens.CombinedStandardUncertainty, 0.6, 1e-12),
                "RF-U1: a sensitivity of 3 turns u=0.2 into c*u=0.6",
                sens.CombinedStandardUncertainty.ToString("G6"));

            // An undeclared budget is NOT zero: it is NaN and the record says so.
            var empty = new RfMeasurementRecord { Measurand = "IL", Unit = "dB", Value = -1.5 };
            SelfTestHost.Check(empty.UncertaintyUndeclared
                && double.IsNaN(empty.CombinedStandardUncertainty)
                && double.IsNaN(empty.ExpandedUncertainty)
                && empty.ResultWithUncertainty().IndexOf("not declared", StringComparison.Ordinal) >= 0
                && empty.ToReportText().IndexOf("NOT DECLARED", StringComparison.Ordinal) >= 0,
                "RF-U1: no terms means undeclared, never a fabricated +/-0");

            // Type B conversions: rectangular a/sqrt(3), repeated s/sqrt(n).
            SelfTestHost.Check(Near(UncertaintyTerm.FromRectangular("t", 3.0, "K", "ds").StandardUncertainty,
                    3.0 / Math.Sqrt(3.0), 1e-12),
                "RF-U1: rectangular half-width 3 -> 1.732 standard uncertainty");
            SelfTestHost.Check(Near(UncertaintyTerm.FromRepeatedMeasurements("g", 0.20, 16, "dB").StandardUncertainty,
                    0.05, 1e-12),
                "RF-U1: s=0.20 over n=16 -> 0.05 standard uncertainty of the mean");

            // Return-loss sensitivity, and why a 40 dB reading is hard.
            var rl = RfUncertainty.ReturnLossFromMagnitude(0.1, 0.001);
            double expectedRl = 20.0 / (Math.Log(10.0) * 0.1);
            SelfTestHost.Check(Near(rl.Sensitivity, expectedRl, 1e-9),
                "RF-U2: d(RL)/d|S11| = 20/(ln10*|S11|) = 86.86 dB per unit at |S11|=0.1",
                rl.Sensitivity.ToString("G8"));
            var rlMatch = RfUncertainty.ReturnLossFromMagnitude(0.01, 0.001);
            SelfTestHost.Check(Near(rlMatch.Sensitivity / rl.Sensitivity, 10.0, 1e-6),
                "RF-U2: one decade closer to a match multiplies the RL uncertainty by 10");

            // Impedance sensitivity and the singular point.
            var zi = RfUncertainty.ImpedanceFromGamma(0.5, 50.0, 0.01);
            var zi9 = RfUncertainty.ImpedanceFromGamma(0.9, 50.0, 0.01);
            var zi1 = RfUncertainty.ImpedanceFromGamma(1.0, 50.0, 0.01);
            SelfTestHost.Check(Near(zi.Sensitivity, 400.0, 1e-9)
                && Near(zi9.Sensitivity, 10000.0, 1e-9)
                && !double.IsInfinity(zi1.Sensitivity) && !double.IsNaN(zi1.Sensitivity),
                "RF-U2: dZ/d|Gamma| = 2Z0/(1-|G|)^2 (400, then 10000) and |G|=1 is clamped",
                zi.Sensitivity + " / " + zi9.Sensitivity);

            // Insertion loss: two equal level terms add in quadrature.
            var il = new RfMeasurementRecord { Measurand = "IL", Unit = "dB", Value = -3.0 };
            il.Terms.Add(RfUncertainty.InsertionLossFromLevels(0.1, "source"));
            il.Terms.Add(RfUncertainty.InsertionLossFromLevels(0.1, "receiver"));
            SelfTestHost.Check(Near(il.CombinedStandardUncertainty, Math.Sqrt(2.0) * 0.1, 1e-12),
                "RF-U2: two 0.1 dB level terms give u_c = 0.1414 dB",
                il.CombinedStandardUncertainty.ToString("G8"));
            var ds = RfUncertainty.FromDatasheetPercent("level", 2.0, 10.0, "dB");
            SelfTestHost.Check(Near(ds.StandardUncertainty, 0.2 / Math.Sqrt(3.0), 1e-12)
                && ds.Source.IndexOf("2", StringComparison.Ordinal) >= 0,
                "RF-U2: +/-2 % of a 10 dB scale becomes a rectangular 0.1155 dB");

            // The report must rank the budget and label the coverage factor as a choice.
            UncertaintyTerm dom = rec.DominantTerm;
            string text = rec.ToReportText();
            SelfTestHost.Check(dom != null && dom.Quantity == "B"
                && Near(rec.ShareOfVariance(dom), 0.64, 1e-12)
                && text.IndexOf("Largest term", StringComparison.Ordinal) >= 0
                && text.IndexOf("a stated convention, not a property", StringComparison.Ordinal) >= 0,
                "RF-U3: the dominant term is named with its 64 % share and k is called a convention");

            // A value that was never measured must never print as a number.
            var unmeasured = new RfMeasurementRecord { Measurand = "not taken", Unit = "dB" };
            SelfTestHost.Check(unmeasured.ToReportText().IndexOf("(not measured)", StringComparison.Ordinal) >= 0,
                "RF-U3: an unmeasured value prints as (not measured)");

            // Type A statistics from a sweep: known values, hand-computed answers.
            // -10, -10, -10 has zero scatter; 0,2,4 has mean 2 and s = 2 (n-1 = 2).
            double[] flat = { -10.0, -10.0, -10.0 };
            double[] ramp = { 0.0, 2.0, 4.0 };
            SelfTestHost.Check(Near(RfSweepStatistics.Mean(flat), -10.0, 1e-12)
                && Near(RfSweepStatistics.SampleStandardDeviation(flat), 0.0, 1e-12),
                "RF-U3: a flat sweep has the right mean and zero scatter");
            SelfTestHost.Check(Near(RfSweepStatistics.Mean(ramp), 2.0, 1e-12)
                && Near(RfSweepStatistics.SampleStandardDeviation(ramp), 2.0, 1e-12),
                "RF-U3: 0,2,4 has mean 2 and s = 2",
                RfSweepStatistics.SampleStandardDeviation(ramp).ToString("G6"));
            // A hole in the sweep must be excluded, not read as zero.
            double[] holed = { 10.0, double.NaN, 20.0, double.PositiveInfinity, 30.0 };
            SelfTestHost.Check(Near(RfSweepStatistics.Mean(holed), 20.0, 1e-12)
                && RfSweepStatistics.FiniteCount(holed) == 3,
                "RF-U3: NaN and Infinity samples are skipped, not treated as zero");
            // One point cannot show scatter -> no term, not a zero term.
            SelfTestHost.Check(RfSweepStatistics.TypeATerm("x", new double[] { 1.0 }, "dB") == null
                && RfSweepStatistics.TypeATerm("x", null, "dB") == null,
                "RF-U3: fewer than two points yields no Type A term at all");
            UncertaintyTerm ta = RfSweepStatistics.TypeATerm("sweep", ramp, "dB");
            SelfTestHost.Check(ta != null && Near(ta.StandardUncertainty, 2.0 / Math.Sqrt(3.0), 1e-12),
                "RF-U3: Type A term is s/sqrt(n) = 2/sqrt(3)",
                ta == null ? "null" : ta.StandardUncertainty.ToString("G6"));
        }
    }
}
