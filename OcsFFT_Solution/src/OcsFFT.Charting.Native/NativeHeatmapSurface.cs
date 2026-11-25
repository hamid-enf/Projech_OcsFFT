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
        private double _pressX, _pressY, _lastGestureX, _lastGestureY;
        private ulong _gestureGeneration;
        private int _selectedRow = -1, _selectedColumn = -1, _palette;
        private double _floor = -110, _ceiling = 0;
        // R740: axis titles + the navigation gate (see the members below).
        private string _xTitle, _yTitle;
        private bool _interactive = true;
        // R740: Plain ticks print the round-trip number with NO unit
        // suffix -- for axes whose numbers are indices, not quantities.
        private bool _plainX, _plainY;
        private static readonly Brush Back = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Gap = BrushOf(0x43, 0x25, 0x31);
        private static readonly Brush Text = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C);
        private static readonly Pen Selected = PenOf(0xFF, 0xE4, 0x87);
        private static readonly string[] PaletteNames = { "COOL", "WARM", "ENF LAB", "MAGMA LAB", "VIRIDIS LAB", "GRAY" };
        // Compact Lab approximations of the product's named stops, sampled
        // into 16 frozen brushes. They are not exact product colormap parity.
        private static readonly Brush[][] Palettes = {
            BuildPalette(false), BuildPalette(true),
            BuildStops(new double[,] { { 0, 19, 19, 38 }, { .2, 27, 58, 107 }, { .45, 31, 122, 140 },
                { .7, 63, 163, 77 }, { .85, 232, 197, 22 }, { 1, 255, 122, 0 } }),
            BuildStops(new double[,] { { 0, 0, 0, 4 }, { .25, 59, 15, 112 }, { .5, 140, 41, 129 },
                { .7, 222, 73, 104 }, { .85, 254, 159, 109 }, { 1, 252, 253, 191 } }),
            BuildStops(new double[,] { { 0, 68, 1, 84 }, { .25, 59, 82, 139 }, { .5, 33, 145, 140 },
                { .75, 94, 201, 98 }, { 1, 253, 231, 37 } }),
            BuildStops(new double[,] { { 0, 11, 11, 11 }, { 1, 242, 242, 242 } })
        };
        private static readonly Typeface Typeface = new Typeface("Segoe UI");

        public event EventHandler ViewChanged;
        public NativeHeatmap Data { get { return _data; } }
        public NativeViewport Viewport { get { return _view; } }
        public int SelectedRow { get { return _selectedRow; } }
        public int SelectedColumn { get { return _selectedColumn; } }
        public string PaletteName { get { return PaletteNames[_palette]; } }
        public double Floor { get { return _floor; } }
        public double Ceiling { get { return _ceiling; } }

        // ---- R740: three members the heatmap façade needed and this
        // surface did not have. Each was found by writing the adapter
        // against the engine rather than by reading it.

        /// <summary>R740: what the axes MEAN. The surface already drew the
        /// endpoint ticks; a heatmap with unlabelled axes is a picture of
        /// numbers, which is what an eye diagram cannot ship.</summary>
        public void SetAxisTitles(string xTitle, string yTitle)
        {
            _xTitle = xTitle ?? "";
            _yTitle = yTitle ?? "";
            InvalidateVisual();
        }
        /// <summary>R740: print bare numbers on an axis whose values are not
        /// a physical quantity (a scale index, a bin number). Default false
        /// keeps the engineering suffixes the spectrogram expects.</summary>
        public void SetPlainTicks(bool plainX, bool plainY)
        {
            _plainX = plainX;
            _plainY = plainY;
            InvalidateVisual();
        }

        public string XAxisTitle { get { return _xTitle ?? ""; } }
        public string YAxisTitle { get { return _yTitle ?? ""; } }

        /// <summary>R740: gesture gate. The element wires left/right drag and
        /// the wheel unconditionally, so a host that wants a display-only
        /// heatmap had no way to say so. When false the handlers return
        /// without capturing or publishing.</summary>
        public bool InteractiveNavigation
        {
            get { return _interactive; }
            set
            {
                _interactive = value;
                if (!value && _pressed) CancelGesture();
            }
        }

        /// <summary>R740: set the visible window directly. The surface could
        /// already pan and zoom by gesture and refit to the data's own
        /// bounds, but could not be TOLD a window — so a saved view could
        /// not be restored and a host's headroom padding could not be
        /// applied. Validation goes through NativeViewport, the same
        /// non-degenerate/finite law every other path uses.</summary>
        public bool SetViewport(double xMin, double xMax, double yMin, double yMax)
        {
            NativeViewport next;
            if (!NativeViewport.TryCreate(xMin, xMax, yMin, yMax, out next)) return false;
            _view = next;
            Publish();
            return true;
        }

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
        public bool CanFitSelection
        {
            get { NativeViewport next; return _data != null && _data.TryCellFit(_selectedRow, _selectedColumn, out next); }
        }
        /// <summary>Fit the selected supplied cell, including UNKNOWN cells,
        /// without altering the data, selected identity or current page.</summary>
        public bool FitSelection()
        {
            NativeViewport next;
            if (_data == null || !_data.TryCellFit(_selectedRow, _selectedColumn, out next)) return false;
            CancelGesture(); _view = next; Publish(); return true;
        }
        /// <summary>Move one adjacent row OR column within the current page.
        /// Unknown cells remain selectable; never wrap, skip or move the viewport.</summary>
        public bool CanMoveSelection(int rowDelta, int columnDelta)
        {
            bool cardinal = (rowDelta == 0 && (columnDelta == -1 || columnDelta == 1))
                || (columnDelta == 0 && (rowDelta == -1 || rowDelta == 1));
            if (!cardinal || _data == null || _selectedRow < 0 || _selectedColumn < 0) return false;
            int row = _selectedRow + rowDelta, column = _selectedColumn + columnDelta;
            return row >= 0 && row < _data.Rows && column >= 0 && column < _data.Columns;
        }
        public bool MoveSelection(int rowDelta, int columnDelta)
        {
            if (!CanMoveSelection(rowDelta, columnDelta)) return false;
            CancelGesture(); _selectedRow += rowDelta; _selectedColumn += columnDelta; Publish(); return true;
        }
        /// <summary>Changes color mapping only; cell values and selection remain untouched.</summary>
        public bool TrySetRange(double floor, double ceiling)
        {
            if (!NativeHeatmap.IsValidLevelRange(floor, ceiling)) return false;
            if (_floor == floor && _ceiling == ceiling) return true;
            _floor = floor; _ceiling = ceiling; Publish(); return true;
        }
        public void CyclePalette() { _palette = (_palette + 1) % Palettes.Length; Publish(); }
        public void CycleRange()
        {
            if (_floor == -110 && _ceiling == 0) { _floor = -90; _ceiling = -20; }
            else { _floor = -110; _ceiling = 0; }
            Publish();
        }
        private void Publish()
        {
            InvalidateVisual(); EventHandler handler = ViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
        // R740: the left gutter is 14 px normally and 28 when a rotated Y
        // title is present. Widening it only when needed keeps the plot as
        // large as possible for the common case, and still gives the title
        // its own column instead of drawing it over the data.
        private const double LeftGutterPlain = 14, LeftGutterTitled = 28;
        private Rect Plot()
        {
            double left = string.IsNullOrEmpty(_yTitle) ? LeftGutterPlain : LeftGutterTitled;
            double width = ActualWidth - left - 90, height = ActualHeight - 42;
            return width <= 0 || height <= 0 ? Rect.Empty : new Rect(left, 10, width, height);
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
                NativeHeatmapCellProjection cell;
                if (NativeHeatmapCellProjection.TryCreate(_data, _selectedRow, _selectedColumn, _view, out cell))
                {
                    double left = plot.Left + cell.X0 * plot.Width, right = plot.Left + cell.X1 * plot.Width;
                    double bottom = plot.Bottom - cell.Y0 * plot.Height, top = plot.Bottom - cell.Y1 * plot.Height;
                    if (cell.HasTimeStart) dc.DrawLine(Selected, new Point(left, top), new Point(left, bottom));
                    if (cell.HasTimeEnd) dc.DrawLine(Selected, new Point(right, top), new Point(right, bottom));
                    if (cell.HasFrequencyStart) dc.DrawLine(Selected, new Point(left, bottom), new Point(right, bottom));
                    if (cell.HasFrequencyEnd) dc.DrawLine(Selected, new Point(left, top), new Point(right, top));
                }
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
            DrawAxisTitles(dc, plot);
        }
        private Brush PaletteBrush(double value)
        {
            double fraction = Math.Max(0.0, Math.Min(1.0, (value - _floor) / (_ceiling - _floor)));
            return Palettes[_palette][(int)(fraction * (Palettes[_palette].Length - 1))];
        }
        /// <summary>R740: axis titles, drawn only where there is room for
        /// them. The plot reserves 104 px on the right and 42 px below for
        /// ticks, so a title is centred in that gutter and simply omitted
        /// when the element is too small to carry it — never clipped, never
        /// overlapping the tick labels.</summary>
        private void DrawAxisTitles(DrawingContext dc, Rect plot)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (!string.IsNullOrEmpty(_xTitle))
            {
                FormattedText t = Label(_xTitle, dpi);
                if (t.Width + 8 <= plot.Width && ActualHeight - (plot.Bottom) >= 26)
                    dc.DrawText(t, new Point(plot.Left + (plot.Width - t.Width) / 2.0,
                                             plot.Bottom + 22));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                FormattedText t = Label(_yTitle, dpi);
                if (t.Height + 8 <= plot.Height && plot.Left >= 4)
                {
                    double cx = 4 + t.Height / 2.0;
                    double cy = plot.Top + plot.Height / 2.0;
                    dc.PushTransform(new RotateTransform(-90, cx, cy));
                    dc.DrawText(t, new Point(cx - t.Width / 2.0, cy - t.Height / 2.0));
                    dc.Pop();
                }
            }
        }

        /// <summary>R740: pick the tick formatter from the axis TITLE.
        /// The surface's labels were hardwired to seconds and hertz, which is
        /// right for its original spectrogram use and wrong for an eye
        /// diagram whose rows are VOLTS — it would have printed "-0.4 Hz"
        /// down a voltage axis. A unit in the title now decides the
        /// formatter: Hz keeps the engineering frequency labels, anything
        /// ending in "(V)" gets plain SI numbers, and an untitled axis keeps
        /// the old default so existing users are untouched.</summary>
        private FormattedText[] XTickLabels(double min, double max, double dpi)
        {
            if (_plainX)
            {
                var p = NativeAxisTicks.Create(min, max);
                return new[] { Label(p.LabelAt(0), dpi), Label(p.LabelAt(p.Count - 1), dpi) };
            }
            string unit = UnitOf(_xTitle, "s");
            if (unit == "Hz")
            {
                var f = NativeFrequencyTicks.Create(min, max);
                return new[] { Label(f.LabelAt(0), dpi), Label(f.LabelAt(f.Count - 1), dpi) };
            }
            if (unit == "s")
            {
                // Time keeps the engineering prefixes. The eye's axis spans a
                // unit interval at 10 Gb/s -- 1e-10 s -- and a plain fixed
                // format would print "0.0000000001" in a 40 px gutter.
                var tt = NativeTimeTicks.Create(min, max);
                return new[] { Label(tt.LabelAt(0), dpi), Label(tt.LabelAt(tt.Count - 1), dpi) };
            }
            var t = NativeAxisTicks.Create(min, max);
            return new[] { Label(t.LabelAt(0) + Suffix(unit), dpi),
                           Label(t.LabelAt(t.Count - 1) + Suffix(unit), dpi) };
        }
        private FormattedText[] YTickLabels(double min, double max, double dpi)
        {
            if (_plainY)
            {
                var p = NativeAxisTicks.Create(min, max);
                return new[] { Label(p.LabelAt(0), dpi), Label(p.LabelAt(p.Count - 1), dpi) };
            }
            string unit = UnitOf(_yTitle, "Hz");
            if (unit == "Hz")
            {
                var f = NativeFrequencyTicks.Create(min, max);
                return new[] { Label(f.LabelAt(0), dpi), Label(f.LabelAt(f.Count - 1), dpi) };
            }
            var t = NativeAxisTicks.Create(min, max);
            return new[] { Label(t.LabelAt(0) + Suffix(unit), dpi),
                           Label(t.LabelAt(t.Count - 1) + Suffix(unit), dpi) };
        }
        /// <summary>The unit inside a title's trailing parentheses, or the
        /// caller's default when the title has none.</summary>
        private static string UnitOf(string title, string fallback)
        {
            if (string.IsNullOrEmpty(title)) return fallback;
            int open = title.LastIndexOf('('), close = title.LastIndexOf(')');
            if (open < 0 || close <= open) return fallback;
            string unit = title.Substring(open + 1, close - open - 1).Trim();
            return unit.Length == 0 ? fallback : unit;
        }
        private static string Suffix(string unit)
        {
            // The title already carries the unit; the tick number stays clean
            // unless the unit is one a reader expects beside the number.
            return unit == "V" || unit == "s" || unit == "UI" ? "" : " " + unit;
        }

        private void DrawAxes(DrawingContext dc, Rect plot)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            // R740: the endpoint labels now follow the axis TITLE, so a
            // voltage axis reads in volts and a phase axis in seconds
            // instead of the hardwired Hz/s of the spectrogram.
            FormattedText[] xl = XTickLabels(_view.XMin, _view.XMax, dpi);
            // Both endpoints or neither: narrow plots must not overlap labels.
            var timeFirst = xl[0];
            var timeLast = xl[1];
            if (timeFirst.Width + timeLast.Width + 4 <= plot.Width)
            {
                dc.DrawText(timeFirst, new Point(plot.Left, plot.Bottom + 6));
                dc.DrawText(timeLast, new Point(plot.Right - timeLast.Width, plot.Bottom + 6));
            }
            FormattedText[] yl = YTickLabels(_view.YMin, _view.YMax, dpi);
            var frequencyFirst = yl[0];
            var frequencyLast = yl[1];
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
            if (!_interactive) return;
            Rect plot = Plot(); Point pos = e.GetPosition(this);
            if (_data == null || _pressed || plot.IsEmpty || !plot.Contains(pos)) return;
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
            Rect plot = _pressPlot; NativeViewport pressed = _pressView, released = _view;
            NativeHeatmap data = _data;
            bool pick = !zoom && !_dragging && plot.Contains(p)
                && Math.Abs(p.X - _pressX) <= 3 && Math.Abs(p.Y - _pressY) <= 3;
            ulong completed = unchecked(generation + 1UL);
            CancelGesture();
            // A routed lost-capture callback may change the data/view or start
            // a new gesture. Do not apply a stale click to that new context.
            if (completed != _gestureGeneration || !ReferenceEquals(data, _data)
                || released.XMin != _view.XMin || released.XMax != _view.XMax
                || released.YMin != _view.YMin || released.YMax != _view.YMax)
            { e.Handled = true; return; }
            if (pick)
            {
                double time = pressed.XMin + (p.X - plot.Left) / plot.Width * pressed.XSpan;
                double frequency = pressed.YMin + (plot.Bottom - p.Y) / plot.Height * pressed.YSpan;
                int row, col;
                if (data.TryFindCell(time, frequency, out row, out col)) { _selectedRow = row; _selectedColumn = col; }
                else { _selectedRow = _selectedColumn = -1; }
                Publish();
            }
            e.Handled = true;
        }
        // R740: WHEEL ZOOM, the one navigation gesture this surface was
        // missing. Left-drag pans and right-drag zooms (both since R59),
        // and a double-click fits -- but the mouse wheel, which every other
        // native surface in this repo already honours (NativeLinePlot,
        // NativeChartSurface), did nothing here. The work is entirely in
        // NativeGestureMath.TryZoom, which the right-drag path already
        // calls; this only supplies the anchor and the factor.
        //
        // ANCHOR IS THE POINTER, NOT THE CENTRE. Zooming about the plot
        // centre is the cheaper implementation and the wrong one: the cell
        // under the cursor slides away as you scroll, so the user cannot
        // zoom into a particular transition in an eye diagram -- which is
        // the entire reason to scroll there. The fraction is clamped to
        // the plot so a wheel event over an axis margin cannot manufacture
        // an anchor outside the data.
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Handled || !_interactive || _data == null || _pressed) return;
            Rect plot = Plot();
            if (plot.IsEmpty || plot.Width <= 0 || plot.Height <= 0) return;
            Point p = e.GetPosition(this);
            if (!plot.Contains(p)) return;
            double ax = (p.X - plot.Left) / plot.Width;
            double ay = (plot.Bottom - p.Y) / plot.Height;
            if (!NativeTrace.IsFinite(ax) || !NativeTrace.IsFinite(ay)) return;
            ax = Math.Max(0.0, Math.Min(1.0, ax));
            ay = Math.Max(0.0, Math.Min(1.0, ay));

            // One notch is a fixed ratio, not a per-pixel guess: 0.8 in and
            // 1.25 out are exact inverses, so a scroll up and back down
            // returns to the same view (barring the viewport's own clamps).
            double factor = e.Delta > 0 ? 0.8 : 1.25;
            // Shift = X only, Ctrl = Y only — the same convention
            // NativeLinePlot uses, so a user who learned one surface does
            // not have to relearn the other.
            bool zoomX = (Keyboard.Modifiers & ModifierKeys.Control) == 0;
            bool zoomY = (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
            if (!zoomX) factor = 1.0;
            double fx = zoomX ? factor : 1.0;
            double fy = zoomY ? factor : 1.0;
            if (!zoomX && !zoomY) return;

            NativeViewport next;
            if (NativeGestureMath.TryZoom(_view, _fit, ax, ay, fx, fy, out next))
            {
                _view = next;
                Publish();
                e.Handled = true;
            }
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
        private static Brush[] BuildStops(double[,] stops)
        {
            var brushes = new Brush[16]; int last = stops.GetLength(0) - 1;
            for (int i = 0; i < brushes.Length; i++)
            {
                double t = i / 15.0; int left = 0;
                while (left + 1 < last && t > stops[left + 1, 0]) left++;
                double fraction = (t - stops[left, 0]) / (stops[left + 1, 0] - stops[left, 0]);
                byte r = (byte)Math.Round(stops[left, 1] + fraction * (stops[left + 1, 1] - stops[left, 1]));
                byte g = (byte)Math.Round(stops[left, 2] + fraction * (stops[left + 1, 2] - stops[left, 2]));
                byte b = (byte)Math.Round(stops[left, 3] + fraction * (stops[left + 1, 3] - stops[left, 3]));
                brushes[i] = BrushOf(r, g, b);
            }
            return brushes;
        }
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
