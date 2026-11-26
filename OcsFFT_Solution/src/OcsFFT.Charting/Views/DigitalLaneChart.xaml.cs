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
using Enf.OcsFFT.Core.Signals;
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
        /// <summary>R80: error bands stay RED through zoom-LOD merging.</summary>
        public readonly bool IsError;
        /// <summary>Visual subtrack; simultaneous decoders get separate adaptive rows.</summary>
        public readonly int Track;
        public readonly string Source;
        /// <summary>True for a decoder-produced single bit-cell annotation.</summary>
        public readonly bool IsBitCell;
        /// <summary>Decoder row supplied an error at this exact instant; not
        /// a fabricated frame span. Unassigned lanes use Lane = -1.</summary>
        public readonly bool IsEventMarker;
        /// <summary>Only a decoder row with an observed CS transaction can
        /// supply this command-style banner; never inferred from word gaps.</summary>
        public readonly bool IsFrameBanner;
        /// <summary>Owner in the decoder stack; -1 uses the chart-wide defaults.</summary>
        public readonly int DecoderInstance;
        public LaneBand(int lane, double startSeconds, double endSeconds, string label, Color color,
            bool isError = false, int track = 0, string source = null, bool isBitCell = false,
            int decoderInstance = -1, bool isEventMarker = false,
            bool isFrameBanner = false)
        {
            Lane = lane;
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Label = label ?? "";
            Color = color;
            IsError = isError;
            Track = Math.Max(0, track);
            Source = source ?? string.Empty;
            IsBitCell = isBitCell;
            IsEventMarker = isEventMarker;
            IsFrameBanner = isFrameBanner;
            DecoderInstance = decoderInstance;
        }
    }

    /// <summary>Independent chart controls for one decoder instance.</summary>
    public sealed class DecoderGuideOptions
    {
        public bool WordSpans;
        public bool BitGrid;
        public bool BitValues;
        public DecoderGuideOptions(bool wordSpans, bool bitGrid, bool bitValues)
        {
            WordSpans = wordSpans;
            BitGrid = bitGrid;
            BitValues = bitValues;
        }
    }

    public partial class DigitalLaneChart : UserControl, IZoomableChart, IVerticalPanChart
    {
        public const int LaneCount = 16;   // R72: the 16-line bench standard (D0..D15).
        // R238 (ENF: «چهار تا از لحاظ ارتفاع بزرگترش کن و اسکرول بخوره»):
        // the lane geometry grew 4x — each lane's waveform is 4 units tall
        // on an 8-unit pitch (was 1 on 2), so a 4-lane-tall view window makes
        // every lane 4x the pixels it was, and the Y view SCROLLS (right-drag
        // pan; the wheel zooms) through the sixteen lanes. The full span is
        // LaneCount*8 = 128 units; the view opens on the TOP four lanes.
        public const int LaneStep = 8;
        public const int LaneAmp = 4;
        // D-4 (his Logic-2 order: «حدوداً یک تا شش سیگنال در صفحه»):
        // the view opens on the TOP SIX lanes (the rest ride the rail).
        public const int DefaultViewLanes = 6;
        // D-4: the resizable lane bounds (units of the Y field).
        public const double LanePitchMin = 4.0, LanePitchMax = 24.0;

        private readonly FastLineRenderableSeries[] _lanes;
        private readonly bool[] _hasLastLevel = new bool[LaneCount];
        private readonly int[] _lastLevel = new int[LaneCount];
        // R237 (the industrial law): EXACT-SIZE emit buffers per lane,
        // reused whenever the point count repeats. The periodic patterns
        // (PWM, counter, walking-one) repeat their edge count every tick,
        // so the steady state allocates NOTHING; the random pattern's
        // count varies and reallocates — bounded by its real transitions.
        private readonly double[][] _emitX = new double[LaneCount][];
        private readonly double[][] _emitY = new double[LaneCount][];
        // R85 (S17b5-02): the REUSED series — one per lane for the chart's
        // whole life; a new object appears only when the capacity must
        // GROW (the 16-fresh-series-per-capture swap disease dies here;
        // the scope's own S9 law, RestartStreamKeepingSeries, joins this
        // chart).
        private readonly XyDataSeries<double, double>[] _laneSeries = new XyDataSeries<double, double>[LaneCount];
        /// <summary>R85 (S17b5-01/02): the pixel payload factor — HIS OWN
        /// threshold («وقتی لبه‌ها بیش از ۲× پهنای چارت باشند»): a lane's
        /// window payload binds at 2x the chart width in points.</summary>
        public const int PixelPayloadFactor = 2;
        // R85 / R180: dedicated 16 ms (60 Hz) lane-LOD timer so zooming/panning
        // re-derives viewport lanes crisply without stalling behind 120 ms band LOD.
        private bool _laneLodPending;
        private readonly DispatcherTimer _laneLodTimer = new DispatcherTimer();
        private const int FastPoolThreshold = 65536;
        private uint[] _fastBlockFirstWord;
        private uint[] _fastBlockOr;
        private uint[] _fastBlockAnd;
        private uint[] _fastBlockEndWord;
        private bool[] _fastBlockHasSeam;

        /// <summary>R612: THE SEAM MARK - how far the tick overshoots the
        /// lane rails, as a fraction of the lane amplitude.
        ///
        /// This is the glyph a user sees as "a strange impulse that goes
        /// slightly past the line, with the trace cut either side of it",
        /// and it is the single most misread thing the chart draws. It is
        /// NOT noise, NOT a glitch on his wire, and NOT a decode fault. It
        /// is a DISCONTINUITY: the samples to its left and the samples to
        /// its right are not adjacent in time, because the stream lost the
        /// samples in between.
        ///
        /// The shape is deliberate and each part carries meaning:
        ///   x - 0.80  the trace ends and BREAKS (NaN)   - "data stops here"
        ///   x - 0.45  a vertical tick from -OVER to 1+OVER through both
        ///             rails - deliberately outside the legal 0/1 range so
        ///             it can never be mistaken for a level
        ///   x         the trace resumes at the post-gap level
        ///
        /// It overshoots BECAUSE a digital lane can only ever be 0 or 1:
        /// anything drawn outside that range is, by construction, not data.
        /// That is the whole point of the glyph.
        ///
        /// Its presence is the honest consequence of R610/R611. Before
        /// those rounds these holes existed and were INVISIBLE - the record
        /// spliced across them and the decoder read straight through,
        /// producing wrong words with no warning at all. A visible mark is
        /// strictly better than a silent lie, but it is only better if the
        /// user can read it, so the live status line names it in words
        /// whenever integrity is below 100 %.</summary>
        private const double SeamTickOvershoot = 0.14;

        private readonly List<int>[] _fastLaneEvents = new List<int>[LaneCount];
        private readonly bool[] _fastLaneOverflow = new bool[LaneCount];
        private readonly int[] _fastLanePointEst = new int[LaneCount];
        private int _segmentLength;
        private int _segmentOffset;
        private int[] _segmentStarts;
        private int[] _chartSeamCache;
        private int _chartSeamCacheSamples = -1;
        // R237: the lane rail's live level badges (row 0 = D0, the top lane).
        private readonly TextBlock[] _railLevel = new TextBlock[LaneCount];
        private readonly Border[] _railRow = new Border[LaneCount];
        private long _position;
        // Stage 7.0: total captured span (seconds) — the zoom clamp bound.
        private double _maxTimeSeconds;

        // D-4 (his Logic-2 order: every channel drags, every channel resizes,
        // ~6 on screen): the lane field is no longer a fixed 16×8 grid —
        // each channel owns its PITCH (4..24 units; the waveform is the
        // lower half, the band home the upper half) and its POSITION in the
        // stack (drag the rail row). Every consumer (emit, bands, overview,
        // the rail, the pan clamp) reads the mapping helpers — never a
        // LaneStep multiply again.
        private readonly double[] _lanePitch = new double[LaneCount];
        private readonly bool[] _laneVisible = new bool[LaneCount];

        // R703 (rendering audit M2): the range EmitLanesForRange last put on
        // the series, and the gate that says the record may be trusted.
        // ShowCapture arms it only across its own UpdateNavRegion/SetDataEnd/
        // refine tail, where nothing else can write the series, and clears it
        // in a finally -- so a remap, an AppendStream or a second capture can
        // never be answered from a stale record.
        private bool _emitRangeMemoArmed;
        private int _emitRangeMemoW0 = -1;
        private int _emitRangeMemoW1 = -1;
        private int _emitRangeMemoWidthPx = -1;
        private uint _emitRangeMemoVisible;

        /// <summary>R189: when true, hidden lanes collapse to zero vertical
        /// pitch on both the waveform field and the left rail so enabled
        /// channels expand cleanly to fill the chart without empty gaps.</summary>
        public bool CompactHiddenLanes { get; set; }
        private readonly int[] _order = new int[LaneCount];   // _order[position] = lane; position 0 = TOP
        // The last AppendStream chunk (the finite-capture law) — a remap
        // re-emits it at the SAME t0; the LA's captures are single chunks.
        private uint[] _retainedWords;
        private double _retainedRate;
        private double _retainedT0;
        // R715 (v2 audit C/M4): `_laneEdges` WAS HERE, and was deleted.
        //
        // It held per-lane transition times inside the retained chunk, and
        // its comment said the hover readout binary-searched them. Nothing
        // did. Across the whole solution it had one declaration, one
        // initialisation, three Clear()s, two Add()s and one alias — and
        // NOT ONE READ. Every pass filled sixteen growing lists that were
        // then thrown away, and above FastPoolThreshold an overflowing
        // lane's list stayed empty anyway, so even the write was not
        // uniform.
        //
        // Filling it in the pooled path was the other way to close this,
        // and it is the wrong one: pooling exists precisely so that a
        // >65,536-sample lane is NOT walked sample by sample, and filling
        // the list would reinstate that walk to feed a reader that does not
        // exist. The readouts get their exactness from `_retainedWords`
        // (see HoverLaneEdges and the cycle walk below), which is the real
        // data and is re-walked per query.
        // D-4: the rail badges (decoder names on their mapped channels).
        private readonly string[] _laneBadges = new string[LaneCount];
        private readonly TextBlock[] _railBadge = new TextBlock[LaneCount];
        // R117 (his bench verdict: a click on a rail name reordered the
        // stack, and the promised pin naming never existed): the name
        // blocks are addressable now — the rename swaps a TextBox into
        // the name column, and custom names layer over the D{n} default.
        private readonly TextBlock[] _railName = new TextBlock[LaneCount];
        private readonly StackPanel[] _railNameCol = new StackPanel[LaneCount];
        private readonly Dictionary<int, string> _customLaneNames = new Dictionary<int, string>();
        private int _renameLane = -1;
        // R174.12: optional hardware port-group tags & skew hints per lane
        // (e.g. "H·7p" / "H" on PH8,9,11..15 and "D·6p" / "D" on PD2..7).
        private readonly string[] _lanePortTags = new string[LaneCount];
        private readonly string[] _lanePortGroups = new string[LaneCount];
        private readonly Color[] _lanePortColors = new Color[LaneCount];
        private readonly string[] _lanePortTooltips = new string[LaneCount];
        private readonly bool[] _hasLanePortGroup = new bool[LaneCount];

        /// <summary>R174.12: widen the left lane rail when port badges + MCU pin
        /// names are displayed (DigitalScope keeps the 96 px default).</summary>
        public void SetLaneRailWidth(double width)
        {
            if (width >= 96.0 && LaneRail != null)
            {
                LaneRail.Width = width;
            }
        }

        /// <summary>R174.12: stamp a lane's hardware GPIO port group on the left
        /// rail so same-port atomic groups vs cross-port DMA skew are visible at a glance.</summary>
        public void SetLanePortGroup(int lane, string portGroupKey, string portBadge,
            Color accentColor, string skewTooltip)
        {
            if (lane < 0 || lane >= LaneCount) return;
            _hasLanePortGroup[lane] = !string.IsNullOrEmpty(portGroupKey);
            _lanePortGroups[lane] = portGroupKey ?? string.Empty;
            _lanePortTags[lane] = portBadge ?? string.Empty;
            _lanePortColors[lane] = accentColor;
            _lanePortTooltips[lane] = skewTooltip ?? string.Empty;
            RebuildRailLayout();
            SyncRailToView();
        }

        /// <summary>R117: a lane was renamed in the rail (lane, name —
        /// null when cleared back to D{n}). The host persists it (the
        /// session's lanename.* keys). Programmatic SetLaneName (a
        /// session restore) never raises this — a load is not an edit.</summary>
        public event Action<int, string> LaneRenamed;

        // Stage 6.1: draggable A/B time markers (amber/cyan) — the same
        // verified annotation pattern as SimpleHeatmapChart (IsEditable +
        // XyDirection.XDirection + typed DragDelta/DragEnded handlers).
        private readonly VerticalLineAnnotation[] _timeMarkers = new VerticalLineAnnotation[2];

        // Stage 6.2: inline decoder bands (translucent BoxAnnotation + a
        // centered TextAnnotation per band — the annotation API verified
        // against the official AnnotationsAreEasy example: BoxAnnotation
        // uses Background/BorderBrush, NOT Fill).
        private readonly List<AnnotationBase> _bandAnnotations = new List<AnnotationBase>();
        // R193: independent canvas for decoder boundaries plus adaptive per-lane
        // subrows, kept separate from protocol-encoder preview guides.
        private Canvas _decoderGuideCanvas;
        private readonly Dictionary<int, int>[] _decoderTrackSlots =
            new Dictionary<int, int>[LaneCount];
        private readonly int[] _decoderTrackCounts = new int[LaneCount];

        // R80 (stage 7.4): zoom-level-of-detail for the inline decoder bands
        // (the Saleae pattern). The FULL band set is kept; at render time the
        // bands narrower than ~8 px merge into per-lane "N×" blocks (errors
        // keep their red), labels hide below ~40 px, and the merge threshold
        // DOUBLES until the box count fits the budget — the App-side fixed
        // band cap is replaced by LOD density.
        private IList<LaneBand> _decoderBands;
        private sealed class DecoderBandLaneIndex
        {
            public readonly List<LaneBand> Bands = new List<LaneBand>();
            public double[] PrefixMaxEnd;
        }
        private readonly Dictionary<int, DecoderBandLaneIndex> _decoderBandIndex =
            new Dictionary<int, DecoderBandLaneIndex>();
        private readonly DispatcherTimer _bandLodTimer = new DispatcherTimer();
        private bool _bandLodPending;
        private bool _bandLodQueued;
        private bool _decoderShowBitGrid = true;
        private bool _decoderShowBitValues = true;
        private bool _decoderShowWordSpans = true;
        private readonly List<DecoderGuideOptions> _decoderInstanceOptions = new List<DecoderGuideOptions>();
        private const int BandBoxBudget = 240;

        // Last viewport render accounting. LOD merges details narrower
        // than the display. When its output still exceeds the box budget,
        // switch to a bounded lane/time histogram of all visible accepted
        // band STARTS rather than uniformly sampling 240 boxes. Errors
        // remain counted/red; the original rows/index are untouched. A
        // histogram cell is neither a word interval nor a sample edge.
        private int _bandsOffered;      // what SetDecoderBands was handed
        private int _bandsDrawn;        // what the last viewport render drew
        private bool _bandsSubsampled;  // legacy flag; dense LA view uses counted cells instead
        private bool _bandDensityActive;
        private int _bandDensityStarts, _bandDensityErrors, _bandDensityGapRefusals;
        public bool BandDensityActive { get { return _bandDensityActive; } }
        public int BandDensityStarts { get { return _bandDensityStarts; } }
        public int BandDensityErrors { get { return _bandDensityErrors; } }
        public int BandDensityGapRefusals { get { return _bandDensityGapRefusals; } }
        public event EventHandler BandViewRendered;
        private void NotifyBandViewRendered()
        {
            EventHandler rendered = BandViewRendered;
            if (rendered != null) rendered(this, EventArgs.Empty);
        }

        /// <summary>R714: the box budget, so the owner's sentence can quote
        /// the same number the renderer enforces rather than repeating it.</summary>
        public static int BandBoxBudgetPublic { get { return BandBoxBudget; } }

        /// <summary>R714: bands handed to the chart by the last decode.</summary>
        public int BandsOffered { get { return _bandsOffered; } }

        /// <summary>R714: bands the last viewport render actually drew.</summary>
        public int BandsDrawn { get { return _bandsDrawn; } }

        /// <summary>Legacy uniform-limit state. Dense rendering now handles
        /// the over-budget case without dropping the visible starts.</summary>
        public bool BandsSubsampled { get { return _bandsSubsampled; } }
        private static readonly Color BandErrorColor = Color.FromRgb(0xE0, 0x5A, 0x5A);

        public DigitalLaneChart()
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();
            _lanes = new[] { Lane0, Lane1, Lane2, Lane3, Lane4, Lane5, Lane6, Lane7, Lane8, Lane9,
                Lane10, Lane11, Lane12, Lane13, Lane14, Lane15 };

            // D-4: the default field — every pitch 8, D0 at the top (the
            // identity order). LaneBaseY/LaneFieldSpan read these; the Y
            // setup below must come AFTER them.
            for (int i = 0; i < LaneCount; i++)
            {
                _lanePitch[i] = LaneStep;
                _laneVisible[i] = true;
                _order[i] = i;
                _fastLaneEvents[i] = new List<int>();
            }

            RebuildRailLayout();   // R237 + D-4: names, chips, levels, badges, drag, resize

            // Fixed lane geometry, 4x taller (R238): the FULL scrollable
            // span is 0..128 — sixteen COMPLETE 8-unit slots, each lane's
            // waveform (4 units) plus its band home (the decoder band
            // rides the slot's upper half, so even D0's band is on screen
            // at the top). The view OPENS on the top four lanes' complete
            // slots (D0..D3, y 96..128) and scrolls — right-drag pans,
            // the wheel zooms, the toolbar's vertical pan is enabled.
            // D0 (lane 0) is the top lane.
            double fullTop = LaneFieldSpan();   // D-4: the sum of the pitches (128 by default)
            ((NumericAxis)Chart.YAxis).VisibleRange =
                new DoubleRange(fullTop - DefaultViewLanes * LaneStep, fullTop);
            // R239: THE SCROLL RAIL — every Y move (wheel, rubber band,
            // drag, toolbar) clamps to the sixteen-slot field. The R238
            // build felt DEAD: the ZoomPanModifier clamped against the
            // DATA extents (0..124) while the opening window maxed at 128,
            // one fraction beyond, and its X panning was instantly undone
            // by the time axis's auto-range. The clamp is GEOMETRIC now,
            // and the pan is ours (below).
            ((NumericAxis)Chart.YAxis).VisibleRangeLimit =
                new DoubleRange(0, fullTop);

            // R239: right-drag = LANE PAN (the content follows the mouse,
            // clamped to the rail). The ZoomPanModifier is GONE.
            Chart.PreviewMouseRightButtonDown += OnLanePanDown;
            Chart.PreviewMouseMove += OnLanePanMove;
            Chart.PreviewMouseRightButtonUp += OnLanePanUp;
            Chart.LostMouseCapture += delegate { _lanePanActive = false; };

            // D-4 (his order: «زمانی که استاپ هست می‌تونم به خود سیگنال زوم کنم و پیمایش کنم»):
            // LEFT-drag = TIME PAN (the relaxed browsing — the content
            // follows the mouse; the rubber-band zoom retired to the wheel
            // and the toolbar). Bands and markers handle their own drags
            // first (they mark the event handled), so the plain chart area
            // is ours.
            Chart.MouseLeftButtonDown += OnTimePanDown;
            Chart.MouseMove += OnTimePanMove;
            Chart.MouseLeftButtonUp += OnTimePanUp;
            Chart.LostMouseCapture += delegate { _timePanActive = false; };

            // D-4 (his order: hover ANY point → that cycle's timing):
            // the hover readout — a floating, hit-test-inert badge that
            // names the lane, the level, the run lengths, the period,
            // the frequency and the duty under the cursor.
            _hoverText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 320,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEE))
            };
            _hoverBox = new Border
            {
                Child = _hoverText,
                MaxWidth = 340,
                Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x20, 0x20, 0x28)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x55)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(7, 5, 7, 5),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            _hoverCanvas = new Canvas { IsHitTestVisible = false };
            _protocolGuideCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            _decoderGuideCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            var chartCell = ChartCell;   // D-7: chart-relative coords (the rail owns its own column)
            if (chartCell != null)
            {
                chartCell.Children.Add(_protocolGuideCanvas);
                chartCell.Children.Add(_decoderGuideCanvas);
                chartCell.Children.Add(_hoverCanvas);   // D-5: the cycle arrows ride UNDER the box
                chartCell.Children.Add(_hoverBox);
            }
            Chart.MouseMove += OnChartHover;
            Chart.MouseLeave += delegate
            {
                if (_hoverBox != null) _hoverBox.Visibility = Visibility.Collapsed;
                if (_hoverCanvas != null) _hoverCanvas.Children.Clear();
            };
            LaneRail.MouseMove += OnRailDragMove;
            LaneRail.MouseLeftButtonUp += OnRailDragUp;
            LaneRail.LostMouseCapture += delegate { _railDragLane = -1; _railDragArmed = false; _gripDragLane = -1; };

            // D-7: the rail TRACKS the Y view — every VisibleRange change
            // re-lays the rows (visible channels only, heights proportional
            // to their on-screen share; the panel is GLUED to the signals).
            ((NumericAxis)Chart.YAxis).VisibleRangeChanged += delegate { SyncRailToView(); };
            Chart.Rendered += delegate { SyncRailToView(); };
            // R149 (his bench: a panned-out marker painted itself into
            // the chart's left margin, over the rail): a time marker can
            // never LEAVE the visible window — every X view change pulls
            // an outside marker back to the edge (the markers-in-view
            // law, now for the marker's whole life, not just its birth).
            ((NumericAxis)Chart.XAxis).VisibleRangeChanged += delegate { ClampTimeMarkersToView(); };
            ((NumericAxis)Chart.YAxis).VisibleRangeChanged += delegate { RedrawProtocolGuide(); ScheduleBandLod(); };
            ((NumericAxis)Chart.XAxis).VisibleRangeChanged += delegate { RedrawProtocolGuide(); };
            LaneRail.SizeChanged += delegate { SyncRailToView(); };   // D-7: px heights re-track
            SyncRailToView();

            // R84 (stage 7.6): touch PINCH — two fingers drive the time axis.
            Chart.IsManipulationEnabled = true;
            Chart.ManipulationDelta += OnChartPinch;
            _overviewTimer.Interval = TimeSpan.FromMilliseconds(250);
            _overviewTimer.Tick += OnOverviewTimer;
            // R220 (perf, ENF: "it got a bit heavy"): the overview refresh
            // runs ONLY while the chart is actually VISIBLE. Inside a
            // collapsed expander (the Signal Lab's default) the 4 Hz tick
            // was pure idle cost from window-open forever; IsVisibleChanged
            // fires false→true on first show, so every host keeps its
            // overview (the LA window) and hidden hosts pay nothing.
            IsVisibleChanged += delegate
            {
                if (IsVisible) _overviewTimer.Start();
                else _overviewTimer.Stop();
            };
            // R80: decoder-band LOD throttle (see ScheduleBandLod).
            _bandLodTimer.Interval = TimeSpan.FromMilliseconds(120);
            _bandLodTimer.Tick += OnBandLodTick;
            // R180: dedicated 16 ms lane-LOD cadence for instant zoom/pan sharpness.
            _laneLodTimer.Interval = TimeSpan.FromMilliseconds(16);
            _laneLodTimer.Tick += OnLaneLodTick;
            // R85: a resize changes the PIXEL BUDGET — the lanes re-derive
            // at the new width (the bands' own cadence carries it).
            Chart.SizeChanged += delegate { ScheduleLaneLod(); };
            Chart.SizeChanged += delegate { ScheduleBandLod(); };
            Chart.SizeChanged += delegate { RedrawProtocolGuide(); };
            Loaded += delegate { RedrawOverview(); RedrawProtocolGuide(); };
            // R253 (the chart lifecycle — the R252-c law, ported to the
            // digital chart): a DispatcherTimer's Tick holds its owner
            // alive, so a timer without an unload stop is a SELF-LEAK —
            // a closed window's chart kept ticking forever (both timers:
            // the 250 ms overview and the 120 ms band-LOD). Unloaded
            // fires on window close AND on tab switches; IsVisibleChanged
            // re-arms the overview when the chart shows again.
            Unloaded += delegate
            {
                _overviewTimer.Stop();
                _bandLodTimer.Stop();
                _laneLodTimer.Stop();
            };
            // R253 (the R251l frame-cap law, ported): the same
            // performance.render_max_fps config the scope chart obeys —
            // 0 = unlimited (default), 30 = the DSO refresh.
            if (ChartingBoot.FrameCap > 0)
            {
                Chart.MaxFrameRate = ChartingBoot.FrameCap;
            }
        }

        /// <summary>R237: build the lane rail — sixteen star-sized rows
        /// (row 0 = D0, the top lane), each a colour chip (the series
        /// colour, the overview table's canon), the lane name, the decoder
        /// badge and the live level badge. D-4: the rail IS the channel
        /// panel — drag a row to reorder, drag its bottom edge to resize,
        /// the badges ride their lanes.</summary>
        // ==================================================================
        // D-4: THE LANE FIELD MAPPING — one source of truth for every
        // consumer. Position 0 is the TOP of the stack (the biggest Y);
        // a lane's slot is [span-below-pitch, span-below] where 'below'
        // sums the pitches of the lanes ABOVE it. The waveform is the
        // slot's lower half, the band home its upper half.
        // ==================================================================
        private double EffectiveLanePitch(int lane)
        {
            if (CompactHiddenLanes && lane >= 0 && lane < LaneCount && !_laneVisible[lane])
            {
                return 0.0;
            }
            return _lanePitch[lane];
        }

        private double LaneFieldSpan()
        {
            double sum = 0;
            for (int p = 0; p < LaneCount; p++) sum += EffectiveLanePitch(_order[p]);
            return Math.Max(LanePitchMin, sum);
        }

        // Spare space belongs to the viewport, NOT the data geometry:
        // time-anchored decoder bands, rails and markers still use exact
        // signal coordinates. Compact LA views with three active channels
        // must be able to zoom out without cutting the bottom channel off.
        private double LaneViewPadding { get { return CompactHiddenLanes ? LaneStep * 0.75 : 0.0; } }
        private double LaneViewSpan { get { return LaneFieldSpan() + 2.0 * LaneViewPadding; } }

        private double LaneAmpOf(int lane)
        {
            return EffectiveLanePitch(lane) * 0.5;
        }

        private double LaneBaseY(int lane)
        {
            double span = LaneFieldSpan();
            double below = 0;
            for (int p = 0; p < LaneCount; p++)
            {
                int l = _order[p];
                double lp = EffectiveLanePitch(l);
                if (l == lane) return span - below - lp;
                below += lp;
            }
            return span - EffectiveLanePitch(lane);
        }

        private int LanePositionOf(int lane)
        {
            for (int p = 0; p < LaneCount; p++)
            {
                if (_order[p] == lane) return p;
            }
            return lane;
        }

        /// <summary>D-4: re-lay the whole field after a pitch/order change
        /// — the retained chunk re-emits at the SAME t0, the bands and the
        /// overview re-render, the lane window re-clamps onto the new span
        /// and the rail rows follow (star heights proportional to the
        /// pitches, order top-down).</summary>
        public void RemapLanes()
        {
            double span = LaneFieldSpan();
            var axis = (NumericAxis)Chart.YAxis;
            if (axis != null)
            {
                axis.VisibleRangeLimit = new DoubleRange(-LaneViewPadding, span + LaneViewPadding);
                if (axis.VisibleRange != null)
                {
                    ApplyLaneRange(Convert.ToDouble(axis.VisibleRange.Min),
                                   Convert.ToDouble(axis.VisibleRange.Max));
                }
            }
            if (_retainedWords != null && _retainedWords.Length > 0 && _retainedRate > 0)
            {
                // Fresh series with a RIGHT-SIZED FIFO; BeginStream zeroes
                // the stream clock, so the counters restore around it (the
                // remap re-emits the SAME chunk at the SAME t0 — the clock
                // must not move).
                long savedPosition = _position;
                double savedMaxTime = _maxTimeSeconds;
                BeginStream();   // R85: the pixel-budget capacity, the reused series (the clock restores around it)
                _position = savedPosition;
                _maxTimeSeconds = savedMaxTime;
                EmitLanesForView();   // R85: the retained chunk at the SAME t0, the current view, the pooled law
            }
            foreach (BoxAnnotation box in _measureRegions)
            {
                if (box != null) box.Y2 = span;   // D-6: the glass keeps covering the whole stack
            }
            if (_triggerText != null)
            {
                _triggerText.Y1 = span - 1.5;
            }
            if (_dataEndBand != null)
            {
                _dataEndBand.Y2 = span;
            }
            if (_dataEndText != null)
            {
                _dataEndText.Y1 = span - 2.0;
            }
            RenderBandsForViewport();
            UpdateNavRegion();
            RebuildRailLayout();
            SyncRailToView();   // D-7: the rows follow the new field
        }

        /// <summary>D-4 (the Logic-2 left panel): the rail rows follow the
        /// order and the pitches — one row per position, star height
        /// proportional to the lane's pitch, so the WPF rail stays aligned
        /// with the Y field (both linear in the same span).</summary>
        private void RebuildRailLayout()
        {
            if (LaneRailGrid == null) return;
            LaneRailGrid.Children.Clear();
            LaneRailGrid.RowDefinitions.Clear();
            for (int p = 0; p < LaneCount; p++)
            {
                int lane = _order[p];
                LaneRailGrid.RowDefinitions.Add(
                    new RowDefinition { Height = new GridLength(EffectiveLanePitch(lane), GridUnitType.Star) });
                var chipBrush = new SolidColorBrush(OverviewLaneColors[lane]);
                chipBrush.Freeze();
                var chip = new System.Windows.Shapes.Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = chipBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var name = new TextBlock
                {
                    Text = LaneDisplayName(lane),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDC)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                _railName[lane] = name;
                // R117: double-click the name renames the pin (the click
                // itself must not reach the row's drag handler).
                name.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (e.ClickCount == 2)
                    {
                        BeginLaneRename(lane);
                        e.Handled = true;
                    }
                };
                var badge = new TextBlock
                {
                    Text = _laneBadges[lane] ?? "",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 8.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xE0,
                        OverviewLaneColors[lane].R, OverviewLaneColors[lane].G, OverviewLaneColors[lane].B)),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                _railBadge[lane] = badge;
                var nameCol = new StackPanel { Orientation = Orientation.Vertical };
                nameCol.Children.Add(name);
                nameCol.Children.Add(badge);
                _railNameCol[lane] = nameCol;
                var level = new TextBlock
                {
                    Text = "\u2014",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    Width = 14,
                    TextAlignment = TextAlignment.Right,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA5)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(3, 0, 2, 0)
                };
                _railLevel[lane] = level;
                var rowContent = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                if (_hasLanePortGroup[lane] && !string.IsNullOrEmpty(_lanePortTags[lane]))
                {
                    Color pc = _lanePortColors[lane];
                    var portPill = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(0x2E, pc.R, pc.G, pc.B)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0xB8, pc.R, pc.G, pc.B)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(2),
                        Padding = new Thickness(3, 0, 3, 0),
                        Margin = new Thickness(0, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = _lanePortTags[lane],
                            FontFamily = new FontFamily("Consolas"),
                            FontSize = 8.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = new SolidColorBrush(pc)
                        }
                    };
                    rowContent.Children.Add(portPill);
                }
                chip.Margin = new Thickness(0, 0, 4, 0);
                rowContent.Children.Add(chip);
                rowContent.Children.Add(nameCol);
                rowContent.Children.Add(level);
                bool crossPortBoundary = p > 0
                    && _hasLanePortGroup[lane]
                    && _hasLanePortGroup[_order[p - 1]]
                    && !string.Equals(_lanePortGroups[lane], _lanePortGroups[_order[p - 1]], StringComparison.Ordinal);
                string defaultTip = "D" + lane + " — double-click the name to rename the pin; drag up/down to reorder the channel stack.";
                var row = new Border
                {
                    Child = rowContent,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Padding = new Thickness(5, 0, 2, 2),   // R181: align label baseline directly with the lower-half digital trace [baseY .. baseY+0.5*pitch]
                    BorderBrush = _hasLanePortGroup[lane]
                        ? new SolidColorBrush(Color.FromArgb(crossPortBoundary ? (byte)0xCC : (byte)0x90,
                            _lanePortColors[lane].R, _lanePortColors[lane].G, _lanePortColors[lane].B))
                        : null,
                    BorderThickness = _hasLanePortGroup[lane]
                        ? new Thickness(3, crossPortBoundary ? 1.5 : 0, 0, 0)
                        : new Thickness(0),
                    Cursor = Cursors.Hand,
                    ToolTip = (_hasLanePortGroup[lane] && !string.IsNullOrEmpty(_lanePortTooltips[lane]))
                        ? (_lanePortTooltips[lane] + "\n" + defaultTip)
                        : defaultTip
                };
                bool laneVis = _laneVisible[lane];
                row.Opacity = laneVis ? 1.0 : 0.3;
                if (CompactHiddenLanes && !laneVis)
                {
                    row.Visibility = Visibility.Collapsed;
                }
                _railRow[lane] = row;   // R219: SetVisibleLanes dims it with its lane
                Grid.SetRow(row, p);   // position p (0 = the TOP of the stack)
                // D-4: LEFT-drag on the row reorders the stack (the state
                // lives on the CHART, the capture on the STABLE rail —
                // RemapLanes rebuilds the rows mid-drag and the drag stays
                // alive; see OnRailDragMove/Up).
                row.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (_renameLane == lane) return;   // typing in the rename box never drags
                    _railDragLane = lane;
                    _railDragStartY = e.GetPosition(LaneRail).Y;
                    _railDragArmed = false;   // R117: a click is not a drag (arms past the threshold)
                    LaneRail.CaptureMouse();
                    e.Handled = true;
                };
                LaneRailGrid.Children.Add(row);
                // D-4: the RESIZE GRIP — the row's bottom edge; drag to
                // change the channel's height (4..24 units).
                var grip = new Border
                {
                    Height = 7,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Background = System.Windows.Media.Brushes.Transparent,
                    Cursor = Cursors.SizeNS,
                    Visibility = (CompactHiddenLanes && !laneVis) ? Visibility.Collapsed : Visibility.Visible,
                    ToolTip = "Drag to resize this channel (4..24)."
                };
                Grid.SetRow(grip, p);
                grip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    _gripDragLane = lane;
                    _gripStartY = e.GetPosition(LaneRail).Y;
                    _gripStartPitch = _lanePitch[lane];
                    _gripLive = _retainedWords == null || _retainedWords.Length <= 200000;
                    LaneRail.CaptureMouse();
                    e.Handled = true;
                };
                LaneRailGrid.Children.Add(grip);
            }
        }

        /// <summary>D-7 (his verdict: the rail was not glued to the
        /// signals — all sixteen rows at fixed star heights while the view
        /// pans/zooms): the rows now track the Y VisibleRange — a channel's
        /// row shows only when its slot intersects the view, at a pixel
        /// height proportional to its on-screen share. Called on every Y
        /// range change and after every remap.</summary>
        private void SyncRailToView()
        {
            if (LaneRailGrid == null || LaneRail == null || Chart == null) return;
            var axis = (NumericAxis)Chart.YAxis;
            if (axis == null || axis.VisibleRange == null) return;
            double yMin = Convert.ToDouble(axis.VisibleRange.Min);
            double yMax = Convert.ToDouble(axis.VisibleRange.Max);
            if (yMax <= yMin || LaneRail.ActualHeight <= 0) return;

            // R181: map LaneRailGrid onto SciChart's exact inner plot area
            // [PlotOriginY() .. Chart.ActualHeight - PlotBottomInset()] via YToPixel
            // instead of full LaneRail.ActualHeight (which included the bottom X-axis band).
            double railH = LaneRail.ActualHeight;
            double yTopPx = Math.Max(0.0, Math.Min(railH, YToPixel(yMax, yMin, yMax)));
            double yBottomPx = Math.Max(yTopPx + 1.0, Math.Min(railH, YToPixel(yMin, yMin, yMax)));
            LaneRailGrid.Margin = new Thickness(0.0, yTopPx, 0.0, Math.Max(0.0, railH - yBottomPx));

            double span = LaneFieldSpan();
            double pxPerUnit = (yBottomPx - yTopPx) / (yMax - yMin);
            for (int p = 0; p < LaneCount; p++)
            {
                int lane = _order[p];
                if (p >= LaneRailGrid.RowDefinitions.Count) break;
                double lp = EffectiveLanePitch(lane);
                if (lp <= 0.0)
                {
                    LaneRailGrid.RowDefinitions[p].Height = new GridLength(0);
                    continue;
                }
                double below = 0;
                for (int q = 0; q < p; q++) below += EffectiveLanePitch(_order[q]);
                double slotBottom = span - below - lp;
                double top = span - below;
                double visibleTop = Math.Min(top, yMax);
                double visibleBottom = Math.Max(slotBottom, yMin);
                if (visibleTop <= visibleBottom)
                {
                    LaneRailGrid.RowDefinitions[p].Height = new GridLength(0);
                }
                else
                {
                    LaneRailGrid.RowDefinitions[p].Height =
                        new GridLength((visibleTop - visibleBottom) * pxPerUnit);
                }
            }
        }

        // ---------------- the rail drag state (D-4) ----------------
        // The capture rides the STABLE rail Border — a live RemapLanes
        // rebuilds every row but never kills the drag.
        private int _railDragLane = -1;
        private double _railDragStartY;
        private bool _railDragArmed;
        // R117: A CLICK IS NOT A DRAG — the reorder arms only past this
        // many px of travel (the old rail reordered the instant a
        // click's jitter crossed a slot line).
        private const double RailDragThresholdPx = 6.0;
        private int _gripDragLane = -1;
        private double _gripStartY, _gripStartPitch;
        private bool _gripLive = true;

        private void OnRailDragMove(object sender, MouseEventArgs e)
        {
            if (_gripDragLane >= 0)
            {
                double dy = e.GetPosition(LaneRail).Y - _gripStartY;
                var yAx = Chart != null ? Chart.YAxis as NumericAxis : null;
                double visSpan = (yAx != null && yAx.VisibleRange != null)
                    ? Math.Max(1.0, Convert.ToDouble(yAx.VisibleRange.Max) - Convert.ToDouble(yAx.VisibleRange.Min))
                    : LaneFieldSpan();
                double plotH = Math.Max(1.0, LaneRail.ActualHeight - LaneRailGrid.Margin.Top - LaneRailGrid.Margin.Bottom);
                double dUnits = plotH > 0 && visSpan > 0 ? dy / plotH * visSpan : 0;
                _lanePitch[_gripDragLane] = Math.Min(LanePitchMax,
                    Math.Max(LanePitchMin, _gripStartPitch + dUnits));
                if (_gripLive) RemapLanes();   // big captures re-emit once, on the drop
                e.Handled = true;
                return;
            }
            if (_railDragLane >= 0)
            {
                if (!_railDragArmed)
                {
                    if (Math.Abs(e.GetPosition(LaneRail).Y - _railDragStartY) < RailDragThresholdPx)
                    {
                        return;   // R117: still a click — never reorders
                    }
                    _railDragArmed = true;
                }
                int target = PositionAtRailY(e.GetPosition(LaneRail).Y);
                int current = LanePositionOf(_railDragLane);
                if (target >= 0 && target != current)
                {
                    // live reorder: the lane jumps to the target slot and
                    // the field remaps (the series re-emit at the same t0).
                    _order[current] = _order[target];
                    _order[target] = _railDragLane;
                    RemapLanes();
                }
                e.Handled = true;
            }
        }

        private void OnRailDragUp(object sender, MouseButtonEventArgs e)
        {
            if (_gripDragLane >= 0 && !_gripLive) RemapLanes();
            _railDragLane = -1;
            _railDragArmed = false;
            _gripDragLane = -1;
            if (LaneRail.IsMouseCaptured) LaneRail.ReleaseMouseCapture();
            e.Handled = true;
        }

        /// <summary>The stack position whose slot contains the rail Y (px).</summary>
        private int PositionAtRailY(double yPx)
        {
            if (LaneRail == null || LaneRail.ActualHeight <= 0) return -1;
            var axis = Chart != null ? Chart.YAxis as NumericAxis : null;
            double span = LaneFieldSpan();
            if (axis != null && axis.VisibleRange != null)
            {
                double yMin = Convert.ToDouble(axis.VisibleRange.Min);
                double yMax = Convert.ToDouble(axis.VisibleRange.Max);
                if (yMax > yMin)
                {
                    double yVal = PixelToYUnits(yPx, yMin, yMax);
                    double below = 0.0;
                    int lastVisible = -1;
                    for (int p = 0; p < LaneCount; p++)
                    {
                        double lp = EffectiveLanePitch(_order[p]);
                        if (lp <= 0.0) continue;
                        lastVisible = p;
                        double top = span - below;
                        double bottom = top - lp;
                        if (yVal >= bottom) return p;
                        below += lp;
                    }
                    return lastVisible >= 0 ? lastVisible : (LaneCount - 1);
                }
            }
            double acc = 0;
            int fallbackVisible = -1;
            for (int p = 0; p < LaneCount; p++)
            {
                double lp = EffectiveLanePitch(_order[p]);
                if (lp <= 0.0) continue;
                fallbackVisible = p;
                double slotH = lp / span * LaneRail.ActualHeight;
                if (yPx < acc + slotH) return p;
                acc += slotH;
            }
            return fallbackVisible >= 0 ? fallbackVisible : (LaneCount - 1);
        }

        /// <summary>D-4: the decoder badge — the protocol name sits ON its
        /// mapped channel (his Logic-2 catch: «هم چنل صفره، هم I2C SCLه»).</summary>
        public void SetLaneBadge(int lane, string text)
        {
            if (lane < 0 || lane >= LaneCount) return;
            _laneBadges[lane] = string.IsNullOrEmpty(text) ? null : text;
            if (_railBadge[lane] != null)
            {
                _railBadge[lane].Text = _laneBadges[lane] ?? "";
            }
        }

        // ---------------- R117: the lane names are HIS ----------------
        // His bench verdict: pin names were promised on the left rail
        // and never landed (the rail hard-coded "D{lane}"). The custom
        // name layers over the D{n} default; an empty name clears back
        // to it (the physical lane never hides).

        /// <summary>The rail's display name for a lane (custom or D{n}).</summary>
        public string LaneDisplayName(int lane)
        {
            string custom;
            if (lane >= 0 && _customLaneNames.TryGetValue(lane, out custom)
                && !string.IsNullOrWhiteSpace(custom))
            {
                return custom;
            }
            return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The custom name of a lane (null = the D{n} default).</summary>
        public string LaneNameOf(int lane)
        {
            string custom;
            return lane >= 0 && _customLaneNames.TryGetValue(lane, out custom) ? custom : null;
        }

        /// <summary>R117: set (or clear, with null/blank) a lane's custom
        /// name PROGRAMMATICALLY — a session restore. Never raises
        /// LaneRenamed (a load is not an edit).</summary>
        public void SetLaneName(int lane, string name)
        {
            if (lane < 0 || lane >= LaneCount) return;
            string trimmed = (name ?? "").Trim();
            if (trimmed.Length > 0) _customLaneNames[lane] = trimmed;
            else _customLaneNames.Remove(lane);
            if (_railName[lane] != null) _railName[lane].Text = LaneDisplayName(lane);
        }

        private void BeginLaneRename(int lane)
        {
            if (_renameLane >= 0) CancelLaneRename();
            StackPanel col = _railNameCol[lane];
            TextBlock block = _railName[lane];
            if (col == null || block == null) return;
            _renameLane = lane;
            var box = new TextBox
            {
                Text = LaneNameOf(lane) ?? "",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                MinWidth = 44,
                ToolTip = "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " — Enter accepts, Esc cancels, empty restores D"
                    + lane.ToString(System.Globalization.CultureInfo.InvariantCulture) + "."
            };
            int at = col.Children.IndexOf(block);
            col.Children.RemoveAt(at);
            col.Children.Insert(at, box);
            // typing must never reach the row's drag handler
            box.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; };
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { CommitLaneRename(box.Text); e.Handled = true; }
                else if (e.Key == Key.Escape) { CancelLaneRename(); e.Handled = true; }
            };
            box.LostKeyboardFocus += delegate { CommitLaneRename(box.Text); };
            box.Focus();
            box.SelectAll();
        }

        private void CommitLaneRename(string text)
        {
            int lane = _renameLane;
            if (lane < 0) return;
            _renameLane = -1;
            string trimmed = (text ?? "").Trim();
            if (trimmed.Length > 0) _customLaneNames[lane] = trimmed;
            else _customLaneNames.Remove(lane);
            RebuildRailLayout();   // the name block returns with the new text
            Action<int, string> handler = LaneRenamed;
            if (handler != null) handler(lane, trimmed.Length > 0 ? trimmed : null);
        }

        private void CancelLaneRename()
        {
            if (_renameLane < 0) return;
            _renameLane = -1;
            RebuildRailLayout();   // the name block returns unchanged
        }

        /// <summary>D-4: clear every badge (a new capture rebuilds them).</summary>
        public void ClearLaneBadges()
        {
            for (int lane = 0; lane < LaneCount; lane++) SetLaneBadge(lane, null);
        }

        /// <summary>R237: update the rail's live level badges from the
        /// newest bus word (the host's status cadence calls this).</summary>
        public void SetLaneRailLevels(uint word)
        {
            for (int lane = 0; lane < LaneCount; lane++)
            {
                int bit = (int)((word >> lane) & 1u);
                var badge = _railLevel[lane];
                badge.Text = bit.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var highBrush = new SolidColorBrush(OverviewLaneColors[lane]);
                highBrush.Freeze();
                badge.Foreground = bit != 0
                    ? highBrush
                    : new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA5));
            }
        }

        /// <summary>R237: the newest sample's time (the follow-live
        /// window's right edge).</summary>
        public double LatestSeconds
        {
            get { return _maxTimeSeconds; }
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
                // R85 (S17b5-02): the series are REUSED — one per lane,
                // the capacity GROWS only (never shrinks, never swaps).
                EnsureLaneCapacity(i, fifoCapacity);
                _laneSeries[i].Clear();
                _lanes[i].DataSeries = _laneSeries[i];
                _hasLastLevel[i] = false;
            }
            _position = 0;
            _maxTimeSeconds = 0;
            UpdateNavRegion();
        }

        /// <summary>R85: the ONE series owner — the cached series when its
        /// capacity already covers the need, a fresh (bigger) one only on
        /// a GROW. Every emit rides this door: the payload can never
        /// exceed the FIFO, so eviction is impossible by construction.</summary>
        private void EnsureLaneCapacity(int lane, int needed)
        {
            var current = _laneSeries[lane];
            if (current != null && current.FifoCapacity >= needed) return;
            // R98d (the compile shadow): SciChart's FifoCapacity is
            // NULLABLE (int?) — the grow arithmetic coalesces it (the
            // repo's own idiom, ScopeDemoWindow's `?? 0`); the lifted
            // comparison above stays honest (null -> grow).
            int cap = Math.Max(needed, Math.Max(1024, current != null ? (current.FifoCapacity ?? 0) : 0));
            var fresh = new XyDataSeries<double, double>
            {
                FifoCapacity = cap
            };
            _laneSeries[lane] = fresh;   // the ONE legal recreate: the grow
            _lanes[lane].DataSeries = fresh;
        }

        /// <summary>R85 (S17b5-01): the pixel budget — the payload a lane's
        /// window may carry (HIS threshold: 2x the chart width).</summary>
        private int LaneBudgetPoints()
        {
            return PixelPayloadFactor * (int)Math.Max(100.0, Chart.ActualWidth);
        }

        /// <summary>R85 (S17b5-01): the budget FIFO — max(1024,
        /// 2 x widthPx + 16), N-INDEPENDENT (a 50M-word document costs the
        /// same display memory as a 10k capture). The old law sized the
        /// FIFO at depth + 16 POINTS while a dense lane earns ~2 x depth
        /// points, so SciChart evicted the OLDEST points and the first
        /// half of the waveform silently vanished while the axis showed
        /// the whole capture. Since the law bounds the payload by the
        /// SAME budget, the FIFO can never wrap: the head can never fall
        /// off, at any depth and any zoom.</summary>
        public int BeginStream()
        {
            int cap = Math.Max(1024, LaneBudgetPoints() + 16);
            BeginStream(cap);
            return cap;
        }

        /// <summary>R85 (S17b5-01 + S17b5-02): the LA's finite capture —
        /// the honest facade. The old shape borrowed the rolling stream's
        /// (BeginStream(depth + 16) + ONE exact AppendStream of every
        /// transition — up to ~200k points per lane in a single SciChart
        /// call, x16 lanes): a dense lane wrapped the FIFO and lost its
        /// head. THIS law: the retained capture (D-4) + the budget series
        /// + the view emit — the span always covers 100 % of the capture,
        /// the payload is pixel-bound, and every zoom re-derives from the
        /// words. The rolling AppendStream path (the digital scope's live
        /// windows) keeps its exact old contract.</summary>
        public void ShowCapture(uint[] words, double sampleRateHz)
        {
            ShowCapture(words, sampleRateHz, 0.0);
        }

        /// <summary>R174.1 (his live verdict: «نمودار ریال‌تایم خودش جلو نمی‌ره
        /// — باید بکشمش جلو، انگار سیگنال روی نمودار حرکت می‌کنه»): the same
        /// facade with an ABSOLUTE start time. The live view is a WINDOW on a
        /// growing record, so every repaint must land at the samples' own
        /// place on the time axis; otherwise the picture slides under a fixed
        /// axis and the user has to drag it. t0 = the first retained sample's
        /// time in seconds.</summary>
        private bool _pendingLiveViewport;
        private bool _liveViewportJustFlushed;
        private double _pendingLiveMinSec;
        private double _pendingLiveMaxSec;

        /// <summary>R185: pre-stages the target live follow X-range so the immediately
        /// following ShowCapture(tail, rate, t0) emits ONLY the visible viewport once
        /// instead of 3 redundant passes per tick.</summary>
        public void PrepareLiveViewport(double viewMinSeconds, double viewMaxSeconds)
        {
            if (viewMaxSeconds > viewMinSeconds)
            {
                _pendingLiveViewport = true;
                _pendingLiveMinSec = viewMinSeconds;
                _pendingLiveMaxSec = viewMaxSeconds;
            }
        }

        public void ShowCapture(uint[] words, double sampleRateHz, double t0Seconds)
        {
            _liveViewportJustFlushed = false;
            if (words == null || words.Length == 0) return;
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }
            double t0 = (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds) || t0Seconds < 0.0)
                ? 0.0 : t0Seconds;
            BeginStream();               // the budget capacity, the reused series, the clock reset
            _retainedWords = words;      // D-4: retained for the remap AND the zoom re-derivation
            _retainedRate = sampleRateHz;
            _retainedT0 = t0;
            _position = words.Length;
            // R174.1: the axis' own span is ABSOLUTE too, or a live window's
            // data end would sit at its length instead of its place.
            _maxTimeSeconds = t0 + words.Length / sampleRateHz;
            if (_pendingLiveViewport)
            {
                _pendingLiveViewport = false;
                UpdateNavRegion();
                SetDataEnd(_maxTimeSeconds, null);
                _navX.ViewFromAxis(_pendingLiveMinSec, _pendingLiveMaxSec);
                PushXRange(_pendingLiveMinSec, _pendingLiveMaxSec);
                if (_dataEndSeconds > 0) ClampViewToData();
                FlushViewportLanesNow();
                _liveViewportJustFlushed = true;
                return;
            }
            // R170b: the WHOLE capture, never the stale view — see
            // EmitLanesForRange's note (the triangle at the right edge).
            //
            // R703 (rendering audit M2) narrows WHEN that whole-capture pass is
            // needed. The tail below has always re-emitted the viewport when the
            // axis was already zoomed into a sub-window, and EmitLanesForRange
            // CLEARS and rebuilds everything it owns -- each lane's series, each
            // lane's edge list, the last-level cache -- so in that case every
            // output of the whole-capture pass is overwritten by the refine
            // before anyone can observe it. The nav region is the one thing
            // computed in between, and it is invariant: the left flank is
            // emitted at t0 whenever w0 > 0 and the right flank at the record's
            // last sample whenever w1 < n, so the series spans the whole capture
            // for ANY range (R170b's "the axis never lies"). Measured on the
            // block scan these two passes share, at 5 000 000 samples viewed
            // 33 ms wide: 2.866 ms + 0.020 ms becomes 0.020 ms.
            //
            // The condition is NOT hoisted. _axisXMin/_axisXMax are written by
            // the axis' own VisibleRangeChanged handler, so UpdateNavRegion --
            // which writes VisibleRangeLimit -- may move the view under us. The
            // pre-check only chooses which range to emit FIRST; the decision
            // below is the original one, unmoved, and if the two disagree the
            // whole-capture pass still happens.
            int preW0 = 0, preW1 = words.Length;
            bool refineExpected = AxisAlreadyZoomedInto(t0)
                && TryComputeViewRange(out preW0, out preW1);
            if (refineExpected)
            {
                EmitLanesForRange(preW0, preW1);
            }
            else
            {
                EmitLanesForRange(0, words.Length);
            }
            _emitRangeMemoArmed = true;
            try
            {
                UpdateNavRegion();
                // R153: the capture's own end is the data's end (the law's
                // single source of truth — no caller can forget it).
                SetDataEnd(t0 + words.Length / sampleRateHz, null);
                // R180 / R181: when XAxis is already zoomed into an overlapping sub-window
                // (e.g. StopLive freezing a 5M-sample ring while viewing the newest 33 ms),
                // refine the active viewport immediately; NEVER clobber a Live tail whose t0
                // has advanced past the previous viewport before SetViewWindow(..., false)!
                if (AxisAlreadyZoomedInto(t0))
                {
                    FlushViewportLanesNow();
                }
                else if (refineExpected)
                {
                    // The axis moved between the pre-check and this one, so the
                    // refine that would have replaced the viewport pass is not
                    // going to run. Put the whole capture on the series, exactly
                    // as this method did before R703.
                    _emitRangeMemoArmed = false;
                    EmitLanesForRange(0, words.Length);
                }
            }
            finally
            {
                _emitRangeMemoArmed = false;
            }
        }

        /// <summary>
        /// Append bus words (one uint per sample step, bit k = lane k
        /// level). Time axis = absolute sample time at sampleRateHz.
        /// </summary>
        public void AppendStream(uint[] words, double sampleRateHz)
        {
            if (words == null || words.Length == 0) return;
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }

            double t0 = _position / sampleRateHz;
            // D-4: retain the chunk (the finite-capture law) — a lane remap
            // (reorder/resize) re-emits it at the SAME t0.
            _retainedWords = words;
            _retainedRate = sampleRateHz;
            _retainedT0 = t0;
            EmitChunk(words, sampleRateHz, t0);
            _position += words.Length;
            _maxTimeSeconds = Math.Max(_maxTimeSeconds, _position / sampleRateHz);
            UpdateNavRegion();
            SetDataEnd(_maxTimeSeconds, null);   // R153: the end rides the newest sample
        }

        /// <summary>D-4: the emit pass (AppendStream's old body) — callable
        /// again by RemapLanes at the retained t0. Edge-preserving by
        /// construction; the per-lane transition TIMES are collected for
        /// the hover readout (D-4).</summary>
        private void EmitChunk(uint[] words, double sampleRateHz, double t0)
        {
            double dt = 1.0 / sampleRateHz;

            for (int lane = 0; lane < LaneCount; lane++)
            {
                var series = _lanes[lane].DataSeries as XyDataSeries<double, double>;
                if (series == null)
                {
                    BeginStream(100000);
                    series = (XyDataSeries<double, double>)_lanes[lane].DataSeries;
                }
                if (CompactHiddenLanes && !_laneVisible[lane])
                {
                    series.Clear();
                    _hasLastLevel[lane] = false;
                    continue;
                }

                double baseY = LaneBaseY(lane);   // D-4: the variable-pitch field
                double ampY = LaneAmpOf(lane);
                int firstLevel = LevelOf(words[0], lane);
                int previous = _hasLastLevel[lane] ? _lastLevel[lane] : firstLevel;

                // R237 (the industrial law): PASS 1 — COUNT the real points
                // first (one anchor at the chunk start, two per real
                // transition, one end anchor; the exact geometry PASS 2
                // emits). The periodic patterns repeat their edge count
                // every tick, so the EXACT-SIZE buffers below are reused
                // and the steady state allocates NOTHING (the old code
                // allocated two fresh arrays per lane per tick).
                int pointCount = 1;                                  // the start anchor
                if (firstLevel != previous)
                {
                    pointCount += 1;                                  // the leading vertical
                    // R238 (the machine's guard catch): the count pass MUST
                    // adopt the first sample's level here — without this it
                    // compared the rest of the chunk against the STALE
                    // carried level and double-counted the first-sample
                    // transition (the machine saw 2003 vs 2001; the Python
                    // twin was right, the C# deviated, and the runtime guard
                    // did exactly its job).
                    previous = firstLevel;
                }
                for (int i = 1; i < words.Length; i++)
                {
                    int level = LevelOf(words[i], lane);
                    if (level != previous)
                    {
                        pointCount += 2;                              // horizontal to the edge + vertical at it
                        previous = level;
                    }
                }
                pointCount += 1;                                      // the end anchor
                previous = _hasLastLevel[lane] ? _lastLevel[lane] : firstLevel;

                if (_emitX[lane] == null || _emitX[lane].Length != pointCount)
                {
                    _emitX[lane] = new double[pointCount];
                    _emitY[lane] = new double[pointCount];
                }
                double[] xs = _emitX[lane];
                double[] ys = _emitY[lane];
                int pc = 0;

                // PASS 2 — emit the SAME geometry into the exact buffers.
                // Anchor at the chunk start (connects to the previous
                // chunk; if the level changed at this sample the vertical
                // edge lands exactly on it).
                EmitInto(xs, ys, ref pc, t0, baseY + previous * ampY);
                if (firstLevel != previous)
                {
                    EmitInto(xs, ys, ref pc, t0, baseY + firstLevel * ampY);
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
                        EmitInto(xs, ys, ref pc, x, baseY + previous * ampY);
                        EmitInto(xs, ys, ref pc, x, baseY + level * ampY);
                        previous = level;
                    }
                }

                // End anchor so the final level segment is visible even
                // when the stream stops here.
                EmitInto(xs, ys, ref pc, t0 + (words.Length - 1) * dt, baseY + previous * ampY);

                _lastLevel[lane] = previous;
                _hasLastLevel[lane] = true;

                if (pc != pointCount)
                {
                    throw new InvalidOperationException("The lane emit count disagreed with the count pass (" + pc + " vs " + pointCount + ") — the two-pass law is broken.");
                }
                if (pointCount > 0)
                {
                    // R153: one update per lane chunk (the batch law) — the
                    // axis never sees a half-emitted lane between frames.
                    using (series.SuspendUpdates())
                    {
                        series.Append(xs, ys);   // SciChart copies into its FIFO — the buffers are ours to reuse
                    }
                }
            }

        }

        /// <summary>R85 (S17b5-01 + S17b5-02): the lane re-derivation —
        /// the retained capture (D-4) re-emitted for the CURRENT view at
        /// the pixel budget. THE LAW: the view window's exact geometry
        /// when it fits the budget (the identity — sparse captures and
        /// deep-zoom windows draw exactly the old law's points); integer
        /// min/max blocks when it does not (PoolGrid's own shape — a
        /// mixed block draws BOTH levels, the dense-activity bar; the end
        /// anchor keeps the view edge honest); the flank anchors keep the
        /// drawn span EXACTLY [x0, x(N-1)] at every zoom (his 99.9 % test
        /// passes at 100 %); the transition list stays EXACT under
        /// pooling (the hover readout and the marker snapping read the
        /// DATA, never the pixels); the two-pass count guard survives
        /// (R237); the payload rides the SAME reused series (Clear +
        /// Append — a new series only when the capacity must grow).</summary>
        /// <summary>R703: the view-clipping arithmetic, lifted out of
        /// <see cref="EmitLanesForView"/> unchanged so that ShowCapture can ask
        /// for the SAME range the refine will ask for. One definition, two
        /// callers -- two copies of this clipping would be two chances to
        /// disagree about which samples the viewport covers.</summary>
        private bool TryComputeViewRange(out int w0, out int w1)
        {
            w0 = 0;
            w1 = 0;
            if (_retainedWords == null || _retainedWords.Length == 0 || !(_retainedRate > 0)) return false;
            uint[] words = _retainedWords;
            int n = words.Length;
            double dt = 1.0 / _retainedRate;
            double t0 = _retainedT0;
            double spanSeconds = t0 + (n - 1) * dt;

            // the window: the current X view clipped to the capture; the
            // whole span before a view exists (the first render).
            w1 = n;
            if (_axisXMax > _axisXMin)
            {
                if (_axisXMin > t0)
                {
                    w0 = (int)Math.Floor((_axisXMin - t0) / dt);
                    if (w0 < 0) w0 = 0;
                    if (w0 > n - 1) w0 = n - 1;
                }
                if (_axisXMax < spanSeconds)
                {
                    w1 = (int)Math.Ceiling((_axisXMax - t0) / dt) + 1;   // one sample of pan headroom past the edge
                    if (w1 > n) w1 = n;
                    if (w1 <= w0) w1 = w0 + 1;
                }
            }
            return true;
        }

        /// <summary>R703: the condition ShowCapture has always used to decide
        /// that the axis is already zoomed into an overlapping sub-window of
        /// the capture being published. Lifted into one predicate so the
        /// pre-check and the post-check cannot drift apart.</summary>
        private bool AxisAlreadyZoomedInto(double t0)
        {
            return ((NumericAxis)Chart.XAxis).AutoRange == AutoRange.Never
                && _axisXMax > _axisXMin
                && _axisXMax > t0 + 1e-12
                && _axisXMin < _maxTimeSeconds - 1e-12;
        }

        private void EmitLanesForView()
        {
            int w0, w1;
            if (!TryComputeViewRange(out w0, out w1)) return;
            EmitLanesForRange(w0, w1);
        }

        /// <summary>R170b (his bench, second report: «تا خط‌چین سفید اولی اوکی،
        /// بعدش … شیب مثلثی»). THE BUG WAS HERE, in the ORDER of two old
        /// decisions: ShowCapture emitted only the CURRENT axis window (the
        /// PREVIOUS capture's view), then the new span was pushed — so the
        /// series held the old window's samples and the "right flank" point
        /// (the capture's very end) was joined to them by ONE long straight
        /// line: a triangle from the last real sample to 0 or 1 at the far
        /// right. Nothing repainted it until a resize or a refresh forced a
        /// full pass. The emit is now callable for an EXPLICIT sample range,
        /// and ShowCapture always passes the WHOLE capture.</summary>
        /// <summary>R180 / R182: declare unbroken hardware DMA burst geometry on the
        /// retained capture (0 = contiguous record). When > 1 or explicit
        /// <paramref name="segmentStarts"/> are supplied, traces break cleanly
        /// at burst seams instead of welding half-pulses across dead time.</summary>
        public void SetCaptureSegments(int segmentLength, int segmentOffset)
        {
            SetCaptureSegments(segmentLength, segmentOffset, null);
        }

        public void SetCaptureSegments(int segmentLength, int segmentOffset, int[] segmentStarts)
        {
            _segmentLength = segmentLength > 1 ? segmentLength : 0;
            _segmentOffset = _segmentLength > 1
                ? (((segmentOffset % _segmentLength) + _segmentLength) % _segmentLength)
                : 0;
            // A non-null empty list explicitly means one contiguous segment.
            // Keep a private copy so the cache cannot be invalidated by a caller.
            _segmentStarts = segmentStarts == null ? null : (int[])segmentStarts.Clone();
            _chartSeamCache = null;
            _chartSeamCacheSamples = -1;
        }

        private int[] BuildChartSeams(int totalSamples)
        {
            if (_chartSeamCache == null || _chartSeamCacheSamples != totalSamples)
            {
                _chartSeamCache = LogicFilter.BuildSeamIndexArray(totalSamples,
                    _segmentLength, _segmentOffset, _segmentStarts);
                _chartSeamCacheSamples = totalSamples;
            }
            return _chartSeamCache;
        }

        private static int FindFirstSeamAtOrAbove(int[] seams, int target)
        {
            int lo = 0;
            int hi = seams.Length;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (seams[mid] < target) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private void EmitLanesForRange(int w0, int w1)
        {
            if (_retainedWords == null || _retainedWords.Length == 0 || !(_retainedRate > 0)) return;
            uint[] words = _retainedWords;
            int n = words.Length;
            double dt = 1.0 / _retainedRate;
            double t0 = _retainedT0;
            if (w0 < 0) w0 = 0;
            if (w1 > n) w1 = n;
            if (w1 <= w0) w1 = Math.Min(n, w0 + 1);
            if (w1 <= w0) return;
            int widthPx = (int)Math.Max(100.0, Chart.ActualWidth);
            int budget = PixelPayloadFactor * widthPx;
            // R703 (rendering audit M2): ShowCapture still runs its refine
            // unchanged -- that call also flushes the pending BAND LOD, so it
            // must not be skipped -- but when the geometry it asks for is the
            // geometry already on the series, re-deriving it is pure waste.
            // The inputs that decide this pass's output are the range, the
            // pixel width, the visible lanes and the retained words; the first
            // three are compared here and the fourth cannot change inside the
            // armed window. UpdateNavRegion still runs, so the early return is
            // indistinguishable from doing the whole pass again.
            uint visibleMask = 0u;
            for (int maskLane = 0; maskLane < LaneCount; maskLane++)
            {
                if (_laneVisible[maskLane]) visibleMask |= (1u << maskLane);
            }
            if (_emitRangeMemoArmed
                && w0 == _emitRangeMemoW0
                && w1 == _emitRangeMemoW1
                && widthPx == _emitRangeMemoWidthPx
                && visibleMask == _emitRangeMemoVisible)
            {
                UpdateNavRegion();
                return;
            }
            _emitRangeMemoW0 = w0;
            _emitRangeMemoW1 = w1;
            _emitRangeMemoWidthPx = widthPx;
            _emitRangeMemoVisible = visibleMask;
            int[] seams = BuildChartSeams(n);
            int seamStartIdx = FindFirstSeamAtOrAbove(seams, w0 + 1);
            bool w0IsSeam = w0 > 0
                && seamStartIdx > 0
                && seams[seamStartIdx - 1] == w0;
            if (!w0IsSeam && w0 > 0)
            {
                int w0Pos = FindFirstSeamAtOrAbove(seams, w0);
                if (w0Pos < seams.Length && seams[w0Pos] == w0) w0IsSeam = true;
            }

            // R180 / R182: single-pass bitwise scan across all 16 lanes when
            // (w1 - w0) > FastPoolThreshold. Tracks exact transitions per lane
            // up to budget so sparse/medium signals (e.g. 200 Hz..10 kHz over 5M
            // samples) render 100% EXACT non-pooled digital steps in ~2 ms, while
            // ultra-dense signals (> budget points) use direction-preserving,
            // seam-breaking envelopes without edge-reversal spikes.
            bool fastBlockReady = (w1 - w0) > FastPoolThreshold && budget >= 8;
            int fastBlocks = 0;
            if (fastBlockReady)
            {
                fastBlocks = Math.Min(Math.Min(widthPx, w1 - w0), (budget - 1) / 3);
                if (fastBlocks <= 0)
                {
                    fastBlockReady = false;
                }
                else
                {
                    if (_fastBlockOr == null || _fastBlockOr.Length < fastBlocks)
                    {
                        _fastBlockFirstWord = new uint[fastBlocks];
                        _fastBlockOr = new uint[fastBlocks];
                        _fastBlockAnd = new uint[fastBlocks];
                        _fastBlockEndWord = new uint[fastBlocks];
                        _fastBlockHasSeam = new bool[fastBlocks];
                    }
                    for (int lane = 0; lane < LaneCount; lane++)
                    {
                        _fastLaneEvents[lane].Clear();
                        _fastLaneOverflow[lane] = false;
                        _fastLanePointEst[lane] = 3; // start anchor + leading step headroom + end anchor
                    }
                    uint exactTrackMask = (1u << LaneCount) - 1u;
                    if (CompactHiddenLanes)
                    {
                        uint visMask = 0u;
                        for (int lane = 0; lane < LaneCount; lane++)
                        {
                            if (_laneVisible[lane]) visMask |= (1u << lane);
                        }
                        exactTrackMask &= visMask;
                    }
                    int seamCur = seamStartIdx;
                    uint prevW = words[w0] & exactTrackMask;

                    for (int c = 0; c < fastBlocks; c++)
                    {
                        int blkS = w0 + (int)((long)c * (w1 - w0) / fastBlocks);
                        int blkE = Math.Max(blkS + 1, w0 + (int)((long)(c + 1) * (w1 - w0) / fastBlocks));
                        if (blkE > w1) blkE = w1;
                        uint firstW = words[blkS];
                        uint accOr = firstW;
                        uint accAnd = firstW;
                        bool blkSeam = false;

                        int startI = c == 0 ? (blkS + 1) : blkS;
                        for (int i = startI; i < blkE; i++)
                        {
                            uint w = words[i];
                            accOr |= w;
                            accAnd &= w;

                            if (seamCur < seams.Length && i == seams[seamCur])
                            {
                                seamCur++;
                                blkSeam = true;
                                if (exactTrackMask != 0u)
                                {
                                    int encSeam = -(i + 1);
                                    for (int lane = 0; lane < LaneCount; lane++)
                                    {
                                        uint bit = 1u << lane;
                                        if ((exactTrackMask & bit) == 0u) continue;
                                        _fastLanePointEst[lane] += 3;
                                        if (_fastLanePointEst[lane] > budget)
                                        {
                                            _fastLaneOverflow[lane] = true;
                                            exactTrackMask &= ~bit;
                                        }
                                        else
                                        {
                                            _fastLaneEvents[lane].Add(encSeam);
                                        }
                                    }
                                }
                                prevW = w & ((1u << LaneCount) - 1u);
                                continue;
                            }

                            uint curMasked = w & ((1u << LaneCount) - 1u);
                            uint diff = (curMasked ^ prevW) & exactTrackMask;
                            prevW = curMasked;
                            if (diff != 0u)
                            {
                                int lane = 0;
                                while (diff != 0u && lane < LaneCount)
                                {
                                    if ((diff & 1u) != 0u)
                                    {
                                        _fastLanePointEst[lane] += 2;
                                        if (_fastLanePointEst[lane] > budget)
                                        {
                                            _fastLaneOverflow[lane] = true;
                                            exactTrackMask &= ~(1u << lane);
                                        }
                                        else
                                        {
                                            _fastLaneEvents[lane].Add(i);
                                        }
                                    }
                                    diff >>= 1;
                                    lane++;
                                }
                            }
                        }
                        int eEndIdx = Math.Min(blkE, w1) - 1;
                        if (eEndIdx < blkS) eEndIdx = blkS;
                        _fastBlockFirstWord[c] = firstW;
                        _fastBlockOr[c] = accOr;
                        _fastBlockAnd[c] = accAnd;
                        _fastBlockEndWord[c] = words[eEndIdx];
                        _fastBlockHasSeam[c] = blkSeam;
                    }
                }
            }

            // R705j2 (m2): zeroed before the pass, published after it, so the
            // flag always describes the emission a reader just saw.
            int pooledLanesThisEmit = 0;
            for (int lane = 0; lane < LaneCount; lane++)
            {
                if (CompactHiddenLanes && !_laneVisible[lane])
                {
                    var hiddenSeries = _lanes[lane].DataSeries as XyDataSeries<double, double>;
                    if (hiddenSeries != null) hiddenSeries.Clear();
                    _hasLastLevel[lane] = false;
                    continue;
                }
                double baseY = LaneBaseY(lane);
                double ampY = LaneAmpOf(lane);
                int firstLevel = LevelOf(words[w0], lane);
                int seam = (w0 > 0 && !w0IsSeam)
                    ? LevelOf(words[w0 - 1], lane) : firstLevel;

                int previous = seam;
                int pointCount = 1;                                   // the start anchor
                int blocks = 0;
                bool useFastExact = fastBlockReady && !_fastLaneOverflow[lane];

                if (fastBlockReady && _fastLaneOverflow[lane])
                {
                    pointCount = budget + 1;                          // route into direction-safe pooled envelope
                }
                else if (useFastExact)
                {
                    if (firstLevel != previous)
                    {
                        pointCount += 1;
                        previous = firstLevel;
                    }
                    List<int> evs = _fastLaneEvents[lane];
                    for (int eIdx = 0; eIdx < evs.Count; eIdx++)
                    {
                        int ev = evs[eIdx];
                        if (ev < 0)
                        {
                            int sSample = (-ev) - 1;
                            pointCount += 6;
                            previous = LevelOf(words[sSample], lane);
                        }
                        else
                        {
                            pointCount += 2;
                            previous = LevelOf(words[ev], lane);
                        }
                    }
                    pointCount += 1;                                  // the end anchor
                }
                else
                {
                    // ---- PASS 1 (the R237 two-pass law): the exact count and
                    // the EXACT edge walk (the readout is data, never pixels).
                    if (firstLevel != previous)
                    {
                        pointCount += 1;                                  // the leading vertical (the seam)
                        previous = firstLevel;
                    }
                    int seamCur = seamStartIdx;
                    for (int i = w0 + 1; i < w1; i++)
                    {
                        int level = LevelOf(words[i], lane);
                        if (seamCur < seams.Length && i == seams[seamCur])
                        {
                            seamCur++;
                            pointCount += 6;                              // burst seam vertical tick + NaN break
                            previous = level;
                            continue;
                        }
                        if (level != previous)
                        {
                            pointCount += 2;
                            previous = level;
                        }
                    }
                    pointCount += 1;                                      // the end anchor
                }

                bool pooled = pointCount > budget;
                if (pooled)
                {
                    // R705j2 (m2): counted here, where the decision is
                    // actually made, rather than re-derived by a caller from
                    // sample counts and budgets it would have to guess at.
                    pooledLanesThisEmit++;
                    blocks = Math.Min(Math.Min(widthPx, w1 - w0), (budget - 1) / 3);
                    pointCount = 1;                                   // the end anchor
                    pointCount += blocks * 3;
                }
                int flank = (w0 > 0 ? 2 : 0) + (w1 < n ? 1 : 0);
                pointCount += flank;

                if (_emitX[lane] == null || _emitX[lane].Length != pointCount)
                {
                    _emitX[lane] = new double[pointCount];
                    _emitY[lane] = new double[pointCount];
                }
                double[] xs = _emitX[lane];
                double[] ys = _emitY[lane];
                int pc = 0;

                // ---- the left flank: the capture's start level + the seam
                // (the drawn span starts at x0 — the axis never lies).
                if (w0 > 0)
                {
                    EmitInto(xs, ys, ref pc, t0, baseY + LevelOf(words[0], lane) * ampY);
                    EmitInto(xs, ys, ref pc, t0 + w0 * dt, w0IsSeam ? double.NaN : (baseY + seam * ampY));
                }

                // ---- PASS 2: the SAME geometry, emitted.
                if (!pooled)
                {
                    previous = seam;
                    EmitInto(xs, ys, ref pc, t0 + w0 * dt, baseY + previous * ampY);
                    if (firstLevel != previous)
                    {
                        EmitInto(xs, ys, ref pc, t0 + w0 * dt, baseY + firstLevel * ampY);
                        previous = firstLevel;
                    }
                    if (useFastExact)
                    {
                        List<int> evs = _fastLaneEvents[lane];
                        for (int eIdx = 0; eIdx < evs.Count; eIdx++)
                        {
                            int ev = evs[eIdx];
                            if (ev < 0)
                            {
                                int sSample = (-ev) - 1;
                                int sLvl = LevelOf(words[sSample], lane);
                                double xL = t0 + (sSample - 0.80) * dt;
                                double xT = t0 + (sSample - 0.45) * dt;
                                double xR = t0 + sSample * dt;
                                EmitInto(xs, ys, ref pc, xL, baseY + previous * ampY);
                                EmitInto(xs, ys, ref pc, xL, double.NaN);
                                // R612: the seam mark. See SeamTickOvershoot.
                                EmitInto(xs, ys, ref pc, xT, baseY - SeamTickOvershoot * ampY);
                                EmitInto(xs, ys, ref pc, xT, baseY + (1.0 + SeamTickOvershoot) * ampY);
                                EmitInto(xs, ys, ref pc, xT, double.NaN);
                                EmitInto(xs, ys, ref pc, xR, baseY + sLvl * ampY);
                                previous = sLvl;
                            }
                            else
                            {
                                int eLvl = LevelOf(words[ev], lane);
                                double x = t0 + ev * dt;
                                EmitInto(xs, ys, ref pc, x, baseY + previous * ampY);
                                EmitInto(xs, ys, ref pc, x, baseY + eLvl * ampY);
                                previous = eLvl;
                            }
                        }
                    }
                    else
                    {
                        int seamCur = seamStartIdx;
                        for (int i = w0 + 1; i < w1; i++)
                        {
                            int level = LevelOf(words[i], lane);
                            if (seamCur < seams.Length && i == seams[seamCur])
                            {
                                seamCur++;
                                double xL = t0 + (i - 0.80) * dt;
                                double xT = t0 + (i - 0.45) * dt;
                                double xR = t0 + i * dt;
                                EmitInto(xs, ys, ref pc, xL, baseY + previous * ampY);
                                EmitInto(xs, ys, ref pc, xL, double.NaN);
                                // R612: the seam mark. See SeamTickOvershoot.
                                EmitInto(xs, ys, ref pc, xT, baseY - SeamTickOvershoot * ampY);
                                EmitInto(xs, ys, ref pc, xT, baseY + (1.0 + SeamTickOvershoot) * ampY);
                                EmitInto(xs, ys, ref pc, xT, double.NaN);
                                EmitInto(xs, ys, ref pc, xR, baseY + level * ampY);
                                previous = level;
                                continue;
                            }
                            if (level != previous)
                            {
                                double x = t0 + i * dt;
                                EmitInto(xs, ys, ref pc, x, baseY + previous * ampY);
                                EmitInto(xs, ys, ref pc, x, baseY + level * ampY);
                                previous = level;
                            }
                        }
                    }
                    EmitInto(xs, ys, ref pc, t0 + (w1 - 1) * dt, baseY + previous * ampY);
                    _lastLevel[lane] = previous;
                }
                else
                {
                    int seamCur = seamStartIdx;
                    for (int c = 0; c < blocks; c++)
                    {
                        int s = w0 + (int)((long)c * (w1 - w0) / blocks);
                        int e = Math.Max(s + 1, w0 + (int)((long)(c + 1) * (w1 - w0) / blocks));
                        if (e > w1) e = w1;
                        int eEnd = Math.Min(e, w1) - 1;
                        if (eEnd < s) eEnd = s;

                        int startLvl;
                        int lo;
                        int hi;
                        int endLvl;
                        bool hasSeam = false;

                        if (fastBlockReady && blocks == fastBlocks)
                        {
                            startLvl = (int)((_fastBlockFirstWord[c] >> lane) & 1u);
                            lo = (int)((_fastBlockAnd[c] >> lane) & 1u);
                            hi = (int)((_fastBlockOr[c] >> lane) & 1u);
                            endLvl = (int)((_fastBlockEndWord[c] >> lane) & 1u);
                            hasSeam = _fastBlockHasSeam[c];
                        }
                        else
                        {
                            startLvl = LevelOf(words[s], lane);
                            lo = startLvl;
                            hi = startLvl;
                            while (seamCur < seams.Length && seams[seamCur] < s) seamCur++;
                            for (int i = s + 1; i < e; i++)
                            {
                                if (seamCur < seams.Length && i == seams[seamCur])
                                {
                                    seamCur++;
                                    hasSeam = true;
                                }
                                int level = LevelOf(words[i], lane);
                                if (level < lo) lo = level;
                                if (level > hi) hi = level;
                            }
                            endLvl = LevelOf(words[eEnd], lane);
                        }

                        if (hasSeam)
                        {
                            EmitInto(xs, ys, ref pc, t0 + s * dt, baseY + startLvl * ampY);
                            EmitInto(xs, ys, ref pc, t0 + s * dt, double.NaN);
                            EmitInto(xs, ys, ref pc, t0 + eEnd * dt, baseY + endLvl * ampY);
                        }
                        else if (startLvl == 0)
                        {
                            EmitInto(xs, ys, ref pc, t0 + s * dt, baseY + lo * ampY);
                            EmitInto(xs, ys, ref pc, t0 + s * dt, baseY + hi * ampY);
                            EmitInto(xs, ys, ref pc, t0 + eEnd * dt, baseY + endLvl * ampY);
                        }
                        else
                        {
                            int firstBar = hi;
                            int secondBar = lo;
                            EmitInto(xs, ys, ref pc, t0 + s * dt, baseY + firstBar * ampY);
                            EmitInto(xs, ys, ref pc, t0 + s * dt, baseY + secondBar * ampY);
                            EmitInto(xs, ys, ref pc, t0 + eEnd * dt, baseY + endLvl * ampY);
                        }
                    }
                    int lastLevel = LevelOf(words[w1 - 1], lane);
                    EmitInto(xs, ys, ref pc, t0 + (w1 - 1) * dt, baseY + lastLevel * ampY);
                    _lastLevel[lane] = lastLevel;
                }
                _hasLastLevel[lane] = true;

                // ---- the right flank: the capture's end level.
                if (w1 < n)
                {
                    EmitInto(xs, ys, ref pc, t0 + (n - 1) * dt, baseY + LevelOf(words[n - 1], lane) * ampY);
                }

                if (pc != pointCount)
                {
                    throw new InvalidOperationException("The lane emit count disagreed with the count pass (" + pc + " vs " + pointCount + ") — the two-pass law is broken.");
                }

                // the reused series at the right capacity — the payload can
                // never exceed the FIFO (eviction is impossible by law).
                EnsureLaneCapacity(lane, pointCount);
                var series = _laneSeries[lane];
                // R153: Clear+Append is ONE update — the axis never sees
                // the empty/partial series in between (the R282at-B23
                // batch law, the same one SimpleLineChart rides).
                using (series.SuspendUpdates())
                {
                    series.Clear();
                    if (pointCount > 0)
                    {
                        series.Append(xs, ys);
                    }
                }
            }
            // R705j2 (m2): published after the pass, so the flag describes
            // the emission the caller just received.
            LastEmitPooledLanes = pooledLanesThisEmit;
            LastEmitWasPooled = pooledLanesThisEmit > 0;
            UpdateNavRegion();
        }

        /// <summary>R85 / R180: coalesce rapid viewport changes on the dedicated
        /// 16 ms (60 Hz) _laneLodTimer so digital edges stay razor-sharp during zoom/pan.</summary>
        private void ScheduleLaneLod()
        {
            _laneLodPending = true;
            _laneLodTimer.Stop();
            _laneLodTimer.Start();
        }

        private void RequestViewportLaneLod()
        {
            _laneLodPending = true;
            _laneLodTimer.Stop();
            _laneLodTimer.Start();
        }

        private void FlushViewportLanesNow()
        {
            if (_laneLodTimer != null) _laneLodTimer.Stop();
            _laneLodPending = true;
            OnBandLodTick(this, EventArgs.Empty);
        }

        private void OnLaneLodTick(object sender, EventArgs e)
        {
            _laneLodTimer.Stop();
            if (_laneLodPending)
            {
                OnBandLodTick(this, EventArgs.Empty);
            }
        }

        /// <summary>Raised while/after a time marker is dragged (slot, seconds).</summary>
        public event Action<int, double> TimeMarkerMoved;

        /// <summary>R80: an inline decoder band was clicked (lane, band start seconds).
        /// Merged LOD blocks report their FIRST band's start.</summary>
        public event Action<int, double> DecoderBandClicked;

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
                StrokeThickness = 1,
                ShowLabel = false   // R150: the stock label bled over the rail at the edge
            };
            marker.DragDelta += delegate
            {
                ClampTimeMarkersToView();   // R150: dragged-out clamps LIVE
                OnTimeMarkerMoved(slot);
            };
            marker.DragEnded += delegate
            {
                ClampTimeMarkersToView();   // R149: never park outside
                OnTimeMarkerMoved(slot);
            };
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

        // ==================================================================
        // D-6: MEASUREMENT REGIONS — the glass boxes (his Logic-2 spec:
        // «پنجره شیشه شفاف و مستطیلی روی سیگنالش
        // می‌کشه ... قابلیت کم و زیاد کردن هم هست»): a
        // translucent X-span over the whole lane stack — editable (drag
        // = move, the edge handles resize; the verified marker pattern:
        // IsEditable + XyDirection + DragEnded), raising
        // MeasureRegionChanged when a drag ends so the cards re-read.
        // ==================================================================
        private readonly List<BoxAnnotation> _measureRegions = new List<BoxAnnotation>();

        /// <summary>A measurement region moved or was resized (drag ended).</summary>
        public event Action MeasureRegionChanged;

        /// <summary>Add a glass region [startSeconds..endSeconds] over the
        /// whole lane stack; returns its stable id.</summary>
        public int AddMeasureRegion(double startSeconds, double endSeconds)
        {
            if (endSeconds < startSeconds)
            {
                double tmp = startSeconds; startSeconds = endSeconds; endSeconds = tmp;
            }
            var box = new BoxAnnotation
            {
                X1 = startSeconds,
                X2 = endSeconds,
                Y1 = 0,
                Y2 = LaneFieldSpan(),
                Background = new SolidColorBrush(Color.FromArgb(0x16, 0x9A, 0xD8, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6A, 0xB8, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                IsEditable = true,
                DragDirections = SciChart.Charting.XyDirection.XDirection
            };
            box.DragEnded += delegate
            {
                // keep X1 < X2 (a drag may flip the box)
                double a = Convert.ToDouble(box.X1), b = Convert.ToDouble(box.X2);
                if (b < a) { box.X1 = b; box.X2 = a; }
                var handler = MeasureRegionChanged;
                if (handler != null) handler();
            };
            _measureRegions.Add(box);
            Chart.Annotations.Add(box);
            return _measureRegions.Count - 1;
        }

        /// <summary>The region's current span; false when the id is dead.</summary>
        public bool TryGetMeasureRegion(int id, out double startSeconds, out double endSeconds)
        {
            startSeconds = endSeconds = 0;
            if (id < 0 || id >= _measureRegions.Count || _measureRegions[id] == null) return false;
            try
            {
                startSeconds = Convert.ToDouble(_measureRegions[id].X1);
                endSeconds = Convert.ToDouble(_measureRegions[id].X2);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Remove one region (the ids stay stable; gaps are honest).</summary>
        public void RemoveMeasureRegion(int id)
        {
            if (id < 0 || id >= _measureRegions.Count || _measureRegions[id] == null) return;
            Chart.Annotations.Remove(_measureRegions[id]);
            _measureRegions[id] = null;
        }

        /// <summary>Remove every region.</summary>
        public void ClearMeasureRegions()
        {
            foreach (BoxAnnotation box in _measureRegions)
            {
                if (box != null) Chart.Annotations.Remove(box);
            }
            _measureRegions.Clear();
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

        /// <summary>R149: keep every time marker inside the visible
        /// window intersected with the data extent. A marker left
        /// behind by a pan/zoom used to keep painting at its (now
        /// off-screen) data position — SciChart maps it into the
        /// surface's left margin, over the Y axis and against the
        /// lane rail (his bench visual bug). The clamp rides the same
        /// edge with a small inset so the line and its drag handle
        /// stay fully inside the plot; a clamped marker reports its
        /// move, so readouts never show an invisible position. When
        /// both markers collapse onto one edge they keep a minimal
        /// separation (A left of B when the window allows it).</summary>
        private void ClampTimeMarkersToView()
        {
            if (Chart == null || (_timeMarkers[0] == null && _timeMarkers[1] == null)) return;
            var range = ((NumericAxis)Chart.XAxis).VisibleRange;
            if (range == null) return;
            double viewLo = Convert.ToDouble(range.Min);
            double viewHi = Convert.ToDouble(range.Max);
            if (!(viewHi > viewLo)) return;
            double lo = Math.Max(0.0, viewLo);
            double hi = _maxTimeSeconds > 0 ? Math.Min(_maxTimeSeconds, viewHi) : viewHi;
            if (!(hi > lo)) return;
            double inset = (viewHi - viewLo) * 0.005;
            double cLo = lo + inset, cHi = hi - inset;
            if (cHi < cLo) { cLo = lo; cHi = hi; }
            double? a = TimeMarkerPosition(0);
            double? b = TimeMarkerPosition(1);
            if (a != null) a = Math.Max(cLo, Math.Min(cHi, a.Value));
            if (b != null) b = Math.Max(cLo, Math.Min(cHi, b.Value));
            if (a != null && b != null && Math.Abs(b.Value - a.Value) < inset)
            {
                // both rode the same edge: keep them distinguishable
                if (b.Value + inset <= cHi) b = b.Value + inset;
                else if (a.Value - inset >= cLo) a = a.Value - inset;
            }
            foreach (BoxAnnotation box in _measureRegions)
            {
                if (box == null) continue;
                double x1 = Convert.ToDouble(box.X1);
                double x2 = Convert.ToDouble(box.X2);
                double nx1 = Math.Max(cLo, Math.Min(cHi, x1));
                double nx2 = Math.Max(cLo, Math.Min(cHi, x2));
                if (nx1 != x1 || nx2 != x2)
                {
                    box.X1 = nx1;
                    box.X2 = nx2;
                }
            }
            for (int slot = 0; slot < 2; slot++)
            {
                double? want = slot == 0 ? a : b;
                if (want == null || _timeMarkers[slot] == null) continue;
                double cur = Convert.ToDouble(_timeMarkers[slot].X1);
                if (Math.Abs(cur - want.Value) > 1e-12 * Math.Max(1.0, Math.Abs(want.Value)))
                {
                    _timeMarkers[slot].X1 = want.Value;
                    OnTimeMarkerMoved(slot);
                }
            }
        }

        /// <summary>R194: decoder-overlay controls mirror the Encoder guide.
        /// Word spans are per decoder annotation; bit grid/value badges appear
        /// only where that decoder supplied exact bit-cell timings.</summary>
        public void SetDecoderGuideOptions(bool showBitGrid, bool showBitValues, bool showWordSpans)
        {
            if (_decoderShowBitGrid == showBitGrid
                && _decoderShowBitValues == showBitValues
                && _decoderShowWordSpans == showWordSpans) return;
            _decoderShowBitGrid = showBitGrid;
            _decoderShowBitValues = showBitValues;
            _decoderShowWordSpans = showWordSpans;
            RebuildDecoderBandIndex(_decoderBands);
            RenderBandsForViewport();
        }

        /// <summary>Apply one visibility triple per decoder stack entry.
        /// Other instances and the underlying decode/table are unaffected.</summary>
        public void SetDecoderInstanceGuideOptions(IList<DecoderGuideOptions> options)
        {
            _decoderInstanceOptions.Clear();
            if (options != null)
            {
                foreach (DecoderGuideOptions option in options)
                    _decoderInstanceOptions.Add(option == null ? null
                        : new DecoderGuideOptions(option.WordSpans, option.BitGrid, option.BitValues));
            }
            RebuildDecoderBandIndex(_decoderBands);
            RenderBandsForViewport();
        }

        private bool ShowBandGrid(LaneBand band)
        {
            return DecoderBandPolicy.ShowBitGrid(band, _decoderInstanceOptions, _decoderShowBitGrid);
        }

        private bool ShowBandValue(LaneBand band)
        {
            return DecoderBandPolicy.ShowBitValue(band, _decoderInstanceOptions, _decoderShowBitValues);
        }

        private bool ShowBand(LaneBand band)
        {
            return DecoderBandPolicy.ShowBand(band, _decoderInstanceOptions,
                _decoderShowBitGrid, _decoderShowBitValues, _decoderShowWordSpans);
        }

        /// <summary>
        /// Replace all inline decoder bands (stage 6.2; R80: LOD). The FULL
        /// list is kept and rendered at the CURRENT zoom level — bands too
        /// narrow for the viewport merge into "N×" blocks per lane, labels
        /// hide below ~40 px, and the merge threshold doubles until the box
        /// count fits the budget. null clears them.
        /// </summary>
        public void SetDecoderBands(IList<LaneBand> bands)
        {
            _decoderBands = bands;
            _bandsOffered = bands != null ? bands.Count : 0;   // R714 (C/M1)
            RebuildDecoderBandIndex(bands);
            RenderBandsForViewport();
        }

        /// <summary>Build a lane/time index once per decode update so hover
        /// can reveal the exact decoded value even when zoom-LOD hides labels.
        /// The prefix maximum makes the query stop as soon as no earlier band
        /// can overlap the cursor time.</summary>
        private void RebuildDecoderBandIndex(IList<LaneBand> bands)
        {
            _decoderBandIndex.Clear();
            Array.Clear(_decoderTrackCounts, 0, _decoderTrackCounts.Length);
            for (int lane = 0; lane < LaneCount; lane++)
                _decoderTrackSlots[lane] = new Dictionary<int, int>();
            if (bands == null) return;
            double[] gaps = DecoderGapTimes();
            for (int i = 0; i < bands.Count; i++)
            {
                LaneBand band = bands[i];
                if (band == null || band.Lane < 0 || band.Lane >= LaneCount || !ShowBand(band)
                    || double.IsNaN(band.StartSeconds) || double.IsInfinity(band.StartSeconds)
                    || double.IsNaN(band.EndSeconds) || double.IsInfinity(band.EndSeconds)
                    || band.EndSeconds < band.StartSeconds
                    || DecoderBandPolicy.CrossesGap(band.StartSeconds, band.EndSeconds, gaps)) continue;
                DecoderBandLaneIndex laneIndex;
                if (!_decoderBandIndex.TryGetValue(band.Lane, out laneIndex))
                {
                    laneIndex = new DecoderBandLaneIndex();
                    _decoderBandIndex.Add(band.Lane, laneIndex);
                }
                laneIndex.Bands.Add(band);
                if (!_decoderTrackSlots[band.Lane].ContainsKey(band.Track))
                    _decoderTrackSlots[band.Lane].Add(band.Track, 0);
            }
            for (int lane = 0; lane < LaneCount; lane++)
            {
                var tracks = new List<int>(_decoderTrackSlots[lane].Keys);
                tracks.Sort();
                for (int slot = 0; slot < tracks.Count; slot++)
                    _decoderTrackSlots[lane][tracks[slot]] = slot;
                _decoderTrackCounts[lane] = tracks.Count;
            }
            foreach (DecoderBandLaneIndex laneIndex in _decoderBandIndex.Values)
            {
                laneIndex.Bands.Sort(delegate(LaneBand a, LaneBand b)
                {
                    int byStart = a.StartSeconds.CompareTo(b.StartSeconds);
                    return byStart != 0 ? byStart : a.EndSeconds.CompareTo(b.EndSeconds);
                });
                laneIndex.PrefixMaxEnd = new double[laneIndex.Bands.Count];
                double maxEnd = double.NegativeInfinity;
                for (int i = 0; i < laneIndex.Bands.Count; i++)
                {
                    maxEnd = Math.Max(maxEnd, laneIndex.Bands[i].EndSeconds);
                    laneIndex.PrefixMaxEnd[i] = maxEnd;
                }
            }
        }

        private string DecoderTextAt(int lane, double seconds)
        {
            DecoderBandLaneIndex laneIndex;
            if (!_decoderBandIndex.TryGetValue(lane, out laneIndex)
                || laneIndex.Bands.Count == 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
                return string.Empty;
            int lo = 0, hi = laneIndex.Bands.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (laneIndex.Bands[mid].StartSeconds <= seconds) lo = mid + 1;
                else hi = mid;
            }
            var labels = new List<string>(3);
            bool more = false;
            int scanned = 0;
            for (int i = lo - 1; i >= 0; i--)
            {
                if (laneIndex.PrefixMaxEnd[i] < seconds) break;
                if (++scanned > 64)
                {
                    more = true;
                    break;
                }
                LaneBand band = laneIndex.Bands[i];
                if (band.EndSeconds < seconds || string.IsNullOrWhiteSpace(band.Label)
                    || (band.IsBitCell && !ShowBandValue(band))) continue;
                if (labels.Count == 3)
                {
                    more = true;
                    break;
                }
                string source = string.IsNullOrWhiteSpace(band.Source) ? "" : band.Source + ": ";
                labels.Add(source + (band.IsError ? "ERR: " : "") + band.Label);
            }
            if (labels.Count == 0) return string.Empty;
            labels.Reverse();
            return string.Join(" · ", labels.ToArray()) + (more ? " · …" : "");
        }

        /// <summary>Remove all inline decoder bands (and forget them).</summary>
        /// <summary>R219: show/hide single lanes (the "active only"
        /// view — an idle rack's 15 dead lanes stop eating the view).
        /// map[k] = line Dk visible; null = all visible.</summary>
        public void SetVisibleLanes(bool[] map)
        {
            bool changed = false;
            for (int i = 0; i < LaneCount; i++)
            {
                bool visible = map == null || i >= map.Length || map[i];
                if (_laneVisible[i] != visible) changed = true;
                _laneVisible[i] = visible;
                _lanes[i].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (_railRow[i] != null)
                {
                    _railRow[i].Opacity = visible ? 1.0 : 0.3;   // R237: the rail dims with its lane
                    if (CompactHiddenLanes)
                    {
                        _railRow[i].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
            }
            if (CompactHiddenLanes && changed)
            {
                RemapLanes();
                double span = LaneFieldSpan();
                var yAxis = Chart != null ? Chart.YAxis as NumericAxis : null;
                if (yAxis != null)
                {
                    yAxis.VisibleRangeLimit = new DoubleRange(-LaneViewPadding, span + LaneViewPadding);
                    ApplyLaneRange(-LaneViewPadding, span + LaneViewPadding);
                }
            }
            else if (changed) RenderBandsForViewport();
        }

        /// <summary>R219 (ENF: "consider the chart's units — what are X
        /// and Y based on?"): title the time axis and route its ticks
        /// through the engineering provider (the R198 pattern; the Y
        /// axis is the lane stack — logic level 0/1 per lane, D0 top —
        /// and carries no numeric ticks by design).
        /// R124 (his unit verdict: at small scales the ticks all read
        /// ~0): the TIME style — the unit follows the visible span
        /// (s/ms/µs/ns) with span-derived decimals; the chart feeds the
        /// span on every range change (its own subscription — the plain
        /// SI route rounds by magnitude and deep-zoomed neighbours
        /// collided into one label).</summary>
        public void SetTimeAxisTitle(string xTitle)
        {
            var axis = (NumericAxis)Chart.XAxis;
            if (xTitle != null) axis.AxisTitle = xTitle;
            _timeLabels = new EngineeringLabelProvider(AxisTickStyle.Time);
            axis.LabelProvider = _timeLabels;
            if (!_spanFeedWired)
            {
                _spanFeedWired = true;
                axis.VisibleRangeChanged += delegate { FeedTimeAxisSpan(); };
            }
            FeedTimeAxisSpan();
        }

        private EngineeringLabelProvider _timeLabels;
        private bool _spanFeedWired;

        /// <summary>R124: push the X axis' live span into the time-tick
        /// formatter (every zoom re-derives the unit + decimals).</summary>
        private void FeedTimeAxisSpan()
        {
            if (_timeLabels == null || Chart == null) return;
            var range = ((NumericAxis)Chart.XAxis).VisibleRange;
            if (range == null) return;
            double a = Convert.ToDouble(range.Min);
            double b = Convert.ToDouble(range.Max);
            if (b > a) _timeLabels.VisibleSpanSeconds = b - a;
        }

        public void ClearDecoderBands()
        {
            _bandsOffered = 0;              // R714 (C/M1)
            _bandsDrawn = 0;
            _bandsSubsampled = false;
            _bandDensityActive = false;
            _bandDensityStarts = _bandDensityErrors = _bandDensityGapRefusals = 0;
            ClearBandAnnotations();
            _decoderBands = null;
            _decoderBandIndex.Clear();
            Array.Clear(_decoderTrackCounts, 0, _decoderTrackCounts.Length);
            for (int lane = 0; lane < LaneCount; lane++)
                _decoderTrackSlots[lane] = new Dictionary<int, int>();
            if (_decoderGuideCanvas != null) _decoderGuideCanvas.Children.Clear();
            NotifyBandViewRendered();
        }

        private void ClearBandAnnotations()
        {
            foreach (AnnotationBase annotation in _bandAnnotations)
            {
                Chart.Annotations.Remove(annotation);
            }
            _bandAnnotations.Clear();
        }

        // ------------------------------------------------------------------
        // R80 (stage 7.4): band LOD rendering (throttled on the X axis range)
        // ------------------------------------------------------------------

        private void OnBandLodTick(object sender, EventArgs e)
        {
            _bandLodTimer.Stop();
            _bandLodPending = false;
            if (_bandLodQueued)
            {
                _bandLodQueued = false;
                ScheduleBandLod();
            }
            // R85: the lane re-derivation rides the same cadence
            if (_laneLodPending)
            {
                _laneLodPending = false;
                EmitLanesForView();
            }
        }

        private void ScheduleBandLod()
        {
            if (_bandLodPending)
            {
                _bandLodQueued = true;   // coalesce bursts into one trailing pass
                // Pixel-space guide lines are NOT SciChart annotations. If
                // the range moves while LOD is queued, they still carry old
                // pixels; hiding until the next coordinate-aware redraw is
                // safer than leaving a grid detached from the signal.
                if (_decoderGuideCanvas != null) _decoderGuideCanvas.Children.Clear();
                return;
            }
            _bandLodPending = true;
            _bandLodTimer.Stop();
            _bandLodTimer.Start();
            RenderBandsForViewport();
        }

        private void RenderBandsForViewport()
        {
            ClearBandAnnotations();
            if (_decoderGuideCanvas != null) _decoderGuideCanvas.Children.Clear();
            // R714 (C/M1): this render draws nothing yet, so it must not let
            // the previous render's counts stand. Both early returns below
            // leave the canvas empty; a stale "shows 240 of 50,000" after one
            // of them would be a worse lie than saying nothing at all.
            _bandsDrawn = 0;
            _bandsSubsampled = false;
            _bandDensityActive = false;
            _bandDensityStarts = _bandDensityErrors = _bandDensityGapRefusals = 0;
            if (_decoderBands == null || _decoderBands.Count == 0)
            { NotifyBandViewRendered(); return; }
            if (_axisXMax <= _axisXMin)
            { NotifyBandViewRendered(); return; } // first range change renders
            double widthPx = Math.Max(100.0, Chart.ActualWidth);
            double viewSeconds = _axisXMax - _axisXMin;
            double minBandSeconds = 8.0 * viewSeconds / widthPx;
            double[] gaps = DecoderGapTimes();
            List<LaneBand> lod = BuildLodBands(minBandSeconds, gaps);
            int guard = 0;
            while (lod.Count > BandBoxBudget && guard < 12)
            {
                minBandSeconds *= 2.0;   // LOD density replaces the fixed cap
                lod = BuildLodBands(minBandSeconds, gaps);
                guard++;
            }
            // Never fill gaps merely to fit the display budget. Zoom/hover
            // still sees the full indexed result. Count the LOD candidates
            // before the budget gate; over-budget views use density instead
            // of an arbitrary uniform selection.
            int beforeLimit = lod.Count;
            if (beforeLimit > BandBoxBudget)
            {
                // A uniform subsample can silently erase every error.
                // Instead draw a per-lane histogram of ALL accepted band
                // starts. It is explicitly NOT a row of contiguous words,
                // a reconstructed signal, or an exact bit-time guide.
                RenderBandDensity(gaps);
                NotifyBandViewRendered();
                return;
            }
            lod = DecoderBandPolicy.Limit(lod, BandBoxBudget);
            _bandsSubsampled = lod.Count < beforeLimit;
            _bandsDrawn = lod.Count;
            double secondsPerPx = viewSeconds / widthPx;
            foreach (LaneBand band in lod)
            {
                int slot = 0;
                if (band.Lane >= 0 && band.Lane < LaneCount)
                    _decoderTrackSlots[band.Lane].TryGetValue(band.Track, out slot);
                int tracks = band.Lane >= 0 && band.Lane < LaneCount
                    ? Math.Max(1, _decoderTrackCounts[band.Lane]) : 1;
                AddBandAnnotation(band, secondsPerPx, slot, tracks,
                    !band.IsBitCell || ShowBandValue(band));
            }
            DrawDecoderBoundaries(lod);
            NotifyBandViewRendered();
        }

        private void RenderBandDensity(double[] gaps)
        {
            _bandDensityActive = true;
            var yAxis = Chart.YAxis as NumericAxis;
            double yMin = yAxis != null && yAxis.VisibleRange != null
                ? Convert.ToDouble(yAxis.VisibleRange.Min) : 0.0;
            double yMax = yAxis != null && yAxis.VisibleRange != null
                ? Convert.ToDouble(yAxis.VisibleRange.Max) : LaneFieldSpan();
            var inViewport = new bool[LaneCount];
            int visible = 0;
            for (int lane = 0; lane < LaneCount; lane++)
            {
                double pitch = EffectiveLanePitch(lane);
                double baseY = LaneBaseY(lane);
                inViewport[lane] = _laneVisible[lane] && pitch > 0.0
                    && baseY < yMax && baseY + pitch > yMin;
                if (inViewport[lane]) visible++;
            }
            int binCount = Math.Max(1, Math.Min(BandBoxBudget / Math.Max(1, visible),
                (int)Math.Max(1.0, Chart.ActualWidth - PlotLeftInset())));
            DecoderBandDensity density = DecoderBandDensityProjection.Build(
                _decoderBands, _decoderInstanceOptions, _decoderShowBitGrid,
                _decoderShowBitValues, _decoderShowWordSpans, LaneCount, inViewport,
                _axisXMin, _axisXMax, binCount, gaps);
            _bandDensityStarts = density.TotalStarts;
            _bandDensityErrors = density.ErrorStarts;
            _bandDensityGapRefusals = density.ExcludedCrossingGaps;
            _bandsDrawn = density.OccupiedCells; // occupied histogram cells, NOT boxes
            if (_decoderGuideCanvas == null || Chart.ActualHeight < 30.0
                || yAxis == null || yAxis.VisibleRange == null || !(yMax > yMin)) return;
            for (int lane = 0; lane < LaneCount; lane++)
            {
                double pitch = EffectiveLanePitch(lane);
                if (!inViewport[lane]) continue;
                double baseY = LaneBaseY(lane);
                double top = YToPixel(baseY + pitch * 0.97, yMin, yMax);
                double bottom = YToPixel(baseY + pitch * 0.55, yMin, yMax);
                double height = Math.Max(1.0, bottom - top);
                for (int b = 0; b < binCount; b++)
                {
                    int n = density.Starts(lane, b);
                    if (n == 0) continue;
                    double t0 = _axisXMin + (_axisXMax - _axisXMin) * b / binCount;
                    double t1 = _axisXMin + (_axisXMax - _axisXMin) * (b + 1) / binCount;
                    double x0 = XToPixel(t0, _axisXMin, _axisXMax);
                    double x1 = XToPixel(t1, _axisXMin, _axisXMax);
                    int error = density.Errors(lane, b);
                    // Intensity encodes density, red always wins over a
                    // mixed/ordinary cell. No line joins separate cells.
                    byte alpha = (byte)Math.Min(245, 85 + (int)(45.0 * Math.Log(n + 1, 2.0)));
                    Color color = error != 0 ? BandErrorColor
                        : density.BitCells(lane, b) == n
                            ? Color.FromRgb(0x9B, 0x7B, 0xED)
                            : Color.FromRgb(0x52, 0xC8, 0xDA);
                    var cell = new Rectangle {
                        Width = Math.Max(1.0, x1 - x0 - 1.0), Height = height,
                        Fill = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(cell, x0);
                    Canvas.SetTop(cell, top);
                    _decoderGuideCanvas.Children.Add(cell);
                }
            }
        }

        private double[] DecoderGapTimes()
        {
            if (_retainedWords == null || !(_retainedRate > 0)) return new double[0];
            int[] seams = BuildChartSeams(_retainedWords.Length);
            var gaps = new double[seams.Length];
            for (int i = 0; i < seams.Length; i++) gaps[i] = _retainedT0 + seams[i] / _retainedRate;
            return gaps;
        }

        private List<LaneBand> BuildLodBands(double minBandSeconds, double[] gaps)
        {
            List<LaneBand> bands = DecoderBandPolicy.BuildLod(_decoderBands, _decoderInstanceOptions,
                _decoderShowBitGrid, _decoderShowBitValues, _decoderShowWordSpans,
                LaneCount, _axisXMin, _axisXMax, minBandSeconds, BandErrorColor, gaps);
            bands.RemoveAll(delegate(LaneBand band) { return !_laneVisible[band.Lane]; });
            return bands;
        }

        private void AddBandAnnotation(LaneBand band, double secondsPerPx, int trackSlot,
            int trackCount, bool showLabel)
        {
            double pitch = EffectiveLanePitch(band.Lane);
            if (pitch <= 0.0) return;
            double baseY = LaneBaseY(band.Lane);
            double areaTop = baseY + pitch * 0.54;
            double areaHeight = pitch * 0.42;
            double rowHeight = areaHeight / Math.Max(1, trackCount);
            double rowTop = areaTop + areaHeight - (Math.Max(0, trackSlot) + 1) * rowHeight;
            double rowBottom = rowTop + rowHeight;
            Color color = band.IsError ? BandErrorColor : band.Color;
            var box = new BoxAnnotation
            {
                X1 = band.StartSeconds,
                X2 = band.EndSeconds,
                Y1 = rowTop + rowHeight * 0.08,
                Y2 = rowBottom - rowHeight * 0.08,
                Background = new SolidColorBrush(Color.FromArgb(trackCount > 1 ? (byte)0x4C : (byte)0x38, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(band.IsError ? (byte)0xFF : (byte)0xD8, color.R, color.G, color.B)),
                BorderThickness = new Thickness(trackCount > 1 ? 1.1 : 0.9),
                CornerRadius = new CornerRadius(2)
            };
            LaneBand clicked = band;
            box.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                args.Handled = true;
                var handler = DecoderBandClicked;
                if (handler != null) handler(clicked.Lane, clicked.StartSeconds);
            };
            Chart.Annotations.Add(box);
            _bandAnnotations.Add(box);
            var yAxis = Chart.YAxis as NumericAxis;
            double rowPixels = 0.0;
            if (yAxis != null && yAxis.VisibleRange != null)
            {
                double yMin = Convert.ToDouble(yAxis.VisibleRange.Min);
                double yMax = Convert.ToDouble(yAxis.VisibleRange.Max);
                rowPixels = Math.Abs(YToPixel(rowBottom, yMin, yMax) - YToPixel(rowTop, yMin, yMax));
            }
            double labelMinPx = Math.Max(38.0, Math.Min(96.0, band.Label.Length * 6.2 + 14.0));
            if (showLabel && band.Label.Length > 0 && rowPixels >= 11.0
                && band.EndSeconds - band.StartSeconds >= labelMinPx * secondsPerPx)
            {
                var label = new TextAnnotation
                {
                    X1 = (band.StartSeconds + band.EndSeconds) / 2.0,
                    Y1 = rowTop + rowHeight * 0.5,
                    Text = band.Label,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center,
                    FontSize = rowPixels < 15.0 ? 8.0 : 9.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B))
                };
                Chart.Annotations.Add(label);
                _bandAnnotations.Add(label);
            }
        }

        /// <summary>R193: dashed start/end guides use the same per-lane decoder
        /// subrows as the labels. Their count is bounded by the current band LOD.</summary>
        private void DrawDecoderBoundaries(IList<LaneBand> bands)
        {
            if (_decoderGuideCanvas == null) return;
            _decoderGuideCanvas.Children.Clear();
            if (bands == null || bands.Count == 0 || Chart == null
                || Chart.ActualWidth < 40.0 || Chart.ActualHeight < 30.0) return;
            double xMin, xMax;
            if (!TryGetVisibleXRange(out xMin, out xMax) || !(xMax > xMin)) return;
            var yAxis = Chart.YAxis as NumericAxis;
            if (yAxis == null || yAxis.VisibleRange == null) return;
            double yMin = Convert.ToDouble(yAxis.VisibleRange.Min);
            double yMax = Convert.ToDouble(yAxis.VisibleRange.Max);
            if (!(yMax > yMin)) return;
            double left = PlotOriginX();
            double right = Math.Max(left + 4.0, Chart.ActualWidth - 2.0);
            double top = PlotOriginY();
            double bottom = Math.Max(top + 12.0, Chart.ActualHeight - PlotBottomInset());
            int drawn = 0;
            for (int i = 0; i < bands.Count && drawn < BandBoxBudget * 2; i++)
            {
                LaneBand band = bands[i];
                if (band == null || band.Lane < 0 || band.Lane >= LaneCount
                    || (band.IsBitCell && !ShowBandGrid(band))) continue;
                int slot = 0;
                _decoderTrackSlots[band.Lane].TryGetValue(band.Track, out slot);
                int tracks = Math.Max(1, _decoderTrackCounts[band.Lane]);
                double pitch = EffectiveLanePitch(band.Lane);
                if (pitch <= 0.0) continue;
                double baseY = LaneBaseY(band.Lane);
                double areaTop = baseY + pitch * 0.54;
                double rowHeight = pitch * 0.42 / tracks;
                double y0 = YToPixel(areaTop + pitch * 0.42 - (slot + 1) * rowHeight, yMin, yMax);
                double y1 = YToPixel(areaTop + pitch * 0.42 - slot * rowHeight, yMin, yMax);
                y0 = Math.Max(top, Math.Min(bottom, y0));
                y1 = Math.Max(top, Math.Min(bottom, y1));
                AddDecoderGuideLine(band.StartSeconds, xMin, xMax, left, right, y0, y1,
                    band.Color, band.IsError, band.IsBitCell);
                AddDecoderGuideLine(band.EndSeconds, xMin, xMax, left, right, y0, y1,
                    band.Color, band.IsError, band.IsBitCell);
                drawn += 2;
            }
        }

        private void AddDecoderGuideLine(double seconds, double xMin, double xMax,
            double left, double right, double y0, double y1, Color color, bool error, bool bitCell)
        {
            if (seconds < xMin || seconds > xMax) return;
            double x = XToPixel(seconds, xMin, xMax);
            if (x < left || x > right) return;
            var line = new Line
            {
                X1 = x, X2 = x, Y1 = y0, Y2 = y1,
                Stroke = new SolidColorBrush(Color.FromArgb(error ? (byte)0xF0 : (bitCell ? (byte)0x98 : (byte)0xD0),
                    error ? BandErrorColor.R : color.R,
                    error ? BandErrorColor.G : color.G,
                    error ? BandErrorColor.B : color.B)),
                StrokeThickness = error ? 1.6 : (bitCell ? 0.9 : 1.2),
                StrokeDashArray = bitCell ? DecoderBitCellDash : DecoderBoundaryDash,
                IsHitTestVisible = false
            };
            _decoderGuideCanvas.Children.Add(line);
        }

        /// <summary>Detach all lane data (chart goes blank; nothing retained).</summary>
        public void ClearAll()
        {
            // R153/R154: the END marker dies with the data it marked.
            ClearDataEnd();
            ClearTriggerMarker();
            for (int i = 0; i < LaneCount; i++)
            {
                _lanes[i].DataSeries = null;
                _hasLastLevel[i] = false;
            }
            _position = 0;
            _maxTimeSeconds = 0;
            _retainedWords = null;   // D-4: nothing to remap anymore
            _retainedRate = 0;
            _retainedT0 = 0;
            _axisXMin = 0.0;
            _axisXMax = 0.0;
            _pushedXMin = double.NaN;
            _pushedXMax = double.NaN;
            RemoveTimeMarkers();
            ClearDecoderBands();
            ClearMeasureRegions();   // D-6: no capture, no glass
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

        /// <summary>The user moved the view (zoom/pan).</summary>
        public event EventHandler UserViewChanged;

        /// <summary>R188: true when the most recent UserViewChanged came from a horizontal pan / jump
        /// (which pauses Live follow), false when it came from a zoom gesture (wheel, right-drag zoom,
        /// Ctrl+drag zoom, ZoomIn/Out) so Live mode stays real-time at the user's chosen zoom window.</summary>
        public bool LastUserViewChangeWasPan { get; private set; }

        // R705j2 (LA rendering audit m2): "The pooled envelope reports
        // level extrema, not their count or positions; a pulse is visible as
        // a mixed block but is not time-resolved. Proposed fix: LABEL the LOD
        // state ... never present block extrema as exact transitions."
        //
        // The second half was already law and is worth saying plainly,
        // because it is what makes the first half merely a labelling job:
        // the cursor, the readouts and the measurements never read block
        // extrema. Only the LINE is approximate.
        //
        // R715 (v2 audit C/M4): THIS COMMENT USED TO CITE `_laneEdges` as
        // the reason — "rebuilt from the real words on every pass and EXACT
        // whether the drawing pooled or not". The claim was true; the
        // evidence was not. Nothing ever read that list, and above
        // FastPoolThreshold an overflowing lane's copy stayed empty, so it
        // could not have supported the guarantee even if something had.
        // The guarantee comes from `_retainedWords`: the hover walk, the
        // cycle averager and the measurement paths all index the RETAINED
        // SAMPLES directly and re-walk them per query, which is why pooling
        // the drawn line cannot reach them. Citing a dead field as the
        // reason a live guarantee holds is how a true comment becomes a
        // false one — the field is gone and the reason is now the one that
        // actually operates.
        //
        // What was missing is that nobody could ASK. These two report the
        // last emit, so a caller can tell the user that the trace is an
        // envelope and that zooming in will resolve it.

        /// <summary>True when the last lane emission had to pool at least one
        /// lane into block extrema instead of drawing exact transitions. The
        /// drawn line is then an envelope: a mixed block means "both levels
        /// occurred here", not "one transition here".</summary>
        public bool LastEmitWasPooled { get; private set; }

        /// <summary>How many lanes pooled in the last emission (0 when every
        /// lane drew exact transitions).</summary>
        public int LastEmitPooledLanes { get; private set; }

        /// <summary>Fit was requested — live windows resume following their data.</summary>
        public event EventHandler ViewFit;

        /// <summary>Show the capture overview strip (default: on).</summary>
        public bool IsOverviewVisible
        {
            // D-7 (his verdict: «نیاز به این پنجره اوورویو دیگه نداریم»):
            // the overview strip is RETIRED — the flag survives for API
            // compatibility; there is no host to show or hide.
            get { return false; }
            set { }
        }

        private readonly NavigationModel _navX = new NavigationModel();
        private double _axisXMin, _axisXMax;               // the live view window (display truth)
        private double _pushedXMin = double.NaN;           // echo suppression: the range WE pushed
        private double _pushedXMax = double.NaN;
        private bool _navWired;
        // R68 FPS: the overview only redraws when the DATA actually changed
        // (R66/R67 repainted every 200 ms even while stopped — that forced
        // ~5 renders/s and showed as "5 FPS when idle").
        private long _overviewSignature = long.MinValue;
        private bool _overviewDirty = true;
        private readonly DispatcherTimer _overviewTimer = new DispatcherTimer();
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

        /// <summary>R99: the current visible time window, for synchronized
        /// strips (the event timeline). False when the axis has no range yet.</summary>
        public bool TryGetViewWindow(out double minSeconds, out double maxSeconds)
        {
            return TryGetVisibleXRange(out minSeconds, out maxSeconds);
        }

        /// <summary>R80: show [min, max] seconds — the decode-table sync zoom.</summary>
        public void SetViewWindow(double minSeconds, double maxSeconds)
        {
            SetViewWindow(minSeconds, maxSeconds, true);
        }

        /// <summary>R239: the follow-live push is PROGRAMMATIC and must
        /// NOT announce itself — the R237 wiring released the follow on
        /// UserViewChanged, so the follow's own first push unchecked
        /// FollowCheck and the view snapped back to the whole-capture
        /// auto-range (the wall of edges). External callers keep the
        /// announcing overload.</summary>
        public void SetViewWindow(double minSeconds, double maxSeconds, bool announceViewChange)
        {
            if (!(maxSeconds > minSeconds)) return;
            if (!announceViewChange && _liveViewportJustFlushed)
            {
                _liveViewportJustFlushed = false;
                return;
            }
            _liveViewportJustFlushed = false;
            _navX.ViewFromAxis(minSeconds, maxSeconds);
            PushXRange(minSeconds, maxSeconds);
            // R153: EVERY push passes the end-of-data clamp (the data is
            // the truth; a caller cannot park the view in the void).
            if (_dataEndSeconds > 0) ClampViewToData();
            // R180 / R181: PushXRange suppresses OnXVisibleRangeChanged via IsEchoOfPush;
            // ALWAYS flush the retained viewport synchronously (including announceViewChange=false
            // in OnLiveTick!) so both Live follow frames and Fit/End jumps render crisp 1:1 steps.
            if (_retainedWords != null)
            {
                FlushViewportLanesNow();
            }
            LastUserViewChangeWasPan = announceViewChange;
            if (announceViewChange) RaiseUserViewChanged();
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
            RaiseUserViewChanged(true);
        }

        // ==================================================================
        // R239 / R180: UNIFIED RIGHT-DRAG 2D CURSOR-ANCHORED ZOOM.
        // Right-drag directly zooms In/Out around the cursor grab point
        // (drag Right = Zoom IN on X, Left = Zoom OUT on X, Up = Zoom IN on
        // lanes, Down = Zoom OUT on lanes), matching SimpleLineChart and
        // MsoUnifiedChart across the entire workbench.
        // ==================================================================
        private bool _lanePanActive;
        private Point _laneZoomAnchor;
        private double _laneZoomAnchorSec, _laneZoomAnchorY;
        private double _lanePanGrabMin, _lanePanGrabMax;
        private double _laneZoomXMin, _laneZoomXMax;

        private void OnLanePanDown(object sender, MouseButtonEventArgs e)
        {
            var xAxis = (NumericAxis)Chart.XAxis;
            var axis = (NumericAxis)Chart.YAxis;
            if (xAxis == null || xAxis.VisibleRange == null || axis == null || axis.VisibleRange == null) return;
            _lanePanActive = true;
            _laneZoomAnchor = e.GetPosition(Chart);
            _laneZoomXMin = Convert.ToDouble(xAxis.VisibleRange.Min);
            _laneZoomXMax = Convert.ToDouble(xAxis.VisibleRange.Max);
            _lanePanGrabMin = Convert.ToDouble(axis.VisibleRange.Min);
            _lanePanGrabMax = Convert.ToDouble(axis.VisibleRange.Max);
            _laneZoomAnchorSec = PixelToSeconds(_laneZoomAnchor.X, _laneZoomXMin, _laneZoomXMax);
            _laneZoomAnchorY = PixelToYUnits(_laneZoomAnchor.Y, _lanePanGrabMin, _lanePanGrabMax);
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnLanePanMove(object sender, MouseEventArgs e)
        {
            if (!_lanePanActive) return;
            if (e.RightButton != MouseButtonState.Pressed)
            {
                _lanePanActive = false;
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
                return;
            }
            Point p = e.GetPosition(Chart);
            double cxDx = p.X - _laneZoomAnchor.X;
            double cxDy = p.Y - _laneZoomAnchor.Y;
            double xSpan = _laneZoomXMax - _laneZoomXMin;
            if (xSpan > 0)
            {
                double anchorFrac = (_laneZoomAnchorSec - _laneZoomXMin) / xSpan;
                double xFactor = Math.Exp(-cxDx / 250.0);
                double newXSpan = Math.Max(1e-9, xSpan * xFactor);
                double newXMin = _laneZoomAnchorSec - anchorFrac * newXSpan;
                PushXRange(newXMin, newXMin + newXSpan);
                _navX.ViewFromAxis(newXMin, newXMin + newXSpan);
                RequestViewportLaneLod();
                RaiseUserViewChanged(false);
            }
            double ySpan = _lanePanGrabMax - _lanePanGrabMin;
            if (ySpan > 0)
            {
                double yFactor = Math.Exp(cxDy / 250.0);
                double newYSpan = Math.Max(LanePitchMin, Math.Min(LaneViewSpan, ySpan * yFactor));
                double anchorYFrac = (_laneZoomAnchorY - _lanePanGrabMin) / ySpan;
                double newYMin = _laneZoomAnchorY - anchorYFrac * newYSpan;
                ApplyLaneRange(newYMin, newYMin + newYSpan);
            }
            e.Handled = true;
        }

        private void OnLanePanUp(object sender, MouseButtonEventArgs e)
        {
            if (!_lanePanActive) return;
            _lanePanActive = false;
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            FlushViewportLanesNow();
            e.Handled = true;
        }

        // ==================================================================
        // D-4 / R180: LEFT-DRAG 2D PAN (X time + Y lanes) + DOUBLE-CLICK FIT
        // + CTRL+LEFT-DRAG ZOOM.
        // ==================================================================
        private bool _timePanActive;
        private double _timePanGrabX;
        private double _timePanGrabY;
        private double _timePanGrabYMin, _timePanGrabYMax;
        private bool _ctrlZoomActive;
        private Point _ctrlZoomAnchor;
        private double _ctrlZoomAnchorSec, _ctrlZoomAnchorY;
        private double _ctrlZoomXMin, _ctrlZoomXMax, _ctrlZoomYMin, _ctrlZoomYMax;

        private void OnTimePanDown(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control && e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }
            // D-7 (his order: «با کلید کنترل و کلیک چپ ... به جهت سمت راست
            // یا پایین یا بالا ... زوم»): Ctrl+left-drag is the DIRECTIONAL
            // ZOOM — X around the anchor (right = in, left = out), Y around
            // the anchor lane (up = in, down = out). Without Ctrl the drag
            // stays the relaxed time + lane pan.
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                _ctrlZoomActive = true;
                _ctrlZoomAnchor = e.GetPosition(Chart);
                var xAxis = (NumericAxis)Chart.XAxis;
                var yAxis = (NumericAxis)Chart.YAxis;
                _ctrlZoomXMin = Convert.ToDouble(xAxis.VisibleRange.Min);
                _ctrlZoomXMax = Convert.ToDouble(xAxis.VisibleRange.Max);
                _ctrlZoomYMin = Convert.ToDouble(yAxis.VisibleRange.Min);
                _ctrlZoomYMax = Convert.ToDouble(yAxis.VisibleRange.Max);
                _ctrlZoomAnchorSec = PixelToSeconds(_ctrlZoomAnchor.X, _ctrlZoomXMin, _ctrlZoomXMax);
                _ctrlZoomAnchorY = PixelToYUnits(_ctrlZoomAnchor.Y, _ctrlZoomYMin, _ctrlZoomYMax);
                Chart.CaptureMouse();
                e.Handled = true;
                return;
            }
            Point pt = e.GetPosition(Chart);
            _timePanActive = true;
            _timePanGrabX = pt.X;
            _timePanGrabY = pt.Y;
            var yAx = (NumericAxis)Chart.YAxis;
            if (yAx != null && yAx.VisibleRange != null)
            {
                _timePanGrabYMin = Convert.ToDouble(yAx.VisibleRange.Min);
                _timePanGrabYMax = Convert.ToDouble(yAx.VisibleRange.Max);
            }
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnTimePanMove(object sender, MouseEventArgs e)
        {
            if (_ctrlZoomActive)
            {
                var p = e.GetPosition(Chart);
                double cxDx = p.X - _ctrlZoomAnchor.X;
                double cxDy = p.Y - _ctrlZoomAnchor.Y;
                double xSpan = _ctrlZoomXMax - _ctrlZoomXMin;
                double anchorFrac = xSpan > 0 ? (_ctrlZoomAnchorSec - _ctrlZoomXMin) / xSpan : 0.5;
                double xFactor = Math.Exp(-cxDx / 260.0);
                double newXSpan = Math.Max(1e-9, xSpan * xFactor);
                double newXMin = _ctrlZoomAnchorSec - anchorFrac * newXSpan;
                double ySpan = _ctrlZoomYMax - _ctrlZoomYMin;
                double yFactor = Math.Exp(cxDy / 260.0);
                double newYSpan = Math.Max(LanePitchMin, Math.Min(LaneViewSpan, ySpan * yFactor));
                double anchorYFrac = ySpan > 0 ? (_ctrlZoomAnchorY - _ctrlZoomYMin) / ySpan : 0.5;
                double newYMin = _ctrlZoomAnchorY - anchorYFrac * newYSpan;
                PushXRange(newXMin, newXMin + newXSpan);
                _navX.ViewFromAxis(newXMin, newXMin + newXSpan);
                RequestViewportLaneLod();
                RaiseUserViewChanged(false);
                ApplyLaneRange(newYMin, newYMin + newYSpan);
                e.Handled = true;
                return;
            }
            if (!_timePanActive) return;
            Point cur = e.GetPosition(Chart);
            double dx = cur.X - _timePanGrabX;
            double dy = cur.Y - _timePanGrabY;
            if (Chart.ActualWidth > 0 && Math.Abs(dx) > 0.5)
            {
                double frac = dx / Chart.ActualWidth;
                try
                {
                    var calc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                    var range = ((NumericAxis)Chart.XAxis).VisibleRange;
                    if (calc != null && range != null)
                    {
                        double spanSec = Convert.ToDouble(range.Max) - Convert.ToDouble(range.Min);
                        if (spanSec > 0)
                        {
                            double origin = PlotOriginX();
                            frac = (calc.GetDataValue(_timePanGrabX - origin + dx)
                                    - calc.GetDataValue(_timePanGrabX - origin)) / spanSec;
                        }
                    }
                }
                catch (Exception) { }
                PanX(-frac);   // the content follows the mouse
                ClampTimeMarkersToView();   // R150: same-frame, event-order-proof
                _timePanGrabX = cur.X;
            }
            if (Chart.ActualHeight > 0 && Math.Abs(dy) > 0.5 && _timePanGrabYMax > _timePanGrabYMin)
            {
                double deltaY = PixelToYUnits(_timePanGrabY, _timePanGrabYMin, _timePanGrabYMax)
                    - PixelToYUnits(_timePanGrabY + dy, _timePanGrabYMin, _timePanGrabYMax);
                ApplyLaneRange(_timePanGrabYMin + deltaY, _timePanGrabYMax + deltaY);
            }
            e.Handled = true;
        }

        private void OnTimePanUp(object sender, MouseButtonEventArgs e)
        {
            if (_ctrlZoomActive)
            {
                _ctrlZoomActive = false;
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
                FlushViewportLanesNow();
                e.Handled = true;
                return;
            }
            if (!_timePanActive) { if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture(); e.Handled = true; return; }
            _timePanActive = false;
            ClampTimeMarkersToView();   // R150: settle on release
            FlushViewportLanesNow();
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            e.Handled = true;
        }

        // ==================================================================
        // D-4: THE HOVER READOUT (his order: hover ANY point → that
        // cycle's timing — how long it sat 1, how long 0, the period, the
        // frequency, the duty, from the capture's own t0). The mapping is
        // width/height-linear off the VisibleRange (the same law the lane
        // pan and the navigation model already use — no coordinate
        // calculators, nothing version-fragile).
        // ==================================================================
        private Border _hoverBox;
        private TextBlock _hoverText;
        private Canvas _hoverCanvas;   // D-5: the cycle arrows (double-headed, per run)

        /// <summary>Average complete digital periods around the cursor. A single
        /// period is quantized to an integer number of samples (e.g. 16 or 17
        /// samples at 10 MS/s near 600 kHz); averaging many periods recovers the
        /// long-term rate without pretending the individual edge samples were fractional.</summary>
        private bool TryMeasureAverageCycles(int lane, int risingStart, int searchStart,
            int searchEnd, int captureSegmentStart, out int cycles, out double highSamples,
            out double lowSamples)
        {
            cycles = 0;
            highSamples = 0.0;
            lowSamples = 0.0;
            if (_retainedWords == null || lane < 0 || lane >= LaneCount
                || risingStart <= captureSegmentStart || risingStart < searchStart
                || risingStart >= searchEnd
                || LevelOf(_retainedWords[risingStart - 1], lane) != 0
                || LevelOf(_retainedWords[risingStart], lane) != 1) return false;
            int cursor = risingStart;
            const int MaxAverageCycles = 64;
            while (cycles < MaxAverageCycles && cursor < searchEnd)
            {
                if (LevelOf(_retainedWords[cursor], lane) != 1) break;
                int highEnd = cursor + 1;
                while (highEnd < searchEnd && LevelOf(_retainedWords[highEnd], lane) == 1) highEnd++;
                if (highEnd >= searchEnd) break;
                int lowEnd = highEnd;
                while (lowEnd < searchEnd && LevelOf(_retainedWords[lowEnd], lane) == 0) lowEnd++;
                if (lowEnd >= searchEnd) break;
                highSamples += highEnd - cursor;
                lowSamples += lowEnd - highEnd;
                cycles++;
                cursor = lowEnd;
            }
            return cycles > 0 && highSamples + lowSamples > 0.0;
        }

        private void OnChartHover(object sender, MouseEventArgs e)
        {
            if (_hoverBox == null || _retainedWords == null || _retainedWords.Length == 0
                || _retainedRate <= 0 || Chart.ActualWidth <= 0 || Chart.ActualHeight <= 0)
            {
                if (_hoverBox != null) _hoverBox.Visibility = Visibility.Collapsed;
                if (_hoverCanvas != null) _hoverCanvas.Children.Clear();
                return;
            }
            var pos = e.GetPosition(Chart);
            var yRange = Chart.YAxis.VisibleRange;
            var xRange = ((NumericAxis)Chart.XAxis).VisibleRange;
            if (yRange == null || xRange == null) return;
            double yMin = Convert.ToDouble(yRange.Min), yMax = Convert.ToDouble(yRange.Max);
            double xMin = Convert.ToDouble(xRange.Min), xMax = Convert.ToDouble(xRange.Max);
            if (xMax <= xMin || yMax <= yMin) return;
            // R124: through the ONE TRUE PIXEL MAP (the full-width affine
            // misplaced the cursor by the same few pixels as the arrows).
            double yUnits = PixelToYUnits(pos.Y, yMin, yMax);
            double xSec = PixelToSeconds(pos.X, xMin, xMax);

            // the lane under the cursor (the slot that owns yUnits)
            int lane = -1;
            double span = LaneFieldSpan(), below = 0;
            for (int p = 0; p < LaneCount; p++)
            {
                int l = _order[p];
                double pitch = EffectiveLanePitch(l);
                if (pitch <= 0.0) continue;
                if (yUnits >= span - below - pitch && yUnits <= span - below) { lane = l; break; }
                below += pitch;
            }
            if (lane < 0)
            {
                _hoverBox.Visibility = Visibility.Collapsed;
                _hoverCanvas.Children.Clear();
                return;
            }

            // the sample under the cursor (inside the retained chunk)
            double dt = 1.0 / _retainedRate;
            int i = (int)Math.Round((xSec - _retainedT0) / dt);
            if (i < 0 || i >= _retainedWords.Length)
            {
                _hoverBox.Visibility = Visibility.Collapsed;
                _hoverCanvas.Children.Clear();
                return;
            }
            int level = LevelOf(_retainedWords[i], lane);

            // Use the same explicit-or-uniform seams as the rendered trace,
            // including short offset tails. Never walk a cycle across a gap.
            int totalN = _retainedWords.Length;
            int[] seams = BuildChartSeams(totalN);
            int segStart, segEnd;
            LogicFilter.SegmentBoundsAt(totalN, i, seams, out segStart, out segEnd);
            const int MaxHoverWalk = 500000;
            int leftBound = Math.Max(segStart, i - MaxHoverWalk);
            int rightBound = Math.Min(segEnd, i + MaxHoverWalk);
            int sLeft = i;
            while (sLeft > leftBound && LevelOf(_retainedWords[sLeft - 1], lane) == level)
            {
                sLeft--;
            }
            int sRight = i + 1;
            while (sRight < rightBound && LevelOf(_retainedWords[sRight], lane) == level)
            {
                sRight++;
            }
            int nextLevel = 1 - level;
            int sNextEnd = sRight;
            while (sNextEnd < rightBound && LevelOf(_retainedWords[sNextEnd], lane) == nextLevel)
            {
                sNextEnd++;
            }
            bool seamClipped = (segStart > 0 && sLeft == segStart)
                || (segEnd < totalN && (sRight == segEnd || sNextEnd == segEnd));
            bool cycleIncomplete = sLeft == leftBound || sRight == rightBound || sNextEnd == rightBound;
            // R697 (LA rendering audit M3). A walk that stopped because it
            // ran out of BUDGET is a different statement from one that
            // stopped at a seam or at a real edge, and until now only the
            // seam said so. leftBound is max(segStart, i - MaxHoverWalk), so
            // the budget is the binding constraint exactly when the bound
            // sits strictly inside the segment; same on the right.
            //
            // It matters because the number printed is wrong by an unbounded
            // factor, not by a rounding error. At 10 MS/s a 500 000 sample
            // budget is 50 ms, so a 200 ms constant run reads as 50 ms --
            // 25% of the truth -- and at 20 MS/s a 150 ms run reads as
            // 25 ms, 17%. Period, frequency and duty are already suppressed
            // when the cycle is incomplete; T1 and T0 were not, and they
            // were printed in the same type and format as a figure the walk
            // had measured end to end.
            // Stopping ON the bound is not enough: the run may simply have
            // ended there. The walk is only truncated if the level CONTINUES
            // past the bound, which is one more read at an index the bound
            // test has already proved valid (leftBound > segStart >= 0, and
            // rightBound < segEnd <= totalN). Without this the readout says
            // "at least 100 ms" about a run that is exactly 100 ms -- true,
            // but a hedge where an answer was available, and a hedge that
            // never resolves teaches users to ignore it.
            bool leftBudgetClipped = sLeft == leftBound && leftBound > segStart
                && LevelOf(_retainedWords[leftBound - 1], lane) == level;
            bool rightBudgetClipped = sRight == rightBound && rightBound < segEnd
                && LevelOf(_retainedWords[rightBound], lane) == level;
            bool nextBudgetClipped = sNextEnd == rightBound && rightBound < segEnd
                && LevelOf(_retainedWords[rightBound], lane) == nextLevel;
            // tCur spans sLeft..sRight, so either end clips it; tNext spans
            // sRight..sNextEnd and only the far end can.
            bool curIsBound = leftBudgetClipped || rightBudgetClipped;
            bool nextIsBound = nextBudgetClipped;
            bool highIsBound = level == 1 ? curIsBound : nextIsBound;
            bool lowIsBound = level == 1 ? nextIsBound : curIsBound;
            bool searchTruncated = curIsBound || nextIsBound;
            double runStart = _retainedT0 + sLeft * dt;
            double runEnd = _retainedT0 + sRight * dt;
            double edge = _retainedT0 + sNextEnd * dt;
            double nextEnd;
            nextEnd = edge;
            double tCur = runEnd - runStart;
            double tNext = nextEnd - runEnd;
            double tHigh = level == 1 ? tCur : tNext;
            double tLow = level == 1 ? tNext : tCur;
            double period = (!cycleIncomplete && (tHigh + tLow) > 0.0)
                ? (tHigh + tLow) : 0.0;
            double duty = period > 0 ? tHigh / period * 100.0 : 0.0;
            int avgCycles = 0;
            double avgHighSamples = 0.0, avgLowSamples = 0.0;
            int risingStart = level == 1 ? sLeft : sRight;
            // Keep hover work within the same bounded window used by the
            // single-cycle walk; a slow/irregular lane must not scan millions
            // of retained samples on every pointer move.
            int averageStart = Math.Max(segStart, leftBound);
            int averageEnd = Math.Min(segEnd, rightBound);
            bool hasAverage = TryMeasureAverageCycles(lane, risingStart,
                averageStart, averageEnd, segStart, out avgCycles, out avgHighSamples, out avgLowSamples);
            double avgPeriod = hasAverage
                ? LaneMeasurements.AverageCyclePeriodSeconds(avgCycles, avgHighSamples,
                    avgLowSamples, _retainedRate) : 0.0;
            double avgDuty = hasAverage
                ? avgHighSamples / (avgHighSamples + avgLowSamples) * 100.0 : duty;
            double oneSampleStepPercent = hasAverage
                ? 100.0 / (avgHighSamples + avgLowSamples) : 0.0;

            string decoderText = DecoderTextAt(lane, xSec);
            _hoverText.Text = "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " · " + level
                // R697: a clipped run is a LOWER BOUND and is written as one,
                // in the same "≥ value" form the marker delta readout
                // already uses for an unmeasured gap.
                + "\nT₁ " + (highIsBound ? "≥ " : "") + SiSeconds(tHigh)
                + " · T₀ " + (lowIsBound ? "≥ " : "") + SiSeconds(tLow)
                + (period > 0 ? " · T(single) " + SiSeconds(period) : "")
                + (avgPeriod > 0 ? " · f avg " + SiHz(1.0 / avgPeriod)
                    + " (" + avgCycles.ToString(System.Globalization.CultureInfo.InvariantCulture) + " cyc)"
                    : (period > 0 ? " · f " + SiHz(1.0 / period) : ""))
                + (period > 0 ? " · " + (hasAverage ? "duty avg " : "duty ")
                    + avgDuty.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " %" : "")
                + (oneSampleStepPercent > 0 ? " · avg span bin ~" + oneSampleStepPercent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "%" : "")
                + (seamClipped ? " · [burst seam]" : "")
                + (searchTruncated
                    ? " · [run exceeds the "
                      + MaxHoverWalk.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                      + "-sample search — zoom in or use markers]"
                    : "")
                + (decoderText.Length > 0 ? "\nDecode: " + decoderText : "")
                + "\nt " + SiSeconds(Math.Max(0, xSec - _retainedT0)) + " from capture start";
            _hoverBox.Visibility = Visibility.Visible;
            // follow the cursor; size from the actual multi-line value block
            // and flip at either chart edge so decoded text cannot clip off-screen.
            double boxWidth = Math.Max(210.0, _hoverBox.ActualWidth);
            double boxHeight = Math.Max(70.0, _hoverBox.ActualHeight);
            double boxX = pos.X + 16, boxY = pos.Y + 16;
            if (boxX > Chart.ActualWidth - boxWidth - 8) boxX = pos.X - boxWidth - 16;
            if (boxY > Chart.ActualHeight - boxHeight - 8) boxY = pos.Y - boxHeight - 16;
            boxX = Math.Max(4.0, Math.Min(boxX, Math.Max(4.0, Chart.ActualWidth - boxWidth - 4.0)));
            boxY = Math.Max(4.0, Math.Min(boxY, Math.Max(4.0, Chart.ActualHeight - boxHeight - 4.0)));
            _hoverBox.Margin = new Thickness(boxX, boxY, 0, 0);

            // D-5: the two DOUBLE-HEADED ARROWS on the cycle — one on the
            // run under the cursor, one on the NEXT opposite run, each on
            // its own level row of THIS lane, each labelled with its span.
            _hoverCanvas.Children.Clear();
            double baseY = LaneBaseY(lane);
            double ampY = LaneAmpOf(lane);
            double rowHigh = YToPixel(baseY + ampY * 0.74, yMin, yMax);
            double rowLow = YToPixel(baseY + ampY * 0.26, yMin, yMax);
            Color laneColor = OverviewLaneColors[lane];
            double a1 = XToPixel(runStart, xMin, xMax), b1 = XToPixel(runEnd, xMin, xMax);
            double a2 = b1, b2 = XToPixel(nextEnd, xMin, xMax);
            if (b1 - a1 >= 14)
            {
                DrawHoverArrow(a1, b1, level == 1 ? rowHigh : rowLow, laneColor,
                    (level == 1 ? "1: " : "0: ") + SiSeconds(tCur));
            }
            if (b2 - a2 >= 14)
            {
                DrawHoverArrow(a2, b2, level == 1 ? rowLow : rowHigh, laneColor,
                    (level == 1 ? "0: " : "1: ") + SiSeconds(tNext));
            }
        }

        // THE ONE TRUE PIXEL MAP (R124 — his "still a few pixels
        // ahead, not lip-to-lip with the cycle" after D-7). The data
        // geometry was always exact (the verticals land ON t0+i*dt —
        // R715 removed the trailing "and _laneEdges records the same x",
        // which named a field nothing read); the residue was THIS map:
        // D-7 approximated the plot origin with the Y AXIS' own
        // ActualWidth and the width with the whole control — the real
        // series area starts at the surface's AxisArea (wider than the
        // axis alone) and ends short of the control edge, so the affine
        // sat a few pixels off, growing toward the right. Now every
        // pixel<->data conversion (arrow ends, the hover input, the
        // zoom anchors, the pan slopes) rides the renderer's OWN math:
        // AxisAreaLeft/Top for the origin + each axis' current
        // coordinate calculator (the R224 freehand-verified pair). The
        // axis-width affine survives only as the fallback should a
        // calculator be unavailable mid-layout.
        private double PlotOriginX()
        {
            return Chart.AxisAreaLeft != null ? Chart.AxisAreaLeft.ActualWidth : PlotLeftInset();
        }

        private double PlotOriginY()
        {
            return Chart.AxisAreaTop != null ? Chart.AxisAreaTop.ActualHeight : 0.0;
        }

        private double PlotLeftInset()
        {
            var yAxis = Chart.YAxis as NumericAxis;
            return yAxis != null ? yAxis.ActualWidth : 0.0;
        }

        private double PlotBottomInset()
        {
            var xAxis = Chart.XAxis as NumericAxis;
            return xAxis != null ? xAxis.ActualHeight : 0.0;
        }

        private double XToPixel(double xSec, double xMin, double xMax)
        {
            try
            {
                var calc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                if (calc != null) return PlotOriginX() + calc.GetCoordinate(xSec);
            }
            catch (Exception) { /* the affine estimate below */ }
            double plotW = Math.Max(1.0, Chart.ActualWidth - PlotLeftInset());
            return PlotLeftInset() + (xSec - xMin) / (xMax - xMin) * plotW;
        }

        private double YToPixel(double yUnits, double yMin, double yMax)
        {
            try
            {
                var calc = ((NumericAxis)Chart.YAxis).GetCurrentCoordinateCalculator();
                if (calc != null) return PlotOriginY() + calc.GetCoordinate(yUnits);
            }
            catch (Exception) { /* the affine estimate below */ }
            double plotH = Math.Max(1.0, Chart.ActualHeight - PlotBottomInset());
            return PlotOriginY() + (1.0 - (yUnits - yMin) / (yMax - yMin)) * plotH;
        }

        /// <summary>Chart-relative pixel -> seconds (the exact inverse
        /// of XToPixel — the hover input, the zoom anchors, the pans).</summary>
        private double PixelToSeconds(double px, double xMin, double xMax)
        {
            try
            {
                var calc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                if (calc != null) return calc.GetDataValue(px - PlotOriginX());
            }
            catch (Exception) { /* the affine estimate below */ }
            double plotW = Math.Max(1.0, Chart.ActualWidth - PlotLeftInset());
            return xMin + (px - PlotLeftInset()) / plotW * (xMax - xMin);
        }

        private double PixelToYUnits(double py, double yMin, double yMax)
        {
            try
            {
                var calc = ((NumericAxis)Chart.YAxis).GetCurrentCoordinateCalculator();
                if (calc != null) return calc.GetDataValue(py - PlotOriginY());
            }
            catch (Exception) { /* the affine estimate below */ }
            double plotH = Math.Max(1.0, Chart.ActualHeight - PlotBottomInset());
            return yMin + (1.0 - (py - PlotOriginY()) / plotH) * (yMax - yMin);
        }

        /// <summary>D-5: one double-headed horizontal arrow + its span label
        /// (the shaft spans the run; the heads point outward; the label sits
        /// above the shaft centre). WPF elements on the hover canvas — no
        /// SciChart annotation churn per mouse move.</summary>
        private void DrawHoverArrow(double x1, double x2, double y, Color color, string label)
        {
            if (_hoverCanvas == null || x2 <= x1) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var shaft = new Line
            {
                X1 = x1 + 6, Y1 = y, X2 = x2 - 6, Y2 = y,
                Stroke = brush, StrokeThickness = 1.4
            };
            _hoverCanvas.Children.Add(shaft);
            var headL = new Polygon
            {
                Points = new PointCollection { new Point(x1, y), new Point(x1 + 7, y - 4), new Point(x1 + 7, y + 4) },
                Fill = brush
            };
            var headR = new Polygon
            {
                Points = new PointCollection { new Point(x2, y), new Point(x2 - 7, y - 4), new Point(x2 - 7, y + 4) },
                Fill = brush
            };
            _hoverCanvas.Children.Add(headL);
            _hoverCanvas.Children.Add(headR);
            var text = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5,
                Foreground = brush,
                Background = new SolidColorBrush(Color.FromArgb(0xB4, 0x1A, 0x1A, 0x20))
            };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(text, (x1 + x2) / 2 - text.DesiredSize.Width / 2);
            Canvas.SetTop(text, y - text.DesiredSize.Height - 3);
            _hoverCanvas.Children.Add(text);
        }

        /// <summary>D-4: compact SI formatting for the hover readout.</summary>
        private static string SiSeconds(double s)
        {
            if (s <= 0) return "0 s";
            if (s < 1e-6) return (s * 1e9).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ns";
            if (s < 1e-3) return (s * 1e6).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " µs";
            if (s < 1.0) return (s * 1e3).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms";
            return s.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " s";
        }

        /// <summary>D-4: compact SI formatting for frequencies.</summary>
        private static string SiHz(double hz)
        {
            if (hz <= 0) return "—";
            if (hz >= 1e6) return (hz / 1e6).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>Toolbar: shift the lane view by a fraction of its
        /// height (+ = up, toward D0).</summary>
        public void PanY(double fractionOfHeight)
        {
            var axis = (NumericAxis)Chart.YAxis;
            if (axis == null || axis.VisibleRange == null) return;
            double min = Convert.ToDouble(axis.VisibleRange.Min);
            double max = Convert.ToDouble(axis.VisibleRange.Max);
            ApplyLaneRange(min + fractionOfHeight * (max - min),
                           max + fractionOfHeight * (max - min));
        }

        /// <summary>Clamp the viewport to the lane field plus a little
        /// breathing room in compact LA mode. Never shift actual sample,
        /// band, marker or rail coordinates to obtain that padding.</summary>
        private void ApplyLaneRange(double min, double max)
        {
            double bottom = -LaneViewPadding;
            double top = LaneFieldSpan() + LaneViewPadding;
            double span = max - min;
            var axis = (NumericAxis)Chart.YAxis;
            if (axis == null || !(span > 0)) return;
            if (span >= top - bottom)
            {
                axis.AutoRange = AutoRange.Never;
                axis.VisibleRange = new DoubleRange(bottom, top);
                return;
            }
            if (min < bottom) { max += bottom - min; min = bottom; }
            if (max > top) { min -= max - top; max = top; }
            axis.AutoRange = AutoRange.Never;
            axis.VisibleRange = new DoubleRange(min, max);
        }

        /// <summary>Jump the window to the start of the retained capture.</summary>
        public void JumpStart()
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.JumpStart();
            PushXRange(_navX.Offset, _navX.WindowMax);
            FlushViewportLanesNow();
            RaiseUserViewChanged(true);
        }

        /// <summary>Jump the window to the newest data.</summary>
        public void JumpEnd()
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.JumpEnd();
            PushXRange(_navX.Offset, _navX.WindowMax);
            FlushViewportLanesNow();
            RaiseUserViewChanged(false);
        }

        /// <summary>Fit the whole capture (lanes stay pinned).
        /// R153: DETERMINISTIC — the exact data window [0, end] is
        /// pushed, never an AutoRange that the next append silently
        /// re-decides (his fit verdict: «فیت درست عمل نمی‌کنه»).</summary>
        public void ZoomExtents()
        {
            _navX.Follow();
            double end = _dataEndSeconds > 0 ? MaxViewSeconds : _maxTimeSeconds;
            if (end > 0)
            {
                _navX.ViewFromAxis(0.0, end);
                PushXRange(0.0, end);   // the axis leaves auto by law (PushXRange)
                FlushViewportLanesNow(); // R180: synchronous viewport re-derive on Fit
            }
            else
            {
                ((NumericAxis)Chart.XAxis).AutoRange = AutoRange.Always;
            }
            EventHandler fit = ViewFit;
            if (fit != null) fit(this, EventArgs.Empty);
        }

        /// <summary>R190: Deterministically focus the X time viewport onto [startSeconds, endSeconds]
        /// (clamped to data extent) for Encoder command / byte / symbol navigation.</summary>
        public void ZoomToTimeRange(double startSeconds, double endSeconds)
        {
            if (double.IsNaN(startSeconds) || double.IsNaN(endSeconds) || !(endSeconds > startSeconds)) return;
            double maxEnd = _dataEndSeconds > 0 ? MaxViewSeconds : _maxTimeSeconds;
            double lo = Math.Max(0.0, startSeconds);
            double hi = maxEnd > 0.0 ? Math.Min(maxEnd, endSeconds) : endSeconds;
            if (!(hi > lo))
            {
                hi = lo + Math.Max(1e-9, endSeconds - startSeconds);
            }
            _navX.ViewFromAxis(lo, hi);
            PushXRange(lo, hi);
            FlushViewportLanesNow();
            RedrawProtocolGuide();
        }

        // ==================================================================
        // R190 — ENCODER PROTOCOL VISUAL GUIDE OVERLAY
        // Pure WPF Canvas in ChartCell (zero SciChart native annotation churn):
        //   * Command start/end ribbons + live decoded round-trip verdict
        //   * Cycle / Byte / Word start-end dividers & framing pills
        //   * Dashed vertical Reference-Clock bit grid + 0 / 1 / framing badges
        // ==================================================================
        private Canvas _protocolGuideCanvas;
        private CompiledProtocolPlan _guidePlan;
        private bool _guideHasRefClock;
        private bool _guideShowGrid = true;
        private bool _guideShowBits = true;
        private bool _guideShowCycles = true;

        private static readonly SolidColorBrush GuideCmdLineBrush = MakeFrozenBrush(0xCC, 0x3F, 0xB9, 0x50);
        private static readonly SolidColorBrush GuideCmdBgBrush = MakeFrozenBrush(0xD8, 0x10, 0x26, 0x1C);
        private static readonly SolidColorBrush GuideCmdErrBgBrush = MakeFrozenBrush(0xD8, 0x2E, 0x14, 0x18);
        private static readonly SolidColorBrush GuideCmdTextBrush = MakeFrozenBrush(0xFF, 0xB8, 0xF5, 0xC8);
        private static readonly SolidColorBrush GuideCycleDataLineBrush = MakeFrozenBrush(0xA8, 0x58, 0xA6, 0xFF);
        private static readonly SolidColorBrush GuideCycleFrameLineBrush = MakeFrozenBrush(0xA8, 0xD2, 0xA8, 0xFF);
        private static readonly SolidColorBrush GuideCycleEvenTintBrush = MakeFrozenBrush(0x12, 0x38, 0x8B, 0xFD);
        private static readonly SolidColorBrush GuideCycleOddTintBrush = MakeFrozenBrush(0x12, 0xA3, 0x71, 0xF7);
        private static readonly SolidColorBrush GuideCycleBgBrush = MakeFrozenBrush(0xDF, 0x16, 0x1E, 0x2E);
        private static readonly SolidColorBrush GuideCycleFrameBgBrush = MakeFrozenBrush(0xDF, 0x24, 0x19, 0x34);
        private static readonly SolidColorBrush GuideCycleTextBrush = MakeFrozenBrush(0xFF, 0xD5, 0xE8, 0xFF);
        private static readonly SolidColorBrush GuideBitGridBrush = MakeFrozenBrush(0x5A, 0x4E, 0xC9, 0xFF);

        /// <summary>R669 (B16): THE SHARED STYLE. The dash pattern used to
        /// be written "new DoubleCollection { 3.0, 3.0 }" inside the
        /// per-cell loop — twice per bit cell, on every repaint, every
        /// pan and every zoom frame. A DoubleCollection is a Freezable:
        /// an unfrozen one arrives with change notification wired up, so
        /// each of those objects cost an allocation AND a subscription,
        /// for a value that is the same two numbers forever. One frozen
        /// instance, created once, shared by every line.</summary>
        private static readonly DoubleCollection GuideBitGridDash = MakeFrozenDash(3.0, 3.0);

        /// <summary>R669 (B16): the decoder guide's two dash patterns, the
        /// same defect one screen over — a per-line allocation in a
        /// method called once per boundary.</summary>
        private static readonly DoubleCollection DecoderBitCellDash = MakeFrozenDash(3.0, 3.0);
        private static readonly DoubleCollection DecoderBoundaryDash = MakeFrozenDash(3.0, 2.0);

        private static DoubleCollection MakeFrozenDash(double on, double off)
        {
            var dash = new DoubleCollection { on, off };
            dash.Freeze();
            return dash;
        }

        /// <summary>R669 (B16): the smallest pixel width at which a bit
        /// cell is drawn at all, and the smallest gap between two grid
        /// lines. Named because the cap below is DERIVED from them
        /// instead of guessed.</summary>
        private const double GuideMinCellPx = 7.5;
        private const double GuideMinGridGapPx = 3.0;

        /// <summary>R669 (B16): a ceiling on guide elements per repaint
        /// that no plot can legitimately need — the real limit is the
        /// plot's own width, and this only stops a degenerate layout
        /// from allocating without bound.</summary>
        private const int GuideHardCeiling = 4096;
        private static readonly SolidColorBrush GuideBitZeroBgBrush = MakeFrozenBrush(0xD8, 0x0D, 0x25, 0x38);
        private static readonly SolidColorBrush GuideBitZeroBorderBrush = MakeFrozenBrush(0x98, 0x38, 0x8B, 0xFD);
        private static readonly SolidColorBrush GuideBitZeroTextBrush = MakeFrozenBrush(0xFF, 0x6C, 0xC6, 0xFF);
        private static readonly SolidColorBrush GuideBitOneBgBrush = MakeFrozenBrush(0xD8, 0x0E, 0x2D, 0x1F);
        private static readonly SolidColorBrush GuideBitOneBorderBrush = MakeFrozenBrush(0x98, 0x2E, 0xA0, 0x43);
        private static readonly SolidColorBrush GuideBitOneTextBrush = MakeFrozenBrush(0xFF, 0x56, 0xE3, 0x9F);
        private static readonly SolidColorBrush GuideBitTagBgBrush = MakeFrozenBrush(0xD8, 0x2C, 0x1E, 0x38);
        private static readonly SolidColorBrush GuideBitTagBorderBrush = MakeFrozenBrush(0x98, 0xA3, 0x71, 0xF7);
        private static readonly SolidColorBrush GuideBitTagTextBrush = MakeFrozenBrush(0xFF, 0xE2, 0xC5, 0xFF);

        private static SolidColorBrush MakeFrozenBrush(byte a, byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public void SetProtocolGuide(
            CompiledProtocolPlan plan,
            bool hasRefClockLane,
            bool showDashedGrid,
            bool showBitValues,
            bool showCycleBoundaries)
        {
            _guidePlan = plan;
            _guideHasRefClock = hasRefClockLane;
            _guideShowGrid = showDashedGrid;
            _guideShowBits = showBitValues;
            _guideShowCycles = showCycleBoundaries;
            RedrawProtocolGuide();
        }

        public void ClearProtocolGuide()
        {
            _guidePlan = null;
            if (_protocolGuideCanvas != null)
            {
                _protocolGuideCanvas.Children.Clear();
            }
        }

        private static int LowerBoundCmdSpan(List<ProtocolCommandSpan> list, double minTick)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (list[mid].EndTick < minTick) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static int LowerBoundCycleSpan(List<ProtocolCycleSpan> list, double minTick)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (list[mid].EndTick < minTick) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static int LowerBoundBitCell(List<ProtocolBitCell> list, double minTick)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (list[mid].EndTick < minTick) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private void RedrawProtocolGuide()
        {
            if (_protocolGuideCanvas == null) return;
            _protocolGuideCanvas.Children.Clear();
            if (_guidePlan == null || _guidePlan.Clock == null || _guidePlan.Clock.Fout <= 0.0) return;
            if (Chart == null || Chart.ActualWidth < 40.0 || Chart.ActualHeight < 30.0) return;

            double xMin = 0.0, xMax = 0.0;
            if (!TryGetVisibleXRange(out xMin, out xMax) || !(xMax > xMin)) return;

            var yAxis = Chart.YAxis as NumericAxis;
            if (yAxis == null || yAxis.VisibleRange == null) return;
            double yMin = Convert.ToDouble(yAxis.VisibleRange.Min);
            double yMax = Convert.ToDouble(yAxis.VisibleRange.Max);
            if (!(yMax > yMin)) return;

            double fout = _guidePlan.Clock.Fout;
            double minVisTick = xMin * fout;
            double maxVisTick = xMax * fout;

            double plotLeft = PlotOriginX();
            double plotRight = Math.Max(plotLeft + 4.0, Chart.ActualWidth - 2.0);
            double plotTop = PlotOriginY();
            double plotBottom = Math.Max(plotTop + 12.0, Chart.ActualHeight - PlotBottomInset());

            int roleCount = _guidePlan.Roles != null ? _guidePlan.Roles.Length : 1;
            int busOffset = _guideHasRefClock ? 1 : 0;
            int lastActiveLane = Math.Min(LaneCount - 1, Math.Max(0, busOffset + roleCount - 1));

            double topLaneUnits = LaneBaseY(0) + EffectiveLanePitch(0);
            double botLaneUnits = LaneBaseY(lastActiveLane);
            double yTopPx = Math.Max(plotTop, Math.Min(plotBottom, YToPixel(topLaneUnits, yMin, yMax)));
            double yBotPx = Math.Max(plotTop, Math.Min(plotBottom, YToPixel(botLaneUnits, yMin, yMax)));
            if (yBotPx < yTopPx + 16.0)
            {
                yTopPx = plotTop;
                yBotPx = plotBottom;
            }

            // 1. Cycle / Byte / Word start-end spans (alternating subtle tint + boundary dividers + labels)
            if (_guideShowCycles && _guidePlan.CycleSpans.Count > 0)
            {
                int cIdx = LowerBoundCycleSpan(_guidePlan.CycleSpans, minVisTick);
                int drawnCycles = 0;
                for (int i = cIdx; i < _guidePlan.CycleSpans.Count; i++)
                {
                    ProtocolCycleSpan cy = _guidePlan.CycleSpans[i];
                    if (cy.StartTick > maxVisTick) break;
                    double x0 = XToPixel(cy.StartTick / fout, xMin, xMax);
                    double x1 = XToPixel(cy.EndTick / fout, xMin, xMax);
                    double cx0 = Math.Max(plotLeft, x0);
                    double cx1 = Math.Min(plotRight, x1);
                    double visW = cx1 - cx0;
                    if (visW < 5.0) continue;
                    if (drawnCycles >= 110) break;
                    drawnCycles++;

                    if ((x1 - x0) >= 14.0)
                    {
                        var tint = new Rectangle
                        {
                            Width = visW,
                            Height = Math.Max(2.0, yBotPx - yTopPx),
                            Fill = (i & 1) == 0 ? GuideCycleEvenTintBrush : GuideCycleOddTintBrush,
                            IsHitTestVisible = false
                        };
                        Canvas.SetLeft(tint, cx0);
                        Canvas.SetTop(tint, yTopPx);
                        _protocolGuideCanvas.Children.Add(tint);
                    }

                    SolidColorBrush lineBr = cy.IsFraming ? GuideCycleFrameLineBrush : GuideCycleDataLineBrush;
                    if (x0 >= plotLeft && x0 <= plotRight)
                    {
                        _protocolGuideCanvas.Children.Add(new Line
                        {
                            X1 = x0, X2 = x0, Y1 = yTopPx + 20.0, Y2 = yBotPx,
                            Stroke = lineBr, StrokeThickness = 1.25, IsHitTestVisible = false
                        });
                    }
                    if (x1 >= plotLeft && x1 <= plotRight)
                    {
                        _protocolGuideCanvas.Children.Add(new Line
                        {
                            X1 = x1, X2 = x1, Y1 = yTopPx + 20.0, Y2 = yBotPx,
                            Stroke = lineBr, StrokeThickness = 1.25, IsHitTestVisible = false
                        });
                    }

                    if ((x1 - x0) >= 34.0 && visW >= 28.0 && !string.IsNullOrEmpty(cy.Label))
                    {
                        string lbl = cy.Label;
                        if (visW < 68.0 && lbl.Length > 8)
                        {
                            int sp = lbl.IndexOf(' ');
                            if (sp > 0 && sp < lbl.Length) lbl = lbl.Substring(0, Math.Min(lbl.Length, sp + 5));
                        }
                        var badge = new Border
                        {
                            Background = cy.IsFraming ? GuideCycleFrameBgBrush : GuideCycleBgBrush,
                            BorderBrush = lineBr,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(3),
                            Width = Math.Max(20.0, visW - 2.0),
                            Height = 16.0,
                            Padding = new Thickness(3, 0, 3, 0),
                            Child = new TextBlock
                            {
                                Text = lbl,
                                FontFamily = new FontFamily("Consolas"),
                                FontSize = 9.5,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = GuideCycleTextBrush,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        };
                        Canvas.SetLeft(badge, cx0 + 1.0);
                        Canvas.SetTop(badge, plotTop + 22.0);
                        _protocolGuideCanvas.Children.Add(badge);
                    }
                }
            }

            // 2. Dashed Reference-Clock Bit Grid + 0 / 1 / Framing Pills
            if ((_guideShowGrid || _guideShowBits) && _guidePlan.BitCells.Count > 0)
            {
                // R669 (B16): the cap used to be the literal 180, and it
                // was neither derived nor announced. A cell is only drawn
                // when it is at least GuideMinCellPx wide, so the most a
                // plot can legitimately show is its own width divided by
                // that — 256 cells on a 1920 px plot, 180 on a 1350 px
                // one. Every plot WIDER than 1350 px therefore lost the
                // grid on its right-hand cells: at 1920 px the guide
                // stopped after 70 % of the visible cells and said
                // nothing, so a 10 000-cell preview looked like a grid
                // that had simply decided to end. The budget now follows
                // the plot, and if anything is still dropped the guide
                // SAYS SO rather than fading out mid-record.
                int guideBudget = (int)((plotRight - plotLeft) / GuideMinCellPx) + 8;
                if (guideBudget < 32) guideBudget = 32;
                if (guideBudget > GuideHardCeiling) guideBudget = GuideHardCeiling;
                int bIdx = LowerBoundBitCell(_guidePlan.BitCells, minVisTick);
                int drawnBits = 0;
                int skippedForBudget = 0;
                double lastGridX = -9999.0;
                for (int i = bIdx; i < _guidePlan.BitCells.Count; i++)
                {
                    ProtocolBitCell bc = _guidePlan.BitCells[i];
                    if (bc.StartTick > maxVisTick) break;
                    double x0 = XToPixel(bc.StartTick / fout, xMin, xMax);
                    double x1 = XToPixel(bc.EndTick / fout, xMin, xMax);
                    double cellW = x1 - x0;
                    if (cellW < GuideMinCellPx) continue;
                    if (drawnBits >= guideBudget) { skippedForBudget++; continue; }
                    drawnBits++;

                    if (_guideShowGrid)
                    {
                        if (x0 >= plotLeft && x0 <= plotRight && Math.Abs(x0 - lastGridX) >= GuideMinGridGapPx)
                        {
                            var dl = new Line
                            {
                                X1 = x0, X2 = x0,
                                Y1 = Math.Max(plotTop + 38.0, yTopPx + 4.0),
                                Y2 = yBotPx,
                                Stroke = GuideBitGridBrush,
                                StrokeThickness = 0.9,
                                StrokeDashArray = GuideBitGridDash,
                                IsHitTestVisible = false
                            };
                            _protocolGuideCanvas.Children.Add(dl);
                            lastGridX = x0;
                        }
                        bool endSeparated = (i + 1 >= _guidePlan.BitCells.Count)
                            || (_guidePlan.BitCells[i + 1].StartTick != bc.EndTick);
                        if (endSeparated && x1 >= plotLeft && x1 <= plotRight)
                        {
                            var dlEnd = new Line
                            {
                                X1 = x1, X2 = x1,
                                Y1 = Math.Max(plotTop + 38.0, yTopPx + 4.0),
                                Y2 = yBotPx,
                                Stroke = GuideBitGridBrush,
                                StrokeThickness = 0.9,
                                StrokeDashArray = GuideBitGridDash,
                                IsHitTestVisible = false
                            };
                            _protocolGuideCanvas.Children.Add(dlEnd);
                            lastGridX = x1;
                        }
                    }

                    if (_guideShowBits && cellW >= 13.5 && !string.IsNullOrEmpty(bc.Tag))
                    {
                        double cx0 = Math.Max(plotLeft, x0);
                        double cx1 = Math.Min(plotRight, x1);
                        double visW = cx1 - cx0;
                        if (visW >= 11.0)
                        {
                            int dataLane = Math.Min(LaneCount - 1, Math.Max(0, busOffset + bc.DataRoleIndex));
                            double baseY = LaneBaseY(dataLane);
                            double ampY = LaneAmpOf(dataLane);
                            double pillCenterY = YToPixel(baseY + ampY * 1.24, yMin, yMax);
                            pillCenterY = Math.Max(plotTop + 40.0, Math.Min(plotBottom - 16.0, pillCenterY - 7.5));

                            SolidColorBrush bg = GuideBitTagBgBrush;
                            SolidColorBrush bd = GuideBitTagBorderBrush;
                            SolidColorBrush fg = GuideBitTagTextBrush;
                            if (bc.BitValue == 0 && bc.Tag == "0")
                            {
                                bg = GuideBitZeroBgBrush; bd = GuideBitZeroBorderBrush; fg = GuideBitZeroTextBrush;
                            }
                            else if (bc.BitValue == 1 && bc.Tag == "1")
                            {
                                bg = GuideBitOneBgBrush; bd = GuideBitOneBorderBrush; fg = GuideBitOneTextBrush;
                            }

                            double pillW = Math.Min(Math.Max(11.0, visW - 2.0), Math.Max(22.0, bc.Tag.Length * 7.5 + 8.0));
                            double pillLeft = cx0 + 0.5 * (visW - pillW);
                            var pill = new Border
                            {
                                Background = bg,
                                BorderBrush = bd,
                                BorderThickness = new Thickness(0.9),
                                CornerRadius = new CornerRadius(2.5),
                                Width = pillW,
                                Height = 14.5,
                                Child = new TextBlock
                                {
                                    Text = bc.Tag,
                                    FontFamily = new FontFamily("Consolas"),
                                    FontSize = 9.0,
                                    FontWeight = FontWeights.Bold,
                                    Foreground = fg,
                                    HorizontalAlignment = HorizontalAlignment.Center,
                                    VerticalAlignment = VerticalAlignment.Center
                                }
                            };
                            Canvas.SetLeft(pill, pillLeft);
                            Canvas.SetTop(pill, pillCenterY);
                            _protocolGuideCanvas.Children.Add(pill);
                        }
                    }
                }

                // R669 (B16): if the budget still could not cover every
                // visible cell, SAY SO. A guide that quietly stops is
                // worse than no guide: the operator reads the empty
                // right-hand side as "no bit boundaries here" instead of
                // "this drawing gave up". One label, at the edge where
                // the grid ends.
                if (skippedForBudget > 0)
                {
                    var truncated = new TextBlock
                    {
                        Text = "\u2192 bit grid truncated \u2014 "
                            + skippedForBudget.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " more visible cell(s) not drawn (zoom in)",
                        Foreground = GuideBitGridBrush,
                        FontSize = 10.0,
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(truncated, Math.Max(plotLeft, plotRight - 260.0));
                    Canvas.SetTop(truncated, plotTop + 24.0);
                    _protocolGuideCanvas.Children.Add(truncated);
                }
            }

            // 3. Command Start/End Ribbons + Live Decoded Verdicts (always drawn on top)
            if (_guidePlan.CommandSpans.Count > 0)
            {
                int kIdx = LowerBoundCmdSpan(_guidePlan.CommandSpans, minVisTick);
                int drawnCmds = 0;
                for (int i = kIdx; i < _guidePlan.CommandSpans.Count; i++)
                {
                    ProtocolCommandSpan cs = _guidePlan.CommandSpans[i];
                    if (cs.StartTick > maxVisTick) break;
                    double x0 = XToPixel(cs.StartTick / fout, xMin, xMax);
                    double x1 = XToPixel(cs.EndTick / fout, xMin, xMax);
                    double cx0 = Math.Max(plotLeft, x0);
                    double cx1 = Math.Min(plotRight, x1);
                    double visW = cx1 - cx0;
                    if (visW < 3.0) continue;
                    if (drawnCmds >= 64) break;
                    drawnCmds++;

                    if (x0 >= plotLeft && x0 <= plotRight)
                    {
                        _protocolGuideCanvas.Children.Add(new Line
                        {
                            X1 = x0, X2 = x0, Y1 = plotTop + 2.0, Y2 = yBotPx,
                            Stroke = GuideCmdLineBrush, StrokeThickness = 1.7, IsHitTestVisible = false
                        });
                    }
                    if (x1 >= plotLeft && x1 <= plotRight)
                    {
                        _protocolGuideCanvas.Children.Add(new Line
                        {
                            X1 = x1, X2 = x1, Y1 = plotTop + 2.0, Y2 = yBotPx,
                            Stroke = GuideCmdLineBrush, StrokeThickness = 1.7, IsHitTestVisible = false
                        });
                    }

                    if (visW >= 26.0)
                    {
                        string hdr = cs.SummaryLabel;
                        if (!string.IsNullOrEmpty(cs.DecodedLabel) && visW >= 140.0)
                        {
                            hdr = hdr + "  |  " + cs.DecodedLabel;
                        }
                        var cmdBanner = new Border
                        {
                            Background = (cs.DecodedLabel != null && cs.DecodedLabel.StartsWith("✗", StringComparison.Ordinal))
                                ? GuideCmdErrBgBrush
                                : GuideCmdBgBrush,
                            BorderBrush = GuideCmdLineBrush,
                            BorderThickness = new Thickness(1.1),
                            CornerRadius = new CornerRadius(3),
                            Width = Math.Max(22.0, visW - 2.0),
                            Height = 18.0,
                            Padding = new Thickness(5, 0, 5, 0),
                            Child = new TextBlock
                            {
                                Text = hdr,
                                FontFamily = new FontFamily("Consolas"),
                                FontSize = 10.0,
                                FontWeight = FontWeights.Bold,
                                Foreground = GuideCmdTextBrush,
                                HorizontalAlignment = HorizontalAlignment.Left,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        };
                        Canvas.SetLeft(cmdBanner, cx0 + 1.0);
                        Canvas.SetTop(cmdBanner, plotTop + 2.0);
                        _protocolGuideCanvas.Children.Add(cmdBanner);
                    }
                }
            }
        }

        // ==================================================================
        // R153 — THE END-OF-DATA LAW (his verdict: «بعد از اینکه سیگنال
        // تمام می‌شه یک شیب منحنی به پایین می‌کشه — باید دقیقاً معلوم
        // باشه از کجا به بعد دیتا نیست»).
        //   * the data ends at a KNOWN second (the capture's own last
        //     sample) — never an extrapolated tail;
        //   * a dashed END marker + label sits ON that second, so the
        //     boundary is unmistakable at any zoom;
        //   * every view push is CLAMPED to it — the chart cannot be
        //     panned or zoomed past the last sample into the void, so
        //     nothing is drawn where there is no data.
        // ==================================================================
        private double _dataEndSeconds;
        private VerticalLineAnnotation _dataEndLine;
        private BoxAnnotation _dataEndBand;
        private TextAnnotation _dataEndText;

        /// <summary>R154: the NO-DATA zone's width as a fraction of the
        /// DATA span. The view may reach this far past the last sample
        /// and no further, so the boundary is always on screen with the
        /// zone beside it — his law: «از کجا به بعد دیتا نیست باید دقیق
        /// معلوم باشه»، never an unexplained slope.</summary>
        public const double NoDataPadFraction = 0.06;

        /// <summary>R154: the widest second the view may show (the data
        /// plus the NO-DATA zone).</summary>
        public double MaxViewSeconds
        {
            get { return _dataEndSeconds > 0 ? _dataEndSeconds * (1.0 + NoDataPadFraction) : 0.0; }
        }

        /// <summary>Declare where the data ends: the dashed boundary, the
        /// NO-DATA zone, the label, and the clamp that keeps every view
        /// on the data's side of it. ShowCapture / AppendStream call it
        /// from their own samples; the rack calls it after its rebuild.</summary>
        public void SetDataEnd(double seconds, string label)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return;
            if (seconds <= 0)
            {
                ClearDataEnd();
                return;
            }
            _dataEndSeconds = seconds;
            string text = string.IsNullOrEmpty(label) ? "END OF DATA" : label;
            double padEnd = MaxViewSeconds;
            if (_dataEndLine == null)
            {
                _dataEndLine = new VerticalLineAnnotation
                {
                    IsEditable = false,
                    Stroke = new SolidColorBrush(Color.FromRgb(0xF0, 0x4A, 0x4A)),
                    StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection(new double[] { 4, 3 }),
                    ShowLabel = false
                };
                Chart.Annotations.Add(_dataEndLine);
            }
            _dataEndLine.X1 = seconds;
            if (_dataEndBand == null)
            {
                _dataEndBand = new BoxAnnotation
                {
                    Y1 = 0,
                    Y2 = LaneFieldSpan(),
                    Background = new SolidColorBrush(Color.FromArgb(0x2A, 0xF0, 0x4A, 0x4A)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x4A, 0x4A)),
                    BorderThickness = new Thickness(0),
                    IsEditable = false
                };
                Chart.Annotations.Add(_dataEndBand);
            }
            _dataEndBand.X1 = seconds;
            _dataEndBand.X2 = padEnd;
            _dataEndBand.Y2 = LaneFieldSpan();
            if (_dataEndText == null)
            {
                // the label rides the NO-DATA zone's own left edge and
                // reads to the right — inside the band at every zoom
                // (the R153 version sat on the boundary and was clipped).
                _dataEndText = new TextAnnotation
                {
                    X1 = padEnd,
                    Y1 = LaneFieldSpan() - 2.0,
                    Text = text,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Right,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0x8A, 0x8A))
                };
                Chart.Annotations.Add(_dataEndText);
            }
            _dataEndText.Text = text;
            _dataEndText.X1 = padEnd;
            _dataEndText.Y1 = LaneFieldSpan() - 2.0;
            ClampViewToData();
        }

        private void ClearDataEnd()
        {
            if (_dataEndLine != null) { Chart.Annotations.Remove(_dataEndLine); _dataEndLine = null; }
            if (_dataEndBand != null) { Chart.Annotations.Remove(_dataEndBand); _dataEndBand = null; }
            if (_dataEndText != null) { Chart.Annotations.Remove(_dataEndText); _dataEndText = null; }
            _dataEndSeconds = 0;
        }

        // ==================================================================
        // R189: Trigger Marker ("T") — vertical dashed amber marker + top badge
        // marking the exact sample timestamp where the trigger pattern fired.
        // ==================================================================
        private VerticalLineAnnotation _triggerLine;
        private TextAnnotation _triggerText;

        public void SetTriggerMarker(double? timeSeconds, string label = "T")
        {
            if (!timeSeconds.HasValue
                || double.IsNaN(timeSeconds.Value)
                || double.IsInfinity(timeSeconds.Value)
                || timeSeconds.Value < 0.0)
            {
                ClearTriggerMarker();
                return;
            }
            double tSec = timeSeconds.Value;
            string badge = string.IsNullOrEmpty(label) ? "T" : label;
            if (_triggerLine == null)
            {
                _triggerLine = new VerticalLineAnnotation
                {
                    IsEditable = false,
                    Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0xB7, 0x4D)),
                    StrokeThickness = 1.6,
                    StrokeDashArray = new DoubleCollection(new double[] { 5, 3 }),
                    ShowLabel = false
                };
                Chart.Annotations.Add(_triggerLine);
            }
            _triggerLine.X1 = tSec;
            if (_triggerText == null)
            {
                _triggerText = new TextAnnotation
                {
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x26, 0x1A, 0x08)),
                    Padding = new Thickness(4, 1, 4, 1),
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4F))
                };
                Chart.Annotations.Add(_triggerText);
            }
            _triggerText.X1 = tSec;
            _triggerText.Y1 = LaneFieldSpan() - 1.5;
            _triggerText.Text = badge;
        }

        public void ClearTriggerMarker()
        {
            if (_triggerLine != null) { Chart.Annotations.Remove(_triggerLine); _triggerLine = null; }
            if (_triggerText != null) { Chart.Annotations.Remove(_triggerText); _triggerText = null; }
        }

        /// <summary>The clamp: a view may start at 0 and may end at the
        /// NO-DATA zone's far edge — never further. The data is the
        /// truth, the void is not.</summary>
        // ------------------------------------------------------------------
        // R170: THE REPEAT MARKS. His verdict on the preview: «بعضی‌اش تکرار
        // می‌شه اصلاً درست نیست … معلوم نیست تا کجاست». A repeating design
        // must SHOW its repeats: one thin line at the end of every loop, so
        // the eye can count them and see that the picture really is periodic
        // (and where the design's own table starts over).
        // ------------------------------------------------------------------
        private readonly List<VerticalLineAnnotation> _loopMarks = new List<VerticalLineAnnotation>();

        /// <summary>Mark every loop boundary in view: `loopSeconds` is one
        /// repetition of the design, `count` how many the window holds. A
        /// non-positive loop, or a single repetition, clears the marks (a
        /// line on the data's own end is the END marker's job).</summary>
        public void SetLoopMarks(double loopSeconds, int count)
        {
            foreach (VerticalLineAnnotation mark in _loopMarks)
            {
                Chart.Annotations.Remove(mark);
            }
            _loopMarks.Clear();
            if (loopSeconds <= 0 || count < 2 || double.IsNaN(loopSeconds)) return;
            for (int i = 1; i < count; i++)
            {
                var mark = new VerticalLineAnnotation
                {
                    X1 = loopSeconds * i,
                    IsEditable = false,
                    Stroke = new SolidColorBrush(Color.FromArgb(0x66, 0xC8, 0xC8, 0xC8)),
                    StrokeThickness = 1.0,
                    StrokeDashArray = new DoubleCollection(new double[] { 2, 4 }),
                    ShowLabel = false
                };
                Chart.Annotations.Add(mark);
                _loopMarks.Add(mark);
            }
        }

        private void ClampViewToData()
        {
            if (_dataEndSeconds <= 0) return;
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            double max = MaxViewSeconds;
            bool moved = false;
            if (a < 0) { b -= a; a = 0; moved = true; }
            if (b > max) { a -= b - max; b = max; moved = true; }
            if (a < 0) a = 0;
            if (!(b > a)) return;
            if (moved) PushXRange(a, b);
        }

        // R84 (stage 7.6): touch pinch on the time axis — the Keysight
        // gesture. Fingers APART (scale > 1) zooms in, pinch-together zooms
        // out, around the viewport centre. WPF raises ManipulationDelta for
        // TOUCH only; mouse users keep the wheel / rubber band / toolbar.
        private void OnChartPinch(object sender, ManipulationDeltaEventArgs e)
        {
            double scale = e.DeltaManipulation.Scale.X;
            if (scale > 0.2 && scale < 5.0 && Math.Abs(scale - 1.0) > 0.01)
            {
                NavZoom(1.0 / scale);
            }
            e.Handled = true;
        }

        private void NavZoom(double factor)
        {
            double a, b;
            if (!TryGetVisibleXRange(out a, out b)) return;
            _navX.ViewFromAxis(a, b);
            _navX.Zoom(factor, null);
            PushXRange(_navX.Offset, _navX.WindowMax);
            FlushViewportLanesNow();
            RaiseUserViewChanged(false);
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
        }

        private void RaiseUserViewChanged()
        {
            EventHandler handler = UserViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void RaiseUserViewChanged(bool isPan)
        {
            LastUserViewChangeWasPan = isPan;
            RaiseUserViewChanged();
        }

        private void WireNavigation()
        {
            // D-7 (his verdict: «نیاز به این پنجره اوورویو دیگه نداریم»):
            // the overview strip is GONE — the chart pans by mouse (left-drag
            // time pan, right-drag lane pan, Ctrl+drag the directional zoom,
            // the wheel zooms); only the X-axis echo law stays wired.
            if (_navWired || Chart == null) return;
            _navWired = true;
            ((NumericAxis)Chart.XAxis).VisibleRangeChanged += OnXVisibleRangeChanged;
        }

        private void OnXVisibleRangeChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            if (Chart == null) return;
            double a, b;
            if (!TryGetRangeValues(e.NewVisibleRange, out a, out b)) return;
            _axisXMin = a;
            _axisXMax = b;
            ScheduleBandLod();   // R80: re-merge the decoder bands for this zoom
            ScheduleLaneLod();   // R85: re-derive the lanes from the retained words at this density
            if (IsEchoOfPush(a, b)) return;            // our own programmatic write
            UpdateNavRegion();                          // the region may have grown just now
            // R153 (his «زوم و پن و فیت با چارت هم‌دست نیستن — بعضی
            // وقتا خوبه بعضی وقتا بد»): the old code RETURNED here when
            // the new range merely LOOKED like the auto-range — a 10%
            // heuristic on top of a live data extent — so the axis stayed
            // AutoRange.Always, and every later Clear+Append re-fitted
            // the view to whatever data was on the series AT THAT MOMENT
            // (the per-lane emit lands between frames): the transient
            // partial extent is exactly the mystery diagonal after the
            // last sample, and the reason a zoom «stuck» only sometimes.
            // LAW: a non-echo range change ALWAYS takes the axis out of
            // auto — the view is the user's (or an explicit push's).
            var axis = (NumericAxis)Chart.XAxis;
            if (axis.AutoRange != AutoRange.Never) axis.AutoRange = AutoRange.Never;
            // R154: the wheel/pan paths bypass SetViewWindow — the clamp
            // rides here too, so the view can never be dragged past the
            // NO-DATA zone's edge into an empty screen.
            if (_dataEndSeconds > 0 && (a < 0 || b > MaxViewSeconds))
            {
                ClampViewToData();
            }
            _navX.ViewFromAxis(a, b);
            RaiseUserViewChanged(false);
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
            // D-7 build-fix: the strip is retired, but this body STAYS
            // live — _navX is the X navigation model the chart uses.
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
            // R149: the X axis' own hard limit rides the data region —
            // wheel/rubber-band paths that bypass the navigation model
            // still cannot pan the view into the void past the data
            // (where markers used to pile into the left margin).
            try
            {
                var axis = (NumericAxis)Chart.XAxis;
                axis.VisibleRangeLimit = _navX.Span > 0
                    ? new DoubleRange(_navX.Base, _navX.Base + _navX.Span)
                    : null;
            }
            catch (Exception) { /* a headless surface has no axis law to give */ }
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
        // Overview drawing — RETIRED (D-7): only the no-op entry remains,
        // so the timer's dirty path and the Loaded delegate still land.
        // ------------------------------------------------------------------
        private void RedrawOverview()
        {
            // D-7 build-fix: the strip is gone — nothing to draw, ever.
            _overviewDirty = false;
        }

        // D-7 build-fix: the overview's pixel mappers (XToPx/PxToX/
        // ColOf), the envelope and viewport-rect painters, the drag
        // enum/fields and the strip's three input handlers are RETIRED
        // with the strip itself — deleted, not stubbed (their XAML
        // element is gone; on his machine every one was a CS0103).

        /// <summary>R237: emit one point into the lane's EXACT-SIZE buffer
        /// (the count pass pre-sized it — no grow, no copy, no
        /// allocation).</summary>
        private static void EmitInto(double[] xs, double[] ys, ref int pointCount, double x, double y)
        {
            // R174.1: a series may only ever be appended with NON-DECREASING x.
            // One stray x (the pooled block end above) made SciChart abort the
            // whole paint and the preview froze on an older picture. The guard
            // makes that class unreachable from the chart: the geometry is
            // clamped here, never silently unsorted.
            if (pointCount > 0 && x < xs[pointCount - 1])
            {
                x = xs[pointCount - 1];
            }
            xs[pointCount] = x;
            ys[pointCount] = y;
            pointCount++;
        }
    }
}
