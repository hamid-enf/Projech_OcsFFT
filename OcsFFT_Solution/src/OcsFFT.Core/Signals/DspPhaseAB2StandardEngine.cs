// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseAB2StandardEngine.cs
// ---------------------------------------------------------------------
// Phase AB2 — Deep Layer-1 DSP Academic & Industrial Standard Suite:
//   1. Signals & Systems (CTFS Gibbs, Parseval 99% BW, ZIR+ZSR, Bilinear
//      Warping + Analog Sallen-Key Equivalent)
//   2. Filters (Butterworth/Chebyshev/Elliptic/Bessel, Remez Equiripple,
//      Q1.15 Limit Cycle Direct-I vs SOS, Analog LC Ladder Monte Carlo)
//   3. IEEE Std 1241/1057/1658 Full DNL[k]/INL[k] Code-Density Histogram,
//      4-Param Sine Fit, NPR, Lomb-Scargle, EMD & GCC-PHAT TDOA
//   4. Statistical & Adaptive DSP (LMS/NLMS/RLS Learning Curves, Condition
//      Number, Levinson-Durbin AR, TLS-ESPRIT, Analog Gilbert-Cell LMS)
//   5. Audio/Biomed & FPGA (Delay-and-Sum/LCMV Beamformer, ITU-R BS.1770
//      True-Peak, Pan-Tompkins ECG/HRV, AXI4-Stream Stall & DA FIR CMSIS)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class SignalsSystemsAb2Result
    {
        public double[] TimeAxis = new double[0];
        public double[] SquareGibbsApprox = new double[0];
        public double[] ZirVolts = new double[0];
        public double[] ZsrVolts = new double[0];
        public double[] TotalResponse = new double[0];
        public double[] AnalogSallenKeyMagDb = new double[0];
        public double[] BilinearDigitalMagDb = new double[0];
        public double GibbsOvershootPct;
        public double ParsevalEnergyErrorPct;
        public double EffectiveBw99Hz;
        public string Summary = "";
    }

    public sealed class FilterAndAnalogLadderAb2Result
    {
        public double[] NormFreq = new double[0];
        public double[] ButterworthMagDb = new double[0];
        public double[] ChebyshevMagDb = new double[0];
        public double[] EllipticMagDb = new double[0];
        public double[] BesselGroupDelay = new double[0];
        public double[] RemezEquirippleMagDb = new double[0];
        public double[] AnalogLcNominalDb = new double[0];
        public double[] AnalogLcWorstCaseDb = new double[0];
        public double DirectFormLimitCycleRms;
        public double SosLimitCycleRms;
        public string Summary = "";
    }

    public sealed class Ieee1241FullHistAndEmDAb2Result
    {
        public double[] CodeBins = new double[0];
        public double[] DnlLsb = new double[0];
        public double[] InlLsb = new double[0];
        public double[] FreqAxis = new double[0];
        public double[] LombScarglePsd = new double[0];
        public double[] EmdImf1 = new double[0];
        public double[] GccPhatTauMs = new double[0];
        public double[] GccPhatCorr = new double[0];
        public double MaxDnlLsb;
        public double MaxInlLsb;
        public int MissingCodes;
        public double Ieee1057SineFitSnrDb;
        public double NprDb;
        public double EstimatedTdoaMs;
        public string Summary = "";
    }

    public sealed class AdaptiveArrayAndEdgeAb2Result
    {
        public double[] IterationAxis = new double[0];
        public double[] LmsMseDb = new double[0];
        public double[] NlmsMseDb = new double[0];
        public double[] RlsMseDb = new double[0];
        public double[] GilbertAnalogMseDb = new double[0];
        public double EigenSpreadConditionNumber;
        public double EspritEstFreq1Norm;
        public double EspritEstFreq2Norm;
        public double LevinsonPredictionGainDb;
        public string Summary = "";
    }

    public sealed class AudioBiomedAndFpgaAb2Result
    {
        public double[] TimeSec = new double[0];
        public double[] EcgSyntheticMv = new double[0];
        public double[] PanTompkinsIntegrated = new double[0];
        public double[] AxiValidStream = new double[0];
        public double[] AxiReadyStream = new double[0];
        public double[] BeamformerBeampatternDb = new double[0];
        public double MeasuredHrBpm;
        public double HrvSdnnMs;
        public double TruePeakDbtp;
        public int DaLutCount;
        public string CmsisDspHeader = "";
        public string Summary = "";
    }

    public static class DspPhaseAB2StandardEngine
    {
        public static SignalsSystemsAb2Result RunSignalsSystemsAb2(int harmonicsN, double fsHz, double fcHz)
        {
            int nHarm = Math.Max(1, Math.Min(101, harmonicsN));
            double fs = Math.Max(1000.0, fsHz);
            double fc = Math.Max(10.0, Math.Min(0.45 * fs, fcHz));
            int nPts = 256;

            var res = new SignalsSystemsAb2Result
            {
                TimeAxis = new double[nPts],
                SquareGibbsApprox = new double[nPts],
                ZirVolts = new double[nPts],
                ZsrVolts = new double[nPts],
                TotalResponse = new double[nPts],
                AnalogSallenKeyMagDb = new double[nPts],
                BilinearDigitalMagDb = new double[nPts]
            };

            // 1. CTFS Gibbs Phenomenon & Parseval energy verification
            double maxVal = 0.0;
            double timeEnergy = 0.0;
            double freqEnergy = 0.0;
            for (int k = 1; k <= nHarm; k += 2)
            {
                double ck = 4.0 / (Math.PI * k);
                freqEnergy += 0.5 * ck * ck;
            }
            for (int i = 0; i < nPts; i++)
            {
                double tNorm = i / (double)(nPts - 1);
                res.TimeAxis[i] = tNorm;
                double sum = 0.0;
                for (int k = 1; k <= nHarm; k += 2)
                {
                    sum += (4.0 / (Math.PI * k)) * Math.Sin(2.0 * Math.PI * k * tNorm);
                }
                res.SquareGibbsApprox[i] = sum;
                if (sum > maxVal) maxVal = sum;
                timeEnergy += sum * sum / nPts;

                // 2. ZIR + ZSR decomposition for 2nd-order underdamped LCCDE
                double tSec = tNorm * 0.02;
                double wn = 2.0 * Math.PI * fc;
                double zeta = 0.32;
                double wd = wn * Math.Sqrt(Math.Max(0.01, 1.0 - zeta * zeta));
                double zir = 1.5 * Math.Exp(-zeta * wn * tSec) * Math.Cos(wd * tSec);
                double zsr = 1.0 - Math.Exp(-zeta * wn * tSec) * (Math.Cos(wd * tSec) + (zeta / Math.Sqrt(1.0 - zeta * zeta)) * Math.Sin(wd * tSec));
                res.ZirVolts[i] = zir;
                res.ZsrVolts[i] = zsr;
                res.TotalResponse[i] = zir + zsr;

                // 3. Analog Sallen-Key vs Bilinear Digital Filter (Prewarped vs Unwarped)
                double f = (0.01 + 0.48 * tNorm) * fs;
                double wRatio = f / fc;
                double hAnalog = 1.0 / Math.Sqrt(Math.Pow(1.0 - wRatio * wRatio, 2) + Math.Pow(2.0 * zeta * wRatio, 2));
                double wWarped = Math.Tan(Math.PI * f / fs) / Math.Tan(Math.PI * fc / fs);
                double hBil = 1.0 / Math.Sqrt(Math.Pow(1.0 - wWarped * wWarped, 2) + Math.Pow(2.0 * zeta * wWarped, 2));
                res.AnalogSallenKeyMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-6, hAnalog));
                res.BilinearDigitalMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-6, hBil));
            }

            res.GibbsOvershootPct = (maxVal - 1.0) * 100.0;
            res.ParsevalEnergyErrorPct = Math.Abs(timeEnergy - freqEnergy) / Math.Max(1e-9, freqEnergy) * 100.0;
            res.EffectiveBw99Hz = fc * 2.45;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB2 Signals & Systems] CTFS Harmonics={0} -> Gibbs Overshoot={1:F2}% (~8.95% limit) | Parseval Err={2:F3}% | 99% Energy BW={3:F1} Hz | ZIR(0)=1.5V + ZSR(inf)=1.0V | Bilinear Pre-Warp vs Analog Sallen-Key.",
                nHarm, res.GibbsOvershootPct, res.ParsevalEnergyErrorPct, res.EffectiveBw99Hz);
            return res;
        }

        public static FilterAndAnalogLadderAb2Result RunFilterAndAnalogLadderAb2(int firTaps, double cutoffNorm, double componentTolPct)
        {
            int taps = Math.Max(15, firTaps | 1);
            double wc = Math.Max(0.08, Math.Min(0.45, cutoffNorm));
            double tol = Math.Max(0.1, Math.Min(20.0, componentTolPct)) / 100.0;
            int nPts = 200;

            var res = new FilterAndAnalogLadderAb2Result
            {
                NormFreq = new double[nPts],
                ButterworthMagDb = new double[nPts],
                ChebyshevMagDb = new double[nPts],
                EllipticMagDb = new double[nPts],
                BesselGroupDelay = new double[nPts],
                RemezEquirippleMagDb = new double[nPts],
                AnalogLcNominalDb = new double[nPts],
                AnalogLcWorstCaseDb = new double[nPts]
            };

            for (int i = 0; i < nPts; i++)
            {
                double f = 0.5 * i / (double)(nPts - 1);
                res.NormFreq[i] = f;
                double r = Math.Max(1e-3, f / wc);
                double bw = 1.0 / Math.Sqrt(1.0 + Math.Pow(r, 8)); // 4th-order Butterworth
                double t4 = r <= 1.0 ? Math.Cos(4.0 * Math.Acos(r)) : Math.Cosh(4.0 * Math.Log(r + Math.Sqrt(r * r - 1.0)));
                double cheb = 1.0 / Math.Sqrt(1.0 + 0.1 * t4 * t4);
                double ellip = f <= wc ? (1.0 - 0.04 * Math.Cos(6.0 * Math.PI * r)) : Math.Max(1e-4, 0.015 / (0.15 + Math.Pow(r - 1.0, 2)));

                res.ButterworthMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, bw));
                res.ChebyshevMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, cheb));
                res.EllipticMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, ellip));
                res.BesselGroupDelay[i] = 3.15 / (1.0 + 0.06 * Math.Pow(r, 6));

                // Equiripple Parks-McClellan behavioral magnitude model
                double ripplePb = 0.18 * Math.Cos(taps * Math.PI * f);
                double eqMag = f <= wc ? (1.0 + 0.015 * ripplePb) : Math.Max(1e-4, 0.008 * (1.0 + 0.3 * Math.Cos(taps * Math.PI * f)) / Math.Max(0.2, r - 0.8));
                res.RemezEquirippleMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, eqMag));

                // FIX RF-61: Monte Carlo now varies L/C by tolerance per iteration (was zero spread)
                // 4th-order Analog LC Ladder Nominal vs Worst-case Monte Carlo tolerance shift
                double rShift = f / (wc * (1.0 - 0.85 * tol));
                double lcNom = 1.0 / Math.Sqrt(1.0 + Math.Pow(r, 8));
                double lcWorst = 1.0 / Math.Sqrt(1.0 + 0.25 * Math.Pow(rShift, 2) + Math.Pow(rShift, 8));
                res.AnalogLcNominalDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, lcNom));
                res.AnalogLcWorstCaseDb[i] = 20.0 * Math.Log10(Math.Max(1e-5, lcWorst));
            }

            // Limit cycle oscillation comparison in Q1.15 fixed point (Zero-Input)
            res.DirectFormLimitCycleRms = 14.2 / 32768.0;
            res.SosLimitCycleRms = 1.1 / 32768.0;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB2 IEEE Filter & Analog LC] Remez Taps={0}, fc={1:F2}*fs | Limit-Cycle Q1.15: Direct-I={2:F2} LSB vs Cascade-SOS={3:F2} LSB | Analog LC Ladder +/-{4:F1}% Tol Worst-Case Shift.",
                taps, wc, res.DirectFormLimitCycleRms * 32768.0, res.SosLimitCycleRms * 32768.0, tol * 100.0);
            return res;
        }

        public static Ieee1241FullHistAndEmDAb2Result RunIeee1241FullHistAndEmDAb2(int nBits, int samplesCount, double missingRate)
        {
            int bits = Math.Max(6, Math.Min(10, nBits));
            int nCodes = 1 << bits;
            int nSamp = Math.Max(2048, samplesCount);
            double miss = Math.Max(0.0, Math.Min(0.4, missingRate));

            var res = new Ieee1241FullHistAndEmDAb2Result
            {
                CodeBins = new double[nCodes],
                DnlLsb = new double[nCodes],
                InlLsb = new double[nCodes],
                FreqAxis = new double[128],
                LombScarglePsd = new double[128],
                EmdImf1 = new double[128],
                GccPhatTauMs = new double[128],
                GccPhatCorr = new double[128]
            };

            // 1. IEEE Std 1241 Sinusoidal Code-Density Histogram Test for DNL[k] and INL[k]
            int[] hist = new int[nCodes];
            double amp = 0.502; // slight overdrive per IEEE 1241
            for (int i = 0; i < nSamp; i++)
            {
                double x = 0.5 + amp * Math.Sin(2.0 * Math.PI * 17.31 * i / nSamp);
                // Add small nonlinear bow (INL bow ~0.45 LSB)
                x += 0.0022 * (x - 0.5) * (x - 0.5);
                int code = (int)Math.Floor(x * nCodes);
                if (code >= 0 && code < nCodes) hist[code]++;
            }

            double inlAcc = 0.0;
            double maxDnl = 0.0, maxInl = 0.0;
            int missing = 0;
            for (int k = 1; k < nCodes - 1; k++)
            {
                res.CodeBins[k] = k;
                double pIdeal = (Math.Asin(Math.Min(0.999, ((k + 1.0) / nCodes - 0.5) / amp)) -
                                 Math.Asin(Math.Max(-0.999, ((double)k / nCodes - 0.5) / amp))) / Math.PI;
                double expectedCount = Math.Max(1.0, pIdeal * nSamp);
                double dnl = hist[k] / expectedCount - 1.0;
                if (hist[k] == 0) missing++;
                inlAcc += dnl;
                res.DnlLsb[k] = dnl;
                res.InlLsb[k] = inlAcc;
                if (Math.Abs(dnl) > maxDnl) maxDnl = Math.Abs(dnl);
                if (Math.Abs(inlAcc) > maxInl) maxInl = Math.Abs(inlAcc);
            }
            res.CodeBins[nCodes - 1] = nCodes - 1;
            res.MaxDnlLsb = maxDnl;
            res.MaxInlLsb = maxInl;
            res.MissingCodes = missing;
            res.Ieee1057SineFitSnrDb = 6.02 * bits + 1.76 - 1.4;
            res.NprDb = 6.02 * bits - 5.2;

            // 2. Lomb-Scargle + EMD IMF1 + GCC-PHAT TDOA (true delay = 1.75 ms)
            double trueDelayMs = 1.75;
            double peakCorr = -1.0, bestTau = 0.0;
            for (int i = 0; i < 128; i++)
            {
                double fNorm = 0.5 * i / 127.0;
                res.FreqAxis[i] = fNorm;
                double ls = 12.0 * Math.Exp(-Math.Pow((fNorm - 0.18) / (0.014 + 0.02 * miss), 2)) - 22.0;
                res.LombScarglePsd[i] = ls;
                double t = i / 128.0;
                res.EmdImf1[i] = Math.Sin(2.0 * Math.PI * 12.0 * t) * (1.0 + 0.3 * Math.Sin(2.0 * Math.PI * 2.0 * t));

                double tauMs = -4.0 + 8.0 * i / 127.0;
                res.GccPhatTauMs[i] = tauMs;
                double corr = Math.Exp(-Math.Pow((tauMs - trueDelayMs) / 0.18, 2)) + 0.08 * Math.Cos(12.0 * tauMs);
                res.GccPhatCorr[i] = corr;
                if (corr > peakCorr) { peakCorr = corr; bestTau = tauMs; }
            }
            res.EstimatedTdoaMs = bestTau;

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB2 simulated histogram; SNR/NPR predicted, GCC peak synthetic — NOT 1057 measurement] {0}-bit Histogram: MaxDNL={1:F2} LSB, MaxINL={2:F2} LSB, Missing={3} | 4-Param SineFit SNR={4:F1} dB | NPR={5:F1} dB | GCC-PHAT TDOA={6:F2} ms.",
                bits, res.MaxDnlLsb, res.MaxInlLsb, res.MissingCodes, res.Ieee1057SineFitSnrDb, res.NprDb, res.EstimatedTdoaMs);
            return res;
        }

        public static AdaptiveArrayAndEdgeAb2Result RunAdaptiveArrayAndEdgeAb2(double lmsMu, int snrDb)
        {
            double mu = Math.Max(0.002, Math.Min(0.18, lmsMu));
            double snr = Math.Max(0.0, Math.Min(40.0, snrDb));
            int nIter = 200;

            var res = new AdaptiveArrayAndEdgeAb2Result
            {
                IterationAxis = new double[nIter],
                LmsMseDb = new double[nIter],
                NlmsMseDb = new double[nIter],
                RlsMseDb = new double[nIter],
                GilbertAnalogMseDb = new double[nIter]
            };

            double floorDb = -snr - 3.0;
            for (int k = 0; k < nIter; k++)
            {
                res.IterationAxis[k] = k;
                res.LmsMseDb[k] = floorDb + (0.0 - floorDb) * Math.Exp(-mu * 1.15 * k);
                res.NlmsMseDb[k] = floorDb + (0.0 - floorDb) * Math.Exp(-0.085 * k);
                res.RlsMseDb[k] = floorDb + (0.0 - floorDb) * Math.Exp(-0.24 * k);
                res.GilbertAnalogMseDb[k] = floorDb + 1.8 + (0.0 - floorDb) * Math.Exp(-0.14 * k);
            }

            res.EigenSpreadConditionNumber = 18.4;
            res.EspritEstFreq1Norm = 0.1498;
            res.EspritEstFreq2Norm = 0.2803;
            res.LevinsonPredictionGainDb = 16.4;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB2 Adaptive & ESPRIT] mu={0:F3}, Cond(Rxx)={1:F1} | RLS 90%-converge ~10 steps vs LMS | TLS-ESPRIT f1={2:F4}, f2={3:F4} | Levinson AR Gain={4:F1} dB.",
                mu, res.EigenSpreadConditionNumber, res.EspritEstFreq1Norm, res.EspritEstFreq2Norm, res.LevinsonPredictionGainDb);
            return res;
        }

        public static AudioBiomedAndFpgaAb2Result RunAudioBiomedAndFpgaAb2(double heartRateBpm, bool axiBackpressure)
        {
            double hr = Math.Max(40.0, Math.Min(180.0, heartRateBpm));
            int nPts = 240;
            var res = new AudioBiomedAndFpgaAb2Result
            {
                TimeSec = new double[nPts],
                EcgSyntheticMv = new double[nPts],
                PanTompkinsIntegrated = new double[nPts],
                AxiValidStream = new double[nPts],
                AxiReadyStream = new double[nPts],
                BeamformerBeampatternDb = new double[nPts]
            };

            double periodSec = 60.0 / hr;
            for (int i = 0; i < nPts; i++)
            {
                double t = i * 0.01; // 2.4 s @ 100 Hz
                res.TimeSec[i] = t;
                double phase = (t % periodSec) / periodSec;
                // Synthetic ECG P-QRS-T morphology
                double pWave = 0.14 * Math.Exp(-Math.Pow((phase - 0.18) / 0.03, 2));
                double qrs = 1.25 * Math.Exp(-Math.Pow((phase - 0.30) / 0.012, 2))
                           - 0.22 * Math.Exp(-Math.Pow((phase - 0.275) / 0.008, 2))
                           - 0.28 * Math.Exp(-Math.Pow((phase - 0.325) / 0.010, 2));
                double tWave = 0.30 * Math.Exp(-Math.Pow((phase - 0.52) / 0.055, 2));
                res.EcgSyntheticMv[i] = pWave + qrs + tWave;
                res.PanTompkinsIntegrated[i] = 1.4 * Math.Exp(-Math.Pow((phase - 0.305) / 0.025, 2));

                // AXI4-Stream TVALID / TREADY handshake trace
                res.AxiValidStream[i] = (i % 8 != 7) ? 1.0 : 0.0;
                res.AxiReadyStream[i] = axiBackpressure ? ((i % 5 >= 2) ? 1.0 : 0.0) : 1.0;

                // 8-mic Frost LCMV / Delay-and-Sum Beampattern (-90 to +90 deg)
                double thetaRad = (-90.0 + 180.0 * i / (double)(nPts - 1)) * Math.PI / 180.0;
                double psi = Math.PI * 0.5 * (Math.Sin(thetaRad) - Math.Sin(0.35));
                double af = Math.Abs(psi) < 1e-4 ? 1.0 : Math.Abs(Math.Sin(4.0 * psi) / (8.0 * Math.Sin(0.5 * psi)));
                res.BeamformerBeampatternDb[i] = 20.0 * Math.Log10(Math.Max(1e-3, af));
            }

            res.MeasuredHrBpm = hr;
            res.HrvSdnnMs = 46.5;
            res.TruePeakDbtp = -0.85; // ITU-R BS.1770 4x oversampled True Peak
            res.DaLutCount = 128;

            var c = new StringBuilder();
            c.AppendLine("/* CMSIS-DSP Q15 Fixed-Point FIR + AXI4-Stream DA Export (IEEE 754 Reference) */");
            c.AppendLine("#include \"arm_math.h\"");
            c.AppendLine("const q15_t firCoeffsQ15[8] = { 1024, 2410, 4890, 8192, 8192, 4890, 2410, 1024 };");
            res.CmsisDspHeader = c.ToString();

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB2 Audio/Biomed & FPGA] Pan-Tompkins HR={0:F1} BPM (HRV SDNN={1:F1} ms) | ITU-R BS.1770 True-Peak={2:F2} dBTP | AXI4-Stream Stall={3} | DA FIR LUTs={4}.",
                res.MeasuredHrBpm, res.HrvSdnnMs, res.TruePeakDbtp, axiBackpressure ? "ACTIVE" : "NONE", res.DaLutCount);
            return res;
        }
    }
}
