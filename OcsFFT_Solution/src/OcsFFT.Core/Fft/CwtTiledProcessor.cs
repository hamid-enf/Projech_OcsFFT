// Tiled CWT is unavailable until full-duration overlap stitching is implemented.
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class CwtTiledProcessor
    {
        public const int TileSamples = 262144; // 256k per tile
        public const int Overlap = 32768; // 32k overlap

        public static CwtResult AnalyzeTiled(string filePath, double fs, int octaves, int voices, Action<double> progress = null)
        {
            // The former implementation allocated only the first tile and
            // silently discarded later positions. Never return it as a full CWT.
            throw new NotSupportedException("Tiled CWT is not implemented: full-duration stitching and seam handling are required.");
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
            throw new NotSupportedException("Tiled CWT reporting is unavailable because tiled analysis is not implemented.");
        }
    }
}
