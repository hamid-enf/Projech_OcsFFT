// =====================================================================
// ENF OcsFFT — Core / Signals / DspLabAdvancedEngine.cs
// ---------------------------------------------------------------------
// Advanced R&D capabilities for DSP Lab:
//   1. Spec-Driven Filter Order Estimator (Kaiser, Equiripple Herrmann/
//      Bellanger, Butterworth, Chebyshev I/II, Elliptic)
//   2. Filter Fixed-Point Hardware Bit-Growth (L1/L2 norms) & IIR
//      Quantized Pole-Radius Stability Analyzer
//   3. Xilinx Vivado XFFT Butterfly Scaling Schedule (SCALE_SCH)
//      Stage-by-Stage Simulator & Auto-Optimizer
//   4. Goertzel / TSDFT Off-Grid Tone Inspector & Window Scalloping Loss
//   5. End-to-End DSP Sandbox Pipeline (Source -> Noise/Jitter -> ADC Q
//      -> Filter -> Output Q -> FFT + SINAD/ENOB/SFDR/THD+N)
//   6. One-Click Engineering HTML Lab Report Exporter
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class FilterSpecEstimate
    {
        public int KaiserTaps;
        public double KaiserBeta;
        public int EquirippleTaps;
        public int ButterworthOrder;
        public int ChebyshevOrder;
        public int EllipticOrder;
        public string Summary;
    }

    public sealed class FilterHardwareMetrics
    {
        public double L1Norm;
        public double L2Norm;
        public int WorstCaseBitGrowth;
        public int MinSafeAccumulatorBits;
        public double DcGainDb;
        public double MaxFloatPoleRadius;
        public double MaxQuantPoleRadius;
        public bool IsQuantizedStable;
        public string Recommendation;
    }

    public sealed class XfftScaleScheduleResult
    {
        public int Nfft;
        public int Stages;
        public int WordBits;
        public int[] StageShifts = new int[0];
        public double[] StageMaxAbs = new double[0];
        public bool[] StageOverflow = new bool[0];
        public int OverflowCount;
        public int ScaleSchMask;
        public string ScaleSchRadix4Text;
        public double ScaledSqnrDb;
        public double UnscaledSqnrDb;
        public double BfpSqnrDb;
        public string Summary;
    }

    public sealed class GoertzelToneResult
    {
        public double TargetHz;
        public double SampleRateHz;
        public int Length;
        public double Magnitude;
        public double MagnitudeDb;
        public double PhaseDeg;
        public int NearestFftBin;
        public double NearestFftBinHz;
        public double FftRectMagDb;
        public double FftHannMagDb;
        public double FftBhMagDb;
        public double FftFlatTopMagDb;
        public double RectScallopingLossDb;
        public double HannScallopingLossDb;
        public double FlatTopErrorDb;
    }

    public sealed class SandboxPipelineConfig
    {
        public int SourceKind;       // 0=Tone, 1=TwoTone, 2=Chirp, 3=Square
        public double SampleRateHz = 48000.0;
        public int SampleCount = 2048;
        public double Freq1Hz = 2500.0;
        public double Freq2Hz = 11000.0;
        public double Amplitude = 0.8;
        public double NoiseRms = 0.002;
        public double JitterPicosec = 0.0;
        public int InputAdcBits = 12;
        public bool SaturateAdc = true;
        public bool ApplyActiveFilter = true;
        public int OutputBits = 16;
        public WindowKind FftWindow = WindowKind.BlackmanHarris;
    }

    public sealed class SandboxPipelineResult
    {
        public double[] TimeSeconds = new double[0];
        public double[] CleanSignal = new double[0];
        public double[] NoisyAdcSignal = new double[0];
        public double[] ProcessedSignal = new double[0];
        public double[] FreqHz = new double[0];
        public double[] CleanSpectrumDb = new double[0];
        public double[] ProcessedSpectrumDb = new double[0];
        public double SinadDb;
        public double ThdPlusNDb;
        public double SfdrDb;
        public double EnobBits;
        public double RmsError;
    }

    public static class DspLabAdvancedEngine
    {
        // ==============================================================
        // 1. SPEC-DRIVEN FILTER ORDER ESTIMATOR
        // ==============================================================
        public static FilterSpecEstimate EstimateFilterSpecOrder(
            FilterPassType passType,
            double fPass1Hz,
            double fStop1Hz,
            double fPass2Hz,
            double fStop2Hz,
            double passRippleDb,
            double stopAttenDb,
            double fsHz)
        {
            if (!(fsHz > 0.0)) throw new ArgumentOutOfRangeException("fsHz");
            passRippleDb = Math.Max(1e-4, Math.Min(6.0, passRippleDb));
            stopAttenDb = Math.Max(10.0, Math.Min(140.0, stopAttenDb));

            double df = Math.Abs(fStop1Hz - fPass1Hz);
            if (passType == FilterPassType.BandPass || passType == FilterPassType.BandStop)
            {
                double df2 = Math.Abs(fStop2Hz - fPass2Hz);
                if (df2 > 1e-6) df = Math.Min(df, df2);
            }
            df = Math.Max(fsHz * 1e-4, df);
            double dw = 2.0 * Math.PI * df / fsHz;

            // Kaiser window formula (Oppenheim & Schafer)
            double beta = 0.0;
            if (stopAttenDb > 50.0) beta = 0.1102 * (stopAttenDb - 8.7);
            else if (stopAttenDb >= 21.0) beta = 0.5842 * Math.Pow(stopAttenDb - 21.0, 0.4) + 0.07886 * (stopAttenDb - 21.0);
            int kaiserTaps = (int)Math.Ceiling((stopAttenDb - 7.95) / (2.285 * dw)) + 1;
            if ((kaiserTaps & 1) == 0) kaiserTaps++;
            kaiserTaps = Math.Max(5, Math.Min(1025, kaiserTaps));

            // Herrmann / Bellanger Equiripple FIR tap estimate
            double dp = (Math.Pow(10.0, passRippleDb / 20.0) - 1.0) / (Math.Pow(10.0, passRippleDb / 20.0) + 1.0);
            dp = Math.Max(1e-7, dp);
            double ds = Math.Pow(10.0, -stopAttenDb / 20.0);
            double dInf = (-10.0 * Math.Log10(dp * ds) - 13.0) / (14.6 * (df / fsHz));
            int eqTaps = (int)Math.Ceiling(dInf) + 1;
            if ((eqTaps & 1) == 0) eqTaps++;
            eqTaps = Math.Max(5, Math.Min(1025, eqTaps));

            // IIR digital prewarped transition ratio
            double fLow = Math.Min(fPass1Hz, fStop1Hz);
            double fHigh = Math.Max(fPass1Hz, fStop1Hz);
            double wp = Math.Tan(Math.PI * Math.Min(0.49, Math.Max(1e-4, fLow / fsHz)));
            double ws = Math.Tan(Math.PI * Math.Min(0.495, Math.Max(2e-4, fHigh / fsHz)));
            double kRatio = Math.Max(1.001, ws / Math.Max(1e-9, wp));
            double ep = Math.Sqrt(Math.Pow(10.0, passRippleDb / 10.0) - 1.0);
            double es = Math.Sqrt(Math.Pow(10.0, stopAttenDb / 10.0) - 1.0);
            double dRatio = Math.Max(1.01, es / Math.Max(1e-9, ep));

            int bwOrder = Math.Max(1, Math.Min(16, (int)Math.Ceiling(Math.Log10(dRatio) / Math.Log10(kRatio))));
            int chebOrder = Math.Max(1, Math.Min(16, (int)Math.Ceiling(Acosh(dRatio) / Acosh(kRatio))));
            // Elliptic order approximation (usually ~0.4x..0.6x Chebyshev)
            int ellipOrder = Math.Max(1, Math.Min(12, (int)Math.Ceiling(chebOrder * 0.58)));

            string summary = string.Format(CultureInfo.InvariantCulture,
                "df={0:0.#} Hz | Kaiser={1} taps (beta={2:F2}) | Equiripple={3} taps | Butter N={4} | Cheb N={5} | Elliptic N={6}",
                df, kaiserTaps, beta, eqTaps, bwOrder, chebOrder, ellipOrder);

            return new FilterSpecEstimate
            {
                KaiserTaps = kaiserTaps,
                KaiserBeta = beta,
                EquirippleTaps = eqTaps,
                ButterworthOrder = bwOrder,
                ChebyshevOrder = chebOrder,
                EllipticOrder = ellipOrder,
                Summary = summary
            };
        }

        // ==============================================================
        // 2. FILTER HARDWARE BIT-GROWTH & POLE STABILITY ANALYZER
        // ==============================================================
        public static FilterHardwareMetrics AnalyzeFilterHardware(
            double[] firTaps,
            SosFilter floatSos,
            SosFilter quantSos,
            double[] customB,
            double[] customA,
            int inputBits,
            int coeffBits)
        {
            double[] imp;
            if (firTaps != null && firTaps.Length > 0)
            {
                imp = firTaps;
            }
            else if (floatSos != null)
            {
                var d = new double[512];
                d[0] = 1.0;
                imp = floatSos.Apply(d);
            }
            else if (customB != null && customA != null)
            {
                var d = new double[512];
                d[0] = 1.0;
                imp = RationalFilter.Apply(d, customB, customA);
            }
            else
            {
                imp = new[] { 1.0 };
            }

            double l1 = 0.0, l2Sq = 0.0, dcSum = 0.0;
            for (int i = 0; i < imp.Length; i++)
            {
                l1 += Math.Abs(imp[i]);
                l2Sq += imp[i] * imp[i];
                dcSum += imp[i];
            }
            double l2 = Math.Sqrt(l2Sq);
            int bitGrowth = Math.Max(0, (int)Math.Ceiling(Math.Log(Math.Max(1.0, l1), 2.0)));
            int minAccum = Math.Max(1, inputBits) + Math.Max(1, coeffBits) + bitGrowth;
            double dcDb = Math.Abs(dcSum) > 1e-12 ? 20.0 * Math.Log10(Math.Abs(dcSum)) : -120.0;

            double maxFloatR = 0.0, maxQuantR = 0.0;
            bool quantStable = true;
            if (floatSos != null) maxFloatR = MaxSosPoleRadius(floatSos);
            if (quantSos != null)
            {
                maxQuantR = MaxSosPoleRadius(quantSos);
                quantStable = maxQuantR < 0.999999;
            }

            var rec = new StringBuilder();
            rec.AppendFormat(CultureInfo.InvariantCulture,
                "Truncated 512-sample L1={0:F3} -> LOWER BOUND growth=+{1} bits (NOT a safe accumulator bound: {2} bits for {3}b in + {4}b coeff). ",
                l1, bitGrowth, minAccum, inputBits, coeffBits);
            if (floatSos != null)
            {
                rec.AppendFormat(CultureInfo.InvariantCulture,
                    "IIR max |p|: float={0:F5}, quant={1:F5} ({2}).",
                    maxFloatR, quantSos != null ? maxQuantR : maxFloatR,
                    quantStable ? "STABLE" : "UNSTABLE under quantization!");
            }
            else if (customA != null && customA.Length > 1)
            {
                quantStable = false; // no pole/realization proof is available
                rec.Append("Custom IIR denominator: stability NOT EVALUATED; truncated impulse is not a proof.");
            }
            else
            {
                rec.Append("Finite FIR: BIBO-stable; accumulator bound follows the full impulse.");
            }

            return new FilterHardwareMetrics
            {
                L1Norm = l1,
                L2Norm = l2,
                WorstCaseBitGrowth = bitGrowth,
                MinSafeAccumulatorBits = minAccum,
                DcGainDb = dcDb,
                MaxFloatPoleRadius = maxFloatR,
                MaxQuantPoleRadius = maxQuantR,
                IsQuantizedStable = quantStable,
                Recommendation = rec.ToString()
            };
        }

        // ==============================================================
        // 3. VIVADO XFFT BUTTERFLY SCALING SCHEDULE SIMULATOR
        // ==============================================================
        public static XfftScaleScheduleResult SimulateXfftScaleSchedule(
            double[] inputRe,
            double[] inputIm,
            int wordBits,
            bool isInverse,
            int[] customStageShifts = null)
        {
            if (inputRe == null || inputRe.Length < 8)
                throw new ArgumentException("Input must have at least 8 samples.", "inputRe");
            int n = FftEngine.IsPowerOfTwo(inputRe.Length) ? inputRe.Length : FftEngine.NextPowerOfTwo(inputRe.Length);
            int stages = 0;
            int tmp = n;
            while (tmp > 1) { stages++; tmp >>= 1; }
            wordBits = Math.Max(8, Math.Min(31, wordBits));

            var inReN = new double[n];
            var inImN = new double[n];
            Array.Copy(inputRe, inReN, Math.Min(n, inputRe.Length));
            if (inputIm != null) Array.Copy(inputIm, inImN, Math.Min(n, inputIm.Length));

            // Ideal floating-point reference
            var idealRe = (double[])inReN.Clone();
            var idealIm = (double[])inImN.Clone();
            if (isInverse) FftEngine.Inverse(idealRe, idealIm);
            else FftEngine.Forward(idealRe, idealIm);

            // Auto-optimize stage shifts if none supplied: shift whenever butterfly stage peak exceeds 0.49
            int[] shifts = new int[stages];
            if (customStageShifts != null)
            {
                if (customStageShifts.Length != stages)
                    throw new ArgumentException("SCALE_SCH requires one shift per radix-2 stage.", "customStageShifts");
                for (int i = 0; i < stages; i++)
                    if (customStageShifts[i] < 0 || customStageShifts[i] > 2)
                        throw new ArgumentException("Each butterfly shift must be 0..2; no silent mask/truncation.", "customStageShifts");
                Array.Copy(customStageShifts, shifts, stages);
            }
            else
            {
                shifts = OptimizeStageShifts(inReN, inImN, n, stages, wordBits, isInverse);
            }

            double[] stagePeaks;
            bool[] stageOvf;
            double[] scRe, scIm;
            RunFixedPointRadix2(inReN, inImN, n, stages, wordBits, isInverse, shifts, out scRe, out scIm, out stagePeaks, out stageOvf);

            int totalShift = 0;
            int ovfCount = 0;
            for (int s = 0; s < stages; s++)
            {
                totalShift += shifts[s];
                if (stageOvf[s]) ovfCount++;
            }
            double compGain = Math.Pow(2.0, totalShift) * (isInverse ? (1.0 / n) : 1.0);
            double scaledSqnr = ComputeComplexSqnrDb(idealRe, idealIm, scRe, scIm, compGain);

            // Compare Unscaled (all shifts = 0)
            var zeroShifts = new int[stages];
            double[] uPeaks;
            bool[] uOvf;
            double[] uRe, uIm;
            RunFixedPointRadix2(inReN, inImN, n, stages, wordBits, isInverse, zeroShifts, out uRe, out uIm, out uPeaks, out uOvf);
            double unscaledSqnr = ComputeComplexSqnrDb(idealRe, idealIm, uRe, uIm, isInverse ? (1.0 / n) : 1.0);

            // Compare Block Floating Point (true per-stage block exponent normalization)
            double[] bRe, bIm;
            int bfpNetShift;
            RunBlockFloatingPointRadix2(inReN, inImN, n, stages, wordBits, isInverse, out bRe, out bIm, out bfpNetShift);
            double bfpSqnr = ComputeComplexSqnrDb(idealRe, idealIm, bRe, bIm, Math.Pow(2.0, bfpNetShift) * (isInverse ? (1.0 / n) : 1.0));

            // Pack into Vivado Radix-4 / Radix-2 2-bit-per-pair SCALE_SCH format (LSB = stage 0)
            int mask = 0;
            var pairList = new List<int>();
            for (int s = 0; s < stages; s += 2)
            {
                int pairShift = shifts[s] + (s + 1 < stages ? shifts[s + 1] : 0);
                if (pairShift > 3 || pairShift < 0)
                    throw new ArgumentException("SCALE_SCH pair cannot fit its two-bit field (sum must be 0..3).");
                pairList.Add(pairShift);
                mask |= pairShift << s;
            }
            pairList.Reverse();
            string r4Text = "[" + string.Join(" ", pairList) + "]";

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Vivado SCALE_SCH={0} (0x{1:X}) | Overflow stages={2} | Scaled SQNR={3:F1} dB vs Unscaled={4:F1} dB vs BFP={5:F1} dB",
                r4Text, mask, ovfCount, scaledSqnr, unscaledSqnr, bfpSqnr);

            return new XfftScaleScheduleResult
            {
                Nfft = n,
                Stages = stages,
                WordBits = wordBits,
                StageShifts = shifts,
                StageMaxAbs = stagePeaks,
                StageOverflow = stageOvf,
                OverflowCount = ovfCount,
                ScaleSchMask = mask,
                ScaleSchRadix4Text = r4Text,
                ScaledSqnrDb = scaledSqnr,
                UnscaledSqnrDb = unscaledSqnr,
                BfpSqnrDb = bfpSqnr,
                Summary = summary
            };
        }

        // ==============================================================
        // 4. GOERTZEL / TSDFT & WINDOW SCALLOPING LOSS INSPECTOR
        // ==============================================================
        public static GoertzelToneResult ComputeGoertzelAndScalloping(
            double[] samples,
            double sampleRateHz,
            double targetHz)
        {
            if (samples == null || samples.Length < 16)
                throw new ArgumentException("Need at least 16 samples.", "samples");
            if (!(sampleRateHz > 0.0) || !(targetHz > 0.0) || targetHz >= sampleRateHz * 0.5)
                throw new ArgumentOutOfRangeException("targetHz");

            int n = samples.Length;
            double omega = 2.0 * Math.PI * targetHz / sampleRateHz;
            double coeff = 2.0 * Math.Cos(omega);
            double s1 = 0.0, s2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                double s0 = samples[i] + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            double zRe = s1 - s2 * Math.Cos(omega);
            double zIm = s2 * Math.Sin(omega);
            // Multiply by e^{-j*omega*(N-1)} so Goertzel matches DFT X(w) = sum x[n] e^{-j*w*n}
            double rotAngle = omega * (n - 1);
            double cRot = Math.Cos(rotAngle);
            double sRot = Math.Sin(rotAngle);
            double re = zRe * cRot + zIm * sRot;
            double im = zIm * cRot - zRe * sRot;
            double mag = 2.0 * Math.Sqrt(re * re + im * im) / n;
            double magDb = mag > 1e-12 ? 20.0 * Math.Log10(mag) : -120.0;
            double phDeg = Math.Atan2(im, re) * (180.0 / Math.PI);

            int nfft = FftEngine.IsPowerOfTwo(n) ? n : FftEngine.NextPowerOfTwo(n);
            int nearestBin = Math.Max(1, Math.Min(nfft / 2 - 1, (int)Math.Round(targetHz * nfft / sampleRateHz)));
            double binHz = nearestBin * sampleRateHz / nfft;

            double rectDb = MeasureFftBinDb(samples, nfft, nearestBin, WindowKind.Rect);
            double hannDb = MeasureFftBinDb(samples, nfft, nearestBin, WindowKind.Hann);
            double bhDb = MeasureFftBinDb(samples, nfft, nearestBin, WindowKind.BlackmanHarris);
            double flatDb = MeasureFftBinDb(samples, nfft, nearestBin, WindowKind.FlatTop);

            return new GoertzelToneResult
            {
                TargetHz = targetHz,
                SampleRateHz = sampleRateHz,
                Length = n,
                Magnitude = mag,
                MagnitudeDb = magDb,
                PhaseDeg = phDeg,
                NearestFftBin = nearestBin,
                NearestFftBinHz = binHz,
                FftRectMagDb = rectDb,
                FftHannMagDb = hannDb,
                FftBhMagDb = bhDb,
                FftFlatTopMagDb = flatDb,
                RectScallopingLossDb = rectDb - magDb,
                HannScallopingLossDb = hannDb - magDb,
                FlatTopErrorDb = flatDb - magDb
            };
        }

        // ==============================================================
        // 5. END-TO-END DSP SANDBOX PIPELINE
        // ==============================================================
        public static SandboxPipelineResult RunSandboxPipeline(
            SandboxPipelineConfig cfg,
            double[] firTaps,
            SosFilter sos,
            double[] customB,
            double[] customA)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            int n = FftEngine.IsPowerOfTwo(cfg.SampleCount)
                ? Math.Max(64, Math.Min(16384, cfg.SampleCount))
                : FftEngine.NextPowerOfTwo(Math.Max(64, Math.Min(8192, cfg.SampleCount)));
            double fs = Math.Max(100.0, cfg.SampleRateHz);
            double dt = 1.0 / fs;

            var time = new double[n];
            var clean = new double[n];
            var noisy = new double[n];
            var rng = new Random(42);

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                time[i] = t;
                double jt = cfg.JitterPicosec > 0.0 ? (cfg.JitterPicosec * 1e-12 * NextGaussian(rng)) : 0.0;
                double tj = t + jt;
                double val;
                if (cfg.SourceKind == 1)
                {
                    val = 0.65 * cfg.Amplitude * Math.Sin(2.0 * Math.PI * cfg.Freq1Hz * tj)
                        + 0.35 * cfg.Amplitude * Math.Sin(2.0 * Math.PI * cfg.Freq2Hz * tj);
                }
                else if (cfg.SourceKind == 2)
                {
                    double f0 = Math.Max(20.0, cfg.Freq1Hz);
                    double f1 = Math.Min(fs * 0.45, Math.Max(f0 * 2.0, cfg.Freq2Hz));
                    double tot = n * dt;
                    double k = Math.Log(f1 / f0) / Math.Max(tot, 1e-9);
                    val = cfg.Amplitude * Math.Sin(2.0 * Math.PI * f0 * (Math.Abs(k) < 1e-9 ? tj : (Math.Exp(k * tj) - 1.0) / k));
                }
                else if (cfg.SourceKind == 3)
                {
                    val = Math.Sin(2.0 * Math.PI * cfg.Freq1Hz * tj) >= 0.0 ? cfg.Amplitude : -cfg.Amplitude;
                }
                else
                {
                    val = cfg.Amplitude * Math.Sin(2.0 * Math.PI * cfg.Freq1Hz * tj);
                }
                clean[i] = val;
                noisy[i] = val + cfg.NoiseRms * NextGaussian(rng);
            }

            // Input ADC quantization
            double[] qIn = QuantizeArray(noisy, cfg.InputAdcBits, cfg.SaturateAdc);

            // Optional active filter stage
            double[] filtered;
            if (cfg.ApplyActiveFilter)
            {
                if (firTaps != null && firTaps.Length > 0) filtered = FilterVerifier.RunReference(firTaps, qIn);
                else if (sos != null) filtered = FilterVerifier.RunReference(sos, qIn);
                else if (customB != null && customA != null) filtered = RationalFilter.Apply(qIn, customB, customA);
                else filtered = qIn;
            }
            else
            {
                filtered = qIn;
            }

            // Output fixed-point quantization
            double[] proc = QuantizeArray(filtered, cfg.OutputBits, cfg.SaturateAdc);

            double sumErr2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = proc[i] - clean[i];
                sumErr2 += d * d;
            }

            int bins = n / 2 + 1;
            var freqHz = new double[bins];
            for (int k = 0; k < bins; k++) freqHz[k] = k * fs / n;

            double[] cleanSpecDb = ComputeWindowedDb(clean, n, cfg.FftWindow);
            var procRe = new double[n];
            var procIm = new double[n];
            double cg = WindowFunctions.CoherentGain(cfg.FftWindow, n, null);
            for (int i = 0; i < n; i++)
                procRe[i] = proc[i] * WindowFunctions.Value(cfg.FftWindow, i, n) / Math.Max(1e-9, cg);
            FftEngine.Forward(procRe, procIm);

            var procSpecDb = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double scale = (k == 0 || k == n / 2) ? (1.0 / n) : (2.0 / n);
                double mag = Math.Sqrt(procRe[k] * procRe[k] + procIm[k] * procIm[k]) * scale;
                procSpecDb[k] = mag > 1e-12 ? 20.0 * Math.Log10(mag) : -140.0;
            }

            var oneSidedRe = new double[bins];
            var oneSidedIm = new double[bins];
            Array.Copy(procRe, oneSidedRe, bins);
            Array.Copy(procIm, oneSidedIm, bins);
            ThdPlusNResult thd = DistortionMetrics.ThdPlusNAnalyze(oneSidedRe, oneSidedIm, fs, cfg.FftWindow, null);
            SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(oneSidedRe, oneSidedIm, fs, cfg.FftWindow, null);
            double enob = (thd.SinadDb - 1.76) / 6.02;

            return new SandboxPipelineResult
            {
                TimeSeconds = time,
                CleanSignal = clean,
                NoisyAdcSignal = qIn,
                ProcessedSignal = proc,
                FreqHz = freqHz,
                CleanSpectrumDb = cleanSpecDb,
                ProcessedSpectrumDb = procSpecDb,
                SinadDb = thd.SinadDb,
                ThdPlusNDb = thd.ThdPlusNDb,
                SfdrDb = sfdr.SfdrDb,
                EnobBits = enob,
                RmsError = Math.Sqrt(sumErr2 / n)
            };
        }

        // ==============================================================
        // 6. ONE-CLICK ENGINEERING HTML LAB REPORT
        // ==============================================================
        public static string BuildHtmlLabReport(
            string circuitMetricsText,
            string componentFitText,
            string filterSummaryText,
            string filterHwText,
            string verifyReportText,
            string xfftReportText,
            string scaleSchSummaryText,
            string sandboxSummaryText)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\" />");
            sb.AppendLine("<title>ENF Instrument Studio — DSP Lab Engineering Report</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI',Roboto,sans-serif;background:#101218;color:#e6eaf2;margin:28px;line-height:1.45;}");
            sb.AppendLine("h1{color:#4fc3f7;border-bottom:2px solid #263248;padding-bottom:8px;margin-bottom:4px;}");
            sb.AppendLine(".sub{color:#94a3b8;font-size:13px;margin-bottom:22px;}");
            sb.AppendLine(".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(420px,1fr));gap:16px;}");
            sb.AppendLine(".card{background:#181c26;border:1px solid #283044;border-radius:8px;padding:14px 16px;}");
            sb.AppendLine(".card h2{margin:0 0 8px 0;font-size:15px;color:#81d4fa;letter-spacing:.3px;}");
            sb.AppendLine("pre{background:#0d1017;border:1px solid #22293a;border-radius:5px;padding:10px;white-space:pre-wrap;font-family:Consolas,monospace;font-size:12px;color:#cbd5e1;margin:6px 0;}");
            sb.AppendLine("</style></head><body>");
            sb.AppendLine("<h1>ENF Instrument Studio — Unified DSP Lab Engineering Report</h1>");
            sb.AppendLine("<div class=\"sub\">Generated " + WebUtility.HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)) + "</div>");
            sb.AppendLine("<div class=\"grid\">");

            AppendCard(sb, "1. Analog Circuit Lab 3D (RC / RL / RLC Sim & HIL)", circuitMetricsText, componentFitText);
            AppendCard(sb, "2. Digital Filter Design & Hardware Bit-Growth", filterSummaryText, filterHwText);
            AppendCard(sb, "3. Vivado Filter Round-Trip Verification", verifyReportText, null);
            AppendCard(sb, "4. Vivado XFFT, SCALE_SCH & Goertzel", xfftReportText, scaleSchSummaryText);
            AppendCard(sb, "5. DSP Sandbox End-to-End Pipeline", sandboxSummaryText, null);

            sb.AppendLine("</div></body></html>");
            return sb.ToString();
        }

        private static void AppendCard(StringBuilder sb, string title, string primary, string secondary)
        {
            sb.AppendLine("<div class=\"card\">");
            sb.AppendLine("<h2>" + WebUtility.HtmlEncode(title) + "</h2>");
            sb.AppendLine("<pre>" + WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(primary) ? "(no run yet)" : primary.Trim()) + "</pre>");
            if (!string.IsNullOrWhiteSpace(secondary))
                sb.AppendLine("<pre>" + WebUtility.HtmlEncode(secondary.Trim()) + "</pre>");
            sb.AppendLine("</div>");
        }

        // ---- Internal numerical helpers ----
        private static double Acosh(double x)
        {
            if (x < 1.0) return 0.0;
            return Math.Log(x + Math.Sqrt(x * x - 1.0));
        }

        private static double MaxSosPoleRadius(SosFilter sos)
        {
            double maxR = 0.0;
            for (int s = 0; s < sos.SectionCount; s++)
            {
                double a0 = sos.Sos[s, 3];
                double a1 = sos.Sos[s, 4] / (Math.Abs(a0) > 1e-18 ? a0 : 1.0);
                double a2 = sos.Sos[s, 5] / (Math.Abs(a0) > 1e-18 ? a0 : 1.0);
                double disc = a1 * a1 - 4.0 * a2;
                if (disc >= 0.0)
                {
                    double sq = Math.Sqrt(disc);
                    maxR = Math.Max(maxR, Math.Abs((-a1 + sq) * 0.5));
                    maxR = Math.Max(maxR, Math.Abs((-a1 - sq) * 0.5));
                }
                else
                {
                    maxR = Math.Max(maxR, Math.Sqrt(Math.Abs(a2)));
                }
            }
            return maxR;
        }

        private static int[] OptimizeStageShifts(double[] inRe, double[] inIm, int n, int stages, int wordBits, bool isInverse)
        {
            var shifts = new int[stages];
            var re = (double[])inRe.Clone();
            var im = (double[])inIm.Clone();
            BitReverseInPlace(re, im, n);
            double qScale = Math.Pow(2.0, wordBits - 1);
            double sign = isInverse ? 1.0 : -1.0;

            for (int s = 0; s < stages; s++)
            {
                int half = 1 << s;
                int step = half << 1;
                double stepPeak = 0.0;
                for (int k = 0; k < n; k += step)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double ang = sign * 2.0 * Math.PI * j / step;
                        double wr = Math.Cos(ang), wi = Math.Sin(ang);
                        int a = k + j, b = a + half;
                        double tr = re[b] * wr - im[b] * wi;
                        double ti = re[b] * wi + im[b] * wr;
                        double uRe = re[a] + tr, uIm = im[a] + ti;
                        double vRe = re[a] - tr, vIm = im[a] - ti;
                        stepPeak = Math.Max(stepPeak, Math.Max(Math.Max(Math.Abs(uRe), Math.Abs(uIm)), Math.Max(Math.Abs(vRe), Math.Abs(vIm))));
                    }
                }
                int shift = stepPeak >= 1.92 ? 2 : (stepPeak >= 0.96 ? 1 : 0);
                shifts[s] = shift;
                double div = shift == 2 ? 0.25 : (shift == 1 ? 0.5 : 1.0);
                for (int k = 0; k < n; k += step)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double ang = sign * 2.0 * Math.PI * j / step;
                        double wr = Math.Cos(ang), wi = Math.Sin(ang);
                        int a = k + j, b = a + half;
                        double tr = re[b] * wr - im[b] * wi;
                        double ti = re[b] * wi + im[b] * wr;
                        double uRe = (re[a] + tr) * div, uIm = (im[a] + ti) * div;
                        double vRe = (re[a] - tr) * div, vIm = (im[a] - ti) * div;
                        re[a] = Math.Round(ClampUnit(uRe) * qScale) / qScale;
                        im[a] = Math.Round(ClampUnit(uIm) * qScale) / qScale;
                        re[b] = Math.Round(ClampUnit(vRe) * qScale) / qScale;
                        im[b] = Math.Round(ClampUnit(vIm) * qScale) / qScale;
                    }
                }
            }
            return shifts;
        }

        private static void RunBlockFloatingPointRadix2(
            double[] inRe, double[] inIm, int n, int stages, int wordBits, bool isInverse,
            out double[] outRe, out double[] outIm, out int netBlockShift)
        {
            outRe = (double[])inRe.Clone();
            outIm = (double[])inIm.Clone();
            BitReverseInPlace(outRe, outIm, n);
            double qScale = Math.Pow(2.0, wordBits - 1);
            double sign = isInverse ? 1.0 : -1.0;
            netBlockShift = 0;

            for (int s = 0; s < stages; s++)
            {
                int half = 1 << s;
                int step = half << 1;
                double stepPeak = 0.0;
                for (int k = 0; k < n; k += step)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double ang = sign * 2.0 * Math.PI * j / step;
                        double wr = Math.Cos(ang), wi = Math.Sin(ang);
                        int a = k + j, b = a + half;
                        double tr = outRe[b] * wr - outIm[b] * wi;
                        double ti = outRe[b] * wi + outIm[b] * wr;
                        double uRe = outRe[a] + tr, uIm = outIm[a] + ti;
                        double vRe = outRe[a] - tr, vIm = outIm[a] - ti;
                        stepPeak = Math.Max(stepPeak, Math.Max(Math.Max(Math.Abs(uRe), Math.Abs(uIm)), Math.Max(Math.Abs(vRe), Math.Abs(vIm))));
                    }
                }

                // True BFP stage exponent: shift right (positive) to prevent overflow up to 1+sqrt(2),
                // or shift left (negative) when signal magnitude is below 0.48 to preserve dynamic range.
                int expShift = 0;
                if (stepPeak >= 1.92) expShift = 2;
                else if (stepPeak >= 0.96) expShift = 1;
                else if (stepPeak > 1e-12 && stepPeak < 0.48)
                {
                    int up = (int)Math.Floor(Math.Log(0.95 / stepPeak, 2.0));
                    if (up > 0) expShift = -Math.Min(up, wordBits - 2);
                }
                netBlockShift += expShift;
                double scale = Math.Pow(2.0, -expShift);

                for (int k = 0; k < n; k += step)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double ang = sign * 2.0 * Math.PI * j / step;
                        double wr = Math.Cos(ang), wi = Math.Sin(ang);
                        int a = k + j, b = a + half;
                        double tr = outRe[b] * wr - outIm[b] * wi;
                        double ti = outRe[b] * wi + outIm[b] * wr;
                        double uRe = (outRe[a] + tr) * scale, uIm = (outIm[a] + ti) * scale;
                        double vRe = (outRe[a] - tr) * scale, vIm = (outIm[a] - ti) * scale;
                        outRe[a] = Math.Round(ClampUnit(uRe) * qScale) / qScale;
                        outIm[a] = Math.Round(ClampUnit(uIm) * qScale) / qScale;
                        outRe[b] = Math.Round(ClampUnit(vRe) * qScale) / qScale;
                        outIm[b] = Math.Round(ClampUnit(vIm) * qScale) / qScale;
                    }
                }
            }
        }

        private static void RunFixedPointRadix2(
            double[] inRe, double[] inIm, int n, int stages, int wordBits, bool isInverse, int[] shifts,
            out double[] outRe, out double[] outIm, out double[] stagePeaks, out bool[] stageOvf)
        {
            outRe = (double[])inRe.Clone();
            outIm = (double[])inIm.Clone();
            BitReverseInPlace(outRe, outIm, n);
            stagePeaks = new double[stages];
            stageOvf = new bool[stages];
            double qScale = Math.Pow(2.0, wordBits - 1);
            double sign = isInverse ? 1.0 : -1.0;

            for (int s = 0; s < stages; s++)
            {
                int half = 1 << s;
                int step = half << 1;
                double div = shifts[s] > 0 ? Math.Pow(0.5, shifts[s]) : 1.0;
                double pk = 0.0;
                bool ovf = false;
                for (int k = 0; k < n; k += step)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double ang = sign * 2.0 * Math.PI * j / step;
                        double wr = Math.Cos(ang), wi = Math.Sin(ang);
                        int a = k + j, b = a + half;
                        double tr = outRe[b] * wr - outIm[b] * wi;
                        double ti = outRe[b] * wi + outIm[b] * wr;
                        double uRe = (outRe[a] + tr) * div, uIm = (outIm[a] + ti) * div;
                        double vRe = (outRe[a] - tr) * div, vIm = (outIm[a] - ti) * div;
                        double localMax = Math.Max(Math.Max(Math.Abs(uRe), Math.Abs(uIm)), Math.Max(Math.Abs(vRe), Math.Abs(vIm)));
                        if (localMax > pk) pk = localMax;
                        if (localMax >= 1.0) ovf = true;
                        outRe[a] = Math.Round(ClampUnit(uRe) * qScale) / qScale;
                        outIm[a] = Math.Round(ClampUnit(uIm) * qScale) / qScale;
                        outRe[b] = Math.Round(ClampUnit(vRe) * qScale) / qScale;
                        outIm[b] = Math.Round(ClampUnit(vIm) * qScale) / qScale;
                    }
                }
                stagePeaks[s] = pk;
                stageOvf[s] = ovf;
            }
        }

        private static void BitReverseInPlace(double[] re, double[] im, int n)
        {
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m) { j -= m; m >>= 1; }
                j += m;
            }
        }

        private static double ClampUnit(double v)
        {
            if (v > 0.999999) return 0.999999;
            if (v < -1.0) return -1.0;
            return v;
        }

        private static double ComputeComplexSqnrDb(double[] refRe, double[] refIm, double[] testRe, double[] testIm, double gain)
        {
            double sRef = 0.0, sErr = 0.0;
            for (int i = 0; i < refRe.Length; i++)
            {
                sRef += refRe[i] * refRe[i] + refIm[i] * refIm[i];
                double er = testRe[i] * gain - refRe[i];
                double ei = testIm[i] * gain - refIm[i];
                sErr += er * er + ei * ei;
            }
            return sErr > 1e-24 ? 10.0 * Math.Log10(Math.Max(sRef, 1e-24) / sErr) : 160.0;
        }

        private static double MeasureFftBinDb(double[] samples, int nfft, int bin, WindowKind win)
        {
            var re = new double[nfft];
            var im = new double[nfft];
            int copy = Math.Min(nfft, samples.Length);
            double cg = WindowFunctions.CoherentGain(win, nfft, null);
            for (int i = 0; i < copy; i++)
                re[i] = samples[i] * WindowFunctions.Value(win, i, nfft) / Math.Max(1e-9, cg);
            FftEngine.Forward(re, im);
            double scale = (bin == 0 || bin == nfft / 2) ? (1.0 / nfft) : (2.0 / nfft);
            double mag = Math.Sqrt(re[bin] * re[bin] + im[bin] * im[bin]) * scale;
            return mag > 1e-12 ? 20.0 * Math.Log10(mag) : -140.0;
        }

        private static double[] QuantizeArray(double[] x, int bits, bool saturate)
        {
            bits = Math.Max(2, Math.Min(31, bits));
            double levels = Math.Pow(2.0, bits - 1);
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                long q = (long)Math.Round(x[i] * levels);
                long maxQ = (long)levels - 1;
                long minQ = -(long)levels;
                if (saturate)
                {
                    if (q > maxQ) q = maxQ;
                    if (q < minQ) q = minQ;
                }
                else
                {
                    long mod = (long)levels * 2;
                    q = ((q - minQ) % mod + mod) % mod + minQ;
                }
                y[i] = q / levels;
            }
            return y;
        }

        private static double[] ComputeWindowedDb(double[] x, int nfft, WindowKind win)
        {
            var re = new double[nfft];
            var im = new double[nfft];
            double cg = WindowFunctions.CoherentGain(win, nfft, null);
            for (int i = 0; i < nfft; i++)
                re[i] = x[i] * WindowFunctions.Value(win, i, nfft) / Math.Max(1e-9, cg);
            FftEngine.Forward(re, im);
            int bins = nfft / 2 + 1;
            var db = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double scale = (k == 0 || k == nfft / 2) ? (1.0 / nfft) : (2.0 / nfft);
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * scale;
                db[k] = mag > 1e-12 ? 20.0 * Math.Log10(mag) : -140.0;
            }
            return db;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = 1.0 - rng.NextDouble();
            double u2 = 1.0 - rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }
    }
}
