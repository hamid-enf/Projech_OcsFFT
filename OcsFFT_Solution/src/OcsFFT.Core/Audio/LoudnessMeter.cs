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
        public bool MomentaryValid;
        public bool ShortTermValid;
        public bool LraValid;
    }

    public static class LoudnessMeter
    {
        public const double AbsoluteGateLkfs = -70.0;
        public const double RelativeGateOffsetLu = -10.0;
        public const double LraRelativeGateOffsetLu = -20.0;

        // ITU-R BS.1770-5 Annex 2: 4-phase, 12-tap-per-phase 4x interpolating FIR
        private static readonly double[][] TruePeakPhases =
        {
            new[] { 0.0017089843750, 0.0109863281250, -0.0196533203125, 0.0332031250000, -0.0594482421875, 0.1373291015625, 0.9721679687500, -0.1022949218750, 0.0476074218750, -0.0266113281250, 0.0148925781250, -0.0083007812500 },
            new[] { -0.0291748046875, 0.0292968750000, -0.0517578125000, 0.0891113281250, -0.1665039062500, 0.4650878906250, 0.7797851562500, -0.2003173828125, 0.1015625000000, -0.0582275390625, 0.0330810546875, -0.0189208984375 },
            new[] { -0.0189208984375, 0.0330810546875, -0.0582275390625, 0.1015625000000, -0.2003173828125, 0.7797851562500, 0.4650878906250, -0.1665039062500, 0.0891113281250, -0.0517578125000, 0.0292968750000, -0.0291748046875 },
            new[] { -0.0083007812500, 0.0148925781250, -0.0266113281250, 0.0476074218750, -0.1022949218750, 0.9721679687500, 0.1373291015625, -0.0594482421875, 0.0332031250000, -0.0196533203125, 0.0109863281250, 0.0017089843750 }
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
                GatedBlockCount = finalCount,
                MomentaryValid = n >= blockSamples,
                ShortTermValid = n >= shortSamples,
                LraValid = n >= shortSamples && shortList.Count >= 2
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

        internal static double[] GetTruePeakPhase(int phase)
        {
            return TruePeakPhases[phase];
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

    public sealed class LoudnessMeterSnapshot
    {
        public double MomentaryLufs = double.NegativeInfinity;
        public double ShortTermLufs = double.NegativeInfinity;
        public double IntegratedLufs = double.NegativeInfinity;
        public double LoudnessRangeLu = 0.0;
        public double TruePeakDbtp = double.NegativeInfinity;
        public double TruePeakHoldDbtp = double.NegativeInfinity;
        public bool TruePeakOverLatch;
        public double ElapsedSeconds;
        public bool MomentaryValid;
        public bool ShortTermValid;
        public bool LraValid;
        public double[] MomentaryHistory = new double[0];
        public double[] ShortTermHistory = new double[0];
    }

    /// <summary>Stateful block-fed ITU-R BS.1770-5 / EBU R128 streaming meter for >= 20 Hz UI updates.</summary>
    public sealed class LoudnessMeterStream
    {
        private const int HistBins = 4000; // [-70.00, +10.00) LUFS at 0.02 LU resolution (fixed memory)
        private const double HistMinLufs = -70.0;
        private const double HistStepLu = 0.02;

        private readonly object _gate = new object();
        private double _fs;
        private double[] _b1, _a1, _b2, _a2;
        private double _z1a, _z2a, _z1b, _z2b;
        private readonly double[] _tpRing = new double[12];
        private int _tpPos;
        private long _totalSamples;

        private int _stepSamples;
        private double _stepAccumSq;
        private int _stepFilled;
        private readonly double[] _mRing = new double[4]; // 4 * 100ms = 400ms
        private readonly double[] _sRing = new double[30]; // 30 * 100ms = 3s
        private int _mCount, _sCount, _ringCursor;

        // O(1) bounded histogram accumulators for Integrated LUFS & LRA (zero unbounded list growth)
        private readonly int[] _intHistCount = new int[HistBins];
        private readonly double[] _intHistEnergy = new double[HistBins];
        private double _intAbsSumEnergy;
        private long _intAbsCount;

        private readonly int[] _lraHistCount = new int[HistBins];
        private double _lraAbsSumEnergy;
        private long _lraAbsCount;

        private double _cachedIntegrated = double.NegativeInfinity;
        private double _cachedLra;
        private readonly double[] _mHist = new double[600];
        private readonly double[] _sHist = new double[600];
        private int _histCount, _histHead;

        private double _tpMaxLin;
        private double _tpHoldDb = double.NegativeInfinity;
        private bool _tpOver;
        private LoudnessMeterSnapshot _snapshot = new LoudnessMeterSnapshot();

        public LoudnessMeterStream(double sampleRateHz = 48000.0)
        {
            Configure(sampleRateHz);
        }

        public void Reset()
        {
            lock (_gate)
            {
                _z1a = _z2a = _z1b = _z2b = 0.0;
                Array.Clear(_tpRing, 0, _tpRing.Length);
                Array.Clear(_mRing, 0, _mRing.Length);
                Array.Clear(_sRing, 0, _sRing.Length);
                _tpPos = 0;
                _totalSamples = 0;
                _stepAccumSq = 0.0;
                _stepFilled = 0;
                _mCount = _sCount = _ringCursor = 0;
                Array.Clear(_intHistCount, 0, HistBins);
                Array.Clear(_intHistEnergy, 0, HistBins);
                _intAbsSumEnergy = 0.0;
                _intAbsCount = 0;
                Array.Clear(_lraHistCount, 0, HistBins);
                _lraAbsSumEnergy = 0.0;
                _lraAbsCount = 0;
                _cachedIntegrated = double.NegativeInfinity;
                _cachedLra = 0.0;
                _histCount = _histHead = 0;
                _tpMaxLin = 0.0;
                _tpHoldDb = double.NegativeInfinity;
                _tpOver = false;
                _snapshot = new LoudnessMeterSnapshot();
            }
        }

        public void Configure(double sampleRateHz)
        {
            if (!(sampleRateHz >= 8000.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            lock (_gate)
            {
                _fs = sampleRateHz;
                LoudnessMeter.GetKWeightingCoefficients(sampleRateHz, out _b1, out _a1, out _b2, out _a2);
                _stepSamples = Math.Max(1, (int)Math.Round(0.100 * sampleRateHz));
                Reset();
            }
        }

        public LoudnessMeterSnapshot Snapshot
        {
            get { lock (_gate) { return _snapshot; } }
        }

        private static int LufsToBin(double lufs)
        {
            int idx = (int)Math.Floor((lufs - HistMinLufs) / HistStepLu);
            if (idx < 0) return 0;
            if (idx >= HistBins) return HistBins - 1;
            return idx;
        }

        public void Push(double[] block, double sampleRateHz)
        {
            if (block == null || block.Length == 0) return;
            lock (_gate)
            {
                if (Math.Abs(sampleRateHz - _fs) > 1.0 && sampleRateHz >= 8000.0)
                {
                    _fs = sampleRateHz;
                    LoudnessMeter.GetKWeightingCoefficients(sampleRateHz, out _b1, out _a1, out _b2, out _a2);
                    _stepSamples = Math.Max(1, (int)Math.Round(0.100 * sampleRateHz));
                    Reset();
                }

                double b10 = _b1[0], b11 = _b1[1], b12 = _b1[2], a11 = _a1[1], a12 = _a1[2];
                double b20 = _b2[0], b21 = _b2[1], b22 = _b2[2], a21 = _a2[1], a22 = _a2[2];
                double blockTp = 0.0;
                bool stepCompleted = false;

                for (int i = 0; i < block.Length; i++)
                {
                    double x = double.IsNaN(block[i]) || double.IsInfinity(block[i]) ? 0.0 : block[i];
                    double ax = Math.Abs(x);
                    if (ax > blockTp) blockTp = ax;

                    _tpRing[_tpPos] = x;
                    _tpPos = (_tpPos + 1) % 12;
                    for (int ph = 0; ph < 4; ph++)
                    {
                        double[] taps = LoudnessMeter.GetTruePeakPhase(ph);
                        double acc = 0.0;
                        for (int k = 0; k < 12; k++)
                        {
                            acc += _tpRing[(_tpPos + k) % 12] * taps[k];
                        }
                        double aa = Math.Abs(acc);
                        if (aa > blockTp) blockTp = aa;
                    }

                    double y1 = b10 * x + _z1a;
                    _z1a = b11 * x - a11 * y1 + _z2a;
                    _z2a = b12 * x - a12 * y1;

                    double y2 = b20 * y1 + _z1b;
                    _z1b = b21 * y1 - a21 * y2 + _z2b;
                    _z2b = b22 * y1 - a22 * y2;

                    _stepAccumSq += y2 * y2;
                    _stepFilled++;
                    _totalSamples++;

                    if (_stepFilled >= _stepSamples)
                    {
                        stepCompleted = true;
                        double meanSq = _stepAccumSq / _stepSamples;
                        _stepAccumSq = 0.0;
                        _stepFilled = 0;

                        int mSlot = _ringCursor % 4;
                        int sSlot = _ringCursor % 30;
                        _mRing[mSlot] = meanSq;
                        _sRing[sSlot] = meanSq;
                        _ringCursor++;
                        if (_mCount < 4) _mCount++;
                        if (_sCount < 30) _sCount++;

                        double mE = 0.0;
                        for (int k = 0; k < _mCount; k++) mE += _mRing[k];
                        mE /= _mCount;
                        double mLufs = mE > 0.0 ? (-0.691 + 10.0 * Math.Log10(mE)) : double.NegativeInfinity;
                        if (_mCount == 4 && mLufs >= LoudnessMeter.AbsoluteGateLkfs)
                        {
                            int bIdx = LufsToBin(mLufs);
                            _intHistCount[bIdx]++;
                            _intHistEnergy[bIdx] += mE;
                            _intAbsSumEnergy += mE;
                            _intAbsCount++;
                        }

                        double sE = 0.0;
                        for (int k = 0; k < _sCount; k++) sE += _sRing[k];
                        sE /= _sCount;
                        double sLufs = sE > 0.0 ? (-0.691 + 10.0 * Math.Log10(sE)) : double.NegativeInfinity;
                        if (_sCount == 30 && sLufs >= LoudnessMeter.AbsoluteGateLkfs)
                        {
                            int bIdx = LufsToBin(sLufs);
                            _lraHistCount[bIdx]++;
                            _lraAbsSumEnergy += sE;
                            _lraAbsCount++;
                        }

                        _mHist[_histHead] = mLufs;
                        _sHist[_histHead] = sLufs;
                        _histHead = (_histHead + 1) % _mHist.Length;
                        if (_histCount < _mHist.Length) _histCount++;
                    }
                }

                if (blockTp > _tpMaxLin) _tpMaxLin = blockTp;
                double blockTpDb = blockTp > 0.0 ? 20.0 * Math.Log10(blockTp) : double.NegativeInfinity;
                double dtBlock = block.Length / _fs;
                if (!double.IsNegativeInfinity(_tpHoldDb)) _tpHoldDb -= 20.0 * dtBlock;
                if (blockTpDb > _tpHoldDb) _tpHoldDb = blockTpDb;
                if (blockTpDb > -1.0) _tpOver = true;

                UpdateSnapshotLocked(stepCompleted);
            }
        }

        private void UpdateSnapshotLocked(bool recomputeGating)
        {
            double curM = _mCount == 4 && _histCount > 0 ? _mHist[(_histHead - 1 + _mHist.Length) % _mHist.Length] : double.NegativeInfinity;
            double curS = _sCount == 30 && _histCount > 0 ? _sHist[(_histHead - 1 + _sHist.Length) % _sHist.Length] : double.NegativeInfinity;

            if (recomputeGating)
            {
                if (_intAbsCount > 0)
                {
                    double relThresh = -0.691 + 10.0 * Math.Log10(_intAbsSumEnergy / _intAbsCount) + LoudnessMeter.RelativeGateOffsetLu;
                    int minBin = relThresh <= HistMinLufs ? 0 : LufsToBin(relThresh);
                    double sumRel = 0.0;
                    long cntRel = 0;
                    for (int b = minBin; b < HistBins; b++)
                    {
                        if (_intHistCount[b] > 0)
                        {
                            double binCenterLufs = HistMinLufs + (b + 0.5) * HistStepLu;
                            if (binCenterLufs >= relThresh)
                            {
                                sumRel += _intHistEnergy[b];
                                cntRel += _intHistCount[b];
                            }
                        }
                    }
                    _cachedIntegrated = cntRel > 0 ? (-0.691 + 10.0 * Math.Log10(sumRel / cntRel)) : double.NegativeInfinity;
                }
                else
                {
                    _cachedIntegrated = double.NegativeInfinity;
                }

                if (_lraAbsCount >= 2)
                {
                    double relThresh = -0.691 + 10.0 * Math.Log10(_lraAbsSumEnergy / _lraAbsCount) + LoudnessMeter.LraRelativeGateOffsetLu;
                    int minBin = relThresh <= HistMinLufs ? 0 : LufsToBin(relThresh);
                    long totalRel = 0;
                    for (int b = minBin; b < HistBins; b++)
                    {
                        if (HistMinLufs + (b + 0.5) * HistStepLu >= relThresh)
                            totalRel += _lraHistCount[b];
                    }
                    if (totalRel >= 2)
                    {
                        long target10 = (long)Math.Floor(0.10 * (totalRel - 1));
                        long target95 = (long)Math.Floor(0.95 * (totalRel - 1));
                        long cum = 0;
                        double p10 = 0.0, p95 = 0.0;
                        bool got10 = false, got95 = false;
                        for (int b = minBin; b < HistBins; b++)
                        {
                            int cnt = _lraHistCount[b];
                            if (cnt == 0) continue;
                            double binLufs = HistMinLufs + (b + 0.5) * HistStepLu;
                            if (binLufs < relThresh) continue;
                            if (!got10 && cum + cnt > target10) { p10 = binLufs; got10 = true; }
                            if (!got95 && cum + cnt > target95) { p95 = binLufs; got95 = true; break; }
                            cum += cnt;
                        }
                        _cachedLra = got10 && got95 ? Math.Max(0.0, p95 - p10) : 0.0;
                    }
                    else
                    {
                        _cachedLra = 0.0;
                    }
                }
                else
                {
                    _cachedLra = 0.0;
                }
            }

            var mh = new double[_histCount];
            var sh = new double[_histCount];
            int start = (_histHead - _histCount + _mHist.Length) % _mHist.Length;
            for (int i = 0; i < _histCount; i++)
            {
                int idx = (start + i) % _mHist.Length;
                mh[i] = _mHist[idx];
                sh[i] = _sHist[idx];
            }

            double elapsed = _totalSamples / _fs;
            _snapshot = new LoudnessMeterSnapshot
            {
                MomentaryLufs = curM,
                ShortTermLufs = curS,
                IntegratedLufs = _cachedIntegrated,
                LoudnessRangeLu = _cachedLra,
                TruePeakDbtp = _tpMaxLin > 0.0 ? 20.0 * Math.Log10(_tpMaxLin) : double.NegativeInfinity,
                TruePeakHoldDbtp = _tpHoldDb,
                TruePeakOverLatch = _tpOver,
                ElapsedSeconds = elapsed,
                MomentaryValid = _mCount == 4,
                ShortTermValid = elapsed >= 3.0 && _sCount == 30,
                LraValid = elapsed >= 60.0 && _sCount == 30,
                MomentaryHistory = mh,
                ShortTermHistory = sh
            };
        }
    }
}
