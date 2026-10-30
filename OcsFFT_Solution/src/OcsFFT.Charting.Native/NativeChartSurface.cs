// ENF Chart Lab — experimental WPF surface. No SciChart dependency.
// WPF chooses its platform rendering path; no dedicated GPU is required by
// this control. This is not a production renderer or performance claim.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeChartSurface : FrameworkElement
    {
        private NativeTrace _trace;
        private NativeViewport _view;
        private NativeViewport _fit;
        private List<NativeSegment> _segments = new List<NativeSegment>();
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
        private static readonly Brush TextBrush = BrushOf(0xB8, 0xC4, 0xD4);
        private static readonly Pen GridPen = PenOf(0x2D, 0x3B, 0x4D, 1.0);
        private static readonly Pen BorderPen = PenOf(0x54, 0x67, 0x7C, 1.0);
        private static readonly Pen AnalogPen = PenOf(0x57, 0xD5, 0xEC, 1.5);
        private static readonly Pen DigitalPen = PenOf(0xEC, 0xB0, 0x5D, 1.5);
        private static readonly Pen PointerPen = PenOf(0x99, 0xA9, 0xBB, 1.0);

        public event EventHandler ViewportChanged;
        public event EventHandler PointerChanged;
        public NativeViewport Viewport { get { return _view; } }
        public int DisplaySegmentCount { get { return _segments.Count; } }
        public string NavigationMessage { get { return _navigationMessage; } }
        public bool IsFullView
        {
            get
            {
                return _trace != null && _view.XMin == _fit.XMin && _view.XMax == _fit.XMax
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

        /// <summary>Only a validated immutable display snapshot is accepted.
        /// The original acquisition/measurement data is not owned or changed.</summary>
        public void SetTrace(NativeTrace trace, double yMin, double yMax)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            NativeViewport fit;
            if (!NativeViewport.TryCreate(trace.XAt(0), trace.XAt(trace.Count - 1), yMin, yMax, out fit))
                throw new ArgumentException("Invalid view for chart laboratory.");
            List<NativeSegment> next = NativeProjection.Build(trace, fit);
            if (_pressPending)
            {
                _pressPending = false;
                _dragging = false;
                ReleaseMouseCapture();
            }
            _trace = trace;
            _fit = fit;
            _navigationMessage = "Full range loaded.";
            PublishView(fit, next);
        }

        public void Fit()
        {
            if (_trace != null) TryApplyView(_fit, "Fit: full range restored.");
        }

        // Explicit buttons do not depend on wheel, pointer hit-testing or capture.
        public bool ZoomIn() { return ZoomAt(0.5, 0.5); }
        public bool ZoomOut() { return ZoomAt(0.5, 2.0); }
        public bool PanLeft() { return _trace != null && PanBy(-_view.XSpan * 0.25); }
        public bool PanRight() { return _trace != null && PanBy(_view.XSpan * 0.25); }

        /// <summary>Pointer position in viewport coordinates, NOT a sampled or
        /// interpolated trace value and NOT a measurement.</summary>
        public bool TryGetPointer(out double x, out double y)
        {
            x = double.NaN;
            y = double.NaN;
            if (!_hasPointer || _trace == null || PlotRect().IsEmpty) return false;
            x = _view.XMin + _pointerXFraction * _view.XSpan;
            y = _view.YMax - _pointerYFraction * _view.YSpan;
            return NativeTrace.IsFinite(x) && NativeTrace.IsFinite(y);
        }

        private bool ZoomAt(double anchor, double factor)
        {
            if (_trace == null) return false;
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
            if (_trace == null) return false;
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
            List<NativeSegment> next;
            try { next = NativeProjection.Build(_trace, view); }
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

        private void PublishView(NativeViewport view, List<NativeSegment> next)
        {
            _view = view;
            _segments = next;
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
            if (plot.IsEmpty || _trace == null) return;
            dc.DrawRectangle(PlotBack, BorderPen, plot);
            for (int i = 1; i < 10; i++)
            {
                double x = plot.Left + plot.Width * i / 10.0;
                dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            }
            for (int i = 1; i < 4; i++)
            {
                double y = plot.Top + plot.Height * i / 4.0;
                dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            }

            dc.PushClip(new RectangleGeometry(plot));
            Pen tracePen = _trace.Mode == NativeTraceMode.DigitalStep ? DigitalPen : AnalogPen;
            foreach (NativeSegment segment in _segments)
            {
                dc.DrawLine(tracePen,
                    new Point(plot.Left + segment.X0 * plot.Width, plot.Bottom - segment.Y0 * plot.Height),
                    new Point(plot.Left + segment.X1 * plot.Width, plot.Bottom - segment.Y1 * plot.Height));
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
                    new Point(plot.Left + fraction * plot.Width - 12, plot.Bottom + 5), dpi);
                DrawLabel(dc, (_view.YMin + _view.YSpan * fraction).ToString("0.##", CultureInfo.InvariantCulture),
                    new Point(3, plot.Bottom - fraction * plot.Height - 7), dpi);
            }
        }

        private static void DrawLabel(DrawingContext dc, string text, Point point, double dpi)
        {
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, TextBrush, dpi);
            dc.DrawText(label, point);
        }

        private Rect PlotRect()
        {
            double width = ActualWidth - 62.0, height = ActualHeight - 42.0;
            return width <= 0.0 || height <= 0.0 ? Rect.Empty : new Rect(50, 10, width, height);
        }

        private void UpdatePointer(Point pos, Rect plot)
        {
            bool hasPointer = _trace != null && !plot.IsEmpty && plot.Contains(pos);
            if (hasPointer)
            {
                _pointerXFraction = (pos.X - plot.Left) / plot.Width;
                _pointerYFraction = (pos.Y - plot.Top) / plot.Height;
            }
            if (hasPointer || _hasPointer)
            {
                _hasPointer = hasPointer;
                InvalidateVisual();
                EventHandler changed = PointerChanged;
                if (changed != null) changed(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_trace == null || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;
            ZoomAt((pos.X - plot.Left) / plot.Width, e.Delta > 0 ? 0.8 : 1.25);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_trace == null || plot.IsEmpty || !plot.Contains(pos)) return;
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
            if (_trace == null || _pressPending || plot.IsEmpty || !plot.Contains(pos)) return;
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
