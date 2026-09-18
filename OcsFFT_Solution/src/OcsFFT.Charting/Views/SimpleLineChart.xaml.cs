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
using Enf.OcsFFT.Core.Ui;
using SciChart.Charting;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleLineChart : UserControl, IZoomableChart
    {
        private readonly FastLineRenderableSeries[] _lines;
        private readonly long[] _streamPosition;
        private bool _streaming;

        /// <summary>
        /// Lines 0..3 = the analog channels (CH1..CH4); line 4 = the
        /// reference waveform overlay (stage 4.9).
        /// </summary>
        public const int LineCount = 5;

        public SimpleLineChart()
        {
            InitializeComponent();
            _lines = new[] { Line0, Line1, Line2, Line3, Line4 };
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
            MirrorStatic(line, y, t0Seconds, stride / sampleRateHz);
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
            InvalidateMirror(line);   // parametric: no uniform grid — cursor lookups read "—"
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
                _gridUniform[i] = false;   // grid starts at the first AppendStream
                _gridLinear[i] = false;
                _gridTotal[i] = 0;
                _gridFifoCap[i] = fifoCapacity;
                _mirrorCount[i] = 0;
                _mirrorHead[i] = 0;
                _mirrorStart[i] = 0;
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
            MirrorAppend(line, samples, x[0], 1.0 / sampleRateHz);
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
            InvalidateMirror(line);
        }

        /// <summary>Detach all data (chart goes blank; nothing is retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                _lines[i].DataSeries = null;
                _streamPosition[i] = 0;
                InvalidateMirror(i);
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

        /// <summary>The Y axis visible range; false instead of throwing.</summary>
        private bool TryGetVisibleYRange(out double min, out double max)
        {
            min = 0.0;
            max = 0.0;
            try
            {
                var axis = Chart.YAxis;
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

        // ==================================================================
        // Stage 7.0: zoom toolbar support — both axes zoom around their
        // centres (ZoomMath); "fit" restores automatic ranging.
        // ==================================================================
        /// <summary>Zoom one step in around the viewport centre.</summary>
        public void ZoomIn()
        {
            ApplyZoom(0.8);
        }

        /// <summary>Zoom one step out around the viewport centre.</summary>
        public void ZoomOut()
        {
            ApplyZoom(1.25);
        }

        /// <summary>Fit all data again (automatic ranging on both axes).</summary>
        public void ZoomExtents()
        {
            SetAxisAutoRange(true, true);
        }

        private void ApplyZoom(double factor)
        {
            double xMin, xMax;
            if (TryGetVisibleXRange(out xMin, out xMax))
            {
                double newMin, newMax;
                ZoomMath.ZoomRange(xMin, xMax, factor, out newMin, out newMax);
                if (newMax > newMin)
                {
                    ((NumericAxis)Chart.XAxis).AutoRange = AutoRange.Never;
                    SetXRange(newMin, newMax);
                }
            }
            double yMin, yMax;
            if (TryGetVisibleYRange(out yMin, out yMax))
            {
                double newMin, newMax;
                ZoomMath.ZoomRange(yMin, yMax, factor, out newMin, out newMax);
                if (newMax > newMin)
                {
                    ((NumericAxis)Chart.YAxis).AutoRange = AutoRange.Never;
                    SetYRange(newMin, newMax);
                }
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

        // ------------------------------------------------------------------
        // Drawn-data mirror (R56): O(1) cursor lookups. The façade BUILDS
        // every series, so it tracks the uniform grid metadata itself
        // (x0, dx, total) plus a bounded mirror of the y values — no
        // SciChart readback, no enumeration, no allocation per lookup.
        // The R46 version enumerated the whole FIFO (up to 100k points,
        // two Lists per call, several calls per tick) — a GC storm that
        // dragged the scope to ~5 FPS once the buffer filled (found in
        // the ESP32 tap hands-on; a GENERAL rolling bug, not tap-specific).
        // ------------------------------------------------------------------
        private const int MirrorCapacity = 131072;
        private readonly bool[] _gridUniform = new bool[LineCount];
        private readonly bool[] _gridLinear = new bool[LineCount];       // static: array mirror; stream: ring
        private readonly double[] _gridX0 = new double[LineCount];
        private readonly double[] _gridDx = new double[LineCount];
        private readonly long[] _gridTotal = new long[LineCount];
        private readonly int[] _gridFifoCap = new int[LineCount];        // stream: visible = newest min(total, cap)
        private readonly double[][] _mirrorY = new double[LineCount][];
        private readonly int[] _mirrorHead = new int[LineCount];
        private readonly int[] _mirrorCount = new int[LineCount];
        private readonly long[] _mirrorStart = new long[LineCount];      // global index of head slot

        private void InvalidateMirror(int line)
        {
            _gridUniform[line] = false;
            _gridLinear[line] = false;
            _gridTotal[line] = 0;
            _mirrorCount[line] = 0;
            _mirrorHead[line] = 0;
            _mirrorStart[line] = 0;
        }

        private void MirrorStatic(int line, double[] ys, double x0, double dx)
        {
            _gridUniform[line] = true;
            _gridLinear[line] = true;
            _gridX0[line] = x0;
            _gridDx[line] = dx;
            _gridTotal[line] = ys.Length;
            _gridFifoCap[line] = 0;
            _mirrorY[line] = ys;
            _mirrorStart[line] = 0;
            _mirrorCount[line] = ys.Length;
            _mirrorHead[line] = 0;
        }

        private void MirrorAppend(int line, double[] ys, double x0, double dx)
        {
            if (!_gridUniform[line] || _gridLinear[line])
            {
                // (re)start the ring for this line
                _gridUniform[line] = true;
                _gridLinear[line] = false;
                _gridX0[line] = x0;
                _gridDx[line] = dx;
                _gridTotal[line] = 0;
                _mirrorCount[line] = 0;
                _mirrorHead[line] = 0;
                _mirrorStart[line] = 0;
                _mirrorY[line] = new double[MirrorCapacity];
            }
            _gridDx[line] = dx;
            double[] ring = _mirrorY[line];
            for (int i = 0; i < ys.Length; i++)
            {
                if (_mirrorCount[line] == ring.Length)
                {
                    ring[_mirrorHead[line]] = ys[i];
                    _mirrorHead[line] = (_mirrorHead[line] + 1) % ring.Length;
                    _mirrorStart[line]++;
                }
                else
                {
                    ring[(_mirrorHead[line] + _mirrorCount[line]) % ring.Length] = ys[i];
                    _mirrorCount[line]++;
                }
            }
            _gridTotal[line] += ys.Length;
        }

        private bool TryGetSample(int line, long globalIndex, out double value)
        {
            value = 0.0;
            long start = _mirrorStart[line];
            if (globalIndex < start || globalIndex >= start + _mirrorCount[line])
            {
                return false;   // older than the mirror window — honest miss
            }
            if (_gridLinear[line])
            {
                value = _mirrorY[line][globalIndex - start];
                return true;
            }
            int slot = (int)((_mirrorHead[line] + (globalIndex - start)) % _mirrorY[line].Length);
            value = _mirrorY[line][slot];
            return true;
        }

        /// <summary>
        /// Interpolated value of the drawn trace at time t (O(1); stream =
        /// the FIFO contents, static = the decimated trace). False when the
        /// line is not a uniform grid (X-Y mode), t is outside the visible
        /// span, or older than the mirror window — the readout shows "—".
        /// </summary>
        public bool TryGetDrawnValueAt(int line, double t, out double value)
        {
            value = 0.0;
            CheckLine(line);
            if (!_gridUniform[line]) return false;
            long total = _gridTotal[line];
            if (total == 0) return false;
            double dx = _gridDx[line];
            if (dx <= 0) return false;

            long visibleLo = _gridFifoCap[line] > 0
                ? total - Math.Min(total, _gridFifoCap[line])
                : 0;
            double pos = (t - _gridX0[line]) / dx;
            if (pos < visibleLo || pos > total - 1) return false;

            double clamped = pos;
            if (clamped < visibleLo) clamped = visibleLo;
            if (clamped > total - 1) clamped = total - 1;
            long i0 = (long)Math.Floor(clamped);
            long i1 = Math.Min(i0 + 1, total - 1);
            double frac = clamped - i0;

            double y0, y1;
            if (!TryGetSample(line, i0, out y0)) return false;
            if (i1 == i0 || frac <= 0)
            {
                value = y0;
                return true;
            }
            if (!TryGetSample(line, i1, out y1)) return false;
            value = y0 * (1.0 - frac) + y1 * frac;
            return true;
        }

        /// <summary>
        /// The drawn window of one line (O(1)): the X of the newest sample
        /// and the visible span in seconds (stream = the FIFO span,
        /// static = the whole trace). Used by the rolling cursor slide.
        /// </summary>
        public bool TryGetDrawnWindow(int line, out double latestX, out double visibleSpanSeconds)
        {
            latestX = 0.0;
            visibleSpanSeconds = 0.0;
            CheckLine(line);
            if (!_gridUniform[line]) return false;
            long total = _gridTotal[line];
            if (total < 2) return false;
            long visible = _gridFifoCap[line] > 0 ? Math.Min(total, _gridFifoCap[line]) : total;
            double dx = _gridDx[line];
            if (dx <= 0) return false;
            latestX = _gridX0[line] + (total - 1) * dx;
            visibleSpanSeconds = (visible - 1) * dx;
            return visibleSpanSeconds > 0;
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
