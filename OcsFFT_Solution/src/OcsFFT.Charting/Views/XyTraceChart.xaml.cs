// =====================================================================
// ENF OcsFFT — Charting / Views / XyTraceChart.xaml.cs
// ---------------------------------------------------------------------------
// SL-3 (R218 / R181): the XY/Lissajous view's chart facade — one trace of
// y-versus-x pairs (Signal 1 / AO1 on X, Signal 2 / AO2 on Y).
// R181: Unified workbench mouse ergonomics (Left-drag = 2D Pan, Right-drag =
// 2D cursor-anchored Zoom In/Out, Shift+Left-drag = RubberBand box zoom,
// Wheel = Zoom, Double-click = Fit) + 12% X/Y visual margin headroom.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Axes;
using SciChart.Data.Model;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class XyTraceChart : UserControl
    {
        private bool _trailBegun;
        private bool _dragActive;
        private bool _dragZoom;
        private MouseButton _dragButton;
        private Point _dragStartPt;
        private double _dragStartX0;
        private double _dragStartX1;
        private double _dragStartY0;
        private double _dragStartY1;
        private double _dragAnchorX;
        private double _dragAnchorY;

        /// <summary>S10b-05 (the V2 audit's XY item, R45): the append batch
        /// cap — a monster Append handed SciChart one unbounded array per
        /// call (the report asks &lt;= 4096 pairs per call).</summary>
        private const int AppendBatch = 4096;

        public XyTraceChart()
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();

            var xa = (NumericAxis)Chart.XAxis;
            var ya = (NumericAxis)Chart.YAxis;
            xa.GrowBy = new DoubleRange(0.12, 0.12);
            ya.GrowBy = new DoubleRange(0.12, 0.12);

            Chart.PreviewMouseWheel += delegate { SetAxisAutoRange(false, false); };
            Chart.PreviewMouseDown += OnSurfaceMouseDown;
            Chart.PreviewMouseMove += OnSurfaceMouseMove;
            Chart.PreviewMouseUp += OnSurfaceMouseUp;
            Chart.LostMouseCapture += delegate { _dragActive = false; };

            var group = Chart.ChartModifier as ModifierGroup;
            if (group != null)
            {
                for (int i = 0; i < group.ChildModifiers.Count; i++)
                {
                    var rb = group.ChildModifiers[i] as RubberBandXyZoomModifier;
                    if (rb != null) rb.IsEnabled = false;
                }
                group.ChildModifiers.Add(new ZoomExtentsModifier());
            }
        }

        private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            var group = Chart.ChartModifier as ModifierGroup;
            if (group != null)
            {
                for (int i = 0; i < group.ChildModifiers.Count; i++)
                {
                    var rb = group.ChildModifiers[i] as RubberBandXyZoomModifier;
                    if (rb != null) rb.IsEnabled = shift && !ctrl;
                }
            }
            if (e.ChangedButton == MouseButton.Left && shift && !ctrl)
            {
                SetAxisAutoRange(false, false);
                return;
            }
            if (e.ChangedButton == MouseButton.Left && !ctrl && e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left
                && e.ChangedButton != MouseButton.Right
                && e.ChangedButton != MouseButton.Middle)
            {
                return;
            }
            double x0;
            double x1;
            double y0;
            double y1;
            if (!TryGetAxisRanges(out x0, out x1, out y0, out y1)) return;

            Point grab = e.GetPosition(Chart);
            _dragActive = true;
            _dragZoom = e.ChangedButton == MouseButton.Right || ctrl;
            _dragButton = e.ChangedButton;
            _dragStartPt = grab;
            _dragStartX0 = x0;
            _dragStartX1 = x1;
            _dragStartY0 = y0;
            _dragStartY1 = y1;
            double w = Math.Max(40.0, Chart.ActualWidth - 48.0);
            double h = Math.Max(40.0, Chart.ActualHeight - 32.0);
            double fx = Math.Max(0.0, Math.Min(1.0, (grab.X - 40.0) / w));
            double fy = Math.Max(0.0, Math.Min(1.0, 1.0 - (grab.Y / h)));
            _dragAnchorX = x0 + fx * (x1 - x0);
            _dragAnchorY = y0 + fy * (y1 - y0);
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragActive) return;
            bool stillPressed = (_dragButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
                || (_dragButton == MouseButton.Right && e.RightButton == MouseButtonState.Pressed)
                || (_dragButton == MouseButton.Middle && e.MiddleButton == MouseButtonState.Pressed);
            if (!stillPressed)
            {
                _dragActive = false;
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
                return;
            }
            Point now = e.GetPosition(Chart);
            double dx = now.X - _dragStartPt.X;
            double dy = now.Y - _dragStartPt.Y;
            if (Math.Abs(dx) < 1.5 && Math.Abs(dy) < 1.5) return;

            double xSpan = _dragStartX1 - _dragStartX0;
            double ySpan = _dragStartY1 - _dragStartY0;
            if (xSpan <= 0.0 || ySpan <= 0.0) return;

            SetAxisAutoRange(false, false);
            var xa = (NumericAxis)Chart.XAxis;
            var ya = (NumericAxis)Chart.YAxis;
            if (_dragZoom)
            {
                double xFactor = Math.Exp(-dx / 240.0);
                double yFactor = Math.Exp(dy / 240.0);
                double nxSpan = Math.Max(1e-9, Math.Min(1e6, xSpan * xFactor));
                double nySpan = Math.Max(1e-9, Math.Min(1e6, ySpan * yFactor));
                double fx = (_dragAnchorX - _dragStartX0) / xSpan;
                double fy = (_dragAnchorY - _dragStartY0) / ySpan;
                xa.VisibleRange = new DoubleRange(_dragAnchorX - fx * nxSpan, _dragAnchorX + (1.0 - fx) * nxSpan);
                ya.VisibleRange = new DoubleRange(_dragAnchorY - fy * nySpan, _dragAnchorY + (1.0 - fy) * nySpan);
            }
            else
            {
                double w = Math.Max(40.0, Chart.ActualWidth - 48.0);
                double h = Math.Max(40.0, Chart.ActualHeight - 32.0);
                double shiftX = -dx / w * xSpan;
                double shiftY = dy / h * ySpan;
                xa.VisibleRange = new DoubleRange(_dragStartX0 + shiftX, _dragStartX1 + shiftX);
                ya.VisibleRange = new DoubleRange(_dragStartY0 + shiftY, _dragStartY1 + shiftY);
            }
            e.Handled = true;
        }

        private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragActive || e.ChangedButton != _dragButton) return;
            _dragActive = false;
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            e.Handled = true;
        }

        private bool TryGetAxisRanges(out double x0, out double x1, out double y0, out double y1)
        {
            x0 = 0.0;
            x1 = 0.0;
            y0 = 0.0;
            y1 = 0.0;
            var xa = Chart.XAxis as NumericAxis;
            var ya = Chart.YAxis as NumericAxis;
            if (xa == null || ya == null || xa.VisibleRange == null || ya.VisibleRange == null) return false;
            x0 = Convert.ToDouble(xa.VisibleRange.Min, CultureInfo.InvariantCulture);
            x1 = Convert.ToDouble(xa.VisibleRange.Max, CultureInfo.InvariantCulture);
            y0 = Convert.ToDouble(ya.VisibleRange.Min, CultureInfo.InvariantCulture);
            y1 = Convert.ToDouble(ya.VisibleRange.Max, CultureInfo.InvariantCulture);
            return x1 > x0 && y1 > y0;
        }

        /// <summary>Title the axes and route both through the SI tick
        /// provider (the constitution's standard-units law).</summary>
        public void SetAxisTitles(string xTitle, string yTitle)
        {
            var xa = (NumericAxis)Chart.XAxis;
            var ya = (NumericAxis)Chart.YAxis;
            if (xTitle != null) xa.AxisTitle = xTitle;
            if (yTitle != null) ya.AxisTitle = yTitle;
            xa.LabelProvider = new EngineeringLabelProvider(AxisTickStyle.Si);
            ya.LabelProvider = new EngineeringLabelProvider(AxisTickStyle.Si);
        }

        /// <summary>Replace the trace with a static pair set (the preview
        /// path). Stride-picked down to maxPoints when the set is huge —
        /// the figure's shape survives; the streaming path (BeginTrail +
        /// AppendTrail) never decimates.</summary>
        public void SetTrace(double[] xs, double[] ys, int maxPoints)
        {
            CheckPair(xs, ys);
            if (maxPoints < 16) maxPoints = 16;
            int n = xs.Length;
            int stride = Math.Max(1, (int)Math.Ceiling((double)n / maxPoints));
            int drawn = (n + stride - 1) / stride;
            var px = new double[drawn];
            var py = new double[drawn];
            for (int i = 0; i < drawn; i++)
            {
                double sx = xs[i * stride];
                double sy = ys[i * stride];
                px[i] = double.IsInfinity(sx) ? double.NaN : sx;
                py[i] = double.IsInfinity(sy) ? double.NaN : sy;
            }
            SetAxisAutoRange(true, true);
            var series = new XyDataSeries<double, double> { AcceptsUnsortedData = true };
            series.Append(px, py);
            Trace.DataSeries = series;
            _trailBegun = false;
        }

        /// <summary>Switch to streaming: the trace becomes a FIFO of the
        /// given capacity (the live Lissajous trail). Call before
        /// AppendTrail.</summary>
        public void BeginTrail(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            SetAxisAutoRange(true, true);
            var series = new XyDataSeries<double, double>
            {
                FifoCapacity = fifoCapacity,
                AcceptsUnsortedData = true
            };
            Trace.DataSeries = series;
            _trailBegun = true;
        }

        /// <summary>Append streaming pairs (the play tick). Lazily begins
        /// a default trail when nobody called BeginTrail.</summary>
        public void AppendTrail(double[] xs, double[] ys)
        {
            CheckPair(xs, ys);
            if (xs.Length == 0) return;
            if (!_trailBegun) BeginTrail(20000);
            var series = Trace.DataSeries as XyDataSeries<double, double>;
            if (series == null)
            {
                BeginTrail(20000);
                series = Trace.DataSeries as XyDataSeries<double, double>;
            }
            for (int i = 0; i < xs.Length; i += AppendBatch)
            {
                int take = Math.Min(AppendBatch, xs.Length - i);
                var bx = new double[take];
                var by = new double[take];
                for (int j = 0; j < take; j++)
                {
                    double x = xs[i + j];
                    double y = ys[i + j];
                    bx[j] = double.IsInfinity(x) ? double.NaN : x;
                    by[j] = double.IsInfinity(y) ? double.NaN : y;
                }
                series.Append(bx, by);
            }
        }

        /// <summary>Empty the trace.</summary>
        public void ClearTrace()
        {
            Trace.DataSeries = null;
            _trailBegun = false;
        }

        /// <summary>Fit all data again (resume auto-range).</summary>
        public void ZoomExtents()
        {
            SetAxisAutoRange(true, true);
        }

        private void SetAxisAutoRange(bool xAxis, bool yAxis)
        {
            AutoRange xMode = xAxis ? AutoRange.Always : AutoRange.Never;
            AutoRange yMode = yAxis ? AutoRange.Always : AutoRange.Never;
            ((NumericAxis)Chart.XAxis).AutoRange = xMode;
            ((NumericAxis)Chart.YAxis).AutoRange = yMode;
        }

        private static void CheckPair(double[] xs, double[] ys)
        {
            if (xs == null || ys == null)
            {
                throw new ArgumentException("The XY trace needs both the X and the Y arrays.");
            }
            if (xs.Length != ys.Length)
            {
                throw new ArgumentException("The XY trace needs equal-length arrays (got " +
                    xs.Length.ToString(CultureInfo.InvariantCulture) +
                    " and " +
                    ys.Length.ToString(CultureInfo.InvariantCulture) + ").");
            }
        }
    }
}
