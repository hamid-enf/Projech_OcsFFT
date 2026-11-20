// =====================================================================
// ENF OcsFFT — Core / Signals / SignalsSystemsLabEngine.cs
// ---------------------------------------------------------------------
// Undergraduate & Graduate Signals and Systems Laboratory Engine:
//   1. Step-by-Step Discrete/Continuous Convolution (x * h, Flip & Shift)
//   2. Fourier Series Harmonics & Gibbs Phenomenon (Parseval RMS Error)
//   3. Interactive s-Plane & z-Plane Pole-Zero Designer + Bilinear Map
//      (|H(jw)| / |H(e^jw)|, Phase, Group Delay -dphi/dw, BIBO Check)
//   4. LTI System Properties Verifier (Linearity, Shift-Invariance,
//      Causality, BIBO Stability)
// Grounded in Oppenheim & Willsky (MIT 6.003) & IEEE Signal Processing.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    public enum SignalShapeKind
    {
        RectPulse = 0,
        ExponentialDecay = 1,
        TriangularPulse = 2,
        DampedSine = 3,
        Step = 4
    }

    public enum FourierSeriesWaveKind
    {
        SquareWave = 0,
        TriangleWave = 1,
        SawtoothWave = 2,
        HalfWaveRectified = 3
    }

    public sealed class ConvolutionStepResult
    {
        public double[] NAxis = new double[0];
        public double[] XSignal = new double[0];
        public double[] HSignal = new double[0];
        public double[] ShiftedH = new double[0];
        public double[] ProductAtShift = new double[0];
        public double[] OutputY = new double[0];
        public int ShiftIndexN;
        public double OutputAtShift;
        public double TotalEnergyY;
        public string Summary = "";
    }

    public sealed class FourierSeriesResult
    {
        public double[] TimeSec = new double[0];
        public double[] IdealWave = new double[0];
        public double[] ReconstructedWave = new double[0];
        public double[] HarmonicIndex = new double[0];
        public double[] HarmonicMag = new double[0];
        public double ParsevalRmsError;
        public double GibbsOvershootPct;
        public string Summary = "";
    }

    public sealed class PoleZeroPlaneResult
    {
        public double[] FreqNorm = new double[0];
        public double[] MagDb = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] GroupDelaySamples = new double[0];
        public double[] ImpulseN = new double[0];
        public double[] ImpulseH = new double[0];
        public double[] StepY = new double[0];
        public Complex[] BilinearZPoles = new Complex[0];
        public Complex[] BilinearZZeros = new Complex[0];
        public double MaxPoleMag;
        public bool IsBiboStable;
        public string Summary = "";
    }

    public sealed class LtiPropertyReport
    {
        public bool IsLinear;
        public bool IsTimeInvariant;
        public bool IsCausal;
        public bool IsBiboStable;
        public double LinearityResidual;
        public double TimeInvarianceResidual;
        public string Summary = "";
    }

    public static class SignalsSystemsLabEngine
    {
        public static ConvolutionStepResult ComputeConvolution(
            SignalShapeKind xKind,
            SignalShapeKind hKind,
            int nLen = 32,
            int shiftN = 10)
        {
            int len = Math.Max(8, Math.Min(128, nLen));
            int outLen = 2 * len - 1;
            var nAxis = new double[outLen];
            var xPad = new double[outLen];
            var hPad = new double[outLen];
            var hFlipShift = new double[outLen];
            var prod = new double[outLen];
            var y = new double[outLen];

            var xRaw = BuildSampleSequence(xKind, len);
            var hRaw = BuildSampleSequence(hKind, len);
            for (int i = 0; i < outLen; i++)
            {
                nAxis[i] = i;
                if (i < len) { xPad[i] = xRaw[i]; hPad[i] = hRaw[i]; }
            }

            for (int n = 0; n < outLen; n++)
            {
                double acc = 0.0;
                for (int k = 0; k < len; k++)
                {
                    int hIdx = n - k;
                    if (hIdx >= 0 && hIdx < len)
                        acc += xRaw[k] * hRaw[hIdx];
                }
                y[n] = acc;
            }

            int nTarget = Math.Max(0, Math.Min(outLen - 1, shiftN));
            for (int k = 0; k < outLen; k++)
            {
                int hIdx = nTarget - k;
                double hv = (hIdx >= 0 && hIdx < len) ? hRaw[hIdx] : 0.0;
                hFlipShift[k] = hv;
                prod[k] = xPad[k] * hv;
            }

            double eY = 0.0;
            for (int i = 0; i < outLen; i++) eY += y[i] * y[i];

            return new ConvolutionStepResult
            {
                NAxis = nAxis,
                XSignal = xPad,
                HSignal = hPad,
                ShiftedH = hFlipShift,
                ProductAtShift = prod,
                OutputY = y,
                ShiftIndexN = nTarget,
                OutputAtShift = y[nTarget],
                TotalEnergyY = eY,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Discrete Convolution y[n] = sum x[k]*h[n-k] | x={0}, h={1} | At shift n={2}: y[{2}]={3:F4} | Energy(y)={4:F3}",
                    xKind, hKind, nTarget, y[nTarget], eY)
            };
        }

        public static FourierSeriesResult AnalyzeFourierSeries(
            FourierSeriesWaveKind wave,
            int maxHarmonicN = 15,
            double fundamentalHz = 1.0,
            int points = 512)
        {
            int nHarm = Math.Max(1, Math.Min(101, maxHarmonicN));
            int nPts = Math.Max(64, Math.Min(2048, points));
            double f0 = Math.Max(0.1, fundamentalHz);
            double period = 1.0 / f0;

            var tArr = new double[nPts];
            var ideal = new double[nPts];
            var recon = new double[nPts];

            var hIdx = new double[nHarm + 1];
            var hMag = new double[nHarm + 1];

            // Compute Fourier coefficients (DC + k=1..N)
            var aK = new double[nHarm + 1];
            var bK = new double[nHarm + 1];
            for (int k = 0; k <= nHarm; k++) hIdx[k] = k;

            if (wave == FourierSeriesWaveKind.SquareWave)
            {
                for (int k = 1; k <= nHarm; k += 2)
                {
                    bK[k] = 4.0 / (Math.PI * k);
                    hMag[k] = Math.Abs(bK[k]);
                }
            }
            else if (wave == FourierSeriesWaveKind.TriangleWave)
            {
                for (int k = 1; k <= nHarm; k += 2)
                {
                    double sign = (((k - 1) / 2) % 2 == 0) ? 1.0 : -1.0;
                    bK[k] = sign * 8.0 / (Math.PI * Math.PI * k * k);
                    hMag[k] = Math.Abs(bK[k]);
                }
            }
            else if (wave == FourierSeriesWaveKind.SawtoothWave)
            {
                for (int k = 1; k <= nHarm; k++)
                {
                    double sign = (k % 2 == 1) ? 1.0 : -1.0;
                    bK[k] = sign * 2.0 / (Math.PI * k);
                    hMag[k] = Math.Abs(bK[k]);
                }
            }
            else
            {
                aK[0] = 1.0 / Math.PI;
                hMag[0] = aK[0];
                bK[1] = 0.5;
                hMag[1] = 0.5;
                for (int k = 2; k <= nHarm; k += 2)
                {
                    aK[k] = -2.0 / (Math.PI * (k * k - 1.0));
                    hMag[k] = Math.Abs(aK[k]);
                }
            }

            double sqErr = 0.0;
            double maxRecon = double.NegativeInfinity;
            double maxIdeal = double.NegativeInfinity;

            for (int i = 0; i < nPts; i++)
            {
                double t = (2.0 * period * i) / (nPts - 1);
                tArr[i] = t;
                double ph = 2.0 * Math.PI * f0 * t;
                double phaseWrap = (ph % (2.0 * Math.PI) + 2.0 * Math.PI) % (2.0 * Math.PI);

                double idVal = 0.0;
                if (wave == FourierSeriesWaveKind.SquareWave)
                    idVal = phaseWrap < Math.PI ? 1.0 : -1.0;
                else if (wave == FourierSeriesWaveKind.TriangleWave)
                {
                    double u = phaseWrap / (2.0 * Math.PI);
                    idVal = u < 0.25 ? 4.0 * u : (u < 0.75 ? 2.0 - 4.0 * u : 4.0 * u - 4.0);
                }
                else if (wave == FourierSeriesWaveKind.SawtoothWave)
                    idVal = 2.0 * ((phaseWrap < Math.PI ? phaseWrap : phaseWrap - 2.0 * Math.PI) / (2.0 * Math.PI));
                else
                    idVal = phaseWrap < Math.PI ? Math.Sin(phaseWrap) : 0.0;

                ideal[i] = idVal;
                if (idVal > maxIdeal) maxIdeal = idVal;

                double sum = aK[0];
                for (int k = 1; k <= nHarm; k++)
                    sum += aK[k] * Math.Cos(k * ph) + bK[k] * Math.Sin(k * ph);
                recon[i] = sum;
                if (sum > maxRecon) maxRecon = sum;

                double e = idVal - sum;
                sqErr += e * e;
            }

            double rmsErr = Math.Sqrt(sqErr / nPts);
            double jump = (wave == FourierSeriesWaveKind.SquareWave || wave == FourierSeriesWaveKind.SawtoothWave) ? 2.0 : 1.0;
            double gibbsPct = maxRecon > maxIdeal ? 100.0 * (maxRecon - maxIdeal) / jump : 0.0;

            return new FourierSeriesResult
            {
                TimeSec = tArr,
                IdealWave = ideal,
                ReconstructedWave = recon,
                HarmonicIndex = hIdx,
                HarmonicMag = hMag,
                ParsevalRmsError = rmsErr,
                GibbsOvershootPct = gibbsPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Fourier Series ({0}, N={1} harmonics, f0={2:F2} Hz): Parseval RMS Err={3:F4} | Gibbs Overshoot={4:F2}%",
                    wave, nHarm, f0, rmsErr, gibbsPct)
            };
        }

        /// <summary>
        /// Evaluates discrete z-plane H(z) from pole/zero locations inside or outside unit circle,
        /// computing frequency magnitude, unwrapped phase, IEEE group delay, impulse/step response,
        /// and bilinear s->z prewarped mapping check.
        /// </summary>
        public static PoleZeroPlaneResult EvaluateZPlaneSystem(
            Complex[] zeros,
            Complex[] poles,
            double gain = 1.0,
            int freqPoints = 256,
            int timePoints = 48)
        {
            Complex[] zArr = zeros ?? new Complex[0];
            Complex[] pArr = poles ?? new Complex[0];
            int nF = Math.Max(32, freqPoints);
            int nT = Math.Max(16, timePoints);

            double maxP = 0.0;
            for (int i = 0; i < pArr.Length; i++)
                if (pArr[i].Magnitude > maxP) maxP = pArr[i].Magnitude;
            bool stable = maxP < 1.0 - 1e-6;

            var fNorm = new double[nF];
            var magDb = new double[nF];
            var phDeg = new double[nF];
            var unwrapped = new double[nF];
            var grpDelay = new double[nF];

            double prevPh = 0.0;
            double accPh = 0.0;
            for (int k = 0; k < nF; k++)
            {
                double w = Math.PI * k / (nF - 1);
                fNorm[k] = w / Math.PI;
                Complex ejw = new Complex(Math.Cos(w), Math.Sin(w));
                Complex num = new Complex(gain, 0.0);
                Complex den = Complex.One;
                for (int i = 0; i < zArr.Length; i++) num *= (ejw - zArr[i]);
                for (int i = 0; i < pArr.Length; i++) den *= (ejw - pArr[i]);
                Complex h = den.Magnitude > 1e-12 ? (num / den) : new Complex(1e6, 0.0);
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-6, h.Magnitude));
                double ph = h.Phase;
                if (k == 0) accPh = ph;
                else
                {
                    double d = ph - prevPh;
                    while (d > Math.PI) d -= 2.0 * Math.PI;
                    while (d < -Math.PI) d += 2.0 * Math.PI;
                    accPh += d;
                }
                prevPh = ph;
                unwrapped[k] = accPh;
                phDeg[k] = accPh * 180.0 / Math.PI;
            }

            double dw = Math.PI / (nF - 1);
            for (int k = 0; k < nF; k++)
            {
                if (k == 0) grpDelay[k] = -(unwrapped[1] - unwrapped[0]) / dw;
                else if (k == nF - 1) grpDelay[k] = -(unwrapped[nF - 1] - unwrapped[nF - 2]) / dw;
                else grpDelay[k] = -(unwrapped[k + 1] - unwrapped[k - 1]) / (2.0 * dw);
            }

            // Expand polynomial coefficients b(z^-1) / a(z^-1) for time-domain h[n] and step y[n]
            double[] b = ExpandMonicRealPoly(zArr, gain);
            double[] a = ExpandMonicRealPoly(pArr, 1.0);
            var nAxis = new double[nT];
            var hImp = new double[nT];
            var yStep = new double[nT];

            RunDifferenceEq(b, a, nT, true, hImp);
            RunDifferenceEq(b, a, nT, false, yStep);
            for (int i = 0; i < nT; i++) nAxis[i] = i;

            return new PoleZeroPlaneResult
            {
                FreqNorm = fNorm,
                MagDb = magDb,
                PhaseDeg = phDeg,
                GroupDelaySamples = grpDelay,
                ImpulseN = nAxis,
                ImpulseH = hImp,
                StepY = yStep,
                BilinearZPoles = pArr,
                BilinearZZeros = zArr,
                MaxPoleMag = maxP,
                IsBiboStable = stable,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "z-Plane LTI ({0} zeros, {1} poles): max|p|={2:F4} -> {3} | DC Gain={4:F2} dB",
                    zArr.Length, pArr.Length, maxP, stable ? "BIBO STABLE (inside unit circle)" : "UNSTABLE (|p|>=1)", magDb[0])
            };
        }

        /// <summary>Maps continuous s-plane poles/zeros to z-plane via Bilinear Transform with prewarping.</summary>
        public static PoleZeroPlaneResult MapSPlaneBilinearToZPlane(
            Complex[] sZeros,
            Complex[] sPoles,
            double dcGain,
            double sampleRateHz,
            double prewarpFreqHz)
        {
            double fs = Math.Max(10.0, sampleRateHz);
            double t = 1.0 / fs;
            double wp = 2.0 * Math.PI * Math.Max(1.0, Math.Min(fs * 0.45, prewarpFreqHz));
            double c = wp / Math.Max(1e-9, Math.Tan(wp * t * 0.5)); // bilinear constant 2/T (prewarped)

            var zZeros = new List<Complex>();
            var zPoles = new List<Complex>();
            Complex gainC = new Complex(dcGain, 0.0);

            int nz = sZeros != null ? sZeros.Length : 0;
            int np = sPoles != null ? sPoles.Length : 0;
            for (int i = 0; i < nz; i++)
            {
                Complex sz = sZeros[i];
                zZeros.Add((c + sz) / (c - sz));
                gainC *= (c - sz);
            }
            for (int i = 0; i < np; i++)
            {
                Complex sp = sPoles[i];
                zPoles.Add((c + sp) / (c - sp));
                gainC /= (c - sp);
            }
            // Excess poles map zeros to z = -1
            for (int i = 0; i < np - nz; i++) zZeros.Add(new Complex(-1.0, 0.0));

            return EvaluateZPlaneSystem(zZeros.ToArray(), zPoles.ToArray(), gainC.Real);
        }

        public static LtiPropertyReport TestLtiProperties(Func<double[], double[]> systemOp, int length = 64)
        {
            if (systemOp == null) throw new ArgumentNullException("systemOp");
            int n = Math.Max(16, length);
            var x1 = new double[n];
            var x2 = new double[n];
            var xComb = new double[n];
            var xShift = new double[n];
            var xImp = new double[n];
            xImp[0] = 1.0;

            int shift = 5;
            for (int i = 0; i < n; i++)
            {
                x1[i] = Math.Sin(0.3 * i) + 0.5 * Math.Cos(0.7 * i);
                x2[i] = Math.Exp(-0.1 * i);
                xComb[i] = 2.5 * x1[i] - 1.3 * x2[i];
                xShift[i] = i >= shift ? x1[i - shift] : 0.0;
            }

            double[] y1 = systemOp(x1);
            double[] y2 = systemOp(x2);
            double[] yComb = systemOp(xComb);
            double[] yShift = systemOp(xShift);
            double[] yImp = systemOp(xImp);

            double linErr = 0.0;
            for (int i = 0; i < n; i++)
                linErr += Math.Abs(yComb[i] - (2.5 * y1[i] - 1.3 * y2[i]));
            linErr /= n;

            double tiErr = 0.0;
            for (int i = shift; i < n; i++)
                tiErr += Math.Abs(yShift[i] - y1[i - shift]);
            tiErr /= Math.Max(1, n - shift);

            // Causality probe: zero before t=12 must produce zero output before t=12
            var xZeroPrefix = new double[n];
            xZeroPrefix[12] = 1.0;
            double[] yCausal = systemOp(xZeroPrefix);
            double preMax = 0.0;
            for (int i = 0; i < 12; i++)
                if (Math.Abs(yCausal[i]) > preMax) preMax = Math.Abs(yCausal[i]);

            double impSum = 0.0;
            for (int i = 0; i < yImp.Length; i++) impSum += Math.Abs(yImp[i]);

            bool isLin = linErr < 1e-6;
            bool isTi = tiErr < 1e-6;
            bool isCausal = preMax < 1e-9;
            bool isBibo = !double.IsNaN(impSum) && !double.IsInfinity(impSum) && impSum < 1e5;

            return new LtiPropertyReport
            {
                IsLinear = isLin,
                IsTimeInvariant = isTi,
                IsCausal = isCausal,
                IsBiboStable = isBibo,
                LinearityResidual = linErr,
                TimeInvarianceResidual = tiErr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "LTI Probe: Linear={0} (res={1:E2}) | Shift-Invariant={2} (res={3:E2}) | Causal={4} | BIBO={5}",
                    isLin ? "YES" : "NO", linErr, isTi ? "YES" : "NO", tiErr, isCausal ? "YES" : "NO", isBibo ? "YES" : "NO")
            };
        }

        private static double[] BuildSampleSequence(SignalShapeKind kind, int len)
        {
            var s = new double[len];
            for (int i = 0; i < len; i++)
            {
                switch (kind)
                {
                    case SignalShapeKind.RectPulse:
                        s[i] = i < len / 3 ? 1.0 : 0.0;
                        break;
                    case SignalShapeKind.ExponentialDecay:
                        s[i] = Math.Exp(-0.22 * i);
                        break;
                    case SignalShapeKind.TriangularPulse:
                        int half = Math.Max(2, len / 4);
                        s[i] = i <= 2 * half ? (1.0 - Math.Abs(i - half) / (double)half) : 0.0;
                        break;
                    case SignalShapeKind.DampedSine:
                        s[i] = Math.Exp(-0.12 * i) * Math.Sin(0.55 * i);
                        break;
                    default:
                        s[i] = 1.0;
                        break;
                }
            }
            return s;
        }

        private static double[] ExpandMonicRealPoly(Complex[] roots, double scale)
        {
            var poly = new List<Complex> { Complex.One };
            for (int r = 0; r < roots.Length; r++)
            {
                Complex root = roots[r];
                var next = new List<Complex>(poly.Count + 1);
                for (int i = 0; i < poly.Count + 1; i++) next.Add(Complex.Zero);
                for (int i = 0; i < poly.Count; i++)
                {
                    next[i] += poly[i];
                    next[i + 1] -= poly[i] * root;
                }
                poly = next;
            }
            var res = new double[poly.Count];
            for (int i = 0; i < poly.Count; i++) res[i] = poly[i].Real * scale;
            return res;
        }

        private static void RunDifferenceEq(double[] b, double[] a, int nOut, bool impulse, double[] y)
        {
            for (int n = 0; n < nOut; n++)
            {
                double acc = 0.0;
                for (int k = 0; k < b.Length; k++)
                {
                    int idx = n - k;
                    if (idx >= 0)
                    {
                        double xk = impulse ? (idx == 0 ? 1.0 : 0.0) : 1.0;
                        acc += b[k] * xk;
                    }
                }
                for (int k = 1; k < a.Length; k++)
                {
                    int idx = n - k;
                    if (idx >= 0) acc -= a[k] * y[idx];
                }
                double val = acc / (Math.Abs(a[0]) > 1e-12 ? a[0] : 1.0);
                y[n] = Math.Max(-1000.0, Math.Min(1000.0, val));
            }
        }
    }
}
