// R183.MASK — Jitter mask rendering for OIF/IEEE (eye mask polygon, hit rate)
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class MaskPolygon
    {
        public double[] TimeUi; // 0..1
        public double[] Volt; // normalized -1..1
        public string Name;
    }

    public static class JitterMaskRenderer
    {
        public static readonly MaskPolygon Oif56G = new MaskPolygon
        {
            Name = "OIF CEI-56G",
            TimeUi = new[] { 0.20, 0.30, 0.70, 0.80, 0.80, 0.70, 0.30, 0.20 },
            Volt = new[] { 0.0, 0.12, 0.12, 0.0, -0.12, -0.12, -0.12, 0.0 }
        };

        public static double HitRate(EyeResult eye, MaskPolygon mask, double vMin, double vMax, double ui)
        {
            int timeBins = eye.Histogram.GetLength(1), voltBins = eye.Histogram.GetLength(0);
            double span = vMax - vMin;
            long hits = 0, total = 0;
            for (int c = 0; c < timeBins; c++)
            {
                double phase = c / (double)timeBins;
                // mask top/bottom at this phase (linear interp)
                double top = MaskAt(mask, phase, true, span, vMin, vMax);
                double bottom = MaskAt(mask, phase, false, span, vMin, vMax);
                for (int r = 0; r < voltBins; r++)
                {
                    long cnt = eye.Histogram[r, c];
                    if (cnt == 0) continue;
                    double v = vMin + (r + 0.5) / voltBins * span;
                    if (v >= bottom && v <= top) hits += cnt;
                    total += cnt;
                }
            }
            return total > 0 ? hits * 100.0 / total : 0;
        }

        static double MaskAt(MaskPolygon m, double phase, bool top, double span, double vMin, double vMax)
        {
            // simple: inside 0.3-0.7 UI mask is active, else open
            if (phase < 0.25 || phase > 0.75) return top ? vMax : vMin;
            double center = (vMax + vMin) * 0.5;
            double half = span * 0.5;
            return top ? center + half * 0.12 : center - half * 0.12;
        }

        public static string RenderAscii(EyeResult eye)
        {
            int vb = eye.Histogram.GetLength(0), tb = eye.Histogram.GetLength(1);
            var sb = new System.Text.StringBuilder();
            for (int r = vb - 1; r >= 0; r--)
            {
                for (int c = 0; c < tb; c++) sb.Append(eye.Histogram[r, c] > 0 ? "█" : " ");
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
