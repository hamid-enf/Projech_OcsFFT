// =====================================================================
// ENF OcsFFT — Core / Signals / FpgaMixedSignalEngine.cs
// ---------------------------------------------------------------------
// Advanced FPGA DSP IP & Mixed-Signal Verification Engines:
//   1. CIC Decimator/Interpolator + Compensation FIR Designer (Vivado cic_compiler_0)
//   2. Halfband FIR Designer (50% multiplier savings)
//   3. DDS / NCO Phase Truncation & SFDR Simulator (Vivado dds_compiler_0)
//   4. CORDIC Fixed-Point Rotation / Vectoring Lab (Vivado cordic_0)
//   5. IIR Fixed-Point Structure Comparison: DF-I vs DF-II vs TDF-II
//   6. Mixed-Signal Sampling, Aliasing, ADC Quantization & ZOH Lab
//   7. Quantization Error Histogram & STFT Waterfall Matrix Builder
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class CicDesignConfig
    {
        public int StagesN = 4;               // 1..8
        public int RateChangeR = 16;          // 2..256
        public int DifferentialDelayM = 1;    // 1 or 2
        public int InputBits = 16;            // 8..24
        public bool IsInterpolator = false;
        public double SampleRateHz = 1000000.0;
        public double PassbandEdgeHz = 12000.0;
        public int CompFirTaps = 31;          // odd 11..127
    }

    public sealed class CicDesignResult
    {
        public int StagesN;
        public int RateChangeR;
        public int DifferentialDelayM;
        public int InputBits;
        public int BitGrowth;
        public int FullOutputBits;
        public double DcGain;
        public double DroopAtPassbandDb;
        public double CompensatedRippleDb;
        public double[] CompFirTaps = new double[0];
        public double[] FreqHz = new double[0];
        public double[] CicMagDb = new double[0];
        public double[] CompMagDb = new double[0];
        public double[] CascadeMagDb = new double[0];
        public string CompCoeText = string.Empty;
        public string Summary = string.Empty;
    }

    public sealed class HalfbandFirResult
    {
        public int OrderEven;
        public int TotalTaps;
        public int NonZeroTaps;
        public double MultiplierSavingsPct;
        public double[] Taps = new double[0];
        public double[] FreqNorm = new double[0];
        public double[] MagDb = new double[0];
        public string Summary = string.Empty;
    }

    public sealed class DdsConfig
    {
        public double ClockHz = 100000000.0;   // 100 MHz
        public double OutputFreqHz = 7100000.0; // non-power-of-two spurs
        public int PhaseAccBits = 28;          // B_acc
        public int LutAddrBits = 10;           // P (truncated phase bits)
        public int OutputBits = 14;            // amplitude bits
        public bool UsePhaseDither = false;
        public bool UseTaylorCorrection = false;
        public int SampleCount = 2048;
    }

    public sealed class DdsSimResult
    {
        public long PhaseIncrementWord;
        public double ActualOutputFreqHz;
        /// <summary>No defensible closed-form prediction for this combined
        /// phase truncation, optional dither/Taylor, and output quantizer.
        /// Kept for compatibility; NaN means unavailable.</summary>
        public double PredictedSfdrDbc;
        /// <summary>Windowed peak-bin/spur-bin estimate from simulated
        /// samples, not a hardware measurement or leakage-free SFDR.</summary>
        public double MeasuredSfdrDbc;
        public double SnrDb;
        public double ThdDb;
        public double EnobBits;
        public double[] TimeSamples = new double[0];
        public double[] IdealSamples = new double[0];
        public double[] FreqHz = new double[0];
        public double[] SpectrumDb = new double[0];
        public string Summary = string.Empty;
    }

    public sealed class CordicConfig
    {
        public bool IsVectoring = false;       // false=Rotation (cos/sin), true=Vectoring (mag/atan2)
        public int Iterations = 14;            // 4..24
        public double InputAngleDeg = 37.5;
        public double InputX = 0.75;
        public double InputY = 0.55;
        public int DataBits = 16;
    }

    public sealed class CordicSimResult
    {
        public double OutX;
        public double OutY;
        public double OutAngleDeg;
        public double TrueX;
        public double TrueY;
        public double TrueAngleDeg;
        public double AngleErrorDeg;
        public double MagErrorPct;
        public double CordicGainKn;
        public double[] IterAxis = new double[0];
        public double[] AngleErrorVsIterDeg = new double[0];
        public double[] MagErrorVsIterPct = new double[0];
        public string Summary = string.Empty;
    }

    public sealed class IirStructureRow
    {
        public string StructureName = string.Empty;
        public double SnrDb;
        public double MaxAbsError;
        public long InternalOverflows;
        public double[] Output = new double[0];
    }

    public sealed class IirStructureComparisonResult
    {
        public double[] FloatReference = new double[0];
        public IirStructureRow DirectFormI = new IirStructureRow();
        public IirStructureRow DirectFormII = new IirStructureRow();
        public IirStructureRow TransposedDirectFormII = new IirStructureRow();
        public string Summary = string.Empty;
    }

    public sealed class MixedSignalConfig
    {
        public double SignalFreqHz = 6500.0;
        public double SignalFreq2Hz = 1200.0;
        public double SampleRateHz = 10000.0;
        public int AdcBits = 8;
        public bool UseAntiAliasing = false;
        public double AntiAliasCutoffHz = 4500.0;
        public bool UseReconFilter = true;
        public double ReconCutoffHz = 4500.0;
        public double DurationMs = 5.0;
    }

    public sealed class MixedSignalResult
    {
        public double[] TimeAnalogS = new double[0];
        public double[] AnalogInputV = new double[0];
        public double[] AntiAliasedV = new double[0];
        public double[] SampleTimeS = new double[0];
        public double[] SampledQuantizedV = new double[0];
        public double[] ZohWaveformV = new double[0];
        public double[] ReconstructedV = new double[0];
        public double[] SpecFreqHz = new double[0];
        public double[] AnalogSpecDb = new double[0];
        public double[] SampledSpecDb = new double[0];
        public double[] ReconstructedSpecDb = new double[0];
        public double AliasedFreqHz;
        public bool IsAliased;
        public double TheoreticalSqnrDb;
        public double MeasuredSinadDb;
        public double EffectiveEnob;
        public double ZohDroopAtSignalDb;
        public string Summary = string.Empty;
    }

    public sealed class ErrorHistogramResult
    {
        public double[] BinCenters = new double[0];
        public double[] Counts = new double[0];
        public double Mean;
        public double StdDev;
        public double PeakAbs;
        public double RmsError;
        public double ClippedFractionPct;
        public string Summary = string.Empty;
    }

    public sealed class StftHeatmapResult
    {
        public double[,] PowerDb = new double[0, 0];
        public double TimeStepSeconds;
        public double FreqStepHz;
        public double MinDb;
        public double MaxDb;
        public int Frames;
        public int Bins;
    }

    public sealed class DdcChainConfig
    {
        public double FsInHz = 10000000.0;
        public double CarrierPlusToneHz = 2490000.0;
        public double InterfererHz = 3250000.0;
        public double NcoFreqHz = 2450000.0;
        public int NcoLutBits = 10;
        public int CicStagesN = 3;
        public int CicRateR = 16;
        public int CompFirTaps = 21;
        public int HalfbandOrder = 18;
        public int SampleCount = 4096;
    }

    public sealed class DdcChainResult
    {
        public double FsInHz;
        public double OutputSampleRateHz;
        public int TotalDecimation;
        public double[] InputFreqHz = new double[0];
        public double[] InputSpecDb = new double[0];
        public double[] OutputFreqHz = new double[0];
        public double[] OutputSpecDb = new double[0];
        public double[] OutputTimeS = new double[0];
        public double[] OutputI = new double[0];
        public double[] OutputQ = new double[0];
        public double BasebandToneMeasuredHz;
        public double BasebandPeakDb;
        public double InterfererRejectionDb;
        public double BasebandSnrDb;
        public CicDesignResult CicInfo;
        public HalfbandFirResult HalfbandInfo;
        public string Summary = string.Empty;
    }

    public static class FpgaMixedSignalEngine
    {
        public static CicDesignResult DesignCicAndCompensation(CicDesignConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            int nStages = Math.Max(1, Math.Min(8, cfg.StagesN));
            int rateR = Math.Max(2, Math.Min(256, cfg.RateChangeR));
            int delayM = Math.Max(1, Math.Min(2, cfg.DifferentialDelayM));
            int inBits = Math.Max(4, Math.Min(24, cfg.InputBits));
            int compTapsCount = Math.Max(7, Math.Min(127, cfg.CompFirTaps | 1));
            double fsHigh = Math.Max(1000.0, cfg.SampleRateHz);
            double fsLow = fsHigh / rateR;
            double fEdge = Math.Max(10.0, Math.Min(fsLow * 0.45, cfg.PassbandEdgeHz));

            int bitGrowth = (int)Math.Ceiling(nStages * Math.Log(rateR * (double)delayM, 2.0));
            int fullBits = inBits + bitGrowth;
            double dcGain = Math.Pow(rateR * (double)delayM, nStages);

            // Design inverse-sinc compensation FIR running at the low rate fsLow (or pre-comp at fsLow)
            // Using frequency-sampling design on M_grid points over [0, fsLow/2]
            int gridN = 256;
            var desired = new double[gridN];
            double normEdge = fEdge / fsLow; // cycles per low-rate sample in [0, 0.5]
            for (int k = 0; k < gridN; k++)
            {
                double fNormLow = 0.5 * k / (gridN - 1); // 0 .. 0.5 (Nyquist at low rate)
                double fNormHigh = fNormLow / rateR;     // cycles per high-rate sample
                double magCic = EvalNormalizedCicMag(fNormHigh, rateR, delayM, nStages);
                if (fNormLow <= normEdge)
                {
                    desired[k] = 1.0 / Math.Max(0.05, magCic);
                }
                else if (fNormLow <= normEdge * 1.35)
                {
                    // Smooth cosine transition to stopband
                    double t = (fNormLow - normEdge) / Math.Max(1e-6, normEdge * 0.35);
                    double gainAtEdge = 1.0 / Math.Max(0.05, EvalNormalizedCicMag(normEdge / rateR, rateR, delayM, nStages));
                    desired[k] = gainAtEdge * 0.5 * (1.0 + Math.Cos(Math.PI * t));
                }
                else
                {
                    desired[k] = 0.0;
                }
            }

            // Type-I linear phase FIR from frequency sampling + Hann window
            var compTaps = new double[compTapsCount];
            int half = (compTapsCount - 1) / 2;
            for (int m = 0; m < compTapsCount; m++)
            {
                int nIdx = m - half;
                double h = 0.0;
                for (int k = 0; k < gridN; k++)
                {
                    double wLow = Math.PI * k / (gridN - 1);
                    double weight = (k == 0 || k == gridN - 1) ? 0.5 : 1.0;
                    h += weight * desired[k] * Math.Cos(wLow * nIdx);
                }
                h /= (gridN - 1);
                double win = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * m / (compTapsCount - 1));
                compTaps[m] = h * win;
            }
            // Normalize DC gain of compensation FIR to 1.0
            double sumTaps = 0.0;
            for (int m = 0; m < compTapsCount; m++) sumTaps += compTaps[m];
            if (Math.Abs(sumTaps) > 1e-12)
                for (int m = 0; m < compTapsCount; m++) compTaps[m] /= sumTaps;

            // Evaluate frequency responses across [0 .. fsLow/2] (where droop & aliases matter most)
            const int fPts = 240;
            var freqHz = new double[fPts];
            var cicDb = new double[fPts];
            var compDb = new double[fPts];
            var cascDb = new double[fPts];

            double droopAtEdge = 0.0;
            double passMinDb = 0.0, passMaxDb = -999.0;
            for (int i = 0; i < fPts; i++)
            {
                double f = (fsLow * 0.5) * i / (fPts - 1);
                freqHz[i] = f;
                double fNormHigh = f / fsHigh;
                double fNormLow = f / fsLow;

                double mCic = EvalNormalizedCicMag(fNormHigh, rateR, delayM, nStages);
                double mComp = EvalFirMag(compTaps, 2.0 * Math.PI * fNormLow);
                double mCasc = mCic * mComp;

                cicDb[i] = 20.0 * Math.Log10(Math.Max(1e-7, mCic));
                compDb[i] = 20.0 * Math.Log10(Math.Max(1e-7, mComp));
                cascDb[i] = 20.0 * Math.Log10(Math.Max(1e-7, mCasc));

                if (f <= fEdge)
                {
                    droopAtEdge = cicDb[i];
                    if (cascDb[i] < passMinDb) passMinDb = cascDb[i];
                    if (cascDb[i] > passMaxDb) passMaxDb = cascDb[i];
                }
            }

            var coe = new StringBuilder();
            coe.AppendLine("; Vivado FIR Compiler Compensation Filter (.coe) for CIC");
            coe.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "; N={0}, R={1}, M={2}, Taps={3}, fs_low={4:F1} Hz", nStages, rateR, delayM, compTapsCount, fsLow));
            coe.AppendLine("radix=10;");
            coe.Append("coefdata=");
            for (int i = 0; i < compTaps.Length; i++)
            {
                coe.Append(compTaps[i].ToString("G9", CultureInfo.InvariantCulture));
                coe.Append(i == compTaps.Length - 1 ? ";" : ", ");
            }

            double compRipple = Math.Max(0.0, passMaxDb - passMinDb);
            return new CicDesignResult
            {
                StagesN = nStages,
                RateChangeR = rateR,
                DifferentialDelayM = delayM,
                InputBits = inBits,
                BitGrowth = bitGrowth,
                FullOutputBits = fullBits,
                DcGain = dcGain,
                DroopAtPassbandDb = droopAtEdge,
                CompensatedRippleDb = compRipple,
                CompFirTaps = compTaps,
                FreqHz = freqHz,
                CicMagDb = cicDb,
                CompMagDb = compDb,
                CascadeMagDb = cascDb,
                CompCoeText = coe.ToString(),
                Summary = string.Format(
                    "CIC {0} (N={1}, R={2}, M={3}) | BitGrowth=+{4}b -> {5}b | DC Gain={6:E2} | Droop@edge={7:F2} dB -> Comp Ripple={8:F2} dB",
                    cfg.IsInterpolator ? "Interp" : "Decim", nStages, rateR, delayM,
                    bitGrowth, fullBits, dcGain, droopAtEdge, compRipple)
            };
        }

        private static double EvalNormalizedCicMag(double fNormHigh, int r, int m, int nStages)
        {
            if (fNormHigh <= 1e-12) return 1.0;
            double num = Math.Abs(Math.Sin(Math.PI * fNormHigh * r * m));
            double den = Math.Abs(Math.Sin(Math.PI * fNormHigh)) * r * m;
            double single = den > 1e-15 ? (num / den) : 1.0;
            return Math.Pow(single, nStages);
        }

        private static double EvalFirMag(double[] taps, double omega)
        {
            double re = 0.0, im = 0.0;
            for (int k = 0; k < taps.Length; k++)
            {
                re += taps[k] * Math.Cos(omega * k);
                im -= taps[k] * Math.Sin(omega * k);
            }
            return Math.Sqrt(re * re + im * im);
        }

        public static HalfbandFirResult DesignHalfbandFir(int orderEven, WindowKind window = WindowKind.Kaiser)
        {
            int ord = Math.Max(4, Math.Min(126, orderEven));
            if (ord % 2 != 0) ord++;
            int tapsCount = ord + 1;
            int center = ord / 2;

            double[] kaiserWin = window == WindowKind.Kaiser ? FirDesign.KaiserWindow(tapsCount, 6.0) : null;
            var taps = new double[tapsCount];
            int nonZero = 0;
            for (int n = 0; n < tapsCount; n++)
            {
                int k = n - center;
                double h;
                if (k == 0)
                {
                    h = 0.5;
                }
                else if (k % 2 == 0)
                {
                    h = 0.0; // exact zero property of Halfband FIR!
                }
                else
                {
                    h = Math.Sin(0.5 * Math.PI * k) / (Math.PI * k);
                }

                double w = kaiserWin != null ? kaiserWin[n] : WindowFunctions.SymmetricValue(window, n, tapsCount);
                taps[n] = (k != 0 && k % 2 == 0) ? 0.0 : h * w;
                if (Math.Abs(taps[n]) > 1e-15) nonZero++;
            }

            // Normalize DC gain to 1.0
            double sum = 0.0;
            for (int n = 0; n < tapsCount; n++) sum += taps[n];
            if (Math.Abs(sum) > 1e-12)
                for (int n = 0; n < tapsCount; n++) taps[n] /= sum;

            const int fPts = 220;
            var fNorm = new double[fPts];
            var magDb = new double[fPts];
            for (int i = 0; i < fPts; i++)
            {
                double fn = 0.5 * i / (fPts - 1);
                fNorm[i] = fn;
                double m = EvalFirMag(taps, 2.0 * Math.PI * fn);
                magDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, m));
            }

            double savingsPct = 100.0 * (1.0 - (double)nonZero / tapsCount);
            return new HalfbandFirResult
            {
                OrderEven = ord,
                TotalTaps = tapsCount,
                NonZeroTaps = nonZero,
                MultiplierSavingsPct = savingsPct,
                Taps = taps,
                FreqNorm = fNorm,
                MagDb = magDb,
                Summary = string.Format(
                    "Halfband FIR Order={0} ({1} taps, {2} non-zero, {3:F1}% DSP48 savings)",
                    ord, tapsCount, nonZero, savingsPct)
            };
        }

        public static DdsSimResult SimulateDdsNco(DdsConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            double clk = Math.Max(1000.0, cfg.ClockHz);
            int accBits = Math.Max(12, Math.Min(32, cfg.PhaseAccBits));
            int lutBits = Math.Max(4, Math.Min(accBits, cfg.LutAddrBits));
            int outBits = Math.Max(4, Math.Min(24, cfg.OutputBits));
            int n = NextPow2(Math.Max(256, Math.Min(16384, cfg.SampleCount)));

            double accScale = Math.Pow(2.0, accBits);
            long accMask = (1L << accBits) - 1L;
            double fTarget = Math.Max(1.0, Math.Min(clk * 0.45, cfg.OutputFreqHz));
            long pinc = Math.Max(1L, (long)Math.Round(fTarget * accScale / clk));
            double fActual = pinc * clk / accScale;

            int truncShift = accBits - lutBits;
            long lutSize = 1L << lutBits;
            double qScale = (1L << (outBits - 1)) - 1.0;

            var yDds = new double[n];
            var yIdeal = new double[n];
            var rng = new Random(1337);
            long phaseAcc = 0;

            for (int i = 0; i < n; i++)
            {
                double idealTheta = 2.0 * Math.PI * phaseAcc / accScale;
                yIdeal[i] = Math.Sin(idealTheta);

                long effPhase = phaseAcc;
                if (cfg.UsePhaseDither && truncShift > 0)
                {
                    long ditherSpan = 1L << Math.Max(0, truncShift - 1);
                    long dither = (long)((rng.NextDouble() - 0.5) * ditherSpan);
                    effPhase = (effPhase + dither) & accMask;
                }

                long lutAddr = (effPhase >> truncShift) & (lutSize - 1);
                double lutTheta = 2.0 * Math.PI * lutAddr / lutSize;
                double val;
                if (cfg.UseTaylorCorrection && truncShift > 0)
                {
                    long rem = effPhase & ((1L << truncShift) - 1L);
                    double dTheta = 2.0 * Math.PI * rem / accScale;
                    val = Math.Sin(lutTheta) + Math.Cos(lutTheta) * dTheta;
                }
                else
                {
                    val = Math.Sin(lutTheta);
                }

                double quant = Math.Round(val * qScale) / qScale;
                if (quant > 1.0) quant = 1.0;
                if (quant < -1.0) quant = -1.0;
                yDds[i] = quant;

                phaseAcc = (phaseAcc + pinc) & accMask;
            }

            // Compute windowed FFT spectrum (4-term Blackman-Harris for >92 dB sidelobe suppression)
            var re = new double[n];
            var im = new double[n];
            double winSum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ph = 2.0 * Math.PI * i / (n - 1);
                double w = 0.35875 - 0.48829 * Math.Cos(ph) + 0.14128 * Math.Cos(2.0 * ph) - 0.01168 * Math.Cos(3.0 * ph);
                re[i] = yDds[i] * w;
                winSum += w;
            }
            FftInPlace(re, im);

            int half = n / 2;
            var freqHz = new double[half];
            var specDb = new double[half];
            var power = new double[half];

            double peakPower = 0.0;
            int peakBin = 1;
            for (int k = 0; k < half; k++)
            {
                freqHz[k] = k * clk / n;
                double mag = 2.0 * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / Math.Max(1.0, winSum);
                double p = mag * mag;
                power[k] = p;
                specDb[k] = 20.0 * Math.Log10(Math.Max(1e-9, mag));
                if (k >= 2 && p > peakPower)
                {
                    peakPower = p;
                    peakBin = k;
                }
            }

            double sigPow = 0.0;
            double maxSpurPow = 1e-18;
            double noisePow = 1e-18;
            for (int k = 1; k < half; k++)
            {
                if (Math.Abs(k - peakBin) <= 3)
                    sigPow += power[k];
                else
                {
                    noisePow += power[k];
                    if (power[k] > maxSpurPow) maxSpurPow = power[k];
                }
            }

            double measSfdr = 10.0 * Math.Log10(Math.Max(1e-18, peakPower / maxSpurPow));
            double snrDb = 10.0 * Math.Log10(Math.Max(1e-18, sigPow / noisePow));
            // A phase-truncation-only bound is NOT the SFDR of this
            // full-precision LUT plus final amplitude quantizer. Do not
            // publish a numerically plausible but inapplicable estimate.
            double predSfdr = double.NaN;
            double enob = (snrDb - 1.76) / 6.02;

            // THD from time residual against ideal
            double errPow = 0.0, refPow = 0.0;
            for (int i = 0; i < n; i++)
            {
                double e = yDds[i] - yIdeal[i];
                errPow += e * e;
                refPow += yIdeal[i] * yIdeal[i];
            }
            double thdDb = -10.0 * Math.Log10(Math.Max(1e-18, refPow / Math.Max(1e-18, errPow)));

            return new DdsSimResult
            {
                PhaseIncrementWord = pinc,
                ActualOutputFreqHz = fActual,
                PredictedSfdrDbc = predSfdr,
                MeasuredSfdrDbc = measSfdr,
                SnrDb = snrDb,
                ThdDb = thdDb,
                EnobBits = enob,
                TimeSamples = yDds,
                IdealSamples = yIdeal,
                FreqHz = freqHz,
                SpectrumDb = specDb,
                Summary = string.Format(
                    "DDS PINC=0x{0:X} | f_out={1:F1} Hz | predicted SFDR unavailable | simulated windowed peak/spur={2:F1} dBc (leakage included) | SNR={3:F1} dB | ENOB={4:F2} b",
                    pinc, fActual, measSfdr, snrDb, enob)
            };
        }

        public static CordicSimResult SimulateCordic(CordicConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            if (double.IsNaN(cfg.InputAngleDeg) || double.IsInfinity(cfg.InputAngleDeg))
                throw new ArgumentOutOfRangeException("cfg", "InputAngleDeg must be finite.");
            if (double.IsNaN(cfg.InputX) || double.IsInfinity(cfg.InputX) || double.IsNaN(cfg.InputY) || double.IsInfinity(cfg.InputY))
                throw new ArgumentOutOfRangeException("cfg", "Input vector (InputX, InputY) must be finite.");
            int iters = Math.Max(2, Math.Min(26, cfg.Iterations));
            int bits = Math.Max(6, Math.Min(28, cfg.DataBits));
            double scale = 1L << (bits - 2);

            double gainKn = 1.0;
            for (int i = 0; i < iters; i++)
                gainKn *= Math.Sqrt(1.0 + Math.Pow(2.0, -2 * i));

            double wrappedDeg = Math.IEEERemainder(cfg.InputAngleDeg, 360.0);
            double targetAngleRad = wrappedDeg * Math.PI / 180.0;

            double trueX, trueY, trueAngleDeg;
            if (cfg.IsVectoring)
            {
                trueX = Math.Sqrt(cfg.InputX * cfg.InputX + cfg.InputY * cfg.InputY);
                trueY = 0.0;
                trueAngleDeg = Math.Atan2(cfg.InputY, cfg.InputX) * 180.0 / Math.PI;
            }
            else
            {
                trueX = Math.Cos(targetAngleRad);
                trueY = Math.Sin(targetAngleRad);
                trueAngleDeg = cfg.InputAngleDeg;
            }

            var iterAxis = new double[iters];
            var angErrArr = new double[iters];
            var magErrArr = new double[iters];

            double outX = 0.0, outY = 0.0, outAng = 0.0;
            for (int kMax = 1; kMax <= iters; kMax++)
            {
                double x, y, z;
                int quadSign = 1;
                double angOffset = 0.0;

                if (cfg.IsVectoring)
                {
                    x = cfg.InputX;
                    y = cfg.InputY;
                    z = 0.0;
                    if (x < 0.0)
                    {
                        x = -x;
                        y = -y;
                        angOffset = y <= 0.0 ? Math.PI : -Math.PI;
                    }
                }
                else
                {
                    double th = targetAngleRad;
                    if (th > Math.PI * 0.5) { th -= Math.PI; quadSign = -1; }
                    else if (th < -Math.PI * 0.5) { th += Math.PI; quadSign = -1; }
                    x = 1.0 / gainKn;
                    y = 0.0;
                    z = th;
                }

                // Quantize initial values to fixed-point precision
                x = Math.Round(x * scale) / scale;
                y = Math.Round(y * scale) / scale;

                for (int i = 0; i < kMax; i++)
                {
                    double step = Math.Pow(2.0, -i);
                    double atanStep = Math.Round(Math.Atan(step) * scale) / scale;
                    int d = cfg.IsVectoring ? (y >= 0.0 ? -1 : 1) : (z >= 0.0 ? 1 : -1);

                    double xNext = x - d * y * step;
                    double yNext = y + d * x * step;
                    double zNext = z - d * atanStep;

                    x = Math.Round(xNext * scale) / scale;
                    y = Math.Round(yNext * scale) / scale;
                    z = zNext;
                }

                double kLocal = 1.0;
                for (int i = 0; i < kMax; i++) kLocal *= Math.Sqrt(1.0 + Math.Pow(2.0, -2 * i));

                if (cfg.IsVectoring)
                {
                    outX = x / kLocal;
                    outY = y;
                    outAng = (z + angOffset) * 180.0 / Math.PI;
                }
                else
                {
                    // Normalized starting at 1/Kn(full), adjust ratio for partial kMax
                    outX = quadSign * x * (gainKn / kLocal);
                    outY = quadSign * y * (gainKn / kLocal);
                    outAng = Math.Atan2(outY, outX) * 180.0 / Math.PI;
                }

                iterAxis[kMax - 1] = kMax;
                double dAng = outAng - trueAngleDeg;
                while (dAng > 180.0) dAng -= 360.0;
                while (dAng < -180.0) dAng += 360.0;
                angErrArr[kMax - 1] = Math.Abs(dAng);

                double measMag = Math.Sqrt(outX * outX + outY * outY);
                double trueMag = Math.Sqrt(trueX * trueX + trueY * trueY);
                magErrArr[kMax - 1] = trueMag > 1e-9 ? 100.0 * Math.Abs(measMag - trueMag) / trueMag : 0.0;
            }

            return new CordicSimResult
            {
                OutX = outX,
                OutY = outY,
                OutAngleDeg = outAng,
                TrueX = trueX,
                TrueY = trueY,
                TrueAngleDeg = trueAngleDeg,
                AngleErrorDeg = angErrArr[iters - 1],
                MagErrorPct = magErrArr[iters - 1],
                CordicGainKn = gainKn,
                IterAxis = iterAxis,
                AngleErrorVsIterDeg = angErrArr,
                MagErrorVsIterPct = magErrArr,
                Summary = string.Format(
                    "CORDIC {0} ({1} iter, Q{2}) | Kn={3:F5} | Out=({4:F5}, {5:F5}) Ang={6:F4} deg | AngErr={7:E2} deg | MagErr={8:F4}%",
                    cfg.IsVectoring ? "Vectoring" : "Rotation", iters, bits, gainKn,
                    outX, outY, outAng, angErrArr[iters - 1], magErrArr[iters - 1])
            };
        }

        public static IirStructureComparisonResult CompareIirFixedPointStructures(
            SosFilter sosFilter, double[] inputSignal, int fracBits = 12, int totalBits = 16)
        {
            if (sosFilter == null || sosFilter.SectionCount == 0)
                throw new ArgumentException("Valid SOS filter is required.", "sosFilter");
            if (inputSignal == null || inputSignal.Length == 0)
                throw new ArgumentException("Input signal is required.", "inputSignal");

            double[] floatRef = sosFilter.Apply(inputSignal);
            int frac = Math.Max(4, Math.Min(28, fracBits));
            int tot = Math.Max(frac + 2, Math.Min(32, totalBits));
            double scale = Math.Pow(2.0, frac);
            double maxVal = (Math.Pow(2.0, tot - 1) - 1.0) / scale;
            double minVal = -Math.Pow(2.0, tot - 1) / scale;

            IirStructureRow df1 = RunSosFixed(sosFilter, inputSignal, floatRef, 0, scale, minVal, maxVal);
            IirStructureRow df2 = RunSosFixed(sosFilter, inputSignal, floatRef, 1, scale, minVal, maxVal);
            IirStructureRow tdf2 = RunSosFixed(sosFilter, inputSignal, floatRef, 2, scale, minVal, maxVal);

            return new IirStructureComparisonResult
            {
                FloatReference = floatRef,
                DirectFormI = df1,
                DirectFormII = df2,
                TransposedDirectFormII = tdf2,
                Summary = string.Format(
                    "Q{0}.{1} IIR Compare | DF-I SNR={2:F1} dB (Ovf={3}) | DF-II SNR={4:F1} dB (Ovf={5}) | TDF-II SNR={6:F1} dB (Ovf={7})",
                    tot - frac, frac,
                    df1.SnrDb, df1.InternalOverflows,
                    df2.SnrDb, df2.InternalOverflows,
                    tdf2.SnrDb, tdf2.InternalOverflows)
            };
        }

        private static IirStructureRow RunSosFixed(
            SosFilter sos, double[] x, double[] floatRef, int mode, double scale, double minV, double maxV)
        {
            int n = x.Length;
            int secs = sos.SectionCount;
            double gainQ = Math.Round(sos.Gain * scale) / scale;

            var buf = new double[n];
            long ovf = 0;
            for (int i = 0; i < n; i++)
                buf[i] = QuantSat(x[i] * gainQ, scale, minV, maxV, ref ovf);

            for (int s = 0; s < secs; s++)
            {
                double b0 = QuantSat(sos.Sos[s, 0], scale, minV, maxV, ref ovf);
                double b1 = QuantSat(sos.Sos[s, 1], scale, minV, maxV, ref ovf);
                double b2 = QuantSat(sos.Sos[s, 2], scale, minV, maxV, ref ovf);
                double a1 = QuantSat(sos.Sos[s, 4], scale, minV, maxV, ref ovf);
                double a2 = QuantSat(sos.Sos[s, 5], scale, minV, maxV, ref ovf);

                double x1 = 0.0, x2 = 0.0, y1 = 0.0, y2 = 0.0;
                double w1 = 0.0, w2 = 0.0;
                double s1 = 0.0, s2 = 0.0;

                for (int i = 0; i < n; i++)
                {
                    double xn = QuantSat(buf[i], scale, minV, maxV, ref ovf);
                    double yn;
                    if (mode == 0)
                    {
                        // Direct Form I
                        double acc = b0 * xn + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                        yn = QuantSat(acc, scale, minV, maxV, ref ovf);
                        x2 = x1; x1 = xn;
                        y2 = y1; y1 = yn;
                    }
                    else if (mode == 1)
                    {
                        // Direct Form II (canonical — intermediate w can grow by 1/|A(z)|!)
                        double w = QuantSat(xn - a1 * w1 - a2 * w2, scale, minV, maxV, ref ovf);
                        yn = QuantSat(b0 * w + b1 * w1 + b2 * w2, scale, minV, maxV, ref ovf);
                        w2 = w1; w1 = w;
                    }
                    else
                    {
                        // Transposed Direct Form II
                        yn = QuantSat(b0 * xn + s1, scale, minV, maxV, ref ovf);
                        s1 = QuantSat(b1 * xn - a1 * yn + s2, scale, minV, maxV, ref ovf);
                        s2 = QuantSat(b2 * xn - a2 * yn, scale, minV, maxV, ref ovf);
                    }
                    buf[i] = yn;
                }
            }

            double refPow = 0.0, errPow = 0.0, maxErr = 0.0;
            for (int i = 0; i < n; i++)
            {
                double e = Math.Abs(buf[i] - floatRef[i]);
                if (e > maxErr) maxErr = e;
                refPow += floatRef[i] * floatRef[i];
                errPow += e * e;
            }
            double snr = 10.0 * Math.Log10(Math.Max(1e-15, refPow) / Math.Max(1e-18, errPow));
            string name = mode == 0 ? "Direct Form I" : (mode == 1 ? "Direct Form II" : "Transposed DF-II");
            return new IirStructureRow
            {
                StructureName = name,
                SnrDb = snr,
                MaxAbsError = maxErr,
                InternalOverflows = ovf,
                Output = buf
            };
        }

        private static double QuantSat(double v, double scale, double minV, double maxV, ref long ovf)
        {
            double q = Math.Round(v * scale) / scale;
            if (q > maxV) { ovf++; return maxV; }
            if (q < minV) { ovf++; return minV; }
            return q;
        }

        // Implicit trapezoidal step for x' = v, v' = w²(input-x)-sqrt(2)w v.
        // Unlike explicit Euler, the poles stay inside the unit disk even
        // when w*dt is large. Both AA and reconstruction use this law.
        private static void ButterworthStep(ref double x, ref double v,
            double input, double w, double dt)
        {
            double h = dt * 0.5;
            double rhsX = x + h * v;
            double rhsV = v + h * (-w*w*x - 1.4142135623730951*w*v)
                + dt * w*w*input;
            double d = 1.0 + 1.4142135623730951*h*w + h*h*w*w;
            double nextX = ((1.0 + 1.4142135623730951*h*w)*rhsX + h*rhsV) / d;
            double nextV = (rhsV - h*w*w*rhsX) / d;
            x = nextX; v = nextV;
        }

        public static MixedSignalResult SimulateMixedSignalSampling(MixedSignalConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            double fs = Math.Max(500.0, cfg.SampleRateHz);
            double f1 = Math.Max(10.0, cfg.SignalFreqHz);
            double f2 = Math.Max(0.0, cfg.SignalFreq2Hz);
            double fMaxRef = Math.Max(Math.Max(f1, f2), Math.Max(cfg.AntiAliasCutoffHz, cfg.ReconCutoffHz));
            int osFactor = Math.Max(16, (int)Math.Ceiling(12.0 * fMaxRef / fs));
            if (osFactor > 256) osFactor = 256;
            double fAnalog = fs * osFactor;
            double dur = Math.Max(0.001, Math.Min(0.2, cfg.DurationMs * 1e-3));
            int nAna = NextPow2(Math.Max(512, Math.Min(65536, (int)Math.Round(dur * fAnalog))));
            double dtAna = 1.0 / fAnalog;

            int bits = Math.Max(2, Math.Min(16, cfg.AdcBits));

            var tAna = new double[nAna];
            var xAna = new double[nAna];
            var xAa = new double[nAna];

            // 2nd-order Butterworth anti-aliasing filter state
            double wcAa = 2.0 * Math.PI * Math.Max(50.0, cfg.AntiAliasCutoffHz);
            double aa1 = 0.0, aa2 = 0.0;

            for (int i = 0; i < nAna; i++)
            {
                tAna[i] = i * dtAna;
                double v = 0.75 * Math.Sin(2.0 * Math.PI * f1 * tAna[i])
                         + (f2 > 0.0 ? 0.25 * Math.Sin(2.0 * Math.PI * f2 * tAna[i]) : 0.0);
                xAna[i] = v;

                if (cfg.UseAntiAliasing)
                {
                    // 2nd order unity-gain Butterworth state-variable step
                    ButterworthStep(ref aa1, ref aa2, v, wcAa, dtAna);
                    xAa[i] = aa1;
                }
                else
                {
                    xAa[i] = v;
                }
            }

            // ADC Sample & Quantize every osFactor samples
            int nSamp = nAna / osFactor;
            var tSamp = new double[nSamp];
            var ySamp = new double[nSamp];
            double qLevels = Math.Pow(2.0, bits) - 1.0;

            for (int k = 0; k < nSamp; k++)
            {
                int idx = k * osFactor;
                tSamp[k] = tAna[idx];
                double raw = Math.Max(-1.0, Math.Min(1.0, xAa[idx]));
                double q = Math.Round((raw + 1.0) * 0.5 * qLevels) / qLevels * 2.0 - 1.0;
                ySamp[k] = q;
            }

            // ZOH & Reconstruction Filter
            var zoh = new double[nAna];
            var recon = new double[nAna];
            double wcRec = 2.0 * Math.PI * Math.Max(50.0, cfg.ReconCutoffHz);
            double r1 = 0.0, r2 = 0.0;
            for (int i = 0; i < nAna; i++)
            {
                int sIdx = Math.Min(nSamp - 1, i / osFactor);
                double zv = ySamp[sIdx];
                zoh[i] = zv;
                if (cfg.UseReconFilter)
                {
                    ButterworthStep(ref r1, ref r2, zv, wcRec, dtAna);
                    recon[i] = r1;
                }
                else
                {
                    recon[i] = zv;
                }
            }

            // Folded alias frequency of primary tone f1 relative to fs
            double kFold = Math.Round(f1 / fs);
            double fAlias = Math.Abs(f1 - kFold * fs);
            bool isAliased = f1 > fs * 0.5;

            // ZOH sinc droop at output alias frequency (if aliased, energy sits at fAlias)
            double fEval = Math.Max(0.0, Math.Min(fAlias, fs * 0.99));
            double xSinc = Math.PI * fEval / fs;
            double sincMag = xSinc > 1e-6 ? Math.Abs(Math.Sin(xSinc) / xSinc) : 1.0;
            double zohDroopDb = 20.0 * Math.Log10(Math.Max(1e-6, sincMag));

            // Spectrum comparison on full rate grid (clamped to 2*fs for clear aliasing view)
            double[] anaSpec = ComputeMagSpectrumDb(xAna, fAnalog);
            double[] zohSpec = ComputeMagSpectrumDb(zoh, fAnalog);
            double[] recSpec = ComputeMagSpectrumDb(recon, fAnalog);

            int maxBin = Math.Min(anaSpec.Length, Math.Max(64, (int)Math.Round((fs * 2.0) * nAna / fAnalog)));
            var specF = new double[maxBin];
            var anaOut = new double[maxBin];
            var zohOut = new double[maxBin];
            var recOut = new double[maxBin];
            for (int b = 0; b < maxBin; b++)
            {
                specF[b] = b * fAnalog / nAna;
                anaOut[b] = anaSpec[b];
                zohOut[b] = zohSpec[b];
                recOut[b] = recSpec[b];
            }

            // SINAD & ENOB measured on sampled sequence (if not aliased / or against ideal sampled)
            double sigP = 0.0, errP = 0.0;
            for (int k = 0; k < nSamp; k++)
            {
                double idealS = xAa[k * osFactor];
                double e = ySamp[k] - idealS;
                sigP += idealS * idealS;
                errP += e * e;
            }
            double measSinad = 10.0 * Math.Log10(Math.Max(1e-15, sigP) / Math.Max(1e-18, errP));
            double enob = (measSinad - 1.76) / 6.02;
            double theoSqnr = 6.02 * bits + 1.76;

            return new MixedSignalResult
            {
                TimeAnalogS = tAna,
                AnalogInputV = xAna,
                AntiAliasedV = xAa,
                SampleTimeS = tSamp,
                SampledQuantizedV = ySamp,
                ZohWaveformV = zoh,
                ReconstructedV = recon,
                SpecFreqHz = specF,
                AnalogSpecDb = anaOut,
                SampledSpecDb = zohOut,
                ReconstructedSpecDb = recOut,
                AliasedFreqHz = fAlias,
                IsAliased = isAliased,
                TheoreticalSqnrDb = theoSqnr,
                MeasuredSinadDb = measSinad,
                EffectiveEnob = enob,
                ZohDroopAtSignalDb = zohDroopDb,
                Summary = string.Format(
                    "f1={0:F1} Hz, fs={1:F1} Hz -> {2} (f_alias={3:F1} Hz) | {4}-bit ADC SQNR={5:F1} dB | Quant SNR={6:F1} dB (ENOB={7:F2}) | ZOH Droop={8:F2} dB",
                    f1, fs, isAliased ? "ALIASED!" : "Nyquist OK", fAlias, bits, theoSqnr, measSinad, enob, zohDroopDb)
            };
        }

        private static double[] ComputeMagSpectrumDb(double[] x, double fs)
        {
            int n = NextPow2(x.Length);
            var re = new double[n];
            var im = new double[n];
            double wSum = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (x.Length - 1));
                re[i] = x[i] * w;
                wSum += w;
            }
            FftInPlace(re, im);
            int half = n / 2;
            var db = new double[half];
            for (int k = 0; k < half; k++)
            {
                double m = 2.0 * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / Math.Max(1.0, wSum);
                db[k] = 20.0 * Math.Log10(Math.Max(1e-7, m));
            }
            return db;
        }

        public static ErrorHistogramResult ComputeErrorHistogram(double[] reference, double[] actual, int bins = 31)
        {
            if (reference == null || actual == null || reference.Length == 0 || actual.Length == 0)
                throw new ArgumentException("Reference and actual arrays are required.");
            int n = Math.Min(reference.Length, actual.Length);
            int bCount = Math.Max(5, Math.Min(101, bins));

            var err = new double[n];
            double minE = double.MaxValue, maxE = double.MinValue;
            double sum = 0.0, sumSq = 0.0, peak = 0.0;
            double maxAbsRef = 0.0;
            for (int i = 0; i < n; i++)
            {
                double e = actual[i] - reference[i];
                err[i] = e;
                if (e < minE) minE = e;
                if (e > maxE) maxE = e;
                double ae = Math.Abs(e);
                if (ae > peak) peak = ae;
                if (Math.Abs(reference[i]) > maxAbsRef) maxAbsRef = Math.Abs(reference[i]);
                sum += e;
                sumSq += e * e;
            }

            double mean = sum / n;
            double variance = Math.Max(0.0, sumSq / n - mean * mean);
            double std = Math.Sqrt(variance);
            double rms = Math.Sqrt(sumSq / n);

            if (maxE - minE < 1e-12)
            {
                minE -= 1e-6;
                maxE += 1e-6;
            }

            var centers = new double[bCount];
            var counts = new double[bCount];
            double step = (maxE - minE) / bCount;
            for (int b = 0; b < bCount; b++)
                centers[b] = minE + (b + 0.5) * step;

            int clippedCount = 0;
            for (int i = 0; i < n; i++)
            {
                int b = (int)Math.Floor((err[i] - minE) / step);
                if (b < 0) b = 0;
                if (b >= bCount) b = bCount - 1;
                counts[b]++;
                if (Math.Abs(actual[i]) >= 0.999 * Math.Max(1.0, maxAbsRef) && Math.Abs(err[i]) > 3.0 * std)
                    clippedCount++;
            }

            return new ErrorHistogramResult
            {
                BinCenters = centers,
                Counts = counts,
                Mean = mean,
                StdDev = std,
                PeakAbs = peak,
                RmsError = rms,
                ClippedFractionPct = 100.0 * clippedCount / n,
                Summary = string.Format(
                    "Error N={0} | Mean={1:E2} | Std={2:E2} | RMS={3:E2} | Peak={4:E2}",
                    n, mean, std, rms, peak)
            };
        }

        public static StftHeatmapResult ComputeStftHeatmap(
            double[] signal, double sampleRateHz, int fftSize = 256, int hopSize = 64)
        {
            if (signal == null || signal.Length < 32)
                throw new ArgumentException("Signal must have at least 32 samples.", "signal");

            int nfft = NextPow2(Math.Max(32, Math.Min(2048, fftSize)));
            int hop = Math.Max(8, Math.Min(nfft, hopSize));
            int bins = nfft / 2;
            int frames = Math.Max(1, 1 + Math.Max(0, signal.Length - nfft) / hop);

            var power = new double[bins, frames];
            var win = new double[nfft];
            double winSum = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                win[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (nfft - 1));
                winSum += win[i];
            }

            double minDb = double.MaxValue, maxDb = double.MinValue;
            var re = new double[nfft];
            var im = new double[nfft];

            for (int f = 0; f < frames; f++)
            {
                int start = f * hop;
                for (int i = 0; i < nfft; i++)
                {
                    double s = (start + i < signal.Length) ? signal[start + i] : 0.0;
                    re[i] = s * win[i];
                    im[i] = 0.0;
                }
                FftInPlace(re, im);

                for (int b = 0; b < bins; b++)
                {
                    double scale = (b == 0) ? (1.0 / Math.Max(1.0, winSum)) : (2.0 / Math.Max(1.0, winSum));
                    double mag = Math.Sqrt(re[b] * re[b] + im[b] * im[b]) * scale;
                    double db = 20.0 * Math.Log10(Math.Max(1e-6, mag));
                    if (db < -110.0) db = -110.0;
                    power[b, f] = db;
                    if (db < minDb) minDb = db;
                    if (db > maxDb) maxDb = db;
                }
            }

            if (maxDb - minDb < 1.0) minDb = maxDb - 60.0;
            return new StftHeatmapResult
            {
                PowerDb = power,
                TimeStepSeconds = hop / Math.Max(1.0, sampleRateHz),
                FreqStepHz = Math.Max(1.0, sampleRateHz) / nfft,
                MinDb = minDb,
                MaxDb = maxDb,
                Frames = frames,
                Bins = bins
            };
        }

        public static int NextPow2(int v)
        {
            int p = 1;
            while (p < v) p <<= 1;
            return p;
        }

        public static void FftInPlace(double[] re, double[] im)
        {
            int n = re.Length;
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wLenRe = Math.Cos(ang), wLenIm = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wRe = 1.0, wIm = 0.0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        double uRe = re[i + k], uIm = im[i + k];
                        double vRe = re[i + k + len / 2] * wRe - im[i + k + len / 2] * wIm;
                        double vIm = re[i + k + len / 2] * wIm + im[i + k + len / 2] * wRe;
                        re[i + k] = uRe + vRe;
                        im[i + k] = uIm + vIm;
                        re[i + k + len / 2] = uRe - vRe;
                        im[i + k + len / 2] = uIm - vIm;
                        double nextWRe = wRe * wLenRe - wIm * wLenIm;
                        wIm = wRe * wLenIm + wIm * wLenRe;
                        wRe = nextWRe;
                    }
                }
            }
        }

        public static DdcChainResult SimulateDdcChain(DdcChainConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            double fsIn = Math.Max(10000.0, cfg.FsInHz);
            int rCic = Math.Max(2, Math.Min(64, cfg.CicRateR));
            int nCic = Math.Max(1, Math.Min(6, cfg.CicStagesN));
            int totalDecim = rCic * 2;
            int minSamples = totalDecim * 64;
            int nIn = NextPow2(Math.Max(minSamples, Math.Min(32768, cfg.SampleCount)));

            double fTone = Math.Max(10.0, Math.Min(fsIn * 0.48, cfg.CarrierPlusToneHz));
            double fInterf = Math.Max(10.0, Math.Min(fsIn * 0.48, cfg.InterfererHz));
            double fNco = Math.Max(10.0, Math.Min(fsIn * 0.48, cfg.NcoFreqHz));
            int lutBits = Math.Max(4, Math.Min(16, cfg.NcoLutBits));
            long lutSize = 1L << lutBits;

            // 1. RF/IF input signal (desired tone + strong out-of-band interferer)
            var rf = new double[nIn];
            var iMix = new double[nIn];
            var qMix = new double[nIn];
            const int accBits = 28;
            double accScale = Math.Pow(2.0, accBits);
            long accMask = (1L << accBits) - 1L;
            long pinc = Math.Max(1L, (long)Math.Round(fNco * accScale / fsIn));
            int truncShift = accBits - lutBits;
            long phaseAcc = 0;

            for (int n = 0; n < nIn; n++)
            {
                double t = n / fsIn;
                double x = 0.65 * Math.Cos(2.0 * Math.PI * fTone * t)
                         + 0.35 * Math.Cos(2.0 * Math.PI * fInterf * t);
                rf[n] = x;

                // 2. Quantized NCO + Complex Mixer (downconvert by -fNco)
                long lutAddr = (phaseAcc >> truncShift) & (lutSize - 1);
                double theta = 2.0 * Math.PI * lutAddr / lutSize;
                iMix[n] = 2.0 * x * Math.Cos(theta);
                qMix[n] = -2.0 * x * Math.Sin(theta);
                phaseAcc = (phaseAcc + pinc) & accMask;
            }

            // Input RF spectrum (0 .. fsIn/2)
            double[] inSpecDb = ComputeMagSpectrumDb(rf, fsIn);
            var inFreq = new double[inSpecDb.Length];
            for (int k = 0; k < inFreq.Length; k++)
                inFreq[k] = k * fsIn / nIn;

            // 3. CIC Decimator (rate R)
            double[] iCic = RunCicDecimatorReal(iMix, nCic, rCic);
            double[] qCic = RunCicDecimatorReal(qMix, nCic, rCic);

            // 4. Compensation FIR at fsIn / R
            double fsMid = fsIn / rCic;
            double expectedBb = Math.Abs(fTone - fNco);
            double passEdge = Math.Max(fsMid * 0.08, Math.Min(fsMid * 0.35, expectedBb * 1.4));
            CicDesignResult cicInfo = DesignCicAndCompensation(new CicDesignConfig
            {
                StagesN = nCic,
                RateChangeR = rCic,
                DifferentialDelayM = 1,
                InputBits = 16,
                SampleRateHz = fsIn,
                PassbandEdgeHz = passEdge,
                CompFirTaps = Math.Max(7, Math.Min(63, cfg.CompFirTaps | 1))
            });
            double[] iComp = ApplyFirCausal(iCic, cicInfo.CompFirTaps);
            double[] qComp = ApplyFirCausal(qCic, cicInfo.CompFirTaps);

            // 5. Halfband FIR + Decimate by 2 -> fsOut = fsIn / (2 * R)
            HalfbandFirResult hbInfo = DesignHalfbandFir(Math.Max(6, cfg.HalfbandOrder), WindowKind.Kaiser);
            double[] iHb = ApplyFirCausal(iComp, hbInfo.Taps);
            double[] qHb = ApplyFirCausal(qComp, hbInfo.Taps);

            int nOut = iHb.Length / 2;
            double fsOut = fsIn / totalDecim;
            var outT = new double[nOut];
            var outI = new double[nOut];
            var outQ = new double[nOut];
            for (int m = 0; m < nOut; m++)
            {
                outT[m] = m / fsOut;
                outI[m] = iHb[m * 2];
                outQ[m] = qHb[m * 2];
            }

            // 6. Complex Baseband Spectrum (fftshifted across [-fsOut/2, +fsOut/2), skipping filter startup transient)
            int skip = Math.Min(nOut / 2, Math.Max(16, nCic * 4 + hbInfo.Taps.Length / 2));
            int availAfterSkip = Math.Max(0, nOut - skip);
            int fftLen = NextPow2(Math.Max(32, availAfterSkip));
            if (availAfterSkip >= 32 && fftLen > availAfterSkip) fftLen = Math.Max(32, fftLen / 2);
            int start = skip + Math.Max(0, availAfterSkip - fftLen);
            int avail = Math.Min(fftLen, Math.Max(0, nOut - start));

            var cRe = new double[fftLen];
            var cIm = new double[fftLen];
            double wSum = 0.0;
            for (int i = 0; i < avail; i++)
            {
                double w = avail > 1 ? (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (avail - 1))) : 1.0;
                cRe[i] = outI[start + i] * w;
                cIm[i] = outQ[start + i] * w;
                wSum += w;
            }
            FftInPlace(cRe, cIm);

            var outFreq = new double[fftLen];
            var outSpecDb = new double[fftLen];
            int half = fftLen / 2;
            double peakPow = 0.0;
            int peakShiftIdx = half;
            var shiftedPow = new double[fftLen];

            for (int i = 0; i < fftLen; i++)
            {
                int rawBin = (i + half) % fftLen;
                int signedBin = i - half;
                outFreq[i] = signedBin * fsOut / fftLen;
                double mag = Math.Sqrt(cRe[rawBin] * cRe[rawBin] + cIm[rawBin] * cIm[rawBin]) / Math.Max(1.0, wSum);
                double p = mag * mag;
                shiftedPow[i] = p;
                outSpecDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, mag));
                if (p > peakPow)
                {
                    peakPow = p;
                    peakShiftIdx = i;
                }
            }

            double sigPow = 0.0, noisePow = 1e-18;
            for (int i = 0; i < fftLen; i++)
            {
                if (Math.Abs(i - peakShiftIdx) <= 2) sigPow += shiftedPow[i];
                else noisePow += shiftedPow[i];
            }

            double bbFreq = outFreq[peakShiftIdx];
            double bbPeakDb = outSpecDb[peakShiftIdx];
            double bbSnr = 10.0 * Math.Log10(Math.Max(1e-18, sigPow) / noisePow);

            // Estimate interferer attenuation: input interferer ~ -9 dBFS (0.35 amp) vs residual spur floor
            double interfInDb = 20.0 * Math.Log10(0.35);
            double maxNonSigDb = -160.0;
            for (int i = 0; i < fftLen; i++)
            {
                if (Math.Abs(i - peakShiftIdx) > 3 && outSpecDb[i] > maxNonSigDb)
                    maxNonSigDb = outSpecDb[i];
            }
            double rejDb = Math.Max(0.0, interfInDb - maxNonSigDb);

            return new DdcChainResult
            {
                FsInHz = fsIn,
                OutputSampleRateHz = fsOut,
                TotalDecimation = totalDecim,
                InputFreqHz = inFreq,
                InputSpecDb = inSpecDb,
                OutputFreqHz = outFreq,
                OutputSpecDb = outSpecDb,
                OutputTimeS = outT,
                OutputI = outI,
                OutputQ = outQ,
                BasebandToneMeasuredHz = bbFreq,
                BasebandPeakDb = bbPeakDb,
                InterfererRejectionDb = rejDb,
                BasebandSnrDb = bbSnr,
                CicInfo = cicInfo,
                HalfbandInfo = hbInfo,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "DDC x{0} ({1:F2} MSps -> {2:F2} kSps) | BB Tone={3:F1} kHz ({4:F1} dBFS) | Interferer Rej={5:F1} dB | BB SNR={6:F1} dB",
                    totalDecim, fsIn / 1e6, fsOut / 1e3, bbFreq / 1e3, bbPeakDb, rejDb, bbSnr)
            };
        }

        private static double[] RunCicDecimatorReal(double[] x, int stages, int rateR)
        {
            var integ = new double[stages];
            var combDelay = new double[stages];
            int outLen = x.Length / rateR;
            var y = new double[outLen];
            double invGain = 1.0 / Math.Pow(rateR, stages);

            int outIdx = 0;
            for (int n = 0; n < x.Length; n++)
            {
                double v = x[n];
                for (int s = 0; s < stages; s++)
                {
                    integ[s] += v;
                    v = integ[s];
                }

                if ((n % rateR) == rateR - 1 && outIdx < outLen)
                {
                    double c = v;
                    for (int s = 0; s < stages; s++)
                    {
                        double diff = c - combDelay[s];
                        combDelay[s] = c;
                        c = diff;
                    }
                    y[outIdx++] = c * invGain;
                }
            }
            return y;
        }

        private static double[] ApplyFirCausal(double[] x, double[] taps)
        {
            var y = new double[x.Length];
            for (int n = 0; n < x.Length; n++)
            {
                double acc = 0.0;
                int limit = Math.Min(taps.Length, n + 1);
                for (int k = 0; k < limit; k++)
                    acc += taps[k] * x[n - k];
                y[n] = acc;
            }
            return y;
        }
    }
}
