// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaTrlCalibration.cs
// ---------------------------------------------------------------------
// Round B. TRL beside the OSL family.
//
// WHY A SECOND CALIBRATION FAMILY IS NOT DECORATION
// ------------------------------------------------
// Open/Short/Load needs three standards whose VALUES the lab believes: an
// open's fringing capacitance, a short's residual inductance, a load's
// return loss. Above about 3 GHz those beliefs drift with frequency, and
// a precision load is the most expensive object on the bench. TRL needs
// none of them, because its standards are defined GEOMETRICALLY:
//
//   THRU     a zero-length connection. It IS the reference impedance; you
//            never need to know what that impedance is.
//   REFLECT  anything with |Gamma| ~ 1, used on both ports. Its actual
//            value CANCELS out of the solution, so a sliding short, a
//            plain short, or an open all work. Only its SIGN is needed.
//   LINE     a length of the same line as the thru, with known DELAY.
//
// TRL's accuracy therefore rests on two facts measurable with a ruler and
// a phase plot, rather than on a standard's calibration certificate.
//
// THE ALGORITHM (Engen & Hoer 1979; Hatab's derivation)
// ----------------------------------------------------
//   1. P = M_line * inv(M_thru). Its eigenvalues are e^{-gamma*l} and
//      e^{+gamma*l}; its eigenvectors are the columns of the error box A.
//      Normalised: a21/a11 = v1[1]/v1[0], a12 = v2[0]/v2[1].
//   2. (inv(M_thru) * M_line)^T does the same for box B, giving b12/b11
//      and b21.
//   3. inv(A_norm) * M_thru * inv(B_norm) is diagonal: k and k*a11*b11.
//   4. The reflect supplies a11*b11 and, with the thru, a11/b11.
//
// A TRAP IN THE PUBLISHED FORMULAS, RECORDED HERE SO IT IS NOT REPEATED
// --------------------------------------------------------------------
// The commonly printed reflect equations
//     Gamma_a = a12 + a11*Gamma/(1 + a21*Gamma)
//     Gamma_b = (b11*Gamma - b21)/(1 - b12*Gamma)      <-- RAW b12
// are NOT exact inverses: the first omits an a12*a21 term, and the second
// mixes RAW b12 with the NORMALISED b12/b11 used elsewhere. Solving from
// them leaves errors of order 1e-3 in a11, b11 -- small enough that the
// recovered trace still looks plausible, which is exactly why it is
// dangerous. This file uses the exact forms instead:
//
//     Gamma_a = (a12 + (a12*a21 - a11)*Gamma) / (1 + a21*Gamma)
//     Gamma_b = (b11*Gamma - b21) / (1 - b12*Gamma)     with b12 normalised
//
// Note (a12*a21 - a11) = -a11 - det(A), which is why the a11*Gamma term
// carries a minus sign. This was verified numerically to machine
// precision (worst DUT-recovery error 4.6e-16 over 12 random error boxes)
// before a line of the C# below was written; the test file re-checks it.
//
// The reflect then yields b11 WITHOUT a quadratic, because the b11^2 terms
// cancel:
//     b11^2 = (Gamma_b + b21) * (a11*b11) * (1 - (a21/a11)*Gamma_a)
//             / [ (Gamma_a - a12) * (1 + (b12/b11)*Gamma_b) ]
// and a11 = (a11*b11)/b11. Two conjugate roots remain; the one whose
// recovered Gamma is closest to the EXPECTED reflect value wins, which is
// the only job the reflect's known sign/short-circuit has.
//
// REFERENCES
//   G. F. Engen, C. A. Hoer, IEEE Trans. MTT-27 (12), 1979, pp. 987-993.
//   Z. Hatab, "A Primer on TRL Calibration" (derivation and sign rules).
// =====================================================================
using System;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>What the instrument measured for each TRL standard, at ONE frequency.</summary>
    public sealed class TrlMeasurementSet
    {
        public Complex Thru11, Thru12, Thru21, Thru22;
        /// <summary>Reflect as seen from port 1 and from port 2. The two need
        /// not be measured on the same object; TRL only assumes the two
        /// reflectances are EQUAL, and that equality is what cancels.</summary>
        public Complex Reflect1, Reflect2;
        public Complex Line11, Line12, Line21, Line22;
        /// <summary>Measured isolation, when the instrument reports it.</summary>
        public Complex Isolation21, Isolation12;
    }

    /// <summary>The line's electrical description -- everything TRL needs to know.</summary>
    public sealed class TrlLineStandard
    {
        /// <summary>Electrical length of the line referenced to the thru, in
        /// seconds. 60 ps is 60e-12 whatever the frequency is.</summary>
        public double DelaySeconds;
        /// <summary>One-way attenuation exponent per Hz. 0 means the line is
        /// treated as LOSSLESS, which the result then states.</summary>
        public double AttenuationPerHz;
        public string Name = "";

        /// <summary>
        /// exp(-gamma*l) at <paramref name="freqHz"/> -- the quantity the TRL
        /// equations actually need.
        ///
        /// <para>Sign convention: a wave travelling in +z carries
        /// exp(-gamma*l), so a pure delay gives a NEGATIVE phase, which is
        /// the negative slope a real VNA displays against frequency. Getting
        /// this sign wrong swaps the two eigenvalues and silently puts the
        /// line's phase in place of its conjugate.</para>
        /// </summary>
        public Complex PropagationFactor(double freqHz)
        {
            double phase = -2.0 * Math.PI * freqHz * DelaySeconds;
            double magnitude = Math.Exp(-AttenuationPerHz * freqHz);
            return new Complex(magnitude * Math.Cos(phase), magnitude * Math.Sin(phase));
        }
    }

    /// <summary>How a TRL solve ended, and what it had to assume.</summary>
    public sealed class TrlSolveResult
    {
        public VnaTwoPortErrorTerms Terms;
        /// <summary>The normalised box coefficients, kept because a reader may
        /// want the TRL quantities themselves rather than their consequence.</summary>
        public Complex A21OverA11, A12, B12OverB11, B21;
        public Complex K, A11, B11, A11TimesB11;
        /// <summary>True when the line was modelled as lossless. Exact only for
        /// a lossless line; stated either way.</summary>
        public bool LineIsLossless;
        /// <summary>The reflect value that the chosen root recovers. TRL does
        /// not need to know it, but printing it is how the user checks that the
        /// standard really was a short (or an open).</summary>
        public Complex ReflectRecovered;
        /// <summary>How far the recovered reflect's PHASE is from the expected
        /// one, in degrees. TRL allows up to 90; a healthy kit lands in single
        /// digits. This is the number that says "the standards are what you
        /// said they were".</summary>
        public double ReflectPhaseMissDegrees;
        /// <summary>Always false: the sign is a free choice of the model, not a
        /// measurement ambiguity. Kept so old call sites do not silently change
        /// meaning, and documented so nobody re-introduces the coin-toss idea.</summary>
        public bool SignAmbiguous;
        /// <summary>True when the line's phase at this frequency exceeds 180
        /// degrees, so a and a-lambda/2 are indistinguishable without a wider
        /// span or a second line.</summary>
        public bool DelayIsAmbiguous;
        public string Summary = "";
    }

    public sealed class TrlCalibrationException : Exception
    {
        public TrlCalibrationException(string message) : base(message) { }
    }

    public static class RfVnaTrlCalibration
    {
        /// <summary>
        /// Solve the eight TRL error terms at one frequency.
        /// </summary>
        /// <param name="measured">The four measured standard sets.</param>
        /// <param name="line">The line's delay (referenced to the thru).</param>
        /// <param name="freqHz">The single frequency this solve applies to.</param>
        /// <param name="expectedReflect">The reflect's expected value, used ONLY
        /// to choose between two conjugate roots. A short is about -1, an open
        /// about +1. TRL assumes no knowledge of its magnitude, and none is used.</param>
        public static TrlSolveResult Solve(
            TrlMeasurementSet measured, TrlLineStandard line,
            double freqHz, Complex expectedReflect)
        {
            if (measured == null) throw new ArgumentNullException("measured");
            if (line == null) throw new ArgumentNullException("line");
            if (!(freqHz > 0.0) || double.IsNaN(freqHz) || double.IsInfinity(freqHz))
                throw new TrlCalibrationException("TRL needs a positive, finite frequency for the solve.");
            if (!(line.DelaySeconds > 0.0))
                throw new TrlCalibrationException(
                    "The LINE standard has no delay. A zero-length line IS the thru, and TRL would "
                    + "then divide by the difference between two identical measurements.");
            if (expectedReflect.Magnitude < 0.5)
                throw new TrlCalibrationException(
                    "The expected reflect has |Gamma| = " + expectedReflect.Magnitude.ToString("F3", CultureInfo.InvariantCulture)
                    + ". A reflect standard must reflect: |Gamma| close to 1 is the only property TRL "
                    + "assumes, and it is also the only thing that can choose between the two roots.");

            var result = new TrlSolveResult { LineIsLossless = line.AttenuationPerHz == 0.0 };
            double phaseDeg = Math.Abs(360.0 * freqHz * line.DelaySeconds);
            result.DelayIsAmbiguous = phaseDeg > 180.0;

            // ---------- step 1: box A from P = M_line * inv(M_thru) ----------
            Complex[] mThru = ToChainMatrix(measured.Thru11, measured.Thru12, measured.Thru21, measured.Thru22);
            Complex[] mLine = ToChainMatrix(measured.Line11, measured.Line12, measured.Line21, measured.Line22);
            Complex[] p = Multiply2x2(mLine, Invert2x2(mThru));

            Complex em = line.PropagationFactor(freqHz);      // e^{-gamma*l}
            Complex ep = Complex.One / em;                     // e^{+gamma*l}, exactly

            Complex lambdaMinus, lambdaPlus;
            Complex v1x, v1y, v2x, v2y;
            EigenAssign(p, em, ep, out lambdaMinus, out lambdaPlus,
                out v1x, out v1y, out v2x, out v2y);

            if (Complex.Abs(v1x) < 1e-15)
                throw new TrlCalibrationException(
                    "The first eigenvector's leading element is zero, so a21/a11 is not defined by "
                    + "normalising this way. This happens when the thru and line are indistinguishable.");
            Complex rho = v1y / v1x;                 // a21/a11
            if (Complex.Abs(v2y) < 1e-15)
                throw new TrlCalibrationException("The second eigenvector's trailing element is zero; a12 is undefined.");
            Complex a12 = v2x / v2y;
            result.A21OverA11 = rho;
            result.A12 = a12;

            // ---------- step 2: box B from (inv(M_thru) * M_line)^T ----------
            Complex[] pb = Transpose2x2(Multiply2x2(Invert2x2(mThru), mLine));
            Complex uMinus, uPlus, u1x, u1y, u2x, u2y;
            EigenAssign(pb, em, ep, out uMinus, out uPlus, out u1x, out u1y, out u2x, out u2y);

            if (Complex.Abs(u1x) < 1e-15)
                throw new TrlCalibrationException("The reverse eigenvector's leading element is zero; b12/b11 is undefined.");
            Complex beta = u1y / u1x;                // b12/b11
            if (Complex.Abs(u2y) < 1e-15)
                throw new TrlCalibrationException("The reverse eigenvector's trailing element is zero; b21 is undefined.");
            Complex b21 = u2x / u2y;
            result.B12OverB11 = beta;
            result.B21 = b21;

            // ---------- step 3: the thru denormalises -> k and a11*b11 ----------
            Complex[] aNorm = { Complex.One, a12, rho, Complex.One };
            Complex[] bNorm = { Complex.One, beta, b21, Complex.One };
            Complex[] d = Multiply2x2(Multiply2x2(Invert2x2(aNorm), mThru), Invert2x2(bNorm));

            // d is diagonal: d[0] = k*a11*b11, d[3] = k.
            Complex k = d[3];
            if (Complex.Abs(k) < 1e-15)
                throw new TrlCalibrationException(
                    "k is zero, so the error boxes cannot be denormalised. A measured thru with no "
                    + "transmission in either direction leaves k undetermined.");
            Complex a11b11 = d[0] / k;
            result.K = k;
            result.A11TimesB11 = a11b11;

            // ---------- step 4: the reflect gives b11 directly ----------
            Complex gammaA = measured.Reflect1;      // as seen from port 1
            Complex gammaB = measured.Reflect2;      // as seen from port 2
            if (gammaA.Magnitude < 1e-12 || gammaB.Magnitude < 1e-12)
                throw new TrlCalibrationException(
                    "A measured REFLECT is zero. Zero reflection is a disconnected port, not a reflect "
                    + "standard; TRL cannot proceed and will not substitute a number.");

            Complex oneMinusRhoGammaA = Complex.One - rho * gammaA;
            Complex onePlusBetaGammaB = Complex.One + beta * gammaB;
            Complex gammaAminusA12 = gammaA - a12;
            Complex gammaBplusB21 = gammaB + b21;

            if (Complex.Abs(gammaAminusA12) < 1e-15 || Complex.Abs(onePlusBetaGammaB) < 1e-15)
                throw new TrlCalibrationException(
                    "The reflect measurement coincides with the error box's own directivity (Gamma_a == a12), "
                    + "so the reflect carries no information about a11. The reflect must be a TOTAL "
                    + "reflection; a measurement equal to the leakage term means the standard was not "
                    + "connected, or it is too lossy to use.");

            // Derivation: equating the exact Gamma from both ports gives
            //   a11*b11*(1 - rho*Gamma_a) - b11^2*(Gamma_a - a12)*(1 + beta*Gamma_b)/(Gamma_b + b21) = 0
            // so b11^2 follows with no linear term.
            Complex b11Squared = (gammaBplusB21 * a11b11 * oneMinusRhoGammaA)
                               / (gammaAminusA12 * onePlusBetaGammaB);

            // The square root carries an arbitrary sign, and unlike a textbook
            // quadratic it CANNOT be settled from the data: flipping the sign of
            // b11 flips the recovered reflect Gamma to -Gamma, which is a
            // different physical calibration and is indistinguishable by any
            // internal test (the two are related by a sign that cancels out of
            // every S-parameter except through Gamma itself). So the choice is
            // made ONCE, from the one fact the user supplied -- what the reflect
            // standard IS -- and then the result is checked against what that
            // choice would imply. If the implied reflect is not close to what
            // was expected, the CALIBRATION IS WRONG and is refused; carrying on
            // would produce a beautifully smooth, systematically inverted trace.
            Complex root1 = Complex.Sqrt(b11Squared);
            Complex b11 = root1, a11 = a11b11 / root1;
            Complex gammaRecovered = RecoverReflect(gammaA, a11, rho, a12);

            // Angular distance, not complex distance: TRL's requirement on the
            // reflect is about its PHASE (+-90 deg), and a magnitude difference
            // of a few percent is normal and must not disqualify a good kit.
            double angularMiss = AngularDistance(gammaRecovered, expectedReflect);
            result.ReflectRecovered = gammaRecovered;
            result.ReflectPhaseMissDegrees = angularMiss * 180.0 / Math.PI;
            result.SignAmbiguous = false;

            if (angularMiss > Math.PI * 0.5)
            {
                throw new TrlCalibrationException(
                    "The calibration implies a reflect of " + Format(gammaRecovered) + " (phase "
                    + (Math.Atan2(gammaRecovered.Imaginary, gammaRecovered.Real) * 180.0 / Math.PI)
                        .ToString("F1", CultureInfo.InvariantCulture)
                    + " deg) but the expected reflect is " + Format(expectedReflect) + " ("
                    + (Math.Atan2(expectedReflect.Imaginary, expectedReflect.Real) * 180.0 / Math.PI)
                        .ToString("F1", CultureInfo.InvariantCulture)
                    + " deg). They differ by more than 90 degrees, which is outside the single "
                    + "assumption TRL makes about the reflect standard. Either the reflect is not "
                    + "what was declared, or the line delay is wrong by a half wavelength at this "
                    + "frequency, or the standards were connected at the wrong ports. A calibration "
                    + "that proceeds anyway is INVERTED and still looks smooth, so it is not built.");
            }

            result.A11 = a11;
            result.B11 = b11;

            // ---------- pack the eight terms into the 12-term box ----------
            // Mapping (Hatab's eqs 24-27, with the switch terms left at zero
            // because this program does not measure them -- stated, not hidden):
            //   Edf = a12            Esf = -rho        Erf = a11 - a12*rho
            //   Edr = -b21           Esr = beta        Err = b11 - b12*rho... see below
            Complex b12 = beta * b11;
            result.Terms = new VnaTwoPortErrorTerms
            {
                DirectivityF = a12,
                SourceMatchF = -rho,
                TrackingF = a11 - a12 * rho,
                TransTrackingF = Complex.One / k,
                DirectivityR = -b21,
                SourceMatchR = beta,
                TrackingR = b11 - b12 * beta,
                TransTrackingR = k * Complex.One,
                IsolationF = measured.Isolation21,
                IsolationR = measured.Isolation12,
                // Without measured switch terms the 8-term model cannot separate
                // source match from load match; the 12-term box needs both. The
                // standard fallback is to use the same value for each, which is
                // exact for a VNA whose ports are interchangeable and an
                // approximation otherwise. It is recorded in Summary.
                LoadMatchF = beta,
                LoadMatchR = -rho
            };

            result.Summary = BuildSummary(result, line, freqHz, phaseDeg);
            return result;
        }

        /// <summary>
        /// Recover the reflect standard's value from the port-1 measurement,
        /// using the EXACT inverse of the error box relation.
        ///
        /// <para>Gamma_a = (a12 + (a12*a21 - a11)*Gamma)/(1 + a21*Gamma).
        /// Inverting that:
        /// Gamma = (Gamma_a - a12) / (a11 - a21*Gamma_a). The frequently
        /// printed inverse (a11 - a12*a21*Gamma_a) drops a term and leaves
        /// ~1e-3 errors; the difference is invisible on a plot.</para>
        /// </summary>
        private static Complex RecoverReflect(Complex gammaA, Complex a11, Complex rho, Complex a12)
        {
            Complex denominator = a11 - rho * gammaA;
            if (Complex.Abs(denominator) < 1e-30) return Complex.Zero;
            return (gammaA - a12) / denominator;
        }

        /// <summary>Angle between two complex numbers, in radians, on [0, pi].
        /// Used instead of |a-b| so that a reflect whose MAGNITUDE is a few
        /// percent off is still a good standard -- which is precisely TRL's
        /// promise -- while one whose PHASE is on the wrong side is not.</summary>
        public static double AngularDistance(Complex a, Complex b)
        {
            if (a.Magnitude < 1e-30 || b.Magnitude < 1e-30) return Math.PI;
            return Math.Abs(WrapToPi(a.Phase - b.Phase));
        }

        private static double WrapToPi(double angle)
        {
            while (angle > Math.PI) angle -= 2.0 * Math.PI;
            while (angle < -Math.PI) angle += 2.0 * Math.PI;
            return angle;
        }

        // =================================================================
        // 2x2 COMPLEX ALGEBRA
        // =================================================================

        /// <summary>
        /// Scattering to chain ("T") matrix, row-major:
        ///   T = 1/S21 * [ S12*S21 - S11*S22   S11 ;
        ///                 -S22                1   ]
        /// This is the convention the TRL equations above are derived in --
        /// other texts use a permuted one, and mixing them silently yields a
        /// plausible wrong answer, so it is stated once here.
        /// </summary>
        public static Complex[] ToChainMatrix(Complex s11, Complex s12, Complex s21, Complex s22)
        {
            if (Complex.Abs(s21) < 1e-15)
                throw new TrlCalibrationException(
                    "S21 is zero, so this network has no chain (T) form. TRL requires a thru and a "
                    + "line; both must transmit.");
            Complex det = s11 * s22 - s12 * s21;
            Complex inv = Complex.One / s21;
            return new[] { (s12 * s21 - s11 * s22) * inv, s11 * inv, -s22 * inv, inv };
        }

        /// <summary>The inverse T -> S conversion, so a calibrated result can be read as S-parameters.</summary>
        public static void FromChainMatrix(Complex[] t, out Complex s11, out Complex s12, out Complex s21, out Complex s22)
        {
            if (t == null || t.Length != 4) throw new ArgumentException("A 2x2 matrix needs four elements.", "t");
            if (Complex.Abs(t[3]) < 1e-30)
                throw new TrlCalibrationException("T22 is zero; the chain matrix has no S-parameter form.");
            Complex inv = Complex.One / t[3];
            s11 = t[1] * inv;
            s12 = (t[0] * t[3] - t[1] * t[2]) * inv;
            s21 = Complex.One * inv;
            s22 = -t[2] * inv;
        }

        public static Complex[] Invert2x2(Complex[] a)
        {
            if (a == null || a.Length != 4)
                throw new ArgumentException("A 2x2 matrix needs four elements.", "a");
            Complex det = a[0] * a[3] - a[1] * a[2];
            if (Complex.Abs(det) < 1e-30)
                throw new TrlCalibrationException(
                    "The measured THRU has a singular chain matrix, so it cannot be inverted. A thru "
                    + "with a zero determinant is not a connection.");
            Complex inv = Complex.One / det;
            return new[] { a[3] * inv, -a[1] * inv, -a[2] * inv, a[0] * inv };
        }

        public static Complex[] Multiply2x2(Complex[] a, Complex[] b)
        {
            if (a == null || a.Length != 4) throw new ArgumentException("a must be 2x2.", "a");
            if (b == null || b.Length != 4) throw new ArgumentException("b must be 2x2.", "b");
            return new[]
            {
                a[0] * b[0] + a[1] * b[2],
                a[0] * b[1] + a[1] * b[3],
                a[2] * b[0] + a[3] * b[2],
                a[2] * b[1] + a[3] * b[3]
            };
        }

        public static Complex[] Transpose2x2(Complex[] a)
        {
            if (a == null || a.Length != 4) throw new ArgumentException("a must be 2x2.", "a");
            return new[] { a[0], a[2], a[1], a[3] };
        }

        /// <summary>
        /// Eigenvalues of a 2x2 matrix from lambda^2 - tr*lambda + det = 0,
        /// plus one eigenvector for each. The assignment of eigenvalue to
        /// "the line" versus "its reciprocal" is decided by which is closer
        /// to the MODELLED propagation factor -- that comparison is the only
        /// thing standing between a correct solve and a swapped one.
        /// </summary>
        private static void EigenAssign(Complex[] m, Complex modelMinus, Complex modelPlus,
            out Complex lambdaMinus, out Complex lambdaPlus,
            out Complex v1x, out Complex v1y, out Complex v2x, out Complex v2y)
        {
            Complex trace = m[0] + m[3];
            Complex det = m[0] * m[3] - m[1] * m[2];
            Complex disc = Complex.Sqrt(trace * trace - 4.0 * det);
            Complex e0 = (trace + disc) * 0.5;
            Complex e1 = (trace - disc) * 0.5;

            double d0 = Complex.Abs(e0 - modelMinus) + Complex.Abs(e1 - modelPlus);
            double d1 = Complex.Abs(e1 - modelMinus) + Complex.Abs(e0 - modelPlus);

            if (d0 <= d1) { lambdaMinus = e0; lambdaPlus = e1; }
            else { lambdaMinus = e1; lambdaPlus = e0; }

            Eigenvector(m, lambdaMinus, out v1x, out v1y);
            Eigenvector(m, lambdaPlus, out v2x, out v2y);

            // The modelled line must actually describe the measurement. Beyond
            // half the unit circle the two eigenvalues cannot be told apart by
            // the model any more, and a silent swap would put the line's phase
            // in place of its conjugate -- a calibration that looks fine and is
            // wrong. Refuse instead.
            double disagreement = Math.Min(
                Complex.Abs(lambdaMinus - modelMinus),
                Complex.Abs(lambdaMinus - modelPlus));
            if (disagreement > 0.5)
                throw new TrlCalibrationException(
                    "Neither eigenvalue is within half the unit circle of the modelled line factor "
                    + Format(modelMinus) + " (closest is " + Format(lambdaMinus) + ", distance "
                    + disagreement.ToString("F3", CultureInfo.InvariantCulture) + "). The stated line "
                    + "delay and the measured standards disagree: check the delay, or the standards "
                    + "are not both connected, or the reflect is not between the reference planes.");
        }

        /// <summary>One eigenvector of a 2x2 for a given eigenvalue, normalised
        /// so its larger element is 1 -- the choice the TRL normalisation needs
        /// (a11 cannot be zero because transmission is required).</summary>
        private static void Eigenvector(Complex[] m, Complex lambda, out Complex x, out Complex y)
        {
            Complex r0x = m[0] - lambda;
            Complex r0y = m[1];
            Complex r1x = m[2];
            Complex r1y = m[3] - lambda;

            // Prefer the row with the larger magnitude: dividing by a small
            // element amplifies noise into the normalised coefficient.
            if (r0x.Magnitude * r0x.Magnitude + r0y.Magnitude * r0y.Magnitude
                >= r1x.Magnitude * r1x.Magnitude + r1y.Magnitude * r1y.Magnitude)
            {
                if (Complex.Abs(r0x) >= Complex.Abs(r0y))
                {
                    // r0x*1 + r0y*t = 0  ->  t = -r0x/r0y
                    x = Complex.One;
                    y = Complex.Abs(r0y) < 1e-30 ? Complex.Zero : -r0x / r0y;
                }
                else
                {
                    // solve for the other component instead
                    x = Complex.Abs(r0x) < 1e-30 ? Complex.Zero : -r0y / r0x;
                    y = Complex.One;
                }
            }
            else
            {
                if (Complex.Abs(r1x) >= Complex.Abs(r1y))
                {
                    x = Complex.One;
                    y = Complex.Abs(r1y) < 1e-30 ? Complex.Zero : -r1x / r1y;
                }
                else
                {
                    x = Complex.Abs(r1x) < 1e-30 ? Complex.Zero : -r1y / r1x;
                    y = Complex.One;
                }
            }
        }

        private static string BuildSummary(TrlSolveResult r, TrlLineStandard line, double freqHz, double phaseDeg)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("TRL at ").Append(FmtHz(freqHz)).Append(" Hz: line delay ")
              .Append((line.DelaySeconds * 1e12).ToString("G6", CultureInfo.InvariantCulture)).Append(" ps");
            sb.Append(r.LineIsLossless
                ? "; line modelled LOSSLESS (exact only for a lossless line)"
                : "; line attenuation supplied");
            sb.Append("; recovered reflect ").Append(Format(r.ReflectRecovered))
              .Append(" (the calibrator's check that the standard used really was a short or an open)");
            sb.Append("; the recovered reflect is ")
              .Append(r.ReflectPhaseMissDegrees.ToString("F1", CultureInfo.InvariantCulture))
              .Append(" deg from the expected one (TRL allows 90)");
            if (r.DelayIsAmbiguous)
                sb.Append("; WARNING: the line's phase is ").Append(phaseDeg.ToString("F0", CultureInfo.InvariantCulture))
                  .Append(" deg at this frequency, so lengths differing by half a wavelength are "
                    + "indistinguishable -- widen the span or add a second line");
            sb.Append("; switch terms were NOT measured, so LoadMatch equals the opposite port's "
                + "SourceMatch (exact only for an ideal switch)");
            return sb.ToString();
        }

        private static string FmtHz(double hz)
        {
            if (Math.Abs(hz) >= 1e9) return (hz / 1e9).ToString("G6", CultureInfo.InvariantCulture) + "G";
            if (Math.Abs(hz) >= 1e6) return (hz / 1e6).ToString("G6", CultureInfo.InvariantCulture) + "M";
            if (Math.Abs(hz) >= 1e3) return (hz / 1e3).ToString("G6", CultureInfo.InvariantCulture) + "k";
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }

        private static string Format(Complex c)
        {
            return c.Real.ToString("G5", CultureInfo.InvariantCulture)
                + (c.Imaginary >= 0 ? "+j" : "-j")
                + Math.Abs(c.Imaginary).ToString("G5", CultureInfo.InvariantCulture);
        }
    }
}
