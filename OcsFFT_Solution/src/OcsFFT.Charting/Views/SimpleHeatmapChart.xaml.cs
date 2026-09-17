// =====================================================================
// ENF OcsFFT — Charting / Views / SimpleHeatmapChart.xaml.cs
// ---------------------------------------------------------------------------
// Heatmap façade for spectrograms. The app-side views call SetData with a
// 2D array [y][x] plus uniform axis steps, pin the color range and the
// axis ranges — nothing else. This file is one of the two places that
// touch SciChart (the boundary rule); the heatmap API surface is pinned
// to the members verified against the shipped v8 DLL metadata:
// UniformHeatmapDataSeries(TZ[,], xStart, xStep, yStart, yStep, metadata),
// FastUniformHeatmapRenderableSeries.ColorMap (HeatmapColorPalette with
// Minimum/Maximum/GradientStops), NumericAxis.VisibleRange.
// =====================================================================

using System;
using System.Windows.Controls;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleHeatmapChart : UserControl
    {
        public SimpleHeatmapChart()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Replace the heatmap: z[y, x] with uniform cell steps — the cell
        /// [y, x] spans [yStart + y·yStep, +yStep) × [xStart + x·xStep, +xStep).
        /// Pass the full 2D array (the data series is static per analysis).
        /// </summary>
        public void SetData(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            if (z == null) throw new ArgumentNullException("z");
            var series = new SciChart.Charting.Model.DataSeries.Heatmap2DArrayDataSeries
                .UniformHeatmapDataSeries<double, double, double>(z, xStart, xStep, yStart, yStep, null);
            Heatmap.DataSeries = series;
        }

        /// <summary>Color scale range (dB for spectrograms).</summary>
        public void SetColorRange(double minimum, double maximum)
        {
            if (maximum <= minimum) throw new ArgumentOutOfRangeException("maximum");
            Palette.Minimum = minimum;
            Palette.Maximum = maximum;
        }

        /// <summary>Pin both axes to fixed ranges.</summary>
        public void SetAxisRanges(double xMin, double xMax, double yMin, double yMax)
        {
            if (xMax <= xMin) throw new ArgumentOutOfRangeException("xMax");
            if (yMax <= yMin) throw new ArgumentOutOfRangeException("yMax");
            ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(xMin, xMax);
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(yMin, yMax);
        }

        /// <summary>
        /// Set the axis titles (spectrograms: time/frequency; scope
        /// persistence: time/voltage). AxisTitle is the same property the
        /// XAML of this very control sets — proven against the shipped v8
        /// DLL by the existing compiled attribute.
        /// </summary>
        public void SetAxisTitles(string xAxis, string yAxis)
        {
            if (xAxis == null || yAxis == null) throw new ArgumentNullException("xAxis");
            ((NumericAxis)Chart.XAxis).AxisTitle = xAxis;
            ((NumericAxis)Chart.YAxis).AxisTitle = yAxis;
        }

        /// <summary>Detach the data (chart goes blank).</summary>
        public void ClearAll()
        {
            Heatmap.DataSeries = null;
        }
    }
}
