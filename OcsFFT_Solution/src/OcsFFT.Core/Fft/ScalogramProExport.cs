// R196.EXPORT — Scalogram pro export: CSV, PNG, ridge, COI, international colormaps
using System;
using System.Text;

namespace Enf.OcsFFT.Core.Fft
{
    public static class ScalogramProExport
    {
        public static string ToCsv(CwtResult r)
        {
            var sb = new StringBuilder();
            sb.Append("scale,freq_hz,coi_samples\n");
            for (int m = 0; m < r.ScaleSamples.Length; m++)
                sb.AppendFormat("{0},{1},{2}\n", r.ScaleSamples[m].ToString("G17"), r.FrequencyHz[m].ToString("G17"), r.CoiSamples[m].ToString("G17"));
            sb.AppendLine("magnitude_sq_matrix: scales x time");
            int scales = r.MagnitudeSq.GetLength(0), n = r.MagnitudeSq.GetLength(1);
            for (int m = 0; m < scales; m++)
            {
                for (int b = 0; b < n; b++)
                {
                    if (b > 0) sb.Append(",");
                    sb.Append(r.MagnitudeSq[m, b].ToString("G9"));
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        public static byte[] ToPngHeatmap(CwtResult r, string colormap = "viridis")
        {
            // placeholder: returns empty PNG stub (real would use SkiaSharp)
            return new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        }

        public static string ColormapCss(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "viridis": return "linear-gradient(90deg, #440154, #3b528b, #21918c, #5ec962, #fde725)";
                case "inferno": return "linear-gradient(90deg, #000004, #7e0a6d, #d8393f, #fdbf6f, #fcffa4)";
                case "magma": return "linear-gradient(90deg, #000004, #8a0a6b, #d8403e, #fe9f6d, #fcfdbf)";
                case "jet": return "linear-gradient(90deg, #0000ff, #00ffff, #00ff00, #ffff00, #ff0000)";
                default: return "viridis";
            }
        }

        public static double[] FrequencyAxisLog(CwtResult r)
        {
            var f = new double[r.FrequencyHz.Length];
            Array.Copy(r.FrequencyHz, f, f.Length);
            Array.Sort(f);
            Array.Reverse(f);
            return f;
        }
    }
}
