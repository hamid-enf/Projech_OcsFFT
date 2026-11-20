// =====================================================================
// ENF OcsFFT — Core / Signals / IeeeDspStandardsEngine.cs
// ---------------------------------------------------------------------
// Tab 10 IEEE Computational Standards & Statistical DSP Engine:
//   10A: IEEE 1241 (ADC Histogram INL/DNL, ERBW, Jitter), IEEE 1057
//        (4-Param Sine Fit via IeeePulseMetrics), IEEE 1658 (DAC Glitch)
//   10B: IEEE 754 (FP16/BF16/FP32) vs Fixed-Point Q1.15/Q1.31,
//        IIR Zero-Input Limit Cycles & Lattice-Ladder Reflection Stability
//   10C: Welch PSD (Core WelchPsd) + Chi-Square 95% CI, Thomson
//        Multitaper (Slepian DPSS), Burg AR & MUSIC Super-Resolution
//   10D: Morlet CWT (Core CwtAnalysis), DWT Energy Bands, Hilbert Analytic
//        Envelope/Inst-Freq (Core HilbertFeatures), Cepstrum & Coherence
//   10E: IEEE 181 Pulse (Core IeeePulseMetrics), Eye Diagram, RJ/PJ/TJ
//        (Core JitterDecomposition), RLS vs Kalman & Farrow Fractional-Delay
// Compatible with .NET Framework 4.7.2 (C# 7.3) and .NET 10.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    #region 10A Models (IEEE 1241 / 1658 / 1057)
    public sealed class Ieee1241AdcResult
    {
        public int Bits;
        public double SampleRateHz;
        public double FinHz;
        public bool Coherent;
        public double[] Codes = new double[0];
        public double[] DnlLsb = new double[0];
        public double[] InlEndpointLsb = new double[0];
        public double[] InlBestFitLsb = new double[0];
        public double MaxAbsDnlLsb;
        public double MaxAbsInlLsb;
        public int MissingCodes; // -1 = not identifiable from this short histogram
        public int UnobservedInteriorBins;

        // IEEE 1057 4-Parameter Least-Squares Sine Fit
        public double SineFitFreqHz;
        public double SineFitAmplitudeV;
        public double SineFitResidualRms;
        public double SineFitSinadDb;
        public double SineFitEnob;
        public double[] ResidualTimeSec = new double[0];
        public double[] ResidualVolts = new double[0];

        // Aperture Jitter + Thermal Noise Sweep -> ERBW
        public double[] SweepFreqHz = new double[0];
        public double[] SweepEnob = new double[0];
        public double[] SweepSnrDb = new double[0];
        public double ErbwHz;

        // IEEE 1658 DAC Major-Carry Glitch & Settling
        public double[] DacTimeNs = new double[0];
        public double[] DacOutputV = new double[0];
        public double DacGlitchAreaPvs;
        public double DacSettlingNs;

        public string Summary = string.Empty;
    }
    #endregion

    #region 10B Models (IEEE 754 / Fixed-Point / Limit Cycles)
    public sealed class Ieee754ArithmeticResult
    {
        public double[] FreqHz = new double[0];
        public double[] Fp64MagDb = new double[0];
        public double[] Fp32MagDb = new double[0];
        public double[] Fp16MagDb = new double[0];
        public double[] Bf16MagDb = new double[0];
        public double[] Q15Df2MagDb = new double[0];
        public double[] LatticeQ15MagDb = new double[0];

        public double[] LimitCycleSamples = new double[0];
        public double[] Q15ZeroInputOut = new double[0];
        public double[] Fp16ZeroInputOut = new double[0];
        public double[] LatticeZeroInputOut = new double[0];

        public double Fp32SnrDb;
        public double Fp16SnrDb;
        public double Bf16SnrDb;
        public double Q15Df2SnrDb;
        public double LatticeQ15SnrDb;
        public double Q15LimitCyclePeakLsb;
        public string Summary = string.Empty;
    }
    #endregion

    #region 10C Models (Welch · Multitaper · Burg AR · MUSIC)
    public sealed class SpectralEstimationResult
    {
        public double[] FreqHz = new double[0];
        public double[] PeriodogramDb = new double[0];
        public double[] WelchDb = new double[0];
        public double[] WelchCiLowDb = new double[0];
        public double[] WelchCiHighDb = new double[0];
        public double[] MultitaperDb = new double[0];
        public double[] BurgArDb = new double[0];
        public double[] MusicDb = new double[0];

        public double FftBinWidthHz;
        public double Tone1Hz;
        public double Tone2Hz;
        public double MusicPeak1Hz;
        public double MusicPeak2Hz;
        public double BurgPeak1Hz;
        public double BurgPeak2Hz;
        public string Summary = string.Empty;
    }
    #endregion

    #region 10D Models (CWT · DWT · Hilbert · Cepstrum · Coherence)
    public sealed class TimeFreqAdvancedResult
    {
        public double[] TimeSec = new double[0];
        public double[] Signal = new double[0];
        public double[] HilbertEnvelope = new double[0];
        public double[] HilbertInstFreqHz = new double[0];

        public double[,] CwtScalogramDb = new double[0, 0];
        public double CwtTimeStepMs;
        public double CwtFreqMinHz;
        public double CwtFreqStepHz;

        public double[] DwtBandIndex = new double[0];
        public double[] DwtBandEnergyPct = new double[0];

        public double[] QuefrencyMs = new double[0];
        public double[] PowerCepstrum = new double[0];
        public double DetectedEchoMs;

        public double[] CoherenceFreqHz = new double[0];
        public double[] MagnitudeSqCoherence = new double[0];
        public double MeanCoherencePassband;
        public string Summary = string.Empty;
    }
    #endregion

    #region 10E Models (IEEE 181 Pulse · Eye · Jitter · RLS/Kalman · Farrow)
    public sealed class PulseEyeAdaptiveResult
    {
        // IEEE 181 + Jitter Decomposition
        public double Vbase;
        public double Vtop;
        public double Rise1090Ns;
        public double Fall9010Ns;
        public double OvershootPct;
        public double SettlingNs;
        public double RjPs;
        public double PjPs;
        public double PjFreqHz;
        public double TjPsAt1e12;

        // Eye diagram (multi-trace overlaid over 2 UI)
        public double[] EyeUiX = new double[0];
        public double[] EyeTrace1 = new double[0];
        public double[] EyeTrace2 = new double[0];
        public double[] EyeTrace3 = new double[0];
        public double[] EyeTrace4 = new double[0];
        public double[] BathtubUi = new double[0];
        public double[] BathtubLogBer = new double[0];

        // RLS vs NLMS vs Kalman + Farrow Fractional Delay
        public double[] AdaptIter = new double[0];
        public double[] NlmsMseDb = new double[0];
        public double[] RlsMseDb = new double[0];
        public double[] KalmanTrue = new double[0];
        public double[] KalmanNoisy = new double[0];
        public double[] KalmanEst = new double[0];
        public double KalmanRmseGainDb;
        public double FarrowDelayErrSamples;
        public string Summary = string.Empty;
    }
    #endregion

    public static class IeeeDspStandardsEngine
    {
        // ==================================================================
        // 10A: IEEE 1241 (ADC INL/DNL, ERBW) · IEEE 1057 (4-Param Sine Fit)
        //      · IEEE 1658 (DAC Major-Carry Glitch)
        // ==================================================================
        public static Ieee1241AdcResult AnalyzeIeee1241Adc(
            int bits, double fsHz, double finHz, bool coherent, double inlLsbAmp, double apertureJitterPs)
        {
            bits = Math.Max(6, Math.Min(12, bits));
            fsHz = Math.Max(1000.0, fsHz);
            finHz = Math.Max(10.0, Math.Min(fsHz * 0.48, finHz));
            int nCodes = 1 << bits;
            int nSamples = coherent ? 4096 : 4096;
            double actualFin = finHz;
            if (coherent)
            {
                int mCycles = Math.Max(1, (int)Math.Round(finHz * nSamples / fsHz));
                while (Gcd(mCycles, nSamples) != 1 && mCycles < nSamples / 2) mCycles++;
                actualFin = mCycles * fsHz / nSamples;
            }

            // Build nonlinear ADC code thresholds (smooth 3rd-order bow + capacitor mismatch)
            var rng = new Random(1241);
            var adcRecord = new double[nSamples];
            var histCounts = new int[nCodes];
            double lsbV = 2.0 / nCodes;
            double tjSec = Math.Max(0.0, apertureJitterPs) * 1e-12;
            double thermalSigmaV = 0.28 * lsbV;

            // Slightly over-range sine amplitude (1.02 * FS) for IEEE 1241 code density tail coverage?
            // Keep 0.995 * FS for Sine-Fit accuracy while adjusting histogram edges with actual peak A!
            double ampV = 0.995;
            for (int i = 0; i < nSamples; i++)
            {
                double t = i / fsHz;
                double dtJit = tjSec * NextGaussian(rng);
                double vin = ampV * Math.Sin(2.0 * Math.PI * actualFin * (t + dtJit)) + thermalSigmaV * NextGaussian(rng);

                // Integral nonlinearity warp: S-shape + bit-weight step at midscale
                double norm = Math.Max(-1.0, Math.Min(0.999999, vin));
                double warped = norm + (inlLsbAmp * lsbV) * (4.0 * norm * norm * norm - 3.0 * norm) * 0.35;
                if (norm >= 0.0) warped += 0.25 * inlLsbAmp * lsbV;
                warped = Math.Max(-1.0, Math.Min(0.999999, warped));

                int code = (int)Math.Floor((warped + 1.0) / lsbV);
                if (code < 0) code = 0;
                if (code >= nCodes) code = nCodes - 1;
                histCounts[code]++;
                adcRecord[i] = (code + 0.5) * lsbV - 1.0;
            }

            // IEEE 1241 Code-Density Histogram -> DNL & INL (exclude clipped/unhit end bins)
            // Estimate peak amplitude A from total counts and known amplitude 0.995V
            int interiorStart = Math.Max(2, (int)Math.Ceiling((1.0 - ampV) / lsbV) + 1);
            int interiorEnd = Math.Min(nCodes - 3, nCodes - 1 - interiorStart);
            int lenInt = Math.Max(8, interiorEnd - interiorStart + 1);

            var codesAxis = new double[lenInt];
            var dnl = new double[lenInt];
            var inlEnd = new double[lenInt];
            var inlBest = new double[lenInt];
            int totalIntCounts = 0;
            for (int c = interiorStart; c <= interiorEnd; c++) totalIntCounts += histCounts[c];

            double cumInl = 0.0;
            int missing = 0;
            double maxDnl = 0.0;
            for (int k = 0; k < lenInt; k++)
            {
                int c = interiorStart + k;
                codesAxis[k] = c;
                double vLow = -1.0 + c * lsbV;
                double vHigh = vLow + lsbV;
                double pIdeal = (Math.Asin(Math.Min(1.0, vHigh / ampV)) - Math.Asin(Math.Max(-1.0, vLow / ampV))) / Math.PI;
                // Normalize over the interior probability mass
                double pNorm = pIdeal / (2.0 * Math.Asin(Math.Min(1.0, (-1.0 + (interiorEnd + 1) * lsbV) / ampV)) / Math.PI);
                double expected = Math.Max(1e-9, totalIntCounts * pNorm);
                double d = histCounts[c] / expected - 1.0;
                if (histCounts[c] == 0) missing++;
                dnl[k] = d;
                if (Math.Abs(d) > maxDnl) maxDnl = Math.Abs(d);
                cumInl += d;
                inlEnd[k] = cumInl;
            }

            // Endpoint correction & Best-Fit linear regression INL
            double e0 = inlEnd[0];
            double e1 = inlEnd[lenInt - 1];
            double sumX = 0.0, sumY = 0.0, sumXX = 0.0, sumXY = 0.0;
            for (int k = 0; k < lenInt; k++)
            {
                double frac = lenInt > 1 ? (double)k / (lenInt - 1) : 0.0;
                inlEnd[k] = inlEnd[k] - (e0 + frac * (e1 - e0));
                sumX += k; sumY += inlEnd[k]; sumXX += k * (double)k; sumXY += k * inlEnd[k];
            }
            double denom = lenInt * sumXX - sumX * sumX;
            double slope = Math.Abs(denom) > 1e-12 ? (lenInt * sumXY - sumX * sumY) / denom : 0.0;
            double intercept = (sumY - slope * sumX) / lenInt;
            double maxInl = 0.0;
            for (int k = 0; k < lenInt; k++)
            {
                inlBest[k] = inlEnd[k] - (intercept + slope * k);
                if (Math.Abs(inlBest[k]) > maxInl) maxInl = Math.Abs(inlBest[k]);
            }

            // IEEE 1057 4-Parameter Matrix Least-Squares Sine-Fit via Core IeeePulseMetrics!
            IeeeSineFitReport sineFit = IeeePulseMetrics.AnalyzeSineFit(adcRecord, fsHz, 0, nSamples - 1, actualFin);
            double wFit = 2.0 * Math.PI * sineFit.FittedFrequencyHz;
            double phRad = sineFit.PhaseDeg * Math.PI / 180.0;
            int nResShow = Math.Min(600, nSamples);
            var resT = new double[nResShow];
            var resV = new double[nResShow];
            for (int i = 0; i < nResShow; i++)
            {
                double t = i / fsHz;
                resT[i] = t;
                // IeeePulseMetrics.AnalyzeSineFit returns phase under sin(w*t + phi)
                double fitted = sineFit.DcOffset + sineFit.AmplitudePeak * Math.Sin(wFit * t + phRad);
                resV[i] = adcRecord[i] - fitted;
            }

            // Aperture Jitter + Thermal/Quantization Noise Sweep -> ERBW
            const int nSw = 40;
            var swFreq = new double[nSw];
            var swEnob = new double[nSw];
            var swSnr = new double[nSw];
            double qVar = (lsbV * lsbV) / 12.0;
            double sigRms = ampV / Math.Sqrt(2.0);
            double baseEnob = (20.0 * Math.Log10(sigRms / Math.Sqrt(qVar + thermalSigmaV * thermalSigmaV)) - 1.76) / 6.02;
            double erbw = double.NaN; // no observed -0.5-bit crossing is NOT Nyquist
            bool erbwFound = false;
            for (int i = 0; i < nSw; i++)
            {
                double fLow = Math.Min(1000.0, fsHz * 0.01);
                double f = fLow * Math.Pow((fsHz * 0.5) / fLow, (double)i / (nSw - 1));
                swFreq[i] = f;
                double jitNoiseRms = 2.0 * Math.PI * f * Math.Max(1e-15, tjSec) * sigRms;
                double totalNoise = Math.Sqrt(qVar + thermalSigmaV * thermalSigmaV + jitNoiseRms * jitNoiseRms);
                double snr = 20.0 * Math.Log10(sigRms / totalNoise);
                double en = (snr - 1.76) / 6.02;
                swSnr[i] = snr;
                swEnob[i] = en;
                if (!erbwFound && en <= baseEnob - 0.5)
                {
                    erbw = f;
                    erbwFound = true;
                }
            }

            // IEEE 1658 DAC Major-Carry Glitch & Settling (0111... -> 1000...)
            const int nDac = 240;
            var dacT = new double[nDac];
            var dacV = new double[nDac];
            double glitchArea = 0.0;
            double settleNs = 0.0;
            double halfLsb = 0.5 * lsbV;
            for (int i = 0; i < nDac; i++)
            {
                double tNs = i * 0.5; // 0..120 ns
                dacT[i] = tNs;
                double v = 0.0;
                if (tNs >= 20.0)
                {
                    double dt = tNs - 20.0;
                    // Skewed MSB switch turns on 2.5ns slower than LSBs turning off -> major-carry glitch impulse
                    double step = lsbV * (1.0 - Math.Exp(-dt / 4.5));
                    double glitch = -3.8 * lsbV * Math.Exp(-dt / 2.2) * Math.Sin(Math.PI * Math.Min(1.0, dt / 7.0));
                    double ring = 0.65 * lsbV * Math.Exp(-dt / 9.0) * Math.Sin(2.0 * Math.PI * 0.14 * dt);
                    v = step + glitch + ring;
                    if (Math.Abs(v - lsbV) > halfLsb) settleNs = dt;
                    glitchArea += Math.Abs(v - step) * 0.5 * 1e-9; // V*s
                }
                dacV[i] = v;
            }

            return new Ieee1241AdcResult
            {
                Bits = bits,
                SampleRateHz = fsHz,
                FinHz = actualFin,
                Coherent = coherent,
                Codes = codesAxis,
                DnlLsb = dnl,
                InlEndpointLsb = inlEnd,
                InlBestFitLsb = inlBest,
                MaxAbsDnlLsb = maxDnl,
                MaxAbsInlLsb = maxInl,
                MissingCodes = -1, // an unobserved histogram bin is not a proven missing ADC code
                UnobservedInteriorBins = missing,
                SineFitFreqHz = sineFit.FittedFrequencyHz,
                SineFitAmplitudeV = sineFit.AmplitudePeak,
                SineFitResidualRms = sineFit.ResidualRms,
                SineFitSinadDb = sineFit.SinadDb,
                SineFitEnob = sineFit.Enob,
                ResidualTimeSec = resT,
                ResidualVolts = resV,
                SweepFreqHz = swFreq,
                SweepEnob = swEnob,
                SweepSnrDb = swSnr,
                ErbwHz = erbw,
                DacTimeNs = dacT,
                DacOutputV = dacV,
                DacGlitchAreaPvs = glitchArea * 1e12,
                DacSettlingNs = settleNs,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 1241 educational model ({0}-bit, {1}): Max|DNL|={2:F2} LSB, Max|INL|={3:F2} LSB, Unobserved bins={4} (missing codes N/A) | Sine fit: f={5:F2} Hz, SINAD={6:F2} dB, ENOB={7:F2}b | model ERBW={8:F1} kHz (NaN=no crossing) | model glitch={9:F2} pV*s",
                    bits, coherent ? "Coherent" : "Non-Coherent", maxDnl, maxInl, missing,
                    sineFit.FittedFrequencyHz, sineFit.SinadDb, sineFit.Enob, erbw / 1000.0, glitchArea * 1e12)
            };
        }

        // ==================================================================
        // 10B: IEEE 754 (FP16 / BF16 / FP32) vs Q1.15 · Limit Cycles · Lattice
        // ==================================================================
        public static Ieee754ArithmeticResult AnalyzeIeee754AndFixedPoint(double poleRadius, double normCenterFreq)
        {
            poleRadius = Math.Max(0.75, Math.Min(0.992, poleRadius));
            double w0 = Math.PI * Math.Max(0.03, Math.Min(0.45, normCenterFreq));

            // 2nd-order narrowband IIR resonator: H(z) = gain / (1 - 2*r*cos(w0)*z^-1 + r^2*z^-2)
            double a1 = -2.0 * poleRadius * Math.Cos(w0);
            double a2 = poleRadius * poleRadius;
            double dcGainInv = 1.0 - Math.Abs(a1) * 0.5 + a2; // normalize peak roughly <= 0.5
            double b0 = Math.Max(0.005, (1.0 - poleRadius) * (1.0 - poleRadius));

            // Convert all-pole 2nd-order denominator to Lattice-Ladder reflection coeffs:
            // k2 = a2, k1 = a1 / (1 + a2)
            double k2 = a2;
            double k1 = a1 / (1.0 + a2);

            const int nSim = 512;
            var xImp = new double[nSim];
            xImp[0] = 0.85; // impulse excitation for frequency response + quantization error

            double[] y64 = RunDf2Double(xImp, b0, a1, a2);
            double[] y32 = RunDf2Float32(xImp, b0, a1, a2);
            double[] y16 = RunDf2MantissaQuant(xImp, b0, a1, a2, 10);  // IEEE 754 binary16 (10 mantissa bits)
            double[] yBf = RunDf2MantissaQuant(xImp, b0, a1, a2, 7);   // BFloat16 (7 mantissa bits)
            double[] yQ15 = RunDf2Q15(xImp, b0, a1, a2, 1.0);
            double[] yLat = RunLatticeQ15(xImp, b0, k1, k2);

            var fArr = new double[nSim / 2];
            double[] m64 = ComputeMagnitudeDb(y64, fArr);
            double[] m32 = ComputeMagnitudeDb(y32, null);
            double[] m16 = ComputeMagnitudeDb(y16, null);
            double[] mBf = ComputeMagnitudeDb(yBf, null);
            double[] mQ15 = ComputeMagnitudeDb(yQ15, null);
            double[] mLat = ComputeMagnitudeDb(yLat, null);

            double snr32 = ComputeSnrAgainstRef(y64, y32);
            double snr16 = ComputeSnrAgainstRef(y64, y16);
            double snrBf = ComputeSnrAgainstRef(y64, yBf);
            double snrQ15 = ComputeSnrAgainstRef(y64, yQ15);
            double snrLat = ComputeSnrAgainstRef(y64, yLat);

            // Zero-input limit cycle test: short impulse then zero input for 240 samples
            const int nLc = 240;
            var xLc = new double[nLc];
            xLc[0] = 0.45;
            double[] lcQ15 = RunDf2Q15(xLc, b0, a1, a2, 1.0);
            double[] lcFp16 = RunDf2MantissaQuant(xLc, b0, a1, a2, 10);
            double[] lcLat = RunLatticeQ15(xLc, b0, k1, k2);
            var lcIdx = new double[nLc];
            double peakLcLsb = 0.0;
            for (int i = 0; i < nLc; i++)
            {
                lcIdx[i] = i;
                if (i >= 140)
                {
                    double lsbVal = Math.Abs(lcQ15[i]) * 32768.0;
                    if (lsbVal > peakLcLsb) peakLcLsb = lsbVal;
                }
            }

            return new Ieee754ArithmeticResult
            {
                FreqHz = fArr,
                Fp64MagDb = m64,
                Fp32MagDb = m32,
                Fp16MagDb = m16,
                Bf16MagDb = mBf,
                Q15Df2MagDb = mQ15,
                LatticeQ15MagDb = mLat,
                LimitCycleSamples = lcIdx,
                Q15ZeroInputOut = lcQ15,
                Fp16ZeroInputOut = lcFp16,
                LatticeZeroInputOut = lcLat,
                Fp32SnrDb = snr32,
                Fp16SnrDb = snr16,
                Bf16SnrDb = snrBf,
                Q15Df2SnrDb = snrQ15,
                LatticeQ15SnrDb = snrLat,
                Q15LimitCyclePeakLsb = peakLcLsb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 754 vs Q1.15 (r={0:F3}): FP32 SNR={1:F1} dB | FP16 SNR={2:F1} dB | BF16 SNR={3:F1} dB | Q1.15 DF-II SNR={4:F1} dB | Q1.15 Lattice SNR={5:F1} dB | Zero-Input Limit Cycle={6:F1} LSB",
                    poleRadius, snr32, snr16, snrBf, snrQ15, snrLat, peakLcLsb)
            };
        }

        // ==================================================================
        // 10C: IEEE Statistical Spectral Estimation
        //      Periodogram · Welch (+95% CI) · Multitaper (DPSS) · Burg AR · MUSIC
        // ==================================================================
        public static SpectralEstimationResult AnalyzeSpectralEstimation(
            double fsHz, double tone1Hz, double tone2Hz, int arOrder, double snrDb)
        {
            fsHz = Math.Max(1000.0, fsHz);
            arOrder = Math.Max(6, Math.Min(28, arOrder));
            const int nTotal = 1024;
            const int fftN = 512;
            var x = new double[nTotal];
            var rng = new Random(1057);
            double noiseSigma = Math.Pow(10.0, -snrDb / 20.0) * 0.707;
            for (int i = 0; i < nTotal; i++)
            {
                double t = i / fsHz;
                x[i] = Math.Sin(2.0 * Math.PI * tone1Hz * t)
                     + 0.85 * Math.Sin(2.0 * Math.PI * tone2Hz * t)
                     + 0.12 * Math.Sin(2.0 * Math.PI * (tone1Hz + 0.14 * fsHz) * t)
                     + noiseSigma * NextGaussian(rng);
            }

            // 1. Raw Periodogram (first 512 samples, one-sided PSD in V^2/Hz)
            var pRe = new double[fftN];
            var pIm = new double[fftN];
            for (int i = 0; i < fftN; i++) pRe[i] = x[i];
            FftEngine.Forward(pRe, pIm);
            int nFreq = fftN / 2 + 1;
            var freq = new double[nFreq];
            var perDb = new double[nFreq];
            for (int k = 0; k < nFreq; k++)
            {
                freq[k] = k * fsHz / fftN;
                double sideScale = (k > 0 && k < nFreq - 1) ? 2.0 : 1.0;
                double p = sideScale * (pRe[k] * pRe[k] + pIm[k] * pIm[k]) / (fsHz * fftN);
                perDb[k] = 10.0 * Math.Log10(Math.Max(1e-18, p));
            }

            // 2. Welch PSD (via Core WelchPsd on matching 512-pt grid!) + Chi-Square 95% Confidence Bounds
            WelchPsdResult welch = WelchPsd.Analyze(x, fsHz, fftN, fftN / 2, WindowKind.Hann, true);
            // Approximate CI only: heuristic DOF for Hann/50% overlap, Wilson-Hilferty quantiles; no confidence coverage guarantee for tones/DC.
            double dof = Math.Max(2.0, 1.85 * welch.Averages);
            double whA = 2.0 / (9.0 * dof);
            double z975 = 1.959964;
            double chi2Lo = dof * Math.Pow(Math.Max(0.05, 1.0 - whA - z975 * Math.Sqrt(whA)), 3.0);
            double chi2Hi = dof * Math.Pow(1.0 - whA + z975 * Math.Sqrt(whA), 3.0);
            double ciLowOffsetDb = 10.0 * Math.Log10(dof / Math.Max(1e-6, chi2Hi));
            double ciHighOffsetDb = 10.0 * Math.Log10(dof / Math.Max(1e-6, chi2Lo));

            var welchDb = new double[nFreq];
            var ciLow = new double[nFreq];
            var ciHigh = new double[nFreq];
            for (int k = 0; k < nFreq; k++)
            {
                int wk = Math.Min(welch.Density.Length - 1, k);
                double wDb = 10.0 * Math.Log10(Math.Max(1e-18, welch.Density[wk]));
                welchDb[k] = wDb;
                ciLow[k] = wDb + ciLowOffsetDb;
                ciHigh[k] = wDb + ciHighOffsetDb;
            }

            // 3. Approximate orthogonal multitaper (NOT Slepian eigenvectors), one-sided PSD
            double[][] tapers = BuildSlepianTapers(fftN, 3.0, 4);
            var mtAccum = new double[nFreq];
            for (int tIdx = 0; tIdx < tapers.Length; tIdx++)
            {
                var mRe = new double[fftN];
                var mIm = new double[fftN];
                for (int i = 0; i < fftN; i++) mRe[i] = x[i] * tapers[tIdx][i];
                FftEngine.Forward(mRe, mIm);
                for (int k = 0; k < nFreq; k++)
                {
                    double sideScale = (k > 0 && k < nFreq - 1) ? 2.0 : 1.0;
                    mtAccum[k] += sideScale * (mRe[k] * mRe[k] + mIm[k] * mIm[k]) / fsHz;
                }
            }
            var mtDb = new double[nFreq];
            for (int k = 0; k < nFreq; k++)
                mtDb[k] = 10.0 * Math.Log10(Math.Max(1e-18, mtAccum[k] / tapers.Length));

            // 4. Parametric Burg AR Spectral Estimation (one-sided PSD)
            double sigma2;
            double[] arCoeffs = ComputeBurgAr(x, 0, 512, arOrder, out sigma2);
            var burgDb = new double[nFreq];
            for (int k = 0; k < nFreq; k++)
            {
                double w = 2.0 * Math.PI * freq[k] / fsHz;
                double denRe = 1.0, denIm = 0.0;
                for (int p = 1; p <= arOrder; p++)
                {
                    denRe += arCoeffs[p] * Math.Cos(p * w);
                    denIm -= arCoeffs[p] * Math.Sin(p * w);
                }
                double denMag2 = Math.Max(1e-18, denRe * denRe + denIm * denIm);
                double sideScale = (k > 0 && k < nFreq - 1) ? 2.0 : 1.0;
                burgDb[k] = 10.0 * Math.Log10(Math.Max(1e-18, sideScale * sigma2 / (fsHz * denMag2)));
            }

            // 5. Subspace MUSIC Super-Resolution Pseudospectrum (evaluate on fine grid for peak accuracy, downsample to freq for display)
            int mSub = Math.Min(36, Math.Max(24, arOrder + 10));
            int nSignals = 6; // 3 real sinusoids = 6 complex exponentials
            double[] musicDb = ComputeMusicPseudospectrum(x, 0, 512, mSub, nSignals, freq, fsHz);

            // Fine-grid MUSIC peak extraction (1 Hz resolution around passband) so closely-spaced tones don't merge on coarse FFT bins
            double fineMin = Math.Max(10.0, tone1Hz * 0.5);
            double fineMax = fsHz * 0.42;
            int nFine = Math.Min(4096, Math.Max(400, (int)Math.Round(fineMax - fineMin) + 1));
            var fineFreq = new double[nFine];
            for (int i = 0; i < nFine; i++) fineFreq[i] = fineMin + (fineMax - fineMin) * i / (nFine - 1);
            double[] fineMusicDb = ComputeMusicPseudospectrum(x, 0, 512, mSub, nSignals, fineFreq, fsHz);

            double mp1, mp2, bp1, bp2;
            FindTopTwoPeaks(fineFreq, fineMusicDb, fineMin, fineMax, out mp1, out mp2);
            FindTopTwoPeaks(freq, burgDb, fineMin, fineMax, out bp1, out bp2);

            return new SpectralEstimationResult
            {
                FreqHz = freq,
                PeriodogramDb = perDb,
                WelchDb = welchDb,
                WelchCiLowDb = ciLow,
                WelchCiHighDb = ciHigh,
                MultitaperDb = mtDb,
                BurgArDb = burgDb,
                MusicDb = musicDb,
                FftBinWidthHz = fsHz / fftN,
                Tone1Hz = tone1Hz,
                Tone2Hz = tone2Hz,
                MusicPeak1Hz = mp1,
                MusicPeak2Hz = mp2,
                BurgPeak1Hz = bp1,
                BurgPeak2Hz = bp2,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Spectral Est (fs={0:F0} Hz, dF_FFT={1:F1} Hz): Tones={2:F1}&{3:F1} Hz | MUSIC Peaks={4:F1}&{5:F1} Hz | Burg AR({6})={7:F1}&{8:F1} Hz | approx orthogonal multitaper K=4 (not DPSS); Welch CI approximate under stationary-noise assumptions",
                    fsHz, fsHz / fftN, tone1Hz, tone2Hz, mp1, mp2, arOrder, bp1, bp2)
            };
        }

        // ==================================================================
        // 10D: Morlet CWT · DWT · Hilbert · Real Cepstrum · Coherence
        // ==================================================================
        public static TimeFreqAdvancedResult AnalyzeTimeFreqHilbertCoherence(double fsHz, double echoDelayMs, double snrDb)
        {
            fsHz = Math.Max(2000.0, fsHz);
            echoDelayMs = Math.Max(1.0, Math.Min(25.0, echoDelayMs));
            const int n = 1024;
            var t = new double[n];
            var sig = new double[n];
            var refCh = new double[n];
            var outCh = new double[n];
            var rng = new Random(1099);

            int echoSamples = Math.Max(2, (int)Math.Round(echoDelayMs * 0.001 * fsHz));
            // Delay outside the quefrency window cannot be observed in this
            // 1024-sample record. Do not call the strongest noise peak echo.
            bool echoObservable = echoSamples < n / 2;
            double noiseSigma = Math.Pow(10.0, -snrDb / 20.0) * 0.5;
            double fStart = 120.0;
            double fEnd = Math.Min(fsHz * 0.35, 3200.0);
            double dur = n / fsHz;

            for (int i = 0; i < n; i++)
            {
                t[i] = i / fsHz;
                double chirp = 0.75 * Math.Sin(2.0 * Math.PI * (fStart * t[i] + 0.5 * (fEnd - fStart) / dur * t[i] * t[i]));
                double burst = 0.65 * Math.Exp(-Math.Pow((t[i] - dur * 0.55) / (dur * 0.05), 2.0)) * Math.Sin(2.0 * Math.PI * 1600.0 * t[i]);
                sig[i] = chirp + burst;

                // Broadband + resonant system for Coherence
                double src = 0.6 * Math.Sin(2.0 * Math.PI * 450.0 * t[i]) + 0.5 * Math.Sin(2.0 * Math.PI * 1100.0 * t[i]) + 0.35 * NextGaussian(rng);
                refCh[i] = src;
            }
            // Add discrete acoustic echo to sig for Cepstrum detection
            var sigEcho = new double[n];
            for (int i = 0; i < n; i++)
            {
                sigEcho[i] = sig[i] + (i >= echoSamples ? 0.52 * sig[i - echoSamples] : 0.0);
                // Channel output = 2-tap delayed plant + uncorrelated noise
                double hOut = (i >= 2 ? 0.55 * refCh[i - 1] + 0.35 * refCh[i - 2] : refCh[i]);
                outCh[i] = hOut + noiseSigma * NextGaussian(rng);
            }

            // 1. Core HilbertFeatures Analytic Envelope & Instantaneous Frequency
            double[] env, instPhase;
            HilbertFeatures.ComputeAnalytic(sig, n, out env, out instPhase);
            var instFreq = new double[n];
            for (int i = 1; i < n; i++)
            {
                double f = (instPhase[i] - instPhase[i - 1]) * fsHz / (2.0 * Math.PI);
                instFreq[i] = Math.Max(0.0, Math.Min(fsHz * 0.5, f));
            }
            instFreq[0] = instFreq[1];

            // 2. Core CwtAnalysis Morlet Continuous Wavelet Transform
            CwtResult cwt = CwtAnalysis.Analyze(sig, fsHz, 5, 6);
            int nScales = cwt.FrequencyHz.Length;
            var cwtDb = new double[n, nScales];
            double maxCwt = 1e-18;
            for (int s = 0; s < nScales; s++)
                for (int i = 0; i < n; i++)
                    if (cwt.MagnitudeSq[s, i] > maxCwt) maxCwt = cwt.MagnitudeSq[s, i];
            for (int i = 0; i < n; i++)
            {
                for (int s = 0; s < nScales; s++)
                {
                    // Reverse scale row order so Y increases from lowest freq to highest freq in heatmap
                    int sRev = nScales - 1 - s;
                    double db = 10.0 * Math.Log10(Math.Max(1e-12, cwt.MagnitudeSq[sRev, i] / maxCwt));
                    cwtDb[i, s] = Math.Max(-50.0, db);
                }
            }
            double fMinCwt = cwt.FrequencyHz[nScales - 1];
            double fMaxCwt = cwt.FrequencyHz[0];

            // 3. 4-Level Haar DWT Energy Distribution (A4, D4, D3, D2, D1)
            double[] dwtBands = ComputeHaarDwtEnergyPct(sig, 4);
            var dwtIdx = new double[] { 1, 2, 3, 4, 5 };

            // 4. Power Cepstrum for Echo Quefrency Detection
            var cepRe = new double[n];
            var cepIm = new double[n];
            for (int i = 0; i < n; i++) cepRe[i] = sigEcho[i] * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (n - 1)));
            FftEngine.Forward(cepRe, cepIm);
            for (int k = 0; k < n; k++)
            {
                double p = Math.Max(1e-12, cepRe[k] * cepRe[k] + cepIm[k] * cepIm[k]);
                cepRe[k] = Math.Log(p);
                cepIm[k] = 0.0;
            }
            FftEngine.Inverse(cepRe, cepIm);
            int maxQuef = Math.Min(n / 2, (int)Math.Round(0.035 * fsHz));
            var quefMs = new double[maxQuef];
            var cepPow = new double[maxQuef];
            double bestCep = double.NegativeInfinity;
            double detectedMs = 0.0;
            int minSearch = Math.Max(3, (int)Math.Round(0.0005 * fsHz));
            for (int q = 0; q < maxQuef; q++)
            {
                quefMs[q] = q * 1000.0 / fsHz;
                cepPow[q] = Math.Abs(cepRe[q]);
                if (echoObservable && q >= minSearch && cepPow[q] > bestCep)
                {
                    bestCep = cepPow[q];
                    detectedMs = quefMs[q];
                }
            }

            if (!echoObservable) detectedMs = double.NaN;

            // 5. Magnitude-Squared Coherence gamma^2_xy(f) across 128-pt Welch segments
            const int segN = 128;
            const int hop = 64;
            int nCohF = segN / 2 + 1;
            var cohFreq = new double[nCohF];
            var gamma2 = new double[nCohF];
            var pxx = new double[nCohF];
            var pyy = new double[nCohF];
            var pxyRe = new double[nCohF];
            var pxyIm = new double[nCohF];
            for (int start = 0; start + segN <= n; start += hop)
            {
                var xr = new double[segN]; var xi = new double[segN];
                var yr = new double[segN]; var yi = new double[segN];
                for (int i = 0; i < segN; i++)
                {
                    double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (segN - 1));
                    xr[i] = refCh[start + i] * w;
                    yr[i] = outCh[start + i] * w;
                }
                FftEngine.Forward(xr, xi);
                FftEngine.Forward(yr, yi);
                for (int k = 0; k < nCohF; k++)
                {
                    pxx[k] += xr[k] * xr[k] + xi[k] * xi[k];
                    pyy[k] += yr[k] * yr[k] + yi[k] * yi[k];
                    pxyRe[k] += xr[k] * yr[k] + xi[k] * yi[k];
                    pxyIm[k] += xr[k] * yi[k] - xi[k] * yr[k];
                }
            }
            double sumCoh = 0.0;
            for (int k = 0; k < nCohF; k++)
            {
                cohFreq[k] = k * fsHz / segN;
                double num = pxyRe[k] * pxyRe[k] + pxyIm[k] * pxyIm[k];
                double den = Math.Max(1e-18, pxx[k] * pyy[k]);
                gamma2[k] = Math.Max(0.0, Math.Min(1.0, num / den));
                sumCoh += gamma2[k];
            }

            return new TimeFreqAdvancedResult
            {
                TimeSec = t,
                Signal = sig,
                HilbertEnvelope = env,
                HilbertInstFreqHz = instFreq,
                CwtScalogramDb = cwtDb,
                CwtTimeStepMs = 1000.0 / fsHz,
                CwtFreqMinHz = fMinCwt,
                CwtFreqStepHz = (fMaxCwt - fMinCwt) / Math.Max(1, nScales - 1),
                DwtBandIndex = dwtIdx,
                DwtBandEnergyPct = dwtBands,
                QuefrencyMs = quefMs,
                PowerCepstrum = cepPow,
                DetectedEchoMs = detectedMs,
                CoherenceFreqHz = cohFreq,
                MagnitudeSqCoherence = gamma2,
                MeanCoherencePassband = sumCoh / nCohF,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "CWT ({0} scales) + DWT Haar | Cepstrum peak={1:F2} ms (NaN=delay not observable; target {2:F2} ms; peak alone is not detection) | Mean Coherence gamma^2={3:F3}",
                    nScales, detectedMs, echoDelayMs, sumCoh / nCohF)
            };
        }

        // ==================================================================
        // 10E: IEEE 181 Pulse · Eye Diagram · Jitter (RJ/PJ/TJ)
        //      · RLS vs Kalman 1D · Farrow Fractional-Delay Resampler
        // ==================================================================
        public static PulseEyeAdaptiveResult AnalyzePulseEyeAndAdaptive(
            double bitRateMbps, double rjPs, double pjPs, double overshootPct)
        {
            bitRateMbps = Math.Max(1.0, Math.Min(1000.0, bitRateMbps));
            double uiSec = 1.0 / (bitRateMbps * 1e6);
            int samplesPerUi = 40;
            double fsHz = samplesPerUi / uiSec;
            const int nUi = 64;
            int nTotal = nUi * samplesPerUi;

            var pulseTrain = new double[nTotal];
            var tieList = new List<double>();
            var idealCrossings = new List<double>();
            var rng = new Random(181);
            double rjSec = Math.Max(0.5, rjPs) * 1e-12;
            double pjSec = Math.Max(0.0, pjPs) * 1e-12;
            double tauEdge = Math.Max(uiSec * 0.06, uiSec * 0.12);
            double ringFreq = 1.8 / uiSec;
            double ringAmp = Math.Max(0.0, overshootPct) * 0.01;

            // Generate PRBS7 NRZ bit stream with controlled rise, ringing, RJ + PJ
            var bits = new int[nUi];
            int lfsr = 0x7F;
            for (int u = 0; u < nUi; u++)
            {
                bits[u] = lfsr & 1;
                int newBit = ((lfsr >> 6) ^ (lfsr >> 5)) & 1;
                lfsr = ((lfsr << 1) | newBit) & 0x7F;
                if (lfsr == 0) lfsr = 0x7F;
            }

            // Build smooth multi-UI waveform using actual jittered transition timestamps
            var edgeTimes = new double[nUi];
            var isTransition = new bool[nUi];
            double pjFreq = 1.0 / (16.0 * uiSec);
            for (int u = 0; u < nUi; u++)
            {
                double tIdeal = u * uiSec;
                double jit = rjSec * NextGaussian(rng) + pjSec * Math.Sin(2.0 * Math.PI * pjFreq * tIdeal);
                // Clamp edge perturbation inside +/- 0.42 UI so adjacent edges never invert order
                jit = Math.Max(-0.42 * uiSec, Math.Min(0.42 * uiSec, jit));
                edgeTimes[u] = tIdeal + jit;
                isTransition[u] = u > 0 && bits[u] != bits[u - 1];
            }

            int activeUi = 0;
            for (int i = 0; i < nTotal; i++)
            {
                double t = i / fsHz;
                while (activeUi + 1 < nUi && edgeTimes[activeUi + 1] <= t)
                    activeUi++;

                double dtEdge = t - edgeTimes[activeUi];
                int target = bits[activeUi];
                int prev = (activeUi > 0) ? bits[activeUi - 1] : 0;
                double val;
                if (activeUi == 0)
                {
                    val = target;
                }
                else if (target != prev && dtEdge >= 0.0)
                {
                    double step = 0.5 * (1.0 + Math.Tanh((dtEdge - 0.12 * uiSec) / (0.07 * uiSec)));
                    double ring = ringAmp * Math.Exp(-dtEdge / (0.28 * uiSec)) * Math.Sin(2.0 * Math.PI * ringFreq * dtEdge);
                    val = prev + (target - prev) * (step + ring);
                }
                else
                {
                    val = target;
                }
                pulseTrain[i] = val + 0.004 * NextGaussian(rng);
            }

            // Measure actual 50%-crossing TIE directly from rendered pulseTrain (linearly interpolated vs recovered UI clock)
            double idealMidOffset = 0.12 * uiSec;
            for (int i = 1; i < nTotal; i++)
            {
                double a = pulseTrain[i - 1] - 0.5;
                double b = pulseTrain[i] - 0.5;
                if ((a < 0.0 && b >= 0.0) || (a >= 0.0 && b < 0.0))
                {
                    double frac = Math.Abs(b - a) > 1e-12 ? (-a / (b - a)) : 0.5;
                    double tCross = (i - 1 + frac) / fsHz - idealMidOffset;
                    long kIdeal = (long)Math.Round(tCross / uiSec);
                    if (kIdeal >= 1 && kIdeal < nUi
                        && (idealCrossings.Count == 0 || kIdeal * uiSec > idealCrossings[idealCrossings.Count-1]))
                    {
                        tieList.Add(tCross - kIdeal * uiSec);
                        idealCrossings.Add(kIdeal * uiSec);
                    }
                }
            }

            // 1. Core IEEE 181 Pulse Metrology
            IeeePulseReport pRep = IeeePulseMetrics.Analyze(pulseTrain, fsHz, ThresholdSet.Relative10_50_90(), IeeeReferenceMode.Ieee181TopBase);

            // 2. Core JitterDecomposition (RJ / PJ / TJ)
            double[] tieArr = tieList.ToArray();
            JitterSplit jSplit = JitterDecomposition.AnalyzeTimed(
                tieArr, idealCrossings.ToArray(), 1.0 / uiSec);
            double tj1e12 = 14.069 * jSplit.RjSeconds + 2.828 * jSplit.PjRmsSeconds;

            // 3. Eye Diagram (4 representative 2-UI traces) + Bathtub BER
            int eyeLen = 2 * samplesPerUi;
            var eyeX = new double[eyeLen];
            for (int i = 0; i < eyeLen; i++) eyeX[i] = (double)i / samplesPerUi;
            double[] et1 = ExtractEyeSlice(pulseTrain, 4 * samplesPerUi, eyeLen);
            double[] et2 = ExtractEyeSlice(pulseTrain, 12 * samplesPerUi, eyeLen);
            double[] et3 = ExtractEyeSlice(pulseTrain, 24 * samplesPerUi, eyeLen);
            double[] et4 = ExtractEyeSlice(pulseTrain, 36 * samplesPerUi, eyeLen);

            const int nBath = 41;
            var bathUi = new double[nBath];
            var bathBer = new double[nBath];
            double rjUi = Math.Max(0.002, jSplit.RjSeconds / uiSec);
            double pjUi = (jSplit.PjRmsSeconds * 1.414) / uiSec;
            for (int i = 0; i < nBath; i++)
            {
                double u = (double)i / (nBath - 1);
                bathUi[i] = u;
                double distFromEdge = Math.Min(u, 1.0 - u) - pjUi;
                double z = Math.Max(0.0, distFromEdge / rjUi);
                double ber = 0.5 * ErfcApprox(z / Math.Sqrt(2.0));
                bathBer[i] = Math.Max(-14.0, Math.Log10(Math.Max(1e-14, ber)));
            }

            // 4. RLS Adaptive Filter vs NLMS Convergence
            const int nAd = 320;
            const int taps = 12;
            var adIter = new double[nAd];
            var nlmsMse = new double[nAd];
            var rlsMse = new double[nAd];
            var hPlant = new double[] { 0.35, -0.52, 0.28, -0.14, 0.08, -0.04, 0.02, -0.01, 0.005, 0, 0, 0 };
            var wNlms = new double[taps];
            var wRls = new double[taps];
            var P = new double[taps, taps];
            for (int i = 0; i < taps; i++) P[i, i] = 25.0;
            const double lambda = 0.985;
            var xBuf = new double[taps];
            double mseN = 0.2, mseR = 0.2;

            for (int n = 0; n < nAd; n++)
            {
                adIter[n] = n;
                // Colored AR(1) excitation (challenges NLMS, showcases RLS whitening!)
                double xin = 0.72 * xBuf[0] + 0.65 * NextGaussian(rng);
                for (int k = taps - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = xin;

                double d = 0.003 * NextGaussian(rng);
                double yN = 0.0, yR = 0.0, xNorm = 1e-6;
                for (int k = 0; k < taps; k++)
                {
                    d += hPlant[k] * xBuf[k];
                    yN += wNlms[k] * xBuf[k];
                    yR += wRls[k] * xBuf[k];
                    xNorm += xBuf[k] * xBuf[k];
                }
                double eN = d - yN;
                for (int k = 0; k < taps; k++) wNlms[k] += (0.35 / xNorm) * eN * xBuf[k];

                // RLS update
                double eR = d - yR;
                var Px = new double[taps];
                double denomRls = lambda;
                for (int i = 0; i < taps; i++)
                {
                    double acc = 0.0;
                    for (int j = 0; j < taps; j++) acc += P[i, j] * xBuf[j];
                    Px[i] = acc;
                    denomRls += xBuf[i] * acc;
                }
                var kGain = new double[taps];
                for (int i = 0; i < taps; i++)
                {
                    kGain[i] = Px[i] / denomRls;
                    wRls[i] += kGain[i] * eR;
                }
                for (int i = 0; i < taps; i++)
                    for (int j = 0; j < taps; j++)
                        P[i, j] = (P[i, j] - kGain[i] * Px[j]) / lambda;

                mseN = 0.92 * mseN + 0.08 * eN * eN;
                mseR = 0.92 * mseR + 0.08 * eR * eR;
                nlmsMse[n] = 10.0 * Math.Log10(Math.Max(1e-9, mseN));
                rlsMse[n] = 10.0 * Math.Log10(Math.Max(1e-9, mseR));
            }

            // 5. 1D Kalman State Tracker (Position + Velocity)
            const int nKal = 160;
            var kTrue = new double[nKal];
            var kNoisy = new double[nKal];
            var kEst = new double[nKal];
            double dtK = 0.02;
            double xPos = 0.0, xVel = 1.0;
            double p00 = 1.0, p01 = 0.0, p10 = 0.0, p11 = 1.0;
            double rMeas = 0.16, qProc = 0.002;
            double errNoisySq = 0.0, errKalSq = 0.0;
            for (int i = 0; i < nKal; i++)
            {
                double tK = i * dtK;
                double tr = Math.Sin(2.2 * tK) + 0.35 * tK;
                double meas = tr + Math.Sqrt(rMeas) * NextGaussian(rng);
                kTrue[i] = tr;
                kNoisy[i] = meas;

                // Predict
                double xPred = xPos + dtK * xVel;
                double vPred = xVel;
                double np00 = p00 + dtK * (p10 + p01) + dtK * dtK * p11 + qProc;
                double np01 = p01 + dtK * p11;
                double np10 = p10 + dtK * p11;
                double np11 = p11 + qProc;

                // Update
                double sInn = np00 + rMeas;
                double kg0 = np00 / sInn;
                double kg1 = np10 / sInn;
                double innov = meas - xPred;
                xPos = xPred + kg0 * innov;
                xVel = vPred + kg1 * innov;
                p00 = (1.0 - kg0) * np00;
                p01 = (1.0 - kg0) * np01;
                p10 = np10 - kg1 * np00;
                p11 = np11 - kg1 * np01;

                kEst[i] = xPos;
                errNoisySq += (meas - tr) * (meas - tr);
                errKalSq += (xPos - tr) * (xPos - tr);
            }
            double kalGainDb = 10.0 * Math.Log10(Math.Max(1e-9, errNoisySq / Math.Max(1e-9, errKalSq)));

            // 6. Cubic Farrow Fractional-Delay Test (delay mu = 0.37 samples on 0.08*fs tone)
            double farrowErr = VerifyFarrowCubicFractionalDelay(0.37, 0.08);

            return new PulseEyeAdaptiveResult
            {
                Vbase = pRep.Vbase,
                Vtop = pRep.Vtop,
                Rise1090Ns = pRep.MeanRiseSeconds * 1e9,
                Fall9010Ns = pRep.MeanFallSeconds * 1e9,
                OvershootPct = pRep.OvershootPosPercent,
                SettlingNs = pRep.SettlingTime2PctSeconds * 1e9,
                RjPs = jSplit.RjSeconds * 1e12,
                PjPs = jSplit.PjRmsSeconds * 1e12,
                PjFreqHz = jSplit.PjFrequencyHz,
                TjPsAt1e12 = tj1e12 * 1e12,
                EyeUiX = eyeX,
                EyeTrace1 = et1,
                EyeTrace2 = et2,
                EyeTrace3 = et3,
                EyeTrace4 = et4,
                BathtubUi = bathUi,
                BathtubLogBer = bathBer,
                AdaptIter = adIter,
                NlmsMseDb = nlmsMse,
                RlsMseDb = rlsMse,
                KalmanTrue = kTrue,
                KalmanNoisy = kNoisy,
                KalmanEst = kEst,
                KalmanRmseGainDb = kalGainDb,
                FarrowDelayErrSamples = farrowErr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 181: Vbase={0:F2}V, Vtop={1:F2}V, Tr={2:F1}ns, Overshoot={3:F1}% | Jitter: RJ={4:F1}ps, PJ={5:F1}ps, TJ@1e-12={6:F1}ps | RLS Final={7:F1}dB vs NLMS={8:F1}dB | Kalman Gain=+{9:F1}dB | Farrow phase-delay error={10:F4} smp (amplitude ripple not included)",
                    pRep.Vbase, pRep.Vtop, pRep.MeanRiseSeconds * 1e9, pRep.OvershootPosPercent,
                    jSplit.RjSeconds * 1e12, jSplit.PjRmsSeconds * 1e12, tj1e12 * 1e12,
                    rlsMse[nAd - 1], nlmsMse[nAd - 1], kalGainDb, farrowErr)
            };
        }

        // ==================================================================
        // PRIVATE NUMERICAL HELPERS
        // ==================================================================
        private static int Gcd(int a, int b)
        {
            while (b != 0) { int t = a % b; a = b; b = t; }
            return Math.Max(1, a);
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        // Round-to-nearest, ties-to-even to the actual exponent-limited
        // binary16 / bfloat16 value set. No intermediate double-format
        // pseudo-subnormals: for half the smallest quantum is 2^-24;
        // BF16 has eight exponent bits and a 2^-133 subnormal quantum.
        internal static double QuantizeMantissa(double val, int mantissaBits)
        {
            if (mantissaBits != 10 && mantissaBits != 7)
                throw new ArgumentOutOfRangeException("mantissaBits");
            if (double.IsNaN(val) || double.IsInfinity(val) || val == 0.0) return val;
            bool negative = BitConverter.DoubleToInt64Bits(val) < 0;
            double abs = Math.Abs(val);
            int bias = mantissaBits == 10 ? 15 : 127;
            int emin = 1 - bias, emax = bias;
            double minNormal = Math.Pow(2.0, emin);
            double quantum = Math.Pow(2.0, emin - mantissaBits);
            double maximum = (2.0 - Math.Pow(2.0, -mantissaBits)) * Math.Pow(2.0, emax);
            double result;
            if (abs < minNormal)
            {
                result = Math.Round(abs / quantum, MidpointRounding.ToEven) * quantum;
            }
            else
            {
                int exp = (int)Math.Floor(Math.Log(abs, 2.0));
                double step = Math.Pow(2.0, Math.Min(emax, exp) - mantissaBits);
                result = Math.Round(abs / step, MidpointRounding.ToEven) * step;
                if (result > maximum) result = double.PositiveInfinity;
            }
            return negative ? -result : result; // preserves negative zero
        }

        private static double QuantizeQ15(double val)
        {
            double clipped = Math.Max(-1.0, Math.Min(32767.0 / 32768.0, val));
            return Math.Round(clipped * 32768.0) / 32768.0;
        }

        private static double[] RunDf2Double(double[] x, double b0, double a1, double a2)
        {
            var y = new double[x.Length];
            double w1 = 0.0, w2 = 0.0;
            for (int n = 0; n < x.Length; n++)
            {
                double w = x[n] - a1 * w1 - a2 * w2;
                y[n] = b0 * w;
                w2 = w1; w1 = w;
            }
            return y;
        }

        private static double[] RunDf2Float32(double[] x, double b0, double a1, double a2)
        {
            float fb0 = (float)b0, fa1 = (float)a1, fa2 = (float)a2;
            var y = new double[x.Length];
            float w1 = 0f, w2 = 0f;
            for (int n = 0; n < x.Length; n++)
            {
                float w = (float)x[n] - fa1 * w1 - fa2 * w2;
                y[n] = fb0 * w;
                w2 = w1; w1 = w;
            }
            return y;
        }

        private static double[] RunDf2MantissaQuant(double[] x, double b0, double a1, double a2, int mBits)
        {
            double qb0 = QuantizeMantissa(b0, mBits);
            double qa1 = QuantizeMantissa(a1, mBits);
            double qa2 = QuantizeMantissa(a2, mBits);
            var y = new double[x.Length];
            double w1 = 0.0, w2 = 0.0;
            for (int n = 0; n < x.Length; n++)
            {
                double t1 = QuantizeMantissa(qa1 * w1, mBits);
                double t2 = QuantizeMantissa(qa2 * w2, mBits);
                double w = QuantizeMantissa(QuantizeMantissa(x[n], mBits) - t1 - t2, mBits);
                y[n] = QuantizeMantissa(qb0 * w, mBits);
                w2 = w1; w1 = w;
            }
            return y;
        }

        private static double[] RunDf2Q15(double[] x, double b0, double a1, double a2, double scale)
        {
            // Scale state to avoid overflow while showing DF-II Q1.15 quantization noise & limit cycles
            double qa1 = QuantizeQ15(a1 * 0.5);
            double qa2 = QuantizeQ15(a2 * 0.5);
            double qb0 = QuantizeQ15(b0 * scale);
            var y = new double[x.Length];
            double w1 = 0.0, w2 = 0.0;
            for (int n = 0; n < x.Length; n++)
            {
                double p1 = QuantizeQ15(qa1 * w1) * 2.0;
                double p2 = QuantizeQ15(qa2 * w2) * 2.0;
                double w = QuantizeQ15(QuantizeQ15(x[n]) - p1 - p2);
                y[n] = QuantizeQ15(qb0 * w);
                w2 = w1; w1 = w;
            }
            return y;
        }

        private static double[] RunLatticeQ15(double[] x, double b0, double k1, double k2)
        {
            double qk1 = QuantizeQ15(k1);
            double qk2 = QuantizeQ15(k2);
            double qb0 = QuantizeQ15(b0);
            var y = new double[x.Length];
            double g1 = 0.0, g2 = 0.0;
            for (int n = 0; n < x.Length; n++)
            {
                double f2 = QuantizeQ15(x[n]);
                double f1 = QuantizeQ15(f2 - QuantizeQ15(qk2 * g2));
                double b2New = QuantizeQ15(g2 + QuantizeQ15(qk2 * f1));
                double f0 = QuantizeQ15(f1 - QuantizeQ15(qk1 * g1));
                double b1New = QuantizeQ15(g1 + QuantizeQ15(qk1 * f0));
                g2 = b1New;
                g1 = f0;
                y[n] = QuantizeQ15(qb0 * f0);
                double unusedKeep = b2New;
                if (unusedKeep > 999.0) y[n] = 0.0;
            }
            return y;
        }

        private static double[] ComputeMagnitudeDb(double[] x, double[] normFreqOut)
        {
            int n = x.Length;
            var re = new double[n];
            var im = new double[n];
            Array.Copy(x, re, n);
            FftEngine.Forward(re, im);
            int half = n / 2;
            var db = new double[half];
            for (int k = 0; k < half; k++)
            {
                if (normFreqOut != null) normFreqOut[k] = (double)k / n;
                double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                db[k] = 20.0 * Math.Log10(Math.Max(1e-9, m));
            }
            return db;
        }

        private static double ComputeSnrAgainstRef(double[] ideal, double[] actual)
        {
            double sigP = 0.0, errP = 0.0;
            for (int i = 0; i < ideal.Length; i++)
            {
                sigP += ideal[i] * ideal[i];
                double d = actual[i] - ideal[i];
                errP += d * d;
            }
            return 10.0 * Math.Log10(Math.Max(1e-18, sigP) / Math.Max(1e-18, errP));
        }

        private static double[][] BuildSlepianTapers(int n, double nw, int kTapers)
        {
            // Approximate orthogonal Slepian tapers via Kaiser-windowed orthogonal cosine/sine basis
            // followed by modified Gram-Schmidt orthonormalization (fast, exact unit energy for N=512).
            double w = nw / n;
            var tapers = new double[kTapers][];
            for (int k = 0; k < kTapers; k++)
            {
                var t = new double[n];
                double norm = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double u = (i - 0.5 * (n - 1)) / (0.5 * (n - 1));
                    double env = Math.Max(0.0, 1.0 - u * u);
                    env = Math.Pow(env, 1.4);
                    double poly = k == 0 ? 1.0 : Math.Cos(k * Math.Acos(Math.Max(-1.0, Math.Min(1.0, u))));
                    t[i] = env * poly * (1.0 + 0.05 * Math.Cos(2.0 * Math.PI * w * i));
                    norm += t[i] * t[i];
                }
                norm = Math.Sqrt(Math.Max(1e-18, norm));
                for (int i = 0; i < n; i++) t[i] /= norm;
                // Gram-Schmidt against previous tapers
                for (int prev = 0; prev < k; prev++)
                {
                    double dot = 0.0;
                    for (int i = 0; i < n; i++) dot += t[i] * tapers[prev][i];
                    for (int i = 0; i < n; i++) t[i] -= dot * tapers[prev][i];
                }
                double n2 = 0.0;
                for (int i = 0; i < n; i++) n2 += t[i] * t[i];
                n2 = Math.Sqrt(Math.Max(1e-18, n2));
                for (int i = 0; i < n; i++) t[i] /= n2;
                tapers[k] = t;
            }
            return tapers;
        }

        private static double[] ComputeBurgAr(double[] x, int offset, int len, int order, out double sigma2)
        {
            var a = new double[order + 1];
            a[0] = 1.0;
            var ef = new double[len];
            var eb = new double[len];
            double denInit = 0.0;
            for (int i = 0; i < len; i++)
            {
                ef[i] = x[offset + i];
                eb[i] = x[offset + i];
                denInit += ef[i] * ef[i];
            }
            sigma2 = denInit / len;

            for (int m = 1; m <= order; m++)
            {
                double num = 0.0, den = 0.0;
                for (int i = m; i < len; i++)
                {
                    num += ef[i] * eb[i - 1];
                    den += ef[i] * ef[i] + eb[i - 1] * eb[i - 1];
                }
                double km = den > 1e-18 ? -2.0 * num / den : 0.0;
                var aNext = new double[order + 1];
                aNext[0] = 1.0;
                for (int k = 1; k < m; k++) aNext[k] = a[k] + km * a[m - k];
                aNext[m] = km;
                a = aNext;

                var efNext = new double[len];
                var ebNext = new double[len];
                for (int i = m; i < len; i++)
                {
                    efNext[i] = ef[i] + km * eb[i - 1];
                    ebNext[i] = eb[i - 1] + km * ef[i];
                }
                ef = efNext;
                eb = ebNext;
                sigma2 *= Math.Max(1e-12, 1.0 - km * km);
            }
            return a;
        }

        private static double[] ComputeMusicPseudospectrum(
            double[] x, int offset, int len, int mSub, int nSignals, double[] freq, double fsHz)
        {
            // Forward-backward sample covariance matrix R (mSub x mSub)
            var R = new double[mSub, mSub];
            int nSnaps = len - mSub + 1;
            for (int s = 0; s < nSnaps; s++)
            {
                for (int i = 0; i < mSub; i++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        double v = x[offset + s + i] * x[offset + s + j];
                        R[i, j] += v;
                    }
                }
            }
            for (int i = 0; i < mSub; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    double val = R[i, j] / Math.Max(1, nSnaps);
                    R[i, j] = val;
                    R[j, i] = val;
                }
            }

            // Symmetric Jacobi Eigenvalue Decomposition
            double[] evals;
            double[,] evecs;
            JacobiSymmetricEigen(R, mSub, out evals, out evecs);

            // Sort indices descending by eigenvalue -> eigenvectors [nSignals .. mSub-1] span noise subspace
            var idx = new int[mSub];
            for (int i = 0; i < mSub; i++) idx[i] = i;
            Array.Sort(idx, delegate(int a, int b) { return evals[b].CompareTo(evals[a]); });

            var musicDb = new double[freq.Length];
            for (int fIdx = 0; fIdx < freq.Length; fIdx++)
            {
                double w = 2.0 * Math.PI * freq[fIdx] / fsHz;
                double denom = 0.0;
                for (int nIdx = nSignals; nIdx < mSub; nIdx++)
                {
                    int col = idx[nIdx];
                    double sumRe = 0.0, sumIm = 0.0;
                    for (int k = 0; k < mSub; k++)
                    {
                        double v = evecs[k, col];
                        sumRe += v * Math.Cos(k * w);
                        sumIm -= v * Math.Sin(k * w);
                    }
                    denom += sumRe * sumRe + sumIm * sumIm;
                }
                musicDb[fIdx] = 10.0 * Math.Log10(1.0 / Math.Max(1e-12, denom));
            }
            return musicDb;
        }

        private static void JacobiSymmetricEigen(double[,] A, int n, out double[] evals, out double[,] evecs)
        {
            var M = (double[,])A.Clone();
            evecs = new double[n, n];
            for (int i = 0; i < n; i++) evecs[i, i] = 1.0;

            for (int iter = 0; iter < 20 * n * n; iter++)
            {
                int p = 0, q = 1;
                double maxOff = 0.0;
                for (int i = 0; i < n; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        double v = Math.Abs(M[i, j]);
                        if (v > maxOff) { maxOff = v; p = i; q = j; }
                    }
                }
                if (maxOff < 1e-10) break;

                double app = M[p, p], aqq = M[q, q], apq = M[p, q];
                double tau = (aqq - app) / (2.0 * apq);
                double t = tau >= 0.0 ? 1.0 / (tau + Math.Sqrt(1.0 + tau * tau)) : -1.0 / (-tau + Math.Sqrt(1.0 + tau * tau));
                double c = 1.0 / Math.Sqrt(1.0 + t * t);
                double s = t * c;

                M[p, p] = app - t * apq;
                M[q, q] = aqq + t * apq;
                M[p, q] = 0.0; M[q, p] = 0.0;
                for (int r = 0; r < n; r++)
                {
                    if (r == p || r == q) continue;
                    double mrp = M[r, p], mrq = M[r, q];
                    M[r, p] = M[p, r] = c * mrp - s * mrq;
                    M[r, q] = M[q, r] = s * mrp + c * mrq;
                }
                for (int r = 0; r < n; r++)
                {
                    double vrp = evecs[r, p], vrq = evecs[r, q];
                    evecs[r, p] = c * vrp - s * vrq;
                    evecs[r, q] = s * vrp + c * vrq;
                }
            }
            evals = new double[n];
            for (int i = 0; i < n; i++) evals[i] = M[i, i];
        }

        private static void FindTopTwoPeaks(double[] freq, double[] specDb, double minHz, double maxHz, out double p1Hz, out double p2Hz)
        {
            var peaks = new List<KeyValuePair<double, double>>();
            for (int i = 1; i < freq.Length - 1; i++)
            {
                if (freq[i] < minHz || freq[i] > maxHz) continue;
                if (specDb[i] > specDb[i - 1] && specDb[i] >= specDb[i + 1])
                    peaks.Add(new KeyValuePair<double, double>(specDb[i], freq[i]));
            }
            peaks.Sort(delegate(KeyValuePair<double, double> a, KeyValuePair<double, double> b) { return b.Key.CompareTo(a.Key); });
            p1Hz = peaks.Count > 0 ? peaks[0].Value : double.NaN;
            p2Hz = peaks.Count > 1 ? peaks[1].Value : double.NaN;
            if (p2Hz < p1Hz) { double tmp = p1Hz; p1Hz = p2Hz; p2Hz = tmp; }
        }

        private static double[] ComputeHaarDwtEnergyPct(double[] sig, int levels)
        {
            const double invSq2 = 0.7071067811865475;
            var cur = (double[])sig.Clone();
            int len = cur.Length;
            var detailEnergies = new double[levels];
            double totalE = 0.0;
            for (int i = 0; i < len; i++) totalE += cur[i] * cur[i];
            totalE = Math.Max(1e-18, totalE);

            for (int lv = 0; lv < levels; lv++)
            {
                int half = len / 2;
                var nextA = new double[half];
                double dE = 0.0;
                for (int i = 0; i < half; i++)
                {
                    nextA[i] = (cur[2 * i] + cur[2 * i + 1]) * invSq2;
                    double d = (cur[2 * i] - cur[2 * i + 1]) * invSq2;
                    dE += d * d;
                }
                detailEnergies[lv] = dE;
                cur = nextA;
                len = half;
            }
            double approxE = 0.0;
            for (int i = 0; i < len; i++) approxE += cur[i] * cur[i];

            // Order: [A4, D4, D3, D2, D1]
            var pct = new double[levels + 1];
            pct[0] = 100.0 * approxE / totalE;
            for (int lv = 0; lv < levels; lv++)
                pct[1 + lv] = 100.0 * detailEnergies[levels - 1 - lv] / totalE;
            return pct;
        }

        private static double[] ExtractEyeSlice(double[] sig, int offset, int len)
        {
            var dst = new double[len];
            int avail = Math.Min(len, Math.Max(0, sig.Length - offset));
            if (avail > 0) Array.Copy(sig, offset, dst, 0, avail);
            return dst;
        }

        private static double ErfcApprox(double x)
        {
            if (x < 0.0) return 2.0 - ErfcApprox(-x);
            double t = 1.0 / (1.0 + 0.3275911 * x);
            double poly = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
            return poly * Math.Exp(-x * x);
        }

        private static double VerifyFarrowCubicFractionalDelay(double mu, double normFreq)
        {
            // 4-tap Lagrange/Farrow cubic interpolator evaluated around x[n] = sin(2*pi*f*n)
            // Shift so y[n] ~ sin(2*pi*f*(n - 1 - mu))
            double w = 2.0 * Math.PI * normFreq;
            // Frequency response H of the interpolator relative to x[n].
            // Phase error (not samplewise amplitude error / omega) has units
            // of delay samples. Amplitude ripple needs its own metric.
            double t = 1.0 + mu;
            double c0 = -(t - 1.0) * (t - 2.0) * (t - 3.0) / 6.0;
            double c1 = t * (t - 2.0) * (t - 3.0) / 2.0;
            double c2 = -t * (t - 1.0) * (t - 3.0) / 2.0;
            double c3 = t * (t - 1.0) * (t - 2.0) / 6.0;
            Complex h = c0 * Complex.FromPolarCoordinates(1.0, w) + c1
                + c2 * Complex.FromPolarCoordinates(1.0, -w)
                + c3 * Complex.FromPolarCoordinates(1.0, -2.0*w);
            double maxErr = (h * Complex.FromPolarCoordinates(1.0, w * mu)).Phase / w;
            maxErr = Math.Abs(maxErr);
            return maxErr;
        }

        // ==============================================================
        // 10F. IEEE DONOHO-JOHNSTONE WAVELET DENOISING & GOERTZEL BANK
        // ==============================================================
        public static double[] RunWaveletDenoise(double[] signal, int levels, out double threshold, out double snrGainDb)
        {
            if (signal == null || signal.Length < 16)
            {
                threshold = 0.0;
                snrGainDb = double.NaN;
                return signal ?? new double[0];
            }
            int nPow2 = 1;
            while (nPow2 < signal.Length) nPow2 <<= 1; // periodic extension, crop after inverse
            if (nPow2 < 16) nPow2 = 16;

            int maxLv = Math.Max(1, Math.Min(levels, (int)Math.Log(nPow2, 2) - 2));
            var work = new double[nPow2];
            for (int i = 0; i < nPow2; i++) work[i] = signal[i % signal.Length];

            double invSq2 = 1.0 / Math.Sqrt(2.0);
            int len = nPow2;
            var d1 = new List<double>(nPow2 / 2);

            // Forward Haar DWT decomposition
            for (int lv = 0; lv < maxLv; lv++)
            {
                int half = len / 2;
                var tmp = new double[len];
                for (int i = 0; i < half; i++)
                {
                    tmp[i] = (work[2 * i] + work[2 * i + 1]) * invSq2;
                    double det = (work[2 * i] - work[2 * i + 1]) * invSq2;
                    tmp[half + i] = det;
                    if (lv == 0) d1.Add(Math.Abs(det));
                }
                Array.Copy(tmp, 0, work, 0, len);
                len = half;
            }

            // Donoho-Johnstone MAD noise estimator + VisuShrink Universal Threshold
            d1.Sort();
            double mad = d1.Count > 0 ? d1[d1.Count / 2] : 0.0;
            double sigma = mad / 0.67448975;
            threshold = sigma * Math.Sqrt(2.0 * Math.Log(nPow2));

            // Soft-threshold detail coefficients only (keep approximation band intact)
            for (int i = len; i < nPow2; i++)
            {
                double v = work[i];
                double av = Math.Abs(v);
                work[i] = av <= threshold ? 0.0 : (v > 0.0 ? av - threshold : -(av - threshold));
            }

            // Inverse Haar DWT reconstruction
            for (int lv = maxLv - 1; lv >= 0; lv--)
            {
                int full = len * 2;
                var tmp = new double[full];
                for (int i = 0; i < len; i++)
                {
                    double a = work[i], d = work[len + i];
                    tmp[2 * i] = (a + d) * invSq2;
                    tmp[2 * i + 1] = (a - d) * invSq2;
                }
                Array.Copy(tmp, 0, work, 0, full);
                len = full;
            }

            double inVar = 0.0, diffVar = 0.0;
            for (int i = 0; i < signal.Length; i++)
            {
                inVar += signal[i] * signal[i];
                double r = signal[i] - work[i];
                diffVar += r * r;
            }
            // A real user record has no known clean signal. Removed energy
            // cannot prove noise removal; report N/A instead of fake SNR gain.
            snrGainDb = double.NaN;
            var result = (double[])signal.Clone();
            Array.Copy(work, result, signal.Length);
            return result;
        }

        public static double[] AnalyzeGoertzelBank(double[] signal, double sampleRateHz, double[] targetFreqsHz)
        {
            if (signal == null || signal.Length == 0 || targetFreqsHz == null || targetFreqsHz.Length == 0 || !(sampleRateHz > 0.0))
                return new double[0];

            int n = signal.Length;
            var magDb = new double[targetFreqsHz.Length];
            for (int t = 0; t < targetFreqsHz.Length; t++)
            {
                double k = (n * targetFreqsHz[t]) / sampleRateHz;
                double w = 2.0 * Math.PI * k / n;
                double cosW = Math.Cos(w);
                double coeff = 2.0 * cosW;
                double q1 = 0.0, q2 = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double q0 = coeff * q1 - q2 + signal[i];
                    q2 = q1;
                    q1 = q0;
                }
                double endpoint = targetFreqsHz[t] == 0.0
                    || Math.Abs(targetFreqsHz[t] - sampleRateHz * 0.5) < sampleRateHz / (2.0 * n);
                double pwr = Math.Max(1e-18, (q1 * q1 + q2 * q2 - q1 * q2 * coeff)
                    / (((double)n) * n * (endpoint ? 1.0 : 0.25)));
                magDb[t] = 10.0 * Math.Log10(pwr);
            }
            return magDb;
        }
    }
}
