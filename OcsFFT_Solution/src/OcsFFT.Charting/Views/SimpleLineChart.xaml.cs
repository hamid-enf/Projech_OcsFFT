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
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using SciChart.Charting;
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
        // Parametric X-Y mode (stage 4.5): plot one line as (x, y) pairs —
        // the X axis becomes the X channel's value (Lissajous). Decimation
        // happens in Core (XyFrame keeps the pairs in lockstep); this
        // method only plots what it is given.
        // ------------------------------------------------------------------
        /// <summary>
        /// Replace one line's data with explicit (x, y) pairs (X-Y mode).
        /// xs and ys must have equal length.
        /// </summary>
        public void SetParametricData(int line, double[] xs, double[] ys)
        {
            CheckLine(line);
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length)
            {
                throw new ArgumentException("X-Y arrays must have equal length.");
            }
            var series = new XyDataSeries<double, double>
            {
                // X-Y (Lissajous) pairs are inherently UNSORTED in X — the
                // x value oscillates with the X channel. Without this flag
                // SciChart rejects the append outright (the R48 hands-on
                // error). Verified API: DataSeries.AcceptsUnsortedData
                // (shipped v8 XML docs). Point counts here are decimated
                // (XyFrame), so the unsorted penalty is bounded.
                AcceptsUnsortedData = true
            };
            if (xs.Length > 0)
            {
                series.Append(xs, ys);
            }
            _lines[line].DataSeries = series;
            _streaming = false;
            _streamPosition[line] = 0;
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

        // ------------------------------------------------------------------
        // Cursors (stage 4.4): draggable A/B vertical (time) and C/D
        // horizontal (voltage) lines. API verified against the shipped v8
        // XML docs: HorizontalLineAnnotation, AnnotationBase.IsEditable,
        // DragDirections + XyDirection.X/YDirection, X1Property/Y1Property
        // as DependencyProperties (move detection via
        // DependencyPropertyDescriptor.AddValueChanged), and
        // AnnotationCoordinateMode.RelativeX (labels pinned at the left
        // edge regardless of X range). A/B labels are pinned at the top
        // like the stage-3.8 markers and follow their lines.
        // ------------------------------------------------------------------
        private static readonly SolidColorBrush CursorTimeBrush = CreateFrozen(0xFF, 0xC8, 0x20);  // amber
        private static readonly SolidColorBrush CursorVoltBrush = CreateFrozen(0xB4, 0x8C, 0xFF); // violet

        private VerticalLineAnnotation _cursorLineA, _cursorLineB;
        private HorizontalLineAnnotation _cursorLineC, _cursorLineD;
        private TextAnnotation _cursorLabelA, _cursorLabelB, _cursorLabelC, _cursorLabelD;
        private readonly List<DependencyPropertyDescriptor> _cursorWatchers = new List<DependencyPropertyDescriptor>();
        private readonly List<AnnotationBase> _cursorWatched = new List<AnnotationBase>();

        /// <summary>Raised whenever a cursor line moves (drag or code).</summary>
        public event EventHandler CursorMoved;

        /// <summary>
        /// Show/hide the cursor pairs. Vertical lines sit at timeA/timeB
        /// (X axis = data seconds); horizontal lines at voltageC/voltageD.
        /// Calling with both flags false removes every cursor annotation.
        /// </summary>
        public void SetCursors(bool vertical, bool horizontal,
            double timeA, double timeB, double voltageC, double voltageD)
        {
            RemoveCursors();
            if (vertical)
            {
                _cursorLineA = new VerticalLineAnnotation
                {
                    X1 = timeA,
                    Stroke = CursorTimeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.XDirection
                };
                Chart.Annotations.Add(_cursorLineA);
                WatchCursor(_cursorLineA, AnnotationBase.X1Property);
                _cursorLabelA = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = timeA,
                    Y1 = 0.02,
                    Text = "A",
                    Foreground = CursorTimeBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(_cursorLabelA);

                _cursorLineB = new VerticalLineAnnotation
                {
                    X1 = timeB,
                    Stroke = CursorTimeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.XDirection
                };
                Chart.Annotations.Add(_cursorLineB);
                WatchCursor(_cursorLineB, AnnotationBase.X1Property);
                _cursorLabelB = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = timeB,
                    Y1 = 0.06,
                    Text = "B",
                    Foreground = CursorTimeBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(_cursorLabelB);
            }
            if (horizontal)
            {
                _cursorLineC = new HorizontalLineAnnotation
                {
                    Y1 = voltageC,
                    Stroke = CursorVoltBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.YDirection
                };
                Chart.Annotations.Add(_cursorLineC);
                WatchCursor(_cursorLineC, AnnotationBase.Y1Property);
                _cursorLabelC = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = 0.005,
                    Y1 = voltageC,
                    Text = "C",
                    Foreground = CursorVoltBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center
                };
                Chart.Annotations.Add(_cursorLabelC);

                _cursorLineD = new HorizontalLineAnnotation
                {
                    Y1 = voltageD,
                    Stroke = CursorVoltBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.YDirection
                };
                Chart.Annotations.Add(_cursorLineD);
                WatchCursor(_cursorLineD, AnnotationBase.Y1Property);
                _cursorLabelD = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = 0.005,
                    Y1 = voltageD,
                    Text = "D",
                    Foreground = CursorVoltBrush,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center
                };
                Chart.Annotations.Add(_cursorLabelD);
            }
        }

        /// <summary>Current cursor positions (0 for pairs that are not shown).</summary>
        public void GetCursorPositions(out double timeA, out double timeB,
            out double voltageC, out double voltageD)
        {
            timeA = AsDouble(_cursorLineA == null ? null : _cursorLineA.X1);
            timeB = AsDouble(_cursorLineB == null ? null : _cursorLineB.X1);
            voltageC = AsDouble(_cursorLineC == null ? null : _cursorLineC.Y1);
            voltageD = AsDouble(_cursorLineD == null ? null : _cursorLineD.Y1);
        }

        private static double AsDouble(IComparable value)
        {
            return value is double ? (double)value : 0.0;
        }

        /// <summary>
        /// Move existing cursor lines (absent pairs are untouched). The
        /// pinned labels follow via the DP watchers and CursorMoved fires.
        /// </summary>
        public void MoveCursors(double timeA, double timeB, double voltageC, double voltageD)
        {
            if (_cursorLineA != null) _cursorLineA.X1 = timeA;
            if (_cursorLineB != null) _cursorLineB.X1 = timeB;
            if (_cursorLineC != null) _cursorLineC.Y1 = voltageC;
            if (_cursorLineD != null) _cursorLineD.Y1 = voltageD;
        }

        /// <summary>
        /// The current visible X range in data seconds; false when no
        /// range is available yet. Defensive: readback surprises return
        /// false instead of throwing.
        /// </summary>
        public bool TryGetVisibleXRange(out double min, out double max)
        {
            min = 0.0;
            max = 0.0;
            try
            {
                var axis = Chart.XAxis;
                if (axis == null || axis.VisibleRange == null) return false;
                min = Convert.ToDouble(axis.VisibleRange.Min);
                max = Convert.ToDouble(axis.VisibleRange.Max);
                return max > min;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void WatchCursor(AnnotationBase annotation, DependencyProperty property)
        {
            DependencyPropertyDescriptor descriptor =
                DependencyPropertyDescriptor.FromProperty(property, annotation.GetType());
            descriptor.AddValueChanged(annotation, OnCursorDependencyChanged);
            _cursorWatchers.Add(descriptor);
            _cursorWatched.Add(annotation);
        }

        private void OnCursorDependencyChanged(object sender, EventArgs e)
        {
            // Keep the pinned labels glued to their lines.
            if (sender == _cursorLineA && _cursorLabelA != null) _cursorLabelA.X1 = _cursorLineA.X1;
            if (sender == _cursorLineB && _cursorLabelB != null) _cursorLabelB.X1 = _cursorLineB.X1;
            if (sender == _cursorLineC && _cursorLabelC != null) _cursorLabelC.Y1 = _cursorLineC.Y1;
            if (sender == _cursorLineD && _cursorLabelD != null) _cursorLabelD.Y1 = _cursorLineD.Y1;

            EventHandler handler = CursorMoved;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void RemoveCursors()
        {
            for (int i = 0; i < _cursorWatchers.Count; i++)
            {
                _cursorWatchers[i].RemoveValueChanged(_cursorWatched[i], OnCursorDependencyChanged);
            }
            _cursorWatchers.Clear();
            _cursorWatched.Clear();
            if (_cursorLineA != null) Chart.Annotations.Remove(_cursorLineA);
            if (_cursorLineB != null) Chart.Annotations.Remove(_cursorLineB);
            if (_cursorLineC != null) Chart.Annotations.Remove(_cursorLineC);
            if (_cursorLineD != null) Chart.Annotations.Remove(_cursorLineD);
            if (_cursorLabelA != null) Chart.Annotations.Remove(_cursorLabelA);
            if (_cursorLabelB != null) Chart.Annotations.Remove(_cursorLabelB);
            if (_cursorLabelC != null) Chart.Annotations.Remove(_cursorLabelC);
            if (_cursorLabelD != null) Chart.Annotations.Remove(_cursorLabelD);
            _cursorLineA = _cursorLineB = null;
            _cursorLineC = _cursorLineD = null;
            _cursorLabelA = _cursorLabelB = _cursorLabelC = _cursorLabelD = null;
        }

        /// <summary>
        /// The drawn points of one line as a uniform grid (x0, dx, ys) —
        /// exactly what the cursor readout should interpolate over.
        /// Static views are the decimated trace; streams are the FIFO
        /// contents. Defensive by design: any readback surprise returns
        /// false (the readout shows "—"), never a crash mid-drag.
        /// dx = 0 means a single point (exact-match reads only).
        /// </summary>
        public bool TryGetDrawnPoints(int line, out double x0, out double dx, out double[] ys)
        {
            x0 = 0.0;
            dx = 0.0;
            ys = null;
            CheckLine(line);
            try
            {
                var series = _lines[line].DataSeries as XyDataSeries<double, double>;
                if (series == null || series.Count == 0) return false;

                var xs = new List<double>();
                var yv = new List<double>();
                foreach (object value in (System.Collections.IEnumerable)series.XValues) xs.Add((double)value);
                foreach (object value in (System.Collections.IEnumerable)series.YValues) yv.Add((double)value);
                if (xs.Count == 0 || xs.Count != yv.Count) return false;

                ys = yv.ToArray();
                x0 = xs[0];
                if (xs.Count == 1) return true;
                dx = xs[1] - xs[0];
                return dx > 0;
            }
            catch (Exception)
            {
                return false;   // readback must never break a cursor drag
            }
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
