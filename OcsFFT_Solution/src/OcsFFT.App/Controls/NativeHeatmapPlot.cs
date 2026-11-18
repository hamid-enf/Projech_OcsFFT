// =====================================================================
// ENF OcsFFT — App / Controls / NativeHeatmapPlot.cs
// ---------------------------------------------------------------------
// SciChart-free 2D heatmap control wrapping Enf.OcsFFT.Charting.Native
// NativeHeatmapSurface & NativeHeatmap. Automatically max-pools grids
// exceeding NativeHeatmap.MaxColumns (128) x MaxRows (129) so STFT, CWT,
// and LFM Radar Range-Doppler maps render smoothly with exact peaks.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeHeatmapPlot : Grid
    {
        private readonly NativeHeatmapSurface _surface;
        private readonly TextBlock _xTitleText;
        private readonly TextBlock _yTitleText;
        private readonly TextBlock _rangeText;

        public NativeHeatmapPlot()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _yTitleText = new TextBlock
            {
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(2),
                LayoutTransform = new RotateTransform(-90)
            };
            _yTitleText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            Grid.SetRow(_yTitleText, 0);
            Grid.SetColumn(_yTitleText, 0);
            Children.Add(_yTitleText);

            _surface = new NativeHeatmapSurface();
            Grid.SetRow(_surface, 0);
            Grid.SetColumn(_surface, 1);
            Children.Add(_surface);

            var botBar = new DockPanel { Margin = new Thickness(4, 2, 4, 0) };
            _rangeText = new TextBlock
            {
                FontSize = 9.5,
                FontFamily = new FontFamily("Consolas")
            };
            _rangeText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextDim");
            DockPanel.SetDock(_rangeText, Dock.Right);
            botBar.Children.Add(_rangeText);

            _xTitleText = new TextBlock
            {
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _xTitleText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            botBar.Children.Add(_xTitleText);

            Grid.SetRow(botBar, 1);
            Grid.SetColumn(botBar, 1);
            Children.Add(botBar);
        }

        public void SetAxisTitles(string xTitle, string yTitle)
        {
            _xTitleText.Text = xTitle ?? "";
            _yTitleText.Text = yTitle ?? "";
        }

        public void SetColorRange(double min, double max)
        {
            if (max - min < 1e-6) max = min + 1.0;
            _surface.TrySetRange(Math.Max(-999.0, min), Math.Min(999.0, max));
            _rangeText.Text = min.ToString("0.#") + " .. " + max.ToString("0.#") + " dB";
        }

        public void ShowLegend(bool show)
        {
            _rangeText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        public void FitToHome()
        {
            _surface.FitView();
        }

        /// <summary>Accepts z[rows, cols] or z[x, y] (matches legacy SimpleHeatmapChart where
        /// SetData(z, x0, dx, y0, dy) had row=y, col=x or row=x, col=y). Automatically pools
        /// dimensions to <= 128 cols x 129 rows for NativeHeatmap.</summary>
        public void SetData(double[,] z, double x0, double dx, double y0, double dy)
        {
            SetHeatmapInternal(z, x0, dx, y0, dy, false, false);
        }

        public void SetSignedData(double[,] z, double xCenter0, double dx, double yCenter0, double dy)
        {
            SetHeatmapInternal(z, xCenter0, dx, yCenter0, dy, true, true);
        }

        private void SetHeatmapInternal(double[,] z, double x0, double dx, double y0, double dy, bool allowSignedY, bool centerAligned)
        {
            if (z == null) return;
            int rows = z.GetLength(0);
            int cols = z.GetLength(1);
            if (rows < 1 || cols < 1) return;
            if (!(dx > 0.0)) dx = 1.0;
            if (!(dy > 0.0)) dy = 1.0;

            int poolR = Math.Max(1, (int)Math.Ceiling(rows / (double)NativeHeatmap.MaxRows));
            int poolC = Math.Max(1, (int)Math.Ceiling(cols / (double)NativeHeatmap.MaxColumns));
            int outR = Math.Max(1, (int)Math.Ceiling(rows / (double)poolR));
            int outC = Math.Max(1, (int)Math.Ceiling(cols / (double)poolC));
            if (outR > NativeHeatmap.MaxRows) outR = NativeHeatmap.MaxRows;
            if (outC > NativeHeatmap.MaxColumns) outC = NativeHeatmap.MaxColumns;

            double xStart = centerAligned ? x0 - 0.5 * dx : x0;
            double yStart = centerAligned ? y0 - 0.5 * dy : y0;
            var tEdges = new double[outC + 1];
            var fEdges = new double[outR + 1];
            for (int c = 0; c <= outC; c++) tEdges[c] = xStart + Math.Min(cols, c * poolC) * dx;
            for (int r = 0; r <= outR; r++) fEdges[r] = yStart + Math.Min(rows, r * poolR) * dy;

            var pooled = new double[outR, outC];
            for (int r = 0; r < outR; r++)
            {
                int r0 = r * poolR;
                int r1 = Math.Min(rows, r0 + poolR);
                for (int c = 0; c < outC; c++)
                {
                    int c0 = c * poolC;
                    int c1 = Math.Min(cols, c0 + poolC);
                    double mx = double.NegativeInfinity;
                    bool any = false;
                    for (int rr = r0; rr < r1; rr++)
                        for (int cc = c0; cc < c1; cc++)
                        {
                            double v = z[rr, cc];
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (!any || v > mx) { mx = v; any = true; }
                        }
                    pooled[r, c] = any ? Math.Max(-999.0, Math.Min(999.0, mx)) : double.NaN;
                }
            }

            try
            {
                var map = new NativeHeatmap(tEdges, fEdges, pooled, allowSignedY);
                _surface.SetData(map);
            }
            catch (Exception ex)
            {
                _rangeText.Text = "Heatmap rejected: " + ex.Message;
            }
        }
    }
}
