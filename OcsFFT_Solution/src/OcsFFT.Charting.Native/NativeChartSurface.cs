// ENF Chart Lab — experimental WPF surface. No SciChart dependency.
// WPF chooses its platform rendering path; no dedicated GPU is required by
// this control. This is not a production renderer or performance claim.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeChartSurface : FrameworkElement
    {
        private NativeChartDocument _document;
        private NativeViewport _view;
        private NativeViewport _fit;
        private NativeProjectionSet _geometry;
        private int _visibleMask;
        private bool _pressPending;
        private bool _dragging;
        private double _pressX;
        private double _pressY;
        private double _lastDragX;
        private bool _hasPointer;
        private double _pointerXFraction;
        private double _pointerYFraction;
        private string _navigationMessage = "No trace loaded.";

        private const double DragThreshold = 4.0; // device-independent pixels
        private static readonly Brush Back = BrushOf(0x15, 0x1B, 0x25);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush LaneAlternate = BrushOf(0x12, 0x1B, 0x27);
        private static readonly Brush TextBrush = BrushOf(0xB8, 0xC4, 0xD4);
        private static readonly Pen GridPen = PenOf(0x2D, 0x3B, 0x4D, 1.0);
        private static readonly Pen BorderPen = PenOf(0x54, 0x67, 0x7C, 1.0);
        private static readonly Pen AnalogPen = PenOf(0x57, 0xD5, 0xEC, 1.5);
        private static readonly Pen DigitalPen = PenOf(0xEC, 0xB0, 0x5D, 1.5);
        private static readonly Pen ZeroPen = PenOf(0x4A, 0x63, 0x7A, 1.0);
        private static readonly Pen[] AnalogPalette = { AnalogPen, PenOf(0xB7, 0xE8, 0x7B, 1.5),
            PenOf(0xF2, 0xB4, 0x67, 1.5), PenOf(0xE0, 0x9B, 0xD6, 1.5) };
        private static readonly Pen[] DigitalPalette = { DigitalPen, PenOf(0x7C, 0xC9, 0xED, 1.5),
            PenOf(0xB7, 0xE8, 0x7B, 1.5), PenOf(0xD5, 0xA5, 0xEB, 1.5) };
        private static readonly Pen PointerPen = PenOf(0x99, 0xA9, 0xBB, 1.0);

        public event EventHandler ViewportChanged;
        public event EventHandler PointerChanged;
        public NativeViewport Viewport { get { return _view; } }
        public int DisplaySegmentCount { get { return _geometry == null ? 0 : _geometry.TotalSegments; } }
        public int SeriesCount { get { return _document == null ? 0 : _document.Count; } }
        public int VisibleSeriesCount { get { return _geometry == null ? 0 : _geometry.Count; } }
        public int VisibleMask { get { return _visibleMask; } }
        public NativeChartLayout Layout { get { return _document == null ? NativeChartLayout.AnalogOverlay : _document.Layout; } }
        public string NavigationMessage { get { return _navigationMessage; } }
        public bool IsFullView
        {
            get
            {
                return _document != null && _view.XMin == _fit.XMin && _view.XMax == _fit.XMax
                    && _view.YMin == _fit.YMin && _view.YMax == _fit.YMax;
            }
        }

        public NativeChartSurface()
        {
            MinHeight = 220;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            Focusable = true;
            Cursor = Cursors.Cross;
            ToolTip = "Left click: zoom in. Right click: zoom out. Left drag: pan. Wheel: zoom. Fit: full record.";
        }

        /// <summary>Legacy single-series entry point. The trace remains a
        /// display-only immutable snapshot, not an acquisition buffer.</summary>
        public void SetTrace(NativeTrace trace, double yMin, double yMax)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            var layout = trace.Mode == NativeTraceMode.Analog ? NativeChartLayout.AnalogOverlay : NativeChartLayout.DigitalLanes;
            var name = layout == NativeChartLayout.AnalogOverlay ? "A" : "D";
            SetDocument(new NativeChartDocument(layout, new[] { new NativeChartSeries(name, trace) }, yMin, yMax));
        }

        /// <summary>Build every visible series before replacing any state.</summary>
        public void SetDocument(NativeChartDocument document)
        {
            if (document == null) throw new ArgumentNullException("document");
            NativeViewport fit = document.Fit;
            NativeProjectionSet next = NativeDocumentProjection.Build(document, fit, document.FullMask);
            if (_pressPending)
            {
                _pressPending = false;
                _dragging = false;
                ReleaseMouseCapture();
            }
            bool hadPointer = _hasPointer;
            _hasPointer = false; // a new document can change the plot's label gutter
            _document = document;
            _fit = fit;
            _visibleMask = document.FullMask;
            _navigationMessage = "Full range loaded.";
            PublishView(fit, next);
            if (hadPointer) NotifyPointerChanged(); // callbacks see the new document AND geometry
        }

        /// <summary>Show only selected series; record domain and viewport remain
        /// unchanged. No acquisition or source sample is altered.</summary>
        public bool SetVisibleMask(int mask)
        {
            if (_document == null) return false;
            if (mask < 0 || (mask & ~_document.FullMask) != 0)
                return RefuseNavigation("Invalid series selection; view unchanged.");
            NativeProjectionSet next;
            try { next = NativeDocumentProjection.Build(_document, _view, mask); }
            catch (ArgumentException)
            {
                return RefuseNavigation("Selection exceeds safe projection precision; previous selection kept.");
            }
            _visibleMask = mask;
            _navigationMessage = "Visible series updated.";
            PublishView(_view, next);
            return true;
        }

        public void Fit()
        {
            if (_document != null) TryApplyView(_fit, "Fit: full range restored.");
        }

        // Explicit buttons do not depend on wheel, pointer hit-testing or capture.
        public bool ZoomIn() { return ZoomAt(0.5, 0.5); }
        public bool ZoomOut() { return ZoomAt(0.5, 2.0); }
        public bool PanLeft() { return _document != null && PanBy(-_view.XSpan * 0.25); }
        public bool PanRight() { return _document != null && PanBy(_view.XSpan * 0.25); }

        /// <summary>Pointer position in viewport coordinates, NOT a sampled or
        /// interpolated trace value and NOT a measurement.</summary>
        public bool TryGetPointer(out double x, out double y)
        {
            x = double.NaN;
            y = double.NaN;
            if (!TryGetPointerTime(out x)) return false;
            if (_document.Layout == NativeChartLayout.DigitalLanes && _document.Count > 1)
            {
                x = double.NaN;
                return false;
            }
            y = _view.YMax - _pointerYFraction * _view.YSpan;
            return NativeTrace.IsFinite(y);
        }

        public bool TryGetPointerTime(out double x)
        {
            x = double.NaN;
            if (!_hasPointer || _document == null || PlotRect().IsEmpty) return false;
            x = _view.XMin + _pointerXFraction * _view.XSpan;
            return NativeTrace.IsFinite(x);
        }

        /// <summary>Lane beneath the pointer, not a signal value or measurement.</summary>
        public bool TryGetPointerLane(out string name)
        {
            name = null;
            if (!_hasPointer || _document == null || _document.Layout != NativeChartLayout.DigitalLanes
                || _geometry == null || _geometry.Count == 0 || PlotRect().IsEmpty) return false;
            int row = Math.Min(_geometry.Count - 1, (int)(_pointerYFraction * _geometry.Count));
            name = _document.SeriesAt(_geometry.LayerAt(row).SeriesIndex).Name;
            return true;
        }

        private bool ZoomAt(double anchor, double factor)
        {
            if (_document == null) return false;
            NativeViewport next;
            if (!NativeNavigation.TryZoomX(_view, _fit.XMin, _fit.XMax, anchor, factor, out next))
                return RefuseNavigation("Invalid zoom request; view unchanged.");
            if (next.XMin == _view.XMin && next.XMax == _view.XMax)
                return RefuseNavigation(factor > 1.0 ? "Already at full range." : "Maximum zoom reached.");
            return TryApplyView(next, factor < 1.0 ? "Zoomed in." : "Zoomed out.");
        }

        private bool PanBy(double shift)
        {
            NativeViewport next;
            if (_document == null) return false;
            if (!NativeNavigation.TryPanX(_view, _fit.XMin, _fit.XMax, shift, out next))
                return RefuseNavigation("Invalid pan request; view unchanged.");
            if (next.XMin == _view.XMin && next.XMax == _view.XMax)
                return RefuseNavigation("At record edge; view unchanged.");
            return TryApplyView(next, "View moved.");
        }

        private bool TryApplyView(NativeViewport view, string message)
        {
            // Build before publishing: a precision refusal must not leave the
            // visible state and geometry describing different ranges.
            NativeProjectionSet next;
            try { next = NativeDocumentProjection.Build(_document, view, _visibleMask); }
            catch (ArgumentException)
            {
                return RefuseNavigation("View exceeds safe projection precision; previous view kept.");
            }
            _navigationMessage = message;
            PublishView(view, next);
            return true;
        }

        private bool RefuseNavigation(string message)
        {
            _navigationMessage = message;
            NotifyViewportChanged();
            return false;
        }

        private void PublishView(NativeViewport view, NativeProjectionSet next)
        {
            _view = view;
            _geometry = next;
            InvalidateVisual();
            NotifyViewportChanged();
        }

        private void NotifyViewportChanged()
        {
            EventHandler changed = ViewportChanged;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect plot = PlotRect();
            if (plot.IsEmpty || _document == null) return;
            dc.DrawRectangle(PlotBack, BorderPen, plot);
            bool lanes = _document.Layout == NativeChartLayout.DigitalLanes;
            int rows = lanes ? _geometry.Count : 1;
            if (lanes && rows > 0)
            {
                double rowHeight = plot.Height / rows;
                for (int row = 0; row < rows; row++)
                {
                    double top = plot.Top + row * rowHeight;
                    if ((row & 1) != 0) dc.DrawRectangle(LaneAlternate, null, new Rect(plot.Left, top, plot.Width, rowHeight));
                    if (row > 0) dc.DrawLine(GridPen, new Point(plot.Left, top), new Point(plot.Right, top));
                }
            }
            for (int i = 1; i < 10; i++)
            {
                double x = plot.Left + plot.Width * i / 10.0;
                dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            }
            if (!lanes)
            {
                for (int i = 1; i < 4; i++)
                {
                    double y = plot.Top + plot.Height * i / 4.0;
                    dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                }
                if (_view.YMin < 0 && _view.YMax > 0)
                {
                    double zeroY = plot.Bottom - (-_view.YMin / _view.YSpan) * plot.Height;
                    dc.DrawLine(ZeroPen, new Point(plot.Left, zeroY), new Point(plot.Right, zeroY));
                }
            }

            dc.PushClip(new RectangleGeometry(plot));
            for (int row = 0; row < _geometry.Count; row++)
            {
                NativeProjectedSeries layer = _geometry.LayerAt(row);
                Pen pen = lanes ? DigitalPalette[layer.SeriesIndex % DigitalPalette.Length]
                    : AnalogPalette[layer.SeriesIndex % AnalogPalette.Length];
                double top = lanes ? plot.Top + row * plot.Height / rows : plot.Top;
                double height = lanes ? plot.Height / rows : plot.Height;
                for (int i = 0; i < layer.Count; i++)
                {
                    NativeSegment segment = layer.SegmentAt(i);
                    dc.DrawLine(pen,
                        new Point(plot.Left + segment.X0 * plot.Width, top + (1 - segment.Y0) * height),
                        new Point(plot.Left + segment.X1 * plot.Width, top + (1 - segment.Y1) * height));
                }
            }
            if (_hasPointer)
            {
                double x = plot.Left + _pointerXFraction * plot.Width;
                double y = plot.Top + _pointerYFraction * plot.Height;
                dc.DrawLine(PointerPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                dc.DrawLine(PointerPen, new Point(plot.Left, y), new Point(plot.Right, y));
            }
            dc.Pop();

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int i = 0; i <= 4; i++)
            {
                double fraction = i / 4.0;
                DrawLabel(dc, (_view.XMin + _view.XSpan * fraction).ToString("0.######", CultureInfo.InvariantCulture),
                    new Point(plot.Left + fraction * plot.Width - 12, plot.Bottom + 5), dpi, TextBrush);
                if (!lanes)
                    DrawLabel(dc, (_view.YMin + _view.YSpan * fraction).ToString("0.##", CultureInfo.InvariantCulture),
                        new Point(3, plot.Bottom - fraction * plot.Height - 7), dpi, TextBrush);
            }
            if (lanes && rows > 0)
            {
                double rowHeight = plot.Height / rows;
                int stride = Math.Max(1, (int)Math.Ceiling(13.0 / rowHeight));
                for (int row = 0; row < rows; row += stride)
                {
                    int index = _geometry.LayerAt(row).SeriesIndex;
                    DrawLabel(dc, _document.SeriesAt(index).Name,
                        new Point(3, plot.Top + (row + 0.5) * rowHeight - 6), dpi,
                        DigitalPalette[index % DigitalPalette.Length].Brush);
                }
            }
        }

        private static void DrawLabel(DrawingContext dc, string text, Point point, double dpi, Brush brush)
        {
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, brush, dpi);
            dc.DrawText(label, point);
        }

        private Rect PlotRect()
        {
            double left = 50.0;
            if (_document != null && _document.Layout == NativeChartLayout.DigitalLanes)
                for (int i = 0; i < _document.Count; i++)
                    left = Math.Max(left, 12.0 + 10.0 * _document.SeriesAt(i).Name.Length);
            // Use all document names, not only visible rows, so changing banks
            // cannot silently move the plot under an existing pointer.
            double width = ActualWidth - left - 12.0, height = ActualHeight - 42.0;
            return width <= 0.0 || height <= 0.0 ? Rect.Empty : new Rect(left, 10, width, height);
        }

        private void UpdatePointer(Point pos, Rect plot)
        {
            bool hasPointer = _document != null && !plot.IsEmpty && plot.Contains(pos);
            if (hasPointer)
            {
                _pointerXFraction = (pos.X - plot.Left) / plot.Width;
                _pointerYFraction = (pos.Y - plot.Top) / plot.Height;
            }
            if (hasPointer || _hasPointer)
            {
                _hasPointer = hasPointer;
                InvalidateVisual();
                NotifyPointerChanged();
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_document == null || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;
            ZoomAt((pos.X - plot.Left) / plot.Width, e.Delta > 0 ? 0.8 : 1.25);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_document == null || plot.IsEmpty || !plot.Contains(pos)) return;
            if (CaptureMouse())
            {
                _pressPending = true;
                _dragging = false;
                _pressX = _lastDragX = pos.X;
                _pressY = pos.Y;
                e.Handled = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            UpdatePointer(pos, plot);
            if (!_pressPending || e.LeftButton != MouseButtonState.Pressed || plot.IsEmpty) return;
            if (!_dragging && (Math.Abs(pos.X - _pressX) > DragThreshold || Math.Abs(pos.Y - _pressY) > DragThreshold))
                _dragging = true;
            if (_dragging)
            {
                double shift = -((pos.X - _lastDragX) / plot.Width) * _view.XSpan;
                _lastDragX = pos.X;
                if (shift != 0.0) PanBy(shift);
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_pressPending) return;
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            bool click = !_dragging && !plot.IsEmpty && plot.Contains(pos)
                && Math.Abs(pos.X - _pressX) <= DragThreshold && Math.Abs(pos.Y - _pressY) <= DragThreshold;
            _pressPending = false;
            _dragging = false;
            ReleaseMouseCapture();
            if (click) ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);
            e.Handled = true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_document == null || _pressPending || plot.IsEmpty || !plot.Contains(pos)) return;
            ZoomAt((pos.X - plot.Left) / plot.Width, 2.0);
            e.Handled = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            ClearPointer();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            ClearPointer(); // a cached plot-relative point is no longer a current cursor position
        }

        private void ClearPointer()
        {
            if (!_hasPointer) return;
            _hasPointer = false;
            InvalidateVisual();
            NotifyPointerChanged();
        }

        private void NotifyPointerChanged()
        {
            EventHandler changed = PointerChanged;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _pressPending = false;
            _dragging = false;
            base.OnLostMouseCapture(e);
        }

        private static Brush BrushOf(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Pen PenOf(byte r, byte g, byte b, double thickness)
        {
            var pen = new Pen(BrushOf(r, g, b), thickness);
            pen.Freeze();
            return pen;
        }
    }
}
