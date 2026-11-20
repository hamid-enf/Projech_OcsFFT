// =====================================================================
// ENF OcsFFT — App / Controls / ScopeChartMigrationContract.cs
// ---------------------------------------------------------------------
// Migration boundary & bottleneck map preparing OscilloscopeWindow to
// replace SciChart (SimpleLineChart + SimpleHeatmapChart across Y-T,
// X-Y, Persistence, and Zoom A-B) with Enf.OcsFFT.Charting.Native.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Windows;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Controls
{
    /// <summary>
    /// Target charting abstraction for the Oscilloscope waveform surface
    /// (normal Y-T rolling/triggered, X-Y parametric, and Zoom A-B).
    /// Designed so <see cref="Enf.OcsFFT.Charting.Native.NativeChartSurface"/>
    /// can plug in directly without generating SciChart-only X arrays or
    /// performing per-frame Clear+Append copies.
    /// </summary>
    public interface IScopeWaveformSurface
    {
        bool IsNativeBackend { get; }
        bool IsOverviewVisible { get; set; }

        void SetUniformSeries(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints);
        void SetParametricSeries(int line, double[] xs, double[] ys);
        void SetXRange(double min, double max);
        void SetYRange(double min, double max);
        void SetCursors(bool vertical, bool horizontal, double x1, double x2, double y1, double y2);
        void SetPointMarkers(string owner, double[] times, string[] labels);
        void ClearPointMarkers(string owner);
    }

    /// <summary>
    /// Target persistence/phosphor heatmap abstraction for the Oscilloscope.
    /// Replacing <see cref="SimpleHeatmapChart"/> with a native surface
    /// (<see cref="NativeHeatmapSurface"/> / <see cref="NativeChartSurface"/>
    /// with <see cref="NativePersistenceMap"/>) eliminates per-frame
    /// <c>UniformHeatmapDataSeries</c> allocation (256x200 doubles = 409.6 KB/frame)
    /// and replaces it with an in-place LUT-to-BGRA pixel blit.
    /// </summary>
    public interface IScopePersistenceSurface
    {
        bool IsNativeBackend { get; }
        void SetPersistenceGrid(double[,] z, double xStart, double xStep, double yStart, double yStep);
    }

    /// <summary>
    /// Bundle covering all three chart surfaces hosted inside OscilloscopeWindow:
    /// Main Y-T/X-Y chart, Persistence heatmap chart, and Zoom A-B chart.
    /// </summary>
    public interface IScopeChartBundle
    {
        IScopeWaveformSurface MainWaveform { get; }
        IScopePersistenceSurface PersistenceHeatmap { get; }
        IScopeWaveformSurface ZoomWaveform { get; }
    }

    /// <summary>
    /// Adapter wrapping the current SciChart-backed <see cref="SimpleLineChart"/>.
    /// </summary>
    public sealed class SciChartScopeWaveformAdapter : IScopeWaveformSurface
    {
        private readonly SimpleLineChart _chart;

        public SciChartScopeWaveformAdapter(SimpleLineChart chart)
        {
            if (chart == null) throw new ArgumentNullException("chart");
            _chart = chart;
        }

        public bool IsNativeBackend { get { return false; } }

        public bool IsOverviewVisible
        {
            get { return _chart.IsOverviewVisible; }
            set { _chart.IsOverviewVisible = value; }
        }

        public void SetUniformSeries(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            _chart.SetLineData(line, samples, sampleRateHz, t0Seconds, maxPoints);
        }

        public void SetParametricSeries(int line, double[] xs, double[] ys)
        {
            _chart.SetParametricData(line, xs, ys);
        }

        public void SetXRange(double min, double max)
        {
            _chart.SetXRange(min, max);
        }

        public void SetYRange(double min, double max)
        {
            _chart.SetYRange(min, max);
        }

        public void SetCursors(bool vertical, bool horizontal, double x1, double x2, double y1, double y2)
        {
            _chart.SetCursors(vertical, horizontal, x1, x2, y1, y2);
        }

        public void SetPointMarkers(string owner, double[] times, string[] labels)
        {
            _chart.SetPointMarkers(owner, times, labels);
        }

        public void ClearPointMarkers(string owner)
        {
            _chart.ClearPointMarkers(owner);
        }
    }

    /// <summary>
    /// Adapter wrapping the current SciChart-backed <see cref="SimpleHeatmapChart"/>.
    /// </summary>
    public sealed class SciChartScopePersistenceAdapter : IScopePersistenceSurface
    {
        private readonly SimpleHeatmapChart _heatmap;

        public SciChartScopePersistenceAdapter(SimpleHeatmapChart heatmap)
        {
            if (heatmap == null) throw new ArgumentNullException("heatmap");
            _heatmap = heatmap;
        }

        public bool IsNativeBackend { get { return false; } }

        public void SetPersistenceGrid(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            _heatmap.SetData(z, xStart, xStep, yStart, yStep);
        }
    }

    /// <summary>
    /// Active native waveform adapter wrapping <see cref="NativeScopeChart"/>
    /// (zero SciChart dependency).
    /// </summary>
    public sealed class NativeScopeChartWaveformAdapter : IScopeWaveformSurface
    {
        private readonly NativeScopeChart _chart;

        public NativeScopeChartWaveformAdapter(NativeScopeChart chart)
        {
            if (chart == null) throw new ArgumentNullException("chart");
            _chart = chart;
        }

        public bool IsNativeBackend { get { return true; } }

        public bool IsOverviewVisible
        {
            get { return _chart.IsOverviewVisible; }
            set { _chart.IsOverviewVisible = value; }
        }

        public void SetUniformSeries(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            _chart.SetLineData(line, samples, sampleRateHz, t0Seconds, maxPoints);
        }

        public void SetParametricSeries(int line, double[] xs, double[] ys)
        {
            _chart.SetParametricData(line, xs, ys);
        }

        public void SetXRange(double min, double max)
        {
            _chart.SetXRange(min, max);
        }

        public void SetYRange(double min, double max)
        {
            _chart.SetYRange(min, max);
        }

        public void SetCursors(bool vertical, bool horizontal, double x1, double x2, double y1, double y2)
        {
            _chart.SetCursors(vertical, horizontal, x1, x2, y1, y2);
        }

        public void SetPointMarkers(string owner, double[] times, string[] labels)
        {
            _chart.SetPointMarkers(owner, times, labels);
        }

        public void ClearPointMarkers(string owner)
        {
            _chart.ClearPointMarkers(owner);
        }
    }

    /// <summary>
    /// Active native persistence heatmap adapter wrapping <see cref="NativeScopeHeatmap"/>
    /// (zero SciChart dependency).
    /// </summary>
    public sealed class NativeScopeChartPersistenceAdapter : IScopePersistenceSurface
    {
        private readonly NativeScopeHeatmap _heatmap;

        public NativeScopeChartPersistenceAdapter(NativeScopeHeatmap heatmap)
        {
            if (heatmap == null) throw new ArgumentNullException("heatmap");
            _heatmap = heatmap;
        }

        public bool IsNativeBackend { get { return true; } }

        public void SetPersistenceGrid(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            _heatmap.SetData(z, xStart, xStep, yStart, yStep);
        }
    }

    /// <summary>
    /// Documents the SciChart-induced conversion bottlenecks in OscilloscopeWindow
    /// and the zero-allocation native primitives in <see cref="Enf.OcsFFT.Charting.Native"/>
    /// that replace them during the upcoming SciChart removal pass.
    /// </summary>
    public static class ScopeSciChartBottleneckAudit
    {
        public static readonly string[] BottleneckSummary = new string[]
        {
            "1. Rolling Y-T (SimpleLineChart.RenderStreamWindow): locks ring, copies linear snap[], folds min/max, materializes exact-length _windowX[]/_windowY[] (up to 262 KB) because SciChart XyDataSeries.Append lacks a count overload, then runs Clear()+Append(). Replace with NativeUniformAnalog + NativeEnvelopePyramid.",
            "2. Triggered Y-T & Zoom A-B (SimpleLineChart.SetLineData + OscilloscopeWindow.Transform): allocates _staticX[] uniform time vectors and transformed division double[] arrays before Clear()+Append(). Replace with NativeUniformProjection directly over raw samples + affine viewport transform.",
            "3. Live X-Y (SimpleLineChart.TrySnapshotXyPair + SetParametricData): allocates fresh double[drawn] outX/outY every ~60 Hz OnStreamTick and copies via Clear()+Append(). Replace with NativeXyTrace / NativeXyDensity backed by reusable ring spans (0 B/frame).",
            "4. Persistence (RenderPersistenceHeatmap + SimpleHeatmapChart.SetData): allocates a new UniformHeatmapDataSeries<double,double,double> (256x200 = 409.6 KB) per frame for SciChart colorization. Replace with NativePersistenceMap / NativeHeatmapSurface in-place LUT->BGRA blit.",
            "5. Overview strip (SimpleLineChart.OnOverviewTimer): 250 ms UI timer walking mirror buffers and rebuilding WPF Canvas children. Now defaulted OFF and replaced by lightweight native overview when enabled.",
            "6. Hardware/UI double-transform: OscilloscopeWindow.Transform/TransformDrain converts volts->divisions into new arrays before chart ingestion; NativeChartSurface affine Y-axis scaling eliminates intermediate division buffers."
        };
    }
}
