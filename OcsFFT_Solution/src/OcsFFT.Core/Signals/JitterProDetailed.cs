// R183.DETAILED — Jitter detailed market analysis: histogram, tail, bathtub, mask hit
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public static class JitterProDetailed
    {
        public static string HistogramAscii(TieReport tie)
        {
            if (tie.HistogramCounts == null) return "no histogram";
            var sb = new System.Text.StringBuilder();
            long max = 1; foreach (var c in tie.HistogramCounts) if (c > max) max = c;
            for (int i = 0; i < tie.HistogramCounts.Length; i++)
            {
                int bar = (int)(tie.HistogramCounts[i] * 40 / max);
                sb.AppendFormat("{0,8:F3}ps | {1} ({2})\n", tie.HistogramStartSeconds * 1e12 + i * tie.HistogramBinSeconds * 1e12, new string('█', bar), tie.HistogramCounts[i]);
            }
            return sb.ToString();
        }

        public static Dictionary<double,double> BathtubTable(DualDiracReport dd)
        {
            return JitterProMarketAnalyzer.BathtubMultiBer(dd, new[] { 1e-3, 1e-6, 1e-9, 1e-12, 1e-15 });
        }

        public static string DetailedReport(EyeResult eye, TieReport tie, DualDiracReport dd, double bitRate)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Eye height {eye.EyeHeightV:F4} V  width {eye.EyeWidthSeconds*1e12:F1} ps ({eye.EyeWidthSeconds*bitRate*100:F1}%UI)");
            sb.AppendLine($"TIE rms {tie.RmsSeconds*1e12:F2} ps  p-p {tie.PeakToPeakSeconds*1e12:F1} ps  edges {tie.EdgeCount:N0}");
            sb.AppendLine($"RJ {dd.RjRmsSeconds*1e12:F2} ps  DJ {dd.DjPeakToPeakSeconds*1e12:F1} ps  TJ@1e-12 {dd.TjBer12Seconds*1e12:F1} ps");
            sb.AppendLine("Mask hit: " + JitterMaskRenderer.HitRate(eye, JitterMaskRenderer.Oif56G, 0, 1, 1/bitRate).ToString("F2") + "%");
            sb.AppendLine("Tail RJ est: " + JitterProMarketAnalyzer.EstimateRjFromTail(tie)*1e12 + " ps");
            return sb.ToString();
        }
    }
}
