// A display-only frequency slice of one explicit synthetic heatmap column.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeHeatmapSliceSurface : FrameworkElement
    {
        private NativeHeatmapColumn _column;
        private NativeViewport _view, _fit, _pressView;
        private Rect _pressPlot;
        private bool _pressed, _zoomDrag, _dragging;
        private double _pressX, _pressY, _lastGestureX, _lastGestureY;
        private ulong _gestureGeneration;
        private double _rangeFloor = -110, _rangeCeiling = 0;
        private static readonly Brush Back = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Bar = BrushOf(0x57, 0xD5, 0xEC);
        private static readonly Brush Gap = BrushOf(0x43, 0x25, 0x31);
        private static readonly Brush Text = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C);
        private static readonly Typeface Typeface = new Typeface("Segoe UI");
        public event EventHandler ViewChanged;
        public NativeHeatmapColumn Column { get { return _column; } }
        public NativeViewport Viewport { get { return _view; } }

        /// <summary>Keep navigation when switching columns of the same
        /// immutable map; a new map receives a fresh bounded fit.</summary>
        public void SetColumn(NativeHeatmapColumn column)
        {
            if (column == null) throw new ArgumentNullException("column");
            NativeViewport fit;
            if (!NativeViewport.TryCreate(column.FrequencyEdge(0), column.FrequencyEdge(column.Count), _rangeFloor, _rangeCeiling, out fit))
                throw new ArgumentException("Invalid frequency slice domain.", "column");
            bool sameMap = _column != null && ReferenceEquals(_column.Map, column.Map);
            CancelGesture(); _column = column; _fit = fit;
            if (!sameMap) _view = fit;
            Publish();
        }
        /// <summary>Synchronize display level range while keeping the current
        /// frequency zoom and selected immutable column. No sample is changed.</summary>
        public bool TrySetLevelRange(double floor, double ceiling)
        {
            if (!NativeHeatmap.IsValidLevelRange(floor, ceiling)) return false;
            if (_rangeFloor == floor && _rangeCeiling == ceiling) return true;
            NativeViewport fit = _fit, view = _view;
            if (_column != null && (!NativeViewport.TryCreate(_column.FrequencyEdge(0), _column.FrequencyEdge(_column.Count), floor, ceiling, out fit)
                || !NativeViewport.TryCreate(_view.XMin, _view.XMax, floor, ceiling, out view))) return false;
            CancelGesture(); _rangeFloor = floor; _rangeCeiling = ceiling;
            if (_column != null) { _fit = fit; _view = view; }
            Publish(); return true;
        }
        public void Clear()
        {
            if (_column == null) return;
            CancelGesture(); _column = null; _view = _fit = default(NativeViewport); Publish();
        }
        public void FitView()
        {
            if (_column == null) return;
            CancelGesture(); _view = _fit; Publish();
        }
        private void Publish()
        {
            InvalidateVisual(); EventHandler handler = ViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
        private Rect Plot()
        {
            double width = ActualWidth - 104, height = ActualHeight - 42;
            return width <= 0 || height <= 0 ? Rect.Empty : new Rect(14, 10, width, height);
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect plot = Plot();
            if (_column == null || plot.IsEmpty) return;
            dc.DrawRectangle(PlotBack, Border, plot);
            dc.PushClip(new RectangleGeometry(plot));
            for (int row = 0; row < _column.Count; row++)
            {
                double f0 = Math.Max(_view.XMin, _column.FrequencyEdge(row));
                double f1 = Math.Min(_view.XMax, _column.FrequencyEdge(row + 1));
                if (f1 <= f0) continue;
                double left = plot.Left + (f0 - _view.XMin) / _view.XSpan * plot.Width;
                double right = plot.Left + (f1 - _view.XMin) / _view.XSpan * plot.Width;
                if (right <= left) continue;
                double level = _column.LevelAt(row);
                if (double.IsNaN(level)) dc.DrawRectangle(Gap, null, new Rect(left, plot.Top, right - left, plot.Height));
                else
                {
                    double fraction = Math.Max(0, Math.Min(1, (level - _view.YMin) / _view.YSpan));
                    double height = fraction * plot.Height;
                    if (height > 0) dc.DrawRectangle(Bar, null, new Rect(left, plot.Bottom - height, right - left, height));
                }
            }
            dc.Pop(); DrawAxes(dc, plot);
        }
        private void DrawAxes(DrawingContext dc, Rect plot)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var frequency = NativeFrequencyTicks.Create(_view.XMin, _view.XMax);
            var first = Label(frequency.LabelAt(0), dpi); var last = Label(frequency.LabelAt(frequency.Count - 1), dpi);
            if (first.Width + last.Width + 4 <= plot.Width)
            {
                dc.DrawText(first, new Point(plot.Left, plot.Bottom + 6));
                dc.DrawText(last, new Point(plot.Right - last.Width, plot.Bottom + 6));
            }
            var levels = NativeAxisTicks.Create(_view.YMin, _view.YMax);
            var low = Label(levels.LabelAt(0) + " dB", dpi); var high = Label(levels.LabelAt(levels.Count - 1) + " dB", dpi);
            double available = ActualWidth - plot.Right - 6;
            if (low.Width <= available && high.Width <= available && low.Height + high.Height + 2 <= plot.Height)
            {
                dc.DrawText(low, new Point(plot.Right + 6, plot.Bottom - low.Height));
                dc.DrawText(high, new Point(plot.Right + 6, plot.Top));
            }
        }
        private static FormattedText Label(string text, double dpi)
        { return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface, 10, Text, dpi); }
        private void StartGesture(MouseButtonEventArgs e, bool zoom)
        {
            Rect plot = Plot(); Point pos = e.GetPosition(this);
            if (_column == null || _pressed || plot.IsEmpty || !plot.Contains(pos)) return;
            if (!zoom && e.ClickCount == 2) { FitView(); e.Handled = true; return; }
            if (!CaptureMouse()) return;
            unchecked { _gestureGeneration++; }
            _pressed = true; _zoomDrag = zoom; _dragging = false;
            _pressX = _lastGestureX = pos.X; _pressY = _lastGestureY = pos.Y;
            _pressPlot = plot; _pressView = _view; e.Handled = true;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); StartGesture(e, false); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { base.OnMouseRightButtonDown(e); StartGesture(e, true); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_pressed) return;
            if ((_zoomDrag ? e.RightButton : e.LeftButton) != MouseButtonState.Pressed) { CancelGesture(); return; }
            ulong generation = _gestureGeneration;
            Point p = e.GetPosition(this);
            if (ApplyGesturePosition(p))
            {
                // A notification can replace or restart the capture.
                if (_pressed && generation == _gestureGeneration) { _lastGestureX = p.X; _lastGestureY = p.Y; }
                e.Handled = true;
            }
        }

        // Always calculate from the press view. The final MouseMove may be
        // coalesced, so the same calculation is also used on button release.
        private bool ApplyGesturePosition(Point p)
        {
            double dx = p.X - _pressX, dy = p.Y - _pressY;
            if (!NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy)) return false;
            if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _dragging = true;
            if (!_dragging) return false;
            NativeViewport next; bool ok;
            if (_zoomDrag)
            {
                double ax = (_pressX - _pressPlot.Left) / _pressPlot.Width;
                double ay = (_pressPlot.Bottom - _pressY) / _pressPlot.Height;
                double fx = Math.Exp(Math.Max(-20, Math.Min(20, -dx / 240.0)));
                double fy = Math.Exp(Math.Max(-20, Math.Min(20, dy / 240.0)));
                ok = NativeGestureMath.TryZoom(_pressView, _fit, ax, ay, fx, fy, out next);
            }
            else ok = NativeGestureMath.TryPan(_pressView, _fit, -dx / _pressPlot.Width * _pressView.XSpan,
                dy / _pressPlot.Height * _pressView.YSpan, out next);
            if (ok) { _view = next; Publish(); }
            return true;
        }
        private void FinishGesture(MouseButtonEventArgs e, bool zoom)
        {
            if (!_pressed || _zoomDrag != zoom) return;
            ulong generation = _gestureGeneration;
            Point p = e.GetPosition(this);
            if (p.X != _lastGestureX || p.Y != _lastGestureY)
            {
                ApplyGesturePosition(p);
                if (!_pressed || generation != _gestureGeneration) { e.Handled = true; return; }
            }
            CancelGesture(); e.Handled = true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); FinishGesture(e, false); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { base.OnMouseRightButtonUp(e); FinishGesture(e, true); }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_pressed) { unchecked { _gestureGeneration++; } _pressed = _dragging = false; }
            base.OnLostMouseCapture(e);
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo e) { base.OnRenderSizeChanged(e); CancelGesture(); }
        private void CancelGesture()
        {
            unchecked { _gestureGeneration++; }
            _pressed = _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        private static Brush BrushOf(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
        private static Pen PenOf(byte r, byte g, byte b)
        { var pen = new Pen(BrushOf(r, g, b), 1.0); pen.Freeze(); return pen; }
    }
}
