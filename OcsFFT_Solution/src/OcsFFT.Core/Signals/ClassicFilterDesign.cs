// =====================================================================
// ENF OcsFFT — Core / Signals / ClassicFilterDesign.cs
// ---------------------------------------------------------------------
// LX-05.2 & LX-05.5: Classic IIR filter design via analog ZPK prototype,
// bilinear transform with frequency pre-warping, and second-order
// section (SOS) pairing (Butterworth, Chebyshev I/II, Bessel), plus
// coefficient quantization & SQNR evaluation.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    public enum FilterPassType
    {
        LowPass = 0,
        HighPass = 1,
        BandPass = 2,
        BandStop = 3
    }

    public sealed class SosFrequencyResponse
    {
        public double[] FrequenciesHz = new double[0];
        public Complex[] H = new Complex[0];
        public double[] MagnitudeDb = new double[0];
    }

    public sealed class SosFilter
    {
        /// <summary>Rows of [b0, b1, b2, a0(=1), a1, a2] per section.</summary>
        public double[,] Sos;
        public double Gain = 1.0;
        public double SampleRateHz;

        public int SectionCount
        {
            get { return Sos != null ? Sos.GetLength(0) : 0; }
        }

        public double[] Apply(double[] x)
        {
            if (x == null || x.Length == 0)
                throw new ArgumentException("The signal must not be null or empty.", "x");

            int n = x.Length;
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = x[i] * Gain;

            int secCount = SectionCount;
            for (int s = 0; s < secCount; s++)
            {
                double b0 = Sos[s, 0], b1 = Sos[s, 1], b2 = Sos[s, 2];
                double a0 = Sos[s, 3], a1 = Sos[s, 4], a2 = Sos[s, 5];
                if (Math.Abs(a0 - 1.0) > 1e-15 && Math.Abs(a0) > 1e-18)
                {
                    b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
                }
                double z1 = 0.0, z2 = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double xi = y[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    y[i] = yi;
                }
            }
            return y;
        }

        public SosFrequencyResponse FrequencyResponse(int nPts = 512)
        {
            if (nPts < 2) throw new ArgumentOutOfRangeException("nPts");
            var freqs = new double[nPts];
            var h = new Complex[nPts];
            var magDb = new double[nPts];
            int secCount = SectionCount;

            for (int k = 0; k < nPts; k++)
            {
                double w = Math.PI * k / (nPts - 1);
                freqs[k] = (SampleRateHz > 0.0) ? (w / (2.0 * Math.PI) * SampleRateHz) : w;
                Complex zm1 = new Complex(Math.Cos(-w), Math.Sin(-w));
                Complex zm2 = zm1 * zm1;
                Complex hk = new Complex(Gain, 0.0);

                for (int s = 0; s < secCount; s++)
                {
                    Complex num = Sos[s, 0] + Sos[s, 1] * zm1 + Sos[s, 2] * zm2;
                    Complex den = Sos[s, 3] + Sos[s, 4] * zm1 + Sos[s, 5] * zm2;
                    hk *= num / den;
                }

                h[k] = hk;
                double m = hk.Magnitude;
                magDb[k] = m > 1e-18 ? 20.0 * Math.Log10(m) : -360.0;
            }

            return new SosFrequencyResponse { FrequenciesHz = freqs, H = h, MagnitudeDb = magDb };
        }

        /// <summary>Group delay in seconds (or samples if SampleRateHz &lt;= 0) via analytical derivative.</summary>
        public double[] GroupDelay(int nPts = 512)
        {
            SosFrequencyResponse resp = FrequencyResponse(nPts);
            var phase = new double[nPts];
            for (int i = 0; i < nPts; i++)
                phase[i] = Math.Atan2(resp.H[i].Imaginary, resp.H[i].Real);
            for (int i = 1; i < nPts; i++)
            {
                double d = phase[i] - phase[i - 1];
                while (d > Math.PI) d -= 2.0 * Math.PI;
                while (d < -Math.PI) d += 2.0 * Math.PI;
                phase[i] = phase[i - 1] + d;
            }

            double dw = Math.PI / (nPts - 1);
            double scale = SampleRateHz > 0.0 ? (1.0 / (2.0 * Math.PI * SampleRateHz)) : 1.0;
            var gd = new double[nPts];
            gd[0] = -(phase[1] - phase[0]) / dw * scale;
            gd[nPts - 1] = -(phase[nPts - 1] - phase[nPts - 2]) / dw * scale;
            for (int i = 1; i < nPts - 1; i++)
                gd[i] = -(phase[i + 1] - phase[i - 1]) / (2.0 * dw) * scale;
            return gd;
        }

        public bool IsStable()
        {
            int secCount = SectionCount;
            for (int s = 0; s < secCount; s++)
            {
                double a0 = Sos[s, 3], a1 = Sos[s, 4] / a0, a2 = Sos[s, 5] / a0;
                // Jury stability conditions for 1 + a1*z^-1 + a2*z^-2:
                // |a2| < 1, 1 + a1 + a2 > 0, 1 - a1 + a2 > 0
                if (!(Math.Abs(a2) < 1.0 - 1e-12)) return false;
                if (!(1.0 + a1 + a2 > 1e-12)) return false;
                if (!(1.0 - a1 + a2 > 1e-12)) return false;
            }
            return true;
        }
    }

    public static class ClassicFilterDesign
    {
        public static SosFilter Butterworth(int order, double fcHz, double fsHz, FilterPassType passType = FilterPassType.LowPass, double fcHighHz = 0.0)
        {
            ValidateCommon(order, fsHz);
            var poles = new List<Complex>(order);
            for (int k = 1; k <= order; k++)
            {
                double theta = Math.PI * (2 * k + order - 1) / (2.0 * order);
                poles.Add(new Complex(Math.Cos(theta), Math.Sin(theta)));
            }
            return BuildFromAnalogPrototype(new List<Complex>(), poles, 1.0, fcHz, fcHighHz, fsHz, passType);
        }

        public static SosFilter ChebyshevI(int order, double fcHz, double fsHz, double rippleDb,
            FilterPassType passType = FilterPassType.LowPass, double fcHighHz = 0.0)
        {
            ValidateCommon(order, fsHz);
            if (!(rippleDb > 0.0)) throw new ArgumentOutOfRangeException("rippleDb");

            double eps = Math.Sqrt(Math.Pow(10.0, rippleDb / 10.0) - 1.0);
            double mu = Asinh(1.0 / eps) / order;
            double sinhMu = Math.Sinh(mu);
            double coshMu = Math.Cosh(mu);

            var poles = new List<Complex>(order);
            Complex prodNegPoles = Complex.One;
            for (int k = 1; k <= order; k++)
            {
                double theta = Math.PI * (2 * k - 1) / (2.0 * order);
                Complex p = new Complex(-sinhMu * Math.Sin(theta), coshMu * Math.Cos(theta));
                poles.Add(p);
                prodNegPoles *= (-p);
            }
            double kGain = prodNegPoles.Real;
            if ((order & 1) == 0) kGain /= Math.Sqrt(1.0 + eps * eps);

            return BuildFromAnalogPrototype(new List<Complex>(), poles, kGain, fcHz, fcHighHz, fsHz, passType);
        }

        public static SosFilter ChebyshevII(int order, double stopHz, double fsHz, double attenDb,
            FilterPassType passType = FilterPassType.LowPass, double stopHighHz = 0.0)
        {
            ValidateCommon(order, fsHz);
            if (!(attenDb > 0.0)) throw new ArgumentOutOfRangeException("attenDb");

            double eps = 1.0 / Math.Sqrt(Math.Pow(10.0, attenDb / 10.0) - 1.0);
            double mu = Asinh(1.0 / eps) / order;
            double sinhMu = Math.Sinh(mu);
            double coshMu = Math.Cosh(mu);

            var zeros = new List<Complex>();
            var poles = new List<Complex>(order);
            Complex prodPoles = Complex.One;
            Complex prodZeros = Complex.One;

            for (int k = 1; k <= order; k++)
            {
                double theta = Math.PI * (2 * k - 1) / (2.0 * order);
                Complex p1 = new Complex(-sinhMu * Math.Sin(theta), coshMu * Math.Cos(theta));
                Complex p = Complex.One / p1;
                poles.Add(p);
                prodPoles *= (-p);

                double cosT = Math.Cos(theta);
                if (Math.Abs(cosT) > 1e-12)
                {
                    Complex z = new Complex(0.0, 1.0 / cosT);
                    zeros.Add(z);
                    prodZeros *= (-z);
                }
            }

            double kGain = (prodPoles / prodZeros).Real;
            return BuildFromAnalogPrototype(zeros, poles, kGain, stopHz, stopHighHz, fsHz, passType);
        }

        public static SosFilter Bessel(int order, double fcHz, double fsHz,
            FilterPassType passType = FilterPassType.LowPass, double fcHighHz = 0.0)
        {
            ValidateCommon(order, fsHz);
            if (order > 8) throw new ArgumentOutOfRangeException("order", "Bessel prototype supports order 1..8.");

            // Reverse Bessel polynomial coefficients (descending powers s^order .. s^0)
            double[] poly = ReverseBesselPolynomial(order);
            List<Complex> poles = FindPolynomialRootsAberth(poly);
            Complex prodNeg = Complex.One;
            for (int i = 0; i < poles.Count; i++) prodNeg *= (-poles[i]);

            return BuildFromAnalogPrototype(new List<Complex>(), poles, prodNeg.Real, fcHz, fcHighHz, fsHz, passType);
        }

        public static double[] QuantizeCoefficients(double[] coeff, int bits, bool saturate = true)
        {
            if (coeff == null) throw new ArgumentNullException("coeff");
            if (bits < 2 || bits > 32) throw new ArgumentOutOfRangeException("bits");

            double maxVal = 0.0;
            for (int i = 0; i < coeff.Length; i++)
            {
                if (Math.Abs(coeff[i]) > maxVal) maxVal = Math.Abs(coeff[i]);
            }
            int intBits = maxVal >= 1.0 ? (int)Math.Ceiling(Math.Log(maxVal + 1e-12, 2.0)) : 0;
            int fracBits = Math.Max(0, bits - 1 - intBits);
            double scale = Math.Pow(2.0, fracBits);
            double maxInt = Math.Pow(2.0, bits - 1) - 1.0;
            double minInt = -Math.Pow(2.0, bits - 1);

            var outArr = new double[coeff.Length];
            for (int i = 0; i < coeff.Length; i++)
            {
                double q = Math.Round(coeff[i] * scale, MidpointRounding.AwayFromZero);
                if (saturate)
                {
                    if (q > maxInt) q = maxInt;
                    if (q < minInt) q = minInt;
                }
                outArr[i] = q / scale;
            }
            return outArr;
        }

        public static double ComputeSqnrDb(double[] original, double[] quantized)
        {
            if (original == null || quantized == null || original.Length != quantized.Length || original.Length == 0)
                throw new ArgumentException("Arrays must match and be non-empty.");
            double sigP = 0.0, errP = 0.0;
            for (int i = 0; i < original.Length; i++)
            {
                double s = original[i];
                double e = original[i] - quantized[i];
                sigP += s * s;
                errP += e * e;
            }
            if (errP <= 1e-30) return double.PositiveInfinity;
            return 10.0 * Math.Log10(sigP / errP);
        }

        internal static SosFilter BuildFromAnalogPrototype(
            List<Complex> protoZeros,
            List<Complex> protoPoles,
            double protoGain,
            double fcHz,
            double fcHighHz,
            double fsHz,
            FilterPassType passType)
        {
            double nyq = 0.5 * fsHz;
            if (!(fcHz > 0.0 && fcHz < nyq))
                throw new ArgumentOutOfRangeException("fcHz", "Cutoff must lie strictly inside (0, fs/2).");

            double fs2 = 2.0 * fsHz;
            double w1 = fs2 * Math.Tan(Math.PI * fcHz / fsHz);
            double w2 = 0.0;
            if (passType == FilterPassType.BandPass || passType == FilterPassType.BandStop)
            {
                if (!(fcHighHz > fcHz && fcHighHz < nyq))
                    throw new ArgumentOutOfRangeException("fcHighHz", "Upper cutoff must satisfy fc < fcHigh < fs/2.");
                w2 = fs2 * Math.Tan(Math.PI * fcHighHz / fsHz);
            }

            var sZeros = new List<Complex>();
            var sPoles = new List<Complex>();
            double sGain = protoGain;

            int relDeg = protoPoles.Count - protoZeros.Count;
            if (passType == FilterPassType.LowPass)
            {
                for (int i = 0; i < protoZeros.Count; i++) sZeros.Add(protoZeros[i] * w1);
                for (int i = 0; i < protoPoles.Count; i++) sPoles.Add(protoPoles[i] * w1);
                sGain *= Math.Pow(w1, relDeg);
            }
            else if (passType == FilterPassType.HighPass)
            {
                Complex num = Complex.One, den = Complex.One;
                for (int i = 0; i < protoZeros.Count; i++)
                {
                    sZeros.Add(w1 / protoZeros[i]);
                    num *= (-protoZeros[i]);
                }
                for (int i = 0; i < protoPoles.Count; i++)
                {
                    sPoles.Add(w1 / protoPoles[i]);
                    den *= (-protoPoles[i]);
                }
                for (int i = 0; i < relDeg; i++) sZeros.Add(Complex.Zero);
                sGain *= (num / den).Real;
            }
            else if (passType == FilterPassType.BandPass)
            {
                double bw = w2 - w1;
                double w0Sq = w1 * w2;
                for (int i = 0; i < protoZeros.Count; i++)
                {
                    Complex b = protoZeros[i] * (0.5 * bw);
                    Complex root = Complex.Sqrt(b * b - w0Sq);
                    sZeros.Add(b + root);
                    sZeros.Add(b - root);
                }
                for (int i = 0; i < protoPoles.Count; i++)
                {
                    Complex b = protoPoles[i] * (0.5 * bw);
                    Complex root = Complex.Sqrt(b * b - w0Sq);
                    sPoles.Add(b + root);
                    sPoles.Add(b - root);
                }
                for (int i = 0; i < relDeg; i++) sZeros.Add(Complex.Zero);
                sGain *= Math.Pow(bw, relDeg);
            }
            else // BandStop
            {
                double bw = w2 - w1;
                double w0Sq = w1 * w2;
                Complex num = Complex.One, den = Complex.One;
                for (int i = 0; i < protoZeros.Count; i++)
                {
                    Complex b = (0.5 * bw) / protoZeros[i];
                    Complex root = Complex.Sqrt(b * b - w0Sq);
                    sZeros.Add(b + root);
                    sZeros.Add(b - root);
                    num *= (-protoZeros[i]);
                }
                for (int i = 0; i < protoPoles.Count; i++)
                {
                    Complex b = (0.5 * bw) / protoPoles[i];
                    Complex root = Complex.Sqrt(b * b - w0Sq);
                    sPoles.Add(b + root);
                    sPoles.Add(b - root);
                    den *= (-protoPoles[i]);
                }
                Complex jw0 = new Complex(0.0, Math.Sqrt(w0Sq));
                for (int i = 0; i < relDeg; i++)
                {
                    sZeros.Add(jw0);
                    sZeros.Add(-jw0);
                }
                sGain *= (num / den).Real;
            }

            // Bilinear transform: z = (fs2 + s) / (fs2 - s)
            var zZeros = new List<Complex>();
            var zPoles = new List<Complex>();
            Complex factorNum = Complex.One;
            Complex factorDen = Complex.One;

            for (int i = 0; i < sZeros.Count; i++)
            {
                zZeros.Add((fs2 + sZeros[i]) / (fs2 - sZeros[i]));
                factorNum *= (fs2 - sZeros[i]);
            }
            for (int i = 0; i < sPoles.Count; i++)
            {
                zPoles.Add((fs2 + sPoles[i]) / (fs2 - sPoles[i]));
                factorDen *= (fs2 - sPoles[i]);
            }
            int zPad = sPoles.Count - sZeros.Count;
            for (int i = 0; i < zPad; i++) zZeros.Add(new Complex(-1.0, 0.0));

            double zGain = sGain * (factorNum / factorDen).Real;
            return ZpkToSos(zZeros, zPoles, zGain, fsHz);
        }

        internal static SosFilter ZpkToSos(List<Complex> zeros, List<Complex> poles, double gain, double fsHz)
        {
            var pRem = new List<Complex>(poles);
            var zRem = new List<Complex>(zeros);
            var sections = new List<double[]>();

            // Pair poles closest to unit circle first (standard scipy zpk2sos strategy)
            while (pRem.Count > 0)
            {
                int pIdx = FindClosestToUnitCircle(pRem);
                Complex p1 = pRem[pIdx];
                pRem.RemoveAt(pIdx);

                Complex p2 = Complex.Zero;
                bool hasP2 = false;
                if (Math.Abs(p1.Imaginary) > 1e-8)
                {
                    int conjIdx = FindConjugateOrNearest(pRem, Complex.Conjugate(p1));
                    if (conjIdx >= 0)
                    {
                        p2 = pRem[conjIdx];
                        pRem.RemoveAt(conjIdx);
                        hasP2 = true;
                    }
                }
                else
                {
                    int realIdx = FindNearestReal(pRem);
                    if (realIdx >= 0)
                    {
                        p2 = pRem[realIdx];
                        pRem.RemoveAt(realIdx);
                        hasP2 = true;
                    }
                }

                // Pair matching zeros
                double b0 = 1.0, b1 = 0.0, b2 = 0.0;
                if (zRem.Count > 0)
                {
                    int zIdx = FindNearest(zRem, p1);
                    Complex z1 = zRem[zIdx];
                    zRem.RemoveAt(zIdx);
                    if (hasP2 && zRem.Count > 0)
                    {
                        Complex target = Math.Abs(z1.Imaginary) > 1e-8 ? Complex.Conjugate(z1) : p2;
                        int z2Idx = Math.Abs(z1.Imaginary) > 1e-8 ? FindConjugateOrNearest(zRem, target) : FindNearestRealOrAny(zRem, target);
                        Complex z2 = zRem[z2Idx];
                        zRem.RemoveAt(z2Idx);
                        b1 = -(z1 + z2).Real;
                        b2 = (z1 * z2).Real;
                    }
                    else
                    {
                        b1 = -z1.Real;
                        b2 = 0.0;
                    }
                }

                double a1 = hasP2 ? -(p1 + p2).Real : -p1.Real;
                double a2 = hasP2 ? (p1 * p2).Real : 0.0;
                sections.Add(new[] { b0, b1, b2, 1.0, a1, a2 });
            }

            var sos = new double[sections.Count, 6];
            for (int s = 0; s < sections.Count; s++)
            {
                double secGain = (s == 0) ? gain : 1.0;
                sos[s, 0] = sections[s][0] * secGain;
                sos[s, 1] = sections[s][1] * secGain;
                sos[s, 2] = sections[s][2] * secGain;
                sos[s, 3] = sections[s][3];
                sos[s, 4] = sections[s][4];
                sos[s, 5] = sections[s][5];
            }

            return new SosFilter { Sos = sos, Gain = 1.0, SampleRateHz = fsHz };
        }

        private static int FindClosestToUnitCircle(List<Complex> list)
        {
            int best = 0;
            double bestDist = Math.Abs(list[0].Magnitude - 1.0);
            for (int i = 1; i < list.Count; i++)
            {
                double d = Math.Abs(list[i].Magnitude - 1.0);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        private static int FindConjugateOrNearest(List<Complex> list, Complex target)
        {
            if (list.Count == 0) return -1;
            int best = 0;
            double bestD = (list[0] - target).Magnitude;
            for (int i = 1; i < list.Count; i++)
            {
                double d = (list[i] - target).Magnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static int FindNearestReal(List<Complex> list)
        {
            int best = -1;
            double bestAbs = double.PositiveInfinity;
            for (int i = 0; i < list.Count; i++)
            {
                if (Math.Abs(list[i].Imaginary) <= 1e-8 && Math.Abs(list[i].Real) < bestAbs)
                {
                    bestAbs = Math.Abs(list[i].Real);
                    best = i;
                }
            }
            return best;
        }

        private static int FindNearestRealOrAny(List<Complex> list, Complex target)
        {
            int best = FindNearestReal(list);
            return best >= 0 ? best : FindNearest(list, target);
        }

        private static int FindNearest(List<Complex> list, Complex target)
        {
            int best = 0;
            double bestD = (list[0] - target).Magnitude;
            for (int i = 1; i < list.Count; i++)
            {
                double d = (list[i] - target).Magnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static double[] ReverseBesselPolynomial(int n)
        {
            // Coefficients in descending powers s^n .. s^0:
            // theta_0 = [1], theta_1 = [1, 1], theta_k = (2k-1)*theta_{k-1} + s^2*theta_{k-2}
            if (n == 1) return new[] { 1.0, 1.0 };
            var prev2 = new double[] { 1.0 };
            var prev1 = new double[] { 1.0, 1.0 };
            for (int k = 2; k <= n; k++)
            {
                var cur = new double[k + 1];
                double mult = 2 * k - 1;
                // mult * s * theta_{k-1} (Wait: theta_k(s) = (2k-1)*theta_{k-1}(s) + s^2*theta_{k-2}(s))
                // Wait: in reverse Bessel polynomial, coeff a_m = (2n-m)! / (2^(n-m) * m! * (n-m)!)
                for (int m = 0; m <= k; m++)
                {
                    // power s^m at index k - m
                    cur[k - m] = Factorial(2 * k - m) / (Math.Pow(2.0, k - m) * Factorial(m) * Factorial(k - m));
                }
                prev2 = prev1;
                prev1 = cur;
            }
            return prev1;
        }

        private static double Factorial(int n)
        {
            double r = 1.0;
            for (int i = 2; i <= n; i++) r *= i;
            return r;
        }

        private static List<Complex> FindPolynomialRootsAberth(double[] descCoeffs)
        {
            int deg = descCoeffs.Length - 1;
            var roots = new List<Complex>(deg);
            double r0 = 1.2;
            for (int k = 0; k < deg; k++)
            {
                double ang = 2.0 * Math.PI * k / deg + 0.13;
                roots.Add(new Complex(-r0 * Math.Abs(Math.Cos(ang)) - 0.5, r0 * Math.Sin(ang)));
            }

            for (int iter = 0; iter < 120; iter++)
            {
                double maxStep = 0.0;
                for (int k = 0; k < deg; k++)
                {
                    Complex z = roots[k];
                    Complex p = EvalPoly(descCoeffs, z);
                    Complex dp = EvalPolyDeriv(descCoeffs, z);
                    if (dp.Magnitude < 1e-24) continue;
                    Complex w = p / dp;
                    Complex sumInv = Complex.Zero;
                    for (int j = 0; j < deg; j++)
                    {
                        if (j == k) continue;
                        Complex diff = z - roots[j];
                        if (diff.Magnitude > 1e-24) sumInv += Complex.One / diff;
                    }
                    Complex step = w / (Complex.One - w * sumInv);
                    roots[k] = z - step;
                    if (step.Magnitude > maxStep) maxStep = step.Magnitude;
                }
                if (maxStep < 1e-13) break;
            }
            return roots;
        }

        private static Complex EvalPoly(double[] c, Complex z)
        {
            Complex r = c[0];
            for (int i = 1; i < c.Length; i++) r = r * z + c[i];
            return r;
        }

        private static Complex EvalPolyDeriv(double[] c, Complex z)
        {
            int deg = c.Length - 1;
            Complex r = c[0] * deg;
            for (int i = 1; i < deg; i++) r = r * z + c[i] * (deg - i);
            return r;
        }

        private static double Asinh(double x)
        {
            return Math.Log(x + Math.Sqrt(x * x + 1.0));
        }

        private static void ValidateCommon(int order, double fsHz)
        {
            if (order < 1 || order > 16) throw new ArgumentOutOfRangeException("order", "Filter order must be 1..16.");
            if (!(fsHz > 0.0) || double.IsNaN(fsHz) || double.IsInfinity(fsHz))
                throw new ArgumentOutOfRangeException("fsHz");
        }
    }
}
