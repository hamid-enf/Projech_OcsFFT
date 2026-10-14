// =====================================================================
// ENF OcsFFT — Charting / Views / XyTraceChart.xaml.cs
// ---------------------------------------------------------------------------
// SL-3 (R218): the XY/Lissajous view's chart facade — one trace of
// y-versus-x pairs (the lab plots AO2 on Y against AO1 on X). Built on
// the same verified v8 API surface as SimpleLineChart: XyDataSeries
// (optional FIFO), FastLineRenderableSeries, NumericAxis titles +
// EngineeringLabelProvider ticks, the R198 sticky-zoom pattern (the
// first user input takes the view — auto-range off; double-click fits).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SciChart.Charting;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class XyTraceChart : UserControl
    {
        private bool _trailBegun;

        /// <summary>S10b-05 (the V2 audit's XY item, R45): the append batch
        /// cap — a monster Append handed SciChart one unbounded array per
        /// call (the report asks <= 4096 pairs per call).</summary>
        private const int AppendBatch = 4096;

        public XyTraceChart()
        {
            InitializeComponent();

            // R198's sticky pattern, built in: the first user zoom input
            // (wheel / rubber band) switches both axes off auto-range so
            // the view STICKS.
            Chart.MouseWheel += delegate { SetAxisAutoRange(false, false); };
            Chart.PreviewMouseLeftButtonDown += delegate
            {
                SetAxisAutoRange(false, false);
            };
            var group = Chart.ChartModifier as ModifierGroup;
            if (group != null)
            {
                // double-click = fit (the bench affordance)
                group.ChildModifiers.Add(new ZoomExtentsModifier());
            }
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
                // S10b-05 (R45, the S9-04 family twin): ±Inf breaks the
                // axis's auto-ranging raw at the series — NaN is the
                // honest break (a gap in the line)
                double sx = xs[i * stride];
                double sy = ys[i * stride];
                px[i] = double.IsInfinity(sx) ? double.NaN : sx;
                py[i] = double.IsInfinity(sy) ? double.NaN : sy;
            }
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
            // S10b-05 (the V2 audit's XY item, R45): the append rides in
            // batches of <= AppendBatch pairs (a monster play tick handed
            // SciChart one unbounded array per call), and ±Inf seams to
            // NaN per coordinate — ±Inf breaks AcceptsUnsortedData's
            // auto-ranging (the S9-04 family disease), NaN is the honest
            // break (a gap in the trail). The pairs themselves are never
            // decimated (the streaming path's own contract).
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
                    xs.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    " and " +
                    ys.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
        }
    }
}
