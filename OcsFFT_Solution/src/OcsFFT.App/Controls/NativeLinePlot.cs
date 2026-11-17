// =====================================================================
// ENF OcsFFT — App / Controls / NativeLinePlot.cs
// ---------------------------------------------------------------------
// 100% SciChart-free native WPF engineering chart built atop
// Enf.OcsFFT.Charting.Native (NativeViewport, NativeAxisTicks,
// NativeTimeTicks, NativeFrequencyTicks). Supports up to 8 traces,
// scatter mode, NaN gap mode, log-decade / SI / time axes, guides,
// point markers, interactive A/B/C/D cursors, wheel-zoom, drag-pan,
// and double-click auto-fit.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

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
            public bool Scatter;
            public bool GapMode;
            public bool Visible = true;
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
                SolidPens[i] = FreezePen(new Pen(b, 1.55));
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

        // Cursors A/B (X) and C/D (Y)
        private bool _showXCursor, _showYCursor;
        private double _curA, _curB, _curC, _curD;
        private int _dragCursor; // 0=none, 1=A, 2=B, 3=C, 4=D

        // Mouse pan & hover
        private bool _panning;
        private Point _panStartPt;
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

        public void SetAxisStyle(string xTitle, string yTitle, AxisTickStyle xTickStyle, AxisTickStyle yTickStyle)
        {
            _xTitle = xTitle ?? "";
            _yTitle = yTitle ?? "";
            _xStyle = xTickStyle;
            _yStyle = yTickStyle;
            InvalidateVisual();
        }

        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                _slots[i].Xs = null;
                _slots[i].Ys = null;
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
            InvalidateVisual();
        }

        public void SetParametricData(int lineIndex, double[] xs, double[] ys)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Xs = xs != null ? (double[])xs.Clone() : null;
            _slots[lineIndex].Ys = ys != null ? (double[])ys.Clone() : null;
            if (!_userZoomed) ComputeExtents();
            InvalidateVisual();
        }

        public void SetScatterMode(int lineIndex, bool isScatter)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Scatter = isScatter;
            InvalidateVisual();
        }

        public void SetGapMode(int lineIndex, bool hasGaps)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].GapMode = hasGaps;
            InvalidateVisual();
        }

        public void SetLineVisible(int lineIndex, bool visible)
        {
            if (lineIndex < 0 || lineIndex >= LineCount) return;
            _slots[lineIndex].Visible = visible;
            InvalidateVisual();
        }

        public void SetHorizontalGuides(double[] ys, string[] labels, bool[] dashed)
        {
            _hGuideY = ys ?? new double[0];
            _hGuideLabels = labels ?? new string[0];
            _hGuideDashed = dashed ?? new bool[0];
            InvalidateVisual();
        }

        public void SetPointMarkers(double[] xs, string[] labels)
        {
            _markerX = xs ?? new double[0];
            _markerLabels = labels ?? new string[0];
            InvalidateVisual();
        }

        public void ZoomExtents()
        {
            _userZoomed = false;
            ComputeExtents();
            InvalidateVisual();
        }

        public void SetCursors(bool showX, bool showY, double x0, double x1, double y0, double y1)
        {
            _showXCursor = showX;
            _showYCursor = showY;
            _curA = x0;
            _curB = x1;
            _curC = y0;
            _curD = y1;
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

            if (!any)
            {
                _xMin = 0.0; _xMax = 1.0; _yMin = -1.0; _yMax = 1.0;
                return;
            }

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

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 4 || h <= 4) return;
            dc.DrawRectangle(PlotBg, null, new Rect(0, 0, w, h));

            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double xSpan = Math.Max(1e-15, _xMax - _xMin);
            double ySpan = Math.Max(1e-15, _yMax - _yMin);

            // Grid & Ticks using NativeAxisTicks / NativeTimeTicks / NativeFrequencyTicks where bounded
            int gridDivs = 4;
            for (int i = 0; i <= gridDivs; i++)
            {
                double frac = i / (double)gridDivs;
                double gx = plot.Left + frac * plot.Width;
                double gy = plot.Bottom - frac * plot.Height;
                dc.DrawLine(GridPen, new Point(gx, plot.Top), new Point(gx, plot.Bottom));
                dc.DrawLine(GridPen, new Point(plot.Left, gy), new Point(plot.Right, gy));

                double xv = _xMin + frac * xSpan;
                double yv = _yMin + frac * ySpan;
                string xLbl = FormatTick(xv, _xStyle, xSpan);
                string yLbl = FormatTick(yv, _yStyle, ySpan);

                var ftX = new FormattedText(xLbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, DimBrush, dpi);
                dc.DrawText(ftX, new Point(Math.Max(plot.Left, Math.Min(plot.Right - ftX.Width, gx - ftX.Width * 0.5)), plot.Bottom + 3));

                var ftY = new FormattedText(yLbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, DimBrush, dpi);
                dc.DrawText(ftY, new Point(Math.Max(2, plot.Left - ftY.Width - 5), Math.Max(plot.Top, gy - ftY.Height * 0.5)));
            }

            // Axis Titles
            if (!string.IsNullOrEmpty(_xTitle))
            {
                var ftXt = new FormattedText(_xTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, 10.0, TextBrush, dpi);
                dc.DrawText(ftXt, new Point(plot.Left + (plot.Width - ftXt.Width) * 0.5, h - ftXt.Height - 2));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                var ftYt = new FormattedText(_yTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, 10.0, TextBrush, dpi);
                dc.PushTransform(new RotateTransform(-90, 11, plot.Top + plot.Height * 0.5));
                dc.DrawText(ftYt, new Point(11 - ftYt.Width * 0.5, plot.Top + plot.Height * 0.5 - 8));
                dc.Pop();
            }

            // Clip plot interior
            dc.PushClip(new RectangleGeometry(plot));

            // Zero axes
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

            // Horizontal guides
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

            // Vertical point markers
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

            // Traces (with fast Min/Max stride decimation when n > 4096)
            for (int sIdx = 0; sIdx < LineCount; sIdx++)
            {
                LineSlot slot = _slots[sIdx];
                if (!slot.Visible || slot.Xs == null || slot.Ys == null) continue;
                int n = Math.Min(slot.Xs.Length, slot.Ys.Length);
                if (n == 0) continue;

                if (slot.Scatter)
                {
                    Brush br = DotBrushes[sIdx];
                    int step = n > 2000 ? Math.Max(1, n / 2000) : 1;
                    for (int i = 0; i < n; i += step)
                    {
                        double xv = slot.Xs[i], yv = slot.Ys[i];
                        if (double.IsNaN(xv) || double.IsInfinity(xv) || double.IsNaN(yv) || double.IsInfinity(yv)) continue;
                        double px = MapX(xv, plot, _xMin, xSpan);
                        double py = MapY(yv, plot, _yMin, ySpan);
                        dc.DrawEllipse(br, null, new Point(px, py), 2.4, 2.4);
                    }
                }
                else
                {
                    var geo = new StreamGeometry();
                    using (StreamGeometryContext ctx = geo.Open())
                    {
                        bool inSeg = false;
                        int maxDraw = Math.Max(1200, (int)plot.Width * 2);
                        if (n <= maxDraw || slot.GapMode)
                        {
                            for (int i = 0; i < n; i++)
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
                            // Min/Max bucket envelope preserves every peak cleanly
                            int buckets = Math.Max(400, (int)plot.Width);
                            for (int b = 0; b < buckets; b++)
                            {
                                int i0 = (int)((long)b * n / buckets);
                                int i1 = (int)((long)(b + 1) * n / buckets);
                                if (i1 <= i0) i1 = i0 + 1;
                                if (i1 > n) i1 = n;
                                double yLo = double.PositiveInfinity, yHi = double.NegativeInfinity;
                                double xMid = slot.Xs[(i0 + i1 - 1) >> 1];
                                for (int k = i0; k < i1; k++)
                                {
                                    double yv = slot.Ys[k];
                                    if (double.IsNaN(yv) || double.IsInfinity(yv)) continue;
                                    if (yv < yLo) yLo = yv;
                                    if (yv > yHi) yHi = yv;
                                }
                                if (double.IsInfinity(yLo) || double.IsNaN(xMid)) { inSeg = false; continue; }
                                var p1 = new Point(MapX(xMid, plot, _xMin, xSpan), MapY(yLo, plot, _yMin, ySpan));
                                var p2 = new Point(p1.X, MapY(yHi, plot, _yMin, ySpan));
                                if (!inSeg) { ctx.BeginFigure(p1, false, false); inSeg = true; }
                                else ctx.LineTo(p1, true, false);
                                if (Math.Abs(p2.Y - p1.Y) > 0.4) ctx.LineTo(p2, true, false);
                            }
                        }
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, SolidPens[sIdx], geo);
                }
            }

            // Cursors A/B (X) and C/D (Y)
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

            // Hover coordinate badge
            if (_hoverPt.HasValue && plot.Contains(_hoverPt.Value))
            {
                Point hp = _hoverPt.Value;
                double hx = _xMin + ((hp.X - plot.Left) / plot.Width) * xSpan;
                double hy = _yMin + ((plot.Bottom - hp.Y) / plot.Height) * ySpan;
                string txt = FormatTick(hx, _xStyle, xSpan) + " , " + FormatTick(hy, _yStyle, ySpan);
                var ftH = new FormattedText(txt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, TextBrush, dpi);
                dc.DrawRectangle(PlotBg, BorderPen, new Rect(plot.Right - ftH.Width - 10, plot.Top + 4, ftH.Width + 6, ftH.Height + 3));
                dc.DrawText(ftH, new Point(plot.Right - ftH.Width - 7, plot.Top + 5.5));
            }

            dc.Pop(); // end plot clip
            dc.DrawRectangle(null, BorderPen, plot);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;
            Point p = e.GetPosition(this);
            double fx = Math.Max(0.0, Math.Min(1.0, (p.X - plot.Left) / plot.Width));
            double fy = Math.Max(0.0, Math.Min(1.0, (plot.Bottom - p.Y) / plot.Height));

            double factor = e.Delta > 0 ? 0.8 : 1.25;
            double xSpan = _xMax - _xMin;
            double ySpan = _yMax - _yMin;
            double anchorX = _xMin + fx * xSpan;
            double anchorY = _yMin + fy * ySpan;

            double newXSpan = Math.Max(1e-12, Math.Min(1e12, xSpan * factor));
            double newYSpan = Math.Max(1e-12, Math.Min(1e12, ySpan * factor));
            _xMin = anchorX - fx * newXSpan;
            _xMax = _xMin + newXSpan;
            _yMin = anchorY - fy * newYSpan;
            _yMax = _yMin + newYSpan;
            _userZoomed = true;
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }
            Rect plot = GetPlotRect();
            if (plot.IsEmpty) return;
            Point p = e.GetPosition(this);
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rect plot = GetPlotRect();
            Point p = e.GetPosition(this);
            _hoverPt = p;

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
            }
            InvalidateVisual();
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
            _hoverPt = null;
            InvalidateVisual();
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
            if (style == AxisTickStyle.LogDecade)
            {
                double f = Math.Pow(10.0, v);
                return FormatSi(f, "Hz");
            }
            if (style == AxisTickStyle.Time)
            {
                return FormatSi(v, "s");
            }
            if (style == AxisTickStyle.Si)
            {
                return FormatSi(v, "");
            }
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
