// =====================================================================
// ENF OcsFFT — App / Controls / NativeScopeHeatmap.cs
// ---------------------------------------------------------------------
// Native phosphor/persistence heatmap control for OscilloscopeWindow.
// Uses an in-place WriteableBitmap BGRA pixel blit driven by a
// precomputed 256-entry color LUT with cached graticule/legend resources.
// =====================================================================

using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeScopeHeatmap : Grid
    {
        private sealed class PlotSurface : FrameworkElement
        {
            private readonly NativeScopeHeatmap _owner;
            public PlotSurface(NativeScopeHeatmap owner) { _owner = owner; ClipToBounds = true; }
            protected override void OnRender(DrawingContext dc) { _owner.RenderSurface(dc, ActualWidth, ActualHeight); }
        }

        private const int LutSize = 256;
        private static readonly int[] DefaultBgraLut = BuildPhosphorLut();

        private static readonly Brush DarkBg = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 26)));
        private static readonly Brush DarkSurface = Freeze(new SolidColorBrush(Color.FromRgb(22, 26, 34)));
        private static readonly Pen DarkBorder = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(64, 78, 96))), 1.0));
        private static readonly Pen DarkGrid = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(60, 140, 168, 200))), 0.8));
        private static readonly Brush DarkText = Freeze(new SolidColorBrush(Color.FromRgb(196, 208, 224)));
        private static readonly Brush DarkDim = Freeze(new SolidColorBrush(Color.FromRgb(136, 150, 170)));
        private static readonly Typeface UiFont = new Typeface("Segoe UI");
        private static readonly Typeface MonoFont = new Typeface("Consolas");
        private static readonly LinearGradientBrush LegendBrush = BuildLegendBrush();

        private readonly PlotSurface _surface;
        private WriteableBitmap _bitmap;
        private int _bmpCols, _bmpRows;
        private int[] _pixelBuffer;
        private double[,] _lastGrid;
        private double _dataXMin, _dataXMax = 1.0, _dataYMin = -4.0, _dataYMax = 4.0;
        private double _viewXMin, _viewXMax = 1.0, _viewYMin = -4.0, _viewYMax = 4.0;
        private double _colorMin = 0.0, _colorMax = 1.0;
        private string _xTitle = "Time (s)";
        private string _yTitle = "Level (div)";
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _xTicks = Enf.OcsFFT.Charting.Views.AxisTickStyle.Si;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _yTicks = Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain;
        private bool _hasData;
        private double _cachedDpi = 1.0;
        private bool _dpiValid;
        private Rect _cachedPlotRect;
        private RectangleGeometry _cachedPlotClip;
        private RotateTransform _cachedYTitleTransform;
        private long _lastRenderStopwatchTicks;
        private int _deferredRenderPending;
        private bool _surfaceDirty;

        public NativeScopeHeatmap()
        {
            _surface = new PlotSurface(this);
            RenderOptions.SetBitmapScalingMode(_surface, BitmapScalingMode.NearestNeighbor);
            Children.Add(_surface);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _cachedDpi = newDpi.PixelsPerDip > 0.0 ? newDpi.PixelsPerDip : 1.0;
            _dpiValid = true;
            _surface.InvalidateVisual();
        }

        private double EnsureCachedDpi()
        {
            if (!_dpiValid)
            {
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                _cachedDpi = dpi > 0.0 ? dpi : 1.0;
                _dpiValid = true;
            }
            return _cachedDpi;
        }

        private void RequestSurfaceRender()
        {
            _surfaceDirty = true;
            long minTicks;
            if (!NativeRenderPolicy.IsFrameIntervalElapsed(ref _lastRenderStopwatchTicks, out minTicks))
            {
                if (Interlocked.Exchange(ref _deferredRenderPending, 1) == 0)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,
                        new Action(delegate
                        {
                            Interlocked.Exchange(ref _deferredRenderPending, 0);
                            if (_surfaceDirty) _surface.InvalidateVisual();
                        }));
                }
                return;
            }
            _surface.InvalidateVisual();
        }

        public void SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle xTicks, Enf.OcsFFT.Charting.Views.AxisTickStyle yTicks)
        {
            _xTicks = xTicks;
            _yTicks = yTicks;
            _surface.InvalidateVisual();
        }

        public void SetAxisTitles(string xAxis, string yAxis)
        {
            if (xAxis == null || yAxis == null) throw new ArgumentNullException("xAxis");
            _xTitle = xAxis;
            _yTitle = yAxis;
            _surface.InvalidateVisual();
        }

        public void SetColorRange(double minimum, double maximum)
        {
            if (double.IsNaN(minimum) || double.IsInfinity(minimum)) minimum = 0.0;
            if (double.IsNaN(maximum) || double.IsInfinity(maximum) || maximum <= minimum) maximum = minimum + 1.0;
            _colorMin = minimum;
            _colorMax = maximum;
            if (_hasData && _lastGrid != null) BlitPixels(_lastGrid);
            _surface.InvalidateVisual();
        }

        public void SetAxisRanges(double xMin, double xMax, double yMin, double yMax)
        {
            if (!(xMax > xMin) || double.IsNaN(xMin) || double.IsInfinity(xMin) || double.IsNaN(xMax) || double.IsInfinity(xMax)) return;
            if (!(yMax > yMin) || double.IsNaN(yMin) || double.IsInfinity(yMin) || double.IsNaN(yMax) || double.IsInfinity(yMax)) return;
            _viewXMin = xMin;
            _viewXMax = xMax;
            _viewYMin = yMin;
            _viewYMax = yMax;
            _surface.InvalidateVisual();
        }

        public void SetData(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            if (z == null) throw new ArgumentNullException("z");
            int rows = z.GetLength(0);
            int cols = z.GetLength(1);
            if (rows <= 0 || cols <= 0) return;
            _lastGrid = z;
            _dataXMin = xStart;
            _dataXMax = xStart + cols * xStep;
            _dataYMin = yStart;
            _dataYMax = yStart + rows * yStep;
            if (!_hasData)
            {
                _viewXMin = _dataXMin;
                _viewXMax = _dataXMax;
                _viewYMin = _dataYMin;
                _viewYMax = _dataYMax;
                _hasData = true;
            }
            BlitPixels(z);
            RequestSurfaceRender();
        }

        public void ClearAll()
        {
            _hasData = false;
            _lastGrid = null;
            if (_pixelBuffer != null && _bitmap != null)
            {
                Array.Clear(_pixelBuffer, 0, _pixelBuffer.Length);
                _bitmap.WritePixels(new Int32Rect(0, 0, _bmpCols, _bmpRows), _pixelBuffer, _bmpCols * 4, 0);
            }
            _surface.InvalidateVisual();
        }

        private void BlitPixels(double[,] z)
        {
            int rows = z.GetLength(0);
            int cols = z.GetLength(1);
            if (_bitmap == null || _bmpCols != cols || _bmpRows != rows)
            {
                _bmpCols = cols;
                _bmpRows = rows;
                _pixelBuffer = new int[cols * rows];
                _bitmap = new WriteableBitmap(cols, rows, 96, 96, PixelFormats.Bgra32, null);
            }

            double invSpan = _colorMax > _colorMin ? 1.0 / (_colorMax - _colorMin) : 1.0;
            int bgPixel = DefaultBgraLut[0];
            for (int r = 0; r < rows; r++)
            {
                int dstRow = (rows - 1 - r) * cols;
                for (int c = 0; c < cols; c++)
                {
                    double v = z[r, c];
                    if (double.IsNaN(v) || v <= _colorMin)
                    {
                        _pixelBuffer[dstRow + c] = bgPixel;
                    }
                    else
                    {
                        double t = (v - _colorMin) * invSpan;
                        if (t > 1.0) t = 1.0;
                        // Slight gamma boost so low-hit phosphor tails remain legible
                        double g = Math.Sqrt(t);
                        int idx = (int)(g * (LutSize - 1) + 0.5);
                        if (idx < 1 && v > _colorMin) idx = 1;
                        if (idx >= LutSize) idx = LutSize - 1;
                        _pixelBuffer[dstRow + c] = DefaultBgraLut[idx];
                    }
                }
            }

            _bitmap.WritePixels(new Int32Rect(0, 0, cols, rows), _pixelBuffer, cols * 4, 0);
        }

        private void RenderSurface(DrawingContext dc, double width, double height)
        {
            _surfaceDirty = false;
            Volatile.Write(ref _lastRenderStopwatchTicks, Stopwatch.GetTimestamp());
            if (width <= 2 || height <= 2) return;
            dc.DrawRectangle(DarkSurface, null, new Rect(0, 0, width, height));

            const double leftMargin = 54.0;
            const double rightMargin = 58.0;
            const double topMargin = 14.0;
            const double bottomMargin = 38.0;
            double plotW = width - leftMargin - rightMargin;
            double plotH = height - topMargin - bottomMargin;
            if (plotW < 20 || plotH < 20) return;

            var plotRect = new Rect(leftMargin, topMargin, plotW, plotH);
            if (_cachedPlotClip == null || _cachedPlotRect != plotRect)
            {
                _cachedPlotRect = plotRect;
                var clip = new RectangleGeometry(plotRect);
                clip.Freeze();
                _cachedPlotClip = clip;
                var rot = new RotateTransform(-90, 12, plotRect.Top + plotRect.Height * 0.5);
                rot.Freeze();
                _cachedYTitleTransform = rot;
            }
            dc.DrawRectangle(DarkBg, null, plotRect);

            if (_hasData && _bitmap != null && _dataXMax > _dataXMin && _dataYMax > _dataYMin
                && _viewXMax > _viewXMin && _viewYMax > _viewYMin)
            {
                double sx = (_dataXMin - _viewXMin) / (_viewXMax - _viewXMin);
                double sw = (_dataXMax - _dataXMin) / (_viewXMax - _viewXMin);
                double sy = (_viewYMax - _dataYMax) / (_viewYMax - _viewYMin);
                double sh = (_dataYMax - _dataYMin) / (_viewYMax - _viewYMin);
                var dest = new Rect(
                    plotRect.Left + sx * plotRect.Width,
                    plotRect.Top + sy * plotRect.Height,
                    Math.Max(1.0, sw * plotRect.Width),
                    Math.Max(1.0, sh * plotRect.Height));
                dc.PushClip(_cachedPlotClip);
                dc.DrawImage(_bitmap, dest);
                dc.Pop();
            }

            // 10x8 graticule overlay
            for (int i = 1; i < 10; i++)
            {
                double gx = plotRect.Left + plotRect.Width * (i / 10.0);
                dc.DrawLine(DarkGrid, new Point(gx, plotRect.Top), new Point(gx, plotRect.Bottom));
            }
            for (int j = 1; j < 8; j++)
            {
                double gy = plotRect.Top + plotRect.Height * (j / 8.0);
                dc.DrawLine(DarkGrid, new Point(plotRect.Left, gy), new Point(plotRect.Right, gy));
            }
            dc.DrawRectangle(null, DarkBorder, plotRect);

            // Axis tick labels
            for (int i = 0; i <= 5; i++)
            {
                double frac = i / 5.0;
                double xv = _viewXMin + (_viewXMax - _viewXMin) * frac;
                string txt = FormatTick(xv, _xTicks);
                var ft = MakeText(txt, 10, DarkDim, true);
                double tx = plotRect.Left + frac * plotRect.Width - ft.Width * 0.5;
                tx = Math.Max(plotRect.Left, Math.Min(plotRect.Right - ft.Width, tx));
                dc.DrawText(ft, new Point(tx, plotRect.Bottom + 4));
            }
            for (int j = 0; j <= 4; j++)
            {
                double frac = j / 4.0;
                double yv = _viewYMin + (_viewYMax - _viewYMin) * frac;
                string txt = FormatTick(yv, _yTicks);
                var ft = MakeText(txt, 10, DarkDim, true);
                double ty = plotRect.Bottom - frac * plotRect.Height - ft.Height * 0.5;
                dc.DrawText(ft, new Point(Math.Max(2, plotRect.Left - ft.Width - 6), ty));
            }

            // Titles
            if (!string.IsNullOrEmpty(_xTitle))
            {
                var ftX = MakeText(_xTitle, 10.5, DarkText, false);
                dc.DrawText(ftX, new Point(plotRect.Left + (plotRect.Width - ftX.Width) * 0.5, height - ftX.Height - 2));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                var ftY = MakeText(_yTitle, 10.5, DarkText, false);
                dc.PushTransform(_cachedYTitleTransform);
                dc.DrawText(ftY, new Point(12 - ftY.Width * 0.5, plotRect.Top + plotRect.Height * 0.5 - ftY.Height * 0.5));
                dc.Pop();
            }

            // Colorbar legend on right
            var barRect = new Rect(plotRect.Right + 10, plotRect.Top, 14, plotRect.Height);
            dc.DrawRectangle(LegendBrush, DarkBorder, barRect);

            var maxFt = MakeText(_colorMax.ToString("0.#", CultureInfo.InvariantCulture), 9.5, DarkDim, true);
            var minFt = MakeText(_colorMin.ToString("0.#", CultureInfo.InvariantCulture), 9.5, DarkDim, true);
            dc.DrawText(maxFt, new Point(barRect.Right + 4, barRect.Top));
            dc.DrawText(minFt, new Point(barRect.Right + 4, barRect.Bottom - minFt.Height));
        }

        private static LinearGradientBrush BuildLegendBrush()
        {
            var grad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 1),
                EndPoint = new Point(0, 0)
            };
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(13, 18, 26), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(20, 74, 156), 0.25));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(30, 185, 160), 0.55));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(245, 210, 48), 0.82));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(255, 110, 32), 1.0));
            grad.Freeze();
            return grad;
        }

        private static string FormatTick(double v, Enf.OcsFFT.Charting.Views.AxisTickStyle style)
        {
            if (Math.Abs(v) < 1e-15) return "0";
            if (style == Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain) return v.ToString("0.##", CultureInfo.InvariantCulture);
            double abs = Math.Abs(v);
            if (abs >= 1e6) return (v / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "M";
            if (abs >= 1e3) return (v / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "k";
            if (abs >= 1.0) return v.ToString("0.##", CultureInfo.InvariantCulture);
            if (abs >= 1e-3) return (v * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "m";
            if (abs >= 1e-6) return (v * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "µ";
            if (abs >= 1e-9) return (v * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + "n";
            return v.ToString("0.##E+0", CultureInfo.InvariantCulture);
        }

        private FormattedText MakeText(string text, double size, Brush brush, bool mono)
        {
            return new FormattedText(
                text ?? "",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                mono ? MonoFont : UiFont,
                size,
                brush,
                EnsureCachedDpi());
        }

        private static int[] BuildPhosphorLut()
        {
            var lut = new int[LutSize];
            byte[,] stops =
            {
                {  13,  18,  26 },
                {  18,  52, 128 },
                {  24, 148, 175 },
                {  76, 214, 118 },
                { 242, 206,  46 },
                { 255, 115,  32 }
            };
            double[] pos = { 0.0, 0.18, 0.42, 0.65, 0.85, 1.0 };
            for (int i = 0; i < LutSize; i++)
            {
                double t = i / (double)(LutSize - 1);
                int seg = 0;
                while (seg < pos.Length - 2 && t > pos[seg + 1]) seg++;
                double u = (t - pos[seg]) / Math.Max(1e-9, pos[seg + 1] - pos[seg]);
                if (u < 0) u = 0; if (u > 1) u = 1;
                byte r = (byte)(stops[seg, 0] + u * (stops[seg + 1, 0] - stops[seg, 0]));
                byte g = (byte)(stops[seg, 1] + u * (stops[seg + 1, 1] - stops[seg, 1]));
                byte b = (byte)(stops[seg, 2] + u * (stops[seg + 1, 2] - stops[seg, 2]));
                lut[i] = (255 << 24) | (r << 16) | (g << 8) | b;
            }
            return lut;
        }

        private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
