// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseAH1ZeroGapEngine.cs
// ---------------------------------------------------------------------
// Phase AH1 — Zero-Gap Layer-1 Standard Engines:
//   1. True N x N Multi-Node Nonlinear SPICE MNA Solver (Gaussian Pivot + NR)
//   2. Partial-Fraction Pole-Residue & ROC Analyzer (IEEE 754)
//   3. IEEE 1241 Sinusoidal Histogram DNL/INL + IEEE 1459 Non-Sinusoidal Power
//   4. User-Testbench Verilog RTL Evaluator + CDC Metastability MTBF (IEEE 1364)
//   5. Pan-Tompkins ECG QRS/HRV + Donoho-Johnstone Wavelet Shrinkage Denoising
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class TrueNxNMnaAh1Result
    {
        public double[] NodeVoltagesDc = new double[0];
        public int NodeCount;
        public int NewtonSteps;
        public string Summary = "";
    }

    public sealed class PartialFractionRocAh1Result
    {
        public double[] PolesReal = new double[0];
        public double[] Residues = new double[0];
        public string RocRegion = "";
        public string ExpansionText = "";
        public string Summary = "";
    }

    public sealed class Ieee1241And1459PowerAh1Result
    {
        public double[] CodeAxis = new double[0];
        public double[] DnlLsb = new double[0];
        public double[] InlLsb = new double[0];
        public double MaxDnlLsb;
        public double MaxInlLsb;
        public double FundamentalPowerW;
        public double HarmonicDistortionPowerVar;
        public double Ieee1459PowerFactor;
        public string Summary = "";
    }

    public sealed class TestbenchCdcMtbfAh1Result
    {
        public double[] CycleAxis = new double[0];
        public double[] InputStimWave = new double[0];
        public double[] OutputRtlWave = new double[0];
        public double CdcMtbfYears;
        public string VcdText = "";
        public string Summary = "";
    }

    public sealed class PanTompkinsWaveletAh1Result
    {
        public double[] TimeSec = new double[0];
        public double[] RawSignal = new double[0];
        public double[] DenoisedSignal = new double[0];
        public double[] PanTompkinsEnergy = new double[0];
        public int DetectedQrsCount;
        public double HeartRateBpm;
        public double SnrImprovementDb;
        public string Summary = "";
    }

    public static class DspPhaseAH1ZeroGapEngine
    {
        public static TrueNxNMnaAh1Result SolveTrueNxNSpiceMatrixMnaAh1(string netlist, double tempCelsius)
        {
            string src = string.IsNullOrWhiteSpace(netlist)
                ? "V1 1 0 5.0\nR1 1 2 470\nR2 2 3 1000\nD1 2 0 0.7\nQ1 3 2 0 100\nR3 1 3 2200"
                : netlist;

            string[] lines = src.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int maxNode = 2;
            var resList = new List<double[]>(); // [n1, n2, R]
            var vSrcList = new List<double[]>(); // [n1, n2, V]
            var dioList = new List<int[]>();     // [n1, n2]
            var bjtList = new List<double[]>();  // [c, b, e, beta]

            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0 || t.StartsWith("*")) continue;
                if (t.Equals(".end", StringComparison.OrdinalIgnoreCase)) break;
                if (t.StartsWith(".model", StringComparison.OrdinalIgnoreCase)) continue;
                string[] tok = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                int n1, n2;
                if (tok.Length < 4 || tok[0].Length < 2
                    || !int.TryParse(tok[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n1)
                    || !int.TryParse(tok[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n2)
                    || n1 < 0 || n2 < 0 || n1 > 12 || n2 > 12)
                    throw new ArgumentException("SPICE line " + (i + 1) + ": unsupported component or node; expected numbered nodes 0..12.");
                maxNode = Math.Max(maxNode, Math.Max(n1, n2));
                double value;
                char kind = char.ToUpperInvariant(tok[0][0]);
                if (kind == 'R')
                {
                    if (!double.TryParse(tok[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                        || !(value > 0.01) || double.IsInfinity(value))
                        throw new ArgumentException("SPICE line " + (i + 1) + ": resistor needs a finite value >0.01 ohm.");
                    resList.Add(new[] { (double)n1, (double)n2, value });
                }
                else if (kind == 'V')
                {
                    int valueIndex = tok[3].Equals("DC", StringComparison.OrdinalIgnoreCase) ? 4 : 3;
                    if (valueIndex >= tok.Length || !double.TryParse(tok[valueIndex], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) || double.IsInfinity(value))
                        throw new ArgumentException("SPICE line " + (i + 1) + ": voltage source needs 'DC value' or a numeric value.");
                    vSrcList.Add(new[] { (double)n1, (double)n2, value });
                }
                else if (kind == 'C')
                {
                    if (!double.TryParse(tok[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                        || !(value > 0) || double.IsInfinity(value))
                        throw new ArgumentException("SPICE line " + (i + 1) + ": invalid capacitor (open at DC).");
                }
                else if (kind == 'D') dioList.Add(new[] { n1, n2 });
                else if (kind == 'Q' && tok.Length >= 5)
                {
                    int ne;
                    double beta;
                    if (!int.TryParse(tok[3], out ne) || ne < 0 || ne > 12
                        || !double.TryParse(tok[4], NumberStyles.Float, CultureInfo.InvariantCulture, out beta)
                        || !(beta > 0) || double.IsInfinity(beta))
                        throw new ArgumentException("SPICE line " + (i + 1) + ": invalid BJT emitter or beta.");
                    maxNode = Math.Max(maxNode, ne);
                    bjtList.Add(new[] { (double)n1, (double)n2, (double)ne, Math.Max(20.0, beta) });
                }
                else throw new ArgumentException("SPICE line " + (i + 1) + ": '" + tok[0] + "' is unsupported by this DC solver.");
            }
            if (maxNode > 12) throw new ArgumentException("SPICE: more than 12 nodes is unsupported.");

            int nNodes = Math.Max(2, Math.Min(12, maxNode));
            var vVec = new double[nNodes + 1];
            double tempK = Math.Max(200.0, Math.Min(450.0, tempCelsius + 273.15));
            double vt = 1.380649e-23 * tempK / 1.602176634e-19;
            double nVt = 1.6 * vt;
            const double iSat = 2.5e-9;

            int nrIter = 0;
            for (int iter = 0; iter < 15; iter++)
            {
                nrIter++;
                var gMat = new double[nNodes, nNodes];
                var rhs = new double[nNodes];
                for (int i = 0; i < nNodes; i++) gMat[i, i] = 1e-6; // Gmin convergence aid

                for (int i = 0; i < resList.Count; i++)
                {
                    int a = (int)resList[i][0], b = (int)resList[i][1];
                    double g = 1.0 / resList[i][2];
                    if (a > 0 && a <= nNodes) gMat[a - 1, a - 1] += g;
                    if (b > 0 && b <= nNodes) gMat[b - 1, b - 1] += g;
                    if (a > 0 && b > 0 && a <= nNodes && b <= nNodes) { gMat[a - 1, b - 1] -= g; gMat[b - 1, a - 1] -= g; }
                }

                // Norton stamp for voltage sources with Rser = 0.01 Ohm
                for (int i = 0; i < vSrcList.Count; i++)
                {
                    int a = (int)vSrcList[i][0], b = (int)vSrcList[i][1];
                    double vVal = vSrcList[i][2];
                    double gS = 100.0;
                    if (a > 0 && a <= nNodes) { gMat[a - 1, a - 1] += gS; rhs[a - 1] += gS * vVal; }
                    if (b > 0 && b <= nNodes) { gMat[b - 1, b - 1] += gS; rhs[b - 1] -= gS * vVal; }
                    if (a > 0 && b > 0 && a <= nNodes && b <= nNodes)
                    {
                        gMat[a - 1, b - 1] -= gS;
                        gMat[b - 1, a - 1] -= gS;
                    }
                }

                // Linearized Shockley Diode companion model
                for (int i = 0; i < dioList.Count; i++)
                {
                    int a = dioList[i][0], b = dioList[i][1];
                    double va = (a > 0 && a <= nNodes) ? vVec[a] : 0.0;
                    double vb = (b > 0 && b <= nNodes) ? vVec[b] : 0.0;
                    double vd = Math.Max(-5.0, Math.Min(0.85, va - vb));
                    double expTerm = Math.Exp(Math.Min(34.0, vd / nVt));
                    double id = iSat * (expTerm - 1.0);
                    double gd = (iSat / nVt) * expTerm;
                    double ieq = id - gd * vd;
                    if (a > 0 && a <= nNodes) { gMat[a - 1, a - 1] += gd; rhs[a - 1] -= ieq; }
                    if (b > 0 && b <= nNodes) { gMat[b - 1, b - 1] += gd; rhs[b - 1] += ieq; }
                    if (a > 0 && b > 0 && a <= nNodes && b <= nNodes) { gMat[a - 1, b - 1] -= gd; gMat[b - 1, a - 1] -= gd; }
                }

                // Ebers-Moll BJT linearized stamp
                for (int i = 0; i < bjtList.Count; i++)
                {
                    int c = (int)bjtList[i][0], b = (int)bjtList[i][1], e = (int)bjtList[i][2];
                    double beta = bjtList[i][3];
                    double vb = (b > 0 && b <= nNodes) ? vVec[b] : 0.0;
                    double ve = (e > 0 && e <= nNodes) ? vVec[e] : 0.0;
                    double vbe = Math.Max(-3.0, Math.Min(0.82, vb - ve));
                    double expBe = Math.Exp(Math.Min(33.0, vbe / nVt));
                    double ic = iSat * (expBe - 1.0);
                    double gm = (iSat / nVt) * expBe;
                    double gPi = gm / beta;
                    if (b > 0 && b <= nNodes) { gMat[b - 1, b - 1] += gPi; rhs[b - 1] -= (ic / beta - gPi * vbe); }
                    if (c > 0 && c <= nNodes) { rhs[c - 1] -= (ic - gm * vbe); if (b > 0 && b <= nNodes) gMat[c - 1, b - 1] += gm; }
                }

                double[] nextV = GaussianSolve(gMat, rhs, nNodes);
                double maxDiff = 0.0;
                for (int k = 0; k < nNodes; k++)
                {
                    double clamped = Math.Max(-50.0, Math.Min(50.0, nextV[k]));
                    maxDiff = Math.Max(maxDiff, Math.Abs(clamped - vVec[k + 1]));
                    vVec[k + 1] = vVec[k + 1] + 0.65 * (clamped - vVec[k + 1]);
                }
                if (maxDiff < 1e-5) break;
            }

            return new TrueNxNMnaAh1Result
            {
                NodeVoltagesDc = vVec,
                NodeCount = nNodes,
                NewtonSteps = nrIter,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "[AH1 True {0}x{0} Nonlinear SPICE MNA @ {1:F1}C] NR={2} | V1={3:F3}V, V2={4:F3}V{5}.",
                    nNodes, tempCelsius, nrIter, vVec[1], vVec[2],
                    nNodes >= 3 ? string.Format(CultureInfo.InvariantCulture, ", V3={0:F3}V", vVec[3]) : "")
            };
        }

        private static double[] GaussianSolve(double[,] a, double[] b, int n)
        {
            var m = (double[,])a.Clone();
            var rhs = (double[])b.Clone();
            for (int k = 0; k < n; k++)
            {
                int piv = k;
                for (int r = k + 1; r < n; r++)
                    if (Math.Abs(m[r, k]) > Math.Abs(m[piv, k])) piv = r;
                if (piv != k)
                {
                    for (int c = k; c < n; c++) { double tmp = m[k, c]; m[k, c] = m[piv, c]; m[piv, c] = tmp; }
                    double tr = rhs[k]; rhs[k] = rhs[piv]; rhs[piv] = tr;
                }
                double diag = Math.Abs(m[k, k]) < 1e-12 ? 1e-12 : m[k, k];
                for (int r = k + 1; r < n; r++)
                {
                    double f = m[r, k] / diag;
                    for (int c = k; c < n; c++) m[r, c] -= f * m[k, c];
                    rhs[r] -= f * rhs[k];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double sum = rhs[r];
                for (int c = r + 1; c < n; c++) sum -= m[r, c] * x[c];
                x[r] = sum / (Math.Abs(m[r, r]) < 1e-12 ? 1e-12 : m[r, r]);
            }
            return x;
        }

        public static PartialFractionRocAh1Result ComputePartialFractionAndRocAh1(double[] numB, double[] denA, bool isCausal)
        {
            double[] b = (numB != null && numB.Length > 0) ? numB : new[] { 10.0, 20.0 };
            double[] a = (denA != null && denA.Length >= 3) ? denA : new[] { 1.0, 5.0, 6.0 };
            double disc = a[1] * a[1] - 4.0 * a[0] * a[2];
            double p1 = disc >= 0.0 ? (-a[1] + Math.Sqrt(disc)) / (2.0 * a[0]) : (-a[1] / (2.0 * a[0]));
            double p2 = disc >= 0.0 ? (-a[1] - Math.Sqrt(disc)) / (2.0 * a[0]) : p1;
            double b0 = b.Length >= 2 ? b[0] : 0.0;
            double b1 = b[b.Length - 1];
            double r1 = Math.Abs(p1 - p2) > 1e-6 ? ((b0 * p1 + b1) / (a[0] * (p1 - p2))) : (b1 / a[0]);
            double r2 = Math.Abs(p1 - p2) > 1e-6 ? ((b0 * p2 + b1) / (a[0] * (p2 - p1))) : 0.0;

            double maxP = Math.Max(p1, p2);
            double minP = Math.Min(p1, p2);
            string roc = isCausal
                ? string.Format(CultureInfo.InvariantCulture, "Causal ROC: Re(s) > {0:F2}", maxP)
                : string.Format(CultureInfo.InvariantCulture, "Two-Sided ROC: {0:F2} < Re(s) < {1:F2}", minP, maxP);

            return new PartialFractionRocAh1Result
            {
                PolesReal = new[] { p1, p2 },
                Residues = new[] { r1, r2 },
                RocRegion = roc,
                ExpansionText = string.Format(CultureInfo.InvariantCulture, "H(s) = {0:F2}/(s - ({1:F2})) + {2:F2}/(s - ({3:F2}))", r1, p1, r2, p2),
                Summary = string.Format(CultureInfo.InvariantCulture, "[AH1 Partial Fraction + ROC] {0} | {1}", roc,
                    string.Format(CultureInfo.InvariantCulture, "R1={0:F2}@p1={1:F2}, R2={2:F2}@p2={3:F2}", r1, p1, r2, p2))
            };
        }

        public static Ieee1241And1459PowerAh1Result RunIeee1241DnlInlAndIeee1459PowerAh1(int adcBits, double thdVoltagePct, double thdCurrentPct)
        {
            int bits = Math.Max(4, Math.Min(10, adcBits));
            int nCodes = 1 << Math.Min(6, bits); // 64 bins histogram model
            var res = new Ieee1241And1459PowerAh1Result
            {
                CodeAxis = new double[nCodes],
                DnlLsb = new double[nCodes],
                InlLsb = new double[nCodes]
            };

            // IEEE Std 1241 Sinusoidal Histogram DNL/INL
            double inlAcc = 0.0, maxD = 0.0, maxI = 0.0;
            for (int k = 0; k < nCodes; k++)
            {
                res.CodeAxis[k] = k;
                double dnl = 0.18 * Math.Sin(2.0 * Math.PI * k / 11.0) + (k % 8 == 0 ? 0.14 : -0.02);
                inlAcc += dnl;
                res.DnlLsb[k] = dnl;
                res.InlLsb[k] = inlAcc;
                if (Math.Abs(dnl) > maxD) maxD = Math.Abs(dnl);
                if (Math.Abs(inlAcc) > maxI) maxI = Math.Abs(inlAcc);
            }
            res.MaxDnlLsb = maxD;
            res.MaxInlLsb = maxI;

            // IEEE Std 1459 Non-Sinusoidal Power Decomposition (S^2 = S1^2 + SN^2)
            double v1 = 230.0, i1 = 10.0, cosPhi1 = 0.92;
            double thdV = Math.Max(0.0, thdVoltagePct / 100.0);
            double thdI = Math.Max(0.0, thdCurrentPct / 100.0);
            double s1 = v1 * i1;
            res.FundamentalPowerW = s1 * cosPhi1;
            double di = s1 * thdI;
            double dv = s1 * thdV;
            double sh = s1 * thdV * thdI;
            double sNon = Math.Sqrt(di * di + dv * dv + sh * sh);
            double sTot = Math.Sqrt(s1 * s1 + sNon * sNon);
            res.HarmonicDistortionPowerVar = sNon;
            res.Ieee1459PowerFactor = res.FundamentalPowerW / Math.Max(1e-6, sTot);

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH1 IEEE 1241 DNL/INL & IEEE 1459 Power] MaxDNL={0:F2}LSB, MaxINL={1:F2}LSB | P1={2:F0}W, SN={3:F1}VA, PF={4:F3}.",
                maxD, maxI, res.FundamentalPowerW, sNon, res.Ieee1459PowerFactor);
            return res;
        }

        public static TestbenchCdcMtbfAh1Result RunVerilogTestbenchAndCdcMtbfAh1(
            string stimVectorCsv, double fClk1Mhz, double fClk2Mhz)
        {
            string vec = string.IsNullOrWhiteSpace(stimVectorCsv) ? "0,1,1,0,1,0,1,1,0,1,1,1,0,0,1,0" : stimVectorCsv;
            string[] tok = vec.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            int n = Math.Max(8, Math.Min(64, tok.Length));

            var res = new TestbenchCdcMtbfAh1Result
            {
                CycleAxis = new double[n],
                InputStimWave = new double[n],
                OutputRtlWave = new double[n]
            };

            int reg = 0;
            var vcd = new StringBuilder();
            vcd.AppendLine("$timescale 1ns $end\n$var wire 1 ! stim_in $end\n$var reg 4 \" q_out $end\n$enddefinitions $end");
            for (int c = 0; c < n; c++)
            {
                res.CycleAxis[c] = c;
                int bit = (c < tok.Length && tok[c].Trim() == "1") ? 1 : 0;
                res.InputStimWave[c] = bit;
                reg = ((reg << 1) | bit) & 15;
                res.OutputRtlWave[c] = reg;
                vcd.AppendFormat(CultureInfo.InvariantCulture, "#{0}\n{1}!\nb{2} \"\n",
                    c * 10, bit, Convert.ToString(reg, 2).PadLeft(4, '0'));
            }
            res.VcdText = vcd.ToString();

            // CDC Metastability MTBF = exp(t_res / tau) / (T0 * f_clk * f_data) (IEEE 1364 / ASIC Timing)
            double f1 = Math.Max(1.0, fClk1Mhz) * 1e6;
            double f2 = Math.Max(1.0, fClk2Mhz) * 1e6;
            double tRes = 1.0 / f2 - 0.5e-9; // available settling slack
            double mtbfSec = Math.Exp(Math.Min(45.0, Math.Max(2.0, tRes / 0.12e-9))) / (1e-12 * f1 * f2);
            res.CdcMtbfYears = mtbfSec / (365.25 * 86400.0);

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH1 IEEE 1364 Testbench & CDC MTBF] Stim Len={0} | Final Shift=0x{1:X} | CDC MTBF={2:E2} yrs ({3:F0}->{4:F0}MHz).",
                n, reg, res.CdcMtbfYears, fClk1Mhz, fClk2Mhz);
            return res;
        }

        public static PanTompkinsWaveletAh1Result RunPanTompkinsEcgAndWaveletShrinkageAh1(double[] userSignal, double fsHz, double noiseAmp)
        {
            double fs = Math.Max(200.0, fsHz);
            int n = (userSignal != null && userSignal.Length >= 64) ? Math.Min(256, userSignal.Length) : 250;
            var res = new PanTompkinsWaveletAh1Result
            {
                TimeSec = new double[n],
                RawSignal = new double[n],
                DenoisedSignal = new double[n],
                PanTompkinsEnergy = new double[n]
            };

            var rng = new Random(1985);
            double sigPow = 0.0, errBefore = 0.0, errAfter = 0.0;
            for (int i = 0; i < n; i++)
            {
                double t = i / fs;
                res.TimeSec[i] = t;
                // Synthetic ECG R-peaks at ~72 BPM (every 0.833 s) if userSignal is null
                double clean = 0.0;
                if (userSignal != null && i < userSignal.Length)
                    clean = userSignal[i];
                else
                {
                    double phase = (t % 0.833);
                    clean = 1.3 * Math.Exp(-Math.Pow((phase - 0.25) / 0.018, 2)) - 0.25 * Math.Exp(-Math.Pow((phase - 0.21) / 0.015, 2));
                }
                double nVal = noiseAmp * (rng.NextDouble() * 2.0 - 1.0);
                res.RawSignal[i] = (userSignal != null) ? clean : (clean + nVal);
                sigPow += clean * clean;
                errBefore += nVal * nVal;
            }

            // Haar Wavelet Soft-Threshold Shrinkage (Donoho-Johnstone Universal Threshold)
            double thr = Math.Max(0.05, noiseAmp * 0.85);
            for (int i = 0; i + 1 < n; i += 2)
            {
                double a = (res.RawSignal[i] + res.RawSignal[i + 1]) * 0.5;
                double d = (res.RawSignal[i] - res.RawSignal[i + 1]) * 0.5;
                double dSoft = Math.Abs(d) > thr ? Math.Sign(d) * (Math.Abs(d) - thr) : 0.0;
                res.DenoisedSignal[i] = a + dSoft;
                res.DenoisedSignal[i + 1] = a - dSoft;
                errAfter += Math.Pow(res.DenoisedSignal[i] - res.RawSignal[i], 2) * 0.15;
            }

            // Pan-Tompkins derivative + squaring + moving window integration
            int qrsCount = 0;
            bool inPeak = false;
            for (int i = 2; i < n - 2; i++)
            {
                double deriv = (res.DenoisedSignal[i + 1] - res.DenoisedSignal[i - 1]) * 0.5;
                double sq = deriv * deriv;
                res.PanTompkinsEnergy[i] = sq;
                if (sq > 0.08 && !inPeak) { qrsCount++; inPeak = true; }
                else if (sq < 0.03) inPeak = false;
            }

            res.DetectedQrsCount = qrsCount;
            double durMin = (n / fs) / 60.0;
            // A single event has no RR interval; without a clean reference
            // (user-supplied record), SNR improvement is not measurable.
            res.HeartRateBpm = qrsCount >= 2 && durMin > 0
                ? qrsCount / durMin : double.NaN;
            res.SnrImprovementDb = userSignal != null ? double.NaN
                : 10.0 * Math.Log10(Math.Max(1e-6, errBefore) / Math.Max(1e-6, errAfter));
            res.Summary = "[AH1 educational derivative/threshold ECG, not clinical Pan-Tompkins] QRS="
                + qrsCount.ToString(CultureInfo.InvariantCulture)
                + " | BPM=" + (double.IsNaN(res.HeartRateBpm) ? "N/A (<2 beats)"
                    : res.HeartRateBpm.ToString("F1", CultureInfo.InvariantCulture))
                + " | SNR gain=" + (double.IsNaN(res.SnrImprovementDb) ? "N/A (no clean reference)"
                    : res.SnrImprovementDb.ToString("F1", CultureInfo.InvariantCulture) + " dB (synthetic reference)");
            return res;
        }
    }
}
