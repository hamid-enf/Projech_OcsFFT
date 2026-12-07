// Logic Analyzer's primary renderer. No SciChart surface, series, axis or annotation.
// Geometry is projected by Charting.Native from retained source words; a dense
// interval is explicitly counted density, never a fabricated step waveform.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>One decoded value deliberately hidden on its source lane.
    /// Drawing suppression never alters the acquired or saved raw words.</summary>
    public sealed class DecodedSkipRegion
    {
        public readonly int Lane;
        public readonly double StartSeconds, EndSeconds;
        public DecodedSkipRegion(int lane, double start, double end)
        { Lane = lane; StartSeconds = start; EndSeconds = end; }
    }

    public sealed partial class NativeLogicAnalyzerChart : FrameworkElement, IZoomableChart, IVerticalPanChart
    {
        public const int LaneCount = 16;
        private const int MaxBoxes = 240;
        // At wider views a label per sample is misleading (density is not a
        // sequence of known individual levels) and expensive to repaint.
        private const int MaxLevelLabelSamples = 256;
        private const int MaxHoverRunWalk = 65536;
        private const int MaxAverageCycles = 64;
        private static readonly Brush Back = BrushOf(17, 22, 30);
        private static readonly Brush Rail = BrushOf(28, 30, 38);
        private static readonly Brush RailAlternate = BrushOf(33, 39, 50);
        private static readonly Brush Text = BrushOf(213, 219, 225);
        private static readonly Brush Dim = BrushOf(138, 153, 171);
        // Pin identity is colour, not a generic cyan trace repeated on every row.
        // Use the SAME lane colour for source-exact steps and dense cells.
        private static readonly Color[] LaneColors = {
            Color.FromRgb(72, 216, 229), Color.FromRgb(247, 185, 80),
            Color.FromRgb(169, 145, 250), Color.FromRgb(104, 215, 151),
            Color.FromRgb(249, 132, 172), Color.FromRgb(97, 174, 244),
            Color.FromRgb(225, 217, 102), Color.FromRgb(238, 144, 102),
            Color.FromRgb(111, 218, 196), Color.FromRgb(218, 156, 228),
            Color.FromRgb(156, 197, 94), Color.FromRgb(246, 149, 142),
            Color.FromRgb(119, 191, 235), Color.FromRgb(201, 178, 117),
            Color.FromRgb(162, 199, 244), Color.FromRgb(245, 182, 205) };
        private static readonly Brush[] LaneBrushes = MakeLaneBrushes();
        private static readonly Pen[] LanePens = MakeLanePens();
        private static readonly Brush[] LaneHigh = MakeLaneShades(105);
        private static readonly Brush[] LaneLow = MakeLaneShades(42);
        // F-32: a bucket with a seam and no observed edge must be painted
        // as UNKNOWN, never as a solid FirstLevel (that was inventing a
        // level across a discontinuity). Mirrors NativeLogicDensityWindow.SeamUnknown.
        private static readonly Brush SeamUnknown = BrushOf(108, 87, 63);
        private static readonly Brush Error = BrushOf(224, 83, 79);
        private static readonly Brush Grid = BrushOf(52, 63, 80);
        private static readonly Brush MarkerA = BrushOf(249, 184, 62);
        private static readonly Brush MarkerB = BrushOf(89, 207, 232);
        private static readonly Brush Glass = BrushOf(36, 116, 194, 243);
        private static readonly Brush GateTint = BrushOf(40, 50, 174, 245);
        private static readonly Pen GatePen = PenOf(BrushOf(50, 174, 245), 1.5);
        private static readonly Brush HoverPanel = BrushOf(26, 34, 46);
        private static readonly Pen GridPen = PenOf(Grid, 1);
        private static readonly Pen SeamPen = PenOf(MarkerA, 1);
        private static readonly Pen ErrorPen = PenOf(Error, 1);
        private static readonly Pen MarkerAPen = PenOf(MarkerA, 1.5);
        private static readonly Pen MarkerBPen = PenOf(MarkerB, 1.5);
        private static readonly Pen ArrowAPen = PenOf(MarkerA, 1.3);
        private static readonly Pen ArrowBPen = PenOf(MarkerB, 1.3);
        private static readonly Typeface Font = new Typeface("Segoe UI");
        private readonly FormattedText[] _cachedZeroTexts = new FormattedText[LaneCount];
        private readonly FormattedText[] _cachedOneTexts = new FormattedText[LaneCount];
        private double _cachedTextDpi;
        private double _renderDpi;
        private DrawingGroup _sceneCache;
        private bool _sceneDirty = true;
        private double _sceneCacheW, _sceneCacheH;
        private NativeLogicDensity _collapsedDensitySrc, _collapsedDensityCached;
        private int _collapsedDensityWidth;
        private FormattedText _cachedT0Label, _cachedT1Label;
        private readonly bool[] _visible = new bool[LaneCount];
        private readonly string[] _names = new string[LaneCount];
        private readonly string[] _badges = new string[LaneCount];
        private readonly string[] _ports = new string[LaneCount];
        private readonly string[] _portTips = new string[LaneCount];
        private readonly Brush[] _portBrushes = new Brush[LaneCount];
        private readonly List<DecoderGuideOptions> _options = new List<DecoderGuideOptions>();
        private readonly List<MeasureSpan> _regions = new List<MeasureSpan>();
        private readonly double?[] _markers = new double?[2];
        private uint[] _words;
        private double _rate, _t0, _from, _to, _liveFrom, _liveTo, _liveAvailableSpan;
        private int _segmentLength, _segmentOffset;
        private int[] _seams;
        private uint _laneMask;
        private double _railWidth = 96;
        private bool _hasView, _livePending, _gridOn = true, _valuesOn = true, _wordsOn = true;
        private bool _compact = true;
        private IList<LaneBand> _bands;
        private NativeDigitalSnapshot _exact;
        private NativeLogicDensity _density;
        private bool _projectionDirty = true, _statusQueued, _projecting;
        // Live presenter must not replace the source while a long projection
        // is in flight: that would invalidate every 33 ms frame before it
        // can publish, leaving the chart blank indefinitely.
        public bool IsLongProjectionInFlight { get { return _projecting; } }
        private int _generation;
        private int _first, _after;
        private double _projectWidth;
        private string _projectionError;
        private int _dragKind, _dragIndex = -1; // 1 marker, 2 region move, 3/4 region edge, 5 pan, 6 zoom
        private double _pressX, _pressY, _pressTime, _originalStart, _originalEnd, _originalFrom, _originalTo;
        private int _laneScroll, _snapLane;
        private int _hoverLane = -1;
        private double _hoverX, _hoverY;
        private string _hoverReadout;
        private bool _hoverPairComplete;
        private sealed class LevelRun
        {
            public int Start, End, NextEnd, SegmentStart, SegmentEnd, Level;
            public bool StartIsEdge, EndIsEdge, NextEndIsEdge;
        }
        /// <summary>Marker drags snap only to observed edges on this selected lane.</summary>
        public int SelectedSnapLane
        { get { return _snapLane; } set { if (value >= 0 && value < LaneCount) _snapLane = value; } }
        private string _triggerLabel;
        private double? _trigger;
        private double? _decodedGateStart, _decodedGateEnd;
        private string _decodedGateLabel;
        private uint _decodedGateLanes;
        private readonly List<DecodedSkipRegion> _decodedSkips = new List<DecodedSkipRegion>();
        private sealed class MeasureSpan { public double A, B; }

        public NativeLogicAnalyzerChart()
        {
            for (int i = 0; i < LaneCount; i++) { _visible[i] = true; _names[i] = "D" + i.ToString(CultureInfo.InvariantCulture); }
            Focusable = true; ClipToBounds = true; SnapsToDevicePixels = true;
            MinHeight = 140;
            Cursor = Cursors.Cross;
            ToolTip = "Wheel: zoom at pointer · right-drag in ANY direction: zoom (up/left in, down/right out) · left-drag: pan · double-click: fit";
            SizeChanged += delegate { InvalidateProjection(); };
        }
        private static Brush BrushOf(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
        private static Brush BrushOf(byte a, byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b)); brush.Freeze(); return brush; }
        private static Pen PenOf(Brush brush, double width)
        { var pen = new Pen(brush, width); pen.Freeze(); return pen; }
        private static Brush[] MakeLaneBrushes()
        { var brushes = new Brush[LaneCount];
          for (int i=0; i<brushes.Length; i++) { var brush = new SolidColorBrush(LaneColors[i]); brush.Freeze(); brushes[i]=brush; }
          return brushes; }
        private static Pen[] MakeLanePens()
        { var pens = new Pen[LaneCount];
          for (int i=0; i<pens.Length; i++) pens[i]=PenOf(LaneBrushes[i], 1.6);
          return pens; }
        private static Brush[] MakeLaneShades(byte opacity)
        { var brushes = new Brush[LaneCount];
          for (int i=0; i<brushes.Length; i++) { Color c=LaneColors[i];
            var brush=new SolidColorBrush(Color.FromArgb(opacity,c.R,c.G,c.B)); brush.Freeze(); brushes[i]=brush; }
          return brushes; }
        private static bool Finite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
        private Rect Plot { get { return new Rect(_railWidth + 9, 28,
            Math.Max(0, ActualWidth - _railWidth - 23), Math.Max(0, ActualHeight - 66)); } }
        private double X(double t) { Rect r = Plot; return r.Left + (t - _from) / (_to - _from) * r.Width; }
        private double T(double x) { Rect r = Plot; return _from + (x - r.Left) / r.Width * (_to - _from); }
        private double Last { get { return _t0 + (_words == null || _rate <= 0 ? 0 : (_words.Length - 1) / _rate); } }
        private void InvalidateScene()
        {
            _sceneDirty = true;
            _collapsedDensityCached = null;
            InvalidateVisual();
        }
        private void InvalidateHoverOnly()
        {
            InvalidateVisual();
        }
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _renderDpi = newDpi.PixelsPerDip;
            _frozenTextDpi = newDpi.PixelsPerDip;
            InvalidateScene();
        }
        private void InvalidateProjection()
        { _generation++; _projectionDirty = true; _exact = null; _density = null;
          _frozenView = null; _frozenGapTimes = null;
          _collapsedDensityCached = null; InvalidateScene(); }
        private int[] Rows()
        {
            var result = new List<int>();
            for (int i = 0; i < LaneCount; i++) if (_visible[i] || !_compact) result.Add(i);
            return result.ToArray();
        }
        private uint Mask()
        {
            uint mask = 0;
            for (int i = 0; i < LaneCount; i++) if (_visible[i]) mask |= 1u << i;
            return mask;
        }
        public bool CompactHiddenLanes { get { return _compact; } set { _compact = value; _laneScroll = 0; InvalidateProjection(); } }
        public void SetLaneRailWidth(double width) { if (Finite(width) && width >= 96 && width <= 300) { _railWidth = width; InvalidateProjection(); } }
        public void SetLaneName(int lane, string name) { if (lane >= 0 && lane < LaneCount) { _names[lane] = string.IsNullOrWhiteSpace(name) ? "D" + lane : name; InvalidateScene(); } }
        public string LaneDisplayName(int lane) { return lane < 0 || lane >= LaneCount ? "D" + lane : _names[lane]; }
        public string LaneNameOf(int lane) { return lane < 0 || lane >= LaneCount || _names[lane] == "D" + lane ? null : _names[lane]; }
        public void SetLanePortGroup(int lane, string group, string badge, Color color, string tip)
        { if (lane >= 0 && lane < LaneCount) { _ports[lane] = badge; _portTips[lane] = tip;
            var brush = new SolidColorBrush(color); brush.Freeze(); _portBrushes[lane] = brush;
            InvalidateScene(); } }
        public void SetLaneBadge(int lane, string badge) { if (lane >= 0 && lane < LaneCount) { _badges[lane] = badge; InvalidateScene(); } }
        public void ClearLaneBadges() { Array.Clear(_badges, 0, _badges.Length); InvalidateScene(); }
        public void SetVisibleLanes(bool[] map)
        {
            bool changed = false;
            for (int i = 0; i < LaneCount; i++)
            {
                bool on = map == null || i >= map.Length || map[i];
                if (_visible[i] != on) { _visible[i] = on; changed = true; }
            }
            if (changed) { _laneScroll = 0; InvalidateProjection(); }
        }
        public void SetTimeAxisTitle(string title) { InvalidateScene(); }
        public void SetCaptureSegments(int length, int offset) { SetCaptureSegments(length, offset, null); }
        public void SetCaptureSegments(int length, int offset, int[] starts)
        { _segmentLength = Math.Max(0, length); _segmentOffset = offset;
          _seams = starts == null ? null : (int[])starts.Clone();
          if (_seams != null) Array.Sort(_seams);
          InvalidateProjection(); }
        // The shown tail is only a viewport over the retained Live ring.
        // Do not clamp zoom-out to the 32k words copied for the last frame:
        // the next Live tick can fetch an appropriately wider tail.
        public void SetLiveAvailableSpan(double seconds)
        { _liveAvailableSpan = Finite(seconds) && seconds > 0 ? seconds : 0; }
        public void PrepareLiveViewport(double from, double to)
        { if (Finite(from) && Finite(to) && to > from) { _livePending = true; _liveFrom = from; _liveTo = to; } }
        public void ShowCapture(uint[] words, double rate) { ShowCapture(words, rate, 0); }
        public void ShowCapture(uint[] words, double rate, double t0)
        {
            if (words == null || words.Length < 2 || !Finite(rate) || rate <= 0 || !Finite(t0))
            { ClearAll(); return; }
            bool replace = _words == null;
            _words = words; _rate = rate; _t0 = t0;
            if (_livePending) { _livePending = false; SetViewWindow(_liveFrom, _liveTo, false); }
            else if (replace || !_hasView) SetViewWindow(t0, Last, false);
            else SetViewWindow(_from, _to, false);
            InvalidateProjection();
            if (_hoverLane >= 0)
            {
                double sourceAt = (T(_hoverX) - _t0) * _rate;
                if (Finite(sourceAt) && sourceAt >= 0 && sourceAt <= _words.Length - 1)
                {
                    int hoverSample = (int)Math.Floor(sourceAt);
                    if (IsIgnoredAt(_hoverLane, _t0 + hoverSample / _rate))
                    {
                        _hoverReadout = "Ignored decoded value on D" + _hoverLane
                            + "\nRaw interval withheld from this chart view; original acquisition retained.";
                        _hoverPairComplete = false;
                        ToolTip = null;
                    }
                    else UpdateHoverReadout(_hoverLane, hoverSample);
                }
                else ClearHover();
            }
        }
        public void ClearAll()
        {
            _words = null; _rate = 0; _hasView = false; _livePending = false; _liveAvailableSpan = 0;
            _hoverLane = -1; _hoverReadout = null; _hoverPairComplete = false;
            _seams = null; _segmentLength = 0; _segmentOffset = 0;
            _exact = null; _density = null; _trigger = null;
            _decodedGateStart = _decodedGateEnd = null; _decodedGateLabel = null; _decodedGateLanes = 0;
            _decodedSkips.Clear();
            RemoveTimeMarkers(); ClearMeasureRegions(); ClearDecoderBands(); ClearLaneBadges();
            InvalidateProjection();
        }
        public bool TryGetViewWindow(out double from, out double to)
        { from = _from; to = _to; return _hasView && to > from; }
        public void SetViewWindow(double from, double to) { SetViewWindow(from, to, true); }
        public void SetViewWindow(double from, double to, bool announce)
        {
            if (!Finite(from) || !Finite(to) || to <= from) return;
            if (_words != null)
            {
                double extent = Math.Max(1.0 / _rate, Math.Max(Last - _t0, _liveAvailableSpan));
                // The live ring may contain earlier samples than this frame's
                // short tail. Give zoom-out the retained extent, not only
                // the last drawn slice; the next tick fetches that slice.
                double left = Math.Min(_t0, Last - extent);
                double margin = extent * .25;
                double span = Math.Min(extent + 2 * margin, Math.Max(1.0 / _rate, to - from));
                from = Math.Max(left - margin, Math.Min(from, Last + margin - span));
                to = from + span;
            }
            if (_hasView && Math.Abs(_from - from) < 1e-14 && Math.Abs(_to - to) < 1e-14) return;
            _from = from; _to = to; _hasView = true;
            InvalidateProjection();
            if (announce) RaiseView(true);
        }
        private void RaiseView(bool pan)
        { LastUserViewChangeWasPan = pan; EventHandler handler = UserViewChanged; if (handler != null) handler(this, EventArgs.Empty); }
        public bool LastUserViewChangeWasPan { get; private set; }
        public event EventHandler UserViewChanged;
        public void ZoomIn() { Zoom(0.8); }
        public void ZoomOut() { Zoom(1.25); }
        private void Zoom(double factor)
        { if (!_hasView) return; double c = (_from + _to) / 2, s = (_to - _from) * factor;
          SetViewWindow(c - s / 2, c + s / 2, false); RaiseView(false); }
        public void ZoomExtents() { if (_words == null) return; SetViewWindow(_t0, Last, false); RaiseView(false); }
        public void PanX(double fraction) { if (_hasView && Finite(fraction)) { double d = (_to - _from) * fraction; SetViewWindow(_from + d, _to + d, false); RaiseView(true); } }
        public void JumpStart() { if (_hasView) { SetViewWindow(_t0, _t0 + (_to - _from), false); RaiseView(true); } }
        public void JumpEnd() { if (_hasView && _words != null) { SetViewWindow(Last - (_to - _from), Last, false); RaiseView(true); } }
        public void PanY(double fraction)
        { int count = Rows().Length; if (count <= 3) return;
          _laneScroll = Math.Max(0, Math.Min(count - 3, _laneScroll + (fraction > 0 ? -1 : 1))); InvalidateScene(); }
        public event Action<int, double> TimeMarkerMoved;
        public void AddTimeMarker(int slot, double time)
        { if (slot >= 0 && slot < 2 && Finite(time)) { _markers[slot] = time; InvalidateScene(); } }
        public double? TimeMarkerPosition(int slot) { return slot >= 0 && slot < 2 ? _markers[slot] : null; }
        public void RemoveTimeMarkers() { _markers[0] = _markers[1] = null; InvalidateScene(); }
        public void SetTriggerMarker(double? time, string label = "T")
        { _trigger = time.HasValue && Finite(time.Value) ? time : null; _triggerLabel = label ?? "T"; InvalidateScene(); }
        public void ClearTriggerMarker() { _trigger = null; InvalidateScene(); }
        /// <summary>Display-only decoded interval. The raw source is never
        /// cropped or re-timed by this overlay; null end means open to the
        /// newest retained sample (not proof of a matching End).</summary>
        public void SetDecodedGateOverlay(double? start, double? end, uint lanes, string label)
        {
            _decodedGateStart = start.HasValue && Finite(start.Value) ? start : null;
            _decodedGateEnd = end.HasValue && Finite(end.Value) ? end : null;
            _decodedGateLanes = lanes;
            _decodedGateLabel = label;
            InvalidateScene();
        }
        public void SetIgnoredDecodedSpans(IList<DecodedSkipRegion> skips)
        {
            _decodedSkips.Clear();
            if (skips != null) foreach (DecodedSkipRegion skip in skips)
                if (skip != null && skip.Lane >= 0 && skip.Lane < LaneCount
                    && Finite(skip.StartSeconds) && Finite(skip.EndSeconds)
                    && skip.EndSeconds > skip.StartSeconds)
                    _decodedSkips.Add(skip);
            // An existing hover was computed against the old raw view; do
            // not leave a now-skipped value readable until the mouse moves.
            _hoverReadout = null; _hoverLane = -1; _hoverPairComplete = false;
            InvalidateScene();
        }
        public event Action MeasureRegionChanged;
        public int AddMeasureRegion(double a, double b)
        { if (!Finite(a) || !Finite(b)) return -1; _regions.Add(new MeasureSpan { A = Math.Min(a,b), B = Math.Max(a,b) }); InvalidateScene(); return _regions.Count - 1; }
        public bool TryGetMeasureRegion(int id, out double a, out double b)
        { a = b = 0; if (id < 0 || id >= _regions.Count || _regions[id] == null) return false;
          a = _regions[id].A; b = _regions[id].B; return true; }
        public void RemoveMeasureRegion(int id)
        { if (id >= 0 && id < _regions.Count) { _regions[id] = null; InvalidateScene(); } }
        public void ClearMeasureRegions() { _regions.Clear(); InvalidateScene(); }
        public void SetDecoderGuideOptions(bool grid, bool values, bool words)
        { _gridOn = grid; _valuesOn = values; _wordsOn = words; _frozenView = null; InvalidateScene(); }
        public void SetDecoderInstanceGuideOptions(IList<DecoderGuideOptions> options)
        { _options.Clear(); if (options != null) foreach (var item in options)
          _options.Add(item == null ? null : new DecoderGuideOptions(item.WordSpans, item.BitGrid, item.BitValues));
          _frozenView = null; InvalidateScene(); }
        public void SetDecoderBands(IList<LaneBand> bands)
        { _bands = bands; BandsOffered = _frozenAtlas != null ? _frozenAtlas.Count
            : bands == null ? 0 : bands.Count; InvalidateScene(); }
        public void ClearDecoderBands()
        { _bands = null; _frozenAtlas = null; _frozenView = null; _frozenGapTimes = null;
          _decodedSkips.Clear();
          BandsOffered = 0; BandsDrawn = BandDensityStarts = BandDensityErrors = BandDensityGapRefusals = 0;
          BandDensityActive = false; InvalidateScene(); QueueStatus(); }
        public int BandsOffered { get; private set; }
        public int BandsDrawn { get; private set; }
        public bool BandsSubsampled { get { return false; } }
        public bool BandDensityActive { get; private set; }
        public int BandDensityStarts { get; private set; }
        public int BandDensityErrors { get; private set; }
        public int BandDensityGapRefusals { get; private set; }
        public event EventHandler BandViewRendered;
        public event Action<int, double> DecoderBandClicked;
        private void QueueStatus()
        { if (_statusQueued) return; _statusQueued = true;
          Dispatcher.BeginInvoke(new Action(delegate { _statusQueued = false;
              EventHandler handler = BandViewRendered; if (handler != null) handler(this, EventArgs.Empty); })); }
        public bool LastEmitWasPooled { get { return _density != null; } }
        public int LastEmitPooledLanes { get { return _density == null ? 0 : Rows().Length; } }
        private bool IsSeam(int i)
        { if (i <= 0) return false;
          if (_seams != null) return Array.BinarySearch(_seams, i) >= 0;
          return _segmentLength > 1 && ((long)i + _segmentOffset) % _segmentLength == 0; }

        // Read ONLY retained source samples, never interpolated traces or
        // counted density. An explicit empty seam array means contiguous;
        // otherwise a hardware burst boundary is a hard wall for a run.
        private void SegmentBounds(int sample, out int start, out int end)
        {
            start = 0; end = _words.Length;
            if (_seams != null)
            {
                int lo = 0, hi = _seams.Length;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (_seams[mid] <= sample) lo = mid + 1;
                    else hi = mid;
                }
                if (lo > 0) start = Math.Max(0, Math.Min(sample, _seams[lo - 1]));
                if (lo < _seams.Length) end = Math.Max(sample + 1,
                    Math.Min(_words.Length, _seams[lo]));
            }
            else if (_segmentLength > 1)
            {
                int offset = ((_segmentOffset % _segmentLength) + _segmentLength) % _segmentLength;
                long first = (((long)sample + offset) / _segmentLength) * _segmentLength - offset;
                start = (int)Math.Max(0L, first);
                end = (int)Math.Min(_words.Length, first + _segmentLength);
            }
        }

        private bool TryLevelRun(int lane, int index, out LevelRun run)
        {
            run = null;
            if (_words == null || lane < 0 || lane >= LaneCount || index < 0 || index >= _words.Length)
                return false;
            int segStart, segEnd;
            SegmentBounds(index, out segStart, out segEnd);
            uint mask = 1u << lane;
            int start = index, end = index + 1;
            uint level = _words[index] & mask;
            int lower = Math.Max(segStart, index - MaxHoverRunWalk);
            int upper = (int)Math.Min((long)segEnd, (long)index + MaxHoverRunWalk + 1L);
            while (start > lower && (_words[start - 1] & mask) == level) start--;
            while (end < upper && (_words[end] & mask) == level) end++;
            bool startEdge = start > segStart && (_words[start - 1] & mask) != level;
            bool endEdge = end < segEnd && (_words[end] & mask) != level;
            int nextEnd = end;
            bool nextEdge = false;
            if (endEdge && end < upper)
            {
                uint next = _words[end] & mask;
                while (nextEnd < upper && (_words[nextEnd] & mask) == next) nextEnd++;
                nextEdge = nextEnd < segEnd && (_words[nextEnd] & mask) != next;
            }
            run = new LevelRun { Start = start, End = end, NextEnd = nextEnd,
                SegmentStart = segStart, SegmentEnd = segEnd,
                Level = level == 0 ? 0 : 1, StartIsEdge = startEdge,
                EndIsEdge = endEdge, NextEndIsEdge = nextEdge };
            return true;
        }

        private void Project()
        {
            Rect plot = Plot;
            if (!_projectionDirty && _projectWidth == plot.Width) return;
            if (_projecting) return; // one worker at a time; superseded views are not published
            _projectionDirty = false; _projectWidth = plot.Width;
            _projectionError = null;
            _exact = null; _density = null; _first = _after = 0;
            if (_words == null || !_hasView || plot.Width < 2 || _rate <= 0) return;
            _laneMask = Mask();
            if (_laneMask == 0) return;
            _first = Math.Max(0, Math.Min(_words.Length - 1, (int)Math.Ceiling((_from - _t0) * _rate - 1e-8)));
            _after = Math.Max(_first + 1, Math.Min(_words.Length, (int)Math.Floor((_to - _t0) * _rate + 1e-8) + 1));
            if (_after - _first < 2) return;
            if (_after - _first <= NativeTrace.MaxSamples)
            {
                // At high zoom this is small enough to project synchronously
                // without flashing a stale view or moving any source edge.
                try { _exact = NativeLogicSlice.FromVisibleWords(_words, _rate, LaneCount,
                    _laneMask, _segmentLength, _segmentOffset, _seams, _from, _to, _t0); }
                catch (ArgumentException) { _exact = null; }
                if (_exact == null) _projectionError = "Zoom to at least two visible source samples.";
                return;
            }
            // Long quiet views keep exact edge/seam anchors; when those
            // exceed 8192, the native density counts every edge/seam. Scan
            // off the dispatcher, and publish only the matching generation.
            StartLongProjection(plot.Width);
        }
        private void StartLongProjection(double width)
        {
            _projecting = true;
            int generation = _generation, first = _first, after = _after;
            uint[] words = _words; uint mask = _laneMask;
            int length = _segmentLength, offset = _segmentOffset;
            int[] seams = _seams;
            double from = _from, to = _to, rate = _rate, t0 = _t0;
            int bins = Math.Min(after - first, Math.Min(NativeLogicDensityProjection.MaxBins,
                Math.Max(1, (int)width)));
            Task.Run(() =>
            {
                NativeDigitalSnapshot exact;
                if (!NativeLogicSlice.TryFromVisibleWordsEdgePreserving(words, rate, LaneCount,
                    mask, length, offset, seams, from, to, t0, out exact))
                {
                    exact = null;
                }
                NativeLogicDensity density = exact == null
                    ? NativeLogicDensityProjection.Build(words, first, after-first, LaneCount,
                        mask, length, offset, seams, bins) : null;
                return Tuple.Create(exact, density);
            }).ContinueWith(task =>
            {
                if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _projecting = false;
                    if (generation != _generation)
                    { InvalidateScene(); return; } // old time/lane/capture cannot paint the new view
                    if (task.IsFaulted)
                        _projectionError = "Native projection refused this viewport: "
                            + (task.Exception != null ? task.Exception.GetBaseException().Message : "unknown error");
                    else if (!task.IsCanceled)
                    { _exact = task.Result.Item1; _density = task.Result.Item2; }
                    InvalidateScene();
                }));
            });
        }
        private int[] VisibleRows()
        { int[] rows = Rows(); if (rows.Length <= 3 || _laneScroll == 0) return rows;
          int count = Math.Min(rows.Length - _laneScroll, Math.Max(3, rows.Length - _laneScroll));
          var output = new int[count]; Array.Copy(rows, _laneScroll, output, 0, count); return output; }
        private void EnsureCachedGlyphs()
        {
            double dpi = _renderDpi > 0 ? _renderDpi : (_renderDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (Math.Abs(dpi - _cachedTextDpi) < 1e-6 && _cachedZeroTexts[0] != null) return;
            _cachedTextDpi = dpi;
            for (int lane = 0; lane < LaneCount; lane++)
            {
                _cachedZeroTexts[lane] = F("0", 10, LaneBrushes[lane]);
                _cachedOneTexts[lane] = F("1", 10, LaneBrushes[lane]);
            }
            _cachedT1Label = F("T1", 9, MarkerB);
            _cachedT0Label = F("T0", 9, MarkerA);
        }

        private FormattedText F(string text, double size, Brush brush)
        {
            double dpi = _renderDpi > 0 ? _renderDpi : (_renderDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip);
            return new FormattedText(text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Font, size, brush, dpi);
        }
        private string Tick(double seconds)
        { double span = _to - _from; double scale = span < 1e-6 ? 1e9 : span < 1e-3 ? 1e6 : span < 1 ? 1e3 : 1;
          return (seconds * scale).ToString("0.###", CultureInfo.InvariantCulture)
              + (scale == 1e9 ? " ns" : scale == 1e6 ? " µs" : scale == 1e3 ? " ms" : " s"); }
        private static string Duration(double seconds)
        {
            double scale = seconds < 1e-6 ? 1e9 : seconds < 1e-3 ? 1e6 : seconds < 1 ? 1e3 : 1;
            return (seconds * scale).ToString("0.###", CultureInfo.InvariantCulture)
                + (scale == 1e9 ? " ns" : scale == 1e6 ? " µs" : scale == 1e3 ? " ms" : " s");
        }
        private static string Frequency(double hz)
        {
            double scale = hz >= 1e6 ? 1e6 : hz >= 1e3 ? 1e3 : 1;
            return (hz / scale).ToString("0.###", CultureInfo.InvariantCulture)
                + (scale == 1e6 ? " MHz" : scale == 1e3 ? " kHz" : " Hz");
        }

        // Same source segment and a bounded 64-cycle/65k-sample search. No
        // interpolation, no crossing an unknown gap, no average of a partial
        // cycle. This readout is available even when the viewport is wide.
        private bool TryAverageCycles(int lane, LevelRun run, out int cycles,
            out long highSamples, out long lowSamples)
        {
            cycles = 0; highSamples = lowSamples = 0;
            int rise = run.Level == 1 ? run.Start : run.End;
            if (run.Level == 1 && !run.StartIsEdge || run.Level == 0 && !run.EndIsEdge)
                return false;
            int limit = (int)Math.Min((long)run.SegmentEnd, (long)rise + MaxHoverRunWalk);
            uint mask = 1u << lane;
            int cursor = rise;
            while (cycles < MaxAverageCycles && cursor < limit)
            {
                if (cursor <= run.SegmentStart || (_words[cursor] & mask) == 0
                    || (_words[cursor - 1] & mask) != 0) break;
                int highEnd = cursor + 1;
                while (highEnd < limit && (_words[highEnd] & mask) != 0) highEnd++;
                if (highEnd >= limit || highEnd >= run.SegmentEnd) break;
                int lowEnd = highEnd;
                while (lowEnd < limit && (_words[lowEnd] & mask) == 0) lowEnd++;
                if (lowEnd >= limit || lowEnd >= run.SegmentEnd
                    || IgnoredIntersects(lane, cursor, lowEnd)) break;
                highSamples += highEnd - cursor;
                lowSamples += lowEnd - highEnd;
                cycles++;
                cursor = lowEnd;
            }
            return cycles > 0;
        }

        // Labels are source levels, not decoder guesses. Only show them when
        // individual samples have enough pixels; density bins can contain
        // both levels and must NEVER receive a fabricated 0/1 label.
        private void DrawSampleLevelLabels(DrawingContext dc, int lane, double y, double h, Rect plot)
        {
            if (_exact == null || _words == null || h < 24 || _after - _first > MaxLevelLabelSamples)
                return;
            uint mask = 1u << lane;
            EnsureCachedGlyphs();
            FormattedText zero = _cachedZeroTexts[lane];
            FormattedText one = _cachedOneTexts[lane];
            for (int start = _first; start < _after;)
            {
                int level = (_words[start] & mask) == 0 ? 0 : 1;
                int end = start + 1;
                while (end < _after && !IsSeam(end)
                    && (((_words[end] & mask) == 0 ? 0 : 1) == level)) end++;
                // Never imply continuity through a seam or beyond the last
                // retained sample. A partial viewport run is still a KNOWN
                // level, but its physical duration is not known.
                int lastKnown = (end < _words.Length && !IsSeam(end)) ? end : end - 1;
                double a = Math.Max(plot.Left, X(_t0 + start / _rate));
                double b = Math.Min(plot.Right, X(_t0 + lastKnown / _rate));
                if (b - a >= 16 && !IgnoredIntersects(lane, start, lastKnown))
                {
                    FormattedText text = level == 0 ? zero : one;
                    double ty = y + (level == 0 ? Math.Min(h * .53, h - 12) : h * .3);
                    dc.DrawText(text, new Point((a + b - text.Width) * .5, ty));
                }
                start = end;
            }
        }

        // Cursor arrows show observed edge-to-edge spans in source time.
        // The tooltip remains measurable when the arrows are too small to fit.
        // We never cross a segment seam or scan the whole retained capture.
        private void DrawHoverRun(DrawingContext dc, int[] rows, double h, Rect plot)
        {
            if (_hoverLane < 0 || _dragKind != 0 || _words == null || h < 24
                || _hoverX < plot.Left || _hoverX > plot.Right) return;
            int row = Array.IndexOf(rows, _hoverLane);
            if (row < 0 || !_visible[_hoverLane]) return;
            double sourceAt = (T(_hoverX) - _t0) * _rate;
            if (!Finite(sourceAt) || sourceAt < 0 || sourceAt > _words.Length - 1) return;
            int sample = (int)Math.Floor(sourceAt);
            LevelRun run;
            if (!TryLevelRun(_hoverLane, sample, out run)) return;
            if (IsIgnoredAt(_hoverLane, _t0 + sample / _rate)) return;
            if (run.StartIsEdge && run.EndIsEdge
                && !IgnoredIntersects(_hoverLane, run.Start, run.End))
                DrawHoverSpan(dc, run.Start, run.End, run.Level, _hoverLane,
                    plot.Top + row * h, h, plot);
            if (run.EndIsEdge && run.NextEndIsEdge && run.NextEnd > run.End
                && !IgnoredIntersects(_hoverLane, run.End, run.NextEnd))
                DrawHoverSpan(dc, run.End, run.NextEnd, 1 - run.Level,
                    _hoverLane, plot.Top + row * h, h, plot);
        }

        private bool IsIgnoredAt(int lane, double time)
        {
            foreach (DecodedSkipRegion skip in _decodedSkips)
                if (skip.Lane == lane && time >= skip.StartSeconds && time < skip.EndSeconds)
                    return true;
            return false;
        }

        private bool IgnoredIntersects(int lane, int start, int end)
        {
            double from = _t0 + start / _rate, to = _t0 + end / _rate;
            foreach (DecodedSkipRegion skip in _decodedSkips)
                if (skip.Lane == lane && from < skip.EndSeconds && to > skip.StartSeconds)
                    return true;
            return false;
        }

        private void DrawHoverSpan(DrawingContext dc, int start, int end,
            int level, int lane, double y, double h, Rect plot)
        {
            int right = end;
            double a = Math.Max(plot.Left, X(_t0 + start / _rate));
            double b = Math.Min(plot.Right, X(_t0 + right / _rate));
            if (b - a < 3) return; // sub-pixel spans cannot carry two truthful edge caps
            double inset = Math.Min(3, (b - a) / 4);
            double cy = y + h * (level == 1 ? .41 : .66);
            dc.DrawLine(LanePens[lane], new Point(a + inset, cy), new Point(b - inset, cy));
            dc.DrawLine(LanePens[lane], new Point(a + inset, cy - 3), new Point(a + inset, cy + 3));
            dc.DrawLine(LanePens[lane], new Point(b - inset, cy - 3), new Point(b - inset, cy + 3));
            if (b - a >= 32 && h >= 32)
            {
                string span = Duration((right - start) / _rate);
                FormattedText text = F((level == 1 ? "1: " : "0: ") + span, 10, LaneBrushes[lane]);
                if (b - a >= text.Width + 8)
                    dc.DrawText(text, new Point((a + b - text.Width) * .5, cy + 2));
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            if (_sceneCache == null || _sceneDirty
                || _sceneCacheW != ActualWidth || _sceneCacheH != ActualHeight)
            {
                _renderDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var group = new DrawingGroup();
                using (DrawingContext sdc = group.Open())
                {
                    RenderStaticScene(sdc);
                }
                _sceneCache = group;
                _sceneCacheW = ActualWidth;
                _sceneCacheH = ActualHeight;
                _sceneDirty = false;
            }
            dc.DrawDrawing(_sceneCache);
            if (_hasView && _dragKind == 0 && (_hoverLane >= 0 || _hoverReadout != null))
            {
                Rect plot = Plot;
                if (plot.Width >= 2 && plot.Height >= 2)
                {
                    if (_hoverLane >= 0)
                    {
                        int[] rows = VisibleRows();
                        if (rows.Length > 0)
                        {
                            double h = plot.Height / rows.Length;
                            dc.PushClip(new RectangleGeometry(plot));
                            DrawHoverRun(dc, rows, h, plot);
                            dc.Pop();
                        }
                    }
                    DrawHoverReadout(dc);
                }
            }
        }

        private void RenderStaticScene(DrawingContext dc)
        {
            dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.DrawRectangle(Rail, null, new Rect(0, 0, _railWidth, ActualHeight));
            Rect plot = Plot;
            if (plot.Width < 2 || plot.Height < 2 || !_hasView) return;
            dc.PushClip(new RectangleGeometry(plot));
            for (int i = 0; i <= 8; i++)
            { double x = plot.Left + plot.Width * i / 8.0;
              dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom)); }
            Project();
            int[] rows = VisibleRows();
            int targetBins = Math.Max(1, (int)plot.Width);
            NativeLogicDensity visualDensity = null;
            if (_density != null)
            {
                if (ReferenceEquals(_density, _collapsedDensitySrc)
                    && _collapsedDensityWidth == targetBins && _collapsedDensityCached != null)
                {
                    visualDensity = _collapsedDensityCached;
                }
                else
                {
                    visualDensity = NativeLogicDensityProjection.CollapseForDisplay(_density, targetBins);
                    _collapsedDensitySrc = _density;
                    _collapsedDensityWidth = targetBins;
                    _collapsedDensityCached = visualDensity;
                }
            }
            double h = rows.Length == 0 ? 0 : plot.Height / rows.Length;
            for (int row = 0; row < rows.Length; row++)
            {
                int lane = rows[row]; double y = plot.Top + row * h;
                dc.DrawLine(GridPen, new Point(plot.Left, y + h), new Point(plot.Right, y + h));
                if (!_visible[lane] || _words == null) continue;
                if (_exact != null)
                {
                    int index = -1;
                    for (int j = 0; j < _exact.Document.Count; j++)
                        if (_exact.Document.SeriesAt(j).Name == "D" + lane) { index = j; break; }
                    if (index < 0) continue;
                    NativeTrace trace = _exact.Document.SeriesAt(index).Trace;
                    for (int j = 1; j < trace.Count; j++)
                    {
                        double x0 = X(trace.XAt(j-1)), x1 = X(trace.XAt(j));
                        double y0 = y + (trace.YAt(j-1) > 0 ? h * .25 : h * .76);
                        double y1 = y + (trace.YAt(j) > 0 ? h * .25 : h * .76);
                        if (trace.BreakBefore(j))
                        { dc.DrawLine(SeamPen, new Point(x1, y + 2), new Point(x1, y + h - 2)); continue; }
                        dc.DrawLine(LanePens[lane], new Point(x0, y0), new Point(x1, y0));
                        if (y0 != y1) dc.DrawLine(LanePens[lane], new Point(x1, y0), new Point(x1, y1));
                    }
                }
                else if (visualDensity != null)
                {
                    double rectY = y + h * .19;
                    double rectH = Math.Max(1, h * .62);
                    Brush runBrush = null;
                    double runStart = 0, runEnd = 0;
                    bool hasRun = false;
                    bool anySeam = false;
                    for (int b = 0; b < visualDensity.BinCount; b++)
                    {
                        NativeLogicDensityBin bin = visualDensity.BinAt(b);
                        if (bin.SeamCount != 0) anySeam = true;
                        double a = X(_t0 + bin.First / _rate);
                        double z = X(_t0 + bin.After / _rate);
                        if (z <= a) z = a + 1;
                        Brush brush = bin.EdgesForLane(lane) != 0 ? LaneBrushes[lane]
                            : bin.SeamCount != 0 ? SeamUnknown
                            : (bin.FirstLevel & (1u << lane)) != 0 ? LaneHigh[lane] : LaneLow[lane];
                        if (hasRun && ReferenceEquals(runBrush, brush) && a <= runEnd + 0.5)
                        {
                            if (z > runEnd) runEnd = z;
                        }
                        else
                        {
                            if (hasRun)
                                dc.DrawRectangle(runBrush, null, new Rect(runStart, rectY, Math.Max(1, runEnd - runStart), rectH));
                            runBrush = brush;
                            runStart = a;
                            runEnd = z;
                            hasRun = true;
                        }
                    }
                    if (hasRun)
                        dc.DrawRectangle(runBrush, null, new Rect(runStart, rectY, Math.Max(1, runEnd - runStart), rectH));
                    if (anySeam)
                    {
                        double lastSeamX = double.NegativeInfinity;
                        for (int b = 0; b < visualDensity.BinCount; b++)
                        {
                            NativeLogicDensityBin bin = visualDensity.BinAt(b);
                            if (bin.SeamCount == 0) continue;
                            double sx = X(_t0 + bin.First / _rate);
                            if (sx >= lastSeamX + 2.0)
                            {
                                dc.DrawLine(SeamPen, new Point(sx, y + 2), new Point(sx, y + h - 2));
                                lastSeamX = sx;
                            }
                        }
                    }
                }
                DrawSampleLevelLabels(dc, lane, y, h, plot);
            }
            if (_frozenAtlas != null) DrawFrozenDecoderGuides(dc, rows, plot);
            else DrawBands(dc, rows, plot);
            if (_decodedGateStart.HasValue)
            {
                double endGate = _decodedGateEnd ?? (Last + (_rate > 0 ? 1.0 / _rate : 0));
                double leftGate = Math.Max(_from, _decodedGateStart.Value);
                double rightGate = Math.Min(_to, endGate);
                if (rightGate > leftGate)
                {
                    double xGate = X(leftGate), widthGate = Math.Max(1, X(rightGate) - xGate);
                    bool labelled = false;
                    for (int row = 0; row < rows.Length; row++)
                    {
                        if ((_decodedGateLanes & (1u << rows[row])) == 0) continue;
                        double yGate = plot.Top + row * h + 1;
                        dc.DrawRectangle(GateTint, GatePen,
                            new Rect(xGate, yGate, widthGate, Math.Max(1, h - 2)));
                        if (!labelled)
                        {
                            dc.DrawText(F("DECODE " + (_decodedGateLabel ?? "")
                                + (_decodedGateEnd.HasValue ? "  Start → End" : "  Start → open"), 10, MarkerB),
                                new Point(xGate + 4, yGate + 1));
                            labelled = true;
                        }
                    }
                }
            }
            // Black out only decoded-value spans the user explicitly skipped.
            // Never join the two visible raw runs with a fabricated edge;
            // the unmodified source remains available for save/redecode.
            foreach (DecodedSkipRegion skip in _decodedSkips)
            {
                if (skip.EndSeconds <= _from || skip.StartSeconds >= _to) continue;
                int row = Array.IndexOf(rows, skip.Lane);
                if (row < 0) continue;
                double x0 = X(Math.Max(_from, skip.StartSeconds));
                double x1 = X(Math.Min(_to, skip.EndSeconds));
                if (x1 > x0)
                    dc.DrawRectangle(Back, null,
                        new Rect(x0, plot.Top + row * h + 1, x1 - x0, Math.Max(1, h - 2)));
            }
            foreach (MeasureSpan region in _regions) if (region != null && region.B >= _from && region.A <= _to)
                dc.DrawRectangle(Glass, GridPen, new Rect(X(region.A), plot.Top,
                    Math.Max(1, X(region.B) - X(region.A)), plot.Height));
            for (int i = 0; i < 2; i++) if (_markers[i].HasValue)
                dc.DrawLine(i == 0 ? MarkerAPen : MarkerBPen,
                    new Point(X(_markers[i].Value), plot.Top), new Point(X(_markers[i].Value), plot.Bottom));
            if (_trigger.HasValue)
            { dc.DrawLine(SeamPen, new Point(X(_trigger.Value), plot.Top), new Point(X(_trigger.Value), plot.Bottom));
              dc.DrawText(F(_triggerLabel, 10, MarkerA), new Point(X(_trigger.Value) + 2, plot.Top + 2)); }
            dc.Pop();
            dc.PushClip(new RectangleGeometry(new Rect(0, plot.Top, _railWidth, plot.Height)));
            for (int row = 0; row < rows.Length; row++)
            {
                int lane = rows[row]; double y = plot.Top + row * h;
                if ((row & 1) != 0) dc.DrawRectangle(RailAlternate, null,
                    new Rect(0, y, _railWidth, h));
                dc.DrawLine(GridPen, new Point(0, y+h), new Point(_railWidth, y+h));
                dc.DrawRectangle(LaneBrushes[lane], null,
                    new Rect(5, y + Math.Max(3, h*.24), 5, Math.Max(5, Math.Min(16, h*.5))));
                FormattedText name = F(_names[lane], 11, _visible[lane] ? Text : Dim);
                name.MaxTextWidth = Math.Max(18, _railWidth - 23);
                name.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(name, new Point(17, y + Math.Max(1, h < 36 ? (h-14)*.5 : h*.2)));
                if (h >= 36)
                {
                    if (!string.IsNullOrEmpty(_ports[lane]))
                        dc.DrawText(F(_ports[lane], 9, _portBrushes[lane] ?? Dim),
                            new Point(17, y + h*.58));
                    if (!string.IsNullOrEmpty(_badges[lane]))
                    {
                        FormattedText badge = F(_badges[lane], 9, MarkerB);
                        badge.MaxTextWidth = Math.Max(18, _railWidth - 38);
                        badge.Trimming = TextTrimming.CharacterEllipsis;
                        dc.DrawText(badge, new Point(Math.Max(37, _railWidth - badge.Width - 5), y + h*.58));
                    }
                }
            }
            dc.Pop();
            for (int i = 0; i <= 8; i++) dc.DrawText(F(Tick(_from + (_to - _from) * i / 8), 10, Dim),
                new Point(plot.Left + plot.Width * i / 8.0 - 8, plot.Bottom + 4));
            dc.DrawText(F(_words == null ? "NO CAPTURE" : _projecting
                ? "PROJECTING SOURCE EDGES · previous view deliberately hidden"
                : _projectionError != null ? _projectionError : _density != null
                ? "ZOOMED OUT (not a capture error) · " + (_after - _first).ToString("N0", CultureInfo.InvariantCulture)
                    + " source samples · counted edges, not bit levels · zoom in for exact steps"
                : _exact != null ? "EXACT SOURCE EDGES · seam lines break continuity"
                : "Fewer than two visible samples · zoom out for source evidence",
                10, _density != null || _projectionError != null ? MarkerA : Dim),
                new Point(plot.Left, 5));
            if (_frozenAtlas != null) DrawFrozenGuideKey(dc, plot);
        }

        // The old LA showed a cursor-following readout immediately. A WPF
        // ToolTip alone waits for a dwell and obscures the chart, making the
        // measurements appear absent unless the user zooms into a long pulse.
        // This overlay is based on source indices, not on rendered pixels.
        private void DrawHoverReadout(DrawingContext dc)
        {
            if (_hoverLane < 0 || _hoverReadout == null || _dragKind != 0
                || ActualWidth < 30 || ActualHeight < 30) return;
            // Prefer the half of the chart opposite the pointer so the
            // readout does not cover the pulse being measured.
            double width = Math.Min(ActualWidth - 8, Math.Max(210, ActualWidth * .48));
            FormattedText text = F(_hoverReadout, 10, Text);
            text.MaxTextWidth = Math.Max(1, width - 16);
            double arrowHeight = _hoverPairComplete && width >= 210 ? 26 : 0;
            double height = Math.Min(ActualHeight - 8, text.Height + arrowHeight + 16);
            double x = _hoverX + 16;
            if (x + width > ActualWidth - 4) x = _hoverX - width - 16;
            x = Math.Max(4, Math.Min(x, ActualWidth - width - 4));
            double y = _hoverY + 16;
            if (y + height > ActualHeight - 4) y = _hoverY - height - 16;
            y = Math.Max(4, Math.Min(y, ActualHeight - height - 4));
            Rect box = new Rect(x, y, width, height);
            dc.DrawRoundedRectangle(HoverPanel, GridPen, box, 4, 4);
            dc.PushClip(new RectangleGeometry(new Rect(x + 7, y + 6,
                Math.Max(1, width - 14), Math.Max(1, height - arrowHeight - 10))));
            dc.DrawText(text, new Point(x + 8, y + 7));
            dc.Pop();
            // Tiny on-screen pulses cannot carry honest edge-to-edge glyphs.
            // These two constant-width arrows depict the MEASURED pair only;
            // their captions explicitly say they are not time-scaled.
            if (arrowHeight > 0)
            {
                EnsureCachedGlyphs();
                double ay = box.Bottom - 17;
                DrawSchematicArrow(dc, x + 12, ay, _cachedT1Label, ArrowBPen, width);
                DrawSchematicArrow(dc, x + width / 2 + 4, ay, _cachedT0Label, ArrowAPen, width);
            }
        }

        private void DrawSchematicArrow(DrawingContext dc, double x, double y,
            FormattedText labelText, Pen pen, double panelWidth)
        {
            double length = Math.Min(70, panelWidth / 2 - 45);
            double end = x + length;
            dc.DrawLine(pen, new Point(x, y), new Point(end, y));
            dc.DrawLine(pen, new Point(x, y), new Point(x + 4, y - 3));
            dc.DrawLine(pen, new Point(x, y), new Point(x + 4, y + 3));
            dc.DrawLine(pen, new Point(end, y), new Point(end - 4, y - 3));
            dc.DrawLine(pen, new Point(end, y), new Point(end - 4, y + 3));
            dc.DrawText(labelText, new Point(end + 4, y - 7));
        }

        private readonly Dictionary<Color, Brush> _bandBrushes = new Dictionary<Color, Brush>();
        private Brush BandBrush(Color color)
        {
            Brush cached;
            if (_bandBrushes.TryGetValue(color, out cached)) return cached;
            var brush = new SolidColorBrush(Color.FromArgb(185, color.R, color.G, color.B));
            brush.Freeze();
            if (_bandBrushes.Count < 64) _bandBrushes[color] = brush;
            return brush;
        }

        private void DrawBands(DrawingContext dc, int[] rows, Rect plot)
        {
            int offered = 0;
            if (_bands != null) foreach (LaneBand band in _bands)
                if (Accept(band, rows) && band.EndSeconds >= _from && band.StartSeconds <= _to) offered++;
            int oldDraw = BandsDrawn, oldStarts = BandDensityStarts, oldErrors = BandDensityErrors;
            int oldGaps = BandDensityGapRefusals;
            bool oldDense = BandDensityActive;
            BandDensityActive = offered > MaxBoxes;
            BandDensityStarts = BandDensityErrors = BandDensityGapRefusals = BandsDrawn = 0;
            if (_bands != null && rows.Length != 0)
            {
                double[] gaps = GapTimes();
                double h = plot.Height / rows.Length;
                if (BandDensityActive)
                {
                    var map = new bool[LaneCount]; foreach (int lane in rows) map[lane] = _visible[lane];
                    var bins = DecoderBandDensityProjection.Build(_bands, _options, _gridOn,
                        _valuesOn, _wordsOn, LaneCount, map, _from, _to,
                        Math.Max(1, Math.Min((int)plot.Width, MaxBoxes / rows.Length)), gaps);
                    BandDensityStarts = bins.TotalStarts; BandDensityErrors = bins.ErrorStarts;
                    BandDensityGapRefusals = bins.ExcludedCrossingGaps; BandsDrawn = bins.OccupiedCells;
                    for (int row = 0; row < rows.Length; row++) for (int b = 0; b < bins.BinCount; b++)
                    { int lane = rows[row], n = bins.Starts(lane, b); if (n == 0) continue;
                      double x0 = plot.Left + plot.Width * b / bins.BinCount;
                      double x1 = plot.Left + plot.Width * (b+1) / bins.BinCount;
                      dc.DrawRectangle(bins.Errors(lane,b) > 0 ? Error : MarkerB, null,
                        new Rect(x0, plot.Top + row*h + h*.05, Math.Max(1,x1-x0-1), Math.Max(1,h*.1))); }
                }
                else
                {
                    var tracks = new Dictionary<int, List<int>>();
                    foreach (LaneBand band in _bands)
                    {
                        if (!Accept(band, rows) || DecoderBandPolicy.CrossesGap(
                            band.StartSeconds, band.EndSeconds, gaps)) continue;
                        List<int> ids;
                        if (!tracks.TryGetValue(band.Lane, out ids))
                        { ids = new List<int>(); tracks.Add(band.Lane, ids); }
                        if (!ids.Contains(band.Track)) ids.Add(band.Track);
                    }
                    foreach (List<int> ids in tracks.Values) ids.Sort();
                    foreach (LaneBand band in _bands)
                    {
                    if (!Accept(band, rows) || band.EndSeconds < _from || band.StartSeconds > _to
                        || DecoderBandPolicy.CrossesGap(band.StartSeconds, band.EndSeconds, gaps)) continue;
                    int row = Array.IndexOf(rows, band.Lane);
                    List<int> ids = tracks[band.Lane];
                    int track = ids.IndexOf(band.Track);
                    double bandHeight = Math.Max(2, h * .19 / Math.Max(1, ids.Count));
                    double y = plot.Top + row * h + h * .03 + track * bandHeight;
                    double x0 = Math.Max(plot.Left, X(band.StartSeconds));
                    double x1 = Math.Min(plot.Right, X(band.EndSeconds));
                    if (x1 <= x0) x1 = x0 + 1;
                    dc.DrawRectangle(band.IsError ? Error : BandBrush(band.Color),
                        band.IsError ? ErrorPen : null,
                        new Rect(x0, y, Math.Max(1,x1-x0), bandHeight));
                    if (x1-x0 > 40 && bandHeight >= 10 && !string.IsNullOrEmpty(band.Label)
                        && (!band.IsBitCell || DecoderBandPolicy.ShowBitValue(band, _options, _valuesOn)))
                    {
                        double labelWidth = Math.Max(1, x1 - x0 - 6);
                        var text = F(band.Label, 9, Text);
                        text.MaxTextWidth = labelWidth;
                        text.Trimming = TextTrimming.CharacterEllipsis;
                        dc.PushClip(new RectangleGeometry(new Rect(x0, y,
                            Math.Max(1, x1 - x0), bandHeight)));
                        dc.DrawText(text, new Point(x0 + 3, y));
                        dc.Pop();
                    }
                    if (band.IsBitCell && DecoderBandPolicy.ShowBitGrid(band, _options, _gridOn)
                        && band.StartSeconds >= _from && x0 >= plot.Left && x0 <= plot.Right)
                        dc.DrawLine(GridPen, new Point(x0, y), new Point(x0, y+h*.34));
                    BandsDrawn++;
                    }
                }
            }
            if (oldDraw != BandsDrawn || oldStarts != BandDensityStarts || oldErrors != BandDensityErrors
                || oldGaps != BandDensityGapRefusals || oldDense != BandDensityActive) QueueStatus();
        }
        private double[] GapTimes()
        {
            if (_words == null || _rate <= 0) return new double[0];
            var times = new List<double>();
            if (_seams != null)
            {
                foreach (int s in _seams)
                    if (s > 0 && s < _words.Length) times.Add(_t0 + s / _rate);
            }
            else if (_segmentLength > 1)
            {
                int offset = ((_segmentOffset % _segmentLength) + _segmentLength) % _segmentLength;
                for (long s = _segmentLength - offset; s < _words.Length; s += _segmentLength)
                    if (s > 0) times.Add(_t0 + s / _rate);
            }
            times.Sort(); return times.ToArray();
        }
        private bool Accept(LaneBand band, int[] rows)
        { return band != null && band.Lane >= 0 && band.Lane < LaneCount
            && _visible[band.Lane] && Array.IndexOf(rows, band.Lane) >= 0
            && Finite(band.StartSeconds) && Finite(band.EndSeconds)
            && band.EndSeconds >= band.StartSeconds && DecoderBandPolicy.ShowBand(band,
                _options, _gridOn, _valuesOn, _wordsOn); }
        private double Snap(double time)
        {
            if (_words == null || _rate <= 0 || Plot.Width < 1) return time;
            int center = Math.Max(1, Math.Min(_words.Length - 1, (int)Math.Round((time-_t0)*_rate)));
            int radius = Math.Min(30000, Math.Max(1, (int)(8 * (_to-_from)/Plot.Width * _rate)));
            int best = -1, distance = radius+1;
            uint mask = _visible[_snapLane] ? 1u << _snapLane : 0u;
            for (int i = Math.Max(1,center-radius); i <= Math.Min(_words.Length-1,center+radius); i++)
            { if (IsSeam(i) || ((_words[i-1]^_words[i]) & mask) == 0) continue;
              int d = Math.Abs(i-center); if (d < distance) { distance = d; best = i; } }
            return best >= 0 ? _t0 + best / _rate : time;
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        { base.OnMouseWheel(e); if (!_hasView) return;
          double x = e.GetPosition(this).X, t = T(x), factor = e.Delta > 0 ? .8 : 1.25;
          SetViewWindow(t - (t-_from)*factor, t + (_to-t)*factor, false); RaiseView(false); e.Handled = true; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); Rect plot = Plot; Point p = e.GetPosition(this);
            if (!_hasView || !plot.Contains(p)) return;
            if (e.ClickCount == 2) { ZoomExtents(); e.Handled = true; return; }
            ClearHover();
            Focus(); _pressX = p.X; _pressTime = T(p.X); _originalFrom = _from; _originalTo = _to;
            _dragKind = 5; _dragIndex = -1;
            for (int i = 0; i < 2; i++) if (_markers[i].HasValue && Math.Abs(X(_markers[i].Value)-p.X) < 7)
            { _dragKind = 1; _dragIndex = i; break; }
            if (_dragKind == 5) for (int i = _regions.Count-1; i >= 0; i--)
            { MeasureSpan r = _regions[i]; if (r == null) continue;
              if (Math.Abs(X(r.A)-p.X) < 7) { _dragKind=3; _dragIndex=i; break; }
              if (Math.Abs(X(r.B)-p.X) < 7) { _dragKind=4; _dragIndex=i; break; }
              if (p.X >= X(r.A) && p.X <= X(r.B)) { _dragKind=2; _dragIndex=i; break; } }
            if (_dragKind >= 2 && _dragKind <= 4)
            { _originalStart = _regions[_dragIndex].A; _originalEnd = _regions[_dragIndex].B; }
            CaptureMouse(); e.Handled = true;
        }
        private void ClearHover()
        {
            if (_hoverLane < 0 && _hoverReadout == null) return;
            _hoverLane = -1; _hoverReadout = null; _hoverPairComplete = false;
            InvalidateHoverOnly();
        }
        // Recompute on both pointer moves and Live source replacement so the
        // floating measurement never silently describes an older capture.
        private void UpdateHoverReadout(int lane, int index)
        {
            if (_words == null || index < 0 || index >= _words.Length || _rate <= 0)
            { ClearHover(); return; }
            if (IsIgnoredAt(lane, _t0 + index / _rate))
            {
                _hoverReadout = "Ignored decoded value on D" + lane
                    + "\nRaw interval withheld from this chart view; original acquisition retained.";
                _hoverPairComplete = false;
                ToolTip = null;
                InvalidateHoverOnly();
                return;
            }
            string detail = "D" + lane + " · level " + ((_words[index] >> lane) & 1u)
                + " · t " + Tick(_t0 + index / _rate)
                + " · sample " + index.ToString("N0", CultureInfo.InvariantCulture)
                + (_density != null ? "\nCounted density: readout uses source, not a pixel level." : "")
                + (IsSeam(index) ? "\nSeam: continuity unknown." : "");
            bool pairComplete = false;
            LevelRun run;
            if (TryLevelRun(lane, index, out run)
                && !IgnoredIntersects(lane, run.Start, run.NextEnd))
            {
                bool complete = run.StartIsEdge && run.EndIsEdge && run.NextEndIsEdge
                    && run.NextEnd > run.End;
                pairComplete = complete;
                if (!complete)
                {
                    detail += run.StartIsEdge && run.EndIsEdge
                        ? "\nObserved T" + run.Level + " " + Duration((run.End - run.Start) / _rate)
                        : "\nT" + run.Level + " incomplete (capture edge, seam, or search limit).";
                    if (run.EndIsEdge && run.NextEndIsEdge && run.NextEnd > run.End)
                        detail += "\nObserved T" + (1 - run.Level) + " "
                            + Duration((run.NextEnd - run.End) / _rate);
                }
                if (complete)
                {
                    int high = run.Level == 1 ? run.End - run.Start : run.NextEnd - run.End;
                    int low = run.Level == 0 ? run.End - run.Start : run.NextEnd - run.End;
                    double period = (high + low) / _rate;
                    detail += "\nT1 " + Duration(high / _rate) + " · T0 " + Duration(low / _rate)
                        + " · period " + Duration(period) + " · f " + Frequency(1 / period)
                        + " · sampled duty " + (100.0 * high / (high + low)).ToString(
                            "0.#", CultureInfo.InvariantCulture) + "%";
                }
                int cycles; long highSum, lowSum;
                if (TryAverageCycles(lane, run, out cycles, out highSum, out lowSum))
                {
                    double mean = (highSum + lowSum) / (cycles * _rate);
                    detail += "\n" + cycles + " complete cycles: mean period " + Duration(mean)
                        + " · mean f " + Frequency(1 / mean) + " · mean T1 "
                        + Duration(highSum / (cycles * _rate)) + " · mean T0 "
                        + Duration(lowSum / (cycles * _rate)) + " · mean sampled duty "
                        + (100.0 * highSum / (highSum + lowSum)).ToString("0.#", CultureInfo.InvariantCulture) + "%";
                }
                if (!complete) detail += cycles > 0
                    ? "\nCursor pair incomplete; mean values above use later complete cycles."
                    : "\nNo complete pair: period/f/duty unavailable at cursor.";
                detail += "\nDigital widths, not analog pulse duty or proof of every clock edge.";
                if (complete) detail += "\nPair arrows below: schematic, not time-scaled.";
            }
            // Decoder ownership comes from explicitly supplied post-stop
            // evidence. Unknown lane stays unknown; never guess a physical pin.
            if (_frozenAtlas != null)
                detail += FrozenDecoderReadout(lane, _t0 + index / _rate);
            double hoveredTime = _t0 + index / _rate;
            if (_decodedGateStart.HasValue && hoveredTime >= _decodedGateStart.Value
                && hoveredTime < (_decodedGateEnd ?? double.PositiveInfinity))
                detail += "\nDecoded region: " + (_decodedGateLabel ?? "selected decoder")
                    + (_decodedGateEnd.HasValue ? " · Start→End" : " · Start→open")
                    + ((_decodedGateLanes & (1u << lane)) != 0
                        ? " · this lane is mapped" : " · this lane is not mapped");
            // Immediate in-chart readout, like the former LA chart;
            // WPF ToolTip's dwell delay hid these values in practice.
            if (_hoverReadout != detail || _hoverPairComplete != pairComplete)
            {
                _hoverReadout = detail; _hoverPairComplete = pairComplete;
                InvalidateHoverOnly();
            }
            if (ToolTip != null) ToolTip = null;
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        { base.OnMouseLeave(e); ClearHover(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragKind == 0 || !IsMouseCaptured)
            {
                Point at = e.GetPosition(this);
                int[] lanes = VisibleRows(); Rect plot = Plot;
                if (_words != null && _hasView && at.Y >= plot.Top && at.Y <= plot.Bottom && lanes.Length > 0)
                {
                    int row = Math.Min(lanes.Length - 1, (int)((at.Y - plot.Top) / plot.Height * lanes.Length));
                    int lane = lanes[row];
                    if (at.X < plot.Left)
                    {
                        ClearHover();
                        ToolTip = _names[lane] + " · " + (_ports[lane] ?? "") + "\n"
                            + (_portTips[lane] ?? "") + "\nTrace colour identifies D" + lane;
                        return;
                    }
                    if (at.X > plot.Right) { ClearHover(); return; }
                    if (_hoverLane != lane || Math.Abs(_hoverX - at.X) > 1
                        || Math.Abs(_hoverY - at.Y) > 1)
                    { _hoverLane = lane; _hoverX = at.X; _hoverY = at.Y; InvalidateHoverOnly(); }
                    double sourceAt = (T(at.X) - _t0) * _rate;
                    if (!Finite(sourceAt) || sourceAt < 0 || sourceAt > _words.Length - 1)
                    {
                        ClearHover();
                        ToolTip = "No retained source sample at this time; Live may be showing a short tail.";
                        return;
                    }
                    int index = (int)Math.Floor(sourceAt);
                    double hoverTime = _t0 + index / _rate;
                    if (IsIgnoredAt(lane, hoverTime))
                    {
                        _hoverReadout = "Ignored decoded value on D" + lane
                            + "\nRaw interval withheld from this chart view; original acquisition retained.";
                        _hoverPairComplete = false;
                        ToolTip = null;
                        InvalidateHoverOnly();
                        return;
                    }
                    UpdateHoverReadout(lane, index);
                }
                else ClearHover();
                return;
            }
            ClearHover();
            double t = T(e.GetPosition(this).X), d = t - _pressTime;
            if (_dragKind == 1) { _markers[_dragIndex] = Snap(t); InvalidateScene();
                Action<int,double> handler=TimeMarkerMoved; if (handler!=null) handler(_dragIndex,_markers[_dragIndex].Value); }
            else if (_dragKind >= 2 && _dragKind <= 4)
            { var r=_regions[_dragIndex]; if (_dragKind==2) { r.A=_originalStart+d; r.B=_originalEnd+d; }
              else if (_dragKind==3) r.A=Math.Min(_originalEnd,t);
              else r.B=Math.Max(_originalStart,t); InvalidateScene(); }
            else if (_dragKind==5 && Math.Abs(e.GetPosition(this).X-_pressX)>2)
            {
                // Pixel displacement is relative to the initial viewport;
                // T() uses the CURRENT viewport and would otherwise compound
                // displacement on every move event (a pan that accelerates).
                double delta = (e.GetPosition(this).X-_pressX) / Plot.Width * (_originalTo-_originalFrom);
                SetViewWindow(_originalFrom-delta,_originalTo-delta,false); RaiseView(true);
            }
            else if (_dragKind==6)
            {
                Point pos = e.GetPosition(this);
                double dx=pos.X-_pressX, dy=pos.Y-_pressY;
                if (Math.Abs(dx)>2 || Math.Abs(dy)>2)
                {
                    // The same anchor is used for every move, not the
                    // previous (already zoomed) viewport: no drift/ratchet.
                    double originalSpan = _originalTo-_originalFrom;
                    // Both axes mean ZOOM. The dominant displacement wins
                    // so a diagonal up-right does not cancel into a fake pan.
                    double motion = Math.Abs(dx) >= Math.Abs(dy) ? dx : dy;
                    double factor = Math.Exp(Math.Max(-400, Math.Min(400, motion)) / 180.0);
                    double span = originalSpan * factor;
                    double anchor = Math.Max(0, Math.Min(1, (_pressX-Plot.Left)/Plot.Width));
                    double from = _originalFrom + anchor*(originalSpan-span);
                    SetViewWindow(from, from+span, false);
                    RaiseView(false); // zoom must NEVER turn off Live follow
                }
            }
            e.Handled=true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e); if (_dragKind==0) return;
            double x=e.GetPosition(this).X;
            if (_dragKind>=2 && _dragKind<=4)
            { Action handler=MeasureRegionChanged; if (handler!=null) handler(); }
            else if (_dragKind==5 && Math.Abs(x-_pressX)<3 && _frozenAtlas!=null)
            { ClickFrozenDecoder(e.GetPosition(this)); }
            else if (_dragKind==5 && Math.Abs(x-_pressX)<3 && _bands!=null && !BandDensityActive)
            { double t=T(x); int[] rows=VisibleRows(); int row=(int)((e.GetPosition(this).Y-Plot.Top)/(Plot.Height/Math.Max(1,rows.Length)));
              if (row>=0 && row<rows.Length)
              {
                double[] gaps = GapTimes();
                foreach (LaneBand band in _bands)
                    if (Accept(band,rows) && band.Lane==rows[row] && band.StartSeconds<=t && t<=band.EndSeconds
                        && !DecoderBandPolicy.CrossesGap(band.StartSeconds,band.EndSeconds,gaps))
                    { Action<int,double> handler=DecoderBandClicked; if (handler!=null) handler(band.Lane,band.StartSeconds); break; }
              } }
            _dragKind=0; _dragIndex=-1; ReleaseMouseCapture(); e.Handled=true;
        }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        { base.OnMouseRightButtonDown(e); if (!_hasView || !Plot.Contains(e.GetPosition(this))) return;
          ClearHover(); Point pos=e.GetPosition(this); _dragKind=6; _pressX=pos.X; _pressY=pos.Y;
          _originalFrom=_from; _originalTo=_to; CaptureMouse(); e.Handled=true; }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        { base.OnMouseRightButtonUp(e); if (_dragKind!=6) return;
          _dragKind=0; ReleaseMouseCapture(); e.Handled=true; }
        // F-43 (drag state): capture can vanish without a button-up (Alt-Tab,
        // another window grabbing the mouse, WPF capture theft). A stale
        // _dragKind would keep the chart believing a drag is in flight.
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_dragKind == 0) return;
            bool wasRegion = _dragKind >= 2 && _dragKind <= 4;
            _dragKind = 0; _dragIndex = -1;
            if (wasRegion)
            {
                Action handler = MeasureRegionChanged;
                if (handler != null) handler();
            }
        }
    }
}
