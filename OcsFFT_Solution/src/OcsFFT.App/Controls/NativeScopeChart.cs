// =====================================================================
// ENF OcsFFT — App / Controls / NativeScopeChart.cs
// ---------------------------------------------------------------------
// High-FPS native WPF Oscilloscope chart control backed by
// WriteableBitmap (Bgra32) trace rasterization and WPF DrawingContext.
// Features:
//   * Zero X-array allocation on uniform Y-T (SetLineData / RenderStreamWindow)
//   * Zero Clear()+Append() copy or unmanaged resampler marshal per frame
//   * In-place reusable min/max envelope bucket & mirror scratch buffers
//   * Cached raster trace surface + cached cursor FormattedText / DPI
//   * NativeRenderPolicy.MaxFps live pacing support
//   * Full mirror ring + wire-clock epoch model, X-Y, cursors, guides,
//     mask regions, point markers, and IZoomableChart / IVerticalPanChart.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Controls
{
    public sealed partial class NativeScopeChart : Grid, IZoomableChart, IVerticalPanChart
    {
        public const int LineCount = 7;
        public const int StreamMirrorCapacity = 131072;
        public const int MirrorMaxCapacity = 8 * 1024 * 1024;
        public const int RenderFifoMaxCapacity = 8 * 1024 * 1024;
        private const int DefaultMaxStreamPoints = RenderFifoMaxCapacity;
        private const double ZoomStepFactor = 0.75;

        private sealed class PlotSurface : FrameworkElement
        {
            private readonly NativeScopeChart _owner;
            public PlotSurface(NativeScopeChart owner) { _owner = owner; ClipToBounds = true; Focusable = true; }
            protected override void OnRender(DrawingContext dc) { _owner.RenderPlot(dc, ActualWidth, ActualHeight); }
        }

        private sealed class OverviewSurface : FrameworkElement
        {
            private readonly NativeScopeChart _owner;
            public OverviewSurface(NativeScopeChart owner) { _owner = owner; ClipToBounds = true; }
            protected override void OnRender(DrawingContext dc) { _owner.RenderOverview(dc, ActualWidth, ActualHeight); }
        }

        private struct MirrorEpoch
        {
            public long Start;
            public double X0;
            public double Dx;
            // Acquisition geometry is fixed for this epoch; unlike the
            // operator's deskew it must not move older samples on an edit.
            public double GroupCentre;
        }

        private enum LineKind
        {
            None = 0,
            UniformStatic = 1,
            Parametric = 2,
            RollingEnvelope = 3,
            HistoryBands = 4
        }

        private sealed class LineRenderState
        {
            public LineKind Kind;
            public Enf.OcsFFT.Core.Lab.Solver.ScopeHistoryBands History;
            public double HistoryAnchor;
            public Brush HistoryFill;
            public Pen HistoryPen;
            public int HistoryColour;
            public bool Visible = true;

            // UniformStatic (zero X-array)
            public double[] StaticY;
            public double StaticX0;
            public double StaticDx;
            public OverviewSummary StaticOverview; // exact bounded summary, built once per owned snapshot

            // Parametric / CaptureTrace / CaptureSparse
            public double[] ParamX;
            public double[] ParamY;
            public int ParamCount = -1;
            public double[] LiveXyScratchX;
            public double[] LiveXyScratchY;
            public bool TimeAxisSkew; // capture/file time axis, not XY volts or generic parametric X
            // The parametric overview is folded lazily, on the UI thread,
            // only while the strip is actually painted. X-Y publishes a
            // fresh pair every frame; building 320 bins per publish would
            // add avoidable per-frame work to a preview that is usually
            // hidden. These refs identify the pair the cache belongs to.
            public double[] OverviewSourceX;
            public double[] OverviewSourceY;
            public int OverviewSourceCount = -1;

            // RollingEnvelope (reusable per-line bucket arrays; zero allocation per frame)
            public double[] BucketX;
            public double[] BucketMin;
            public double[] BucketMax;
            public bool[] BucketHas;
            // A non-finite code inside an otherwise populated pixel must
            // still break the line; extrema alone cannot represent a gap.
            public bool[] BucketGap;
            public int BucketCount;
            public double BucketLeftX;
            public double BucketRightX;
            // A planar frame must never be replaced by a mirror fallback while
            // the viewport is between refreshes.
            public bool BucketDirectPlanar;
            // True only when the buckets contain individual points, not extrema.
            public bool DirectPlanarPoints;
            public OverviewSummary DirectOverview;
            public int DirectOverviewCount;
        }

        internal sealed class OverviewSummary
        {
            public double[] Index, Min, Max;
            public bool[] Has, Gap;
            private int _activeCount = -1;
            /// <summary>Uniform and rolling summaries blank a mixed bin
            /// entirely (the bin IS the pixel, and an unknown hole inside
            /// it must not be bridged). A capture/sparse time axis is
            /// different: its NaN is a mandatory break of a source array
            /// whose remaining points in that bin are real, so the bin is
            /// still painted and only the path is cut before it.</summary>
            public bool GapCutsPath;
            /// <summary>An X-Y curve may legitimately leave a column
            /// empty (a steep or sparse loop). Those columns are absent,
            /// not missing data, so they must not shred the polyline.</summary>
            public bool EmptyKeepsPath;
            public int Count
            {
                get { return _activeCount >= 0 ? _activeCount : Index.Length; }
                set { _activeCount = value; }
            }
        }

        // Exact extrema plus a gap bit per column. A sample-count stride
        // aliases tones and can leap over a single missing code in the
        // navigation thumbnail even when the main trace is gap-aware.
        internal static OverviewSummary BuildUniformOverview(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            int buckets = Math.Min(320, samples.Length);
            var result = new OverviewSummary {
                Index = new double[buckets], Min = new double[buckets], Max = new double[buckets],
                Has = new bool[buckets], Gap = new bool[buckets]
            };
            result.GapCutsPath = false; // a mixed uniform bin is the pixel: blank it
            for (int b = 0; b < buckets; b++)
            {
                int begin = (int)((long)b * samples.Length / buckets);
                int end = (int)((long)(b + 1) * samples.Length / buckets) - 1;
                result.Index[b] = 0.5 * ((double)begin + end);
                result.Has[b] = TryUniformBucketExtrema(samples, begin, end,
                    out result.Min[b], out result.Max[b], out result.Gap[b]);
                if (result.Gap[b]) result.Has[b] = false;
            }
            return result;
        }

        private static OverviewSummary EmptyOverview()
        {
            return new OverviewSummary {
                Index = new double[0], Min = new double[0], Max = new double[0],
                Has = new bool[0], Gap = new bool[0]
            };
        }

        /// <summary>Total by contract: this runs inside SetParametricData on
        /// the UI thread, so an unusable pair yields no thumbnail rather
        /// than an exception escaping into another window's event handler.</summary>
        internal static OverviewSummary BuildTimeAxisOverview(double[] xs, double[] ys)
        {
            int n = xs == null || ys == null ? 0 : Math.Min(xs.Length, ys.Length);
            if (n == 0) return EmptyOverview();
            double left = double.PositiveInfinity, right = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                if (x < left) left = x;
                if (x > right) right = x;
            }
            if (!(right >= left)) return EmptyOverview();
            double span = right - left;
            int buckets = span == 0 ? 1 : Math.Min(320, n);
            var result = new OverviewSummary {
                Index = new double[buckets], Min = new double[buckets], Max = new double[buckets],
                Has = new bool[buckets], Gap = new bool[buckets], GapCutsPath = true
            };
            for (int b = 0; b < buckets; b++)
                result.Index[b] = left + (b + 0.5) * span / buckets;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i], y = ys[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                int bin = span == 0 ? 0 : (int)((x - left) / span * buckets);
                if (bin >= buckets) bin = buckets - 1;
                // A NaN is a mandatory break of the SOURCE array, not of
                // this bin: capture projections put a NaN exactly at an
                // edge seam, sharing its bin with the bucket's real
                // extrema. Suppressing that bin would erase a whole
                // pixel column of a seam-heavy file. Horizontal bridging
                // is already impossible wherever no sample falls in a
                // bin, because the bin stays empty and breaks the path.
                if (double.IsNaN(y) || double.IsInfinity(y)) { result.Gap[bin] = true; continue; }
                if (!result.Has[bin])
                { result.Has[bin] = true; result.Min[bin] = result.Max[bin] = y; }
                else
                { if (y < result.Min[bin]) result.Min[bin] = y;
                  if (y > result.Max[bin]) result.Max[bin] = y; }
            }
            return result;
        }

        /// <summary>Exact per-column extrema for an X-Y (non-monotone)
        /// curve. A stride over array positions can step over a narrow
        /// peak or a NaN; folding every point into its column cannot.</summary>
        internal static OverviewSummary BuildXyOverview(double[] xs, double[] ys)
        {
            int n = xs == null || ys == null ? 0 : Math.Min(xs.Length, ys.Length);
            return BuildXyOverview(xs, ys, n);
        }

        internal static OverviewSummary BuildXyOverview(double[] xs, double[] ys, int count)
        {
            int n = xs == null || ys == null ? 0 : Math.Min(count, Math.Min(xs.Length, ys.Length));
            if (n == 0) return EmptyOverview();
            double left = double.PositiveInfinity, right = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                if (x < left) left = x;
                if (x > right) right = x;
            }
            // Callers are other windows' charts, not the scope's own
            // validated file reader: an X-Y set with no finite X simply
            // has no thumbnail, and must never throw on their UI thread.
            if (!(right >= left)) return EmptyOverview();
            double span = right - left;
            int buckets = span == 0 ? 1 : Math.Min(320, n);
            var result = new OverviewSummary {
                Index = new double[buckets], Min = new double[buckets], Max = new double[buckets],
                Has = new bool[buckets], Gap = new bool[buckets],
                GapCutsPath = true, EmptyKeepsPath = true
            };
            for (int b = 0; b < buckets; b++)
                result.Index[b] = left + (b + 0.5) * span / buckets;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i], y = ys[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                int bin = span == 0 ? 0 : (int)((x - left) / span * buckets);
                if (bin >= buckets) bin = buckets - 1;
                if (double.IsNaN(y) || double.IsInfinity(y)) { result.Gap[bin] = true; continue; }
                if (!result.Has[bin])
                { result.Has[bin] = true; result.Min[bin] = result.Max[bin] = y; }
                else
                { if (y < result.Min[bin]) result.Min[bin] = y;
                  if (y > result.Max[bin]) result.Max[bin] = y; }
            }
            return result;
        }

        private sealed class PointMarkerGroup
        {
            public double[] Times;
            public string[] Labels;
        }

        private static readonly Color[] PaletteColors =
        {
            Color.FromRgb(255, 165, 56),   // 0: CH1 Orange — warm, high contrast on #0D121A
            Color.FromRgb(64, 224, 138),   // 1: CH2 Green — spring, distinct from orange
            Color.FromRgb(0, 212, 255),    // 2: CH3 Cyan — vivid sky (boosted 210→212, 224→255 for 3-phase pop on dark Bg)
            Color.FromRgb(242, 201, 76),   // 3: CH4 Yellow
            Color.FromRgb(154, 166, 188),  // 4: Ref Gray (dash-dot)
            Color.FromRgb(179, 136, 255),  // 5: Math Violet
            Color.FromRgb(255, 110, 168)   // 6: Trend / RefA Pink
        };

        private static readonly int[] PaletteBgra;
        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 26)));
        private static readonly Brush SurfaceBrush = Freeze(new SolidColorBrush(Color.FromRgb(22, 26, 34)));
        private static readonly Pen BorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(64, 78, 96))), 1.0));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(44, 130, 160, 195))), 1.0));
        private static readonly Pen ZeroPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(85, 165, 190, 218))), 1.0));
        private static readonly Pen CursorXPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 214, 102))), 1.3) { DashStyle = DashStyles.Dash });
        private static readonly Pen CursorYPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(120, 230, 255))), 1.3) { DashStyle = DashStyles.Dash });
        private static readonly Pen GuidePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(190, 255, 196, 86))), 1.1) { DashStyle = DashStyles.Dash });
        private static readonly Brush GuideTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 210, 120)));
        private static readonly Brush RegionFillBrush = Freeze(new SolidColorBrush(Color.FromArgb(48, 224, 92, 92)));
        private static readonly Pen RegionBorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(145, 235, 110, 110))), 1.0));
        private static readonly Brush MarkerBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 108, 108)));
        private static readonly Pen MarkerLinePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(145, 255, 108, 108))), 1.0) { DashStyle = DashStyles.Dash });
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 208, 224)));
        private static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromRgb(136, 150, 170)));
        private static readonly Brush OverviewWindowFill = Freeze(new SolidColorBrush(Color.FromArgb(46, 76, 180, 255)));
        private static readonly Pen OverviewWindowPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(105, 202, 255))), 1.4));
        private static readonly Brush OverviewScrimBrush = Freeze(new SolidColorBrush(Color.FromArgb(118, 6, 9, 15)));
        private static readonly Brush OverviewHandleBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 212, 255)));
        private static readonly Brush ZoomBoxFill = Freeze(new SolidColorBrush(Color.FromArgb(40, 76, 180, 255)));
        private static readonly Pen ZoomBoxPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(110, 205, 255))), 1.2) { DashStyle = DashStyles.Dash });
        private static readonly Typeface UiFont = new Typeface("Segoe UI");
        private static readonly Typeface MonoFont = new Typeface("Consolas");

        static NativeScopeChart()
        {
            PaletteBgra = new int[LineCount];
            for (int i = 0; i < LineCount; i++)
            {
                Color c = PaletteColors[i];
                PaletteBgra[i] = unchecked((int)(0xFF000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B));
            }
        }

        private readonly PlotSurface _plotSurface;
        private readonly Border _overviewHost;
        private readonly OverviewSurface _overviewSurface;

        private readonly LineRenderState[] _renderLines = new LineRenderState[LineCount];
        private readonly int[] _customLineBgra = new int[LineCount];
        private readonly bool[] _hasCustomLineBgra = new bool[LineCount];
        private readonly int[] _customLineThickness = new int[LineCount];
        private readonly bool[] _customLineDashed = new bool[LineCount];
        private readonly object[] _mirrorGates = new object[LineCount];
        private readonly double[][] _mirrorY = new double[LineCount][];
        // Exact per-64-slot extrema, invalidated on EVERY ring write. A
        // sparse stride aliases periodic tones (e.g. period divides stride)
        // and can show a flat line where a full-scale wave exists. Lazily
        // rebuilding changed tiles makes a long-window fold bounded by
        // tiles plus at most 64 edge samples per bucket.
        private const int MirrorTileSize = 64;
        private readonly double[][] _mirrorTileMin = new double[LineCount][];
        private readonly double[][] _mirrorTileMax = new double[LineCount][];
        private readonly bool[][] _mirrorTileHas = new bool[LineCount][];
        private readonly bool[][] _mirrorTileGap = new bool[LineCount][];
        private readonly bool[][] _mirrorTileDirty = new bool[LineCount][];
        private readonly bool[] _sharedStaticMirror = new bool[LineCount];
        /// <summary>Opt-in for immutable, UI-owned finite captures. Readout and
        /// rendering share the source array; stream/clear detaches before any
        /// ring write. The caller must not mutate a published array.</summary>
        public bool ShareStaticSamplesWithoutCopy { get; set; }
        private readonly long[] _mirrorHead = new long[LineCount];
        private readonly long[] _mirrorStart = new long[LineCount];
        private readonly long[] _gridTotal = new long[LineCount];
        private readonly long[] _gridFifoCap = new long[LineCount];
        private readonly double[] _gridDx = new double[LineCount];
        private readonly bool[] _gridUniform = new bool[LineCount];
        private readonly bool[] _gridLinear = new bool[LineCount];
        private readonly List<MirrorEpoch>[] _mirrorEpochs = new List<MirrorEpoch>[LineCount];
        // R755 (Round 1 of the shared-axis rewrite): ONE TIME AXIS.
        //
        // Every mirror line used to own an X0 chain (_mirrorEpochs[line]),
        // so each line's X was arithmetically correct ON ITS OWN and free to
        // disagree with its siblings. It did: one lost 4096-sample datagram
        // on one channel produced a permanent 4.096 ms offset (reproduced in
        // the R755 self-test), and the user's run carried 16.4 ms that never
        // healed until Stop/Run.
        //
        // The axis below is a FUNCTION of the device sample index. Two lines
        // reading the same index therefore get bit-identical X by
        // construction -- they cannot diverge, because there is nothing per
        // line to diverge. A channel missing samples does not move; it has no
        // sample at those indices, and the existing epoch/tile gap machinery
        // draws an honest hole.
        //
        // The per-line epoch list is KEPT for the wall-clock/deskew epoch
        // bookkeeping the renderer still reads (pruning, oldest-index
        // bounds), but it is no longer the source of X.
        private readonly Enf.OcsFFT.Core.Signals.SharedTimeAxis[] _lineTimeAxes =
            new Enf.OcsFFT.Core.Signals.SharedTimeAxis[LineCount];
        private readonly object[] _lineClockDomains = new object[LineCount];
        private readonly bool[] _lineClockFollower = new bool[LineCount];
        private readonly object _clockDomainGate = new object();
        private readonly long[] _streamPosition = new long[LineCount];
        private readonly double[] _lineSkewSeconds = new double[LineCount];
        private readonly double[] _lineGroupCentreSeconds = new double[LineCount];
        // The UI knob is only deskew. The mirror feed's EFFECTIVE offset
        // also includes the acquisition group's centre (HighRes/average).
        // Treating them as the same scalar shifts every epoch backwards at
        // each UI snapshot and forwards at each feed, causing jitter/drift.
        private readonly double[] _lineUserSkewSeconds = new double[LineCount];
        private readonly int[] _lineSincFactor = new int[LineCount];
        private readonly double[] _lastDrawnCoverage = new double[LineCount];
        private readonly double[] _lastDrawnLatestX = new double[LineCount];
        private readonly double[] _lastDrawnSpanSec = new double[LineCount];
        private readonly double[] _staticMinX = new double[LineCount];
        private readonly double[] _staticMaxX = new double[LineCount];
        private readonly double[] _staticMinY = new double[LineCount];
        private readonly double[] _staticMaxY = new double[LineCount];
        private readonly bool[] _staticHasBounds = new bool[LineCount];

        private volatile bool _streaming;
        private int _fifoCapacity = DefaultMaxStreamPoints;
        private int _pendingGrowCapacity;
        private long _backwardChunkDrops;

        private bool _streamPassEverRan;
        private double _passMinAnchor = double.PositiveInfinity;
        private double _passMaxAnchor = double.NegativeInfinity;
        private double _lastPassAnchorSpreadSeconds;
        // Rolling ENF ADC channels share one physical sample grid. Snapshot
        // their newest X together; render every participating line against
        // the SAME right edge. A lagging line ends in an honest blank, not a
        // private, shifted window that makes two frequencies look out of sync.
        private int _passRequestedMask;
        private int _passSharedMask;
        private int _lastPassSharedMask;
        private readonly double[] _passSharedRight = new double[LineCount];
        private readonly Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot[] _passAxisSnapshots =
            new Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot[LineCount];
        private readonly long[] _passGridTotal = new long[LineCount];
        private readonly long[] _passGridFirst = new long[LineCount];
        private readonly int[] _passEpochCount = new int[LineCount];
        private readonly double[] _passLineSkewSeconds = new double[LineCount];
        private readonly double[] _passBaseSkewSeconds = new double[LineCount];
        private bool _passActive;
        // M5 standalone direct planar state (valid without any mirror samples).
        private int _directPlanarActiveMask;
        private readonly double[] _directLiveEdgeX = new double[LineCount];
        private readonly double[] _directOldestX = new double[LineCount];
        private readonly double[] _directRetainedSpanSec = new double[LineCount];

        // Axis & viewport state
        private string _xTitle = "Time (s)";
        private string _yTitle = "Level (div)";
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _xTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle.Si;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _yTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain;
        private double _xMin = 0.0, _xMax = 0.002;
        private double _yMin = -4.0, _yMax = 4.0;
        private double _lastPushedXMin = 0.0, _lastPushedXMax = 0.002;
        private bool _autoRangeX = false, _autoRangeY = false;
        private double _yMarginMin = 0.12, _yMarginMax = 0.12;
        private bool _userZoomed = false;

        // Overlays
        private double[] _guideYs = new double[0];
        private string[] _guideLabels = new string[0];
        private bool[] _guideLabelAbove = new bool[0];
        private bool _showTrigTimeGuide;
        private double _trigTimeGuideX;
        private string _trigTimeGuideLabel = string.Empty;
        private double[] _regionStarts = new double[0];
        private double[] _regionEnds = new double[0];
        private string[] _regionLabels = new string[0];
        // R667: WHO SET THIS REGION FAMILY. Point markers have carried an
        // owner string since they were introduced; regions did not, so
        // ClearRegionMarkers() was all-or-nothing and the scope's mask had
        // no way to clear its own bands without erasing every other
        // window's regions. The owner is opaque to the chart and empty for
        // the legacy unnamed callers (which keep the old replace/clear
        // semantics).
        private string _regionOwner = string.Empty;
        private readonly Dictionary<string, PointMarkerGroup> _pointMarkers = new Dictionary<string, PointMarkerGroup>(StringComparer.Ordinal);

        // Cursors
        private bool _showVertCursors, _showHorizCursors;
        private double _cursorA, _cursorB, _cursorC, _cursorD;
        private int _dragCursor; // 0=none, 1=A, 2=B, 3=C, 4=D

        // Mouse pan, smooth 2D drag-zoom (NativeChartSurface parity) & box zoom
        private bool _panning;
        private bool _dragZooming;
        private int _dragZoomAxisMask; // 1=X, 2=Y, 3=both
        private Point _panStartPt;
        private double _panStartXMin, _panStartXMax, _panStartYMin, _panStartYMax;
        private double _dragZoomAnchorX, _dragZoomAnchorY;
        private bool _boxZooming;
        private Point _boxStartPt, _boxCurrentPt;
        private bool _editMode;
        private bool _freehandDrawing;
        private double[] _xyTrailX;
        private double[] _xyTrailY;
        private int _xyTrailCap;
        private int _xyTrailCount;
        private int _xyTrailHead;

        public bool AutoStickyZoom { get; set; }
        public bool EnableMouseDragPan { get; set; }

        private enum OverviewDragKind
        {
            None = 0,
            Pan = 1,
            ResizeLeft = 2,
            ResizeRight = 3,
        }
        private OverviewDragKind _ovDragKind;
        private double _ovGrabX;
        private double _ovGrabXMin, _ovGrabXMax;

        // Reusable WriteableBitmap trace & overview rasterizers (zero StreamGeometry / zero per-frame allocations)
        private WriteableBitmap _traceBitmap;
        private int[] _tracePixels;
        private int _traceBmpW, _traceBmpH;
        private WriteableBitmap _ovBitmap;
        private int[] _ovPixels;
        private int _ovBmpW, _ovBmpH;
        private long _lastOverviewInvalidateTicks;
        private DrawingGroup _cachedGridGroup;
        private double _cachedGridW, _cachedGridH, _cachedGridXMin, _cachedGridXMax, _cachedGridYMin, _cachedGridYMax;
        private bool _sceneDirty = true;
        private Rect _cachedPlotClipRect;
        private RectangleGeometry _cachedPlotClip;
        private readonly FormattedText[] _cachedYTickTexts = new FormattedText[5];
        private double _cachedYTickMin = double.NaN;
        private double _cachedYTickMax = double.NaN;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _cachedYTickStyle;
        private readonly FormattedText[] _cachedXTickTexts = new FormattedText[6];
        private double _cachedXTickMin = double.NaN;
        private double _cachedXTickMax = double.NaN;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _cachedXTickStyle;
        private double _cachedAxisDpi = double.NaN;
        private string _cachedXTitleStr;
        private FormattedText _cachedXTitleText;
        private string _cachedYTitleStr;
        private FormattedText _cachedYTitleText;
        private double _cachedYTitleMidY = double.NaN;
        private RotateTransform _cachedYTitleTransform;
        private double _cachedW, _cachedH;
        private double _cachedDpiScaleX;
        private double _cachedDpiScaleY;
        private double _cachedPixelsPerDip;
        private FormattedText _cachedCursorTextA;
        private FormattedText _cachedCursorTextB;
        private FormattedText _cachedCursorTextC;
        private FormattedText _cachedCursorTextD;
        private double _cachedCursorTextDpi = double.NaN;
        private long _lastTraceBuildStopwatchTicks;
        private int _deferredTracePacedPending;

        // Reusable mirror-fallback scratch buffers (zero per-frame allocations)
        private double[] _mirrorPtXScratch = new double[0];
        private double[] _mirrorPtYScratch = new double[0];
        private double[] _mirrorBxScratch = new double[0];
        private double[] _mirrorBminScratch = new double[0];
        private double[] _mirrorBmaxScratch = new double[0];
        private bool[] _mirrorBhasScratch = new bool[0];
        private bool[] _mirrorBgapScratch = new bool[0];

        // Telemetry counters
        private int _appendCount;
        private int _renderCount;
        private double _drawMaxMs;
        private double _drawSumMs;
        private int _drawSamples;
        private double _lastRenderTraceBuildMs;
        private double _lastRenderBitmapWriteMs;
        private double _lastRenderOverlayMs;
        private double _lastRenderTotalMs;
        private double _overviewMaxMs;
        private bool _overviewVisible = false;

        public int LastXyGuardBits;

        public event EventHandler CursorMoved;
        public event EventHandler UserViewChanged;
        public event EventHandler ViewFit;
        public event EventHandler<Enf.OcsFFT.Charting.Views.FreehandEditEventArgs> FreehandEdit;

        public NativeScopeChart()
        {
            AutoStickyZoom = true;
            EnableMouseDragPan = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < LineCount; i++)
            {
                _renderLines[i] = new LineRenderState();
                _mirrorGates[i] = new object();
                _mirrorEpochs[i] = new List<MirrorEpoch>(8);
                _lineTimeAxes[i] = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
                _lineClockDomains[i] = new object();
                _lineSincFactor[i] = 1;
            }

            _plotSurface = new PlotSurface(this);
            _plotSurface.MouseLeftButtonDown += OnPlotMouseDown;
            _plotSurface.MouseRightButtonDown += OnPlotRightDown;
            _plotSurface.MouseMove += OnPlotMouseMove;
            _plotSurface.MouseLeftButtonUp += OnPlotMouseUp;
            _plotSurface.MouseRightButtonUp += OnPlotRightUp;
            _plotSurface.MouseWheel += OnPlotMouseWheel;
            Grid.SetRow(_plotSurface, 0);
            Children.Add(_plotSurface);

            _overviewSurface = new OverviewSurface(this);
            _overviewSurface.MouseLeftButtonDown += OnOverviewMouseDown;
            _overviewSurface.MouseMove += OnOverviewMouseMove;
            _overviewSurface.MouseLeftButtonUp += OnOverviewMouseUp;
            _overviewSurface.MouseWheel += OnOverviewMouseWheel;
            var ovGrid = new Grid();
            ovGrid.Children.Add(_overviewSurface);
            var ovLabel = new TextBlock
            {
                Text = "CAPTURE OVERVIEW  (drag window to pan · drag edges to zoom · 2x click to fit)",
                FontSize = 9,
                Foreground = DimBrush,
                Margin = new Thickness(6, 2, 0, 0),
                IsHitTestVisible = false
            };
            ovGrid.Children.Add(ovLabel);
            _overviewHost = new Border
            {
                Height = 76,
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
        }

        public bool IsOverviewVisible
        {
            get { return _overviewVisible; }
            set
            {
                _overviewVisible = value;
                _overviewHost.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                if (value)
                {
                    _lastOverviewInvalidateTicks = Environment.TickCount64;
                    _overviewSurface.InvalidateVisual();
                }
            }
        }

        private void InvalidateOverviewIfDue()
        {
            if (!_overviewVisible || Visibility != Visibility.Visible) return;
            long now = Environment.TickCount64;
            if ((now - _lastOverviewInvalidateTicks) < 250L) return;
            _lastOverviewInvalidateTicks = now;
            _overviewSurface.InvalidateVisual();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _cachedDpiScaleX = newDpi.DpiScaleX > 0.0 ? newDpi.DpiScaleX : 1.0;
            _cachedDpiScaleY = newDpi.DpiScaleY > 0.0 ? newDpi.DpiScaleY : 1.0;
            _cachedPixelsPerDip = newDpi.PixelsPerDip > 0.0 ? newDpi.PixelsPerDip : 1.0;
            _sceneDirty = true;
            _plotSurface.InvalidateVisual();
        }

        private void EnsureCachedDpi()
        {
            if (_cachedDpiScaleX <= 0.0 || _cachedDpiScaleY <= 0.0 || _cachedPixelsPerDip <= 0.0)
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(this);
                _cachedDpiScaleX = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
                _cachedDpiScaleY = dpi.DpiScaleY > 0.0 ? dpi.DpiScaleY : 1.0;
                _cachedPixelsPerDip = dpi.PixelsPerDip > 0.0 ? dpi.PixelsPerDip : 1.0;
            }
        }

        private void InvalidateTraces()
        {
            _sceneDirty = true;
            long minTicks = Enf.OcsFFT.Charting.Native.NativeRenderPolicy.MinFrameIntervalTicks;
            if (minTicks > 0 && _streaming)
            {
                long elapsed = Stopwatch.GetTimestamp() - Volatile.Read(ref _lastTraceBuildStopwatchTicks);
                if (elapsed >= 0 && elapsed < minTicks)
                {
                    if (Interlocked.Exchange(ref _deferredTracePacedPending, 1) == 0)
                    {
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                            new Action(delegate
                            {
                                Interlocked.Exchange(ref _deferredTracePacedPending, 0);
                                if (_sceneDirty) _plotSurface.InvalidateVisual();
                            }));
                    }
                    return;
                }
            }
            _plotSurface.InvalidateVisual();
        }

        private void InvalidateOverlays()
        {
            _plotSurface.InvalidateVisual();
        }

        // =====================================================================
        // Axis & Line configuration API
        // =====================================================================

        public void SetAxisStyle(string xTitle, string yTitle, Enf.OcsFFT.Charting.Views.AxisTickStyle xTicks, Enf.OcsFFT.Charting.Views.AxisTickStyle yTicks)
        {
            if (xTitle != null) _xTitle = xTitle;
            if (yTitle != null) _yTitle = yTitle;
            _xTickStyle = xTicks;
            _yTickStyle = yTicks;
            InvalidateOverlays();
        }

        public void SetAxisAutoRange(bool xAxis, bool yAxis)
        {
            _autoRangeX = xAxis;
            _autoRangeY = yAxis;
            if (xAxis || yAxis) FitDataBounds(xAxis, yAxis);
            InvalidateTraces();
        }

        /// <summary>Set the fractional space below and above data when the
        /// Y axis is fitted. Manual zoom remains unchanged.</summary>
        public void SetYMarginFraction(double minFraction, double maxFraction)
        {
            _yMarginMin = double.IsNaN(minFraction) || double.IsInfinity(minFraction) || minFraction < 0 ? 0 : minFraction;
            _yMarginMax = double.IsNaN(maxFraction) || double.IsInfinity(maxFraction) || maxFraction < 0 ? 0 : maxFraction;
            if (_autoRangeY && !(AutoStickyZoom && _userZoomed)) FitDataBounds(false, true);
            InvalidateTraces();
        }

        public void SetXRange(double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max)) return;
            if (max <= min) max = min + 1e-9;
            _xMin = min;
            _xMax = max;
            _lastPushedXMin = min;
            _lastPushedXMax = max;
            _userZoomed = false;
            InvalidateTraces();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
        }

        public void SetYRange(double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max)) return;
            if (max <= min) max = min + 1e-6;
            _yMin = min;
            _yMax = max;
            _userZoomed = false;
            InvalidateTraces();
        }

        public bool TryGetVisibleXRange(out double min, out double max)
        {
            min = _xMin;
            max = _xMax;
            return max > min && !double.IsNaN(min) && !double.IsNaN(max);
        }

        public bool TryGetVisibleYRange(out double min, out double max)
        {
            min = _yMin;
            max = _yMax;
            return max > min && !double.IsNaN(min) && !double.IsNaN(max);
        }

        public bool XViewMatchesPush()
        {
            if (_userZoomed) return false;
            double span = Math.Max(1e-12, _lastPushedXMax - _lastPushedXMin);
            return Math.Abs(_xMin - _lastPushedXMin) <= span * 1e-6
                && Math.Abs(_xMax - _lastPushedXMax) <= span * 1e-6;
        }

        public void SetLineVisible(int line, bool visible)
        {
            CheckLine(line);
            _renderLines[line].Visible = visible;
            InvalidateTraces();
        }

        public void SetLineStroke(int line, byte r, byte g, byte b, double thickness, double[] dash)
        {
            CheckLine(line);
            _hasCustomLineBgra[line] = true;
            _customLineBgra[line] = unchecked((int)(0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b));
            _customLineThickness[line] = Math.Max(1, Math.Min(4, (int)Math.Round(thickness)));
            _customLineDashed[line] = dash != null && dash.Length > 0;
            InvalidateTraces();
        }

        private int GetLineBgra(int line)
        {
            return _hasCustomLineBgra[line] ? _customLineBgra[line] : PaletteBgra[line];
        }

        private int GetLineThicknessPx(int line)
        {
            if (_hasCustomLineBgra[line] && _customLineThickness[line] > 0)
                return _customLineThickness[line];
            return line == 4 ? 1 : 2;
        }

        private bool IsLineDashed(int line)
        {
            return _hasCustomLineBgra[line] ? _customLineDashed[line] : (line == 4);
        }

        public void ClearMarkers()
        {
            ClearPointMarkers();
            ClearRegionMarkers();
        }

        public void SetEditMode(bool enabled)
        {
            _editMode = enabled;
            if (!enabled && _freehandDrawing)
            {
                _freehandDrawing = false;
                _plotSurface.ReleaseMouseCapture();
            }
            _plotSurface.Cursor = enabled ? Cursors.Pen : Cursors.Arrow;
        }

        public void BeginStream(int fifoCapacity)
        {
            ClearAll();
            BeginFixedFifoStream(fifoCapacity);
        }

        public void BeginTrail(int capacity)
        {
            BeginXyTrail(capacity);
        }

        public void AppendTrail(double[] xs, double[] ys)
        {
            AppendXyTrail(xs, ys);
        }

        public void AppendStream(int line, double[] samples, double sampleRateHz)
        {
            AppendStream(line, samples, sampleRateHz, 0.0);
        }

        public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)
        {
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            FeedStreamMirror(line, samples, sampleRateHz, tSkewSeconds);

            double span = 0.0;
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line] || _gridTotal[line] < 2) return;
                long total = _gridTotal[line];
                long fifo = _gridFifoCap[line] > 0 ? _gridFifoCap[line] : total;
                long minStart = Math.Max(_mirrorStart[line], total - fifo);
                long visCount = Math.Max(2L, total - minStart);
                double dx = _gridDx[line] > 0 ? _gridDx[line] : (1.0 / Math.Max(1.0, sampleRateHz));
                span = (visCount - 1L) * dx;
            }
            if (span <= 0.0) return;
            BeginStreamRenderPass();
            RenderStreamWindow(line, span, 0.0, 2048, 1);
            EndStreamRenderPass();
            if (_autoRangeY && !_userZoomed) FitDataBounds(false, true);
        }

        public void BeginXyTrail(int capacity)
        {
            int cap = Math.Max(64, Math.Min(20000, capacity));
            _xyTrailCap = cap;
            _xyTrailX = new double[cap];
            _xyTrailY = new double[cap];
            _xyTrailCount = 0;
            _xyTrailHead = 0;
        }

        public void AppendXyTrail(double[] xs, double[] ys)
        {
            if (xs == null || ys == null) return;
            int n = Math.Min(xs.Length, ys.Length);
            if (n <= 0) return;
            if (_xyTrailX == null || _xyTrailCap < 64) BeginXyTrail(2048);

            for (int i = 0; i < n; i++)
            {
                int slot = (_xyTrailHead + _xyTrailCount) % _xyTrailCap;
                if (_xyTrailCount < _xyTrailCap)
                {
                    _xyTrailX[slot] = xs[i];
                    _xyTrailY[slot] = ys[i];
                    _xyTrailCount++;
                }
                else
                {
                    _xyTrailX[_xyTrailHead] = xs[i];
                    _xyTrailY[_xyTrailHead] = ys[i];
                    _xyTrailHead = (_xyTrailHead + 1) % _xyTrailCap;
                }
            }

            double[] outX = new double[_xyTrailCount];
            double[] outY = new double[_xyTrailCount];
            for (int i = 0; i < _xyTrailCount; i++)
            {
                int idx = (_xyTrailHead + i) % _xyTrailCap;
                outX[i] = _xyTrailX[idx];
                outY[i] = _xyTrailY[idx];
            }
            SetParametricData(0, outX, outY);
        }

        public void SetLineSkew(int line, double tSkewSeconds)
        {
            CheckLine(line);
            if (double.IsNaN(tSkewSeconds) || double.IsInfinity(tSkewSeconds)) return;
            double shift;
            lock (_mirrorGates[line])
            {
                shift = tSkewSeconds - _lineUserSkewSeconds[line];
                if (shift == 0) return;
                _lineUserSkewSeconds[line] = tSkewSeconds;
                _lineSkewSeconds[line] += shift; // preserve the feed's group-centre offset
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                for (int i = 0; i < epochs.Count; i++)
                {
                    MirrorEpoch ep = epochs[i];
                    ep.X0 += shift;
                    epochs[i] = ep; // struct: persist the shifted historical X0
                }
                // A live span is cached between pulls. Shift its currently
                // painted coordinates too, or the badge/mirror moves while
                // the trace itself stays at its former X until the next
                // expensive rewrite (the apparent per-channel phase jump).
                LineRenderState lr = _renderLines[line];
                if (lr.Kind == LineKind.RollingEnvelope && lr.BucketX != null)
                {
                    for (int i = 0; i < lr.BucketCount; i++) lr.BucketX[i] += shift;
                    lr.BucketLeftX += shift;
                    lr.BucketRightX += shift;
                }
                else if (lr.Kind == LineKind.UniformStatic && lr.StaticY != null)
                {
                    // The knob can change while a triggered/file window is
                    // frozen. Pixels, bounds and cursor epochs must move as
                    // ONE view, rather than only the mirror moving.
                    lr.StaticX0 += shift;
                    if (_staticHasBounds[line])
                    {
                        _staticMinX[line] += shift;
                        _staticMaxX[line] += shift;
                    }
                }
                else if (lr.Kind == LineKind.Parametric && lr.TimeAxisSkew && lr.ParamX != null)
                {
                    // Gap-aware and sparse file views have X arrays, not a
                    // uniform X0; move only genuine time-axis projections.
                    for (int i = 0; i < lr.ParamX.Length; i++)
                        if (!double.IsNaN(lr.ParamX[i])) lr.ParamX[i] += shift;
                    // The overview is folded from this very array lazily;
                    // dropping it makes the next paint re-bin the shifted
                    // X instead of shifting a stale summary twice.
                    lr.StaticOverview = null;
                    lr.OverviewSourceX = null;
                    lr.OverviewSourceY = null;
                    if (_staticHasBounds[line])
                    {
                        _staticMinX[line] += shift;
                        _staticMaxX[line] += shift;
                    }
                }
            }
            InvalidateTraces();
        }

        public void ClearDirectPlanarState(int line = -1)
        {
            if (line < 0)
            {
                _directPlanarActiveMask = 0;
                for (int i = 0; i < LineCount; i++)
                {
                    _directLiveEdgeX[i] = double.NaN;
                    _directOldestX[i] = double.NaN;
                    _directRetainedSpanSec[i] = 0.0;
                    _renderLines[i].BucketDirectPlanar = false;
                    _renderLines[i].DirectPlanarPoints = false;
                    _renderLines[i].DirectOverviewCount = 0;
                }
                return;
            }
            if (line >= LineCount) return;
            _directPlanarActiveMask &= ~(1 << line);
            _directLiveEdgeX[line] = double.NaN;
            _directOldestX[line] = double.NaN;
            _directRetainedSpanSec[line] = 0.0;
            _renderLines[line].BucketDirectPlanar = false;
            _renderLines[line].DirectPlanarPoints = false;
            _renderLines[line].DirectOverviewCount = 0;
        }

        public void ClearLine(int line)
        {
            CheckLine(line);
            var lr = _renderLines[line];
            lr.Kind = LineKind.None;
            lr.History = null;
            lr.HistoryFill = null;
            lr.HistoryPen = null;
            lr.StaticY = null;
            lr.StaticOverview = null;
            lr.OverviewSourceX = null;
            lr.OverviewSourceY = null;
            lr.OverviewSourceCount = -1;
            lr.ParamX = null;
            lr.ParamY = null;
            lr.ParamCount = -1;
            lr.BucketCount = 0;
            _staticHasBounds[line] = false;
            _lastDrawnCoverage[line] = 0;
            _lastDrawnLatestX[line] = 0;
            _lastDrawnSpanSec[line] = 0;
            ClearDirectPlanarState(line);
            InvalidateMirror(line);
            InvalidateTraces();
        }

        public void ClearAll()
        {
            _streaming = false;
            _userZoomed = false;
            ClearDirectPlanarState(-1);
            for (int i = 0; i < LineCount; i++)
            {
                var lr = _renderLines[i];
                lr.Kind = LineKind.None;
                lr.History = null;
                lr.HistoryFill = null;
                lr.HistoryPen = null;
                lr.StaticY = null;
                lr.StaticOverview = null;
                lr.OverviewSourceX = null;
                lr.OverviewSourceY = null;
                lr.OverviewSourceCount = -1;
                lr.ParamX = null;
                lr.ParamY = null;
                lr.ParamCount = -1;
                lr.BucketCount = 0;
                _staticHasBounds[i] = false;
                _lastDrawnCoverage[i] = 0;
                InvalidateMirror(i);
            }
            _pointMarkers.Clear();
            ClearRegionMarkers();
            InvalidateTraces();
        }

        // =====================================================================
        // Static / Triggered / Capture / X-Y Data API (zero X-array allocation)
        // =====================================================================

        /// <summary>R742: when false, a dense static trace draws every
        /// sample instead of one exact min/max pair per pixel column.
        /// Default TRUE: the column IS the widest thing the screen can show,
        /// so the envelope hides nothing a pixel could have carried, while it
        /// keeps single-sample spikes a stride or a mean would bury.
        /// Recorded data is untouched by this flag in either state.</summary>
        public bool PixelEnvelopeEnabled { get; set; } = true;

        public void SetLineData(int line, double[] samples, double sampleRateHz, int maxPoints)
        {
            SetLineData(line, samples, sampleRateHz, 0.0, maxPoints);
        }

        public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            CheckLine(line);
            if (samples == null) throw new ArgumentNullException("samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds)) t0Seconds = 0.0;

            _streaming = false;
            double dx = 1.0 / sampleRateHz;
            // Triggered/static callers pass trigger origin + X-position;
            // rolling feeds carry deskew separately. Apply the current
            // knob also to this static trace's origin, including its very
            // first publication after a run with no rolling feed.
            double staticX0 = t0Seconds + _lineUserSkewSeconds[line];
            // The scope's Transform reuses its per-channel scratch array.
            // A static trace must not change behind the chart's cached
            // geometry or diverge from the cursor mirror when that scratch
            // is rewritten for Zoom/Math/a different view. Default mode
            // leases ONE exact-length copy to both pixels and the mirror;
            // explicit opt-in still borrows an immutable caller array.
            double[] retained = ShareStaticSamplesWithoutCopy ? samples : (double[])samples.Clone();
            var lr = _renderLines[line];
            lr.Kind = LineKind.UniformStatic;
            lr.StaticY = retained;
            lr.StaticOverview = BuildUniformOverview(retained);
            lr.StaticX0 = staticX0;
            lr.StaticDx = dx;
            lr.ParamX = null;
            lr.ParamY = null;
            lr.BucketCount = 0;

            // The mirror sees precisely the same immutable view as pixels.
            // Treat even an owned retained copy as shared so the next live
            // feed detaches before writing into the static chart's array.
            lock (_mirrorGates[line])
            {
                int n = retained.Length;
                _mirrorY[line] = retained;
                _sharedStaticMirror[line] = true;
                _mirrorHead[line] = 0;
                _mirrorStart[line] = 0;
                _gridTotal[line] = n;
                _gridFifoCap[line] = n;
                _gridDx[line] = dx;
                _gridUniform[line] = n > 0;
                _gridLinear[line] = false;
                _mirrorEpochs[line].Clear();
                if (n > 0) _mirrorEpochs[line].Add(new MirrorEpoch { Start = 0, X0 = staticX0, Dx = dx });
            }

            UpdateBoundsForUniform(line, retained, staticX0, dx);
            if ((_autoRangeX || _autoRangeY) && !(AutoStickyZoom && _userZoomed)) FitDataBounds(_autoRangeX, _autoRangeY);
            _lastDrawnCoverage[line] = retained.Length > 0 ? 1.0 : 0.0;
            InvalidateTraces();
        }

        /// <summary>Sample the chart's installed static geometry, including its
        /// actual skew-adjusted time axis. This is not a pixel/compositor claim.</summary>
        public void ProbeStaticLine(Enf.OcsFFT.Core.Acquisition.ScopeDataTrace trace, int line)
        {
            if (trace == null) return;
            try
            {
                CheckLine(line);
                var lr = _renderLines[line];
                if (lr.Kind != LineKind.UniformStatic || lr.StaticY == null) return;
                trace.ProbeArray(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartValue, line, 0, lr.StaticY);
                trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.TriggerTimeOrigin, line, 0, lr.StaticX0);
                trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.TriggerRate, line, 0, 1.0 / lr.StaticDx);
            }
            catch (Exception) { trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ProbeError, line, 4, 2); }
        }

        public int SetCaptureTraceData(int line, double[] samples, double sampleRateHz,
            double t0Seconds, int maxBuckets, int[] seams)
        {
            CheckLine(line);
            int bucketBudget = Math.Max(1, Math.Min(maxBuckets,
                Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets));
            var points = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.Create(
                samples, seams, sampleRateHz, t0Seconds, bucketBudget);
            InstallParametric(line, points.X, points.Y, true);
            return points.HiddenBuckets;
        }

        public int CaptureSparseBucketBudget(int requested)
        {
            if (requested < 1) throw new ArgumentOutOfRangeException("requested");
            return Math.Min(requested, Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets);
        }

        public void SetCaptureSparseData(int line, double[] xs, double[] ys)
        {
            CheckLine(line);
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length) throw new ArgumentException("Sparse point arrays must have equal lengths.");
            int maximum = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets * 2;
            if (xs.Length > maximum) throw new ArgumentException("Sparse points exceed the safe chart budget.");

            double[] safeY = ys;
            double previous = double.NegativeInfinity;
            for (int i = 0; i < xs.Length; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsInfinity(xs[i]) || xs[i] < previous)
                    throw new ArgumentException("Sparse X coordinates must be finite and sorted.");
                previous = xs[i];
                if (double.IsInfinity(ys[i]))
                {
                    if (object.ReferenceEquals(safeY, ys)) safeY = (double[])ys.Clone();
                    safeY[i] = double.NaN;
                }
            }
            InstallParametric(line, xs, safeY, true);
        }

        public void SetParametricData(int line, double[] xs, double[] ys)
        {
            SetParametricDataCore(line, xs, ys, true);
        }

        /// <summary>Present an X-Y frame while the two input mirrors remain
        /// the live acquisition owners. The curve is not a time mirror.</summary>
        public void SetLiveXyData(int line, double[] xs, double[] ys)
        {
            SetParametricDataCore(line, xs, ys, false);
        }

        /// <summary>Zero-allocation X-Y publish backed by per-line reusable buffers.</summary>
        public void SetLiveXyData(int line, double[] xs, double[] ys, int count)
        {
            CheckLine(line);
            if (xs == null || ys == null || count < 0 || count > xs.Length || count > ys.Length) return;
            var lr = _renderLines[line];
            if (lr.LiveXyScratchX == null || lr.LiveXyScratchX.Length < count)
            {
                int alloc = Math.Max(count, 2048);
                lr.LiveXyScratchX = new double[alloc];
                lr.LiveXyScratchY = new double[alloc];
            }
            if (count > 0)
            {
                Array.Copy(xs, 0, lr.LiveXyScratchX, 0, count);
                Array.Copy(ys, 0, lr.LiveXyScratchY, 0, count);
            }
            lr.Kind = LineKind.Parametric;
            lr.TimeAxisSkew = false;
            lr.StaticY = null;
            lr.StaticOverview = null;
            lr.BucketCount = 0;
            lr.BucketDirectPlanar = false;
            lr.DirectOverviewCount = 0;
            lr.ParamX = lr.LiveXyScratchX;
            lr.ParamY = lr.LiveXyScratchY;
            lr.ParamCount = count;
            lr.OverviewSourceX = null;
            lr.OverviewSourceY = null;
            lr.OverviewSourceCount = -1;
            _lastDrawnCoverage[line] = 0;
            UpdateBoundsForParametric(line, lr.ParamX, lr.ParamY, count);
            if ((_autoRangeX || _autoRangeY) && !(AutoStickyZoom && _userZoomed)) FitDataBounds(_autoRangeX, _autoRangeY);
            InvalidateTraces();
            var trace = Volatile.Read(ref _scopeDataTrace);
            if (trace != null && trace.ProbeDue(11))
                try
                {
                    trace.ProbeContext(11, -1, count);
                    int last = count - 1;
                    for (int k = 0; k < 3 && last >= 0; k++)
                    {
                        int n = k == 0 ? 0 : k == 1 ? last / 2 : last;
                        if (k == 1 && n == 0 || k == 2 && n == last / 2) continue;
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.XyX, line, n, lr.ParamX[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.XyY, line, n, lr.ParamY[n]);
                    }
                }
                catch (Exception) { trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ProbeError, line, 11, 0); }
        }

        /// <summary>Clear only a previously drawn X-Y curve, retaining its
        /// acquisition mirrors so a later aligned pair can recover.</summary>
        public void ClearLiveXyData(int line)
        {
            CheckLine(line);
            var lr = _renderLines[line];
            if (lr.Kind != LineKind.Parametric) return;
            lr.Kind = LineKind.None;
            lr.ParamX = null;
            lr.ParamY = null;
            lr.ParamCount = -1;
            lr.StaticOverview = null;
            lr.OverviewSourceX = null;
            lr.OverviewSourceY = null;
            lr.OverviewSourceCount = -1;
            _staticHasBounds[line] = false;
            _lastDrawnCoverage[line] = 0;
            InvalidateTraces();
        }

        private void SetParametricDataCore(int line, double[] xs, double[] ys, bool retireMirror)
        {
            CheckLine(line);
            if (xs == null || ys == null) return;
            var lr = _renderLines[line];
            // Replacing a uniform line (notably scope CH1 with an X-Y or
            // file preview) must retire its old sample-index mirror. The
            // parametric X values are not a uniform ADC grid; a cursor or
            // phase snapshot must not read the previous capture behind the
            // newly drawn line. Do not set _streaming=false here: line 6's
            // live reference/mask overlay shares a rolling chart.
            if (retireMirror) InvalidateMirror(line);
            lr.Kind = LineKind.Parametric;
            lr.TimeAxisSkew = false; // XY/generic parametric X has no time origin
            lr.StaticY = null;
            lr.StaticOverview = null; // folded on demand from this pair
            lr.BucketCount = 0;
            lr.BucketDirectPlanar = false;
            lr.DirectOverviewCount = 0;
            lr.ParamX = xs;
            lr.ParamY = ys;
            lr.ParamCount = -1;
            lr.OverviewSourceX = null;
            lr.OverviewSourceY = null;
            lr.OverviewSourceCount = -1;
            _lastDrawnCoverage[line] = 0; // not a live envelope anymore
            UpdateBoundsForParametric(line, xs, ys);
            if ((_autoRangeX || _autoRangeY) && !(AutoStickyZoom && _userZoomed)) FitDataBounds(_autoRangeX, _autoRangeY);
            InvalidateTraces();
        }

        private void InstallParametric(int line, double[] xs, double[] ys, bool timeAxis = false)
        {
            _streaming = false;
            var lr = _renderLines[line];
            lr.Kind = LineKind.Parametric;
            lr.TimeAxisSkew = timeAxis;
            lr.StaticY = null; // release an old large uniform capture
            lr.StaticOverview = null;
            lr.BucketCount = 0;
            // These projections are sampled at file/capture time, before the
            // user's deskew. Own X so a knob update cannot mutate the caller's
            // sparse index array (nor double-apply deskew on the next draw).
            double[] displayX = xs;
            if (timeAxis)
            {
                displayX = (double[])xs.Clone();
                double skew = _lineUserSkewSeconds[line];
                for (int i = 0; i < displayX.Length; i++)
                    if (!double.IsNaN(displayX[i])) displayX[i] += skew;
            }
            lr.ParamX = displayX;
            lr.ParamY = ys;
            lr.StaticOverview = null; // folded on demand from this pair
            lr.OverviewSourceX = null;
            lr.OverviewSourceY = null;
            InvalidateMirror(line);
            _lastDrawnCoverage[line] = 0;
            UpdateBoundsForParametric(line, displayX, ys);
            if ((_autoRangeX || _autoRangeY) && !(AutoStickyZoom && _userZoomed)) FitDataBounds(_autoRangeX, _autoRangeY);
            InvalidateTraces();
        }

        // =====================================================================
        // Streaming Mirror & Wire-Clock Epoch Model (Rolling Y-T + Live X-Y)
        // =====================================================================

        public int MaxStreamPoints()
        {
            return _fifoCapacity;
        }

        /// <summary>Assign a line to a physical clock domain. Lines passed the
        /// same identity object share one sample-index-to-time function. Null
        /// means unknown/private and therefore never joins another line.</summary>
        public void SetLineClockDomain(int line, object clockIdentity)
        {
            SetLineClockDomain(line, clockIdentity, false);
        }

        // Derived data may read a physical axis but must never seed or break
        // it from a late queue; only acquisition channels are clock writers.
        public void SetLineClockDomain(int line, object clockIdentity, bool follower)
        {
            CheckLine(line);
            if (follower && clockIdentity == null)
                throw new ArgumentException("A clock follower needs a known clock identity.", "clockIdentity");
            object key = clockIdentity ?? new object();
            lock (_clockDomainGate)
            {
                lock (_mirrorGates[line])
                {
                    if (_gridUniform[line] || _gridTotal[line] > _mirrorStart[line])
                        throw new InvalidOperationException("A line clock domain cannot change after samples have been fed.");
                }
                Enf.OcsFFT.Core.Signals.SharedTimeAxis axis = null;
                for (int i = 0; i < LineCount; i++)
                {
                    if (i != line && object.ReferenceEquals(_lineClockDomains[i], key))
                    {
                        axis = _lineTimeAxes[i];
                        break;
                    }
                }
                if (follower && axis == null)
                    throw new InvalidOperationException("A derived line requires an already assigned acquisition clock.");
                _lineClockDomains[line] = key;
                _lineClockFollower[line] = follower;
                _lineTimeAxes[line] = axis ?? new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            }
        }

        // Record acquisition timing even when its chart line is hidden. This
        // is called only by the owning synchronized acquisition path, not by
        // derived data. It does not create waveform samples or a mirror ring.
        public void NoteStreamClock(int line, long firstIndex, double sampleRateHz)
        {
            CheckLine(line);
            if (firstIndex < 0 || !(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            double dx = 1.0 / sampleRateHz;
            lock (_mirrorGates[line])
            {
                if (_lineClockFollower[line]) throw new InvalidOperationException("A derived line cannot write the acquisition clock.");
                var axis = _lineTimeAxes[line];
                if (!axis.IsSeeded) axis.Seed(firstIndex, dx);
                else if (firstIndex >= axis.FirstIndex) axis.Break(firstIndex, dx);
            }
        }

        /// <summary>Resolve one derived segment against the acquisition
        /// clock, without mutating it. The offset for acquisition geometry is
        /// not included; the caller must supply that segment's centre.</summary>
        public bool TryGetDerivedClockSpan(int line, long firstIndex, int count,
            double sampleRateHz, out double firstSeconds)
        {
            firstSeconds = 0.0;
            CheckLine(line);
            if (firstIndex < 0 || count < 1 || firstIndex > long.MaxValue - count
                || !(sampleRateHz > 0) || double.IsInfinity(sampleRateHz)) return false;
            lock (_mirrorGates[line])
            {
                if (!_lineClockFollower[line]) return false;
                var snapshot = _lineTimeAxes[line].GetSnapshot();
                Enf.OcsFFT.Core.Signals.TimeAxisBreak segment;
                long nextBreak;
                double dx = 1.0 / sampleRateHz;
                if (!snapshot.TryGetSegmentSpanAt(firstIndex, out segment, out nextBreak)
                    || firstIndex + count > nextBreak
                    || Math.Abs(segment.SecondsPerSample - dx) > dx * 1e-9) return false;
                firstSeconds = snapshot.SecondsAt(firstIndex);
                return !double.IsNaN(firstSeconds) && !double.IsInfinity(firstSeconds);
            }
        }

        public void BeginFixedFifoStream(int fifoCapacity)
        {
            int cap = Math.Max(64, Math.Min(MirrorMaxCapacity, fifoCapacity));
            _fifoCapacity = cap;
            _streaming = true;
            _streamPassEverRan = false;
            // A new stream cannot inherit direct-frame ownership or cursor
            // data from a previous run before its first render pass.
            ClearDirectPlanarState(-1);
            _backwardChunkDrops = 0;
            // A new run resets each distinct physical clock domain once.
            var resetAxes = new HashSet<Enf.OcsFFT.Core.Signals.SharedTimeAxis>();
            for (int i = 0; i < LineCount; i++)
                if (resetAxes.Add(_lineTimeAxes[i])) _lineTimeAxes[i].Reset();
            _lastPassSharedMask = 0;
            _passRequestedMask = 0;
            _passSharedMask = 0;
            _passActive = false;
            for (int i = 0; i < LineCount; i++)
            {
                _streamPosition[i] = 0;
                InvalidateMirror(i);
                // A new run cannot paint the previous run's cached span
                // while it waits for its first packet. Keep scratch arrays
                // allocated (FIFO-ONCE), retire only their valid content.
                LineRenderState lr = _renderLines[i];
                lr.Kind = LineKind.None;
                lr.BucketCount = 0;
                lr.ParamX = null;
                lr.ParamY = null;
                lr.StaticY = null;
                lr.StaticOverview = null;
                _lastDrawnCoverage[i] = 0;
                lock (_mirrorGates[i])
                {
                    _gridFifoCap[i] = cap;
                }
            }
            InvalidateTraces();
        }

        public void RestartStreamKeepingSeries(int fifoCapacity)
        {
            int cap = Math.Max(64, Math.Min(MirrorMaxCapacity, fifoCapacity));
            _fifoCapacity = cap;
            _streaming = true;
            for (int i = 0; i < LineCount; i++)
            {
                lock (_mirrorGates[i])
                {
                    _gridFifoCap[i] = cap;
                }
            }
        }

        public void EndStream()
        {
            _streaming = false;
            InvalidateTraces();
        }

        public void GrowStreamMirrorCapacity(int newCapacity)
        {
            int cap = Math.Max(64, Math.Min(MirrorMaxCapacity, newCapacity));
            Interlocked.Exchange(ref _pendingGrowCapacity, cap);
        }

        public void ExecuteMirrorGrowAsks()
        {
            int ask = Interlocked.Exchange(ref _pendingGrowCapacity, 0);
            if (ask <= 0) return;
            _fifoCapacity = Math.Max(_fifoCapacity, ask);
            for (int i = 0; i < LineCount; i++)
            {
                lock (_mirrorGates[i])
                {
                    _gridFifoCap[i] = _fifoCapacity;
                }
            }
        }

        public void FeedStreamMirror(int line, double[] samples, double sampleRateHz, double tSkewSeconds)
        {
            FeedStreamMirror(line, samples, sampleRateHz, tSkewSeconds, _streamPosition[line]);
        }

        public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,
            double tSkewSeconds, long wireStartIndex)
        {
            FeedStreamMirrorWithGroupCentre(line, samples, sampleRateHz, tSkewSeconds, wireStartIndex, 0.0);
        }

        public void FeedStreamMirrorWithGroupCentre(int line, double[] samples, double sampleRateHz,
            double tSkewSeconds, double groupCentreSeconds)
        {
            CheckLine(line);
            FeedStreamMirrorWithGroupCentre(line, samples, sampleRateHz, tSkewSeconds,
                _streamPosition[line], groupCentreSeconds);
        }

        // Effective offset consists of a movable operator deskew plus the
        // acquisition group's immutable per-epoch centre. Existing callers
        // without geometry use zero centre and keep their original contract.
        public void FeedStreamMirrorWithGroupCentre(int line, double[] samples, double sampleRateHz,
            double tSkewSeconds, long wireStartIndex, double groupCentreSeconds)
        {
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(tSkewSeconds) || double.IsInfinity(tSkewSeconds)) tSkewSeconds = 0.0;
            if (double.IsNaN(groupCentreSeconds) || double.IsInfinity(groupCentreSeconds))
                throw new ArgumentOutOfRangeException("groupCentreSeconds");

            double dx = 1.0 / sampleRateHz;
            double chunkX0 = wireStartIndex * dx + tSkewSeconds;
            int n = samples.Length;

            lock (_mirrorGates[line])
            {
                if (_lineClockFollower[line])
                {
                    var snapshot = _lineTimeAxes[line].GetSnapshot();
                    Enf.OcsFFT.Core.Signals.TimeAxisBreak segment;
                    long nextBreak;
                    if (!snapshot.TryGetSegmentSpanAt(wireStartIndex, out segment, out nextBreak)
                        || Math.Abs(segment.SecondsPerSample - dx) > dx * 1e-9
                        || wireStartIndex > long.MaxValue - n || wireStartIndex + n > nextBreak)
                        throw new InvalidOperationException("Derived samples do not fit a known acquisition-clock epoch.");
                }
                int cap = Math.Max(256, Math.Min(MirrorMaxCapacity, _fifoCapacity));
                // A finite capture may be borrowed read-only. Starting a
                // stream must allocate its own writable ring, not overwrite
                // the waveform which the measurement engine still owns.
                if (_sharedStaticMirror[line])
                {
                    _sharedStaticMirror[line] = false;
                    _mirrorY[line] = null;
                    _gridUniform[line] = false;
                    _gridTotal[line] = 0;
                    _mirrorStart[line] = _mirrorHead[line] = 0;
                    _mirrorEpochs[line].Clear();
                }
                double[] ring = _mirrorY[line];
                if (ring == null || ring.Length < cap)
                {
                    int newCap = Math.Max(cap, ring == null ? 4096 : ring.Length * 2);
                    if (newCap > MirrorMaxCapacity) newCap = MirrorMaxCapacity;
                    var next = new double[newCap];
                    if (ring != null && _gridTotal[line] > _mirrorStart[line])
                    {
                        long held = _gridTotal[line] - _mirrorStart[line];
                        if (held > newCap) held = newCap;
                        long copyStart = _gridTotal[line] - held;
                        for (long k = 0; k < held; k++)
                        {
                            long idx = copyStart + k;
                            int oldSlot = (int)((_mirrorHead[line] + (idx - _mirrorStart[line])) % ring.Length);
                            next[k] = ring[oldSlot];
                        }
                        _mirrorHead[line] = 0;
                        _mirrorStart[line] = copyStart;
                    }
                    else
                    {
                        _mirrorHead[line] = 0;
                        _mirrorStart[line] = wireStartIndex;
                        _gridTotal[line] = wireStartIndex;
                    }
                    ring = next;
                    _mirrorY[line] = ring;
                    _mirrorTileDirty[line] = null; // slots were re-seated
                }

                // Update only this line's physical clock domain. Sibling
                // channels share the same axis object; independent timers do not.
                Enf.OcsFFT.Core.Signals.SharedTimeAxis axis = _lineTimeAxes[line];
                if (!_lineClockFollower[line])
                {
                    if (!axis.IsSeeded) axis.Seed(wireStartIndex, dx);
                    else if (wireStartIndex >= axis.FirstIndex) axis.Break(wireStartIndex, dx);
                }

                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                if (!_gridUniform[line] || _gridTotal[line] == 0 || epochs.Count == 0)
                {
                    _mirrorHead[line] = 0;
                    _mirrorStart[line] = wireStartIndex;
                    _gridTotal[line] = wireStartIndex;
                    epochs.Clear();
                    epochs.Add(new MirrorEpoch { Start = wireStartIndex, X0 = chunkX0, Dx = dx, GroupCentre = groupCentreSeconds });
                }
                else
                {
                    MirrorEpoch last = epochs[epochs.Count - 1];
                    long gap = wireStartIndex - _gridTotal[line];
                    // Time may move backwards at a rate/deskew change even
                    // when the ADC index has moved FORWARDS. Only an actual
                    // wire-index overlap is a duplicate. Otherwise the old
                    // time comparison silently dropped good chunks until
                    // their new wall-time caught the previous rate's X.
                    if (gap < 0)
                    {
                        Interlocked.Increment(ref _backwardChunkDrops);
                        return;
                    }
                    double expectedX0 = last.X0 + (_gridTotal[line] - last.Start) * last.Dx;
                    double skewChange = tSkewSeconds - _lineSkewSeconds[line];
                    // One run's sample index has no single seconds/index
                    // conversion after a rate change. Integrate the old
                    // epoch, then advance a missing gap at the NEW rate;
                    // do not recompute the entire run as index/newRate.
                    //
                    // R753: I REPLACED THIS WITH 'chunkX0 = wireStartIndex*dx
                    // + tSkew' ON THE THEORY THAT IT WAS THE RACE'S ROOT, AND
                    // THE THEORY WAS WRONG. I wrote a self-test for it, ran
                    // the arithmetic, and the test failed against BOTH laws:
                    // an accumulator fed exactly the same increments as the
                    // wire index cannot differ from that index, and the
                    // reported log agrees (at t=93 the tap differs by 5,154
                    // samples and the mirror's own dx says the glass differs
                    // by 5,154 -- zero error). The line was never drifting.
                    // Reverted rather than shipped with a green check beside
                    // an inert change. The real defect was upstream, in
                    // EmitWireIndex (planar stream ledger).
                    chunkX0 = expectedX0 + gap * dx + skewChange;
                    if (gap > 0 || Math.Abs(dx - last.Dx) > dx * 1e-6 || skewChange != 0.0
                        || groupCentreSeconds != last.GroupCentre)
                    {
                        if (gap > 0)
                        {
                            // Fill short or clamp long gaps into NaN breaks
                            if (gap < ring.Length)
                            {
                                AppendToRingLocked(line, ring, double.NaN, (int)gap);
                            }
                            else
                            {
                                _mirrorHead[line] = 0;
                                _mirrorStart[line] = wireStartIndex;
                                _gridTotal[line] = wireStartIndex;
                                epochs.Clear();
                            }
                        }
                        epochs.Add(new MirrorEpoch { Start = wireStartIndex, X0 = chunkX0, Dx = dx, GroupCentre = groupCentreSeconds });
                        if (epochs.Count > 256) epochs.RemoveAt(0);
                    }
                }

                // Append samples into ring
                int ringLen = ring.Length;
                int offset = 0;
                if (n >= ringLen)
                {
                    offset = n - ringLen;
                    Array.Copy(samples, offset, ring, 0, ringLen);
                    MarkMirrorTilesDirtyLocked(line, 0, ringLen, ringLen);
                    _mirrorHead[line] = 0;
                    _mirrorStart[line] = wireStartIndex + offset;
                    _gridTotal[line] = wireStartIndex + n;
                }
                else
                {
                    long held = _gridTotal[line] - _mirrorStart[line];
                    long overflow = held + n - ringLen;
                    if (overflow > 0)
                    {
                        _mirrorHead[line] = (_mirrorHead[line] + overflow) % ringLen;
                        _mirrorStart[line] += overflow;
                    }
                    int tail = (int)((_mirrorHead[line] + (_gridTotal[line] - _mirrorStart[line])) % ringLen);
                    int firstPart = Math.Min(n, ringLen - tail);
                    Array.Copy(samples, 0, ring, tail, firstPart);
                    MarkMirrorTilesDirtyLocked(line, tail, firstPart, ringLen);
                    if (firstPart < n)
                    {
                        Array.Copy(samples, firstPart, ring, 0, n - firstPart);
                        MarkMirrorTilesDirtyLocked(line, 0, n - firstPart, ringLen);
                    }
                    _gridTotal[line] += n;
                }

                // Prune epochs wholly older than _mirrorStart
                while (epochs.Count > 1 && epochs[1].Start <= _mirrorStart[line])
                {
                    epochs.RemoveAt(0);
                }

                _gridFifoCap[line] = cap;
                _gridDx[line] = dx;
                _gridUniform[line] = true;
                _gridLinear[line] = false;
                _lineSkewSeconds[line] = tSkewSeconds;
                _lineGroupCentreSeconds[line] = groupCentreSeconds;
                _streamPosition[line] = wireStartIndex + n;
            }
        }

        private void AppendToRingLocked(int line, double[] ring, double fillVal, int count)
        {
            int ringLen = ring.Length;
            long held = _gridTotal[line] - _mirrorStart[line];
            long overflow = held + count - ringLen;
            if (overflow > 0)
            {
                _mirrorHead[line] = (_mirrorHead[line] + overflow) % ringLen;
                _mirrorStart[line] += overflow;
            }
            int tail = (int)((_mirrorHead[line] + (_gridTotal[line] - _mirrorStart[line])) % ringLen);
            for (int i = 0; i < count; i++)
            {
                ring[(tail + i) % ringLen] = fillVal;
            }
            MarkMirrorTilesDirtyLocked(line, tail, Math.Min(count, ringLen - tail), ringLen);
            if (count > ringLen - tail)
                MarkMirrorTilesDirtyLocked(line, 0, count - (ringLen - tail), ringLen);
            _gridTotal[line] += count;
        }

        // All three helpers run under the mirror's gate. Slot-aligned tiles
        // are reusable across epochs and frames; a partially covered tile
        // is scanned directly, so no sample is silently skipped.
        private void MarkMirrorTilesDirtyLocked(int line, int startSlot, int count, int ringLen)
        {
            bool[] dirty = _mirrorTileDirty[line];
            if (dirty == null || count <= 0 || dirty.Length != (ringLen + MirrorTileSize - 1) / MirrorTileSize) return;
            for (int t = startSlot / MirrorTileSize;
                 t <= (startSlot + count - 1) / MirrorTileSize; t++) dirty[t] = true;
        }

        private void ReadMirrorTileLocked(int line, double[] ring, int tile,
            out bool has, out double min, out double max)
        {
            int tiles = (ring.Length + MirrorTileSize - 1) / MirrorTileSize;
            if (_mirrorTileDirty[line] == null || _mirrorTileDirty[line].Length != tiles)
            {
                _mirrorTileMin[line] = new double[tiles];
                _mirrorTileMax[line] = new double[tiles];
                _mirrorTileHas[line] = new bool[tiles];
                _mirrorTileGap[line] = new bool[tiles];
                _mirrorTileDirty[line] = new bool[tiles];
                for (int i = 0; i < tiles; i++) _mirrorTileDirty[line][i] = true;
            }
            if (_mirrorTileDirty[line][tile])
            {
                int begin = tile * MirrorTileSize;
                double low = double.PositiveInfinity, high = double.NegativeInfinity;
                bool gap = false;
                for (int i = begin; i < begin + MirrorTileSize; i++)
                {
                    double value = ring[i];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        gap = true;
                        continue;
                    }
                    if (value < low) low = value;
                    if (value > high) high = value;
                }
                _mirrorTileMin[line][tile] = low;
                _mirrorTileMax[line][tile] = high;
                _mirrorTileHas[line][tile] = low <= high;
                _mirrorTileGap[line][tile] = gap;
                _mirrorTileDirty[line][tile] = false;
            }
            has = _mirrorTileHas[line][tile];
            min = _mirrorTileMin[line][tile];
            max = _mirrorTileMax[line][tile];
        }

        private static void AddMirrorBucket(int b, double left, double invSpan,
            double low, double high, double[] bx, double[] bmin, double[] bmax,
            bool[] bhas, ref int filled)
        {
            if (low > high) return;
            if (!bhas[b])
            {
                bhas[b] = true;
                bx[b] = left + (b + 0.5) / invSpan;
                bmin[b] = low;
                bmax[b] = high;
                filled++;
            }
            else
            {
                if (low < bmin[b]) bmin[b] = low;
                if (high > bmax[b]) bmax[b] = high;
            }
        }

        private void FoldMirrorRangeLocked(int line, double[] ring, long g0, long g1,
            MirrorEpoch ep, Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot,
            double lineSkewSeconds, double left, double invSpan, int bucketCount,
            double[] bx, double[] bmin, double[] bmax, bool[] bhas,
            bool[] bgap, ref int filled)
        {
            int axisSegmentHint = -1;
            long g = g0;
            if (g0 == ep.Start && HasGroupCentreTransitionLocked(line, ep.Start))
            {
                double seamX = MirrorXLocked(line, g0, axisSnapshot, lineSkewSeconds);
                int seamBucket = Math.Max(0, Math.Min(bucketCount - 1, (int)((seamX - left) * invSpan)));
                bgap[seamBucket] = true;
            }
            while (g <= g1)
            {
                int slot = (int)((_mirrorHead[line] + (g - _mirrorStart[line])) % ring.Length);
                int untilTileEnd = Math.Min(MirrorTileSize - slot % MirrorTileSize, ring.Length - slot);
                double x = MirrorXLocked(line, g, axisSnapshot, lineSkewSeconds, ref axisSegmentHint);
                int b = (int)((x - left) * invSpan);
                if (b < 0) b = 0;
                if (b >= bucketCount) b = bucketCount - 1;
                if (slot % MirrorTileSize == 0 && untilTileEnd == MirrorTileSize
                    && g1 - g >= MirrorTileSize - 1)
                {
                    double xLast = MirrorXLocked(line, g + MirrorTileSize - 1, axisSnapshot, lineSkewSeconds, ref axisSegmentHint);
                    int bLast = (int)((xLast - left) * invSpan);
                    if (bLast < 0) bLast = 0;
                    if (bLast >= bucketCount) bLast = bucketCount - 1;
                    if (bLast == b)
                    {
                        bool has; double low, high;
                        ReadMirrorTileLocked(line, ring, slot / MirrorTileSize,
                            out has, out low, out high);
                        if (_mirrorTileGap[line][slot / MirrorTileSize]) bgap[b] = true;
                        if (has) AddMirrorBucket(b, left, invSpan, low, high,
                            bx, bmin, bmax, bhas, ref filled);
                        g += MirrorTileSize;
                        continue;
                    }
                }
                int n = (int)Math.Min(g1 - g + 1, (long)untilTileEnd);
                for (int j = 0; j < n; j++)
                {
                    double y = ring[slot + j];
                    double px = MirrorXLocked(line, g + j, axisSnapshot, lineSkewSeconds, ref axisSegmentHint);
                    int bin = (int)((px - left) * invSpan);
                    if (bin < 0) bin = 0;
                    if (bin >= bucketCount) bin = bucketCount - 1;
                    if (double.IsNaN(y) || double.IsInfinity(y))
                    {
                        bgap[bin] = true;
                        continue;
                    }
                    AddMirrorBucket(bin, left, invSpan, y, y,
                        bx, bmin, bmax, bhas, ref filled);
                }
                g += n;
            }
        }

        public void BeginStreamRenderPass()
        {
            _passRequestedMask = 0;
            _passSharedMask = 0;
            _passMinAnchor = double.PositiveInfinity;
            _passMaxAnchor = double.NegativeInfinity;
            // Freeze all line heads and one immutable axis snapshot per clock
            // domain while all mirror writers are excluded. New samples belong
            // to the next pass, never half-way through this one.
            for (int i = 0; i < LineCount; i++) Monitor.Enter(_mirrorGates[i]);
            try
            {
                for (int i = 0; i < LineCount; i++)
                {
                    Enf.OcsFFT.Core.Signals.SharedTimeAxis axis = _lineTimeAxes[i];
                    Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot snapshot = null;
                    // LineCount is fixed and small; a bounded reference scan
                    // avoids allocating a Dictionary on every render frame.
                    for (int prior = 0; prior < i; prior++)
                    {
                        if (object.ReferenceEquals(_lineTimeAxes[prior], axis))
                        {
                            snapshot = _passAxisSnapshots[prior];
                            break;
                        }
                    }
                    if (snapshot == null) snapshot = axis.GetSnapshot();
                    _passAxisSnapshots[i] = snapshot;
                    _passGridTotal[i] = _gridTotal[i];
                    long fifo = _gridFifoCap[i] > 0 ? _gridFifoCap[i] : _gridTotal[i];
                    long first = Math.Max(_mirrorStart[i], _gridTotal[i] - fifo);
                    if (_mirrorEpochs[i].Count > 0) first = Math.Max(first, _mirrorEpochs[i][0].Start);
                    _passGridFirst[i] = first;
                    _passEpochCount[i] = _mirrorEpochs[i].Count;
                    _passLineSkewSeconds[i] = _lineSkewSeconds[i];
                    _passBaseSkewSeconds[i] = _lineSkewSeconds[i] - _lineGroupCentreSeconds[i];
                }
                _passActive = true;
            }
            finally
            {
                for (int i = LineCount - 1; i >= 0; i--) Monitor.Exit(_mirrorGates[i]);
            }
        }

        /// <summary>Take one snapshot of the latest valid edge in each clock
        /// domain. A requested line without a valid head is excluded from the
        /// drawable mask and is blanked during this pass, never privately shifted.</summary>
        public void BeginStreamRenderPass(int sharedAdcMask)
        {
            BeginStreamRenderPass();
            _passRequestedMask = sharedAdcMask;
            if (sharedAdcMask == 0) return;
            for (int i = 0; i < LineCount; i++) Monitor.Enter(_mirrorGates[i]);
            try
            {
                int visitedMask = 0;
                for (int i = 0; i < LineCount; i++)
                {
                    int bit = 1 << i;
                    if ((sharedAdcMask & bit) == 0 || (visitedMask & bit) != 0) continue;
                    Enf.OcsFFT.Core.Signals.SharedTimeAxis axis = _lineTimeAxes[i];
                    int validMask = 0;
                    double right = double.NegativeInfinity;
                    for (int j = i; j < LineCount; j++)
                    {
                        int jBit = 1 << j;
                        if ((sharedAdcMask & jBit) == 0 || !object.ReferenceEquals(_lineTimeAxes[j], axis)) continue;
                        visitedMask |= jBit;
                        long passTotal = _passGridTotal[j];
                        if (!_gridUniform[j] || passTotal < 2 || passTotal - 1 < _mirrorStart[j]
                            || _mirrorEpochs[j] == null || _mirrorEpochs[j].Count == 0) continue;
                        double x = MirrorXLocked(j, passTotal - 1, _passAxisSnapshots[j], _passBaseSkewSeconds[j]);
                        if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                        if (x > right) right = x;
                        validMask |= jBit;
                    }
                    if (validMask == 0 || double.IsInfinity(right)) continue;
                    for (int j = 0; j < LineCount; j++)
                    {
                        int jBit = 1 << j;
                        if ((validMask & jBit) == 0) continue;
                        _passSharedRight[j] = right;
                        _passSharedMask |= jBit;
                    }
                }
            }
            finally
            {
                for (int i = LineCount - 1; i >= 0; i--) Monitor.Exit(_mirrorGates[i]);
            }
        }

        private void RetireEmptyStreamLine(int line)
        {
            ClearDirectPlanarState(line);
            LineRenderState lr = _renderLines[line];
            lr.Kind = LineKind.None;
            lr.BucketCount = 0;
            lr.BucketDirectPlanar = false;
            lr.ParamX = null;
            lr.ParamY = null;
            lr.ParamCount = -1;
            lr.StaticY = null;
            lr.StaticOverview = null;
            _lastDrawnCoverage[line] = 0.0;
            _lastDrawnLatestX[line] = double.NaN;
            _lastDrawnSpanSec[line] = 0.0;
            InvalidateTraces();
        }

        /// <summary>Return a frozen shared-grid mirror anchor. A lagging
        /// channel may have an earlier end; its missing tail will be blanked
        /// when the frame is copied. Independent axes are never combined.</summary>
        public bool TryGetDirectPlanarPass(int mask, out long endExclusive, out double lastTime, out double previousTime)
        {
            endExclusive = 0; lastTime = previousTime = double.NaN;
            if (!_passActive || mask == 0 || (mask & ~_passSharedMask) != 0) return false;
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot commonAxis = null;
            double commonRight = double.NaN;
            for (int line = 0; line < LineCount; line++)
            {
                if ((mask & (1 << line)) == 0) continue;
                var axis = _passAxisSnapshots[line];
                long end = _passGridTotal[line];
                // Mirror epochs can also contain locally created gaps (e.g.
                // a hidden/paused feed) that do not exist in the wire ledger.
                // Until both ledgers can be compared, use the mirror instead
                // of rendering planar samples over such a hole.
                if (axis == null || axis.Count != 1 || _passEpochCount[line] != 1
                    || end < 2 || _passGridFirst[line] >= end || _passLineSkewSeconds[line] != 0.0) return false;
                double right = _passSharedRight[line];
                if (double.IsNaN(right) || double.IsInfinity(right)) return false;
                if (commonAxis == null) { commonAxis = axis; commonRight = right; }
                else if (!object.ReferenceEquals(commonAxis, axis) || commonRight != right) return false;
                if (end > endExclusive) endExclusive = end;
            }
            if (commonAxis == null) return false;
            lastTime = commonAxis.SecondsAt(endExclusive - 1);
            previousTime = commonAxis.SecondsAt(endExclusive - 2);
            return lastTime == commonRight && previousTime < lastTime;
        }

        /// <summary>Copy an already validated synchronized planar frame into
        /// chart-owned reusable arrays. Caller validates channel mapping,
        /// conditioning and clock parity before calling; the builder's arrays
        /// may be reused immediately after return. UI thread only.</summary>
        public bool TryApplyDirectPlanarFrame(Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder frame,
            int[] scopeLinesByPlane, double[] voltsPerDivision, double[] verticalPosition,
            int visibleMask, double left, double right)
        {
            if (!_passActive || frame == null || scopeLinesByPlane == null || voltsPerDivision == null
                || verticalPosition == null || voltsPerDivision.Length != scopeLinesByPlane.Length
                || verticalPosition.Length != scopeLinesByPlane.Length || frame.Count < 1
                || !(right > left) || double.IsNaN(left) || double.IsInfinity(left)
                || double.IsNaN(right) || double.IsInfinity(right)
                || (visibleMask & ~_passSharedMask) != 0 || visibleMask == 0) return false;
            bool points = frame.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
            bool envelope = frame.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Envelope;
            if ((!points && !envelope) || (points && frame.HasPerChannelPoints)) return false;
            int covered = 0;
            for (int p = 0; p < scopeLinesByPlane.Length; p++)
            {
                int line = scopeLinesByPlane[p];
                if (line < 0 || line >= LineCount || p >= frame.Values.Length) return false;
                int bit = 1 << line;
                if ((visibleMask & bit) == 0) continue;
                if ((covered & bit) != 0) return false;
                double vdiv = voltsPerDivision[p], position = verticalPosition[p];
                if (!(vdiv > 0) || double.IsInfinity(vdiv) || double.IsNaN(position) || double.IsInfinity(position)) return false;
                // Validate every populated value before mutating any line: a
                // failed conversion must leave the whole pass to mirror fallback.
                for (int i = 0; i < frame.Count; i++)
                {
                    double low = points ? frame.Values[p][i] : frame.BucketMin[p][i];
                    if (points && double.IsNaN(low)) continue; // gap
                    if (!points && !frame.BucketHas[p][i]) continue;
                    double high = points ? low : frame.BucketMax[p][i];
                    low = (low - position) / vdiv; high = (high - position) / vdiv;
                    if (double.IsNaN(low) || double.IsInfinity(low) || double.IsNaN(high) || double.IsInfinity(high)) return false;
                }
                covered |= bit;
            }
            if (covered != visibleMask) return false;
            for (int p = 0; p < scopeLinesByPlane.Length; p++)
            {
                int line = scopeLinesByPlane[p];
                if ((visibleMask & (1 << line)) == 0) continue;
                var lr = _renderLines[line];
                if (lr.BucketX == null || lr.BucketX.Length < frame.Count)
                {
                    lr.BucketX = new double[frame.Count]; lr.BucketMin = new double[frame.Count];
                    lr.BucketMax = new double[frame.Count]; lr.BucketHas = new bool[frame.Count];
                    lr.BucketGap = new bool[frame.Count];
                }
                int filled = 0;
                double vdiv = voltsPerDivision[p], position = verticalPosition[p];
                for (int i = 0; i < frame.Count; i++)
                {
                    if (points)
                    {
                        double y = (frame.Values[p][i] - position) / vdiv;
                        lr.BucketX[i] = frame.Times[i]; lr.BucketMin[i] = lr.BucketMax[i] = y;
                        long g = frame.FirstIndex + i;
                        lr.BucketHas[i] = g >= _passGridFirst[line] && g < _passGridTotal[line]
                            && !double.IsNaN(y) && !double.IsInfinity(y);
                        lr.BucketGap[i] = !lr.BucketHas[i];
                    }
                    else
                    {
                        lr.BucketX[i] = frame.BucketX[p][i]; lr.BucketMin[i] = (frame.BucketMin[p][i] - position) / vdiv;
                        lr.BucketMax[i] = (frame.BucketMax[p][i] - position) / vdiv;
                        double step = (right - left) / frame.Count;
                        double t0 = left + i * step;
                        long first, after;
                        bool withinMirror = _passAxisSnapshots[line].TryGetIndexAtOrAfterSeconds(t0, out first)
                            && _passAxisSnapshots[line].TryGetIndexAtOrAfterSeconds(t0 + step, out after)
                            && first >= _passGridFirst[line] && after <= _passGridTotal[line];
                        // A bucket straddling a mirror boundary is suppressed;
                        // its planar extrema may include values absent there.
                        lr.BucketHas[i] = withinMirror && frame.BucketHas[p][i];
                        lr.BucketGap[i] = !withinMirror || frame.BucketGap[p][i];
                    }
                    if (lr.BucketHas[i]) filled++;
                }
                _lineSincFactor[line] = 1;
                lr.BucketCount = frame.Count; lr.BucketLeftX = left; lr.BucketRightX = right;
                lr.Kind = LineKind.RollingEnvelope; lr.BucketDirectPlanar = true;
                lr.DirectPlanarPoints = points;
                lr.StaticY = null; lr.StaticOverview = null;
                _lastDrawnLatestX[line] = _passSharedRight[line]; _lastDrawnSpanSec[line] = right - left;
                _lastDrawnCoverage[line] = (double)filled / frame.Count;
                Interlocked.Increment(ref _appendCount);
            }
            if (right < _passMinAnchor) _passMinAnchor = right;
            if (right > _passMaxAnchor) _passMaxAnchor = right;
            InvalidateTraces();
            return true;
        }

        /// <summary>M5 standalone direct planar frame install: paints directly
        /// from <paramref name="frame"/> and updates live edge/oldest bounds
        /// without reading or requiring the legacy compatibility mirror.</summary>
        public bool TryApplyDirectPlanarStandaloneFrame(
            Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder frame,
            int[] scopeLinesByPlane,
            double[] voltsPerDivision,
            double[] verticalPosition,
            int visibleMask,
            double left,
            double right,
            double directLatestX,
            double directOldestX,
            double directRetainedSpanSec,
            Enf.OcsFFT.Core.Acquisition.ScopeDataTrace trace = null)
        {
            if (frame == null || scopeLinesByPlane == null || voltsPerDivision == null
                || verticalPosition == null || voltsPerDivision.Length != scopeLinesByPlane.Length
                || verticalPosition.Length != scopeLinesByPlane.Length || frame.Count < 1
                || visibleMask == 0 || !(right > left) || double.IsNaN(left) || double.IsInfinity(left)
                || double.IsNaN(right) || double.IsInfinity(right)
                || double.IsNaN(directLatestX) || double.IsInfinity(directLatestX)
                || double.IsNaN(directOldestX) || double.IsInfinity(directOldestX)
                || !(directRetainedSpanSec > 0.0) || double.IsInfinity(directRetainedSpanSec))
                return false;
            bool points = frame.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
            bool envelope = frame.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Envelope;
            if (!points && !envelope) return false;
            bool perChPoints = points && frame.HasPerChannelPoints;
            if (perChPoints && (frame.ChannelPointCounts == null || frame.ChannelPointTimes == null)) return false;
            int covered = 0;
            for (int p = 0; p < scopeLinesByPlane.Length; p++)
            {
                int line = scopeLinesByPlane[p];
                if (line < 0 || line >= LineCount || p >= frame.Values.Length) return false;
                int bit = 1 << line;
                if ((visibleMask & bit) == 0) continue;
                if ((covered & bit) != 0) return false;
                double vdiv = voltsPerDivision[p], position = verticalPosition[p];
                if (!(vdiv > 0.0) || double.IsInfinity(vdiv) || double.IsNaN(position) || double.IsInfinity(position)) return false;
                if (perChPoints && (p >= frame.ChannelPointCounts.Length || p >= frame.ChannelPointTimes.Length
                    || frame.ChannelPointTimes[p] == null)) return false;
                int pCount = perChPoints ? frame.ChannelPointCounts[p] : frame.Count;
                if (pCount < 0) return false;
                double lineSkewCheck = (points && !perChPoints && frame.LineSkews != null && p < frame.LineSkews.Length)
                    ? frame.LineSkews[p] : 0.0;
                if (double.IsNaN(lineSkewCheck) || double.IsInfinity(lineSkewCheck)) return false;
                for (int i = 0; i < pCount; i++)
                {
                    double low = points ? frame.Values[p][i] : frame.BucketMin[p][i];
                    if (points && (double.IsNaN(low) || double.IsInfinity(low))) continue;
                    if (!points && !frame.BucketHas[p][i]) continue;
                    double high = points ? low : frame.BucketMax[p][i];
                    low = (low - position) / vdiv;
                    high = (high - position) / vdiv;
                    if (double.IsNaN(low) || double.IsInfinity(low) || double.IsNaN(high) || double.IsInfinity(high)) return false;
                }
                covered |= bit;
            }
            if (covered != visibleMask) return false;
            for (int p = 0; p < scopeLinesByPlane.Length; p++)
            {
                int line = scopeLinesByPlane[p];
                int bit = 1 << line;
                if ((visibleMask & bit) == 0)
                {
                    ClearDirectPlanarState(line);
                    continue;
                }
                int pCount = perChPoints ? frame.ChannelPointCounts[p] : frame.Count;
                var lr = _renderLines[line];
                if (pCount > 0 && (lr.BucketX == null || lr.BucketX.Length < pCount))
                {
                    int alloc = Math.Max(pCount, 2048);
                    lr.BucketX = new double[alloc]; lr.BucketMin = new double[alloc];
                    lr.BucketMax = new double[alloc]; lr.BucketHas = new bool[alloc];
                    lr.BucketGap = new bool[alloc];
                }
                int filled = 0;
                double vdiv = voltsPerDivision[p], position = verticalPosition[p];
                double lineSkew = (points && !perChPoints && frame.LineSkews != null && p < frame.LineSkews.Length)
                    ? frame.LineSkews[p] : 0.0;
                for (int i = 0; i < pCount; i++)
                {
                    if (points)
                    {
                        double rawY = frame.Values[p][i];
                        bool valid = !double.IsNaN(rawY) && !double.IsInfinity(rawY);
                        double y = valid ? (rawY - position) / vdiv : 0.0;
                        valid = valid && !double.IsNaN(y) && !double.IsInfinity(y);
                        lr.BucketX[i] = perChPoints ? frame.ChannelPointTimes[p][i] : frame.Times[i] + lineSkew;
                        lr.BucketMin[i] = lr.BucketMax[i] = y;
                        lr.BucketHas[i] = valid;
                        lr.BucketGap[i] = !valid;
                    }
                    else
                    {
                        lr.BucketX[i] = frame.BucketX[p][i];
                        bool has = frame.BucketHas[p][i];
                        if (has)
                        {
                            lr.BucketMin[i] = (frame.BucketMin[p][i] - position) / vdiv;
                            lr.BucketMax[i] = (frame.BucketMax[p][i] - position) / vdiv;
                        }
                        else
                        {
                            lr.BucketMin[i] = lr.BucketMax[i] = 0.0;
                        }
                        lr.BucketHas[i] = has;
                        lr.BucketGap[i] = frame.BucketGap[p][i];
                    }
                    if (lr.BucketHas[i]) filled++;
                }
                _lineSincFactor[line] = 1;
                lr.BucketCount = pCount;
                lr.BucketLeftX = left;
                lr.BucketRightX = right;
                lr.Kind = LineKind.RollingEnvelope;
                lr.BucketDirectPlanar = true;
                lr.DirectPlanarPoints = points;
                lr.StaticY = null;
                lr.StaticOverview = null;
                _lastDrawnLatestX[line] = directLatestX;
                _lastDrawnSpanSec[line] = right - left;
                _lastDrawnCoverage[line] = pCount > 0 ? (double)filled / pCount : 0.0;
                _directLiveEdgeX[line] = directLatestX;
                _directOldestX[line] = directOldestX;
                _directRetainedSpanSec[line] = directRetainedSpanSec;
                _directPlanarActiveMask |= bit;
                Interlocked.Increment(ref _appendCount);
            }
            _passSharedMask = visibleMask;
            _passMinAnchor = right;
            _passMaxAnchor = right;
            _lastPassSharedMask = visibleMask;
            _lastPassAnchorSpreadSeconds = 0.0;
            _streamPassEverRan = true;
            InvalidateTraces();
            SetScopeDataTrace(trace);
            if (trace != null && trace.ProbeDue(1))
                ProbeDirectPlanarFrame(trace, frame, scopeLinesByPlane, voltsPerDivision, verticalPosition, visibleMask, left, right);
            return true;
        }

        // Read back the chart's own copied geometry, not an assumed transform.
        // These records say data was installed, not that WPF presented pixels.
        private void ProbeDirectPlanarFrame(Enf.OcsFFT.Core.Acquisition.ScopeDataTrace trace,
            Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder frame, int[] lines,
            double[] vdiv, double[] position, int visibleMask, double left, double right)
        {
            try
            {
                trace.ProbeContext(1, frame.FirstIndex, frame.Count);
                bool points = frame.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
                for (int p = 0; p < lines.Length; p++)
                {
                    int ch = lines[p];
                    if ((visibleMask & (1 << ch)) == 0) continue;
                    var lr = _renderLines[ch];
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayRoute, ch, 0, (int)frame.LastBuildRoute);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayMode, ch, 0, (int)frame.Mode);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayCount, ch, 0, lr.BucketCount);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayVdiv, ch, 0, vdiv[p]);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayPosition, ch, 0, position[p]);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayLeft, ch, 0, left);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayRight, ch, 0, right);
                    int last = lr.BucketCount - 1;
                    for (int k = 0; k < 3 && last >= 0; k++)
                    {
                        int n = k == 0 ? 0 : k == 1 ? last / 2 : last;
                        if (k == 1 && n == 0 || k == 2 && n == last / 2) continue;
                        double time = points ? (frame.HasPerChannelPoints ? frame.ChannelPointTimes[p][n] : frame.Times[n] + frame.LineSkews[p]) : frame.BucketX[p][n];
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayTime, ch, n, time);
                        if (points)
                            trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayPoint, ch, n, frame.Values[p][n]);
                        else
                        {
                            trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayBucketMin, ch, n, frame.BucketMin[p][n]);
                            trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayBucketMax, ch, n, frame.BucketMax[p][n]);
                            trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayBucketFlags, ch, n,
                                (frame.BucketHas[p][n] ? 1 : 0) | (frame.BucketGap[p][n] ? 2 : 0));
                        }
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartTime, ch, n, lr.BucketX[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartMin, ch, n, lr.BucketMin[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartMax, ch, n, lr.BucketMax[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartFlags, ch, n,
                            (lr.BucketHas[n] ? 1 : 0) | (lr.BucketGap[n] ? 2 : 0));
                    }
                }
            }
            catch (Exception) { trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ProbeError, 0, 1, 0); }
        }

        /// <summary>M5 standalone direct overview install: copies folded
        /// overview buckets into per-line preallocated OverviewSummary without
        /// mirror access or steady-state heap allocations.</summary>
        public bool TryApplyDirectPlanarStandaloneOverview(
            Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder frame,
            int[] scopeLinesByPlane,
            double[] voltsPerDivision,
            double[] verticalPosition,
            int visibleMask)
        {
            if (frame == null || scopeLinesByPlane == null || voltsPerDivision == null
                || verticalPosition == null || voltsPerDivision.Length != scopeLinesByPlane.Length
                || verticalPosition.Length != scopeLinesByPlane.Length || visibleMask == 0)
                return false;
            int ovCount = frame.OverviewBucketCount;
            double ovMin = frame.OverviewMinSeconds, ovMax = frame.OverviewMaxSeconds;
            if (ovCount <= 0 || ovCount > Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.MaxOverviewBuckets
                || double.IsNaN(ovMin) || double.IsInfinity(ovMin)
                || double.IsNaN(ovMax) || double.IsInfinity(ovMax) || !(ovMax > ovMin))
                return false;
            for (int p = 0; p < scopeLinesByPlane.Length; p++)
            {
                int line = scopeLinesByPlane[p];
                if (line < 0 || line >= LineCount || p >= frame.OverviewX.Length) continue;
                int bit = 1 << line;
                if ((visibleMask & bit) == 0)
                {
                    _renderLines[line].DirectOverviewCount = 0;
                    continue;
                }
                double vdiv = voltsPerDivision[p], position = verticalPosition[p];
                if (!(vdiv > 0.0) || double.IsInfinity(vdiv) || double.IsNaN(position) || double.IsInfinity(position))
                    return false;
                var lr = _renderLines[line];
                if (lr.DirectOverview == null)
                {
                    int cap = Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.MaxOverviewBuckets;
                    lr.DirectOverview = new OverviewSummary
                    {
                        Index = new double[cap],
                        Min = new double[cap],
                        Max = new double[cap],
                        Has = new bool[cap],
                        Gap = new bool[cap],
                        GapCutsPath = false,
                        EmptyKeepsPath = false
                    };
                }
                var ov = lr.DirectOverview;
                double[] srcX = frame.OverviewX[p];
                double[] srcMin = frame.OverviewMin[p];
                double[] srcMax = frame.OverviewMax[p];
                bool[] srcHas = frame.OverviewHas[p];
                bool[] srcGap = frame.OverviewGap[p];
                for (int b = 0; b < ovCount; b++)
                {
                    ov.Index[b] = srcX[b];
                    ov.Gap[b] = srcGap[b];
                    if (srcHas[b] && !srcGap[b])
                    {
                        double minV = (srcMin[b] - position) / vdiv;
                        double maxV = (srcMax[b] - position) / vdiv;
                        if (double.IsNaN(minV) || double.IsInfinity(minV) || double.IsNaN(maxV) || double.IsInfinity(maxV))
                        {
                            ov.Has[b] = false;
                            ov.Min[b] = ov.Max[b] = 0.0;
                        }
                        else
                        {
                            ov.Min[b] = minV;
                            ov.Max[b] = maxV;
                            ov.Has[b] = true;
                        }
                    }
                    else
                    {
                        ov.Has[b] = false;
                        ov.Min[b] = ov.Max[b] = 0.0;
                    }
                }
                ov.Count = ovCount;
                lr.DirectOverviewCount = ovCount;
            }
            return true;
        }

        public bool TryApplyDirectPlanarAuxPointsOrBuckets(
            int line,
            Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode mode,
            int count,
            double[] x,
            double[] yPoints,
            double[] minVals,
            double[] maxVals,
            bool[] hasArr,
            bool[] gapArr,
            double voltsPerDivision,
            double verticalPosition,
            double left,
            double right,
            double directLatestX,
            double directOldestX,
            double directRetainedSpanSec)
        {
            if (line < 0 || line >= LineCount || count < 1 || x == null || x.Length < count
                || !(voltsPerDivision > 0.0) || double.IsInfinity(voltsPerDivision)
                || double.IsNaN(verticalPosition) || double.IsInfinity(verticalPosition)
                || double.IsNaN(left) || double.IsInfinity(left)
                || double.IsNaN(right) || double.IsInfinity(right) || !(right > left)
                || double.IsNaN(directLatestX) || double.IsInfinity(directLatestX)
                || double.IsNaN(directOldestX) || double.IsInfinity(directOldestX)
                || !(directRetainedSpanSec > 0.0) || double.IsInfinity(directRetainedSpanSec))
                return false;
            bool points = mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
            bool envelope = mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Envelope;
            if (!points && !envelope) return false;
            if (points && (yPoints == null || yPoints.Length < count)) return false;
            if (envelope && (minVals == null || minVals.Length < count
                || maxVals == null || maxVals.Length < count
                || hasArr == null || hasArr.Length < count
                || gapArr == null || gapArr.Length < count))
                return false;

            var lr = _renderLines[line];
            if (lr.BucketX == null || lr.BucketX.Length < count)
            {
                int alloc = Math.Max(count, 2048);
                lr.BucketX = new double[alloc];
                lr.BucketMin = new double[alloc];
                lr.BucketMax = new double[alloc];
                lr.BucketHas = new bool[alloc];
                lr.BucketGap = new bool[alloc];
            }
            int filled = 0;
            for (int i = 0; i < count; i++)
            {
                lr.BucketX[i] = x[i];
                if (points)
                {
                    double rawY = yPoints[i];
                    bool valid = !double.IsNaN(rawY) && !double.IsInfinity(rawY);
                    double y = valid ? (rawY - verticalPosition) / voltsPerDivision : 0.0;
                    valid = valid && !double.IsNaN(y) && !double.IsInfinity(y);
                    lr.BucketMin[i] = lr.BucketMax[i] = y;
                    lr.BucketHas[i] = valid;
                    lr.BucketGap[i] = !valid;
                }
                else
                {
                    bool has = hasArr[i] && !gapArr[i];
                    if (has)
                    {
                        double mn = (minVals[i] - verticalPosition) / voltsPerDivision;
                        double mx = (maxVals[i] - verticalPosition) / voltsPerDivision;
                        if (double.IsNaN(mn) || double.IsInfinity(mn) || double.IsNaN(mx) || double.IsInfinity(mx))
                        {
                            lr.BucketHas[i] = false;
                            lr.BucketGap[i] = true;
                            lr.BucketMin[i] = lr.BucketMax[i] = 0.0;
                        }
                        else
                        {
                            lr.BucketMin[i] = mn;
                            lr.BucketMax[i] = mx;
                            lr.BucketHas[i] = true;
                            lr.BucketGap[i] = false;
                        }
                    }
                    else
                    {
                        lr.BucketHas[i] = false;
                        lr.BucketGap[i] = gapArr[i];
                        lr.BucketMin[i] = lr.BucketMax[i] = 0.0;
                    }
                }
                if (lr.BucketHas[i]) filled++;
            }
            _lineSincFactor[line] = 1;
            lr.BucketCount = count;
            lr.BucketLeftX = left;
            lr.BucketRightX = right;
            lr.Kind = LineKind.RollingEnvelope;
            lr.BucketDirectPlanar = true;
            lr.DirectPlanarPoints = points;
            lr.StaticY = null;
            lr.StaticOverview = null;
            _lastDrawnLatestX[line] = directLatestX;
            _lastDrawnSpanSec[line] = right - left;
            _lastDrawnCoverage[line] = count > 0 ? (double)filled / count : 0.0;
            _directLiveEdgeX[line] = directLatestX;
            _directOldestX[line] = directOldestX;
            _directRetainedSpanSec[line] = directRetainedSpanSec;
            _directPlanarActiveMask |= (1 << line);
            Interlocked.Increment(ref _appendCount);
            InvalidateTraces();
            return true;
        }

        public void RenderStreamWindow(int line, double windowSeconds, double endOffsetSeconds, int budget, int sincFactor)
        {
            Interlocked.Increment(ref _appendCount);
            CheckLine(line);
            ClearDirectPlanarState(line);
            _lineSincFactor[line] = Math.Max(1, Math.Min(8, sincFactor));
            if (windowSeconds <= 0) return;
            int lineBit = 1 << line;
            if ((_passRequestedMask & lineBit) != 0 && (_passSharedMask & lineBit) == 0)
            {
                RetireEmptyStreamLine(line);
                return;
            }

            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _passActive
                ? _passAxisSnapshots[line] : _lineTimeAxes[line].GetSnapshot();
            double lineSkewSeconds = _passActive ? _passBaseSkewSeconds[line]
                : _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
            int maxBuckets = Math.Max(64, Math.Min(budget > 0 ? budget / 2 : 1600, 2048));
            var lr = _renderLines[line];
            if (lr.BucketX == null || lr.BucketX.Length < maxBuckets)
            {
                lr.BucketX = new double[maxBuckets];
                lr.BucketMin = new double[maxBuckets];
                lr.BucketMax = new double[maxBuckets];
                lr.BucketHas = new bool[maxBuckets];
                lr.BucketGap = new bool[maxBuckets];
            }

            double latestX = 0.0;
            // R760: the window edge this line ACTUALLY painted (the shared
            // anchor when the lock engaged, its own head otherwise). Hoisted
            // out of the mirror-lock block so the pass-spread meter below can
            // record what was drawn instead of the per-line head the renderer
            // discarded.
            double drawnRightEdge = 0.0;
            double bucketLeftX = 0.0, bucketRightX = 0.0;
            int outCount = 0;
            int filledBuckets = 0;
            bool continuousPoints = false;

            lock (_mirrorGates[line])
            {
                long total = _passActive ? _passGridTotal[line] : _gridTotal[line];
                if (!_gridUniform[line] || total < 2 || total - 1 < _mirrorStart[line]) { RetireEmptyStreamLine(line); return; }
                double[] ring = _mirrorY[line];
                if (ring == null || ring.Length < 2) { RetireEmptyStreamLine(line); return; }
                int ringLen = ring.Length;
                List<MirrorEpoch> eps = _mirrorEpochs[line];
                int epCount = eps.Count;
                if (epCount == 0) { RetireEmptyStreamLine(line); return; }
                latestX = MirrorXLocked(line, total - 1, axisSnapshot, lineSkewSeconds);
                if (double.IsNaN(latestX) || double.IsInfinity(latestX)) { RetireEmptyStreamLine(line); return; }
                double passRight = (_passSharedMask & (1 << line)) != 0 ? _passSharedRight[line] : latestX;
                double rightEdge = passRight - endOffsetSeconds;
                drawnRightEdge = rightEdge;   // R760: hoisted out of the lock
                double leftEdge = rightEdge - windowSeconds;
                if (rightEdge <= leftEdge) { RetireEmptyStreamLine(line); return; }
                bucketLeftX = leftEdge;
                bucketRightX = rightEdge;

                long fifo = _gridFifoCap[line] > 0 ? _gridFifoCap[line] : total;
                long minStart = Math.Max(_mirrorStart[line], total - fifo);

                // Count total samples in [leftEdge, rightEdge] across active epochs
                long totalWindowSamples = 0;
                for (int ei = 0; ei < epCount; ei++)
                {
                    MirrorEpoch ep = eps[ei];
                    if (ep.Dx <= 0) continue;
                    long epStart = Math.Max(ep.Start, minStart);
                    long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                    if (epEnd < epStart) continue;

                    long g0, g1;
                    if (!TryGetMirrorIndexRangeLocked(line, ep, leftEdge, rightEdge, true, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                    if (g0 < epStart) g0 = epStart;
                    if (g1 > epEnd) g1 = epEnd;
                    if (g1 >= g0) totalWindowSamples += (g1 - g0 + 1L);
                }

                if (totalWindowSamples <= maxBuckets && totalWindowSamples >= 2)
                {
                    // Low Time/div or zoomed-in: emit exact point-to-point samples (never hides trace!)
                    continuousPoints = true;
                    outCount = 0;
                    for (int ei = 0; ei < epCount && outCount < maxBuckets; ei++)
                    {
                        MirrorEpoch ep = eps[ei];
                        if (ep.Dx <= 0) continue;
                        long epStart = Math.Max(ep.Start, minStart);
                        long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                        if (epEnd < epStart) continue;

                        long g0, g1;
                        if (!TryGetMirrorIndexRangeLocked(line, ep, leftEdge, rightEdge, true, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                        if (g0 < epStart) g0 = epStart;
                        if (g1 > epEnd) g1 = epEnd;
                        if (g1 < g0) continue;

                        for (long g = g0; g <= g1 && outCount < maxBuckets; g++)
                        {
                            int slot = (int)((_mirrorHead[line] + (g - _mirrorStart[line])) % ringLen);
                            double y = ring[slot];
                            double x = MirrorXLocked(line, g, axisSnapshot, lineSkewSeconds);
                            lr.BucketX[outCount] = x;
                            lr.BucketMin[outCount] = y;
                            lr.BucketMax[outCount] = y;
                            lr.BucketHas[outCount] = !double.IsNaN(y) && !double.IsInfinity(y)
                                && !(g == ep.Start && HasGroupCentreTransitionLocked(line, ep.Start));
                            // Reused bucket arrays may previously have described
                            // a partial gap; this bucket holds one finite point
                            // (or no point), so it has no internal gap.
                            lr.BucketGap[outCount] = false;
                            if (lr.BucketHas[outCount]) filledBuckets++;
                            outCount++;
                        }
                    }
                }
                else
                {
                    // Long windows: exact extrema from dirty-on-write ring
                    // tiles, never sparse picks that alias a periodic tone.
                    outCount = maxBuckets;
                    Array.Clear(lr.BucketHas, 0, maxBuckets);
                    Array.Clear(lr.BucketGap, 0, maxBuckets);
                    double invSpan = maxBuckets / windowSeconds;

                    for (int ei = 0; ei < epCount; ei++)
                    {
                        MirrorEpoch ep = eps[ei];
                        if (ep.Dx <= 0) continue;
                        long epStart = Math.Max(ep.Start, minStart);
                        long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                        if (epEnd < epStart) continue;

                        long g0, g1;
                        if (!TryGetMirrorIndexRangeLocked(line, ep, leftEdge, rightEdge, false, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                        if (g0 < epStart) g0 = epStart;
                        if (g1 > epEnd) g1 = epEnd;
                        if (g1 < g0) continue;

                        FoldMirrorRangeLocked(line, ring, g0, g1, ep, axisSnapshot, lineSkewSeconds,
                            leftEdge, invSpan, maxBuckets, lr.BucketX,
                            lr.BucketMin, lr.BucketMax, lr.BucketHas,
                            lr.BucketGap, ref filledBuckets);
                    }
                    // A single missing code can share a wide pixel with
                    // valid samples. Remove that pixel rather than draw a
                    // continuous min/max bridge over an unknown interval.
                    for (int b = 0; b < maxBuckets; b++)
                    {
                        if (!lr.BucketGap[b] || !lr.BucketHas[b]) continue;
                        lr.BucketHas[b] = false;
                        filledBuckets--;
                    }
                }
            }

            // R760: THE PASS-SPREAD METER MUST TRACK WHAT THE PASS DREW.
            //
            // It used to record `latestX`, the PER-LINE epoch-derived head
            // (line 1609). But when the shared lock is engaged the renderer
            // DISCARDS latestX and draws from _passSharedRight (line 1611).
            // So xs= measured a number the glass never used: two channels
            // with diverging epoch ledgers reported xs=44ms while both were
            // drawn from one identical anchor -- a permanent false alarm that
            // could never read 0 on a run with any ledger divergence, which
            // is exactly why the R282at-B16 comment's "now ~0 by
            // construction" never held in the field.
            //
            // Recording `rightEdge` instead answers the question the field
            // is named for: how far apart are the window edges the pass
            // ACTUALLY painted? On a shared pass it reads 0 by construction.
            // A non-zero value now means one genuine thing -- the lock
            // disengaged and the lines fell back to their private heads.
            if (drawnRightEdge < _passMinAnchor) _passMinAnchor = drawnRightEdge;
            if (drawnRightEdge > _passMaxAnchor) _passMaxAnchor = drawnRightEdge;

            _lastDrawnLatestX[line] = latestX;
            _lastDrawnSpanSec[line] = windowSeconds;
            lr.BucketCount = outCount;
            lr.BucketLeftX = bucketLeftX;
            lr.BucketRightX = bucketRightX;
            lr.Kind = LineKind.RollingEnvelope;
            lr.StaticY = null;
            lr.StaticOverview = null;

            if (continuousPoints && outCount > 0)
            {
                _lastDrawnCoverage[line] = (double)filledBuckets / outCount;
            }
            else
            {
                _lastDrawnCoverage[line] = maxBuckets > 0 ? (double)filledBuckets / maxBuckets : 0.0;
            }
            InvalidateTraces();
            var trace = Volatile.Read(ref _scopeDataTrace);
            if (trace != null && line < 16 && trace.ProbeDue(9, line))
            {
                try
                {
                    trace.ProbeContext(9, -1, outCount, line);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayLeft, line, 0, bucketLeftX);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayRight, line, 0, bucketRightX);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.DisplayMode, line, 0, continuousPoints ? 1 : 2);
                    int last = outCount - 1;
                    for (int k = 0; k < 3 && last >= 0; k++)
                    {
                        int n = k == 0 ? 0 : k == 1 ? last / 2 : last;
                        if (k == 1 && n == 0 || k == 2 && n == last / 2) continue;
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartTime, line, n, lr.BucketX[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartMin, line, n, lr.BucketMin[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartMax, line, n, lr.BucketMax[n]);
                        trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartFlags, line, n,
                            (lr.BucketHas[n] ? 1 : 0) | (lr.BucketGap[n] ? 2 : 0));
                    }
                }
                catch (Exception) { trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ProbeError, line, 9, 0); }
            }
        }

        public void EndStreamRenderPass()
        {
            _lastPassSharedMask = _passSharedMask;
            _passSharedMask = 0;
            _passRequestedMask = 0;
            _passActive = false;
            _streamPassEverRan = true;
            if (!double.IsInfinity(_passMinAnchor) && !double.IsInfinity(_passMaxAnchor) && _passMaxAnchor >= _passMinAnchor)
            {
                _lastPassAnchorSpreadSeconds = _passMaxAnchor - _passMinAnchor;
            }
        }

        public void RebuildStreamFromMirror(int line)
        {
            CheckLine(line);
            if (!_streaming) return;
            InvalidateTraces();
        }

        public double StreamPassAnchorSpreadSeconds() { return _lastPassAnchorSpreadSeconds; }
        public bool StreamPassEverRan() { return _streamPassEverRan; }

        /// <summary>R760: WHICH LINES THE LAST PASS ACTUALLY SHARED.
        ///
        /// BeginStreamRenderPass(i) engages the shared anchor only when TWO
        /// or more lines produced a valid head; a single bad line leaves
        /// _passSharedMask at 0 and every line then falls back to its own
        /// private latestX (RenderStreamWindow:1611) -- silently, because the
        /// `if` that would say so is the one being skipped. That fallback is
        /// the very offset the pass was built to remove.
        ///
        /// The census reads xdrift from TryGetDrawnWindow, which is a
        /// PER-LINE head, so a non-zero xdrift cannot distinguish "the lock
        /// was off" from "the lock was on and the meter looked past it".
        /// Printing this mask next to xdrift distinguishes them in one line.
        /// </summary>
        public int StreamPassSharedMask() { return _lastPassSharedMask; }
        /// <summary>R753: the mirror's OWN seconds-per-sample for this line —
        /// the rate the samples actually arrived at, not the dial's. The
        /// census used _activeSampleRate (the dial, 5.00 MS/s) to convert a
        /// sample-count skew into milliseconds while the stream was landing
        /// at ~1.0 MS/s, so every skew it printed was inflated fivefold and
        /// the verdict read WIRE/DRAIN when the wire was in fact agreeing
        /// with the glass. A witness must be measured with the ruler the
        /// thing itself uses.</summary>
        public double StreamSecondsPerSample(int line)
        {
            CheckLine(line);
            lock (_mirrorGates[line])
            {
                double dx = _gridDx[line];
                return dx > 0 && !double.IsNaN(dx) && !double.IsInfinity(dx) ? dx : 0.0;
            }
        }

        public bool TryGetStreamSampleTimeSeconds(int line, long wireIndex, out double seconds)
        {
            seconds = 0.0;
            CheckLine(line);
            lock (_mirrorGates[line])
            {
                double ignored;
                if (!TryGetSampleLocked(line, wireIndex, out ignored)) return false;
                Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                double lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                seconds = MirrorXLocked(line, wireIndex, axisSnapshot, lineSkewSeconds);
                return !double.IsNaN(seconds) && !double.IsInfinity(seconds);
            }
        }

        /// <summary>R753: is the line actually ON THE GLASS? This is the
        /// chart's own answer (_renderLines[line].Visible, which SetLineVisible
        /// and the stall law write), never the user's channel-enable toggle.
        /// The census witness needs the former: a line the stall law removed
        /// is off the glass while the user still has the channel enabled.</summary>
        public bool StreamLineVisible(int line)
        {
            CheckLine(line);
            return _renderLines[line].Visible;
        }

        public int StreamEpochCount(int line) { CheckLine(line); lock (_mirrorGates[line]) { return _mirrorEpochs[line].Count; } }
        public long StreamBackwardChunkDrops() { return Interlocked.Read(ref _backwardChunkDrops); }

        public long StreamMirrorHeld(int line)
        {
            CheckLine(line);
            lock (_mirrorGates[line])
            {
                return Math.Max(0, _gridTotal[line] - _mirrorStart[line]);
            }
        }

        public bool IsDirectPlanarLine(int line)
        {
            CheckLine(line);
            return _renderLines[line].BucketDirectPlanar && (_directPlanarActiveMask & (1 << line)) != 0;
        }

        public double StreamOldestX(int line)
        {
            CheckLine(line);
            if (_renderLines[line].BucketDirectPlanar && (_directPlanarActiveMask & (1 << line)) != 0
                && !double.IsNaN(_directOldestX[line]) && !double.IsInfinity(_directOldestX[line]))
            {
                return _directOldestX[line];
            }
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line] || _gridTotal[line] <= _mirrorStart[line]) return 0.0;
                long oldest = _mirrorStart[line];
                if (_gridFifoCap[line] > 0)
                    oldest = Math.Max(oldest, _gridTotal[line] - _gridFifoCap[line]);
                // If the epoch ledger's oldest entries were capped, older
                // held codes have no trustworthy X mapping: report only the
                // oldest actually drawable time, never a fabricated rate.
                if (_mirrorEpochs[line].Count > 0)
                    oldest = Math.Max(oldest, _mirrorEpochs[line][0].Start);
                Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                double lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                return MirrorXLocked(line, oldest, axisSnapshot, lineSkewSeconds);
            }
        }

        /// <summary>Read the last live fold's actual extrema (not a
        /// re-scan of the input); used by the chart's anti-alias regression.</summary>
        public bool TryGetRenderedEnvelopeExtrema(int line, out double min, out double max)
        {
            min = double.PositiveInfinity;
            max = double.NegativeInfinity;
            CheckLine(line);
            LineRenderState lr = _renderLines[line];
            if (lr.Kind != LineKind.RollingEnvelope || lr.BucketHas == null) return false;
            for (int i = 0; i < lr.BucketCount; i++)
            {
                if (!lr.BucketHas[i]) continue;
                if (lr.BucketMin[i] < min) min = lr.BucketMin[i];
                if (lr.BucketMax[i] > max) max = lr.BucketMax[i];
            }
            return min <= max;
        }

        /// <summary>Rightmost actually populated live-render bucket.
        /// Unlike TryGetDrawnWindow (mirror head), this is the cached
        /// renderer's output. Envelope resolution bounds its X accuracy
        /// to one bucket; an empty trace returns false, not an old head.</summary>
        public bool TryGetRenderedTailX(int line, out double x)
        {
            x = 0;
            CheckLine(line);
            LineRenderState lr = _renderLines[line];
            if (lr.Kind != LineKind.RollingEnvelope || lr.BucketHas == null
                || lr.BucketX == null) return false;
            for (int i = lr.BucketCount - 1; i >= 0; i--)
            {
                if (!lr.BucketHas[i]) continue;
                x = lr.BucketX[i];
                return !double.IsNaN(x) && !double.IsInfinity(x);
            }
            return false;
        }

        public bool TryGetDrawnCoverage(int line, out double fraction)
        {
            fraction = (line >= 0 && line < LineCount) ? _lastDrawnCoverage[line] : 0.0;
            return line >= 0 && line < LineCount;
        }

        public bool TryGetDrawnWindow(int line, out double latestX, out double visibleSpanSeconds)
        {
            latestX = 0.0;
            visibleSpanSeconds = 0.0;
            CheckLine(line);
            if (_renderLines[line].BucketDirectPlanar && (_directPlanarActiveMask & (1 << line)) != 0
                && !double.IsNaN(_directLiveEdgeX[line]) && !double.IsInfinity(_directLiveEdgeX[line])
                && _directRetainedSpanSec[line] > 0.0 && !double.IsInfinity(_directRetainedSpanSec[line]))
            {
                latestX = _directLiveEdgeX[line];
                visibleSpanSeconds = _directRetainedSpanSec[line];
                return true;
            }
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line] || _gridTotal[line] < 2) return false;
                long total = _gridTotal[line];
                if (_mirrorEpochs[line].Count == 0) return false;
                long first = _mirrorStart[line];
                if (_gridFifoCap[line] > 0)
                    first = Math.Max(first, total - _gridFifoCap[line]);
                first = Math.Max(first, _mirrorEpochs[line][0].Start);
                if (first >= total - 1) return false;
                Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                double lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                latestX = MirrorXLocked(line, total - 1, axisSnapshot, lineSkewSeconds);
                visibleSpanSeconds = latestX - MirrorXLocked(line, first, axisSnapshot, lineSkewSeconds);
                return !double.IsNaN(visibleSpanSeconds)
                    && !double.IsInfinity(visibleSpanSeconds) && visibleSpanSeconds > 0;
            }
        }

        /// <summary>Freeze the mirror's two actual cursor endpoints for an
        /// optional planar read. No value is extrapolated outside the mirror,
        /// and multiple mirror epochs are refused until gap ledgers match.</summary>
        public bool TryGetDirectPlanarCursorEndpoints(int line, double time,
            out long first, out long second, out double firstTime, out double secondTime)
        {
            first = second = 0; firstTime = secondTime = double.NaN;
            if (line < 0 || line >= LineCount || double.IsNaN(time) || double.IsInfinity(time)) return false;
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line] || _gridLinear[line] || _mirrorEpochs[line].Count != 1
                    || _lineSkewSeconds[line] != 0 || _gridTotal[line] < 2) return false;
                long total = _gridTotal[line];
                long visibleLo = _gridFifoCap[line] > 0 ? total - Math.Min(total, _gridFifoCap[line]) : 0;
                visibleLo = Math.Max(visibleLo, Math.Max(_mirrorStart[line], _mirrorEpochs[line][0].Start));
                var axis = _lineTimeAxes[line].GetSnapshot();
                double pos;
                if (axis.Count != 1 || !TryGetMirrorFractionalIndexLocked(line, time, axis,
                        _lineSkewSeconds[line] - _lineGroupCentreSeconds[line], out pos)
                    || !IsFiniteIndex(pos) || pos < visibleLo || pos > total - 1 || pos >= 9007199254740992.0) return false;
                long i0 = (long)Math.Floor(pos), i1 = Math.Min(i0 + 1, total - 1);
                double y0, y1;
                if (!TryGetSampleLocked(line, i0, out y0) || double.IsNaN(y0) || double.IsInfinity(y0)
                    || !TryGetSampleLocked(line, i1, out y1) || double.IsNaN(y1) || double.IsInfinity(y1)) return false;
                double t0 = axis.SecondsAt(i0), t1 = axis.SecondsAt(i1);
                if (double.IsNaN(t0) || double.IsInfinity(t0) || double.IsNaN(t1) || double.IsInfinity(t1)
                    || (i0 != i1 && !(t1 > t0))) return false;
                first = i0; second = i1; firstTime = t0; secondTime = t1; return true;
            }
        }

        /// <summary>Read the plotted point trace in display divisions. A direct
        /// planar envelope has only extrema, so it cannot yield a point value.
        /// Direct samples are interpolated only between adjacent valid points;
        /// never cross a gap or fall back to an unrelated mirror.</summary>
        public bool TryGetDrawnValueAt(int line, double t, out double value)
        {
            value = 0.0;
            CheckLine(line);
            if (IsDirectPlanarLine(line))
                return TryGetDirectPlanarPointValue(_renderLines[line], t, out value);
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line]) return false;
                long total = _gridTotal[line];
                if (total == 0) return false;
                long visibleLo = _gridFifoCap[line] > 0 ? total - Math.Min(total, _gridFifoCap[line]) : 0;
                if (visibleLo < _mirrorStart[line]) visibleLo = _mirrorStart[line];
                Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                double lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                double pos;
                if (!TryGetMirrorFractionalIndexLocked(line, t, axisSnapshot, lineSkewSeconds, out pos) || !IsFiniteIndex(pos)
                    || pos < visibleLo || pos > total - 1) return false;
                long i0 = (long)Math.Floor(pos);
                if (i0 < visibleLo) i0 = visibleLo;
                long i1 = Math.Min(i0 + 1, total - 1);
                double frac = pos - i0;
                double y0, y1;
                if (!TryGetSampleLocked(line, i0, out y0) || double.IsNaN(y0) || double.IsInfinity(y0)) return false;
                if (i1 == i0 || frac <= 0) { value = y0; return true; }
                if (!TryGetSampleLocked(line, i1, out y1) || double.IsNaN(y1) || double.IsInfinity(y1)) return false;
                value = y0 + frac * (y1 - y0);
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
        }

        private static bool TryGetDirectPlanarPointValue(LineRenderState lr, double t, out double value)
        {
            value = 0.0;
            int count = lr.BucketCount;
            if (!lr.DirectPlanarPoints || count <= 0 || lr.BucketX == null || lr.BucketMin == null
                || lr.BucketHas == null || lr.BucketGap == null
                || double.IsNaN(t) || double.IsInfinity(t) || t < lr.BucketLeftX || t > lr.BucketRightX)
                return false;

            // Public auxiliary frames can carry arbitrary coordinates: refuse
            // non-monotonic or non-finite axes instead of interpolating a lie.
            int rightIndex = -1;
            for (int i = 0; i < count; i++)
            {
                double x = lr.BucketX[i];
                if (double.IsNaN(x) || double.IsInfinity(x) || (i > 0 && !(x > lr.BucketX[i - 1])))
                    return false;
                if (rightIndex < 0 && x >= t) rightIndex = i;
            }
            if (rightIndex < 0) return false;
            int leftIndex = rightIndex;
            if (lr.BucketX[rightIndex] != t) leftIndex--;
            if (leftIndex < 0 || !lr.BucketHas[leftIndex] || lr.BucketGap[leftIndex]
                || !lr.BucketHas[rightIndex] || lr.BucketGap[rightIndex]) return false;
            double a = lr.BucketMin[leftIndex], b = lr.BucketMin[rightIndex];
            if (!double.IsFinite(a) || !double.IsFinite(b)) return false;
            if (leftIndex == rightIndex) value = a;
            else
            {
                double f = (t - lr.BucketX[leftIndex]) / (lr.BucketX[rightIndex] - lr.BucketX[leftIndex]);
                value = a * (1.0 - f) + b * f;
            }
            return double.IsFinite(value);
        }

        public void ReadXyGridState(int xLine, int yLine, out long totalX, out long totalY, out long startX, out long startY)
        {
            totalX = 0; totalY = 0; startX = 0; startY = 0;
            if (xLine < 0 || yLine < 0 || xLine >= LineCount || yLine >= LineCount) return;
            int first = Math.Min(xLine, yLine);
            int second = Math.Max(xLine, yLine);
            lock (_mirrorGates[first]) lock (_mirrorGates[second])
            {
                totalX = _gridTotal[xLine];
                totalY = _gridTotal[yLine];
                startX = _mirrorStart[xLine];
                startY = _mirrorStart[yLine];
            }
        }

        /// <summary>Freeze a conservative common mirror window for the
        /// optional planar X-Y reader. A locally introduced mirror gap is
        /// not necessarily present in the planar ledger, so only one-epoch,
        /// same-axis, unskewed pairs can use this observation.</summary>
        public bool TryGetDirectPlanarXyWindow(int xLine, int yLine, long windowSamples,
            out long firstIndex, out long endExclusive, out double lastTime, out double previousTime)
        {
            firstIndex = endExclusive = 0; lastTime = previousTime = double.NaN;
            if (xLine == yLine || xLine < 0 || yLine < 0 || xLine >= LineCount || yLine >= LineCount || windowSamples < 2)
                return false;
            int first = Math.Min(xLine, yLine), second = Math.Max(xLine, yLine);
            lock (_mirrorGates[first]) lock (_mirrorGates[second])
            {
                if (!_gridUniform[xLine] || !_gridUniform[yLine] || _gridLinear[xLine] || _gridLinear[yLine]
                    || _mirrorY[xLine] == null || _mirrorY[yLine] == null
                    || _mirrorEpochs[xLine].Count != 1 || _mirrorEpochs[yLine].Count != 1
                    || _lineSkewSeconds[xLine] != 0 || _lineSkewSeconds[yLine] != 0
                    || !object.ReferenceEquals(_lineTimeAxes[xLine], _lineTimeAxes[yLine])) return false;
                double xDx = _gridDx[xLine], yDx = _gridDx[yLine];
                if (!(xDx > 0) || !(yDx > 0) || double.IsInfinity(xDx) || double.IsInfinity(yDx)
                    || Math.Abs(xDx - yDx) > Math.Min(xDx, yDx) * 1e-6) return false;
                long lo, end;
                if (!Enf.OcsFFT.Core.Signals.StreamDrain.TryCommonPairWindow(_mirrorStart[xLine], _gridTotal[xLine],
                    _mirrorStart[yLine], _gridTotal[yLine], windowSamples, out lo, out end)) return false;
                lo = Math.Max(lo, Math.Max(_mirrorEpochs[xLine][0].Start, _mirrorEpochs[yLine][0].Start));
                if (end - lo < 2) return false;
                var axis = _lineTimeAxes[xLine].GetSnapshot();
                if (axis.Count != 1) return false;
                double last = axis.SecondsAt(end - 1), previous = axis.SecondsAt(end - 2);
                if (double.IsNaN(last) || double.IsInfinity(last) || double.IsNaN(previous)
                    || double.IsInfinity(previous) || !(last > previous)) return false;
                firstIndex = lo; endExclusive = end; lastTime = last; previousTime = previous;
                return true;
            }
        }

        public bool TrySnapshotXyPair(int xLine, int yLine, long windowSamples, int budget, out double[] xs, out double[] ys)
        {
            double ignoredRate;
            int ignoredCount;
            xs = null;
            ys = null;
            return SnapshotXyPair(xLine, yLine, windowSamples, budget,
                true, ref xs, ref ys, out ignoredCount, out ignoredRate, false);
        }

        /// <summary>Phase-only snapshot: one clean shared rate epoch, with
        /// its actual sample rate. CH2 may still be on an older epoch while
        /// CH1 has advanced to a new rate; current UI rate is not evidence
        /// of the older samples' spacing.</summary>
        public bool TrySnapshotPhasePair(int xLine, int yLine, long windowSamples, int budget,
            out double[] xs, out double[] ys, out double sampleRateHz)
        {
            int ignoredCount;
            xs = null;
            ys = null;
            return SnapshotXyPair(xLine, yLine, windowSamples, budget,
                true, ref xs, ref ys, out ignoredCount, out sampleRateHz, true);
        }

        /// <summary>Reusable-buffer phase-only snapshot avoiding per-tick LOH allocations.</summary>
        public bool TrySnapshotPhasePair(int xLine, int yLine, long windowSamples, int budget,
            ref double[] xsBuffer, ref double[] ysBuffer, out int sampleCount, out double sampleRateHz)
        {
            return SnapshotXyPair(xLine, yLine, windowSamples, budget,
                false, ref xsBuffer, ref ysBuffer, out sampleCount, out sampleRateHz, true);
        }

        private bool SnapshotXyPair(int xLine, int yLine, long windowSamples, int budget,
            bool allocateExact, ref double[] xs, ref double[] ys, out int sampleCount, out double sampleRateHz, bool phase)
        {
            if (allocateExact)
            {
                xs = null;
                ys = null;
            }
            sampleCount = 0;
            sampleRateHz = 0;
            if (xLine == yLine || xLine < 0 || yLine < 0 || xLine >= LineCount || yLine >= LineCount)
            {
                LastXyGuardBits = xLine == yLine ? 1 : 2;
                return false;
            }
            int first = Math.Min(xLine, yLine);
            int second = Math.Max(xLine, yLine);
            lock (_mirrorGates[first]) lock (_mirrorGates[second])
            {
                if (!_gridUniform[xLine] || !_gridUniform[yLine]) { LastXyGuardBits = 4; return false; }
                if (_gridLinear[xLine] || _gridLinear[yLine]) { LastXyGuardBits = 8; return false; }
                // Identical integer indices mean identical time only when
                // both mirrors are on the SAME effective output grid.
                double xDx = _gridDx[xLine], yDx = _gridDx[yLine];
                if (!(xDx > 0) || !(yDx > 0)
                    || (!phase && Math.Abs(xDx - yDx) > Math.Min(xDx, yDx) * 1e-6))
                { LastXyGuardBits = 256; return false; }
                long xTotal = _gridTotal[xLine];
                long yTotal = _gridTotal[yLine];
                if (xTotal < 2 || yTotal < 2) { LastXyGuardBits = 16; return false; }

                long xStart = _mirrorStart[xLine];
                long yStart = _mirrorStart[yLine];
                long lo, end;
                // Both mirror gates are held: take the newest SHARED index
                // range. Previously the faster channel's head chose lo,
                // so when CH2 lagged by >= windowSamples the phase chip
                // said "no aligned grid" even though both retained an
                // entire older paired window. This never moves a sample.
                if (!Enf.OcsFFT.Core.Signals.StreamDrain.TryCommonPairWindow(
                    xStart, xTotal, yStart, yTotal, windowSamples, out lo, out end))
                { LastXyGuardBits = 32; return false; }
                long hi = end - 1;
                {
                    // Look up the epochs CONTAINING the common head, not
                    // either channel's newest (which can be far ahead).
                    // Never fit a sine across a rate or deskew seam.
                    MirrorEpoch epX = new MirrorEpoch(), epY = new MirrorEpoch();
                    bool foundX = false, foundY = false;
                    List<MirrorEpoch> xEpochs = _mirrorEpochs[xLine];
                    List<MirrorEpoch> yEpochs = _mirrorEpochs[yLine];
                    for (int i = xEpochs.Count - 1; i >= 0; i--)
                        if (xEpochs[i].Start <= hi) { epX = xEpochs[i]; foundX = true; break; }
                    for (int i = yEpochs.Count - 1; i >= 0; i--)
                        if (yEpochs[i].Start <= hi) { epY = yEpochs[i]; foundY = true; break; }
                    if (!foundX || !foundY || !(epX.Dx > 0) || !(epY.Dx > 0)
                        || Math.Abs(epX.Dx - epY.Dx) > Math.Min(epX.Dx, epY.Dx) * 1e-6)
                    { LastXyGuardBits = 256; return false; }
                    lo = Math.Max(lo, Math.Max(epX.Start, epY.Start));
                    if (hi - lo < 1) { LastXyGuardBits = 32; return false; }
                    if (phase) sampleRateHz = 1.0 / epX.Dx;
                }

                double[] ringX = _mirrorY[xLine];
                double[] ringY = _mirrorY[yLine];
                if (ringX == null || ringY == null) { LastXyGuardBits = 64; return false; }

                long n = hi - lo + 1;
                int cap = Math.Max(2, budget);
                long stride = Math.Max(1L, (n + cap - 1) / cap);
                int drawn = (int)((n + stride - 1) / stride);

                double[] outX;
                double[] outY;
                if (allocateExact)
                {
                    outX = new double[drawn];
                    outY = new double[drawn];
                }
                else
                {
                    if (xs == null || xs.Length < drawn) xs = new double[drawn];
                    if (ys == null || ys.Length < drawn) ys = new double[drawn];
                    outX = xs;
                    outY = ys;
                }
                int capX = ringX.Length, capY = ringY.Length;
                long headX = _mirrorHead[xLine], headY = _mirrorHead[yLine];
                int w = 0;
                for (long i = lo; i <= hi; i += stride)
                {
                    double xv = ringX[(int)((headX + (i - xStart)) % capX)];
                    double yv = ringY[(int)((headY + (i - yStart)) % capY)];
                    // A strided point must not bridge a missing sample that
                    // fell between two retained points. Retire the endpoint
                    // of that segment rather than fabricating continuity.
                    long segmentStart = w == 0 ? i : i - stride + 1;
                    if (XyRangeHasGapLocked(xLine, ringX, xStart, headX, segmentStart, i)
                        || XyRangeHasGapLocked(yLine, ringY, yStart, headY, segmentStart, i))
                    {
                        outX[w] = double.NaN;
                        outY[w] = double.NaN;
                    }
                    else
                    {
                        outX[w] = xv;
                        outY[w] = yv;
                    }
                    w++;
                }
                xs = outX;
                ys = outY;
                sampleCount = w;
                LastXyGuardBits = 128;
                return w >= 2;
            }
        }

        // Caller holds the corresponding mirror gate. Full tiles reuse the
        // cached gap census; edge fragments scan at most one tile apiece.
        private bool XyRangeHasGapLocked(int line, double[] ring, long start, long head, long from, long to)
        {
            while (from <= to)
            {
                int slot = (int)((head + (from - start)) % ring.Length);
                int available = Math.Min(MirrorTileSize - slot % MirrorTileSize, ring.Length - slot);
                int count = (int)Math.Min((long)available, to - from + 1);
                if (slot % MirrorTileSize == 0 && count == MirrorTileSize)
                {
                    bool has; double min, max;
                    ReadMirrorTileLocked(line, ring, slot / MirrorTileSize, out has, out min, out max);
                    if (_mirrorTileGap[line][slot / MirrorTileSize]) return true;
                }
                else
                {
                    for (int j = 0; j < count; j++)
                        if (double.IsNaN(ring[slot + j]) || double.IsInfinity(ring[slot + j])) return true;
                }
                from += count;
            }
            return false;
        }

        // =====================================================================
        // Overlays: Cursors, Horizontal Guides, Regions, Point Markers
        // =====================================================================

        public void SetCursors(bool vertical, bool horizontal, double timeA, double timeB, double voltageC, double voltageD)
        {
            _showVertCursors = vertical;
            _showHorizCursors = horizontal;
            _cursorA = timeA;
            _cursorB = timeB;
            _cursorC = voltageC;
            _cursorD = voltageD;
            InvalidateOverlays();
        }

        public void MoveCursors(double timeA, double timeB, double voltageC, double voltageD)
        {
            _cursorA = timeA;
            _cursorB = timeB;
            _cursorC = voltageC;
            _cursorD = voltageD;
            InvalidateOverlays();
        }

        public void GetCursorPositions(out double timeA, out double timeB, out double voltageC, out double voltageD)
        {
            timeA = _cursorA;
            timeB = _cursorB;
            voltageC = _cursorC;
            voltageD = _cursorD;
        }

        public void SetHorizontalGuides(double[] ys, string[] labels, bool[] labelAbove)
        {
            if (ys == null || labels == null || labelAbove == null) throw new ArgumentNullException("ys");
            if (ys.Length != labels.Length || ys.Length != labelAbove.Length)
                throw new ArgumentException("ys/labels/labelAbove must have equal length.");
            _guideYs = (double[])ys.Clone();
            _guideLabels = (string[])labels.Clone();
            _guideLabelAbove = (bool[])labelAbove.Clone();
            InvalidateOverlays();
        }

        public void ClearHorizontalGuides()
        {
            if (_guideYs.Length == 0) return;
            _guideYs = new double[0];
            _guideLabels = new string[0];
            _guideLabelAbove = new bool[0];
            InvalidateOverlays();
        }

        public void SetTriggerTimeGuide(bool visible, double xSeconds, string label)
        {
            bool changed = _showTrigTimeGuide != visible
                || (visible && (Math.Abs(_trigTimeGuideX - xSeconds) > 1e-12 || !string.Equals(_trigTimeGuideLabel, label ?? string.Empty, StringComparison.Ordinal)));
            _showTrigTimeGuide = visible;
            _trigTimeGuideX = xSeconds;
            _trigTimeGuideLabel = label ?? string.Empty;
            if (changed) InvalidateOverlays();
        }

        public void SetPointMarkers(double[] times, string[] labels)
        {
            SetPointMarkers("default", times, labels);
        }

        public void SetPointMarkers(string owner, double[] times, string[] labels)
        {
            if (string.IsNullOrEmpty(owner)) owner = "default";
            if (times == null || labels == null || times.Length == 0)
            {
                _pointMarkers.Remove(owner);
            }
            else
            {
                _pointMarkers[owner] = new PointMarkerGroup
                {
                    Times = (double[])times.Clone(),
                    Labels = (string[])labels.Clone()
                };
            }
            InvalidateOverlays();
        }

        public void ClearPointMarkers()
        {
            _pointMarkers.Clear();
            InvalidateOverlays();
        }

        public void ClearPointMarkers(string owner)
        {
            if (string.IsNullOrEmpty(owner)) owner = "default";
            _pointMarkers.Remove(owner);
            InvalidateOverlays();
        }

        public void SetRegionMarkers(double[] starts, double[] ends, string[] labels)
        {
            _regionStarts = starts != null ? (double[])starts.Clone() : new double[0];
            _regionEnds = ends != null ? (double[])ends.Clone() : new double[0];
            _regionLabels = labels != null ? (string[])labels.Clone() : new string[0];
            _regionOwner = string.Empty;   // R667: an unnamed set is nobody's family
            InvalidateOverlays();
        }

        public void ClearRegionMarkers()
        {
            _regionStarts = new double[0];
            _regionEnds = new double[0];
            _regionLabels = new string[0];
            _regionOwner = string.Empty;
            InvalidateOverlays();
        }

        /// <summary>R667: the owner-tagged region family — the shape point
        /// markers have had all along. Setting a different owner REPLACES
        /// the family (one region owner at a time, exactly like the unnamed
        /// API), and clearing by name removes the regions only when that
        /// name still owns them.</summary>
        public void SetRegionMarkers(string owner, double[] starts, double[] ends, string[] labels)
        {
            SetRegionMarkers(starts, ends, labels);
            _regionOwner = owner ?? string.Empty;
        }

        public void ClearRegionMarkers(string owner)
        {
            if (!string.Equals(_regionOwner, owner ?? string.Empty, StringComparison.Ordinal)) return;
            ClearRegionMarkers();
        }

        /// <summary>R667: which owner the drawn region family belongs to
        /// (empty when unnamed).</summary>
        public string RegionOwner
        {
            get { return _regionOwner; }
        }

        // =====================================================================
        // IZoomableChart & IVerticalPanChart
        // =====================================================================

        public void ZoomIn()
        {
            double cx = 0.5 * (_xMin + _xMax);
            double half = 0.5 * (_xMax - _xMin) * ZoomStepFactor;
            if (half < 1e-12) half = 1e-12;
            _xMin = cx - half;
            _xMax = cx + half;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        public void ZoomOut()
        {
            double cx = 0.5 * (_xMin + _xMax);
            double half = 0.5 * (_xMax - _xMin) / ZoomStepFactor;
            _xMin = cx - half;
            _xMax = cx + half;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        public void ZoomExtents()
        {
            _userZoomed = false;
            FitDataBounds(true, _autoRangeY);
            InvalidateTraces();
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            EventHandler fit = ViewFit;
            if (fit != null) fit(this, EventArgs.Empty);
        }

        public void PanX(double fractionOfWidth)
        {
            double delta = (_xMax - _xMin) * fractionOfWidth;
            _xMin += delta;
            _xMax += delta;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        public void PanY(double fractionOfHeight)
        {
            double delta = (_yMax - _yMin) * fractionOfHeight;
            _yMin += delta;
            _yMax += delta;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        public void JumpStart()
        {
            double dMin, dMax;
            if (!TryGetFullXSpan(out dMin, out dMax)) return;
            double span = _xMax - _xMin;
            _xMin = dMin;
            _xMax = dMin + span;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        public void JumpEnd()
        {
            double dMin, dMax;
            if (!TryGetFullXSpan(out dMin, out dMax)) return;
            double span = _xMax - _xMin;
            _xMax = dMax;
            _xMin = dMax - span;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
        }

        // =====================================================================
        // Telemetry Counters
        // =====================================================================

        public int TakeAppendCount() { return Interlocked.Exchange(ref _appendCount, 0); }
        public int TakeRenderCount() { return Interlocked.Exchange(ref _renderCount, 0); }

        public double LastRenderTraceBuildMs { get { return Volatile.Read(ref _lastRenderTraceBuildMs); } }
        public double LastRenderBitmapWriteMs { get { return Volatile.Read(ref _lastRenderBitmapWriteMs); } }
        public double LastRenderOverlayMs { get { return Volatile.Read(ref _lastRenderOverlayMs); } }
        public double LastRenderTotalMs { get { return Volatile.Read(ref _lastRenderTotalMs); } }

        public void TakeDrawMetrics(out double avgMs, out double maxMs, out double buildMs, out double writeMs, out double overlayMs)
        {
            maxMs = _drawMaxMs;
            avgMs = _drawSamples > 0 ? (_drawSumMs / _drawSamples) : 0.0;
            _drawMaxMs = 0.0;
            _drawSumMs = 0.0;
            _drawSamples = 0;
            buildMs = Volatile.Read(ref _lastRenderTraceBuildMs);
            writeMs = Volatile.Read(ref _lastRenderBitmapWriteMs);
            overlayMs = Volatile.Read(ref _lastRenderOverlayMs);
        }

        public double TakeDrawMaxMs()
        {
            double v = _drawMaxMs;
            _drawMaxMs = 0.0;
            return v;
        }

        public double TakeOverviewEnvelopeMaxMs()
        {
            double v = _overviewMaxMs;
            _overviewMaxMs = 0.0;
            return v;
        }

        public string LeiCensusLine()
        {
            return "native=on (zero-x / WriteableBitmap Bgra32)";
        }

        // =====================================================================
        // Rendering (Cached Trace Scene + Live Overlay)
        // =====================================================================

        private Rect PlotRect(double w, double h)
        {
            double left = 54.0, right = 14.0, top = 12.0, bottom = 36.0;
            double pw = w - left - right;
            double ph = h - top - bottom;
            return (pw < 20 || ph < 20) ? Rect.Empty : new Rect(left, top, pw, ph);
        }

        private DrawingGroup EnsureGridGroup(Rect plot)
        {
            if (_cachedGridGroup != null
                && Math.Abs(_cachedGridW - plot.Width) < 0.25
                && Math.Abs(_cachedGridH - plot.Height) < 0.25
                && _cachedGridXMin == _xMin && _cachedGridXMax == _xMax
                && _cachedGridYMin == _yMin && _cachedGridYMax == _yMax)
                return _cachedGridGroup;

            var dg = new DrawingGroup();
            using (DrawingContext gdc = dg.Open())
            {
                for (int i = 1; i < 10; i++)
                {
                    double gx = plot.Left + plot.Width * (i / 10.0);
                    gdc.DrawLine(GridPen, new Point(gx, plot.Top), new Point(gx, plot.Bottom));
                }
                for (int j = 1; j < 8; j++)
                {
                    double gy = plot.Top + plot.Height * (j / 8.0);
                    gdc.DrawLine(GridPen, new Point(plot.Left, gy), new Point(plot.Right, gy));
                }
                if (_yMin < 0 && _yMax > 0)
                {
                    double zy = YToScreen(0.0, plot);
                    gdc.DrawLine(ZeroPen, new Point(plot.Left, zy), new Point(plot.Right, zy));
                }
                if (_xMin < 0 && _xMax > 0)
                {
                    double zx = XToScreen(0.0, plot);
                    gdc.DrawLine(ZeroPen, new Point(zx, plot.Top), new Point(zx, plot.Bottom));
                }
            }
            dg.Freeze();
            _cachedGridGroup = dg;
            _cachedGridW = plot.Width;
            _cachedGridH = plot.Height;
            _cachedGridXMin = _xMin;
            _cachedGridXMax = _xMax;
            _cachedGridYMin = _yMin;
            _cachedGridYMax = _yMax;
            return dg;
        }

        private Enf.OcsFFT.Core.Acquisition.ScopeDataTrace _scopeDataTrace;
        public void SetScopeDataTrace(Enf.OcsFFT.Core.Acquisition.ScopeDataTrace trace)
        {
            Volatile.Write(ref _scopeDataTrace, trace);
        }
        public Enf.OcsFFT.Core.Acquisition.ScopeDataTrace CurrentScopeDataTrace { get { return Volatile.Read(ref _scopeDataTrace); } }

        private void RenderPlot(DrawingContext dc, double width, double height)
        {
            long t0 = Stopwatch.GetTimestamp();
            if (width <= 2 || height <= 2) return;

            dc.DrawRectangle(SurfaceBrush, null, new Rect(0, 0, width, height));
            Rect plot = PlotRect(width, height);
            if (plot.IsEmpty) return;

            dc.DrawRectangle(BgBrush, null, plot);
            dc.DrawDrawing(EnsureGridGroup(plot));

            // Region markers (under traces)
            DrawRegionMarkers(dc, plot);

            long tBuildStart = Stopwatch.GetTimestamp();
            bool needRebuild = _sceneDirty || _traceBitmap == null
                || Math.Abs(_cachedW - width) > 0.5 || Math.Abs(_cachedH - height) > 0.5;
            if (needRebuild)
            {
                RebuildTraceBitmap(plot, width, height);
            }
            else
            {
                Volatile.Write(ref _lastRenderTraceBuildMs, 0.0);
                Volatile.Write(ref _lastRenderBitmapWriteMs, 0.0);
            }

            long tOverlayStart = Stopwatch.GetTimestamp();
            if (_traceBitmap != null)
            {
                dc.DrawImage(_traceBitmap, plot);
            }

            DrawHistoryBands(dc,plot,_xMin,_xMax);

            // Horizontal guides, point markers, cursors
            DrawGuidesAndMarkers(dc, plot);
            DrawCursors(dc, plot);

            dc.DrawRectangle(null, BorderPen, plot);
            DrawAxes(dc, plot, width, height);

            long renderEnd = Stopwatch.GetTimestamp();
            double overlayMs = 1000.0 * (renderEnd - tOverlayStart) / Stopwatch.Frequency;
            double totalMs = 1000.0 * (renderEnd - t0) / Stopwatch.Frequency;
            Volatile.Write(ref _lastRenderOverlayMs, overlayMs);
            Volatile.Write(ref _lastRenderTotalMs, totalMs);

            var trace = Volatile.Read(ref _scopeDataTrace);
            if (trace != null && trace.ProbeDue(8))
            {
                try
                {
                    int lineMask = 0;
                    for (int line = 0; line < LineCount; line++)
                        if (_renderLines[line].Visible && _renderLines[line].Kind != LineKind.None) lineMask |= 1 << line;
                    trace.ProbeContext(8, (long)width, (long)height);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartBitmap, 0, 0, _traceBitmap != null ? 1 : 0);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartRebuilt, 0, 0, needRebuild ? 1 : 0);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartLineMask, 0, 0, lineMask);
                    trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ChartRenderMs, 0, 0, totalMs);
                }
                catch (Exception) { trace.ProbeValue(Enf.OcsFFT.Core.Acquisition.ScopeTraceValueStage.ProbeError, 0, 8, 0); }
            }
            Interlocked.Increment(ref _renderCount);
            _drawSumMs += totalMs;
            _drawSamples++;
            if (totalMs > _drawMaxMs) _drawMaxMs = totalMs;

            InvalidateOverviewIfDue();
        }

        private void RebuildTraceBitmap(Rect plot, double width, double height)
        {
            long tBuild0 = Stopwatch.GetTimestamp();
            EnsureCachedDpi();
            double dpiScaleX = _cachedDpiScaleX;
            double dpiScaleY = _cachedDpiScaleY;
            int bmpW = Math.Max(16, (int)Math.Ceiling(plot.Width * dpiScaleX));
            int bmpH = Math.Max(16, (int)Math.Ceiling(plot.Height * dpiScaleY));
            if (_traceBitmap == null || _traceBmpW != bmpW || _traceBmpH != bmpH)
            {
                _traceBmpW = bmpW;
                _traceBmpH = bmpH;
                _tracePixels = new int[bmpW * bmpH];
                _traceBitmap = new WriteableBitmap(
                    bmpW, bmpH,
                    96.0 * dpiScaleX, 96.0 * dpiScaleY,
                    PixelFormats.Bgra32, null);
                RenderOptions.SetBitmapScalingMode(_plotSurface, BitmapScalingMode.NearestNeighbor);
            }

            Array.Clear(_tracePixels, 0, bmpW * bmpH);

            double xSpan = _xMax - _xMin;
            double ySpan = _yMax - _yMin;
            if (xSpan > 0.0 && ySpan > 0.0 && !double.IsNaN(xSpan) && !double.IsInfinity(xSpan)
                && !double.IsNaN(ySpan) && !double.IsInfinity(ySpan))
            {
                for (int line = 0; line < LineCount; line++)
                {
                    LineRenderState lr = _renderLines[line];
                    if (!lr.Visible || lr.Kind == LineKind.None) continue;

                    int bgra = GetLineBgra(line);
                    int thickness = GetLineThicknessPx(line);
                    bool dashed = IsLineDashed(line);

                    if (lr.Kind == LineKind.UniformStatic)
                    {
                        RasterizeUniformLine(_tracePixels, bmpW, bmpH, bgra, thickness, dashed,
                            lr.StaticY, lr.StaticX0, lr.StaticDx);
                    }
                    else if (lr.Kind == LineKind.RollingEnvelope)
                    {
                        RasterizeEnvelopeLine(_tracePixels, bmpW, bmpH, bgra, thickness, dashed, lr, line);
                    }
                    else if (lr.Kind == LineKind.Parametric)
                    {
                        RasterizeParametricLine(_tracePixels, bmpW, bmpH, bgra, thickness, dashed,
                            lr.ParamX, lr.ParamY, lr.ParamCount);
                    }
                }
            }

            long tWrite0 = Stopwatch.GetTimestamp();
            _traceBitmap.WritePixels(new Int32Rect(0, 0, bmpW, bmpH), _tracePixels, bmpW * 4, 0);
            long tWrite1 = Stopwatch.GetTimestamp();
            Volatile.Write(ref _lastTraceBuildStopwatchTicks, tWrite1);

            Volatile.Write(ref _lastRenderTraceBuildMs, 1000.0 * (tWrite0 - tBuild0) / Stopwatch.Frequency);
            Volatile.Write(ref _lastRenderBitmapWriteMs, 1000.0 * (tWrite1 - tWrite0) / Stopwatch.Frequency);
            _cachedW = width;
            _cachedH = height;
            _sceneDirty = false;
        }

        private static bool ClipEdge(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0.0) return q >= 0.0;
            double r = q / p;
            if (p < 0.0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }

        private static bool ClipSegmentToBitmap(double x0, double y0, double x1, double y1, int w, int h,
            out int ix0, out int iy0, out int ix1, out int iy1)
        {
            ix0 = iy0 = ix1 = iy1 = 0;
            if (double.IsNaN(x0) || double.IsNaN(y0) || double.IsNaN(x1) || double.IsNaN(y1)
                || double.IsInfinity(x0) || double.IsInfinity(y0) || double.IsInfinity(x1) || double.IsInfinity(y1))
                return false;
            double maxX = w - 1.0;
            double maxY = h - 1.0;
            double dx = x1 - x0;
            double dy = y1 - y0;
            double t0 = 0.0, t1 = 1.0;
            if (!ClipEdge(-dx, x0, ref t0, ref t1)) return false;
            if (!ClipEdge(dx, maxX - x0, ref t0, ref t1)) return false;
            if (!ClipEdge(-dy, y0, ref t0, ref t1)) return false;
            if (!ClipEdge(dy, maxY - y0, ref t0, ref t1)) return false;
            ix0 = (int)Math.Round(x0 + t0 * dx);
            iy0 = (int)Math.Round(y0 + t0 * dy);
            ix1 = (int)Math.Round(x0 + t1 * dx);
            iy1 = (int)Math.Round(y0 + t1 * dy);
            if (ix0 < 0) ix0 = 0; else if (ix0 >= w) ix0 = w - 1;
            if (ix1 < 0) ix1 = 0; else if (ix1 >= w) ix1 = w - 1;
            if (iy0 < 0) iy0 = 0; else if (iy0 >= h) iy0 = h - 1;
            if (iy1 < 0) iy1 = 0; else if (iy1 >= h) iy1 = h - 1;
            return true;
        }

        private static void StampPixel(int[] buf, int w, int h, int x, int y, int bgra, int thickness)
        {
            if ((uint)x < (uint)w && (uint)y < (uint)h)
                buf[y * w + x] = bgra;
            if (thickness > 1)
            {
                if ((uint)(x + 1) < (uint)w && (uint)y < (uint)h)
                    buf[y * w + x + 1] = bgra;
                if ((uint)x < (uint)w && (uint)(y + 1) < (uint)h)
                    buf[(y + 1) * w + x] = bgra;
                if (thickness > 2 && (uint)(x + 1) < (uint)w && (uint)(y + 1) < (uint)h)
                    buf[(y + 1) * w + x + 1] = bgra;
            }
        }

        private static void DrawVerticalSpan(int[] buf, int w, int h, double xd, double y0d, double y1d,
            int bgra, int thickness, bool dashed, ref int dashPhase)
        {
            if (double.IsNaN(xd) || double.IsNaN(y0d) || double.IsNaN(y1d)
                || double.IsInfinity(xd) || double.IsInfinity(y0d) || double.IsInfinity(y1d))
                return;
            int x = (int)Math.Round(xd);
            if (x < 0 || x >= w) return;
            int ya = (int)Math.Round(y0d < y1d ? y0d : y1d);
            int yb = (int)Math.Round(y0d < y1d ? y1d : y0d);
            if (yb < 0 || ya >= h) return;
            if (ya < 0) ya = 0;
            if (yb >= h) yb = h - 1;

            int rowOff = ya * w + x;
            bool wide = thickness > 1 && x + 1 < w;
            for (int y = ya; y <= yb; y++, rowOff += w)
            {
                if (dashed && (((dashPhase++ >> 2) & 3) == 3)) continue;
                buf[rowOff] = bgra;
                if (wide) buf[rowOff + 1] = bgra;
            }
        }

        private static void DrawSegmentRaster(int[] buf, int w, int h,
            double x0, double y0, double x1, double y1,
            int bgra, int thickness, bool dashed, ref int dashPhase)
        {
            int ix0, iy0, ix1, iy1;
            if (!ClipSegmentToBitmap(x0, y0, x1, y1, w, h, out ix0, out iy0, out ix1, out iy1)) return;

            if (ix0 == ix1)
            {
                int ya = iy0 < iy1 ? iy0 : iy1;
                int yb = iy0 < iy1 ? iy1 : iy0;
                int rowOff = ya * w + ix0;
                bool wide = thickness > 1 && ix0 + 1 < w;
                for (int y = ya; y <= yb; y++, rowOff += w)
                {
                    if (dashed && (((dashPhase++ >> 2) & 3) == 3)) continue;
                    buf[rowOff] = bgra;
                    if (wide) buf[rowOff + 1] = bgra;
                }
                return;
            }

            int dx = Math.Abs(ix1 - ix0);
            int sx = ix0 < ix1 ? 1 : -1;
            int dy = -Math.Abs(iy1 - iy0);
            int sy = iy0 < iy1 ? 1 : -1;
            int err = dx + dy;
            while (true)
            {
                if (!dashed || (((dashPhase++ >> 2) & 3) != 3))
                    StampPixel(buf, w, h, ix0, iy0, bgra, thickness);
                if (ix0 == ix1 && iy0 == iy1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; ix0 += sx; }
                if (e2 <= dx) { err += dx; iy0 += sy; }
            }
        }

        /// <summary>Exact static-pixel extrema. Never stride over a narrow
        /// peak or an invalid sample: a mixed bucket is left blank so the
        /// pen cannot connect across a missing code. Called only when the
        /// static trace scene is rebuilt, not on every overlay repaint.</summary>
        /// <summary>R742: the body moved to Core.Signals.PixelEnvelope so the
        /// self-test can check the rule the screen actually obeys. This stays
        /// as the call site the renderer already uses -- one law, one place.</summary>
        internal static bool TryUniformBucketExtrema(double[] y, int first, int last,
            out double min, out double max, out bool gap)
        {
            return PixelEnvelope.TryExtrema(y, first, last, out min, out max, out gap);
        }

        internal static bool TryUniformVisibleIndices(double viewMin, double viewMax,
            double x0, double dx, int count, out int first, out int last)
        {
            first = last = 0;
            if (count <= 0 || !(dx > 0) || double.IsNaN(dx) || double.IsInfinity(dx)
                || double.IsNaN(viewMin) || double.IsNaN(viewMax) || viewMax < viewMin
                || double.IsNaN(x0) || double.IsInfinity(x0)) return false;
            // Clamp in double before narrowing to int. A huge pan/ZoomExtents
            // union can put the other line billions of samples away: casting
            // infinity or a >Int32 index to int first wraps to Int32.MinValue
            // and erroneously blanks a line that IS inside the viewport.
            double lo = Math.Floor((viewMin - x0) / dx) - 1;
            double hi = Math.Ceiling((viewMax - x0) / dx) + 1;
            if (hi < 0 || lo >= count) return false;
            first = lo <= 0 ? 0 : lo >= count - 1 ? count - 1 : (int)lo;
            last = hi >= count - 1 ? count - 1 : hi <= 0 ? 0 : (int)hi;
            return last >= first;
        }

        private void RasterizeUniformLine(int[] buf, int bmpW, int bmpH, int bgra, int thickness, bool dashed,
            double[] y, double x0, double dx)
        {
            if (y == null || y.Length == 0 || dx <= 0) return;
            int n = y.Length;
            int iStart, iEnd;
            if (!TryUniformVisibleIndices(_xMin, _xMax, x0, dx, n, out iStart, out iEnd)) return;

            double xScale = (bmpW - 1.0) / (_xMax - _xMin);
            double yScale = (bmpH - 1.0) / (_yMax - _yMin);
            double hEdge = bmpH - 1.0;

            int visible = iEnd - iStart + 1;
            int maxCols = Math.Max(64, bmpW * 2);
            int dashPhase = 0;

            if (visible <= maxCols)
            {
                bool open = false;
                double prevPx = 0.0, prevPy = 0.0;
                for (int i = iStart; i <= iEnd; i++)
                {
                    double v = y[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { open = false; continue; }
                    double px = (x0 + i * dx - _xMin) * xScale;
                    double py = hEdge - (v - _yMin) * yScale;
                    if (!open)
                    {
                        StampPixel(buf, bmpW, bmpH, (int)Math.Round(px), (int)Math.Round(py), bgra, thickness);
                        prevPx = px; prevPy = py;
                        open = true;
                    }
                    else
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, px, py, bgra, thickness, dashed, ref dashPhase);
                        prevPx = px; prevPy = py;
                    }
                }
            }
            else if (!PixelEnvelopeEnabled)
            {
                bool open = false;
                double lastPx = double.NaN;
                double prevPx = 0.0, prevPy = 0.0;
                for (int i = iStart; i <= iEnd; i++)
                {
                    double v = y[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { open = false; continue; }
                    double sx = (x0 + i * dx - _xMin) * xScale;
                    if (sx == lastPx && open) continue;
                    lastPx = sx;
                    double sy = hEdge - (v - _yMin) * yScale;
                    if (!open)
                    {
                        StampPixel(buf, bmpW, bmpH, (int)Math.Round(sx), (int)Math.Round(sy), bgra, thickness);
                        prevPx = sx; prevPy = sy;
                        open = true;
                    }
                    else
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, sx, sy, bgra, thickness, dashed, ref dashPhase);
                        prevPx = sx; prevPy = sy;
                    }
                }
            }
            else
            {
                int cols = Math.Max(32, bmpW);
                bool open = false;
                double prevPx = 0.0, prevPy = 0.0;
                for (int c = 0; c < cols; c++)
                {
                    int bLo, bHi;
                    PixelEnvelope.BucketSpan(iStart, iEnd, cols, c, out bLo, out bHi);
                    double minV, maxV;
                    bool gap;
                    bool any = TryUniformBucketExtrema(y, bLo, bHi, out minV, out maxV, out gap);
                    if (!any) { open = false; continue; }
                    if (gap) open = false;

                    double px = (x0 + 0.5 * (bLo + bHi) * dx - _xMin) * xScale;
                    double pyMin = hEdge - (minV - _yMin) * yScale;
                    double pyMax = hEdge - (maxV - _yMin) * yScale;
                    if (!open)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, px, pyMin, pyMax, bgra, thickness, dashed, ref dashPhase);
                        prevPx = px;
                        prevPy = Math.Abs(pyMax - pyMin) > 0.35 ? pyMax : pyMin;
                        open = true;
                    }
                    else
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, px, pyMin, bgra, thickness, dashed, ref dashPhase);
                        if (Math.Abs(pyMax - pyMin) > 0.35)
                        {
                            DrawVerticalSpan(buf, bmpW, bmpH, px, pyMin, pyMax, bgra, thickness, dashed, ref dashPhase);
                            prevPy = pyMax;
                        }
                        else
                        {
                            prevPy = pyMin;
                        }
                        prevPx = px;
                    }
                    if (gap) open = false;
                }
            }
        }

        private RectangleGeometry GetPlotClip(Rect plot)
        {
            if (_cachedPlotClip == null || _cachedPlotClipRect != plot)
            {
                var g = new RectangleGeometry(plot);
                g.Freeze();
                _cachedPlotClipRect = plot;
                _cachedPlotClip = g;
            }
            return _cachedPlotClip;
        }

        private void RasterizeEnvelopeLine(int[] buf, int bmpW, int bmpH, int bgra, int thickness, bool dashed,
            LineRenderState lr, int line)
        {
            double viewSpan = _xMax - _xMin;
            double cachedSpan = lr.BucketRightX - lr.BucketLeftX;
            bool cacheMatchesView = lr.BucketCount > 0 && lr.BucketX != null
                && cachedSpan > 0.0 && viewSpan > 0.0
                && Math.Abs(viewSpan - cachedSpan) <= cachedSpan * 0.06
                && _xMin >= lr.BucketLeftX - cachedSpan * 0.03
                && _xMax <= lr.BucketRightX + cachedSpan * 0.03;

            if (!lr.BucketDirectPlanar && !cacheMatchesView && viewSpan > 0.0)
            {
                if (RasterizeEnvelopeFromMirror(buf, bmpW, bmpH, bgra, thickness, dashed, line)) return;
            }

            int n = lr.BucketCount;
            if (n <= 0 || lr.BucketX == null) return;
            double xSpan = _xMax - _xMin;
            double ySpan = _yMax - _yMin;
            if (!(xSpan > 0.0) || !(ySpan > 0.0)
                || double.IsNaN(xSpan) || double.IsInfinity(xSpan)
                || double.IsNaN(ySpan) || double.IsInfinity(ySpan)) return;

            double[] bx = lr.BucketX;
            double[] bMin = lr.BucketMin;
            double[] bMax = lr.BucketMax;
            bool[] bHas = lr.BucketHas;
            bool[] bGap = lr.BucketGap;

            double xScale = (bmpW - 1.0) / xSpan;
            double yScale = (bmpH - 1.0) / ySpan;
            double hEdge = bmpH - 1.0;
            double xClipLeft = -2.0;
            double xClipRight = bmpW + 1.0;

            int maxColWidth = Math.Max(64, bmpW);
            int maxRawPts = Math.Max(64, (int)Math.Ceiling(bmpW * 1.5));
            int visCount = 0;
            bool hasBucketSpans = false;
            for (int b = 0; b < n; b++)
            {
                if (!bHas[b]) continue;
                double pxCheck = (bx[b] - _xMin) * xScale;
                if (pxCheck >= xClipLeft && pxCheck <= xClipRight)
                {
                    visCount++;
                    if (bMin[b] != bMax[b]) hasBucketSpans = true;
                }
            }
            bool collapseCols = visCount > maxRawPts || (hasBucketSpans && visCount > maxColWidth);

            bool open = false;
            double openX = 0.0, openY = 0.0;
            bool hasLeftBridge = false;
            double leftBridgeX = 0.0, leftBridgeYMin = 0.0, leftBridgeYMax = 0.0;
            bool hasFlat = false;
            double flatX = 0.0, flatY = 0.0;
            bool hasCol = false;
            int curCol = 0;
            double colPx = 0.0, colMinY = 0.0, colMaxY = 0.0;
            bool pastRight = false;
            int dashPhase = 0;

            for (int b = 0; b < n; b++)
            {
                if (!bHas[b])
                {
                    if (hasCol)
                    {
                        if (!open) { open = true; openX = colPx; openY = colMinY; }
                        else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                        if (colMaxY - colMinY > 0.35)
                        {
                            DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                            openX = colPx; openY = colMaxY;
                        }
                        else { openX = colPx; openY = colMinY; }
                        hasCol = false;
                    }
                    if (hasFlat)
                    {
                        if (open) DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                        hasFlat = false;
                    }
                    open = false;
                    hasLeftBridge = false;
                    pastRight = false;
                    continue;
                }

                bool gap = bGap != null && bGap[b];
                double rawPx = (bx[b] - _xMin) * xScale;
                double rawPyMin = hEdge - (bMin[b] - _yMin) * yScale;
                double rawPyMax = hEdge - (bMax[b] - _yMin) * yScale;
                if (double.IsNaN(rawPx) || double.IsInfinity(rawPx)
                    || double.IsNaN(rawPyMin) || double.IsInfinity(rawPyMin)
                    || double.IsNaN(rawPyMax) || double.IsInfinity(rawPyMax))
                {
                    if (hasCol)
                    {
                        if (!open) { open = true; openX = colPx; openY = colMinY; }
                        else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                        if (colMaxY - colMinY > 0.35)
                        {
                            DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                            openX = colPx; openY = colMaxY;
                        }
                        else { openX = colPx; openY = colMinY; }
                        hasCol = false;
                    }
                    if (hasFlat)
                    {
                        if (open) DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                        hasFlat = false;
                    }
                    open = false;
                    hasLeftBridge = false;
                    pastRight = false;
                    continue;
                }

                if (rawPx < xClipLeft)
                {
                    if (gap) hasLeftBridge = false;
                    else
                    {
                        hasLeftBridge = true;
                        leftBridgeX = rawPx;
                        leftBridgeYMin = rawPyMin;
                        leftBridgeYMax = rawPyMax;
                    }
                    pastRight = false;
                    continue;
                }

                if (rawPx > xClipRight)
                {
                    if (pastRight) continue;
                    pastRight = true;
                    if (gap || (!open && !hasLeftBridge && !hasCol))
                    {
                        if (hasCol)
                        {
                            if (!open) { open = true; openX = colPx; openY = colMinY; }
                            else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                            if (colMaxY - colMinY > 0.35)
                            {
                                DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                                openX = colPx; openY = colMaxY;
                            }
                            else { openX = colPx; openY = colMinY; }
                            hasCol = false;
                        }
                        if (hasFlat)
                        {
                            if (open) DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                            hasFlat = false;
                        }
                        open = false;
                        hasLeftBridge = false;
                        continue;
                    }
                }
                else
                {
                    pastRight = false;
                }

                if (collapseCols && !pastRight)
                {
                    if (hasLeftBridge)
                    {
                        if (!gap)
                        {
                            open = true;
                            openX = leftBridgeX;
                            openY = Math.Abs(leftBridgeYMax - leftBridgeYMin) > 0.35 ? leftBridgeYMax : leftBridgeYMin;
                        }
                        hasLeftBridge = false;
                    }

                    double yLo = rawPyMin < rawPyMax ? rawPyMin : rawPyMax;
                    double yHi = rawPyMin > rawPyMax ? rawPyMin : rawPyMax;
                    int col = (int)Math.Floor(rawPx);
                    if (gap)
                    {
                        if (hasCol)
                        {
                            if (!open) { open = true; openX = colPx; openY = colMinY; }
                            else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                            if (colMaxY - colMinY > 0.35)
                                DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                            hasCol = false;
                        }
                        DrawVerticalSpan(buf, bmpW, bmpH, rawPx, yLo, yHi, bgra, thickness, dashed, ref dashPhase);
                        open = false;
                        continue;
                    }
                    if (hasCol && col == curCol)
                    {
                        if (yLo < colMinY) colMinY = yLo;
                        if (yHi > colMaxY) colMaxY = yHi;
                        continue;
                    }
                    if (hasCol)
                    {
                        if (!open) { open = true; openX = colPx; openY = colMinY; }
                        else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                        if (colMaxY - colMinY > 0.35)
                        {
                            DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                            openX = colPx; openY = colMaxY;
                        }
                        else
                        {
                            StampPixel(buf, bmpW, bmpH, (int)Math.Round(colPx), (int)Math.Round(colMinY), bgra, thickness);
                            openX = colPx; openY = colMinY;
                        }
                    }
                    hasCol = true;
                    curCol = col;
                    colPx = col + 0.5;
                    colMinY = yLo;
                    colMaxY = yHi;
                    continue;
                }

                if (hasCol)
                {
                    if (!open) { open = true; openX = colPx; openY = colMinY; }
                    else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                    if (colMaxY - colMinY > 0.35)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                        openX = colPx; openY = colMaxY;
                    }
                    else
                    {
                        StampPixel(buf, bmpW, bmpH, (int)Math.Round(colPx), (int)Math.Round(colMinY), bgra, thickness);
                        openX = colPx; openY = colMinY;
                    }
                    hasCol = false;
                    flatX = openX;
                    flatY = openY;
                }

                if (gap)
                {
                    if (hasFlat)
                    {
                        if (open) DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                        hasFlat = false;
                    }
                    open = false;
                    hasLeftBridge = false;
                }
                else if (!open && hasLeftBridge)
                {
                    open = true;
                    openX = leftBridgeX;
                    if (Math.Abs(leftBridgeYMax - leftBridgeYMin) > 0.35)
                    {
                        flatX = leftBridgeX;
                        flatY = leftBridgeYMax;
                        openY = leftBridgeYMax;
                    }
                    else
                    {
                        flatX = leftBridgeX;
                        flatY = leftBridgeYMin;
                        openY = leftBridgeYMin;
                    }
                    hasLeftBridge = false;
                }

                bool isSinglePt = Math.Abs(rawPyMax - rawPyMin) <= 0.35;
                if (!open)
                {
                    if (!isSinglePt)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, rawPx, rawPyMin, rawPyMax, bgra, thickness, dashed, ref dashPhase);
                        openX = rawPx; openY = rawPyMax;
                    }
                    else
                    {
                        StampPixel(buf, bmpW, bmpH, (int)Math.Round(rawPx), (int)Math.Round(rawPyMin), bgra, thickness);
                        openX = rawPx; openY = rawPyMin;
                    }
                    open = true;
                    flatX = openX;
                    flatY = openY;
                    hasFlat = false;
                }
                else if (isSinglePt && !hasBucketSpans && Math.Abs(rawPyMin - flatY) < 1e-4 && rawPx >= flatX)
                {
                    flatX = rawPx;
                    hasFlat = true;
                }
                else
                {
                    if (hasFlat)
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                        openX = flatX; openY = flatY;
                        hasFlat = false;
                    }
                    DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, rawPx, rawPyMin, bgra, thickness, dashed, ref dashPhase);
                    if (!isSinglePt)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, rawPx, rawPyMin, rawPyMax, bgra, thickness, dashed, ref dashPhase);
                        openX = rawPx; openY = rawPyMax;
                    }
                    else
                    {
                        openX = rawPx; openY = rawPyMin;
                    }
                    flatX = openX;
                    flatY = openY;
                }

                if (gap)
                {
                    if (hasFlat)
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
                        hasFlat = false;
                    }
                    open = false;
                }
            }

            if (hasCol)
            {
                if (!open) { open = true; openX = colPx; openY = colMinY; }
                else DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, colPx, colMinY, bgra, thickness, dashed, ref dashPhase);
                if (colMaxY - colMinY > 0.35)
                    DrawVerticalSpan(buf, bmpW, bmpH, colPx, colMinY, colMaxY, bgra, thickness, dashed, ref dashPhase);
                else
                    StampPixel(buf, bmpW, bmpH, (int)Math.Round(colPx), (int)Math.Round(colMinY), bgra, thickness);
                openX = colPx; openY = colMaxY - colMinY > 0.35 ? colMaxY : colMinY;
            }
            if (hasFlat && open)
            {
                DrawSegmentRaster(buf, bmpW, bmpH, openX, openY, flatX, flatY, bgra, thickness, dashed, ref dashPhase);
            }
        }

        private bool RasterizeEnvelopeFromMirror(int[] buf, int bmpW, int bmpH, int bgra, int thickness, bool dashed, int line)
        {
            double left = _xMin;
            double right = _xMax;
            double span = right - left;
            if (span <= 0.0) return false;

            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot;
            double lineSkewSeconds;
            int maxBuckets = Math.Max(128, Math.Min(2048, bmpW * 2));
            double[] bx = null;
            double[] bmin = null;
            double[] bmax = null;
            bool[] bhas = null;
            bool[] bgap = null;
            double[] ptX = null;
            double[] ptY = null;
            int count = 0;
            bool pointMode = false;

            lock (_mirrorGates[line])
            {
                axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                if (!_gridUniform[line] || _gridTotal[line] < 2) return false;
                long total = _gridTotal[line];
                double[] ring = _mirrorY[line];
                if (ring == null || ring.Length < 2) return false;
                int ringLen = ring.Length;
                List<MirrorEpoch> eps = _mirrorEpochs[line];
                int epCount = eps.Count;
                if (epCount == 0) return false;

                long fifo = _gridFifoCap[line] > 0 ? _gridFifoCap[line] : total;
                long minStart = Math.Max(_mirrorStart[line], total - fifo);

                long totalSamples = 0;
                for (int ei = 0; ei < epCount; ei++)
                {
                    MirrorEpoch ep = eps[ei];
                    if (ep.Dx <= 0) continue;
                    long epStart = Math.Max(ep.Start, minStart);
                    long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                    if (epEnd < epStart) continue;
                    long g0, g1;
                    if (!TryGetMirrorIndexRangeLocked(line, ep, left, right, true, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                    if (g0 < epStart) g0 = epStart;
                    if (g1 > epEnd) g1 = epEnd;
                    if (g1 >= g0) totalSamples += (g1 - g0 + 1L);
                }

                if (totalSamples < 2) return false;

                if (totalSamples <= maxBuckets)
                {
                    pointMode = true;
                    int needPts = (int)totalSamples;
                    if (_mirrorPtXScratch.Length < needPts)
                    {
                        int cap = Math.Max(needPts, Math.Max(256, _mirrorPtXScratch.Length * 2));
                        _mirrorPtXScratch = new double[cap];
                        _mirrorPtYScratch = new double[cap];
                    }
                    ptX = _mirrorPtXScratch;
                    ptY = _mirrorPtYScratch;
                    int axisSegmentHint = -1;
                    for (int ei = 0; ei < epCount && count < totalSamples; ei++)
                    {
                        MirrorEpoch ep = eps[ei];
                        if (ep.Dx <= 0) continue;
                        long epStart = Math.Max(ep.Start, minStart);
                        long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                        if (epEnd < epStart) continue;
                        long g0, g1;
                        if (!TryGetMirrorIndexRangeLocked(line, ep, left, right, true, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                        if (g0 < epStart) g0 = epStart;
                        if (g1 > epEnd) g1 = epEnd;
                        if (g1 < g0) continue;
                        for (long g = g0; g <= g1 && count < totalSamples; g++)
                        {
                            int slot = (int)((_mirrorHead[line] + (g - _mirrorStart[line])) % ringLen);
                            ptX[count] = MirrorXLocked(line, g, axisSnapshot, lineSkewSeconds, ref axisSegmentHint);
                            ptY[count] = g == ep.Start && HasGroupCentreTransitionLocked(line, ep.Start)
                                ? double.NaN : ring[slot];
                            count++;
                        }
                    }
                }
                else
                {
                    if (_mirrorBxScratch.Length < maxBuckets)
                    {
                        int cap = Math.Max(maxBuckets, Math.Max(256, _mirrorBxScratch.Length * 2));
                        _mirrorBxScratch = new double[cap];
                        _mirrorBminScratch = new double[cap];
                        _mirrorBmaxScratch = new double[cap];
                        _mirrorBhasScratch = new bool[cap];
                        _mirrorBgapScratch = new bool[cap];
                    }
                    Array.Clear(_mirrorBhasScratch, 0, maxBuckets);
                    Array.Clear(_mirrorBgapScratch, 0, maxBuckets);
                    bx = _mirrorBxScratch;
                    bmin = _mirrorBminScratch;
                    bmax = _mirrorBmaxScratch;
                    bhas = _mirrorBhasScratch;
                    bgap = _mirrorBgapScratch;
                    count = maxBuckets;
                    double invSpan = maxBuckets / span;
                    int filled = 0;

                    for (int ei = 0; ei < epCount; ei++)
                    {
                        MirrorEpoch ep = eps[ei];
                        if (ep.Dx <= 0) continue;
                        long epStart = Math.Max(ep.Start, minStart);
                        long epEnd = Math.Min((ei + 1 < epCount ? eps[ei + 1].Start : total) - 1, total - 1);
                        if (epEnd < epStart) continue;
                        long g0, g1;
                        if (!TryGetMirrorIndexRangeLocked(line, ep, left, right, false, axisSnapshot, lineSkewSeconds, out g0, out g1)) continue;
                        if (g0 < epStart) g0 = epStart;
                        if (g1 > epEnd) g1 = epEnd;
                        if (g1 < g0) continue;
                        FoldMirrorRangeLocked(line, ring, g0, g1, ep, axisSnapshot, lineSkewSeconds,
                            left, invSpan, maxBuckets, bx, bmin, bmax,
                            bhas, bgap, ref filled);
                    }
                    for (int b = 0; b < maxBuckets; b++)
                        if (bgap[b]) bhas[b] = false;
                }
            }

            if (count < 2) return false;
            double xScale = (bmpW - 1.0) / span;
            double yScale = (bmpH - 1.0) / (_yMax - _yMin);
            double hEdge = bmpH - 1.0;
            bool open = false;
            double prevPx = 0.0, prevPy = 0.0;
            int dashPhase = 0;

            if (pointMode)
            {
                for (int i = 0; i < count; i++)
                {
                    double y = ptY[i];
                    if (double.IsNaN(y) || double.IsInfinity(y)) { open = false; continue; }
                    double px = (ptX[i] - _xMin) * xScale;
                    double py = hEdge - (y - _yMin) * yScale;
                    if (!open)
                    {
                        StampPixel(buf, bmpW, bmpH, (int)Math.Round(px), (int)Math.Round(py), bgra, thickness);
                        prevPx = px; prevPy = py;
                        open = true;
                    }
                    else
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, px, py, bgra, thickness, dashed, ref dashPhase);
                        prevPx = px; prevPy = py;
                    }
                }
            }
            else
            {
                for (int b = 0; b < count; b++)
                {
                    if (!bhas[b]) { open = false; continue; }
                    double px = (bx[b] - _xMin) * xScale;
                    double pyMin = hEdge - (bmin[b] - _yMin) * yScale;
                    double pyMax = hEdge - (bmax[b] - _yMin) * yScale;
                    if (!open)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, px, pyMin, pyMax, bgra, thickness, dashed, ref dashPhase);
                        prevPx = px;
                        prevPy = Math.Abs(pyMax - pyMin) > 0.35 ? pyMax : pyMin;
                        open = true;
                    }
                    else
                    {
                        DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, px, pyMin, bgra, thickness, dashed, ref dashPhase);
                        if (Math.Abs(pyMax - pyMin) > 0.35)
                        {
                            DrawVerticalSpan(buf, bmpW, bmpH, px, pyMin, pyMax, bgra, thickness, dashed, ref dashPhase);
                            prevPy = pyMax;
                        }
                        else
                        {
                            prevPy = pyMin;
                        }
                        prevPx = px;
                    }
                }
            }
            return true;
        }

        private void RasterizeParametricLine(int[] buf, int bmpW, int bmpH, int bgra, int thickness, bool dashed,
            double[] xs, double[] ys, int explicitCount = -1)
        {
            if (xs == null || ys == null) return;
            int maxLen = Math.Min(xs.Length, ys.Length);
            int n = explicitCount >= 0 ? Math.Min(explicitCount, maxLen) : maxLen;
            if (n < 2) return;

            double xScale = (bmpW - 1.0) / (_xMax - _xMin);
            double yScale = (bmpH - 1.0) / (_yMax - _yMin);
            double hEdge = bmpH - 1.0;

            bool open = false;
            double prevPx = 0.0, prevPy = 0.0;
            int dashPhase = 0;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i], y = ys[i];
                if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y))
                {
                    open = false;
                    continue;
                }
                double px = (x - _xMin) * xScale;
                double py = hEdge - (y - _yMin) * yScale;
                if (!open)
                {
                    StampPixel(buf, bmpW, bmpH, (int)Math.Round(px), (int)Math.Round(py), bgra, thickness);
                    prevPx = px; prevPy = py;
                    open = true;
                }
                else
                {
                    DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, px, py, bgra, thickness, dashed, ref dashPhase);
                    prevPx = px; prevPy = py;
                }
            }
        }

        private void DrawRegionMarkers(DrawingContext dc, Rect plot)
        {
            int count = Math.Min(_regionStarts.Length, _regionEnds.Length);
            if (count <= 0) return;
            dc.PushClip(GetPlotClip(plot));
            for (int i = 0; i < count; i++)
            {
                double x0 = XToScreen(_regionStarts[i], plot);
                double x1 = XToScreen(_regionEnds[i], plot);
                if (x1 < x0) { double tmp = x0; x0 = x1; x1 = tmp; }
                double w = Math.Max(2.0, x1 - x0);
                var rect = new Rect(x0, plot.Top, w, plot.Height);
                dc.DrawRectangle(RegionFillBrush, RegionBorderPen, rect);
                if (i < _regionLabels.Length && !string.IsNullOrEmpty(_regionLabels[i]))
                {
                    var ft = MakeText(_regionLabels[i], 9.5, MarkerBrush, true);
                    dc.DrawText(ft, new Point(Math.Max(plot.Left + 2, x0 + 3), plot.Top + 3));
                }
            }
            dc.Pop();
        }

        private void DrawGuidesAndMarkers(DrawingContext dc, Rect plot)
        {
            dc.PushClip(GetPlotClip(plot));
            if (_showTrigTimeGuide && _trigTimeGuideX >= _xMin && _trigTimeGuideX <= _xMax)
            {
                double tx = XToScreen(_trigTimeGuideX, plot);
                dc.DrawLine(GuidePen, new Point(tx, plot.Top), new Point(tx, plot.Bottom));
                if (!string.IsNullOrEmpty(_trigTimeGuideLabel))
                {
                    var ft = MakeText(_trigTimeGuideLabel, 9.5, GuideTextBrush, true);
                    double lx = Math.Min(plot.Right - ft.Width - 4, Math.Max(plot.Left + 4, tx + 4));
                    dc.DrawText(ft, new Point(lx, plot.Top + 3));
                }
            }
            for (int i = 0; i < _guideYs.Length; i++)
            {
                double gy = YToScreen(_guideYs[i], plot);
                dc.DrawLine(GuidePen, new Point(plot.Left, gy), new Point(plot.Right, gy));
                if (i < _guideLabels.Length && !string.IsNullOrEmpty(_guideLabels[i]))
                {
                    var ft = MakeText(_guideLabels[i], 9.5, GuideTextBrush, true);
                    bool above = i < _guideLabelAbove.Length && _guideLabelAbove[i];
                    double ty = above ? Math.Max(plot.Top + 2, gy - ft.Height - 2) : Math.Min(plot.Bottom - ft.Height - 2, gy + 2);
                    dc.DrawText(ft, new Point(plot.Left + 6, ty));
                }
            }

            FormattedText defaultDownArrow = null;
            foreach (PointMarkerGroup grp in _pointMarkers.Values)
            {
                if (grp.Times == null) continue;
                double lastDrawnMx = double.NegativeInfinity;
                for (int i = 0; i < grp.Times.Length; i++)
                {
                    double mx = XToScreen(grp.Times[i], plot);
                    if (mx < plot.Left - 8 || mx > plot.Right + 8) continue;
                    // Pixel-dedupe (~4 px minimum spacing) so thousands of triggers
                    // in a wide capture stay crystal-clear and sub-millisecond to render.
                    if (mx >= lastDrawnMx && mx - lastDrawnMx < 4.0) continue;
                    lastDrawnMx = mx;
                    dc.DrawLine(MarkerLinePen, new Point(mx, plot.Top), new Point(mx, plot.Bottom));
                    string lbl = (grp.Labels != null && i < grp.Labels.Length && !string.IsNullOrEmpty(grp.Labels[i]))
                        ? grp.Labels[i] : "\u25BC";
                    FormattedText ft;
                    if (lbl == "\u25B2" || lbl == "\u25BC")
                    {
                        if (defaultDownArrow == null) defaultDownArrow = MakeText("\u25BC", 10.5, MarkerBrush, true);
                        ft = defaultDownArrow;
                    }
                    else
                    {
                        ft = MakeText(lbl, 10.5, MarkerBrush, true);
                    }
                    dc.DrawText(ft, new Point(mx - ft.Width * 0.5, plot.Top + 1.0));
                }
            }
            dc.Pop();
        }

        private void EnsureCursorLabelCache(double dpi)
        {
            if (_cachedCursorTextDpi == dpi && _cachedCursorTextA != null) return;
            _cachedCursorTextDpi = dpi;
            _cachedCursorTextA = new FormattedText("A", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, CursorXPen.Brush, dpi);
            _cachedCursorTextB = new FormattedText("B", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, CursorXPen.Brush, dpi);
            _cachedCursorTextC = new FormattedText("C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, CursorYPen.Brush, dpi);
            _cachedCursorTextD = new FormattedText("D", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, CursorYPen.Brush, dpi);
        }

        private void DrawCursors(DrawingContext dc, Rect plot)
        {
            dc.PushClip(GetPlotClip(plot));
            EnsureCachedDpi();
            if (_showVertCursors)
            {
                EnsureCursorLabelCache(_cachedPixelsPerDip);
                double ax = XToScreen(_cursorA, plot);
                double bx = XToScreen(_cursorB, plot);
                dc.DrawLine(CursorXPen, new Point(ax, plot.Top), new Point(ax, plot.Bottom));
                dc.DrawLine(CursorXPen, new Point(bx, plot.Top), new Point(bx, plot.Bottom));
                dc.DrawText(_cachedCursorTextA, new Point(ax + 3, plot.Top + 2));
                dc.DrawText(_cachedCursorTextB, new Point(bx + 3, plot.Top + 2));
            }
            if (_showHorizCursors)
            {
                EnsureCursorLabelCache(_cachedPixelsPerDip);
                double cy = YToScreen(_cursorC, plot);
                double dy = YToScreen(_cursorD, plot);
                dc.DrawLine(CursorYPen, new Point(plot.Left, cy), new Point(plot.Right, cy));
                dc.DrawLine(CursorYPen, new Point(plot.Left, dy), new Point(plot.Right, dy));
                dc.DrawText(_cachedCursorTextC, new Point(plot.Right - 14, cy - 14));
                dc.DrawText(_cachedCursorTextD, new Point(plot.Right - 14, dy - 14));
            }
            if (_boxZooming)
            {
                double bx0 = Math.Max(plot.Left, Math.Min(_boxStartPt.X, _boxCurrentPt.X));
                double bx1 = Math.Min(plot.Right, Math.Max(_boxStartPt.X, _boxCurrentPt.X));
                double by0 = Math.Max(plot.Top, Math.Min(_boxStartPt.Y, _boxCurrentPt.Y));
                double by1 = Math.Min(plot.Bottom, Math.Max(_boxStartPt.Y, _boxCurrentPt.Y));
                if (bx1 - bx0 > 2 && by1 - by0 > 2)
                {
                    var zRect = new Rect(bx0, by0, bx1 - bx0, by1 - by0);
                    dc.DrawRectangle(ZoomBoxFill, ZoomBoxPen, zRect);
                    double zxSpan = Math.Abs(ScreenToX(bx1, plot) - ScreenToX(bx0, plot));
                    var zLbl = MakeText("Zoom " + FormatTick(zxSpan, _xTickStyle), 10, OverviewHandleBrush, true);
                    dc.DrawText(zLbl, new Point(bx0 + 4, Math.Max(plot.Top + 2, by0 - 15)));
                }
            }
            dc.Pop();
        }

        private void DrawAxes(DrawingContext dc, Rect plot, double width, double height)
        {
            EnsureCachedDpi();
            double dpi = _cachedPixelsPerDip;
            bool dpiChanged = dpi != _cachedAxisDpi;
            bool yTicksValid = !dpiChanged
                && _yMin == _cachedYTickMin
                && _yMax == _cachedYTickMax
                && _yTickStyle == _cachedYTickStyle
                && _cachedYTickTexts[0] != null;
            bool xTicksValid = !dpiChanged
                && _xMin == _cachedXTickMin
                && _xMax == _cachedXTickMax
                && _xTickStyle == _cachedXTickStyle
                && _cachedXTickTexts[0] != null;
            if (dpiChanged)
            {
                _cachedAxisDpi = dpi;
                _cachedXTitleText = null;
                _cachedYTitleText = null;
            }
            if (!yTicksValid)
            {
                _cachedYTickMin = _yMin;
                _cachedYTickMax = _yMax;
                _cachedYTickStyle = _yTickStyle;
                for (int j = 0; j <= 4; j++)
                {
                    double yv = _yMin + (_yMax - _yMin) * (j / 4.0);
                    _cachedYTickTexts[j] = new FormattedText(FormatTick(yv, _yTickStyle) ?? "",
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoFont, 9.5, DimBrush, dpi);
                }
            }
            if (!xTicksValid)
            {
                _cachedXTickMin = _xMin;
                _cachedXTickMax = _xMax;
                _cachedXTickStyle = _xTickStyle;
                for (int i = 0; i <= 5; i++)
                {
                    double xv = _xMin + (_xMax - _xMin) * (i / 5.0);
                    _cachedXTickTexts[i] = new FormattedText(FormatTick(xv, _xTickStyle) ?? "",
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoFont, 9.5, DimBrush, dpi);
                }
            }

            for (int i = 0; i <= 5; i++)
            {
                double frac = i / 5.0;
                var ft = _cachedXTickTexts[i];
                double tx = Math.Max(plot.Left, Math.Min(plot.Right - ft.Width, plot.Left + frac * plot.Width - ft.Width * 0.5));
                dc.DrawText(ft, new Point(tx, plot.Bottom + 3));
            }
            for (int j = 0; j <= 4; j++)
            {
                double frac = j / 4.0;
                var ft = _cachedYTickTexts[j];
                double ty = plot.Bottom - frac * plot.Height - ft.Height * 0.5;
                dc.DrawText(ft, new Point(Math.Max(2, plot.Left - ft.Width - 5), ty));
            }

            if (!string.IsNullOrEmpty(_xTitle))
            {
                if (_cachedXTitleText == null || _cachedXTitleStr != _xTitle)
                {
                    _cachedXTitleStr = _xTitle;
                    _cachedXTitleText = new FormattedText(_xTitle,
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, TextBrush, dpi);
                }
                dc.DrawText(_cachedXTitleText, new Point(plot.Left + (plot.Width - _cachedXTitleText.Width) * 0.5, height - _cachedXTitleText.Height - 1));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                if (_cachedYTitleText == null || _cachedYTitleStr != _yTitle)
                {
                    _cachedYTitleStr = _yTitle;
                    _cachedYTitleText = new FormattedText(_yTitle,
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFont, 10, TextBrush, dpi);
                }
                double midY = plot.Top + plot.Height * 0.5;
                if (_cachedYTitleTransform == null || _cachedYTitleMidY != midY)
                {
                    _cachedYTitleMidY = midY;
                    var rt = new RotateTransform(-90, 12, midY);
                    rt.Freeze();
                    _cachedYTitleTransform = rt;
                }
                dc.PushTransform(_cachedYTitleTransform);
                dc.DrawText(_cachedYTitleText, new Point(12 - _cachedYTitleText.Width * 0.5, midY - _cachedYTitleText.Height * 0.5));
                dc.Pop();
            }
        }

        private Rect OverviewPlotRect(double width, double height)
        {
            return new Rect(6, 14, Math.Max(16, width - 12), Math.Max(16, height - 20));
        }

        private void GetOverviewXBounds(out double dMin, out double dMax)
        {
            if (!TryGetFullXSpan(out dMin, out dMax))
            {
                dMin = _xMin;
                dMax = _xMax;
            }
            if (dMax <= dMin) dMax = dMin + 1e-6;
        }

        private static void RasterizeOverviewBuckets(int[] buf, int bmpW, int bmpH, int bgra, int thickness, bool dashed,
            OverviewSummary buckets, bool uniform, double x0, double dx,
            double dMin, double xSpan, double yMin, double ySpan)
        {
            if (buckets == null || buckets.Count <= 0 || xSpan <= 0.0 || ySpan <= 0.0) return;
            double xScale = (bmpW - 1.0) / xSpan;
            double yScale = (bmpH - 1.0) / ySpan;
            double hEdge = bmpH - 1.0;

            bool open = false;
            double prevPx = 0.0, prevPy = 0.0;
            int dashPhase = 0;

            for (int b = 0; b < buckets.Count; b++)
            {
                if (!buckets.Has[b])
                {
                    if (!buckets.EmptyKeepsPath) open = false;
                    continue;
                }
                if (buckets.Gap[b] && !buckets.GapCutsPath) { open = false; continue; }
                double xv = uniform ? x0 + buckets.Index[b] * dx : buckets.Index[b];
                if (double.IsNaN(xv) || double.IsInfinity(xv)) { open = false; continue; }
                double sx = (xv - dMin) * xScale;
                double lowY = hEdge - (buckets.Min[b] - yMin) * yScale;
                double highY = hEdge - (buckets.Max[b] - yMin) * yScale;
                if (lowY < 0.0) lowY = 0.0; else if (lowY > hEdge) lowY = hEdge;
                if (highY < 0.0) highY = 0.0; else if (highY > hEdge) highY = hEdge;

                if (!open)
                {
                    DrawVerticalSpan(buf, bmpW, bmpH, sx, lowY, highY, bgra, thickness, dashed, ref dashPhase);
                    prevPx = sx;
                    prevPy = Math.Abs(highY - lowY) > 0.35 ? highY : lowY;
                    open = true;
                }
                else
                {
                    DrawSegmentRaster(buf, bmpW, bmpH, prevPx, prevPy, sx, lowY, bgra, thickness, dashed, ref dashPhase);
                    if (Math.Abs(highY - lowY) > 0.35)
                    {
                        DrawVerticalSpan(buf, bmpW, bmpH, sx, lowY, highY, bgra, thickness, dashed, ref dashPhase);
                        prevPy = highY;
                    }
                    else
                    {
                        prevPy = lowY;
                    }
                    prevPx = sx;
                }
                if (buckets.Gap[b]) open = false;
            }
        }

        internal OverviewSummary BuildRollingOverview(int line, double dMin, double xSpan, int requestedCols)
        {
            CheckLine(line);
            lock (_mirrorGates[line])
            {
                double[] ring = _mirrorY[line];
                if (!_gridUniform[line] || ring == null || ring.Length < 2
                    || _mirrorEpochs[line].Count == 0 || !(xSpan > 0)
                    || double.IsInfinity(xSpan)) return null;
                long total = _gridTotal[line];
                long fifo = _gridFifoCap[line] > 0 ? _gridFifoCap[line] : total;
                long lo = Math.Max(Math.Max(_mirrorStart[line], total - fifo),
                    _mirrorEpochs[line][0].Start);
                long hi = total - 1;
                if (hi <= lo) return null;
                int cols = Math.Max(32, Math.Min(320, requestedCols));
                var summary = new OverviewSummary {
                    Index = new double[cols], Min = new double[cols], Max = new double[cols],
                    Has = new bool[cols], Gap = new bool[cols]
                };
                int filled = 0;
                double invSpan = cols / xSpan;
                for (int b = 0; b < cols; b++) summary.Index[b] = dMin + (b + 0.5) / invSpan;
                Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[line].GetSnapshot();
                double lineSkewSeconds = _lineSkewSeconds[line] - _lineGroupCentreSeconds[line];
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                for (int e = 0; e < epochs.Count; e++)
                {
                    MirrorEpoch ep = epochs[e];
                    if (!(ep.Dx > 0)) continue;
                    long first = Math.Max(lo, ep.Start);
                    long last = Math.Min(hi, (e + 1 < epochs.Count ? epochs[e + 1].Start : total) - 1);
                    if (last < first) continue;
                    FoldMirrorRangeLocked(line, ring, first, last, ep, axisSnapshot, lineSkewSeconds, dMin, invSpan, cols,
                        summary.Index, summary.Min, summary.Max, summary.Has, summary.Gap,
                        ref filled);
                }
                for (int b = 0; b < cols; b++)
                    if (summary.Gap[b]) summary.Has[b] = false;
                return summary;
            }
        }

        private OverviewSummary ParametricOverview(int line)
        {
            LineRenderState lr = _renderLines[line];
            if (lr.ParamX == null || lr.ParamY == null) return null;
            int len = Math.Min(lr.ParamX.Length, lr.ParamY.Length);
            int n = lr.ParamCount >= 0 ? Math.Min(lr.ParamCount, len) : len;
            if (n == 0) return null;
            if (lr.StaticOverview != null
                && object.ReferenceEquals(lr.OverviewSourceX, lr.ParamX)
                && object.ReferenceEquals(lr.OverviewSourceY, lr.ParamY)
                && lr.OverviewSourceCount == n) return lr.StaticOverview;
            lr.StaticOverview = lr.TimeAxisSkew
                ? BuildTimeAxisOverview(lr.ParamX, lr.ParamY)
                : BuildXyOverview(lr.ParamX, lr.ParamY, n);
            lr.OverviewSourceX = lr.ParamX;
            lr.OverviewSourceY = lr.ParamY;
            lr.OverviewSourceCount = n;
            return lr.StaticOverview;
        }

        private void RenderOverview(DrawingContext dc, double width, double height)
        {
            long t0 = Stopwatch.GetTimestamp();
            if (width <= 2 || height <= 2) return;
            dc.DrawRectangle(BgBrush, null, new Rect(0, 0, width, height));
            Rect r = OverviewPlotRect(width, height);

            // Subtle baseline at Y=0 or vertical center
            double zeroY = r.Bottom - ((0.0 - _yMin) / Math.Max(1e-9, _yMax - _yMin)) * r.Height;
            if (zeroY >= r.Top && zeroY <= r.Bottom)
            {
                dc.DrawLine(ZeroPen, new Point(r.Left, zeroY), new Point(r.Right, zeroY));
            }

            double dMin, dMax;
            GetOverviewXBounds(out dMin, out dMax);
            double xSpanFull = dMax - dMin;
            double ySpanFull = Math.Max(1e-9, _yMax - _yMin);

            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            int ovW = Math.Max(16, (int)Math.Ceiling(r.Width * dpi.DpiScaleX));
            int ovH = Math.Max(16, (int)Math.Ceiling(r.Height * dpi.DpiScaleY));
            if (_ovBitmap == null || _ovBmpW != ovW || _ovBmpH != ovH)
            {
                _ovBmpW = ovW;
                _ovBmpH = ovH;
                _ovPixels = new int[ovW * ovH];
                _ovBitmap = new WriteableBitmap(
                    ovW, ovH,
                    96.0 * dpi.DpiScaleX, 96.0 * dpi.DpiScaleY,
                    PixelFormats.Bgra32, null);
                RenderOptions.SetBitmapScalingMode(_overviewSurface, BitmapScalingMode.NearestNeighbor);
            }
            Array.Clear(_ovPixels, 0, ovW * ovH);

            // Rasterize overview envelope across all visible lines into reusable WriteableBitmap
            for (int line = 0; line < LineCount; line++)
            {
                LineRenderState lr = _renderLines[line];
                if (!lr.Visible) continue;
                int bgra = GetLineBgra(line);
                int thickness = 1;
                bool dashed = IsLineDashed(line);

                if (lr.Kind == LineKind.RollingEnvelope)
                {
                    if (lr.BucketDirectPlanar && lr.DirectOverview != null && lr.DirectOverviewCount > 0)
                    {
                        RasterizeOverviewBuckets(_ovPixels, ovW, ovH, bgra, thickness, dashed, lr.DirectOverview,
                            false, 0, 0, dMin, xSpanFull, _yMin, ySpanFull);
                    }
                    else
                    {
                        OverviewSummary summary = BuildRollingOverview(line, dMin, xSpanFull, (int)r.Width);
                        if (summary != null)
                        {
                            RasterizeOverviewBuckets(_ovPixels, ovW, ovH, bgra, thickness, dashed, summary,
                                false, 0, 0, dMin, xSpanFull, _yMin, ySpanFull);
                        }
                    }
                }
                else if (lr.Kind == LineKind.UniformStatic && lr.StaticOverview != null
                    && lr.StaticOverview.Count > 1 && lr.StaticDx > 0)
                {
                    RasterizeOverviewBuckets(_ovPixels, ovW, ovH, bgra, thickness, dashed, lr.StaticOverview,
                        true, lr.StaticX0, lr.StaticDx, dMin, xSpanFull, _yMin, ySpanFull);
                }
                else if (lr.Kind == LineKind.Parametric && ParametricOverview(line) != null
                    && lr.StaticOverview.Count > 1)
                {
                    RasterizeOverviewBuckets(_ovPixels, ovW, ovH, bgra, thickness, dashed, lr.StaticOverview,
                        false, 0, 0, dMin, xSpanFull, _yMin, ySpanFull);
                }
            }

            _ovBitmap.WritePixels(new Int32Rect(0, 0, ovW, ovH), _ovPixels, ovW * 4, 0);
            dc.DrawImage(_ovBitmap, r);
            DrawHistoryBands(dc,r,dMin,dMin+xSpanFull);

            // Viewport highlight + dimmed outer scrims + left/right drag handles
            double vx0 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMin - dMin) / xSpanFull)) * r.Width;
            double vx1 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMax - dMin) / xSpanFull)) * r.Width;
            if (vx1 < vx0 + 6.0)
            {
                double mid = 0.5 * (vx0 + vx1);
                vx0 = Math.Max(r.Left, mid - 3.0);
                vx1 = Math.Min(r.Right, mid + 3.0);
            }

            if (vx0 > r.Left)
            {
                dc.DrawRectangle(OverviewScrimBrush, null, new Rect(r.Left, r.Top, vx0 - r.Left, r.Height));
            }
            if (vx1 < r.Right)
            {
                dc.DrawRectangle(OverviewScrimBrush, null, new Rect(vx1, r.Top, r.Right - vx1, r.Height));
            }

            var winRect = new Rect(vx0, r.Top, Math.Max(4.0, vx1 - vx0), r.Height);
            dc.DrawRectangle(OverviewWindowFill, OverviewWindowPen, winRect);

            // Left & right resize grip handles
            double gripH = Math.Min(22.0, Math.Max(10.0, r.Height * 0.45));
            double gripY = r.Top + (r.Height - gripH) * 0.5;
            dc.DrawRoundedRectangle(OverviewHandleBrush, null, new Rect(vx0 - 2.0, gripY, 4.0, gripH), 1.5, 1.5);
            dc.DrawRoundedRectangle(OverviewHandleBrush, null, new Rect(vx1 - 2.0, gripY, 4.0, gripH), 1.5, 1.5);

            // Window span readout top-right
            var spanLabel = MakeText("View: " + FormatTick(_xMax - _xMin, _xTickStyle), 9, TextBrush, true);
            dc.DrawText(spanLabel, new Point(Math.Max(6, width - spanLabel.Width - 8), 2));
            double ovMs = 1000.0 * (Stopwatch.GetTimestamp() - t0) / Stopwatch.Frequency;
            if (ovMs > _overviewMaxMs) _overviewMaxMs = ovMs;
        }

        // =====================================================================
        // Interactive Overview Mouse Navigation (Pan, Resize-Zoom, Jump, Wheel)
        // =====================================================================

        private double OverviewScreenToX(double sx, Rect r, double dMin, double dMax)
        {
            double frac = (sx - r.Left) / Math.Max(1.0, r.Width);
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            return dMin + frac * (dMax - dMin);
        }

        private void OnOverviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            Rect r = OverviewPlotRect(_overviewSurface.ActualWidth, _overviewSurface.ActualHeight);
            if (r.IsEmpty) return;

            if (e.ClickCount >= 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }

            double dMin, dMax;
            GetOverviewXBounds(out dMin, out dMax);
            double spanFull = dMax - dMin;
            double mx = e.GetPosition(_overviewSurface).X;
            double xClick = OverviewScreenToX(mx, r, dMin, dMax);

            double vx0 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMin - dMin) / spanFull)) * r.Width;
            double vx1 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMax - dMin) / spanFull)) * r.Width;

            if (Math.Abs(mx - vx0) <= 8.0)
            {
                _ovDragKind = OverviewDragKind.ResizeLeft;
            }
            else if (Math.Abs(mx - vx1) <= 8.0)
            {
                _ovDragKind = OverviewDragKind.ResizeRight;
            }
            else if (mx >= vx0 && mx <= vx1)
            {
                _ovDragKind = OverviewDragKind.Pan;
            }
            else
            {
                // Jump viewport centered on clicked point, then continue panning
                double curW = Math.Max(1e-12, _xMax - _xMin);
                double nextMin = Math.Max(dMin, Math.Min(dMax - curW, xClick - 0.5 * curW));
                _xMin = nextMin;
                _xMax = nextMin + curW;
                _userZoomed = true;
                _ovDragKind = OverviewDragKind.Pan;
                InvalidateTraces();
                NotifyUserViewChanged();
            }

            _ovGrabX = xClick;
            _ovGrabXMin = _xMin;
            _ovGrabXMax = _xMax;
            _overviewSurface.CaptureMouse();
            e.Handled = true;
        }

        private void OnOverviewMouseMove(object sender, MouseEventArgs e)
        {
            Rect r = OverviewPlotRect(_overviewSurface.ActualWidth, _overviewSurface.ActualHeight);
            if (r.IsEmpty) return;

            double dMin, dMax;
            GetOverviewXBounds(out dMin, out dMax);
            double spanFull = dMax - dMin;
            double mx = e.GetPosition(_overviewSurface).X;

            if (_ovDragKind == OverviewDragKind.None)
            {
                double vx0 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMin - dMin) / spanFull)) * r.Width;
                double vx1 = r.Left + Math.Max(0.0, Math.Min(1.0, (_xMax - dMin) / spanFull)) * r.Width;
                if (Math.Abs(mx - vx0) <= 8.0 || Math.Abs(mx - vx1) <= 8.0)
                    _overviewSurface.Cursor = Cursors.SizeWE;
                else if (mx >= vx0 && mx <= vx1)
                    _overviewSurface.Cursor = Cursors.SizeAll;
                else
                    _overviewSurface.Cursor = Cursors.Hand;
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _ovDragKind = OverviewDragKind.None;
                _overviewSurface.ReleaseMouseCapture();
                return;
            }

            double xCur = OverviewScreenToX(mx, r, dMin, dMax);
            double minWindow = Math.Max(1e-9, spanFull * 1e-4);

            if (_ovDragKind == OverviewDragKind.Pan)
            {
                double w = Math.Max(minWindow, _ovGrabXMax - _ovGrabXMin);
                double delta = xCur - _ovGrabX;
                double nextMin = _ovGrabXMin + delta;
                if (nextMin < dMin) nextMin = dMin;
                if (nextMin + w > dMax) nextMin = Math.Max(dMin, dMax - w);
                _xMin = nextMin;
                _xMax = nextMin + w;
            }
            else if (_ovDragKind == OverviewDragKind.ResizeLeft)
            {
                double nextMin = Math.Max(dMin, Math.Min(_ovGrabXMax - minWindow, xCur));
                _xMin = nextMin;
                _xMax = _ovGrabXMax;
            }
            else if (_ovDragKind == OverviewDragKind.ResizeRight)
            {
                double nextMax = Math.Min(dMax, Math.Max(_ovGrabXMin + minWindow, xCur));
                _xMin = _ovGrabXMin;
                _xMax = nextMax;
            }

            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
            e.Handled = true;
        }

        private void OnOverviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_ovDragKind == OverviewDragKind.None) return;
            _ovDragKind = OverviewDragKind.None;
            _overviewSurface.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnOverviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            Rect r = OverviewPlotRect(_overviewSurface.ActualWidth, _overviewSurface.ActualHeight);
            if (r.IsEmpty) return;

            double dMin, dMax;
            GetOverviewXBounds(out dMin, out dMax);
            double xAnchor = OverviewScreenToX(e.GetPosition(_overviewSurface).X, r, dMin, dMax);
            double factor = e.Delta > 0 ? 0.78 : 1.28;
            double nextMin = xAnchor - (xAnchor - _xMin) * factor;
            double nextMax = xAnchor + (_xMax - xAnchor) * factor;

            if (e.Delta < 0)
            {
                if (nextMin < dMin) nextMin = dMin;
                if (nextMax > dMax) nextMax = dMax;
            }
            if (nextMax - nextMin < Math.Max(1e-9, (dMax - dMin) * 1e-4)) return;

            _xMin = nextMin;
            _xMax = nextMax;
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
            e.Handled = true;
        }

        // =====================================================================
        // Mouse Zoom / Pan / Drag-Zoom / Cursor Interaction
        // (Matches NativeChartSurface / Logic standard:
        //  Left-drag = Pan; Right-drag or Ctrl+Left-drag = smooth 2D Zoom;
        //  Left-drag on X/Y axis margin = 1D Zoom; Shift+Left-drag = Box Zoom)
        // =====================================================================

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

        private void RaiseFreehand(Point pt, Rect plot, bool isStart)
        {
            var handler = FreehandEdit;
            if (handler == null) return;
            double cx = Math.Max(plot.Left, Math.Min(plot.Right, pt.X));
            double cy = Math.Max(plot.Top, Math.Min(plot.Bottom, pt.Y));
            double t = ScreenToX(cx, plot);
            double v = ScreenToY(cy, plot);
            handler(this, new Enf.OcsFFT.Charting.Views.FreehandEditEventArgs
            {
                TimeSec = t,
                Value = v,
                IsStrokeStart = isStart
            });
        }

        private void OnPlotMouseDown(object sender, MouseButtonEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);

            if (_editMode && plot.Contains(pt) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                _freehandDrawing = true;
                _plotSurface.CaptureMouse();
                RaiseFreehand(pt, plot, true);
                e.Handled = true;
                return;
            }

            if (e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && plot.Contains(pt))
            {
                _boxZooming = true;
                _boxStartPt = pt;
                _boxCurrentPt = pt;
                _plotSurface.CaptureMouse();
                e.Handled = true;
                return;
            }

            // Hit-test cursors first
            if (_showVertCursors)
            {
                double ax = XToScreen(_cursorA, plot);
                double bx = XToScreen(_cursorB, plot);
                if (Math.Abs(pt.X - ax) <= 8) { _dragCursor = 1; _plotSurface.CaptureMouse(); e.Handled = true; return; }
                if (Math.Abs(pt.X - bx) <= 8) { _dragCursor = 2; _plotSurface.CaptureMouse(); e.Handled = true; return; }
            }
            if (_showHorizCursors)
            {
                double cy = YToScreen(_cursorC, plot);
                double dy = YToScreen(_cursorD, plot);
                if (Math.Abs(pt.Y - cy) <= 8) { _dragCursor = 3; _plotSurface.CaptureMouse(); e.Handled = true; return; }
                if (Math.Abs(pt.Y - dy) <= 8) { _dragCursor = 4; _plotSurface.CaptureMouse(); e.Handled = true; return; }
            }

            // Ctrl + Left-drag inside plot => smooth 2D drag zoom around anchor
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && plot.Contains(pt))
            {
                StartDragZoom(pt, plot, 3);
                e.Handled = true;
                return;
            }

            // Left-drag on X axis margin => smooth 1D X zoom
            if (pt.Y > plot.Bottom && pt.X >= plot.Left && pt.X <= plot.Right)
            {
                StartDragZoom(pt, plot, 1);
                e.Handled = true;
                return;
            }

            // Left-drag on Y axis margin => smooth 1D Y zoom
            if (pt.X < plot.Left && pt.Y >= plot.Top && pt.Y <= plot.Bottom)
            {
                StartDragZoom(pt, plot, 2);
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

        private void OnPlotMouseMove(object sender, MouseEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);

            if (_freehandDrawing)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    _freehandDrawing = false;
                    _plotSurface.ReleaseMouseCapture();
                    return;
                }
                RaiseFreehand(pt, plot, false);
                e.Handled = true;
                return;
            }

            if (_boxZooming)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    _boxZooming = false;
                    _plotSurface.ReleaseMouseCapture();
                    InvalidateOverlays();
                    return;
                }
                _boxCurrentPt = pt;
                InvalidateOverlays();
                return;
            }

            if (_dragZooming)
            {
                if (e.RightButton != MouseButtonState.Pressed && e.LeftButton != MouseButtonState.Pressed)
                {
                    _dragZooming = false;
                    _plotSurface.ReleaseMouseCapture();
                    return;
                }
                double dx = pt.X - _panStartPt.X;
                double dy = pt.Y - _panStartPt.Y;
                if ((_dragZoomAxisMask & 1) != 0)
                {
                    double factorX = Math.Exp(-dx / 240.0);
                    if (factorX < 0.005) factorX = 0.005;
                    if (factorX > 200.0) factorX = 200.0;
                    _xMin = _dragZoomAnchorX - (_dragZoomAnchorX - _panStartXMin) * factorX;
                    _xMax = _dragZoomAnchorX + (_panStartXMax - _dragZoomAnchorX) * factorX;
                }
                if ((_dragZoomAxisMask & 2) != 0)
                {
                    double factorY = Math.Exp(dy / 240.0);
                    if (factorY < 0.005) factorY = 0.005;
                    if (factorY > 200.0) factorY = 200.0;
                    _yMin = _dragZoomAnchorY - (_dragZoomAnchorY - _panStartYMin) * factorY;
                    _yMax = _dragZoomAnchorY + (_panStartYMax - _dragZoomAnchorY) * factorY;
                }
                _userZoomed = true;
                InvalidateTraces();
                NotifyUserViewChanged();
                return;
            }

            if (_dragCursor != 0)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    _dragCursor = 0;
                    _plotSurface.ReleaseMouseCapture();
                    return;
                }
                if (_dragCursor == 1) _cursorA = ScreenToX(pt.X, plot);
                else if (_dragCursor == 2) _cursorB = ScreenToX(pt.X, plot);
                else if (_dragCursor == 3) _cursorC = ScreenToY(pt.Y, plot);
                else if (_dragCursor == 4) _cursorD = ScreenToY(pt.Y, plot);
                InvalidateOverlays();
                EventHandler cm = CursorMoved;
                if (cm != null) cm(this, EventArgs.Empty);
                return;
            }

            if (_panning)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    _panning = false;
                    _plotSurface.ReleaseMouseCapture();
                    return;
                }
                double dxFrac = (pt.X - _panStartPt.X) / plot.Width;
                double dyFrac = (pt.Y - _panStartPt.Y) / plot.Height;
                double xSpan = _panStartXMax - _panStartXMin;
                double ySpan = _panStartYMax - _panStartYMin;
                _xMin = _panStartXMin - dxFrac * xSpan;
                _xMax = _panStartXMax - dxFrac * xSpan;
                _yMin = _panStartYMin + dyFrac * ySpan;
                _yMax = _panStartYMax + dyFrac * ySpan;
                _userZoomed = true;
                InvalidateTraces();
                NotifyUserViewChanged();
                return;
            }

            if (_showVertCursors)
            {
                double ax = XToScreen(_cursorA, plot);
                double bx = XToScreen(_cursorB, plot);
                if (Math.Abs(pt.X - ax) <= 8 || Math.Abs(pt.X - bx) <= 8)
                {
                    _plotSurface.Cursor = Cursors.SizeWE;
                    return;
                }
            }
            if (_showHorizCursors)
            {
                double cy = YToScreen(_cursorC, plot);
                double dy = YToScreen(_cursorD, plot);
                if (Math.Abs(pt.Y - cy) <= 8 || Math.Abs(pt.Y - dy) <= 8)
                {
                    _plotSurface.Cursor = Cursors.SizeNS;
                    return;
                }
            }
            if (pt.Y > plot.Bottom && pt.X >= plot.Left && pt.X <= plot.Right)
            {
                _plotSurface.Cursor = Cursors.SizeWE;
                return;
            }
            if (pt.X < plot.Left && pt.Y >= plot.Top && pt.Y <= plot.Bottom)
            {
                _plotSurface.Cursor = Cursors.SizeNS;
                return;
            }
            _plotSurface.Cursor = _editMode
                ? Cursors.Pen
                : (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
                    ? Cursors.Cross
                    : (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? Cursors.SizeNESW : Cursors.Arrow));
        }

        private void OnPlotMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_freehandDrawing)
            {
                _freehandDrawing = false;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            if (_boxZooming)
            {
                FinishBoxZoom(false);
                e.Handled = true;
                return;
            }
            if (_dragZooming)
            {
                _dragZooming = false;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            if (_dragCursor != 0 || _panning)
            {
                _dragCursor = 0;
                _panning = false;
                _plotSurface.ReleaseMouseCapture();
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

        private void FinishBoxZoom(bool zoomOutOnClick)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            _boxZooming = false;
            _plotSurface.ReleaseMouseCapture();

            double dx = Math.Abs(_boxCurrentPt.X - _boxStartPt.X);
            double dy = Math.Abs(_boxCurrentPt.Y - _boxStartPt.Y);
            if (dx >= 6.0 && dy >= 6.0 && !plot.IsEmpty)
            {
                double sx0 = Math.Max(plot.Left, Math.Min(_boxStartPt.X, _boxCurrentPt.X));
                double sx1 = Math.Min(plot.Right, Math.Max(_boxStartPt.X, _boxCurrentPt.X));
                double sy0 = Math.Max(plot.Top, Math.Min(_boxStartPt.Y, _boxCurrentPt.Y));
                double sy1 = Math.Min(plot.Bottom, Math.Max(_boxStartPt.Y, _boxCurrentPt.Y));

                double nx0 = ScreenToX(sx0, plot);
                double nx1 = ScreenToX(sx1, plot);
                double ny1 = ScreenToY(sy0, plot);
                double ny0 = ScreenToY(sy1, plot);
                if (nx1 > nx0 && ny1 > ny0)
                {
                    _xMin = nx0; _xMax = nx1;
                    _yMin = ny0; _yMax = ny1;
                    _userZoomed = true;
                    InvalidateTraces();
                    NotifyUserViewChanged();
                    return;
                }
            }
            else if (zoomOutOnClick && !plot.IsEmpty)
            {
                // Single right-click without drag steps out cleanly around click point
                double ax = ScreenToX(_boxStartPt.X, plot);
                double ay = ScreenToY(_boxStartPt.Y, plot);
                _xMin = ax - (ax - _xMin) / ZoomStepFactor;
                _xMax = ax + (_xMax - ax) / ZoomStepFactor;
                _yMin = ay - (ay - _yMin) / ZoomStepFactor;
                _yMax = ay + (_yMax - ay) / ZoomStepFactor;
                _userZoomed = true;
                InvalidateTraces();
                NotifyUserViewChanged();
                return;
            }
            InvalidateOverlays();
        }

        private void OnPlotMouseWheel(object sender, MouseWheelEventArgs e)
        {
            Rect plot = PlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            if (plot.IsEmpty) return;
            Point pt = e.GetPosition(_plotSurface);
            double factor = e.Delta > 0 ? 0.80 : 1.25;
            bool zoomY = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            bool zoomX = !Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

            if (zoomX)
            {
                double anchor = ScreenToX(pt.X, plot);
                _xMin = anchor - (anchor - _xMin) * factor;
                _xMax = anchor + (_xMax - anchor) * factor;
            }
            if (zoomY)
            {
                double anchor = ScreenToY(pt.Y, plot);
                _yMin = anchor - (anchor - _yMin) * factor;
                _yMax = anchor + (_yMax - anchor) * factor;
            }
            _userZoomed = true;
            InvalidateTraces();
            NotifyUserViewChanged();
            e.Handled = true;
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private void NotifyUserViewChanged()
        {
            if (_overviewVisible) _overviewSurface.InvalidateVisual();
            EventHandler h = UserViewChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private double XToScreen(double x, Rect plot)
        {
            double span = _xMax - _xMin;
            return span > 0 ? plot.Left + ((x - _xMin) / span) * plot.Width : plot.Left;
        }

        private double YToScreen(double y, Rect plot)
        {
            double span = _yMax - _yMin;
            return span > 0 ? plot.Bottom - ((y - _yMin) / span) * plot.Height : plot.Bottom;
        }

        private double ScreenToX(double sx, Rect plot)
        {
            double frac = (sx - plot.Left) / Math.Max(1.0, plot.Width);
            return _xMin + frac * (_xMax - _xMin);
        }

        private double ScreenToY(double sy, Rect plot)
        {
            double frac = (plot.Bottom - sy) / Math.Max(1.0, plot.Height);
            return _yMin + frac * (_yMax - _yMin);
        }

        private void InvalidateMirror(int line)
        {
            ClearDirectPlanarState(line);
            lock (_mirrorGates[line])
            {
                if (_sharedStaticMirror[line])
                {
                    _mirrorY[line] = null;
                    _sharedStaticMirror[line] = false;
                }
                _gridUniform[line] = false;
                _gridLinear[line] = false;
                _gridTotal[line] = 0;
                _mirrorStart[line] = 0;
                _mirrorHead[line] = 0;
                _mirrorEpochs[line].Clear();
                _mirrorTileDirty[line] = null;
            }
        }

        private bool TryGetMirrorIndexRangeLocked(int line, MirrorEpoch ep, double leftSeconds, double rightSeconds,
            bool pad, Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot,
            double lineSkewSeconds, out long first, out long last)
        {
            first = 0; last = -1;
            if (ep.Dx <= 0 || double.IsNaN(leftSeconds) || double.IsNaN(rightSeconds)
                || double.IsInfinity(leftSeconds) || double.IsInfinity(rightSeconds) || rightSeconds < leftSeconds) return false;
            if (axisSnapshot != null && axisSnapshot.IsSeeded)
            {
                double axisLeft = leftSeconds - lineSkewSeconds - ep.GroupCentre;
                double axisRight = rightSeconds - lineSkewSeconds - ep.GroupCentre;
                if (!axisSnapshot.TryGetIndexAtOrBeforeSeconds(axisLeft, out first)
                    || !axisSnapshot.TryGetIndexAtOrAfterSeconds(axisRight, out last)) return false;
            }
            else
            {
                double lo = ep.Start + (leftSeconds - ep.X0) / ep.Dx;
                double hi = ep.Start + (rightSeconds - ep.X0) / ep.Dx;
                if (!IsFiniteIndex(lo) || !IsFiniteIndex(hi)) return false;
                first = (long)Math.Floor(lo); last = (long)Math.Ceiling(hi);
            }
            if (pad) { if (first > long.MinValue) first--; if (last < long.MaxValue) last++; }
            return last >= first;
        }

        private static bool IsFiniteIndex(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value)
                && value >= (double)long.MinValue && value < 9223372036854775808.0;
        }

        private bool TryGetMirrorFractionalIndexLocked(int line, double seconds,
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot,
            double lineSkewSeconds, out double position)
        {
            position = 0.0;
            List<MirrorEpoch> epochs = _mirrorEpochs[line];
            long total = _gridTotal[line];
            if (axisSnapshot != null && axisSnapshot.IsSeeded)
            {
                bool found = false;
                for (int ei = 0; ei < epochs.Count; ei++)
                {
                    MirrorEpoch ep = epochs[ei];
                    long end = Math.Min(total, ei + 1 < epochs.Count ? epochs[ei + 1].Start : total);
                    long first = Math.Max(ep.Start, _mirrorStart[line]);
                    if (end <= first) continue;
                    double candidate;
                    if (!axisSnapshot.TryGetFractionalIndex(seconds - lineSkewSeconds - ep.GroupCentre, out candidate)
                        || !IsFiniteIndex(candidate) || candidate < first - 1e-9 || candidate > (end - 1) + 1e-9) continue;
                    // Overlapping time ranges are ambiguous; never invent a
                    // value or interpolate between distinct geometry epochs.
                    if (found) return false;
                    position = Math.Max(first, Math.Min(end - 1, candidate));
                    found = true;
                }
                return found;
            }
            for (int ei = epochs.Count - 1; ei >= 0; ei--)
            {
                MirrorEpoch ep = epochs[ei];
                if (ep.Dx <= 0 || seconds < ep.X0) continue;
                long eLast = Math.Min((ei + 1 < epochs.Count ? epochs[ei + 1].Start : total) - 1, total - 1);
                if (eLast < ep.Start) continue;
                double xLast = ep.X0 + (eLast - ep.Start) * ep.Dx;
                if (seconds > xLast) return false;
                position = ep.Start + (seconds - ep.X0) / ep.Dx;
                return !double.IsNaN(position) && !double.IsInfinity(position);
            }
            return false;
        }

        private double MirrorXLocked(int line, long index)
        {
            return MirrorXLocked(line, index, _lineTimeAxes[line].GetSnapshot());
        }

        private double MirrorXLocked(int line, long index,
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot)
        {
            return MirrorXLocked(line, index, axisSnapshot, _lineSkewSeconds[line] - _lineGroupCentreSeconds[line]);
        }

        private double MirrorXLocked(int line, long index,
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot, double lineSkewSeconds)
        {
            // The shared axis owns rate history; the base deskew moves the
            // entire line and the acquisition centre belongs to its epoch.
            double axisSeconds;
            if (axisSnapshot != null && axisSnapshot.IsSeeded)
            {
                axisSeconds = axisSnapshot.SecondsAt(index);
                if (!double.IsNaN(axisSeconds) && !double.IsInfinity(axisSeconds))
                    return Enf.OcsFFT.Core.Signals.SharedTimeAxis.ApplyUserOffset(
                        axisSeconds, lineSkewSeconds + MirrorGroupCentreLocked(line, index));
            }
            // Not yet seeded (a static/borrowed capture, or the first chunk
            // before Seed): fall back to the line's own uniform grid so a
            // frozen view still draws. This is the ONLY remaining per-line
            // path and it is unreachable for a live multi-channel streaming
            // run, which always seeds the axis in FeedStreamMirror.
            List<MirrorEpoch> eps = _mirrorEpochs[line];
            for (int i = eps.Count - 1; i >= 0; i--)
            {
                if (index >= eps[i].Start)
                {
                    return eps[i].X0 + (index - eps[i].Start) * eps[i].Dx;
                }
            }
            return index * _gridDx[line] + lineSkewSeconds;
        }

        private bool HasGroupCentreTransitionLocked(int line, long atIndex)
        {
            List<MirrorEpoch> eps = _mirrorEpochs[line];
            for (int i = eps.Count - 1; i > 0; i--)
            {
                if (eps[i].Start == atIndex) return eps[i].GroupCentre != eps[i - 1].GroupCentre;
                if (eps[i].Start < atIndex) break;
            }
            return false;
        }

        private double MirrorGroupCentreLocked(int line, long index)
        {
            List<MirrorEpoch> eps = _mirrorEpochs[line];
            int lo = 0, hi = eps.Count - 1;
            if (hi < 0 || index < eps[0].Start) return 0.0;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo + 1) >> 1);
                if (eps[mid].Start <= index) lo = mid; else hi = mid - 1;
            }
            return eps[lo].GroupCentre;
        }

        // Streaming envelope folds walk indices in ascending order. Carrying
        // the immutable axis segment cursor avoids a binary search for every
        // tile edge (and every sample in a boundary tile) without changing
        // the shared clock-domain mapping or applying per-line skew early.
        private double MirrorXLocked(int line, long index,
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot,
            double lineSkewSeconds, ref int axisSegmentHint)
        {
            if (axisSnapshot != null)
            {
                double axisSeconds = axisSnapshot.SecondsAt(index, ref axisSegmentHint);
                if (!double.IsNaN(axisSeconds) && !double.IsInfinity(axisSeconds))
                    return Enf.OcsFFT.Core.Signals.SharedTimeAxis.ApplyUserOffset(
                        axisSeconds, lineSkewSeconds + MirrorGroupCentreLocked(line, index));
            }
            return MirrorXLocked(line, index, axisSnapshot, lineSkewSeconds);
        }

        private bool TryGetSampleLocked(int line, long index, out double value)
        {
            value = 0.0;
            double[] ring = _mirrorY[line];
            if (ring == null || index < _mirrorStart[line] || index >= _gridTotal[line]) return false;
            int slot = (int)((_mirrorHead[line] + (index - _mirrorStart[line])) % ring.Length);
            value = ring[slot];
            return true;
        }

        private void UpdateBoundsForUniform(int line, double[] y, double x0, double dx)
        {
            if (y == null || y.Length == 0) { _staticHasBounds[line] = false; return; }
            _staticMinX[line] = x0;
            _staticMaxX[line] = x0 + (y.Length - 1) * dx;
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            for (int i = 0; i < y.Length; i++)
            {
                double v = y[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
            if (hi >= lo)
            {
                _staticMinY[line] = lo;
                _staticMaxY[line] = hi;
                _staticHasBounds[line] = true;
            }
            else
            {
                _staticHasBounds[line] = false;
            }
        }

        private void UpdateBoundsForParametric(int line, double[] xs, double[] ys, int explicitCount = -1)
        {
            int maxLen = Math.Min(xs.Length, ys.Length);
            int n = explicitCount >= 0 ? Math.Min(explicitCount, maxLen) : maxLen;
            double xLo = double.PositiveInfinity, xHi = double.NegativeInfinity;
            double yLo = double.PositiveInfinity, yHi = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double x = xs[i], y = ys[i];
                if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) continue;
                if (x < xLo) xLo = x; if (x > xHi) xHi = x;
                if (y < yLo) yLo = y; if (y > yHi) yHi = y;
            }
            if (xHi >= xLo && yHi >= yLo)
            {
                _staticMinX[line] = xLo; _staticMaxX[line] = xHi;
                _staticMinY[line] = yLo; _staticMaxY[line] = yHi;
                _staticHasBounds[line] = true;
            }
            else
            {
                _staticHasBounds[line] = false;
            }
        }

        private bool TryGetFullXSpan(out double minX, out double maxX)
        {
            minX = double.PositiveInfinity;
            maxX = double.NegativeInfinity;
            for (int i = 0; i < LineCount; i++)
            {
                if (!_renderLines[i].Visible) continue;
                if (_renderLines[i].Kind == LineKind.RollingEnvelope)
                {
                    if (_renderLines[i].BucketDirectPlanar && (_directPlanarActiveMask & (1 << i)) != 0
                        && !double.IsNaN(_directOldestX[i]) && !double.IsInfinity(_directOldestX[i])
                        && !double.IsNaN(_directLiveEdgeX[i]) && !double.IsInfinity(_directLiveEdgeX[i])
                        && _directLiveEdgeX[i] > _directOldestX[i])
                    {
                        if (_directOldestX[i] < minX) minX = _directOldestX[i];
                        if (_directLiveEdgeX[i] > maxX) maxX = _directLiveEdgeX[i];
                        continue;
                    }
                    lock (_mirrorGates[i])
                    {
                        if (_gridUniform[i] && _gridTotal[i] > _mirrorStart[i] + 1)
                        {
                            long fifo = _gridFifoCap[i] > 0 ? _gridFifoCap[i] : _gridTotal[i];
                            long loIdx = Math.Max(_mirrorStart[i], _gridTotal[i] - fifo);
                            // The epoch ledger is bounded. Once its oldest
                            // entries are pruned, the earlier ring codes no
                            // longer have a trustworthy X mapping; Fit and
                            // overview must not use MirrorXLocked's fallback
                            // (absolute index * newest dx) for those codes.
                            if (_mirrorEpochs[i].Count == 0) continue;
                            loIdx = Math.Max(loIdx, _mirrorEpochs[i][0].Start);
                            if (loIdx >= _gridTotal[i] - 1) continue;
                            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot axisSnapshot = _lineTimeAxes[i].GetSnapshot();
                            double lineSkewSeconds = _lineSkewSeconds[i] - _lineGroupCentreSeconds[i];
                            double x0 = MirrorXLocked(i, loIdx, axisSnapshot, lineSkewSeconds);
                            double x1 = MirrorXLocked(i, _gridTotal[i] - 1, axisSnapshot, lineSkewSeconds);
                            if (x0 < minX) minX = x0;
                            if (x1 > maxX) maxX = x1;
                        }
                    }
                }
                else if (_staticHasBounds[i])
                {
                    if (_staticMinX[i] < minX) minX = _staticMinX[i];
                    if (_staticMaxX[i] > maxX) maxX = _staticMaxX[i];
                }
            }
            return maxX > minX && !double.IsInfinity(minX) && !double.IsInfinity(maxX);
        }

        private void FitDataBounds(bool fitX, bool fitY)
        {
            if (fitX)
            {
                double x0, x1;
                if (TryGetFullXSpan(out x0, out x1)) { _xMin = x0; _xMax = x1; }
                else
                {
                    double pMin = double.PositiveInfinity, pMax = double.NegativeInfinity;
                    for (int i = 0; i < LineCount; i++)
                    {
                        if (!_renderLines[i].Visible || _renderLines[i].Kind != LineKind.Parametric || !_staticHasBounds[i]) continue;
                        if (_staticMinX[i] < pMin) pMin = _staticMinX[i];
                        if (_staticMaxX[i] > pMax) pMax = _staticMaxX[i];
                    }
                    if (!double.IsInfinity(pMin) && !double.IsInfinity(pMax) && pMax >= pMin)
                    {
                        double span = pMax - pMin;
                        double pad = span > 1e-9 ? span * 0.06 : Math.Max(1e-3, Math.Abs(pMin) * 0.1);
                        _xMin = pMin - pad;
                        _xMax = pMax + pad;
                    }
                }
            }
            if (fitY)
            {
                double y0 = double.PositiveInfinity, y1 = double.NegativeInfinity;
                for (int i = 0; i < LineCount; i++)
                {
                    if (!_renderLines[i].Visible) continue;
                    var lr = _renderLines[i];
                    if (lr.Kind == LineKind.RollingEnvelope && lr.BucketHas != null)
                    {
                        for (int b = 0; b < lr.BucketCount; b++)
                        {
                            if (!lr.BucketHas[b]) continue;
                            if (lr.BucketMin[b] < y0) y0 = lr.BucketMin[b];
                            if (lr.BucketMax[b] > y1) y1 = lr.BucketMax[b];
                        }
                    }
                    else if (_staticHasBounds[i])
                    {
                        if (_staticMinY[i] < y0) y0 = _staticMinY[i];
                        if (_staticMaxY[i] > y1) y1 = _staticMaxY[i];
                    }
                }
                if (y1 >= y0 && !double.IsInfinity(y0))
                {
                    double padMin = Math.Max(1e-6, (y1 - y0) * _yMarginMin);
                    double padMax = Math.Max(1e-6, (y1 - y0) * _yMarginMax);
                    if (!double.IsInfinity(padMin) && !double.IsInfinity(padMax) &&
                        !double.IsInfinity(y0 - padMin) && !double.IsInfinity(y1 + padMax))
                    { _yMin = y0 - padMin; _yMax = y1 + padMax; }
                }
            }
        }

        private static string FormatTick(double v, Enf.OcsFFT.Charting.Views.AxisTickStyle style)
        {
            // A log-decade axis stores log10(frequency), not frequency.
            // Relabel the exponent as a real frequency before formatting;
            // never show exponent zero as 0 Hz (it means 1 Hz).
            if (style == Enf.OcsFFT.Charting.Views.AxisTickStyle.LogDecade)
                return Enf.OcsFFT.Core.Units.EngineeringFormat.Tick(Math.Pow(10.0, v), true);
            if (Math.Abs(v) < 1e-15) return "0";
            if (style == Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain) return v.ToString("0.##", CultureInfo.InvariantCulture);
            double abs = Math.Abs(v);
            if (abs >= 1e6) return (v / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "M";
            if (abs >= 1e3) return (v / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "k";
            if (abs >= 1.0) return v.ToString("0.##", CultureInfo.InvariantCulture);
            if (abs >= 1e-3) return (v * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "m";
            if (abs >= 1e-6) return (v * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "µ";
            if (abs >= 1e-9) return (v * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + "n";
            return v.ToString("0.##E+0", CultureInfo.InvariantCulture);
        }

        private FormattedText MakeText(string text, double size, Brush brush, bool mono)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            return new FormattedText(text ?? "", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, mono ? MonoFont : UiFont, size, brush, dpi);
        }

        private void CheckLine(int line)
        {
            if (line < 0 || line >= LineCount)
                throw new ArgumentOutOfRangeException("line", "Line index must be 0.." + (LineCount - 1) + ".");
        }

        private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
