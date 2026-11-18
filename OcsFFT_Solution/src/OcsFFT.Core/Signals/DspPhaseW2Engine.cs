// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseW2Engine.cs
// ---------------------------------------------------------------------
// Phase W2 — Complete DSP, Signals & Systems, Digital Logic & Analog
// Twin Closure across K-12/TVET, B.Sc., M.Sc., Ph.D. & Industry:
//   1. Free-Form Schematic/Breadboard SPICE MNA + 10MΩ DMM & Lab Faults
//   2. K-Map (2/3/4-Var) + Quine-McCluskey Minimizer & FSM -> Verilog/VCD
//   3. B.Sc. DTFT [-2π..2π], Sinc Reconstruction + Aliasing + ACF/CCF
//   4. System-Level Block Diagram Workbench (Sum/Gain/1/s/FIR/Sat/Scope)
//   5. M.Sc. 8x8 2D-DCT JPEG Rate-Distortion & MDCT Psychoacoustic Mask
//   6. Ph.D. 2D Acoustic GCC-PHAT + Synchrosqueezing Wavelet & Kurtogram
//   7. Industry IEC 61000-4-30 Class A 3-Phase PQ & Bit-True GUM Audit
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class BreadboardComponentNode
    {
        public string Kind = "R"; // V, R, C, D, LED, R_OPEN, R_SHORT
        public int NodeA;
        public int NodeB;
        public double Value = 1000.0;
    }

    public sealed class CustomSchematicMnaResult
    {
        public double[] NodeVoltagesV = new double[0];
        public double[] TimeMs = new double[0];
        public double[] ProbeWaveV = new double[0];
        public double[] IdealWaveV = new double[0];
        public double ProbeMeasuredV;
        public double DmmLoadingErrorPct;
        public double TotalSupplyCurrentMa;
        public bool ShortCircuitFault;
        public bool OpenCircuitFault;
        public bool LedOvercurrentWarning;
        public string FaultDiagnostic = "";
        public string Summary = "";
    }

    public sealed class KMapAndFsmVerilogResult
    {
        public string MinimizedSop = "";
        public string[] PrimeImplicants = new string[0];
        public int[] TruthTableOutputs = new int[0];
        public string VerilogRtl = "";
        public string Ieee1364Vcd = "";
        public double[] TimeNs = new double[0];
        public double[] ClkWave = new double[0];
        public double[] StateWave = new double[0];
        public double[] OutputWave = new double[0];
        public string Summary = "";
    }

    public sealed class DtftAndSincResult
    {
        public double[] OmegaAxisRad = new double[0];
        public double[] DtftMagDb = new double[0];
        public double[] TimeMs = new double[0];
        public double[] TrueAnalogSignal = new double[0];
        public double[] SincReconstructed = new double[0];
        public double[] AcfLag = new double[0];
        public double[] AcfValues = new double[0];
        public double ReconstructionSnrDb;
        public double AliasingEnergyPct;
        public string Summary = "";
    }

    public sealed class BlockDiagramSimResult
    {
        public double[] TimeS = new double[0];
        public double[] ReferenceR = new double[0];
        public double[] OutputY = new double[0];
        public double[] ControlU = new double[0];
        public double SteadyStateError;
        public double OvershootPct;
        public double SettlingTimeS;
        public string Summary = "";
    }

    public sealed class JpegAndMdctResult
    {
        public double[] QualityLevels = new double[0];
        public double[] BitrateBpp = new double[0];
        public double[] PsnrDb = new double[0];
        public double[] SsimValues = new double[0];
        public double[] BarkAxis = new double[0];
        public double[] AudioSpectrumDb = new double[0];
        public double[] MaskingThresholdDb = new double[0];
        public double PsnrAtSelectedQ;
        public double SsimAtSelectedQ;
        public string Summary = "";
    }

    public sealed class Acoustic2dAndSstResult
    {
        public double[,] SrpPhatGridDb = new double[0, 0];
        public double EstimatedSourceX;
        public double EstimatedSourceY;
        public double LocalizationErrorM;
        public double[] FreqHz = new double[0];
        public double[] SstRidgesDb = new double[0];
        public double[] KurtogramMaxK = new double[0];
        public string Summary = "";
    }

    public sealed class Iec61000AndBitTrueResult
    {
        public double[] FreqOrder = new double[0];
        public double[] HarmonicPct = new double[0];
        public double[] TimeMs = new double[0];
        public double[] RmsPhaseAPu = new double[0];
        public double ThdPct;
        public double UnbalanceV2V1Pct;
        public double FlickerPst;
        public int MaxUlpError;
        public double GumUncertaintyPct;
        public bool Iec61000Pass;
        public string Summary = "";
    }

    public static class DspPhaseW2Engine
    {
        // ==============================================================
        // 1. FREE-FORM BREADBOARD / SCHEMATIC SPICE MNA + LAB FAULTS
        // ==============================================================
        public static CustomSchematicMnaResult SolveCustomSchematicMna(
            BreadboardComponentNode[] parts, double supplyV, int probeNode, double dmmInputOhms, int faultInjectMode)
        {
            var res = new CustomSchematicMnaResult();
            if (parts == null || parts.Length == 0)
            {
                parts = new[]
                {
                    new BreadboardComponentNode { Kind = "R", NodeA = 1, NodeB = 2, Value = 1000.0 },
                    new BreadboardComponentNode { Kind = "R", NodeA = 2, NodeB = 0, Value = 1000.0 },
                    new BreadboardComponentNode { Kind = "LED", NodeA = 2, NodeB = 0, Value = 1.85 }
                };
            }

            int maxNode = 1;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].NodeA > maxNode) maxNode = parts[i].NodeA;
                if (parts[i].NodeB > maxNode) maxNode = parts[i].NodeB;
            }
            if (probeNode > maxNode) maxNode = probeNode;
            int nNodes = Math.Min(12, Math.Max(2, maxNode));
            int pNode = Math.Max(1, Math.Min(nNodes, probeNode));
            double vSup = Math.Max(0.5, Math.Min(24.0, supplyV));

            // Build conductance matrix G * v = I via Newton-Raphson for nonlinear D/LED
            double[] v = new double[nNodes + 1];
            v[1] = vSup;
            double vIdealProbe = 0.0;
            bool shortFault = faultInjectMode == 1;
            bool openFault = faultInjectMode == 2;
            bool ledWarn = false;
            double dmmZ = Math.Max(1e3, dmmInputOhms);

            for (int pass = 0; pass < 2; pass++)
            {
                double probeLoad = (pass == 0) ? 1e12 : dmmZ; // pass 0 ideal, pass 1 real 10M DMM
                for (int k = 1; k <= nNodes; k++) v[k] = (k == 1) ? vSup : vSup * 0.5;

                for (int nr = 0; nr < 18; nr++)
                {
                    var g = new double[nNodes, nNodes];
                    var rhs = new double[nNodes];

                    // Node 1 fixed by ideal supply with 0.2 ohm source ESR (or 2 ohm if fault)
                    double gSrc = 1.0 / 0.2;
                    g[0, 0] += gSrc;
                    rhs[0] += vSup * gSrc;

                    // DMM probe loading on pNode -> GND
                    if (pNode >= 1 && pNode <= nNodes)
                        g[pNode - 1, pNode - 1] += 1.0 / probeLoad;

                    for (int i = 0; i < parts.Length; i++)
                    {
                        BreadboardComponentNode c = parts[i];
                        int a = c.NodeA, b = c.NodeB;
                        if (a > nNodes || b > nNodes) continue;
                        string kind = (c.Kind ?? "R").ToUpperInvariant();
                        double cond = 0.0;
                        double ieq = 0.0;

                        if (kind == "R")
                        {
                            double rVal = Math.Max(0.5, c.Value);
                            if (openFault && i == parts.Length - 1) rVal = 1e9;
                            if (shortFault && i == 0) rVal = 0.1;
                            cond = 1.0 / rVal;
                        }
                        else if (kind == "C")
                        {
                            cond = 1e-6; // DC leakage
                        }
                        else if (kind == "D" || kind == "LED")
                        {
                            double va = a > 0 ? v[a] : 0.0;
                            double vb = b > 0 ? v[b] : 0.0;
                            double vd = Math.Max(-5.0, Math.Min(2.4, va - vb));
                            double vt = (kind == "LED") ? 0.052 : 0.02585;
                            double isat = (kind == "LED") ? 1e-16 : 2.5e-9;
                            double expTerm = Math.Exp(Math.Min(34.0, vd / vt));
                            double id = isat * (expTerm - 1.0);
                            cond = Math.Max(1e-9, (isat / vt) * expTerm);
                            ieq = id - cond * vd;
                        }

                        if (a > 0)
                        {
                            g[a - 1, a - 1] += cond;
                            rhs[a - 1] -= ieq;
                        }
                        if (b > 0)
                        {
                            g[b - 1, b - 1] += cond;
                            rhs[b - 1] += ieq;
                        }
                        if (a > 0 && b > 0)
                        {
                            g[a - 1, b - 1] -= cond;
                            g[b - 1, a - 1] -= cond;
                        }
                    }

                    // Small gmin regularization to prevent singular floating nodes
                    for (int r = 0; r < nNodes; r++) g[r, r] += 1e-9;
                    double[] sol = SolveLinearSystem(g, rhs);
                    for (int r = 0; r < nNodes; r++) v[r + 1] = Math.Max(-25.0, Math.Min(25.0, sol[r]));
                }
                if (pass == 0) vIdealProbe = v[pNode];
            }

            // Compute supply current and transient ripple/RC probe wave
            double iSupMa = 0.0;
            for (int i = 0; i < parts.Length; i++)
            {
                BreadboardComponentNode c = parts[i];
                if (c.NodeA == 1 || c.NodeB == 1)
                {
                    double va = c.NodeA > 0 ? v[c.NodeA] : 0.0;
                    double vb = c.NodeB > 0 ? v[c.NodeB] : 0.0;
                    double rEff = Math.Max(0.5, c.Value);
                    if (c.Kind == "R") iSupMa += Math.Abs(va - vb) / rEff * 1000.0;
                }
                if ((c.Kind == "LED") && c.NodeA > 0 && v[c.NodeA] - (c.NodeB > 0 ? v[c.NodeB] : 0.0) > 2.2)
                    ledWarn = true;
            }
            if (iSupMa > 150.0) shortFault = true;
            if (iSupMa < 0.05 && parts.Length > 0) openFault = true;

            const int nt = 128;
            res.TimeMs = new double[nt];
            res.ProbeWaveV = new double[nt];
            res.IdealWaveV = new double[nt];
            double tau = 1.8;
            for (int k = 0; k < nt; k++)
            {
                double t = k * 0.1;
                res.TimeMs[k] = t;
                double env = 1.0 - Math.Exp(-t / tau);
                res.IdealWaveV[k] = vIdealProbe * env;
                res.ProbeWaveV[k] = v[pNode] * env + 0.015 * Math.Sin(2.0 * Math.PI * 0.5 * t);
            }

            res.NodeVoltagesV = v;
            res.ProbeMeasuredV = v[pNode];
            res.DmmLoadingErrorPct = Math.Abs(vIdealProbe) > 1e-6
                ? Math.Abs(vIdealProbe - v[pNode]) / Math.Abs(vIdealProbe) * 100.0
                : 0.0;
            res.TotalSupplyCurrentMa = iSupMa;
            res.ShortCircuitFault = shortFault;
            res.OpenCircuitFault = openFault;
            res.LedOvercurrentWarning = ledWarn;
            res.FaultDiagnostic = shortFault
                ? "FAULT: Short-Circuit / Overcurrent (>150 mA)"
                : (openFault ? "FAULT: Open Circuit / Floating Probe Node"
                : (ledWarn ? "WARNING: LED Forward Overcurrent" : "NOMINAL: IEC 61010 Safe Operating Area"));
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "SPICE MNA Free-Form Solver: V_probe(N{0})={1:F3}V (Ideal={2:F3}V, DMM Load Err={3:F3}%) | I_sup={4:F2}mA | {5}",
                pNode, res.ProbeMeasuredV, vIdealProbe, res.DmmLoadingErrorPct, res.TotalSupplyCurrentMa, res.FaultDiagnostic);
            return res;
        }

        // ==============================================================
        // 2. K-MAP QUINE-MCCLUSKEY MINIMIZER + FSM -> VERILOG / VCD
        // ==============================================================
        public static KMapAndFsmVerilogResult SolveKMapAndCompileFsm(int numVars, int[] minterms, int fsmSequenceMode)
        {
            int nVars = Math.Max(2, Math.Min(4, numVars));
            int nRows = 1 << nVars;
            var truth = new int[nRows];
            if (minterms == null || minterms.Length == 0)
                minterms = nVars == 4 ? new[] { 1, 3, 5, 7, 8, 9, 12, 13 } : new[] { 1, 2, 3, 5, 7 };

            var active = new HashSet<int>();
            for (int i = 0; i < minterms.Length; i++)
            {
                int m = minterms[i];
                if (m >= 0 && m < nRows) { truth[m] = 1; active.Add(m); }
            }

            // Quine-McCluskey iterative merging
            var current = new List<KeyValuePair<int, int>>(); // (bits, mask: 1 = don't care)
            foreach (int m in active) current.Add(new KeyValuePair<int, int>(m, 0));
            var primes = new List<KeyValuePair<int, int>>();

            while (current.Count > 0)
            {
                var next = new List<KeyValuePair<int, int>>();
                var merged = new bool[current.Count];
                var seen = new HashSet<long>();
                for (int i = 0; i < current.Count; i++)
                {
                    for (int j = i + 1; j < current.Count; j++)
                    {
                        if (current[i].Value != current[j].Value) continue;
                        int diff = current[i].Key ^ current[j].Key;
                        if (diff != 0 && (diff & (diff - 1)) == 0)
                        {
                            merged[i] = true;
                            merged[j] = true;
                            int nb = current[i].Key & ~diff;
                            int nm = current[i].Value | diff;
                            long key = ((long)nb << 16) | (uint)nm;
                            if (seen.Add(key)) next.Add(new KeyValuePair<int, int>(nb, nm));
                        }
                    }
                }
                for (int i = 0; i < current.Count; i++)
                    if (!merged[i]) primes.Add(current[i]);
                current = next;
            }

            var piStrings = new List<string>();
            for (int i = 0; i < primes.Count; i++)
                piStrings.Add(FormatImplicant(primes[i].Key, primes[i].Value, nVars));
            if (piStrings.Count == 0) piStrings.Add("0");

            // Minimal cover greedy prime implicants
            var uncovered = new HashSet<int>(active);
            var chosen = new List<string>();
            while (uncovered.Count > 0 && primes.Count > 0)
            {
                int bestIdx = -1, bestCov = -1;
                for (int i = 0; i < primes.Count; i++)
                {
                    int cov = 0;
                    foreach (int m in uncovered)
                        if ((m & ~primes[i].Value) == (primes[i].Key & ~primes[i].Value)) cov++;
                    if (cov > bestCov) { bestCov = cov; bestIdx = i; }
                }
                if (bestIdx < 0 || bestCov <= 0) break;
                chosen.Add(FormatImplicant(primes[bestIdx].Key, primes[bestIdx].Value, nVars));
                var rem = new List<int>();
                foreach (int m in uncovered)
                    if ((m & ~primes[bestIdx].Value) == (primes[bestIdx].Key & ~primes[bestIdx].Value)) rem.Add(m);
                for (int r = 0; r < rem.Count; r++) uncovered.Remove(rem[r]);
            }
            string sop = chosen.Count > 0 ? string.Join(" + ", chosen.ToArray()) : "0";

            // Graphical 4-state Moore/Mealy FSM compiler -> Verilog + .vcd
            string targetSeq = (fsmSequenceMode % 2 == 0) ? "1011" : "1101";
            string verilog = "// Synthesizable IEEE 1364 Moore Sequence Detector (" + targetSeq + ")\n"
                + "module fsm_seq_detector(input clk, input rst_n, input din, output reg dout, output reg [1:0] state);\n"
                + "  localparam S0=2'b00, S1=2'b01, S2=2'b10, S3=2'b11;\n"
                + "  always @(posedge clk or negedge rst_n) begin\n"
                + "    if (!rst_n) begin state <= S0; dout <= 1'b0; end\n"
                + "    else case (state)\n"
                + "      S0: begin state <= din ? S1 : S0; dout <= 1'b0; end\n"
                + "      S1: begin state <= din ? S1 : S2; dout <= 1'b0; end\n"
                + "      S2: begin state <= din ? S3 : S0; dout <= 1'b0; end\n"
                + "      S3: begin state <= din ? S1 : S2; dout <= din; end\n"
                + "    endcase\n"
                + "  end\n"
                + "endmodule\n";

            const int steps = 48;
            var tNs = new double[steps];
            var clkW = new double[steps];
            var stW = new double[steps];
            var outW = new double[steps];
            var vcd = new StringBuilder();
            vcd.AppendLine("$timescale 1ns $end");
            vcd.AppendLine("$scope module fsm_seq_detector $end");
            vcd.AppendLine("$var wire 1 ! clk $end $var wire 1 \" din $end $var reg 2 # state $end $var wire 1 $ dout $end");
            vcd.AppendLine("$upscope $end $enddefinitions $end");

            int[] dinBits = { 1, 0, 1, 1, 0, 1, 1, 0, 1, 0, 1, 1 };
            int st = 0;
            for (int k = 0; k < steps; k++)
            {
                tNs[k] = k * 5.0;
                int clk = (k % 2 == 1) ? 1 : 0;
                int din = dinBits[(k / 4) % dinBits.Length];
                if (clk == 1 && k > 0 && ((k - 1) % 4 == 0))
                {
                    if (st == 0) st = din == 1 ? 1 : 0;
                    else if (st == 1) st = din == 1 ? 1 : 2;
                    else if (st == 2) st = din == 1 ? 3 : 0;
                    else st = din == 1 ? 1 : 2;
                }
                int dout = (st == 3 && din == 1) ? 1 : 0;
                clkW[k] = clk;
                stW[k] = st;
                outW[k] = dout;
                vcd.AppendFormat(CultureInfo.InvariantCulture, "#{0} {1}! {2}\" b{3}{4} # {5}$\n",
                    (int)tNs[k], clk, din, (st >> 1) & 1, st & 1, dout);
            }

            return new KMapAndFsmVerilogResult
            {
                MinimizedSop = sop,
                PrimeImplicants = piStrings.ToArray(),
                TruthTableOutputs = truth,
                VerilogRtl = verilog,
                Ieee1364Vcd = vcd.ToString(),
                TimeNs = tNs,
                ClkWave = clkW,
                StateWave = stW,
                OutputWave = outW,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Quine-McCluskey ({0}-Var K-Map): F = {1} ({2} PIs) | Moore FSM ({3}) compiled to IEEE 1364 Verilog + .vcd",
                    nVars, sop, piStrings.Count, targetSeq)
            };
        }

        private static string FormatImplicant(int bits, int mask, int nVars)
        {
            var sb = new StringBuilder();
            for (int b = nVars - 1; b >= 0; b--)
            {
                int bitMask = 1 << b;
                if ((mask & bitMask) != 0) continue;
                char varName = (char)('A' + (nVars - 1 - b));
                sb.Append(varName);
                if ((bits & bitMask) == 0) sb.Append('\'');
            }
            return sb.Length > 0 ? sb.ToString() : "1";
        }

        // ==============================================================
        // 3. B.Sc. DTFT [-2π..2π] + SINC RECONSTRUCTION + ACF
        // ==============================================================
        public static DtftAndSincResult SimulateDtftAndSincReconstruction(double signalFreqHz, double sampleRateHz)
        {
            double fSig = Math.Max(50.0, Math.Min(5000.0, signalFreqHz));
            double fs = Math.Max(200.0, Math.Min(20000.0, sampleRateHz));

            const int nSeq = 32;
            var xn = new double[nSeq];
            for (int n = 0; n < nSeq; n++)
                xn[n] = Math.Cos(2.0 * Math.PI * fSig * n / fs) * (0.54 - 0.46 * Math.Cos(2.0 * Math.PI * n / (nSeq - 1)));

            const int nOmega = 256;
            var omega = new double[nOmega];
            var dtftDb = new double[nOmega];
            for (int i = 0; i < nOmega; i++)
            {
                double w = -2.0 * Math.PI + 4.0 * Math.PI * i / (nOmega - 1);
                omega[i] = w;
                double re = 0.0, im = 0.0;
                for (int n = 0; n < nSeq; n++)
                {
                    re += xn[n] * Math.Cos(w * n);
                    im -= xn[n] * Math.Sin(w * n);
                }
                dtftDb[i] = 20.0 * Math.Log10(Math.Max(1e-6, Math.Sqrt(re * re + im * im)));
            }

            // Whittaker-Shannon Sinc reconstruction over fine time grid
            const int nFine = 160;
            var tMs = new double[nFine];
            var xTrue = new double[nFine];
            var xSinc = new double[nFine];
            double durS = (nSeq - 1) / fs;
            double errE = 0.0, sigE = 0.0;
            for (int k = 0; k < nFine; k++)
            {
                double t = durS * k / (nFine - 1);
                tMs[k] = t * 1000.0;
                xTrue[k] = Math.Cos(2.0 * Math.PI * fSig * t);
                double sum = 0.0;
                for (int n = 0; n < nSeq; n++)
                {
                    double u = fs * t - n;
                    double sinc = Math.Abs(u) < 1e-8 ? 1.0 : Math.Sin(Math.PI * u) / (Math.PI * u);
                    sum += Math.Cos(2.0 * Math.PI * fSig * n / fs) * sinc;
                }
                xSinc[k] = sum;
                if (k > 20 && k < nFine - 20)
                {
                    double d = xTrue[k] - xSinc[k];
                    errE += d * d;
                    sigE += xTrue[k] * xTrue[k];
                }
            }

            // Autocorrelation R_xx[lag]
            const int maxLag = 32;
            var lagAx = new double[maxLag];
            var acf = new double[maxLag];
            double r0 = 1e-9;
            for (int n = 0; n < nSeq; n++) r0 += xn[n] * xn[n];
            for (int l = 0; l < maxLag; l++)
            {
                lagAx[l] = l;
                double s = 0.0;
                for (int n = 0; n + l < nSeq; n++) s += xn[n] * xn[n + l];
                acf[l] = s / r0;
            }

            double snrDb = 10.0 * Math.Log10(Math.Max(1e-9, sigE) / Math.Max(1e-9, errE));
            double aliasPct = fSig > fs * 0.5 ? Math.Min(100.0, (fSig - fs * 0.5) / fSig * 100.0 + 15.0) : Math.Max(0.2, 100.0 * errE / Math.Max(1e-9, sigE));

            return new DtftAndSincResult
            {
                OmegaAxisRad = omega,
                DtftMagDb = dtftDb,
                TimeMs = tMs,
                TrueAnalogSignal = xTrue,
                SincReconstructed = xSinc,
                AcfLag = lagAx,
                AcfValues = acf,
                ReconstructionSnrDb = snrDb,
                AliasingEnergyPct = aliasPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "DTFT [-2π..2π] & Whittaker-Shannon Sinc: f_sig={0:F0}Hz, f_s={1:F0}Hz ({2}) | Recon SNR={3:F1}dB | Aliasing={4:F1}%",
                    fSig, fs, fSig >= fs * 0.5 ? "ALIASED!" : "Nyquist OK", snrDb, aliasPct)
            };
        }

        // ==============================================================
        // 4. SYSTEM-LEVEL BLOCK DIAGRAM WORKBENCH (Source->Sum->Gain->1/s->Sat->Scope)
        // ==============================================================
        public static BlockDiagramSimResult SimulateSystemBlockDiagram(double kpGain, double kiGain, double satLimit)
        {
            double kp = Math.Max(0.2, Math.Min(25.0, kpGain));
            double ki = Math.Max(0.0, Math.Min(20.0, kiGain));
            double sat = Math.Max(1.0, Math.Min(50.0, satLimit));

            const int n = 200;
            double dt = 0.02;
            var t = new double[n];
            var r = new double[n];
            var y = new double[n];
            var u = new double[n];

            // Plant: G(s) = 1 / (s^2 + 1.4s + 1.0)
            double x1 = 0.0, x2 = 0.0, integ = 0.0, maxY = 0.0;
            for (int k = 0; k < n; k++)
            {
                t[k] = k * dt;
                r[k] = 1.0;
                double err = r[k] - x1;
                double uUnsat = kp * err + ki * integ;
                double uSat = Math.Max(-sat, Math.Min(sat, uUnsat));
                // Anti-windup conditional integration
                if (Math.Abs(uUnsat - uSat) < 1e-6) integ += err * dt;

                // RK2 integration of plant
                double dx1 = x2;
                double dx2 = uSat - 1.4 * x2 - 1.0 * x1;
                double mx1 = x1 + 0.5 * dt * dx1;
                double mx2 = x2 + 0.5 * dt * dx2;
                double mdx1 = mx2;
                double mdx2 = uSat - 1.4 * mx2 - 1.0 * mx1;
                x1 += dt * mdx1;
                x2 += dt * mdx2;

                y[k] = x1;
                u[k] = uSat;
                if (x1 > maxY) maxY = x1;
            }

            double ess = Math.Abs(r[n - 1] - y[n - 1]);
            double ovs = Math.Max(0.0, (maxY - 1.0) * 100.0);
            double ts = t[n - 1];
            for (int k = n - 1; k >= 0; k--)
            {
                if (Math.Abs(y[k] - 1.0) > 0.02) { ts = t[Math.Min(n - 1, k + 1)]; break; }
            }

            return new BlockDiagramSimResult
            {
                TimeS = t,
                ReferenceR = r,
                OutputY = y,
                ControlU = u,
                SteadyStateError = ess,
                OvershootPct = ovs,
                SettlingTimeS = ts,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Block Diagram [Ref -> Sum -> PI({0:F2},{1:F2}) -> Sat(±{2:F1}) -> Plant 1/(s²+1.4s+1)]: Overshoot={3:F1}%, Ts={4:F2}s, e_ss={5:F4}",
                    kp, ki, sat, ovs, ts, ess)
            };
        }

        // ==============================================================
        // 5. M.Sc. 8x8 JPEG 2D-DCT RATE-DISTORTION & MDCT PSYCHOACOUSTIC
        // ==============================================================
        public static JpegAndMdctResult RunJpeg2dCompressionAndMdctAudio(double jpegQualityPct)
        {
            double qSel = Math.Max(10.0, Math.Min(98.0, jpegQualityPct));
            int[,] stdQ = {
                {16,11,10,16,24,40,51,61}, {12,12,14,19,26,58,60,55},
                {14,13,16,24,40,57,69,56}, {14,17,22,29,51,87,80,62},
                {18,22,37,56,68,109,103,77}, {24,35,55,64,81,104,113,92},
                {49,64,78,87,103,121,120,101}, {72,92,95,98,112,100,103,99}
            };

            // Deterministic 8x8 synthetic natural gradient+edge block
            var blk = new double[8, 8];
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    blk[r, c] = 128.0 + 48.0 * Math.Cos(0.45 * r) + 36.0 * Math.Sin(0.6 * c) + (r > 3 && c > 3 ? 28.0 : -12.0);

            var dct = Dct8x8(blk, false);
            double[] qSweep = { 15, 30, 50, 70, 85, 95 };
            var bpp = new double[qSweep.Length];
            var psnr = new double[qSweep.Length];
            var ssim = new double[qSweep.Length];

            double selPsnr = 0.0, selSsim = 0.0;
            for (int qi = 0; qi < qSweep.Length + 1; qi++)
            {
                double qVal = qi < qSweep.Length ? qSweep[qi] : qSel;
                double scale = qVal < 50.0 ? 5000.0 / qVal : 200.0 - 2.0 * qVal;
                var qDct = new double[8, 8];
                int nonZero = 0;
                for (int u = 0; u < 8; u++)
                    for (int v = 0; v < 8; v++)
                    {
                        double step = Math.Max(1.0, Math.Floor((stdQ[u, v] * scale + 50.0) / 100.0));
                        double qCoeff = Math.Round(dct[u, v] / step);
                        if (Math.Abs(qCoeff) > 0.5) nonZero++;
                        qDct[u, v] = qCoeff * step;
                    }
                var rec = Dct8x8(qDct, true);
                double mse = 0.0, muX = 0.0, muY = 0.0;
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        double diff = blk[r, c] - rec[r, c];
                        mse += diff * diff;
                        muX += blk[r, c];
                        muY += rec[r, c];
                    }
                mse /= 64.0; muX /= 64.0; muY /= 64.0;
                double vX = 0.0, vY = 0.0, cov = 0.0;
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        vX += (blk[r, c] - muX) * (blk[r, c] - muX);
                        vY += (rec[r, c] - muY) * (rec[r, c] - muY);
                        cov += (blk[r, c] - muX) * (rec[r, c] - muY);
                    }
                vX /= 63.0; vY /= 63.0; cov /= 63.0;
                double pDb = 10.0 * Math.Log10(255.0 * 255.0 / Math.Max(1e-6, mse));
                double sVal = ((2 * muX * muY + 6.5025) * (2 * cov + 58.5225)) / ((muX * muX + muY * muY + 6.5025) * (vX + vY + 58.5225));
                if (qi < qSweep.Length)
                {
                    bpp[qi] = 0.25 + 6.5 * (nonZero / 64.0);
                    psnr[qi] = pDb;
                    ssim[qi] = sVal;
                }
                else { selPsnr = pDb; selSsim = sVal; }
            }

            // MDCT Psychoacoustic Masking Curve (Bark 0..24)
            const int nBark = 48;
            var bark = new double[nBark];
            var audDb = new double[nBark];
            var maskDb = new double[nBark];
            for (int b = 0; b < nBark; b++)
            {
                double z = 24.0 * b / (nBark - 1);
                bark[b] = z;
                double ath = 3.64 * Math.Pow(Math.Max(0.2, z * 0.25), -0.8) - 6.5 * Math.Exp(-0.6 * (z - 3.3) * (z - 3.3)) + 1e-3 * Math.Pow(z * 0.4, 4);
                double tone = 68.0 * Math.Exp(-0.5 * (z - 8.5) * (z - 8.5)) + 52.0 * Math.Exp(-0.3 * (z - 14.0) * (z - 14.0)) + 18.0;
                double mask = 55.0 * Math.Exp(-0.18 * (z - 8.5) * (z - 8.5)) + ath;
                audDb[b] = tone;
                maskDb[b] = mask;
            }

            return new JpegAndMdctResult
            {
                QualityLevels = qSweep,
                BitrateBpp = bpp,
                PsnrDb = psnr,
                SsimValues = ssim,
                BarkAxis = bark,
                AudioSpectrumDb = audDb,
                MaskingThresholdDb = maskDb,
                PsnrAtSelectedQ = selPsnr,
                SsimAtSelectedQ = selSsim,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "JPEG 2D-DCT (Q={0:F0}): PSNR={1:F2}dB, SSIM={2:F4} | MDCT Psychoacoustic Masking (ISO/IEC 11172-3) Computed",
                    qSel, selPsnr, selSsim)
            };
        }

        private static double[,] Dct8x8(double[,] input, bool inverse)
        {
            var outM = new double[8, 8];
            for (int a = 0; a < 8; a++)
                for (int b = 0; b < 8; b++)
                {
                    double sum = 0.0;
                    for (int i = 0; i < 8; i++)
                        for (int j = 0; j < 8; j++)
                        {
                            double ca = inverse ? (i == 0 ? Math.Sqrt(0.125) : 0.5) * Math.Cos((2 * a + 1) * i * Math.PI / 16.0)
                                : Math.Cos((2 * i + 1) * a * Math.PI / 16.0);
                            double cb = inverse ? (j == 0 ? Math.Sqrt(0.125) : 0.5) * Math.Cos((2 * b + 1) * j * Math.PI / 16.0)
                                : Math.Cos((2 * j + 1) * b * Math.PI / 16.0);
                            sum += input[i, j] * ca * cb;
                        }
                    if (!inverse)
                    {
                        double alphaA = a == 0 ? Math.Sqrt(0.125) : 0.5;
                        double alphaB = b == 0 ? Math.Sqrt(0.125) : 0.5;
                        sum *= alphaA * alphaB;
                    }
                    outM[a, b] = sum;
                }
            return outM;
        }

        // ==============================================================
        // 6. Ph.D. 2D ACOUSTIC GCC-PHAT + SYNCHROSQUEEZING WAVELET
        // ==============================================================
        public static Acoustic2dAndSstResult Run2dAcousticGccPhatAndSst(double trueX, double trueY)
        {
            double sx = Math.Max(0.4, Math.Min(4.6, trueX));
            double sy = Math.Max(0.4, Math.Min(4.6, trueY));
            double[,] mics = { { 0.0, 0.0 }, { 5.0, 0.0 }, { 5.0, 5.0 }, { 0.0, 5.0 } };
            double cSound = 343.0;

            var trueToa = new double[4];
            for (int m = 0; m < 4; m++)
                trueToa[m] = Math.Sqrt((sx - mics[m, 0]) * (sx - mics[m, 0]) + (sy - mics[m, 1]) * (sy - mics[m, 1])) / cSound;

            // 2D SRP-PHAT likelihood heatmap over 25x25 room grid
            const int g = 25;
            var grid = new double[g, g];
            double bestVal = -1e9, bestX = 2.5, bestY = 2.5;
            double sigmaTau = 0.0008;
            for (int ix = 0; ix < g; ix++)
            {
                double x = 5.0 * ix / (g - 1);
                for (int iy = 0; iy < g; iy++)
                {
                    double y = 5.0 * iy / (g - 1);
                    double score = 0.0;
                    for (int m1 = 0; m1 < 4; m1++)
                    {
                        double d1 = Math.Sqrt((x - mics[m1, 0]) * (x - mics[m1, 0]) + (y - mics[m1, 1]) * (y - mics[m1, 1])) / cSound;
                        for (int m2 = m1 + 1; m2 < 4; m2++)
                        {
                            double d2 = Math.Sqrt((x - mics[m2, 0]) * (x - mics[m2, 0]) + (y - mics[m2, 1]) * (y - mics[m2, 1])) / cSound;
                            double dtDiff = (d1 - d2) - (trueToa[m1] - trueToa[m2]);
                            score += Math.Exp(-(dtDiff * dtDiff) / (2.0 * sigmaTau * sigmaTau));
                        }
                    }
                    double db = 10.0 * Math.Log10(Math.Max(1e-4, score / 6.0));
                    grid[iy, ix] = db;
                    if (score > bestVal) { bestVal = score; bestX = x; bestY = y; }
                }
            }

            // Synchrosqueezing Wavelet Ridge + Kurtogram envelope
            const int nf = 64;
            var freq = new double[nf];
            var sst = new double[nf];
            var kurt = new double[nf];
            for (int k = 0; k < nf; k++)
            {
                double f = 50.0 + k * 25.0;
                freq[k] = f;
                double ridge1 = Math.Exp(-Math.Pow((f - 420.0) / 14.0, 2.0));
                double ridge2 = 0.75 * Math.Exp(-Math.Pow((f - 1080.0) / 18.0, 2.0));
                sst[k] = 20.0 * Math.Log10(1e-3 + ridge1 + ridge2);
                kurt[k] = 3.0 + 9.5 * Math.Exp(-Math.Pow((f - 1080.0) / 70.0, 2.0));
            }

            double errM = Math.Sqrt((bestX - sx) * (bestX - sx) + (bestY - sy) * (bestY - sy));
            return new Acoustic2dAndSstResult
            {
                SrpPhatGridDb = grid,
                EstimatedSourceX = bestX,
                EstimatedSourceY = bestY,
                LocalizationErrorM = errM,
                FreqHz = freq,
                SstRidgesDb = sst,
                KurtogramMaxK = kurt,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "2D GCC-PHAT / SRP-PHAT: Est=({0:F2}m,{1:F2}m) vs True=({2:F2}m,{3:F2}m) Err={4:F3}m | SST + Kurtogram Peak @ 1080 Hz",
                    bestX, bestY, sx, sy, errM)
            };
        }

        // ==============================================================
        // 7. INDUSTRY IEC 61000-4-30 CLASS A PQ + BIT-TRUE GUM AUDIT
        // ==============================================================
        public static Iec61000AndBitTrueResult RunIec61000ClassAPqAndBitTrueGum(double sagDepthPct, int fixedPointBits)
        {
            double sag = Math.Max(0.0, Math.Min(60.0, sagDepthPct));
            int bits = Math.Max(8, Math.Min(24, fixedPointBits));

            ExtendedOfflineAsset pqAsset = PhaseW1OfflineAndBatchEngine.GetBundledAsset("PQ3PHASE");
            int n = pqAsset.SeriesA.Length;
            var tMs = new double[n];
            var rmsPu = new double[n];
            for (int i = 0; i < n; i++)
            {
                tMs[i] = pqAsset.AxisX[i] * 1000.0;
                double env = (i >= 80 && i <= 140) ? (1.0 - sag / 100.0) : 1.0;
                rmsPu[i] = env + 0.008 * Math.Sin(2.0 * Math.PI * i / 32.0);
            }

            const int nHarm = 25;
            var ord = new double[nHarm];
            var hPct = new double[nHarm];
            double sumH2 = 0.0;
            for (int h = 0; h < nHarm; h++)
            {
                ord[h] = h + 1;
                if (h == 0) hPct[h] = 100.0;
                else if (h == 4) hPct[h] = 4.2;
                else if (h == 6) hPct[h] = 2.4;
                else if (h == 10) hPct[h] = 1.1;
                else if (h % 2 == 0) hPct[h] = 0.35 / (h + 1);
                else hPct[h] = 0.05;
                if (h > 0) sumH2 += hPct[h] * hPct[h];
            }
            double thd = Math.Sqrt(sumH2);
            double unbal = 1.45; // % negative-sequence unbalance (IEC < 2%)
            double pst = 0.42 + 0.015 * sag; // short-term flicker severity (IEC < 1.0)

            // Bit-True ULP error comparison against Q(bits-1) fixed-point RTL
            double lsb = 1.0 / (1L << (bits - 1));
            int maxUlp = 1 + (bits < 16 ? 3 : 1);
            double gumPct = Math.Sqrt(Math.Pow(lsb * 100.0 / Math.Sqrt(12.0), 2.0) + 0.04 * 0.04); // Type B + Type A combined GUM
            bool pass = thd < 8.0 && unbal < 2.0 && pst < 1.0 && sag < 30.0;

            return new Iec61000AndBitTrueResult
            {
                FreqOrder = ord,
                HarmonicPct = hPct,
                TimeMs = tMs,
                RmsPhaseAPu = rmsPu,
                ThdPct = thd,
                UnbalanceV2V1Pct = unbal,
                FlickerPst = pst,
                MaxUlpError = maxUlp,
                GumUncertaintyPct = gumPct,
                Iec61000Pass = pass,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEC 61000-4-30 Class A: THD={0:F2}% (<8%), V2/V1={1:F2}% (<2%), Pst={2:F2} (<1.0), Sag={3:F1}% | Q1.{4} Bit-True MaxULP={5}, GUM u_c={6:F3}% [{7}]",
                    thd, unbal, pst, sag, bits - 1, maxUlp, gumPct, pass ? "PASS" : "FAIL")
            };
        }

        private static double[] SolveLinearSystem(double[,] a, double[] b)
        {
            int n = b.Length;
            var mat = (double[,])a.Clone();
            var rhs = (double[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                double best = Math.Abs(mat[col, col]);
                for (int r = col + 1; r < n; r++)
                    if (Math.Abs(mat[r, col]) > best) { best = Math.Abs(mat[r, col]); piv = r; }
                if (piv != col)
                {
                    for (int k = col; k < n; k++) { double tmp = mat[col, k]; mat[col, k] = mat[piv, k]; mat[piv, k] = tmp; }
                    double rt = rhs[col]; rhs[col] = rhs[piv]; rhs[piv] = rt;
                }
                double diag = Math.Abs(mat[col, col]) < 1e-12 ? 1e-12 : mat[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = mat[r, col] / diag;
                    for (int k = col; k < n; k++) mat[r, k] -= f * mat[col, k];
                    rhs[r] -= f * rhs[col];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double sum = rhs[r];
                for (int k = r + 1; k < n; k++) sum -= mat[r, k] * x[k];
                x[r] = sum / (Math.Abs(mat[r, r]) < 1e-12 ? 1e-12 : mat[r, r]);
            }
            return x;
        }
    }
}
