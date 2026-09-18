// =====================================================================
// ENF OcsFFT — Charting / Views / DigitalLaneChart.xaml.cs
// ---------------------------------------------------------------------------
// Logic-lane chart façade for the digital instrument (D0..D9). Consumers
// never touch SciChart: they call BeginStream / AppendStream / ClearAll.
//
// Word-to-points conversion is EDGE-PRESERVING: per lane, only real level
// transitions plus one anchor at each chunk end become points (a vertical
// edge is drawn as two points at the transition sample time). There is no
// decimation by design -- dropping samples of a digital signal would
// invent a waveform that never existed (no-fake-data rule). Memory stays
// bounded by the per-lane FIFO capacity.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Ui;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.Events;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Data.Model;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>
    /// One inline decoder overlay (stage 6.2): a translucent band with a
    /// centered label in the gap ABOVE the lane's trace. Pure data — the
    /// App layer maps Core decoder annotations to these.
    /// </summary>
    public sealed class LaneBand
    {
        public readonly double StartSeconds;
        public readonly double EndSeconds;
        public readonly int Lane;
        public readonly string Label;
        public readonly Color Color;
        public LaneBand(int lane, double startSeconds, double endSeconds, string label, Color color)
        {
            Lane = lane;
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Label = label ?? "";
            Color = color;
        }
    }

    public partial class DigitalLaneChart : UserControl, IZoomableChart
    {
        public const int LaneCount = 16;   // R72: the 16-line bench standard (D0..D15).

        private readonly FastLineRenderableSeries[] _lanes;
        private readonly bool[] _hasLastLevel = new bool[LaneCount];
        private readonly int[] _lastLevel = new int[LaneCount];
        // Scratch point buffers per lane (reused, grow-only) so streaming
        // does not churn the garbage collector.
        private readonly double[][] _scratchX = new double[LaneCount][];
        private readonly double[][] _scratchY = new double[LaneCount][];
        private long _position;
        // Stage 7.0: total captured span (seconds) — the zoom clamp bound.
        private double _maxTimeSeconds;

        // Stage 6.1: draggable A/B time markers (amber/cyan) — the same
        // verified annotation pattern as SimpleHeatmapChart (IsEditable +
        // XyDirection.XDirection + typed DragDelta/DragEnded handlers).
        private readonly VerticalLineAnnotation[] _timeMarkers = new VerticalLineAnnotation[2];

        // Stage 6.2: inline decoder bands (translucent BoxAnnotation + a
        // centered TextAnnotation per band — the annotation API verified
        // against the official AnnotationsAreEasy example: BoxAnnotation
        // uses Background/BorderBrush, NOT Fill).
        private readonly List<AnnotationBase> _bandAnnotations = new List<AnnotationBase>();

        public DigitalLaneChart()
        {
            InitializeComponent();
            _lanes = new[] { Lane0, Lane1, Lane2, Lane3, Lane4, Lane5, Lane6, Lane7, Lane8, Lane9,
                Lane10, Lane11, Lane12, Lane13, Lane14, Lane15 };

            // Fixed lane geometry: one lane unit apart, half a unit of
            // padding top and bottom. D0 (lane 0) is the top lane.
            ((NumericAxis)Chart.YAxis).VisibleRange =
                new DoubleRange(-0.5, LaneCount * 2 - 0.5);

            // R66: navigation wiring (axis echo detection + overview input)
            // and the 4 Hz overview refresh (region/envelope/minimap).
            WireNavigation();
            _overviewTimer.Interval = TimeSpan.FromMilliseconds(250);
            _overviewTimer.Tick += OnOverviewTimer;
            _overviewTimer.Start();
            Loaded += delegate { RedrawOverview(); };
        }

        /// <summary>
        /// Switch to streaming: every lane's series becomes a FIFO buffer
        /// of the given capacity. Call before AppendStream.
        /// </summary>
        public void BeginStream(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            for (int i = 0; i < LaneCount; i++)
            {
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = fifoCapacity
                };
                _lanes[i].DataSeries = series;
                _hasLastLevel[i] = false;
            }
            _position = 0;
            _maxTimeSeconds = 0;
            UpdateNavRegion();
        }

        /// <summary>
        /// Append bus words (one uint per sample step, bit k = lane k
        /// level). Time axis = absolute sample time at sampleRateHz.
        /// </summary>
        public void AppendStream(uint[] words, double sampleRateHz)
        {
            if (words == null || words.Length == 0) return;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            double dt = 1.0 / sampleRateHz;
            double t0 = _position / sampleRateHz;

            for (int lane = 0; lane < LaneCount; lane++)
            {
                var series = _lanes[lane].DataSeries as XyDataSeries<double, double>;
                if (series == null)
                {
                    BeginStream(100000);
                    series = (XyDataSeries<double, double>)_lanes[lane].DataSeries;
                }

                int baseY = (LaneCount - 1 - lane) * 2;
                int firstLevel = LevelOf(words[0], lane);
                int previous = _hasLastLevel[lane] ? _lastLevel[lane] : firstLevel;
                int pointCount = 0;

                // Anchor at the chunk start (connects to the previous
                // chunk; if the level changed at this sample the vertical
                // edge lands exactly on it).
                Emit(lane, ref pointCount, t0, baseY + previous);
                if (firstLevel != previous)
                {
                    Emit(lane, ref pointCount, t0, baseY + firstLevel);
                    previous = firstLevel;
                }

                // Real transitions only: two points per edge (horizontal
                // to the edge, vertical at the edge).
                for (int i = 1; i < words.Length; i++)
                {
                    int level = LevelOf(words[i], lane);
                    if (level != previous)
                    {
                        double x = t0 + i * dt;
                        Emit(lane, ref pointCount, x, baseY + previous);
                        Emit(lane, ref pointCount, x, baseY + level);
                        previous = level;
                    }
                }

                // End anchor so the final level segment is visible even
                // when the stream stops here.
                Emit(lane, ref pointCount, t0 + (words.Length - 1) * dt, baseY + previous);

                _lastLevel[lane] = previous;
                _hasLastLevel[lane] = true;

                if (pointCount > 0)
                {
                    var xs = new double[pointCount];
                    var ys = new double[pointCount];
                    Array.Copy(_scratchX[lane], xs, pointCount);
                    Array.Copy(_scratchY[lane], ys, pointCount);
                    series.Append(xs, ys);
                }
            }

            _position += words.Length;
            _maxTimeSeconds = Math.Max(_maxTimeSeconds, _position / sampleRateHz);
            UpdateNavRegion();
        }

        /// <summary>Raised while/after a time marker is dragged (slot, seconds).</summary>
        public event Action<int, double> TimeMarkerMoved;

        /// <summary>
        /// Add draggable time marker slot 0 (A, amber) or 1 (B, cyan) at the
        /// given seconds; replaces any existing marker in that slot.
        /// </summary>
        public void AddTimeMarker(int slot, double seconds)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (seconds < 0) throw new ArgumentOutOfRangeException("seconds");
            RemoveTimeMarker(slot);
            byte r = slot == 0 ? (byte)0xFF : (byte)0x4D;
            byte g = slot == 0 ? (byte)0xB8 : (byte)0xC3;
            byte b = slot == 0 ? (byte)0x3D : (byte)0xFF;
            var marker = new VerticalLineAnnotation
            {
                X1 = seconds,
                IsEditable = true,
                DragDirections = SciChart.Charting.XyDirection.XDirection,
                Stroke = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(r, g, b)),
                StrokeThickness = 1
            };
            marker.DragDelta += delegate { OnTimeMarkerMoved(slot); };
            marker.DragEnded += delegate { OnTimeMarkerMoved(slot); };
            _timeMarkers[slot] = marker;
            Chart.Annotations.Add(marker);
        }

        /// <summary>The marker's current position (seconds); null when absent.</summary>
        public double? TimeMarkerPosition(int slot)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (_timeMarkers[slot] == null) return null;
            try { return Convert.ToDouble(_timeMarkers[slot].X1); }
            catch (Exception) { return null; }
        }

        public void RemoveTimeMarker(int slot)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (_timeMarkers[slot] != null)
            {
                Chart.Annotations.Remove(_timeMarkers[slot]);
                _timeMarkers[slot] = null;
            }
        }

        /// <summary>Remove both time markers.</summary>
        public void RemoveTimeMarkers()
        {
            RemoveTimeMarker(0);
            RemoveTimeMarker(1);
        }

        private void OnTimeMarkerMoved(int slot)
        {
            double? t = TimeMarkerPosition(slot);
            if (t != null)
            {
                var h = TimeMarkerMoved;
                if (h != null) h(slot, t.Value);
            }
        }

        /// <summary>
        /// Replace all inline decoder bands (stage 6.2). Each band renders as
        /// a translucent box with a centered label in the gap above the
        /// lane's trace; null clears them.
        /// </summary>
        public void SetDecoderBands(IList<LaneBand> bands)
        {
            ClearDecoderBands();
            if (bands == null) return;
            foreach (LaneBand band in bands)
            {
                if (band == null) continue;
                if (band.Lane < 0 || band.Lane >= LaneCount) continue;
                double baseY = (LaneCount - 1 - band.Lane) * 2;
                var box = new BoxAnnotation
                {
                    X1 = band.StartSeconds,
                    X2 = band.EndSeconds,
                    Y1 = baseY + 1.1,
                    Y2 = baseY + 1.9,
                    Background = new SolidColorBrush(
                        Color.FromArgb(0x30, band.Color.R, band.Color.G, band.Color.B)),
                    BorderBrush = new SolidColorBrush(
                        Color.FromArgb(0x80, band.Color.R, band.Color.G, band.Color.B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2)
                };
                var label = new TextAnnotation
                {
                    X1 = (band.StartSeconds + band.EndSeconds) / 2.0,
                    Y1 = baseY + 1.5,
                    Text = band.Label,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(
                        Color.FromRgb(band.Color.R, band.Color.G, band.Color.B))
                };
                Chart.Annotations.Add(box);
                Chart.Annotations.Add(label);
                _bandAnnotations.Add(box);
                _bandAnnotations.Add(label);
            }
        }

        /// <summary>Remove all inline decoder bands.</summary>
        public void ClearDecoderBands()
        {
            foreach (AnnotationBase annotation in _bandAnnotations)
            {
                Chart.Annotations.Remove(annotation);
            }
            _bandAnnotations.Clear();
        }

        /// <summary>Detach all lane data (chart goes blank; nothing retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                _lanes[i].DataSeries = null;
                _hasLastLevel[i] = false;
            }
            _position = 0;
            _maxTimeSeconds = 0;
            RemoveTimeMarkers();
            ClearDecoderBands();
            UpdateNavRegion();
        }

        private static int LevelOf(uint word, int lane)
        {
            return (int)((word >> lane) & 1u);
        }

        // ==================================================================
        // R66: NAVIGATION — the X axis zooms/pans through the Core
        // NavigationModel (mirror71-verified); the Y axis is FIXED lane
        // geometry (never touched). The CAPTURE OVERVIEW strip shows the
        // whole retained capture (all lanes compressed) + the viewport
        // window: drag = pan, edge-drag = resize, double-click = fit.
        // ==================================================================

        /// <summary>The user moved the view (zoom/pan) — live windows freeze their writes.</summary>
        public event EventHandler UserViewChanged;

        /// <summary>Fit was requested — live windows resume following their data.</summary>
        public event EventHandler ViewFit;

        /// <summary>Show the capture overview strip (default: on).</summary>
        public bool IsOverviewVisible
        {
            get { return _overviewVisible; }
            set
            {
                _overviewVisible = value;
                if (OverviewHost != null)
                {
                    OverviewHost.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                    if (value) RedrawOverview();
                }
            }
        }
        private bool _overviewVisible = true;

        private readonly NavigationModel _navX = new NavigationModel();
        private double _axisXMin, _axisXMax;               // the live view window (display truth)
        private double _pushedXMin = double.NaN;           // echo suppression: the range WE pushed
        private double _pushedXMax = double.NaN;
        private bool _navWired;
        private DateTime _lastEnvelopeRedraw;
        // R68 FPS: the overview only redraws when the DATA actually changed
        // (R66/R67 repainted every 200 ms even while stopped — that forced
        // ~5 renders/s and showed as "5 FPS when idle").
        private long _overviewSignature = long.MinValue;
        private bool _overviewDirty = true;
        private readonly DispatcherTimer _overviewTimer = new DispatcherTimer();
        private Rectangle _viewportRect;

        private static readonly Brush ViewportFill = MakeFrozen(0x30, 0xFF, 0x7A, 0x00);
        private static readonly Brush ViewportStroke = MakeFrozen(0xFF, 0xFF, 0x7A, 0x00);

        // R74: 16 entries (D0..D15) — this table stayed 10 long in the R72
        // migration, so the FIRST data push (the first Run / Capture, when
        // the overview stops early-returning on an empty region) threw
        // IndexOutOfRange at lane 10. Lanes 10..15 match the chart series
        // colours added in R72.
        private static readonly Color[] OverviewLaneColors =
        {
            Color.FromRgb(0xFF, 0x7A, 0x00), Color.FromRgb(0x00, 0xC8, 0xD8),
            Color.FromRgb(0x7A, 0xC8, 0x20), Color.FromRgb(0xFF, 0x3D, 0xA8),
            Color.FromRgb(0xFF, 0xD2, 0x5A), Color.FromRgb(0x6E, 0x9B, 0xFF),
            Color.FromRgb(0xB0, 0x6B, 0xE8), Color.FromRgb(0x50, 0xE5, 0xC0),
            Color.FromRgb(0xFF, 0x9E, 0x6E), Color.FromRgb(0xB8, 0xC0, 0xD0),
            Color.FromRgb(0xC8, 0xE0, 0x4E), Color.FromRgb(0x4E, 0xA8, 0xE0),
            Color.FromRgb(0xE0, 0x4E, 0x8A), Color.FromRgb(0x8A, 0xE0, 0x4E),
            Color.FromRgb(0xB0, 0x4E, 0xE0), Color.FromRgb(0xE0, 0xD2, 0x4E)
        };

        private static Brush MakeFrozen(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>Zoom one step in around the viewport centre.</summary>
        public void ZoomIn()
        {
            NavZoom(0.8);
        }

        /// <summary>Zoom one step out around the viewport centre.</summary>
        public void ZoomOut()
        {
            NavZoom(1.25);
        }

        /// <summary>Pan horizontally by a fraction of the window width (+ = right).</summary>
        public void PanX(double fractionOfWidth)
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.Pan(fractionOfWidth);
            PushXRange(_navX.Offset, _navX.WindowMax);
            RaiseUserViewChanged();
        }

        /// <summary>Jump the window to the start of the retained capture.</summary>
        public void JumpStart()
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.JumpStart();
            PushXRange(_navX.Offset, _navX.WindowMax);
            RaiseUserViewChanged();
        }

        /// <summary>Jump the window to the newest data.</summary>
        public void JumpEnd()
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.JumpEnd();
            PushXRange(_navX.Offset, _navX.WindowMax);
            RaiseUserViewChanged();
        }

        /// <summary>Fit the whole capture again (X auto-range; lanes stay pinned).</summary>
        public void ZoomExtents()
        {
            _navX.Follow();
            ((NumericAxis)Chart.XAxis).AutoRange = AutoRange.Always;
            EventHandler fit = ViewFit;
            if (fit != null) fit(this, EventArgs.Empty);
        }

        private void NavZoom(double factor)
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.Zoom(factor, null);
            PushXRange(_navX.Offset, _navX.WindowMax);
            RaiseUserViewChanged();
        }

        private bool TryGetVisibleXRange(out double a, out double b)
        {
            a = 0.0;
            b = 0.0;
            try
            {
                var axis = Chart.XAxis;
                if (axis == null || axis.VisibleRange == null) return false;
                a = Convert.ToDouble(axis.VisibleRange.Min);
                b = Convert.ToDouble(axis.VisibleRange.Max);
                return !double.IsNaN(a) && !double.IsNaN(b) && b > a;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void PushXRange(double min, double max)
        {
            var axis = (NumericAxis)Chart.XAxis;
            _pushedXMin = min;
            _pushedXMax = max;
            axis.AutoRange = AutoRange.Never;
            axis.VisibleRange = new DoubleRange(min, max);
            _axisXMin = min;
            _axisXMax = max;
            RedrawOverviewRect();
        }

        private void RaiseUserViewChanged()
        {
            EventHandler handler = UserViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void WireNavigation()
        {
            if (_navWired || Chart == null || OverviewCanvas == null) return;
            _navWired = true;
            ((NumericAxis)Chart.XAxis).VisibleRangeChanged += OnXVisibleRangeChanged;
            OverviewCanvas.MouseLeftButtonDown += OnOverviewDown;
            OverviewCanvas.MouseMove += OnOverviewMove;
            OverviewCanvas.MouseLeftButtonUp += OnOverviewUp;
            OverviewCanvas.SizeChanged += delegate { RedrawOverview(); };
        }

        private void OnXVisibleRangeChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            if (Chart == null || OverviewCanvas == null) return;
            double a, b;
            if (!TryGetRangeValues(e.NewVisibleRange, out a, out b)) return;
            _axisXMin = a;
            _axisXMax = b;
            RedrawOverviewRect();
            if (IsEchoOfPush(a, b)) return;            // our own programmatic write
            UpdateNavRegion();                          // the region may have grown just now
            if (LooksLikeAutoRange(a, b)) return;       // the auto-range engine, not the user
            // A genuine user zoom (rubber band / mouse wheel on the surface):
            // make it STICK (auto off) and announce it.
            var axis = (NumericAxis)Chart.XAxis;
            if (axis.AutoRange != AutoRange.Never) axis.AutoRange = AutoRange.Never;
            _navX.ViewFromAxis(a, b);
            RaiseUserViewChanged();
        }

        private static bool TryGetRangeValues(IRange range, out double a, out double b)
        {
            a = 0.0;
            b = 0.0;
            if (range == null || range.Min == null || range.Max == null) return false;
            try
            {
                a = Convert.ToDouble(range.Min);
                b = Convert.ToDouble(range.Max);
            }
            catch (Exception)
            {
                return false;
            }
            return !double.IsNaN(a) && !double.IsNaN(b) && b > a;
        }

        private bool IsEchoOfPush(double a, double b)
        {
            if (double.IsNaN(_pushedXMin) || double.IsNaN(_pushedXMax)) return false;
            double ta = 1e-9 * Math.Max(1.0, Math.Abs(a));
            double tb = 1e-9 * Math.Max(1.0, Math.Abs(b));
            return Math.Abs(a - _pushedXMin) <= ta && Math.Abs(b - _pushedXMax) <= tb;
        }

        private bool LooksLikeAutoRange(double a, double b)
        {
            if (_navX.Span <= 0) return false;
            double tol = _navX.Span * 0.1;
            return Math.Abs(a - _navX.Base) <= tol && Math.Abs(b - _navX.RegionMax) <= tol;
        }

        // ------------------------------------------------------------------
        // Region (the retained capture span) — from the lane point extents
        // ------------------------------------------------------------------
        private void UpdateNavRegion()
        {
            double lo = double.PositiveInfinity;
            double hi = double.NegativeInfinity;
            for (int i = 0; i < LaneCount; i++)
            {
                var series = _lanes[i].DataSeries;
                if (series == null || series.Count == 0) continue;
                var xs = series.XValues as IList<double>;
                if (xs == null || xs.Count == 0) continue;
                double first = xs[0];
                double last = xs[xs.Count - 1];
                if (first < lo) lo = first;
                if (last > hi) hi = last;
            }
            if (lo == double.PositiveInfinity || hi <= lo)
            {
                // graceful fallback when the series API is unavailable
                if (_maxTimeSeconds > 0) _navX.SetRegion(0.0, _maxTimeSeconds);
                else _navX.SetRegion(0.0, 0.0);
            }
            else
            {
                _navX.SetRegion(lo, hi - lo);
            }
            long sig = 17;
            sig = sig * 31 + BitConverter.DoubleToInt64Bits(_navX.Base);
            sig = sig * 31 + BitConverter.DoubleToInt64Bits(_navX.Span);
            sig = sig * 31 + _position;
            if (sig != _overviewSignature)
            {
                _overviewSignature = sig;
                _overviewDirty = true;   // new data / new region -> one repaint
            }
        }

        private void OnOverviewTimer(object sender, EventArgs e)
        {
            UpdateNavRegion();
            if (!_overviewDirty) return;   // R68: nothing changed -> ZERO invalidation (true idle)
            RedrawOverview();
            _overviewDirty = false;
        }

        // ------------------------------------------------------------------
        // Overview drawing (throttled lane envelope + cheap viewport rect)
        // ------------------------------------------------------------------
        private void RedrawOverview()
        {
            if (!_overviewVisible || OverviewCanvas == null) return;
            _overviewDirty = false;   // explicit redraws consume the dirty flag
            DateTime now = DateTime.UtcNow;
            if ((now - _lastEnvelopeRedraw).TotalMilliseconds >= 200)
            {
                _lastEnvelopeRedraw = now;
                RedrawOverviewEnvelope();
            }
            RedrawOverviewRect();
        }

        private double XToPx(double x)
        {
            double w = OverviewCanvas.ActualWidth;
            if (_navX.Span <= 0 || w <= 0) return 0;
            return (x - _navX.Base) / _navX.Span * w;
        }

        private double PxToX(double px)
        {
            double w = OverviewCanvas.ActualWidth;
            if (w <= 0) return _navX.Base;
            return _navX.Base + px / w * _navX.Span;
        }

        private int ColOf(double x, int columns)
        {
            int col = (int)Math.Floor((x - _navX.Base) / _navX.Span * columns);
            if (col < 0) col = 0;
            if (col >= columns) col = columns - 1;
            return col;
        }

        private void RedrawOverviewEnvelope()
        {
            var canvas = OverviewCanvas;
            canvas.Children.Clear();
            _viewportRect = null;
            double w = canvas.ActualWidth;
            double h = canvas.ActualHeight;
            if (w < 24 || h < 12 || _navX.Span <= 0) return;

            int columns = Math.Max(1, (int)Math.Floor(w));
            var high = new bool[columns];
            double rowSpace = (h - 4.0) / LaneCount;
            double rowH = Math.Max(2.0, rowSpace - 1.0);

            for (int lane = 0; lane < LaneCount; lane++)
            {
                var series = _lanes[lane].DataSeries;
                if (series == null || series.Count < 1) continue;
                var xs = series.XValues as IList<double>;
                var ys = series.YValues as IList<double>;
                if (xs == null || ys == null || xs.Count < 1) continue;
                int baseY = (LaneCount - 1 - lane) * 2;

                for (int c = 0; c < columns; c++) high[c] = false;
                // walk the edge points: segment [xs[k], xs[k+1]) carries
                // the level of point k. R68 FPS: stride the walk (<= ~8k
                // steps/line) — the overview is a navigation aid, the exact
                // edges live in the main chart.
                int stride = Math.Max(1, xs.Count / 8192);
                for (int k = 0; k + 1 < xs.Count; k += stride)
                {
                    int level = (int)Math.Round(ys[k] - baseY);
                    if (level != 1) continue;
                    int next = Math.Min(k + stride, xs.Count - 1);
                    int c0 = ColOf(xs[k], columns);
                    int c1 = ColOf(xs[next], columns);
                    for (int c = c0; c <= c1; c++) high[c] = true;
                }
                int lastLevel = (int)Math.Round(ys[ys.Count - 1] - baseY);
                if (lastLevel == 1)
                {
                    for (int c = ColOf(xs[xs.Count - 1], columns); c < columns; c++) high[c] = true;
                }

                double rowTop = 2.0 + lane * rowSpace + (rowSpace - rowH) / 2.0;
                Color laneColor = OverviewLaneColors[lane % OverviewLaneColors.Length];   // never out of range again
                var fill = new SolidColorBrush(Color.FromArgb(0xD0,
                    laneColor.R, laneColor.G, laneColor.B));
                fill.Freeze();
                int runStart = -1;
                for (int c = 0; c <= columns; c++)
                {
                    bool on = c < columns && high[c];
                    if (on && runStart < 0)
                    {
                        runStart = c;
                    }
                    else if (!on && runStart >= 0)
                    {
                        var rect = new Rectangle { Width = c - runStart, Height = rowH, Fill = fill };
                        Canvas.SetLeft(rect, runStart);
                        Canvas.SetTop(rect, rowTop);
                        Panel.SetZIndex(rect, 1);
                        canvas.Children.Add(rect);
                        runStart = -1;
                    }
                }
            }
        }

        private void RedrawOverviewRect()
        {
            var canvas = OverviewCanvas;
            if (canvas == null || !_overviewVisible) return;
            double w = canvas.ActualWidth;
            double h = canvas.ActualHeight;
            if (w < 24 || h < 12 || _navX.Span <= 0) return;
            double x0 = Math.Max(0.0, Math.Min(XToPx(_axisXMin), w));
            double x1 = Math.Max(0.0, Math.Min(XToPx(_axisXMax), w));
            if (x1 - x0 < 2) x1 = Math.Min(w, x0 + 2);
            if (_viewportRect == null || _viewportRect.Parent != canvas)
            {
                _viewportRect = new Rectangle
                {
                    Fill = ViewportFill,
                    Stroke = ViewportStroke,
                    StrokeThickness = 1.0
                };
                Panel.SetZIndex(_viewportRect, 5);
                canvas.Children.Add(_viewportRect);
            }
            Canvas.SetLeft(_viewportRect, x0);
            Canvas.SetTop(_viewportRect, 2.0);
            _viewportRect.Width = Math.Max(2.0, x1 - x0);
            _viewportRect.Height = Math.Max(4.0, h - 4.0);
        }

        // ------------------------------------------------------------------
        // Overview input: drag = pan, edge-drag = resize, click = jump, 2x = fit
        // ------------------------------------------------------------------
        private enum OverviewDrag
        {
            None,
            Pan,
            ResizeLeft,
            ResizeRight
        }

        private OverviewDrag _overviewDrag = OverviewDrag.None;
        private double _overviewGrabX;         // span units at grab
        private double _overviewGrabOffset;    // window offset at grab

        private void OnOverviewDown(object sender, MouseButtonEventArgs e)
        {
            if (_navX.Span <= 0 || OverviewCanvas == null) return;
            double w = OverviewCanvas.ActualWidth;
            if (w <= 0) return;
            if (e.ClickCount >= 2)
            {
                ZoomExtents();                 // double-click = fit + resume live
                e.Handled = true;
                return;
            }
            double mx = e.GetPosition(OverviewCanvas).X;
            double x = PxToX(mx);
            double rectLoPx = XToPx(_axisXMin);
            double rectHiPx = XToPx(_axisXMax);
            _navX.ViewFromAxis(_axisXMin, _axisXMax);
            bool pushed = false;
            if (Math.Abs(mx - rectLoPx) <= 7.0)
            {
                _overviewDrag = OverviewDrag.ResizeLeft;
            }
            else if (Math.Abs(mx - rectHiPx) <= 7.0)
            {
                _overviewDrag = OverviewDrag.ResizeRight;
            }
            else if (mx >= rectLoPx && mx <= rectHiPx)
            {
                _overviewDrag = OverviewDrag.Pan;
            }
            else
            {
                _navX.PanTo(x - _navX.Width / 2.0);   // jump: centre the window here
                _overviewDrag = OverviewDrag.Pan;
                pushed = true;
            }
            _overviewGrabX = x;
            _overviewGrabOffset = _navX.Offset;
            if (pushed)
            {
                PushXRange(_navX.Offset, _navX.WindowMax);
                RaiseUserViewChanged();
            }
            OverviewCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void OnOverviewMove(object sender, MouseEventArgs e)
        {
            if (_overviewDrag == OverviewDrag.None || OverviewCanvas == null) return;
            double x = PxToX(e.GetPosition(OverviewCanvas).X);
            switch (_overviewDrag)
            {
                case OverviewDrag.Pan:
                    _navX.PanTo(_overviewGrabOffset + (x - _overviewGrabX));
                    break;
                case OverviewDrag.ResizeLeft:
                    _navX.ResizeLeft(x);
                    break;
                case OverviewDrag.ResizeRight:
                    _navX.ResizeRight(x);
                    break;
            }
            PushXRange(_navX.Offset, _navX.WindowMax);
            RaiseUserViewChanged();
            e.Handled = true;
        }

        private void OnOverviewUp(object sender, MouseButtonEventArgs e)
        {
            if (_overviewDrag == OverviewDrag.None) return;
            _overviewDrag = OverviewDrag.None;
            if (OverviewCanvas != null) OverviewCanvas.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void Emit(int lane, ref int pointCount, double x, double y)
        {
            if (_scratchX[lane] == null || _scratchX[lane].Length <= pointCount)
            {
                int newSize = _scratchX[lane] == null ? 256 : _scratchX[lane].Length * 2;
                while (newSize <= pointCount) newSize *= 2;
                var newX = new double[newSize];
                var newY = new double[newSize];
                if (_scratchX[lane] != null)
                {
                    Array.Copy(_scratchX[lane], newX, _scratchX[lane].Length);
                    Array.Copy(_scratchY[lane], newY, _scratchY[lane].Length);
                }
                _scratchX[lane] = newX;
                _scratchY[lane] = newY;
            }
            _scratchX[lane][pointCount] = x;
            _scratchY[lane][pointCount] = y;
            pointCount++;
        }
    }
}
