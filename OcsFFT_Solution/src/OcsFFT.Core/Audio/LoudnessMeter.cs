// =====================================================================
// ENF OcsFFT — Core / Audio / LoudnessMeter.cs
// ---------------------------------------------------------------------
// LX-12: ITU-R BS.1770-5 / EBU R128 loudness & EBU Tech 3342 LRA engine:
//   * K-weighting filter (48 kHz exact spec coefficients + bilinear design
//     for arbitrary sample rates)
//   * 400 ms momentary blocks (75% overlap => 100 ms hop)
//   * 3000 ms short-term sliding window (100 ms hop)
//   * Dual-gate Integrated LUFS (-70 LKFS absolute, -10 LU relative)
//   * LRA (EBU Tech 3342: 10th to 95th percentile of gated short-term)
//   * 4x True-Peak (dBTP) via ITU-R BS.1770-5 Annex 2 polyphase FIR
//   * Optional YIN fundamental frequency (pitch/F0) estimator
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Audio
{
    public sealed class LoudnessResult
    {
        public double IntegratedLufs = double.NegativeInfinity;
        public double ShortTermMaxLufs = double.NegativeInfinity;
        public double MomentaryMaxLufs = double.NegativeInfinity;
        public double LoudnessRangeLu = 0.0;
        public double TruePeakDbtp = double.NegativeInfinity;
        public double TruePeakLinear = 0.0;
        public double[] MomentaryLufs = new double[0];
        public double[] ShortTermLufs = new double[0];
        public int GatedBlockCount;
    }

    public static class LoudnessMeter
    {
        public const double AbsoluteGateLkfs = -70.0;
        public const double RelativeGateOffsetLu = -10.0;
        public const double LraRelativeGateOffsetLu = -20.0;

        // ITU-R BS.1770-5 Annex 2: 4-phase, 12-tap-per-phase 4x interpolating FIR
        private static readonly double[][] TruePeakPhases =
        {
            new[] { 0.0017089843750, -0.0291748046875, -0.0189208984375, -0.0083007812500, 0.1301269531250, 0.9038085937500, 0.0974121093750, -0.1048583984375, 0.0566406250000, -0.0292968750000, 0.0144042968750, -0.0140380859375 },
            new[] { 0.0040283203125, -0.0279541015625, 0.0225830078125, -0.0581054687500, 0.2709960937500, 0.8186035156250, -0.1180419921875, 0.0446777343750, -0.0170898437500, 0.0048828125000, -0.0004882812500, -0.0061035156250 },
            new[] { 0.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000, 1.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000, 0.0000000000000 },
            new[] { -0.0061035156250, -0.0004882812500, 0.0048828125000, -0.0170898437500, 0.0446777343750, -0.1180419921875, 0.8186035156250, 0.2709960937500, -0.0581054687500, 0.0225830078125, -0.0279541015625, 0.0040283203125 }
        };

        public static LoudnessResult AnalyzeMono(double[] samples, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            return AnalyzeMultiChannel(new[] { samples }, sampleRateHz, new[] { 1.0 });
        }

        public static LoudnessResult AnalyzeStereo(double[] left, double[] right, double sampleRateHz)
        {
            if (left == null) throw new ArgumentNullException("left");
            if (right == null) throw new ArgumentNullException("right");
            if (left.Length != right.Length) throw new ArgumentException("Stereo channels must match in length.");
            return AnalyzeMultiChannel(new[] { left, right }, sampleRateHz, new[] { 1.0, 1.0 });
        }

        public static LoudnessResult AnalyzeMultiChannel(
            double[][] channels,
            double sampleRateHz,
            double[] channelWeights = null)
        {
            if (channels == null || channels.Length == 0)
                throw new ArgumentException("Need at least one audio channel.", "channels");
            if (!(sampleRateHz >= 8000.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz", "Sample rate must be >= 8000 Hz.");

            int chCount = channels.Length;
            int n = channels[0] != null ? channels[0].Length : 0;
            if (n == 0) throw new ArgumentException("Audio channels cannot be empty.");
            for (int c = 0; c < chCount; c++)
            {
                if (channels[c] == null || channels[c].Length != n)
                    throw new ArgumentException("All channels must be non-null and equal length.");
            }

            var weights = new double[chCount];
            for (int c = 0; c < chCount; c++)
            {
                weights[c] = (channelWeights != null && c < channelWeights.Length) ? channelWeights[c] : 1.0;
            }

            // Stage 1 (pre-filter shelf) & Stage 2 (RLB high-pass)
            double[] b1, a1, b2, a2;
            GetKWeightingCoefficients(sampleRateHz, out b1, out a1, out b2, out a2);

            var weighted = new double[chCount][];
            double truePeakLin = 0.0;
            for (int c = 0; c < chCount; c++)
            {
                double tp = ComputeTruePeakLinear(channels[c]);
                if (tp > truePeakLin) truePeakLin = tp;

                double[] s1 = ApplyBiquad(channels[c], b1, a1);
                weighted[c] = ApplyBiquad(s1, b2, a2);
            }

            double truePeakDb = truePeakLin > 0.0 ? 20.0 * Math.Log10(truePeakLin) : double.NegativeInfinity;

            int blockSamples = Math.Max(1, (int)Math.Round(0.400 * sampleRateHz)); // 400 ms
            int stepSamples = Math.Max(1, (int)Math.Round(0.100 * sampleRateHz));  // 100 ms (75% overlap)

            var blockEnergies = new List<double>();
            var momentaryList = new List<double>();
            double momentaryMax = double.NegativeInfinity;

            if (n < blockSamples)
            {
                // Fallback single short block for sub-400ms buffers
                double zSum = 0.0;
                for (int c = 0; c < chCount; c++)
                {
                    double acc = 0.0;
                    for (int i = 0; i < n; i++) acc += weighted[c][i] * weighted[c][i];
                    zSum += weights[c] * (acc / n);
                }
                double l = EnergyToLufs(zSum);
                blockEnergies.Add(zSum);
                momentaryList.Add(l);
                momentaryMax = l;
            }
            else
            {
                for (int start = 0; start + blockSamples <= n; start += stepSamples)
                {
                    double zSum = 0.0;
                    for (int c = 0; c < chCount; c++)
                    {
                        double acc = 0.0;
                        double[] w = weighted[c];
                        for (int i = start; i < start + blockSamples; i++) acc += w[i] * w[i];
                        zSum += weights[c] * (acc / blockSamples);
                    }
                    double l = EnergyToLufs(zSum);
                    blockEnergies.Add(zSum);
                    momentaryList.Add(l);
                    if (l > momentaryMax) momentaryMax = l;
                }
            }

            // First gate: absolute > -70 LKFS
            double sumAbsGated = 0.0;
            int absCount = 0;
            for (int j = 0; j < blockEnergies.Count; j++)
            {
                if (momentaryList[j] > AbsoluteGateLkfs)
                {
                    sumAbsGated += blockEnergies[j];
                    absCount++;
                }
            }

            double integrated = double.NegativeInfinity;
            int finalCount = 0;
            if (absCount > 0)
            {
                double gammaA = EnergyToLufs(sumAbsGated / absCount) + RelativeGateOffsetLu;
                double sumRelGated = 0.0;
                for (int j = 0; j < blockEnergies.Count; j++)
                {
                    if (momentaryList[j] > AbsoluteGateLkfs && momentaryList[j] > gammaA)
                    {
                        sumRelGated += blockEnergies[j];
                        finalCount++;
                    }
                }
                if (finalCount > 0)
                {
                    integrated = EnergyToLufs(sumRelGated / finalCount);
                }
            }

            // Short-term (3.0 s sliding window, 100 ms step => 30 momentary hops of 100 ms = 3s)
            int shortSamples = Math.Max(1, (int)Math.Round(3.0 * sampleRateHz));
            var shortEnergies = new List<double>();
            var shortList = new List<double>();
            double shortMax = double.NegativeInfinity;

            if (n >= shortSamples)
            {
                for (int start = 0; start + shortSamples <= n; start += stepSamples)
                {
                    double zSum = 0.0;
                    for (int c = 0; c < chCount; c++)
                    {
                        double acc = 0.0;
                        double[] w = weighted[c];
                        for (int i = start; i < start + shortSamples; i++) acc += w[i] * w[i];
                        zSum += weights[c] * (acc / shortSamples);
                    }
                    double l = EnergyToLufs(zSum);
                    shortEnergies.Add(zSum);
                    shortList.Add(l);
                    if (l > shortMax) shortMax = l;
                }
            }
            else if (momentaryList.Count > 0)
            {
                shortEnergies.AddRange(blockEnergies);
                shortList.AddRange(momentaryList);
                shortMax = momentaryMax;
            }

            // LRA (EBU Tech 3342): abs > -70, rel > -20 LU below ungated average of abs-gated short-term
            double lra = ComputeLra(shortEnergies, shortList);

            return new LoudnessResult
            {
                IntegratedLufs = integrated,
                ShortTermMaxLufs = shortMax,
                MomentaryMaxLufs = momentaryMax,
                LoudnessRangeLu = lra,
                TruePeakDbtp = truePeakDb,
                TruePeakLinear = truePeakLin,
                MomentaryLufs = momentaryList.ToArray(),
                ShortTermLufs = shortList.ToArray(),
                GatedBlockCount = finalCount
            };
        }

        /// <summary>4x oversampled True-Peak linear amplitude (ITU-R BS.1770-5 Annex 2).</summary>
        public static double ComputeTruePeakLinear(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double maxAbs = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double a = Math.Abs(x[i]);
                if (a > maxAbs) maxAbs = a;
            }

            // Apply polyphase 4x FIR across sample window
            int n = x.Length;
            for (int i = 0; i < n; i++)
            {
                for (int ph = 0; ph < 4; ph++)
                {
                    double[] taps = TruePeakPhases[ph];
                    double acc = 0.0;
                    for (int k = 0; k < taps.Length; k++)
                    {
                        int idx = i - 5 + k;
                        if (idx >= 0 && idx < n)
                        {
                            acc += x[idx] * taps[k];
                        }
                    }
                    double absAcc = Math.Abs(acc);
                    if (absAcc > maxAbs) maxAbs = absAcc;
                }
            }
            return maxAbs;
        }

        /// <summary>YIN fundamental frequency (pitch / F0) estimator in Hz, or NaN if unvoiced/periodic not found.</summary>
        public static double EstimatePitchYinHz(double[] samples, double sampleRateHz,
            double minFreqHz = 50.0, double maxFreqHz = 2000.0, double threshold = 0.15)
        {
            if (samples == null || samples.Length < 16) return double.NaN;
            if (!(sampleRateHz > 0.0)) return double.NaN;

            int minTau = Math.Max(2, (int)Math.Floor(sampleRateHz / maxFreqHz));
            int maxTau = Math.Min(samples.Length / 2, (int)Math.Ceiling(sampleRateHz / minFreqHz));
            if (maxTau <= minTau + 2) return double.NaN;

            int w = samples.Length - maxTau;
            if (w < 8) return double.NaN;

            var d = new double[maxTau + 1];
            for (int tau = 1; tau <= maxTau; tau++)
            {
                double sum = 0.0;
                for (int j = 0; j < w; j++)
                {
                    double diff = samples[j] - samples[j + tau];
                    sum += diff * diff;
                }
                d[tau] = sum;
            }

            // Cumulative mean normalized difference function
            var cmnd = new double[maxTau + 1];
            cmnd[0] = 1.0;
            double runningSum = 0.0;
            for (int tau = 1; tau <= maxTau; tau++)
            {
                runningSum += d[tau];
                cmnd[tau] = runningSum > 0.0 ? d[tau] * tau / runningSum : 1.0;
            }

            int bestTau = -1;
            for (int tau = minTau; tau < maxTau; tau++)
            {
                if (cmnd[tau] < threshold)
                {
                    while (tau + 1 <= maxTau && cmnd[tau + 1] < cmnd[tau]) tau++;
                    bestTau = tau;
                    break;
                }
            }

            if (bestTau < 0)
            {
                // Fallback to global minimum inside range if strictly below 0.5
                double minVal = double.PositiveInfinity;
                for (int tau = minTau; tau <= maxTau; tau++)
                {
                    if (cmnd[tau] < minVal) { minVal = cmnd[tau]; bestTau = tau; }
                }
                if (minVal >= 0.45 || bestTau < 0) return double.NaN;
            }

            // Parabolic interpolation around bestTau on raw difference function d[tau]
            double refinedTau = bestTau;
            if (bestTau > 1 && bestTau < maxTau)
            {
                double y0 = d[bestTau - 1];
                double y1 = d[bestTau];
                double y2 = d[bestTau + 1];
                double denom = 2.0 * (y0 + y2 - 2.0 * y1);
                if (Math.Abs(denom) > 1e-12)
                {
                    refinedTau = bestTau + (y0 - y2) / denom;
                }
            }
            return refinedTau > 0.0 ? sampleRateHz / refinedTau : double.NaN;
        }

        private static double ComputeLra(List<double> shortEnergies, List<double> shortList)
        {
            if (shortList.Count < 2) return 0.0;
            double sumAbs = 0.0;
            int countAbs = 0;
            for (int i = 0; i < shortList.Count; i++)
            {
                if (shortList[i] > AbsoluteGateLkfs)
                {
                    sumAbs += shortEnergies[i];
                    countAbs++;
                }
            }
            if (countAbs == 0) return 0.0;

            double relThresh = EnergyToLufs(sumAbs / countAbs) + LraRelativeGateOffsetLu;
            var gated = new List<double>();
            for (int i = 0; i < shortList.Count; i++)
            {
                if (shortList[i] > AbsoluteGateLkfs && shortList[i] > relThresh)
                {
                    gated.Add(shortList[i]);
                }
            }
            if (gated.Count < 2) return 0.0;
            gated.Sort();
            double p10 = PercentileSorted(gated, 0.10);
            double p95 = PercentileSorted(gated, 0.95);
            return Math.Max(0.0, p95 - p10);
        }

        private static double PercentileSorted(List<double> sorted, double q)
        {
            double pos = q * (sorted.Count - 1);
            int lo = (int)Math.Floor(pos);
            int hi = (int)Math.Ceiling(pos);
            if (lo == hi) return sorted[lo];
            double frac = pos - lo;
            return sorted[lo] * (1.0 - frac) + sorted[hi] * frac;
        }

        private static double EnergyToLufs(double z)
        {
            if (!(z > 0.0)) return double.NegativeInfinity;
            return -0.691 + 10.0 * Math.Log10(z);
        }

        public static void GetKWeightingCoefficients(double fs,
            out double[] b1, out double[] a1, out double[] b2, out double[] a2)
        {
            if (Math.Abs(fs - 48000.0) < 0.5)
            {
                b1 = new[] { 1.53512485958697, -2.69169618940638, 1.19839281085285 };
                a1 = new[] { 1.0, -1.69065929318241, 0.73248077421585 };
                b2 = new[] { 1.0, -2.0, 1.0 };
                a2 = new[] { 1.0, -1.99004745483398, 0.99007225036621 };
                return;
            }

            // Bilinear design matching ITU-R BS.1770-5 analog prototype parameters
            const double db = 3.999843853973347;
            const double f0Shelf = 1681.974450955533;
            const double qShelf = 0.7071752369554196;
            double k = Math.Tan(Math.PI * f0Shelf / fs);
            double vh = Math.Pow(10.0, db / 20.0);
            double vb = Math.Pow(vh, 0.4996667741545416);
            double a0 = 1.0 + k / qShelf + k * k;
            b1 = new[]
            {
                (vh + vb * k / qShelf + k * k) / a0,
                2.0 * (k * k - vh) / a0,
                (vh - vb * k / qShelf + k * k) / a0
            };
            a1 = new[]
            {
                1.0,
                2.0 * (k * k - 1.0) / a0,
                (1.0 - k / qShelf + k * k) / a0
            };

            const double f0Hp = 38.13547087602444;
            const double qHp = 0.5003270373238773;
            double kh = Math.Tan(Math.PI * f0Hp / fs);
            double a0h = 1.0 + kh / qHp + kh * kh;
            b2 = new[] { 1.0 / a0h, -2.0 / a0h, 1.0 / a0h };
            a2 = new[] { 1.0, 2.0 * (kh * kh - 1.0) / a0h, (1.0 - kh / qHp + kh * kh) / a0h };
        }

        private static double[] ApplyBiquad(double[] x, double[] b, double[] a)
        {
            var y = new double[x.Length];
            double z1 = 0.0, z2 = 0.0;
            double b0 = b[0], b1 = b[1], b2 = b[2];
            double a1 = a[1], a2 = a[2];
            for (int i = 0; i < x.Length; i++)
            {
                double xi = x[i];
                double yi = b0 * xi + z1;
                z1 = b1 * xi - a1 * yi + z2;
                z2 = b2 * xi - a2 * yi;
                y[i] = yi;
            }
            return y;
        }
    }
}
