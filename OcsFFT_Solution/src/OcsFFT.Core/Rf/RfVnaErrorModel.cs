// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaErrorModel.cs
// ---------------------------------------------------------------------
// The systematic-error correction every real VNA performs before it
// shows a number. Two models, both written out rather than borrowed:
//
//   1-PORT, 3 terms (the standard reflection model):
//       Gamma_m = e00 + T*Gamma_a / (1 - e11*Gamma_a)
//     with e00 = directivity (leakage), e11 = source match, T = e10*e01
//     = reflection tracking. Solved exactly from three known standards
//     (open/short/load) and inverted exactly for a DUT.
//
//   2-PORT, 12 terms (Kruppa/Rytting forward + reverse boxes):
//       m11 = eDf + eRf*(S11 - eLf*dS)/dFwd
//       m21 = eXf + eTf*S21/dFwd
//       m22 = eDr + eRr*(S22 - eLr*dS)/dRev
//       m12 = eXr + eTr*S12/dRev
//     dFwd = 1 - eSf*S11 - eLf*S22 + eSf*eLf*dS
//     dRev = 1 - eSr*S22 - eLr*S11 + eSr*eLr*dS,  dS = S11*S22 - S21*S12
//
// WHAT IS SOLVED AND WHAT IS NOT — stated here because the difference is
// the difference between a measurement and a plausible number:
//   * 1-port OSL: solved in closed form. That is the physically
//     realisable calibration on a one-DAC/two-ADC board, and it is exact
//     for any three standards whose reflection coefficients are known,
//     including non-ideal ones (an open with fringing capacitance).
//   * 2-port transmission (isolation + thru): solved in closed form.
//     It corrects S21/S12 for leakage and tracking, which is what a
//     transmission path can actually be corrected for.
//   * 2-port full 12-term SOLT: APPLY is implemented and tested; SOLVE
//     is deliberately NOT claimed. The coupled system needs the load
//     match of each port, which a one-path board cannot observe; a
//     solver that guessed it would return a confident wrong answer.
//     Error terms for APPLY may come from a real calibration file.
//
// A standard's reflection coefficient is never assumed to be exactly
// 1 / -1 / 0 unless the caller says so — see VnaStandard.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>A calibration standard with the reflection coefficient it
    /// actually presents at this frequency (an open is not exactly 1.0 once
    /// fringing capacitance counts).</summary>
    public sealed class VnaStandard
    {
        public string Name = "";
        /// <summary>The true Gamma the standard presents. For a thru this is
        /// ignored; a thru is described by <see cref="IsThru"/>.</summary>
        public Complex Gamma;
        /// <summary>True for a thru: S11=S22=0, S21=S12=<see cref="ThruTransmission"/>.</summary>
        public bool IsThru;
        /// <summary>Insertion loss of the thru, as a complex transmission.</summary>
        public Complex ThruTransmission = Complex.One;

        public static VnaStandard Open(string name, Complex gamma)
        {
            return new VnaStandard { Name = name, Gamma = gamma };
        }
        public static VnaStandard Short(string name, Complex gamma)
        {
            return new VnaStandard { Name = name, Gamma = gamma };
        }
        public static VnaStandard Load(string name, Complex gamma)
        {
            return new VnaStandard { Name = name, Gamma = gamma };
        }
        public static VnaStandard Thru(string name, Complex transmission)
        {
            return new VnaStandard { Name = name, IsThru = true, ThruTransmission = transmission };
        }
        /// <summary>The textbook trio at a reflectionless reference plane:
        /// open = +1, short = -1, load = 0. Stated as an assumption because
        /// at 1 GHz and above a real open is 0.99 at some angle, not 1.</summary>
        public static VnaStandard[] IdealOpenShortLoad()
        {
            return new[]
            {
                Open("OPEN (ideal +1)", Complex.One),
                Short("SHORT (ideal -1)", new Complex(-1.0, 0.0)),
                Load("LOAD (ideal 0)", Complex.Zero)
            };
        }
    }

    /// <summary>The 1-port systematic error terms at one frequency.</summary>
    public sealed class VnaOnePortErrorTerms
    {
        public Complex Directivity;     // e00
        public Complex SourceMatch;     // e11
        public Complex Tracking;        // e10 * e01

        /// <summary>Directivity in dB, referenced to the tracking term, which is
        /// the definition a data sheet means: the leakage relative to the
        /// signal path, not the raw leakage voltage. When tracking is unity
        /// this is simply 20*log10|e00|. Reporting the raw e00 (as a
        /// tracking-normalised world would) inflates or deflates the number
        /// with the absolute level of the measurement.
        /// </summary>
        public double DirectivityDb
        {
            get
            {
                if (Tracking.Magnitude < 1e-30) return double.NaN;
                double r = Directivity.Magnitude / Tracking.Magnitude;
                if (r <= 0.0) return double.NaN;
                return 20.0 * Math.Log10(r);
            }
        }
    }

    /// <summary>The 12 systematic terms of a 2-port measurement, forward and
    /// reverse. Names follow the standard six-term-per-direction split.</summary>
    public sealed class VnaTwoPortErrorTerms
    {
        // Forward (port 1 driven)
        public Complex DirectivityF;    // eDf  e00
        public Complex SourceMatchF;    // eSf  e11
        public Complex TrackingF;       // eRf  e10e01
        public Complex LoadMatchF;      // eLf  e22
        public Complex IsolationF;      // eXf  e30
        public Complex TransTrackingF;  // eTf  e10e32
        // Reverse (port 2 driven)
        public Complex DirectivityR;
        public Complex SourceMatchR;
        public Complex TrackingR;
        public Complex LoadMatchR;
        public Complex IsolationR;
        public Complex TransTrackingR;
    }

    /// <summary>Thrown when a set of standards cannot determine the error terms
    /// (two standards that look the same, a standard at the wrong place, a
    /// thru that is not a thru). Refusing is the point: a singular system
    /// still produces numbers, they are just meaningless.</summary>
    public sealed class VnaCalibrationException : Exception
    {
        public VnaCalibrationException(string message) : base(message) { }
    }

    /// <summary>Solving and applying the systematic error models.</summary>
    public static class VnaErrorModel
    {
        // -----------------------------------------------------------------
        // 1-PORT, 3 TERM
        // -----------------------------------------------------------------

        /// <summary>
        /// Solve e00, e11, T from the three measured standards.
        ///
        /// Derivation, written out because it is the whole method:
        ///   m_i = e00 + T*G_i/(1 - e11*G_i)
        ///   let A = m_open - e00, B = m_short - e00  (using the two known G)
        ///   ...
        /// The load gives e00 directly only when G_load = 0; the general form
        /// below uses the three equations and solves the 2x2 system for
        /// (e11, T), which stays correct for a non-ideal load.
        /// </summary>
        public static VnaOnePortErrorTerms SolveOnePort(
            VnaStandard open, Complex measuredOpen,
            VnaStandard shortStandard, Complex measuredShort,
            VnaStandard load, Complex measuredLoad)
        {
            RequireReflection(open, "open");
            RequireReflection(shortStandard, "short");
            RequireReflection(load, "load");

            // With three (G_i, m_i) pairs the model is a Moebius transform.
            // Writing x = e00, y = e11, z = T:
            //   m_i (1 - y G_i) = x (1 - y G_i) + z G_i
            // Rearranged per standard and solved for the three unknowns by
            // Cramer's rule on a 3x3 real-complex system.
            Complex[,] a = new Complex[3, 3];
            Complex[] b = new Complex[3];
            VnaStandard[] std = { open, shortStandard, load };
            Complex[] meas = { measuredOpen, measuredShort, measuredLoad };
            for (int i = 0; i < 3; i++)
            {
                Complex g = std[i].Gamma;
                // x + g*(-x*y) ... the linear form is:
                //   m_i = x + z*G_i + y*(m_i*G_i - x*G_i)  is not linear.
                // Use the classic substitution: the model equals
                //   m = (x - (x*y - z)*G) / (1 - y*G)
                // i.e. m*(1 - yG) = x - (x*y - z)*G
                // Let u = x, v = y, w = x*y - z:
                //   m_i = u - w*G_i + v*m_i*G_i
                //   ->  u - w*G_i + v*(m_i*G_i) = m_i
                a[i, 0] = Complex.One;
                a[i, 1] = meas[i] * g;
                a[i, 2] = -g;
                b[i] = meas[i];
            }
            Complex[] sol;
            if (!SolveLinear(a, b, out sol))
            {
                throw new VnaCalibrationException(
                    "The three reflection standards are linearly dependent at this frequency "
                    + "(for example an open and a short measured identically); the 3-term error "
                    + "model is not determined. Check the standard connections and try again.");
            }
            Complex u = sol[0];             // e00
            Complex v = sol[1];             // e11
            Complex w = sol[2];             // e00*e11 - T
            Complex tracking = u * v - w;   // T

            if (tracking.Magnitude < 1e-12)
            {
                throw new VnaCalibrationException(
                    "The reflection tracking solved to zero at this frequency: the measurement "
                    + "carried no signal. Check the stimulus level and the connection.");
            }
            return new VnaOnePortErrorTerms
            {
                Directivity = u,
                SourceMatch = v,
                Tracking = tracking
            };
        }

        /// <summary>Apply the 3-term correction: Gamma_a = (m - e00)/(T + e11*(m - e00)).
        /// Throws when the denominator vanishes — the DUT sits exactly where
        /// the model has a pole, and no finite answer exists there.</summary>
        public static Complex ApplyOnePort(VnaOnePortErrorTerms terms, Complex measured)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            Complex num = measured - terms.Directivity;
            Complex den = terms.Tracking + terms.SourceMatch * num;
            if (den.Magnitude < 1e-15)
            {
                throw new VnaCalibrationException(
                    "The corrected reflection is undefined at this frequency: the error-corrected "
                    + "denominator is zero (the measurement lies on the model's pole).");
            }
            return num / den;
        }

        /// <summary>Predict what the VNA would measure for a known Gamma. Used by
        /// the synthetic verification and by the "is this calibration sane"
        /// self-check (re-measuring the standards must reproduce them).</summary>
        public static Complex ForwardOnePort(VnaOnePortErrorTerms terms, Complex gamma)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            Complex den = Complex.One - terms.SourceMatch * gamma;
            if (den.Magnitude < 1e-15)
                throw new VnaCalibrationException("The forward model has a pole at this Gamma.");
            return terms.Directivity + terms.Tracking * gamma / den;
        }

        /// <summary>
        /// How well this calibration reproduces ITS OWN three standards.
        ///
        /// READ THIS BEFORE TRUSTING THE NUMBER: for a 3-term model this is
        /// always ~0, whatever the data. Three complex unknowns (e00, e11, T)
        /// fitted to three complex measurements is an exactly determined
        /// system, so the fit is exact even when the measurements are garbage.
        /// The number is useful only for catching an arithmetic failure, never
        /// as evidence that a calibration is right.
        ///
        /// The honest check is a FOURTH standard — see
        /// <see cref="CheckStandardResidual"/>.
        /// </summary>
        public static double Residual(VnaOnePortErrorTerms terms,
            VnaStandard[] standards, Complex[] measured)
        {
            if (terms == null || standards == null || measured == null) return double.NaN;
            if (standards.Length != measured.Length || standards.Length == 0) return double.NaN;
            double worst = 0.0;
            for (int i = 0; i < standards.Length; i++)
            {
                if (standards[i].IsThru) continue;
                double e = (ForwardOnePort(terms, standards[i].Gamma) - measured[i]).Magnitude;
                if (e > worst) worst = e;
            }
            return worst;
        }

        /// <summary>
        /// The residual against a standard that was NOT used in the solve — a
        /// check standard. THIS is the number that says whether a calibration
        /// is right: the model has no freedom left to absorb the error, so
        /// anything it fails to predict is real error.
        ///
        /// A 3-term fit to three points cannot fail; a 3-term fit checked on a
        /// fourth can, and often does when a connector is loose.
        /// </summary>
        public static double CheckStandardResidual(VnaOnePortErrorTerms terms,
            Complex checkGamma, Complex checkMeasured)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            return (ForwardOnePort(terms, checkGamma) - checkMeasured).Magnitude;
        }

        /// <summary>
        /// Whether the solved terms are physically plausible at all, independent
        /// of any standard. A directivity larger than the signal path, or a
        /// source match with |e11| >= 1, describes an instrument that cannot
        /// exist; when the numbers say that, the data was wrong.
        /// </summary>
        public static string PlausibilityProblem(VnaOnePortErrorTerms terms)
        {
            if (terms == null) return "the error terms are missing";
            if (terms.SourceMatch.Magnitude >= 1.0)
                return string.Format(CultureInfo.InvariantCulture,
                    "|e11| = {0:F3} >= 1 would mean a source match that reflects more than it emits",
                    terms.SourceMatch.Magnitude);
            if (terms.Tracking.Magnitude < 1e-6)
                return "the reflection tracking is zero";
            if (terms.Directivity.Magnitude > terms.Tracking.Magnitude)
                return string.Format(CultureInfo.InvariantCulture,
                    "the leakage ({0:G3}) exceeds the signal path ({1:G3})",
                    terms.Directivity.Magnitude, terms.Tracking.Magnitude);
            return "";
        }

        // -----------------------------------------------------------------
        // 2-PORT, TRANSMISSION (isolation + thru)
        // -----------------------------------------------------------------

        /// <summary>
        /// Transmission correction, the part a two-path board can actually
        /// solve: S21 = (m21 - isolation)/tracking. The isolation is
        /// measured with both ports terminated; the tracking is measured with
        /// a thru whose own transmission is known (usually 1, but a real
        /// thru has loss and a phase slope and the caller supplies it).
        /// </summary>
        public static VnaTwoPortErrorTerms SolveTransmission(
            Complex measuredThru21, Complex measuredThru12,
            VnaStandard thru,
            Complex measuredIsolation21, Complex measuredIsolation12)
        {
            RequireThru(thru);
            if (thru.ThruTransmission.Magnitude < 1e-12)
                throw new VnaCalibrationException("The thru standard has zero transmission; tracking cannot be solved.");
            return new VnaTwoPortErrorTerms
            {
                IsolationF = measuredIsolation21,
                IsolationR = measuredIsolation12,
                TransTrackingF = (measuredThru21 - measuredIsolation21) / thru.ThruTransmission,
                TransTrackingR = (measuredThru12 - measuredIsolation12) / thru.ThruTransmission,
                DirectivityF = Complex.Zero, SourceMatchF = Complex.Zero, TrackingF = Complex.One,
                DirectivityR = Complex.Zero, SourceMatchR = Complex.Zero, TrackingR = Complex.One,
                LoadMatchF = Complex.Zero, LoadMatchR = Complex.Zero
            };
        }

        /// <summary>Correct forward transmission. Refuses when tracking is zero.</summary>
        public static Complex ApplyTransmissionForward(VnaTwoPortErrorTerms terms, Complex measured21)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            if (terms.TransTrackingF.Magnitude < 1e-15)
                throw new VnaCalibrationException("Forward transmission tracking is zero; S21 cannot be corrected.");
            return (measured21 - terms.IsolationF) / terms.TransTrackingF;
        }

        public static Complex ApplyTransmissionReverse(VnaTwoPortErrorTerms terms, Complex measured12)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            if (terms.TransTrackingR.Magnitude < 1e-15)
                throw new VnaCalibrationException("Reverse transmission tracking is zero; S12 cannot be corrected.");
            return (measured12 - terms.IsolationR) / terms.TransTrackingR;
        }

        // -----------------------------------------------------------------
        // 2-PORT, FULL 12-TERM APPLY
        // -----------------------------------------------------------------

        /// <summary>
        /// De-embed four measured S-parameters through a complete 12-term
        /// error box. This is the general correction a calibrated 2-port VNA
        /// applies; it is provided so that error terms measured by a real
        /// instrument (or read from its calibration file) can be used here
        /// unchanged. It does not invent terms it was not given: an
        /// incomplete box makes the denominator singular and the call throws.
        /// </summary>
        public static void ApplyTwelveTerm(VnaTwoPortErrorTerms terms,
            Complex m11, Complex m21, Complex m12, Complex m22,
            out Complex s11, out Complex s21, out Complex s12, out Complex s22)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            if (terms.TrackingF.Magnitude < 1e-15 || terms.TrackingR.Magnitude < 1e-15
                || terms.TransTrackingF.Magnitude < 1e-15 || terms.TransTrackingR.Magnitude < 1e-15)
            {
                throw new VnaCalibrationException(
                    "The 12-term box is incomplete (a tracking or transmission term is zero), "
                    + "so the measurement cannot be de-embedded.");
            }
            Complex n11 = (m11 - terms.DirectivityF) / terms.TrackingF;
            Complex n21 = (m21 - terms.IsolationF) / terms.TransTrackingF;
            Complex n22 = (m22 - terms.DirectivityR) / terms.TrackingR;
            Complex n12 = (m12 - terms.IsolationR) / terms.TransTrackingR;

            Complex den = (Complex.One + n11 * terms.SourceMatchF) * (Complex.One + n22 * terms.SourceMatchR)
                - n21 * n12 * terms.LoadMatchF * terms.LoadMatchR;
            if (den.Magnitude < 1e-15)
            {
                throw new VnaCalibrationException(
                    "The 12-term inversion is singular at this frequency: the measured point lies on "
                    + "the error model's pole, so no finite S-parameters exist for it.");
            }
            s11 = (n11 * (Complex.One + n22 * terms.SourceMatchR) - terms.LoadMatchF * n21 * n12) / den;
            s21 = n21 * (Complex.One + n22 * (terms.SourceMatchR - terms.LoadMatchF)) / den;
            s12 = n12 * (Complex.One + n11 * (terms.SourceMatchF - terms.LoadMatchR)) / den;
            s22 = (n22 * (Complex.One + n11 * terms.SourceMatchF) - terms.LoadMatchR * n21 * n12) / den;
        }

        /// <summary>The forward half of the 12-term model: what the VNA would
        /// measure for these true S-parameters. The twin of
        /// <see cref="ApplyTwelveTerm"/>, used to verify the inversion and to
        /// model a fixture in tests.</summary>
        public static void ForwardTwelveTerm(VnaTwoPortErrorTerms terms,
            Complex s11, Complex s21, Complex s12, Complex s22,
            out Complex m11, out Complex m21, out Complex m12, out Complex m22)
        {
            if (terms == null) throw new ArgumentNullException("terms");
            Complex detS = s11 * s22 - s21 * s12;
            Complex dFwd = Complex.One - terms.SourceMatchF * s11 - terms.LoadMatchF * s22
                + terms.SourceMatchF * terms.LoadMatchF * detS;
            Complex dRev = Complex.One - terms.SourceMatchR * s22 - terms.LoadMatchR * s11
                + terms.SourceMatchR * terms.LoadMatchR * detS;
            if (dFwd.Magnitude < 1e-15 || dRev.Magnitude < 1e-15)
                throw new VnaCalibrationException("The forward 12-term model is singular for these S-parameters.");
            m11 = terms.DirectivityF + terms.TrackingF * (s11 - terms.LoadMatchF * detS) / dFwd;
            m21 = terms.IsolationF + terms.TransTrackingF * s21 / dFwd;
            m12 = terms.IsolationR + terms.TransTrackingR * s12 / dRev;
            m22 = terms.DirectivityR + terms.TrackingR * (s22 - terms.LoadMatchR * detS) / dRev;
        }

        // -----------------------------------------------------------------
        // helpers
        // -----------------------------------------------------------------

        private static void RequireReflection(VnaStandard s, string role)
        {
            if (s == null)
                throw new VnaCalibrationException("The " + role + " standard is missing; three reflection standards are required.");
            if (s.IsThru)
                throw new VnaCalibrationException("A thru was supplied where the " + role + " reflection standard belongs.");
        }

        private static void RequireThru(VnaStandard s)
        {
            if (s == null || !s.IsThru)
                throw new VnaCalibrationException("The thru standard is missing or is not marked as a thru.");
        }

        /// <summary>Complex Gaussian elimination with partial pivoting on a 3x3.
        /// Returns false when the matrix is (numerically) singular, which is a
        /// calibration refusal rather than a wrong answer.</summary>
        private static bool SolveLinear(Complex[,] a, Complex[] b, out Complex[] x)
        {
            int n = b.Length;
            x = new Complex[n];
            var m = (Complex[,])a.Clone();
            var rhs = (Complex[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                double best = m[col, col].Magnitude;
                for (int r = col + 1; r < n; r++)
                {
                    double v = m[r, col].Magnitude;
                    if (v > best) { best = v; pivot = r; }
                }
                if (best < 1e-12) return false;
                if (pivot != col)
                {
                    for (int c = 0; c < n; c++)
                    {
                        Complex t = m[col, c]; m[col, c] = m[pivot, c]; m[pivot, c] = t;
                    }
                    Complex tb = rhs[col]; rhs[col] = rhs[pivot]; rhs[pivot] = tb;
                }
                for (int r = col + 1; r < n; r++)
                {
                    Complex f = m[r, col] / m[col, col];
                    if (f == Complex.Zero) continue;
                    for (int c = col; c < n; c++) m[r, c] -= f * m[col, c];
                    rhs[r] -= f * rhs[col];
                }
            }
            for (int r = n - 1; r >= 0; r--)
            {
                Complex sum = rhs[r];
                for (int c = r + 1; c < n; c++) sum -= m[r, c] * x[c];
                x[r] = sum / m[r, r];
            }
            return true;
        }
    }
}
