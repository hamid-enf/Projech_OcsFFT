// =====================================================================
// ENF OcsFFT — Core / Health / ImpedanceMetrics.cs
// ---------------------------------------------------------------------
// LX-11.1: Passive component metrology (R / L / C / ESR / SRF / Q / tan delta)
// and deterministic Levenberg-Marquardt series-RLC fit over |Z(w)|^2.
// Built on System.Numerics.Complex (no external NuGet dependencies).
// =====================================================================

using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Health
{
    public sealed class RlcFitResult
    {
        public double R;
        public double L;
        public double C;
        public double RelativeRmsError;
        public bool Converged;
    }

    public static class ImpedanceMetrics
    {
        /// <summary>Compute Z = Rref * (Vch1 / Vch2 - 1) for real magnitude ratios
        /// (when phase is unavailable or 0 deg).</summary>
        public static Complex[] ComputeZ(double[] vCh1, double[] vCh2, double rRef)
        {
            if (vCh1 == null) throw new ArgumentNullException("vCh1");
            if (vCh2 == null) throw new ArgumentNullException("vCh2");
            if (vCh1.Length != vCh2.Length) throw new ArgumentException("Array lengths must match.");
            if (!(rRef > 0.0)) throw new ArgumentOutOfRangeException("rRef");

            var z = new Complex[vCh1.Length];
            for (int i = 0; i < vCh1.Length; i++)
            {
                double v2 = vCh2[i];
                if (Math.Abs(v2) < 1e-18)
                {
                    z[i] = new Complex(double.NaN, double.NaN);
                }
                else
                {
                    z[i] = new Complex(rRef * (vCh1[i] / v2 - 1.0), 0.0);
                }
            }
            return z;
        }

        /// <summary>Compute complex impedance Z[k] = Rref * (Vch1[k] / Vch2[k] - 1).</summary>
        public static Complex[] ComputeZ(Complex[] vCh1, Complex[] vCh2, double rRef)
        {
            if (vCh1 == null) throw new ArgumentNullException("vCh1");
            if (vCh2 == null) throw new ArgumentNullException("vCh2");
            if (vCh1.Length != vCh2.Length) throw new ArgumentException("Array lengths must match.");
            if (!(rRef > 0.0)) throw new ArgumentOutOfRangeException("rRef");

            var z = new Complex[vCh1.Length];
            for (int i = 0; i < vCh1.Length; i++)
            {
                if (vCh2[i].Magnitude < 1e-18)
                {
                    z[i] = new Complex(double.NaN, double.NaN);
                }
                else
                {
                    z[i] = rRef * ((vCh1[i] / vCh2[i]) - Complex.One);
                }
            }
            return z;
        }

        /// <summary>Compute complex impedance for high-side Rref topology:
        /// Vin(CH1) -- [Rref] -- Node(CH2) -- [DUT Z] -- GND: Z = Rref * Vch2 / (Vch1 - Vch2).</summary>
        public static Complex[] ComputeZHighSideRef(Complex[] vCh1, Complex[] vCh2, double rRef)
        {
            if (vCh1 == null) throw new ArgumentNullException("vCh1");
            if (vCh2 == null) throw new ArgumentNullException("vCh2");
            if (vCh1.Length != vCh2.Length) throw new ArgumentException("Array lengths must match.");
            if (!(rRef > 0.0)) throw new ArgumentOutOfRangeException("rRef");

            var z = new Complex[vCh1.Length];
            for (int i = 0; i < vCh1.Length; i++)
            {
                Complex diff = vCh1[i] - vCh2[i];
                if (diff.Magnitude < 1e-18) z[i] = new Complex(double.NaN, double.NaN);
                else z[i] = rRef * (vCh2[i] / diff);
            }
            return z;
        }

        /// <summary>Recommended reference resistor R_ref_opt for an expected |Z| range.</summary>
        public static double RecommendRref(double zMinExpected, double zMaxExpected)
        {
            double lo = Math.Max(1e-3, Math.Abs(zMinExpected));
            double hi = Math.Max(lo, Math.Abs(zMaxExpected));
            double geom = Math.Sqrt(lo * hi);
            if (geom > 10000.0) return 10000.0;
            if (geom < 10.0) return 10.0;
            return geom;
        }

        /// <summary>Median capacitance C = -1 / (w * Im(Z)) across capacitive region (Im(Z) &lt; 0).</summary>
        public static double FindCapacitance(Complex[] z, double[] omega)
        {
            ValidateSweep(z, omega);
            var vals = new double[z.Length];
            int count = 0;
            for (int i = 0; i < z.Length; i++)
            {
                double mag = z[i].Magnitude;
                if (omega[i] > 0.0 && !double.IsNaN(mag) && z[i].Imaginary < -Math.Max(1e-12, 1e-6 * mag))
                {
                    vals[count++] = -1.0 / (omega[i] * z[i].Imaginary);
                }
            }
            if (count == 0) return double.NaN;
            Array.Sort(vals, 0, count);
            return (count & 1) == 1 ? vals[count / 2] : 0.5 * (vals[count / 2 - 1] + vals[count / 2]);
        }

        /// <summary>Median inductance L = Im(Z) / w across inductive region (Im(Z) &gt; 0).</summary>
        public static double FindInductance(Complex[] z, double[] omega)
        {
            ValidateSweep(z, omega);
            var vals = new double[z.Length];
            int count = 0;
            for (int i = 0; i < z.Length; i++)
            {
                double mag = z[i].Magnitude;
                if (omega[i] > 0.0 && !double.IsNaN(mag) && z[i].Imaginary > Math.Max(1e-12, 1e-6 * mag))
                {
                    vals[count++] = z[i].Imaginary / omega[i];
                }
            }
            if (count == 0) return double.NaN;
            Array.Sort(vals, 0, count);
            return (count & 1) == 1 ? vals[count / 2] : 0.5 * (vals[count / 2 - 1] + vals[count / 2]);
        }

        /// <summary>ESR: Re(Z) at minimum |Z| across the sweep.</summary>
        public static double FindEsr(Complex[] z, double[] omega)
        {
            ValidateSweep(z, omega);
            double minMag = double.PositiveInfinity;
            double esr = double.NaN;
            for (int i = 0; i < z.Length; i++)
            {
                double m = z[i].Magnitude;
                if (!double.IsNaN(m) && m < minMag)
                {
                    minMag = m;
                    esr = z[i].Real;
                }
            }
            return esr;
        }

        /// <summary>Self-resonant frequency (Hz) where Im(Z) crosses zero, linearly interpolated.</summary>
        public static double FindSrfHz(Complex[] z, double[] omega)
        {
            ValidateSweep(z, omega);
            double twoPi = 2.0 * Math.PI;
            for (int i = 0; i < z.Length - 1; i++)
            {
                double im0 = z[i].Imaginary;
                double im1 = z[i + 1].Imaginary;
                if (double.IsNaN(im0) || double.IsNaN(im1)) continue;
                if (im0 == 0.0) return omega[i] / twoPi;
                if ((im0 < 0.0 && im1 > 0.0) || (im0 > 0.0 && im1 < 0.0))
                {
                    double frac = -im0 / (im1 - im0);
                    double wSrf = omega[i] + frac * (omega[i + 1] - omega[i]);
                    return wSrf / twoPi;
                }
            }
            return double.NaN;
        }

        public static double FindQAtIndex(Complex zPoint)
        {
            double r = Math.Abs(zPoint.Real);
            if (r < 1e-18 || double.IsNaN(r) || double.IsNaN(zPoint.Imaginary)) return double.NaN;
            return Math.Abs(zPoint.Imaginary) / r;
        }

        public static double FindTanDeltaAtIndex(Complex zPoint)
        {
            double im = Math.Abs(zPoint.Imaginary);
            if (im < 1e-18 || double.IsNaN(im) || double.IsNaN(zPoint.Real)) return double.NaN;
            return Math.Abs(zPoint.Real) / im;
        }

        /// <summary>Fit series RLC parameters (R, L, C) to |Z(w)|^2 = R^2 + (wL - 1/(wC))^2
        /// using Levenberg-Marquardt on log-positive parameters.</summary>
        public static RlcFitResult FitRlcSeries(Complex[] z, double[] omega)
        {
            ValidateSweep(z, omega);

            // Initial estimates from direct physics heuristics
            double rInit = Math.Max(1e-4, FindEsr(z, omega));
            if (double.IsNaN(rInit)) rInit = 1.0;
            double cInit = FindCapacitance(z, omega);
            double lInit = FindInductance(z, omega);
            double srfHz = FindSrfHz(z, omega);
            if ((double.IsNaN(cInit) || cInit <= 0.0) && !double.IsNaN(srfHz) && srfHz > 0.0 && lInit > 0.0)
            {
                double ws = 2.0 * Math.PI * srfHz;
                cInit = 1.0 / (ws * ws * lInit);
            }
            if ((double.IsNaN(lInit) || lInit <= 0.0) && !double.IsNaN(srfHz) && srfHz > 0.0 && cInit > 0.0)
            {
                double ws = 2.0 * Math.PI * srfHz;
                lInit = 1.0 / (ws * ws * cInit);
            }
            if (double.IsNaN(cInit) || cInit <= 0.0) cInit = 1e-6;
            if (double.IsNaN(lInit) || lInit <= 0.0) lInit = 1e-6;

            // Optimize in log space p = [ln R, ln L, ln C] for positivity and scale invariance
            double[] p = { Math.Log(rInit), Math.Log(lInit), Math.Log(cInit) };
            double lambda = 1e-3;
            double prevCost = EvaluateMagCost(z, omega, p);
            bool converged = false;

            for (int iter = 0; iter < 80; iter++)
            {
                double[,] jtj = new double[3, 3];
                double[] jtr = new double[3];
                double rVal = Math.Exp(p[0]);
                double lVal = Math.Exp(p[1]);
                double cVal = Math.Exp(p[2]);

                for (int k = 0; k < z.Length; k++)
                {
                    if (!(omega[k] > 0.0) || double.IsNaN(z[k].Real) || double.IsNaN(z[k].Imaginary)) continue;
                    double w = omega[k];
                    double xReact = w * lVal - 1.0 / (w * cVal);
                    double zMagObs = z[k].Magnitude;
                    double zMagModel = Math.Sqrt(rVal * rVal + xReact * xReact);
                    if (zMagModel < 1e-18) continue;

                    double weight = 1.0 / Math.Max(zMagObs, 1e-6);
                    double res = (zMagModel - zMagObs) * weight;

                    // Analytic derivatives d(|Z|)/d(ln param) = (param / |Z|) * d|Z|^2/d(param) / 2
                    double g0 = (rVal * rVal / zMagModel) * weight;
                    double g1 = (xReact * w * lVal / zMagModel) * weight;
                    double g2 = (xReact / (w * cVal * zMagModel)) * weight;
                    double[] g = { g0, g1, g2 };

                    for (int a = 0; a < 3; a++)
                    {
                        jtr[a] += g[a] * res;
                        for (int b = 0; b < 3; b++) jtj[a, b] += g[a] * g[b];
                    }
                }

                for (int a = 0; a < 3; a++) jtj[a, a] += lambda * (1.0 + jtj[a, a]);

                double[] step;
                if (!Solve3x3(jtj, jtr, out step))
                {
                    lambda *= 10.0;
                    continue;
                }

                double[] cand = { p[0] - step[0], p[1] - step[1], p[2] - step[2] };
                double candCost = EvaluateMagCost(z, omega, cand);
                if (candCost < prevCost)
                {
                    double relImprove = (prevCost - candCost) / Math.Max(prevCost, 1e-18);
                    p = cand;
                    prevCost = candCost;
                    lambda = Math.Max(1e-9, lambda * 0.3);
                    if (relImprove < 1e-12)
                    {
                        converged = true;
                        break;
                    }
                }
                else
                {
                    lambda *= 10.0;
                    if (lambda > 1e12) break;
                }
            }

            return new RlcFitResult
            {
                R = Math.Exp(p[0]),
                L = Math.Exp(p[1]),
                C = Math.Exp(p[2]),
                RelativeRmsError = Math.Sqrt(prevCost / Math.Max(1, z.Length)),
                Converged = converged || prevCost < 1e-8
            };
        }

        private static double EvaluateMagCost(Complex[] z, double[] omega, double[] p)
        {
            double r = Math.Exp(p[0]);
            double l = Math.Exp(p[1]);
            double c = Math.Exp(p[2]);
            double cost = 0.0;
            for (int k = 0; k < z.Length; k++)
            {
                if (!(omega[k] > 0.0) || double.IsNaN(z[k].Real) || double.IsNaN(z[k].Imaginary)) continue;
                double w = omega[k];
                double x = w * l - 1.0 / (w * c);
                double model = Math.Sqrt(r * r + x * x);
                double obs = z[k].Magnitude;
                double e = (model - obs) / Math.Max(obs, 1e-6);
                cost += e * e;
            }
            return cost;
        }

        private static bool Solve3x3(double[,] a, double[] b, out double[] x)
        {
            x = new double[3];
            double[,] m = new double[3, 4];
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) m[r, c] = a[r, c];
                m[r, 3] = b[r];
            }

            for (int col = 0; col < 3; col++)
            {
                int pivot = col;
                double maxAbs = Math.Abs(m[col, col]);
                for (int r = col + 1; r < 3; r++)
                {
                    if (Math.Abs(m[r, col]) > maxAbs)
                    {
                        maxAbs = Math.Abs(m[r, col]);
                        pivot = r;
                    }
                }
                if (maxAbs < 1e-18) return false;
                if (pivot != col)
                {
                    for (int c = col; c < 4; c++)
                    {
                        double t = m[col, c];
                        m[col, c] = m[pivot, c];
                        m[pivot, c] = t;
                    }
                }
                double diag = m[col, col];
                for (int r = col + 1; r < 3; r++)
                {
                    double f = m[r, col] / diag;
                    for (int c = col; c < 4; c++) m[r, c] -= f * m[col, c];
                }
            }

            for (int r = 2; r >= 0; r--)
            {
                double sum = m[r, 3];
                for (int c = r + 1; c < 3; c++) sum -= m[r, c] * x[c];
                x[r] = sum / m[r, r];
            }
            return true;
        }

        private static void ValidateSweep(Complex[] z, double[] omega)
        {
            if (z == null) throw new ArgumentNullException("z");
            if (omega == null) throw new ArgumentNullException("omega");
            if (z.Length != omega.Length) throw new ArgumentException("Sweep arrays must have identical length.");
            if (z.Length == 0) throw new ArgumentException("Sweep cannot be empty.");
            for (int i = 0; i < omega.Length; i++)
            {
                if (double.IsNaN(omega[i]) || double.IsInfinity(omega[i]) || omega[i] < 0.0)
                    throw new ArgumentException("Sweep angular frequencies must be finite and non-negative.");
                if (i > 0 && omega[i] < omega[i - 1])
                    throw new ArgumentException("Sweep angular frequencies must be monotonic non-decreasing.");
            }
        }
    }
}
