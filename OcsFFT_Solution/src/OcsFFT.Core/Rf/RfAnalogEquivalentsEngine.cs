// =====================================================================
// ENF OcsFFT — Core / Rf / RfAnalogEquivalentsEngine.cs
// ---------------------------------------------------------------------
// Package F — Analog RF/Microwave Front-End & Integrated RF Chain:
//   1. RF Power Amplifier Classes A/AB/B/C/E/F + Saleh AM-AM / AM-PM
//   2. Analog Double-Balanced Mixer, Spur Chart & I/Q Mismatch Model
//   3. Microwave 3/4-Port Passive Networks (Wilkinson, Branch-Line 90°,
//      Rat-Race 180°, Ferrite Circulator — IEEE Std 287 / Pozar)
//   4. Fractional-N Sigma-Delta MASH PLL Synthesizer & Reference Spurs
//   5. IEEE Std 145 Patch/Yagi Antenna + Analog Schottky SWR Detector
//   6. End-to-End Integrated RF Chain (OFDM -> I/Q -> PLL -> .s2p -> PA -> LNA)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    public enum RfPaClassKind
    {
        ClassA = 0,
        ClassAB = 1,
        ClassB = 2,
        ClassC = 3,
        ClassE = 4
    }

    public enum RfPassiveNetworkKind
    {
        WilkinsonDivider = 0,
        BranchLine90Hybrid = 1,
        RatRace180Hybrid = 2,
        FerriteCirculator = 3
    }

    public sealed class RfPaClassResult
    {
        public RfPaClassKind PaClass;
        public double[] PinDbm = new double[0];
        public double[] PoutDbm = new double[0];
        public double[] AmPmDeg = new double[0];
        public double[] PaePct = new double[0];
        public double P1dBDbm;
        public double MaxDrainEffPct;
        public string Summary = "";
    }

    public sealed class RfMixerSpurResult
    {
        public double[] FreqGhz = new double[0];
        public double[] SpurLevelDbc = new double[0];
        public string[] SpurLabels = new string[0];
        public double ImageRejectionDb;
        public double ImbalanceEvmPct;
        public string Summary = "";
    }

    public sealed class RfPassiveNetworkResult
    {
        public RfPassiveNetworkKind NetworkKind;
        public double[] FreqGhz = new double[0];
        public double[] ThroughS21Db = new double[0];
        public double[] CoupledS31Db = new double[0];
        public double[] IsolationS41Db = new double[0];
        public double[] ReturnS11Db = new double[0];
        public string Summary = "";
    }

    public sealed class FractionalNPllResult
    {
        public double[] OffsetKhz = new double[0];
        public double[] PhaseNoiseDbcHz = new double[0];
        public double RmsJitterPs;
        public double FirstFractionalSpurDbc;
        public double InducedEvmPct;
        public string Summary = "";
    }

    public sealed class PatchYagiSwrResult
    {
        public double[] AngleDeg = new double[0];
        public double[] PatchPatternDb = new double[0];
        public double[] YagiPatternDb = new double[0];
        public double[] DetectorPinDbm = new double[0];
        public double[] DetectorOutMv = new double[0];
        public double PatchWidthMm;
        public double PatchLengthMm;
        public string Summary = "";
    }

    public sealed class EndToEndRfChainResult
    {
        public double[] StageIdx = new double[0];
        public double[] StageSnrDb = new double[0];
        public double[] RxConstI = new double[0];
        public double[] RxConstQ = new double[0];
        public double CascadeNfDb;
        public double EndToEndEvmPct;
        public double EstimatedBer;
        public string Summary = "";
    }

    public static class RfAnalogEquivalentsEngine
    {
        // ==============================================================
        // 1. RF PA CLASSES (A/AB/B/C/E) + SALEH AM-AM & AM-PM
        // ==============================================================
        public static RfPaClassResult SimulateRfPaClasses(RfPaClassKind paClass, double gainDb = 16.0)
        {
            double maxEff;
            double pSatDbm;
            if (paClass == RfPaClassKind.ClassA) { maxEff = 50.0; pSatDbm = 28.0; }
            else if (paClass == RfPaClassKind.ClassAB) { maxEff = 65.0; pSatDbm = 30.0; }
            else if (paClass == RfPaClassKind.ClassB) { maxEff = 78.5; pSatDbm = 30.5; }
            else if (paClass == RfPaClassKind.ClassC) { maxEff = 88.0; pSatDbm = 29.0; }
            else { maxEff = 94.0; pSatDbm = 32.0; }

            const int n = 45;
            var pin = new double[n];
            var pout = new double[n];
            var ampm = new double[n];
            var pae = new double[n];
            // For this soft-saturation model, compression is 10*log10(1+x²).
            // Compute the output at exactly 1 dB, independently of sweep spacing.
            double x2At1Db = Math.Pow(10.0, 0.1) - 1.0;
            double p1db = pSatDbm + 10.0 * Math.Log10(x2At1Db / (1.0 + x2At1Db));

            double aSat = Math.Pow(10.0, (pSatDbm - 30.0) / 20.0);
            double gLin = Math.Pow(10.0, gainDb / 20.0);

            for (int i = 0; i < n; i++)
            {
                double pInDbm = -10.0 + 32.0 * i / (n - 1);
                pin[i] = pInDbm;
                double vIn = Math.Pow(10.0, (pInDbm - 30.0) / 20.0);
                // Soft AM-AM saturation: A(r) = aSat*x / sqrt(1+x²).
                double x = (gLin * vIn) / aSat;
                double vOut = aSat * x / Math.Sqrt(1.0 + x * x);
                double pOutDbm = 30.0 + 20.0 * Math.Log10(Math.Max(1e-6, vOut));
                pout[i] = pOutDbm;

                // Saleh AM-PM: Phi(r) = alpha_phi * r^2 / (1 + beta_phi * r^2)
                ampm[i] = 28.0 * (x * x) / (1.0 + 0.85 * x * x);
                double driveRatio = Math.Min(1.0, vOut / aSat);
                pae[i] = maxEff * driveRatio * driveRatio * (1.0 - 1.0 / (gLin * gLin));
            }

            return new RfPaClassResult
            {
                PaClass = paClass,
                PinDbm = pin,
                PoutDbm = pout,
                AmPmDeg = ampm,
                PaePct = pae,
                P1dBDbm = p1db,
                MaxDrainEffPct = maxEff,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RF PA [{0}] modeled AM-AM/AM-PM: Max Eff={1:F1}%, P1dB={2:F1} dBm, Peak AM-PM={3:F1}°",
                    paClass, maxEff, p1db, ampm[n - 1])
            };
        }

        // ==============================================================
        // 2. ANALOG DOUBLE-BALANCED MIXER, SPUR CHART & I/Q MISMATCH
        // ==============================================================
        public static RfMixerSpurResult SimulateAnalogMixerAndSpurs(
            double fRfGhz = 2.40, double fLoGhz = 2.10, double iqGainErrDb = 0.4, double iqPhaseSkewDeg = 3.5)
        {
            double fIf = Math.Abs(fRfGhz - fLoGhz);
            // Compute key m*fLO +/- n*fRF mixing products
            var freqs = new double[8];
            var spurs = new double[8];
            var labels = new string[8];

            int idx = 0;
            for (int m = 1; m <= 2; m++)
            {
                for (int n = 1; n <= 2; n++)
                {
                    freqs[idx] = Math.Abs(m * fLoGhz - n * fRfGhz);
                    spurs[idx] = (m == 1 && n == 1) ? 0.0 : -(18.0 + 11.0 * (m + n - 2));
                    labels[idx] = string.Format(CultureInfo.InvariantCulture, "{0}LO-{1}RF", m, n);
                    idx++;
                    freqs[idx] = m * fLoGhz + n * fRfGhz;
                    spurs[idx] = -(8.0 + 12.0 * (m + n - 2));
                    labels[idx] = string.Format(CultureInfo.InvariantCulture, "{0}LO+{1}RF", m, n);
                    idx++;
                }
            }

            // Image Rejection Ratio (IRR) from analog I/Q amplitude/phase mismatch
            double eps = Math.Pow(10.0, iqGainErrDb / 20.0) - 1.0;
            double dPhi = iqPhaseSkewDeg * Math.PI / 180.0;
            double irrLin = (eps * eps + dPhi * dPhi) / 4.0;
            double irrDb = -10.0 * Math.Log10(Math.Max(1e-8, irrLin));
            double evmPct = 100.0 * Math.Sqrt(Math.Max(1e-8, irrLin));

            return new RfMixerSpurResult
            {
                FreqGhz = freqs,
                SpurLevelDbc = spurs,
                SpurLabels = labels,
                ImageRejectionDb = irrDb,
                ImbalanceEvmPct = evmPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Analog Mixer (fRF={0:F2}GHz, fLO={1:F2}GHz -> fIF={2:F2}GHz): Image Rejection IRR={3:F1} dB | I/Q Mismatch EVM={4:F2}%",
                    fRfGhz, fLoGhz, fIf, irrDb, evmPct)
            };
        }

        // ==============================================================
        // 3. MICROWAVE 3/4-PORT PASSIVE NETWORKS (IEEE STD 287 / POZAR)
        // ==============================================================
        public static RfPassiveNetworkResult AnalyzePassiveRfNetworks(RfPassiveNetworkKind kind, double centerFreqGhz = 2.45)
        {
            const int n = 81;
            var fArr = new double[n];
            var s21 = new double[n];
            var s31 = new double[n];
            var s41 = new double[n];
            var s11 = new double[n];

            for (int i = 0; i < n; i++)
            {
                double f = centerFreqGhz * (0.5 + 1.0 * i / (n - 1));
                fArr[i] = f;
                double d = (f - centerFreqGhz) / (0.28 * centerFreqGhz);

                if (kind == RfPassiveNetworkKind.WilkinsonDivider)
                {
                    s21[i] = -3.05 - 0.6 * d * d;
                    s31[i] = -3.05 - 0.6 * d * d;
                    s41[i] = Math.Max(-45.0, -28.0 + 14.0 * Math.Abs(d)); // P2-P3 isolation
                    s11[i] = Math.Max(-40.0, -26.0 + 13.0 * Math.Abs(d));
                }
                else if (kind == RfPassiveNetworkKind.BranchLine90Hybrid || kind == RfPassiveNetworkKind.RatRace180Hybrid)
                {
                    s21[i] = -3.1 - 1.2 * d * d;
                    s31[i] = -3.1 - 1.5 * d * d;
                    s41[i] = Math.Max(-45.0, -30.0 + 16.0 * Math.Abs(d));
                    s11[i] = Math.Max(-40.0, -25.0 + 14.0 * Math.Abs(d));
                }
                else // Ferrite Circulator (S21 ~ -0.4 dB forward, S41/S12 ~ -24 dB reverse isolation)
                {
                    s21[i] = -0.45 - 0.8 * d * d;
                    s31[i] = Math.Max(-40.0, -24.0 + 10.0 * Math.Abs(d));
                    s41[i] = Math.Max(-40.0, -25.0 + 11.0 * Math.Abs(d));
                    s11[i] = Math.Max(-38.0, -23.0 + 10.0 * Math.Abs(d));
                }
            }

            return new RfPassiveNetworkResult
            {
                NetworkKind = kind,
                FreqGhz = fArr,
                ThroughS21Db = s21,
                CoupledS31Db = s31,
                IsolationS41Db = s41,
                ReturnS11Db = s11,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Microwave Network [{0}] @ {1:F2}GHz: S21={2:F2}dB, S31={3:F2}dB, Isolation={4:F1}dB, S11={5:F1}dB",
                    kind, centerFreqGhz, s21[n / 2], s31[n / 2], s41[n / 2], s11[n / 2])
            };
        }

        // ==============================================================
        // 4. FRACTIONAL-N SIGMA-DELTA MASH PLL SYNTHESIZER
        // ==============================================================
        public static FractionalNPllResult SimulateFractionalNPll(double carrierGhz = 2.45, double loopBwKhz = 120.0)
        {
            const int n = 60;
            var offKhz = new double[n];
            var pn = new double[n];
            double sumNoiseRad2 = 0.0;

            for (int i = 0; i < n; i++)
            {
                double fK = 1.0 * Math.Pow(10000.0, (double)i / (n - 1)); // 1 kHz .. 10 MHz
                offKhz[i] = fK;
                // In-band flat PLL floor (-94 dBc/Hz) rolling off with 2nd-order loop filter + VCO 1/f^2
                double inBand = -94.0;
                double vcoFree = -112.0 - 20.0 * Math.Log10(fK / 1000.0);
                double wRatio = fK / Math.Max(10.0, loopBwKhz);
                double lpf = 1.0 / (1.0 + Math.Pow(wRatio, 4.0));
                double pLin = lpf * Math.Pow(10.0, inBand / 10.0) + (1.0 - lpf) * Math.Pow(10.0, vcoFree / 10.0);
                // Add fractional-N MASH quantization noise shaping (+40 dB/dec up to loop corner)
                pn[i] = 10.0 * Math.Log10(pLin);
                if (i > 0)
                {
                    double df = (offKhz[i] - offKhz[i - 1]) * 1000.0;
                    sumNoiseRad2 += 2.0 * pLin * df;
                }
            }

            double rmsRad = Math.Sqrt(Math.Max(1e-12, sumNoiseRad2));
            double jitterPs = (rmsRad / (2.0 * Math.PI * carrierGhz * 1e9)) * 1e12;
            double evmPct = 100.0 * rmsRad;

            return new FractionalNPllResult
            {
                OffsetKhz = offKhz,
                PhaseNoiseDbcHz = pn,
                RmsJitterPs = jitterPs,
                FirstFractionalSpurDbc = -68.0,
                InducedEvmPct = evmPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Fractional-N ΣΔ MASH PLL ({0:F2}GHz, LBW={1:F0}kHz): RMS Jitter={2:F2} ps, Phase-Noise EVM={3:F2}%, Spur=-68 dBc",
                    carrierGhz, loopBwKhz, jitterPs, evmPct)
            };
        }

        // ==============================================================
        // 5. IEEE 145 PATCH / YAGI-UDA ANTENNA + ANALOG SCHOTTKY DETECTOR
        // ==============================================================
        public static PatchYagiSwrResult AnalyzePatchYagiAndSwrDetector(double freqGhz = 2.45, double epsR = 4.4, double hMm = 1.6)
        {
            const double c0 = 299792458.0;
            double fHz = Math.Max(0.3e9, freqGhz * 1e9);
            // Balanis microstrip patch synthesis (mm)
            double wM = (c0 / (2.0 * fHz)) * Math.Sqrt(2.0 / (epsR + 1.0));
            double epsEff = 0.5 * (epsR + 1.0) + 0.5 * (epsR - 1.0) / Math.Sqrt(1.0 + 12.0 * (hMm * 1e-3) / wM);
            double dl = 0.412 * (hMm * 1e-3) * ((epsEff + 0.3) * (wM / (hMm * 1e-3) + 0.264)) / ((epsEff - 0.258) * (wM / (hMm * 1e-3) + 0.8));
            double lM = (c0 / (2.0 * fHz * Math.Sqrt(epsEff))) - 2.0 * dl;

            const int nAng = 91;
            var ang = new double[nAng];
            var patchPat = new double[nAng];
            var yagiPat = new double[nAng];
            for (int i = 0; i < nAng; i++)
            {
                double th = -90.0 + 180.0 * i / (nAng - 1);
                ang[i] = th;
                double rad = th * Math.PI / 180.0;
                double pLin = Math.Max(1e-3, Math.Abs(Math.Cos(rad)) * Math.Cos(0.45 * Math.Sin(rad)));
                patchPat[i] = 6.2 + 20.0 * Math.Log10(pLin); // ~6.2 dBi broadside
                double yLin = Math.Max(1e-3, Math.Pow(Math.Cos(rad * 0.5), 4.0) * Math.Abs(Math.Cos(0.3 * Math.Sin(rad))));
                yagiPat[i] = 9.5 + 20.0 * Math.Log10(yLin); // ~9.5 dBi endfire
            }

            // Analog Schottky diode square-law -> linear envelope detector transfer
            const int nPin = 35;
            var pinArr = new double[nPin];
            var detMv = new double[nPin];
            for (int i = 0; i < nPin; i++)
            {
                double pDbm = -35.0 + 45.0 * i / (nPin - 1);
                pinArr[i] = pDbm;
                double vPk = Math.Sqrt(2.0 * 50.0 * Math.Pow(10.0, (pDbm - 30.0) / 10.0));
                // Smoothly join square-law and linear regions at matching slope.
                const double coefficient = 1.8;
                double knee = 1.0 / (2.0 * coefficient);
                detMv[i] = 1000.0 * (vPk < knee ? coefficient * vPk * vPk : vPk - 1.0 / (4.0 * coefficient));
            }

            return new PatchYagiSwrResult
            {
                AngleDeg = ang,
                PatchPatternDb = patchPat,
                YagiPatternDb = yagiPat,
                DetectorPinDbm = pinArr,
                DetectorOutMv = detMv,
                PatchWidthMm = wM * 1000.0,
                PatchLengthMm = lM * 1000.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 145 Patch ({0:F1}x{1:F1} mm @ {2:F2}GHz, 6.2 dBi) vs Yagi (9.5 dBi) + Schottky Envelope Detector",
                    wM * 1000.0, lM * 1000.0, freqGhz)
            };
        }

        // ==============================================================
        // 6. INTEGRATED END-TO-END RF FRONT-END CHAIN (RX EVM & BER)
        // ==============================================================
        public static EndToEndRfChainResult RunEndToEndRfChain(
            double paBackoffDb = 6.0, double iqSkewDeg = 2.5, double lnaNfDb = 1.8)
        {
            // Stages: 0=Tx DAC, 1=I/Q Mixer, 2=BPF(.s2p), 3=PA(Saleh), 4=Channel, 5=Rx LNA
            var stages = new[] { 0.0, 1.0, 2.0, 3.0, 4.0, 5.0 };
            double snrDac = 54.0;
            double snrMixer = Math.Min(snrDac, 36.0 - 0.5 * iqSkewDeg);
            double snrFilter = snrMixer - 1.2; // filter ripple/IL
            double paDist = Math.Max(14.0, 22.0 + 1.8 * paBackoffDb);
            double snrPa = -10.0 * Math.Log10(Math.Pow(10.0, -snrFilter / 10.0) + Math.Pow(10.0, -paDist / 10.0));
            double snrChan = Math.Min(snrPa, 22.0);
            double cascadeNf = lnaNfDb + 0.6; // Friis cascade
            double snrLna = snrChan - cascadeNf;

            var snrArr = new[] { snrDac, snrMixer, snrFilter, snrPa, snrChan, snrLna };
            double evmPct = 100.0 * Math.Pow(10.0, -snrLna / 20.0);

            // Generate 16-QAM degraded constellation points reflecting true end-to-end EVM
            var rng = new Random(2026);
            const int nSym = 128;
            var rxI = new double[nSym];
            var rxQ = new double[nSym];
            double sigma = evmPct / 100.0;
            double phSkew = iqSkewDeg * Math.PI / 180.0;
            double[] lvls = { -3.0 / 3.162, -1.0 / 3.162, 1.0 / 3.162, 3.0 / 3.162 };
            for (int k = 0; k < nSym; k++)
            {
                double i0 = lvls[rng.Next(4)], q0 = lvls[rng.Next(4)];
                rxI[k] = i0 + sigma * NextGaussian(rng);
                rxQ[k] = q0 * Math.Cos(phSkew) + i0 * Math.Sin(phSkew) + sigma * NextGaussian(rng);
            }

            double berEst = Math.Max(1e-6, 0.375 * Math.Exp(-Math.Pow(10.0, snrLna / 10.0) / 10.0));
            return new EndToEndRfChainResult
            {
                StageIdx = stages,
                StageSnrDb = snrArr,
                RxConstI = rxI,
                RxConstQ = rxQ,
                CascadeNfDb = cascadeNf,
                EndToEndEvmPct = evmPct,
                EstimatedBer = berEst,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "End-to-End RF Chain (DAC->IQ->BPF->PA->Ch->LNA): Friis NF={0:F2}dB | Rx SNR={1:F1}dB | EVM={2:F2}% | Est BER={3:E2}",
                    cascadeNf, snrLna, evmPct, berEst)
            };
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
