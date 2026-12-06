// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfCalibrationUncertaintyTests.cs
// ---------------------------------------------------------------------
// The point of this file is the REFUSAL, not the arithmetic. A budget
// that only ever produces numbers looks identical to a budget that works.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfCalibrationUncertaintyTests
    {
        /// <summary>Solve a real 12-term calibration with N check points.</summary>
        private static RfVnaTwoPortCalibration SolveWith()
        {
            var cal = new RfVnaTwoPortCalibration();
            var data = new System.Collections.Generic.List<VnaTwoPortCalPoint>();
            for (int i = 0; i < 5; i++)
            {
                double f = 1.0e9 * (1.0 + 0.1 * i);
                Complex open = Complex.FromPolarCoordinates(0.97, 0.05 * i);
                Complex shortC = Complex.FromPolarCoordinates(0.98, 3.05 + 0.05 * i);
                Complex load = Complex.FromPolarCoordinates(0.03, 1.1 * i);

                var p = new VnaTwoPortCalPoint
                {
                    FreqHz = f,
                    MeasuredOpen = open, MeasuredShort = shortC, MeasuredLoad = load,
                    MeasuredOpen2 = Complex.FromPolarCoordinates(0.96, 0.04 * i),
                    MeasuredShort2 = Complex.FromPolarCoordinates(0.97, 3.04 + 0.04 * i),
                    MeasuredLoad2 = Complex.FromPolarCoordinates(0.04, 1.2 * i),
                    HasOpen = true, HasShort = true, HasLoad = true,
                    HasOpen2 = true, HasShort2 = true, HasLoad2 = true,
                    ThruMeasured21 = Complex.FromPolarCoordinates(0.98, -0.03),
                    ThruMeasured11 = Complex.FromPolarCoordinates(0.01, 0.2),
                    ThruMeasured12 = Complex.FromPolarCoordinates(0.98, -0.03),
                    ThruMeasured22 = Complex.FromPolarCoordinates(0.01, 0.2),
                    HasThru21 = true, HasThru12 = true, HasIsolation = true,
                    HasThruReflection11 = true, HasThruReflection22 = true
                };

                data.Add(p);
            }
            cal.Solve(data);
            return cal;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF calibration uncertainty: what the check standard is worth");

            // --- The refusal. A solve with no check standard is self-consistent
            //     and unverified; a number here would launder the ideal-thru error.
            RfVnaTwoPortCalibration noCheck = SolveWith();
            SelfTestHost.Check(noCheck.IsSolved,
                "RF-U1: the calibration under test really is solved",
                noCheck.Count + " points");
            VnaCalibrationBudget refused = RfCalibrationUncertainty.FromCalibration(noCheck, 0.5, 4, 2.0);
            SelfTestHost.Check(!refused.Available,
                "RF-U1: a solved calibration with NO check standard yields no budget, not a zero one");
            SelfTestHost.Check(double.IsNaN(refused.WorstCheckResidual) && refused.Record == null,
                "RF-U1: nothing is reported for it -- no record, no residual, no double.NaN leak");
            SelfTestHost.Check(refused.Statement == "" && refused.RefusalReason.Length > 40,
                "RF-U1: the refusal is explained in words, not left blank",
                refused.RefusalReason.Length > 60 ? refused.RefusalReason.Substring(0, 60) : refused.RefusalReason);

            // --- Null and unsolved are also refused, with different reasons.
            VnaCalibrationBudget nullCal = RfCalibrationUncertainty.FromCalibration(null, 0.5, 4, 2.0);
            SelfTestHost.Check(!nullCal.Available && nullCal.RefusalReason.IndexOf("no calibration", StringComparison.Ordinal) >= 0,
                "RF-U1: a null calibration is refused by name", nullCal.RefusalReason);
            VnaCalibrationBudget unsolved = RfCalibrationUncertainty.FromCalibration(new RfVnaTwoPortCalibration(), 0.5, 4, 2.0);
            SelfTestHost.Check(!unsolved.Available && unsolved.RefusalReason.IndexOf("not been solved", StringComparison.Ordinal) >= 0,
                "RF-U1: an unsolved calibration is refused by name", unsolved.RefusalReason);

            // --- With a REAL check standard the budget exists, and its arithmetic
            //     is the rectangular convention: u = residual / sqrt(3), U = k*u.
            //     The check is added through the shipping AddCheck path, not faked.
            RfVnaTwoPortCalibration checkedCal = SolveWith();
            double checkFreq = 1.0e9;            // a frequency the solve actually covered
            Complex[] truth = { new Complex(0.0, 0.0), new Complex(0.955, -0.05),
                                new Complex(0.955, -0.05), new Complex(0.02, 0.03) };
            // Feed the true DUT values back as measured: the correction is then
            // near-perfect and the residual is small but real and non-zero.
            checkedCal.AddCheck(checkFreq, truth[0], truth[1], truth[2], truth[3],
                                truth[0], truth[1], truth[2], truth[3]);

            VnaCalibrationBudget ok = RfCalibrationUncertainty.FromCalibration(checkedCal, 0.955, 4, 2.0);
            SelfTestHost.Check(ok.Available,
                "RF-U2: a calibration WITH a measured check standard produces a budget",
                ok.RefusalReason);
            if (ok.Available)
            {
                SelfTestHost.Check(ok.CheckPoints == 1 && ok.UncoveredPoints > 0,
                    "RF-U2: the budget counts which points were checked and which were not",
                    ok.CheckPoints + " checked, " + ok.UncoveredPoints + " uncovered");
                double expectedU = Math.Abs(ok.WorstCheckResidual) / Math.Sqrt(3.0);
                SelfTestHost.Check(Math.Abs(ok.StandardUncertainty - expectedU) < 1e-15,
                    "RF-U2: the residual is treated as a rectangular bound (u = residual / sqrt 3), not as a sigma",
                    "u=" + ok.StandardUncertainty.ToString("G6") + " expected " + expectedU.ToString("G6"));
                SelfTestHost.Check(Math.Abs(ok.Expanded - ok.CoverageFactor * ok.StandardUncertainty) < 1e-15,
                    "RF-U2: the expanded uncertainty is k times the standard one");
                SelfTestHost.Check(ok.Record != null && Math.Abs(ok.Record.CombinedStandardUncertainty - ok.StandardUncertainty) < 1e-15,
                    "RF-U2: the shared GUM record agrees with the budget (one implementation, not two)");
                SelfTestHost.Check(ok.Statement.IndexOf("check residual", StringComparison.Ordinal) >= 0,
                    "RF-U2: the printed statement says where the number came from");
                SelfTestHost.Check(ok.Statement.IndexOf("no check standard", StringComparison.Ordinal) >= 0,
                    "RF-U2: the statement admits the part of the sweep the bound does not cover");

                // The dB interval must be an INTERVAL, because a linear +/- is
                // not symmetric in dB. A symmetric +/- here would be a lie.
                int lb = ok.Statement.IndexOf('['), rb = ok.Statement.IndexOf(']');
                SelfTestHost.Check(lb >= 0 && rb > lb,
                    "RF-U2: the dB result is given as a [low .. high] interval", ok.Statement);
            }

            // A calibration whose check standard FAILS still produces a bound --
            // a large one. Suppressing it would turn a known-bad calibration into
            // an unknown one. The miss is injected into every port, because
            // perturbing ONLY S11 of a near-match reflection changes almost
            // nothing and the test would compare two small numbers.
            RfVnaTwoPortCalibration badCal = SolveWith();
            badCal.AddCheck(checkFreq, truth[0], truth[1], truth[2], truth[3],
                            truth[0] * 1.2, truth[1] * 0.8, truth[2] * 0.8, truth[3] * 2.0);
            VnaCalibrationBudget badBudget = RfCalibrationUncertainty.FromCalibration(badCal, 0.955, 4, 2.0);
            SelfTestHost.Check(badBudget.Available
                && badBudget.WorstCheckResidual > ok.WorstCheckResidual,
                "RF-U2: a FAILING check standard yields a LARGER bound, not a suppressed one",
                badBudget.Available ? badBudget.WorstCheckResidual.ToString("G4") : badBudget.RefusalReason);

            // --- Repeatability is a different animal and is labelled as such.
            double[] readings = { -6.02, -6.01, -6.04, -6.02, -6.03 };
            RfMeasurementRecord rep = RfCalibrationUncertainty.Repeatability("S21", readings, "dB");
            SelfTestHost.Check(!rep.UncertaintyUndeclared && rep.CombinedStandardUncertainty > 0,
                "RF-U3: five readings produce a real Type A term",
                rep.CombinedStandardUncertainty.ToString("G4"));
            // The sample standard deviation of those five, over sqrt(n).
            double mean = 0; for (int i = 0; i < readings.Length; i++) mean += readings[i];
            mean /= readings.Length;
            double var = 0;
            for (int i = 0; i < readings.Length; i++) var += (readings[i] - mean) * (readings[i] - mean);
            double expectedTypeA = Math.Sqrt(var / (readings.Length - 1)) / Math.Sqrt(readings.Length);
            SelfTestHost.Check(Math.Abs(rep.CombinedStandardUncertainty - expectedTypeA) < 1e-12,
                "RF-U3: the Type A term is s/sqrt(n) with s the SAMPLE deviation (n-1)",
                rep.CombinedStandardUncertainty.ToString("G6") + " vs " + expectedTypeA.ToString("G6"));

            // One reading cannot declare a spread; it must stay undeclared.
            RfMeasurementRecord single = RfCalibrationUncertainty.Repeatability("S21", new[] { -6.02 }, "dB");
            SelfTestHost.Check(single.UncertaintyUndeclared,
                "RF-U3: a single reading reports the budget as UNDECLARED, not as zero");
        }
    }
}
