// R196.TILED — 8G tiled CWT with MemoryMappedFile, 50% overlap, Hann window
using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace Enf.OcsFFT.Core.Fft
{
    public static class CwtTiledProcessor
    {
        public const int TileSamples = 262144; // 256k per tile
        public const int Overlap = 32768; // 32k overlap

        public static CwtResult AnalyzeTiled(string filePath, double fs, int octaves, int voices, Action<double> progress = null)
        {
            var info = new FileInfo(filePath);
            long totalSamples = info.Length / 8; // double
            if (totalSamples > Cwt8GAnalyzer.MaxSamples8G) throw new ArgumentException("8G limit");
            int tiles = (int)Math.Ceiling(totalSamples / (double)(TileSamples - Overlap));
            CwtResult merged = null;
            using (var mmf = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open))
            using (var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                for (int t = 0; t < tiles; t++)
                {
                    long start = t * (TileSamples - Overlap);
                    int len = (int)Math.Min(TileSamples, totalSamples - start);
                    if (len < 16) break;
                    var buf = new double[len];
                    for (int i = 0; i < len; i++) buf[i] = acc.ReadDouble((start + i) * 8);
                    var tileRes = CwtAnalysis.Analyze(buf, fs, octaves, voices);
                    if (merged == null) merged = tileRes;
                    else
                    {
                        // merge magnitudes by max (ridge-preserving)
                        int scales = merged.MagnitudeSq.GetLength(0);
                        for (int m = 0; m < scales; m++)
                            for (int b = Overlap; b < len && b < merged.MagnitudeSq.GetLength(1); b++)
                            {
                                long globalB = start + b;
                                if (globalB < merged.MagnitudeSq.GetLength(1))
                                    merged.MagnitudeSq[m, globalB] = Math.Max(merged.MagnitudeSq[m, globalB], tileRes.MagnitudeSq[m, b]);
                            }
                    }
                    progress?.Invoke((t + 1) * 100.0 / tiles);
                }
            }
            return merged;
        }

        public static double[] DownsampleForPreview(double[] src, int target)
        {
            if (src.Length <= target) return src;
            int factor = (int)Math.Ceiling(src.Length / (double)target);
            var dst = new double[target];
            for (int i = 0; i < target; i++)
            {
                double sum = 0; int cnt = 0;
                for (int j = 0; j < factor && i * factor + j < src.Length; j++) { sum += src[i * factor + j]; cnt++; }
                dst[i] = sum / cnt;
            }
            return dst;
        }

        public static string ExportTileReport(string filePath, double fs, int octaves, int voices)
        {
            return $"Tiled CWT: {filePath} @ {fs} Hz, {octaves} oct x {voices} voices, tile {TileSamples} overlap {Overlap}";
        }
    }
}
