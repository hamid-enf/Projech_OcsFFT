// =====================================================================
// ENF OcsFFT — Core / Rf / RfMetrics.cs
// ---------------------------------------------------------------------
// LX-13.2: S-parameter derived RF metrics, Smith chart mapping, TDR
// step-impedance conversion via windowed IFFT (reusing FftEngine &
// WindowFunctions), passivity/reciprocity verification, and closed-form
// synthetic RF test models (LPF & transmission line).
// =====================================================================

using System;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class TdrResult
    {
        public double[] TimeSeconds = new double[0];
        public double[] DistanceMeters = new double[0];
        public double[] StepReflection = new double[0];
        public double[] ImpulseReflection = new double[0];
        public double[] ImpedanceOhms = new double[0];
        public bool StartHzWarning;
    }

    public static class RfMetrics
    {
        public const double SpeedOfLight = 299792458.0;

        public static double[] ReturnLossDb(SParameterSet s, int portIndex = 0)
        {
            Validate(s, portIndex);
            int fCount = s.FreqHz.Length;
            var rl = new double[fCount];
            for (int f = 0; f < fCount; f++)
            {
                double mag = s.S[f, portIndex, portIndex].Magnitude;
                rl[f] = mag > 1e-18 ? -20.0 * Math.Log10(mag) : double.PositiveInfinity;
            }
            return rl;
        }

        public static double[] InsertionLossDb(SParameterSet s, int toPort = 1, int fromPort = 0)
        {
            Validate(s, Math.Max(toPort, fromPort));
            int fCount = s.FreqHz.Length;
            var il = new double[fCount];
            for (int f = 0; f < fCount; f++)
            {
                double mag = s.S[f, toPort, fromPort].Magnitude;
                il[f] = mag > 1e-18 ? -20.0 * Math.Log10(mag) : double.PositiveInfinity;
            }
            return il;
        }

        public static double[] Vswr(SParameterSet s, int portIndex = 0)
        {
            Validate(s, portIndex);
            int fCount = s.FreqHz.Length;
            var outArr = new double[fCount];
            for (int f = 0; f < fCount; f++)
            {
                double mag = s.S[f, portIndex, portIndex].Magnitude;
                if (mag >= 1.0 - 1e-12) outArr[f] = double.PositiveInfinity;
                else outArr[f] = (1.0 + mag) / (1.0 - mag);
            }
            return outArr;
        }

        public static double[] MismatchLossDb(SParameterSet s, int portIndex = 0)
        {
            Validate(s, portIndex);
            int fCount = s.FreqHz.Length;
            var ml = new double[fCount];
            for (int f = 0; f < fCount; f++)
            {
                double mag = s.S[f, portIndex, portIndex].Magnitude;
                double t = 1.0 - mag * mag;
                ml[f] = t > 1e-18 ? -10.0 * Math.Log10(t) : double.PositiveInfinity;
            }
            return ml;
        }

        /// <summary>Group delay tau_g(f) = -d(unwrapped phase)/d(omega) via central differences.</summary>
        public static double[] GroupDelaySeconds(SParameterSet s, int row = 1, int col = 0)
        {
            Validate(s, Math.Max(row, col));
            int fCount = s.FreqHz.Length;
            if (fCount < 2) throw new ArgumentException("Need at least 2 frequency points for group delay.");

            var phase = new double[fCount];
            for (int f = 0; f < fCount; f++)
            {
                phase[f] = Math.Atan2(s.S[f, row, col].Imaginary, s.S[f, row, col].Real);
            }
            for (int f = 1; f < fCount; f++)
            {
                double diff = phase[f] - phase[f - 1];
                while (diff > Math.PI) diff -= 2.0 * Math.PI;
                while (diff < -Math.PI) diff += 2.0 * Math.PI;
                phase[f] = phase[f - 1] + diff;
            }

            var gd = new double[fCount];
            double twoPi = 2.0 * Math.PI;
            gd[0] = -(phase[1] - phase[0]) / (twoPi * (s.FreqHz[1] - s.FreqHz[0]));
            gd[fCount - 1] = -(phase[fCount - 1] - phase[fCount - 2]) / (twoPi * (s.FreqHz[fCount - 1] - s.FreqHz[fCount - 2]));
            for (int f = 1; f < fCount - 1; f++)
            {
                double dw = twoPi * (s.FreqHz[f + 1] - s.FreqHz[f - 1]);
                gd[f] = Math.Abs(dw) > 1e-18 ? -(phase[f + 1] - phase[f - 1]) / dw : 0.0;
            }
            return gd;
        }

        public static Complex ImpedanceToGamma(Complex z, double z0 = 50.0)
        {
            if (!(z0 > 0.0)) throw new ArgumentOutOfRangeException("z0");
            return (z - z0) / (z + z0);
        }

        public static Complex GammaToImpedance(Complex gamma, double z0 = 50.0)
        {
            if (!(z0 > 0.0)) throw new ArgumentOutOfRangeException("z0");
            Complex denom = Complex.One - gamma;
            if (denom.Magnitude < 1e-15) return new Complex(double.PositiveInfinity, 0.0);
            return z0 * (Complex.One + gamma) / denom;
        }

        /// <summary>Passivity check: sum_i |S[i,j]|^2 <= 1 + eps for every column j and frequency.</summary>
        public static bool CheckPassivity(SParameterSet s, double eps = 1e-6)
        {
            Validate(s, 0);
            int fCount = s.FreqHz.Length;
            int n = s.Ports;
            for (int f = 0; f < fCount; f++)
            {
                for (int c = 0; c < n; c++)
                {
                    double colPower = 0.0;
                    for (int r = 0; r < n; r++)
                    {
                        double mag = s.S[f, r, c].Magnitude;
                        colPower += mag * mag;
                    }
                    if (colPower > 1.0 + eps) return false;
                }
            }
            return true;
        }

        /// <summary>Reciprocity check: |S_ij - S_ji| <= eps across all ports and frequencies.</summary>
        public static bool CheckReciprocity(SParameterSet s, double eps = 1e-6)
        {
            Validate(s, 0);
            int fCount = s.FreqHz.Length;
            int n = s.Ports;
            for (int f = 0; f < fCount; f++)
            {
                for (int r = 0; r < n; r++)
                {
                    for (int c = r + 1; c < n; c++)
                    {
                        if ((s.S[f, r, c] - s.S[f, c, r]).Magnitude > eps) return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Low-pass windowed IFFT Time-Domain Reflectometry (TDR) from S11.</summary>
        public static TdrResult ComputeTdr(
            SParameterSet s,
            double velocityFactor = 0.66,
            WindowKind window = WindowKind.Kaiser,
            double kaiserBeta = 6.0,
            int zeroPadFactor = 4)
        {
            Validate(s, 0);
            int fCount = s.FreqHz.Length;
            if (fCount < 4) throw new ArgumentException("Need at least 4 frequency points for TDR.");
            if (!(velocityFactor > 0.0 && velocityFactor <= 1.0)) throw new ArgumentOutOfRangeException("velocityFactor");

            double z0 = (s.RefZ != null && s.RefZ.Length > 0) ? s.RefZ[0] : 50.0;
            double fMax = s.FreqHz[fCount - 1];
            double df = (s.FreqHz[fCount - 1] - s.FreqHz[0]) / Math.Max(1, fCount - 1);
            if (!(df > 0.0)) throw new ArgumentException("Frequency grid must span > 0 Hz.");

            // Resample S11 onto uniform grid [0 .. fMax] with N_pos points, build Hermitian spectrum
            int nPos = Math.Max(16, (int)Math.Round(fMax / df) + 1);
            int minPow2 = Math.Max(64, nPos * 2 * Math.Max(1, zeroPadFactor));
            int nFft = 1;
            while (nFft < minPow2) nFft <<= 1;

            var ones = new double[2 * nPos - 1];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1.0;
            double[] winSym = WindowFunctions.Apply(window, ones, new WindowParams { KaiserBeta = kaiserBeta });

            var re = new double[nFft];
            var im = new double[nFft];

            // Positive frequencies k = 0 .. nPos - 1, mirrored for real impulse response
            double winSum = 0.0;
            for (int k = 0; k < nPos; k++)
            {
                double fTarget = k * (fMax / (nPos - 1));
                Complex sk = InterpolateS11(s, fTarget);
                double wCoeff = winSym[nPos - 1 + k];
                Complex weighted = sk * wCoeff;

                if (k == 0)
                {
                    re[0] = weighted.Real;
                    im[0] = 0.0;
                    winSum += wCoeff;
                }
                else
                {
                    re[k] = weighted.Real;
                    im[k] = weighted.Imaginary;
                    re[nFft - k] = weighted.Real;
                    im[nFft - k] = -weighted.Imaginary;
                    winSum += 2.0 * wCoeff;
                }
            }

            FftEngine.Inverse(re, im);

            // Step response by cumulative sum of windowed impulse response; impulse amplitude normalized by nFft / winSum.
            double dfUniform = fMax / (nPos - 1);
            double dt = 1.0 / (nFft * dfUniform);
            double vp = velocityFactor * SpeedOfLight;
            double impScale = winSum > 0.0 ? (nFft / winSum) : 1.0;

            int outLen = nFft / 2;
            var tArr = new double[outLen];
            var dArr = new double[outLen];
            var gammaStep = new double[outLen];
            var gammaImp = new double[outLen];
            var zArr = new double[outLen];

            double cum = 0.0;
            int preStart = Math.Max(outLen, nFft - (nFft / 4));
            for (int i = preStart; i < nFft; i++)
            {
                cum += re[i];
            }
            for (int i = 0; i < outLen; i++)
            {
                cum += re[i];
                double g = Math.Max(-0.999, Math.Min(0.999, cum));
                tArr[i] = i * dt;
                dArr[i] = 0.5 * tArr[i] * vp;
                gammaStep[i] = g;
                gammaImp[i] = re[i] * impScale;
                zArr[i] = z0 * (1.0 + g) / (1.0 - g);
            }

            return new TdrResult
            {
                TimeSeconds = tArr,
                DistanceMeters = dArr,
                StepReflection = gammaStep,
                ImpulseReflection = gammaImp,
                ImpedanceOhms = zArr,
                StartHzWarning = s.FreqHz[0] > 50000.0
            };
        }

        /// <summary>Closed-form 1st-order RC series/shunt low-pass 2-port S-parameters.</summary>
        public static SParameterSet SimulateLowpassFilter(double fcHz, double z0 = 50.0, double[] freqHz = null)
        {
            if (!(fcHz > 0.0)) throw new ArgumentOutOfRangeException("fcHz");
            if (!(z0 > 0.0)) throw new ArgumentOutOfRangeException("z0");
            double[] freqs = freqHz ?? DefaultSweep(1e6, 1e9, 201);

            // Series R-C shunt or series L? Simple 1st-order RC shunt with C = 1/(2*pi*fc*(z0/2)) -> S21 = 1 / (1 + j*(f/fc))
            var s = new Complex[freqs.Length, 2, 2];
            for (int i = 0; i < freqs.Length; i++)
            {
                double x = freqs[i] / fcHz;
                Complex denom = new Complex(1.0, x);
                Complex s21 = Complex.One / denom;
                Complex s11 = new Complex(0.0, -x) / denom;
                s[i, 0, 0] = s11;
                s[i, 1, 1] = s11;
                s[i, 1, 0] = s21;
                s[i, 0, 1] = s21;
            }
            return new SParameterSet
            {
                Ports = 2,
                RefZ = new[] { z0, z0 },
                FreqHz = (double[])freqs.Clone(),
                S = s,
                Comment = "Simulated 1st-order LPF"
            };
        }

        /// <summary>Closed-form matched or mismatched lossless transmission line (port reference z0, line Zline).</summary>
        public static SParameterSet SimulateTransmissionLine(
            double zLine,
            double lengthMeters,
            double velocityFactor = 0.66,
            double z0 = 50.0,
            double[] freqHz = null)
        {
            if (!(zLine > 0.0) || !(z0 > 0.0) || lengthMeters < 0.0)
                throw new ArgumentOutOfRangeException("zLine");
            double[] freqs = freqHz ?? DefaultSweep(0.0, 2e9, 257);
            double vp = velocityFactor * SpeedOfLight;
            double gamma0 = (zLine - z0) / (zLine + z0);

            var s = new Complex[freqs.Length, 2, 2];
            for (int i = 0; i < freqs.Length; i++)
            {
                double betaL = 2.0 * Math.PI * freqs[i] * lengthMeters / vp;
                Complex expMinus = new Complex(Math.Cos(betaL), -Math.Sin(betaL));
                Complex expMinus2 = expMinus * expMinus;
                Complex denom = Complex.One - gamma0 * gamma0 * expMinus2;
                Complex s11 = gamma0 * (Complex.One - expMinus2) / denom;
                Complex s21 = (1.0 - gamma0 * gamma0) * expMinus / denom;
                s[i, 0, 0] = s11;
                s[i, 1, 1] = s11;
                s[i, 1, 0] = s21;
                s[i, 0, 1] = s21;
            }
            return new SParameterSet
            {
                Ports = 2,
                RefZ = new[] { z0, z0 },
                FreqHz = (double[])freqs.Clone(),
                S = s,
                Comment = "Simulated lossless transmission line"
            };
        }

        private static Complex InterpolateS11(SParameterSet s, double fTarget)
        {
            double[] f = s.FreqHz;
            if (fTarget <= f[0]) return s.S[0, 0, 0];
            if (fTarget >= f[f.Length - 1]) return s.S[f.Length - 1, 0, 0];

            int lo = 0, hi = f.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (f[mid] <= fTarget) lo = mid;
                else hi = mid;
            }
            double span = f[hi] - f[lo];
            double t = span > 0.0 ? (fTarget - f[lo]) / span : 0.0;
            return s.S[lo, 0, 0] * (1.0 - t) + s.S[hi, 0, 0] * t;
        }

        private static double[] DefaultSweep(double fStart, double fStop, int count)
        {
            var arr = new double[count];
            for (int i = 0; i < count; i++)
            {
                arr[i] = fStart + (fStop - fStart) * i / Math.Max(1, count - 1);
            }
            return arr;
        }

        private static void Validate(SParameterSet s, int maxPort)
        {
            if (s == null) throw new ArgumentNullException("s");
            if (s.FreqHz == null || s.FreqHz.Length == 0) throw new ArgumentException("Frequency grid is empty.", "s");
            if (maxPort < 0 || maxPort >= s.Ports) throw new ArgumentOutOfRangeException("portIndex");
        }
    }
}
