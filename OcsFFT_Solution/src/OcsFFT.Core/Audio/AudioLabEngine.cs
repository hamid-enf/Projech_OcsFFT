// =====================================================================
// ENF OcsFFT — Core / Audio / AudioLabEngine.cs
// ---------------------------------------------------------------------
// Unified Analog + Digital Audio Engineering Laboratory Engine:
//   1. Audio Level, dBu/dBV/dBFS, THD+N, SINAD, ENOB & AES17 Dynamic Range
//   2. Stereo Phase Correlation (rho), Mid/Side (M/S) & Lissajous Points
//   3. IMD Analyzer: SMPTE (60 Hz + 7 kHz 4:1) & CCIF/ITU-R (19+20 kHz 1:1)
//   4. RIAA Phono Preamp (3180/318/75 us + optional IEC 7950 us) & Error
//   5. Linkwitz-Riley LR2/LR4 Crossovers & RBJ Parametric Audio EQ Biquads
//   6. Farina Exponential Sine Sweep (ESS) Deconvolution (Linear + H2/H3)
//   7. Digital Word-Length Reduction: Truncation vs TPDF vs Noise Shaping
//   8. Dynamic Range Compressor / Limiter Transfer & Envelope Ballistics
// Compatible with .NET Framework 4.7.2 (C# 7.3). Zero external deps.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Audio
{
    public enum ImdTestMode
    {
        Smpte60Hz7kHz = 0,
        Ccif19k20k = 1
    }

    public enum ParametricEqKind
    {
        Peaking = 0,
        LowShelf = 1,
        HighShelf = 2,
        AllPass = 3
    }

    public sealed class AudioSignalMetrics
    {
        public double SampleRateHz;
        public int SampleCount;
        public double RmsLinear;
        public double RmsDbfs;
        public double PeakLinear;
        public double PeakDbfs;
        public double CrestFactorDb;
        public double Dbu;
        public double Dbv;
        public double FundamentalHz;
        public double YinPitchHz;
        public double ThdPercent;
        public double ThdPlusNoisePercent;
        public double SinadDb;
        public double Enob;
        public string Summary;
    }

    public sealed class StereoCorrelationResult
    {
        public double CorrelationRho;
        public double LeftRmsDbfs;
        public double RightRmsDbfs;
        public double MidRmsDbfs;
        public double SideRmsDbfs;
        public double BalanceDb;
        public double[] LissajousL;
        public double[] LissajousR;
        public string Summary;
    }

    public sealed class ImdAnalysisResult
    {
        public ImdTestMode Mode;
        public double[] FreqHz;
        public double[] MagDbc;
        public double F1Hz;
        public double F2Hz;
        public double ImdPercent;
        public double ImdDb;
        public double DominantSpurHz;
        public double DominantSpurDbc;
        public string Summary;
    }

    public sealed class RiaaAnalysisResult
    {
        public double[] FreqHz;
        public double[] ExactPlaybackDb;
        public double[] DigitalBiquadDb;
        public double[] InversePreEmphasisDb;
        public double[] ErrorDb;
        public double[] PhaseDeg;
        public double MaxErrorDb20To20k;
        public string Summary;
    }

    public sealed class CrossoverEqResult
    {
        public double[] FreqHz;
        public double[] LowPassDb;
        public double[] HighPassDb;
        public double[] ComplexSumDb;
        public double[] EqMagDb;
        public double[] EqPhaseDeg;
        public double SumRippleAtFcDb;
        public string Summary;
    }

    public sealed class FarinaEssResult
    {
        public double[] TimeSec;
        public double[] DeconvolvedDb;
        public double[] LinearIr;
        public double LinearPeakDb;
        public double H2OffsetSec;
        public double H2PeakDbc;
        public double H3OffsetSec;
        public double H3PeakDbc;
        public RoomAcousticsResult RoomMetrics;
        public string Summary;
    }

    public sealed class DitherNoiseShapingResult
    {
        public double[] FreqHz;
        public double[] TruncatedSpecDbfs;
        public double[] TpdfSpecDbfs;
        public double[] NoiseShapedSpecDbfs;
        public double TruncSnrDb;
        public double TpdfSnrDb;
        public double ShapedSnrDb;
        public double ShapedAWeightedSnrDb;
        public double TruncThdPercent;
        public double TpdfThdPercent;
        public double ShapedThdPercent;
        public string Summary;
    }

    public sealed class CompressorResult
    {
        public double[] StaticInDbfs;
        public double[] StaticOutDbfs;
        public double[] TimeSec;
        public double[] InputEnvDbfs;
        public double[] OutputEnvDbfs;
        public double[] GainReductionDb;
        public double MaxGainReductionDb;
        public string Summary;
    }

    public static class AudioLabEngine
    {
        private const double DbuRefVolts = 0.7745966692414834; // sqrt(0.6) Vrms (1 mW into 600 ohm)

        // ==================================================================
        // 1. LEVEL, dBu/dBV/dBFS, THD, THD+N, SINAD & ENOB
        // ==================================================================
        public static AudioSignalMetrics AnalyzeSignalMetrics(double[] samples, double sampleRateHz, double referenceFullScaleVolts = 1.0)
        {
            if (samples == null || samples.Length < 64)
                throw new ArgumentException("Audio spectrum/THD needs at least 64 samples; no result was computed.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentException("Sample rate must be positive.");
            if (!(referenceFullScaleVolts > 0.0)) referenceFullScaleVolts = 1.0;

            int n = samples.Length;
            double sum = 0.0;
            double peak = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = samples[i];
                sum += v;
                double a = Math.Abs(v);
                if (a > peak) peak = a;
            }
            double mean = sum / n;
            double sumSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = samples[i] - mean;
                sumSq += d * d;
            }
            double rms = Math.Sqrt(sumSq / n);
            double rmsDbfs = rms > 1e-15 ? 20.0 * Math.Log10(rms) : -150.0;
            double peakDbfs = peak > 1e-15 ? 20.0 * Math.Log10(peak) : -150.0;
            double crestDb = peak > 1e-15 && rms > 1e-15 ? 20.0 * Math.Log10(peak / rms) : 0.0;

            double rmsVolts = rms * referenceFullScaleVolts;
            double dbu = rmsVolts > 1e-15 ? 20.0 * Math.Log10(rmsVolts / DbuRefVolts) : -150.0;
            double dbv = rmsVolts > 1e-15 ? 20.0 * Math.Log10(rmsVolts) : -150.0;

            // Hann-windowed FFT for fundamental, THD, and wideband THD+N (20 Hz .. 20 kHz)
            int nfft = FftEngine.NextPowerOfTwo(Math.Min(16384, Math.Max(256, n)));
            if (nfft > n) nfft = HighestPowerOfTwoAtMost(n);
            nfft = Math.Max(64, nfft);

            var buf = new double[nfft];
            double winSum = 0.0;
            double winSqSum = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                double ph = 2.0 * Math.PI * i / (nfft - 1);
                double w = 0.35875 - 0.48829 * Math.Cos(ph) + 0.14128 * Math.Cos(2.0 * ph) - 0.01168 * Math.Cos(3.0 * ph);
                buf[i] = (samples[i] - mean) * w;
                winSum += w;
                winSqSum += w * w;
            }
            var re = new double[nfft];
            var im = new double[nfft];
            FftEngine.RealForward(buf, re, im);

            int half = nfft / 2;
            var pow = new double[half];
            double binRes = sampleRateHz / nfft;
            int minBin = Math.Max(1, (int)Math.Ceiling(20.0 / binRes));
            int maxBin = Math.Min(half - 1, (int)Math.Floor(Math.Min(20000.0, sampleRateHz * 0.48) / binRes));

            int fundBin = minBin;
            double maxP = 0.0;
            for (int k = 1; k < half; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k];
                pow[k] = p;
                if (k >= minBin && k <= maxBin && p > maxP)
                {
                    maxP = p;
                    fundBin = k;
                }
            }

            // Parabolic interpolation around fundamental bin
            double fundHz = fundBin * binRes;
            if (fundBin > 1 && fundBin < half - 1)
            {
                double a = Math.Sqrt(Math.Max(1e-30, pow[fundBin - 1]));
                double b = Math.Sqrt(Math.Max(1e-30, pow[fundBin]));
                double c = Math.Sqrt(Math.Max(1e-30, pow[fundBin + 1]));
                double den = a - 2.0 * b + c;
                if (Math.Abs(den) > 1e-18)
                {
                    double delta = 0.5 * (a - c) / den;
                    if (Math.Abs(delta) < 1.0) fundHz = (fundBin + delta) * binRes;
                }
            }

            // Sum fundamental lobe (+/- 4 bins for 4-term Blackman-Harris window) and total in-band power
            double fundPow = 0.0;
            double totalBandPow = 0.0;
            for (int k = minBin; k <= maxBin; k++)
            {
                totalBandPow += pow[k];
                if (Math.Abs(k - fundBin) <= 4)
                    fundPow += pow[k];
            }

            bool hasSignal = rms > 1e-12 && fundPow > 1e-24;
            double harmPow = 0.0;
            if (hasSignal)
            {
                for (int h = 2; h <= 10; h++)
                {
                    int hBin = (int)Math.Round(fundBin * (double)h);
                    if (hBin > maxBin) break;
                    for (int k = Math.Max(minBin, hBin - 3); k <= Math.Min(maxBin, hBin + 3); k++)
                    {
                        if (Math.Abs(k - fundBin) > 4)
                            harmPow += pow[k];
                    }
                }
            }

            double noiseDistPow = Math.Max(0.0, totalBandPow - fundPow);
            double thdPct = hasSignal ? 100.0 * Math.Sqrt(harmPow / fundPow) : double.NaN;
            double thdnPct = hasSignal ? 100.0 * Math.Sqrt(noiseDistPow / fundPow) : double.NaN;
            double sinadDb = hasSignal && noiseDistPow > 1e-24
                ? 10.0 * Math.Log10(fundPow / noiseDistPow)
                : (hasSignal ? 120.0 : double.NaN);
            double enob = hasSignal && !double.IsNaN(sinadDb) ? (sinadDb - 1.76) / 6.02 : double.NaN;

            double yinHz = hasSignal ? LoudnessMeter.EstimatePitchYinHz(samples, sampleRateHz, 50.0, 2000.0) : double.NaN;

            return new AudioSignalMetrics
            {
                SampleRateHz = sampleRateHz,
                SampleCount = n,
                RmsLinear = rms,
                RmsDbfs = rmsDbfs,
                PeakLinear = peak,
                PeakDbfs = peakDbfs,
                CrestFactorDb = crestDb,
                Dbu = dbu,
                Dbv = dbv,
                FundamentalHz = hasSignal ? fundHz : double.NaN,
                YinPitchHz = yinHz,
                ThdPercent = thdPct,
                ThdPlusNoisePercent = thdnPct,
                SinadDb = sinadDb,
                Enob = enob,
                Summary = hasSignal
                    ? string.Format(CultureInfo.InvariantCulture,
                        "RMS={0:F2} dBFS ({1:F2} dBu) | Peak={2:F2} dBFS | Crest={3:F1} dB | f0={4:F1} Hz | THD={5:F4}% | THD+N={6:F4}% | SINAD={7:F1} dB (ENOB {8:F2})",
                        rmsDbfs, dbu, peakDbfs, crestDb, fundHz, thdPct, thdnPct, sinadDb, enob)
                    : string.Format(CultureInfo.InvariantCulture,
                        "SILENT / NO SIGNAL | RMS={0:F2} dBFS | Peak={1:F2} dBFS | THD=N/A | SINAD=N/A | ENOB=N/A",
                        rmsDbfs, peakDbfs)
            };
        }

        // ==================================================================
        // 2. STEREO PHASE CORRELATION, MID/SIDE & LISSAJOUS GONIOMETER
        // ==================================================================
        public static StereoCorrelationResult AnalyzeStereoCorrelation(double[] left, double[] right, int maxScatterPoints = 1200)
        {
            if (left == null || right == null || left.Length < 4 || right.Length < 4)
                throw new ArgumentException("Stereo channels must contain at least 4 samples.");

            int n = Math.Min(left.Length, right.Length);
            double sumLL = 0.0, sumRR = 0.0, sumLR = 0.0;
            double sumM2 = 0.0, sumS2 = 0.0;
            const double invSqrt2 = 0.7071067811865475;

            for (int i = 0; i < n; i++)
            {
                double l = left[i];
                double r = right[i];
                sumLL += l * l;
                sumRR += r * r;
                sumLR += l * r;
                double m = (l + r) * invSqrt2;
                double s = (l - r) * invSqrt2;
                sumM2 += m * m;
                sumS2 += s * s;
            }

            double denom = Math.Sqrt(sumLL * sumRR);
            double rho = denom > 1e-24 ? Math.Max(-1.0, Math.Min(1.0, sumLR / denom)) : 0.0;
            double lRms = Math.Sqrt(sumLL / n);
            double rRms = Math.Sqrt(sumRR / n);
            double mRms = Math.Sqrt(sumM2 / n);
            double sRms = Math.Sqrt(sumS2 / n);

            double lDb = lRms > 1e-15 ? 20.0 * Math.Log10(lRms) : -150.0;
            double rDb = rRms > 1e-15 ? 20.0 * Math.Log10(rRms) : -150.0;
            double mDb = mRms > 1e-15 ? 20.0 * Math.Log10(mRms) : -150.0;
            double sDb = sRms > 1e-15 ? 20.0 * Math.Log10(sRms) : -150.0;
            double balDb = (lRms > 1e-15 && rRms > 1e-15) ? 20.0 * Math.Log10(rRms / lRms) : 0.0;

            int take = Math.Min(n, Math.Max(64, maxScatterPoints));
            int step = Math.Max(1, n / take);
            var ptsL = new List<double>(take);
            var ptsR = new List<double>(take);
            for (int i = 0; i < n && ptsL.Count < take; i += step)
            {
                ptsL.Add(left[i]);
                ptsR.Add(right[i]);
            }

            return new StereoCorrelationResult
            {
                CorrelationRho = rho,
                LeftRmsDbfs = lDb,
                RightRmsDbfs = rDb,
                MidRmsDbfs = mDb,
                SideRmsDbfs = sDb,
                BalanceDb = balDb,
                LissajousL = ptsL.ToArray(),
                LissajousR = ptsR.ToArray(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Correlation rho={0:+0.000;-0.000;0.000} | L={1:F1} dBFS | R={2:F1} dBFS | Mid={3:F1} dBFS | Side={4:F1} dBFS | Bal={5:+0.00;-0.00;0.00} dB",
                    rho, lDb, rDb, mDb, sDb, balDb)
            };
        }

        // ==================================================================
        // 3. INTERMODULATION DISTORTION (SMPTE 60Hz+7kHz 4:1 & CCIF 19+20k)
        // ==================================================================
        public static ImdAnalysisResult AnalyzeImd(
            ImdTestMode mode,
            double sampleRateHz = 48000.0,
            double a2 = 0.008,
            double a3 = 0.025,
            double slewLimitVPerUs = 5.0)
        {
            if (!(sampleRateHz > 0.0)) sampleRateHz = 48000.0;
            if (mode == ImdTestMode.Ccif19k20k && sampleRateHz <= 42000.0) sampleRateHz = 48000.0;
            else if (sampleRateHz < 16000.0) sampleRateHz = 16000.0;
            const int nfft = 16384;

            double f1 = mode == ImdTestMode.Smpte60Hz7kHz ? 60.0 : 19000.0;
            double f2 = mode == ImdTestMode.Smpte60Hz7kHz ? 7000.0 : 20000.0;
            // Coherent bin alignment so spectral leakage is zero on Hann window
            f1 = Math.Round(f1 * nfft / sampleRateHz) * sampleRateHz / nfft;
            f2 = Math.Round(f2 * nfft / sampleRateHz) * sampleRateHz / nfft;

            double amp1 = mode == ImdTestMode.Smpte60Hz7kHz ? 0.64 : 0.42;
            double amp2 = mode == ImdTestMode.Smpte60Hz7kHz ? 0.16 : 0.42;

            var x = new double[nfft];
            for (int i = 0; i < nfft; i++)
            {
                double t = i / sampleRateHz;
                x[i] = amp1 * Math.Sin(2.0 * Math.PI * f1 * t) + amp2 * Math.Sin(2.0 * Math.PI * f2 * t);
            }

            // Apply memoryless nonlinearity + finite op-amp slew rate (in V/s for normalized +/-5V swing)
            var y = new double[nfft];
            double maxStep = Math.Max(0.01, slewLimitVPerUs) * 1e6 * (1.0 / 5.0) / sampleRateHz;
            double prev = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                double v = x[i] + a2 * x[i] * x[i] + a3 * x[i] * x[i] * x[i];
                double dv = v - prev;
                if (Math.Abs(dv) > maxStep) v = prev + Math.Sign(dv) * maxStep;
                prev = v;
                y[i] = v;
            }

            // Windowed FFT
            var win = new double[nfft];
            double wSum = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (nfft - 1)));
                win[i] = y[i] * w;
                wSum += w;
            }
            var re = new double[nfft];
            var im = new double[nfft];
            FftEngine.RealForward(win, re, im);

            int half = nfft / 2;
            var freqs = new double[half];
            var magDb = new double[half];
            double binHz = sampleRateHz / nfft;

            int bF1 = (int)Math.Round(f1 / binHz);
            int bF2 = (int)Math.Round(f2 / binHz);
            double ampF1 = 2.0 * Math.Sqrt(re[bF1] * re[bF1] + im[bF1] * im[bF1]) / wSum;
            double ampF2 = 2.0 * Math.Sqrt(re[bF2] * re[bF2] + im[bF2] * im[bF2]) / wSum;
            double refAmp = mode == ImdTestMode.Smpte60Hz7kHz ? Math.Max(1e-12, ampF2) : Math.Max(1e-12, ampF1 + ampF2);

            for (int k = 0; k < half; k++)
            {
                freqs[k] = k * binHz;
                double a = (k == 0 ? 1.0 : 2.0) * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / wSum;
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-8, a / Math.Max(ampF1, ampF2)));
            }

            // Collect IMD products
            double[] productFreqs;
            if (mode == ImdTestMode.Smpte60Hz7kHz)
            {
                productFreqs = new[]
                {
                    f2 - f1, f2 + f1,
                    f2 - 2.0 * f1, f2 + 2.0 * f1,
                    f2 - 3.0 * f1, f2 + 3.0 * f1
                };
            }
            else
            {
                productFreqs = new[]
                {
                    f2 - f1,            // 1 kHz difference tone (d2)
                    2.0 * f1 - f2,      // 18 kHz 3rd-order
                    2.0 * f2 - f1,      // 21 kHz 3rd-order
                    2.0 * (f2 - f1)     // 2 kHz
                };
            }

            double sumProdSq = 0.0;
            double domHz = productFreqs[0];
            double domDb = -160.0;
            for (int i = 0; i < productFreqs.Length; i++)
            {
                double pf = productFreqs[i];
                if (pf <= 0.0 || pf >= sampleRateHz * 0.49) continue;
                int b = (int)Math.Round(pf / binHz);
                if (b <= 0 || b >= half) continue;
                double a = 2.0 * Math.Sqrt(re[b] * re[b] + im[b] * im[b]) / wSum;
                sumProdSq += a * a;
                double db = 20.0 * Math.Log10(Math.Max(1e-8, a / refAmp));
                if (db > domDb)
                {
                    domDb = db;
                    domHz = pf;
                }
            }

            double imdPct = 100.0 * Math.Sqrt(sumProdSq) / refAmp;
            double imdDb = 20.0 * Math.Log10(Math.Max(1e-8, imdPct / 100.0));

            return new ImdAnalysisResult
            {
                Mode = mode,
                FreqHz = freqs,
                MagDbc = magDb,
                F1Hz = f1,
                F2Hz = f2,
                ImdPercent = imdPct,
                ImdDb = imdDb,
                DominantSpurHz = domHz,
                DominantSpurDbc = domDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0} ({1:F0} Hz + {2:F0} Hz) | IMD={3:F4}% ({4:F1} dB) | Worst spur @ {5:F0} Hz ({6:F1} dBc)",
                    mode == ImdTestMode.Smpte60Hz7kHz ? "SMPTE 4:1" : "CCIF 1:1",
                    f1, f2, imdPct, imdDb, domHz, domDb)
            };
        }

        // ==================================================================
        // 4. RIAA PHONO PREAMP CURVE & DIGITAL BIQUAD REALIZATION
        // ==================================================================
        public static RiaaAnalysisResult AnalyzeRiaaPhono(double sampleRateHz = 48000.0, bool includeIecSubsonic = false)
        {
            if (!(sampleRateHz > 0.0)) sampleRateHz = 48000.0;
            else if (sampleRateHz < 8000.0) sampleRateHz = 8000.0;

            const double tau1 = 3180e-6; // 50.05 Hz pole
            const double tau2 = 318e-6;  // 500.5 Hz zero
            const double tau3 = 75e-6;   // 2122.1 Hz pole
            const double tau4 = 7950e-6; // 20.02 Hz IEC subsonic pole

            Complex s1k = new Complex(0.0, 2.0 * Math.PI * 1000.0);
            Complex h1k = EvaluateRiaaAnalog(s1k, tau1, tau2, tau3, tau4, includeIecSubsonic);
            double normMag = h1k.Magnitude;

            // Bilinear-transformed digital biquad pair (pole-zero section + high-freq pole)
            // Using prewarped bilinear transform at f0 = 1000 Hz
            double t = 1.0 / sampleRateHz;
            // Analog H(s) = ((1 + s*tau2) / (1 + s*tau1)) * (1 / (1 + s*tau3))
            // Section 1: (1 + s*tau2)/(1 + s*tau1)
            double k = 2.0 / t;
            double b0_1 = (1.0 + k * tau2) / (1.0 + k * tau1);
            double b1_1 = (1.0 - k * tau2) / (1.0 + k * tau1);
            double a1_1 = (1.0 - k * tau1) / (1.0 + k * tau1);

            // Section 2: 1 / (1 + s*tau3) — matched pole-zero minimax refinement so 44.1/48k avoids bilinear Nyquist warping
            double p3 = Math.Exp(-1.0 / (sampleRateHz * tau3));
            double bz = 0.16;
            double w1k = 2.0 * Math.PI * 1000.0 / sampleRateHz;
            Complex z1k = Complex.Exp(new Complex(0.0, -w1k));
            Complex d1_1k = (b0_1 + b1_1 * z1k) / (1.0 + a1_1 * z1k);

            const int fitPts = 48;
            var fitZm = new Complex[fitPts];
            var fitD1Mag = new double[fitPts];
            var fitExDb = new double[fitPts];
            for (int i = 0; i < fitPts; i++)
            {
                double f = 20.0 * Math.Pow(20000.0 / 20.0, (double)i / (fitPts - 1));
                Complex s = new Complex(0.0, 2.0 * Math.PI * f);
                fitExDb[i] = 20.0 * Math.Log10(Math.Max(1e-9, (EvaluateRiaaAnalog(s, tau1, tau2, tau3, tau4, false) /
                    EvaluateRiaaAnalog(s1k, tau1, tau2, tau3, tau4, false)).Magnitude));
                Complex zm = Complex.Exp(new Complex(0.0, -2.0 * Math.PI * f / sampleRateHz));
                fitZm[i] = zm;
                fitD1Mag[i] = ((b0_1 + b1_1 * zm) / (1.0 + a1_1 * zm)).Magnitude;
            }
            double bestErrFit = double.MaxValue;
            double bestP3 = p3, bestBz = bz;
            double[] spans = { 0.08, 0.015, 0.002 };
            double[] steps = { 0.008, 0.0015, 0.0002 };
            for (int st = 0; st < spans.Length; st++)
            {
                double pCenter = bestP3, bCenter = bestBz;
                for (double pc = Math.Max(0.3, pCenter - spans[st]); pc <= Math.Min(0.995, pCenter + spans[st]); pc += steps[st])
                {
                    for (double bc = Math.Max(0.0, bCenter - spans[st]); bc <= Math.Min(0.75, bCenter + spans[st]); bc += steps[st])
                    {
                        double d1kMag = d1_1k.Magnitude * ((1.0 + bc * z1k) / (1.0 - pc * z1k)).Magnitude;
                        double worst = 0.0;
                        for (int i = 0; i < fitPts; i++)
                        {
                            double m = fitD1Mag[i] * ((1.0 + bc * fitZm[i]) / (1.0 - pc * fitZm[i])).Magnitude / d1kMag;
                            double e = Math.Abs(20.0 * Math.Log10(Math.Max(1e-9, m)) - fitExDb[i]);
                            if (e > worst) { worst = e; if (worst >= bestErrFit) break; }
                        }
                        if (worst < bestErrFit) { bestErrFit = worst; bestP3 = pc; bestBz = bc; }
                    }
                }
            }
            double b0_2 = 1.0;
            double b1_2 = bestBz;
            double a1_2 = -bestP3;

            // Normalize digital response at 1 kHz
            Complex d2_1k = (b0_2 + b1_2 * z1k) / (1.0 + a1_2 * z1k);
            Complex dTotal1k = d1_1k * d2_1k;
            if (includeIecSubsonic)
            {
                double b0_3 = (k * tau4) / (1.0 + k * tau4);
                double b1_3 = -(k * tau4) / (1.0 + k * tau4);
                double a1_3 = (1.0 - k * tau4) / (1.0 + k * tau4);
                dTotal1k *= (b0_3 + b1_3 * z1k) / (1.0 + a1_3 * z1k);
            }
            double digNorm = dTotal1k.Magnitude;

            const int nPts = 240;
            var freq = new double[nPts];
            var exactDb = new double[nPts];
            var digDb = new double[nPts];
            var invDb = new double[nPts];
            var errDb = new double[nPts];
            var phaseDeg = new double[nPts];

            double maxErr = 0.0;
            for (int i = 0; i < nPts; i++)
            {
                double f = 15.0 * Math.Pow(22000.0 / 15.0, (double)i / (nPts - 1));
                freq[i] = f;
                Complex s = new Complex(0.0, 2.0 * Math.PI * f);
                Complex h = EvaluateRiaaAnalog(s, tau1, tau2, tau3, tau4, includeIecSubsonic) / normMag;
                exactDb[i] = 20.0 * Math.Log10(Math.Max(1e-9, h.Magnitude));
                invDb[i] = -exactDb[i];
                phaseDeg[i] = h.Phase * 180.0 / Math.PI;

                double w = 2.0 * Math.PI * f / sampleRateHz;
                Complex zm1 = Complex.Exp(new Complex(0.0, -w));
                Complex hd = ((b0_1 + b1_1 * zm1) / (1.0 + a1_1 * zm1))
                           * ((b0_2 + b1_2 * zm1) / (1.0 + a1_2 * zm1));
                if (includeIecSubsonic)
                {
                    double b0_3 = (k * tau4) / (1.0 + k * tau4);
                    double b1_3 = -(k * tau4) / (1.0 + k * tau4);
                    double a1_3 = (1.0 - k * tau4) / (1.0 + k * tau4);
                    hd *= (b0_3 + b1_3 * zm1) / (1.0 + a1_3 * zm1);
                }
                digDb[i] = 20.0 * Math.Log10(Math.Max(1e-9, hd.Magnitude / digNorm));
                errDb[i] = digDb[i] - exactDb[i];
                if (f >= 20.0 && f <= 20000.0 && Math.Abs(errDb[i]) > maxErr)
                    maxErr = Math.Abs(errDb[i]);
            }

            return new RiaaAnalysisResult
            {
                FreqHz = freq,
                ExactPlaybackDb = exactDb,
                DigitalBiquadDb = digDb,
                InversePreEmphasisDb = invDb,
                ErrorDb = errDb,
                PhaseDeg = phaseDeg,
                MaxErrorDb20To20k = maxErr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RIAA{0} @ fs={1:F0} Hz | +19.3 dB @ 20 Hz, -19.6 dB @ 20 kHz | Digital Bilinear Max Error (20-20k) = {2:F3} dB",
                    includeIecSubsonic ? "+IEC(20Hz)" : " Standard", sampleRateHz, maxErr)
            };
        }

        private static Complex EvaluateRiaaAnalog(
            Complex s, double tau1, double tau2, double tau3, double tau4, bool iec)
        {
            Complex h = (1.0 + s * tau2) / ((1.0 + s * tau1) * (1.0 + s * tau3));
            if (iec) h *= (s * tau4) / (1.0 + s * tau4);
            return h;
        }

        // ==================================================================
        // 5. LINKWITZ-RILEY CROSSOVER (LR2 / LR4) & PARAMETRIC RBJ EQ
        // ==================================================================
        public static double[] DesignRbjEqBiquad(ParametricEqKind kind, double centerHz, double sampleRateHz, double q, double gainDb)
        {
            double w0 = 2.0 * Math.PI * Math.Max(5.0, Math.Min(sampleRateHz * 0.48, centerHz)) / sampleRateHz;
            double cosW = Math.Cos(w0);
            double sinW = Math.Sin(w0);
            double qSafe = Math.Max(0.1, q);
            double alpha = sinW / (2.0 * qSafe);
            double aLin = Math.Pow(10.0, gainDb / 40.0);

            double b0, b1, b2, a0, a1, a2;
            switch (kind)
            {
                case ParametricEqKind.Peaking:
                    b0 = 1.0 + alpha * aLin;
                    b1 = -2.0 * cosW;
                    b2 = 1.0 - alpha * aLin;
                    a0 = 1.0 + alpha / aLin;
                    a1 = -2.0 * cosW;
                    a2 = 1.0 - alpha / aLin;
                    break;
                case ParametricEqKind.LowShelf:
                {
                    double beta = Math.Sqrt(aLin) / qSafe;
                    double ap1 = aLin + 1.0, am1 = aLin - 1.0;
                    b0 = aLin * (ap1 - am1 * cosW + beta * sinW);
                    b1 = 2.0 * aLin * (am1 - ap1 * cosW);
                    b2 = aLin * (ap1 - am1 * cosW - beta * sinW);
                    a0 = ap1 + am1 * cosW + beta * sinW;
                    a1 = -2.0 * (am1 + ap1 * cosW);
                    a2 = ap1 + am1 * cosW - beta * sinW;
                    break;
                }
                case ParametricEqKind.HighShelf:
                {
                    double beta = Math.Sqrt(aLin) / qSafe;
                    double ap1 = aLin + 1.0, am1 = aLin - 1.0;
                    b0 = aLin * (ap1 + am1 * cosW + beta * sinW);
                    b1 = -2.0 * aLin * (am1 + ap1 * cosW);
                    b2 = aLin * (ap1 + am1 * cosW - beta * sinW);
                    a0 = ap1 - am1 * cosW + beta * sinW;
                    a1 = 2.0 * (am1 - ap1 * cosW);
                    a2 = ap1 - am1 * cosW - beta * sinW;
                    break;
                }
                default: // AllPass
                    b0 = 1.0 - alpha;
                    b1 = -2.0 * cosW;
                    b2 = 1.0 + alpha;
                    a0 = 1.0 + alpha;
                    a1 = -2.0 * cosW;
                    a2 = 1.0 - alpha;
                    break;
            }
            return new[] { b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0 };
        }

        public static CrossoverEqResult AnalyzeCrossoverAndEq(
            double sampleRateHz,
            double crossoverHz,
            bool lr4Order,
            ParametricEqKind eqKind,
            double eqFreqHz,
            double eqGainDb,
            double eqQ)
        {
            if (sampleRateHz < 8000.0) sampleRateHz = 48000.0;
            double fc = Math.Max(20.0, Math.Min(sampleRateHz * 0.45, crossoverHz));
            double qBut = 0.7071067811865475; // 1/sqrt(2)
            double qLr2 = 0.5;                // LR2 = two real poles (Q = 0.5)

            double[] lpBiquad = BiquadDesign.LowPass(fc, sampleRateHz, lr4Order ? qBut : qLr2);
            double[] hpBiquad = BiquadDesign.HighPass(fc, sampleRateHz, lr4Order ? qBut : qLr2);
            double[] eqBiquad = DesignRbjEqBiquad(eqKind, eqFreqHz, sampleRateHz, eqQ, eqGainDb);

            const int nPts = 240;
            var freq = new double[nPts];
            var lpDb = new double[nPts];
            var hpDb = new double[nPts];
            var sumDb = new double[nPts];
            var eqDb = new double[nPts];
            var eqPh = new double[nPts];

            double worstSumAtFc = 0.0;
            for (int i = 0; i < nPts; i++)
            {
                double f = 20.0 * Math.Pow((sampleRateHz * 0.48) / 20.0, (double)i / (nPts - 1));
                freq[i] = f;
                double w = 2.0 * Math.PI * f / sampleRateHz;

                Complex hLp = EvalBiquad(lpBiquad, w);
                Complex hHp = EvalBiquad(hpBiquad, w);
                if (lr4Order)
                {
                    // LR4 = cascaded pair of 2nd-order Butterworths -> in-phase summation!
                    hLp = hLp * hLp;
                    hHp = hHp * hHp;
                }
                else
                {
                    // LR2 needs polarity inversion on HP for flat sum (0 dB allpass)
                    hHp = -hHp;
                }
                Complex hSum = hLp + hHp;
                Complex hEq = EvalBiquad(eqBiquad, w);

                lpDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, hLp.Magnitude));
                hpDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, hHp.Magnitude));
                sumDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, hSum.Magnitude));
                eqDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, hEq.Magnitude));
                eqPh[i] = hEq.Phase * 180.0 / Math.PI;

                if (Math.Abs(sumDb[i]) > Math.Abs(worstSumAtFc))
                    worstSumAtFc = sumDb[i];
            }

            return new CrossoverEqResult
            {
                FreqHz = freq,
                LowPassDb = lpDb,
                HighPassDb = hpDb,
                ComplexSumDb = sumDb,
                EqMagDb = eqDb,
                EqPhaseDeg = eqPh,
                SumRippleAtFcDb = worstSumAtFc,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Linkwitz-Riley {0} @ {1:F0} Hz (Max Sum Deviation = {2:+0.000;-0.000;0.000} dB) | EQ: {3} {4:F0} Hz {5:+0.0;-0.0;0.0} dB Q={6:F2}",
                    lr4Order ? "LR4 (24 dB/oct)" : "LR2 (12 dB/oct, HP inv)",
                    fc, worstSumAtFc, eqKind, eqFreqHz, eqGainDb, eqQ)
            };
        }

        private static Complex EvalBiquad(double[] c, double w)
        {
            Complex z1 = Complex.Exp(new Complex(0.0, -w));
            Complex z2 = z1 * z1;
            return (c[0] + c[1] * z1 + c[2] * z2) / (1.0 + c[3] * z1 + c[4] * z2);
        }

        // ==================================================================
        // 6. FARINA EXPONENTIAL SINE SWEEP (ESS) DECONVOLUTION
        // ==================================================================
        public static FarinaEssResult RunFarinaEssDeconvolution(
            double sampleRateHz = 48000.0,
            double fStartHz = 50.0,
            double fEndHz = 16000.0,
            double sweepSec = 0.65,
            double a2 = 0.018,
            double a3 = 0.012,
            double rt60TargetSec = 0.25)
        {
            if (sampleRateHz < 16000.0) sampleRateHz = 48000.0;
            fStartHz = Math.Max(20.0, fStartHz);
            fEndHz = Math.Min(sampleRateHz * 0.45, Math.Max(fStartHz * 2.0, fEndHz));
            sweepSec = Math.Max(0.25, Math.Min(2.0, sweepSec));

            int nSweep = (int)Math.Round(sweepSec * sampleRateHz);
            double l = sweepSec / Math.Log(fEndHz / fStartHz);
            double w1 = 2.0 * Math.PI * fStartHz;

            var x = new double[nSweep];
            var inv = new double[nSweep];
            int fade = Math.Min(nSweep / 12, (int)(0.015 * sampleRateHz));
            for (int i = 0; i < nSweep; i++)
            {
                double t = i / sampleRateHz;
                double s = Math.Sin(w1 * l * (Math.Exp(t / l) - 1.0));
                double env = 1.0;
                if (i < fade) env = 0.5 * (1.0 - Math.Cos(Math.PI * i / fade));
                else if (i >= nSweep - fade) env = 0.5 * (1.0 - Math.Cos(Math.PI * (nSweep - 1 - i) / fade));
                x[i] = env * s;
            }
            for (int i = 0; i < nSweep; i++)
            {
                double tInv = i / sampleRateHz;
                inv[i] = x[nSweep - 1 - i] * Math.Exp(-tInv / l);
            }

            // Pass through weakly-nonlinear DUT + simple 2-tap room reflection decay
            int irTail = (int)(0.18 * sampleRateHz);
            var y = new double[nSweep + irTail];
            int d1 = (int)(0.012 * sampleRateHz);
            int d2 = (int)(0.028 * sampleRateHz);
            double g1 = 0.35 * Math.Exp(-6.9 * 0.012 / Math.Max(0.05, rt60TargetSec));
            double g2 = 0.20 * Math.Exp(-6.9 * 0.028 / Math.Max(0.05, rt60TargetSec));

            for (int i = 0; i < nSweep; i++)
            {
                double xi = x[i];
                double nl = xi + a2 * xi * xi + a3 * xi * xi * xi;
                y[i] += nl;
                if (i + d1 < y.Length) y[i + d1] += g1 * nl;
                if (i + d2 < y.Length) y[i + d2] += g2 * nl;
            }

            // Linear convolution of y with inv via FFT
            int nConv = FftEngine.NextPowerOfTwo(y.Length + inv.Length);
            var yRe = new double[nConv];
            var yIm = new double[nConv];
            var fRe = new double[nConv];
            var fIm = new double[nConv];
            Array.Copy(y, yRe, y.Length);
            Array.Copy(inv, fRe, inv.Length);
            FftEngine.Forward(yRe, yIm);
            FftEngine.Forward(fRe, fIm);
            for (int k = 0; k < nConv; k++)
            {
                double rr = yRe[k] * fRe[k] - yIm[k] * fIm[k];
                double ii = yRe[k] * fIm[k] + yIm[k] * fRe[k];
                yRe[k] = rr;
                yIm[k] = ii;
            }
            FftEngine.Inverse(yRe, yIm);

            // Linear IR sits at index t0 = nSweep - 1; harmonic distortion sits at t0 - L*ln(k)*fs
            int t0 = nSweep - 1;
            int preWindow = Math.Min(t0 - 10, (int)(l * Math.Log(3.6) * sampleRateHz) + 256);
            int postWindow = Math.Min(nConv - t0 - 1, (int)(0.16 * sampleRateHz));
            int totalPts = preWindow + postWindow + 1;

            var timeSec = new double[totalPts];
            var deconvDb = new double[totalPts];
            var linearIr = new double[postWindow + 1];

            double linPeak = 1e-12;
            for (int j = 0; j <= postWindow; j++)
            {
                double v = yRe[t0 + j];
                linearIr[j] = v;
                if (Math.Abs(v) > linPeak) linPeak = Math.Abs(v);
            }

            for (int i = 0; i < totalPts; i++)
            {
                int idx = t0 - preWindow + i;
                timeSec[i] = (idx - t0) / sampleRateHz;
                double v = Math.Abs(yRe[idx]) / linPeak;
                deconvDb[i] = 20.0 * Math.Log10(Math.Max(1e-6, v));
            }

            double h2Offset = -l * Math.Log(2.0);
            double h3Offset = -l * Math.Log(3.0);
            double h2Peak = MeasureLocalPeakDb(yRe, t0 + (int)Math.Round(h2Offset * sampleRateHz), 48, linPeak);
            double h3Peak = MeasureLocalPeakDb(yRe, t0 + (int)Math.Round(h3Offset * sampleRateHz), 48, linPeak);

            RoomAcousticsResult room = RoomAcoustics.Analyze(linearIr, sampleRateHz);

            return new FarinaEssResult
            {
                TimeSec = timeSec,
                DeconvolvedDb = deconvDb,
                LinearIr = linearIr,
                LinearPeakDb = 20.0 * Math.Log10(linPeak),
                H2OffsetSec = h2Offset,
                H2PeakDbc = h2Peak,
                H3OffsetSec = h3Offset,
                H3PeakDbc = h3Peak,
                RoomMetrics = room,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Farina ESS ({0:F0} Hz..{1:F0} Hz, {2:F2}s) | H2 @ {3:F3}s = {4:F1} dBc | H3 @ {5:F3}s = {6:F1} dBc | C80={7} dB",
                    fStartHz, fEndHz, sweepSec, h2Offset, h2Peak, h3Offset, h3Peak,
                    double.IsNaN(room.C80Db) ? "N/A" : room.C80Db.ToString("F1", CultureInfo.InvariantCulture))
            };
        }

        private static double MeasureLocalPeakDb(double[] arr, int centerIdx, int halfWin, double refPeak)
        {
            double pk = 1e-12;
            int start = Math.Max(0, centerIdx - halfWin);
            int end = Math.Min(arr.Length - 1, centerIdx + halfWin);
            for (int i = start; i <= end; i++)
            {
                double a = Math.Abs(arr[i]);
                if (a > pk) pk = a;
            }
            return 20.0 * Math.Log10(Math.Max(1e-6, pk / refPeak));
        }

        // ==================================================================
        // 7. DIGITAL DITHER & 2ND-ORDER NOISE SHAPING
        // ==================================================================
        public static DitherNoiseShapingResult AnalyzeDitherAndNoiseShaping(
            double sampleRateHz = 48000.0,
            int targetBits = 12,
            double signalFreqHz = 997.0,
            double signalLevelDbfs = -54.0)
        {
            if (sampleRateHz < 16000.0) sampleRateHz = 48000.0;
            targetBits = Math.Max(4, Math.Min(20, targetBits));
            const int nfft = 8192;

            double fTone = Math.Round(signalFreqHz * nfft / sampleRateHz) * sampleRateHz / nfft;
            if (fTone <= 0.0) fTone = sampleRateHz * 0.02;
            double amp = Math.Pow(10.0, signalLevelDbfs / 20.0);
            double lsb = 1.0 / (1 << (targetBits - 1));

            var src = new double[nfft];
            var qTrunc = new double[nfft];
            var qTpdf = new double[nfft];
            var qShaped = new double[nfft];

            var rng = new Random(1337); // deterministic repeatable PRNG
            // 5-tap Psychoacoustic Audio-Band Noise Shaper (Lipshitz-Vanderkooy style: pushes error above 16 kHz)
            double[] nsCoeffs = { 1.2577, -1.2040, 0.8934, -0.5257, 0.1424 };
            var nsHist = new double[5];

            for (int i = 0; i < nfft; i++)
            {
                double t = i / sampleRateHz;
                double x = amp * Math.Sin(2.0 * Math.PI * fTone * t);
                src[i] = x;

                // 1) Plain Mid-Tread Rounding (Truncation/Quantization without dither)
                qTrunc[i] = Math.Round(x / lsb) * lsb;

                // 2) TPDF Dither (+/- 1 LSB triangular PDF)
                double dither = (rng.NextDouble() + rng.NextDouble() - 1.0) * lsb;
                qTpdf[i] = Math.Round((x + dither) / lsb) * lsb;

                // 3) 5th-order Psychoacoustic Noise Shaping
                double pred = nsCoeffs[0] * nsHist[0] + nsCoeffs[1] * nsHist[1]
                            + nsCoeffs[2] * nsHist[2] + nsCoeffs[3] * nsHist[3]
                            + nsCoeffs[4] * nsHist[4];
                double u = x - pred;
                double dither2 = (rng.NextDouble() + rng.NextDouble() - 1.0) * lsb;
                double yq = Math.Round((u + dither2) / lsb) * lsb;
                double err = yq - u; // quantization + dither error fed back
                nsHist[4] = nsHist[3];
                nsHist[3] = nsHist[2];
                nsHist[2] = nsHist[1];
                nsHist[1] = nsHist[0];
                nsHist[0] = err;
                qShaped[i] = yq;
            }

            double[] fGrid;
            double[] specTrunc = ComputeSpectrumDbfs(qTrunc, sampleRateHz, out fGrid);
            double[] specTpdf = ComputeSpectrumDbfs(qTpdf, sampleRateHz, out fGrid);
            double[] specShaped = ComputeSpectrumDbfs(qShaped, sampleRateHz, out fGrid);

            double snrTrunc = ComputeSnrAgainstReferenceDb(src, qTrunc);
            double snrTpdf = ComputeSnrAgainstReferenceDb(src, qTpdf);
            double snrShaped = ComputeSnrAgainstReferenceDb(src, qShaped);
            double snrShapedA = ComputeAWeightedSnrDb(src, qShaped, sampleRateHz);

            double thdTrunc = AnalyzeSignalMetrics(qTrunc, sampleRateHz).ThdPercent;
            double thdTpdf = AnalyzeSignalMetrics(qTpdf, sampleRateHz).ThdPercent;
            double thdShaped = AnalyzeSignalMetrics(qShaped, sampleRateHz).ThdPercent;

            return new DitherNoiseShapingResult
            {
                FreqHz = fGrid,
                TruncatedSpecDbfs = specTrunc,
                TpdfSpecDbfs = specTpdf,
                NoiseShapedSpecDbfs = specShaped,
                TruncSnrDb = snrTrunc,
                TpdfSnrDb = snrTpdf,
                ShapedSnrDb = snrShaped,
                ShapedAWeightedSnrDb = snrShapedA,
                TruncThdPercent = thdTrunc,
                TpdfThdPercent = thdTpdf,
                ShapedThdPercent = thdShaped,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0}-bit Quant @ {1:F0} dBFS | Trunc THD={2:F2}% (SNR={3:F1} dB) | TPDF THD={4:F2}% (SNR={5:F1} dB) | Shaped A-wt SNR={6:F1} dB",
                    targetBits, signalLevelDbfs, thdTrunc, snrTrunc, thdTpdf, snrTpdf, snrShapedA)
            };
        }

        private static double[] ComputeSpectrumDbfs(double[] x, double fs, out double[] freqHz)
        {
            int nfft = x.Length;
            var wBuf = new double[nfft];
            double wSum = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (nfft - 1)));
                wBuf[i] = x[i] * w;
                wSum += w;
            }
            var re = new double[nfft];
            var im = new double[nfft];
            FftEngine.RealForward(wBuf, re, im);
            int half = nfft / 2;
            freqHz = new double[half];
            var db = new double[half];
            for (int k = 0; k < half; k++)
            {
                freqHz[k] = k * fs / nfft;
                double amp = (k == 0 ? 1.0 : 2.0) * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / wSum;
                db[k] = 20.0 * Math.Log10(Math.Max(1e-8, amp));
            }
            return db;
        }

        private static double ComputeSnrAgainstReferenceDb(double[] refSig, double[] testSig)
        {
            double pSig = 0.0, pNoise = 0.0;
            for (int i = 0; i < refSig.Length; i++)
            {
                pSig += refSig[i] * refSig[i];
                double e = testSig[i] - refSig[i];
                pNoise += e * e;
            }
            return pNoise > 1e-24 && pSig > 1e-24 ? 10.0 * Math.Log10(pSig / pNoise) : 140.0;
        }

        private static double ComputeAWeightedSnrDb(double[] refSig, double[] testSig, double fs)
        {
            int n = refSig.Length;
            var err = new double[n];
            double pSig = 0.0;
            for (int i = 0; i < n; i++)
            {
                pSig += refSig[i] * refSig[i];
                err[i] = testSig[i] - refSig[i];
            }
            var re = new double[n];
            var im = new double[n];
            FftEngine.RealForward(err, re, im);
            double weightedNoisePow = 0.0;
            double binHz = fs / n;
            for (int k = 1; k < n / 2; k++)
            {
                double f = k * binHz;
                if (f < 20.0 || f > 16000.0) continue;
                double wDb = AudioWeighting.AGainDb(f);
                double wLin2 = Math.Pow(10.0, wDb / 10.0);
                double binPow = 2.0 * (re[k] * re[k] + im[k] * im[k]) / ((double)n * n);
                weightedNoisePow += binPow * wLin2;
            }
            double meanSigPow = pSig / n;
            return weightedNoisePow > 1e-24 && meanSigPow > 1e-24
                ? 10.0 * Math.Log10(meanSigPow / weightedNoisePow)
                : 140.0;
        }

        // ==================================================================
        // 8. DYNAMIC RANGE COMPRESSOR / LIMITER
        // ==================================================================
        public static CompressorResult SimulateCompressor(
            double sampleRateHz = 48000.0,
            double thresholdDbfs = -18.0,
            double ratio = 4.0,
            double kneeDb = 6.0,
            double attackMs = 5.0,
            double releaseMs = 80.0,
            double makeupDb = 4.0)
        {
            if (sampleRateHz < 8000.0) sampleRateHz = 48000.0;
            ratio = Math.Max(1.0, Math.Min(100.0, ratio));
            kneeDb = Math.Max(0.0, Math.Min(24.0, kneeDb));
            attackMs = Math.Max(0.1, attackMs);
            releaseMs = Math.Max(1.0, releaseMs);

            // Static I/O transfer curve (-60..0 dBFS)
            const int sPts = 121;
            var sIn = new double[sPts];
            var sOut = new double[sPts];
            for (int i = 0; i < sPts; i++)
            {
                double xDb = -60.0 + 0.5 * i;
                sIn[i] = xDb;
                sOut[i] = ComputeStaticCompressorOutDb(xDb, thresholdDbfs, ratio, kneeDb) + makeupDb;
            }

            // Time-domain stepped burst (quiet -> loud transient -> quiet release tail)
            double durSec = 0.40;
            int n = (int)Math.Round(durSec * sampleRateHz);
            int plotPts = 400;
            int step = Math.Max(1, n / plotPts);

            double alphaAtt = Math.Exp(-1.0 / (attackMs * 1e-3 * sampleRateHz));
            double alphaRel = Math.Exp(-1.0 / (releaseMs * 1e-3 * sampleRateHz));
            double envDb = -60.0;

            var tOut = new List<double>(plotPts + 2);
            var inEnv = new List<double>(plotPts + 2);
            var outEnv = new List<double>(plotPts + 2);
            var grDb = new List<double>(plotPts + 2);
            double maxGr = 0.0;

            for (int i = 0; i < n; i++)
            {
                double t = i / sampleRateHz;
                double burstDb = (t >= 0.08 && t < 0.22) ? -3.0 : -32.0;
                double burstAmp = Math.Pow(10.0, burstDb / 20.0);
                double x = burstAmp * Math.Sin(2.0 * Math.PI * 1000.0 * t);

                double levelDb = Math.Max(-90.0, 20.0 * Math.Log10(Math.Max(1e-5, Math.Abs(x))));
                // Peak-envelope follower in dB domain
                double coeff = levelDb > envDb ? alphaAtt : alphaRel;
                envDb = coeff * envDb + (1.0 - coeff) * levelDb;

                double targetOutDb = ComputeStaticCompressorOutDb(envDb, thresholdDbfs, ratio, kneeDb);
                double gainRed = targetOutDb - envDb; // <= 0 dB
                double outLevelDb = burstDb + gainRed + makeupDb;
                if (gainRed < maxGr) maxGr = gainRed;

                if (i % step == 0)
                {
                    tOut.Add(t);
                    inEnv.Add(burstDb);
                    outEnv.Add(outLevelDb);
                    grDb.Add(gainRed);
                }
            }

            return new CompressorResult
            {
                StaticInDbfs = sIn,
                StaticOutDbfs = sOut,
                TimeSec = tOut.ToArray(),
                InputEnvDbfs = inEnv.ToArray(),
                OutputEnvDbfs = outEnv.ToArray(),
                GainReductionDb = grDb.ToArray(),
                MaxGainReductionDb = Math.Abs(maxGr),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Thresh={0:F1} dBFS | Ratio={1:F1}:1 | Knee={2:F1} dB | Att={3:F1} ms | Rel={4:F0} ms | Makeup={5:+0.0;-0.0;0.0} dB | Max GR={6:F1} dB",
                    thresholdDbfs, ratio, kneeDb, attackMs, releaseMs, makeupDb, Math.Abs(maxGr))
            };
        }

        private static double ComputeStaticCompressorOutDb(double inDb, double threshDb, double ratio, double kneeDb)
        {
            if (kneeDb <= 0.001)
            {
                return inDb <= threshDb ? inDb : threshDb + (inDb - threshDb) / ratio;
            }
            double halfKnee = kneeDb * 0.5;
            if (inDb < threshDb - halfKnee) return inDb;
            if (inDb > threshDb + halfKnee) return threshDb + (inDb - threshDb) / ratio;
            double d = inDb - threshDb + halfKnee;
            return inDb + ((1.0 / ratio) - 1.0) * (d * d) / (2.0 * kneeDb);
        }

        private static int HighestPowerOfTwoAtMost(int n)
        {
            int p = 1;
            while (p * 2 <= n) p *= 2;
            return p;
        }
    }
}
