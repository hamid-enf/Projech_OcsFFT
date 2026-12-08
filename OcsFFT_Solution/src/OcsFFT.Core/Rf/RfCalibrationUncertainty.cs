// =====================================================================
// ENF OcsFFT — Core / Rf / RfCalibrationUncertainty.cs
// ---------------------------------------------------------------------
// A calibrated number is not an uncertain number. Two different
// questions hide behind "S21 = -6.02 dB":
//
//   (1) how well does this board repeat itself?  -> Type A, from data
//   (2) how wrong could the CORRECTION be?        -> the check standard
//
// Only the second one catches a calibration that is self-consistent and
// wrong. That is exactly the thru case: the solve is perfect, every
// standard is used, and the answer is still 0.32 dB optimistic because
// the thru was declared ideal. A repeatability budget CANNOT see it; a
// check standard can.
//
// So this file does three things, in this order of importance:
//
//   1. it turns a measured check residual into a standard uncertainty
//      (the residual is a bound, so the conservative divisor is sqrt(3)
//      for a rectangular distribution -- and "conservative" is stated
//      in the text, not assumed);
//   2. it produces a record through the existing GUM machinery rather
//      than a second, competing budget implementation;
//   3. it REFUSES. An uncertified calibration gets no number at all.
//      "0.00 +/- 0.05 dB" from a solve with no check standard is the
//      single most dangerous output this application could print.
//
// Ported carefully from the same reasoning as the R-rows: a bound is not
// a standard deviation, and a coverage factor applied to a bound that
// nobody checked is decoration.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>What a calibration's own evidence says about a DUT result.</summary>
    public sealed class VnaCalibrationBudget
    {
        /// <summary>False when the calibration carries no check standard.
        /// A budget is then NOT available — not zero, not "small".</summary>
        public bool Available;
        /// <summary>Why a budget is unavailable, in words a student can act on.</summary>
        public string RefusalReason = "";

        /// <summary>Worst measured check residual across the solved points,
        /// as a LINEAR reflection/transmission magnitude error.</summary>
        public double WorstCheckResidual = double.NaN;
        /// <summary>How many points carried a check standard.</summary>
        public int CheckPoints;
        /// <summary>Points solved without a check standard — the budget is
        /// only as good as the fraction of the sweep it covers.</summary>
        public int UncoveredPoints;

        /// <summary>Standard uncertainty of the DUT magnitude, from the
        /// residual treated as a rectangular bound (divide by sqrt 3).</summary>
        public double StandardUncertainty;
        /// <summary>Coverage factor used for the interval below (k = 2).</summary>
        public double CoverageFactor = 2.0;
        /// <summary>Expanded uncertainty, same unit as the result.</summary>
        public double Expanded;

        /// <summary>A statement fit to print next to the DUT number.</summary>
        public string Statement = "";

        /// <summary>The GUM record, so the shared reporting machinery applies.</summary>
        public RfMeasurementRecord Record;
    }

    public static class RfCalibrationUncertainty
    {
        /// <summary>
        /// Build the uncertainty of a calibrated DUT reading from the
        /// calibration's own evidence.
        ///
        /// <para><paramref name="dutMagnitude"/> is |S21| or |S11| of the
        /// corrected result. <paramref name="metricCount"/> is how many of
        /// the four S-parameters were treated as independent measurements —
        /// 4 for a full two-port correction, 1 for a single S21.</para>
        /// </summary>
        public static VnaCalibrationBudget FromCalibration(
            RfVnaTwoPortCalibration calibration,
            double dutMagnitude,
            int metricCount,
            double coverageFactor)
        {
            var budget = new VnaCalibrationBudget();
            // RFA-07 (RF audit): an unusable coverage factor REFUSES the budget —
            // substituting 2.0 silently produced a "Publishable" 2e interval computed
            // with nothing the user asked for, and a factor below 1 is not an
            // expanded uncertainty at all.
            if (double.IsNaN(coverageFactor) || double.IsInfinity(coverageFactor) || coverageFactor < 1.0)
            {
                budget.RefusalReason = "coverage factor k must be a finite number >= 1 (got "
                    + coverageFactor.ToString("G4", CultureInfo.InvariantCulture) + ")";
                budget.Available = false;
                return budget;
            }
            budget.CoverageFactor = coverageFactor;

            if (calibration == null)
            {
                budget.RefusalReason = "no calibration is loaded, so there is no correction to be uncertain about";
                return budget;
            }
            if (!calibration.IsSolved)
            {
                budget.RefusalReason = "the calibration has not been solved";
                return budget;
            }

            // Walk the solved points: the worst residual is the bound, and the
            // check count tells us how much of the sweep that bound covers.
            double worst = double.NaN;
            int checkedPoints = 0, uncovered = 0;
            for (int i = 0; i < calibration.Count; i++)
            {
                VnaTwoPortSolvedPoint p = calibration.Points[i];
                if (p.HasCheckStandard)
                {
                    checkedPoints++;
                    if (double.IsNaN(worst) || p.CheckResidual > worst) worst = p.CheckResidual;
                }
                else
                {
                    uncovered++;
                }
            }

            // RFA-06 (RF audit): a NaN/Infinity worst residual poisons the u- and
            // expanded-uncertainty numbers; a budget with Available=true and "± NaN"
            // is the single most misleading output this file can print. Refuse instead.
            // (checkedPoints == 0 falls through to the dedicated no-check-standard branch below.)
            if (checkedPoints > 0 && (double.IsNaN(worst) || double.IsInfinity(worst)))
            {
                budget.RefusalReason =
                    "the calibration's check residual is not a finite number at any checked point, "
                    + "so no uncertainty can be formed from it";
                budget.Available = false;
                return budget;
            }

            budget.CheckPoints = checkedPoints;
            budget.UncoveredPoints = uncovered;
            budget.WorstCheckResidual = worst;

            if (checkedPoints == 0)
            {
                // THE important branch. The solve may be perfect and still wrong
                // (the ideal-thru case); publishing a number here would launder it.
                budget.RefusalReason =
                    "the calibration carries no check standard, so nothing measures how far the "
                    + "correction is from the truth -- a Publishable number cannot be formed";
                return budget;
            }

            // The residual is a BOUND on the magnitude error, not a standard
            // deviation: no two repeats produced it. Treating it as rectangular
            // is the conservative reading, and saying so is part of the result.
            double u = Math.Abs(worst) / Math.Sqrt(3.0);

            // A full two-port correction determines the result from several
            // independent measurements; the errors do not add and they do not
            // simply cancel. Dividing by sqrt(n) would be a claim about
            // correlation that this bench cannot support, so it is NOT done.
            // metricCount is recorded for the report only.
            budget.StandardUncertainty = u;
            budget.Expanded = budget.CoverageFactor * u;
            budget.Available = true;

            var record = new RfMeasurementRecord
            {
                Measurand = "calibrated |S| of the DUT",
                Unit = "linear",
                Value = Math.Abs(dutMagnitude),
                CoverageFactor = budget.CoverageFactor
            };
            record.Terms.Add(new UncertaintyTerm
            {
                Quantity = "uncorrected calibration error (worst check residual)",
                StandardUncertainty = u,
                Unit = "linear",
                Sensitivity = 1.0,
                Distribution = "rectangular",
                Source = "measured check standard, n=" + checkedPoints.ToString(CultureInfo.InvariantCulture)
                    + ", worst residual " + worst.ToString("G4", CultureInfo.InvariantCulture)
            });
            budget.Record = record;

            double mag = Math.Abs(dutMagnitude);
            string db = "";
            if (mag > 0)
            {
                // The linear interval converts to a dB interval that is NOT
                // symmetric; printing a symmetric +/- dB would be a lie about
                // the shape of the answer. Both edges are computed.
                double highDb = 20.0 * Math.Log10(mag + budget.Expanded);
                if (budget.Expanded < mag)
                {
                    double lowDb = 20.0 * Math.Log10(mag - budget.Expanded);
                    db = "  [" + lowDb.ToString("F2", CultureInfo.InvariantCulture) + " .. "
                        + highDb.ToString("F2", CultureInfo.InvariantCulture) + " dB]";
                }
                else
                {
                    // RFA-03 (RF audit): the expanded bound reaches or passes zero — the
                    // lower edge is 0 (unbounded below), NOT a 1e-12 floor printed as -240 dB.
                    db = "  [0 (the expanded bound reaches zero: |S| cannot be bounded below) .. "
                        + highDb.ToString("F2", CultureInfo.InvariantCulture) + " dB]";
                }
            }

            budget.Statement =
                "|S| = " + mag.ToString("G5", CultureInfo.InvariantCulture) + " +/- "
                + budget.Expanded.ToString("G3", CultureInfo.InvariantCulture)
                + " (k=" + budget.CoverageFactor.ToString("G3", CultureInfo.InvariantCulture)
                + ", from the worst measured check residual over " + checkedPoints.ToString(CultureInfo.InvariantCulture)
                + " point(s))" + db;

            if (uncovered > 0)
            {
                budget.Statement += "; " + uncovered.ToString(CultureInfo.InvariantCulture)
                    + " solved point(s) had no check standard, so the bound is not shown there";
            }
            if (metricCount > 1)
            {
                budget.Statement += "; the same residual is assumed for all " + metricCount.ToString(CultureInfo.InvariantCulture)
                    + " S-parameters of the correction";
            }
            return budget;
        }

        /// <summary>
        /// Repeatability of a DUT measurement, as a Type A term.
        ///
        /// <para>Deliberately separate from the calibration budget: this one
        /// sees a noisy bench, and cannot see a systematic error at all. A
        /// caller that only has this has measured the wrong thing well.</para>
        /// </summary>
        public static RfMeasurementRecord Repeatability(string measurand, double[] readings, string unit)
        {
            UncertaintyTerm typeA = RfSweepStatistics.TypeATerm(measurand + " repeatability", readings, unit);
            int n = RfSweepStatistics.FiniteCount(readings);
            double mean = RfSweepStatistics.Mean(readings);
            var record = new RfMeasurementRecord
            {
                Measurand = measurand,
                Unit = unit,
                Value = mean,
                CoverageFactor = 2.0
            };
            if (typeA != null) record.Terms.Add(typeA);
            if (n < 2)
            {
                // One reading has no spread to offer. Leaving the budget empty is
                // what makes the record say "undeclared" -- an explicit 0 would
                // print as a confident zero.
                record.Terms.Clear();
            }
            return record;
        }
    }
}
