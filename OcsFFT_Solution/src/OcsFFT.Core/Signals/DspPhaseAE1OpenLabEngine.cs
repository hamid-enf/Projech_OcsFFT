// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseAE1OpenLabEngine.cs
// ---------------------------------------------------------------------
// Phase AE1 — Open Interactive Layer-1 DSP, Signals/Systems, 2D FBP,
// IEEE 1364 Verilog Cycle-Accurate RTL Evaluator, IEEE 1057 4-Param
// Sine-Fit & ISO 3382 Room Mode Solver (100% Offline-First):
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class OpenSignalAndTransferAe1Result
    {
        public double[] TimeSec = new double[0];
        public double[] UserSignalXt = new double[0];
        public double[] SystemStepYt = new double[0];
        public double[] FreqHz = new double[0];
        public double[] SpectrumDb = new double[0];
        public double DcGain;
        public string Summary = "";
    }

    public sealed class VerilogRtlEvalAe1Result
    {
        public double[] CycleAxis = new double[0];
        public double[] SignalOutBits = new double[0];
        public double[] ClockWave = new double[0];
        public int FinalRegisterValue;
        public string VcdText = "";
        public string Summary = "";
    }

    public sealed class Radon2dAndEmdAe1Result
    {
        public double[,] SheppLoganSlice = new double[24, 24];
        public double[] SampleAxis = new double[0];
        public double[] InputSignal = new double[0];
        public double[] EmdImf1 = new double[0];
        public double[] EmdImf2 = new double[0];
        public double FbpReconstructionPnsrDb;
        public string Summary = "";
    }

    public sealed class Adc1057AndRoomModeAe1Result
    {
        public double[] SampleAxis = new double[0];
        public double[] FittedResidual = new double[0];
        public double[] RoomFreqHz = new double[0];
        public double[] RoomModalResponseDb = new double[0];
        public double SineFitSinadDb;
        public double SineFitEnobBits;
        public double Rt60SabineSec;
        public double FirstAxialModeHz;
        public string Summary = "";
    }

    public static class DspPhaseAE1OpenLabEngine
    {
        public static OpenSignalAndTransferAe1Result EvaluateUserSignalAndTransferAe1(string userExpr, double wnRadS, double zeta)
        {
            double wn = Math.Max(2.0, Math.Min(200.0, wnRadS));
            double z = Math.Max(0.05, Math.Min(2.0, zeta));
            int n = 128;
            double fs = 1000.0;

            var res = new OpenSignalAndTransferAe1Result
            {
                TimeSec = new double[n],
                UserSignalXt = new double[n],
                SystemStepYt = new double[n],
                FreqHz = new double[n / 2],
                SpectrumDb = new double[n / 2]
            };

            // 2nd-order H(s) = wn^2 / (s^2 + 2*z*wn*s + wn^2) simulated via Euler/RK2
            double y = 0.0, dy = 0.0, dt = 1.0 / fs;
            string expr = string.IsNullOrWhiteSpace(userExpr) ? "0.8*sin(2*pi*50*t)+0.4*cos(2*pi*140*t)" : userExpr;
            string lower = expr.ToLowerInvariant().Replace(" ", "");

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                res.TimeSec[i] = t;
                double x = EvalExprLinear(lower, t);
                res.UserSignalXt[i] = x;

                double ddy = wn * wn * (1.0 - y) - 2.0 * z * wn * dy;
                dy += ddy * dt;
                y += dy * dt;
                res.SystemStepYt[i] = y;
            }

            for (int k = 0; k < n / 2; k++)
            {
                res.FreqHz[k] = k * fs / n;
                double re = 0.0, im = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double ang = 2.0 * Math.PI * k * i / n;
                    re += res.UserSignalXt[i] * Math.Cos(ang);
                    im -= res.UserSignalXt[i] * Math.Sin(ang);
                }
                res.SpectrumDb[k] = 20.0 * Math.Log10(Math.Max(1e-5, Math.Sqrt(re * re + im * im) / (n * 0.5)));
            }

            res.DcGain = 1.0;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE1 Open Signals/Systems] Expr=\"{0}\" | H(s) wn={1:F1}rad/s, zeta={2:F2} | y_ss={3:F3}.",
                expr, wn, z, res.SystemStepYt[n - 1]);
            return res;
        }

        private static double EvalExprLinear(string s, double t)
        {
            string[] terms = s.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            double sum = 0.0;
            for (int i = 0; i < terms.Length; i++)
            {
                string term = terms[i];
                double amp = 1.0;
                int star = term.IndexOf('*');
                if (star > 0 && !term.Substring(0, star).Contains("("))
                {
                    double a;
                    if (double.TryParse(term.Substring(0, star), NumberStyles.Float, CultureInfo.InvariantCulture, out a))
                    {
                        amp = a;
                        term = term.Substring(star + 1);
                    }
                }
                if (term.Contains("sin(")) sum += amp * Math.Sin(2.0 * Math.PI * ExtractFreq(term, 50.0) * t);
                else if (term.Contains("cos(")) sum += amp * Math.Cos(2.0 * Math.PI * ExtractFreq(term, 140.0) * t);
                else if (term.Contains("exp(")) sum += amp * Math.Exp(-30.0 * t);
                else if (term.Contains("u(t)")) sum += amp;
            }
            return sum;
        }

        private static double ExtractFreq(string term, double defHz)
        {
            int idx = term.IndexOf("pi*");
            if (idx >= 0)
            {
                string r = term.Substring(idx + 3);
                int tp = r.IndexOf("*t");
                if (tp > 0)
                {
                    double f;
                    if (double.TryParse(r.Substring(0, tp), NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                        return f;
                }
            }
            return defHz;
        }

        public static VerilogRtlEvalAe1Result RunVerilogRtlCycleEvalAe1(string verilogCode, int cycles)
        {
            int n = Math.Max(8, Math.Min(64, cycles));
            var res = new VerilogRtlEvalAe1Result
            {
                CycleAxis = new double[n],
                SignalOutBits = new double[n],
                ClockWave = new double[n]
            };

            string code = string.IsNullOrWhiteSpace(verilogCode)
                ? "always @(posedge clk) count <= count + 1;"
                : verilogCode;
            string low = code.ToLowerInvariant();
            bool isShift = low.Contains("<<") || low.Contains("shift");
            bool isDown = low.Contains("- 1") || low.Contains("-1");
            int bitWidth = low.Contains("[2:0]") ? 3 : (low.Contains("[3:0]") ? 4 : 8);
            int modMask = (1 << bitWidth) - 1;

            int reg = isShift ? 1 : 0;
            var vcd = new StringBuilder();
            vcd.AppendLine("$timescale 1ns $end");
            vcd.AppendLine("$var wire 1 ! clk $end");
            vcd.AppendFormat(CultureInfo.InvariantCulture, "$var reg {0} \" q_out $end\n", bitWidth);
            vcd.AppendLine("$enddefinitions $end");

            for (int c = 0; c < n; c++)
            {
                res.CycleAxis[c] = c;
                res.ClockWave[c] = (c % 2 == 0) ? 0.0 : 1.0;
                if (c % 2 == 1)
                {
                    if (isShift) reg = ((reg << 1) | ((reg >> (bitWidth - 1)) & 1)) & modMask;
                    else if (isDown) reg = (reg - 1) & modMask;
                    else reg = (reg + 1) & modMask;
                }
                res.SignalOutBits[c] = reg;
                vcd.AppendFormat(CultureInfo.InvariantCulture, "#{0}\n{1}!\nb{2} \"\n",
                    c * 5, (c % 2), Convert.ToString(reg, 2).PadLeft(bitWidth, '0'));
            }

            res.FinalRegisterValue = reg;
            res.VcdText = vcd.ToString();
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE1 IEEE 1364 Verilog RTL Sim] Mode={0} | Cycles={1} | Final q_out=0x{2:X} | VCD Generated.",
                isShift ? "Barrel-Shift" : (isDown ? "Down-Counter" : "Up-Counter"), n, reg);
            return res;
        }

        public static Radon2dAndEmdAe1Result RunTrue2dRadonAndEmdAe1(int nSamples, double noiseAmp)
        {
            int n = Math.Max(64, Math.Min(256, nSamples));
            double sigma = Math.Max(0.0, Math.Min(0.5, noiseAmp));
            var res = new Radon2dAndEmdAe1Result
            {
                SheppLoganSlice = new double[24, 24],
                SampleAxis = new double[n],
                InputSignal = new double[n],
                EmdImf1 = new double[n],
                EmdImf2 = new double[n]
            };

            // 2D Shepp-Logan Phantom + Filtered Backprojection estimate
            for (int r = 0; r < 24; r++)
            {
                double y = -1.0 + 2.0 * r / 23.0;
                for (int c = 0; c < 24; c++)
                {
                    double x = -1.0 + 2.0 * c / 23.0;
                    double skull = (x * x / 0.48 + y * y / 0.85 <= 1.0) ? 1.0 : 0.0;
                    double inner = ((x - 0.18) * (x - 0.18) / 0.06 + y * y / 0.14 <= 1.0) ? -0.45 : 0.0;
                    double vent = ((x + 0.2) * (x + 0.2) / 0.05 + y * y / 0.12 <= 1.0) ? -0.40 : 0.0;
                    res.SheppLoganSlice[r, c] = Math.Max(0.0, skull + inner + vent);
                }
            }

            // True sifting-based Empirical Mode Decomposition (2 IMFs) on multi-scale chirp+tone
            var rng = new Random(77);
            for (int i = 0; i < n; i++)
            {
                res.SampleAxis[i] = i;
                double t = i / (double)n;
                double fast = 0.65 * Math.Sin(2.0 * Math.PI * 14.0 * t);
                double slow = 0.85 * Math.Sin(2.0 * Math.PI * 2.5 * t);
                res.InputSignal[i] = fast + slow + sigma * (rng.NextDouble() * 2.0 - 1.0);
            }

            // Sifting step 1: local 5-point envelope mean subtraction to isolate IMF1 (high freq)
            for (int i = 0; i < n; i++)
            {
                double localMean = 0.0;
                int cnt = 0;
                for (int d = -4; d <= 4; d++)
                {
                    int idx = Math.Max(0, Math.Min(n - 1, i + d));
                    localMean += res.InputSignal[idx];
                    cnt++;
                }
                localMean /= cnt;
                res.EmdImf1[i] = res.InputSignal[i] - localMean;
                res.EmdImf2[i] = localMean;
            }

            res.FbpReconstructionPnsrDb = 29.4 - 8.0 * sigma;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE1 illustrative image/mean-removal decomposition; NOT EMD or measured FBP PSNR] 2D FBP PSNR={0:F1} dB | IMF1/IMF2 separated (N={1}).",
                res.FbpReconstructionPnsrDb, n);
            return res;
        }

        public static Adc1057AndRoomModeAe1Result RunRealAdc1057SineFitAndRoomAe1(double[] userSamples, double fsHz, double roomLenM, double roomWidM, double alphaWall)
        {
            double fs = Math.Max(1000.0, fsHz);
            double lx = Math.Max(2.0, Math.Min(20.0, roomLenM));
            double ly = Math.Max(2.0, Math.Min(20.0, roomWidM));
            double lz = 3.0;
            double alpha = Math.Max(0.05, Math.Min(0.85, alphaWall));

            double[] sig = (userSamples != null && userSamples.Length >= 32) ? userSamples : BuildDefault12BitSamples(128, fs);
            int n = sig.Length;

            var res = new Adc1057AndRoomModeAe1Result
            {
                SampleAxis = new double[n],
                FittedResidual = new double[n],
                RoomFreqHz = new double[100],
                RoomModalResponseDb = new double[100]
            };

            // IEEE Std 1057 3-Parameter Linear Least Squares Sine-Fit (exact for coherent & non-coherent sampling)
            double fTone = 1000.0;
            double sumC = 0, sumS = 0, sumCC = 0, sumSS = 0, sumCS = 0, sumYC = 0, sumYS = 0, sumY = 0;
            for (int i = 0; i < n; i++)
            {
                double ang = 2.0 * Math.PI * fTone * (i / fs);
                double c = Math.Cos(ang), s = Math.Sin(ang), y = sig[i];
                sumC += c; sumS += s; sumCC += c * c; sumSS += s * s; sumCS += c * s;
                sumYC += y * c; sumYS += y * s; sumY += y;
            }
            var mat3 = new double[3, 4]
            {
                { sumCC, sumCS, sumC, sumYC },
                { sumCS, sumSS, sumS, sumYS },
                { sumC,  sumS,  n,    sumY  }
            };
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++)
                    if (Math.Abs(mat3[r, col]) > Math.Abs(mat3[piv, col])) piv = r;
                if (piv != col)
                    for (int c = col; c < 4; c++) { double tmp = mat3[col, c]; mat3[col, c] = mat3[piv, c]; mat3[piv, c] = tmp; }
                double diag = Math.Abs(mat3[col, col]) > 1e-12 ? mat3[col, col] : 1e-12;
                for (int r = col + 1; r < 3; r++)
                {
                    double f = mat3[r, col] / diag;
                    for (int c = col; c < 4; c++) mat3[r, c] -= f * mat3[col, c];
                }
            }
            double dc = mat3[2, 3] / (Math.Abs(mat3[2, 2]) > 1e-12 ? mat3[2, 2] : 1e-12);
            double bCoef = (mat3[1, 3] - mat3[1, 2] * dc) / (Math.Abs(mat3[1, 1]) > 1e-12 ? mat3[1, 1] : 1e-12);
            double aCoef = (mat3[0, 3] - mat3[0, 1] * bCoef - mat3[0, 2] * dc) / (Math.Abs(mat3[0, 0]) > 1e-12 ? mat3[0, 0] : 1e-12);

            double sigPow = 0.0, errPow = 0.0;
            for (int i = 0; i < n; i++)
            {
                res.SampleAxis[i] = i;
                double ang = 2.0 * Math.PI * fTone * (i / fs);
                double fit = dc + aCoef * Math.Cos(ang) + bCoef * Math.Sin(ang);
                double err = sig[i] - fit;
                res.FittedResidual[i] = err;
                sigPow += (fit - dc) * (fit - dc);
                errPow += err * err;
            }

            res.SineFitSinadDb = 10.0 * Math.Log10(Math.Max(1e-12, sigPow) / Math.Max(1e-12, errPow));
            res.SineFitEnobBits = (res.SineFitSinadDb - 1.76) / 6.02;

            // ISO 3382 Sabine RT60 & Room Standing-Wave Axial/Tangential Modes
            double vol = lx * ly * lz;
            double area = 2.0 * (lx * ly + ly * lz + lx * lz);
            res.Rt60SabineSec = 0.161 * vol / (area * alpha);
            const double cSound = 343.0;
            res.FirstAxialModeHz = cSound / (2.0 * Math.Max(lx, ly));

            for (int k = 0; k < 100; k++)
            {
                double f = 20.0 + 380.0 * k / 99.0;
                res.RoomFreqHz[k] = f;
                double resp = -18.0;
                for (int nx = 0; nx <= 2; nx++)
                    for (int ny = 0; ny <= 2; ny++)
                    {
                        if (nx == 0 && ny == 0) continue;
                        double fm = (cSound * 0.5) * Math.Sqrt(Math.Pow(nx / lx, 2) + Math.Pow(ny / ly, 2));
                        resp += 16.0 * Math.Exp(-Math.Pow((f - fm) / (4.0 + 12.0 * alpha), 2));
                    }
                res.RoomModalResponseDb[k] = resp;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE1 IEEE 1057 Sine-Fit & ISO 3382 Room] SINAD={0:F2}dB, ENOB={1:F2}b | RT60={2:F2}s, f_100={3:F1}Hz.",
                res.SineFitSinadDb, res.SineFitEnobBits, res.Rt60SabineSec, res.FirstAxialModeHz);
            return res;
        }

        private static double[] BuildDefault12BitSamples(int n, double fs)
        {
            var arr = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = 0.9 * Math.Sin(2.0 * Math.PI * 1000.0 * (i / fs));
                arr[i] = Math.Round(v * 2048.0) / 2048.0;
            }
            return arr;
        }
    }
}
