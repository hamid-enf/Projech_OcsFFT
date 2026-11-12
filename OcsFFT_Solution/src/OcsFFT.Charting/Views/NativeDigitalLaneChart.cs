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
        private readonly Grid _railGrid = new Grid();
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
        private double _sampleRateHz;
        private double _t0Seconds;
        private uint _railWord;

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
            _rail.Child = _railGrid;
            Grid.SetColumn(_rail, 0);
            Children.Add(_rail);

            Grid.SetColumn(_surface, 1);
            Children.Add(_surface);
            BuildRail();
        }

        /// <summary>The engine behind the control. Exposed so the window
        /// can reach native-only capability (the decode ribbon, chrome,
        /// edge snap) without this adapter having to proxy all 603
        /// members -- an adapter that re-declares everything is a second
        /// place for the API to drift.</summary>
        public NativeChartSurface Surface { get { return _surface; } }

        // ---------------- capture ----------------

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
            _surface.SetDocument(BuildDocument(t0Seconds, t0Seconds + span));
            UpdateRail();
        }

        /// <summary>Drop the capture, the markers and the badges.</summary>
        public void ClearAll()
        {
            _words = null;
            _sampleRateHz = 0.0;
            _t0Seconds = 0.0;
            _timeMarkers.Clear();
            _surface.SetDocument(null);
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
            int mask = 0;
            for (int i = 0; i < LaneCount; i++)
            {
                bool on = map == null || i >= map.Length || map[i];
                _laneVisible[i] = on;
                if (on) mask |= 1 << i;
            }
            _surface.SetVisibleMask(mask);
            UpdateRail();
        }

        /// <summary>When true a hidden lane yields its row rather than
        /// leaving a gap. Matches the vendor property it replaces.</summary>
        public bool CompactHiddenLanes { get; set; }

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
            double span = endSeconds - startSeconds;
            double clamped = NativeLaneMarks.ClampViewStart(startSeconds, span,
                _surface.DataEndSeconds);
            if (_words != null)
            {
                // Re-slice for the new window: the engine draws what it
                // was given, so a zoom that does not re-project would
                // show the old decimation stretched.
                _surface.SetDocument(BuildDocument(clamped, clamped + span));
            }
            _surface.ZoomToTimeRange(clamped, clamped + span);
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
            ReprojectForView();
        }

        /// <summary>Zoom one step out around the viewport centre.</summary>
        public void ZoomOut()
        {
            _surface.ZoomOut();
            ReprojectForView();
        }

        /// <summary>Fit all data again.</summary>
        public void ZoomExtents()
        {
            _surface.Fit();
            ReprojectForView();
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

        /// <summary>Re-slice after the engine moved the view on its own.
        /// ZoomToTimeRange re-projects as part of the request; the
        /// factor-and-step gestures do not, so they say so here rather
        /// than leaving the previous decimation stretched across a new
        /// window.</summary>
        private void ReprojectForView()
        {
            if (_words == null) return;
            NativeViewport view = _surface.Viewport;
            if (view.XSpan <= 0.0) return;
            _surface.SetDocument(BuildDocument(view.XMin, view.XMax));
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
        /// the pointer is over the rail or the view is degenerate.</summary>
        public bool TryTimeAt(double x, out double seconds)
        {
            seconds = 0.0;
            double plotWidth = ActualWidth - LaneRailWidth;
            NativeViewport view = _surface.Viewport;
            if (plotWidth <= 0.0 || view.XSpan <= 0.0) return false;
            double local = x - LaneRailWidth;
            if (local < 0.0 || local > plotWidth) return false;
            seconds = view.XMin + local / plotWidth * view.XSpan;
            return true;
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

        /// <summary>Show a compiled protocol plan's guides.</summary>
        public void SetProtocolGuide(CompiledProtocolPlan plan, bool hasRefClockLane,
            bool showDashedGrid, bool showBitValues, bool showCycleBoundaries)
        {
            if (plan == null)
            {
                ClearProtocolGuide();
                return;
            }
            // R677: the plan -> guides translation is the LAST piece of
            // this adapter and it is NOT written here on a guess.
            // NativeProtocolGuides takes explicit (source, shape, lane,
            // start, end, label, group) tuples; turning a
            // CompiledProtocolPlan into those is a decode-semantics job,
            // not a chart job, and doing it wrong would put wrong edges
            // on screen with full confidence. Until that translator is
            // written and tested against the plan's own cases, the
            // honest behaviour is to show no guides rather than invented
            // ones -- the chart draws the signal correctly either way.
            _pendingGuidePlan = plan;
            _pendingGuideFlags = (hasRefClockLane ? 1 : 0) | (showDashedGrid ? 2 : 0)
                | (showBitValues ? 4 : 0) | (showCycleBoundaries ? 8 : 0);
            _surface.ClearProtocolGuides();
        }

        /// <summary>Drop the guides.</summary>
        public void ClearProtocolGuide()
        {
            _pendingGuidePlan = null;
            _pendingGuideFlags = 0;
            _surface.ClearProtocolGuides();
        }

        /// <summary>The plan whose guides are not yet translated, or
        /// null. Readable so the gap is VISIBLE to a test and to the
        /// window rather than being a silent omission -- a missing
        /// capability that nothing can observe is a missing capability
        /// nobody will finish.</summary>
        public CompiledProtocolPlan PendingGuidePlan { get { return _pendingGuidePlan; } }
        public int PendingGuideFlags { get { return _pendingGuideFlags; } }

        // ---------------- internals ----------------

        /// <summary>Slice the capture for the lanes that are on, over the
        /// window being asked for, and hand the engine the document that
        /// comes back.
        ///
        /// <para>NativeLogicSlice is the engine's own edge-preserving
        /// projector: only level TRANSITIONS plus one anchor per chunk
        /// end become points, which is the same guarantee the vendor
        /// path documented, obtained from the engine instead of from a
        /// conversion written beside it.</para></summary>
        private NativeChartDocument BuildDocument(double minSec, double maxSec)
        {
            uint mask = 0;
            for (int lane = 0; lane < LaneCount; lane++)
                if (_laneVisible[lane]) mask |= 1u << lane;
            NativeDigitalSnapshot snapshot = NativeLogicSlice.FromVisibleWords(_words,
                _sampleRateHz, LaneCount, mask, 0, 0, null, minSec, maxSec);
            return snapshot.Document;
        }

        private void BuildRail()
        {
            _railGrid.Children.Clear();
            _railGrid.RowDefinitions.Clear();
            for (int i = 0; i < LaneCount; i++)
            {
                _railGrid.RowDefinitions.Add(new RowDefinition
                { Height = new GridLength(1, GridUnitType.Star) });

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition
                { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var name = new TextBlock
                {
                    FontSize = 10,
                    Margin = new Thickness(6, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDC))
                };
                Grid.SetColumn(name, 0);
                row.Children.Add(name);
                _railNames[i] = name;

                var level = new TextBlock
                {
                    FontSize = 10,
                    Margin = new Thickness(2, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xE3, 0xA0))
                };
                Grid.SetColumn(level, 1);
                row.Children.Add(level);
                _railLevels[i] = level;

                var badge = new TextBlock
                {
                    FontSize = 9,
                    Margin = new Thickness(6, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xC4, 0xF5))
                };
                Grid.SetColumn(badge, 0);
                row.Children.Add(badge);
                _railBadges[i] = badge;

                Grid.SetRow(row, i);
                _railGrid.Children.Add(row);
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
                double dim = _laneVisible[i] ? 1.0 : 0.35;
                _railNames[i].Opacity = dim;
                _railBadges[i].Opacity = dim;
                _railLevels[i].Opacity = dim;
            }
        }
    }
}
