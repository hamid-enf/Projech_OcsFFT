// =====================================================================
// ENF OcsFFT — App / Views / LogicAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 6 stage 6.1: the LOGIC ANALYZER view. A FINITE capture from one of
// the synthetic pattern sources (Counter / Walking-one / seeded Random /
// per-line PWM — the same generators the digital scope streams from, but
// captured once into a LogicCapture snapshot), rendered through the
// native NativeLogicAnalyzerChart with edge-snapped A/B timing markers, per-lane
// statistics and the decoder extension point. Stage 6.2 adds the UART
// decoder: baud/data/stop/parity options, rx = the selected lane (tx =
// next lane, optional), tabular rows AND inline bands on the lanes —
// the Saleae dual view. I²C/SPI follow on the same interface.
// Phase 7 replaces the synthetic sources with hardware input.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;   // D-3: DispatcherTimer (the always-on decode debounce)
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow : Window
    {
        // R174.4 (his order: the analyzer's left panel must be a real
        // instrument, not a demo): the RATE is the user's choice now — the
        // one number that turns a depth into a duration. The default stays
        // 1 MS/s; LogicLaws' own window (1 kHz .. 40 MS/s) bounds it.
        private double _captureRate = 1000000.0;
        private double Fs { get { return _captureRate; } }
        // R174.10: the custom-rate box and the preset combo are ONE control.
        // The guard stops a programmatic fill of the box from being read back
        // as a user edit (and re-setting the combo, which would re-fill the
        // box, in a loop).
        private bool _rateBoxGuard = false;
        // R174.11: programmatic RateCombo.SelectedIndex updates (live-refusal
        // reverts, custom-rate nearest-preset display, Max-performance toggles)
        // must never re-enter OnRateChanged or overwrite a typed custom rate.
        private bool _rateComboGuard = false;
        // R174.10: the max-performance toggle is refused while Live runs (it
        // IS a rate change) and the checkbox is reverted — this guard stops
        // that revert from re-entering the handler.
        private bool _maxPerfGuard = false;
        // R174.12: Oscilloscope-style dual rate sliders (Decade + Mantissa) +
        // STM32H743 ceiling gate (sliders move freely; board runs are blocked
        // whenever the dial sits above 40 MS/s normal / 48 MS/s experimental Max-Perf).
        private bool _rateDialGuard = false;
        private bool _rateOverCeiling = false;
        private double _dialRequestedRate = 1000000.0;

        // ==================================================================
        // R170 — THE ANALYZER AS ITS OWN, LIVE INSTRUMENT
        // ------------------------------------------------------------------
        // His two orders, verbatim: «اینم یک بخش مستقل برای خودش» and «کپچر
        // باید به صورت ریل‌تایم باشه … حافظه داشته باشه … 100 مگابایت، 1
        // گیگابایت، 10 گیگابایت، 100 گیگابایت».
        //
        //   * the window opens the board session ITSELF (no Digital Output
        //     window, no scope run) and says what it found;
        //   * ● Live keeps pulling records from the board into a HOST-side
        //     ring (LiveRecord) whose budget the user picks — the board's
        //     96 KB cannot hold minutes, the PC's memory can;
        //   * Stop freezes the record and hands it to the SAME publish door
        //     a finite capture uses, so decoders, markers, the navigator and
        //     the statistics work on a live record exactly as on a capture.
        // ==================================================================
        private LiveRecord _liveRecord;

        // R588 (his standing order: «از بافر حلقوی بیا به double buffer یا حتی
        // triple buffer … تأخیر در نمایش مهم نیست، از دست رفتن دیتا مهمه»).
        // The live worker used to Append straight into _liveRecord while
        // holding _liveGate — the SAME lock the UI takes to render. One slow
        // repaint stalled the worker, the parser kept enqueuing, and
        // EnfDevice's 16384-event push queue overflowed and poisoned the whole
        // stream until re-arm. That is the sample-drop / queue-overflow pair
        // in his error.txt, and it is a single-buffer problem.
        //
        // Now the worker writes into this triple buffer and never waits for
        // the UI; the record write is a bulk drain taken only when the lock is
        // actually free. A UI stall costs RAM and display latency — never
        // samples. See Core/Capture/LiveIngestBuffer.cs.
        private LiveIngestBuffer _liveIngest;
        private int _liveActualRateLatch;      // board-reported rate, published without _liveGate
        private long _liveIngestRefused;       // samples the in-flight budget had to refuse (must stay 0)
        private DispatcherTimer _liveTimer;
        private System.Threading.Thread _liveWorker;
        private volatile bool _liveStop;
        private volatile bool _livePolicyStopped; // retention cap reached; UI completes the freeze
        private bool _liveStopCompletionQueued;
        private volatile bool _liveDirty;
        private bool _liveRunning;
        private volatile bool _logicStopUnconfirmed;
        private bool _liveStartPending;
        private bool _captureAfterOpen;
        private bool _liveBoardOpening;
        private bool _analyzerClosed;
        private readonly DispatcherTimer _boardMonitorTimer = new DispatcherTimer();
        private Enf.OcsFFT.Transport.EnfDevice _displayedBoard;
        // ---- R631 -------------------------------------------------------
        // What THIS board answered when asked what it can decode (0x24).
        // Until this round the offload sentence was built from
        // HwProtocols.CurrentCaps, a compile-time constant that claims all
        // ten engines — so the app told the user "board" for a decoder a
        // board flashed last year cannot run, and DecoderFleet.PlanFor's
        // own summary ("never a guess") was false at its only call site.
        // The answer is kept PER DEVICE: a different board is a different
        // answer, and a stale one must never be reused for it.
        private Enf.OcsFFT.Transport.EnfDecodeCaps _boardDecodeCaps;
        private Enf.OcsFFT.Transport.EnfDevice _decodeCapsFor;
        private bool _decodeCapsQuerying;
        private string _displayedPort;
        private int _liveRate = 1000000;   // timer rate echoed by the board
        private int _liveRequestedRate = 1000000;
        private long _lastLiveDiagMs = -1000;
        private long _lastLiveDiagTotal;
        private double _liveMeasuredRxRate;
        private string _liveLaneEdgeSummary = "";
        // R705f (LA acquisition audit m-7): THE DIVISOR IS FROZEN BEFORE
        // THE FIRST SAMPLE EXISTS. m-7 suspects "_rawSegmentLength takes a
        // modulus over a ring length that can change", pointing at the two
        // writes below and the two `% _liveChunk` sites.
        //
        // The two writes are real, and they are both in LiveLoop's SETUP:
        // once from LogicLaws.LiveChunk, then refined by session.Depth from
        // the board's echo. Both complete before ConfigureLogicLive arms the
        // capture, so no sample can exist that was produced under a
        // different divisor than the one a later modulus will use.
        //
        // Two independent orderings keep it that way. StartLive REFUSES to
        // arm while the previous worker thread is alive (it names the reason
        // rather than silently starting a second producer), and StopLive
        // JOINS that thread before it computes _rawSegmentOffset. The other
        // modulus, in OnFitRecord, needs all.Length > 1 -- it cannot run
        // before data exists, and data cannot exist before both writes.
        //
        // So m-7's hazard needs a write that lands between a sample and its
        // modulus, and there is no such write. Do not "fix" this by caching
        // the divisor at first sample: that would hide the ordering instead
        // of relying on it, and the ordering is what the refusal and the
        // join are for.
        private int _liveChunk = 24576;
        private int _liveGroups = LogicLaws.GroupH; // R187: STM32H743 captures Port H only (Port D retired/disabled)
        private int _liveLaneExtent = LogicLaws.GroupHLanes; // snapshot the selected board profile at Live start
        private int _offlineCaptureLaneCount;       // file/session lane width; 0 uses board capabilities
        private Dictionary<string, object> _loadedSessionConfig;
        private DateTime? _loadedSessionCreatedUtc;
        private int? _loadedUnavailableAnchor;
        private bool _restoringSession;
        private bool _syncingLaneAnchor;
        private long _livePushedSamples;
        private readonly System.Diagnostics.Stopwatch _liveClock = new System.Diagnostics.Stopwatch();
        /// <summary>The ring is written by the worker and read by the UI — one
        /// gate, held only for an append or a copy (never while painting).</summary>
        private readonly object _liveGate = new object();
        /// <summary>How many of the newest samples the live view draws. The
        /// record itself is as deep as the budget; the chart is a WINDOW on
        /// it (the Saleae/Logic rule: a live view shows "now").</summary>
        private const int LiveViewSamples = 32768;
        /// <summary>R666 (A-PC-04): one shared empty slice. Handing back a
        /// fresh zero-length array on every idle tick is a (small)
        /// allocation for nothing at all.</summary>
        private static readonly uint[] EmptyWords = new uint[0];
        private const int LiveTickMs = 33; // R185: 30 FPS smooth live display (throttled stats + 1-pass viewport emit)
        private volatile bool _liveStreamGapless;
        // The worker reports the ACTUAL transport path, not a requested mode:
        // 0 = not armed, 1 = push (adaptive RLE/packed), 2 = poll
        // (RLE or packed on firmware supporting it), 3 = finite bursts.
        // Never infer a packed reply from the mask or from a rate estimate.
        private volatile int _liveWirePath;
        private volatile bool _livePackedPollObserved;
        private long _liveStreamOverruns;
        private long _lastLiveStatsMs;
        /// <summary>R174.1 (his verdict: «نمودار ریال‌تایم خودش جلو نمی‌ره …
        /// باید بکشمش جلو» + «تا زمانی که ۴ تا عقب/جلو نکردم، خودش باید بره
        /// جلو؛ وقتی دستکاری کردم وایسه؛ End برش گردونه به ریال‌تایم»):
        /// FOLLOW is a STATE — true while the view rides the newest sample,
        /// false the moment the user pans/zooms (the picture then stands
        /// still and keeps every received sample), and true again on End.
        /// The repaint's own push never touches this state (a silent push).</summary>
        // ---- R174.2: the per-lane setup (his «تیک فعال/غیرفعال + فیلتر نویز»)
        private readonly CheckBox[] _laneEnable = new CheckBox[ChannelCatalog.DigitalInputCount];
        private readonly TextBox[] _laneFilter = new TextBox[ChannelCatalog.DigitalInputCount];
        private readonly ComboBox[] _lanePull = new ComboBox[ChannelCatalog.DigitalInputCount];
        private readonly LogicPullMode[] _lanePullModes = new LogicPullMode[ChannelCatalog.DigitalInputCount];
        private readonly bool[] _laneOn = new bool[ChannelCatalog.DigitalInputCount];
        private readonly int[] _laneMinSamples = new int[ChannelCatalog.DigitalInputCount];
        private readonly TextBlock[] _laneNameText = new TextBlock[ChannelCatalog.DigitalInputCount];
        private readonly TextBlock[] _laneEdgeText = new TextBlock[ChannelCatalog.DigitalInputCount];
        private readonly int[] _edgeCountScratch = new int[ChannelCatalog.DigitalInputCount];
        private long _lastLiveEdgeUiMs = -1000;
        private readonly object _liveHardwareCfgGate = new object();
        private bool _liveHardwareCfgDirty;
        private ushort _liveHardwareMask = 0xFFFF;
        private uint _liveHardwarePullCfg;
        private uint[] _rawWords;              // original input when available, before display filtering
        private bool _rawRecordIsUnfiltered;   // false for legacy sessions with unknown/displayed words
        private int _rawSegmentLength;         // R179: >0 when _rawWords came from multi-burst Live
        private int _rawSegmentOffset;         // R179: modulo offset of _rawWords[0] in SegmentLength
        private int[] _rawSegmentStarts;       // R182: exact relative burst-start seam indices
        // R647 (B05): the acquisition index of the first PUBLISHED sample.
        // Non-zero only when the live ring threw older samples away and
        // counted them on the way out — the one gap length this product
        // has always genuinely measured. Reset to 0 wherever the seam
        // metadata is reset, so a frozen live start can never leak into
        // a loaded file or a board capture.
        private long _rawStartSample;
        private long? _rawElapsedStartSample; // null = legacy; -1 = unknown pre-tail duration
        // R667 (B05): the MEASURED hole in front of each published burst,
        // lined up with _rawSegmentStarts entry for entry. Null means
        // nobody measured; LogicGap.Unknown in a slot means that one seam
        // was not measured. LiveRecord has produced this array since R647
        // and nothing ever asked it for one.
        private long[] _rawSegmentGaps;
        private int _dockWorkspaceMode;        // R182: 0 = Protocol Decode, 1 = host Glitch & Pins, 2 = Timing & Stats
        private int[] _lastLaneEdgeCounts;     // R180: 1-pass cached edge counts for O(1) idle-lane stats
        private bool _deferAutoDecodeOnce;     // R180: avoid blocking UI on 5M-sample StopLive freeze
        private bool _quickRateGuard;          // R180: reentrancy guard for QuickRateCombo
        private bool _quickPortGuard;          // R180: reentrancy guard for QuickPortModeCombo
        private int _laneSuppressed;           // pulses the filter removed (said out loud)
        private bool _laneSetupSilent;         // building the rows must not re-publish
        private readonly Button[] _quickChannelChips = new Button[LogicLaws.GroupHLanes];
        // R189 + PUPDR pull-bias: non-disarming live STM32 RLE lane mask & pull update
        // R604 - where the decoders run: 0 host, 1 board, 2 board with the
        // clock rebuilt on this side. The board arms a slot per configured
        // decoder; if the flash is older than the opcode it answers BAD_CMD
        // and we fall back to 0, which is why this is a *requested* source
        // and `_decodeSourceActual` is the one the rows are labelled with.
        private int _decodeSourceRequested;
        private string _decodeSourceActual = "host";
        // R655 (B-5/B15): the line above was a LIE for 51 rounds. The
        // handler set _decodeSourceActual = DecodeSourceLabel(requested),
        // so "actual" was the request with a different name and every
        // decoded row claimed a board that may not have the engine, may
        // speak another wire version, or - for CAN and CAN FD - can
        // never have one. The decision now comes from
        // DecodeSourceArbiter, which already knows all three refusals,
        // and the label is read off what will ACTUALLY happen.
        private DecodeSourceDecision _decodeDecision;
        // R655 (R-04/B-6): which of the three views is on screen. A
        // switch may never restart the capture, so this field is the
        // whole of the transition - there is no acquisition state
        // behind it to rebuild.
        private DecodeView _decodeView = DecodeView.Decoded;
        private bool _triggerUiSilent;
        private double? _pendingTriggerMarkerSec;
        private string _pendingTriggerMarkerLabel;

        private bool _liveFollow = true;
        private double _liveWindowSeconds;        // the window the user left behind
        private bool _userPinnedLiveZoom;         // R188: preserve user's chosen zoom span across Live & End
        private bool _boardCaptureBusy;           // R188: off-UI-thread board capture active
        private volatile bool _boardCaptureCancel;
        private double _boardCaptureExpectedSec;
        private int _boardCaptureRateHz;
        private readonly System.Diagnostics.Stopwatch _boardCaptureStopwatch = new System.Diagnostics.Stopwatch();
        private DispatcherTimer _boardCaptureProgressTimer;
        private int _liveRequestedDepth = 100000; // R179: matches DepthCombo SelectedIndex=2 (board capacity is queried)
        private int _liveFreezeLimitSamples = LogicLaws.HostFreezeDefaultSamples;
        /// <summary>Where the board source sits in SourceCombo (the item is
        /// LAST on purpose: the index is the switch key in OnCapture).</summary>
        private const int BoardSourceIndex = 19;
        /// <summary>R290: the simulator's digital engine. Its OWN index, after the
        /// board's, so every existing index keeps its meaning -- renumbering the
        /// list would have silently changed what a saved session captures.</summary>
        private const int SimulatedSourceIndex = 20;

        /// <summary>R171.1: the decoder dock's width while it is OPEN (the
        /// column is set to 0 when the panel is closed, so the chart takes the
        /// space — his verdict). The 360 px default leaves more chart room;
        /// the splitter still permits a wider decoder workbench.</summary>
        private double _decodeDockWidth = 360.0;

        private LogicCapture _capture;
        private readonly IDecoder[] _decoders =
            { new ActivityDecoder(), new UartDecoder(), new I2cDecoder(), new SpiDecoder(),
              new ModbusRtuDecoder(), new ModbusAsciiDecoder(), new ParallelBusDecoder(),
              new LinDecoder(), new OneWireDecoder(), new CanWireDecoder(),
              new I2sDecoder(), new ManchesterDecoder(), new SmbusDecoder(),
              new Ps2Decoder(), new NecIrDecoder(), new DmxDecoder(),
              new JtagDecoder(), new CanFdWireDecoder() };
        private readonly ComboBox[] _triggerQualifiers = new ComboBox[ChannelCatalog.DigitalInputCount];
        // R80 (stage 7.4): the FULL decoded row set + the filtered/visible
        // subset (table<->chart sync + filter + export).
        private readonly List<DecoderRow> _decodeRows = new List<DecoderRow>();
        private readonly List<DecoderRow> _visibleRows = new List<DecoderRow>();
        private readonly DispatcherTimer _decodeFilterTimer = new DispatcherTimer
            { Interval = TimeSpan.FromMilliseconds(200) };
        private bool _rebuildingTable;
        // D-1 (R282.56, the digital round — his order): the simultaneous
        // decoder STACK state. The editor (decoder combo + pin map + option
        // panels) edits the SELECTED instance; Decode runs EVERY instance.
        // A DecoderConfig is stored per instance AS IS — it already carries
        // both the role->lane pin map and the free options, so harvesting is
        // one object swap and cloning is a per-key copy.
        private sealed class DecoderInstanceCfg
        {
            public int DecoderIndex;
            public DecoderConfig Config = new DecoderConfig();
            public bool ShowWordSpans = true;
            public bool ShowBitGrid = true;
            public bool ShowBitValues = true;
            // R117: this instance's own last decode result — its page
            // summary reads it (null before the first decode / after a throw).
            public DecoderResult LastResult;
            public LogicCapture LastResultCapture;
            public DecoderConfig LastResultConfig;
            public IDecoder LastResultDecoder;
        }
        private readonly List<DecoderInstanceCfg> _instances = new List<DecoderInstanceCfg>();
        // R123 (his correction of the R117 reading): ONE DECODER, ONE
        // PAGE — the scope's underline tabs in this window's right
        // dock; the editor below IS the selected instance's page (its
        // settings set once there, staying set). The R117 separate
        // windows are retired. The tab visuals, in _instances order:
        private readonly List<Border> _tabBorders = new List<Border>();
        private readonly List<Button> _tabButtons = new List<Button>();
        // the scope's tab accent twin (OscilloscopeWindow.MakeAccentBrush)
        private static readonly SolidColorBrush TabAccentBrush = MakeTabAccentBrush();

        private static SolidColorBrush MakeTabAccentBrush()
        {
            var brush = new SolidColorBrush(Color.FromRgb(255, 122, 0));
            brush.Freeze();
            return brush;
        }
        private int _selectedInstance = -1;
        // R158: the window-statistics index (cumulative lane edges)
        private int[] _edgeCumulative;
        private int _edgeBuckets;
        private readonly Dictionary<string, ComboBox> _pinMapCombos = new Dictionary<string, ComboBox>();
        private int _pinMapDefaultAnchorLane = -1;
        private bool _remappingDefaultPins;
        // R106 (S17b4-04/S17b3-02, his V2 audit): the per-(capture, lane)
        // edge cache — the marker readout used to recompute Edges() on
        // EVERY marker move (O(N) per mouse move, then the old linear
        // snap added O(E)). Invalidated at every capture change.
        private readonly Dictionary<int, EdgeList> _laneEdgeCache =
            new Dictionary<int, EdgeList>();
        private bool _loadingEditor;
        // D-6 (his Logic-2 spec): the measurements panel state — one card
        // per glass region; the card owns its lane, the chart owns the box.
        private sealed class MeasureCard
        {
            public int RegionId;
            public ComboBox LaneBox;
            public TextBlock Stats;
            public Border Card;
        }
        private readonly List<MeasureCard> _measureCards = new List<MeasureCard>();
        // D-3 (his order: «ریل‌تایم بگی کار کن همیشه»): the always-on stack — any
        // mutation (type, pins, options, instances, the marker lane)
        // re-decodes after this debounce; the capture path decodes at once.
        private readonly DispatcherTimer _autoDecodeTimer;
        private long _lastLiveDecodeScheduleMs;
        // R609: what the LAST decode pass actually cost, and the earliest
        // the next live pass may start. Worker decode is asynchronous;
        // measure the complete pass (worker plus UI publication), not just
        // the few milliseconds used to launch it. A slow 1 MS/s window
        // must not queue another full sweep on every 500 ms timer tick.
        private long _lastDecodeMs;
        private long _liveDecodeNextAllowedMs;
        private bool _liveDecodeThrottled;
        /// <summary>R666 (A-PC-03): the newest decode pass wins. A pass
        /// that finishes after a newer one started is counted and
        /// discarded, never drawn over fresher rows.</summary>
        private int _decodeGeneration;
        private bool _decodeInFlight;
        private bool _decodeRefreshRequested; // one coalesced follow-up, never another concurrent worker
        private int _decodeSessionVersion; // reject a Live pass after Stop/new Live
        private long _decodeDroppedPasses;
        /// <summary>R707 (his catch): the standing hint a decode pass
        /// prefixes itself to \u2014 and the exact text this window last
        /// wrote into HintText itself.
        ///
        /// RunDecodersCore used to take the base straight from
        /// HintText.Text. ApplyDecodePass writes its own output back into
        /// HintText, and the auto-decode timer fires every 200 ms, so from
        /// the second pass onward the "base" WAS the previous pass's
        /// output: the line grew by about 3 575 characters a second for as
        /// long as Live ran (one minute is ~215 000 characters and ~1 950
        /// wrapped lines), with WPF re-measuring all of it on the UI thread
        /// at 5 Hz. That is what pushed the chart off the bottom of his
        /// window \u2014 the seven stacked "Decoded 1 instance(s)" blocks
        /// in his report are seven successive passes, not seven messages.
        ///
        /// The fix is to know our OWN handwriting. If HintText still holds
        /// exactly what the last pass put there, nothing else has spoken
        /// and the base is the one we already had; if the text differs,
        /// some other call site set it and THAT is the new base. No other
        /// call site had to learn a new rule, which matters when 147 of
        /// them assign HintText.Text.</summary>
        private string _hintBaseR707 = string.Empty;
        private string _hintWrittenByPassR707;
        /// <summary>R707: whether the notes drawer is open. Remembered
        /// across passes \u2014 a reader who opened it is reading it, and a
        /// live decode that slammed it shut every 200 ms would be worse
        /// than the wall it replaced.</summary>
        private bool _hintNotesOpenR707;
        /// <summary>R666 (A-PC-03): where the resumable sweep continues —
        /// DeepDecodePlanner.BuildSweep's cursor, so successive passes
        /// decode the WHOLE record instead of one bounded window over and
        /// over.</summary>
        private long _decodeSweepCursor;
        /// <summary>The record the sweep cursor belongs to. A different
        /// record restarts the sweep instead of resuming into samples that
        /// are not the ones it measured.</summary>
        private long _decodeSweepTotal;
        // ==================================================================
        // R666 (A-PC-04): THE LIVE SLICE POOL.
        //
        // The repaint asks the record for its newest 32,768 samples. That
        // array is 131,072 bytes — past the 85,000-byte Large Object Heap
        // threshold — and it was built FRESH on every frame. At 60 fps that
        // is ~7.5 MB/s of large-object garbage; the LOH is not compacted
        // and is only collected by a gen-2 collection, the kind that
        // suspends every thread, including the one draining the capture.
        // A zoomed-out view asks for more and makes it worse.
        //
        // Two buffers, used alternately. The chart RETAINS the array it was
        // last handed (_retainedWords, for remap and zoom re-derivation),
        // so the one it holds must not be the one being refilled — which is
        // exactly what ping-pong guarantees: frame N writes A while the
        // chart holds B, frame N+1 writes B while the chart holds A. A
        // single shared buffer would have let a repaint re-derive a zoom
        // from samples that had already been overwritten.
        //
        // «با نگهداری داده»: the RECORD is untouched. This pools the
        // VIEW's copy, not the data — nothing is compressed, nothing is
        // evicted, and the ring still holds every raw sample it held
        // before.
        // ==================================================================
        private uint[] _liveTailBufferA;
        private uint[] _liveTailBufferB;
        private bool _liveTailUseB;
        private long _liveTailAllocations;
        private long _liveTailReuses;
        private long _liveTailResizes;
        /// <summary>R621 (§25.4 item 4): when the duty gate refuses a
        /// refresh the table on screen keeps describing an OLDER pass, and
        /// until now it said so nowhere. A gate that is allowed to be
        /// silent is a gate the user reads as a wrong decoder.</summary>
        private bool _liveDecodePending;
        private long _lastDecodeCompletedMs;
        private long _lastStalenessPaintMs;
        /// <summary>R609: the live decoder may consume at most one part in
        /// this many of wall-clock time. 5 => 20 % decode, 80 % left for
        /// the UI. It is a RATIO, not a period, which is why it holds on a
        /// slow laptop and on a 64 M record alike: the cost measures
        /// itself.</summary>
        private const int LiveDecodeDutyDivisor = 5;
        private const int LiveDecodeMaxRowsPerInstance = 8192;
        // ==================================================================
        // R603 — THE DEEP-RECORD DECODE (his report, verbatim: «بخش عمده باگ
        // های ما توی بخش لاجیک آنالایزر هست که بیشتر از 1 مگا سامپل دیگه خوب
        // کار نمیکنه توی دیکد کردن»).
        //
        // Two defects, one missing idea.
        //
        //  D1  The live decode was a HARD 250,000-sample tail. The retention
        //      record goes to 100 GB; at 1 MS/s the decoder saw 0.25 s of it
        //      — 2.5% of a 10 MSa record — and the table still just said
        //      "rows". Worse, the producer caps inside the decoders
        //      (ObservedClockBitGuide.MaxAnnotations = 8192, JtagDecoder's
        //      65536-bit shift ceiling) are PER DECODE CALL: one giant call
        //      over a deep capture spends the whole cap in its first
        //      milliseconds and silently stops producing guides. Decoding in
        //      bounded windows gives each window its own cap, which is why
        //      windowing — not a bigger buffer — is the fix.
        //
        //  D2  Both the live chart and the decode offset computed time from
        //      _liveRecord.Count ALONE. Once the ring reaches its budget
        //      Count stops growing while the stream keeps running, so every
        //      timestamp was DroppedSamples/rate seconds too early and the
        //      axis froze. LiveRecord always knew the dropped count; R603
        //      hands it out (OldestAbsoluteSample) and uses it here.
        //
        // The planner (Core/Signals/DeepDecodePlanner.cs) owns the
        // arithmetic and is proved against an independent model in
        // tools/mirrors/mirror_r603_deep_decode.py.
        // ==================================================================
        private int _decodeWindowSamples = DeepDecodePlanner.DefaultWindowSamples;
        private int _decodeGuardSamples = DeepDecodePlanner.DefaultGuardSamples;
        /// <summary>§2.8: baseline of the FIFO's monotonic drop counter taken
        /// when this record's decode pass starts; the published line reports
        /// DroppedEdges minus this, never the counter itself and never zero.</summary>
        private long _recordDropsBaseR2_8;

        /// <summary>R680/§2.9 (the L5 audit): the decode window geometry was
        /// fixed at construction, so a still-growing record had to allocate a
        /// fresh LOH array for its remainder window on every pass and the
        /// only knobs were private. Settable here, clamped at the engine's
        /// own sanity bounds: window 2^12..2^24, guard 0..2^22, and the
        /// window at least 4x the guard (a guard bigger than a quarter of
        /// the window would make the ownership tiling degenerate).
        /// Returns false and changes nothing when the pair is refused.</summary>
        internal bool ConfigureDecodeGeometry(int windowSamples, int guardSamples)
        {
            const int MinWindow = 1 << 12, MaxWindow = 1 << 24;
            const int MaxGuard = 1 << 22;
            if (windowSamples < MinWindow || windowSamples > MaxWindow) return false;
            if (guardSamples < 0 || guardSamples > MaxGuard) return false;
            if (windowSamples < 4L * guardSamples) return false;
            _decodeWindowSamples = windowSamples;
            _decodeGuardSamples = guardSamples;
            return true;
        }
        private DeepDecodePlan _lastDecodePlan;
        private int _lastDecodeWindowsRun;
        private int _lastDecodeGuardFrames;
        private bool _stopLiveOnOverflow;
        // R610: board-side push overruns survived under the "continue"
        // policy. Counted separately from the host ring's DroppedSamples,
        // because they are NOT the same event and conflating them is what
        // made the old message so confusing: one is "your rolling window
        // scrolled", the other is "the link could not keep up and there is
        // a real hole in the stream".
        private long _livePushGapSamples;
        private long _livePushGapEvents;

        /// <summary>R603/C42 — the live CHART's tail ceiling, named at last.
        /// 1,048,576 samples is 4 MB of lane words per repaint and the honest
        /// limit of what the lane renderer can draw at the live tick rate.
        /// THE CAP IS NOT THE DEFECT; the silence was — a zoom that asked for
        /// more used to get this and no word about it, which is exactly the
        /// "1 megasample wall" he hit. It is announced now, and it binds the
        /// CHART ONLY: decode runs over the planner's windows, not this.</summary>
        private const long LiveChartMaxTailSamples = 1L << 20;
        private long _liveChartTailAsked;
        private readonly List<string> _rowSources = new List<string>();       // parallel to _decodeRows (the src column)
        private readonly List<string> _visibleSources = new List<string>();   // parallel to _visibleRows
        private static readonly Color[] InstancePalette = new Color[]
        {
            Color.FromRgb(0xFF, 0xB8, 0x3D),   // amber
            Color.FromRgb(0x4D, 0xC3, 0xFF),   // cyan
            Color.FromRgb(0x7A, 0xC8, 0x20),   // green
            Color.FromRgb(0xFF, 0x3D, 0xA8),   // magenta
            Color.FromRgb(0xB4, 0x8C, 0xFF),   // violet
            Color.FromRgb(0x00, 0xC8, 0x9A)    // teal
        };
        private static readonly Color BandErrorColor = Color.FromRgb(0xE0, 0x5A, 0x5A);
        // R99 (Epoch 1.2): the event pipeline — the capture's events (decode
        // output via DecodeEvents) in the queryable EventDatabase the
        // timeline strip renders. Rebuilt whole on Capture/Decode (a decode
        // REPLACES the previous decode's events, like the bands).
        private UnifiedCapture _eventCapture;
        private EventDatabase _events;

        // R118 (E2.5 UI): the pattern-search state — matches of the last
        // Find, with the jump cursor (Enter / Find cycles through them).
        private List<ProtocolMatch> _patternMatches = new List<ProtocolMatch>();
        private int _patternMatchIndex = -1;
        // R657 (R-05, continuous search): the search used to be a one-shot
        // snapshot. _patternMatches was computed once against whatever
        // _events held at that instant, and the next decode pass -- which a
        // LIVE capture runs over and over -- threw the result away and
        // blanked the status line. The pattern stayed in the box, so the
        // feature looked armed while it had stopped answering. Two fields
        // make it continuous and honest: the text that is actually live,
        // and the user's position expressed as a POSITION IN THE RECORD
        // rather than an index into a list that gets rebuilt under it.
        private string _patternLiveText = string.Empty;
        private double _patternAnchorSeconds = double.NaN;

        /// <summary>R181: the lane chart. Created in code-behind (the
        /// R78/R79 namescope lesson: a UserControl is a XAML namescope
        /// boundary) — R117: handed to the plain LaneHost grid (the
        /// detach host left the analyzer on his order) — every existing
        /// LaneChart reference keeps resolving to this same instance.</summary>
        private readonly NativeLogicAnalyzerChart LaneChart;

        public LogicAnalyzerWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            var boardApp = Application.Current as App;
            if (boardApp != null && boardApp.Config != null && boardApp.Config.EnfBoard != null)
            {
                _displayedPort = boardApp.Config.EnfBoard.Port;
                BoardPortBox.Text = _displayedPort;
            }
            // R181: build the lane chart FIRST, then hand it to the host.
            LaneChart = new NativeLogicAnalyzerChart();
            LaneChart.CompactHiddenLanes = true; // R189: collapse hidden lanes so active channels fill the chart
            // R117 (his order: remove the detach): the lane chart
            // lives in its dock grid again — no DetachableHost in the
            // analyzer (the host control survives in the FFT window,
            // where he did not condemn it).
            LaneHost.Children.Add(LaneChart);
            // Apply the span-aware TIME formatter so axis ticks always scale with
            // clean engineering units (s/ms/us/ns by zoom, like a bench LA).
            LaneChart.SetTimeAxisTitle("Time");
            LaneChart.SetLaneRailWidth(148.0); // pin + protocol badge, without clipping PH11..PH15
            // The current profile has seven Port H inputs (PH10 is PWM).
            // Keep all 16 catalogue slots, but disable unwired ones.
            var laneOn = new bool[ChannelCatalog.DigitalInputCount];
            int initActiveLanes = EffectiveActiveLanes();
            for (int laneIdx = 0; laneIdx < ChannelCatalog.DigitalInputCount; laneIdx++)
            {
                LaneChart.SetLaneName(laneIdx, ActiveBoardLaneName(laneIdx));
                laneOn[laneIdx] = laneIdx < initActiveLanes;
            }
            ApplyHardwarePortGroupsToRail();
            LaneChart.SetVisibleLanes(laneOn);
            BuildLaneSetup();   // R174.2: the Lanes page, built from the same names
            BuildQuickChannelStrip();
            SyncQuickChannelChips();
            UpdateDepthReadout();   // R157: the depth's cost is visible before the first capture
            // R174.10 / R174.12: the board's window IS the range, named on screen.
            if (RateRangeText != null)
            {
                RateRangeText.Text = FormatRate(LogicLaws.MinRateHz) + " .. "
                    + FormatRate(LogicLaws.MaxRateHz) + " normal (48 MS/s experimental Max-Perf only)";
            }
            if (RateBox != null)
            {
                RateBox.TextChanged += OnRateBoxTextChanged;
                _rateBoxGuard = true;
                RateBox.Text = Fs.ToString("N0", CultureInfo.InvariantCulture);
                _rateBoxGuard = false;
            }
            SyncRateDialFromHz(Fs);
            UpdateRateDialVerdict(Fs, false);
            if (RateDecadeSlider != null) RateDecadeSlider.ValueChanged += OnRateDialChanged;
            if (RateMantissaSlider != null) RateMantissaSlider.ValueChanged += OnRateDialChanged;
            // R170/R174.11: wired HERE, not in XAML — SelectionChanged fires while
            // InitializeComponent is still building the tree, when HintText,
            // LaneChart and LiveText do not exist yet (error.txt NRE fix).
            SourceCombo.SelectionChanged += OnSourceChanged;
            BudgetCombo.SelectionChanged += OnBudgetChanged;
            RateCombo.SelectionChanged += OnRateChanged;
            if (QuickRateCombo != null) QuickRateCombo.SelectionChanged += OnQuickRateChanged;
            if (QuickPortModeCombo != null) QuickPortModeCombo.SelectionChanged += OnQuickPortModeChanged;
            RefreshBoardState();
            _displayedBoard = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            _boardMonitorTimer.Interval = TimeSpan.FromSeconds(1);
            _boardMonitorTimer.Tick += OnBoardMonitorTick;
            _boardMonitorTimer.Start();
            SyncQuickBarControls();

            // R182: populate LaneCombo and DecoderCombo BEFORE RestoreLastSession()
            // so restored session instances bind cleanly, and only create a default
            // Activity instance when RestoreLastSession() left _instances empty
            // (eliminates duplicate Activity decoders multiplying across opens!).
            LaneCombo.Items.Clear();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                LaneCombo.Items.Add(new ComboBoxItem { Content = ChannelCatalog.DigitalInputName(lane) });
            }
            UpdateLaneChoiceAvailability(LaneCombo, 0, true, false);
            LaneCombo.SelectedIndex = 0;
            DecoderCombo.Items.Clear();
            foreach (IDecoder decoder in _decoders)
            {
                DecoderCombo.Items.Add(decoder.Name);
            }

            Enf.OcsFFT.Core.Health.CrossWindowEventBus.NavigationRequested += OnCrossWindowNavigate;
            Closed += OnAnalyzerClosed;   // R159: the last capture survives the window
            RestoreLastSession();         // R159: and comes back on the next open

            PreviewKeyDown += OnWindowPreviewKeyDown;

            LaneZoomBar.Target = LaneChart;

            UpdateCaptureToggle();
            UpdateDecodePanelToggle();
            OnToggleDecks(null, new RoutedEventArgs()); // navigator/timeline are opt-in on a fresh window
            ApplyDockWorkspaceMode(0);
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a source and depth, then Capture.";
            // R688 (LA audit C-1): RestoreLastSession() runs ABOVE this line,
            // so anything it put in HintText was being overwritten here before
            // the user could read it -- the explanation existed and was wiped
            // one statement later. Re-assert it after the banner.
            if (_pendingSkippedSessionNote != null)
            {
                HintText.Text = _pendingSkippedSessionNote;
                _pendingSkippedSessionNote = null;
            }

            if (_instances.Count == 0)
            {
                DecoderInstanceCfg firstInstance = new DecoderInstanceCfg();
                firstInstance.DecoderIndex = 0;
                _instances.Add(firstInstance);
                _selectedInstance = 0;
                DecoderCombo.SelectedIndex = 0;
                RebuildDecoderTabs();
                LoadEditor(firstInstance);
                RefreshPageSummary();
            }
            UpdateLaneFilterText();
            // R123: THE PAGE IS LIVE — every option control writes its
            // instance the moment it changes (set once, stays set; the
            // _loadingEditor guard keeps paints from writing). Wired
            // HERE, never as XAML attributes (the R59b lesson: a
            // XAML-set SelectedIndex/Text fires during InitializeComponent).
            DataBitsCombo.SelectionChanged += OnPageSettingSelected;
            StopBitsCombo.SelectionChanged += OnPageSettingSelected;
            ParityCombo.SelectionChanged += OnPageSettingSelected;
            LinChecksumCombo.SelectionChanged += OnPageSettingSelected;
            CpolCombo.SelectionChanged += OnPageSettingSelected;
            CphaCombo.SelectionChanged += OnPageSettingSelected;
            BitOrderCombo.SelectionChanged += OnPageSettingSelected;
            SpiCsPolarityCombo.SelectionChanged += OnPageSettingSelected;
            I2sFormatCombo.SelectionChanged += OnPageSettingSelected;
            ParallelEdgeCombo.SelectionChanged += OnPageSettingSelected;
            ParallelFormatCombo.SelectionChanged += OnPageSettingSelected;
            ParallelEnableCombo.SelectionChanged += OnPageSettingSelected;
            ManchesterConventionCombo.SelectionChanged += OnPageSettingSelected;
            ManchesterStartCombo.SelectionChanged += OnPageSettingSelected;
            NecActiveLevelCombo.SelectionChanged += OnPageSettingSelected;
            BaudBox.TextChanged += OnPageSettingText;
            LinLengthBox.TextChanged += OnPageSettingText;
            SpiBitsBox.TextChanged += OnPageSettingText;
            I2sBitsBox.TextChanged += OnPageSettingText;
            NecToleranceBox.TextChanged += OnPageSettingText;
            DmxBaudBox.TextChanged += OnPageSettingText;
            ParallelWidthBox.TextChanged += OnPageSettingText;
            OneWireSlotBox.TextChanged += OnPageSettingText;
            OneWireResetBox.TextChanged += OnPageSettingText;
            FdArbBox.TextChanged += OnPageSettingText;
            FdDataBox.TextChanged += OnPageSettingText;
            SmbusPecCheck.Checked += OnPageSettingChanged;
            SmbusPecCheck.Unchecked += OnPageSettingChanged;

            // R193: marker overlays are opt-in; a fresh analyzer opens without
            // A/B markers, navigator, or event-timeline clutter.
            LaneChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };
            // R80: clicking an inline band selects its decode row (and the
            // row-selection handler zooms the chart to that frame).
            LaneChart.DecoderBandClicked += OnBandClicked;
            LaneChart.FrozenDecoderClicked += OnFrozenDecoderClicked;
            LaneChart.BandViewRendered += delegate { UpdateChartDensityStatus(); };
            DecoderWordSpansCheck.Checked += OnDecoderGuideOptionsChanged;
            DecoderWordSpansCheck.Unchecked += OnDecoderGuideOptionsChanged;
            DecoderBitGridCheck.Checked += OnDecoderGuideOptionsChanged;
            DecoderBitGridCheck.Unchecked += OnDecoderGuideOptionsChanged;
            DecoderBitValuesCheck.Checked += OnDecoderGuideOptionsChanged;
            DecoderBitValuesCheck.Unchecked += OnDecoderGuideOptionsChanged;
            ApplyDecoderGuideOptions();
            LaneChart.MeasureRegionChanged += delegate { RefreshMeasureCards(); };   // D-6: a glass box moved
            // R99: the timeline follows the chart's window; a click follows
            // the same contract as the inline bands (select the row, else zoom).
            // R46 (S10b-06, the S17 read): the strip re-prepares per USER
            // VIEW ACTION (wheel tick / pinch delta / pan / jump — never a
            // render frame), plus each decode refresh. The O(N) whole-list
            // Intersecting that rode every action now rides the database's
            // MaxSpan lookback index (O(log N + window)).
            LaneChart.UserViewChanged += delegate
            {
                double from, to;
                if (LaneChart.TryGetViewWindow(out from, out to) && to > from)
                {
                    if (!LaneChart.LastUserViewChangeWasPan)
                    {
                        _liveWindowSeconds = to - from;
                        _userPinnedLiveZoom = true;
                    }
                    else if (_liveRunning)
                    {
                        _liveWindowSeconds = to - from;
                    }
                }
                if (_liveRunning)
                {
                    // Only left-drag panning pauses Live follow. Right-drag
                    // along EITHER axis and the wheel are both zoom gestures;
                    // a zoom must keep riding the newest sample.
                    if (LaneChart.LastUserViewChangeWasPan)
                    {
                        if (_liveFollow)
                        {
                            _liveFollow = false;
                            HintText.Text = "Live paused \u2014 panned to inspect history while the ring keeps filling. "
                                + "Press End to ride the newest sample again at your current zoom.";
                        }
                    }
                    else if (_liveFollow)
                    {
                        // Coalesce rapid mouse moves into the 33 ms Live tick.
                        // Calling OnLiveTick synchronously on EVERY drag event
                        // copied/scanned the whole tail repeatedly and made
                        // a low-rate interactive zoom feel slower than high-speed capture.
                        _liveDirty = true;
                    }
                }
                SyncTimelineWindow();
                SyncRecordNavigator();
                UpdateWindowStats();
            };
            // R157: the record navigator drives the chart (both directions —
            // the glass follows every pan/zoom, and dragging it moves the view).
            RecordNav.ViewRequested += delegate(double from, double to)
            {
                LaneChart.SetViewWindow(from, to);
                SyncRecordNavigator();
            };
            TimelineStrip.EventClicked += OnTimelineEventClicked;
            // R189: Pattern & edge trigger qualifiers across the 7 real Port H inputs
            // (D0..D6 = PH8, PH9, PH11..PH15; Port D is completely retired/disabled).
            var dimBrush = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush;
            string[] qualifiers = { "X", "0", "1", "\u2191", "\u2193", "\u2195" };
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                int capturedLane = lane;
                if (lane == 0)
                {
                    TriggerLanes.Children.Add(new TextBlock
                    {
                        Text = "Inputs:",
                        ToolTip = "Trigger qualifiers for the available board inputs.",
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 5, 0),
                        Foreground = TryFindResource("Brush.Text") as System.Windows.Media.Brush
                    });
                }
                TriggerLanes.Children.Add(new TextBlock
                {
                    Text = "D" + lane,
                    ToolTip = LanePinName(lane),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(lane == 0 ? 0 : 7, 0, 2, 0),
                    Foreground = dimBrush
                });
                var combo = new ComboBox
                {
                    MinWidth = 44,
                    FontSize = 11,
                    FontFamily = new FontFamily("Consolas"),
                    ToolTip = LanePinName(lane) + " trigger qualifier: X = ignore, 0 = Low, 1 = High, \u2191 = Rising, \u2193 = Falling, \u2195 = Either edge"
                };
                foreach (string q in qualifiers)
                {
                    combo.Items.Add(q);
                }
                combo.SelectedIndex = 0;
                combo.SelectionChanged += delegate
                {
                    if (_triggerUiSilent) return;
                    if (combo.SelectedIndex > 0)
                    {
                        if (TriggerCheck != null && TriggerCheck.IsChecked != true)
                        {
                            _triggerUiSilent = true;
                            TriggerCheck.IsChecked = true;
                            _triggerUiSilent = false;
                        }
                        if (!_laneOn[capturedLane] && _laneEnable[capturedLane] != null)
                        {
                            _laneEnable[capturedLane].IsChecked = true;
                        }
                    }
                    SyncQuickTriggerBadge();
                };
                TriggerLanes.Children.Add(combo);
                _triggerQualifiers[lane] = combo;
            }
            if (TriggerCheck != null)
            {
                TriggerCheck.Checked += OnTriggerControlChanged;
                TriggerCheck.Unchecked += OnTriggerControlChanged;
            }
            if (TriggerModeCombo != null) TriggerModeCombo.SelectionChanged += OnTriggerControlChanged;
            if (TriggerTimeoutCombo != null) TriggerTimeoutCombo.SelectionChanged += OnTriggerControlChanged;
            if (LiveTriggerModeCombo != null) LiveTriggerModeCombo.SelectionChanged += OnTriggerControlChanged;
            if (TriggerPreBox != null) TriggerPreBox.TextChanged += OnTriggerPreTextChanged;
            SyncQuickTriggerBadge();

            // TextChanged may fire for every keystroke; a bounded debounce
            // prevents repeatedly materialising 5,000 table items mid-typing.
            _decodeFilterTimer.Tick += delegate
            {
                _decodeFilterTimer.Stop();
                if (!_analyzerClosed && DecodeList != null) RebuildDecodeTable();
            };
            // D-3 (his order: the stack is ALWAYS ON — put a protocol on some
            // inputs and it works, immediately, and keeps working; add another
            // beside it, it works beside it too): every option/pin/instance change
            // re-decodes after a 200 ms debounce. Attached HERE at the ctor's end,
            // after the initial values — never in the XAML (the R59b law).
            _autoDecodeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _autoDecodeTimer.Tick += delegate
            {
                _autoDecodeTimer.Stop();
                if (_gateStart != null && _liveRunning && (_gate == null || !_gate.Started)
                    && _displayIgnore.IsEmpty) return; // Skip still needs a decode to mask raw chart spans
                if (_capture == null && !_liveRunning) return;
                if (_decodeInFlight) { _decodeRefreshRequested = true; return; }
                if (_liveRunning && _liveClock.ElapsedMilliseconds < _liveDecodeNextAllowedMs)
                {
                    _liveDecodePending = true;
                    long delay = _liveDecodeNextAllowedMs - _liveClock.ElapsedMilliseconds;
                    _autoDecodeTimer.Interval = TimeSpan.FromMilliseconds(Math.Min(1000L, Math.Max(200L, delay)));
                    _autoDecodeTimer.Start();
                    return;
                }
                _autoDecodeTimer.Interval = TimeSpan.FromMilliseconds(200);
                // The worker returns asynchronously. Its *completed* pass,
                // not the few milliseconds spent launching it, owns the
                // duty gate and the visible rows (ApplyDecodePass).
                string summary = RunDecodersCore();
                if (summary != null) HintText.Text = summary;
            };
            // Page controls are already routed through OnPageSetting* above;
            // those handlers harvest the instance and schedule one decode.
        }

        // ==================================================================
        // Capture
        // ==================================================================
        // ==================================================================
        // R181 (the free-SKU polish): the keyboard map — the scope's
        // guarded pattern, LA edition. Space = Capture, D = Decode,
        // F = focus the pattern search. The text-entry guard first: a
        // focused box owns its keys (typing a baud rate must never
        // fire a capture).
        // ==================================================================
        // =================================================================
        // R157 — the record navigator + deep records
        // =================================================================

        /// <summary>R158: the window's own statistics. A cumulative edge
        /// count at 1/4096 of the record gives O(1) answers while dragging
        /// the glass, even on 5 M samples; the resolution is named rather
        /// than hidden (a bucket = 1/4096 of the record).</summary>
        private void BuildWindowIndex(uint[] words)
        {
            long gen = System.Threading.Interlocked.Increment(ref _windowIndexGeneration);
            _edgeCumulative = null;
            _edgeBuckets = 0;
            if (words == null || words.Length < 2) return;
            uint mask = ActiveLaneMask32();
            int segLength = _rawSegmentLength;
            int segOffset = _rawSegmentOffset;
            int[] segStarts = _rawSegmentStarts == null ? null : (int[])_rawSegmentStarts.Clone();
            if (words.Length <= 200000)
            {
                int b;
                _edgeCumulative = ComputeWindowIndex(words, mask, segLength, segOffset, segStarts, out b);
                _edgeBuckets = b;
                return;
            }
            System.Threading.Tasks.Task.Run(() =>
            {
                int b;
                int[] cumulative = ComputeWindowIndex(words, mask, segLength, segOffset, segStarts, out b);
                return new KeyValuePair<int[], int>(cumulative, b);
            }).ContinueWith(t =>
            {
                if (t.IsFaulted || t.IsCanceled || _analyzerClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_analyzerClosed
                        || System.Threading.Interlocked.Read(ref _windowIndexGeneration) != gen
                        || _capture == null || !object.ReferenceEquals(_capture.Words, words))
                        return;
                    _edgeCumulative = t.Result.Key;
                    _edgeBuckets = t.Result.Value;
                    UpdateWindowStats();
                }));
            });
        }

        private static int[] ComputeWindowIndex(uint[] words, uint mask, int segLength, int segOffset,
            int[] segStarts, out int buckets)
        {
            buckets = Math.Min(4096, words.Length);
            var cumulative = new int[buckets + 1];
            int[] seams = LogicFilter.BuildSeamIndexArray(words.Length, segLength, segOffset, segStarts);
            int seamCur = 0;
            uint previous = words[0] & mask;
            int count = 0;
            int n = words.Length;
            int bucket = 0;
            int bucketEnd = (int)((1L * n + buckets - 1) / buckets);
            for (int i = 1; i < n; i++)
            {
                while (i >= bucketEnd && bucket + 1 < buckets)
                {
                    cumulative[bucket + 1] = count;
                    bucket++;
                    bucketEnd = (int)(((long)(bucket + 1) * n + buckets - 1) / buckets);
                }
                uint here = words[i] & mask;
                if (seamCur < seams.Length && i == seams[seamCur])
                {
                    seamCur++;
                    previous = here;
                    cumulative[bucket + 1] = count;
                    continue;
                }
                if (here != previous)
                {
                    count++;
                    previous = here;
                }
                cumulative[bucket + 1] = count;
            }
            for (int i = 1; i <= buckets; i++)
            {
                if (cumulative[i] < cumulative[i - 1]) cumulative[i] = cumulative[i - 1];
            }
            return cumulative;
        }

        /// <summary>The visible window's numbers, refreshed with the glass.</summary>
        private void UpdateWindowStats()
        {
            if (WindowStats == null || _capture == null) return;
            double from, to;
            if (!LaneChart.TryGetViewWindow(out from, out to) || to <= from) { WindowStats.Text = ""; return; }
            double span = to - from;
            double samples = span * _capture.SampleRateHz;
            string edges = "—";
            string rate = "";
            if (_edgeCumulative != null && _edgeBuckets > 0)
            {
                double record = _capture.SampleCount / _capture.SampleRateHz;
                int lo = (int)Math.Floor(from / record * _edgeBuckets);
                int hi = (int)Math.Ceiling(to / record * _edgeBuckets);
                lo = Math.Max(0, Math.Min(_edgeBuckets, lo));
                hi = Math.Max(lo, Math.Min(_edgeBuckets, hi));
                int count = _edgeCumulative[hi] - _edgeCumulative[lo];
                edges = count.ToString("N0", CultureInfo.InvariantCulture);
                // V2 LA audit (m1): a view narrower than one bucket reports
                // the WHOLE bucket's edges (floor/ceil at the view edges) —
                // previously presented as an exact count. Say so.
                double recordSeconds = _capture.SampleCount / _capture.SampleRateHz;
                if (_edgeBuckets > 0 && span < recordSeconds / _edgeBuckets)
                {
                    long bucketSamples = (long)Math.Round((double)_capture.SampleCount / _edgeBuckets);
                    edges += " (\u00b1 1 bucket \u2248 " + bucketSamples.ToString("N0", CultureInfo.InvariantCulture) + " samples)";
                }
                if (span > 0)
                {
                    rate = " · " + (count / span).ToString("N0", CultureInfo.InvariantCulture) + " edges/s";
                }
            }
            WindowStats.Text = "window " + FormatSeconds(span) + " · "
                + samples.ToString("N0", CultureInfo.InvariantCulture) + " samples · "
                + edges + " lane edges" + rate;
        }

        /// <summary>The whole capture lands in the navigator: its span and
        /// a transition-density profile, one bucket per pixel column (a few
        /// thousand ints — a 5 M-sample record costs kilobytes here, the
        /// samples themselves stay in the chart's own store).</summary>
        // ---- R682d (B17 / B18): the two edge engines, in the product -------
        // R681 built LogicEdgeStore and LogicEdgePyramid, proved them
        // against oracles and left them with no caller. That is exactly
        // why both rows stayed open, in the book's own words: an engine
        // with no product consumer is not a shipped feature. Here they
        // run on the product's own words.
        //
        // ONCE PER RECORD, never per frame. Append is O(samples) and the
        // pyramid is O(edges) -- the same order as the density profile
        // this method already computes over the same array -- but it
        // would be real work at 30 Hz on the live tail, so it is not
        // wired there. B17 asks for the store "without removing
        // acquisition": this reads the words the navigator was handed and
        // writes nothing any capture path can see.
        private readonly LogicEdgeStore _edgeStore = new LogicEdgeStore();
        private readonly LogicEdgePyramid _edgePyramid = new LogicEdgePyramid();
        private bool _navProfileFromPyramidR682e;

        /// <summary>R705m (C1): which publish the deferred census belongs to.
        /// Bumped by every publish; the callback compares and gives up if it
        /// has been superseded.</summary>
        private long _navCensusGenerationR705m;
        private long _windowIndexGeneration;
        private long _laneStatsGeneration;

        /// <summary>R705m (C1): the exact array the last navigator publish
        /// was given. The deferred census checks REFERENCE identity against
        /// it, so a second publish of a different array with the same length
        /// -- the case a length comparison would wave through -- still
        /// cancels the stale callback.</summary>
        private uint[] _lastNavWordsR705m;

        /// <summary>
        /// R682d: what the store and the pyramid saw in this record, as the
        /// navigator header's own tail. Reporting the ratio is the point of
        /// B17 -- a compression claim nobody can read is a claim nobody can
        /// contradict -- and the lane cross-check is what makes the store
        /// trustworthy rather than merely present: it recounts, from the
        /// varint stream alone, the per-lane edge totals the lane column is
        /// already showing, and says so out loud when they differ.
        /// </summary>
        private string BuildEdgeStoreCensusR682d(uint[] words)
        {
            if (words == null || words.Length < 2) return string.Empty;
            // Rebase the compressed store at each DMA seam. A change between
            // bursts is unknown time, never a measured edge or short pulse.
            int[] seams = LogicFilter.BuildSeamIndexArray(words.Length, _rawSegmentLength,
                _rawSegmentOffset, _rawSegmentStarts);
            try
            {
                _edgeStore.Reset();
                _edgeStore.AppendSegmented(words, seams);
                // R696 (LA storage audit M2): counts only. The pyramid's
                // high/low masks are read by RenderLane, High and Low, and
                // none of the three has a caller in the product -- the
                // renderer they exist for was never wired up. DensityProfile,
                // the one consumer there is, reads the counts alone.
                //
                // They are also the expensive half: PaintRun ORs two words
                // into every bucket of every constant run, O(buckets x runs)
                // rather than O(edges). Transcribed to C over the audit's own
                // geometry, skipping them takes the build from 47.45 ms to
                // 18.87 ms at 5 M samples and 90 % edge density -- 2.52x --
                // and halves the pyramid's allocation, on a path that runs
                // on the UI thread for every publish.
                _edgePyramid.BuildCounts(_edgeStore);

                // R682e (B-2): the edge FIFO, fed by the product. The
                // scheduler's queue is bounded on purpose -- the board's
                // is -- so a record with more edges than it holds makes
                // DroppedEdges climb, and that number is reported rather
                // than inferred from decode rows that quietly went
                // missing. Enqueue-only here: the slots are admitted by
                // the decode bar, and pumping edges into an engine that
                // does not exist on this side would be theatre.
                LogicEdgeFifo fifo = _decodeScheduler.Fifo;
                fifo.Clear();
                // §2.8 per-record accounting WITHOUT zeroing anything: the
                // mirror pins that nothing assigns zero to the drop counter
                // (a loss that disappears did not happen), so the published
                // record reports the delta from this baseline instead.
                _recordDropsBaseR2_8 = fifo.DroppedEdges;
                // R695b (LA storage audit M1): offer EVERY edge. The `break`
                // that used to sit here left DroppedEdges at 1 no matter how
                // much was refused -- a 5 M-sample record at 90 % density has
                // 4 501 477 edges, the queue takes 1 360, and the status line
                // read "DROPPED 1 edges" while 4 500 117 went unoffered. That
                // is the exact opposite of the stated purpose three lines up:
                // the number is meant to be reported rather than inferred.
                //
                // This project's own oracle already says so --
                // tools/mirrors/mirror_r681_edge_engine.py offers 25 edges to
                // a 10-deep FIFO and asserts accepted == 10, dropped == 15.
                // The mirror models the FIFO in isolation, so the product's
                // `break` sat outside its coverage.
                //
                // R701 (LA storage audit C1): the walk now STOPS at the
                // first refusal and states the remainder as one number.
                //
                // R695b's sentence above -- "once the queue is full
                // TryEnqueue is a compare and an increment ... it does not
                // add a scan" -- was true about TryEnqueue and wrong about
                // the loop. ReadEdges() is not a free iteration over a
                // materialised array: it is a varint DECODER, two varints
                // and an allocation-free yield per edge, over the pages the
                // store just packed. A 5 M-sample record at 90 % density has
                // 4 501 477 edges and the queue holds 1 360, so the shipped
                // loop decoded 4 500 117 edges -- on the UI thread, inside a
                // synchronous publish -- in order to add 4 500 117 to one
                // counter. Transcribed to C over the same varint format that
                // is 34.4 ms; stopping early is 0.010 ms, the same numbers.
                //
                // The honesty R695b bought is kept exactly. Clear() leaves
                // DroppedEdges alone and a full queue never empties here, so
                // every edge after the first refusal would have been refused
                // too; CountRefused records precisely the ones not offered.
                // The ring contents, AcceptedEdges, PeakCount and
                // DroppedEdges all end identical -- the FIFO cannot tell the
                // difference, which is why it is allowed to be told.
                long acceptedHere = 0;
                bool queueRefused = false;
                foreach (LogicEdge edge in _edgeStore.ReadEdges())
                {
                    if (fifo.TryEnqueue(edge))   // refusals are counted inside
                    {
                        acceptedHere++;
                        continue;
                    }
                    queueRefused = true;   // TryEnqueue already counted THIS one
                    break;
                }
                if (queueRefused)
                {
                    long unoffered = _edgeStore.EdgeCount - acceptedHere - 1;
                    if (unoffered > 0) fifo.CountRefused(unoffered);
                }

                // Both the filter and compressed store now exclude DMA
                // seams; lane totals can be cross-checked on segmented input.
                string agreement = string.Empty;
                if (_lastLaneEdgeCounts != null)
                {
                    int disagreed = -1;
                    for (int lane = 0; lane < _lastLaneEdgeCounts.Length && lane < 32; lane++)
                    {
                        if (_edgeStore.LaneEdges(lane) != _lastLaneEdgeCounts[lane])
                        {
                            disagreed = lane;
                            break;
                        }
                    }
                    agreement = disagreed < 0
                        ? " · lane counts agree"
                        : " · LANE " + disagreed.ToString(CultureInfo.InvariantCulture)
                          + " DISAGREES WITH THE STORE";
                }

                double ratio = _edgeStore.CompressionRatio;
                double pool = _edgeStore.PoolHitRate;
                return
                    " · edge store " + _edgeStore.EdgeCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " edges, " + (_edgeStore.BytesStored / 1024L).ToString("N0", CultureInfo.InvariantCulture)
                    + " KiB vs " + (_edgeStore.RawEquivalentBytes / 1024L).ToString("N0", CultureInfo.InvariantCulture)
                    + " KiB raw"
                    + (double.IsNaN(ratio) ? "" : " (" + ratio.ToString("0.0", CultureInfo.InvariantCulture) + "x)")
                    + (double.IsNaN(pool) ? "" : " · page pool " + (pool * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%")
                    + " · pyramid " + _edgePyramid.Levels.ToString(CultureInfo.InvariantCulture)
                    + " levels"
                    + agreement;
            }
            catch (Exception)
            {
                // A diagnostic may never be the reason a capture fails to
                // display -- the rule every shadow computation here runs
                // under.
                return string.Empty;
            }
        }

        private void PublishRecordToNavigator(uint[] words, double recordRateHz)
        {
            if (RecordNav == null) return;
            if (words == null || words.Length == 0)
            {
                RecordNav.SetRecord(0, null);
                return;
            }
            // R705m (LA storage audit C1): the census does NOT run here
            // any more, and the first profile is the per-sample fold.
            //
            // C1: "The whole record is re-walked ~20x on the UI thread
            // inside one synchronous publish ... during that window
            // nothing repaints and no input is handled", with the fix
            // "move the census off the publish path entirely (it is a
            // status string)". R682e had answered that it could not move,
            // because "the census builds the store and the pyramid, and
            // the profile below may be rendered FROM that pyramid, so it
            // has to run first".
            //
            // That answer was true and still made the wrong trade. Timed
            // at the audit's own geometry -- 5 M samples, 90 % edge
            // density, optimised C -- building the store and the pyramid
            // costs 190.1 ms, and the per-sample fold that renders the
            // SAME picture without them costs 10.5 ms. The pyramid is
            // 18.1x the thing it exists to replace. It earns that back
            // across repeated renders, but PublishRecordToNavigator has
            // exactly one caller and the pyramid has no reader outside
            // this method, so on a publish it was built once, read once,
            // and never consulted again.
            //
            // So the order is inverted rather than the structure thrown
            // away: paint from the fold now, build the store and the
            // pyramid at Background priority once the frame is up, then
            // re-render the bars from the pyramid and append the census.
            // The user gets the navigator 190 ms sooner, R682e's pyramid
            // path stays live and is still what finally draws the bars,
            // and the census is a diagnostic again -- which is all §11.1
            // ever asked for.
            //
            // The store and the pyramid are emptied first. The gate below
            // admits the pyramid when _edgePyramid.Samples == words.Length,
            // and a stale pyramid from a PREVIOUS record of the same
            // length would satisfy it; an empty store makes Samples 0, so
            // it cannot.
            _edgeStore.Reset();
            _edgePyramid.Invalidate();
            _lastNavWordsR705m = words;
            _navProfileFromPyramidR682e = false;
            int columns = RecordNav.ActualWidth > 8
                ? (int)Math.Max(64, Math.Min(4096, RecordNav.ActualWidth))
                : 1024;
            // R705m: the pyramid gate that used to stand here has moved
            // into ScheduleEdgeStoreCensusR705m, together with R688's
            // aligned fallback and R682e's reasoning about when the two
            // definitions may diverge. It is NOT deleted and it is still
            // what finally draws the bars; it simply draws them after the
            // frame is up. Leaving a copy here would have been dead code:
            // the store is empty two lines above, so Samples is 0 and the
            // gate could never open on this pass.
            //
            // What renders first is the per-sample fold -- the exact
            // definition the pyramid paths are measured against, and at
            // 10.5 ms against 190.1 ms the cheapest way to get a correct
            // picture in front of the user.
            uint laneMask = ActiveLaneMask32();
            int[] profile = RecordNavigator.DensityProfile(
                words, ChannelCatalog.DigitalInputCount, columns,
                _rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts, laneMask);
            RecordNav.SetRecord(words.Length / recordRateHz, profile);
            RecordNav.SetView(0, words.Length / recordRateHz);
            // V2 LA audit (m7): the old header printed the duration in raw
            // milliseconds for any length — a 40 M-sample record at 1 MS/s
            // read "40000000 ms". Scale the unit to the duration.
            double totalSeconds = words.Length / recordRateHz;
            string durationText = totalSeconds < 1.0
                ? (totalSeconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms"
                : totalSeconds < 120.0
                    ? totalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s"
                    : totalSeconds < 7200.0
                        ? (totalSeconds / 60.0).ToString("0.##", CultureInfo.InvariantCulture) + " min"
                        : (totalSeconds / 3600.0).ToString("0.##", CultureInfo.InvariantCulture) + " h";
            string headerPrefix = "RECORD NAVIGATOR — " + words.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples · " + durationText
                + " · the whole record, drag to move / edges to zoom / double-click to fit";
            if (RecordNavHeader != null)
            {
                RecordNavHeader.Text = headerPrefix;
            }
            ScheduleEdgeStoreCensusR705m(words, recordRateHz, columns, headerPrefix);
        }

        /// <summary>R705m (C1): build the edge store and the pyramid AFTER
        /// the navigator is on screen, then let them redraw the bars and
        /// report themselves.
        ///
        /// Background priority is the point: WPF runs Render and Input
        /// before it, so the frame this publish produced is presented and
        /// the window answers the mouse before any of this starts. The
        /// work is identical to what used to run inline -- same store,
        /// same pyramid, same census text -- it simply stops being the
        /// reason the window is frozen.
        ///
        /// _navCensusGenerationR705m is why a superseded publish cannot
        /// stamp its census onto the record that replaced it. Every
        /// publish takes the next number; the callback re-reads it and
        /// returns if it is no longer the one it was queued for. Without
        /// that, loading two captures quickly would leave the second
        /// record wearing the first record's edge counts.</summary>
        private void ScheduleEdgeStoreCensusR705m(uint[] words, double recordRateHz,
            int columns, string headerPrefix)
        {
            long generation = unchecked(++_navCensusGenerationR705m);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_analyzerClosed) return;
                if (generation != _navCensusGenerationR705m) return;
                if (RecordNav == null || words == null || words.Length == 0) return;
                if (!object.ReferenceEquals(words, _lastNavWordsR705m))
                {
                    // The audit (L5 §2.6): this used to return with no trace,
                    // so the census could go missing with no explanation.
                    if (RecordNavHeader != null)
                        RecordNavHeader.Text = headerPrefix + " · census skipped: record replaced";
                    return;
                }

                string census = BuildEdgeStoreCensusR682d(words);

                // R682e's renderer, now running where it costs nothing: the
                // bars are redrawn from the pyramid that was just built, so
                // that path is still the one the user ends up looking at.
                uint laneMask = ActiveLaneMask32();
                uint allLanes = ChannelCatalog.DigitalInputCount >= 32
                    ? uint.MaxValue
                    : ((1u << ChannelCatalog.DigitalInputCount) - 1u);
                // "Single segment" means NO SEAMS anywhere in the record —
                // an EMPTY segmentStarts array suppresses the derived chunk
                // seams by contract (BuildSeamIndexArray returns nothing),
                // while a NULL starts with segmentLength > 1 derives them.
                // The old gate demanded _rawSegmentStarts == null &&
                // _rawSegmentLength == 0, which never holds for a frozen
                // live record (StopLive sets _rawSegmentLength = _liveChunk),
                // so the pyramid was built, never consumed, and the bars
                // always stayed on the per-sample fold.
                int seamCount = LogicFilter.BuildSeamIndexArray(
                    words.Length, _rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts).Length;
                if (seamCount == 0
                    && (laneMask & allLanes) == allLanes
                    && _edgePyramid.Samples == words.Length)
                {
                    int alignedColumns;
                    long alignedSpan;
                    int[] fromPyramid = _edgePyramid.DensityProfile(columns)
                        ?? _edgePyramid.DensityProfileAligned(columns, out alignedColumns, out alignedSpan);
                    if (fromPyramid != null)
                    {
                        _navProfileFromPyramidR682e = true;
                        RecordNav.SetRecord(words.Length / recordRateHz, fromPyramid);
                        RecordNav.SetView(0, words.Length / recordRateHz);
                    }
                }

                if (RecordNavHeader != null)
                {
                    RecordNavHeader.Text = headerPrefix
                        + census
                        + (_navProfileFromPyramidR682e
                            ? " · bars rendered from the pyramid ("
                              + _edgePyramid.BucketReads.ToString("N0", CultureInfo.InvariantCulture)
                              + " bucket reads, not " + words.Length.ToString("N0", CultureInfo.InvariantCulture)
                              + " samples)"
                            : string.Empty);
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>R174.2: the Lanes page — one row per lane with its MCU pin,
        /// its enable tick and its own glitch width. Built in code (the
        /// trigger strip's idiom) so the pin names have ONE source
        /// (LanePinName) instead of a copy in XAML.</summary>
        private void BuildLaneSetup()
        {
            if (LaneSetupList == null) return;
            LaneSetupList.Children.Clear();
            _laneSetupSilent = true;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int hwLanes = LogicLaws.DetectedBoardLanes(caps);
            int activeLimit = EffectiveActiveLanes();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (lane == 0)
                {
                    LaneSetupList.Children.Add(LaneGroupHeader(
                        LogicLaws.IsStm32BoardProfile(caps)
                            ? "PORT H (7 PINS) \u2014 PH8, PH9, PH11..PH15 (D0..D6) \u00b7 1-Byte Atomic GPIOH->IDR[15:8] DMA \u00b7 0 ns Skew \u00b7 65,504 pts"
                            : ("DETECTED DIGITAL INPUTS (" + hwLanes.ToString(CultureInfo.InvariantCulture) + " LANES)")));
                }
                if (lane == activeLimit)
                {
                    LaneSetupList.Children.Add(LaneGroupHeader(
                        activeLimit < hwLanes
                            ? "NOT PRESENT IN THIS CAPTURE \u2014 additional board inputs remain unavailable here"
                            : "UNAVAILABLE ON THE CURRENT BOARD PROFILE \u2014 stored wider words are retained"));
                }
                bool laneAvailable = lane < activeLimit;
                // Preserve the user's ticks when merely refreshing capabilities.
                // A newly available lane starts on; a formerly unavailable one
                // cannot carry an enabled tick into the current profile.
                CheckBox oldTick = _laneEnable[lane];
                bool laneChecked = laneAvailable && (oldTick == null
                    || !oldTick.IsEnabled || oldTick.IsChecked == true);
                var row = new WrapPanel { Margin = new Thickness(0, 1, 0, 1) };
                var tick = new CheckBox
                {
                    IsChecked = laneChecked,
                    IsEnabled = laneAvailable,
                    MinWidth = 18,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = laneAvailable
                        ? "Read this lane: it is painted, decoded and its statistics counted."
                        : (_offlineCaptureLaneCount > 0 && lane < hwLanes
                            ? "This lane is not present in the loaded file; board capabilities return on Capture or Live."
                            : "Unavailable on the current board profile; a wider capture does not enable it.")
                };
                _laneEnable[lane] = tick;
                _laneOn[lane] = laneChecked;
                tick.Checked += OnLaneEnableChanged;
                tick.Unchecked += OnLaneEnableChanged;
                row.Children.Add(tick);
                var name = new TextBlock
                {
                    Text = ActiveBoardLaneName(lane),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    MinWidth = 150,
                    Margin = new Thickness(2, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = TryFindResource(laneAvailable ? "Brush.Text" : "Brush.TextDim") as System.Windows.Media.Brush
                };
                _laneNameText[lane] = name;
                row.Children.Add(name);
                if (lane < ChannelCatalog.DigitalInputCount)
                {
                    var box = new TextBox
                    {
                        Text = _laneFilter[lane] != null ? _laneFilter[lane].Text : "0",
                        MinWidth = 58,
                        FontSize = 11,
                        IsEnabled = laneAvailable,
                        Visibility = laneAvailable ? Visibility.Visible : Visibility.Collapsed,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Smallest pulse this lane believes, in µs. 0 = no filter (the default). A narrower pulse is noise: it is absorbed and the drawn line stays continuous."
                    };
                    _laneFilter[lane] = box;
                    box.TextChanged += OnLaneFilterChanged;
                    row.Children.Add(box);
                    if (laneAvailable)
                    {
                        row.Children.Add(new TextBlock
                        {
                            Text = " \u00b5s",
                            FontSize = 10,
                            Margin = new Thickness(3, 0, 8, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush
                        });
                    }
                    bool pullSupported = caps != null && caps.SupportsLaPullConfig;
                    if (!laneAvailable || !pullSupported)
                    {
                        _lanePullModes[lane] = LogicPullMode.Floating;
                    }
                    var pullCombo = new ComboBox
                    {
                        Width = 70,
                        Height = 22,
                        FontSize = 10,
                        Margin = new Thickness(0, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = laneAvailable && pullSupported,
                        Visibility = laneAvailable ? Visibility.Visible : Visibility.Collapsed,
                        ToolTip = !pullSupported
                            ? "Hardware GPIO PUPDR pull bias requires firmware GET_INFO TLV 0x63; pins remain Floating (Hi-Z)."
                            : "Hardware GPIO PUPDR input bias (~40 k\u03a9): Float (Hi-Z), Pull-Up (open-drain/I2C/UART), or Pull-Dn."
                    };
                    pullCombo.Items.Add(new ComboBoxItem { Content = "Float", Tag = LogicPullMode.Floating });
                    pullCombo.Items.Add(new ComboBoxItem { Content = "Pull-Up", Tag = LogicPullMode.PullUp });
                    pullCombo.Items.Add(new ComboBoxItem { Content = "Pull-Dn", Tag = LogicPullMode.PullDown });
                    int modeIdx = _lanePullModes[lane] == LogicPullMode.PullUp ? 1
                        : (_lanePullModes[lane] == LogicPullMode.PullDown ? 2 : 0);
                    pullCombo.SelectedIndex = pullSupported ? modeIdx : 0;
                    int capturedLane = lane;
                    pullCombo.SelectionChanged += delegate
                    {
                        if (_laneSetupSilent) return;
                        int idx = _lanePull[capturedLane] != null ? _lanePull[capturedLane].SelectedIndex : 0;
                        _lanePullModes[capturedLane] = idx == 1 ? LogicPullMode.PullUp
                            : (idx == 2 ? LogicPullMode.PullDown : LogicPullMode.Floating);
                        QueueLiveHardwareConfigIfRunning();
                    };
                    _lanePull[lane] = pullCombo;
                    row.Children.Add(pullCombo);
                    var edges = new TextBlock
                    {
                        Text = "",
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 10,
                        Visibility = laneAvailable ? Visibility.Visible : Visibility.Collapsed,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush
                    };
                    _laneEdgeText[lane] = edges;
                    row.Children.Add(edges);
                }
                LaneSetupList.Children.Add(row);
            }
            _laneSetupSilent = false;
            UpdateLaneFilterText();
            UpdateHardwareAdvisories();
        }

        private uint ActivePullConfig32()
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            if (caps != null && !caps.SupportsLaPullConfig) return 0u;
            return LogicBlock.PackPullConfig(_lanePullModes);
        }

        private void QueueLiveHardwareConfigIfRunning()
        {
            if (!_liveRunning) return;
            ushort mask = ActiveLaneMask16();
            if (mask == 0)
            {
                lock (_liveHardwareCfgGate) { _liveHardwareCfgDirty = false; }
                StopLive(true);
                HintText.Text = "Live stopped: enable at least one lane before capturing.";
                return;
            }
            uint pullCfg = ActivePullConfig32();
            lock (_liveHardwareCfgGate)
            {
                _liveHardwareMask = mask;
                _liveHardwarePullCfg = pullCfg;
                _liveHardwareCfgDirty = true;
            }
        }

        private void OnPullAllFloat(object sender, RoutedEventArgs e)
        {
            SetAllActiveLanesPull(LogicPullMode.Floating);
        }

        private void OnPullAllUp(object sender, RoutedEventArgs e)
        {
            SetAllActiveLanesPull(LogicPullMode.PullUp);
        }

        private void OnPullAllDown(object sender, RoutedEventArgs e)
        {
            SetAllActiveLanesPull(LogicPullMode.PullDown);
        }

        private void SetAllActiveLanesPull(LogicPullMode mode)
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            bool pullSupported = caps != null && caps.SupportsLaPullConfig;
            if (!pullSupported && mode != LogicPullMode.Floating)
            {
                HintText.Text = "Hardware GPIO pull-up/pull-down requires updated firmware (GET_INFO TLV 0x63); pins remain Floating.";
                return;
            }
            int activeLimit = EffectiveActiveLanes();
            int selIdx = mode == LogicPullMode.PullUp ? 1 : (mode == LogicPullMode.PullDown ? 2 : 0);
            _laneSetupSilent = true;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                _lanePullModes[lane] = lane < activeLimit ? mode : LogicPullMode.Floating;
                if (_lanePull[lane] != null)
                {
                    _lanePull[lane].SelectedIndex = lane < activeLimit && pullSupported ? selIdx : 0;
                }
            }
            _laneSetupSilent = false;
            QueueLiveHardwareConfigIfRunning();
            UpdateHardwareAdvisories();
        }

        private void UpdateHardwareAdvisories()
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            bool hasVref = caps != null && caps.HasMeasuredVref;
            double vdd = hasVref ? caps.MeasuredVrefVolts : 3.30;
            double vil = 0.30 * vdd;
            double vih = 0.70 * vdd;
            bool pullSupported = caps != null && caps.SupportsLaPullConfig;

            if (PullAllFloatButton != null) PullAllFloatButton.IsEnabled = true;
            if (PullAllUpButton != null) PullAllUpButton.IsEnabled = pullSupported;
            if (PullAllDownButton != null) PullAllDownButton.IsEnabled = pullSupported;

            if (BoardLaThresholdText != null)
            {
                BoardLaThresholdText.Text = string.Format(CultureInfo.InvariantCulture,
                    "CMOS threshold (VDD = {0:F2} V {1}): VIL \u2264 {2:F2} V \u00b7 VIH \u2265 {3:F2} V \u00b7 Pull bias: {4}",
                    vdd,
                    hasVref ? "via VREFINT" : "nominal",
                    vil,
                    vih,
                    pullSupported ? "Hardware PUPDR (~40 k\u03a9)" : "Floating only (firmware < TLV 0x63)");
            }
            if (BoardLaHardwareAdvisoryText != null)
            {
                bool mp = IsMaxPerfActive();
                BoardLaHardwareAdvisoryText.Text = mp
                    ? "MAX-PERF 48M ACTIVE: PA4/PA5 DAC, TIM5/PWM & ADC/MSO held down on STM32H743; PH10 excluded (TIM5_CH1 PWM)."
                    : "Pin/bus notes: PH10 excluded (TIM5_CH1 PWM reserved) \u00b7 Live ADC+LA caps LA burst slice to 800 \u00b5s \u00b7 Max-Perf 48 MS/s holds DAC/PWM/ADC/MSO.";
            }
        }

        private bool IsLaneStatsTabActive()
        {
            return DecodePanel != null && DecodePanel.Visibility == Visibility.Visible
                && DecodeResultsTabs != null && DecodeResultsTabs.SelectedIndex == 3;
        }

        private void OnDecodeResultsTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DecodeResultsTabs == null || !ReferenceEquals(e.OriginalSource, DecodeResultsTabs)) return;
            if (DecodeResultsTabs.SelectedIndex == 3)
            {
                FillLaneStatistics();
            }
        }

        /// <summary>R174.4: one header per port group on the Lanes page.</summary>
        private TextBlock LaneGroupHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 9.5,
                Margin = new Thickness(0, 8, 0, 3),
                Foreground = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush
            };
        }

        /// <summary>Which lanes the chart draws: the tick AND the board's
        /// census. A lane that is off keeps its place in the rail (dimmed),
        /// so the picture never renumbers under the user.</summary>
        private bool[] LaneVisibility()
        {
            int activeLimit = EffectiveActiveLanes();
            var map = new bool[ChannelCatalog.DigitalInputCount];
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                map[lane] = _laneOn[lane] && lane < activeLimit;
            }
            return map;
        }

        private void UpdateLaneEdgeCounts(uint[] words)
        {
            UpdateLaneEdgeCounts(words, 0, 0, null);
        }

        private void UpdateLaneEdgeCounts(uint[] words, int segLen, int segOff, int[] segStarts,
            int? filterRateHz = null)
        {
            if (words == null) return;
            // R180 / R182: 1-pass seam-aware bitwise XOR across all 16 lanes without per-tick allocation.
            LogicFilter.EdgesOfAll(
                words, ChannelCatalog.DigitalInputCount, segLen, segOff, segStarts, _edgeCountScratch);
            // R180-fix: the live-tail quality snapshot reuses this scratch for its
            // own 4096-sample count, so storing the shared array here made the
            // "store vs tail" cross-check compare the store against itself.
            // Publish a copy instead — 16 ints, once per publish, never per tick.
            _lastLaneEdgeCounts = (int[])_edgeCountScratch.Clone();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneEdgeText[lane] == null) continue;
                int c = lane < _edgeCountScratch.Length ? _edgeCountScratch[lane] : 0;
                _laneEdgeText[lane].Text = _laneOn[lane]
                    ? c.ToString("N0", CultureInfo.InvariantCulture) + " edges"
                    : "off";
            }
            UpdateLaneFilterText(filterRateHz);
        }

        /// <summary>The current board/capture label, shared by controls and stats.</summary>
        private string LanePinName(int lane)
        {
            return ActiveBoardLaneName(lane);
        }

        private Enf.OcsFFT.Core.Devices.DeviceCapabilities CurrentBoardCapabilities()
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            return board != null ? board.Capabilities : null;
        }

        private int EffectiveActiveLanes()
        {
            return LogicLaws.AvailableBoardLanes(CurrentBoardCapabilities(), _offlineCaptureLaneCount);
        }

        private string ActiveBoardLaneName(int lane)
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            return LogicLaws.BoardLaneName(caps, lane, _offlineCaptureLaneCount);
        }

        private void OnSyncBoardLaCaps(object sender, RoutedEventArgs e)
        {
            SyncHardwareLaCapabilities();
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            if (HintText != null)
            {
                HintText.Text = LogicLaws.DescribeBoardLaCapability(caps);
            }
        }

        private void SyncHardwareLaCapabilities()
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int supportedGroups = LogicLaws.DetectedBoardGroups(caps);
            int activeLimit = EffectiveActiveLanes();
            bool hasPortD = (supportedGroups & LogicLaws.GroupD) != 0;
            // No other board's descriptor specifies a lane-to-group map,
            // including devices narrower than the legacy 13-lane mapping.
            bool unknownGroupTopology = !LogicLaws.IsStm32BoardProfile(caps);

            if (BoardLaCapabilityBadge != null)
            {
                BoardLaCapabilityBadge.Text = LogicLaws.DescribeBoardLaCapability(caps);
            }
            if (LaneAllOnButton != null)
            {
                LaneAllOnButton.Content = "All " + activeLimit.ToString(CultureInfo.InvariantCulture) + " On";
            }
            if (PortHOnlyButton != null)
            {
                PortHOnlyButton.Content = unknownGroupTopology ? "D0..D6" : "Port H (7p)";
                PortHOnlyButton.ToolTip = unknownGroupTopology
                    ? "Enable available lanes D0..D6; the board does not report their group mapping."
                    : "Enable D0..D6 on PH8, PH9, PH11..PH15.";
            }
            if (PortDOnlyButton != null)
            {
                PortDOnlyButton.Visibility = hasPortD && !unknownGroupTopology ? Visibility.Visible : Visibility.Collapsed;
            }
            if (QuickPortModeCombo != null)
            {
                _quickPortGuard = true;
                try
                {
                    QuickPortModeCombo.IsEnabled = hasPortD && !unknownGroupTopology;
                    if (QuickPortModeCombo.Items.Count >= 4)
                    {
                        var itemAuto = QuickPortModeCombo.Items[0] as ComboBoxItem;
                        if (itemAuto != null)
                            itemAuto.Content = unknownGroupTopology ? "All advertised groups"
                                : (hasPortD ? "Auto (enabled groups)" : "Port H Only (7p · PH8,9,11..15)");
                        var itemBoth = QuickPortModeCombo.Items[2] as ComboBoxItem;
                        var itemD = QuickPortModeCombo.Items[3] as ComboBoxItem;
                        if (itemBoth != null)
                        {
                            itemBoth.IsEnabled = hasPortD;
                            itemBoth.Content = "Both capture groups";
                            itemBoth.Visibility = hasPortD ? Visibility.Visible : Visibility.Collapsed;
                        }
                        if (itemD != null)
                        {
                            itemD.IsEnabled = hasPortD && !unknownGroupTopology;
                            itemD.Content = "Secondary group only";
                            itemD.Visibility = hasPortD && !unknownGroupTopology ? Visibility.Visible : Visibility.Collapsed;
                        }
                    }
                    if ((!hasPortD || unknownGroupTopology) && QuickPortModeCombo.SelectedIndex != 0)
                    {
                        QuickPortModeCombo.SelectedIndex = 0;
                    }
                }
                finally
                {
                    _quickPortGuard = false;
                }
            }
            if (GlitchTargetCombo != null && GlitchTargetCombo.Items.Count >= 3)
            {
                GlitchTargetCombo.IsEnabled = !unknownGroupTopology;
                var allGlitch = GlitchTargetCombo.Items[0] as ComboBoxItem;
                if (allGlitch != null)
                    allGlitch.Content = unknownGroupTopology ? "All available lanes" : "All Active Pins (Port H · 7p)";
                if (unknownGroupTopology && GlitchTargetCombo.SelectedIndex != 0)
                    GlitchTargetCombo.SelectedIndex = 0;
                var itemGlitchD = GlitchTargetCombo.Items[2] as ComboBoxItem;
                if (itemGlitchD != null)
                {
                    itemGlitchD.IsEnabled = hasPortD && !unknownGroupTopology;
                    itemGlitchD.Visibility = hasPortD && !unknownGroupTopology ? Visibility.Visible : Visibility.Collapsed;
                }
                if ((!hasPortD || unknownGroupTopology) && GlitchTargetCombo.SelectedIndex == 2)
                {
                    GlitchTargetCombo.SelectedIndex = 0;
                }
            }
            if (TriggerLanes != null)
            {
                for (int lane = 0; lane < LogicLaws.GroupLanes; lane++)
                {
                    if (_triggerQualifiers[lane] != null)
                    {
                        bool ok = lane < activeLimit;
                        _triggerQualifiers[lane].IsEnabled = ok;
                        _triggerQualifiers[lane].ToolTip = LanePinName(lane)
                            + " trigger qualifier: X = ignore, 0 = Low, 1 = High, ↑ = Rising, ↓ = Falling, ↕ = Either edge";
                        if (!ok && _triggerQualifiers[lane].SelectedIndex != 0)
                        {
                            _triggerQualifiers[lane].SelectedIndex = 0;
                        }
                    }
                }
            }
            BuildLaneSetup();
            ReadLaneSetup();
            _syncingLaneAnchor = true;
            try
            {
                UpdateLaneChoiceAvailability(LaneCombo, 0, true, false);
                if (_loadedUnavailableAnchor.HasValue && _loadedUnavailableAnchor.Value < activeLimit)
                    LaneCombo.SelectedIndex = _loadedUnavailableAnchor.Value;
            }
            finally { _syncingLaneAnchor = false; }
            foreach (ComboBox combo in _pinMapCombos.Values)
                UpdateLaneChoiceAvailability(combo, 1, false, false);
            foreach (MeasureCard card in _measureCards)
                UpdateLaneChoiceAvailability(card.LaneBox, 0, true, true);
            if (LaneChart != null)
            {
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    LaneChart.SetLaneName(lane, ActiveBoardLaneName(lane));
                }
                ApplyHardwarePortGroupsToRail();
                LaneChart.SetVisibleLanes(LaneVisibility());
            }
            UpdateDepthReadout();
        }

        // Keep indices stable for old session pin maps while making
        // unsupported entries unselectable. Stored decoder mappings are
        // retained, but decoding skips them until that lane is available.
        private void UpdateLaneChoiceAvailability(ComboBox combo, int offset,
            bool resetUnavailableSelection, bool showPinName)
        {
            if (combo == null) return;
            int limit = EffectiveActiveLanes();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount && lane + offset < combo.Items.Count; lane++)
            {
                ComboBoxItem item = combo.Items[lane + offset] as ComboBoxItem;
                if (item == null) continue;
                item.IsEnabled = lane < limit;
                item.ToolTip = ActiveBoardLaneName(lane);
                if (showPinName) item.Content = ActiveBoardLaneName(lane);
            }
            if (resetUnavailableSelection && combo.SelectedIndex >= offset
                && combo.SelectedIndex - offset >= limit)
            {
                combo.SelectedIndex = offset;
            }
        }

        private void ApplyHardwarePortGroupsToRail()
        {
            if (LaneChart == null) return;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int hwLanes = LogicLaws.DetectedBoardLanes(caps);
            int activeLimit = EffectiveActiveLanes();
            bool hasPortD = (LogicLaws.DetectedBoardGroups(caps) & LogicLaws.GroupD) != 0;
            Color portHColor = Color.FromRgb(0x38, 0xBD, 0xF8);
            Color portDColor = Color.FromRgb(0xF5, 0x9E, 0x0B);
            Color fpgaColor = Color.FromRgb(0x34, 0xD3, 0x99);
            Color ncColor = Color.FromRgb(0x6B, 0x72, 0x80);
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (lane >= activeLimit)
                {
                    LaneChart.SetLanePortGroup(lane, "NC", "Unavailable", ncColor,
                        lane < hwLanes
                            ? "This lane is not present in the loaded capture."
                            : "This lane is unavailable on the current board profile; wider stored words are retained.");
                }
                else if (!LogicLaws.IsStm32BoardProfile(caps))
                {
                    LaneChart.SetLanePortGroup(lane, "DIG", lane == 0 ? "DIG\u00b7"
                        + hwLanes.ToString(CultureInfo.InvariantCulture) : "DIG", fpgaColor,
                        "Detected digital input " + LogicLaws.BoardLaneName(caps, lane));
                }
                else if (lane < LogicLaws.GroupHLanes)
                {
                    LaneChart.SetLanePortGroup(lane, "H", lane == 0 ? "H\u00b77p" : "H", portHColor,
                        "Port H: PH8, PH9, PH11..PH15 (PH10 is PWM and is excluded).\n"
                        + "1-byte GPIOH->IDR[15:8] DMA; capacity 65,504 samples.");
                }
                else
                {
                    LaneChart.SetLanePortGroup(lane, hasPortD ? "D" : "DIG",
                        hasPortD ? "D" : "DIG", portDColor,
                        "Detected digital input " + LogicLaws.BoardLaneName(caps, lane));
                }
            }
        }

        private void OnLaneEnableChanged(object sender, RoutedEventArgs e)
        {
            if (_laneSetupSilent) return;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void OnLaneFilterChanged(object sender, TextChangedEventArgs e)
        {
            if (_laneSetupSilent) return;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void OnLaneAllOn(object sender, RoutedEventArgs e)
        {
            SetAllLanes(true);
        }

        private void OnLaneAllOff(object sender, RoutedEventArgs e)
        {
            SetAllLanes(false);
        }

        private void OnPortHOnlyOn(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(0, LogicLaws.GroupHLanes);
        }

        private void OnPortDOnlyOn(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(LogicLaws.GroupHLanes, LogicLaws.GroupLanes);
        }

        private void SetPortRangeLanes(int fromInclusive, int toExclusive)
        {
            int activeLimit = EffectiveActiveLanes();
            _laneSetupSilent = true;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                bool on = lane >= fromInclusive && lane < toExclusive && lane < activeLimit;
                if (_laneEnable[lane] != null) _laneEnable[lane].IsChecked = on;
            }
            _laneSetupSilent = false;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void OnOpenGlitchWorkspace(object sender, RoutedEventArgs e)
        {
            if (DecodePanel != null && DecodePanel.Visibility != Visibility.Visible)
            {
                SetDecodePanelOpen(true);   // F-41: panel AND column, never visibility alone
            }
            ApplyDockWorkspaceMode(1);
        }

        private void OnSelectDockModeDecode(object sender, RoutedEventArgs e)
        {
            ApplyDockWorkspaceMode(0);
        }

        private void OnSelectDockModeGlitch(object sender, RoutedEventArgs e)
        {
            ApplyDockWorkspaceMode(1);
        }

        private void OnSelectDockModeMeasure(object sender, RoutedEventArgs e)
        {
            ApplyDockWorkspaceMode(2);
        }

        private void ApplyDockWorkspaceMode(int mode)
        {
            _dockWorkspaceMode = mode;
            bool showProtocol = (mode == 0);
            Visibility protoVis = showProtocol ? Visibility.Visible : Visibility.Collapsed;
            if (DecodeAddRow != null) DecodeAddRow.Visibility = protoVis;
            if (DecodeTabsBorder != null) DecodeTabsBorder.Visibility = protoVis;
            if (DecoderSettingsExpander != null) DecoderSettingsExpander.Visibility = protoVis;
            if (DecodeFilterRow != null) DecodeFilterRow.Visibility = protoVis;
            if (DecodeResultsTabs != null)
            {
                DecodeResultsTabs.Height = showProtocol ? 320.0 : 560.0;
                if (mode == 1 && DecodeResultsTabs.Items.Count > 2)
                {
                    DecodeResultsTabs.SelectedIndex = 2; // Lanes & Hardware Glitch studio
                }
                else if (mode == 2 && DecodeResultsTabs.Items.Count > 3)
                {
                    if (DecodeResultsTabs.SelectedIndex != 1 && DecodeResultsTabs.SelectedIndex != 3)
                    {
                        DecodeResultsTabs.SelectedIndex = 3; // Lane stats (or Measurements)
                    }
                }
                else if (mode == 0 && DecodeResultsTabs.Items.Count > 0
                    && DecodeResultsTabs.SelectedIndex == 2)
                {
                    DecodeResultsTabs.SelectedIndex = 0; // Decode rows
                }
            }
            StyleDockModeButton(DockModeDecodeBtn, mode == 0, Color.FromRgb(0x38, 0xBD, 0xF8));
            StyleDockModeButton(DockModeGlitchBtn, mode == 1, Color.FromRgb(0xF5, 0x9E, 0x0B));
            StyleDockModeButton(DockModeMeasureBtn, mode == 2, Color.FromRgb(0x34, 0xD3, 0x99));
        }

        private static void StyleDockModeButton(Button btn, bool active, Color accent)
        {
            if (btn == null) return;
            if (active)
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(0x3A, accent.R, accent.G, accent.B));
                btn.Foreground = new SolidColorBrush(Colors.White);
                btn.BorderBrush = new SolidColorBrush(accent);
            }
            else
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(0x21, 0x24, 0x30));
                btn.Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xB2, 0xC6));
                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x4A));
            }
        }

        private void OnGlitchPresetClick(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null || btn.Tag == null) return;
            string usText = btn.Tag.ToString().Trim();
            if (GlitchCustomUsBox != null && usText != "0") GlitchCustomUsBox.Text = usText;
            ApplyGlitchWidthToTarget(usText);
        }

        private void OnApplyCustomGlitchPreset(object sender, RoutedEventArgs e)
        {
            string raw = GlitchCustomUsBox != null ? (GlitchCustomUsBox.Text ?? "").Trim() : "0";
            double us;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out us) || us < 0)
            {
                HintText.Text = "Glitch filter width must be >= 0 µs (e.g. 0.1, 0.5, 1, 5).";
                return;
            }
            ApplyGlitchWidthToTarget(us.ToString("0.######", CultureInfo.InvariantCulture));
        }

        private void ApplyGlitchWidthToTarget(string usText)
        {
            BuildLaneSetup();
            int activeLimit = EffectiveActiveLanes();
            int target = GlitchTargetCombo != null ? GlitchTargetCombo.SelectedIndex : 0;
            int from = 0;
            int to = activeLimit;
            if (target == 1) { from = 0; to = Math.Min(activeLimit, LogicLaws.GroupHLanes); }
            else if (target == 2) { from = LogicLaws.GroupHLanes; to = Math.Min(activeLimit, LogicLaws.GroupLanes); }

            _laneSetupSilent = true;
            for (int lane = from; lane < to && lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneFilter[lane] != null) _laneFilter[lane].Text = usText;
            }
            _laneSetupSilent = false;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void SetAllLanes(bool on)
        {
            int activeLimit = EffectiveActiveLanes();
            _laneSetupSilent = true;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneEnable[lane] != null) _laneEnable[lane].IsChecked = on && lane < activeLimit;
            }
            _laneSetupSilent = false;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void OnLaneClearFilter(object sender, RoutedEventArgs e)
        {
            _laneSetupSilent = true;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneFilter[lane] != null) _laneFilter[lane].Text = "0";
            }
            _laneSetupSilent = false;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private int EffectiveFilterRateHz()
        {
            if (_liveRunning && _liveRate > 0) return _liveRate;
            if (_capture != null && _capture.SampleRateHz > 0)
                return (int)Math.Max(1.0, Math.Min(int.MaxValue, Math.Round(_capture.SampleRateHz)));
            return (int)Math.Max(1.0, Math.Round(Fs));
        }

        /// <summary>Read the page into the two arrays the law reads. A box
        /// that does not parse keeps its previous width and is marked
        /// (never silently zeroed — his «نباید الکی نویز نبینم»).</summary>
        private void ReadLaneSetup(int? rateOverrideHz = null)
        {
            int filterRateHz = rateOverrideHz ?? EffectiveFilterRateHz();
            int activeLimit = EffectiveActiveLanes();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneEnable[lane] != null)
                {
                    _laneOn[lane] = _laneEnable[lane].IsChecked == true
                        && _laneEnable[lane].IsEnabled && lane < activeLimit;
                }
                if (!_laneOn[lane])
                {
                    _laneMinSamples[lane] = 0;
                    continue;
                }
                double us;
                if (_laneFilter[lane] != null)
                {
                    string text = (_laneFilter[lane].Text ?? "").Trim();
                    if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out us)
                        && us >= 0)
                    {
                        _laneMinSamples[lane] = LogicFilter.SamplesFor(us, filterRateHz);
                    }
                    else if (text.Length == 0)
                    {
                        _laneMinSamples[lane] = 0;    // an emptied box is off
                    }
                }
            }
            UpdateLaneFilterText(filterRateHz);
            SyncQuickChannelChips();
            SyncQuickTriggerBadge();
            QueueLiveHardwareConfigIfRunning();
        }

        private void UpdateLaneFilterText(int? rateOverrideHz = null)
        {
            int active = 0;
            int maxMinSamples = 0;
            double repUs = 0.0;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (_laneMinSamples[lane] > 1)
                {
                    active++;
                    if (_laneMinSamples[lane] > maxMinSamples) maxMinSamples = _laneMinSamples[lane];
                    if (repUs <= 0.0 && _laneFilter[lane] != null)
                    {
                        double.TryParse((_laneFilter[lane].Text ?? "").Trim(),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out repUs);
                    }
                }
            }
            if (QuickGlitchButton != null)
            {
                QuickGlitchButton.Content = active == 0
                    ? "Glitch: Off"
                    : "Glitch: " + (repUs > 0.0 ? repUs.ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s" : (maxMinSamples + " smp"))
                      + " (" + active.ToString(CultureInfo.InvariantCulture) + ")";
            }
            if (LaneFilterText == null) return;
            LaneFilterText.Text = active == 0
                ? "no filter active (0 \u00b5s — raw hardware edges)"
                : active.ToString(CultureInfo.InvariantCulture) + " pin(s) filtered (\u2265 "
                  + maxMinSamples.ToString(CultureInfo.InvariantCulture) + " smp @ "
                  + FormatRate(rateOverrideHz ?? EffectiveFilterRateHz()) + ")"
                  + (_laneSuppressed > 0
                      ? " \u00b7 " + _laneSuppressed.ToString("N0", CultureInfo.InvariantCulture)
                        + " glitch pulse(s) suppressed"
                      : "");
        }

        /// <summary>Apply the page to the record already on screen: the SAME
        /// door the live view uses, so a tick or a width never has to wait
        /// for a new capture.</summary>
        private void RepublishWithLaneSetup()
        {
            if (LaneChart != null)
            {
                LaneChart.SetVisibleLanes(LaneVisibility());
            }
            if (_liveRunning)
            {
                _liveDirty = true;
                OnLiveTick(this, EventArgs.Empty);
                return;
            }
            if (_capture != null && _rawWords != null && _rawWords.Length > 1)
            {
                PublishCapture(_rawWords, _rawWords.Length,
                    "the same record, re-read with the lane setup",
                    _capture.SampleRateHz, _capture.LaneCount, _rawRecordIsUnfiltered);
            }
        }

        // ==================================================================
        // R189: Always-visible Quick Channel Strip (D0..D6) + Hardware Lane
        // Mask (0x5A) + Real Armed Trigger Helpers
        // ==================================================================
        private static readonly Color[] QuickLanePalette = new Color[]
        {
            Color.FromRgb(0x4D, 0xC3, 0xFF),
            Color.FromRgb(0xFF, 0xB8, 0x3D),
            Color.FromRgb(0x7A, 0xC8, 0x20),
            Color.FromRgb(0xFF, 0x5C, 0xA8),
            Color.FromRgb(0xB4, 0x8C, 0xFF),
            Color.FromRgb(0x00, 0xD2, 0xB4),
            Color.FromRgb(0xFF, 0x78, 0x5A)
        };

        private static string ShortPortHPin(int lane)
        {
            switch (lane)
            {
                case 0: return "PH8";
                case 1: return "PH9";
                case 2: return "PH11";
                case 3: return "PH12";
                case 4: return "PH13";
                case 5: return "PH14";
                case 6: return "PH15";
                default: return "D" + lane.ToString(CultureInfo.InvariantCulture);
            }
        }

        private void BuildQuickChannelStrip()
        {
            if (QuickChannelStrip == null) return;
            QuickChannelStrip.Children.Clear();
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                int capturedLane = lane;
                var chip = new Button
                {
                    Content = "D" + lane.ToString(CultureInfo.InvariantCulture) + "\u00b7" + ShortPortHPin(lane),
                    MinWidth = 58,
                    Height = 22,
                    Padding = new Thickness(5, 0, 5, 0),
                    Margin = new Thickness(0, 0, 3, 0),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    ToolTip = LanePinName(lane) + " \u2014 Left-click: toggle ON/OFF; Right-click: solo only this channel."
                };
                chip.Click += delegate
                {
                    if (_laneEnable[capturedLane] != null)
                    {
                        _laneEnable[capturedLane].IsChecked = !(_laneEnable[capturedLane].IsChecked == true);
                    }
                };
                chip.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs args)
                {
                    args.Handled = true;
                    SetPortRangeLanes(capturedLane, capturedLane + 1);
                };
                _quickChannelChips[lane] = chip;
                QuickChannelStrip.Children.Add(chip);
            }
        }

        private void SyncQuickChannelChips()
        {
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                Button chip = _quickChannelChips[lane];
                if (chip == null) continue;
                chip.IsEnabled = lane < EffectiveActiveLanes();
                string logical = "D" + lane.ToString(CultureInfo.InvariantCulture);
                string pin = chip.IsEnabled ? LogicLaws.BoardPinName(CurrentBoardCapabilities(), lane) : "—";
                chip.Content = pin == logical ? logical : logical + "·" + pin;
                chip.ToolTip = LanePinName(lane) + " — Left-click: toggle ON/OFF; Right-click: solo only this channel.";
                bool on = _laneOn[lane] && chip.IsEnabled;
                Color c = QuickLanePalette[lane % QuickLanePalette.Length];
                if (on)
                {
                    chip.Background = new SolidColorBrush(Color.FromArgb(0x36, c.R, c.G, c.B));
                    chip.BorderBrush = new SolidColorBrush(c);
                    chip.Foreground = new SolidColorBrush(Colors.White);
                }
                else
                {
                    chip.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2D));
                    chip.BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x3B, 0x4E));
                    chip.Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x8C));
                }
            }
        }

        private ushort ActiveLaneMask16()
        {
            int activeLimit = Math.Min(16, EffectiveActiveLanes());
            ushort mask = 0;
            for (int lane = 0; lane < activeLimit; lane++)
            {
                if (_laneOn[lane]) mask |= (ushort)(1u << lane);
            }
            return mask;
        }

        private uint ActiveLaneMask32()
        {
            uint mask = 0u;
            int activeLimit = EffectiveActiveLanes();
            for (int lane = 0; lane < activeLimit; lane++)
            {
                if (_laneOn[lane]) mask |= (1u << lane);
            }
            return mask;
        }

        private void OnQuickPreset1Ch(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(0, 1);
        }

        private void OnQuickPreset2Ch(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(0, 2);
        }

        private void OnQuickPreset3Ch(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(0, 3);
        }

        private void OnQuickPresetAll7(object sender, RoutedEventArgs e)
        {
            SetPortRangeLanes(0, LogicLaws.GroupHLanes);
        }

        private void OnQuickPresetActive(object sender, RoutedEventArgs e)
        {
            uint[] sampleWords = _rawWords;
            if (_liveRunning && _liveRecord != null)
            {
                lock (_liveGate)
                {
                    sampleWords = _liveRecord.LatestContiguous(LiveViewSamples);
                }
            }
            if (sampleWords == null || sampleWords.Length < 2)
            {
                HintText.Text = "Active-channel filter: capture or start \u25cf Live first so toggling channels can be detected.";
                return;
            }
            uint seenXor = 0u;
            uint first = sampleWords[0];
            for (int i = 1; i < sampleWords.Length; i++)
            {
                seenXor |= (sampleWords[i] ^ first);
            }
            int limit = EffectiveActiveLanes();
            uint activeMask = seenXor & ((limit >= 32) ? uint.MaxValue : ((1u << limit) - 1u));
            if (activeMask == 0u)
            {
                // Keep D0 visible so chart never turns completely blank when all inputs are DC idle
                activeMask = 1u;
                HintText.Text = "No transitions detected across available inputs in the current window \u2014 keeping "
                    + ActiveBoardLaneName(0) + " visible.";
            }
            _laneSetupSilent = true;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                bool on = lane < limit && ((activeMask >> lane) & 1u) != 0u;
                if (_laneEnable[lane] != null) _laneEnable[lane].IsChecked = on;
            }
            _laneSetupSilent = false;
            ReadLaneSetup();
            RepublishWithLaneSetup();
        }

        private void OnQuickTriggerToggle(object sender, RoutedEventArgs e)
        {
            if (TriggerCheck == null) return;
            TriggerCheck.IsChecked = !(TriggerCheck.IsChecked == true);
        }

        private void OnOpenTriggerSetup(object sender, RoutedEventArgs e)
        {
            if (CapturePanel != null && CapturePanel.Visibility != Visibility.Visible)
            {
                CapturePanel.Visibility = Visibility.Visible;
                UpdateCaptureToggle();
            }
        }

        private void OnClearTriggerQualifiers(object sender, RoutedEventArgs e)
        {
            _triggerUiSilent = true;
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                if (_triggerQualifiers[lane] != null)
                {
                    _triggerQualifiers[lane].SelectedIndex = 0;
                }
            }
            if (TriggerCheck != null) TriggerCheck.IsChecked = false;
            _triggerUiSilent = false;
            _pendingTriggerMarkerSec = null;
            _pendingTriggerMarkerLabel = null;
            if (LaneChart != null) LaneChart.ClearTriggerMarker();
            if (TriggerText != null) TriggerText.Text = "untriggered";
            SyncQuickTriggerBadge();
        }

        private void OnTriggerControlChanged(object sender, RoutedEventArgs e)
        {
            if (_triggerUiSilent) return;
            if (TriggerCheck != null && TriggerCheck.IsChecked != true && LaneChart != null)
            {
                LaneChart.ClearTriggerMarker();
                if (TriggerText != null) TriggerText.Text = "untriggered";
            }
            SyncQuickTriggerBadge();
        }

        private void OnTriggerPreTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_triggerUiSilent) return;
            SyncQuickTriggerBadge();
        }

        private LogicPattern BuildActiveTriggerPattern(out int ignoredOffLanes)
        {
            ignoredOffLanes = 0;
            var pattern = new LogicPattern();
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                if (_triggerQualifiers[lane] == null) continue;
                var q = (LogicQualifier)Math.Max(0, _triggerQualifiers[lane].SelectedIndex);
                if (q == LogicQualifier.Ignore) continue;
                if (!_laneOn[lane])
                {
                    ignoredOffLanes++;
                    continue;
                }
                pattern.SetLane(lane, q);
            }
            return pattern;
        }

        private static string QualifierSymbol(LogicQualifier q)
        {
            switch (q)
            {
                case LogicQualifier.Low: return "0";
                case LogicQualifier.High: return "1";
                case LogicQualifier.Rising: return "\u2191";
                case LogicQualifier.Falling: return "\u2193";
                case LogicQualifier.Either: return "\u2195";
                default: return "X";
            }
        }

        private static string DescribeTriggerPattern(LogicPattern pattern)
        {
            if (pattern == null || pattern.IsEmpty) return "all X";
            var sb = new StringBuilder();
            for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)
            {
                LogicQualifier q = pattern.QualifierOf(lane);
                if (q == LogicQualifier.Ignore) continue;
                if (sb.Length > 0) sb.Append(" & ");
                sb.Append("D").Append(lane.ToString(CultureInfo.InvariantCulture))
                  .Append("=").Append(QualifierSymbol(q));
            }
            return sb.Length > 0 ? sb.ToString() : "all X";
        }

        private int ParseTriggerPreSamples(int depth)
        {
            string raw = TriggerPreBox != null ? (TriggerPreBox.Text ?? "0").Trim() : "0";
            if (raw.EndsWith("%", StringComparison.Ordinal))
            {
                double pct;
                if (double.TryParse(raw.Substring(0, raw.Length - 1).Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                {
                    if (pct < 0.0) pct = 0.0;
                    if (pct > 95.0) pct = 95.0;
                    return Math.Max(0, Math.Min(Math.Max(0, depth - 1), (int)Math.Round(depth * pct / 100.0)));
                }
            }
            int pre;
            int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out pre);
            if (pre < 0) pre = 0;
            if (depth > 0 && pre >= depth) pre = depth - 1;
            return pre;
        }

        private bool IsTriggerAutoMode()
        {
            return TriggerModeCombo == null || TriggerModeCombo.SelectedIndex <= 0;
        }

        private int ResolveTriggerTimeoutMs(out string label)
        {
            int idx = TriggerTimeoutCombo != null ? TriggerTimeoutCombo.SelectedIndex : 1;
            switch (idx)
            {
                case 0: label = "250 ms"; return 250;
                case 2: label = "3 s"; return 3000;
                case 3: label = "10 s"; return 10000;
                default: label = "1 s"; return 1000;
            }
        }

        private void SyncQuickTriggerBadge()
        {
            if (QuickTriggerToggleBtn == null) return;
            bool armed = TriggerCheck != null && TriggerCheck.IsChecked == true;
            int ignored;
            LogicPattern pat = BuildActiveTriggerPattern(out ignored);
            if (!armed)
            {
                QuickTriggerToggleBtn.Content = "Trig: OFF";
                QuickTriggerToggleBtn.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2D));
                QuickTriggerToggleBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x3B, 0x4E));
                QuickTriggerToggleBtn.Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xA6, 0xBA));
                return;
            }
            string desc = DescribeTriggerPattern(pat);
            string modeTag = IsTriggerAutoMode() ? "Auto" : "Norm";
            QuickTriggerToggleBtn.Content = "Trig: " + desc + " \u00b7 " + modeTag;
            QuickTriggerToggleBtn.Background = new SolidColorBrush(Color.FromArgb(0x3C, 0xF5, 0x9E, 0x0B));
            QuickTriggerToggleBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
            QuickTriggerToggleBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x8A));
        }

        /// <summary>The chart's window, mirrored into the glass.</summary>
        private void SyncRecordNavigator()
        {
            if (RecordNav == null || LaneChart == null) return;
            double from, to;
            if (!LaneChart.TryGetViewWindow(out from, out to)) return;
            RecordNav.SetView(from, to);
        }

        /// <summary>Depth selection: the label beside the combo says what
        /// the record will cost and how long it lasts at 1 MS/s (the honest
        /// arithmetic he can check before pressing Capture).</summary>
        private void OnDepthChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDepthReadout();
            if (_liveRunning) HintText.Text = "Depth change applies to the NEXT Live run; the running ring keeps its own capacity.";
        }

        private void SetRateComboIndexSilently(int index)
        {
            if (RateCombo == null) return;
            _rateComboGuard = true;
            try
            {
                RateCombo.SelectedIndex = index;
            }
            finally
            {
                _rateComboGuard = false;
            }
            if (QuickRateCombo != null && index >= 0 && index < QuickRateCombo.Items.Count)
            {
                _quickRateGuard = true;
                try { QuickRateCombo.SelectedIndex = index; }
                finally { _quickRateGuard = false; }
            }
        }

        private void SyncQuickBarControls()
        {
            if (QuickLiveButton != null)
            {
                QuickLiveButton.Content = _liveRunning ? "\u25a0 Stop" : "\u25cf Live";
            }
            if (QuickMaxPerfCheck != null && MaxPerfCheck != null)
            {
                bool mp = MaxPerfCheck.IsChecked == true;
                if (QuickMaxPerfCheck.IsChecked != mp)
                {
                    _maxPerfGuard = true;
                    try { QuickMaxPerfCheck.IsChecked = mp; }
                    finally { _maxPerfGuard = false; }
                }
            }
            if (QuickRateCombo != null && RateCombo != null
                && RateCombo.SelectedIndex >= 0 && RateCombo.SelectedIndex < QuickRateCombo.Items.Count)
            {
                _quickRateGuard = true;
                try { QuickRateCombo.SelectedIndex = RateCombo.SelectedIndex; }
                finally { _quickRateGuard = false; }
            }
            if (QuickLiveStatusText != null && LiveText != null)
            {
                QuickLiveStatusText.Text = LiveText.Text;
            }
        }

        private void OnQuickRateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_quickRateGuard || QuickRateCombo == null || RateCombo == null) return;
            int idx = QuickRateCombo.SelectedIndex;
            if (idx < 0 || idx >= RateCombo.Items.Count) return;
            if (RateCombo.SelectedIndex != idx)
            {
                RateCombo.SelectedIndex = idx;
            }
            else
            {
                OnRateChanged(RateCombo, e);
            }
        }

        private void OnQuickPortModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_quickPortGuard || QuickPortModeCombo == null || HintText == null) return;
            int groups = ResolveActiveCaptureGroups();
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int burstSamples = LogicLaws.BoardDepthCeiling(groups, caps);
            bool stm = LogicLaws.IsStm32BoardProfile(caps);
            string portLabel = stm ? "Port H 1-Byte Atomic DMA (PH8,PH9,PH11..PH15)"
                : "advertised board groups 0x" + groups.ToString("X", CultureInfo.InvariantCulture);
            if (_liveRecord != null && !_liveRunning) _liveRecord = null;
            UpdateDepthReadout();
            HintText.Text = "DMA Port Allocation: " + portLabel + " \u2192 "
                + burstSamples.ToString("N0", CultureInfo.InvariantCulture)
                + " samples per burst (host estimate: "
                + FormatSeconds(burstSamples / Fs) + " @ " + FormatRate(Fs) + ").";
        }

        private void OnQuickMaxPerfChanged(object sender, RoutedEventArgs e)
        {
            if (_maxPerfGuard || QuickMaxPerfCheck == null || MaxPerfCheck == null) return;
            bool want = QuickMaxPerfCheck.IsChecked == true;
            if (MaxPerfCheck.IsChecked != want)
            {
                MaxPerfCheck.IsChecked = want;
            }
        }

        private void OnJumpToRecordEnd(object sender, RoutedEventArgs e)
        {
            OnGoToRecordEnd(sender, e);
        }

        private void OnQuickFitClick(object sender, RoutedEventArgs e)
        {
            OnFitRecord(sender, e);
        }

        private int ResolveActiveCaptureGroups()
        {
            // The descriptor reports a total lane count, not a mapping for
            // each group. Keep the full advertised selection for any width.
            return LogicLaws.DetectedBoardGroups(CurrentBoardCapabilities());
        }

        private bool IsMaxPerfActive()
        {
            return MaxPerfCheck != null && MaxPerfCheck.IsChecked == true;
        }

        // Returning to the normal 20..40M band must release the hardware
        // quiesce, not merely change the timer while DAC/ADC/PWM stay held.
        // OnMaxPerfUnchecked owns the fail-closed OFF handshake and will
        // restore the checked state if the board cannot confirm release.
        private bool TryLeaveMaxPerfForNormalRate(double wanted)
        {
            // F-13: release Max-Perf for ANY in-band normal rate, not only
            // those >= 20 MS/s - at 1..20 MS/s the ADC/DAC/PWM must not stay
            // quiesced for a mode the capture does not use.
            if (!IsMaxPerfActive() || wanted < LogicLaws.MinRateHz || wanted > LogicLaws.MaxRateHz)
                return true;
            MaxPerfCheck.IsChecked = false;
            SyncQuickBarControls();
            return !IsMaxPerfActive();
        }

        private void SyncRateDialFromHz(double hz)
        {
            if (RateDecadeSlider == null || RateMantissaSlider == null || hz <= 0) return;
            _rateDialGuard = true;
            try
            {
                double clamped = Math.Max(10000.0, Math.Min(99000000.0, hz));
                int decade = (int)Math.Floor(Math.Log10(clamped + 1e-6));
                if (decade < 4) decade = 4;
                if (decade > 7) decade = 7;
                double mant = Math.Round(clamped / Math.Pow(10.0, decade), 1);
                if (mant >= 10.0 && decade < 7)
                {
                    decade++;
                    mant = 1.0;
                }
                if (mant < 1.0) mant = 1.0;
                if (mant > 9.9) mant = 9.9;
                RateDecadeSlider.Value = decade;
                RateMantissaSlider.Value = mant;
            }
            finally
            {
                _rateDialGuard = false;
            }
        }

        private void UpdateRateDialVerdict(double requestedHz, bool overCeiling)
        {
            if (RateDialVerdict == null) return;
            int ceiling = LogicLaws.CeilingForMode(IsMaxPerfActive());
            if (overCeiling || !LogicLaws.AcceptRateMode((int)Math.Round(requestedHz), IsMaxPerfActive()))
            {
                RateDialVerdict.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
                RateDialVerdict.Text = "\u26a0 " + FormatRate(requestedHz)
                    + (requestedHz > ceiling ? " > H7 limit (" + FormatRate(ceiling) + ")"
                        : " not enabled (only exact 48M above 40M)") + " \u2014 run blocked";
                return;
            }
            int psc, arr;
            int exactHz = LogicLaws.SolveTimerRate((int)Math.Round(requestedHz), out psc, out arr);
            int div = (psc + 1) * (arr + 1);
            if (psc == 0 && arr == 6)
            {
                RateDialVerdict.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
                RateDialVerdict.Text = "TIM4 / 7 retired — run blocked";
                return;
            }
            RateDialVerdict.Foreground = (TryFindResource("Brush.TextDim") as System.Windows.Media.Brush)
                ?? new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA5));
            if (Math.Abs(exactHz - requestedHz) < 0.5)
            {
                RateDialVerdict.Text = "TIM4 exact: " + FormatRate(exactHz)
                    + " (\u00f7" + div.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else
            {
                RateDialVerdict.Text = "Dial " + FormatRate(requestedHz)
                    + " \u2192 TIM4 " + FormatRate(exactHz)
                    + " (\u00f7" + div.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        private void OnRateDialChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_rateDialGuard || RateDecadeSlider == null || RateMantissaSlider == null
                || HintText == null || LaneChart == null)
            {
                return;
            }
            if (_liveRunning)
            {
                HintText.Text = "The rate is fixed while \u25cf Live runs (the record's own rate). "
                    + "Press \u25a0 Stop, change it, then start Live again.";
                SyncRateDialFromHz(_captureRate);
                return;
            }
            double dialHz = Math.Round(Math.Pow(10.0, Math.Round(RateDecadeSlider.Value))
                * Math.Round(RateMantissaSlider.Value, 1));
            bool wasMaxPerf = IsMaxPerfActive();
            if (!TryLeaveMaxPerfForNormalRate(dialHz))
            {
                SyncRateDialFromHz(_captureRate);
                return; // hardware OFF was not confirmed; retain the prior capture rate
            }
            if (wasMaxPerf && !IsMaxPerfActive())
                SyncRateDialFromHz(dialHz); // OFF handler resets dial to 1M; restore requested value
            _dialRequestedRate = dialHz;
            int ceiling = LogicLaws.CeilingForMode(IsMaxPerfActive());
            if (dialHz > ceiling)
            {
                // R174.12 (his order: «اسلایدر بیشتر از اون اجازه نده که ران بشه توی
                // نمونه‌برداریش»): do NOT fight or snap the slider back; flag the
                // over-ceiling state clearly and block board Capture / Live until lowered!
                _rateOverCeiling = true;
                UpdateRateDialVerdict(dialHz, true);
                HintText.Text = "\u26a0 Dial rate " + FormatRate(dialHz)
                    + " exceeds the configured STM32H743 rate limit (" + FormatRate(ceiling)
                    + ") \u2014 board Capture and \u25cf Live are blocked until lowered"
                    + (!IsMaxPerfActive() && dialHz <= LogicLaws.MaxPerfRateHz
                        ? " (or tick Max-performance LA to quiesce ADC/DAC/PWM-Pattern and unlock 48 MS/s experimental)."
                        : ".");
                return;
            }
            if (!LogicLaws.AcceptRateMode((int)dialHz, IsMaxPerfActive()))
            {
                _rateOverCeiling = true;
                UpdateRateDialVerdict(dialHz, false);
                HintText.Text = LogicLaws.IsRetiredTimerStep((int)dialHz)
                    ? "TIM4 / 7 (~34.286 MS/s) is retired; Capture and Live are blocked."
                    : "Above 40 MS/s only exactly 48 MS/s with Max-Perf is enabled; Capture and Live are blocked at this dial value.";
                return;
            }
            _rateOverCeiling = false;
            int exactHz = LogicLaws.QuantizeTimerRate((int)dialHz);
            _captureRate = exactHz;
            SetRateComboIndexSilently(LogicLaws.NearestPresetIndex(exactHz));
            if (RateBox != null)
            {
                _rateBoxGuard = true;
                RateBox.Text = exactHz.ToString("N0", CultureInfo.InvariantCulture);
                _rateBoxGuard = false;
            }
            UpdateRateDialVerdict(dialHz, false);
            UpdateDepthReadout();
            OnRateChangedLaneWidths();
            ReleaseLiveRecordOnRateChange();   // R619 defect #10: guarded by _liveRunning
            HintText.Text = "Capture rate " + FormatRate(_captureRate)
                + (_captureRate >= LogicLaws.ExperimentalRateFloorHz
                    ? " (experimental: board sampling and link throughput unverified)" : "")
                + (Math.Abs(exactHz - dialHz) >= 1.0
                    ? " (quantized from dial " + FormatRate(dialHz) + " to exact 240 MHz TIM4 divisor)"
                    : " (exact 240 MHz TIM4 divisor)")
                + " \u2014 duration and decoder clocks follow it.";
            HintText.Text += _liveRateChangeNote;   // R619 defect #10
        }

        /// <summary>R174.4 / R174.11 / R174.12: the rate combo.</summary>
        private void OnRateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_rateComboGuard || RateCombo == null || HintText == null || LaneChart == null) return;
            double wanted = SelectedRate();
            if (_liveRunning)
            {
                HintText.Text = "The rate is fixed while \u25cf Live runs (the record's own rate). "
                    + "Press \u25a0 Stop, change it, then start Live again.";
                SetRateComboIndexSilently(IndexOfRate(_captureRate));
                return;
            }
            // 20/24/30/40 are NORMAL presets. If 48M Max-Perf was left on,
            // request a safe hardware release before applying the new rate.
            // A failed/uncertain OFF must not silently run a normal preset
            // with competing instruments still held.
            if (!TryLeaveMaxPerfForNormalRate(wanted))
            {
                SetRateComboIndexSilently(IndexOfRate(_captureRate));
                return;
            }
            SetRateComboIndexSilently(LogicLaws.NearestPresetIndex(wanted));
            bool maxPerf = IsMaxPerfActive();
            if (!LogicLaws.AcceptRateMode((int)Math.Round(wanted), maxPerf))
            {
                // Only the exact 48 MS/s preset may automatically quiesce the board.
                // All other rates above 40 MS/s are refused in both modes.
                if (!maxPerf && LogicLaws.AcceptRateMode((int)Math.Round(wanted), true) && MaxPerfCheck != null)
                {
                    MaxPerfCheck.IsChecked = true;
                    SyncQuickBarControls();
                    Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                    if (IsMaxPerfActive() && (board == null
                        || (board.IsLogicMaxPerfActive && !board.IsLogicMaxPerfStateUnknown)))
                    {
                        SetRateComboIndexSilently(LogicLaws.ExactPresetIndex(wanted));
                        OnRateChanged(sender, e);
                    }
                    return;
                }
                HintText.Text = "\u26a0 " + FormatRate(wanted)
                    + " is not enabled: normal rates through 40 MS/s (except retired /7), or exactly 48 MS/s with Max-Perf. Kept "
                    + FormatRate(_captureRate) + ".";
                SetRateComboIndexSilently(IndexOfRate(_captureRate));
                return;
            }
            _rateOverCeiling = false;
            int exactHz = LogicLaws.QuantizeTimerRate((int)Math.Round(wanted));
            _captureRate = exactHz;
            _dialRequestedRate = exactHz;
            if (RateBox != null)
            {
                string wantedText = _captureRate.ToString("N0", CultureInfo.InvariantCulture);
                _rateBoxGuard = true;
                RateBox.Text = wantedText;
                _rateBoxGuard = false;
            }
            SyncRateDialFromHz(_captureRate);
            UpdateRateDialVerdict(_captureRate, false);
            UpdateDepthReadout();
            OnRateChangedLaneWidths();
            ReleaseLiveRecordOnRateChange();   // R619 defect #10: guarded by _liveRunning
            HintText.Text = "Capture rate " + FormatRate(_captureRate)
                + (_captureRate >= LogicLaws.ExperimentalRateFloorHz
                    ? " (experimental: board sampling and link throughput unverified)" : "")
                + " \u2014 the depth combo's duration and every decoder option follow it.";
            HintText.Text += _liveRateChangeNote;   // R619 defect #10
        }

        /// <summary>R174.10 / R174.11 / R174.12: the custom-rate box.</summary>
        private void OnRateBoxTextChanged(object sender, TextChangedEventArgs e)
        {
            if (RateBox == null || _rateBoxGuard) return;
            string text = RateBox.Text != null ? RateBox.Text.Trim() : "";
            if (text.Length == 0) return;
            double wanted;
            // F-12: the box echoes program-generated text with thousands
            // separators ("1,000,000"); NumberStyles.Integer rejected them
            // and the rate silently went stale. Accept the separators.
            if (!double.TryParse(text,
                    NumberStyles.Integer | NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture, out wanted))
            {
                return;   // not a number yet — the user is still typing
            }
            bool maxPerf = IsMaxPerfActive();
            int ceiling = LogicLaws.CeilingForMode(maxPerf);
            if (!LogicLaws.AcceptRateMode((int)Math.Round(wanted), maxPerf))
            {
                _rateOverCeiling = true; // do not capture at the previous rate while the box is invalid
                if (wanted >= 1000.0)
                {
                    HintText.Text = LogicLaws.IsRetiredTimerStep((int)Math.Round(wanted))
                        ? "TIM4 / 7 retired after the board test; Capture and Live blocked. Only 48 MS/s is enabled above 40 MS/s (Max-Perf)."
                        : "\u26a0 " + FormatRate(wanted) + " is outside the board's window ("
                        + FormatRate(LogicLaws.MinRateHz) + " .. " + FormatRate(ceiling)
                        + "; above 40 MS/s only exact 48 MS/s is enabled in Max-Perf) \u2014 Capture and Live are blocked until the entry is valid.";
                }
                return;
            }
            bool wasMaxPerf = IsMaxPerfActive();
            if (!TryLeaveMaxPerfForNormalRate(wanted))
            {
                _rateOverCeiling = true; // never capture the old rate while typed normal rate is pending
                return;
            }
            if (wasMaxPerf && !IsMaxPerfActive())
            {
                _rateBoxGuard = true;
                RateBox.Text = text; // OFF handler temporarily reset it to 1M
                _rateBoxGuard = false;
            }
            _rateOverCeiling = false;
            int exactHz = LogicLaws.QuantizeTimerRate((int)Math.Round(wanted));
            _captureRate = exactHz;
            _dialRequestedRate = wanted;
            SetRateComboIndexSilently(LogicLaws.NearestPresetIndex(_captureRate));
            SyncRateDialFromHz(_captureRate);
            UpdateRateDialVerdict(wanted, false);
            UpdateDepthReadout();
            OnRateChangedLaneWidths();
            ReleaseLiveRecordOnRateChange();   // R619 defect #10: guarded by _liveRunning
            HintText.Text = "Capture rate " + FormatRate(_captureRate)
                + (_captureRate >= LogicLaws.ExperimentalRateFloorHz
                    ? " (experimental: board sampling and link throughput unverified)" : "")
                + (Math.Abs(exactHz - wanted) >= 1.0
                    ? " (TIM4 exact 240 MHz divisor for typed " + FormatRate(wanted) + ")"
                    : "")
                + " \u2014 the depth combo's duration and every decoder option follow it.";
            HintText.Text += _liveRateChangeNote;   // R619 defect #10
        }

        /// <summary>R174.10: the rate a combo index names, read by the
        /// custom-rate box without touching the combo's SelectedIndex.</summary>
        private double SelectedRateAt(int index)
        {
            return LogicLaws.PresetRateAt(index);
        }

        /// <summary>R174.10 (his order: «حداکثر پرفورمنس لاجیک آنالایزر»):
        /// tick it — the rate goes to the board's window maximum and the
        /// instruments that really share the board's CPU (the oscilloscope's
        /// ADC, the DAC, CAN-out) are HELD DOWN. A held instrument is not
        /// busy; it is blocked from the board, and its rail entry says so.</summary>
        private bool TryApplyHardwareMaxPerf(bool enable, out string hwNote)
        {
            hwNote = string.Empty;
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null)
            {
                hwNote = enable
                    ? " (hardware quiesce will be requested when you start a board capture)"
                    : string.Empty;
                return true;
            }
            try
            {
                bool fwSupported = board.SetLogicMaxPerf(enable);
                if (!fwSupported)
                {
                    hwNote = " [board reports MAXPERF unsupported; hardware quiescence is not confirmed]";
                }
                return fwSupported;
            }
            catch (Exception ex)
            {
                hwNote = " [hardware max-perf note: " + ex.Message + "]";
                return false;
            }
        }

        private void OnMaxPerfChecked(object sender, RoutedEventArgs e)
        {
            // R174.10: this toggle IS a rate change (the window maximum), and
            // the rate is fixed while Live runs — refused through the SAME
            // door as the rate combo's, and the checkbox is reverted.
            if (_maxPerfGuard) return;
            if (_liveRunning)
            {
                HintText.Text = "\u26a0 The rate is fixed while \u25cf Live runs (the record's own rate). "
                    + "Press \u25a0 Stop, tick this, then start Live again.";
            _maxPerfGuard = true;
            if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = false;
            if (QuickMaxPerfCheck != null) QuickMaxPerfCheck.IsChecked = false;
            _maxPerfGuard = false;
                return;
            }
            string hwNote;
            bool hwMaxPerf = TryApplyHardwareMaxPerf(true, out hwNote);
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (!hwMaxPerf && board != null)
            {
                bool uncertain = board.IsLogicMaxPerfStateUnknown || board.IsLogicMaxPerfActive;
                _maxPerfGuard = true;
                if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = uncertain;
                if (QuickMaxPerfCheck != null) QuickMaxPerfCheck.IsChecked = uncertain;
                _maxPerfGuard = false;
                if (uncertain)
                {
                    HoldMaxPerfInstruments();
                    HintText.Text = "Max-performance request not confirmed; competing instruments remain held in software. "
                        + "Untick to retry OFF before using them." + hwNote;
                }
                else
                    HintText.Text = "Max-performance request not enabled." + hwNote;
                return;
            }
            _rateOverCeiling = false;
            _captureRate = hwMaxPerf ? LogicLaws.MaxPerfRateHz : LogicLaws.MaxRateHz;
            _dialRequestedRate = _captureRate;
            SetRateComboIndexSilently(IndexOfRate(_captureRate));
            SyncQuickBarControls();
            if (RateBox != null)
            {
                string text = _captureRate.ToString("N0", CultureInfo.InvariantCulture);
                _rateBoxGuard = true;
                RateBox.Text = text;
                _rateBoxGuard = false;
            }
            SyncRateDialFromHz(_captureRate);
            UpdateRateDialVerdict(_captureRate, false);
            UpdateDepthReadout();
            OnRateChangedLaneWidths();
            ReleaseLiveRecordOnRateChange();   // R619 defect #10: guarded by _liveRunning
            // R174.10 / R174.12: hold down ONLY the windows that really drive
            // competing STM32H743 silicon (Oscilloscope's ADC, Digital Output's
            // PWM/Pattern DMA2+SDRAM, and ArbWaveEditor's DAC/AWG DMA1).
            // CAN Analyzer decodes files and PatternOut is retired — never held.
            HoldMaxPerfInstruments();
            UpdateHardwareAdvisories();
            HintText.Text = "Max-performance LA selected (" + FormatRate(_captureRate)
                + ", experimental: board sampling and link throughput unverified): competing instruments are held in software; "
                + (board != null ? "the board acknowledged the quiesce request, physical state is not measured."
                    : "hardware state is not yet confirmed (no board).")
                + hwNote + " Untick to request release.";
            HintText.Text += _liveRateChangeNote;   // R619 defect #10
        }

        private void OnMaxPerfUnchecked(object sender, RoutedEventArgs e)
        {
            // R174.10: unticking restores the 1 MS/s default — also a rate
            // change, so it is refused (and reverted) while Live runs.
            if (_maxPerfGuard) return;
            if (_liveRunning)
            {
                HintText.Text = "\u26a0 The rate is fixed while \u25cf Live runs (the record's own rate). "
                    + "Press \u25a0 Stop, untick this, then start Live again.";
                _maxPerfGuard = true;
                if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = true;
                if (QuickMaxPerfCheck != null) QuickMaxPerfCheck.IsChecked = true;
                _maxPerfGuard = false;
                return;
            }
            string hwNote;
            bool offAcknowledged = TryApplyHardwareMaxPerf(false, out hwNote);
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board != null && (board.IsLogicMaxPerfStateUnknown
                || (!offAcknowledged && board.IsLogicMaxPerfActive)))
            {
                _maxPerfGuard = true;
                if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = true;
                if (QuickMaxPerfCheck != null) QuickMaxPerfCheck.IsChecked = true;
                _maxPerfGuard = false;
                HoldMaxPerfInstruments();
                HintText.Text = "Max-performance OFF not confirmed; competing instruments remain held. "
                    + "Untick to retry; if ADC STOP failed, reset the board and reconnect." + hwNote;
                return;
            }
            ReleaseAllHeld();
            _rateOverCeiling = false;
            _captureRate = 1000000.0;   // the default the rest of the window assumes
            _dialRequestedRate = _captureRate;
            SetRateComboIndexSilently(IndexOfRate(_captureRate));
            SyncQuickBarControls();
            if (RateBox != null)
            {
                string text = _captureRate.ToString("N0", CultureInfo.InvariantCulture);
                _rateBoxGuard = true;
                RateBox.Text = text;
                _rateBoxGuard = false;
            }
            SyncRateDialFromHz(_captureRate);
            UpdateRateDialVerdict(_captureRate, false);
            UpdateDepthReadout();
            OnRateChangedLaneWidths();
            ReleaseLiveRecordOnRateChange();   // R619 defect #10: guarded by _liveRunning
            UpdateHardwareAdvisories();
            HintText.Text = "Max-performance LA off in software: held instruments are released and the "
                + "capture rate returns to 1 MS/s; "
                + (board == null ? "hardware state remains unknown (no board)."
                    : offAcknowledged ? "OFF was acknowledged; physical state is not measured."
                    : "no ON is acknowledged; the OFF request was not confirmed.") + hwNote;
            HintText.Text += _liveRateChangeNote;   // R619 defect #10
        }

        private bool MayReleaseMaxPerfOnClose(Enf.OcsFFT.Transport.EnfDevice closingDev)
        {
            if (!IsMaxPerfActive() && (closingDev == null
                || (!closingDev.IsLogicMaxPerfActive && !closingDev.IsLogicMaxPerfStateUnknown)))
                return true;
            if (closingDev == null || !closingDev.IsCommandPortOpen)
            {
                // Port is already closed or unplugged; do not issue a blind write
                // that only throws IOException ("The port is not open.").
                if (closingDev != null && (closingDev.IsLogicMaxPerfActive || closingDev.IsLogicMaxPerfStateUnknown))
                {
                    HoldMaxPerfInstruments();
                    Enf.OcsFFT.Core.Log.Info("LA closed with command port already closed; instruments remain held.");
                    return false;
                }
                return !IsMaxPerfActive();
            }
            string hwNote;
            bool off = TryApplyHardwareMaxPerf(false, out hwNote);
            if (closingDev != null && closingDev.IsLogicMaxPerfStateUnknown) off = false;
            if (!off && closingDev != null && !closingDev.IsLogicMaxPerfActive
                && !closingDev.IsLogicMaxPerfStateUnknown)
                return true; // unsupported and no previous ON/unknown
            if (!off)
            {
                HoldMaxPerfInstruments();
                Enf.OcsFFT.Core.Log.Info("LA closed with MAXPERF OFF unconfirmed; instruments remain held. " + hwNote);
            }
            return off;
        }

        private static void HoldMaxPerfInstruments()
        {
            HoldDown(WorkbenchInstruments.Oscilloscope, "the oscilloscope's ADC");
            HoldDown(WorkbenchInstruments.DigitalScope, "the PWM/Pattern DMA2 engine");
            HoldDown(WorkbenchInstruments.ArbEditor, "the arbitrary DAC/AWG engine");
            HoldDown(WorkbenchInstruments.SignalLab, "the Signal Lab DAC/AWG output");
            HoldDown(WorkbenchInstruments.MixedSignal, "the MSO logic/ADC capture engines");
        }

        /// <summary>R174.10: hold one instrument down, with the reason the
        /// rail will show.</summary>
        private static void HoldDown(string instrumentId, string what)
        {
            if (!WorkbenchInstruments.IsKnown(instrumentId)) return;
            Workbench.Current.SetDisabled(instrumentId, true,
                "held down by the max-performance LA (" + what + "); if OFF is unconfirmed, reopen LA and retry");
        }

        private static void ReleaseAllHeld()
        {
            foreach (string id in new[] { WorkbenchInstruments.Oscilloscope,
                WorkbenchInstruments.DigitalScope, WorkbenchInstruments.ArbEditor,
                WorkbenchInstruments.SignalLab, WorkbenchInstruments.MixedSignal })
            {
                if (Workbench.Current.IsDisabled(id))
                {
                    Workbench.Current.SetDisabled(id, false, null);
                }
            }
        }

        /// <summary>The Lanes page's µs widths are re-derived at the new rate
        /// (a width in TIME is the user's; its sample count is the rate's).</summary>
        private void OnRateChangedLaneWidths()
        {
            // A new acquisition rate does not rewrite an already loaded
            // record's sample clock or its time-based filter widths.
            if (!_liveRunning && _capture != null)
            {
                int recordRate = (int)Math.Max(1.0, Math.Min(int.MaxValue,
                    Math.Round(_capture.SampleRateHz)));
                ReadLaneSetup(recordRate);
            }
            else
            {
                ReadLaneSetup();
            }
        }

        private double SelectedRate()
        {
            return SelectedRateAt(RateCombo != null ? RateCombo.SelectedIndex : 0);
        }

        private int IndexOfRate(double rate)
        {
            // R174.11: pure lookup — never mutate RateCombo.SelectedIndex inside
            // a lookup loop (mutating SelectedIndex while _liveRunning was true
            // re-entered OnRateChanged in an infinite recursion).
            return LogicLaws.NearestPresetIndex(rate);
        }

        private void UpdateDepthReadout()
        {
            if (DepthReadout == null) return;
            int depth = SelectedDepth();
            double spent = depth / Fs;
            int boardMax = LogicLaws.PortHByteSamples;
            DepthReadout.Text = depth.ToString("N0", CultureInfo.InvariantCulture) + " samples · "
                + (depth * 4L / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MiB · "
                + FormatSeconds(spent) + " at " + FormatRate(Fs)
                + (depth > boardMax ? " · HOST stream Capture (board ring "
                    + boardMax.ToString("N0", CultureInfo.InvariantCulture)
                    + "; full requested depth or refuse on loss/unsupported streaming)" : string.Empty);
        }

        /// <summary>Fit the whole record (F2 / the Fit button).</summary>
        private void OnFitRecord(object sender, RoutedEventArgs e)
        {
            // R174.1 (his «دکمه فیت هیچ کاری نمی‌کنه»): during/after Live the
            // record lives in the RING, not in _capture — the old guard
            // returned before doing anything at all. Fit now knows both.
            if (_capture != null)
            {
                double span = _capture.SampleCount / _capture.SampleRateHz;
                LaneChart.SetViewWindow(0, span);
                SyncRecordNavigator();
                HintText.Text = "Fit: the whole " + FormatSeconds(span) + " record in view.";
                return;
            }
            if (_liveRecord != null && _liveRecord.Count > 1)
            {
                const long FitMax = 5000000;
                uint[] all;
                int[] fitBurstStarts;
                long held;
                long wrapped;
                lock (_liveGate)
                {
                    held = _liveRecord.Count;
                    wrapped = _liveRecord.DroppedSamples;
                    all = held <= FitMax
                        ? _liveRecord.Snapshot(out fitBurstStarts)
                        : _liveRecord.Tail((int)FitMax, out fitBurstStarts);
                }
                double span = all.Length / (double)_liveRate;
                double fitT0 = 0.0;
                _liveFollow = false;             // a fit is the user's view, not the follow's
                _liveWindowSeconds = span;
                _userPinnedLiveZoom = false;
                if (all.Length > 1)
                {
                    all = LogicFilter.Apply(all, ChannelCatalog.DigitalInputCount,
                        _laneMinSamples, _liveChunk, 0, fitBurstStarts, out _laneSuppressed);
                    long droppedPlusSkipped = wrapped + (held - all.Length);
                    // R705f (m-7): safe because this branch requires
                    // all.Length > 1, and a sample cannot exist before
                    // LiveLoop's setup has finished writing _liveChunk.
                    int segOff = _liveChunk > 1 ? (int)(droppedPlusSkipped % _liveChunk) : 0;
                    LaneChart.SetCaptureSegments(_liveChunk, segOff, fitBurstStarts);
                    // R603/D2: Fit used to draw this window starting at 0.0 —
                    // the same lie the live tick told. droppedPlusSkipped is
                    // already the absolute index of the first sample drawn, so
                    // the fitted view sits where the data really is on the
                    // stream clock and agrees with the live axis and the rows.
                    fitT0 = droppedPlusSkipped / (double)_liveRate;
                    LaneChart.ShowCapture(all, _liveRate, fitT0);
                    LaneChart.SetViewWindow(fitT0, fitT0 + span, true);
                }
                SyncRecordNavigator();
                // R705j (LA rendering audit M4): "Hold more than 5M live
                // samples, then Fit ... the relevant action uses Tail(5M) and
                // displays the newest portion, with total held count retained
                // only in the explanatory/status text."
                //
                // The cap stays -- it is a memory budget, and M4 agrees it
                // should ("preserve the existing cap if memory is the
                // constraint, but label the new capture and axis range
                // conspicuously as last 5M"). What was wrong was the WORD.
                // This line called it "the live record" whichever branch ran,
                // so at 12M held the user was told the record was in view
                // while 7M of it was not. The axis was already honest -- span
                // is the tail's own span and fitT0 is where the tail really
                // starts -- which made the sentence the only thing lying.
                bool fitTruncated = held > FitMax;
                HintText.Text = (fitTruncated
                        ? "Fit: the NEWEST " + all.Length.ToString("N0", CultureInfo.InvariantCulture)
                            + " of " + held.ToString("N0", CultureInfo.InvariantCulture)
                            + " held samples ("
                        : "Fit: the live record (")
                    + FormatSeconds(span)
                    + (fitT0 > 0.0 ? ", starting " + FormatSeconds(fitT0) + " into the stream" : string.Empty)
                    + ") in view."
                    + (fitTruncated
                        ? " The earlier " + (held - all.Length).ToString("N0", CultureInfo.InvariantCulture)
                            + " samples are still held and still export \u2014 they are outside this view, not lost."
                        : string.Empty)
                    + " Live is paused; End returns to the newest sample.";
                return;
            }
            HintText.Text = "Fit: nothing captured yet \u2014 press Capture or Live first.";
        }

        /// <summary>Jump to the record's END (where the newest sample is —
        /// the "live" edge of a deep capture).</summary>
        private void OnGoToRecordEnd(object sender, RoutedEventArgs e)
        {
            // R174.1 / R188: End re-arms Live follow while PRESERVING the user's active zoom span!
            if (_capture == null && _liveRecord != null && _liveRecord.Count > 1)
            {
                double liveFrom, liveTo;
                if (LaneChart.TryGetViewWindow(out liveFrom, out liveTo) && liveTo > liveFrom)
                {
                    _liveWindowSeconds = liveTo - liveFrom;
                    _userPinnedLiveZoom = true;
                }
                _liveFollow = true;
                _liveDirty = true;
                OnLiveTick(this, EventArgs.Empty);
                HintText.Text = "End \u2014 riding the newest sample again (zoom span preserved).";
                return;
            }
            if (_capture == null) return;
            double span = _capture.SampleCount / _capture.SampleRateHz;
            double from, to;
            if (!LaneChart.TryGetViewWindow(out from, out to)) { from = 0; to = span; }
            double window = Math.Max(span * 1e-6, to - from);
            LaneChart.SetViewWindow(Math.Max(0, span - window), span, false);
            SyncRecordNavigator();
            UpdateWindowStats();
            HintText.Text = "End of the record — the newest sample is at the right edge (zoom span preserved).";
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            object focused = Keyboard.FocusedElement;
            if (focused is TextBox || focused is ComboBox || focused is System.Windows.Controls.Primitives.ButtonBase
                || focused is Slider || focused is CheckBox || focused is PasswordBox)
            {
                return;   // the control owns its keys
            }
            if (e.Key == Key.Space)
            {
                // F-39: the action writes its own outcome into HintText
                // (captured…, error…, summary…). Only write the key echo
                // when it said nothing, or the echo wipes the error/summary.
                string before = HintText.Text;
                OnCapture(CaptureButton, new RoutedEventArgs());
                e.Handled = true;
                if (HintText.Text == before) HintText.Text = "Space — Capture.";
            }
            else if (e.Key == Key.D)
            {
                if (DecodeButton.IsEnabled)
                {
                    string before = HintText.Text;
                    OnDecode(DecodeButton, new RoutedEventArgs());
                    e.Handled = true;
                    if (HintText.Text == before) HintText.Text = "D — Decode.";
                }
            }
            else if (e.Key == Key.F)
            {
                PatternBox.Focus();
                PatternBox.SelectAll();
                e.Handled = true;
                HintText.Text = "F — pattern search (Enter cycles the matches).";
            }
            else if (e.Key == Key.Home || e.Key == Key.End || e.Key == Key.F2
                || e.Key == Key.Left || e.Key == Key.Right
                || e.Key == Key.Add || e.Key == Key.OemPlus
                || e.Key == Key.Subtract || e.Key == Key.OemMinus)
            {
                // R157: the keyboard drives the record, the way every bench
                // tool does — Home/End the ends, F2 fits, arrows pan by a
                // tenth (Shift: by a page), +/- zoom around the centre.
                NavigateByKey(e.Key);
                e.Handled = true;
            }
        }


        /// <summary>R157: one place for the keyboard's record navigation.</summary>
        private void NavigateByKey(Key key)
        {
            if (_capture == null) { HintText.Text = "Capture first — then Home/End pan the record."; return; }
            double record = _capture.SampleCount / _capture.SampleRateHz;
            double from, to;
            if (!LaneChart.TryGetViewWindow(out from, out to)) { from = 0; to = record; }
            double span = Math.Max(record * 1e-6, to - from);
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            switch (key)
            {
                case Key.Home:
                    LaneChart.SetViewWindow(0, span);
                    HintText.Text = "Home — the start of the record.";
                    break;
                case Key.End:
                    LaneChart.SetViewWindow(Math.Max(0, record - span), record);
                    HintText.Text = "End — the newest sample.";
                    break;
                case Key.F2:
                    LaneChart.SetViewWindow(0, record);
                    HintText.Text = "F2 — the whole record.";
                    break;
                case Key.Left:
                case Key.Right:
                    double step = span * (shift ? 1.0 : 0.1) * (key == Key.Left ? -1.0 : 1.0);
                    double start = Math.Max(0, Math.Min(record - span, from + step));
                    LaneChart.SetViewWindow(start, start + span);
                    HintText.Text = (key == Key.Left ? "← " : "→ ") + (shift ? "a page" : "a tenth") + " back through the record.";
                    break;
                default:
                    double centre = (from + to) / 2.0;
                    double factor = (key == Key.Add || key == Key.OemPlus) ? 0.5 : 2.0;
                    double newSpan = Math.Max(record * 1e-6, Math.Min(record, span * factor));
                    double newFrom = Math.Max(0, Math.Min(record - newSpan, centre - newSpan / 2.0));
                    LaneChart.SetViewWindow(newFrom, newFrom + newSpan);
                    HintText.Text = (factor < 1 ? "Zoom in" : "Zoom out") + " around the centre.";
                    break;
            }
            SyncRecordNavigator();
        }

        /// <summary>R160/R161: pull a real record from the board's logic engine.
        /// The active board profile selects the groups; the depth is clamped
        /// to the port's own memory and the clamp is SAID, never silent.
        /// Returns null when it could not be done — the caller then leaves the
        /// previous capture alone and the hint says why.</summary>
        private uint[] CaptureFromBoard(int depth, out string sourceName)
        {
            sourceName = "";
            int requestedBoardHz = (int)Math.Round(Fs);
            if (_rateOverCeiling || !LogicLaws.AcceptStandardBoardRate(requestedBoardHz, IsMaxPerfActive()))
            {
                int ceiling = LogicLaws.CeilingForMode(IsMaxPerfActive());
                HintText.Text = "\u26a0 Board capture refused: sample rate "
                    + FormatRate(_rateOverCeiling ? _dialRequestedRate : Fs)
                    + " is outside the standard STM32H743 board window ("
                    + FormatRate(LogicLaws.StandardMinRateHz) + " .. " + FormatRate(ceiling) + "). Adjust the rate"
                    + (!IsMaxPerfActive() && _dialRequestedRate <= LogicLaws.MaxPerfRateHz && Fs >= LogicLaws.StandardMinRateHz
                        ? " or tick Max-performance LA (48 MS/s experimental)."
                        : " into [10 kS/s .. " + FormatRate(ceiling) + "] before running.");
                return null;
            }
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null)
            {
                // R170 (his order: the analyzer is its own instrument): no
                // more "go to Digital Output and open the port there" — this
                // window opens the session itself, then runs this very
                // capture again.
                _captureAfterOpen = true;
                HintText.Text = "Board capture: no session open yet \u2014 opening it from here, then capturing\u2026";
                OnConnectBoard(CaptureButton, new RoutedEventArgs());
                return null;
            }
            int rate = LogicLaws.QuantizeTimerRate((int)Math.Round(Fs));
            int groups = ResolveActiveCaptureGroups();
            int lanes = LogicLaws.CaptureLaneExtent(board.Capabilities, groups);
            if (lanes == 0)
            {
                HintText.Text = "Board capture refused: the selected group width is not described by this board.";
                return null;
            }
            ushort laneMask = ActiveLaneMask16();
            if (laneMask == 0)
            {
                HintText.Text = "Board capture refused: enable at least one lane.";
                return null;
            }
            string depthNote = "";
            int ignoredQualifiers = 0;
            LogicPattern triggerPattern = null;
            int preTriggerSamples = ParseTriggerPreSamples(depth);
            string timeoutLabel = "1 s";
            int timeoutMs = ResolveTriggerTimeoutMs(out timeoutLabel);
            bool autoMode = IsTriggerAutoMode();
            if (TriggerCheck.IsChecked == true)
            {
                triggerPattern = BuildActiveTriggerPattern(out ignoredQualifiers);
            }
            string mpSyncNote = "";
            if ((IsMaxPerfActive() || rate > LogicLaws.MaxRateHz) && !board.IsLogicMaxPerfActive)
            {
                bool mpOk = TryApplyHardwareMaxPerf(true, out mpSyncNote);
                if (!mpOk)
                {
                    HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;
                    return null;
                }
            }
            string laOwner;
            if (!Workbench.Current.TryClaim(WorkbenchResources.BoardLogicHardware,
                WorkbenchInstruments.LogicAnalyzer, out laOwner))
            {
                HintText.Text = "Board capture refused: Logic Analyzer hardware is currently in use by "
                    + (WorkbenchInstruments.LabelOf(laOwner) ?? laOwner) + ".";
                return null;
            }
            uint pullCfg = ActivePullConfig32();
            try
            {
                Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture captured =
                    (triggerPattern != null && !triggerPattern.IsEmpty)
                        ? board.CaptureTriggeredRecord(rate, depth, triggerPattern, preTriggerSamples,
                            groups, laneMask, pullCfg, timeoutMs, autoMode)
                        : depth > LogicLaws.BoardDepthCeiling(groups, board.Capabilities)
                            ? board.CaptureDeepStreamRecord(rate, depth, groups, laneMask, pullCfg)
                            : board.CaptureRecord(rate, depth, 0, 0, 0,
                                LogicLaws.SettleMsFor(depth, rate), groups, laneMask, pullCfg);
                ushort[] span = captured.Words;
                if (triggerPattern != null && !triggerPattern.IsEmpty
                    && !captured.Triggered && !captured.AutoRolled)
                {
                    if (captured.FiniteFallback)
                    {
                        TriggerText.Text = "no trigger in finite snapshot (Normal mode)";
                        HintText.Text = "Streaming unsupported; one finite snapshot did not match the Normal trigger. Previous capture preserved. "
                            + captured.Note;
                    }
                    else
                    {
                        TriggerText.Text = "waiting timed out (" + timeoutLabel + ", Normal mode)";
                        HintText.Text = "Normal trigger (" + DescribeTriggerPattern(triggerPattern)
                            + ") did not fire within " + timeoutLabel + " \u2014 previous capture preserved."
                            + (string.IsNullOrEmpty(captured.Note) ? "" : " " + captured.Note);
                    }
                    return null;
                }
                if (captured.Clamped)
                {
                    depthNote = " (the requested "
                        + captured.RequestedDepth.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples exceed the board's own budget of "
                        + captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture)
                        + " for " + lanes.ToString(CultureInfo.InvariantCulture)
                        + " lanes — the record is that long, not longer)";
                }
                if (span == null || span.Length == 0)
                {
                    HintText.Text = "Board capture: the engine returned no samples — "
                        + (string.IsNullOrEmpty(captured.Note) ? "the record was empty" : captured.Note)
                        + ". The previous capture is untouched; the board is fine, its record was empty.";
                    return null;
                }
                var words = new uint[span.Length];
                for (int i = 0; i < span.Length; i++)
                {
                    words[i] = span[i];
                }
                int actualRate = captured.ActualRateHz > 0 ? captured.ActualRateHz : rate;
                _captureRate = actualRate;
                if (captured.Triggered && captured.TriggerSampleIndex >= 0)
                {
                    int tIdx = captured.TriggerSampleIndex;
                    _pendingTriggerMarkerSec = tIdx / (double)actualRate;
                    _pendingTriggerMarkerLabel = "T \u00b7 " + DescribeTriggerPattern(triggerPattern);
                    TriggerText.Text = "trigger @ sample "
                        + tIdx.ToString(CultureInfo.InvariantCulture)
                        + " \u00b7 t = " + FormatSeconds(tIdx / (double)actualRate)
                        + " \u00b7 pre " + tIdx.ToString(CultureInfo.InvariantCulture)
                        + " \u00b7 " + (words.Length - tIdx).ToString("N0", CultureInfo.InvariantCulture)
                        + " post-trigger samples";
                }
                else if (captured.AutoRolled)
                {
                    _pendingTriggerMarkerSec = null;
                    _pendingTriggerMarkerLabel = null;
                    TriggerText.Text = captured.FiniteFallback
                        ? "auto (no match in finite snapshot \u2014 free-run)"
                        : "auto (no match in " + timeoutLabel + " \u2014 free-run)";
                }
                if (CaptureFacts != null)
                {
                    CaptureFacts.Text = span.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples of " + depth.ToString("N0", CultureInfo.InvariantCulture)
                        + " requested"
                        + (captured.HostAssembled
                            ? " (HOST stream; board ring "
                                + (captured.DepthMax > 0
                                    ? captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture)
                                    : "unreported") + ")"
                            : captured.Clamped
                                ? " (board budget " + captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture) + ")"
                                : "")
                        + " \u00b7 " + FormatRate(actualRate)
                        + " \u00b7 " + FormatSeconds(span.Length / (double)actualRate);
                }
                sourceName = "the board's logic engine \u2014 " + span.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples at " + actualRate.ToString("N0", CultureInfo.InvariantCulture) + " S/s, "
                    + lanes.ToString(CultureInfo.InvariantCulture) + " lanes"
                    + (LogicLaws.IsStm32BoardProfile(board.Capabilities) ? " (Port H)" : " (advertised profile)")
                    + (captured.Triggered ? (", triggered on " + DescribeTriggerPattern(triggerPattern))
                        : (captured.AutoRolled ? ", auto free-run" : ", untriggered"))
                    + (captured.HostAssembled ? ", HOST-assembled stream (not board SRAM)" : "");
                if (!string.IsNullOrEmpty(captured.Note))
                {
                    depthNote = depthNote + " (" + captured.Note + ")";
                    // PublishCapture replaces HintText; carry acquisition
                    // limitations into its final, visible source description.
                    sourceName += " [" + captured.Note + "]";
                }
                if (depthNote.Length != 0 || ignoredQualifiers != 0)
                {
                    HintText.Text = "Board capture:" + depthNote
                        + (ignoredQualifiers != 0
                            ? " " + ignoredQualifiers.ToString(CultureInfo.InvariantCulture)
                                + " trigger condition(s) sat on lanes switched off and were skipped."
                            : "");
                }
                return words;
            }
            catch (Exception ex)
            {
                // R170: name the failing step and STOP guessing about the
                // flash. Only the ARM/LOGIC family answers ST_UNSUPPORTED
                // ("0x07"), and that is the one sentence that may mention it.
                string text = "Board capture failed: " + ex.Message;
                if (ex.Message.IndexOf("0x07", StringComparison.OrdinalIgnoreCase) >= 0
                    || ex.Message.IndexOf("unsupported", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    text = text + " — status 0x07 is the ONE 'no engine' answer: this flash predates R160.";
                }
                else if (ex.Message.IndexOf("the port says:", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // R171.2: the refusal's body named the exact call — nothing
                    // here may second-guess it (the flash is the board's own).
                    text = text + " — that is the BOARD's own diagnosis of the failing call; "
                        + "the previous capture is untouched.";
                }
                else
                {
                    text = text + " — the board did not name the failing call (a flash before "
                        + "R171.2); capture stopped and the previous data is untouched.";
                }
                HintText.Text = text;
                return null;
            }
            finally
            {
                Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
            }
        }

        private void StartAsyncBoardCapture(int depth)
        {
            int requestedBoardHz = (int)Math.Round(Fs);
            if (_rateOverCeiling || !LogicLaws.AcceptStandardBoardRate(requestedBoardHz, IsMaxPerfActive()))
            {
                int ceiling = LogicLaws.CeilingForMode(IsMaxPerfActive());
                HintText.Text = "\u26a0 Board capture refused: sample rate "
                    + FormatRate(_rateOverCeiling ? _dialRequestedRate : Fs)
                    + " is outside the standard STM32H743 board window ("
                    + FormatRate(LogicLaws.StandardMinRateHz) + " .. " + FormatRate(ceiling) + "). Adjust the rate"
                    + (!IsMaxPerfActive() && _dialRequestedRate <= LogicLaws.MaxPerfRateHz && Fs >= LogicLaws.StandardMinRateHz
                        ? " or tick Max-performance LA (48 MS/s experimental)."
                        : " into [10 kS/s .. " + FormatRate(ceiling) + "] before running.");
                return;
            }
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null)
            {
                _captureAfterOpen = true;
                HintText.Text = "Board capture: no session open yet \u2014 opening it from here, then capturing\u2026";
                OnConnectBoard(CaptureButton, new RoutedEventArgs());
                return;
            }
            int rate = LogicLaws.QuantizeTimerRate((int)Math.Round(Fs));
            int groups = ResolveActiveCaptureGroups();
            int lanes = LogicLaws.CaptureLaneExtent(board.Capabilities, groups);
            if (lanes == 0)
            {
                HintText.Text = "Board capture refused: the selected group width is not described by this board.";
                return;
            }
            ushort laneMask = ActiveLaneMask16();
            if (laneMask == 0)
            {
                HintText.Text = "Board capture refused: enable at least one lane.";
                return;
            }
            int ignoredQualifiers = 0;
            LogicPattern triggerPattern = null;
            int preTriggerSamples = ParseTriggerPreSamples(depth);
            string timeoutLabel = "1 s";
            int timeoutMs = ResolveTriggerTimeoutMs(out timeoutLabel);
            bool autoMode = IsTriggerAutoMode();
            if (TriggerCheck.IsChecked == true)
            {
                triggerPattern = BuildActiveTriggerPattern(out ignoredQualifiers);
            }
            bool useArmedTrigger = triggerPattern != null && !triggerPattern.IsEmpty;
            string triggerDesc = useArmedTrigger ? DescribeTriggerPattern(triggerPattern) : "";
            string mpSyncNote = "";
            if ((IsMaxPerfActive() || rate > LogicLaws.MaxRateHz) && !board.IsLogicMaxPerfActive)
            {
                bool mpOk = TryApplyHardwareMaxPerf(true, out mpSyncNote);
                if (!mpOk)
                {
                    HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;
                    return;
                }
            }
            string laOwner;
            if (!Workbench.Current.TryClaim(WorkbenchResources.BoardLogicHardware,
                WorkbenchInstruments.LogicAnalyzer, out laOwner))
            {
                HintText.Text = "Board capture refused: Logic Analyzer hardware is currently in use by "
                    + (WorkbenchInstruments.LabelOf(laOwner) ?? laOwner) + ".";
                return;
            }
            uint pullCfg = ActivePullConfig32();

            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = board.Capabilities;
            int effDepthHint = Math.Min(depth, LogicLaws.BoardDepthCeiling(groups, caps));
            int settleMs = LogicLaws.SettleMsFor(depth, rate);

            _boardCaptureBusy = true;
            _boardCaptureCancel = false;
            _boardCaptureRateHz = rate;
            // Even the 100k preset exceeds the board's ~65k single-shot
            // ring. Route EVERY larger request through host accumulation;
            // a requested depth is never silently clamped to board SRAM.
            bool deepStreamCapture = !useArmedTrigger && depth > effDepthHint;
            _boardCaptureExpectedSec = useArmedTrigger
                ? (timeoutMs / 1000.0)
                : Math.Max(0.05, (deepStreamCapture ? depth : effDepthHint)
                    / (double)Math.Max(1, rate));
            _boardCaptureStopwatch.Restart();

            CaptureButton.Content = "\u2715 Cancel";
            LiveButton.IsEnabled = false;
            if (QuickLiveButton != null) QuickLiveButton.IsEnabled = false;
            if (useArmedTrigger && TriggerText != null)
            {
                TriggerText.Text = "armed (" + triggerDesc + ") \u2014 waiting\u2026";
            }
            HintText.Text = useArmedTrigger
                ? ("Armed for trigger [" + triggerDesc + "] @ " + FormatRate(rate)
                    + " (wait up to " + timeoutLabel + ", pre " + preTriggerSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + ") \u2014 send signal now or click \u2715 Cancel\u2026")
                : ("Capturing board @ " + FormatRate(rate)
                    + " (" + FormatSeconds(_boardCaptureExpectedSec) + " record) \u2014 click \u2715 Cancel to abort\u2026");

            if (_boardCaptureProgressTimer == null)
            {
                _boardCaptureProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _boardCaptureProgressTimer.Tick += delegate
                {
                    if (!_boardCaptureBusy) return;
                    double elapsed = _boardCaptureStopwatch.Elapsed.TotalSeconds;
                    HintText.Text = "Capturing board @ " + FormatRate(_boardCaptureRateHz)
                        + " (" + elapsed.ToString("0.0", CultureInfo.InvariantCulture)
                        + " / " + _boardCaptureExpectedSec.ToString("0.0", CultureInfo.InvariantCulture)
                        + " s) \u2014 UI unlocked; click \u2715 Cancel to abort\u2026";
                };
            }
            _boardCaptureProgressTimer.Start();

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture captured = default(Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture);
                uint[] expandedWords = null;
                Exception workerEx = null;
                try
                {
                    captured = useArmedTrigger
                        ? board.CaptureTriggeredRecord(
                            rate, depth, triggerPattern, preTriggerSamples,
                            groups, laneMask, pullCfg, timeoutMs, autoMode,
                            delegate { return _boardCaptureCancel; })
                        : deepStreamCapture
                            ? board.CaptureDeepStreamRecord(rate, depth, groups, laneMask, pullCfg,
                                delegate { return _boardCaptureCancel; })
                            : board.CaptureRecord(
                                rate, depth, 0, 0, 0,
                                settleMs, groups, laneMask, pullCfg,
                                delegate { return _boardCaptureCancel; });
                    // Deep captures are converted off the dispatcher: a 50 M
                    // ushort -> uint expansion otherwise blocks every UI event.
                    if (!_boardCaptureCancel && captured != null && captured.Words != null && captured.Words.Length > 0)
                    {
                        ushort[] raw = captured.Words;
                        expandedWords = new uint[raw.Length];
                        for (int i = 0; i < raw.Length; i++) expandedWords[i] = raw[i];
                    }
                }
                catch (Exception ex)
                {
                    // Set this before posting the UI completion. Close can
                    // race that post; a failed STOP must retain MaxPerf even
                    // when the window has already started shutting down.
                    if (ex is Enf.OcsFFT.Transport.EnfDevice.LogicStopUnconfirmedException)
                        _logicStopUnconfirmed = true;
                    workerEx = ex;
                }
                finally
                {
                    Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
                }

                Dispatcher.BeginInvoke(new Action(async delegate
                {
                    // Closing cancels the worker but its completion may still
                    // be queued on this dispatcher; never publish into a
                    // window whose view/lifetime has ended.
                    if (_analyzerClosed) return;
                    _boardCaptureBusy = false;
                    if (_boardCaptureProgressTimer != null) _boardCaptureProgressTimer.Stop();
                    CaptureButton.Content = "Capture";
                    LiveButton.IsEnabled = true;
                    if (QuickLiveButton != null) QuickLiveButton.IsEnabled = true;

                    // Cancellation does not turn a failed STOP acknowledgement
                    // into a clean disarm. Hold the rail and require a confirmed
                    // retry before either the next finite or Live arm.
                    if (workerEx is Enf.OcsFFT.Transport.EnfDevice.LogicStopUnconfirmedException)
                    {
                        _logicStopUnconfirmed = true;
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        HintText.Text = workerEx.Message
                            + " — previous capture retained; another arm requires a confirmed STOP.";
                        return;
                    }
                    if (_boardCaptureCancel)
                    {
                        if (useArmedTrigger && TriggerText != null) TriggerText.Text = "cancelled";
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        HintText.Text = "Board capture cancelled cleanly \u2014 previous capture preserved.";
                        return;
                    }
                    if (workerEx != null)
                    {
                        string text = "Board capture failed: " + workerEx.Message;
                        if (workerEx.Message.IndexOf("0x07", StringComparison.OrdinalIgnoreCase) >= 0
                            || workerEx.Message.IndexOf("unsupported", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            text = text + " \u2014 status 0x07 is the ONE 'no engine' answer: this flash predates R160.";
                        }
                        else if (workerEx.Message.IndexOf("the port says:", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            text = text + " \u2014 that is the BOARD's own diagnosis of the failing call; the previous capture is untouched.";
                        }
                        else
                        {
                            text = text + " \u2014 capture stopped and the previous data is untouched.";
                        }
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        HintText.Text = text;
                        return;
                    }
                    if (captured == null)
                    {
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        HintText.Text = "Board capture cancelled cleanly \u2014 previous capture preserved.";
                        return;
                    }
                    if (useArmedTrigger && !captured.Triggered && !captured.AutoRolled)
                    {
                        if (captured.FiniteFallback)
                        {
                            if (TriggerText != null) TriggerText.Text = "no trigger in finite snapshot (Normal mode)";
                            HintText.Text = "Streaming unsupported; one finite snapshot did not match the Normal trigger. Previous capture kept. "
                                + captured.Note;
                        }
                        else
                        {
                            if (TriggerText != null) TriggerText.Text = "waiting timed out (" + timeoutLabel + ", Normal mode)";
                            HintText.Text = "Normal trigger [" + triggerDesc + "] did not fire within "
                                + timeoutLabel + " \u2014 capture disarmed cleanly; previous capture kept."
                                + (string.IsNullOrEmpty(captured.Note) ? "" : " " + captured.Note);
                        }
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        return;
                    }

                    string depthNote = "";
                    ushort[] span = captured.Words;
                    if (captured.Clamped)
                    {
                        depthNote = " (the requested "
                            + captured.RequestedDepth.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples exceed the board's own budget of "
                            + captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture)
                            + " for " + lanes.ToString(CultureInfo.InvariantCulture)
                            + " lanes \u2014 the record is that long, not longer)";
                    }
                    if (span == null || span.Length == 0)
                    {
                        HintText.Text = "Board capture: the engine returned no samples \u2014 "
                            + (string.IsNullOrEmpty(captured.Note) ? "the record was empty" : captured.Note)
                            + ". The previous capture is untouched; the board is fine, its record was empty.";
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        return;
                    }
                    uint[] words = expandedWords;
                    if (words == null || words.Length != span.Length)
                    {
                        HintText.Text = "Board capture conversion incomplete; previous capture preserved.";
                        if (_finiteGateArmed) RestorePreviousFiniteGateDisplay();
                        return;
                    }

                    int actualRate = captured.ActualRateHz > 0 ? captured.ActualRateHz : rate;
                    _captureRate = actualRate;
                    if (CaptureFacts != null)
                    {
                        CaptureFacts.Text = span.Length.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples of " + depth.ToString("N0", CultureInfo.InvariantCulture)
                            + " requested"
                            + (captured.HostAssembled
                                ? " (HOST stream; board ring "
                                    + (captured.DepthMax > 0
                                        ? captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture)
                                        : "unreported") + ")"
                                : captured.Clamped
                                    ? " (board budget " + captured.DepthMax.ToString("N0", CultureInfo.InvariantCulture) + ")"
                                    : "")
                            + " \u00b7 " + FormatRate(actualRate)
                            + " \u00b7 " + FormatSeconds(span.Length / (double)actualRate);
                    }
                    string sourceName = "the board's logic engine \u2014 " + span.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples at " + actualRate.ToString("N0", CultureInfo.InvariantCulture) + " S/s, "
                        + lanes.ToString(CultureInfo.InvariantCulture) + " lanes"
                        + (LogicLaws.IsStm32BoardProfile(board.Capabilities) ? " (Port H)" : " (advertised profile)")
                        + (captured.Triggered ? (", triggered on " + triggerDesc)
                            : (captured.AutoRolled ? ", auto free-run" : ", untriggered"))
                        + (captured.HostAssembled ? ", HOST-assembled stream (not board SRAM)" : "");
                    if (!string.IsNullOrEmpty(captured.Note))
                    {
                        depthNote = depthNote + " (" + captured.Note + ")";
                        // PublishCapture replaces HintText; retain the note
                        // in its final, visible source description.
                        sourceName += " [" + captured.Note + "]";
                    }
                    if (depthNote.Length != 0 || ignoredQualifiers != 0)
                    {
                        HintText.Text = "Board capture:" + depthNote
                            + (ignoredQualifiers != 0
                                ? " " + ignoredQualifiers.ToString(CultureInfo.InvariantCulture)
                                    + " trigger condition(s) sat on lanes switched off and were skipped."
                                : "");
                    }
                    if (useArmedTrigger && (captured.Triggered || captured.AutoRolled))
                    {
                        if (captured.Triggered && captured.TriggerSampleIndex >= 0)
                        {
                            int tIdx = captured.TriggerSampleIndex;
                            _pendingTriggerMarkerSec = tIdx / (double)actualRate;
                            _pendingTriggerMarkerLabel = "T \u00b7 " + triggerDesc;
                            TriggerText.Text = "trigger @ sample "
                                + tIdx.ToString(CultureInfo.InvariantCulture)
                                + " (in-window " + tIdx.ToString(CultureInfo.InvariantCulture) + ")"
                                + " \u00b7 t = " + FormatSeconds(tIdx / (double)actualRate)
                                + " \u00b7 pre " + tIdx.ToString(CultureInfo.InvariantCulture)
                                + " \u00b7 " + (words.Length - tIdx).ToString("N0", CultureInfo.InvariantCulture)
                                + " post-trigger samples"
                                + (captured.RangeEndSampleIndex >= 0
                                    ? " \u00b7 end @ sample " + captured.RangeEndSampleIndex.ToString(CultureInfo.InvariantCulture)
                                    : "");
                        }
                        else
                        {
                            _pendingTriggerMarkerSec = null;
                            _pendingTriggerMarkerLabel = null;
                            TriggerText.Text = captured.FiniteFallback
                                ? "auto (no match in finite snapshot \u2014 free-run)"
                                : "auto (no match in " + timeoutLabel + " \u2014 free-run)";
                        }
                        _rawSegmentLength = 0;
                        _rawSegmentOffset = 0;
                        _rawSegmentStarts = null;
            _rawSegmentGaps = null;
                        _rawStartSample = 0;
                        _rawElapsedStartSample = null;
                        if (!await TryPublishFiniteGate(words, sourceName, lanes, actualRate))
                            PublishCapture(words, depth, sourceName, recordLanes: lanes);
                        return;
                    }
                    await FinishTriggeredPublish(words, depth, sourceName, lanes);
                }));
            });
        }

        // XAML's lexical handler guards inspect this paired file. The
        // decoded gate implementation itself stays in its own partial.
        private void OnChooseGateFile(object sender, RoutedEventArgs e)
        {
            ChooseGateFile(sender, e);
        }

        private void OnGateRecordChanged(object sender, RoutedEventArgs e)
        {
            RefreshGateRecordChoice();
        }

        private async void OnCapture(object sender, RoutedEventArgs e)
        {
            if (_finiteGateScanBusy)
            {
                if (_finiteGateScanCancellation != null) _finiteGateScanCancellation.Cancel();
                HintText.Text = "Cancelling decoded finite scan; previous capture retained…";
                return;
            }
            if (_boardCaptureBusy)
            {
                _boardCaptureCancel = true;
                HintText.Text = "Cancelling board capture\u2026";
                return;
            }
            // Commands are serialized individually, but SET_LOGIC -> ARM ->
            // STOP is one lease. Never reconfigure the same board while its
            // Live worker still owns it (including the stopping interval).
            if (_liveRunning || _liveStartPending || _liveBoardOpening
                || (_liveWorker != null && _liveWorker.IsAlive))
            {
                HintText.Text = "Capture refused: stop Live and wait for its receive worker to exit first.";
                return;
            }
            _finiteGateArmed = false;
            if (DecodedGateCheck.IsChecked == true)
            {
                try
                {
                    HarvestEditor();
                    _finiteGateJob = SelectedGateJob(GateInstanceCombo.SelectedIndex,
                        ChannelCatalog.DigitalInputCount, "finite-instance-");
                    DecodedGateCondition.Parse(GateStartBox.Text, GateFormat(GateStartFormat));
                    if (!string.IsNullOrWhiteSpace(GateEndBox.Text))
                        DecodedGateCondition.Parse(GateEndBox.Text, GateFormat(GateEndFormat));
                    DecodedValueIgnoreFilter.Parse(GateIgnoreBox.Text);
                    if (GateRecordCheck.IsChecked == true && (string.IsNullOrEmpty(_gateFile)
                        || !string.Equals(System.IO.Path.GetExtension(_gateFile), ".enfla", StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("Choose an .enfla destination before Capture.");
                    if (TriggerCheck.IsChecked == true)
                        throw new ArgumentException("Disable hardware Trigger for the decoded display filter (its settings are preserved).");
                }
                catch (Exception ex) { HintText.Text = "Decoded gate refused: " + ex.Message; return; }
            }
            if (_offlineCaptureLaneCount != 0)
            {
                _offlineCaptureLaneCount = 0;
                SyncHardwareLaCapabilities();
            }
            // R174.10: a held-down instrument is blocked from the board. The
            // LA holds the others down; nothing holds it, but the door is
            // the same one — if a future holder appears, this refuses by name
            // rather than stealing the board underneath it.
            string laHeld = Workbench.Current.DisabledReason(WorkbenchInstruments.LogicAnalyzer);
            if (laHeld != null)
            {
                HintText.Text = "\u26a0 Logic Analyzer held down: " + laHeld
                    + " — the capture is refused while it is held.";
                return;
            }
            int depth = SelectedDepth();
            _finitePreviousIgnore = _displayIgnore;
            _finitePreviousFrom = _displayGateFromSeconds;
            _finitePreviousTo = _displayGateToSeconds;
            _finiteGateArmed = DecodedGateCheck.IsChecked == true;
            _displayIgnore = _finiteGateArmed
                ? DecodedValueIgnoreFilter.Parse(GateIgnoreBox.Text)
                : DecodedValueIgnoreFilter.Parse(null);
            if (_finiteGateArmed)
            {
                _finiteGateStart = DecodedGateCondition.Parse(GateStartBox.Text, GateFormat(GateStartFormat));
                _finiteGateEnd = string.IsNullOrWhiteSpace(GateEndBox.Text) ? null
                    : DecodedGateCondition.Parse(GateEndBox.Text, GateFormat(GateEndFormat));
                _finiteGateRecord = GateRecordCheck.IsChecked == true;
                _finiteGateFile = _gateFile;
                // Keep the previous capture/decoder stack usable during
                // acquisition; PublishCapture replaces it only on success.
                GateStatusText.Text = "Finite decoded settings latched at Capture start";
            }
            uint[] words = null;
            string sourceName = "";
            switch (SourceCombo.SelectedIndex)
            {
                case 0:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.Counter).Generate(depth);
                    sourceName = "counter 0..1023";
                    break;
                case 2:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.Random).Generate(depth);
                    sourceName = "seeded random";
                    break;
                case 3:
                    var pwm = new DigitalBusGenerator(Fs, DigitalBusPattern.PerLinePwm);
                    pwm.SetLine(0, true, 1000, 0.5);
                    pwm.SetLine(1, true, 2000, 0.25);
                    pwm.SetLine(2, true, 500, 0.75);
                    words = pwm.Generate(depth);
                    sourceName = "per-line PWM (D0 1 kHz 50 % · D1 2 kHz 25 % · D2 500 Hz 75 %)";
                    break;
                case 4:
                    // Stage 6.2 demo: a REAL UART stream the decoder can chew —
                    // 'ENF' on D0 (rx) and 'OCS' on D1 (tx) at 100 kbaud
                    // (10 samples per bit at 1 MS/s). The other synthetic
                    // sources are not serial streams; this one exercises the
                    // dual view end-to-end. Selecting it pre-sets the decoder.
                    words = BuildUartDemo(depth, Fs);
                    int uartDemoBaud = (int)Math.Round(Fs / Math.Max(10.0, Fs / 100000.0));
                    sourceName = "UART demo — 'ENF' on D0 · 'OCS' on D1, "
                        + FormatRate(uartDemoBaud) + " 8N1";
                    DecoderCombo.SelectedIndex = 1;
                    LaneCombo.SelectedIndex = 0;   // rx = D0 (the required-pin default anchor)
                    BaudBox.Text = uartDemoBaud.ToString(CultureInfo.InvariantCulture);
                    MapDemoPin(UartDecoder.TxPin, 1);   // D-1: optional pins start unmapped — the demo sets its wiring
                    break;
                case 5:
                    // Stage 6.3 demo: a REAL I2C bus — write 0x01+'B' to 0x50,
                    // then read 0x7F back (NACK on the last byte). SCL on D0,
                    // SDA on D1, 100 kHz (10 samples per clock at 1 MS/s).
                    words = BuildI2cDemo(depth);
                    sourceName = "I²C demo — write to 0x50 then read back, 100 kHz";
                    DecoderCombo.SelectedIndex = 2;
                    LaneCombo.SelectedIndex = 0;   // SCL = D0, SDA = D1
                    break;
                case 6:
                    // Stage 6.4 demo: a REAL SPI bus, mode 0 (CPOL 0 / CPHA 0)
                    // — 'E' 'N' out on MOSI and 0x2A 0x2B back on MISO at
                    // 100 kHz. SCLK D0 · MOSI D1 · MISO D2 · CS D3.
                    words = BuildSpiDemo(depth);
                    sourceName = "SPI demo — 'E' 'N' out · 0x2A 0x2B in, mode 0, 100 kHz";
                    DecoderCombo.SelectedIndex = 3;
                    LaneCombo.SelectedIndex = 0;   // SCLK = D0
                    CpolCombo.SelectedIndex = 0;
                    CphaCombo.SelectedIndex = 0;
                    MapDemoPin(SpiDecoder.MosiPin, 1);   // D-1: the demo's own wiring (optional pins start unmapped)
                    MapDemoPin(SpiDecoder.MisoPin, 2);
                    MapDemoPin(SpiDecoder.CsPin, 3);
                    break;
                case 7:
                    // R155 demo: a REAL Modbus RTU exchange - a read-holding-
                    // registers query and its 10-register response on D0 at
                    // 100 kbaud, separated by honest inter-frame silences
                    // (400 samples > the 385-sample spec boundary).
                    words = BuildModbusDemo(depth);
                    sourceName = "Modbus RTU demo \u2014 query + response, 100 kbaud on D0";
                    DecoderCombo.SelectedIndex = 4;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "100000";
                    break;
                case 8:
                    // R155c demo: a REAL LIN frame -
                    // break (13 bit times) + sync 0x55 + PID 0x50 (id
                    // 0x10) + 2 data bytes + the classic checksum, on D0.
                    // The rate scales with Fs (never below 10 samples/bit);
                    // the baud box is set to the rate actually built.
                    words = BuildLinDemo(depth, Fs);
                    int linDemoBaud = (int)Math.Round(Fs / Math.Max(10.0, Fs / 19200.0));
                    sourceName = "LIN demo — frame id 0x10, " + FormatRate(linDemoBaud) + " on D0";
                    DecoderCombo.SelectedIndex = 7;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = linDemoBaud.ToString(CultureInfo.InvariantCulture);
                    break;
                case 9:
                    // R155c demo: a REAL 1-Wire transaction - reset +
                    // presence, 0x33 (read ROM), and a DS18B20 family
                    // ROM (0x28 + serial + a TRUE CRC tail) on D0.
                    words = BuildOneWireDemo(depth);
                    sourceName = "1-Wire demo \u2014 read ROM (DS18B20 family) on D0";
                    DecoderCombo.SelectedIndex = 8;
                    LaneCombo.SelectedIndex = 0;
                    break;
                case 10:
                    // R156 demo: a REAL CAN frame on a raw lane - id
                    // 0x123, 8 zero bytes (a stuffing workhorse: 14
                    // stuff bits on the wire), the CRC computed with
                    // CanWire.Crc15, acked, 125 kbit/s on D0.
                    words = BuildCanDemo(depth);
                    sourceName = "CAN demo \u2014 frame 0x123, 8 bytes, D0";
                    DecoderCombo.SelectedIndex = 9;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "125000";
                    break;
                case 11:
                    // R177 demo: a REAL Philips-I2S stream - a partial
                    // lead word (never completes - never invented), then
                    // L 0x1234 / R 0x5678 / L 0x0ABC / R 0x0DEF, 16-bit
                    // words at a 100 kHz SCK (10 samples per clock at
                    // 1 MS/s). SCK D0, WS D1, SD D2.
                    words = BuildI2sDemo(depth);
                    sourceName = "I\u00b2S demo \u2014 stereo 16-bit words, 100 kHz SCK";
                    DecoderCombo.SelectedIndex = 10;
                    LaneCombo.SelectedIndex = 0;   // SCK = D0
                    I2sFormatCombo.SelectedIndex = 0;
                    I2sBitsBox.Text = "16";
                    break;
                case 12:
                    // R177 demo: a REAL Manchester stream - 'ENF' at
                    // 100 kbit/s on D0, IEEE 802.3 convention (0 =
                    // FALLING mid-bit transition), the burst starting
                    // the documented way (first half at the idle level).
                    // R669 (B24): "rising" here was the pre-R661 wording.
                    words = BuildManchesterDemo(depth);
                    sourceName = "Manchester demo \u2014 'ENF', 100 kbit/s on D0";
                    DecoderCombo.SelectedIndex = 11;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "100000";
                    ManchesterConventionCombo.SelectedIndex = 0;
                    break;
                case 13:
                    // R177 demo: a REAL SMBus exchange - Write Byte
                    // (0x50, cmd 0x01, data 0x2A) and Read Word (cmd
                    // 0x07 -> 0x0242), both with a TRUE PEC computed
                    // with SmbusDecoder.Crc8 (never hand-written).
                    words = BuildSmbusDemo(depth);
                    sourceName = "SMBus demo \u2014 Write Byte + Read Word, PEC on";
                    DecoderCombo.SelectedIndex = 12;
                    LaneCombo.SelectedIndex = 0;   // SCL = D0, SDA = D1
                    SmbusPecCheck.IsChecked = true;
                    break;
                case 14:
                    // R188 demo: a REAL PS/2 keyboard stream - the 'E' 'N' 'F'
                    // MAKE codes of scancode set 2 (0x24 0x31 0x21) at a 10 kHz
                    // clock (100 samples per period at 1 MS/s), TRUE odd parity,
                    // honest inter-frame gaps. CLK on D0, DAT on D1.
                    words = BuildPs2Demo(depth);
                    sourceName = "PS/2 demo \u2014 'ENF' make codes, 10 kHz clock";
                    DecoderCombo.SelectedIndex = 13;
                    LaneCombo.SelectedIndex = 0;   // CLK = D0, DAT = D1
                    break;
                case 15:
                    // R188 demo: a REAL NEC infrared sequence on a demodulated
                    // line - a button (addr 0x04, cmd 0x08), two repeats, then
                    // an extended-address frame (addr 0xFF with a non-inverted
                    // second byte - the mismatch flag is the point).
                    words = BuildNecIrDemo(depth);
                    sourceName = "NEC-IR demo \u2014 button + repeats + extended address";
                    DecoderCombo.SelectedIndex = 14;
                    LaneCombo.SelectedIndex = 0;
                    NecToleranceBox.Text = "25";
                    break;
                case 16:
                    // R189 demo: a REAL DMX512 frame at the spec rate - the
                    // 88 us break, the MAB, start code 0x00 and an 8-slot
                    // chase (a moving bright pixel), 250 kbaud 8N2 on D0.
                    words = BuildDmxDemo(depth);
                    sourceName = "DMX512 demo \u2014 SC 0x00 + an 8-slot chase, 250 kbaud on D0";
                    DecoderCombo.SelectedIndex = 15;
                    LaneCombo.SelectedIndex = 0;
                    DmxBaudBox.Text = "250000";
                    break;
                case 17:
                    // R189 demo: a REAL JTAG TAP session - the 5xTMS=1 reset
                    // burst, IR shift 0x02 (the IDCODE instruction), then a
                    // 32-bit DR shift whose TDO is a device IDCODE. TCK D0,
                    // TMS D1, TDI D2, TDO D3, a 125 kHz clock (8 samples per
                    // period at 1 MS/s).
                    words = BuildJtagDemo(depth);
                    sourceName = "JTAG demo \u2014 IR 0x02, then the 32-bit DR (an IDCODE read)";
                    DecoderCombo.SelectedIndex = 16;
                    LaneCombo.SelectedIndex = 0;   // TCK = D0
                    MapDemoPin(JtagDecoder.TdiPin, 2);   // D-1: the demo's own wiring (optional pins start unmapped)
                    MapDemoPin(JtagDecoder.TdoPin, 3);
                    break;
                case 18:
                    // R192 demo: a REAL CAN FD frame with the bit-rate
                    // switch - id 0x123, DLC 9 (the FD step: 12 data
                    // bytes), a BRS hop from 125 kbit/s to 500 kbit/s
                    // (8 -> 2 samples per bit at 1 MS/s), the gray-code
                    // stuff count, a CRC-17 computed with CanFdWire.Crc17,
                    // fixed stuff bits in the CRC field, acked, on D0.
                    words = BuildCanFdDemo(depth);
                    sourceName = "CAN FD demo \u2014 BRS 125k\u2192500k, frame 0x123 with 12 data bytes, D0";
                    DecoderCombo.SelectedIndex = 17;
                    LaneCombo.SelectedIndex = 0;   // rx = D0
                    FdArbBox.Text = "125000";
                    FdDataBox.Text = "500000";
                    break;
                case 19:
                    if (!ConfirmPreviousLogicStop(Enf.OcsFFT.App.Services.BoardSession.UsableDevice)) return;
                    // R160 / R188: Non-blocking off-UI-thread board capture so low sample rates
                    // (e.g. 10 kS/s @ 65,504 pts = 6.55 s) keep the WPF UI 60 fps responsive with ✕ Cancel!
                    if (!Dispatcher.CheckAccess())
                    {
                        words = CaptureFromBoard(depth, out sourceName);
                        if (words == null) return;
                        break;
                    }
                    StartAsyncBoardCapture(depth);
                    return;
                case SimulatedSourceIndex:
                    // R290 (HIS ORDER): the simulator's OWN digital engine, so a
                    // student with no board can run every decoder above. It is the
                    // same engine the simulator panel configures -- pattern, bit
                    // rate, payload and seed all come from there -- so what the
                    // analyzer captures is what that panel says it is generating,
                    // not a second, private generator that happens to look alike.
                    words = BuildSimulatedDigitalCapture(depth, out sourceName);
                    if (words == null) return;
                    break;
                default:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.WalkingOne).Generate(depth);
                    sourceName = "walking one";
                    break;
            }

            int? boardLaneExtent = SourceCombo.SelectedIndex == BoardSourceIndex
                ? (int?)LogicLaws.CaptureLaneExtent(CurrentBoardCapabilities(), ResolveActiveCaptureGroups()) : null;
            if (SourceCombo.SelectedIndex != BoardSourceIndex)
            {
                // New synthetic records follow the same profile. Existing
                // wide files are never modified by this generation path.
                int lanes = EffectiveActiveLanes();
                uint allowed = (1u << lanes) - 1u;
                for (int i = 0; i < words.Length; i++) words[i] &= allowed;
                boardLaneExtent = lanes;
            }
            await FinishTriggeredPublish(words, depth, sourceName, boardLaneExtent);
        }

        /// <summary>
        /// R290: capture from the simulator's digital engine.
        ///
        /// The engine is CLOSED-FORM -- LinesAt(long) is a pure function of the
        /// sample index -- so this walks the record once and packs each sample's
        /// eight lanes into the analyzer's word layout. Nothing is buffered
        /// between captures and the same index always gives the same byte, which
        /// is the property the whole simulator rests on: a second capture at the
        /// same settings must decode identically or no log is comparable.
        ///
        /// EIGHT lanes come out, SEVEN are drawn. That is deliberate and he asked
        /// for both numbers: the engine has eight (it is a general digital block),
        /// the analyzer's panel has seven because that is what the board's Port H
        /// exposes, and the eighth is simply not shown rather than being quietly
        /// dropped from the engine.
        /// </summary>
        private uint[] BuildSimulatedDigitalCapture(int depth, out string sourceName)
        {
            sourceName = "";
            // R291: THE PLAN THE SIMULATOR PANEL DRAWS, not a pattern of our own.
            // His model is a set of independent engines on runs of lanes, so the
            // analyzer composes from that plan; a second generator here would agree
            // with the panel only until somebody moved a lane.
            var plan = Services.BoardSession.CurrentLanePlan;
            if (plan == null)
            {
                HintText.Text = "the simulator panel has published no valid lane plan. "
                    + "Open the simulated bench and give a role to at least one lane "
                    + "— capturing from a plan of my own would be a second generator "
                    + "and would disagree with the picture you are looking at.";
                return null;
            }

            double worst = plan.WorstSamplesPerBit(Fs);
            if (worst > 0.0 && worst < 2.0)
            {
                // Refuse rather than hand back a record that decodes as noise. The
                // plan is telling the truth about its own bit rate, and a capture
                // that cannot decode is worse than a named refusal.
                HintText.Text = "UNDER-SAMPLED: the tightest engine in the panel's plan "
                    + "(the one with the fewest samples per bit) has "
                    + worst.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + " samples per bit at " + Fs.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " S/s. Raise the rate or lower that bit rate — a capture here "
                    + "would decode as garbage, and returning it would be the lie.";
                return null;
            }

            var words = new uint[depth];
            for (int i = 0; i < depth; i++)
                words[i] = plan.LinesAt(i);

            var sb = new StringBuilder();
            sb.Append("simulated digital — ")
              .Append(plan.Groups.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
              .Append(" engine(s) from the bench panel: ");
            for (int g = 0; g < plan.Groups.Length; g++)
            {
                if (g > 0) sb.Append(" · ");
                var group = plan.Groups[g];
                sb.Append(group.Role).Append(" on D").Append(group.StartLane);
                int extra = group.LanesNeeded - 1;
                if (extra > 0) sb.Append("-D").Append(group.StartLane + extra);
                sb.Append(" at ").Append(group.BitRateHz.ToString("0.###",
                    System.Globalization.CultureInfo.InvariantCulture)).Append(" bit/s");
            }
            sourceName = sb.ToString();
            return words;
        }

        private async System.Threading.Tasks.Task FinishTriggeredPublish(uint[] words, int depth, string sourceName, int? recordLanes = null)
        {

            // ------------------------------------------------------------------
            // Pattern trigger (6.5): when armed and a lane is qualified, the
            // capture is SLICED at the first match — t = 0 is the trigger
            // moment. No match -> honest abort (the previous capture stays).
            // All X -> not a condition: captured untriggered, hint says so.
            // ------------------------------------------------------------------
            if (TriggerCheck.IsChecked == true)
            {
                int ignoredOff;
                LogicPattern pattern = BuildActiveTriggerPattern(out ignoredOff);
                if (pattern.IsEmpty)
                {
                    _pendingTriggerMarkerSec = null;
                    _pendingTriggerMarkerLabel = null;
                    TriggerText.Text = "all X — captured untriggered";
                }
                else
                {
                    var fullCapture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
                    int triggerIndex = LogicTrigger.Find(fullCapture, pattern, 0);
                    if (triggerIndex < 0)
                    {
                        if (IsTriggerAutoMode())
                        {
                            _pendingTriggerMarkerSec = null;
                            _pendingTriggerMarkerLabel = null;
                            TriggerText.Text = "auto (no match in window \u2014 free-run)";
                        }
                        else
                        {
                            HintText.Text = "Trigger pattern not found in "
                                + depth.ToString("N0", CultureInfo.InvariantCulture)
                                + " samples — capture aborted (the previous capture is kept).";
                            return;
                        }
                    }
                    else
                    {
                        // R106 (S17b4-04, his V2 audit): THE PRE-TRIGGER — the
                        // old slice started AT the match (zero pre-trigger
                        // samples; TriggeredWordAcquisition had a pre-trigger
                        // the UI never used). THE LAW: the window starts at
                        // max(0, trigger - pre) — the pre-trigger samples are
                        // KEPT, and the readout names the in-window index.
                        int preTrigger = 0;
                        string rawPre = (TriggerPreBox.Text ?? "0").Trim();
                        if (!int.TryParse(rawPre,
                            NumberStyles.Integer, CultureInfo.InvariantCulture, out preTrigger))
                        {
                            preTrigger = ParseTriggerPreSamples(words.Length);
                        }
                        if (preTrigger < 0) preTrigger = 0;
                        if (preTrigger > triggerIndex) preTrigger = triggerIndex;
                        int windowStart = triggerIndex - preTrigger;
                        var sliced = new uint[words.Length - windowStart];
                        Array.Copy(words, windowStart, sliced, 0, sliced.Length);
                        words = sliced;
                        _pendingTriggerMarkerSec = preTrigger / Fs;
                        _pendingTriggerMarkerLabel = "T \u00b7 " + DescribeTriggerPattern(pattern);
                        TriggerText.Text = "trigger @ sample "
                            + triggerIndex.ToString(CultureInfo.InvariantCulture)
                            + " (in-window " + preTrigger.ToString(CultureInfo.InvariantCulture) + ")"
                            + " · t = " + FormatSeconds(triggerIndex / Fs)
                            + " · pre " + preTrigger.ToString(CultureInfo.InvariantCulture)
                            + " · " + sliced.Length.ToString("N0", CultureInfo.InvariantCulture)
                            + " post-trigger samples";
                    }
                }
            }
            else
            {
                _pendingTriggerMarkerSec = null;
                _pendingTriggerMarkerLabel = null;
                TriggerText.Text = "untriggered";
            }

            _rawSegmentLength = 0;
            _rawSegmentOffset = 0;
            _rawSegmentStarts = null;
            _rawSegmentGaps = null;
            _rawStartSample = 0;
            _rawElapsedStartSample = null;
            if (!await TryPublishFiniteGate(words, sourceName,
                recordLanes ?? ChannelCatalog.DigitalInputCount, Fs))
                PublishCapture(words, depth, sourceName, recordLanes: recordLanes);
        }

        /// <summary>R170 (his order: the analyzer is its own instrument,
        /// and a capture can be a LIVE record's tail): ONE publish door —
        /// every path that has words (a synthetic capture, a finite board
        /// capture, a frozen live record) lands here, so the chart, the
        /// navigator, the window index, the markers and the decoder stack
        /// are set up by the same code, in the same order, every time.</summary>
        private void PublishCapture(uint[] words, int depth, string sourceName,
            double? recordRateHz = null, int? recordLanes = null, bool wordsAreUnfiltered = true,
            bool preserveGateDisplay = false)
        {
            if (_gateStart == null && !_finiteGateArmed && !preserveGateDisplay)
            {
                _displayIgnore = DecodedValueIgnoreFilter.Parse(null);
                _displayGateFromSeconds = _displayGateToSeconds = null;
            }
            if (!preserveGateDisplay)
            {
                // F-31: a fresh publication never inherits the decoded-gate
                // overlay from a previous gated capture/session. The chart is
                //cleared here; callers that genuinely want the overlay (the
                //finite/Live gate paths) set it right after this returns.
                LaneChart.SetDecodedGateOverlay(null, null, 0, null);
            }
            // Re-reading the same raw array retains opaque loaded metadata;
            // a genuinely new capture starts a fresh session configuration.
            if (!_restoringSession && !object.ReferenceEquals(words, _rawWords))
            {
                _loadedSessionConfig = null;
                _loadedSessionCreatedUtc = null;
                _loadedUnavailableAnchor = null;
            }
            double publishedRate = recordRateHz ?? Fs;
            // R174.2 / R182: apply the per-lane glitch filter in a seam-honest
            // pass so multi-burst frozen Live records never smear filter state
            // across DMA burst boundaries.
            _rawWords = words;
            _rawRecordIsUnfiltered = wordsAreUnfiltered;
            int filterRate = (int)Math.Max(1.0, Math.Min(int.MaxValue, Math.Round(publishedRate)));
            ReadLaneSetup(filterRate);
            uint[] shown = LogicFilter.Apply(words, ChannelCatalog.DigitalInputCount,
                _laneMinSamples, _rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts, out _laneSuppressed);
            LaneChart.SetVisibleLanes(LaneVisibility());
            UpdateLaneEdgeCounts(shown, _rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts, filterRate);
            words = shown;
            // R179 / R182: carry exact multi-burst seam metadata when frozen from ● Live
            // so protocol decoders, window stats, exports, and seam-honest
            // LaneMeasurements all read the published capture truthfully.
            _capture = new LogicCapture(words, publishedRate, recordLanes ?? ChannelCatalog.DigitalInputCount)
            {
                SegmentLength = _rawSegmentLength,
                SegmentOffset = _rawSegmentOffset,
                SegmentStarts = _rawSegmentStarts,
                SegmentGapSamples = _rawSegmentGaps,
                StartSampleIndex = _rawStartSample,
                ElapsedStartSampleIndex = _rawElapsedStartSample
            };
            _laneEdgeCache.Clear();   // R106: the edge cache dies with its capture
            // Null falls back to uniform seams; an explicit empty array means
            // the record is contiguous and must not be replaced by that fallback.
            LaneChart.SetLiveAvailableSpan(0); // frozen/file capture has finite bounds
            LaneChart.SetCaptureSegments(_rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts);
            LaneChart.ShowCapture(words, publishedRate);   // R85 (S17b5-01/02): the budget FIFO + the pixel-bounded payload — a dense lane can no longer wrap the FIFO and lose its head
            if (_pendingTriggerMarkerSec.HasValue)
            {
                LaneChart.SetTriggerMarker(_pendingTriggerMarkerSec.Value, _pendingTriggerMarkerLabel);
            }
            else
            {
                LaneChart.ClearTriggerMarker();
            }
            // R157: the WHOLE record, with a density profile, so a deep
            // capture stays navigable (the profile is ints-per-column).
            PublishRecordToNavigator(words, publishedRate);
            BuildWindowIndex(words);
            UpdateWindowStats();   // after the index exists (its numbers come from it)
            UpdateDepthReadout();
            DecodeButton.IsEnabled = true;
            DecodeList.ItemsSource = null;
            _decodeRows.Clear();
            _rowSources.Clear();
            _visibleRows.Clear();
            _visibleSources.Clear();
            DecodeCountText.Text = "0 rows";
            ExportDecodeButton.IsEnabled = false;
            LaneChart.ClearDecoderBands();
            ClearFrozenDecoderEvidence();

            FillLaneStatistics();
            HintText.Text = "Captured " + words.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(publishedRate) + " — " + sourceName + ". Drag the A/B markers; they snap to the selected lane's edges.";

            if (MarkerCheck.IsChecked == true)
            {
                // D-5 (his catch: «مارکر یه جای دیگه initial می‌شه، من دستی باید برم پیداش کنم»):
                // the A/B pair is born INSIDE the VISIBLE window (30/70 % of
                // the view — the R271 cursor-basis law, LA edition), never at a
                // quarter of the whole capture where a zoomed view cannot see it.
                double span = (depth - 1) / publishedRate;
                PlaceMarkersInView(span);
            }
            UpdateMarkerReadout();
            bool deferDecode = _deferAutoDecodeOnce;
            _deferAutoDecodeOnce = false;
            if (deferDecode)
            {
                HarvestEditor();
                UpdateLaneBadges();
                RebuildDecoderTabs();
                RebuildTimeline(null);
                HintText.Text = HintText.Text + "  \u00b7  press Decode (or D) to run protocol decoders on this deep record.";
            }
            else
            {
                // D-2 (the real-time direction, his order): the decode RIDES the
                // capture — the stack runs the moment samples land, so the flow
                // reads capture-then-results with no button hunt (the button and
                // the D key stay for re-runs after a config change; the demos
                // preset their own decoders, so their captures decode at once).
                string decodeSummary = RunDecodersCore();
                if (decodeSummary != null)
                {
                    HintText.Text = HintText.Text + "  ·  " + decodeSummary;
                }
            }
            RefreshMeasureCards();   // D-6: the cards re-read the new capture
        }

        // ==================================================================
        // R170 — the board connection (the analyzer opens it itself)
        // ==================================================================
        private void OnUseBoardPort(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            if (app == null || app.Config == null || app.Config.EnfBoard == null) return;
            string reason;
            if (!Enf.OcsFFT.App.Services.BoardSession.TryConfigurePort(
                app.Config.EnfBoard, BoardPortBox.Text, out reason))
            {
                HintText.Text = reason;
                return;
            }
            _displayedPort = app.Config.EnfBoard.Port;
            BoardPortBox.Text = _displayedPort;
            OnConnectBoard(sender, e);
        }

        private void OnBoardMonitorTick(object sender, EventArgs e)
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board != _displayedBoard && !_liveBoardOpening && !_boardCaptureBusy && !_liveRunning)
            {
                _displayedBoard = board;
                // R631: the capability answer belongs to the board that
                // gave it. A new board has not answered anything yet.
                _boardDecodeCaps = null;
                _decodeCapsFor = null;
                RefreshBoardState();
                // R655 (B-5/B15): a board swap can change every one of the
                // three refusals (engine present, wire version, answered at
                // all), so the label has to be re-decided here too.
                RefreshDecodeDecision();
                UpdateWireBudgetText();
                UpdateDecodeViewText();
                if (board != null)
                    HintText.Text = "Board session available — " + DescribeBoard()
                        + ". Choose Capture or Live; no acquisition started automatically.";
                else
                    HintText.Text = "Board session closed or faulted. Capture is stopped; Connect board retries it.";
            }
            var app = Application.Current as App;
            if (app == null || app.Config == null || app.Config.EnfBoard == null) return;
            if (!BoardPortBox.IsKeyboardFocusWithin
                && string.Equals(BoardPortBox.Text, _displayedPort, StringComparison.Ordinal)
                && !string.Equals(_displayedPort, app.Config.EnfBoard.Port, StringComparison.Ordinal))
            {
                _displayedPort = app.Config.EnfBoard.Port;
                BoardPortBox.Text = _displayedPort;
            }
            if (board == null && !_liveBoardOpening && !_boardCaptureBusy && !_liveRunning)
                Enf.OcsFFT.App.Services.BoardSession.RequestAutomaticConnection(app.Config.EnfBoard);
        }

        /// <summary>The board session is the APP's single serial link
        /// (BoardSession). This window BORROWS it — it never closes it — but
        /// it no longer needs anybody else to open it first.</summary>
        private void OnConnectBoard(object sender, RoutedEventArgs e)
        {
            if (Enf.OcsFFT.App.Services.BoardSession.UsableDevice != null)
            {
                NoteBoardForDecodeCaps();   // F-33
                RefreshBoardState();
                string mpReadyNote = "";
                if (IsMaxPerfActive() && !Enf.OcsFFT.App.Services.BoardSession.UsableDevice.IsLogicMaxPerfActive)
                {
                    bool hwMaxPerf = TryApplyHardwareMaxPerf(true, out mpReadyNote);
                    if (!hwMaxPerf)
                    {
                        _liveStartPending = false;
                        _captureAfterOpen = false;
                        HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpReadyNote;
                        return;
                    }
                }
                HintText.Text = "Board: " + DescribeBoard() + mpReadyNote
                    + ". Press \u25cf Live for a continuous record, or Capture for one finite one.";
                // The automatic connector may win between the caller's null
                // check and this method. Preserve the user's pending action.
                if (_liveStartPending)
                {
                    _liveStartPending = false;
                    StartLive();
                }
                else if (_captureAfterOpen)
                {
                    _captureAfterOpen = false;
                    OnCapture(CaptureButton, new RoutedEventArgs());
                }
                return;
            }
            if (_liveBoardOpening) return;
            var app = Application.Current as App;
            EnfBoardSettings configured = app != null && app.Config != null && app.Config.EnfBoard != null
                ? app.Config.EnfBoard : new EnfBoardSettings();
            EnfBoardSettings link = configured.Clone();
            _liveBoardOpening = true;
            BoardButton.IsEnabled = false;
            LiveText.Text = "connecting " + link.Port + "\u2026";
            HintText.Text = "Connecting to the board on " + link.Port
                + " \u2014 serial handshake, UDP bind, PING/GET_INFO. This can take a few seconds.";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try { Enf.OcsFFT.App.Services.BoardSession.EnsureOpenForConfiguredPort(link, configured); }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_analyzerClosed) return;
                    _liveBoardOpening = false;
                    BoardButton.IsEnabled = true;
                    if (failure == null)
                    {
                        NoteBoardForDecodeCaps();   // F-33
                        RefreshBoardState();
                        if (IsMaxPerfActive())
                        {
                            string mpNote;
                            bool hwMaxPerf = TryApplyHardwareMaxPerf(true, out mpNote);
                            if (!hwMaxPerf)
                            {
                                _liveStartPending = false;
                                _captureAfterOpen = false;
                                HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpNote;
                                return;
                            }
                        }
                        HintText.Text = "Board connected \u2014 " + DescribeBoard()
                            + ". \u25cf Live keeps receiving into a " + BudgetText()
                            + " host-side ring; Capture takes one finite record.";
                        if (_liveStartPending)
                        {
                            _liveStartPending = false;
                            StartLive();
                        }
                        else if (_captureAfterOpen)
                        {
                            _captureAfterOpen = false;
                            OnCapture(CaptureButton, new RoutedEventArgs());
                        }
                    }
                    else
                    {
                        _liveStartPending = false;
                        _captureAfterOpen = false;
                        LiveText.Text = "no board";
                        bool useTcpStream = link.DataTransport == Enf.OcsFFT.Core.EnfDataTransport.Tcp;
                        string streamHint = useTcpStream
                            ? "TCP to board " + link.SourceIp + ":"
                                + Enf.OcsFFT.Transport.EnfProtocol.TcpStreamPort.ToString(CultureInfo.InvariantCulture)
                                + " must be reachable with outbound TCP allowed; UDP listen port "
                                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture)
                                + " must be free; inbound UDP must also be allowed if the board is still using UDP for the old-path handshake."
                            : "the firewall allows inbound UDP "
                                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture) + ".";
                        HintText.Text = "Board: not connected \u2014 " + failure
                            + ". Check that the board is powered, its Ethernet reaches this PC, "
                            + link.Port + " is its COM port, and " + streamHint
                            + " Then press Connect board (the synthetic sources need no board).";
                    }
                }));
            });
        }

        /// <summary>R170: switching the source says what that source needs.
        /// The board source is the DEFAULT now, so the window states the
        /// board's presence the moment the combo lands on it.</summary>
        private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HintText == null) return;
            SyncHardwareLaCapabilities();
            if (SourceCombo.SelectedIndex != BoardSourceIndex) return;
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            HintText.Text = board == null
                ? "Source: the board's logic engine \u2014 no session is open yet. Press Connect board "
                    + "(or \u25cf Live, which opens it for you) \u2014 nothing is faked here."
                : "Source: the board's logic engine \u2014 " + DescribeBoard()
                    + ". Capture takes one finite record; \u25cf Live keeps receiving.";
            RefreshBoardState();
        }

        private void RefreshBoardState()
        {
            if (BoardButton == null) return;
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            BoardButton.Content = board == null ? "Connect board" : "Board connected";
            LiveText.Text = board == null ? "no board" : DescribeBoard();
            if (QuickLiveStatusText != null) QuickLiveStatusText.Text = LiveText.Text;
            SyncHardwareLaCapabilities();
        }

        private string DescribeBoard()
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null) return "no board";
            string id = board.Capabilities != null && !string.IsNullOrEmpty(board.Capabilities.DeviceId)
                ? board.Capabilities.DeviceId : "the board";
            string fw = board.Capabilities != null && !string.IsNullOrEmpty(board.Capabilities.Firmware)
                ? " \u00b7 " + board.Capabilities.Firmware : "";
            int laLanes = LogicLaws.DetectedBoardLanes(board.Capabilities);
            return id + fw + " \u00b7 " + laLanes.ToString(CultureInfo.InvariantCulture) + "ch LA";
        }

        private long SelectedBudgetBytes()
        {
            int i = BudgetCombo == null ? 0 : Math.Max(0, BudgetCombo.SelectedIndex);
            if (i >= LiveRecord.BudgetBytes.Length) i = LiveRecord.BudgetBytes.Length - 1;
            return LiveRecord.BudgetBytes[i];
        }

        // The depth menu can request a bigger host window than the independently
        // chosen memory budget. Reserve enough for that many uint samples, never
        // silently advertise 50 M while rotating after the first 26 M.
        private long SelectedLiveBudgetBytes()
        {
            return LogicLaws.HostBudgetForDepth(SelectedBudgetBytes(), SelectedDepth());
        }

        private string BudgetText()
        {
            long bytes = _liveRecord != null && (_liveRunning || _liveRecord.Count > 0)
                ? _liveRecord.CapacitySamples * sizeof(uint) : SelectedLiveBudgetBytes();
            const double GB = 1024.0 * 1024.0 * 1024.0;
            return bytes >= (long)GB
                ? (bytes / GB).ToString("0", CultureInfo.InvariantCulture) + " GB"
                : (bytes / (1024.0 * 1024.0)).ToString("0", CultureInfo.InvariantCulture) + " MB";
        }

        private void OnBudgetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_liveRunning)
            {
                HintText.Text = "Memory budget set to " + BudgetText()
                    + " \u2014 it applies to the NEXT \u25cf Live run (the current ring keeps its own budget).";
            }
            else if (_liveRecord != null)
            {
                _liveRecord = null;   // the next run builds the ring at the new budget
            }
            UpdateLiveText();
        }

        // ==================================================================
        // R170 — the LIVE record (continuous capture, host-side memory)
        // ==================================================================
        private void OnToggleLive(object sender, RoutedEventArgs e)
        {
            if (_liveRunning)
            {
                StopLive(true);
                return;
            }
            if (_rateOverCeiling || !LogicLaws.AcceptStandardBoardRate((int)Math.Round(Fs), IsMaxPerfActive()))
            {
                int ceiling = LogicLaws.CeilingForMode(IsMaxPerfActive());
                HintText.Text = "\u26a0 \u25cf Live refused: sample rate "
                    + FormatRate(_rateOverCeiling ? _dialRequestedRate : Fs)
                    + " is outside the standard STM32H743 board window ("
                    + FormatRate(LogicLaws.StandardMinRateHz) + " .. " + FormatRate(ceiling) + ").";
                return;
            }
            if (Enf.OcsFFT.App.Services.BoardSession.UsableDevice == null)
            {
                _liveStartPending = true;
                HintText.Text = "\u25cf Live needs the board \u2014 opening the session first\u2026";
                OnConnectBoard(sender, e);
                return;
            }
            StartLive();
        }

        // A STOP reply failure is not proof the board stopped. A new arm
        // needs its own confirmed STOP, not a reset of the UI flag.
        private bool ConfirmPreviousLogicStop(Enf.OcsFFT.Transport.EnfDevice board)
        {
            if (!_logicStopUnconfirmed) return true;
            if (board == null) { HintText.Text = "Logic STOP unconfirmed: reconnect and disarm before capture."; return false; }
            try { board.StopLogic(); _logicStopUnconfirmed = false; return true; }
            catch (Exception ex)
            {
                HintText.Text = "Logic STOP still unconfirmed; refusing a new arm: " + ex.Message;
                return false;
            }
        }

        private void StartLive()
        {
            if (_boardCaptureBusy || _finiteGateScanBusy || _captureAfterOpen)
            {
                HintText.Text = "Live refused: a finite capture or its decoded scan still owns this session.";
                return;
            }
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null || !ConfirmPreviousLogicStop(board)) return;
            if (_offlineCaptureLaneCount != 0)
            {
                _offlineCaptureLaneCount = 0;
                SyncHardwareLaCapabilities();
            }
            ReadLaneSetup();
            if (ActiveLaneMask16() == 0)
            {
                HintText.Text = "Live refused: enable at least one lane.";
                return;
            }
            int requestedGroups = ResolveActiveCaptureGroups();
            int requestedExtent = LogicLaws.CaptureLaneExtent(board.Capabilities, requestedGroups);
            if (requestedExtent == 0)
            {
                HintText.Text = "Live refused: the selected group width is not described by this board.";
                return;
            }
            // R619 (audit defect #2, CRITICAL) — the previous run's receive
            // thread must be GONE before a new one is armed. StopLive used to
            // discard Join's result and drop the reference regardless, so a
            // worker still inside a slow board command stayed alive while this
            // thread re-armed _liveStop and started a SECOND producer: two
            // threads appending to one LiveIngestBuffer, which is
            // single-producer by contract, splicing two runs inside one
            // unsealed block. The Transport layer already carries this exact
            // law (UdpDatagramSource.Start throws rather than start a second
            // pump on the same buffer); the UI layer did not. Refuse, name the
            // reason, and let him retry — never corrupt the capture silently.
            if (_liveWorker != null && _liveWorker.IsAlive)
            {
                HintText.Text = "Live refused: the previous run's receive thread has not exited yet "
                    + "(a board command is still in flight). It still owns the ingest buffer, and "
                    + "starting now would put two producers on a single-producer buffer. Retry in a moment.";
                return;
            }
            string laOwner;
            if (!Workbench.Current.TryClaim(WorkbenchResources.BoardLogicHardware,
                WorkbenchInstruments.LogicAnalyzer, out laOwner))
            {
                HintText.Text = "Live refused: Logic Analyzer hardware is currently in use by "
                    + (WorkbenchInstruments.LabelOf(laOwner) ?? laOwner) + ".";
                return;
            }
            _liveWorker = null;
            _liveGroups = requestedGroups;
            _liveLaneExtent = requestedExtent;
            ushort initialMaskSnap = ActiveLaneMask16();
            uint initialPullSnap = ActivePullConfig32();
            lock (_liveHardwareCfgGate)
            {
                _liveHardwareMask = initialMaskSnap;
                _liveHardwarePullCfg = initialPullSnap;
                _liveHardwareCfgDirty = false;
            }
            _liveFreezeLimitSamples = LogicLaws.HostFreezeLimitForDepth(SelectedDepth());
            _liveRecord = new LiveRecord(SelectedLiveBudgetBytes());
            // R588: the in-flight hand-off is sized independently of the
            // retention budget above. 512 MB of backlog is ~6.7 s of slack at
            // the board's fastest logic rate — far more than any repaint.
            _liveIngest = new LiveIngestBuffer();
            System.Threading.Interlocked.Exchange(ref _liveActualRateLatch, 0);
            System.Threading.Interlocked.Exchange(ref _liveIngestRefused, 0);
            _liveClock.Restart();
            _lastLiveDiagMs = -1000;
            _lastLiveDiagTotal = 0;
            _liveMeasuredRxRate = 0.0;
            _liveLaneEdgeSummary = "";
            _lastLiveDecodeScheduleMs = -500;
            _livePushGapSamples = 0L;           // R610: per-run, like the overrun counter
            _livePushGapEvents = 0L;
            _lastDecodeMs = 0L;                 // R609: a new run, no history yet
            _liveDecodeNextAllowedMs = 0L;
            _liveDecodeThrottled = false;
            _liveDecodePending = false;         // R621: no held refresh yet
            _lastDecodeCompletedMs = 0L;
            _lastStalenessPaintMs = 0L;
            _lastLiveEdgeUiMs = -1000;
            _liveStop = false;
            _livePolicyStopped = false;
            _liveDirty = false;
            _livePushedSamples = 0;
            _liveRequestedDepth = SelectedDepth();   // R174.1: the depth applies to LIVE too
            _liveRequestedRate = (int)Math.Round(Fs);
            _liveRate = _liveRequestedRate;         // R174.4: so does the rate
            bool enabledMaxPerfForLive = false;
            if ((IsMaxPerfActive() || _liveRate > LogicLaws.MaxRateHz) && !board.IsLogicMaxPerfActive)
            {
                string mpLiveNote;
                bool mpLiveOk = TryApplyHardwareMaxPerf(true, out mpLiveNote);
                if (!mpLiveOk)
                {
                    Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
                    _liveRecord = null;
                    _liveClock.Stop();
                    HintText.Text = "Live refused: MAXPERF not confirmed." + mpLiveNote;
                    return;
                }
                enabledMaxPerfForLive = true;
            }
            if (!ArmDecodedGate())
            {
                _liveRecord = null;
                _liveIngest = null;
                _liveClock.Stop();
                Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
                // Only roll back an exclusive mode acquired by THIS attempt.
                if (enabledMaxPerfForLive)
                {
                    string rollbackNote;
                    if (!TryApplyHardwareMaxPerf(false, out rollbackNote))
                        HintText.Text += " MAXPERF rollback unconfirmed; disarm/reconnect before retry." + rollbackNote;
                }
                return;
            }
            double existingFrom, existingTo;
            if (!_userPinnedLiveZoom && _capture != null && LaneChart.TryGetViewWindow(out existingFrom, out existingTo) && existingTo > existingFrom)
            {
                double fullCapSpan = _capture.SampleCount / _capture.SampleRateHz;
                if ((existingTo - existingFrom) < fullCapSpan * 0.92)
                {
                    _liveWindowSeconds = existingTo - existingFrom;
                    _userPinnedLiveZoom = true;
                }
            }
            _liveFollow = true;
            if (!_userPinnedLiveZoom || _liveWindowSeconds <= 0.0)
            {
                // Default to a crisp, readable zoomed-in live window (~4096 samples, clamped to [16 samples .. 25 ms])
                double optSamples = Math.Max(16.0, Math.Min(4096.0, _liveRequestedDepth));
                _liveWindowSeconds = Math.Min(0.025, optSamples / Math.Max(1.0, (double)_liveRate));
            }
            _decodeSessionVersion++;
            _liveRunning = true;
            _liveStreamGapless = false;
            _liveWirePath = 0;
            _livePackedPollObserved = false;
            _liveStreamOverruns = 0;
            _lastLiveStatsMs = -1000;
            _rawSegmentLength = 0;
            _rawSegmentOffset = 0;
            _rawSegmentStarts = null;
            _rawSegmentGaps = null;
            _rawStartSample = 0;
            _rawElapsedStartSample = null;
            ReadLaneSetup();
            if (SourceCombo.SelectedIndex != BoardSourceIndex)
            {
                SourceCombo.SelectedIndex = BoardSourceIndex;   // the live record IS the board
            }
            LiveButton.Content = "\u25a0 Stop";
            if (QuickLiveButton != null) QuickLiveButton.Content = "\u25a0 Stop";
            LiveText.Text = "live \u2014 0 samples";
            if (QuickLiveStatusText != null) QuickLiveStatusText.Text = LiveText.Text;
            // the chart goes to its live shape: the whole view is the window
            // on the newest samples, and the record grows under it
            _capture = null;
            foreach (DecoderInstanceCfg inst in _instances)
            {
                inst.LastResult = null;
                inst.LastResultCapture = null;
                inst.LastResultConfig = null;
                inst.LastResultDecoder = null;
            }
            ClearFrozenDecoderEvidence();
            LaneChart.SetCaptureSegments(0, 0);
            LaneChart.ClearAll();
            if (_gateStart != null)
            {
                // A previous capture's decoded rows must not remain visible
                // while the new gate is still waiting for its first Start.
                _decodeRows.Clear(); _rowSources.Clear();
                _visibleRows.Clear(); _visibleSources.Clear();
                DecodeList.ItemsSource = null;
                DecodeCountText.Text = "Waiting for decoded Start";
                ExportDecodeButton.IsEnabled = false;
                RebuildTimeline(null);
            }
            _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LiveTickMs) };
            _liveTimer.Tick += OnLiveTick;
            _liveTimer.Start();
            _liveWorker = new System.Threading.Thread(LiveLoop);
            _liveWorker.IsBackground = true;
            _liveWorker.Name = "ENF logic live";
            _liveWorker.Start();
            string portLabel = _liveLaneExtent.ToString(CultureInfo.InvariantCulture) + "-lane capture word"
                + (LogicLaws.IsStm32BoardProfile(board.Capabilities) ? " (Port H)" : " (advertised board profile)");
            HintText.Text = "Live: collecting into a " + BudgetText()
                + " host-side ring at the requested " + (_liveRate / 1000000.0).ToString("0.###", CultureInfo.InvariantCulture)
                + " MS/s, " + portLabel + ". "
                + (_stopLiveOnOverflow ? "STOP-ON-LOSS is ON: the host ring holds "
                    + _liveRecord.CapacitySamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (~" + FormatSeconds(_liveRecord.CapacitySamples / (double)_liveRate)
                    + " at this rate), then Live stops instead of rotating; select Continue for an ongoing view. "
                    : "Press \u25a0 Stop to freeze the record. ")
                + "Reported stream gaps are marked; Stop-on-loss stops on them, Continue retains only verified segments. On host overflow the retained queue prefix can drain before the error; the missing suffix is unknown. "
                + "A zero counter does not prove lossless capture.";
        }

        private void NoteLiveIngestRefusal(long refused)
        {
            System.Threading.Interlocked.Add(ref _liveIngestRefused, refused);
            if (_stopLiveOnOverflow)
                throw new InvalidOperationException("Host ingest budget refused "
                    + refused.ToString(CultureInfo.InvariantCulture)
                    + " sample(s); Stop-on-loss froze only the accepted prefix");
        }

        private bool TryTakePendingLiveHardwareConfig(out ushort mask, out uint pullCfg)
        {
            lock (_liveHardwareCfgGate)
            {
                if (!_liveHardwareCfgDirty)
                {
                    mask = _liveHardwareMask;
                    pullCfg = _liveHardwarePullCfg;
                    return false;
                }
                _liveHardwareCfgDirty = false;
                mask = _liveHardwareMask;
                pullCfg = _liveHardwarePullCfg;
                return true;
            }
        }

        // F-02: a seam that opened with NO hole events (the first burst of a
        // run, or a burst boundary with nothing measured) must stay Unknown
        // -- 0 would assert "zero samples lost", which nobody observed.
        private static long PendingGapForWrite(long known, bool unknown)
        {
            return unknown || known <= 0 ? LogicGap.Unknown : known;
        }

        // F-33: the decode-caps answer belongs to the board that gave it.
        // A reconnect very often builds a NEW device object, so the cached
        // caps/_decodeCapsFor must not outlive the swap; do it explicitly at
        // the connect site instead of relying on the 1 Hz monitor tick.
        private void NoteBoardForDecodeCaps()
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (object.ReferenceEquals(board, _displayedBoard)) return;
            _displayedBoard = board;
            _boardDecodeCaps = null;
            _decodeCapsFor = null;
        }

        /// <summary>The worker: continuous circular-DMA stream on R185+ firmware
        /// (falls back cleanly to burst capture on older flash). Nothing here touches the UI.</summary>
        private void LiveLoop()
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            string failure = null;
            bool freezeAfterPushInterruption = false;
            try
            {
                int liveGroups = _liveGroups;
                int depthMax = board.QueryLogicDepthMax(liveGroups);
                int chunk = LogicLaws.LiveChunk(_liveRequestedDepth, depthMax);
                _liveChunk = chunk;
                int streamArenaDepth = depthMax > 0 ? depthMax : _liveChunk;
                ushort initialMask;
                uint initialPull;
                lock (_liveHardwareCfgGate)
                {
                    initialMask = _liveHardwareMask;
                    initialPull = _liveHardwarePullCfg;
                    _liveHardwareCfgDirty = false;
                }
                Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture session =
                    board.ConfigureLogicLive(_liveRate, streamArenaDepth, liveGroups, initialMask, initialPull);
                if (session.Depth > 0) _liveChunk = session.Depth;
                if (session.ActualRateHz > 0) _liveRate = session.ActualRateHz;

                string streamRefusal;
                bool pushActive;
                bool streamArmed = board.TryArmLogicStream(out streamRefusal, out pushActive);
                if (streamArmed)
                {
                    _liveWirePath = pushActive ? 1 : 2;
                    _liveStreamGapless = true;
                    bool firstSlice = true;
                    // R667 (B05): the size of the hole the NEXT seam carries.
                    // Every producer in this loop already counts the samples
                    // it loses -- the board's `dropped`, the payload this
                    // code refuses on purpose -- and every one of those
                    // counts used to be added into a total and then
                    // forgotten. It travels with the seam now.
                    // F-02: two facts, two fields. The known sample count of
                    // the pending hole and the FACT that an unmeasured hole
                    // happened. One long cannot hold both, and -1 (Unknown)
                    // standing for "nothing pending yet" is what made a known
                    // gap overwrite the unknown one and fabricate a precise
                    // elapsed axis in CSV/VCD/markers.
                    long pendingGapSamples = 0;
                    bool pendingGapUnknown = false;
                    try
                    {
                        if (pushActive)
                        {
                            // R186: Double-Buffer -> SDRAM RLE -> selected ENF stream push (UDP default).
                            // Older firmware can hide an overrun seam inside an
                            // RLE payload, so stop before accepting a lossy push.
                            while (!_liveStop)
                            {
                                ushort updatedMask;
                                uint updatedPull;
                                if (TryTakePendingLiveHardwareConfig(out updatedMask, out updatedPull) && !_liveStop)
                                {
                                    // Never hide a rejected live mask/pull update: the
                                    // wire could still carry the previous channels/bias.
                                    board.SetLogic(_liveRate, streamArenaDepth, 0, 0, 0,
                                        liveGroups, updatedMask, updatedPull);
                                }
                                for (int batch = 0; batch < 16 && !_liveStop; batch++)
                                {
                                    uint dropped;
                                    uint actualRate;
                                    bool sequenceDiscontinuity = false;
                                    ushort[] span;
                                    try
                                    {
                                        bool allowSeqResync = !_stopLiveOnOverflow;
                                        span = board.WaitDequeueLogicStreamPush(
                                            batch == 0 ? 12 : 0, allowSeqResync,
                                            out dropped, out actualRate, out sequenceDiscontinuity);
                                    }
                                    catch
                                    {
                                        freezeAfterPushInterruption = true;
                                        throw;
                                    }
                                    if (sequenceDiscontinuity)
                                    {
                                        _liveStreamGapless = false;
                                        firstSlice = true;
                                        if (dropped == 0)
                                        {
                                            System.Threading.Interlocked.Increment(ref _livePushGapEvents);
                                            pendingGapUnknown = true;   // F-02
                                        }
                                    }
                                    if (dropped > 0)
                                    {
                                        System.Threading.Interlocked.Add(ref _liveStreamOverruns, (long)dropped);
                                        // R610: this used to throw unconditionally, which
                                        // made Live unusable above ~1 MS/s: the board's
                                        // arena absorbs the shortfall for a second or two
                                        // and then reports an overrun, and the whole run
                                        // ended on the first one.
                                        //
                                        // The user already HAS a control for this -- the
                                        // loss policy -- and the push path was the one
                                        // place that ignored it. "Stop" still stops. But
                                        // "continue" now means what it says: count the
                                        // loss, and mark the next append as a SEAM.
                                        //
                                        // The seam is the whole reason this is safe. The
                                        // worry in the old comment was real: an RLE payload
                                        // can hide a gap inside it, so samples either side
                                        // of the hole must never be read as adjacent. A
                                        // discontinuity does exactly that -- LiveRecord
                                        // records the burst boundary, DeepDecodePlanner
                                        // widens it, and no decoder reads across it. The
                                        // affected payload is still refused; what changed
                                        // is that the RUN survives it.
                                        if (_stopLiveOnOverflow)
                                        {
                                            freezeAfterPushInterruption = true;
                                            throw new InvalidOperationException("push stream reported "
                                                + dropped.ToString(CultureInfo.InvariantCulture)
                                                + " dropped sample(s); the affected payload was not accepted because an older board may hide a gap inside it");
                                        }
                                        System.Threading.Interlocked.Add(ref _livePushGapSamples, (long)dropped);
                                        System.Threading.Interlocked.Increment(ref _livePushGapEvents);
                                        // ---- R688 (audit C-2): KEEP THE PAYLOAD --------
                                        // This used to count span.Length as loss and
                                        // `continue`, throwing the slice away. On the
                                        // audit's 4 MS/s run that was 863 380 of 2 380 652
                                        // delivered samples -- 36.3% of everything that
                                        // survived the wire, discarded on arrival.
                                        //
                                        // The refusal was defending against a gap hidden
                                        // INSIDE an RLE payload, which would make samples
                                        // either side of a hole read as adjacent. This
                                        // firmware cannot produce one, and all four legs
                                        // of that were re-checked against the sources in
                                        // this repository rather than taken on trust:
                                        //
                                        //  1. la_rle_flush_gap emits a gap as TWO explicit
                                        //     run==0 queue entries carrying the drop
                                        //     count's lo/hi halves -- never inside a run.
                                        //  2. port_logic_stream_peek_rle consumes a
                                        //     LEADING marker into out_dropped (and refuses
                                        //     outright if the caller passed NULL), then
                                        //     BREAKS at any later marker:
                                        //     "A later marker belongs to the next packet,
                                        //     even when both sides carry the same level.
                                        //     Never synthesize continuity across it."
                                        //     (enf_stm32_port.c). So a payload cannot span
                                        //     a hole: the hole ends the packet.
                                        //  3. The count rides its own u32 header field,
                                        //     wr32(dev->dg + h + 6, dropped_samples)
                                        //     (enf_stream.c) -- not the block body.
                                        //  4. Header.First ALREADY includes it:
                                        //     first_idx = dev->logic_written + dropped
                                        //     (enf_logic.c), and logic_written advances to
                                        //     first_idx + samples.
                                        //
                                        // So this payload is the salvaged suffix: real
                                        // samples with no interior gap, at a position the
                                        // host knows to the sample. The firmware works hard
                                        // to produce it (la_overrun_decide keeps the tail
                                        // behind the write cursor precisely because it is
                                        // the freshest and safest data) and we were binning
                                        // it.
                                        //
                                        // The seam is what keeps this safe and it is still
                                        // declared -- firstSlice opens a new burst AT this
                                        // slice, so no decoder reads across the hole. What
                                        // changes is only that the hole is `dropped`, the
                                        // board's own figure, instead of dropped plus a
                                        // slice we chose to destroy. _liveRefusedPayloadSamples
                                        // is therefore no longer incremented here: nothing
                                        // is refused any more, and still counting it would
                                        // report loss that did not happen.
                                        firstSlice = true;   // THIS slice opens the new burst
                                        long holeNow = (long)dropped;
                                        // F-02: fold a KNOWN hole into the
                                        // known accumulator; once an unknown
                                        // hole is pending the seam stays
                                        // Unknown whatever later pieces arrive.
                                        pendingGapSamples += holeNow;
                                        // fall through: the normal write below stores the
                                        // slice with isSeam = true and the hole attached
                                    }
                                    if (span == null || span.Length == 0) break;
                                    bool isSeam = firstSlice;
                                    firstSlice = false;
                                    // R588: no _liveGate on the hot path. Keep the
                                    // actual rate paired with the block that
                                    // established it, published lock-free.
                                    if (actualRate > 0)
                                    {
                                        if (actualRate != (uint)_liveRate)
                                            throw new InvalidOperationException("Live stream block rate differs from the configured rate; retained words cannot share one time axis.");
                                        System.Threading.Interlocked.Exchange(
                                            ref _liveActualRateLatch, (int)actualRate);
                                    }
                                    // R623 (audit #7): these samples are ALREADY
                                    // IN HAND -- the board produced them and the
                                    // reply is parsed. Gating the write on
                                    // _liveStop threw them away if the flag
                                    // flipped in between, and nothing counted
                                    // them, so the integrity figure called a
                                    // capture complete that was not. Stopping is
                                    // a reason to stop ASKING, not a reason to
                                    // discard an answer already received. The
                                    // loop conditions still end the run; the
                                    // buffer is alive until the worker exits
                                    // (R619 made StopLive wait for that).
                                    if (_liveIngest != null)
                                    {
                                        long refusedNow = _liveIngest.WriteU16(span, span.Length,
                                            isSeam,
                                            isSeam ? PendingGapForWrite(pendingGapSamples, pendingGapUnknown)
                                                : LogicGap.Unknown);
                                        if (isSeam) { pendingGapSamples = 0; pendingGapUnknown = false; }
                                        if (refusedNow > 0)
                                            NoteLiveIngestRefusal(refusedNow);
                                    }
                                    _liveDirty = true;
                                }
                                // R588: publish the partial block and move the
                                // backlog into the record ONLY if the UI is not
                                // rendering. If it is, the samples wait safely in
                                // the triple buffer instead of stalling this loop.
                                if (_liveIngest != null) _liveIngest.Flush();
                                DrainLiveIngest(false);
                            }
                        }
                        else
                        {
                            // R185 firmware fallback: circular-DMA poll via CmdLogicStreamRead (0x22)
                            while (!_liveStop)
                            {
                                ushort updatedMask;
                                uint updatedPull;
                                if (TryTakePendingLiveHardwareConfig(out updatedMask, out updatedPull) && !_liveStop)
                                {
                                    board.SetLogic(_liveRate, streamArenaDepth, 0, 0, 0,
                                        liveGroups, updatedMask, updatedPull);
                                    _livePackedPollObserved = false; // new mask, new encoding evidence
                                }
                                bool gotAny = false;
                                // Size the quiet-signal pass to the ring, not
                                // a fixed four reads. Dense replies may stop
                                // at just 236 samples; the serial poll route
                                // cannot keep up with a fast dense writer.
                                // Drops remain explicit, not hidden.
                                int drainBudget = LogicLaws.PollDrainReadsFor(
                                    streamArenaDepth, _liveRate);
                                for (int drain = 0; drain < drainBudget && !_liveStop; drain++)
                                {
                                    uint dropped;
                                    uint actualRate;
                                    bool packedPoll;
                                    ushort[] span = board.ReadLogicStreamSlice(
                                        Enf.OcsFFT.Transport.EnfDevice.StreamReadMaxPairs,
                                        out dropped, out actualRate, out packedPoll);
                                    if (packedPoll && span != null && span.Length > 0)
                                        _livePackedPollObserved = true;
                                    if (dropped > 0 && _stopLiveOnOverflow)
                                    {
                                        System.Threading.Interlocked.Add(ref _liveStreamOverruns, (long)dropped);
                                        throw new InvalidOperationException("poll stream reported "
                                            + dropped.ToString(CultureInfo.InvariantCulture)
                                            + " missing sample(s); Stop-on-loss refused the following payload");
                                    }
                                    if (span == null || span.Length == 0)
                                    {
                                        if (dropped > 0)
                                        {
                                            System.Threading.Interlocked.Add(ref _liveStreamOverruns, (long)dropped);
                                            // R588: mark the gap WITHOUT touching _liveGate.
                                            // Forcing the next write to be a seam is exactly
                                            // what MarkNextAppendDiscontinuous did, and it
                                            // now rides the ingest buffer in stream order
                                            // instead of racing ahead of queued samples.
                                            firstSlice = true;
                                            // R667 (B05): and `dropped` is the firmware's OWN
                                            // measurement of this hole. Adding it to a running
                                            // total and forgetting which seam it belonged to
                                            // was the reason no gap length was ever known.
                                            // F-02: fold into the known accumulator only;
                                            // never into the unknown flag.
                                            pendingGapSamples += (long)dropped;
                                        }
                                        break;
                                    }
                                    gotAny = true;
                                    bool isSeam = firstSlice || dropped > 0;
                                    firstSlice = false;
                                    if (dropped > 0)
                                    {
                                        System.Threading.Interlocked.Add(ref _liveStreamOverruns, (long)dropped);
                                        // R667 (B05): this slice opens a seam BECAUSE of
                                        // `dropped`, and `dropped` is its length. The two
                                        // facts were written one line apart and only the
                                        // first of them travelled. F-02: known accumulator.
                                        pendingGapSamples += (long)dropped;
                                    }
                                    // R588: same lock-free hand-off as the push leg.
                                    if (actualRate > 0)
                                    {
                                        if (actualRate != (uint)_liveRate)
                                            throw new InvalidOperationException("Live stream block rate differs from the configured rate; retained words cannot share one time axis.");
                                        System.Threading.Interlocked.Exchange(
                                            ref _liveActualRateLatch, (int)actualRate);
                                    }
                                    // R623 (audit #7): these samples are ALREADY
                                    // IN HAND -- the board produced them and the
                                    // reply is parsed. Gating the write on
                                    // _liveStop threw them away if the flag
                                    // flipped in between, and nothing counted
                                    // them, so the integrity figure called a
                                    // capture complete that was not. Stopping is
                                    // a reason to stop ASKING, not a reason to
                                    // discard an answer already received. The
                                    // loop conditions still end the run; the
                                    // buffer is alive until the worker exits
                                    // (R619 made StopLive wait for that).
                                    if (_liveIngest != null)
                                    {
                                        long refusedNow = _liveIngest.WriteU16(span, span.Length,
                                            isSeam,
                                            isSeam ? PendingGapForWrite(pendingGapSamples, pendingGapUnknown)
                                                : LogicGap.Unknown);
                                        if (isSeam) { pendingGapSamples = 0; pendingGapUnknown = false; }
                                        if (refusedNow > 0)
                                            NoteLiveIngestRefusal(refusedNow);
                                    }
                                    _liveDirty = true;
                                    // A reply shorter than 4096 is NOT proof
                                    // that the ring is empty: a busy bus can hit
                                    // the 236-pair cap after only 236 samples,
                                    // even if its wire block was packed later.
                                    // Fewer than 236 samples cannot have hit
                                    // that pair cap; a full 8192-sample scan
                                    // also continues. An extra empty read is
                                    // safer than silently abandoning a backlog.
                                    if (!LogicLaws.PollReplyMayHaveBacklog(span.Length))
                                        break;
                                }
                                if (_liveIngest != null) _liveIngest.Flush();
                                DrainLiveIngest(false);
                                if (!gotAny && !_liveStop)
                                {
                                    // R695 (LA audit M-1): the old flat Thread.Sleep(8)
                                    // was 2.4 complete ring laps at 20 MS/s, and the
                                    // audit measured 95 % of a 4 000 000-sample capture
                                    // lost in exactly that configuration. Sleep for a
                                    // quarter of a lap instead, which is 8 ms at the low
                                    // rates where 8 ms was always fine and 0 where a lap
                                    // is shorter than a timer tick.
                                    int idleMs = LogicLaws.PollIdleMsFor(
                                        streamArenaDepth, _liveRate);
                                    if (idleMs > 0) System.Threading.Thread.Sleep(idleMs);
                                    else System.Threading.Thread.Yield();
                                }
                            }
                        }
                    }
                    finally
                    {
                        try { board.StopLogic(); }
                        catch (Exception stopError)
                        {
                            _logicStopUnconfirmed = true;
                            failure = "LOGIC_STOP unconfirmed: " + stopError.Message;
                        }
                    }
                }
                else if (streamRefusal != null)
                {
                    failure = streamRefusal;
                }
                else
                {
                    // Legacy pre-R185 firmware fallback (StBadCmd on 0x21)
                    _liveWirePath = 3;
                    _liveStreamGapless = false;
                    int settleMs = LogicLaws.SettleMsFor(_liveChunk, _liveRate);
                    while (!_liveStop)
                    {
                        Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture captured =
                            board.PullLogicLiveFrame(session, settleMs, delegate { return _liveStop; });
                        if (_liveStop) break;
                        ushort[] span = captured.Words;
                        if (span == null || span.Length == 0)
                        {
                            System.Threading.Thread.Sleep(20);
                            continue;
                        }
                        if (_liveIngest != null)
                        {
                            long refusedNow = _liveIngest.WriteU16(span, span.Length, true);
                            if (refusedNow > 0)
                                NoteLiveIngestRefusal(refusedNow);
                            _liveIngest.Flush();
                        }
                        DrainLiveIngest(false);
                        _liveDirty = true;
                    }
                }
            }
            catch (Exception ex)
            {
                failure = ex.Message;
            }
            if (failure != null)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_liveRunning) return;
                    bool hadSamples;
                    lock (_liveGate) { hadSamples = _liveRecord != null && _liveRecord.Count > 0; }
                    // A producer failure is not a user-requested discard. The old
                    // StopLive(false) path left the received samples in the ring
                    // without publishing a frozen capture, so Stop could not
                    // decode them. Freeze the real retained samples on *every*
                    // failure, including an unexpected wire/board exception;
                    // never imply that the missing suffix was captured.
                    StopLive(true);
                    if (_liveRunning) return; // joined later; not frozen yet
                    string reason = "Live stopped: " + failure + ". "
                        + (hadSamples ? "Received samples were frozen for inspection/decode; the run may be incomplete."
                            : "No samples were received to freeze.")
                        + (freezeAfterPushInterruption ? " Check the loss policy and stream counters before restarting." : "");
                    HintText.Text = reason;
                    // A decoded gate can otherwise leave the last 'watching'
                    // label visible after an independent transport failure.
                    if (GateStatusText != null && _gateStart == null && DecodedGateCheck.IsChecked == true)
                        GateStatusText.Text = reason;
                }));
            }
            if (_analyzerClosed)
            {
                Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
            }
        }

        private void OnLiveTick(object sender, EventArgs e)
        {
            if (_liveRecord == null) return;
            if (_gateStart != null) DrainLiveIngest(true);
            if (_livePolicyStopped && _liveRunning)
            {
                StopLive(true);
                if (!_liveRunning)
                    HintText.Text = "Stop-on-loss: retention budget reached; the held prefix was frozen without ring rotation. Inspect any refused suffix in the integrity counters.";
                return;
            }
            AdvanceDecodedGate();
            if (!_liveRunning || _gateFailure != null) return;
            UpdateLiveText();
            if (_liveDirty && (_gateStart == null || (_gate != null && _gate.Started)
                || !_displayIgnore.IsEmpty))
                ScheduleLiveAutoDecode();
            // R621 (§25.4 item 4): the age only becomes visible if someone
            // repaints it, and the only thing that used to repaint it was
            // a decode -- the very thing the gate is withholding. So the
            // age could never appear exactly when it mattered. Repaint it
            // here, at most twice a second, and only while a refresh is
            // actually being held: the text is pure string work over
            // cached fields, so this does not reopen the cost the duty
            // gate exists to close.
            if (_liveDecodePending && _liveClock.IsRunning)
            {
                long paintNow = _liveClock.ElapsedMilliseconds;
                if (paintNow - _lastStalenessPaintMs >= 500L)
                {
                    _lastStalenessPaintMs = paintNow;
                    UpdateDecodeCoverageText();
                }
            }
            if (!_liveDirty) return;
            // Decoded Start/End selects a framed region, not the raw signal.
            // Keep repainting every retained lane even before Start matches;
            // the ordinary decoded table can still wait for the interval.
            if (!_liveFollow)
            {
                // R174.1: the user took the view — the picture STANDS STILL
                // (the chart keeps the exact frame they framed) while the
                // record keeps filling behind it. No repaint, no slide.
                _liveDirty = false;
                return;
            }
            // R603: the no-data-loss policy is checked before anything is
            // drawn, so the capture stops on the FIRST rotated sample rather
            // than one repaint later.
            if (_stopLiveOnOverflow && EnforceNoDataLossPolicy()) return;
            // The native renderer scans >8192 visible samples off-thread.
            // Replacing its source on every 33 ms tick continually discards
            // its generation before completion, so it never paints at high
            // rates/zoom-out. Keep the newest pending frame coalesced while
            // the worker finishes; decode scheduling above stays independent.
            if (LaneChart.IsLongProjectionInFlight) return;
            _liveDirty = false;
            long count = 0;
            long snapshotEnd = 0;
            uint[] tail;
            int[] liveSeams = new int[0];
            double rate;
            int liveSliceNeed;
            int wantedTail;
            lock (_liveGate)
            {
                rate = _liveRate;
                wantedTail = LiveViewSamples;
                _liveChartTailAsked = 0L;
                if (_liveWindowSeconds > 0.0 && rate > 0.0)
                {
                    long zoomSamples = (long)Math.Ceiling(_liveWindowSeconds * rate * 1.15);
                    if (zoomSamples > wantedTail)
                    {
                        wantedTail = (int)Math.Min(LiveChartMaxTailSamples, zoomSamples);
                        // R603/C42: remember what the zoom actually asked for,
                        // so the status line can admit the difference.
                        if (zoomSamples > LiveChartMaxTailSamples) _liveChartTailAsked = zoomSamples;
                    }
                }
                // Ask only the maximum allocation size here. The real source
                // end, count, rate and seams must come from the COPY lock:
                // the producer can append (or mark a gap) between these locks.
                // Decoders use LatestContiguous; the chart, like a finite
                // Capture, can show several bursts with honest seam markers.
                liveSliceNeed = (int)Math.Min((long)wantedTail, _liveRecord.Count);
            }
            tail = EmptyWords;
            if (liveSliceNeed > 0)
            {
                uint[] liveBuffer = RentLiveTailBuffer(liveSliceNeed);
                int liveGot;
                lock (_liveGate)
                {
                    // The ring may have grown since planning. Cap at the
                    // rented length, but use the NEWEST words and stamp their
                    // actual end in this same lock. Never timestamp a newer
                    // copied frame with the earlier planned count.
                    liveGot = _liveRecord.CopyTailWithSegments(liveBuffer,
                        liveSliceNeed, out liveSeams);
                    count = _liveRecord.Count;
                    snapshotEnd = _liveRecord.NewestAbsoluteSampleExclusive;
                    rate = _liveRate;
                }
                if (liveGot == liveBuffer.Length)
                {
                    tail = liveBuffer;
                }
                else if (liveGot > 0)
                {
                    // The record changed shape between the two locks. Rare,
                    // bounded, and COUNTED — a slice of the wrong length is
                    // never handed to the chart to paper over it.
                    var exact = new uint[liveGot];
                    Array.Copy(liveBuffer, exact, liveGot);
                    tail = exact;
                    _liveTailResizes++;
                }
            }
            if (tail.Length < 2 || rate <= 0.0) return;
            bool needGlitchFilter = false;
            for (int k = 0; k < _laneMinSamples.Length; k++)
            {
                if (_laneOn[k] && _laneMinSamples[k] > 1) { needGlitchFilter = true; break; }
            }
            if (needGlitchFilter)
            {
                int liveSuppressed;
                tail = LogicFilter.Apply(tail, ChannelCatalog.DigitalInputCount,
                    _laneMinSamples, 0, 0, liveSeams, out liveSuppressed);
                _laneSuppressed = liveSuppressed;
            }
            else
            {
                _laneSuppressed = 0;
            }
            LaneChart.SetVisibleLanes(LaneVisibility());
            long edgeNowMs = _liveClock.ElapsedMilliseconds;
            if (edgeNowMs - _lastLiveEdgeUiMs >= 180L
                || (DecodePanel != null && DecodePanel.Visibility == Visibility.Visible
                    && DecodeResultsTabs != null && DecodeResultsTabs.SelectedIndex == 2))
            {
                _lastLiveEdgeUiMs = edgeNowMs;
                UpdateLaneEdgeCounts(tail, 0, 0, liveSeams, (int)rate);
            }
            // A live frame is a short tail of the retained record, NOT the
            // limit of zoom-out. The next tick can copy a wider tail, up to
            // the explicit chart budget, without stopping acquisition.
            long visibleCount = count;
            LaneChart.SetLiveAvailableSpan(Math.Min(visibleCount, LiveChartMaxTailSamples) / rate);
            double t0 = (snapshotEnd - tail.Length) / rate;
            double end = snapshotEnd / rate;
            double tailSpan = tail.Length / rate;
            double span = _liveWindowSeconds > 0.0
                ? Math.Min(_liveWindowSeconds, Math.Max(1.0 / Math.Max(1.0, rate), tailSpan))
                : tailSpan;

            int liveTrigMode = LiveTriggerModeCombo != null ? LiveTriggerModeCombo.SelectedIndex : 0;
            bool liveTrigArmed = TriggerCheck != null && TriggerCheck.IsChecked == true && liveTrigMode != 2;
            LogicPattern livePattern = null;
            if (liveTrigArmed)
            {
                int ignoredLiveOff;
                livePattern = BuildActiveTriggerPattern(out ignoredLiveOff);
                if (livePattern.IsEmpty) liveTrigArmed = false;
            }

            if (liveTrigArmed && liveTrigMode == 1)
            {
                // Hold on T: single-shot auto-freeze ● Live the instant the trigger matches
                var holdCap = new LogicCapture(tail, rate, ChannelCatalog.DigitalInputCount)
                    { SegmentStarts = liveSeams };
                int holdIdx = LogicTrigger.Find(holdCap, livePattern, 0);
                if (holdIdx >= 0)
                {
                    double tHold = t0 + holdIdx / rate;
                    string holdDesc = DescribeTriggerPattern(livePattern);
                    _pendingTriggerMarkerSec = null;
                    StopLive(true);
                    if (_capture != null)
                    {
                        int frozenTrig = LogicTrigger.FindLast(_capture, livePattern);
                        if (frozenTrig >= 0)
                        {
                            double frozenSec = frozenTrig / _capture.SampleRateHz;
                            LaneChart.SetTriggerMarker(frozenSec, "T \u00b7 " + holdDesc);
                            int preSmp = ParseTriggerPreSamples((int)Math.Max(16, Math.Round(span * _capture.SampleRateHz)));
                            double preS = preSmp / _capture.SampleRateHz;
                            double vMin = Math.Max(0.0, frozenSec - preS);
                            LaneChart.SetViewWindow(vMin, vMin + span, false);
                        }
                    }
                    if (TriggerText != null)
                    {
                        TriggerText.Text = "live hold @ t = " + FormatSeconds(tHold) + " (" + holdDesc + ")";
                    }
                    HintText.Text = "\u25cf Live Hold on T matched [" + holdDesc + "] \u2014 stream frozen for protocol decode & cursor timing.";
                    return;
                }
            }

            double alignedMin = Math.Max(0.0, end - span);
            double alignedMax = end;
            double? liveMarkerSec = null;
            string liveMarkerLabel = null;
            bool useCustomAlignedView = false;

            if (liveTrigArmed && liveTrigMode == 0)
            {
                // Align on T: stabilize repeating waveforms on the latest trigger match in tail
                int viewSamples = Math.Max(16, (int)Math.Round(span * rate));
                int preSmp = Math.Min(viewSamples - 2, ParseTriggerPreSamples(viewSamples));
                int postNeeded = Math.Max(1, viewSamples - preSmp);
                int maxIdx = Math.Max(1, tail.Length - postNeeded);
                var alignCap = new LogicCapture(tail, rate, ChannelCatalog.DigitalInputCount)
                    { SegmentStarts = liveSeams };
                int matchIdx = LogicTrigger.FindLast(alignCap, livePattern, maxIdx);
                if (matchIdx < 0)
                {
                    matchIdx = LogicTrigger.FindLast(alignCap, livePattern, tail.Length - 1);
                }
                if (matchIdx >= 0)
                {
                    double tTrig = t0 + matchIdx / rate;
                    double preSec = preSmp / rate;
                    alignedMin = Math.Max(t0, Math.Min(Math.Max(t0, end - span), tTrig - preSec));
                    alignedMax = Math.Min(end, alignedMin + span);
                    useCustomAlignedView = true;
                    liveMarkerSec = tTrig;
                    liveMarkerLabel = "T \u00b7 " + DescribeTriggerPattern(livePattern);
                    if (TriggerText != null)
                    {
                        TriggerText.Text = "live T @ " + FormatSeconds(tTrig) + " (" + DescribeTriggerPattern(livePattern) + ")";
                    }
                }
                else if (TriggerText != null)
                {
                    TriggerText.Text = IsTriggerAutoMode() ? "live auto (free-run)" : "live waiting for T\u2026";
                    if (!IsTriggerAutoMode())
                    {
                        // Normal mode in Live: hold existing frame steady until next trigger arrives!
                        _livePushedSamples = count;
                        return;
                    }
                }
            }
            else
            {
                LaneChart.ClearTriggerMarker();
            }

            if (_liveFollow)
            {
                LaneChart.PrepareLiveViewport(alignedMin, alignedMax);
            }
            LaneChart.SetCaptureSegments(0, 0, liveSeams);
            LaneChart.ShowCapture(tail, rate, t0);
            if (liveMarkerSec.HasValue)
            {
                LaneChart.SetTriggerMarker(liveMarkerSec.Value, liveMarkerLabel);
            }
            else if (liveTrigArmed)
            {
                LaneChart.ClearTriggerMarker();
            }
            if (_liveFollow)
            {
                if (useCustomAlignedView)
                {
                    LaneChart.SetViewWindow(alignedMin, alignedMax, false);
                }
                else
                {
                    LaneChart.SetViewWindow(alignedMin, end, false);
                }
            }
            if (_liveClock.ElapsedMilliseconds - _lastLiveStatsMs >= 180)
            {
                _lastLiveStatsMs = _liveClock.ElapsedMilliseconds;
                if (IsLaneStatsTabActive())
                {
                    FillLaneStatistics();   // R174.8: the table rides the live window too
                }
                RefreshMeasureCards();   // R174.9: the glass cards ride it too
            }
            _livePushedSamples = count;
        }

        private void RefreshLiveQualitySnapshot(bool force = false)
        {
            if (_liveRecord == null || (!_liveRunning && !force)) return;
            long now = _liveClock.ElapsedMilliseconds;
            if (!force && now - _lastLiveDiagMs < 500) return;
            uint[] tail;
            long total, ringDropped;
            lock (_liveGate)
            {
                total = _liveRecord.TotalAppendedSamples;
                ringDropped = _liveRecord.DroppedSamples;
                tail = _liveRecord.LatestContiguous(4096);
            }
            long elapsed = now - _lastLiveDiagMs;
            if (_lastLiveDiagMs >= 0 && elapsed > 0 && total >= _lastLiveDiagTotal)
                _liveMeasuredRxRate = (total - _lastLiveDiagTotal) * 1000.0 / elapsed;
            _lastLiveDiagMs = now;
            _lastLiveDiagTotal = total;

            int[] edges = _edgeCountScratch;
            if (tail.Length > 1)
                LogicFilter.EdgesOfAllInto(tail, ChannelCatalog.DigitalInputCount, 0, 0, null, edges);
            else
                Array.Clear(edges, 0, edges.Length);
            int laneCount = _liveLaneExtent;
            var edgeText = new StringBuilder("last ")
                .Append(tail.Length.ToString("N0", CultureInfo.InvariantCulture)).Append(" samples: ");
            bool anyEdge = false;
            int enabledLanes = 0;
            int referenceLane = -1;
            bool allEnabledLanesIdentical = true;
            for (int lane = 0; lane < laneCount && lane < _laneOn.Length; lane++)
            {
                if (!_laneOn[lane]) continue;
                enabledLanes++;
                if (referenceLane < 0) referenceLane = lane;
                else
                {
                    for (int sample = 0; sample < tail.Length; sample++)
                    {
                        if (((tail[sample] >> referenceLane) & 1u) != ((tail[sample] >> lane) & 1u))
                        {
                            allEnabledLanesIdentical = false;
                            break;
                        }
                    }
                }
                int count = lane < edges.Length ? edges[lane] : 0;
                if (count > 0) anyEdge = true;
                if (edgeText[edgeText.Length - 1] != ' ') edgeText.Append(' ');
                edgeText.Append("D").Append(lane.ToString(CultureInfo.InvariantCulture)).Append('=')
                    .Append(count.ToString("N0", CultureInfo.InvariantCulture));
            }
            if (!anyEdge && tail.Length > 1) edgeText.Append("  [all enabled lanes flat]");
            else if (tail.Length > 1 && enabledLanes > 1 && allEnabledLanesIdentical)
                edgeText.Append("  [enabled lanes identical]");
            _liveLaneEdgeSummary = edgeText.ToString();
        }

        /// <summary>R619 (audit defect #10) — releasing the live record on a
        /// rate change, but ONLY when no run owns it.
        ///
        /// Five rate handlers did <c>if (_liveRecord != null) _liveRecord = null;</c>
        /// unguarded. With Live running that orphans the record the worker is
        /// feeding, and DrainLiveIngest answers a null record with a silent
        /// <c>return</c> — so the producer keeps filling the ingest buffer and
        /// nothing ever empties it, until the 512 MiB budget starts refusing
        /// ~26.8 s later. A keystroke, and the display quietly dies.
        ///
        /// And it was never necessary: a rate edit does not retune a running
        /// capture. The board keeps the rate StartLive sent it (_liveRate is
        /// latched at start; the loop re-sends SET_LOGIC only for a lane-mask
        /// change), so the record in flight is still a correct record at its
        /// own rate. The new rate belongs to the next run, and the hint says
        /// so instead of the UI silently doing nothing.</summary>
        private string _liveRateChangeNote = "";

        private void ReleaseLiveRecordOnRateChange()
        {
            if (_liveRunning)
            {
                _liveRateChangeNote = "  Live is running: it keeps the rate it started at"
                    + " — the new rate applies to the next run.";
                return;
            }
            _liveRateChangeNote = "";
            if (_liveRecord != null) _liveRecord = null;
        }

        /// <summary>R588: move whatever the live worker has staged in the
        /// triple buffer into the retention record.
        ///
        /// <para><paramref name="blocking"/> = false is the WORKER's call: it
        /// takes the record lock only if it is free, so a repaint can never
        /// stall the capture thread (the samples simply wait in the ingest
        /// buffer, which grows rather than drops). <paramref name="blocking"/>
        /// = true is the UI's call: the UI is about to take the lock anyway,
        /// so it pays the drain and guarantees the backlog always lands even
        /// if the worker never wins the race.</para></summary>
        /// <summary>R620 (audit defect #11): the decode window's reusable
        /// sample buffer. Allocated and grown OUTSIDE _liveGate, so the lock
        /// the live drain contends for never covers an LOH allocation. Only
        /// the decode pass touches it, and only between its own passes.</summary>
        private uint[] _liveDecodeScratch;

        private void DrainLiveIngest(bool blocking)
        {
            LiveIngestBuffer ingest = _liveIngest;
            if (ingest == null) return;
            bool taken = false;
            try
            {
                if (blocking)
                {
                    System.Threading.Monitor.Enter(_liveGate);
                    taken = true;
                }
                else
                {
                    taken = System.Threading.Monitor.TryEnter(_liveGate);
                }
                if (!taken) return;

                int latched = System.Threading.Interlocked.Exchange(ref _liveActualRateLatch, 0);
                if (latched > 0) _liveRate = latched;

                LiveRecord record = _liveRecord;
                if (record == null) return;
                ingest.DrainTo(delegate(uint[] words, int count, bool isSeam, long missing)
                {
                    // R667 (B05): the hole's SIZE finally reaches the record.
                    // R647 built MarkNextAppendDiscontinuous(long) for this
                    // number and no product code ever called it, so every
                    // seam was Unknown and the elapsed axis could never be
                    // real -- not because nobody measured the hole, but
                    // because the measurement died in the ingest buffer.
                    int accepted = count;
                    if (_stopLiveOnOverflow)
                    {
                        long room = record.CapacitySamples - record.Count;
                        accepted = _livePolicyStopped || room <= 0 ? 0
                            : (int)Math.Min(room, (long)count);
                        if (accepted < count)
                            System.Threading.Interlocked.Add(ref _liveIngestRefused, count - accepted);
                        if (accepted < count || accepted >= room)
                        {
                            _livePolicyStopped = true;
                            _liveStop = true;
                        }
                    }
                    if (accepted > 0)
                    {
                        if (isSeam && LogicGap.IsKnown(missing))
                            record.MarkNextAppendDiscontinuous(missing);
                        record.Append(words, accepted, isSeam);
                    }
                });
            }
            finally
            {
                if (taken) System.Threading.Monitor.Exit(_liveGate);
            }
        }

        private void UpdateLiveText()
        {
            if (LiveText == null || _liveRecord == null) return;
            UpdateDecodeRouteCard();
            // R588: the UI is about to read the record, so it pays the drain —
            // the staged backlog always lands, even if the worker never won
            // an uncontended TryEnter.
            DrainLiveIngest(true);
            RefreshLiveQualitySnapshot();
            string state = _liveRunning
                ? (_liveStreamGapless ? "live [DMA stream]" : "live")
                : "frozen";
            if (_liveRunning && !_liveFollow)
                state += " [view paused; End resumes]";
            if (_liveRunning && _stopLiveOnOverflow)
                state += " [STOP-ON-LOSS: host cap "
                    + _liveRecord.CapacitySamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples]";
            long ovr = System.Threading.Interlocked.Read(ref _liveStreamOverruns);
            long held, totalReceived, ringDropped;
            int timerRate;
            lock (_liveGate)
            {
                held = _liveRecord.Count;
                totalReceived = _liveRecord.TotalAppendedSamples;
                ringDropped = _liveRecord.DroppedSamples;
                timerRate = _liveRate;
            }
            string rates = " request " + FormatRate(_liveRequestedRate)
                + " / timer " + FormatRate(timerRate)
                + " / host RX " + FormatRate((int)Math.Max(0.0, Math.Min(int.MaxValue, _liveMeasuredRxRate)));
            string quality = _liveLaneEdgeSummary.Length == 0 ? "" : "  ·  " + _liveLaneEdgeSummary;
            // R612: STREAM INTEGRITY - the one number that explains the
            // decode. He asked why 5 MS/s decodes to nonsense while 2 MS/s
            // is mostly fine. The answer was never a decoder fault: a large
            // fraction of the stream never arrives, and a decoder cannot
            // read samples that do not exist.
            //
            // Ring eviction is deliberately NOT counted as loss. The ring
            // rotating means the rolling window moved; nothing is missing
            // from the stream, you simply are not keeping all of it. Only
            // the two REAL losses count: the board's link overruns and this
            // PC's ingest refusals.
            // R613: the audit found this sum wrong in two directions at once.
            // _livePushGapSamples covers only the PUSH leg, so every loss the
            // R185 poll leg reported was missing from the one number that is
            // supposed to account for loss. _liveStreamOverruns is the figure
            // that both legs feed, so it is the honest board-reported total.
            //
            // R696: the third term used to be _liveRefusedPayloadSamples, the
            // host's own refusals. R688 stopped refusing those payloads -- it
            // keeps the salvaged suffix and marks a seam instead, which is
            // where 36.3 % of the audit run's delivered samples came back --
            // and removed the only Interlocked.Add that fed the counter. The
            // read stayed. A counter with no writer contributes a constant
            // zero, so INTEGRITY was not WRONG, but it was carrying a term
            // that could never be anything but zero and a comment claiming it
            // accounted for discarded samples that no longer exist. Removed
            // rather than left to read as if it still measured something.
            long missing = System.Threading.Interlocked.Read(ref _liveStreamOverruns)
                + System.Threading.Interlocked.Read(ref _liveIngestRefused);
            long offered = totalReceived + missing;
            double integrity = offered > 0L ? (100.0 * totalReceived / offered) : 100.0;
            // R613: "stream drops" and the integrity figure were two names for
            // one number, printed side by side as if they were separate losses.
            string loss = "  ·  board reported " + ovr.ToString("N0", CultureInfo.InvariantCulture)
                + " dropped  ·  ring evicted " + ringDropped.ToString("N0", CultureInfo.InvariantCulture)
                + " (window moved, not loss)";
            // R620 (audit defect #6): the poll leg's own continuity verdict.
            // Printed only when it has something to say -- a permanent
            // "block gaps 0" trains the eye to skip the whole line.
            try
            {
                Enf.OcsFFT.Transport.EnfDevice seqDev =
                    Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                long blockGaps = seqDev == null ? 0L : seqDev.LogicPollBlockGaps;
                if (blockGaps > 0L)
                {
                    loss += "  \u00b7  " + blockGaps.ToString("N0", CultureInfo.InvariantCulture)
                        + " whole blocks never arrived on the poll leg ("
                        + (seqDev == null ? 0L : seqDev.LogicPollBlockGapEvents)
                            .ToString("N0", CultureInfo.InvariantCulture)
                        + " breaks, by block sequence)";
                }
            }
            catch (Exception) { }   // a diagnostic may never break the status line
            // R667 (A-PC-01): THE ORIGIN THAT WAS NEVER VERIFIED. A host
            // that attached to a stream already in flight adopted the
            // first sequence it saw as its origin, so everything before
            // that is uncounted and uncountable. Printing a loss figure
            // beside it without saying so would be the same mistake the
            // seam-without-a-length made: the absence of a measurement
            // is not a measurement of zero.
            try
            {
                Enf.OcsFFT.Transport.EnfDevice originDev =
                    Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                if (originDev != null && !originDev.LogicPushOriginVerified)
                {
                    loss += "  \u00b7  PUSH ORIGIN UNVERIFIED: this host attached "
                        + "mid-stream and adopted sequence "
                        + originDev.LogicPushOriginSequence.ToString("N0", CultureInfo.InvariantCulture)
                        + " as its first; the loss figures above are a LOWER BOUND, "
                        + "because nothing here can count what arrived before it was listening.";
                }
            }
            catch (Exception) { }   // a diagnostic may never break the status line
            // R668 (A-PC-11 / B19): THE OTHER WINDOW'S PLAN, finally
            // readable from this one. The Digital Output window computes
            // the sampling rate its SPI plan needs and has shown it as
            // text since R499; this window owns the rate that has to
            // satisfy it and never saw the number. Now the offer is a
            // value, so the comparison is arithmetic instead of
            // eyesight — and it is made against the rate this capture is
            // ACTUALLY running at, which is the only rate that matters
            // and the one the other window cannot know.
            try
            {
                double capturedRate = Fs;
                // R669 (B19): report it, so the planning window can ask
                // the same question from its side. R668 made this
                // comparison possible in ONE direction; the operator
                // configuring the output still could not learn that the
                // instrument was too slow without walking to the other
                // window. One published number closes the loop.
                Enf.OcsFFT.Core.Signals.LogicRateExchange.PublishCaptureRate(capturedRate);
                string rateVerdict =
                    Enf.OcsFFT.Core.Signals.LogicRateExchange.VerdictFor(capturedRate);
                if (!string.IsNullOrEmpty(rateVerdict))
                {
                    loss += "  \u00b7  " + rateVerdict;
                }
            }
            catch (Exception) { }   // a diagnostic may never break the status line
            // Host push queue pressure remains visible. Overflow is terminal:
            // no successor can be joined to the preserved prefix without a
            // certified new origin, even in the Continue loss policy.
            try
            {
                Enf.OcsFFT.Transport.EnfDevice qDev =
                    Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                if (qDev != null)
                {
                    long peak = qDev.LogicPushPeakQueuedBytes;
                    long byteRefusals = qDev.LogicPushByteBudgetRefusals;
                    long live = qDev.LogicPushQueuedBytes;
                    if (peak > 0L)
                    {
                        loss += "  \u00b7  push queue "
                            + (live / (1024.0 * 1024.0)).ToString("0.##", CultureInfo.InvariantCulture)
                            + " MiB now, peak "
                            + (peak / (1024.0 * 1024.0)).ToString("0.##", CultureInfo.InvariantCulture)
                            + " MiB";
                    }
                    // The episode counter is the only one of these that
                    // is a LIVE condition rather than a history: non-zero
                    // means events are being refused at this moment and
                    // the seam has not been declared yet.
                    long pending = qDev.LogicPushPendingGapEvents;
                    if (pending > 0L)
                    {
                        loss += "  \u00b7  OVERFLOWING NOW: "
                            + pending.ToString("N0", CultureInfo.InvariantCulture)
                            + " event(s) refused; verified prefix only, STOP and re-arm required";
                    }
                    if (byteRefusals > 0L)
                    {
                        loss += "  \u00b7  QUEUE BYTE BUDGET REACHED: "
                            + byteRefusals.ToString("N0", CultureInfo.InvariantCulture)
                            + " event(s) refused with the 16,384-event cap still "
                            + "unfilled \u2014 the bound that bit was the memory one";
                    }
                }
            }
            catch (Exception) { }   // a diagnostic may never break the status line
            // R667 (B20): the command plane's own failure counters. Every
            // one of these means a caller bug that used to deadlock the
            // instrument in silence; zero is the expected reading, so the
            // line stays quiet until one of them fires.
            try
            {
                Enf.OcsFFT.Transport.EnfDevice planeDev =
                    Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                if (planeDev != null)
                {
                    long dbl = planeDev.RefusedDoubleReleases;
                    long foreign = planeDev.RefusedForeignReleases;
                    long abandoned = planeDev.AbandonedHoldWaits;
                    if (dbl + foreign + abandoned > 0L)
                    {
                        loss += "  \u00b7  COMMAND PLANE: "
                            + dbl.ToString("N0", CultureInfo.InvariantCulture)
                            + " double release(s), "
                            + foreign.ToString("N0", CultureInfo.InvariantCulture)
                            + " foreign release(s), "
                            + abandoned.ToString("N0", CultureInfo.InvariantCulture)
                            + " abandoned wait(s) \u2014 each one would have frozen the "
                            + "wire before R667; they are refused now, but the caller "
                            + "that caused them is still wrong.";
                    }
                }
            }
            catch (Exception) { }   // a diagnostic may never break the status line
            // R613: the kernel is a buffer we do not own and cannot count.
            // If the OS refused our 16 MiB request and left the 64 KiB
            // default, it holds ~47 of our 1412-byte datagrams -- about 21 ms
            // of a 3 MB/s stream -- and anything lost there is invisible to
            // every counter above. Say the granted size out loud whenever it
            // is small enough to matter.
            try
            {
                // R615: the explicit type is not decoration. cs_member_model
                // only infers `var x = new T(...)`, so writing `var` here hid
                // this very line's member access from the guard that exists to
                // catch exactly this -- and it reached the owner as a CS1061.
                Enf.OcsFFT.Transport.EnfDevice devNow =
                    Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
                int rcv = devNow == null ? 0 : devNow.ReceiveBufferBytes;
                if (rcv > 0 && rcv < 1024 * 1024)
                    loss += "  \u00b7  SOCKET BUFFER " + (rcv / 1024).ToString("N0", CultureInfo.InvariantCulture)
                        + " KB (asked for 16,384 KB \u2014 the OS refused). That holds about "
                        + (rcv / 1412).ToString("N0", CultureInfo.InvariantCulture)
                        + " push datagrams; any host stall longer than that loses them"
                        + " inside the kernel, where no counter here can see them.";
            }
            catch (Exception) { }
            if (missing > 0L)
            {
                loss += "  ·  INTEGRITY " + integrity.ToString("0.0", CultureInfo.InvariantCulture)
                    + "% — " + missing.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples never arrived. Each gap is drawn on every lane as a"
                    + " vertical tick through the rails with the trace broken either side:"
                    + " that mark is NOT noise and NOT a glitch on your wire, it is this"
                    + " app saying the samples across it are not adjacent in time."
                    + " Decoders stop at every one, which is why a low integrity reads"
                    + " as nonsense: there is no continuous stream left to decode.";
            }
            // R588: the triple buffer states its own position out loud. A
            // non-zero backlog is normal (the UI is simply behind); a non-zero
            // refusal count is a reportable fault and must never be hidden.
            LiveIngestBuffer ingestNow = _liveIngest;
            if (ingestNow != null)
            {
                long staged = ingestNow.PendingSamples;
                long refused = System.Threading.Interlocked.Read(ref _liveIngestRefused);
                if (staged > 0)
                    loss += "  ·  staged " + staged.ToString("N0", CultureInfo.InvariantCulture);
                if (ingestNow.GrowthEvents > 0)
                    loss += "  ·  buffer grew " + ingestNow.GrowthEvents.ToString(
                        "N0", CultureInfo.InvariantCulture) + "\u00d7";
                if (refused > 0)
                    // R611: say what it DOES to the data, not just that it
                    // happened. The count was always here; what was missing
                    // is that the samples either side are no longer adjacent
                    // -- which until R611 the record could not express, so
                    // the decoder read straight through the hole.
                    loss += "  ·  INGEST BUDGET FULL: " + refused.ToString(
                        "N0", CultureInfo.InvariantCulture)
                        + " refused (seams marked — this PC is not draining fast"
                        + " enough; lower the rate, fewer lanes, or narrow the decode span)";
            }
            LiveText.Text = state + " · " + totalReceived.ToString("N0", CultureInfo.InvariantCulture)
                + " received / " + held.ToString("N0", CultureInfo.InvariantCulture) + " held"
                + " · ring " + _liveChunk.ToString("N0", CultureInfo.InvariantCulture)
                + " (" + FormatSeconds(_liveChunk / (double)Math.Max(1, timerRate)) + ")"
                + " · " + (totalReceived * 4.0 / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture)
                + "/" + _liveRecord.CapacityMegabytes.ToString("0.#", CultureInfo.InvariantCulture) + " MB"
                + rates + quality + loss
                + (_liveChartTailAsked > 0L
                    ? "  \u00b7  CHART CAP: drawing the newest "
                        + LiveChartMaxTailSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + " of the " + _liveChartTailAsked.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples this zoom covers (decode span is separate; at 40+ MS/s Live uses newest 5 ms; a frozen capture can be fitted up to 5,000,000 samples)"
                    : string.Empty)
                // R666 (A-PC-04): the pool reports itself. A pool whose
                // saving is asserted rather than counted has not been tested.
                + (_liveTailReuses + _liveTailAllocations > 0L
                    ? "  \u00b7  " + DescribeLiveTailPool() + "  \u00b7  record "
                        + _liveRecord.DescribeAllocation()
                    : string.Empty);
            if (QuickLiveStatusText != null)
            {
                QuickLiveStatusText.Text = state + " · "
                    + totalReceived.ToString("N0", CultureInfo.InvariantCulture) + " smp · RX "
                    + FormatRate((int)Math.Max(0.0, Math.Min(int.MaxValue, _liveMeasuredRxRate)))
                    + " / " + FormatRate(timerRate)
                    + (ovr > 0 ? " · drops " + ovr.ToString("N0", CultureInfo.InvariantCulture) : "");
                QuickLiveStatusText.ToolTip = _liveLaneEdgeSummary + loss;
            }
        }

        /// <summary>Stop the worker and (optionally) freeze what it has — the
        /// frozen record goes through the normal publish door, so the whole
        /// analyzer (decoders, markers, navigator, statistics) works on it.</summary>
        private void StopLive(bool publish)
        {
            _liveStop = true;
            if (_liveTimer != null)
            {
                _liveTimer.Stop();
                _liveTimer.Tick -= OnLiveTick;
                _liveTimer = null;
            }
            // R619 (audit defect #2, CRITICAL): Join's RESULT is the only
            // thing that says who owns the ingest buffer from here on. It was
            // discarded and the reference dropped unconditionally, so the
            // comment below ("the producer thread has been joined") was a
            // claim, not a fact — and when it was false this thread Flushed
            // and drained a buffer another thread was still writing.
            bool workerExited = true;
            if (_liveWorker != null)
            {
                workerExited = _liveWorker.Join(600);
                if (!workerExited)
                {
                    // One longer wait before giving up: the usual cause is a
                    // board command in flight, which ends on its own timeout.
                    workerExited = _liveWorker.Join(2400);
                }
                if (workerExited) _liveWorker = null;   // else KEEP it: StartLive reads it
            }
            if (!workerExited)
            {
                // Keep ownership while the worker is active. Its completion
                // is posted back automatically; a user need not guess when
                // to press Stop a second time. Join only off the dispatcher.
                if (!_liveStopCompletionQueued)
                {
                    _liveStopCompletionQueued = true;
                    System.Threading.Thread stoppedWorker = _liveWorker;
                    bool publishWhenDone = publish;
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        stoppedWorker.Join();
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _liveStopCompletionQueued = false;
                            if (!_analyzerClosed && object.ReferenceEquals(_liveWorker, stoppedWorker)
                                && _liveRunning) StopLive(publishWhenDone);
                        }));
                    });
                }
                HintText.Text = "Live is still stopping; the worker owns the record. The frozen prefix will publish when it exits.";
                return;
            }
            // R588: once the producer thread really has exited, this thread is
            // the sole owner of the ingest buffer and may Flush it. Drain
            // BEFORE anything reads _liveRecord — otherwise stopping would
            // throw away up to one whole staged block of real samples, which
            // is exactly the loss this buffer exists to prevent.
            // R619: and if it has NOT exited, do neither. A Flush racing the
            // producer is the corruption this defect is about; losing the tail
            // block is the smaller harm, and it is stated rather than hidden.
            if (workerExited)
            {
                // R623 (audit #8): Flush returns false when publishing the
                // last partial block would breach the hard budget. The block
                // is not discarded -- it simply stays in the fill slot -- but
                // at STOP there is no later Flush, so those samples are gone
                // and nobody was told. The `false` was dropped on the floor.
                // Ask how many are at stake first, then account for them in
                // the same total the integrity line already uses.
                if (_liveIngest != null)
                {
                    // With the producer joined, recycle ready blocks first.
                    // A final partial fill may need a replacement block to
                    // publish; draining releases one without allocating or
                    // falsely reporting recoverable samples as lost.
                    DrainLiveIngest(true);
                    long stranded = _liveIngest.PendingFillSamples;
                    if (!_liveIngest.Flush() && stranded > 0)
                        System.Threading.Interlocked.Add(ref _liveIngestRefused, stranded);
                    DrainLiveIngest(true);
                }
            }
            _liveRunning = false;
            Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
            _decodeSessionVersion++;
            _liveClock.Stop();
            RefreshLiveQualitySnapshot(true);
            LiveButton.Content = "\u25cf Live";
            if (QuickLiveButton != null) QuickLiveButton.Content = "\u25cf Live";
            if (FinishDecodedGate(publish)) return;
            if (!publish || _liveRecord == null || _liveRecord.Count == 0)
            {
                UpdateLiveText();
                if (publish) HintText.Text = "Live stopped \u2014 it had not received a sample yet.";
                return;
            }
            // A deep snapshot is explicitly opt-in through the depth menu.
            // Keep the old 5 M default cap for existing workflows; never try to
            // allocate a single array beyond 50 M even when the ring is larger.
            long FreezeMax = _liveFreezeLimitSamples;
            uint[] words;
            int[] burstStarts;
            long held;
            long wrapped;
            long[] snapshotGaps;
            long elapsedStart;
            lock (_liveGate)
            {
                held = _liveRecord.Count;
                wrapped = _liveRecord.DroppedSamples;
                words = held <= FreezeMax
                    ? _liveRecord.Snapshot(out burstStarts)
                    : _liveRecord.Tail((int)FreezeMax, out burstStarts);
                snapshotGaps = _liveRecord.SegmentGapsFor(words.Length);
                elapsedStart = _liveRecord.ElapsedSliceStartSample(words.Length);
            }
            string source = (_liveStreamGapless ? "live circular-DMA stream record \u2014 " : "live board record \u2014 ")
                + words.Length.ToString("N0", CultureInfo.InvariantCulture) + " newest samples of "
                + held.ToString("N0", CultureInfo.InvariantCulture) + " held ("
                + BudgetText() + " budget)"
                + (wrapped > 0 ? ", the ring wrapped " + wrapped.ToString(
                    "N0", CultureInfo.InvariantCulture) + " older samples" : "");
            UpdateLiveText();
            // R185: streaming mode has no periodic _liveChunk burst cuts.
            // burstStarts records reported discontinuities; undetected loss remains unknown.
            _captureRate = _liveRate;
            long droppedPlusSkipped = wrapped + (held - words.Length);
            // R705f (m-7): safe because the worker has been JOINED above --
            // see the invariant on _liveChunk. The divisor here is the one
            // every sample in `words` was produced under.
            _rawSegmentLength = _liveStreamGapless ? 0 : _liveChunk;
            _rawSegmentOffset = (!_liveStreamGapless && _liveChunk > 1) ? (int)(droppedPlusSkipped % _liveChunk) : 0;
            _rawSegmentStarts = burstStarts;
            // R667 (B05): and the gap lengths that line up with them. The
            // record has been able to answer this since R647; the window
            // never asked, so every CSV and VCD export of a live capture
            // fell back to "seam of unknown length" even when the board
            // had told us the number.
            _rawSegmentGaps = snapshotGaps;
            // R647 (B05): words[0] is not acquisition sample 0 — the ring
            // dropped `wrapped` older samples and this tail skipped
            // (held - words.Length) more. That sum is exactly how far in
            // the first published sample sits, and it is MEASURED, not
            // guessed, so the exports may draw a real axis with it.
            _rawStartSample = droppedPlusSkipped;
            _rawElapsedStartSample = elapsedStart;
            ReadLaneSetup();
            // The expensive exact atlas is post-Stop work. Do not hide it
            // behind the decoder-panel toggle for a stopped live record.
            _deferAutoDecodeOnce = false;
            PublishCapture(words, words.Length, source, recordLanes: _liveLaneExtent);
            double recordSpan = words.Length / Fs;
            if (recordSpan > 0.0)
            {
                double liveBurstSpan = Math.Min(recordSpan, Math.Max(1.0 / Fs, Math.Min(LiveViewSamples, _liveChunk > 0 ? _liveChunk : LiveViewSamples) / Fs));
                double viewSpan = (_liveWindowSeconds > 0.0 && _liveWindowSeconds <= recordSpan)
                    ? _liveWindowSeconds
                    : liveBurstSpan;
                double frozenFrom = Math.Max(0.0, recordSpan - viewSpan);
                LaneChart.SetViewWindow(frozenFrom, recordSpan, false);
                SyncRecordNavigator();
                UpdateWindowStats();
            }
            HintText.Text = HintText.Text + "  \u00b7  frozen from the live record \u2014 press \u25cf Live to resume.";
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            if (_finiteGateScanBusy)
            {
                if (_finiteGateScanCancellation != null) _finiteGateScanCancellation.Cancel();
                HintText.Text = "Decoded scan cancelled; press Clear again after it stops.";
                return;
            }
            if (_boardCaptureBusy) _boardCaptureCancel = true;
            if (_liveRunning)
            {
                // R170: Clear owns the live loop too — a cleared window must
                // not keep a worker filling a ring nobody sees.
                StopLive(false);
                if (_liveRunning) return; // worker still owns the buffer
            }
            _liveRecord = null;
            _livePushedSamples = 0;
            _displayIgnore = DecodedValueIgnoreFilter.Parse(null);
            _displayGateFromSeconds = _displayGateToSeconds = null;
            _capture = null;
            _rawWords = null;
            _rawRecordIsUnfiltered = false;
            _loadedSessionConfig = null;
            _loadedSessionCreatedUtc = null;
            _loadedUnavailableAnchor = null;
            _rawSegmentLength = 0;
            _rawSegmentOffset = 0;
            _rawSegmentStarts = null;
            _rawSegmentGaps = null;
            _rawStartSample = 0;
            _rawElapsedStartSample = null;
            _pendingTriggerMarkerSec = null;
            _pendingTriggerMarkerLabel = null;
            if (_autoDecodeTimer != null) _autoDecodeTimer.Stop();
            if (_offlineCaptureLaneCount != 0)
            {
                _offlineCaptureLaneCount = 0;
                SyncHardwareLaCapabilities();
            }
            LaneChart.ClearAll();
            ClearFrozenDecoderEvidence();
            RebuildTimeline(null);
            DecodeList.ItemsSource = null;
            _decodeRows.Clear();
            _rowSources.Clear();
            _visibleRows.Clear();
            _visibleSources.Clear();
            DecodeCountText.Text = "0 rows";
            ExportDecodeButton.IsEnabled = false;
            System.Threading.Interlocked.Increment(ref _laneStatsGeneration);
            StatsList.ItemsSource = null;
            LaneChart.ClearLaneBadges();   // D-4: no capture, no badges
            LaneChart.ClearMeasureRegions();   // D-6: the glass dies with the capture
            BuildWindowIndex(null);
            if (WindowStats != null) WindowStats.Text = "";
            MeasureCards.Children.Clear();
            _measureCards.Clear();
            DecodeButton.IsEnabled = false;
            MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
            HintText.Text = "Cleared.";
        }
        // ==================================================================
        // R99 (Epoch 1.2): the EVENT TIMELINE pipeline
        // ==================================================================
        /// <summary>Give each decoder result a distinct frame namespace in
        /// this newly rebuilt timeline. The normal event source is unchanged;
        /// only the observed-CS group gets the instance-local namespace.</summary>
        private static void AddTimelineDecoderEvents(UnifiedCapture capture,
            List<KeyValuePair<string, DecoderResult>> results)
        {
            for (int i = 0; i < results.Count; i++)
            {
                KeyValuePair<string, DecoderResult> item = results[i];
                if (item.Value != null && item.Value.Error == null)
                    DecodeEvents.AddTo(capture, item.Key, item.Value,
                        "timeline:" + i.ToString(CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Rebuild the event capture + database (whole replacement):
        /// the logic capture bridged to UnifiedCapture, plus the decode
        /// output as typed events. Null capture clears.</summary>
        private void RebuildTimeline(List<KeyValuePair<string, DecoderResult>> results, LogicCapture captureOverride = null)
        {
            LogicCapture timelineSource = captureOverride ?? _capture;
            _eventCapture = timelineSource == null ? null : UnifiedCapture.FromLogic(timelineSource, "LA");
            if (_eventCapture != null && results != null)
            {
                // D-1: every stack instance's rows join the SAME event
                // timeline (an error result contributes nothing — its rows
                // never existed).
                AddTimelineDecoderEvents(_eventCapture, results);
            }
            _events = _eventCapture == null ? null : new EventDatabase(_eventCapture);
            // R118 invalidated the old matches here; R657 re-runs them.
            // A new decode does invalidate the old RESULT, but wiping it was
            // the wrong conclusion: under a live capture this path fires on
            // every pass, so the user's search was erased several times a
            // second while its text sat in the box looking active.
            ReapplyPatternSearch();
            TimelineStrip.SetEvents(_events);
            TimelineHeaderText.Text = _events == null
                ? Enf.OcsFFT.App.Loc.Get("Str.EventTimeline")
                : Enf.OcsFFT.App.Loc.Get("Str.EventTimeline") + " — " + _events.Summary();
            SyncTimelineWindow();
        }

        /// <summary>Push the chart's visible window to the strip.</summary>
        private void SyncTimelineWindow()
        {
            double a, b;
            if (LaneChart.TryGetViewWindow(out a, out b))
            {
                TimelineStrip.SetWindow(a, b);
            }
        }

        /// <summary>Timeline click -> the R80 band contract: select the matching
        /// decode row (its handler zooms the chart); events without a row zoom
        /// the chart directly around their span.</summary>
        private void OnTimelineEventClicked(CaptureEvent evt)
        {
            int found = -1;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (Math.Abs(_visibleRows[i].StartSeconds - evt.TimeSeconds) < 1e-12)
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
            {
                for (int i = 0; i < _visibleRows.Count; i++)
                {
                    DecoderRow row = _visibleRows[i];
                    if (row.StartSeconds <= evt.TimeSeconds && evt.TimeSeconds <= row.EndSeconds)
                    {
                        found = i;
                        break;
                    }
                }
            }
            if (found >= 0)
            {
                DecodeList.SelectedIndex = found;
                DecodeList.ScrollIntoView(DecodeList.Items[found]);
                return;
            }
            double a, b;
            if (!LaneChart.TryGetViewWindow(out a, out b)) return;
            double viewSpan = Math.Max(b - a, 1e-6);
            double end = evt.EndSeconds ?? evt.TimeSeconds;
            double margin = Math.Max((end - evt.TimeSeconds) * 0.25, viewSpan * 0.1);
            LaneChart.SetViewWindow(evt.TimeSeconds - margin, end + margin);
            HintText.Text = "Timeline: " + evt.Kind
                + (string.IsNullOrEmpty(evt.Source) ? "" : " · " + evt.Source)
                + " @ " + FormatSeconds(evt.TimeSeconds)
                + (evt.EndSeconds.HasValue ? "…" + FormatSeconds(evt.EndSeconds.Value) : "")
                + (string.IsNullOrEmpty(evt.Label) ? "" : " — " + evt.Label);
        }

        // ==================================================================
        // Per-lane statistics table
        // ==================================================================
        /// <summary>R174.5 (his order: «اینا را هم بایستی وقت داده بشن با داده
        /// واقعی»): the per-lane MEASUREMENT table. The old one printed sample
        /// counts and read EVERY lane including the ones switched off; this
        /// one measures the lanes the Lanes page reads, over the whole record,
        /// with LaneMeasurements' own honest report — real units, `n/a` where
        /// a pulse is incomplete, never an invented zero.</summary>
        /// <summary>R174.8: the measurement table follows the SAME door as
        /// the chart — a CAPTURE measures the capture, LIVE measures the
        /// live ring (the record that is actually filling). Before this,
        /// the table went stale the moment Live started, which is exactly
        /// the "the picture and the readout disagree" class he keeps
        /// catching.</summary>
        private void FillLaneStatistics()
        {
            long gen = System.Threading.Interlocked.Increment(ref _laneStatsGeneration);
            if (StatsList == null) return;
            LogicCapture source = _capture;
            double rate = _capture != null ? _capture.SampleRateHz : _liveRate;
            int samples = _capture != null ? _capture.SampleCount : 0;
            if (source == null && _liveRecord != null)
            {
                // R174.8 / R179: the live table measures the SAME unbroken DMA
                // burst (with the same lane glitch filter) that the chart paints —
                // never splicing disjoint DMA chunks across readout dead time.
                uint[] snap;
                DrainLiveIngest(true);   // R588: never paint a view that is missing staged samples
                lock (_liveGate) { snap = _liveRecord.LatestContiguous(LiveViewSamples); }
                if (snap != null && snap.Length > 0)
                {
                    int ignoredSuppressed;
                    snap = LogicFilter.Apply(snap, ChannelCatalog.DigitalInputCount,
                        _laneMinSamples, out ignoredSuppressed);
                    source = new LogicCapture(snap, _liveRate, ChannelCatalog.DigitalInputCount);
                    samples = snap.Length;
                }
            }
            if (source == null)
            {
                StatsList.ItemsSource = null;
                if (MeasureStatus != null) MeasureStatus.Text = "no record";
                return;
            }
            bool[] shown = LaneVisibility();
            int[] knownCounts = (source == _capture && _lastLaneEdgeCounts != null)
                ? (int[])_lastLaneEdgeCounts.Clone() : null;
            var pinNames = new string[source.LaneCount];
            for (int lane = 0; lane < source.LaneCount; lane++)
            {
                pinNames[lane] = LanePinName(lane);
            }
            bool isLiveSnapshot = (_capture == null && _liveRecord != null);
            if (source == _capture && source.SampleCount > 200000)
            {
                StatsList.ItemsSource = null;
                if (MeasureStatus != null)
                {
                    MeasureStatus.Text = "measuring " + samples.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples at " + FormatRate(rate) + "…";
                }
                System.Threading.Tasks.Task.Run(() =>
                {
                    int measuredAsync;
                    List<LaneRow> asyncRows = BuildLaneStatRows(source, shown, knownCounts, pinNames, out measuredAsync);
                    return new KeyValuePair<List<LaneRow>, int>(asyncRows, measuredAsync);
                }).ContinueWith(t =>
                {
                    if (t.IsFaulted || t.IsCanceled || _analyzerClosed) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_analyzerClosed
                            || System.Threading.Interlocked.Read(ref _laneStatsGeneration) != gen
                            || !object.ReferenceEquals(_capture, source))
                            return;
                        StatsList.ItemsSource = t.Result.Key;
                        if (MeasureStatus != null)
                        {
                            MeasureStatus.Text = t.Result.Value == 0
                                ? "no lane is switched on (see the Lanes page)"
                                : t.Result.Value.ToString(CultureInfo.InvariantCulture) + " lane(s) measured over "
                                  + samples.ToString("N0", CultureInfo.InvariantCulture)
                                  + " samples at " + FormatRate(rate);
                        }
                    }));
                });
                return;
            }

            int measured;
            List<LaneRow> rows = BuildLaneStatRows(source, shown, knownCounts, pinNames, out measured);
            StatsList.ItemsSource = rows;
            if (MeasureStatus != null)
            {
                MeasureStatus.Text = measured == 0
                    ? "no lane is switched on (see the Lanes page)"
                    : measured.ToString(CultureInfo.InvariantCulture) + " lane(s) measured over "
                      + samples.ToString("N0", CultureInfo.InvariantCulture)
                      + " samples at " + FormatRate(rate)
                      + (isLiveSnapshot ? " (live)" : "");
            }
        }

        private static List<LaneRow> BuildLaneStatRows(LogicCapture source, bool[] shown,
            int[] knownCounts, string[] pinNames, out int measured)
        {
            var rows = new List<LaneRow>();
            measured = 0;
            for (int lane = 0; lane < source.LaneCount; lane++)
            {
                if (lane < shown.Length && !shown[lane]) continue;
                int knownEdges = (knownCounts != null && lane < knownCounts.Length)
                    ? knownCounts[lane] : -1;
                if (knownEdges == 0)
                {
                    LaneMeasurementReport idleRep = LaneMeasurements.Measure(source, lane, 0);
                    measured++;
                    rows.Add(new LaneRow(
                        pinNames[lane],
                        idleRep.EdgeCount.ToString(CultureInfo.InvariantCulture),
                        "\u2014",
                        "\u2014",
                        FormatWidths(idleRep.HighMinSeconds, idleRep.HighMeanSeconds, idleRep.HighMaxSeconds),
                        FormatWidths(idleRep.LowMinSeconds, idleRep.LowMeanSeconds, idleRep.LowMaxSeconds),
                        "\u2014"));
                    continue;
                }
                LaneMeasurementReport r = LaneMeasurements.Measure(source, lane);
                measured++;
                rows.Add(new LaneRow(
                    pinNames[lane],
                    r.EdgeCount.ToString(CultureInfo.InvariantCulture),
                    r.FrequencyHz > 0 ? PatternTruth.FormatHz(r.FrequencyHz) : "\u2014",
                    double.IsNaN(r.DutyCyclePercent)
                        ? "\u2014"
                        : r.DutyCyclePercent.ToString("F2", CultureInfo.InvariantCulture) + " %",
                    FormatWidths(r.HighMinSeconds, r.HighMeanSeconds, r.HighMaxSeconds),
                    FormatWidths(r.LowMinSeconds, r.LowMeanSeconds, r.LowMaxSeconds),
                    double.IsNaN(r.PeriodMeanSeconds)
                        ? "\u2014"
                        : PatternTruth.FormatSeconds(r.PeriodMeanSeconds)));
            }
            return rows;
        }

        /// <summary>"50.0 µs / 50.1 µs / 50.4 µs" — min/mean/max in the unit
        /// that fits the number (never a bare count of samples).</summary>
        private static string FormatWidths(double min, double mean, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(mean) || double.IsNaN(max)) return "\u2014";
            return PatternTruth.FormatSeconds(min) + " / "
                + PatternTruth.FormatSeconds(mean) + " / "
                + PatternTruth.FormatSeconds(max);
        }

        private void OnMeasureLanes(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Measure lanes: capture first — there is no record to measure.";
                return;
            }
            FillLaneStatistics();
            HintText.Text = "Measured every lane the Lanes page reads, over the whole record — "
                + "complete pulses only; a missing pulse reads n/a, never zero.";
        }

        private void OnSaveMeasurements(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Save measurements: capture first — there is no record to measure.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the per-lane measurement table",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "lane-measurements.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                int rows = Enf.OcsFFT.Core.Capture.LaneMeasurementExport.Save(
                    dialog.FileName, _capture, LaneVisibility(), ChannelCatalog.DigitalInputCount,
                    CurrentBoardCapabilities());
                HintText.Text = "Measurement table written: " + rows.ToString(CultureInfo.InvariantCulture)
                    + " lane row(s) — seconds everywhere, n/a where a pulse is incomplete, "
                    + "and the header names the rate and each lane's pin.";
            }
            catch (Exception ex)
            {
                HintText.Text = "The measurement table could NOT be written: " + ex.Message;
            }
        }

        /// <summary>R174.5: one measurement row — its lane names its MCU pin,
        /// and every time cell is formatted in the unit that fits it.</summary>
        private sealed class LaneRow
        {
            private readonly string _lane, _edges, _frequency, _duty, _high, _low, _period;
            public LaneRow(string lane, string edges, string frequency, string duty,
                string high, string low, string period)
            {
                _lane = lane; _edges = edges; _frequency = frequency;
                _duty = duty; _high = high; _low = low; _period = period;
            }
            public string Lane { get { return _lane; } }
            public string Edges { get { return _edges; } }
            public string Frequency { get { return _frequency; } }
            public string Duty { get { return _duty; } }
            public string High { get { return _high; } }
            public string Low { get { return _low; } }
            public string Period { get { return _period; } }
        }

        // ==================================================================
        // A/B timing markers (edge-snapped on the selected lane)
        // ==================================================================
        // ==================================================================
        // D-6: THE MEASUREMENTS PANEL (his Logic-2 spec: «add measurement
        // بزنم و بعد از یک جای تایمی رو انتخاب کنم روی هر کدوم از
        // سیگنال‌ها ... خیلی تمیز و قشنگ»): a glass region on the chart +
        // a card per region — pick its lane, the card reads the lane inside
        // the region (f · duty · edges · T1/T0 totals and min/max, honest
        // partial runs at the region edges).
        // ==================================================================
        private void OnAddMeasurement(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Capture a signal first \u2014 a measurement needs samples.";
                return;
            }
            double va, vb;
            if (!LaneChart.TryGetViewWindow(out va, out vb) || vb <= va)
            {
                va = 0;
                vb = (_capture.SampleCount - 1) / _capture.SampleRateHz;
            }
            int id = LaneChart.AddMeasureRegion(va + (vb - va) * 0.4, va + (vb - va) * 0.6);
            MeasureCard card = BuildMeasureCard(id);
            _measureCards.Add(card);
            MeasureCards.Children.Add(card.Card);
            RefreshMeasureCards();
            HintText.Text = "Measurement " + _measureCards.Count.ToString(CultureInfo.InvariantCulture)
                + " \u2014 drag the glass box (and its edges) on the chart; the card reads its lane inside it.";
        }

        private MeasureCard BuildMeasureCard(int regionId)
        {
            // Keep all catalogue indices for wider future profiles, with
            // unavailable entries disabled under the current board/capture.
            var laneBox = new ComboBox { MinWidth = 58, FontSize = 11 };
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                laneBox.Items.Add(new ComboBoxItem { Content = LanePinName(lane) });
            }
            UpdateLaneChoiceAvailability(laneBox, 0, true, true);
            laneBox.SelectedIndex = Math.Max(0, Math.Min(EffectiveActiveLanes() - 1,
                LaneCombo.SelectedIndex));
            var card = new MeasureCard { RegionId = regionId, LaneBox = laneBox };
            var title = new TextBlock
            {
                Text = "\u25AB measurement",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xD8, 0xFF))
            };
            var remove = new Button
            {
                Content = "\u00D7",
                MinWidth = 24,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Remove this measurement (and its glass region)."
            };
            remove.Click += delegate { RemoveMeasureCard(card); };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(title);
            head.Children.Add(laneBox);
            head.Children.Add(remove);
            card.Stats = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xDC)),
                Text = "\u2014"
            };
            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(card.Stats);
            card.Card = new Border
            {
                Child = body,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(8, 6, 8, 6),
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0x14, 0x14, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x42)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3)
            };
            laneBox.SelectionChanged += delegate { RefreshMeasureCard(card); };
            return card;
        }

        private void RemoveMeasureCard(MeasureCard card)
        {
            LaneChart.RemoveMeasureRegion(card.RegionId);
            MeasureCards.Children.Remove(card.Card);
            _measureCards.Remove(card);
        }

        private void RefreshMeasureCards()
        {
            foreach (MeasureCard card in _measureCards) RefreshMeasureCard(card);
        }

        /// <summary>R174.6 (his «add measurement» card, measured the way the
        /// table is): the card reads its lane inside the glass region through
        /// LaneMeasurements.MeasureRange — ONE law with the Lane stats table,
        /// so the two can never show different numbers for the same window.
        ///
        /// The old card had three defects: it estimated the frequency as
        /// half the edge count over the span (blind to an odd count and to a
        /// non-50 % duty), it summed the clipped partial runs into the
        /// min/mean/max, and it printed a fat 0 where nothing could be
        /// measured. Now: complete pulses only, NaN reads as n/a, and the
        /// duty is the window's own proportion with its resolution stated.
        /// </summary>
        private void RefreshMeasureCard(MeasureCard card)
        {
            if (card == null || card.Stats == null) return;
            // R174.9: the card follows the SAME door as the table and the
            // chart — a CAPTURE reads the capture; LIVE reads the live tail
            // (the region's absolute time intersected with the window the
            // chart is painting this tick). Before, a card added during Live
            // read "\u2014" forever.
            LogicCapture source = _capture;
            double t0 = 0.0;
            if (source == null && _liveRecord != null)
            {
                uint[] tail;
                long count;
                long cardBase;
                lock (_liveGate)
                {
                    count = _liveRecord.Count;
                    // R603/D2: a region is read off the chart's own clock, so
                    // this window's origin must be the chart's — absolute.
                    cardBase = _liveRecord.OldestAbsoluteSample;
                    tail = _liveRecord.LatestContiguous(LiveViewSamples);
                }
                if (tail != null && tail.Length > 1)
                {
                    int ignoredSuppressed;
                    tail = LogicFilter.Apply(tail, ChannelCatalog.DigitalInputCount,
                        _laneMinSamples, out ignoredSuppressed);
                    source = new LogicCapture(tail, _liveRate, ChannelCatalog.DigitalInputCount);
                    t0 = (cardBase + count - tail.Length) / (double)_liveRate;
                }
            }
            if (source == null) { card.Stats.Text = "\u2014"; return; }
            double a, b;
            if (!LaneChart.TryGetMeasureRegion(card.RegionId, out a, out b) || b <= a)
            {
                card.Stats.Text = "(region removed)";
                return;
            }
            int lane = Math.Max(0, Math.Min(ChannelCatalog.DigitalInputCount - 1,
                card.LaneBox.SelectedIndex));
            if (lane < _laneOn.Length && !_laneOn[lane])
            {
                card.Stats.Text = LanePinName(lane)
                    + " is switched off on the Lanes page \u2014 nothing is read there.";
                return;
            }
            double dt = 1.0 / source.SampleRateHz;
            // the region's absolute time, clipped to the data that exists
            double a2 = Math.Max(a, t0);
            double b2 = Math.Min(b, t0 + (source.SampleCount - 1) * dt);
            if (b2 <= a2)
            {
                card.Stats.Text = "the region is behind the live window (it measures a moment the ring no longer holds)";
                return;
            }
            int i0 = Math.Max(0, (int)Math.Ceiling((a2 - t0) / dt));
            int i1 = Math.Min(source.SampleCount - 1, (int)Math.Floor((b2 - t0) / dt));
            // F-35: keep the card's gate aligned with MeasureRange - a
            // 2-sample range holds one edge and a duty cycle.
            if (i1 - i0 < 1) { card.Stats.Text = "region too small (one sample at least)"; return; }

            LaneMeasurementReport r = LaneMeasurements.MeasureRange(source, lane, i0, i1);
            card.Stats.Text =
                "f " + (double.IsNaN(r.FrequencyHz) ? "n/a" : PatternTruth.FormatHz(r.FrequencyHz))
                + " \u00b7 duty " + MeasureNum(r.DutyCyclePercent, "F2") + " %"
                + " (\u00b1" + MeasureNum(r.DutyResolutionPercent, "F2") + ")"
                + " \u00b7 edges " + r.EdgeCount.ToString(CultureInfo.InvariantCulture)
                + "\nT1 min/mean/max " + Widths(r.HighMinSeconds, r.HighMeanSeconds, r.HighMaxSeconds)
                + "\nT0 min/mean/max " + Widths(r.LowMinSeconds, r.LowMeanSeconds, r.LowMaxSeconds)
                + "\nperiod " + Widths(r.PeriodMinSeconds, r.PeriodMeanSeconds, r.PeriodMaxSeconds)
                + " (sd " + MeasureSec(r.PeriodStdSeconds) + ")";
        }

        /// <summary>n/a when it cannot be measured — never a fabricated 0.</summary>
        private static string MeasureNum(double value, string format)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? "n/a" : value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static string MeasureSec(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? "n/a" : PatternTruth.FormatSeconds(value);
        }

        private static string Widths(double min, double mean, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(mean) || double.IsNaN(max)) return "n/a";
            return MeasureSec(min) + " / " + MeasureSec(mean) + " / " + MeasureSec(max);
        }


        /// <summary>D-5: the A/B markers are born INSIDE the visible
        /// window — A at 30 %, B at 70 % of the CURRENT view (the R271
        /// cursor-basis law, LA edition); the whole-capture quarters were
        /// invisible whenever the view sat zoomed elsewhere.</summary>
        private void PlaceMarkersInView(double captureSpan)
        {
            double va, vb;
            double a, b;
            if (LaneChart.TryGetViewWindow(out va, out vb) && vb > va)
            {
                a = va + (vb - va) * 0.3;
                b = va + (vb - va) * 0.7;
            }
            else
            {
                a = captureSpan / 4.0;
                b = captureSpan * 3.0 / 4.0;
            }
            if (a < 0) a = 0;
            if (b > captureSpan) b = captureSpan;
            if (b <= a) b = Math.Min(captureSpan, a + captureSpan * 0.05);
            LaneChart.AddTimeMarker(0, a);
            LaneChart.AddTimeMarker(1, b);
        }

        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            // The constructor sets IsChecked after InitializeComponent; with
            // no capture yet there is nothing to mark (the R59b guard).
            if (_capture == null) return;
            if (MarkerCheck.IsChecked == true)
            {
                if (LaneChart.TimeMarkerPosition(0) == null || LaneChart.TimeMarkerPosition(1) == null)
                {
                    // F-14/F-40: markers span the CAPTURE's axis, not the
                    // rate box's current value (they may differ now).
                    double axisRate = _capture.SampleRateHz > 0.0 ? _capture.SampleRateHz : Fs;
                    double span = (_capture.SampleCount - 1) / axisRate;
                    PlaceMarkersInView(span);   // D-5: born INSIDE the visible window
                }
            }
            else
            {
                LaneChart.RemoveTimeMarkers();
            }
            UpdateMarkerReadout();
        }

        private void OnLaneChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LaneChart != null && LaneCombo != null && LaneCombo.SelectedIndex >= 0)
                LaneChart.SelectedSnapLane = LaneCombo.SelectedIndex;
            if (_restoringSession || _syncingLaneAnchor)
                _pinMapDefaultAnchorLane = Math.Max(0, LaneCombo.SelectedIndex);
            else
            {
                if (!_loadingEditor) _loadedUnavailableAnchor = null;
                RemapUneditedRequiredPinsToLaneAnchor();
            }
            UpdateMarkerReadout();
            ScheduleAutoDecode();   // D-3: the marker lane anchors required-pin defaults
        }

        /// <summary>
        /// Keep the explicit decoder pin map aligned with the marker lane only
        /// for roles which still match the previous automatic consecutive-lane
        /// defaults. A manually remapped role is left untouched. This makes
        /// changing the primary lane from D0 actually move default SCK/MOSI,
        /// TX/RX, etc. instead of merely moving the marker readout.
        /// </summary>
        private void RemapUneditedRequiredPinsToLaneAnchor()
        {
            int nextAnchor = Math.Max(0, LaneCombo != null ? LaneCombo.SelectedIndex : 0);
            int previousAnchor = _pinMapDefaultAnchorLane;
            _pinMapDefaultAnchorLane = nextAnchor;
            if (_loadingEditor || previousAnchor < 0 || previousAnchor == nextAnchor
                || DecoderCombo == null || DecoderCombo.SelectedIndex < 0
                || DecoderCombo.SelectedIndex >= _decoders.Length)
            {
                return;
            }

            IDecoder decoder = _decoders[DecoderCombo.SelectedIndex];
            DecoderPin[] pins = decoder.Pins;
            if (pins == null || pins.Length == 0) return;

            bool changed = false;
            int requiredOffset = 0;
            _remappingDefaultPins = true;
            try
            {
                for (int i = 0; i < pins.Length; i++)
                {
                    if (!pins[i].Required) continue;
                    ComboBox combo;
                    if (!_pinMapCombos.TryGetValue(pins[i].Role, out combo) || combo == null)
                    {
                        requiredOffset++;
                        continue;
                    }

                    int oldDefault = previousAnchor + requiredOffset;
                    int newDefault = nextAnchor + requiredOffset;
                    int selectedLane = combo.SelectedIndex - 1; // index 0 is unmapped
                    bool stillDefault = oldDefault < ChannelCatalog.DigitalInputCount
                        ? selectedLane == oldDefault
                        : selectedLane < 0;
                    if (stillDefault)
                    {
                        int targetIndex = newDefault < EffectiveActiveLanes()
                            ? newDefault + 1 : 0;
                        if (combo.SelectedIndex != targetIndex)
                        {
                            combo.SelectedIndex = targetIndex;
                            changed = true;
                        }
                    }
                    requiredOffset++;
                }
            }
            finally
            {
                _remappingDefaultPins = false;
            }

            if (changed && !_loadingEditor)
            {
                UpdateDecodeHint();
                HarvestEditor();
                RebuildDecoderTabs();
                RefreshPageSummary();
            }
        }

        private void UpdateMarkerReadout()
        {
            if (_capture == null)
            {
                MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
                return;
            }
            int lane = Math.Max(0, LaneCombo.SelectedIndex);
            if (lane >= EffectiveActiveLanes() || lane >= _capture.LaneCount || !_laneOn[lane])
            {
                MarkerText.Text = "Selected lane is off or unavailable.";
                return;
            }
            EdgeList edges = LaneEdges(lane);
            double? ta = LaneChart.TimeMarkerPosition(0);
            double? tb = LaneChart.TimeMarkerPosition(1);
            // F-14: marker positions are time on the CAPTURE's axis; the
            // window's UI Fs can differ (it reflects the box, not a capture
            // made at another rate). Sample index must come from the
            // capture's own rate.
            double captureFs = (_capture.SampleRateHz > 0) ? _capture.SampleRateHz : Fs;

            string aText = "—", bText = "—", deltaText = "—", rateText = "—";
            if (ta != null && tb != null)
            {
                long a = LogicAnalyzer.SnapToEdge(edges, (long)Math.Round(ta.Value * captureFs));
                long b = LogicAnalyzer.SnapToEdge(edges, (long)Math.Round(tb.Value * captureFs));
                aText = a < 0 ? "no edges" : FormatSeconds(a / captureFs) + " (edge " + a + ")";
                bText = b < 0 ? "no edges" : FormatSeconds(b / captureFs) + " (edge " + b + ")";
                if (a >= 0 && b >= 0 && b != a)
                {
                    // R669 (A-PC-02): measure across the seams, not
                    // through them. The recorded difference is only the
                    // true interval when nothing was dropped in between.
                    double recorded = LogicAnalyzer.SecondsBetween(_capture, a, b);
                    // the seams are derived exactly as both exporters
                    // derive them — one definition of a seam, or the
                    // screen and the file disagree again.
                    int[] markerSeams = Enf.OcsFFT.Core.Signals.LogicFilter.BuildSeamIndexArray(
                        _capture.SampleCount, _capture.SegmentLength,
                        _capture.SegmentOffset, _capture.SegmentStarts);
                    double delta = LogicAnalyzer.ElapsedSecondsBetween(
                        _capture, a, b, markerSeams, _capture.SegmentGapSamples);
                    if (double.IsNaN(delta))
                    {
                        // an unmeasured hole sits between the markers: the
                        // interval is at LEAST the recorded one and the
                        // excess is unknown. Saying so is the measurement.
                        deltaText = "\u2265 " + FormatSeconds(recorded)
                            + " (an unmeasured gap lies between A and B)";
                        rateText = "unknown \u2014 the interval is a lower bound";
                    }
                    else
                    {
                        deltaText = FormatSeconds(delta);
                        if (delta > recorded)
                        {
                            deltaText += " (" + FormatSeconds(delta - recorded)
                                + " of it a measured gap)";
                        }
                        rateText = delta > 0 ? FormatRate(1.0 / delta) : "\u2014";
                    }
                }
            }
            // R705j2 (LA rendering audit m2): "The pooled envelope reports
            // level extrema, not their count or positions ... Proposed fix:
            // Label the LOD state ... never present block extrema as exact
            // transitions."
            //
            // This readout is exactly where a user would take block extrema
            // for a transition, and it is exactly where that cannot happen:
            // The native LA chart snaps marker moves against retained source
            // words, not against the density cells; the interval calculation
            // above also uses the capture and its seam metadata.
            //
            // What the user could not tell is that the LINE is an envelope
            // while these numbers are not. Saying so is the whole of m2's
            // remedy, and it is worth saying in this readout rather than in
            // a corner: a mixed block means "both levels occurred here", not
            // "one transition here", and the cure is to zoom in.
            MarkerText.Text = "A @ " + aText + " · B @ " + bText
                + " · Δt = " + deltaText + " · 1/Δt = " + rateText
                + (LaneChart.LastEmitWasPooled
                    ? " · COUNTED EDGE DENSITY (" + LaneChart.LastEmitPooledLanes.ToString(
                          CultureInfo.InvariantCulture)
                        + " lanes): cells count observed transitions and seams; no continuous"
                        + " digital waveform or exact edge location is implied. Marker readings"
                        + " still snap to source edges. Zoom for exact steps."
                    : string.Empty);
        }

        // ==================================================================
        // Decoder extension point (tabular + inline dual view, stage 6.2)
        // ==================================================================
        private void OnDecoderChanged(object sender, SelectionChangedEventArgs e)
        {
            // Guard: the ctor sets SelectedIndex after InitializeComponent, but
            // a defensive null keeps any future XAML change safe (R59b).
            if (UartOptionsPanel == null || SpiOptionsPanel == null
                || I2sOptionsPanel == null || ManchesterOptionsPanel == null
                || SmbusOptionsPanel == null || CanFdOptionsPanel == null
                || LinOptionsPanel == null || OneWireOptionsPanel == null
                || BaudLabel == null) return;
            int serialDecoderIndex = DecoderCombo.SelectedIndex;
            IDecoder selected = serialDecoderIndex >= 0 && serialDecoderIndex < _decoders.Length
                ? _decoders[serialDecoderIndex] : null;
            bool serialOptions = selected is UartDecoder || selected is ModbusRtuDecoder
                || selected is ModbusAsciiDecoder || selected is LinDecoder
                || selected is CanWireDecoder || selected is ManchesterDecoder;
            UartOptionsPanel.Visibility = serialOptions ? Visibility.Visible : Visibility.Collapsed;
            SpiOptionsPanel.Visibility = selected is SpiDecoder ? Visibility.Visible : Visibility.Collapsed;
            ParallelOptionsPanel.Visibility = selected is ParallelBusDecoder ? Visibility.Visible : Visibility.Collapsed;
            LinOptionsPanel.Visibility = selected is LinDecoder ? Visibility.Visible : Visibility.Collapsed;
            OneWireOptionsPanel.Visibility = selected is OneWireDecoder ? Visibility.Visible : Visibility.Collapsed;
            I2sOptionsPanel.Visibility = selected is I2sDecoder ? Visibility.Visible : Visibility.Collapsed;
            ManchesterOptionsPanel.Visibility = selected is ManchesterDecoder ? Visibility.Visible : Visibility.Collapsed;
            SmbusOptionsPanel.Visibility = selected is SmbusDecoder ? Visibility.Visible : Visibility.Collapsed;
            NecOptionsPanel.Visibility = selected is NecIrDecoder ? Visibility.Visible : Visibility.Collapsed;
            Ps2OptionsPanel.Visibility = selected is Ps2Decoder ? Visibility.Visible : Visibility.Collapsed;
            DmxOptionsPanel.Visibility = selected is DmxDecoder ? Visibility.Visible : Visibility.Collapsed;
            JtagOptionsPanel.Visibility = selected is JtagDecoder ? Visibility.Visible : Visibility.Collapsed;
            CanFdOptionsPanel.Visibility = selected is CanFdWireDecoder ? Visibility.Visible : Visibility.Collapsed;
            BaudLabel.Text = selected is CanWireDecoder || selected is ManchesterDecoder
                ? "bitrate" : "baud";
            bool serialFraming = selected is UartDecoder || selected is ModbusRtuDecoder
                || selected is ModbusAsciiDecoder;
            DataBitsCombo.IsEnabled = StopBitsCombo.IsEnabled = ParityCombo.IsEnabled = serialFraming;
            string fixedFraming = serialFraming ? null : "This decoder fixes its framing; only the rate applies.";
            DataBitsCombo.ToolTip = StopBitsCombo.ToolTip = ParityCombo.ToolTip = fixedFraming;
            // D-1: a type change harvests the OUTGOING type first (the
            // panels still hold its values at this moment), then the pin map
            // rebuilds for the new type (defaults: required = consecutive
            // lanes from the marker lane, optional = unmapped) and the chip
            // list refreshes. e may be null (ApplySessionConfig's refresh
            // call) — nothing to harvest then.
            if (!_loadingEditor && e != null && e.RemovedItems != null && e.RemovedItems.Count > 0)
            {
                string oldName = e.RemovedItems[0] as string;
                for (int i = 0; i < _decoders.Length; i++)
                {
                    if (_decoders[i].Name == oldName)
                    {
                        HarvestEditorByIndex(i);
                        break;
                    }
                }
            }
            if (!_loadingEditor && e != null && e.RemovedItems != null
                && e.RemovedItems.Count > 0)
            {
                // A type switch creates a new config. Do not write the old
                // UART rate as CAN bitrate (or 9600 instead of LIN auto).
                _loadingEditor = true;
                try
                {
                    if (selected is CanWireDecoder) BaudBox.Text = "125000";
                    else if (selected is ManchesterDecoder) BaudBox.Text = "100000";
                    else if (selected is LinDecoder) BaudBox.Text = LinDecoder.BaudAuto;
                    else if (serialFraming) BaudBox.Text = "9600";
                    if (selected is OneWireDecoder)
                    {
                        OneWireSlotBox.Text = "70";
                        OneWireResetBox.Text = "480";
                    }
                    // A new decoder type must not inherit a previous page's
                    // stale text when its config has not yet stored a key.
                    if (selected is CanFdWireDecoder)
                    { FdArbBox.Text = "500000"; FdDataBox.Text = "2000000"; }
                    if (selected is DmxDecoder) DmxBaudBox.Text = "250000";
                    if (selected is SpiDecoder) SpiBitsBox.Text = "8";
                    if (selected is I2sDecoder) I2sBitsBox.Text = "16";
                    if (selected is NecIrDecoder) NecToleranceBox.Text = "25";
                    if (selected is ParallelBusDecoder) ParallelWidthBox.Text = "8";
                    if (selected is LinDecoder) LinLengthBox.Text = "auto";
                }
                finally { _loadingEditor = false; }
            }
            RebuildPinMap();
            // D-1: bake the NEW type into the selected instance right away
            // (its fresh defaults + the rebuilt pin combos) so the chip list
            // never shows a stale type between here and the next harvest.
            if (!_loadingEditor) HarvestEditorByIndex(DecoderCombo.SelectedIndex);
            if (!_loadingEditor) RebuildDecoderTabs();   // R123: the tab retitles with the new type
            if (!_loadingEditor && _selectedInstance >= 0 && _selectedInstance < _instances.Count)
                RefreshDecoderGuideSupport(_instances[_selectedInstance]);
            // R655 (B-5/B15): the decoder IS half of the source decision —
            // CAN can never be a board decode and SPI can only be one on a
            // flash that has the engine — so the label has to be re-decided
            // here, not only when the "run on" combo moves.
            RefreshDecodeDecision();
            UpdateWireBudgetText();
            UpdateDecodeViewText();
            ScheduleAutoDecode();   // D-3: a new type decodes at once (the always-on law)
        }

        /// <summary>R666 (A-PC-04): hand out the next slice buffer. A buffer
        /// is re-allocated only when the slice LENGTH changes (start-up, a
        /// zoom change, the ring still filling); in the steady state this
        /// allocates nothing at all and the counters prove it.</summary>
        private uint[] RentLiveTailBuffer(int need)
        {
            uint[] buffer = _liveTailUseB ? _liveTailBufferB : _liveTailBufferA;
            if (buffer == null || buffer.Length != need)
            {
                buffer = new uint[need];
                if (_liveTailUseB) _liveTailBufferB = buffer;
                else _liveTailBufferA = buffer;
                _liveTailAllocations++;
            }
            else
            {
                _liveTailReuses++;
            }
            _liveTailUseB = !_liveTailUseB;
            return buffer;
        }

        /// <summary>R666 (A-PC-04): the pool's own ledger, for the status
        /// line. Measured, not claimed.</summary>
        private string DescribeLiveTailPool()
        {
            long served = _liveTailAllocations + _liveTailReuses;
            if (served <= 0) return string.Empty;
            double pooled = 100.0 * _liveTailReuses / served;
            return "slice pool " + _liveTailReuses.ToString("N0", CultureInfo.InvariantCulture)
                + " of " + served.ToString("N0", CultureInfo.InvariantCulture)
                + " frames reused (" + pooled.ToString("0.0", CultureInfo.InvariantCulture)
                + "%), " + _liveTailAllocations.ToString("N0", CultureInfo.InvariantCulture)
                + " allocated"
                + (_liveTailResizes > 0
                    ? ", " + _liveTailResizes.ToString("N0", CultureInfo.InvariantCulture)
                        + " short reads copied exactly"
                    : "");
        }

        private void OnDecode(object sender, RoutedEventArgs e)
        {
            string summary = RunDecodersCore();
            if (summary != null) HintText.Text = summary;
        }

        /// <summary>D-3: the always-on stack — any mutation of the decoder
        /// stack (type, pins, options, instances, the marker lane) re-decodes
        /// after a 200 ms debounce. Loading an instance into the editor does
        /// not (the stack did not change — the _loadingEditor guard); the
        /// capture path decodes IMMEDIATELY, no debounce.</summary>
        /// <summary>R123: a setting changed ON THE SELECTED PAGE —
        /// write it into the instance NOW (set once, stays set),
        /// retitle the tabs (titles follow type/pins), refresh the
        /// page summary, ride the debounced re-decode. The loading
        /// guard keeps a page paint from ever writing.</summary>
        private void OnPageSettingChanged(object sender, RoutedEventArgs e)
        {
            if (_loadingEditor) return;
            if (_boardCaptureBusy && _finiteGateArmed)
            {
                _boardCaptureCancel = true;
                HintText.Text = "Decoded finite Capture cancelled: decoder settings changed during acquisition.";
                return;
            }
            if (_liveRunning && _gateStart != null)
            {
                FailDecodedGate("Decoder settings changed during the decoded scan. Restart Live with the new settings.");
                return;
            }
            HarvestEditor();
            RebuildDecoderTabs();
            RefreshPageSummary();
            ScheduleAutoDecode();
        }

        private void OnPageSettingSelected(object sender, SelectionChangedEventArgs e)
        {
            OnPageSettingChanged(sender, e);
        }

        private void OnPageSettingText(object sender, TextChangedEventArgs e)
        {
            OnPageSettingChanged(sender, e);
        }

        private void ScheduleAutoDecode()
        {
            if (_loadingEditor || _autoDecodeTimer == null || (_capture == null && !_liveRunning)) return;
            _autoDecodeTimer.Stop();
            _autoDecodeTimer.Start();
        }

        /// <summary>Live decode is coalesced to at most 2 updates/second.
        /// The newest real burst is copied only by RunDecodersCore; a dirty
        /// stream never queues a backlog of UI decode work.</summary>
        private void ScheduleLiveAutoDecode()
        {
            if (_loadingEditor || !_liveRunning || _liveRecord == null || _autoDecodeTimer == null) return;
            long now = _liveClock.ElapsedMilliseconds;
            // R609: two gates, and the SECOND one is the one that matters.
            // The 500 ms floor keeps a cheap decode from running every
            // frame. The duty gate keeps an EXPENSIVE decode from running
            // before the UI has had its share of the time -- without it a
            // pass costing more than 500 ms is re-entered as fast as the
            // dispatcher can drain, which is what "it freezes after a few
            // seconds" actually is. It is not a leak and not the chart:
            // it is a decode whose cost grew past its own schedule as the
            // record filled.
            if (now - _lastLiveDecodeScheduleMs < 500) return;
            if (_decodeInFlight)
            {
                _decodeRefreshRequested = true;
                _liveDecodePending = true;
                return; // never supersede a slow 1 MS/s pass every 500 ms
            }
            // R621 (§25.4 item 4): the 500 ms floor above is the DESIGNED
            // 2 Hz cadence and is not staleness. This one is different --
            // it is the duty gate withholding a refresh the data has
            // already asked for, for as long as 4x the pass cost. Record
            // it so the status line can admit the table is not current.
            if (now < _liveDecodeNextAllowedMs) { _liveDecodePending = true; return; }
            _lastLiveDecodeScheduleMs = now;
            if (!_autoDecodeTimer.IsEnabled) _autoDecodeTimer.Start();
        }

        // ==================================================================
        // R603 — the deep-record decode helpers.
        // ==================================================================

        /// <summary>R603: how many of the newest live samples a decode pass
        /// may read. This replaces the hard 250,000 constant with the user's
        /// own choice (the "decode span" menu). A FROZEN capture is never
        /// restricted here: its depth is already the depth he asked for.</summary>
        private long LiveDecodeSpanSamples()
        {
            return LogicLaws.LiveDecodeSpanForRate(RequestedLiveDecodeSpanSamples(), _liveRate);
        }

        private long RequestedLiveDecodeSpanSamples()
        {
            int index = DecodeSpanCombo != null ? DecodeSpanCombo.SelectedIndex : 2;
            switch (index)
            {
                case 0: return 250000L;
                case 1: return 1000000L;
                case 3: return 64000000L;
                case 4: return long.MaxValue;     // the whole held record
                default: return 8000000L;
            }
        }

        /// <summary>R603: the one dispatch point for "run this decoder over
        /// this capture", so the windowed path and the single-pass path can
        /// never drift apart.</summary>
        private static DecoderResult InvokeDecoder(IDecoder decoder, ParallelBusDecoder parallel,
            SpiDecoder liveSpi, LogicCapture capture, DecoderConfig config, bool[] availableLanes)
        {
            if (parallel != null) return parallel.Decode(capture, config, availableLanes);
            if (liveSpi != null) return liveSpi.DecodeWithLatestBitGuides(capture, config);
            return decoder.Decode(capture, config);
        }

        /// <summary>R603: one planner window as a capture of its own. The
        /// shared Core slicer keeps samples, seam-local gap lengths and both
        /// sample-axis origins aligned; this wrapper only supplies the
        /// already-paid-for reusable word buffer.</summary>
        private static LogicCapture SliceCapture(LogicCapture source, long start, long end,
            SliceBuffers buffers, int[] absoluteSeams)
        {
            if (source == null) return null;
            if (start < 0L) start = 0L;
            if (end > source.SampleCount) end = source.SampleCount;
            long length = end - start;
            if (length < 2L) return null;
            if (start == 0L && length == source.SampleCount) return source;
            uint[] words = buffers != null ? buffers.Take((int)length) : null;
            return LogicCaptureSlicer.Slice(source, start, end, absoluteSeams, words);
        }

        /// <summary>R603 — THE FIX. Decode a capture of any depth as the
        /// planner's sequence of bounded, overlapping, seam-honest windows.
        ///
        /// <para>A row survives only when the window that produced it OWNS
        /// the sample the row STARTS on. The owned ranges tile the record
        /// exactly, so the union is the same set a single infinite decode
        /// would have produced: no hole at a boundary, no row counted twice.
        /// The lead-out guard is what lets a frame that starts inside the
        /// owned range finish inside the same window; the lead-in guard lets
        /// the decoder re-synchronise before it reaches work it owns.</para>
        ///
        /// <para>The honesty point: a frame LONGER than the guard cannot be
        /// completed inside one window, so those are counted and named in a
        /// warning instead of quietly going missing.</para></summary>
        private DecoderResult DecodePlanned(IDecoder decoder, ParallelBusDecoder parallel,
            SpiDecoder liveSpi, LogicCapture capture, DecoderConfig config,
            bool[] availableLanes, DeepDecodePlan plan,
            out int windowsRun, out int guardLengthFrames,
            SliceBuffers buffers, int[] absoluteSeams)
        {
            windowsRun = 1;
            guardLengthFrames = 0;
            if (capture == null) return null;
            // One planned window can still own only a suffix of a large
            // capture. Run its exact slice/ownership path; only a missing
            // plan means a truly unplanned full-record decode.
            if (plan == null)
            {
                DecoderResult single = InvokeDecoder(decoder, parallel, liveSpi,
                    capture, config, availableLanes);
                DeclareBitCellCoverage(single, decoder);
                return single;
            }
            windowsRun = 0;
            double rate = capture.SampleRateHz > 0.0 ? capture.SampleRateHz : 1.0;
            var merged = new DecoderResult();
            // Clamp accumulated display rows on the WORKER, not after the
            // entire frozen sweep has grown without bound. Individual decode
            // windows still run in full so measured/count warnings remain
            // honest; only retained table/overlay evidence is bounded.
            const int mergedRowsCap = 16384;
            const int mergedGuidesCap = 32768;
            long omittedRows = 0, omittedAnnotations = 0, omittedBits = 0;
            long firstOmittedSample = long.MaxValue;
            // Counts summed across windows, keyed by the warning's invariant
            // text. A counted warning RESERVES its slot in Warnings the first
            // time it is seen and the running total is written back into that
            // slot at the end, so merging changes the numbers and nothing else:
            // the reader sees the same warnings in the same order a one-window
            // decode would give, which appending the totals would not preserve.
            var countedTotals = new Dictionary<string, CountedWarning>(StringComparer.Ordinal);
            var countedSlot = new Dictionary<string, int>(StringComparer.Ordinal);
            var countedOrder = new List<string>();
            var perWindowCounted = new Dictionary<string, bool>(StringComparer.Ordinal);
            // R713 (B/MIN-4): refusals by CountedWarning.Plus, which used to
            // be unobservable. Reported below rather than swallowed.
            int countedShapeRefusals = 0;
            // R626: negative findings ("could not measure X") and the evidence
            // that withdraws them. Evidence from ANY window retracts the
            // complaint from EVERY window, because the measurement describes
            // the capture, not the slice.
            var evidenceSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            var retractText = new Dictionary<string, string>(StringComparer.Ordinal);
            var retractSlot = new Dictionary<string, int>(StringComparer.Ordinal);
            var retractOrder = new List<string>();
            var perWindowRetractable = new Dictionary<string, bool>(StringComparer.Ordinal);
            // R627: measurements take their extreme, never their sum.
            var measuredTotals = new Dictionary<string, MeasuredWarning>(StringComparer.Ordinal);
            var measuredSlot = new Dictionary<string, int>(StringComparer.Ordinal);
            var measuredOrder = new List<string>();
            var perWindowMeasured = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int wi = 0; wi < plan.Count; wi++)
            {
                DecodeWindow win = plan.Windows[wi];
                // A window that owns nothing can only duplicate a neighbour's
                // rows; the planner never emits one, and this says so.
                if (win.OwnedLength <= 0L) continue;
                LogicCapture slice = SliceCapture(capture, win.Start, win.End, buffers, absoluteSeams);
                if (slice == null) continue;
                // R713 (v2 audit B/M-1): TELL THE DECODER WHICH SAMPLES THIS
                // WINDOW WILL KEEP.
                //
                // Rows, annotations and bit guides below are filtered by
                // win.Owns(startSample), so a transaction decoded twice --
                // once by each window sharing the guard overlap -- is shown
                // once. Counted warnings had no such filter: both windows
                // counted what they found in the overlap and the sum below
                // added them, so a capture with one 131,072-sample guard
                // reported two sampling-edge collisions where the wire had
                // one. Filtering here is impossible, because a count arrives
                // as a total with no sample attached. So the ownership range
                // travels the other way -- into the decoder, which anchors
                // each event and counts only the ones this window owns.
                //
                // The range is SLICE-LOCAL: the decoder's sample 0 is
                // win.Start. Owns() is [OwnedStart, OwnedEnd), the same
                // half-open interval used for rows, so the two agree by
                // construction and no event is owned twice or not at all.
                config.RestrictCountsTo(win.OwnedStart - win.Start, win.OwnedEnd - win.Start);
                DecoderResult part = InvokeDecoder(decoder, parallel, liveSpi, slice,
                    config, availableLanes);
                // Restore immediately: this config object belongs to the
                // caller and outlives the merge. A later unwindowed decode
                // that inherited a window's range would under-count silently.
                config.CountEverySample();
                windowsRun++;
                if (part == null) continue;
                if (part.Error != null)
                {
                    if (merged.Error == null) merged.Error = part.Error;
                    break; // all later windows have the same invalid config
                }
                // A dual-lane decoder can append lane A then lane B. Sort
                // each bounded window before the accumulating cap so the
                // retained prefix really is chronological across both lanes.
                DecoderDisplayOrder.SortChronologically(part);
                // R625: a warning that reports a COUNT is not idempotent under
                // string equality. Decoding one capture in several planner
                // windows made "SPI D1: 2 sampling edge(s) share a sample
                // interval with a data transition" arrive as 2, then 3, then 4
                // -- three different strings, so Contains folded none of them
                // and the owner saw the same sentence repeated with no way to
                // read a total. Counted warnings are summed by their invariant
                // text and rendered once, below; their per-window renderings
                // are skipped here so they cannot slip into the plain list.
                for (int i = 0; i < part.CountedWarnings.Count; i++)
                {
                    CountedWarning cw = part.CountedWarnings[i];
                    perWindowCounted[cw.Render()] = true;
                    CountedWarning running;
                    if (countedTotals.TryGetValue(cw.Identity, out running))
                    {
                        CountedWarning sum = running.Plus(cw);
                        // R713 (v2 audit B/MIN-4): Plus() refuses a shape it
                        // cannot add and returns the running total unchanged.
                        // Two warnings sharing an Identity have the same
                        // count arity by construction, so this is
                        // unreachable -- which is exactly why it must not
                        // stay silent if it ever happens: the merge would be
                        // dropping a window's counts and still printing a
                        // confident number.
                        if (sum.PlusRefused) countedShapeRefusals++;
                        countedTotals[cw.Identity] = sum;
                    }
                    else
                    {
                        countedTotals[cw.Identity] = cw;
                        countedOrder.Add(cw.Identity);
                        countedSlot[cw.Identity] = merged.Warnings.Count;
                        merged.Warnings.Add(cw.Render());
                    }
                }
                for (int i = 0; i < part.MeasuredWarnings.Count; i++)
                {
                    MeasuredWarning mw = part.MeasuredWarnings[i];
                    perWindowMeasured[mw.Render()] = true;
                    MeasuredWarning seen;
                    if (measuredTotals.TryGetValue(mw.Identity, out seen))
                    {
                        measuredTotals[mw.Identity] = seen.Combine(mw);
                    }
                    else
                    {
                        measuredTotals[mw.Identity] = mw;
                        measuredOrder.Add(mw.Identity);
                        measuredSlot[mw.Identity] = merged.Warnings.Count;
                        merged.Warnings.Add(mw.Render());
                    }
                }
                for (int i = 0; i < part.MeasurementEvidence.Count; i++)
                {
                    evidenceSeen[part.MeasurementEvidence[i]] = true;
                }
                for (int i = 0; i < part.RetractableWarnings.Count; i++)
                {
                    RetractableWarning rw = part.RetractableWarnings[i];
                    perWindowRetractable[rw.Text] = true;
                    if (retractText.ContainsKey(rw.EvidenceKey)) continue;
                    retractText[rw.EvidenceKey] = rw.Text;
                    retractOrder.Add(rw.EvidenceKey);
                    retractSlot[rw.EvidenceKey] = merged.Warnings.Count;
                    merged.Warnings.Add(rw.Text);
                }
                for (int i = 0; i < part.Warnings.Count; i++)
                {
                    if (perWindowCounted.ContainsKey(part.Warnings[i])) continue;
                    if (perWindowRetractable.ContainsKey(part.Warnings[i])) continue;
                    if (perWindowMeasured.ContainsKey(part.Warnings[i])) continue;
                    if (!merged.Warnings.Contains(part.Warnings[i]))
                        merged.Warnings.Add(part.Warnings[i]);
                }
                double shift = win.Start / rate;
                for (int i = 0; i < part.Rows.Count; i++)
                {
                    DecoderRow row = part.Rows[i];
                    long startSample = win.Start + (long)Math.Floor(row.StartSeconds * rate + 0.5);
                    if (!win.Owns(startSample)) continue;
                    long endSample = win.Start + (long)Math.Floor(row.EndSeconds * rate + 0.5);
                    if (plan.Guard > 0L && endSample - startSample >= plan.Guard) guardLengthFrames++;
                    if (merged.Rows.Count >= mergedRowsCap)
                    { omittedRows++; firstOmittedSample = Math.Min(firstOmittedSample, startSample); continue; }
                    merged.Rows.Add(new DecoderRow(row.StartSeconds + shift,
                        row.EndSeconds + shift, row.Kind, row.Text, row.Lane, row.Stream,
                        row.TransactionStartSeconds.HasValue
                            ? (double?)(row.TransactionStartSeconds.Value + shift) : null)
                        { OwnedLaneMask = row.OwnedLaneMask, Diagnostic = row.Diagnostic });
                }
                for (int i = 0; i < part.Annotations.Count; i++)
                {
                    DecoderAnnotation a = part.Annotations[i];
                    long startSample = win.Start + (long)Math.Floor(a.StartSeconds * rate + 0.5);
                    if (!win.Owns(startSample)) continue;
                    if (startSample >= firstOmittedSample || merged.Annotations.Count >= mergedGuidesCap)
                    { omittedAnnotations++; continue; }
                    merged.Annotations.Add(new DecoderAnnotation(a.StartSeconds + shift,
                        a.EndSeconds + shift, a.Lane, a.Label, a.Track));
                }
                for (int i = 0; i < part.BitAnnotations.Count; i++)
                {
                    DecoderAnnotation a = part.BitAnnotations[i];
                    long startSample = win.Start + (long)Math.Floor(a.StartSeconds * rate + 0.5);
                    if (!win.Owns(startSample)) continue;
                    if (startSample >= firstOmittedSample || merged.BitAnnotations.Count >= mergedGuidesCap)
                    { omittedBits++; continue; }
                    merged.BitAnnotations.Add(new DecoderAnnotation(a.StartSeconds + shift,
                        a.EndSeconds + shift, a.Lane, a.Label, a.Track));
                }
            }
            // One sentence per condition, carrying the TOTAL across every
            // window that reported it -- the number the owner can act on.
            for (int i = 0; i < countedOrder.Count; i++)
            {
                CountedWarning total = countedTotals[countedOrder[i]];
                merged.CountedWarnings.Add(total);
                merged.Warnings[countedSlot[countedOrder[i]]] = total.Render();
            }
            // R713 (B/MIN-4): if the impossible happened, the totals above
            // are under-counted and the reader is entitled to know which way
            // the error runs.
            if (countedShapeRefusals > 0)
            {
                merged.Warnings.Add("Decode merge: " + countedShapeRefusals.ToString(
                        CultureInfo.InvariantCulture)
                    + " counted warning(s) could not be added across windows because two "
                    + "windows reported the same condition with a different number of "
                    + "figures. The totals above are therefore LOW -- they omit those "
                    + "windows' counts. This indicates a decoder bug, not a property of "
                    + "the capture; please report it with the capture settings.");
            }
            for (int i = 0; i < measuredOrder.Count; i++)
            {
                MeasuredWarning extreme = measuredTotals[measuredOrder[i]];
                merged.MeasuredWarnings.Add(extreme);
                merged.Warnings[measuredSlot[measuredOrder[i]]] = extreme.Render();
            }
            // Withdraw every negative finding some other window disproved.
            // Walked backwards so removing one slot cannot invalidate another;
            // this runs AFTER the counted write-backs for the same reason.
            for (int i = retractOrder.Count - 1; i >= 0; i--)
            {
                string key = retractOrder[i];
                if (evidenceSeen.ContainsKey(key))
                {
                    merged.Warnings.RemoveAt(retractSlot[key]);
                }
                else
                {
                    merged.RetractableWarnings.Add(new RetractableWarning(key, retractText[key]));
                }
            }
            if (guardLengthFrames > 0)
            {
                merged.Warnings.Add("R603: "
                    + guardLengthFrames.ToString("N0", CultureInfo.InvariantCulture)
                    + " frame(s) are as long as the decode guard ("
                    + plan.Guard.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples). A frame longer than the guard cannot be completed "
                    + "inside one window — raise the guard or lower the sample rate.");
            }
            if (omittedRows + omittedAnnotations + omittedBits > 0)
                merged.Warnings.Add("Decode sweep retained only the earliest "
                    + mergedRowsCap.ToString(CultureInfo.InvariantCulture) + " rows and "
                    + mergedGuidesCap.ToString(CultureInfo.InvariantCulture)
                    + " annotations of each type. Omitted "
                    + omittedRows.ToString("N0", CultureInfo.InvariantCulture) + " row(s), "
                    + omittedAnnotations.ToString("N0", CultureInfo.InvariantCulture) + " word guide(s), "
                    + omittedBits.ToString("N0", CultureInfo.InvariantCulture)
                    + " bit guide(s) across windows. They are NOT in table/export; choose a smaller interval.");
            DeclareBitCellCoverage(merged, decoder);
            return merged;
        }

        /// <summary>R655 (R-06): say where this decoder's bit cells come
        /// from — measured from an observed clock, derived from a
        /// configured rate, or absent for a stated reason.
        ///
        /// <para>It lives here, on the result DecodePlanned hands back,
        /// rather than in each decoder, because six of eighteen decoders
        /// had already been forgotten once and a per-decoder call is a
        /// per-decoder chance to forget again. It is deliberately NOT
        /// inside InvokeDecoder: that method is the per-WINDOW dispatch,
        /// and a sentence added per window would be added N times for an
        /// N-window plan.</para>
        ///
        /// <para>R627-safe by construction: the sentence renders no
        /// runtime value, so merging windows cannot distort it and
        /// ordinary de-duplication folds the copies.</para></summary>
        private static void DeclareBitCellCoverage(DecoderResult result, IDecoder decoder)
        {
            if (result == null || decoder == null) return;
            BitGuideCoverage.Declare(result, decoder.Name);
        }

        /// <summary>R603: the decode-coverage line. The table must never say
        /// "rows" when it means "rows from the last quarter second".</summary>
        // ---- R682e (B06): the incremental session, in the product -------
        // R681 built IncrementalDecodeSession -- a cursor advanced by what
        // was CONSUMED rather than what was produced, a snapshot a reader
        // takes no lock to read, and coverage defined as DecodedThrough
        // minus the gaps -- and closed nothing, because the window still
        // threw away everything it knew the moment the next pass started.
        //
        // The coverage line used to describe the LAST decode. Across a
        // deep capture decoded in spans, that answers a question nobody
        // asked: the user wants to know how much of the RECORD has been
        // read, and the only object that can answer it is one that
        // survives the pass.
        private readonly IncrementalDecodeSession _decodeSession =
            new IncrementalDecodeSession();
        private uint[] _decodeSessionWords;

        /// <summary>
        /// R682e (B06): fold the pass that just finished into the session.
        ///
        /// <para>The cursor is advanced by the span the plan actually
        /// covered, and the part of the record the plan did NOT reach is
        /// recorded as a gap rather than left to look like coverage. That
        /// distinction is the row's whole point: a decoder that reports
        /// what it emitted cannot tell "nothing happened here" apart from
        /// "I never looked here".</para>
        /// </summary>
        private void NoteDecodePassR682e(LogicCapture capture, DeepDecodePlan plan)
        {
            try
            {
                if (capture == null || capture.SampleCount <= 0) return;
                long total = capture.SampleCount;
                if (!object.ReferenceEquals(capture.Words, _decodeSessionWords))
                {
                    // A different record: a session that carried the old
                    // one's cursor forward would report coverage of a
                    // stream that no longer exists.
                    _decodeSession.Reset();
                    _decodeSessionWords = capture.Words;
                }
                _decodeSession.NoteStreamSamples(total);
                long covered = plan == null ? 0 : plan.CoveredEndSample;
                if (covered > total) covered = total;
                _decodeSession.Extend(delegate(long resumeAt)
                {
                    if (covered <= resumeAt) return null;   // nothing new to fold
                    return new DecodeStep
                    {
                        ConsumedThrough = covered,
                        Frames = null,
                        // Only the unexamined PREFIX of a newest-window
                        // plan is a gap. An unexamined tail stays pending,
                        // so a later sweep can actually cover it.
                        GapStart = resumeAt,
                        GapEnd = plan != null && plan.CoveredStartSample > resumeAt
                            ? plan.CoveredStartSample : resumeAt
                    };
                });
            }
            catch (Exception)
            {
                // Bookkeeping may not break a decode that already
                // succeeded.
            }
        }

        private void UpdateDecodeCoverageText()
        {
            if (DecodeCoverageText == null) return;
            DeepDecodePlan plan = _lastDecodePlan;
            if (plan == null || plan.Count == 0)
            {
                DecodeCoverageText.Text = "no decode yet";
                return;
            }
            string text = plan.Describe();
            // The immutable snapshot covers this frozen record, or the current
            // Live window (not the entire lifetime of a rolling capture).
            DecodeSnapshot snap = _decodeSession.Snapshot;
            if (snap != null && snap.StreamSamples > 0)
            {
                text += (_liveRunning ? " \u00b7 live snapshot " : " \u00b7 stream ")
                    + (snap.Coverage * 100.0).ToString("0.#", CultureInfo.InvariantCulture)
                    + "% decoded";
                if (!snap.Complete)
                {
                    long pending = snap.StreamSamples - snap.DecodedThrough;
                    text += " (" + pending.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples pending, " + snap.GapSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples skipped before the decoded window)";
                }
            }
            if (_lastDecodeWindowsRun > 0)
            {
                text += " \u00b7 " + _lastDecodeWindowsRun.ToString("N0", CultureInfo.InvariantCulture)
                    + " run";
            }
            if (_lastDecodeGuardFrames > 0)
            {
                text += " \u00b7 (!) " + _lastDecodeGuardFrames.ToString("N0", CultureInfo.InvariantCulture)
                    + " frame(s) as long as the guard";
            }
            if (_liveRunning && _liveRecord != null)
            {
                long held;
                long dropped;
                // R712 (v2 audit C/C1): read the OTHER bound in the same
                // lock as the counts, so the sentence below describes one
                // consistent instant of the record rather than two.
                int newestRun;
                lock (_liveGate)
                {
                    held = _liveRecord.Count;
                    dropped = _liveRecord.DroppedSamples;
                    newestRun = _liveRecord.NewestUnbrokenRunSamples;
                }
                // R712 (v2 audit C/C1): the decode window is min(span, run),
                // and until now only the span was ever on screen. Every live
                // window method clamps to the newest unbroken hardware burst
                // (R179) so that no decoder splices two DMA bursts separated
                // by readout dead time -- the right slice, but an invisible
                // one. The result was a span control that looks broken: the
                // user picks 8,000,000, the window stays at 240,000, and the
                // row answers "widen the decode span". Name the binding
                // constraint instead, and only advise widening when widening
                // is what would actually help.
                long selectedSpan = RequestedLiveDecodeSpanSamples();
                long askedSpan = LiveDecodeSpanSamples();
                if (selectedSpan > askedSpan)
                    text += " · high-rate Live: newest 5 ms (" + askedSpan.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples) per pass; Stop decodes the frozen capture (up to the selected depth, max 50 M; high RAM cost)";
                if (askedSpan > int.MaxValue) askedSpan = int.MaxValue;
                long window = LiveRecord.WindowCap((int)askedSpan, newestRun);
                if (window > held) window = held;
                bool runBinds = newestRun > 0 && (long)newestRun < askedSpan && held > (long)newestRun;
                if (runBinds)
                {
                    text += " \u00b7 (!) window is min(span, run) = "
                        + window.ToString("N0", CultureInfo.InvariantCulture)
                        + ": the newest unbroken run is "
                        + newestRun.ToString("N0", CultureInfo.InvariantCulture)
                        + " of the "
                        + askedSpan.ToString("N0", CultureInfo.InvariantCulture)
                        + " asked for \u2014 a seam ends it, and no decoder may read"
                        + " across one, so a wider span cannot reach past it";
                }
                if (held > plan.TotalSamples && !runBinds && selectedSpan <= askedSpan)
                {
                    text += " \u00b7 live record holds "
                        + held.ToString("N0", CultureInfo.InvariantCulture)
                        + " — widen the decode span to reach the rest";
                }
                if (dropped > 0L)
                {
                    text += " \u00b7 " + dropped.ToString("N0", CultureInfo.InvariantCulture)
                        + " oldest samples already rotated out";
                }
                // R610: the OTHER kind of loss, named as the different thing
                // it is. Rotation means the window scrolled; a push gap means
                // the link could not keep up and the stream has a hole in it.
                // F-40: name the counters for what they count. The board's
                // own dropped-sample total (both legs) is ONE figure; the
                // push leg's event tally is a subset detail, never a second
                // loss. The old text printed the same total twice under two
                // names ("link overrun" / "poll overrun").
                long pushGapSamples = System.Threading.Interlocked.Read(ref _livePushGapSamples);
                long pushGapEvents = System.Threading.Interlocked.Read(ref _livePushGapEvents);
                long boardDropped = System.Threading.Interlocked.Read(ref _liveStreamOverruns);
                if (boardDropped > 0L || pushGapEvents > 0L)
                {
                    text += " \u00b7 (!) " + boardDropped.ToString("N0", CultureInfo.InvariantCulture)
                        + " sample(s) lost per the board's own dropped-sample counter"
                        + (pushGapEvents > 0L
                            ? " (push leg saw " + pushGapEvents.ToString("N0", CultureInfo.InvariantCulture)
                                + " gap event(s), " + pushGapSamples.ToString("N0", CultureInfo.InvariantCulture) + " sample(s))"
                            : string.Empty)
                        + " \u2014 seams marked, no decoder reads across them;"
                        + " lower the sample rate or fewer lanes to stop the link losing data";
                }
            }
            // R609: the cost, in the open. A decode span is a promise to
            // do work twice a second; the user is entitled to see what he
            // promised. When the duty gate is holding the rate down, say
            // so AND say which control fixes it -- a number with no remedy
            // next to it just makes people distrust the window.
            // R621 (§25.4 item 4): how old the table actually is. Shown
            // only past 1.5 s -- three normal cadences -- so the ordinary
            // 2 Hz rhythm stays quiet and the number means something when
            // it does appear.
            if (_liveRunning && _lastDecodeCompletedMs > 0L && _liveClock.IsRunning)
            {
                long ageMs = _liveClock.ElapsedMilliseconds - _lastDecodeCompletedMs;
                if (ageMs >= 1500L)
                {
                    text += " \u00b7 (!) table is "
                        + (ageMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)
                        + " s old";
                    if (_liveDecodePending) text += ", refresh pending";
                }
            }
            if (_liveRunning && _lastDecodeMs > 0L)
            {
                // R714 (v2 audit C/M3): NAME WHAT THIS NUMBER MEASURES.
                //
                // _lastDecodeMs is written in ApplyDecodeResult, as
                // `now - applyStartMs` -- the time this method spends
                // building rows, bands and annotations on the UI thread.
                // The decode itself ran on a worker before any of that. The
                // label said "ms/pass", the reader read "the decoder takes
                // this long", and the two are different numbers: a decode
                // can be fast and its assembly slow, which is precisely the
                // case the duty gate exists to bound. R609's gate measures
                // the right thing -- UI-thread occupancy -- and only the
                // label was wrong.
                text += " \u00b7 " + _lastDecodeMs.ToString("N0", CultureInfo.InvariantCulture)
                    + " ms/pass building the view (UI thread; the decode itself"
                    + " runs off it and is not in this number)";
                if (_liveDecodeThrottled)
                {
                    text += " \u2014 (!) costs more than its own schedule, so live decode is"
                        + " held to 1/" + LiveDecodeDutyDivisor.ToString(CultureInfo.InvariantCulture)
                        + " of the time to keep the window responsive."
                        // R714 (C/M3): the old remedy here was "narrow the
                        // decode span", which is inert for C/C1's reason --
                        // and worse, it points at the wrong cost. What this
                        // number measures is view assembly, so the lever is
                        // the number of ROWS and BANDS being built.
                        + " What costs the time is the size of the VIEW, not the"
                        + " span: fewer decoder instances, or fewer lanes on the"
                        + " Lanes page, cut it directly";
                }
            }
            DecodeCoverageText.Text = text;
            UpdateWireBudgetText();   // R604: what that decode costs on the wire
        }

        /// <summary>R603: the decode-span menu. Re-decode at once so the
        /// choice is never a setting that does nothing until the next edit.</summary>
        private void OnDecodeSpanChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            ScheduleAutoDecode();
        }

        /// <summary>R604: the decode-source menu (his idea — «این دیکد رو
        /// روی خود برد انجام بدیم … فرکانس کلاک رو که می‌دونیم، پس فقط
        /// دیتا رو بفرستیم و کلاک رو خودمون بسازیم»).
        ///
        /// <para>The three entries are three different bargains, and the app
        /// must never pretend they are the same one:</para>
        /// <list type="bullet">
        /// <item>HOST — the board streams lanes, this PC decodes. Every edge
        /// on screen was measured. The link is the ceiling.</item>
        /// <item>BOARD and REBUILT CLOCK — requested modes only. The
        /// transport offers board decode commands, but this window does not
        /// call them; it streams raw lanes and decodes on the host. Both
        /// requests therefore fall back visibly, even with current firmware.</item>
        /// </list></summary>
        private void OnDecodeSourceChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox combo = sender as ComboBox;
            if (combo == null) combo = DecodeSourceCombo;
            _decodeSourceRequested = combo == null ? 0 : Math.Max(0, combo.SelectedIndex);
            RefreshDecodeDecision();
            if (!IsLoaded) return;
            UpdateWireBudgetText();
            UpdateDecodeViewText();
            ScheduleAutoDecode();
        }

        /// <summary>R655 (B-5/B15): decide what will ACTUALLY happen, and
        /// label the rows with that.
        ///
        /// <para>The old body of OnDecodeSourceChanged assigned
        /// <c>DecodeSourceLabel(_decodeSourceRequested)</c> to
        /// <c>_decodeSourceActual</c>, which made the provenance column a
        /// restatement of the combo. Capability checks alone are insufficient:
        /// this window has no executed board-decode path. The arbiter applies
        /// hardware refusals and then the host-execution fallback, so neither
        /// rows nor view claims can call a host result "board".</para></summary>
        private void RefreshDecodeDecision()
        {
            string provenance;
            int caps = EffectiveDecodeCaps(out provenance);
            bool assumed = _boardDecodeCaps == null
                || !object.ReferenceEquals(_decodeCapsFor, _displayedBoard);
            double rawSeconds = RawSecondsHeld();
            _decodeDecision = DecodeSourceArbiter.Decide(
                (DecodeSource)_decodeSourceRequested, SelectedDecoderName(),
                caps, assumed, HwProtocols.CapsVersion, rawSeconds);
            // No ConfigureDecode/ReadDecodeFrames call exists in this window:
            // RunDecodersCore always passes raw lanes to host DecodePlanned.
            // Capability/admission alone cannot change the source of a row.
            _decodeDecision = DecodeSourceArbiter.ExecutedOnHost(_decodeDecision, rawSeconds);
            _decodeSourceActual = _decodeDecision.Label;
            UpdateDecodeRouteCard();
        }

        /// <summary>Show executed decode and measured path separately. The
        /// new firmware chooses RLE or packed per block on push AND poll;
        /// older poll firmware may use RLE only. The poll badge reports
        /// packed only after a real packed reply arrived. A packed width
        /// remains a payload estimate, not measured link throughput.</summary>
        private void UpdateDecodeRouteCard()
        {
            if (DecodeExecutionText == null || DecodeRouteNote == null || _decodeDecision == null)
                return;
            DecodeExecutionText.Text = _liveRunning
                ? (_liveWirePath == 0
                    ? "ACTUAL: HOST · arming raw capture · PC decode"
                    : "ACTUAL: HOST · raw lanes streamed · PC decode")
                : "ACTUAL: HOST · stored/raw capture · PC decode";
            // This is a protocol-neutral request, never a routing switch.
            // The frozen SPI-only popup was removed; no phantom BOARD rows.
            string route = _decodeSourceRequested == (int)DecodeSource.Board
                ? "BOARD is unavailable for all decoders; the current chart and rows stay HOST."
                : _decodeSourceRequested == (int)DecodeSource.BoardRebuiltClock
                    ? "Rebuilt clock is not implemented; main chart stays HOST."
                    : "Raw lanes → PC decoder. No board decode in this chart.";
            DecodeRouteNote.Text = route;
            // Keep the full refusal and observed wire path on demand, not
            // permanently wrapped into the narrow dock. No diagnostics lost.
            string detail = _decodeDecision.FellBack
                ? "Request fell back: " + _decodeDecision.Reason : "HOST active.";
            int lanes = DigitalWireBudget.LaneBits(ActiveLaneMask16());
            if (_liveWirePath == 1)
                detail += " Last raw Live push: " + lanes + " lane(s); encoding chosen per block (RLE/packed where supported).";
            else if (_liveWirePath == 2)
                detail += " Last raw Live poll: " + lanes + " lane(s); packed reply "
                    + (_livePackedPollObserved ? "observed." : "not observed (firmware dependent). ");
            else if (_liveWirePath == 3)
                detail += " Last raw run: finite bursts with gaps between bursts.";
            DecodeRouteNote.ToolTip = detail;
        }

        /// <summary>R655 (B-5/B15): how much raw lane data this side still
        /// holds, for the raw window's own sentence. Under a board source
        /// nothing new can land there, so the only honest thing to print
        /// is the length of what is left.</summary>
        private double RawSecondsHeld()
        {
            double rate = EffectiveFilterRateHz();
            if (double.IsNaN(rate) || rate <= 0) return 0.0;
            long held = 0;
            if (_liveRecord != null)
            {
                lock (_liveGate) { held = _liveRecord.Count; }
            }
            else if (_capture != null)
            {
                held = _capture.SampleCount;
            }
            return held / rate;
        }

        /// <summary>R655 (R-04/B-6): change the view. The whole point of
        /// the row is in the two lines that are NOT here — nothing stops
        /// the capture, nothing re-arms the board, nothing rebuilds the
        /// record. DecodeViewSwitch.Switch states that as a law with a
        /// returned flag so it can be tested instead of assumed.</summary>
        private void OnDecodeViewChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox combo = sender as ComboBox;
            if (combo == null) combo = DecodeViewCombo;
            int index = combo == null ? 1 : Math.Max(0, Math.Min(2, combo.SelectedIndex));
            DecodeViewState from = CurrentViewState();
            bool restartRequired;
            string note;
            DecodeViewState to = DecodeViewSwitch.Switch(from, (DecodeView)index,
                out restartRequired, out note);
            _decodeView = to.View;
            if (!IsLoaded) return;
            // The switch is a SURFACE change and nothing else. The tab
            // moves, the provenance sentence is rebuilt, and no line
            // below touches _liveRunning, the board, the record or the
            // decode schedule -- which is the whole of R-04's "انتقال
            // بدون restart".
            if (DecodeResultsTabs != null)
            {
                // 0 Decode rows, 1 Measurements, 2 Lanes, 3 Lane stats.
                DecodeResultsTabs.SelectedIndex = _decodeView == DecodeView.Raw
                    ? 2 : (_decodeView == DecodeView.Timing ? 3 : 0);
            }
            if (note.Length != 0) Log.Info("LA " + note);
            UpdateDecodeViewText();
        }

        /// <summary>R655: the view session, as Core sees it. SessionId and
        /// Running are carried so a switch can be PROVED not to have
        /// touched them.</summary>
        private DecodeViewState CurrentViewState()
        {
            DecodeViewState st = new DecodeViewState();
            st.View = _decodeView;
            // The capture SESSION's identity: a live run is identified by
            // how much it has pushed (monotonic within a run and reset by
            // a new one), a loaded capture by its sample count. Either
            // way a view switch must leave it alone, which is the law
            // being checked.
            st.SessionId = _liveRunning
                ? System.Threading.Interlocked.Read(ref _livePushedSamples)
                : (_capture == null ? 0L : _capture.SampleCount);
            st.Running = _liveRunning;
            st.Source = _decodeDecision == null
                ? DecodeSource.Host : _decodeDecision.Actual;
            return st;
        }

        /// <summary>R655 (B-5/B15/R-04/B-6): the provenance sentence, on
        /// whichever view is up. Before this round the only surface that
        /// carried the source was one column of the decoded table, and
        /// the word in it came from the combo rather than from what
        /// happened.</summary>
        private void UpdateDecodeViewText()
        {
            if (DecodeViewText == null) return;
            if (_decodeDecision == null) RefreshDecodeDecision();
            ViewClaims claims = DecodeViewSwitch.ClaimsFor(_decodeView, _decodeDecision);
            string text = "view: " + ViewWord(_decodeView) + " \u00b7 " + claims.SourceLabel;
            if (_decodeDecision != null && _decodeDecision.FellBack)
            {
                text += " \u00b7 asked for "
                    + DecodeSourceArbiter.LabelOf(_decodeDecision.Requested)
                    + ", fell back \u2014 " + _decodeDecision.Reason;
            }
            else if (_decodeDecision != null && _decodeDecision.Reason.Length != 0)
            {
                text += " \u00b7 " + _decodeDecision.Reason;
            }
            if (claims.ContainsDrawnLane) text += " \u00b7 contains a RECONSTRUCTED lane";
            if (claims.Note.Length != 0) text += " \u00b7 " + claims.Note;
            if (_decodeView == DecodeView.Timing)
            {
                // R655 (B-6): the Timing view says what its intervals ARE
                // evidence of. The lane-statistics table has measured
                // edge-to-edge widths since stage 7, and has never once
                // said whether the edges in front of it were received.
                //
                // R747 (LA logic audit L2): this bar sits over a table of
                // EVERY lane, and it used to pass a constant `false` --
                // so under a rebuilt clock it answered "no lane here is
                // drawn" while the raw bar beside it said "contains a
                // RECONSTRUCTED lane". EvidenceForView asks the question
                // the surface actually poses.
                TimingEvidence ev = DecodeViewSwitch.EvidenceForView(_decodeView, _decodeDecision);
                text += " \u00b7 intervals: " + DecodeViewSwitch.Describe(ev);
            }
            DecodeViewText.Text = text;
        }

        private static string ViewWord(DecodeView view)
        {
            if (view == DecodeView.Raw) return "raw lanes";
            if (view == DecodeView.Timing) return "timing";
            return "decoded rows";
        }

        /// <summary>R604: the honest bandwidth line (his «۲۰ مگاسمپل …
        /// الکیه»). The Max-Perf sheet advertises experimental 48 MS/s; sixteen raw
        /// lane-words at that rate are ~96 MB/s against a link that carries
        /// about 10. This does the arithmetic for the lanes he actually
        /// enabled, names the encoding that wins, and says whether it fits —
        /// in the same sentence as the number, never in a manual.</summary>
        /// <summary>R631: ask the board what it can decode, once per board,
        /// off the UI thread.
        ///
        /// <para>The command plane is a strict FIFO (R153) and R282
        /// established that a second thread may command the board, so this
        /// is safe — but it is still a round trip over a serial link, and
        /// the UI thread may not wait for it. The answer lands through the
        /// dispatcher and is DISCARDED if the window has moved to another
        /// board meanwhile, because an answer about a board that is no
        /// longer shown is worse than no answer at all.</para>
        ///
        /// <para>It asks only while the wire is quiet. A capture in flight
        /// keeps whatever is already known: the question is about what the
        /// board COULD do, and that does not change mid-capture.</para></summary>
        private void EnsureBoardDecodeCaps()
        {
            Enf.OcsFFT.Transport.EnfDevice board = _displayedBoard;
            if (board == null)
            {
                // No board, no claim. The cached answer belonged to a board
                // that is gone and may not outlive it.
                _boardDecodeCaps = null;
                _decodeCapsFor = null;
                return;
            }
            if (_decodeCapsQuerying) return;
            if (object.ReferenceEquals(board, _decodeCapsFor)) return;
            if (_boardCaptureBusy || _liveRunning) return;
            _decodeCapsQuerying = true;
            System.Threading.Tasks.Task.Run(new Action(delegate
            {
                Enf.OcsFFT.Transport.EnfDecodeCaps answer = null;
                try
                {
                    answer = board.QueryDecodeCaps();
                }
                catch (Exception)
                {
                    // QueryDecodeCaps already turns a refusal into a caps
                    // object that says why. A throw here is the link
                    // itself failing, and the window simply keeps saying
                    // it has not been told.
                    answer = null;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _decodeCapsQuerying = false;
                    if (!object.ReferenceEquals(board, _displayedBoard))
                    {
                        return;
                    }
                    _boardDecodeCaps = answer;
                    // Asked and answered — even when the answer was a
                    // thrown link. One question per board: a window that
                    // re-asks a dead port on every repaint is a window
                    // that hangs on a dead port. A reconnect builds a new
                    // device object, and that is a new board to ask.
                    _decodeCapsFor = board;
                    UpdateWireBudgetText();
                }));
            }));
        }

        /// <summary>R631: the capability word the offload sentence is
        /// entitled to use, and where it came from. The constant is still
        /// here, but it is no longer allowed to MASQUERADE as the board's
        /// answer: when nothing has answered, the sentence says so.</summary>
        private int EffectiveDecodeCaps(out string provenance)
        {
            if (_boardDecodeCaps != null
                && object.ReferenceEquals(_decodeCapsFor, _displayedBoard))
            {
                if (_boardDecodeCaps.Fallback.Length != 0)
                {
                    provenance = " \u00b7 " + _boardDecodeCaps.Fallback;
                    return 0;
                }
                provenance = " \u00b7 the board answered: "
                    + _boardDecodeCaps.Describe();
                return _boardDecodeCaps.ProtocolMask;
            }
            if (_displayedBoard == null)
            {
                provenance = " \u00b7 no board connected, so this is what a "
                    + "current flash would do, not what yours will";
                return HwProtocols.CurrentCaps;
            }
            provenance = " \u00b7 the board has not answered yet; this is "
                + "what a current flash would do, not what yours will";
            return HwProtocols.CurrentCaps;
        }

        private void UpdateWireBudgetText()
        {
            if (WireBudgetText == null) return;
            EnsureBoardDecodeCaps();
            ushort mask = ActiveLaneMask16();
            if (mask == 0)
            {
                WireBudgetText.Text = "wire: no lane enabled";
                return;
            }
            double rate = EffectiveFilterRateHz();
            RefreshDecodeDecision();
            // Packed is a payload MODEL for the currently selected lanes,
            // never a measured receive rate. Poll may also choose packed on
            // new firmware, but only a parsed reply proves it happened.
            string text = "wire (theoretical packed payload): "
                + DigitalWireBudget.Describe(rate, mask);
            if (_liveWirePath == 2)
            {
                text += _livePackedPollObserved
                    ? " · packed poll reply actually observed; per-block RLE/packed"
                    : " · packed poll not observed (older firmware may only send RLE)";
                text += " · serial command poll is a catch-up route, NOT a real-time "
                    + "throughput promise: a dense reply may cover only 236 samples; "
                    + "reported gaps are retained";
            }
            else if (_liveWirePath == 3)
                text += " · current legacy burst uses neither continuous push nor packed payload";
            if (_decodeDecision.FellBack)
            {
                text += " \u00b7 requested "
                    + DecodeSourceArbiter.LabelOf(_decodeDecision.Requested)
                    + " unavailable: " + _decodeDecision.Reason;
            }
            // R605 - and what the BOARD would have to do to serve it. A
            // configuration the core cannot run at this rate is refused
            // here, with the rate that would work, instead of being
            // discovered later as a stream with holes in it.
            text += DescribeDecodeOffload(rate);
            WireBudgetText.Text = text;
        }

        /// <summary>R605: the offload sentence (his order - «سایر دیکدرها
        /// رو هم بیار توی کار»).
        ///
        /// <para>Ten of the app's sixteen decoders have an engine on the
        /// board; four more ride one of those engines with the layer
        /// assembled here; CAN and CAN-FD stay on this side and say so.
        /// This names which of the three applies to the decoder he has
        /// selected, and - when the board would run it - whether the core
        /// can keep up at the capture rate he has chosen.</para></summary>
        private string DescribeDecodeOffload(double rateHz)
        {
            if (_decodeSourceRequested == 0) return string.Empty;
            string name = SelectedDecoderName();
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string provenance;
            int caps = EffectiveDecodeCaps(out provenance);
            string plan = DecoderFleet.PlanFor(name, caps);
            // This is a capability estimate, NOT an executed board decode.
            // The only executed path below the UI remains host DecodePlanned.
            if (_decodeDecision == null) RefreshDecodeDecision();
            string line = " \u00b7 hypothetical board support for " + name
                + ": " + plan + provenance;
            if (_decodeDecision != null && _decodeDecision.FellBack)
            {
                line += " \u2014 rows are labelled '" + _decodeDecision.Label
                    + "', not '" + DecodeSourceArbiter.LabelOf(_decodeDecision.Requested)
                    + "'";
            }
            HwDecoderEntry entry = DecoderFleet.Find(name);
            if (entry == null || entry.Tier == HwDecodeTier.HostOnly)
            {
                return line;
            }
            var config = new HwDecodeConfig
            {
                Protocol = entry.Primitive,
                ClockLane = 0,
                DataLane = 1,
                MisoLane = -1,
                CsLane = -1,
                Lanes = 1,
                BaseLane = 0,
                Bits = 8,
                SamplesPerBit = 10
            };
            // R682e (B-2): the admission runs through the SCHEDULER now,
            // not through a list assembled on the spot. The decision is
            // the same one -- LogicDecodeScheduler.TryAdmit calls
            // DecodeBudget, it does not re-derive it -- but the slot
            // accounting is real: the board has MaxSlots engines, and a
            // sentence that only ever asks "would ONE of these fit" can
            // promise a decoder the board has no slot left to run.
            var estimate = new LogicDecodeScheduler();
            int slot;
            string refusal;
            if (estimate.TryAdmit(config, rateHz, 1.0, out slot, out refusal))
            {
                return line + " — standalone estimate: " + DecodeBudget.Describe(new[] { config }, rateHz, 1.0)
                    + DescribeDecodeSlotsR682e();
            }
            // Keep the actual scheduler and its active slots untouched.
            // Diagnose the actual candidate instead of an empty budget.
            double max = DecodeBudget.MaxRate(new[] { config }, 1.0);
            return line + " \u2014 " + (refusal ?? "the core cannot run it at this rate")
                + (max > 0.0 && !double.IsInfinity(max)
                    ? "; " + (max / 1e6).ToString("0.##", CultureInfo.InvariantCulture)
                      + " MS/s would work"
                    : string.Empty)
                + DescribeDecodeSlotsR682e();
        }

        // ---- R682e (B-2): the FIFO, the slots and the budget, in the app -
        // R681 built LogicEdgeFifo, LogicDecodeSlot and LogicDecodeScheduler,
        // proved that the scheduler CALLS the firmware budget rather than
        // copying it, and closed nothing, because the product still made
        // its own admission decision out of a throwaway list. All three
        // nouns the row names now live here.
        private readonly LogicDecodeScheduler _decodeScheduler =
            new LogicDecodeScheduler();

        /// <summary>
        /// R682e (B-2): what the scheduler is holding, and what the edge
        /// FIFO has had to throw away. The drop count is the point: a FIFO
        /// that silently overruns turns a decode gap into a mystery, and
        /// the row asks for the number to be visible rather than inferred
        /// from rows that are missing.
        /// </summary>
        private string DescribeDecodeSlotsR682e()
        {
            LogicEdgeFifo fifo = _decodeScheduler.Fifo;
            // No board slot is installed by this host: the executed decode
            // path is host-side, and the admission question above is a
            // budget estimate (TryAdmit ran on a throwaway scheduler).
            // Reporting "slots 0/4" read like a live board occupancy and
            // the question is never asked against this scheduler for real,
            // so say that plainly instead.
            string text = " \u00b7 no board decode slot installed (budget estimate only)";
            long recordDrops = fifo.DroppedEdges >= _recordDropsBaseR2_8
                ? fifo.DroppedEdges - _recordDropsBaseR2_8
                : fifo.DroppedEdges;
            if (fifo.AcceptedEdges > 0 || fifo.DroppedEdges > 0)
            {
                text += " \u00b7 edge fifo peak "
                    + fifo.PeakCount.ToString("N0", CultureInfo.InvariantCulture)
                    + "/" + fifo.Capacity.ToString("N0", CultureInfo.InvariantCulture);
                if (recordDrops > 0)
                {
                    text += " \u00b7 DROPPED "
                        + recordDrops.ToString("N0", CultureInfo.InvariantCulture)
                        + " edges since this record";
                }
            }
            return text;
        }

        /// <summary>The decoder the decode bar is currently showing, or an
        /// empty string when nothing is selected.</summary>
        private string SelectedDecoderName()
        {
            if (DecoderCombo == null) return string.Empty;
            var item = DecoderCombo.SelectedItem as ComboBoxItem;
            if (item != null && item.Content != null) return item.Content.ToString();
            return DecoderCombo.SelectedItem == null
                ? string.Empty : DecoderCombo.SelectedItem.ToString();
        }

        /// <summary>R603: the data-loss policy menu (his order: «بحث از دست
        /// نرفتن داده … یه منو هم براش در نظر بگیر»).
        ///
        /// <para>The retention record is a RING: when the budget is reached
        /// the oldest samples rotate out. That is the right default for an
        /// always-on instrument, and the drop is already counted — but it is
        /// not always the right ANSWER. "Stop when full" turns the budget
        /// into a guarantee: the capture ends the moment the first sample
        /// would be lost, so the record on screen is provably complete.</para></summary>
        private void OnDataLossPolicyChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox policyCombo = sender as ComboBox;
            if (policyCombo == null) policyCombo = DataLossPolicyCombo;
            _stopLiveOnOverflow = policyCombo != null && policyCombo.SelectedIndex == 1;
            if (!IsLoaded) return;
            if (_stopLiveOnOverflow && _liveRunning && _liveRecord != null
                && _liveRecord.Overflowed)
            {
                EnforceNoDataLossPolicy();
            }
            else
            {
                UpdateDecodeCoverageText();
            }
        }

        /// <summary>R603: stop the live capture the moment the ring would
        /// start losing samples, when he asked for no loss. Returns true when
        /// it stopped the capture.</summary>
        private bool EnforceNoDataLossPolicy()
        {
            if (!_stopLiveOnOverflow || !_liveRunning || _liveRecord == null) return false;
            long dropped;
            long held;
            lock (_liveGate)
            {
                dropped = _liveRecord.DroppedSamples;
                held = _liveRecord.Count;
            }
            if (dropped <= 0L) return false;
            StopLive(true);
            HintText.Text = "No-data-loss policy: the live record reached its budget, so the capture "
                + "stopped instead of rotating samples out. "
                + held.ToString("N0", CultureInfo.InvariantCulture)
                + " samples held, "
                + dropped.ToString("N0", CultureInfo.InvariantCulture)
                + " already lost before the policy could act — raise the memory budget "
                + "or lower the sample rate to capture longer.";
            return true;
        }

        /// <summary>D-2 (his order — the real-time direction): the decode
        /// engine as a CALLABLE — the decode rides the capture (OnCapture
        /// appends the summary line), the button re-runs after a config
        /// change. Returns the one-line summary, or null when there is
        /// nothing to decode yet (the bail keeps its own hint).</summary>
        private static DecoderResult OffsetDecoderResult(DecoderResult source, double offsetSeconds)
        {
            if (source == null || offsetSeconds == 0.0) return source;
            var shifted = new DecoderResult { Error = source.Error };
            foreach (string warning in source.Warnings) shifted.Warnings.Add(warning);
            foreach (DecoderRow row in source.Rows)
            {
                shifted.Rows.Add(new DecoderRow(row.StartSeconds + offsetSeconds,
                    row.EndSeconds + offsetSeconds, row.Kind, row.Text, row.Lane, row.Stream,
                    row.TransactionStartSeconds.HasValue
                        ? (double?)(row.TransactionStartSeconds.Value + offsetSeconds) : null)
                    { OwnedLaneMask = row.OwnedLaneMask, Diagnostic = row.Diagnostic });
            }
            foreach (DecoderAnnotation annotation in source.Annotations)
            {
                shifted.Annotations.Add(new DecoderAnnotation(
                    annotation.StartSeconds + offsetSeconds,
                    annotation.EndSeconds + offsetSeconds,
                    annotation.Lane, annotation.Label, annotation.Track));
            }
            foreach (DecoderAnnotation annotation in source.BitAnnotations)
            {
                shifted.BitAnnotations.Add(new DecoderAnnotation(
                    annotation.StartSeconds + offsetSeconds,
                    annotation.EndSeconds + offsetSeconds,
                    annotation.Lane, annotation.Label, annotation.Track));
            }
            return shifted;
        }

        /// <summary>R666 (A-PC-03): ONE instance's decode, flattened off
        /// the UI. Every field is read from a control or an instance on the
        /// UI thread and is plain data by the time the worker sees it —
        /// that is the worker-purity rule, written as a type.</summary>
        /// <summary>R699 (LA storage audit M5): the decode pass's slice
        /// buffers.
        ///
        /// <para>SliceCapture copied each planner window into a freshly
        /// allocated uint[]. At the shipped constants that array is 4 MiB --
        /// DefaultWindowSamples is 1&lt;&lt;20 and a sample is four bytes --
        /// which is far above the 85 000-byte threshold, so every one of them
        /// is a Large Object Heap allocation. A 5 000 000-sample record plans
        /// six windows, and the pass runs one job per configured decoder
        /// instance, so the garbage scales as instances x windows: eighteen
        /// instances is 108 LOH objects, about 432 MiB, for a single decode
        /// pass. Gen-2 collections suspend every thread, including the
        /// capture drain -- the exact failure this file's R666 comment was
        /// written to prevent for the live tail buffer.</para>
        ///
        /// <para>WHY TWO SLOTS AND NOT A POOL. The planner's windows are one
        /// length, except the last, which is the remainder. Two slots
        /// therefore hold the whole working set, and -- unlike a general
        /// pool -- the memory this can retain is provably two arrays, so the
        /// fix cannot itself become a leak.</para>
        ///
        /// <para>WHY EXACT LENGTHS. LogicCapture derives SampleCount from
        /// Words.Length, so a buffer longer than its window would silently
        /// add samples to the capture. Take() therefore matches on exact
        /// length and never hands back an oversized array: the capture's
        /// contract is unchanged, and no caller, export or decoder can tell
        /// a reused buffer from a fresh one.</para>
        ///
        /// <para>WHY THIS IS SAFE. A reused buffer is only sound if the
        /// capture built on it does not outlive the next Take(). It cannot:
        /// jobs run sequentially in one Task.Run, DecodePlanned uses each
        /// slice inside a single loop iteration, DecoderResult carries rows
        /// and strings but no sample array, and no decoder has a field that
        /// could hold one -- IDecoder.cs states it outright, "a decoder is a
        /// pure function of (LogicCapture, DecoderConfig)". That sentence is
        /// what this change spends, so static_checks enforces it rather than
        /// trusting it.</para></summary>
        private sealed class SliceBuffers
        {
            private uint[] _recent;
            private uint[] _older;
            public int Allocated;
            public int Reused;

            // EXACT-LENGTH MATCH IS LOAD-BEARING: LogicCaptureSlicer.Slice
            // refuses a destination array whose Length differs from the
            // requested sample count, and LogicCapture.SampleCount is
            // Words.Length, so an oversized reused buffer cannot stand in
            // for a window. The growing live remainder therefore allocates
            // once per decode pass by contract; the fixed 1M+2g window
            // slices (the bulk of the work) are reused. Rounding the cached
            // capacity would require a LogicCapture that knows an explicit
            // sample count — a Core change, not an optimisation.
            public uint[] Take(int length)
            {
                if (_recent != null && _recent.Length == length)
                {
                    Reused++;
                    return _recent;
                }
                if (_older != null && _older.Length == length)
                {
                    uint[] hit = _older;
                    _older = _recent;
                    _recent = hit;
                    Reused++;
                    return hit;
                }
                _older = _recent;
                _recent = new uint[length];
                Allocated++;
                return _recent;
            }
        }

        private sealed class DecodePassJob
        {
            public DecoderInstanceCfg Instance;
            public IDecoder Decoder;
            public DecoderConfig Config;
            public LogicCapture Target;
            public bool[] AvailableLanes;
            public ParallelBusDecoder Parallel;
            public SpiDecoder LiveSpi;
            public bool IsActivity;
            public bool ActivityBounded;
        /// <summary>How many samples were skipped from the FRONT of the
        /// capture when the Activity scan was tail-bounded (live passes).
        /// Zero for the frozen prefix bound, which needs no time shift.</summary>
        public int ActivityBoundSkip;
            public bool PinsOff;
            public int BandTrack;
            public DecoderResult Result;
            public int WindowsRun;
            public int GuardFrames;
            public Exception Failure;
        }

        /// <summary>R666 (A-PC-03): one decode PASS — the frozen snapshot,
        /// its plan, and the jobs that will be run over it.</summary>
        private sealed class DecodePass
        {
            public int Generation;
            public int SessionVersion;
            public long StartedMs;
            public LogicCapture Capture;
            public int[] AbsoluteSeams;
            public DeepDecodePlan Plan;
            public double LiveTimeOffset;
            public bool LiveSnapshot;
            public string HintBase;
            public LogicSpikeCensus.Census Spikes;
            public readonly List<DecodePassJob> Jobs = new List<DecodePassJob>();
        }

        private static DecoderConfig SnapshotDecoderConfig(DecoderConfig source)
        {
            var copy = new DecoderConfig();
            foreach (KeyValuePair<string, int> pin in source.PinMap) copy.MapPin(pin.Key, pin.Value);
            foreach (KeyValuePair<string, string> option in source.Options)
                copy.SetOption(option.Key, option.Value);
            return copy; // worker-owned; RestrictCountsTo never mutates the editor's config
        }

        private string RunDecodersCore()
        {
            // With Skip values, a background pass can identify raw spans to
            // blank before Start. The +infinity result bound keeps its
            // rows/guides unpublished until the matcher finds the interval.
            if (_liveRunning && _gateStart != null && (_gate == null || !_gate.Started)
                && _displayIgnore.IsEmpty) return null;
            if (_decodeInFlight)
            {
                _decodeRefreshRequested = true;
                return null; // no second worker and no blank table while this one runs
            }
            LogicCapture decodeCapture = _liveRunning ? null : _capture;
            bool liveSnapshot = false;
            double liveTimeOffset = 0.0;
            if (_liveRunning && _liveRecord != null)
            {
                // R620: every one of these is now written inside a loop, and
                // the C# definite-assignment rules do not look inside a loop
                // body. Seed them all — an uninitialised liveSeams here would
                // be CS0165 on his machine and nowhere else, which is the
                // failure mode §26.1 is about (no C# compiler in the agent
                // sandbox; every check we run is a text lint).
                uint[] words = null;
                int[] liveSeams = new int[0];
                long heldCount = 0L;
                int snapshotRate = 0;
                long absoluteBase = 0L;
                // R620 (audit defect #11): the 32 MB that used to be
                // allocated INSIDE this lock.
                //
                // LatestContiguousWithGapContext's first act is
                // `new uint[want]` — with the default 8,000,000-sample span
                // that is 32 MB on the Large Object Heap, allocated and
                // copied while holding _liveGate, which is the very lock
                // DrainLiveIngest(false) needs (it TryEnters and gives up).
                // So every decode pass stalled the capture drain for an LOH
                // allocation plus a possible gen-2 collection, ~twice a
                // second, and that is why _liveIngest grows and why
                // _budgetRefusals can be non-zero on a 512 MiB budget.
                //
                // Now: ask the size under the lock (allocates nothing), grow
                // a REUSED buffer outside it, and let the lock cover only the
                // copy. In the steady state — record longer than the span —
                // the planned size stops changing and the per-pass sample
                // allocation becomes ZERO.
                long wantSpan = LiveDecodeSpanSamples();
                if (wantSpan > int.MaxValue) wantSpan = int.MaxValue;
                if (wantSpan < 2L) wantSpan = 2L;
                int wordCount = 0;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int need;
                    lock (_liveGate)
                    {
                        heldCount = _liveRecord.Count;
                        // R603 / D2: record sample 0 is absolute sample
                        // DroppedSamples once the ring has wrapped — never 0.
                        absoluteBase = _liveRecord.OldestAbsoluteSample;
                        snapshotRate = _liveRate;
                        need = _liveRecord.PlanLatestContiguousWithGapContext((int)wantSpan);
                        if (need <= 0) { wordCount = 0; break; }
                        if (_liveDecodeScratch != null && _liveDecodeScratch.Length >= need)
                        {
                            wordCount = _liveRecord.CopyLatestContiguousWithGapContext(
                                _liveDecodeScratch, (int)wantSpan, out liveSeams);
                            break;
                        }
                    }
                    // Outside the lock, where a 32 MB LOH allocation belongs.
                    // One retry only: the second pass either fits or the
                    // record grew again, and a bounded loop cannot spin.
                    _liveDecodeScratch = new uint[need];
                }
                words = wordCount > 0 ? _liveDecodeScratch : null;
                if (words != null && wordCount > 1 && snapshotRate > 0)
                {
                    int lanes = _liveLaneExtent;
                    // The live chart uses the lane glitch filters. Decode the
                    // same kind of filtered samples, not the untouched ring;
                    // the ring itself stays raw for freezing and re-filtering.
                    int ignoredSuppressed;
                    // The scratch is a REUSED buffer, so its Length is a
                    // high-water mark, not this slice's size. Hand the filter
                    // exactly wordCount samples — passing the whole buffer
                    // would decode a tail of stale words from an earlier pass.
                    uint[] windowWords = words;
                    if (wordCount != words.Length)
                    {
                        windowWords = new uint[wordCount];
                        Array.Copy(words, windowWords, wordCount);
                    }
                    long firstWindowSample = absoluteBase + heldCount - wordCount;
                    // The waveform and Skip mask cover the retained window,
                    // including pre-Start. RestrictDecodedResultToGate alone
                    // owns the result-table boundary.
                    uint[] shown = LogicFilter.Apply(windowWords, ChannelCatalog.DigitalInputCount,
                        _laneMinSamples, 0, 0, liveSeams, out ignoredSuppressed);
                    decodeCapture = new LogicCapture(shown, snapshotRate, lanes)
                    {
                        SegmentStarts = liveSeams
                    };
                    // R603 / D2: the dropped samples ARE elapsed stream time.
                    // Count alone froze every decode timestamp after a wrap.
                    liveTimeOffset = Math.Max(0.0, firstWindowSample) / snapshotRate;
                    liveSnapshot = true;
                }
            }
            if (decodeCapture == null)
            {
                HintText.Text = "Capture or start Live first — the decoder needs real samples.";
                _lastDecodePlan = null;
                _lastDecodeWindowsRun = 0;
                UpdateDecodeCoverageText();
                return null;
            }
            // R603: plan the whole decodeCapture as a sequence of bounded,
            // seam-honest, overlapping windows. The seams come from the one
            // law that already owns them, so the plan and the slices agree.
            int[] absoluteSeams = LogicFilter.BuildSeamIndexArray(
                decodeCapture.SampleCount, decodeCapture.SegmentLength,
                decodeCapture.SegmentOffset, decodeCapture.SegmentStarts);
            long[] decodeSeams = DeepDecodePlanner.Widen(absoluteSeams);
            // R666 (A-PC-03), the FROZEN record: "the whole stream, not
            // merely a bounded window" is literally this case. WholeRecord
            // + a 4,096-window budget decoded the OLDEST 4,096 windows and
            // then decoded the same ones again on the next pass; a record
            // with more windows than the budget had a tail that was never
            // decoded once. The sweep decodes the next slice each pass and
            // carries its cursor, so the record is covered end to end in
            // bounded pieces. The LIVE path keeps R621's NewestWindows:
            // there the newest window is what the chart is showing, and
            // sweeping away from it is the bug R621 fixed.
            if (!liveSnapshot && decodeCapture.SampleCount != _decodeSweepTotal)
            {
                _decodeSweepCursor = 0L;   // a different record: start over
                _decodeSweepTotal = decodeCapture.SampleCount;
            }
            DeepDecodePlan decodePlan = liveSnapshot
                ? DeepDecodePlanner.Build(
                decodeCapture.SampleCount,
                _decodeWindowSamples,
                _decodeGuardSamples,
                decodeSeams,
                // R621 (§25.4 item 2) — WHICH windows the budget keeps.
                //
                // DecodeScope.NewestWindows is documented in the enum itself
                // as "the fast live view", and the live path never used it.
                // With WholeRecord, SelectFirst returns first = 0: the OLDEST
                // windows the budget allows. On a frozen capture that is a
                // defensible default. On a LIVE one it is backwards -- the
                // chart is drawing the newest samples at the right edge while
                // the decode table lists rows from the far end of the same
                // span, so the two disagree and the table looks like nonsense.
                //
                // It only bites when the budget bites, which is why it looks
                // rate-dependent: windows are split at every seam, so a
                // seam-dense record multiplies them. At 5 MS/s over an
                // 8,000,000-sample span with a 0.1 ms seam period that is
                // ~16,000 windows against a 4,096 budget -- the newest ~74 %
                // of what he is looking at was never decoded at all.
                DecodeScope.NewestWindows,
                DeepDecodePlanner.DefaultMaxWindows,
                0L,
                0L)
                : DeepDecodePlanner.BuildSweep(
                    decodeCapture.SampleCount,
                    _decodeWindowSamples,
                    _decodeGuardSamples,
                    decodeSeams,
                    DeepDecodePlanner.DefaultMaxWindows,
                    _decodeSweepCursor,
                    0L);
            _lastDecodePlan = decodePlan;
            _lastDecodeWindowsRun = 0;
            _lastDecodeGuardFrames = 0;
            HarvestEditor();   // D-1: the editor's panels + pin map -> the selected instance
            UpdateLaneBadges();   // D-4: every mapped pin carries its decoder's name ON the channel
            RebuildDecoderTabs();   // R123: titles follow the harvested settings
            // Keep the last completed rows visible while the next pass is
            // preparing on a worker. Clearing here made a slow 1 MS/s pass
            // look permanently empty when a newer pass superseded it.

            // ==============================================================
            // R666 (A-PC-03): THE DECODE LEAVES THE UI THREAD.
            //
            // R609 already wrote the diagnosis into this file: "the live
            // decode is driven by a DispatcherTimer, so RunDecodersCore()
            // runs ON THE UI THREAD: a pass that takes 900 ms is 900 ms in
            // which nothing repaints and no input is handled", and the cure
            // was a duty-cycle gate — i.e. decode LESS OFTEN so the freeze
            // is a smaller fraction of the time. That keeps the window
            // alive by keeping the table stale, and it still blocks for a
            // whole pass every time it does run.
            //
            // The split is the same one MS-01 and MM-08 just made: every
            // UI-owned value is read HERE (the lane switches, the pin maps,
            // the capture snapshot, the plan), the decoders run on a worker
            // over that frozen job list, and ApplyDecodePass builds the
            // rows back on this thread under a generation guard. No control
            // is touched inside the worker body.
            //
            // Paired with DeepDecodePlanner.BuildSweep above, the second
            // half of the row is answered too: each pass decodes the next
            // slice of the record instead of the same bounded window
            // forever, and the summary says how much is still undecoded.
            // ==============================================================
            var pass = new DecodePass
            {
                Capture = decodeCapture,
                Plan = decodePlan,
                AbsoluteSeams = absoluteSeams,
                SessionVersion = _decodeSessionVersion,
                StartedMs = _liveClock.IsRunning ? _liveClock.ElapsedMilliseconds : 0L,
                LiveTimeOffset = liveTimeOffset,
                LiveSnapshot = liveSnapshot,
                // R707: the standing hint, never this window's own echo of
                // the pass before it. See _hintBaseR707.
                HintBase = CurrentHintBaseR707()
            };
            int instanceSlot = 0;
            foreach (DecoderInstanceCfg inst in _instances)
            {
                var job = new DecodePassJob { Instance = inst, BandTrack = instanceSlot++ };
                pass.Jobs.Add(job);
                if (inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length) continue;
                IDecoder decoder = _decoders[inst.DecoderIndex];
                job.Decoder = decoder;
                job.Config = SnapshotDecoderConfig(inst.Config);
                foreach (KeyValuePair<string, int> pin in job.Config.PinMap)
                {
                    if (pin.Value < 0 || pin.Value >= decodeCapture.LaneCount
                        || pin.Value >= _laneOn.Length || !_laneOn[pin.Value])
                    {
                        job.PinsOff = true;
                        break;
                    }
                }
                if (job.PinsOff) continue;
                job.AvailableLanes = LaneVisibility();
                job.Target = decodeCapture;
                job.IsActivity = decoder is ActivityDecoder;
                job.Parallel = decoder as ParallelBusDecoder;
                job.LiveSpi = liveSnapshot ? decoder as SpiDecoder : null;
                if (inst.DecoderIndex == 0 && decodeCapture.SampleCount > 250000)
                {
                    // V2 LA audit (M5): for a LIVE snapshot the chart's right
                    // edge is the END of the record, so the old "first
                    // 250,000 samples" bound scanned the far-left of the
                    // picture — the least interesting end. For live, bound
                    // the TAIL; for a frozen capture the left edge is what
                    // the user is looking at, so the prefix bound stays.
                    const int bound = 250000;
                    int skip = liveSnapshot ? decodeCapture.SampleCount - bound : 0;
                    var slice = new uint[bound];
                    Array.Copy(decodeCapture.Words, skip, slice, 0, bound);
                    int[] clippedSeams = null;
                    long[] clippedGaps = null;
                    if (decodeCapture.SegmentStarts != null)
                    {
                        var seamSub = new List<int>();
                        List<long> gapSub = null;
                        if (decodeCapture.SegmentGapSamples != null) gapSub = new List<long>();
                        for (int si = 0; si < decodeCapture.SegmentStarts.Length; si++)
                        {
                            int sv = decodeCapture.SegmentStarts[si];
                            if (sv <= skip || sv >= skip + bound) continue;
                            seamSub.Add(sv - skip);
                            if (gapSub != null && si < decodeCapture.SegmentGapSamples.Length)
                                gapSub.Add(decodeCapture.SegmentGapSamples[si]);
                        }
                        clippedSeams = seamSub.ToArray();
                        if (gapSub != null && gapSub.Count == seamSub.Count)
                            clippedGaps = gapSub.ToArray();
                    }
                    int segmentOffset = 0;
                    if (decodeCapture.SegmentLength > 0)
                        segmentOffset = (int)(((long)decodeCapture.SegmentOffset + skip)
                            % decodeCapture.SegmentLength);
                    var bounded = new LogicCapture(slice, decodeCapture.SampleRateHz, decodeCapture.LaneCount)
                    {
                        SegmentLength = decodeCapture.SegmentLength,
                        SegmentOffset = segmentOffset,
                        SegmentStarts = clippedSeams,
                        SegmentGapSamples = clippedGaps,
                        StartSampleIndex = skip == 0 ? decodeCapture.StartSampleIndex : 0L,
                        ElapsedStartSampleIndex = skip == 0 ? decodeCapture.ElapsedStartSampleIndex : null
                    };
                    job.Target = bounded;
                    job.ActivityBounded = true;
                    job.ActivityBoundSkip = skip;
                }
            }
            int decodeGeneration = ++_decodeGeneration;
            pass.Generation = decodeGeneration;
            _decodeRefreshRequested = false;
            _decodeInFlight = true;
            System.Threading.Tasks.Task.Run(delegate
            {
                // R699 (M5): ONE set of slice buffers for the whole pass, not
                // per job. The jobs run one after another on this thread, so
                // the eighteenth decoder reuses the same two arrays the first
                // one did: the pass allocates twice instead of 108 times.
                var sliceBuffers = new SliceBuffers();
                if (pass.Capture != null && pass.Capture.SampleCount > 0)
                {
                    try { pass.Spikes = LogicSpikeCensus.Analyze(pass.Capture.Words,
                        pass.Capture.SampleCount, pass.Capture.LaneCount,
                        LogicSpikeCensus.DefaultMaxSpikeSamples,
                        LogicFilter.BuildSeamIndexArray(pass.Capture.SampleCount,
                            pass.Capture.SegmentLength, pass.Capture.SegmentOffset,
                            pass.Capture.SegmentStarts)); }
                    catch (Exception) { /* advisory cannot invalidate decoded rows */ }
                }
                for (int ji = 0; ji < pass.Jobs.Count; ji++)
                {
                    DecodePassJob job = pass.Jobs[ji];
                    if (job.Decoder == null || job.PinsOff) continue;
                    try
                    {
                        if (job.IsActivity)
                        {
                            var activity = (ActivityDecoder)job.Decoder;
                            job.Result = activity.Decode(job.Target, job.Config, job.AvailableLanes);
                            // V2 LA audit (M5): a tail-bounded scan's rows start
                            // at sample 0 of the slice; shift them back onto the
                            // decode window's axis before the merge adds the
                            // window's own live time offset.
                            if (job.Result != null && job.ActivityBoundSkip > 0)
                                job.Result = OffsetDecoderResult(job.Result,
                                    job.ActivityBoundSkip / job.Target.SampleRateHz);
                        }
                        else
                        {
                            int windowsRun = 0;
                            int guardFrames = 0;
                            job.Result = DecodePlanned(job.Decoder, job.Parallel, job.LiveSpi,
                                job.Target, job.Config, job.AvailableLanes,
                                job.ActivityBounded ? null : pass.Plan,
                                out windowsRun, out guardFrames, sliceBuffers, pass.AbsoluteSeams);
                            job.WindowsRun = windowsRun;
                            job.GuardFrames = guardFrames;
                        }
                    }
                    catch (Exception ex)
                    {
                        job.Failure = ex;
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _decodeInFlight = false;
                    // Stop/new Live or a different frozen record invalidates
                    // this pass; neither may publish rows from a prior run.
                    bool stale = decodeGeneration != _decodeGeneration
                        || pass.SessionVersion != _decodeSessionVersion
                        || pass.LiveSnapshot != _liveRunning
                        || (!pass.LiveSnapshot && !object.ReferenceEquals(pass.Capture, _capture));
                    if (stale)
                    {
                        _decodeDroppedPasses++;
                        _decodeRefreshRequested = true;
                    }
                    else
                    {
                        _decodeSweepCursor = pass.Plan != null ? pass.Plan.ResumeFromSample : 0L;
                        ApplyDecodePass(pass);
                    }
                    if (_decodeRefreshRequested && IsVisible && (_capture != null || _liveRunning))
                    {
                        _decodeRefreshRequested = false;
                        ScheduleAutoDecode(); // exactly ONE follow-up, duty-gated by the timer
                    }
                }));
            });
            // The answer arrives in ApplyDecodePass, which prints it itself.
            return null;
        }

        /// <summary>R666 (A-PC-03): PHASE C — assemble what the worker
        /// decoded. Everything in here touches the tables, the chart or the
        /// instances, so it belongs on the UI thread; nothing in here
        /// decodes. It runs only for the newest pass (the generation guard
        /// in the launcher), so a superseded decode draws nothing.</summary>
        private void ApplyDecodePass(DecodePass pass)
        {
            LogicCapture decodeCapture = pass.Capture;
            DeepDecodePlan decodePlan = pass.Plan;
            double liveTimeOffset = pass.LiveTimeOffset;
            bool liveSnapshot = pass.LiveSnapshot;
            // StartedMs includes worker time; a separate stopwatch limited to
            // this method understated the decode cost by orders of magnitude.
            BeginFrozenDecoderPass(pass);
            var allBands = new List<LaneBand>();
            var bitBands = new List<LaneBand>();
            var ignoredSpans = new List<DecodedSkipRegion>();
            var timeline = new List<KeyValuePair<string, DecoderResult>>();
            var summary = new StringBuilder();
            // R707: the ADVISORY half of a pass has its own home now. A
            // decoder that qualifies its own answer is doing the thing this
            // product insists on, so every one of these strings is kept
            // verbatim and in full \u2014 what changes is that they stop
            // being concatenated into a status line two lines tall. An
            // ERROR is not an advisory and stays in the headline below.
            var notes = new List<string>();
            int okCount = 0;
            int failCount = 0;
            int offLaneSkips = 0;
            // Publish atomically on completion, never clear at launch. All
            // matching row/source lists are rebuilt from this same pass.
            _decodeRows.Clear();
            _rowSources.Clear();
            _visibleRows.Clear();
            _visibleSources.Clear();
            // R666 (A-PC-03): the band track is the job's own slot now; the
            // running counter moved to the pass builder with it.
            foreach (DecodePassJob job in pass.Jobs)
            {
                DecoderInstanceCfg inst = job.Instance;
                int bandTrack = job.BandTrack;
                if (job.Decoder == null) continue;
                IDecoder decoder = job.Decoder;
                // R174.2 (unchanged law, now decided on the UI thread
                // where _laneOn lives): a decoder whose PINS are switched
                // off on the Lanes page is not run — decoding a lane
                // nobody reads would be a fiction with a green tick. The
                // summary counts the skips.
                if (job.PinsOff)
                {
                    inst.LastResult = null;
                    offLaneSkips++;
                    continue;
                }
                // R666 (A-PC-03): THE DECODE ALREADY RAN, OFF THIS THREAD.
                // Everything from here down is assembly of what the worker
                // produced — rows, bands, warnings, the summary — and that
                // is the only part that has to be here, because it touches
                // the tables and the chart.
                if (job.Failure != null)
                {
                    // R103 (S17b4-06): a THROWING decoder is ONE failed
                    // instance, never the death of the whole decode-all.
                    // The throw now happens on the worker; the verdict is
                    // identical, and the other instances still decode.
                    failCount++;
                    inst.LastResult = null;
                    RecordFrozenDecoderFailure(job, job.Failure.Message);
                    summary.Append(decoder.Name).Append(" threw \u2014 ")
                        .Append(job.Failure.Message).Append(" \u00b7 ");
                    continue;
                }
                DecoderResult result;
                try
                {
                    LogicCapture decodeTarget = job.Target;
                    bool activityBounded = job.ActivityBounded;
                    bool liveSnapshotActivityTail = job.ActivityBounded && job.ActivityBoundSkip > 0;
                    ActivityDecoder activity = job.IsActivity ? decoder as ActivityDecoder : null;
                    SpiDecoder liveSpi = job.LiveSpi;
                    result = job.Result;
                    int plannedWindowsRun = job.WindowsRun;
                    int guardLengthFrames = job.GuardFrames;
                    if (activity == null)
                    {
                        if (plannedWindowsRun > _lastDecodeWindowsRun)
                            _lastDecodeWindowsRun = plannedWindowsRun;
                        _lastDecodeGuardFrames += guardLengthFrames;
                    }
                    // Multi-lane decoders can append all MOSI before MISO.
                    // Caps must be chronological, not insertion-order/lane caps.
                    DecoderDisplayOrder.SortChronologically(result);
                    // R646/A-PC-06: nothing is stitched across a gap, and the
                    // display is not excused from that. What stood here was a
                    // hand-maintained list of seven "verified" decoders -- while
                    // ELEVEN walk their segments -- followed by a sentence that
                    // told the user rows "may combine samples across a gap" and
                    // then drew them. A row spanning a seam is not doubtful, it
                    // is a claim about two instants that were never adjacent on
                    // the wire. Every result is now filtered, whichever decoder
                    // produced it, and the refusal is counted out loud.
                    if (result != null)
                    {
                        SeamSafeRows.EnforceAndReport(decodeTarget, result);
                    }
                    if (!liveSnapshot && result != null && result.Rows.Count > 16384)
                    {
                        int omitted = result.Rows.Count - 16384;
                        result.Rows.RemoveRange(16384, omitted);
                        result.Warnings.Add("Frozen decode result retained the earliest 16,384 rows for "
                            + decoder.Name + "; " + omitted.ToString("N0", CultureInfo.InvariantCulture)
                            + " later row(s) are NOT available in table/export. Select a smaller capture to inspect them.");
                    }
                    if (liveSnapshot && result != null)
                    {
                        if (decodeCapture.SegmentStarts == null || decodeCapture.SegmentStarts.Length == 0)
                        {
                            result.Warnings.Add("The live decode window may begin mid-frame; initial alignment may be uncertain.");
                        }
                        if (DecoderDisplayOrder.KeepLatest(result, LiveDecodeMaxRowsPerInstance))
                        {
                            result.Warnings.Add("Live display kept up to the newest "
                                + LiveDecodeMaxRowsPerInstance.ToString(CultureInfo.InvariantCulture)
                                + " available rows/word/bit annotations; producer caps may omit other bit guides.");
                        }
                        bool producerCapped = result.Warnings.Exists(delegate(string warning)
                        {
                            return warning.IndexOf("bit", StringComparison.OrdinalIgnoreCase) >= 0
                                && warning.IndexOf("capped", StringComparison.OrdinalIgnoreCase) >= 0;
                        });
                        if (producerCapped)
                        {
                            result.Warnings.Add(liveSpi != null
                                ? "Live SPI retains the latest available bit guides; use a shorter captured interval for earlier cells. Zoom alone cannot recover omitted guides."
                                : "Use a shorter capture for later bit guides; zoom alone cannot recover cells omitted by the producer cap.");
                        }
                        result = OffsetDecoderResult(result, liveTimeOffset);
                    }
                    if (activityBounded && result != null)
                    {
                        result.Warnings.Add(liveSnapshotActivityTail
                            ? "Activity scan bounded to the NEWEST 250,000 samples for deep-record UI responsiveness"
                            : "Activity scan bounded to first 250,000 samples for deep-record UI responsiveness");
                    }
                    // Determine Skip spans from the decoded raw window BEFORE
                    // restricting published rows to Start/End: the chart also
                    // shows waveform outside the decoded-result interval.
                    if (result != null && !_displayIgnore.IsEmpty)
                    {
                        // Matcher still reads the original bytes. The table
                        // and guides drop ignored values, and the renderer
                        // masks only the corresponding lane/time pixels;
                        // original raw words remain available for replay.
                        foreach (DecoderRow row in result.Rows)
                        {
                            if (row == null || !_displayIgnore.Matches(row.Text,
                                row.StartSeconds, row.EndSeconds)) continue;
                            // Hide only the value's OWN data wire. Clock/CS and
                            // other directions may carry an unignored transaction.
                            uint mask = row.OwnedLaneMask != 0 ? row.OwnedLaneMask
                                : row.Lane >= 0 && row.Lane < NativeLogicAnalyzerChart.LaneCount
                                    ? 1u << row.Lane : 0u;
                            for (int lane = 0; lane < NativeLogicAnalyzerChart.LaneCount; lane++)
                                if ((mask & (1u << lane)) != 0)
                                    ignoredSpans.Add(new DecodedSkipRegion(lane,
                                        row.StartSeconds, row.EndSeconds));
                        }
                        int hidden = _displayIgnore.Apply(result);
                        if (hidden > 0)
                            notes.Add(decoder.Name + ": " + hidden.ToString(CultureInfo.InvariantCulture)
                                + " decoded byte row(s) omitted from table/guides and masked on mapped chart lanes; original raw retained");
                    }
                    if (result != null)
                        RestrictDecodedResultToGate(result);
                }
                catch (Exception ex)
                {
                    // R103 (S17b4-06, his V2 audit): a THROWING decoder is
                    // ONE failed instance, never the death of the whole
                    // decode-all. The honest-error path below always
                    // continued (result.Error -> failCount, the OTHER
                    // instances still decode); a thrown exception used to
                    // return null here — every row already gathered was
                    // discarded and the table dead-ended. The design rule
                    // "decoders never throw for data reasons" is a contract,
                    // not a safety net: a bug in ONE decoder must not cost
                    // the rest of the pipeline its work.
                    failCount++;
                    inst.LastResult = null;   // R117: its window says so honestly
                    RecordFrozenDecoderFailure(job, ex.Message);
                    summary.Append(decoder.Name).Append(" threw — ").Append(ex.Message).Append(" · ");
                    continue;
                }
                inst.LastResult = result;   // R117: the instance's own window reads its own result
                inst.LastResultCapture = pass.Capture;
                inst.LastResultConfig = job.Config;
                inst.LastResultDecoder = job.Decoder;
                timeline.Add(new KeyValuePair<string, DecoderResult>(decoder.Name, result));
                if (result.Error != null)
                {
                    failCount++;   // the honest error — the OTHER instances still decode
                    RecordFrozenDecoderFailure(job, result.Error);
                    summary.Append(decoder.Name).Append(": ").Append(result.Error).Append(" · ");
                    continue;
                }
                okCount++;
                // R104 (S17b-03): warnings ride the summary — advisory, the
                // decode still ran (a CPOL/idle mismatch is NAMED, never a
                // silent garbage decode and never a failed instance).
                foreach (string warning in result.Warnings)
                {
                    notes.Add(decoder.Name + " (!) " + warning);
                }
                // Match the tab's palette by instance slot, even if an
                // earlier decoder failed in this pass. Failure must not
                // recolour another decoder's evidence on the next sweep.
                Color color = InstancePalette[bandTrack % InstancePalette.Length];
                AddFrozenDecoderEvidence(job, result, decodeCapture, color);
                foreach (DecoderRow row in result.Rows)
                {
                    _decodeRows.Add(row);
                    _rowSources.Add(decoder.Name);
                }
                // Give every instance its own share: a dense first decoder
                // must not consume all chart guides for later instances.
                int perInstanceBudget = Math.Max(1, 8192 / Math.Max(1, _instances.Count));
                int wordStart = liveSnapshot ? Math.Max(0, result.Annotations.Count - perInstanceBudget) : 0;
                int wordEnd = Math.Min(result.Annotations.Count, wordStart + perInstanceBudget);
                for (int ai = wordStart; ai < wordEnd && allBands.Count < 8192; ai++)
                {
                    DecoderAnnotation annotation = result.Annotations[ai];
                    bool isError = annotation.Label == "ERR";
                    allBands.Add(new LaneBand(annotation.Lane, annotation.StartSeconds,
                        annotation.EndSeconds, annotation.Label, isError ? BandErrorColor : color,
                        isError, bandTrack * 2 + Math.Min(1, annotation.Track),
                        decoder.Name + " #" + (bandTrack + 1).ToString(CultureInfo.InvariantCulture),
                        false, bandTrack));
                }
                int bitStart = liveSnapshot ? Math.Max(0, result.BitAnnotations.Count - perInstanceBudget) : 0;
                int bitEnd = Math.Min(result.BitAnnotations.Count, bitStart + perInstanceBudget);
                for (int ai = bitStart; ai < bitEnd && bitBands.Count < 8192; ai++)
                {
                    DecoderAnnotation annotation = result.BitAnnotations[ai];
                    bitBands.Add(new LaneBand(annotation.Lane, annotation.StartSeconds,
                        annotation.EndSeconds, annotation.Label, color, false,
                        bandTrack * 2 + 1,
                        decoder.Name + " #" + (bandTrack + 1).ToString(CultureInfo.InvariantCulture) + " bits",
                        true, bandTrack));
                }
                if (result.Annotations.Count > perInstanceBudget || result.BitAnnotations.Count > perInstanceBudget)
                    notes.Add(decoder.Name + " (!) chart guides capped per instance; decoded rows are intact");
                summary.Append(decoder.Name).Append(' ')
                    .Append(result.Rows.Count.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" rows · ");
            }
            // Reserve half the overlay budget for fine SPI bit cells when
            // present, so long captures cannot let word labels crowd them out.
            if (bitBands.Count > 0)
            {
                if (allBands.Count > 8192)
                    allBands.RemoveRange(8192, allBands.Count - 8192);
                int remainingBitBudget = Math.Max(0, 16384 - allBands.Count);
                int bitsToAdd = Math.Min(remainingBitBudget, bitBands.Count);
                for (int i = 0; i < bitsToAdd; i++) allBands.Add(bitBands[i]);
            }
            // merge the rows in time order (stable — decode order breaks ties)
            if (_decodeRows.Count > 1)
            {
                int[] order = new int[_decodeRows.Count];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                Array.Sort(order, delegate(int a, int b)
                {
                    // R103 (S17b4-05, his V2 audit): the tie falls back to
                    // the ORIGINAL INDEX — the stability the comment below
                    // always promised. Array.Sort is NOT stable: equal
                    // StartSeconds (a full-duplex SPI pair, two instances'
                    // rows at one edge) could legally permute; the index
                    // tiebreak makes the promise the comparer's own code.
                    int r103c = _decodeRows[a].StartSeconds.CompareTo(_decodeRows[b].StartSeconds);
                    return r103c != 0 ? r103c : a.CompareTo(b);
                });
                var sortedRows = new List<DecoderRow>(_decodeRows.Count);
                var sortedSources = new List<string>(_decodeRows.Count);
                foreach (int i in order)
                {
                    sortedRows.Add(_decodeRows[i]);
                    sortedSources.Add(_rowSources[i]);
                }
                _decodeRows.Clear();
                _rowSources.Clear();
                _decodeRows.AddRange(sortedRows);
                _rowSources.AddRange(sortedSources);
            }
            RebuildDecodeTable();
            ExportDecodeButton.IsEnabled = _decodeRows.Count > 0;
            // R682e (B06): hand this pass to the incremental session before
            // the coverage line is drawn, so the line reports the WHOLE
            // stream and not just the window that happened to run last.
            NoteDecodePassR682e(decodeCapture, decodePlan);
            UpdateDecodeCoverageText();   // R603: the coverage is part of the answer
            if (decodePlan != null && decodePlan.Count > 1)
            {
                summary.Append("R603 ").Append(decodePlan.Describe()).Append(" \u00b7 ");
            }
            if (decodePlan != null && !decodePlan.Complete)
            {
                summary.Append("(!) the plan does NOT cover the whole record \u00b7 ");
            }
            // R622: the impulse-pulse census. Runs on the SAME samples the
            // decoders just read, so its verdict and their complaints are
            // about one set of data. Printed only when there is something to
            // report -- a diagnostic that prints on every pass stops being
            // read by the third one.
            if (pass.Spikes != null && pass.Spikes.TotalSpikes > 0)
                notes.Add(LogicSpikeCensus.Describe(pass.Spikes,
                    LogicSpikeCensus.DefaultMaxSpikeSamples));
            ApplyDecoderGuideOptions();
            LaneChart.SetDecoderBands(allBands);
            FinishFrozenDecoderPass(pass);
            LaneChart.SetIgnoredDecodedSpans(ignoredSpans);
            RebuildTimeline(timeline, liveSnapshot ? decodeCapture : null);
            RefreshPageSummary();   // R123: the selected page's summary re-reads its own result
            // R707: fold the duplicates (several instances of one decoder
            // raise the same caveat) and park them in the drawer. The count
            // comes back so the headline can carry it where it cannot be
            // missed: a caveat the reader cannot SEE is a caveat this
            // product is not allowed to have, and the count is the part
            // that is never folded, never trimmed and never scrolled away.
            int noteCount = PublishHintNotesR707(pass.HintBase, notes);
            string passSummary = "Decoded " + okCount.ToString(CultureInfo.InvariantCulture)
                + " instance(s)" + (failCount > 0 ? " · " + failCount.ToString(CultureInfo.InvariantCulture) + " error(s)" : "")
                + (offLaneSkips > 0
                    ? " · " + offLaneSkips.ToString(CultureInfo.InvariantCulture)
                      + " skipped (its pins are switched off on the Lanes page)"
                    : "")
                + (failCount > 0 ? " · " + summary.ToString() : " · ")
                + _decodeRows.Count.ToString("N0", CultureInfo.InvariantCulture) + " rows"
                + (_decodeRows.Count == 0 && failCount == 0 && offLaneSkips == 0
                    ? " · no observed frames: check clock/data pin map, seams, actual RX rate and samples per bit"
                    : "")
                + (liveSnapshot
                    ? " · Live " + decodeCapture.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                      + " samples at " + FormatRate((int)decodeCapture.SampleRateHz)
                    : "")
                + (pass.Plan != null && pass.Plan.TotalWindows > 1
                    ? " · sweep " + pass.Plan.Count.ToString(CultureInfo.InvariantCulture)
                      + "/" + pass.Plan.TotalWindows.ToString(CultureInfo.InvariantCulture)
                      + (pass.Plan.UncoveredSamples > 0
                          ? " · " + pass.Plan.UncoveredSamples.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples pending" : " · complete")
                    : "")
                + (noteCount > 0
                    ? "  \u00b7  \u26a0 " + noteCount.ToString(CultureInfo.InvariantCulture)
                      + (noteCount == 1 ? " note" : " notes") + " \u2014 button at right"
                    : "");
            // Full sweep/provenance details remain accessible on demand;
            // the always-visible line is one answer, not a paragraph.
            HintText.ToolTip = "Most recent decode pass: " + summary.ToString() + DescribeDecodeSweep(pass)
                + " · Decoder diagnostics: " + noteCount.ToString(CultureInfo.InvariantCulture)
                + " (open Notes for full caveats).";
            // R666 (A-PC-03): the pass that just landed owns the hint. The
            // callers used to print the return value; an answer that
            // arrives later has to print itself.
            // R707: the headline is the ANSWER. The standing capture
            // caveat used to be concatenated in front of it, so on a live
            // run the reader's first lines were a paragraph that had not
            // changed since the capture began and the answer sat below the
            // fold; it is the drawer's first entry now, and labelled.
            HintText.Text = passSummary;
            RememberHintWrittenByPassR707();
            // Gate on complete pass cost (worker + UI publication), while
            // only ONE worker may be in flight. No unbounded decode queue.
            if (_liveClock.IsRunning && liveSnapshot)
            {
                _lastDecodeMs = Math.Max(0L, _liveClock.ElapsedMilliseconds - pass.StartedMs);
                long quiet = _lastDecodeMs * (LiveDecodeDutyDivisor - 1);
                _liveDecodeNextAllowedMs = _liveClock.ElapsedMilliseconds + quiet;
                _liveDecodeThrottled = quiet > 500L;
                _lastDecodeCompletedMs = _liveClock.ElapsedMilliseconds;
            }
            _liveDecodePending = false;
        }

        private void UpdateChartDensityStatus()
        {
            if (DecodeChartDensityText == null || LaneChart == null) return;
            bool dense = LaneChart.BandDensityActive;
            DecodeChartDensityText.Visibility = dense ? Visibility.Visible : Visibility.Collapsed;
            if (!dense) return;
            DecodeChartDensityText.Text = "Decoder density · "
                + LaneChart.BandDensityStarts.ToString("N0", CultureInfo.InvariantCulture)
                + " visible starts / " + LaneChart.BandsDrawn.ToString("N0", CultureInfo.InvariantCulture)
                + " cells · " + LaneChart.BandDensityErrors.ToString("N0", CultureInfo.InvariantCulture)
                + " error starts (red)"
                + (LaneChart.BandDensityGapRefusals > 0
                    ? " · " + LaneChart.BandDensityGapRefusals.ToString("N0", CultureInfo.InvariantCulture)
                      + " seam-crossing band(s) excluded" : "")
                + (LaneChart.HasFrozenDecoderBands
                    ? ". Zoom for exact owned guides; the table shows only the most recent decode pass."
                    : ". Zoom for exact bands; full rows remain in the table.");
            DecodeChartDensityText.ToolTip = DescribeBandBudgetR714();
        }

        /// <summary>Describe exactly what the viewport renderer emitted.
        /// Dense mode counts every valid visible band START in bounded
        /// per-lane cells, including errors; it does not turn those cells
        /// into a fake word-span timeline. Exact bands/metadata remain in
        /// the chart index and table and return when the view is resolvable.</summary>
        private string DescribeBandBudgetR714()
        {
            int drawn = LaneChart.BandsDrawn;
            if (LaneChart.BandDensityActive)
                return "  \u00b7  density: "
                    + LaneChart.BandDensityStarts.ToString("N0", CultureInfo.InvariantCulture)
                    + " visible band starts in " + drawn.ToString("N0", CultureInfo.InvariantCulture)
                    + " cells (" + LaneChart.BandDensityErrors.ToString("N0", CultureInfo.InvariantCulture)
                    + " error starts; red wins); not continuous word boxes or exact bit times. "
                    + "Zoom or inspect the full row table."
                    + (LaneChart.BandDensityGapRefusals > 0 ? " Gap-crossing bands excluded." : "");
            return string.Empty;
        }

        /// <summary>R707: the standing hint a pass prefixes itself to.
        ///
        /// If HintText still holds exactly what the last pass wrote then
        /// nothing else has spoken since, and the base is the one we
        /// already had. Otherwise some other call site has set the hint
        /// \u2014 a rate change, a refusal, a Fit \u2014 and that text is
        /// the new base.</summary>
        private string CurrentHintBaseR707()
        {
            if (HintText == null) return string.Empty;
            string shown = HintText.Text ?? string.Empty;
            if (_hintWrittenByPassR707 != null
                && string.Equals(shown, _hintWrittenByPassR707, StringComparison.Ordinal))
            {
                return _hintBaseR707;
            }
            _hintBaseR707 = shown;
            return shown;
        }

        /// <summary>R707: record what WE put on screen, so the next pass
        /// can tell our handwriting from somebody else's.</summary>
        private void RememberHintWrittenByPassR707()
        {
            _hintWrittenByPassR707 = HintText == null ? null : HintText.Text;
        }

        /// <summary>R707: publish the pass's notes into the drawer, and
        /// return how many distinct ones there are.
        ///
        /// Nothing is dropped, truncated or paraphrased. Identical notes
        /// \u2014 the same caveat raised by several instances of one
        /// decoder \u2014 are folded with a count rather than repeated,
        /// and that is the only reduction performed here.
        ///
        /// The drawer says what it belongs to. Other call sites go on
        /// writing the status line whenever they like, so the headline can
        /// move on to a Fit or a rate change while these notes are still
        /// the last decode's; labelling them is cheaper than clearing them
        /// from 147 places, and more honest than leaving them
        /// unattributed.</summary>
        private int PublishHintNotesR707(string captureNote, List<string> notes)
        {
            if (HintNotesText == null || HintNotesButton == null || HintNotesScroll == null)
            {
                return 0;   // InitializeComponent has not built the tree yet
            }
            var distinct = new List<string>();
            var repeats = new List<int>();
            if (!string.IsNullOrEmpty(captureNote))
            {
                distinct.Add("before this decode \u2014 " + captureNote);
                repeats.Add(1);
            }
            if (notes != null)
            {
                foreach (string note in notes)
                {
                    if (string.IsNullOrEmpty(note)) continue;
                    int at = distinct.IndexOf(note);
                    if (at >= 0) repeats[at]++;
                    else { distinct.Add(note); repeats.Add(1); }
                }
            }
            var text = new StringBuilder();
            if (distinct.Count > 0)
            {
                text.Append("notes from the most recent decode pass:");
                for (int i = 0; i < distinct.Count; i++)
                {
                    text.Append('\n').Append("\u2022 ").Append(distinct[i]);
                    if (repeats[i] > 1)
                    {
                        text.Append("   (\u00d7")
                            .Append(repeats[i].ToString(CultureInfo.InvariantCulture))
                            .Append(')');
                    }
                }
            }
            HintNotesText.Text = text.ToString();
            HintNotesButton.Content = distinct.Count == 1
                ? "1 note"
                : distinct.Count.ToString(CultureInfo.InvariantCulture) + " notes";
            HintNotesButton.Visibility = distinct.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            HintNotesScroll.Visibility = distinct.Count > 0 && _hintNotesOpenR707
                ? Visibility.Visible : Visibility.Collapsed;
            return distinct.Count;
        }

        /// <summary>R707: the drawer's latch.</summary>
        private void OnToggleHintNotesR707(object sender, RoutedEventArgs e)
        {
            _hintNotesOpenR707 = !_hintNotesOpenR707;
            if (HintNotesScroll == null || HintNotesText == null) return;
            HintNotesScroll.Visibility =
                _hintNotesOpenR707 && !string.IsNullOrEmpty(HintNotesText.Text)
                    ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>R666 (A-PC-03): the sweep sentence — how much of the
        /// record this pass decoded, and where the next one continues. A
        /// budget that bites is not allowed to be silent about it.</summary>
        private string DescribeDecodeSweep(DecodePass pass)
        {
            if (pass == null || pass.Plan == null) return string.Empty;
            DeepDecodePlan plan = pass.Plan;
            if (plan.TotalWindows <= 1) return string.Empty;
            string text = " \u00b7 sweep: " + plan.Count.ToString(CultureInfo.InvariantCulture)
                + " of " + plan.TotalWindows.ToString(CultureInfo.InvariantCulture)
                + " windows this pass ("
                + (plan.CoveredFraction * 100.0).ToString("0.0", CultureInfo.InvariantCulture)
                + "% of the record)";
            if (plan.UncoveredSamples > 0)
            {
                if (pass.LiveSnapshot)
                {
                    // V2 LA audit (m3): on a live pass the plan comes from
                    // DecodeScope.NewestWindows, where ResumeFromSample is
                    // never assigned and stays 0 — so the old sentence told
                    // the reader the next pass would "continue at 0", which
                    // is not what happens: live passes re-decode the newest
                    // windows every pass (R621). Say that instead of a cursor
                    // that does not exist.
                    text += ", " + plan.UncoveredSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples lie outside this live pass; live passes re-decode the newest windows each pass (R621) — there is no cursor to continue from";
                }
                else
                {
                    text += ", " + plan.UncoveredSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples still undecoded \u2014 the next pass continues at "
                        + plan.ResumeFromSample.ToString("N0", CultureInfo.InvariantCulture)
                        + " instead of re-reading this one";
                }
            }
            if (plan.SweepWrapped) text += "; one full sweep complete, restarting at 0";
            if (_decodeDroppedPasses > 0)
            {
                text += " \u00b7 " + _decodeDroppedPasses.ToString(CultureInfo.InvariantCulture)
                    + " superseded pass(es) discarded";
            }
            // R677: CS0414 -- this flag was written on both edges and read
            // by nobody for the whole life of the feature, so the compiler
            // was right to call it dead. The answer is not to delete the
            // state but to USE it: a reader looking at a sweep line wants
            // to know whether the numbers in front of them are final or
            // still moving, and that is exactly what the flag knows.
            if (_decodeInFlight) text += " \u00b7 decode in flight";
            return text;
        }


        // ==================================================================
        // D-1 (R282.56, his order: «باید من ورودی‌ها رو بهش بدم ... شاید من
        // همزمان چند تا دیکدر رو بخوام اجرا کنم»): the decoder STACK — the
        // editor (type + pin map + option panels) edits the SELECTED
        // instance; Decode runs EVERY instance simultaneously and merges
        // the rows (a src column + one band colour per instance). There is
        // always at least one instance (Add clones the selected one, Remove
        // keeps one alive) — the pre-D-1 single-decoder flow and every demo
        // preset survive unchanged on instance #1.
        // ==================================================================

        /// <summary>Harvest the editor into the SELECTED instance (the one
        /// write point where UI state becomes instance state — Decode, Add
        /// and every selection change pass through here).</summary>
        private void HarvestEditor()
        {
            HarvestEditorByIndex(Math.Max(0, DecoderCombo.SelectedIndex));
        }

        private void HarvestEditorByIndex(int decoderIndex)
        {
            if (_selectedInstance < 0 || _selectedInstance >= _instances.Count) return;
            if (decoderIndex < 0 || decoderIndex >= _decoders.Length) return;
            DecoderInstanceCfg inst = _instances[_selectedInstance];
            inst.DecoderIndex = decoderIndex;
            inst.Config = BuildPanelConfig(decoderIndex);
            // D-1: the EXPLICIT pin map wins over the consecutive defaults —
            // and "—" (unmapped) removes a default the builder set.
            foreach (KeyValuePair<string, ComboBox> kv in _pinMapCombos)
            {
                int lane = kv.Value.SelectedIndex - 1;   // index 0 = "—"
                if (lane >= 0 && lane < ChannelCatalog.DigitalInputCount)
                {
                    inst.Config.MapPin(kv.Key, lane);
                }
                else
                {
                    inst.Config.UnmapPin(kv.Key);
                }
            }
        }

        /// <summary>The panel values + the required roles' consecutive-lane
        /// defaults, as a DecoderConfig (the old OnDecode chain, moved and
        /// simplified: optional pins no longer ride fixed +1/+2 lanes — the
        /// explicit pin map owns them).</summary>
        private DecoderConfig BuildPanelConfig(int decoderIndex)
        {
            var config = new DecoderConfig();
            IDecoder decoder = _decoders[decoderIndex];
            int lane = Math.Max(0, LaneCombo.SelectedIndex);
            DecoderPin[] pins = decoder.Pins;
            if (pins != null)
            {
                int offset = 0;
                for (int i = 0; i < pins.Length; i++)
                {
                    if (pins[i].Required)
                    {
                        if (lane + offset < ChannelCatalog.DigitalInputCount)
                        {
                            config.MapPin(pins[i].Role, lane + offset);
                        }
                        offset++;
                    }
                }
            }
            UartDecoder uart = decoder as UartDecoder;
            if (uart != null)
            {
                config.SetOption(UartDecoder.BaudOption, BaudBox.Text.Trim());
                config.SetOption(UartDecoder.DataBitsOption,
                    (DataBitsCombo.SelectedIndex + 5).ToString(CultureInfo.InvariantCulture));
                config.SetOption(UartDecoder.StopBitsOption,
                    (StopBitsCombo.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture));
                string[] parities = { "none", "even", "odd" };
                config.SetOption(UartDecoder.ParityOption,
                    parities[Math.Max(0, ParityCombo.SelectedIndex)]);
            }
            SpiDecoder spi = decoder as SpiDecoder;
            if (spi != null)
            {
                config.SetOption(SpiDecoder.CpolOption,
                    CpolCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                config.SetOption(SpiDecoder.CphaOption,
                    CphaCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                config.SetOption(SpiDecoder.BitOrderOption,
                    BitOrderCombo.SelectedIndex == 1 ? "lsb" : "msb");
                // R104 (S17b-03): the polarity and the word size ride the
                // config — the decoder always owned them; the UI door opens.
                config.SetOption(SpiDecoder.CsPolarityOption,
                    SpiCsPolarityCombo.SelectedIndex == 1 ? "high" : "low");
                config.SetOption(SpiDecoder.BitsOption, SpiBitsBox.Text.Trim());
            }
            ModbusRtuDecoder modbusRtu = decoder as ModbusRtuDecoder;
            ModbusAsciiDecoder modbusAscii = decoder as ModbusAsciiDecoder;
            if (modbusRtu != null || modbusAscii != null)
            {
                // The same serial vocabulary as UART — the shared panel feeds
                // baud/bits/parity into the byte engine.
                config.SetOption(ModbusRtuDecoder.BaudOption, BaudBox.Text.Trim());
                config.SetOption(ModbusRtuDecoder.DataBitsOption,
                    (DataBitsCombo.SelectedIndex + 5).ToString(CultureInfo.InvariantCulture));
                config.SetOption(ModbusRtuDecoder.StopBitsOption,
                    (StopBitsCombo.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture));
                string[] modbusParities = { "none", "even", "odd" };
                config.SetOption(ModbusRtuDecoder.ParityOption,
                    modbusParities[Math.Max(0, ParityCombo.SelectedIndex)]);
            }
            LinDecoder lin = decoder as LinDecoder;
            if (lin != null)
            {
                // R87 (S17b4-02): ALL THREE options ride the config now —
                // the decoder always owned them; the UI door opens.
                config.SetOption(LinDecoder.BaudOption, BaudBox.Text.Trim());
                config.SetOption(LinDecoder.LengthOption, LinLengthBox.Text.Trim());
                config.SetOption(LinDecoder.ChecksumOption,
                    LinChecksumCombo.SelectedIndex == 1 ? "enhanced" : "classic");
            }
            OneWireDecoder oneWire = decoder as OneWireDecoder;
            if (oneWire != null)
            {
                config.SetOption(OneWireDecoder.SlotOption, OneWireSlotBox.Text.Trim());
                config.SetOption(OneWireDecoder.ResetOption, OneWireResetBox.Text.Trim());
            }
            CanWireDecoder canWire = decoder as CanWireDecoder;
            if (canWire != null)
            {
                // CAN: the bit rate comes from the serial panel's baud box.
                config.SetOption(CanWireDecoder.BitrateOption, BaudBox.Text.Trim());
            }
            I2sDecoder i2s = decoder as I2sDecoder;
            if (i2s != null)
            {
                config.SetOption(I2sDecoder.FormatOption,
                    I2sFormatCombo.SelectedIndex == 1 ? "left" : "i2s");
                config.SetOption(I2sDecoder.WordBitsOption, I2sBitsBox.Text.Trim());
            }
            ManchesterDecoder manchester = decoder as ManchesterDecoder;
            if (manchester != null)
            {
                config.SetOption(ManchesterDecoder.BitrateOption, BaudBox.Text.Trim());
                config.SetOption(ManchesterDecoder.ConventionOption,
                    ManchesterConventionCombo.SelectedIndex == 1 ? "thomas" : "ieee8023");
                config.SetOption(ManchesterDecoder.StartModeOption,
                    ManchesterStartCombo.SelectedIndex == 1 ? "boundary" : "mid");
            }
            SmbusDecoder smbus = decoder as SmbusDecoder;
            if (smbus != null)
            {
                config.SetOption(SmbusDecoder.PecOption,
                    SmbusPecCheck.IsChecked == true ? "on" : "off");
            }
            ParallelBusDecoder parallel = decoder as ParallelBusDecoder;
            if (parallel != null)
            {
                config.SetOption(ParallelBusDecoder.WidthOption, ParallelWidthBox.Text.Trim());
                config.SetOption(ParallelBusDecoder.EdgeOption, ParallelEdgeCombo.SelectedIndex == 1 ? "falling" : "rising");
                config.SetOption(ParallelBusDecoder.FormatOption, ParallelFormatCombo.SelectedIndex == 1 ? "dec"
                    : (ParallelFormatCombo.SelectedIndex == 2 ? "bin" : "hex"));
                config.SetOption(ParallelBusDecoder.EnableLevelOption, ParallelEnableCombo.SelectedIndex == 1 ? "low" : "high");
            }
            NecIrDecoder necIr = decoder as NecIrDecoder;
            if (necIr != null)
            {
                config.SetOption(NecIrDecoder.ToleranceOption,
                    NecToleranceBox.Text.Trim());
                config.SetOption(NecIrDecoder.ActiveLevelOption,
                    NecActiveLevelCombo.SelectedIndex == 1 ? "high" : "low");
            }
            DmxDecoder dmx = decoder as DmxDecoder;
            if (dmx != null)
            {
                config.SetOption(DmxDecoder.BaudOption, DmxBaudBox.Text.Trim());
            }
            CanFdWireDecoder canFd = decoder as CanFdWireDecoder;
            if (canFd != null)
            {
                // CAN FD: the arbitration and data rates come from the FD
                // panel's two boxes.
                config.SetOption(CanFdWireDecoder.BitrateOption,
                    FdArbBox.Text.Trim());
                config.SetOption(CanFdWireDecoder.DataBitrateOption,
                    FdDataBox.Text.Trim());
            }
            return config;
        }

        /// <summary>Build the explicit pin map for the current decoder type —
        /// one lane combo per role (any lane, any order). Defaults: required
        /// = consecutive lanes from the marker lane (the pre-D-1
        /// convention), optional = unmapped; a selected instance restores
        /// its own mapping.</summary>
        private void RebuildPinMap()
        {
            if (PinMapPanel == null) return;
            _pinMapCombos.Clear();
            PinMapPanel.Children.Clear();
            if (DecoderCombo.SelectedIndex < 0 || DecoderCombo.SelectedIndex >= _decoders.Length)
            {
                UpdateDecodeHint();
                return;
            }
            IDecoder decoder = _decoders[DecoderCombo.SelectedIndex];
            DecoderInstanceCfg inst = _selectedInstance >= 0 && _selectedInstance < _instances.Count
                ? _instances[_selectedInstance] : null;
            int lane = Math.Max(0, LaneCombo.SelectedIndex);
            _pinMapDefaultAnchorLane = lane;
            DecoderPin[] pins = decoder.Pins;
            PinMapPanel.Columns = pins == null || pins.Length < 2 ? 1 : 2;
            var dimBrush = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush;
            if (pins == null || pins.Length == 0)
            {
                PinMapPanel.Children.Add(new TextBlock
                {
                    Text = "(this decoder reads all lanes — no pins to map)",
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = dimBrush
                });
            }
            else
            {
                int offset = 0;
                for (int i = 0; i < pins.Length; i++)
                {
                    string role = pins[i].Role;
                    var combo = new ComboBox
                    {
                        MinWidth = 70,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        ToolTip = role + (pins[i].Required ? " (required)" : " (optional)")
                            + " · map to an active input, or choose — to unmap"
                    };
                    combo.Items.Add("—");   // unmapped
                    for (int l = 0; l < ChannelCatalog.DigitalInputCount; l++)
                    {
                        combo.Items.Add(new ComboBoxItem { Content = ChannelCatalog.DigitalInputName(l) });
                    }
                    int selected = 0;   // "—": an optional pin starts unmapped
                    if (pins[i].Required)
                    {
                        int def = lane + offset;
                        if (def < EffectiveActiveLanes()) selected = def + 1;
                        offset++;
                    }
                    int? stored = inst != null ? inst.Config.LaneOf(role) : (int?)null;
                    if (stored != null && stored.Value >= 0 && stored.Value < ChannelCatalog.DigitalInputCount)
                    {
                        selected = stored.Value + 1;   // the instance's own mapping wins
                    }
                    UpdateLaneChoiceAvailability(combo, 1, false, false);
                    combo.SelectedIndex = selected;
                    combo.SelectionChanged += delegate
                    {
                        if (_remappingDefaultPins) return;
                        UpdateDecodeHint();
                        OnPageSettingChanged(null, null);
                    };   // R123: pins write the instance live (and retitle its tab)
                    _pinMapCombos[role] = combo;
                    // Keep the role, required/optional hint and its selector
                    // together as one equal-width cell when the dock resizes.
                    var card = new Border
                    {
                        Margin = new Thickness(2, 2, 4, 4),
                        Padding = new Thickness(7, 5, 7, 7),
                        CornerRadius = new CornerRadius(4),
                        BorderThickness = new Thickness(1),
                        BorderBrush = TryFindResource("Brush.Border") as Brush,
                        Background = new SolidColorBrush(Color.FromRgb(27, 32, 42)),
                        Child = new StackPanel
                        {
                            Children =
                            {
                                new TextBlock
                                {
                                    Text = role + (pins[i].Required ? "  ·  REQUIRED" : "  ·  optional"),
                                    FontSize = 10.5,
                                    Foreground = dimBrush,
                                    Margin = new Thickness(0, 0, 0, 4)
                                },
                                combo
                            }
                        }
                    };
                    PinMapPanel.Children.Add(card);
                }
            }
            UpdateDecodeHint();
        }

        /// <summary>Cards already name each role and show its current lane.
        /// Keep the footnote short rather than repeating an entire crowded
        /// pin map below the same controls.</summary>
        private void UpdateDecodeHint()
        {
            if (DecodeHint == null) return;
            DecodeHint.Text = "Required roles must use active lanes · — unmaps an optional pin. "
                + "Each decoder instance keeps its own map.";
        }

        /// <summary>D-4 (his Logic-2 catch: «هم چنل صفره، هم I2C SCLه»): every
        /// mapped pin carries its decoder's badge ON the channel — the
        /// whole stack, not just the selected instance (multiple decoders
        /// on one lane join with a space).</summary>
        private void UpdateLaneBadges()
        {
            LaneChart.ClearLaneBadges();
            var perLane = new Dictionary<int, string>();
            foreach (DecoderInstanceCfg inst in _instances)
            {
                if (inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length) continue;
                IDecoder decoder = _decoders[inst.DecoderIndex];
                DecoderPin[] pins = decoder.Pins;
                if (pins == null) continue;
                foreach (DecoderPin pin in pins)
                {
                    int? lane = inst.Config.LaneOf(pin.Role);
                    if (lane == null || lane.Value < 0 || lane.Value >= ChannelCatalog.DigitalInputCount) continue;
                    string tag = decoder.Name + "·" + pin.Role;
                    string existing;
                    perLane[lane.Value] = perLane.TryGetValue(lane.Value, out existing) ? existing + " " + tag : tag;
                }
            }
            foreach (KeyValuePair<int, string> kv in perLane)
            {
                LaneChart.SetLaneBadge(kv.Key, kv.Value);
            }
        }

        /// <summary>Load an instance into the editor (type, pin map,
        /// options). The loading flag keeps OnDecoderChanged from
        /// re-harvesting mid-load.</summary>
        private void LoadEditor(DecoderInstanceCfg inst)
        {
            if (inst == null) return;
            _loadingEditor = true;
            try
            {
                int di = inst.DecoderIndex >= 0 && inst.DecoderIndex < _decoders.Length
                    ? inst.DecoderIndex : 0;
                if (DecoderCombo.SelectedIndex != di) DecoderCombo.SelectedIndex = di;
                RebuildPinMap();   // restores the combos from inst.Config
                ApplyOptionsToPanels(inst.Config);
                if (DecoderWordSpansCheck != null) DecoderWordSpansCheck.IsChecked = inst.ShowWordSpans;
                if (DecoderBitGridCheck != null) DecoderBitGridCheck.IsChecked = inst.ShowBitGrid;
                if (DecoderBitValuesCheck != null) DecoderBitValuesCheck.IsChecked = inst.ShowBitValues;
            }
            finally
            {
                _loadingEditor = false;
            }
            PaintDecoderTabs();
            RefreshDecoderGuideSupport(inst);
            // R123: the page carries its decoder's own title (the same
            // words as its tab — one decoder, one page, one heading).
            if (DecoderEditor != null && _selectedInstance >= 0 && _selectedInstance < _instances.Count)
            {
                DecoderEditor.Header = InstanceTabTitle(_instances[_selectedInstance]);
            }
        }

        /// <summary>An instance's stored options back onto the panels (the
        /// LoadEditor half; every key optional — a missing key keeps the
        /// panel's current value).</summary>
        private void ApplyOptionsToPanels(DecoderConfig config)
        {
            if (config == null) return;
            // The shared box represents two different option names. Never
            // harvest the previous tab's baud into CAN/Manchester bitrate.
            int decoderIndex = DecoderCombo.SelectedIndex;
            string rateKey = decoderIndex >= 0 && decoderIndex < _decoders.Length
                && (_decoders[decoderIndex] is CanWireDecoder
                    || _decoders[decoderIndex] is ManchesterDecoder)
                ? "bitrate" : UartDecoder.BaudOption;
            BaudBox.Text = config.Option(rateKey,
                rateKey == "bitrate" ? (_decoders[decoderIndex] is CanWireDecoder
                    ? "125000" : "100000") : (decoderIndex >= 0 && decoderIndex < _decoders.Length
                    && _decoders[decoderIndex] is LinDecoder
                    ? LinDecoder.BaudAuto : "9600"));
            // R87 (S17b4-02): the LIN options restore (a missing key keeps
            // the panel's current value — the LoadEditor law).
            OneWireSlotBox.Text = config.Option(OneWireDecoder.SlotOption, OneWireSlotBox.Text);
            OneWireResetBox.Text = config.Option(OneWireDecoder.ResetOption, OneWireResetBox.Text);
            LinLengthBox.Text = config.Option(LinDecoder.LengthOption, LinLengthBox.Text);
            string linChecksum = config.Option(LinDecoder.ChecksumOption, "classic");
            LinChecksumCombo.SelectedIndex = linChecksum == "enhanced" ? 1 : 0;
            int dataBits;
            if (int.TryParse(config.Option(UartDecoder.DataBitsOption, "8"), out dataBits)
                && dataBits >= 5 && dataBits <= 8)
            {
                DataBitsCombo.SelectedIndex = dataBits - 5;
            }
            int stopBits;
            if (int.TryParse(config.Option(UartDecoder.StopBitsOption, "1"), out stopBits)
                && stopBits >= 1 && stopBits <= 2)
            {
                StopBitsCombo.SelectedIndex = stopBits - 1;
            }
            string parity = config.Option(UartDecoder.ParityOption, "none");
            ParityCombo.SelectedIndex = parity == "even" ? 1 : (parity == "odd" ? 2 : 0);
            int cpol;
            if (int.TryParse(config.Option(SpiDecoder.CpolOption, "0"), out cpol))
            {
                CpolCombo.SelectedIndex = Math.Min(1, Math.Max(0, cpol));
            }
            int cpha;
            if (int.TryParse(config.Option(SpiDecoder.CphaOption, "0"), out cpha))
            {
                CphaCombo.SelectedIndex = Math.Min(1, Math.Max(0, cpha));
            }
            BitOrderCombo.SelectedIndex =
                config.Option(SpiDecoder.BitOrderOption, "msb") == "lsb" ? 1 : 0;
            SpiCsPolarityCombo.SelectedIndex =
                config.Option(SpiDecoder.CsPolarityOption, "low") == "high" ? 1 : 0;
            SpiBitsBox.Text = config.Option(SpiDecoder.BitsOption, SpiBitsBox.Text);
            I2sFormatCombo.SelectedIndex =
                config.Option(I2sDecoder.FormatOption, "i2s") == "left" ? 1 : 0;
            I2sBitsBox.Text = config.Option(I2sDecoder.WordBitsOption, I2sBitsBox.Text);
            ManchesterConventionCombo.SelectedIndex =
                config.Option(ManchesterDecoder.ConventionOption, "ieee8023") == "thomas" ? 1 : 0;
            ManchesterStartCombo.SelectedIndex =
                config.Option(ManchesterDecoder.StartModeOption, "mid") == "boundary" ? 1 : 0;
            SmbusPecCheck.IsChecked = config.Option(SmbusDecoder.PecOption, "off") == "on";
            NecToleranceBox.Text = config.Option(NecIrDecoder.ToleranceOption, NecToleranceBox.Text);
            NecActiveLevelCombo.SelectedIndex =
                config.Option(NecIrDecoder.ActiveLevelOption, "low") == "high" ? 1 : 0;
            ParallelWidthBox.Text = config.Option(ParallelBusDecoder.WidthOption, ParallelWidthBox.Text);
            ParallelEdgeCombo.SelectedIndex = config.Option(ParallelBusDecoder.EdgeOption, "rising") == "falling" ? 1 : 0;
            string parallelFormat = config.Option(ParallelBusDecoder.FormatOption, "hex");
            ParallelFormatCombo.SelectedIndex = parallelFormat == "dec" ? 1 : (parallelFormat == "bin" ? 2 : 0);
            ParallelEnableCombo.SelectedIndex = config.Option(ParallelBusDecoder.EnableLevelOption, "high") == "low" ? 1 : 0;
            DmxBaudBox.Text = config.Option(DmxDecoder.BaudOption, DmxBaudBox.Text);
            FdArbBox.Text = config.Option(CanFdWireDecoder.BitrateOption, FdArbBox.Text);
            FdDataBox.Text = config.Option(CanFdWireDecoder.DataBitrateOption, FdDataBox.Text);
        }

        /// <summary>R123: an instance's tab title — the decoder name
        /// and its mapped lanes, short ("I2C D2/D3"). Titles follow the
        /// instance: every rebuild re-reads type + pins from the
        /// config itself (the full role map rides the tooltip).</summary>
        private string InstanceTabTitle(DecoderInstanceCfg inst)
        {
            IDecoder d = inst.DecoderIndex >= 0 && inst.DecoderIndex < _decoders.Length
                ? _decoders[inst.DecoderIndex] : null;
            var sb = new StringBuilder();
            sb.Append(d == null ? "?" : d.Name);
            if (d != null && d.Pins != null)
            {
                bool any = false;
                foreach (DecoderPin pin in d.Pins)
                {
                    int? lane = inst.Config.LaneOf(pin.Role);
                    if (lane == null) continue;
                    sb.Append(any ? "/" : " ").Append('D')
                        .Append(lane.Value.ToString(CultureInfo.InvariantCulture));
                    any = true;
                }
            }
            return sb.ToString();
        }

        /// <summary>R123: the tab tooltip — the full one-line role map
        /// (the retired chip list's line, living on).</summary>
        private string InstanceTooltip(DecoderInstanceCfg inst)
        {
            IDecoder d = inst.DecoderIndex >= 0 && inst.DecoderIndex < _decoders.Length
                ? _decoders[inst.DecoderIndex] : null;
            var sb = new StringBuilder();
            sb.Append(d == null ? "?" : d.Name);
            if (d != null && d.Pins != null)
            {
                sb.Append(" \u2014 ");
                bool any = false;
                foreach (DecoderPin pin in d.Pins)
                {
                    int? lane = inst.Config.LaneOf(pin.Role);
                    if (lane == null) continue;
                    if (any) sb.Append(' ');
                    sb.Append(pin.Role).Append("=D")
                        .Append(lane.Value.ToString(CultureInfo.InvariantCulture));
                    any = true;
                }
                if (!any) sb.Append("no pins mapped");
            }
            return sb.ToString();
        }

        /// <summary>R123: rebuild the tab strip — one underline tab per
        /// instance, the scope's CH 1-4/TRIGGER idiom (bold + the
        /// accent underline on the selected page), chipped with the
        /// instance's palette color (the same color as its chart
        /// lanes). Rebuilt whenever an instance's state may have moved.</summary>
        private void RebuildDecoderTabs()
        {
            if (DecoderTabs == null) return;
            DecoderTabs.Children.Clear();
            _tabBorders.Clear();
            _tabButtons.Clear();
            for (int i = 0; i < _instances.Count; i++)
            {
                int idx = i;
                var chip = new Rectangle
                {
                    Width = 8,
                    Height = 8,
                    Fill = new SolidColorBrush(InstancePalette[i % InstancePalette.Length]),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                var label = new TextBlock
                {
                    Text = InstanceTabTitle(_instances[i]),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(chip);
                content.Children.Add(label);
                var button = new Button
                {
                    Content = content,
                    MinHeight = 26,
                    Padding = new Thickness(6, 0, 8, 0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    ToolTip = InstanceTooltip(_instances[i])
                };
                button.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
                button.Click += delegate { SelectDecoderPage(idx); };
                var border = new Border
                {
                    BorderThickness = new Thickness(0, 0, 0, 2),
                    BorderBrush = Brushes.Transparent,
                    Margin = new Thickness(0, 4, 4, 4),
                    Child = button
                };
                _tabBorders.Add(border);
                _tabButtons.Add(button);
                DecoderTabs.Children.Add(border);
            }
            PaintDecoderTabs();
            RefreshGateInstanceChoices();
        }

        /// <summary>R123: the selected tab's paint (the scope's
        /// SelectOptionsTab idiom verbatim: bold + accent underline).</summary>
        private void PaintDecoderTabs()
        {
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                _tabButtons[i].FontWeight = i == _selectedInstance
                    ? FontWeights.Bold : FontWeights.Normal;
                _tabBorders[i].BorderBrush = i == _selectedInstance
                    ? (Brush)TabAccentBrush : Brushes.Transparent;
            }
        }

        /// <summary>R123: click a tab = view that decoder's page. The
        /// outgoing page's edits are harvested into ITS instance first
        /// (set once, they stay set); the incoming instance's stored
        /// type/pins/options then paint verbatim — nothing is ever
        /// asked again from scratch (his correction of R117).</summary>
        private void SelectDecoderPage(int idx, bool scheduleDecode = true)
        {
            if (idx < 0 || idx >= _instances.Count) return;
            if (idx == _selectedInstance)
            {
                PaintDecoderTabs();
                RefreshPageSummary();
                return;
            }
            HarvestEditor();   // the editor's current state belongs to the OUTGOING page
            _selectedInstance = idx;
            LoadEditor(_instances[idx]);
            UpdateLaneBadges();   // D-4: the stack's mapping moved
            RefreshPageSummary();
            if (scheduleDecode) ScheduleAutoDecode();   // D-3: the new page's pins/options ride the next decode
        }

        private void OnAddDecoder(object sender, RoutedEventArgs e)
        {
            HarvestEditor();
            DecoderInstanceCfg inst = new DecoderInstanceCfg();
            if (_selectedInstance >= 0 && _selectedInstance < _instances.Count)
            {
                DecoderInstanceCfg src = _instances[_selectedInstance];
                inst.DecoderIndex = src.DecoderIndex;
                inst.Config = SnapshotDecoderConfig(src.Config);
                inst.ShowWordSpans = src.ShowWordSpans;
                inst.ShowBitGrid = src.ShowBitGrid;
                inst.ShowBitValues = src.ShowBitValues;
            }
            _instances.Add(inst);
            _selectedInstance = _instances.Count - 1;
            RebuildDecoderTabs();   // R123: the new decoder's page joins the strip (selected)
            LoadEditor(inst);
            UpdateLaneBadges();
            DecoderSettingsExpander.IsExpanded = true;
            ApplyDecoderGuideOptions();
            RefreshPageSummary();
            HintText.Text = "Decoder " + _instances.Count.ToString(CultureInfo.InvariantCulture)
                + " \u2014 its page is open below: set its type, pins and options there (they stay set on its page).";
            ScheduleAutoDecode();
        }

        private void OnRemoveDecoder(object sender, RoutedEventArgs e)
        {
            if (_selectedInstance < 0 || _selectedInstance >= _instances.Count) return;
            if (_liveRunning && _gateStart != null)
            {
                FailDecodedGate("Selected decoder stack changed during the decoded scan. Restart Live.");
                return;
            }
            if (_boardCaptureBusy && _finiteGateArmed)
            {
                _boardCaptureCancel = true;
                HintText.Text = "Decoded finite Capture cancelled: decoder removed during acquisition.";
                return;
            }
            _instances.RemoveAt(_selectedInstance);
            if (_instances.Count == 0)
            {
                _instances.Add(new DecoderInstanceCfg());   // the stack never goes empty
            }
            _selectedInstance = Math.Min(_selectedInstance, _instances.Count - 1);
            // R123: the dead page leaves the strip; the neighbor's page
            // takes the editor — its stored settings paint as they are.
            RebuildDecoderTabs();
            LoadEditor(_instances[_selectedInstance]);
            LaneChart.ClearDecoderBands(); // instance indices changed; rebuild before showing any old bands
            ApplyDecoderGuideOptions();
            UpdateLaneBadges();
            RefreshPageSummary();
            HintText.Text = "Decoder removed \u2014 "
                + _instances.Count.ToString(CultureInfo.InvariantCulture) + " left in the stack.";
            ScheduleAutoDecode();
        }

        // ==================================================================
        // R123: the selected page's own summary — its pins, its status,
        // the edge ledger of its own lanes (the retired per-decoder
        // window's content at the foot of its page). The rows
        // themselves stay in the combined table (the src column names
        // the decoder; clicking a row zooms the chart — R80 untouched).
        // ==================================================================

        private void RefreshPageSummary()
        {
            if (PageSummaryText == null) return;
            DecoderInstanceCfg inst = _selectedInstance >= 0 && _selectedInstance < _instances.Count
                ? _instances[_selectedInstance] : null;
            if (inst == null)
            {
                PageSummaryText.Text = "\u2014";
                return;
            }
            IDecoder decoder = (inst.DecoderIndex >= 0 && inst.DecoderIndex < _decoders.Length)
                ? _decoders[inst.DecoderIndex] : null;
            string name = decoder != null ? decoder.Name
                : ("decoder #" + (_selectedInstance + 1).ToString(CultureInfo.InvariantCulture));
            var sb = new StringBuilder();
            sb.Append(name);
            if (decoder != null && decoder.Pins != null)
            {
                bool first = true;
                foreach (DecoderPin pin in decoder.Pins)
                {
                    int? lane = inst.Config.LaneOf(pin.Role);
                    sb.Append(first ? " \u2014 " : " \u00b7 ");
                    sb.Append(pin.Role).Append('=')
                        .Append(lane != null ? LaneChart.LaneDisplayName(lane.Value) : "\u2014");
                    first = false;
                }
            }
            DecoderResult res = inst.LastResult;
            // A page header must not call the previous frozen record's rows
            // or the previous editor settings this capture's measurements.
            // Live uses its own snapshot, not the frozen _capture reference.
            if (res != null && ((!_liveRunning && !object.ReferenceEquals(inst.LastResultCapture, _capture))
                || !object.ReferenceEquals(inst.LastResultDecoder, decoder)
                || !SameDecodeOptions(inst.Config, inst.LastResultConfig))) res = null;
            if (_capture == null && !_liveRunning)
            {
                sb.Append(" \u00b7 no capture yet \u2014 decodes on the first capture (always on).");
            }
            else if (res == null)
            {
                sb.Append(" \u00b7 no result \u2014 the decoder threw or has not run on this capture (see the analyzer summary).");
            }
            else if (res.Error != null)
            {
                sb.Append(" \u00b7 refused: ").Append(res.Error);
            }
            else
            {
                sb.Append(" \u00b7 ")
                    .Append(res.Rows.Count.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" rows");
                if (res.Rows.Count > 0)
                {
                    sb.Append(" \u00b7 span ")
                        .Append(res.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture))
                        .Append(" .. ")
                        .Append(res.Rows[res.Rows.Count - 1].EndSeconds.ToString("F6", CultureInfo.InvariantCulture))
                        .Append(" s");
                }
                // Activity may intentionally scan only the first 250k samples;
                // the edge cache below, in contrast, covers the entire record.
                if (decoder is ActivityDecoder && !_liveRunning && _capture != null
                    && _capture.SampleCount > 250000)
                    sb.Append(" · Activity span: first 250,000 samples; edge counts: entire record");
                // its measurements: the edge ledger of its own pins
                if (decoder != null && decoder.Pins != null)
                {
                    bool firstEdge = true;
                    foreach (DecoderPin pin in decoder.Pins)
                    {
                        int? lane = inst.Config.LaneOf(pin.Role);
                        if (lane == null) continue;
                        sb.Append(firstEdge ? " \u00b7 edges: " : ", ")
                            .Append(LaneChart.LaneDisplayName(lane.Value)).Append(' ');
                        if (lane.Value < 0 || lane.Value >= (_liveRunning ? _liveLaneExtent : _capture.LaneCount)
                            || lane.Value >= EffectiveActiveLanes() || !_laneOn[lane.Value])
                            sb.Append("off");
                        else if (_liveRunning)
                            sb.Append("Live (see live edge ledger)");
                        else
                            sb.Append(LaneEdges(lane.Value).Count.ToString("N0", CultureInfo.InvariantCulture));
                        firstEdge = false;
                    }
                }
                if (res.Warnings != null && res.Warnings.Count > 0)
                {
                    // Warnings are already retained, deduplicated and
                    // scrollable in the explicit notes drawer. Do not repeat
                    // the entire SPI dissertation in this narrow page header.
                    sb.Append(" \u00b7 \u26a0 ")
                        .Append(res.Warnings.Count.ToString(CultureInfo.InvariantCulture))
                        .Append(" diagnostics (open Notes above)");
                }
            }
            PageSummaryText.Text = sb.ToString();
        }

        /// <summary>A demo preset's explicit pin wiring: the optional roles
        /// start UNMAPPED now, so the demos that need them set them here
        /// (after the decoder selection built the map).</summary>
        private void MapDemoPin(string role, int lane)
        {
            ComboBox combo;
            if (_pinMapCombos.TryGetValue(role, out combo) && combo != null
                && lane >= 0 && lane < ChannelCatalog.DigitalInputCount)
            {
                combo.SelectedIndex = lane + 1;   // index 0 = "—"
            }
        }

        // ==================================================================
        // R80 (stage 7.4): filter + table<->chart sync + export
        // ==================================================================

        private void RebuildDecodeTable()
        {
            _rebuildingTable = true;
            _visibleRows.Clear();
            _visibleSources.Clear();
            string filter = DecodeFilterBox != null ? DecodeFilterBox.Text : "";
            filter = (filter ?? "").Trim();
            const int tableCap = 5000;   // display cap only — export ignores it
            var items = new List<DecodeRowItem>(Math.Min(tableCap + 1, _decodeRows.Count));
            // One matching pass counts all retained rows while only the first
            // tableCap matching items are materialised on the UI thread.
            int matched = 0;
            for (int rowIndex = 0; rowIndex < _decodeRows.Count; rowIndex++)
            {
                DecoderRow row = _decodeRows[rowIndex];
                if (filter.Length > 0 && !RowMatches(row, filter)) continue;
                matched++;
                if (_visibleRows.Count >= tableCap) continue;
                _visibleRows.Add(row);
                _visibleSources.Add(rowIndex < _rowSources.Count ? _rowSources[rowIndex] : "");
                items.Add(new DecodeRowItem(
                    row.StartSeconds.ToString("F9", CultureInfo.InvariantCulture),
                    row.EndSeconds.ToString("F9", CultureInfo.InvariantCulture),
                    (row.EndSeconds - row.StartSeconds).ToString("F9", CultureInfo.InvariantCulture),
                    row.Kind,
                    // Every row here came from host DecodePlanned, regardless
                    // of which board source the user requested.
                    (rowIndex < _rowSources.Count ? _rowSources[rowIndex] : "")
                        + " \u00b7 " + _decodeSourceActual,
                    row.Text));
            }
            if (matched > _visibleRows.Count)
            {
                items.Add(new DecodeRowItem("…", "…", "…", "…", "…",
                    "… and " + (matched - _visibleRows.Count).ToString("N0", CultureInfo.InvariantCulture)
                    + " more matching retained rows (Export includes all retained rows)"));
            }
            DecodeList.ItemsSource = items;
            DecodeCountText.Text = filter.Length == 0
                ? _decodeRows.Count.ToString("N0", CultureInfo.InvariantCulture) + " rows"
                : _visibleRows.Count.ToString("N0", CultureInfo.InvariantCulture)
                  + " of " + matched.ToString("N0", CultureInfo.InvariantCulture) + " matching · "
                  + _decodeRows.Count.ToString("N0", CultureInfo.InvariantCulture) + " total";
            _rebuildingTable = false;
        }

        private static bool RowMatches(DecoderRow row, string filter)
        {
            return row.Kind.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------
        // R118 (E2.5 UI): pattern search + auto-detect adoption.
        // ------------------------------------------------------------------
        private void OnPatternKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                FindPattern();
            }
        }

        private void OnFindPattern(object sender, RoutedEventArgs e)
        {
            FindPattern();
        }

        // Preserve the existing printable-text fallback, but do not silently
        // turn a hex-looking expression with a bare/nested prefix into a
        // shorter byte pattern (or reinterpret it as a literal).
        private static bool IsHexLikeSearch(string text)
        {
            foreach (char c in text)
            {
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')
                    || (c >= 'A' && c <= 'F') || c == 'x' || c == 'X'
                    || c == ' ' || c == ',' || c == ';' || c == '\t' || c == '\r' || c == '\n')
                    continue;
                return false;
            }
            return true;
        }

        /// <summary>R657: the one parser both the manual search and the
        /// continuous re-run go through. It used to be inline in
        /// FindPattern, which is why nothing else could re-run a search
        /// without duplicating the hex/printable-text fallback -- and a
        /// second copy of THAT would have been free to disagree about what
        /// the user typed.</summary>
        private static bool TryParseSearchPattern(string text,
            out ProtocolPattern pattern, out string error)
        {
            pattern = null;
            error = null;
            try
            {
                pattern = ProtocolPattern.Parse(text);
                return true;
            }
            catch (ArgumentException parseError)
            {
                if (parseError is ProtocolPattern.InvalidHexPrefixException && IsHexLikeSearch(text))
                {
                    error = "bad hex pattern: " + parseError.Message;
                    return false;
                }
                // Not hex — accept literal text ("ENF") when printable.
                bool printable = true;
                foreach (char c in text)
                {
                    if (c < 0x20 || c > 0x7E) { printable = false; break; }
                }
                if (!printable)
                {
                    error = "bad pattern — hex (48 69) or text (Hi)";
                    return false;
                }
                try
                {
                    pattern = ProtocolPattern.Text(text);
                    return true;
                }
                catch (ArgumentException ex)
                {
                    error = "bad pattern: " + ex.Message;
                    return false;
                }
            }
        }

        private void FindPattern()
        {
            if (_events == null)
            {
                SearchStatus.Text = "decode first";
                return;
            }
            string text = PatternBox.Text.Trim();
            if (text.Length == 0)
            {
                ClearPatternSearch();
                SearchStatus.Text = "";
                return;
            }
            if (text == _patternLiveText && _patternMatches.Count > 0)
            {
                JumpToNextPatternMatch();
                return;
            }
            ProtocolPattern pattern;
            string error;
            if (!TryParseSearchPattern(text, out pattern, out error))
            {
                ClearPatternSearch();
                SearchStatus.Text = error;
                return;
            }
            try { _patternMatches = ProtocolMatcher.Find(_events, pattern); }
            catch (Exception ex)
            {
                ClearPatternSearch();
                SearchStatus.Text = "search failed: " + ex.Message;
                return;
            }
            // R657: arm the continuous re-run only once the text has
            // actually parsed and run. Text sitting in the box that was
            // never searched must not start answering on its own.
            _patternLiveText = text;
            _patternMatchIndex = -1;
            _patternAnchorSeconds = double.NaN;
            if (_patternMatches.Count == 0)
            {
                SearchStatus.Text = "0 matches";
                return;
            }
            JumpToNextPatternMatch();
        }

        /// <summary>R657: forget the search completely -- result, position
        /// and the armed text. Used when the box is emptied or the pattern
        /// stops parsing, so a dead search cannot keep re-running.</summary>
        private void ClearPatternSearch()
        {
            _patternMatches.Clear();
            _patternMatchIndex = -1;
            _patternLiveText = string.Empty;
            _patternAnchorSeconds = double.NaN;
        }

        /// <summary>R657 (R-05): re-run the armed pattern against the event
        /// database that was just rebuilt, and put the user back on the SAME
        /// match rather than on the same INDEX. A live ring discards its
        /// oldest samples, so match #4 of 17 is not match #4 of 19 one pass
        /// later -- keeping the index would slide the user quietly across
        /// the record. The anchor is the match's position in seconds; when
        /// the record no longer contains it, the status says so instead of
        /// landing on a neighbour under the same number.</summary>
        private void ReapplyPatternSearch()
        {
            double anchor = _patternAnchorSeconds;
            _patternMatches.Clear();
            _patternMatchIndex = -1;
            if (_events == null || _patternLiveText.Length == 0)
            {
                _patternAnchorSeconds = double.NaN;
                if (SearchStatus != null) SearchStatus.Text = "";
                return;
            }
            ProtocolPattern pattern;
            string error;
            if (!TryParseSearchPattern(_patternLiveText, out pattern, out error))
            {
                ClearPatternSearch();
                if (SearchStatus != null) SearchStatus.Text = error;
                return;
            }
            try { _patternMatches = ProtocolMatcher.Find(_events, pattern); }
            catch (Exception ex)
            {
                ClearPatternSearch();
                if (SearchStatus != null) SearchStatus.Text = "search failed: " + ex.Message;
                return;
            }
            if (SearchStatus == null) return;
            if (_patternMatches.Count == 0)
            {
                _patternAnchorSeconds = double.NaN;
                SearchStatus.Text = "0 matches";
                return;
            }
            if (double.IsNaN(anchor))
            {
                // Armed and re-run, but the user was not parked on anything.
                SearchStatus.Text = _patternMatches.Count.ToString(CultureInfo.InvariantCulture)
                    + " matches";
                return;
            }
            int found = IndexOfMatchAt(anchor);
            if (found < 0)
            {
                // The match the user was standing on is gone -- retention
                // passed it, or this pass decoded it differently. Saying
                // "4/19" here would be a different event under the old
                // number, which is the failure this anchor exists to stop.
                _patternAnchorSeconds = double.NaN;
                SearchStatus.Text = "\u27f2 MATCH LOST \u00b7 "
                    + _patternMatches.Count.ToString(CultureInfo.InvariantCulture)
                    + " matches \u00b7 Find again";
                return;
            }
            _patternMatchIndex = found;
            ReportPatternMatch(found);
        }

        /// <summary>R657: the index of the match at this record position, or
        /// -1. Same tolerance the row selection uses.</summary>
        private int IndexOfMatchAt(double seconds)
        {
            for (int i = 0; i < _patternMatches.Count; i++)
            {
                if (Math.Abs(_patternMatches[i].StartSeconds - seconds) < 1e-12) return i;
            }
            return -1;
        }

        private void JumpToNextPatternMatch()
        {
            if (_patternMatches.Count == 0) return;
            _patternMatchIndex = (_patternMatchIndex + 1) % _patternMatches.Count;
            ReportPatternMatch(_patternMatchIndex);
        }

        /// <summary>R657: select the row that starts this match and say
        /// where the user now is. Two things are deliberate.
        ///
        /// First, the match's position in SECONDS becomes the anchor, so
        /// the next decode pass can put the user back on this same event
        /// instead of on whatever ends up at this index.
        ///
        /// Second, it reports when the match has NO ROW ON SCREEN. The old
        /// loop searched _visibleRows, and on failure simply fell out and
        /// printed the position anyway -- leaving the previous selection
        /// highlighted under a confident "4/17 @ 0.012345 s". That is not a
        /// rare case: _visibleRows is whatever survives the decode-table
        /// filter box, and it stops at a 5000-row display cap, so a long
        /// capture or any typed filter can hide the very row being pointed
        /// at. The match is real and the time is real; what was false was
        /// the implication that the highlighted row is the one.</summary>
        private void ReportPatternMatch(int index)
        {
            ProtocolMatch match = _patternMatches[index];
            _patternAnchorSeconds = match.StartSeconds;
            // Same contract as the timeline click: select the row that
            // starts the match (the existing handler zooms the chart).
            bool onScreen = false;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (Math.Abs(_visibleRows[i].StartSeconds - match.StartSeconds) < 1e-12)
                {
                    DecodeList.SelectedIndex = i;
                    DecodeList.ScrollIntoView(DecodeList.Items[i]);
                    onScreen = true;
                    break;
                }
            }
            if (!onScreen)
            {
                double pad = Math.Max(0.000001, match.EndSeconds - match.StartSeconds);
                LaneChart.SetViewWindow(Math.Max(0, match.StartSeconds - pad),
                    match.EndSeconds + pad, false);
            }
            // R660 (B-8): a search hit says WHERE the rows it searched
            // were decoded. ProtocolMatcher.Find runs here over decoded
            // EVENTS, so the entry-versus-level question R657 settled
            // for the raw-lane search does not arise -- a row is already
            // an event -- and null says exactly that rather than making
            // this call site claim one of two answers to a question it
            // never asked. What does matter is the source: the same hit
            // means something different when the rows behind it were
            // decoded on the board, and until now nothing said which.
            SearchStatus.Text = (index + 1).ToString(CultureInfo.InvariantCulture)
                + "/" + _patternMatches.Count.ToString(CultureInfo.InvariantCulture) + " @ "
                + match.StartSeconds.ToString("F9", CultureInfo.InvariantCulture) + " s"
                + (match.Lane.HasValue
                    ? " D" + match.Lane.Value.ToString(CultureInfo.InvariantCulture)
                    : "")
                + " \u00b7 " + DecodeSourceArbiter.DescribeReading(
                    DecodeSourceArbiter.ReadingKind.Search, _decodeDecision,
                    null)
                + (onScreen ? "" : " \u00b7 (no row on screen \u2014 clear the table filter)");
        }

        // ==================================================================
        // R180 (L9): the .enfla session — the round trip the LA lacked
        // ==================================================================
        private LaSessionDocument BuildLaSessionDocument(string name)
        {
            // Even when provenance is unknown, retain the exact loaded words.
            // A later display filter must not replace the stored input array.
            bool haveInput = _rawWords != null && _rawWords.Length == _capture.SampleCount;
            return new LaSessionDocument
            {
                Name = name,
                AppTag = Enf.OcsFFT.Core.BuildInfo.Tag,
                CreatedUtc = _loadedSessionCreatedUtc ?? DateTime.UtcNow,
                SampleRateHz = _capture.SampleRateHz,
                LaneCount = _capture.LaneCount,
                Words = haveInput ? _rawWords : _capture.Words,
                WordsAreUnfiltered = haveInput && _rawRecordIsUnfiltered,
                SegmentStarts = LogicFilter.BuildSeamIndexArray(_capture.SampleCount,
                    _capture.SegmentLength, _capture.SegmentOffset, _capture.SegmentStarts),
                Config = CollectSessionConfig()
            };
        }

        private void OnSaveLaSession(object sender, RoutedEventArgs e)
        {
            // Live paints its ring separately from the last frozen _capture.
            // Saving while it runs would silently write the previous record.
            if (_liveRunning || _boardCaptureBusy || _liveBoardOpening)
            {
                HintText.Text = "Stop Live and wait for any board capture/connection before saving a session.";
                return;
            }
            if (_capture == null)
            {
                HintText.Text = "Session save: capture something first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the LA session",
                Filter = "ENF LA session (*.enfla)|*.enfla|All files|*.*",
                FileName = "la-session.enfla"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                LaSessionDocument document = BuildLaSessionDocument(
                    System.IO.Path.GetFileNameWithoutExtension(dialog.FileName));
                LaSessionFile.Save(dialog.FileName, document);
                HintText.Text = "Session saved — " + System.IO.Path.GetFileName(dialog.FileName)
                    + " (" + document.Words.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + (document.WordsAreUnfiltered ? " unfiltered input samples" : " displayed/unknown-origin samples")
                    + ", " + document.SegmentStarts.Length.ToString(CultureInfo.InvariantCulture)
                    + " gap boundary/boundaries + decoder/filter setup). Missing durations are unknown.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the session",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnOpenLaSession(object sender, RoutedEventArgs e)
        {
            if (_liveRunning || _boardCaptureBusy || _liveBoardOpening)
            {
                HintText.Text = "Stop Live and wait for any board capture/connection before opening a session.";
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open an LA session",
                Filter = "ENF LA session (*.enfla)|*.enfla|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            LaSessionDocument document;
            try
            {
                document = LaSessionFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot open the session",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try { ApplyLaSessionDocument(document, System.IO.Path.GetFileName(dialog.FileName)); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot open the session",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>R159: ONE apply path for a session document — the Open
        /// session dialog and the automatic resume both land here, so a
        /// restored capture is exactly a loaded one.</summary>
        private void ApplyLaSessionDocument(LaSessionDocument document, string source)
        {
            // Validate untrusted header scalars before touching the old document.
            if (document != null && document.Config != null)
            {
                int count = Dicts.AsInt(document.Config, "instance.count", 0);
                if (count < 0 || count > 128)
                    throw new InvalidDataException("LA session decoder instance count must be 0..128.");
            }
            if (_finiteGateScanBusy)
            {
                ++_finiteGateScanGeneration;
                if (_finiteGateScanCancellation != null) _finiteGateScanCancellation.Cancel();
                _finiteGateArmed = false;
                // F-31: a half-armed overlay must not outlive the session
                // that put it up — disarm before the capture is torn down.
                if (LaneChart != null) LaneChart.SetDecodedGateOverlay(null, null, 0, null);
            }
            if (_autoDecodeTimer != null) _autoDecodeTimer.Stop();
            _liveRecord = null;
            _capture = null;
            _rawWords = null;
            _rawRecordIsUnfiltered = false;
            _loadedSessionConfig = document.Config != null
                ? new Dictionary<string, object>(document.Config) : new Dictionary<string, object>();
            _loadedSessionCreatedUtc = document.CreatedUtc;
            _loadedUnavailableAnchor = null;
            _restoringSession = true;
            try
            {
                // The declared lane count is authoritative even when a lane is
                // constantly low. It limits the board profile, never widens it;
                // Capture/Live reset this display-only limit to board capabilities.
                _offlineCaptureLaneCount = Math.Min(ChannelCatalog.DigitalInputCount, document.LaneCount);
                SyncHardwareLaCapabilities();
                // Do not mask the stored word array to the currently connected
                // hardware: offline lanes may become visible again on another
                // board. Visibility and lane count govern the display, not data
                // destruction. Restore the saved filter controls silently.
                ApplyLaneSessionConfig(document.Config, document.WordsAreUnfiltered);
                _rawSegmentLength = 0;
                _rawSegmentOffset = 0;
                _rawSegmentStarts = document.SegmentStarts == null
                    ? new int[0] : (int[])document.SegmentStarts.Clone();
                _rawStartSample = 0;   // R647 (B05): a replayed file does not know where it sat in an acquisition
                _rawElapsedStartSample = null;
                _rawSegmentGaps = null;   // R667 (B05): nor how long its seams were
                _pendingTriggerMarkerSec = null;
                _pendingTriggerMarkerLabel = null;
                _deferAutoDecodeOnce = true;
                PublishCapture(document.Words, document.Words.Length, source,
                    document.SampleRateHz, document.LaneCount, document.WordsAreUnfiltered);
                ApplySessionConfig(document.Config);
            }
            finally { _restoringSession = false; }
            if (_autoDecodeTimer != null) _autoDecodeTimer.Stop();
            int effLanes = EffectiveActiveLanes();
            HintText.Text = "Session loaded — " + source
                + " (" + document.Words.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + document.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz, " + document.LaneCount.ToString(CultureInfo.InvariantCulture) + " stored lanes / "
                + effLanes.ToString(CultureInfo.InvariantCulture) + " available here, "
                + _rawSegmentStarts.Length.ToString(CultureInfo.InvariantCulture) + " gap boundary/boundaries"
                + (document.WordsAreUnfiltered ? ", unfiltered input retained" : ", original input unavailable/unknown")
                + "). New capture settings are unchanged; decode runs on demand.";
        }

        private void ApplyLaneSessionConfig(Dictionary<string, object> config, bool unfiltered)
        {
            if (config == null) config = new Dictionary<string, object>();
            _laneSetupSilent = true;
            try
            {
                int limit = EffectiveActiveLanes();
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    string prefix = "lane." + lane.ToString(CultureInfo.InvariantCulture) + ".";
                    _laneMinSamples[lane] = 0; // no stale width if an old or malformed setting is loaded
                    object value;
                    if (_laneEnable[lane] != null && lane < limit
                        && config.TryGetValue(prefix + "enabled", out value) && value is bool)
                    {
                        _laneEnable[lane].IsChecked = (bool)value;
                    }
                    if (_laneFilter[lane] != null)
                    {
                        // Legacy sessions contain displayed/unknown words. Do
                        // not silently filter them a second time, or inherit a
                        // width from the capture that was on screen before.
                        _laneFilter[lane].Text = unfiltered
                            && config.TryGetValue(prefix + "filter_us", out value) && value is string
                            ? (string)value : "0";
                    }
                }
            }
            finally
            {
                _laneSetupSilent = false;
            }
        }

        /// <summary>The decoder + options UI state, as opaque scalars (the
        /// SessionDocument.Config contract — Core carries, this window
        /// interprets; unknown keys survive round-trips).</summary>
        private Dictionary<string, object> CollectSessionConfig()
        {
            // Start from the original opaque settings so unavailable lanes and
            // future-version keys survive a read/save on this narrower board.
            var config = _loadedSessionConfig != null
                ? new Dictionary<string, object>(_loadedSessionConfig) : new Dictionary<string, object>();
            // Remove known pin keys before writing current maps, so an explicit
            // unmap cannot resurrect a stale known mapping. Unknown roles stay.
            foreach (IDecoder decoder in _decoders)
            {
                if (decoder.Pins == null) continue;
                foreach (DecoderPin pin in decoder.Pins)
                {
                    config.Remove("pin." + pin.Role);
                    for (int i = 0; i < _instances.Count; i++)
                        config.Remove("instance." + i.ToString(CultureInfo.InvariantCulture) + ".pin." + pin.Role);
                }
            }
            config["decoder"] = (long)Math.Max(0, DecoderCombo.SelectedIndex);
            config["lane"] = (long)(_loadedUnavailableAnchor ?? Math.Max(0, LaneCombo.SelectedIndex));
            config["baud"] = BaudBox.Text ?? "";
            config["databits"] = (long)Math.Max(0, DataBitsCombo.SelectedIndex);
            config["stopbits"] = (long)Math.Max(0, StopBitsCombo.SelectedIndex);
            config["parity"] = (long)Math.Max(0, ParityCombo.SelectedIndex);
            config["cpol"] = (long)Math.Max(0, CpolCombo.SelectedIndex);
            config["cpha"] = (long)Math.Max(0, CphaCombo.SelectedIndex);
            config["bitorder"] = (long)Math.Max(0, BitOrderCombo.SelectedIndex);
            // D-1: the explicit pin map replaces the old "tx = lane+1" flag —
            // one "pin.<role>" scalar per mapped role of the selected
            // instance (unknown keys survive round-trips by the document
            // contract, so older/newer sessions interoperate).
            HarvestEditor();
            if (_selectedInstance >= 0 && _selectedInstance < _instances.Count)
            {
                DecoderInstanceCfg inst = _instances[_selectedInstance];
                if (inst.DecoderIndex >= 0 && inst.DecoderIndex < _decoders.Length
                    && _decoders[inst.DecoderIndex].Pins != null)
                {
                    foreach (DecoderPin pin in _decoders[inst.DecoderIndex].Pins)
                    {
                        int? lane = inst.Config.LaneOf(pin.Role);
                        if (lane != null)
                        {
                            config["pin." + pin.Role] = (long)lane.Value;
                        }
                    }
                }
            }
            // R106 (S17b4-03, his V2 audit): THE WHOLE STACK — the old
            // collector wrote only the SELECTED instance (the
            // multi-instance stack and the per-instance options — LIN, CAN
            // FD, NEC, DMX, SMBus, I2S, Manchester, cs-polarity, bits —
            // were never saved, while the load message said "the decoder
            // setup restored"). THE LAW: every instance serialises as FLAT
            // scalar keys (instance.<i>.decoder / .pin.<role> / .opt.<key>)
            // — the proven opaque-scalar contract, no nested types. The
            // legacy top-level keys stay (an older build still reads the
            // selected instance); a session without instance.* keys (an
            // OLD session) still loads exactly as before.
            // R117 / R187: only persist custom names for active lanes so unwired/Port D
            // slots never pollute last.enfla across upgrades.
            int activeSaveLimit = EffectiveActiveLanes();
            for (int lane = 0; lane < activeSaveLimit; lane++)
            {
                string prefix = "lane." + lane.ToString(CultureInfo.InvariantCulture) + ".";
                if (_laneEnable[lane] != null) config[prefix + "enabled"] = _laneEnable[lane].IsChecked == true;
                if (_laneFilter[lane] != null) config[prefix + "filter_us"] = _laneFilter[lane].Text ?? "0";
                string laneName = LaneChart.LaneNameOf(lane);
                if (laneName != null)
                {
                    config["lanename." + lane.ToString(CultureInfo.InvariantCulture)] = laneName;
                }
            }
            config["instance.count"] = (long)_instances.Count;
            config["instance.selected"] = (long)_selectedInstance;
            for (int i = 0; i < _instances.Count; i++)
            {
                DecoderInstanceCfg stackInst = _instances[i];
                string prefix = "instance." + i.ToString(CultureInfo.InvariantCulture) + ".";
                config[prefix + "decoder"] = (long)stackInst.DecoderIndex;
                config[prefix + "guide.words"] = stackInst.ShowWordSpans;
                config[prefix + "guide.grid"] = stackInst.ShowBitGrid;
                config[prefix + "guide.values"] = stackInst.ShowBitValues;
                foreach (KeyValuePair<string, int> pin in stackInst.Config.PinMap)
                {
                    config[prefix + "pin." + pin.Key] = (long)pin.Value;
                }
                foreach (KeyValuePair<string, string> opt in stackInst.Config.Options)
                {
                    config[prefix + "opt." + opt.Key] = opt.Value;
                }
            }
            return config;
        }

        /// <summary>Apply a loaded session's config back to the UI (every
        /// key optional — a session saved without it keeps the current
        /// UI state).</summary>
        private void ApplySessionConfig(Dictionary<string, object> config)
        {
            if (config == null || config.Count == 0) return;
            int savedInstanceCount = Dicts.AsInt(config, "instance.count", 0);
            // The session header is untrusted input. Reject a hostile count
            // before changing the active instance stack or entering its loop.
            if (savedInstanceCount < 0 || savedInstanceCount > 128)
                throw new InvalidDataException("LA session decoder instance count must be 0..128.");
            ApplyCombo(DecoderCombo, config, "decoder");
            int savedLane = Dicts.AsInt(config, "lane", -1);
            if (savedLane >= 0 && savedLane < ChannelCatalog.DigitalInputCount)
            {
                if (savedLane >= EffectiveActiveLanes())
                {
                    _loadedUnavailableAnchor = savedLane;
                    LaneCombo.SelectedIndex = 0;
                }
                else LaneCombo.SelectedIndex = savedLane;
            }
            UpdateLaneChoiceAvailability(LaneCombo, 0, true, false);
            object baud;
            if (config.TryGetValue("baud", out baud) && baud != null
                && !(baud is string && ((string)baud).Length == 0))
            {
                BaudBox.Text = baud.ToString();
            }
            ApplyCombo(DataBitsCombo, config, "databits");
            ApplyCombo(StopBitsCombo, config, "stopbits");
            ApplyCombo(ParityCombo, config, "parity");
            ApplyCombo(CpolCombo, config, "cpol");
            ApplyCombo(CphaCombo, config, "cpha");
            ApplyCombo(BitOrderCombo, config, "bitorder");
            // R117 / R187: restore custom pin names ONLY for active lanes; disabled / Port D
            // lanes stay pinned to the board-aware ActiveBoardLaneName.
            int activeRestoreLimit = EffectiveActiveLanes();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                if (lane >= activeRestoreLimit)
                {
                    LaneChart.SetLaneName(lane, ActiveBoardLaneName(lane));
                    continue;
                }
                object laneNameObj;
                if (config.TryGetValue("lanename." + lane.ToString(CultureInfo.InvariantCulture), out laneNameObj)
                    && laneNameObj is string)
                {
                    LaneChart.SetLaneName(lane, (string)laneNameObj);
                }
            }
            OnDecoderChanged(DecoderCombo, null);
            // D-1: the explicit pin map ("pin.<role>" = lane) — applied AFTER
            // the decoder change so the combos exist. The pre-D-1 "tx" bool
            // still loads (an old session maps tx = rx lane + 1 when no
            // pin.tx key is present).
            if (DecoderCombo.SelectedIndex >= 0 && DecoderCombo.SelectedIndex < _decoders.Length)
            {
                DecoderPin[] pins = _decoders[DecoderCombo.SelectedIndex].Pins;
                if (pins != null)
                {
                    foreach (DecoderPin pin in pins)
                    {
                        int lane = Dicts.AsInt(config, "pin." + pin.Role, -1);
                        if (lane >= 0 && lane < ChannelCatalog.DigitalInputCount)
                        {
                            MapDemoPin(pin.Role, lane);
                        }
                    }
                    if (!config.ContainsKey("pin." + UartDecoder.TxPin))
                    {
                        object tx;
                        if (config.TryGetValue("tx", out tx) && tx is bool && (bool)tx)
                        {
                            int rx = Dicts.AsInt(config, "pin." + UartDecoder.RxPin, -1);
                            int rxLane = rx >= 0 ? rx : Math.Max(0, LaneCombo.SelectedIndex);
                            if (rxLane < ChannelCatalog.DigitalInputCount - 1)
                            {
                                MapDemoPin(UartDecoder.TxPin, rxLane + 1);
                            }
                        }
                    }
                }
            }
            // R106 (S17b4-03): the multi-instance stack — written by the
            // collector above; a session without instance.* keys (an OLD
            // session) rebuilds NOTHING and the legacy path above stands.
            // A decoder index outside today's catalogue is skipped
            // honestly (the catalogue changed between saves); the
            // selection clamps to the first when the stack came up short.
            int instanceCount = Dicts.AsInt(config, "instance.count", 0);
            if (instanceCount > 0)
            {
                _instances.Clear();
                for (int i = 0; i < instanceCount; i++)
                {
                    string prefix = "instance." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    int di = Dicts.AsInt(config, prefix + "decoder", -1);
                    if (di < 0 || di >= _decoders.Length) continue;
                    var stackInst = new DecoderInstanceCfg();
                    stackInst.DecoderIndex = di;
                    // Old sessions predate per-instance controls: preserve
                    // their original default of all overlays enabled.
                    stackInst.ShowWordSpans = Dicts.AsBool(config, prefix + "guide.words", true);
                    stackInst.ShowBitGrid = Dicts.AsBool(config, prefix + "guide.grid", true);
                    stackInst.ShowBitValues = Dicts.AsBool(config, prefix + "guide.values", true);
                    DecoderPin[] pins = _decoders[di].Pins;
                    if (pins != null)
                    {
                        foreach (DecoderPin pin in pins)
                        {
                            int lane = Dicts.AsInt(config, prefix + "pin." + pin.Role, -1);
                            if (lane >= 0 && lane < ChannelCatalog.DigitalInputCount)
                            {
                                stackInst.Config.MapPin(pin.Role, lane);
                            }
                        }
                    }
                    string optPrefix = prefix + "opt.";
                    foreach (KeyValuePair<string, object> kv in config)
                    {
                        if (kv.Key == null || !kv.Key.StartsWith(optPrefix, StringComparison.Ordinal)) continue;
                        string optKey = kv.Key.Substring(optPrefix.Length);
                        if (optKey.Length > 0 && kv.Value != null)
                        {
                            stackInst.Config.SetOption(optKey, kv.Value.ToString());
                        }
                    }
                    _instances.Add(stackInst);
                }
                // All saved types may have been removed by a newer catalogue.
                // Never leave an empty decoder stack after a valid restore.
                if (_instances.Count == 0) _instances.Add(new DecoderInstanceCfg());
                if (_instances.Count > 0)
                {
                    int sel = Dicts.AsInt(config, "instance.selected", 0);
                    _selectedInstance = sel >= 0 && sel < _instances.Count ? sel : 0;
                    RebuildDecoderTabs();   // R123: the restored stack grows its own pages
                    LoadEditor(_instances[_selectedInstance]);
                    RefreshPageSummary();
                    UpdateLaneBadges();
                }
            }
            UpdateDecodeHint();
        }

        /// <summary>R106: the cached lane edges (one Edges() pass per
        /// lane per capture — a marker move costs O(log E), not
        /// O(N + E)).</summary>
        private EdgeList LaneEdges(int lane)
        {
            EdgeList edges;
            if (!_laneEdgeCache.TryGetValue(lane, out edges))
            {
                edges = LogicAnalyzer.Edges(_capture, lane);
                _laneEdgeCache[lane] = edges;
            }
            return edges;
        }

        private static void ApplyCombo(System.Windows.Controls.Primitives.Selector combo,
            Dictionary<string, object> config, string key)
        {
            // R180b: the JSON layer (JavaScriptSerializer) hands small
            // integral scalars back as INT, not the long the collector
            // stores - a type check here would silently never restore
            // anything. Dicts.AsInt is the house converter (the scope
            // session's round-18 lesson, applied one level deeper).
            int index = Dicts.AsInt(config, key, -1);
            if (index >= 0 && index < combo.Items.Count)
            {
                combo.SelectedIndex = index;
            }
        }

        /// <summary>R159 (his ask: «دیکودرهامون رو تست بزنیم» — but first the
        /// analyzer should say WHAT it is looking at): run the evidence-based
        /// detector on the capture, report the ranked guesses, and configure
        /// the decoder from the best one (pin map; baud for UART). Nothing is
        /// invented: an unknown capture reports that it recognised nothing.</summary>
        // ------------------------------------------------------------------
        // R159: the session survives the window. The same document the Save
        // session dialog writes, into the app-data slot; a very deep record
        // is not silently written on close.
        // ------------------------------------------------------------------
        private const int AutoResumeMaxSamples = 2000000;

        /// <summary>R688 (LA audit C-1): why the courtesy slot was skipped on
        /// the last close. STATIC on purpose -- the window instance that made
        /// the decision is being destroyed, and the user learns about it in
        /// the NEXT instance, when the session they expected does not come
        /// back. Null means "nothing to explain".</summary>
        private static string _lastSessionSkippedReason;

        /// <summary>R688: the note RestoreLastSession() wants to show, held
        /// until after the constructor's build banner overwrites HintText.</summary>
        private string _pendingSkippedSessionNote;

        private void OnCrossWindowNavigate(Enf.OcsFFT.Core.Health.NavigationRequest req)
        {
            if (req == null) return;
            Dispatcher.BeginInvoke((Action)(() =>
            {
                try
                {
                    if (_capture != null && _capture.SampleRateHz > 0)
                    {
                        double span = _capture.SampleCount / _capture.SampleRateHz;
                        double tCenter = req.TimeSeconds.HasValue
                            ? req.TimeSeconds.Value
                            : (req.SampleIndex / _capture.SampleRateHz);
                        double from, to;
                        if (!LaneChart.TryGetViewWindow(out from, out to)) { from = 0; to = span; }
                        double window = Math.Max(span * 1e-6, to - from);
                        double left = Math.Max(0.0, Math.Min(Math.Max(0.0, span - window), tCenter - 0.5 * window));
                        LaneChart.SetViewWindow(left, left + window, false);
                        SyncRecordNavigator();
                        UpdateWindowStats();
                    }
                    if (HintText != null)
                        HintText.Text = "CrossWindow Navigate (" + req.SourceWindow + "): sample=" + req.SampleIndex
                            + (string.IsNullOrEmpty(req.Reason) ? "" : (" — " + req.Reason));
                }
                catch { }
            }));
        }

        private void OnAnalyzerClosed(object sender, EventArgs e)
        {
            Enf.OcsFFT.Core.Health.CrossWindowEventBus.NavigationRequested -= OnCrossWindowNavigate;
            _analyzerClosed = true;
            _decodeFilterTimer.Stop();
            if (_finiteGateScanCancellation != null) _finiteGateScanCancellation.Cancel();
            _boardMonitorTimer.Stop();
            _boardMonitorTimer.Tick -= OnBoardMonitorTick;
            if (_boardCaptureProgressTimer != null) _boardCaptureProgressTimer.Stop();
            _liveStartPending = false;
            _captureAfterOpen = false;
            // R170: a live worker must not outlive its window — stop it first,
            // and do NOT freeze its record into the courtesy slot (a live ring
            // can be gigabytes; the session file is for a real capture).
            if (_liveRunning) StopLive(false);
            Enf.OcsFFT.Transport.EnfDevice closingDev = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            // Release only after a confirmed OFF (or unsupported, known-off
            // board); uncertainty keeps the rail held for a later retry.
            if (_boardCaptureBusy) _boardCaptureCancel = true;
            // An in-flight finite acquisition may still need to send STOP.
            // Do not free its MaxPerf hold before that acknowledgement exists.
            if (_liveWorker == null && !_logicStopUnconfirmed && !_boardCaptureBusy
                && MayReleaseMaxPerfOnClose(closingDev)) ReleaseAllHeld();
            if (_liveWorker == null && !_boardCaptureBusy)
                Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.LogicAnalyzer);
            if (_liveWorker == null) _liveRecord = null;
            try
            {
                if (_capture == null) return;
                if (_capture.SampleCount > AutoResumeMaxSamples)
                {
                    // R688 (LA audit C-1): this `return` used to be silent. The
                    // guard itself is right -- a deep record can be gigabytes
                    // and the courtesy slot is not the place for it -- but the
                    // user closed a window holding a capture and reopened it to
                    // find nothing, with no way to tell a policy from a bug.
                    // The capture is NOT lost here; only the auto-resume copy is
                    // skipped. Say which, and say what to do instead.
                    _lastSessionSkippedReason = string.Format(CultureInfo.InvariantCulture,
                        "The last capture ({0:N0} samples) was deeper than the {1:N0}-sample "
                        + "auto-resume limit, so it was not written to the last-session slot. "
                        + "Use Save session to keep a capture that deep.",
                        _capture.SampleCount, AutoResumeMaxSamples);
                    return;
                }
                _lastSessionSkippedReason = null;   // this close DID save
                LaSessionDocument document = BuildLaSessionDocument("last");
                LaSessionFile.Save(Enf.OcsFFT.Core.AppPaths.LastLaSessionFile(), document);
            }
            catch (Exception ex)
            {
                // a close must never throw; the explicit Save session remains.
                // R688: but it must not be mute either -- a failed courtesy
                // save looked exactly like a successful one.
                _lastSessionSkippedReason = "The last session could not be saved automatically ("
                    + ex.GetType().Name + "). Use Save session to keep this capture.";
            }
        }

        /// <summary>R159: on first show, bring the previous capture back.
        /// Silent when there is nothing (the first run of the app).</summary>
        private void RestoreLastSession()
        {
            try
            {
                string path = Enf.OcsFFT.Core.AppPaths.LastLaSessionFile();
                // R688 (LA audit C-1): the explanation comes FIRST and does not
                // depend on a file being there. The whole symptom is that there
                // is no file -- reporting the reason only on the success path
                // would have printed it exactly never.
                string skipped = _lastSessionSkippedReason;
                _lastSessionSkippedReason = null;   // report once, not every open
                if (!System.IO.File.Exists(path))
                {
                    if (skipped != null) _pendingSkippedSessionNote = skipped;
                    return;
                }
                LaSessionDocument document = LaSessionFile.Load(path);
                if (document == null || document.Words == null || document.Words.Length == 0)
                {
                    if (skipped != null) _pendingSkippedSessionNote = skipped;
                    return;
                }
                ApplyLaSessionDocument(document, "the previous session");
                // A stale slot restored while a deeper capture was skipped is
                // the most confusing case of all: the user gets AN old capture
                // back and assumes it is the one they just took.
                if (skipped != null) _pendingSkippedSessionNote = skipped;
                // R182: self-heal prior 0.1.300 courtesy sessions where redundant
                // parameterless Activity (DecoderIndex == 0) tabs had accumulated.
                if (_instances.Count > 1)
                {
                    bool seenActivity = false;
                    bool pruned = false;
                    for (int i = 0; i < _instances.Count; i++)
                    {
                        if (_instances[i].DecoderIndex == 0)
                        {
                            if (seenActivity)
                            {
                                _instances.RemoveAt(i);
                                i--;
                                pruned = true;
                            }
                            else
                            {
                                seenActivity = true;
                            }
                        }
                    }
                    if (pruned && _instances.Count > 0)
                    {
                        if (_selectedInstance >= _instances.Count) _selectedInstance = 0;
                        RebuildDecoderTabs();
                        LoadEditor(_instances[_selectedInstance]);
                        RefreshPageSummary();
                    }
                }
            }
            catch (Exception)
            {
                // a corrupt courtesy slot is not an error the user must see
            }
        }

        private void OnDetectProtocol(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Detect: capture first — the detector reads the record, not the screen.";
                return;
            }
            List<ProtocolGuess> guesses;
            try
            {
                guesses = ProtocolAutoDetect.Detect(_capture, LaneVisibility());
            }
            catch (Exception ex)
            {
                HintText.Text = "The protocol detector could not run: " + ex.Message;
                return;
            }
            if (guesses.Count == 0)
            {
                HintText.Text = "Detect: nothing recognised in this record (no lane pair carries I2C framing, "
                    + "no clock+CS burst structure, no UART-compatible edge spacing). That is an honest empty answer, not a failure.";
                return;
            }
            var sb = new StringBuilder();
            foreach (ProtocolGuess guess in guesses)
            {
                sb.Append(guess.Protocol).Append(' ')
                  .Append((guess.Confidence * 100.0).ToString("0", CultureInfo.InvariantCulture))
                  .Append("% — ").AppendLine(guess.Summary);
            }
            bool applied = ApplyProtocolGuess(guesses[0], sb);
            sb.Append(applied
                ? "→ the decoder is set to the best guess: press Decode (or D) to read the bytes."
                : "→ the best guess has no decoder in this build; the list is still the answer.");
            HintText.Text = sb.ToString();
        }

        /// <summary>Configure the ACTIVE decoder from a guess (pin map and,
        /// for the serial family, the baud). The guess's Suggested keys are
        /// the detector's own vocabulary.</summary>
        private bool ApplyProtocolGuess(ProtocolGuess guess, StringBuilder log)
        {
            if (guess == null) return false;
            int decoderIndex = -1;
            for (int i = 0; i < _decoders.Length; i++)
            {
                if (guess.Protocol == "UART" && _decoders[i] is UartDecoder) { decoderIndex = i; break; }
                if (guess.Protocol == "I2C" && _decoders[i] is I2cDecoder) { decoderIndex = i; break; }
                if (guess.Protocol == "SPI" && _decoders[i] is SpiDecoder) { decoderIndex = i; break; }
            }
            if (decoderIndex < 0) return false;
            DecoderCombo.SelectedIndex = decoderIndex;
            RebuildPinMap();
            object lane;
            if (guess.Protocol == "UART" && guess.Suggested.TryGetValue("lane", out lane) && lane is int)
            {
                MapDemoPin(UartDecoder.RxPin, (int)lane);
                long suggestedBaud;
                if (ProtocolAutoDetect.TryGetSuggestedBaud(guess, out suggestedBaud))
                {
                    BaudBox.Text = suggestedBaud.ToString(CultureInfo.InvariantCulture);
                }
            }
            else if (guess.Protocol == "I2C")
            {
                object scl, sda;
                if (guess.Suggested.TryGetValue("scl-lane", out scl) && scl is int)
                {
                    MapDemoPin(I2cDecoder.SclPin, (int)scl);
                }
                if (guess.Suggested.TryGetValue("sda-lane", out sda) && sda is int)
                {
                    MapDemoPin(I2cDecoder.SdaPin, (int)sda);
                }
            }
            else if (guess.Protocol == "SPI")
            {
                object clk, cs, data;
                if (guess.Suggested.TryGetValue("clk-lane", out clk) && clk is int)
                {
                    MapDemoPin(SpiDecoder.SclkPin, (int)clk);
                }
                if (guess.Suggested.TryGetValue("cs-lane", out cs) && cs is int)
                {
                    MapDemoPin(SpiDecoder.CsPin, (int)cs);
                }
                if (guess.Suggested.TryGetValue("data-lanes", out data) && data is List<int>)
                {
                    var lanes = (List<int>)data;
                    if (lanes.Count > 0) MapDemoPin(SpiDecoder.MosiPin, lanes[0]);
                    if (lanes.Count > 1) MapDemoPin(SpiDecoder.MisoPin, lanes[1]);
                }
            }
            HarvestEditor();
            if (log != null) log.Append("   pins: ").AppendLine(DecodeHint.Text);
            return true;
        }

        /// <summary>R159: export the displayed capture as CSV. The default
        /// change rows preserve those samples, which may already be filtered;
        /// boundary indices are comments, with unknown missing duration. Shift
        /// selects a downsampled grid with stride written into the header.</summary>
        private string ExportAxisDescription(bool vcd)
        {
            int[] seams = LogicFilter.BuildSeamIndexArray(_capture.SampleCount,
                _capture.SegmentLength, _capture.SegmentOffset, _capture.SegmentStarts);
            long origin = _capture.AxisStartSampleIndex;
            if (seams.Length == 0 && origin == 0)
                return "No visible gaps and origin zero: retained and elapsed time coincide.";
            if (LogicGap.AxisIsElapsed(origin, seams, _capture.SegmentGapSamples))
                return vcd ? "Elapsed acquisition axis: X spans measured gaps."
                    : "Measured origin/gaps: time is elapsed acquisition time.";
            return vcd ? "Retained-sample axis: X marks symbolic gaps of unknown elapsed duration."
                : "Unmeasured origin or gap: time is retained-sample time.";
        }

        private void OnExportRecordCsv(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Record CSV: capture first — there is no record to write.";
                return;
            }
            bool uniform = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = uniform ? "Export displayed capture (retained-sample stride)" : "Export displayed capture (per change)",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = uniform ? "record-grid.csv" : "record.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                bool[] csvMask = LaneVisibility();
                int rows = uniform
                    ? LogicCsvExport.SaveSamples(dialog.FileName, _capture,
                        LogicCsvExport.StrideFor(_capture.SampleCount, 200000), csvMask, CurrentBoardCapabilities())
                    : LogicCsvExport.SaveRunLength(dialog.FileName, _capture, csvMask, CurrentBoardCapabilities());
                HintText.Text = "Record written: " + rows.ToString("N0", CultureInfo.InvariantCulture)
                    + (uniform ? " row(s) at uniform retained-sample stride (plus final sample)"
                        : " row(s), one per change or known segment start")
                    + " of the selected lanes. Other bits are masked; filters may have changed samples. "
                    + ExportAxisDescription(false) + " Header comments describe measured gaps.";
            }
            catch (Exception ex)
            {
                HintText.Text = "The record could NOT be written: " + ex.Message;
            }
        }

        /// <summary>R158 (his plan: test decoders/encoders on the analyzer):
        /// the POST-CAPTURE ARM. Decode the record with the active decoder
        /// and jump the view to the first row matching the decode filter.
        /// Honest by construction: the record is already in memory, so this
        /// is arithmetic on the decode, not a hardware trigger — the hint
        /// says exactly that.</summary>
        private static bool SameDecodeOptions(DecoderConfig a, DecoderConfig b)
        {
            if (a == null || b == null || a.PinMap.Count != b.PinMap.Count
                || a.Options.Count != b.Options.Count) return false;
            foreach (KeyValuePair<string, int> pin in a.PinMap)
            {
                int lane;
                if (!b.PinMap.TryGetValue(pin.Key, out lane) || lane != pin.Value) return false;
            }
            foreach (KeyValuePair<string, string> option in a.Options)
            {
                string value;
                if (!b.Options.TryGetValue(option.Key, out value) || value != option.Value) return false;
            }
            return true;
        }

        private void OnGoToDecodeMatch(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Capture first — then the decode match has a record to search.";
                return;
            }
            int index = _selectedInstance;
            if (index < 0 || index >= _instances.Count)
            {
                if (_instances.Count == 0)
                {
                    HintText.Text = "Add a decoder first (Add decoder) — then this button can jump to its first match.";
                    return;
                }
                index = 0;
            }
            HarvestEditor();
            DecoderInstanceCfg cfg = _instances[index];
            IDecoder decoder = _decoders[cfg.DecoderIndex];
            string filter = DecodeFilterBox != null ? (DecodeFilterBox.Text ?? "").Trim() : "";
            if (_decodeInFlight || cfg.LastResult == null || cfg.LastResult.Error != null
                || !object.ReferenceEquals(cfg.LastResultCapture, _capture)
                || !object.ReferenceEquals(cfg.LastResultDecoder, decoder)
                || !SameDecodeOptions(cfg.Config, cfg.LastResultConfig))
            {
                HintText.Text = "Decode this capture with the current options first; the existing rows are not a verified search index.";
                ScheduleAutoDecode();
                return;
            }
            var hit = new ProtocolHit();
            foreach (DecoderRow row in cfg.LastResult.Rows)
            {
                if (row == null || double.IsNaN(row.StartSeconds) || double.IsInfinity(row.StartSeconds)
                    || (filter.Length > 0 && !RowMatches(row, filter))) continue;
                hit.Total++;
                if (!hit.Found || row.StartSeconds < hit.Seconds)
                {
                    hit.Found = true;
                    hit.Seconds = row.StartSeconds;
                    hit.Kind = row.Kind;
                    hit.Text = row.Text;
                    hit.Lane = row.Lane;
                }
            }
            if (!hit.Found)
            {
                HintText.Text = decoder.Name + ": no decoded row matches the filter ["
                    + (filter.Length == 0 ? "any" : filter) + "] in this record — the table's filter shows what did decode.";
                return;
            }
            double record = _capture.SampleCount / _capture.SampleRateHz;
            double window = Math.Max(record * 1e-3, Math.Min(record, 2000.0 / _capture.SampleRateHz));
            if (LaneChart.TryGetViewWindow(out double from, out double to) && to > from)
            {
                window = Math.Min(record, to - from);
            }
            double start = Math.Max(0, Math.Min(record - window, hit.Seconds - window * 0.25));
            LaneChart.SetViewWindow(start, start + window);
            SyncRecordNavigator();
            HintText.Text = "Post-capture arm (" + decoder.Name + "): jumped to "
                + hit.Kind + " [" + hit.Text + "] at "
                + hit.Seconds.ToString("0.######", CultureInfo.InvariantCulture) + " s — "
                + hit.Total + " match(es) in the current decoded rows. The record is in memory; no board trigger was armed.";
        }

        /// <summary>R155 (his plan): the decoders' own self-check, with no
        /// hardware at all. The generators build a frame, the SAME decoder
        /// instances this window runs read it back, and the bytes are
        /// compared. A disagreement is a bug in one of the two, found here
        /// instead of on the bench.</summary>
        private void OnCheckDecoders(object sender, RoutedEventArgs e)
        {
            string report;
            bool completed = false;
            try
            {
                report = DecoderRoundTrip.RunMatrix();
                completed = true;
            }
            catch (Exception ex)
            {
                report = "The decoder self-check could not run: " + ex.Message;
            }
            bool allPassed = completed && report.IndexOf("[FAIL]", StringComparison.Ordinal) < 0;
            Enf.OcsFFT.Core.Log.Info("decoder round trip: "
                + (allPassed ? "all agree" : "MISMATCH") );
            if (HintText != null)
            {
                HintText.Text = allPassed
                    ? "Decoder self-check: 3 of 18 decoders checked (UART, I2C, SPI 0/0 and 1/1); others are not covered by this button."
                    : "Decoder self-check found a MISMATCH — see the message.";
            }
            MessageBox.Show(report, "Decoder self-check (no hardware)",
                MessageBoxButton.OK,
                allPassed ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void OnExportVcd(object sender, RoutedEventArgs e)
        {
            // R126 (E3.5): the FPGA interchange — the capture as a standard
            // VCD (changes only, honest timescale, deterministic).
            if (_capture == null)
            {
                HintText.Text = "VCD export: capture something first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export the capture as VCD",
                Filter = "Value Change Dump (*.vcd)|*.vcd|All files|*.*",
                FileName = "logic-capture.vcd"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                // R174.2: a lane switched off in the Lanes page is not a net
                // in the file — the export can never disagree with the picture.
                bool[] vcdMask = LaneVisibility();
                Enf.OcsFFT.Core.Capture.VcdExport.Save(dialog.FileName, _capture, vcdMask);
                int vcdShown = 0;
                for (int vcdLane = 0; vcdLane < vcdMask.Length; vcdLane++)
                {
                    if (vcdMask[vcdLane]) vcdShown++;
                }
                HintText.Text = "VCD saved — " + System.IO.Path.GetFileName(dialog.FileName)
                    + " (" + vcdShown.ToString(CultureInfo.InvariantCulture) + " of "
                    + _capture.LaneCount + " lanes @ "
                    + _capture.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz). Filters may have changed samples. "
                    + ExportAxisDescription(true) + " Viewers may ignore comments.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the VCD",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnDecodeFilterChanged(object sender, TextChangedEventArgs e)
        {
            if (_rebuildingTable || DecodeList == null || _analyzerClosed) return;
            _decodeFilterTimer.Stop();
            _decodeFilterTimer.Start();
        }

        private void OnDecodeRowSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_rebuildingTable) return;
            int index = DecodeList.SelectedIndex;
            if (index < 0 || index >= _visibleRows.Count) return;
            // Zoom the chart to the frame: span + 75% padding each side
            // (never thinner than 10 samples so a zero-span row stays readable).
            DecoderRow row = _visibleRows[index];
            double span = Math.Max(row.EndSeconds - row.StartSeconds,
                10.0 / (_capture == null ? Fs : _capture.SampleRateHz));
            double pad = 0.75 * span;
            LaneChart.SetViewWindow(row.StartSeconds - pad, row.EndSeconds + pad);
        }

        private void RefreshDecoderGuideSupport(DecoderInstanceCfg inst)
        {
            if (DecoderGuideSupportText == null || inst == null
                || inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length) return;
            IDecoder decoder = _decoders[inst.DecoderIndex];
            EnfBitGuideEntry guide = BitGuideCoverage.Find(decoder.Name);
            DecoderGuideSupportText.Text = guide == null
                ? "Bit guide coverage not declared for this decoder."
                : guide.Evidence == EnfBitCellEvidence.Measured
                    ? "Bit guides: observed clock edges; incomplete cells omitted."
                    : guide.Evidence == EnfBitCellEvidence.Derived
                        ? "Bit guides: derived from configured timing and observed start; not measured bit edges."
                        : "No verified bit guides: " + guide.Reason;
        }

        private void OnDecoderGuideOptionsChanged(object sender, RoutedEventArgs e)
        {
            if (_loadingEditor || _selectedInstance < 0 || _selectedInstance >= _instances.Count) return;
            DecoderInstanceCfg inst = _instances[_selectedInstance];
            inst.ShowWordSpans = DecoderWordSpansCheck.IsChecked == true;
            inst.ShowBitGrid = DecoderBitGridCheck.IsChecked == true;
            inst.ShowBitValues = DecoderBitValuesCheck.IsChecked == true;
            ApplyDecoderGuideOptions();
        }

        private void ApplyDecoderGuideOptions()
        {
            if (LaneChart == null) return;
            // This editor owns visibility per instance. Keep the compatible
            // chart-wide gates open so they cannot override those choices.
            LaneChart.SetDecoderGuideOptions(true, true, true);
            var options = new List<Enf.OcsFFT.Charting.Views.DecoderGuideOptions>(_instances.Count);
            foreach (DecoderInstanceCfg inst in _instances)
                options.Add(new Enf.OcsFFT.Charting.Views.DecoderGuideOptions(
                    inst.ShowWordSpans, inst.ShowBitGrid, inst.ShowBitValues));
            LaneChart.SetDecoderInstanceGuideOptions(options);
        }

        private void OnBandClicked(int lane, double startSeconds)
        {
            // Chart -> table: select the row the band was built from — exact
            // start match first (merged LOD blocks report their FIRST band's
            // start), then span containment.
            int found = -1;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (_visibleRows[i].Lane == lane
                    && Math.Abs(_visibleRows[i].StartSeconds - startSeconds) < 1e-12)
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
            {
                for (int i = 0; i < _visibleRows.Count; i++)
                {
                    DecoderRow row = _visibleRows[i];
                    if (row.Lane == lane && row.StartSeconds <= startSeconds
                        && startSeconds <= row.EndSeconds)
                    {
                        found = i;
                        break;
                    }
                }
            }
            if (found < 0)
            {
                // Older rows without a lane still navigate as before.
                for (int i = 0; i < _visibleRows.Count; i++)
                    if (Math.Abs(_visibleRows[i].StartSeconds - startSeconds) < 1e-12)
                    { found = i; break; }
            }
            if (found >= 0)
            {
                DecodeList.SelectedIndex = found;
                DecodeList.ScrollIntoView(DecodeList.Items[found]);
            }
        }

        private void OnExportDecode(object sender, RoutedEventArgs e)
        {
            if (_decodeRows.Count == 0) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export decode rows",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "decode.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            string filter = (DecodeFilterBox.Text ?? "").Trim();
            var sb = new StringBuilder();
            sb.AppendLine("start_s,end_s,dur_s,kind,src,lane,text");
            int written = 0;
            for (int rowIndex = 0; rowIndex < _decodeRows.Count; rowIndex++)
            {
                DecoderRow row = _decodeRows[rowIndex];
                if (filter.Length > 0 && !RowMatches(row, filter)) continue;
                sb.Append(row.StartSeconds.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(row.EndSeconds.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append((row.EndSeconds - row.StartSeconds).ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(EscapeCsv(row.Kind)).Append(',');
                sb.Append(EscapeCsv(rowIndex < _rowSources.Count ? _rowSources[rowIndex] : "")).Append(',');
                sb.Append(row.Lane.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.AppendLine(EscapeCsv(row.Text));
                written++;
            }
            try
            {
                File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
                return;
            }
            HintText.Text = "Exported " + written.ToString("N0", CultureInfo.InvariantCulture)
                + (filter.Length > 0 ? " filtered" : "") + " rows to " + dialog.FileName + ".";
        }

        private static string EscapeCsv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        // The combined decode table's row item. R121 (his CS0051):
        // PUBLIC, not internal — it once rode a public signature on a
        // public window, and a public signature may not expose a
        // less-accessible type. A plain display DTO (six strings);
        // public remains its honest level (R123 retired that window;
        // the row's level stays — shared currency never narrows).
        public sealed class DecodeRowItem
        {
            private readonly string _start, _end, _dur, _kind, _source, _text;
            public DecodeRowItem(string start, string end, string dur, string kind, string source, string text)
            {
                _start = start; _end = end; _dur = dur; _kind = kind; _source = source ?? ""; _text = text;
            }
            public string Start { get { return _start; } }
            public string End { get { return _end; } }
            public string Dur { get { return _dur; } }   // D-4: duration (his Logic-2 timing panel)
            public string Kind { get { return _kind; } }
            public string Source { get { return _source; } }
            public string Text { get { return _text; } }
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        /// <summary>
        /// The UART demo stream: one text per lane, idle-high padding to the
        /// selected depth. Frames are start bit + 8 LSB-first data bits +
        /// stop bit at spb = max(10, Fs/100k) — the classic 100 kbaud at
        /// >= 1 MS/s, otherwise Fs/10; never zero samples per bit (a
        /// 100 kbaud demo at Fs below 100 kHz would not fit the capture
        /// at all) — the same shape the self-test builder produces.
        /// </summary>
        private static uint[] BuildUartDemo(int depth, double rateHz)
        {
            uint[] rx = UartLaneWords("ENF", 0, depth, rateHz);
            uint[] tx = UartLaneWords("OCS", 1, depth, rateHz);
            int total = Math.Max(rx.Length, tx.Length);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (i < rx.Length ? rx[i] : 0u) | (i < tx.Length ? tx[i] : 0u);
            }
            return words;
        }

        private static uint[] UartLaneWords(string text, int lane, int depth, double rateHz)
        {
            var bits = new List<int> { 1, 1, 1 };
            foreach (char ch in text)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((ch >> k) & 1);
                bits.Add(1);
            }
            bits.Add(1);
            bits.Add(1);
            double spb = Math.Max(10.0, rateHz / 100000.0);   // F-42: never <10 samples per bit; classic 100 kbaud above 1 MS/s
            var words = new uint[depth];
            for (int s = 0; s < depth; s++)
            {
                int bit = (int)Math.Floor(s / spb);
                if (bit >= bits.Count || bits[bit] == 1) words[s] = 1u << lane;
            }
            return words;
        }

        /// <summary>
        /// The Modbus RTU demo stream (R155): a read-holding-registers
        /// query (slave 1, registers 0..9) and its 10-register response on
        /// D0, 8N1 at 100 kbaud (10 samples per bit at 1 MS/s), separated
        /// by 400-sample inter-frame silences (the spec boundary is 385 at
        /// this rate) - the same shape the self-test builder produces.
        /// </summary>
        private static uint[] BuildModbusDemo(int depth)
        {
            var query = new List<int> { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A };
            int queryCrc = Modbus.Crc16(query, query.Count);
            query.Add(queryCrc & 0xFF);
            query.Add(queryCrc >> 8);
            var response = new List<int> { 0x01, 0x03, 0x14 };
            for (int register = 0; register < 10; register++)
            {
                response.Add(0x00);
                response.Add(0x0A + register);
            }
            int responseCrc = Modbus.Crc16(response, response.Count);
            response.Add(responseCrc & 0xFF);
            response.Add(responseCrc >> 8);
            return ModbusLaneWords(new[] { query.ToArray(), response.ToArray() }, depth);
        }

        private static uint[] ModbusLaneWords(int[][] frames, int depth)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int f = 0; f < frames.Length; f++)
            {
                if (f > 0)
                {
                    for (int i = 0; i < 400; i++) levels.Add(1);
                }
                foreach (int value in frames[f])
                {
                    var bits = new List<int> { 0 };
                    for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                    bits.Add(1);
                    foreach (int bit in bits)
                    {
                        for (int r = 0; r < 10; r++) levels.Add(bit);
                    }
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                bool idle = s >= levels.Count || levels[s] == 1;
                words[s] = idle ? 1u : 0u;
            }
            return words;
        }

        /// <summary>
        /// <summary>
        /// The CAN demo stream (R156): one standard data frame on a
        /// raw lane - id 0x123, 8 zero bytes (the stuffing
        /// workhorse: 14 stuff bits on the wire), the CRC computed
        /// with CanWire.Crc15, acked, at 125 kbit/s (8 samples per
        /// bit at 1 MS/s).
        /// </summary>
        private static uint[] BuildCanDemo(int depth)
        {
            var frame = new List<int> { 0 };                   // SOF
            AppendDemoBits(frame, 0x123, 11);                 // id
            frame.Add(0);                                     // RTR
            frame.Add(0);                                     // IDE
            frame.Add(0);                                     // r0
            AppendDemoBits(frame, 8, 4);                      // DLC
            for (int i = 0; i < 8; i++) AppendDemoBits(frame, 0x00, 8);
            AppendDemoBits(frame, CanWire.Crc15(frame), 15);  // CRC
            // the transmitter: after 5 identical bits insert the
            // complement (SOF..CRC sequence)
            var stuffed = new List<int>();
            int run = 0;
            int last = -1;
            foreach (int bit in frame)
            {
                if (run == 5)
                {
                    stuffed.Add(1 - last);
                    // R76 (S17b4-01): the stuff bit is a WIRE bit — it
                    // joins the run (the old run = 0 put the demo's wire
                    // one behind the law; the decoder colluded, so the
                    // pair looked self-consistent while the wire carried
                    // a six-run — an error frame on a real bus).
                    last = 1 - last;
                    run = 1;
                }
                stuffed.Add(bit);
                if (bit == last) run++;
                else { run = 1; last = bit; }
            }
            // The CRC sequence is still dynamically stuffed at its end.
            if (run == 5) stuffed.Add(1 - last);
            // the fixed-form tail (never stuffed): CRC delimiter,
            // ACK (acked), ACK delimiter, EOF, intermission
            stuffed.Add(1);
            stuffed.Add(0);
            stuffed.Add(1);
            for (int i = 0; i < 10; i++) stuffed.Add(1);
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            foreach (int bit in stuffed)
            {
                for (int r = 0; r < 8; r++) levels.Add(bit);
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        private static void AppendDemoBits(List<int> bits, int value, int width)
        {
            for (int i = width - 1; i >= 0; i--)
            {
                bits.Add((value >> i) & 1);
            }
        }

        /// <summary>
        /// The I2S demo stream (R177): SCK D0, WS D1, SD D2, Philips
        /// format, 16-bit words, 5 samples per SCK half (100 kHz at
        /// 1 MS/s). A PARTIAL lead word (8 clocks - never completes, so
        /// the first row is honest), then L 0x1234, R 0x5678, L 0x0ABC,
        /// R 0x0DEF.
        /// </summary>
        /// <summary>
        /// The PS/2 demo stream (R188): the 'E' 'N' 'F' MAKE codes of
        /// scancode set 2 (0x24 0x31 0x21) at a 10 kHz clock (100
        /// samples per period at 1 MS/s), TRUE odd parity (computed,
        /// never hand-written), honest inter-frame gaps. CLK on D0,
        /// DAT on D1; the data is held across each bit's full clock
        /// period (it changes on the rising edge - the protocol rule).
        /// </summary>
        private static uint[] BuildPs2Demo(int depth)
        {
            var clk = new List<int>();
            var dat = new List<int>();
            int[] makeCodes = { 0x24, 0x31, 0x21 };
            for (int idle = 0; idle < 500; idle++) { clk.Add(1); dat.Add(1); }
            for (int c = 0; c < makeCodes.Length; c++)
            {
                int data = makeCodes[c];
                int ones = 0;
                for (int b = 0; b < 8; b++)
                {
                    if (((data >> b) & 1) == 1) ones++;
                }
                int parity = ones % 2 == 0 ? 1 : 0;
                var bits = new int[11];
                bits[0] = 0;   // start
                for (int k = 0; k < 8; k++) bits[1 + k] = (data >> k) & 1;
                bits[9] = parity;
                bits[10] = 1;   // stop
                for (int i = 0; i < 11; i++)
                {
                    for (int s = 0; s < 50; s++) { clk.Add(0); dat.Add(bits[i]); }
                    for (int s = 0; s < 50; s++) { clk.Add(1); dat.Add(bits[i]); }
                }
                for (int gap = 0; gap < 300; gap++) { clk.Add(1); dat.Add(1); }
            }
            for (int tail = 0; tail < 200; tail++) { clk.Add(1); dat.Add(1); }
            return DemoWords(depth, clk.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return clk[sample];
                if (laneIndex == 1) return dat[sample];
                return 0;
            });
        }

        /// <summary>
        /// The NEC-IR demo stream (R188), on a demodulated line: a
        /// button (addr 0x04, cmd 0x08), two repeats, then an
        /// extended-address frame (addr 0xFF whose second byte is NOT
        /// the inverse - the mismatch flag is the point). All timings
        /// at the NEC nominals; the inverses are computed.
        /// </summary>
        private static uint[] BuildNecIrDemo(int depth)
        {
            var levels = new List<int>();
            AppendNecIdle(levels, 2000);
            AppendNecFrame(levels, 0x04, 0x08, true);
            AppendNecIdle(levels, 8000);
            AppendNecRepeat(levels);
            AppendNecIdle(levels, 8000);
            AppendNecRepeat(levels);
            AppendNecIdle(levels, 8000);
            AppendNecFrame(levels, 0xFF, 0x09, false);
            AppendNecIdle(levels, 5000);
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        private static void AppendNecFrame(List<int> levels, int addr, int cmd,
            bool inverseAddr)
        {
            AppendNecLevels(levels, 0, 9000);   // the leader
            AppendNecLevels(levels, 1, 4500);   // the data-frame space
            AppendNecBits(levels, addr);
            AppendNecBits(levels, inverseAddr ? (addr ^ 0xFF) : 0x1F);
            AppendNecBits(levels, cmd);
            AppendNecBits(levels, cmd ^ 0xFF);
            AppendNecLevels(levels, 0, 560);    // the trailing burst
        }

        private static void AppendNecBits(List<int> levels, int value)
        {
            for (int k = 0; k < 8; k++)
            {
                AppendNecLevels(levels, 0, 560);
                AppendNecLevels(levels, 1, ((value >> k) & 1) == 1 ? 1687 : 560);
            }
        }

        private static void AppendNecRepeat(List<int> levels)
        {
            AppendNecLevels(levels, 0, 9000);
            AppendNecLevels(levels, 1, 2250);
            AppendNecLevels(levels, 0, 560); // NEC repeat's trailing burst
        }

        private static void AppendNecIdle(List<int> levels, int samples)
        {
            AppendNecLevels(levels, 1, samples);
        }

        private static void AppendNecLevels(List<int> levels, int level, int samples)
        {
            for (int i = 0; i < samples; i++) levels.Add(level);
        }

        /// <summary>
        /// The DMX512 demo stream (R189): one frame at the spec rate -
        /// idle, the 100 µs break, a 12 µs MAB, start code 0x00 and an
        /// 8-slot chase (a moving bright pixel: 255 with a rolling
        /// position), every byte 8N2 at 250 kbaud (4 samples per bit at
        /// 1 MS/s).
        /// </summary>
        private static uint[] BuildDmxDemo(int depth)
        {
            var levels = new List<int>();
            AppendNecLevels(levels, 1, 200);    // idle
            AppendNecLevels(levels, 0, 100);    // the break (>= 88 µs)
            AppendNecLevels(levels, 1, 12);     // the MAB (>= 8 µs)
            AppendDmxByte(levels, 0x00);        // the start code
            for (int slot = 0; slot < 8; slot++)
            {
                AppendDmxByte(levels, slot == 0 ? 255 : 0);   // the chase pixel
            }
            AppendNecLevels(levels, 1, 500);    // the inter-frame idle
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        private static void AppendDmxByte(List<int> levels, int value)
        {
            AppendNecLevels(levels, 0, 4);      // the start bit
            for (int k = 0; k < 8; k++)
            {
                AppendNecLevels(levels, (value >> k) & 1, 4);   // LSB first
            }
            AppendNecLevels(levels, 1, 8);      // TWO stop bits
        }

        /// <summary>
        /// The JTAG demo stream (R189): the 5×TMS=1 reset burst, IR
        /// shift 0x02 (the IDCODE instruction), then a 32-bit DR shift
        /// whose TDO carries a device IDCODE (0x149511C3 - the classic
        /// arm-marker pattern), TDI all ones. TCK D0 · TMS D1 · TDI D2
        /// · TDO D3; a 125 kHz clock (8 samples per period, 2 per
        /// phase - the rate guard's own floor).
        /// </summary>
        private static uint[] BuildJtagDemo(int depth)
        {
            const int phase = 2;   // samples per clock phase
            var tck = new List<int>();
            var tms = new List<int>();
            var tdi = new List<int>();
            var tdo = new List<int>();
            AppendJtagIdle(tck, tms, tdi, tdo, 4);
            for (int i = 0; i < 5; i++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // the reset burst
            }
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-DR
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // Capture-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // -> Shift-IR (the ENTER edge)
            for (int k = 0; k < 8; k++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, k == 7 ? 1 : 0,
                    (0x02 >> k) & 1, 1, phase);   // IR bits, the last exits
            }
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Update-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // Capture-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // -> Shift-DR (the ENTER edge)
            for (int k = 0; k < 32; k++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, k == 31 ? 1 : 0,
                    1, (0x149511C3 >> k) & 1, phase);   // DR bits, the last exits
            }
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Update-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagIdle(tck, tms, tdi, tdo, 4);
            return DemoWords(depth, tck.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return tck[sample];
                if (laneIndex == 1) return tms[sample];
                if (laneIndex == 2) return tdi[sample];
                return tdo[sample];
            });
        }

        private static void AppendJtagIdle(List<int> tck, List<int> tms,
            List<int> tdi, List<int> tdo, int samples)
        {
            for (int i = 0; i < samples; i++)
            {
                tck.Add(1); tms.Add(1); tdi.Add(1); tdo.Add(1);
            }
        }

        /// <summary>
        /// The CAN FD demo stream (R192): id 0x123, DLC 9 (12 data
        /// bytes), BRS on with the 125k→500k hop (8 → 2 samples per
        /// bit at 1 MS/s). The stuff count, CRC-17, fixed stuff bits
        /// and two-rate rendering are all COMPUTED (CanFdWire's own
        /// arithmetic — never hand-written); the builder is the
        /// transmitter, the decoder is the receiver.
        /// </summary>
        private static uint[] BuildCanFdDemo(int depth)
        {
            // SOF..data, UNstuffed (the stuffing comes next)
            var fields = new List<int> { 0 };                  // SOF
            AppendDemoBits(fields, 0x123, 11);                 // id
            fields.Add(0);                                     // RRS
            fields.Add(0);                                     // IDE
            fields.Add(1);                                     // FDF (recessive = FD)
            fields.Add(0);                                     // res
            fields.Add(1);                                     // BRS (recessive = switch)
            fields.Add(0);                                     // ESI (error-active)
            AppendDemoBits(fields, 9, 4);                      // DLC 9 -> 12 bytes
            int[] payload = { 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF,
                0xFF, 0xFF, 0x55, 0xAA, 0x00, 0xFF };
            foreach (int value in payload) AppendDemoBits(fields, value, 8);

            // the transmitter: after 5 identical bits insert the
            // complement (SOF..last data byte, both phases). The
            // stuffing loop also records the STUFFED index of the BRS
            // bit — the phase switch point — and counts the stuff bits.
            var stuffed = new List<int>();
            int run = 0;
            int last = -1;
            int stuffCount = 0;
            int idxBrs = -1;
            for (int i = 0; i < fields.Count; i++)
            {
                int bit = fields[i];
                if (run == 5)
                {
                    stuffed.Add(1 - last);
                    stuffCount++;
                    // R76 (S17b4-01, the FD face): the stuff bit is a
                    // WIRE bit — it joins the run.
                    last = 1 - last;
                    run = 1;
                }
                if (i == 16) idxBrs = stuffed.Count;   // SOF+id+RRS+IDE+FDF+res+BRS
                stuffed.Add(bit);
                if (bit == last) run++;
                else { run = 1; last = bit; }
            }

            // the gray-coded stuff count + its parity (the CRC's last input)
            int gray = CanFdWire.Gray3(stuffCount % 8);
            var countBits = new List<int>
            {
                (gray >> 2) & 1, (gray >> 1) & 1, gray & 1,
                CanFdWire.Parity3(gray)
            };

            // the CRC-17 over the stuffed stream + the count field...
            var crcInput = new List<int>(stuffed.Count + countBits.Count);
            crcInput.AddRange(stuffed);
            crcInput.AddRange(countBits);
            AppendDemoBits(countBits, CanFdWire.Crc17(crcInput), 17);
            // ...then the fixed stuff bits: the field OPENS with one
            // (R133/S17b2-02 — the complement of the last stuffed wire
            // bit), then one after every complete group of 4 CRC-field
            // bits.
            var body = new List<int> { 1 - stuffed[stuffed.Count - 1] };
            for (int i = 0; i < countBits.Count; i++)
            {
                body.Add(countBits[i]);
                if ((i + 1) % 4 == 0 && (i + 1) < countBits.Count)
                {
                    body.Add(1 - countBits[i]);
                }
            }

            // the wire: stuffed bits at the arbitration rate up to and
            // including BRS, then the data rate (ESI..CRC); the fixed
            // tail (delimiter, ACK, delimiter, EOF) is back at the
            // arbitration rate. <level, isData>
            var wireBits = new List<int>();
            var wireData = new List<bool>();
            for (int i = 0; i < stuffed.Count; i++)
            {
                wireBits.Add(stuffed[i]);
                wireData.Add(i > idxBrs);
            }
            for (int i = 0; i < body.Count; i++)
            {
                wireBits.Add(body[i]);
                wireData.Add(true);
            }
            wireBits.Add(1); wireData.Add(false);   // CRC delimiter
            wireBits.Add(0); wireData.Add(false);   // ACK (acked)
            wireBits.Add(1); wireData.Add(false);   // ACK delimiter
            for (int i = 0; i < 7; i++)             // EOF
            {
                wireBits.Add(1); wireData.Add(false);
            }

            // the two-rate render: 8 samples per arbitration bit,
            // 2 per data bit (125k / 500k at 1 MS/s)
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int i = 0; i < wireBits.Count; i++)
            {
                int samplesPerBit = wireData[i] ? 2 : 8;
                for (int s = 0; s < samplesPerBit; s++) levels.Add(wireBits[i]);
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (i >= levels.Count || levels[i] == 1) ? 1u : 0u;
            }
            return words;
        }

        private static void AppendJtagClock(List<int> tck, List<int> tms,
            List<int> tdi, List<int> tdo, int tmsBit, int tdiBit, int tdoBit, int phase)
        {
            for (int i = 0; i < phase; i++)
            {
                tck.Add(0); tms.Add(tmsBit); tdi.Add(tdiBit); tdo.Add(tdoBit);
            }
            for (int i = 0; i < phase; i++)
            {
                tck.Add(1); tms.Add(tmsBit); tdi.Add(tdiBit); tdo.Add(tdoBit);
            }
        }

        private static uint[] BuildI2sDemo(int depth)
        {
            const int spc = 5;
            var sck = new List<int>();
            var ws = new List<int>();
            var sd = new List<int>();
            int[][] words = { new[] { 0, 0x1234 }, new[] { 1, 0x5678 },
                new[] { 0, 0x0ABC }, new[] { 1, 0x0DEF } };
            AppendI2sSlot(sck, ws, sd, 1, 0, spc, 8);       // the partial lead (WS high)
            foreach (int[] word in words)
            {
                AppendI2sSlot(sck, ws, sd, word[0], 0, spc, 1);   // the delay bit
                for (int k = 15; k >= 0; k--)
                {
                    AppendI2sSlot(sck, ws, sd, word[0], (word[1] >> k) & 1, spc, 1);
                }
            }
            AppendI2sSlot(sck, ws, sd, 1, 0, spc, 3);
            return DemoWords(depth, sck.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return sck[sample];
                if (laneIndex == 1) return ws[sample];
                return sd[sample];
            });
        }

        private static void AppendI2sSlot(List<int> sck, List<int> ws, List<int> sd,
            int wsLevel, int sdBit, int spc, int count)
        {
            for (int c = 0; c < count; c++)
            {
                for (int i = 0; i < spc; i++) { sck.Add(0); ws.Add(wsLevel); sd.Add(sdBit); }
                for (int i = 0; i < spc; i++) { sck.Add(1); ws.Add(wsLevel); sd.Add(sdBit); }
            }
        }

        /// <summary>
        /// The Manchester demo stream (R177): 'ENF' on D0 at 100 kbit/s
        /// (10 samples per bit at 1 MS/s), IEEE 802.3 convention. The
        /// burst starts with a half-bit of idle at the first bit's start
        /// level - the decoder's documented assumption (after an idle
        /// the first transition is the first bit's mid-bit transition).
        /// </summary>
        private static uint[] BuildManchesterDemo(int depth)
        {
            const int spb = 10;
            var levels = new List<int>();
            int[] data = { 0x45, 0x4E, 0x46 };
            bool first = true;
            foreach (int value in data)
            {
                for (int k = 7; k >= 0; k--)
                {
                    int bit = (value >> k) & 1;
                    // R669 (B24): these two were swapped. IEEE 802.3
                    // puts a 0 HIGH-then-LOW (a falling mid-bit
                    // transition) and a 1 LOW-then-HIGH; the lines below
                    // did the exact reverse, which is G.E. Thomas. R661
                    // adjudicated the convention against the standard and
                    // repaired the decoder, the firmware engine, both
                    // SelfTestCases generators, the parity fixture and
                    // the R605 fixture — six wave builders existed and
                    // five were fixed. This one is the sixth. Because the
                    // window also pins ManchesterConventionCombo to
                    // ieee8023 for this demo, the menu item shipped a
                    // stream that decodes to the COMPLEMENT of its own
                    // label: 'ENF' (0x45 0x4E 0x46) came back as
                    // 0xBA 0xB1 0xB9, with no error and no warning,
                    // because nothing in the product compared the demo's
                    // bytes against the name printed beside them.
                    int lo = bit == 0 ? 1 : 0;    // IEEE 802.3: 0 = falling mid-bit
                    int hi = bit == 0 ? 0 : 1;
                    if (first)
                    {
                        for (int i = 0; i < spb / 2; i++) levels.Add(lo);
                        first = false;
                    }
                    for (int i = 0; i < spb / 2; i++) levels.Add(lo);
                    for (int i = 0; i < spb / 2; i++) levels.Add(hi);
                }
            }
            for (int i = 0; i < 40; i++) levels.Add(levels[levels.Count - 1]);
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        /// <summary>
        /// The SMBus demo stream (R177): a Write Byte (0x50, cmd 0x01,
        /// data 0x2A) and a Read Word (cmd 0x07 -> 0x0242, little-endian)
        /// on the I2C wiring (SCL D0, SDA D1, 100 kHz), both with a TRUE
        /// PEC computed with SmbusDecoder.Crc8 - never hand-written.
        /// </summary>
        private static uint[] BuildSmbusDemo(int depth)
        {
            const int half = 5;
            int wbPec = SmbusDecoder.Crc8(new[] { 0xA0, 0x01, 0x2A });
            int rwPec = SmbusDecoder.Crc8(new[] { 0xA0, 0x07, 0xA1, 0x42, 0x02 });
            var scl = new List<int>();
            var sda = new List<int>();
            AppendI2cLevels(scl, sda, 1, 1, 20);
            AppendSmbusTransaction(scl, sda, half,
                new[] { new[] { 0x50, 0, 0x01, 0x2A, wbPec } });
            AppendSmbusTransaction(scl, sda, half,
                new[] { new[] { 0x50, 0, 0x07 }, new[] { 0x50, 1, 0x42, 0x02, rwPec } });
            AppendI2cLevels(scl, sda, 1, 1, 20);
            return DemoWords(depth, scl.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return scl[sample];
                return sda[sample];
            });
        }

        private static void AppendSmbusTransaction(List<int> scl, List<int> sda,
            int half, int[][] segments)
        {
            AppendI2cLevels(scl, sda, 1, 0, half);          // START
            for (int s = 0; s < segments.Length; s++)
            {
                if (s > 0)
                {
                    AppendI2cLevels(scl, sda, 0, 0, half);  // repeated start setup
                    AppendI2cLevels(scl, sda, 0, 1, half);
                    AppendI2cLevels(scl, sda, 1, 1, half);
                    AppendI2cLevels(scl, sda, 1, 0, half);  // RESTART
                }
                int[] segment = segments[s];
                for (int bi = -1; bi < segment.Length - 2; bi++)
                {
                    int value = bi < 0 ? ((segment[0] << 1) | segment[1]) & 0xFF
                        : segment[bi + 2];
                    for (int k = 7; k >= 0; k--)
                    {
                        int bit = (value >> k) & 1;
                        AppendI2cLevels(scl, sda, 0, bit, half);
                        AppendI2cLevels(scl, sda, 1, bit, half);
                    }
                    AppendI2cLevels(scl, sda, 0, 0, half);  // the 9th clock: ACK
                    AppendI2cLevels(scl, sda, 1, 0, half);
                }
            }
            AppendI2cLevels(scl, sda, 0, 0, half);          // STOP setup
            AppendI2cLevels(scl, sda, 1, 0, half);
            AppendI2cLevels(scl, sda, 1, 1, half);          // STOP
            AppendI2cLevels(scl, sda, 1, 1, 20);
        }

        private static void AppendI2cLevels(List<int> scl, List<int> sda,
            int sclLevel, int sdaLevel, int count)
        {
            for (int i = 0; i < count; i++)
            {
                scl.Add(sclLevel);
                sda.Add(sdaLevel);
            }
        }

        /// <summary>Pack demo lane levels into capture words: 'levelAt'
        /// answers the level of (sample, lane); samples past the stream
        /// are idle-zero (D0 idles high in the CAN builder's convention
        /// and that builder does not use this helper).</summary>
        private static uint[] DemoWords(int depth, int streamLength,
            Func<int, int, int> levelAt)
        {
            int total = Math.Max(depth, streamLength + 100);
            var words = new uint[total];
            for (int sample = 0; sample < total; sample++)
            {
                uint word = 0;
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    if (sample < streamLength && levelAt(sample, lane) != 0)
                    {
                        word |= (uint)(1 << lane);
                    }
                }
                words[sample] = word;
            }
            return words;
        }

        /// <summary>
        /// The LIN demo stream (R155c): one frame - a 13-bit-time break,
        /// the delimiter, sync 0x55, PID 0x50 (id 0x10), 2 data bytes and
        /// the classic checksum (computed with Lin.Checksum, never
        /// hand-written). spb = max(10, Fs/19200): classic 19200 baud at
        /// >= 192 kHz, otherwise Fs/10 — never zero samples per bit (at
        /// Fs < 19200 the unscaled floor floored to ZERO and silently
        /// lost the whole frame).
        /// </summary>
        private static uint[] BuildLinDemo(int depth, double rateHz)
        {
            double spb = Math.Max(10.0, rateHz / 19200.0);   // F-42: never <10 samples per bit; classic 19200 above 192 kHz
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            int breakSamples = (int)Math.Floor(13 * spb);
            for (int i = 0; i < breakSamples; i++) levels.Add(0);
            for (int i = 0; i < (int)Math.Floor(2 * spb); i++) levels.Add(1);
            int[] frame = { 0x55, 0x50, 0x2A, 0x01,
                Lin.Checksum(false, 0x50, new[] { 0x2A, 0x01 }) };
            foreach (int value in frame)
            {
                var bits = new List<int> { 0 };
                for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                bits.Add(1);
                foreach (int bit in bits)
                {
                    for (int r = 0; r < (int)Math.Floor(spb); r++) levels.Add(bit);
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        /// <summary>
        /// The 1-Wire demo stream (R155c): a reset (500 us) + presence
        /// (100 us), the 0x33 READ ROM command (write slots), and a
        /// DS18B20-family ROM read back (read slots) with a TRUE CRC
        /// tail (OneWire.RomCrc8) - the same shape the self-test
        /// builder produces.
        /// </summary>
        private static uint[] BuildOneWireDemo(int depth)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            Action<int, int> add = delegate(int value, int samples)
            {
                for (int i = 0; i < samples; i++) levels.Add(value);
            };
            add(0, 500);
            add(1, 20);
            add(0, 100);
            add(1, 10);
            int[] rom = { 0x28, 0x46, 0x8B, 0x2D, 0x05, 0x00, 0x00 };
            var romFull = new List<int>(rom);
            romFull.Add(OneWire.RomCrc8(rom));
            // the command byte: master WRITE slots
            int command = 0x33;
            for (int k = 0; k < 8; k++)
            {
                int bit = (command >> k) & 1;
                int low = bit == 1 ? 6 : 60;
                add(0, low);
                add(1, 70 - low);
            }
            // the ROM: slave READ slots
            foreach (int value in romFull)
            {
                for (int k = 0; k < 8; k++)
                {
                    int bit = (value >> k) & 1;
                    add(0, 3);
                    if (bit == 0)
                    {
                        add(0, 30);
                        add(1, 37);
                    }
                    else
                    {
                        add(1, 67);
                    }
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        /// The I²C demo bus (100 kHz at 1 MS/s = 10 samples per clock,
        /// 5 low + 5 high): idle, WRITE 0x01 and 'B' to address 0x50, idle,
        /// READ one byte 0x7F back from 0x50 (NACK on the last byte), idle.
        /// SCL on lane 0, SDA on lane 1 — the same shape the self-test
        /// builder produces (mirror63-verified timings).
        /// </summary>
        private static uint[] BuildI2cDemo(int depth)
        {
            var seq = new List<uint>();
            int Idle(int samples)
            {
                for (int i = 0; i < samples; i++) seq.Add((1u << 0) | (1u << 1));
                return seq.Count;
            }
            void Start() { seq.Add(1u << 0); }                     // SDA falls, SCL high
            void Stop() { seq.Add((1u << 0) | (1u << 1)); }        // SDA rises, SCL high
            void Bit(int b)
            {
                for (int i = 0; i < 5; i++) seq.Add(b == 0 ? 0u : 1u << 1);
                uint high = (1u << 0) | (b == 0 ? 0u : 1u << 1);
                for (int i = 0; i < 5; i++) seq.Add(high);
            }
            void Byte(int value)
            {
                for (int k = 7; k >= 0; k--) Bit((value >> k) & 1);
            }

            Idle(10);
            Start();
            Byte(0xA0); Bit(0);          // 0x50 W, ACK
            Byte(0x01); Bit(0);          // register, ACK
            Byte(0x42); Bit(0);          // 'B', ACK
            Stop();
            Idle(10);
            Start();
            Byte(0xA1); Bit(0);          // 0x50 R, ACK
            Byte(0x7F); Bit(1);          // read back, NACK (last byte)
            Stop();
            Idle(10);
            while (seq.Count < depth) seq.Add((1u << 0) | (1u << 1));
            return seq.ToArray();
        }

        /// <summary>
        /// The SPI demo bus (mode 0, 100 kHz at 1 MS/s = 10 samples per
        /// clock): one CS-low frame clocking 'E' 'N' out on MOSI (D1) and
        /// 0x2A 0x2B back on MISO (D2); SCLK on D0, CS on D3. The clock
        /// blocks and the CPHA=0 data-drive rule (data changes on trailing
        /// edges) match the mirror64-verified builder.
        /// </summary>
        private static uint[] BuildSpiDemo(int depth)
        {
            const int sclkLane = 0, mosiLane = 1, misoLane = 2, csLane = 3;
            int[] mosi = { 0x45, 0x4E };
            int[] miso = { 0x2A, 0x2B };
            int bits = 16;

            // Clock inside the CS-low window: for CPHA=0 each bit period is
            // [5 samples active (1), 5 samples idle (0)]; the leading edge
            // (rising) lands on each period's first sample.
            var clock = new List<int>();
            for (int b = 0; b < bits; b++)
            {
                for (int i = 0; i < 5; i++) clock.Add(1);
                for (int i = 0; i < 5; i++) clock.Add(0);
            }

            int lo0 = 10 + 5;                       // idle + CS assert
            int lo1 = lo0 + clock.Count;
            int total = Math.Max(depth, lo1 + 5 + 10);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (1u << csLane) | (1u << mosiLane) | (1u << misoLane);
            }
            for (int i = lo0; i < lo1; i++)
            {
                words[i] = (uint)(clock[i - lo0] << sclkLane) | (1u << mosiLane) | (1u << misoLane);
            }

            // Rising (leading) edges at lo0 + 10k; falling (trailing) at
            // lo0 + 10k + 5. CPHA=0 data drive: bit k spans
            // [trailing_{k-1}, trailing_k) — changes on trailing edges.
            for (int lane = 0; lane < 2; lane++)
            {
                int[] bytes_ = lane == 0 ? mosi : miso;
                int laneIdx = lane == 0 ? mosiLane : misoLane;
                for (int m = 0; m < bits; m++)
                {
                    int bit = (bytes_[m / 8] >> (7 - m % 8)) & 1;
                    int a = m == 0 ? lo0 : lo0 + 10 * (m - 1) + 5;
                    int z = m < bits - 1 ? lo0 + 10 * m + 5 : lo1;
                    for (int i = a; i < z; i++)
                    {
                        if (bit == 0) words[i] &= ~(1u << laneIdx);
                        else words[i] |= 1u << laneIdx;
                    }
                }
            }
            return words;
        }

        private int SelectedDepth()
        {
            int index = DepthCombo == null ? 1 : DepthCombo.SelectedIndex;
            return index >= 0 && index < LogicLaws.RecordDepthPresets.Length
                ? LogicLaws.RecordDepthPresets[index] : 10000;
        }

        private static string FormatSeconds(double seconds)
        {
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("F3", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("F3", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("F0", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatRate(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }
        // Keep the XAML entry point in its paired code-behind for the
        // existing lexical handler guards; the preview itself lives in the
        // independent LogicAnalyzerWindow.NativePreview.cs partial.
        private void OnOpenNativeLogicPreview(object sender, RoutedEventArgs e)
        {
            OnNativeLogicPreview(sender, e);
        }

        // ------------------------------------------------------------------
        // R69: collapse/expand the capture options deck.
        // ------------------------------------------------------------------
        private void OnToggleCapturePanel(object sender, RoutedEventArgs e)
        {
            if (CapturePanel == null) return;
            bool open = CapturePanel.Visibility != Visibility.Visible;
            CapturePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UpdateCaptureToggle();
        }

        private void UpdateCaptureToggle()
        {
            if (CapturePanel == null || CapturePanelToggle == null) return;   // during InitializeComponent
            bool open = CapturePanel.Visibility == Visibility.Visible;
            CapturePanelToggle.Content = open ? "\u2699 Capture \u25BE" : "\u2699 Capture \u25B4";
        }

        // D-2 (his order: the menus live UNDER the scroll, the chart owns the
        // window): the DATA FOLD — the decoder stack, the option panels and
        // the tables hide behind the top-right toggle, collapsed by default;
        // the splitter sizes the pane when it is open (the content scrolls
        // inside — the built-up panels never push the chart off screen).
        // F-41: opening the panel means opening the COLUMN too — a panel
        // made visible inside a zero-width column with MinWidth 0 and a
        // collapsed splitter is physically on screen but shows nothing. Every
        // path that "opens" the decode panel goes through this one place.
        private void SetDecodePanelOpen(bool open)
        {
            if (DecodePanel == null) return;
            // R171.1 (his verdict: «پنل رو که می‌بندم، چارت کشیده نمی‌شه»): the
            // column kept its dock width while the panel was collapsed, so the
            // chart never took the space. The width is now REMEMBERED and the
            // column goes to ZERO on close (and its MinWidth with it — a
            // MinWidth of 300 would hold the hole open).
            if (!open && DecodeColumn != null && DecodeColumn.ActualWidth > 0)
            {
                _decodeDockWidth = DecodeColumn.ActualWidth;
            }
            DecodePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (DecodeSplitter != null)
            {
                DecodeSplitter.Visibility = DecodePanel.Visibility;
            }
            if (DecodeColumn != null)
            {
                DecodeColumn.MinWidth = open ? 300 : 0;
                DecodeColumn.Width = open
                    ? new GridLength(Math.Max(300.0, Math.Min(640.0, _decodeDockWidth)))
                    : new GridLength(0);
            }
            UpdateDecodePanelToggle();
        }

        private void OnToggleDecodePanel(object sender, RoutedEventArgs e)
        {
            if (DecodePanel == null) return;
            SetDecodePanelOpen(DecodePanel.Visibility != Visibility.Visible);
        }

        /// <summary>R171.1 (his order: «این دو بخش پایین رو هم آپشنال کن … تو هر
        /// جایی چارت بتونیم در حد حداکثر داشته باشیم»): the record navigator and
        /// the event timeline are independent options. Each strip hides on its
        /// own, and the enclosing row is Auto — so hiding BOTH collapses it to
        /// nothing and the chart grows into the freed height (the lane rail
        /// keeps its own scroll, nothing is squeezed).</summary>
        private void OnToggleDecks(object sender, RoutedEventArgs e)
        {
            if (NavigatorDeck == null || TimelineDeck == null) return;   // during InitializeComponent
            bool nav = NavigatorCheck == null || NavigatorCheck.IsChecked == true;
            bool time = TimelineCheck == null || TimelineCheck.IsChecked == true;
            NavigatorDeck.Visibility = nav ? Visibility.Visible : Visibility.Collapsed;
            TimelineDeck.Visibility = time ? Visibility.Visible : Visibility.Collapsed;
            if (BottomDeck != null)
            {
                BottomDeck.Visibility = nav || time ? Visibility.Visible : Visibility.Collapsed;
                BottomDeck.Margin = nav || time ? new Thickness(0, 8, 0, 0) : new Thickness(0);
            }
            if (HintText != null)
            {
                HintText.Text = (nav || time)
                    ? "Bottom decks: " + (nav ? "navigator on" : "navigator off") + " · "
                        + (time ? "event timeline on" : "event timeline off") + "."
                    : "Both bottom decks are hidden — the chart owns the whole height. Tick navigator or event timeline to bring them back.";
            }
        }

        private void UpdateDecodePanelToggle()
        {
            if (DecodePanel == null || DecodePanelToggle == null) return;   // during InitializeComponent
            bool open = DecodePanel.Visibility == Visibility.Visible;
            DecodePanelToggle.Content = open ? "\u2699 Decoders \u25B8" : "\u2699 Decoders \u25C2";
        }

        private void OnRunOfflineSiProtocolZ3(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.DigitalSiProtocolAndTiAdcResult res = Enf.OcsFFT.Core.Signals.DspPhaseZ1ResearchEngine.RunDigitalSiProtocolAndTiAdcZ1(2.0, 30.0);
            if (HintText != null) HintText.Text = res.DecodedProtocolFrame + " | " + res.Summary;
            Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.RecordRun("LogicAnalyzer", "UART+SI+CDC", "IEEE 1364", res.CdcMtbfYears, 180.0, res.Summary);
        }

        private void OnRunLogicAc3I2cFsm(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.MotorTestsBatteryAndBusAc3Result res = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.RunMotorTestsBatteryAndBusAc3(400.0, 3.2, false);
            if (LogicBoardAc1 != null)
            {
                LogicBoardAc1.Mode = Enf.OcsFFT.App.Controls.DigitalGateMode.MooreFsm101;
                LogicBoardAc1.InvalidateVisual();
            }
            SetDecodePanelOpen(true);   // F-41: panel AND column, never visibility alone
            if (MeasureStatus != null) MeasureStatus.Text = string.Format(CultureInfo.InvariantCulture, "I2C 10k tr={0:F0}ns | UART err={1:F1}%", res.I2c10kRiseNs, res.UartBaudErrorPct);
            if (HintText != null) HintText.Text = res.Summary;
        }
    }
}
