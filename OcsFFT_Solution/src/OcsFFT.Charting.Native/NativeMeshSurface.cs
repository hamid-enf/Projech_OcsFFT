// Independent CPU wireframe & shaded surface for a bounded synthetic Chart Lab mesh.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeMeshSurface : FrameworkElement
    {
        private NativeHeightMesh _mesh;
        private NativeMeshProjection _geometry;
        private NativeMeshView _view = NativeMeshView.Initial, _pressView;
        private bool _rotateDrag, _pressed, _zoomDrag, _dragging;
        private bool _spectrumColors = true, _showAxes = true, _showVertices, _shadedSurface;
        private NativeMeshDirections _directions = NativeMeshDirections.Both;
        private double _scaleMin = -1.0, _scaleMax = 1.0;
        private string _scaleUnit = "norm";
        private int _selectedRow = -1, _selectedColumn = -1;
        private string _pickMessage = "";
        private Rect _pressPlot;
        private double _pressX, _pressY, _lastGestureX, _lastGestureY;
        private ulong _gestureGeneration;
        private static readonly Brush Background = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBackground = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush LightBackground = BrushOf(0xF3, 0xF5, 0xF8);
        private static readonly Brush LightPlotBackground = BrushOf(0xFA, 0xFC, 0xFF);
        private static readonly Brush VertexBrush = BrushOf(0xBF, 0xEE, 0xF4);
        private static readonly Brush Text = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Brush LightText = BrushOf(0x1E, 0x26, 0x33);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C);
        private static readonly Pen RowPen = PenOf(0x57, 0xD5, 0xEC);
        private static readonly Pen ColumnPen = PenOf(0x49, 0x8B, 0xC0);
        private static readonly Pen ShadedEdgePen = new Pen(BrushOf(0x14, 0x1C, 0x26), 0.4);
        private static readonly Pen SelectedVertexPen = PenOf(0xFF, 0xD8, 0x71);
        private static readonly Pen[] SpectrumPens = BuildSpectrumPens();
        private static readonly Brush AxisBackdrop = BrushOf(0x18, 0x22, 0x30);
        private static readonly Pen AxisX = PenOf(0xFF, 0x89, 0x65);
        private static readonly Pen AxisY = PenOf(0x67, 0xE7, 0xDB);
        private static readonly Pen AxisZ = PenOf(0xD9, 0x9B, 0xFF);
        private static readonly Typeface Typeface = new Typeface("Segoe UI");

        public event EventHandler ViewChanged;
        public double YawDegrees { get { return _view.Yaw; } }
        public double PitchDegrees { get { return _view.Pitch; } }
        public NativeMeshView View { get { return _view; } }
        public bool RotateOnLeftDrag { get { return _rotateDrag; } }
        public int SegmentCount { get { return _geometry == null ? 0 : _geometry.Count; } }
        /// <summary>Finite source vertices before viewport clipping, not a count of visible dots.</summary>
        public int FiniteVertexCount { get { return _geometry == null ? 0 : _geometry.VertexCount; } }
        public bool VerticesVisible { get { return _showVertices; } }
        public bool ShadedSurface { get { return _shadedSurface; } }
        public void SetShadedSurface(bool shaded) { _shadedSurface = shaded; Publish(); }
        public void ToggleShadedSurface() { _shadedSurface = !_shadedSurface; Publish(); }
        public string PickMessage { get { return _pickMessage; } }
        public bool TryGetSelectedVertex(out NativeMeshVertex vertex)
        {
            vertex = default(NativeMeshVertex);
            if (_geometry == null || _selectedRow < 0 || _selectedColumn < 0) return false;
            for (int i = 0; i < _geometry.VertexCount; i++)
            {
                NativeMeshVertex candidate = _geometry.VertexAt(i);
                if (candidate.Row == _selectedRow && candidate.Column == _selectedColumn) { vertex = candidate; return true; }
            }
            return false;
        }
        public bool SelectedVertexVisible
        {
            get
            {
                NativeMeshVertex vertex; Rect plot = Plot();
                return _showVertices && !plot.IsEmpty && TryGetSelectedVertex(out vertex)
                    && IsUnobscured(VertexPoint(vertex, plot), plot);
            }
        }
        /// <summary>Neighbor navigation is available for original selected
        /// vertices while points are shown. UNKNOWN is an actionable target
        /// so it can be reported; it is never promoted to a selected vertex.</summary>
        public bool CanMoveSelectedVertex(int rowDelta, int columnDelta)
        {
            int row, column;
            return _mesh != null && _showVertices
                && _mesh.Neighbor(_selectedRow, _selectedColumn, rowDelta, columnDelta, out row, out column) != NativeMeshNeighbor.Invalid;
        }
        public bool MoveSelectedVertex(int rowDelta, int columnDelta)
        {
            if (!CanMoveSelectedVertex(rowDelta, columnDelta)) return false;
            int row, column;
            NativeMeshNeighbor neighbor = _mesh.Neighbor(_selectedRow, _selectedColumn, rowDelta, columnDelta, out row, out column);
            CancelGesture();
            if (neighbor == NativeMeshNeighbor.Unknown)
            {
                _pickMessage = "Adjacent r" + row.ToString(CultureInfo.InvariantCulture) + " c"
                    + column.ToString(CultureInfo.InvariantCulture) + " is UNKNOWN; selection unchanged; no gap skipped.";
                Publish(); return false;
            }
            _selectedRow = row; _selectedColumn = column; _pickMessage = "";
            Publish(); return true;
        }

        public NativeMeshDirections Directions { get { return _directions; } }
        public int FilteredSegmentCount
        {
            get
            {
                if (_geometry == null) return 0;
                return _directions == NativeMeshDirections.XRows ? _geometry.RowCount
                    : _directions == NativeMeshDirections.YColumns ? _geometry.ColumnCount : _geometry.Count;
            }
        }
        public bool SpectrumColors { get { return _spectrumColors; } }
        public bool AxesVisible { get { return _showAxes; } }

        /// <summary>Default mesh heights have only normalized display units.</summary>
        public void SetMesh(NativeHeightMesh mesh) { SetMesh(mesh, -1.0, 1.0, "norm"); }

        /// <summary>Validate the caller-supplied color scale and project before
        /// replacing the mesh. The scale describes display heights only.</summary>
        public void SetMesh(NativeHeightMesh mesh, double minimum, double maximum, string unit)
        {
            if (!NativeTrace.IsBounded(minimum) || !NativeTrace.IsBounded(maximum) || maximum <= minimum
                || maximum - minimum < NativeTrace.MinimumSpan)
                throw new ArgumentException("Color scale must have finite, bounded and increasing endpoints.");
            if (string.IsNullOrWhiteSpace(unit) || unit.Length > 12 || unit != unit.Trim())
                throw new ArgumentException("Color scale unit must be 1..12 trimmed characters.", "unit");
            foreach (char c in unit) if (char.IsControl(c)) throw new ArgumentException("Invalid color scale unit.", "unit");
            NativeMeshView initial = NativeMeshView.Initial;
            NativeMeshProjection geometry = NativeMeshProjection.Build(mesh, initial.Yaw, initial.Pitch);
            CancelGesture(); _mesh = mesh; _geometry = geometry; _view = initial; _rotateDrag = false;
            _scaleMin = minimum; _scaleMax = maximum; _scaleUnit = unit;
            _selectedRow = _selectedColumn = -1; _pickMessage = "";
            Publish();
        }

        public void ToggleSpectrumColors()
        {
            if (_mesh == null) return;
            _spectrumColors = !_spectrumColors; Publish();
        }

        /// <summary>Cycle only the displayed edge directions; preserve mesh,
        /// view, source scale, color mode, axes and all gap boundaries.</summary>
        public void CycleDirections()
        {
            if (_mesh == null) return;
            _directions = _directions == NativeMeshDirections.Both ? NativeMeshDirections.XRows
                : _directions == NativeMeshDirections.XRows ? NativeMeshDirections.YColumns : NativeMeshDirections.Both;
            Publish();
        }

        /// <summary>Display only projected original finite vertices; no
        /// missing cell is filled and source/edge filters remain unchanged.</summary>
        public void ToggleVertices()
        {
            if (_mesh == null) return;
            _showVertices = !_showVertices; Publish();
        }

        public void ToggleAxes()
        {
            if (_mesh == null) return;
            _showAxes = !_showAxes; Publish();
        }

        public void Rotate()
        {
            if (_mesh == null) return;
            double yaw = _view.Yaw + 25.0;
            if (yaw > 180.0) yaw -= 360.0;
            NativeMeshView next;
            if (!NativeMeshView.TryCreate(yaw, _view.Pitch, _view.Zoom, _view.PanX, _view.PanY, out next)) return;
            NativeMeshProjection geometry = NativeMeshProjection.Build(_mesh, next.Yaw, next.Pitch);
            CancelGesture(); _view = next; _geometry = geometry; Publish();
        }

        /// <summary>Reproject the existing mesh with a named camera direction
        /// while preserving pan, zoom, visual options and source data.</summary>
        public bool ApplyPreset(NativeMeshPreset preset)
        {
            if (_mesh == null) return false;
            NativeMeshView next;
            if (!NativeMeshView.TryPreset(_view, preset, out next)) return false;
            NativeMeshProjection geometry = NativeMeshProjection.Build(_mesh, next.Yaw, next.Pitch);
            CancelGesture(); _view = next; _geometry = geometry; Publish();
            return true;
        }

        public void ToggleDragMode()
        {
            if (_mesh == null) return;
            CancelGesture(); _rotateDrag = !_rotateDrag; Publish();
        }

        public void ResetView()
        {
            if (_mesh == null) return;
            NativeMeshView next = NativeMeshView.Initial;
            NativeMeshProjection geometry = NativeMeshProjection.Build(_mesh, next.Yaw, next.Pitch);
            CancelGesture(); _view = next; _geometry = geometry; Publish();
        }

        private void Publish()
        {
            InvalidateVisual();
            EventHandler handler = ViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
        private Rect Plot()
        {
            if (ActualWidth < 50 || ActualHeight < 50) return Rect.Empty;
            // Reserve a right gutter for the colour scale on usable widths.
            double gutter = ActualWidth >= 180 ? 78.0 : 0.0;
            return new Rect(12, 12, ActualWidth - 24 - gutter, ActualHeight - 24);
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

        private struct ShadedQuad
        {
            public double Depth;
            public Point P0, P1, P2, P3;
            public double Height;
            public double Shade;
        }

        private void DrawShadedQuads(DrawingContext dc, double cx, double cy, double scale)
        {
            if (_mesh == null) return;
            int rows = _mesh.Rows, cols = _mesh.Columns;
            double yaw = _view.Yaw * Math.PI / 180.0, pitch = _view.Pitch * Math.PI / 180.0;
            double cyaw = Math.Cos(yaw), syaw = Math.Sin(yaw), sp = Math.Sin(pitch), cp = Math.Cos(pitch);
            var quads = new List<ShadedQuad>((rows - 1) * (cols - 1));
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < cols - 1; c++)
                {
                    double z00 = _mesh.HeightAt(r, c), z01 = _mesh.HeightAt(r, c + 1);
                    double z10 = _mesh.HeightAt(r + 1, c), z11 = _mesh.HeightAt(r + 1, c + 1);
                    if (double.IsNaN(z00) || double.IsNaN(z01) || double.IsNaN(z10) || double.IsNaN(z11)) continue;
                    double x0 = 2.0 * c / (cols - 1) - 1.0, x1 = 2.0 * (c + 1) / (cols - 1) - 1.0;
                    double y0 = 2.0 * r / (rows - 1) - 1.0, y1 = 2.0 * (r + 1) / (rows - 1) - 1.0;
                    double depth = (x0 * syaw + y0 * cyaw) * cp + (z00 + z11) * 0.5 * sp;
                    double slope = (z01 - z00) * 0.35 + (z10 - z00) * 0.35;
                    double shade = Math.Max(0.45, Math.Min(1.15, 0.85 - slope * 0.5 + (z00 + z11) * 0.12));
                    quads.Add(new ShadedQuad
                    {
                        Depth = depth,
                        P0 = new Point(cx + scale * (x0 * cyaw - y0 * syaw), cy + scale * ((x0 * syaw + y0 * cyaw) * sp - z00 * cp)),
                        P1 = new Point(cx + scale * (x1 * cyaw - y0 * syaw), cy + scale * ((x1 * syaw + y0 * cyaw) * sp - z01 * cp)),
                        P2 = new Point(cx + scale * (x1 * cyaw - y1 * syaw), cy + scale * ((x1 * syaw + y1 * cyaw) * sp - z11 * cp)),
                        P3 = new Point(cx + scale * (x0 * cyaw - y1 * syaw), cy + scale * ((x0 * syaw + y1 * cyaw) * sp - z10 * cp)),
                        Height = (z00 + z01 + z10 + z11) * 0.25,
                        Shade = shade
                    });
                }
            }
            quads.Sort(delegate(ShadedQuad a, ShadedQuad b) { return a.Depth.CompareTo(b.Depth); });
            for (int i = 0; i < quads.Count; i++)
            {
                ShadedQuad q = quads[i];
                Color baseCol = ((SolidColorBrush)SpectrumPen(q.Height).Brush).Color;
                byte rr = (byte)Math.Max(0, Math.Min(255, baseCol.R * q.Shade));
                byte gg = (byte)Math.Max(0, Math.Min(255, baseCol.G * q.Shade));
                byte bb = (byte)Math.Max(0, Math.Min(255, baseCol.B * q.Shade));
                var fill = new SolidColorBrush(Color.FromArgb(228, rr, gg, bb));
                fill.Freeze();
                var geo = new StreamGeometry();
                using (StreamGeometryContext sg = geo.Open())
                {
                    sg.BeginFigure(q.P0, true, true);
                    sg.LineTo(q.P1, true, false);
                    sg.LineTo(q.P2, true, false);
                    sg.LineTo(q.P3, true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(fill, null, geo);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            bool light = IsLightThemeActive();
            dc.DrawRectangle(light ? LightBackground : Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect plot = Plot();
            if (_geometry == null || plot.IsEmpty) return;
            dc.DrawRectangle(light ? LightPlotBackground : PlotBackground, Border, plot);
            double cx, cy, scale; MeshTransform(plot, out cx, out cy, out scale);
            dc.PushClip(new RectangleGeometry(plot));
            if (_shadedSurface) DrawShadedQuads(dc, cx, cy, scale);
            for (int i = 0; i < _geometry.Count; i++)
            {
                NativeMeshLine line = _geometry.LineAt(i);
                if ((_directions == NativeMeshDirections.XRows && !line.AlongRows)
                    || (_directions == NativeMeshDirections.YColumns && line.AlongRows)) continue;
                Pen pen = _shadedSurface ? ShadedEdgePen : (_spectrumColors ? SpectrumPen(line.MeanHeight) : (line.AlongRows ? RowPen : ColumnPen));
                dc.DrawLine(pen,
                    new Point(cx + scale * line.X0, cy + scale * line.Y0),
                    new Point(cx + scale * line.X1, cy + scale * line.Y1));
            }
            if (_showVertices)
                for (int i = 0; i < _geometry.VertexCount; i++)
                {
                    NativeMeshVertex vertex = _geometry.VertexAt(i);
                    Brush brush = _spectrumColors ? SpectrumPen(vertex.Height).Brush : VertexBrush;
                    dc.DrawEllipse(brush, null, new Point(cx + scale * vertex.X, cy + scale * vertex.Y), 2, 2);
                }
            NativeMeshVertex selected;
            if (_showVertices && TryGetSelectedVertex(out selected))
            {
                Point at = VertexPoint(selected, plot);
                if (IsUnobscured(at, plot)) dc.DrawEllipse(null, SelectedVertexPen, at, 6, 6);
            }
            dc.Pop();
            if (_showAxes) DrawAxes(dc, plot);
            if (_spectrumColors && ActualWidth >= 180) DrawScale(dc, plot);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var title = new FormattedText(_shadedSurface ? "SHADED 3D SURFACE · X/Y/Z NORMALIZED" : "ORTHOGRAPHIC WIREFRAME · X/Y/Z NORMALIZED", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, 10.0, light ? LightText : Text, dpi);
            if (title.Width < plot.Width) dc.DrawText(title, new Point(plot.Left + 8, plot.Top + 6));
        }

        private void MeshTransform(Rect plot, out double cx, out double cy, out double scale)
        {
            scale = Math.Min(plot.Width, plot.Height) * 0.28 * _view.Zoom;
            cx = plot.Left + plot.Width * (0.5 + _view.PanX);
            cy = plot.Top + plot.Height * (0.52 + _view.PanY);
        }
        private Point VertexPoint(NativeMeshVertex vertex, Rect plot)
        {
            double cx, cy, scale; MeshTransform(plot, out cx, out cy, out scale);
            return new Point(cx + scale * vertex.X, cy + scale * vertex.Y);
        }
        private bool IsUnobscured(Point point, Rect plot)
        {
            if (!plot.Contains(point)) return false;
            if (!_showAxes || plot.Width < 180 || plot.Height < 130) return true;
            return !new Rect(plot.Left + 8, plot.Bottom - 108, 116, 100).Contains(point);
        }
        private void PickVertex(Point point, Rect plot)
        {
            // Reject a 12-DIP halo around the opaque axes inset, so no hidden
            // source vertex can be selected through the inset from its edge.
            if (_showAxes && plot.Width >= 180 && plot.Height >= 130
                && new Rect(plot.Left - 4, plot.Bottom - 120, 140, 124).Contains(point))
            {
                _selectedRow = _selectedColumn = -1; _pickMessage = "Last click was over the axes overlay; click a visible point elsewhere.";
                Publish(); return;
            }
            double cx, cy, scale; MeshTransform(plot, out cx, out cy, out scale);
            int index; NativeMeshHit hit = _geometry.HitVertex(point.X, point.Y, cx, cy, scale,
                plot.Left, plot.Top, plot.Right, plot.Bottom, 12.0, out index);
            if (hit == NativeMeshHit.One)
            {
                NativeMeshVertex vertex = _geometry.VertexAt(index);
                _selectedRow = vertex.Row; _selectedColumn = vertex.Column; _pickMessage = "";
            }
            else
            {
                _selectedRow = _selectedColumn = -1;
                _pickMessage = hit == NativeMeshHit.Ambiguous ? "Last click was ambiguous; rotate or zoom and retry."
                    : "Last click hit no visible finite vertex within 12 DIP.";
            }
            Publish();
        }

        private void DrawAxes(DrawingContext dc, Rect plot)
        {
            if (plot.Width < 180 || plot.Height < 130) return;
            NativeMeshAxes axes;
            if (!NativeMeshAxes.TryCreate(_view.Yaw, _view.Pitch, out axes)) return;
            var box = new Rect(plot.Left + 8, plot.Bottom - 108, 116, 100);
            var origin = new Point(box.Left + 45, box.Top + 53);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            dc.DrawRectangle(AxisBackdrop, Border, box);
            dc.PushClip(new RectangleGeometry(box));
            dc.DrawText(new FormattedText("DIRECTION ONLY", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, 9.0, Text, dpi), new Point(box.Left + 5, box.Top + 3));
            DrawAxis(dc, box, origin, axes.Xx, axes.Xy, AxisX, "X", 0, dpi);
            DrawAxis(dc, box, origin, axes.Yx, axes.Yy, AxisY, "Y", 1, dpi);
            DrawAxis(dc, box, origin, axes.Zx, axes.Zy, AxisZ, "Z", 2, dpi);
            dc.Pop();
        }

        private static void DrawAxis(DrawingContext dc, Rect box, Point origin, double x, double y,
            Pen pen, string name, int index, double dpi)
        {
            var label = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface, 10.0, pen.Brush, dpi);
            dc.DrawText(label, new Point(box.Left + 12 + index * 31, box.Bottom - 15));
            if (x * x + y * y < 0.0225) // nearly edge-on: direction has no stable 2D bearing
            {
                dc.DrawEllipse(pen.Brush, null, origin, 2.5, 2.5);
                dc.DrawText(new FormattedText(name + " · edge-on", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Typeface, 9.0, pen.Brush, dpi), new Point(box.Left + 5, box.Top + 16));
                return;
            }
            var end = new Point(origin.X + x * 26.0, origin.Y + y * 26.0);
            dc.DrawLine(pen, origin, end);
            dc.DrawEllipse(pen.Brush, null, end, 2.0, 2.0);
        }

        private void DrawScale(DrawingContext dc, Rect plot)
        {
            double height = Math.Min(160.0, plot.Height - 20.0);
            if (height <= 0) return;
            double left = plot.Right + 10.0, top = plot.Top + (plot.Height - height) * 0.5;
            for (int i = 0; i < SpectrumPens.Length; i++)
            {
                double y0 = top + height * i / SpectrumPens.Length;
                double y1 = top + height * (i + 1) / SpectrumPens.Length;
                dc.DrawRectangle(SpectrumPens[SpectrumPens.Length - 1 - i].Brush, null,
                    new Rect(left, y0, 12, y1 - y0));
            }
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var high = new FormattedText(ScaleLabel(_scaleMax, _scaleUnit),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface, 10.0, Text, dpi);
            var low = new FormattedText(ScaleLabel(_scaleMin, _scaleUnit),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface, 10.0, Text, dpi);
            if (left + 16 + Math.Max(high.Width, low.Width) <= ActualWidth)
            {
                dc.DrawText(high, new Point(left + 16, top - high.Height * 0.5));
                dc.DrawText(low, new Point(left + 16, top + height - low.Height * 0.5));
            }
        }

        // Round-trip precision avoids displaying two different endpoints as the
        // same value; labels that do not fit are omitted rather than truncated.
        private static string ScaleLabel(double value, string unit)
        { return value.ToString("G17", CultureInfo.InvariantCulture) + " " + unit; }

        private static Pen SpectrumPen(double normalizedHeight)
        {
            double t = Math.Max(0.0, Math.Min(1.0, (normalizedHeight + 1.0) * 0.5));
            int index = (int)Math.Round(t * (SpectrumPens.Length - 1));
            return SpectrumPens[index];
        }

        private static Pen[] BuildSpectrumPens()
        {
            // Fixed blue/cyan/green/yellow/red ramp; one pre-frozen pen per
            // level, not a new brush allocation per edge or animation frame.
            byte[,] stops = { { 20, 40, 160 }, { 40, 190, 235 }, { 80, 220, 110 },
                { 245, 220, 55 }, { 245, 70, 45 } };
            var pens = new Pen[32];
            for (int i = 0; i < pens.Length; i++)
            {
                double p = 4.0 * i / (pens.Length - 1), t = p - Math.Min(3, (int)p);
                int a = Math.Min(3, (int)p);
                byte r = (byte)Math.Round(stops[a, 0] * (1 - t) + stops[a + 1, 0] * t);
                byte g = (byte)Math.Round(stops[a, 1] * (1 - t) + stops[a + 1, 1] * t);
                byte b = (byte)Math.Round(stops[a, 2] * (1 - t) + stops[a + 1, 2] * t);
                pens[i] = PenOf(r, g, b);
            }
            return pens;
        }

        private void StartGesture(MouseButtonEventArgs e, bool zoom)
        {
            Rect plot = Plot(); Point pos = e.GetPosition(this);
            if (_mesh == null || _pressed || plot.IsEmpty || !plot.Contains(pos)) return;
            if (!zoom && e.ClickCount == 2) { ResetView(); e.Handled = true; return; }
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
            NativeMeshView next; bool ok;
            if (_zoomDrag)
                ok = NativeMeshView.TryZoom(_pressView, (_pressX - _pressPlot.Left) / _pressPlot.Width,
                    (_pressY - _pressPlot.Top) / _pressPlot.Height, dx, dy, out next);
            else if (_rotateDrag && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                ok = NativeMeshView.TryRotate(_pressView, dx, dy, out next);
            else
                ok = NativeMeshView.TryPan(_pressView, dx / _pressPlot.Width, dy / _pressPlot.Height, out next);
            if (ok)
            {
                bool rotated = _rotateDrag && !_zoomDrag && (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
                NativeMeshProjection geometry = rotated
                    ? NativeMeshProjection.Build(_mesh, next.Yaw, next.Pitch) : _geometry;
                _view = next; _geometry = geometry; Publish();
            }
            return true;
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect plot = Plot();
            if (_mesh == null || plot.IsEmpty) return;
            Point p = e.GetPosition(this);
            double ax = Math.Max(0.0, Math.Min(1.0, (p.X - plot.Left) / plot.Width));
            double ay = Math.Max(0.0, Math.Min(1.0, (p.Y - plot.Top) / plot.Height));
            NativeMeshView next;
            if (NativeMeshView.TryZoom(_view, ax, ay, e.Delta > 0 ? 55.0 : -55.0, 0.0, out next))
            {
                _view = next;
                Publish();
                e.Handled = true;
            }
        }
        private void FinishGesture(MouseButtonEventArgs e, bool zoom)
        {
            if (!_pressed || _zoomDrag != zoom) return;
            ulong generation = _gestureGeneration;
            Point point = e.GetPosition(this);
            if (point.X != _lastGestureX || point.Y != _lastGestureY)
            {
                ApplyGesturePosition(point);
                if (!_pressed || generation != _gestureGeneration) { e.Handled = true; return; }
            }
            Rect plot = _pressPlot; NativeMeshView released = _view;
            NativeHeightMesh mesh = _mesh; NativeMeshProjection geometry = _geometry;
            bool showVertices = _showVertices, showAxes = _showAxes;
            bool pick = !zoom && !_dragging && showVertices && plot.Contains(point)
                && Math.Abs(point.X - _pressX) <= 3 && Math.Abs(point.Y - _pressY) <= 3;
            ulong completed = unchecked(generation + 1UL);
            CancelGesture();
            // Never pick against replacement geometry or changed visibility
            // after a routed lost-capture callback.
            if (completed != _gestureGeneration || !ReferenceEquals(mesh, _mesh) || !ReferenceEquals(geometry, _geometry)
                || showVertices != _showVertices || showAxes != _showAxes
                || released.Yaw != _view.Yaw || released.Pitch != _view.Pitch || released.Zoom != _view.Zoom
                || released.PanX != _view.PanX || released.PanY != _view.PanY)
            { e.Handled = true; return; }
            if (pick) PickVertex(point, plot);
            e.Handled = true;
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
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush;
        }
        private static Pen PenOf(byte r, byte g, byte b)
        {
            var pen = new Pen(BrushOf(r, g, b), 1.0); pen.Freeze(); return pen;
        }
    }
}
