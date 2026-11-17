// =====================================================================
// ENF OcsFFT — Core / Health / BusHealthMetrics.cs
// ---------------------------------------------------------------------
// LX-14.2 & 14.3: Cross-window EventBus for synchronized timeline/sample
// navigation (CAN / LogicAnalyzer -> Oscilloscope) and CAN/protocol Bus
// Health scoring via FeatureSet + LX-03 HealthEvaluator.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Features;

namespace Enf.OcsFFT.Core.Health
{
    public sealed class NavigationRequest
    {
        public long SampleIndex;
        public double? TimeSeconds;
        public string SourceWindow = "";
        public string Reason = "";
    }

    public static class CrossWindowEventBus
    {
        public static event Action<NavigationRequest> NavigationRequested;

        public static void NavigateTo(long sampleIndex, string sourceWindow, double? timeSeconds = null, string reason = "")
        {
            Action<NavigationRequest> handler = NavigationRequested;
            if (handler != null)
            {
                handler(new NavigationRequest
                {
                    SampleIndex = sampleIndex,
                    TimeSeconds = timeSeconds,
                    SourceWindow = sourceWindow ?? "",
                    Reason = reason ?? ""
                });
            }
        }
    }

    public sealed class CanSessionStats
    {
        public long TotalFrames;
        public long ErrorFrames;
        public long StuffErrors;
        public long AckMissingErrors;
        public long OverloadFrames;
        public double BusLoadPct;
        public double DominantIdRatio;
        public double InterFrameGapStdSeconds;
        public double CaptureSeconds = 1.0;
    }

    public static class BusHealthMetrics
    {
        public static FeatureSet ExtractBusFeatures(CanSessionStats stats)
        {
            if (stats == null) throw new ArgumentNullException("stats");
            var fs = new FeatureSet
            {
                SampleRateHz = stats.CaptureSeconds > 0.0 ? stats.TotalFrames / stats.CaptureSeconds : 0.0,
                SamplesUsed = (int)Math.Min(int.MaxValue, Math.Max(0L, stats.TotalFrames)),
                SignalUnit = ""
            };
            double denom = Math.Max(1.0, stats.TotalFrames);

            fs.Add("error_rate", "ratio", stats.ErrorFrames / denom);
            fs.Add("stuff_error_rate", "ratio", stats.StuffErrors / denom);
            fs.Add("ack_missing_rate", "ratio", stats.AckMissingErrors / denom);
            fs.Add("overload_rate", "ratio", stats.OverloadFrames / denom);
            fs.Add("bus_load_pct", "%", stats.BusLoadPct);
            fs.Add("dominant_id_ratio", "ratio", stats.DominantIdRatio);
            fs.Add("inter_frame_gap_std", "s", stats.InterFrameGapStdSeconds);
            return fs;
        }

        public static Verdict EvaluateBusHealth(CanSessionStats stats, Baseline goldenBaseline, HealthEvalOptions options = null)
        {
            if (stats == null || stats.TotalFrames <= 0)
            {
                return new Verdict
                {
                    Status = VerdictStatus.Unknown,
                    Score = double.NaN,
                    Summary = stats == null ? "No CAN session stats provided." : "No bus frames captured."
                };
            }

            FeatureSet fs = ExtractBusFeatures(stats);
            if (goldenBaseline != null)
                return HealthEvaluator.Evaluate(goldenBaseline, fs, null, options);

            double errRate = fs.GetValueOrNaN("error_rate");
            if (errRate > 0.05)
            {
                return new Verdict
                {
                    Status = VerdictStatus.Fail,
                    Score = errRate * 100.0,
                    Summary = "Bus error rate (" + (errRate * 100.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "%) exceeds 5%."
                };
            }
            if (errRate > 0.005 || stats.BusLoadPct > 85.0)
            {
                return new Verdict
                {
                    Status = VerdictStatus.Suspect,
                    Score = errRate * 100.0,
                    Summary = "Elevated bus error rate or load."
                };
            }
            return new Verdict
            {
                Status = VerdictStatus.Pass,
                Score = errRate * 100.0,
                Summary = "Bus health nominal."
            };
        }
    }
}
