// =====================================================================
// ENF OcsFFT — Core / Rf / RfChartGeometry.cs
// ---------------------------------------------------------------------
// The arithmetic behind the VNA window's two drawings, kept out of the
// window so it can be tested without a screen.
//
// Two decisions live here, and both of them are the kind that go wrong
// quietly:
//
//   1. SCALING. A real load sits at |Gamma| = 0.9 to 1.0. A Smith chart
//      fixed to the unit circle therefore draws an antenna as a ring
//      hugging the rim, and a fixed-radius plot at |Gamma| = 0.33 draws
//      it as three pixels. The grid is scaled out until the whole track
//      fits, with |Gamma| = 1 drawn explicitly so the reader still knows
//      where the absolute reference is.
//
//   2. SERIES LABELS. A corrected trace and a corrected-and-certified
//      trace must never look the same, because the difference between
//      them is the difference between a measurement and a guess.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>Which side of the calibration a plotted point came from.</summary>
    public enum RfTraceKind
    {
        RawReflection,
        CalReflection,
        RawTransmission,
        CalTransmission
    }

    /// <summary>One plotted series: a label, the numbers, and what they are.</summary>
    public sealed class RfTrace
    {
        public string Label = "";
        public double[] FreqHz = new double[0];
        public Complex[] Values = new Complex[0];
        public RfTraceKind Kind;
    }

    /// <summary>Where a reflection coefficient lands on the drawing.</summary>
    public struct SmithPoint
    {
        public double X;
        public double Y;
        public SmithPoint(double x, double y) { X = x; Y = y; }
    }

    /// <summary>
    /// The mapping from Gamma to pixels. Built once per drawing from the
    /// canvas size and the data, so the same numbers produce the same
    /// picture no matter who asks.
    /// </summary>
    public sealed class SmithMap
    {
        public double CenterX;
        public double CenterY;
        /// <summary>Pixels per unit of |Gamma|.</summary>
        public double Scale;
        /// <summary>The largest |Gamma| that had to be shown.</summary>
        public double Needed;

        /// <summary>
        /// Fit the plot to the data. <paramref name="halfExtent"/> is the
        /// smallest half-size of the drawing area in pixels.
        ///
        /// The floor is |Gamma| = 1.02, never less: shrinking the reference
        /// out of view would let two loads look equally distant from the
        /// centre when they are not.
        /// </summary>
        public static SmithMap Fit(double widthPx, double heightPx, double neededMagnitude)
        {
            double half = Math.Min(widthPx, heightPx) * 0.47;
            if (!(half > 1.0)) half = 100.0;
            double need = neededMagnitude > 1.02 ? neededMagnitude : 1.02;
            if (double.IsNaN(need) || double.IsInfinity(need)) need = 1.02;
            var m = new SmithMap
            {
                CenterX = widthPx * 0.5,
                CenterY = heightPx * 0.5,
                Needed = need
            };
            m.Scale = half / (need * 1.04);
            return m;
        }

        public SmithPoint Project(Complex gamma)
        {
            return new SmithPoint(CenterX + gamma.Real * Scale, CenterY - gamma.Imaginary * Scale);
        }

        /// <summary>True when the point is inside the drawn box, with margin.</summary>
        public bool Fits(Complex gamma)
        {
            SmithPoint p = Project(gamma);
            double half = Scale * Needed;
            return p.X >= CenterX - half && p.X <= CenterX + half
                && p.Y >= CenterY - half && p.Y <= CenterY + half;
        }
    }

    /// <summary>Static helpers the window and the tests both call.</summary>
    public static class RfChartGeometry
    {
        /// <summary>
        /// The largest |Gamma| in the reflection traces, or 0 for none.
        /// Non-finite values are ignored rather than poisoning the scale.
        /// </summary>
        public static double NeededMagnitude(IEnumerable<RfTrace> traces)
        {
            double need = 0.0;
            if (traces == null) return need;
            foreach (RfTrace t in traces)
            {
                if (t == null || (t.Kind != RfTraceKind.RawReflection && t.Kind != RfTraceKind.CalReflection)) continue;
                for (int i = 0; i < t.Values.Length; i++)
                {
                    double m = t.Values[i].Magnitude;
                    if (double.IsNaN(m) || double.IsInfinity(m)) continue;
                    if (m > need) need = m;
                }
            }
            return need;
        }

        /// <summary>
        /// Loss in -dB, the way a return-loss curve is read: higher is
        /// better. A magnitude above 1 (an active or mismatched load) comes
        /// out NEGATIVE, which is the truth and is left visible rather than
        /// clamped to zero.
        /// </summary>
        public static double LossDb(Complex value)
        {
            double m = value.Magnitude;
            if (double.IsNaN(m)) return double.NaN;
            if (m <= 1e-12) return 240.0;
            return -20.0 * Math.Log10(m);
        }

        public static double[] LossDbSeries(Complex[] values)
        {
            var ys = new double[values == null ? 0 : values.Length];
            for (int i = 0; i < ys.Length; i++) ys[i] = LossDb(values[i]);
            return ys;
        }

        /// <summary>
        /// Short label for a legend, in words. Never just a colour: a
        /// colour-blind reader and a printed screenshot both need the text.
        /// </summary>
        public static string ShortLabel(RfTrace trace)
        {
            if (trace == null) return "";
            bool isS11 = trace.Kind == RfTraceKind.RawReflection || trace.Kind == RfTraceKind.CalReflection;
            string port = isS11 ? "S11 " : "S21 ";
            switch (trace.Kind)
            {
                case RfTraceKind.RawReflection:
                case RfTraceKind.RawTransmission: return port + "raw";
                default:
                    if (trace.Label.IndexOf("FAILED", StringComparison.Ordinal) >= 0) return port + "cal FAILED CHECK";
                    if (trace.Label.IndexOf("no check", StringComparison.Ordinal) >= 0
                        || trace.Label.IndexOf("NOT certified", StringComparison.Ordinal) >= 0) return port + "cal (uncertified)";
                    return port + "cal (certified)";
            }
        }

        /// <summary>
        /// Build the reflection series for one S11 sweep: the raw values
        /// when asked, and the calibrated ones where the calibration
        /// actually has terms.
        ///
        /// A frequency with no terms is LEFT OUT of the calibrated series.
        /// Interpolating between the neighbours that do have terms would
        /// draw a smooth curve through a region that was never calibrated,
        /// which is exactly how a gap becomes invisible.
        /// </summary>
        public static List<RfTrace> BuildReflectionTraces(
            VnaMeasuredPoint[] points, RfVnaCalibrationSession cal,
            bool includeRaw, bool includeCalibrated, out int uncalibratedPoints)
        {
            uncalibratedPoints = 0;
            var rawF = new List<double>(); var rawV = new List<Complex>();
            var calF = new List<double>(); var calV = new List<Complex>();
            bool certified = true, anyCheck = false;

            if (points != null)
                for (int i = 0; i < points.Length; i++)
                {
                    VnaMeasuredPoint p = points[i];
                    if (p == null || p.Absent) continue;
                    if (includeRaw) { rawF.Add(p.FreqHz); rawV.Add(p.Value); }
                    if (!includeCalibrated || cal == null || !cal.IsSolved) continue;
                    Complex c;
                    try
                    {
                        VnaCalPoint pt = cal.ApplyAt(p.FreqHz, p.Value, 0.25 * p.FreqHz, out c);
                        calF.Add(p.FreqHz); calV.Add(c);
                        if (pt.HasCheckStandard) { anyCheck = true; if (!pt.IsAcceptable) certified = false; }
                        else certified = false;
                    }
                    catch { uncalibratedPoints++; }
                }

            var traces = new List<RfTrace>();
            if (rawF.Count > 0)
                traces.Add(new RfTrace
                {
                    Label = "S11 raw", Kind = RfTraceKind.RawReflection,
                    FreqHz = rawF.ToArray(), Values = rawV.ToArray()
                });
            if (calF.Count > 0)
                traces.Add(new RfTrace
                {
                    Label = certified ? "S11 calibrated (certified)"
                          : anyCheck ? "S11 calibrated (CHECK FAILED)"
                          : "S11 calibrated (no check standard)",
                    Kind = RfTraceKind.CalReflection,
                    FreqHz = calF.ToArray(), Values = calV.ToArray()
                });
            return traces;
        }

        /// <summary>
        /// Build the transmission series for one S21 sweep. Same rule: no
        /// terms at a frequency means no point at that frequency.
        /// </summary>
        public static List<RfTrace> BuildTransmissionTraces(
            VnaMeasuredPoint[] points, RfVnaTransmissionCalibration cal,
            bool includeRaw, bool includeCalibrated, out int uncalibratedPoints)
        {
            uncalibratedPoints = 0;
            var rawF = new List<double>(); var rawV = new List<Complex>();
            var calF = new List<double>(); var calV = new List<Complex>();
            bool? padChecked = cal != null ? cal.LastCheckCertified : null;

            if (points != null)
                for (int i = 0; i < points.Length; i++)
                {
                    VnaMeasuredPoint p = points[i];
                    if (p == null || p.Absent) continue;
                    if (includeRaw) { rawF.Add(p.FreqHz); rawV.Add(p.Value); }
                    if (!includeCalibrated || cal == null || !cal.IsSolved) continue;
                    try
                    {
                        VnaTwoPortErrorTerms txTerms = cal.TermsAt(p.FreqHz, 0.25 * p.FreqHz);
                        if (txTerms == null) { uncalibratedPoints++; continue; }
                        Complex c = VnaErrorModel.ApplyTransmissionForward(txTerms, p.Value);
                        calF.Add(p.FreqHz); calV.Add(c);
                    }
                    catch { uncalibratedPoints++; }
                }

            var traces = new List<RfTrace>();
            if (rawF.Count > 0)
                traces.Add(new RfTrace
                {
                    Label = "S21 raw", Kind = RfTraceKind.RawTransmission,
                    FreqHz = rawF.ToArray(), Values = rawV.ToArray()
                });
            if (calF.Count > 0)
                traces.Add(new RfTrace
                {
                    Label = padChecked == true ? "S21 calibrated (pad-checked)"
                          : padChecked == false ? "S21 calibrated (PAD CHECK FAILED)"
                          : "S21 calibrated (NOT certified)",
                    Kind = RfTraceKind.CalTransmission,
                    FreqHz = calF.ToArray(), Values = calV.ToArray()
                });
            return traces;
        }
    }
}
