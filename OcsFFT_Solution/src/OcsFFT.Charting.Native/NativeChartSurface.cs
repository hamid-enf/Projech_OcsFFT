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
        private bool _dragging;
        private double _lastDragX;

        private static readonly Brush Back = BrushOf(0x15, 0x1B, 0x25);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush TextBrush = BrushOf(0xB8, 0xC4, 0xD4);
        private static readonly Pen GridPen = PenOf(0x2D, 0x3B, 0x4D, 1.0);
        private static readonly Pen BorderPen = PenOf(0x54, 0x67, 0x7C, 1.0);
        private static readonly Pen AnalogPen = PenOf(0x57, 0xD5, 0xEC, 1.5);
        private static readonly Pen DigitalPen = PenOf(0xEC, 0xB0, 0x5D, 1.5);

        public event EventHandler ViewportChanged;
        public NativeViewport Viewport { get { return _view; } }
        public int DisplaySegmentCount { get { return _segments.Count; } }

        public NativeChartSurface()
        {
            MinHeight = 220;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            Cursor = Cursors.Cross;
            ToolTip = "Mouse wheel: zoom time. Left drag: pan time. Fit restores the full synthetic record.";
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
            _trace = trace;
            _fit = fit;
            PublishView(fit, next);
        }

        public void Fit()
        {
            if (_trace != null) ApplyView(_fit);
        }

        private void ApplyView(NativeViewport view)
        {
            // Construct before publishing: an invalid calculation cannot leave
            // the visible state and geometry describing different ranges.
            List<NativeSegment> next = NativeProjection.Build(_trace, view);
            PublishView(view, next);
        }

        private void PublishView(NativeViewport view, List<NativeSegment> next)
        {
            _view = view;
            _segments = next;
            InvalidateVisual();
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

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect plot = PlotRect();
            Point pos = e.GetPosition(this);
            if (_trace == null || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;
            double anchor = (pos.X - plot.Left) / plot.Width;
            NativeViewport next;
            if (NativeNavigation.TryZoomX(_view, _fit.XMin, _fit.XMax, anchor,
                e.Delta > 0 ? 0.8 : 1.25, out next)) ApplyView(next);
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
                _dragging = true;
                _lastDragX = pos.X;
                e.Handled = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
            Rect plot = PlotRect();
            if (plot.IsEmpty) return;
            double x = e.GetPosition(this).X;
            double shift = -((x - _lastDragX) / plot.Width) * _view.XSpan;
            _lastDragX = x;
            NativeViewport next;
            if (NativeNavigation.TryPanX(_view, _fit.XMin, _fit.XMax, shift, out next)) ApplyView(next);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_dragging) return;
            _dragging = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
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
