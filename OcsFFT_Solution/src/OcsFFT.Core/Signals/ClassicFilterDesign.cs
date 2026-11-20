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

    public sealed class SosFilterState
    {
        public double[,] Z;
    }

    public sealed class ParksMcClellanResult
    {
        public double[] Taps = new double[0];
        public bool Converged;
        public int Iterations;
        public double Delta;
        public string Message = "";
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

        public SosFilterState CreateState()
        {
            return new SosFilterState { Z = new double[SectionCount, 2] };
        }

        public double[] Apply(double[] x)
        {
            return Apply(x, null);
        }

        public double[] Apply(double[] x, SosFilterState state)
        {
            if (x == null || x.Length == 0)
                throw new ArgumentException("The signal must not be null or empty.", "x");

            int n = x.Length;
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = x[i] * Gain;

            int secCount = SectionCount;
            if (state != null && (state.Z == null || state.Z.GetLength(0) != secCount || state.Z.GetLength(1) != 2))
                state.Z = new double[secCount, 2];

            for (int s = 0; s < secCount; s++)
            {
                double b0 = Sos[s, 0], b1 = Sos[s, 1], b2 = Sos[s, 2];
                double a0 = Sos[s, 3], a1 = Sos[s, 4], a2 = Sos[s, 5];
                if (Math.Abs(a0 - 1.0) > 1e-15 && Math.Abs(a0) > 1e-18)
                {
                    b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
                }
                double z1 = state != null ? state.Z[s, 0] : 0.0;
                double z2 = state != null ? state.Z[s, 1] : 0.0;
                for (int i = 0; i < n; i++)
                {
                    double xi = y[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    y[i] = yi;
                }
                if (state != null)
                {
                    state.Z[s, 0] = z1;
                    state.Z[s, 1] = z2;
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
            if (nPts < 2) throw new ArgumentOutOfRangeException("nPts");
            int secCount = SectionCount;
            // -d(phi)/d(omega) is in samples; divide by SampleRateHz (not 2*pi*SampleRateHz) for seconds.
            double scale = SampleRateHz > 0.0 ? (1.0 / SampleRateHz) : 1.0;
            var gd = new double[nPts];

            for (int k = 0; k < nPts; k++)
            {
                double w = Math.PI * k / (nPts - 1);
                Complex zm1 = new Complex(Math.Cos(-w), Math.Sin(-w));
                Complex zm2 = zm1 * zm1;
                double gdSamples = 0.0;

                for (int s = 0; s < secCount; s++)
                {
                    double b0 = Sos[s, 0], b1 = Sos[s, 1], b2 = Sos[s, 2];
                    double a0 = Sos[s, 3], a1 = Sos[s, 4], a2 = Sos[s, 5];

                    Complex num = b0 + b1 * zm1 + b2 * zm2;
                    Complex dNum = b1 * zm1 + 2.0 * b2 * zm2;
                    double numMag2 = num.Real * num.Real + num.Imaginary * num.Imaginary;
                    if (numMag2 > 1e-24)
                    {
                        gdSamples += (dNum / num).Real;
                    }

                    Complex den = a0 + a1 * zm1 + a2 * zm2;
                    Complex dDen = a1 * zm1 + 2.0 * a2 * zm2;
                    double denMag2 = den.Real * den.Real + den.Imaginary * den.Imaginary;
                    if (denMag2 > 1e-24)
                    {
                        gdSamples -= (dDen / den).Real;
                    }
                }

                gd[k] = gdSamples * scale;
            }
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

        public static SosFilter Elliptic(int order, double fcHz, double fsHz, double rippleDb, double attenDb,
            FilterPassType passType = FilterPassType.LowPass, double fcHighHz = 0.0)
        {
            ValidateCommon(order, fsHz);
            if (!(rippleDb > 0.0) || double.IsNaN(rippleDb) || double.IsInfinity(rippleDb) || rippleDb > 60.0)
                throw new ArgumentOutOfRangeException("rippleDb", "Passband ripple must be in (0, 60] dB.");
            if (!(attenDb > rippleDb) || double.IsNaN(attenDb) || double.IsInfinity(attenDb) || attenDb > 240.0)
                throw new ArgumentOutOfRangeException("attenDb", "Stopband attenuation must exceed rippleDb and be <= 240 dB.");

            double ep = Math.Sqrt(Math.Pow(10.0, rippleDb / 10.0) - 1.0);
            double es = Math.Sqrt(Math.Pow(10.0, attenDb / 10.0) - 1.0);
            double k1 = ep / es;
            double m1 = k1 * k1;
            double K1 = CompleteEllipticK(m1);
            double K1p = CompleteEllipticK(1.0 - m1);
            double q1 = Math.Exp(-Math.PI * K1p / K1);
            double q = Math.Pow(q1, 1.0 / order);

            double t2 = 0.0, t3 = 1.0;
            for (int m = 0; m < 12; m++)
            {
                t2 += 2.0 * Math.Pow(q, (m + 0.5) * (m + 0.5));
                if (m >= 1) t3 += 2.0 * Math.Pow(q, m * m);
            }
            double k = (t2 / t3) * (t2 / t3);
            if (k >= 1.0 - 1e-12) k = 1.0 - 1e-12;
            double mk = k * k;
            double K = CompleteEllipticK(mk);

            double target = 1.0 / Math.Sqrt(1.0 + ep * ep);
            double u = 0.5 * K1p;
            for (int iter = 0; iter < 40; iter++)
            {
                double sn, cn, dn;
                JacobiElliptic(u, 1.0 - m1, out sn, out cn, out dn);
                double deriv = cn * dn;
                if (Math.Abs(deriv) < 1e-15) break;
                u -= (sn - target) / deriv;
                if (u < 0.0) u = 0.0;
                if (u > K1p) u = K1p;
            }

            double v0 = K * u / (order * K1);
            double snv, cnv, dnv;
            JacobiElliptic(v0, 1.0 - mk, out snv, out cnv, out dnv);

            var zeros = new List<Complex>();
            var poles = new List<Complex>(order);
            int half = order / 2;
            if ((order & 1) == 0)
            {
                for (int i = 1; i <= half; i++)
                {
                    double ui = (2 * i - 1) * K / order;
                    double sni, cni, dni;
                    JacobiElliptic(ui, mk, out sni, out cni, out dni);
                    if (Math.Abs(sni) > 1e-12)
                    {
                        Complex z = new Complex(0.0, 1.0 / (k * sni));
                        zeros.Add(z);
                        zeros.Add(Complex.Conjugate(z));
                    }
                    double den = cnv * cnv + mk * (sni * snv) * (sni * snv);
                    Complex p = new Complex(-(cni * dni * snv * cnv) / den, (sni * dnv) / den);
                    poles.Add(p);
                    poles.Add(Complex.Conjugate(p));
                }
            }
            else
            {
                poles.Add(new Complex(-snv / cnv, 0.0));
                for (int i = 1; i <= half; i++)
                {
                    double ui = (2.0 * i) * K / order;
                    double sni, cni, dni;
                    JacobiElliptic(ui, mk, out sni, out cni, out dni);
                    if (Math.Abs(sni) > 1e-12)
                    {
                        Complex z = new Complex(0.0, 1.0 / (k * sni));
                        zeros.Add(z);
                        zeros.Add(Complex.Conjugate(z));
                    }
                    double den = cnv * cnv + mk * (sni * snv) * (sni * snv);
                    Complex p = new Complex(-(cni * dni * snv * cnv) / den, (sni * dnv) / den);
                    poles.Add(p);
                    poles.Add(Complex.Conjugate(p));
                }
            }

            Complex prodPoles = Complex.One, prodZeros = Complex.One;
            for (int i = 0; i < poles.Count; i++) prodPoles *= (-poles[i]);
            for (int i = 0; i < zeros.Count; i++) prodZeros *= (-zeros[i]);
            double kGain = (prodPoles / prodZeros).Real;
            if ((order & 1) == 0) kGain /= Math.Sqrt(1.0 + ep * ep);

            return BuildFromAnalogPrototype(zeros, poles, kGain, fcHz, fcHighHz, fsHz, passType);
        }

        /// <summary>Parks-McClellan (Remez exchange) Type-I symmetric equiripple linear-phase FIR designer.</summary>
        public static double[] ParksMcClellanFir(int numTaps, double[] bandEdgesHz, double[] desired, double[] weights, double fsHz)
        {
            ParksMcClellanResult res = TryParksMcClellanFir(numTaps, bandEdgesHz, desired, weights, fsHz, 16);
            if (!res.Converged)
            {
                res = TryParksMcClellanFir(numTaps, bandEdgesHz, desired, weights, fsHz, 32);
            }
            if (!res.Converged)
            {
                throw new InvalidOperationException(string.IsNullOrEmpty(res.Message)
                    ? "Parks-McClellan Remez exchange did not converge."
                    : res.Message);
            }
            return res.Taps;
        }

        /// <summary>Parks-McClellan (Remez exchange) designer returning convergence status and delta.</summary>
        public static ParksMcClellanResult TryParksMcClellanFir(
            int numTaps, double[] bandEdgesHz, double[] desired, double[] weights, double fsHz, int gridDensity = 16)
        {
            if (numTaps < 3 || (numTaps & 1) == 0)
                throw new ArgumentException("ParksMcClellanFir requires an odd number of taps >= 3.", "numTaps");
            if (!(fsHz > 0.0) || double.IsNaN(fsHz) || double.IsInfinity(fsHz))
                throw new ArgumentOutOfRangeException("fsHz");
            if (bandEdgesHz == null || desired == null || weights == null)
                throw new ArgumentNullException("bandEdgesHz");
            int nb = desired.Length;
            if (nb < 1 || bandEdgesHz.Length != 2 * nb || weights.Length != nb)
                throw new ArgumentException("bandEdgesHz must have length 2 * desired.Length matching weights.Length.");
            if (gridDensity < 4) gridDensity = 4;

            for (int b = 0; b < nb; b++)
            {
                if (double.IsNaN(desired[b]) || double.IsInfinity(desired[b]))
                    throw new ArgumentException("Desired band amplitudes must be finite.", "desired");
                if (!(weights[b] > 0.0) || double.IsNaN(weights[b]) || double.IsInfinity(weights[b]))
                    throw new ArgumentException("Band weights must be positive and finite.", "weights");
                double f0 = bandEdgesHz[2 * b];
                double f1 = bandEdgesHz[2 * b + 1];
                if (double.IsNaN(f0) || double.IsNaN(f1) || f0 < 0.0 || f1 > 0.5 * fsHz || f1 <= f0)
                    throw new ArgumentException("Band edges must satisfy 0 <= f0 < f1 <= fs/2.");
                if (b > 0 && f0 <= bandEdgesHz[2 * b - 1])
                    throw new ArgumentException("Bands must be strictly non-overlapping and in ascending order.");
            }

            int M = (numTaps - 1) / 2;
            int r = M + 1;

            var gridW = new List<double>();
            var gridD = new List<double>();
            var gridWt = new List<double>();
            var bandId = new List<int>();

            double totalRad = 0.0;
            for (int b = 0; b < nb; b++)
                totalRad += 2.0 * Math.PI * (bandEdgesHz[2 * b + 1] - bandEdgesHz[2 * b]) / fsHz;
            double stepRad = totalRad / Math.Max(64, gridDensity * r);

            for (int b = 0; b < nb; b++)
            {
                double w0 = 2.0 * Math.PI * (bandEdgesHz[2 * b] / fsHz);
                double w1 = 2.0 * Math.PI * (bandEdgesHz[2 * b + 1] / fsHz);
                int npts = Math.Max(8, (int)Math.Ceiling((w1 - w0) / stepRad) + 1);
                for (int i = 0; i < npts; i++)
                {
                    double t = (double)i / (npts - 1);
                    gridW.Add(w0 + t * (w1 - w0));
                    gridD.Add(desired[b]);
                    gridWt.Add(weights[b]);
                    bandId.Add(b);
                }
            }

            int ng = gridW.Count;
            if (ng < r + 1)
            {
                return new ParksMcClellanResult { Converged = false, Message = "Dense grid smaller than extremal count." };
            }

            var ext = new int[r + 1];
            for (int i = 0; i <= r; i++) ext[i] = (int)Math.Round(i * (ng - 1.0) / r);

            var xGrid = new double[ng];
            for (int i = 0; i < ng; i++) xGrid[i] = Math.Cos(gridW[i]);

            double delta = 0.0;
            var err = new double[ng];
            bool converged = false;
            int itersRun = 0;
            string failMsg = "Remez exchange reached maximum iteration cap without converging.";
            int omit = r / 2; // Keep both endpoints (index 0 and r) in the interpolation nodes.

            const int maxIter = 80;
            for (int iter = 0; iter < maxIter; iter++)
            {
                itersRun = iter + 1;
                var xExt = new double[r + 1];
                for (int k = 0; k <= r; k++) xExt[k] = xGrid[ext[k]];
                double[] bAll = BarycentricWeightsLog(xExt, r + 1);
                double num = 0.0, den = 0.0;
                for (int k = 0; k <= r; k++)
                {
                    num += bAll[k] * gridD[ext[k]];
                    double sgn = (k & 1) == 0 ? 1.0 : -1.0;
                    den += bAll[k] * sgn / gridWt[ext[k]];
                }
                if (!(Math.Abs(den) > 1e-300))
                {
                    failMsg = "Singular Remez exchange denominator.";
                    break;
                }
                delta = num / den;

                var xSub = new double[r];
                var cSub = new double[r];
                int si = 0;
                for (int k = 0; k <= r; k++)
                {
                    if (k == omit) continue;
                    double sgn = (k & 1) == 0 ? 1.0 : -1.0;
                    xSub[si] = xExt[k];
                    cSub[si] = gridD[ext[k]] - sgn * delta / gridWt[ext[k]];
                    si++;
                }
                double[] br = BarycentricWeightsLog(xSub, r);

                for (int g = 0; g < ng; g++)
                {
                    double pval = EvalBarycentric(xGrid[g], xSub, br, cSub, r);
                    err[g] = gridWt[g] * (pval - gridD[g]);
                }

                var cands = new List<int>();
                for (int g = 0; g < ng; g++)
                {
                    bool sameL = g > 0 && bandId[g] == bandId[g - 1];
                    bool sameR = g < ng - 1 && bandId[g] == bandId[g + 1];
                    if (!sameL || !sameR)
                    {
                        cands.Add(g);
                    }
                    else
                    {
                        double el = err[g - 1];
                        double er = err[g + 1];
                        bool isMax = err[g] >= el && err[g] >= er && (err[g] > el || err[g] > er);
                        bool isMin = err[g] <= el && err[g] <= er && (err[g] < el || err[g] < er);
                        if (isMax || isMin) cands.Add(g);
                    }
                }
                if (cands.Count < r + 1)
                {
                    if (iter > 0 && Math.Abs(delta) < 1e-12)
                    {
                        converged = true;
                    }
                    else
                    {
                        failMsg = "Insufficient extremal candidates during Remez exchange.";
                    }
                    break;
                }

                var filtered = new List<int> { cands[0] };
                for (int i = 1; i < cands.Count; i++)
                {
                    int idx = cands[i];
                    int prev = filtered[filtered.Count - 1];
                    if ((err[idx] >= 0.0) == (err[prev] >= 0.0))
                    {
                        if (Math.Abs(err[idx]) > Math.Abs(err[prev])) filtered[filtered.Count - 1] = idx;
                    }
                    else
                    {
                        filtered.Add(idx);
                    }
                }

                while (filtered.Count > r + 1)
                {
                    if (filtered.Count == r + 2)
                    {
                        if (Math.Abs(err[filtered[0]]) <= Math.Abs(err[filtered[filtered.Count - 1]]))
                            filtered.RemoveAt(0);
                        else
                            filtered.RemoveAt(filtered.Count - 1);
                    }
                    else
                    {
                        int bestI = 0;
                        double bestV = double.PositiveInfinity;
                        for (int i = 0; i < filtered.Count; i++)
                        {
                            double v = Math.Abs(err[filtered[i]]);
                            if (v < bestV) { bestV = v; bestI = i; }
                        }
                        if (bestI == 0) filtered.RemoveAt(0);
                        else if (bestI == filtered.Count - 1) filtered.RemoveAt(filtered.Count - 1);
                        else if (Math.Abs(err[filtered[bestI - 1]]) < Math.Abs(err[filtered[bestI + 1]]))
                        {
                            filtered.RemoveAt(bestI);
                            filtered.RemoveAt(bestI - 1);
                        }
                        else
                        {
                            filtered.RemoveAt(bestI + 1);
                            filtered.RemoveAt(bestI);
                        }
                    }
                }

                if (filtered.Count != r + 1)
                {
                    if (iter > 0 && Math.Abs(delta) < 1e-12)
                    {
                        converged = true;
                    }
                    else
                    {
                        failMsg = "Alternation exchange dropped below r+1 extrema.";
                    }
                    break;
                }

                bool unchanged = true;
                for (int k = 0; k <= r; k++)
                {
                    if (filtered[k] != ext[k]) { unchanged = false; break; }
                }
                if (unchanged)
                {
                    converged = true;
                    break;
                }
                ext = filtered.ToArray();
            }

            // Recompute final polynomial coefficients using the final extremal set.
            var finalXAll = new double[r + 1];
            for (int k = 0; k <= r; k++) finalXAll[k] = xGrid[ext[k]];
            double[] finalBAll = BarycentricWeightsLog(finalXAll, r + 1);
            double fNum = 0.0, fDen = 0.0;
            for (int k = 0; k <= r; k++)
            {
                fNum += finalBAll[k] * gridD[ext[k]];
                double sgn = (k & 1) == 0 ? 1.0 : -1.0;
                fDen += finalBAll[k] * sgn / gridWt[ext[k]];
            }
            if (Math.Abs(fDen) > 1e-300) delta = fNum / fDen;

            var finalX = new double[r];
            var finalC = new double[r];
            int fIdx = 0;
            for (int k = 0; k <= r; k++)
            {
                if (k == omit) continue;
                finalX[fIdx] = finalXAll[k];
                double sgn = (k & 1) == 0 ? 1.0 : -1.0;
                finalC[fIdx] = gridD[ext[k]] - sgn * delta / gridWt[ext[k]];
                fIdx++;
            }
            double[] finalB = BarycentricWeightsLog(finalX, r);

            var A = new double[numTaps];
            for (int k = 0; k < numTaps; k++)
            {
                A[k] = EvalBarycentric(Math.Cos(2.0 * Math.PI * k / numTaps), finalX, finalB, finalC, r);
            }
            var h = new double[numTaps];
            for (int n = 0; n < numTaps; n++)
            {
                int m = n - M;
                double s = 0.0;
                for (int k = 0; k < numTaps; k++) s += A[k] * Math.Cos(2.0 * Math.PI * k * m / numTaps);
                h[n] = s / numTaps;
                if (double.IsNaN(h[n]) || double.IsInfinity(h[n])) converged = false;
            }

            return new ParksMcClellanResult
            {
                Taps = h,
                Converged = converged,
                Iterations = itersRun,
                Delta = Math.Abs(delta),
                Message = converged ? "Converged" : failMsg
            };
        }

        /// <summary>Balance per-section L-infinity peak gain across SOS sections for fixed-point headroom.</summary>
        public static SosFilter ScaleSos(SosFilter filter)
        {
            if (filter == null || filter.Sos == null) throw new ArgumentNullException("filter");
            int sec = filter.SectionCount;
            if (sec == 0)
            {
                return new SosFilter { Sos = new double[0, 6], Gain = filter.Gain, SampleRateHz = filter.SampleRateHz };
            }

            var scaled = (double[,])filter.Sos.Clone();
            double totalGain = filter.Gain;

            int nPts = Math.Max(2048, 512 * sec);
            for (int s = 0; s < sec; s++)
            {
                double b0 = scaled[s, 0], b1 = scaled[s, 1], b2 = scaled[s, 2];
                double a0 = scaled[s, 3], a1 = scaled[s, 4], a2 = scaled[s, 5];
                double peak = 0.0;
                for (int k = 0; k < nPts; k++)
                {
                    double w = Math.PI * k / (nPts - 1);
                    Complex zm1 = new Complex(Math.Cos(-w), Math.Sin(-w));
                    Complex zm2 = zm1 * zm1;
                    Complex den = a0 + a1 * zm1 + a2 * zm2;
                    if (den.Magnitude < 1e-18) continue;
                    double mag = ((b0 + b1 * zm1 + b2 * zm2) / den).Magnitude;
                    if (mag > peak) peak = mag;
                }
                if (peak > 1e-12)
                {
                    scaled[s, 0] /= peak;
                    scaled[s, 1] /= peak;
                    scaled[s, 2] /= peak;
                    totalGain *= peak;
                }
            }
            double perSec = Math.Pow(Math.Abs(totalGain), 1.0 / sec);
            double sign = totalGain < 0.0 ? -1.0 : 1.0;
            for (int s = 0; s < sec; s++)
            {
                double g = (s == 0 ? sign : 1.0) * perSec;
                scaled[s, 0] *= g;
                scaled[s, 1] *= g;
                scaled[s, 2] *= g;
            }
            return new SosFilter { Sos = scaled, Gain = 1.0, SampleRateHz = filter.SampleRateHz };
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

        private static double CompleteEllipticK(double m)
        {
            double a = 1.0;
            double b = Math.Sqrt(Math.Max(0.0, 1.0 - m));
            for (int i = 0; i < 30; i++)
            {
                double an = 0.5 * (a + b);
                double bn = Math.Sqrt(a * b);
                a = an;
                b = bn;
                if (Math.Abs(a - b) < 1e-15) break;
            }
            return Math.PI / (2.0 * a);
        }

        private static void JacobiElliptic(double u, double m, out double sn, out double cn, out double dn)
        {
            if (m < 1e-15) { sn = Math.Sin(u); cn = Math.Cos(u); dn = 1.0; return; }
            if (m > 1.0 - 1e-15) { double ch = Math.Cosh(u); sn = Math.Tanh(u); cn = 1.0 / ch; dn = cn; return; }
            var a = new List<double> { 1.0 };
            var b = new List<double> { Math.Sqrt(1.0 - m) };
            var c = new List<double> { Math.Sqrt(m) };
            for (int i = 0; i < 25; i++)
            {
                double al = a[a.Count - 1], bl = b[b.Count - 1];
                double an = 0.5 * (al + bl), bn = Math.Sqrt(al * bl), cnStep = 0.5 * (al - bl);
                a.Add(an); b.Add(bn); c.Add(cnStep);
                if (Math.Abs(cnStep) < 1e-15) break;
            }
            int n = a.Count - 1;
            double phi = Math.Pow(2.0, n) * a[n] * u;
            for (int k = n; k >= 1; k--)
            {
                double ratio = Math.Max(-1.0, Math.Min(1.0, (c[k] / a[k]) * Math.Sin(phi)));
                phi = 0.5 * (phi + Math.Asin(ratio));
            }
            sn = Math.Sin(phi);
            cn = Math.Cos(phi);
            dn = Math.Sqrt(Math.Max(0.0, 1.0 - m * sn * sn));
        }

        private static double[] BarycentricWeightsLog(double[] x, int n)
        {
            var logs = new double[n];
            var signs = new double[n];
            double maxLog = double.NegativeInfinity;
            for (int k = 0; k < n; k++)
            {
                double logSum = 0.0;
                double sgn = 1.0;
                for (int j = 0; j < n; j++)
                {
                    if (j == k) continue;
                    double diff = x[k] - x[j];
                    if (diff < 0.0) sgn = -sgn;
                    double ad = Math.Abs(diff);
                    logSum += Math.Log(ad > 1e-300 ? ad : 1e-300);
                }
                logs[k] = -logSum;
                signs[k] = sgn;
                if (logs[k] > maxLog) maxLog = logs[k];
            }

            var beta = new double[n];
            for (int k = 0; k < n; k++)
            {
                double shifted = logs[k] - maxLog;
                beta[k] = signs[k] * (shifted > -700.0 ? Math.Exp(shifted) : 0.0);
            }
            return beta;
        }

        private static double EvalBarycentric(double xg, double[] xExt, double[] b, double[] c, int n)
        {
            for (int k = 0; k < n; k++)
            {
                if (Math.Abs(xg - xExt[k]) < 1e-13) return c[k];
            }
            double sn = 0.0, sd = 0.0;
            for (int k = 0; k < n; k++)
            {
                double t = b[k] / (xg - xExt[k]);
                sn += t * c[k];
                sd += t;
            }
            return Math.Abs(sd) > 1e-300 ? (sn / sd) : 0.0;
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
