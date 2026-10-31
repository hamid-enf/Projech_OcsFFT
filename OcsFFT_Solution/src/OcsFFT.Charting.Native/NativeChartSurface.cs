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
        private NativeDenseAnalog _dense;
        private NativeDenseView _denseGeometry;
        private NativeViewport _view;
        private NativeViewport _fit;
        private NativeProjectionSet _geometry;
        private int _visibleMask;
        private bool _pressPending;
        private bool _dragging;
        private bool _zoomDrag;
        private double _pressX;
        private double _pressY;
        private Rect _pressPlot;
        private NativeViewport _pressView;
        private NativeLaneWindow _pressLanes;
        private NativeLaneWindow _laneWindow;
        private enum CursorTarget { None, TimeA, TimeB, ValueC, ValueD }
        private CursorTarget _activeCursor;
        private bool _timeCursorsVisible, _valueCursorsVisible, _edgeSnap;
        private double _cursorA, _cursorB, _cursorC, _cursorD;
        private int _snapSeries = -1;
        private string _snapInfo = "";
        private bool _hasPointer;
        private double _pointerXFraction;
        private double _pointerYFraction;
        private string _navigationMessage = "No trace loaded.";

        private const double DragThreshold = 4.0; // device-independent pixels
        private static readonly Brush Back = BrushOf(0x15, 0x1B, 0x25);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush LaneAlternate = BrushOf(0x12, 0x1B, 0x27);
        private static readonly Brush DenseGapBrush = BrushOf(0x43, 0x25, 0x31);
        private static readonly Brush DenseRangeBrush = BrushOf(0x57, 0xD5, 0xEC);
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
        private static readonly Pen CursorAPen = DashedPen(0xF3, 0xBD, 0x62);
        private static readonly Pen CursorBPen = DashedPen(0x6E, 0xE1, 0xF1);
        private static readonly Pen CursorCPen = DashedPen(0xCB, 0xA5, 0xED);
        private static readonly Pen CursorDPen = DashedPen(0xA8, 0xDF, 0x8A);

        public event EventHandler ViewportChanged;
        public event EventHandler PointerChanged;
        public NativeViewport Viewport { get { return _view; } }
        private bool HasData { get { return _document != null || _dense != null; } }
        public bool IsDense { get { return _dense != null; } }
        public bool IsDenseDetail { get { return _denseGeometry != null && _denseGeometry.IsDetail; } }
        public bool DenseDetailUnavailable { get { return _denseGeometry != null && _denseGeometry.DetailUnavailable; } }
        public int DenseGapBins { get { return _denseGeometry == null ? 0 : _denseGeometry.BucketSummary.GapCount; } }
        public int DenseMaskedSamples { get { return _denseGeometry == null || _denseGeometry.IsDetail ? 0 : _denseGeometry.BucketSummary.MaskedFiniteSamples; } }
        public int DenseBinCount { get { return _denseGeometry == null ? 0 : _denseGeometry.BucketSummary.BinCount; } }
        public int DisplaySegmentCount { get { return _denseGeometry != null
            ? (_denseGeometry.IsDetail ? _denseGeometry.SegmentCount : _denseGeometry.BucketSummary.RangeCount)
            : (_geometry == null ? 0 : _geometry.TotalSegments); } }
        public int SeriesCount { get { return _dense != null ? 1 : (_document == null ? 0 : _document.Count); } }
        public int VisibleSeriesCount { get { return _dense != null ? 1 : (_geometry == null ? 0 : _geometry.Count); } }
        public int VisibleMask { get { return _visibleMask; } }
        public NativeChartLayout Layout { get { return _document == null ? NativeChartLayout.AnalogOverlay : _document.Layout; } }
        public bool HasLaneWindow { get { return IsDigital && _geometry != null && _geometry.Count > 0; } }
        public NativeLaneWindow LaneWindow { get { return _laneWindow; } }
        public bool TimeCursorsVisible { get { return _timeCursorsVisible; } }
        public bool ValueCursorsVisible { get { return _valueCursorsVisible; } }
        public bool CanShowValueCursors { get { return HasData && Layout == NativeChartLayout.AnalogOverlay; } }
        public bool CanSnapEdges { get { return _document != null && _document.Layout == NativeChartLayout.DigitalLanes; } }
        public bool EdgeSnapEnabled { get { return _edgeSnap; } }
        public double CursorA { get { return _cursorA; } }
        public double CursorB { get { return _cursorB; } }
        public double CursorC { get { return _cursorC; } }
        public double CursorD { get { return _cursorD; } }
        public string CursorSnapInfo { get { return _snapInfo; } }
        private bool IsDigital { get { return _document != null && _document.Layout == NativeChartLayout.DigitalLanes; } }
        public string NavigationMessage { get { return _navigationMessage; } }
        public bool IsFullView
        {
            get
            {
                return HasData && _view.XMin == _fit.XMin && _view.XMax == _fit.XMax
                    && _view.YMin == _fit.YMin && _view.YMax == _fit.YMax
                    && (!HasLaneWindow || (_laneWindow.Start == 0 && _laneWindow.Span == _geometry.Count));
            }
        }

        public NativeChartSurface()
        {
            MinHeight = 220;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            Focusable = true;
            Cursor = Cursors.Cross;
            ToolTip = "Left drag: move X/Y. Right drag: right/up zooms in, left/down zooms out. Wheel: time zoom. Double-click or Fit: reset.";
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
            bool hadPointer = CancelInputForNewRecord();
            _document = document;
            _dense = null;
            _denseGeometry = null;
            _fit = fit;
            _visibleMask = document.FullMask;
            _laneWindow = document.Layout == NativeChartLayout.DigitalLanes ? NativeLaneWindow.Full(next.Count) : default(NativeLaneWindow);
            ResetCursors(fit);
            if (document.Layout == NativeChartLayout.DigitalLanes) _valueCursorsVisible = false;
            _edgeSnap = false;
            _navigationMessage = "Full range loaded.";
            PublishView(fit, next);
            if (hadPointer) NotifyPointerChanged(); // callbacks see the new document AND geometry
        }

        /// <summary>Install a bounded analog-only display snapshot. All
        /// geometry is prepared before the old document or pointer is changed.</summary>
        public void SetDenseAnalog(NativeDenseAnalog record, double yMin, double yMax)
        {
            if (record == null) throw new ArgumentNullException("record");
            NativeViewport fit;
            if (!NativeViewport.TryCreate(record.XAt(0), record.XAt(record.Count - 1), yMin, yMax, out fit))
                throw new ArgumentException("Invalid dense analog viewport.");
            NativeDenseView next = NativeDenseView.Build(record, fit, DenseBinsFor(fit));
            bool hadPointer = CancelInputForNewRecord();
            _document = null;
            _geometry = null;
            _dense = record;
            _fit = fit;
            _visibleMask = 1;
            _laneWindow = default(NativeLaneWindow);
            ResetCursors(fit);
            _edgeSnap = false;
            _navigationMessage = "Full range loaded.";
            PublishDenseView(fit, next);
            if (hadPointer) NotifyPointerChanged();
        }

        private void CancelGesture()
        {
            if (!_pressPending) return;
            _pressPending = false;
            _dragging = false;
            _activeCursor = CursorTarget.None;
            _snapSeries = -1;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        private bool CancelInputForNewRecord()
        {
            CancelGesture();
            bool hadPointer = _hasPointer;
            _hasPointer = false; // a new record can change the plot's label gutter
            return hadPointer;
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
            NativeLaneWindow nextWindow = default(NativeLaneWindow);
            if (IsDigital && next.Count > 0)
            {
                int oldRows = _geometry.Count;
                if (oldRows == 0 || (_laneWindow.Start == 0.0 && _laneWindow.Span == oldRows))
                    nextWindow = NativeLaneWindow.Full(next.Count);
                else
                {
                    double span = Math.Min(next.Count, _laneWindow.Span);
                    double start = Math.Min(_laneWindow.Start, next.Count - span);
                    if (!NativeLaneWindow.TryCreate(start, span, next.Count, out nextWindow))
                        return RefuseNavigation("Invalid lane window; previous selection kept.");
                }
            }
            CancelGesture();
            _laneWindow = nextWindow;
            _snapInfo = "";
            _visibleMask = mask;
            _navigationMessage = "Visible series updated.";
            PublishView(_view, next);
            return true;
        }

        public void Fit()
        {
            if (HasData)
            {
                CancelGesture();
                NativeLaneWindow? lanes = HasLaneWindow ? NativeLaneWindow.Full(_geometry.Count) : (NativeLaneWindow?)null;
                TryApplyView(_fit, "Fit: full range restored.", lanes);
            }
        }

        private void ResetCursors(NativeViewport fit)
        {
            _cursorA = fit.XMin + fit.XSpan * 0.4;
            _cursorB = fit.XMin + fit.XSpan * 0.6;
            _cursorC = fit.YMin + fit.YSpan * 0.4;
            _cursorD = fit.YMin + fit.YSpan * 0.6;
            _snapInfo = "";
        }

        public void ToggleTimeCursors()
        {
            if (!HasData) return;
            CancelGesture();
            _timeCursorsVisible = !_timeCursorsVisible;
            if (_timeCursorsVisible)
            {
                _cursorA = _view.XMin + _view.XSpan * 0.4;
                _cursorB = _view.XMin + _view.XSpan * 0.6;
            }
            _snapInfo = "";
            InvalidateVisual(); NotifyViewportChanged();
        }

        public void ToggleValueCursors()
        {
            if (!CanShowValueCursors) return;
            CancelGesture();
            _valueCursorsVisible = !_valueCursorsVisible;
            if (_valueCursorsVisible)
            {
                _cursorC = _view.YMin + _view.YSpan * 0.4;
                _cursorD = _view.YMin + _view.YSpan * 0.6;
            }
            InvalidateVisual(); NotifyViewportChanged();
        }

        public void ToggleEdgeSnap()
        {
            if (!CanSnapEdges) return;
            CancelGesture();
            _edgeSnap = !_edgeSnap;
            _snapInfo = "";
            InvalidateVisual(); NotifyViewportChanged();
        }

        // Explicit buttons do not depend on wheel, pointer hit-testing or capture.
        public bool ZoomIn() { return ZoomAt(0.5, 0.5); }
        public bool ZoomOut() { return ZoomAt(0.5, 2.0); }
        public bool PanLeft() { return HasData && PanBy(-_view.XSpan * 0.25); }
        public bool PanRight() { return HasData && PanBy(_view.XSpan * 0.25); }

        /// <summary>Pointer position in viewport coordinates, NOT a sampled or
        /// interpolated trace value and NOT a measurement.</summary>
        public bool TryGetPointer(out double x, out double y)
        {
            x = double.NaN;
            y = double.NaN;
            if (!TryGetPointerTime(out x)) return false;
            if (IsDigital)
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
            if (!_hasPointer || !HasData || PlotRect().IsEmpty) return false;
            x = _view.XMin + _pointerXFraction * _view.XSpan;
            return NativeTrace.IsFinite(x);
        }

        /// <summary>Lane beneath the pointer, not a signal value or measurement.</summary>
        public bool TryGetPointerLane(out string name)
        {
            name = null;
            if (!_hasPointer || _document == null || _document.Layout != NativeChartLayout.DigitalLanes
                || _geometry == null || _geometry.Count == 0 || PlotRect().IsEmpty) return false;
            int row = RowAtFraction(_pointerYFraction);
            name = _document.SeriesAt(_geometry.LayerAt(row).SeriesIndex).Name;
            return true;
        }

        private bool ZoomAt(double anchor, double factor)
        {
            if (!HasData) return false;
            NativeViewport next;
            if (!NativeGestureMath.TryZoom(_view, _fit, anchor, 0.5, factor, 1.0, out next))
                return RefuseNavigation("Invalid zoom request; view unchanged.");
            if (next.XMin == _view.XMin && next.XMax == _view.XMax)
                return RefuseNavigation(factor > 1.0 ? "Maximum zoom out reached." : "Maximum zoom reached.");
            return TryApplyView(next, factor < 1.0 ? "Zoomed in." : "Zoomed out.", null);
        }

        private bool PanBy(double shift)
        {
            NativeViewport next;
            if (!HasData) return false;
            if (!NativeGestureMath.TryPan(_view, _fit, shift, 0.0, out next))
                return RefuseNavigation("Invalid pan request; view unchanged.");
            if (next.XMin == _view.XMin && next.XMax == _view.XMax)
                return RefuseNavigation("At navigation limit; view unchanged.");
            return TryApplyView(next, "View moved.", null);
        }

        private bool TryApplyView(NativeViewport view, string message, NativeLaneWindow? lanes)
        {
            // Build before publishing: refusal must not leave the visible state,
            // digital lane window and geometry describing different ranges.
            if (_dense != null)
            {
                NativeDenseView denseNext;
                try { denseNext = NativeDenseView.Build(_dense, view, DenseBinsFor(view)); }
                catch (ArgumentException) { return RefuseNavigation("Invalid dense view; previous view kept."); }
                if (lanes.HasValue) _laneWindow = lanes.Value;
                _navigationMessage = message;
                PublishDenseView(view, denseNext);
                return true;
            }
            NativeProjectionSet next;
            try { next = NativeDocumentProjection.Build(_document, view, _visibleMask); }
            catch (ArgumentException)
            {
                return RefuseNavigation("View exceeds safe projection precision; previous view kept.");
            }
            if (lanes.HasValue) _laneWindow = lanes.Value;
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

        private void PublishDenseView(NativeViewport view, NativeDenseView next)
        {
            _view = view;
            _denseGeometry = next;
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
            if (plot.IsEmpty || !HasData) return;
            dc.DrawRectangle(PlotBack, BorderPen, plot);
            bool lanes = _document != null && _document.Layout == NativeChartLayout.DigitalLanes;
            int rows = lanes ? _geometry.Count : 1;
            if (lanes && rows > 0)
            {
                double start = IsDigital ? _laneWindow.Start : 0.0;
                double span = IsDigital ? _laneWindow.Span : rows;
                double rowHeight = plot.Height / span;
                dc.PushClip(new RectangleGeometry(plot));
                for (int row = 0; row < rows; row++)
                {
                    double top = plot.Top + (row - start) * rowHeight;
                    if (top >= plot.Bottom || top + rowHeight <= plot.Top) continue;
                    if ((row & 1) != 0) dc.DrawRectangle(LaneAlternate, null, new Rect(plot.Left, top, plot.Width, rowHeight));
                    if (row > 0) dc.DrawLine(GridPen, new Point(plot.Left, top), new Point(plot.Right, top));
                }
                dc.Pop();
            }
            if (_denseGeometry != null) DrawDenseGaps(dc, plot, _denseGeometry.BucketSummary);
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
            if (_denseGeometry != null) DrawDenseData(dc, plot, _denseGeometry);
            else
            {
                for (int row = 0; row < _geometry.Count; row++)
                {
                    NativeProjectedSeries layer = _geometry.LayerAt(row);
                    Pen pen = lanes ? DigitalPalette[layer.SeriesIndex % DigitalPalette.Length]
                        : AnalogPalette[layer.SeriesIndex % AnalogPalette.Length];
                    double start = IsDigital ? _laneWindow.Start : 0.0;
                    double span = IsDigital ? _laneWindow.Span : rows;
                    double top = lanes ? plot.Top + (row - start) * plot.Height / span : plot.Top;
                    double height = lanes ? plot.Height / span : plot.Height;
                    if (lanes && (top >= plot.Bottom || top + height <= plot.Top)) continue;
                    for (int i = 0; i < layer.Count; i++)
                    {
                        NativeSegment segment = layer.SegmentAt(i);
                        dc.DrawLine(pen,
                            new Point(plot.Left + segment.X0 * plot.Width, top + (1 - segment.Y0) * height),
                            new Point(plot.Left + segment.X1 * plot.Width, top + (1 - segment.Y1) * height));
                    }
                }
            }
            DrawCursors(dc, plot);
            if (_hasPointer)
            {
                double x = plot.Left + _pointerXFraction * plot.Width;
                double y = plot.Top + _pointerYFraction * plot.Height;
                dc.DrawLine(PointerPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                dc.DrawLine(PointerPen, new Point(plot.Left, y), new Point(plot.Right, y));
            }
            dc.Pop();

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            DrawTimeLabels(dc, NativeAxisTicks.Create(_view.XMin, _view.XMax), plot, dpi);
            if (!lanes) DrawYLabels(dc, NativeAxisTicks.Create(_view.YMin, _view.YMax), plot, dpi);
            if (lanes && rows > 0)
            {
                double start = IsDigital ? _laneWindow.Start : 0.0;
                double span = IsDigital ? _laneWindow.Span : rows;
                double rowHeight = plot.Height / span;
                int stride = Math.Max(1, (int)Math.Ceiling(13.0 / rowHeight));
                for (int row = 0; row < rows; row += stride)
                {
                    double center = plot.Top + (row + 0.5 - start) * rowHeight;
                    if (center - 6 < plot.Top || center + 6 > plot.Bottom) continue;
                    int index = _geometry.LayerAt(row).SeriesIndex;
                    DrawLabel(dc, _document.SeriesAt(index).Name,
                        new Point(3, center - 6), dpi, DigitalPalette[index % DigitalPalette.Length].Brush);
                }
            }
        }

        private void DrawCursors(DrawingContext dc, Rect plot)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_timeCursorsVisible)
            {
                DrawTimeCursor(dc, plot, _cursorA, "A", CursorAPen, 0, dpi);
                double separation = Math.Abs(_cursorA - _cursorB) / _view.XSpan * plot.Width;
                DrawTimeCursor(dc, plot, _cursorB, "B", CursorBPen, separation < 15 ? 14 : 0, dpi);
            }
            if (_valueCursorsVisible && CanShowValueCursors)
            {
                DrawValueCursor(dc, plot, _cursorC, "C", CursorCPen, 0, dpi);
                double separation = Math.Abs(_cursorC - _cursorD) / _view.YSpan * plot.Height;
                DrawValueCursor(dc, plot, _cursorD, "D", CursorDPen, separation < 15 ? 14 : 0, dpi);
            }
        }

        private void DrawTimeCursor(DrawingContext dc, Rect plot, double value, string label, Pen pen, double offset, double dpi)
        {
            double f = (value - _view.XMin) / _view.XSpan;
            if (f < 0 || f > 1) return;
            double x = plot.Left + f * plot.Width;
            dc.DrawLine(pen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            DrawLabel(dc, label, new Point(Math.Min(plot.Right - 8, x + 3), plot.Top + 2 + offset), dpi, pen.Brush);
        }

        private void DrawValueCursor(DrawingContext dc, Rect plot, double value, string label, Pen pen, double offset, double dpi)
        {
            double f = (value - _view.YMin) / _view.YSpan;
            if (f < 0 || f > 1) return;
            double y = plot.Bottom - f * plot.Height;
            dc.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
            DrawLabel(dc, label, new Point(plot.Left + 3 + offset, Math.Max(plot.Top, y - 12)), dpi, pen.Brush);
        }

        private static void DrawDenseGaps(DrawingContext dc, Rect plot, NativeEnvelope envelope)
        {
            // Draw consecutive conservative gap buckets as background bands.
            int start = -1;
            for (int i = 0; i <= envelope.BinCount; i++)
            {
                bool gap = i < envelope.BinCount && envelope.BinAt(i).IsGap;
                if (gap && start < 0) start = i;
                if (!gap && start >= 0)
                {
                    double left = plot.Left + plot.Width * start / envelope.BinCount;
                    double right = plot.Left + plot.Width * i / envelope.BinCount;
                    dc.DrawRectangle(DenseGapBrush, null, new Rect(left, plot.Top, right - left, plot.Height));
                    start = -1;
                }
            }
        }

        private void DrawDenseData(DrawingContext dc, Rect plot, NativeDenseView view)
        {
            if (view.IsDetail)
            {
                for (int i = 0; i < view.SegmentCount; i++)
                {
                    NativeSegment s = view.SegmentAt(i);
                    dc.DrawLine(AnalogPen, new Point(plot.Left + s.X0 * plot.Width, plot.Bottom - s.Y0 * plot.Height),
                        new Point(plot.Left + s.X1 * plot.Width, plot.Bottom - s.Y1 * plot.Height));
                }
                return;
            }
            NativeEnvelope envelope = view.BucketSummary;
            double width = plot.Width / envelope.BinCount;
            double inset = Math.Min(0.5, width * 0.12);
            for (int i = 0; i < envelope.BinCount; i++)
            {
                NativeEnvelopeBin bin = envelope.BinAt(i);
                if (!bin.HasRange || bin.Max < _view.YMin || bin.Min > _view.YMax) continue;
                double low = Math.Max(bin.Min, _view.YMin), high = Math.Min(bin.Max, _view.YMax);
                double top = plot.Bottom - ((high - _view.YMin) / _view.YSpan) * plot.Height;
                double bottom = plot.Bottom - ((low - _view.YMin) / _view.YSpan) * plot.Height;
                // A one-DIP glyph makes a single-valued bucket visible; it
                // is still a range over the bucket, not an exact time marker.
                dc.DrawRectangle(DenseRangeBrush, null, new Rect(plot.Left + i * width + inset,
                    top - (top == bottom ? 0.5 : 0.0), width - 2 * inset, Math.Max(1.0, bottom - top)));
            }
        }

        private static FormattedText Label(string text, double dpi, Brush brush)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, brush, dpi);
        }

        private static void DrawTimeLabels(DrawingContext dc, NativeAxisTicks ticks, Rect plot, double dpi)
        {
            // Keep labels within the plot and progressively omit intermediate
            // ticks when their measured text would overlap. Status retains X.
            for (int stride = 1; stride < ticks.Count; stride *= 2)
            {
                bool fits = true;
                double previousRight = double.NegativeInfinity;
                for (int i = 0; i < ticks.Count; i += stride)
                {
                    FormattedText label = Label(ticks.LabelAt(i), dpi, TextBrush);
                    double left = Math.Max(plot.Left, Math.Min(plot.Right - label.Width,
                        plot.Left + ticks.FractionAt(i) * plot.Width - label.Width / 2));
                    if (label.Width > plot.Width || left < previousRight + 4) { fits = false; break; }
                    previousRight = left + label.Width;
                }
                if (!fits) continue;
                for (int i = 0; i < ticks.Count; i += stride)
                {
                    FormattedText label = Label(ticks.LabelAt(i), dpi, TextBrush);
                    double left = Math.Max(plot.Left, Math.Min(plot.Right - label.Width,
                        plot.Left + ticks.FractionAt(i) * plot.Width - label.Width / 2));
                    double tickX = plot.Left + ticks.FractionAt(i) * plot.Width;
                    dc.DrawLine(BorderPen, new Point(tickX, plot.Bottom), new Point(tickX, plot.Bottom + 3));
                    dc.DrawText(label, new Point(left, plot.Bottom + 5));
                }
                return;
            }
        }

        private static void DrawYLabels(DrawingContext dc, NativeAxisTicks ticks, Rect plot, double dpi)
        {
            // Tick subsets always include both endpoints; omit labels entirely
            // if even those would collide, rather than printing false values.
            for (int stride = 1; stride < ticks.Count; stride *= 2)
            {
                double spacing = plot.Height * stride / (ticks.Count - 1);
                FormattedText sample = Label(ticks.LabelAt(0), dpi, TextBrush);
                if (spacing < sample.Height + 2) continue;
                for (int i = 0; i < ticks.Count; i += stride)
                {
                    double tickY = plot.Bottom - ticks.FractionAt(i) * plot.Height;
                    dc.DrawLine(BorderPen, new Point(plot.Left - 3, tickY), new Point(plot.Left, tickY));
                    dc.DrawText(Label(ticks.LabelAt(i), dpi, TextBrush), new Point(3, tickY - 7));
                }
                return;
            }
        }

        private static void DrawLabel(DrawingContext dc, string text, Point point, double dpi, Brush brush)
        {
            dc.DrawText(Label(text, dpi, brush), point);
        }

        private Rect PlotRect() { return PlotRect(_view, _document); }

        private Rect PlotRect(NativeViewport view, NativeChartDocument document)
        {
            double left = 50.0;
            if (document != null && document.Layout == NativeChartLayout.DigitalLanes)
                for (int i = 0; i < document.Count; i++)
                    left = Math.Max(left, 12.0 + 10.0 * document.SeriesAt(i).Name.Length);
            else if (view.IsValid)
            {
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                NativeAxisTicks ticks = NativeAxisTicks.Create(view.YMin, view.YMax);
                for (int i = 0; i < ticks.Count; i++)
                    left = Math.Max(left, 12.0 + Label(ticks.LabelAt(i), dpi, TextBrush).Width);
            }
            // Use all lane names, not only visible rows, so changing banks
            // cannot silently move the plot under an existing pointer.
            double width = ActualWidth - left - 12.0, height = ActualHeight - 42.0;
            return width <= 0.0 || height <= 0.0 ? Rect.Empty : new Rect(left, 10, width, height);
        }

        private int DenseBinsFor(NativeViewport view)
        {
            Rect plot = PlotRect(view, null);
            if (plot.IsEmpty) return 1;
            // Two device-independent pixels per bucket separate range marks;
            // this is a display convention, not a throughput claim.
            return Math.Max(1, (int)Math.Min(NativeEnvelopeProjection.MaxBins, Math.Floor(plot.Width / 2.0)));
        }

        private void UpdatePointer(Point pos, Rect plot)
        {
            bool hasPointer = HasData && !plot.IsEmpty && plot.Contains(pos);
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
            if (!HasData || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0 || _pressPending) return;
            ZoomAt((pos.X - plot.Left) / plot.Width, e.Delta > 0 ? 0.8 : 1.25);
            e.Handled = true;
        }

        // Editable cursor hits win over chart pan and double-click fit.
        private CursorTarget HitCursor(Point pos, Rect plot)
        {
            CursorTarget hit = CursorTarget.None;
            double best = 7.0;
            if (_timeCursorsVisible)
            {
                double a = (_cursorA - _view.XMin) / _view.XSpan;
                double b = (_cursorB - _view.XMin) / _view.XSpan;
                double da = Math.Abs(pos.X - (plot.Left + a * plot.Width));
                double db = Math.Abs(pos.X - (plot.Left + b * plot.Width));
                if (a >= 0 && a <= 1 && da <= best) { hit = CursorTarget.TimeA; best = da; }
                if (b >= 0 && b <= 1 && db < best) { hit = CursorTarget.TimeB; best = db; }
            }
            if (_valueCursorsVisible && CanShowValueCursors)
            {
                double c = (_cursorC - _view.YMin) / _view.YSpan;
                double d = (_cursorD - _view.YMin) / _view.YSpan;
                double dc = Math.Abs(pos.Y - (plot.Bottom - c * plot.Height));
                double dd = Math.Abs(pos.Y - (plot.Bottom - d * plot.Height));
                if (c >= 0 && c <= 1 && dc < best) { hit = CursorTarget.ValueC; best = dc; }
                if (d >= 0 && d <= 1 && dd < best) hit = CursorTarget.ValueD;
            }
            return hit;
        }

        private int SeriesAt(Point pos, Rect plot)
        {
            if (!CanSnapEdges || _geometry == null || _geometry.Count == 0) return -1;
            double fraction = Math.Max(0.0, Math.Min(1.0, (pos.Y - plot.Top) / plot.Height));
            return _geometry.LayerAt(RowAtFraction(fraction)).SeriesIndex;
        }

        private int RowAtFraction(double fraction)
        {
            double start = IsDigital ? _laneWindow.Start : 0.0;
            double span = IsDigital ? _laneWindow.Span : _geometry.Count;
            // Plot bottom is inclusive in WPF, but a row starting exactly at
            // that bottom has no visible area and must not own the hit.
            int row = fraction >= 1.0 ? (int)Math.Ceiling(start + span) - 1 : (int)(start + fraction * span);
            return Math.Max(0, Math.Min(_geometry.Count - 1, row));
        }

        private void MoveCursor(Point pos)
        {
            if (_activeCursor == CursorTarget.TimeA || _activeCursor == CursorTarget.TimeB)
            {
                double f = Math.Max(0.0, Math.Min(1.0, (pos.X - _pressPlot.Left) / _pressPlot.Width));
                double value = _pressView.XMin + f * _pressView.XSpan;
                if (_edgeSnap && CanSnapEdges)
                {
                    double edge;
                    if (_snapSeries >= 0 && NativeDigitalEdges.TryNearest(_document.SeriesAt(_snapSeries).Trace,
                        value, 12.0 / _pressPlot.Width * _pressView.XSpan, out edge))
                    {
                        value = edge;
                        _snapInfo = _document.SeriesAt(_snapSeries).Name + ": actual sample edge";
                    }
                    else _snapInfo = _snapSeries >= 0 ? _document.SeriesAt(_snapSeries).Name + ": no nearby edge; free"
                        : "no visible lane; free";
                }
                if (_activeCursor == CursorTarget.TimeA) _cursorA = value; else _cursorB = value;
            }
            else
            {
                double f = Math.Max(0.0, Math.Min(1.0, (_pressPlot.Bottom - pos.Y) / _pressPlot.Height));
                double value = _pressView.YMin + f * _pressView.YSpan;
                if (_activeCursor == CursorTarget.ValueC) _cursorC = value; else _cursorD = value;
            }
            InvalidateVisual(); NotifyViewportChanged();
        }

        private void StartGesture(MouseButtonEventArgs e, bool zoom)
        {
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (!HasData || _pressPending || plot.IsEmpty || !plot.Contains(pos)) return;
            CursorTarget cursor = zoom ? CursorTarget.None : HitCursor(pos, plot);
            if (!zoom && cursor == CursorTarget.None && e.ClickCount == 2)
            {
                Fit();
                e.Handled = true;
                return;
            }
            if (CaptureMouse())
            {
                _pressPending = true;
                _dragging = false;
                _zoomDrag = zoom;
                _activeCursor = cursor;
                _snapSeries = (cursor == CursorTarget.TimeA || cursor == CursorTarget.TimeB) && _edgeSnap
                    ? SeriesAt(pos, plot) : -1;
                _pressX = pos.X;
                _pressY = pos.Y;
                _pressPlot = plot;
                _pressView = _view;
                _pressLanes = _laneWindow;
                e.Handled = true;
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            StartGesture(e, false);
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            StartGesture(e, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point pos = e.GetPosition(this);
            UpdatePointer(pos, PlotRect());
            if (!_pressPending) return;
            bool pressed = _zoomDrag ? e.RightButton == MouseButtonState.Pressed : e.LeftButton == MouseButtonState.Pressed;
            if (!pressed) { CancelGesture(); return; }
            double dx = pos.X - _pressX, dy = pos.Y - _pressY;
            if (!NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy)) return;
            if (!_dragging && (Math.Abs(dx) > DragThreshold || Math.Abs(dy) > DragThreshold)) _dragging = true;
            if (_dragging && _activeCursor != CursorTarget.None)
            {
                MoveCursor(pos);
                e.Handled = true;
                return;
            }
            if (_dragging)
            {
                NativeViewport next;
                NativeLaneWindow laneNext = _pressLanes;
                // Digital levels are never a navigation axis, even for one
                // visible row or while all rows are hidden.
                bool digital = IsDigital;
                bool hasLanes = HasLaneWindow;
                bool ok;
                if (_zoomDrag)
                {
                    // Match SimpleLineChart: right = X in, up = Y in. Always
                    // evaluate against the press-time view to avoid drift.
                    double factorX = Math.Exp(Math.Max(-20.0, Math.Min(20.0, -dx / 240.0)));
                    double factorY = Math.Exp(Math.Max(-20.0, Math.Min(20.0, dy / 240.0)));
                    double ax = (_pressX - _pressPlot.Left) / _pressPlot.Width;
                    double ayTop = (_pressY - _pressPlot.Top) / _pressPlot.Height;
                    ok = NativeGestureMath.TryZoom(_pressView, _fit, ax, 1.0 - ayTop,
                        factorX, digital ? 1.0 : factorY, out next);
                    if (hasLanes) ok = ok && _pressLanes.TryZoom(_geometry.Count, ayTop, factorY, out laneNext);
                }
                else
                {
                    double shiftX = -dx / _pressPlot.Width * _pressView.XSpan;
                    double shiftY = dy / _pressPlot.Height * _pressView.YSpan;
                    ok = NativeGestureMath.TryPan(_pressView, _fit, shiftX, digital ? 0.0 : shiftY, out next);
                    if (hasLanes) ok = ok && _pressLanes.TryPan(_geometry.Count,
                        -dy / _pressPlot.Height * _pressLanes.Span, out laneNext);
                }
                if (ok)
                {
                    bool sameView = next.XMin == _view.XMin && next.XMax == _view.XMax
                        && next.YMin == _view.YMin && next.YMax == _view.YMax;
                    bool sameLanes = !hasLanes || (laneNext.Start == _laneWindow.Start && laneNext.Span == _laneWindow.Span);
                    if (sameView && sameLanes) RefuseNavigation("At navigation limit; view unchanged.");
                    else if (sameView && hasLanes)
                    {
                        // A row-only move needs no trace re-projection.
                        _laneWindow = laneNext;
                        _navigationMessage = _zoomDrag ? "Drag zoom." : "View moved.";
                        InvalidateVisual(); NotifyViewportChanged();
                    }
                    else TryApplyView(next, _zoomDrag ? "Drag zoom." : "View moved.",
                        hasLanes ? laneNext : (NativeLaneWindow?)null);
                    // Y tick text can change the plot gutter. Rebase the
                    // crosshair against the new rectangle, not the old one.
                    UpdatePointer(pos, PlotRect());
                }
                else RefuseNavigation("Gesture exceeds safe limits; previous view kept.");
            }
            e.Handled = true;
        }

        private void FinishGesture(MouseButtonEventArgs e, bool zoom)
        {
            if (!_pressPending || _zoomDrag != zoom) return;
            CancelGesture();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            FinishGesture(e, false);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            FinishGesture(e, true);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            ClearPointer();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            CancelGesture();
            ClearPointer(); // a cached plot-relative point is no longer a current cursor position
            if (_dense != null && _denseGeometry != null)
            {
                int bins = DenseBinsFor(_view);
                if (bins != _denseGeometry.BucketSummary.BinCount)
                {
                    NativeDenseView next = NativeDenseView.Build(_dense, _view, bins);
                    PublishDenseView(_view, next);
                }
            }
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
            _activeCursor = CursorTarget.None;
            _snapSeries = -1;
            base.OnLostMouseCapture(e);
        }

        private static Brush BrushOf(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Pen DashedPen(byte r, byte g, byte b)
        {
            var pen = new Pen(BrushOf(r, g, b), 1.5) { DashStyle = DashStyles.Dash };
            pen.Freeze();
            return pen;
        }

        private static Pen PenOf(byte r, byte g, byte b, double thickness)
        {
            var pen = new Pen(BrushOf(r, g, b), thickness);
            pen.Freeze();
            return pen;
        }
    }
}
