// =====================================================================
// ENF OcsFFT — Core / Rf / RfMeasurementRecord.cs
// ---------------------------------------------------------------------
// A measurement record that says what was measured, with what, under
// what conditions, and how uncertain the result is — the shape a lab
// hands to a customer, not the shape a plot has.
//
// Why this exists: a Touchstone file carries numbers but no provenance.
// "S21 = -3.02 dB" is not a measurement until it also says at what
// temperature, with which instrument, against which calibration, and
// with what expanded uncertainty. ISO/IEC 17025 and the GUM (JCGM
// 100:2008) ask for exactly that, and an engineer receiving the file
// needs it to decide whether the number is good enough.
//
// The uncertainty model here is GUM's law of propagation, written out
// rather than approximated: every contribution arrives as a standard
// uncertainty u(x) with a sensitivity coefficient c = df/dx, and the
// combined standard uncertainty is sqrt(sum((c*u)^2)). The expanded
// uncertainty is U = k*u_c with the coverage factor the caller states
// (k = 2 for ~95 % is the convention, NOT a derived fact — the record
// keeps whatever k the caller used so nothing is implied).
//
// This is a bookkeeping and arithmetic layer. It never invents a
// contribution: if a caller does not supply source terms, the record
// says the uncertainty is undeclared instead of printing a plausible 0.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>One input quantity and how strongly the result depends on it.</summary>
    public sealed class UncertaintyTerm
    {
        /// <summary>What the input is, e.g. "VNA S21 magnitude accuracy".</summary>
        public string Quantity = "";
        /// <summary>Standard uncertainty u(x) in the unit of the input.</summary>
        public double StandardUncertainty;
        /// <summary>Unit of u(x), e.g. "dB", "ohm", "K".</summary>
        public string Unit = "";
        /// <summary>Sensitivity coefficient c = df/dx: change in the result per
        /// unit change in the input. 1.0 when the result IS the input.</summary>
        public double Sensitivity = 1.0;
        /// <summary>Probability distribution ("normal", "rectangular", "triangular"),
        /// recorded because a Type B term derived as a/c has a different meaning
        /// from a repeated-measurement standard deviation.</summary>
        public string Distribution = "";
        /// <summary>Where the number came from: a datasheet clause, a calibration
        /// certificate, or "repeated measurements, n=10".</summary>
        public string Source = "";

        public double ContributionSquared
        {
            get { return (Sensitivity * StandardUncertainty) * (Sensitivity * StandardUncertainty); }
        }

        /// <summary>Rectangular (Type B) half-width to standard uncertainty: u = a/sqrt(3).</summary>
        public static UncertaintyTerm FromRectangular(string quantity, double halfWidth, string unit, string source)
        {
            return new UncertaintyTerm
            {
                Quantity = quantity,
                StandardUncertainty = Math.Abs(halfWidth) / Math.Sqrt(3.0),
                Unit = unit,
                Sensitivity = 1.0,
                Distribution = "rectangular",
                Source = source
            };
        }

        /// <summary>Sample standard deviation of the mean: s/sqrt(n). The caller
        /// passes the sample standard deviation s and the count n.</summary>
        public static UncertaintyTerm FromRepeatedMeasurements(string quantity, double sampleStdDev, int n, string unit)
        {
            int count = n > 0 ? n : 1;
            return new UncertaintyTerm
            {
                Quantity = quantity,
                StandardUncertainty = Math.Abs(sampleStdDev) / Math.Sqrt(count),
                Unit = unit,
                Sensitivity = 1.0,
                Distribution = "normal",
                Source = "repeated measurements, n=" + count.ToString(CultureInfo.InvariantCulture)
            };
        }
    }

    /// <summary>The measured environment and the chain that produced the numbers.</summary>
    public sealed class MeasurementConditions
    {
        public string Instrument = "";
        public string InstrumentSerial = "";
        public string CalibrationOf = "";
        public string CalibrationDueUtc = "";
        public double TemperatureC = double.NaN;
        public double HumidityPct = double.NaN;
        public string Operator = "";
        public string Laboratory = "";
        public string Notes = "";
        public DateTime AcquiredUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// A measurement with its provenance and uncertainty budget. The
    /// result of <see cref="Evaluate"/> is the only place the numbers
    /// come from, so a report can be reproduced from the record alone.
    /// </summary>
    public sealed class RfMeasurementRecord
    {
        public string Measurand = "";
        public string Unit = "";
        /// <summary>The measured value. NaN = not measured (never faked).</summary>
        public double Value = double.NaN;
        public MeasurementConditions Conditions = new MeasurementConditions();
        public List<UncertaintyTerm> Terms = new List<UncertaintyTerm>();
        /// <summary>Coverage factor actually used. k = 2 is the 95 % convention on a
        /// normal distribution — a choice, recorded, not a claim about this data.</summary>
        public double CoverageFactor = 2.0;
        /// <summary>True when the caller supplied no uncertainty terms at all.</summary>
        public bool UncertaintyUndeclared { get { return Terms.Count == 0; } }

        /// <summary>GUM combined standard uncertainty, sqrt of the sum of (c·u)^2.
        /// NaN when no terms were supplied: an undeclared budget has no value.</summary>
        public double CombinedStandardUncertainty
        {
            get
            {
                if (Terms.Count == 0) return double.NaN;
                double sum = 0.0;
                for (int i = 0; i < Terms.Count; i++) sum += Terms[i].ContributionSquared;
                return Math.Sqrt(sum);
            }
        }

        /// <summary>U = k · u_c. NaN when the budget is undeclared.</summary>
        public double ExpandedUncertainty
        {
            get
            {
                double uc = CombinedStandardUncertainty;
                if (double.IsNaN(uc) || double.IsNaN(CoverageFactor)) return double.NaN;
                return Math.Abs(CoverageFactor) * uc;
            }
        }

        /// <summary>The dominant contributor, i.e. what to improve first. Null when
        /// the budget is empty — there is nothing to rank.</summary>
        public UncertaintyTerm DominantTerm
        {
            get
            {
                UncertaintyTerm best = null;
                for (int i = 0; i < Terms.Count; i++)
                    if (best == null || Terms[i].ContributionSquared > best.ContributionSquared) best = Terms[i];
                return best;
            }
        }

        /// <summary>Fraction of the combined variance carried by one term (0..1).</summary>
        public double ShareOfVariance(UncertaintyTerm term)
        {
            double uc2 = 0.0;
            for (int i = 0; i < Terms.Count; i++) uc2 += Terms[i].ContributionSquared;
            if (uc2 <= 0.0 || term == null) return double.NaN;
            return term.ContributionSquared / uc2;
        }

        /// <summary>A plain-text record, the format this app prints and a lab can paste
        /// into a report. Every line states either a measured fact or an absence.</summary>
        public string ToReportText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("RF MEASUREMENT RECORD");
            sb.AppendLine("=====================");
            sb.AppendLine("Measurand      : " + (string.IsNullOrEmpty(Measurand) ? "(unnamed)" : Measurand));
            sb.AppendLine("Value          : " + FormatValue());
            sb.AppendLine("Acquired (UTC) : " + Conditions.AcquiredUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("CONDITIONS");
            sb.AppendLine("  Instrument   : " + OrAbsent(Conditions.Instrument));
            sb.AppendLine("  Serial       : " + OrAbsent(Conditions.InstrumentSerial));
            sb.AppendLine("  Calibration  : " + OrAbsent(Conditions.CalibrationOf));
            sb.AppendLine("  Cal due (UTC): " + OrAbsent(Conditions.CalibrationDueUtc));
            sb.AppendLine("  Temperature  : " + (double.IsNaN(Conditions.TemperatureC)
                ? "(not recorded)" : Conditions.TemperatureC.ToString("F1", CultureInfo.InvariantCulture) + " degC"));
            sb.AppendLine("  Humidity     : " + (double.IsNaN(Conditions.HumidityPct)
                ? "(not recorded)" : Conditions.HumidityPct.ToString("F0", CultureInfo.InvariantCulture) + " %RH"));
            sb.AppendLine("  Operator     : " + OrAbsent(Conditions.Operator));
            sb.AppendLine("  Laboratory   : " + OrAbsent(Conditions.Laboratory));
            if (!string.IsNullOrEmpty(Conditions.Notes))
                sb.AppendLine("  Notes        : " + Conditions.Notes);
            sb.AppendLine();
            if (Terms.Count == 0)
            {
                sb.AppendLine("UNCERTAINTY");
                sb.AppendLine("  NOT DECLARED. No uncertainty terms were supplied, so this value");
                sb.AppendLine("  carries no stated confidence interval. Do not present it as an");
                sb.AppendLine("  accredited measurement.");
            }
            else
            {
                sb.AppendLine("UNCERTAINTY BUDGET (GUM, u_c = sqrt(sum((c*u)^2)))");
                for (int i = 0; i < Terms.Count; i++)
                {
                    UncertaintyTerm t = Terms[i];
                    double c = t.Sensitivity * t.StandardUncertainty;
                    sb.AppendLine("  " + (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(2) + ". "
                        + Pad(t.Quantity) + " u=" + Fmt(t.StandardUncertainty) + " " + t.Unit
                        + "  c=" + Fmt(t.Sensitivity)
                        + "  c*u=" + Fmt(c) + " " + Unit
                        + " (" + Fmt(100.0 * ShareOfVariance(t)) + " % of variance)");
                    if (!string.IsNullOrEmpty(t.Distribution) || !string.IsNullOrEmpty(t.Source))
                        sb.AppendLine("      " + OrAbsent(t.Distribution) + " · " + OrAbsent(t.Source));
                }
                sb.AppendLine();
                sb.AppendLine("  Combined u_c    : " + Fmt(CombinedStandardUncertainty) + " " + Unit);
                sb.AppendLine("  Coverage k      : " + Fmt(CoverageFactor)
                    + "  (a stated convention, not a property of this data)");
                sb.AppendLine("  Expanded U      : " + Fmt(ExpandedUncertainty) + " " + Unit
                    + "   -> " + ResultWithUncertainty());
                UncertaintyTerm dom = DominantTerm;
                if (dom != null)
                    sb.AppendLine("  Largest term    : " + dom.Quantity
                        + " (" + Fmt(100.0 * ShareOfVariance(dom)) + " % of variance) — improve this first.");
            }
            return sb.ToString();
        }

        /// <summary>"value ± U unit" — or an explicit refusal when there is no budget.</summary>
        public string ResultWithUncertainty()
        {
            if (double.IsNaN(Value)) return "(no value)";
            if (double.IsNaN(ExpandedUncertainty))
                return FormatValue() + " (uncertainty not declared)";
            return FormatValue() + " +/- " + ExpandedUncertainty.ToString("G6", CultureInfo.InvariantCulture)
                + " " + Unit + " (k=" + CoverageFactor.ToString("G3", CultureInfo.InvariantCulture) + ")";
        }

        private string FormatValue()
        {
            if (double.IsNaN(Value)) return "(not measured)";
            return Value.ToString("G9", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(Unit) ? "" : " " + Unit);
        }

        private static string Fmt(double v)
        {
            if (double.IsNaN(v)) return "n/a";
            return v.ToString("G6", CultureInfo.InvariantCulture);
        }

        private static string OrAbsent(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? "(not recorded)" : s;
        }

        private static string Pad(string s)
        {
            string t = string.IsNullOrEmpty(s) ? "(unnamed)" : s;
            return t.Length >= 34 ? t : t.PadRight(34);
        }
    }

    /// <summary>
    /// Sweep statistics that feed a Type A uncertainty term. Kept in Core, not in
    /// the dialog, so the arithmetic is testable: a Type A term is the standard
    /// deviation of the observed values divided by sqrt(n), and the mean that goes
    /// with it is the reported value. Non-finite samples are excluded, never counted
    /// as zero — a hole in the sweep is an absence, not a measurement.
    /// </summary>
    public static class RfSweepStatistics
    {
        /// <summary>Mean of the finite samples. NaN when there is none.</summary>
        public static double Mean(double[] values)
        {
            double sum = 0.0;
            int n = 0;
            if (values != null)
                for (int i = 0; i < values.Length; i++)
                {
                    if (double.IsNaN(values[i]) || double.IsInfinity(values[i])) continue;
                    sum += values[i];
                    n++;
                }
            return n == 0 ? double.NaN : sum / n;
        }

        /// <summary>Sample standard deviation (n-1 denominator) of the finite samples.
        /// NaN for fewer than two samples: one point cannot show scatter.</summary>
        public static double SampleStandardDeviation(double[] values)
        {
            double mean = Mean(values);
            if (double.IsNaN(mean)) return double.NaN;
            double ss = 0.0;
            int n = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i])) continue;
                double d = values[i] - mean;
                ss += d * d;
                n++;
            }
            return n < 2 ? double.NaN : Math.Sqrt(ss / (n - 1));
        }

        /// <summary>Count of finite samples.</summary>
        public static int FiniteCount(double[] values)
        {
            int n = 0;
            if (values == null) return 0;
            for (int i = 0; i < values.Length; i++)
                if (!double.IsNaN(values[i]) && !double.IsInfinity(values[i])) n++;
            return n;
        }

        /// <summary>
        /// The Type A term for a sweep, or null when the data cannot support one
        /// (fewer than two points, or no scatter information at all).
        /// </summary>
        public static UncertaintyTerm TypeATerm(string quantity, double[] values, string unit)
        {
            int n = FiniteCount(values);
            double s = SampleStandardDeviation(values);
            if (n < 2 || double.IsNaN(s)) return null;
            return UncertaintyTerm.FromRepeatedMeasurements(quantity, s, n, unit);
        }

        /// <summary>|S11| in dB for every frequency point of a 1-or-more port set.
        /// A value at or below 1e-12 is reported as -240 dB (the float floor)
        /// rather than -Infinity, so downstream means stay finite.</summary>
        public static double[] ReflectionMagnitudeDb(SParameterSet set)
        {
            if (set == null || set.FreqHz == null) return null;
            int n = set.FreqHz.Length;
            if (n < 1 || set.S == null || set.S.GetLength(0) < n) return null;
            var o = new double[n];
            for (int i = 0; i < n; i++)
            {
                double m = set.S[i, 0, 0].Magnitude;
                o[i] = m <= 1e-12 ? -240.0 : 20.0 * Math.Log10(m);
            }
            return o;
        }
    }

    /// <summary>
    /// Uncertainty models for the RF quantities this app reports. The numbers are
    /// datasheet-derived Type B terms stated as such; nothing here is a claim about
    /// a specific instrument. A caller with a calibration certificate supplies its
    /// own terms and this helper is not used.
    /// </summary>
    public static class RfUncertainty
    {
        /// <summary>
        /// Return-loss uncertainty for a given measured |S11|: dB = -20·log10|S11|, so
        /// c = d(dB)/d|S11| = -20/(ln10 · |S11|). A magnitude uncertainty u(|S11|)
        /// therefore becomes u(dB) = 20·u/(ln10·|S11|), which is why return loss near
        /// a match is so sensitive: at |S11| = 0.01 the amplification is ~869x.
        /// This is the honest reason a "40 dB return loss" reading needs a good VNA.
        /// </summary>
        public static UncertaintyTerm ReturnLossFromMagnitude(double s11Magnitude, double magnitudeUncertainty)
        {
            double mag = Math.Abs(s11Magnitude);
            if (mag < 1e-12) mag = 1e-12;   // the coefficient is singular at a perfect match
            return new UncertaintyTerm
            {
                Quantity = "S11 magnitude -> return loss",
                StandardUncertainty = Math.Abs(magnitudeUncertainty),
                Unit = "linear",
                Sensitivity = 20.0 / (Math.Log(10.0) * mag),
                Distribution = "normal",
                Source = "c = 20/(ln10*|S11|) at |S11|=" + mag.ToString("G4", CultureInfo.InvariantCulture)
            };
        }

        /// <summary>
        /// Impedance uncertainty from a reflection measurement: with Gamma known,
        /// Z = Z0(1+Gamma)/(1-Gamma), and dZ/dGamma = 2Z0/(1-Gamma)^2. Large |Gamma|
        /// (a load far from Z0) therefore inflates the impedance uncertainty quadratically.
        /// </summary>
        public static UncertaintyTerm ImpedanceFromGamma(double gammaMagnitude, double z0, double gammaUncertainty)
        {
            double g = Math.Abs(gammaMagnitude);
            if (g >= 1.0) g = 0.999999;     // the transform is singular at |Gamma| = 1
            double denom = 1.0 - g;
            return new UncertaintyTerm
            {
                Quantity = "Gamma -> impedance",
                StandardUncertainty = Math.Abs(gammaUncertainty),
                Unit = "linear",
                Sensitivity = 2.0 * Math.Abs(z0) / (denom * denom),
                Distribution = "normal",
                Source = "c = 2*Z0/(1-|Gamma|)^2 at |Gamma|=" + g.ToString("G4", CultureInfo.InvariantCulture)
            };
        }

        /// <summary>
        /// Insertion loss from two power readings: IL(dB) = 10·log10(P_in/P_out).
        /// A level uncertainty in dB simply adds in quadrature (c = 1 per reading),
        /// which is why an IL budget is the sum of the two power-accuracy terms.
        /// </summary>
        public static UncertaintyTerm InsertionLossFromLevels(double levelUncertaintyDb, string which)
        {
            return new UncertaintyTerm
            {
                Quantity = which + " level accuracy",
                StandardUncertainty = Math.Abs(levelUncertaintyDb),
                Unit = "dB",
                Sensitivity = 1.0,
                Distribution = "rectangular",
                Source = "power-meter / receiver level accuracy (Type B)"
            };
        }

        /// <summary>
        /// A rectangular Type B term from a datasheet accuracy statement of the form
        /// "+/- a % of reading", converted to standard uncertainty a/sqrt(3).
        /// </summary>
        public static UncertaintyTerm FromDatasheetPercent(string quantity, double percentOfFullScale, double fullScale, string unit)
        {
            double halfWidth = Math.Abs(percentOfFullScale) / 100.0 * Math.Abs(fullScale);
            UncertaintyTerm t = UncertaintyTerm.FromRectangular(quantity, halfWidth, unit, "datasheet, +/- "
                + percentOfFullScale.ToString("G4", CultureInfo.InvariantCulture) + " % FS");
            return t;
        }
    }
}
