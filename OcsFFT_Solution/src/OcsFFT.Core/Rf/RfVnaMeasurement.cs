// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaMeasurement.cs
// ---------------------------------------------------------------------
// THE MEASUREMENT ENGINE: raw two-channel captures at a set of
// frequencies in, a calibrated S-parameter set out.
//
// This is the piece that turns the board's DAC/ADC pair into a VNA. The
// App side (HardwareSweepRunner) owns the wires, the settling and the
// buffers; this owns the physics and the arithmetic, and it has NO idea
// which board produced the samples. That separation is deliberate: a
// faster board with a wider link raises the frequency ceiling by
// producing different captures, and not one line here changes.
//
// THERE IS NO FREQUENCY LIMIT IN THIS FILE. Not a constant, not a guard,
// not a comment that says "up to". The only limit is Nyquist of the
// sample rate the capture was taken at, and that is a property of the
// device that filled the arrays — it arrives here as `sampleRateHz`.
//
// THE PHYSICAL PATHS, and what each one can honestly claim:
//
//   ReflPath  (one DAC + one ADC through a series reference resistor)
//     Measures the DUT's input impedance through a resistive divider.
//     Z is what the physics gives directly: Z = Rref*H/(1-H). Turning
//     that into a reflection coefficient is a definition, S11 = (Z-Z0)/(Z+Z0),
//     not an approximation. This is physically buildable with the
//     hardware the user has, and it yields real .s1p data.
//
//   ThruPath  (DAC on port 1, ADC on port 2)
//     Measures insertion gain and phase. Correctable for isolation and
//     tracking with a thru standard. Yields real S21.
//
// S11 FROM A TRANSMISSION MEASUREMENT IS NOT POSSIBLE ON THIS
// TOPOLOGY and this engine does not pretend otherwise: without a
// directional coupler or a VSWR bridge there is no wave to separate into
// incident and reflected. <see cref="Assembly"/> reports which of the four
// S-parameters each path can fill, and the rest stay absent.
//
// Uncertainty is reported per point, not assumed: the fit's own residual
// scatter becomes a Type A term (via RfMeasurementRecord), so a noisy
// capture produces wide error bars instead of false confidence.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>Which physical path produced a capture.</summary>
    public enum VnaMeasurementPath
    {
        /// <summary>DAC into a series Rref and the DUT, ADC across the DUT.</summary>
        ReflectionDivider = 0,
        /// <summary>DAC into port 1, ADC on port 2 (insertion).</summary>
        Transmission = 1
    }

    /// <summary>One frequency's raw capture, both channels, already
    /// calibrated for ADC gain/offset by the caller.</summary>
    public sealed class VnaRawCapture
    {
        public double FreqHz;
        /// <summary>The stimulus record (DAC reference, divider input, or port-1 incident).</summary>
        public double[] ChannelA;
        /// <summary>The response record (across the DUT, or port-2 output).</summary>
        public double[] ChannelB;
        /// <summary>The sample rate these arrays were captured at.</summary>
        public double SampleRateHz;
        /// <summary>Additional captures of the SAME point and settings. When present
        /// the engine averages their phasors before forming the ratio, which is
        /// what lowers the noise by sqrt(n). Set by the board runner; a
        /// single-capture caller leaves it null.</summary>
        public List<VnaRawCapture> Repeats;
    }

    /// <summary>One measured S-parameter point, with the provenance that makes
    /// it a measurement rather than a number.</summary>
    public sealed class VnaMeasuredPoint
    {
        public double FreqHz;
        public Complex Value;
        /// <summary>Which path measured it ("reflection-divider" / "transmission").</summary>
        public string Path = "";
        /// <summary>Fit residual (linear units of the measured ratio): how much
        /// the sine model failed to explain, i.e. the noise floor evidence.</summary>
        public double FitResidual;
        /// <summary>Number of samples in the fit.</summary>
        public int Samples;
        /// <summary>True when the fit was refused and the point is absent.</summary>
        public bool Absent;
        /// <summary>Why the point is absent, when it is.</summary>
        public string AbsentReason = "";
    }

    /// <summary>Everything one measurement produced, plus what it could not.</summary>
    public sealed class VnaMeasurementResult
    {
        public int Ports = 1;
        public double[] ReferenceOhms = new[] { 50.0 };
        /// <summary>Measured S11 per point (NaN where absent).</summary>
        public VnaMeasuredPoint[] S11 = new VnaMeasuredPoint[0];
        /// <summary>Measured S21 per point (NaN where absent).</summary>
        public VnaMeasuredPoint[] S21 = new VnaMeasuredPoint[0];
        /// <summary>Human-readable statement of which parameters this run could fill.</summary>
        public string Coverage = "";
        /// <summary>Every refusal accumulated during the run, in frequency order.</summary>
        public List<string> Refusals = new List<string>();

        /// <summary>Build a Touchstone set from whatever was actually measured.
        /// Absent points are not interpolated and not filled with a plausible
        /// value: a parameter with fewer points than the sweep is written with
        /// the points it has, and <see cref="Coverage"/> says so.</summary>
        public SParameterSet ToSParameterSet()
        {
            int n = 0;
            for (int i = 0; i < S11.Length; i++) if (S11[i] != null && !S11[i].Absent) n++;
            bool hasS21 = false;
            for (int i = 0; i < S21.Length; i++) if (S21[i] != null && !S21[i].Absent) hasS21 = true;

            if (n == 0)
            {
                throw new InvalidOperationException(
                    "No point in this run produced a finite S-parameter; there is nothing to write. " + Coverage);
            }

            var freq = new double[n];
            var set = new SParameterSet
            {
                Ports = hasS21 ? 2 : 1,
                RefZ = hasS21 ? new[] { ReferenceOhms[0], ReferenceOhms[0] } : new[] { ReferenceOhms[0] }
            };
            set.S = new Complex[n, set.Ports, set.Ports];
            int k = 0;
            for (int i = 0; i < S11.Length; i++)
            {
                if (S11[i] == null || S11[i].Absent) continue;
                freq[k] = S11[i].FreqHz;
                set.S[k, 0, 0] = S11[i].Value;
                if (hasS21 && S21 != null && i < S21.Length && S21[i] != null && !S21[i].Absent)
                    set.S[k, 1, 0] = S21[i].Value;
                k++;
            }
            set.FreqHz = freq;
            set.Comment = Coverage;
            return set;
        }

        /// <summary>The uncertainty budget for one point, as a GUM record. The
        /// Type A term is the fit residual; nothing else is invented.</summary>
        public RfMeasurementRecord ToRecord(int index, string measurand)
        {
            var rec = new RfMeasurementRecord
            {
                Measurand = measurand,
                Unit = "linear",
                Conditions = new MeasurementConditions()
            };
            VnaMeasuredPoint p = null;
            if (measurand != null && measurand.IndexOf("S21", StringComparison.OrdinalIgnoreCase) >= 0)
                p = S21 != null && index < S21.Length ? S21[index] : null;
            else
                p = S11 != null && index < S11.Length ? S11[index] : null;
            if (p == null || p.Absent) return rec;      // value stays NaN: not measured

            rec.Value = p.Value.Magnitude;
            rec.Conditions.Instrument = "DAC/ADC two-channel capture (" + p.Path + ")";
            rec.Conditions.Notes = string.Format(CultureInfo.InvariantCulture,
                "f = {0:G6} Hz, {1} samples, sine fit residual {2:G3}",
                p.FreqHz, p.Samples, p.FitResidual);
            if (p.Samples > 1 && p.FitResidual > 0.0)
            {
                // The residual is the standard deviation of what the sine model
                // did not explain, so it is a Type A estimate of the noise on
                // this ratio. Dividing by sqrt(n) is the standard error of the
                // fitted amplitude, not of a single sample.
                rec.Terms.Add(UncertaintyTerm.FromRepeatedMeasurements(
                    "sine-fit residual at this frequency", p.FitResidual, p.Samples, "linear"));
            }
            return rec;
        }
    }

    /// <summary>Solve amplitude and phase of a sinusoid in a captured record at a
    /// known frequency. This is FraAnalyzer's fit, exposed with its residual so
    /// the measurement can report how well the model explained the data.</summary>
    public static class VnaToneAnalyzer
    {
        /// <summary>Three-parameter sine fit y ~ A*sin(wt) + B*cos(wt) + C.
        /// Returns the complex amplitude (A - jB) so that a phase advance is a
        /// positive angle in the usual engineering convention, and the RMS of
        /// the residual. Throws only on input that cannot be fitted at all —
        /// a short or non-finite record is a refusal, not a zero.</summary>
        public static Complex Analyze(double freqHz, double sampleRateHz, double[] samples,
            out double residualRms)
        {
            residualRms = double.NaN;
            if (samples == null || samples.Length < 16)
                throw new ArgumentException("A capture needs at least 16 samples to fit a tone.");
            if (!(freqHz > 0) || double.IsNaN(freqHz) || double.IsInfinity(freqHz))
                throw new ArgumentException("The frequency must be positive and finite.");
            if (!(sampleRateHz > 0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentException("The sample rate must be positive and finite.");
            // The tone must be below Nyquist: above it the samples alias and the
            // fit would return the alias frequency's answer with full confidence.
            if (freqHz >= sampleRateHz * 0.5)
                throw new ArgumentException(string.Format(CultureInfo.InvariantCulture,
                    "The frequency {0:G6} Hz is at or above Nyquist ({1:G6} Hz) for this capture; "
                    + "a real sample stream cannot represent it.", freqHz, sampleRateHz * 0.5));
            if (!(samples.Length * freqHz / sampleRateHz >= 2.0))
                throw new ArgumentException("A capture needs at least two full cycles to fit a tone.");

            double w = 2.0 * Math.PI * freqHz;
            double ss = 0, cc = 0, sc = 0, s1 = 0, c1 = 0, n1 = 0;
            double sy = 0, cy = 0, yy = 0;
            for (int k = 0; k < samples.Length; k++)
            {
                double y = samples[k];
                if (double.IsNaN(y) || double.IsInfinity(y))
                    throw new ArgumentException("The capture contains a non-finite sample.");
                double s = Math.Sin(w * k / sampleRateHz);
                double c = Math.Cos(w * k / sampleRateHz);
                ss += s * s; cc += c * c; sc += s * c;
                s1 += s; c1 += c; n1 += 1.0;
                sy += s * y; cy += c * y; yy += y * y;
            }
            // 3x3 normal equations for [A, B, C]; C is the DC offset.
            double[,] m = { { ss, sc, s1 }, { sc, cc, c1 }, { s1, c1, n1 } };
            double[] b = { sy, cy, Sum(samples) };
            double[] sol;
            if (!Solve3(m, b, out sol))
                throw new ArgumentException("The fit system is singular for this capture (too few distinct samples).");
            // The complex amplitude convention e^{+jphi}: A*sin + B*cos with a
            // positive phase advance corresponds to (B - jA) in the e^{jwt}
            // convention the S-parameter world uses.
            double dc = sol[2];
            double ssResid = 0.0;
            for (int k = 0; k < samples.Length; k++)
            {
                double y = samples[k];
                double fit = sol[0] * Math.Sin(w * k / sampleRateHz) + sol[1] * Math.Cos(w * k / sampleRateHz) + dc;
                double e = y - fit;
                ssResid += e * e;
            }
            residualRms = Math.Sqrt(ssResid / samples.Length);
            // y = A*sin(wt) + B*cos(wt) is Re[(B - jA) * e^{+jwt}], so the
            // phasor is (B - jA) = amp * e^{-j*atan2(A,B)}... which is why the
            // phase is taken as atan2(-A, B): a signal that arrives LATER has a
            // more negative phase in the e^{+jwt} convention used by S-parameters.
            return new Complex(sol[1], -sol[0]);
        }

        private static double Sum(double[] v)
        {
            double s = 0;
            for (int i = 0; i < v.Length; i++) s += v[i];
            return s;
        }

        private static bool Solve3(double[,] a, double[] b, out double[] x)
        {
            int n = 3;
            x = new double[n];
            var m = (double[,])a.Clone();
            var r = (double[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int p = col;
                double best = Math.Abs(m[col, col]);
                for (int i = col + 1; i < n; i++)
                    if (Math.Abs(m[i, col]) > best) { best = Math.Abs(m[i, col]); p = i; }
                if (best < 1e-12) return false;
                if (p != col)
                {
                    for (int c = 0; c < n; c++) { double t = m[col, c]; m[col, c] = m[p, c]; m[p, c] = t; }
                    double tb = r[col]; r[col] = r[p]; r[p] = tb;
                }
                for (int i = col + 1; i < n; i++)
                {
                    double f = m[i, col] / m[col, col];
                    if (f == 0.0) continue;
                    for (int c = col; c < n; c++) m[i, c] -= f * m[col, c];
                    r[i] -= f * r[col];
                }
            }
            for (int i = n - 1; i >= 0; i--)
            {
                double s = r[i];
                for (int c = i + 1; c < n; c++) s -= m[i, c] * x[c];
                x[i] = s / m[i, i];
            }
            return true;
        }
    }

    /// <summary>
    /// Averaging across repeated captures.
    ///
    /// THE ONE THING TO GET RIGHT: average the PHASOR, not the magnitude and
    /// not the phase angle. Averaging phase angles wraps (179 and -179 average
    /// to 0, which is 180 degrees wrong), and averaging magnitudes throws away
    /// the noise cancellation that averaging exists to provide. The complex
    /// mean is the estimator with the 1/sqrt(n) standard error, and that is
    /// what this returns.
    ///
    /// The scatter is kept: the standard deviation of the individual phasors
    /// about their mean IS the evidence of how much averaging helped, and it
    /// becomes the Type A uncertainty of the result.
    /// </summary>
    public static class VnaAveraging
    {
        /// <summary>The complex mean of the captures, plus the per-capture scatter
        /// (standard deviation of the phasors about that mean, in linear units).</summary>
        public static Complex Mean(IList<Complex> phasors, out double scatterStdDev)
        {
            scatterStdDev = double.NaN;
            if (phasors == null || phasors.Count == 0)
                throw new ArgumentException("Averaging needs at least one capture.");
            Complex sum = Complex.Zero;
            for (int i = 0; i < phasors.Count; i++) sum += phasors[i];
            Complex mean = sum / phasors.Count;
            if (phasors.Count < 2) return mean;
            double ss = 0.0;
            for (int i = 0; i < phasors.Count; i++)
            {
                double d = (phasors[i] - mean).Magnitude;
                ss += d * d;
            }
            scatterStdDev = Math.Sqrt(ss / (phasors.Count - 1));
            return mean;
        }

        /// <summary>
        /// Averaged measurement of one point: average the two channels' phasors
        /// over the captures, then form the ratio. Averaging channels
        /// independently before the division is correct when the two captures are
        /// simultaneous (the board's ADCs are locked to one trigger), because the
        /// noise on each channel is what is being reduced.
        /// </summary>
        public static VnaMeasuredPoint AverageTransmission(IList<VnaRawCapture> captures)
        {
            if (captures == null || captures.Count == 0)
                throw new ArgumentException("Averaging needs at least one capture.");
            var aList = new List<Complex>(captures.Count);
            var bList = new List<Complex>(captures.Count);
            for (int i = 0; i < captures.Count; i++)
            {
                VnaRawCapture c = captures[i];
                double ra, rb;
                aList.Add(VnaToneAnalyzer.Analyze(c.FreqHz, c.SampleRateHz, c.ChannelA, out ra));
                bList.Add(VnaToneAnalyzer.Analyze(c.FreqHz, c.SampleRateHz, c.ChannelB, out rb));
            }
            double scatterA, scatterB;
            Complex a = Mean(aList, out scatterA);
            Complex b = Mean(bList, out scatterB);
            var p = new VnaMeasuredPoint
            {
                FreqHz = captures[0].FreqHz,
                Path = "transmission (averaged x" + captures.Count.ToString(CultureInfo.InvariantCulture) + ")",
                Samples = captures[0].ChannelA == null ? 0 : captures[0].ChannelA.Length * captures.Count
            };
            if (a.Magnitude < 1e-12)
            {
                p.Absent = true;
                p.AbsentReason = "the averaged stimulus carries no energy";
                return p;
            }
            // The scatter of the RATIO, expressed relative to its own magnitude:
            // that is the standard uncertainty of the averaged result.
            double relative = 0.0;
            if (!double.IsNaN(scatterA)) relative += (scatterA / a.Magnitude) * (scatterA / a.Magnitude);
            if (!double.IsNaN(scatterB)) relative += (scatterB / Math.Max(b.Magnitude, 1e-15)) * (scatterB / Math.Max(b.Magnitude, 1e-15));
            p.FitResidual = Math.Sqrt(relative);
            p.Value = b / a;
            p.Absent = false;
            return p;
        }
    }

    /// <summary>The measurement engine. Every public entry point takes raw
    /// captures and returns points with their provenance; nothing here knows
    /// the board, the band, or a ceiling.</summary>
    public static class RfVnaMeasurement
    {
        /// <summary>
        /// Reflection path: the transfer H = V_dut / V_in across a series
        /// resistor Rref, then Z = Rref*H/(1-H), then S11 = (Z-Z0)/(Z+Z0).
        /// The reference resistor is a physical component whose value the
        /// caller measured; it is NOT the Touchstone reference impedance,
        /// and conflating the two is the classic way to get a plausible
        /// wrong S11. Both appear in the signature for that reason.
        /// </summary>
        public static VnaMeasuredPoint MeasureReflection(VnaRawCapture capture, double referenceResistorOhms, double portImpedanceOhms)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var p = new VnaMeasuredPoint { FreqHz = capture.FreqHz, Path = "reflection-divider", Samples = capture.ChannelA == null ? 0 : capture.ChannelA.Length };
            try
            {
                double residA, residB;
                Complex a, b;
                int n = AnalyzeAveraged(capture, out a, out b, out residA, out residB);
                p.Samples = (capture.ChannelA == null ? 0 : capture.ChannelA.Length) * n;
                p.Path = n > 1 ? "reflection-divider (averaged x" + n.ToString(CultureInfo.InvariantCulture) + ")"
                               : "reflection-divider";
                if (a.Magnitude < 1e-12)
                {
                    p.Absent = true;
                    p.AbsentReason = "the stimulus channel carried no energy at this frequency";
                    return p;
                }
                p.FitResidual = Math.Max(residA / Math.Max(a.Magnitude, 1e-15), residB / Math.Max(b.Magnitude, 1e-15));

                // Z = Rref * H / (1 - H) with H = b/a.
                Complex h = b / a;
                Complex oneMinusH = Complex.One - h;
                if (oneMinusH.Magnitude < 1e-9)
                {
                    p.Absent = true;
                    p.AbsentReason = "H is ~1 (the DUT looks like an open); Z is ill-conditioned here";
                    return p;
                }
                Complex z = referenceResistorOhms * h / oneMinusH;

                // S11 from Z is a definition, not a fit.
                Complex z0 = new Complex(portImpedanceOhms, 0.0);
                p.Value = (z - z0) / (z + z0);
                p.Absent = false;
                return p;
            }
            catch (ArgumentException ex)
            {
                p.Absent = true;
                p.AbsentReason = ex.Message;
                return p;
            }
        }

        /// <summary>
        /// Transmission path: S21_raw = V_out / V_in. Calibration (isolation,
        /// tracking) is a separate step — this returns the raw ratio and its
        /// evidence, so an uncalibrated run is labelled uncalibrated rather
        /// than silently presented as corrected data.
        /// </summary>
        public static VnaMeasuredPoint MeasureTransmission(VnaRawCapture capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var p = new VnaMeasuredPoint { FreqHz = capture.FreqHz, Path = "transmission", Samples = capture.ChannelA == null ? 0 : capture.ChannelA.Length };
            try
            {
                double residA, residB;
                Complex a, b;
                int n = AnalyzeAveraged(capture, out a, out b, out residA, out residB);
                p.Samples = (capture.ChannelA == null ? 0 : capture.ChannelA.Length) * n;
                p.Path = n > 1 ? "transmission (averaged x" + n.ToString(CultureInfo.InvariantCulture) + ")"
                               : "transmission";
                if (a.Magnitude < 1e-12)
                {
                    p.Absent = true;
                    p.AbsentReason = "the stimulus channel carried no energy at this frequency";
                    return p;
                }
                p.FitResidual = Math.Max(residA / Math.Max(a.Magnitude, 1e-15), residB / Math.Max(b.Magnitude, 1e-15));
                p.Value = b / a;
                p.Absent = false;
                return p;
            }
            catch (ArgumentException ex)
            {
                p.Absent = true;
                p.AbsentReason = ex.Message;
                return p;
            }
        }

        /// <summary>
        /// Assemble a run: reflection captures give S11, transmission captures
        /// give S21, and whatever is missing is stated. The two lists are
        /// matched by frequency, so a user who measures only reflection gets a
        /// 1-port set rather than a 2-port set padded with invented data.
        /// </summary>
        public static VnaMeasurementResult Assembly(
            IList<VnaRawCapture> reflectionCaptures, double referenceResistorOhms,
            IList<VnaRawCapture> transmissionCaptures, double portImpedanceOhms,
            double[] frequenciesHz)
        {
            if (frequenciesHz == null || frequenciesHz.Length == 0)
                throw new ArgumentException("A measurement needs at least one frequency point.");
            var result = new VnaMeasurementResult();
            result.ReferenceOhms = new[] { portImpedanceOhms };

            if (reflectionCaptures != null && reflectionCaptures.Count > 0)
                result.S11 = new VnaMeasuredPoint[reflectionCaptures.Count];
            if (transmissionCaptures != null && transmissionCaptures.Count > 0)
                result.S21 = new VnaMeasuredPoint[transmissionCaptures.Count];

            int s11Ok = 0, s21Ok = 0;
            if (reflectionCaptures != null)
            {
                for (int i = 0; i < reflectionCaptures.Count; i++)
                {
                    result.S11[i] = MeasureReflection(reflectionCaptures[i], referenceResistorOhms, portImpedanceOhms);
                    if (result.S11[i].Absent) result.Refusals.Add(Fmt(result.S11[i].FreqHz) + " Hz (S11): " + result.S11[i].AbsentReason);
                    else s11Ok++;
                }
            }
            if (transmissionCaptures != null)
            {
                for (int i = 0; i < transmissionCaptures.Count; i++)
                {
                    result.S21[i] = MeasureTransmission(transmissionCaptures[i]);
                    if (result.S21[i].Absent) result.Refusals.Add(Fmt(result.S21[i].FreqHz) + " Hz (S21): " + result.S21[i].AbsentReason);
                    else s21Ok++;
                }
            }

            result.Ports = (reflectionCaptures != null && reflectionCaptures.Count > 0) ? 1 : 2;
            if (transmissionCaptures != null && transmissionCaptures.Count > 0) result.Ports = 2;

            result.Coverage = string.Format(CultureInfo.InvariantCulture,
                "Measured by DAC/ADC capture: S11 from {0} reflection point(s){1}{2}. "
                + "S11 needs a directional coupler or bridge when measured as a travelling wave; "
                + "this run used the series-resistor divider instead. "
                + "Uncalibrated unless an OSL/transmission calibration was applied.",
                s11Ok,
                transmissionCaptures != null && transmissionCaptures.Count > 0
                    ? string.Format(CultureInfo.InvariantCulture, ", S21 from {0} transmission point(s)", s21Ok)
                    : "",
                result.Refusals.Count > 0
                    ? string.Format(CultureInfo.InvariantCulture, "; {0} point(s) refused (see Refusals)", result.Refusals.Count)
                    : "");
            return result;
        }

        /// <summary>
        /// Analyse one point, honouring <see cref="VnaRawCapture.Repeats"/>.
        /// With no repeats this is a plain tone fit. With repeats the phasors of
        /// all captures are averaged (complex mean, never the angle) and the
        /// residual is the scatter of the captures about that mean, which is the
        /// uncertainty the averaging actually achieved. Returns the capture count.
        /// </summary>
        private static int AnalyzeAveraged(VnaRawCapture capture, out Complex a, out Complex b,
            out double residA, out double residB)
        {
            residA = 0.0; residB = 0.0;
            if (capture.Repeats == null || capture.Repeats.Count == 0)
            {
                double ra, rb;
                a = VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.ChannelA, out ra);
                b = VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.ChannelB, out rb);
                residA = ra; residB = rb;
                return 1;
            }
            var aList = new List<Complex>(capture.Repeats.Count + 1);
            var bList = new List<Complex>(capture.Repeats.Count + 1);
            double ra0, rb0;
            aList.Add(VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.ChannelA, out ra0));
            bList.Add(VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.ChannelB, out rb0));
            for (int i = 0; i < capture.Repeats.Count; i++)
            {
                double ra, rb;
                aList.Add(VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.Repeats[i].ChannelA, out ra));
                bList.Add(VnaToneAnalyzer.Analyze(capture.FreqHz, capture.SampleRateHz, capture.Repeats[i].ChannelB, out rb));
            }
            double scA, scB;
            a = VnaAveraging.Mean(aList, out scA);
            b = VnaAveraging.Mean(bList, out scB);
            // Relative scatter of each channel's phasor about the mean: this is the
            // standard error the averaging bought, and it must stay visible.
            residA = double.IsNaN(scA) ? ra0 : scA;
            residB = double.IsNaN(scB) ? rb0 : scB;
            return aList.Count;
        }

        /// <summary>
        /// Assemble a 2-port set from a reflection run AND a transmission run.
        ///
        /// THE HONEST PROBLEM: a 2-port Touchstone needs four S-parameters. This
        /// helper accepts only a forward reflection run and an insertion run, so
        /// it cannot provide S22 or an independent S12. The VNA window can acquire
        /// those reverse parameters by a separate workflow: physically reverse the
        /// DUT in the insertion path for S12, and reverse it in the divider path
        /// with the far port terminated in Z0 for S22. They are deliberately not
        /// inferred by this helper. Writing 0 for a missing parameter would be
        /// a lie the reader cannot detect, because 0 is a valid matched-port value.
        ///
        /// The limited-helper resolution is an explicit reciprocity assumption.
        /// Most passive networks are reciprocal, so S12 = S21 is a defensible
        /// claim — but it IS an assumption, so the caller must ask for it and the
        /// returned set's Comment says so. S22 remains unmeasured and is stated as such.
        /// </summary>
        public static SParameterSet AssembleTwoPort(VnaMeasurementResult reflection,
            VnaMeasurementResult transmission, double portImpedanceOhms,
            bool assumeReciprocity, out string statement)
        {
            if (reflection == null || reflection.S11.Length == 0)
                throw new InvalidOperationException(
                    "A 2-port assembly needs a reflection run for S11; without it there is no port match at all.");
            if (transmission == null || transmission.S21.Length == 0)
                throw new InvalidOperationException(
                    "A 2-port assembly needs a transmission run for S21.");
            if (!assumeReciprocity)
                throw new InvalidOperationException(
                    "S12 cannot be measured with this topology. Pass assumeReciprocity: true to state that "
                    + "S12 = S21 is an assumption for a reciprocal network, or write a 1-port file instead.");

            int n = reflection.S11.Length;
            var set = new SParameterSet { Ports = 2, RefZ = new[] { portImpedanceOhms, portImpedanceOhms } };
            set.FreqHz = new double[n];
            set.S = new Complex[n, 2, 2];
            int filled = 0;
            for (int i = 0; i < n; i++)
            {
                VnaMeasuredPoint p11 = reflection.S11[i];
                if (p11 == null || p11.Absent) continue;
                set.FreqHz[filled] = p11.FreqHz;
                set.S[filled, 0, 0] = p11.Value;
                // S21 from the transmission run at the same frequency, if it has one.
                VnaMeasuredPoint p21 = FindAt(transmission.S21, p11.FreqHz);
                if (p21 != null && !p21.Absent)
                {
                    set.S[filled, 1, 0] = p21.Value;
                    set.S[filled, 0, 1] = p21.Value;    // the reciprocity assumption
                }
                // S22 stays exactly zero and the statement says it was NOT measured.
                filled++;
            }
            if (filled == 0)
                throw new InvalidOperationException("No point had both a valid S11 and an S21; nothing to assemble.");
            if (filled < n)
            {
                var f = new double[filled];
                var sc = new Complex[filled, 2, 2];
                for (int i = 0; i < filled; i++) { f[i] = set.FreqHz[i]; for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) sc[i, a, b] = set.S[i, a, b]; }
                set.FreqHz = f;
                set.S = sc;
            }

            statement = string.Format(CultureInfo.InvariantCulture,
                "S11 measured through a series-resistor divider; S21 measured by insertion. "
                + "S12 was NOT measured: it is set equal to S21 on the assumption that the network is "
                + "reciprocal. S22 was NOT measured and is written as zero — treat it as absent, not as a "
                + "matched port. {0} of {1} point(s) carried both S11 and S21.",
                filled, n);
            set.Comment = statement;
            return set;
        }

        private static VnaMeasuredPoint FindAt(VnaMeasuredPoint[] points, double freqHz)
        {
            if (points == null) return null;
            VnaMeasuredPoint best = null;
            double bestD = double.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i] == null) continue;
                double d = Math.Abs(points[i].FreqHz - freqHz);
                if (d < bestD) { bestD = d; best = points[i]; }
            }
            // Only accept a genuine match: pairing S11 at 1 kHz with S21 at 1 MHz
            // would produce a plausible-looking file with no physical meaning.
            if (best == null) return null;
            double scale = Math.Max(Math.Abs(freqHz), 1.0);
            if (bestD > 1e-6 * scale) return null;
            return best;
        }

        private static string Fmt(double hz)
        {
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }
    }
}
