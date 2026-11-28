// =====================================================================
// ENF OcsFFT — App / Controls / NativeFftChart.cs
// ---------------------------------------------------------------------
// High-speed 100% native WPF chart tailored for the FFT Analyzer
// (both SpectrumChart and WaveformChart), replacing SciChart.
//
// Bottlenecks eliminated vs SciChart SimpleLineChart:
//   * Zero X-array allocation on uniform FFT/time traces: stores (Y[], x0, dx)
//   * Zero per-frame array copy or PointBudget downsampling copy: folds
//     visible samples directly into pixel-column (min, max) buckets using
//     reusable scratch arrays (0 LOH traffic per frame)
//   * O(1) index-based viewport culling on uniform frequency/time grids
//   * Two-layer rendering: cached Plot DrawingGroup + lightweight Overlay
//     so cursor dragging, crosshair hover, and box-zoom never rebuild curves
//   * Dirty-checked SetAxisStyle / SetLineStroke (no per-frame relayout)
//   * Overview strip completely inert (no timer, no visual work) when OFF
//   * Standard project interaction: Left-drag = 2D Pan, Right-drag /
//     Ctrl+Left-drag = smooth exponential 2D Zoom, Shift+Left-drag = Box
//     Zoom, Axis-margin drag = 1D Zoom, Wheel = Zoom, Double-click = Fit
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeFftChart : Grid, IZoomableChart, IVerticalPanChart
    {
        public const int LineCount = 9;

        private enum LineKind
        {
            None = 0,
            Uniform = 1,
            Parametric = 2
        }

        private sealed class LineState
        {
            public LineKind Kind;
            public bool Visible = true;
            public bool Scatter;
            public double[] UniformY;
            public double X0;
            public double Dx;
            public double[] ParamX;
            public double[] ParamY;
            public Pen StrokePen;
            public Brush ScatterBrush;
            public Color StrokeColor;
            public double StrokeThickness = 1.5;
            public double[] StrokeDash;
            public bool HasBounds;
            public double MinX, MaxX, MinY, MaxY;
        }

        private sealed class PlotSurface : FrameworkElement
        {
            private readonly NativeFftChart _owner;
            public PlotSurface(NativeFftChart owner)
            {
                _owner = owner;
                ClipToBounds = true;
                Focusable = true;
            }
            protected override void OnRender(DrawingContext dc)
            {
                _owner.RenderPlot(dc, ActualWidth, ActualHeight);
            }
        }

        private sealed class OverlaySurface : FrameworkElement
        {
            private readonly NativeFftChart _owner;
            public OverlaySurface(NativeFftChart owner)
            {
                _owner = owner;
                ClipToBounds = true;
                IsHitTestVisible = false;
            }
            protected override void OnRender(DrawingContext dc)
            {
                _owner.RenderOverlay(dc, ActualWidth, ActualHeight);
            }
        }

        private sealed class OverviewSurface : FrameworkElement
        {
            private readonly NativeFftChart _owner;
            public OverviewSurface(NativeFftChart owner)
            {
                _owner = owner;
                ClipToBounds = true;
            }
            protected override void OnRender(DrawingContext dc)
            {
                _owner.RenderOverview(dc, ActualWidth, ActualHeight);
            }
        }

        // Visual palette (consistent with NativeScopeChart & dark bench theme)
        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(14, 17, 23)));
        private static readonly Brush SurfaceBrush = Freeze(new SolidColorBrush(Color.FromRgb(22, 26, 34)));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(46, 130, 160, 195))), 1.0));
        private static readonly Pen ZeroPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(85, 160, 185, 210))), 1.0));
        private static readonly Pen BorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(64, 76, 94))), 1.0));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(205, 214, 228)));
        private static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromRgb(138, 150, 170)));
        private static readonly Brush RegionFill = Freeze(new SolidColorBrush(Color.FromArgb(42, 255, 92, 92)));
        private static readonly Pen RegionEdgePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(145, 255, 110, 110))), 1.0) { DashStyle = DashStyles.Dash });
        private static readonly Brush RegionLabelBg = Freeze(new SolidColorBrush(Color.FromArgb(190, 26, 20, 24)));
        private static readonly Brush RegionLabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 164, 164)));
        private static readonly Brush MarkerFill = Freeze(new SolidColorBrush(Color.FromRgb(0, 214, 230)));
        private static readonly Pen MarkerLinePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(120, 0, 214, 230))), 1.0) { DashStyle = DashStyles.Dash });
        private static readonly Brush MarkerFillCh1 = Freeze(new SolidColorBrush(Color.FromRgb(255, 160, 48)));
        private static readonly Pen MarkerLinePenCh1 = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(130, 255, 160, 48))), 1.0) { DashStyle = DashStyles.Dash });
        private static readonly Brush MarkerTextBg = Freeze(new SolidColorBrush(Color.FromArgb(205, 16, 21, 29)));
        private static readonly Brush MarkerTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(225, 246, 255)));
        private static readonly Pen CursorAPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 214, 102))), 1.35) { DashStyle = DashStyles.Dash });
        private static readonly Pen CursorBPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(120, 230, 255))), 1.35) { DashStyle = DashStyles.Dash });
        private static readonly Brush CursorABrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 214, 102)));
        private static readonly Brush CursorBBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 230, 255)));
        private static readonly Brush BoxZoomFill = Freeze(new SolidColorBrush(Color.FromArgb(38, 0, 210, 224)));
        private static readonly Pen BoxZoomPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0, 210, 224))), 1.2) { DashStyle = DashStyles.Dash });
        private static readonly Pen CrosshairPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(95, 180, 210, 245))), 0.9) { DashStyle = DashStyles.Dot });
        private static readonly Brush CrosshairBg = Freeze(new SolidColorBrush(Color.FromArgb(210, 16, 20, 28)));
        private static readonly Brush OverviewWindowFill = Freeze(new SolidColorBrush(Color.FromArgb(38, 0, 200, 216)));
        private static readonly Pen OverviewWindowPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0, 200, 216))), 1.2));
        private static readonly Typeface UiTypeface = new Typeface("Segoe UI");
        private static readonly Typeface UiSemiTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface MonoTypeface = new Typeface("Consolas");
        private static readonly Typeface MonoSemiTypeface = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly StreamGeometry MarkerTriangleGeometry = BuildMarkerTriangleGeometry();

        private static StreamGeometry BuildMarkerTriangleGeometry()
        {
            var tri = new StreamGeometry();
            using (var ctx = tri.Open())
            {
                ctx.BeginFigure(new Point(0.0, -2.0), true, true);
                ctx.LineTo(new Point(-4.5, -9.0), true, false);
                ctx.LineTo(new Point(4.5, -9.0), true, false);
            }
            tri.Freeze();
            return tri;
        }

        private static readonly Color[] DefaultColors =
        {
            Color.FromRgb(255, 122, 0),    // 0: Orange (primary / edited)
            Color.FromRgb(0, 200, 216),    // 1: Cyan (reference / before)
            Color.FromRgb(0, 200, 216),    // 2: Cyan (CH2 live trace)
            Color.FromRgb(64, 220, 134),   // 3: Green (hold / detector trace)
            Color.FromRgb(0, 200, 216),    // 4: Cyan dashed (before overlay in bars/comb)
            Color.FromRgb(255, 82, 118),   // 5: Coral/Red (harmonic limits)
            Color.FromRgb(186, 132, 255),  // 6: Violet (CH2 hold / detector trace)
            Color.FromRgb(0, 212, 255),    // 7: Vivid cyan (CH3 live trace)
            Color.FromRgb(255, 220, 90)    // 8: Amber (CH3 hold / detector trace) — dedicated, was colliding with 7
        };

        private readonly LineState[] _lines = new LineState[LineCount];
        private readonly PlotSurface _plotSurface;
        private readonly OverlaySurface _overlaySurface;
        private readonly OverviewSurface _overviewSurface;
        private readonly Border _overviewHost;
        private DispatcherTimer _overviewTimer;

        // Cached Plot layer so mouse moves / cursor drags never rebuild curves
        private DrawingGroup _plotCache;
        private bool _plotDirty = true;
        private double _cachedWidth = -1;
        private double _cachedHeight = -1;
        private int _updateDepth;
        private bool _pendingPlotInvalidate;
        private bool _pendingOverviewInvalidate;

        // Reusable bucket arrays for zero-alloc per-frame envelope folding
        private double[] _bucketX = new double[2048];
        private double[] _bucketMin = new double[2048];
        private double[] _bucketMax = new double[2048];
        private bool[] _bucketHas = new bool[2048];

        // Axis titles, styles, and viewport range
        private string _xTitle = "Frequency (Hz)";
        private string _yTitle = "Level (dB)";
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _xTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle.Si;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _yTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain;
        private bool _autoX = true;
        private bool _autoY = true;
        private bool _autoStickyZoom;
        private bool _userZoomed;
        private double _xMin = 0.0;
        private double _xMax = 1.0;
        private double _yMin = -120.0;
        private double _yMax = 0.0;

        // Regions (stop-bands) & point markers
        private double[] _regionStarts;
        private double[] _regionEnds;
        private string[] _regionLabels;
        private double[] _markerXs;
        private string[] _markerLabels;
        private int[] _markerLines;

        // Cursors
        private bool _showVertCursors;
        private bool _showHorizCursors;
        private double _cursorA;
        private double _cursorB;
        private double _cursorC;
        private double _cursorD;

        // Interaction state
        private bool _panning;
        private bool _dragZooming;
        private int _dragZoomAxisMask; // 1=X, 2=Y, 3=XY
        private double _dragZoomAnchorX;
        private double _dragZoomAnchorY;
        private bool _boxZooming;
        private Point _boxStartPt;
        private Point _boxCurrentPt;
        private int _draggingCursor; // 0=none, 1=A, 2=B, 3=C, 4=D
        private Point _panStartPt;
        private double _panStartXMin, _panStartXMax, _panStartYMin, _panStartYMax;
        private Point _hoverPt = new Point(double.NaN, double.NaN);
        private bool _hoverActive;

        // Overview interaction
        private bool _overviewVisible;
        private bool _overviewDirty;
        private int _ovDragMode; // 0=none, 1=pan, 2=left edge, 3=right edge
        private Point _ovDragStartPt;
        private double _ovDragStartXMin, _ovDragStartXMax;

        public event EventHandler CursorMoved;
        public event EventHandler UserViewChanged;
        public event EventHandler ViewFit;

        /// <summary>When true (for low-rate time-domain waveforms with sparse visible samples),
        /// applies gentle overshoot-clamped Catmull-Rom interpolation when visible <= 180 samples.</summary>
        public bool SmoothLowDensityWaveform { get; set; }

        public NativeFftChart()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < LineCount; i++)
            {
                double thick = i == 0 ? 1.8 : (i == 4 ? 1.25 : 1.35);
                double[] dash = i == 4 ? new[] { 4.0, 3.0 } : null;
                _lines[i] = new LineState
                {
                    StrokeColor = DefaultColors[i],
                    StrokeThickness = thick,
                    StrokeDash = dash,
                    StrokePen = BuildPen(DefaultColors[i], thick, dash),
                    ScatterBrush = Freeze(new SolidColorBrush(DefaultColors[i]))
                };
            }

            var plotHost = new Grid();
            _plotSurface = new PlotSurface(this);
            _overlaySurface = new OverlaySurface(this);
            plotHost.Children.Add(_plotSurface);
            plotHost.Children.Add(_overlaySurface);

            _plotSurface.MouseLeftButtonDown += OnPlotLeftDown;
            _plotSurface.MouseRightButtonDown += OnPlotRightDown;
            _plotSurface.MouseMove += OnPlotMouseMove;
            _plotSurface.MouseLeftButtonUp += OnPlotLeftUp;
            _plotSurface.MouseRightButtonUp += OnPlotRightUp;
            _plotSurface.MouseWheel += OnPlotMouseWheel;
            _plotSurface.MouseLeave += delegate
            {
                if (_hoverActive)
                {
                    _hoverActive = false;
                    _overlaySurface.InvalidateVisual();
                }
            };
            Grid.SetRow(plotHost, 0);
            Children.Add(plotHost);

            _overviewSurface = new OverviewSurface(this);
            _overviewSurface.MouseLeftButtonDown += OnOverviewMouseDown;
            _overviewSurface.MouseMove += OnOverviewMouseMove;
            _overviewSurface.MouseLeftButtonUp += OnOverviewMouseUp;
            _overviewSurface.MouseWheel += OnOverviewMouseWheel;

            var ovGrid = new Grid();
            ovGrid.Children.Add(_overviewSurface);
            ovGrid.Children.Add(new TextBlock
            {
                Text = "OVERVIEW  (drag window to pan · drag edges to zoom · 2x click to fit)",
                FontSize = 9,
                Foreground = DimBrush,
                Margin = new Thickness(6, 2, 0, 0),
                IsHitTestVisible = false
            });
            _overviewHost = new Border
            {
                Height = 68,
                Margin = new Thickness(0, 4, 0, 0),
                Background = SurfaceBrush,
                BorderBrush = new SolidColorBrush(Color.FromRgb(58, 58, 66)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                ClipToBounds = true,
                Visibility = Visibility.Collapsed,
                Child = ovGrid
            };
            Grid.SetRow(_overviewHost, 1);
            Children.Add(_overviewHost);

            Unloaded += delegate
            {
                if (_overviewTimer != null) _overviewTimer.Stop();
            };
        }

        public int PointBudget
        {
            get
            {
                double w = _plotSurface != null && _plotSurface.ActualWidth > 100
                    ? _plotSurface.ActualWidth : 1280.0;
                int budget = (int)Math.Ceiling(w * 2.0);
                if (budget < 1024) budget = 1024;
                if (budget > 16384) budget = 16384;
                return budget;
            }
        }

        public bool AutoStickyZoom
        {
            get { return _autoStickyZoom; }
            set { _autoStickyZoom = value; }
        }

        public bool IsOverviewVisible
        {
            get { return _overviewVisible; }
            set
            {
                if (_overviewVisible == value) return;
                _overviewVisible = value;
                _overviewHost.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                if (value)
                {
                    if (_overviewTimer == null)
                    {
                        _overviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                        _overviewTimer.Tick += delegate
                        {
                            if (_overviewVisible && _overviewDirty)
                            {
                                _overviewDirty = false;
                                _overviewSurface.InvalidateVisual();
                            }
                        };
                    }
                    _overviewTimer.Start();
                    _overviewDirty = false;
                    _overviewSurface.InvalidateVisual();
                }
                else if (_overviewTimer != null)
                {
                    _overviewTimer.Stop();
                }
            }
        }

        public void SetAxisStyle(string xTitle, string yTitle, Enf.OcsFFT.Charting.Views.AxisTickStyle xTicks, Enf.OcsFFT.Charting.Views.AxisTickStyle yTicks)
        {
            string nx = xTitle ?? "";
            string ny = yTitle ?? "";
            if (string.Equals(_xTitle, nx, StringComparison.Ordinal)
                && string.Equals(_yTitle, ny, StringComparison.Ordinal)
                && _xTickStyle == xTicks
                && _yTickStyle == yTicks)
            {
                return; // Dirty-check eliminates per-frame axis relayout
            }
            _xTitle = nx;
            _yTitle = ny;
            _xTickStyle = xTicks;
            _yTickStyle = yTicks;
            InvalidatePlot();
        }

        public void SetAxisAutoRange(bool xAxis, bool yAxis)
        {
            if (_autoX == xAxis && _autoY == yAxis) return;
            _autoX = xAxis;
            _autoY = yAxis;
            if ((_autoX || _autoY) && !(_autoStickyZoom && _userZoomed))
            {
                FitDataBounds(_autoX, _autoY);
                InvalidatePlot();
            }
        }

        public bool IsUserZoomed { get { return _userZoomed; } }

        public void BeginUpdate()
        {
            _updateDepth++;
        }

        public void EndUpdate()
        {
            if (_updateDepth <= 0)
            {
                _updateDepth = 0;
                return;
            }
            _updateDepth--;
            if (_updateDepth == 0)
            {
                if (_pendingPlotInvalidate)
                {
                    _pendingPlotInvalidate = false;
                    InvalidatePlot();
                }
                if (_pendingOverviewInvalidate)
                {
                    _pendingOverviewInvalidate = false;
                    if (_overviewVisible) _overviewSurface.InvalidateVisual();
                }
            }
        }

        public void SetXRange(double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max)) return;
            if (max <= min) max = min + 1e-9;
            if (Math.Abs(_xMin - min) <= 1e-12 && Math.Abs(_xMax - max) <= 1e-12) return;
            _xMin = min;
            _xMax = max;
            InvalidatePlot();
            if (_overviewVisible)
            {
                if (_updateDepth > 0) _pendingOverviewInvalidate = true;
                else _overviewSurface.InvalidateVisual();
            }
        }

        public void SetYRange(double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max)) return;
            if (max <= min) max = min + 1e-9;
            if (Math.Abs(_yMin - min) <= 1e-12 && Math.Abs(_yMax - max) <= 1e-12) return;
            _yMin = min;
            _yMax = max;
            InvalidatePlot();
        }

        public bool TryGetVisibleXRange(out double min, out double max)
        {
            min = _xMin;
            max = _xMax;
            return !double.IsNaN(min) && !double.IsNaN(max) && max > min;
        }

        public void SetLineStroke(int line, byte r, byte g, byte b, double thickness, double[] dashPattern)
        {
            if (line < 0 || line >= LineCount) return;
            var ls = _lines[line];
            Color nextColor = Color.FromRgb(r, g, b);
            double nextThick = thickness > 0 ? thickness : 1.0;
            if (ls.StrokeColor == nextColor
                && Math.Abs(ls.StrokeThickness - nextThick) < 1e-6
                && DashEqual(ls.StrokeDash, dashPattern))
            {
                return;
            }
            ls.StrokeColor = nextColor;
            ls.StrokeThickness = nextThick;
            ls.StrokeDash = dashPattern == null ? null : (double[])dashPattern.Clone();
            ls.StrokePen = BuildPen(nextColor, nextThick, ls.StrokeDash);
            ls.ScatterBrush = Freeze(new SolidColorBrush(nextColor));
            InvalidatePlot();
        }

        public void SetScatterMode(int line, bool on)
        {
            if (line < 0 || line >= LineCount) return;
            var ls = _lines[line];
            if (ls.Scatter == on) return;
            ls.Scatter = on;
            InvalidatePlot();
        }

        private static bool DashEqual(double[] a, double[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i] - b[i]) > 1e-6) return false;
            }
            return true;
        }

        public void SetLineData(int line, double[] samples, double sampleRateHz, int maxPoints)
        {
            SetLineData(line, samples, sampleRateHz, 0.0, maxPoints);
        }

        public void SetLineData(int line, double[] samples, double sampleRateHz, double x0, int maxPoints)
        {
            if (line < 0 || line >= LineCount) return;
            if (samples == null) throw new ArgumentNullException("samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(x0) || double.IsInfinity(x0)) x0 = 0.0;

            var ls = _lines[line];
            ls.Kind = LineKind.Uniform;
            ls.UniformY = samples;
            ls.X0 = x0;
            ls.Dx = 1.0 / sampleRateHz;
            ls.ParamX = null;
            ls.ParamY = null;
            ComputeUniformBounds(ls);

            if ((_autoX || _autoY) && !(_autoStickyZoom && _userZoomed))
            {
                FitDataBounds(_autoX, _autoY);
            }
            InvalidatePlot();
            if (_overviewVisible) _overviewDirty = true;
        }

        public void SetParametricData(int line, double[] xs, double[] ys)
        {
            if (line < 0 || line >= LineCount) return;
            if (xs == null || ys == null)
            {
                ClearLine(line);
                return;
            }
            var ls = _lines[line];
            ls.Kind = LineKind.Parametric;
            ls.ParamX = xs;
            ls.ParamY = ys;
            ls.UniformY = null;
            ComputeParametricBounds(ls);

            if ((_autoX || _autoY) && !(_autoStickyZoom && _userZoomed))
            {
                FitDataBounds(_autoX, _autoY);
            }
            InvalidatePlot();
            if (_overviewVisible) _overviewDirty = true;
        }

        public void SetPreparedStaticData(int line, double[] values, int sourceCount,
            int stride, double sampleRateHz, double t0Seconds)
        {
            if (line < 0 || line >= LineCount) return;
            if (values == null) throw new ArgumentNullException("values");
            if (sourceCount < 1 || stride < 1 || stride > sourceCount)
                throw new ArgumentOutOfRangeException("sourceCount", "A positive source and valid stride are required.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            long bucketCount = ((long)sourceCount + stride - 1) / stride;
            long expected = stride == 1 ? bucketCount : bucketCount * 2;
            if (expected > 40000 || values.Length != expected)
                throw new ArgumentException("Prepared static values have an invalid shape or exceed the 40,000-point limit.", "values");
            double lastX = t0Seconds + ((bucketCount - 1) * stride) / sampleRateHz;
            if (double.IsNaN(lastX) || double.IsInfinity(lastX))
                throw new ArgumentException("The prepared static time axis is outside the supported range.", "sampleRateHz");
            for (int i = 0; i < values.Length; i++)
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    throw new ArgumentException("Prepared static values must be finite.", "values");

            if (stride == 1)
            {
                SetLineData(line, values, sampleRateHz, t0Seconds, values.Length);
                return;
            }
            var x = new double[values.Length];
            for (int bucket = 0; bucket < bucketCount; bucket++)
            {
                double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;
                x[bucket * 2] = bx;
                x[bucket * 2 + 1] = bx;
            }
            SetParametricData(line, x, values);
        }

        public void ClearMarkers()
        {
            ClearRegionMarkers();
            ClearPointMarkers();
        }

        public void ClearLine(int line)
        {
            if (line < 0 || line >= LineCount) return;
            var ls = _lines[line];
            if (ls.Kind == LineKind.None) return;
            ls.Kind = LineKind.None;
            ls.UniformY = null;
            ls.ParamX = null;
            ls.ParamY = null;
            ls.HasBounds = false;
            InvalidatePlot();
            if (_overviewVisible) _overviewDirty = true;
        }

        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                var ls = _lines[i];
                ls.Kind = LineKind.None;
                ls.UniformY = null;
                ls.ParamX = null;
                ls.ParamY = null;
                ls.HasBounds = false;
            }
            _regionStarts = null;
            _regionEnds = null;
            _regionLabels = null;
            _markerXs = null;
            _markerLabels = null;
            _markerLines = null;
            InvalidatePlot();
            if (_overviewVisible) _overviewDirty = true;
        }

        public void SetRegionMarkers(double[] starts, double[] ends, string[] labels)
        {
            _regionStarts = starts;
            _regionEnds = ends;
            _regionLabels = labels;
            InvalidatePlot();
        }

        public void ClearRegionMarkers()
        {
            if (_regionStarts == null && _regionEnds == null) return;
            _regionStarts = null;
            _regionEnds = null;
            _regionLabels = null;
            InvalidatePlot();
        }

        public void SetPointMarkers(double[] xs, string[] labels)
        {
            SetPointMarkers(xs, labels, null);
        }

        public void SetPointMarkers(double[] xs, string[] labels, int[] lineIndices)
        {
            _markerXs = xs;
            _markerLabels = labels;
            _markerLines = lineIndices;
            InvalidatePlot();
        }

        public void ClearPointMarkers()
        {
            if (_markerXs == null && _markerLabels == null && _markerLines == null) return;
            _markerXs = null;
            _markerLabels = null;
            _markerLines = null;
            InvalidatePlot();
        }

        public void SetCursors(bool vertical, bool horizontal, double xA, double xB, double yC, double yD)
        {
            if (_showVertCursors == vertical && _showHorizCursors == horizontal
                && Math.Abs(_cursorA - xA) < 1e-12 && Math.Abs(_cursorB - xB) < 1e-12
                && Math.Abs(_cursorC - yC) < 1e-12 && Math.Abs(_cursorD - yD) < 1e-12)
            {
                return;
            }
            _showVertCursors = vertical;
            _showHorizCursors = horizontal;
            _cursorA = xA;
            _cursorB = xB;
            _cursorC = yC;
            _cursorD = yD;
            _overlaySurface.InvalidateVisual();
        }

        public void GetCursorPositions(out double xA, out double xB, out double yC, out double yD)
        {
            xA = _cursorA;
            xB = _cursorB;
            yC = _cursorC;
            yD = _cursorD;
        }

        public bool TryGetDrawnValueAt(int line, double x, out double value)
        {
            value = 0.0;
            if (line < 0 || line >= LineCount || double.IsNaN(x) || double.IsInfinity(x)) return false;
            var ls = _lines[line];
            if (!ls.Visible || ls.Kind == LineKind.None) return false;
            if (ls.Kind == LineKind.Uniform)
            {
                double[] ys = ls.UniformY;
                if (ys == null || ys.Length == 0 || ls.Dx <= 0) return false;
                int idx = (int)Math.Round((x - ls.X0) / ls.Dx);
                if (idx < 0) idx = 0;
                if (idx >= ys.Length) idx = ys.Length - 1;
                double y = ys[idx];
                if (double.IsNaN(y) || double.IsInfinity(y)) return false;
                value = y;
                return true;
            }
            if (ls.Kind == LineKind.Parametric && ls.ParamX != null && ls.ParamY != null)
            {
                int n = Math.Min(ls.ParamX.Length, ls.ParamY.Length);
                if (n == 0) return false;
                double bestDist = double.MaxValue;
                int bestIdx = -1;
                for (int i = 0; i < n; i++)
                {
                    double px = ls.ParamX[i];
                    double py = ls.ParamY[i];
                    if (double.IsNaN(px) || double.IsNaN(py)) continue;
                    double d = Math.Abs(px - x);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                {
                    value = ls.ParamY[bestIdx];
                    return true;
                }
            }
            return false;
        }

        // =====================================================================
        // IZoomableChart / IVerticalPanChart
        // =====================================================================

        public void ZoomIn()
        {
            ZoomAround(0.5 * (_xMin + _xMax), 0.5 * (_yMin + _yMax), 0.72, 1.0);
        }

        public void ZoomOut()
        {
            ZoomAround(0.5 * (_xMin + _xMax), 0.5 * (_yMin + _yMax), 1.38, 1.0);
        }

        public void ZoomExtents()
        {
            _userZoomed = false;
            FitDataBounds(true, true);
            InvalidatePlot();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            if (ViewFit != null) ViewFit(this, EventArgs.Empty);
        }

        public void PanX(double fractionOfWidth)
        {
            double span = _xMax - _xMin;
            if (span <= 0) return;
            double shift = span * fractionOfWidth;
            _xMin += shift;
            _xMax += shift;
            _userZoomed = true;
            InvalidatePlot();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            NotifyUserViewChanged();
        }

        public void PanY(double fractionOfHeight)
        {
            double span = _yMax - _yMin;
            if (span <= 0) return;
            double shift = span * fractionOfHeight;
            _yMin += shift;
            _yMax += shift;
            _userZoomed = true;
            InvalidatePlot();
            NotifyUserViewChanged();
        }

        public void JumpStart()
        {
            double dMin, dMax;
            if (!TryGetAllDataXBounds(out dMin, out dMax)) return;
            double span = _xMax - _xMin;
            if (span <= 0) return;
            _xMin = dMin;
            _xMax = dMin + span;
            _userZoomed = true;
            InvalidatePlot();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            NotifyUserViewChanged();
        }

        public void JumpEnd()
        {
            double dMin, dMax;
            if (!TryGetAllDataXBounds(out dMin, out dMax)) return;
            double span = _xMax - _xMin;
            if (span <= 0) return;
            _xMax = dMax;
            _xMin = dMax - span;
            _userZoomed = true;
            InvalidatePlot();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            NotifyUserViewChanged();
        }

        private void ZoomAround(double cx, double cy, double factorX, double factorY)
        {
            double nextXMin = cx - (cx - _xMin) * factorX;
            double nextXMax = cx + (_xMax - cx) * factorX;
            double nextYMin = cy - (cy - _yMin) * factorY;
            double nextYMax = cy + (_yMax - cy) * factorY;
            if (nextXMax - nextXMin > 1e-12 && !double.IsInfinity(nextXMin) && !double.IsInfinity(nextXMax))
            {
                _xMin = nextXMin;
                _xMax = nextXMax;
            }
            if (nextYMax - nextYMin > 1e-12 && !double.IsInfinity(nextYMin) && !double.IsInfinity(nextYMax))
            {
                _yMin = nextYMin;
                _yMax = nextYMax;
            }
            _userZoomed = true;
            InvalidatePlot();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            NotifyUserViewChanged();
        }

        // =====================================================================
        // Bounds Computation & Plot Geometry
        // =====================================================================

        private static void ComputeUniformBounds(LineState ls)
        {
            double[] ys = ls.UniformY;
            if (ys == null || ys.Length == 0 || ls.Dx <= 0)
            {
                ls.HasBounds = false;
                return;
            }
            ls.MinX = ls.X0;
            ls.MaxX = ls.X0 + (ys.Length - 1) * ls.Dx;
            if (ls.MaxX <= ls.MinX) ls.MaxX = ls.MinX + ls.Dx;

            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < ys.Length; i++)
            {
                double v = ys[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < minY) minY = v;
                if (v > maxY) maxY = v;
            }
            if (double.IsInfinity(minY))
            {
                ls.HasBounds = false;
                return;
            }
            ls.MinY = minY;
            ls.MaxY = maxY;
            ls.HasBounds = true;
        }

        private static void ComputeParametricBounds(LineState ls)
        {
            double[] xs = ls.ParamX;
            double[] ys = ls.ParamY;
            if (xs == null || ys == null) { ls.HasBounds = false; return; }
            int n = Math.Min(xs.Length, ys.Length);
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i], y = ys[i];
                if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            if (double.IsInfinity(minX) || double.IsInfinity(minY))
            {
                ls.HasBounds = false;
                return;
            }
            ls.MinX = minX;
            ls.MaxX = maxX > minX ? maxX : minX + 1.0;
            ls.MinY = minY;
            ls.MaxY = maxY;
            ls.HasBounds = true;
        }

        private bool TryGetAllDataXBounds(out double minX, out double maxX)
        {
            minX = double.PositiveInfinity;
            maxX = double.NegativeInfinity;
            for (int i = 0; i < LineCount; i++)
            {
                var ls = _lines[i];
                if (!ls.Visible || !ls.HasBounds) continue;
                if (ls.MinX < minX) minX = ls.MinX;
                if (ls.MaxX > maxX) maxX = ls.MaxX;
            }
            return !double.IsInfinity(minX) && maxX > minX;
        }

        private void FitDataBounds(bool fitX, bool fitY)
        {
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < LineCount; i++)
            {
                var ls = _lines[i];
                if (!ls.Visible || !ls.HasBounds) continue;
                if (ls.MinX < minX) minX = ls.MinX;
                if (ls.MaxX > maxX) maxX = ls.MaxX;
                if (ls.MinY < minY) minY = ls.MinY;
                if (ls.MaxY > maxY) maxY = ls.MaxY;
            }
            if (fitX && !double.IsInfinity(minX))
            {
                _xMin = minX;
                _xMax = maxX > minX ? maxX : minX + 1.0;
            }
            if (fitY && !double.IsInfinity(minY))
            {
                double span = maxY - minY;
                double pad = span > 1e-12 ? span * 0.08 : Math.Max(0.1, Math.Abs(minY) * 0.1);
                _yMin = minY - pad;
                _yMax = maxY + pad;
            }
        }

        private void InvalidatePlot()
        {
            _plotDirty = true;
            if (_updateDepth > 0)
            {
                _pendingPlotInvalidate = true;
                return;
            }
            _plotSurface.InvalidateVisual();
            _overlaySurface.InvalidateVisual();
        }

        private static Rect PlotRect(double w, double h)
        {
            const double left = 64.0, top = 12.0, right = 14.0, bottom = 38.0;
            double pw = w - left - right;
            double ph = h - top - bottom;
            if (pw <= 4.0 || ph <= 4.0) return Rect.Empty;
            return new Rect(left, top, pw, ph);
        }

        private double XToScreen(double x, Rect plot)
        {
            double span = _xMax - _xMin;
            if (span <= 0) return plot.Left;
            return plot.Left + ((x - _xMin) / span) * plot.Width;
        }

        private double YToScreen(double y, Rect plot)
        {
            double span = _yMax - _yMin;
            if (span <= 0) return plot.Bottom;
            return plot.Bottom - ((y - _yMin) / span) * plot.Height;
        }

        private double ScreenToX(double px, Rect plot)
        {
            return _xMin + ((px - plot.Left) / Math.Max(1.0, plot.Width)) * (_xMax - _xMin);
        }

        private double ScreenToY(double py, Rect plot)
        {
            return _yMin + ((plot.Bottom - py) / Math.Max(1.0, plot.Height)) * (_yMax - _yMin);
        }

        // =====================================================================
        // Plot Rendering (Cached DrawingGroup — rebuilt only when data/range changes)
        // =====================================================================

        private void RenderPlot(DrawingContext dc, double width, double height)
        {
            if (width <= 2 || height <= 2) return;
            if (_plotCache == null || _plotDirty
                || Math.Abs(_cachedWidth - width) > 0.5
                || Math.Abs(_cachedHeight - height) > 0.5)
            {
                _cachedWidth = width;
                _cachedHeight = height;
                _plotDirty = false;
                var group = new DrawingGroup();
                using (DrawingContext gdc = group.Open())
                {
                    BuildPlotScene(gdc, width, height);
                }
                group.Freeze();
                _plotCache = group;
            }
            dc.DrawDrawing(_plotCache);
        }

        private void BuildPlotScene(DrawingContext dc, double width, double height)
        {
            dc.DrawRectangle(BgBrush, null, new Rect(0, 0, width, height));
            Rect plot = PlotRect(width, height);
            if (plot.IsEmpty) return;

            dc.DrawRectangle(SurfaceBrush, null, plot);

            // Grid & Axis ticks
            double[] xTicks = BuildNiceTicks(_xMin, _xMax, Math.Max(4, (int)(plot.Width / 95.0)));
            double[] yTicks = BuildNiceTicks(_yMin, _yMax, Math.Max(4, (int)(plot.Height / 50.0)));

            for (int i = 0; i < xTicks.Length; i++)
            {
                double sx = XToScreen(xTicks[i], plot);
                if (sx >= plot.Left - 0.5 && sx <= plot.Right + 0.5)
                {
                    dc.DrawLine(Math.Abs(xTicks[i]) < 1e-12 ? ZeroPen : GridPen,
                        new Point(sx, plot.Top), new Point(sx, plot.Bottom));
                }
            }
            for (int i = 0; i < yTicks.Length; i++)
            {
                double sy = YToScreen(yTicks[i], plot);
                if (sy >= plot.Top - 0.5 && sy <= plot.Bottom + 0.5)
                {
                    dc.DrawLine(Math.Abs(yTicks[i]) < 1e-12 ? ZeroPen : GridPen,
                        new Point(plot.Left, sy), new Point(plot.Right, sy));
                }
            }

            // Clipped region shading + lines + point markers
            dc.PushClip(new RectangleGeometry(plot));
            DrawRegions(dc, plot);

            // Draw lines in back-to-front priority — CH3 vivid cyan (7) on TOP for triple visibility (was 7 first = bottom, hid behind CH1/CH2); 8 is CH3 hold behind spectra so live stays on top
            int[] drawOrder = { 8, 6, 5, 4, 3, 2, 1, 0, 7 };
            for (int k = 0; k < drawOrder.Length; k++)
            {
                int idx = drawOrder[k];
                if (idx >= LineCount) continue;
                var ls = _lines[idx];
                if (!ls.Visible || ls.Kind == LineKind.None) continue;
                if (ls.Scatter)
                {
                    DrawScatter(dc, plot, ls);
                }
                else if (ls.Kind == LineKind.Uniform)
                {
                    DrawUniformLine(dc, plot, ls.StrokePen, ls.UniformY, ls.X0, ls.Dx);
                }
                else
                {
                    DrawParametricLine(dc, plot, ls.StrokePen, ls.ParamX, ls.ParamY);
                }
            }

            DrawPointMarkers(dc, plot);
            dc.Pop();

            // Plot border & axis labels
            dc.DrawRectangle(null, BorderPen, plot);
            DrawAxesLabels(dc, width, height, plot, xTicks, yTicks);
        }

        private void DrawRegions(DrawingContext dc, Rect plot)
        {
            if (_regionStarts == null || _regionEnds == null) return;
            int n = Math.Min(_regionStarts.Length, _regionEnds.Length);
            for (int i = 0; i < n; i++)
            {
                double s = _regionStarts[i];
                double e = _regionEnds[i];
                if (e <= _xMin || s >= _xMax) continue;
                double sx = Math.Max(plot.Left, XToScreen(s, plot));
                double ex = Math.Min(plot.Right, XToScreen(e, plot));
                if (ex <= sx) continue;
                var rect = new Rect(sx, plot.Top, ex - sx, plot.Height);
                dc.DrawRectangle(RegionFill, null, rect);
                dc.DrawLine(RegionEdgePen, new Point(sx, plot.Top), new Point(sx, plot.Bottom));
                dc.DrawLine(RegionEdgePen, new Point(ex, plot.Top), new Point(ex, plot.Bottom));
                if (_regionLabels != null && i < _regionLabels.Length && !string.IsNullOrEmpty(_regionLabels[i]))
                {
                    var ft = MakeText(_regionLabels[i], 10.0, RegionLabelBrush, UiTypeface, FontWeights.SemiBold);
                    double tx = Math.Min(ex - ft.Width - 4, sx + 4);
                    if (tx >= plot.Left && ft.Width + 6 <= ex - sx + 40)
                    {
                        dc.DrawRectangle(RegionLabelBg, null, new Rect(tx - 2, plot.Top + 4, ft.Width + 4, ft.Height + 2));
                        dc.DrawText(ft, new Point(tx, plot.Top + 5));
                    }
                }
            }
        }

        private void DrawUniformLine(DrawingContext dc, Rect plot, Pen pen, double[] ys, double x0, double dx)
        {
            if (ys == null || ys.Length < 2 || dx <= 0) return;
            int n = ys.Length;
            int iStart = (int)Math.Floor((_xMin - x0) / dx) - 1;
            int iEnd = (int)Math.Ceiling((_xMax - x0) / dx) + 1;
            if (iStart < 0) iStart = 0;
            if (iEnd >= n) iEnd = n - 1;
            if (iEnd <= iStart) return;

            int visible = iEnd - iStart + 1;
            int maxCols = Math.Max(64, (int)Math.Ceiling(plot.Width));

            var geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                bool open = false;
                if (SmoothLowDensityWaveform && pen != null && pen.DashStyle == null
                    && visible >= 4 && visible <= 180)
                {
                    const int SubSteps = 4;
                    for (int i = iStart; i < iEnd; i++)
                    {
                        double y1 = ys[i];
                        double y2 = ys[i + 1];
                        if (double.IsNaN(y1) || double.IsInfinity(y1) || double.IsNaN(y2) || double.IsInfinity(y2))
                        {
                            open = false;
                            continue;
                        }
                        double y0 = (i > 0 && !double.IsNaN(ys[i - 1]) && !double.IsInfinity(ys[i - 1])) ? ys[i - 1] : y1;
                        double y3 = (i + 2 < n && !double.IsNaN(ys[i + 2]) && !double.IsInfinity(ys[i + 2])) ? ys[i + 2] : y2;
                        double x1 = x0 + i * dx;
                        double x2 = x0 + (i + 1) * dx;
                        double segMin = Math.Min(y1, y2) - 0.12 * Math.Abs(y2 - y1);
                        double segMax = Math.Max(y1, y2) + 0.12 * Math.Abs(y2 - y1);
                        if (!open)
                        {
                            ctx.BeginFigure(new Point(XToScreen(x1, plot), YToScreen(y1, plot)), false, false);
                            open = true;
                        }
                        for (int s = 1; s <= SubSteps; s++)
                        {
                            double t = (double)s / SubSteps;
                            double t2 = t * t;
                            double t3 = t2 * t;
                            double yInterp = 0.5 * ((2.0 * y1)
                                + (-y0 + y2) * t
                                + (2.0 * y0 - 5.0 * y1 + 4.0 * y2 - y3) * t2
                                + (-y0 + 3.0 * y1 - 3.0 * y2 + y3) * t3);
                            if (yInterp < segMin) yInterp = segMin;
                            if (yInterp > segMax) yInterp = segMax;
                            double xInterp = x1 + (x2 - x1) * t;
                            ctx.LineTo(new Point(XToScreen(xInterp, plot), YToScreen(yInterp, plot)), true, false);
                        }
                    }
                }
                else if (visible <= maxCols * 2)
                {
                    for (int i = iStart; i <= iEnd; i++)
                    {
                        double y = ys[i];
                        if (double.IsNaN(y) || double.IsInfinity(y)) { open = false; continue; }
                        Point pt = new Point(XToScreen(x0 + i * dx, plot), YToScreen(y, plot));
                        if (!open) { ctx.BeginFigure(pt, false, false); open = true; }
                        else ctx.LineTo(pt, true, false);
                    }
                }
                else
                {
                    if (_bucketX.Length < maxCols)
                    {
                        int cap = Math.Max(maxCols, _bucketX.Length * 2);
                        _bucketX = new double[cap];
                        _bucketMin = new double[cap];
                        _bucketMax = new double[cap];
                        _bucketHas = new bool[cap];
                    }
                    Array.Clear(_bucketHas, 0, maxCols);

                    double xSpan = _xMax - _xMin;
                    double invSpan = maxCols / Math.Max(1e-18, xSpan);
                    for (int i = iStart; i <= iEnd; i++)
                    {
                        double y = ys[i];
                        if (double.IsNaN(y) || double.IsInfinity(y)) continue;
                        double x = x0 + i * dx;
                        int b = (int)((x - _xMin) * invSpan);
                        if (b < 0) b = 0;
                        else if (b >= maxCols) b = maxCols - 1;
                        if (!_bucketHas[b])
                        {
                            _bucketHas[b] = true;
                            _bucketX[b] = _xMin + (b + 0.5) / invSpan;
                            _bucketMin[b] = y;
                            _bucketMax[b] = y;
                        }
                        else
                        {
                            if (y < _bucketMin[b]) _bucketMin[b] = y;
                            if (y > _bucketMax[b]) _bucketMax[b] = y;
                        }
                    }

                    for (int b = 0; b < maxCols; b++)
                    {
                        if (!_bucketHas[b]) { open = false; continue; }
                        double px = XToScreen(_bucketX[b], plot);
                        Point pMin = new Point(px, YToScreen(_bucketMin[b], plot));
                        Point pMax = new Point(px, YToScreen(_bucketMax[b], plot));
                        if (!open) { ctx.BeginFigure(pMin, false, false); open = true; }
                        else ctx.LineTo(pMin, true, false);
                        if (Math.Abs(pMax.Y - pMin.Y) > 0.35) ctx.LineTo(pMax, true, false);
                    }
                }
            }
            geom.Freeze();
            dc.DrawGeometry(null, pen, geom);
        }

        private void DrawParametricLine(DrawingContext dc, Rect plot, Pen pen, double[] xs, double[] ys)
        {
            if (xs == null || ys == null) return;
            int n = Math.Min(xs.Length, ys.Length);
            if (n < 2) return;
            var geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                bool open = false;
                for (int i = 0; i < n; i++)
                {
                    double x = xs[i], y = ys[i];
                    if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y))
                    {
                        open = false;
                        continue;
                    }
                    Point pt = new Point(XToScreen(x, plot), YToScreen(y, plot));
                    if (!open) { ctx.BeginFigure(pt, false, false); open = true; }
                    else ctx.LineTo(pt, true, false);
                }
            }
            geom.Freeze();
            dc.DrawGeometry(null, pen, geom);
        }

        private void DrawScatter(DrawingContext dc, Rect plot, LineState ls)
        {
            Brush brush = ls.ScatterBrush ?? (ls.StrokePen != null ? ls.StrokePen.Brush : TextBrush);
            if (ls.Kind == LineKind.Parametric)
            {
                double[] xs = ls.ParamX;
                double[] ys = ls.ParamY;
                if (xs == null || ys == null) return;
                int n = Math.Min(xs.Length, ys.Length);
                if (n <= 0) return;
                double half = n <= 512 ? 2.6 : 1.3;
                int wPx = Math.Max(1, (int)Math.Ceiling(plot.Width));
                int hPx = Math.Max(1, (int)Math.Ceiling(plot.Height));
                bool dedup = n > 2048;
                bool[] seen = dedup ? new bool[wPx * hPx] : null;
                var geom = new StreamGeometry();
                using (StreamGeometryContext ctx = geom.Open())
                {
                    for (int i = 0; i < n; i++)
                    {
                        double x = xs[i], y = ys[i];
                        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) continue;
                        if (x < _xMin || x > _xMax || y < _yMin || y > _yMax) continue;
                        double sx = XToScreen(x, plot);
                        double sy = YToScreen(y, plot);
                        if (dedup)
                        {
                            int ix = (int)(sx - plot.Left);
                            int iy = (int)(sy - plot.Top);
                            if (ix < 0 || ix >= wPx || iy < 0 || iy >= hPx) continue;
                            int cell = iy * wPx + ix;
                            if (seen[cell]) continue;
                            seen[cell] = true;
                        }
                        ctx.BeginFigure(new Point(sx - half, sy - half), true, true);
                        ctx.LineTo(new Point(sx + half, sy - half), true, false);
                        ctx.LineTo(new Point(sx + half, sy + half), true, false);
                        ctx.LineTo(new Point(sx - half, sy + half), true, false);
                    }
                }
                geom.Freeze();
                dc.DrawGeometry(brush, null, geom);
            }
            else if (ls.Kind == LineKind.Uniform && ls.UniformY != null && ls.Dx > 0)
            {
                double[] ys = ls.UniformY;
                int n = ys.Length;
                double half = n <= 512 ? 2.6 : 1.3;
                var geom = new StreamGeometry();
                using (StreamGeometryContext ctx = geom.Open())
                {
                    for (int i = 0; i < n; i++)
                    {
                        double x = ls.X0 + i * ls.Dx;
                        double y = ys[i];
                        if (double.IsNaN(y) || double.IsInfinity(y)) continue;
                        if (x < _xMin || x > _xMax || y < _yMin || y > _yMax) continue;
                        double sx = XToScreen(x, plot);
                        double sy = YToScreen(y, plot);
                        ctx.BeginFigure(new Point(sx - half, sy - half), true, true);
                        ctx.LineTo(new Point(sx + half, sy - half), true, false);
                        ctx.LineTo(new Point(sx + half, sy + half), true, false);
                        ctx.LineTo(new Point(sx - half, sy + half), true, false);
                    }
                }
                geom.Freeze();
                dc.DrawGeometry(brush, null, geom);
            }
        }

        private void DrawPointMarkers(DrawingContext dc, Rect plot)
        {
            if (_markerXs == null || _markerXs.Length == 0) return;
            var placedRects = new List<Rect>(_markerXs.Length);
            for (int i = 0; i < _markerXs.Length; i++)
            {
                double x = _markerXs[i];
                if (x < _xMin || x > _xMax) continue;
                int lineIdx = (_markerLines != null && i < _markerLines.Length && _markerLines[i] >= 0)
                    ? _markerLines[i] : 0;
                bool useCh1Accent = _markerLines != null && lineIdx == 0;
                Pen guidePen = useCh1Accent ? MarkerLinePenCh1 : MarkerLinePen;
                Brush triFill = useCh1Accent ? MarkerFillCh1 : MarkerFill;
                double sx = XToScreen(x, plot);
                double yVal;
                double sy = TryGetDrawnValueAt(lineIdx, x, out yVal)
                    ? YToScreen(yVal, plot)
                    : plot.Top + 14.0;
                if (sy < plot.Top + 10.0) sy = plot.Top + 10.0;
                if (sy > plot.Bottom - 6.0) sy = plot.Bottom - 6.0;

                // Vertical dashed marker guide across the spectrum plot
                dc.DrawLine(guidePen, new Point(sx, plot.Top), new Point(sx, plot.Bottom));

                // Crisp downward diamond/triangle pointer (reuses frozen unit StreamGeometry)
                dc.PushTransform(new TranslateTransform(sx, sy));
                dc.DrawGeometry(triFill, null, MarkerTriangleGeometry);
                dc.Pop();

                if (_markerLabels != null && i < _markerLabels.Length && !string.IsNullOrEmpty(_markerLabels[i]))
                {
                    var ft = MakeText(_markerLabels[i], 10.0, MarkerTextBrush, MonoTypeface, FontWeights.SemiBold);
                    double lx = sx + 6.0;
                    if (lx + ft.Width + 6.0 > plot.Right) lx = sx - ft.Width - 8.0;
                    if (lx < plot.Left + 2.0) lx = plot.Left + 2.0;
                    double ly = Math.Max(plot.Top + 3.0, sy - 16.0);

                    var box = new Rect(lx - 2, ly - 1, ft.Width + 4, ft.Height + 2);
                    // Nudge downward/upward slightly if overlapping a prior marker chip
                    for (int tries = 0; tries < 4; tries++)
                    {
                        bool overlap = false;
                        for (int p = 0; p < placedRects.Count; p++)
                        {
                            if (placedRects[p].IntersectsWith(box)) { overlap = true; break; }
                        }
                        if (!overlap) break;
                        double nextY = box.Top + ft.Height + 4;
                        if (nextY + box.Height <= plot.Bottom - 4)
                            box = new Rect(box.Left, nextY, box.Width, box.Height);
                        else
                            break;
                    }
                    placedRects.Add(box);
                    dc.DrawRectangle(MarkerTextBg, BorderPen, box);
                    dc.DrawText(ft, new Point(box.Left + 2, box.Top + 1));
                }
            }
        }

        private void DrawAxesLabels(DrawingContext dc, double width, double height, Rect plot, double[] xTicks, double[] yTicks)
        {
            for (int i = 0; i < xTicks.Length; i++)
            {
                double sx = XToScreen(xTicks[i], plot);
                if (sx < plot.Left - 2 || sx > plot.Right + 2) continue;
                string txt = FormatTick(xTicks[i], _xTickStyle);
                var ft = MakeText(txt, 10.0, DimBrush, MonoTypeface, FontWeights.Normal);
                double tx = Math.Max(plot.Left, Math.Min(plot.Right - ft.Width, sx - ft.Width * 0.5));
                dc.DrawText(ft, new Point(tx, plot.Bottom + 4));
            }
            for (int i = 0; i < yTicks.Length; i++)
            {
                double sy = YToScreen(yTicks[i], plot);
                if (sy < plot.Top - 2 || sy > plot.Bottom + 2) continue;
                string txt = FormatTick(yTicks[i], _yTickStyle);
                var ft = MakeText(txt, 10.0, DimBrush, MonoTypeface, FontWeights.Normal);
                dc.DrawText(ft, new Point(Math.Max(2.0, plot.Left - ft.Width - 6.0), sy - ft.Height * 0.5));
            }

            if (!string.IsNullOrEmpty(_xTitle))
            {
                var xft = MakeText(_xTitle, 10.5, TextBrush, UiTypeface, FontWeights.SemiBold);
                dc.DrawText(xft, new Point(plot.Left + (plot.Width - xft.Width) * 0.5, height - xft.Height - 2));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                var yft = MakeText(_yTitle, 10.5, TextBrush, UiTypeface, FontWeights.SemiBold);
                dc.PushTransform(new RotateTransform(-90.0));
                dc.DrawText(yft, new Point(-(plot.Top + (plot.Height + yft.Width) * 0.5), 4));
                dc.Pop();
            }
        }

        // =====================================================================
        // Lightweight Overlay Rendering (Cursors, Crosshair, Box Zoom)
        // =====================================================================

        private void RenderOverlay(DrawingContext dc, double width, double height)
        {
            Rect plot = PlotRect(width, height);
            if (plot.IsEmpty) return;

            dc.PushClip(new RectangleGeometry(plot));

            if (_showVertCursors)
            {
                DrawVerticalCursor(dc, plot, _cursorA, "A", CursorAPen, CursorABrush);
                DrawVerticalCursor(dc, plot, _cursorB, "B", CursorBPen, CursorBBrush);
            }
            if (_showHorizCursors)
            {
                DrawHorizontalCursor(dc, plot, _cursorC, "Y1", CursorAPen, CursorABrush);
                DrawHorizontalCursor(dc, plot, _cursorD, "Y2", CursorBPen, CursorBBrush);
            }

            if (_hoverActive && plot.Contains(_hoverPt) && !_boxZooming && !_panning && !_dragZooming)
            {
                dc.DrawLine(CrosshairPen, new Point(_hoverPt.X, plot.Top), new Point(_hoverPt.X, plot.Bottom));
                dc.DrawLine(CrosshairPen, new Point(plot.Left, _hoverPt.Y), new Point(plot.Right, _hoverPt.Y));
                double hx = ScreenToX(_hoverPt.X, plot);
                double hy = ScreenToY(_hoverPt.Y, plot);
                double snappedY;
                bool hasTrace = TryGetDrawnValueAt(0, hx, out snappedY);
                string read = FormatTick(hx, _xTickStyle) + " · "
                    + (hasTrace ? snappedY : hy).ToString("0.00", CultureInfo.InvariantCulture);
                var ft = MakeText(read, 10.0, TextBrush, MonoTypeface, FontWeights.Normal);
                double rx = _hoverPt.X + 10;
                if (rx + ft.Width + 8 > plot.Right) rx = _hoverPt.X - ft.Width - 14;
                double ry = Math.Max(plot.Top + 4, _hoverPt.Y - ft.Height - 8);
                dc.DrawRectangle(CrosshairBg, BorderPen, new Rect(rx - 3, ry - 2, ft.Width + 6, ft.Height + 4));
                dc.DrawText(ft, new Point(rx, ry));
            }

            if (_boxZooming)
            {
                var box = new Rect(_boxStartPt, _boxCurrentPt);
                dc.DrawRectangle(BoxZoomFill, BoxZoomPen, box);
            }

            dc.Pop();
        }

        private void DrawVerticalCursor(DrawingContext dc, Rect plot, double x, string tag, Pen pen, Brush brush)
        {
            if (x < _xMin || x > _xMax) return;
            double sx = XToScreen(x, plot);
            dc.DrawLine(pen, new Point(sx, plot.Top), new Point(sx, plot.Bottom));
            var ft = MakeText(tag, 10.0, brush, UiTypeface, FontWeights.Bold);
            dc.DrawRectangle(CrosshairBg, null, new Rect(sx + 3, plot.Top + 4, ft.Width + 4, ft.Height + 2));
            dc.DrawText(ft, new Point(sx + 5, plot.Top + 5));
        }

        private void DrawHorizontalCursor(DrawingContext dc, Rect plot, double y, string tag, Pen pen, Brush brush)
        {
            if (y < _yMin || y > _yMax) return;
            double sy = YToScreen(y, plot);
            dc.DrawLine(pen, new Point(plot.Left, sy), new Point(plot.Right, sy));
            var ft = MakeText(tag, 10.0, brush, UiTypeface, FontWeights.Bold);
            dc.DrawText(ft, new Point(plot.Left + 4, sy - ft.Height - 2));
        }

        // =====================================================================
        // Lightweight Overview Strip (only active when IsOverviewVisible == true)
        // =====================================================================

        private static Rect OverviewPlotRect(double w, double h)
        {
            double pw = w - 12.0;
            double ph = h - 18.0;
            if (pw <= 4.0 || ph <= 4.0) return Rect.Empty;
            return new Rect(6.0, 14.0, pw, ph);
        }

        private void RenderOverview(DrawingContext dc, double width, double height)
        {
            if (!_overviewVisible || width <= 2 || height <= 2) return;
            dc.DrawRectangle(BgBrush, null, new Rect(0, 0, width, height));
            Rect r = OverviewPlotRect(width, height);
            if (r.IsEmpty) return;

            double dMin, dMax;
            if (!TryGetAllDataXBounds(out dMin, out dMax))
            {
                dMin = _xMin; dMax = _xMax;
            }
            double xSpanFull = Math.Max(1e-12, dMax - dMin);
            double ySpanFull = Math.Max(1e-12, _yMax - _yMin);

            for (int line = LineCount - 1; line >= 0; line--)
            {
                var ls = _lines[line];
                if (!ls.Visible || ls.Kind != LineKind.Uniform || ls.UniformY == null || ls.UniformY.Length < 2 || ls.Dx <= 0)
                    continue;
                double[] ys = ls.UniformY;
                int cols = Math.Max(32, Math.Min(320, (int)r.Width));
                int stride = Math.Max(1, ys.Length / cols);
                var geom = new StreamGeometry();
                using (var ctx = geom.Open())
                {
                    bool open = false;
                    for (int i = 0; i < ys.Length; i += stride)
                    {
                        double y = ys[i];
                        if (double.IsNaN(y) || double.IsInfinity(y)) { open = false; continue; }
                        double x = ls.X0 + i * ls.Dx;
                        double sx = r.Left + ((x - dMin) / xSpanFull) * r.Width;
                        double sy = r.Bottom - ((y - _yMin) / ySpanFull) * r.Height;
                        if (sy < r.Top) sy = r.Top;
                        if (sy > r.Bottom) sy = r.Bottom;
                        var pt = new Point(sx, sy);
                        if (!open) { ctx.BeginFigure(pt, false, false); open = true; }
                        else ctx.LineTo(pt, true, false);
                    }
                }
                geom.Freeze();
                dc.DrawGeometry(null, ls.StrokePen, geom);
            }

            double wl = r.Left + ((_xMin - dMin) / xSpanFull) * r.Width;
            double wr = r.Left + ((_xMax - dMin) / xSpanFull) * r.Width;
            if (wl < r.Left) wl = r.Left;
            if (wr > r.Right) wr = r.Right;
            if (wr - wl < 6.0) wr = Math.Min(r.Right, wl + 6.0);
            dc.DrawRectangle(OverviewWindowFill, OverviewWindowPen, new Rect(wl, r.Top, wr - wl, r.Height));
        }

        // =====================================================================
        // Mouse & Wheel Navigation (Project Standard Drag Law)
        // =====================================================================

        private void OnPlotLeftDown(object sender, MouseButtonEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);

            if (e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }

            // Cursor hit-test first
            if (_showVertCursors && plot.Contains(pt))
            {
                double sxA = XToScreen(_cursorA, plot);
                double sxB = XToScreen(_cursorB, plot);
                if (Math.Abs(pt.X - sxA) <= 7.0)
                {
                    _draggingCursor = 1;
                    _plotSurface.CaptureMouse();
                    e.Handled = true;
                    return;
                }
                if (Math.Abs(pt.X - sxB) <= 7.0)
                {
                    _draggingCursor = 2;
                    _plotSurface.CaptureMouse();
                    e.Handled = true;
                    return;
                }
            }

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && plot.Contains(pt))
            {
                _boxZooming = true;
                _boxStartPt = pt;
                _boxCurrentPt = pt;
                _plotSurface.CaptureMouse();
                _overlaySurface.InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && plot.Contains(pt))
            {
                StartDragZoom(pt, plot, 3);
                e.Handled = true;
                return;
            }

            // Axis margin 1D zoom
            if (pt.X < plot.Left && pt.Y >= plot.Top && pt.Y <= plot.Bottom)
            {
                StartDragZoom(pt, plot, 2);
                e.Handled = true;
                return;
            }
            if (pt.Y > plot.Bottom && pt.X >= plot.Left && pt.X <= plot.Right)
            {
                StartDragZoom(pt, plot, 1);
                e.Handled = true;
                return;
            }

            if (plot.Contains(pt))
            {
                _panning = true;
                _panStartPt = pt;
                _panStartXMin = _xMin; _panStartXMax = _xMax;
                _panStartYMin = _yMin; _panStartYMax = _yMax;
                _plotSurface.CaptureMouse();
                e.Handled = true;
            }
        }

        private void OnPlotRightDown(object sender, MouseButtonEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);
            if (!plot.Contains(pt)) return;
            StartDragZoom(pt, plot, 3);
            e.Handled = true;
        }

        private void StartDragZoom(Point pt, Rect plot, int axisMask)
        {
            _dragZooming = true;
            _dragZoomAxisMask = axisMask;
            _panStartPt = pt;
            _panStartXMin = _xMin; _panStartXMax = _xMax;
            _panStartYMin = _yMin; _panStartYMax = _yMax;
            double cx = Math.Max(plot.Left, Math.Min(plot.Right, pt.X));
            double cy = Math.Max(plot.Top, Math.Min(plot.Bottom, pt.Y));
            _dragZoomAnchorX = ScreenToX(cx, plot);
            _dragZoomAnchorY = ScreenToY(cy, plot);
            _plotSurface.CaptureMouse();
        }

        private void OnPlotMouseMove(object sender, MouseEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);

            if (_draggingCursor != 0)
            {
                double x = ScreenToX(Math.Max(plot.Left, Math.Min(plot.Right, pt.X)), plot);
                if (_draggingCursor == 1) _cursorA = x;
                else if (_draggingCursor == 2) _cursorB = x;
                _overlaySurface.InvalidateVisual();
                if (CursorMoved != null) CursorMoved(this, EventArgs.Empty);
                return;
            }

            if (_boxZooming)
            {
                _boxCurrentPt = new Point(
                    Math.Max(plot.Left, Math.Min(plot.Right, pt.X)),
                    Math.Max(plot.Top, Math.Min(plot.Bottom, pt.Y)));
                _overlaySurface.InvalidateVisual();
                return;
            }

            if (_dragZooming)
            {
                double dx = pt.X - _panStartPt.X;
                double dy = pt.Y - _panStartPt.Y;
                if ((_dragZoomAxisMask & 1) != 0)
                {
                    double fx = Math.Exp(-dx / 240.0);
                    double nx0 = _dragZoomAnchorX - (_dragZoomAnchorX - _panStartXMin) * fx;
                    double nx1 = _dragZoomAnchorX + (_panStartXMax - _dragZoomAnchorX) * fx;
                    if (nx1 - nx0 > 1e-12) { _xMin = nx0; _xMax = nx1; }
                }
                if ((_dragZoomAxisMask & 2) != 0)
                {
                    double fy = Math.Exp(dy / 240.0);
                    double ny0 = _dragZoomAnchorY - (_dragZoomAnchorY - _panStartYMin) * fy;
                    double ny1 = _dragZoomAnchorY + (_panStartYMax - _dragZoomAnchorY) * fy;
                    if (ny1 - ny0 > 1e-12) { _yMin = ny0; _yMax = ny1; }
                }
                _userZoomed = true;
                InvalidatePlot();
                if (_overviewVisible) _overviewSurface.InvalidateVisual();
                NotifyUserViewChanged();
                return;
            }

            if (_panning)
            {
                double dx = pt.X - _panStartPt.X;
                double dy = pt.Y - _panStartPt.Y;
                double xShift = -(dx / Math.Max(1.0, plot.Width)) * (_panStartXMax - _panStartXMin);
                double yShift = (dy / Math.Max(1.0, plot.Height)) * (_panStartYMax - _panStartYMin);
                _xMin = _panStartXMin + xShift;
                _xMax = _panStartXMax + xShift;
                _yMin = _panStartYMin + yShift;
                _yMax = _panStartYMax + yShift;
                _userZoomed = true;
                InvalidatePlot();
                if (_overviewVisible) _overviewSurface.InvalidateVisual();
                NotifyUserViewChanged();
                return;
            }

            _hoverPt = pt;
            _hoverActive = plot.Contains(pt);
            if (_showVertCursors && _hoverActive)
            {
                double sxA = XToScreen(_cursorA, plot);
                double sxB = XToScreen(_cursorB, plot);
                _plotSurface.Cursor = (Math.Abs(pt.X - sxA) <= 7.0 || Math.Abs(pt.X - sxB) <= 7.0)
                    ? Cursors.SizeWE : Cursors.Cross;
            }
            else
            {
                _plotSurface.Cursor = _hoverActive ? Cursors.Cross : Cursors.Arrow;
            }
            _overlaySurface.InvalidateVisual();
        }

        private void OnPlotLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_draggingCursor != 0)
            {
                _draggingCursor = 0;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            if (_boxZooming)
            {
                _boxZooming = false;
                _plotSurface.ReleaseMouseCapture();
                Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
                if (!plot.IsEmpty && Math.Abs(_boxCurrentPt.X - _boxStartPt.X) > 6 && Math.Abs(_boxCurrentPt.Y - _boxStartPt.Y) > 6)
                {
                    double x0 = ScreenToX(Math.Min(_boxStartPt.X, _boxCurrentPt.X), plot);
                    double x1 = ScreenToX(Math.Max(_boxStartPt.X, _boxCurrentPt.X), plot);
                    double y0 = ScreenToY(Math.Max(_boxStartPt.Y, _boxCurrentPt.Y), plot);
                    double y1 = ScreenToY(Math.Min(_boxStartPt.Y, _boxCurrentPt.Y), plot);
                    if (x1 > x0 && y1 > y0)
                    {
                        _xMin = x0; _xMax = x1;
                        _yMin = y0; _yMax = y1;
                        _userZoomed = true;
                        InvalidatePlot();
                        if (_overviewVisible) _overviewSurface.InvalidateVisual();
                        NotifyUserViewChanged();
                    }
                }
                else
                {
                    _overlaySurface.InvalidateVisual();
                }
                e.Handled = true;
                return;
            }
            if (_dragZooming && (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || _dragZoomAxisMask != 3))
            {
                _dragZooming = false;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            if (_panning)
            {
                _panning = false;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void OnPlotRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragZooming)
            {
                _dragZooming = false;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void OnPlotMouseWheel(object sender, MouseWheelEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);
            double ax = plot.Contains(pt) ? ScreenToX(pt.X, plot) : 0.5 * (_xMin + _xMax);
            double ay = plot.Contains(pt) ? ScreenToY(pt.Y, plot) : 0.5 * (_yMin + _yMax);
            double factor = e.Delta > 0 ? 0.80 : 1.25;
            bool xOnly = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            bool yOnly = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            ZoomAround(ax, ay, yOnly ? 1.0 : factor, xOnly ? 1.0 : factor);
            e.Handled = true;
        }

        private void OnOverviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            Rect r = OverviewPlotRect(_overviewSurface.ActualWidth, _overviewSurface.ActualHeight);
            if (r.IsEmpty) return;
            if (e.ClickCount == 2) { ZoomExtents(); e.Handled = true; return; }
            double dMin, dMax;
            if (!TryGetAllDataXBounds(out dMin, out dMax)) { dMin = _xMin; dMax = _xMax; }
            double xSpan = Math.Max(1e-12, dMax - dMin);
            double wl = r.Left + ((_xMin - dMin) / xSpan) * r.Width;
            double wr = r.Left + ((_xMax - dMin) / xSpan) * r.Width;
            Point pt = e.GetPosition(_overviewSurface);
            _ovDragStartPt = pt;
            _ovDragStartXMin = _xMin;
            _ovDragStartXMax = _xMax;
            if (Math.Abs(pt.X - wl) <= 7.0) _ovDragMode = 2;
            else if (Math.Abs(pt.X - wr) <= 7.0) _ovDragMode = 3;
            else _ovDragMode = 1;
            _overviewSurface.CaptureMouse();
            e.Handled = true;
        }

        private void OnOverviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_ovDragMode == 0) return;
            Rect r = OverviewPlotRect(_overviewSurface.ActualWidth, _overviewSurface.ActualHeight);
            if (r.IsEmpty) return;
            double dMin, dMax;
            if (!TryGetAllDataXBounds(out dMin, out dMax)) { dMin = _xMin; dMax = _xMax; }
            double xSpan = Math.Max(1e-12, dMax - dMin);
            Point pt = e.GetPosition(_overviewSurface);
            double dxVal = ((pt.X - _ovDragStartPt.X) / Math.Max(1.0, r.Width)) * xSpan;
            if (_ovDragMode == 1)
            {
                _xMin = _ovDragStartXMin + dxVal;
                _xMax = _ovDragStartXMax + dxVal;
            }
            else if (_ovDragMode == 2)
            {
                double nextMin = _ovDragStartXMin + dxVal;
                if (_ovDragStartXMax - nextMin > xSpan * 1e-4) _xMin = nextMin;
            }
            else if (_ovDragMode == 3)
            {
                double nextMax = _ovDragStartXMax + dxVal;
                if (nextMax - _ovDragStartXMin > xSpan * 1e-4) _xMax = nextMax;
            }
            _userZoomed = true;
            InvalidatePlot();
            _overviewSurface.InvalidateVisual();
            NotifyUserViewChanged();
        }

        private void OnOverviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_ovDragMode != 0)
            {
                _ovDragMode = 0;
                _overviewSurface.ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void OnOverviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double factor = e.Delta > 0 ? 0.80 : 1.25;
            ZoomAround(0.5 * (_xMin + _xMax), 0.5 * (_yMin + _yMax), factor, 1.0);
            e.Handled = true;
        }

        private void NotifyUserViewChanged()
        {
            if (UserViewChanged != null) UserViewChanged(this, EventArgs.Empty);
        }

        // =====================================================================
        // Tick Building & Formatting Helpers
        // =====================================================================

        private static double[] BuildNiceTicks(double min, double max, int targetCount)
        {
            double span = max - min;
            if (double.IsNaN(span) || double.IsInfinity(span) || span <= 0) return new double[0];
            double rawStep = span / Math.Max(2, targetCount);
            double mag = Math.Pow(10.0, Math.Floor(Math.Log10(rawStep)));
            double norm = rawStep / mag;
            double nice = norm < 1.5 ? 1.0 : norm < 3.5 ? 2.0 : norm < 7.5 ? 5.0 : 10.0;
            double step = nice * mag;
            if (step <= 0) return new double[0];

            double first = Math.Ceiling(min / step) * step;
            var list = new List<double>(16);
            for (double v = first; v <= max + step * 0.001 && list.Count < 32; v += step)
            {
                list.Add(Math.Abs(v) < step * 1e-9 ? 0.0 : v);
            }
            return list.ToArray();
        }

        private static string FormatTick(double value, Enf.OcsFFT.Charting.Views.AxisTickStyle style)
        {
            if (Math.Abs(value) < 1e-14) return "0";
            if (style == Enf.OcsFFT.Charting.Views.AxisTickStyle.Si)
            {
                double av = Math.Abs(value);
                if (av >= 1e9) return (value / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + "G";
                if (av >= 1e6) return (value / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + "M";
                if (av >= 1e3) return (value / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + "k";
                if (av >= 1.0) return value.ToString("0.###", CultureInfo.InvariantCulture);
                if (av >= 1e-3) return (value * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + "m";
                if (av >= 1e-6) return (value * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + "µ";
                if (av >= 1e-9) return (value * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + "n";
                return value.ToString("0.##E+0", CultureInfo.InvariantCulture);
            }
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static FormattedText MakeText(string text, double size, Brush brush, Typeface tf, FontWeight weight)
        {
            Typeface face = tf;
            if (weight != FontWeights.Normal)
            {
                if (ReferenceEquals(tf, MonoTypeface) && weight == FontWeights.SemiBold) face = MonoSemiTypeface;
                else if (ReferenceEquals(tf, UiTypeface) && weight == FontWeights.SemiBold) face = UiSemiTypeface;
                else face = new Typeface(tf.FontFamily, FontStyles.Normal, weight, FontStretches.Normal);
            }
#pragma warning disable 618
            return new FormattedText(text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);
#pragma warning restore 618
        }

        private static Pen BuildPen(Color c, double thick, double[] dash)
        {
            var brush = Freeze(new SolidColorBrush(c));
            var pen = new Pen(brush, thick);
            if (dash != null && dash.Length > 0) pen.DashStyle = new DashStyle(dash, 0.0);
            pen.Freeze();
            return pen;
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
