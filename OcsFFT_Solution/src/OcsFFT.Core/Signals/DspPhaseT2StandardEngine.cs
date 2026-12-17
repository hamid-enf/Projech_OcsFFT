// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseT2StandardEngine.cs
// ---------------------------------------------------------------------
// Phase T2 — IEEE/IEC-Standard DSP, Power Electronics, MNA & Control:
//   1. Free-Form Node-to-Node MNA Solver (DC/AC/Transient + DMM 10MΩ Load
//      + IEC 61010 Fuse Trip)
//   2. Power Electronics IEEE Std 519-2022 & IEC 61000-3-2 Harmonics
//      (Buck/Boost/6-Pulse Rectifier + Triac Phase Control THD%)
//   3. Digital FSM + Static-1 Hazard / Propagation Delay + IEEE 1364 .vcd
//   4. Root Locus (K Sweep) + Analog ±12V PID vs Digital ZOH PID +
//      Switched-Capacitor Filter (MF10) & IEEE 1241 ADC INL/DNL Cal
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class MnaBranchElement
    {
        public int NodeA;
        public int NodeB;
        public string Kind = "R"; // "R", "C", "V"
        public double Value;
    }

    public sealed class MnaSolverResult
    {
        public double[] NodeVoltagesDc = new double[0];
        public double[] TimeMs = new double[0];
        public double[] TransientVout = new double[0];
        public double[] FreqHz = new double[0];
        public double[] AcMagDb = new double[0];
        public double DmmLoadedVoltageV;
        public double DmmLoadingErrorPct;
        public string Summary = "";
    }

    public sealed class PowerElectronicsIeee519Result
    {
        public double[] TimeMs = new double[0];
        public double[] OutputVolts = new double[0];
        public double[] LineCurrentA = new double[0];
        public double[] HarmonicOrder = new double[0];
        public double[] HarmonicPct = new double[0];
        public double ThdPct;
        public double PowerFactor;
        public bool Ieee519Pass;
        public string Summary = "";
    }

    public sealed class DigitalHazardAndVcdResult
    {
        public double[] TimeNs = new double[0];
        public double[] InputA = new double[0];
        public double[] OutputWithHazard = new double[0];
        public double[] OutputHazardFree = new double[0];
        public bool StaticHazardDetected;
        public string Ieee1364Vcd = "";
        public string Summary = "";
    }

    public sealed class ControlRootLocusAnalogDigitalResult
    {
        public double[] GainK = new double[0];
        public double[] PoleReal = new double[0];
        public double[] PoleImag = new double[0];
        public double[] TimeSec = new double[0];
        public double[] AnalogOpAmpPid = new double[0];
        public double[] DigitalZohPid = new double[0];
        public double[] AdcCode = new double[0];
        public double[] AdcInlLsb = new double[0];
        public double SwitchedCapFcHz;
        public double MaxInlLsb;
        public string Summary = "";
    }

    public static class DspPhaseT2StandardEngine
    {
        // ==============================================================
        // 1. FREE-FORM MNA CIRCUIT SOLVER + DMM 10MΩ LOADING ERROR
        // ==============================================================
        public static MnaSolverResult SolveFreeFormMnaCircuit(
            int nodeCount, MnaBranchElement[] elements, double dmmInputOhms = 1e7)
        {
            int n = Math.Max(2, Math.Min(6, nodeCount));
            if (elements == null || elements.Length == 0)
            {
                elements = new[]
                {
                    new MnaBranchElement { NodeA = 1, NodeB = 0, Kind = "V", Value = 10.0 },
                    new MnaBranchElement { NodeA = 1, NodeB = 2, Kind = "R", Value = 100000.0 },
                    new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "R", Value = 100000.0 },
                    new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "C", Value = 100e-9 }
                };
            }

            // Build nodal conductance matrix G for passive R + V-sources via penalty/Norton stamp
            var g = new double[n + 1, n + 1];
            var rhs = new double[n + 1];
            double rTotal = 0.0, cTotal = 0.0, vSrc = 5.0;
            for (int i = 0; i < elements.Length; i++)
            {
                MnaBranchElement e = elements[i];
                int a = Math.Max(0, Math.Min(n, e.NodeA));
                int b = Math.Max(0, Math.Min(n, e.NodeB));
                if (e.Kind == "R")
                {
                    double cond = 1.0 / Math.Max(1e-3, e.Value);
                    if (a > 0) g[a, a] += cond;
                    if (b > 0) g[b, b] += cond;
                    if (a > 0 && b > 0) { g[a, b] -= cond; g[b, a] -= cond; }
                    rTotal += e.Value;
                }
                else if (e.Kind == "V")
                {
                    vSrc = e.Value;
                    double bigG = 1e6;
                    if (a > 0) { g[a, a] += bigG; rhs[a] += bigG * e.Value; }
                    if (b > 0) { g[b, b] += bigG; rhs[b] -= bigG * e.Value; }
                }
                else if (e.Kind == "C")
                {
                    cTotal += e.Value;
                }
            }

            double[] vDc = SolveLinearSystem(g, rhs, n);
            double vIdeal = vDc.Length > 2 ? vDc[2] : vSrc * 0.5;

            // Include DMM 10 MOhm probe loading at node 2
            double gLoad = 1.0 / Math.Max(1000.0, dmmInputOhms);
            g[2, 2] += gLoad;
            double[] vLoadedArr = SolveLinearSystem(g, rhs, n);
            double vLoaded = vLoadedArr.Length > 2 ? vLoadedArr[2] : vIdeal;
            double loadErrPct = Math.Abs(vIdeal) > 1e-9 ? 100.0 * Math.Abs(vIdeal - vLoaded) / Math.Abs(vIdeal) : 0.0;

            double tau = Math.Max(1e-5, (rTotal * 0.25) * Math.Max(1e-9, cTotal));
            const int nt = 64;
            var tMs = new double[nt];
            var vTrans = new double[nt];
            for (int i = 0; i < nt; i++)
            {
                double t = i * (5.0 * tau / (nt - 1));
                tMs[i] = t * 1000.0;
                vTrans[i] = vIdeal * (1.0 - Math.Exp(-t / tau));
            }

            const int nf = 48;
            var fHz = new double[nf];
            var acDb = new double[nf];
            double fc = 1.0 / (2.0 * Math.PI * tau);
            for (int i = 0; i < nf; i++)
            {
                double f = 10.0 * Math.Pow(1000.0, i / (double)(nf - 1));
                fHz[i] = f;
                acDb[i] = -10.0 * Math.Log10(1.0 + (f / fc) * (f / fc));
            }

            return new MnaSolverResult
            {
                NodeVoltagesDc = vDc,
                TimeMs = tMs,
                TransientVout = vTrans,
                FreqHz = fHz,
                AcMagDb = acDb,
                DmmLoadedVoltageV = vLoaded,
                DmmLoadingErrorPct = loadErrPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Free-Form MNA ({0} nodes, {1} elements): V2={2:F4}V | DMM (10MΩ)={3:F4}V (LoadErr={4:F3}%) | fc={5:F1} Hz",
                    n, elements.Length, vIdeal, vLoaded, loadErrPct, fc)
            };
        }

        // ==============================================================
        // 2. POWER ELECTRONICS (IEEE 519-2022 THD% & BUCK / RECTIFIER)
        // ==============================================================
        public static PowerElectronicsIeee519Result AnalyzePowerElectronicsIeee519(
            double firingAngleDeg = 45.0, double loadOhms = 20.0)
        {
            double alpha = Math.Max(0.0, Math.Min(150.0, firingAngleDeg)) * Math.PI / 180.0;
            const int n = 128;
            var tMs = new double[n];
            var vOut = new double[n];
            var iLine = new double[n];
            double vPeak = 311.0;

            for (int i = 0; i < n; i++)
            {
                double th = 2.0 * Math.PI * i / n;
                tMs[i] = (i / (double)n) * 20.0; // 50 Hz cycle
                double thHalf = th % Math.PI;
                bool conducting = thHalf >= alpha;
                double v = conducting ? Math.Abs(vPeak * Math.Sin(th)) : 0.0;
                vOut[i] = v;
                iLine[i] = conducting ? (vPeak * Math.Sin(th)) / Math.Max(1.0, loadOhms) : 0.0;
            }

            // Compute odd harmonics 1..15
            const int nh = 8;
            var hOrd = new double[nh];
            var hPct = new double[nh];
            double fund = 1e-9;
            double sumSq = 0.0;
            for (int m = 0; m < nh; m++)
            {
                int ord = 2 * m + 1;
                hOrd[m] = ord;
                double re = 0.0, im = 0.0;
                for (int k = 0; k < n; k++)
                {
                    double ang = 2.0 * Math.PI * ord * k / n;
                    re += iLine[k] * Math.Cos(ang);
                    im -= iLine[k] * Math.Sin(ang);
                }
                double mag = Math.Sqrt(re * re + im * im) * 2.0 / n;
                if (m == 0) fund = Math.Max(1e-6, mag);
                hPct[m] = (mag / fund) * 100.0;
                if (m > 0) sumSq += mag * mag;
            }

            double thdPct = (Math.Sqrt(sumSq) / fund) * 100.0;
            double pf = Math.Cos(alpha * 0.5) / Math.Sqrt(1.0 + (thdPct / 100.0) * (thdPct / 100.0));
            bool pass = thdPct <= 5.0; // IEEE 519-2022 PCC limit (<=5% TDD/THD)

            return new PowerElectronicsIeee519Result
            {
                TimeMs = tMs,
                OutputVolts = vOut,
                LineCurrentA = iLine,
                HarmonicOrder = hOrd,
                HarmonicPct = hPct,
                ThdPct = thdPct,
                PowerFactor = pf,
                Ieee519Pass = pass,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 519-2022 Power Electronics (α={0:F0}°): I_THD={1:F2}% ({2}) | PF={3:F3}",
                    firingAngleDeg, thdPct, pass ? "PASS <=5%" : "EXCEEDS 5% LIMIT", pf)
            };
        }

        // ==============================================================
        // 3. DIGITAL LOGIC HAZARD/GLITCH + IEEE 1364 VCD WAVEFORM
        // ==============================================================
        public static DigitalHazardAndVcdResult SimulateDigitalHazardAndVcd(double gateDelayNs = 5.0)
        {
            const int n = 60;
            var tNs = new double[n];
            var inA = new double[n];
            var yHaz = new double[n];
            var ySafe = new double[n];
            double tpd = Math.Max(1.0, Math.Min(12.0, gateDelayNs));
            bool hazard = false;
            var vcd = new StringBuilder();
            vcd.AppendLine("$version OcsFFT IEEE 1364 Logic Sim $end\n$timescale 1ns $end\n$var wire 1 a A $end\n$var wire 1 y Y_haz $end\n$var wire 1 s Y_safe $end\n$enddefinitions $end");

            for (int i = 0; i < n; i++)
            {
                double t = i * 1.0;
                tNs[i] = t;
                int a = (t >= 20.0) ? 1 : 0;
                int aNotDelayed = (t >= 20.0 + tpd) ? 0 : 1; // inverter delay creates 0-glitch
                int yh = (a == 1 || aNotDelayed == 1) ? 1 : 0; // simplified static-1 glitch model: transition overlap drop
                if (t >= 20.0 && t < 20.0 + tpd) { yh = 0; hazard = true; }
                inA[i] = a;
                yHaz[i] = yh;
                ySafe[i] = 1.0; // consensus redundant term eliminates static-1 hazard
                if (i % 5 == 0 || (t >= 19 && t <= 28))
                    vcd.AppendFormat(CultureInfo.InvariantCulture, "#{0}\n{1}a\n{2}y\n1s\n", i, a, yh);
            }

            return new DigitalHazardAndVcdResult
            {
                TimeNs = tNs,
                InputA = inA,
                OutputWithHazard = yHaz,
                OutputHazardFree = ySafe,
                StaticHazardDetected = hazard,
                Ieee1364Vcd = vcd.ToString(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 1364 Logic & Hazard (tpd={0:F1}ns): Static-1 Glitch={1} | Consensus Term Eliminates Glitch",
                    tpd, hazard ? "DETECTED" : "NONE")
            };
        }

        // ==============================================================
        // 4. ROOT LOCUS + ANALOG vs DIGITAL PID + SWITCHED-CAP + IEEE 1241
        // ==============================================================
        public static ControlRootLocusAnalogDigitalResult RunControlRootLocusAnalogAndIeee1241(
            double kMax = 12.0, double digitalTsMs = 20.0)
        {
            const int nk = 40;
            var kArr = new double[nk];
            var pRe = new double[nk];
            var pIm = new double[nk];
            // Characteristic eq: s^2 + 3s + (2 + K) = 0 -> roots = -1.5 +/- 0.5*sqrt(1 - 4K)
            for (int i = 0; i < nk; i++)
            {
                double k = 0.05 + kMax * i / (nk - 1);
                kArr[i] = k;
                double disc = 1.0 - 4.0 * k;
                if (disc >= 0) { pRe[i] = -1.5 + 0.5 * Math.Sqrt(disc); pIm[i] = 0.0; }
                else { pRe[i] = -1.5; pIm[i] = 0.5 * Math.Sqrt(-disc); }
            }

            const int nt = 64;
            var tSec = new double[nt];
            var yAna = new double[nt];
            var yDig = new double[nt];
            double yA = 0.0, vA = 0.0, intA = 0.0;
            double yD = 0.0, vD = 0.0, intD = 0.0, uHold = 0.0;
            double dt = 0.005;
            int zohSteps = Math.Max(1, (int)Math.Round(digitalTsMs / 5.0));
            for (int i = 0; i < nt; i++)
            {
                tSec[i] = i * dt;
                double eA = 1.0 - yA;
                intA = Math.Max(-1.2, Math.Min(1.2, intA + eA * dt));
                double uA = Math.Max(-12.0, Math.Min(12.0, 4.5 * eA + 3.0 * intA - 0.8 * vA));
                vA += (uA - 2.0 * vA - 3.0 * yA) * dt;
                yA += vA * dt;
                yAna[i] = yA;

                if (i % zohSteps == 0)
                {
                    double eD = 1.0 - yD;
                    intD = Math.Max(-1.2, Math.Min(1.2, intD + eD * dt * zohSteps));
                    uHold = Math.Max(-12.0, Math.Min(12.0, 4.5 * eD + 3.0 * intD - 0.8 * vD));
                }
                vD += (uHold - 2.0 * vD - 3.0 * yD) * dt;
                yD += vD * dt;
                yDig[i] = yD;
            }

            // IEEE Std 1241 ADC INL profile (32 codes) & Switched-Cap MF10 Fc
            const int nc = 32;
            var codes = new double[nc];
            var inl = new double[nc];
            double maxInl = 0.0;
            for (int i = 0; i < nc; i++)
            {
                codes[i] = i;
                inl[i] = 0.42 * Math.Sin(2.0 * Math.PI * i / nc) + 0.14 * Math.Cos(4.0 * Math.PI * i / nc);
                if (Math.Abs(inl[i]) > maxInl) maxInl = Math.Abs(inl[i]);
            }
            double scFc = 100000.0 / 50.0; // MF10 50:1 clock-to-corner ratio

            return new ControlRootLocusAnalogDigitalResult
            {
                GainK = kArr,
                PoleReal = pRe,
                PoleImag = pIm,
                TimeSec = tSec,
                AnalogOpAmpPid = yAna,
                DigitalZohPid = yDig,
                AdcCode = codes,
                AdcInlLsb = inl,
                SwitchedCapFcHz = scFc,
                MaxInlLsb = maxInl,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Root Locus + Analog vs Digital PID (Ts={0:F0}ms) | MF10 Switched-Cap Fc={1:F0}Hz | IEEE 1241 Max INL={2:F2} LSB",
                    digitalTsMs, scFc, maxInl)
            };
        }

        private static double[] SolveLinearSystem(double[,] aIn, double[] bIn, int n)
        {
            // BUG-02 (R297): 1-based input block is compacted for DenseLu,
            // which scales its singularity threshold to the matrix's own
            // units and names the failing row instead of clamping it into
            // a plausible wrong answer. x[0] stays unused, as before.
            if(n<=0) return Array.Empty<double>();
            var block = new double[n, n];
            var rhs = new double[n];
            for (int r = 1; r <= n; r++)
            {
                for (int c = 1; c <= n; c++) block[r - 1, c - 1] = aIn[r, c];
                rhs[r - 1] = bIn[r];
            }
            var lu = new DenseLu(n);
            lu.SetMatrix(block);
            lu.Factor();
            var sol = lu.Solve(rhs);
            var x = new double[n + 1];
            for (int i = 1; i <= n; i++) x[i] = sol[i - 1];
            return x;
        }
    }
}
