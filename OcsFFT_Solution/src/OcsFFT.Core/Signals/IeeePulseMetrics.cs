// =====================================================================
// ENF OcsFFT — Core / Signals / IeeePulseMetrics.cs
// ---------------------------------------------------------------------
// R181: IEEE Std 181-2011 / IEEE Std 1057 / JEDEC JESD65B single-pass
// precision pulse, transition, state-level, and clock-jitter engine.
//
// Engineering standards enforced:
//   1. IEEE Std 181-2011 State Levels: 256-bin bimodal amplitude histogram
//      finds State 0 (Vbase) and State 1 (Vtop) centroids (Vamp = Vtop - Vbase)
//      on pulse/clock signals so ringing spikes do NOT corrupt 10%/50%/90%
//      thresholds, while quantifying Positive Overshoot (%) and Negative
//      Undershoot / Preshoot (%). Unimodal signals (sine/triangle) fall back
//      cleanly to Vmin / Vmax.
//   2. IEEE Std 1057 Moments: Single O(N) pass computes Vmin, Vmax, Vpp,
//      Mean (DC), Total RMS, True AC RMS (sigma = sqrt(max(0, RMS^2 - Mean^2))),
//      and Crest Factor (|Vpeak| / RMS).
//   3. Sub-Sample Linear Crossing Interpolation + Schmitt Arming:
//      Eliminates +/-1 sample integer period quantization jitter on non-integer
//      f_s / f_0 ratios, guarantees exact cycle time conservation
//      (PosWidth + NegWidth == Period), and computes Rising / Falling Slew Rates
//      (dV/dt = (Vhigh - Vlow) / t_edge in V/s).
//   4. JEDEC JESD65B Clock Jitter: Computes Period Jitter (TIE RMS & Pk-Pk)
//      and Cycle-to-Cycle Jitter (J_cc RMS & Pk-Pk = |T_{k+1} - T_k|).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Reference level law for relative (%) thresholds.</summary>
    public enum IeeeReferenceMode
    {
        /// <summary>IEEE Std 181-2011 bimodal histogram state levels (Vbase / Vtop) when bimodal; Vmin / Vmax otherwise.</summary>
        Ieee181TopBase = 0,

        /// <summary>Peak excursion levels (Vmin / Vmax).</summary>
        PeakMinMax = 1
    }

    /// <summary>Sub-sample precision metrics of one complete rising-to-rising cycle.</summary>
    public sealed class IeeeCycleRecord
    {
        public double StartTimeSeconds;
        public double PeriodSeconds;
        public double FrequencyHz;
        public double PositiveWidthSeconds;
        public double NegativeWidthSeconds;
        public double Duty;
        public double RiseSeconds;
        public double FallSeconds;
        public double RisingSlewVoltsPerSec;
        public double FallingSlewVoltsPerSec;
        public double C2CJitterSeconds;
        public double Vmin;
        public double Vmax;
        public double Vpp;
        public double Mean;
        public double Rms;
    }

    /// <summary>Complete IEEE 181 / IEEE 1057 / JEDEC JESD65B measurement report over [StartIndex..EndIndex].</summary>
    public sealed class IeeePulseReport
    {
        public int StartIndex;
        public int EndIndex;
        public int SampleCount;

        // IEEE 1057 Block Moments
        public double Vmin;
        public double Vmax;
        public double Vpp;
        public double Mean;
        public double Rms;
        public double AcRms;
        public double CrestFactor;

        // IEEE 181 State Levels & Aberrations
        public bool IsBimodal;
        public double Vbase;
        public double Vtop;
        public double Vamp;
        public double OvershootPosPercent;
        public double OvershootNegPercent;
        public double ResolvedLowVolts;
        public double ResolvedMidVolts;
        public double ResolvedHighVolts;

        // Multi-Cycle Sub-Sample Means
        public int CycleCount;
        public double MeanPeriodSeconds;
        public double MeanFrequencyHz;
        public double MeanPositiveWidthSeconds;
        public double MeanNegativeWidthSeconds;
        public double MeanDuty;
        public double MeanRiseSeconds;
        public double MeanFallSeconds;
        public double MeanRisingSlewVoltsPerSec;
        public double MeanFallingSlewVoltsPerSec;

        // JEDEC JESD65B Clock Jitter
        public double PeriodJitterRmsSeconds;
        public double PeriodJitterPpSeconds;
        public double C2CJitterRmsSeconds;
        public double C2CJitterPpSeconds;

        public List<IeeeCycleRecord> Cycles;
    }

    /// <summary>Stateless single-pass IEEE Std 181 / 1057 / JEDEC JESD65B analyzer.</summary>
    public static class IeeePulseMetrics
    {
        private const int StateHistogramBins = 256;

        /// <summary>Analyze the entire sample array.</summary>
        public static IeeePulseReport Analyze(
            double[] samples,
            double sampleRateHz,
            ThresholdSet thresholds,
            IeeeReferenceMode referenceMode)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length == 0)
            {
                return EmptyReport(0, -1);
            }
            return Analyze(samples, sampleRateHz, 0, samples.Length - 1, thresholds, referenceMode);
        }

        /// <summary>Analyze a gated sample slice [i0..i1] inclusive.</summary>
        public static IeeePulseReport Analyze(
            double[] samples,
            double sampleRateHz,
            int i0,
            int i1,
            ThresholdSet thresholds,
            IeeeReferenceMode referenceMode)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (thresholds == null) thresholds = ThresholdSet.Relative10_50_90();
            if (i0 < 0) i0 = 0;
            if (i1 >= samples.Length) i1 = samples.Length - 1;
            if (i1 < i0)
            {
                return EmptyReport(i0, i1);
            }

            int n = i1 - i0 + 1;
            var report = EmptyReport(i0, i1);
            report.SampleCount = n;

            // ---- Fused Pass 1: IEEE 1057 moments + min/max ----
            double vmin = double.PositiveInfinity;
            double vmax = double.NegativeInfinity;
            double sum = 0.0;
            double sumSq = 0.0;
            int validCount = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < vmin) vmin = v;
                if (v > vmax) vmax = v;
                sum += v;
                sumSq += v * v;
                validCount++;
            }
            if (validCount == 0)
            {
                return report;
            }

            double vpp = vmax - vmin;
            double mean = sum / validCount;
            double meanSq = sumSq / validCount;
            double rms = Math.Sqrt(Math.Max(0.0, meanSq));
            double acVar = Math.Max(0.0, meanSq - mean * mean);
            double acRms = Math.Sqrt(acVar);
            double peakAbs = Math.Max(Math.Abs(vmin), Math.Abs(vmax));

            report.Vmin = vmin;
            report.Vmax = vmax;
            report.Vpp = vpp;
            report.Mean = mean;
            report.Rms = rms;
            report.AcRms = acRms;
            report.CrestFactor = rms > 1e-15 ? (peakAbs / rms) : 0.0;

            // ---- IEEE Std 181-2011 256-bin Bimodal State Level Extraction ----
            double vbase = vmin;
            double vtop = vmax;
            bool isBimodal = false;
            double osPosPct = 0.0;
            double osNegPct = 0.0;

            if (vpp > 1e-12 && validCount >= 8)
            {
                var counts = new int[StateHistogramBins];
                double invW = StateHistogramBins / vpp;
                for (int i = i0; i <= i1; i++)
                {
                    double v = samples[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    int b = (int)Math.Floor((v - vmin) * invW);
                    if (b < 0) b = 0;
                    else if (b >= StateHistogramBins) b = StateHistogramBins - 1;
                    counts[b]++;
                }

                int half = StateHistogramBins / 2;
                int loIdx = 0;
                int loCnt = -1;
                for (int k = 0; k < half; k++)
                {
                    int c3 = counts[k]
                        + (k > 0 ? counts[k - 1] : 0)
                        + (k + 1 < half ? counts[k + 1] : 0);
                    if (c3 > loCnt)
                    {
                        loCnt = c3;
                        loIdx = k;
                    }
                }

                int hiIdx = half;
                int hiCnt = -1;
                for (int k = half; k < StateHistogramBins; k++)
                {
                    int c3 = counts[k]
                        + (k > half ? counts[k - 1] : 0)
                        + (k + 1 < StateHistogramBins ? counts[k + 1] : 0);
                    if (c3 > hiCnt)
                    {
                        hiCnt = c3;
                        hiIdx = k;
                    }
                }

                int valleyCnt = validCount;
                for (int k = loIdx; k <= hiIdx; k++)
                {
                    if (counts[k] < valleyCnt) valleyCnt = counts[k];
                }

                double binW = vpp / StateHistogramBins;
                double candBase = vmin + (loIdx + 0.5) * binW;
                double candTop = vmin + (hiIdx + 0.5) * binW;
                int minModeSupport = Math.Max(4, (int)(0.06 * validCount));
                int smallerMode = Math.Min(loCnt, hiCnt);

                if ((candTop - candBase) >= 0.20 * vpp
                    && smallerMode >= minModeSupport
                    && valleyCnt <= 0.45 * smallerMode)
                {
                    long wLo = 0;
                    double sLo = 0.0;
                    int loStart = Math.Max(0, loIdx - 2);
                    int loEnd = Math.Min(half - 1, loIdx + 2);
                    for (int k = loStart; k <= loEnd; k++)
                    {
                        wLo += counts[k];
                        sLo += counts[k] * (vmin + (k + 0.5) * binW);
                    }

                    long wHi = 0;
                    double sHi = 0.0;
                    int hiStart = Math.Max(half, hiIdx - 2);
                    int hiEnd = Math.Min(StateHistogramBins - 1, hiIdx + 2);
                    for (int k = hiStart; k <= hiEnd; k++)
                    {
                        wHi += counts[k];
                        sHi += counts[k] * (vmin + (k + 0.5) * binW);
                    }

                    if (wLo > 0 && wHi > 0 && (sHi / wHi) > (sLo / wLo))
                    {
                        isBimodal = true;
                        vbase = sLo / wLo;
                        vtop = sHi / wHi;
                        double stateAmp = vtop - vbase;
                        if (stateAmp > 1e-12)
                        {
                            osPosPct = Math.Max(0.0, (vmax - vtop) / stateAmp * 100.0);
                            osNegPct = Math.Max(0.0, (vbase - vmin) / stateAmp * 100.0);
                        }
                    }
                }
            }

            report.IsBimodal = isBimodal;
            report.Vbase = vbase;
            report.Vtop = vtop;
            report.Vamp = vtop - vbase;
            report.OvershootPosPercent = osPosPct;
            report.OvershootNegPercent = osNegPct;

            double refLo = (referenceMode == IeeeReferenceMode.Ieee181TopBase && isBimodal) ? vbase : vmin;
            double refHi = (referenceMode == IeeeReferenceMode.Ieee181TopBase && isBimodal) ? vtop : vmax;
            if (refHi < refLo)
            {
                refLo = vmin;
                refHi = vmax;
            }

            double lowV;
            double midV;
            double highV;
            thresholds.Levels(refLo, refHi, out lowV, out midV, out highV);
            report.ResolvedLowVolts = lowV;
            report.ResolvedMidVolts = midV;
            report.ResolvedHighVolts = highV;

            if (!(highV > midV && midV > lowV) || n < 2)
            {
                return report;
            }

            // ---- Sub-Sample Schmitt-Armed Crossing Extraction ----
            double spanHalf = Math.Min(midV - lowV, highV - midV);
            double band = Math.Max(0.0, Math.Min(0.05 * vpp, 0.25 * spanHalf));

            var riseIdx = new List<int>();
            var riseTime = new List<double>();
            var fallIdx = new List<int>();
            var fallTime = new List<double>();

            bool upArmed = samples[i0] < midV;
            bool downArmed = samples[i0] > midV;

            for (int i = i0 + 1; i <= i1; i++)
            {
                double s = samples[i];
                if (double.IsNaN(s) || double.IsInfinity(s)) continue;

                if (!upArmed)
                {
                    if (s < midV - band) upArmed = true;
                }
                else if (s >= midV + band)
                {
                    int m = i;
                    while (m > i0 + 1 && !(samples[m - 1] < midV && samples[m] >= midV))
                    {
                        m--;
                    }
                    riseIdx.Add(m);
                    riseTime.Add(InterpolateCrossing(samples, m, midV));
                    upArmed = false;
                }

                if (!downArmed)
                {
                    if (s > midV + band) downArmed = true;
                }
                else if (s <= midV - band)
                {
                    int m = i;
                    while (m > i0 + 1 && !(samples[m - 1] >= midV && samples[m] < midV))
                    {
                        m--;
                    }
                    fallIdx.Add(m);
                    fallTime.Add(InterpolateCrossing(samples, m, midV));
                    downArmed = false;
                }
            }

            // Single-edge fallback when fewer than 2 rising crossings exist in a short gate
            if (riseIdx.Count < 2)
            {
                double singleRise = ThresholdMath.RiseTime(samples, sampleRateHz, i0, i1, thresholds);
                double singleFall = ThresholdMath.FallTime(samples, sampleRateHz, i0, i1, thresholds);
                report.MeanRiseSeconds = singleRise;
                report.MeanFallSeconds = singleFall;
                if (!double.IsNaN(singleRise) && singleRise > 1e-15)
                {
                    report.MeanRisingSlewVoltsPerSec = (highV - lowV) / singleRise;
                }
                if (!double.IsNaN(singleFall) && singleFall > 1e-15)
                {
                    report.MeanFallingSlewVoltsPerSec = (highV - lowV) / singleFall;
                }
                return report;
            }

            int fallCur = 0;
            int prevFallSample = i0;
            double sumPeriod = 0.0;
            double sumPosW = 0.0;
            double sumNegW = 0.0;
            double sumDuty = 0.0;
            int dutyN = 0;
            double sumRise = 0.0;
            int riseN = 0;
            double sumFall = 0.0;
            int fallN = 0;
            double sumSlewPos = 0.0;
            int slewPosN = 0;
            double sumSlewNeg = 0.0;
            int slewNegN = 0;

            for (int k = 0; k + 1 < riseIdx.Count; k++)
            {
                int rIdx = riseIdx[k];
                double rT = riseTime[k];
                int rnIdx = riseIdx[k + 1];
                double rnT = riseTime[k + 1];
                if (rnT <= rT || rnIdx <= rIdx) continue;

                while (fallCur < fallIdx.Count && fallTime[fallCur] <= rT)
                {
                    prevFallSample = fallIdx[fallCur];
                    fallCur++;
                }
                bool hasFall = fallCur < fallIdx.Count && fallTime[fallCur] < rnT;
                int fIdx = hasFall ? fallIdx[fallCur] : -1;
                double fT = hasFall ? fallTime[fallCur] : 0.0;

                double periodSec = (rnT - rT) / sampleRateHz;
                double freqHz = 1.0 / periodSec;
                double posW = hasFall ? ((fT - rT) / sampleRateHz) : double.NaN;
                double negW = hasFall ? ((rnT - fT) / sampleRateHz) : double.NaN;
                double duty = hasFall ? (posW / periodSec) : double.NaN;

                // Per-cycle block stats over [rIdx .. rnIdx)
                double cMin = samples[rIdx];
                double cMax = samples[rIdx];
                double cSum = 0.0;
                double cSq = 0.0;
                int cCount = rnIdx - rIdx;
                for (int m = rIdx; m < rnIdx; m++)
                {
                    double cv = samples[m];
                    if (cv < cMin) cMin = cv;
                    if (cv > cMax) cMax = cv;
                    cSum += cv;
                    cSq += cv * cv;
                }

                // Bounded sub-sample Rise Time & Rising Slew Rate
                int endRise = hasFall ? fIdx : rnIdx;
                double riseSec = ComputeBoundedRiseSeconds(samples, i0, prevFallSample, rIdx, endRise, lowV, highV, sampleRateHz);
                double slewPos = (!double.IsNaN(riseSec) && riseSec > 1e-15) ? ((highV - lowV) / riseSec) : double.NaN;

                // Bounded sub-sample Fall Time & Falling Slew Rate
                double fallSec = hasFall
                    ? ComputeBoundedFallSeconds(samples, i0, rIdx, fIdx, rnIdx, lowV, highV, sampleRateHz)
                    : double.NaN;
                double slewNeg = (!double.IsNaN(fallSec) && fallSec > 1e-15) ? ((highV - lowV) / fallSec) : double.NaN;

                var rec = new IeeeCycleRecord
                {
                    StartTimeSeconds = (rT - i0) / sampleRateHz,
                    PeriodSeconds = periodSec,
                    FrequencyHz = freqHz,
                    PositiveWidthSeconds = posW,
                    NegativeWidthSeconds = negW,
                    Duty = duty,
                    RiseSeconds = riseSec,
                    FallSeconds = fallSec,
                    RisingSlewVoltsPerSec = slewPos,
                    FallingSlewVoltsPerSec = slewNeg,
                    C2CJitterSeconds = 0.0,
                    Vmin = cMin,
                    Vmax = cMax,
                    Vpp = cMax - cMin,
                    Mean = cSum / cCount,
                    Rms = Math.Sqrt(Math.Max(0.0, cSq / cCount))
                };
                report.Cycles.Add(rec);

                sumPeriod += periodSec;
                if (hasFall)
                {
                    sumPosW += posW;
                    sumNegW += negW;
                    sumDuty += duty;
                    dutyN++;
                }
                if (!double.IsNaN(riseSec))
                {
                    sumRise += riseSec;
                    riseN++;
                }
                if (!double.IsNaN(fallSec))
                {
                    sumFall += fallSec;
                    fallN++;
                }
                if (!double.IsNaN(slewPos))
                {
                    sumSlewPos += slewPos;
                    slewPosN++;
                }
                if (!double.IsNaN(slewNeg))
                {
                    sumSlewNeg += slewNeg;
                    slewNegN++;
                }
            }

            int cycN = report.Cycles.Count;
            report.CycleCount = cycN;
            if (cycN > 0)
            {
                report.MeanPeriodSeconds = sumPeriod / cycN;
                report.MeanFrequencyHz = report.MeanPeriodSeconds > 0.0 ? (1.0 / report.MeanPeriodSeconds) : double.NaN;
                if (dutyN > 0)
                {
                    report.MeanPositiveWidthSeconds = sumPosW / dutyN;
                    report.MeanNegativeWidthSeconds = sumNegW / dutyN;
                    report.MeanDuty = sumDuty / dutyN;
                }
                if (riseN > 0) report.MeanRiseSeconds = sumRise / riseN;
                if (fallN > 0) report.MeanFallSeconds = sumFall / fallN;
                if (slewPosN > 0) report.MeanRisingSlewVoltsPerSec = sumSlewPos / slewPosN;
                if (slewNegN > 0) report.MeanFallingSlewVoltsPerSec = sumSlewNeg / slewNegN;
            }

            // ---- JEDEC JESD65B Period Jitter (TIE) & Cycle-to-Cycle Jitter (J_cc) ----
            if (cycN >= 2)
            {
                double pMean = report.MeanPeriodSeconds;
                double tieVar = 0.0;
                double pMin = report.Cycles[0].PeriodSeconds;
                double pMax = pMin;
                double c2cSq = 0.0;
                double c2cMax = 0.0;

                for (int k = 0; k < cycN; k++)
                {
                    double p = report.Cycles[k].PeriodSeconds;
                    double dp = p - pMean;
                    tieVar += dp * dp;
                    if (p < pMin) pMin = p;
                    if (p > pMax) pMax = p;

                    if (k > 0)
                    {
                        double c2c = Math.Abs(p - report.Cycles[k - 1].PeriodSeconds);
                        report.Cycles[k].C2CJitterSeconds = c2c;
                        c2cSq += c2c * c2c;
                        if (c2c > c2cMax) c2cMax = c2c;
                    }
                }
                report.Cycles[0].C2CJitterSeconds = report.Cycles[1].C2CJitterSeconds;
                report.PeriodJitterRmsSeconds = Math.Sqrt(tieVar / cycN);
                report.PeriodJitterPpSeconds = pMax - pMin;
                report.C2CJitterRmsSeconds = Math.Sqrt(c2cSq / (cycN - 1));
                report.C2CJitterPpSeconds = c2cMax;
            }

            return report;
        }

        private static IeeePulseReport EmptyReport(int i0, int i1)
        {
            return new IeeePulseReport
            {
                StartIndex = i0,
                EndIndex = i1,
                SampleCount = 0,
                MeanPeriodSeconds = double.NaN,
                MeanFrequencyHz = double.NaN,
                MeanPositiveWidthSeconds = double.NaN,
                MeanNegativeWidthSeconds = double.NaN,
                MeanDuty = double.NaN,
                MeanRiseSeconds = double.NaN,
                MeanFallSeconds = double.NaN,
                MeanRisingSlewVoltsPerSec = double.NaN,
                MeanFallingSlewVoltsPerSec = double.NaN,
                PeriodJitterRmsSeconds = double.NaN,
                PeriodJitterPpSeconds = double.NaN,
                C2CJitterRmsSeconds = double.NaN,
                C2CJitterPpSeconds = double.NaN,
                Cycles = new List<IeeeCycleRecord>()
            };
        }

        private static double InterpolateCrossing(double[] x, int idx, double level)
        {
            double a = x[idx - 1];
            double b = x[idx];
            double d = b - a;
            if (Math.Abs(d) <= 1e-30) return idx;
            return (idx - 1) + (level - a) / d;
        }

        private static double ComputeBoundedRiseSeconds(
            double[] x, int gateStart, int prevFall, int rIdx, int endRise,
            double lowV, double highV, double fs)
        {
            int scanStart = Math.Max(gateStart, prevFall);
            int iLow = -1;
            for (int i = rIdx; i >= scanStart; i--)
            {
                if (x[i] <= lowV) { iLow = i; break; }
            }
            if (iLow < 0) return double.NaN;

            int iHigh = -1;
            for (int i = rIdx; i <= endRise; i++)
            {
                if (x[i] >= highV) { iHigh = i; break; }
            }
            if (iHigh < 0 || iHigh < iLow) return double.NaN;

            int stepLo = -1;
            for (int i = Math.Max(gateStart + 1, iLow + 1); i <= iHigh; i++)
            {
                if (x[i - 1] < lowV && lowV <= x[i]) stepLo = i;
            }
            if (stepLo < 0 && x[iLow] == lowV && iLow > gateStart && x[iLow - 1] < lowV)
            {
                stepLo = iLow;
            }
            if (stepLo < 0) return double.NaN;

            int stepHi = -1;
            for (int i = stepLo; i <= iHigh; i++)
            {
                if (x[i - 1] < highV && highV <= x[i]) { stepHi = i; break; }
            }
            if (stepHi < 0) return double.NaN;

            double dt = (InterpolateCrossing(x, stepHi, highV) - InterpolateCrossing(x, stepLo, lowV)) / fs;
            return dt >= 0.0 ? dt : double.NaN;
        }

        private static double ComputeBoundedFallSeconds(
            double[] x, int gateStart, int rIdx, int fIdx, int rnIdx,
            double lowV, double highV, double fs)
        {
            int scanStart = Math.Max(gateStart, rIdx);
            int iHigh = -1;
            for (int i = fIdx; i >= scanStart; i--)
            {
                if (x[i] >= highV) { iHigh = i; break; }
            }
            if (iHigh < 0) return double.NaN;

            int iLow = -1;
            for (int i = fIdx; i <= rnIdx; i++)
            {
                if (x[i] <= lowV) { iLow = i; break; }
            }
            if (iLow < 0 || iLow < iHigh) return double.NaN;

            int stepHi = -1;
            for (int i = Math.Max(gateStart + 1, iHigh + 1); i <= iLow; i++)
            {
                if (x[i - 1] >= highV && highV > x[i]) stepHi = i;
            }
            if (stepHi < 0) return double.NaN;

            int stepLo = -1;
            for (int i = stepHi; i <= iLow; i++)
            {
                if (x[i - 1] >= lowV && lowV > x[i]) { stepLo = i; break; }
            }
            if (stepLo < 0) return double.NaN;

            double dt = (InterpolateCrossing(x, stepLo, lowV) - InterpolateCrossing(x, stepHi, highV)) / fs;
            return dt >= 0.0 ? dt : double.NaN;
        }
    }
}
