// =====================================================================
// ENF OcsFFT — Core / Power / CurrentAnalysis.cs
// ---------------------------------------------------------------------
// LX-10: Pure math engine for current waveform analysis over a shunt:
//   * Time-domain stats reused from LX-02 (FeatureExtractor)
//   * Trapezoidal Charge (C / mAh) & Energy (J / mWh) + offset drift audit
//   * Inrush detection, peak, 90%->10% exponential tau regression (R^2 gated)
//   * Two-state (sleep/active) bimodal segmentation + honest battery estimate
//   * Shunt burden & self-heating check
//   * GUM (JCGM 100) Type-A/Type-B uncertainty budget (k = 2)
// Status (§0.1-D5): Runs on live LX-01 current captures or offline/synthetic
// captures; hardware shunt module presence is gated via LabGating.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Units;

namespace Enf.OcsFFT.Core.Power
{
    public sealed class CurrentAnalysisOptions
    {
        public double ShuntOhms = 0.1;
        public double ShuntRatedWatts = 0.5;
        public double SupplyVolts = 3.3;
        public double ZeroOffsetAmps = 0.0;
        public double InrushThresholdK = 5.0;
        public double InrushMinDeltaAmps = 0.005;
        public double MinTauRSquared = 0.85;
        public double BatteryCapacityMah = 0.0;

        // GUM uncertainty inputs
        public double ShuntTolerancePct = 1.0;
        public double AmpGainErrorPct = 0.5;
        public double AmpOffsetErrorAmps = 0.001;
        public int AdcBits = 12;
        public double AdcFullScaleVolts = 3.3;
        public double AmpGain = 50.0;
    }

    public sealed class CurrentInrushResult
    {
        public bool Detected;
        public int StartIndex = -1;
        public int PeakIndex = -1;
        public int EndIndex = -1;
        public double SteadyStateAmps;
        public double SteadyStateNoiseSigma;
        public double PeakAmps;
        public double PeakTimeSeconds;
        public double DurationSeconds;
        public double ChargeMilliAmpHours;
        public double EnergyMilliWattHours;
        public double TauSeconds = double.NaN;
        public double TauRSquared = double.NaN;
        public bool TauFitAccepted;
        public string Note;
    }

    public sealed class CurrentStateSplitResult
    {
        public double LowThresholdAmps;
        public double HighThresholdAmps;
        public double SleepMeanAmps;
        public double ActiveMeanAmps;
        public double SleepDutyFraction;
        public double ActiveDutyFraction;
        public double AverageAmps;
        public double EstimatedBatteryHours = double.NaN;
        public string BatteryDisclaimer;
    }

    public sealed class CurrentBurdenResult
    {
        public double BurdenVoltsAtPeak;
        public double SupplyDropPct;
        public double SelfHeatingWatts;
        public double ShuntRatedWatts;
        public List<string> Warnings = new List<string>();
    }

    public sealed class GumUncertaintyResult
    {
        public double MeanAmps;
        public double CombinedStandardUncertaintyAmps;
        public double ExpandedUncertaintyAmps; // k = 2
        public double CoverageFactor = 2.0;
        public double ShuntComponent;
        public double GainComponent;
        public double OffsetComponent;
        public double QuantizationComponent;
        public double NoiseComponent;

        public string FormatSummary()
        {
            return "I = " + MeanAmps.ToString("0.######", CultureInfo.InvariantCulture)
                + " ± " + ExpandedUncertaintyAmps.ToString("0.######", CultureInfo.InvariantCulture)
                + " A (k=2)";
        }
    }

    public sealed class CurrentAnalysisResult
    {
        public int SampleCount;
        public double SampleRateHz;
        public double DurationSeconds;
        public double MeanAmps;
        public double RmsAmps;
        public double PeakAmps;
        public double MinAmps;
        public double PeakToPeakAmps;
        public double CrestFactor;
        public double ChargeCoulombs;
        public double ChargeMilliAmpHours;
        public double EnergyJoules;
        public double EnergyMilliWattHours;
        public double OffsetDriftCoulombs;
        public CurrentInrushResult Inrush;
        public CurrentStateSplitResult States;
        public CurrentBurdenResult Burden;
        public GumUncertaintyResult Uncertainty;
    }

    public static class CurrentAnalysis
    {
        public static CurrentAnalysisResult Analyze(
            double[] currentAmps,
            double sampleRateHz,
            double[] busVoltsOpt = null,
            CurrentAnalysisOptions options = null)
        {
            if (currentAmps == null) throw new ArgumentNullException("currentAmps");
            if (currentAmps.Length < 4) throw new ArgumentException("Need at least 4 samples.", "currentAmps");
            if (!(sampleRateHz > 0.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");

            CurrentAnalysisOptions opt = options ?? new CurrentAnalysisOptions();
            int n = currentAmps.Length;
            double dt = 1.0 / sampleRateHz;

            var corrected = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = currentAmps[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                    throw new ArgumentException("Non-finite current sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".", "currentAmps");
                corrected[i] = v - opt.ZeroOffsetAmps;
            }

            // Reuse LX-02 feature extractor for canonical time stats
            FeatureSet feats = FeatureExtractor.Compute(
                corrected, sampleRateHz,
                new FeatureOptions { IncludeSpectral = false, IncludeHilbert = false }, "A");

            double qCoulombs = 0.0;
            double eJoules = 0.0;
            for (int i = 0; i < n - 1; i++)
            {
                double i0 = corrected[i];
                double i1 = corrected[i + 1];
                qCoulombs += 0.5 * (i0 + i1) * dt;

                double v0 = busVoltsOpt != null && i < busVoltsOpt.Length ? busVoltsOpt[i] : opt.SupplyVolts;
                double v1 = busVoltsOpt != null && (i + 1) < busVoltsOpt.Length ? busVoltsOpt[i + 1] : opt.SupplyVolts;
                eJoules += 0.5 * (v0 * i0 + v1 * i1) * dt;
            }

            double duration = (n - 1) * dt;
            double rms = feats.GetValueOrNaN("rms");
            double mean = feats.GetValueOrNaN("mean");
            double peakAbs = feats.GetValueOrNaN("peak");
            double minVal = corrected[0];
            for (int i = 1; i < n; i++)
            {
                if (corrected[i] < minVal) minVal = corrected[i];
            }
            double p2p = feats.GetValueOrNaN("p2p");
            double crest = feats.GetValueOrNaN("crest");

            CurrentInrushResult inrush = AnalyzeInrush(corrected, busVoltsOpt, sampleRateHz, opt);
            CurrentStateSplitResult states = AnalyzeStates(corrected, opt);
            CurrentBurdenResult burden = AssessBurden(rms, peakAbs, opt);
            GumUncertaintyResult gum = ComputeUncertainty(mean, rms, inrush.SteadyStateNoiseSigma, opt);

            return new CurrentAnalysisResult
            {
                SampleCount = n,
                SampleRateHz = sampleRateHz,
                DurationSeconds = duration,
                MeanAmps = mean,
                RmsAmps = rms,
                PeakAmps = peakAbs,
                MinAmps = minVal,
                PeakToPeakAmps = p2p,
                CrestFactor = crest,
                ChargeCoulombs = qCoulombs,
                ChargeMilliAmpHours = qCoulombs / 3.6,
                EnergyJoules = eJoules,
                EnergyMilliWattHours = eJoules / 3.6,
                OffsetDriftCoulombs = opt.ZeroOffsetAmps * duration,
                Inrush = inrush,
                States = states,
                Burden = burden,
                Uncertainty = gum
            };
        }

        public static CurrentInrushResult AnalyzeInrush(
            double[] correctedAmps,
            double[] busVoltsOpt,
            double sampleRateHz,
            CurrentAnalysisOptions opt)
        {
            int n = correctedAmps.Length;
            double dt = 1.0 / sampleRateHz;

            // Steady-state estimated from the tail 20% of the capture
            int tailStart = Math.Max(0, (int)Math.Floor(n * 0.8));
            int tailLen = n - tailStart;
            var tail = new double[tailLen];
            Array.Copy(correctedAmps, tailStart, tail, 0, tailLen);
            Array.Sort(tail);
            double iSs = MedianSorted(tail);

            var absDev = new double[tailLen];
            for (int i = 0; i < tailLen; i++) absDev[i] = Math.Abs(tail[i] - iSs);
            Array.Sort(absDev);
            double sigmaSs = 1.482602218505602 * MedianSorted(absDev);
            double threshold = Math.Max(opt.InrushThresholdK * sigmaSs, opt.InrushMinDeltaAmps);

            int startIdx = -1;
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(correctedAmps[i] - iSs) > threshold)
                {
                    startIdx = i;
                    break;
                }
            }

            var res = new CurrentInrushResult
            {
                SteadyStateAmps = iSs,
                SteadyStateNoiseSigma = sigmaSs
            };

            if (startIdx < 0)
            {
                res.Note = "No excursion above steady-state threshold.";
                return res;
            }

            int peakIdx = startIdx;
            double maxDev = Math.Abs(correctedAmps[startIdx] - iSs);
            for (int i = startIdx + 1; i < n; i++)
            {
                double d = Math.Abs(correctedAmps[i] - iSs);
                if (d > maxDev)
                {
                    maxDev = d;
                    peakIdx = i;
                }
            }

            // Find end of inrush after peak (within threshold for at least 3 consecutive samples)
            int endIdx = n - 1;
            int settledCount = 0;
            for (int i = peakIdx + 1; i < n; i++)
            {
                if (Math.Abs(correctedAmps[i] - iSs) <= threshold)
                {
                    settledCount++;
                    if (settledCount >= 3)
                    {
                        endIdx = i - 2;
                        break;
                    }
                }
                else
                {
                    settledCount = 0;
                }
            }

            double qInrush = 0.0;
            double eInrush = 0.0;
            for (int i = startIdx; i < endIdx; i++)
            {
                double i0 = correctedAmps[i];
                double i1 = correctedAmps[i + 1];
                qInrush += 0.5 * (i0 + i1) * dt;
                double v0 = busVoltsOpt != null && i < busVoltsOpt.Length ? busVoltsOpt[i] : opt.SupplyVolts;
                double v1 = busVoltsOpt != null && (i + 1) < busVoltsOpt.Length ? busVoltsOpt[i + 1] : opt.SupplyVolts;
                eInrush += 0.5 * (v0 * i0 + v1 * i1) * dt;
            }

            res.Detected = true;
            res.StartIndex = startIdx;
            res.PeakIndex = peakIdx;
            res.EndIndex = endIdx;
            res.PeakAmps = correctedAmps[peakIdx];
            res.PeakTimeSeconds = peakIdx * dt;
            res.DurationSeconds = Math.Max(0, endIdx - startIdx) * dt;
            res.ChargeMilliAmpHours = qInrush / 3.6;
            res.EnergyMilliWattHours = eInrush / 3.6;

            // Exponential tau fit in 90% -> 10% decay window after peak
            double peakExcess = correctedAmps[peakIdx] - iSs;
            double absPeakExcess = Math.Abs(peakExcess);
            if (absPeakExcess > threshold)
            {
                var xs = new List<double>();
                var ys = new List<double>();
                for (int i = peakIdx; i <= endIdx; i++)
                {
                    double excess = correctedAmps[i] - iSs;
                    if (peakExcess < 0.0) excess = -excess;
                    double frac = excess / absPeakExcess;
                    if (frac <= 0.90 && frac >= 0.10 && excess > 0.0)
                    {
                        xs.Add((i - peakIdx) * dt);
                        ys.Add(Math.Log(excess));
                    }
                }

                if (xs.Count >= 4)
                {
                    double slope, intercept, r2;
                    LinearRegression(xs, ys, out slope, out intercept, out r2);
                    res.TauRSquared = r2;
                    if (slope < -1e-12 && !double.IsNaN(r2) && r2 >= opt.MinTauRSquared)
                    {
                        res.TauSeconds = -1.0 / slope;
                        res.TauFitAccepted = true;
                    }
                    else
                    {
                        res.Note = "Inrush decay fit rejected (R^2=" + r2.ToString("0.###", CultureInfo.InvariantCulture) + ").";
                    }
                }
                else
                {
                    res.Note = "Too few points in 90%->10% decay window for tau fit.";
                }
            }

            return res;
        }

        public static CurrentStateSplitResult AnalyzeStates(double[] correctedAmps, CurrentAnalysisOptions opt)
        {
            int n = correctedAmps.Length;
            double minV = correctedAmps[0];
            double maxV = correctedAmps[0];
            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = correctedAmps[i];
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
                sum += v;
            }
            double avg = sum / n;
            double span = maxV - minV;

            // Automatic Otsu-like threshold over 32 histogram bins for bimodal sleep/active
            double midThresh = 0.5 * (minV + maxV);
            if (span > 1e-12)
            {
                const int bins = 32;
                var counts = new int[bins];
                var sums = new double[bins];
                for (int i = 0; i < n; i++)
                {
                    int b = (int)Math.Floor((correctedAmps[i] - minV) / span * (bins - 1));
                    if (b < 0) b = 0;
                    if (b >= bins) b = bins - 1;
                    counts[b]++;
                    sums[b] += correctedAmps[i];
                }

                double bestVar = -1.0;
                int bestSplit = bins / 2;
                for (int s = 1; s < bins; s++)
                {
                    int c0 = 0, c1 = 0;
                    double s0 = 0.0, s1 = 0.0;
                    for (int b = 0; b < s; b++) { c0 += counts[b]; s0 += sums[b]; }
                    for (int b = s; b < bins; b++) { c1 += counts[b]; s1 += sums[b]; }
                    if (c0 == 0 || c1 == 0) continue;
                    double m0 = s0 / c0;
                    double m1 = s1 / c1;
                    double between = (double)c0 * c1 * (m0 - m1) * (m0 - m1);
                    if (between > bestVar)
                    {
                        bestVar = between;
                        bestSplit = s;
                    }
                }
                midThresh = minV + (bestSplit - 0.5) / (bins - 1) * span;
            }

            // Use bimodal cluster separation (fallback to span) for hysteresis
            double lowMeanEst = 0.0, highMeanEst = 0.0;
            int lowCntEst = 0, highCntEst = 0;
            for (int i = 0; i < n; i++)
            {
                if (correctedAmps[i] < midThresh) { lowMeanEst += correctedAmps[i]; lowCntEst++; }
                else { highMeanEst += correctedAmps[i]; highCntEst++; }
            }
            double modeGap = (lowCntEst > 0 && highCntEst > 0)
                ? Math.Abs((highMeanEst / highCntEst) - (lowMeanEst / lowCntEst))
                : span;
            double hyst = 0.05 * Math.Max(modeGap, 1e-12);
            double lowTh = midThresh - hyst;
            double highTh = midThresh + hyst;

            bool active = correctedAmps[0] >= midThresh;
            int activeCount = 0;
            int sleepCount = 0;
            double activeSum = 0.0;
            double sleepSum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = correctedAmps[i];
                if (active && v < lowTh) active = false;
                else if (!active && v > highTh) active = true;

                if (active)
                {
                    activeCount++;
                    activeSum += v;
                }
                else
                {
                    sleepCount++;
                    sleepSum += v;
                }
            }

            double sleepMean = sleepCount > 0 ? sleepSum / sleepCount : 0.0;
            double activeMean = activeCount > 0 ? activeSum / activeCount : 0.0;
            double batHours = double.NaN;
            if (opt.BatteryCapacityMah > 0.0 && avg > 1e-9)
            {
                batHours = opt.BatteryCapacityMah / (avg * 1000.0);
            }

            return new CurrentStateSplitResult
            {
                LowThresholdAmps = lowTh,
                HighThresholdAmps = highTh,
                SleepMeanAmps = sleepMean,
                ActiveMeanAmps = activeMean,
                SleepDutyFraction = (double)sleepCount / n,
                ActiveDutyFraction = (double)activeCount / n,
                AverageAmps = avg,
                EstimatedBatteryHours = batHours,
                BatteryDisclaimer = "Ideal average-current estimate (capacity_mAh / avg_mA); ignores temperature derating, Peukert effect, voltage droop under pulse peaks, and self-discharge."
            };
        }

        public static CurrentBurdenResult AssessBurden(double rmsAmps, double peakAmps, CurrentAnalysisOptions opt)
        {
            double r = Math.Max(0.0, opt.ShuntOhms);
            double vBurden = Math.Abs(peakAmps) * r;
            double dropPct = opt.SupplyVolts > 0.0 ? (vBurden / opt.SupplyVolts) * 100.0 : 0.0;
            double pShunt = rmsAmps * rmsAmps * r;

            var res = new CurrentBurdenResult
            {
                BurdenVoltsAtPeak = vBurden,
                SupplyDropPct = dropPct,
                SelfHeatingWatts = pShunt,
                ShuntRatedWatts = opt.ShuntRatedWatts
            };

            if (opt.ShuntRatedWatts > 0.0 && pShunt > opt.ShuntRatedWatts)
            {
                res.Warnings.Add("Shunt power (" + pShunt.ToString("0.###", CultureInfo.InvariantCulture)
                    + " W) exceeds rating (" + opt.ShuntRatedWatts.ToString("0.###", CultureInfo.InvariantCulture) + " W).");
            }
            if (dropPct > 5.0)
            {
                res.Warnings.Add("Shunt burden drops " + dropPct.ToString("F1", CultureInfo.InvariantCulture)
                    + "% of supply voltage at peak current.");
            }
            return res;
        }

        public static GumUncertaintyResult ComputeUncertainty(
            double meanAmps,
            double rmsAmps,
            double noiseSigmaAmps,
            CurrentAnalysisOptions opt)
        {
            double sqrt3 = Math.Sqrt(3.0);
            double sqrt12 = Math.Sqrt(12.0);
            double iScale = Math.Max(Math.Abs(rmsAmps), Math.Abs(meanAmps));

            double uShunt = ((opt.ShuntTolerancePct * 0.01) * iScale) / sqrt3;
            double uGain = ((opt.AmpGainErrorPct * 0.01) * iScale) / sqrt3;
            double uOffset = Math.Abs(opt.AmpOffsetErrorAmps) / sqrt3;

            double scaleAmpsPerVolt = (opt.ShuntOhms > 0.0 && opt.AmpGain > 0.0)
                ? 1.0 / (opt.ShuntOhms * opt.AmpGain)
                : 1.0;
            double lsbVolts = opt.AdcFullScaleVolts / Math.Pow(2.0, Math.Max(1, opt.AdcBits));
            double uQuant = (lsbVolts * scaleAmpsPerVolt) / sqrt12;
            double uNoise = Math.Max(0.0, noiseSigmaAmps);

            double uc = Math.Sqrt(
                uShunt * uShunt
                + uGain * uGain
                + uOffset * uOffset
                + uQuant * uQuant
                + uNoise * uNoise);

            return new GumUncertaintyResult
            {
                MeanAmps = meanAmps,
                CombinedStandardUncertaintyAmps = uc,
                ExpandedUncertaintyAmps = 2.0 * uc,
                CoverageFactor = 2.0,
                ShuntComponent = uShunt,
                GainComponent = uGain,
                OffsetComponent = uOffset,
                QuantizationComponent = uQuant,
                NoiseComponent = uNoise
            };
        }

        private static double MedianSorted(double[] sorted)
        {
            int n = sorted.Length;
            if (n == 0) return 0.0;
            if ((n & 1) == 1) return sorted[n / 2];
            return 0.5 * (sorted[n / 2 - 1] + sorted[n / 2]);
        }

        private static void LinearRegression(
            List<double> xs, List<double> ys,
            out double slope, out double intercept, out double rSquared)
        {
            int n = xs.Count;
            double sx = 0.0, sy = 0.0;
            for (int i = 0; i < n; i++) { sx += xs[i]; sy += ys[i]; }
            double mx = sx / n;
            double my = sy / n;
            double sxx = 0.0, sxy = 0.0, syy = 0.0;
            for (int i = 0; i < n; i++)
            {
                double dx = xs[i] - mx;
                double dy = ys[i] - my;
                sxx += dx * dx;
                sxy += dx * dy;
                syy += dy * dy;
            }
            if (sxx <= 0.0)
            {
                slope = 0.0;
                intercept = my;
                rSquared = 0.0;
                return;
            }
            slope = sxy / sxx;
            intercept = my - slope * mx;
            rSquared = syy > 0.0 ? (sxy * sxy) / (sxx * syy) : 1.0;
        }
    }
}
