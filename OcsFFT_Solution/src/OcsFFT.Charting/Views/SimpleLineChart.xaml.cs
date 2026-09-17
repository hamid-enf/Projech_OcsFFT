// =====================================================================
// ENF OcsFFT — Charting / Views / SimpleLineChart.xaml.cs
// ---------------------------------------------------------------------------
// Reusable chart façade. Consumers (Signal Lab, scope views) never touch
// SciChart: they call SetLineData / BeginStream / AppendStream / ClearAll.
// This keeps the single-SciChart-boundary rule intact and pins the whole
// SDK surface to the verified API set.
//
// Display decimation: when a static view gets more samples than
// maxPoints, an evenly-spaced stride subset is drawn (standard rendering
// practice — the DATA is never modified, only the drawn subset).
// =====================================================================

using System;
using System.Windows.Media;
using System.Windows.Controls;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleLineChart : UserControl
    {
        private readonly FastLineRenderableSeries[] _lines;
        private readonly long[] _streamPosition;
        private bool _streaming;

        public const int LineCount = 4;

        public SimpleLineChart()
        {
            InitializeComponent();
            _lines = new[] { Line0, Line1, Line2, Line3 };
            _streamPosition = new long[LineCount];
        }

        // ------------------------------------------------------------------
        // Static mode
        // ------------------------------------------------------------------
        /// <summary>
        /// Replace the data of one line (static view). Samples are spaced at
        /// 1 / sampleRateHz seconds starting at t=0; decimated to maxPoints.
        /// </summary>
        public void SetLineData(int line, double[] samples, double sampleRateHz, int maxPoints)
        {
            SetLineData(line, samples, sampleRateHz, 0.0, maxPoints);
        }

        /// <summary>
        /// Replace the data of one line (static view) with an explicit
        /// time-axis origin (trigger-centred views: pass
        /// t0 = -preTrigger / sampleRateHz so the trigger sample is t=0).
        /// </summary>
        public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            CheckLine(line);
            if (samples == null) throw new ArgumentNullException("samples");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            int stride = Math.Max(1, (int)Math.Ceiling((double)samples.Length / Math.Max(1, maxPoints)));
            int drawn = (samples.Length + stride - 1) / stride;

            var series = new XyDataSeries<double, double>();
            double[] x = new double[drawn];
            double[] y = new double[drawn];
            for (int i = 0; i < drawn; i++)
            {
                int index = i * stride;
                x[i] = t0Seconds + index / sampleRateHz;
                y[i] = samples[index];
            }
            series.Append(x, y);
            _lines[line].DataSeries = series;
        }

        // ------------------------------------------------------------------
        // Stream mode
        // ------------------------------------------------------------------
        /// <summary>
        /// Switch to streaming: every line's series becomes a FIFO buffer of
        /// the given capacity. Call before AppendStream.
        /// </summary>
        public void BeginStream(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            for (int i = 0; i < LineCount; i++)
            {
                _streamPosition[i] = 0;
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = fifoCapacity
                };
                _lines[i].DataSeries = series;
            }
            _streaming = true;
        }

        /// <summary>Append streaming samples to one line (time axis = absolute sample time).</summary>
        public void AppendStream(int line, double[] samples, double sampleRateHz)
        {
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            var series = _lines[line].DataSeries as XyDataSeries<double, double>;
            if (series == null)
            {
                BeginStream(100000);
                series = (XyDataSeries<double, double>)_lines[line].DataSeries;
            }

            double t0 = _streamPosition[line] / sampleRateHz;
            double dt = 1.0 / sampleRateHz;
            double[] x = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                x[i] = t0 + i * dt;
            }
            series.Append(x, samples);
            _streamPosition[line] += samples.Length;
        }

        /// <summary>Leave stream mode (lines keep their last data until replaced/cleared).</summary>
        public void EndStream()
        {
            _streaming = false;
        }

        /// <summary>True while in stream mode.</summary>
        public bool IsStreaming
        {
            get { return _streaming; }
        }

        /// <summary>Detach one line's data (that line goes blank; the others keep theirs).</summary>
        public void ClearLine(int line)
        {
            CheckLine(line);
            _lines[line].DataSeries = null;
        }

        /// <summary>Detach all data (chart goes blank; nothing is retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                _lines[i].DataSeries = null;
                _streamPosition[i] = 0;
            }
            _streaming = false;
        }

        // ------------------------------------------------------------------
        // Annotations (stage 3.8): point + region markers. API verified
        // against the shipped v8 XML docs: VerticalLineAnnotation /
        // TextAnnotation, AnnotationBase.X1/Y1/CoordinateMode,
        // LineAnnotationBase.Stroke/StrokeThickness/StrokeDashArray,
        // AnchorPointAnnotation anchors, ISciChartSurface.Annotations.
        // CoordinateMode.RelativeY = X in data seconds, Y a 0..1 viewport
        // fraction (labels pinned near the top regardless of Y range).
        // ------------------------------------------------------------------
        private static readonly SolidColorBrush MarkerLineBrush = CreateFrozen(0xD8, 0xD8, 0xDC);
        private static readonly SolidColorBrush MarkerRegionBrush = CreateFrozen(0xFF, 0x7A, 0x00);
        private static readonly SolidColorBrush MarkerTextBrush = CreateFrozen(0xE8, 0xE8, 0xEC);

        private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Draw point markers: one dashed vertical line per time position
        /// with its label pinned near the top of the viewport. ADDITIVE —
        /// call <see cref="ClearMarkers"/> first for a clean slate.
        /// </summary>
        public void SetPointMarkers(double[] times, string[] labels)
        {
            if (times == null || labels == null) throw new ArgumentNullException("times");
            if (times.Length != labels.Length)
            {
                throw new ArgumentException("times/labels must have equal length.");
            }
            for (int i = 0; i < times.Length; i++)
            {
                Chart.Annotations.Add(new VerticalLineAnnotation
                {
                    X1 = times[i],
                    Stroke = MarkerLineBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                });
                Chart.Annotations.Add(new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = times[i],
                    Y1 = 0.02,
                    Text = labels[i] ?? "",
                    Foreground = MarkerTextBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                });
            }
        }

        /// <summary>
        /// Draw region markers: dashed orange lines at start/end plus the
        /// label centred above the middle of the region.
        /// </summary>
        public void SetRegionMarkers(double[] starts, double[] ends, string[] labels)
        {
            if (starts == null || ends == null || labels == null) throw new ArgumentNullException("starts");
            if (starts.Length != ends.Length || starts.Length != labels.Length)
            {
                throw new ArgumentException("starts/ends/labels must have equal length.");
            }
            for (int i = 0; i < starts.Length; i++)
            {
                Chart.Annotations.Add(new VerticalLineAnnotation
                {
                    X1 = starts[i],
                    Stroke = MarkerRegionBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 2, 3 }
                });
                Chart.Annotations.Add(new VerticalLineAnnotation
                {
                    X1 = ends[i],
                    Stroke = MarkerRegionBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 2, 3 }
                });
                Chart.Annotations.Add(new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = 0.5 * (starts[i] + ends[i]),
                    Y1 = 0.02,
                    Text = labels[i] ?? "",
                    Foreground = MarkerRegionBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                });
            }
        }

        /// <summary>Remove every annotation from the chart.</summary>
        public void ClearMarkers()
        {
            Chart.Annotations.Clear();
        }

        /// <summary>
        /// Toggle axis auto-ranging (off = manual/zoomed). Named
        /// "AutoRangeEnabled" — a member named AutoRange would shadow the
        /// SciChart AutoRange enum inside this class (CS0154 trap).
        /// </summary>
        public bool AutoRangeEnabled
        {
            get { return _autoRangeEnabled; }
            set
            {
                _autoRangeEnabled = value;
                AutoRange mode = value ? AutoRange.Always : AutoRange.Never;
                ((NumericAxis)Chart.XAxis).AutoRange = mode;
                ((NumericAxis)Chart.YAxis).AutoRange = mode;
            }
        }

        private bool _autoRangeEnabled = true;

        /// <summary>
        /// Independent auto-range control per axis (rolling scopes want
        /// X auto + Y pinned to the graticule). AutoRangeEnabled keeps
        /// toggling both for existing callers.
        /// </summary>
        public void SetAxisAutoRange(bool xAxis, bool yAxis)
        {
            _autoRangeEnabled = xAxis && yAxis;
            AutoRange xMode = xAxis ? AutoRange.Always : AutoRange.Never;
            AutoRange yMode = yAxis ? AutoRange.Always : AutoRange.Never;
            ((NumericAxis)Chart.XAxis).AutoRange = xMode;
            ((NumericAxis)Chart.YAxis).AutoRange = yMode;
        }

        /// <summary>Pin the X axis to a fixed range (turn X auto-range off first).</summary>
        public void SetXRange(double min, double max)
        {
            if (max <= min) throw new ArgumentOutOfRangeException("max");
            ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(min, max);
        }

        /// <summary>Pin the Y axis to a fixed range (turn Y auto-range off first).</summary>
        public void SetYRange(double min, double max)
        {
            if (max <= min) throw new ArgumentOutOfRangeException("max");
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(min, max);
        }

        private void CheckLine(int line)
        {
            if (line < 0 || line >= LineCount)
            {
                throw new ArgumentOutOfRangeException("line", "Line index must be 0.." + (LineCount - 1) + ".");
            }
        }
    }
}
