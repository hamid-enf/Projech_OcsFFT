// R677: THE DIGITAL OUTPUT CHART, ON OUR OWN ENGINE.
//
// The owner's instruction opening the new phase: take the chart the
// rack, servo, DC and stepper previews use -- one class, DigitalLaneChart,
// four instances -- and replace the vendor control inside it with the
// native engine. It was chosen to go first precisely because it is NOT a
// real-time chart: a pattern is compiled, shown and navigated, so a
// mistake here costs a redraw, not a dropped capture.
//
// WHAT THIS IS. A drop-in for DigitalLaneChart across the Digital Output
// surface: the exact 24 members the rack and encoder previews call,
// same names, same signatures, same semantics, implemented over
// NativeChartSurface. The window's code-behind does not change; only
// which type the XAML instantiates does.
//
//   AddTimeMarker ClearAll ClearLaneBadges ClearProtocolGuide
//   CompactHiddenLanes LatestSeconds MaxViewSeconds RemoveTimeMarkers
//   SetDataEnd SetLaneBadge SetLaneName SetLaneRailLevels SetLoopMarks
//   SetProtocolGuide SetTimeAxisTitle SetViewWindow SetVisibleLanes
//   ShowCapture TimeMarkerMoved TimeMarkerPosition TryGetViewWindow
//   Visibility ZoomExtents ZoomToTimeRange
//
// (Visibility is FrameworkElement's and is inherited, so 23 are declared
// here. It is listed because the window sets it, and a member the window
// uses is part of the contract whoever happens to define it.)
//
// EVERY OPTION THE VENDOR HAS, OR BETTER -- the owner named the centre
// dashed lines and the end/stop markers by hand. Both are now engine
// geometry in NativeLaneMarks, not retained annotation objects:
//
//   * loop marks keep the vendor's dash {2,4} / #66C8C8C8 / 1.0 and its
//     rule that fewer than two repetitions draw nothing, and ADD
//     thinning -- the vendor emits every boundary it is given, so a long
//     design at a wide zoom stacks hundreds of lines on one pixel
//     column; here they decimate by a whole stride and the chart can
//     report that stride instead of implying a density the screen
//     cannot carry.
//   * the end marker keeps dash {4,3} / #F04A4A / 1.5, the #2AF04A4A
//     NO-DATA zone, the "END OF DATA" caption and the 6 % pad, and the
//     view clamp that goes with them.
//
// THE LANE RAIL stays WPF (names, colour chips, live 0/1 badges): it is
// a column of text beside the plot, it is not redrawn per frame, and
// re-implementing it as geometry would buy nothing and lose the
// accessibility of real TextBlocks.
//
// WHAT IS DELIBERATELY NOT HERE. The vendor control also serves
// LogicAnalyzerWindow (34 members) and PatternOut (2). Those are not the
// Digital Output window and are not in this round's contract; they keep
// the vendor chart until their own surfaces are taken. That is why this
// is a NEW type beside the old one rather than a rewrite of it: the two
// coexist until the last caller moves.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>The Digital Output lane chart, rendered by the native
    /// engine. API-compatible with DigitalLaneChart over the 24 members
    /// the rack and encoder previews use.</summary>
    public class NativeDigitalLaneChart : Grid, IZoomableChart, IVerticalPanChart
    {
        /// <summary>Lane geometry, kept identical to the vendor control
        /// so a saved view restores to the same picture: sixteen lanes,
        /// D0 at the TOP, low at (15-k)*LaneStep and high LaneAmp above.</summary>
        public const int LaneCount = 16;
        public const double LaneStep = 8.0;
        public const double LaneAmp = 4.0;
        public const double LaneRailWidth = 96.0;

        private readonly NativeChartSurface _surface = new NativeChartSurface();
        private readonly Border _rail = new Border();
        private readonly Canvas _railCanvas = new Canvas();
        private readonly Border[] _railRows = new Border[LaneCount];
        private int[] _rowToLane = new int[0];
        private readonly string[] _laneNames = new string[LaneCount];
        private readonly string[] _laneBadges = new string[LaneCount];
        private readonly bool[] _laneVisible = new bool[LaneCount];
        private readonly Dictionary<int, double> _timeMarkers = new Dictionary<int, double>();
        private readonly TextBlock[] _railNames = new TextBlock[LaneCount];
        private readonly TextBlock[] _railBadges = new TextBlock[LaneCount];
        private readonly TextBlock[] _railLevels = new TextBlock[LaneCount];

        private CompiledProtocolPlan _pendingGuidePlan;
        private int _pendingGuideFlags;
        private static readonly NativeAnnotationSet NoAnnotations =
            new NativeAnnotationSet(new NativeAnnotation[0]);

        private uint[] _words;
        private int _streamCapacity;
        private long _streamTotalWords;
        private uint[] _streamScratch;
        // The LA's burst boundaries belong to the CAPTURE, never to a
        // decoder or a view. They must reach NativeLogicSlice unchanged.
        private int _segmentLength;
        private int _segmentOffset;
        private int[] _segmentStarts;
        private double _sampleRateHz;
        private double _t0Seconds;
        private uint _railWord;
        private bool _compactHiddenLanes;
        private NativeEncoderGuideReport _guideReport;
        private NativeChartDocument _document;
        private bool _inGuideRefresh;

        public NativeDigitalLaneChart()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                _laneNames[i] = "D" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _laneVisible[i] = true;
            }
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _rail.Width = LaneRailWidth;
            _rail.Background = new SolidColorBrush(Color.FromArgb(0xE5, 0x14, 0x14, 0x18));
            _rail.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x42));
            _rail.BorderThickness = new Thickness(0, 0, 1, 0);
            _rail.Child = _railCanvas;
            _rail.ClipToBounds = true;
            Grid.SetColumn(_rail, 0);
            Children.Add(_rail);

            Grid.SetColumn(_surface, 1);
            Children.Add(_surface);
            BuildRail();

            // R678: the rail is placed FROM the engine, so it has to be
            // replaced whenever the engine's rows move -- a new document, a
            // zoom, a lane pan, or simply a resize. Listening to the engine
            // is what makes the alignment hold without anyone remembering
            // to call LayoutRail by hand.
            // R678: the engine drew a lane-name column of its own, in its
            // own left gutter, saying "D0".."D15" -- next to this rail
            // saying "PA8 TIM1_CH1". Two name columns that disagree, and
            // the plot paying for both. The rail is the one with the
            // operator's pin names, levels and badges, so it wins and the
            // engine's gutter is turned off.
            _surface.LaneNameGutterEnabled = false;

            _surface.ViewportChanged += delegate { OnEngineViewChanged(); };
            _surface.SizeChanged += delegate { LayoutRail(); };
            SizeChanged += delegate { LayoutRail(); };
        }

        /// <summary>The engine behind the control. Exposed so the window
        /// can reach native-only capability (the decode ribbon, chrome,
        /// edge snap) without this adapter having to proxy all 603
        /// members -- an adapter that re-declares everything is a second
        /// place for the API to drift.</summary>
        public NativeChartSurface Surface { get { return _surface; } }

        // ---------------- capture ----------------

        /// <summary>Declare discontinuities before ShowCapture; explicit
        /// starts (including empty) override uniform burst geometry. This
        /// is a display contract only; it cannot repair missing samples.</summary>
        public void SetCaptureSegments(int segmentLength, int segmentOffset)
        {
            SetCaptureSegments(segmentLength, segmentOffset, null);
        }

        public void SetCaptureSegments(int segmentLength, int segmentOffset, int[] segmentStarts)
        {
            _segmentLength = segmentLength > 1 ? segmentLength : 0;
            _segmentOffset = _segmentLength > 1
                ? (((segmentOffset % _segmentLength) + _segmentLength) % _segmentLength) : 0;
            _segmentStarts = segmentStarts == null ? null : (int[])segmentStarts.Clone();
            if (_words != null) RebuildRows();
        }

        /// <summary>Show a logic capture: one uint per sample, bit k is
        /// lane k.</summary>
        public void ShowCapture(uint[] words, double sampleRateHz)
        {
            ShowCapture(words, sampleRateHz, 0.0);
        }

        /// <summary>Show a logic capture starting at t0.</summary>
        public void ShowCapture(uint[] words, double sampleRateHz, double t0Seconds)
        {
            if (words == null || words.Length == 0 || sampleRateHz <= 0.0)
            {
                ClearAll();
                return;
            }
            if (words.Length < 2)
            {
                // The slicer refuses a one-sample capture, and it is
                // right to: a single level is not a waveform. Say so by
                // clearing rather than by throwing out of a setter.
                ClearAll();
                return;
            }
            _words = words;
            _sampleRateHz = sampleRateHz;
            _t0Seconds = t0Seconds;
            double span = (words.Length - 1) / sampleRateHz;
            ApplyDocument(BuildDocument(t0Seconds, t0Seconds + span));
            UpdateRail();
        }

        /// <summary>Reset and prepare a bounded streaming digital FIFO.</summary>
        public void BeginStream(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            if (fifoCapacity > 262144) fifoCapacity = 262144;
            _streamCapacity = fifoCapacity;
            _streamTotalWords = 0L;
            _streamScratch = null;
            _words = null;
            _segmentLength = 0;
            _segmentOffset = 0;
            _segmentStarts = null;
            _sampleRateHz = 0.0;
            _t0Seconds = 0.0;
            _timeMarkers.Clear();
            ApplyDocument(null);
            _surface.SetAnnotations(NoAnnotations);
            _surface.ClearProtocolGuides();
            _surface.SetDataEnd(0.0, null);
            _surface.SetLoopMarks(0.0, 0);
            UpdateRail();
        }

        /// <summary>Append a chunk of digital bus words onto the streaming FIFO.</summary>
        public void AppendStream(uint[] words, double sampleRateHz)
        {
            if (words == null || words.Length == 0) return;
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (_streamCapacity <= 0) BeginStream(Math.Max(10000, words.Length * 4));

            int cap = _streamCapacity;
            if (_streamScratch == null || _streamScratch.Length != cap)
                _streamScratch = new uint[cap];

            int prevCount = (int)Math.Min(_streamTotalWords, (long)cap);
            int addCount = words.Length;
            int nextCount;
            if (addCount >= cap)
            {
                Array.Copy(words, addCount - cap, _streamScratch, 0, cap);
                nextCount = cap;
            }
            else if (prevCount + addCount <= cap)
            {
                Array.Copy(words, 0, _streamScratch, prevCount, addCount);
                nextCount = prevCount + addCount;
            }
            else
            {
                int drop = prevCount + addCount - cap;
                int keep = prevCount - drop;
                if (keep > 0) Array.Copy(_streamScratch, drop, _streamScratch, 0, keep);
                Array.Copy(words, 0, _streamScratch, keep, addCount);
                nextCount = cap;
            }
            _streamTotalWords += addCount;

            long firstWordIdx = _streamTotalWords - nextCount;
            double t0 = firstWordIdx / sampleRateHz;
            uint[] displayWords;
            if (nextCount == 1)
            {
                displayWords = new uint[] { _streamScratch[0], _streamScratch[0] };
            }
            else
            {
                displayWords = new uint[nextCount];
                Array.Copy(_streamScratch, 0, displayWords, 0, nextCount);
            }

            _words = displayWords;
            _sampleRateHz = sampleRateHz;
            _t0Seconds = t0;
            double endSec = t0 + (displayWords.Length - 1) / sampleRateHz;
            ApplyDocument(BuildDocument(t0, endSec));
            _surface.SetDataEnd(endSec, null);
            _railWord = words[words.Length - 1];
            UpdateRail();
        }

        /// <summary>Drop the capture, the markers and the badges.</summary>
        public void ClearAll()
        {
            _words = null;
            _segmentLength = 0;
            _segmentOffset = 0;
            _segmentStarts = null;
            _sampleRateHz = 0.0;
            _t0Seconds = 0.0;
            _timeMarkers.Clear();
            ApplyDocument(null);
            // SetAnnotations REFUSES null (it throws); the empty set is
            // how the engine spells "no annotations". Checked, not
            // assumed -- there is no compiler in this tree to catch it.
            _surface.SetAnnotations(NoAnnotations);
            _surface.ClearProtocolGuides();
            _surface.SetDataEnd(0.0, null);
            _surface.SetLoopMarks(0.0, 0);
            ClearLaneBadges();
        }

        /// <summary>The last sample's time, or 0 with no capture.</summary>
        public double LatestSeconds
        {
            get
            {
                if (_words == null || _sampleRateHz <= 0.0) return 0.0;
                return _t0Seconds + (_words.Length - 1) / _sampleRateHz;
            }
        }

        // ---------------- the two options the owner named ----------------

        /// <summary>Declare where the data ends: dashed boundary, NO-DATA
        /// zone, label, and the clamp that keeps a view inside them.</summary>
        public void SetDataEnd(double seconds, string label)
        {
            _surface.SetDataEnd(seconds, label);
        }

        /// <summary>The far edge of the no-data pad, past which no view
        /// may be panned. Zero when no end is declared.</summary>
        public double MaxViewSeconds { get { return _surface.MaxViewSeconds; } }

        /// <summary>Mark every loop boundary of a repeating design.</summary>
        public void SetLoopMarks(double loopSeconds, int count)
        {
            _surface.SetLoopMarks(loopSeconds, count);
        }

        /// <summary>How many loop marks the current view really draws,
        /// and at what stride. Native-only: the vendor could not answer
        /// this because it never knew how many of its annotations landed
        /// on the same column.</summary>
        public int LoopMarkCount { get { return _surface.LoopMarkCount; } }
        public int LoopMarkStride { get { return _surface.LoopMarkStride; } }

        // ---------------- lanes and the rail ----------------

        /// <summary>Name a lane. The name shows in the rail.</summary>
        public void SetLaneName(int lane, string name)
        {
            if (lane < 0 || lane >= LaneCount) return;
            _laneNames[lane] = string.IsNullOrEmpty(name)
                ? "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : name;
            UpdateRail();
        }

        /// <summary>Badge a lane (a decoder's verdict, usually).</summary>
        public void SetLaneBadge(int lane, string text)
        {
            if (lane < 0 || lane >= LaneCount) return;
            _laneBadges[lane] = text;
            UpdateRail();
        }

        /// <summary>Drop every badge.</summary>
        public void ClearLaneBadges()
        {
            for (int i = 0; i < LaneCount; i++) _laneBadges[i] = null;
            UpdateRail();
        }

        /// <summary>The live 0/1 levels shown in the rail: bit k is lane k.</summary>
        public void SetLaneRailLevels(uint word)
        {
            _railWord = word;
            UpdateRail();
        }

        /// <summary>Which lanes are drawn. A null or short map shows all.</summary>
        public void SetVisibleLanes(bool[] map)
        {
            // R678: this used to hand SetVisibleMask a LANE bitmap, but
            // the engine's mask indexes DOCUMENT SERIES, and the document
            // already holds only the shown lanes. Hiding D5 and D6 asked
            // the engine for series 5 and 6 of a two-series document, which
            // it correctly refused -- so the call did nothing at all and
            // said nothing about it. Changing which lanes are shown changes
            // the ROW SET, so the document is what has to be rebuilt.
            for (int i = 0; i < LaneCount; i++)
                _laneVisible[i] = map == null || i >= map.Length || map[i];
            RebuildRows();
        }

        /// <summary>When true a hidden lane yields its row rather than
        /// leaving a gap. Matches the vendor property it replaces.</summary>
        public bool CompactHiddenLanes
        {
            get { return _compactHiddenLanes; }
            set
            {
                if (_compactHiddenLanes == value) return;
                _compactHiddenLanes = value;
                RebuildRows();
            }
        }

        /// <summary>Re-slice because the ROW SET changed, then re-place the
        /// rail against the new rows.</summary>
        private void RebuildRows()
        {
            if (_words != null && _sampleRateHz > 0.0)
            {
                // The ROW SET changed, so the document must be rebuilt --
                // but over the WHOLE capture, and with the operator's
                // current view kept. Rebuilding over the visible window
                // was what turned "hide a lane" into "throw away the rest
                // of the record".
                double span = (_words.Length - 1) / _sampleRateHz;
                ApplyDocument(BuildDocument(_t0Seconds, _t0Seconds + span), true);
                RefreshProtocolGuides();
            }
            LayoutRail();
        }

        // ---------------- view ----------------

        /// <summary>The visible time window.</summary>
        public bool TryGetViewWindow(out double minSeconds, out double maxSeconds)
        {
            NativeViewport view = _surface.Viewport;
            minSeconds = view.XMin;
            maxSeconds = view.XMax;
            return view.XSpan > 0.0;
        }

        /// <summary>Set the visible time window.</summary>
        public void SetViewWindow(double minSeconds, double maxSeconds)
        {
            SetViewWindow(minSeconds, maxSeconds, true);
        }

        /// <summary>Set the visible window; `announceViewChange` is kept
        /// for signature parity with the vendor control.</summary>
        public void SetViewWindow(double minSeconds, double maxSeconds, bool announceViewChange)
        {
            ZoomToTimeRange(minSeconds, maxSeconds);
        }

        /// <summary>Zoom to a time range, clamped to the no-data pad so a
        /// request can never park the view past the end marker.</summary>
        public void ZoomToTimeRange(double startSeconds, double endSeconds)
        {
            if (double.IsNaN(startSeconds) || double.IsNaN(endSeconds)) return;
            if (endSeconds <= startSeconds) return;
            // The ENGINE owns the clamp now (NativeChartSurface.ZoomToTimeRange
            // applies NativeLaneMarks.ClampViewStart itself), so the adapter
            // must not apply it a second time -- two copies of one rule is
            // how they drift. What the adapter still needs the clamped value
            // for is the RE-SLICE below: it has to project the same window
            // the engine will end up showing.
            // R679: THE RE-SLICE THAT BROKE EVERY GESTURE IS GONE.
            //
            // This used to rebuild the document from only the samples
            // inside the requested window, with a comment claiming a zoom
            // that did not re-project would "show the old decimation
            // stretched". That justification was invented. The engine
            // rebuilds its geometry from the TRACE on every view change
            // (TryApplyView -> PublishView -> NativeDocumentProjection
            // .Build), so there is no stale decimation to fix.
            //
            // What the re-slice DID do was make the document equal to the
            // visible window -- and the engine clamps every gesture to the
            // document extent (_fit). So after one zoom:
            //
            //   * pan was clamped to the window it was already showing,
            //     which is why it crawled a few pixels and stopped;
            //   * zoom OUT could never recover data that was no longer in
            //     the document;
            //   * each zoom shrank the record further. That is what "the
            //     zoom affects the data" means, and it was literally true.
            //
            // The document is the WHOLE capture now, set once in
            // ShowCapture, and navigation is purely a view change.
            double span = endSeconds - startSeconds;
            _surface.ZoomToTimeRange(startSeconds, startSeconds + span);
        }

        // ---- IZoomableChart / IVerticalPanChart ----
        //
        // R677: THE COMPILER CAUGHT WHAT THE CENSUS COULD NOT, and the
        // lesson is worth more than the fix. My census counted the
        // members the window CALLS on the chart and found all 24. It
        // could not see that the window also ASSIGNS the chart to
        // ZoomToolbar.Target, whose type is IZoomableChart -- a
        // requirement expressed by an assignment, not by a call. A type
        // census answers "what is used on it"; it cannot answer "what is
        // it required to BE".
        //
        // IVerticalPanChart is the more dangerous half, because the
        // compiler would NOT have caught it. ZoomToolbar shows its
        // vertical-pan buttons only when "Target is IVerticalPanChart"
        // (ZoomToolbar.xaml.cs:146). Implementing only IZoomableChart
        // would have built cleanly and silently deleted two buttons
        // from the owner's toolbar -- exactly the kind of quiet
        // capability loss "every option it has must exist in ours"
        // exists to forbid.

        /// <summary>Zoom one step in around the viewport centre.</summary>
        public void ZoomIn()
        {
            _surface.ZoomIn();
        }

        /// <summary>Zoom one step out around the viewport centre.</summary>
        public void ZoomOut()
        {
            _surface.ZoomOut();
        }

        /// <summary>Fit all data again.</summary>
        public void ZoomExtents()
        {
            _surface.Fit();
        }

        /// <summary>Pan by a fraction of the window width (+ = right).</summary>
        public void PanX(double fractionOfWidth)
        {
            if (double.IsNaN(fractionOfWidth) || double.IsInfinity(fractionOfWidth)) return;
            NativeViewport view = _surface.Viewport;
            if (view.XSpan <= 0.0) return;
            double shift = fractionOfWidth * view.XSpan;
            ZoomToTimeRange(view.XMin + shift, view.XMax + shift);
        }

        /// <summary>Move the window to the start of the data, keeping
        /// the current zoom. Not the same as fitting: the vendor
        /// offered both and a user who has zoomed in wants to keep the
        /// zoom while walking to the beginning.</summary>
        public void JumpStart()
        {
            NativeViewport view = _surface.Viewport;
            NativeViewport data = _surface.DataExtent;
            if (view.XSpan <= 0.0) return;
            ZoomToTimeRange(data.XMin, data.XMin + view.XSpan);
        }

        /// <summary>Move the window to the end of the data, keeping the
        /// current zoom.</summary>
        public void JumpEnd()
        {
            NativeViewport view = _surface.Viewport;
            NativeViewport data = _surface.DataExtent;
            if (view.XSpan <= 0.0) return;
            ZoomToTimeRange(data.XMax - view.XSpan, data.XMax);
        }

        /// <summary>Pan the lane field vertically by a fraction of the
        /// window height (+ = up). This is what keeps the toolbar's
        /// vertical buttons on screen.</summary>
        public void PanY(double fractionOfHeight)
        {
            if (double.IsNaN(fractionOfHeight) || double.IsInfinity(fractionOfHeight)) return;
            NativeLaneWindow window = _surface.LaneWindow;
            double rows = fractionOfHeight * (window.Span > 0.0 ? window.Span : 1.0);
            _surface.PanLanes(rows);
        }

        /// <summary>The engine moved: re-place the rail, and re-translate
        /// the guide overlay for the interval now on screen.</summary>
        private void OnEngineViewChanged()
        {
            LayoutRail();
            RefreshProtocolGuides();
        }

        /// <summary>Title the time axis.</summary>
        public void SetTimeAxisTitle(string xTitle)
        {
            _surface.SetTimeValueAxisTitle(xTitle);
        }

        // ---------------- markers ----------------

        /// <summary>Raised when a marker is dragged: (slot, seconds).</summary>
        public event Action<int, double> TimeMarkerMoved;

        /// <summary>Place marker `slot` at `seconds`.</summary>
        public void AddTimeMarker(int slot, double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            _timeMarkers[slot] = seconds;
            PushMarkers();
        }

        /// <summary>Where marker `slot` is, or null.</summary>
        public double? TimeMarkerPosition(int slot)
        {
            double value;
            if (_timeMarkers.TryGetValue(slot, out value)) return value;
            return null;
        }

        /// <summary>Drop every marker.</summary>
        public void RemoveTimeMarkers()
        {
            _timeMarkers.Clear();
            PushMarkers();
        }

        // ---- dragging a marker ----
        //
        // R677: THE VENDOR'S MARKERS ARE DRAGGABLE AND SO ARE OURS.
        // DigitalLaneChart builds each one with IsEditable = true and
        // forwards DragDelta to TimeMarkerMoved, so dragging is not a
        // detail of the old control -- it is one of the options the
        // replacement owes the user. The native engine has no annotation
        // gesture of its own, so the adapter owns this one: it is a
        // pointer interaction over a surface, which is exactly the kind
        // of thing a WPF host should handle and a geometry engine should
        // not.
        //
        // Hit testing is in TIME, not pixels-against-a-stored-x, so the
        // grab stays correct at every zoom -- the same discipline that
        // fixed the drifting labels this round.

        /// <summary>How near the pointer must be to grab a marker.</summary>
        public const double MarkerGrabPx = 6.0;

        private int _draggingSlot = -1;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            double time;
            int slot = HitTestMarker(e.GetPosition(this).X, out time);
            if (slot < 0) return;
            _draggingSlot = slot;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingSlot < 0) return;
            double time;
            if (!TryTimeAt(e.GetPosition(this).X, out time)) return;
            RaiseTimeMarkerMoved(_draggingSlot, time);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_draggingSlot < 0) return;
            _draggingSlot = -1;
            ReleaseMouseCapture();
            e.Handled = true;
        }

        // F-43 (drag state): capture can vanish without a button-up (Alt-Tab,
        // another window, WPF capture theft). A stale slot would keep the
        // chart dragging that marker ghost-style on the next mouse move.
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_draggingSlot >= 0) _draggingSlot = -1;
        }

        /// <summary>Which marker is under this x, or -1. Public so the
        /// behaviour is testable without synthesising a mouse.</summary>
        public int HitTestMarker(double x, out double seconds)
        {
            seconds = 0.0;
            double time;
            if (!TryTimeAt(x, out time)) return -1;
            double plotWidth = ActualWidth - LaneRailWidth;
            NativeViewport view = _surface.Viewport;
            if (plotWidth <= 0.0 || view.XSpan <= 0.0) return -1;
            double tolerance = MarkerGrabPx * view.XSpan / plotWidth;
            int best = -1;
            double bestDelta = tolerance;
            foreach (KeyValuePair<int, double> entry in _timeMarkers)
            {
                double delta = Math.Abs(entry.Value - time);
                if (delta <= bestDelta)
                {
                    bestDelta = delta;
                    best = entry.Key;
                    seconds = entry.Value;
                }
            }
            return best;
        }

        /// <summary>The time under a control-relative x, or false when
        /// the pointer is over the rail or the view is degenerate.
        /// F-43 (insets): the plot inside the surface does not span the
        /// whole surface — it carries the engine's left inset (+ axis
        /// gutter extra) and right inset — so the mapping defers to the
        /// surface's own rectangle instead of assuming x maps edge to
        /// edge. HitTestMarker inherits the same fix.</summary>
        public bool TryTimeAt(double x, out double seconds)
        {
            seconds = 0.0;
            if (_surface == null) return false;
            double local = x - LaneRailWidth;
            NativeViewport view = _surface.Viewport;
            if (local < 0.0 || view.XSpan <= 0.0) return false;
            return _surface.TryTimeAt(local, out seconds);
        }

        /// <summary>Report a marker drag: move it and tell the host.</summary>
        protected void RaiseTimeMarkerMoved(int slot, double seconds)
        {
            _timeMarkers[slot] = seconds;
            PushMarkers();
            Action<int, double> handler = TimeMarkerMoved;
            if (handler != null) handler(slot, seconds);
        }

        private void PushMarkers()
        {
            if (_timeMarkers.Count == 0)
            {
                _surface.SetAnnotations(NoAnnotations);
                return;
            }
            var items = new List<NativeAnnotation>();
            foreach (KeyValuePair<int, double> entry in _timeMarkers)
            {
                if (items.Count >= NativeAnnotationSet.MaxAnnotations) break;
                items.Add(NativeAnnotation.Marker(entry.Value,
                    "T" + entry.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
            _surface.SetAnnotations(new NativeAnnotationSet(items.ToArray()));
        }

        // ---------------- protocol guides ----------------

        /// <summary>Show a compiled protocol plan's guides: the cycle and
        /// command bands, and the bit cells that say where the clock
        /// actually was.</summary>
        public void SetProtocolGuide(CompiledProtocolPlan plan, bool hasRefClockLane,
            bool showDashedGrid, bool showBitValues, bool showCycleBoundaries)
        {
            if (plan == null)
            {
                ClearProtocolGuide();
                return;
            }
            _pendingGuidePlan = plan;
            _pendingGuideFlags = (hasRefClockLane ? 1 : 0) | (showDashedGrid ? 2 : 0)
                | (showBitValues ? 4 : 0) | (showCycleBoundaries ? 8 : 0);
            RefreshProtocolGuides();
        }

        /// <summary>How many guides the last translation could not show,
        /// and why. Empty when the overlay is complete.</summary>
        public string GuideStatus { get { return _guideReport.Caption; } }

        /// <summary>What the last translation emitted. The encoder window
        /// reports this, so "no guides" can never again be a silence.</summary>
        public int GuideCount { get { return _guideReport.Emitted; } }

        /// <summary>Re-translate the parked plan for the window now shown.
        ///
        /// <para>The guide budget is 128 and it is spent on the VISIBLE
        /// interval, so this has to run again whenever the view moves --
        /// which is also what makes a 10 000-cell record legible: zoom in
        /// and the cells that were dropped come back.</para></summary>
        private void RefreshProtocolGuides()
        {
            // R678: STOP THE LOOP BEFORE IT STARTS.
            //
            // This runs from ViewportChanged, and it ends by calling
            // SetProtocolGuides / SetProtocolDetails / SetProtocolBitGrid --
            // every one of which raises ViewportChanged again. Without this
            // guard the first encoder plan drawn would recurse until the
            // stack ran out, which is not a subtle failure but is exactly
            // the kind a sandbox with no compiler never gets to see.
            if (_inGuideRefresh) return;
            _inGuideRefresh = true;
            try { RefreshProtocolGuidesCore(); }
            finally { _inGuideRefresh = false; }
        }

        private void RefreshProtocolGuidesCore()
        {
            _guideReport = new NativeEncoderGuideReport();
            if (_pendingGuidePlan == null || _words == null)
            {
                _surface.ClearProtocolGuides();
                return;
            }
            NativeViewport view = _surface.Viewport;
            if (!(view.XSpan > 0.0))
            {
                _surface.ClearProtocolGuides();
                return;
            }

            bool hasRefClk = (_pendingGuideFlags & 1) != 0;
            bool showGrid = (_pendingGuideFlags & 2) != 0;
            bool showBits = (_pendingGuideFlags & 4) != 0;
            bool showCycles = (_pendingGuideFlags & 8) != 0;

            // The engine indexes a guide by DOCUMENT ROW, and the document
            // holds only the lanes on screen. Role r of the plan was drawn
            // onto a physical lane by the window; this turns that physical
            // lane back into the row the engine knows it by, and yields -1
            // for a lane that is not currently a row at all.
            int refRow = hasRefClk ? RowForLane(0) : -1;
            var roleRow = new int[LaneCount];
            for (int role = 0; role < LaneCount; role++) roleRow[role] = -1;
            int firstData = hasRefClk ? 1 : 0;
            for (int role = 0; role + firstData < LaneCount; role++)
                roleRow[role] = RowForLane(role + firstData);

            NativeProtocolGuide[] guides = NativeEncoderGuides.FromPlan(
                _pendingGuidePlan, roleRow, refRow, view.XMin, view.XMax,
                Math.Max(1.0, ActualWidth - LaneRailWidth),
                showGrid, showBits, showCycles, out _guideReport);

            if (guides.Length == 0)
            {
                _surface.ClearProtocolGuides();
                return;
            }
            NativeChartDocument document = _document;
            if (document == null)
            {
                _surface.ClearProtocolGuides();
                return;
            }
            // The engine requires the guides to be built against the exact
            // document instance it is holding, and refuses a lane that is
            // not in it. Both are real invariants, so a translation that
            // raced a re-slice is dropped rather than forced through.
            try
            {
                _surface.SetProtocolGuides(new NativeProtocolGuides(document, guides));
            }
            catch (ArgumentException)
            {
                _surface.ClearProtocolGuides();
                return;
            }
            _surface.SetProtocolDetails(
                NativeEncoderGuides.DetailsFor(showGrid, showBits, showCycles));
            _surface.SetProtocolBitGrid(showGrid);
            _surface.SetProtocolBitBadges(showBits);
        }

        /// <summary>The engine row a physical lane is drawn in, or -1.</summary>
        private int RowForLane(int lane)
        {
            for (int row = 0; row < _rowToLane.Length; row++)
                if (_rowToLane[row] == lane) return row;
            return -1;
        }

        /// <summary>Drop the guides.</summary>
        public void ClearProtocolGuide()
        {
            _pendingGuidePlan = null;
            _pendingGuideFlags = 0;
            _surface.ClearProtocolGuides();
        }

        // ---------------- internals ----------------

        /// <summary>Slice the capture for the lanes that are on, over the
        /// window being asked for, and hand the engine the document that
        /// comes back.
        ///
        /// <para>The opt-in native slice retains both sides of every visible
        /// lane transition and capture seam, plus viewport endpoints. It
        /// only removes redundant interior constant-level samples; when
        /// the essential point count exceeds the trace cap it refuses
        /// instead of silently thinning pulses or seams.</para></summary>
        private NativeChartDocument BuildDocument(double minSec, double maxSec)
        {
            // R678: CompactHiddenLanes decides whether a hidden lane GIVES
            // UP ITS ROW or merely stops drawing. It was an auto-property
            // that nothing read -- both windows set it to true and the
            // chart compacted regardless, so it happened to look right and
            // meant nothing. The two behaviours are now actually different.
            uint mask = 0;
            for (int lane = 0; lane < LaneCount; lane++)
                if (CompactHiddenLanes ? _laneVisible[lane] : true) mask |= 1u << lane;
            if (mask == 0) mask = 1u;   // the slice refuses an empty bank

            var map = new int[LaneCount];
            int rows = 0;
            for (int lane = 0; lane < LaneCount; lane++)
                if ((mask & (1u << lane)) != 0) map[rows++] = lane;
            var trimmed = new int[rows];
            Array.Copy(map, trimmed, rows);
            _rowToLane = trimmed;

            NativeDigitalSnapshot snapshot = NativeLogicSlice.FromVisibleWordsEdgePreserving(_words,
                _sampleRateHz, LaneCount, mask, _segmentLength, _segmentOffset,
                _segmentStarts, minSec, maxSec, _t0Seconds);
            return snapshot.Document;
        }

        /// <summary>Mute the rows whose lane the operator has hidden. Only
        /// reachable in non-compact mode: when lanes are compacted a hidden
        /// lane has no row to mute.</summary>
        /// <summary>Install a document and remember it.
        ///
        /// <para>The engine validates that a guide set was built against
        /// the EXACT document instance it is holding, which is a real
        /// invariant and not a formality -- guides carry row indices, and
        /// rows mean nothing without the document that defines them. The
        /// adapter builds the document, so the adapter is what should hold
        /// the reference; asking the engine to hand it back would be a
        /// second copy of the same fact.</para></summary>
        private void ApplyDocument(NativeChartDocument document)
        {
            ApplyDocument(document, false);
        }

        private void ApplyDocument(NativeChartDocument document, bool preserveView)
        {
            _document = document;
            if (document == null)
            {
                _surface.Clear();
                _rowToLane = new int[0];
            }
            else if (preserveView)
            {
                _surface.SetDocument(document, true);
            }
            else
            {
                _surface.SetDocument(document);
            }
            ApplyLaneMuting();
            LayoutRail();
        }

        private void ApplyLaneMuting()
        {
            int mute = 0;
            for (int row = 0; row < _rowToLane.Length; row++)
                if (!_laneVisible[_rowToLane[row]]) mute |= 1 << row;
            _surface.SetLaneMuteMask(mute);
        }

        // ==================================================================
        // R678: THE NAME RAIL IS PLACED FROM THE ENGINE, NOT FROM A GRID.
        //
        // It used to be a Grid of sixteen equal star rows over the whole
        // control. That is wrong three ways at once, and all three were
        // visible at the same time:
        //
        //   * the plot does not start at y = 0. The engine insets it by
        //     10 px and keeps 32 px at the bottom for the time axis, so
        //     every name sat high, and progressively higher down the stack.
        //   * sixteen rows is not the row count. The document carries only
        //     the lanes that are shown, so with eight lanes visible the
        //     traces were twice as tall as the rail entries -- sixteen
        //     cramped names beside eight fat signals. That is the "all
        //     bunched together" part.
        //   * the lane window can be panned and zoomed, and a fixed grid
        //     cannot follow it at all.
        //
        // Now each entry is positioned at the band the ENGINE reports for
        // that row, through the same NativeLaneMarks.TryRowBand the
        // renderer uses to draw the trace. A name cannot drift from its
        // signal because there is only one formula, not two that were
        // written to agree.
        // ==================================================================

        private void BuildRail()
        {
            _railCanvas.Children.Clear();
            for (int i = 0; i < LaneCount; i++)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition
                { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var name = new TextBlock
                {
                    FontSize = 10,
                    Margin = new Thickness(6, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDC))
                };
                Grid.SetColumn(name, 0); Grid.SetRow(name, 0);
                row.Children.Add(name);
                _railNames[i] = name;

                var level = new TextBlock
                {
                    FontSize = 10,
                    Margin = new Thickness(2, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xE3, 0xA0))
                };
                Grid.SetColumn(level, 1); Grid.SetRow(level, 0);
                row.Children.Add(level);
                _railLevels[i] = level;

                var badge = new TextBlock
                {
                    FontSize = 9,
                    Margin = new Thickness(6, 0, 2, 1),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xC4, 0xF5))
                };
                Grid.SetColumn(badge, 0); Grid.SetRow(badge, 1);
                row.Children.Add(badge);
                _railBadges[i] = badge;

                var holder = new Border
                {
                    Width = LaneRailWidth,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x3A, 0x3A, 0x42)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Visibility = Visibility.Collapsed,
                    Child = row
                };
                _railRows[i] = holder;
                _railCanvas.Children.Add(holder);
            }
            UpdateRail();
        }

        /// <summary>Put every rail entry opposite the row the engine draws
        /// that lane in. A lane with no row -- hidden and compacted away,
        /// or panned off the top -- gets NO entry, because an entry with
        /// nowhere to point is the drift this replaced.</summary>
        private void LayoutRail()
        {
            for (int i = 0; i < LaneCount; i++)
                if (_railRows[i] != null) _railRows[i].Visibility = Visibility.Collapsed;

            int rows = _surface.LaneRowCount;
            for (int row = 0; row < rows; row++)
            {
                // Row order and document order are the same only while
                // nothing masks a series out. Asking the engine which
                // series it drew in this row costs one call and removes an
                // assumption the rail was silently relying on -- the same
                // class of assumption that made it misaligned to begin with.
                int series = _surface.LaneRowSeriesIndex(row);
                if (series < 0 || series >= _rowToLane.Length) continue;
                int lane = _rowToLane[series];
                if (lane < 0 || lane >= LaneCount || _railRows[lane] == null) continue;
                double top, height;
                if (!_surface.TryLaneRowBand(row, out top, out height)) continue;
                Border holder = _railRows[lane];
                holder.Height = Math.Max(1.0, height);
                Canvas.SetLeft(holder, 0.0);
                Canvas.SetTop(holder, top);
                holder.Visibility = Visibility.Visible;
            }
            UpdateRail();
        }

        private void UpdateRail()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                if (_railNames[i] == null) continue;
                _railNames[i].Text = _laneNames[i];
                _railBadges[i].Text = _laneBadges[i] == null ? string.Empty : _laneBadges[i];
                _railLevels[i].Text = ((_railWord >> i) & 1u) != 0u ? "1" : "0";
                // A muted lane keeps its slot and is dimmed, exactly as the
                // vendor dims a hidden lane it has not compacted away.
                _railRows[i].Opacity = _laneVisible[i] ? 1.0 : 0.35;
            }
        }
    }
}
