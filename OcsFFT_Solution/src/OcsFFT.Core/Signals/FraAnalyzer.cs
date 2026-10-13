// =====================================================================
// ENF OcsFFT — Core / Signals / FraAnalyzer.cs
// ---------------------------------------------------------------------
// R191 (the scan's gap A1, batch 1): THE FRA / BODE ANALYZER — the
// gain-phase frequency response, the table-stakes bench feature the
// R190 scan found missing (Keysight ships it standard; VIRTINS and
// WaveForms build whole workflows on it).
//
// The contract (the twin of mirror_r191.py's FRA half, 12/12 pins):
//   * a step = (freq, stimulus[], response[]) captured at one fs;
//   * each side is fit with a 3-parameter sine fit
//         y ~ A*sin(wt) + B*cos(wt) + C        (t = k/fs)
//     solved by the 3x3 normal equations (Cramer);
//   * amplitude = hypot(A, B);  phase = atan2(B, A)   (R*sin(wt+phi));
//   * gain dB = 20*log10(amp_r / amp_s);
//   * phase deg = wrap(phi_r - phi_s) into (-180, +180];
//   * the measurement window is EXACTLY the samples given — the engine
//     settles nothing, invents nothing. The DEMO builder (the window,
//     the tests) slices its own settle region away: the mirror caught a
//     same-frequency decaying transient being absorbed by the fit as a
//     1.1 deg phase shift at 1 kHz. And the demo DUT is a one-pole
//     DIGITAL filter, so the honest golden is the z-domain response —
//     fc = 1 kHz reads -3.00994 dB / -44.105 deg (the textbook analog
//     corner within 0.001 dB / 1 deg), never a copied -45 deg.
//
// Refusals (ArgumentException, the messages are the mirror's contract):
//   "The sample rate must be positive and finite."
//   "The step list is empty."
//   "Step {n}: the frequency must be positive."        (n = 1-based)
//   "Step {n}: the stimulus and response must not be empty."
//   "Step {n}: the stimulus and response lengths differ."
//   "Step {n}: a step needs at least 2 cycles and 16 samples to fit."
//   "Step {n}: the samples must be finite."
//   "Step {n}: the stimulus amplitude is zero - gain is meaningless."
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One FRA step: the stimulus and response windows captured
    /// at one frequency. The measurement window is EXACTLY these samples
    /// — the caller owns the settling honesty.</summary>
    public sealed class FraStep
    {
        public double FreqHz;
        public double[] Stimulus;
        public double[] Response;
    }

    /// <summary>One Bode point: the fitted gain and phase at one step
    /// frequency.</summary>
    public sealed class FraPoint
    {
        public double FreqHz;
        public double GainDb;
        public double PhaseDeg;
    }

    /// <summary>The sweep result, one point per step in step order.</summary>
    public sealed class FraResult
    {
        public FraPoint[] Points;
    }

    /// <summary>The FRA / Bode engine. Pure math, no UI, no state — the
    /// twin of mirror_r191.py's analyze().</summary>
    public static class FraAnalyzer
    {
        /// <summary>Analyze a sweep. Throws ArgumentException with the
        /// contract message on any refusal — an honest refusal is better
        /// than an invented value.</summary>
        public static FraResult Analyze(double fs, FraStep[] steps)
        {
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0)
            {
                throw new ArgumentException("The sample rate must be positive and finite.");
            }
            if (steps == null || steps.Length == 0)
            {
                throw new ArgumentException("The step list is empty.");
            }
            var points = new FraPoint[steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                points[i] = AnalyzeStep(fs, steps[i], i + 1);
            }
            return new FraResult { Points = points };
        }

        /// <summary>Wrap degrees into the half-open convention
        /// (-180, +180]: an inverting DUT reads |phase| = 180 whichever
        /// side the last bit of atan2 picks.</summary>
        public static double WrapDegrees(double degrees)
        {
            double x = Math.IEEERemainder(degrees, 360.0);
            if (x <= -180.0)
            {
                x += 360.0;
            }
            else if (x > 180.0)
            {
                x -= 360.0;
            }
            return x;
        }

        private static FraPoint AnalyzeStep(double fs, FraStep step, int n)
        {
            string label = "Step " + n.ToString(CultureInfo.InvariantCulture) + ": ";
            if (step == null)
            {
                // a wholly absent step has nothing to measure — the same
                // honest refusal as empty arrays
                throw new ArgumentException(label
                    + "the stimulus and response must not be empty.");
            }
            if (!(step.FreqHz > 0))
            {
                throw new ArgumentException(label + "the frequency must be positive.");
            }
            if (step.Stimulus == null || step.Response == null
                || step.Stimulus.Length == 0 || step.Response.Length == 0)
            {
                throw new ArgumentException(label
                    + "the stimulus and response must not be empty.");
            }
            if (step.Stimulus.Length != step.Response.Length)
            {
                throw new ArgumentException(label
                    + "the stimulus and response lengths differ.");
            }
            int count = step.Stimulus.Length;
            if (count < 16 || count * step.FreqHz / fs < 2.0)
            {
                throw new ArgumentException(label
                    + "a step needs at least 2 cycles and 16 samples to fit.");
            }
            if (!AreFinite(step.Stimulus) || !AreFinite(step.Response))
            {
                throw new ArgumentException(label + "the samples must be finite.");
            }
            double ampStim, phaseStim, ampResp, phaseResp;
            SineFit(step.FreqHz, fs, step.Stimulus, out ampStim, out phaseStim);
            SineFit(step.FreqHz, fs, step.Response, out ampResp, out phaseResp);
            if (ampStim < 1e-9)
            {
                throw new ArgumentException(label
                    + "the stimulus amplitude is zero - gain is meaningless.");
            }
            return new FraPoint
            {
                FreqHz = step.FreqHz,
                GainDb = 20.0 * Math.Log10(ampResp / ampStim),
                PhaseDeg = WrapDegrees((phaseResp - phaseStim) * (180.0 / Math.PI))
            };
        }

        private static bool AreFinite(double[] samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i]))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The 3-parameter sine fit y ~ A*sin(wt) + B*cos(wt) + C
        /// (t = k/fs) by the 3x3 normal equations, Cramer's rule for A and
        /// B (C is the offset, not needed). Returns the amplitude
        /// hypot(A, B) and the phase atan2(B, A) — the R*sin(wt+phi)
        /// form.</summary>
        private static void SineFit(double freqHz, double fs, double[] samples,
            out double amplitude, out double phaseRad)
        {
            double w = 2.0 * Math.PI * freqHz;
            double sumSS = 0, sumCC = 0, sumSC = 0;
            double sumS = 0, sumC = 0, count = 0;
            double sumSY = 0, sumCY = 0, sumY = 0;
            for (int k = 0; k < samples.Length; k++)
            {
                double s = Math.Sin(w * k / fs);
                double c = Math.Cos(w * k / fs);
                sumSS += s * s;
                sumCC += c * c;
                sumSC += s * c;
                sumS += s;
                sumC += c;
                count += 1.0;
                sumSY += s * samples[k];
                sumCY += c * samples[k];
                sumY += samples[k];
            }
            // the normal equations for [A, B, C]:
            //   [sumSS sumSC sumS ] [A]   [sumSY]
            //   [sumSC sumCC sumC ] [B] = [sumCY]
            //   [sumS  sumC  count] [C]   [sumY ]
            double a11 = sumSS, a12 = sumSC, a13 = sumS;
            double a21 = sumSC, a22 = sumCC, a23 = sumC;
            double a31 = sumS, a32 = sumC, a33 = count;
            double r1 = sumSY, r2 = sumCY, r3 = sumY;
            double det = a11 * (a22 * a33 - a23 * a32)
                - a12 * (a21 * a33 - a23 * a31)
                + a13 * (a21 * a32 - a22 * a31);
            if (Math.Abs(det) < 1e-12)
            {
                // unreachable with the 2-cycle/16-sample floor — kept as
                // the mirror's own non-contract guard (its ValueError)
                throw new InvalidOperationException(
                    "The sine fit is degenerate - the normal matrix is singular.");
            }
            // Cramer for A (column 1 replaced by the right-hand side):
            double da = r1 * (a22 * a33 - a23 * a32)
                - a12 * (r2 * a33 - a23 * r3)
                + a13 * (r2 * a32 - a22 * r3);
            // Cramer for B (column 2 replaced):
            double db = a11 * (r2 * a33 - a23 * r3)
                - r1 * (a21 * a33 - a23 * a31)
                + a13 * (a21 * r3 - r2 * a31);
            double a = da / det;
            double b = db / det;
            amplitude = Math.Sqrt(a * a + b * b);
            phaseRad = Math.Atan2(b, a);
        }
    }
}
