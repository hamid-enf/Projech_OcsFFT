// Independent time-frequency cell renderer for a synthetic Lab fixture.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeHeatmapSurface : FrameworkElement
    {
        private NativeHeatmap _data;
        private NativeViewport _view, _fit, _pressView;
        private Rect _pressPlot;
        private bool _pressed, _zoomDrag, _dragging;
        private double _pressX, _pressY;
        private int _selectedRow = -1, _selectedColumn = -1, _palette;
        private double _floor = -110, _ceiling = 0;
        private static readonly Brush Back = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Gap = BrushOf(0x43, 0x25, 0x31);
        private static readonly Brush Text = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C);
        private static readonly Pen Selected = PenOf(0xFF, 0xE4, 0x87);
        private static readonly Brush[][] Palettes = { BuildPalette(false), BuildPalette(true) };
        private static readonly Typeface Typeface = new Typeface("Segoe UI");

        public event EventHandler ViewChanged;
        public NativeHeatmap Data { get { return _data; } }
        public NativeViewport Viewport { get { return _view; } }
        public int SelectedRow { get { return _selectedRow; } }
        public int SelectedColumn { get { return _selectedColumn; } }
        public string PaletteName { get { return _palette == 0 ? "COOL" : "WARM"; } }
        public double Floor { get { return _floor; } }
        public double Ceiling { get { return _ceiling; } }

        public void SetData(NativeHeatmap data)
        {
            if (data == null) throw new ArgumentNullException("data");
            CancelGesture();
            _data = data; _fit = data.Fit; _view = _fit;
            _selectedRow = _selectedColumn = -1;
            Publish();
        }
        public void FitView()
        {
            if (_data == null) return;
            CancelGesture(); _view = _fit; Publish();
        }
        public void CyclePalette() { _palette = (_palette + 1) % Palettes.Length; Publish(); }
        public void CycleRange()
        {
            if (_floor == -110) { _floor = -90; _ceiling = -20; }
            else { _floor = -110; _ceiling = 0; }
            Publish();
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
            if (_data == null || plot.IsEmpty) return;
            dc.DrawRectangle(PlotBack, Border, plot);
            dc.PushClip(new RectangleGeometry(plot));
            for (int row = 0; row < _data.Rows; row++)
            {
                double f0 = Math.Max(_view.YMin, _data.FrequencyEdge(row));
                double f1 = Math.Min(_view.YMax, _data.FrequencyEdge(row + 1));
                if (f1 <= f0) continue;
                double top = plot.Bottom - (f1 - _view.YMin) / _view.YSpan * plot.Height;
                double bottom = plot.Bottom - (f0 - _view.YMin) / _view.YSpan * plot.Height;
                for (int col = 0; col < _data.Columns; col++)
                {
                    double t0 = Math.Max(_view.XMin, _data.TimeEdge(col));
                    double t1 = Math.Min(_view.XMax, _data.TimeEdge(col + 1));
                    if (t1 <= t0) continue;
                    double left = plot.Left + (t0 - _view.XMin) / _view.XSpan * plot.Width;
                    double right = plot.Left + (t1 - _view.XMin) / _view.XSpan * plot.Width;
                    double value = _data.LevelAt(row, col);
                    Brush brush = double.IsNaN(value) ? Gap : PaletteBrush(value);
                    dc.DrawRectangle(brush, null, new Rect(left, top, right - left, bottom - top));
                }
            }
            if (_selectedRow >= 0 && _selectedColumn >= 0)
            {
                double t = (_data.TimeEdge(_selectedColumn) + _data.TimeEdge(_selectedColumn + 1)) * 0.5;
                double f = (_data.FrequencyEdge(_selectedRow) + _data.FrequencyEdge(_selectedRow + 1)) * 0.5;
                if (t >= _view.XMin && t <= _view.XMax && f >= _view.YMin && f <= _view.YMax)
                {
                    double x = plot.Left + (t - _view.XMin) / _view.XSpan * plot.Width;
                    double y = plot.Bottom - (f - _view.YMin) / _view.YSpan * plot.Height;
                    dc.DrawEllipse(null, Selected, new Point(x, y), 4, 4);
                }
            }
            dc.Pop();
            DrawAxes(dc, plot);
        }
        private Brush PaletteBrush(double value)
        {
            double fraction = Math.Max(0.0, Math.Min(1.0, (value - _floor) / (_ceiling - _floor)));
            return Palettes[_palette][(int)(fraction * (Palettes[_palette].Length - 1))];
        }
        private void DrawAxes(DrawingContext dc, Rect plot)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var time = NativeTimeTicks.Create(_view.XMin, _view.XMax);
            // Both endpoints or neither: narrow plots must not overlap labels.
            var timeFirst = Label(time.LabelAt(0), dpi);
            var timeLast = Label(time.LabelAt(time.Count - 1), dpi);
            if (timeFirst.Width + timeLast.Width + 4 <= plot.Width)
            {
                dc.DrawText(timeFirst, new Point(plot.Left, plot.Bottom + 6));
                dc.DrawText(timeLast, new Point(plot.Right - timeLast.Width, plot.Bottom + 6));
            }
            var frequency = NativeFrequencyTicks.Create(_view.YMin, _view.YMax);
            var frequencyFirst = Label(frequency.LabelAt(0), dpi);
            var frequencyLast = Label(frequency.LabelAt(frequency.Count - 1), dpi);
            double available = ActualWidth - plot.Right - 6;
            if (frequencyFirst.Width <= available && frequencyLast.Width <= available
                && frequencyFirst.Height + frequencyLast.Height + 2 <= plot.Height)
            {
                dc.DrawText(frequencyFirst, new Point(plot.Right + 6, plot.Bottom - frequencyFirst.Height));
                dc.DrawText(frequencyLast, new Point(plot.Right + 6, plot.Top));
            }
        }
        private static FormattedText Label(string text, double dpi)
        { return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface, 10, Text, dpi); }

        private void StartGesture(MouseButtonEventArgs e, bool zoom)
        {
            Rect plot = Plot(); Point pos = e.GetPosition(this);
            if (_data == null || _pressed || plot.IsEmpty || !plot.Contains(pos)) return;
            if (!zoom && e.ClickCount == 2) { FitView(); e.Handled = true; return; }
            if (!CaptureMouse()) return;
            _pressed = true; _zoomDrag = zoom; _dragging = false;
            _pressX = pos.X; _pressY = pos.Y; _pressPlot = plot; _pressView = _view; e.Handled = true;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); StartGesture(e, false); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { base.OnMouseRightButtonDown(e); StartGesture(e, true); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_pressed) return;
            if ((_zoomDrag ? e.RightButton : e.LeftButton) != MouseButtonState.Pressed) { CancelGesture(); return; }
            Point p = e.GetPosition(this); double dx = p.X - _pressX, dy = p.Y - _pressY;
            if (!NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy)) return;
            if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _dragging = true;
            if (!_dragging) return;
            NativeViewport next; bool ok;
            if (_zoomDrag)
            {
                double ax = (_pressX - _pressPlot.Left) / _pressPlot.Width;
                double ay = (_pressPlot.Bottom - _pressY) / _pressPlot.Height;
                double fx = Math.Exp(Math.Max(-20, Math.Min(20, -dx / 240.0)));
                double fy = Math.Exp(Math.Max(-20, Math.Min(20, dy / 240.0)));
                ok = NativeGestureMath.TryZoom(_pressView, _fit, ax, ay, fx, fy, out next);
            }
            else
                ok = NativeGestureMath.TryPan(_pressView, _fit, -dx / _pressPlot.Width * _pressView.XSpan,
                    dy / _pressPlot.Height * _pressView.YSpan, out next);
            if (ok) { _view = next; Publish(); }
            e.Handled = true;
        }
        private void FinishGesture(MouseButtonEventArgs e, bool zoom)
        {
            if (!_pressed || _zoomDrag != zoom) return;
            Point p = e.GetPosition(this);
            if (!zoom && !_dragging && _pressPlot.Contains(p) && Math.Abs(p.X - _pressX) <= 3 && Math.Abs(p.Y - _pressY) <= 3)
            {
                double time = _pressView.XMin + (p.X - _pressPlot.Left) / _pressPlot.Width * _pressView.XSpan;
                double frequency = _pressView.YMin + (_pressPlot.Bottom - p.Y) / _pressPlot.Height * _pressView.YSpan;
                int row, col;
                if (_data.TryFindCell(time, frequency, out row, out col)) { _selectedRow = row; _selectedColumn = col; }
                else { _selectedRow = _selectedColumn = -1; }
                Publish();
            }
            CancelGesture(); e.Handled = true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); FinishGesture(e, false); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { base.OnMouseRightButtonUp(e); FinishGesture(e, true); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { _pressed = _dragging = false; base.OnLostMouseCapture(e); }
        protected override void OnRenderSizeChanged(SizeChangedInfo e) { base.OnRenderSizeChanged(e); CancelGesture(); }
        private void CancelGesture()
        {
            _pressed = _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        private static Brush BrushOf(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
        private static Pen PenOf(byte r, byte g, byte b)
        { var pen = new Pen(BrushOf(r, g, b), 1.0); pen.Freeze(); return pen; }
        private static Brush[] BuildPalette(bool warm)
        {
            var brushes = new Brush[16];
            for (int i = 0; i < brushes.Length; i++)
            {
                double t = i / 15.0;
                brushes[i] = warm ? BrushOf((byte)(15 + 240 * t), (byte)(20 + 170 * t), (byte)(45 - 20 * t))
                    : BrushOf((byte)(10 + 120 * t * t), (byte)(28 + 190 * t), (byte)(60 + 190 * t));
            }
            return brushes;
        }
    }
}
