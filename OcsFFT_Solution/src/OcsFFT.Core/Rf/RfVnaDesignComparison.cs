// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaDesignComparison.cs
// ---------------------------------------------------------------------
// Design versus reality: the step that turns this from a calculator into
// a laboratory.
//
// A student designs a filter in ADS, a PhD candidate simulates an
// antenna in HFSS, an engineer models a matching network in a
// spreadsheet. Every one of them exports a .s2p and then asks the same
// two questions:
//
//   1. Does my board do what my model said it would?
//   2. Where exactly does it stop doing that?
//
// This answers both, and it answers them honestly. The hard part is not
// the subtraction; it is refusing to compare numbers that are not
// comparable:
//
//   * The two sets almost never share a frequency grid. Comparing by
//     INDEX (point 5 vs point 5) silently compares 1.01 GHz with
//     1.09 GHz and reports a design error that is really a grid error.
//   * A model usually spans more band than the measurement did, or the
//     other way round. Overlap only, and say how much was dropped.
//   * Saying "the model is 1.2 dB optimistic at 2 GHz" is a number.
//     Saying WHERE the design stops meeting a spec is a diagnosis.
//
// Nothing here interpolates the measurement. A measurement is what it
// is; a model can be sampled anywhere. So the MODEL is interpolated
// onto the measured grid, and that direction is stated in the result.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>One frequency where model and measurement were both known.</summary>
    public sealed class VnaComparisonPoint
    {
        public double FreqHz;
        /// <summary>The model's value, sampled onto the measured grid.</summary>
        public Complex Model11, Model21, Model12, Model22;
        /// <summary>The measured value, untouched.</summary>
        public Complex Measured11, Measured21, Measured12, Measured22;
        /// <summary>Measured minus model, in dB, for S11 and S21 (NaN when either is zero).</summary>
        public double S11DbDelta, S21DbDelta;
        /// <summary>Magnitude of the complex difference (linear).</summary>
        public double S11ComplexDelta, S21ComplexDelta;
    }

    /// <summary>Which quantity is being held to a limit.</summary>
    public enum VnaComparisonMetric
    {
        /// <summary>|S11| in dB, more negative is better.</summary>
        S11Db,
        /// <summary>|S21| in dB, more positive is better.</summary>
        S21Db
    }

    /// <summary>What the comparison found.</summary>
    public sealed class VnaComparisonReport
    {
        public List<VnaComparisonPoint> Points = new List<VnaComparisonPoint>();

        /// <summary>How many measured points had a model value at that frequency.</summary>
        public int OverlappingPoints;
        /// <summary>Measured frequencies the model did not cover, and how far outside it was.</summary>
        public int MeasuredOutsideModel;
        public List<string> OutsideModel = new List<string>();
        /// <summary>Measured frequencies dropped because the model did not bracket them.</summary>
        public int ModelCouldNotInterpolate;

        /// <summary>Worst |S11| error in dB, and where.</summary>
        public double WorstS11DbDelta;
        public double WorstS11FreqHz;
        /// <summary>Worst |S21| error in dB, and where.</summary>
        public double WorstS21DbDelta;
        public double WorstS21FreqHz;

        /// <summary>Mean error, which is what a "the model is optimistic by" claim rests on.</summary>
        public double MeanS11DbDelta;
        public double MeanS21DbDelta;

        /// <summary>True when the two sets cover the same band and grid closely enough to compare.</summary>
        public bool Comparable;

        /// <summary>Why the comparison was refused, when it was.</summary>
        public string RefusalReason = "";

        /// <summary>How the model was sampled (always interpolated onto the measured grid).</summary>
        public string SamplingNote = "";

        public string Summary = "";
    }

    /// <summary>Where a design stops meeting a limit, and for how long.</summary>
    public sealed class VnaComplianceBand
    {
        public double StartHz, StopHz;
        /// <summary>True when the metric was INSIDE its limit over this band.</summary>
        public bool Passes;
        /// <summary>Worst value seen in the band (the most negative for S11, the lowest for S21).</summary>
        public double WorstValue;
        public double WorstFreqHz;
        /// <summary>Which side of the comparison this band describes.</summary>
        public string Source = "";
    }

    public static class RfVnaDesignComparison
    {
        /// <summary>
        /// Compare a simulated/model set against a measured one.
        ///
        /// <paramref name="maxModelGapHz"/> is the largest gap between model
        /// points that may be interpolated across. A model sampled every
        /// 10 MHz must not be interpolated over a 1 GHz hole; that would
        /// invent a model where none exists.
        /// </summary>
        public static VnaComparisonReport Compare(
            SParameterSet measured, SParameterSet model, double maxModelGapHz)
        {
            if (measured == null) throw new ArgumentNullException("measured");
            if (model == null) throw new ArgumentNullException("model");
            if (!(maxModelGapHz > 0.0))
                throw new ArgumentOutOfRangeException("maxModelGapHz",
                    "A comparison must state how far the model may be interpolated. "
                    + "Without it, a sparse model would be read as a smooth one.");

            var report = new VnaComparisonReport();
            report.SamplingNote = "The MODEL was interpolated onto the measured grid; the measurement "
                + "was never interpolated, so every compared value is a real measured point.";

            if (measured.Ports < 1 || model.Ports < 1)
            {
                report.RefusalReason = "One of the two sets has no ports.";
                report.Summary = report.RefusalReason;
                return report;
            }
            if (measured.Ports != model.Ports)
            {
                report.RefusalReason = string.Format(CultureInfo.InvariantCulture,
                    "The measurement has {0} port(s) and the model has {1}. Comparing them would "
                    + "pair S-parameters that do not mean the same thing.",
                    measured.Ports, model.Ports);
                report.Summary = report.RefusalReason;
                return report;
            }

            double modelMin = model.FreqHz[0], modelMax = model.FreqHz[model.FreqHz.Length - 1];
            // RFA-05 (RF audit): NaN start, not 0.00 — DbDelta is NaN when a null is present
            // on either side, and a fabricated 0 would surface as "worst 0.00 dB at 0 Hz".
            double worst11 = double.NaN, worst21 = double.NaN;
            double sum11 = 0.0, sum21 = 0.0;
            int count11 = 0, count21 = 0;

            for (int i = 0; i < measured.FreqHz.Length; i++)
            {
                double f = measured.FreqHz[i];
                if (f < modelMin || f > modelMax)
                {
                    report.MeasuredOutsideModel++;
                    if (report.OutsideModel.Count < 8)
                        report.OutsideModel.Add(FormatHz(f) + " is outside the model's "
                            + FormatHz(modelMin) + " .. " + FormatHz(modelMax));
                    continue;
                }

                Complex m11, m21, m12, m22;
                if (!TryInterpolate(model, f, maxModelGapHz, out m11, out m21, out m12, out m22))
                {
                    report.ModelCouldNotInterpolate++;
                    continue;
                }

                var point = new VnaComparisonPoint
                {
                    FreqHz = f,
                    Model11 = m11, Model21 = m21, Model12 = m12, Model22 = m22,
                    Measured11 = measured.S[i, 0, 0],
                    Measured21 = measured.Ports > 1 ? measured.S[i, 1, 0] : Complex.Zero,
                    Measured12 = measured.Ports > 1 ? measured.S[i, 0, 1] : Complex.Zero,
                    Measured22 = measured.Ports > 1 ? measured.S[i, 1, 1] : Complex.Zero
                };
                point.S11DbDelta = DbDelta(point.Measured11, m11);
                point.S21DbDelta = measured.Ports > 1 ? DbDelta(point.Measured21, m21) : double.NaN;
                point.S11ComplexDelta = (point.Measured11 - m11).Magnitude;
                point.S21ComplexDelta = measured.Ports > 1 ? (point.Measured21 - m21).Magnitude : double.NaN;
                report.Points.Add(point);
                report.OverlappingPoints++;

                if (!double.IsNaN(point.S11DbDelta))
                {
                    sum11 += point.S11DbDelta;
                    count11++;
                    if (double.IsNaN(worst11) || Math.Abs(point.S11DbDelta) > Math.Abs(worst11))
                    {
                        worst11 = point.S11DbDelta;
                        report.WorstS11FreqHz = f;
                    }
                }
                if (!double.IsNaN(point.S21DbDelta))
                {
                    sum21 += point.S21DbDelta;
                    count21++;
                    if (double.IsNaN(worst21) || Math.Abs(point.S21DbDelta) > Math.Abs(worst21))
                    {
                        worst21 = point.S21DbDelta;
                        report.WorstS21FreqHz = f;
                    }
                }
            }

            report.WorstS11DbDelta = worst11;
            report.WorstS21DbDelta = worst21;
            report.MeanS11DbDelta = count11 > 0 ? sum11 / count11 : double.NaN;
            report.MeanS21DbDelta = count21 > 0 ? sum21 / count21 : double.NaN;
            report.Comparable = report.OverlappingPoints >= 2;

            if (!report.Comparable)
            {
                report.RefusalReason = report.MeasuredOutsideModel > 0
                    ? "The two sets do not overlap in frequency, so there is nothing to compare. "
                      + "A model at 1-2 GHz says nothing about a measurement at 3-4 GHz."
                    : "Fewer than two measured points had a model value, so no comparison was possible.";
            }

            report.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} of {1} measured point(s) compared. {2} {3}{4}",
                report.OverlappingPoints, measured.FreqHz.Length,
                report.Comparable
                    ? string.Format(CultureInfo.InvariantCulture,
                        "{0} {1}",
                        count21 > 0
                            ? string.Format(CultureInfo.InvariantCulture,
                                "S21 differs by {0:F2} dB on average (worst {1:F2} dB at {2});",
                                report.MeanS21DbDelta, report.WorstS21DbDelta, FormatHz(report.WorstS21FreqHz))
                            : "no measured point had a finite S21 dB delta (a null was present on one side);",
                        count11 > 0
                            ? string.Format(CultureInfo.InvariantCulture,
                                "S11 by {0:F2} dB on average (worst {1:F2} dB at {2}).",
                                report.MeanS11DbDelta, report.WorstS11DbDelta, FormatHz(report.WorstS11FreqHz))
                            : "no measured point had a finite S11 dB delta (a null was present on one side).")
                    : report.RefusalReason,
                report.MeasuredOutsideModel > 0
                    ? report.MeasuredOutsideModel + " point(s) fell outside the model's band."
                    : "",
                report.ModelCouldNotInterpolate > 0
                    ? " " + report.ModelCouldNotInterpolate + " point(s) skipped: the model's grid had a gap."
                    : "");
            return report;
        }

        /// <summary>
        /// Measured minus model in dB. Positive means the hardware did better
        /// than the model predicted.
        ///
        /// NaN when either side is effectively zero, because "20*log10(0/0)"
        /// is not a design error, it is an undefined ratio. Reporting 0 here
        /// would be a lie; reporting a huge number would be a worse one.
        /// </summary>
        public static double DbDelta(Complex measured, Complex model)
        {
            double m = measured.Magnitude, d = model.Magnitude;
            if (m < 1e-12 || d < 1e-12) return double.NaN;
            return 20.0 * Math.Log10(m / d);
        }

        /// <summary>
        /// Find the bands where a metric meets (or fails) a limit, for BOTH
        /// the model and the measurement.
        ///
        /// This is the part that turns numbers into a diagnosis. "S11 < -10 dB
        /// from 1.8 to 2.2 GHz in the model, but only 1.9 to 2.1 GHz on the
        /// board" is a sentence an engineer can act on; the same data as a
        /// table of point-wise errors is not.
        /// </summary>
        public static List<VnaComplianceBand> Compliance(
            SParameterSet set, VnaComparisonMetric metric, double limit, string source)
        {
            if (set == null) throw new ArgumentNullException("set");
            var bands = new List<VnaComplianceBand>();
            if (set.FreqHz == null || set.FreqHz.Length == 0) return bands;

            bool inBand = false;
            var current = new VnaComplianceBand { Source = source };
            bool first = true;
            for (int i = 0; i < set.FreqHz.Length; i++)
            {
                Complex v = set.S[i, 0, 0];
                if (metric == VnaComparisonMetric.S21Db)
                {
                    if (set.Ports < 2) continue;
                    v = set.S[i, 1, 0];
                }
                double mag = v.Magnitude;
                if (mag < 1e-12 && metric == VnaComparisonMetric.S21Db) { mag = 1e-12; }
                double value = 20.0 * Math.Log10(Math.Max(mag, 1e-12));
                bool passes = metric == VnaComparisonMetric.S11Db ? value <= limit : value >= limit;

                if (first)
                {
                    current.StartHz = set.FreqHz[i];
                    current.Passes = passes;
                    current.WorstValue = value;
                    current.WorstFreqHz = set.FreqHz[i];
                    inBand = true;
                    first = false;
                    continue;
                }

                if (passes == current.Passes)
                {
                    if ((metric == VnaComparisonMetric.S11Db && value < current.WorstValue)
                        || (metric == VnaComparisonMetric.S21Db && value < current.WorstValue))
                    {
                        current.WorstValue = value;
                        current.WorstFreqHz = set.FreqHz[i];
                    }
                }
                else
                {
                    current.StopHz = set.FreqHz[i];
                    bands.Add(current);
                    current = new VnaComplianceBand
                    {
                        Source = source,
                        StartHz = set.FreqHz[i],
                        Passes = passes,
                        WorstValue = value,
                        WorstFreqHz = set.FreqHz[i]
                    };
                }
                inBand = true;
            }
            if (inBand)
            {
                current.StopHz = set.FreqHz[set.FreqHz.Length - 1];
                bands.Add(current);
            }
            return bands;
        }

        /// <summary>
        /// Sample the model at one measured frequency.
        ///
        /// Linear interpolation on the real and imaginary parts, which is
        /// what every VNA comparison tool does and what the caller's gap
        /// limit is there to keep honest. Returns false rather than
        /// extrapolating: a model has no opinion outside its own band.
        /// </summary>
        private static bool TryInterpolate(SParameterSet model, double f, double maxGapHz,
            out Complex s11, out Complex s21, out Complex s12, out Complex s22)
        {
            s11 = s21 = s12 = s22 = Complex.Zero;
            double[] fr = model.FreqHz;
            if (fr.Length < 2) return false;

            int hi = -1;
            for (int i = 0; i < fr.Length; i++)
                if (fr[i] >= f) { hi = i; break; }
            if (hi < 0) return false;

            // An exact hit on a model point needs no interpolation. Without
            // this, the model's FIRST frequency was rejected (hi == 0) and a
            // measured point sitting exactly on it was reported as
            // uninterpolatable — a legitimate band edge discarded as a gap.
            if (fr[hi] == f)
            {
                s11 = model.S[hi, 0, 0];
                if (model.Ports > 1)
                {
                    s21 = model.S[hi, 1, 0];
                    s12 = model.S[hi, 0, 1];
                    s22 = model.S[hi, 1, 1];
                }
                return true;
            }
            if (hi == 0) return false;

            double f0 = fr[hi - 1], f1 = fr[hi];
            if (f1 - f0 > maxGapHz) return false;
            if (f1 <= f0) return false;

            double t = (f - f0) / (f1 - f0);
            s11 = Lerp(model.S[hi - 1, 0, 0], model.S[hi, 0, 0], t);
            if (model.Ports > 1)
            {
                s21 = Lerp(model.S[hi - 1, 1, 0], model.S[hi, 1, 0], t);
                s12 = Lerp(model.S[hi - 1, 0, 1], model.S[hi, 0, 1], t);
                s22 = Lerp(model.S[hi - 1, 1, 1], model.S[hi, 1, 1], t);
            }
            return true;
        }

        private static Complex Lerp(Complex a, Complex b, double t)
        {
            return new Complex(a.Real + (b.Real - a.Real) * t, a.Imaginary + (b.Imaginary - a.Imaginary) * t);
        }

        private static string FormatHz(double hz)
        {
            if (double.IsNaN(hz)) return "n/a";
            if (hz >= 1e9) return (hz / 1e9).ToString("G4", CultureInfo.InvariantCulture) + " GHz";
            if (hz >= 1e6) return (hz / 1e6).ToString("G4", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("G4", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("G4", CultureInfo.InvariantCulture) + " Hz";
        }
    }
}
