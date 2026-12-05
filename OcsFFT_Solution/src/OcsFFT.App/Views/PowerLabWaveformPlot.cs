using System;
using System.Windows.Media;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Shared, normalized display-only preview for a completed live Scope window.</summary>
    internal static class PowerLabWaveformPlot
    {
        private static readonly Color[] TraceColors =
        {
            Color.FromRgb(66, 214, 255), Color.FromRgb(255, 176, 72),
            Color.FromRgb(160, 232, 128), Color.FromRgb(224, 132, 255),
            Color.FromRgb(255, 112, 132), Color.FromRgb(128, 170, 255),
            Color.FromRgb(255, 218, 104), Color.FromRgb(105, 232, 202)
        };

        public static void Configure(NativeFftChart chart, int visibleTraceCount)
        {
            if (chart == null) throw new ArgumentNullException("chart");
            chart.SetAxisStyle("Window time (s)", "Normalized amplitude",
                Enf.OcsFFT.Charting.Views.AxisTickStyle.Si,
                Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain);
            chart.AutoStickyZoom = true;
            for (int i = 0; i < NativeFftChart.LineCount; i++)
            {
                if (i < visibleTraceCount)
                {
                    Color color = TraceColors[i % TraceColors.Length];
                    chart.SetLineStroke(i, color.R, color.G, color.B,
                        i == 0 ? 1.8 : 1.4, null);
                }
            }
        }

        public static void Clear(NativeFftChart chart, int visibleTraceCount)
        {
            if (chart == null) return;
            for (int i = 0; i < Math.Min(visibleTraceCount, NativeFftChart.LineCount); i++)
                chart.ClearLine(i);
        }

        public static void Render(NativeFftChart chart,
            PowerLaboratoryStreamSnapshot snapshot, int[] signalIndexes)
        {
            if (signalIndexes == null) return;
            var separateScales = new int[signalIndexes.Length];
            for (int i = 0; i < separateScales.Length; i++) separateScales[i] = i;
            RenderGroups(chart, snapshot, signalIndexes, separateScales);
        }

        /// <summary>Normalize each trace against its group's shared peak, preserving relative phase amplitudes.</summary>
        public static void RenderGroups(NativeFftChart chart,
            PowerLaboratoryStreamSnapshot snapshot, int[] signalIndexes, int[] groupIds)
        {
            if (chart == null || snapshot == null || !snapshot.HasData
                || signalIndexes == null || groupIds == null
                || signalIndexes.Length != groupIds.Length || snapshot.DisplaySampleCount < 2
                || snapshot.SampleRateHz <= 0.0 || double.IsNaN(snapshot.SampleRateHz)
                || double.IsInfinity(snapshot.SampleRateHz)) return;

            var traces = new double[signalIndexes.Length][];
            var peaks = new double[signalIndexes.Length];
            var means = new double[signalIndexes.Length];
            for (int line = 0; line < signalIndexes.Length; line++)
            {
                int signal = signalIndexes[line];
                if (signal < 0 || signal >= snapshot.DisplaySignalCount) continue;
                double[] samples = snapshot.CopyDisplaySignal(signal);
                bool valid = true;
                for (int i = 0; i < samples.Length; i++)
                {
                    if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i]))
                    {
                        valid = false;
                        break;
                    }
                }
                if (!valid) continue;
                double mean = Mean(samples);
                double peak = 0.0;
                for (int i = 0; i < samples.Length; i++)
                    peak = Math.Max(peak, Math.Abs(samples[i] - mean));
                traces[line] = samples;
                peaks[line] = peak;
                means[line] = mean;
            }

            // One common engineering-scale reference per group keeps phase amplitudes comparable.
            var groupPeaks = new System.Collections.Generic.Dictionary<int, double>();
            for (int line = 0; line < traces.Length; line++)
            {
                if (traces[line] == null) continue;
                double peak;
                if (!groupPeaks.TryGetValue(groupIds[line], out peak) || peaks[line] > peak)
                    groupPeaks[groupIds[line]] = peaks[line];
            }

            chart.BeginUpdate();
            try
            {
                double x0 = (double)snapshot.DisplayStartSampleIndex / snapshot.SampleRateHz;
                for (int line = 0; line < traces.Length; line++)
                {
                    double[] samples = traces[line];
                    if (samples == null) continue;
                    double groupPeak = groupPeaks[groupIds[line]];
                    if (groupPeak > 0.0 && !double.IsNaN(groupPeak)
                        && !double.IsInfinity(groupPeak))
                    {
                        for (int i = 0; i < samples.Length; i++)
                            samples[i] = (samples[i] - means[line]) / groupPeak;
                    }
                    else Array.Clear(samples, 0, samples.Length);
                    chart.SetLineData(line, samples, snapshot.SampleRateHz,
                        x0, samples.Length);
                }
            }
            finally { chart.EndUpdate(); }
        }

        private static double Mean(double[] samples)
        {
            double mean = 0.0;
            for (int i = 0; i < samples.Length; i++)
                mean += samples[i] / samples.Length;
            return mean;
        }
    }
}
