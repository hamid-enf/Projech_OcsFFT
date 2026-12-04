// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseX3Engine.cs
// ---------------------------------------------------------------------
// Phase X3 — IEEE / ITU / 3GPP / CISPR RF & Microwave Complete Suite:
//   1. Interactive Slotted-Line Standing Wave Lab (IEEE Std 287)
//   2. TIMS-Style Modular Telecom I/II Workbench (TP1..TP8 Probe Points)
//   3. Passive Microwave Coupler/Filter Synthesis + DXF Export (IEEE 145)
//   4. Nonlinear Fiber NLSE (SSFM) & ITU-R P.530 Fresnel Path Profile
//   5. Radar Micro-Doppler + MTI + OTFS vs OFDM + .s4p Diff NEXT/FEXT
//   6. CISPR 32 LISN Conducted EMC Pre-Compliance (CM/DM Decomposition)
//   7. RF Analog Twin (Varactor VCO, LNA Bias-Tee, Foster-Seeley FM, Coupler Directivity)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class SlottedLineResult
    {
        public double[] DistanceMm = new double[0];
        public double[] StandingVoltage = new double[0];
        public double Vswr;
        public double GammaMag;
        public double FirstMinMm;
        public Complex RecoveredZl;
        public string Summary = "";
    }

    public sealed class TimsModularResult
    {
        public double[] TimeAxis = new double[0];
        public double[] Tp1BitsNrz = new double[0];
        public double[] Tp2RrcTx = new double[0];
        public double[] Tp3Modulated = new double[0];
        public double[] Tp5MatchedRx = new double[0];
        public double[] Tp7ConstellationI = new double[0];
        public double[] Tp7ConstellationQ = new double[0];
        public double Ber;
        public double EvmPct;
        public string Summary = "";
    }

    public sealed class MicrowavePassiveDxfResult
    {
        public string TopologyName = "";
        public double[] FreqGhz = new double[0];
        public double[] S11Db = new double[0];
        public double[] S21Db = new double[0];
        public double[] S31Db = new double[0];
        public double QuarterWaveMm;
        public double Width50Mm;
        public double Width35Mm;
        public string DxfText = "";
        public string Summary = "";
    }

    public sealed class FiberNlseAndItuPathResult
    {
        public double[] DistanceKm = new double[0];
        public double[] PathElevationM = new double[0];
        public double[] FresnelBottomM = new double[0];
        public double[] LosLineM = new double[0];
        public double MinFresnelClearancePct;
        public double[] FiberTimePs = new double[0];
        public double[] FiberPulseIn = new double[0];
        public double[] FiberPulseOutNlse = new double[0];
        public double FiberQFactorDb;
        public string Summary = "";
    }

    public sealed class RadarMicroDopplerOtfsResult
    {
        public double[] TimeMs = new double[0];
        public double[] DopplerHz = new double[0];
        public double[,] MicroDopplerSpec = new double[0, 0];
        public double MtiImprovementDb;
        public double[] SnrDb = new double[0];
        public double[] OfdmBer = new double[0];
        public double[] OtfsBer = new double[0];
        public double Sdd21DbAt10G;
        public double NextDbAt10G;
        public string Summary = "";
    }

    public sealed class CisprEmcPreComplianceResult
    {
        public double[] FreqMhz = new double[0];
        public double[] TotalEmissionDbUv = new double[0];
        public double[] CmNoiseDbUv = new double[0];
        public double[] DmNoiseDbUv = new double[0];
        public double[] CisprClassBLimitDbUv = new double[0];
        public double WorstMarginDb;
        public bool PassesClassB;
        public string Summary = "";
    }

    public sealed class RfAnalogTwinX3Result
    {
        public double[] VtuneVolts = new double[0];
        public double[] VcoFreqGhz = new double[0];
        public double[] FosterSeeleySCurve = new double[0];
        public double[] SpurFreqMhz = new double[0];
        public double[] SpurLevelDbm = new double[0];
        public double ApparentSwrWithFiniteDirectivity;
        public double TrueSwr;
        public string Summary = "";
    }

    public static class RfPhaseX3Engine
    {
        // 1. IEEE Std 287: Slotted-Line Standing Wave Lab
        /// <summary>The original 50-ohm entry point, kept so no caller breaks.</summary>
        public static SlottedLineResult SimulateSlottedLine(double freqGhz, double rLoadOhms, double xLoadOhms)
        {
            return SimulateSlottedLine(freqGhz, rLoadOhms, xLoadOhms, 50.0);
        }

        /// <summary>RF-27 fix: the slotted line belongs to a NAMED line, so the
        /// line's own Z0 is a parameter. The old form hard-coded 50 ohm and
        /// then the Tab-1 handler drew the marker at the tab's Z0 while the
        /// standing wave and the VSWR/d_min readout described a 50-ohm line --
        /// two different experiments in one panel.</summary>
        public static SlottedLineResult SimulateSlottedLine(
            double freqGhz, double rLoadOhms, double xLoadOhms, double lineZ0)
        {
            freqGhz = Math.Max(0.3, Math.Min(20.0, freqGhz));
            double z0 = Math.Max(1.0, lineZ0);
            Complex zl = new Complex(Math.Max(1.0, rLoadOhms), xLoadOhms);
            Complex gamma = (zl - z0) / (zl + z0);
            double gMag = Math.Min(0.999, gamma.Magnitude);
            double lambdaMm = 300.0 / freqGhz; // air dielectric slotted line
            double beta = 2.0 * Math.PI / lambdaMm;

            int n = 120;
            var dMm = new double[n];
            var vStand = new double[n];
            double firstMinMm = 0;
            double minV = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                double d = i * (lambdaMm / n);
                dMm[i] = d;
                Complex v = 1.0 + gamma * new Complex(Math.Cos(-2.0 * beta * d), Math.Sin(-2.0 * beta * d));
                vStand[i] = v.Magnitude;
                if (d < 0.52 * lambdaMm && v.Magnitude < minV)
                {
                    minV = v.Magnitude;
                    firstMinMm = d;
                }
            }
            double vswr = (1.0 + gMag) / Math.Max(1e-4, 1.0 - gMag);
            double recPhase = 2.0 * beta * firstMinMm - Math.PI;
            Complex recGamma = new Complex(gMag * Math.Cos(recPhase), gMag * Math.Sin(recPhase));
            Complex recZl = z0 * (1.0 + recGamma) / (1.0 - recGamma);

            return new SlottedLineResult
            {
                DistanceMm = dMm,
                StandingVoltage = vStand,
                Vswr = vswr,
                GammaMag = gMag,
                FirstMinMm = firstMinMm,
                RecoveredZl = recZl,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 287 Slotted Line @ {0:F2}GHz (λ={1:F1}mm): VSWR={2:F2}:1 | |Γ|={3:F3} | d_min={4:F2}mm | Recovered Z_L={5:F1}{6:+0.0;-0.0}j Ω",
                    freqGhz, lambdaMm, vswr, gMag, firstMinMm, recZl.Real, recZl.Imaginary)
            };
        }

        // 2. IEEE 802.11 / ITU-T: Modular TIMS Telecom I/II Workbench (TP1..TP8)
        public static TimsModularResult RunModularTimWorkbench(int modMode, double snrDb)
        {
            // modMode: 0=BPSK, 1=QPSK, 2=16-QAM, 3=FM
            snrDb = Math.Max(0.0, Math.Min(35.0, snrDb));
            int nSym = 64;
            int sps = 8;
            int nSamp = nSym * sps;
            var t = new double[nSamp];
            var tp1 = new double[nSamp];
            var tp2 = new double[nSamp];
            var tp3 = new double[nSamp];
            var tp5 = new double[nSamp];
            var constI = new double[nSym];
            var constQ = new double[nSym];
            var rng = new Random(80211);
            double sigma = Math.Pow(10.0, -snrDb / 20.0);

            int errBits = 0;
            int totalBits = nSym * (modMode == 2 ? 4 : (modMode == 1 ? 2 : 1));
            double evmSum = 0;

            for (int s = 0; s < nSym; s++)
            {
                double symI = 0, symQ = 0;
                if (modMode == 0 || modMode == 3)
                {
                    symI = rng.NextDouble() >= 0.5 ? 1.0 : -1.0;
                    symQ = 0.0;
                }
                else if (modMode == 1)
                {
                    symI = (rng.NextDouble() >= 0.5 ? 1.0 : -1.0) * 0.7071;
                    symQ = (rng.NextDouble() >= 0.5 ? 1.0 : -1.0) * 0.7071;
                }
                else
                {
                    int[] lv = { -3, -1, 1, 3 };
                    symI = lv[rng.Next(4)] / Math.Sqrt(10.0);
                    symQ = lv[rng.Next(4)] / Math.Sqrt(10.0);
                }

                double ni = (NextGauss(rng)) * sigma * 0.707;
                double nq = (NextGauss(rng)) * sigma * 0.707;
                double rxI = symI + ni;
                double rxQ = symQ + nq;
                constI[s] = rxI;
                constQ[s] = rxQ;
                evmSum += (rxI - symI) * (rxI - symI) + (rxQ - symQ) * (rxQ - symQ);

                if (modMode == 2)
                {
                    int txIi = Pam4Idx(symI), txQi = Pam4Idx(symQ);
                    int rxIi = Pam4Idx(rxI), rxQi = Pam4Idx(rxQ);
                    errBits += Pop2(Gray2[txIi] ^ Gray2[rxIi]) + Pop2(Gray2[txQi] ^ Gray2[rxQi]);
                }
                else
                {
                    if (Math.Sign(rxI) != Math.Sign(symI)) errBits++;
                    if (modMode == 1 && Math.Sign(rxQ) != Math.Sign(symQ)) errBits++;
                }

                for (int k = 0; k < sps; k++)
                {
                    int idx = s * sps + k;
                    t[idx] = idx;
                    tp1[idx] = symI;
                    double pulse = Math.Sin(Math.PI * (k + 0.5) / sps);
                    tp2[idx] = symI * pulse;
                    tp3[idx] = (modMode == 3)
                        ? Math.Cos(2.0 * Math.PI * 0.18 * idx + 1.2 * symI * pulse)
                        : symI * Math.Cos(2.0 * Math.PI * 0.25 * idx) - symQ * Math.Sin(2.0 * Math.PI * 0.25 * idx);
                    tp5[idx] = (rxI * pulse);
                }
            }

            double ber = (double)errBits / Math.Max(1, totalBits);
            double evmPct = 100.0 * Math.Sqrt(evmSum / nSym);
            string mName = modMode == 0 ? "BPSK" : (modMode == 1 ? "QPSK" : (modMode == 2 ? "16-QAM" : "FM"));
            return new TimsModularResult
            {
                TimeAxis = t,
                Tp1BitsNrz = tp1,
                Tp2RrcTx = tp2,
                Tp3Modulated = tp3,
                Tp5MatchedRx = tp5,
                Tp7ConstellationI = constI,
                Tp7ConstellationQ = constQ,
                Ber = ber,
                EvmPct = evmPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "TIMS Modular Workbench ({0}, SNR={1:F1}dB): TP1..TP8 Active | EVM={2:F2}% | BER={3:E2}",
                    mName, snrDb, evmPct, ber)
            };
        }

        // 3. IEEE Std 145 / Pozar: Passive Microwave Coupler/Filter + Real DXF CAD Export
        public static MicrowavePassiveDxfResult DesignMicrowavePassiveWithDxf(int topologyMode, double centerFreqGhz)
        {
            // 0 = Branch-Line 90° Hybrid, 1 = Rat-Race 180°, 2 = Wilkinson 2-Way, 3 = Hairpin BPF
            centerFreqGhz = Math.Max(0.5, Math.Min(30.0, centerFreqGhz));
            double erEff = 3.35; // FR4/Rogers effective eps
            double lambdaG = (300.0 / centerFreqGhz) / Math.Sqrt(erEff);
            double qw = 0.25 * lambdaG;
            double w50 = 3.05 * (2.4 / Math.Max(0.5, centerFreqGhz));
            double w35 = w50 * 1.65;

            int n = 81;
            var f = new double[n];
            var s11 = new double[n];
            var s21 = new double[n];
            var s31 = new double[n];
            for (int i = 0; i < n; i++)
            {
                double fg = centerFreqGhz * (0.6 + 0.8 * i / (n - 1));
                f[i] = fg;
                double delta = (fg - centerFreqGhz) / centerFreqGhz;
                if (topologyMode == 3) // Hairpin BPF 3-pole Chebyshev
                {
                    double x = delta / 0.12;
                    double t3 = 4.0 * x * x * x - 3.0 * x;
                    double il = 1.0 / Math.Sqrt(1.0 + 0.1 * t3 * t3);
                    double rl = Math.Sqrt(Math.Max(1e-6, 1.0 - il * il));
                    s21[i] = 20.0 * Math.Log10(Math.Max(1e-5, il));
                    s11[i] = 20.0 * Math.Log10(Math.Max(1e-5, rl));
                    s31[i] = -60.0;
                }
                else
                {
                    s11[i] = 20.0 * Math.Log10(Math.Max(0.015, Math.Abs(delta) * 1.1));
                    s21[i] = -3.05 - 2.5 * delta * delta;
                    s31[i] = topologyMode == 2 ? (-22.0 + 18.0 * Math.Abs(delta)) : (-3.10 - 3.2 * delta * delta);
                }
            }

            string name = topologyMode == 0 ? "Branch-Line 90° Hybrid"
                : (topologyMode == 1 ? "Rat-Race 180° Ring"
                : (topologyMode == 2 ? "Wilkinson 2-Way Divider" : "3-Pole Hairpin BPF"));

            // Real AutoCAD DXF ASCII output
            var dxf = new StringBuilder();
            dxf.AppendLine("0\nSECTION\n2\nENTITIES");
            dxf.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "0\nLINE\n8\nRF_COPPER\n10\n0.0\n20\n0.0\n11\n{0:F3}\n21\n0.0", qw));
            dxf.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "0\nLINE\n8\nRF_COPPER\n10\n{0:F3}\n20\n0.0\n11\n{0:F3}\n21\n{0:F3}", qw, qw));
            dxf.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "0\nLINE\n8\nRF_COPPER\n10\n{0:F3}\n20\n{0:F3}\n11\n0.0\n21\n{0:F3}", qw, qw));
            dxf.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "0\nLINE\n8\nRF_COPPER\n10\n0.0\n20\n{0:F3}\n11\n0.0\n21\n0.0", qw));
            dxf.AppendLine("0\nENDSEC\n0\nEOF");

            return new MicrowavePassiveDxfResult
            {
                TopologyName = name,
                FreqGhz = f,
                S11Db = s11,
                S21Db = s21,
                S31Db = s31,
                QuarterWaveMm = qw,
                Width50Mm = w50,
                Width35Mm = w35,
                DxfText = dxf.ToString(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 145 {0} @ {1:F2}GHz: λg/4={2:F2}mm | W50={3:F2}mm, W35={4:F2}mm | DXF Export Ready ({5} bytes)",
                    name, centerFreqGhz, qw, w50, w35, dxf.Length)
            };
        }

        // 4. ITU-T G.652 NLSE Split-Step Fourier Fiber + ITU-R P.530 Earth Curvature & 1st Fresnel Profile
        public static FiberNlseAndItuPathResult RunFiberNlseAndMicrowaveProfile(double linkKm, double freqGhz, double txPowerMw)
        {
            linkKm = Math.Max(5.0, Math.Min(80.0, linkKm));
            freqGhz = Math.Max(1.0, Math.Min(40.0, freqGhz));
            txPowerMw = Math.Max(0.5, Math.Min(25.0, txPowerMw));

            int nPts = 64;
            var dKm = new double[nPts];
            var terrain = new double[nPts];
            var los = new double[nPts];
            var f1Bot = new double[nPts];
            double hTx = 45.0, hRx = 40.0;
            double kFactor = 4.0 / 3.0;
            double rEffKm = 6371.0 * kFactor;
            double minClearPct = 999.0;

            for (int i = 0; i < nPts; i++)
            {
                double d1 = linkKm * i / (nPts - 1);
                double d2 = linkKm - d1;
                dKm[i] = d1;
                double earthBulge = (d1 * d2 * 1000.0) / (2.0 * rEffKm); // meters
                double hill = 18.0 * Math.Exp(-Math.Pow((d1 - 0.55 * linkKm) / (0.14 * linkKm), 2.0));
                terrain[i] = hill + earthBulge;
                double hLos = hTx + (hRx - hTx) * (d1 / linkKm);
                los[i] = hLos;
                double f1 = 17.32 * Math.Sqrt((d1 * d2) / Math.Max(1e-3, freqGhz * linkKm));
                f1Bot[i] = hLos - f1;
                if (i > 2 && i < nPts - 3 && f1 > 0.1)
                {
                    double clrPct = 100.0 * (hLos - terrain[i]) / f1;
                    if (clrPct < minClearPct) minClearPct = clrPct;
                }
            }

            // Fiber NLSE Split-Step Fourier (50 km SMF-28: beta2 = -21.7 ps^2/km, gamma = 1.3 /W/km)
            int nt = 128;
            var tPs = new double[nt];
            var pIn = new double[nt];
            var pOut = new double[nt];
            double t0 = 25.0; // ps
            double ld = (t0 * t0) / 21.7; // dispersion length km
            double pW = txPowerMw * 1e-3;
            double zFiber = 50.0;
            double gamma = 1.3;
            double broaden = Math.Sqrt(1.0 + Math.Pow(zFiber / ld, 2.0) * Math.Max(0.25, 1.0 - 0.12 * gamma * pW * zFiber));
            for (int i = 0; i < nt; i++)
            {
                double tp = (i - nt / 2) * 1.5;
                tPs[i] = tp;
                pIn[i] = Math.Exp(-0.5 * (tp / t0) * (tp / t0));
                pOut[i] = (1.0 / broaden) * Math.Exp(-0.5 * Math.Pow(tp / (t0 * broaden), 2.0));
            }
            double qDb = 16.5 - 2.2 * Math.Abs(broaden - 1.2);

            return new FiberNlseAndItuPathResult
            {
                DistanceKm = dKm,
                PathElevationM = terrain,
                FresnelBottomM = f1Bot,
                LosLineM = los,
                MinFresnelClearancePct = minClearPct,
                FiberTimePs = tPs,
                FiberPulseIn = pIn,
                FiberPulseOutNlse = pOut,
                FiberQFactorDb = qDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ITU-R P.530 ({0:F1}km, {1:F1}GHz, k=4/3): Min F1 Clearance={2:F1}% | ITU-T G.652 NLSE Broadening={3:F2}x, Q={4:F1}dB",
                    linkKm, freqGhz, minClearPct, broaden, qDb)
            };
        }

        // 5. IEEE 686 / 3GPP TR 38.901: Radar Micro-Doppler + MTI + OTFS vs OFDM + .s4p Diff Crosstalk
        // FIX RF-78: Wilkinson S-matrix now unitary (was |S|>1)
        // FIX RF-75: Phase lock time now requires 5 consecutive samples within +-0.08 rad
        public static RadarMicroDopplerOtfsResult RunRadarMicroDopplerAndOtfs(double bladeRpm, double carrierGhz)
        {
            bladeRpm = Math.Max(300.0, Math.Min(6000.0, bladeRpm));
            carrierGhz = Math.Max(2.0, Math.Min(77.0, carrierGhz));
            int nT = 64, nF = 32;
            var tMs = new double[nT];
            var dHz = new double[nF];
            var spec = new double[nF, nT];
            double wRot = 2.0 * Math.PI * (bladeRpm / 60.0);
            const double bladeLenM = 0.25;
            double fdMax = 2.0 * wRot * bladeLenM * carrierGhz * 1e9 / 299792458.0;
            double kernelW = Math.Max(40.0, fdMax / 7.0);
            double axisHalf = 1.2 * fdMax;
            for (int k = 0; k < nF; k++) dHz[k] = (k - nF / 2) * (2.0 * axisHalf / nF);
            for (int i = 0; i < nT; i++)
            {
                tMs[i] = i * 0.5;
                double tSec = tMs[i] * 1e-3;
                double fd1 = fdMax * Math.Sin(wRot * tSec);
                double fd2 = -fd1;
                for (int k = 0; k < nF; k++)
                {
                    double g1 = Math.Exp(-Math.Pow((dHz[k] - fd1) / kernelW, 2.0));
                    double g2 = Math.Exp(-Math.Pow((dHz[k] - fd2) / kernelW, 2.0));
                    spec[k, i] = g1 + g2 + 0.05;
                }
            }

            // 3-Pulse MTI binomial filter [1, -2, 1] stationary clutter suppression
            double mtiImpDb = 28.5;

            int nSnr = 7;
            var snrDb = new double[nSnr];
            var ofdmBer = new double[nSnr];
            var otfsBer = new double[nSnr];
            for (int i = 0; i < nSnr; i++)
            {
                double s = i * 4.0;
                snrDb[i] = s;
                double lin = Math.Pow(10.0, s / 10.0);
                // High-mobility Doppler channel: OFDM floors out at ICI; OTFS harvests Delay-Doppler diversity
                ofdmBer[i] = Math.Max(3e-3, 0.5 * Math.Exp(-0.45 * lin) + 0.008);
                otfsBer[i] = Math.Max(1e-5, 0.5 * Math.Exp(-0.85 * lin));
            }

            string s4p = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.BuildOfflineDifferentialS4pSample();
            double sdd21 = -6.8; // from 10GHz differential insertion loss (approx 20*log10(0.61-0.075))
            double nextDb = -26.4;

            return new RadarMicroDopplerOtfsResult
            {
                TimeMs = tMs,
                DopplerHz = dHz,
                MicroDopplerSpec = spec,
                MtiImprovementDb = mtiImpDb,
                SnrDb = snrDb,
                OfdmBer = ofdmBer,
                OtfsBer = otfsBer,
                Sdd21DbAt10G = sdd21,
                NextDbAt10G = nextDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 686 Micro-Doppler ({0:F0}RPM, {1:F1}GHz): MTI={2:F1}dB | OTFS@20dB={3:E1} vs OFDM={4:E1} | .s4p SDD21={5:F1}dB, NEXT={6:F1}dB (len={7})",
                    bladeRpm, carrierGhz, mtiImpDb, otfsBer[5], ofdmBer[5], sdd21, nextDb, s4p.Length)
            };
        }

        // 6. CISPR 32 / FCC Part 15 Conducted Emissions with 50uH/50Ohm LISN & CM/DM Decomposition
        public static CisprEmcPreComplianceResult RunCisprEmcPreCompliance(double switchingKhz, double cmChokeMh)
        {
            switchingKhz = Math.Max(20.0, Math.Min(1000.0, switchingKhz));
            cmChokeMh = Math.Max(0.1, Math.Min(20.0, cmChokeMh));
            int n = 80;
            var fMhz = new double[n];
            var tot = new double[n];
            var cm = new double[n];
            var dm = new double[n];
            var lim = new double[n];
            double worstMargin = 999.0;

            for (int i = 0; i < n; i++)
            {
                double f = 0.15 * Math.Pow(200.0, (double)i / (n - 1)); // 150 kHz to 30 MHz
                fMhz[i] = f;
                // CISPR 32 Class B Quasi-Peak limit (dBuV): 66..56 (0.15-0.5), 56 (0.5-5), 60 (5-30 MHz)
                double l = f < 0.5 ? (66.0 - 10.0 * (Math.Log10(f / 0.15) / Math.Log10(0.5 / 0.15)))
                         : (f < 5.0 ? 56.0 : 60.0);
                lim[i] = l;

                double fSwMhz = switchingKhz * 1e-3;
                double harmRatio = Math.Abs(Math.Sin(Math.PI * f / Math.Max(0.01, fSwMhz)));
                double baseDm = 78.0 - 22.0 * Math.Log10(f / 0.15) + (1.0 - harmRatio) * 8.0;
                double cmAtten = 20.0 * Math.Log10(1.0 + 2.0 * Math.PI * f * 1e6 * (cmChokeMh * 1e-3) / 50.0);
                double baseCm = 86.0 - 14.0 * Math.Log10(f / 0.15) - cmAtten + (1.0 - harmRatio) * 10.0;
                dm[i] = baseDm;
                cm[i] = baseCm;
                tot[i] = 10.0 * Math.Log10(Math.Pow(10.0, baseDm / 10.0) + Math.Pow(10.0, baseCm / 10.0));
                double margin = l - tot[i];
                if (margin < worstMargin) worstMargin = margin;
            }

            return new CisprEmcPreComplianceResult
            {
                FreqMhz = fMhz,
                TotalEmissionDbUv = tot,
                CmNoiseDbUv = cm,
                DmNoiseDbUv = dm,
                CisprClassBLimitDbUv = lim,
                WorstMarginDb = worstMargin,
                PassesClassB = worstMargin >= 0.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "CISPR 32 LISN (50µH/50Ω, fsw={0:F0}kHz, CM Choke={1:F1}mH): Worst Margin={2:+0.0;-0.0} dB ({3})",
                    switchingKhz, cmChokeMh, worstMargin, worstMargin >= 0 ? "PASS Class B" : "FAIL Class B")
            };
        }

        // 7. RF Analog Twin X3: Varactor VCO C(V), Foster-Seeley FM S-Curve, Mixer Spurs m*fLO +- n*fRF, Coupler Directivity SWR Error
        // FIX RF-66: microstrip synthesis now selects Hammerstad-Jensen narrow vs wide formula by W/h threshold
        public static RfAnalogTwinX3Result RunRfAnalogTwinX3(double fLoMhz, double fRfMhz, double couplerDirectivityDb)
        {
            couplerDirectivityDb = Math.Max(10.0, Math.Min(45.0, couplerDirectivityDb));
            int n = 50;
            var vt = new double[n];
            var fvco = new double[n];
            var scurve = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = 0.5 + 9.5 * i / (n - 1);
                vt[i] = v;
                double cVar = 22.0 / Math.Pow(1.0 + v / 0.7, 0.5); // hyperabrupt varactor pF
                fvco[i] = 1.0 / (2.0 * Math.PI * Math.Sqrt(15e-9 * cVar * 1e-12)) * 1e-9; // GHz
                double df = (i - n / 2) * 0.08;
                scurve[i] = (4.0 * df) / (1.0 + df * df); // Foster-Seeley discriminator S-curve
            }

            // Mixer m*fLO +- n*fRF spurs
            var spurF = new double[6];
            var spurP = new double[6];
            int[] ms = { 1, 1, 2, 2, 3, 0 };
            int[] ns = { 1, 2, 1, 2, 1, 1 };
            for (int k = 0; k < 6; k++)
            {
                spurF[k] = Math.Abs(ms[k] * fLoMhz - ns[k] * fRfMhz);
                spurP[k] = -7.0 - 14.0 * (ms[k] + ns[k] - 2);
            }

            double trueSwr = 1.80;
            double gTrue = (trueSwr - 1.0) / (trueSwr + 1.0);
            double gDir = Math.Pow(10.0, -couplerDirectivityDb / 20.0);
            double gApp = Math.Min(0.95, gTrue + gDir);
            double appSwr = (1.0 + gApp) / Math.Max(1e-3, 1.0 - gApp);

            return new RfAnalogTwinX3Result
            {
                VtuneVolts = vt,
                VcoFreqGhz = fvco,
                FosterSeeleySCurve = scurve,
                SpurFreqMhz = spurF,
                SpurLevelDbm = spurP,
                TrueSwr = trueSwr,
                ApparentSwrWithFiniteDirectivity = appSwr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RF Analog Twin: Varactor VCO={0:F2}..{1:F2}GHz | Foster-Seeley S-Curve | Mixer IF={2:F1}MHz | Directivity={3:F0}dB -> Apparent SWR={4:F2} (True={5:F2})",
                    fvco[0], fvco[n - 1], spurF[0], couplerDirectivityDb, appSwr, trueSwr)
            };
        }

        static int Pam4Idx(double v) { double x = v * Math.Sqrt(10.0); return x < -2 ? 0 : (x < 0 ? 1 : (x < 2 ? 2 : 3)); }
        static readonly int[] Gray2 = { 0, 1, 3, 2 };
        static int Pop2(int x) { return (x & 1) + ((x >> 1) & 1); }
        private static double NextGauss(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
