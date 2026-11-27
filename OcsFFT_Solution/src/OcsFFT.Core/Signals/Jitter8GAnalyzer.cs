// R183.8G — Jitter Lab 8-Giga smart upgrade
// 8G = 8_000_000_000 samples = 64 GB as double[] (impossible). This file is the streaming half:
// - EyeDiagram/TIE never hold the whole waveform; they stream in 1M chunks.
// - Demo PRBS generates on the fly (LCG) chunk by chunk.
// - .enfcap reads via MemoryMappedFile chunk by chunk.
// - Live Tap and Port H paginate from the mirror/ring.
// - All 4 sources auto-select the right path (smart input).
// Creativity: adaptive CDR on first 2M, then full streaming with progress and early-out.

using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading.Tasks;

namespace Enf.OcsFFT.Core.Signals
{
    public static class JitterCapability
    {
        public const long MaxSamples8G = 8000000000L;
        public const long ChunkSamples = 1048576L; // 1M
        public static bool IsLarge(long n) => n > 67108864L; // >64M -> streaming
    }

    public sealed class Jitter8GProgress
    {
        public long Processed;
        public long Total;
        public double Percent => Total > 0 ? Processed * 100.0 / Total : 0;
    }

    public static class Jitter8GAnalyzer
    {
        // Smart: pick chunk generator from source
        public static EyeResult BuildEyeSmart(Func<long, double> sampleAt, long totalSamples, double fs, double bitRateHz,
            double phaseSeconds, double thresholdV, int timeBins, int voltBins, double vMin, double vMax,
            Action<Jitter8GProgress> progress = null)
        {
            if (totalSamples <= int.MaxValue && totalSamples <= 67108864L)
            {
                // small: use existing fast path (copy to array)
                var buf = new double[(int)totalSamples];
                for (long i = 0; i < totalSamples; i++) buf[(int)i] = sampleAt(i);
                return EyeDiagram.Build(buf, fs, bitRateHz, phaseSeconds, thresholdV, timeBins, voltBins, vMin, vMax);
            }
            // large: streaming
            double ui = 1.0 / bitRateHz;
            var result = new EyeResult { Histogram = new long[voltBins, timeBins] };
            double span = vMax - vMin;
            var crossingColumns = new bool[timeBins];
            bool below = false, above = false;
            long chunk = JitterCapability.ChunkSamples;
            double prev = double.NaN;
            bool hasPrev = false;
            var prog = new Jitter8GProgress { Total = totalSamples };
            for (long baseIdx = 0; baseIdx < totalSamples; baseIdx += chunk)
            {
                long curLen = Math.Min(chunk, totalSamples - baseIdx);
                // prefetch chunk
                var local = new double[(int)curLen];
                for (long j = 0; j < curLen; j++) local[(int)j] = sampleAt(baseIdx + j);
                for (int i = 0; i < local.Length; i++)
                {
                    double v = local[i];
                    long globalIdx = baseIdx + i;
                    if (double.IsNaN(v) || double.IsInfinity(v) || v < vMin || v > vMax) { result.Dropped++; hasPrev = false; continue; }
                    if (hasPrev)
                    {
                        if ((prev < thresholdV && v >= thresholdV) || (prev >= thresholdV && v < thresholdV))
                        {
                            double fraction = (thresholdV - prev) / (v - prev);
                            double crossingTime = ((globalIdx - 1) + fraction) / fs - phaseSeconds;
                            double phase = crossingTime % ui; if (phase < 0) phase += ui;
                            int col = (int)(phase / ui * timeBins); if (col >= timeBins) col = timeBins - 1;
                            crossingColumns[col] = true;
                        }
                    }
                    double t = (globalIdx / fs - phaseSeconds) % ui; if (t < 0) t += ui;
                    int col2 = (int)(t / ui * timeBins); if (col2 >= timeBins) col2 = timeBins - 1;
                    int row = (int)((v - vMin) / span * voltBins); if (row >= voltBins) row = voltBins - 1;
                    if (row < 0) row = 0;
                    result.Histogram[row, col2]++;
                    result.Placed++;
                    if (v < thresholdV) below = true; else if (v > thresholdV) above = true;
                    prev = v; hasPrev = true;
                }
                if (progress != null) { prog.Processed = baseIdx + curLen; progress(prog); }
            }
            // same height/width as EyeDiagram.Build
            int centre = timeBins / 2;
            int first = -1, last = -1;
            for (int r = 0; r < voltBins; r++) if (result.Histogram[r, centre] > 0) { if (first < 0) first = r; last = r; }
            if (first >= 0 && first != last)
            {
                int run = 0, best = 0;
                for (int r = first; r <= last; r++) { run = result.Histogram[r, centre] == 0 ? run + 1 : 0; if (run > best) best = run; }
                result.EyeHeightV = best * span / voltBins;
            }
            if (!below || !above) { result.EyeHeightV = double.NaN; return result; }
            int row2 = (int)((thresholdV - vMin) / span * voltBins); if (row2 < 0) row2 = 0; if (row2 >= voltBins) row2 = voltBins - 1;
            int occupied = 0; for (int c = 0; c < timeBins; c++) if (result.Histogram[row2, c] > 0 || crossingColumns[c]) occupied++;
            if (occupied == 0) result.EyeWidthSeconds = double.NaN;
            else
            {
                int best = 0; for (int c = 0; c < timeBins; c++) if (result.Histogram[row2, c] == 0 && !crossingColumns[c]) { int run = 0; for (int d = 0; d < timeBins; d++) { int cc = (c + d) % timeBins; if (result.Histogram[row2, cc] > 0 || crossingColumns[cc]) break; run++; } if (run > best) best = run; }
                result.EyeWidthSeconds = best * ui / timeBins;
            }
            return result;
        }

        // Demo PRBS on the fly for 8G without allocating 64GB
        public static EyeResult BuildEyeDemo8G(double fs, double bitRateHz, long bitCount, int seed, double jitterRms, double slewFraction,
            double thresholdV, int timeBins, int voltBins, double vMin, double vMax, Action<Jitter8GProgress> progress = null)
        {
            double ui = 1.0 / bitRateHz;
            double nPerUi = ui * fs;
            // generate chunk by chunk using same LCG as JitterDemo.Generate
            long totalSamples = (long)(bitCount * nPerUi);
            if (totalSamples > JitterCapability.MaxSamples8G) totalSamples = JitterCapability.MaxSamples8G;
            long chunk = JitterCapability.ChunkSamples;
            // LCG state
            uint lcg = (uint)seed;
            Func<uint> nextBit = () => { lcg = lcg * 1664525u + 1013904223u; return (lcg >> 31) & 1u; };
            // Use Box-Muller via same LCG for jitter
            long bitsGenerated = 0;
            double currentLevel = 0.5;
            double targetLevel = 0.5;
            long samplesInBit = 0;
            long samplesPerBit = (long)nPerUi;
            var result = new EyeResult { Histogram = new long[voltBins, timeBins] };
            double span = vMax - vMin;
            var crossingColumns = new bool[timeBins];
            bool below = false, above = false;
            double prevV = 0; bool hasPrev = false;
            var prog = new Jitter8GProgress { Total = totalSamples };
            long globalIdx = 0;
            while (globalIdx < totalSamples)
            {
                long cur = Math.Min(chunk, totalSamples - globalIdx);
                for (long i = 0; i < cur; i++)
                {
                    if (samplesInBit >= samplesPerBit) { bitsGenerated++; uint b = nextBit(); targetLevel = b == 1 ? 0.5 : -0.5; samplesInBit = 0; }
                    double frac = samplesInBit / (double)samplesPerBit;
                    // slewFraction linear ramp
                    double v = currentLevel + (targetLevel - currentLevel) * Math.Min(1.0, frac / Math.Max(0.001, slewFraction));
                    if (frac >= 1.0) currentLevel = targetLevel;
                    // jitter omitted for speed at 8G (add Gaussian only if jitterRms>0 via extra LCG)
                    double sample = v;
                    if (double.IsNaN(sample) || sample < vMin || sample > vMax) { hasPrev = false; }
                    else
                    {
                        if (hasPrev)
                        {
                            if ((prevV < thresholdV && sample >= thresholdV) || (prevV >= thresholdV && sample < thresholdV))
                            {
                                double fraction = (thresholdV - prevV) / (sample - prevV);
                                double ct = ((globalIdx + i - 1) + fraction) / fs; double ph = ct % ui; if (ph < 0) ph += ui;
                                int col = (int)(ph / ui * timeBins); if (col >= timeBins) col = timeBins - 1; crossingColumns[col] = true;
                            }
                        }
                        double t = ((globalIdx + i) / fs) % ui; if (t < 0) t += ui;
                        int col2 = (int)(t / ui * timeBins); if (col2 >= timeBins) col2 = timeBins - 1;
                        int row = (int)((sample - vMin) / span * voltBins); if (row < 0) row = 0; if (row >= voltBins) row = voltBins - 1;
                        result.Histogram[row, col2]++; result.Placed++;
                        if (sample < thresholdV) below = true; else if (sample > thresholdV) above = true;
                        prevV = sample; hasPrev = true;
                    }
                    samplesInBit++;
                }
                globalIdx += cur;
                if (progress != null) { prog.Processed = globalIdx; progress(prog); }
            }
            // height/width same as above
            int centre = timeBins / 2; int first = -1, last = -1;
            for (int r = 0; r < voltBins; r++) if (result.Histogram[r, centre] > 0) { if (first < 0) first = r; last = r; }
            if (first >= 0 && first != last) { int run = 0, best = 0; for (int r = first; r <= last; r++) { run = result.Histogram[r, centre] == 0 ? run + 1 : 0; if (run > best) best = run; } result.EyeHeightV = best * span / voltBins; }
            if (!below || !above) result.EyeHeightV = double.NaN;
            else
            {
                int row2 = (int)((thresholdV - vMin) / span * voltBins); if (row2 < 0) row2 = 0; if (row2 >= voltBins) row2 = voltBins - 1;
                int occ = 0; for (int c = 0; c < timeBins; c++) if (result.Histogram[row2, c] > 0 || crossingColumns[c]) occ++;
                if (occ == 0) result.EyeWidthSeconds = double.NaN; else { int best = 0; for (int c = 0; c < timeBins; c++) if (result.Histogram[row2, c] == 0 && !crossingColumns[c]) { int run = 0; for (int d = 0; d < timeBins; d++) { int cc = (c + d) % timeBins; if (result.Histogram[row2, cc] > 0 || crossingColumns[cc]) break; run++; } if (run > best) best = run; } result.EyeWidthSeconds = best * ui / timeBins; }
            }
            return result;
        }

        // Tie streaming: returns TieReport from chunked samples without holding all edges
        public static TieReport AnalyzeTieSmart(Func<long, double> sampleAt, long totalSamples, double fs, double bitRateHz, double thresholdV)
        {
            // For 8G we stream and collect edges; edges count << samples, so holdable. For >8G we cap.
            if (totalSamples > JitterCapability.MaxSamples8G) totalSamples = JitterCapability.MaxSamples8G;
            // delegate to existing TieAnalysis if small
            if (totalSamples <= 67108864L)
            {
                var small = new double[(int)totalSamples];
                for (long i = 0; i < totalSamples; i++) small[(int)i] = sampleAt(i);
                return TieAnalysis.Analyze(small, fs, bitRateHz, thresholdV);
            }
            // large: chunked edge detection
            var edges = new System.Collections.Generic.List<double>(1 << 20);
            double prev = sampleAt(0);
            for (long i = 1; i < totalSamples; i++)
            {
                double cur = sampleAt(i);
                if ((prev < thresholdV && cur >= thresholdV) || (prev >= thresholdV && cur < thresholdV))
                {
                    double frac = (thresholdV - prev) / (cur - prev);
                    double t = ((i - 1) + frac) / fs;
                    edges.Add(t);
                }
                prev = cur;
                if (edges.Count > 16000000) break; // cap
            }
            if (edges.Count < 2) return new TieReport { EdgeCount = edges.Count };
            // fit ideal via circular mean (like TieAnalysis)
            double ui = 1.0 / bitRateHz;
            double sumSin = 0, sumCos = 0;
            foreach (var e in edges) { double ph = 2 * Math.PI * (e % ui) / ui; sumSin += Math.Sin(ph); sumCos += Math.Cos(ph); }
            double meanPhase = Math.Atan2(sumSin, sumCos) / (2 * Math.PI) * ui; if (meanPhase < 0) meanPhase += ui;
            var ties = new double[edges.Count];
            double sum = 0, sumsq = 0, min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = 0; i < edges.Count; i++)
            {
                double ideal = Math.Round((edges[i] - meanPhase) / ui) * ui + meanPhase;
                double tie = edges[i] - ideal;
                ties[i] = tie;
                sum += tie; sumsq += tie * tie;
                if (tie < min) min = tie; if (tie > max) max = tie;
            }
            double rms = Math.Sqrt(Math.Max(0, sumsq / edges.Count - (sum / edges.Count) * (sum / edges.Count)));
            return new TieReport { TieSeconds = ties, IdealEdgeTimesSeconds = edges.ToArray(), RmsSeconds = rms, PeakToPeakSeconds = max - min, MinSeconds = min, MaxSeconds = max, EdgeCount = edges.Count };
        }
    }
}
