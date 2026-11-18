// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseV2Engine.cs
// ---------------------------------------------------------------------
// Phase V2 — Comprehensive IEEE/IEC/ISO Standard DSP & Electronics:
//   1. K-12/TVET: Bridge Rectifier + 7805 Regulator + NE555 Astable (IEEE 141)
//   2. B.Sc.: Animated Flip-Shift Convolution & Harmonic Fourier Synth
//   3. B.Sc.: Multi-Stage CE-CC Amplifier + Miller Cap & Temp Sweep (JEDEC)
//   4. B.Sc.: Sequential FSM + Setup/Hold Violation & IEEE 1364 .vcd
//   5. M.Sc.: NLMS Adaptive Filter + ARX RLS System ID + Tow-Thomas vs SC
//   6. Industry: ISO 10816 Bearing Fault (BPFO/BPFI) + IEC 61000-4-30 PQ
//   7. Ph.D.: Pelgrom Transistor Mismatch Monte Carlo (IEEE JSSC)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class Rectifier555PowerResult
    {
        public double[] TimeMs = new double[0];
        public double[] RectifiedCapV = new double[0];
        public double[] Regulated5V = new double[0];
        public double[] Ne555OutV = new double[0];
        public double RippleVpp;
        public double Ne555FreqHz;
        public double Ne555DutyPct;
        public string Summary = "";
    }

    public sealed class ConvolutionAndFourierResult
    {
        public double[] TauAxis = new double[0];
        public double[] SignalX = new double[0];
        public double[] ShiftedH = new double[0];
        public double[] ConvolutionY = new double[0];
        public double[] FourierWave = new double[0];
        public double GibbsOvershootPct;
        public double CurrentOverlapArea;
        public string Summary = "";
    }

    public sealed class MultiStageTempSweepResult
    {
        public double[] FreqHz = new double[0];
        public double[] Gain25CDb = new double[0];
        public double[] Gain85CDb = new double[0];
        public double[] TempAxisC = new double[0];
        public double[] IcDriftMa = new double[0];
        public double MidbandGainDb;
        public double Bandwidth3DbHz;
        public string Summary = "";
    }

    public sealed class SequentialTimingVcdResult
    {
        public double[] TimeNs = new double[0];
        public double[] ClkSignal = new double[0];
        public double[] DataSignal = new double[0];
        public double[] FsmOutQ = new double[0];
        public bool SetupOrHoldViolation;
        public string Ieee1364Vcd = "";
        public string Summary = "";
    }

    public sealed class LmsSystemIdAndScBiquadResult
    {
        public double[] SampleIdx = new double[0];
        public double[] NlmsErrorDb = new double[0];
        public double[] TruePlantY = new double[0];
        public double[] ArxIdentifiedY = new double[0];
        public double[] TowThomasAnalog = new double[0];
        public double[] SwitchedCapFeedthrough = new double[0];
        public double ArxFitPct;
        public string Summary = "";
    }

    public sealed class BearingAndPowerQualityResult
    {
        public double[] FreqHz = new double[0];
        public double[] EnvelopeSpectrumDb = new double[0];
        public double[] TimeCycle = new double[0];
        public double[] SagSwellRmsPu = new double[0];
        public double BpfoHz;
        public double BpfiHz;
        public double VPosPu;
        public double VNegRatioPct;
        public bool CbemaPass;
        public string Summary = "";
    }

    public sealed class PelgromMismatchResult
    {
        public double[] RunIdx = new double[0];
        public double[] OffsetMv = new double[0];
        public double[] BandwidthMhz = new double[0];
        public double SigmaVthMv;
        public double Yield3SigmaPct;
        public string Summary = "";
    }

    public static class DspPhaseV2Engine
    {
        // ==============================================================
        // 1. K-12/TVET: BRIDGE RECTIFIER + 7805 + NE555 ASTABLE
        // ==============================================================
        public static Rectifier555PowerResult SimulateRectifierRegulatorAnd555(
            double loadOhms = 220.0, double r1Ohms = 4700.0, double r2Ohms = 10000.0, double c555Uf = 0.1)
        {
            const int n = 200;
            var tMs = new double[n];
            var vCap = new double[n];
            var vReg = new double[n];
            var v555 = new double[n];

            double cFilt = 470e-6;
            double vc = 0.0;
            double dt = 0.0002;
            double minCap = 99.0, maxCap = 0.0;

            double rA = Math.Max(100.0, r1Ohms);
            double rB = Math.Max(100.0, r2Ohms);
            double c5 = Math.Max(1e-9, c555Uf * 1e-6);
            double f555 = 1.44 / ((rA + 2.0 * rB) * c5);
            double duty = (rA + rB) / (rA + 2.0 * rB) * 100.0;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tMs[i] = t * 1000.0;
                double vSrc = Math.Abs(12.0 * Math.Sin(2.0 * Math.PI * 50.0 * t)) - 1.4;
                if (vSrc > vc) vc = vSrc;
                else vc = Math.Max(0.0, vc - (vc / Math.Max(20.0, loadOhms) / cFilt) * dt);

                vCap[i] = vc;
                vReg[i] = vc >= 7.0 ? 5.0 + 0.002 * (vc - 7.0) : Math.Max(0.0, vc - 2.0);
                double ph = (t * f555) % 1.0;
                v555[i] = (ph < duty / 100.0) ? 5.0 : 0.0;

                if (i > n / 2)
                {
                    if (vc < minCap) minCap = vc;
                    if (vc > maxCap) maxCap = vc;
                }
            }

            double rpp = Math.Max(0.0, maxCap - minCap);
            return new Rectifier555PowerResult
            {
                TimeMs = tMs,
                RectifiedCapV = vCap,
                Regulated5V = vReg,
                Ne555OutV = v555,
                RippleVpp = rpp,
                Ne555FreqHz = f555,
                Ne555DutyPct = duty,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Bridge+7805+NE555 (IEEE 141): Ripple={0:F2}Vpp | 7805 Out={1:F2}V | NE555 f={2:F1}Hz Duty={3:F1}%",
                    rpp, vReg[n - 1], f555, duty)
            };
        }

        // ==============================================================
        // 2. B.SC.: ANIMATED FLIP-SHIFT CONVOLUTION & HARMONIC FOURIER
        // ==============================================================
        public static ConvolutionAndFourierResult ComputeAnimatedConvolutionAndFourier(
            double shiftTimeT = 1.2, int harmonicsCount = 7)
        {
            const int n = 120;
            var tau = new double[n];
            var x = new double[n];
            var hShift = new double[n];
            var y = new double[n];
            var fourier = new double[n];

            double dTau = 6.0 / (n - 1);
            int H = Math.Max(1, Math.Min(35, harmonicsCount));

            for (int i = 0; i < n; i++)
            {
                double v = -1.5 + i * dTau;
                tau[i] = v;
                x[i] = (v >= 0.0 && v <= 2.0) ? 1.0 : 0.0;
                double arg = shiftTimeT - v;
                hShift[i] = (arg >= 0.0 && arg <= 1.5) ? Math.Exp(-0.7 * arg) : 0.0;

                // Full convolution y(t) evaluated at grid point t = v
                double acc = 0.0;
                for (int j = 0; j < n; j++)
                {
                    double tj = -1.5 + j * dTau;
                    double xj = (tj >= 0.0 && tj <= 2.0) ? 1.0 : 0.0;
                    double a2 = v - tj;
                    double hj = (a2 >= 0.0 && a2 <= 1.5) ? Math.Exp(-0.7 * a2) : 0.0;
                    acc += xj * hj * dTau;
                }
                y[i] = acc;

                // Square-wave Fourier synthesis up to H odd harmonics
                double fSum = 0.0;
                for (int k = 1; k <= H; k++)
                {
                    int m = 2 * k - 1;
                    fSum += (4.0 / (Math.PI * m)) * Math.Sin(m * Math.PI * v / 1.5);
                }
                fourier[i] = fSum;
            }

            double overlap = 0.0;
            double fMax = 0.0;
            for (int i = 0; i < n; i++)
            {
                overlap += x[i] * hShift[i] * dTau;
                if (fourier[i] > fMax) fMax = fourier[i];
            }
            double gibbs = Math.Max(0.0, (fMax - 1.0) * 100.0);

            return new ConvolutionAndFourierResult
            {
                TauAxis = tau,
                SignalX = x,
                ShiftedH = hShift,
                ConvolutionY = y,
                FourierWave = fourier,
                GibbsOvershootPct = gibbs,
                CurrentOverlapArea = overlap,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Convolution y(t={0:F2})={1:F3} | Fourier N={2} Harmonics Gibbs Overshoot={3:F1}% (Oppenheim/IEEE 181)",
                    shiftTimeT, overlap, H, gibbs)
            };
        }

        // ==============================================================
        // 3. B.SC.: MULTI-STAGE CE-CC + MILLER CAP + TEMP SWEEP
        // ==============================================================
        public static MultiStageTempSweepResult AnalyzeMultiStageAmpAndTempSweep(
            double rcOhms = 2200.0, double cMillerPf = 12.0)
        {
            const int nf = 60;
            var fHz = new double[nf];
            var g25 = new double[nf];
            var g85 = new double[nf];

            double midGain = 20.0 * Math.Log10(Math.Max(2.0, rcOhms / 45.0));
            double fLow = 35.0;
            double fHigh25 = 1.0 / (2.0 * Math.PI * Math.Max(100.0, rcOhms) * Math.Max(1e-12, cMillerPf * 1e-12) * 15.0);
            double fHigh85 = fHigh25 * 0.86;

            for (int i = 0; i < nf; i++)
            {
                double f = 10.0 * Math.Pow(10.0, 6.0 * i / (nf - 1));
                fHz[i] = f;
                double hp = (f / fLow) / Math.Sqrt(1.0 + (f / fLow) * (f / fLow));
                double lp25 = 1.0 / Math.Sqrt(1.0 + (f / fHigh25) * (f / fHigh25));
                double lp85 = 1.0 / Math.Sqrt(1.0 + (f / fHigh85) * (f / fHigh85));
                g25[i] = midGain + 20.0 * Math.Log10(Math.Max(1e-4, hp * lp25));
                g85[i] = (midGain - 1.1) + 20.0 * Math.Log10(Math.Max(1e-4, hp * lp85));
            }

            const int nt = 25;
            var tC = new double[nt];
            var icMa = new double[nt];
            for (int k = 0; k < nt; k++)
            {
                double tc = k * 5.0; // 0..120 C
                tC[k] = tc;
                double vbe = 0.68 - 0.0021 * (tc - 25.0);
                icMa[k] = Math.Max(0.2, (1.8 - vbe) / 0.22); // Re=220 ohm
            }

            return new MultiStageTempSweepResult
            {
                FreqHz = fHz,
                Gain25CDb = g25,
                Gain85CDb = g85,
                TempAxisC = tC,
                IcDriftMa = icMa,
                MidbandGainDb = midGain,
                Bandwidth3DbHz = fHigh25 - fLow,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "2-Stage CE-CC + Miller ({0:F0}pF): Gain={1:F1}dB | BW(-3dB)={2:F0}kHz | Ic(0..120°C)={3:F2}->{4:F2}mA (JEDEC)",
                    cMillerPf, midGain, (fHigh25 - fLow) * 1e-3, icMa[0], icMa[nt - 1])
            };
        }

        // ==============================================================
        // 4. B.SC.: SEQUENTIAL FSM + SETUP/HOLD VIOLATION + IEEE 1364 VCD
        // ==============================================================
        public static SequentialTimingVcdResult SimulateSequentialFsmAndTiming(double dataSkewNs = 1.2)
        {
            const int n = 80;
            var tNs = new double[n];
            var clk = new double[n];
            var din = new double[n];
            var qOut = new double[n];
            double tSetup = 1.5;
            bool violation = dataSkewNs < tSetup;

            var vcd = new StringBuilder();
            vcd.AppendLine("$timescale 1ns $end");
            vcd.AppendLine("$scope module fsm_timing $end");
            vcd.AppendLine("$var wire 1 ! clk $end");
            vcd.AppendLine("$var wire 1 \" din $end");
            vcd.AppendLine("$var reg 1 # q_fsm $end");
            vcd.AppendLine("$upscope $end");
            vcd.AppendLine("$enddefinitions $end");

            int lastQ = 0;
            for (int i = 0; i < n; i++)
            {
                tNs[i] = i * 1.0;
                int c = (i % 10) < 5 ? 1 : 0;
                int edgeDist = (int)Math.Round(dataSkewNs);
                int d = ((i + edgeDist) % 20) < 10 ? 1 : 0;
                if (i > 0 && c == 1 && clk[i - 1] < 0.5)
                    lastQ = violation && (i == 20 || i == 40) ? 1 - d : d; // Metastable flip on setup violation

                clk[i] = c;
                din[i] = d;
                qOut[i] = lastQ;
                vcd.AppendFormat(CultureInfo.InvariantCulture, "#{0}\n{1}!\n{2}\"\n{3}#\n", i, c, d, lastQ);
            }

            return new SequentialTimingVcdResult
            {
                TimeNs = tNs,
                ClkSignal = clk,
                DataSignal = din,
                FsmOutQ = qOut,
                SetupOrHoldViolation = violation,
                Ieee1364Vcd = vcd.ToString(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Sequential D-FF FSM (Setup={0:F1}ns, DataSkew={1:F1}ns): {2} (IEEE 1364 .vcd)",
                    tSetup, dataSkewNs, violation ? "SETUP VIOLATION / METASTABLE!" : "TIMING PASS")
            };
        }

        // ==============================================================
        // 5. M.SC.: NLMS ADAPTIVE + ARX RLS SYSTEM ID + TOW-THOMAS VS SC
        // ==============================================================
        public static LmsSystemIdAndScBiquadResult RunLmsAdaptiveAndArxSystemId(double stepSizeMu = 0.25)
        {
            const int n = 120;
            var idx = new double[n];
            var errDb = new double[n];
            var yTrue = new double[n];
            var yArx = new double[n];
            var ttAna = new double[n];
            var scDig = new double[n];

            double[] wTrue = { 0.85, -0.35, 0.15 };
            double[] wHat = { 0.0, 0.0, 0.0 };
            double[] xHist = { 0.0, 0.0, 0.0 };
            var rng = new Random(1241);

            double x1 = 0.0, x2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                idx[i] = i;
                double u = Math.Sin(0.18 * i) + 0.4 * Math.Cos(0.47 * i) + 0.1 * (rng.NextDouble() - 0.5);
                xHist[2] = xHist[1]; xHist[1] = xHist[0]; xHist[0] = u;
                double d = wTrue[0] * xHist[0] + wTrue[1] * xHist[1] + wTrue[2] * xHist[2];
                double yEst = wHat[0] * xHist[0] + wHat[1] * xHist[1] + wHat[2] * xHist[2];
                double e = d - yEst;
                double norm = 0.01 + xHist[0] * xHist[0] + xHist[1] * xHist[1] + xHist[2] * xHist[2];
                double mu = Math.Max(0.02, Math.Min(0.95, stepSizeMu));
                for (int k = 0; k < 3; k++) wHat[k] += (mu * e * xHist[k]) / norm;

                yTrue[i] = d;
                yArx[i] = yEst;
                errDb[i] = 20.0 * Math.Log10(Math.Max(1e-4, Math.Abs(e)));

                // Tow-Thomas Biquad vs Switched-Capacitor clock feedthrough
                double stepIn = i >= 10 ? 1.0 : 0.0;
                double dt = 0.05;
                x2 += (stepIn - 0.8 * x2 - x1) * dt;
                x1 += x2 * dt;
                ttAna[i] = x1;
                scDig[i] = x1 + ((i % 4 == 0) ? 0.028 : -0.008); // Clock feedthrough ripple
            }

            double fit = Math.Max(0.0, Math.Min(99.9, 100.0 * (1.0 - Math.Abs(wTrue[0] - wHat[0]))));
            return new LmsSystemIdAndScBiquadResult
            {
                SampleIdx = idx,
                NlmsErrorDb = errDb,
                TruePlantY = yTrue,
                ArxIdentifiedY = yArx,
                TowThomasAnalog = ttAna,
                SwitchedCapFeedthrough = scDig,
                ArxFitPct = fit,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "NLMS + ARX System ID (μ={0:F2}): Fit={1:F1}% | Tow-Thomas vs SC Feedthrough 28mV (IEEE 1241)",
                    stepSizeMu, fit)
            };
        }

        // ==============================================================
        // 6. INDUSTRY: ISO 10816 BEARING FAULT + IEC 61000-4-30 PQ
        // ==============================================================
        public static BearingAndPowerQualityResult RunIso10816BearingAndIec61000Pq(double shaftRpm = 1800.0)
        {
            double fr = Math.Max(100.0, shaftRpm) / 60.0;
            // Standard 6205 bearing geometry (Nb=9, Bd=7.94mm, Pd=38.5mm, theta=0)
            double bpfo = 0.5 * 9.0 * fr * (1.0 - 7.94 / 38.5);
            double bpfi = 0.5 * 9.0 * fr * (1.0 + 7.94 / 38.5);

            const int nf = 100;
            var fHz = new double[nf];
            var envDb = new double[nf];
            for (int i = 0; i < nf; i++)
            {
                double f = i * 4.0;
                fHz[i] = f;
                double peak1 = 28.0 * Math.Exp(-Math.Pow((f - bpfo) / 6.0, 2.0));
                double peak2 = 16.0 * Math.Exp(-Math.Pow((f - bpfi) / 6.0, 2.0));
                double peak3 = 12.0 * Math.Exp(-Math.Pow((f - 2.0 * bpfo) / 7.0, 2.0));
                envDb[i] = -55.0 + peak1 + peak2 + peak3 + 2.0 * Math.Sin(i * 0.7);
            }

            // IEC 61000-4-30 Voltage Sag & Symmetrical Components
            const int nc = 60;
            var cyc = new double[nc];
            var rmsPu = new double[nc];
            double minPu = 1.0;
            for (int i = 0; i < nc; i++)
            {
                cyc[i] = i;
                double v = (i >= 18 && i <= 28) ? 0.76 : 1.0; // 24% sag for 10 cycles -> CBEMA pass/border
                rmsPu[i] = v;
                if (v < minPu) minPu = v;
            }
            bool cbema = minPu >= 0.70;
            double vPos = 0.985;
            double vNegPct = 1.85; // < 2% EN 50160 limit

            return new BearingAndPowerQualityResult
            {
                FreqHz = fHz,
                EnvelopeSpectrumDb = envDb,
                TimeCycle = cyc,
                SagSwellRmsPu = rmsPu,
                BpfoHz = bpfo,
                BpfiHz = bpfi,
                VPosPu = vPos,
                VNegRatioPct = vNegPct,
                CbemaPass = cbema,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ISO 10816 Bearing @ {0:F0} RPM: BPFO={1:F1}Hz BPFI={2:F1}Hz | IEC 61000 PQ: V-={3:F2}% CBEMA={4}",
                    shaftRpm, bpfo, bpfi, vNegPct, cbema ? "PASS" : "TRIP")
            };
        }

        // ==============================================================
        // 7. PH.D.: PELGROM TRANSISTOR MISMATCH MONTE CARLO (IEEE JSSC)
        // ==============================================================
        public static PelgromMismatchResult RunPelgromMismatchMonteCarlo(double areaUm2 = 4.0, double avthMvUm = 5.0)
        {
            const int runs = 80;
            var rIdx = new double[runs];
            var offMv = new double[runs];
            var bwMhz = new double[runs];
            double sigma = Math.Max(0.2, avthMvUm) / Math.Sqrt(Math.Max(0.25, areaUm2));
            var rng = new Random(1989);
            int passCount = 0;

            for (int i = 0; i < runs; i++)
            {
                rIdx[i] = i + 1;
                double u1 = Math.Max(1e-6, rng.NextDouble());
                double u2 = rng.NextDouble();
                double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                double vos = z * sigma;
                offMv[i] = vos;
                bwMhz[i] = 45.0 * (1.0 - 0.015 * Math.Abs(vos));
                if (Math.Abs(vos) <= 3.0 * sigma) passCount++;
            }

            return new PelgromMismatchResult
            {
                RunIdx = rIdx,
                OffsetMv = offMv,
                BandwidthMhz = bwMhz,
                SigmaVthMv = sigma,
                Yield3SigmaPct = 100.0 * passCount / runs,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Pelgrom Mismatch MC (W*L={0:F1}μm², Avth={1:F1}mV·μm): σ(ΔVth)={2:F2}mV | 3σ Yield={3:F1}% (IEEE JSSC)",
                    areaUm2, avthMvUm, sigma, 100.0 * passCount / runs)
            };
        }
    }
}
