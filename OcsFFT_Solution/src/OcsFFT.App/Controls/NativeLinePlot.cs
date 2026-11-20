// =====================================================================
// ENF OcsFFT — App / Controls / NativeLinePlot.cs
// ---------------------------------------------------------------------
// High-speed 100% native WPF engineering line/scatter chart built atop
// Enf.OcsFFT.Charting.Native. Features:
//   * DrawingGroup scene caching (zero geometry rebuild during mouse move)
//   * O(log N) binary-search viewport culling on monotonic X arrays
//   * Min/Max bucket decimation preserving all signal peaks at 60+ FPS
//   * Mouse-wheel XY zoom (Shift=X-only, Ctrl=Y-only), Left-drag pan,
//     Right-drag Box-Zoom, Double-click fit, and A/B/C/D cursors.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum AxisTickStyle
    {
        Plain = 0,
        Si = 1,
        Time = 2,
        LogDecade = 3
    }

    public sealed class NativeLinePlot : FrameworkElement
    {
        public const int LineCount = 8;

        private sealed class LineSlot
        {
            public double[] Xs;
            public double[] Ys;
            public bool MonotonicX;
            public bool Scatter;
            public bool GapMode;
            public bool Visible = true;
            public string Label = "";
            public Rect LegendHitRect = Rect.Empty;
        }

        private static readonly Color[] PaletteColors =
        {
            Color.FromRgb(255, 148, 48),   // 0: Orange
            Color.FromRgb(64, 220, 134),   // 1: Green
            Color.FromRgb(0, 210, 224),    // 2: Cyan
            Color.FromRgb(242, 201, 76),   // 3: Yellow
            Color.FromRgb(142, 154, 176),  // 4: Gray
            Color.FromRgb(179, 136, 255),  // 5: Violet
            Color.FromRgb(255, 110, 168),  // 6: Pink
            Color.FromRgb(77, 163, 255)    // 7: Blue
        };

        private static readonly Pen[] SolidPens;
        private static readonly Brush[] DotBrushes;
        private static readonly Brush PlotBg = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 26)));
        private static readonly Brush BoxZoomFill = Freeze(new SolidColorBrush(Color.FromArgb(40, 0, 210, 224)));
        private static readonly Pen BoxZoomPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0, 210, 224))), 1.2) { DashStyle = DashStyles.Dash });
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(46, 130, 160, 195))), 1.0));
        private static readonly Pen ZeroPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(80, 160, 185, 210))), 1.0));
        private static readonly Pen BorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(68, 84, 104))), 1.0));
        private static readonly Pen CursorXPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 214, 102))), 1.2) { DashStyle = DashStyles.Dash });
        private static readonly Pen CursorYPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(120, 230, 255))), 1.2) { DashStyle = DashStyles.Dash });
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(192, 206, 224)));
        private static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromRgb(132, 148, 170)));
        private static readonly Brush GuideBrush = Freeze(new SolidColorBrush(Color.FromArgb(200, 255, 205, 112)));
        private static readonly Pen GuideDashedPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(140, 255, 205, 112))), 1.0) { DashStyle = DashStyles.Dash });
        private static readonly Pen GuideSolidPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(140, 255, 205, 112))), 1.0));
        private static readonly Brush LightPlotBg = Freeze(new SolidColorBrush(Color.FromRgb(252, 253, 255)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(28, 34, 44)));
        private static readonly Brush LightDimBrush = Freeze(new SolidColorBrush(Color.FromRgb(92, 98, 110)));
        private static readonly Pen LightGridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(40, 80, 100, 130))), 1.0));
        private static readonly Pen LightBorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(185, 195, 210))), 1.0));
        private static readonly Pen ReferenceTracePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(165, 160, 178, 204))), 1.3) { DashStyle = DashStyles.DashDot });
        private static readonly Pen CrosshairPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(115, 160, 200, 240))), 0.9) { DashStyle = DashStyles.Dot });
        private static readonly Typeface UiTypeface = new Typeface("Segoe UI");
        private static readonly Typeface MonoTypeface = new Typeface("Consolas");

        static NativeLinePlot()
        {
            SolidPens = new Pen[LineCount];
            DotBrushes = new Brush[LineCount];
            for (int i = 0; i < LineCount; i++)
            {
                var b = Freeze(new SolidColorBrush(PaletteColors[i]));
                DotBrushes[i] = b;
                SolidPens[i] = FreezePen(new Pen(b, 1.5));
            }
        }

        private readonly LineSlot[] _slots = new LineSlot[LineCount];
        private double[] _hGuideY = new double[0];
        private string[] _hGuideLabels = new string[0];
        private bool[] _hGuideDashed = new bool[0];
        private double[] _markerX = new double[0];
        private string[] _markerLabels = new string[0];

        private string _xTitle = "X";
        private string _yTitle = "Y";
        private AxisTickStyle _xStyle = AxisTickStyle.Plain;
        private AxisTickStyle _yStyle = AxisTickStyle.Plain;

        private double _xMin = 0.0, _xMax = 1.0, _yMin = -1.0, _yMax = 1.0;
        private bool _userZoomed;

        // Cached static/data scene so hover readout does NOT rebuild geometries
        private DrawingGroup _cachedScene;
        private bool _sceneDirty = true;
        private double _cachedW, _cachedH;
        private bool _cachedIsLight;

        // Pinned Reference Trace ("Before vs After" comparison)
        private double[] _refXs;
        private double[] _refYs;
        private string _refLabel = "";

        // Cursors A/B (X) and C/D (Y)
        private bool _showXCursor, _showYCursor;
        private double _curA, _curB, _curC, _curD;
        private int _dragCursor;

        // Mouse pan, box-zoom & hover
        private bool _panning;
        private bool _boxZooming;
        private Point _panStartPt;
        private Point _boxCurrPt;
        private double _panStartXMin, _panStartXMax, _panStartYMin, _panStartYMax;
        private Point? _hoverPt;

        public bool AutoStickyZoom { get; set; }
        public bool EnableMouseDragPan { get; set; }
        public bool IsOverviewVisible { get; set; }

        public event EventHandler CursorMoved;

        public NativeLinePlot()
        {
            for (int i = 0; i < LineCount; i++) _slots[i] = new LineSlot();
            ClipToBounds = true;
            Focusable = true;
            AutoStickyZoom = true;
            EnableMouseDragPan = true;
        }

        private void InvalidateScene()
        {
            _sceneDirty = true;
            InvalidateVisual();
        }

        public void SetAxisStyle(string xTitle, string yTitle, AxisTickStyle xTickStyle, AxisTickStyle yTickStyle)
        {
            _xTitle = xTitle ?? "";
            _yTitle = yTitle ?? "";
            _xStyle = xTickStyle;
            _yStyle = yTickStyle;
            InvalidateScene();
        }

        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                _slots[i].Xs = null;
                _slots[i].Ys = null;
                _slots[i].MonotonicX = false;
                _slots[i].Visible = true;
                _slots[i].Scatter = false;
                _slots[i].GapMode = false;
            }
            _hGuideY = new double[0];
            _hGuideLabels = new string[0];
            _hGuideDashed = new bool[0];
            _markerX = new double[0];
            _markerLabels = new string[0];
            _userZoomed = false;
            InvalidateScene();
        }

        public void SetParametricData(int lineIndex, double[] xs, double[] ys)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            double[] xCopy = xs != null ? (double[])xs.Clone() : null;
            double[] yCopy = ys != null ? (double[])ys.Clone() : null;
            _slots[lineIndex].Xs = xCopy;
            _slots[lineIndex].Ys = yCopy;
            _slots[lineIndex].MonotonicX = CheckMonotonicAscending(xCopy);
            if (!_userZoomed) ComputeExtents();
            InvalidateScene();
        }

        public void SetScatterMode(int lineIndex, bool isScatter)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Scatter = isScatter;
            InvalidateScene();
        }

        public void SetGapMode(int lineIndex, bool hasGaps)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].GapMode = hasGaps;
            InvalidateScene();
        }

        public void SetLineVisible(int lineIndex, bool visible)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Visible = visible;
            InvalidateScene();
        }

        public void SetSeriesLabel(int lineIndex, string label)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Label = label ?? "";
            InvalidateVisual();
        }

        public void PinReferenceTrace(int sourceSlot = 0, string label = "Ref")
        {
            if (sourceSlot < 0 || sourceSlot >= LineCount) return;
            LineSlot src = _slots[sourceSlot];
            if (src.Xs == null || src.Ys == null || src.Xs.Length == 0) return;
            _refXs = (double[])src.Xs.Clone();
            _refYs = (double[])src.Ys.Clone();
            _refLabel = string.IsNullOrEmpty(label) ? (src.Label + " (Ref)") : label;
            InvalidateScene();
        }

        public void ClearReferenceTrace()
        {
            _refXs = null;
            _refYs = null;
            _refLabel = "";
            InvalidateScene();
        }

        public void SetSeriesLabels(params string[] labels)
        {
            for (int i = 0; i < LineCount; i++)
                _slots[i].Label = (labels != null && i < labels.Length && labels[i] != null) ? labels[i] : "";
            InvalidateVisual();
        }

        private static bool IsLightThemeActive()
        {
            try
            {
                if (Application.Current != null && Application.Current.Resources["Brush.Window"] is SolidColorBrush b)
                {
                    Color c = b.Color;
                    return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 140.0;
                }
            }
            catch { }
            return false;
        }

        public void SetHorizontalGuides(double[] ys, string[] labels, bool[] dashed)
        {
            _hGuideY = ys ?? new double[0];
            _hGuideLabels = labels ?? new string[0];
            _hGuideDashed = dashed ?? new bool[0];
            InvalidateScene();
        }

        public void SetPointMarkers(double[] xs, string[] labels)
        {
            _markerX = xs ?? new double[0];
            _markerLabels = labels ?? new string[0];
            InvalidateScene();
        }

        public void ZoomExtents()
        {
            _userZoomed = false;
            ComputeExtents();
            InvalidateScene();
        }

        public void ZoomIn()
        {
            ZoomByFactor(0.65, 0.5, 0.5, true, true);
        }

        public void ZoomOut()
        {
            ZoomByFactor(1.5, 0.5, 0.5, true, true);
        }

        private void ZoomByFactor(double factor, double fx, double fy, bool zoomX, bool zoomY)
        {
            if (zoomX)
            {
                double xSpan = _xMax - _xMin;
                double anchorX = _xMin + fx * xSpan;
                double newXSpan = Math.Max(1e-12, Math.Min(1e12, xSpan * factor));
                _xMin = anchorX - fx * newXSpan;
                _xMax = _xMin + newXSpan;
            }
            if (zoomY)
            {
                double ySpan = _yMax - _yMin;
                double anchorY = _yMin + fy * ySpan;
                double newYSpan = Math.Max(1e-12, Math.Min(1e12, ySpan * factor));
                _yMin = anchorY - fy * newYSpan;
                _yMax = _yMin + newYSpan;
            }
            _userZoomed = true;
            InvalidateScene();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        public void SetCursors(bool showX, bool showY, double x0, double x1, double y0, double y1)
        {
            _showXCursor = showX;
            _showYCursor = showY;
            _curA = x0; _curB = x1; _curC = y0; _curD = y1;
            InvalidateVisual();
            if (showX || showY)
            {
                EventHandler h = CursorMoved;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public void GetCursorPositions(out double x0, out double x1, out double y0, out double y1)
        {
            x0 = _curA; x1 = _curB; y0 = _curC; y1 = _curD;
        }

        private static bool CheckMonotonicAscending(double[] xs)
        {
            if (xs == null || xs.Length < 2) return false;
            for (int i = 1; i < xs.Length; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsNaN(xs[i - 1]) || xs[i] < xs[i - 1]) return false;
            }
            return true;
        }

        private void ComputeExtents()
        {
            double xMin = double.PositiveInfinity, xMax = double.NegativeInfinity;
            double yMin = double.PositiveInfinity, yMax = double.NegativeInfinity;
            bool any = false;

            for (int i = 0; i < LineCount; i++)
            {
                LineSlot s = _slots[i];
                if (!s.Visible || s.Xs == null || s.Ys == null) continue;
                int n = Math.Min(s.Xs.Length, s.Ys.Length);
                for (int k = 0; k < n; k++)
                {
                    double x = s.Xs[k], y = s.Ys[k];
                    if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) continue;
                    if (x < xMin) xMin = x;
                    if (x > xMax) xMax = x;
                    if (y < yMin) yMin = y;
                    if (y > yMax) yMax = y;
                    any = true;
                }
            }
            for (int g = 0; g < _hGuideY.Length; g++)
            {
                double gy = _hGuideY[g];
                if (!double.IsNaN(gy) && !double.IsInfinity(gy) && any)
                {
                    if (gy < yMin) yMin = gy;
                    if (gy > yMax) yMax = gy;
                }
            }

            if (!any) { _xMin = 0.0; _xMax = 1.0; _yMin = -1.0; _yMax = 1.0; return; }

            double dx = xMax - xMin;
            if (dx < 1e-12) { double p = Math.Max(1e-6, Math.Abs(xMin) * 0.1 + 0.5); xMin -= p; xMax += p; }
            else { xMin -= dx * 0.02; xMax += dx * 0.02; }

            double dy = yMax - yMin;
            if (dy < 1e-12) { double p = Math.Max(1e-6, Math.Abs(yMin) * 0.1 + 0.5); yMin -= p; yMax += p; }
            else { yMin -= dy * 0.08; yMax += dy * 0.08; }

            _xMin = xMin; _xMax = xMax; _yMin = yMin; _yMax = yMax;
        }

        private Rect GetPlotRect()
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 80 || h < 60) return Rect.Empty;
            return new Rect(58, 12, Math.Max(20, w - 72), Math.Max(20, h - 46));
        }

        private void RebuildSceneCache(double w, double h, Rect plot, double dpi)
        {
            bool light = IsLightThemeActive();
            Brush bgB = light ? LightPlotBg : PlotBg;
            Brush txtB = light ? LightTextBrush : TextBrush;
            Brush dimB = light ? LightDimBrush : DimBrush;
            Pen grdP = light ? LightGridPen : GridPen;
            Pen brdP = light ? LightBorderPen : BorderPen;

            var group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                dc.DrawRectangle(bgB, null, new Rect(0, 0, w, h));

                double xSpan = Math.Max(1e-15, _xMax - _xMin);
                double ySpan = Math.Max(1e-15, _yMax - _yMin);

                int gridDivs = 4;
                for (int i = 0; i <= gridDivs; i++)
                {
                    double frac = i / (double)gridDivs;
                    double gx = plot.Left + frac * plot.Width;
                    double gy = plot.Bottom - frac * plot.Height;
                    dc.DrawLine(grdP, new Point(gx, plot.Top), new Point(gx, plot.Bottom));
                    dc.DrawLine(grdP, new Point(plot.Left, gy), new Point(plot.Right, gy));

                    double xv = _xMin + frac * xSpan;
                    double yv = _yMin + frac * ySpan;
                    var ftX = new FormattedText(FormatTick(xv, _xStyle, xSpan), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, dimB, dpi);
                    dc.DrawText(ftX, new Point(Math.Max(plot.Left, Math.Min(plot.Right - ftX.Width, gx - ftX.Width * 0.5)), plot.Bottom + 3));

                    var ftY = new FormattedText(FormatTick(yv, _yStyle, ySpan), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, dimB, dpi);
                    dc.DrawText(ftY, new Point(Math.Max(2, plot.Left - ftY.Width - 5), Math.Max(plot.Top, gy - ftY.Height * 0.5)));
                }

                if (!string.IsNullOrEmpty(_xTitle))
                {
                    var ftXt = new FormattedText(_xTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, 10.0, txtB, dpi);
                    dc.DrawText(ftXt, new Point(plot.Left + (plot.Width - ftXt.Width) * 0.5, h - ftXt.Height - 2));
                }
                if (!string.IsNullOrEmpty(_yTitle))
                {
                    var ftYt = new FormattedText(_yTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, 10.0, txtB, dpi);
                    dc.PushTransform(new RotateTransform(-90, 11, plot.Top + plot.Height * 0.5));
                    dc.DrawText(ftYt, new Point(11 - ftYt.Width * 0.5, plot.Top + plot.Height * 0.5 - 8));
                    dc.Pop();
                }

                dc.PushClip(new RectangleGeometry(plot));

                if (_yMin < 0.0 && _yMax > 0.0)
                {
                    double zy = MapY(0.0, plot, _yMin, ySpan);
                    dc.DrawLine(ZeroPen, new Point(plot.Left, zy), new Point(plot.Right, zy));
                }
                if (_xMin < 0.0 && _xMax > 0.0)
                {
                    double zx = MapX(0.0, plot, _xMin, xSpan);
                    dc.DrawLine(ZeroPen, new Point(zx, plot.Top), new Point(zx, plot.Bottom));
                }

                for (int g = 0; g < _hGuideY.Length; g++)
                {
                    double gyVal = _hGuideY[g];
                    if (double.IsNaN(gyVal) || double.IsInfinity(gyVal)) continue;
                    double py = MapY(gyVal, plot, _yMin, ySpan);
                    bool dash = g < _hGuideDashed.Length && _hGuideDashed[g];
                    dc.DrawLine(dash ? GuideDashedPen : GuideSolidPen, new Point(plot.Left, py), new Point(plot.Right, py));
                    if (g < _hGuideLabels.Length && !string.IsNullOrEmpty(_hGuideLabels[g]))
                    {
                        var ftG = new FormattedText(_hGuideLabels[g], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, GuideBrush, dpi);
                        dc.DrawText(ftG, new Point(plot.Left + 6, Math.Max(plot.Top + 2, py - ftG.Height - 1)));
                    }
                }

                for (int m = 0; m < _markerX.Length; m++)
                {
                    double mxVal = _markerX[m];
                    if (double.IsNaN(mxVal) || double.IsInfinity(mxVal)) continue;
                    double px = MapX(mxVal, plot, _xMin, xSpan);
                    dc.DrawLine(GuideDashedPen, new Point(px, plot.Top), new Point(px, plot.Bottom));
                    if (m < _markerLabels.Length && !string.IsNullOrEmpty(_markerLabels[m]))
                    {
                        var ftM = new FormattedText(_markerLabels[m], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, GuideBrush, dpi);
                        dc.DrawText(ftM, new Point(Math.Min(plot.Right - ftM.Width - 2, px + 4), plot.Top + 4 + (m % 3) * 13));
                    }
                }

                // Traces with O(log N) viewport culling + Min/Max bucket decimation
                int maxBuckets = Math.Max(220, Math.Min(700, (int)plot.Width));
                for (int sIdx = 0; sIdx < LineCount; sIdx++)
                {
                    LineSlot slot = _slots[sIdx];
                    if (!slot.Visible || slot.Xs == null || slot.Ys == null) continue;
                    int total = Math.Min(slot.Xs.Length, slot.Ys.Length);
                    if (total == 0) continue;

                    int iStart = 0, iEnd = total - 1;
                    if (slot.MonotonicX && total > 32)
                    {
                        iStart = LowerBound(slot.Xs, total, _xMin) - 1;
                        if (iStart < 0) iStart = 0;
                        iEnd = UpperBound(slot.Xs, total, _xMax) + 1;
                        if (iEnd >= total) iEnd = total - 1;
                        if (iEnd < iStart) continue;
                    }
                    int visCount = iEnd - iStart + 1;

                    if (slot.Scatter)
                    {
                        Brush br = DotBrushes[sIdx];
                        int step = visCount > 1500 ? Math.Max(1, visCount / 1500) : 1;
                        for (int i = iStart; i <= iEnd; i += step)
                        {
                            double xv = slot.Xs[i], yv = slot.Ys[i];
                            if (double.IsNaN(xv) || double.IsInfinity(xv) || double.IsNaN(yv) || double.IsInfinity(yv)) continue;
                            if (xv < _xMin || xv > _xMax || yv < _yMin || yv > _yMax) continue;
                            dc.DrawEllipse(br, null, new Point(MapX(xv, plot, _xMin, xSpan), MapY(yv, plot, _yMin, ySpan)), 2.3, 2.3);
                        }
                    }
                    else
                    {
                        var geo = new StreamGeometry();
                        using (StreamGeometryContext ctx = geo.Open())
                        {
                            bool inSeg = false;
                            if (visCount <= maxBuckets * 2 || slot.GapMode)
                            {
                                for (int i = iStart; i <= iEnd; i++)
                                {
                                    double xv = slot.Xs[i], yv = slot.Ys[i];
                                    if (double.IsNaN(xv) || double.IsInfinity(xv) || double.IsNaN(yv) || double.IsInfinity(yv))
                                    {
                                        inSeg = false;
                                        continue;
                                    }
                                    var pt = new Point(MapX(xv, plot, _xMin, xSpan), MapY(yv, plot, _yMin, ySpan));
                                    if (!inSeg) { ctx.BeginFigure(pt, false, false); inSeg = true; }
                                    else ctx.LineTo(pt, true, false);
                                }
                            }
                            else
                            {
                                for (int b = 0; b < maxBuckets; b++)
                                {
                                    int b0 = iStart + (int)((long)b * visCount / maxBuckets);
                                    int b1 = iStart + (int)((long)(b + 1) * visCount / maxBuckets);
                                    if (b1 <= b0) b1 = b0 + 1;
                                    if (b1 > iEnd + 1) b1 = iEnd + 1;
                                    double yLo = double.PositiveInfinity, yHi = double.NegativeInfinity;
                                    double xMid = slot.Xs[(b0 + b1 - 1) >> 1];
                                    for (int k = b0; k < b1; k++)
                                    {
                                        double yv = slot.Ys[k];
                                        if (double.IsNaN(yv) || double.IsInfinity(yv)) continue;
                                        if (yv < yLo) yLo = yv;
                                        if (yv > yHi) yHi = yv;
                                    }
                                    if (double.IsInfinity(yLo) || double.IsNaN(xMid)) { inSeg = false; continue; }
                                    double px = MapX(xMid, plot, _xMin, xSpan);
                                    var p1 = new Point(px, MapY(yLo, plot, _yMin, ySpan));
                                    var p2 = new Point(px, MapY(yHi, plot, _yMin, ySpan));
                                    if (!inSeg) { ctx.BeginFigure(p1, false, false); inSeg = true; }
                                    else ctx.LineTo(p1, true, false);
                                    if (Math.Abs(p2.Y - p1.Y) > 0.5) ctx.LineTo(p2, true, false);
                                }
                            }
                        }
                        geo.Freeze();
                        dc.DrawGeometry(null, SolidPens[sIdx], geo);
                    }
                }

                if (_refXs != null && _refYs != null && _refXs.Length > 1)
                {
                    int nRef = Math.Min(_refXs.Length, _refYs.Length);
                    var refGeo = new StreamGeometry();
                    using (StreamGeometryContext rCtx = refGeo.Open())
                    {
                        bool inRef = false;
                        int step = Math.Max(1, nRef / 600);
                        for (int ri = 0; ri < nRef; ri += step)
                        {
                            double rx = _refXs[ri], ry = _refYs[ri];
                            if (double.IsNaN(rx) || double.IsInfinity(rx) || double.IsNaN(ry) || double.IsInfinity(ry)) { inRef = false; continue; }
                            var rpt = new Point(MapX(rx, plot, _xMin, xSpan), MapY(ry, plot, _yMin, ySpan));
                            if (!inRef) { rCtx.BeginFigure(rpt, false, false); inRef = true; }
                            else rCtx.LineTo(rpt, true, false);
                        }
                    }
                    refGeo.Freeze();
                    dc.DrawGeometry(null, ReferenceTracePen, refGeo);
                }

                dc.Pop(); // end clip
                dc.DrawRectangle(null, brdP, plot);
            }
            group.Freeze();
            _cachedScene = group;
            _cachedW = w;
            _cachedH = h;
            _cachedIsLight = light;
            _sceneDirty = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 4 || h <= 4) return;
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            bool curLight = IsLightThemeActive();
            if (_sceneDirty || _cachedScene == null || Math.Abs(_cachedW - w) > 0.5 || Math.Abs(_cachedH - h) > 0.5 || _cachedIsLight != curLight)
                RebuildSceneCache(w, h, plot, dpi);

            dc.DrawDrawing(_cachedScene);

            double xSpan = Math.Max(1e-15, _xMax - _xMin);
            double ySpan = Math.Max(1e-15, _yMax - _yMin);

            // Overlay layer: Cursors + Right-drag Box-Zoom + Hover Coordinate Badge
            dc.PushClip(new RectangleGeometry(plot));
            if (_showXCursor)
            {
                double pa = MapX(_curA, plot, _xMin, xSpan);
                double pb = MapX(_curB, plot, _xMin, xSpan);
                dc.DrawLine(CursorXPen, new Point(pa, plot.Top), new Point(pa, plot.Bottom));
                dc.DrawLine(CursorXPen, new Point(pb, plot.Top), new Point(pb, plot.Bottom));
                dc.DrawText(new FormattedText("A", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, GuideBrush, dpi), new Point(pa + 3, plot.Top + 3));
                dc.DrawText(new FormattedText("B", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, GuideBrush, dpi), new Point(pb + 3, plot.Top + 3));
            }
            if (_showYCursor)
            {
                double pc = MapY(_curC, plot, _yMin, ySpan);
                double pd = MapY(_curD, plot, _yMin, ySpan);
                dc.DrawLine(CursorYPen, new Point(plot.Left, pc), new Point(plot.Right, pc));
                dc.DrawLine(CursorYPen, new Point(plot.Left, pd), new Point(plot.Right, pd));
                dc.DrawText(new FormattedText("C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, TextBrush, dpi), new Point(plot.Left + 4, pc - 13));
                dc.DrawText(new FormattedText("D", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, TextBrush, dpi), new Point(plot.Left + 4, pd - 13));
            }
            if (_boxZooming)
            {
                var r = new Rect(_panStartPt, _boxCurrPt);
                dc.DrawRectangle(BoxZoomFill, BoxZoomPen, r);
            }
            if (_hoverPt.HasValue && plot.Contains(_hoverPt.Value) && !_panning && !_boxZooming)
            {
                Point hp = _hoverPt.Value;
                dc.DrawLine(CrosshairPen, new Point(hp.X, plot.Top), new Point(hp.X, plot.Bottom));
                dc.DrawLine(CrosshairPen, new Point(plot.Left, hp.Y), new Point(plot.Right, hp.Y));
                double hx = _xMin + ((hp.X - plot.Left) / plot.Width) * xSpan;
                double hy = _yMin + ((plot.Bottom - hp.Y) / plot.Height) * ySpan;
                string txt = FormatTick(hx, _xStyle, xSpan) + " , " + FormatTick(hy, _yStyle, ySpan);
                if (_showXCursor)
                {
                    double dx = Math.Abs(_curB - _curA);
                    txt += " | ΔX=" + FormatTick(dx, _xStyle, xSpan) + (dx > 1e-12 ? (" (" + FormatSi(1.0 / dx, "Hz") + ")") : "");
                }
                bool light = IsLightThemeActive();
                var ftH = new FormattedText(txt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, light ? LightTextBrush : TextBrush, dpi);
                dc.DrawRectangle(light ? LightPlotBg : PlotBg, BorderPen, new Rect(plot.Right - ftH.Width - 10, plot.Top + 4, ftH.Width + 6, ftH.Height + 3));
                dc.DrawText(ftH, new Point(plot.Right - ftH.Width - 7, plot.Top + 5.5));
            }

            // Interactive clickable legend pills (top-left of plot)
            double lx = plot.Left + 6;
            double ly = plot.Top + 5;
            bool isLight = IsLightThemeActive();
            for (int i = 0; i < LineCount; i++)
            {
                LineSlot sl = _slots[i];
                sl.LegendHitRect = Rect.Empty;
                if (sl.Xs == null || sl.Xs.Length == 0 || string.IsNullOrEmpty(sl.Label)) continue;
                var ftL = new FormattedText(sl.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, 9.0,
                    sl.Visible ? (isLight ? LightTextBrush : TextBrush) : (isLight ? LightDimBrush : DimBrush), dpi);
                double pw = ftL.Width + 18;
                double ph = ftL.Height + 4;
                if (lx + pw > plot.Right - 140) break;
                var rPill = new Rect(lx, ly, pw, ph);
                sl.LegendHitRect = rPill;
                dc.DrawRoundedRectangle(isLight ? LightPlotBg : PlotBg, BorderPen, rPill, 3, 3);
                dc.DrawEllipse(sl.Visible ? DotBrushes[i] : DimBrush, null, new Point(lx + 7, ly + ph * 0.5), 3.2, 3.2);
                dc.DrawText(ftL, new Point(lx + 13, ly + 1.5));
                lx += pw + 5;
            }
            dc.Pop();
        }

        private static int LowerBound(double[] arr, int count, double target)
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (arr[mid] < target) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static int UpperBound(double[] arr, int count, double target)
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (arr[mid] <= target) lo = mid + 1;
                else hi = mid;
            }
            return lo - 1;
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            HandleWheelZoom(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!e.Handled) HandleWheelZoom(e);
        }

        private void HandleWheelZoom(MouseWheelEventArgs e)
        {
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;
            Point p = e.GetPosition(this);
            double fx = Math.Max(0.0, Math.Min(1.0, (p.X - plot.Left) / plot.Width));
            double fy = Math.Max(0.0, Math.Min(1.0, (plot.Bottom - p.Y) / plot.Height));

            double factor = e.Delta > 0 ? 0.78 : 1.28;
            bool zoomX = (Keyboard.Modifiers & ModifierKeys.Control) == 0;
            bool zoomY = (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
            ZoomByFactor(factor, fx, fy, zoomX, zoomY);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.ClickCount == 2) { ZoomExtents(); e.Handled = true; return; }
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;
            Point p = e.GetPosition(this);
            for (int i = 0; i < LineCount; i++)
            {
                if (!_slots[i].LegendHitRect.IsEmpty && _slots[i].LegendHitRect.Contains(p))
                {
                    _slots[i].Visible = !_slots[i].Visible;
                    InvalidateScene();
                    e.Handled = true;
                    return;
                }
            }
            double xSpan = Math.Max(1e-15, _xMax - _xMin);
            double ySpan = Math.Max(1e-15, _yMax - _yMin);

            _dragCursor = 0;
            if (_showXCursor)
            {
                if (Math.Abs(p.X - MapX(_curA, plot, _xMin, xSpan)) < 7.0) _dragCursor = 1;
                else if (Math.Abs(p.X - MapX(_curB, plot, _xMin, xSpan)) < 7.0) _dragCursor = 2;
            }
            if (_dragCursor == 0 && _showYCursor)
            {
                if (Math.Abs(p.Y - MapY(_curC, plot, _yMin, ySpan)) < 7.0) _dragCursor = 3;
                else if (Math.Abs(p.Y - MapY(_curD, plot, _yMin, ySpan)) < 7.0) _dragCursor = 4;
            }

            if (_dragCursor != 0 || EnableMouseDragPan)
            {
                _panning = _dragCursor == 0;
                _panStartPt = p;
                _panStartXMin = _xMin; _panStartXMax = _xMax;
                _panStartYMin = _yMin; _panStartYMax = _yMax;
                CaptureMouse();
                e.Handled = true;
            }
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;
            Point p = e.GetPosition(this);
            if (!plot.Contains(p)) return;
            _boxZooming = true;
            _panStartPt = p;
            _boxCurrPt = p;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (!_boxZooming) return;
            _boxZooming = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Rect plot = GetPlotRect();
            Point p = e.GetPosition(this);
            double dxPx = Math.Abs(p.X - _panStartPt.X);
            double dyPx = Math.Abs(p.Y - _panStartPt.Y);
            if (dxPx >= 8.0 && dyPx >= 8.0 && !plot.IsEmpty)
            {
                double x0 = Math.Max(plot.Left, Math.Min(plot.Right, Math.Min(_panStartPt.X, p.X)));
                double x1 = Math.Max(plot.Left, Math.Min(plot.Right, Math.Max(_panStartPt.X, p.X)));
                double y0 = Math.Max(plot.Top, Math.Min(plot.Bottom, Math.Min(_panStartPt.Y, p.Y)));
                double y1 = Math.Max(plot.Top, Math.Min(plot.Bottom, Math.Max(_panStartPt.Y, p.Y)));
                double xSpan = _xMax - _xMin;
                double ySpan = _yMax - _yMin;
                double nxMin = _xMin + ((x0 - plot.Left) / plot.Width) * xSpan;
                double nxMax = _xMin + ((x1 - plot.Left) / plot.Width) * xSpan;
                double nyMax = _yMin + ((plot.Bottom - y0) / plot.Height) * ySpan;
                double nyMin = _yMin + ((plot.Bottom - y1) / plot.Height) * ySpan;
                if (nxMax - nxMin > 1e-12 && nyMax - nyMin > 1e-12)
                {
                    _xMin = nxMin; _xMax = nxMax;
                    _yMin = nyMin; _yMax = nyMax;
                    _userZoomed = true;
                    InvalidateScene();
                    e.Handled = true;
                    return;
                }
            }
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rect plot = GetPlotRect();
            Point p = e.GetPosition(this);

            if (_boxZooming)
            {
                _boxCurrPt = p;
                InvalidateVisual();
                return;
            }

            if (_dragCursor != 0 && !plot.IsEmpty)
            {
                double xSpan = Math.Max(1e-15, _xMax - _xMin);
                double ySpan = Math.Max(1e-15, _yMax - _yMin);
                double xv = _xMin + Math.Max(0.0, Math.Min(1.0, (p.X - plot.Left) / plot.Width)) * xSpan;
                double yv = _yMin + Math.Max(0.0, Math.Min(1.0, (plot.Bottom - p.Y) / plot.Height)) * ySpan;
                if (_dragCursor == 1) _curA = xv;
                else if (_dragCursor == 2) _curB = xv;
                else if (_dragCursor == 3) _curC = yv;
                else if (_dragCursor == 4) _curD = yv;
                EventHandler h = CursorMoved;
                if (h != null) h(this, EventArgs.Empty);
                InvalidateVisual();
                return;
            }

            if (_panning && !plot.IsEmpty)
            {
                double dx = ((p.X - _panStartPt.X) / plot.Width) * (_panStartXMax - _panStartXMin);
                double dy = ((p.Y - _panStartPt.Y) / plot.Height) * (_panStartYMax - _panStartYMin);
                _xMin = _panStartXMin - dx; _xMax = _panStartXMax - dx;
                _yMin = _panStartYMin + dy; _yMax = _panStartYMax + dy;
                _userZoomed = true;
                InvalidateScene();
                return;
            }

            if (plot.Contains(p))
            {
                _hoverPt = p;
                InvalidateVisual(); // Only redraws lightweight overlay, NOT cached geometries!
            }
            else if (_hoverPt.HasValue)
            {
                _hoverPt = null;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            _panning = false;
            _dragCursor = 0;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverPt.HasValue) { _hoverPt = null; InvalidateVisual(); }
        }

        private static double MapX(double x, Rect plot, double xMin, double xSpan)
        {
            return plot.Left + ((x - xMin) / xSpan) * plot.Width;
        }

        private static double MapY(double y, Rect plot, double yMin, double ySpan)
        {
            return plot.Bottom - ((y - yMin) / ySpan) * plot.Height;
        }

        private static string FormatTick(double v, AxisTickStyle style, double span)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            if (style == AxisTickStyle.LogDecade) return FormatSi(Math.Pow(10.0, v), "Hz");
            if (style == AxisTickStyle.Time) return FormatSi(v, "s");
            if (style == AxisTickStyle.Si) return FormatSi(v, "");
            if (Math.Abs(v) < 1e-12) return "0";
            if (Math.Abs(v) >= 1e5 || (Math.Abs(v) < 1e-3 && span < 1e-2))
                return v.ToString("G3", CultureInfo.InvariantCulture);
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatSi(double v, string unit)
        {
            double av = Math.Abs(v);
            if (av < 1e-15) return "0" + (unit.Length > 0 ? " " + unit : "");
            if (av >= 1e9) return (v / 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " G" + unit;
            if (av >= 1e6) return (v / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
            if (av >= 1e3) return (v / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " k" + unit;
            if (av >= 1.0) return v.ToString("0.##", CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : "");
            if (av >= 1e-3) return (v * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (av >= 1e-6) return (v * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " µ" + unit;
            return (v * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
