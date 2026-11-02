// =====================================================================
// ENF OcsFFT — App / Views / OscilloscopeWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 4 analog instrument, stage 2: a real scope front-end.
//   * Modes: Rolling (free-run FIFO, stage 4.1) and Triggered — the
//     EdgeTrigger/TriggeredAcquisition engine (Core/Signals) cuts one
//     window per channel out of the REAL stream, aligned on the same
//     absolute sample indices, centred on the trigger sample.
//   * Manual timebase: 10-division window derived from s/div.
//   * Manual vertical: V/div + position per channel on an 8-division
//     graticule (y_display = (raw - position) / Vdiv); "Auto-scale Y"
//     falls back to auto-fitting. Vertical settings apply LIVE.
//   * .enfcap replay: open a capture file into this view (trigger-
//     aligned window in Triggered mode, full decimated view otherwise).
//   * R171 (E4.7): the trigger catalog rides the unified waveform-rule
//     engine (R152-R170) - pulse / runt / glitch / timeout / nth / rise /
//     fall plus the A-then-B combos (delay by time / by events), with
//     holdoff; Window keeps its classic band engine until the unified
//     engine grows a band kind. Live, segmented and .enfcap replay all
//     build through the SAME family factories.
//
// Source config edits while running restart acquisition (probe-rewire
// semantics); trigger settings are read at arm time. The chart is the
// SimpleLineChart façade — this file never touches SciChart.
//
// Stage 4.3 (next): cursors, persistence, XY, digital-side triggering.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;   // R282at part B: the drain worker (Thread/Volatile/ThreadPriority)
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Streams;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core.Ui;
using Enf.OcsFFT.Charting;
using Enf.OcsFFT.Licensing;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow : Window
    {
        private const int MetricCount = 8;
        private const long MaxWindowSamples = 2000000;
        // R280 (his «محدوده به 2ms و کمتر عمل نمی‌کند سلکتور time/div»): the
        // window is SAMPLE-FAITHFUL — as many samples as the s/div asks
        // for, floored only at the trigger engine's own minimum (post >= 1
        // with pre >= 1: TWO samples). The old 256-sample floor was the
        // 2 ms wall itself: at 10 kS/s it pinned every rung from 1 µs to
        // 2 ms/div onto the SAME 256-sample window (2.56 ms/div on the
        // axis — the selector looked dead below 2 ms). Now 2 ms/div = 200
        // samples, 1 ms = 100, ... 20 µs = 2 — the axis follows the knob
        // down to the samples' own span, and BELOW that (the request
        // would be < 2 samples) the window honestly stays 2 samples while
        // the knob readout names it "sample-limited". The drawn polyline
        // IS the linear interpolation between the real samples — the
        // honest display at sub-sample-per-division (no invented shape).
        private const long MinWindowSamples = 2;
        private const int GraticuleHalfDivisions = 4; // 8-division grid

        private static readonly string[] MetricNames =
        {
            "Samples", "Vpp", "Vmin", "Vmax", "Mean", "RMS", "Frequency", "Duty"
        };

        private static readonly double[] VdivValues =
        {
            0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5,
            10, 20, 50, 100, 200, 500, 1000, 2000, 5000
        };
        // R69: the s/div slider walks this 1-2-5 ladder (index 0..18 = 1 uS..1 s).
        private static readonly double[] SdivLadderValues =
        {
            1e-6, 2e-6, 5e-6, 1e-5, 2e-5, 5e-5, 1e-4, 2e-4, 5e-4,
            1e-3, 2e-3, 5e-3, 1e-2, 2e-2, 5e-2, 0.1, 0.2, 0.5, 1.0
            // R282at-B18 (HIS OWN REVERSAL of R282aj's long rungs): the
            // 2/5/10 s/div rungs are CUT. His reasoning: the lowest
            // frequency worth measuring is 1 Hz, and a 1 s/div window
            // (10 s of strip) already holds ten full 1 Hz cycles — the
            // history is enough, the higher rungs served no measurement.
            // The evidence agreed: EVERY 100 kS/s death (B33's two, the
            // clean-EXE death) came during rapid ladders through the big
            // rungs, where the window (20-100 s = 2-10 M samples) exceeds
            // the 4.19 M mirror ring — the over-cap domain. The ladder's
            // own law (the 1-2-5 decades, window = 10 x rung) is
            // untouched; the top rung is 1.0 s = a 10 s window. History:
            // R282aj added these rungs by his order; B18 removes them by
            // his order — both directions are his call, and both are
            // recorded here.
        };

        /// <summary>The current timebase in seconds (slider index -> ladder rung).</summary>
        private double TimebaseSeconds
        {
            get
            {
                if (SdivSlider == null) return 2e-4;   // during InitializeComponent
                return SdivSecondsAtIndex((int)Math.Round(SdivSlider.Value));
            }
        }

        /// <summary>R255-b: a ladder index -> seconds, shared by the UI read
        /// (TimebaseSeconds) and the capture task (RefreshTriggerWindow reads
        /// the volatile _sdivIndex — the only thread-safe shape a WPF slider's
        /// value can take across threads: an int rung, never a volatile
        /// double, which C# forbids on a field).</summary>
        private static double SdivSecondsAtIndex(int index)
        {
            // R62 (S4-05): the silent 200 us fallback hid index bugs. The
            // slider is clamped to the ladder in XAML (Minimum 0, Maximum
            // 18 = 19 rungs) and the session restore assigns through the
            // slider, so a live input is ALWAYS in range — an out-of-range
            // index here is a bug, and bugs surface (the R61 boundary law:
            // refuse loudly, never silently substitute).
            if (index < 0 || index >= SdivLadderValues.Length)
            {
                throw new ArgumentOutOfRangeException("index",
                    "Timebase rung index must be 0.." + (SdivLadderValues.Length - 1)
                    + ", got " + index + ".");
            }
            return SdivLadderValues[index];
        }

        private readonly PerformanceProfile _profile;
        private readonly FpsMeter _fps = new FpsMeter();
        private readonly DispatcherTimer _streamTimer;
        private readonly DispatcherTimer _statusTimer;

        private readonly CheckBox[] _enable;
        private readonly Slider[] _vdiv;       // R68: V/div = stepped slider over the 1-2-5 ladder
        private readonly Slider[] _position;   // R68: position = +/-5 V slider
        private readonly Slider[] _xpos;         // R267: the position pair's horizontal half (divisions)
        private readonly TextBlock[] _xposReadouts;   // R267: the X-position readouts
        private readonly TextBlock[] _vdivReadouts;
        private readonly TextBlock[] _positionReadouts;

        private readonly ISampleSource[] _sources = new ISampleSource[ChannelCatalog.AnalogInputCount];

        // R115 (E2 App adoption): the live device behind the current run
        // (null = every channel is a local synthetic source). Owned by the
        // run: rebuilt on every Start, closed on Stop/window-close — the
        // border lifecycle, driven by the UI.
        private IAcquisitionDevice _runDevice;
        private bool _autoPausedByMaxPerf;
        // R255-b (the stop-path freeze law): the CURRENT run's device
        // teardown task — device.Stop (a wire roundtrip with retries), the
        // finals log, Close and Dispose all run OFF the UI thread, chained
        // one-after-another (a single device lifecycle in flight). The UI
        // thread used to run the whole sequence inline; ENF's freeze log
        // caught it blocking for seconds at every Stop.
        private Task _deviceTeardown;
        // GPT-F06 (the external audit's lifecycle item): the CURRENT
        // device teardown's state machine — the run gate and the fault
        // line read it (a parked chain holds new runs; the fault names
        // its stage). Null when no teardown ever chained.
        private Enf.OcsFFT.Core.Streams.TeardownChain _teardownChain;
        // GPT-F06: the CURRENT drain worker's exit ANNOUNCE — set by the
        // worker's own finally (the report's explicit join state, not a
        // Thread reference + hope). The teardown's drain stage waits THIS,
        // parks on it when the bound expires, and resumes the moment the
        // worker really leaves. Replaced by each spawn (a retiree's
        // finally can never complete a successor's announce — the announce
        // is passed INTO the loop as a parameter).
        private TaskCompletionSource<bool> _drainExitAnnounce;
        // R8-2 (the audit's close-path item): the live device teardowns —
        // a STATIC registry. The window's close NEVER blocks the UI on the
        // board's teardown any more (the old OnWindowClosed Wait(5000)
        // froze the closing UI up to five seconds); the teardown chain
        // serializes sessions on its own (a later Run joins the chain —
        // the ticket law; the window is already closed, nothing on the UI
        // side needs the board). The ONE place a bounded wait is honest is
        // the APP'S EXIT — R255-b's blind-STOP-before-exit law ("a
        // leftover session must not outlive the app"), moved to its owner:
        // App.OnExit drains this registry, bounded, naming any stuck
        // teardown.
        private static readonly object s_teardownLock = new object();
        private static readonly List<Task> s_liveTeardowns = new List<Task>();

        private static void RegisterDeviceTeardown(Task teardown)
        {
            lock (s_teardownLock)
            {
                s_liveTeardowns.RemoveAll(delegate(Task t) { return t == null || t.IsCompleted; });
                s_liveTeardowns.Add(teardown);
            }
        }

        /// <summary>R8-2: the live device teardowns across every scope
        /// window (completed ones pruned) — the App's OnExit drains them
        /// bounded; the window's close never waits.</summary>
        public static Task[] LiveDeviceTeardowns()
        {
            lock (s_teardownLock)
            {
                s_liveTeardowns.RemoveAll(delegate(Task t) { return t == null || t.IsCompleted; });
                return s_liveTeardowns.ToArray();
            }
        }
        private readonly List<DeviceStreamSource> _runDeviceTaps = new List<DeviceStreamSource>();
        // R282at (part A — agents 1 F-10 / 3 F-09): the frozen publishes.
        // The Lists are the UI's build side (attach/detach); the READERS
        // (LiveBacklog, the census drops) enumerate immutable arrays
        // swapped by reference — a worker's foreach can never walk a list
        // the UI is mutating (List<T>.Enumerator's version check throws).
        private volatile DeviceStreamSource[] _runDeviceTapsFrozen = new DeviceStreamSource[0];
        // R251m (the stall wall): the rolling run's pump — a dedicated
        // thread draining the device taps into staging rings, so a
        // UI-thread freeze can never bleed the border ring. The R251-l
        // A/B proved the ~500 ms stalls are environmental (they survived
        // every backend/cap/point-count setting); force-wait ON survived
        // them with drop=0, the cap-30 arm bled 2,449,723 samples when
        // they clustered. The wall makes the survival STRUCTURAL. The
        // stages mirror the taps one-to-one; null/empty = no device run
        // is rolling on the pump.
        private StreamPump _runPump;
        private readonly List<PumpedSampleSource> _runPumpStages = new List<PumpedSampleSource>();
        private volatile PumpedSampleSource[] _runPumpStagesFrozen = new PumpedSampleSource[0];   // R282at: the frozen publish
        // R251p (the fair share): the round-robin drain's per-tick state —
        // the channels registered for the slice law this tick, their
        // remaining per-channel budget, the per-channel "processed
        // anything" flags (the R236 stats ride the phase-2 loop), the
        // common slice length, and the per-channel samples-drained meters
        // (the census's pull= reads the per-second DELTA — a starved
        // channel names itself: pull=480/470/0). Reused — zero per-tick
        // allocation.
        private readonly List<int> _drainRoundChannels = new List<int>();
        private int[] _drainRoundBudget;
        private bool[] _drainRoundProgress;
        private bool[] _drainRoundHadData;
        private int[] _drainStuckTicks;
        private int _drainRoundSliceLen;
        // P1-4 (the audit's wire-hole item): the tap's wire ledger, per
        // channel — the OUTPUT-grid end of the last fed chunk and the
        // rate it landed on. The drain compares each chunk's wire start
        // against it and NAMES the jump (ScopeTapHub.NoteGap) before the
        // post-gap chunk is fed: the tap's holes ARE the mirror's epoch
        // breaks (the same hoisted anchor feeds both — one law, one
        // verdict). A rate change rebases (a new grid never compares
        // against the old one's end); -1/never-set = no wire clock yet.
        private long[] _tapWireEnd;
        private double[] _tapWireRate;
        // R26/V2 S6-03: the anchor's continuity state — the output grid's
        // raw-per-output ratio (D, x2 for HighRes) and the RAW grid's own
        // end. The gap verdict reads the RAW grid (pre-decimation); the
        // output anchor steps by the OUTPUT counter, never by rounding.
        private long[] _tapWireRatio;
        private long[] _tapRawWireEnd;
        // R251s (the lockstep ledger): per-tick flags — which registered
        // channel rides a LOCKSTEP source (the ENF board's pump stages and
        // device taps: one grid position = one instant of EVERY channel).
        // For those channels the drain enforces the board's own law: no
        // channel's trace may lead the least-drained lockstep channel by
        // more than one slice — the drift ENF photographed (traces walking
        // apart second by second until they left the screen, ~2%/s of
        // compounding pull bias in the deficit seconds) is structurally
        // impossible when the UI mirrors the grid it is drawing.
        private bool[] _drainRoundLockstep;
        // R251q (the rotating head): PASS 2's resume index into
        // _drainRoundChannels — the channel the box DENIED leads the next
        // tick's continuation round. Persists across ticks; reset to 0 when
        // a round completes naturally (a completed round owes no one).
        private int _drainRoundHead;
        private readonly long[] _chanPulledTotal = new long[ChannelCatalog.AnalogInputCount];
        private readonly long[] _chanPulledBase = new long[ChannelCatalog.AnalogInputCount];
        private double _lastTimeBoxFraction = StreamDrain.BaseTimeBoxFraction;
        private readonly RunningMeasurements[] _measurements = new RunningMeasurements[ChannelCatalog.AnalogInputCount];
        private readonly TextBlock[,] _cells = new TextBlock[MetricCount, ChannelCatalog.AnalogInputCount];

        // R282at (part A — agent 1 F-14): the run flags are read on
        // every drain tick; post-move the worker must OBSERVE Stop —
        // volatile, like _stopTriggered (the file's own precedent).
        private volatile bool _running;
        private volatile bool _triggerMode;          // current acquisition mode (R282at: volatile — the drain reads it)
        private int _pointsPerTick;
        /// <summary>R251c (the zero-alloc drain law): the live tick's
        /// reused per-channel slice buffers (StreamDrain.SlicePointsPerPull
        /// doubles each — 32 KB, forever under the 85 KB LOH threshold).
        /// The old path allocated a fresh array per pull per channel per
        /// tick; at the drain-law budget (19 800) every one landed on the
        /// Large Object Heap, ~90 LOH allocations/s at three channels, and
        /// the LOH only reclaims in Gen2 — the periodic GC freezes that
        /// made the render FPS see-saw.</summary>
        private double[][] _drainSlice;
        private long _lastTickStart;               // R282af: the elapsed law's clock (0 = a fresh run)
        private double _tickElapsedMs;             // R282af: the CLAMPED elapsed this tick's budget and box rode
        private int _drainTickBudget;              // R282af: the elapsed-aware budget (>= the nominal _pointsPerTick)
        private long _drainCapSum;                 // R282ak: the census's cap= (the slice-quantized budget the ticks granted this second)
        private double _drainMsSum;                // R282af: the drain phase's own census (dms= avg/max)
        private int _drainMsCount;
        private double _drainMsMax;
        private double _tickElapsedMaxMs;          // R282af: the census's etk= (the max elapsed this second)
        private int _drainYieldCount;               // R282ag: the census's yld= (the snapshot law's honest yields)
        // R282at A6 (the slice-boundary seams): the published asks the
        // drain adopts at its tick head — the record window, the fresh
        // acquisition geometry, the fresh deep rings. The UI's mid-run
        // swaps become requests; the fresh-object law survives, the race
        // does not.
        private long _recordWindowPending;
        private double _recordWindowPendingSeconds;   // R5-2: the ask's own span — the cap's naming line needs it frozen beside the ask
        private volatile bool _recordWindowPendingValid;
        private volatile ScopeAcquisition.StreamAverager[] _acqSwapAvgPending;   // R33b: the swap carries STREAM engines (R26/V2 S6-02) — the old types left here broke the App build for seven rounds
        private volatile ScopeAcquisition.StreamEnvelope[] _acqSwapEnvPending;
        private volatile ScopeAcquisition.DeepRing[] _deepSwapPending;
        private int _boxSpentCount;                 // R282ag: the census's boxs= (the box deaths this second)
        // R282at A5 (THE CENSUS STRUCTURAL SNAPSHOT, design law 5): the
        // worker publishes ONE immutable block per tick — the pulled
        // totals CLONE plus the last COMPLETED drain second's own
        // accounting — and the census/heal/ledger read ONE pointer. Per-
        // field volatiles are rejected (no cross-field coherence: the
        // pull= delta and the second-boundary sums must not race). The
        // per-second accounting belongs to the accumulator's thread; the
        // census READS, never resets. Double-buffered, zero alloc
        // steady-state (the spare becomes the next building slot).
        private sealed class DrainStats
        {
            public long[] PulledTotal;      // cloned per publish (the live accumulator stays the writer's own)
            public double DmsSum;           // the completed second's drain-phase census
            public int DmsCount;
            public double DmsMax;
            public double ElapsedMax;       // etk= (the clamp's own evidence)
            public double TickMax;          // tmax=
            public long CapSum;             // cap=
            public int YieldCount;          // yld=
            public int BoxSpentCount;       // boxs=
            public double Seconds;          // the completed second's own length
            // R282at part B (law 5): the live-pull anchor + the drain's
            // acquired rate ride the block — the WORKER owns the writes,
            // the render/meters read the published copy (the old plain
            // fields were UI-thread-only; cross-thread they are a torn
            // double read at the 15 Hz readout / a garbage lookahead).
            public long PullTimestamp;          // R282ah: the last pull's wall clock (the sub-tick anchor)
            public double PullIntervalSeconds;  // R282ah: the MEASURED pull interval (the lookahead)
            public double AcqRateHz;            // R282as: the drain's acquired rate (the meters' honest clock)
            public long PullGeneration;         // R282at-B5: the worker's monotonic publish counter — the composition hook coalesces to the newest unseen one
        }
        private volatile DrainStats _drainStatsPublished = new DrainStats
        {
            PulledTotal = new long[ChannelCatalog.AnalogInputCount]
        };
        private DrainStats _drainStatsSpare = new DrainStats
        {
            PulledTotal = new long[ChannelCatalog.AnalogInputCount]
        };
        private readonly object _drainPublishGate = new object();   // R282at part B: the two-caller publish (UI reset + worker tick)
        /// <summary>R282at part B (law 2): the immutable input snapshot
        /// the UI publishes and the drain worker consumes — every control
        /// the drain body reads (the V/div + position sliders, the channel
        /// X offsets, the show toggles, the math line's own scale, the XY
        /// pair), frozen at ONE instant. Built on the UI thread at run
        /// start and each UI tick head (freshness <= one tick); the worker
        /// takes ONE reference read at its own tick head — a slider drag
        /// mid-run can never tear a half-applied vdiv/position pair into
        /// the transform, and no WPF control is ever touched off the UI
        /// thread.</summary>
        private sealed class DrainInputs
        {
            public double[] Vdiv;            // per channel (the V/div slider)
            public double[] Position;        // per channel (the position slider)
            public double[] XOffsetSeconds;  // per channel (the physical deskew ONLY — R282at-B21: the X-position rides the render's window, never the data time)
            public bool[] Visible;           // per channel (the show toggle)
            public double MathVdiv;          // the math line's own V/div (R261)
            public double MathPosition;      // the math line's own position
            public int XyX;                  // the XY pair's X channel (DisplayMode 1)
            public int XyY;                  // the XY pair's Y channel (DisplayMode 2)
            public int DisplayMode;          // the display combo (a WPF read — the worker never touches the control)
            // E-3 (the audit's R8-1): the chunk's GEOMETRY rides the
            // frozen snapshot too — the worker used to read the raw
            // _decimFactor/_acquireMode/_activeSampleRate fields directly,
            // so a mid-tick mode/rate change left one chunk interpreted
            // with the NEW D and the OLD rate (or any mix) — the fake-epoch
            // / backward-drop class. One snapshot, one grid, per tick.
            public double ActiveSampleRate;   // the run's acquired rate (the chunk's own clock)
            public int DecimFactor;           // the low-rate path's board-to-dial ratio
            public AcquireMode AcquireMode;   // the acquisition mode (the reshaping law)
            public int SincFactor;            // the display sinc factor (DISPLAY-ONLY law; frozen with the rest)
            public int AvgCount;              // GPT-F05: the Average/Envelope depth N (rides the provenance's signature — frozen with the rest)
            public int PointsPerTick;         // R66 (S6-05): the tick's BUDGET rides the frozen snapshot too — the old shape read the raw _pointsPerTick/_activeSampleRate fields for the elapsed-aware box, the slice length and the Generate pull, so a knob turn between two reads built one tick's budget on the NEW rate and its slices on the OLD points (the E-3 geometry law completed for the budget half)
        }
        // the completed-second registers (the writer's own rotation) + the
        // second's anchor
        private double _secDoneDmsSum, _secDoneDmsMax, _secDoneElapsedMax;
        private int _secDoneDmsCount, _secDoneYieldCount, _secDoneBoxSpent;
        private double _secDoneTickMax, _secDoneReadMax, _secDoneStatMax, _secDoneSeconds;
        private long _uiSecAnchor;   // R282at part B: the UI-side census second (rmax/smax rotate here, on the UI thread)
        private double _viewAdvMaxMs;   // R282at-B4 census: adv= — the sub-tick advance's own max (the blank's honest measure, capped at W/8)
        private double _secDoneAdvMaxMs;
        // R282at-B5 (the pull-owned rewrite — agent 3's F-18/F-19, the
        // round's root cause): the worker's publish carries a monotonic
        // PULL GENERATION; the composition hook consumes the newest UNSEEN
        // generation once per pass — the series rewrite becomes pull-owned
        // IN FACT (the old Background-timer path ran it at a measured
        // 9.1/s against 57.5 pulls/s, so the viewport overhung its own
        // series by median 110 ms / max 1442 ms while the span budgeted
        // 48 ms of slide — the whole visible band past the last drawn
        // point: his «زیر 200ms/div هیچی دیده نمی‌شه»).
        private long _drainPullGen;            // the worker's own counter (one per publish)
        private long _lastSeenPullGen;         // the UI's consumed watermark
        private double _drawnSpanRightSeconds = double.NaN;   // B5: the axis rides the DRAWN edge — never ahead of its own pixels
        // R282at-B5 census: utk= (the UI tick's own MAX — the EMA hides
        // one-offs), pmax= (the composition pin path — the only
        // uninstrumented per-frame UI work), srs= (the SERIES' staleness:
        // the mirror's newest minus the drawn span's right — the rewrite
        // cadence's own number).
        private double _uiTickMaxMs;
        private double _secDoneUiTickMaxMs;
        private double _pinPathMaxMs;
        private double _secDonePinPathMaxMs;
        private double _seriesStalenessMaxMs;
        private double _secDoneSeriesStalenessMs;
        // R56 (F-15 phase 2, the census truth): xsa= — the DIRECT
        // series-vs-axis gap the verdict asked for: the axis's right edge
        // minus the drawn span's right edge, RAW (no clamp — a negative
        // overhang is honest; the srs clamp must not leak), max per
        // second. kmax= — the knob's real bill: the max across BOTH halves
        // of its path (the light handler and the settle tick's heavy
        // apply — F-15's second NO-INSTRUMENT: the bill was diluted 10x
        // by the EMA; the raw max is the truth the census owes him).
        private double _axisSeriesGapMaxMs;
        private long _axisSeriesGapSamples;
        private double _secDoneAxisSeriesGapMs;
        private long _secDoneAxisSeriesGapSamples;
        private double _knobPathMaxMs;
        private double _secDoneKnobPathMaxMs;
        // R282at-B6 census tf=: the UI tick's own FIRE COUNT per second —
        // the survival number (utk measures the tick's cost, tf its life:
        // the starved benches read utk=0 because the tick never ran, and a
        // cost meter can never say that).
        private long _uiTickFires;
        private long _secDoneUiTickFires;
        // R282at-B8 (agent 1's dam): the composition hook's single-flight
        // flag — a re-entrant Rendering callback returns instead of
        // stacking a second pass inside the first.
        private bool _inCompositionPass;
        // R282at-B8: the wire burst WARN's own base (the second's gap delta)
        private int _censusWireGapBase;
        private long _secDoneCapSum;
        private long _drainSecAnchor;
        private bool _drainSecOpen;
        // R282at A5 (the heal as a queued request): the census DETECTS the
        // sickness and queues; the RENDER tick performs the rebuild — the
        // ~2 MB/event heal never runs inside the census's own second
        private bool[] _healRequests;
        // R282at-B11 (the rejoin round): the per-channel STALL flags — a
        // channel whose pull plateaued while the run is live (his channel
        // off/on verdict: the frozen trace walked off the live edge for
        // 14-20 s at exactly +1000 ms/s and the heal never fired, because
        // the old gate skipped stalled channels outright). The stall now
        // hides the frozen series past the sick threshold (nothing stale
        // on a live screen) and ARMS the instant heal: the first live
        // pull after the plateau rebuilds the channel in ONE census.
        private bool[] _stalledLines;
        // R282at part B (law 5): the WORKER-OWNED live-pull trio — written
        // by the drain worker, published through the block only. The old
        // plain fields were UI-thread-only; read cross-thread they are a
        // torn double (a garbage lookahead).
        private long _drainPullTimestamp;           // R282ah: the last pull's wall clock (the sub-tick anchor)
        private double _drainPullIntervalSeconds;   // R282ah: the MEASURED pull interval (the lookahead — g50=18ms, not the nominal 16)
        private double _drainAcqRateHz;             // R282as: the drain's acquired rate (the meters' honest clock)
        // R282at part B (law 6): THE DRAIN WORKER. The pull/transform/
        // publish half of the stream tick runs on its own dedicated
        // thread; the UI tick keeps the render/readout half. The
        // generation counter is the retire signal (STOP bumps it and
        // NEVER waits); the join happens in TeardownDevice on the
        // background chain — never on the UI path, never after
        // DetachPump.
        private volatile Thread _drainWorker;   // UI spawns/reads, TeardownDevice (background) joins/nulls (E-1: on a join timeout the reference is RETAINED and the fault named — a stuck drain is never erased) — a reference read is atomic; volatile keeps the knob's grow arm from seeing a dead owner
        // R282at-B6b (his build's CS0420 x7): the generation is NOT
        // volatile anymore — every worker gate reads it through
        // Volatile.Read (the API's own purpose: a fenced read of a
        // plain field), and every bump rides Interlocked.Increment (a
        // full fence — STRONGER than the volatile ++ it replaces; the
        // increments stay UI-thread-only).
        private int _drainGeneration;
        private int _drainTickFaultStreak;   // R282at-B21 (the audit's F-07): consecutive RunDrainTick faults — 10 straight names the run dead, ORDERLY (the app lives)
        // R282at part B (law 2): the frozen inputs + the worker's tick-head
        // snapshot of them (a plain field — the worker is the only reader).
        private volatile DrainInputs _drainInputs;
        private DrainInputs _drainIn;
        private double _pullSpanWidthSeconds = double.NaN;   // R282ai: the width the rendered span covers (the fast-path state gate)
        private double _renderFenceSpanSeconds = double.NaN;   // R282at-B26: the crash fence's window memory (the first render after a change announces itself)
        private double _pullSpanOffsetSeconds = double.NaN;  // R282ai: the history offset of that span
        private int _pullSpanSincFactor = -1;       // R282ai: the sinc factor of that span
        private double _pullSpanRate = double.NaN;  // R282ai: the sample rate of that span
        private double _pullSpanSlideSeconds = double.NaN;   // R282at-B7: the slide of that span (the measured pull interval rides the identity — an interval change rebuilds)
        private long _lastSpanRewriteTimestamp;    // R282at-B7: the slow-sweep cadence's own clock (0 = due now)
        private long _lastSlowSinkRewrite;         // R282at-B47: the sink-slow arm's own 1 Hz clock (0 = first rewrite passes free)
        private double _lastPinnedRight = double.NaN;   // R282ai: the pin guard — a no-op re-pin must not invalidate (a storm's fuel)
        private double _lastPinnedWidth = double.NaN;   // R282ai: the guard's width half (a zoom re-pins even at the same right)
        private double _lastFrameRight = double.NaN;    // R282ai: the PREVIOUS PASS's right — the jump escape reads the per-pass delta (a storm's accumulated slide is not a jump)
        private long _lastPinTimestamp;             // R282ai: the pin cadence clock (the display's own ceiling — 64 fps)
        private int _viewPinCount;                  // R282ai census: pin= — the per-frame viewport pins
        private int _seriesRewriteCount;            // R282ai census: rwr= — the pull-owned series rewrites
        private int _sdivLogIndex = -1;             // R282aj: the crash fence — the knob's rung changes land in the log (a native death leaves no managed trace; the last rung names the act)
        /// <summary>R251f: the CURRENT run's fixed slice length (the tick
        /// budget adapted: min(4096, budget)) — the envelope's constant-
        /// chunk gate matches THIS, not a hard-coded 4096 (the low rates
        /// drain in smaller fixed slices; the pair count per call stays
        /// constant, the zero-alloc whole-array contract holds). -1 = the
        /// legacy/variable path (the envelope must not match).</summary>
        /// <summary>R251e (the render-density law): the per-channel display
        /// decimators + their EXACT-LENGTH pair buffers. A gated FIXED
        /// slice (the budget-adaptive per-run constant) completes a
        /// constant pair count per stride, so the pair arrays are
        /// whole-appended (zero per-call allocation, verified API
        /// shapes); they are rebuilt only when the timebase or the rate
        /// moves the stride.</summary>
        // R251e fix: NO parallel chart-stream counter exists — the chart's
        // own stream position is the single source of truth and the pairs
        // re-anchor onto it EVERY call (the parallel counter was the root
        // of the R251 board round's one SciChart "unsorted in the
        // X-Direction" throw: a mid-run divorce of the two counters could
        // land a pair behind the series' last X).
        // R251c: the GC readout baselines (the confirmation instrument —
        // a non-zero Gen2 rate during a stutter is the LOH theory proven
        // on the spot).
        private long _runStartTickMs;   // R251f: the flow census t=0
        /// <summary>R251i: the last ~64 census lines (one per second of a
        /// rolling run) — Tools > Copy performance census puts them on the
        /// clipboard. A report that carries its own build id can never
        /// silently be from a stale build.</summary>
        private readonly Queue<string> _censusLines = new Queue<string>();
        // R251j: the tap overflow rate (samples the ring lost because the
        // render stalls starved the ticks — the R251-i census had the ring
        // PINNED at capacity and 1,020,729 samples overflow-dropped while
        // every app phase read small). Reported per second as drop=.
        private long _censusDropBase = -1;
        private long _censusDgramBase = -1;   // R282: the rx= meter's per-second base (datagrams)
        private long _censusByteBase = -1;    // R282: and payload bytes
        private int _censusCaptureBase;   // R255-a: the trigger census's per-second capture meter
        private int _gc0Base, _gc1Base, _gc2Base;
        private long _gcBaseTickMs;
        private double _gc0Rate, _gc1Rate, _gc2Rate;
        // R251g (the phase profiler): the per-second WORST cost of every
        // named UI-thread phase. The FPS average hides the dips (one 200 ms
        // stall reads as "48 FPS"); the census line prints these maxima
        // beside fmax (the worst frame gap) — one run, and the dip's owner
        // has a name: tmax = the drain tick, rmax = the 15 Hz readout,
        // smax = the status refresh, ovmax = the overview envelope.
        private double _secTickMax, _secReadMax, _secStatMax;
        private int _enabledCount;
        private double _activeSampleRate;

        /// <summary>R282am (his «چرا در ADC 8 بیت اجرا نمیشه» bench): the
        /// RUN's own acquisition law — bits, sampling window, transfer —
        /// frozen at Run start (the combos can twist mid-run; the census
        /// must name what is RUNNING, not what is selected). One token,
        /// one field, appended to every census line — his 2ch x 1.1 MS/s
        /// bench could not be answered "what resolution was I running"
        /// from the log, and the answer would have closed the case in one
        /// line (the refusal is the CHANNEL COUNT x RATE wire budget,
        /// never the bits).</summary>
        private string _runAcqCensusToken = "";

        // Triggered acquisition state (arm-time snapshot). The
        // generation counter invalidates dispatcher callbacks that a
        // STOPPED trigger task may still have queued (BeginInvoke is
        // asynchronous; the old task can outlive its Stop by one callback).
        private volatile bool _stopTriggered;
        private volatile int _triggerGeneration;
        private Task _triggerTask;
        // R24/V2 S5-03: the AUTO sweep handoff's owner gate — while a
        // handoff is in flight (worker waits the old capture task, then
        // marshals back), no new tick may start another one. This gate
        // REPLACES the old `if (_stopTriggered) return;` tick head, which
        // would deadlock the retry path: a wedged task keeps the flag up,
        // and the tick must still be able to retry the handoff.
        private volatile bool _autoHandoffInFlight;
        // R255-b/R282k: coalesce displays without separating a captured
        // result from its generation and producer lease. Two volatile fields
        // can otherwise pair an old capture with a newer generation.
        private sealed class TriggerDisplay
        {
            public readonly TriggeredCaptureResult Capture;
            public readonly int Generation;
            public readonly ScopeTapProducer Producer;
            public readonly ChannelFrontEndState[] FrontEnds;
            public readonly long SubscriptionEpoch;
            public TriggerDisplay(TriggeredCaptureResult capture, int generation, ScopeTapProducer producer,
                ChannelFrontEndState[] frontEnds, long subscriptionEpoch)
            {
                Capture = capture; Generation = generation; Producer = producer; FrontEnds = frontEnds;
                SubscriptionEpoch = subscriptionEpoch;
            }
        }
        private TriggerDisplay _latestCapture;   // Volatile.Read / CAS only
        private int _displayQueued;   // 0 = free, 1 = a display callback is queued
        // R255-b: the run's trigger task, handed to the background device
        // teardown (the UI thread no longer Waits it at Stop — the teardown
        // task joins it before it closes the device border).
        private Task _stoppingTriggerTask;

        // R106 (E1.5): history ring + segmented acquisition state. The two
        // dictionaries carry per-entry provenance that the dense Core entry
        // cannot: which scope channels the dense arrays map back to, and the
        // trigger offset inside the window (for an honest t0 on reload).
        private readonly HistoryStore _history = new HistoryStore(100);
        private readonly Dictionary<int, int> _historyTriggerOffsets = new Dictionary<int, int>();
        private readonly Dictionary<int, int[]> _historyChannelMap = new Dictionary<int, int[]>();
        private bool _segmented;
        private int _segmentCount = 8;
        private volatile bool _singleShot;   // R282at: volatile — the drain reads it
        private int _restartTicket;   // R282l: a queued teardown-waiting restart dies on any newer start
        private bool _startDeferArmed;   // R62 (S5-09): ONE auto-retry per Run — a second press gets the honest refusal
        private bool _startBusyRefusal;   // R100: TryBuildSources' LAST refusal was the BUSY one (UI thread only — both callers are button paths); only that verdict re-asks the defer law
        private System.Windows.Threading.DispatcherTimer _singleArmTimer;   // R282m: the single's armed watchdog
        private volatile bool _singleRollingPending;   // R269: the one-window rolling single (R282at: volatile)
        // R282at (agent 3 F-08, the self-join law): the single's auto-stop
        // SIGNALS here — the UI half performs the Stop. Never Stop() from
        // inside the drain.
        private volatile bool _singleAutoStopPending;
        private int _decimFactor = 1;         // R270: the low-rate path's board-to-dial ratio
        private int _captureCount;
        private readonly object _triggerOptionsGate = new object();
        private int _trigChannel;
        private double _trigLevel;
        private TriggerEdge _trigEdge;
        private TriggerCoupling _trigCoupling;      // R180: DC/AC/Noise/HF
        private double _trigBand = 0.05;            // R180: the noise-reject band (V)
        private int _trigStable = 2;                // R180: the HF-reject width (samples)
        // Stage 4.3 advanced trigger config; R171 (E4.7): the family
        // catalog now rides the unified R152-R170 engine (WaveformRuleStream
        // / SequenceTrigger / EventCountTrigger). The Window band trigger
        // keeps its stage-4.3 engine until the unified engine grows a band
        // kind. Type indexes are STABLE (persisted as "trig.type"):
        // 0 edge, 1 pulse, 2 window, 3 runt, 4 glitch, 5 timeout,
        // 6 nth, 7 rise, 8 fall, 9 A->B time, 10 A->N x B events.
        private int _trigType;
        // R282at-B24: setup & hold (the V4 report's one new trigger)
        private double _shSetup;
        private double _shHold;
        private double _shDataLevel;
        private int _shDataChannel;
        private SetupHoldFeed _setupHoldFeed;        // non-null only while type 11 is armed
        private int _setupHoldDataChannel;
        private PulseCondition _pulseCondition;
        private double _pulseMin;
        private double _pulseMax;
        private WindowEvent _windowEvent;
        private RuntDirection _runtDirection;
        private double _trigLower;
        private double _trigUpper;
        private double _glitchMax;
        private WaveformPolarity _glitchPolarity = WaveformPolarity.Either;
        private double _timeoutSeconds;
        private int _nthEdgeCount = 2;
        private double _rfMin;
        private double _rfMax;
        private double _cmbLevelA;
        private bool _cmbRisingA = true;
        private double _cmbLevelB;
        private bool _cmbRisingB;
        private double _cmbWindowSeconds = double.PositiveInfinity;
        private int _cmbEvents = 2;
        private double _holdoffSeconds;
        private int _preSamples;
        private int _postSamples;
        private string _lastTriggerStatus = "";

        // Loaded capture (.enfcap replay).
        private CaptureData _loadedCapture;
        private string _loadedFileName;

        // Stage 4.4: cursor positions (seconds / volts); updated by drags.
        private double _cursorTimeA = -0.001;
        private double _cursorTimeB = 0.001;
        private double _cursorVoltC = -0.5;
        private double _cursorVoltD = 0.5;

        // R47 — rolling-mode cursor slide: in rolling mode the X axis is
        // ABSOLUTE time since Run, so fixed-position A/B cursors drift
        // off-screen within seconds (the R46 hands-on finding). A/B now
        // ride the live edge at a fixed offset; user drags suspend the
        // slide briefly and re-anchor the offsets on release.
        // Stage 4.5: display modes (X-Y · persistence).
        private const int PersistXBins = 256;
        private const int PersistYBins = 200;
        // R234 (the industrial-perf law): the persistence carry is a RING
        // now. The old List evicted from the FRONT — every tick did
        // RemoveRange(0, ...) shifting the whole window. The ring evicts
        // in O(1). (The X-Y carry's ring is RETIRED — R282at-B50: the
        // X-Y pair reads the stream mirrors now, index-true; see
        // TrySnapshotXyPair.)
        private ScopeAcquisition.DeepRing[] _persistRings;
        private int _persistRingCap;
        private readonly object _persistRingGate = new object();   // R282at-B52: the rebuild gate — the worker appends, the UI rebuilds, never unsynchronized
        private long _persistDroppedWindows;   // R282at-B52: the honest drop meter (stale windows the bounded drain could not afford)
        private int _persistDropWarnMs;        // the drop warn's once-per-second gate
        private double[] _lastFiniteView;      // R282at-B53: per-channel hold-last memory — the finite law's boundary state
        private long _finiteSubstituted;       // R282at-B53: the audit counter (every substitution is named in the WARN)
        private int _finiteWarnMs;             // the finite WARN's once-per-second gate
        private double[] _persistWindowScratch;
        private int _persistWindowScratchCap;
        private PersistenceMap _persistenceMap;
        private long _persistPaintedCount;             // R282at-B54: census pcnt= — windows the phosphor actually painted this second
        private long _xyCensusWindow;                  // R282at-B54: census xyw= — the window the last RenderXy used
        private int _xyCensusGuard;                    // R282at-B54: census xyg= — the chart's guard bits at that call
        private int _xyCensusN;                        // R282at-B54: census xyn= — the points that call landed
        private int _displayWindowSamples = 2000;

        // Stage 4.6: DeepMeasure inputs. Rolling keeps a bounded raw buffer
        // per channel (volts, newest kept); triggered keeps the last window;
        // file mode analyses the full capture directly.
        private const int DeepBufferCap = 1000000;
        // R232: the deep buffer is a RING — the List's RemoveRange(0, ...)
        // moved up to 8 MB per tick once full; the ring never moves more
        // than the chunk itself (mirror_r232: ~200x less copying).
        private readonly ScopeAcquisition.DeepRing[] _deepBuffer;
        // R65 (S7-04): the deep ring's SEAM LEDGER — _deepFedTotalR65
        // counts every sample ever fed to the ring (both feed sites: the
        // rolling drain and the AUTO sweep), _deepSeamsR65 queues the
        // fed-count positions where a seam landed (a wire hole, a grid
        // rebase — ANY discontinuity the anchor named). DeepMeasure maps
        // them into the snapshot's own coordinates and refuses to
        // measure across one; the queue is pruned to the ring's window
        // at every feed (a seam that fell out with the samples it tore
        // is GONE, not remembered) and hard-capped as the safety valve.
        private long[] _deepFedTotalR65;
        private Queue<long>[] _deepSeamsR65;

        // R282at-B46 (the stage-C verdict instrument): OCSFFT_CHART_SINK=off
        // severs the SciChart data path (the stream render pass + the heals)
        // while the wire, staging, drain, render tick and censuses all keep
        // running at full rate — the pipeline bisect the net10 autopsy
        // demands: coreclr!plan_phase died on the SAME config as CLR 4.8's,
        // so the heap corruptor is runtime-independent, and the chart data
        // path is the prime suspect.
        private static readonly string ChartSinkMode =
            (Environment.GetEnvironmentVariable("OCSFFT_CHART_SINK") ?? string.Empty).Trim().ToLowerInvariant();
        private static readonly bool ChartSinkOff = ChartSinkMode == "off";

        // R282at-B47 (the rate arm of the bisect): OCSFFT_CHART_SINK=slow
        // keeps the FULL chart data path alive (snapshot + fold + the
        // SciChart Clear+Append handoff) but rewrites the series at most
        // 1x/s instead of the ~16-20x/s of the death config. B54 proved the
        // corruptor lives in this path; slow answers WHETHER it needs the
        // sustained high-frequency ingestion (a race inside SciChart between
        // Append and its own render-loop read) or corrupts even at 1 Hz
        // (accumulating). Survive = race; die = accumulating. Either bit
        // goes straight into the SciChart bug report.
        private static readonly bool ChartSinkSlow = ChartSinkMode == "slow";

        // R282at-B49 (the payload-cap arm): OCSFFT_CHART_SINK=budget:N keeps the
        // full path at full rate but caps the fold's point budget at N
        // pts/line (the payload scales with the budget). B56 proved the
        // PAYLOAD is the corruptor (2-point stub survived the full churn);
        // this arm finds the safe threshold — and if a visually-fine cap
        // survives, it IS the interim safe mode while SciChart fixes the bug.
        private static readonly int ChartSinkBudgetCap = ParseBudgetCap(ChartSinkMode);

        // GPT-F13: the grammar lives in Core now (AppendPointCap.Parse — the
        // ONE definition the App and the chart's Append boundary share).
        // The honest changes: the cap is POINTS (the payload's own unit; the
        // pre-F13 arm clamped BUCKETS while this log said "pts/line" — the
        // envelope's two-points-per-bucket doubled every number, so the old
        // budget:4096 is this arm's budget:8192); a cap below the envelope's
        // 4-point floor is REFUSED, and so is garbage — a typo never
        // silently becomes 2048 anymore.
        private static int ParseBudgetCap(string mode)
        {
            return Enf.OcsFFT.Core.Streams.AppendPointCap.Parse(mode);
        }
        // R232: the acquisition modes (the researched canon) + the hot-path
        // scratch (no per-tick allocation: the transform buffers, the math
        // dictionary, the raw-tick jagged, the stats tail)
        private AcquireMode _acquireMode = AcquireMode.Sample;
        private int _avgCount = 16;
        private ScopeAcquisition.StreamAverager[] _avgers;   // R26/V2 S6-02: the STREAM engines — the time-domain law for a continuous run
        // R282as: the lossless low-rate decimator (per-channel carry) and
        // the measurement stream's OWN rate (the acquire-mode law — the
        // meters' honest clock; 0 = the drain has not spoken this run)
        private AveragingDecimator[] _decimators;
        private double _acqRateHz;
        // The hub lease belongs to the run, not to a later header observed
        // by an asynchronous producer. Rolling workers retain their own copy.
        private ScopeTapProducer _tapProducer;
        // R235 (the researched gap list): THE VERTICAL CHANNEL — the
        // per-channel front end (probe -> coupling -> BW limit -> invert)
        // and the ENVELOPE acquisition. Everything downstream (chart,
        // cursors, DMM, measurements, recorder, deep buffer, X-Y,
        // persistence, math) sees the CONDITIONED volts.
        private ScopeChannel[] _chanCfg;
        private ScopeAcquisition.StreamEnvelope[] _envelopes;   // R26/V2 S6-02: the sliding-window min/max envelope

        // R236 — THE COMPLETION SET: sin(x)/x display reconstruction, the
        // acquisition statistics (+trend/histogram), Ref A, deskew, the
        // memory depth, the A-B zoom window and AUTO trigger.
        private int _sincFactor;                        // 0 off, else 2/4/8 (DISPLAY-ONLY law)
        private AcquisitionStats[] _acqStats;           // Vpp over acquisitions (Welford)
        private RunningMeasurements[] _tickMeas;        // this acquisition's own numbers
        private ScopeAcquisition.DeepRing[] _trendRing; // the last 512 acquisitions' Vpp
        private double[] _refA;                         // the stored reference (raw volts)
        private int _refACh;
        private int _refAState;                         // 0 off · 1 show · 2 live - ref
        // R29/V2 S4-02: the reference's own grid — the acquired stream's
        // clock and the mode that shaped it, frozen WITH the volts. The
        // old shape kept only the samples, and the difference silently
        // subtracted two different sample grids after a rate/decim/mode
        // change. The latch fires the expired hint ONCE per episode.
        private double _refARateHz;
        private AcquireMode _refAAcqMode;
        private bool _refAExpired;
        private bool _trendOn;
        private double[] _chanSkew;                     // per-channel deskew (seconds)
        private int _deepBufferCap = 1000000;           // the memory-depth option
        private double[] _zoomScratch;
        // R25/V2 S5-05: the reference-overlay scratches — REUSED, rebuilt
        // only when the reference's length changes (the old DrawRefA
        // allocated up to three window-sized arrays on EVERY tick: at a
        // slow timebase that is 24 MB per tick of LOH churn)
        private double[] _refAxScratch;      // the sample-index axis (length-pure)
        private double[] _refALiveScratch;   // the live tail snapshot
        private double[] _refADiffScratch;   // the sample-aligned difference
        private bool _zoomOn;
        // Optional full-file Zoom preview only; it never replaces raw
        // measurement/export data or the live/large-file display path.
        private readonly CapturePyramidSlot _fileZoomPyramid = new CapturePyramidSlot();
        private bool _fileZoomPyramidClosed;
        private bool _autoMode;                         // Triggered (auto): the free-run fallback
        private int _lastWindowAt;                      // AUTO's watchdog clock
        private DispatcherTimer _autoTimer;
        private double[][] _transformScratch;
        private double[][] _drainTransformScratch;   // R282at A6 (agent 1 F-20): the drain's OWN fork — the UI's display paths (DrawZoom was the one live sharer) never read the buffer the drain is writing
        // R255-a (the math continuity law, BUG-012): the rolling math channel
        // rides the SLICE law — every ProcessAcquiredChunk return this tick
        // lands in a per-channel REUSED buffer (no legacy whole-chunk pulls,
        // no per-tick dictionary churn), and the tick's append evaluates the
        // COMMON PREFIX (MathEngine.EvaluateCommonPrefix): a channel whose
        // ring held no complete slice this tick PAUSES the line instead of
        // throwing, and a thrown formula is no longer killed by a transient
        // (only a persistent 2-second failure streak disables it — ENF's
        // "the sum appears for a moment and goes").
        private double[][] _mathTickBuf;        // per channel, grown geometrically, reused
        private int[] _mathTickLen;             // the filled prefix length per channel
        private string[] _mathTickNames;        // "CH1"/"CH2", parallel to the buffers
        private int _mathFailStreak;            // consecutive failed evaluates (240 ticks ~ 2 s disables)
        // R255-b (BUG-016, the math time-alignment law): the math channel is
        // fed through per-channel PENDING QUEUES with ABSOLUTE sample numbers
        // (the run origin — the same origin the chart's stream positions
        // zero at). The old per-tick buffers were reset every tick, so a
        // channel that finished its slices one round later had its extra
        // samples DROPPED and the evaluated prefix never spanned a tick
        // boundary — and line 5 was appended on its OWN sample counter,
        // which paused with every drop and re-zeroed with every formula
        // re-apply: the math trace drifted into its own time region. Now
        // every fed sample waits for its partner (an unpaired tail stays
        // queued and pairs next tick), the evaluation runs over the ALIGNED
        // OVERLAP of the queues (the latest channel's start; earlier samples
        // of the others have no partner and are consumed as stale), and the
        // result is appended at the channels' absolute index
        // (AppendStreamAnchored) — math draws ON the channels, and its gaps
        // are honest holes, never compressions.
        private double[][] _mathPendBuf;        // per channel: the pending (unpaired) samples
        private int[] _mathPendLen;             // the filled length per channel
        private long[] _mathPendStart;          // absolute index of [0] (valid while len > 0)
        private long[] _mathFedTotal;           // absolute fed count — the anchor source
        // R272b (his thrice-reported math gap — now a NUMBER, not an
        // eyeball): the absolute end index of the last math append; the
        // status line prints the lag behind the most-fed operand (math=)
        // and the inter-channel fed spread (mspread=) while a formula is
        // live — the two numbers that split the root: mspread big = the
        // pending-queue pairing; mspread 0 with math big = the render or
        // anchor side.
        private long _mathLastEndIndex;
        private const int MathPendingCap = 1 << 19;   // 512k samples/channel: a starved operand cannot grow its partner's queue forever
        // R255-a (the channel continuity law, BUG-013): toggling a channel is
        // DISPLAY-ONLY while a run is live — the trace hides instantly; the
        // acquisition, the measurements and the census keep running (the
        // channel still streams — hiding it must not lie about the wire, and
        // it must never STOP the run). The DEVICE channel set is fixed at Run
        // and renegotiated at the next Run.
        private bool[] _chanVisible;
        private double[] _statsTail = new double[4096];
        private int _readoutTickMs;   // the live readout throttle (66 ms = ~15 Hz)
        private int _readoutDueMs = 66;   // R282at-B3: the ADAPTIVE due interval (max(66, 3x the last measured read) — a heavy readout backs off instead of starving the render)
        // R282at-B3 (the meter-window memo): ONE ring-tail copy per channel
        // per readout refresh — the refresh's owner bumps the stamp; the
        // DMM + the stats probe + the stats rows share the same array.
        private long _meterWinStamp;
        private long[] _meterWinCacheStamp;
        private double[][] _meterWinCache;
        private double[] _meterWinCacheT0;
        private double[] _meterWinCacheSpan;
        // Jagged array: the rank specifiers are REQUIRED — 'new double[4]'
        // would be a double[4] (four doubles!), not four double[] slots.
        private readonly double[][] _deepWindow = new double[ChannelCatalog.AnalogInputCount][];   // R253: the two-channel law
        private bool _deepWindowFullRate;   // R173: false on the decimated full view (the search must not feed strided samples at the true rate)
        private long _deepWindowFileStart = -1;   // retained-file grid start of a full-rate file window, never a reconstructed timestamp
        // Provenance of a full-rate file window. Identity catches replacement,
        // not edits inside an array; callers must still keep input stable.
        private double[] _deepWindowFileSamples;
        private double _deepWindowFileRate;
        // R278 (his Single verdict: «سینگل Time Division رو اعمال نمی‌کنه —
        // مجبورم تیک اوورویو بذارم»): the FROZEN RECORD of the last
        // triggered capture, kept whole (the deep window is the DRAWN
        // slice and may shrink with the knob; the record never does) +
        // each channel's trigger index in it. A stopped timebase turn
        // re-renders the record at the new s/div (RedrawFrozenRecord) —
        // the bench-scope law he asked for, no Overview dance.
        private readonly double[][] _frozenRecord = new double[ChannelCatalog.AnalogInputCount][];
        private readonly int[] _frozenPre = new int[ChannelCatalog.AnalogInputCount];
        private int _deepGeneration;   // guards async DeepMeasure results

        // R192 (batch 2, gaps A4+A5): the DMM face + the disk logger.
        private readonly DispatcherTimer _dmmTimer;
        private readonly DiskLogger _dmmLogger = new DiskLogger();

        // Stage 4.7: deep memory — streaming disk recording + big-file lazy open.
        private DeepRecorder _recorder;
        private int _recChannel;
        // R30/V2 S7-03: the segmented recording — a .enfcap carries ONE
        // sample grid, so a mid-run rate change ROLLS to a fresh file.
        // The arm-time name is the base; the rolls hang off it as
        // -part2, -part3, …; the stop hint reports the whole run.
        private string _recBasePath;
        private int _recSegment = 1;
        private long _recSamplesAll;
        // R30/V2 S7-03: the recorded grid's OWN identity — the rate AND
        // the geometry that shaped the samples (the mode's reshaping,
        // the decimator, the average depth). A same-rate mode change
        // (Sample -> PeakDetect) keeps the clock but changes what an
        // index IS; the roll's verdict rides all four.
        private AcquireMode _recAcqMode;
        private int _recDecim = 1;
        private int _recDepth;
        private const long BigFileLazySamples = 4000000;   // > 4 M samples: header-only open
        private string _loadedBigPath;
        private long _loadedBigCount;
        // Exact observed header/length for this open, not an authenticated
        // file identity and not proof against same-header payload edits.
        private CaptureFile.CaptureHeaderInfo _loadedBigHeader;
        private bool _lazyDisplayFailed;   // preserve the read failure instead of overwriting it with an open-success hint

        // R22/V2 S7-02: the big-file trigger scan is a BACKGROUND job —
        // Task.Run + cancel + progress (the OnDeepMeasure pattern); the UI
        // thread never walks the payload. The job is owned by its IDENTITY
        // (file + trigger fingerprint), not by each render: a V/div
        // re-render reuses the cached hit and never re-reads the disk.
        private int _lazyScanGeneration;                  // the screen's owner — a delivery with a stale generation is dropped
        private CancellationTokenSource _lazyScanCts;     // cancels the in-flight disk walk (Esc, re-open, Clear, Go, Run, close)
        private string _lazyScanRunPath;                  // the RUNNING job's identity (path, count, fingerprint)...
        private long _lazyScanRunCount;
        private string _lazyScanRunFingerprint;
        private string _lazyScanPath;                     // ...and the COMPLETED scan's cache identity
        private long _lazyScanCount;
        private string _lazyScanFingerprint;
        private long _lazyScanHit;                        // >= 0 hit; -1 none; -2 cancelled; -3 incomplete chunk; -4 refused/failed
        private string _lazyScanFailure;                  // actual failure of the current completed scan, if any
        // R108 (S17a-04): the deep view's envelope upgrade — the truth
        // reader's landing gear (the generation gate + the identity cache)
        private int _deepEnvGeneration;                   // the screen's owner — a delivery with a stale generation is dropped
        private CancellationTokenSource _deepEnvCts;         // cooperative cancellation of this view's envelope walk
        // CancellationTokenSource.Dispose is not concurrent-safe with Cancel.
        // The UI cancels while the worker disposes, so serialize only those
        // operations; neither the disk read nor the Dispatcher runs under it.
        private readonly object _deepEnvCtsGate = new object();
        private string _deepEnvRunPath;                   // the in-flight truth pass's identity (path, maxPoints)
        private int _deepEnvRunMaxPoints;
        private string _deepEnvPath;                      // the COMPLETED envelope's cache identity
        private int _deepEnvMaxPoints;
        private double[] _deepEnvValues;
        private long[] _deepEnvIndices;
        private int _deepEnvStride;
        private int _deepEnvHiddenBuckets, _deepEnvEdgeBreakBuckets;
        private string _deepEnvFailPath;                  // failed pass cached for this open and budget
        private int _deepEnvFailMaxPoints;
        private string _deepEnvFailMessage;               // the actual failure, not every exception mislabeled as a checksum mismatch
        private int _refReadGeneration;                   // reference delivery owner (a newer click wins)
        private bool _refReadPending;                     // UI-owned, including a queued delivery
        private System.Threading.CancellationTokenSource _refReadCts;
        private readonly object _refReadCtsGate = new object();

        // Stage 4.9: export + reference overlay.
        private int _exportGeneration;
        private double _lastWindowT0;
        private double _lastWindowSpanSeconds;   // R268: the single's on-screen re-assert

        // R123b (E3.1 UI): the pass/fail waveform mask — parsed from the
        // options deck, evaluated against every triggered window. The
        // overlay is redrawn on segment CHANGE only; per window the scope
        // does evaluate + verdict text + a throttled marker refresh (the
        // per-window annotation rebuild was ENF's freeze — catch #27).
        private readonly List<MaskSegment> _maskSegments = new List<MaskSegment>();
        private bool _maskValid;
        private string _maskParseError = "define at least one segment.";
        private string _maskOverlaySignature = "";
        // R67 (S8-04): the mask-fail save queue — the WRITE leaves the UI
        // thread (DisplayTriggered -> DrawMask -> FeedMaskVerdict used to
        // write up to 16 MB of .enfcap SYNCHRONOUSLY on every pass->fail
        // transition, on the UI thread). One background worker, FIFO (the
        // evidence's own order), bounded at 4 pending jobs: a flood drops
        // the NEWEST (the earliest failures are the evidence that
        // matters), every drop counted and named; the window array rides
        // by reference — the next capture REPLACES _deepWindow[ch], it
        // never mutates the handed array in place.
        private sealed class MaskSaveJobR67
        {
            public string Path;
            public CaptureData Data;
        }
        private readonly object _maskSaveGateR67 = new object();
        private Queue<MaskSaveJobR67> _maskSaveQueueR67;
        private bool _maskSaveWorkerRunningR67;
        private int _maskSaveDroppedR67;
        private const int MaskSaveQueueCapR67 = 4;
        private DateTime _lastMaskMarkerRefresh = DateTime.MinValue;
        private const double MaskMarkerRefreshSeconds = 0.25;   // fail markers at most 4x/s
        private const int MaskMaxFailMarkers = 8;
        // R186: the on-fail actions — the WHEN policy (edge rule) + the
        // event archive. The settings are read LIVE from the checkboxes
        // at every verdict (the panel is the source of truth).
        private readonly MaskActionPolicy _maskPolicy = new MaskActionPolicy();
        private MaskEventLog _maskEvents = new MaskEventLog();
        private double[] _refSamples;
        private long[] _refIndices;   // null for a full-rate ref; source indices for a sparse envelope
        private bool _refSparseProtected; // only the verified, complete-ledger projection owns gap mode
        private int _refSparseHiddenBuckets, _refSparseEdgeBreakBuckets;
        private int[] _refSeams;      // validated retained indices for a full-rate ref; null for sparse/no ref
        private string _fileTraceNote; // current file trace's display limits/refusal
        private string _zoomTraceNote; // current file Zoom selection and display limits/refusal
        private string _mathTraceNote; // current file Math guard, independent of transient status
        private string _refDisplayNote; // current reference trace's display limits/refusal
        private string _refTriggerNote;  // current reference alignment refusal, if any
        // R104 (E1.3/E1.4 UI): the math channel + the gated statistics panel.
        private string _mathFormula;                       // null = math off
        private readonly TextBlock[][] _statsCells = new TextBlock[ChannelCatalog.AnalogInputCount][];   // R253: the two-channel law
        private double _refFs;
        private string _refName;

        private bool _cursorOffsetsValid;
        private double _cursorOffsetA;
        private double _cursorOffsetB;
        private int _cursorLastUserMove;
        private bool _slidingCursors;
        private bool _cursorMouseDrag;   // R278: the slide suspends for the whole press
        private bool _cursorUserPlaced;  // R282: the last move was a USER drag — re-adoption anchors to the data, never the 60/40 default
        private bool _verticalWasOn;
        private const int CursorDragHoldMs = 800;

        // R66: true while the user is inspecting the captured buffer (the
        // per-tick live X window writes are suspended).
        private bool _viewLocked;

        // R282f (his verdict: «فقط دکمه فیتش درست شده و بقیه شد دوباره دیتا
        // رو کاملا خراب میکنه»): a ROLLING run's zoom/pan now FOLLOWS THE
        // LIVE EDGE instead of freezing the view. _liveViewWidthSeconds is
        // the follow window's width (NaN = the s/div knob owns it — the
        // classic 10 x s/div); _liveViewOffsetSeconds is the window's right
        // edge lag behind the newest sample (0 = pinned to live, > 0 =
        // scrolling history at a fixed distance). A zoom (width change)
        // re-pins the right edge to live; a pan (same width) adopts the
        // offset. The FREEZE now belongs to the stopped/triggered runs
        // only — where inspecting a frozen capture is the whole point.
        private double _liveViewWidthSeconds = double.NaN;
        private double _liveViewOffsetSeconds;
        // R282f (his «زلزله مانند» — the whole chart racing back and forth
        // on X while the signals themselves sit clean): the per-tick
        // axis-vs-newest-sample lag, min/max over the census second. A
        // healthy follow reads a tight band around 0; an oscillating or
        // backward-jumping axis shows here as a wide or negative-spread
        // band — the quake's own number, sampled every tick BEFORE the
        // re-pin (what the previous frame + every other writer left).
        private double _axisLagMinMs = double.MaxValue;
        private double _axisLagMaxMs = double.MinValue;
        private int _axisLagSamples;
        private long _announcedAwgSeq;   // R282s: each AWG report is announced once
        private long[] _healPulledBase;  // R282t: the render contract's OWN pulled base (the census's base is reordered away)

        // R67: the rolling live window = 10 x s/div (the knob is LIVE now).
        private double _rollingWindowSeconds = 2e-3;
        // R255-b: the capture task's LIVE copy of the s/div knob (a WPF
        // slider cannot be read from another thread). It rides the ladder
        // INDEX, not the seconds: CS0677 forbids volatile double/long/decimal
        // fields in C# (only bool/byte/sbyte/short/ushort/int/uint/char/float
        // and reference types may be volatile — this sandbox has no compiler,
        // and his build caught the law the hard way). Index 7 = 2e-4, the
        // ladder rung TimebaseSeconds falls back to and the config default.
        private volatile int _sdivIndex = 7;
        // R69: rolling per-tick work (ms, EMA); -1 = no sample yet.
        private double _tickMs = -1;
        // R75 (stage 7.1): quick-measure chips + drag-dock + keyboard map.
        private Border[] _quickChips;
        private TextBlock[] _quickChipText;
        private bool _optionsDragActive;
        private Point _optionsDragStart;
        private static readonly SolidColorBrush TabAccentBrush = MakeAccentBrush();

        private static SolidColorBrush MakeAccentBrush()
        {
            var brush = new SolidColorBrush(Color.FromRgb(255, 122, 0));
            brush.Freeze();
            return brush;
        }
        // R67: debounced re-arm when the timebase knob turns in Triggered mode.
        private readonly DispatcherTimer _rearmTimer = new DispatcherTimer();
        private readonly DispatcherTimer _timebaseSettleTimer = new DispatcherTimer();   // R282at-B29: the knob's settle debounce — the 5-retargets-in-171ms storm dies by design
        private readonly DispatcherTimer _timebaseDwellTimer = new DispatcherTimer();   // R282at-B32: the dwell law — the APPLIED window changes at most once per 350 ms
        private bool _timebaseDwellPending;   // a newer rung is waiting out the dwell (the slider IS the desired value)
        private long _timebaseDwellDeferred;   // the meter: rungs the dwell absorbed — reported on the settle line

        /// <summary>R181: the main waveform chart. Created in code-behind
        /// (the R78/R79 namescope lesson: a UserControl is a XAML
        /// namescope boundary, so an x:Name'd chart inside
        /// DetachableHost.HostContent cannot compile) and handed to
        /// WaveformHost — every existing ScopeChart reference keeps
        /// resolving to this same instance, docked or floating.</summary>
        private readonly SimpleLineChart ScopeChart;

        public OscilloscopeWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            // R181: build the waveform FIRST (before any wiring below
            // touches it), then hand it to the detachable host.
            ScopeChart = new SimpleLineChart();
            WaveformHost.HostContent = ScopeChart;
            BuildStatsPanel();   // R104: the gated statistics table
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());
            if (ChartSinkOff)
            {
                Log.Info("Chart sink OFF (OCSFFT_CHART_SINK=off) — the B46 bisect instrument: the wire and drain run at full rate, the SciChart data path stays silent (upd=0/rnd=0 in every census is this instrument's own signature).");
            }
            else if (ChartSinkSlow)
            {
                Log.Info("Chart sink SLOW (OCSFFT_CHART_SINK=slow) — the B47 rate arm: the FULL chart data path runs, but the series rewrites at most 1x/s (the race-vs-accumulating discriminator; census upd=~1/s is this instrument's signature).");
            }
            else if (ChartSinkBudgetCap > 0)
            {
                Log.Info("Chart sink BUDGET (OCSFFT_CHART_SINK=budget:" + ChartSinkBudgetCap.ToString(CultureInfo.InvariantCulture) + ") — the B49 payload cap, POINT-honest since GPT-F13: the full path at full rate, but EVERY XyDataSeries Append in the app — rolling, static, file, trigger, X-Y, the mirror heal — is capped at " + ChartSinkBudgetCap.ToString(CultureInfo.InvariantCulture) + " POINTS at the chart's own Append boundary (the min/max re-fold keeps every extremum visible; the X-Y path stride-samples; a handoff that exceeds it is named in the log once per mode). The unit migration is honest: the pre-F13 arm counted BUCKETS, so its budget:4096 is this arm's budget:8192.");
            }
            else if (ChartSinkMode.StartsWith("budget"))
            {
                // GPT-F13: a REFUSED arm is named, never silently off — a
                // cap below the envelope's 4-point floor (2 buckets x 2
                // points) cannot be honored by the line contract, and
                // garbage is never a default (the old parse fell back to
                // 2048 on a typo).
                Log.Info("Chart sink BUDGET REFUSED (OCSFFT_CHART_SINK=" + ChartSinkMode + ") — GPT-F13: the cap must be budget:N with N >= 4 POINTS (the envelope's floor is 2 buckets x 2 points); the arm is OFF and the handoffs are exact.");
            }
            ScopeChart.CursorMoved += OnChartCursorMoved;
            // R278 (his verdict: «کرسرهای A/B در ریل‌تایم با درگ ریست
            // می‌شوند» — fine in Single, broken in rolling): the R47 slide
            // pauses only 800 ms after the last MOVE, so a drag HELD
            // still for longer than that had the slide YANK the cursor
            // out from under the mouse — a fight between two laws, the
            // user always loses. The slide is now suspended for the WHOLE
            // press: mouse-down over the chart pauses it, mouse-up
            // resumes it with the 800 ms grace (the release re-anchors
            // the offsets from wherever the cursor came to rest).
            ScopeChart.PreviewMouseLeftButtonDown += delegate
            {
                _cursorMouseDrag = true;
            };
            ScopeChart.PreviewMouseLeftButtonUp += delegate
            {
                if (_cursorMouseDrag)
                {
                    _cursorMouseDrag = false;
                    _cursorLastUserMove = Environment.TickCount;   // the release grace
                }
            };
            ScopeChart.MouseLeave += delegate
            {
                // a release outside the window must not wedge the pause
                if (_cursorMouseDrag)
                {
                    _cursorMouseDrag = false;
                    _cursorLastUserMove = Environment.TickCount;
                }
            };

            // Stage 7.0: timebase knob (1-2-5 ladder, coarse + Shift-fine)
            // replaces the s/div combo; the old default (index 7 = 200 µs)
            // is kept. R66: the knob overlays the chart's left edge at a
            // proper 96 px; the toolbar is the full navigation set.
            SdivSlider.ValueChanged += delegate { OnTimebaseKnobChanged(); };
            UpdateTimebaseReadout();

            // R75: quick-measure chips (stage 7.1) + the keyboard map.
            _quickChips = new Border[] { QuickChip1, QuickChip2 };   // R253: the two-channel law
            _quickChipText = new TextBlock[] { QuickCh1Text, QuickCh2Text };   // R253: the two-channel law
            PreviewKeyDown += OnWindowPreviewKeyDown;
            ScopeZoomBar.Target = ScopeChart;
            // R269 (his units order: «اگر محور X هم واحد استاندارد داشته
            // باشه ... وقتی طرف می‌خواد اندازه بگیره که از این خونه تا
            // اون خونه چقدر، اگر اون گریدهاش واحد داشته باشه عالی می‌شه»):
            // the time axis speaks SI — every gridline labels its value
            // WITH its unit (2 ms, 500 µs, ...), so cell-to-cell measuring
            // reads straight off the graticule. The level axis stays in
            // divisions (the DSO graticule law).
            ScopeChart.SetAxisStyle("Time (s)", "Level (div)", AxisTickStyle.Si, AxisTickStyle.Plain);
            // R199 (wave 2): the scope's spectrogram panel gets SI ticks too
            ScopeHeatmap.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);

            // R67/R255-b: turning the timebase while a SEGMENTED run is
            // live re-arms once the drag settles (400 ms — its windows are
            // fixed at collector construction). Plain trigger runs need no
            // re-arm: the window recomputes from the cached knob before
            // every capture (RefreshTriggerWindow).
            _timebaseSettleTimer.Interval = TimeSpan.FromMilliseconds(120);   // R282at-B29 (z.ai P1-b = the D6 law, early): the knob applies ONCE on settle
            _timebaseSettleTimer.Tick += delegate
            {
                _timebaseSettleTimer.Stop();
                if (!_running || _triggerMode) return;
                // R56 (F-15 phase 2, kmax=): half two — the settle tick's
                // HEAVY apply (retention, fence, publish) that the dwell
                // law rate-bounds. Raw max, no EMA.
                long r56settle0 = System.Diagnostics.Stopwatch.GetTimestamp();
                // the settled application: retention + the fence + the knob's
                // own log line + the record-window publish — ONE per settle
                EnsureRollingRetention();
                long dwellAbsorbed = _timebaseDwellDeferred;   // R282at-B32: the dwell meter rides the settle line — his next log PROVES the law
                _timebaseDwellDeferred = 0;
                if (_sdivIndex != _sdivLogIndex)
                {
                    _sdivLogIndex = _sdivIndex;
                    if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                        Core.ScopeDiag.SiteKnob,
                        (long)Math.Round(SdivSlider.Value),
                        (long)Math.Max(2, (double)_rollingWindowSeconds * _activeSampleRate),
                        RollingMirrorTarget());
                    Log.Info("Timebase settled -> "
                        + KnobFormat.Engineering(TimebaseSeconds, "s") + "/div (window "
                        + KnobFormat.Engineering(_rollingWindowSeconds, "s")
                        + " · mirror<=" + FormatRate(RollingMirrorTarget()) + "S/ch"
                        + " · render fifo=" + FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"
                        + " · mem=" + (Enf.OcsFFT.Core.ProcessMemory.PrivateBytes() >> 20).ToString(CultureInfo.InvariantCulture)
                        + "/" + (Enf.OcsFFT.Core.ProcessMemory.ManagedHeapBytes() >> 20).ToString(CultureInfo.InvariantCulture) + "MB"
                        + " · proc=" + (Environment.Is64BitProcess ? "x64" : "x86")
                        + " · dwell=" + dwellAbsorbed.ToString(CultureInfo.InvariantCulture) + " rungs absorbed)");
                }
                if (_activeSampleRate > 0 && _measurements != null)
                {
                    _recordWindowPending = (long)Math.Ceiling(_activeSampleRate * _rollingWindowSeconds);
                    _recordWindowPendingSeconds = _rollingWindowSeconds;   // R5-2: frozen beside the ask
                    _recordWindowPendingValid = true;
                }
                double r56settleMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - r56settle0)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (r56settleMs > _knobPathMaxMs) _knobPathMaxMs = r56settleMs;
            };
            // R282at-B32 (his ruling: «شاید مشکل از Time Division هست ... تغییرات سریعش
            // رو می‌تونیم محدود بکنیم» — and the data agreed): the DWELL LAW.
            // Every death in the project's history carries the same signature —
            // a violent timebase gesture (B26/B28: two rungs in 8 ms; B30: the
            // 1 MS/s descent; today: NINE window changes in ~2.5 s INCLUDING a
            // down-up-down wiggle, at only 100 kS/s, and with the SOFTWARE
            // renderer active — the GPU draw path is acquitted as the necessary
            // planter, the gesture's violence is the invariant). The applied
            // window may now change at most once per 350 ms: during the dwell
            // the readout follows his hand live, the chart holds its window,
            // and the LATEST rung lands when the dwell expires — a bench
            // knob's detent, by design, his own standard.
            _timebaseDwellTimer.Interval = TimeSpan.FromMilliseconds(350);
            _timebaseDwellTimer.Tick += delegate
            {
                _timebaseDwellTimer.Stop();
                if (_timebaseDwellPending && SdivSlider != null)
                {
                    _timebaseDwellPending = false;
                    // R282at-B34: the tick lands only the HEAVY apply — the
                    // settle scheduling below; the window fields already
                    // followed his hand live at every rung, and the settle
                    // tick reads the LATEST fields, never a stale rung.
                    _timebaseSettleTimer.Stop();
                    _timebaseSettleTimer.Start();
                    if (_running && !_triggerMode)
                    {
                        _timebaseDwellTimer.Stop();
                        _timebaseDwellTimer.Start();   // the dwell restarts from THIS application
                    }
                }
            };
            _rearmTimer.Interval = TimeSpan.FromMilliseconds(400);
            _rearmTimer.Tick += delegate
            {
                _rearmTimer.Stop();
                if (_running && _triggerMode)
                {
                    bool single = _singleShot;
                    Stop(null);
                    RestartAfterTeardown(single);   // R282l: the same zero-gap race as Single
                }
            };

            // R66: live-view lock. The first user zoom/pan (toolbar, wheel,
            // rubber band, minimap drag) freezes the per-tick X window so
            // the captured buffer can be inspected; fit / LIVE resumes it.
            ScopeChart.UserViewChanged += delegate
            {
                Enf.OcsFFT.Core.UiStallTrail.Mark("view");   // R282at-B9: the zoom/pan street (the B8 pre-run freeze's 2.17 s sat here — the log line landed mid-gap, the handler's tail ran on)
                if (_running && !_triggerMode && DisplayMode == 0)
                {
                    // R282f (his verdict — freeze-on-nav «دیتا رو کاملا
                    // خراب میکرد», only Fit survived): a ROLLING run's
                    // zoom/pan ADOPTS the user's window as the live-follow
                    // parameters and KEEPS FOLLOWING. A width change (a
                    // zoom, the ± buttons, the wheel) re-pins the right
                    // edge to the live edge; the same width (a pan, the
                    // jump buttons) adopts the offset behind the newest
                    // sample — history scrolls by at a fixed distance.
                    double a, b;
                    double latestX = 0.0, spanSeconds;
                    double historySpan = 0.0;
                    bool haveData = false;
                    for (int ch = 0; _sources != null && ch < _sources.Length; ch++)
                    {
                        // R282ae: the run's own clock — the NEWEST live edge
                        // across channels (the old first-channel break rode
                        // one channel's turn) and the widest retained span
                        // (the offset cap's ceiling)
                        double latest;
                        if (_sources[ch] != null
                            && ScopeChart.TryGetDrawnWindow(ch, out latest, out spanSeconds))
                        {
                            if (!haveData || latest > latestX) latestX = latest;
                            if (spanSeconds > historySpan) historySpan = spanSeconds;
                            haveData = true;
                        }
                    }
                    if (haveData && ScopeChart.TryGetVisibleXRange(out a, out b) && b > a)
                    {
                        double width = b - a;
                        double prevWidth = double.IsNaN(_liveViewWidthSeconds)
                            ? _rollingWindowSeconds : _liveViewWidthSeconds;
                        _liveViewWidthSeconds = width;
                        // R282aj: a zoom OUT past the window grows the
                        // retention with it (the same law the knob rides —
                        // the follow width IS the retention's width)
                        EnsureRollingRetention();
                        if (Math.Abs(width - prevWidth) > 1e-9)
                        {
                            _liveViewOffsetSeconds = 0;   // a zoom keeps the right edge on live
                        }
                        else if (ScopeChart.XViewMatchesPush())
                        {
                            // R282ae (the stale-pan law): the X view sits
                            // where the tick's own push left it — this event
                            // never touched X (a Y pan, a resize). The old
                            // law re-derived the offset from the PUSHED
                            // right edge against the NOW-live edge and
                            // quietly ADDED the un-pushed data advance (a
                            // whole tick's worth — 16 ms at his bench) to
                            // the standing offset on every such event: the
                            // creeping X-shift no gesture explained. The
                            // offset stands; only a REAL X move adopts.
                        }
                        else
                        {
                            _liveViewOffsetSeconds = latestX
                                + (_activeSampleRate > 0 ? 1.0 / _activeSampleRate : 0.0) - b;
                            if (_liveViewOffsetSeconds < 0) _liveViewOffsetSeconds = 0;
                            // R282ae (the offset cap): the history scroll
                            // can never walk past what the mirror still
                            // holds — past it the render's window finds
                            // NOTHING (the honest-miss law freezes the last
                            // frame) while the window-blind axis keeps
                            // advancing: a garbage view only the s/div knob
                            // cured.
                            if (_liveViewOffsetSeconds > historySpan)
                            {
                                _liveViewOffsetSeconds = historySpan;
                            }
                        }
                        UpdateViewBadge();   // R282ae: the detach state is a badge state
                    }
                }
                else if (!_viewLocked && DisplayMode == 0)
                {
                    // stopped / triggered: the inspect freeze, exactly as
                    // R66 designed it (a frozen capture to pan and zoom).
                    // R282at-B54: Y-T ONLY — the inspect freeze is a
                    // time-axis concept (the same law the cursors follow
                    // one branch below). The witness video caught the
                    // X-Y switch's own auto-range re-fit misread as this
                    // freeze three times in three entries ("View: frozen"
                    // 63-89 ms after every Display mode -> X-Y): the
                    // badge lied, the axes' auto-range died, and the
                    // Lissajous stayed pinned to a stale TIME axis — the
                    // empty X-Y. The chart side now ignores the engine's
                    // own fits; this gate makes the freeze itself
                    // unreachable from the non-Y-T modes even if another
                    // echo path ever leaks.
                    _viewLocked = true;
                    UpdateViewBadge();
                    Log.Info("View: frozen (user zoom/pan) — the capture is held for inspection; press Fit or the LIVE badge to resume.");
                }
            };
            ScopeChart.ViewFit += delegate
            {
                _viewLocked = false;
                // R282f: fit hands the width back to the s/div knob and the
                // offset back to the live edge, then re-pins IMMEDIATELY —
                // ZoomExtents' fit-ALL hairball never reaches the screen.
                _liveViewWidthSeconds = double.NaN;
                _liveViewOffsetSeconds = 0;
                UpdateViewBadge();
                ResumeLiveWindow();
                Log.Info("View: live again (fit).");
            };
            UpdateViewBadge();

            // R68: the options panel opens docked RIGHT with the MEASURE tab
            // (ENF: metrics must be visible in the freed space, not buried).
            SetOptionsDock(OptionsDockSide.Right);
            SetOptionsPanelOpen(true);
            SelectOptionsTab(2);

            _enable = new[] { Ch1Enable, Ch2Enable };   // R253: the two-channel law
            _vdiv = new[] { Ch1Vdiv, Ch2Vdiv };
            _position = new[] { Ch1Position, Ch2Position };
            _xpos = new[] { Ch1XPos, Ch2XPos };
            _xposReadouts = new[] { Ch1XPosReadout, Ch2XPosReadout };
            _vdivReadouts = new[] { Ch1VdivReadout, Ch2VdivReadout };
            _positionReadouts = new[] { Ch1PositionReadout, Ch2PositionReadout };
            for (int ch = 0; ch < _vdiv.Length; ch++)   // R253: the two-channel law rides the arrays
            {
                int captured = ch;
                _vdiv[captured].ValueChanged += delegate
                {
                    UpdateVerticalReadouts();
                    RefreshVerticalIfIdle();
                };
                _position[captured].ValueChanged += delegate
                {
                    UpdateVerticalReadouts();
                    RefreshVerticalIfIdle();
                };
                // R267: the position pair's horizontal half — live in
                // rolling (the trace re-anchors on its own mirror, sorted
                // by construction) and re-rendered on the static views.
                _xpos[captured].ValueChanged += delegate
                {
                    UpdateXReadouts();
                    ApplyXPosition(captured);
                };
            }
            // R261 (ENF's ask: the math trace's own volt sliders): live while
            // rolling (the next tick re-transforms), redrawn immediately on
            // static/triggered views.
            if (MathVdiv != null && MathPosition != null)
            {
                MathVdiv.ValueChanged += delegate
                {
                    UpdateMathReadouts();
                    if (!_running || _triggerMode) DrawMath();
                };
                MathPosition.ValueChanged += delegate
                {
                    UpdateMathReadouts();
                    if (!_running || _triggerMode) DrawMath();
                };
                // R268: the math pair's X half — rolling re-anchors line 5
                // on its own mirror at the new offset; the static/triggered
                // views re-render through the t0.
                if (MathXPos != null)
                {
                    MathXPos.ValueChanged += delegate
                    {
                        UpdateMathReadouts();
                        if (_running && !_triggerMode)
                        {
                            // R282at-B17: the math line's X-position rides the
                            // window too (the render pass places line 5 at
                            // view - MathXPosSeconds()) — no re-anchor, no
                            // rebuild, no 67 MB.
                            _pullSpanOffsetSeconds = double.NaN;
                        }
                        else if (!_running || _triggerMode)
                        {
                            DrawMath();
                        }
                    };
                }
                UpdateMathReadouts();
            }
            UpdateVerticalReadouts();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch] = new RunningMeasurements();
            }

            BuildMeasurementGrid();

            // R232: the acquisition engine's per-channel state
            _deepBuffer = new ScopeAcquisition.DeepRing[ChannelCatalog.AnalogInputCount];
            _deepFedTotalR65 = new long[ChannelCatalog.AnalogInputCount];   // R65: the seam ledger's coordinate system
            _deepSeamsR65 = new Queue<long>[ChannelCatalog.AnalogInputCount];
            _avgers = new ScopeAcquisition.StreamAverager[ChannelCatalog.AnalogInputCount];
            _decimators = new AveragingDecimator[ChannelCatalog.AnalogInputCount];
            _chanCfg = new ScopeChannel[ChannelCatalog.AnalogInputCount];
            _envelopes = new ScopeAcquisition.StreamEnvelope[ChannelCatalog.AnalogInputCount];
            _acqStats = new AcquisitionStats[ChannelCatalog.AnalogInputCount];
            _tickMeas = new RunningMeasurements[ChannelCatalog.AnalogInputCount];
            _trendRing = new ScopeAcquisition.DeepRing[ChannelCatalog.AnalogInputCount];
            _chanSkew = new double[ChannelCatalog.AnalogInputCount];
            for (int ch = 0; ch < _acqStats.Length; ch++) _acqStats[ch] = new AcquisitionStats();
            _transformScratch = new double[ChannelCatalog.AnalogInputCount][];
            _drainTransformScratch = new double[ChannelCatalog.AnalogInputCount][];   // R282at A6: the fork
            _chanVisible = new bool[ChannelCatalog.AnalogInputCount];   // R255-a: default visible — synced from the checkboxes on every run and toggle
            for (int ch = 0; ch < _chanVisible.Length; ch++) _chanVisible[ch] = true;
            for (int ch = 0; ch < _deepBuffer.Length; ch++)
            {
                _deepBuffer[ch] = new ScopeAcquisition.DeepRing(DeepBufferCap);
                _deepSeamsR65[ch] = new Queue<long>();   // R65: the seam ledger is born empty with its ring
                _avgers[ch] = new ScopeAcquisition.StreamAverager(_avgCount);
                _decimators[ch] = new AveragingDecimator();   // R282as: the low-rate carry, per channel
                _chanCfg[ch] = new ScopeChannel();       // R235: the front end (DC, 1X, no limit — the canon defaults)
                _envelopes[ch] = new ScopeAcquisition.StreamEnvelope(_avgCount);
                _tickMeas[ch] = new RunningMeasurements();   // R236: this acquisition's own numbers
                _trendRing[ch] = new ScopeAcquisition.DeepRing(512);   // R236: the Vpp trend
            }

            // R282at-B6 (the priority law — his 229-line bench): B5's
            // pull-owned rewrite appends on EVERY composition pass, so the
            // Render-priority queue never drains — and a WPF Dispatcher
            // runs Background items only when it empties. The tick starved
            // to ZERO fires for whole runs (utk=0, tick=-1.0 at a healthy
            // 49 fps) while the Normal-priority heartbeat held its cadence
            // through the very same seconds — Normal preempts the queued
            // Render items; that proof is this law.
            _streamTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                // R251g: the demand law — see TickIntervalMs
                Interval = TimeSpan.FromMilliseconds(TickIntervalMs)
            };
            _streamTimer.Tick += OnStreamTick;

            // R282at-B6: the census is the bench's evidence channel — at
            // Background (the default) it printed 7 lines in ~475
            // run-seconds under the per-pull rewrite (0.015 Hz); Normal
            // keeps the second honest.
            //
            // R8-3 (the audit's starvation HYPOTHESIS, marked «فرضیه،
            // اثبات‌نشده» by the audit itself — verdict drawn against the
            // benches): «_streamTimer و تایمر FFT هر دو Normalاند؛ می‌توانند
            // رندر را گرسنه کنند». THE MECHANISM IS REAL — WPF runs
            // Normal(9) ABOVE Render(7), so every tick preempts queued
            // render work — but the MAGNITUDE IS ACQUITTED, twice over:
            // (1) HIS OWN 229-LINE BENCH held a healthy 49 fps through the
            // very seconds these Normal timers ran (the same log that
            // caught Background starving to zero fires — both lanes alive
            // is the fix's own evidence); (2) the starvation SHAPE needs a
            // Normal handler whose cost approaches its interval, and four
            // laws bound this lane: the demand law (TickIntervalMs =
            // max(16, FrameIntervalMs) — never faster than a frame), the
            // B6 retirement (the tick's rewrite call is GONE — a full
            // rewrite per tick was the one 60+/s storm that could have
            // starved render; the composition hook owns rewrites now,
            // coalesced per pass), the E-2 buffer cap (the FFT tick's
            // backlog is bounded — one second's worth, drained in
            // bounded slices), and the UI-freeze watchdog (a pathological
            // handler gets NAMED, never a silent stall). Normal is the
            // deliberate trade: below render (Background) the timers die
            // under load — his knobs' «ریل تایم کار نمیکرد»; above render
            // (Normal) they preempt briefly and stay alive. Proven in
            // tools/mirrors/mirror_r83.py (the dispatcher-queue twin
            // reproduces BOTH bench verdicts and the starvation shape).
            _statusTimer = new DispatcherTimer(DispatcherPriority.Normal)
            { Interval = TimeSpan.FromMilliseconds(500) };
            _statusTimer.Tick += OnStatusTick;
            _statusTimer.Start();

            // R192: the DMM logger's one-row-per-second heartbeat. The
            // SelectedIndex lives HERE, not in the XAML (the R59b lesson:
            // setting it in markup fires SelectionChanged during
            // InitializeComponent).
            DmmChannelCombo.SelectedIndex = 0;
            _dmmTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };   // R282at-B6: the Background default starves under the render load
            _dmmTimer.Tick += OnDmmLogTick;

            CompositionTarget.Rendering += OnCompositionFrame;
            // R152: the board's faults come through the app session
            // (the device is borrowed per run now — one stable
            // subscription for the window's life, dropped on close).
            Enf.OcsFFT.App.Services.BoardSession.Error += OnBoardSessionError;
            Enf.OcsFFT.App.Services.BoardSession.CalibrationChanged += OnBoardCalibrationChanged;
            if (CalChannelCombo != null)
            {
                CalChannelCombo.SelectedIndex = 0;
                CalChannelCombo.SelectionChanged += OnCalChannelSelectionChanged;
            }
            if (CalAutoVrefCheck != null)
            {
                CalAutoVrefCheck.Click += OnCalAutoVrefToggled;
            }
            var appBoot = Application.Current as App;
            if (appBoot != null && appBoot.Config != null)
            {
                _expertIndependentAdcTimers = appBoot.Config.EnfBoard.IndependentAdcTimers;
                Enf.OcsFFT.App.Services.BoardSession.SetIndependentAdcTimers(_expertIndependentAdcTimers);
            }
            SyncScopeCalibrationUi();
            SyncExpertAdcPacingUi();
            Closed += OnWindowClosed;
            UpdateStatus();
        }

        // ==================================================================
        // Measurement grid (built in code: 8 metrics x 4 channels)
        // ==================================================================
        private void BuildMeasurementGrid()
        {
            for (int row = 0; row < MetricCount + 1; row++)
            {
                MeasurementGrid.RowDefinitions.Add(new RowDefinition());
            }
            MeasurementGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                MeasurementGrid.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });
            }

            AddCell(0, 0, "", false, false);
            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                AddCell(0, ch + 1, ChannelCatalog.AnalogInputName(ch), true, false);
            }
            for (int metric = 0; metric < MetricCount; metric++)
            {
                AddCell(metric + 1, 0, MetricNames[metric], true, false);
                for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
                {
                    AddCell(metric + 1, ch + 1, "\u2014", false, true);
                }
            }
        }

        private void AddCell(int row, int column, string text, bool bold, bool mono)
        {
            var cell = new TextBlock
            {
                Text = text,
                Margin = new Thickness(4, 1, 4, 1)
            };
            if (bold) cell.FontWeight = FontWeights.SemiBold;
            if (mono) cell.FontFamily = new FontFamily("Consolas");
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            MeasurementGrid.Children.Add(cell);
            if (mono)
            {
                _cells[row - 1, column - 1] = cell;
            }
        }

        // ==================================================================
        // Vertical transform (live settings, applied in every mode)
        // ==================================================================
        private double VdivOf(int ch)
        {
            // R68: the slider works in LADDER INDICES (0..20 -> 1 mV..5 kV);
            // snap-to-tick guarantees an integer value.
            int index = (int)Math.Round(_vdiv[ch].Value);
            return (index >= 0 && index < VdivValues.Length) ? VdivValues[index] : 0.5;
        }

        private double PositionOf(int ch)
        {
            // R268 (his pair verdict: «پوزیشن Y رو اضافه نکردی»): the slider
            // now speaks DIVISIONS (±5 div, 0.1 steps — the Y half of the
            // position pair, matching Pos X); the volts the transform
            // subtracts are div × the channel's current V/div. Every
            // consumer (Transform, the RefA patch-through, the readouts)
            // keeps its volts contract.
            return _position[ch].Value * VdivOf(ch);
        }

        // R261 (ENF's ask: «برای اون حالت ریاضیش اسلایدر ولت بزاریم»): the
        // math trace's OWN vertical law — it used to borrow CH1's V/div with
        // no position, so a big result climbed off the screen unscaled.
        /// <summary>R267 (the position pair's horizontal half): the
        /// channel's X position in DIVISIONS of the current s/div — the
        /// real scopes' left/right selector. ±5 div, 0.1-div steps.</summary>
        private double XPosSeconds(int ch)
        {
            if (_xpos == null || _xpos[ch] == null) return 0;   // during InitializeComponent
            return _xpos[ch].Value * TimebaseSeconds;
        }

        private void UpdateXReadouts()
        {
            if (_xposReadouts == null) return;
            for (int ch = 0; ch < _xposReadouts.Length; ch++)
            {
                if (_xposReadouts[ch] != null && _xpos != null && _xpos[ch] != null)
                {
                    SetReadout(_xposReadouts[ch],
                        _xpos[ch].Value.ToString("F2", CultureInfo.InvariantCulture)
                        + " div  (" + KnobFormat.Engineering(XPosSeconds(ch), "s") + ")");
                }
            }
        }

        /// <summary>R282at-B17 (the B15 wave's dangerous find, killed):
        /// THE X-POSITION RIDES THE WINDOW, NOT THE DATA. In ROLLING a
        /// position change only invalidates the span identity — the next
        /// render pass places that line's window at
        /// (_liveViewOffsetSeconds - XPosSeconds(ch)) and rewrites it
        /// budget-bounded, like every other placement change. The old law
        /// (ReanchorStream: series.Clear + EVERY epoch's X0 moved + a
        /// full-series rebuild from the mirror — 67 MB per slider step at
        /// a full 4.19 M ring, truncated to the 2.1 M render buffer, and
        /// a snapshot race that could append an un-moved epoch beside the
        /// moved ones, breaking the IsSortedAscending contract we
        /// declare) is dead. The deskew still rides the data time itself
        /// (FeedStreamMirror's t0 — the physical correction); the
        /// X-position is pure view. The static/triggered views re-render
        /// through the t0 as before.</summary>
        private void ApplyXPosition(int ch)
        {
            if (_running && !_triggerMode)
            {
                _pullSpanOffsetSeconds = double.NaN;   // R282at-B17: break the span identity — the next pass rewrites every line at its own (view - xpos) offset
            }
            else
            {
                RefreshVerticalIfIdle();   // the stopped/triggered redraw path (the R68 law)
            }
        }

        private double MathVdivOf()
        {
            int index = (int)Math.Round(MathVdiv.Value);
            return (index >= 0 && index < VdivValues.Length) ? VdivValues[index] : 0.5;
        }

        private double MathPositionOf()
        {
            // R268: the math position speaks DIVISIONS at its own V/div —
            // the Y half of the math pair (the R261 volts slider is the
            // mechanism; the pair's semantics are the user's).
            return MathPosition.Value * MathVdivOf();
        }

        /// <summary>R268 (his order: «این پوزیشن X و Y رو برای سیگنال
        /// مچسماتیک هم در نظر بگیر»): the math trace's HORIZONTAL
        /// position — divisions of the current s/div, riding the drawn X
        /// only (the BUG-016 alignment anchor never sees it).</summary>
        private double MathXPosSeconds()
        {
            if (MathXPos == null) return 0;   // during InitializeComponent
            return MathXPos.Value * TimebaseSeconds;
        }

        private void UpdateMathReadouts()
        {
            if (MathVdiv == null || MathPosition == null) return;   // during InitializeComponent
            int index = (int)Math.Round(MathVdiv.Value);
            double vdiv = (index >= 0 && index < VdivValues.Length) ? VdivValues[index] : 0.5;
            SetReadout(MathVdivReadout, KnobFormat.Engineering(vdiv, "V"));
            SetReadout(MathPositionReadout,
                MathPosition.Value.ToString("F2", CultureInfo.InvariantCulture)
                + " div  (" + KnobFormat.Engineering(MathPositionOf(), "V") + ")");
            if (MathXPosReadout != null)
            {
                SetReadout(MathXPosReadout,
                    (MathXPos == null ? 0 : MathXPos.Value).ToString("F2", CultureInfo.InvariantCulture)
                    + " div  (" + KnobFormat.Engineering(MathXPosSeconds(), "s") + ")");
            }
        }

        /// <summary>R68: refresh the V/div + position readouts next to the sliders.</summary>
        /// <summary>R69: the s/div readout above the timebase slider.</summary>
        private void UpdateTimebaseReadout()
        {
            if (SdivReadout == null) return;   // during InitializeComponent
            string text = KnobFormat.Engineering(TimebaseSeconds, "s") + "/div";
            // R280: the sample-faithful window's honest label — when the
            // knob asks for fewer than the engine's 2-sample minimum, the
            // window stays 2 samples and the AXIS shows their own span;
            // the readout names the limit instead of lying about the div.
            if (_activeSampleRate > 0
                && 10.0 * TimebaseSeconds * _activeSampleRate < (double)MinWindowSamples)
            {
                text += "  (sample-limited: " + MinWindowSamples.ToString(
                    CultureInfo.InvariantCulture) + " pts at "
                    + KnobFormat.Engineering(1.0 / _activeSampleRate, "s") + ")";
            }
            SdivReadout.Text = text;
        }

        private void UpdateVerticalReadouts()
        {
            if (_vdiv == null || _vdiv.Length < 2 || _vdiv[0] == null) return;   // during InitializeComponent
            for (int ch = 0; ch < _vdiv.Length; ch++)   // R253: the two-channel law rides the arrays
            {
                int index = (int)Math.Round(_vdiv[ch].Value);
                double vdiv = (index >= 0 && index < VdivValues.Length) ? VdivValues[index] : 0.5;
                SetReadout(_vdivReadouts[ch], KnobFormat.Engineering(vdiv, "V"));
                // R268: the Y half of the pair — divisions + the volts it means
                SetReadout(_positionReadouts[ch],
                    _position[ch].Value.ToString("F2", CultureInfo.InvariantCulture)
                    + " div  (" + KnobFormat.Engineering(_position[ch].Value * vdiv, "V") + ")");
            }
        }

        private static void SetReadout(TextBlock block, string text)
        {
            if (block != null) block.Text = text;
        }

        /// <summary>
        /// R68: V/div / position sliders apply LIVE while running (the next
        /// tick re-transforms); when a capture is open while stopped, re-render
        /// it so the sliders are live there too.
        /// </summary>
        private void RefreshVerticalIfIdle()
        {
            if (_running) return;
            if (_loadedCapture != null || _loadedBigCount > 0)
            {
                DisplayLoadedCapture();
            }
        }

        /// <summary>Raw volts -> graticule divisions: (raw - position) / Vdiv.</summary>
        private double[] Transform(int ch, double[] raw)
        {
            return Transform(ch, raw, _transformScratch, VdivOf(ch), PositionOf(ch));
        }

        /// <summary>R282at part B (law 2): freeze every control the drain
        /// body reads into ONE immutable snapshot — the per-channel V/div
        /// + position sliders, the channel X offsets (the skew + the X
        /// position pair), the show toggles, the math line's own scale,
        /// and the XY pair. Called on the UI thread at run start and at
        /// each UI tick head (freshness &lt;= one tick); the worker takes
        /// ONE reference read at its own tick head. A slider drag mid-run
        /// can never tear a half-applied vdiv/position pair into the
        /// transform, and no WPF control is ever read off the UI
        /// thread.</summary>
        private void PublishDrainInputs()
        {
            if (_vdiv == null || _chanVisible == null || MathVdiv == null) return;   // during InitializeComponent
            int n = _chanVisible.Length;
            var di = new DrainInputs
            {
                Vdiv = new double[n],
                Position = new double[n],
                XOffsetSeconds = new double[n],
                Visible = new bool[n],
                MathVdiv = MathVdivOf(),
                MathPosition = MathPositionOf(),
                XyX = SelectedXyXChannel(),
                XyY = SelectedXyYChannel(),
                DisplayMode = DisplayMode,
                ActiveSampleRate = _activeSampleRate,   // E-3 (R8-1): the geometry crosses with the knobs
                DecimFactor = _decimFactor,
                AcquireMode = _acquireMode,
                SincFactor = _sincFactor,
                AvgCount = _avgCount,   // GPT-F05: the depth rides the frozen snapshot (a mid-run change retires the analyzers' block via the signature)
                PointsPerTick = _pointsPerTick,   // R66 (S6-05): the budget half rides the same freeze (one snapshot, one grid, per tick)
            };
            for (int ch = 0; ch < n; ch++)
            {
                di.Vdiv[ch] = VdivOf(ch);
                di.Position[ch] = PositionOf(ch);
                di.XOffsetSeconds[ch] =
                    _chanSkew != null && ch < _chanSkew.Length ? _chanSkew[ch] : 0.0;   // R282at-B21: the SKEW ONLY (the physical deskew) — the X-position rides the render's window offset (the B17 law completed; the old bake made the slider a no-op: the data carried +xpos while the window carried -xpos)
                di.Visible[ch] = _chanVisible[ch];
                // R3-1: the chart's deskew label follows the freeze — set
                // at run start (BEFORE the worker spawns, so the first
                // feed never seeds a stale label) and re-asserted every
                // tick (a no-op when the knob has not moved; the knob's
                // own direct call is the one that moves the line).
                ScopeChart.SetLineSkew(ch, di.XOffsetSeconds[ch]);
            }
            _drainInputs = di;   // the volatile release — every field above is stable
            if (Core.ScopeDiag.Enabled)
            {
                long visBits = 0;
                for (int ch = 0; ch < n; ch++) if (di.Visible[ch]) visBits |= 1L << ch;
                Core.ScopeDiag.Mark(Core.ScopeDiag.SiteDrainPublish,
                    di.DisplayMode, visBits, 0);   // R282at-B22: the UI->worker snapshot swap, watched
            }
        }

        /// <summary>R282at A6 (agent 1 F-20, the scratch fork): the drain's
        /// transform runs on its OWN per-channel scratch — post-move the
        /// worker's result buffer must never be the buffer a UI redraw
        /// (DrawZoom, the triggered display, DeepMeasure) is reading. The
        /// transform math is one body; only the pool differs.</summary>
        private double[] TransformDrain(int ch, double[] raw)
        {
            // R282at part B (law 2): the worker's scale comes from the
            // frozen snapshot — never the slider (a WPF control read off
            // the UI thread, and a torn vdiv/position pair mid-drag).
            DrainInputs di = _drainIn;
            double[] view;
            if (di != null)
            {
                view = Transform(ch, raw, _drainTransformScratch, di.Vdiv[ch], di.Position[ch]);
            }
            else
            {
                view = Transform(ch, raw, _drainTransformScratch, VdivOf(ch), PositionOf(ch));   // pre-snapshot fallback (the tick head publishes before any pull)
            }
            // R282at-B53 (his finite-data law, verbatim: «هر نقطه که داده
            // مشکوکه باید کنترل بشه... نمونهٔ قبلی رو کپی کن»): the BOUNDARY
            // GATE — no non-finite value crosses into the view arrays (the
            // mirror, the chart, X-Y and the phosphor all sit downstream of
            // this one funnel). Whatever produced it (a math formula's
            // division, a future transform's log, a sensor glitch), the
            // sample takes the PREVIOUS good value and the substitution is
            // COUNTED and NAMED — the law never fails silently. (Wire holes
            // are untouched: the mirror's NaN seams are inserted AFTER this
            // gate, by the mirror itself — absence stays honest.)
            if (_lastFiniteView == null || _lastFiniteView.Length <= ch)
            {
                var grown = new double[Math.Max(ch + 1, 16)];
                if (_lastFiniteView != null) Array.Copy(_lastFiniteView, grown, _lastFiniteView.Length);
                _lastFiniteView = grown;
            }
            int substituted = Core.Signals.FiniteGuard.HoldLast(view, ref _lastFiniteView[ch]);
            if (substituted > 0)
            {
                _finiteSubstituted += substituted;
                int nowMs = Environment.TickCount;
                if (nowMs - _finiteWarnMs >= 1000)
                {
                    _finiteWarnMs = nowMs;
                    Log.Warn("non-finite sample(s) replaced with the hold-last value: " + substituted.ToString(CultureInfo.InvariantCulture)
                        + " in the last chunk (total " + _finiteSubstituted.ToString(CultureInfo.InvariantCulture)
                        + ") — the finite law (R282at-B53). A division, a log or an overflow upstream produced it; the arrays stay finite.");
                }
            }
            return view;
        }

        private double[] Transform(int ch, double[] raw, double[][] scratch, double vdiv, double position)
        {
            // R232: the transform writes into a REUSED scratch buffer (the
            // old per-tick allocation was up to 4 x 100k doubles x 250 Hz).
            // Safe: every consumer (SciChart Append, the mirror ring, the
            // XY/persist Lists) copies what it keeps.
            double[] result = scratch[ch];
            if (result == null || result.Length != raw.Length)
            {
                result = new double[raw.Length];
                scratch[ch] = result;
            }
            if (vdiv == 0) vdiv = 1.0;   // R282at-B53: the suspicious-point guard — the knob never offers 0, but every division is guarded anyway
            for (int i = 0; i < raw.Length; i++)
            {
                result[i] = (raw[i] - position) / vdiv;
            }
            return result;
        }

        private static double[] TrimTo(double[] source, int count)
        {
            double[] result = new double[count];
            Array.Copy(source, result, count);
            return result;
        }

        /// <summary>R282ae → R282at-B20 (the external agents' P0, fixed
        /// at its source): the hole partial's EXACT trim. R282ae's reused
        /// per-channel buffer returned an array as long as the SLICE with
        /// only `count` fresh samples in front — and every consumer down
        /// the pipeline is Length-based (ProcessAcquiredChunk's generated,
        /// TryGetWireStart's EmitWireIndex subtraction, the decimator, the
        /// front end, the recorder, the tap): the stale tail rode every
        /// wire hole as fresh data, the wireStart landed (slice − got)
        /// samples EARLY, and the mirror opened a BACKWARD epoch — the
        /// IsSortedAscending lie, and the one writer class the whole hunt
        /// never excluded. The exact allocation is back: one per hole per
        /// channel (the steady slice stays zero-alloc — the R251c law
        /// owns the common path; a hole is the rare event that may
        /// pay).</summary>
        private double[] ExactSlice(int ch, int count)
        {
            double[] trimmed = new double[count];
            Array.Copy(_drainSlice[ch], trimmed, count);
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteExactSlice, ch, count, _drainRoundSliceLen);   // R282at-B22: the hole partial's trim, watched
            return trimmed;
        }

        private bool AutoScaleY
        {
            get { return AutoScaleCheck.IsChecked == true; }
        }

        private void ApplyGraticule()
        {
            // A reconfiguration is a new view: resume live following.
            _viewLocked = false;
            UpdateViewBadge();
            // R67: X auto only in X-Y (a values axis). Y-T is window-driven:
            // rolling re-pins 10 x s/div per tick, triggered sets per result.
            ScopeChart.SetAxisAutoRange(DisplayMode == 1, AutoScaleY);
            if (!AutoScaleY)
            {
                ScopeChart.SetYRange(-GraticuleHalfDivisions, GraticuleHalfDivisions);
            }
        }

        // ------------------------------------------------------------------
        // R66: LIVE / ZOOMED view state.
        // ------------------------------------------------------------------
        private void UpdateViewBadge()
        {
            if (ViewModeBadge == null) return;   // during InitializeComponent
            // R282ae (the honest badge): a rolling run that scrolled into
            // history is NOT live — every trace sits the offset behind the
            // live edge (his «سیگنال ها در محور X شیفت پیدا می کنن») and a
            // changed input shows only after the offset elapses («خیلی دیر
            // متوجه می شه»). The old badge called that state "● LIVE" — a
            // lie that read as the rolling mode itself being broken (the
            // s/div knob was the only cure because it is the one handler
            // that resets the offset). The badge names the state now; its
            // click is the escape (OnResumeLive).
            bool historyDetach = _running && !_triggerMode && DisplayMode == 0
                && !_viewLocked
                && _liveViewOffsetSeconds > (_activeSampleRate > 0
                    ? 1.0 / _activeSampleRate : 0.0);
            if (_viewLocked)
            {
                ViewModeBadge.Content = "⤢ ZOOMED — resume live";
                ViewModeBadge.Foreground = TryFindResource("Brush.Warning") as System.Windows.Media.Brush
                    ?? System.Windows.Media.Brushes.Orange;
                ViewModeBadge.ToolTip = "The view is frozen on the captured buffer — pan/zoom freely. Click to resume the live window.";
            }
            else if (historyDetach)
            {
                ViewModeBadge.Content = "⟲ HISTORY −"
                    + _liveViewOffsetSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                    + "s — resume live";
                ViewModeBadge.Foreground = TryFindResource("Brush.Warning") as System.Windows.Media.Brush
                    ?? System.Windows.Media.Brushes.Orange;
                ViewModeBadge.ToolTip = "The rolling view is "
                    + _liveViewOffsetSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                    + " s behind the live edge (history scroll): the traces are time-shifted and a changed input shows only after that delay. Click to resume live.";
            }
            else
            {
                ViewModeBadge.Content = "● LIVE";
                ViewModeBadge.Foreground = TryFindResource("Brush.Success") as System.Windows.Media.Brush
                    ?? System.Windows.Media.Brushes.LimeGreen;
                ViewModeBadge.ToolTip = "The view follows the live acquisition. Zoom or pan to inspect the captured buffer; click here to resume live.";
            }
        }

        private void OnResumeLive(object sender, RoutedEventArgs e)
        {
            _viewLocked = false;
            UpdateViewBadge();
            if (!_running)
            {
                ScopeChart.ZoomExtents();   // stopped: fit what was captured
            }
            else
            {
                _liveViewWidthSeconds = double.NaN;   // R282f: the knob owns the width again
                _liveViewOffsetSeconds = 0;
                ResumeLiveWindow();         // R282e: instant, not next-tick
                Log.Info("View: live again (badge).");
            }
        }

        /// <summary>R282e (his «فیت رو که میزنم خب خراب میشه»): re-pin the
        /// rolling live window RIGHT NOW — the same law the stream tick
        /// applies (the newest sample at the right edge, 10 x s/div wide),
        /// executed at the moment Fit/LIVE is pressed instead of waiting a
        /// tick. Auto-range's fit-ALL flash (the whole scrollback for one
        /// frame) never reaches the screen.</summary>
        private void ResumeLiveWindow()
        {
            if (!_running || _triggerMode || DisplayMode != 0) return;
            double latestX;
            if (TryGetLiveEdgeX(out latestX))   // R282g: the run's own clock, never the first channel's turn
            {
                double followWidth = !double.IsNaN(_liveViewWidthSeconds)
                    ? _liveViewWidthSeconds : _rollingWindowSeconds;   // R282f
                if (followWidth <= 0) followWidth = _rollingWindowSeconds;
                double right = latestX + 1.0 / _activeSampleRate
                    - _liveViewOffsetSeconds;
                ScopeChart.SetXRange(right - followWidth, right);
            }
        }

        // ------------------------------------------------------------------
        // R67: the timebase knob is LIVE (a bench scope's s/div): rolling
        // re-pins its window on the next tick; triggered re-arms (debounced).
        // ------------------------------------------------------------------
        private void OnTimebaseKnobChanged()
        {
            // R56 (F-15 phase 2, kmax=): the knob's real bill, half one —
            // this LIGHT handler. The try/finally rides the whole body so
            // every exit path pays the meter; the settle tick's HEAVY
            // apply is the other half. No EMA — the dilution dies here.
            long r56knob0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
            if (SdivSlider == null) return;   // during InitializeComponent
            Enf.OcsFFT.Core.UiStallTrail.Mark("knob");   // R282at-B9: the knob's own street — the next mark names its completion
            UpdateTimebaseReadout();   // the readout is ALWAYS live — his hand sees the truth instantly
            // R282at-B34 (his bench verdict: «سلکتور تایم دیویژن روی چارت
            // تغییر خاصی اعمال نمی‌کرد در مود رولینگ، ولی در سینگل و استاپ
            // کار می‌کرد» — the mode pattern IS the B32 dwell gate's exact
            // surface, so the law worked but felt dead): the LIGHT window fields
            // follow his hand LIVE again in rolling — the chart answers the knob
            // instantly. The dwell law now guards only the HEAVY application
            // (the retention ask, the fence mark, the record-window publish —
            // where the LOH storm actually lived); the window render itself
            // never waits.
            _sdivIndex = (int)Math.Round(SdivSlider.Value);   // R255-b: the capture task's live copy (the slider is UI-thread-only; the INDEX is the thread-safe shape)
            _rollingWindowSeconds = 10.0 * TimebaseSeconds;
            // R282f: the s/div knob owns the follow width again (a zoom's
            // custom width dies with the turn) and the offset returns to
            // the live edge.
            _liveViewWidthSeconds = double.NaN;
            _liveViewOffsetSeconds = 0;
            _displayWindowSamples = (int)WindowSamples(_activeSampleRate);
            if (_viewLocked)
            {
                _viewLocked = false;        // turning the knob = back to live
                UpdateViewBadge();
            }
            if (_running)
            {
                if (_triggerMode)
                {
                    // R255-b: plain trigger windows recompute from the cache
                    // before every capture (RefreshTriggerWindow) — the knob
                    // is live with NO restart. Only SEGMENTED runs re-arm:
                    // their windows are fixed at collector construction, so
                    // a settled drag rebuilds the run.
                    // (the R278 stopped branch is below — a frozen record
                    // re-renders at the new s/div without the Overview)
                    if (_segmented)
                    {
                        _rearmTimer.Stop();
                        _rearmTimer.Start();
                    }
                }
                else
                {
                    ConfigHint.Text = "Timebase " + KnobFormat.Engineering(TimebaseSeconds, "s")
                        + "/div \u2014 live.";
                    // R282at-B34 (the dwell law, refined by his bench
                    // verdict): while a dwell runs, the HEAVY application
                    // waits — the retention ask, the SiteKnob fence mark,
                    // the knob log line and the record-window publish (the
                    // R275/A6 laws, unchanged in shape) land ONCE, bounded
                    // by the 350 ms dwell — never five in 171 ms — and
                    // applied 120 ms after the last rung by the settle
                    // tick. The chart above has already followed his hand;
                    // only the storm-class work waits.
                    if (_timebaseDwellTimer.IsEnabled)
                    {
                        _timebaseDwellPending = true;   // the heavy apply waits out the dwell; the window fields above already moved
                        _timebaseDwellDeferred++;       // the meter — the settle line reports and clears it
                        return;
                    }
                    _timebaseSettleTimer.Stop();   // the heavy apply: ONE landing per settled gesture (B29), rate-bounded by the dwell (B32)
                    _timebaseSettleTimer.Start();
                    _timebaseDwellTimer.Stop();
                    _timebaseDwellTimer.Start();   // the dwell clock restarts from THIS application
                }
            }
            else
            {
                // R278 (his Single verdict): a STOPPED scope with a frozen
                // record re-renders it at the new s/div — the knob is the
                // zoom, no Overview dance. A running scope keeps the live
                // laws above; a scope with no record (nothing captured yet)
                // does nothing, honestly.
                RedrawFrozenRecord();
            }
            }
            finally
            {
                double r56knobMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - r56knob0)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (r56knobMs > _knobPathMaxMs) _knobPathMaxMs = r56knobMs;
            }
        }

        // ------------------------------------------------------------------
        // R67: collapsible panels + the tabbed options panel.
        // ------------------------------------------------------------------
        private void OnToggleOptionsPanel(object sender, RoutedEventArgs e)
        {
            if (OptionsPanel == null) return;   // during InitializeComponent
            SetOptionsPanelOpen(OptionsPanel.Visibility != Visibility.Visible);
        }

        // ------------------------------------------------------------------
        // R68: the options panel docks to ANY of the four sides (ENF: "resize
        // from all four directions; metrics in the freed space"). The 5x5
        // grid keeps the chart in the centre cell; the panel + splitter are
        // re-positioned here. Dragging the splitter resizes the panel; the
        // size is remembered when switching sides.
        // ------------------------------------------------------------------
        private enum OptionsDockSide { Left, Right, Top, Bottom }

        private OptionsDockSide _optionsDock = OptionsDockSide.Right;
        private GridLength _optionsPanelSize = new GridLength(330);

        /// <summary>Open/close the options panel at its current dock.</summary>
        private void SetOptionsPanelOpen(bool open)
        {
            if (OptionsPanel == null || OptionsSplitter == null) return;
            OptionsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            OptionsSplitter.Visibility = OptionsPanel.Visibility;
            ApplyOptionsDock();
            OptionsPanelToggle.Content = open ? "\u2715 Options" : "\u2630 Options";
        }

        private void OnDockPanelLeft(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Left); }
        private void OnDockPanelRight(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Right); }
        private void OnDockPanelTop(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Top); }
        private void OnDockPanelBottom(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Bottom); }

        /// <summary>Remember the user's splitter size before moving the panel.</summary>
        private void CaptureOptionsPanelSize()
        {
            if (OptionsPanel == null || OptionsPanel.Visibility != Visibility.Visible) return;
            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    if (DockLeftCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockLeftCol.ActualWidth);
                    break;
                case OptionsDockSide.Right:
                    if (DockRightCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockRightCol.ActualWidth);
                    break;
                case OptionsDockSide.Top:
                    if (DockTopRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockTopRow.ActualHeight);
                    break;
                case OptionsDockSide.Bottom:
                    if (DockBottomRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockBottomRow.ActualHeight);
                    break;
            }
        }

        private void SetOptionsDock(OptionsDockSide side)
        {
            if (OptionsPanel == null) return;
            CaptureOptionsPanelSize();
            _optionsDock = side;
            ApplyOptionsDock();
            DockLeftButton.FontWeight = side == OptionsDockSide.Left ? FontWeights.Bold : FontWeights.Normal;
            DockRightButton.FontWeight = side == OptionsDockSide.Right ? FontWeights.Bold : FontWeights.Normal;
            DockTopButton.FontWeight = side == OptionsDockSide.Top ? FontWeights.Bold : FontWeights.Normal;
            DockBottomButton.FontWeight = side == OptionsDockSide.Bottom ? FontWeights.Bold : FontWeights.Normal;
        }

        /// <summary>Place the panel + splitter + grid definitions for the current dock.</summary>
        private void ApplyOptionsDock()
        {
            if (OptionsPanel == null || OptionsSplitter == null) return;
            bool open = OptionsPanel.Visibility == Visibility.Visible;
            var zero = new GridLength(0);
            var auto = new GridLength(1, GridUnitType.Auto);
            var size = _optionsPanelSize;

            // collapse every dock slot first
            DockLeftCol.Width = zero; DockLeftSplitCol.Width = zero;
            DockRightCol.Width = zero; DockRightSplitCol.Width = zero;
            DockTopRow.Height = zero; DockTopSplitRow.Height = zero;
            DockBottomRow.Height = zero; DockBottomSplitRow.Height = zero;

            // vertical splitter for side docks, horizontal for top/bottom
            bool vertical = _optionsDock == OptionsDockSide.Left || _optionsDock == OptionsDockSide.Right;
            OptionsSplitter.Width = vertical ? 4 : double.NaN;
            OptionsSplitter.Height = vertical ? double.NaN : 4;
            OptionsSplitter.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            OptionsSplitter.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            OptionsSplitter.Margin = vertical ? new Thickness(2, 10, 2, 0) : new Thickness(0, 6, 0, 6);

            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 0);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 1);
                    if (open) { DockLeftCol.Width = size; DockLeftSplitCol.Width = auto; }
                    OptionsPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
                case OptionsDockSide.Right:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 4);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 3);
                    if (open) { DockRightCol.Width = size; DockRightSplitCol.Width = auto; }
                    OptionsPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
                case OptionsDockSide.Top:
                    Grid.SetRow(OptionsPanel, 0); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 1); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockTopRow.Height = size; DockTopSplitRow.Height = auto; }
                    OptionsPanel.Margin = new Thickness(0, 0, 0, 0);
                    break;
                case OptionsDockSide.Bottom:
                    Grid.SetRow(OptionsPanel, 4); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 3); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockBottomRow.Height = size; DockBottomSplitRow.Height = auto; }
                    OptionsPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
            }
        }

        private void OnToggleAcqPanel(object sender, RoutedEventArgs e)
        {
            if (AcqPanel == null) return;
            bool open = AcqPanel.Visibility != Visibility.Visible;
            AcqPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            AcqPanelToggle.Content = open ? "\u2699 Horizontal \u25B4" : "\u2699 Horizontal \u25BE";
        }

        private void OnSelectTabChannels(object sender, RoutedEventArgs e)
        {
            SelectOptionsTab(0);
        }

        private void OnSelectTabTrigger(object sender, RoutedEventArgs e)
        {
            SelectOptionsTab(1);
        }

        private void OnSelectTabMeasure(object sender, RoutedEventArgs e)
        {
            SelectOptionsTab(2);
        }

        private void OnSelectTabHistory(object sender, RoutedEventArgs e)
        {
            SelectOptionsTab(3);
        }

        private void SelectOptionsTab(int index)
        {
            if (ChannelsTab == null || TabHistory == null) return;   // during InitializeComponent
            ChannelsTab.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            TriggerTab.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            MeasureTab.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            TabHistory.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (index == 3) RefreshHistoryList();   // R106: rebuild on open
            TabChannelsButton.FontWeight = index == 0 ? FontWeights.Bold : FontWeights.Normal;
            TabTriggerButton.FontWeight = index == 1 ? FontWeights.Bold : FontWeights.Normal;
            TabMeasureButton.FontWeight = index == 2 ? FontWeights.Bold : FontWeights.Normal;
            TabHistoryButton.FontWeight = index == 3 ? FontWeights.Bold : FontWeights.Normal;
            // R75: the themed accent underline (active tab).
            if (TabChannelsUnderline != null)
            {
                TabChannelsUnderline.BorderBrush = index == 0 ? TabAccentBrush : Brushes.Transparent;
                TabTriggerUnderline.BorderBrush = index == 1 ? TabAccentBrush : Brushes.Transparent;
                TabMeasureUnderline.BorderBrush = index == 2 ? TabAccentBrush : Brushes.Transparent;
                TabHistoryUnderline.BorderBrush = index == 3 ? TabAccentBrush : Brushes.Transparent;
            }
        }

        // ------------------------------------------------------------------
        // R75 (stage 7.1): drag the options header over the chart to re-dock
        // the panel — the side NEAREST the drop point wins (left/right if
        // the drop is in the horizontal quarters, else top/bottom).
        // ------------------------------------------------------------------
        private void OnOptionsHeaderDown(object sender, MouseButtonEventArgs e)
        {
            _optionsDragStart = e.GetPosition(OptionsHeader);
            _optionsDragActive = false;
            OptionsHeader.CaptureMouse();
        }

        private void OnOptionsHeaderMove(object sender, MouseEventArgs e)
        {
            if (!OptionsHeader.IsMouseCaptured) return;
            Point p = e.GetPosition(OptionsHeader);
            if (Math.Abs(p.X - _optionsDragStart.X) > SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(p.Y - _optionsDragStart.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                _optionsDragActive = true;
            }
        }

        private void OnOptionsHeaderUp(object sender, MouseButtonEventArgs e)
        {
            bool dragged = _optionsDragActive;
            _optionsDragActive = false;
            if (OptionsHeader.IsMouseCaptured) OptionsHeader.ReleaseMouseCapture();
            if (!dragged) return;   // a click on the grip, not a drag

            Point p = e.GetPosition(ScopeChart);
            double w = ScopeChart.ActualWidth;
            double h = ScopeChart.ActualHeight;
            if (w <= 0 || h <= 0) return;

            double dl = p.X, dr = w - p.X, dt = p.Y, db = h - p.Y;
            string side;
            if (dl <= dr && dl <= dt && dl <= db) { SetOptionsDock(OptionsDockSide.Left); side = "LEFT"; }
            else if (dr <= dl && dr <= dt && dr <= db) { SetOptionsDock(OptionsDockSide.Right); side = "RIGHT"; }
            else if (dt <= db) { SetOptionsDock(OptionsDockSide.Top); side = "TOP"; }
            else { SetOptionsDock(OptionsDockSide.Bottom); side = "BOTTOM"; }
            ConfigHint.Text = "Options panel docked " + side + " (drag).";
        }

        /// <summary>R75: a quick-measure chip opens the full MEASURE tab.</summary>
        private void OnQuickMeasureClick(object sender, MouseButtonEventArgs e)
        {
            SetOptionsPanelOpen(true);
            SelectOptionsTab(2);
        }

        // ------------------------------------------------------------------
        // R75 (stage 7.1): the keyboard map — Space Run/Stop, S Single,
        // A Auto-set. Never steals keys from input controls.
        // ------------------------------------------------------------------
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
                OnRunStop(RunButton, new RoutedEventArgs());
                e.Handled = true;
                ConfigHint.Text = "Space — Run / Stop.";
            }
            else if (e.Key == Key.S)
            {
                OnSingle(SingleButton, new RoutedEventArgs());
                e.Handled = true;
                ConfigHint.Text = "S — Single.";
            }
            else if (e.Key == Key.Escape && _lazyScanCts != null)
            {
                // R22/V2 S7-02: the big-file trigger scan's cancel
                // affordance (only when a scan is actually in flight —
                // Esc keeps its default meaning otherwise)
                CancelLazyScanByUser();
                e.Handled = true;
            }
            else if (e.Key == Key.A)
            {
                OnAutoSet(AutoSetButton, new RoutedEventArgs());
                e.Handled = true;
                ConfigHint.Text = "A — Auto-set.";
            }
            else if (e.Key == Key.F9)
            {
                // R251j (the render A/B that needs no SciChart API): hide /
                // show the WHOLE chart control mid-run. The window keeps
                // compositing (the FPS meter stays meaningful), the ticks
                // keep draining, but SciChart draws NOTHING — ten hidden
                // seconds decide the layer: fmax collapses => SciChart's
                // draw owned the stalls; fmax stays ~500 ms => the time is
                // WPF layout / DWM / driver level. The census carries
                // chart=off so the pasted lines are self-describing.
                bool hide = ScopeChart.Visibility == Visibility.Visible;
                ScopeChart.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
                e.Handled = true;
                ConfigHint.Text = hide
                    ? "F9 — chart HIDDEN (the render A/B): the frame gaps now name the layer. F9 again to restore."
                    : "F9 — chart restored.";
            }
        }

        // ==================================================================
        // Run / Stop / Single
        // ==================================================================
        // R232: THE ACQUISITION MODE (the researched canon — Sample / Peak
        // Detect / Hi-Res / Average). The averagers restart with the new N
        // (a new acquisition geometry is a new experiment).
        private void OnDetectModeChanged(object sender, RoutedEventArgs e)
        {
            if (DetectCombo == null || AvgCountBox == null) return;   // during InitializeComponent
            int mode = DetectCombo.SelectedIndex;
            _acquireMode = mode == 1 ? AcquireMode.PeakDetect
                : mode == 2 ? AcquireMode.HighRes
                : mode == 3 ? AcquireMode.Average
                : mode == 4 ? AcquireMode.Envelope
                : AcquireMode.Sample;
            int n;
            if (!int.TryParse((AvgCountBox.Text ?? "").Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out n)) n = 16;
            _avgCount = Math.Max(2, Math.Min(512, n));
            if (_avgers != null && _envelopes != null)
            {
                // R282at A6: the fresh-object law survives, the race does
                // not — the mid-run swap becomes a PUBLISHED request the
                // drain adopts at its tick head (exactly where the slices
                // read the geometry); with the drain stopped the UI adopts
                // its own ask directly. Same fresh state, same law.
                var freshAvg = new ScopeAcquisition.StreamAverager[_avgers.Length];
                var freshEnv = new ScopeAcquisition.StreamEnvelope[_envelopes.Length];
                for (int ch = 0; ch < freshAvg.Length; ch++)
                {
                    freshAvg[ch] = new ScopeAcquisition.StreamAverager(_avgCount);   // fresh state, same law
                    freshEnv[ch] = new ScopeAcquisition.StreamEnvelope(_avgCount);   // R235: fresh cycle, same N
                }
                if (_running && !_triggerMode)
                {
                    _acqSwapAvgPending = freshAvg;
                    _acqSwapEnvPending = freshEnv;
                }
                else
                {
                    _avgers = freshAvg;
                    _envelopes = freshEnv;
                }
            }
            if (DisplayHint == null) return;
            DisplayHint.Text = _acquireMode == AcquireMode.Sample
                ? "Sample: one point per interval — the default acquisition."
                : _acquireMode == AcquireMode.PeakDetect
                    ? "Peak detect: the highest and lowest of each consecutive pair — a glitch narrower than the interval can never hide again (the interval rate halves; the time axis follows honestly)."
                    : _acquireMode == AcquireMode.HighRes
                        ? "Hi-Res: the pairwise average — more vertical resolution, less bandwidth (the boxcar rolls off like a one-pole filter; the interval rate halves)."
                        : _acquireMode == AcquireMode.Average
                            ? "Average: the exponential mean across the LIVE stream, N = " + _avgCount
                                + " — a causal low-pass in TIME (sigma falls exactly 1/sqrt(N); the corner sits at fs/(pi*(N-1)))."
                            : "Envelope: the minimum and maximum of the last N = " + _avgCount
                                + " SAMPLES, pair by pair — a glitch stays visible for N samples; the pair count is preserved (the full rate holds).";
        }

        /// <summary>R235: the CHANNEL menu — a real scope's channel button:
        /// pick the channel, then its coupling (DC/AC/GND), the 20 MHz
        /// bandwidth limiter, the invert stage and the probe attenuation.
        /// The changes apply LIVE (the next tick conditions with them; the
        /// filter states survive — the capacitor keeps its charge).</summary>
        /// <summary>R259 (ENF's ruling: «تنظیمات چنل رو بیار زیر مجموعه
        /// چنل‌های خودشون ... توی پنل خودشون»): the shared channel bar is
        /// retired — each channel's front-end controls live in ITS OWN panel,
        /// so the channel index comes from WHICH panel fired. No selector
        /// dance, no loading states: the panels ARE the two channels.</summary>
        private void OnChannelConfigChanged(object sender, RoutedEventArgs e)
        {
            // during InitializeComponent _chanCfg is still null (the arrays
            // are built later in the ctor) — that null IS the guard now
            // (the R259 per-channel panels retired the selector loading
            // dance the old flag guarded; CS0649 followed it out).
            if (_chanCfg == null) return;
            int ch;
            if (ReferenceEquals(sender, Ch1Coupling) || ReferenceEquals(sender, Ch1Probe)
                || ReferenceEquals(sender, Ch1Invert) || ReferenceEquals(sender, Ch1Bw)
                || ReferenceEquals(sender, Ch1Skew)
                || ReferenceEquals(sender, Ch1ExtScale) || ReferenceEquals(sender, Ch1ExtOffset))
            {
                ch = 0;
            }
            else if (ReferenceEquals(sender, Ch2Coupling) || ReferenceEquals(sender, Ch2Probe)
                || ReferenceEquals(sender, Ch2Invert) || ReferenceEquals(sender, Ch2Bw)
                || ReferenceEquals(sender, Ch2Skew)
                || ReferenceEquals(sender, Ch2ExtScale) || ReferenceEquals(sender, Ch2ExtOffset))
            {
                ch = 1;
            }
            else
            {
                return;
            }
            if (ch >= _chanCfg.Length) return;

            if (ReferenceEquals(sender, ch == 0 ? (object)Ch1Skew : (object)Ch2Skew))
            {
                string text = (ch == 0 ? Ch1Skew.Text : Ch2Skew.Text) ?? "";
                double skewNs;
                if (!double.TryParse(text.Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out skewNs)) skewNs = 0;
                // R19/V2 S4-01: the range check compared with < and > — both
                // false for NaN — so a typed "NaN" sailed through as
                // _chanSkew=NaN and SetLineSkew(ch, NaN). The negated form
                // rejects NaN with the same zero the out-of-range values
                // already get (the knob's existing honest contract).
                if (!(skewNs >= -1e6 && skewNs <= 1e6)) skewNs = 0;
                _chanSkew[ch] = skewNs * 1e-9;
                // R3-1 (the audit's live-deskew round): the knob goes
                // STRAIGHT to the chart's label — every epoch's X0 moves
                // by the delta under the gate, so the WHOLE trace
                // re-anchors on the next pull (history included). The old
                // path waited for the drain's next snapshot: the chunk
                // after the change baked the NEW skew against the OLD
                // grid — an epoch split one way, a backward drop the
                // other (the calibration knob could LOSE data).
                ScopeChart.SetLineSkew(ch, _chanSkew[ch]);
                if (DisplayHint != null)
                {
                    DisplayHint.Text = "CH" + (ch + 1) + " deskew: " + skewNs.ToString("0.###", CultureInfo.InvariantCulture)
                        + " ns — the whole trace re-anchors live (the chart's own label owns the calibration offset).";
                }
                return;
            }

            ComboBox couplingCombo = ch == 0 ? Ch1Coupling : Ch2Coupling;
            ComboBox probeCombo = ch == 0 ? Ch1Probe : Ch2Probe;
            CheckBox invertCheck = ch == 0 ? Ch1Invert : Ch2Invert;
            CheckBox bwCheck = ch == 0 ? Ch1Bw : Ch2Bw;
            double probe = probeCombo.SelectedIndex == 1 ? 10.0
                : probeCombo.SelectedIndex == 2 ? 100.0
                : probeCombo.SelectedIndex == 3 ? 1000.0 : 1.0;
            var coupling = (ChannelCoupling)Math.Max(0, Math.Min(2, couplingCombo.SelectedIndex));
            // R267: the EXTERNAL scale + offset — the divider and the bias
            // the signal crossed before the BNC (his 1000 V order). Full
            // double precision; an invalid entry keeps the last good value
            // and says so (never a silent zero).
            TextBox scaleBox = ch == 0 ? Ch1ExtScale : Ch2ExtScale;
            TextBox offsetBox = ch == 0 ? Ch1ExtOffset : Ch2ExtOffset;
            double scale, offset;
            if (!double.TryParse((scaleBox.Text ?? "1").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out scale) || !(scale > 0) || double.IsInfinity(scale))
            {
                scale = _chanCfg[ch].Scale;
                if (DisplayHint != null)
                {
                    DisplayHint.Text = "CH" + (ch + 1) + " scale must be a POSITIVE number (e.g. 200 for a /200 divider) — keeping "
                        + scale.ToString("0.######", CultureInfo.InvariantCulture) + ".";
                }
            }
            if (!double.TryParse((offsetBox.Text ?? "0").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out offset) || double.IsNaN(offset) || double.IsInfinity(offset))
            {
                offset = _chanCfg[ch].Offset;
                if (DisplayHint != null)
                {
                    DisplayHint.Text = "CH" + (ch + 1) + " offset must be a number (volts, e.g. -330) — keeping "
                        + offset.ToString("0.######", CultureInfo.InvariantCulture) + ".";
                }
            }
            lock (_triggerOptionsGate)
            {
                _chanCfg[ch].Configure(probe, coupling, bwCheck.IsChecked == true, invertCheck.IsChecked == true,
                    scale, offset);
            }
            if (DisplayHint != null)
            {
                DisplayHint.Text = "CH" + (ch + 1) + ": coupling " + coupling
                    + (_chanCfg[ch].BwLimit ? ", BW 20 MHz" : ", full BW")
                    + (_chanCfg[ch].Invert ? ", inverted" : "")
                    + ", probe " + probe.ToString("0", CultureInfo.InvariantCulture) + "X"
                    + ", scale ×" + _chanCfg[ch].Scale.ToString("0.######", CultureInfo.InvariantCulture)
                    + ", offset " + _chanCfg[ch].Offset.ToString("+0.######;-0.######", CultureInfo.InvariantCulture) + " V"
                    + " — linear stage: raw × probe × scale + offset"
                    + (_chanCfg[ch].Invert ? " — polarity inverted after coupling/BW" : "")
                    + (coupling == ChannelCoupling.GND ? " — GROUNDED display; the trigger still uses the raw input"
                        : coupling == ChannelCoupling.AC || _chanCfg[ch].BwLimit
                            ? " — AC/BW is stateful; raw trigger need not match the filtered display" : "")
                    + (_running && _triggerMode
                        ? (_segmented
                            ? " — this segmented run keeps its armed trigger settings; re-arm to use the changed front end for triggering."
                            : " — the armed capture keeps its trigger settings until it finishes; re-arm if it remains waiting on the old condition.")
                        : "");
            }
        }

        // ==================================================================
        // R236 — THE COMPLETION SET: sinc display reconstruction, the
        // acquisition statistics (+trend/histogram), Ref A, the memory
        // depth, the A-B zoom window and AUTO trigger.
        // ==================================================================
        private int FirstEnabledChannel()
        {
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] != null) return ch;
            }
            return -1;
        }

        private void OnSincChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SincCombo == null) return;
            _sincFactor = SincCombo.SelectedIndex == 1 ? 2
                : SincCombo.SelectedIndex == 2 ? 4
                : SincCombo.SelectedIndex == 3 ? 8 : 0;
            if (DisplayHint == null) return;
            DisplayHint.Text = _sincFactor == 0
                ? "Sinc off: the samples are drawn as they are."
                : "Sinc x" + _sincFactor + ": sin(x)/x display reconstruction — the ideal-bandlimited curve between the sample points (Blackman-windowed, 12 taps). DISPLAY-ONLY by law: the measurements, cursors and the recorder stay on the RAW samples, and the chart's time span is unchanged (the rate scales by the same factor).";
        }

        private void OnMemoryChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MemoryCombo == null || _deepBuffer == null) return;
            int cap = MemoryCombo.SelectedIndex == 0 ? 100000
                : MemoryCombo.SelectedIndex == 2 ? 5000000 : 1000000;
            if (cap == _deepBufferCap) return;
            _deepBufferCap = cap;
            // R112 (S4-03): the rolling branch publishes EMPTY rings —
            // the WORKER carries the tail at the adoption (the tick
            // head, the one point where no append is in flight: this
            // very tick appends only AFTER the head, and ticks are
            // serialized on the worker). The old shape copied the tail
            // HERE, on the UI, at the click moment — a drain tick in
            // flight appended its samples to the OLD ring after the
            // copy, and the old ring was dropped at the adoption: a
            // silent seam in the deep history on every depth change
            // (DeepMeasure/export missed up to a tick's worth).
            var freshRings = new ScopeAcquisition.DeepRing[_deepBuffer.Length];
            for (int ch = 0; ch < _deepBuffer.Length; ch++)
            {
                freshRings[ch] = new ScopeAcquisition.DeepRing(cap);
            }
            // R282at A6: the knob's swap is a PUBLISHED request — the
            // drain adopts the fresh rings at its tick head (no AddRange
            // ever lands on a ring the UI is re-seating); with the drain
            // stopped the UI adopts its own ask directly, exactly as
            // before.
            if (_running && !_triggerMode)
            {
                _deepSwapPending = freshRings;   // EMPTY — the worker carries the tail (R112/S4-03)
            }
            else
            {
                // the drain is stopped — no concurrent appender exists;
                // the UI-side carry is safe BY CONSTRUCTION (the old
                // shape, now the SAFE branch)
                for (int ch = 0; ch < _deepBuffer.Length; ch++)
                {
                    var fresh = freshRings[ch];
                    int keep = Math.Min(_deepBuffer[ch].Count, cap);
                    if (keep > 0)
                    {
                        var tail = new double[keep];
                        _deepBuffer[ch].CopyTail(tail);
                        fresh.AddRange(tail);
                    }
                    _deepBuffer[ch] = fresh;
                }
            }
            if (DisplayHint != null)
            {
                DisplayHint.Text = "Memory depth: the deep buffer keeps the last "
                    + (cap >= 1000000 ? (cap / 1000000).ToString(CultureInfo.InvariantCulture) + " M"
                                      : (cap / 1000).ToString(CultureInfo.InvariantCulture) + " k")
                    + " samples per channel (DeepMeasure's input; the ring's tail carried across).";
            }
        }

        private void OnTrendToggle(object sender, RoutedEventArgs e)
        {
            _trendOn = !_trendOn;
            if (_trendOn && _refAState != 0)
            {
                _refAState = 0;   // line 6 is shared — the trend owns it now
                if (RefAButton != null) RefAButton.Content = "Ref A";
            }
            if (TrendButton != null) TrendButton.Content = _trendOn ? "Trend Vpp ✓" : "Trend Vpp";
            if (!_trendOn) ScopeChart.ClearLine(6);
            if (DisplayHint != null)
            {
                DisplayHint.Text = _trendOn
                    ? "Trend: the first enabled channel's Vpp over the last 512 acquisitions, drawn on line 6 — the stats strip below carries mean ± sigma and the histogram."
                    : "Trend off.";
            }
        }

        private void OnRefACycle(object sender, RoutedEventArgs e)
        {
            int ch = FirstEnabledChannel();
            if (ch < 0 || _deepBuffer == null) return;
            _refAState = (_refAState + 1) % 3;
            if (_refAState == 1)
            {
                int n = Math.Min(_deepBuffer[ch].Count, Math.Max(16, _displayWindowSamples));
                if (n < 2)
                {
                    _refAState = 0;
                    return;
                }
                _refA = new double[n];
                _deepBuffer[ch].CopyTail(_refA);
                _refACh = ch;
                // R29/V2 S4-02: freeze the reference's OWN grid with the
                // volts — the ring rides the ACQUIRED stream (the R282as
                // law), so the stream's own clock and mode ARE the grid
                // the samples were taken on.
                _refARateHz = MeasurementRateHz();
                _refAAcqMode = _acquireMode;
                _refAExpired = false;
                if (_trendOn)
                {
                    _trendOn = false;   // line 6 is shared
                    if (TrendButton != null) TrendButton.Content = "Trend Vpp";
                }
            }
            if (RefAButton != null)
            {
                RefAButton.Content = _refAState == 0 ? "Ref A"
                    : _refAState == 1 ? "Ref A ✓"
                    : "Ref A − live ✓";
            }
            if (_refAState == 0) ScopeChart.ClearLine(6);
            if (DisplayHint != null)
            {
                DisplayHint.Text = _refAState == 0 ? "Ref A off."
                    : _refAState == 1
                        ? "Ref A stored: the frozen window (CH" + (_refACh + 1) + ", the last display window in raw volts) is drawn on line 6."
                        : "Ref A − live: the sample-aligned difference (live tail − the reference) is drawn on line 6 — the DUT's drift against its own past.";
            }
        }

        private void OnPackedWireSelected(bool active, bool requested)
        {
            _runAcqCensusToken += active ? " wire=PACKED-v1" : " wire=LEGACY";
            if (requested && ConfigHint != null)
            {
                string outcome = active ? "ADC wire: packed RAW v1 confirmed (16-bit escape possible)."
                    : "ADC wire: legacy (unsupported firmware, 8/16-bit, or non-RAW mode).";
                ConfigHint.Text = (ConfigHint.Text ?? "") + "  " + outcome;
            }
        }

        // The Run/Single code replaces ConfigHint with TransferHint after
        // START. Compose the confirmed session state there instead of letting
        // that replacement silently erase the packing result.
        private string ConfirmedPackedWireHint()
        {
            var enf = _runDevice as Enf.OcsFFT.Transport.EnfDevice;
            if (enf == null || enf.State != DeviceState.Streaming) return "";
            return enf.PackedRawActive ? "  ADC wire: packed RAW v1 confirmed (16-bit escape possible)."
                : "  ADC wire: legacy.";
        }

        // Render one atomic transport snapshot. ACK alone is not data: the
        // two counts describe only accepted packets, in grid samples/channel.
        private static string FormatPackedWireStatus(Enf.OcsFFT.Transport.EnfPackedWireObservation observation)
        {
            if (!observation.Streaming) return "wire: idle";
            if (!observation.Negotiated) return "wire: LEGACY";
            if (observation.NarrowSamples == 0 && observation.Escape16Samples == 0)
                return "wire: PACKED-v1 / waiting for data";
            return "wire: PACKED-v1 / " + observation.ConfiguredBits.ToString(CultureInfo.InvariantCulture)
                + "b " + observation.NarrowSamples.ToString(CultureInfo.InvariantCulture)
                + " · escape 16b " + observation.Escape16Samples.ToString(CultureInfo.InvariantCulture)
                + " samples/ch";
        }

        /// <summary>R264 (the FULL chain, his ask: «نمی‌خوام فقط شبیه‌سازی
        /// باشه»): the ADC resolution combo — the H7's NATIVE set
        /// 8/10/12/14/16 (his first recollection said 6..16, but the H7 has
        /// no 6-bit register mode; the honest list is the native five).
        /// The value rides the request -> the SET_ACQ_CONFIG payload's
        /// TagResolution -> the board's engine_start -> the REAL ADC
        /// resolution register (the firmware in this repo, 85/85 host
        /// tests). Default 16 = the engine's truth.</summary>
        private int AdcResolutionBits()
        {
            int[] bits = { 8, 10, 12, 14, 16 };
            int index = AdcResolutionCombo == null ? 4 : AdcResolutionCombo.SelectedIndex;
            return (index >= 0 && index < bits.Length) ? bits[index] : 16;
        }

        private void OnAdcResolutionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (AdcResolutionCombo == null || DisplayHint == null) return;   // during InitializeComponent
            int bits = AdcResolutionBits();
            if (_tapProducer != null) ScopeTapHub.TrySetResolution(_tapProducer, bits);
            else ScopeTapHub.SetResolution(bits);   // before this scope has started a protected run
            double sqnr = 6.02 * bits + 1.76;
            DisplayHint.Text = "ADC resolution " + bits.ToString(CultureInfo.InvariantCulture)
                + " bit — full-scale SQNR " + sqnr.ToString("F1", CultureInfo.InvariantCulture)
                + " dB (6.02N+1.76). The FFT panel's ADC line and the THD+N preset's ENOB follow it; the frequency math itself is resolution-independent (stated, not faked)."
                + " The FULL chain: the next run's SET_ACQ_CONFIG carries it (TagResolution) and the board's ADCs run it on the real register — with this repo's firmware the engine READS THE RESOLUTION REGISTER BACK after writing it and refuses to start if it did not take (a running stream is the proof, never a label; 88/88 host tests). Reflash the board with this repo's firmware — an older engine accepts the config but silently samples at 16 bit.";
        }

        /// <summary>R278: the ADC sampling time — the H7 ladder's rung the
        /// SMP combo holds, in tenths of a cycle. Index 2 = 8.5 cycles =
        /// the P1 hardcode, so a fresh app and an old flash agree at the
        /// default.</summary>
        private int AdcSampleTimeX10()
        {
            int index = AdcSampleTimeCombo == null ? 2 : AdcSampleTimeCombo.SelectedIndex;
            if (index < 0 || index >= AdcSampleTimeTable.CyclesX10.Length) index = 2;
            return AdcSampleTimeTable.CyclesX10[index];
        }

        /// <summary>R278 (his sample-time order — the smart coupling): one
        /// line that says what the STATE can and cannot do — the silicon
        /// rate ceiling (36 MHz/(smp + N/2 + 0.5), AN5354), the aperture
        /// filter's honest bandwidth (the sampling window averages the
        /// input: -3 dB at 0.44/T, first null at 1/T), and the settling
        /// bound (AN2834 §3.2.7: t_S >= (R_AIN + R_ADC)·C_ADC·ln(2^(N+1)),
        /// the no-reservoir worst case with the datasheet's C_ADC = 4 pF
        /// and the measured R_ADC ≈ 2 kΩ — typical, honestly labelled).
        /// When the dial violates the ceiling the line says so BEFORE Run
        /// refuses.</summary>
        private void UpdateSampleTimeHint()
        {
            if (AdcSampleTimeCombo == null || DisplayHint == null) return;   // during InitializeComponent
            int x10 = AdcSampleTimeX10();
            int bits = AdcResolutionBits();
            double ceiling = AdcSampleTimeTable.MaxRateHz(x10, bits);
            double boardCeiling = Math.Min(2000000.0, ceiling);
            double fs = SelectedSampleRate();
            double rMax = AdcSampleTimeTable.MaxSourceImpedanceOhms(x10, bits);
            System.Text.StringBuilder sb = new System.Text.StringBuilder(320);
            sb.Append("ADC sampling time ").Append(AdcSampleTimeTable.Label(x10))
              .Append(" at ").Append(bits.ToString(CultureInfo.InvariantCulture)).Append(" bit — max rate ")
              .Append(FormatRate(boardCeiling)).Append("S/s");
            if (ceiling > 2000000.0)
            {
                sb.Append(" (the board's 2.0 MS/s window caps it)");
            }
            sb.Append(" · aperture −3 dB ").Append(FormatRate(AdcSampleTimeTable.ApertureMinus3DbHz(x10)))
              .Append("Hz, first null ").Append(FormatRate(AdcSampleTimeTable.ApertureNullHz(x10)))
              .Append("Hz · settles ").Append(bits.ToString(CultureInfo.InvariantCulture))
              .Append(" bit from ≤ ").Append(FormatRate(rMax)).Append("Ω source (typ: R_ADC 2 kΩ + C_ADC 4 pF, no external charge cap)");
            if (fs > ceiling)
            {
                sb.Append("  ⚠ THE DIAL (").Append(FormatRate(fs))
                  .Append("S/s) EXCEEDS THIS WINDOW'S CEILING — Run will refuse. Shorten SMP or the rate.");
            }
            DisplayHint.Text = sb.ToString();
        }

        // ==================================================================
        // R282: the wire's transfer family (his smart-transfer order)
        // ==================================================================

        /// <summary>The K rungs the K combo offers — powers of two, the
        /// board's own aggregation law (2..64).</summary>
        private static readonly ushort[] TransferKChoices = { 2, 4, 8, 16, 32, 64 };

        /// <summary>The wire transfer mode the next run will carry: RAW
        /// (default — the goldens' byte law) or one of the §2.3 aggregates
        /// the board packs per K input samples. No persistence for tool
        /// toggles — a fresh app starts RAW.</summary>
        private byte SelectedTransferMode()
        {
            int sel = TransferModeCombo == null ? 0 : TransferModeCombo.SelectedIndex;
            if (sel == 1) return Enf.OcsFFT.Transport.EnfProtocol.TmMinmax;
            if (sel == 2) return Enf.OcsFFT.Transport.EnfProtocol.TmAvg;
            if (sel == 3) return Enf.OcsFFT.Transport.EnfProtocol.TmSkip;
            if (sel == 4) return Enf.OcsFFT.Transport.EnfProtocol.TmRms;
            if (sel == 5) return Enf.OcsFFT.Transport.EnfProtocol.TmSum;
            return Enf.OcsFFT.Transport.EnfProtocol.TmRaw;
        }

        /// <summary>The aggregation ratio K for the next run (meaningless
        /// on RAW — the combo disables itself and the device law refuses
        /// it anyway).</summary>
        private ushort SelectedTransferK()
        {
            int sel = TransferKCombo == null ? 0 : TransferKCombo.SelectedIndex;
            if (sel < 0 || sel >= TransferKChoices.Length) return TransferKChoices[0];
            return TransferKChoices[sel];
        }

        private void OnTransferModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TransferKCombo == null) return;   // still parsing the XAML
            bool raw = TransferModeCombo == null || TransferModeCombo.SelectedIndex <= 0;
            TransferKCombo.IsEnabled = !raw;      // K is meaningless on RAW
            if (raw) TransferKCombo.SelectedIndex = 0;
            AnnounceTransferPendingIfRunning();   // R282j: a mid-run change names its fate
        }

        /// <summary>R282j (his «SKIP در حالت فعال ...» — the XFER combo
        /// changed mid-run and NOTHING answered): the wire family rides
        /// the CONFIGURE — the board is told the mode at Run time, so a
        /// combo turned while a stream runs cannot take effect until the
        /// next Run, and the old UI said NOTHING (the change looked
        /// dead: «nothing shows in active mode»). The trigger panel's
        /// own live-update law (ApplyTriggerOptionsLive: "the next
        /// capture fires on it") is the convention — the XFER change now
        /// names the running mode, the queued mode, and the fact that
        /// the next Run carries it. The run itself is never touched.</summary>
        private void OnTransferKChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TransferKCombo == null || TransferModeCombo == null) return;   // still parsing
            AnnounceTransferPendingIfRunning();
        }

        private void AnnounceTransferPendingIfRunning()
        {
            // R119: the badge is the PERSISTENT face of this announcement
            // (the hint text below is overwritten by the next hint; the
            // badge beside the XFER combo stays until a run adopts the
            // queued value — his "is this a bug?" question is answered
            // ON the control, by design).
            byte want;
            ushort wantK;
            Enf.OcsFFT.Transport.EnfDevice enf;
            bool pending = TransferPending(out want, out wantK, out enf);
            if (TransferPendingBadge != null)
            {
                TransferPendingBadge.Visibility =
                    pending ? Visibility.Visible : Visibility.Collapsed;
            }
            if (!pending) return;
            ConfigHint.Text = "XFER " + Enf.OcsFFT.Transport.EnfDevice.TransferModeText(want)
                + " \u00f7" + wantK.ToString(CultureInfo.InvariantCulture)
                + " queued \u2014 the board is streaming "
                + Enf.OcsFFT.Transport.EnfDevice.TransferModeText(enf.TransferMode)
                + " \u00f7" + enf.DecimK.ToString(CultureInfo.InvariantCulture)
                + "; the wire family is sent with the NEXT Run (Stop is not needed \u2014 the change rides the next configure). The amber badge beside XFER stays until a run adopts it.";
        }

        /// <summary>R119: is the combo's choice queued behind the live
        /// run? (the ONE computation behind the hint and the badge).</summary>
        private bool TransferPending(out byte want, out ushort wantK,
            out Enf.OcsFFT.Transport.EnfDevice enf)
        {
            want = 0;
            wantK = 1;
            enf = null;
            if (!_running || TransferModeCombo == null) return false;
            enf = _runDevice as Enf.OcsFFT.Transport.EnfDevice;
            if (enf == null) return false;   // a non-ENF run has no wire family to queue
            want = SelectedTransferMode();
            // the R282b law: K is 1 by law on RAW (the run-start path
            // forces it; never read the disabled combo's K there)
            wantK = want == Enf.OcsFFT.Transport.EnfProtocol.TmRaw
                ? (ushort)1 : SelectedTransferK();
            return want != enf.TransferMode || wantK != enf.DecimK;
        }

        /// <summary>R119: refresh the queued badge WITHOUT the hint (the
        /// run start/stop sites — a run that adopts the queued value, or
        /// the stop that ends the queue, clears it here).</summary>
        private void RefreshTransferPendingBadge()
        {
            if (TransferPendingBadge == null) return;
            byte want;
            ushort wantK;
            Enf.OcsFFT.Transport.EnfDevice enf;
            TransferPendingBadge.Visibility =
                TransferPending(out want, out wantK, out enf)
                    ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>R282: the run-start hint — the honest numbers law. The
        /// transfer family announces what the board packs and what the app
        /// receives; the low-rate path announces its averaging. (The old
        /// code wrote the low-rate hint at the TOP of StartRolling and the
        /// run-start clear a hundred lines later WIPED it — a wipe bug
        /// caught while placing this; one composed hint, written once, at
        /// the end of the start path.)</summary>
        private string TransferHint()
        {
            Enf.OcsFFT.Transport.EnfDevice enf =
                _runDevice as Enf.OcsFFT.Transport.EnfDevice;
            if (enf != null && enf.TransferMode != Enf.OcsFFT.Transport.EnfProtocol.TmRaw)
            {
                return "Transfer " + Enf.OcsFFT.Transport.EnfDevice.TransferModeText(enf.TransferMode)
                    + " \u00f7" + enf.DecimK.ToString(CultureInfo.InvariantCulture)
                    + " — the board packs " + enf.DecimK.ToString(CultureInfo.InvariantCulture)
                    + " input samples per wire value; the app receives "
                    + FormatRate(enf.EffectiveSampleRateHz) + "S/s effective"
                    // R282g: SUM's display law, said out loud — his bench
                    // saw a blank chart and did not know it was the mode's
                    // own shape. Now it is impossible to miss.
                    + (enf.TransferMode == Enf.OcsFFT.Transport.EnfProtocol.TmSum
                        ? " — SUM: the trace draws each window's MEAN (sum÷K); the raw i32 energy rides the census Sigma= readout"
                        : "")
                    + (_decimFactor > 1
                        ? " and averages \u00d7" + _decimFactor.ToString(CultureInfo.InvariantCulture)
                          + " to " + FormatRate(_activeSampleRate) + "S/s on the grid"
                        : "")
                    + ".";
            }
            if (_decimFactor > 1)
            {
                // R71 (C34): the bin sentence divides by the analyzer's
                // CURRENT block, carried over the tap hub — the old text
                // burned 4096 in while the analyzer's default is 65536 (a
                // 16x lie at the default, 64x at the top rung of the
                // ladder). The N in the text is the N in the division.
                int fftBlockR71 = ScopeTapHub.LiveFftBlockSamples;
                return "Low-rate mode: the board runs at 3.7 kS/s and the scope decimates \u00d7"
                    + _decimFactor.ToString(CultureInfo.InvariantCulture)
                    + " (averaged) to " + FormatRate(_activeSampleRate) + "S/s effective — real samples, the Hi-Res law. "
                    + "The FFT's resolution: bin = rate/N ("
                    + KnobFormat.Engineering(_activeSampleRate / fftBlockR71, "Hz")
                    + " at the analyzer's current "
                    + fftBlockR71.ToString("N0", CultureInfo.InvariantCulture) + "-point block).";
            }
            return "";
        }

        private void OnAdcSampleTimeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (AdcSampleTimeCombo == null || DisplayHint == null) return;   // during InitializeComponent
            UpdateSampleTimeHint();
            ConfigChanged();   // the next Run's SET carries the rung (TagSampleTime)
        }

        /// <summary>R262 (the FPS ask): the capture-overview strip's toggle —
        /// off hides the strip AND stops its 250 ms repaint timer (zero
        /// cost while hidden).</summary>
        private void OnOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (OverviewCheck == null || ScopeChart == null) return;   // during InitializeComponent
            ScopeChart.IsOverviewVisible = OverviewCheck.IsChecked == true;
        }

        private void OnZoomToggle(object sender, RoutedEventArgs e)
        {
            _zoomOn = !_zoomOn;
            if (ZoomButton != null) ZoomButton.Content = _zoomOn ? "Zoom A–B ✓" : "Zoom A–B";
            if (ZoomPanel != null) ZoomPanel.Visibility = _zoomOn ? Visibility.Visible : Visibility.Collapsed;
            if (DisplayHint != null)
            {
                DisplayHint.Text = _zoomOn
                    ? "Zoom A-B: cursor span or centred source window; long traces may be decimated. File Zoom uses the current full-rate file window."
                    : "Zoom off.";
            }
            if (_zoomOn) DrawZoom();
            else
            {
                _fileZoomPyramid.Retire();
                if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
                // Zoom is hidden: its direct-view copy no longer needs to
                // keep a potentially 2M-sample array alive in this window.
                _zoomScratch = null;
                _zoomTraceNote = null;
                UpdateTraceNotices();
            }
        }

        private void OnPyramidZoomPreviewChanged(object sender, RoutedEventArgs e)
        {
            if (ZoomPyramidPreviewCheck == null || ScopeZoomChart == null || _fileZoomPyramidClosed) return;
            if (ZoomPyramidPreviewCheck.IsChecked != true) _fileZoomPyramid.Retire();
            RefreshFileZoom();
        }

        /// <summary>The always-on acquisition-statistics strip + the trend/
        /// RefA/zoom overlays — riding the 66 ms readout throttle.</summary>
        private void UpdateAnalysisOverlays()
        {
            if (!_running || _triggerMode) return;   // the live path only
            var sb = new StringBuilder(200);
            int histoCh = -1;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                if (histoCh < 0) histoCh = ch;
                var st = _acqStats[ch];
                if (st.Count < 2) continue;
                if (sb.Length > 0) sb.Append("   ");
                sb.Append("CH").Append(ch + 1).Append(" Vpp ")
                  .Append(st.Mean.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append("±").Append(st.Sigma().ToString("0.###", CultureInfo.InvariantCulture))
                  .Append(" [").Append(st.Min.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append("..").Append(st.Max.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append("] n=").Append(st.Count.ToString(CultureInfo.InvariantCulture));
            }
            if (histoCh >= 0 && _trendRing[histoCh].Count >= 8)
            {
                var vals = _trendRing[histoCh].ToArray();
                int[] bins = Histogram1D.Build(vals, 32);
                if (bins != null)
                {
                    if (sb.Length > 0) sb.Append("   ");
                    sb.Append("hist ").Append(Histogram1D.BarsText(bins));
                }
            }
            if (StatsReadoutText != null && sb.Length > 0) StatsReadoutText.Text = sb.ToString();
            if (_trendOn) DrawTrend();
            else if (_refAState != 0) DrawRefA();
            if (_zoomOn) DrawZoom();
        }

        private void DrawTrend()
        {
            int ch = FirstEnabledChannel();
            if (ch < 0 || _trendRing == null) return;
            var vals = _trendRing[ch].ToArray();
            if (vals.Length < 2) return;
            var xs = new double[vals.Length];
            for (int i = 0; i < vals.Length; i++) xs[i] = i;
            ScopeChart.SetParametricData(6, xs, vals);   // R234's reused series — no per-tick build
        }

        private void DrawRefA()
        {
            if (_refA == null || _refA.Length < 2) return;
            // R25/V2 S5-05: the sample-index axis is LENGTH-PURE — one
            // cached array, rebuilt only when the reference's length
            // changes (the old shape allocated a window-sized xs on every
            // tick, in BOTH states). SetParametricData copies into
            // SciChart's own series, so scratch reuse is safe.
            if (_refAxScratch == null || _refAxScratch.Length != _refA.Length)
            {
                _refAxScratch = new double[_refA.Length];
                for (int i = 0; i < _refAxScratch.Length; i++) _refAxScratch[i] = i;
            }
            if (_refAState == 1)
            {
                ScopeChart.SetParametricData(6, _refAxScratch, _refA);
                return;
            }
            // state 2: the sample-aligned difference (live tail - the reference)
            int ch = _refACh;
            // R29/V2 S4-02: THE GRID GUARD. The difference is only honest
            // when the live tail rides the SAME acquired grid the
            // reference was frozen on — the same clock AND the same
            // acquire mode (PeakDetect pairs and Sample singles can share
            // a rate and still disagree about what an index IS). On a
            // mismatch the difference is BARRED, never a fabricated
            // drift: line 6 goes empty and the one-line hint names both
            // grids and the way back. The latch fires the hint ONCE per
            // episode, not every tick.
            double r29LiveRate = MeasurementRateHz();
            if (r29LiveRate != _refARateHz || _acquireMode != _refAAcqMode)
            {
                if (!_refAExpired)
                {
                    _refAExpired = true;
                    ScopeChart.ClearLine(6);
                    if (DisplayHint != null)
                    {
                        DisplayHint.Text = "Ref A EXPIRED — the reference was frozen on "
                            + FormatRate(_refARateHz) + "S/s " + _refAAcqMode
                            + "; the live grid is " + FormatRate(r29LiveRate) + "S/s " + _acquireMode
                            + ". The difference would subtract two different sample grids — cycle Ref A to re-store it on this grid.";
                    }
                }
                return;
            }
            _refAExpired = false;
            if (_deepBuffer == null || _deepBuffer[ch].Count < _refA.Length) return;
            // R25/V2 S5-05: live/diff became REUSED scratches — the
            // steady-state allocation is ZERO (the old shape allocated
            // both, plus xs2, every tick)
            int n = _refA.Length;
            if (_refALiveScratch == null || _refALiveScratch.Length != n) _refALiveScratch = new double[n];
            if (_refADiffScratch == null || _refADiffScratch.Length != n) _refADiffScratch = new double[n];
            _deepBuffer[ch].CopyTail(_refALiveScratch);
            for (int i = 0; i < n; i++)
            {
                _refADiffScratch[i] = _refALiveScratch[i] - _refA[i];
            }
            ScopeChart.SetParametricData(6, _refAxScratch, _refADiffScratch);
        }

        private void DrawZoom()
        {
            bool fileOwner = !_running && _loadedCapture != null;
            if (fileOwner)
            {
                // The file is CH1 regardless of which live sources were
                // previously acquired (or whether Run was ever pressed).
                // Its display checkbox, not _sources, owns visibility.
                int fileChannel = _enable != null && _enable.Length > 0 && _enable[0] != null
                    && _enable[0].IsChecked == true ? 0 : -1;
                DrawFileZoom(fileChannel);
                return;
            }
            int ch = FirstEnabledChannel();
            if (_zoomTraceNote != null)
            {
                _zoomTraceNote = null;
                UpdateTraceNotices();
            }
            if (ch < 0 || _activeSampleRate <= 0)
            {
                ScopeZoomChart.ClearAll();
                return;
            }
            // R261 (the «دیگه کار نمی‌کنن درسته» report on Zoom A–B): the
            // zoom used to read ONLY the rolling deep buffer — in TRIGGERED
            // mode (and on a stopped scope) the panel opened EMPTY, so the
            // button "stopped working". The zoom now follows DeepMeasure's
            // data law: the loaded file, the last triggered window, or the
            // rolling buffer.
            double fs = _activeSampleRate;
            double[] data = null;   // the flat source (file / triggered window)
            int count = 0;
            var ring = _deepBuffer != null ? _deepBuffer[ch] : null;
            bool fromRing = false;
            if (_triggerMode && _deepWindow[ch] != null && _deepWindow[ch].Length > 32)
            {
                data = _deepWindow[ch];   // the current window (post front-end, R260)
                count = data.Length;
            }
            else if (ring != null && ring.Count > 32)
            {
                fromRing = true;
                count = ring.Count;
                // R19/V2 S7-01: the deep ring holds the ACQUIRED (reshaped)
                // stream — HighRes halves it, Average/Envelope reshape it —
                // so its grid is MeasurementRateHz() (the acquired stream's
                // own clock), not the wire rate. The file branch above
                // carries the file's header; the triggered-window branch
                // keeps the wire rate (those windows ride the RAW grid —
                // the R282as law).
                fs = MeasurementRateHz();
            }
            else
            {
                ScopeZoomChart.ClearAll();
                return;
            }
            int span;
            int fromEnd;
            if (CursorsVerticalCheck != null && CursorsVerticalCheck.IsChecked == true && _cursorOffsetsValid)
            {
                double older = Math.Max(_cursorOffsetA, _cursorOffsetB);
                double newer = Math.Min(_cursorOffsetA, _cursorOffsetB);
                span = (int)Math.Round((older - newer) * fs);
                fromEnd = (int)Math.Round(older * fs);
            }
            else
            {
                span = Math.Max(32, count / 8);
                fromEnd = count / 2 + span / 2;
            }
            if (span < 2) { ScopeZoomChart.ClearAll(); return; }
            if (fromEnd > count) fromEnd = count;
            if (fromEnd < span) span = fromEnd;
            if (span < 2) { ScopeZoomChart.ClearAll(); return; }
            if (_zoomScratch == null || _zoomScratch.Length != span) _zoomScratch = new double[span];
            int start = count - fromEnd;
            if (fromRing)
            {
                // R25/V2 S5-04: the bulk tail copy — R257's primitive (ONE
                // lock, two memcpys, no per-sample modulo) instead of span
                // locking-indexer reads. The window [start, start+span)
                // ENDS (fromEnd - span) samples before the newest, which
                // is exactly CopyTail's skipTail. The old loop took the
                // ring's gate per sample: 125k locks per tick at the
                // default span (~7.5M locks/s on the UI thread at 60 fps).
                ring.CopyTail(_zoomScratch, fromEnd - span, span);
            }
            else
            {
                Array.Copy(data, start, _zoomScratch, 0, span);
            }
            double[] view = Transform(ch, _zoomScratch);
            ScopeZoomChart.SetLineData(0, view, fs, 0, 250000);   // FULL rate — no decimation
        }

        // File Zoom always selects the *current* full-rate view, never the
        // whole file behind a Go/trigger slice. Only declared seams are
        // protected; an empty ledger cannot prove physical continuity.
        private void DrawFileZoom(int ch)
        {
            if (DisplayMode != 0)
            {
                RefuseFileZoom("Switch to the Y-T display for file Zoom.");
                return;
            }
            if (ch != 0)
            {
                RefuseFileZoom("Enable CH1; a capture file has no other analog channel.");
                return;
            }
            if (!_deepWindowFullRate || _deepWindowFileStart < 0 || _deepWindow[0] == null)
            {
                RefuseFileZoom("Choose a full-rate file window (Go for a sparse preview).");
                return;
            }
            double[] data = _deepWindow[0];
            CaptureData windowOwner = _loadedCapture;
            if (windowOwner == null) { RefuseFileZoom("The file window no longer has an owner."); return; }
            long windowFileStart = _deepWindowFileStart;
            double[] windowSource = _deepWindowFileSamples;
            bool windowIsLazy = IsLazyFileCapture;
            double fs = windowOwner.SampleRateHz;
            if (fs != _deepWindowFileRate || (!windowIsLazy
                && !object.ReferenceEquals(windowSource, windowOwner.Samples)))
            {
                RefuseFileZoom("The file window's sample source or rate changed; choose the window again or reopen the file.");
                return;
            }
            int start, length;
            string refusal;
            bool cursors = CursorsVerticalCheck != null && CursorsVerticalCheck.IsChecked == true;
            if (!CaptureZoomRange.TrySelect(data.Length, fs, _lastWindowT0, cursors,
                _cursorTimeA, _cursorTimeB, out start, out length, out refusal))
            {
                RefuseFileZoom(refusal);
                return;
            }
            // Existing window ceiling: enforce BEFORE the two potentially
            // large scratch arrays. This is not a total-RAM or latency cap.
            if (length > MaxWindowSamples)
            {
                RefuseFileZoom("Select at most " + MaxWindowSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples between the cursors.");
                return;
            }
            try
            {
                long fileCount = windowIsLazy ? _loadedBigCount
                    : (windowSource == null ? 0 : windowSource.LongLength);
                if (windowFileStart > fileCount || data.LongLength > fileCount - windowFileStart)
                    throw new InvalidDataException("The current file window is outside its capture.");
                long selectedFileStart = checked(windowFileStart + start);
                int[] seams = CaptureGapBoundaries.ForWindow(windowOwner, fileCount, selectedFileStart, length);
                string pyramidNote;
                if (TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,
                    selectedFileStart, length, fs, seams, out pyramidNote)) return;
                // A replacement detected during the preview attempt makes
                // the direct window stale too: clear instead of drawing it.
                if (!object.ReferenceEquals(_loadedCapture, windowOwner) || !object.ReferenceEquals(_deepWindow[0], data)
                    || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart || IsLazyFileCapture != windowIsLazy
                    || !object.ReferenceEquals(_deepWindowFileSamples, windowSource) || windowOwner.SampleRateHz != fs
                    || _deepWindowFileRate != fs || (!windowIsLazy && !object.ReferenceEquals(windowSource, windowOwner.Samples)))
                {
                    RefuseFileZoom("The file window changed; choose the window again or reopen the file.");
                    return;
                }
                if (_zoomScratch == null || _zoomScratch.Length != length) _zoomScratch = new double[length];
                Array.Copy(data, start, _zoomScratch, 0, length);
                double[] view = Transform(0, _zoomScratch);
                if (seams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(view))
                {
                    ScopeZoomChart.SetLineData(0, view, fs, 0, 250000);
                    _zoomTraceNote = "File Zoom uses the current window; only declared gaps are known, not physical continuity.";
                }
                else
                {
                    int hidden = ScopeZoomChart.SetCaptureTraceData(0, view, fs, 0,
                        CaptureTraceProjection.MaxBuckets, seams);
                    _zoomTraceNote = "File Zoom: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                        + " coarse bucket(s) hidden; only declared gaps are known.";
                }
                if (windowOwner.Interrupted) _zoomTraceNote += "  ·  Interrupted prefix; later samples may be missing.";
                if (pyramidNote != null) _zoomTraceNote += "  ·  " + pyramidNote;
                UpdateTraceNotices();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
            {
                RefuseFileZoom(ex.Message);
            }
        }

        // The builder runs on a worker. A completion merely asks the UI to
        // redraw its CURRENT owner and controls; it never delivers old points.
        private void QueuePyramidZoomRefresh()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_fileZoomPyramidClosed || !IsLoaded || !_zoomOn || _running || _loadedCapture == null
                    || ZoomPyramidPreviewCheck == null || ZoomPyramidPreviewCheck.IsChecked != true) return;
                DrawZoom();
            }));
        }

        // Opt-in, display-only preview for a fully loaded file. A lease holds
        // the shared element-payload reservation during this bounded UI query.
        // Lazy slices and live data keep the existing path and never start a
        // whole-file snapshot. The caller has already validated the ledger and
        // the selected window; the raw measurement window is not replaced.
        private bool TryDrawFileZoomPyramid(CaptureData owner, double[] window, double[] windowSource,
            long windowFileStart, long selectedFileStart, int length, double fs, int[] seams, out string note)
        {
            note = null;
            if (ZoomPyramidPreviewCheck == null || ZoomPyramidPreviewCheck.IsChecked != true) return false;
            if (_fileZoomPyramidClosed || IsLazyFileCapture || owner == null || owner.Samples == null)
            {
                note = "Pyramid preview needs a fully loaded file; using the current direct view.";
                return false;
            }
            // Bind the already-validated ledger and selection to the exact
            // owner/window/source/rate the caller observed, not new fields
            // that could have changed between validation and this attempt.
            if (!object.ReferenceEquals(_loadedCapture, owner) || !object.ReferenceEquals(_deepWindow[0], window)
                || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart
                || !object.ReferenceEquals(_deepWindowFileSamples, windowSource)
                || !object.ReferenceEquals(owner.Samples, windowSource) || owner.SampleRateHz != fs || _deepWindowFileRate != fs)
            {
                note = "Pyramid preview window changed; using the current direct view.";
                return false;
            }
            if (windowSource == null || selectedFileStart < 0 || selectedFileStart > windowSource.LongLength
                || length > windowSource.LongLength - selectedFileStart)
            {
                note = "Pyramid preview window is outside its owner; using the current direct view.";
                return false;
            }
            CapturePyramidSlot.Lease lease = null;
            try
            {
                // Refuse an unusable chart cap before admitting a whole-file
                // build. Each pyramid bucket needs four exact points.
                int pointCap = ScopeZoomChart.CaptureSparseBucketBudget(CaptureTraceProjection.MaxBuckets) * 2;
                int budget = CapturePyramidView.LimitBucketsForPoints(CaptureTraceProjection.MaxBuckets, pointCap);
                string detail;
                CapturePyramidSlotState state = _fileZoomPyramid.Request(owner, QueuePyramidZoomRefresh, out detail);
                if (state != CapturePyramidSlotState.Ready || !_fileZoomPyramid.TryAcquire(owner, out lease))
                {
                    note = state == CapturePyramidSlotState.Building
                        ? "Pyramid preview is building; using the current direct view."
                        : "Pyramid preview unavailable: " + (detail ?? "the index was retired") + " Using the current direct view.";
                    return false;
                }
                int start = checked((int)selectedFileStart);
                int end = checked(start + length);
                // ForWindow has validated the ENTIRE current ledger. Only
                // publish if its selected seams match the owned snapshot.
                if (!lease.MatchesWindowSeams(start, length, seams))
                {
                    _fileZoomPyramid.Retire();
                    note = "Pyramid preview seams changed; using the current direct view.";
                    return false;
                }
                var scratch = new EnvelopeBucket[budget];
                var x = new double[budget * CaptureTraceProjection.PointsPerBucket];
                var y = new double[x.Length];
                int hidden, edge;
                int points = lease.FillTrace(start, end, budget, fs, 0, PositionOf(0), VdivOf(0),
                    scratch, x, y, out hidden, out edge);
                if (lease.IsRetired || !object.ReferenceEquals(_loadedCapture, owner)
                    || !object.ReferenceEquals(_deepWindow[0], window) || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart
                    || !object.ReferenceEquals(_deepWindowFileSamples, windowSource) || !object.ReferenceEquals(owner.Samples, windowSource)
                    || owner.SampleRateHz != fs || _deepWindowFileRate != fs || !_zoomOn || _running
                    || ZoomPyramidPreviewCheck.IsChecked != true)
                {
                    note = "Pyramid preview owner changed; using the current direct view.";
                    return false;
                }
                Array.Resize(ref x, points); Array.Resize(ref y, points);
                ScopeZoomChart.SetCaptureSparseData(0, x, y);
                // The ready pyramid replaces the direct-copy fallback. The
                // chart owns its sparse data; the old direct copy is idle.
                _zoomScratch = null;
                _zoomTraceNote = "File Zoom: pyramid preview (display only; no uniform cursor/overview mirror); "
                    + hidden.ToString(CultureInfo.InvariantCulture) + " coarse bucket(s) hidden; "
                    + edge.ToString(CultureInfo.InvariantCulture) + " edge break(s); "
                    + ((lease.Interrupted || owner.Interrupted) ? "interrupted prefix; " : "") + "only declared gaps are known.";
                UpdateTraceNotices();
                return true;
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is InvalidDataException
                || ex is ArgumentException || ex is OverflowException || ex is InvalidOperationException)
            {
                _fileZoomPyramid.Retire();
                note = "Pyramid preview unavailable: " + ex.Message + " Using the current direct view.";
                return false;
            }
            finally { if (lease != null) lease.Dispose(); }
        }

        private void RefuseFileZoom(string reason)
        {
            _fileZoomPyramid.Retire();
            ScopeZoomChart.ClearAll();
            _zoomScratch = null;
            _zoomTraceNote = "File Zoom unavailable: " + reason;
            UpdateTraceNotices();
        }

        // Cursor events on a stopped file have no live tick to refresh Zoom.
        private void RefreshFileZoom()
        {
            if (_zoomOn && !_running && _loadedCapture != null) DrawZoom();
        }

        // ---------------- AUTO: the free-run fallback ----------------

        private void EnsureAutoTimer()
        {
            if (_autoTimer != null) return;
            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _autoTimer.Tick += OnAutoSweepTimer;
        }

        private int AutoSweepBudgetMs()
        {
            // The classic AUTO budget: a few windows' worth of patience.
            double windowSeconds = _displayWindowSamples / Math.Max(1.0, _activeSampleRate);
            return Math.Max(150, (int)(windowSeconds * 4000.0));
        }

        private void OnAutoSweepTimer(object sender, EventArgs e)
        {
            if (!_running || !_triggerMode || !_autoMode)
            {
                if (_autoTimer != null) _autoTimer.Stop();
                return;
            }
            if (_autoHandoffInFlight) return;   // R24: a handoff owns the cycle
            if (Environment.TickCount - _lastWindowAt < AutoSweepBudgetMs()) return;
            // The AUTO law: no edge for the whole budget -> the scope shows
            // life anyway (one free-run window), then re-arms the trigger.
            // R24/V2 S5-03: the WHOLE handoff rides a worker now — the UI
            // thread never Waits the capture task (the old task.Wait(250)
            // was a 250 ms UI block per sweep) and never sweeps beside a
            // live task (AutoSweep runs ONLY after the old task completed;
            // the old shape could leave THREE consumers dividing one
            // stream — the stalled task, the new task, and the sweep).
            _autoHandoffInFlight = true;
            _stopTriggered = true;
            Task old = _triggerTask;
            int myGeneration = _triggerGeneration;
            Task.Run(delegate { RunAutoSweepHandoff(old, myGeneration); });
        }

        /// <summary>R24/V2 S5-03: the AUTO sweep handoff, OFF the UI
        /// thread. The worker waits the old capture task (bounded, 250 ms
        /// — on the WORKER thread now), then marshals back: sweep + rearm
        /// only if this handoff still owns the run. A task that will not
        /// exit DEFERS the sweep — the honest outcome; the old shape
        /// cleared the flag regardless and revived the stalled task
        /// forever (it kept stealing samples from every later run). The
        /// flag stays UP on the deferred path and the next tick retries
        /// the handoff; the UI stayed responsive throughout.</summary>
        private void RunAutoSweepHandoff(Task old, int myGeneration)
        {
            if (old != null)
            {
                try { old.Wait(250); }
                catch (Exception) { }
            }
            bool exited = old == null || old.IsCompleted;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (myGeneration != _triggerGeneration || !_running || !_autoMode)
                {
                    // a Stop / restart / newer arm owns the run — its own
                    // path manages the flag; this handoff just leaves
                    _autoHandoffInFlight = false;
                    return;
                }
                if (!exited)
                {
                    // the stalled-consumer disease: sweeping now would put
                    // a THIRD consumer on the stream. Defer — no samples
                    // are stolen, the decimated trigger simply waits.
                    _autoHandoffInFlight = false;
                    ConfigHint.Text = "AUTO: the capture task is not exiting — sweep deferred (no samples are stolen; the UI stays responsive).";
                    return;
                }
                AutoSweep();
                if (!_running || !_autoMode)
                {
                    _autoHandoffInFlight = false;
                    return;
                }
                int generation = ++_triggerGeneration;
                _stopTriggered = false;
                ScopeTapProducer triggerProducer = _tapProducer;
                _triggerTask = Task.Run(delegate { TriggerLoop(generation, triggerProducer); });
                _lastWindowAt = Environment.TickCount;
                _autoHandoffInFlight = false;
            }));
        }

        /// <summary>One free-run window through the SAME honest pipeline
        /// (front end -> acquisition mode -> measurements -> transform ->
        /// display) — AUTO is not a blank screen.</summary>
        private void AutoSweep()
        {
            int n = Math.Max(64, _preSamples + _postSamples);
            int display = DisplayMode;
            bool tapAnnounced = false;
            object tapWindowId = null;   // allocated only when a tap actually listens
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                double[] chunk = _sources[ch].Generate(n);
                if (chunk == null || chunk.Length == 0) continue;
                _chanCfg[ch].SetSampleRate(_activeSampleRate);
                bool observeTapFrontEnd = ScopeTapHub.HasSubscribers;
                long tapSubscriptionEpoch = observeTapFrontEnd ? ScopeTapHub.MsoSubscriptionEpoch : -1L;
                long frontEndRevision = observeTapFrontEnd ? _chanCfg[ch].BeginFrontEndObservation() : 1L;
                chunk = _chanCfg[ch].Process(chunk);
                ChannelFrontEndState observedFrontEnd = null;
                if (observeTapFrontEnd)
                    _chanCfg[ch].TryCompleteFrontEndObservation(frontEndRevision, out observedFrontEnd);
                if (_acquireMode == AcquireMode.PeakDetect) chunk = ScopeAcquisition.PeakDetect(chunk);
                else if (_acquireMode == AcquireMode.HighRes) chunk = ScopeAcquisition.HighRes(chunk);
                else if (_acquireMode == AcquireMode.Average) chunk = _avgers[ch].Process(chunk);
                else if (_acquireMode == AcquireMode.Envelope) chunk = _envelopes[ch].Process(chunk);
                // R282as (the exactly-2x fix, the AUTO twin): the sweep's
                // acquired stream rides its OWN clock — the meters, the
                // tap header, and the window's drawn rate.
                double acqRate = AcquiredRateHz(_activeSampleRate);
                _acqRateHz = acqRate;
                if (chunk == null || chunk.Length == 0)
                {
                    // A buffered source may return one sample, which
                    // HighRes turns into no output. Retire an unverified
                    // old window without pretending this was a wire gap.
                    if (observedFrontEnd == null && ScopeTapHub.HasSubscribers)
                        ScopeTapHub.TryMarkFrontEndUnverified(_tapProducer, ch, tapSubscriptionEpoch);
                    continue;
                }
                if (!tapAnnounced && ScopeTapHub.HasSubscribers)
                {
                    // AUTO applies the acquire mode; it is not the raw
                    // triggered-window representation. Name that pair first.
                    ScopeTapHub.TrySetProvenance(_tapProducer,
                        BuildTapProvenance(acqRate, _acquireMode, 1));
                    tapWindowId = new object();   // one logical sweep, not a physical sync claim
                    tapAnnounced = true;
                }
                AnnounceAcquiredRate(acqRate, _tapProducer);
                // R257: AUTO free-runs through the same tap as the rolling
                // drain (the FFT/STFT windows see the sweep's chunks).
                if (tapAnnounced && ScopeTapHub.HasSubscribers)
                {
                    ScopeTapHub.TryFeedObservedTriggeredWindow(true, _tapProducer, tapWindowId, ch, chunk, observedFrontEnd, tapSubscriptionEpoch);   // the observation spans this sweep's Process
                }
                // R256: the same continuous-edge law as DisplayTriggered —
                // AUTO's per-sweep windows were starving freq/duty the
                // same way (one cycle per sweep at 50 Hz).
                _measurements[ch].ResetRecord();
                _measurements[ch].Add(chunk);
                _deepBuffer[ch].AddRange(chunk);
                // R65: the AUTO sweep feeds the ring too — the fed total
                // advances (the ledger's coordinate system counts every
                // feed, whatever path made it); NO seam is named here:
                // this path carries no wire anchor, and a source without
                // an index cannot name a hole (the S7-03 class — never a
                // fabricated one).
                if (_deepFedTotalR65 != null && ch < _deepFedTotalR65.Length)
                {
                    _deepFedTotalR65[ch] += chunk.Length;
                }
                double[] view = Transform(ch, chunk);
                if (display == 0)
                {
                    ScopeChart.SetLineData(ch, view, acqRate, XPosSeconds(ch), _profile.ScopeMaxPointsPerRender);
                }
            }
            _lastTriggerStatus = "AUTO (free-run)";
            UpdateStatus();
        }

        private void OnRunStop(object sender, RoutedEventArgs e)
        {
            // R174.10: a held-down instrument is blocked from the board —
            // the max-performance LA holds this one down so its ADC is not
            // a load on the logic engine's capture. The refusal names the
            // holder; nothing here guesses at the cause.
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.Oscilloscope);
            if (held != null)
            {
                ConfigHint.Text = "\u26a0 Oscilloscope held down: " + held
                    + " — the capture is refused while the max-performance LA holds it.";
                return;
            }
            if (_running)
            {
                _autoPausedByMaxPerf = false;
                Stop("Stopped.");
                return;
            }
            _autoPausedByMaxPerf = false;
            _singleRollingPending = false;   // R269: a manual Run cancels any pending one-window single
            RetireLazyScan();   // R22: a live run owns the screen — the pending file scan is retired
            int modeSel = Math.Max(0, ModeCombo.SelectedIndex);
            if (modeSel == 1 || modeSel == 2)
            {
                StartTriggered(false);   // R236: 2 = Triggered (auto) — the free-run fallback
            }
            else
            {
                StartRolling();
            }
        }

        // R153 (his intermittent Single crash): a breadcrumb per stage.
        // Log flushes every line, so if the process dies NATIVELY (a
        // chart/AX fault — no managed handler runs), the log's last
        // "single:" line names the stage that took it down. Managed
        // faults are caught here and written with the same tag.
        private static void SingleStep(string stage)
        {
            try { Log.Debug("single: " + stage); } catch (Exception) { }
        }

        private void OnSingle(object sender, RoutedEventArgs e)
        {
            try
            {
                OnSingleCore(sender, e);
            }
            catch (Exception ex)
            {
                Log.Error("single: FAILED at the last named stage", ex);
                Enf.OcsFFT.Core.Diagnostics.CrashWatch.WriteReport(ex, "single");
                ConfigHint.Text = "Single failed: " + ex.Message + " — the details are in the log.";
            }
        }

        private void OnSingleCore(object sender, RoutedEventArgs e)
        {
            RetireLazyScan();   // R22: a live capture owns the screen — the pending file scan is retired
            // R269 (his rolling-Single verdict: «بخش single رو هم که ما هنوز
            // درست نکردیم در حالت rolling»): in ROLLING mode a Single is a
            // FREEZE, not a trigger arm — the old path switched to a
            // triggered capture whose level might never cross, leaving the
            // (freshly cleared) chart blank: the same «سینگل رو که می‌زنم
            // دیتا نمایش داده نمی‌شه» in a new coat. Running: the live
            // window freezes as-is. Stopped: one rolling window is
            // captured, then the run stops on its own.
            int modeSel = Math.Max(0, ModeCombo.SelectedIndex);
            if (modeSel == 0)
            {
                if (_running)
                {
                    SingleStep("rolling: freezing the live window (Stop)");
                    Stop("Single (rolling): the window is frozen — Run resumes the stream.");
                    SingleStep("rolling: frozen");
                }
                else
                {
                    SingleStep("rolling: arming one window (StartRolling)");
                    _singleRollingPending = true;
                    StartRolling();
                    SingleStep("rolling: armed");
                }
                return;
            }
            // R282l (his verdict — «وقتی دکمه سینگل رو میزنم در حالت تریگر
            // اتفاقی نمیافته و هیچ دیتایی روی چارت و اوورویو نمیاد», STILL
            // broken after the R282k display fix): the display race was
            // real but it was the SMALLER half. The CAPTURE-side root:
            // Single was the only zero-gap Stop→Start path in the app —
            // Stop(null) kicks the device teardown OFF the UI thread (join
            // the capture task, the wire STOP roundtrip — up to 2 x 500 ms
            // on a busy wire, the 250 ms settle beat, the finals read,
            // Close), and StartTriggered's TryBuildSources then waits only
            // 1500 ms for it and FAST-FAILS ("The previous session is
            // still closing the board — Run again in a moment", a dim
            // ConfigHint line and nothing else: his «هیچ اتفاقی نمیافته»).
            // A human Stop→Run works because seconds pass before Run; a
            // Single press has ZERO seconds. The restart now waits for the
            // board OFF the UI thread and starts the one-shot the moment
            // the teardown completes (the hint says so while it waits).
            if (_running)
            {
                Stop(null);
            }
            RestartAfterTeardown(true);
        }

        /// <summary>R282l: start a triggered run WHEN THE BOARD IS FREE —
        /// off the UI thread. A restart queued here dies if anything newer
        /// starts (the ticket law: every StartRolling/StartTriggered bumps
        /// _restartTicket, so a queued single never fires over a newer
        /// run); the 10 s bound is wider than any healthy teardown, and a
        /// pathologically stuck board still gets StartTriggered's own
        /// honest one-session refusal at the end of it.</summary>
        private void RestartAfterTeardown(bool single)
        {
            Task teardown = _deviceTeardown;
            if (teardown == null || teardown.IsCompleted)
            {
                StartTriggered(single);
                return;
            }
            int ticket = ++_restartTicket;
            ConfigHint.Text = (single ? "Single" : "Re-arm")
                + " — the previous session is still closing the board (one session at a time); "
                + "the new run starts the moment it is free.";
            Task.Run(delegate
            {
                try { teardown.Wait(10000); }
                catch (Exception) { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (ticket != _restartTicket) return;   // a newer start owns the scope
                    if (_running) return;                    // someone started without us
                    StartTriggered(single);
                }));
            });
        }

        /// <summary>R62 (S5-09 — the last UI freeze): the start paths used to
        /// wait the previous session's teardown ON the UI thread
        /// (TryBuildSources' 1.5 s Wait); now they return immediately and
        /// the start rides the R282l law — off the UI thread, ticket-
        /// guarded. R100 trued the arming bound: every honest BUSY refusal
        /// re-asks this law (the head defer, the deferred retry that finds
        /// the close still walking, and TryBuildSources' busy gate itself),
        /// so a genuinely slow close re-arms once per expired 10 s wait —
        /// the promise "restarts itself the moment it is free" keeps
        /// itself for as long as the close is honest. Only two shapes
        /// never defer: the FAULTED chain (its borrower must exit first)
        /// and a CONFIG refusal (the user's own dial).</summary>
        private bool DeferStartIfTeardownBusy(bool single, bool rolling)
        {
            Task teardown = _deviceTeardown;
            if (teardown == null || teardown.IsCompleted) return false;
            Enf.OcsFFT.Core.Streams.TeardownChain faultChain = _teardownChain;
            if (faultChain != null && faultChain.FaultedStopping) return false;   // the honest error, never a defer
            if (_startDeferArmed) return false;   // already queued — the honest refusal (the arming bound)
            _startDeferArmed = true;
            int ticket = ++_restartTicket;
            ConfigHint.Text = (rolling ? "Run" : (single ? "Single" : "Re-arm"))
                + " — the previous session is still closing the board (one session at a time); "
                + "the new run starts the moment it is free.";
            Task.Run(delegate
            {
                try { teardown.Wait(10000); }
                catch (Exception) { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (ticket != _restartTicket) { _startDeferArmed = false; return; }   // a newer start owns the scope
                    if (_running) { _startDeferArmed = false; return; }                    // someone started without us
                    _startDeferArmed = false;
                    if (rolling) StartRolling(); else StartTriggered(single);
                }));
            });
            return true;
        }

        private void StartRolling()
        {
            // R100: the R282l head bump is GONE — a direct start that FAILS
            // must not kill a queued restart (his double-press: the second
            // Run press bumped the ticket and murdered the restart the hint
            // had just promised him; nothing ever came back). A queued
            // restart dies on a NEWER queued intent (the queue's own
            // ticket) or on a start that actually ran (the callbacks' own
            // _running check) — never on a failed attempt.
            if (DeferStartIfTeardownBusy(false, true)) return;   // R62 (S5-09): zero UI wait — the start rides the teardown's completion
            string error;
            if (!TryBuildSources(out error, false))
            {
                ConfigHint.Text = error;
                // R282am (his >1 MS/s bench): a refusal the log never
                // carried is a question the next bench cannot answer —
                // his 2ch x 1.1 MS/s attempt left NOTHING in the log
                // (the gate paths return long before the exception
                // handler that logs). Every refusal now lands by name.
                Log.Warn("Run refused (rolling): " + error);
                // R100: a BUSY refusal keeps its own promise — the restart
                // re-asks the defer law off-thread on the chain that is
                // actually closing the board (a mid-run rebuild's fresh
                // real chain, or the no-op chained behind a still-closing
                // real one); the FAULTED and CONFIG refusals never re-ask
                // (a fault hold is never free until its borrower exits; a
                // bad dial is the user's own to fix).
                if (_startBusyRefusal && DeferStartIfTeardownBusy(false, true)) return;   // R100: the busy refusal re-queues — the promise keeps itself
                return;
            }
            AttachPump();   // R251m: the rolling drain rides the pump, never the UI thread's mercy
            SyncChannelVisibility();   // R255-a: the lines mirror the checkboxes that built this run
            // R282an (the run-start crash fence — his FEEE bench: the
            // 12:24:07 1-channel ~1.9 MS/s run died natively BEFORE the
            // first census, so its full config left the log with it —
            // the pump line named the channel count and nothing else;
            // the R282aj knob fence already names every timebase rung,
            // and this is the same medicine for the RUN moment: every
            // start names its whole acquisition at second zero, before
            // one sample flows — a crash in second 0 is never again a
            // run we cannot reconstruct from the log alone).
            int r282anCh = 0;
            for (int r282anC = 0; r282anC < _sources.Length; r282anC++)
            {
                if (_sources[r282anC] != null) r282anCh++;
            }
            Log.Info("Run start (rolling): "
                + r282anCh.ToString(CultureInfo.InvariantCulture) + " ch"
                + " · dial " + FormatRate(SelectedSampleRate())
                + " · grid " + FormatRate(_activeSampleRate)
                + _runAcqCensusToken
                + " · win " + KnobFormat.Engineering(_rollingWindowSeconds, "s")
                + " · mirror " + FormatRate(RollingMirrorTarget()) + "S/ch"
                + " · fifo " + FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"   // R282at-B13: the fixed ceiling (FIFO-ONCE)
                + " · budget " + StreamDrain.PointsPerTick(
                    _activeSampleRate > 0 ? _activeSampleRate : SelectedSampleRate(),
                    TickIntervalMs).ToString(CultureInfo.InvariantCulture) + "/tick"
                + (_decimFactor > 1
                    ? " · decim " + _decimFactor.ToString(CultureInfo.InvariantCulture)
                    : ""));
            // R270/R282: the low-rate and transfer announcements are
            // composed ONCE at the end of the start path (TransferHint) —
            // the old early write here was wiped by the run-start clear a
            // hundred lines below and never shown.
            // R255-b: the pending queues and their absolute anchors are
            // PER-RUN — the chart's BeginStream re-zeros its stream positions
            // for the new run, and the math anchor shares that origin (a
            // survivor from the previous run would anchor the math trace at
            // a phantom index).
            MathTickStop();
            if (_mathFormula != null) MathTickEnsure();   // R255-a: a config-restored formula is live from tick one
            // R282f: a fresh run follows at the knob's width on the live
            // edge — no survivor width/offset from the previous run.
            _liveViewWidthSeconds = double.NaN;
            _liveViewOffsetSeconds = 0;

            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }

            // R275 (the rolling record window — his rolling-Vpp verdict:
            // «توی مود رولینگ Vpp سینوس رو 4 و 4 دهم حساب می‌کنه ولی توی
            // تریگر مشکلی نداره ... هر بار یک طوری»): the rolling record
            // now describes the VISIBLE WINDOW (10 x s/div at the run's
            // rate), the same span the chart shows — a startup transient
            // scrolls out of the measurement exactly like it scrolls out
            // of the trace, instead of living in min/max forever (the
            // since-run-start law every rolling Vpp anomaly shared: the
            // frozen 4.46 V on a 3 V sine, the DC-after-sine Vpp, the
            // run-to-run scatter). Triggered/AUTO keep window 0 (their
            // ResetRecord-per-capture law is the bench semantics already).
            long recWindowSamples = _activeSampleRate > 0
                ? (long)Math.Ceiling(_activeSampleRate * _rollingWindowSeconds)
                : 0;
            ApplyRecordWindow(recWindowSamples, _rollingWindowSeconds);

            _triggerMode = false;
            _lastTriggerStatus = "";
            if (_avgers != null)
            {
                for (int ch = 0; ch < _avgers.Length; ch++) _avgers[ch].Reset();   // R232: a new run is a new experiment
            }
            if (_chanCfg != null)
            {
                for (int ch = 0; ch < _chanCfg.Length; ch++) _chanCfg[ch].Reset();   // R235: the capacitors discharge
            }
            if (_envelopes != null)
            {
                for (int ch = 0; ch < _envelopes.Length; ch++) _envelopes[ch].Reset();   // R235: a fresh envelope cycle
            }
            _readoutTickMs = 0;   // R232: the first live tick refreshes the readout immediately
            _readoutDueMs = 66;   // R282at-B3: the adaptive throttle re-arms with the run
            // R251b (the drain law): the pull budget is RATE-AWARE and
            // CHANNEL-COUNT-INDEPENDENT — the old law divided the render
            // allowance by the enabled channels, and at three ENF channels
            // the per-channel drain capacity collapsed onto the arrival
            // rate (202 vs 200 kS/s — one percent of headroom): one
            // delayed tick built a backlog the cap could never repay, the
            // tap rings overflowed, the traces jumped and the render FPS
            // see-sawed. The law now lives in Core (StreamDrain) with its
            // own self-test: rate * interval * CatchUpTicks, clamped.
            _pointsPerTick = StreamDrain.PointsPerTick(SelectedSampleRate(),
                TickIntervalMs);   // R251g: the demand law — the budget derives from the ACTUAL interval
            // R282aj: THE WINDOW-SCALED RETENTION (his «پهنای بافر ایکس رو
            // بیشتر نمی کنه» order): the mirror ring and the render
            // FIFO start at the window's own span, not the one-size
            // 131072 / 8x-plot defaults — a 10 s window at 25 kS/s needs
            // 264k of mirror; the old caps showed the newest sliver only.
            // The growth is IN PLACE (GrowStreamMirrorCapacity copies the
            // history forward — nothing is dropped, the R282g law).
            EnsureRollingRetention();
            ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());   // R66 scrollback (mirror) + R282at-B13 (agent 3): FIFO-ONCE — the render series ride the fixed 2.10 Mpts ceiling, the retarget class is dead
            PrepareDisplayForRun();
            if (DisplayMode == 1) ScopeChart.SetAxisAutoRange(true, true);
            ApplyGraticule();
            if (_refSamples != null)
            {
                ConfigHint.Text = "Reference " + _refName
                    + " is hidden while Rolling runs (an absolute-time axis cannot align a second capture) — stop to compare.";
            }

            _fps.Reset();
            _runStartTickMs = Environment.TickCount;   // R251f: the flow census t=0
            _censusDropBase = -1;
            _censusDgramBase = -1;   // R282: the rx= meter re-baselines with the run
            _censusByteBase = -1;   // R251j: the drop rate re-baselines with the run's own taps
            // R257: the run is LIVE on the tap hub — the analyzer windows
            // (FFT/STFT) read the stream from the first sample; the header
            // carries the rate and the regime (rolling = the coupled,
            // channel-processed acquired stream).
            // R282as (the exactly-2x fix): the tap carries the ACQUIRED
            // stream's rate (HighRes halves it) — the header and the
            // chunks must agree on the clock from sample zero.
            double tapRate = AcquiredRateHz(_activeSampleRate);
            // P1-4: the tap's wire ledger starts with the run — every
            // channel's first chunk just seeds it (no hole before the
            // first sample), and the OLD run's holes died with its rings.
            _tapWireEnd = new long[_sources.Length];
            _tapWireRate = new double[_sources.Length];
            _tapWireRatio = new long[_sources.Length];
            _tapRawWireEnd = new long[_sources.Length];
            for (int twi = 0; twi < _tapWireEnd.Length; twi++)
            {
                _tapWireEnd[twi] = -1;
                _tapWireRate[twi] = -1.0;
                _tapWireRatio[twi] = -1;
                _tapRawWireEnd[twi] = -1;
            }
            ScopeTapHub.RunStarted(_sources.Length, tapRate, "rolling", AdcResolutionBits(),
                BuildTapProvenance(tapRate, _acquireMode, _decimFactor), out _tapProducer);   // provenance and producer lease start together
            // R152: the tap hub's live-board handle is published by BoardSession
            // (the app's one board connection) — the FFT analyzer's
            // hardware-parity panel rides that session whether this run
            // is on the board, on synthetic sources, or not running.
            // R251p: the per-channel pull meters start with the run — the
            // first census line's deltas are the run's own, not the
            // previous run's tail.
            for (int ch = 0; ch < _chanPulledTotal.Length; ch++)
            {
                _chanPulledTotal[ch] = 0;
                _chanPulledBase[ch] = 0;
            }
            _lastTimeBoxFraction = StreamDrain.BaseTimeBoxFraction;
            _drainRoundHead = 0;   // R251q: the round starts at the front with the run
            _gc0Base = GC.CollectionCount(0);   // R251c: the GC readout starts with the run
            _gc1Base = GC.CollectionCount(1);   // R251g: Gen1 pauses (5-15 ms) are a real dip source
            _gc2Base = GC.CollectionCount(2);
            _gcBaseTickMs = Environment.TickCount;
            _gc0Rate = 0;
            _gc1Rate = 0;
            _gc2Rate = 0;
            _secTickMax = 0;   // R251g: the phase maxima start with the run
            _secReadMax = 0;
            _secStatMax = 0;
            _lastTickStart = 0;   // R282af: the elapsed clock starts with the run
            _drainMsSum = 0;      // R282af: the drain phase's census starts clean
            _drainMsCount = 0;
            _drainMsMax = 0;
            _tickElapsedMaxMs = 0;
            _drainCapSum = 0;     // R282ak: the granted-ceiling census starts with the run
            _drainYieldCount = 0;   // R282ag: the yield + box-death census
            _boxSpentCount = 0;
            _secTickMax = 0;      // R282at A5: the whole meter family starts the run clean
            _secReadMax = 0;
            _secStatMax = 0;
            _secDoneReadMax = 0;   // R282at part B: the UI census second starts clean + re-arms
            _secDoneStatMax = 0;
            _viewAdvMaxMs = 0;   // R282at-B4: the advance meter starts the run clean
            _secDoneAdvMaxMs = 0;
            _drainPullGen = 0;   // R282at-B5: the generation re-arms with the run (the reset's own publish carries 0 == the watermark)
            _lastSeenPullGen = 0;
            _drawnSpanRightSeconds = double.NaN;   // B5: no drawn edge until the first rewrite
            _uiTickMaxMs = 0;   // R282at-B5: the new meters start the run clean
            _secDoneUiTickMaxMs = 0;
            _uiTickFires = 0;   // R282at-B6: the survival meter starts the run clean
            _secDoneUiTickFires = 0;
            _pinPathMaxMs = 0;
            _secDonePinPathMaxMs = 0;
            _seriesStalenessMaxMs = 0;
            _secDoneSeriesStalenessMs = 0;
            _axisSeriesGapMaxMs = 0;   // R56: the direct gap + the knob path start the run clean
            _axisSeriesGapSamples = 0;
            _secDoneAxisSeriesGapMs = 0;
            _secDoneAxisSeriesGapSamples = 0;
            _knobPathMaxMs = 0;
            _secDoneKnobPathMaxMs = 0;
            _uiSecAnchor = 0;
            // R282at A5: the structural snapshot starts the run clean too
            // (the census must never print the previous run's second) and
            // the rotation anchor re-arms at the first tick
            // R282at part B: the worker-owned trio zeroes FIRST — the
            // reset's own publish carries them (the render's anchor clears
            // NOW, not at the worker's first tick).
            _drainPullTimestamp = 0;          // R282ah/B: no pull yet — the window rides the edge
            _drainPullIntervalSeconds = 0;
            _drainAcqRateHz = 0;
            _drainSecOpen = false;
            _secDoneDmsSum = 0; _secDoneDmsCount = 0; _secDoneDmsMax = 0;
            _secDoneElapsedMax = 0; _secDoneTickMax = 0;
            _secDoneReadMax = 0; _secDoneStatMax = 0;
            _secDoneCapSum = 0; _secDoneYieldCount = 0; _secDoneBoxSpent = 0;
            _secDoneSeconds = 0;
            PublishDrainStats();
            _pullSpanWidthSeconds = double.NaN;   // R282ai: no span yet — the first frame renders one
            _pullSpanOffsetSeconds = double.NaN;
            _pullSpanSincFactor = -1;
            _pullSpanRate = double.NaN;
            _pullSpanSlideSeconds = double.NaN;   // R282at-B7: no span yet
            _lastSpanRewriteTimestamp = 0;   // R282at-B7: the first pull of the run rewrites immediately
            _lastSlowSinkRewrite = 0;        // R282at-B47: the slow arm's clock resets with the run
            _censusWireGapBase = 0;   // R282at-B8: the wire burst WARN's base re-arms with the run
            _stalledLines = null;   // R282at-B11: the stall flags re-arm with the run (SyncChannelVisibility restores the lines at every run start)
            _lastPinnedRight = double.NaN;   // R282ai: the pin guard starts honest — the first pin always lands
            _lastPinnedWidth = double.NaN;
            _lastFrameRight = double.NaN;
            _lastPinTimestamp = 0;
            _sdivLogIndex = _sdivIndex;   // R282aj: the run adopts the rung (the first mid-run change logs)
            _maskPolicy.Reset();   // R186: a new run restarts the mask episode bookkeeping
            UpdateMaskRunStats();  // R194: the run statistics start over with the run
            BeginLiveView();   // a live run, including an SCPI start, owns the screen now
            _running = true;
            _cursorOffsetsValid = false;   // R47: re-adopt cursor offsets for the new run
            _cursorUserPlaced = false;     // R282: the new run's axis re-anchors — the old placement is stale by definition
            RunButton.Content = "Stop";
            ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();   // verified wire, not the checkbox request
            RefreshTransferPendingBadge();   // R119: this run adopted the queued XFER (or the queue never existed)
            _streamTimer.Start();
            // R282at part B (law 8): the START order's last step — the
            // inputs are frozen + published, BeginStream already ran: the
            // worker spawns NOW (the UI tick owns only the render half).
            PublishDrainInputs();
            SpawnDrainWorker();
            UpdateStatus();
            ReportWorkbenchBusy();
        }

        /// <summary>R259 (ENF's ruling: «وقتی دارم آپشن‌های تریگر رو
        /// دستکاری می‌کنم باید دوباره اوسیلوسکوپ رو ران کنم — این هم باید
        /// خودش اعمال بشه»): the ONE trigger-options reader, shared by
        /// StartTriggered (a fresh run) and the LIVE update path (a running
        /// triggered run re-reads the panel on every change — the capture
        /// loop already reads the _trig* fields per capture, so the next
        /// window fires on the new options with no restart). A complete
        /// candidate is validated before the fields are published; on any
        /// refusal the last accepted settings remain untouched.</summary>
        private bool TryReadTriggerOptions(out string error)
        {
            error = null;
            // Stage the entire candidate before publishing it. A refused
            // live edit must leave the last accepted trigger untouched.
            var next_trigChannel = _trigChannel;
            var next_trigType = _trigType;
            var next_trigLevel = _trigLevel;
            var next_trigEdge = _trigEdge;
            var next_trigCoupling = _trigCoupling;
            var next_trigBand = _trigBand;
            var next_trigStable = _trigStable;
            var next_pulseMin = _pulseMin;
            var next_pulseMax = _pulseMax;
            var next_pulseCondition = _pulseCondition;
            var next_trigLower = _trigLower;
            var next_trigUpper = _trigUpper;
            var next_windowEvent = _windowEvent;
            var next_runtDirection = _runtDirection;
            var next_glitchMax = _glitchMax;
            var next_glitchPolarity = _glitchPolarity;
            var next_timeoutSeconds = _timeoutSeconds;
            var next_nthEdgeCount = _nthEdgeCount;
            var next_rfMin = _rfMin;
            var next_rfMax = _rfMax;
            var next_shSetup = _shSetup;
            var next_shHold = _shHold;
            var next_shDataLevel = _shDataLevel;
            var next_shDataChannel = _shDataChannel;
            var next_cmbLevelA = _cmbLevelA;
            var next_cmbLevelB = _cmbLevelB;
            var next_cmbRisingA = _cmbRisingA;
            var next_cmbRisingB = _cmbRisingB;
            var next_cmbWindowSeconds = _cmbWindowSeconds;
            var next_cmbEvents = _cmbEvents;
            var next_holdoffSeconds = _holdoffSeconds;
            // the channel pick + the disabled-channel refusal (the live path
            // validates a mid-run channel change against the run's sources
            // exactly like a fresh start).
            int newChannel = Math.Max(0, Math.Min(
                ChannelCatalog.AnalogInputCount - 1, TrigChannelCombo.SelectedIndex));
            if (_sources != null && newChannel < _sources.Length && _sources[newChannel] == null)
            {
                error = "Trigger channel " + ChannelCatalog.AnalogInputName(newChannel)
                    + " is disabled — enable it or pick another channel.";
                return false;
            }
            next_trigChannel = newChannel;
            // R171: per-family parsing — only the boxes the selected family
            // actually uses are read (a stale number in a hidden panel no
            // longer blocks the run).
            next_trigType = Math.Max(0, TrigTypeCombo.SelectedIndex);
            bool levelType = next_trigType == 0 || next_trigType == 1 || next_trigType == 4
                || next_trigType == 5 || next_trigType == 6
                || next_trigType == 11;   // R282at-B24: the setup&hold CLOCK level rides the main box
            if (levelType)
            {
                next_trigLevel = Parse(TrigLevelBox.Text, 0, ref error, "trigger level");
            }
            int edgeIndex = TrigEdgeCombo.SelectedIndex;
            next_trigEdge = edgeIndex == 1 ? TriggerEdge.Falling : edgeIndex == 2 ? TriggerEdge.Both : TriggerEdge.Rising;
            // R180: the coupling (the Edge family only) + the reject knob
            int couplingIndex = Math.Max(0, TrigCouplingCombo.SelectedIndex);
            next_trigCoupling = couplingIndex == 1 ? TriggerCoupling.AC
                : couplingIndex == 2 ? TriggerCoupling.NoiseReject
                : couplingIndex == 3 ? TriggerCoupling.HfReject
                : TriggerCoupling.DC;
            UpdateCouplingUnit();
            if (next_trigType == 0 && next_trigCoupling == TriggerCoupling.NoiseReject)
            {
                next_trigBand = Parse(TrigRejectBox.Text, 0.05, ref error, "noise-reject band");
                if (error == null && next_trigBand <= 0)
                {
                    error = "noise-reject band must be > 0";
                }
            }
            if (next_trigType == 0 && next_trigCoupling == TriggerCoupling.HfReject)
            {
                next_trigStable = ParseInt(TrigRejectBox.Text, 2, 1, 1000000, ref error, "HF-reject width");
            }
            if (next_trigType == 1)
            {
                next_pulseMin = Parse(PulseMinBox.Text, 0.0001, ref error, "pulse width");
                next_pulseMax = Parse(PulseMaxBox.Text, 0.001, ref error, "pulse width max");
                switch (PulseCondCombo.SelectedIndex)
                {
                    case 1: next_pulseCondition = PulseCondition.GreaterThan; break;
                    case 2: next_pulseCondition = PulseCondition.InRange; break;
                    case 3: next_pulseCondition = PulseCondition.OutOfRange; break;
                    default: next_pulseCondition = PulseCondition.LessThan; break;
                }
            }
            if (next_trigType == 2 || next_trigType == 3 || next_trigType == 7 || next_trigType == 8)
            {
                next_trigLower = Parse(TrigLowerBox.Text, 0.1, ref error, "trigger lower level");
                next_trigUpper = Parse(TrigUpperBox.Text, 0.7, ref error, "trigger upper level");
            }
            if (next_trigType == 2)
            {
                next_windowEvent = WindowEventCombo.SelectedIndex == 1 ? WindowEvent.Exit : WindowEvent.Enter;
            }
            if (next_trigType == 3)
            {
                next_runtDirection = RuntDirCombo.SelectedIndex == 1 ? RuntDirection.Negative : RuntDirection.Positive;
            }
            if (next_trigType == 4)
            {
                next_glitchMax = Parse(GlitchMaxBox.Text, 0.0001, ref error, "glitch limit");
                next_glitchPolarity = GlitchPolarityCombo.SelectedIndex == 1 ? WaveformPolarity.Negative
                    : GlitchPolarityCombo.SelectedIndex == 2 ? WaveformPolarity.Either
                    : WaveformPolarity.Positive;
            }
            if (next_trigType == 5)
            {
                next_timeoutSeconds = Parse(TimeoutBox.Text, 0.001, ref error, "timeout");
            }
            if (next_trigType == 6)
            {
                next_nthEdgeCount = ParseInt(NthCountBox.Text, 2, 1, 1000000, ref error, "nth edge count");
            }
            if (next_trigType == 7 || next_trigType == 8)
            {
                next_rfMin = Parse(RfMinBox.Text, 0, ref error, "rise/fall lower bound");
                next_rfMax = Parse(RfMaxBox.Text, 0.0001, ref error, "rise/fall upper bound");
            }
            if (next_trigType == 11)
            {
                next_shSetup = Parse(ShSetupBox.Text, 0.000001, ref error, "setup time");
                next_shHold = Parse(ShHoldBox.Text, 0.000001, ref error, "hold time");
                next_shDataLevel = Parse(ShDataLevelBox.Text, 0.5, ref error, "data level");
                next_shDataChannel = ShDataChannelCombo.SelectedIndex;
                if (error == null && next_shSetup < 0) error = "setup time must be >= 0";
                if (error == null && next_shHold < 0) error = "hold time must be >= 0";
                if (error == null && (_sources == null || next_shDataChannel < 0
                    || next_shDataChannel >= _sources.Length || next_shDataChannel == next_trigChannel
                    || _sources[next_shDataChannel] == null))
                    error = "Setup & hold needs a distinct enabled data channel; select and enable it.";
            }
            if (next_trigType == 9 || next_trigType == 10)
            {
                next_cmbLevelA = Parse(CmbLevelABox.Text, 0.5, ref error, "A level");
                next_cmbLevelB = Parse(CmbLevelBBox.Text, 0.5, ref error, "B level");
                next_cmbRisingA = CmbEdgeACombo.SelectedIndex != 1;
                next_cmbRisingB = CmbEdgeBCombo.SelectedIndex != 1;
                if (next_trigType == 9)
                {
                    // Empty (or "inf") = no window: B may fire any time after A.
                    next_cmbWindowSeconds = double.PositiveInfinity;
                    string windowText = (CmbWindowBox.Text ?? "").Trim();
                    if (windowText.Length > 0 && !windowText.Equals("inf", StringComparison.OrdinalIgnoreCase)
                        && windowText != "∞")
                    {
                        next_cmbWindowSeconds = Parse(windowText, double.PositiveInfinity, ref error, "A-B window");
                    }
                }
                if (next_trigType == 10)
                {
                    next_cmbEvents = ParseInt(CmbEventsBox.Text, 2, 1, 1000000, ref error, "event count");
                }
            }
            if (next_trigType != 0 && next_trigType != 2)
            {
                next_holdoffSeconds = Parse(TrigHoldoffBox.Text, 0, ref error, "trigger holdoff");
            }
            if (error != null)
            {
                return false;
            }
            if (next_trigType == 1
                && (next_pulseMin < 0 || (PulseCondCombo.SelectedIndex >= 2 && next_pulseMax < next_pulseMin)))
            {
                error = "Pulse width: min must be >= 0 and max >= min.";
                return false;
            }
            if (next_trigType == 2 && next_trigLower > next_trigUpper)
            {
                error = "Trigger lower level must not exceed the upper level.";
                return false;
            }
            if ((next_trigType == 3 || next_trigType == 7 || next_trigType == 8) && next_trigLower >= next_trigUpper)
            {
                error = "Runt / rise / fall thresholds must satisfy lower < upper (the unified engine is strict).";
                return false;
            }
            if (next_trigType == 4 && next_glitchMax <= 0)
            {
                error = "Glitch limit must be > 0.";
                return false;
            }
            if (next_trigType == 5 && next_timeoutSeconds <= 0)
            {
                error = "Timeout must be > 0.";
                return false;
            }
            if ((next_trigType == 7 || next_trigType == 8) && (next_rfMin < 0 || next_rfMin > next_rfMax))
            {
                error = "Rise/fall bounds: 0 <= min <= max.";
                return false;
            }
            if (next_trigType == 9 && !double.IsPositiveInfinity(next_cmbWindowSeconds) && next_cmbWindowSeconds < 0)
            {
                error = "A-B window must be >= 0 (or empty for no window).";
                return false;
            }
            if (next_trigType != 0 && next_trigType != 2 && next_holdoffSeconds < 0)
            {
                error = "Trigger holdoff must be >= 0.";
                return false;
            }
            // The acquisition thread snapshots/builds under this same
            // gate; it never sees a half-published set. No I/O holds it.
            lock (_triggerOptionsGate)
            {
                _trigChannel = next_trigChannel;
                _trigType = next_trigType;
                _trigLevel = next_trigLevel;
                _trigEdge = next_trigEdge;
                _trigCoupling = next_trigCoupling;
                _trigBand = next_trigBand;
                _trigStable = next_trigStable;
                _pulseMin = next_pulseMin;
                _pulseMax = next_pulseMax;
                _pulseCondition = next_pulseCondition;
                _trigLower = next_trigLower;
                _trigUpper = next_trigUpper;
                _windowEvent = next_windowEvent;
                _runtDirection = next_runtDirection;
                _glitchMax = next_glitchMax;
                _glitchPolarity = next_glitchPolarity;
                _timeoutSeconds = next_timeoutSeconds;
                _nthEdgeCount = next_nthEdgeCount;
                _rfMin = next_rfMin;
                _rfMax = next_rfMax;
                _shSetup = next_shSetup;
                _shHold = next_shHold;
                _shDataLevel = next_shDataLevel;
                _shDataChannel = next_shDataChannel;
                _cmbLevelA = next_cmbLevelA;
                _cmbLevelB = next_cmbLevelB;
                _cmbRisingA = next_cmbRisingA;
                _cmbRisingB = next_cmbRisingB;
                _cmbWindowSeconds = next_cmbWindowSeconds;
                _cmbEvents = next_cmbEvents;
                _holdoffSeconds = next_holdoffSeconds;
            }
            return true;
        }

        private void StartTriggered(bool single)
        {
            // R100: the R282l head bump is GONE (see StartRolling) — a
            // failed direct start must not murder a queued restart.
            System.Threading.Interlocked.Increment(ref _drainGeneration);   // R282at part B (law 8): the triggered path NEVER inherits the drain — the retire-first seam (belt: every start path funnels through Stop, this closes the mode-switch row forever)
            if (DeferStartIfTeardownBusy(single, false)) return;   // R62 (S5-09): zero UI wait — the start rides the teardown's completion
            string error;
            if (!TryBuildSources(out error, true))
            {
                ConfigHint.Text = error;
                Log.Warn("Run refused (triggered): " + error);   // R282am: the refusal audit line
                // R100: a BUSY refusal keeps its own promise (see
                // StartRolling); the FAULTED and CONFIG refusals never do.
                if (_startBusyRefusal && DeferStartIfTeardownBusy(single, false)) return;   // R100: the busy refusal re-queues — the promise keeps itself
                return;
            }
            SyncChannelVisibility();   // R255-a: the lines mirror the checkboxes that built this run
            if (_mathFormula != null) MathTickEnsure();   // R255-a: the static math path (DrawMath) needs no tick buffers, but a later switch to rolling must not stall

            _autoMode = ModeCombo.SelectedIndex == 2 && !single;   // R236: AUTO = trigger priority, free-run fallback

            // R275 (the mode-transition fresh slate — his «تعقیر حالت از هم
            // به هم» sweep): StartRolling always reset the measurement
            // meters, StartTriggered NEVER did — a rolling run's edge
            // rings, Schmitt state and the adopted _absIndex (millions of
            // samples in) leaked into the triggered run: the first
            // captures' cross-window spans were stamped against a phantom
            // clock and the stale crossings mixed into the fallback median.
            // A new run is a new experiment (the same law _avgers and
            // _chanCfg already live under): the meters start clean, and
            // the record keeps the since-reset law (window 0 — ResetRecord
            // per capture, R256, bit-identical).
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }

            PrepareDisplayForRun();   // stage 4.5: fresh X-Y buffers / phosphor map

            // R259: the shared reader (see TryReadTriggerOptions) — the
            // start path and the LIVE update path parse IDENTICALLY (the
            // channel pick lives inside it: a live channel change is
            // validated against the run's sources the same way).
            if (!TryReadTriggerOptions(out error))
            {
                ConfigHint.Text = error;
                // TryBuildSources may already have started the borrowed
                // stream. A rejected trigger configuration must release it.
                StopRunDevice();
                return;
            }


            // R282: the session's OWN grid — an ENF run carries the
            // board's effective rate (TryBuildSources set it; the transfer
            // family changed it); only a device-less run keeps the dial's.
            if (_runDevice == null)
            {
                _activeSampleRate = SelectedSampleRate();
            }
            _sdivIndex = (int)Math.Round(SdivSlider.Value);   // R255-b: the capture task's live copy, seeded before the task starts
            long window = WindowSamples(_activeSampleRate);
            // R282an (the run-start crash fence, the triggered twin):
            // the same second-zero law as the rolling line — the
            // acquisition identity lands before one sample flows, so a
            // native death in the capture task never erases what was
            // running. The window is the capture's own (samples), the
            // token carries the board's adc law, the budget names the
            // collector's feeding tier.
            int r282anTCh = 0;
            for (int r282anTC = 0; r282anTC < _sources.Length; r282anTC++)
            {
                if (_sources[r282anTC] != null) r282anTCh++;
            }
            Log.Info("Run start (triggered): "
                + r282anTCh.ToString(CultureInfo.InvariantCulture) + " ch"
                + " · dial " + FormatRate(SelectedSampleRate())
                + " · grid " + FormatRate(_activeSampleRate)
                + _runAcqCensusToken
                + " · win " + window.ToString(CultureInfo.InvariantCulture) + "S"
                + (_decimFactor > 1
                    ? " · decim " + _decimFactor.ToString(CultureInfo.InvariantCulture)
                    : ""));
            _postSamples = (int)(window / 2);
            _preSamples = (int)(window - _postSamples);

            // R106 (E1.5): segmented (sequence) acquisition settings.
            _segmented = SegmentedCheck.IsChecked == true;
            error = null;
            _segmentCount = ParseInt(SegmentCountBox.Text, 8, 1, 10000, ref error, "segment count");
            if (error != null)
            {
                ConfigHint.Text = error;
                StopRunDevice();   // the borrowed stream was already started by TryBuildSources
                return;
            }

            _singleRollingPending = false;   // R269: a triggered start is not the rolling single
            _triggerMode = true;
            _singleShot = single;
            _stopTriggered = false;
            _captureCount = 0;
            _decimFactor = 1;   // R270: the triggered grid is always the raw one (the gate enforced it)
            _acqRateHz = 0;   // R282as: triggered windows ride the RAW grid — no drain reshaping this run
            // R268 (his cross-mode verdict: «بار اول رولینگ عالی بود … مود رو
            // دادم روی تریگر، تریگر خیلی سنگین شد … بستم و باز کردم توی
            // مود تریگر عالی شد»): THE FRESH-SLATE LAW. A rolling run leaves
            // every line carrying a FULL FIFO render series and every
            // mirror ring full (EndStream only flips the flag) — a
            // triggered run then re-renders megapoints of stale rolling
            // scrollback EVERY frame for the whole run: exactly his
            // «تریگر خیلی سنگین». A fresh app in trigger mode has empty
            // lines — fast. Every triggered run now starts with the same
            // clean slate (the first capture redraws within one window).
            ScopeChart.ClearAll();
            // R257: the run is LIVE on the tap hub (the triggered side
            // feeds the captured windows; the header names the regime).
            ScopeTapHub.RunStarted(_sources.Length, _activeSampleRate, "triggered", AdcResolutionBits(),
                BuildTapProvenance(_activeSampleRate, AcquireMode.Sample, 1), out _tapProducer);   // triggered windows: no acquire-mode transform
            // R152: BoardSession publishes the tap hub's live-board
            // handle (the app session) — the parity panel follows the
            // not this regime.
            _censusCaptureBase = 0;   // R255-a: the trigger census re-baselines with the run
            _censusDropBase = -1;
            _censusDgramBase = -1;   // R282: the rx= meter re-baselines with the run
            _censusByteBase = -1;     // R255-a: the drop meter re-baselines too (the census now runs in trigger mode)
            // R256: the census instruments start with the run — before, the
            // GC bases lived in StartRolling only, so a trigger run read the
            // PREVIOUS run's collections (and the very first run, zeros from
            // process start).
            _fps.Reset();
            _runStartTickMs = Environment.TickCount;
            _gc0Base = GC.CollectionCount(0);
            _gc1Base = GC.CollectionCount(1);
            _gc2Base = GC.CollectionCount(2);
            _gcBaseTickMs = Environment.TickCount;
            _gc0Rate = 0;
            _gc1Rate = 0;
            _gc2Rate = 0;
            for (int ch = 0; ch < _chanPulledTotal.Length; ch++)
            {
                _chanPulledTotal[ch] = 0;
                _chanPulledBase[ch] = 0;
            }
            _lastTriggerStatus = "armed";
            _streamTimer.Stop();
            _maskPolicy.Reset();   // R186: a new run restarts the mask episode bookkeeping
            UpdateMaskRunStats();  // R194: the run statistics start over with the run

            BeginLiveView();   // triggered and Single starts retire the file-view owner too
            _running = true;
            RunButton.Content = "Stop";
            ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();   // verified wire, not the checkbox request
            RefreshTransferPendingBadge();   // R119: this run adopted the queued XFER (or the queue never existed)
            int generation = ++_triggerGeneration;
            ScopeTapProducer triggerProducer = _tapProducer;
            _triggerTask = Task.Run(delegate { TriggerLoop(generation, triggerProducer); });
            _lastWindowAt = Environment.TickCount;   // R236: AUTO's watchdog starts armed
            if (_autoMode)
            {
                EnsureAutoTimer();
                _autoTimer.Start();
            }
            UpdateStatus();
            ReportWorkbenchBusy();
            // R282m (his «هنوز مشکل دکمه سینگل ... اتفاقی نمیافته» — the LOUD
            // SINGLE LAW): a one-shot that sits silent reads as broken. The
            // armed state SAYS itself the moment the run is live (family,
            // channel, level, edge), and a 5 s watchdog says so AGAIN with
            // the same numbers if no capture has landed — the next bench
            // report then names the failing stage by itself.
            if (single)
            {
                ConfigHint.Text = "Single \u2014 ARMED: " + TriggerTypeName()
                    + " on CH" + (_trigChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " @ " + RawTrigLevel().ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                    + " raw (" + _trigLevel.ToString("+0.###;-0.###", CultureInfo.InvariantCulture) + " V displayed), "
                    + (_trigEdge == TriggerEdge.Falling ? "falling" : "rising")
                    + " \u2014 waiting for the trigger\u2026";
                EnsureSingleArmTimer();
                _singleArmTimer.Stop();
                _singleArmTimer.Start();
            }
        }

        /// <summary>R282m: the single's armed watchdog — 5 s without a
        /// capture speaks the armed state again (with the numbers), so
        /// "waiting for a trigger" can never read as "the button is
        /// dead". One-shot semantics: any capture or stop silences it.</summary>
        private void EnsureSingleArmTimer()
        {
            if (_singleArmTimer != null) return;
            _singleArmTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(5)
            };
            _singleArmTimer.Tick += delegate
            {
                if (_singleArmTimer != null) _singleArmTimer.Stop();
                if (!_running || !_singleShot || _captureCount > 0) return;
                ConfigHint.Text = "Single \u2014 still ARMED after 5 s: the trigger has not fired ("
                    + TriggerTypeName() + " on CH" + (_trigChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " @ " + RawTrigLevel().ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                    + " raw, " + (_trigEdge == TriggerEdge.Falling ? "falling" : "rising")
                    + "). Check the level / edge / channel \u2014 or press Stop. "
                    + "(The live trigger counts crossings stream-globally; if Run fires but Single never does, send one word: which.)";
                UpdateStatus();
            };
        }

        private long WindowSamples(double sampleRateHz)
        {
            // R69: the s/div slider (ladder index -> seconds) — UI-thread callers.
            return WindowSamplesAt(TimebaseSeconds, sampleRateHz);
        }

        /// <summary>R255-b: the window from an EXPLICIT s/div. The trigger
        /// loop runs on the capture task and cannot touch the slider — it
        /// reads the cached knob, so Time/Div is live PER CAPTURE in trigger
        /// mode: the next window after a drag is the new one, no
        /// stop/re-arm restart, no wire churn.</summary>
        private static long WindowSamplesAt(double sdiv, double sampleRateHz)
        {
            long window = (long)Math.Round(10.0 * sdiv * sampleRateHz);
            if (window < MinWindowSamples) window = MinWindowSamples;
            if (window > MaxWindowSamples) window = MaxWindowSamples;
            return window;
        }

        /// <summary>R255-b (ENF's ruling: "Time Division in trigger mode is
        /// not complete"): the capture window follows the knob LIVE —
        /// recomputed from the cached s/div before EVERY capture. The old
        /// _preSamples/_postSamples were frozen at Run, and the knob only
        /// took effect through a 400 ms debounced stop/re-arm restart (a
        /// full device stop + open on the UI thread per drag-settle).
        /// Called on the capture task; the UI status reads the fields — int
        /// writes are atomic, a torn pre/post pair is a cosmetic flicker at
        /// worst.</summary>
        private void RefreshTriggerWindow()
        {
            long window = WindowSamplesAt(SdivSecondsAtIndex(_sdivIndex), _activeSampleRate);
            int post = (int)(window / 2);
            _postSamples = post;
            _preSamples = (int)(window - post);
        }

        private void TriggerLoop(int generation, ScopeTapProducer producer)
        {
            bool faulted = false;
            try
            {
                if (_segmented)
                {
                    // R106 (E1.5): sequence mode — one SegmentedCollector run.
                    faulted = RunSegmentedCapture(generation, producer);
                }
                else
                {
                    faulted = CollectTriggeredWindows(generation, producer);
                }
            }
            catch (Exception ex)
            {
                faulted = true;
                string message = ex.Message;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation == _triggerGeneration) ConfigHint.Text = "Triggered acquisition failed: " + message;
                }));
            }
            finally
            {
                // Even a segmented trigger fault releases this run's device.
                TriggerLoopTail(generation, faulted);
            }
        }

        /// <summary>Normal triggered mode: one window per crossing, each
        /// pushed to the history ring and displayed live.</summary>
        /// <summary>R269 (his divider + trigger): the level box speaks
        /// DISPLAYED volts; the comparators sit on the RAW pin stream.
        /// This maps the box onto the comparator's scale through the
        /// channel's external front end (v = raw × probe × scale + offset,
        /// inverted). With no front end configured it is the identity.</summary>
        /// <summary>R282a (the external audit's F-03 — the volt law, one
        /// resolver): EVERY volt level the trigger family reads from the
        /// boxes rides the SAME front-end inverse. The Window/Runt/Rise-Fall
        /// bounds and the sequence A/B edge levels used to reach the
        /// comparators RAW (the video slice too, before its R282l removal) while their boxes speak DISPLAYED
        /// volts — with a 10X probe (or the R267 external divider) a Window
        /// level sat 2000x off the pin's scale and could never fire, and an
        /// offset could flip its sign. The comparators watch the raw wire
        /// (the R260 law); the boxes speak the tip's volts (ScopeChannel's
        /// own contract) — this is the one bridge.</summary>
        private double RawLevel(double displayedVolts)
        {
            int ch = Math.Max(0, Math.Min(_chanCfg.Length - 1, _trigChannel));
            return _chanCfg[ch].RawFromVolts(displayedVolts);
        }

        private double RawTrigLevel()
        {
            return RawLevel(_trigLevel);   // R282a: one law, every level rides it
        }

        private double OrientedLevel(double displayedVolts)
        {
            int ch = Math.Max(0, Math.Min(_chanCfg.Length - 1, _trigChannel));
            return _chanCfg[ch].TriggerLevelFromVolts(displayedVolts);
        }

        private IStreamTrigger OrientTrigger(IStreamTrigger trigger)
        {
            int ch = Math.Max(0, Math.Min(_chanCfg.Length - 1, _trigChannel));
            bool dataInvert = trigger is IPairedStreamTrigger && _setupHoldDataChannel >= 0
                && _setupHoldDataChannel < _chanCfg.Length && _chanCfg[_setupHoldDataChannel].Invert;
            return ScopeTriggerInput.Orient(trigger, _chanCfg[ch].Invert, dataInvert);
        }

        private IStreamTrigger BuildEdgeStream(double sampleRateHz, double level, TriggerEdge edge)
        {
            if (_trigCoupling == TriggerCoupling.DC) return new EdgeStreamTrigger(level, edge);
            int ch = Math.Max(0, Math.Min(_chanCfg.Length - 1, _trigChannel));
            double band = _chanCfg[ch].RawDeltaFromVolts(_trigBand);
            return new EdgeStreamTrigger(level, edge, _trigCoupling, band, _trigStable, sampleRateHz);
        }

        private bool CollectTriggeredWindows(int generation, ScopeTapProducer producer)
        {
            bool faulted = false;
            // R24/V2 S5-03: the generation rides the loop head — a task
            // that missed the stop flag's 250 ms window still exits at its
            // NEXT iteration once a newer arm owns the run (the old
            // while(!_stopTriggered) let a stalled task run forever and
            // steal samples from every later run).
            while (!_stopTriggered && generation == _triggerGeneration)
            {
                RefreshTriggerWindow();   // R255-b: the window follows the s/div knob live (per capture)
                TriggeredCaptureResult result = null;
                int triggerChannel = -1, triggerType = 0;
                try
                {
                    double rawLevel;
                    TriggerEdge edge;
                    IStreamTrigger advanced = null;
                    int pairedChannel = -1;
                    // Snapshot and build together with the UI's publication.
                    // The lock is released BEFORE waiting for any samples.
                    lock (_triggerOptionsGate)
                    {
                        triggerChannel = _trigChannel;
                        triggerType = _trigType;
                        edge = _trigEdge;
                        rawLevel = RawTrigLevel();
                        if (triggerType == 0 && (_trigCoupling != TriggerCoupling.DC || _chanCfg[triggerChannel].Invert))
                        {
                            advanced = OrientTrigger(BuildEdgeStream(_sources[triggerChannel].SampleRateHz,
                                OrientedLevel(_trigLevel), edge));
                        }
                        else if (triggerType != 0)
                        {
                            advanced = OrientTrigger(BuildAdvancedTrigger(_sources[triggerChannel].SampleRateHz,
                                OrientedLevel(_trigLevel)));
                            if (advanced is IPairedStreamTrigger) pairedChannel = _setupHoldDataChannel;
                        }
                    }
                    if (triggerType == 0 && advanced == null)
                    {
                        result = TriggeredAcquisition.CaptureMulti(
                            _sources, triggerChannel, rawLevel, edge,
                            _preSamples, _postSamples, 4096,
                            delegate { return _stopTriggered || generation != _triggerGeneration; });
                    }
                    else
                    {
                        result = TriggeredAcquisition.CaptureMultiAdvanced(
                            _sources, triggerChannel, advanced,
                            _preSamples, _postSamples, 4096,
                            delegate { return _stopTriggered || generation != _triggerGeneration; },
                            pairedChannel);
                    }
                }
                catch (Exception ex)
                {
                    faulted = true;
                    string message = ex.Message;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation == _triggerGeneration) ConfigHint.Text = "Triggered acquisition failed: " + message;
                    }));
                    break;
                }
                if (_stopTriggered || generation != _triggerGeneration) break;

                TriggeredCaptureResult captured = result;
                // R282m (the loop armor): an exception BELOW this line used
                // to kill the capture task WITHOUT the tail \u2014 _running stayed
                // true, the button said "Stop", nothing ever displayed again
                // (exactly his «هیچ اتفاقی نمیافته» shape). The post-capture
                // section is armored: an honest hint + break, the tail still
                // runs, the run still ends clean.
                try
                {
                long capturedSubscriptionEpoch;
                ChannelFrontEndState[] capturedFrontEnds = ApplyChannelFrontEnd(result, out capturedSubscriptionEpoch);   // processing-time observations
                PushCaptureHistory(result, triggerChannel, triggerType);   // R106: every triggered window lands in history
                // R255-b (the display-coalescing law — the freeze storm's
                // drowning half): the loop USED to BeginInvoke a full
                // DisplayTriggered (SetLineData + measurements + history
                // list) for EVERY capture; the moment anything stalled the
                // UI thread once, the queued frames — each a frame's worth
                // of work — piled up faster than they drained, and the
                // backlog only cleared when the run stopped: ENF's freeze
                // log caught exactly that (multi-second "unresponsive"
                // stretches ending with a run's finals line). A scope shows
                // the LATEST window: the gate below keeps ONE display
                // callback queued at most, and every callback shows
                // whichever capture arrived LAST — the backlog is one
                // frame, ever.
                // Publish the capture, generation and producer as ONE
                // immutable reference. A stale writer cannot replace an
                // already-published successor while retrying its CAS.
                if (!TryPublishTriggeredDisplay(new TriggerDisplay(captured, generation, producer, capturedFrontEnds, capturedSubscriptionEpoch))) break;
                if (System.Threading.Interlocked.CompareExchange(ref _displayQueued, 1, 0) == 0)
                {
                    Dispatcher.BeginInvoke(new Action(DisplayLatestTriggered));
                }

                }
                catch (Exception ex)
                {
                    faulted = true;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation == _triggerGeneration)
                        {
                            ConfigHint.Text = "Triggered run ended by a display-path fault: " + ex.Message
                                + " \u2014 press Run again; if this repeats, send the message text.";
                        }
                    }));
                    break;
                }
                if (_singleShot)
                {
                    break;
                }
                System.Threading.Thread.Sleep(40); // re-arm pacing
            }
            return faulted;
        }

        // Keep the capture, its arm generation and its producer in the same
        // reference. On CAS failure the generation is checked again, so an
        // old task cannot overwrite a newer already-published single capture.
        private bool TryPublishTriggeredDisplay(TriggerDisplay candidate)
        {
            TriggerDisplay observed;
            do
            {
                observed = Volatile.Read(ref _latestCapture);
                if (candidate == null || candidate.Generation != _triggerGeneration) return false;
            } while (Interlocked.CompareExchange(ref _latestCapture, candidate, observed) != observed);
            return true;
        }

        // R282k single-eater law: release the gate before reading. A newer
        // single whose queue attempt met the old gate is read by that old
        // callback; if a newer capture arrives afterward, it queues another.
        private void DisplayLatestTriggered()
        {
            Interlocked.Exchange(ref _displayQueued, 0);
            TriggerDisplay latest = Volatile.Read(ref _latestCapture);
            if (latest != null && latest.Generation != _triggerGeneration)
                latest = Volatile.Read(ref _latestCapture);
            if (latest != null && latest.Generation == _triggerGeneration)
            {
                DisplayTriggered(latest.Capture, true, latest.Producer, latest.FrontEnds, latest.SubscriptionEpoch);
                RefreshHistoryList();
            }
        }

        /// <summary>The shared post-run tail (Run button, status, busy report).</summary>
        private void TriggerLoopTail(int generation, bool faulted)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != _triggerGeneration) return; // a newer run owns the UI
                _running = false;
                StopRunDevice();   // R115: the border closes with the run
                RunButton.Content = "Run";
                RefreshTransferPendingBadge();   // R119: the run ended — the queue (if any) is over
                // R268 (his Single verdict: «سینگل رو که می‌زنم روی چارت
                // اصلی دیتا دیگه نمایش داده نمی‌شه … مجبورم تیک اوورویو
                // بذارم و بعد سینگل بزنم و بعد دوباره روی اوورویو بزنم»):
                // the single's capture is re-asserted on screen AFTER the
                // run settles — the range write both puts the window in
                // view and forces the render pass (his overview dance was
                // a manual nudge of exactly this). Continuous runs keep
                // their last view (the inspect-zoom law: _viewLocked).
                if (_singleShot && !_viewLocked)
                {
                    ScopeChart.SetXRange(_lastWindowT0, _lastWindowT0 + _lastWindowSpanSeconds);
                }
                // R282k: the single SAYS what it holds — a one-shot that
                // ends in silence reads as "the data went away" (his
                // verdict); the held window's capture number and the next
                // moves are one line away.
                if (_singleShot && !faulted && _captureCount > 0)
                {
                    ConfigHint.Text = "Single \u2014 capture #" + _captureCount.ToString(CultureInfo.InvariantCulture)
                        + " held on screen (" + KnobFormat.Engineering(_lastWindowSpanSeconds, "s")
                        + " window). Single again for the next one; Run for continuous.";
                }
                UpdateStatus();
                ReportWorkbenchBusy();
            }));
        }

        private void DisplayTriggered(TriggeredCaptureResult result, bool requireRunning, ScopeTapProducer producer,
            ChannelFrontEndState[] capturedFrontEnds, long capturedSubscriptionEpoch)
        {
            _lastWindowAt = Environment.TickCount;   // R236: AUTO's watchdog — a real window arrived
            if (_singleArmTimer != null) _singleArmTimer.Stop();   // R282m: the armed watchdog silences on the first capture
            // requireRunning=false is the R106 history-load path: the same
            // pipeline (transform, ranges, cursors, math, stats) over a
            // stored window while the scope is idle.
            if ((requireRunning && !_running) || result == null || result.Windows == null)
            {
                return;
            }

            bool publishTriggeredTap = requireRunning && producer != null && ScopeTapHub.HasSubscribers;
            // One small identity shared by the channels of this display; do
            // not keep the whole capture alive in the tap solely as a key.
            object tapWindowId = publishTriggeredTap ? new object() : null;
            if (requireRunning)
            {
                _captureCount++;
                // A prior AUTO sweep may have used HighRes or another
                // acquire mode. A real trigger window is unreshaped.
                if (publishTriggeredTap)
                    ScopeTapHub.TrySetProvenance(producer,
                        BuildTapProvenance(_activeSampleRate, AcquireMode.Sample, 1));
            }
            ApplyGraticule();
            int display = DisplayMode;
            if (display == 1) ScopeChart.SetAxisAutoRange(true, true);

            int maxWindowLength = 1;
            var persistWindows = new List<double[]>();
            double[] xyX = null, xyY = null;
            int xch = SelectedXyXChannel(), ych = SelectedXyYChannel();
            for (int ch = 0; ch < result.Windows.Length && ch < _sources.Length; ch++)
            {
                double[] window = result.Windows[ch];
                if (window == null || window.Length == 0 || _sources[ch] == null)
                {
                    continue;
                }
                if (window.Length > maxWindowLength) maxWindowLength = window.Length;

                // stage 4.6: the COUPLED window (ApplyChannelFrontEnd already
                // ran IN PLACE, R260) — display volts, the same domain every
                // BuildFileTrigger consumer and the search judge. (The old
                // "raw window" comment was stale since R260 and misled the
                // external audit's F-04 into a false positive.)
                InvalidateSearchForNewWindow();
                _deepWindow[ch] = window;
                _deepWindowFullRate = true;   // R173: the triggered window is full-rate
                _frozenRecord[ch] = window;   // R278: the whole record outlives the drawn slice
                _frozenPre[ch] = result.Triggered
                    ? Math.Max(0, Math.Min(result.TriggerIndexInWindow, window.Length - 1))
                    : 0;

                // R257 (the live tap, triggered side; GPT-F14 rewrote the
                // stale RAW claim): the captured windows feed the hub
                // THROUGH the channel front end — ApplyChannelFrontEnd
                // processed every window IN PLACE at capture time since
                // R260 (BUG-020 CLOSED, before the history, the display,
                // the measurements and this feed), so the tapped volts are
                // the coupled tip volts, exactly like the rolling drain.
                // The observation travels with the captured window, not
                // with a fresh read of the mutable UI configuration. Null
                // means an overlapping edit or a late subscriber, and MSO
                // refuses the unverified window.
                // One window per capture: the analyzer's live view steps
                // with the run.
                // History is a local display, not a new live acquisition.
                // It must not append to the retained tap after Stop.
                if (publishTriggeredTap && ScopeTapHub.HasSubscribers)
                {
                    ChannelFrontEndState frontEnd = capturedFrontEnds != null && ch < capturedFrontEnds.Length
                        ? capturedFrontEnds[ch] : null;
                    ScopeTapHub.TryFeedObservedTriggeredWindow(requireRunning, producer, tapWindowId, ch, window, frontEnd, capturedSubscriptionEpoch);
                }

                // R255-a (the channel continuity law): a channel toggled off
                // mid-run is not DRAWN here either — it is still measured
                // (the window is real; the census and the stats panel keep
                // its numbers).
                bool showCh = _chanVisible == null || _chanVisible[ch];
                double[] view = showCh ? Transform(ch, window) : null;
                if (showCh && display == 0)
                {
                    int pre = result.Triggered ? result.TriggerIndexInWindow : 0;
                    // R267: the channel's X position rides the window's t0
                    // (the second selector of the position pair).
                    double t0 = -pre / _activeSampleRate + XPosSeconds(ch);
                    ScopeChart.SetLineData(ch, view, _activeSampleRate, t0,
                        _profile.ScopeMaxPointsPerRender);
                }
                else if (showCh && display == 1)
                {
                    if (ch == xch) xyX = view;
                    if (ch == ych) xyY = view;
                }
                else if (showCh && display == 2)
                {
                    persistWindows.Add(view);
                }

                // R256 (BUG-018): the RECORD stats reset per capture (Vpp/
                // mean/RMS describe THIS window — bench semantics), but the
                // EDGE measurement (the crossing rings, the Schmitt
                // reference, the absolute sample clock) is the RUN's — a
                // 20 ms window at 50 Hz holds ONE cycle, so the old full
                // Reset starved FrequencyHz/Duty to 0 capture after
                // capture ("trigger freq/duty flickers between 0 and a
                // real number" — ENF's log). The scope's frequency counter
                // counts edges continuously; now so do we.
                _measurements[ch].ResetRecord();
                // R260 (the frequency-clock law): the window feeds at its
                // TRUE stream position — the crossings carry real absolute
                // indices, so cross-window spans include the re-arm gap
                // (the contiguous clock read the 50 Hz as 54: every
                // straddling span lost the capture turnaround). Not
                // triggered (the honest tail) has no position — the old
                // contiguous feed.
                if (result.Triggered && result.TriggerAbsoluteIndex >= 0)
                {
                    long windowStartAbs = result.TriggerAbsoluteIndex - result.TriggerIndexInWindow;
                    _measurements[ch].AddWindow(window, Math.Max(0, windowStartAbs));
                }
                else
                {
                    _measurements[ch].Add(window);
                }
            }

            int preForRange = result.Triggered ? result.TriggerIndexInWindow : 0;
            double rangeStart = -preForRange / _activeSampleRate;
            _lastWindowT0 = rangeStart;   // stage 4.9: export/DeepMeasure window origin
            _lastWindowSpanSeconds = maxWindowLength / Math.Max(1e-9, _activeSampleRate);   // R268: the single's on-screen guarantee
            if (display == 0)
            {
                // R66: while the user inspects the captured buffer the live
                // window writes are suspended (the badge shows ZOOMED).
                if (!_viewLocked)
                {
                    ScopeChart.SetXRange(rangeStart, rangeStart + maxWindowLength / _activeSampleRate);
                }
            }
            else if (display == 1 && xyX != null && xyY != null)
            {
                // R282at-B50 boundary note: this FROZEN single-shot capture
                // pairs by count (both channels hold the same trigger
                // window, contiguous by the single-capture law). The LIVE
                // X-Y path reads the stream mirrors index-true instead —
                // see RenderXy / TrySnapshotXyPair.
                int n = Math.Min(xyX.Length, xyY.Length);
                double[] px, py;
                XyFrame.Build(TrimTo(xyX, n), TrimTo(xyY, n),
                    _profile.ScopeMaxPointsPerRender, out px, out py);
                ScopeChart.SetParametricData(0, px, py);
            }
            else if (display == 2 && persistWindows.Count > 0)
            {
                PersistenceMap map = EnsurePersistence();
                map.Decay(DecayFactorFromCombo());   // one decay per acquisition
                for (int i = 0; i < persistWindows.Count; i++)
                {
                    map.AddWindow(persistWindows[i]);
                }
                RenderPersistenceHeatmap(rangeStart, maxWindowLength / _activeSampleRate);
            }

            _lastTriggerStatus = result.Triggered
                ? "TRIGGERED (T at " + result.TriggerIndexInWindow + " of "
                  + maxWindowLength + ", examined " + result.Examined + " samples)"
                : "NO TRIGGER — tail shown (source exhausted or stopped)";
            UpdateStatus();
            UpdateCursorReadout();   // stage 4.4: fresh window under the cursors
            if (display == 0) DrawReference();   // stage 4.9: overlay on the triggered grid
            if (display == 0) DrawMath();        // R104: the math channel rides the same grid
            if (display == 0) DrawMask();        // R123 (E3.1 UI): the pass/fail mask rides the same grid
            if (_zoomOn) DrawZoom();   // R261: the zoom panel follows triggered captures too (was rolling-only)
        }

        /// <summary>R278 (his Single verdict: the s/div knob must move a
        /// FROZEN record — «مجبورم تیک اوورویو بذارم و بعد سینگل بزنم و
        /// بعد دوباره روی اوورویو بزنم» was the Overview dance doing this
        /// by hand). TRIGGERED record: the captured samples are re-drawn
        /// at the new window law, the TRIGGER kept at its fractional
        /// position (a bench scope keeps the trigger where the pre/post
        /// knob put it); a window wider than the record draws the whole
        /// record on an honest partial axis; a narrower window slices
        /// around the trigger. ROLLING freeze: the deep ring is the
        /// record — the newest window re-renders at the new s/div,
        /// newest sample at the right edge, always (no drift: the anchor
        /// is the record's own newest sample, never the previous
        /// render). The measurement PANEL is deliberately NOT re-fed:
        /// the record stats describe the CAPTURE (bench semantics — a
        /// display zoom does not re-measure); the cursor readout follows
        /// the drawn grid for free.</summary>
        private void RedrawFrozenRecord()
        {
            if (_running || DisplayMode != 0 || _activeSampleRate <= 0) return;
            long window = WindowSamples(_activeSampleRate);
            if (window < 2) return;

            if (_triggerMode)
            {
                // the triggered single's record: slice around the trigger
                double t0 = 0.0;
                long drawn = 0;
                bool any = false;
                for (int ch = 0; ch < _frozenRecord.Length; ch++)
                {
                    double[] record = _frozenRecord[ch];
                    if (record == null || record.Length < 2) continue;
                    int pre = _frozenPre[ch];
                    int start, preOut;
                    if (window >= record.Length)
                    {
                        // the whole record; its own pre stands
                        start = 0;
                        preOut = pre;
                    }
                    else
                    {
                        // keep the trigger at the same FRACTION of the window
                        double frac = (double)pre / (record.Length - 1);
                        preOut = (int)Math.Round(frac * (window - 1));
                        start = pre - preOut;
                        if (start < 0)
                        {
                            preOut += start;   // the trigger sits left of center: clamp
                            start = 0;
                        }
                        if (start + window > record.Length)
                        {
                            int shift = (int)(start + window - record.Length);
                            start -= shift;
                            preOut += shift;
                        }
                        if (preOut < 0) preOut = 0;
                    }
                    int len = (int)Math.Min(window, record.Length - start);
                    if (len < 2) continue;
                    // a fresh array per channel per redraw: a knob turn is
                    // user-paced (no per-tick allocation law to honour) and
                    // every channel's deep window must own its samples
                    var slice = new double[len];
                    Array.Copy(record, start, slice, 0, len);
                    bool showCh = _chanVisible == null || _chanVisible[ch];
                    if (showCh)
                    {
                        ScopeChart.SetLineData(ch, Transform(ch, slice),
                            _activeSampleRate,
                            -preOut / _activeSampleRate + XPosSeconds(ch),
                            _profile.ScopeMaxPointsPerRender);
                    }
                    InvalidateSearchForNewWindow();
                    _deepWindow[ch] = slice;   // the consumers ride the DRAWN window
                    _deepWindowFullRate = true;
                    if (!any)
                    {
                        t0 = -preOut / _activeSampleRate;
                        drawn = len;
                        any = true;
                    }
                }
                if (!any) return;
                // the 10-division axis: a record shorter than the window
                // draws on a partial axis (the right side honestly empty)
                ScopeChart.SetXRange(t0, t0 + window / _activeSampleRate);
                _lastWindowT0 = t0;   // stage 4.9: export/DeepMeasure origin follows
                _lastWindowSpanSeconds = drawn / Math.Max(1e-9, _activeSampleRate);
                DrawReference();
                DrawMath();
                UpdateCursorReadout();
                ConfigHint.Text = "Frozen record redrawn at "
                    + KnobFormat.Engineering(TimebaseSeconds, "s") + "/div — "
                    + drawn.ToString("N0", CultureInfo.InvariantCulture) + " of "
                    + window.ToString("N0", CultureInfo.InvariantCulture) + " samples"
                    + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                return;
            }

            // the rolling freeze: the deep ring is the record
            // R19/V2 S7-01: the ring holds the ACQUIRED (reshaped) stream —
            // the window AND every axis label must ride its own clock
            // (MeasurementRateHz), not the wire rate; in HighRes the old
            // stamp halved the frozen axis and every _deepWindow it left.
            double ringFs = MeasurementRateHz();
            long ringWindow = WindowSamples(ringFs);
            if (ringWindow < 2) return;
            int ch0 = FirstEnabledChannel();
            if (ch0 < 0) return;
            var ring = _deepBuffer != null ? _deepBuffer[ch0] : null;
            if (ring == null || ring.Count < 2) return;
            long take = Math.Min(ringWindow, ring.Count);
            if (take < 2) return;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                var chRing = _deepBuffer[ch];
                if (chRing == null || chRing.Count < 2) continue;
                int n = (int)Math.Min(take, chRing.Count);
                var tail = new double[n];
                int got = chRing.CopyTail(tail);
                bool showCh = _chanVisible == null || _chanVisible[ch];
                if (showCh && got >= 2)
                {
                    ScopeChart.SetLineData(ch, Transform(ch, tail),
                        ringFs,
                        -(got - 1) / ringFs + XPosSeconds(ch),
                        _profile.ScopeMaxPointsPerRender);
                }
                if (got >= 2)
                {
                    InvalidateSearchForNewWindow();
                    _deepWindow[ch] = tail;   // a fresh array per channel (see the triggered branch)
                }
            }
            ScopeChart.SetXRange(-ringWindow / ringFs, 1.0 / ringFs);
            _lastWindowT0 = -(take - 1) / ringFs;
            _lastWindowSpanSeconds = take / Math.Max(1e-9, ringFs);
            _cursorOffsetsValid = false;   // the local-time axis re-anchors the cursors
            DrawReference();
            DrawMath();
            UpdateCursorReadout();
            ConfigHint.Text = "Frozen rolling record redrawn at "
                + KnobFormat.Engineering(TimebaseSeconds, "s") + "/div — "
                + take.ToString("N0", CultureInfo.InvariantCulture) + " samples"
                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
        }

        // ------------------------------------------------------------------
        // R106 (Epoch 1.5): SEGMENTED ACQUISITION — the scope side of the
        // Core SegmentedCollector. One collector runs over the trigger
        // channel; every OTHER channel rides a bounded queue of the last
        // (pre+post) samples, so a completed segment [start..end] can be
        // sliced out of each queue's tail (segment length is always <=
        // pre+post — the collector guarantees that). Segments land in the
        // history ring AND are displayed live through DisplayTriggered,
        // so XY/persistence/math/statistics all work on them for free.
        // ------------------------------------------------------------------
        private bool RunSegmentedCapture(int generation, ScopeTapProducer producer)
        {
            // R255-b: the segmented run's windows are fixed at collector
            // construction — read the CURRENT knob once (a mid-run drag
            // re-arms the run through the debounce timer, as before).
            RefreshTriggerWindow();
            int segmentTriggerChannel, segmentTriggerType, segmentDataChannel;
            IStreamTrigger trigger;
            // A segmented collector is armed once for its whole run. Freeze
            // its channel, family and paired feed with that detector so a
            // live edit cannot redirect later pulls or mislabel history.
            lock (_triggerOptionsGate)
            {
                segmentTriggerChannel = _trigChannel;
                segmentTriggerType = _trigType;
                double fs = _sources[segmentTriggerChannel].SampleRateHz;
                double triggerLevel = OrientedLevel(_trigLevel);
                trigger = OrientTrigger(segmentTriggerType == 0
                    ? BuildEdgeStream(fs, triggerLevel, _trigEdge)
                    : BuildAdvancedTrigger(fs, triggerLevel));
                segmentDataChannel = _setupHoldDataChannel;
            }
            // The selected trigger owns its paired state for this run. A
            // previous setup/hold run must not leak into a later edge run.
            IPairedStreamTrigger segmentPair = trigger as IPairedStreamTrigger;
            int pre = Math.Max(0, _preSamples);
            int post = Math.Max(1, _postSamples);
            var collector = new SegmentedCollector(trigger, pre, post, _segmentCount, 0, 0);
            int channels = _sources.Length;
            int windowLength = pre + post;
            var queues = new Queue<double>[channels];
            for (int ch = 0; ch < channels; ch++)
            {
                queues[ch] = ch == segmentTriggerChannel ? null : new Queue<double>(windowLength + 1);
            }
            long index = 0;
            int pushed = 0;
            string pairFault = null;
            const int ChunkSize = 4096;
            // R24: the segmented pull loop carries the same generation law
            while (!collector.Finished && !_stopTriggered && generation == _triggerGeneration)
            {
                if (segmentPair != null
                    && _sources[segmentDataChannel].SamplesEmitted != _sources[segmentTriggerChannel].SamplesEmitted)
                {
                    pairFault = "Setup & hold stopped: clock and data source indices are not aligned.";
                    collector.Stop(pairFault);
                    break;
                }
                var chunks = new double[channels][];
                bool exhausted = false;
                if (segmentPair != null)
                {
                    // Pull the clock first: an empty live poll must not
                    // consume the data channel. Fill its real count from the
                    // paired source, waiting for partial live chunks rather
                    // than padding or abandoning them.
                    chunks[segmentTriggerChannel] = _sources[segmentTriggerChannel].Generate(ChunkSize);
                    int clockCount = chunks[segmentTriggerChannel].Length;
                    exhausted = clockCount == 0;
                    if (!exhausted)
                    {
                        double[] pairedChunk;
                        bool complete = TriggeredAcquisition.TryFillPairedChunk(_sources[segmentDataChannel],
                            clockCount, delegate { return _stopTriggered || generation != _triggerGeneration; }, out pairedChunk);
                        chunks[segmentDataChannel] = pairedChunk;
                        if (!complete)
                        {
                            if (!_stopTriggered && generation == _triggerGeneration)
                            {
                                pairFault = "Setup & hold stopped: data chunk is incomplete; no samples were substituted.";
                                collector.Stop(pairFault);
                            }
                            break;
                        }
                        for (int ch = 0; ch < channels; ch++)
                            if (ch != segmentTriggerChannel && ch != segmentDataChannel)
                                chunks[ch] = _sources[ch] != null ? _sources[ch].Generate(clockCount) : new double[0];
                    }
                }
                else
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        chunks[ch] = _sources[ch] != null ? _sources[ch].Generate(ChunkSize) : new double[0];
                        if (ch == segmentTriggerChannel && chunks[ch].Length == 0) exhausted = true;
                    }
                }
                if (exhausted)
                {
                    // R20 (V2 S5-01 — the live-source law, the segmented
                    // twin): on the device wire dry is "not yet", never
                    // "finished" — wait a bounded slice (cancel stays
                    // prompt) and pull again. A finite source (file replay,
                    // the simulator) keeps the honest exhausted stop.
                    Enf.OcsFFT.Core.Signals.ILiveSampleSource segLive =
                        _sources[segmentTriggerChannel] as Enf.OcsFFT.Core.Signals.ILiveSampleSource;
                    if (segLive != null)
                    {
                        if (_stopTriggered) break;
                        segLive.WaitForData(TriggeredAcquisition.LiveWaitSliceMs);
                        continue;
                    }
                    collector.Stop("source exhausted");
                    break;
                }
                int count = chunks[segmentTriggerChannel].Length;
                if (segmentPair != null
                    && (chunks[segmentDataChannel].Length != count
                        || _sources[segmentDataChannel].SamplesEmitted != _sources[segmentTriggerChannel].SamplesEmitted))
                {
                    pairFault = "Setup & hold stopped: data chunk is short or not index-aligned; no samples were substituted.";
                    collector.Stop(pairFault);
                    break;
                }
                for (int i = 0; i < count; i++)
                {
                    double sample = chunks[segmentTriggerChannel][i];
                    for (int ch = 0; ch < channels; ch++)
                    {
                        if (queues[ch] != null && i < chunks[ch].Length)
                        {
                            EnqueueBounded(queues[ch], chunks[ch][i], windowLength);
                        }
                    }
                    // R282at-B24: setup&hold's pair law — the DATA channel's
                    // sample at THIS index rides beside the clock sample
                    // (SetData BEFORE Feed: the adapter's own contract)
                    if (segmentPair != null)
                    {
                        double[] dataChunk = chunks[segmentDataChannel];
                        segmentPair.SetData(dataChunk[i]);
                    }
                    if (collector.Feed(index, sample))
                    {
                        PushSegmentHistory(collector, queues, pushed, generation, producer, segmentTriggerChannel, segmentTriggerType);
                        pushed++;
                    }
                    index++;
                    if (collector.Finished) break;
                }
            }
            if (_stopTriggered && !collector.Finished)
            {
                // Stop closes the in-flight segment; the collector KEEPS it
                // (Complete = false) and the drain below pushes it — the
                // "no silent loss" rule, end to end.
                collector.Stop("user");
            }
            while (pushed < collector.SegmentCount)
            {
                PushSegmentHistory(collector, queues, pushed, generation, producer, segmentTriggerChannel, segmentTriggerType);
                pushed++;
            }
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != _triggerGeneration) return; // a newer run owns the UI
                _lastTriggerStatus = "SEGMENTED — " + collector.SegmentCount.ToString(CultureInfo.InvariantCulture)
                    + " segments · examined " + collector.Examined.ToString(CultureInfo.InvariantCulture)
                    + " samples · " + (collector.StopReason ?? "stopped");
                if (pairFault != null) ConfigHint.Text = pairFault;
                UpdateStatus();
                RefreshHistoryList();
            }));
            return pairFault != null;
        }

        /// <summary>Push one collected segment to history and display it.</summary>
        private void PushSegmentHistory(SegmentedCollector collector, Queue<double>[] queues,
            int segmentIndex, int generation, ScopeTapProducer producer, int triggerChannel, int triggerType)
        {
            AcquisitionSegment segment = collector.Segments()[segmentIndex];
            int channels = _sources.Length;
            var windows = new double[channels][];
            windows[triggerChannel] = segment.Samples;   // exact, straight from the collector
            for (int ch = 0; ch < channels; ch++)
            {
                if (ch == triggerChannel || _sources[ch] == null) continue;
                double[] tail = QueueTail(queues[ch], segment.Samples.Length);
                if (tail.Length > 0) windows[ch] = tail;
            }
            long capturedSubscriptionEpoch;
            ChannelFrontEndState[] capturedFrontEnds = ApplyChannelFrontEnd(new TriggeredCaptureResult { Windows = windows }, out capturedSubscriptionEpoch);   // couple before history shares the arrays
            var dense = new List<double[]>();
            var map = new List<int>();
            for (int ch = 0; ch < channels; ch++)
            {
                if (windows[ch] != null)
                {
                    dense.Add(windows[ch]);
                    map.Add(ch);
                }
            }
            int offset = (int)Math.Min(int.MaxValue, Math.Max(0, segment.TriggerIndex - segment.StartIndex));
            double fs = _sources[triggerChannel].SampleRateHz;
            HistoryEntry entry = _history.Add(dense.ToArray(), fs,
                "seg " + (segmentIndex + 1).ToString(CultureInfo.InvariantCulture)
                    + "/" + _segmentCount.ToString(CultureInfo.InvariantCulture),
                TriggerFamilyName(triggerType) + " CH" + (triggerChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " · T+" + offset.ToString(CultureInfo.InvariantCulture)
                    + " · " + segment.Samples.Length.ToString(CultureInfo.InvariantCulture) + " smp"
                    + (segment.Complete ? "" : " · partial"));
            _historyChannelMap[entry.Id] = map.ToArray();
            _historyTriggerOffsets[entry.Id] = offset;

            var captured = new TriggeredCaptureResult
            {
                Windows = windows,
                Triggered = true,
                TriggerIndexInWindow = offset,
                Examined = collector.Examined,
                // R260: the segmented slices carry no stream position —
                // the measurement takes the contiguous feed (as before).
                TriggerAbsoluteIndex = -1
            };
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != _triggerGeneration) return; // a newer run owns the UI
                DisplayTriggered(captured, true, producer, capturedFrontEnds, capturedSubscriptionEpoch);
                RefreshHistoryList();
            }));
        }

        /// <summary>Normal mode: store one triggered capture (never the
        /// not-triggered tail — history holds acquisitions, not absence).</summary>
        /// <summary>R260 (BUG-020 closed, ENF's verdict: «این حالت AC و DC
        /// و GND توی Trigger رو کامل درست بشه»): the vertical channel
        /// engine runs on the TRIGGERED path too. The SAME ScopeChannel
        /// instances (their AC-capacitor state stays continuous across
        /// windows, exactly like the rolling drain) process every captured
        /// window IN PLACE, ONCE, at capture time — before the history,
        /// the display, the measurements, the tap feed, the mask, the
        /// search and the export — so every consumer judges the SAME
        /// coupled/probe/inverted volts. The trigger COMPARATOR still
        /// watches the raw wire (the trigger's own coupling combo governs
        /// that pickoff — DC/AC/Noise-rej/HF-rej, unchanged).</summary>
        private ChannelFrontEndState[] ApplyChannelFrontEnd(TriggeredCaptureResult result, out long subscriptionEpoch)
        {
            subscriptionEpoch = -1L;
            if (result == null || result.Windows == null || _chanCfg == null) return null;
            // Preserve the subscriber generation at capture time as well as
            // the front-end observation; a delayed callback cannot borrow a
            // newer subscriber's epoch for a window captured earlier.
            bool observeTapFrontEnd = ScopeTapHub.HasSubscribers;
            if (observeTapFrontEnd) subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
            ChannelFrontEndState[] observed = observeTapFrontEnd
                ? new ChannelFrontEndState[result.Windows.Length] : null;
            for (int ch = 0; ch < result.Windows.Length && ch < _chanCfg.Length; ch++)
            {
                double[] window = result.Windows[ch];
                if (window != null && window.Length > 0 && _chanCfg[ch] != null)
                {
                    // R126 (A-03): the coefficients follow the CAPTURING
                    // source's own clock. This path never set the rate —
                    // a fresh session's first Normal/Single ran with the
                    // field-initialized coefficients (AC passed DC
                    // unchanged; the BW limit pinned the trace to 0),
                    // and later singles silently inherited whatever
                    // stale rate the last rolling tick had set.
                    if (_sources != null && ch < _sources.Length && _sources[ch] != null)
                    {
                        _chanCfg[ch].SetSampleRate(_sources[ch].SampleRateHz);
                    }
                    // R131 (AUDIT V3 A-04): a triggered window is a
                    // DISJOINT record — prime the front end to the
                    // window's own first sample (no inherited capacitor
                    // ghost from the previous capture) and RESTORE the
                    // shared state afterwards, so the rolling drain's
                    // truly-continuous charge is neither starved nor
                    // disturbed by this walk. (The R260 continuity was
                    // the right instinct for a stream and the wrong one
                    // across triggers: the dead time between windows is
                    // exactly what a real capacitor would have seen,
                    // and we do not have it.)
                    long revision = observed != null ? _chanCfg[ch].BeginFrontEndObservation() : 1L;
                    ScopeChannel.FilterState saved = _chanCfg[ch].CaptureFilterState();
                    _chanCfg[ch].Prime(window[0]);
                    _chanCfg[ch].Process(window);   // in place: the window IS the coupled record now
                    _chanCfg[ch].RestoreFilterState(saved);
                    if (observed != null)
                        _chanCfg[ch].TryCompleteFrontEndObservation(revision, out observed[ch]);
                }
            }
            return observed;
        }

        private void PushCaptureHistory(TriggeredCaptureResult result, int triggerChannel, int triggerType)
        {
            if (result == null || !result.Triggered || result.Windows == null) return;
            var dense = new List<double[]>();
            var map = new List<int>();
            for (int ch = 0; ch < result.Windows.Length && ch < _sources.Length; ch++)
            {
                double[] window = result.Windows[ch];
                if (window == null || window.Length == 0) continue;
                dense.Add(window);
                map.Add(ch);
            }
            if (dense.Count == 0 || result.Windows[triggerChannel] == null) return;
            double fs = _sources[triggerChannel].SampleRateHz;
            int offset = Math.Max(0, result.TriggerIndexInWindow);
            HistoryEntry entry = _history.Add(dense.ToArray(), fs,
                "capture #" + (_history.TotalAdded + 1).ToString(CultureInfo.InvariantCulture),
                TriggerFamilyName(triggerType) + " CH" + (triggerChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " · T+" + offset.ToString(CultureInfo.InvariantCulture)
                    + " · " + result.Windows[triggerChannel].Length.ToString(CultureInfo.InvariantCulture) + " smp");
            _historyChannelMap[entry.Id] = map.ToArray();
            _historyTriggerOffsets[entry.Id] = offset;
        }

        private static void EnqueueBounded(Queue<double> queue, double sample, int capacity)
        {
            queue.Enqueue(sample);
            while (queue.Count > capacity) queue.Dequeue();
        }

        /// <summary>The LAST `count` items of the queue (fewer if it holds
        /// fewer — e.g. a channel that exhausted early).</summary>
        private static double[] QueueTail(Queue<double> queue, int count)
        {
            count = Math.Min(count, queue.Count);
            var result = new double[count];
            int skip = queue.Count - count;
            int i = 0;
            foreach (double value in queue)
            {
                if (skip > 0) { skip--; continue; }
                if (i >= count) break;
                result[i++] = value;
            }
            return result;
        }

        private string TriggerTypeName()
        {
            return TriggerFamilyName(_trigType);
        }

        /// <summary>The family name for a trigger-type index (the R171
        /// catalog; shared by the arm-time status and the proof pack).</summary>
        private static string TriggerFamilyName(int type)
        {
            switch (type)
            {
                case 1: return "pulse";
                case 2: return "window";
                case 3: return "runt";
                case 4: return "glitch";
                case 5: return "timeout";
                case 6: return "nth";
                case 7: return "rise";
                case 8: return "fall";
                case 9: return "A→B";
                case 10: return "A→N×B";
                case 11: return "setup&hold";
                default: return "edge";
            }
        }

        // ------------------------------------------------------------------
        // R106 (Epoch 1.5): the HISTORY tab — the capture browser.
        // ------------------------------------------------------------------
        private void RefreshHistoryList()
        {
            if (HistorySummaryText == null) return;   // during InitializeComponent
            HistorySummaryText.Text = _history.Summary();
            if (TabHistory == null || TabHistory.Visibility != Visibility.Visible) return;
            HistoryList.Items.Clear();
            foreach (HistoryEntry entry in _history.Entries())
            {
                HistoryList.Items.Add(new HistoryRow(entry));
            }
        }

        private void LoadHistoryEntry(HistoryEntry entry)
        {
            if (_running)
            {
                ConfigHint.Text = "Stop the acquisition to load history entries.";
                return;
            }
            var windows = new double[_sources.Length][];
            int[] map;
            if (!_historyChannelMap.TryGetValue(entry.Id, out map)) map = new int[0];
            for (int i = 0; i < entry.Channels.Length && i < map.Length; i++)
            {
                int ch = map[i];
                if (ch >= 0 && ch < windows.Length) windows[ch] = entry.Channels[i];
            }
            int offset;
            if (!_historyTriggerOffsets.TryGetValue(entry.Id, out offset)) offset = 0;
            _activeSampleRate = entry.SampleRateHz;
            _runAcqCensusToken = "";   // R282am: a replay carries no live acquisition law
            var result = new TriggeredCaptureResult
            {
                Windows = windows,
                Triggered = true,
                TriggerIndexInWindow = offset,
                Examined = entry.Channels[0].Length
            };
            DisplayTriggered(result, false, null, null, -1L);
            _lastTriggerStatus = "HISTORY #" + entry.Id.ToString(CultureInfo.InvariantCulture)
                + " · " + entry.Label + " · " + FormatFrequency(entry.SampleRateHz);
            UpdateStatus();
        }

        private void OnHistorySelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            HistoryRow row = HistoryList != null ? HistoryList.SelectedItem as HistoryRow : null;
            if (row == null) return;
            HistoryEntry entry = _history.ById(int.Parse(row.Id, CultureInfo.InvariantCulture));
            if (entry == null)
            {
                ConfigHint.Text = "That entry has already been dropped by the history ring.";
                return;
            }
            LoadHistoryEntry(entry);
        }

        private void OnHistoryLoadClick(object sender, RoutedEventArgs e)
        {
            HistoryRow row = HistoryList != null ? HistoryList.SelectedItem as HistoryRow : null;
            if (row == null)
            {
                ConfigHint.Text = "Select a history entry first.";
                return;
            }
            HistoryEntry entry = _history.ById(int.Parse(row.Id, CultureInfo.InvariantCulture));
            if (entry == null)
            {
                ConfigHint.Text = "That entry has already been dropped by the history ring.";
                return;
            }
            LoadHistoryEntry(entry);
        }

        private void OnHistoryClearClick(object sender, RoutedEventArgs e)
        {
            _history.Clear();
            _historyTriggerOffsets.Clear();
            _historyChannelMap.Clear();
            RefreshHistoryList();
            ConfigHint.Text = "History cleared.";
        }

        // ------------------------------------------------------------------
        // R109 (Epoch 1.6): the App side of the .enfsession container —
        // Save/Open on the scope workbench. Config keys are versioned by
        // convention ("ch1.enable", "trig.level", ...); unknown keys survive
        // round-trips untouched (Core carries, never interprets), and a
        // session from a NEWER build simply leaves unknown keys alone here.
        // ------------------------------------------------------------------
        private void OnSaveSession(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                ConfigHint.Text = "Stop the acquisition before saving a session.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save workbench session",
                Filter = "ENF session (*.enfsession)|*.enfsession|All files|*.*",
                FileName = "workbench.enfsession"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                SessionFile.Save(dialog.FileName,
                    BuildSessionDocument(Path.GetFileNameWithoutExtension(dialog.FileName)));
                ConfigHint.Text = "Session saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Session save failed: " + ex.Message;
            }
        }

        private void OnOpenSession(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                ConfigHint.Text = "Stop the acquisition before opening a session.";
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open workbench session",
                Filter = "ENF session (*.enfsession)|*.enfsession|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            SessionDocument document;
            try
            {
                document = SessionFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Session open failed: " + ex.Message;
                return;
            }

            ApplySessionConfig(document.Config);

            // Refill the history ring oldest-first (so the newest lands at
            // index 0), rebuilding the App-side provenance under the NEW ids.
            _history.Clear();
            _historyTriggerOffsets.Clear();
            _historyChannelMap.Clear();
            foreach (SessionCapture capture in document.Captures)
            {
                int channels = capture.Channels.Length;
                var map = new int[channels];
                for (int c = 0; c < channels; c++)
                {
                    map[c] = Math.Min(c, 3);   // honest default: identity
                    string name = capture.ChannelNames != null && c < capture.ChannelNames.Length
                        ? capture.ChannelNames[c] : null;
                    if (name != null && name.Length == 3 && name.StartsWith("CH", StringComparison.Ordinal))
                    {
                        int n = name[2] - '1';
                        if (n >= 0 && n < 4) map[c] = n;
                    }
                }
                HistoryEntry entry = _history.Add(capture.Channels, capture.SampleRateHz, capture.Label,
                    capture.TriggerIndex >= 0
                        ? "session · T+" + capture.TriggerIndex.ToString(CultureInfo.InvariantCulture)
                        : "session");
                _historyChannelMap[entry.Id] = map;
                _historyTriggerOffsets[entry.Id] = capture.TriggerIndex;
            }
            RefreshHistoryList();
            HistoryEntry mostRecent = _history.MostRecent;
            if (mostRecent != null)
            {
                LoadHistoryEntry(mostRecent);
            }
            _lastTriggerStatus = "SESSION \"" + (document.Name.Length > 0 ? document.Name : "untitled") + "\" · "
                + document.Captures.Count.ToString(CultureInfo.InvariantCulture) + " captures"
                + (document.Results.Count > 0
                    ? " · " + document.Results.Count.ToString(CultureInfo.InvariantCulture) + " results"
                    : "");
            UpdateStatus();
            ConfigHint.Text = "Session loaded: " + dialog.FileName;
        }

        /// <summary>The whole workbench state, ready for SessionFile.Save.</summary>
        private SessionDocument BuildSessionDocument(string name)
        {
            var document = new SessionDocument
            {
                Name = name ?? "",
                AppTag = BuildInfo.Tag ?? ""
            };
            var config = document.Config;
            SaveChannelConfig(config, 1, Ch1Enable, Ch1Vdiv, Ch1Position);   // R253-c: the real-data law — the generator fields are gone
            SaveChannelConfig(config, 2, Ch2Enable, Ch2Vdiv, Ch2Position);
            config["sdiv"] = (int)Math.Round(SdivSlider.Value);
            config["mode"] = ModeCombo.SelectedIndex;
            // R248-3: save the VALUE, not the index — the ladder grew three
            // low rungs and indices are now a migration concern, values are
            // forever (the restore path below understands both).
            config["rate"] = _rateHz;   // R266: the dial's VALUE (the format the restore understands; ladder indices are history)
            config["autoscale"] = AutoScaleCheck.IsChecked == true;
            // R28/V2 S5-06: the COMPLETE round trip. The old session never
            // carried the acquisition front end — opening a session and
            // re-running silently measured with probe x1, DC coupling, the
            // Sample mode, a RAW transfer again: every knob below is the
            // run's own truth, and it rides the file now. session_schema
            // is the migration anchor (1 = a pre-R28 file: the new keys
            // are simply absent and the ContainsKey restores keep the
            // defaults; the re-save then writes them with whatever the
            // defaults are — the file grows honestly, nothing crashes).
            config["session_schema"] = 2;
            for (int r28ch = 0; r28ch < 2; r28ch++)
            {
                string r28p = "ch" + (r28ch + 1).ToString(CultureInfo.InvariantCulture) + ".";
                ComboBox r28Coupling = r28ch == 0 ? Ch1Coupling : Ch2Coupling;
                ComboBox r28Probe = r28ch == 0 ? Ch1Probe : Ch2Probe;
                CheckBox r28Invert = r28ch == 0 ? Ch1Invert : Ch2Invert;
                CheckBox r28Bw = r28ch == 0 ? Ch1Bw : Ch2Bw;
                config[r28p + "coupling"] = Math.Max(0, r28Coupling.SelectedIndex);   // 0 DC / 1 AC / 2 GND
                config[r28p + "probe"] = Math.Max(0, r28Probe.SelectedIndex);        // 0 x1 / 1 x10 / 2 x100 / 3 x1000
                config[r28p + "invert"] = r28Invert.IsChecked == true;
                config[r28p + "bw"] = r28Bw.IsChecked == true;                       // the 20 MHz limiter
                config[r28p + "skew"] = _chanSkew[r28ch] * 1e9;   // the EFFECTIVE deskew in ns — the knob's own clamped truth, never the raw text
            }
            config["acq.mode"] = Math.Max(0, DetectCombo.SelectedIndex);
            config["acq.avgcount"] = _avgCount;   // the EFFECTIVE N (the box's own [2,512] clamp) — bit-identical on the re-save
            config["acq.sinc"] = Math.Max(0, SincCombo.SelectedIndex);
            config["acq.memdepth"] = Math.Max(0, MemoryCombo.SelectedIndex);
            config["adc.smp"] = Math.Max(0, AdcSampleTimeCombo.SelectedIndex);
            config["xfer.mode"] = Math.Max(0, TransferModeCombo.SelectedIndex);
            config["xfer.k"] = TransferModeCombo.SelectedIndex <= 0
                ? 1   // K is 1 BY LAW on RAW — the run-start path forces it, and the disabled combo's STALE index never rides the file
                : (int)SelectedTransferK();
            config["trig.coupling"] = Math.Max(0, TrigCouplingCombo.SelectedIndex);
            config["trig.reject"] = ParseScalar(TrigRejectBox.Text);
            config["display.mode"] = Math.Max(0, DisplayCombo.SelectedIndex);
            config["trig.type"] = TrigTypeCombo.SelectedIndex;
            config["trig.channel"] = TrigChannelCombo.SelectedIndex;
            config["trig.edge"] = TrigEdgeCombo.SelectedIndex;
            config["trig.level"] = ParseScalar(TrigLevelBox.Text);
            config["trig.pulsecond"] = PulseCondCombo.SelectedIndex;
            config["trig.pulsemin"] = ParseScalar(PulseMinBox.Text);
            config["trig.pulsemax"] = ParseScalar(PulseMaxBox.Text);
            config["trig.lower"] = ParseScalar(TrigLowerBox.Text);
            config["trig.upper"] = ParseScalar(TrigUpperBox.Text);
            config["trig.windowevent"] = WindowEventCombo.SelectedIndex;
            config["trig.runtdir"] = RuntDirCombo.SelectedIndex;
            config["trig.glitchmax"] = ParseScalar(GlitchMaxBox.Text);
            config["trig.glitchdir"] = GlitchPolarityCombo.SelectedIndex;
            config["trig.glitchdir.active"] = 1; // older direction values were informational only
            config["trig.timeout"] = ParseScalar(TimeoutBox.Text);
            config["trig.nth"] = ParseScalar(NthCountBox.Text);
            config["trig.rfmin"] = ParseScalar(RfMinBox.Text);
            config["trig.rfmax"] = ParseScalar(RfMaxBox.Text);
            config["trig.cmblevela"] = ParseScalar(CmbLevelABox.Text);
            config["trig.cmbedgea"] = CmbEdgeACombo.SelectedIndex;
            config["trig.cmblevelb"] = ParseScalar(CmbLevelBBox.Text);
            config["trig.cmbedgeb"] = CmbEdgeBCombo.SelectedIndex;
            config["trig.cmbwindow"] = CmbWindowBox.Text == null ? "" : CmbWindowBox.Text;
            config["trig.cmbn"] = ParseScalar(CmbEventsBox.Text);
            config["trig.holdoff"] = ParseScalar(TrigHoldoffBox.Text);
            config["search.zonecheck"] = ZoneQualifyCheck.IsChecked == true;
            config["search.zonecond"] = ZoneCondCombo.SelectedIndex;
            config["search.zonstart"] = ParseScalar(ZoneStartBox.Text);
            config["search.zonend"] = ParseScalar(ZoneEndBox.Text);
            config["search.zonmin"] = ParseScalar(ZoneMinBox.Text);
            config["search.zonmax"] = ParseScalar(ZoneMaxBox.Text);
            config["segmented"] = SegmentedCheck.IsChecked == true;
            config["segment.count"] = _segmentCount;
            config["math.formula"] = MathFormulaBox.Text == null ? "" : MathFormulaBox.Text;
            config["adc.resolution"] = AdcResolutionBits();   // R262: the ADC resolution persists
            // R267: the external front end + the position pair persist
            config["ch1.scale"] = ParseScalar(Ch1ExtScale.Text);
            config["ch1.offset"] = ParseScalar(Ch1ExtOffset.Text);
            config["ch1.xpos"] = Ch1XPos.Value;
            config["ch1.ypos"] = Ch1Position.Value;   // R268: the pair's Y half (divisions)
            config["ch2.scale"] = ParseScalar(Ch2ExtScale.Text);
            config["ch2.offset"] = ParseScalar(Ch2ExtOffset.Text);
            config["ch2.xpos"] = Ch2XPos.Value;
            config["ch2.ypos"] = Ch2Position.Value;   // R268: the pair's Y half (divisions)
            config["chart.overview"] = OverviewCheck != null && OverviewCheck.IsChecked == true;   // R262: the overview strip's toggle persists
            config["math.vdiv"] = (int)Math.Round(MathVdiv.Value);   // R261: the math trace's own scale persists
            config["math.pos.div"] = MathPosition.Value;   // R74 (C19): the schema's own version — the slider's DIVISIONS, unit-free across app versions (the restore prefers this key; a direct clamp, never a conversion)
            config["math.pos"] = MathPositionOf();   // R268: still VOLTS (compat, byte-unchanged for old readers) — R74: legacy now, SECOND in the restore's preference
            config["math.xpos"] = MathXPos == null ? 0 : MathXPos.Value;   // R268: the math pair's X half
            config["math.active"] = _mathFormula != null;
            // R190 (the R187 debt ledger): the filter composer and the WHOLE
            // mask panel now ride the session — a reloaded session restores
            // the panel exactly as it was left. mask.events is written ONLY
            // when the log is non-empty (an absent key = an empty log).
            config["filter.preset"] = FilterPresetCombo.SelectedIndex;
            config["filter.param"] = FilterParamBox.Text == null ? "" : FilterParamBox.Text;
            config["filter.channel"] = FilterChannelCombo != null ? FilterChannelCombo.SelectedIndex : 0;
            config["mask.enable"] = MaskCheck != null && MaskCheck.IsChecked == true;
            config["mask.channel"] = MaskChannelCombo != null ? MaskChannelCombo.SelectedIndex : 0;
            config["mask.segments"] = MaskSegmentsBox == null || MaskSegmentsBox.Text == null
                ? "" : MaskSegmentsBox.Text;
            config["mask.stop"] = MaskActionStopCheck != null && MaskActionStopCheck.IsChecked == true;
            config["mask.save"] = MaskActionSaveCheck != null && MaskActionSaveCheck.IsChecked == true;
            config["mask.log"] = MaskActionLogCheck != null && MaskActionLogCheck.IsChecked == true;
            if (_maskEvents != null && _maskEvents.Entries.Count > 0)
            {
                config["mask.events"] = _maskEvents.ToConfigRows();
            }

            // Captures, OLDEST FIRST (the ring is newest-first; the file is a
            // timeline). Provenance rides the channel names (CH1..CH2 — R253) and
            // the trigger index — the container was designed for this.
            List<HistoryEntry> entries = _history.Entries();
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                HistoryEntry entry = entries[i];
                int[] map;
                if (!_historyChannelMap.TryGetValue(entry.Id, out map))
                {
                    map = new int[entry.Channels.Length];
                    for (int c = 0; c < map.Length; c++) map[c] = Math.Min(c, 3);
                }
                var names = new string[map.Length];
                for (int c = 0; c < map.Length; c++)
                {
                    names[c] = "CH" + (map[c] + 1).ToString(CultureInfo.InvariantCulture);
                }
                int offset;
                if (!_historyTriggerOffsets.TryGetValue(entry.Id, out offset)) offset = -1;
                document.Captures.Add(new SessionCapture
                {
                    Label = entry.Label,
                    SampleRateHz = entry.SampleRateHz,
                    CreatedUtc = entry.CapturedUtc,
                    ChannelNames = names,
                    Channels = entry.Channels,
                    TriggerIndex = offset
                });
            }

            // Results: the live measurement snapshot (informational rows —
            // the deep analyses recompute from the restored captures).
            double fs = MeasurementRateHz();   // R282as: the exported frequency rides the acquired stream's own clock
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                RunningMeasurements m = _measurements[ch];
                if (m == null || m.Count <= 0) continue;
                string channel = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture);
                document.Results.Add(new SessionResult { Name = "Vpp", Channel = channel, Value = m.Vpp, Unit = "V" });
                document.Results.Add(new SessionResult { Name = "mean", Channel = channel, Value = m.Mean, Unit = "V" });
                document.Results.Add(new SessionResult { Name = "rms", Channel = channel, Value = m.Rms, Unit = "V" });
                if (fs > 0)
                {
                    double freq = m.FrequencyHz(fs);
                    if (!double.IsNaN(freq) && freq > 0)
                    {
                        document.Results.Add(new SessionResult { Name = "frequency", Channel = channel, Value = freq, Unit = "Hz" });
                    }
                }
            }
            return document;
        }

        /// <summary>Push the config back into the controls (unknown/partial
        /// keys leave the defaults untouched — forward compatibility).</summary>
        private void ApplySessionConfig(Dictionary<string, object> config)
        {
            RestoreChannelConfig(config, 1, Ch1Enable, Ch1Vdiv, Ch1Position);   // R253-c: old configs' generator keys are simply ignored
            RestoreChannelConfig(config, 2, Ch2Enable, Ch2Vdiv, Ch2Position);
            if (config.ContainsKey("sdiv")) SdivSlider.Value = CfgDouble(config, "sdiv", 7);
            if (config.ContainsKey("mode")) ModeCombo.SelectedIndex = (int)CfgDouble(config, "mode", 0);
            if (config.ContainsKey("rate"))
            {
                double rateRaw = CfgDouble(config, "rate", 1);
                // the VALUE format: a ladder rung (within 0.5%) restores
                // directly; ANY other positive value sets the dial too —
                // the dial is continuous (R266).
                double rateValue = 0;
                for (int i = 0; i < RateLadderValues.Length; i++)
                {
                    if (Math.Abs(rateRaw - RateLadderValues[i]) <= 0.005 * RateLadderValues[i])
                    {
                        rateValue = RateLadderValues[i];
                        break;
                    }
                }
                if (rateValue <= 0)
                {
                    // the LEGACY format: an index into the pre-R248-3
                    // ladder (0..12) — shift past the inserted low rungs
                    int legacy = (int)rateRaw + RateLadderLegacyIndexShift;
                    rateValue = (legacy >= 0 && legacy < RateLadderValues.Length)
                        ? RateLadderValues[legacy]
                        : rateRaw;
                }
                if (rateValue > 0) SetRateDial(rateValue);
            }
            if (config.ContainsKey("autoscale")) AutoScaleCheck.IsChecked = CfgBool(config, "autoscale", false);
            // R28/V2 S5-06: the acquisition front end comes back with the
            // session. Every read is ContainsKey-guarded (a schema-1 file
            // keeps its defaults for all of these); the ORDER is the law:
            // avgcount BEFORE mode (the mode change builds the engines
            // with the right N), xfer.mode BEFORE xfer.k (the RAW pin
            // zeroes and disables the K combo), trig.coupling BEFORE
            // trig.reject (the reject knob's unit rides the coupling).
            for (int r28ch = 0; r28ch < 2; r28ch++)
            {
                string r28p = "ch" + (r28ch + 1).ToString(CultureInfo.InvariantCulture) + ".";
                ComboBox r28Coupling = r28ch == 0 ? Ch1Coupling : Ch2Coupling;
                ComboBox r28Probe = r28ch == 0 ? Ch1Probe : Ch2Probe;
                CheckBox r28Invert = r28ch == 0 ? Ch1Invert : Ch2Invert;
                CheckBox r28Bw = r28ch == 0 ? Ch1Bw : Ch2Bw;
                if (config.ContainsKey(r28p + "coupling")) r28Coupling.SelectedIndex = (int)CfgDouble(config, r28p + "coupling", 0);
                if (config.ContainsKey(r28p + "probe")) r28Probe.SelectedIndex = (int)CfgDouble(config, r28p + "probe", 0);
                if (config.ContainsKey(r28p + "invert")) r28Invert.IsChecked = CfgBool(config, r28p + "invert", false);
                if (config.ContainsKey(r28p + "bw")) r28Bw.IsChecked = CfgBool(config, r28p + "bw", false);
                if (config.ContainsKey(r28p + "skew"))
                {
                    TextBox r28Skew = r28ch == 0 ? Ch1Skew : Ch2Skew;
                    r28Skew.Text = CfgDouble(config, r28p + "skew", 0).ToString("R", CultureInfo.InvariantCulture);
                }
            }
            if (config.ContainsKey("acq.avgcount"))
            {
                AvgCountBox.Text = ((int)CfgDouble(config, "acq.avgcount", 16)).ToString(CultureInfo.InvariantCulture);
            }
            if (config.ContainsKey("acq.mode"))
            {
                DetectCombo.SelectedIndex = (int)CfgDouble(config, "acq.mode", 0);
            }
            if (config.ContainsKey("acq.sinc")) SincCombo.SelectedIndex = (int)CfgDouble(config, "acq.sinc", 0);
            if (config.ContainsKey("acq.memdepth")) MemoryCombo.SelectedIndex = (int)CfgDouble(config, "acq.memdepth", 1);
            if (config.ContainsKey("adc.smp")) AdcSampleTimeCombo.SelectedIndex = (int)CfgDouble(config, "adc.smp", 2);
            if (config.ContainsKey("xfer.mode"))
            {
                TransferModeCombo.SelectedIndex = (int)CfgDouble(config, "xfer.mode", 0);   // fires the handler: RAW pins + disables K
            }
            if (config.ContainsKey("xfer.k"))
            {
                // the VALUE, never the index: K is 1 by law on RAW (not a
                // choice in the combo at all), and a disabled combo's stale
                // index must never ride the file. On RAW the mode handler
                // already pinned the index; the K restore is a non-RAW
                // concern only.
                int r28k = (int)CfgDouble(config, "xfer.k", 2);
                int r28ki = Array.IndexOf(TransferKChoices, (ushort)Math.Max(2, Math.Min(65535, r28k)));
                if (TransferModeCombo.SelectedIndex > 0 && r28ki >= 0)
                {
                    TransferKCombo.SelectedIndex = r28ki;
                }
            }
            if (config.ContainsKey("trig.coupling")) TrigCouplingCombo.SelectedIndex = (int)CfgDouble(config, "trig.coupling", 0);
            if (config.ContainsKey("trig.reject")) TrigRejectBox.Text = CfgDouble(config, "trig.reject", 0.05).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("display.mode")) DisplayCombo.SelectedIndex = (int)CfgDouble(config, "display.mode", 0);
            // R267: the external front end + the position pair restore
            if (config.ContainsKey("ch1.scale")) Ch1ExtScale.Text = CfgDouble(config, "ch1.scale", 1).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("ch1.offset")) Ch1ExtOffset.Text = CfgDouble(config, "ch1.offset", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("ch1.xpos")) Ch1XPos.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "ch1.xpos", 0)));
            if (config.ContainsKey("ch1.ypos")) Ch1Position.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "ch1.ypos", 0)));
            if (config.ContainsKey("ch2.scale")) Ch2ExtScale.Text = CfgDouble(config, "ch2.scale", 1).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("ch2.offset")) Ch2ExtOffset.Text = CfgDouble(config, "ch2.offset", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("ch2.xpos")) Ch2XPos.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "ch2.xpos", 0)));
            if (config.ContainsKey("ch2.ypos")) Ch2Position.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "ch2.ypos", 0)));
            if (config.ContainsKey("trig.type")) TrigTypeCombo.SelectedIndex = (int)CfgDouble(config, "trig.type", 0);
            // R253: the two-channel law — a pre-R253 config may name CH3/CH4
            // (trig.channel 2/3); clamp to the combo's own item count so a
            // stale save can never throw on restore (it lands on CH2, the
            // honest nearest).
            if (config.ContainsKey("trig.channel")) TrigChannelCombo.SelectedIndex =
                Math.Max(0, Math.Min(TrigChannelCombo.Items.Count - 1,
                    (int)CfgDouble(config, "trig.channel", 0)));
            if (config.ContainsKey("trig.edge")) TrigEdgeCombo.SelectedIndex = (int)CfgDouble(config, "trig.edge", 0);
            if (config.ContainsKey("trig.level")) TrigLevelBox.Text = CfgDouble(config, "trig.level", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.pulsecond")) PulseCondCombo.SelectedIndex = (int)CfgDouble(config, "trig.pulsecond", 0);
            if (config.ContainsKey("trig.pulsemin")) PulseMinBox.Text = CfgDouble(config, "trig.pulsemin", 0.0001).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.pulsemax")) PulseMaxBox.Text = CfgDouble(config, "trig.pulsemax", 0.001).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.lower")) TrigLowerBox.Text = CfgDouble(config, "trig.lower", 0.1).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.upper")) TrigUpperBox.Text = CfgDouble(config, "trig.upper", 0.7).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.windowevent")) WindowEventCombo.SelectedIndex = (int)CfgDouble(config, "trig.windowevent", 0);
            if (config.ContainsKey("trig.runtdir")) RuntDirCombo.SelectedIndex = (int)CfgDouble(config, "trig.runtdir", 0);
            if (config.ContainsKey("trig.glitchmax")) GlitchMaxBox.Text = CfgDouble(config, "trig.glitchmax", 0.0001).ToString("R", CultureInfo.InvariantCulture);
            // Old presets saved a direction that the engine ignored. Preserve
            // their effective behavior (Either), not their decorative index.
            GlitchPolarityCombo.SelectedIndex = RestoreGlitchPolarityIndex(config);
            if (config.ContainsKey("trig.timeout")) TimeoutBox.Text = CfgDouble(config, "trig.timeout", 0.001).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.nth")) NthCountBox.Text = ((int)CfgDouble(config, "trig.nth", 2)).ToString(CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.rfmin")) RfMinBox.Text = CfgDouble(config, "trig.rfmin", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.rfmax")) RfMaxBox.Text = CfgDouble(config, "trig.rfmax", 0.0001).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.cmblevela")) CmbLevelABox.Text = CfgDouble(config, "trig.cmblevela", 0.5).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.cmbedgea")) CmbEdgeACombo.SelectedIndex = (int)CfgDouble(config, "trig.cmbedgea", 0);
            if (config.ContainsKey("trig.cmblevelb")) CmbLevelBBox.Text = CfgDouble(config, "trig.cmblevelb", 0.5).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.cmbedgeb")) CmbEdgeBCombo.SelectedIndex = (int)CfgDouble(config, "trig.cmbedgeb", 1);
            if (config.ContainsKey("trig.cmbwindow")) CmbWindowBox.Text = CfgString(config, "trig.cmbwindow", "");
            if (config.ContainsKey("trig.cmbn")) CmbEventsBox.Text = ((int)CfgDouble(config, "trig.cmbn", 2)).ToString(CultureInfo.InvariantCulture);
            if (config.ContainsKey("trig.holdoff")) TrigHoldoffBox.Text = CfgDouble(config, "trig.holdoff", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("search.zonecheck")) ZoneQualifyCheck.IsChecked = CfgBool(config, "search.zonecheck", false);
            if (config.ContainsKey("search.zonecond")) ZoneCondCombo.SelectedIndex = (int)CfgDouble(config, "search.zonecond", 0);
            if (config.ContainsKey("search.zonstart")) ZoneStartBox.Text = CfgDouble(config, "search.zonstart", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("search.zonend")) ZoneEndBox.Text = CfgDouble(config, "search.zonend", 0.001).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("search.zonmin")) ZoneMinBox.Text = CfgDouble(config, "search.zonmin", 0).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("search.zonmax")) ZoneMaxBox.Text = CfgDouble(config, "search.zonmax", 10).ToString("R", CultureInfo.InvariantCulture);
            if (config.ContainsKey("segmented")) SegmentedCheck.IsChecked = CfgBool(config, "segmented", false);
            if (config.ContainsKey("segment.count"))
            {
                SegmentCountBox.Text = ((int)CfgDouble(config, "segment.count", 8)).ToString(CultureInfo.InvariantCulture);
            }
            if (config.ContainsKey("math.formula"))
            {
                MathFormulaBox.Text = CfgString(config, "math.formula", "CH1 + CH2");
                // R262: the ADC resolution + the overview toggle come back with the session
                int[] resBits = { 8, 10, 12, 14, 16 };   // R264: the H7's native set
                int resIndex = Array.IndexOf(resBits, (int)CfgDouble(config, "adc.resolution", 16));
                AdcResolutionCombo.SelectedIndex = resIndex >= 0 ? resIndex : 4;
                if (config.ContainsKey("chart.overview"))
                {
                    OverviewCheck.IsChecked = CfgBool(config, "chart.overview", true);
                }
                ScopeChart.IsOverviewVisible = OverviewCheck.IsChecked == true;
                if (config.ContainsKey("math.vdiv")) MathVdiv.Value = CfgDouble(config, "math.vdiv", 8);
                // R74 (C19): the versioned schema — .div first (the slider's
                // own divisions, a direct clamp, immune to the conversion's
                // denominator); the legacy volts path only when .div is
                // absent (a pre-R74 file), its V/div dependence documented —
                // a bare math.pos without math.vdiv divided by TODAY'S
                // V/div and could pin the slider to its rail.
                if (config.ContainsKey("math.pos.div")) MathPosition.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "math.pos.div", 0)));
                else if (config.ContainsKey("math.pos")) MathPosition.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "math.pos", 0) / MathVdivOf()));   // R268: volts -> div at the restored V/div (the legacy path)
                if (config.ContainsKey("math.xpos") && MathXPos != null) MathXPos.Value = Math.Max(-5, Math.Min(5, CfgDouble(config, "math.xpos", 0)));
            }
            if (config.ContainsKey("math.active") && CfgBool(config, "math.active", false))
            {
                OnMathApply(null, new RoutedEventArgs());   // re-arm the math channel
            }
            // R190 (the R187 debt ledger): the filter composer + the mask
            // panel. Order: the segments text FIRST (its TextChanged parses
            // and draws the overlay), then the channel and the action
            // checkboxes, the EVENT LOG next (a refusal is loud but never
            // kills the session), and the enable LAST — checking it fires
            // the full OnMaskChanged redraw path exactly once, with every
            // other piece already in place.
            if (config.ContainsKey("filter.preset"))
            {
                FilterPresetCombo.SelectedIndex = (int)CfgDouble(config, "filter.preset", 0);
            }
            if (config.ContainsKey("filter.param"))
            {
                FilterParamBox.Text = CfgString(config, "filter.param", "16");
            }
            if (config.ContainsKey("filter.channel"))
            {
                FilterChannelCombo.SelectedIndex = (int)CfgDouble(config, "filter.channel", 0);
            }
            if (config.ContainsKey("mask.segments"))
            {
                MaskSegmentsBox.Text = CfgString(config, "mask.segments", "");
            }
            if (config.ContainsKey("mask.channel"))
            {
                MaskChannelCombo.SelectedIndex = (int)CfgDouble(config, "mask.channel", 0);
            }
            if (config.ContainsKey("mask.stop"))
            {
                MaskActionStopCheck.IsChecked = CfgBool(config, "mask.stop", false);
            }
            if (config.ContainsKey("mask.save"))
            {
                MaskActionSaveCheck.IsChecked = CfgBool(config, "mask.save", false);
            }
            if (config.ContainsKey("mask.log"))
            {
                MaskActionLogCheck.IsChecked = CfgBool(config, "mask.log", true);
            }
            object maskEventRows;
            if (config.TryGetValue("mask.events", out maskEventRows) && maskEventRows != null)
            {
                try
                {
                    _maskEvents = MaskEventLog.FromConfigRows(maskEventRows);
                    UpdateMaskActionFeed();
                }
                catch (Exception ex)
                {
                    // The session itself is fine — the workbench already
                    // restored around it. The corrupt log is refused LOUDLY.
                    ConfigHint.Text = "Mask event log restore refused: " + ex.Message;
                }
            }
            if (config.ContainsKey("mask.enable"))
            {
                MaskCheck.IsChecked = CfgBool(config, "mask.enable", false);
            }
        }

        private static void SaveChannelConfig(Dictionary<string, object> config, int ch,
            CheckBox enable, Slider vdiv, Slider position)
        {
            // R253-c (the real-data law): only the REAL front-end controls
            // persist — enable, V/div, position. The generator fields
            // (shape/freq/amp/offset/duty/noise) are retired with the
            // synthetic sources themselves.
            string p = "ch" + ch.ToString(CultureInfo.InvariantCulture) + ".";
            config[p + "enable"] = enable.IsChecked == true;
            config[p + "vdiv"] = (int)Math.Round(vdiv.Value);
            config[p + "position"] = position.Value;
        }

        private static void RestoreChannelConfig(Dictionary<string, object> config, int ch,
            CheckBox enable, Slider vdiv, Slider position)
        {
            // R253-c (the real-data law): a pre-R253-c config's generator
            // keys (shape/freq/amp/...) are ignored silently — the live
            // board measures what it sees, and the view settings survive.
            string p = "ch" + ch.ToString(CultureInfo.InvariantCulture) + ".";
            if (!config.ContainsKey(p + "enable")) return;   // partial session: keep defaults
            enable.IsChecked = CfgBool(config, p + "enable", true);
            vdiv.Value = CfgDouble(config, p + "vdiv", 8);
            position.Value = CfgDouble(config, p + "position", 0);
        }

        private static double ParseScalar(string text)
        {
            double value;
            // R19/V2 S5-07: "NaN" parses as a double — it must land on the
            // same 0.0 the unparseable text gets, never in a session's
            // config (the save path round-trips whatever leaves here).
            if (!double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value)) return 0.0;
            return value;
        }

        private static int RestoreGlitchPolarityIndex(Dictionary<string, object> config)
        {
            if (config == null || CfgDouble(config, "trig.glitchdir.active", 0) != 1) return 2;
            double index = CfgDouble(config, "trig.glitchdir", 2);
            return index == 0 || index == 1 || index == 2 ? (int)index : 2;
        }

        private static double CfgDouble(Dictionary<string, object> config, string key, double fallback)
        {
            object value;
            if (!config.TryGetValue(key, out value) || value == null) return fallback;
            if (value is double) return (double)value;
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            if (value is string)
            {
                double parsed;
                if (double.TryParse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }

        private static bool CfgBool(Dictionary<string, object> config, string key, bool fallback)
        {
            object value;
            if (!config.TryGetValue(key, out value) || value == null) return fallback;
            if (value is bool) return (bool)value;
            return fallback;
        }

        private static string CfgString(Dictionary<string, object> config, string key, string fallback)
        {
            object value;
            if (!config.TryGetValue(key, out value)) return fallback;
            string text = value as string;
            return text ?? fallback;
        }

        private sealed class HistoryRow
        {
            public string Id { get; private set; }
            public string Time { get; private set; }
            public string Rate { get; private set; }
            public string Samples { get; private set; }
            public string Label { get; private set; }

            public HistoryRow(HistoryEntry entry)
            {
                Id = entry.Id.ToString(CultureInfo.InvariantCulture);
                Time = entry.CapturedUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                Rate = FormatFrequency(entry.SampleRateHz);
                Samples = entry.Channels[0].Length.ToString(CultureInfo.InvariantCulture) + " smp";
                Label = entry.Label;
            }
        }

        private bool TryBuildSources(out string error, bool forTriggered)
        {
            error = null;
            _runAcqCensusToken = "";   // R282am: no run, no law (set below once the gates pass)
            _startBusyRefusal = false;   // R100: no refusal yet — only the BUSY arm below arms it
            // R100 (his dead second Run — the first bench day the App could
            // run at all): this gate used to test _deviceTeardown IMMEDIATELY
            // after its OWN StopRunDevice (a few statements below) had
            // replaced the field with a task born incomplete BY CONSTRUCTION —
            // a self-referential race: the check runs at +delta, the newborn
            // chain completes at +eps, and on his box every post-stop press
            // had delta < eps (the pool was busy closing the real chain), so
            // every Run after the first refused with "still closing the
            // board" while the board was already closed. THE LAW: the gate
            // tests the chain that OWNED the board before this call chained
            // a new one — the fresh chain only when a live device was
            // detached INTO it (a mid-run rebuild: the newborn is then the
            // board's real closer). The DOOM oracle (the fault verdict) is
            // read BEFORE the spawn too: a post-spawn read would always see
            // the newborn, unflagged for its 8 s previous-stage bound, and a
            // fault hold would re-queue on its own doomed newborns forever;
            // an OLDER chain's park dooms every chain behind it, so the
            // pre-spawn read is conservative and race-free.
            Enf.OcsFFT.Core.Streams.TeardownChain boardChain = _teardownChain;   // R100: the doom oracle, read pre-spawn
            Task boardCloser = _deviceTeardown;   // R100: the closer that owns the board RIGHT NOW
            bool liveDevice = _runDevice != null;   // R100: a rebuild with the device still attached
            StopRunDevice();   // R115: a rebuild closes the previous run's device (the fresh chain rides AFTER boardCloser)
            Task gate = liveDevice ? _deviceTeardown : boardCloser;   // R100: never the task this very call just born incomplete
            if (gate != null && !gate.IsCompleted)
            {
                // R62 (S5-09 — the last UI freeze): the 1.5 s Wait is GONE
                // (history: R255-b moved the teardown off the UI thread but
                // kept a bounded wait; R282 cut it 3 s -> 1.5 s with an
                // honest fast-fail). Both callers are UI-thread button
                // paths — the honest shape is the file's own R282l law:
                // refuse NOW, zero wait, and let the caller defer the
                // start to the teardown's completion off the UI thread
                // (DeferStartIfTeardownBusy, ticket-guarded; R100: the
                // caller RE-ASKS it on this BUSY refusal, so the promise
                // "restarts itself the moment it is free" keeps itself).
                // The FAULTED chain never defers — its borrower must exit
                // first — so it keeps its own honest reason here, read
                // from the PRE-SPAWN oracle above.
                bool doomed = boardChain != null && boardChain.FaultedStopping;
                _startBusyRefusal = !doomed;   // R100: only the BUSY verdict re-asks the defer law
                error = doomed
                    ? "The previous session's stop is FAULTED (stuck at '" + boardChain.FaultStage
                        + "') — new runs are held until its borrower actually exits (named in the log)."
                    : "The previous session is still closing the board (one session at a time) — the run restarts itself the moment it is free.";
                return false;
            }
            _enabledCount = 0;
            double fs = SelectedSampleRate();
            // GPT-F05: the run's provenance facts start here — the
            // requested rate is the app's own ask (pre-transfer, pre-
            // acquire-mode), and the wire family defaults to none (a
            // local-synthetic run); the board branch below overwrites
            // both from the ECHO.
            _runRequestedHz = fs;
            _runXferFamily = Enf.OcsFFT.Core.Signals.WireFamily.None;
            _runXferK = 1;
            // R270 (his low-rate demand — REOPENED: «فرکانس‌های پایین که
            // اجازه نمی‌ده sample rate بگیرم … من نیاز دارم از فرکانس 1
            // هرتز تا n به علاوه 1 دقت داشته باشم»): the R269 refusal
            // told the truth but took the tool away. The board's floor is
            // hardware (3.7 kS/s), and a REAL-BOARD instrument never
            // fabricates samples — but it can DECIMATE them: below the
            // floor the board runs AT the floor and the scope averages
            // every D samples into one (the classic Hi-Res timebase —
            // real samples, an honest effective rate, and the averaging
            // is a free anti-alias filter plus a sqrt(D) noise cut).
            // TRIGGERED mode still refuses: its pre/post window counts
            // live on the RAW grid and decimation would change their
            // meaning mid-flight.
            _decimFactor = 1;
            if (fs < 3700.0)
            {
                if (forTriggered)
                {
                    error = "Triggered mode needs the board's RAW grid — the dial is at "
                        + FormatRate(fs) + "S/s, below the board's 3.7 kS/s floor. "
                        + "ROLLING mode decimates honestly instead (the board at 3.7 kS/s, averaged down to your rate) "
                        + "— switch to Rolling for low-frequency work, or turn the DECADE stair up.";
                    return false;
                }
                _decimFactor = (int)Math.Ceiling(3700.0 / fs);
                fs = 3700.0;   // the BOARD's request; the effective rate is set below
            }
            else if (fs > 2000000.0)
            {
                error = "The ENF board's honest sample-rate window is 3.7 kS/s .. 2.0 MS/s — the dial is at "
                    + FormatRate(fs) + "S/s. Turn the DECADE stair down and Run.";
                return false;
            }
            else if (fs > AdcSampleTimeTable.MaxRateHz(AdcSampleTimeX10(), AdcResolutionBits()))
            {
                // R278 (his sample-time order — the smart rate coupling):
                // a pace the chosen sampling window cannot keep would ask
                // the ADC for a conversion while the previous one still
                // runs; the engine refuses to arm (the port's own ceiling
                // law) — this refusal names the numbers and the fix BEFORE
                // the board is touched.
                int smpX10 = AdcSampleTimeX10();
                int bits = AdcResolutionBits();
                double ceiling = AdcSampleTimeTable.MaxRateHz(smpX10, bits);
                int fits = 0;
                for (int r = 0; r < AdcSampleTimeTable.CyclesX10.Length; r++)
                {
                    if (AdcSampleTimeTable.MaxRateHz(AdcSampleTimeTable.CyclesX10[r], bits) >= fs)
                    {
                        fits = AdcSampleTimeTable.CyclesX10[r];
                        break;
                    }
                }
                error = "Sample-time coupling: the dial is at " + FormatRate(fs)
                    + "S/s but the " + AdcSampleTimeTable.Label(smpX10)
                    + " sampling window tops out at " + FormatRate(ceiling)
                    + "S/s at " + bits.ToString(CultureInfo.InvariantCulture)
                    + " bit (the 36 MHz kernel's own law: t_conv = t_sample + N/2 + 0.5). "
                    + (fits > 0
                        ? "Set SMP to " + AdcSampleTimeTable.Label(fits) + " or shorter, or turn the rate down."
                        : "Turn the rate down — no rung of the ladder paces this rate at this resolution.");
                return false;
            }

            // R253-c (the real-data law, ENF's decision 2026-10-01): the
            // scope is a REAL-DATA instrument. Every enabled channel is
            // served by the REAL ENF board through the official device
            // border (the same-name law: scope CHn -> board CHn) — the
            // synthetic generators (sine/square/noise/DC/serial taps/PAL
            // demo) and the local simulation backend are RETIRED from this
            // window, UI and code both: no path here may fabricate samples
            // anymore. Loaded .enfcap captures (real recorded data) still
            // replay honestly.
            var enfChannels = new List<int>();

            for (int ch = 0; ch < _sources.Length; ch++)
            {
                _sources[ch] = null;
                if (_enable[ch].IsChecked != true) continue;
                string name = ChannelCatalog.AnalogInputName(ch);

                // R253-c: no shape dispatch, no fabricated sources — the
                // channel list IS the board channel list (wiring below).
                enfChannels.Add(ch);
                _enabledCount++;
            }

            if (_enabledCount == 0)
            {
                error = "Enable at least one channel.";
                return false;
            }

            double boardEffGrid = double.NaN;   // R282: the ENF session's effective grid (the echo's word)
            if (enfChannels.Count > 0)
            {
                // R251r (the honest refusal — the sender ceiling): refuse a
                // stream the board's own TX queue cannot ship, BEFORE any
                // hardware is touched. Two board rounds proved the boundary
                // with the board's own finals: at 3 x 1 MS/s it produced
                // everything and DROPPED at the source (2,897,827 then
                // 6,910,845 — its sender tops out ~2.4M samples/s), while
                // 2 x 1 MS/s and 3 x 500 kS/s shipped produced = sent. The
                // law lives in Transport (EnfStreamLimits) and is self-tested
                // there; this is the same acquisition-policy seam every live
                // source passes — a refusal names the limit and the rung
                // that lifts it, instead of a session the finals would
                // convict only at Stop.
                // R282 (his transfer order): the sender ceiling now buys
                // WIRE values — the transfer family is the rung that lifts
                // a stream the RAW ceiling refuses, BEFORE any hardware is
                // touched (the same honest-refusal seam).
                byte xferMode = SelectedTransferMode();
                // R282b (his bench: «برنامه اجرا نمیشه»): the K combo's
                // rungs start at ÷2 — its index 0 is NOT "no K". With XFER
                // on RAW the disabled combo still read ÷2, the law saw
                // RAW-with-K and refused EVERY default run. K is 1 by law
                // on RAW (the firmware forces it, the SET omits the tag).
                ushort xferK = xferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw
                    ? (ushort)1 : SelectedTransferK();
                if (!Enf.OcsFFT.Transport.EnfStreamLimits.TotalStreamRateFits(
                        fs, enfChannels.Count, xferMode, xferK))
                {
                    double wireRate = Enf.OcsFFT.Transport.EnfStreamLimits.WireValuesPerSecond(
                        fs, enfChannels.Count, xferMode, xferK);
                    error = "ENF board: " + enfChannels.Count.ToString(CultureInfo.InvariantCulture)
                        + " channel(s) at "
                        + FormatRate(fs) + "S/s in "
                        + Enf.OcsFFT.Transport.EnfDevice.TransferModeText(xferMode)
                        + (xferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw ? ""
                            : " \u00f7" + xferK.ToString(CultureInfo.InvariantCulture))
                        + " = " + FormatRate(wireRate) + "S/s of wire values — above the board's own sender ceiling ("
                        + FormatRate(Enf.OcsFFT.Transport.EnfStreamLimits.MaxTotalStreamSamplesPerSecond)
                        + "S/s; its finals dropped 2.9M then 6.9M samples at the source at 3 x 1 MS/s). "
                        + (xferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw
                            ? (enfChannels.Count == 2
                                  ? "Drop to 1 channel or a lower rate rung, or lift it with the transfer family: "
                                  : "Drop to fewer channels or a lower rate rung, or lift it with the transfer family: ")
                              + "XFER MINMAX \u00f74 packs 4 samples per window and keeps every peak at a quarter of the wire."
                            : "Raise K on the acquisition row — the wire shrinks 1/K.");
                    return false;
                }
                // R282am: freeze the run's acquisition law for the census
                // (bits / sampling window / transfer — the three knobs his
                // >1 MS/s bench twisted with no trace in the log).
                _runAcqCensusToken = " adc="
                    + AdcResolutionBits().ToString(CultureInfo.InvariantCulture) + "b/"
                    + (AdcSampleTimeX10() / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "c/"
                    + Enf.OcsFFT.Transport.EnfDevice.TransferModeText(xferMode)
                    + (xferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw
                        ? "" : " \u00f7" + xferK.ToString(CultureInfo.InvariantCulture));
                // R248 (phase 3) / R251: the REAL board on the same official
                // device border the simulation rides — EnfDevice over the
                // two planes (serial commands out, UDP everything back),
                // the REAL capabilities from GET_INFO, the SAME policy
                // seam (AcquisitionPolicy) as every live source, and one
                // live-stream tap per channel feeding its trace. The link
                // parameters come from the config file (config-first:
                // enf_board.port / baud_rate / udp_listen_port /
                // vref_volts). The channel mapping is the SAME-NAME law:
                // scope CHn -> board CHn; the request carries exactly the
                // mapped channels (the R250 mask law — the board packs
                // what was asked, nothing more).
                var app = (App)Application.Current;
                EnfBoardSettings link = app != null && app.Config != null
                    ? app.Config.EnfBoard
                    : new EnfBoardSettings();
                if (string.IsNullOrWhiteSpace(link.Port))
                {
                    error = "ENF board: no COM port configured (settings: enf_board.port).";
                    return false;
                }
                Enf.OcsFFT.Transport.EnfDevice board = null;
                try
                {
                    // R152: the board connection belongs to the APP
                    // (BoardSession), not to this run — a run BORROWS the
                    // one session device (the Digital Output rack opens
                    // it too, scope or no scope). The bench's opening law
                    // still rides the first open (leftover session idled
                    // by blind STOP, SET_NET aims the stream, PING ->
                    // GET_INFO); an already-open session is simply
                    // handed over — no re-Open, no wire disturbance.
                    // A silent board throws here — no hang — and the
                    // checklist below names every wire that can break.
                    try
                    {
                        board = Enf.OcsFFT.App.Services.BoardSession.EnsureOpen(link);
                    }
                    catch (Exception ex)
                    {
                        // R282i (his security verdict — «فایروال ویندوز من
                        // چند روز خاموشه این اصلاً قابل قبول نیست»): the
                        // firewall is no longer the user's problem to
                        // disable. When the open fails AND the firewall
                        // policy shows NO inbound rule for our UDP port,
                        // offer to add it RIGHT HERE — one UAC confirmation,
                        // the app relaunches itself elevated, adds the rule
                        // and exits; the firewall stays ON.
                        bool? ruleMissing = Enf.OcsFFT.App.Services.FirewallGate
                            .UdpInboundAllowed(link.UdpListenPort);
                        if (ruleMissing == false
                            && MessageBox.Show(
                                "The ENF board link failed, and the Windows Firewall has "
                                + "no inbound rule for UDP "
                                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture)
                                + ".\n\nAdd the rule now? (one Windows UAC confirmation — "
                                + "the firewall stays ON)",
                                "ENF OcsFFT — firewall rule",
                                MessageBoxButton.YesNo, MessageBoxImage.Question)
                            == MessageBoxResult.Yes)
                        {
                            if (!Enf.OcsFFT.App.Services.FirewallGate
                                .LaunchElevatedRuleAdd(link.UdpListenPort, link.SourceIp))   // R86: the rule carries the board's address
                            {
                                ConfigHint.Text = "The firewall elevation was declined — "
                                    + "the rule was not added.";
                            }
                            else
                            {
                                ConfigHint.Text = "Firewall rule requested — after the UAC "
                                    + "confirmation, turn the firewall back ON if it was off, "
                                    + "then press Run again.";
                            }
                        }
                        throw new InvalidOperationException(
                            "open failed (" + ex.Message + "). The link checklist: "
                            + "(1) the board is powered with Ethernet to this PC "
                            + "(device 192.168.137.2 -> PC " + link.DestIp
                            + "; 'ipconfig' must show " + link.DestIp
                            + " on that adapter), (2) the Windows Firewall allows "
                            + "this app inbound UDP "
                            + link.UdpListenPort.ToString(CultureInfo.InvariantCulture)
                            + " (the app can add this rule itself — run again and accept "
                            + "the UAC prompt when offered), (3) nothing else holds "
                            + link.Port + " or UDP "
                            + link.UdpListenPort.ToString(CultureInfo.InvariantCulture)
                            + " (close terminals and captures).", ex);
                    }
                    DeviceCapabilities caps = board.Capabilities;
                    if (caps == null || caps.Channels.Count == 0)
                    {
                        error = "ENF board: the board reported no channels.";
                    }
                    else
                    {
                        // The same-name mapping, against the board's REAL
                        // capabilities (device truth first): every ENF-enabled
                        // scope channel must find a same-named board channel.
                        var boardChannels = new List<DeviceChannel>();
                        var boardIds = new List<string>();
                        foreach (DeviceChannel channel in caps.Channels)
                        {
                            boardIds.Add(channel.Id);
                        }
                        foreach (int scopeCh in enfChannels)
                        {
                            string id = ChannelCatalog.AnalogInputName(scopeCh);
                            DeviceChannel boardChannel = caps.FindChannel(id);
                            if (boardChannel == null)
                            {
                                error = "ENF board: no board channel '" + id
                                    + "' (the board acquires "
                                    + string.Join(", ", boardIds.ToArray())
                                    + ").";
                                break;
                            }
                            boardChannels.Add(boardChannel);
                        }
                        if (error == null)
                        {
                            var request = new AcquisitionRequest
                            {
                                SampleRateHz = fs,
                                ResolutionBits = AdcResolutionBits(),   // R264: the full chain — the SET's TagResolution -> the real ADC register
                                SampleTimeCyclesX10 = AdcSampleTimeX10()   // R278: TagSampleTime -> the real SMPR register (an old flash skips it)
                            };
                            foreach (DeviceChannel boardChannel in boardChannels)
                            {
                                request.Channels.Add(
                                    new ChannelRequest { ChannelId = boardChannel.Id });
                            }
                            // The same acquisition-policy seam as the local
                            // simulation (R115) — a refusal names the exact
                            // limit and the feature that lifts it.
                            PolicyDecision decision = AcquisitionPolicy.Check(
                                LicenseManager.CurrentEdition, caps, request);
                            if (!decision.Allowed)
                            {
                                error = "ENF board: " + decision.Reason;
                            }
                            else
                            {
                                // R282 (his transfer order): the wire's
                                // family rides the SET — the echo verifies
                                // BOTH the mode and K, and the board's own
                                // effective rate becomes the app's grid.
                                board.IndependentAdcTimers = _expertIndependentAdcTimers;
                                board.Configure(request, xferMode, xferK);
                                // GPT-F05: the wire facts come from the
                                // ECHO (board.TransferMode/DecimK are the
                                // board's own verified word, never the UI
                                // combo that only REQUESTED them) — the
                                // tap's provenance rides the echoed truth.
                                _runXferFamily = MapWireFamily(board.TransferMode);
                                _runXferK = board.DecimK;
                                boardEffGrid = board.EffectiveSampleRateHz;
                                if (board.SampleTimeNotEchoed)
                                {
                                    // R278: the flash predates the control — it
                                    // SKIPPED the tag and samples at its
                                    // hardcoded 8.5 cycles. Say so; the run is
                                    // otherwise honest.
                                    ConfigHint.Text = "SMP " + AdcSampleTimeTable.Label(AdcSampleTimeX10())
                                        + " NOT applied — the board's flash predates the sample-time control "
                                        + "(it samples at its fixed 8.5 c). Reflash with this repo's firmware to arm the ladder.";
                                }
                                else if (_expertIndependentAdcTimers && !board.LastAdcPacingEchoed)
                                {
                                    ConfigHint.Text = "Expert Per-ADC Timers requested, but board firmware predates TLV 0x52 — reflash R185+ firmware to confirm ADC pacing echo.";
                                }
                                // Install EVERY channel listener before START.
                                // START may publish the buffered prefix while it
                                // returns, and even the receive pump can run before
                                // the next UI instruction. Creating taps afterwards
                                // silently lost that prefix from Scope/measurement.
                                bool packedRawRequested = PackedRawCheck != null && PackedRawCheck.IsChecked == true;
                                var startingTaps = new List<DeviceStreamSource>();
                                bool started = false;
                                try
                                {
                                    for (int k = 0; k < boardChannels.Count; k++)
                                    {
                                        startingTaps.Add(new DeviceStreamSource(board,
                                            boardChannels[k].Id, boardEffGrid,
                                            DeviceStreamSource.DefaultCapacity));
                                    }
                                    DeviceStreamSource[] frozenTaps = startingTaps.ToArray();
                                    board.Start(packedRawRequested);
                                    started = true;
                                    OnPackedWireSelected(board.PackedRawActive, packedRawRequested);
                                    _runDeviceTaps.AddRange(startingTaps);
                                    for (int k = 0; k < startingTaps.Count; k++)
                                        _sources[enfChannels[k]] = startingTaps[k];
                                    _runDeviceTapsFrozen = frozenTaps;
                                    _runDevice = board;
                                    startingTaps.Clear(); // ownership passed to the run
                                    board = null;   // BoardSession still owns the device
                                }
                                finally
                                {
                                    if (startingTaps.Count > 0)
                                    {
                                        // Construction, START or publication failed.
                                        // Roll back subscribers and any partial mapping;
                                        // if START returned, also stop the orphan run.
                                        if (started)
                                        {
                                            try { board.Stop(); }
                                            catch (Exception ex) { Log.Warn("Failed to stop incomplete Scope start: " + ex.Message); }
                                        }
                                        foreach (DeviceStreamSource tap in startingTaps)
                                        {
                                            _runDeviceTaps.Remove(tap);
                                            for (int i = 0; i < _sources.Length; i++)
                                                if (object.ReferenceEquals(_sources[i], tap)) _sources[i] = null;
                                            tap.Dispose();
                                        }
                                        _runDeviceTapsFrozen = _runDeviceTaps.ToArray();
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = "ENF board: " + ex.Message;
                    Log.Warn(error);   // the ConfigHint is small — the log carries it too
                }
                finally
                {
                    // R152: nothing to release — the board belongs to
                    // BoardSession whether this run took it or not. A
                    // session opened by a failed run-start stays open
                    // (idle) for the Digital Output rack; the app's
                    // exit performs the one close.
                }
                if (error != null) return false;
            }

            // R270/R282: the EFFECTIVE rate — one honest grid for the
            // display, the meters, the FFT, the recorder and the tap
            // header. An ENF session carries the board's OWN effective rate
            // (the transfer family's K, MINMAX's doubling); the low-rate
            // path then composes its averaging on top. Never the raw clock.
            if (!double.IsNaN(boardEffGrid))
            {
                _activeSampleRate = _decimFactor > 1 ? boardEffGrid / _decimFactor : boardEffGrid;
            }
            else
            {
                _activeSampleRate = _decimFactor > 1 ? 3700.0 / _decimFactor : fs;
            }
            // R282as (the debuggers' verdict, agent B F-01 + the wire-clock
            // unit audit): the decimator is STATEFUL now — its carry and its
            // output clock start clean at every run, and the measurement
            // stream's own rate re-arms from this run's first chunk.
            _acqRateHz = 0;
            if (_decimators != null)
            {
                for (int dch = 0; dch < _decimators.Length; dch++)
                {
                    if (_decimators[dch] != null) _decimators[dch].Reset();
                }
            }
            return true;
        }

        /// <summary>R282as (his bench verdict, the exactly-2x round): the
        /// ACQUIRED stream's own rate — the mode's output-per-raw ratio
        /// on the effective grid. HighRes halves (one point per pair);
        /// PeakDetect and Envelope keep the FULL rate (two points per
        /// pair, the count preserved); Average keeps it.</summary>
        private double AcquiredRateHz(double gridRateHz)
        {
            return _acquireMode == AcquireMode.HighRes ? gridRateHz * 0.5 : gridRateHz;
        }

        // ---- GPT-F05 (the external audit's provenance item): the run's
        // wire facts, captured from the ECHO at configure time — the
        // transfer family cannot change mid-run (it rides the configure;
        // a combo turned mid-run queues for the NEXT run, the R282j
        // law), so these three fields are the run's own truth. The
        // provenance built from them is what the analyzers' ONE policy
        // (SpectrumEligibility) reads: a stream that is not a raw
        // waveform may be DRAWN as a named visualization, but its
        // THD/SINAD/ENOB are barred — an aggregate fed to the FFT as a
        // raw waveform was the report's own catch.
        private Enf.OcsFFT.Core.Signals.WireFamily _runXferFamily =
            Enf.OcsFFT.Core.Signals.WireFamily.None;
        private int _runXferK = 1;
        private double _runRequestedHz;
        // Separate keys per worker: a slow retiree must not overwrite a new
        // worker's announcement cache, even if its thread failed to join.
        private sealed class DrainTapContext
        {
            public readonly ScopeTapProducer Producer;
            public AcquireMode ProvAcq = (AcquireMode)(-1);
            public int ProvDecim = -1;
            public double ProvRate = -1.0;
            public int ProvDepth = -1;
            public DrainTapContext(ScopeTapProducer producer) { Producer = producer; }
        }

        /// <summary>The ONE mapping from the protocol's wire constants to
        /// Core's own family — the only place the two meet (Core never
        /// references Transport; a protocol change shows up here or
        /// nowhere).</summary>
        private static Enf.OcsFFT.Core.Signals.WireFamily MapWireFamily(byte transferMode)
        {
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw)
                return Enf.OcsFFT.Core.Signals.WireFamily.Raw;
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmMinmax)
                return Enf.OcsFFT.Core.Signals.WireFamily.MinMax;
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmAvg)
                return Enf.OcsFFT.Core.Signals.WireFamily.Average;
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmSkip)
                return Enf.OcsFFT.Core.Signals.WireFamily.Skip;
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRms)
                return Enf.OcsFFT.Core.Signals.WireFamily.Rms;
            if (transferMode == Enf.OcsFFT.Transport.EnfProtocol.TmSum)
                return Enf.OcsFFT.Core.Signals.WireFamily.Sum;
            return Enf.OcsFFT.Core.Signals.WireFamily.None;
        }

        /// <summary>GPT-F05: composes the tap's provenance from the
        /// run's echoed wire facts + the regime's own processing facts.
        /// The acquire mode and decim factor are the CALLER'S (the
        /// rolling run start passes the UI state; the triggered run
        /// start passes Sample/1 — its windows feed RAW; the drain's
        /// tick head passes its frozen SNAPSHOT, never the live UI
        /// fields). The hub stamps the RunId; guarded announcements also
        /// verify the producer lease, so an old worker cannot restamp itself
        /// as the successor merely by observing its header.</summary>
        private Enf.OcsFFT.Core.Signals.AcquisitionProvenance BuildTapProvenance(
            double effectiveHz, AcquireMode mode, int decimFactor,
            int? frozenDepth = null, int? knownResolutionBits = null)
        {
            int depth = (mode == AcquireMode.Average || mode == AcquireMode.Envelope)
                ? (frozenDepth.HasValue ? frozenDepth.Value : _avgCount) : 0;
            int bits = knownResolutionBits.HasValue ? knownResolutionBits.Value : AdcResolutionBits();
            return new Enf.OcsFFT.Core.Signals.AcquisitionProvenance(
                0,
                _runRequestedHz > 0 ? _runRequestedHz : effectiveHz,
                effectiveHz,
                _runXferFamily,
                _runXferK,
                mode,
                bits,
                decimFactor,
                depth);
        }

        /// <summary>R282as: the tap header carries the ACQUIRED stream's
        /// rate — the FFT/suite analyze the chunks the scope actually
        /// feeds them, and a halved stream stamped at the grid rate read
        /// every tone exactly 2x (his 50 Hz read 100 Hz in the pane).
        /// Atomic swap (the SetResolution pattern); the analyzers read it
        /// on their next frame.</summary>
        private void AnnounceAcquiredRate(double rateHz, ScopeTapProducer producer)
        {
            if (rateHz <= 0 || double.IsNaN(rateHz) || double.IsInfinity(rateHz)) return;
            // The hub skips a same-rate allocation, and rechecks ownership on
            // every CAS retry. No shared last-rate cache survives a restart.
            ScopeTapHub.TrySetStreamRate(producer, rateHz);
        }

        /// <summary>R282as: the meters' honest clock — the measurement
        /// stream's own rate when the rolling drain has spoken (HighRes
        /// halves it; PeakDetect/Envelope keep the full rate), the run's
        /// grid rate otherwise (triggered windows ride the RAW grid).</summary>
        /// <summary>R27/V2 S6-01: the one-line holes readout for an
        /// opened recording — the count, the exact missing total (every
        /// hole the stream reported, the writer's cap included), and the
        /// truncation named when the ledger is incomplete. Empty only when
        /// no loss is reported; that is not proof of physical continuity.</summary>
        private static string RecordingHolesSentence(CaptureGap[] gaps, long totalMissing, bool truncated)
        {
            if (gaps == null || gaps.Length == 0)
            {
                if (!truncated && totalMissing == 0) return "";
                return " Gap ledger incomplete — " + totalMissing.ToString("N0", CultureInfo.InvariantCulture)
                    + (totalMissing == 1 ? " sample" : " samples")
                    + " reported missing; no gap positions retained" + (truncated ? "; ledger truncated." : ".");
            }
            string sentence = " Recorded with "
                + gaps.Length.ToString("N0", CultureInfo.InvariantCulture)
                + (truncated ? "+" : "")
                + " hole" + (gaps.Length == 1 && !truncated ? "" : "s") + " — "
                + totalMissing.ToString("N0", CultureInfo.InvariantCulture)
                + " sample" + (totalMissing == 1 ? "" : "s") + " missing (marked in the header";
            if (truncated)
            {
                sentence += "; first " + gaps.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " marked, ledger truncated, totals exact";
            }
            return sentence + ").";
        }

        private double MeasurementRateHz()
        {
            // R282at part B: while the rolling drain is LIVE its rate is
            // the block's (the worker's own write — a plain field would be
            // a torn double); the triggered/AUTO paths keep the field, and
            // a stopped run keeps the field copy Stop took from the block.
            if (_running && !_triggerMode && _drainWorker != null)
            {
                double live = _drainStatsPublished.AcqRateHz;
                if (live > 0) return live;
            }
            return _acqRateHz > 0 ? _acqRateHz : _activeSampleRate;
        }

        /// <summary>R282as (the debuggers' verdict, agent B F-01 + the
        /// wire-clock unit audit): the LOSSLESS low-rate decimator. The
        /// old static AverageDecimate had two diseases the bench never
        /// caught (no decimation line exists in any bench log): (1) a
        /// chunk shorter than D returned the RAW samples while the app
        /// stamped them at 3700/D — at the dial's floor a 50 Hz tone read
        /// 0.0135 Hz on screen (a x3700 stretch); (2) the tail
        /// (len mod D) was silently discarded — up to 48.4% of every pull
        /// in the 33..64 band. THE LAW: the carry holds the partial group
        /// across pulls (a running sum, NEVER a raw passthrough), so the
        /// output stream is EXACTLY boardEffGrid/D — real samples, every
        /// raw sample counted, nothing dropped. The wire feed lands the
        /// decimated stream on the DEVICE's own index divided by D (the
        /// output clock without a second counter — one clock, the
        /// device's).</summary>
        private sealed class AveragingDecimator
        {
            private double _carrySum;   // the partial group's running sum
            private int _carryCount;    // raw samples held (< factor)

            public void Reset()
            {
                _carrySum = 0;
                _carryCount = 0;
            }

            /// <summary>The hole carry-law: the pull ended at a wire hole —
            /// the partial group is HONESTLY dropped (averaging across a
            /// hole would fabricate a sample); the clock stays monotonic,
            /// exactly like the raw wire's own holes.</summary>
            public void ClearCarry()
            {
                _carrySum = 0;
                _carryCount = 0;
            }

            /// <summary>Average every D raw samples into one effective
            /// sample, carrying the partial group across calls. Bit-
            /// identical to the old whole-chunk averaging on aligned
            /// input (the same sum order); lossless where the old code
            /// discarded or lied.</summary>
            public double[] Process(double[] chunk, int factor)
            {
                if (factor <= 1 || chunk == null || chunk.Length == 0) return chunk;
                int outLen = (_carryCount + chunk.Length) / factor;
                var result = new double[outLen];
                int ri = 0;
                double sum = _carrySum;
                int count = _carryCount;
                for (int i = 0; i < chunk.Length; i++)
                {
                    sum += chunk[i];
                    count++;
                    if (count == factor)
                    {
                        result[ri++] = sum / factor;
                        sum = 0;
                        count = 0;
                    }
                }
                _carrySum = sum;
                _carryCount = count;
                return result;
            }
        }

        /// <summary>R251m (the stall wall): wrap every device tap of the
        /// rolling run in a staging ring fed by the pump thread, and swap
        /// the tick's sources to the wrappers. From here on the border
        /// ring is drained by a thread that never renders — a UI freeze of
        /// any length only deepens the staging backlog (1M samples per
        /// channel; the R251-l cap-30 arm proved ~500 ms freezes can
        /// cluster every ~1.8 s, and the 262k ring bled 2.4M samples
        /// repaying between them; the wall holds ten seconds at
        /// 100 kS/s). ROLLING ONLY — the triggered collector already
        /// drains on its own background task, and its loop's
        /// "source exhausted" semantics must not meet a pump cadence.</summary>
        private void AttachPump()
        {
            DetachPump();   // idempotent — a previous run's pump never survives a rebuild
            if (_runDeviceTaps.Count == 0) return;   // synthetic/serial sources: no border ring at risk
            StreamPump pump = new StreamPump("ENF stream pump");
            // R32/V2 S2-03: the stage-fault news reaches the UI — the pump
            // disarms the faulted stage and keeps the others alive (the
            // isolation law), but the user must HEAR which display froze
            // and why: one hint line (the hint law); the log already
            // carries the exception itself.
            pump.StageFaulted += delegate(PumpedSampleSource faultedStage, Exception stageFault)
            {
                string faultChannel = faultedStage != null && faultedStage.ChannelId != null
                    ? faultedStage.ChannelId : "?";
                string faultKind = stageFault != null ? stageFault.GetType().Name : "?";
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    ConfigHint.Text = faultChannel + ": the stream stage faulted (" + faultKind
                        + ") — its display froze, the other channels still run; restart the run to recover it.";
                }));
            };
            int wrapped = 0;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                DeviceStreamSource tap = _sources[ch] as DeviceStreamSource;
                if (tap == null) continue;
                PumpedSampleSource stage = new PumpedSampleSource(tap,
                    PumpedSampleSource.DefaultStagingCapacity);
                _sources[ch] = stage;
                _runPumpStages.Add(stage);
            _runPumpStagesFrozen = _runPumpStages.ToArray();   // R282at: publish the immutable copy
                pump.Add(stage);
                wrapped++;
            }
            if (wrapped == 0) return;
            _runPump = pump;
            pump.Start();
            Log.Info("Stream pump — engaged: " + wrapped.ToString(CultureInfo.InvariantCulture)
                + " channel(s), staging "
                + (PumpedSampleSource.DefaultStagingCapacity / 1024).ToString(CultureInfo.InvariantCulture)
                + "k samples/ch ahead of the UI thread (R251m).");
        }

        /// <summary>R251m: stop the pump thread and account the staging
        /// honestly. The pump stops BEFORE the taps close (a pump pass
        /// racing a disposed border would pull into a closed tap); the
        /// staging's undrained remainder is logged (it is discarded with
        /// the run, exactly as the tap's own remainder always was — but
        /// now it is NAMED). Returns the staging overflow drops, folded by
        /// the caller into the run account: a drop anywhere in the chain
        /// is a drop of the run.</summary>
        private long DetachPump()
        {
            StreamPump pump = _runPump;
            _runPump = null;
            if (pump != null)
            {
                pump.Dispose();
            }
            long moved = 0, staged = 0, dropped = 0;
            foreach (PumpedSampleSource stage in _runPumpStages)
            {
                moved += stage.PumpedSamples;
                staged += stage.BufferedCount;
                dropped += stage.OverflowDroppedSamples;
                stage.Dispose();
            }
            if (_runPumpStages.Count > 0)
            {
                Log.Info("Stream pump — stopped: moved "
                    + moved.ToString("#,0", CultureInfo.InvariantCulture)
                    + " sample(s), " + staged.ToString("#,0", CultureInfo.InvariantCulture)
                    + " staged undrained, "
                    + dropped.ToString("#,0", CultureInfo.InvariantCulture)
                    + " overflow-dropped.");
            }
            _runPumpStages.Clear();
            _runPumpStagesFrozen = new PumpedSampleSource[0];   // R282at: the frozen copy retires with the list
            return dropped;
        }

        /// <summary>R115: close the run's device border and release the taps.
        /// Returns a one-line honesty account when anything was lost ("" when
        /// clean or no device ran) — losses are never silent.
        /// R255-b (the stop-path freeze law): everything WIRE — device.Stop
        /// (a STOP roundtrip, up to 5 retries / 2.65 s worst case), the ENF
        /// finals read, Close and Dispose — moved to a background task
        /// (TeardownDevice below); this method now only detaches the pump,
        /// harvests the tap counters and returns. The UI thread stays free;
        /// the board's wire verdict lands in the log from the teardown task
        /// exactly as before, and a wire loss surfaces in the hint.</summary>
        private string StopRunDevice()
        {
            // R257: the tap hub's run ends with the device — the analyzer
            // windows see Running=false (their live loops stop asking),
            // but the rings KEEP the last block (analyzable after Stop —
            // the next RunStarted clears them).
            ScopeTapHub.TryRunStopped(_tapProducer);
            // R152: the board handle OUTLIVES the run now (BoardSession
            // owns it; nothing is torn down but the stream). The parity
            // panel and the Digital Output rack keep their ctl plane —
            // LiveBoard clears only at BoardSession.Shutdown (app exit).

            // E-1 (the audit's F-01, the report's lifecycle order): the
            // pump/stages/taps are FROZEN here but NOT disposed. Two
            // reasons: (1) StreamPump.Dispose joins its thread for up to
            // 2 s — running it on the UI was a hidden freeze the R255-b
            // law bans; (2) the drain's LAST in-flight tick may still be
            // pulling — disposal now rides the background teardown AFTER
            // the drain join (retire the drain, then the pump, then the
            // stages, then the taps, then the device). The counters are
            // pure gated reads — safe to harvest on the UI.
            StreamPump pump = _runPump;
            _runPump = null;
            PumpedSampleSource[] stages = _runPumpStages.ToArray();
            _runPumpStages.Clear();
            _runPumpStagesFrozen = new PumpedSampleSource[0];   // the frozen copy retires with the list (volatile — the worker's last tick sees the old array or nothing, never a torn read)
            long pumpMoved = 0, pumpStaged = 0, stagingDropped = 0;
            foreach (PumpedSampleSource stage in stages)
            {
                pumpMoved += stage.PumpedSamples;
                pumpStaged += stage.BufferedCount;
                stagingDropped += stage.OverflowDroppedSamples;
            }
            if (stages.Length > 0)
            {
                Log.Info("Stream pump — detached: moved "
                    + pumpMoved.ToString("#,0", CultureInfo.InvariantCulture)
                    + " sample(s), " + pumpStaged.ToString("#,0", CultureInfo.InvariantCulture)
                    + " staged undrained, "
                    + stagingDropped.ToString("#,0", CultureInfo.InvariantCulture)
                    + " overflow-dropped (disposal rides the device teardown).");
            }
            // GPT-F06: the teardown is UNIFIED — a device-less run (local
            // synthetic sources) rides the SAME machine: its drain is
            // retired before its bundle dies, exactly like a device run's
            // (the old inline dispose raced the drain's last in-flight
            // tick the same way, one layer down). The device stages simply
            // see a null device.
            IAcquisitionDevice device = _runDevice;
            _runDevice = null;
            int gaps = 0;
            long gapSamples = 0, dropped = 0, duplicates = 0, invalidRateFrames = 0, rateChanges = 0;
            long invalidIndexFrames = 0, invalidIndexSamples = 0;
            bool gapsAtLeast = false, gapSamplesAtLeast = false, invalidIndexAtLeast = false;
            DeviceStreamSource[] taps = _runDeviceTaps.ToArray();
            foreach (DeviceStreamSource tap in taps)
            {
                int tapGaps = tap.GapCount;
                if (gaps > int.MaxValue - tapGaps) { gaps = int.MaxValue; gapsAtLeast = true; }
                else gaps += tapGaps;
                gapsAtLeast |= tap.GapCountSaturated;
                gapSamples = AddIndexAccounting(gapSamples, tap.GapSamples, ref gapSamplesAtLeast);
                gapSamplesAtLeast |= tap.GapSamplesSaturated;
                invalidIndexFrames = AddIndexAccounting(invalidIndexFrames, tap.InvalidIndexFrames, ref invalidIndexAtLeast);
                invalidIndexSamples = AddIndexAccounting(invalidIndexSamples, tap.InvalidIndexSamples, ref invalidIndexAtLeast);
                invalidIndexAtLeast |= tap.InvalidIndexCountersSaturated;
                dropped += tap.OverflowDroppedSamples;
                duplicates += tap.DuplicatesSkipped;
                invalidRateFrames += tap.InvalidRateMetadataFrames;
                rateChanges += tap.ObservedRateChanges;
            }
            dropped += stagingDropped;   // R251m: staging losses are the run's losses (the account names one number)
            _runDeviceTaps.Clear();
            _runDeviceTapsFrozen = new DeviceStreamSource[0];   // R282at: the frozen copy retires with the list
            // R255-b: one device lifecycle in flight — the teardown chains
            // after any previous teardown (a quick Stop/Run never opens a
            // second session while the first is still closing; the board
            // carries ONE session) and joins the run's capture task first
            // (stop consuming, then close the border).
            Task previous = _deviceTeardown;
            Task stopTask = _stoppingTriggerTask;
            _stoppingTriggerTask = null;
            // GPT-F06: the drain's exit announce freezes with the bundle —
            // the machine's stage-1 borrower (null when no worker ever
            // spawned: the stage passes immediately).
            Task drainExit = _drainExitAnnounce == null ? null : _drainExitAnnounce.Task;
            _deviceTeardown = Task.Run(delegate
            {
                TeardownDevice(device, previous, stopTask, pump, stages, taps, drainExit);
            });
            RegisterDeviceTeardown(_deviceTeardown);   // R8-2: the App's exit drain sees it — the window's close never waits
            if (gaps == 0 && gapSamples == 0 && dropped == 0 && duplicates == 0 && invalidRateFrames == 0 && rateChanges == 0
                && invalidIndexFrames == 0 && invalidIndexSamples == 0
                && !gapsAtLeast && !gapSamplesAtLeast && !invalidIndexAtLeast) return "";
            return "Device stream accounting — " + (gapsAtLeast ? "at least " : "") + gaps + " gap(s) / "
                + (gapSamplesAtLeast ? "at least " : "") + gapSamples
                + " gap sample(s), " + dropped + " overflow-dropped, " + duplicates
                + " duplicate frame(s) skipped; " + invalidRateFrames + " accepted frame(s) with invalid/unknown rate metadata, "
                + rateChanges + " observed rate change(s); " + (invalidIndexAtLeast ? "at least " : "")
                + invalidIndexFrames + " channel-frame(s) / " + (invalidIndexAtLeast ? "at least " : "")
                + invalidIndexSamples + " channel sample(s) rejected for invalid index (may overlap gap counts). "
                + "Timing across anomalies is unverified (the ENF wire verdict is in the log).";
        }

        private static long AddIndexAccounting(long total, long amount, ref bool atLeast)
        {
            if (total > long.MaxValue - amount) { atLeast = true; return long.MaxValue; }
            return total + amount;
        }

        /// <summary>R255-b: the device border teardown, OFF the UI thread.
        /// Joins the run's capture task (bounded — a healthy task exits on
        /// its stop flag within a capture), joins the previous teardown
        /// (serialization), then Stop (the finals roundtrip), the wire
        /// accounting log, Close and Dispose. Every piece of this used to
        /// run inline on the UI thread at Stop — the freeze storm's
        /// opener.</summary>
        private void TeardownDevice(IAcquisitionDevice device, Task previous, Task triggerTask,
            StreamPump pump, PumpedSampleSource[] stages, DeviceStreamSource[] taps,
            Task drainExit)
        {
            // GPT-F06 (the external audit's lifecycle item — the half-open
            // half): the teardown is a STATE MACHINE now, not a sequence of
            // joins whose timeouts are logged and RACED PAST. The report's
            // own catches, all closed by the stage order below:
            //   * the drain join's 2 s timeout logged and continued — the
            //     pump/stages/taps were disposed UNDER a drain still
            //     pulling them (resource-after-dispose); NOW the drain
            //     stage parks on the worker's ANNOUNCED exit (the finally's
            //     TaskCompletionSource — the report's explicit join state)
            //     and nothing it read dies before it really leaves;
            //   * the trigger task was waited AFTER the pump disposal — a
            //     capture in flight while the pump died under it; NOW the
            //     stage order is drain -> trigger -> resources -> previous
            //     -> device;
            //   * previous.Wait(8000) was swallowed and device.Stop() ran
            //     on a port the previous chain still owned; NOW the
            //     previous stage parks on the previous chain's REAL
            //     completion and the device stage cannot run before it;
            //   * a timeout now ARMS the fault state (named in the UI,
            //     dumped to the diagnostics ring) and new runs are HELD —
            //     a timeout is never "the worker is dead".
            // E-1 (the audit's F-02 law, carried): the drain reference is
            // RETAINED on a timeout (only the VERIFIED exit nulls the
            // field) and the stuck drain is named, never orphaned.
            Thread drainThread = _drainWorker;
            Enf.OcsFFT.Core.Streams.TeardownChain chain = new Enf.OcsFFT.Core.Streams.TeardownChain(
                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("drain",
                    delegate { return drainExit == null || drainExit.Wait(2000); },
                    delegate
                    {
                        if (drainThread != null && _drainWorker == drainThread)
                        {
                            _drainWorker = null;   // the knob's grow arm + the next spawn see the drain as unowned (the VERIFIED exit only — E-1)
                        }
                    },
                    delegate { FaultTeardown("drain", "drain worker did not exit within 2 s — the bundle stays alive under its stuck borrower; the chain parks on its real exit (the reference is retained, never orphaned)"); }),
                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("trigger",
                    delegate { return triggerTask == null || triggerTask.Wait(1500); },
                    delegate { },
                    delegate { FaultTeardown("trigger", "the trigger capture task did not exit within 1.5 s — the pump bundle stays alive under it; the chain parks on its real exit"); }),
                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("resources",
                    delegate { return true; },
                    delegate
                    {
                        // E-1 (F-01): NOW the pump (its own 2 s join rides
                        // the BACKGROUND — the UI never pays it), then the
                        // stages, then the taps — nothing the drain read
                        // dies before the drain itself is gone (and nothing
                        // the trigger capture used either — its stage closed
                        // first, the report's own order).
                        DisposePumpBundle(pump, stages);
                        foreach (DeviceStreamSource tap in taps)
                        {
                            tap.Dispose();
                        }
                    },
                    delegate { FaultTeardown("resources", "the pump bundle disposal faulted"); }),
                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("previous",
                    delegate { return previous == null || previous.Wait(8000); },
                    delegate { },
                    delegate { FaultTeardown("previous", "the previous teardown did not complete within 8 s — the device is NOT touched while its previous chain owns it (no swallow-and-continue on a shared port); the chain parks on its real completion"); }),
                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("device",
                    delegate { return true; },
                    delegate
                    {
                        if (device == null) return;   // GPT-F06: a device-less run — the machine retired its drain + bundle all the same
                        try { device.Stop(); } catch (Exception) { }
            // R256: retain the existing quarter-second teardown pause, but
            // it is NOT a proven drain. EnfDevice.Stop has already cleared
            // the SID and set Idle: a valid packet arriving after the reply
            // is not emitted during this wait. Reconciliation below is only
            // a bounded estimate; late-tail/STOP ordering remains open.
            System.Threading.Thread.Sleep(250);
            // R248 (phase 3): the ENF board's own wire accounting — the
            // finals (produced/sent/dropped) arrive in the STOP response,
            // so they are read AFTER Stop and BEFORE Close/Dispose.
            // Logged every run (the bench habit); folded into the hint
            // only when the wire itself lost something.
            int enfWireGaps = 0, enfGarbage = 0;
            int enfOverflowEvents = 0;
            long enfUnaccounted = 0;
            bool enfUnaccountedKnown = false;
            Enf.OcsFFT.Transport.EnfDevice enfBoard =
                device as Enf.OcsFFT.Transport.EnfDevice;
            if (enfBoard != null)
            {
                enfWireGaps = enfBoard.DseqGaps;
                enfGarbage = enfBoard.GarbageDatagrams;
                // R280: the board's own overflow EVENTS (once silently
                // counted as garbage — the audit's silent-drop, fixed).
                enfOverflowEvents = enfBoard.OverflowEvents;
                // R251p (the wire guard — the honest finals cross-check):
                // the dseq counter can only see losses of FRAMED datagrams
                // that carried sequential numbers. The board's own finals
                // see more: every sample it PRODUCED minus the ones it
                // names as dropped should arrive at this host. For RAW
                // only, compare equal-unit sample counts (the 2x1M round:
                // produced 25,652,851 vs emitted 25,646,677). Aggregate
                // display-axis points are not raw ADC grid units, so their
                // comparison is unknown rather than a fabricated loss.
                // This comparison is evidence, not proof that no other loss
                // occurred, and u32 finals do not reveal an unobserved wrap.
                // The legacy finals are u32 low words. If the observed grid
                // has crossed 2^32, or the evidence is inconsistent, do not
                // clamp a negative comparison to a false zero-loss result.
                // Even an apparently consistent estimate cannot rule out a
                // completely unobserved wrap or physical DMA loss.
                enfUnaccountedKnown = Enf.OcsFFT.Transport.EnfSessionFinalsCheck.TryEstimate(
                    enfBoard.LastFinals, enfBoard.SamplesEmitted, enfBoard.WireGapSamples,
                    enfBoard.TransferMode, out enfUnaccounted);
                Log.Info("ENF board finals — produced "
                    + enfBoard.LastFinals.Produced.ToString(CultureInfo.InvariantCulture)
                    + ", sent " + enfBoard.LastFinals.Sent.ToString(CultureInfo.InvariantCulture)
                    + ", dropped " + enfBoard.LastFinals.Dropped.ToString(CultureInfo.InvariantCulture)
                    + " (finals " + (enfBoard.LastFinals.Valid ? "valid u32 low words" : "not reported")
                    + "); wire: " + enfWireGaps.ToString(CultureInfo.InvariantCulture)
                    + " dseq gap(s), " + enfGarbage.ToString(CultureInfo.InvariantCulture)
                    + " garbage datagram(s), " + enfOverflowEvents.ToString(CultureInfo.InvariantCulture)
                    + " overflow event(s), "
                    + (enfUnaccountedKnown ? enfUnaccounted.ToString(CultureInfo.InvariantCulture) : "unknown (u32/mode/inconsistent)")
                    + " sample(s) unaccounted, "
                    + enfBoard.SamplesEmitted.ToString(CultureInfo.InvariantCulture)
                    + " sample(s) emitted; START queue: "
                    + enfBoard.StartupBufferedDatagrams.ToString(CultureInfo.InvariantCulture)
                    + " buffered, " + enfBoard.StartupReplayedDatagrams.ToString(CultureInfo.InvariantCulture)
                    + " replayed, " + enfBoard.StartupUnbufferedDatagrams.ToString(CultureInfo.InvariantCulture)
                    + " unbuffered datagram(s), peak " + enfBoard.StartupPeakBytes.ToString(CultureInfo.InvariantCulture)
                    + " payload bytes");
                // R255-b: the log line above always lands; a dseq gap,
                // unknown comparison or nonzero estimate also surfaces in
                // the hint from here (the UI thread is
                // free; the garbage-datagram count stays log-only — one
                // benign datagram per run is the documented steady state).
                if (enfWireGaps > 0 || !enfUnaccountedKnown || enfUnaccounted > 0)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ConfigHint.Text = "ENF wire (run just closed): "
                            + enfWireGaps.ToString(CultureInfo.InvariantCulture)
                            + " dseq gap(s), "
                            + (enfUnaccountedKnown ? enfUnaccounted.ToString(CultureInfo.InvariantCulture) : "unknown (u32/mode/inconsistent)")
                            + " sample(s) unaccounted — details in the log.";
                    }));
                }
            }
                        // R152: NO Close/Dispose — the device belongs to
                        // BoardSession. This run already stopped the
                        // STREAM above (device.Stop); the session stays
                        // open for the Digital Output rack and the FFT
                        // panel until the app exits.
                    },
                    delegate { FaultTeardown("device", "the device stop path faulted"); }));
            _teardownChain = chain;
            chain.RequestStop();   // the machine's opening transition — the UI asked; this walk owns every wait
            while (!chain.Advance())
            {
                // GPT-F06: THE PARK — the faulted stage's own borrower,
                // when it REALLY exits, resumes the walk. This wait is
                // unbounded ON THIS BACKGROUND THREAD (the App's exit
                // drain bounds it at 5 s and names it — R8-2); the UI
                // never pays it, and a timeout is never treated as "the
                // worker is dead".
                string parked = chain.FaultStage;
                if (parked == "drain" && drainExit != null)
                {
                    WaitNoThrow(drainExit, -1);
                }
                else if (parked == "trigger" && triggerTask != null)
                {
                    WaitNoThrow(triggerTask, -1);
                }
                else if (parked == "previous" && previous != null)
                {
                    WaitNoThrow(previous, -1);
                }
                else
                {
                    break;   // an unknown park — never spin
                }
            }
        }

        /// <summary>GPT-F06: a bounded (or unbounded, ms = -1) task wait
        /// that treats a FAULTED task as exited — a crashed borrower is
        /// gone; it cannot borrow anymore (the machine's own law, carried
        /// for the park waits).</summary>
        private static bool WaitNoThrow(Task task, int milliseconds)
        {
            if (task == null) return true;
            try { return task.Wait(milliseconds); }
            catch (Exception) { return true; }
        }

        /// <summary>GPT-F06: the teardown FAULT — a stage's bounded wait
        /// expired. Named THREE ways, never silent: the diagnostics ring
        /// (FaultDump), the log, and the UI's own status line — and the
        /// run gate holds new runs until the chain completes (a timeout
        /// is never "the worker is dead").</summary>
        private void FaultTeardown(string stage, string why)
        {
            Core.ScopeDiag.FaultDump("teardown parked at " + stage + " — " + why);
            Core.Log.Error("Teardown — parked at " + stage + ": " + why);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                ConfigHint.Text = "Stopping FAULTED at '" + stage
                    + "' — new runs are held until its borrower actually exits ("
                    + "named in the log; the app stays usable).";
            }));
        }

        // ==================================================================
        // R116 (E2.4): the SCPI surface. The console drives the scope
        // through the Core engine; this adapter is the instrument behind
        // it. UI-thread only (the console runs on the same dispatcher).
        // ==================================================================
        public IScpiInstrument CreateScpiInstrument()
        {
            return new ScopeScpiInstrument(this);
        }

        private sealed class ScopeScpiInstrument : IScpiInstrument
        {
            private readonly OscilloscopeWindow _owner;

            public ScopeScpiInstrument(OscilloscopeWindow owner)
            {
                _owner = owner;
            }

            public string Identity()
            {
                return "ENF,OcsFFT,scope," + BuildInfo.Tag;
            }

            public void Clear()
            {
                // v1: the engine's error queue is the clearable state; the
                // scope keeps its configuration (a full *RST is a later
                // round — documented, not silently half-done).
            }

            public int ChannelCount
            {
                get { return ChannelCatalog.AnalogInputCount; }
            }

            public double GetSampleRate()
            {
                return _owner.SelectedSampleRate();
            }

            public void SetSampleRate(double hz)
            {
                // R19/V2 S6-04: NaN/Inf/non-positive used to fall through
                // the log-distance snap — Math.Log(NaN) is NaN, every
                // comparison false, best stayed 0 — and the scope silently
                // ran the LOWEST rung. The engine's own law: an illegal
                // value is NAMED and queued, never guessed.
                if (!(hz > 0) || double.IsInfinity(hz))
                {
                    throw new ScpiException(-224,
                        "Illegal parameter value: sample rate must be a positive finite number of Hz.");
                }
                // Snap to the nearest ladder rung (log distance) — the
                // ladder is the honest truth of what this scope can run.
                int best = 0;
                double bestDistance = double.MaxValue;
                for (int i = 0; i < RateLadderValues.Length; i++)
                {
                    double distance = Math.Abs(Math.Log(RateLadderValues[i]) - Math.Log(hz));
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                    }
                }
                _owner.SetRateDial(RateLadderValues[best]);   // R266: the dial, not a combo index
            }

            public void Run()
            {
                if (!_owner._running) _owner.StartRolling();
            }

            public void Stop()
            {
                if (_owner._running) _owner.Stop(null);
            }

            public bool IsRunning()
            {
                return _owner._running;
            }

            public bool IsChannelEnabled(int channel)
            {
                return _owner._enable[channel - 1].IsChecked == true;
            }

            public void SetChannelEnabled(int channel, bool enabled)
            {
                _owner._enable[channel - 1].IsChecked = enabled;
            }

            public ScpiMeasurement Measure(int channel)
            {
                RunningMeasurements m = _owner._measurements[channel - 1];
                double fs = _owner._running ? _owner.MeasurementRateHz() : _owner.SelectedSampleRate();   // R282as: the acquired stream's own clock while running
                return new ScpiMeasurement
                {
                    Count = m.Count,
                    Mean = m.Mean,
                    Min = m.Min,
                    Max = m.Max,
                    Vpp = m.Vpp,
                    Rms = m.Rms,
                    FrequencyHz = m.FrequencyHz(fs)
                };
            }
        }

        // R70: the full 1-2.5-5 sample-rate ladder (index -> Hz), 1 MHz..10 GS/s.
        private static readonly double[] RateLadderValues =
        {
            // R248-3: the low rungs serve slow LIVE signals — a 50 Hz
            // board tone at 1 MS/s spans 20k samples/period and the
            // measurement window cannot see it; 200 kS/s is the bench
            // wiring's proven rate for it.
            // R251f: 10k + 50k join the ladder — ENF's render-density
            // sweep. The signals run <= 1 kHz while the display ran
            // 100-200 kS/s: the VISIBLE sample density (and with it the
            // render cost) scales with the rate, and the two rungs make
            // the law measurable on the board (the SET payload carries
            // the VALUE, so the device needs no protocol change).
            1e4, 5e4, 1e5, 2e5, 5e5,
            1e6, 2.5e6, 5e6, 1e7, 2.5e7, 5e7, 1e8, 2.5e8, 5e8,
            1e9, 2.5e9, 5e9, 1e10
        };

        /// <summary>Legacy rate-ladder indices (sessions saved before the
        /// low rungs) shift by this much (3 for R248-3's three rungs, 5
        /// after R251f added 10k + 50k); new sessions save the VALUE
        /// (see SaveSessionConfig) so reordering can never bite again.</summary>
        private const int RateLadderLegacyIndexShift = 5;

        /// <summary>R266 (his low-frequency order: «سمپل ریت‌های 100 هرتز
        /// می‌خواهیم، 15 هرتز می‌خواهیم، 1 کیلو، 5 کیلو …»): the rate is
        /// the LOG DIAL's continuous value — decade × mantissa,
        /// 1.0 Hz .. 9.9 GHz — no ladder, no index. Low rates are the FFT's
        /// frequency precision for slow signals (bin = fs/N). The board's
        /// real window (3.7 kS/s .. 2.0 MS/s) is enforced honestly at Run
        /// (a refusal names the limit); the simulator accepts the span.</summary>
        private double SelectedSampleRate()
        {
            return _rateHz > 0 ? _rateHz : 2.5e6;
        }

        private double _rateHz = 2.5e6;   // R266: the log dial's value (decade × mantissa)

        private void OnRateDialChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (RateDecadeSlider == null || RateMantissaSlider == null || RateReadout == null)
            {
                return;   // during InitializeComponent (the XAML initial values fire this)
            }
            _rateHz = Math.Pow(10.0, RateDecadeSlider.Value) * RateMantissaSlider.Value;
            RateReadout.Text = FormatRate(_rateHz) + "S/s";
            ConfigChanged();   // the old combo's SelectionChanged duty, inherited
            UpdateSampleTimeHint();   // R278: the coupling line follows the dial (a violation names itself here)
        }

        /// <summary>Set the dial from code (autoset / session restore):
        /// decompose the value onto decade + mantissa, both snapped to the
        /// dial's own steps — the dial never displays a value it cannot
        /// hold. Every historical ladder rung ({1, 2.5, 5} × 10^n)
        /// lands exactly on the 0.1 grid, so old sessions restore
        /// bit-exact.</summary>
        private void SetRateDial(double hz)
        {
            if (hz <= 0 || RateDecadeSlider == null || RateMantissaSlider == null) return;
            int decade = (int)Math.Floor(Math.Log10(hz));
            double mantissa = hz / Math.Pow(10.0, decade);
            if (mantissa > 9.949)   // 9.95..10 belongs to the next decade
            {
                decade++;
                mantissa = 1.0;
            }
            if (decade < 0) { decade = 0; mantissa = 1.0; }
            if (decade > 10) { decade = 10; mantissa = 9.9; }
            if (mantissa < 1.0) mantissa = 1.0;
            if (mantissa > 9.9) mantissa = 9.9;
            RateDecadeSlider.Value = decade;                  // the handlers recompute _rateHz + the readout
            RateMantissaSlider.Value = Math.Round(mantissa, 1);
        }

        private void Stop(string reason)
        {
            Core.ScopeDiag.FaultDump("run stop: " + reason);   // R282at-B22: the ring's tail + site totals on every orderly stop (his law: the trace's history must be visible, not only on faults)
            // R282at part B (law 8): the drain's RETIRE SIGNAL — bump the
            // generation and NEVER wait. The worker's loop condition + the
            // per-slice gates stop it within one slice; the join is
            // TeardownDevice's own (the background chain, before
            // DetachPump). This stays the FIRST statement: no drain write
            // can race the stop bookkeeping below.
            System.Threading.Interlocked.Increment(ref _drainGeneration);
            // R282at part B: preserve the drain's last acquired rate for
            // the post-stop meters (today's semantics — the readout keeps
            // the honest clock the drain spoke, not the grid's). Only a
            // rolling stop (a live worker) copies; a triggered stop never
            // touches the stale block.
            if (_drainWorker != null && _drainStatsPublished.AcqRateHz > 0)
            {
                _acqRateHz = _drainStatsPublished.AcqRateHz;
            }
            _streamTimer.Stop();
            if (_singleArmTimer != null) _singleArmTimer.Stop();   // R282m: the watchdog dies with the run
            if (_autoTimer != null) _autoTimer.Stop();   // R236: AUTO's watchdog dies with the run
            _stopTriggered = true;
            _triggerGeneration++; // invalidate any queued callbacks from the task
            // R255-b (the stop-path freeze law): the UI thread no longer
            // WAITS the capture task (it used to block up to 1.5 s here) —
            // the task is handed to the background device teardown, which
            // joins it BEFORE the border closes (stop consuming, then
            // close). The coalescing gate guarantees the task can leave at
            // most ONE stale display callback behind, and the generation
            // guard above drops it.
            _stoppingTriggerTask = _triggerTask;
            _triggerTask = null;
            _running = false;
            string deviceAccounting = StopRunDevice();   // R115: the border closes with the run
            RunButton.Content = "Run";
                RefreshTransferPendingBadge();   // R119: the run ended — the queue (if any) is over
            ScopeChart.EndStream();
            if (reason != null)
            {
                ConfigHint.Text = reason;
            }
            else if (deviceAccounting.Length > 0)
            {
                ConfigHint.Text = deviceAccounting;   // R115: losses are never silent
            }
            else if (_deviceTeardown != null && !_deviceTeardown.IsCompleted)
            {
                // GPT-F06 (the report's acceptance): the explicit STOPPING
                // status — the session closes on the background chain; a
                // new Run waits for it, and a stuck borrower names itself
                // through the fault line.
                ConfigHint.Text = "Stopping — the session closes in the background; a new Run waits for it.";
            }
            FinalizeRecording();   // stage 4.7: keep the data, close the file
            UpdateStatus();
        }

        /// <summary>R5-2 (the audit's 1M-ceiling find): ONE owner for the
        /// rolling record window — and the ceiling NAMED the one honest
        /// way. The old shape clamped silently inside SetRecordWindow: at
        /// the long rungs (1 s/div x 1 MS/s = a 10-second visible window)
        /// the record quietly described a 1 M-sample tail — a TENTH of the
        /// span the chart showed, the R275 law (the record describes the
        /// VISIBLE WINDOW) broken with Vpp/mean/RMS none the wiser. The
        /// cap now rides the memory-depth ladder's own top (5 M) and an
        /// ask past it lands ONE named log line: the record describes the
        /// NEWEST cap samples, the older history stays the chart's.</summary>
        private void ApplyRecordWindow(long windowSamples, double windowSeconds)
        {
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].SetRecordWindow(windowSamples);
            }
            if (windowSamples > Enf.OcsFFT.Core.Signals.RunningMeasurements.RecWindowCap)
            {
                Log.Info("Rolling record window capped: asked "
                    + FormatRate(windowSamples) + "S ("
                    + KnobFormat.Engineering(windowSeconds, "s")
                    + " visible window) — the record describes the newest "
                    + FormatRate(Enf.OcsFFT.Core.Signals.RunningMeasurements.RecWindowCap)
                    + "S (Vpp/mean/RMS ride that span; the older history stays the chart's)");
            }
        }

        // ==================================================================
        // Rolling streaming
        // ==================================================================
        /// <summary>R282at part B (law 6): the UI HALF of the stream tick —
        /// the render/readout only. The drain (pull/transform/publish)
        /// runs on the worker (RunDrainTick below); this tick refreshes
        /// the frozen inputs (law 2), rewrites the live window from the
        /// mirror (new data landed — the worker published the anchor),
        /// performs the queued single auto-stop (Stop is the UI's own —
        /// never from inside the drain, agent 3 F-08), renders the mode
        /// views, and owns the readout throttle + its own census second
        /// (rmax/smax are measured, rotated and printed on this
        /// thread).</summary>
        private void OnStreamTick(object sender, EventArgs e)
        {
            if (!_running || _triggerMode) return;
            _uiTickFires++;   // R282at-B6 census tf=: the tick's own SURVIVAL count (utk measures cost, tf measures life — the starved bench read utk=0 for whole runs because the tick never ran)
            long tickStart = System.Diagnostics.Stopwatch.GetTimestamp();
            PublishDrainInputs();   // R282at part B (law 2): the frozen snapshot refreshes at the tick head — the worker's next tick sees every knob
            // R282at-B6: the tick's REWRITE call is RETIRED — the B5
            // generation law owns the rewrite (the composition hook
            // consumes the newest unseen pull once per pass, coalesced).
            // The retired call was the timer-owned rewrite's last shadow:
            // at Normal priority it would force a full rewrite every
            // TickIntervalMs — a 60+/s storm against the hook's own
            // pull-rate cadence (the R282ah arithmetic). The tick keeps
            // its own duties: the inputs refresh, the single's perform,
            // XY/persistence, the cursors, the readout throttle, the
            // census second.

            // R282at (the self-join law, agent 3 F-08): the worker SIGNALS
            // the single's auto-stop from its own half; the UI half
            // performs Stop — never a Stop() from inside the drain body.
            if (_singleAutoStopPending)
            {
                _singleAutoStopPending = false;
                Stop("Single (rolling): one window captured — Run resumes the stream.");
                return;
            }
            if (DisplayMode == 1) RenderXy();
            if (DisplayMode == 2) RenderPersistenceRolling();

            SlideRollingCursors();   // R47: A/B ride the live edge (every tick — position is cheap)
            // R232: the readout text + the stats/DMM panels are THROTTLED to
            // ~15 Hz on the live path (the 250 Hz StringBuilder + WPF text
            // churn was real UI time; user-driven cursor moves stay immediate
            // — they call UpdateCursorReadout directly)
            if (Environment.TickCount - _readoutTickMs >= _readoutDueMs)
            {
                long read0 = System.Diagnostics.Stopwatch.GetTimestamp();
                UpdateCursorReadout();   // stage 4.4: values track the live stream
                UpdateAnalysisOverlays();   // R236: stats/trend/RefA/zoom ride the same throttle
                double readMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - read0)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (readMs > _secReadMax) _secReadMax = readMs;
                _readoutTickMs = Environment.TickCount;
                // R282at-B3 (the adaptive throttle — the 64-line bench's
                // rmax=97-161ms at the 5s window was the render-gap fuel):
                // a read that cost T ms waits 3xT before the next — the
                // values are IDENTICAL, only the cadence backs off under
                // its own weight (a bench DSO's meter law). User-driven
                // cursor moves stay immediate (they bypass this gate).
                int due = (int)Math.Ceiling(3.0 * readMs);
                if (due < 66) due = 66;
                if (due > 2000) due = 2000;   // the floor: never slower than 0.5 Hz
                _readoutDueMs = due;
            }

            // R69/R282at part B: the UI half's own EMA (tick= in the census
            // — "our work" is the render half now; the drain's own worst
            // tick rides tmax= from the block) + the UI-side census second:
            // rmax/smax rotate HERE, on the thread that measures them.
            double ms = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - tickStart)
                / System.Diagnostics.Stopwatch.Frequency;
            _tickMs = _tickMs < 0 ? ms : 0.9 * _tickMs + 0.1 * ms;
            if (ms > _uiTickMaxMs) _uiTickMaxMs = ms;   // R282at-B5 census utk=: the UI half's own MAX (the EMA hides one-offs — agent 3 F-15)
            long uiSecNow = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_uiSecAnchor == 0)
            {
                _uiSecAnchor = uiSecNow;
            }
            else
            {
                double uiSecMs = 1000.0 * (uiSecNow - _uiSecAnchor)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (uiSecMs >= 1000.0)
                {
                    _secDoneReadMax = _secReadMax;
                    _secDoneStatMax = _secStatMax;
                    _secDoneAdvMaxMs = _viewAdvMaxMs;   // R282at-B4: adv= rides the UI's own second
                    _secDoneUiTickMaxMs = _uiTickMaxMs;   // R282at-B5: utk=
                    _secDoneUiTickFires = _uiTickFires;   // R282at-B6: tf=
                    _secDonePinPathMaxMs = _pinPathMaxMs;   // R282at-B5: pmax=
                    _secDoneSeriesStalenessMs = _seriesStalenessMaxMs;   // R282at-B5: srs=
                    _secDoneAxisSeriesGapMs = _axisSeriesGapMaxMs;   // R56: xsa= — the direct series-vs-axis gap
                    _secDoneAxisSeriesGapSamples = _axisSeriesGapSamples;
                    _secDoneKnobPathMaxMs = _knobPathMaxMs;   // R56: kmax= — the knob's real bill
                    _secReadMax = 0;
                    _secStatMax = 0;
                    _viewAdvMaxMs = 0;
                    _uiTickMaxMs = 0;
                    _uiTickFires = 0;   // R282at-B6: tf= rotates with the second
                    _pinPathMaxMs = 0;
                    _seriesStalenessMaxMs = 0;
                    _axisSeriesGapMaxMs = 0;   // R56: the second's gap + knob path rotate clean
                    _axisSeriesGapSamples = 0;
                    _knobPathMaxMs = 0;
                    _uiSecAnchor = uiSecNow;
                }
            }
        }

        /// <summary>R282at part B (law 6): the WORKER half — the whole drain
        /// body (the elapsed law, the second rotation, the registration +
        /// fair/round passes, the math line, the pull anchor, the census
        /// publish), moved VERBATIM from the old UI tick. The generation
        /// gates the head, every slice loop, the math block, and the
        /// publish: a retired worker drops its in-flight chunk and leaves
        /// within one slice (STOP bumps the generation and never
        /// waits).</summary>
        private void RunDrainTick(int myGen, DrainTapContext tapContext)
        {
            if (myGen != Volatile.Read(ref _drainGeneration) || !_running || _triggerMode) return;
            long tickStart = System.Diagnostics.Stopwatch.GetTimestamp();
            _drainIn = _drainInputs;   // R282at part B (law 2): ONE reference read per tick — the frozen snapshot owns every control the body below reads
            // R66 (S6-05): the tick's BUDGET rides the frozen snapshot too —
            // the budget block, the slice length, the Generate pull and the
            // math rate all read ONE frozen pair (rate + points), never the
            // raw fields that a knob turn can move between two reads (one
            // snapshot, one grid, per tick — the E-3 law's budget half; the
            // belt is the pre-publish convention, TransformDrain's own).
            DrainInputs tickInR66 = _drainIn;
            int tickPointsR66 = tickInR66 != null ? tickInR66.PointsPerTick : _pointsPerTick;
            double tickRateR66 = tickInR66 != null ? tickInR66.ActiveSampleRate : _activeSampleRate;
            // GPT-F05 (the provenance announce — the announce-precedes-
            // the-feed law): a mid-run acquire-mode / decim / depth change
            // lands in the SNAPSHOT here, at the tick head, BEFORE this
            // tick's slices are pulled and transformed — so the header's
            // provenance NEVER lags the representation actually being
            // fed. The compare is four field reads when nothing changed
            // (the zero-alloc drain law is untouched); a change builds
            // the provenance once and swaps it atomically WITH its
            // effective rate. The owning producer lease is rechecked on
            // every CAS retry; a retired worker cannot update a successor.
            // The analyzers' F-04 cursor sees the new
            // signature and retires the block + the mask (the report's
            // own acceptance).
            DrainInputs provSnap = _drainIn;
            if (provSnap != null
                && (provSnap.AcquireMode != tapContext.ProvAcq
                    || provSnap.DecimFactor != tapContext.ProvDecim
                    || provSnap.ActiveSampleRate != tapContext.ProvRate
                    || provSnap.AvgCount != tapContext.ProvDepth))
            {
                double provEff = provSnap.AcquireMode == AcquireMode.HighRes
                    ? provSnap.ActiveSampleRate * 0.5 : provSnap.ActiveSampleRate;
                if (ScopeTapHub.TrySetProvenance(tapContext.Producer, BuildTapProvenance(provEff,
                    provSnap.AcquireMode, provSnap.DecimFactor, provSnap.AvgCount,
                    ScopeTapHub.Current.ResolutionBits)))
                {
                    tapContext.ProvAcq = provSnap.AcquireMode;
                    tapContext.ProvDecim = provSnap.DecimFactor;
                    tapContext.ProvRate = provSnap.ActiveSampleRate;
                    tapContext.ProvDepth = provSnap.AvgCount;
                }
                // Losing the global tap lease blocks this worker's tap
                // publications, not the rest of its local acquisition.
            }
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteDrainTick, myGen, _drainTickBudget, 0);   // R282at-B22: the worker's own heartbeat, in the ring
            ScopeChart.ExecuteMirrorGrowAsks();   // R282at part B (law 4): the grow asks execute HERE — the mirror's writer, at its own chunk boundary (never concurrent with its appends)
            // R282af (the elapsed law — his 60 s bench: lag=0.4 ->
            // 26.8 s while g95=100..650 ms): the budget and the box
            // derived from the NOMINAL interval, so a starved tick
            // (Background priority under render load — the gaps the
            // census's g50/g95/g99 name) could only ever repay ONE
            // nominal interval's deficit; the coalesced ticks fell
            // behind at the arrival rate with no path back. Both now
            // ride the ACTUAL elapsed since the last tick, clamped
            // to [1, 3] intervals — a starved tick repays its own
            // deficit, and the R251g anti-oscillator law survives
            // (a 650 ms hole repays over ticks, never one giant
            // tick).
            double elapsedMs = _lastTickStart == 0 ? TickIntervalMs
                : 1000.0 * (tickStart - _lastTickStart)
                    / System.Diagnostics.Stopwatch.Frequency;
            _lastTickStart = tickStart;
            if (elapsedMs < TickIntervalMs) elapsedMs = TickIntervalMs;
            if (elapsedMs > 3.0 * TickIntervalMs) elapsedMs = 3.0 * TickIntervalMs;
            _tickElapsedMs = elapsedMs;
            if (elapsedMs > _tickElapsedMaxMs) _tickElapsedMaxMs = elapsedMs;
            // R282at A5 (the accounting belongs to the accumulator's
            // thread): the drain rotates ITS OWN second at the tick head —
            // the completed second's meters move to the done-registers and
            // the live per-second meters start clean. The census reads the
            // published block and never resets a drain-owned field again.
            long secNow = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!_drainSecOpen)
            {
                _drainSecAnchor = secNow;
                _drainSecOpen = true;
            }
            else
            {
                double secMs = 1000.0 * (secNow - _drainSecAnchor)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (secMs >= 1000.0)
                {
                    _secDoneSeconds = secMs / 1000.0;
                    _secDoneDmsSum = _drainMsSum;
                    _secDoneDmsCount = _drainMsCount;
                    _secDoneDmsMax = _drainMsMax;
                    _secDoneElapsedMax = _tickElapsedMaxMs;
                    _secDoneTickMax = _secTickMax;
                    _secDoneCapSum = _drainCapSum;
                    _secDoneYieldCount = _drainYieldCount;
                    _secDoneBoxSpent = _boxSpentCount;
                    _drainMsSum = 0;
                    _drainMsCount = 0;
                    _drainMsMax = 0;
                    _tickElapsedMaxMs = 0;
                    _secTickMax = 0;
                    _drainCapSum = 0;
                    _drainYieldCount = 0;
                    _boxSpentCount = 0;
                    _drainSecAnchor = secNow;
                }
            }
            // R282ak THE DEBT-DEEPENED BUDGET — his FFT bench, the
            // numbers: fft=1 for 198 s, pull mean 229k against the 250k
            // arrival, lag 0.3 -> 18.3 s, and the second the tap closed
            // the pull jumped to 340-390k and the lag drained at ~0.5 s/s.
            // The wall was arithmetic: at 7 ticks/s the elapsed law grants
            // 36,000/tick but the slice law pays floor(36000/4096)x4096 =
            // 32,768, and 7x32,768 = 229,376/s. The box already deepened
            // 0.5 -> 0.8 in debt (R251p) but the budget never did — the
            // deeper box had nothing more to pull. ONE condition (the
            // frozen backlog read, taken BEFORE any pull), TWO deepenings:
            // the box AND the catch-up. The healthy law is bit-identical.
            long backlogNow = LiveBacklog();
            _lastTimeBoxFraction = StreamDrain.TimeBoxFraction(backlogNow, tickPointsR66);
            _drainTickBudget = Math.Max(tickPointsR66,
                tickRateR66 > 0
                    ? (_lastTimeBoxFraction > StreamDrain.BaseTimeBoxFraction
                        ? StreamDrain.DebtPointsPerTick(tickRateR66, elapsedMs)
                        : StreamDrain.PointsPerTick(tickRateR66, elapsedMs))
                    : tickPointsR66);   // R66 (S6-05): the elapsed-aware box rides the frozen pair — one snapshot, one grid (the knob can never split a tick's budget from its geometry)
            // R282ak: the census's cap= — the ceiling THIS second's ticks
            // grant, slice-quantized the way the drain pays it. pull= names
            // the actual; cap= names the wall: cap < arrival is arithmetic,
            // never luck.
            _drainCapSum += (long)(_drainTickBudget / StreamDrain.SlicePointsPerPull)
                * StreamDrain.SlicePointsPerPull;
            // R282at A6 (the slice-boundary adoptions): everything the UI
            // published mid-run lands HERE, between slices — the record
            // window (one coherent moment, every channel together), the
            // fresh acquisition geometry (the fresh-object law, applied
            // where the slices read it), and the fresh deep rings (the
            // tail was already carried at publish time).
            if (_recordWindowPendingValid && _measurements != null)
            {
                ApplyRecordWindow(_recordWindowPending, _recordWindowPendingSeconds);
                _recordWindowPendingValid = false;
            }
            ScopeAcquisition.StreamAverager[] adoptAvg = _acqSwapAvgPending;
            ScopeAcquisition.StreamEnvelope[] adoptEnv = _acqSwapEnvPending;
            if (adoptAvg != null && adoptEnv != null)
            {
                _acqSwapAvgPending = null;
                _acqSwapEnvPending = null;
                _avgers = adoptAvg;
                _envelopes = adoptEnv;
            }
            ScopeAcquisition.DeepRing[] adoptDeep = _deepSwapPending;
            if (adoptDeep != null)
            {
                _deepSwapPending = null;
                for (int ds = 0; ds < adoptDeep.Length && ds < _deepBuffer.Length; ds++)
                {
                    if (adoptDeep[ds] == null) continue;
                    // R112 (S4-03): THE WORKER CARRIES THE TAIL — at the
                    // tick head no append is in flight (this very tick
                    // appends only after the head; ticks are serialized
                    // on the worker), so the old ring holds EVERYTHING
                    // every previous tick appended: the carry is
                    // complete by construction, the seam is dead.
                    ScopeAcquisition.DeepRing oldRing = _deepBuffer[ds];
                    int keep = Math.Min(oldRing.Count, adoptDeep[ds].Capacity);
                    if (keep > 0)
                    {
                        var carryTail = new double[keep];
                        oldRing.CopyTail(carryTail);
                        adoptDeep[ds].AddRange(carryTail);
                    }
                    _deepBuffer[ds] = adoptDeep[ds];
                }
            }
            // R255-a (the math continuity law) / R255-b (BUG-016): the math
            // channel is fed by the SAME slice law everyone else rides (the
            // R251c legacy whole-chunk pulls are gone: math never abandons
            // the zero-alloc law, and the math feed rides the mirror
            // gate law with the channels — one shape, F-02 closed). R255-b: the feeds land in PER-CHANNEL
            // PENDING QUEUES that persist across ticks (MathTickAdd; a
            // lagging operand's samples wait and pair next tick — nothing is
            // dropped for arriving one round late); MathTickReset below only
            // clears the EVALUATION scratch (the aligned windows copied for
            // EvaluateMathAligned, later this tick).
            MathTickReset();

            // R251p (the fair share): the demand-aware time box for THIS
            // tick (R251g's 0.5 anti-oscillator while the backlog is
            // healthy; 0.8 only while a multi-tick DEBT stands — see
            // StreamDrain.TimeBoxFraction) + the round-robin registration
            // reset. The box is read from the deepest live ring BEFORE any
            // pull this tick (R282ak: the read hoisted above the budget —
            // the same frozen condition deepens the box AND the catch-up).
            _drainRoundChannels.Clear();
            if (_drainRoundBudget == null || _drainRoundBudget.Length != _sources.Length)
            {
                _drainRoundBudget = new int[_sources.Length];
                _drainRoundProgress = new bool[_sources.Length];
                _drainRoundHadData = new bool[_sources.Length];
                _drainStuckTicks = new int[_sources.Length];
                _drainRoundLockstep = new bool[_sources.Length];
            }

            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (myGen != Volatile.Read(ref _drainGeneration)) return;   // R282at part B: the generation gates every pull/publish — a stale chunk is dropped, not fed
                ISampleSource source = _sources[ch];
                if (source == null) continue;

                // E-3 (R8-1): the cfg rate rides the frozen snapshot (the
                // raw field stays as the pre-publish belt only).
                _chanCfg[ch].SetSampleRate(_drainIn != null ? _drainIn.ActiveSampleRate : _activeSampleRate);
                    bool processedAny = false;
                {
                    // R251c (the zero-alloc drain law): in the regime where
                    // the pull budget reaches a slice, the tick drains in
                    // FIXED-SIZE slices through ONE reused caller-owned
                    // buffer — no per-pull array can ever reach the LOH,
                    // so no Gen2 churn, no GC freezes mid-stream. Only
                    // FULL slices are processed: the budget caps the
                    // tick's work (a post-stall backlog is repaid over
                    // ticks at the drain law's 3x rate, never in one
                    // giant tick) and a tail shorter than a slice stays
                    // buffered for the next tick (at most one slice, one
                    // tick of latency). Non-buffered sources take the
                    // legacy path; their arrays are <= 32 KB by
                    // construction, Gen0, never the LOH. (R255-a: a live
                    // MATH channel no longer forces the legacy path — it
                    // rides these slices too; see MathTickAdd.)
                    var bufferedSource = source as IBufferedSampleSource;
                    if (bufferedSource != null)
                    {
                        // R251f: EVERY buffered source drains in FIXED-SIZE
                        // slices — the length adapts to the tick budget
                        // (min(4096, budget)). The old >= 4096 gate left the
                        // low end (100 kS/s on an 8 ms tier: budget 2400;
                        // 10 kS/s anywhere: budget 1000) on the legacy path,
                        // where the variable chunks could never match the
                        // envelope's constant-length gate — the render-
                        // density law silently did not run and every sample
                        // was rendered raw. A per-run-constant slice length
                        // keeps the law at EVERY rate and preserves the
                        // zero-alloc whole-array contract (a constant pair
                        // count per call). The sub-slice tail waits in the
                        // ring (at most one slice of latency) exactly as
                        // before.
                        // R278 (his math-in-rolling report, the measured
                        // root): the slice floor was the BUDGET's own
                        // MinPointsPerTick = 1000 — at 10 kS/s that is
                        // 100 ms of signal per slice while a tick only
                        // delivers ~167 samples. The math channel rides
                        // the LEAST-fed operand's edge and the lockstep
                        // ledger allows a one-slice spread, so the math
                        // trace stood 1-2 slices = his measured 100-200 ms
                        // behind the channels, frozen for whole slices at
                        // a time. The slice now tracks the ARRIVAL (rate x
                        // tick, floor 64, ceiling SlicePointsPerPull and
                        // the tick's own budget): at 10 kS/s it is 167
                        // samples = 16.7 ms, and the structural lag drops
                        // to <= ~2 slices = ~33 ms — under half a division
                        // at any timebase he can read. The zero-alloc law
                        // is untouched (the slice stays a per-run constant;
                        // the envelope's whole-array contract holds at any
                        // constant length), the ledger gets finer for free,
                        // and high rates are bit-identical (the arrival
                        // clamp never bites above ~61 kS/s at a 16 ms
                        // tick).
                        int sliceLen = Math.Min(StreamDrain.SlicePointsPerPull,
                            Math.Max(64,
                                (int)Math.Ceiling(tickRateR66 * TickIntervalMs / 1000.0)));
                        if (sliceLen > tickPointsR66) sliceLen = tickPointsR66;   // R66 (S6-05): the slice target rides the SAME frozen pair as the budget
                        if (_drainSlice == null || _drainSlice.Length != _sources.Length)
                        {
                            _drainSlice = new double[_sources.Length][];
                        }
                        if (_drainSlice[ch] == null
                            || _drainSlice[ch].Length != sliceLen)
                        {
                            _drainSlice[ch] = new double[sliceLen];
                        }
                        double[] slice = _drainSlice[ch];
                        _tickMeas[ch].Reset();
                        // R251p (the fair share): the per-channel while-loop
                        // is GONE — it shared ONE time box SEQUENTIALLY (CH1
                        // first, CH3 last), so at over-capacity rates the
                        // early channels' catch-up loops exhausted the box
                        // and the LAST channel starved for seconds at a
                        // time: its trace stopped advancing and walked off
                        // the left edge of the pinned window (ENF's
                        // 3 x 500 kS/s report — CH3 "rendered at the far
                        // left, only findable in the capture"). The channel
                        // REGISTERS here; the round-robin phase below pulls
                        // ONE slice per channel per rotation — starvation
                        // by position is impossible by construction, at any
                        // rate, under any load.
                        _drainRoundSliceLen = sliceLen;
                        // R251s: the lockstep flag — the ENF board's stages
                        // and taps ride ONE grid (one position = one instant
                        // of every channel); their drains must mirror that
                        // law (see LockstepMinPulled). Synthetic sources are
                        // independent and exempt.
                        _drainRoundLockstep[ch] =
                            bufferedSource is PumpedSampleSource
                            || bufferedSource is DeviceStreamSource;
                        // R251p: registration — the had-data flag feeds the
                        // stuck counter (a channel whose ring held a
                        // complete slice MUST advance this tick; the
                        // wire-starved never count), and a channel that
                        // counted stuck jumps to the FRONT of the round
                        // (the rescue — unreachable under the fair-share
                        // pass, but self-healing if a paranoid guard ever
                        // fires).
                        _drainRoundHadData[ch] =
                            bufferedSource.BufferedCount >= sliceLen;
                        if (_drainStuckTicks[ch] > 0)
                        {
                            _drainRoundChannels.Insert(0, ch);
                            _drainRoundHead = 0;   // R251q: the insert shifted the indices — the head re-anchors
                        }
                        else
                        {
                            _drainRoundChannels.Add(ch);
                        }
                        _drainRoundBudget[ch] = _drainTickBudget;   // R282af: the elapsed-aware budget (a starved tick repays its own deficit)
                        _drainRoundProgress[ch] = false;
                    }
                    else
                    {
                        double[] chunk = source.Generate(tickPointsR66);   // R66 (S6-05): the pull rides the frozen pair
                        if (chunk.Length == 0) continue;
                        _tickMeas[ch].Reset();
                        _chanPulledTotal[ch] += chunk.Length;   // R251p: the per-channel census meter
                        double[] acquired = ProcessAcquiredChunk(ch, chunk, tapContext);
                        processedAny = acquired.Length > 0;
                    }
                }
                if (processedAny)
                {
                    // R236: the per-acquisition statistics + the trend ring
                    // (one Vpp per tick — across all of the tick's slices).
                    double tickVpp = _tickMeas[ch].Vpp;
                    _acqStats[ch].Add(tickVpp);
                    _trendRing[ch].Add(tickVpp);
                }
            }

            // R251p (the fair share — phase 2): the ROUND-ROBIN drain, in
            // two passes. PASS 1 (the fair share): one slice per
            // registered channel BEFORE the box can speak — every channel
            // with a complete slice advances EVERY tick, by construction;
            // starvation by position is impossible at any rate, under any
            // load (the R251-o board round: the OLD per-channel while-loop
            // shared one box SEQUENTIALLY, CH1 first, CH3 last — the early
            // channels' catch-up loops exhausted the box and CH3 starved
            // for seconds at a time, its trace walking off the left edge
            // of the pinned window). The pass is bounded: at most
            // 4 channels x 4096 samples (~6 ms at the measured 2.8k
            // samples/ms) — the box governs the CATCH-UP, never the fair
            // share. PASS 2 (the continuation): the box-gated round-robin
            // pays the remaining per-channel budget — R251g's
            // anti-oscillator cap, kept at 0.5 while the backlog is
            // healthy and deepened to 0.8 only while a multi-tick DEBT
            // stands (the R251-o census measured the pipeline at ~2.8k
            // samples/ms: the 0.5 box caps the drain at ~1.4 M/s while
            // 3 x 500 kS/s arrives at 1.5 M/s — the sustained deficit
            // that bled the 1M-sample wall 100-350 kS/s for whole runs;
            // at 0.8 the ceiling rises to ~2.2 M/s and the regime becomes
            // sustainable, with 20% of the interval still reserved for
            // rendering).
            if (_drainRoundChannels.Count > 0)
            {
                // PASS 1 — the fair share: one slice per channel. R251s: the
                // pass STARTS AT THE ROTATING HEAD too (R251q rotated only
                // PASS 2 — PASS 1's static CH1-first order survived, and in
                // the data-scarce deficit seconds it fed ENF's drift: the
                // census showed a systematic 0-4% CH1>=CH2>=CH3 pull bias,
                // compounding to over a second of trace separation in a
                // 117 s run). No static order exists anywhere in the drain.
                // The LOCKSTEP LEDGER (R251s) gates both passes: a lockstep
                // channel more than one slice ahead of the least-drained
                // lockstep channel waits — the UI mirrors the board's own
                // grid law, so the traces CANNOT walk apart, whatever the
                // stall pattern does to the pull order.
                int roundCount = _drainRoundChannels.Count;
                if (_drainRoundHead >= roundCount) _drainRoundHead = 0;
                // R282ag (the rotation SNAPSHOT): the pass's lockstep
                // baseline, frozen BEFORE any pull this pass — the live
                // min is order-blind (the R282af deficit law read the
                // skew at each channel's OWN turn, so the behind
                // channel's catch-up pull masked the gate for the ahead
                // channel served after it: his bench held lock=4.0kS for
                // SIX seconds with both channels pulling equal rates).
                long fairLockMin = LockstepMinPulled();
                for (int fr = 0; fr < roundCount; fr++)
                {
                    if (myGen != Volatile.Read(ref _drainGeneration)) return;   // R282at part B: the gate rides the fair pass too
                    int fairIdx = (_drainRoundHead + fr) % roundCount;
                    int fairCh = _drainRoundChannels[fairIdx];
                    if (_drainRoundBudget[fairCh] < _drainRoundSliceLen) continue;
                    int fairWant = _drainRoundSliceLen;
                    if (_drainRoundLockstep[fairCh])
                    {
                        long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;
                        if (fairSkew > 0 && LockstepSiblingCanCatchUp(fairCh))
                        {
                            fairWant -= (int)Math.Min(fairSkew,
                                (long)_drainRoundSliceLen);
                            if (fairWant <= 0)
                            {
                                _drainYieldCount++;   // the honest yield (census yld=)
                                continue;
                            }
                        }
                    }
                    var fairSource = _sources[fairCh] as IBufferedSampleSource;
                    if (fairSource == null
                        || fairSource.BufferedCount < fairWant) continue;
                    // R251c fix (unchanged law): only a CERTAIN full slice
                    // is pulled — the BufferedCount gate leaves the
                    // sub-slice tail in the ring, untouched.
                    bool fairHole;
                    long fairWire;   // R282at-B22: the segment's own true start rides to the feed
                    int fairGot = DrainSlice(fairSource, _drainSlice[fairCh],
                        fairWant, out fairHole, out fairWire);
                    if (fairGot <= 0) break;   // paranoia — impossible under the gate
                    // R282ac: a short return with data still buffered is a
                    // WIRE HOLE's honest partial (the segment ended; the
                    // next pull starts the post-hole segment at its own
                    // truth) — the round CONTINUES, the channel counts its
                    // progress, and the partial pays one trim (the sinc
                    // fill-in precedent; holes are rare, the steady slice
                    // stays zero-alloc)
                    //
                    // R282ap (the stuck-heal — his death run's t=252): this
                    // guard compared the pull against the FULL slice while
                    // the R282ag skew-shrink had already shrunk the WANT
                    // (his 63.6s-lag bench: skew 3.7k on a 4096 slice ->
                    // want 396) — every CLEAN pull of a shrunk want read as
                    // a suspicious partial and broke the rotation BEFORE
                    // the bookkeeping, and the bookkeeping was the one thing
                    // that heals the skew: the stuck state fed itself (55
                    // straight censuses at pull 26k/ch = 2.6% of wire,
                    // +0.95 s/s into the 2 GiB rung, with no user action
                    // anywhere near it). The comparison names the WANT now
                    // — a shrunk want's full pull is CLEAN — and if the
                    // impossible ever does fire, the break first counts and
                    // processes what left the ring (R282an's finding: the
                    // old break let pulled samples die uncounted).
                    if (fairGot != fairWant && !fairHole)
                    {
                        double[] fairGuard = ProcessAcquiredChunk(fairCh,
                            ExactSlice(fairCh, fairGot), false, fairWire, tapContext);
                        if (fairGuard.Length > 0) _drainRoundProgress[fairCh] = true;
                        _drainRoundBudget[fairCh] -= fairGot;
                        _chanPulledTotal[fairCh] += fairGot;   // R251p: the per-channel census meter
                        break;
                    }
                    double[] fairAcquired = ProcessAcquiredChunk(fairCh,
                        fairGot == fairWant
                            ? _drainSlice[fairCh]
                            : ExactSlice(fairCh, fairGot),
                        fairHole, fairWire, tapContext);   // R282as: the hole-capped pull drops the partial group — R282at-B22: the exact anchor rides
                    if (fairAcquired.Length > 0) _drainRoundProgress[fairCh] = true;
                    _drainRoundBudget[fairCh] -= fairGot;
                    _chanPulledTotal[fairCh] += fairGot;   // R251p: the per-channel census meter
                }
                // PASS 2 — the continuation: box-gated, until the budget,
                // the data, or the box ends. R251q (the rotating head): the
                // round RESUMES where the box cut it. The box-expiry break
                // used to cut the rotation's TAIL every tick — always the
                // same channels (registration order: CH1 first, CH3 last) —
                // a small per-tick bias that COMPOUNDED: ENF's 3 x 1M round
                // pulled 693k/625k/605k per channel, CH1 running ~88k
                // samples/s ahead of CH3 until, 16 s in, the two traces
                // stood ~1.4 s apart on the time axis (each series is drawn
                // at its OWN stream position; the lockstep grid aligns them
                // only while the drains track). The head makes the denial
                // ROTATE — what CH1 took first this tick, CH3 takes first
                // the next — and the bias cancels tick-to-tick; the
                // per-channel census (pull=) watches it live. R251s: the
                // ledger rides here too, and a completed round ADVANCES the
                // head (the old reset-to-CH1 re-created a static order in
                // every data-scarce tick — the last static order in the
                // drain, and the drift's accomplice).
                // R282af: the box rides the CLAMPED elapsed (a starved
                // tick's drain may repay up to three intervals — the
                // budget above allows it; the render keeps the rest of the
                // gap it caused)
                double boxMs = _lastTimeBoxFraction * _tickElapsedMs;
                bool roundProgress = true;
                bool boxSpent = false;
                while (roundProgress && !boxSpent)
                {
                    if (myGen != Volatile.Read(ref _drainGeneration)) return;   // R282at part B: the gate rides the round pass too
                    roundProgress = false;
                    // R282ag: THIS rotation's frozen baseline (see the
                    // fair pass) — every lockstep channel's allowance is
                    // measured against the same pre-rotation min, so the
                    // serving order can no longer mask the skew.
                    long rotLockMin = LockstepMinPulled();
                    for (int rr = 0; rr < roundCount; rr++)
                    {
                        int r = (_drainRoundHead + rr) % roundCount;
                        int roundCh = _drainRoundChannels[r];
                        if (_drainRoundBudget[roundCh] < _drainRoundSliceLen) continue;
                        // R282ag (the rotation-snapshot law — the
                        // R282af deficit law's order-masking hole, caught
                        // red-handed by his 100 s bench: lock=4.0kS STOOD
                        // for six seconds with equal pull rates because
                        // the behind channel served first evened the
                        // totals and the ahead channel's full slice
                        // re-created the skew every rotation — the gate,
                        // read at each channel's own turn, saw 0). THE
                        // LAW: this channel's pull is ALLOWANCE-SIZED
                        // against the rotation's frozen baseline —
                        // wantLen = slice - skew, floored at 0 — so every
                        // lockstep channel converges on rotLockMin +
                        // allowance regardless of serving order: a
                        // >=slice skew yields entirely (the behind
                        // sibling takes the slot), a sub-slice skew
                        // shrinks smoothly, and the end-of-rotation
                        // invariant is everyone <= rotLockMin + one
                        // slice, healing to 0 the next rotation. The
                        // can-catch-up guard stands: a sibling with no
                        // staged slice releases the ahead channel (the
                        // R282b stall and the R282w freeze, preserved).
                        int wantLen = _drainRoundSliceLen;
                        if (_drainRoundLockstep[roundCh])
                        {
                            long skew = _chanPulledTotal[roundCh] - rotLockMin;
                            if (skew > 0 && LockstepSiblingCanCatchUp(roundCh))
                            {
                                wantLen -= (int)Math.Min(skew,
                                    (long)_drainRoundSliceLen);
                                if (wantLen <= 0)
                                {
                                    _drainYieldCount++;   // the honest yield (census yld=)
                                    continue;
                                }
                            }
                        }
                        var roundSource = _sources[roundCh] as IBufferedSampleSource;
                        if (roundSource == null
                            || roundSource.BufferedCount < wantLen) continue;
                        // R282ag (the lockstep GROUP law): the box may
                        // cut BETWEEN lockstep groups, never INSIDE one —
                        // a box death between two siblings that both hold
                        // data is what birthed the one-slice skew in the
                        // first place (his t=56/86/90/98 events, every one
                        // at a g95 spike). Completing the sibling's pull
                        // is a bounded overrun (one slice per sibling per
                        // tick); the anti-oscillator law stands for
                        // everything else.
                        if (1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - tickStart)
                                / System.Diagnostics.Stopwatch.Frequency >= boxMs
                            && !(_drainRoundLockstep[roundCh]
                                && LockstepGroupPending(roundCh)
                                && roundSource.BufferedCount >= wantLen))
                        {
                            _drainRoundHead = r;   // R251q: the DENIED channel leads the next tick
                            _boxSpentCount++;     // R282ag: the census's boxs= (the box death, counted)
                            boxSpent = true;       // the box is spent — the rest waits for the next tick
                            roundProgress = false;
                            break;
                        }
                        bool roundHole;
                        long roundWire;   // R282at-B22: the segment's own true start rides to the feed
                        int got = DrainSlice(roundSource, _drainSlice[roundCh],
                            wantLen, out roundHole, out roundWire);
                        if (got <= 0)
                        {
                            _drainRoundHead = r;   // paranoia — same courtesy
                            break;
                        }
                        // R282ac: the hole's honest partial continues the
                        // rotation (one segment per pull; the ledger's
                        // mirror feed lands each segment at its own true x)
                        // R282ap (the stuck-heal's twin): the guard names
                        // the WANT, not the full slice — the skew-shrink's
                        // clean pull is not a partial; and the impossible,
                        // should it ever fire, is processed and counted
                        // BEFORE it breaks (the denied channel still leads
                        // the next tick).
                        if (got != wantLen && !roundHole)
                        {
                            double[] roundGuard = ProcessAcquiredChunk(roundCh,
                                ExactSlice(roundCh, got), false, roundWire, tapContext);
                            if (roundGuard.Length > 0) _drainRoundProgress[roundCh] = true;
                            _drainRoundBudget[roundCh] -= got;
                            _chanPulledTotal[roundCh] += got;   // R251p: the per-channel census meter
                            _drainRoundHead = r;
                            break;
                        }
                        double[] roundAcquired = ProcessAcquiredChunk(roundCh,
                            got == wantLen
                                ? _drainSlice[roundCh]
                                : ExactSlice(roundCh, got),
                            roundHole, roundWire, tapContext);   // R282as: the hole-capped pull drops the partial group — R282at-B22: the exact anchor rides
                        if (roundAcquired.Length > 0) _drainRoundProgress[roundCh] = true;
                        _drainRoundBudget[roundCh] -= got;
                        _chanPulledTotal[roundCh] += got;   // R251p: the per-channel census meter
                        roundProgress = true;
                    }
                }
                // R251s: the head never returns to a STATIC start — a
                // completed round advances by one (the denial pin above
                // overrides when the box cut someone). Every tick begins at
                // a different channel; no positional advantage can exist.
                if (!boxSpent) _drainRoundHead = (_drainRoundHead + 1) % roundCount;
                // R282af: the drain phase's own number — everything from
                // the tick's start to here (registration, the fair pass,
                // the round pass). tmax= names the WHOLE tick; dms= splits
                // the drain's share out so the next bench separates the
                // drain's cost from the render's (his tmax=8-26 ms with
                // dmax=16-300 ms left the split a guess).
                double drainPhaseMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - tickStart)
                    / System.Diagnostics.Stopwatch.Frequency;
                _drainMsSum += drainPhaseMs;
                _drainMsCount++;
                if (drainPhaseMs > _drainMsMax) _drainMsMax = drainPhaseMs;
                // The stuck counters — the parachute.
                // The stuck counters — the parachute. A registered channel
                // that HAD a complete slice but pulled nothing (impossible
                // under the fair-share pass; reachable only if a paranoid
                // guard ever fires) counts up; a stuck channel jumps to
                // the FRONT of the next tick's round, and the census names
                // it. The wire-starved (no complete slice) never count —
                // that is the producer's stall, not the drain's.
                for (int r = 0; r < _drainRoundChannels.Count; r++)
                {
                    int stuckCh = _drainRoundChannels[r];
                    if (_drainRoundProgress[stuckCh] || !_drainRoundHadData[stuckCh]
                        // R282: the exact ledger's own wait — a channel
                        // holding data while a lockstep sibling lags is
                        // WAITING, not stuck (the one-slice era could not
                        // reach this state; the census must not name it).
                        || (_drainRoundLockstep[stuckCh]
                            && _chanPulledTotal[stuckCh] > LockstepMinPulled()))
                    {
                        // R282ap (the heal names itself — his death run
                        // carried stuck=1 for 55 straight censuses and the
                        // record outside the census never said a word): the
                        // END of a stuck episode is an event, logged with
                        // its length, so the bench correlates the heal with
                        // the census's stuck=/pull= without guessing.
                        if (_drainStuckTicks[stuckCh] > 0)
                        {
                            Log.Info("Drain stuck healed — CH" + (stuckCh + 1).ToString(CultureInfo.InvariantCulture)
                                + " held data but pulled nothing for "
                                + _drainStuckTicks[stuckCh].ToString(CultureInfo.InvariantCulture)
                                + " tick(s); the round moves again.");
                        }
                        _drainStuckTicks[stuckCh] = 0;
                    }
                    else
                    {
                        // R282ap (the episode's start names itself, once per
                        // episode — his R282ag standing order: every
                        // doubtful parameter goes in the log): a channel
                        // holding data that pulled nothing is the drain's
                        // own fault until proven otherwise; the start line
                        // carries the numbers the census only summarizes.
                        if (_drainStuckTicks[stuckCh] == 0)
                        {
                            IBufferedSampleSource stuckSource =
                                _sources[stuckCh] as IBufferedSampleSource;
                            Log.Info("Drain stuck episode — CH" + (stuckCh + 1).ToString(CultureInfo.InvariantCulture)
                                + " holds "
                                + (stuckSource != null
                                    ? stuckSource.BufferedCount.ToString("N0", CultureInfo.InvariantCulture)
                                    : "?")
                                + " buffered but pulled nothing (pulled="
                                + _chanPulledTotal[stuckCh].ToString("N0", CultureInfo.InvariantCulture)
                                + ", lockstep min="
                                + LockstepMinPulled().ToString("N0", CultureInfo.InvariantCulture) + ").");
                        }
                        _drainStuckTicks[stuckCh]++;
                    }
                    if (_drainRoundProgress[stuckCh])
                    {
                        // R236 rides the fair drain: one Vpp per tick per channel
                        double tickVpp = _tickMeas[stuckCh].Vpp;
                        _acqStats[stuckCh].Add(tickVpp);
                        _trendRing[stuckCh].Add(tickVpp);
                    }
                }
            }

            // R104 (E1.3 UI): the math channel rides the rolling stream —
            // this tick's accumulated slices feed the engine; the result is
            // drawn on line 5 at its OWN V/div + position (R261).
            // R255-a (the math continuity law, BUG-012): the strict Evaluate
            // threw the moment one channel's ring gave no slice this tick
            // (or a different slice count than its partner), and the catch
            // KILLED the formula — ENF's sum "appeared for a moment and
            // went". The common-prefix entry point never throws for missing
            // data (the line just pauses for that tick), and only a
            // PERSISTENT failure streak (240 ticks ~ 2 s) disables a formula
            // — a genuinely bad formula still dies, with its message; a
            // transient never does.
            if (myGen != Volatile.Read(ref _drainGeneration)) return;   // R282at part B: the math block is a publish — the gate rides it
            // R282at part B (law 2): the math gate reads the display mode
            // from the frozen snapshot — DisplayMode the property reads
            // the WPF combo, and this is the worker thread.
            int mathDisplay = _drainIn != null ? _drainIn.DisplayMode : DisplayMode;
            if (mathDisplay == 0 && _mathFormula != null && _mathTickBuf != null)
            {
                try
                {
                    // R255-a (BUG-014, found in review): the reshaping modes
                    // (peak/hi-res/envelope) halve the interval rate — the
                    // math result holds HALF the samples of a raw tick, and
                    // appending it at the FULL rate compressed its time axis
                    // 2x against the channels. One rate, both uses.
                    // R282as (agent B F-03's twin): only HighRes halves
                    // the stream (one point per pair); PeakDetect and
                    // Envelope emit two points per pair and keep the rate.
                    // R66 (S6-05): the halving rides the SNAPSHOT's own
                    // mode + rate — the old raw-field read was a THIRD
                    // pair (a mid-tick mode switch put the math line on a
                    // different grid than the channels for that tick).
                    double mathRate = (tickInR66 != null ? tickInR66.AcquireMode : _acquireMode) == AcquireMode.HighRes
                        ? tickRateR66 * 0.5 : tickRateR66;
                    // R255-b (BUG-016): the aligned-overlap evaluation returns
                    // the ABSOLUTE sample index the result starts at — the
                    // append lands on the CHANNELS' time grid (their sample
                    // numbers), so the math trace draws ON the channels
                    // instead of in its own phase (the old AppendStream rode
                    // line 5's own counter, which paused with every dropped
                    // prefix and re-zeroed with every formula re-apply).
                    long mathAnchor;
                    double[] mathRaw = EvaluateMathAligned(mathRate, out mathAnchor);
                    if (mathRaw.Length > 0)
                    {
                        _mathLastEndIndex = mathAnchor + mathRaw.Length;   // R272b: the lag instrument's own counter — R65: the WIRE clock (mathAnchor rides the wire anchor now; the lead beside it does too)
                        // R261: the math trace's OWN scale + position (was
                        // CH1's V/div, no position).
                        // R282at part B (law 2): the math line's scale rides
                        // the frozen snapshot too (its sliders are WPF)
                        DrainInputs mathIn = _drainIn;
                        double vdiv = mathIn != null ? mathIn.MathVdiv : MathVdivOf();
                        double mpos = mathIn != null ? mathIn.MathPosition : MathPositionOf();
                        var mathView = new double[mathRaw.Length];
                        for (int i = 0; i < mathRaw.Length; i++)
                        {
                            mathView[i] = (mathRaw[i] - mpos) / vdiv;
                        }
                        // R272 (his math-gap verdict: «تایم دیویژن رو باز
                        // می‌کنم، می‌ره ته ... شاید یک ثانیه عقب بیافته» —
                        // ROOT): the raw append rode a ~8192-cap render FIFO
                        // while the channels ride the envelope PAIR path —
                        // at 10 kS/s the math history was 0.82 s: the whole
                        // window at 15 ms/div (his «پشتم روی سیگنال
                        // می‌افته»), a stub hugging the live edge at 1 s/div
                        // (his «یک ثانیه عقب»). The math line now rides the
                        // SAME render-density law — min/max pairs at the
                        // display stride, ANCHORED on the absolute sample
                        // index (a gapped stream must never ride its own
                        // counter — the BUG-016 lesson).
                        // R282at A3 (THE MIRROR LAW — agent 2's largest
                        // finding, F-02, closed): the math line feeds the
                        // MIRROR ONLY, exactly like the channels since
                        // R282y. The anchor IS the wire index (BUG-016's
                        // law carried by FeedStreamMirror's wireStartIndex
                        // — a gapped stream never rides its own counter);
                        // the render tick rewrites line 5's window beside
                        // the channels (RenderStreamWindow folds the
                        // min/max pairs itself, per epoch, holes honest).
                        // The R272 envelope decimator and its buffers are
                        // retired with the append paths — the last
                        // chart-series write just left the drain path.
                        ScopeChart.FeedStreamMirror(5, mathView, mathRate,
                            0, mathAnchor);   // R282at-B21: the math line's X-position rides the render's window (view - MathXPosSeconds), never the data time
                    }
                    _mathFailStreak = 0;
                }
                catch (Exception mathEx)
                {
                    if (++_mathFailStreak >= 240)
                    {
                        // R282at A6: the math-off signal is the tick's own
                        // null (the queue law — no hot lock); ClearLine is
                        // a chart call and ConfigHint is UI, so the drain
                        // half only disarms — the UI half crosses via the
                        // marshal
                        string msg = mathEx.Message;
                        _mathFormula = null;
                        _mathFailStreak = 0;
                        MathTickStop();   // R255-a: the per-slice accumulation stops with the formula
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            ScopeChart.ClearLine(5);
                            ConfigHint.Text = "MATH: " + msg;
                        }));
                    }
                }
            }

            // R282y -> R282ah (THE TRIGGERED-LEARNED LAW, now per-frame):
            // the triggered path never drifts, never vanishes and reacts
            // to a new input within one window BECAUSE it draws every
            // refresh from one bounded snapshot (SetLineData — no
            // per-channel append state). The rolling run draws the SAME
            // way — every visible channel's series REWRITTEN from the
            // mirror ring's window (R282ab: the truth ring, hole-honest,
            // true xs; R282ac: one call into the chart, epochs included)
            // — but since R282ah the rewrite runs EVERY RENDER FRAME
            // with the sub-tick lag (RenderRollingLiveView), not once
            // per data tick: the window advances with the wall clock
            // between the pulls and stays continuous through them (his
            // «بریده بریده» verdict — the per-tick 80-300% replacements
            // at a g50=18/g95=49-594 ms cadence read as chopped, while
            // Single/Stop's one coherent window read as continuous). The
            // math line (5) keeps its own anchored path; the triggered
            // mode is untouched (his law).
            //
            // R282ah→R282ai: THIS tick owns the pull's ANCHOR (the wall
            // clock the frame hook interpolates the window from) AND THE
            // SPAN REWRITE — the one series render per pull that carries
            // the fresh data and guarantees it shows even when
            // composition is momentarily quiet. The frame hook owns ONLY
            // the viewport pin between the pulls: the R282ah bench paid a
            // full series rewrite on EVERY composition pass for the same
            // window law and starved this very tick to 0.6/s (the drain
            // collapsed to ~3% of the arrival, lag= 152.3 s).
            long pullNow = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_drainPullTimestamp != 0)
            {
                // R282ah: the MEASURED pull interval is the lookahead — his
                // g50=18 ms against the 16 ms nominal would leave a 2 ms
                // freeze+jump every tick; the measured interval makes the
                // steady state continuous (clamped to the elapsed law's own
                // [1,3] x nominal bounds — a spike cannot poison it)
                double pullInterval = (pullNow - _drainPullTimestamp)
                    / (double)System.Diagnostics.Stopwatch.Frequency;
                if (pullInterval < TickIntervalMs / 1000.0) pullInterval = TickIntervalMs / 1000.0;
                if (pullInterval > 3.0 * TickIntervalMs / 1000.0) pullInterval = 3.0 * TickIntervalMs / 1000.0;
                _drainPullIntervalSeconds = pullInterval;
            }
            _drainPullTimestamp = pullNow;

            // R269: the pending one-window single — the moment the first
            // channel's raw pull covers a full window, the run stops on
            // its own (the window IS the capture).
            if (_singleRollingPending && _chanPulledTotal != null && _chanPulledTotal.Length > 0
                && _chanPulledTotal[0] >= _displayWindowSamples)
            {
                _singleRollingPending = false;
                _singleAutoStopPending = true;   // R282at: the drain half only SIGNALS — the UI tick performs Stop (F-08's self-join law)
            }

            // R282at part B: the worker's own tick census (tmax= — the
            // DRAIN half's whole tick, the duty's own numerator) + the
            // publish. The generation check before the publish is the
            // design's own law: a retired worker drops its in-flight
            // chunk and NEVER publishes a stale second.
            if (myGen == Volatile.Read(ref _drainGeneration))
            {
                double wms = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - tickStart)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (wms > _secTickMax) _secTickMax = wms;   // R251g: the census's tmax
                _drainPullGen++;   // R282at-B5: one generation per WORKER publish (the UI's reset publish carries the run's 0 — no phantom rewrite)
                // R282at A5: publish the block — the last COMPLETED second's
                // accounting plus the live pulled totals (cloned). One
                // reference swap; the readers grab one pointer.
                PublishDrainStats();
            }
        }

        /// <summary>R282at part B (law 6): THE DRAIN WORKER's loop — a
        /// dedicated thread at the tick cadence, generation-gated. The
        /// cadence clock is absolute (next += interval; a late tick never
        /// bursts), the sleep coarseness is absorbed by the elapsed law's
        /// own clamp, and every iteration re-checks the generation BEFORE
        /// the drain runs. The retiree hand-off: a fast Stop->Run (before
        /// the teardown join completed) must never let two threads write
        /// the drain's own state — the NEW worker joins the RETIREE first
        /// (bounded by one tick; the generation bump already told it to
        /// leave). The UI path NEVER joins.</summary>
        private void DrainWorkerLoop(int myGen, Thread retiree, TaskCompletionSource<bool> exitAnnounce,
            DrainTapContext tapContext)
        {
            try
            {
                if (retiree != null)
                {
                    try
                    {
                        // E-1 (the audit's F-02): a retained retiree (a
                        // stuck drain TeardownDevice refused to erase)
                        // must be VISIBLE, not silently raced past — the
                        // generation gate keeps its ticks no-ops.
                        if (!retiree.Join(2000))
                        {
                            Core.ScopeDiag.FaultDump("previous drain worker still alive at spawn — proceeding (its generation is dead)");
                            Core.Log.Error("Drain — the previous worker is still alive at spawn; proceeding (its generation is dead).");
                        }
                    }
                    catch (Exception) { }
                }
                long intervalTicks = (long)(TickIntervalMs / 1000.0
                    * System.Diagnostics.Stopwatch.Frequency);
                if (intervalTicks < 1) intervalTicks = 1;
                long nextTick = System.Diagnostics.Stopwatch.GetTimestamp() + intervalTicks;
                while (true)
                {
                    if (myGen != Volatile.Read(ref _drainGeneration)) return;   // retired: a new run owns the drain
                    if (!_running || _triggerMode) return;   // the seam retired us without a bump (paranoia — Stop bumps first)
                    long now = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (nextTick > now)
                    {
                        double dueMs = 1000.0 * (nextTick - now)
                            / System.Diagnostics.Stopwatch.Frequency;
                        if (dueMs > 2.0)
                        {
                            System.Threading.Thread.Sleep(1);   // coarse, but the elapsed law clamps the error away
                            continue;
                        }
                    }
                    try
                    {
                        RunDrainTick(myGen, tapContext);
                        if (_drainTickFaultStreak != 0) _drainTickFaultStreak = 0;
                    }
                    catch (Exception drainEx)
                    {
                        // R282at-B21 (the outside audit's F-07): this loop had
                        // try/finally with NO catch — one exception in the
                        // ~800-line tick (slice arithmetic, decimators, the
                        // expression evaluator, the recorder, the rings, the
                        // mirror feed) was an unhandled thread exception: a
                        // SILENT process death, the class several deaths in
                        // the record wore. The tick names itself with its own
                        // geometry now; ten straight faults stop the run
                        // ORDERLY through the UI's own Stop — the app lives,
                        // the log carries the named tick.
                        _drainTickFaultStreak++;
                        Core.ScopeDiag.FaultDump("drain tick fault #" + _drainTickFaultStreak.ToString(
                            CultureInfo.InvariantCulture) + " — " + drainEx.GetType().Name);   // R282at-B22: the ring's tail rides every named fault
                        Core.Log.Error("Drain tick fault #" + _drainTickFaultStreak.ToString(
                            CultureInfo.InvariantCulture) + " (rate "
                            + (_activeSampleRate / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)
                            + " kS/s, gen " + myGen.ToString(CultureInfo.InvariantCulture) + ")", drainEx);
                        if (_drainTickFaultStreak >= 10)
                        {
                            string why = drainEx.Message;
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (myGen != Volatile.Read(ref _drainGeneration)) return;
                                Stop("drain worker: 10 straight tick faults — " + why);
                            }));
                            return;
                        }
                    }
                    nextTick += intervalTicks;
                    if (nextTick <= now)
                    {
                        nextTick = now + intervalTicks;   // a long tick never bursts a catch-up train
                    }
                }
            }
            finally
            {
                // GPT-F06: the worker ANNOUNCES its own exit — the teardown
                // chain's drain stage rides this signal (the report's
                // explicit join state): a parked chain resumes the moment
                // the worker really leaves, and nothing it read is
                // disposed before. Passed IN at spawn, so a retiree's
                // finally can never complete a successor's announce.
                if (exitAnnounce != null) exitAnnounce.TrySetResult(true);
                // the retiree is gone — a queued successor (or nothing) owns
                // the drain state from here
            }
        }

        /// <summary>R282at part B (law 8): the START order — freeze inputs,
        /// publish, BeginStream (already done by the caller), then spawn.
        /// The generation bump retires any straggler instantly (its loop
        /// condition stops it within one slice); NO JOIN here — the UI
        /// path never waits (TeardownDevice owns the join, on the
        /// background chain).</summary>
        /// <summary>E-1 (the audit's F-01): the deferred pump disposal —
        /// the bundle Stop froze. Runs on the background teardown (after
        /// the drain join) or inline on the rare no-device stop; the pump
        /// join never touches the UI thread.</summary>
        private static void DisposePumpBundle(StreamPump pump, PumpedSampleSource[] stages)
        {
            if (pump != null) pump.Dispose();
            if (stages != null)
            {
                foreach (PumpedSampleSource stage in stages) stage.Dispose();
            }
        }

        private void SpawnDrainWorker()
        {
            Thread retiree = _drainWorker;   // null on the normal path (TeardownDevice joined + nulled it)
            int gen = System.Threading.Interlocked.Increment(ref _drainGeneration);
            // GPT-F06: this worker's OWN exit announce — created BEFORE the
            // thread starts and passed IN (a retiree's finally must never
            // complete a successor's signal).
            var exitAnnounce = new TaskCompletionSource<bool>();
            var tapContext = new DrainTapContext(_tapProducer);
            var t = new Thread(delegate() { DrainWorkerLoop(gen, retiree, exitAnnounce, tapContext); });
            t.IsBackground = true;   // a closed window never hangs the process on the drain
            t.Name = "OcsFFT rolling drain";
            t.Priority = System.Threading.ThreadPriority.AboveNormal;   // the pull outranks the render under load — the whole point of the worker
            _drainWorker = t;
            _drainExitAnnounce = exitAnnounce;   // armed before Start: the teardown freezes whatever is current
            t.Start();
        }

        /// <summary>R282at A5: the structural snapshot's publish — the
        /// spare block fills (the totals clone + the completed-second
        /// registers) and swaps into the published slot. Zero allocation
        /// steady-state; the old published block becomes the next
        /// spare.</summary>
        private void PublishDrainStats()
        {
            // R282at part B (law 7): TWO publishers once the worker owns
            // the per-tick publish (the UI keeps the run-start reset
            // publish) — one small gate over the spare handoff; holds are
            // microseconds (a handful of array copies), contention is one
            // publish per run start.
            lock (_drainPublishGate)
            {
                if (_chanPulledTotal == null || _chanPulledTotal.Length == 0) return;
                DrainStats pub = _drainStatsSpare;
                if (pub.PulledTotal == null || pub.PulledTotal.Length != _chanPulledTotal.Length)
                {
                    pub.PulledTotal = new long[_chanPulledTotal.Length];
                }
                Array.Copy(_chanPulledTotal, pub.PulledTotal, _chanPulledTotal.Length);
                pub.DmsSum = _secDoneDmsSum;
                pub.DmsCount = _secDoneDmsCount;
                pub.DmsMax = _secDoneDmsMax;
                pub.ElapsedMax = _secDoneElapsedMax;
                pub.TickMax = _secDoneTickMax;
                pub.CapSum = _secDoneCapSum;
                pub.YieldCount = _secDoneYieldCount;
                pub.BoxSpentCount = _secDoneBoxSpent;
                pub.Seconds = _secDoneSeconds;
                pub.PullTimestamp = _drainPullTimestamp;
                pub.PullIntervalSeconds = _drainPullIntervalSeconds;
                pub.AcqRateHz = _drainAcqRateHz;
                pub.PullGeneration = _drainPullGen;
                _drainStatsSpare = _drainStatsPublished;
                _drainStatsPublished = pub;   // the volatile release — every field above is stable
            }
        }

        /// <summary>R251s (the lockstep ledger): the least-drained LOCKSTEP
        /// channel's cumulative pull — the floor the ledger gate compares
        /// against. Called once per slice decision over the registered
        /// lockstep channels only (typically 3): a few compares, no
        /// allocation. The board's own law, mirrored: one grid position is
        /// one instant of EVERY channel, so no trace may lead the slowest
        /// by more than the one slice the deficit tick already owes
        /// it.</summary>
        private long LockstepMinPulled()
        {
            long min = long.MaxValue;
            for (int r = 0; r < _drainRoundChannels.Count; r++)
            {
                int ch = _drainRoundChannels[r];
                if (!_drainRoundLockstep[ch]) continue;
                if (_chanPulledTotal[ch] < min) min = _chanPulledTotal[ch];
            }
            return min == long.MaxValue ? 0 : min;
        }

        /// <summary>R272b (his thrice-reported math gap): the math trace's
        /// lag behind the most-fed operand, in milliseconds —
        /// (max fed - the last appended end) / rate. The pairing law ends
        /// the math trace at the COMMON overlap's end, so a chronically late
        /// operand channel shows here directly. Prints as math= while a
        /// formula is live.</summary>
        /// <summary>R282g (his quake verdict — the xq= numbers named it):
        /// the run's live edge = the NEWEST drawn sample across ALL
        /// channels, not the first channel that happens to hold data this
        /// tick. The old first-channel law stalled the axis (and the
        /// cursors) whenever the drain rotation held channel 0's slice —
        /// his census read xq=-16..-96ms: the axis frozen for up to six
        /// 16 ms quanta, then jumping — the «زلزله مانند» back-and-forth.
        /// One monotone clock for the axis re-pin AND the cursor ride.</summary>
        /// <summary>R282ac (the segment pull): drain one slice through the
        /// source's SEGMENT ledger when it has one — the pull never crosses
        /// a wire hole, so the chunk the mirror feed lands is contiguous in
        /// BOTH ring and wire (the ledger names its true start). A short
        /// return with data still buffered means the segment ended at a
        /// hole (holeCapped — the drain treats it as completed work and
        /// continues its round); a short return with nothing buffered is
        /// the plain momentary-dry. Sources without a ledger (the
        /// synthetic/demo family) keep the R251c GenerateInto path — their
        /// streams are lossless by construction and the received-count
        /// grid IS their truth. The parameter is the drain's OWN contract
        /// — IBufferedSampleSource, the type every source the slice
        /// gate lets through already carries (both device kinds implement
        /// it); a source that only generates (the broad ISampleSource
        /// family) is skipped at the gate and can never reach this pull
        /// (the CS1503 the first build paid for typing the parameter
        /// wide).</summary>
        private static int DrainSlice(IBufferedSampleSource source, double[] slice,
            int sliceLen, out bool holeCapped, out long wireStart)
        {
            // R282at-B22 (the audit's F1, fixed): the segment's OWN start —
            // the source set it BEFORE consuming — now travels with the
            // chunk to the mirror feed. The old reconstruction
            // (EmitWireIndex - chunkLen) is a hole-blind guess: AdvanceWire
            // jumps the index ACROSS a hole at the pull's boundary, so a
            // boundary-ending pull reconstructed S+G instead of S — the
            // pre-gap chunk landed G late and the hole vanished on screen.
            holeCapped = false;
            wireStart = 0;
            DeviceStreamSource dss = source as DeviceStreamSource;
            if (dss != null)
            {
                int got = dss.GenerateIntoSegments(slice, sliceLen, out wireStart);
                holeCapped = got > 0 && got < sliceLen && dss.BufferedCount > 0;
                return got;
            }
            PumpedSampleSource pss = source as PumpedSampleSource;
            if (pss != null)
            {
                int got = pss.GenerateIntoSegments(slice, sliceLen, out wireStart);
                holeCapped = got > 0 && got < sliceLen && pss.BufferedCount > 0;
                return got;
            }
            // the plain buffered family (the demo sources — no
            // ledger to consult): the R251c law, straight through
            return source.GenerateInto(slice, sliceLen);
        }

        /// <summary>R282aa/R282ac (the wire-clock law): the chunk's first
        /// sample's TRUE device index, from the source's OWN SEGMENT
        /// LEDGER — the device numbers its own samples (the wire's
        /// FirstSampleIndex), so the index is drop-immune and identical
        /// across channels that the board streams in lockstep. The chunk
        /// is the newest handed-out, so its start is the ledger's emit
        /// position minus its length; the drain's segment pulls guarantee
        /// the chunk itself never spans a hole (R282ac — the counter-sum
        /// rebuild was the SEWN grid: every wire gap below the staging
        /// moved the whole post-gap stream back by the gap, and the
        /// mirror sewed the hole shut). Anything else falls back to the
        /// received-count grid (the demo sources are lossless; their
        /// received count IS the device clock).</summary>
        private bool TryGetWireStart(int ch, int chunkLen, out long wireStart)
        {
            wireStart = 0;
            // R282ac (the segment ledger): the chunk's first sample's TRUE
            // device index, read from the source's own ledger AFTER the
            // chunk was handed out (EmitWireIndex has advanced past it, so
            // the subtraction is exact — and the chunk itself can never
            // span a hole: the drain pulls segments). The counter sums
            // below were the SEWN grid — the tap's gaps and overflows died
            // under the staging, a lost datagram landed the post-gap chunk
            // contiguously behind the pre-gap tail, and the mirror fed a
            // sewn stream: the phase jump he watched on the 10 kHz channel
            // («مثل این مونه که سیگنال قطع و وصل بشه»), invisible to every
            // counter. The ledger names the hole; the mirror opens an
            // epoch on it; the render shows it as an honest absent pair.
            DeviceStreamSource dss = _sources[ch] as DeviceStreamSource;
            if (dss != null)
            {
                wireStart = dss.EmitWireIndex - chunkLen;
                return true;
            }
            PumpedSampleSource pss = _sources[ch] as PumpedSampleSource;
            if (pss != null)
            {
                wireStart = pss.EmitWireIndex - chunkLen;
                return true;
            }
            return false;
        }

        private bool TryGetLiveEdgeX(out double latestX)
        {
            latestX = 0.0;
            bool any = false;
            for (int ch = 0; _sources != null && ch < _sources.Length; ch++)
            {
                double latest, spanSeconds;
                if (_sources[ch] != null
                    && ScopeChart.TryGetDrawnWindow(ch, out latest, out spanSeconds)
                    && spanSeconds > 0)
                {
                    if (!any || latest > latestX) latestX = latest;
                    any = true;
                }
            }
            return any;
        }

        /// <summary>R282ae (the offset cap): the widest span any channel's
        /// mirror still holds — the rolling history scroll's hard ceiling.
        /// A window past it sees nothing (the render's honest-miss law
        /// would freeze the last drawn frame while the window-blind axis
        /// keeps advancing — a garbage view only the s/div knob cured, his
        /// bench's cure-by-s/div fingerprint); the cap keeps every
        /// reachable offset intersecting live data.</summary>
        private double LiveHistorySpanSeconds()
        {
            double span = 0.0;
            for (int ch = 0; _sources != null && ch < _sources.Length; ch++)
            {
                double latest, spanSeconds;
                if (_sources[ch] != null
                    && ScopeChart.TryGetDrawnWindow(ch, out latest, out spanSeconds)
                    && spanSeconds > span)
                {
                    span = spanSeconds;
                }
            }
            return span;
        }

        /// <summary>R282w (his competition bench: «چنل دو رو خاموش بکنم اون
        /// وقت چنل یک کامل واضح میشه ... انگار یه رقابت بین این دو چنل
        /// ایجاد میشه» + the +16 ms X-shift at 100 kS/s): the lockstep
        /// ledger's ONE-SLICE tolerance (R282b) is 16.7 ms at his bench —
        /// and the ledger held it as a STANDING offset: the moment one
        /// channel's pulled total was born a slice ahead (registration
        /// order, a first-tick imbalance), the ledger froze the other
        /// behind it FOREVER — both channels advanced equally every tick,
        /// the offset never healed, and the trace sat a fixed ~16 ms
        /// behind its own live edge until stop/run or Auto-set rebuilt
        /// the streams (his only cures — and turning the sibling OFF
        /// deleted the ledger, which is why single-channel ran clean).
        /// THE NEW LAW: the ledger may clamp a channel only while a
        /// lockstep sibling is TRULY starving (its ring cannot supply one
        /// slice) — the R282b stall protection, kept whole. While every
        /// sibling's ring has data, the wire is delivering and each
        /// channel pulls at its own live pace: a permanent sample-offset
        /// can no longer be held, and each trace draws at its own true
        /// time (the board's interleaved wire fills the rings together —
        /// the honest display is together, not ledgered apart).</summary>
        /// <summary>R282ag (the allowance's data guard): does ANY lockstep
        /// sibling of ch hold a full slice staged right now? The BEHIND
        /// semantics live entirely in the rotation's frozen skew (the
        /// baseline is snapshotted before any pull) — this method answers
        /// only the DATA question. The eras this guard reconciles: R282's
        /// bare zero tolerance starved every channel behind a sibling whose
        /// stage ran THIN; R282w's stall-only clamp never fired under deep
        /// staging (his 60 s bench held lock=4-8 kS for 20+ s); R282af's
        /// guard read the LIVE pulled totals, so the behind sibling's own
        /// catch-up pull within the rotation masked the ahead channel's
        /// yield (his 100 s bench: lock=4.0kS for six seconds at equal
        /// pull rates — the masking moved into the guard). The frozen skew
        /// cannot be masked: it was decided before the rotation began.</summary>
        private bool LockstepSiblingCanCatchUp(int ch)
        {
            for (int i = 0; i < _drainRoundChannels.Count; i++)
            {
                int c = _drainRoundChannels[i];
                if (c == ch || !_drainRoundLockstep[c]) continue;
                var src = _sources[c] as IBufferedSampleSource;
                if (src != null && src.BufferedCount >= _drainRoundSliceLen)
                {
                    return true;   // a sibling has a slice to take — the slot is not wasted
                }
            }
            return false;
        }

        /// <summary>R282ag (the lockstep GROUP law): has a lockstep
        /// sibling of ch already pulled THIS TICK? The box-death exemption
        /// — a rotation that has started serving a lockstep group completes
        /// it (the skew is never born), at a bounded overrun of one slice
        /// per sibling.</summary>
        private bool LockstepGroupPending(int ch)
        {
            for (int r = 0; r < _drainRoundChannels.Count; r++)
            {
                int c = _drainRoundChannels[r];
                if (c == ch || !_drainRoundLockstep[c]) continue;
                if (_drainRoundProgress[c]) return true;   // it pulled this tick
            }
            return false;
        }

        /// <summary>R282ag (the census's lead=): the lockstep leader's own
        /// number — WHO leads and by how much (lock= names the spread;
        /// his six-second events needed the channel too). Empty when the
        /// lockstep family is even.</summary>
        private string LockstepLeader(long[] totals)   // R282at A5: the census passes the block's totals (the drain's own callers read the live array)
        {
            int leadCh = -1;
            long lead = long.MinValue;
            long min = long.MaxValue;
            for (int r = 0; r < _drainRoundChannels.Count; r++)
            {
                int ch = _drainRoundChannels[r];
                if (!_drainRoundLockstep[ch]) continue;
                if (totals[ch] > lead)
                {
                    lead = totals[ch];
                    leadCh = ch;
                }
                if (totals[ch] < min) min = totals[ch];
            }
            if (leadCh < 0) return "";
            long spread = lead - min;
            if (spread <= 0) return "";
            return leadCh.ToString(CultureInfo.InvariantCulture)
                + "+" + FormatRate(spread);
        }

        /// <summary>R282at-B16 (agent 1's xs=): the last render pass's
        /// anchor spread over the visible lines, ms — the S1 witness.
        /// Before the fix this read 100-122 ms at 1 MS/s x 500 ms/div
        /// (the sequential-snapshot skew); with the pass law it is ~0 by
        /// construction. Prints on every census line while a pass has
        /// run — absence of the field means no pass yet.</summary>
        private string BuildCensusXs()
        {
            if (!ScopeChart.StreamPassEverRan()) return "";
            double spread = ScopeChart.StreamPassAnchorSpreadSeconds();
            return " xs=" + (1000.0 * spread).ToString("F0", CultureInfo.InvariantCulture) + "ms";
        }

        /// <summary>R282at-B16 (agent 3's xo=): the spread of the visible
        /// lines' OLDEST held mirror X, ms — the coverage/hole witness. A
        /// hidden channel's plateau leaves a hole inside its ring; its
        /// coverage stretches by the hole length and its drawn START
        /// clips at the older edge while the END follows the live edge
        /// (run 2: CH2 hidden ~9 s started 8.4-9.4 s early at the 100 s
        /// window). This field names that gap with a number.</summary>
        private string BuildCensusXo()
        {
            if (_sources == null) return "";
            double min = double.MaxValue, max = double.MinValue;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                if (_chanVisible != null && ch < _chanVisible.Length && !_chanVisible[ch]) continue;
                double x = ScopeChart.StreamOldestX(ch);
                if (double.IsNaN(x)) continue;
                if (x < min) min = x;
                if (x > max) max = x;
            }
            if (min == double.MaxValue || max <= min) return "";
            return " xo=" + (1000.0 * (max - min)).ToString("F0", CultureInfo.InvariantCulture) + "ms";
        }

        /// <summary>R282at-B27: cov= — per visible channel, the last fold's
        /// filled-bucket fraction of the window (1.0 = full coverage; the
        /// «یک دهم سیگنال» view reads ~0.1). The meter that sees what the
        /// eyes see, independent of what the axis believes.</summary>
        private string BuildCensusCoverage()
        {
            if (!_running || _sources == null) return "";
            var sb = new System.Text.StringBuilder(24);
            sb.Append(" cov=");
            bool any = false;
            for (int ch = 0; ch < _sources.Length && ch < 5; ch++)
            {
                if (_sources[ch] == null) continue;
                if (_chanVisible != null && ch < _chanVisible.Length && !_chanVisible[ch]) continue;
                double fraction;
                if (!ScopeChart.TryGetDrawnCoverage(ch, out fraction)) continue;
                if (any) sb.Append('/');
                sb.Append((100.0 * fraction).ToString("0", CultureInfo.InvariantCulture));
                any = true;
            }
            if (!any) return "";
            sb.Append('%');
            return sb.ToString();
        }

        /// <summary>R282ag (the census's xe=): each channel's drawn edge
        /// behind the run's live edge, in ms, at census time — the
        /// per-channel X-lag (xq= rides the run's newest edge; this names
        /// the channel that sits behind it: his «بیشتر چنل یک» verdict
        /// gets its own number).</summary>
        private string BuildCensusXe()
        {
            double liveX;
            if (!TryGetLiveEdgeX(out liveX)) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(" xe=");
            for (int ch = 0; _sources != null && ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                double latest, spanSeconds;
                if (ScopeChart.TryGetDrawnWindow(ch, out latest, out spanSeconds))
                {
                    if (sb.Length > " xe=".Length) sb.Append('/');
                    sb.Append((1000.0 * (liveX - latest)).ToString("F0",
                        CultureInfo.InvariantCulture));
                }
            }
            return sb.Length > " xe=".Length ? sb.Append("ms").ToString() : "";
        }

        /// <summary>R282ag (the census's ep=): each channel's mirror EPOCH
        /// count — the wire-hole history the mirror carries (1 = no hole
        /// since the run started; a jump names the second a hole opened —
        /// the blink-class events check here first).</summary>
        /// <summary>R282at-B54 (the witness video — the pair that drew once
        /// and froze): the X-Y census arm. xyw= the window the last
        /// RenderXy used, xyg= the chart's guard bits at that call (1 same
        /// line, 2 range, 4 not-uniform, 8 linear, 16 total, 32 span, 64 no
        /// ring, 128 drew), xyn= the points that landed, xyt= the two lines'
        /// absolute grid totals, xyb= their ring starts. X-Y mode only —
        /// the arm is silent everywhere else.</summary>
        private string BuildCensusXy()
        {
            if (DisplayMode != 1) return "";
            int xch = SelectedXyXChannel();
            int ych = SelectedXyYChannel();
            long totalX, totalY, startX, startY;
            ScopeChart.ReadXyGridState(xch, ych, out totalX, out totalY, out startX, out startY);
            return " xyw=" + _xyCensusWindow.ToString(CultureInfo.InvariantCulture)
                + " xyg=" + _xyCensusGuard.ToString(CultureInfo.InvariantCulture)
                + " xyn=" + _xyCensusN.ToString(CultureInfo.InvariantCulture)
                + " xyt=" + totalX.ToString(CultureInfo.InvariantCulture)
                + "/" + totalY.ToString(CultureInfo.InvariantCulture)
                + " xyb=" + startX.ToString(CultureInfo.InvariantCulture)
                + "/" + startY.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>R282at-B54 (the witness video — the faint phosphor): the
        /// persistence census arm. pcnt= windows the paint loop actually
        /// painted this second, pdrop= the stale surplus it dropped (the
        /// B52 meter). Persistence mode only.</summary>
        private string BuildCensusPhosphor()
        {
            if (DisplayMode != 2) return "";
            return " pcnt=" + _persistPaintedCount.ToString(CultureInfo.InvariantCulture)
                + " pdrop=" + _persistDroppedWindows.ToString(CultureInfo.InvariantCulture);
        }

        private string BuildCensusEpochs()
        {
            if (_sources == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(" ep=");
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                if (sb.Length > " ep=".Length) sb.Append('/');
                sb.Append(ScopeChart.StreamEpochCount(ch).ToString(
                    CultureInfo.InvariantCulture));
            }
            if (sb.Length > " ep=".Length)
            {
                sb.Append(" bw=").Append(ScopeChart.StreamBackwardChunkDrops().ToString(
                    CultureInfo.InvariantCulture));   // R282at-B20: backward chunks dropped (0 = the anti-backward law holding)
            }
            return sb.Length > " ep=".Length ? sb.ToString() : "";
        }

        private double MathPairLagMs()
        {
            if (_activeSampleRate <= 0) return 0.0;
            // R65 (S8-07): the wire clock — the trace's end and the lead it
            // is judged against ride the SAME grid now. The fed counts
            // ignored holes: after one, the fed lead under-counted by the
            // gap and the lag read a phantom (the R282c impossible class,
            // reborn). The lead is the operands' wire edge; a source with
            // no ledger falls back to the fed pair — one unit, always.
            return 1000.0 * (MathLeadIndexR65() - _mathLastEndIndex) / _activeSampleRate;
        }

        /// <summary>R65 (S8-07): the lead the math lag is judged against —
        /// the operands' wire edge when any channel ever anchored (the
        /// tap's own running ends), the fed maximum otherwise (a no-ledger
        /// source's only clock; the trace's end is fed-based there too —
        /// one unit, always).</summary>
        private long MathLeadIndexR65()
        {
            long wire = MathWireMaxR65();
            return wire > 0 ? wire : MathFedMax();
        }

        /// <summary>R65: the operands' leading edge on the WIRE grid —
        /// max of the tap's per-channel running ends (0 while no channel
        /// ever anchored).</summary>
        private long MathWireMaxR65()
        {
            if (_tapWireEnd == null) return 0;
            long max = 0;
            for (int ch = 0; ch < _tapWireEnd.Length; ch++)
            {
                if (_tapWireEnd[ch] > max) max = _tapWireEnd[ch];
            }
            return max;
        }

        /// <summary>R282c (his bench census: math=-330..-378ms with
        /// mspread=0 — a lag the pairing law cannot produce: the trace's
        /// end index runs AHEAD of the most-fed operand, which no single
        /// generation of the queues can do, lastEnd is born ≤ the least
        /// fed). The metric's two raw counters now ride the census line —
        /// e= the trace's last end index, f= the most-fed operand total —
        /// so the next bench run names the generator: f restarting small
        /// = a reborn fed counter; e far beyond the run's depth = a stale
        /// generation's end; both large and close = the draw side.</summary>
        private long MathFedMax()
        {
            long maxFed = 0;
            if (_mathFedTotal == null) return 0;
            for (int ch = 0; ch < _mathFedTotal.Length; ch++)
            {
                if (_mathFedTotal[ch] > maxFed) maxFed = _mathFedTotal[ch];
            }
            return maxFed;
        }

        /// <summary>R282c (his CH1 X-shift — the census verdict round): the
        /// RENDER-side alignment number. His census line exonerated the wire
        /// and the drain (lock=0, drop=0, wire=0g, pull= equal) — so the
        /// shift, if it is real data-vs-data, lives where the traces are
        /// PLACED. This is the spread between the channels' DRAWN window
        /// end positions: xdrift big = the render anchors differ (the
        /// shift, caught red-handed); xdrift ~0 while the shift is still
        /// on screen = the axis/view layer (SetXRange, zoom), a different
        /// hunt. Prints as xdrift= while two or more channels are drawn.</summary>
        private double DrawnWindowSpreadMs(out int windows)
        {
            windows = 0;
            if (_sources == null || _activeSampleRate <= 0) return 0.0;
            double min = double.MaxValue, max = double.MinValue;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                double latestX, spanSeconds;
                if (ScopeChart.TryGetDrawnWindow(ch, out latestX, out spanSeconds))
                {
                    windows++;
                    if (latestX < min) min = latestX;
                    if (latestX > max) max = latestX;
                }
            }
            if (windows < 2) return 0.0;
            return 1000.0 * (max - min);
        }

        /// <summary>R272b: the inter-channel fed spread — the pairing
        /// imbalance's own number (max-min fed across the operand channels),
        /// milliseconds at the active rate. Prints as mspread=.</summary>
        private double MathFedSpreadMs()
        {
            if (_mathFedTotal == null || _activeSampleRate <= 0) return 0.0;
            long min = long.MaxValue, max = 0;
            for (int ch = 0; ch < _mathFedTotal.Length; ch++)
            {
                if (_mathFedTotal[ch] > max) max = _mathFedTotal[ch];
                if (_mathFedTotal[ch] > 0 && _mathFedTotal[ch] < min) min = _mathFedTotal[ch];
            }
            if (min == long.MaxValue) return 0.0;
            return 1000.0 * (max - min) / _activeSampleRate;
        }

        /// <summary>R251s: the run-cumulative spread across the lockstep
        /// channels (max minus min of the census meters) — the drift's own
        /// number, printed as lock= every second. Healthy: 0 or one slice
        /// (the deficit tick's owed pull); the pre-ledger code accumulated
        /// to ~1.4 s of trace separation in a 16 s round. Non-lockstep
        /// sources are exempt (a synthetic channel owns its own
        /// timeline).</summary>
        private long LockstepSpread(long[] totals)   // R282at A5: the census passes the block's totals
        {
            long min = long.MaxValue, max = long.MinValue;
            for (int r = 0; r < _drainRoundChannels.Count; r++)
            {
                int ch = _drainRoundChannels[r];
                if (!_drainRoundLockstep[ch]) continue;
                if (totals[ch] < min) min = totals[ch];
                if (totals[ch] > max) max = totals[ch];
            }
            return min == long.MaxValue ? 0 : max - min;
        }

        /// <summary>R251g (the UI-thread demand law): the stream tick's
        /// ACTUAL interval — never faster than 16 ms (a 60 Hz display).
        /// Ticking at 8 ms doubled the per-second fixed cost (dispatcher
        /// entries, drain loops, axis pushes, overview-rect updates) and
        /// doubled the tick/render collisions on the ONE UI thread, for
        /// zero visible gain — the chart paints at most once per frame.
        /// The drain budget (StartRolling) and the tick's time box both
        /// derive from THIS number.</summary>
        private double TickIntervalMs
        {
            get { return Math.Max(16.0, _profile.FrameIntervalMs); }
        }

        /// <summary>R251c: one acquired chunk through the whole live
        /// pipeline — the per-channel steps the tick used to inline. The
        /// chunk may be the caller's REUSED slice buffer (the zero-alloc
        /// law): every consumer either reads it in place, copies what it
        /// keeps, or replaces it with its own output (the acquire modes).
        /// Returns the ACQUIRED chunk (post acquire-mode, pre-transform —
        /// the math channel's input; possibly empty when a mode emits
        /// nothing yet).</summary>
        private double[] ProcessAcquiredChunk(int ch, double[] chunk, DrainTapContext tapContext)
        {
            return ProcessAcquiredChunk(ch, chunk, false, -1, tapContext);
        }

        /// <summary>R282as: the holeCapped carry — the pull ended at a wire
        /// hole, so the decimator's partial group is honestly dropped
        /// (averaging across a hole would fabricate a sample; the post-hole
        /// stream starts fresh groups, exactly like the mirror's epochs).</summary>
        private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,
            long wireStartHint, DrainTapContext tapContext)
        {
            int generated = chunk.Length;   // the source's real output (FPS honesty)
            // E-3 build-fix (his compiler, CS0841 x7): the geometry reads
            // sit ABOVE the old declaration site — the declaration HOISTS
            // with them. The null belt (a caller ahead of the very first
            // publish) builds a GEOMETRY-ONLY snapshot off the raw fields
            // on the CALLER'S OWN THREAD (the frozen-snapshot law guards
            // the WORKER against mid-tick UI writes; a same-thread read
            // between events tears nothing). The transform section below
            // keeps its own null guards — the arrays are publish-only.
            DrainInputs di = _drainIn;
            DrainInputs geo = di ?? new DrainInputs
            {
                ActiveSampleRate = _activeSampleRate,
                DecimFactor = _decimFactor,
                AcquireMode = _acquireMode,
                SincFactor = _sincFactor,
            };
            // R270: the low-rate path — the raw slice becomes the effective
            // grid BEFORE the front end and every consumer (chart, math,
            // tap hub, recorder, measurements: one grid, the dial's rate).
            if (geo.DecimFactor > 1)
            {
                if (holeCapped) _decimators[ch].ClearCarry();
                chunk = _decimators[ch].Process(chunk, geo.DecimFactor);   // E-3 (R8-1): the snapshot's D — one grid per tick
                // S10-01 (the V2 audit's decimation item, the low-rate
                // half): an empty decimated slice does NOT return here —
                // it flows on (the front end and the modes all take an
                // empty chunk) so the WIRE ANCHOR below still advances.
                // At fs=50 (D=74 > the 64-sample slice floor) roughly
                // every other slice holds only a partial group and emits
                // nothing: the old early return froze the raw end, and
                // the next non-empty slice read the frozen end as a REAL
                // RAW HOLE — a false NoteGap on the tap (the FFT's
                // ReadNew cut), a false recorder gap and a false mirror
                // epoch: 270 false gaps / 271 false epochs per 2000
                // slices (tools/mirrors/mirror_r36_s1001.py — the
                // red/green tables). The ONE early return now lives
                // BELOW the anchor.
            }
            // Observe across the actual processing only when a tap is
            // listening. If a listener arrives later, or a configuration
            // edit overlaps this chunk, publish it as unverified for MSO.
            bool frontEndHadSamples = chunk.Length > 0;
            bool observeTapFrontEnd = ScopeTapHub.HasSubscribers;
            long tapSubscriptionEpoch = observeTapFrontEnd ? ScopeTapHub.MsoSubscriptionEpoch : -1L;
            long frontEndRevision = observeTapFrontEnd ? _chanCfg[ch].BeginFrontEndObservation() : 1L;
            chunk = _chanCfg[ch].Process(chunk);
            ChannelFrontEndState observedFrontEnd = null;
            if (observeTapFrontEnd)
                _chanCfg[ch].TryCompleteFrontEndObservation(frontEndRevision, out observedFrontEnd);

            // R232: THE ACQUISITION MODE (the researched canon). The
            // record is what the scope ACQUIRED: peak/hires reshape the
            // chunk; average keeps the rate and quiets the noise.
            // R282as (the debuggers' verdict, agent B F-03): the interval
            // rate follows each mode's OWN output-per-raw ratio. PeakDetect
            // and Envelope emit TWO points per pair (min AND max) — the
            // output count equals the raw count, so every pair draws across
            // its two true raw slots at the FULL rate (the old blanket
            // halving stretched the drawn time base exactly 2x: a 50 Hz
            // tone read 25 Hz on screen while the crossing readout said
            // 50). HighRes emits ONE point per pair — its rate honestly
            // halves. Average keeps the rate.
            double rate = geo.ActiveSampleRate;   // E-3 (R8-1): the snapshot's rate — never torn from its mode
            if (geo.AcquireMode == AcquireMode.PeakDetect)
            {
                chunk = ScopeAcquisition.PeakDetect(chunk);
            }
            else if (geo.AcquireMode == AcquireMode.HighRes)
            {
                chunk = ScopeAcquisition.HighRes(chunk);
                rate *= 0.5;
            }
            else if (geo.AcquireMode == AcquireMode.Average)
            {
                // R26/V2 S6-02: the STREAM average — the time-domain EMA
                // across the continuous stream. The old index-aligned
                // Averager mixed sample i of each slice with sample i of
                // the previous one: on an unaligned stream that was a
                // sinc-like attenuation (a 1 kHz sine at 1 MS/s in
                // 4096-sample slices kept ~20% of its amplitude). The
                // aligned engine is the Triggered contract (its own
                // tests + mirror pin it); the rolling drain rides TIME.
                chunk = _avgers[ch].Process(chunk);   // the accumulator itself — read-only consumers
            }
            else if (geo.AcquireMode == AcquireMode.Envelope)
            {
                // R26/V2 S6-02: the STREAM envelope — the sliding min/max
                // of the last N samples, two points per pair (the count
                // is preserved, the FULL rate holds). The old
                // acquisition-aligned envelope drew the full +/-A band on
                // an unaligned stream — not a waveform.
                chunk = _envelopes[ch].Process(chunk);
            }
            // S10-01: no early return here either — a mode-emptied slice
            // (peak/high-res on a single raw sample) is continuous work
            // too; the anchor below advances, then the ONE return fires.
            _drainAcqRateHz = rate;   // R282as/B: the meters ride the stream's OWN rate (worker-owned; published through the block)
            AnnounceAcquiredRate(rate, tapContext.Producer);   // the worker's own lease and acquired clock

            // P1-4 (the audit's wire-hole item): the chunk's wire anchor,
            // hoisted ABOVE every consumer — the tap's ledger, the mirror
            // and the XY pair all read ONE arithmetic, so the tap's holes
            // ARE the mirror's epoch breaks (one law, one verdict). The
            // old shape computed the anchor INSIDE the draw branch, AFTER
            // the tap had already been fed: the ring's own continuity sewed
            // the hole shut and the FFT block / STFT frame drew a fabricated
            // phase jump the mirror itself would never draw.
            long wireStart = 0;   // R177b: initialized at the declaration (the hint below re-assigns inside a bare if)
            long recGap = 0;   // R27/V2 S6-01: the REAL hole this chunk rides behind (output grid), for the recorder's ledger
            // R65 (the seam's children): the chunk's OWN continuity
            // verdict — ANY discontinuity (a hole the anchor named, a
            // grid rebase, a chunk lost downstream) is a seam. Both
            // children read it: the math pipeline opens an epoch on it
            // (S8-07) and the deep ring's ledger records it (S7-04).
            bool seamR65 = false;
            long tapEndBeforeR65 = -1;   // the channel's wire end BEFORE this chunk (the verdict compares against it)
            bool haveWireStart = TryGetWireStart(ch, generated, out wireStart);
            if (wireStartHint >= 0)
            {
                // R282at-B22 (the audit's F1, fixed at the feed): the
                // pull's OWN wireStartIndex is the truth; the
                // reconstruction above is hole-blind at a pull boundary
                // (AdvanceWire already jumped the index across the gap,
                // so it returns S+G where the truth is S). The hint
                // wins — and when the two disagree, the discrepancy
                // (the hole's own length) lands in the diag ring with
                // numbers: the bug's magnitude, visible.
                if (haveWireStart && wireStartHint != wireStart
                    && Core.ScopeDiag.Enabled)
                {
                    Core.ScopeDiag.Mark(Core.ScopeDiag.SiteWireAnchor,
                        ch, wireStartHint, wireStart);
                }
                wireStart = wireStartHint;
                haveWireStart = true;
            }
            if (haveWireStart)
            {
                // R282as (his bench verdict, the exactly-2x round):
                // the feed's clock counts OUTPUTS. The raw wire index
                // and the fed rate share units only on the raw grid —
                // a reshaping stream lands on its OWN output clock:
                // the device's index divided by the raw-per-output
                // ratio. The division keeps the R282aa law (drop-
                // immune, channels locked, holes honest) and the
                // E-3 (R3-2) ROUNDING halves the worst post-hole
                // seam while keeping the between-pulls steps exact
                // (the pulls are fixed slices).
                // R26/V2 S6-03: the output-grid anchor is CONTINUITY-
                // DRIVEN, never rounding-driven. The decimator's carry
                // crosses chunk boundaries — a chunk's first output
                // group STARTED in the previous chunk, so rounding the
                // raw start onto the output grid jittered the anchor by
                // +/-1 output: at D=3 with 64-sample slices the old
                // starts read 0, 21, 43(!), 64 against ends 21, 42, 65 —
                // a FALSE NoteGap(1) on a continuous stream every few
                // chunks (and a 1-sample overlap right after), cutting
                // the FFT's ReadNew and jittering the mirror's epochs.
                // THE LAW: on a continuous raw stream the output start IS
                // the previous output end (the carry's own arithmetic);
                // a gap is declared only when the RAW grid jumped, and
                // its size is ceil(missing / rawPerOutput).
                long rawStart = wireStart;   // the RAW grid's start (pre-division)
                long rawPerOutput = 1;
                if (geo.DecimFactor > 1) rawPerOutput *= geo.DecimFactor;
                if (geo.AcquireMode == AcquireMode.HighRes) rawPerOutput *= 2;
                if (_tapWireEnd != null && ch < _tapWireEnd.Length)
                {
                    tapEndBeforeR65 = _tapWireEnd[ch];   // R65: captured BEFORE the block rewrites wireStart
                    if (rate != _tapWireRate[ch] || rawPerOutput != _tapWireRatio[ch] || _tapWireEnd[ch] < 0)
                    {
                        // a new grid (or the very first anchor) rebases:
                        // the floor point of THIS grid — the old end is
                        // another grid's truth and never a gap
                        wireStart = rawStart / rawPerOutput;
                        // R65: a REAL grid change mid-stream (the rate
                        // knob, a mode switch) is a seam — the samples on
                        // either side ride different grids. The very FIRST
                        // anchor is not (nothing precedes it).
                        seamR65 = tapEndBeforeR65 >= 0;
                    }
                    else if (rawStart > _tapRawWireEnd[ch])
                    {
                        // a REAL hole on the raw grid — carry its honest
                        // output-grid size forward (the partial group at
                        // the hole was dropped by ClearCarry)
                        long missing = rawStart - _tapRawWireEnd[ch];
                        long gapOut = (missing + rawPerOutput - 1) / rawPerOutput;
                        ScopeTapHub.TryNoteGap(tapContext.Producer, ch, gapOut);
                        recGap = gapOut;   // R27/V2 S6-01: the recorder's own ledger sees the same verdict (one law, one arithmetic)
                        seamR65 = true;   // R65: the hole is the seam's own name
                        wireStart = _tapWireEnd[ch] + gapOut;
                    }
                    else
                    {
                        // continuous: the output counter IS the truth
                        wireStart = _tapWireEnd[ch];
                    }
                    _tapWireRate[ch] = rate;
                    _tapWireRatio[ch] = rawPerOutput;
                    _tapRawWireEnd[ch] = rawStart + generated;   // the RAW end (generated = the source's own count)
                    _tapWireEnd[ch] = wireStart + chunk.Length;
                }
                else if (rawPerOutput > 1)
                {
                    wireStart = rawStart / rawPerOutput;   // no continuity state: the honest floor
                }
            }
            // R65 (defense in depth): any OTHER disagreement between the
            // chunk's anchor and the channel's running end is a seam too —
            // the named classes above (the hole, the rebase) are the known
            // ones, never the only ones. Equality means continuity.
            if (haveWireStart && tapEndBeforeR65 >= 0 && wireStart != tapEndBeforeR65)
            {
                seamR65 = true;
            }

            // S10-01: the ONE early return — BELOW the anchor. An empty
            // slice (decimated to nothing, or a mode's complete-pairs
            // floor) is continuous work: the anchor has just advanced and
            // the raw end is current, so the next non-empty slice lands
            // CONTIGUOUS — no false hole, no false epoch. Nothing below
            // consumes an empty chunk (the tap, the recorder, the mirror
            // all ride data).
            if (chunk.Length == 0 && frontEndHadSamples && observedFrontEnd == null && ScopeTapHub.HasSubscribers)
                ScopeTapHub.TryMarkFrontEndUnverified(tapContext.Producer, ch, tapSubscriptionEpoch);
            if (chunk.Length == 0) return chunk;

            // E-1 (the audit's F-03): capture ONCE — the check, the
            // Append and the failure path must all see the SAME
            // instance. The old shape re-read the FIELD in the catch:
            // after the UI's FinalizeRecording disarmed it, the catch
            // handed FinalizeRecordingCore(null) (SamplesWritten read
            // before any null guard), and after a quick re-arm it
            // finalized SOMEONE ELSE'S new recording.
            // R30/V2 S7-03: THE SINGLE-RATE LAW. A .enfcap carries ONE
            // sample grid (the recorder's own header comment: a
            // single-rate law, like the dial) — but the run's ACQUIRED
            // rate can change mid-recording: a mode switch halves
            // HighRes, the dial moves, the decimator changes, and the
            // old recorder kept appending to the SAME file — one
            // sample_rate in the header, TWO grids in the payload (his
            // file then played every post-change sample at the wrong
            // speed). THE LAW: when the recorded channel's acquired
            // rate no longer matches the file's own rate, the recorder
            // ROLLS — the current file finalizes CLEAN on its own
            // grid, and a fresh segment (-part2, -part3, …) opens
            // stamped with the NEW rate and the hub's own current
            // provenance (the drain tick restamps it on every geometry
            // change — exactly what the analyzers see). No sample ever
            // lands on the wrong grid; the stop hint names the run.
            DeepRecorder recRoll = _recorder;
            if (recRoll != null && ch == _recChannel
                && (recRoll.SampleRateHz != rate
                    || _recAcqMode != geo.AcquireMode
                    || _recDecim != geo.DecimFactor
                    || _recDepth != geo.AvgCount))
            {
                if (_recSegment < 1) _recSegment = 1;
                int r30Next = _recSegment + 1;
                string r30Base = _recBasePath != null ? _recBasePath : recRoll.Path;
                string r30SegPath = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(r30Base),
                    System.IO.Path.GetFileNameWithoutExtension(r30Base)
                    + "-part" + r30Next.ToString(CultureInfo.InvariantCulture)
                    + System.IO.Path.GetExtension(r30Base));
                double r30OldRate = recRoll.SampleRateHz;
                DeepRecorder r30Fresh = null;   // R33b: the try/catch leaves the correlation (recRoll != null => assigned) invisible to definite-assignment analysis — the null seed is the compiler's own idiom
                try
                {
                    r30Fresh = new DeepRecorder(r30SegPath, rate,
                        "scope-record/CH" + (_recChannel + 1),
                        ScopeTapHub.Current.Provenance);
                }
                catch (Exception r30Ex)
                {
                    // the segment could not open (disk full, bad path):
                    // disarm the recording HONESTLY and keep this chunk
                    // OUT of it — never keep appending to the wrong
                    // grid, never drop the chunk from the tap/chart.
                    if (ReferenceEquals(_recorder, recRoll)) _recorder = null;
                    DeepRecorder r30Failed = recRoll;
                    string r30Why = r30Ex.Message;
                    string r30SegName = System.IO.Path.GetFileName(r30SegPath);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        FinalizeRecordingCore(r30Failed);
                        ConfigHint.Text = "Recording stopped: the acquired rate changed to "
                            + FormatRate(rate) + "S/s and the next segment (" + r30SegName
                            + ") could not start — " + r30Why;
                    }));
                    recRoll = null;
                }
                if (recRoll != null)
                {
                    // a stop that landed between the read and the swap
                    // owns the OLD instance — the fresh segment dies
                    // unopened rather than reviving a stopped recording.
                    if (ReferenceEquals(_recorder, recRoll))
                    {
                        _recSamplesAll += recRoll.SamplesWritten;
                        recRoll.Close();   // the old segment finalizes CLEAN — its own grid, its own truth
                        _recSegment = r30Next;
                        _recAcqMode = geo.AcquireMode;
                        _recDecim = geo.DecimFactor;
                        _recDepth = geo.AvgCount;
                        _recorder = r30Fresh;
                        recRoll = r30Fresh;
                        double r30From = r30OldRate;
                        int r30SegIndex = r30Next;
                        string r30SegName = System.IO.Path.GetFileName(r30SegPath);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            ConfigHint.Text = "Recording: the acquired rate changed ("
                                + FormatRate(r30From) + " -> " + FormatRate(rate)
                                + "S/s) — rolled to segment " + r30SegIndex
                                + " (" + r30SegName + "); every file stays single-rate.";
                        }));
                    }
                    else
                    {
                        r30Fresh.Dispose();   // keep the data — the stop owns the run
                    }
                }
            }
            DeepRecorder recCapture = recRoll != null ? recRoll : _recorder;
            if (recCapture != null && ch == _recChannel)
            {
                try
                {
                    // R27/V2 S6-01: the recorder's honest ledger — a REAL
                    // hole is noted BEFORE the Append that follows it, in
                    // the recorded stream's OWN grid (gapOut — the same
                    // output count the tap heard). The payload stays
                    // contiguous (the format's law); the header carries
                    // [[index, missing]…] + the exact total, so the count
                    // law holds: recorded + holes = the stream's own
                    // produced count. A rebased ledger (rate/ratio change)
                    // and a ledger-less source note NOTHING — the S7-03
                    // class, never a fabricated hole.
                    if (recGap > 0) recCapture.NoteGap(recGap);
                    recCapture.Append(chunk);   // stage 4.7: the ACQUIRED volts, pre-transform
                }
                catch (Exception recEx)
                {
                    // R282at A6 (the marshal list; the 17-row matrix's
                    // record row: "the ceiling failure marshals both"):
                    // the drain owns the run's recorder — it disarms NOW
                    // (no further Append, no second failure, no second
                    // marshal), and the UI half (the finalize + the texts
                    // + the button) crosses via the file's own marshal
                    // shape. E-1: disarm ONLY when the field still names
                    // THIS recording (ReferenceEquals — a newer recording
                    // that started meanwhile is not touched, and an
                    // already-handed-over one is never re-finalized: its
                    // owner closes it).
                    if (ReferenceEquals(_recorder, recCapture))
                    {
                        _recorder = null;
                        DeepRecorder failed = recCapture;   // the captured instance — never the field
                        string why = recEx.Message;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            FinalizeRecordingCore(failed);
                            ConfigHint.Text = "Recording stopped: " + why;
                        }));
                    }
                    else
                    {
                        // the field no longer names this instance — the
                        // UI's finalize (Stop/close) or a newer recording
                        // owns it. Name the fault, never re-finalize
                        // someone else's recorder.
                        Core.Log.Error("Recorder append fault on a recording already handed over — not re-finalized (the owner closes it): "
                            + recEx.Message);
                    }
                }
            }

            // R257 (the live tap): the analyzer windows (FFT/STFT) read the
            // scope's live stream through the ScopeTapHub — with no taker
            // this costs one volatile bool read (the drain law untouched);
            // with a taker it is one memcpy of the slice. This is the same
            // ACQUIRED data the measurements and the recorder see.
            // P1-4: NAME the hole before the post-gap chunk lands — the
            // ring's own continuity would sew it shut (the mirror opens an
            // epoch on the same jump; one law, one verdict). The ledger
            // rebases when the output grid's rate changes: a new grid
            // never compares against the old one's end.
            if (ScopeTapHub.HasSubscribers)
            {
                // R26/V2 S6-03: the gap note now lives in the anchor law
                // above (continuity-driven, on the RAW grid) — this block
                // only feeds; the counters are maintained unconditionally
                // so the anchor is stable whether or not the FFT listens.
                ScopeTapHub.TryFeedObservedChunk(tapContext.Producer, ch, chunk, observedFrontEnd, tapSubscriptionEpoch);   // the observation spans the actual Process
            }

            // R255-a (the channel continuity law, BUG-013): a channel the
            // user toggled OFF mid-run is NOT DRAWN — but it is still
            // acquired, measured and counted (the channel really streams;
            // hiding it must not lie about the wire, and it must never stop
            // the run). The draw branches below all sit behind the flag.
            // (named showCh, NOT draw — the sinc branch below has declared
            // 'double[] draw' since R236; a same-named flag here is CS0136.)
            // R282at part B (law 2): the show toggle comes from the frozen
            // snapshot (the worker never reads the UI's own array mid-drag)
            // E-3 build-fix: di is declared at the method HEAD now (the
            // geometry reads above own it); this site keeps only its guards.
            bool showCh = di != null ? di.Visible[ch]
                : (_chanVisible == null || _chanVisible[ch]);
            int displayMode = di != null ? di.DisplayMode : DisplayMode;   // R282at part B: the combo is WPF — the snapshot owns it
            double[] view = showCh ? TransformDrain(ch, chunk) : null;   // R282at A6: the drain's own scratch (the F-20 fork)
            if (showCh && displayMode == 0)
            {
                // R282y (THE TRIGGERED-LEARNED LAW — his order: «از حالت
                // تریگر یاد بگیر و حالت رولینگ رو درست کن»): the drain
                // feeds ONLY the mirror now (the truth rings: overview,
                // cursors, scrollback, the live edge). The SERIES is
                // rewritten each display tick from one shared tail of the
                // deep ring — the triggered path's own discipline. The
                // per-channel append state machine (each line's own stream
                // position and FIFO history — the drift, the vanish and
                // the stale-offset classes of the whole R282 bench family)
                // is retired; the sinc reconstruction and the render
                // density ride the redraw (RenderStreamWindow's per-bucket
                // min/max pairs — the R71 canon at every rate).
                // R282aa: the WIRE CLOCK — the chunk's true device position
                // (the source's public counters), not the received count.
                // The old grid drifted between channels on every drain
                // imbalance or overflow drop (his traces walking apart on
                // X, live rolling only); the device's own indices cannot.
                // R282as (the wire-clock unit audit): the raw wire index
                // and the chunk length share a unit only on the raw grid.
                // Decimated (D > 1): the mirror lands on the DECIMATED
                // grid's own clock — the decimator's total output count (a
                // deterministic function of the raw stream, drop-immune
                // like the device's own indices; the old feed subtracted
                // the decimated length from the RAW index — mixed units, a
                // D-times stretched axis and a fresh epoch every pull).
                // Raw grid: the count the pull really consumed (generated,
                // the PRE-reshape length — the old view.Length under-
                // advanced HighRes' start by half a chunk, opening a fresh
                // epoch on every pull).
                // P1-4: the anchor is the ONE hoisted at the method's
                // top — the tap's ledger, this mirror feed and the XY
                // pair below all read the same arithmetic (the tap's
                // holes ARE the mirror's epoch breaks). The old duplicate
                // computation lived here, AFTER the tap had been fed.
                double xOffset = di != null ? di.XOffsetSeconds[ch]
                    : _chanSkew[ch];   // R282at-B21: the skew only — the X-position is pure view (the B17 law completed)
                if (haveWireStart)
                {
                    ScopeChart.FeedStreamMirror(ch, view, rate, xOffset, wireStart);
                }
                else
                {
                    ScopeChart.FeedStreamMirror(ch, view, rate, xOffset);
                }
            }
            else if (showCh && displayMode == 1)
            {
                // R282at-B50: the X-Y pair feeds the STREAM MIRROR — the
                // same truth rings the rolling view reads (epochs + the
                // wire's absolute grid index). The old private rings
                // tail-aligned by COUNT: a wire gap on one channel left it
                // behind, and every pair below the gap skewed — the
                // hysteresis/XY curve's timing drifted with every gap
                // burst. RenderXy now reads the mirror (TrySnapshotXyPair)
                // so the pair is index-true by construction.
                int xch = di != null ? di.XyX : SelectedXyXChannel();
                int ych = di != null ? di.XyY : SelectedXyYChannel();
                if (ch == xch || ch == ych)
                {
                    // P1-4: the XY pair rides the SAME hoisted anchor as
                    // the tap's ledger and the main mirror feed — one
                    // arithmetic, one verdict (the old local twin
                    // recomputed it here; identical values, two laws).
                    double xOffsetXy = di != null ? di.XOffsetSeconds[ch] : _chanSkew[ch];
                    if (haveWireStart)
                    {
                        ScopeChart.FeedStreamMirror(ch, view, rate, xOffsetXy, wireStart);
                    }
                    else
                    {
                        ScopeChart.FeedStreamMirror(ch, view, rate, xOffsetXy);
                    }
                }
            }
            else if (showCh && displayMode == 2)
            {
                AppendPersistCarry(ch, view);   // all enabled channels paint the phosphor
            }
            _measurements[ch].Add(chunk);
            if (_mathTickBuf != null) MathTickAdd(ch, chunk, haveWireStart ? wireStart : -1, seamR65);   // R255-a: the math channel rides the same slices — R65: on the WIRE clock, epochs at the seams
            _deepBuffer[ch].AddRange(chunk);   // stage 4.6: DeepMeasure input (the R232 ring — O(1))
            // R65 (S7-04): the seam ledger — the seam sits BEFORE this
            // chunk (its fed-count position is the ledger's coordinate);
            // the queue is pruned to the ring's own window right here (a
            // seam at or below fed - Count fell out with the samples it
            // tore) and hard-capped (the safety valve).
            if (_deepFedTotalR65 != null && ch < _deepFedTotalR65.Length)
            {
                if (seamR65 && _deepSeamsR65 != null && ch < _deepSeamsR65.Length)
                {
                    Queue<long> seamsQ = _deepSeamsR65[ch];
                    seamsQ.Enqueue(_deepFedTotalR65[ch]);
                    while (seamsQ.Count > 4096) seamsQ.Dequeue();
                }
                _deepFedTotalR65[ch] += chunk.Length;
                if (_deepSeamsR65 != null && ch < _deepSeamsR65.Length)
                {
                    long windowFloorR65 = _deepFedTotalR65[ch] - _deepBuffer[ch].Count;
                    Queue<long> pruneQ = _deepSeamsR65[ch];
                    while (pruneQ.Count > 0 && pruneQ.Peek() <= windowFloorR65) pruneQ.Dequeue();
                }
            }
            // R236: the per-tick measurement accumulator — Reset once per
            // channel per tick (the slice law), every slice adds, the Vpp
            // is read after the channel's last slice.
            _tickMeas[ch].Add(chunk);
            _fps.AddPoints(generated);
            return chunk;
        }

        /// <summary>R282ah (the time-driven window — his «سیگنال بریده
        /// بریده میشه ... زمانی که سینگلش کنم یا استاپش بکنم به هم
        /// پیوسته»): the live rolling window repositioned EVERY RENDER
        /// FRAME, not only on the data ticks. THE DISEASE (his 100 s
        /// bench, by the numbers): the ticks arrive at g50=18/g95=49-594
        /// ms — irregular — and at 2 ms/div the window is 20 ms, so each
        /// tick replaced 80-300% of the screen at an unpredictable
        /// cadence: the eye read disconnected snapshots («بریده بریده»),
        /// while Single/Stop froze ONE coherent window (continuous). THE
        /// LAW: between pulls the window's right edge is a pure function
        /// of the WALL CLOCK — right = xNewest − max(0, L − sincePull),
        /// L = the MEASURED pull interval (clamped [1,3]x the nominal —
        /// his g50=18 ms against the 16 ms nominal would leave a 2 ms
        /// freeze+jump every tick): just after a pull it sits L behind
        /// the edge, then advances smoothly to the edge as the next pull
        /// approaches, and the next pull's new data lands exactly where
        /// the window already is (continuous through the pull — proven
        /// in mirror_r282ah). Never ahead of the data (a late tick
        /// clamps the lag at 0 — the window rides the edge and waits,
        /// honest). The honest price: the window shows data up to L
        /// older than the newest pull (bounded 48 ms — inside his
        /// accepted ~100 ms structural budget). The quake sampler,
        /// the offset cleanup/cap and the badge ride the same law, per
        /// frame.
        /// R282ai (THE PULL-OWNED REWRITE — his R282ah bench log convicted
        /// the DELIVERY, not the law: renders 14.1→37.0/s and appends
        /// 27.6→90.8/s put the draw pipeline at ~49% of the UI thread,
        /// and the Background-priority data tick — the ONLY puller —
        /// collapsed 13.7→0.6/s; the [1,3]x elapsed cap then bounded the
        /// drain at ~2x48 ms of signal per second against the 500 kS/s
        /// arrival: 74.9-95.4% of every run staged undrained, lag=
        /// climbed to 152.3 s, 199.3 s of UI-freeze warnings — the roll
        /// itself was smooth, a minute behind the wire). THE SPLIT: the
        /// window's MOTION (this law, unchanged — right is the same
        /// function of the wall clock) stays per frame; the SERIES
        /// REWRITE becomes PULL-OWNED — the frame rewrites nothing, it
        /// only pins the viewport inside the span the last pull
        /// rendered. THE SPAN: the follow window PLUS the whole
        /// reachable slide (the lookahead's own clamp max — a CONSTANT
        /// width per window/rate, so the chart's scratch and the bucket
        /// count allocate once, never per pull), ending at the pulled
        /// edge minus the history offset; every frame's reachable right
        /// edge [xNewest+1/fs−L, xNewest+1/fs] sits inside it by
        /// construction (proven in mirror_r282ai). A state change
        /// (history scroll, zoom, sinc, rate) refreshes the span for ONE
        /// frame, then the fast path resumes. THE PIN GUARD: a re-pin
        /// that moves the axis less than a quarter sample (the
        /// back-to-back passes of a render storm, or the ride-at-the-
        /// edge of a late tick) never touches the axis, and the pin
        /// cadence is bounded at the display's own ceiling (64 fps — a
        /// pull or a zoom lands immediately) — the law can never again
        /// pay for a render it did not need. The census carries the
        /// split's own numbers (pin= the viewport pins, rwr= the
        /// rewrites). Stopped/triggered paths untouched (his law: the
        /// trigger is perfect).</summary>
        private void RenderRollingLiveView(bool seriesRewrite)
        {
            if (!_running || DisplayMode != 0 || _viewLocked) return;
            if (_sources == null) return;
            // R282at A5 (the heal as a queued request): the render tick
            // performs what the census asked — the ~2 MB/event rebuild
            // rides the render's own frame, never the census's second
            if (_healRequests != null)
            {
                for (int ch = 0; ch < _healRequests.Length; ch++)
                {
                    if (!_healRequests[ch]) continue;
                    _healRequests[ch] = false;
                    if (!ChartSinkOff) ScopeChart.RebuildStreamFromMirror(ch);   // R282at-B46: the bisect guard
                }
            }
            // the SUB-TICK ADVANCE: the wall clock carries the window FROM
            // the pull, capped at the next pull's expected landing — at the
            // pull the newest sample pins exactly AT the right edge, and
            // the strip the axis leaves ahead of it between pulls is the
            // honest pull latency: blank, because nothing has landed there
            // yet (the anchor is the worker's own, published with each
            // drain; 0 = no anchor yet = ride the edge).
            // R282at-B2 (his <200 ms/div shift verdict — «نقطه شروعش می‌ره
            // عقب»): the old law subtracted the LOOKAHEAD, parking the
            // window up to a full pull interval BEHIND the newest sample —
            // his pre-B bench brushed xq=..0ms every cycle (the same-thread
            // anchor closed the lag to zero), but the worker round's
            // measured interval + the publish phase hold it at −2..−50 ms
            // permanently: invisible at the 2 s windows, a whole window
            // back at 20 ms. The advance keeps the R282ah time-driven
            // motion (the «بریده بریده» fix survives) and NEVER hides the
            // newest data — the blank ahead is the truth, not a shift.
            DrainStats liveStats = _drainStatsPublished;   // R282at part B: the anchor rides the block (the worker's own write)
            double sincePull = liveStats.PullTimestamp == 0 ? 0.0
                : (System.Diagnostics.Stopwatch.GetTimestamp() - liveStats.PullTimestamp)
                    / (double)System.Diagnostics.Stopwatch.Frequency;
            double lookahead = liveStats.PullIntervalSeconds > 0
                ? liveStats.PullIntervalSeconds : TickIntervalMs / 1000.0;
            double windowWidthNow = !double.IsNaN(_liveViewWidthSeconds)
                ? _liveViewWidthSeconds : _rollingWindowSeconds;
            if (windowWidthNow <= 0) windowWidthNow = _rollingWindowSeconds;
            // R282at-B7 (the slow-sweep continuity): the advance's ceiling is
            // the REWRITE QUANTUM — max(the pull interval, W/10) — so the axis
            // sweeps the whole quantum and the consumed rewrite lands
            // exactly where the sweep arrived (the drawn edge and sincePull
            // move by the same quantum: continuous by construction, the B5
            // argument one level up). At the fast rungs W/10 < the interval
            // and the law is IDENTICAL to B2's.
            double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));   // 0 at the pull (the newest AT the edge), the quantum at the latest
            // R282at-B4 (the three-agent verdict, his 134-line bench: the
            // blank was 17ms/W — 89% of the window at 2 ms, his exact
            // «زیر 200ms/div هیچی دیده نمی‌شه» boundary): the advance is
            // capped at an EIGHTH of the window — the honest blank never
            // exceeds 12.5%, and at the small rungs it decays to nothing:
            // the newest sample pins AT the right edge at every rung (the
            // pull quantum itself — nothing has landed beyond it).
            double advCap = windowWidthNow / 8.0;
            if (subTickAdvance > advCap) subTickAdvance = advCap;
            if (subTickAdvance < 0) subTickAdvance = 0;
            if (1000.0 * subTickAdvance > _viewAdvMaxMs) _viewAdvMaxMs = 1000.0 * subTickAdvance;   // B4 census: adv=
            // R282at-B8 (agent 1's canonicalization): the offset is
            // normalized and capped BEFORE the span law reads it — the
            // old order wrote the span identity FIRST and mutated the
            // offset AFTER it (the sub-sample snap + the history cap), so
            // the next pass compared against a stale identity and rewrote
            // for nothing. One canonical form, one identity.
            if (_liveViewOffsetSeconds > 0 && _activeSampleRate > 0
                && _liveViewOffsetSeconds < 1.0 / _activeSampleRate)
            {
                _liveViewOffsetSeconds = 0;   // a sub-sample lag is noise, not history
            }
            // R282ae (the offset cap, self-healing): the retained span
            // moves with the rate — the cap rides every frame, so the
            // window always intersects what the mirror still holds
            double historyCap = LiveHistorySpanSeconds();
            if (_liveViewOffsetSeconds > historyCap)
            {
                _liveViewOffsetSeconds = historyCap;
            }
            double liveOffset = _liveViewOffsetSeconds - subTickAdvance;
            // R282y/R282ab/R282ac/R282ai: every visible channel's series
            // rewritten STRAIGHT OUT OF THE MIRROR RING (the truth ring —
            // hole-honest, true xs; one call into the chart, epochs
            // included) — but ONLY when its content can change: on the
            // pull (seriesRewrite — new data landed) or a state change
            // (the fast-path gate below). The rewrite covers THE SPAN —
            // the follow window PLUS the whole reachable slide (the
            // lookahead's own clamp max, so the span width — and with it
            // the chart's scratch and the bucket count — is CONSTANT per
            // window/rate: no per-pull reallocation), ending at the
            // pulled edge minus the history offset. Since R282at-B2 the
            // viewport's right edge LEADS the pulled edge by up to one
            // interval (the sub-tick advance — the honest blank where
            // nothing has landed yet); the span's right end stays the
            // data's own edge, and the lead never exceeds the slide the
            // span already budgets (the axis' one-sample tail past the
            // last point remains the law's own geometry, sub-pixel at
            // any rate).
            double redrawWidth = !double.IsNaN(_liveViewWidthSeconds)
                ? _liveViewWidthSeconds : _rollingWindowSeconds;
            if (redrawWidth <= 0) redrawWidth = _rollingWindowSeconds;
            // R282at-B7 (THE SPAN LAW — his 352-line bench's triangle): the
            // 48 ms fossil slide starved the window's bucket share (at
            // W=20 µs the span was 2400x the window: ser=4 k, vis=20 — one
            // min/max pair for two cycles of his 100 kHz ARB = the
            // triangle). The slide is the axis's own reach between
            // rewrites — min(W/8, the rewrite quantum) — and the span rides
            // the window's scale: stride-1 folds at the small rungs, the
            // walk cut 95% at the mid rungs, the big rungs unchanged.
            double slideMax = RollingSlideSeconds(redrawWidth, lookahead);
            double spanWidth = redrawWidth + slideMax
                + (_activeSampleRate > 0 ? 1.0 / _activeSampleRate : 0.0);
            // GPT-F13: spanBudget is MaxAppendPoints — POINTS, the payload's
            // own unit (the fold's bucket ceiling is floor(spanBudget/2),
            // taken inside RenderStreamWindow; the pre-F13 shape counted
            // buckets here while the arm's log said "pts/line").
            int spanBudget = (int)Math.Ceiling(
                _profile.ScopeMaxPointsPerRender * spanWidth / redrawWidth);
            if (ChartSinkBudgetCap > 0 && spanBudget > ChartSinkBudgetCap)
            {
                spanBudget = ChartSinkBudgetCap;   // R282at-B49: the payload cap (the threshold probe / safe-mode candidate)
            }
            // R282at-B4 (agent 2's finding: the budget was PPR(1M) x
            // span/W — NO decimation; the series held every window sample
            // as a pair, his census ser=209.6k/ch at the 1 s window, and
            // the chart paid dmax up to 286 ms drawing them EVERY frame):
            // the fold's bucket ceiling is the SCREEN's own budget — 8192
            // buckets = 16384 pts, >= 4 pairs per pixel at any width <=
            // 2048. The min/max law keeps every extremum visible (the R71
            // canon: nothing hides between two points); the profile's
            // ScopeMaxPointsPerRender stays the ceiling for the paths that
            // genuinely want it (the static windows), never the live
            // fold's target.
            if (spanBudget > 16384) spanBudget = 16384;   // GPT-F13: the screen's own budget in the payload's unit — 8192 buckets x 2 pts (the B4 law's bound, unchanged by number)
            bool spanFresh = (_liveViewOffsetSeconds == _pullSpanOffsetSeconds
                && redrawWidth == _pullSpanWidthSeconds
                && _sincFactor == _pullSpanSincFactor
                && _activeSampleRate == _pullSpanRate
                // R282at-B8 (agents 1+2): the slide rides an EPSILON — the
                // measured pull interval flutters 17..31 ms and a stalled
                // drain swings it past the clamp at the big rungs; the
                // exact == broke spanFresh for nothing and every pass
                // walked the whole span (the 1 s rung's second owner:
                // pmax 86-106 ms x rwr). The 12.5% tolerance is the span's
                // own coverage margin; a genuine law change (width, rate,
                // sinc, offset) still rebuilds.
                && (double.IsNaN(_pullSpanSlideSeconds)
                    || Math.Abs(slideMax - _pullSpanSlideSeconds) <= 0.125 * _pullSpanSlideSeconds));
            // R282at-B5 (the pull-owned rewrite): this pass consumes the
            // newest UNSEEN pull generation ONCE — coalesced (a stalled
            // frame absorbs every missed generation into ONE rewrite; at
            // most one rewrite per pass, never one per pull, never a
            // worker-to-UI dispatch — agent 1 F-7's law). The draw already
            // runs per frame (pin ~= fps, rnd ~= fps), so the rewrite
            // changes the content, not the render count — the R282ah
            // storm's own arithmetic, respected.
            bool newPull = liveStats.PullGeneration != _lastSeenPullGen;
            if (newPull) _lastSeenPullGen = liveStats.PullGeneration;
            // R282at-B7 (THE SLOW-SWEEP CADENCE — the 1 s rung's drowning:
            // pmax=21.9 ms x 50 rewrites/s = 110% of the UI thread walking
            // the whole 1.05 s span per pull): a slow sweep STEPS — every
            // DSO's own law, the R282aj label floor's twin. The quantum is
            // max(the pull interval, W/10); the watermark still consumes
            // EVERY pull (the generation law intact — only the rewrite
            // defers), and srs= names the honest staleness (<= the quantum:
            // a tenth of a division, invisible at the rungs it applies to).
            long rewriteNow = System.Diagnostics.Stopwatch.GetTimestamp();
            double rewriteQuantum = Math.Max(lookahead, redrawWidth / 10.0);
            bool rewriteDue = newPull && (_lastSpanRewriteTimestamp == 0
                || (rewriteNow - _lastSpanRewriteTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency
                    >= rewriteQuantum);
            bool spanRefresh = seriesRewrite || !spanFresh || rewriteDue;   // this frame rewrites the series
            // R282at-B47 (the rate arm): slow caps the series rewrite at 1x/s —
            // the wire, drain, fold cadence and censuses stay untouched; only
            // the SciChart handoff frequency drops. First rewrite passes free.
            if (spanRefresh && ChartSinkSlow && _lastSlowSinkRewrite != 0
                && (rewriteNow - _lastSlowSinkRewrite) / (double)System.Diagnostics.Stopwatch.Frequency < 1.0)
            {
                spanRefresh = false;
            }
            if (spanRefresh && ChartSinkSlow) _lastSlowSinkRewrite = rewriteNow;
            // R282at-B26 (the B25c log's verdict — BOTH deaths ended the
            // log at a knob line, zero managed trace, the last census
            // PRISTINE: gc=4/0/0, mem=414/153MB, xe=0, ep=1/1): the
            // sub-second fence. The FIRST render at a new window announces
            // itself, and its completion — the next hard death names its
            // half (inside the fold/append, or at/after the axis push into
            // the native render pass). One pair per knob turn; nothing per
            // steady tick.
            bool renderFence = spanWidth != _renderFenceSpanSeconds;
            if (renderFence)
            {
                _renderFenceSpanSeconds = spanWidth;
                Log.Info("render fence: BEGIN — the first render at the new window ("
                    + KnobFormat.Engineering(spanWidth, "s") + "); the DONE line names survival");
            }
            if (spanRefresh)
            {
                // R282at-B16 (agent 1's S1): ONE pass, ONE anchor — the
                // pass snapshots every line's newest-sample X at a single
                // instant BEFORE any fold runs; every RenderStreamWindow
                // below anchors to that shared instant, so CH1's fold
                // duration can no longer skew CH2's edge (the 100-122 ms
                // «یک‌دهم تا یک‌پونزده» offset). EndStreamRenderPass also
                // latches the xs= meter.
                if (!ChartSinkOff) ScopeChart.BeginStreamRenderPass();   // R282at-B46: the bisect guard
                try
                {
                    if (!ChartSinkOff)
                    {
                        for (int ch = 0; ch < _sources.Length; ch++)
                        {
                            if (_sources[ch] == null) continue;
                            if (_chanVisible != null && ch < _chanVisible.Length
                                && !_chanVisible[ch]) continue;
                            ScopeChart.RenderStreamWindow(ch, spanWidth,
                                _liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,   // R282at-B17: the X-position rides the window (a positive position draws the line's window that much NEWER — the trace shifts right, an honest blank ahead of the live edge; the deskew already rides the data's own t0)
                                _sincFactor);
                            _seriesRewriteCount++;
                        }
                        // R282at A3: the math line rides the SAME rewrite law —
                        // the mirror feed lands on the drain tick, the window on
                        // the render tick. RenderStreamWindow early-returns
                        // harmless while math's mirror carries no grid yet; the
                        // rewrite counts in upd= exactly like a channel's.
                        if (_mathFormula != null)
                        {
                            ScopeChart.RenderStreamWindow(5, spanWidth,
                                _liveViewOffsetSeconds - MathXPosSeconds(), spanBudget,   // R282at-B17: the math line's own window offset
                                _sincFactor);
                            _seriesRewriteCount++;
                        }
                    }
                    _pullSpanWidthSeconds = redrawWidth;
                    _pullSpanOffsetSeconds = _liveViewOffsetSeconds;
                    _pullSpanSincFactor = _sincFactor;
                    _pullSpanRate = _activeSampleRate;
                    _pullSpanSlideSeconds = slideMax;   // R282at-B7: the span's own identity
                    _lastSpanRewriteTimestamp = rewriteNow;   // R282at-B7: the cadence's clock anchors at the rewrite
                }
                finally
                {
                    if (!ChartSinkOff) ScopeChart.EndStreamRenderPass();   // R282at-B46: the bisect guard — the anchors go stale; xs= latches
                }
                // R282at-B5: remember the DRAWN edge — the axis' own anchor
                // from here on (the pin basis below): the axis never
                // outruns its pixels, and the honest wire-lag (the pull +
                // frame quantum) shows in xq instead of a blank strip.
                double edgeNow;
                if (TryGetLiveEdgeX(out edgeNow))
                {
                    _drawnSpanRightSeconds = edgeNow + 1.0 / _activeSampleRate;
                }
            }
            // R67/R282f: the axis pins to the SAME right edge — and the
            // quake sampler reads AFTER the re-pin (R282at-B5, agent 1
            // F-3: the pre-pin read latched the PREVIOUS pass's stale
            // range for the whole census second — an observation artifact,
            // not a display fault; at a run start it also latched the
            // PREVIOUS RUN's range against the re-zeroed grid — the
            // +9.9..34 s one-frame maxima, agent 3 F-4/F-6. Both die with
            // the move: the census reports the axis the user SEES).
            double latestX;
            if (TryGetLiveEdgeX(out latestX))
            {
                double followWidth = redrawWidth;
                // R282at-B8: the offset's canonicalization (the sub-sample
                // snap + the history cap) moved ABOVE the span law — the
                // span identity and the axis now read the same canonical
                // form (the old post-identity mutations broke spanFresh
                // for nothing, agent 1).
                UpdateViewBadge();
                // R282ae: right is computed AFTER the cleanup and the cap —
                // the axis never pins on a pre-cleanup offset
                // R282at-B5: the basis is the DRAWN edge (the span's own
                // right at its last rewrite), not the mirror's newest —
                // the axis never outruns its pixels. Continuity survives
                // by construction: at each consumed pull BOTH the drawn
                // edge and sincePull move by the same quantum. Until the
                // run's first rewrite the old mirror basis holds.
                double right = !double.IsNaN(_drawnSpanRightSeconds)
                    ? _drawnSpanRightSeconds - liveOffset
                    : latestX + 1.0 / _activeSampleRate
                        - liveOffset;
                // R282at-B27 (his 2 ms/div verdict — «یک دهم سیگنال رو روی
                // چارت می‌بینم»): in a LIVE-FOLLOW view the axis may never
                // sit ahead of the live edge. The drawn-edge latch only
                // refreshes at rewrites, so a retention retarget mid-ladder
                // left it a whole window AHEAD of the fresh edge — the
                // blank-ahead his own census caught (xq=-55..-943 ms: the
                // window racing past the data, the trace a sliver at the
                // left). The clamp is the DSO's own law: the lead collapses
                // to one sample; the B5 behind-law is untouched.
                if (liveOffset <= 0 && _activeSampleRate > 0
                    && right > latestX + 1.0 / _activeSampleRate)
                {
                    right = latestX + 1.0 / _activeSampleRate;
                }
                // R282ai: THE PIN GUARD — a re-pin that moves the axis less
                // than a quarter sample does not touch it: every no-op pin
                // would schedule a render, and a render-scheduled pass
                // re-fires this hook — the self-sustaining storm that ate
                // his UI thread in the R282ah bench (rnd up to 831 inside
                // one starved counter window). The cadence half bounds the
                // pin rate at the display's own ceiling (64 fps). A healthy
                // 60 fps roll moves a whole frame interval per pin
                // (thousands of samples) and never meets either guard. The
                // jump escape reads the PER-PASS delta (a scroll or a
                // cleanup lands as one discontinuity — a storm's
                // ACCUMULATED slide is continuous motion, never a jump, so
                // the escape cannot be storm-abused); a pull or a span
                // refresh lands immediately (spanRefresh).
                double pinEps = _activeSampleRate > 0
                    ? 0.25 / _activeSampleRate : 0.0;
                double sincePinMs = _lastPinTimestamp == 0 ? 1e9
                    : 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - _lastPinTimestamp)
                        / System.Diagnostics.Stopwatch.Frequency;
                // R282aj (his «زلزله» bench — at 50 ms/div the axis mutated
                // 35-40 times/s, the bottom labels rolled too fast to
                // read): THE LABEL-STABILITY FLOOR. When one DIVISION of
                // motion (W/10) outlasts three pull intervals, the
                // inter-pull cadence pins can wait for a whole division —
                // the labels step at ~10/W per second instead of the frame
                // rate, and the pulls themselves (the spanRefresh escape,
                // below) still pin immediately, so the newest data never
                // hides longer than one pull gap (the R282ah honest price,
                // unchanged). BELOW the threshold the floor is inert —
                // every frame pins, exactly the R282ai law (his praised
                // smooth roll at the fast rungs; a fast window's racing
                // labels are the physics of real-time — the lever is the
                // knob, now good to 10 s/div).
                double pinFloorMotion = followWidth / 10.0;
                bool floorActive = pinFloorMotion >= 3.0 * Math.Max(0.048, lookahead);
                bool cadencePin = sincePinMs >= 15.625
                    && (!floorActive || Math.Abs(right - _lastPinnedRight) >= pinFloorMotion);
                bool pinNeeded = (!(Math.Abs(right - _lastPinnedRight) < pinEps)
                    || !(Math.Abs(followWidth - _lastPinnedWidth) < pinEps))
                    && (spanRefresh || cadencePin
                        || Math.Abs(right - _lastFrameRight) > followWidth * 0.25);
                _lastFrameRight = right;
                if (pinNeeded)
                {
                    ScopeChart.SetXRange(right - followWidth, right);
                    _lastPinnedRight = right;
                    _lastPinnedWidth = followWidth;
                    _lastPinTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
                    _viewPinCount++;
                }
                if (renderFence)
                {
                    Log.Info("render fence: DONE — fold + append + axis pin survived (window "
                        + KnobFormat.Engineering(spanWidth, "s") + ", x ["
                        + (right - followWidth).ToString("0.###", CultureInfo.InvariantCulture)
                        + " .. " + right.ToString("0.###", CultureInfo.InvariantCulture) + "]");
                }
                // R282at-B5: the quake sampler reads AFTER the pin — the
                // census reports the axis the user SEES this frame, never
                // the previous pass's stale range (agent 1 F-3).
                double qA, qB;
                if (ScopeChart.TryGetVisibleXRange(out qA, out qB) && qB > qA)
                {
                    double lagMs = 1000.0 * (qB - latestX);
                    if (lagMs < _axisLagMinMs) _axisLagMinMs = lagMs;
                    if (lagMs > _axisLagMaxMs) _axisLagMaxMs = lagMs;
                    _axisLagSamples++;
                }
                // R282at-B5 census srs=: the SERIES' own staleness — the
                // mirror's newest minus the drawn span's right. The
                // rewrite cadence's own number (agent 3 measured it
                // offline at median 110 ms / max 1442 ms; the generation
                // law bounds it by the pull + frame quantum).
                if (!double.IsNaN(_drawnSpanRightSeconds))
                {
                    double srsMs = 1000.0 * (latestX + 1.0 / _activeSampleRate
                        - _drawnSpanRightSeconds);
                    if (srsMs < 0) srsMs = 0;
                    if (srsMs > _seriesStalenessMaxMs) _seriesStalenessMaxMs = srsMs;
                    // R56 (F-15 phase 2): xsa= — the DIRECT bill, no clamp
                    // and no derivation: the axis's right edge minus the
                    // drawn span's right edge. The F-19 t=20s pathology
                    // (xq~0 while the honest gap was 1442 ms) reads as
                    // ITSELF here; a negative overhang ships RAW.
                    bool axisRead = ScopeChart.TryGetVisibleXRange(out qA, out qB);
                    if (axisRead && qB > _drawnSpanRightSeconds)
                    {
                        double xsaMs = 1000.0 * (qB - _drawnSpanRightSeconds);
                        _axisSeriesGapSamples++;
                        if (xsaMs > _axisSeriesGapMaxMs) _axisSeriesGapMaxMs = xsaMs;
                    }
                }
            }
        }

        /// <summary>R282aj (his «پهنای بافر ایکس رو بیشتر نمی کنه مثلا
        /// بیشتر از یک ثانیه ... پهنای بافر ایکس هم میشه بیشتر کن»
        /// order): the MIRROR target for the current follow width — the
        /// render reads the SPAN out of the truth ring, so the ring must
        /// HOLD the span: rate x (width + the slide reach + one sample) x
        /// 1.05, clamped [the R66 floor 131072, the 4M memory ceiling].
        /// At his 25 kS/s bench a 10 s window asks 264k — the old 131072
        /// ring left the left half of the screen empty; at 2 MS/s the
        /// ceiling bites and mir= names the honest shortfall.</summary>
        /// <summary>R282at-B7 (THE SPAN LAW — one law, one home): the slide
        /// the span must carry = the axis's own reach between rewrites,
        /// min(W/8, the rewrite quantum max(the pull interval, W/10)). The
        /// 48 ms fossil (3 x the 16 ms tick, the timer-owned era's number)
        /// starved the small windows' bucket share — at W=20 µs the span
        /// was 2400x the window and the fold gave the window 0.83 buckets
        /// (his census: ser=4 k/ch, vis=20 — one min/max pair for two
        /// cycles of his 100 kHz ARB = the triangle). The reach rides the
        /// window's own scale now: stride-1 folds at the small rungs, the
        /// walk cut ~95% at the mid rungs, the big rungs unchanged. The
        /// 0.048 floor mirrors the label-stability floor's own clamp.</summary>
        private double RollingSlideSeconds(double widthSeconds, double lookaheadSeconds)
        {
            if (widthSeconds <= 0) return 3.0 * TickIntervalMs / 1000.0;   // no window yet — the conservative pre-run shape
            if (lookaheadSeconds <= 0) lookaheadSeconds = TickIntervalMs / 1000.0;
            double reach = Math.Max(Math.Max(lookaheadSeconds, 0.048), widthSeconds / 10.0);
            return Math.Min(widthSeconds / 8.0, reach);
        }

        private int RollingMirrorTarget()
        {
            if (_activeSampleRate <= 0) return SimpleLineChart.StreamMirrorCapacity;
            double width = !double.IsNaN(_liveViewWidthSeconds) && _liveViewWidthSeconds > 0
                ? _liveViewWidthSeconds : _rollingWindowSeconds;
            if (width <= 0) width = _rollingWindowSeconds;
            if (width <= 0) return SimpleLineChart.StreamMirrorCapacity;
            double spanSeconds = width + RollingSlideSeconds(width, _drainStatsPublished.PullIntervalSeconds) + 1.0 / _activeSampleRate;   // R282at-B7: the span law's one home
            long target = (long)Math.Ceiling(_activeSampleRate * spanSeconds * 1.05) + 64;
            if (target < SimpleLineChart.StreamMirrorCapacity) target = SimpleLineChart.StreamMirrorCapacity;
            if (target > SimpleLineChart.MirrorMaxCapacity) target = SimpleLineChart.MirrorMaxCapacity;
            return (int)target;
        }

        /// <summary>R282aj: grow the retention for the CURRENT follow
        /// width — the mirror ring in place (history preserved) and the
        /// render FIFO's seed (the per-line swap lands at the next
        /// rewrite, the R104c armor). A no-op when the targets already
        /// hold.</summary>
        private void EnsureRollingRetention()
        {
            ScopeChart.GrowStreamMirrorCapacity(RollingMirrorTarget());   // R282at A4/B: post the asks — the EXECUTOR is the mirror's writer
            if (_drainWorker == null)
            {
                ScopeChart.ExecuteMirrorGrowAsks();   // no live worker: the UI executes its own asks (the worker's tick head owns them while it runs)
            }
            // R282at-B13 (agent 3's FIFO-ONCE): the render FIFO retarget is
            // GONE from the live path — every run starts at the fixed 2.10
            // Mpts ceiling (BeginFixedFifoStream) and never swaps a series
            // mid-run. The mirror's grow-in-place law stays (the retention
            // itself is untouched).
        }

        /// <summary>R282aj: the retention's own census number — the fill
        /// of the current window the mirror actually holds (the worst
        /// visible channel), 100 when it covers, the honest shortfall
        /// percent when the memory ceiling bites (his standing ask:
        /// every doubtful number on the line).</summary>
        private int RollingRetentionFillPercent()
        {
            double width = !double.IsNaN(_liveViewWidthSeconds) && _liveViewWidthSeconds > 0
                ? _liveViewWidthSeconds : _rollingWindowSeconds;
            if (_activeSampleRate <= 0 || width <= 0) return 100;
            long windowSamples = (long)Math.Ceiling(_activeSampleRate * width);
            long heldMin = long.MaxValue;
            for (int ch = 0; _sources != null && ch < _sources.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                if (_chanVisible != null && ch < _chanVisible.Length && !_chanVisible[ch]) continue;
                long held = ScopeChart.StreamMirrorHeld(ch);
                if (held < heldMin) heldMin = held;
            }
            if (heldMin == long.MaxValue || heldMin >= windowSamples) return 100;
            return (int)Math.Max(0, heldMin * 100 / Math.Max(1L, windowSamples));
        }

        private string _frameFaultSig;
        private long _frameFaultTicks;

        private void OnCompositionFrame(object sender, EventArgs e)
        {
            Enf.OcsFFT.Core.UiStallTrail.Mark("frame");   // R282at-B9: the frame's street, on the trail (before the dam — the coalesced skip leaves its own shape)
            if (_inCompositionPass) return;   // R282at-B8 (agent 1's dam): single-flight — a re-entrant Rendering callback coalesces into the pass already running
            _inCompositionPass = true;
            try
            {
            // R153 (his intermittent Single crash): a render pass that
            // runs against a half-torn-down session must never throw
            // INTO the compositor — the exception would surface from a
            // Rendering callback, outside any user action, and (native
            // half of the path) can take the process with it. One
            // catch, one throttled log line, the frame is skipped.
            try
            {
            _fps.Frame();
            // R282ah (the time-driven window): every render frame, the
            // rolling live view repositions — the sub-tick lag advances
            // the window with the wall clock between the data ticks (the
            // tick only anchors the clock at each pull). R282ai: the
            // frame's call owns ONLY the viewport pin (seriesRewrite =
            // false — the series belongs to the pull; the R282ah bench's
            // per-frame full rewrite put the draw pipeline at ~49% of
            // this thread and starved the data tick to 0.6/s)
            // R282at-B5 census pmax=: the composition pin path — the only
            // per-frame UI work that had NO instrument (agent 3 F-15).
            long pin0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_running) RenderRollingLiveView(false);
            double pinMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - pin0)
                / System.Diagnostics.Stopwatch.Frequency;
            if (pinMs > _pinPathMaxMs) _pinPathMaxMs = pinMs;
            }
            catch (Exception ex)
            {
                // R153: throttled — one line per distinct fault per 5 s,
                // never a per-frame I/O storm.
                long now = DateTime.UtcNow.Ticks;
                if (ex.GetType().FullName != _frameFaultSig
                    || now - _frameFaultTicks > 5 * TimeSpan.TicksPerSecond)
                {
                    _frameFaultSig = ex.GetType().FullName;
                    _frameFaultTicks = now;
                    try { Log.Warn("render frame fault (skipped): " + ex.GetType().Name + ": " + ex.Message); }
                    catch (Exception) { }
                    Enf.OcsFFT.Core.Diagnostics.CrashWatch.WriteReport(ex, "render frame");
                }
            }
            }
            finally
            {
                _inCompositionPass = false;   // R282at-B8: the dam clears only on the way out
                Enf.OcsFFT.Core.UiStallTrail.Mark("frame-end");   // R282at-B9
            }
        }

        // ==================================================================
        // .enfcap replay
        // ==================================================================
        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            if (_running)
            {
                Stop(null);
            }

            try
            {
                CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(dialog.FileName);
                if (header.SampleCount > BigFileLazySamples)
                {
                    // Keep the current owner until the new preview has
                    // actually been read. A file can disappear between the
                    // header and the bounded preview, even on the same path.
                    CaptureData previousCapture = _loadedCapture;
                    string previousBigPath = _loadedBigPath;
                    long previousBigCount = _loadedBigCount;
                    CaptureFile.CaptureHeaderInfo previousBigHeader = _loadedBigHeader;
                    string previousFileName = _loadedFileName;
                    // A new open invalidates cached or in-flight jobs even
                    // when its path is the same: the file may have changed.
                    RetireFileViewJobs();
                    // Deep memory: header-only open — the payload is NEVER
                    // fully loaded; views read slices straight from disk.
                    _loadedCapture = new CaptureData
                    {
                        SampleRateHz = header.SampleRateHz,
                        Samples = null,
                        SourceType = header.SourceType,
                        SourceParams = new Dictionary<string, object>(),
                        SchemaVersion = 1,
                        Interrupted = header.Interrupted,
                        Gaps = header.Gaps,
                        GapsTotalMissing = header.GapsTotalMissing,
                        GapsTruncated = header.GapsTruncated
                    };
                    _loadedBigPath = dialog.FileName;
                    _loadedBigCount = header.SampleCount;
                    _loadedBigHeader = header;
                    _loadedFileName = Path.GetFileName(dialog.FileName);
                    DisplayLoadedCapture();
                    if (_lazyDisplayFailed)
                    {
                        // The previous chart/window still owns its data.
                        // Never label or export that window as the failed
                        // new file. Its old caches/jobs stay retired.
                        _loadedCapture = previousCapture;
                        _loadedBigPath = previousBigPath;
                        _loadedBigCount = previousBigCount;
                        _loadedBigHeader = previousBigHeader;
                        _loadedFileName = previousFileName;
                        return;   // keep the actual preview failure visible
                    }
                    string lazyTriggerNotice = _lastTriggerStatus == "FILE trigger scan refused"
                        ? ConfigHint.Text : null;
                    // R27/V2 S6-01: the holes sentence — the header's own
                    // ledger, one line. The sparse preview can still
                    // bridge seams; its status explicitly names that limit.
                    string bigHoles = RecordingHolesSentence(
                        header.Gaps, header.GapsTotalMissing, header.GapsTruncated);
                    if (header.Interrupted)
                    {
                        // ReadHeader validates structure, not the payload
                        // checksum. Interruption can also mark an explicitly
                        // stopped prefix, not necessarily a checkpoint crash.
                        ConfigHint.Text = "Opened an INTERRUPTED recording — "
                            + header.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples declared in header; payload checksum not verified. Later samples may be missing."
                            + bigHoles;
                    }
                    else
                    {
                        ConfigHint.Text = "Opened the recording header only; payload checksum not verified." + bigHoles;
                    }
                    if (lazyTriggerNotice != null) ConfigHint.Text += "  ·  " + lazyTriggerNotice;
                    if (_refTriggerNote != null && !(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                        ConfigHint.Text += "  ·  " + _refTriggerNote;
                    return;
                }
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Could not open capture: " + ex.Message;
                return;
            }

            CaptureData loaded;
            try
            {
                // The first header only chose full vs lazy. The path can be
                // replaced before this load, so enforce the full-view cap
                // again in the reader before allocating its samples.
                loaded = CaptureFile.LoadBounded(dialog.FileName, BigFileLazySamples);
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Could not open capture: " + ex.Message;
                return;
            }

            RetireFileViewJobs();   // a successful full open is a new owner, even at the same path
            _loadedCapture = loaded;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            _loadedFileName = Path.GetFileName(dialog.FileName);
            DisplayLoadedCapture();
            string fullTriggerNotice = _lastTriggerStatus == "FILE trigger scan refused"
                ? ConfigHint.Text : null;
            // R27/V2 S6-01: the holes sentence (the same ledger, the full
            // load's own parse — one law, both paths).
            string holes = RecordingHolesSentence(loaded.Gaps, loaded.GapsTotalMissing, loaded.GapsTruncated);
            if (loaded.Interrupted)
            {
                // Load verified the stored payload, but interruption alone
                // does not prove how or exactly when the remaining run ended.
                ConfigHint.Text = "Opened an INTERRUPTED recording — "
                    + loaded.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " stored samples (payload checksum verified); later samples may be missing."
                    + holes;
            }
            else if (holes.Length > 0)
            {
                ConfigHint.Text = "Opened the recording." + holes;
            }
            if (fullTriggerNotice != null && ConfigHint.Text != fullTriggerNotice)
                ConfigHint.Text += "  ·  " + fullTriggerNotice;
            if (_refTriggerNote != null && !(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                ConfigHint.Text += "  ·  " + _refTriggerNote;
        }

        // This entry is intentionally file-only: the live tap does not yet
        // bind sample, rate, provenance and capture-boundary identity into
        // one snapshot. The previously opened file is named in the window;
        // it is never presented as the current live or triggered record.
        private void OnEresFile(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                ConfigHint.Text = "ERES file preview: stop the scope and open a verified analog .enfcap file; live data is not supported.";
                return;
            }
            if (IsLazyFileCapture)
            {
                ConfigHint.Text = "ERES file preview does not yet support lazy large-file views; open a fully loaded analog .enfcap file.";
                return;
            }
            if (_loadedCapture == null || _loadedCapture.Samples == null)
            {
                ConfigHint.Text = "ERES file preview: first open a verified single-channel analog .enfcap file.";
                return;
            }
            try
            {
                // Reuse the same conservative raw-provenance, loss-ledger,
                // rate and checksum-loader boundary as the file PSD path.
                // The bounded copy owns both samples and seam indices.
                Enf.OcsFFT.Core.Fft.WelchPsdCaptureSnapshot snapshot =
                    Enf.OcsFFT.Core.Fft.WelchPsdCaptureSnapshot.FromCapture(
                        _loadedCapture, 1 << 20, _loadedFileName);
                var window = new EresWindow(snapshot);
                window.Owner = this;
                window.Show();
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "ERES file preview refused: " + ex.Message;
            }
        }

        private bool IsLazyFileCapture
        {
            get { return _loadedBigPath != null && _loadedCapture != null && _loadedCapture.Samples == null; }
        }

        private void ShowGoControls(bool visible)
        {
            Visibility v = visible ? Visibility.Visible : Visibility.Collapsed;
            GoSampleLabel.Visibility = v;
            GoSampleBox.Visibility = v;
            GoSampleButton.Visibility = v;
        }

        /// <summary>Replace the file-owned measurement windows as one set.
        /// Capture files contain CH1 only: no earlier live channel or frozen
        /// record may survive as a second channel of this file. A null view
        /// denotes an empty file or display-only sparse preview.</summary>
        private void SetFileMeasurementWindow(double[] view, long retainedStart)
        {
            InvalidateSearchForNewWindow();
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                _deepWindow[ch] = null;
                _frozenRecord[ch] = null;
            }
            _deepWindow[0] = view;
            _deepWindowFullRate = view != null && view.Length > 0;
            _deepWindowFileStart = _deepWindowFullRate ? retainedStart : -1;
            _deepWindowFileSamples = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.Samples : null;
            _deepWindowFileRate = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.SampleRateHz : 0;
            for (int ch = 0; ch < _measurements.Length; ch++) _measurements[ch].Reset();
            if (_deepWindowFullRate) _measurements[0].Add(view);
        }

        // Do not infer an unreported gap, missing duration or physical
        // continuity. This protects only the main full-rate FILE trace;
        // Math, meters, Zoom and sparse previews have separate contracts.
        private void DrawFileWindowTrace(double[] view, long retainedStart, double fs, double t0)
        {
            _fileTraceNote = null;
            try
            {
                long fileCount = IsLazyFileCapture ? _loadedBigCount : _loadedCapture.Samples.LongLength;
                int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, retainedStart, view.Length);
                double[] transformed = Transform(0, view);
                if (seams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(transformed))
                {
                    ScopeChart.SetLineData(0, transformed, fs, t0, _profile.ScopeMaxPointsPerRender);
                    return;
                }
                int hidden = ScopeChart.SetCaptureTraceData(0, transformed, fs, t0,
                    _profile.ScopeMaxPointsPerRender, seams);
                _fileTraceNote = "Primary file Y-T trace: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                    + " coarse bucket(s) hidden; cursor/overview unavailable for this line; X-Y/persistence, Math and meter are not seam-aware.";
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(0);
                _fileTraceNote = "Primary file trace unavailable: " + ex.Message
                    + " X-Y/persistence, Math and meter are not seam-aware.";
            }
            finally { UpdateTraceNotices(); }
        }

        // Dedicated warning text is independent of ConfigHint. Transient
        // errors/progress cannot erase the limitations of the visible trace.
        private void UpdateTraceNotices()
        {
            if (CaptureTraceHint == null) return;
            string text = _fileTraceNote ?? "";
            if (_refDisplayNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _refDisplayNote;
            if (_zoomOn && _zoomTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _zoomTraceNote;
            if (_mathTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _mathTraceNote;
            CaptureTraceHint.Text = text;
            CaptureTraceHint.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void DisplayLoadedCapture()
        {
            if (_loadedCapture == null) return;
            if (IsLazyFileCapture)
            {
                DisplayLazyCapture();
                if (!_lazyDisplayFailed) ShowGoControls(true);
                return;
            }
            if (_loadedCapture.Samples == null || _loadedCapture.Samples.Length == 0)
            {
                // An empty file is still a new owner, not the old graph.
                SetFileMeasurementWindow(null, -1);
                _fileTraceNote = null;
                _zoomTraceNote = null;
                _mathTraceNote = null;
                _refDisplayNote = null; // ClearAll also detaches a previously drawn reference
                UpdateTraceNotices();
                _activeSampleRate = _loadedCapture.SampleRateHz;
                _lastWindowT0 = 0;
                _lastWindowSpanSeconds = 0;
                _triggerMode = true;
                ScopeChart.ClearAll();
                if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
                ShowGoControls(false);
                ConfigHint.Text = "File: " + _loadedFileName + " — no samples.";
                _lastTriggerStatus = "FILE empty";
                UpdateStatus();
                UpdateCursorReadout();
                DrawMath();
                return;
            }
            ShowGoControls(true);

            double[] samples = _loadedCapture.Samples;
            double fs = _loadedCapture.SampleRateHz;
            _activeSampleRate = fs;

            // In Triggered mode, align the view on the first edge found in
            // the FILE with the current trigger settings.
            double[] view = samples;
            int viewStart = 0;
            int pre = 0;
            bool aligned = false;
            string triggerNote = null;
            if (ModeCombo.SelectedIndex == 1 && samples.Length > 1)
            {
                // Replay the file through the stateful trigger (settings
                // parsed from the boxes; identical semantics to the live
                // path — edge uses EdgeStreamTrigger, proven equal to
                // EdgeTrigger.Find by the self-test).
                string parseError = null;
                int t = -1;
                IStreamTrigger fileTrigger = BuildFileTrigger(fs, ref parseError);
                if (fileTrigger != null && parseError == null)
                {
                    try
                    {
                        int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, samples.Length, 0, samples.Length);
                        var segmented = new SegmentedTrigger(fileTrigger, samples.Length, seams);
                        for (int i = 0; i < samples.Length && t < 0; i++)
                        {
                            // Delayed candidates report their observed start,
                            // but must never borrow state across a file seam.
                            long hit = segmented.Feed(i, samples[i]);
                            if (hit >= 0) t = (int)hit;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
                    {
                        t = -1;
                        triggerNote = "trigger scan refused: " + ex.Message;
                    }
                }
                else triggerNote = "trigger scan refused: "
                    + (parseError ?? "The current trigger family could not be built.");
                if (t >= 0)
                {
                    long window = WindowSamples(fs);
                    int wPre = (int)(window / 2);
                    int start = Math.Max(0, t - wPre);
                    int length = (int)Math.Min(samples.Length - start, window);
                    if (length >= 2)
                    {
                        view = new double[length];
                        Array.Copy(samples, start, view, 0, length);
                        viewStart = start;
                        pre = t - start;
                        aligned = true;
                    }
                }
            }

            _triggerMode = true; // static view semantics (fixed X window)
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = -pre / fs;
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, viewStart, fs, t0);
            SetFileMeasurementWindow(view, viewStart);   // retained-file index for later searches
            DrawReference();
            DrawMath();

            ConfigHint.Text = "File: " + _loadedFileName
                + "  ·  " + samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + (aligned ? "  ·  trigger-aligned view" : "  ·  full capture (decimated)")
                + (triggerNote == null ? "" : "  ·  " + triggerNote)
                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
            _lastTriggerStatus = triggerNote != null ? "FILE trigger scan refused"
                : aligned ? "FILE TRIGGER-ALIGNED" : "FILE full view";
            UpdateStatus();
            UpdateCursorReadout();   // stage 4.4: fresh window under the cursors
            if (_zoomOn) DrawZoom();
        }

        // ==================================================================
        // Status + measurements readout
        // ==================================================================
        private void OnStatusTick(object sender, EventArgs e)
        {
            Enf.OcsFFT.Core.UiStallTrail.Mark("ui-tick");   // R282at-B9: the census/status timer's own beat (the t=33 skip class — the timer starves inside a long handler)
            if (_running && _runDevice != null
                && Workbench.Current.IsDisabled(WorkbenchInstruments.Oscilloscope))
            {
                _autoPausedByMaxPerf = true;
                Stop("Paused while Logic Analyzer 20 MS/s Max-Perf owns the board.");
            }
            else if (_autoPausedByMaxPerf && !_running
                && !Workbench.Current.IsDisabled(WorkbenchInstruments.Oscilloscope)
                && (_deviceTeardown == null || _deviceTeardown.IsCompleted))
            {
                _autoPausedByMaxPerf = false;
                OnRunStop(this, new RoutedEventArgs());
            }
            if (PackedRawStatusText != null)
            {
                var board = _runDevice as Enf.OcsFFT.Transport.EnfDevice;
                string wire = board == null ? "wire: idle" : FormatPackedWireStatus(board.PackedWireObservation);
                if (PackedRawStatusText.Text != wire) PackedRawStatusText.Text = wire;
            }
            UpdateStatus();
            Enf.OcsFFT.Core.UiStallTrail.Mark("ui-tick-end");
        }

        /// <summary>R180/R256: the file path honours the coupling — and
        /// since R256 AC is the SAME causal DC-blocker the live stream
        /// uses (ONE engine, never two truths); the whole-file mean shift
        /// is retired. fs sizes the AC pole.</summary>
        private IStreamTrigger BuildFileTrigger(double fs, ref string parseError)
        {
            int type = Math.Max(0, TrigTypeCombo.SelectedIndex);
            double level = Parse(TrigLevelBox.Text, 0, ref parseError, "trigger level");
            int edgeIndex = TrigEdgeCombo.SelectedIndex;
            TriggerEdge edge = edgeIndex == 1 ? TriggerEdge.Falling
                : edgeIndex == 2 ? TriggerEdge.Both : TriggerEdge.Rising;
            int couplingIndex = Math.Max(0, TrigCouplingCombo.SelectedIndex);
            TriggerCoupling coupling = couplingIndex == 1 ? TriggerCoupling.AC
                : couplingIndex == 2 ? TriggerCoupling.NoiseReject
                : couplingIndex == 3 ? TriggerCoupling.HfReject
                : TriggerCoupling.DC;
            double band = 0.05;
            int stable = 2;
            if (coupling == TriggerCoupling.NoiseReject)
            {
                band = Parse(TrigRejectBox.Text, 0.05, ref parseError, "noise-reject band");
                if (parseError == null && band <= 0) parseError = "noise-reject band must be > 0";
            }
            if (coupling == TriggerCoupling.HfReject)
            {
                stable = ParseInt(TrigRejectBox.Text, 2, 1, 1000000, ref parseError, "HF-reject width");
            }
            double lower = Parse(TrigLowerBox.Text, 0.1, ref parseError, "trigger lower level");
            double upper = Parse(TrigUpperBox.Text, 0.7, ref parseError, "trigger upper level");
            double pmin = Parse(PulseMinBox.Text, 0.0001, ref parseError, "pulse width");
            double pmax = Parse(PulseMaxBox.Text, 0.001, ref parseError, "pulse width max");
            double holdoff = type == 0 || type == 2
                ? 0
                : Parse(TrigHoldoffBox.Text, 0, ref parseError, "trigger holdoff");
            PulseCondition cond = PulseCondCombo.SelectedIndex == 1 ? PulseCondition.GreaterThan
                : PulseCondCombo.SelectedIndex == 2 ? PulseCondition.InRange
                : PulseCondCombo.SelectedIndex == 3 ? PulseCondition.OutOfRange
                : PulseCondition.LessThan;
            try
            {
                switch (type)
                {
                    case 11:
                        parseError = "Setup & hold is a live two-channel trigger — not available on a single-channel file replay.";
                        return null;
                    case 1:
                        return new WaveformRuleStream(PulseWidthRule(level, edge, cond, pmin, pmax), fs, holdoff);
                    case 2:
                        return new WindowTrigger(lower, upper,
                            WindowEventCombo.SelectedIndex == 1 ? WindowEvent.Exit : WindowEvent.Enter);
                    case 3:
                        return new WaveformRuleStream(RuntRule(lower, upper,
                            RuntDirCombo.SelectedIndex == 1 ? RuntDirection.Negative : RuntDirection.Positive),
                            fs, holdoff);
                    case 4:
                    {
                        double gmax = Parse(GlitchMaxBox.Text, 0.0001, ref parseError, "glitch limit");
                        WaveformPolarity polarity = GlitchPolarityCombo.SelectedIndex == 1
                            ? WaveformPolarity.Negative
                            : GlitchPolarityCombo.SelectedIndex == 2 ? WaveformPolarity.Either
                            : WaveformPolarity.Positive;
                        return new WaveformRuleStream(GlitchRule(level, polarity, gmax), fs, holdoff);
                    }
                    case 5:
                    {
                        double timeout = Parse(TimeoutBox.Text, 0.001, ref parseError, "timeout");
                        return new WaveformRuleStream(TimeoutRule(level, timeout), fs, holdoff);
                    }
                    case 6:
                    {
                        int nth = ParseInt(NthCountBox.Text, 2, 1, 1000000, ref parseError, "nth edge count");
                        return new WaveformRuleStream(NthEdgeRule(level, edge, nth), fs, holdoff);
                    }
                    case 7:
                    case 8:
                    {
                        double rmin = Parse(RfMinBox.Text, 0, ref parseError, "rise/fall lower bound");
                        double rmax = Parse(RfMaxBox.Text, 0.0001, ref parseError, "rise/fall upper bound");
                        return new WaveformRuleStream(RiseFallTimeRule(type == 7, lower, upper, rmin, rmax), fs, holdoff);
                    }
                    case 9:
                    case 10:
                    {
                        double levelA = Parse(CmbLevelABox.Text, 0.5, ref parseError, "A level");
                        double levelB = Parse(CmbLevelBBox.Text, 0.5, ref parseError, "B level");
                        bool risingA = CmbEdgeACombo.SelectedIndex != 1;
                        bool risingB = CmbEdgeBCombo.SelectedIndex != 1;
                        IStreamTrigger arm = new WaveformRuleStream(EdgeRule(levelA, risingA), fs, 0);
                        IStreamTrigger fire = new WaveformRuleStream(EdgeRule(levelB, risingB), fs, 0);
                        if (type == 9)
                        {
                            double window = double.PositiveInfinity;
                            string windowText = (CmbWindowBox.Text ?? "").Trim();
                            if (windowText.Length > 0
                                && !windowText.Equals("inf", StringComparison.OrdinalIgnoreCase)
                                && windowText != "∞")
                            {
                                window = Parse(windowText, double.PositiveInfinity, ref parseError, "A-B window");
                            }
                            return new SequenceTrigger(arm, fire, window, fs, holdoff);
                        }
                        int events = ParseInt(CmbEventsBox.Text, 2, 1, 1000000, ref parseError, "event count");
                        return new EventCountTrigger(arm, fire, events, fs, holdoff);
                    }
                    default:
                        if (coupling == TriggerCoupling.DC)
                        {
                            return new EdgeStreamTrigger(level, edge);
                        }
                        // AC/NoiseReject/HfReject — the one coupled engine
                        return new EdgeStreamTrigger(level, edge, coupling, band, stable, fs);
                }
            }
            catch (ArgumentException ex)
            {
                // The unified engine refuses invalid combinations (e.g.
                // lower >= upper for runt); the replay then falls back to
                // the unaligned view instead of crashing.
                parseError = ex.Message;
                return null;
            }
        }

        /// <summary>R180: the AC-coupling level shift for the FILE path —
        /// the whole file's mean (0 for every other coupling mode).</summary>
        // ==================================================================
        // R255-b (ENF's ruling, said several times: "the trigger panel is
        // test-only junk - take the test stuff OUT"): the R172 proof pack
        // (the synthetic 300 ms reference waveform, its 13-family golden
        // table, Load signal / Run check) is RETIRED from this window —
        // the panel is a REAL-DATA surface now. The comparison data and
        // its coverage still live in Core (TriggerProof) and in the
        // console self-test (TriggerProofTests, 19335), untouched.

        // ==================================================================
        // R173 (E4.7): SEARCH & MARK + THE ZONE TOGGLE - the last piece of
        // the trigger-UI adoption. Mark all: every fire of the CURRENT
        // trigger family on the shown window (the stream semantics - the
        // marks are where the trigger would fire). Zone-qualify: only the
        // fires whose zone (seconds after the fire, display volts) is
        // entered / untouched qualify - the R154 zone engine, at last on
        // a UI. The zone volt bounds are DISPLAY units (the mask
        // convention); the trigger itself always feeds RAW samples.
        // ==================================================================
        private bool _searchHasDisplayedResult;

        // Marks belong to the shown sample window, not merely the time axis.
        // A new capture/slice/file must retire them without touching other
        // annotation owners. This does not alter acquisition or measurements.
        private void InvalidateSearchForNewWindow()
        {
            if (!_searchHasDisplayedResult) return;
            _searchHasDisplayedResult = false;
            if (ScopeChart != null) ScopeChart.ClearPointMarkers("scope.search");
            if (SearchStatusText != null) SearchStatusText.Text = "Search cleared: the shown window changed; mark again.";
        }

        private void RefuseTriggerSearch(string reason)
        {
            // A refusal must not leave earlier marks looking like a result
            // for the current file, trigger or zone.
            _searchHasDisplayedResult = false;
            ScopeChart.ClearPointMarkers("scope.search");
            SearchStatusText.Text = "Search: refused.";
            ConfigHint.Text = "Search refused: " + reason;
        }

        private void OnSearchMarkAll(object sender, RoutedEventArgs e)
        {
            if (_running && !_triggerMode)
            {
                RefuseTriggerSearch("Rolling has no fixed window to search - stop it, or switch to trigger mode (its window is stable while it runs).");
                return;
            }
            if (DisplayMode != 0)
            {
                RefuseTriggerSearch("Search needs the YT (time) display.");
                return;
            }
            // R282j (his evaluation item «NTH/RISETIME/FALLTIME/A&B
            // مارک نمی‌کنن»): the search fed CH1's window UNCONDITIONALLY
            // while the trigger rides its own channel combo — a CH2
            // trigger searched CH1's trace with CH2's rule (wrong marks,
            // or none). The window is the TRIGGER channel's now.
            int searchChannel = TrigChannelCombo == null ? 0
                : Math.Max(0, TrigChannelCombo.SelectedIndex);
            if (searchChannel >= _deepWindow.Length) searchChannel = 0;
            double[] view = _deepWindow[searchChannel];
            if (view == null || view.Length < 2)
            {
                RefuseTriggerSearch("Nothing to search yet - take a triggered window (Single) or load a capture first.");
                return;
            }
            if (!_deepWindowFullRate)
            {
                RefuseTriggerSearch("The decimated full view is not searchable - jump to a sample (Go) or use the trigger-aligned view first.");
                return;
            }
            double fs = _activeSampleRate;
            string parseError = null;
            IStreamTrigger trigger = BuildFileTrigger(fs, ref parseError);
            if (trigger == null || parseError != null)
            {
                RefuseTriggerSearch(parseError ?? "The current trigger family could not be built.");
                return;
            }
            int[] seams = new int[0];
            try
            {
                if (!_running && _loadedCapture != null)
                {
                    if (searchChannel != 0 || _deepWindowFileStart < 0)
                        throw new InvalidDataException("the shown file window has no retained-file index for this channel.");
                    long fileCount = IsLazyFileCapture ? _loadedBigCount
                        : (_loadedCapture.Samples == null ? 0 : _loadedCapture.Samples.LongLength);
                    seams = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount,
                        _deepWindowFileStart, view.Length);
                }
                trigger = new SegmentedTrigger(trigger, view.Length, seams);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
            {
                RefuseTriggerSearch(ex.Message);
                return;
            }
            var segmented = (SegmentedTrigger)trigger;
            var fires = new List<long>();
            try
            {
                for (long i = 0; i < view.Length; i++)
                {
                    // R182: the REPORTED position, not the confirming sample.
                    long hit = segmented.Feed(i, view[(int)i]);
                    if (hit >= 0) fires.Add(hit);
                }
            }
            catch (InvalidOperationException ex)
            {
                RefuseTriggerSearch(ex.Message);
                return;
            }

            var times = new List<double>();
            int vetoed = 0, incompleteZones = 0;
            if (ZoneQualifyCheck.IsChecked == true)
            {
                string zoneError = null;
                double zs = Parse(ZoneStartBox.Text, 0, ref zoneError, "zone start");
                double ze = Parse(ZoneEndBox.Text, 0.001, ref zoneError, "zone end");
                double zmin = Parse(ZoneMinBox.Text, 0, ref zoneError, "zone min");
                double zmax = Parse(ZoneMaxBox.Text, 10, ref zoneError, "zone max");
                // Validate before iterating candidates: a missing hit or a
                // seam-incomplete zone must not hide invalid input bounds.
                if (zoneError == null && (double.IsNaN(zs) || double.IsInfinity(zs)
                    || double.IsNaN(ze) || double.IsInfinity(ze) || ze <= zs
                    || double.IsNaN(zmin) || double.IsInfinity(zmin)
                    || double.IsNaN(zmax) || double.IsInfinity(zmax) || zmax < zmin
                    || double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0
                    || double.IsInfinity(zs * fs) || double.IsInfinity(ze * fs)))
                    zoneError = "bounds and sample offsets must be finite, sample rate positive, end after start, and max >= min.";
                if (zoneError != null)
                {
                    RefuseTriggerSearch("Zone: " + zoneError);
                    return;
                }
                var zones = new List<MaskSegment>();
                zones.Add(new MaskSegment
                {
                    StartSeconds = zs,
                    EndSeconds = ze,
                    MinValue = zmin,
                    MaxValue = zmax
                });
                ZoneCondition condition = ZoneCondCombo.SelectedIndex == 1
                    ? ZoneCondition.MustNotEnter
                    : ZoneCondition.MustEnter;
                double[] displayView = Transform(searchChannel, view);   // display volts (the mask convention)
                foreach (long fire in fires)
                {
                    bool qualifies;
                    try
                    {
                        int first, last;
                        segmented.BoundsAt((int)fire, out first, out last);
                        if (!segmented.ZoneWithinSegment((int)fire, zs, ze, fs))
                        {
                            // Both zone modes are indeterminate when the
                            // requested span crosses a declared gap.
                            incompleteZones++;
                            continue;
                        }
                        qualifies = ZoneTrigger.Qualifies(displayView, fs, zones, condition,
                            (int)fire, first, last);
                    }
                    catch (ArgumentException ex)
                    {
                        RefuseTriggerSearch("Zone: " + ex.Message);
                        return;
                    }
                    if (qualifies) times.Add(_lastWindowT0 + fire / fs);
                    else vetoed++;
                }
            }
            else
            {
                foreach (long fire in fires)
                {
                    times.Add(_lastWindowT0 + fire / fs);
                }
            }

            ScopeChart.ClearPointMarkers("scope.search");
            _searchHasDisplayedResult = true;
            if (times.Count > 0)
            {
                var labels = new string[times.Count];
                for (int k = 0; k < labels.Length; k++)
                {
                    labels[k] = "\u25B2";   // the fire mark
                }
                ScopeChart.SetPointMarkers("scope.search", times.ToArray(), labels);
            }
            SearchStatusText.Text = "Search: " + times.Count.ToString(CultureInfo.InvariantCulture)
                + " fire(s) of '" + TriggerFamilyName(Math.Max(0, TrigTypeCombo.SelectedIndex))
                + "' marked on the shown window"
                + (vetoed > 0
                    ? " (" + vetoed.ToString(CultureInfo.InvariantCulture) + " vetoed by the zone)"
                    : "")
                + (incompleteZones > 0
                    ? " (" + incompleteZones.ToString(CultureInfo.InvariantCulture) + " zone(s) incomplete across a declared gap)"
                    : "")
                + (seams.Length > 0
                    ? " (trigger reset at declared seams; retained-sample positions, missing time not reconstructed)"
                    : "")
                // Marks are valid for this capture only; a new displayed
                // window clears them rather than presenting a stale result.
                + (_running && _triggerMode
                    ? " (capture #" + _captureCount.ToString(CultureInfo.InvariantCulture)
                      + "; marks clear on the next window)"
                    : "")
                // R282j (his «NTH/RISETIME/FALLTIME/A&B مارک نمی‌کنن» —
                // the honest empty): a zero-fire search now SAYS ITS
                // ARITHMETIC instead of a bare 0. The measured walls on a
                // one-cycle-per-window bench (python-twinned before this
                // shipped): NthEdge N=2 needs TWO directed crossings in
                // the window; rise/fall defaults 0..100 µs cannot match a
                // 50 Hz sine's 0.1→0.7 V span of 1.333 ms; A→N×B needs N
                // B-crossings after the arm. The engine was never broken —
                // the numbers just never reached the user.
                + (times.Count == 0 && seams.Length == 0 ? SearchEmptyWhy(fs, view, searchChannel) : "")
                + ".";
        }

        /// <summary>R282j: the zero-fire search's arithmetic, said out
        /// loud (the honest-numbers law — a bare "0 fire(s)" taught
        /// nothing while the families looked dead on the bench). Mirrors
        /// the ENGINE's own machines (hysteresis 0 — the advanced
        /// families' boxes carry no hysteresis knob).</summary>
        private string SearchEmptyWhy(double fs, double[] view, int ch)
        {
            int type = Math.Max(0, TrigTypeCombo == null ? 0 : TrigTypeCombo.SelectedIndex);
            string err = null;
            if (type == 6)
            {
                // Nth edge: the window's directed crossings vs N
                double level = Parse(TrigLevelBox.Text, 0, ref err, "trigger level");
                int nth = ParseInt(NthCountBox.Text, 2, 1, 1000000, ref err, "nth edge count");
                int edge = TrigEdgeCombo == null ? 0 : TrigEdgeCombo.SelectedIndex;
                bool rising = edge != 1;
                if (err == null)
                {
                    int crossings = CountDirectedCrossings(view, level, rising);
                    if (edge == 2) crossings += CountDirectedCrossings(view, level, false);
                    if (crossings < nth)
                    {
                        string direction = edge == 2 ? "rising/falling" : rising ? "rising" : "falling";
                        return " \u2014 CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + "'s window holds " + crossings.ToString(CultureInfo.InvariantCulture)
                            + " " + direction + " crossing(s) at "
                            + level.ToString("0.###", CultureInfo.InvariantCulture) + " V; N="
                            + nth.ToString(CultureInfo.InvariantCulture) + " fires on every "
                            + OrdinalWord(nth) + " \u2014 widen the window (s/div) or lower N";
                    }
                }
            }
            else if (type == 7 || type == 8)
            {
                // rise/fall: the measured Low<->High transition vs the bounds
                double low = Parse(TrigLowerBox.Text, 0.1, ref err, "trigger lower level");
                double high = Parse(TrigUpperBox.Text, 0.7, ref err, "trigger upper level");
                double rmin = Parse(RfMinBox.Text, 0, ref err, "rise/fall lower bound");
                double rmax = Parse(RfMaxBox.Text, 0.0001, ref err, "rise/fall upper bound");
                if (err == null && low < high)
                {
                    double spanMs;
                    bool complete = FirstTransitionSpanMs(view, fs, low, high, type == 7, out spanMs);
                    if (!complete)
                    {
                        return " \u2014 CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + "'s window holds no complete " + (type == 7 ? "rise" : "fall") + " "
                            + low.ToString("0.###", CultureInfo.InvariantCulture) + "\u2192"
                            + high.ToString("0.###", CultureInfo.InvariantCulture)
                            + " V transition lives in the window \u2014 the levels never pair up here";
                    }
                    bool inside = spanMs * 0.001 >= rmin && spanMs * 0.001 <= rmax;
                    if (!inside)
                    {
                        return " \u2014 CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + "'s " + (type == 7 ? "rise" : "fall") + " "
                            + low.ToString("0.###", CultureInfo.InvariantCulture) + "\u2192"
                            + high.ToString("0.###", CultureInfo.InvariantCulture) + " V measures "
                            + spanMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms; the bounds are "
                            + (rmin * 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + ".."
                            + (rmax * 1000.0).ToString("0.###", CultureInfo.InvariantCulture)
                            + " \u00b5s \u2014 widen the bounds (Rf max) or narrow the levels";
                    }
                }
            }
            else if (type == 9 || type == 10)
            {
                // A\u2192B: the B crossings available after the first A arm
                double levelA = Parse(CmbLevelABox.Text, 0.5, ref err, "A level");
                double levelB = Parse(CmbLevelBBox.Text, 0.5, ref err, "B level");
                bool risingA = CmbEdgeACombo == null || CmbEdgeACombo.SelectedIndex != 1;
                bool risingB = CmbEdgeBCombo != null && CmbEdgeBCombo.SelectedIndex != 1;
                int events = type == 10
                    ? ParseInt(CmbEventsBox.Text, 2, 1, 1000000, ref err, "combo events")
                    : 1;
                if (err == null)
                {
                    int aCount = CountDirectedCrossings(view, levelA, risingA);
                    int longestRun = LongestBRunAfterArm(view, levelA, risingA, levelB, risingB);
                    if (aCount == 0)
                    {
                        return " \u2014 CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + ": the A arm (" + levelA.ToString("0.###", CultureInfo.InvariantCulture)
                            + " V " + (risingA ? "rising" : "falling") + ") never crosses in the window";
                    }
                    if (longestRun < events)
                    {
                        return " \u2014 CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + ": the A arm fires but the longest B run (" 
                            + levelB.ToString("0.###", CultureInfo.InvariantCulture)
                            + " V " + (risingB ? "rising" : "falling")
                            + ") between two A arms is " + longestRun.ToString(CultureInfo.InvariantCulture)
                            + (type == 10
                                ? "; N=" + events.ToString(CultureInfo.InvariantCulture)
                                  + " needs " + events.ToString(CultureInfo.InvariantCulture)
                                  + " BEFORE the next A restarts the count \u2014 lower N, or make B fire twice before A arms again"
                                : " \u2014 no B follows an A arm inside the window; widen the window (s/div)");
                    }
                }
            }
            return "";   // the other families have no wall to name here
        }

        /// <summary>The engine's own crossing machine at hysteresis 0: how
        /// many directed crossings the window holds.</summary>
        private static int CountDirectedCrossings(double[] view, double level, bool rising)
        {
            if (view == null || view.Length < 2) return 0;
            bool high = view[0] >= level;
            int count = 0;
            for (int i = 1; i < view.Length; i++)
            {
                if (!high && view[i] >= level)
                {
                    high = true;
                    if (rising) count++;
                }
                else if (high && view[i] <= level)
                {
                    high = false;
                    if (!rising) count++;
                }
            }
            return count;
        }

        /// <summary>The LONGEST run of B-direction crossings between two
        /// A arms (the A\u2192B availability under the engine's own
        /// restart law: the LATEST A re-arms and RESTARTS the count, so
        /// on an alternating A-B-A-B signal the count never passes 1 —
        /// the run length, not the total, is what N compares against).
        /// Both machines run together, exactly like the combo triggers'
        /// children.</summary>
        private static int LongestBRunAfterArm(double[] view,
            double levelA, bool risingA, double levelB, bool risingB)
        {
            if (view == null || view.Length < 2) return 0;
            bool highA = view[0] >= levelA;
            bool highB = view[0] >= levelB;
            bool armed = false;
            int sinceArm = 0;
            int longest = 0;
            for (int i = 1; i < view.Length; i++)
            {
                if (!highA && view[i] >= levelA)
                {
                    highA = true;
                    if (risingA)
                    {
                        if (longest < sinceArm) longest = sinceArm;
                        sinceArm = 0;   // the LATEST A restarts the count
                        armed = true;
                    }
                }
                else if (highA && view[i] <= levelA)
                {
                    highA = false;
                    if (!risingA)
                    {
                        if (longest < sinceArm) longest = sinceArm;
                        sinceArm = 0;   // the LATEST A restarts the count
                        armed = true;
                    }
                }
                if (!highB && view[i] >= levelB)
                {
                    highB = true;
                    if (armed && risingB) sinceArm++;
                }
                else if (highB && view[i] <= levelB)
                {
                    highB = false;
                    if (armed && !risingB) sinceArm++;
                }
            }
            if (longest < sinceArm) longest = sinceArm;   // the tail run counts too
            return longest;
        }

        /// <summary>The R170 two-level machine at hysteresis 0: the FIRST
        /// complete Low\u2192High (rise) or High\u2192Low (fall) span, in ms.
        /// False when no complete transition lives in the window.</summary>
        private static bool FirstTransitionSpanMs(double[] view, double fs,
            double low, double high, bool rise, out double spanMs)
        {
            spanMs = 0;
            if (view == null || view.Length < 2) return false;
            bool highLow = view[0] >= low;
            bool highHigh = view[0] >= high;
            long anchor = -1;
            for (int i = 1; i < view.Length; i++)
            {
                bool riseLow = !highLow && view[i] >= low;
                bool fallLow = highLow && view[i] <= low;
                bool riseHigh = !highHigh && view[i] >= high;
                bool fallHigh = highHigh && view[i] <= high;
                if (riseLow) { highLow = true; if (rise) anchor = i; }
                else if (fallLow) { highLow = false; }
                if (riseHigh) { highHigh = true; }
                else if (fallHigh) { highHigh = false; if (!rise) anchor = i; }
                if (rise && riseHigh && anchor >= 0)
                {
                    spanMs = (i - anchor) / fs * 1000.0;
                    return true;
                }
                if (!rise && fallLow && anchor >= 0)
                {
                    spanMs = (i - anchor) / fs * 1000.0;
                    return true;
                }
            }
            return false;
        }

        private static string OrdinalWord(int n)
        {
            if (n == 1) return "1st";
            if (n == 2) return "2nd";
            if (n == 3) return "3rd";
            return n.ToString(CultureInfo.InvariantCulture) + "th";
        }

        private void OnSearchClearMarks(object sender, RoutedEventArgs e)
        {
            _searchHasDisplayedResult = false;
            ScopeChart.ClearPointMarkers("scope.search");
            SearchStatusText.Text = "";
        }

        private void OnZoneQualifyChanged(object sender, RoutedEventArgs e)
        {
            if (ZoneRow == null) return;   // during InitializeComponent
            ZoneRow.IsEnabled = ZoneQualifyCheck.IsChecked == true;
        }

        /// <summary>
        /// Stage 4.7: big capture (header-only open). Triggered mode scans
        /// the payload in disk chunks through the stateful trigger; the
        /// window and the decimated full view are loaded as slices — the
        /// payload is never fully in RAM.
        /// R22/V2 S7-02: the scan is a BACKGROUND JOB now (the Core
        /// LazyTriggerScan engine on Task.Run — the OnDeepMeasure
        /// pattern); the UI thread never walks the payload. The
        /// decimated full view renders IMMEDIATELY (bounded strided
        /// reads); the aligned window lands via the Dispatcher when the
        /// scan still owns the screen. The hit is CACHED per (file,
        /// trigger fingerprint): a V/div re-render reuses it and never
        /// re-reads the disk.
        /// </summary>
        private void DisplayLazyCapture()
        {
            _lazyDisplayFailed = false;
            double fs = _loadedCapture.SampleRateHz;
            long count = _loadedBigCount;

            // ---- the scan decision (R22): who serves this render? ----
            bool wantScan = ModeCombo.SelectedIndex == 1 && count > 1;
            string fingerprint = null;
            bool matchesCache = false;
            bool matchesInFlight = false;
            if (wantScan)
            {
                fingerprint = FileTriggerFingerprint();
                matchesCache = _lazyScanPath != null
                    && _loadedBigPath == _lazyScanPath && count == _lazyScanCount
                    && fingerprint == _lazyScanFingerprint;
                matchesInFlight = _lazyScanRunPath != null
                    && _loadedBigPath == _lazyScanRunPath && count == _lazyScanRunCount
                    && fingerprint == _lazyScanRunFingerprint;
            }
            if (wantScan && !matchesCache && !matchesInFlight)
            {
                // a NEW scan must own the screen (StartLazyTriggerScan
                // retires any older job itself); a parse failure leaves
                // the honest full view — the old law
                StartLazyTriggerScan(fingerprint, fs, count);
                matchesInFlight = _lazyScanRunPath != null;
                // A failed preflight is cached synchronously, so the
                // preview must report it on this same render.
                matchesCache = _lazyScanPath != null && _loadedBigPath == _lazyScanPath
                    && count == _lazyScanCount && fingerprint == _lazyScanFingerprint;
            }
            else if (!wantScan || matchesCache)
            {
                // no scan wanted, or the cached hit already serves this
                // render: any in-flight job for another identity is retired
                RetireLazyScan();
            }
            // (matchesInFlight: the running job keeps the screen's upgrade
            // path — a re-render never restarts a walk it can simply await)

            if (wantScan && matchesCache && _lazyScanHit >= 0
                && ApplyLazyTriggerWindow(_lazyScanHit, fs, count))
            {
                // the cached scan already placed the window — a bounded
                // reload of exactly that window, no payload walk
                return;
            }

            // R108 (S17a-04): the synchronous full view — the instant
            // ALIASED placeholder (bounded strided reads; the UI thread
            // never walks the payload — the R22 law) unless the cached
            // envelope already serves this identity; the truth pass (the
            // envelope: per-bucket extremes at their true indices, payload
            // checksum verified en route) runs in the background and lands
            // through the generation gate — also the honest placeholder
            // while a background scan runs
            double[] view = null;
            int stride = 1;
            long[] envIndices = null;
            string tierNote;
            bool envCached = _deepEnvPath != null
                && _loadedBigPath == _deepEnvPath
                && _profile.ScopeMaxPointsPerRender == _deepEnvMaxPoints
                && _deepEnvValues != null && _deepEnvIndices != null
                && _deepEnvValues.Length == _deepEnvIndices.Length;
            if (envCached)
            {
                view = _deepEnvValues;
                envIndices = _deepEnvIndices;
                stride = _deepEnvStride;
                tierNote = "full view: largest |sample| per bucket (clean buckets only; payload checksum verified when read)";
            }
            else
            {
                try
                {
                    view = CaptureFile.LoadDecimatedStridedChecked(_loadedBigPath,
                        _profile.ScopeMaxPointsPerRender, _loadedBigHeader, out stride);
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                    || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
                {
                    // A trigger scan may already have started for this
                    // failed owner. Retire it before restoring/retaining a
                    // prior view, so its late delivery cannot take over.
                    RetireFileViewJobs();
                    _lazyDisplayFailed = true;
                    ConfigHint.Text = "File preview unavailable: " + ex.Message;
                    return;   // keep the previous chart; no samples were installed
                }
                tierNote = "preview: 1 of every " + stride + " (aliased)";
                if (_deepEnvFailPath == _loadedBigPath
                    && _deepEnvFailMaxPoints == _profile.ScopeMaxPointsPerRender)
                {
                    tierNote += " — envelope unavailable: " + _deepEnvFailMessage + "; unverified preview stays";
                }
                else
                {
                    StartDeepEnvelope(fs, count);
                }
            }
            double xEnd = (double)count / fs;
            if (double.IsNaN(xEnd) || double.IsInfinity(xEnd))
            {
                RetireFileViewJobs();
                _lazyDisplayFailed = true;
                ConfigHint.Text = "File preview unavailable: the time range is not finite.";
                return;
            }
            {
                // Commit the view state only after the read succeeds. A
                // failed preview must not change the old chart's rate,
                // mode or graticule while preserving its pixels.
                _activeSampleRate = fs;
                _triggerMode = true;
                ApplyGraticule();
                ScopeChart.ClearAll();
                // Drawn samples at their TRUE positions (the envelope) or
                // stride apart (the placeholder) — parametric X grid.
                double[] xs = new double[view.Length];
                for (int i = 0; i < view.Length; i++)
                {
                    xs[i] = (envIndices != null
                        ? (double)envIndices[i] : (double)(i * stride)) / fs;
                }
                ScopeChart.SetXRange(0, xEnd);
                if (envCached)
                {
                    try { ScopeChart.SetCaptureSparseData(0, xs, Transform(0, view)); }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        ScopeChart.ClearLine(0);
                        // ClearAll has retired the displayed trace: stale
                        // full-rate analysis and Zoom must not survive it.
                        _deepGeneration++;
                        SetFileMeasurementWindow(null, -1);
                        _fileTraceNote = "Protected sparse view unavailable: " + ex.Message;
                        DrawReference();
                        DrawMath();
                        if (_zoomOn) DrawZoom();
                        ConfigHint.Text = _fileTraceNote;
                        UpdateTraceNotices();
                        return;
                    }
                    _fileTraceNote = "Verified sparse display: " + _deepEnvHiddenBuckets
                        + " mixed buckets hidden, " + _deepEnvEdgeBreakBuckets + " declared edge breaks. "
                        + "Unreported gaps remain unknown; use Go for a full-rate window.";
                }
                else
                {
                    ScopeChart.SetParametricData(0, xs, Transform(0, view));
                    _fileTraceNote = "Sparse preview may bridge declared gaps or hide non-finite samples; use Go for a full-rate window.";
                }
                UpdateTraceNotices();
            }

            // The chart owns these sparse, possibly irregularly-spaced
            // points. They are not a uniformly sampled analysis window:
            // do not feed them to the meters, math or export as raw data.
            _deepGeneration++;   // a previous full-window analysis cannot repaint this preview
            SetFileMeasurementWindow(null, -1);
            tierNote += " — choose Go to sample for a full-rate window";

            ConfigHint.Text = "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  " + tierNote
                + LazyScanNote(matchesCache, matchesInFlight);
            _lastTriggerStatus = matchesCache && _lazyScanHit == -4
                ? "FILE trigger scan refused" : alignedStatus(matchesInFlight);
            UpdateStatus();
            UpdateCursorReadout();
            DrawReference();   // stage 4.9
            DrawMath();        // R104
            if (_zoomOn) DrawZoom();
        }

        /// <summary>
        /// R108 (S17a-04): the deep view's background truth pass — the
        /// envelope (CaptureFile.LoadDecimated: per-bucket extremes at
        /// their true indices, one sequential payload pass, the checksum
        /// verified en route). Lands through the generation gate: a
        /// stale delivery drops silently, the completed envelope is
        /// cached per (path, maxPoints) so the next render serves the
        /// TRUE view instantly, and a checksum failure keeps the
        /// placeholder with the honest note (cached too — a damaged
        /// file is never re-walked per re-render).
        /// </summary>
        private void StartDeepEnvelope(double fs, long count)
        {
            if (_deepEnvRunPath == _loadedBigPath
                && _deepEnvRunMaxPoints == _profile.ScopeMaxPointsPerRender)
            {
                return;   // the in-flight pass already owns this identity
            }
            // A new budget supersedes the previous walk, not just its
            // eventual callback. The worker disposes its own token source.
            if (_deepEnvCts != null)
            {
                lock (_deepEnvCtsGate)
                {
                    try { _deepEnvCts.Cancel(); } catch (ObjectDisposedException) { }
                }
            }
            _deepEnvRunPath = _loadedBigPath;
            _deepEnvRunMaxPoints = _profile.ScopeMaxPointsPerRender;
            _deepEnvGeneration++;
            int generation = _deepEnvGeneration;
            string path = _loadedBigPath;
            int maxPoints = _profile.ScopeMaxPointsPerRender;
            int maxBuckets = ScopeChart.CaptureSparseBucketBudget(maxPoints);
            CaptureFile.CaptureHeaderInfo expectedHeader = _loadedBigHeader;
            var cts = new CancellationTokenSource();
            _deepEnvCts = cts;
            CancellationToken token = cts.Token;
            System.Threading.Tasks.Task.Run(delegate
            {
                double[] values = null;
                long[] indices = null;
                int strideRead = 1, hiddenBuckets = 0, edgeBreakBuckets = 0;
                string failure = null;
                try
                {
                    CaptureFile.CaptureHeaderInfo readHeader;
                    values = CaptureFile.LoadGapAwareDecimatedChecked(path, maxBuckets, expectedHeader,
                        token, out strideRead, out indices, out readHeader, out hiddenBuckets, out edgeBreakBuckets);
                }
                catch (Exception ex)
                {
                    values = null;
                    indices = null;
                    strideRead = 1;
                    failure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                bool cancelled;
                lock (_deepEnvCtsGate)
                {
                    cancelled = token.IsCancellationRequested;
                    cts.Dispose();   // the worker owns disposal, even after retirement
                }
                if (cancelled) return;
                string failText = failure;
                double[] landedValues = values;
                long[] landedIndices = indices;
                int landedStride = strideRead;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _deepEnvGeneration || !IsLoaded)
                    {
                        return;   // a newer render owns the screen — drop
                    }
                    if (_deepEnvCts == cts) _deepEnvCts = null;
                    _deepEnvRunPath = null;
                    _deepEnvRunMaxPoints = 0;
                    if (_running || !IsLazyFileCapture || _loadedBigPath != path
                        || _profile.ScopeMaxPointsPerRender != maxPoints)
                        return;   // a live run, another file or another render budget owns the screen
                    if (failText != null)
                    {
                        _deepEnvPath = null;
                        _deepEnvValues = null;
                        _deepEnvIndices = null;
                        _deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0;
                        _deepEnvFailPath = path;
                        _deepEnvFailMaxPoints = maxPoints;
                        _deepEnvFailMessage = failText;
                        // Do not re-read the file to repaint a failure: it
                        // may have disappeared since the preview was drawn.
                        if (!_deepWindowFullRate)
                            ConfigHint.Text = "File (deep): " + _loadedFileName
                                + "  ·  envelope unavailable: " + failText
                                + "; unverified preview remains"
                                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                        return;
                    }
                    _deepEnvPath = path;
                    _deepEnvMaxPoints = maxPoints;
                    _deepEnvValues = landedValues;
                    _deepEnvIndices = landedIndices;
                    _deepEnvStride = landedStride;
                    _deepEnvHiddenBuckets = hiddenBuckets;
                    _deepEnvEdgeBreakBuckets = edgeBreakBuckets;
                    _deepEnvFailPath = null;
                    _deepEnvFailMessage = null;
                    // the screen may still own this file — redraw with the truth
                    if (_loadedBigPath == path && !_deepWindowFullRate)
                    {
                        DisplayLazyCapture();
                    }
                }));
            });
        }

        /// <summary>R22: the honest one-line suffix while/after a
        /// background scan (the hint stays one line — the house law).</summary>
        private string LazyScanNote(bool matchesCache, bool matchesInFlight)
        {
            if (matchesInFlight) return "  ·  scanning for trigger… (Esc cancels)";
            if (matchesCache)
            {
                if (_lazyScanHit == -1) return "  ·  no trigger found (whole file scanned)";
                if (_lazyScanHit == -2) return "  ·  scan cancelled — change a trigger box to rescan";
                if (_lazyScanHit == -3) return "  ·  scan incomplete: readable payload did not match the requested range";
                if (_lazyScanHit == -4) return "  ·  trigger scan refused: " + _lazyScanFailure;
            }
            return "";
        }

        /// <summary>R22: the status rail word for the decimated view.</summary>
        private string alignedStatus(bool matchesInFlight)
        {
            return matchesInFlight ? "FILE (deep) scanning for trigger…" : "FILE (deep) decimated view";
        }

        /// <summary>
        /// R22: the trigger inputs the file scan consumes, as ONE
        /// comparable string — the scan cache key besides the file
        /// itself. Every control BuildFileTrigger reads must be in here:
        /// a missing one would serve a STALE window after that box
        /// changed (the static check pins the coverage — the list
        /// evolves with BuildFileTrigger, not by memory).
        /// </summary>
        private string FileTriggerFingerprint()
        {
            return string.Join("|", new object[]
            {
                TrigTypeCombo.SelectedIndex,
                TrigLevelBox.Text, TrigEdgeCombo.SelectedIndex, TrigCouplingCombo.SelectedIndex,
                TrigRejectBox.Text, TrigLowerBox.Text, TrigUpperBox.Text,
                PulseMinBox.Text, PulseMaxBox.Text, TrigHoldoffBox.Text,
                PulseCondCombo.SelectedIndex, WindowEventCombo.SelectedIndex, RuntDirCombo.SelectedIndex,
                GlitchMaxBox.Text, GlitchPolarityCombo.SelectedIndex, TimeoutBox.Text,
                NthCountBox.Text, RfMinBox.Text, RfMaxBox.Text,
                CmbLevelABox.Text, CmbLevelBBox.Text, CmbEdgeACombo.SelectedIndex,
                CmbEdgeBCombo.SelectedIndex, CmbWindowBox.Text, CmbEventsBox.Text
            });
        }

        // A successful live start replaces the file as the current data
        // owner. Keeping the old file object after Stop would make export
        // and DeepMeasure silently select the old recording again.
        private void BeginLiveView()
        {
            RetireFileViewJobs();
            _loadedCapture = null;
            _fileTraceNote = null;
            _zoomTraceNote = null;
            _mathTraceNote = null;
            if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
            _refDisplayNote = null; // the previous file/reference lines have left the live view
            UpdateTraceNotices();
            _loadedFileName = null;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            _deepWindowFileStart = -1;
            _deepWindowFileSamples = null; _deepWindowFileRate = 0;
            _lazyDisplayFailed = false;
            ShowGoControls(false);
        }

        // Retire all file-view jobs and caches on a new file owner, live
        // start, clear or close. A path is not a file version: reopening the
        // same name must not reuse a previous hit, failure or envelope.
        // Both the trigger scan and the main envelope walk are cancelled
        // cooperatively; generation checks still reject any late delivery.
        private void RetireFileViewJobs()
        {
            _fileZoomPyramid.Retire();
            // A new owner, clear, live start or close must not retain the old
            // file Zoom's direct-copy buffer after its view has been retired.
            _zoomScratch = null;
            RetireLazyScan();
            _lazyScanPath = null;
            _lazyScanCount = 0;
            _lazyScanFingerprint = null;
            _lazyScanHit = 0;
            _lazyScanFailure = null;
            _deepEnvGeneration++;
            if (_deepEnvCts != null)
            {
                lock (_deepEnvCtsGate)
                {
                    try { _deepEnvCts.Cancel(); } catch (ObjectDisposedException) { }
                }
                _deepEnvCts = null;   // the worker disposes its own source
            }
            _deepEnvRunPath = null;
            _deepEnvRunMaxPoints = 0;
            _deepEnvPath = null;
            _deepEnvMaxPoints = 0;
            _deepEnvValues = null;
            _deepEnvIndices = null;
            _deepEnvStride = 0;
            _deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0;
            _deepEnvFailPath = null;
            _deepEnvFailMaxPoints = 0;
            _deepEnvFailMessage = null;
            _deepGeneration++;   // a previous asynchronous analysis cannot repaint the new owner
        }

        /// <summary>
        /// R22: retire the in-flight lazy scan — cancel its disk walk and
        /// take the screen's ownership away (a late delivery is dropped by
        /// the generation check). The COMPLETED cache survives: a re-render
        /// of the same identity still serves instantly.
        /// </summary>
        private void RetireLazyScan()
        {
            _lazyScanGeneration++;
            _lazyScanRunPath = null;
            _lazyScanRunCount = 0;
            _lazyScanRunFingerprint = null;
            if (_lazyScanCts != null)
            {
                try { _lazyScanCts.Cancel(); }
                catch (ObjectDisposedException) { }
                try { _lazyScanCts.Dispose(); }
                catch (ObjectDisposedException) { }
                _lazyScanCts = null;
            }
        }

        /// <summary>
        /// R22: the user's Esc. Cancels the in-flight scan AND remembers
        /// the cancellation as the identity's cache entry (hit = -2): a
        /// later re-render (the V/div slider) must NOT silently restart
        /// the walk. Changing a trigger box or opening another file
        /// starts a new identity — a fresh scan then serves the new
        /// intent.
        /// </summary>
        private void CancelLazyScanByUser()
        {
            if (_lazyScanCts == null && _lazyScanRunPath == null) return;
            if (IsLazyFileCapture)
            {
                _lazyScanPath = _loadedBigPath;
                _lazyScanCount = _loadedBigCount;
                _lazyScanFingerprint = _lazyScanRunFingerprint ?? FileTriggerFingerprint();
                _lazyScanHit = -2;
                _lazyScanFailure = null;
            }
            RetireLazyScan();
            _lastTriggerStatus = "FILE (deep) decimated view (scan cancelled)";
            ConfigHint.Text = "File (deep): " + _loadedFileName
                + "  ·  scan cancelled — the decimated full view stands (change a trigger box to rescan).";
            UpdateStatus();
        }

        /// <summary>
        /// R22/V2 S7-02: start the background trigger scan for this
        /// identity. The trigger is built ON the UI thread (it reads the
        /// boxes); the walk rides Task.Run through the Core
        /// LazyTriggerScan engine; progress lands on the one-line hint
        /// (200 ms throttle — the dispatcher is never flooded); the
        /// aligned window lands via the Dispatcher — only if this job
        /// still owns the screen.
        /// </summary>
        private void StartLazyTriggerScan(string fingerprint, double fs, long count)
        {
            RetireLazyScan();   // any older job is stale now
            string path = _loadedBigPath;
            CaptureFile.CaptureHeaderInfo expectedHeader = _loadedBigHeader;
            string parseError = null;
            IStreamTrigger fileTrigger = BuildFileTrigger(fs, ref parseError);
            try
            {
                if (fileTrigger == null || parseError != null)
                    throw new ArgumentException(parseError ?? "The current trigger family could not be built.");
                if (count > int.MaxValue) throw new ArgumentOutOfRangeException("count");
                // The typed ledger is snapshotted on the UI thread, before
                // the worker takes ownership. Unknown/truncated ledgers are
                // refused, not silently interpreted as uninterrupted input.
                int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, count, 0, (int)count);
                fileTrigger = new SegmentedTrigger(fileTrigger, count, seams);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
            {
                _lazyScanPath = path;
                _lazyScanCount = count;
                _lazyScanFingerprint = fingerprint;
                _lazyScanHit = -4;
                _lazyScanFailure = ex.Message;
                return;
            }
            _lazyScanFailure = null;
            int generation = _lazyScanGeneration;   // this job owns the screen from here
            _lazyScanRunPath = path;
            _lazyScanRunCount = count;
            _lazyScanRunFingerprint = fingerprint;
            var cts = new CancellationTokenSource();
            _lazyScanCts = cts;
            CancellationToken token = cts.Token;
            long[] lastReport = { Environment.TickCount };   // the 200 ms progress throttle
            System.Threading.Tasks.Task.Run(delegate
            {
                long result;
                string failure = null;
                try
                {
                    // Keep one open stream for the whole scan so separate
                    // chunks cannot silently switch to a replacement path.
                    using (CaptureFile.CaptureRangeReader reader = CaptureFile.OpenRangeReader(path, expectedHeader))
                    {
                        result = LazyTriggerScan.Run(
                            delegate(long start, int take) { return reader.ReadRange(start, take); },
                            fileTrigger, count, token,
                            delegate(long scanned, long total)
                            {
                                long now = Environment.TickCount;
                                if (now - lastReport[0] < 200) return;
                                lastReport[0] = now;
                                long done = scanned;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (generation != _lazyScanGeneration || !IsLazyFileCapture
                                        || _lazyScanCts != cts || _lazyScanRunPath != path) return;
                                    ConfigHint.Text = LazyScanProgressLine(done, count, fs)
                                        + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                                }));
                            });
                    }
                }
                catch (Exception ex)
                {
                    result = -4;
                    failure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                if (token.IsCancellationRequested) return;   // retired before delivery
                long completed = result;
                string completedFailure = failure;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _lazyScanGeneration || !IsLazyFileCapture || _running) return;
                    _lazyScanRunPath = null;
                    _lazyScanRunCount = 0;
                    _lazyScanRunFingerprint = null;
                    _lazyScanPath = path;
                    _lazyScanCount = count;
                    _lazyScanFingerprint = fingerprint;
                    _lazyScanHit = completed;
                    _lazyScanFailure = completedFailure;
                    if (_lazyScanCts == cts)
                    {
                        try { cts.Dispose(); } catch (ObjectDisposedException) { }
                        _lazyScanCts = null;
                    }
                    if (completed >= 0)
                    {
                        ApplyLazyTriggerWindow(completed, fs, count);
                        return;
                    }
                    _lastTriggerStatus = completed == -4 ? "FILE trigger scan refused"
                        : completed == -3 ? "FILE (deep) scan incomplete"
                        : "FILE (deep) decimated view (no trigger found)";
                    ConfigHint.Text = "File (deep): " + _loadedFileName
                        + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples @ " + FormatRate(fs) + "S/s"
                        + "  ·  " + _loadedCapture.SourceType
                        + "  ·  payload checksum not verified"
                        + LazyScanNote(true, false)
                        + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                    UpdateStatus();
                }));
            });
        }

        /// <summary>R22: the one-line progress hint while the worker
        /// walks the disk.</summary>
        private string LazyScanProgressLine(long scanned, long count, double fs)
        {
            int pct = count > 0 ? (int)(100L * scanned / count) : 0;
            return "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  scanning for trigger… " + pct.ToString(CultureInfo.InvariantCulture) + "% (Esc cancels)";
        }

        /// <summary>
        /// R22: draw the trigger-aligned window for a big capture — a
        /// bounded LoadRange of exactly that window, never a payload
        /// walk. Serves the background delivery and the cached-hit
        /// re-render alike. Returns false when the window cannot be
        /// drawn (a degenerate window at the capture's end) — the caller
        /// then keeps the decimated view.
        /// </summary>
        private bool ApplyLazyTriggerWindow(long t, double fs, long count)
        {
            long window = WindowSamples(fs);
            long wPre = window / 2;
            long start = Math.Max(0, t - wPre);
            long length = Math.Min(count - start, window);
            if (length < 2) return false;
            double[] view;
            try { view = CaptureFile.LoadRangeChecked(_loadedBigPath, start, length, _loadedBigHeader); }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                ConfigHint.Text = "Trigger window unavailable: " + ex.Message;
                return false;
            }
            if (view == null || view.Length < 2) return false;
            _activeSampleRate = fs;   // only a successfully read window changes the view's clock
            _deepGeneration++;   // a previous window's analysis cannot repaint this window
            int pre = (int)(t - start);
            _triggerMode = true; // static view semantics (fixed X window)
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = -pre / fs;
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, start, fs, t0);
            SetFileMeasurementWindow(view, start);   // full-rate file window
            ConfigHint.Text = "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  trigger-aligned window (loaded from disk; payload checksum not verified)";
            _lastTriggerStatus = "FILE (deep) TRIGGER-ALIGNED";
            UpdateStatus();
            UpdateCursorReadout();
            DrawReference();   // stage 4.9
            DrawMath();        // R104
            if (_zoomOn) DrawZoom();
            return true;
        }

        /// <summary>Stage 4.7: jump to a sample index — loads just that window.</summary>
        private void OnGoSample(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null) return;
            double fs = _loadedCapture.SampleRateHz;
            long count = IsLazyFileCapture ? _loadedBigCount : _loadedCapture.Samples.Length;
            if (count < 2) return;

            long start;
            if (!long.TryParse((GoSampleBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out start))
            {
                ConfigHint.Text = "Go to sample: enter an index 0.." + (count - 1).ToString("N0", CultureInfo.InvariantCulture) + ".";
                return;
            }
            start = Math.Max(0, Math.Min(count - 2, start));
            long window = Math.Min(WindowSamples(fs), count - start);
            if (window < 2) return;
            if (IsLazyFileCapture)
            {
                // An explicit window owns the screen, not a pending scan
                // or full-view envelope that could later redraw over it.
                RetireFileViewJobs();
            }

            double[] view;
            try
            {
                if (IsLazyFileCapture)
                {
                    view = CaptureFile.LoadRangeChecked(_loadedBigPath, start, window, _loadedBigHeader);
                }
                else
                {
                    view = new double[window];
                    Array.Copy(_loadedCapture.Samples, start, view, 0, window);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                ConfigHint.Text = "Go to sample failed: " + ex.Message;
                return;   // keep the previous view instead of installing missing samples
            }

            _deepGeneration++;   // a previous window's analysis cannot repaint this one
            _triggerMode = true;
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = 0.0;   // view[0] is the requested sample, the local window origin
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, start, fs, t0);

            SetFileMeasurementWindow(view, start);
            DrawReference();
            DrawMath();   // the math input is the new window, not the one Go replaced

            ConfigHint.Text = "Go: samples [" + start.ToString("N0", CultureInfo.InvariantCulture)
                + " .. " + (start + view.Length).ToString("N0", CultureInfo.InvariantCulture)
                + ") of " + count.ToString("N0", CultureInfo.InvariantCulture)
                + (IsLazyFileCapture ? " (loaded from disk; payload checksum not verified)" : "")
                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
            _lastTriggerStatus = "FILE window @" + start.ToString("N0", CultureInfo.InvariantCulture);
            UpdateStatus();
            UpdateCursorReadout();
            if (_zoomOn) DrawZoom();
        }

        // ==================================================================
        // Stage 4.7: streaming disk recording (deep memory)
        // ==================================================================
        private void OnRecordDisk(object sender, RoutedEventArgs e)
        {
            if (_recorder != null)
            {
                FinalizeRecording();
                return;
            }
            if (ModeCombo.SelectedIndex != 0)
            {
                ConfigHint.Text = "Disk recording runs in Rolling mode — switch the mode first.";
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*",
                FileName = "recording-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".enfcap"
            };
            if (dialog.ShowDialog(this) != true) return;

            if (!_running)
            {
                StartRolling();
                if (!_running) return;   // start failed — hint already shown
            }

            _recChannel = Math.Max(0, Math.Min(ChannelCatalog.AnalogInputCount - 1, RecChannelCombo.SelectedIndex));   // R253
            // R30/V2 S7-03: the disabled-channel refusal. The drain skips
            // a disabled channel's chunks entirely (`if (_enable[ch]
            // .IsChecked != true) continue`) — the old path armed the
            // recorder anyway and wrote a ZERO-sample file with a
            // straight face, no warning, no samples, ever.
            if (_recChannel == 0 ? Ch1Enable.IsChecked != true : Ch2Enable.IsChecked != true)
            {
                ConfigHint.Text = "CH" + (_recChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " is DISABLED — enable it (or pick the other channel) before recording.";
                return;
            }
            try
            {
                // R282as (the exactly-2x fix): the recording is stamped
                // with the ACQUIRED stream's rate — a HighRes recording
                // appends the halved stream, and the old grid-rate stamp
                // played it 2x fast. (A mode switch mid-recording is a
                // header-vs-stream divergence the format cannot express —
                // the recorder is a single-rate law, like the dial.)
                // R27/V2 S6-01: the arm-time provenance rides the header
                // too (the GPT-F05 contract the tap header and
                // CaptureFile.Save already carry) — what the recorded
                // samples ARE: the acquire mode, the decimator, the
                // average depth. A PeakDetect/HighRes/Average recording
                // is never read as a raw waveform again; the same one
                // builder as the tap (one law, one build site).
                _recorder = new DeepRecorder(dialog.FileName, MeasurementRateHz(),
                    "scope-record/CH" + (_recChannel + 1),
                    BuildTapProvenance(MeasurementRateHz(), _acquireMode, _decimFactor));
                // R30/V2 S7-03: the segment state — the arm-time name is
                // the base every roll hangs off; the run's own counters.
                _recBasePath = dialog.FileName;
                _recSegment = 1;
                _recSamplesAll = 0;
                _recAcqMode = _acquireMode;
                _recDecim = _decimFactor;
                _recDepth = _avgCount;
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Could not start recording: " + ex.Message;
                return;
            }
            RecordButton.Content = "Stop rec";
            ConfigHint.Text = "Recording CH" + (_recChannel + 1) + " raw samples to disk (streaming)…";
            UpdateStatus();
        }

        private void FinalizeRecording()
        {
            if (_recorder == null) return;
            DeepRecorder rec = _recorder;
            _recorder = null;   // R282at A6: disarm FIRST — the drain's failure path relies on the immediate null
            FinalizeRecordingCore(rec);
        }

        /// <summary>R282at A6: the finalize's UI half — the UI paths (Stop,
        /// the window close) call it through FinalizeRecording, the drain's
        /// ceiling-failure marshal calls it directly with the disarmed
        /// recorder. DeepRecorder's own lock guards the Close; the texts
        /// and the button are UI-owned.</summary>
        private void FinalizeRecordingCore(DeepRecorder rec)
        {
            if (rec == null) return;   // E-1 (F-03): the marshal path can no longer hand null — the guard stays, the class dies here
            long samples = rec.SamplesWritten;
            string fileName = Path.GetFileName(rec.Path);
            // R30/V2 S7-03: the run's own totals — the last segment's
            // numbers plus every rolled segment before it (the roll
            // banked each one's count at its Close).
            _recSamplesAll += samples;
            long r30All = _recSamplesAll;
            int r30Segs = _recSegment;
            samples = r30All;
            try
            {
                rec.Close();
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Recording finalize failed: " + ex.Message;
            }
            RecordButton.Content = "Record…";
            string note = "recorded " + samples.ToString("N0", CultureInfo.InvariantCulture)
                + " samples (" + (samples * 8 / 1048576.0).ToString("F1", CultureInfo.InvariantCulture)
                + " MB) → " + fileName
                + (r30Segs > 1
                    ? " (" + r30Segs.ToString(CultureInfo.InvariantCulture) + " segments — a mid-run rate change rolled the file; every segment is single-rate)"
                    : "")
                + " — reopen with Open .enfcap…";
            ConfigHint.Text = ConfigHint.Text != null && ConfigHint.Text.Length > 0
                ? ConfigHint.Text + "  ·  " + note
                : note;
            UpdateStatus();
        }

        /// <summary>R251e: the largest live tap backlog, in samples — the
        /// drain-health half of the status readout (buf grows = the pull
        /// is not keeping up; buf ~ 0 with a low FPS = the bottleneck is
        /// the RENDERER, and "vis" names its load).</summary>
        private long LiveBacklog()
        {
            long backlog = 0;
            // R282at: the frozen copy — never the live list (a worker's
            // enumeration must not walk a UI mutation)
            foreach (DeviceStreamSource tap in _runDeviceTapsFrozen)
            {
                if (tap.BufferedCount > backlog) backlog = tap.BufferedCount;
            }
            // R251m: with the pump engaged the backlog lives in the STAGING
            // ring (the tap side stays near zero — the pump never stalls);
            // the census must watch the deepest layer the display owes,
            // whichever ring holds it.
            foreach (PumpedSampleSource stage in _runPumpStagesFrozen)
            {
                if (stage.BufferedCount > backlog) backlog = stage.BufferedCount;
            }
            return backlog;
        }

        /// <summary>R251c: the per-second GC rates for the status line — the
        /// confirmation instrument for the zero-alloc law. A Gen2 rate
        /// above zero during live streaming means Large-Object-Heap churn
        /// (every Gen2 collection is a UI freeze); after the slice law the
        /// live path allocates nothing per tick, and this must read 0.</summary>
        private string UpdateGcRates()
        {
            long now = Environment.TickCount;
            long elapsed = now - _gcBaseTickMs;
            if (elapsed >= 1000)
            {
                double seconds = elapsed / 1000.0;
                _gc0Rate = (GC.CollectionCount(0) - _gc0Base) / seconds;
                _gc1Rate = (GC.CollectionCount(1) - _gc1Base) / seconds;
                _gc2Rate = (GC.CollectionCount(2) - _gc2Base) / seconds;
                _gc0Base = GC.CollectionCount(0);
                _gc1Base = GC.CollectionCount(1);
                _gc2Base = GC.CollectionCount(2);
                _gcBaseTickMs = now;
                // R251f (the flow census): the M->N record — one line per
                // second of a live run (R255-a: ROLLING and TRIGGERED —
                // trigger runs were blind before, so "trigger mode performs
                // much better" carried no numbers), every growth/health
                // number on one line. The board report ("good the first
                // second, slowing onto a ~15 FPS floor by ~7 s") is a data
                // structure filling: ser (the render series depth) names
                // it live — if the FPS floor tracks ser climbing toward
                // the FIFO capacity, the per-frame cost scales with the
                // series DEPTH; if ser stays flat while the FPS floors,
                // the renderer itself is on trial. The log file carries
                // the whole M->N curve for every state of the sweep.
                if (_running)
                {
                    // R282at A5: ONE pointer, every drain-owned number —
                    // the block is immutable after publish, so the whole
                    // census line reads one coherent second
                    DrainStats stats = _drainStatsPublished;
                    // R251g: the audit line — the dip's owner has a name.
                    // fmax = the worst frame gap (the see-saw's depth),
                    // tmax/rmax/smax/ovmax = the per-second worst cost of
                    // each UI-thread phase (drain tick / 15 Hz readout /
                    // status refresh / overview envelope), gen1 = the
                    // mid-generation GC pauses. Healthy: fmax near the
                    // frame period, all maxima small, gen1 0.
                    long dropNow = 0;
                    foreach (DeviceStreamSource tap in _runDeviceTapsFrozen) dropNow += tap.OverflowDroppedSamples;   // R282at: the frozen copy
                    foreach (PumpedSampleSource stage in _runPumpStagesFrozen) dropNow += stage.OverflowDroppedSamples;   // R251m: the staging ring rides the same honesty line (R282at: the frozen copy)
                    if (_censusDropBase < 0) _censusDropBase = dropNow;
                    double dropRate = (dropNow - _censusDropBase) / seconds;
                    _censusDropBase = dropNow;
                    // R251p (the per-channel census): pull= names EVERY
                    // channel's drain this second (CH1/CH2/.../CHn, in
                    // order) — a starved channel names itself
                    // (pull=480k/470k/0 means CH3's ring gave up nothing:
                    // the old single number divided the total by the
                    // channel count and HID the starvation ENF's board
                    // round exposed). box= names the time box the last
                    // tick drained under (0.5 healthy / 0.8 debt — a
                    // chronic 0.8 means the pipeline is over capacity).
                    // wire= names the run-cumulative dseq gaps on the ENF
                    // wire (0 = none SEEN — see StopRunDevice's finals
                    // cross-check for the ones dseq cannot see).
                    System.Text.StringBuilder pulls;
                    if (_triggerMode)
                    {
                        // R255-a: the trigger census — captures per second
                        // (pull= reads 0 here BY DESIGN: the trigger loop
                        // pulls its windows straight from the sources, not
                        // through the rolling drain). The rolling-only
                        // meters below (tick/tmax/box/lock) read their
                        // frozen values — mode=trg says which regime the
                        // line belongs to.
                        int capRate = (int)Math.Round((_captureCount - _censusCaptureBase) / seconds);
                        _censusCaptureBase = _captureCount;
                        pulls = new System.Text.StringBuilder("trg=")
                            .Append(capRate.ToString(CultureInfo.InvariantCulture)).Append("/s");
                    }
                    else
                    {
                        pulls = new System.Text.StringBuilder("pull=");
                        for (int ch = 0; ch < _sources.Length; ch++)
                        {
                            if (_sources[ch] == null) continue;
                            if (pulls.Length > "pull=".Length) pulls.Append('/');
                            double rate = (stats.PulledTotal[ch] - _chanPulledBase[ch]) / seconds;   // R282at A5: the block's totals (the reader keeps its own base)
                            _chanPulledBase[ch] = stats.PulledTotal[ch];
                            if (rate >= 1e6) pulls.Append((rate / 1e6).ToString("F2",
                                CultureInfo.InvariantCulture)).Append('M');
                            else if (rate >= 1e3) pulls.Append((rate / 1e3).ToString("F0",
                                CultureInfo.InvariantCulture)).Append('k');
                            else pulls.Append(((int)rate).ToString(
                                CultureInfo.InvariantCulture));
                        }
                        pulls.Append("S/s");
                    }
                    // R254-a (the measurement census — ENF's ask: "extend the
                    // log to whether sampling is right"): Vpp / mean / RMS /
                    // frequency / duty per channel, per second, from the same
                    // running meters the stats panel shows — the measurement
                    // front's own numbers beside the pipeline's, so a wobble
                    // (the duty 32%/36% jumping) is DATA, not a screenshot.
                    // R255-a: mean/RMS join the line — ENF's report "RMS and
                    // mean creep down as the run ages" becomes a per-second
                    // curve (a stationary signal's since-start mean/RMS is
                    // mathematically frozen; if the census curve decays while
                    // the Vpp/duty stay flat, the drift is real data, not
                    // display noise). In TRIGGER mode these are the LAST
                    // CAPTURE's window (the static path resets the meters per
                    // capture — Vpp/mean/RMS are the LAST CAPTURE's window;
                    // R256: frequency/duty are the RUN's continuous edge
                    // history (ResetRecord keeps the rings across captures),
                    // so they converge instead of starving; mode=trg names it).
                    System.Text.StringBuilder meas =
                        new System.Text.StringBuilder("meas=");
                    for (int ch = 0; ch < _sources.Length; ch++)
                    {
                        if (_sources[ch] == null) continue;
                        if (meas.Length > "meas=".Length) meas.Append(',');
                        RunningMeasurements m = _measurements[ch];
                        if (m.Count == 0) { meas.Append("-"); continue; }
                        meas.Append(m.Vpp.ToString("F2", CultureInfo.InvariantCulture)).Append("V/")
                            .Append(m.Mean.ToString("F3", CultureInfo.InvariantCulture)).Append("/")
                            .Append(m.Rms.ToString("F3", CultureInfo.InvariantCulture)).Append("/")
                            .Append(m.FrequencyHz(MeasurementRateHz()).ToString("F0", CultureInfo.InvariantCulture)).Append("Hz/")
                            .Append((m.Duty * 100.0).ToString("F3", CultureInfo.InvariantCulture)).Append("%");
                    }
                    Enf.OcsFFT.Transport.EnfDevice censusBoard =
                        _runDevice as Enf.OcsFFT.Transport.EnfDevice;
                    int wireGaps = censusBoard != null ? censusBoard.DseqGaps : 0;
                    // R282 (his ethernet-meter question — «پیمانه دریافت
                    // دیتا از اترنت — آیا استاندارد و به‌اندازه دریافت
                    // می‌کنی؟»): the receive plane's own per-second numbers —
                    // datagrams and payload bytes off the socket, plus the
                    // board's overflow events. The demand side sits right
                    // there in cfg= (channels x rate); rx= answers whether
                    // the plane DELIVERED it (the transfer family made the
                    // demand-vs-wire gap a dial choice — now it is measured).
                    long rxDg = 0, rxBytes = 0;
                    if (censusBoard != null)
                    {
                        rxDg = censusBoard.DatagramsReceived;
                        rxBytes = censusBoard.BytesReceived;
                        if (_censusDgramBase < 0)
                        {
                            _censusDgramBase = rxDg;
                            _censusByteBase = rxBytes;
                        }
                    }
                    // R282c (his CH1 X-shift — the census verdict round):
                    // the render-side spread, computed BEFORE the census
                    // string is built (it gates its own xdrift= field).
                    double drawnSpreadMs = DrawnWindowSpreadMs(out int drawnWindows);
                    double drawnAxisMin = 0.0, drawnAxisMax = 0.0;
                    double drawnAxisWidthSeconds = ScopeChart.TryGetVisibleXRange(
                        out drawnAxisMin, out drawnAxisMax) ? (drawnAxisMax - drawnAxisMin) : 0.0;
                    // R282s (THE RENDER CONTRACT — his vanishing channel:
                    // «چنل دو هاید شده ولی دیتای وی‌پی‌پی و فرکانسش اوکیه
                    // ... حتی توی اوورویو هم هست»): the SERIES is the only
                    // surface that can go sick alone — the meters read the
                    // drain, the overview reads the mirror, and his bench
                    // had a channel vanish from the chart while everything
                    // else stayed live (stop/run was the only cure). Once a
                    // second, every shown rolling channel is checked
                    // against the run's live edge: no drawable window while
                    // its data advanced, a drawn edge >75% of the window
                    // behind the live edge, or a window fully outside the
                    // visible axis — the line is REBUILT from its own
                    // mirror (the trace returns at its true grid) and the
                    // census prints heal= so the bench sees every recovery.
                    int renderHeals = 0;
                    int stallHides = 0, stallRejoins = 0;   // R282at-B11: the stall's own numbers (frozen lines hidden / rejoins healed this second)
                    if (DisplayMode == 0 && !_viewLocked && !_triggerMode)
                    {
                        double liveEdgeX;
                        bool haveLive = TryGetLiveEdgeX(out liveEdgeX);
                        double followWidth = !double.IsNaN(_liveViewWidthSeconds)
                            ? _liveViewWidthSeconds : _rollingWindowSeconds;
                        for (int ch = 0; ch < _sources.Length; ch++)
                        {
                            if (_sources[ch] == null) continue;
                            if (_chanVisible != null && ch < _chanVisible.Length
                                && !_chanVisible[ch]) continue;
                            // R282t (the R282s contract's own bug, found on
                            // his bench): the census's pull= line updates
                            // _chanPulledBase BEFORE this gate runs, so the
                            // two numbers were always EQUAL here and the
                            // gate skipped EVERY channel — the heal never
                            // fired, his channels kept vanishing. The gate
                            // now reads the CONTRACT'S OWN snapshot
                            // (_healPulledBase, updated at the end of this
                            // pass) — independent of the census's ordering.
                            if (_healPulledBase == null
                                || _healPulledBase.Length != _sources.Length)
                            {
                                _healPulledBase = new long[_sources.Length];
                                for (int hh = 0; hh < _healPulledBase.Length; hh++)
                                {
                                    _healPulledBase[hh] = stats.PulledTotal[hh];
                                }
                            }
                            if (stats.PulledTotal[ch] <= _healPulledBase[ch])
                            {
                                // R282at-B11 (the stall law): this channel's pull is
                                // plateaued while the run is live. The old gate's bare
                                // `continue` left its series FROZEN on screen — the
                                // B10b bench's +1000 ms/s xdrift for 14-20 s, his
                                // «رقابت کانال‌ها، محور از لبه فاصله می‌گیره» eyes.
                                // The law: past the sick threshold the frozen line
                                // LEAVES the live view (the eye's own law and the
                                // run-start sync restore it), and the stall ARMS the
                                // instant heal for the rejoin.
                                if (_stalledLines == null || _stalledLines.Length != _sources.Length)
                                {
                                    _stalledLines = new bool[_sources.Length];
                                }
                                _stalledLines[ch] = true;
                                double staleLatest, staleSpan;
                                if (haveLive && followWidth > 0
                                    && ScopeChart.TryGetDrawnWindow(ch, out staleLatest, out staleSpan)
                                    && liveEdgeX - staleLatest > 0.75 * followWidth)
                                {
                                    ScopeChart.SetLineVisible(ch, false);   // nothing stale on a live screen — the frozen series leaves until it pulls again
                                    stallHides++;
                                }
                                continue;
                            }
                            if (_stalledLines != null && ch < _stalledLines.Length && _stalledLines[ch])
                            {
                                // R282at-B11 (the instant rejoin): the first live pull
                                // after the plateau — the rebuild lands NOW (one
                                // census, aligned to the run's own live edge — not
                                // one 0.75-width drift later), and the eye's own law
                                // owns the visibility again.
                                _stalledLines[ch] = false;
                                if (_healRequests == null || _healRequests.Length != _sources.Length)
                                {
                                    _healRequests = new bool[_sources.Length];
                                }
                                _healRequests[ch] = true;
                                renderHeals++;
                                ScopeChart.SetLineVisible(ch,
                                    _chanVisible == null || ch >= _chanVisible.Length || _chanVisible[ch]);
                                stallRejoins++;
                            }
                            // R282at A5: the block's totals gate the sick check below (live pulls only)
                            double chLatest, chSpan;
                            bool drawnOk = ScopeChart.TryGetDrawnWindow(ch,
                                out chLatest, out chSpan);
                            bool sick = !drawnOk;
                            if (drawnOk && haveLive && followWidth > 0
                                && liveEdgeX - chLatest > 0.75 * followWidth)
                            {
                                sick = true;   // about to walk off the view's left
                            }
                            if (drawnOk && drawnAxisWidthSeconds > 0
                                && chLatest < drawnAxisMin)
                            {
                                sick = true;   // the whole drawn span sits left of the view
                            }
                            if (sick)
                            {
                                // R282at A5 (the heal as a QUEUED REQUEST):
                                // the census only asks — the render tick
                                // performs the ~2 MB/event rebuild, never
                                // the census's own second
                                if (_healRequests == null || _healRequests.Length != _sources.Length)
                                {
                                    _healRequests = new bool[_sources.Length];
                                }
                                _healRequests[ch] = true;
                                renderHeals++;
                            }
                        }
                        for (int hh = 0; hh < _healPulledBase.Length; hh++)
                        {
                            _healPulledBase[hh] = stats.PulledTotal[hh];
                        }
                    }
                    // R282s (his «یه هشداری داده بشه ... که الان ورودی
                    // جدید اومده»): the AWG's RUNNING upload announces
                    // itself here — the meters/FFT see the new tone the
                    // moment it arrives; now the human is TOLD the pin
                    // changed (and the old screen honestly holds the old
                    // signal for one window-width: the trace follows from
                    // the RIGHT edge, physics not lag).
                    int awgCh; double awgHz; bool awgExact; long awgSeq;
                    if (Enf.OcsFFT.App.Services.ScopeTapHub.TryGetAwgLive(
                            out awgCh, out awgHz, out awgExact, out awgSeq, 4.0)
                        && awgSeq != _announcedAwgSeq)
                    {
                        _announcedAwgSeq = awgSeq;
                        ConfigHint.Text = "AWG live: DAC " + (awgCh == 0 ? "A (PA4)" : "B (PA5)")
                            + " — f " + awgHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz on the pin" + (awgExact ? " (EXACT)" : "")
                            + " — the trace follows from the right edge.";
                    }
                    // R251p: the stuck census — SILENT when healthy (the
                    // fair-share pass makes a stuck tick unreachable; a
                    // number > 0 here is the parachute saying it opened).
                    int stuckMax = 0;
                    if (_drainStuckTicks != null)
                    {
                        for (int ch = 0; ch < _drainStuckTicks.Length; ch++)
                        {
                            if (_drainStuckTicks[ch] > stuckMax) stuckMax = _drainStuckTicks[ch];
                        }
                    }
                    string census = "census build=" + Enf.OcsFFT.Core.BuildInfo.Id
                        + " t=" + ((now - _runStartTickMs) / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                        + "s cint=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)   // R282at-B8 (agent 1): the census's own TRUE interval — upd/rnd/pin/rwr are read-and-reset totals; a stretched second must never read as a burst (his B7 log: upd=544 over cint=5.75 = 47.3/s, not a storm)
                        + "s cfg=" + _enabledCount.ToString(CultureInfo.InvariantCulture) + "ch/"
                        + (_activeSampleRate / 1000.0).ToString("0", CultureInfo.InvariantCulture) + "k/"
                        + (_rollingWindowSeconds * 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + "ms"
                        // R255-a: the regime tag — a census line must never be
                        // mistakable for the other mode's semantics (rolling
                        // = the visible-window record (R275: the last
                        // 10 x s/div of samples, with the stale-edge guard)
                        // + the drain; triggered = last-capture meters + the
                        // capture loop).
                        + (_triggerMode
                            ? " mode=trg" + (_singleShot ? "/single" : "")
                            : " mode=roll")
                        + _runAcqCensusToken
                        + (ScopeChart.Visibility != Visibility.Visible ? " chart=off" : "")
                        + " fps=" + _fps.Fps.ToString("F0", CultureInfo.InvariantCulture)
                        + " fmax=" + _fps.MaxGapMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"
                        // R253-c (the frame-gap distribution): the SHAPE of
                        // the second, not just its worst moment — g50/g95/g99
                        // are the gap percentiles and gN counts the > 50 ms
                        // mega-gaps. A bimodal second (steady 16 ms frames +
                        // rare environmental stalls) reads gN small with a
                        // huge g99; a cadence problem reads gN large with a
                        // moderate g99. upd=/rnd= is the update:render ratio
                        // (AppendStream calls vs actual chart renders) — how
                        // much update work the renderer coalesces vs repeats.
                        + " g50=" + _fps.GapP50Ms.ToString("F0", CultureInfo.InvariantCulture)
                        + "/g95=" + _fps.GapP95Ms.ToString("F0", CultureInfo.InvariantCulture)
                        + "/g99=" + _fps.GapP99Ms.ToString("F0", CultureInfo.InvariantCulture)
                        + "ms gN=" + _fps.BigGapCount.ToString(CultureInfo.InvariantCulture)
                        + " fgap=" + _fps.MaxGapEverMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"   // R282at-B9: the run's worst gap EVER, latched — the B8 t=34 freeze (2052 ms) never showed in fmax= (the stalled window published between censuses); the biggest event can never be swallowed again
                        + " upd=" + ScopeChart.TakeAppendCount().ToString(CultureInfo.InvariantCulture)
                        + " rnd=" + ScopeChart.TakeRenderCount().ToString(CultureInfo.InvariantCulture)
                        // R282ai (the render-budget split — the R282ah
                        // bench's own ask, by the numbers): pin= the
                        // per-frame VIEWPORT PINS (the composition path's
                        // whole job now — a healthy roll reads ≈ the fps,
                        // never the storm), rwr= the pull-owned SERIES
                        // REWRITES (healthy ≈ ticks x visible channels +
                        // state refreshes; the disease ran the rewrite
                        // path at the full frame rate)
                        + " pin=" + _viewPinCount.ToString(CultureInfo.InvariantCulture)
                        + " rwr=" + _seriesRewriteCount.ToString(CultureInfo.InvariantCulture)
                        + " dmax=" + ScopeChart.TakeDrawMaxMs().ToString("F1", CultureInfo.InvariantCulture) + "ms"
                        + " tick=" + _tickMs.ToString("F1", CultureInfo.InvariantCulture)
                        + "ms tmax=" + stats.TickMax.ToString("F1", CultureInfo.InvariantCulture)   // R282at A5: the block
                        + "ms dms=" + (stats.DmsCount > 0
                              ? (stats.DmsSum / stats.DmsCount).ToString("F1", CultureInfo.InvariantCulture)
                              : "0.0")
                          + "/" + stats.DmsMax.ToString("F1", CultureInfo.InvariantCulture) + "ms"   // R282at A5: the block
                        + " rmax=" + _secDoneReadMax.ToString("F1", CultureInfo.InvariantCulture) + "ms"   // R282at part B: UI-measured, UI-rotated (never the block)
                        + " smax=" + _secDoneStatMax.ToString("F1", CultureInfo.InvariantCulture) + "ms"   // R282at part B: UI-measured, UI-rotated (never the block)
                        + " ovmax=" + ScopeChart.TakeOverviewEnvelopeMaxMs().ToString("F1", CultureInfo.InvariantCulture) + "ms"
                        + " " + pulls.ToString()
                        // R282ak: the granted ceiling — the budget this
                        // second's ticks carried, slice-quantized the way
                        // the drain pays it. His FFT bench: pull=229k WITH
                        // cap=229k against the 250k arrival — the deficit
                        // named as arithmetic on the line.
                        + " cap=" + ((int)((stats.CapSum / (stats.Seconds > 0 ? stats.Seconds : seconds)) / 1000)).ToString(
                            CultureInfo.InvariantCulture) + "kS/s"   // R282at A5: the block — the completed second's own length
                        + " " + meas.ToString()
                        // R251s: the ledger's own number — the run-cumulative
                        // lockstep spread (see LockstepSpread). The drift
                        // ENF photographed IS this number growing; the law
                        // keeps it at 0 or one slice forever.
                        + " lock=" + FormatRate(LockstepSpread(stats.PulledTotal)) + "S"   // R282at A5: the block's totals
                        + (LockstepSpread(stats.PulledTotal) > 0
                            ? " lead=" + LockstepLeader(stats.PulledTotal)
                            : "")
                        // R272b (his thrice-reported math gap, hand-measured
                        // at 100-200 ms @10 kS/s): the lag and the pairing
                        // imbalance as LIVE numbers — math= is the trace's
                        // lag behind the most-fed operand, mspread= the
                        // inter-channel fed spread. mspread big = the
                        // pending-queue pairing; mspread 0 with math big =
                        // the render or the anchor side.
                        + (_mathFormula != null
                            ? " math=" + MathPairLagMs().ToString("F0", CultureInfo.InvariantCulture)
                              + "ms(e=" + _mathLastEndIndex.ToString(CultureInfo.InvariantCulture)
                              + ",f=" + MathLeadIndexR65().ToString(CultureInfo.InvariantCulture) + ")"   // R65: the lead rides the wire grid (fed fallback) — one unit with e=
                              + " mspread=" + MathFedSpreadMs().ToString("F0", CultureInfo.InvariantCulture) + "ms"
                            : "")
                        // R282c: the render-side verdict number — see
                        // DrawnWindowSpreadMs. The wire and the drain stand
                        // exonerated by lock/drop/wire/pull; this is the
                        // trace-placement spread, the shift's own number.
                        + (drawnWindows >= 2
                            ? " adv=" + _secDoneAdvMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"   // R282at-B4: the blank's honest measure (<= W/8 by the cap; B8: F1 — agent 3's 0.75 ms question needs the decimal)
                            + " xdrift=" + drawnSpreadMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"
                            : "")
                        // R282at-B16 (the B15 wave's meters): xs= the render
                        // pass's anchor spread (agent 1's S1 witness — was
                        // 100-122 ms at 1MS/s x 500ms/div, now ~0 by
                        // construction); xo= the visible lines' OLDEST
                        // held mirror X spread (agent 3's coverage number —
                        // a hole inside the ring reads its full length
                        // here, run 2's hidden-CH2 law).
                        + BuildCensusXs() + BuildCensusXo()
                        // R282at-B5: the round's own instruments — the UI
                        // tick's max (utk), the composition pin path (pmax),
                        // and the SERIES' staleness (srs: the rewrite
                        // cadence's own number, bounded by the pull + frame
                        // quantum under the generation law)
                        + " utk=" + _secDoneUiTickMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"
                        + " tf=" + _secDoneUiTickFires.ToString(CultureInfo.InvariantCulture)
                        + " pmax=" + _secDonePinPathMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"
                        + " srs=" + _secDoneSeriesStalenessMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"
                        // R56 (F-15 phase 2): the direct bills. xsa= — the
                        // axis's right edge minus the drawn span's right
                        // edge, RAW, gated on its sample count so an
                        // unsampled second stays silent (never a fake 0).
                        // kmax= — the knob's real path, the max of the
                        // handler and the settle apply, no EMA.
                        + (_secDoneAxisSeriesGapSamples > 0 ? " xsa=" + _secDoneAxisSeriesGapMs.ToString("F0", CultureInfo.InvariantCulture) + "ms" : "")
                        + " kmax=" + _secDoneKnobPathMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"
                        // R282f: the quake's own numbers (his «زلزله مانند»
                        // — the whole chart racing on X): the per-tick
                        // axis-right-edge minus newest-sample lag, min..max
                        // over the second, plus the axis width. A healthy
                        // follow reads xq=0..~1 tick wide; a wide band (or
                        // a band far from 0) is the oscillation caught
                        // red-handed — and xw= names which width it
                        // happened at.
                        + (_axisLagSamples > 0
                            ? " xq=" + _axisLagMinMs.ToString("F0", CultureInfo.InvariantCulture)
                              + ".." + _axisLagMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"
                              + " xw=" + (1000.0 * drawnAxisWidthSeconds).ToString("F0", CultureInfo.InvariantCulture) + "ms"
                            : "")
                        + " box=" + _lastTimeBoxFraction.ToString("F1", CultureInfo.InvariantCulture)
                        + " etk=" + stats.ElapsedMax.ToString("F0", CultureInfo.InvariantCulture) + "ms"   // R282at A5: the block (the clamp's own evidence, as ever)
                        // R282at (the corrected acceptance metric — the
                        // agents' verdict, verified on the 579-line bench:
                        // etk= reads 48 in 379/379 census lines — it is
                        // the CLAMP's own evidence (3x TickIntervalMs),
                        // never a denominator). duty= is the honest
                        // number: the second's worst drain phase x the
                        // tick count / 1000 — the share of a whole thread
                        // the drain ate this second (>1.0 = it overran
                        // the second itself; the measured 2ch/1M band:
                        // 0.49-0.74, max 2.78).
                        + " duty=" + (stats.DmsCount > 0
                              ? (stats.DmsMax * stats.DmsCount / 1000.0).ToString("F2", CultureInfo.InvariantCulture)
                              : "0.00")   // R282at A5: the block — one coherent second
                        + " buf=" + FormatRate(LiveBacklog())
                        // R282q (his «چرا اینقدر طول برد تا اسکوپ واکنش نشون
                        // بده»): the backlog AS SECONDS of signal — the one
                        // number a lag episode needs. A healthy run reads
                        // lag=0.0s..0.1s; the 65-second stall he watched
                        // would have printed its whole story right here.
                        + " lag=" + (_activeSampleRate > 0
                            ? (LiveBacklog() / _activeSampleRate).ToString("0.0", CultureInfo.InvariantCulture)
                            : "0.0") + "s"
                        + " heal=" + renderHeals.ToString(CultureInfo.InvariantCulture)
                        + (stallHides > 0 || stallRejoins > 0
                            ? " stall=" + stallHides.ToString(CultureInfo.InvariantCulture)
                              + "/" + stallRejoins.ToString(CultureInfo.InvariantCulture)   // R282at-B11: the stall's own record (frozen lines hidden / rejoins healed this second)
                            : "")
                        // R282ag (his standing ask — «هر پارامتری که شک
                        // داری توی لاگ بذارش که با حدس و گمان نری»): the
                        // full-diagnostic bracket. tk= the ACTUAL tick
                        // count this second (the timer says 16 ms; tk=
                        // names the real rate the UI thread gave); yld=
                        // the snapshot law's honest yields; boxs= the box
                        // deaths; xe= each channel's drawn edge behind the
                        // run's live edge IN ms (the "CH1 falls behind"
                        // number, per channel, at census time); ep= each
                        // channel's mirror EPOCH count (the hole history —
                        // an unexplained blink checks here first); sinc=
                        // the sinc factor; fft= the live tap (the FFT load
                        // correlation he reported). Every number the next
                        // hunt needs, on the line, every second.
                        + " tk=" + stats.DmsCount.ToString(CultureInfo.InvariantCulture)   // R282at A5: the block
                        + " yld=" + stats.YieldCount.ToString(CultureInfo.InvariantCulture)   // R282at A5: the block
                        + " boxs=" + stats.BoxSpentCount.ToString(CultureInfo.InvariantCulture)   // R282at A5: the block
                        + BuildCensusXe()
                        + BuildCensusCoverage()   // R282at-B27: cov= — the filled fraction the eyes actually see
                        + BuildCensusEpochs()
                        + Core.ScopeDiag.CensusField()   // R282at-B22: the diag interval's own line — the trail a silent native death leaves in the log
                        + " sinc=" + _sincFactor.ToString(CultureInfo.InvariantCulture)
                        + " fft=" + (ScopeTapHub.HasSubscribers
                            ? "1" : "0")
                        + (ScopeTapHub.HasSubscribers
                            ? " fftms=" + ScopeTapHub.LiveTickMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"   // R282at-B9: the FFT live tick's own worst cost (the B8 tax: fps 44->32 with fft=1) — owned or alibied
                            : "")
                        + " drop=" + FormatRate(dropRate) + "S/s"
                        + " wire=" + wireGaps.ToString(CultureInfo.InvariantCulture) + "g"
                        + (censusBoard != null
                            ? " rx=" + ((int)((rxDg - _censusDgramBase) / seconds)).ToString(CultureInfo.InvariantCulture) + "dg"
                              + "/" + FormatRate((rxBytes - _censusByteBase) / seconds) + "B/s"
                              + " ovf=" + censusBoard.OverflowEvents.ToString(CultureInfo.InvariantCulture)
                            : "")
                        // R282g: SUM's own readout — the raw i32 energy the
                        // wire carries (never truncated, never hidden; his
                        // data-integrity law). The trace shows the window
                        // MEAN; this is the sum itself.
                        + (censusBoard != null && censusBoard.SumWindowsEmitted > 0
                            ? " Sigma=" + censusBoard.LastSumWindow.ToString(CultureInfo.InvariantCulture)
                              + "(#" + censusBoard.SumWindowsEmitted.ToString(CultureInfo.InvariantCulture) + ")"
                            : "")
                        + (stuckMax > 0
                            ? " stuck=" + stuckMax.ToString(CultureInfo.InvariantCulture)
                            : "")
                        + " ser=" + FormatRate(ScopeChart.MaxStreamPoints()) + "/ch"
                        + " vis=" + FormatRate(_activeSampleRate * _rollingWindowSeconds) + "/ch"
                        // R282aj: the retention's own number — the fill of
                        // the window the mirror holds (the census names the
                        // shortfall when the memory ceiling bites)
                        + " mir=" + RollingRetentionFillPercent().ToString(CultureInfo.InvariantCulture) + "%"
                        + BuildCensusXy()   // R282at-B54: the pair's own heartbeat (the frozen-ser=400 witness)
                        + BuildCensusPhosphor()   // R282at-B54: the phosphor's own heartbeat (the faint-ghost witness)
                        + " gen0=" + _gc0Rate.ToString("0", CultureInfo.InvariantCulture)
                        + "/s gen1=" + _gc1Rate.ToString("0", CultureInfo.InvariantCulture)
                        + "/s gen2=" + _gc2Rate.ToString("0", CultureInfo.InvariantCulture) + "/s"
                        // R282at-B10: the process's own memory, per second — the
                        // address-space wall's witness (the FEEE deaths sat at
                        // window >= 2 s where the mirror + FIFO retarget with
                        // their x2 transient; a 32-bit process's last numbers
                        // must be on the record when it dies)
                        + " mem=" + (Enf.OcsFFT.Core.ProcessMemory.PrivateBytes() >> 20).ToString(CultureInfo.InvariantCulture)
                        + "/" + (Enf.OcsFFT.Core.ProcessMemory.ManagedHeapBytes() >> 20).ToString(CultureInfo.InvariantCulture) + "MB";
                    // R282at-B8 (agent 3's wire): a second that GAINED dseq
                    // gaps says so at WARN — the census row counts, the WARN
                    // is the prominence (his B7 run: 28 gaps clustered in
                    // two stalled seconds, ~12,045 samples/ch each)
                    if (wireGaps > _censusWireGapBase)
                    {
                        Log.Warn("wire gap burst — " + (wireGaps - _censusWireGapBase).ToString(CultureInfo.InvariantCulture)
                            + " new dseq gap(s) this second (the host receive path under a stall, or the link; the census row carries the second's own fmax)");
                    }
                    _censusWireGapBase = wireGaps;
                    // R282: the rx= bases advance with the second (the
                    // drop-base law — the next line's delta is this second's)
                    if (censusBoard != null)
                    {
                        _censusDgramBase = rxDg;
                        _censusByteBase = rxBytes;
                    }
                    Log.Info(census);
                    _censusLines.Enqueue(census);   // R251i: the one-click record
                    if (_censusLines.Count > 64) _censusLines.Dequeue();
                    // R282at A5: the drain-owned meters (tmax/rmax/smax/
                    // dms/etk/cap/yld/boxs) are NO LONGER reset here — the
                    // drain rotates its own second at its tick head and
                    // this census READS the published block (reads, never
                    // resets — law 5). Only the UI-owned bands reset below.
                    _axisLagMinMs = double.MaxValue;   // R282f: the quake band resets with the second
                    _axisLagMaxMs = double.MinValue;
                    _axisLagSamples = 0;
                    _viewPinCount = 0;   // R282ai: the render-budget census resets with the second
                    _seriesRewriteCount = 0;
                    _persistPaintedCount = 0;   // R282at-B54: pcnt= is per-second (with the XY fields below)
                    _xyCensusWindow = 0;        // R282at-B54: xyw=/xyg=/xyn= are per-second
                    _xyCensusGuard = 0;
                    _xyCensusN = 0;
                }
            }
            return "gen0 " + _gc0Rate.ToString("0", CultureInfo.InvariantCulture)
                + "/s · gen1 " + _gc1Rate.ToString("0", CultureInfo.InvariantCulture)
                + "/s · gen2 " + _gc2Rate.ToString("0", CultureInfo.InvariantCulture)
                + "/s";
        }

        /// <summary>R251i: the last ~64 seconds of census lines, one per
        /// line — and onto the clipboard. Tools > Copy performance census
        /// calls this; the paste carries its own build id, so a number can
        /// never silently come from a stale build. Returns the same text
        /// (the caller previews it even when the clipboard is locked by
        /// another process).</summary>
        public string CopyCensusToClipboard()
        {
            string text = _censusLines.Count == 0
                ? "no census lines yet — start a rolling run and wait a few seconds"
                : string.Join(Environment.NewLine, _censusLines.ToArray());
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception)
            {
                // the clipboard is locked by another process — the return
                // value still carries the text (the preview shows it)
            }
            return text;
        }

        private void UpdateStatus()
        {
            // R251g: the status refresh is a periodic UI-thread guest — its
            // per-second worst cost lands in the census (smax)
            long stat0 = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateStatusInner();
            double statMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - stat0)
                / System.Diagnostics.Stopwatch.Frequency;
            if (statMs > _secStatMax) _secStatMax = statMs;
        }

        private bool HasDeviceIndexIntegrityAnomaly()
        {
            DeviceStreamSource[] taps = _runDeviceTapsFrozen;
            for (int i = 0; i < taps.Length; i++)
            {
                DeviceStreamSource tap = taps[i];
                if (tap.IndexIntegrityAnomaly) return true;
            }
            return false;
        }

        private void UpdateStatusInner()
        {
            string tier = _profile.Tier.Label();
            if (_running && _triggerMode)
            {
                StatusText.Text =
                    "profile " + tier +
                    "  |  TRIGGERED MODE " + (_singleShot ? "(single)" : "(continuous)")
                    + "  |  fs " + FormatRate(_activeSampleRate) + "S/s"
                    + "  |  window " + (_preSamples + _postSamples).ToString("N0", CultureInfo.InvariantCulture)
                    + " (pre " + _preSamples + " / post " + _postSamples + ")"
                    + "  |  capture #" + _captureCount
                    + "  |  " + _lastTriggerStatus
                    // R256: the census author now runs in BOTH regimes —
                    // before, UpdateGcRates (the M->N census writer) was
                    // called only on the rolling status branch, so trigger
                    // runs printed NOTHING (ENF: "census is not printed in
                    // trigger"). The call both feeds this line and writes
                    // the per-second log.
                    + "  |  GC " + UpdateGcRates();
            }
            else
            {
                double achievedPerChannel = _enabledCount > 0 ? _fps.PointsPerSecond / _enabledCount : 0;
                StatusText.Text =
                    "profile " + tier +
                    "  |  fs " + FormatRate(_activeSampleRate) + "S/s" +
                    "  |  achieved " + FormatRate(achievedPerChannel) + "S/s per channel" +
                    // R68: an idle scope does not render - show that instead of
                    // a misleading frame count (the R66/R67 overview repainted
                    // ~5x/s while stopped and read as "5 FPS"; now it is gated).
                    "  |  " + (_running
                        ? _fps.Fps.ToString("F0", CultureInfo.InvariantCulture) + " FPS"
                          + (!_triggerMode && _tickMs >= 0
                              ? " (tick " + _tickMs.ToString("F1", CultureInfo.InvariantCulture)
                                + " ms / budget " + TickIntervalMs.ToString("0",
                                    CultureInfo.InvariantCulture) + " ms)"
                              : "")
                          + "  |  GC " + UpdateGcRates()
                          + "  |  buf " + FormatRate(LiveBacklog()) + " · vis " + FormatRate(_activeSampleRate * _rollingWindowSeconds) + "/ch · ser " + FormatRate(ScopeChart.MaxStreamPoints()) + "/ch"
                        : "idle")
                    + ((_lastTriggerStatus.Length > 0 && !_running) ? "  |  " + _lastTriggerStatus : "")
                    + (_recorder != null
                        ? "  |  rec CH" + (_recChannel + 1) + " "
                          + (_recorder.BytesWritten / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) + " MB"
                        : "");
            }

            if (_running && HasDeviceIndexIntegrityAnomaly())
                StatusText.Text += "  |  DATA INDEX ERROR — samples rejected or accounting inexact; see stop summary";

            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                RunningMeasurements m = _measurements[ch];
                if (m.Count == 0)
                {
                    for (int metric = 0; metric < MetricCount; metric++)
                    {
                        _cells[metric, ch].Text = "\u2014";
                    }
                    if (_quickChips != null) _quickChips[ch].Visibility = Visibility.Collapsed;
                    continue;
                }
                // R75: the quick-measure chip (Vpp + frequency at a glance).
                // R256: a HIDDEN channel still streams and still measures —
                // its row said nothing before, and ENF read the numbers as
                // phantom channels ("a channel that is off still gets
                // measured"). Now the row names itself and dims; the
                // numbers stay because the acquisition is real.
                bool hidden = _chanVisible != null && ch < _chanVisible.Length && !_chanVisible[ch];
                // R282q (his «اگر اف اف تی فعال بود ... همون فرکانسی که
                // نشون میده رو کنار خودش بذاره»): the FFT's own tone
                // beside the edge-counter's — two engines, two numbers.
                double fftHz = Enf.OcsFFT.App.Services.ScopeTapHub.SpectrumPeakHz(ch, 3.0);
                if (_quickChips != null)
                {
                    _quickChips[ch].Visibility = Visibility.Visible;
                    _quickChips[ch].Opacity = hidden ? 0.45 : 1.0;
                    _quickChipText[ch].Text = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                        + (hidden ? " (hidden \u2014 still streaming)" : "")
                        + "  Vpp " + FormatValue(m.Vpp)
                        + "  \u00b7  " + FormatFrequency(m.FrequencyHz(MeasurementRateHz()))
                        + (fftHz > 0
                            ? "  \u00b7  FFT " + FormatFrequency(fftHz)
                            : "");
                }
                for (int metric = 0; metric < MetricCount; metric++)
                {
                    _cells[metric, ch].Opacity = hidden ? 0.45 : 1.0;
                }

                _cells[0, ch].Text = m.Count.ToString("N0", CultureInfo.InvariantCulture);
                _cells[1, ch].Text = FormatValue(m.Vpp);
                _cells[2, ch].Text = FormatValue(m.Min);
                _cells[3, ch].Text = FormatValue(m.Max);
                _cells[4, ch].Text = FormatValue(m.Mean);
                _cells[5, ch].Text = FormatValue(m.Rms);
                _cells[6, ch].Text = FormatFrequency(m.FrequencyHz(MeasurementRateHz()))
                    + (fftHz > 0
                        ? " \u00b7 FFT " + FormatFrequency(fftHz)
                        : "");
                _cells[7, ch].Text = (m.Duty * 100).ToString("F3", CultureInfo.InvariantCulture) + " %";
            }
        }

        private static string FormatValue(double value)
        {
            return value.ToString("F4", CultureInfo.InvariantCulture);
        }

        private static string FormatFrequency(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }

        // ==================================================================
        // Stage 4.5: display modes (Y-T · X-Y · persistence)
        // ==================================================================
        private int DisplayMode
        {
            get { return DisplayCombo == null ? 0 : Math.Max(0, DisplayCombo.SelectedIndex); }
        }

        // P1-7 (the audit's XY clamp item): the pair's LAST VALID picks —
        // the shared helper's memory. Seeded with the XAML's own
        // SelectedIndex attributes (X=0, Y=1), so the early-init answers
        // are exactly the old null-branch defaults.
        private int _xyXLastValid = 0;
        private int _xyYLastValid = 1;

        /// <summary>P1-7 (the audit's XY clamp item): ONE law for both
        /// X-Y combos — the LAST VALID read wins. A WPF reflow sets
        /// SelectedIndex=-1; the old clamps turned that into 0 on BOTH
        /// sides (the Y helper's Min ceiling only capped the top), the
        /// chart's same-line guard fired (xyg=1) and the X-Y view
        /// silently refused to draw though the user never touched a
        /// thing. THE LAW: a valid selection (0 &lt;= idx &lt; the combo's
        /// OWN item count) updates the memory and returns; anything else
        /// (-1, a transient out-of-range, a null combo during init)
        /// returns the memory — NEVER an invented 0. A deliberate
        /// same-line pick still reaches the guard: the guard is honest,
        /// the FEED of it was the bug. Proven in
        /// tools/mirrors/mirror_p17.py.</summary>
        private int SelectedXyChannel(System.Windows.Controls.ComboBox combo, ref int lastValid)
        {
            if (combo != null)
            {
                int idx = combo.SelectedIndex;
                if (idx >= 0 && idx < combo.Items.Count)
                {
                    lastValid = idx;   // the memory rides every valid read
                }
            }
            return lastValid;
        }

        private int SelectedXyXChannel()
        {
            return SelectedXyChannel(XyXCombo, ref _xyXLastValid);
        }

        private int SelectedXyYChannel()
        {
            return SelectedXyChannel(XyYCombo, ref _xyYLastValid);
        }

        private double DecayFactorFromCombo()
        {
            switch (PersistDecayCombo == null ? 1 : PersistDecayCombo.SelectedIndex)
            {
                case 0: return 0.80;   // short
                case 2: return 1.0;    // infinite
                default: return 0.94;  // long
            }
        }

        private void OnDisplayModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ScopeChart == null || ScopeHeatmap == null || DisplayCombo == null) return; // during InitializeComponent

            int mode = DisplayMode;
            // R282at-B52 (the evidence hole, closed): the display switch is
            // ON THE RECORD now — in both hang sessions the switch to
            // persistence was the one unlogged variable (the census is
            // UI-thread and dies with the freeze, so the mode never
            // reached the log; the diagnosis had to infer it from his
            // report plus the 3-second gap).
            Core.Log.Info("Display mode -> " + (mode == 0 ? "Y-T (rolling)" : mode == 1 ? "X-Y" : "persistence"));
            // R254-a (the clean-slate law — ENF's board round: switching to
            // X-Y or Persistence left the Y-T stream series ATTACHED with
            // their whole FIFO histories, so the X-Y view drew over stale
            // traces until the user cleared manually, and — worse — X-Y's
            // per-frame auto-range re-ranged over EVERY stale series: the
            // census caught 150-160 ms TICKS with the wall pinned and
            // 930 kS/s dropping while the mode was on. A mode change now
            // starts the view CLEAN: every line detaches, stream positions
            // reset, and the new mode's renderer owns an empty chart.
            if (mode != 0) InvalidateSearchForNewWindow();
            if (mode != 0) ScopeChart.ClearAll();
            if (mode != 0) ClearMaskOverlay("mask needs the YT (time) display");   // R123
            else if (MaskCheck != null && MaskCheck.IsChecked == true) DrawMaskOverlay();   // R123b
            bool xy = mode == 1;
            bool persist = mode == 2;
            // R269: the axis titles follow the mode (X-Y plots values, not
            // time) — the units stay on the graticule in every view.
            ScopeChart.SetAxisStyle(xy ? "X (V)" : "Time (s)", xy ? "Y (V)" : "Level (div)",
                AxisTickStyle.Si, xy ? AxisTickStyle.Si : AxisTickStyle.Plain);
            XyXCombo.Visibility = xy ? Visibility.Visible : Visibility.Collapsed;
            XyYCombo.Visibility = xy ? Visibility.Visible : Visibility.Collapsed;
            PersistDecayCombo.Visibility = persist ? Visibility.Visible : Visibility.Collapsed;
            // R181: the phosphor view owns the MAIN window — a floating
            // waveform comes home instead of blanking its window.
            if (persist && WaveformHost.IsFloating)
            {
                WaveformHost.Redock();
                ConfigHint.Text = "Persistence mode uses the main window — the waveform docked back.";
            }
            ScopeChart.Visibility = persist ? Visibility.Collapsed : Visibility.Visible;
            ScopeHeatmap.Visibility = persist ? Visibility.Visible : Visibility.Collapsed;

            // Cursors are a Y-T concept (there the X axis is time).
            CursorsVerticalCheck.IsEnabled = mode == 0;
            CursorsHorizontalCheck.IsEnabled = mode == 0;
            if (mode == 0)
            {
                if (CursorsVerticalCheck.IsChecked == true || CursorsHorizontalCheck.IsChecked == true)
                {
                    ApplyCursors();
                }
            }
            else
            {
                ScopeChart.SetCursors(false, false, 0, 0, 0, 0);
                _cursorOffsetsValid = false;
                if (CursorReadoutText != null) CursorReadoutText.Text = "";
            }

            // R282at-B50: the X-Y rings are retired — nothing to clear here
            // (the pair reads the stream mirrors; a mode switch re-renders
            // from whatever the mirror holds).

            if (xy)
            {
                ScopeChart.SetAxisAutoRange(true, true);
            }
            if (persist)
            {
                ScopeHeatmap.SetAxisTitles("time (s)", "voltage (div)");
                ResetDisplayBuffers();
                _displayWindowSamples = (int)WindowSamples(_activeSampleRate);
            }
            if (mode == 0 && _running && !_triggerMode)
            {
                // Returning to Y-T mid-run: restart the rolling trace cleanly.
                // R282aj: the same window-scaled retention as a fresh run.
                EnsureRollingRetention();
                // R282at-B20 (the external agents' find): NO fresh series
                // mid-run — the restart KEEPS the live FIFO objects (the
                // R104c swap class stays dead on this path too; FIFO-ONCE
                // whole), clears their points, and resets the mirror grid.
                ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());
                ApplyGraticule();
            }
            // A stopped file's retained Y-T window is not an X-Y axis; a
            // persistence switch can also retire that window altogether.
            RefreshFileZoom();
        }

        private PersistenceMap EnsurePersistence()
        {
            if (_persistenceMap == null)
            {
                _persistenceMap = new PersistenceMap(PersistXBins, PersistYBins,
                    -GraticuleHalfDivisions, GraticuleHalfDivisions);
            }
            return _persistenceMap;
        }

        private void ResetDisplayBuffers()
        {
            InvalidateSearchForNewWindow();
            if (_persistRings != null)
            {
                for (int i = 0; i < _persistRings.Length; i++) _persistRings[i].Clear();
            }
            for (int i = 0; i < _deepBuffer.Length; i++) _deepBuffer[i].Clear();
            // R65 (S7-04): the seam ledger rides the ring's own reset — a
            // fresh buffer starts with NO seams and NO fed history (the
            // ledger's coordinates count THIS ring's feeds only).
            if (_deepFedTotalR65 != null)
            {
                for (int i = 0; i < _deepFedTotalR65.Length; i++) _deepFedTotalR65[i] = 0;
            }
            if (_deepSeamsR65 != null)
            {
                for (int i = 0; i < _deepSeamsR65.Length; i++) _deepSeamsR65[i].Clear();
            }
            for (int i = 0; i < _deepWindow.Length; i++) _deepWindow[i] = null;
            for (int i = 0; i < _frozenRecord.Length; i++) _frozenRecord[i] = null;   // R278
            _deepWindowFullRate = false;   // R173
            _deepWindowFileStart = -1;
            _deepWindowFileSamples = null; _deepWindowFileRate = 0;
            _persistenceMap = null;
            ScopeHeatmap.ClearAll();
        }

        private void PrepareDisplayForRun()
        {
            _displayWindowSamples = (int)WindowSamples(_activeSampleRate);
            ResetDisplayBuffers();
        }

        /// <summary>R282at-B50: the private X-Y rings are RETIRED — the
        /// X-Y pair reads the stream mirrors (TrySnapshotXyPair in
        /// SimpleLineChart), paired on the wire's absolute grid index.
        /// The old rings tail-aligned by COUNT: a wire gap on one channel
        /// left it behind and every pair below the gap skewed.</summary>

        /// <summary>R234: the persistence carry's ring. The drain leaves
        /// less than one window and the next tick adds at most
        /// _pointsPerTick samples, so a window + pointsPerTick + margin
        /// ring never tail-drops in practice. (If a pathological tick ever
        /// exceeded it, AddRange keeps the NEWEST data — one window would
        /// paint slightly stale content; never a crash, never the old
        /// RemoveRange shift.)</summary>
        private void AppendPersistCarry(int ch, double[] view)
        {
            // R282at-B52 (the two-thread rebuild race, closed): the rings'
            // REBUILD is gated now. The old call ran EnsurePersistRings from
            // BOTH threads (the drain worker here, the UI's
            // RenderPersistenceRolling): the worker could swap
            // _persistRings/_persistRingCap mid-render — a torn pair and a
            // RemoveHead-vs-count hazard. The gate serializes the (rare)
            // rebuild against the UI's; the ring's own leaf gate still
            // guards the data. The field is read ONCE — the UI's rebuild
            // swaps the array between this worker's calls.
            lock (_persistRingGate)
            {
                EnsurePersistRings();
            }
            var ring = _persistRings[ch];
            if (ring != null) ring.AddRange(view);
        }

        private void EnsurePersistRings()
        {
            // R282at-B52: the SCRATCH moved out (UI-only — the worker must
            // never reassign the render loop's own buffer mid-tick), and
            // every caller holds _persistRingGate (the worker's append, the
            // UI's render tick) — the rebuild is never unsynchronized.
            int cap = Math.Max(4096, _displayWindowSamples + _pointsPerTick + 1024);
            if (_persistRings != null && _persistRingCap == cap) return;
            var rings = new ScopeAcquisition.DeepRing[ChannelCatalog.AnalogInputCount];   // R253: the two-channel law
            for (int i = 0; i < rings.Length; i++)
            {
                rings[i] = new ScopeAcquisition.DeepRing(cap);
                if (_persistRings != null && _persistRings[i].Count > 0)
                {
                    int keep = Math.Min(_persistRings[i].Count, cap);
                    var tail = new double[keep];
                    _persistRings[i].CopyTail(tail);
                    rings[i].AddRange(tail);
                }
            }
            _persistRings = rings;
            _persistRingCap = cap;
        }

        private void RenderXy()
        {
            // R282at-B50 (his «منحنی هیسترزیس ... ساعتشون تحت تأثیر»
            // verdict): the X-Y frame reads the STREAM MIRRORS — the pair
            // is built on the wire's own ABSOLUTE GRID INDEX (X[i] with
            // Y[i] at the SAME device sample; a hole on either line breaks
            // the curve honestly — a NaN seam). The old private rings
            // tail-aligned by COUNT: a wire gap on one channel left it
            // behind and every pair below the gap skewed — the hysteresis
            // loop's timing drifted with every gap burst (his bench: 256
            // in one session). The private ring machinery is retired; the
            // parametric handoff (SetParametricData) is unchanged.
            int xch = SelectedXyXChannel();
            int ych = SelectedXyYChannel();
            int budget = _profile.ScopeMaxPointsPerRender;
            if (ChartSinkBudgetCap > 0 && budget > ChartSinkBudgetCap)
            {
                budget = ChartSinkBudgetCap;   // R282at-B49: the safe-mode cap covers the X-Y handoff too
            }
            double[] px, py;
            long xyWindow = Math.Max(2, (long)_displayWindowSamples);
            bool drew = ScopeChart.TrySnapshotXyPair(xch, ych, xyWindow, budget, out px, out py);
            // R282at-B54 (the witness video's frozen pair): the census
            // carries the call's own numbers — xyw= the window used, xyg=
            // the chart's guard bits (4=uniform, 8=linear, 32=span,
            // 128=drew), xyn= the points that landed. The witness froze
            // at ser=400 for 10 s with tf=40/mir=100%/ep=1/1 — every
            // static path and an exact-port simulation yield n=window
            // there, so the next session's line names the guard itself.
            _xyCensusWindow = xyWindow;
            _xyCensusGuard = ScopeChart.LastXyGuardBits;
            _xyCensusN = drew && px != null ? px.Length : 0;
            if (!drew)
            {
                return;   // no coherent pair yet — the last drawn frame stands
            }
            ScopeChart.SetParametricData(0, px, py);
        }

        private void RenderPersistenceHeatmap(double xStart, double spanSeconds)
        {
            if (spanSeconds <= 0 || _persistenceMap == null) return;
            ScopeHeatmap.SetData(_persistenceMap.Grid, xStart, spanSeconds / _persistenceMap.XBins,
                -GraticuleHalfDivisions, 2.0 * GraticuleHalfDivisions / _persistenceMap.YBins);
            ScopeHeatmap.SetColorRange(0.0, Math.Max(1.0, _persistenceMap.Max()));
            ScopeHeatmap.SetAxisRanges(xStart, xStart + spanSeconds,
                -GraticuleHalfDivisions, GraticuleHalfDivisions);
        }

        private void RenderPersistenceRolling()
        {
            // R282at-B52 (his «persistence — not responding» verdict, round
            // 2 — the off-arm acquittal): the drain is RATE-BOUNDED now.
            // The old loop consumed one FULL map Decay (51,200 cells) per
            // completed window with NO per-tick bound: at small windows the
            // producer completes thousands of windows per second and the
            // loop's cost explodes (his night census: tick= climbing
            // 4 -> 25 ms as the window shrank 10 -> 1 ms; at ~100 µs
            // windows the consumer mathematically cannot keep up — the UI
            // thread never returns: Not Responding, Event 1002 — twice,
            // the second time with the WHOLE SciChart ingestion cut by
            // OCSFFT_CHART_SINK=off, which acquits the chart and convicts
            // this loop's arithmetic). THE LAW: the fade is TIME-based
            // (ONE decay per display tick — the fade speed no longer
            // varies with the timebase), the drain is bounded (at most 16
            // windows per tick), and when the producer outruns the bounded
            // drain the STALE surplus is dropped in bulk and NAMED (the
            // once-per-second warn + the counter — drops are honest, never
            // silent). The phosphor paints the newest history it can
            // afford; the UI thread always comes back.
            lock (_persistRingGate)
            {
                EnsurePersistRings();   // B52: the rebuild is serialized against the worker's append-side ensure
            }
            if (_persistWindowScratch == null || _persistWindowScratchCap != _displayWindowSamples)
            {
                _persistWindowScratch = new double[Math.Max(1, _displayWindowSamples)];   // B52: UI-only — the worker never touches the scratch again
                _persistWindowScratchCap = _displayWindowSamples;
            }
            int firstEnabled = -1;
            long minCarry = long.MaxValue;
            for (int ch = 0; ch < _persistRings.Length; ch++)
            {
                if (_sources[ch] == null) continue;
                if (firstEnabled < 0) firstEnabled = ch;
                if (_persistRings[ch].Count < minCarry) minCarry = _persistRings[ch].Count;
            }
            if (firstEnabled < 0 || _displayWindowSamples <= 0) return;

            PersistenceMap map = EnsurePersistence();
            map.Decay(DecayFactorFromCombo());   // B52: ONE decay per display tick — the time-based fade
            // R282at-B53 (his «کلان چیز نمایش داده نمیشه» verdict): the
            // B52 blunt 16-window cap starved the paint at small windows —
            // 16 windows x 10 samples = 160 samples per tick against a
            // phosphor that decays every tick = a dark screen. The real
            // cost driver was never the paint (AddWindow bins each SAMPLE
            // once — cheap) but the DECAY (51,200 cells per window, now
            // once per tick). THE DUAL BUDGET: paint up to 256 windows AND
            // ~131k samples per tick — his own death game needs ~233
            // windows/tick (14k windows/s at 60 fps), so the paint is
            // FULL-DENSITY at his rates and the work stays bounded
            // (256 drain iterations + 131k bin-adds, well under 1 ms).
            int drained = 0;
            long painted = 0;
            const int PersistWindowsPerTick = 256;
            const long PersistSamplesPerTick = 131072;
            while (minCarry >= _displayWindowSamples && drained < PersistWindowsPerTick
                && (painted == 0 || painted + _displayWindowSamples <= PersistSamplesPerTick))
            {
                // every enabled channel paints its window into the shared phosphor map
                for (int ch = 0; ch < _persistRings.Length; ch++)
                {
                    if (_sources[ch] == null) continue;
                    // R234: the drain copies the OLDEST window into the
                    // REUSED scratch (the old path allocated a fresh window
                    // array per channel per completed window) and drops it
                    // from the ring's head in O(1) — no shift, no garbage.
                    _persistRings[ch].CopyHead(_persistWindowScratch);
                    _persistRings[ch].RemoveHead(_displayWindowSamples);
                    map.AddWindow(_persistWindowScratch);
                }
                drained++;
                painted += _displayWindowSamples;   // R282at-B53: the sample budget rides the loop
                _persistPaintedCount++;             // R282at-B54: the census's pcnt= — the phosphor's own heartbeat
                minCarry = long.MaxValue;
                for (int ch = 0; ch < _persistRings.Length; ch++)
                {
                    if (_sources[ch] == null) continue;
                    if (_persistRings[ch].Count < minCarry) minCarry = _persistRings[ch].Count;
                }
            }
            if (minCarry >= _displayWindowSamples)
            {
                // B52: the producer outran the bounded drain — drop the
                // STALE surplus (the oldest, past the budget painted) in
                // bulk and NAME it. The newest window stays for the next
                // tick. (B53: with the dual budget this fires only past
                // 256 windows/tick — beyond his own death game's ~233.)
                long dropWindows = minCarry / _displayWindowSamples;
                int dropSamples = (int)Math.Min(int.MaxValue, dropWindows * _displayWindowSamples);
                for (int ch = 0; ch < _persistRings.Length; ch++)
                {
                    if (_sources[ch] == null) continue;
                    _persistRings[ch].RemoveHead(dropSamples);   // RemoveHead clamps at 0 — channels with less are simply emptied
                }
                _persistDroppedWindows += dropWindows;
                int nowMs = Environment.TickCount;
                if (nowMs - _persistDropWarnMs >= 1000)
                {
                    _persistDropWarnMs = nowMs;
                    Log.Warn("persistence drain capped — " + dropWindows.ToString(CultureInfo.InvariantCulture)
                        + " stale window(s) dropped this tick (total " + _persistDroppedWindows.ToString(CultureInfo.InvariantCulture)
                        + "): the producer outran the bounded drain; the phosphor keeps the newest history it can afford (R282at-B52).");
                }
            }
            RenderPersistenceHeatmap(0.0, _displayWindowSamples / _activeSampleRate);
        }

        // ==================================================================
        // Stage 4.6: DeepMeasure (per-cycle statistics)
        // ==================================================================
        private sealed class DeepRow
        {
            public string N { get; private set; }
            public string Freq { get; private set; }
            public string Period { get; private set; }
            public string Duty { get; private set; }
            public string Rise { get; private set; }
            public string Fall { get; private set; }
            public string Vpp { get; private set; }
            public string Mean { get; private set; }

            public DeepRow(int n, DeepCycle c)
            {
                N = n.ToString(CultureInfo.InvariantCulture);
                Freq = FormatFrequency(c.FrequencyHz);
                Period = FormatCursorSeconds(c.PeriodSeconds);
                Duty = c.Duty.HasValue ? (100.0 * c.Duty.Value).ToString("F3", CultureInfo.InvariantCulture) + "%" : "—";
                Rise = c.RiseSeconds.HasValue ? FormatCursorSeconds(c.RiseSeconds.Value) : "—";
                Fall = c.FallSeconds.HasValue ? FormatCursorSeconds(c.FallSeconds.Value) : "—";
                Vpp = c.Vpp.ToString("F3", CultureInfo.InvariantCulture) + " V";
                Mean = c.Mean.ToString("F3", CultureInfo.InvariantCulture) + " V";
            }
        }

        private void OnDeepMeasure(object sender, RoutedEventArgs e)
        {
            int ch = Math.Max(0, Math.Min(_deepBuffer.Length - 1,   // R253: the two-channel law — the clamp rides the arrays, not a hard-coded 4
                DeepChannelCombo.SelectedIndex));
            if (!_running && IsLazyFileCapture && !_deepWindowFullRate)
            {
                _deepGeneration++;   // retire any older asynchronous result, too
                DeepMeasureSummary.Text = "DeepMeasure: the sparse file preview is not a full-rate window — use Go to sample first.";
                DeepMeasureList.ItemsSource = null;
                return;
            }

            double[] data;
            double fs = _activeSampleRate;
            string source;
            int[] epochBreaksR65 = null;   // known seams mapped into this snapshot's coordinates
            if (!_running && _loadedCapture != null)
            {
                if (ch != 0)
                {
                    _deepGeneration++;
                    DeepMeasureSummary.Text = "DeepMeasure: an analog .enfcap file contains CH1 only.";
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
                long fileStart;
                long fileCount;
                if (IsLazyFileCapture)
                {
                    if (!_deepWindowFullRate || _deepWindowFileStart < 0
                        || _deepWindow[0] == null || _deepWindow[0].Length == 0)
                    {
                        _deepGeneration++;
                        DeepMeasureSummary.Text = "DeepMeasure: choose Go to sample for a full-rate file window.";
                        DeepMeasureList.ItemsSource = null;
                        return;
                    }
                    data = _deepWindow[0];
                    fileStart = _deepWindowFileStart;
                    fileCount = _loadedBigCount;
                    source = "file window (CH1; payload checksum not verified)";
                }
                else
                {
                    data = _loadedCapture.Samples;
                    if (data == null || data.Length == 0)
                    {
                        _deepGeneration++;
                        DeepMeasureSummary.Text = "DeepMeasure: this file has no samples.";
                        DeepMeasureList.ItemsSource = null;
                        return;
                    }
                    fileStart = 0;
                    fileCount = data.Length;
                    source = "file (CH1; payload checksum verified when loaded)";
                }
                fs = _loadedCapture.SampleRateHz;
                if (_loadedCapture.Interrupted) source += " · interrupted prefix";
                try
                {
                    epochBreaksR65 = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, fileStart, data.Length);
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException)
                {
                    _deepGeneration++;
                    DeepMeasureSummary.Text = "DeepMeasure refused: " + ex.Message;
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
            }
            else if (_triggerMode && _deepWindow[ch] != null && _deepWindow[ch].Length > 0)
            {
                data = _deepWindow[ch];
                source = "last triggered window";
            }
            else if (_deepBuffer[ch].Count > 1)
            {
                data = _deepBuffer[ch].ToArray();
                source = "rolling buffer (since Run)";
                // R19/V2 S7-01: the ring is the ACQUIRED (reshaped) stream —
                // its clock is MeasurementRateHz(); the wire rate doubled
                // every frequency and halved every period in HighRes. The
                // file branch carries the file's header rate; the
                // triggered-window branch keeps the wire rate (raw grid).
                fs = MeasurementRateHz();
                // R65 (S7-04): the seam ledger mapped into the snapshot's
                // own coordinates — the ring holds the LAST Count fed
                // samples (offset = fed - count), a seam older than the
                // window is gone with the samples it tore (the feed pruned
                // it), and the exact edges are no-ops (a break at 0 or at
                // count names nothing inside the block). File windows map
                // their retained-file ledger above; a live triggered
                // window remains a separate acquisition path.
                if (_deepFedTotalR65 != null && ch < _deepFedTotalR65.Length
                    && _deepSeamsR65 != null && ch < _deepSeamsR65.Length)
                {
                    long offsetR65 = _deepFedTotalR65[ch] - data.Length;
                    Queue<long> seamsQ = _deepSeamsR65[ch];
                    if (seamsQ.Count > 0)
                    {
                        var mappedR65 = new List<int>(seamsQ.Count);
                        foreach (long s in seamsQ)
                        {
                            long rel = s - offsetR65;
                            if (rel > 0 && rel < data.Length) mappedR65.Add((int)rel);
                        }
                        if (mappedR65.Count > 0) epochBreaksR65 = mappedR65.ToArray();
                    }
                }
            }
            else
            {
                DeepMeasureSummary.Text = "no data — Run, trigger, or open a .enfcap first";
                DeepMeasureList.ItemsSource = null;
                return;
            }

            // R282i (his CH2 freeze): the old 2M-sample worker gate NEVER
            // fired for a rolling run — the deep ring caps at 1M, so the
            // analysis always ran SYNCHRONOUSLY ON THE UI THREAD (and the
            // engine's crossing search was quadratic in the cycle count —
            // CH2's higher frequency froze the app for seconds, then
            // worse). EVERY analysis rides the worker now; the UI thread
            // only renders. Worker + generation guard (the established
            // pattern); the picked arrays are stable snapshots (copies or
            // per-capture windows), safe to read off-thread.
            {
                int generation = ++_deepGeneration;
                DeepMeasureSummary.Text = "analysing " + data.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples…";
                DeepMeasureList.ItemsSource = null;
                double[] snapshot = data;
                double rate = fs;
                int channel = ch;
                string label = source;
                System.Threading.Tasks.Task.Run(delegate
                {
                    DeepMeasureResult result = null;
                    Exception failure = null;
                    try { result = DeepMeasure.Analyze(snapshot, rate, epochBreaksR65); }
                    catch (Exception ex) { failure = ex; }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _deepGeneration) return;   // a newer request owns the panel
                        if (failure != null)
                        {
                            DeepMeasureSummary.Text = "DeepMeasure failed: " + failure.Message;
                            return;
                        }
                        ShowDeepResult(result, channel, label, snapshot.Length);
                    }));
                });
            }
        }

        private void ShowDeepResult(DeepMeasureResult result, int ch, string source, int sampleCount)
        {
            if (result == null || result.CycleCount == 0)
            {
                DeepMeasureSummary.Text = "CH" + (ch + 1) + " · " + source
                    + " · " + sampleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples — no complete cycles (needs a repetitive waveform)"
                    + (result != null && result.SeamCount > 0   // R65: a seamed answer never masquerades as a contiguous one
                        ? " · " + result.SeamCount.ToString(CultureInfo.InvariantCulture) + " seam(s) never crossed" : "");
                DeepMeasureList.ItemsSource = null;
                return;
            }

            double fMin = double.MaxValue, fMax = double.MinValue, fSum = 0;
            double dutySum = 0; int dutyCount = 0;
            double riseSum = 0; int riseCount = 0;
            double fallSum = 0; int fallCount = 0;
            double vppSum = 0;
            for (int i = 0; i < result.Cycles.Count; i++)
            {
                DeepCycle c = result.Cycles[i];
                if (c.FrequencyHz < fMin) fMin = c.FrequencyHz;
                if (c.FrequencyHz > fMax) fMax = c.FrequencyHz;
                fSum += c.FrequencyHz;
                vppSum += c.Vpp;
                if (c.Duty.HasValue) { dutySum += c.Duty.Value; dutyCount++; }
                if (c.RiseSeconds.HasValue) { riseSum += c.RiseSeconds.Value; riseCount++; }
                if (c.FallSeconds.HasValue) { fallSum += c.FallSeconds.Value; fallCount++; }
            }
            int nCycles = result.Cycles.Count;
            DeepMeasureSummary.Text = "CH" + (ch + 1) + " · " + source
                + " · " + nCycles + " cycles · f " + FormatFrequency(fSum / nCycles)
                + " (min " + FormatFrequency(fMin) + " / max " + FormatFrequency(fMax) + ")"
                + " · duty " + (dutyCount > 0 ? (100.0 * dutySum / dutyCount).ToString("F3", CultureInfo.InvariantCulture) + "%" : "—")
                + " · rise " + (riseCount > 0 ? FormatCursorSeconds(riseSum / riseCount) : "—")
                + " · fall " + (fallCount > 0 ? FormatCursorSeconds(fallSum / fallCount) : "—")
                + " · Vpp " + (vppSum / nCycles).ToString("F3", CultureInfo.InvariantCulture) + " V"
                + (result.SeamCount > 0   // R65 (S7-04): the seams the analysis refused to cross, named on the panel
                    ? " · " + result.SeamCount.ToString(CultureInfo.InvariantCulture) + " seam(s) — no cycle spans one" : "");

            // Never materialise unbounded rows (a huge capture can hold
            // millions of cycles — the R52 hands-on hang). The SUMMARY
            // always covers every cycle; the table shows the first rows.
            const int RowCap = 1000;
            int shown = Math.Min(nCycles, RowCap);
            if (nCycles > shown)
            {
                DeepMeasureSummary.Text += " · showing first " + shown.ToString("N0", CultureInfo.InvariantCulture)
                    + " of " + nCycles.ToString("N0", CultureInfo.InvariantCulture) + " cycles in the table";
            }
            var rows = new List<DeepRow>(shown);
            for (int i = 0; i < shown; i++) rows.Add(new DeepRow(i + 1, result.Cycles[i]));
            DeepMeasureList.ItemsSource = rows;
        }

        // ==================================================================
        // Stage 4.9: data export (CSV/JSON) + reference overlay
        // ==================================================================
        // These export formats describe a uniform grid and do not carry
        // the file's gap ledger. Refuse a window with an interior declared
        // seam rather than writing fabricated adjacent timestamps.
        private string FileExportRefusal(long fileCount, long start, int length)
        {
            try
            {
                if (CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, start, length).Length > 0)
                    return "Export refused: the selected file span crosses a recorded gap. Choose a window wholly on one side; these formats do not preserve gap metadata.";
                return null;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException)
            {
                return "Export refused: " + ex.Message;
            }
        }

        /// <summary>The freshest RAW data per channel (pre-transform volts).</summary>
        private double[][] CollectExportChannels(out string[] names, out double fs,
            out double t0, out string source, out string refusal)
        {
            fs = _activeSampleRate;
            t0 = 0.0;
            source = "";
            refusal = null;
            if (!_running && _loadedCapture != null && !IsLazyFileCapture)
            {
                if (_loadedCapture.Samples == null || _loadedCapture.Samples.Length == 0)
                {
                    names = new string[0];
                    refusal = "Export: the opened file has no samples.";
                    return new double[0][];
                }
                refusal = FileExportRefusal(_loadedCapture.Samples.Length, 0, _loadedCapture.Samples.Length);
                if (refusal != null) { names = new string[0]; return new double[0][]; }
                names = new[] { "CH1" };
                fs = _loadedCapture.SampleRateHz;
                source = "file (payload checksum verified when loaded" + (_loadedCapture.Interrupted ? "; interrupted prefix" : "") + ") " + _loadedFileName;
                return new double[][] { _loadedCapture.Samples };
            }
            if (!_running && IsLazyFileCapture)
            {
                if (!_deepWindowFullRate || _deepWindow[0] == null || _deepWindow[0].Length == 0)
                {
                    names = new string[0];
                    source = "sparse file preview — choose Go to sample for a full-rate window";
                    refusal = "Export: choose Go to sample for a full-rate file window; the sparse preview cannot be exported as raw samples.";
                    return new double[0][];
                }
                refusal = FileExportRefusal(_loadedBigCount, _deepWindowFileStart, _deepWindow[0].Length);
                if (refusal != null) { names = new string[0]; return new double[0][]; }
                names = new[] { "CH1" };
                fs = _loadedCapture.SampleRateHz;
                t0 = _lastWindowT0;
                source = "file (deep; payload checksum not verified" + (_loadedCapture.Interrupted ? "; interrupted prefix" : "") + ") shown window " + _loadedFileName;
                return new double[][] { _deepWindow[0] };
            }
            var channels = new List<double[]>();
            var labels = new List<string>();
            bool anyWindow = false;
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                if (_deepWindow[ch] != null && _deepWindow[ch].Length > 0) anyWindow = true;
            }
            if (anyWindow && _triggerMode)
            {
                // Last triggered window (all channels that produced one).
                for (int ch = 0; ch < _deepWindow.Length; ch++)
                {
                    if (_deepWindow[ch] == null || _deepWindow[ch].Length == 0) continue;
                    channels.Add(_deepWindow[ch]);
                    labels.Add("CH" + (ch + 1));
                }
                t0 = _lastWindowT0;
                source = "last triggered window";
            }
            else
            {
                for (int ch = 0; ch < _deepBuffer.Length; ch++)
                {
                    if (_deepBuffer[ch].Count == 0) continue;
                    channels.Add(_deepBuffer[ch].ToArray());
                    labels.Add("CH" + (ch + 1));
                }
                source = "rolling buffer (since Run)";
            }
            names = labels.ToArray();
            return channels.ToArray();
        }

        private void OnExportData(object sender, RoutedEventArgs e)
        {
            string[] names;
            double fs, t0;
            string source, refusal;
            double[][] channels = CollectExportChannels(out names, out fs, out t0, out source, out refusal);
            if (channels.Length == 0)
            {
                ConfigHint.Text = refusal ?? "Export: no data yet — Run, trigger, or open a .enfcap first.";
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV table (*.csv)|*.csv|JSON document (*.json)|*.json|MATLAB matrix (*.mat)|*.mat|WAV float32, normalized (*.wav)|*.wav|WAV PCM16, normalized (*.wav)|*.wav|WAV PCM24, normalized (*.wav)|*.wav|All files|*.*",
                FileName = "scope-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            };
            if (dialog.ShowDialog(this) != true) return;
            bool json = dialog.FilterIndex == 2;
            bool mat = dialog.FilterIndex == 3;   // R126 (E3.5): the MATLAB path
            // R193 (A7): the WAV depths — float32 carries the normalized
            // values verbatim; 16/24-bit quantize and clip at full scale.
            int wavDepth = dialog.FilterIndex == 4 ? 0
                : dialog.FilterIndex == 5 ? 1
                : dialog.FilterIndex == 6 ? 2 : -1;

            // Snapshot copies (the buffers keep moving) + a worker: a full
            // rolling buffer is up to 4 M values — never build the text on
            // the UI thread (generation-guarded, the R53 pattern).
            int generation = ++_exportGeneration;
            // R67 (S8-03): NO second copy — every CollectExportChannels
            // branch hands either a FRESH array (the ring's ToArray) or a
            // REPLACE-ONLY reference (the loaded capture, the triggered
            // window — replaced by reference on the next capture/file,
            // never mutated in place), so the background writer reads a
            // stable snapshot as it is. The old defensive copy was pure
            // waste (one full N x 8 bytes per channel — 40 MB each at 5M).
            double[][] snapshot = channels;
            var namesCopy = (string[])names.Clone();
            string path = dialog.FileName;
            double rate = fs, origin = t0;
            string src = source;
            ConfigHint.Text = "Exporting " + snapshot.Length + " channel(s)…";

            System.Threading.Tasks.Task.Run(delegate
            {
                if (mat)
                {
                    // R126 (E3.5): MATLAB Level 5 — one variable per channel
                    // (CH1..) + sample_rate + t0. Doubles only, documented.
                    try
                    {
                        var matVariables = new Dictionary<string, double[]>();
                        for (int c = 0; c < snapshot.Length; c++)
                        {
                            matVariables[namesCopy[c]] = snapshot[c];
                        }
                        matVariables["sample_rate"] = new[] { rate };
                        matVariables["t0"] = new[] { origin };
                        MatExport.Save(path, matVariables);
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (generation != _exportGeneration) return;
                            ConfigHint.Text = "Export failed: " + ex.Message;
                        }));
                        return;
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _exportGeneration) return;
                        ConfigHint.Text = "Exported " + snapshot.Length + " channel(s) -> "
                            + System.IO.Path.GetFileName(path) + " (MATLAB Level 5; " + src + ")";
                    }));
                    return;
                }
                if (wavDepth >= 0)
                {
                    // R193 (A7): the WAV export. WAV lives in [-1, +1] —
                    // the honest scale is STATED, never invented: the
                    // largest |V| across the exported channels maps to
                    // full scale (an all-zero export writes zeros).
                    try
                    {
                        double peak = 0;
                        for (int c = 0; c < snapshot.Length; c++)
                        {
                            for (int i = 0; i < snapshot[c].Length; i++)
                            {
                                double v = Math.Abs(snapshot[c][i]);
                                if (v > peak) peak = v;
                            }
                        }
                        var normalized = new double[snapshot.Length][];
                        for (int c = 0; c < snapshot.Length; c++)
                        {
                            normalized[c] = new double[snapshot[c].Length];
                            for (int i = 0; i < snapshot[c].Length; i++)
                            {
                                normalized[c][i] = peak > 0
                                    ? snapshot[c][i] / peak : 0.0;
                            }
                        }
                        var depth = (Enf.OcsFFT.Core.Audio.WavDepth)wavDepth;
                        Enf.OcsFFT.Core.Audio.WavFile.Write(path, normalized,
                            rate, depth);
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (generation != _exportGeneration) return;
                            ConfigHint.Text = "Export failed: " + ex.Message;
                        }));
                        return;
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _exportGeneration) return;
                        ConfigHint.Text = "Exported " + snapshot.Length
                            + " channel(s) -> "
                            + System.IO.Path.GetFileName(path)
                            + " (WAV, normalized to the largest |V|; " + src + ")";
                    }));
                    return;
                }
                int rows;
                try
                {
                    rows = ScopeExport.RowCount(snapshot);
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _exportGeneration) return;
                        ConfigHint.Text = "Export failed: " + ex.Message;
                    }));
                    return;
                }
                try
                {
                    // R67 (S8-03): the STREAMING twin — the document never
                    // materialises (the old path built the whole text in
                    // RAM: a 320 MB StringBuilder preallocation at the 2ch
                    // x 5M bench, doubled by ToString()); one 1 MiB writer
                    // buffer, a progress callback every 1 Mi rows.
                    using (var exportWriterR67 = new System.IO.StreamWriter(
                        path, false, new System.Text.UTF8Encoding(false), 1 << 20))
                    {
                        if (json)
                        {
                            ScopeExport.WriteJson(exportWriterR67, snapshot, namesCopy, rate, origin, src,
                                delegate (long doneR67) { ExportProgressR67(generation, doneR67); });
                        }
                        else
                        {
                            ScopeExport.WriteCsv(exportWriterR67, snapshot, namesCopy, rate, origin,
                                delegate (long doneR67) { ExportProgressR67(generation, doneR67); });
                        }
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _exportGeneration) return;
                        ConfigHint.Text = "Export failed: " + ex.Message;
                    }));
                    return;
                }
                int rowCount = rows;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _exportGeneration) return;
                    ConfigHint.Text = "Exported " + rowCount.ToString("N0", CultureInfo.InvariantCulture)
                        + " rows x " + snapshot.Length + " channel(s) (" + src + ") -> " + System.IO.Path.GetFileName(path);
                }));
            });
        }

        // The UI thread owns the generation and pending flag. The worker
        // owns disposal; the shared gate serializes disposal with Cancel.
        private void RetireReferenceRead()
        {
            _refReadGeneration++;
            _refReadPending = false;
            lock (_refReadCtsGate)
            {
                var old = _refReadCts;
                _refReadCts = null;
                if (old != null) old.Cancel();
            }
        }

        /// <summary>
        /// Reference overlay: a saved .enfcap drawn as the gray dashed line
        /// 4. A full-rate reference can be trigger-aligned. A large sparse
        /// envelope is display-only, drawn at source indices from t=0; it
        /// cannot be honestly trigger-aligned as uniform samples. Rolling
        /// mode hides it (an absolute-time axis cannot align captures).
        /// Header and payload reads both run off the UI thread. Cancellation
        /// is cooperative between I/O operations, not an OS read abort.
        /// </summary>
        private void OnReferenceFile(object sender, RoutedEventArgs e)
        {
            if (_refReadPending)
            {
                RetireReferenceRead();
                RefButton.Content = "Ref…";
                RefButton.IsEnabled = true;
                ConfigHint.Text = "Reference read cancelled.";
                return;
            }
            if (_refSamples != null)
            {
                _refSamples = null;
                _refIndices = null;
                _refSparseProtected = false;
                _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                _refSeams = null;
                _refTriggerNote = null;
                _refDisplayNote = null;
                UpdateTraceNotices();
                _refFs = 0;
                _refName = null;
                RetireReferenceRead();
                RefButton.Content = "Ref…";
                ScopeChart.ClearLine(4);
                ConfigHint.Text = "Reference removed.";
                return;
            }

            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            string refPath = dialog.FileName;
            int maxPoints = _profile.ScopeMaxPointsPerRender;
            int maxBuckets = ScopeChart.CaptureSparseBucketBudget(maxPoints);
            int generation = ++_refReadGeneration;
            var cts = new System.Threading.CancellationTokenSource();
            var token = cts.Token;
            _refReadPending = true;
            lock (_refReadCtsGate) { _refReadCts = cts; }
            RefButton.Content = "Cancel ref";
            RefButton.IsEnabled = true;
            ConfigHint.Text = "Reference: reading " + System.IO.Path.GetFileName(refPath)
                + " (verifying payload checksum)…";

            System.Threading.Tasks.Task.Run(delegate
            {
                CaptureData loaded = null;
                int[] refSeams = null;
                double[] values = null;
                long[] indices = null;
                int envStride = 1, hiddenBuckets = 0, edgeBreakBuckets = 0;
                CaptureFile.CaptureHeaderInfo envelopeHeader = null;
                bool sparse = false;
                bool cancelled = false;
                string error = null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(refPath);
                    token.ThrowIfCancellationRequested();
                    if (header.SampleCount > BigFileLazySamples)
                    {
                        sparse = true;
                        values = CaptureFile.LoadGapAwareDecimatedChecked(refPath, maxBuckets, header, token,
                            out envStride, out indices, out envelopeHeader, out hiddenBuckets, out edgeBreakBuckets);
                    }
                    else
                    {
                        loaded = CaptureFile.LoadBoundedChecked(refPath, BigFileLazySamples, header, token);
                        if (loaded.Samples == null) throw new InvalidDataException("Reference samples are missing.");
                        // The reference owns its own hole ledger, not the
                        // main capture's, for full-rate trigger alignment.
                        refSeams = CaptureGapBoundaries.ForWindow(loaded, loaded.Samples.LongLength, 0, loaded.Samples.Length);
                    }
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                catch (Exception ex)
                {
                    error = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                finally
                {
                    // A newer job may already own the slot. Never clear its
                    // source, and never dispose concurrently with Cancel.
                    lock (_refReadCtsGate)
                    {
                        if (object.ReferenceEquals(_refReadCts, cts)) _refReadCts = null;
                        cts.Dispose();
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _refReadGeneration)
                    {
                        return;   // a newer click owns the ref slot — drop without touching its button
                    }
                    _refReadPending = false;
                    RefButton.IsEnabled = true;
                    if (cancelled || error != null)
                    {
                        _refSamples = null;
                        _refIndices = null;
                        _refSparseProtected = false;
                        _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                        _refSeams = null;
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        UpdateTraceNotices();
                        _refFs = 0;
                        _refName = null;
                        RefButton.Content = "Ref…";
                        ConfigHint.Text = cancelled ? "Reference read cancelled." : "Could not load reference: " + error;
                        return;
                    }
                    if (sparse)
                    {
                        _refSamples = values;
                        _refIndices = indices;
                        _refSparseProtected = true;
                        _refSparseHiddenBuckets = hiddenBuckets;
                        _refSparseEdgeBreakBuckets = edgeBreakBuckets;
                        _refSeams = null;   // sparse preview cannot be fed to a trigger
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        _refFs = envelopeHeader.SampleRateHz;
                    }
                    else
                    {
                        _refSamples = loaded.Samples;
                        _refIndices = null;   // this reference is full-rate
                        _refSparseProtected = false;
                        _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                        _refSeams = refSeams;
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        _refFs = loaded.SampleRateHz;
                    }
                    UpdateTraceNotices();
                    _refName = System.IO.Path.GetFileName(refPath);
                    RefButton.Content = "Ref ×";
                    ConfigHint.Text = sparse
                        ? "Reference: " + _refName
                            + " (sparse largest |sample| per clean bucket; source indices; payload checksum verified when read; no trigger alignment)"
                        : "Reference: " + _refName
                            + (_triggerMode ? "" : " (drawn from t=0; switch to Triggered for trigger alignment)");
                    if (_running && !_triggerMode) ConfigHint.Text += " — hidden while Rolling runs";
                    if (_triggerMode || !_running)
                    {
                        DrawReference();
                        DrawMath();   // R104: math shares CH1's V/div
                    }
                }));
            });
        }

        // ==================================================================
        // R104 (E1.3 UI): the MATH CHANNEL — the R100 engine over raw volts,
        // drawn on line 5 at CH1's V/div. Formula errors clear the line and
        // land in the status hint (honest, never a silent blank).
        // ==================================================================
        private void OnMathApply(object sender, RoutedEventArgs e)
        {
            string formula = MathFormulaBox.Text == null ? "" : MathFormulaBox.Text.Trim();
            if (formula.Length == 0)
            {
                _mathFormula = null;
                MathTickStop();   // R255-a: the per-slice accumulation stops with the formula
                ScopeChart.ClearLine(5);
                _mathTraceNote = null;
                UpdateTraceNotices();
                ConfigHint.Text = "MATH: empty formula — math off.";
                return;
            }
            _mathFormula = formula;
            // R264 (his rolling verdict: «این مچسماتیک زمانی که همون لحظه
            // اعمالش می‌کنم نمیاد، ولی زمانی که استاپ وران می‌کنم خوب می‌شه»
            // — ROOT): the pending queues were born at index 0 whenever the
            // formula was applied MID-run, while the channels' streams were
            // already millions of samples deep — the trace anchored at the
            // RUN'S ORIGIN (the far end of the axis, a giant slope) instead
            // of the live edge. The queues now adopt the channels' CURRENT
            // absolute stream position, so the first evaluation anchors
            // exactly where the channels are. Only for a queue born idle —
            // a running formula's queues already carry the true clock (the
            // formula-change law keeps them alive on purpose).
            bool mathQueuesWereIdle = _mathTickBuf == null;
            MathTickEnsure();   // R255-a: the tick buffers exist before the first live tick
            // R271 (his «بخش مچسماتیک ایکسش عرض اسکوپ در نمیاد … پوزیشن
            // ایکس رو باید ببرم جلو که ببینمش» — one proven hole): the seed
            // used to require DisplayMode == 0, so a formula applied while
            // the rolling run was live but the view was X-Y (or any non-Y-T
            // mode) skipped it — the queues were born at index 0, the RUN'S
            // ORIGIN, and when the view came back to Y-T the trace anchored
            // screens off-screen at «اون آخر». The rolling pump and its
            // _chanPulledTotal counters advance in EVERY display mode (the
            // process path is mode-independent by the R269 law), so the
            // seed belongs to the RUN, not to the current view.
            if (mathQueuesWereIdle && _running && !_triggerMode)
            {
                // R269 (his rolling-math verdict: «باید position X رو بیارم
                // جلو جلو که معلوم بشه، وگرنه می‌ره اون آخر … هر محاسبه‌ای
                // که داره انجام می‌ده روی X درست در نمیاد» — ROOT): the
                // seed used to read the CHART's stream position, which
                // counts SINC-INTERPOLATED samples when the display
                // reconstruction is on (×2/×4/×8) and freezes under the
                // display modes that stop appending — the anchor was born
                // N× AHEAD of the true grid and the math trace landed in
                // the future, off-screen at «اون آخر», until Pos X dragged
                // it back by hand. The PUMP's own raw counter is the
                // honest grid: sinc-proof, display-mode-proof, exactly the
                // population MathTickAdd feeds from.
                for (int ch = 0; ch < _sources.Length && ch < _mathFedTotal.Length; ch++)
                {
                    _mathFedTotal[ch] = _chanPulledTotal[ch];   // born at the LIVE edge, in RAW samples
                }
            }
            _mathFailStreak = 0;   // R255-a: a fresh apply starts with a clean failure slate
            // R254-a (ENF's board round: switching the math preset CH1->CH2
            // mid-run left line 5 carrying the OLD formula's history while
            // the new appends continued at the live stream position — the
            // trace's tail broke where the two met. The formula change now
            // starts the line CLEAN. R255-b (BUG-016): the next rolling
            // tick re-anchors it at the CHANNELS' absolute sample index
            // (AppendStreamAnchored — never line 5's own counter, which is
            // how the trace used to drift into its own time phase); the
            // pending queues SURVIVE the formula change, so the anchor
            // carries over without a reset.
            if (_running && !_triggerMode && DisplayMode == 0)
            {
                ScopeChart.ClearLine(5);   // R282at A3: the envelope decimator is gone with the append paths — the clean line is the whole reset
            }
            DrawMath();   // static views redraw now; rolling picks it up next tick
            if (!_triggerMode && _running && DisplayMode == 0)
            {
                ConfigHint.Text = "MATH: " + formula + " — applied from the next rolling tick.";
            }
        }

        /// <summary>R185: the DSP filter presets — compose the formula into
        /// the math box (transparent and editable) and apply. The formula
        /// language itself carries the filters (MathEngine's expansion):
        /// lp/hp take fc Hz, movavg/envmax/envmin take N samples, bandpass
        /// takes 'lo, hi' Hz; the first argument is the channel.</summary>
        private void OnFilterPreset(object sender, RoutedEventArgs e)
        {
            int preset = Math.Max(0, FilterPresetCombo.SelectedIndex);
            string parameter = (FilterParamBox.Text ?? "").Trim();
            if (preset == 0)
            {
                ConfigHint.Text = "FILTER: pick a filter — the preset composes a formula you can edit.";
                return;
            }
            if (parameter.Length == 0)
            {
                ConfigHint.Text = "FILTER: the parameter box is empty.";
                return;
            }
            // R190 (the R187 debt ledger): the channel is the COMBO's pick,
            // not a hardcoded CH1 (the R185 "cheap form" closed).
            int channel = 1 + (FilterChannelCombo != null
                ? Math.Max(0, Math.Min(ChannelCatalog.AnalogInputCount - 1, FilterChannelCombo.SelectedIndex)) : 0);   // R253
            string source = "CH" + channel.ToString(CultureInfo.InvariantCulture);
            string formula;
            switch (preset)
            {
                case 1: formula = "movavg(" + source + ", " + parameter + ")"; break;
                case 2: formula = "lp(" + source + ", " + parameter + ")"; break;
                case 3: formula = "hp(" + source + ", " + parameter + ")"; break;
                case 4:
                    string band = parameter.Replace(';', ',');
                    formula = "bandpass(" + source + ", " + band + ")";
                    break;
                case 5: formula = "envmax(" + source + ", " + parameter + ")"; break;
                default: formula = "envmin(" + source + ", " + parameter + ")"; break;
            }
            MathFormulaBox.Text = formula;
            OnMathApply(null, new RoutedEventArgs());
        }

        private void OnMathOff(object sender, RoutedEventArgs e)
        {
            _mathFormula = null;
            MathTickStop();   // R255-a: the per-slice accumulation stops with the formula
            ScopeChart.ClearLine(5);
            _mathTraceNote = null;
            UpdateTraceNotices();
            ConfigHint.Text = "MATH: off.";
        }

        /// <summary>Draw the math channel (line 5) over the current static
        /// windows — raw volts in, CH1's V/div out, window origin from
        /// _lastWindowT0 (the stage-4.9 origin, same as the reference).</summary>
        private void DrawMath()
        {
            if (_mathFormula == null)
            {
                ScopeChart.ClearLine(5);
                _mathTraceNote = null;
                UpdateTraceNotices();
                return;
            }
            // R104c (catch #12): while ROLLING is live, the stream tick owns
            // the math channel — drawing a STATIC trace from (possibly
            // stale) windows onto a live stream polluted the nav region and
            // appended onto a static series. Static math is for static views.
            if (_running && !_triggerMode) return;
            var mathChannels = new Dictionary<string, double[]>();
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                if (_deepWindow[ch] != null && _deepWindow[ch].Length > 0)
                {
                    mathChannels["CH" + (ch + 1)] = _deepWindow[ch];
                }
            }
            if (mathChannels.Count == 0)
            {
                ScopeChart.ClearLine(5);
                _mathTraceNote = null;
                UpdateTraceNotices();
                return;
            }
            // File Math is not seam-aware: refuse the selected window rather
            // than bridging declared loss or inventing missing sample times.
            // Identity checks catch replacement, not in-place array edits.
            CaptureData fileOwner = !_running ? _loadedCapture : null;
            double[] fileWindow = _deepWindow[0], fileSource = _deepWindowFileSamples;
            long fileStart = _deepWindowFileStart;
            double fileRate = _deepWindowFileRate;
            bool fileLazy = IsLazyFileCapture;
            try
            {
                if (fileOwner != null)
                {
                    ValidateFileMathWindow(fileOwner, fileWindow, fileSource, fileStart, fileRate, fileLazy);
                    // A file window owns CH1 only. Do not let a stale second
                    // channel or a non-finite source be silently held by the
                    // legacy live-expression display behavior.
                    if (mathChannels.Count != 1 || CaptureTraceProjection.ContainsNonFinite(fileWindow))
                        throw new InvalidDataException("File Math needs one finite, current file channel.");
                }
                double[] mathRaw = MathEngine.Evaluate(_mathFormula, mathChannels, _activeSampleRate, fileOwner != null);
                if (fileOwner != null)
                {
                    if (CaptureTraceProjection.ContainsNonFinite(mathRaw))
                        throw new InvalidDataException("Math output contains non-finite samples.");
                    ValidateFileMathWindow(fileOwner, fileWindow, fileSource, fileStart, fileRate, fileLazy);
                }
                // R261: the math trace's OWN scale + position (was CH1's).
                double vdiv = MathVdivOf();
                double mpos = MathPositionOf();
                var mathView = new double[mathRaw.Length];
                for (int i = 0; i < mathRaw.Length; i++)
                {
                    mathView[i] = (mathRaw[i] - mpos) / vdiv;
                }
                if (fileOwner != null && CaptureTraceProjection.ContainsNonFinite(mathView))
                    throw new InvalidDataException("Math display conversion is non-finite.");
                ScopeChart.SetLineData(5, mathView, _activeSampleRate,
                    _lastWindowT0 + MathXPosSeconds(),   // R268: the math pair's X half
                    _profile.ScopeMaxPointsPerRender);
                _mathTraceNote = fileOwner == null ? null
                    : "File Math: only declared gaps were checked; physical continuity is unverified.";
                UpdateTraceNotices();
            }
            catch (Exception mathEx)
            {
                ScopeChart.ClearLine(5);
                _mathTraceNote = "MATH unavailable: " + mathEx.Message;
                UpdateTraceNotices();
                ConfigHint.Text = "MATH: " + mathEx.Message;
            }
        }

        // The full declared ledger is validated before and after evaluating
        // Math. This is not an atomic lock against external in-place mutation.
        private void ValidateFileMathWindow(CaptureData owner, double[] window, double[] source,
            long start, double rate, bool lazy)
        {
            if (_running || !object.ReferenceEquals(owner, _loadedCapture)
                || !object.ReferenceEquals(window, _deepWindow[0]) || window == null
                || !_deepWindowFullRate || start < 0 || _deepWindowFileStart != start
                || !object.ReferenceEquals(source, _deepWindowFileSamples)
                || IsLazyFileCapture != lazy || owner.SampleRateHz != rate
                || _deepWindowFileRate != rate || _activeSampleRate != rate
                || (!lazy && !object.ReferenceEquals(source, owner.Samples)))
                throw new InvalidDataException("The file window changed; choose it again before Math.");
            long count = lazy ? _loadedBigCount : (source == null ? 0 : source.LongLength);
            int[] seams = CaptureGapBoundaries.ForWindow(owner, count, start, window.Length);
            if (seams.Length != 0)
                throw new InvalidDataException("The file window crosses a declared gap; choose a continuous window.");
        }

        // ==================================================================
        // R104 (E1.4 UI): the gated STATISTICS panel — the R101 engine over
        // the raw windows, gated by the A/B time cursors. Rows: CH · n ·
        // mean · min · max · sigma · RMS (language-neutral symbols).
        // ==================================================================
        private void BuildStatsPanel()
        {
            var header = new Grid();
            string[] heads = { "CH", "n", "mean", "min", "max", "sigma", "RMS" };
            int[] widths = { 30, 44, 52, 52, 52, 52, 52 };
            for (int c = 0; c < widths.Length; c++)
            {
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[c]) });
                var cell = new TextBlock
                {
                    Text = heads[c],
                    FontSize = 10,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Foreground = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush
                };
                Grid.SetColumn(cell, c);
                header.Children.Add(cell);
            }
            StatsRows.Children.Add(header);
            for (int ch = 0; ch < _statsCells.Length; ch++)   // R253: the two-channel law
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
                for (int c = 0; c < widths.Length; c++)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[c]) });
                }
                _statsCells[ch] = new TextBlock[7];
                for (int c = 0; c < widths.Length; c++)
                {
                    var cell = new TextBlock
                    {
                        Text = c == 0 ? "CH" + (ch + 1) : "—",
                        FontSize = 10,
                        FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                        Foreground = TryFindResource("Brush.Text") as System.Windows.Media.Brush
                    };
                    Grid.SetColumn(cell, c);
                    row.Children.Add(cell);
                    _statsCells[ch][c] = cell;
                }
                StatsRows.Children.Add(row);
            }
        }

        // ==================================================================
        // R192 (batch 2, gaps A4+A5): THE DMM + LOGGER. The meter rides the
        // same A/B gate as the statistics panel; the engine (Core/
        // Signals/DmmAnalysis) computes the true AC RMS — never the
        // sine-assumption Vpp/(2√2) — plus the mid-crossing frequency
        // and the event counter. The logger (Core/Signals/DiskLogger)
        // writes one UTC 'Z' row per second, flushed per row, rotating at
        // the cap: the 24/7 data logger the scan found in TiePie/Pico.
        // ==================================================================
        private void UpdateDmmPanel()
        {
            if (DmmReadoutText == null || DmmGateText == null) return;
            DmmReading reading = DmmGateReading();
            if (reading == null)
            {
                DmmGateText.Text = DisplayMode != 0 ? "gate — (Y-T only)" : "gate —";
                DmmReadoutText.Text = "—";
                return;
            }
            // R282g: the label keeps the RAW cursor span (the user always
            // sees where the cursors ARE) and names the fallback when the
            // reading is riding the whole-window gate law instead — judged
            // against the SELECTED channel's own meter window (the rolling
            // ring's tail or the static capture), never a stale _lastWindow.
            int meterCh = Math.Max(0, DmmChannelCombo == null
                ? 0 : DmmChannelCombo.SelectedIndex);
            if (meterCh > 3) meterCh = 0;
            double meterT0, meterSpan, gateA, gateB;
            double[] meterWin = MeterWindowCached(meterCh, out meterT0, out meterSpan);   // R282at-B3: the memo (one copy per refresh)
            bool cursorGate = meterWin != null
                && TryGetGateSeconds(meterT0, meterSpan, out gateA, out gateB);
            DmmGateText.Text = "gate "
                + Math.Min(_cursorTimeA, _cursorTimeB).ToString("0.######", CultureInfo.InvariantCulture)
                + " .. " + Math.Max(_cursorTimeA, _cursorTimeB).ToString("0.######", CultureInfo.InvariantCulture)
                + " s" + (cursorGate ? "" : "  (reading: full window)");
            string freqText = double.IsNaN(reading.FrequencyHz)
                ? "—"
                : reading.FrequencyHz.ToString("0.###", CultureInfo.InvariantCulture);
            DmmReadoutText.Text =
                "Vdc  " + reading.Vdc.ToString("0.0000", CultureInfo.InvariantCulture) + " V"
                + "   Vac  " + reading.Vac.ToString("0.0000", CultureInfo.InvariantCulture) + " V"
                + "\n" +
                "Vrms " + reading.Vrms.ToString("0.0000", CultureInfo.InvariantCulture) + " V"
                + "   Vpp  " + reading.Vpp.ToString("0.0000", CultureInfo.InvariantCulture) + " V"
                + "\n" +
                "f    " + freqText + " Hz"
                + "   edges " + reading.CounterEdges.ToString(CultureInfo.InvariantCulture)
                + " (" + reading.CounterHz.ToString("0.###", CultureInfo.InvariantCulture) + "/s)";
        }

        /// <summary>R282g (the gate law): the measurement panels' gate —
        /// the A/B cursor span when it is REAL (at least one sample wide
        /// and actually over the displayed window), otherwise the WHOLE
        /// displayed window. The cursor gate was the only gate before,
        /// which meant the DMM/statistics read ONE sample (frequency 0,
        /// dashes) until the user happened to enable and drag cursors —
        /// and in triggered mode the rolling cursor ride never runs, so
        /// the stale absolute cursor times missed the window's small
        /// domain forever. Returns true when the cursor gate won.</summary>
        private bool TryGetGateSeconds(out double a, out double b)
        {
            return TryGetGateSeconds(_lastWindowT0, _lastWindowSpanSeconds,
                out a, out b);
        }

        private bool TryGetGateSeconds(double t0, double spanSeconds,
            out double a, out double b)
        {
            a = Math.Min(_cursorTimeA, _cursorTimeB);
            b = Math.Max(_cursorTimeA, _cursorTimeB);
            if (_activeSampleRate > 0 && spanSeconds > 0)
            {
                double t1 = t0 + spanSeconds;
                bool realGate = (b - a) >= 1.0 / _activeSampleRate
                    && b > t0 && a < t1;
                if (realGate) return true;
                a = t0;   // the bench law: no gate set -> read the capture
                b = t1;
                return false;
            }
            // no window yet: keep the cursor span as-is (the caller's own
            // guards decide what is honest to show)
            return a != b;
        }

        /// <summary>R282g (the rolling meter window): the measurement
        /// panels' window for one channel. The static paths (triggered
        /// capture, frozen record, file view) own _deepWindow; a LIVE
        /// ROLLING run never touches it — the DMM/statistics panels read
        /// "—" for the whole run while the data streamed past in the deep
        /// ring. The ring's newest VISIBLE window (the follow width, the
        /// same span the user sees) is the meter's window now — the
        /// tail's t0 sits back from the unit live edge by exactly its
        /// span.</summary>
        /// <summary>R282at-B3: the refresh stamp's bump — every entry that
        /// owns a readout refresh calls this BEFORE the panels read their
        /// windows (the throttled tick, a user cursor move, a DMM channel
        /// change, a logged row). One stamp, one copy per channel.</summary>
        private void BumpMeterWindow()
        {
            _meterWinStamp++;
        }

        /// <summary>R282at-B3 (the meter-window memo): the SAME ring-tail
        /// window for every consumer inside one refresh — the DMM, the
        /// stats probe and the stats rows rode 3-4 separate
        /// copy-out-of-the-ring passes before (12-16 MB per 66 ms at the
        /// 5 s window: the census's gen2=2/s and rmax up to 161 ms, the
        /// render gaps that parked the axis behind the live edge). The
        /// cache holds ONE array per channel per stamp; a consumer outside
        /// a stamped refresh simply bumps first (the one-shot paths).</summary>
        private double[] MeterWindowCached(int ch, out double t0, out double spanSeconds)
        {
            int n = _deepWindow != null ? _deepWindow.Length : 0;
            if (n > 0
                && (_meterWinCache == null || _meterWinCache.Length != n))
            {
                _meterWinCache = new double[n][];
                _meterWinCacheStamp = new long[n];
                _meterWinCacheT0 = new double[n];
                _meterWinCacheSpan = new double[n];
                for (int c = 0; c < n; c++) _meterWinCacheStamp[c] = -1;
            }
            if (ch < 0 || ch >= n || _meterWinCache == null)
            {
                return MeterWindow(ch, out t0, out spanSeconds);   // out of range: the pure path
            }
            if (_meterWinCacheStamp[ch] != _meterWinStamp)
            {
                double t, s;
                double[] w = MeterWindow(ch, out t, out s);   // the ONE copy this refresh
                _meterWinCache[ch] = w;
                _meterWinCacheT0[ch] = t;
                _meterWinCacheSpan[ch] = s;
                _meterWinCacheStamp[ch] = _meterWinStamp;
            }
            t0 = _meterWinCacheT0[ch];
            spanSeconds = _meterWinCacheSpan[ch];
            return _meterWinCache[ch];
        }

        private double[] MeterWindow(int ch, out double t0, out double spanSeconds)
        {
            t0 = 0.0;
            spanSeconds = 0.0;
            if (DisplayMode != 0) return null;
            if (_activeSampleRate <= 0) return null;
            double[] window = _deepWindow[ch];
            if (window != null && window.Length > 0)
            {
                t0 = _lastWindowT0;
                spanSeconds = _lastWindowSpanSeconds > 0
                    ? _lastWindowSpanSeconds
                    : window.Length / _activeSampleRate;
                return window;
            }
            if (_running && !_triggerMode && _deepBuffer != null)
            {
                Enf.OcsFFT.Core.Signals.ScopeAcquisition.DeepRing ring =
                    _deepBuffer[ch];
                if (ring != null && ring.Count >= 2)
                {
                    double width = !double.IsNaN(_liveViewWidthSeconds)
                        && _liveViewWidthSeconds > 0
                        ? _liveViewWidthSeconds : _rollingWindowSeconds;
                    if (width <= 0) width = _rollingWindowSeconds;
                    int take = (int)Math.Min(ring.Count,
                        Math.Max(2.0, width * _activeSampleRate));
                    var tail = new double[take];
                    ring.CopyTail(tail);
                    spanSeconds = take / _activeSampleRate;
                    double latestX;
                    t0 = TryGetLiveEdgeX(out latestX)
                        ? latestX - spanSeconds + 1.0 / _activeSampleRate
                        : 0.0;
                    return tail;
                }
            }
            return null;
        }

        /// <summary>The meter reading over the selected channel's gate,
        /// or null when there is nothing honest to show (no window, no
        /// Y-T view, or a gate that misses every sample).</summary>
        private DmmReading DmmGateReading()
        {
            if (DisplayMode != 0) return null;
            int ch = Math.Max(0, DmmChannelCombo == null ? 0 : DmmChannelCombo.SelectedIndex);
            if (ch > 3) ch = 0;
            if (_activeSampleRate <= 0) return null;
            // R282g: the meter rides the gate law — a degenerate/missing
            // cursor gate reads the WHOLE window (see TryGetGateSeconds) —
            // and its window is the METER window: the static capture when
            // there is one, else the rolling ring's newest visible window
            // (a live rolling run left the meter at "—" before).
            double winT0, winSpan;
            double[] window = MeterWindowCached(ch, out winT0, out winSpan);   // R282at-B8 (agent 2): the B3 memo's own law — this call was the third 8 MB ring copy per refresh
            if (window == null || window.Length == 0) return null;
            double a, b;
            TryGetGateSeconds(winT0, winSpan, out a, out b);
            try
            {
                int i0, i1;
                MeasurementMath.GateWindow(_activeSampleRate, window.Length,
                    a - winT0, b - winT0, out i0, out i1);
                int count = i1 - i0 + 1;
                if (count < 1) return null;
                if (i0 == 0 && count == window.Length)
                {
                    // R282at-B3: the no-gate law's whole-window read — the
                    // copy was the whole window again (4 MB at the 5 s
                    // window, on top of the meter window's own copy).
                    // Analyze is a pure single pass; the window rides as-is.
                    return DmmAnalysis.Analyze(window, _activeSampleRate);
                }
                var gated = new double[count];
                Array.Copy(window, i0, gated, 0, count);
                return DmmAnalysis.Analyze(gated, _activeSampleRate);
            }
            catch (ArgumentException)
            {
                return null;   // the gate misses every sample — honest empties
            }
        }

        private void OnDmmChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DmmReadoutText == null) return;   // during InitializeComponent (R59b)
            BumpMeterWindow();   // R282at-B3: a one-shot refresh of its own — fresh window, not the tick's
            UpdateDmmPanel();
        }

        private void OnDmmLogBrowse(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "The DMM log file",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                AddExtension = true,
                DefaultExt = ".csv"
            };
            if (dialog.ShowDialog(this) == true)
            {
                DmmLogPathBox.Text = dialog.FileName;
            }
        }

        private void OnDmmLogToggle(object sender, RoutedEventArgs e)
        {
            if (_dmmLogger.IsStarted)
            {
                StopDmmLogger();
                return;
            }
            double capMb;
            if (!double.TryParse(DmmLogCapBox.Text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out capMb))
            {
                capMb = -1;   // the engine's own refusal names the problem
            }
            try
            {
                _dmmLogger.Start(DmmLogPathBox.Text.Trim(), new[]
                    { "vdc", "vac", "vrms", "vpp", "freq", "edges" }, capMb);
            }
            catch (ArgumentException ex)
            {
                DmmLogStatusText.Text = ex.Message;
                return;
            }
            catch (System.IO.IOException ex)
            {
                DmmLogStatusText.Text = "log start failed: " + ex.Message;
                return;
            }
            DmmLogButton.Content = "Stop";
            DmmLogPathBox.IsEnabled = false;
            DmmLogCapBox.IsEnabled = false;
            DmmLogStatusText.Text = "logging — 1 row/s, flushed per row";
            _dmmTimer.Start();
            OnDmmLogTick(null, EventArgs.Empty);   // the first row lands NOW
        }

        private void StopDmmLogger()
        {
            if (_dmmTimer != null) _dmmTimer.Stop();
            if (!_dmmLogger.IsStarted) return;
            try
            {
                _dmmLogger.Stop();
            }
            catch (System.IO.IOException ex)
            {
                DmmLogStatusText.Text = "log stop failed: " + ex.Message;
                return;   // the logger may still be started - keep "Stop"
            }
            // the toggle's other half: a stopped logger must LOOK stopped,
            // or the next click on the still-"Stop" button RESTARTS it
            // (and truncates the log) - the joint round's first catch
            DmmLogButton.Content = "Start";
            DmmLogPathBox.IsEnabled = true;
            DmmLogCapBox.IsEnabled = true;
            DmmLogStatusText.Text = "stopped — " + _dmmLogger.RowsWritten.ToString(
                "N0", CultureInfo.InvariantCulture) + " rows in "
                + _dmmLogger.FilesWritten.ToString(CultureInfo.InvariantCulture)
                + (FilesWord(_dmmLogger.FilesWritten)) + " ("
                + _dmmLogger.CurrentPath + ")";
        }

        private static string FilesWord(int files)
        {
            return files == 1 ? " file" : " files";
        }

        private void OnDmmLogTick(object sender, EventArgs e)
        {
            if (!_dmmLogger.IsStarted) return;
            DmmReading reading = DmmGateReading();
            if (reading == null)
            {
                DmmLogStatusText.Text = "logging — no window in the gate, row skipped";
                return;
            }
            try
            {
                _dmmLogger.Log(new[]
                {
                    reading.Vdc.ToString("0.000000", CultureInfo.InvariantCulture),
                    reading.Vac.ToString("0.000000", CultureInfo.InvariantCulture),
                    reading.Vrms.ToString("0.000000", CultureInfo.InvariantCulture),
                    reading.Vpp.ToString("0.000000", CultureInfo.InvariantCulture),
                    double.IsNaN(reading.FrequencyHz)
                        ? "nan"
                        : reading.FrequencyHz.ToString("0.000000", CultureInfo.InvariantCulture),
                    reading.CounterEdges.ToString(CultureInfo.InvariantCulture)
                });
            }
            catch (ArgumentException ex)
            {
                DmmLogStatusText.Text = ex.Message;
                return;
            }
            catch (System.IO.IOException ex)
            {
                DmmLogStatusText.Text = "log write failed: " + ex.Message + " — stopped";
                StopDmmLogger();
                return;
            }
            BumpMeterWindow();   // R282at-B3: the logged row owns its moment — fresh window, not the tick's
            UpdateDmmPanel();   // the meter stays honest with the logged row
            DmmLogStatusText.Text = "logging — " + _dmmLogger.RowsWritten.ToString(
                "N0", CultureInfo.InvariantCulture) + " rows, "
                + (_dmmLogger.BytesWritten / 1024).ToString("N0", CultureInfo.InvariantCulture)
                + " KiB in " + _dmmLogger.CurrentPath;
        }

        /// <summary>Refresh the statistics rows for the A/B gate over the raw
        /// windows. Dashes when there is no window, no gate, or the gate
        /// misses every sample — honest empties.</summary>
        private void UpdateStatsPanel()
        {
            if (_statsCells[0] == null) return;   // panel not built yet
            if (DisplayMode != 0)
            {
                for (int ch = 0; ch < _statsCells.Length; ch++) BlankStatsRow(ch);   // R253
                StatsGateText.Text = "gate — (Y-T only)";
                return;
            }
            // R282g (his evaluation round — «متغیرهای ریاضی (MEAN/MIN/MAX/
            // SIGMA/RMS) فیلدهاشون مقدار نمی‌گیرن» + «DMM Logger در trg
            // کار نکرد» + CH2's frequency reading 0 in trg): the panels
            // were HOSTAGE to the A/B cursor gate, and that gate is
            // degenerate until the user enables and places cursors —
            // [0,0] over a triggered window gates ONE sample (frequency
            // 0 Hz, dashes), and stale rolling cursor times (hundreds of
            // seconds) miss the little triggered domain entirely. A bench
            // scope's meter reads the CAPTURE when no gate is set: no
            // valid cursor gate -> the WHOLE window, named as such.
            // the panel gate rides the FIRST channel's meter window (the
            // static capture or the rolling ring's tail — the same window
            // the rows read), never a stale _lastWindow from an older mode.
            double a = 0.0, b = 0.0;
            bool cursorGate = false, anyMeterWindow = false;
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                double probeT0, probeSpan;
                double[] probe = MeterWindowCached(ch, out probeT0, out probeSpan);   // R282at-B3: the memo (one copy per refresh)
                if (probe == null || probe.Length == 0) continue;
                cursorGate = TryGetGateSeconds(probeT0, probeSpan, out a, out b);
                anyMeterWindow = true;
                break;
            }
            if (!anyMeterWindow)
            {
                TryGetGateSeconds(out a, out b);   // no window: the cursor span as-is
            }
            StatsGateText.Text = (cursorGate ? "gate " : "gate window (full capture) ")
                + a.ToString("0.######", CultureInfo.InvariantCulture)
                + " .. " + b.ToString("0.######", CultureInfo.InvariantCulture) + " s";
            for (int ch = 0; ch < _deepWindow.Length; ch++)   // R253: the two-channel law
            {
                // R282g: the row's window is the METER window — the static
                // capture when there is one, else the rolling ring's newest
                // visible window (the live run's rows filled with "—"
                // before; the data was in the ring the whole time).
                double rowT0, rowSpan;
                double[] window = MeterWindowCached(ch, out rowT0, out rowSpan);   // R282at-B3: the memo (one copy per refresh)
                if (window == null || window.Length == 0)
                {
                    BlankStatsRow(ch);
                    continue;
                }
                try
                {
                    int i0, i1;
                    MeasurementMath.GateWindow(_activeSampleRate, window.Length,
                        a - rowT0, b - rowT0, out i0, out i1);
                    MeasurementStats s = MeasurementMath.Statistics(window, i0, i1);
                    TextBlock[] cells = _statsCells[ch];
                    cells[1].Text = s.Count.ToString(CultureInfo.InvariantCulture);
                    cells[2].Text = s.Mean.ToString("0.###", CultureInfo.InvariantCulture);
                    cells[3].Text = s.Min.ToString("0.###", CultureInfo.InvariantCulture);
                    cells[4].Text = s.Max.ToString("0.###", CultureInfo.InvariantCulture);
                    cells[5].Text = s.StdDev.ToString("0.###", CultureInfo.InvariantCulture);
                    cells[6].Text = s.Rms.ToString("0.###", CultureInfo.InvariantCulture);
                }
                catch (ArgumentException)
                {
                    BlankStatsRow(ch);   // the gate misses every sample of this channel
                }
            }
        }

        private void BlankStatsRow(int ch)
        {
            for (int c = 1; c < _statsCells[ch].Length; c++)
            {
                _statsCells[ch][c].Text = "—";
            }
        }

        /// <summary>Draw the reference on line 4 for the current static view.</summary>
        // ------------------------------------------------------------------
        // R123b (E3.1 UI): the WAVEFORM MASK — pass/fail overlay on the MAIN
        // chart (R72). The R119 engine (Core/Signals/WaveformMask) evaluates
        // every triggered window in display units; segment times are
        // seconds from the TRIGGER point. Fixes over the first round
        // (catch #27 — ENF's freeze + RAM climb): (1) the envelope rides
        // the DEDICATED chart line 6 (lines 2/3 retired with CH3/CH4 — R253);
        // (2) the static overlay redraws ONLY when the segment text
        // changes (signature-guarded) — per-window work is evaluate +
        // verdict text; (3) band/fail annotations refresh at most 4x/s.
        // Search and mask failures have distinct marker owners; updating one
        // does not remove the other's points, regions, guides or cursors.
        // ------------------------------------------------------------------
        private void OnMaskSegmentsChanged(object sender, TextChangedEventArgs e)
        {
            ParseMaskSegments();
            UpdateMaskParseStatus();
            DrawMaskOverlay();   // signature-guarded: only when segments changed
        }

        private void OnMaskChanged(object sender, RoutedEventArgs e)
        {
            if (MaskStatusText == null) return;   // during InitializeComponent
            ParseMaskSegments();
            UpdateMaskParseStatus();
            if (MaskCheck.IsChecked == true)
            {
                if (_running && !_triggerMode)
                {
                    // R256: the honest rolling state — the mask judges
                    // TRIGGER-REFERENCED windows (segment times count from
                    // the trigger point, t=0 = the trigger); rolling's axis
                    // is ABSOLUTE run time, so the bands would land off the
                    // window and the verdict would never run. Say so and
                    // draw nothing, instead of a silent no-op.
                    ClearMaskOverlay("the mask tests triggered windows (segment times count from the trigger point) \u2014 rolling's axis is absolute run time; stop, or run trigger mode");
                    return;
                }
                if (DisplayMode == 0)
                {
                    DrawMaskOverlay();
                    if (_maskValid && !HasMaskWindow())
                    {
                        MaskStatusText.Text = _maskSegments.Count
                            + " segment(s) drawn — waiting for a triggered window.";
                        MaskStatusText.Foreground = Brushes.Gray;
                    }
                }
                else
                {
                    ClearMaskOverlay("mask needs the YT (time) display");
                }
            }
            else
            {
                ClearMaskOverlay("mask off");
            }
        }

        /// <summary>Is there a triggered window on the selected channel?</summary>
        private bool HasMaskWindow()
        {
            int ch = MaskChannelCombo != null ? MaskChannelCombo.SelectedIndex : 0;
            return ch >= 0 && ch < _deepWindow.Length
                && _deepWindow[ch] != null && _deepWindow[ch].Length > 0;
        }

        // ==================================================================
        // R194 (the scan's A10): THE PARAMETRIC MASK LIBRARY — automatic
        // mask creation from a reference SHAPE: sine / triangle / square
        // (the square's edges become GAPS — counted, never judged), a
        // tolerance fraction of the amplitude, segments per period.
        // Build fills the segment editor with plain auditable text; the
        // R119 engine and the R186 actions stay exactly as they were.
        // ==================================================================
        private void OnMaskLibBuild(object sender, RoutedEventArgs e)
        {
            if (MaskSegmentsBox == null || MaskStatusText == null) return;
            double freq, amp, tolPct, edgePct;
            if (!MaskLibField(MaskLibFreqBox, "freq", out freq)
                || !MaskLibField(MaskLibAmpBox, "amp", out amp)
                || !MaskLibField(MaskLibTolBox, "tol", out tolPct))
            {
                return;
            }
            edgePct = 10.0;
            int shape = MaskLibCombo != null ? MaskLibCombo.SelectedIndex : 0;
            int cycles = WholeField(MaskLibCyclesBox, "cycles");
            if (cycles <= 0) return;
            int segments = 16;
            if (shape == 2)
            {
                if (!MaskLibField(MaskLibEdgeBox, "edge", out edgePct))
                {
                    return;
                }
            }
            else
            {
                segments = WholeField(MaskLibSegBox, "segments");
                if (segments <= 0) return;
            }
            double tol = tolPct / 100.0;
            double edge = edgePct / 100.0;
            List<MaskSegment> segs;
            try
            {
                if (shape == 2)
                {
                    segs = MaskLibrary.SquareMask(_activeSampleRate, freq,
                        cycles, amp, 0.0, tol, edge);
                }
                else if (shape == 1)
                {
                    segs = MaskLibrary.TriangleMask(_activeSampleRate, freq,
                        cycles, amp, 0.0, tol, segments);
                }
                else
                {
                    segs = MaskLibrary.SineMask(_activeSampleRate, freq,
                        cycles, amp, 0.0, tol, segments);
                }
            }
            catch (ArgumentException ex)
            {
                MaskStatusText.Text = "INVALID — " + ex.Message;
                MaskStatusText.Foreground = Brushes.IndianRed;
                return;
            }
            var sb = new StringBuilder();
            for (int i = 0; i < segs.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(FormatMaskTime(segs[i].StartSeconds)).Append(", ")
                    .Append(FormatMaskTime(segs[i].EndSeconds)).Append(", ")
                    .Append(segs[i].MinValue.ToString("R", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(segs[i].MaxValue.ToString("R", CultureInfo.InvariantCulture));
            }
            // The TextChanged path re-parses, re-validates and redraws —
            // the library rides the audited editor, never a second path.
            MaskSegmentsBox.Text = sb.ToString();
            if (MaskCheck != null && MaskCheck.IsChecked != true)
            {
                MaskCheck.IsChecked = true;   // fires OnMaskChanged: parse + draw
            }
            if (shape == 2)
            {
                // after OnMaskChanged's own status write — the note rides it
                MaskStatusText.Text += " · the edge gaps are never judged (samples there are counted, not failed).";
            }
        }

        private bool MaskLibField(TextBox box, string name, out double value)
        {
            value = 0;
            string s = box != null && box.Text != null ? box.Text.Trim() : "";
            if (!double.TryParse(s, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value))
            {
                MaskStatusText.Text = "INVALID — " + name + " must be a number, got '" + s + "'.";
                MaskStatusText.Foreground = Brushes.IndianRed;
                return false;
            }
            return true;
        }

        private int WholeField(TextBox box, string name)
        {
            double value;
            if (!MaskLibField(box, name, out value))
            {
                return -1;   // the parse message is already on the status line
            }
            if (value != Math.Floor(value) || value <= 0)
            {
                MaskStatusText.Text = "INVALID — " + name + " must be a positive whole number, got '"
                    + (box != null && box.Text != null ? box.Text.Trim() : "") + "'.";
                MaskStatusText.Foreground = Brushes.IndianRed;
                return -1;
            }
            return (int)value;
        }

        /// <summary>Format a segment time in the editor's own suffix
        /// units (n/u/m), round-trip exact — the audited text re-parses
        /// to the very segment that was built.</summary>
        private static string FormatMaskTime(double seconds)
        {
            if (seconds == 0)
            {
                return "0";
            }
            double a = Math.Abs(seconds);
            if (a >= 1.0)
            {
                return seconds.ToString("R", CultureInfo.InvariantCulture);
            }
            if (a >= 1e-3)
            {
                return (seconds * 1e3).ToString("R", CultureInfo.InvariantCulture) + "m";
            }
            if (a >= 1e-6)
            {
                return (seconds * 1e6).ToString("R", CultureInfo.InvariantCulture) + "u";
            }
            return (seconds * 1e9).ToString("R", CultureInfo.InvariantCulture) + "n";
        }

        // R194 (the scan's A10): the RUN STATISTICS line — the binomial
        // sigma quality over the run's verdicts. Zero fails reads the
        // RULE OF THREE (3/N), never a lying 0.
        private void UpdateMaskRunStats()
        {
            if (MaskRunStatsText == null) return;   // during InitializeComponent
            if (_maskPolicy.TotalVerdicts == 0)
            {
                MaskRunStatsText.Text = "no verdicts yet";
                return;
            }
            MaskRunStats stats = MaskRunStats.FromVerdicts(
                _maskPolicy.TotalVerdicts, _maskPolicy.FailVerdicts);
            MaskRunStatsText.Text = "run: " + stats.TotalWindows.ToString(CultureInfo.InvariantCulture)
                + " windows · " + stats.FailWindows.ToString(CultureInfo.InvariantCulture)
                + " fail · rate " + stats.FailRate.ToString("P3", CultureInfo.InvariantCulture)
                + " · sigma " + stats.BinomialSigma.ToString("P3", CultureInfo.InvariantCulture)
                + " · 3-sigma upper " + stats.Upper3Sigma.ToString("P3", CultureInfo.InvariantCulture)
                + (stats.FailWindows == 0
                    ? " (the rule of three — zero seen, no more than this)"
                    : "");
        }

        /// <summary>Parse the segment editor (plain-language refusals).</summary>
        private void ParseMaskSegments()
        {
            _maskSegments.Clear();
            _maskValid = true;
            if (MaskSegmentsBox == null)
            {
                _maskValid = false;
                return;
            }
            int lineNumber = 0;
            foreach (string rawLine in MaskSegmentsBox.Text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNumber++;
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = line.Split(',');
                double start, end, min, max;
                if (fields.Length != 4
                    || !TryParseEngineering(fields[0], out start)
                    || !TryParseEngineering(fields[1], out end)
                    || !TryParseEngineering(fields[2], out min)
                    || !TryParseEngineering(fields[3], out max))
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber
                        + ": expected 'start, end, min, max' — four comma-separated numbers (u/m/k suffixes ok).";
                    return;
                }
                if (!(start < end) || !(min <= max))
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber + ": start must be < end and min <= max.";
                    return;
                }
                _maskSegments.Add(new MaskSegment
                {
                    StartSeconds = start, EndSeconds = end, MinValue = min, MaxValue = max
                });
            }
            if (_maskSegments.Count == 0)
            {
                _maskValid = false;
                _maskParseError = "define at least one segment.";
            }
        }

        /// <summary>A number with an optional n/u/m/k engineering suffix.</summary>
        private static bool TryParseEngineering(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            double scale = 1.0;
            char last = t[t.Length - 1];
            if (last == 'n') { scale = 1e-9; t = t.Substring(0, t.Length - 1); }
            else if (last == 'u') { scale = 1e-6; t = t.Substring(0, t.Length - 1); }
            else if (last == 'm') { scale = 1e-3; t = t.Substring(0, t.Length - 1); }
            else if (last == 'k') { scale = 1e3; t = t.Substring(0, t.Length - 1); }
            if (t.Length == 0) return false;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            value *= scale;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private void UpdateMaskParseStatus()
        {
            if (MaskStatusText == null) return;
            if (!_maskValid)
            {
                MaskStatusText.Text = "INVALID — " + _maskParseError;
                MaskStatusText.Foreground = Brushes.IndianRed;
                return;
            }
            MaskStatusText.Text = _maskSegments.Count + " segment(s) valid — waiting for the next triggered window.";
            MaskStatusText.Foreground = Brushes.Gray;
        }

        /// <summary>The per-window hook: evaluate + verdict text (cheap) +
        /// a THROTTLED marker refresh — never a full overlay rebuild.</summary>
        private void DrawMask()
        {
            if (MaskCheck == null || MaskCheck.IsChecked != true) return;   // off — already cleared
            if (DisplayMode != 0)
            {
                ClearMaskOverlay("mask needs the YT (time) display");
                return;
            }
            if (_running && !_triggerMode)
            {
                ClearMaskOverlay("the mask tests triggered windows \u2014 rolling has no fixed, trigger-referenced window");
                return;
            }
            if (!_maskValid)
            {
                MaskStatusText.Text = "INVALID — " + _maskParseError;
                MaskStatusText.Foreground = Brushes.IndianRed;
                return;
            }
            DrawMaskOverlay();   // signature-guarded no-op when unchanged
            int ch = MaskChannelCombo != null ? MaskChannelCombo.SelectedIndex : 0;
            double[] window = (ch >= 0 && ch < _deepWindow.Length) ? _deepWindow[ch] : null;
            if (window == null || window.Length == 0) return;   // status already says waiting
            WaveformMaskResult verdict = null;   // R186: survives the try so the action policy can feed
            try
            {
                double[] view = Transform(ch, window);   // the mask judges DISPLAY units
                var mask = new WaveformMask(_maskSegments);
                WaveformMaskResult result = mask.Evaluate(view, _activeSampleRate, _lastWindowT0);
                verdict = result;

                if (result.Passed)
                {
                    MaskStatusText.Text = "PASS — " + result.PassCount + " in-mask samples"
                        + (result.OutsideCount > 0
                            ? " · " + result.OutsideCount + " outside (not judged)" : "")
                        // R256: the origin note — segment times count from
                        // the TRIGGER POINT (t=0 = the trigger, the band
                        // edges at t\u22480 sit on it; pre-trigger is t<0).
                        + " · t=0 is the trigger point";
                    MaskStatusText.Foreground = Brushes.MediumSeaGreen;
                }
                else
                {
                    MaskSampleFailure first = result.FirstFailure;
                    MaskStatusText.Text = "FAIL — " + result.FailCount + " of "
                        + (result.PassCount + result.FailCount) + " in-mask samples OUT (first @ "
                        + first.TimeSeconds.ToString("0.######", CultureInfo.InvariantCulture) + " s, "
                        + first.Value.ToString("0.###", CultureInfo.InvariantCulture) + " V)";
                    MaskStatusText.Foreground = Brushes.IndianRed;
                }

                if ((DateTime.UtcNow - _lastMaskMarkerRefresh).TotalSeconds >= MaskMarkerRefreshSeconds)
                {
                    _lastMaskMarkerRefresh = DateTime.UtcNow;
                    ScopeChart.ClearPointMarkers("scope.mask-fail");
                    DrawMaskBands();
                    int marked = Math.Min(result.Failures.Count, MaskMaxFailMarkers);
                    if (marked > 0)
                    {
                        var times = new double[marked];
                        var marks = new string[marked];
                        for (int i = 0; i < marked; i++)
                        {
                            times[i] = result.Failures[i].TimeSeconds;
                            marks[i] = "\u2715";   // ✕
                        }
                        ScopeChart.SetPointMarkers("scope.mask-fail", times, marks);
                    }
                }
            }
            catch (Exception ex)
            {
                MaskStatusText.Text = "mask error — " + ex.Message;
                MaskStatusText.Foreground = Brushes.IndianRed;
            }
            if (verdict != null)
            {
                FeedMaskVerdict(ch, verdict);   // R186: every verdict feeds the action policy
            }
        }

        // ==================================================================
        // R186: the mask on-fail ACTIONS (the R184 scan's Tier-1 item 2)
        // ==================================================================
        private MaskActionSettings CurrentMaskActionSettings()
        {
            return new MaskActionSettings
            {
                StopRun = MaskActionStopCheck != null && MaskActionStopCheck.IsChecked == true,
                SaveCapture = MaskActionSaveCheck != null && MaskActionSaveCheck.IsChecked == true,
                LogEvent = MaskActionLogCheck != null && MaskActionLogCheck.IsChecked == true
            };
        }

        /// <summary>Every window verdict feeds the policy (PASS and FAIL
        /// both — the edge rule needs both); a FAIL TRANSITION asks for
        /// the configured actions, and this is where they run. Order:
        /// save first (the data is the evidence), log second, stop LAST
        /// (Stop mutates the run state this method returns into).</summary>
        private void FeedMaskVerdict(int channel, WaveformMaskResult result)
        {
            MaskActionKind fire = _maskPolicy.Feed(result.Passed, CurrentMaskActionSettings());
            if (result.Passed || fire == MaskActionKind.None)
            {
                return;
            }
            string saved = null;
            if ((fire & MaskActionKind.SaveCapture) != 0)
            {
                double[] window = (channel >= 0 && channel < _deepWindow.Length)
                    ? _deepWindow[channel] : null;
                saved = SaveMaskFailCapture(channel, window, result);
            }
            if ((fire & MaskActionKind.LogEvent) != 0)
            {
                try
                {
                    _maskEvents.Add(DateTime.UtcNow, result.FailCount,
                        result.PassCount + result.FailCount,
                        result.FirstFailure.TimeSeconds, result.FirstFailure.Value,
                        fire, saved == null ? null : Path.GetFileName(saved));
                }
                catch (ArgumentException ex)
                {
                    ConfigHint.Text = "Mask event refused: " + ex.Message;
                }
            }
            UpdateMaskActionFeed();
            if ((fire & MaskActionKind.StopRun) != 0 && _running)
            {
                // The stop reason carries the saved path: Stop() owns the hint
                // line, so a save would otherwise vanish the moment it stops.
                string reason = "Mask FAIL — the run stopped (the on-fail action).";
                if (saved != null)
                {
                    reason += "  Capture: " + saved;
                }
                Stop(reason);
            }
        }

        /// <summary>Auto-save the failing window's RAW samples — the
        /// evidence the verdict judged (replay reproduces the verdict
        /// through the same channel config). No dialog: an action must
        /// never block the render path. Returns the full PATH (the stop
        /// reason and the hint carry it; the log row keeps just the
        /// name), or null on a refusal — the hint says why, the log row
        /// stays honest.</summary>
        private string SaveMaskFailCapture(int channel, double[] window, WaveformMaskResult result)
        {
            if (window == null || window.Length == 0)
            {
                ConfigHint.Text = "Mask-fail save skipped: the failing window is gone.";
                return null;
            }
            try
            {
                string dir = AppPaths.MaskFailDir();
                Directory.CreateDirectory(dir);
                string name = "maskfail-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture)
                    + ".enfcap";
                string path = Path.Combine(dir, name);
                var parameters = new Dictionary<string, object>();
                parameters["channel"] = "CH" + (channel + 1).ToString(CultureInfo.InvariantCulture);
                parameters["maskFails"] = result.FailCount;
                Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration.StampCaptureProvenance(parameters);
                // R67 (S8-04): the path and the data are built on the
                // CALLER (cheap — the window rides BY REFERENCE, safe
                // under replace-by-reference); the WRITE runs on the one
                // background worker, FIFO, bounded. The deterministic name
                // means the log entry and the stop reason carry the path
                // immediately — the file's identity never depended on the
                // write finishing.
                var data = new CaptureData
                {
                    SampleRateHz = _activeSampleRate,
                    Samples = window,
                    CreatedUtc = DateTime.UtcNow,
                    SourceType = "scope/maskfail",
                    SourceParams = parameters,
                    Provenance = ScopeTapHub.Current.Provenance,   // GPT-F05: the capture carries what its samples ARE (the header's own provenance, echoed into the file)
                    SchemaVersion = CaptureFile.SchemaVersion
                };
                bool queuedR67;
                lock (_maskSaveGateR67)
                {
                    if (_maskSaveQueueR67 == null) _maskSaveQueueR67 = new Queue<MaskSaveJobR67>();
                    if (_maskSaveQueueR67.Count >= MaskSaveQueueCapR67)
                    {
                        _maskSaveDroppedR67++;   // the NEWEST is dropped — the earliest failures are the evidence
                        queuedR67 = false;
                    }
                    else
                    {
                        _maskSaveQueueR67.Enqueue(new MaskSaveJobR67 { Path = path, Data = data });
                        queuedR67 = true;
                        if (!_maskSaveWorkerRunningR67)
                        {
                            _maskSaveWorkerRunningR67 = true;
                            System.Threading.Tasks.Task.Run(new Action(DrainMaskSaveQueueR67));
                        }
                    }
                }
                if (queuedR67)
                {
                    ConfigHint.Text = "Mask-fail capture queued: " + path;
                }
                else
                {
                    ConfigHint.Text = "Mask-fail save SKIPPED — " + _maskSaveDroppedR67.ToString(CultureInfo.InvariantCulture)
                        + " write(s) dropped: " + MaskSaveQueueCapR67.ToString(CultureInfo.InvariantCulture)
                        + " already queued (the disk cannot keep up; the earliest failures are kept)";
                }
                return path;
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Mask-fail capture save failed: " + ex.Message;
                return null;
            }
        }

        /// <summary>R67 (S8-04): the mask-fail save WORKER — drains the
        /// queue in order on one background thread; the UI thread pays
        /// microseconds per verdict, never the disk. A failed write
        /// marshals to the hint line BY NAME (the queue never swallows an
        /// exception into silence); the other jobs still write.</summary>
        private void DrainMaskSaveQueueR67()
        {
            while (true)
            {
                MaskSaveJobR67 job;
                lock (_maskSaveGateR67)
                {
                    if (_maskSaveQueueR67 == null || _maskSaveQueueR67.Count == 0)
                    {
                        _maskSaveWorkerRunningR67 = false;
                        return;
                    }
                    job = _maskSaveQueueR67.Dequeue();
                }
                try
                {
                    CaptureFile.Save(job.Path, job.Data);
                    string savedPath = job.Path;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ConfigHint.Text = "Mask-fail capture saved: " + savedPath;
                    }));
                }
                catch (Exception ex)
                {
                    string why = ex.Message;
                    string failedPath = job.Path;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ConfigHint.Text = "Mask-fail capture save failed: " + failedPath + " — " + why;
                    }));
                }
            }
        }

        /// <summary>R67 (S8-03): the export's progress — every 1 Mi rows
        /// the hint line names the count (generation-guarded, the R53
        /// pattern; the callback fires on the worker, the hint crosses via
        /// BeginInvoke).</summary>
        private void ExportProgressR67(int generation, long doneR67)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != _exportGeneration) return;
                ConfigHint.Text = "Exporting… " + doneR67.ToString("N0", CultureInfo.InvariantCulture) + " rows";
            }));
        }

        private void UpdateMaskActionFeed()
        {
            if (MaskActionLogText == null) return;   // during InitializeComponent
            UpdateMaskRunStats();   // R194: the sigma-quality line rides every verdict
            List<string> lines = _maskEvents.RecentLines(6);
            MaskActionLogText.Text = lines.Count == 0
                ? "no mask events yet"
                : string.Join("\n", lines.ToArray());
        }

        private void OnMaskSaveLog(object sender, RoutedEventArgs e)
        {
            if (_maskEvents.Entries.Count == 0)
            {
                ConfigHint.Text = "No mask events to save yet.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV log (*.csv)|*.csv|All files|*.*",
                FileName = "mask-events-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, _maskEvents.ToCsv(),
                    new System.Text.UTF8Encoding(true));   // BOM: Excel opens it clean
                ConfigHint.Text = "Mask event log saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Mask log save failed: " + ex.Message;
            }
        }

        private void OnMaskClearLog(object sender, RoutedEventArgs e)
        {
            _maskEvents = new MaskEventLog();
            UpdateMaskActionFeed();
            ConfigHint.Text = "Mask event log cleared.";
        }

        /// <summary>The STATIC overlay — envelope (line 6) + bands, redrawn
        /// only when the segment text changes (the freeze fix).</summary>
        private void DrawMaskOverlay()
        {
            if (MaskCheck == null || MaskCheck.IsChecked != true) return;   // off
            if (!_maskValid || MaskSegmentsBox == null || ScopeChart == null) return;
            string signature = MaskSegmentsBox.Text;
            if (signature == _maskOverlaySignature) return;   // unchanged — nothing to do
            _maskOverlaySignature = signature;

            var xs = new List<double>();
            var ys = new List<double>();
            for (int i = 0; i < _maskSegments.Count; i++)
            {
                MaskSegment segment = _maskSegments[i];
                xs.Add(segment.StartSeconds); ys.Add(segment.MaxValue);
                xs.Add(segment.EndSeconds);   ys.Add(segment.MaxValue);
                xs.Add(double.NaN);           ys.Add(double.NaN);
                xs.Add(segment.StartSeconds); ys.Add(segment.MinValue);
                xs.Add(segment.EndSeconds);   ys.Add(segment.MinValue);
                xs.Add(double.NaN);           ys.Add(double.NaN);
            }
            ScopeChart.SetParametricData(6, xs.ToArray(), ys.ToArray());   // the DEDICATED mask line
            ScopeChart.ClearPointMarkers("scope.mask-fail"); // failures belonged to the previous mask
            DrawMaskBands();
        }

        private void DrawMaskBands()
        {
            if (ScopeChart == null || _maskSegments.Count == 0) return;
            var starts = new double[_maskSegments.Count];
            var ends = new double[_maskSegments.Count];
            var labels = new string[_maskSegments.Count];
            for (int i = 0; i < _maskSegments.Count; i++)
            {
                starts[i] = _maskSegments[i].StartSeconds;
                ends[i] = _maskSegments[i].EndSeconds;
                labels[i] = "mask " + (i + 1);
            }
            ScopeChart.SetRegionMarkers(starts, ends, labels);
        }

        private void ClearMaskOverlay(string note)
        {
            if (ScopeChart != null)
            {
                ScopeChart.ClearLine(6);     // the dedicated mask line
                ScopeChart.ClearPointMarkers("scope.mask-fail");
                ScopeChart.ClearRegionMarkers();
            }
            _maskOverlaySignature = "";
            if (MaskStatusText != null)
            {
                MaskStatusText.Text = note;
                MaskStatusText.Foreground = Brushes.Gray;
            }
        }

        private void DrawReference()
        {
            _refTriggerNote = null;
            _refDisplayNote = null;
            UpdateTraceNotices();
            if (_refSamples == null || _refSamples.Length == 0)
            {
                ScopeChart.ClearLine(4);
                return;
            }

            if (_refIndices != null)
            {
                // A bucket maximum can be anywhere inside its bucket. Draw
                // its true source time, and never feed this sparse sequence
                // to a trigger as though it were a uniform sampled trace.
                if (_refIndices.Length != _refSamples.Length || _refFs <= 0
                    || double.IsNaN(_refFs) || double.IsInfinity(_refFs))
                {
                    ScopeChart.ClearLine(4);
                    _refDisplayNote = "Sparse reference unavailable: invalid indices or sample rate.";
                    UpdateTraceNotices();
                    return;
                }
                var xs = new double[_refSamples.Length];
                var ys = new double[_refSamples.Length];
                double scale = VdivOf(0);
                double offset = PositionOf(0);
                for (int i = 0; i < _refSamples.Length; i++)
                {
                    xs[i] = _refIndices[i] / _refFs;
                    ys[i] = (_refSamples[i] - offset) / scale;
                }
                if (_refSparseProtected)
                {
                    try { ScopeChart.SetCaptureSparseData(4, xs, ys); }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        ScopeChart.ClearLine(4);
                        _refDisplayNote = "Protected sparse reference unavailable: " + ex.Message;
                        UpdateTraceNotices();
                        return;
                    }
                    _refDisplayNote = "Verified sparse reference: " + _refSparseHiddenBuckets
                        + " mixed buckets hidden, " + _refSparseEdgeBreakBuckets + " declared edge breaks. "
                        + "Unreported gaps remain unknown; no trigger alignment.";
                }
                else
                {
                    ScopeChart.SetParametricData(4, xs, ys);
                    _refDisplayNote = "Sparse reference may bridge declared gaps or hide non-finite samples.";
                }
                UpdateTraceNotices();
                return;
            }

            double[] view = _refSamples;
            int viewStart = 0;
            double t0 = 0.0;
            if (ModeCombo.SelectedIndex == 1 && _refSamples.Length > 1)
            {
                string parseError = null;
                IStreamTrigger trigger = BuildFileTrigger(_refFs, ref parseError);
                long t = -1;
                if (trigger != null && parseError == null)
                {
                    try
                    {
                        // Never carry trigger state across this reference's
                        // declared seams; a delayed rule reports its own
                        // crossing position, not this confirmation index.
                        var segmented = new SegmentedTrigger(trigger, _refSamples.Length, _refSeams);
                        for (int i = 0; i < _refSamples.Length && t < 0; i++)
                        {
                            long hit = segmented.Feed(i, _refSamples[i]);
                            if (hit >= 0) t = hit;
                        }
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        t = -1;
                        _refTriggerNote = "Reference trigger scan refused: " + ex.Message;
                    }
                }
                else _refTriggerNote = "Reference trigger scan refused: "
                    + (parseError ?? "The current trigger family could not be built.");
                if (t >= 0)
                {
                    long window = WindowSamples(_refFs);
                    long wPre = window / 2;
                    long start = Math.Max(0, t - wPre);
                    long length = Math.Min(_refSamples.Length - start, window);
                    if (length >= 2)
                    {
                        var slice = new double[length];
                        Array.Copy(_refSamples, start, slice, 0, length);
                        view = slice;
                        viewStart = (int)start;
                        t0 = -(t - start) / _refFs;
                    }
                }
            }

            // A refused alignment is not a zero-time reference. Do not hand
            // an observed non-finite value to the chart or leave an old line.
            if (_refTriggerNote != null)
            {
                ScopeChart.ClearLine(4);
                if (!(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                    ConfigHint.Text = (ConfigHint.Text ?? "") + "  ·  " + _refTriggerNote;
                return;
            }

            // The reference is patched through CH1's current V/div + Position
            // (a DSO reference behaves like a signal patched into the input).
            double vdiv = VdivOf(0);
            double position = PositionOf(0);
            var transformed = new double[view.Length];
            for (int i = 0; i < view.Length; i++)
            {
                transformed[i] = (view[i] - position) / vdiv;
            }
            try
            {
                int[] viewSeams = CaptureTraceProjection.SliceSeams(_refSeams, _refSamples.Length, viewStart, view.Length);
                if (viewSeams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(transformed))
                    ScopeChart.SetLineData(4, transformed, _refFs, t0, _profile.ScopeMaxPointsPerRender);
                else
                {
                    int hidden = ScopeChart.SetCaptureTraceData(4, transformed, _refFs, t0,
                        _profile.ScopeMaxPointsPerRender, viewSeams);
                    _refDisplayNote = "Reference Y-T: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                        + " coarse bucket(s) hidden; cursor/overview unavailable for this line.";
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(4);
                _refDisplayNote = "Reference trace unavailable: " + ex.Message;
            }
            UpdateTraceNotices();
        }

        // ==================================================================
        // R56: Auto-set — fit V/div + Position to the live values (the DSO
        // AutoScale button). Without it, raw-value sources (serial tap hex
        // ~100..4300) sit thousands of divisions off the ±4 graticule and
        // the trace is invisible while the data flows.
        // ==================================================================
        private void OnAutoSet(object sender, RoutedEventArgs e)
        {
            if (!_running && IsLazyFileCapture && !_deepWindowFullRate)
            {
                ConfigHint.Text = "Auto-set: choose Go to sample for a full-rate file window; the sparse preview is not a measurement window.";
                return;
            }
            bool any = false;
            bool sawData = false;
            bool scaleFallback = false;
            int rescued = 0;
            int rescaled = 0;
            for (int ch = 0; ch < _enable.Length; ch++)
            {
                if (_enable[ch].IsChecked != true) continue;

                // Freshest RAW data (pre-transform domain = the V/div + Position
                // domain): the last window if one exists, else the rolling tail.
                // R126 (AS-01): the levels are ROBUST now — TopBase's
                // two levels (finite-only since R125), not the raw
                // extremes. The old min/max let one spike own the
                // rescue arithmetic and blow the scale up; a true DC
                // still reads top == base (span 0, the R282y branch).
                double min = double.NaN, max = double.NaN;
                double[] scan = null;
                int scan0 = 0, scan1 = -1;
                double[] window = _deepWindow[ch];
                if (window != null && window.Length > 0)
                {
                    scan = window;
                    scan0 = Math.Max(0, window.Length - 4096);
                    scan1 = window.Length - 1;
                }
                else if ((_running || _loadedCapture == null) && _deepBuffer[ch].Count > 0)
                {
                    // A stopped file owns only CH1; never auto-scale its
                    // absent channels from a previous live ring.
                    // R232: the ring's tail copy (the old List scan is gone
                    // with the List — the ring never shifts)
                    int n = _deepBuffer[ch].CopyTail(_statsTail);
                    scan = _statsTail;
                    scan0 = 0;
                    scan1 = n - 1;
                }
                if (scan != null && scan1 >= scan0)
                {
                    int finiteScan = 0;
                    for (int i = scan0; i <= scan1 && finiteScan < 2; i++)
                    {
                        double v = scan[i];
                        if (!double.IsNaN(v) && !double.IsInfinity(v)) finiteScan++;
                    }
                    if (finiteScan >= 2)
                    {
                        MeasurementMath.TopBase(scan, scan0, scan1, out max, out min);
                    }
                }
                if (double.IsNaN(min) || double.IsNaN(max)) continue;

                // R282y (his FINAL Auto-set order: «نمیخوام اسکیل بندی و
                // پوزیشن ایکس و وای رو [تغییر بده] ... چنل دو من دی سی بود
                // و روی محور مینیمم صفر باید قرار بگیره ولی اتو سد عملا
                // اوردش وسط»): a VISIBLE trace is NEVER touched — not its
                // V/div, not its position (his DC stays at its true place
                // on the graticule). Auto-set only RESCUES the invisible:
                // a trace fully off the graticule comes back with the
                // POSITION alone when its span fits, and only a span that
                // cannot fit at any position forces a V/div change (the
                // R56 accessibility fallback). Every change lands on the
                // panel's own sliders — nothing hidden, nothing out of
                // sync (his «همه چیز واقعی و ریال تایم باشه»).
                int cur = (int)_vdiv[ch].Value;
                if (cur < 0 || cur >= VdivValues.Length) cur = VdivValues.Length - 1;
                double minDiv = min / VdivValues[cur];
                double maxDiv = max / VdivValues[cur];
                double posDiv = _position[ch].Value;
                double onLow = minDiv - posDiv;
                double onHigh = maxDiv - posDiv;
                double spanDiv = maxDiv - minDiv;
                bool visible = onHigh >= -4.5 && onLow <= 4.5;
                // R282aa v3 (his bench: Auto-set «هیچ کاری انجام نمیده»
                // after the never-touch law): a USEFUL trace is never
                // touched — visible AND a readable span (>= 0.5 div), or
                // an honest DC parked at its true place (span 0 — his
                // R282y law). A VISIBLE-BUT-NEGLIGIBLE trace (< 0.5 div of
                // span) is rescaled into readability at its own midline
                // (a signal, not his DC — span 0 never enters that
                // branch); an INVISIBLE trace rides the R282y rescue
                // (verified position first, the scale only when nothing
                // fits).
                if (visible && (spanDiv >= 0.5 || spanDiv <= 0.0))
                {
                    sawData = true;
                    continue;   // useful (or an honest DC) — HIS trace, HIS settings
                }
                if (visible)
                {
                    // thin but on screen: rescale for readability — the
                    // want fits BOTH the span and the offset (the R282z
                    // law), so the clamp below lands visible by
                    // construction
                    double want = Math.Max(Math.Max((max - min) / 6.0,
                        Math.Max(Math.Abs(min), Math.Abs(max)) / 4.0), 1e-9);
                    int best = VdivValues.Length - 1;
                    for (int i = 0; i < VdivValues.Length; i++)
                    {
                        if (VdivValues[i] >= want) { best = i; break; }   // round UP: always fits
                    }
                    _vdiv[ch].Value = best;
                    _position[ch].Value = Math.Max(-5.0, Math.Min(5.0,
                        0.5 * (min + max) / VdivValues[best]));
                    sawData = true;
                    any = true;
                    rescaled++;
                    continue;
                }
                // the POSITION rescue first — but it must be VERIFIED:
                // a midline beyond the ±5 div slider (his DC parked far off
                // the graticule) clamps and can still leave the trace
                // outside; only a rescue that LANDS VISIBLE wins, anything
                // else falls through to the scale
                bool rescuedByPosition = false;
                if (maxDiv - minDiv <= 8.0)
                {
                    double newPos = Math.Max(-5.0, Math.Min(5.0,
                        0.5 * (minDiv + maxDiv)));
                    double newLow = minDiv - newPos;
                    double newHigh = maxDiv - newPos;
                    if (newHigh >= -4.5 && newLow <= 4.5)
                    {
                        _position[ch].Value = newPos;
                        rescuedByPosition = true;
                    }
                }
                if (!rescuedByPosition)
                {
                    // the position alone cannot bring it back (the span, or
                    // the clamped midline) — the R56 scale fallback. The
                    // needed V/div fits BOTH the span AND the OFFSET: a DC
                    // parked far off the graticle (his far case) has a tiny
                    // span and a huge midline — span/6 alone can never
                    // reach it (the python sim caught this before shipping)
                    double want = Math.Max(Math.Max((max - min) / 6.0,
                        Math.Max(Math.Abs(min), Math.Abs(max)) / 4.0), 1e-9);
                    int best = VdivValues.Length - 1;
                    for (int i = 0; i < VdivValues.Length; i++)
                    {
                        if (VdivValues[i] >= want) { best = i; break; }   // round UP: always fits
                    }
                    _vdiv[ch].Value = best;
                    cur = best;
                    _position[ch].Value = Math.Max(-5.0, Math.Min(5.0,
                        0.5 * (min + max) / VdivValues[cur]));
                    scaleFallback = true;
                }
                sawData = true;
                any = true;
                rescued++;
            }

            // R282w: the stream restart is GONE. It existed for a V/div
            // change (the FIFO held old-scaled points); with the
            // position-first law the slider's own handler re-places each
            // rolling line's window (the R282at-B17 law), and the rare
            // scale fallback restarts through the V/div slider's own
            // handler. Auto-set no longer buys its tidiness with a view
            // reset — his «اتو ست زدم دوباره چنل یک افتاد عقب» linked the
            // restart to the very offset it was curing.
            ConfigHint.Text = !sawData
                ? "Auto-set: no channel data yet — Run first."
                : !any
                    ? "Auto-set: every trace is already on screen and readable — nothing touched."
                    : "Auto-set: " + (rescued + rescaled).ToString(CultureInfo.InvariantCulture)
                        + " trace(s) adjusted — " + rescaled.ToString(CultureInfo.InvariantCulture)
                        + " rescaled into readability, " + rescued.ToString(CultureInfo.InvariantCulture)
                        + " rescued into view (useful traces untouched)"
                      + (scaleFallback ? " — one span forced a V/div change" : "");
        }

        // ==================================================================
        // Stage 4.4: cursors (A/B time · C/D voltage)
        // ==================================================================
        private void OnCursorsChanged(object sender, RoutedEventArgs e)
        {
            if (CursorReadoutText == null) return; // during InitializeComponent

            bool verticalOn = CursorsVerticalCheck.IsChecked == true;
            if (verticalOn && !_verticalWasOn)
            {
                PlaceCursorsInDefaultPositions();
            }
            _verticalWasOn = verticalOn;
            ApplyCursors();
            RefreshFileZoom();
        }

        /// <summary>
        /// Drop A/B inside the current view (40% / 60% of the visible X
        /// span) so they are always born ON SCREEN — in rolling mode the
        /// absolute-time axis has usually left the old positions far
        /// behind. Offsets are re-adopted on the next stream tick.
        /// </summary>
        private void PlaceCursorsInDefaultPositions()
        {
            double min, max;
            if (ScopeChart.TryGetVisibleXRange(out min, out max))
            {
                double span = max - min;
                _cursorTimeA = min + 0.4 * span;
                _cursorTimeB = min + 0.6 * span;
            }
            _cursorOffsetsValid = false;
        }

        private void ApplyCursors()
        {
            bool vertical = CursorsVerticalCheck.IsChecked == true;
            bool horizontal = CursorsHorizontalCheck.IsChecked == true;
            ScopeChart.SetCursors(vertical, horizontal,
                _cursorTimeA, _cursorTimeB, _cursorVoltC, _cursorVoltD);
            UpdateCursorReadout();
        }

        private void OnChartCursorMoved(object sender, EventArgs e)
        {
            double a, b, c, d;
            ScopeChart.GetCursorPositions(out a, out b, out c, out d);
            bool userMove = !_slidingCursors
                && (a != _cursorTimeA || b != _cursorTimeB
                    || c != _cursorVoltC || d != _cursorVoltD);
            _cursorTimeA = a;
            _cursorTimeB = b;
            _cursorVoltC = c;
            _cursorVoltD = d;
            if (userMove)
            {
                // A user drag (or its release): pause the rolling slide,
                // re-anchor the offsets from wherever the cursor now rests.
                _cursorLastUserMove = Environment.TickCount;
                _cursorOffsetsValid = false;
                _cursorUserPlaced = true;   // R282: this placement is the user's word
            }
            UpdateCursorReadout();
            if (userMove) RefreshFileZoom();
        }

        private void UpdateCursorReadout()
        {
            if (CursorReadoutText == null) return;
            BumpMeterWindow();   // R282at-B3: this call OWNS a refresh — the panels below share one window per channel
            UpdateStatsPanel();   // R104: the gated statistics ride every cursor/window refresh
            UpdateDmmPanel();     // R192: the DMM face rides the same refreshes
            if (DisplayMode != 0)
            {
                CursorReadoutText.Text = "";   // cursors are a Y-T concept
                return;
            }
            bool vertical = CursorsVerticalCheck != null && CursorsVerticalCheck.IsChecked == true;
            bool horizontal = CursorsHorizontalCheck != null && CursorsHorizontalCheck.IsChecked == true;
            if (!vertical && !horizontal)
            {
                CursorReadoutText.Text = "";
                return;
            }

            var builder = new System.Text.StringBuilder();
            if (vertical)
            {
                double dt = CursorMath.DeltaSeconds(_cursorTimeA, _cursorTimeB);
                double? freq = CursorMath.DeltaFrequencyHz(_cursorTimeA, _cursorTimeB);
                builder.Append("Δt ").Append(FormatCursorSeconds(dt))
                       .Append("  ·  1/Δt ").Append(freq.HasValue ? FormatFrequency(freq.Value) : "—");
                for (int ch = 0; ch < _enable.Length; ch++)
                {
                    if (_enable[ch].IsChecked != true) continue;
                    double atAValue, atBValue;
                    bool hasA = ScopeChart.TryGetDrawnValueAt(ch, _cursorTimeA, out atAValue);
                    bool hasB = ScopeChart.TryGetDrawnValueAt(ch, _cursorTimeB, out atBValue);
                    builder.Append("  ·  CH").Append(ch + 1)
                           .Append(" A ").Append(FormatCursorVolts(hasA ? (double?)atAValue : null))
                           .Append(" B ").Append(FormatCursorVolts(hasB ? (double?)atBValue : null));
                }
            }
            if (horizontal)
            {
                if (builder.Length > 0) builder.Append("  ·  ");
                builder.Append("ΔV ").Append(FormatCursorVolts(CursorMath.DeltaVolts(_cursorVoltC, _cursorVoltD)))
                       .Append("  ·  C ").Append(FormatCursorVolts(_cursorVoltC))
                       .Append("  ·  D ").Append(FormatCursorVolts(_cursorVoltD));
            }
            CursorReadoutText.Text = builder.ToString();
        }

        /// <summary>
        /// Rolling mode (R47): keep A/B at a FIXED OFFSET behind the newest
        /// sample so they ride along with the stream (DSO rolling-cursor
        /// behaviour). Offsets are adopted from the current cursor position
        /// whenever they are invalid — after enable, after a drag, after
        /// Run — and clamped into the drawn window, so a cursor left
        /// off-screen (the R46 bug) snaps back into view. Sliding pauses
        /// for CursorDragHoldMs after every user move so a drag never
        /// fights the slide.
        /// </summary>
        private void SlideRollingCursors()
        {
            if (!_running || _triggerMode) return;
            if (CursorsVerticalCheck == null || CursorsVerticalCheck.IsChecked != true) return;
            if (_cursorMouseDrag) return;   // R278: a HELD drag owns the cursor — no fight, no reset
            if (Environment.TickCount - _cursorLastUserMove < CursorDragHoldMs) return;

            // R282g (his realtime cursor verdict — «کرسر آبی تو ریل تایم
            // واقعا مشکل داره»): the ride's reference is the run's OWN
            // live-edge clock (the newest drawn sample across ALL enabled
            // channels), never the first channel that happened to hold a
            // slice this tick — the rotation stall that froze the axis
            // (xq=-16..-96ms) froze the cursors against it, and the two
            // jittered apart. One clock, one motion.
            double latest = 0.0;
            double span = 0.0;
            bool anyCursorBasis = false;
            for (int ch = 0; ch < _enable.Length; ch++)
            {
                if (_enable[ch].IsChecked != true) continue;
                double chLatest, spanSeconds;
                if (!ScopeChart.TryGetDrawnWindow(ch, out chLatest, out spanSeconds)
                    || spanSeconds <= 0)
                {
                    continue;
                }
                if (!anyCursorBasis || chLatest > latest) latest = chLatest;
                if (spanSeconds > span) span = spanSeconds;
                anyCursorBasis = true;
            }
            if (anyCursorBasis)
            {

                // R271 (his «کرسر آ و بی تایم میزنمش یهو میاد و میره» —
                // ROOT): the slide's coordinate basis was the DRAWN span —
                // the ring/mirror depth, many screens of scrollback — while
                // the axis shows the LIVE window (one screen of s/div, the
                // R67 follow). The adoption clamp (0.9 × the ring span) and
                // the both-at-zero spread (0.6/0.3 × the ring span) could
                // both place a cursor OUTSIDE the axis range, and a SciChart
                // annotation beyond the VisibleRange is INVISIBLE: a cursor
                // born at the edge flickered in and out as the two bases
                // jittered apart. The basis is now the VISIBLE window while
                // the auto-follow owns the view; a user zoom (_viewLocked,
                // the ZOOMED badge) suspends the clamp honestly — the
                // cursors keep riding the live edge exactly as R271 wrote.
                // R271a (his compiler caught it — CS0165 x2 here): inside a
                // short-circuited chain the out-argument may never be
                // assigned, and once the chain is STORED into a bool the
                // compiler's correlation dies — every later read guarded
                // only by that bool is CS0165. The initializer is free.
                double visMin = 0.0, visMax = 0.0;
                bool liveView = !_viewLocked
                    && ScopeChart.TryGetVisibleXRange(out visMin, out visMax)
                    && visMax > visMin;
                double basis = liveView ? (visMax - visMin) : span;

                if (!_cursorOffsetsValid)
                {
                    // R271: _cursorTimeA/B survive a Stop-Run cycle while the
                    // rolling X axis RESTARTS at zero — the stale absolute
                    // times adopted as huge negative offsets, clamped both
                    // cursors onto the live edge and fired the spread branch
                    // on the WRONG basis. Stale positions re-place at the
                    // 40%/60% screen law instead of adopting garbage.
                    // R282 (his «کرسر بعد از جابه‌جایی به جای اولش
                    // برمی‌گردد» — ROOT): a USER-PLACED cursor anchors to
                    // the DATA it was dropped on. The old law clamped every
                    // re-adoption to 0.9 x the VISIBLE window — a drag that
                    // landed on the older left side of the screen exceeded
                    // the clamp and the cursor SNAPPED BACK to the 60/40
                    // default home. Only a fresh run (or stale garbage)
                    // takes the default spread; a drag's offsets may reach
                    // the ring's whole drawn history (the readout works on
                    // any drawn sample, not just this screen).
                    bool userPlaced = _cursorUserPlaced;
                    _cursorUserPlaced = false;
                    bool stale = !liveView
                        || _cursorTimeA > visMax || _cursorTimeA < visMin
                        || _cursorTimeB > visMax || _cursorTimeB < visMin;
                    if (stale && !userPlaced)
                    {
                        _cursorOffsetA = 0.6 * basis;
                        _cursorOffsetB = 0.4 * basis;
                    }
                    else
                    {
                        _cursorOffsetA = latest - _cursorTimeA;
                        _cursorOffsetB = latest - _cursorTimeB;
                    }
                    double limit = userPlaced ? span : 0.9 * basis;
                    if (_cursorOffsetA < 0) _cursorOffsetA = 0;
                    if (_cursorOffsetA > limit) _cursorOffsetA = limit;
                    if (_cursorOffsetB < 0) _cursorOffsetB = 0;
                    if (_cursorOffsetB > limit) _cursorOffsetB = limit;
                    if (!userPlaced
                        && Math.Abs(_cursorOffsetA - _cursorOffsetB) < 1e-15)
                    {
                        // both clamped to the same spot -> spread them apart
                        _cursorOffsetA = 0.6 * basis;
                        _cursorOffsetB = 0.3 * basis;
                    }
                    _cursorOffsetsValid = true;
                }

                double targetA = latest - _cursorOffsetA;
                double targetB = latest - _cursorOffsetB;
                // R271: the on-screen law — whatever the offsets say, a
                // sliding cursor's target lands INSIDE the live window (a
                // small inset so the line is never half-clipped at an edge).
                if (liveView)
                {
                    double lo = visMin + 0.005 * (visMax - visMin);
                    double hi = visMax - 0.005 * (visMax - visMin);
                    if (hi > lo)
                    {
                        if (targetA < lo) targetA = lo;
                        else if (targetA > hi) targetA = hi;
                        if (targetB < lo) targetB = lo;
                        else if (targetB > hi) targetB = hi;
                    }
                }
                if (targetA != _cursorTimeA || targetB != _cursorTimeB)
                {
                    _slidingCursors = true;
                    ScopeChart.MoveCursors(targetA, targetB, _cursorVoltC, _cursorVoltD);
                    _slidingCursors = false;
                    _cursorTimeA = targetA;
                    _cursorTimeB = targetB;
                }
                return; // one line with data is enough
            }
        }

        private static string FormatCursorVolts(double? volts)
        {
            return volts.HasValue
                ? volts.Value.ToString("F3", CultureInfo.InvariantCulture) + " V"
                : "—";
        }

        private static string FormatCursorSeconds(double seconds)
        {
            if (seconds >= 1.0) return seconds.ToString("F3", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("F3", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("F3", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("F1", CultureInfo.InvariantCulture) + " ns";
        }

        // ==================================================================
        // Config edits (restart acquisition, like rewiring a probe).
        // V/div and Position apply LIVE (read on the UI thread per frame).
        // ==================================================================
        /// <summary>R253-c: the run-shaping controls' shared handler (the
        /// rate selector). The retired generator controls' old handler is
        /// gone with them; a rate change still restarts the run honestly
        /// (ConfigChanged), exactly as before.</summary>
        private void OnEnableToggled(object sender, RoutedEventArgs e)
        {
            if (_enable == null || _chanVisible == null) return;   // ctor/config-load order guard
            // R255-a (the channel continuity law, BUG-013): the toggle is
            // DISPLAY-ONLY while a run is live — the trace hides/shows
            // instantly and the run KEEPS RUNNING (the old ConfigChanged()
            // here stopped the whole scope: "I turn a channel off and must
            // press Run again"). The channel is still acquired, measured
            // and counted — hiding it must not lie about the wire. The
            // DEVICE channel set is fixed at Run and renegotiated at the
            // next Run (a channel unchecked at Run start simply does not
            // stream — that is TryBuildSources' existing contract).
            SyncChannelVisibility();
            // The file owns CH1 only. Do not leave its previous Zoom visible
            // when that channel is hidden while the scope is stopped.
            RefreshFileZoom();
            if (_running)
            {
                DisplayHint.Text = "Channel toggles are live: the trace hides, the run keeps running (the device channel set is renegotiated at the next Run).";
            }
        }

        /// <summary>R255-a (the channel continuity law): the chart's line
        /// visibility must mirror the enable checkboxes — called on every
        /// toggle (live, mid-run) and at every run start (the checkboxes
        /// that built the run's device set decide which lines carry data;
        /// the lines match them).</summary>
        private void SyncChannelVisibility()
        {
            if (_enable == null || _chanVisible == null) return;
            for (int ch = 0; ch < _chanVisible.Length && ch < _enable.Length; ch++)
            {
                _chanVisible[ch] = _enable[ch].IsChecked == true;
                ScopeChart.SetLineVisible(ch, _chanVisible[ch]);
            }
        }

        // ------------------------------------------------------------------
        // R255-a (the math continuity law, BUG-012) / R255-b (BUG-016, the
        // time-alignment law): the math channel's feed. Ensure() allocates
        // lazily (a math-off run pays nothing), Reset() clears the
        // evaluation scratch at the tick head, Add() copies a processed
        // slice into the per-channel PENDING QUEUE (reused storage, grown
        // geometrically — steady state allocates nothing), and the tick's
        // math append evaluates the ALIGNED OVERLAP of the queues
        // (EvaluateMathAligned below, over MathEngine.EvaluateCommonPrefix)
        // at the channels' ABSOLUTE sample index.
        // ------------------------------------------------------------------
        private void MathTickEnsure()
        {
            int n = _sources.Length;
            if (_mathTickBuf != null && _mathTickBuf.Length == n
                && _mathTickNames != null && _mathTickNames.Length == n
                && _mathPendBuf != null && _mathPendBuf.Length == n)
            {
                return;
            }
            _mathTickBuf = new double[n][];
            _mathTickLen = new int[n];
            _mathTickNames = new string[n];
            for (int ch = 0; ch < n; ch++) _mathTickNames[ch] = "CH" + (ch + 1);
            // R255-b: the pending queues and their ABSOLUTE anchors are born
            // together with the tick buffers — both share the run origin.
            _mathPendBuf = new double[n][];
            _mathPendLen = new int[n];
            _mathPendStart = new long[n];
            _mathFedTotal = new long[n];
            _mathLastEndIndex = 0;   // R282c: the lag instrument resets with its generation — a reborn fed counter must never be judged against a dead generation's end
        }

        private void MathTickReset()
        {
            if (_mathTickLen == null) return;
            for (int ch = 0; ch < _mathTickLen.Length; ch++) _mathTickLen[ch] = 0;
        }

        private void MathTickStop()
        {
            // R255-a: math off pays nothing — the per-slice copies stop with
            // the formula (the buffers are re-ensured by the next Apply).
            _mathTickBuf = null;
            _mathTickLen = null;
            // R255-b: the pending queues and their absolute anchors die with
            // the tick state — the next Ensure is born at the next run's
            // origin (the chart's BeginStream re-zeros its positions there;
            // the origins must match or the anchor is a lie).
            _mathPendBuf = null;
            _mathPendLen = null;
            _mathPendStart = null;
            _mathFedTotal = null;
            _mathLastEndIndex = 0;   // R272b: the lag instrument resets with the queues
        }

        private void MathTickAdd(int ch, double[] chunk, long wireStartR65, bool seamR65)
        {
            if (chunk == null || chunk.Length == 0) return;
            // R255-b: feeds the PENDING queue (absolute-anchored), not the
            // per-tick scratch — an unpaired tail survives the tick boundary
            // and pairs with its partner's next slice.
            // R65 (S8-07 — the wire clock): the pending queues used to ride
            // per-channel FED counts. On a continuous stream those ARE the
            // wire indices — but ONE hole on ONE channel desynced them
            // forever: CH1's fed sample #f was wire f+gap while CH2's fed
            // #f was wire f, and every pair past the seam married samples
            // gap apart in time (the difference wed two different
            // instants, the filters filtered a stitched signal, and the
            // math line's mirror anchor trailed the channels by the gap —
            // the trace walked off its channels and never came back). The
            // queues now ride the chunk's own wire anchor; a named seam
            // CONSUMES the channel's unpaired tail (those samples can
            // never pair honestly across it — the other channel's
            // same-time samples arrive before the post-seam chunk and are
            // consumed as stale by the alignment law); the alignment's
            // common-start skip then resyncs the pair ON the wire. A
            // no-ledger source (wireStartR65 < 0) keeps the fed clock — a
            // source without an index cannot name a hole, and never
            // fabricates one.
            int len = _mathPendLen[ch];
            if (seamR65 && len > 0)
            {
                len = 0;   // the seam's tail — consumed, never paired across
                _mathPendLen[ch] = 0;
            }
            if (len == 0)
            {
                _mathPendStart[ch] = wireStartR65 >= 0 ? wireStartR65 : _mathFedTotal[ch];
            }
            else if (wireStartR65 >= 0 && wireStartR65 != _mathPendStart[ch] + len)
            {
                // R65 (defense in depth): the anchor disagrees with the
                // queue's own arithmetic — a chunk was lost between the
                // anchor and the feed. The tail cannot pair honestly; the
                // queue restarts at the wire truth.
                len = 0;
                _mathPendLen[ch] = 0;
                _mathPendStart[ch] = wireStartR65;
            }
            int need = len + chunk.Length;
            double[] buf = _mathPendBuf[ch];
            if (buf == null || buf.Length < need)
            {
                int cap = buf == null ? 4096 : buf.Length;
                while (cap < need) cap *= 2;
                var grown = new double[cap];
                if (len > 0) Array.Copy(buf, grown, len);
                _mathPendBuf[ch] = grown;
                buf = grown;
            }
            Array.Copy(chunk, 0, buf, len, chunk.Length);
            _mathPendLen[ch] = need;
            _mathFedTotal[ch] += chunk.Length;
            // R255-b (the starvation cap): a formula operand that never
            // arrives (CH2 named but disabled) must not grow its partner's
            // queue without bound — past the cap the OLDEST half is dropped
            // (those samples can never pair with anything; the hole is
            // honest) and the anchor moves with the drop.
            if (need > MathPendingCap)
            {
                int drop = need - (MathPendingCap >> 1);
                Array.Copy(buf, drop, buf, 0, need - drop);
                _mathPendLen[ch] = need - drop;
                _mathPendStart[ch] += drop;
            }
        }

        private static readonly double[] NoMathSamples = new double[0];

        /// <summary>R255-b (BUG-016): evaluate the math formula over the
        /// ALIGNED OVERLAP of the pending queues. The common start is the
        /// LATEST channel's start — a sample earlier than that has no
        /// partner in every live channel and is consumed as stale; the
        /// windows are copied into the reused tick scratch (steady state
        /// allocates nothing) and evaluated by the same self-tested
        /// common-prefix engine; what was evaluated (plus the stale skips)
        /// is consumed, the unpaired tails stay queued for the next tick.
        /// Returns the math samples and, by reference, the ABSOLUTE sample
        /// index they start at — the caller appends them THERE.</summary>
        private double[] EvaluateMathAligned(double mathRate, out long baseIndex)
        {
            baseIndex = 0;
            int[] pendLen = _mathPendLen;
            if (pendLen == null || _mathFormula == null) return NoMathSamples;

            long start = long.MinValue;
            for (int ch = 0; ch < pendLen.Length; ch++)
            {
                if (pendLen[ch] > 0 && _mathPendStart[ch] > start)
                {
                    start = _mathPendStart[ch];
                }
            }
            if (start == long.MinValue) return NoMathSamples;   // nobody has data

            int common = int.MaxValue;
            for (int ch = 0; ch < pendLen.Length; ch++)
            {
                if (pendLen[ch] <= 0) continue;
                long skip = start - _mathPendStart[ch];
                if (skip >= pendLen[ch]) continue;   // entirely stale — dropped below
                int avail = pendLen[ch] - (int)skip;
                if (avail < common) common = avail;
            }
            if (common == int.MaxValue || common <= 0)
            {
                // nothing pairable yet: retire the queues that are entirely
                // older than the common start (they can never pair)
                for (int ch = 0; ch < pendLen.Length; ch++)
                {
                    if (pendLen[ch] > 0 && start - _mathPendStart[ch] >= pendLen[ch])
                    {
                        pendLen[ch] = 0;
                    }
                }
                return NoMathSamples;
            }

            // the aligned windows into the scratch buffers (reused storage)
            for (int ch = 0; ch < _mathTickBuf.Length; ch++)
            {
                if (pendLen[ch] <= 0) { _mathTickLen[ch] = 0; continue; }
                long skip = start - _mathPendStart[ch];
                if (skip >= pendLen[ch]) { _mathTickLen[ch] = 0; pendLen[ch] = 0; continue; }
                double[] scratch = _mathTickBuf[ch];
                if (scratch == null || scratch.Length < common)
                {
                    int cap = scratch == null ? 4096 : scratch.Length;
                    while (cap < common) cap *= 2;
                    scratch = new double[cap];
                    _mathTickBuf[ch] = scratch;
                }
                Array.Copy(_mathPendBuf[ch], (int)skip, scratch, 0, common);
                _mathTickLen[ch] = common;
            }

            double[] result = MathEngine.EvaluateCommonPrefix(_mathFormula,
                _mathTickNames, _mathTickBuf, _mathTickLen, mathRate);

            // consume the evaluated windows (+ the stale skips); tails stay
            for (int ch = 0; ch < pendLen.Length; ch++)
            {
                if (pendLen[ch] <= 0) continue;
                long skip = start - _mathPendStart[ch];
                int eat = (int)Math.Min(skip, pendLen[ch]) + common;
                if (eat >= pendLen[ch])
                {
                    pendLen[ch] = 0;
                }
                else
                {
                    Array.Copy(_mathPendBuf[ch], eat, _mathPendBuf[ch], 0, pendLen[ch] - eat);
                    pendLen[ch] -= eat;
                    _mathPendStart[ch] = start + common;
                }
            }
            baseIndex = start;
            return result;
        }


        private void OnAcquisitionConfigChanged(object sender, RoutedEventArgs e)
        {
            UpdateCouplingUnit();
            // R282u (the dead-code census — his «کدهایی که اعمال نمیشن»):
            // the pulse-condition row's OWN refresh law existed as a
            // handler (OnPulseCondChanged) but NO combo was wired to it —
            // switching the condition to a ranged one (under/between)
            // never showed the ".." Max row until an unrelated refresh.
            // The law now rides THIS handler (the one the combo is
            // actually wired to); the orphan handler is gone. The null
            // guard is the InitializeComponent convention (the parse-time
            // SelectedIndex=0 fires before the Max row exists).
            if (ReferenceEquals(sender, PulseCondCombo) && PulseMaxLabel != null)
            {
                UpdateTriggerControls();
            }
            // R259: the run MODE itself changes the run's nature — that one
            // still restarts (Stop + press Run). Everything else on this
            // handler is the TRIGGER panel.
            if (ReferenceEquals(sender, ModeCombo))
            {
                ConfigChanged();
                return;
            }
            // R259 (ENF's ruling: trigger options must apply WITHOUT a
            // restart): a RUNNING triggered run re-reads the panel LIVE —
            // the capture loop reads the _trig* fields before every
            // capture, so the next window fires on the new options. A
            // rolling run never used the trigger panel — the change is a
            // no-op, not a stop.
            if (_running)
            {
                if (_triggerMode)
                {
                    ApplyTriggerOptionsLive();
                }
                return;
            }
            ConfigChanged();
        }

        /// <summary>R259: re-read the trigger panel while a triggered run is
        /// LIVE. Invalid candidates leave the previous settings untouched;
        /// normal captures snapshot the complete accepted set before arming.
        /// A segmented collector keeps its armed settings until it ends.</summary>
        private void ApplyTriggerOptionsLive()
        {
            string error;
            if (!TryReadTriggerOptions(out error))
            {
                ConfigHint.Text = "Trigger NOT updated: " + error
                    + " — the last good trigger keeps running.";
                return;
            }
            string typeName = "?";
            if (TrigTypeCombo != null && TrigTypeCombo.SelectedItem is ComboBoxItem)
            {
                typeName = ((ComboBoxItem)TrigTypeCombo.SelectedItem).Content.ToString();
            }
            ConfigHint.Text = "Trigger options accepted: CH" + (_trigChannel + 1).ToString(CultureInfo.InvariantCulture)
                + " " + typeName
                + ", level " + _trigLevel.ToString("0.###", CultureInfo.InvariantCulture) + " V"
                + ", " + _trigEdge
                + (_segmented
                    ? " — staged for the next segmented run; this collector keeps its armed settings."
                    : " — staged for the next arm: the currently armed capture keeps its previous settings. If it remains waiting, stop and re-arm to apply now.");
        }

        /// <summary>R180: the reject knob's unit label follows the coupling
        /// mode (V for noise reject, samples for HF reject, empty for
        /// DC/AC where the knob is inert).</summary>
        private void UpdateCouplingUnit()
        {
            if (TrigCouplingCombo == null || TrigRejectUnit == null) return;
            int couplingIndex = Math.Max(0, TrigCouplingCombo.SelectedIndex);
            TrigRejectUnit.Text = couplingIndex == 3 ? "samples"
                : couplingIndex == 2 ? "V" : "";
        }

        // ------------------------------------------------------------------
        // Stage 4.3: trigger-type UI + advanced trigger factory.
        // ------------------------------------------------------------------
        private void OnTrigTypeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PulseTrigPanel == null) return; // during InitializeComponent
            UpdateTriggerControls();
            // R259: switching the trigger FAMILY also applies live (the
            // capture loop builds the advanced trigger per capture from the
            // fields — BuildAdvancedTrigger reads them every window).
            if (_running)
            {
                if (_triggerMode)
                {
                    ApplyTriggerOptionsLive();
                }
                return;
            }
            ConfigChanged();
        }

        /// <summary>Show/hide the per-type trigger controls (the R171
        /// family-catalog matrix: each family shows exactly the boxes it
        /// reads — the shared Level/Edge row serves the level families).</summary>
        private void UpdateTriggerControls()
        {
            int type = Math.Max(0, TrigTypeCombo.SelectedIndex);
            // R23/V2 S8-02: setup & hold joins the level families — the
            // shared level row ALWAYS fed case 11's CLOCK level, it was
            // just invisible (riding whatever the last level family left
            // in the hidden box). The label says which role it plays now.
            bool levelType = type == 0 || type == 1 || type == 4 || type == 5 || type == 6 || type == 11;
            TrigLevelLabel.Visibility = levelType ? Visibility.Visible : Visibility.Collapsed;
            TrigLevelBox.Visibility = levelType ? Visibility.Visible : Visibility.Collapsed;
            TrigLevelUnit.Visibility = levelType ? Visibility.Visible : Visibility.Collapsed;
            TrigLevelLabel.Text = type == 11 ? "Clock level:" : "Level:";
            TrigLevelLabel.ToolTip = type == 11
                ? "The threshold the CLOCK (the trigger channel) is sampled against — this row always fed the clock level; now you can see and change it."
                : null;
            // R23: the CLOCK edge is the same disease's twin — case 11
            // reads _trigEdge (this combo) while it was hidden; a stale
            // "Rising" silently blinded the trigger on a falling-edge
            // clock. Visible for setup & hold too.
            bool edgeType = type == 0 || type == 1 || type == 6 || type == 11;
            TrigEdgeCombo.Visibility = edgeType ? Visibility.Visible : Visibility.Collapsed;
            TrigEdgeCombo.ToolTip = type == 11
                ? "The CLOCK edge — the trigger channel's edge the setup/hold windows hang from."
                : null;
            // R129 (A-12): in Pulse mode this combo picks the CLOSING
            // edge (the PulseWidthRule law: a rising close ends a LOW
            // pulse) — the items name the POLARITY actually selected
            // instead of an edge word every other scope reads as the
            // pulse's start (the R282at-era inverted reading).
            if (TrigEdgeCombo.Items.Count == 3)
            {
                ((ComboBoxItem)TrigEdgeCombo.Items[0]).Content = type == 1 ? "-Width (low pulse)" : "Rising";
                ((ComboBoxItem)TrigEdgeCombo.Items[1]).Content = type == 1 ? "+Width (high pulse)" : "Falling";
                ((ComboBoxItem)TrigEdgeCombo.Items[2]).Content = type == 1 ? "Either" : "Both";
            }
            PulseTrigPanel.Visibility = type == 1 ? Visibility.Visible : Visibility.Collapsed;
            BandTrigPanel.Visibility = (type == 2 || type == 3 || type == 7 || type == 8)
                ? Visibility.Visible : Visibility.Collapsed;
            bool ranged = PulseCondCombo.SelectedIndex == 2 || PulseCondCombo.SelectedIndex == 3;
            PulseMaxLabel.Visibility = ranged ? Visibility.Visible : Visibility.Collapsed;
            PulseMaxBox.Visibility = ranged ? Visibility.Visible : Visibility.Collapsed;
            WindowEventLabel.Visibility = type == 2 ? Visibility.Visible : Visibility.Collapsed;
            WindowEventCombo.Visibility = type == 2 ? Visibility.Visible : Visibility.Collapsed;
            RuntDirCombo.Visibility = type == 3 ? Visibility.Visible : Visibility.Collapsed;
            GlitchTrigPanel.Visibility = type == 4 ? Visibility.Visible : Visibility.Collapsed;
            TimeoutTrigPanel.Visibility = type == 5 ? Visibility.Visible : Visibility.Collapsed;
            NthTrigPanel.Visibility = type == 6 ? Visibility.Visible : Visibility.Collapsed;
            RiseFallTrigPanel.Visibility = (type == 7 || type == 8) ? Visibility.Visible : Visibility.Collapsed;
            ComboTrigPanel.Visibility = (type == 9 || type == 10) ? Visibility.Visible : Visibility.Collapsed;
            ComboWindowPanel.Visibility = type == 9 ? Visibility.Visible : Visibility.Collapsed;
            ComboEventsPanel.Visibility = type == 10 ? Visibility.Visible : Visibility.Collapsed;
            SetupHoldTrigPanel.Visibility = type == 11 ? Visibility.Visible : Visibility.Collapsed;
            HoldoffTrigPanel.Visibility = (type != 0 && type != 2) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------------------------
        // R171: the shared family factories — ONE mapping from the trigger
        // boxes onto the unified R152-R170 engine, used by BOTH the live
        // acquisition (BuildAdvancedTrigger, arm-time fields) and the
        // .enfcap replay (BuildFileTrigger, raw boxes). The pulse-width
        // conditions map onto Width-rule bounds EXACTLY:
        //   "< t"  -> Outside [t, unbounded)  = width < t  (strict)
        //   "> t"  -> Outside [0, t]          = width > t  (strict)
        //   in range / out of range -> Inside / Outside [min, max]
        // and the chosen edge CLOSES the half-pulse: a rising close ends a
        // LOW pulse (Negative), a falling close ends a HIGH pulse
        // (Positive), Both = Either.
        // ------------------------------------------------------------------
        private static WaveformRule PulseWidthRule(double level, TriggerEdge edge,
            PulseCondition condition, double minSeconds, double maxSeconds)
        {
            WaveformPolarity polarity = edge == TriggerEdge.Rising ? WaveformPolarity.Negative
                : edge == TriggerEdge.Falling ? WaveformPolarity.Positive
                : WaveformPolarity.Either;
            WaveformWidthMode mode;
            double min;
            double max;
            switch (condition)
            {
                case PulseCondition.LessThan:
                    mode = WaveformWidthMode.Outside;
                    min = minSeconds;
                    max = double.MaxValue;
                    break;
                case PulseCondition.GreaterThan:
                    mode = WaveformWidthMode.Outside;
                    min = 0;
                    max = minSeconds;
                    break;
                case PulseCondition.OutOfRange:
                    mode = WaveformWidthMode.Outside;
                    min = minSeconds;
                    max = maxSeconds;
                    break;
                default:
                    mode = WaveformWidthMode.Inside;
                    min = minSeconds;
                    max = maxSeconds;
                    break;
            }
            return new WaveformRule
            {
                Kind = WaveformRuleKind.Width,
                Level = level,
                Polarity = polarity,
                Mode = mode,
                MinSeconds = min,
                MaxSeconds = max
            };
        }

        private static WaveformRule GlitchRule(double level, WaveformPolarity polarity, double maxSeconds)
        {
            return new WaveformRule
            {
                Kind = WaveformRuleKind.Glitch,
                Level = level,
                Polarity = polarity,
                GlitchPolarityEnabled = true,
                MaxSeconds = maxSeconds
            };
        }

        private static WaveformRule TimeoutRule(double level, double minSeconds)
        {
            return new WaveformRule
            {
                Kind = WaveformRuleKind.Timeout,
                Level = level,
                MinSeconds = minSeconds
            };
        }

        private static WaveformRule RuntRule(double low, double high, RuntDirection direction)
        {
            return new WaveformRule
            {
                Kind = WaveformRuleKind.Runt,
                LowLevel = low,
                HighLevel = high,
                Polarity = direction == RuntDirection.Negative
                    ? WaveformPolarity.Negative
                    : WaveformPolarity.Positive
            };
        }

        private static WaveformRule NthEdgeRule(double level, TriggerEdge edge, int nth)
        {
            // R129 (A-13): Both is REAL now (it silently meant Rising):
            // every Schmitt crossing counts toward the Nth.
            return new WaveformRule
            {
                Kind = WaveformRuleKind.NthEdge,
                Level = level,
                Rising = edge != TriggerEdge.Falling,
                BothEdges = edge == TriggerEdge.Both,
                NthEdge = nth
            };
        }

        private static WaveformRule RiseFallTimeRule(bool rise, double low, double high,
            double minSeconds, double maxSeconds)
        {
            return new WaveformRule
            {
                Kind = rise ? WaveformRuleKind.RiseTime : WaveformRuleKind.FallTime,
                LowLevel = low,
                HighLevel = high,
                MinSeconds = minSeconds,
                MaxSeconds = maxSeconds,
                Mode = WaveformWidthMode.Inside
            };
        }

        private static WaveformRule EdgeRule(double level, bool rising)
        {
            return new WaveformRule
            {
                Kind = WaveformRuleKind.Edge,
                Level = level,
                Rising = rising
            };
        }

        /// <summary>Build the stateful trigger for the current settings
        /// (non-edge types). Every family but Window rides the unified
        /// R152-R170 engine; Window keeps its stage-4.3 band engine until
        /// the unified engine grows a band kind.</summary>
        private IStreamTrigger BuildAdvancedTrigger(double sampleRateHz, double rawLevel)
        {
            _setupHoldFeed = null;   // R282at-B24: only case 11 leaves it non-null
            switch (_trigType)
            {
                case 1:
                    return new WaveformRuleStream(PulseWidthRule(rawLevel, _trigEdge,
                        _pulseCondition, _pulseMin, _pulseMax), sampleRateHz, _holdoffSeconds);
                case 2:
                    // Thresholds are in the comparator's display-oriented
                    // raw scale; its input sign is adapted once at the edge.
                    return new WindowTrigger(OrientedLevel(_trigLower), OrientedLevel(_trigUpper),
                        _windowEvent);
                case 3:
                    return new WaveformRuleStream(
                        RuntRule(OrientedLevel(_trigLower), OrientedLevel(_trigUpper), _runtDirection),
                        sampleRateHz, _holdoffSeconds);
                case 4:
                    return new WaveformRuleStream(GlitchRule(rawLevel, _glitchPolarity, _glitchMax),
                        sampleRateHz, _holdoffSeconds);
                case 5:
                    return new WaveformRuleStream(TimeoutRule(rawLevel, _timeoutSeconds),
                        sampleRateHz, _holdoffSeconds);
                case 6:
                    return new WaveformRuleStream(NthEdgeRule(rawLevel,
                        _trigEdge, _nthEdgeCount),
                        sampleRateHz, _holdoffSeconds);
                case 7:
                case 8:
                    return new WaveformRuleStream(RiseFallTimeRule(_trigType == 7,
                        OrientedLevel(_trigLower), OrientedLevel(_trigUpper), _rfMin, _rfMax),
                        sampleRateHz, _holdoffSeconds);
                case 9:
                {
                    IStreamTrigger arm = new WaveformRuleStream(
                        EdgeRule(OrientedLevel(_cmbLevelA), _cmbRisingA), sampleRateHz, 0);
                    IStreamTrigger fire = new WaveformRuleStream(
                        EdgeRule(OrientedLevel(_cmbLevelB), _cmbRisingB), sampleRateHz, 0);
                    return new SequenceTrigger(arm, fire, _cmbWindowSeconds, sampleRateHz, _holdoffSeconds);
                }
                case 10:
                {
                    IStreamTrigger arm = new WaveformRuleStream(
                        EdgeRule(OrientedLevel(_cmbLevelA), _cmbRisingA), sampleRateHz, 0);
                    IStreamTrigger fire = new WaveformRuleStream(
                        EdgeRule(OrientedLevel(_cmbLevelB), _cmbRisingB), sampleRateHz, 0);
                    return new EventCountTrigger(arm, fire, _cmbEvents, sampleRateHz, _holdoffSeconds);
                }
                case 11:
                {
                    // R282at-B24: setup & hold — the trigger channel is the
                    // CLOCK, the data channel rides beside it. The pair
                    // feeding lives in the capture loop (SetData before
                    // every clock sample — SetupHoldFeed's own contract).
                    int dataChannel = _shDataChannel;
                    if (_sources == null || dataChannel < 0 || dataChannel >= _sources.Length
                        || dataChannel == _trigChannel || _sources[dataChannel] == null
                        || dataChannel >= _chanCfg.Length)
                        throw new InvalidOperationException("Setup & hold needs a distinct enabled data channel.");
                    if (_sources[dataChannel].SampleRateHz != sampleRateHz)
                        throw new InvalidOperationException("Setup & hold needs matching channel sample rates.");
                    _setupHoldDataChannel = dataChannel;
                    _setupHoldFeed = new SetupHoldFeed(new SetupHoldTrigger(
                        sampleRateHz, _shSetup, _shHold, rawLevel,
                        _chanCfg[dataChannel].TriggerLevelFromVolts(_shDataLevel), 0, _trigEdge));
                    return _setupHoldFeed;
                }
                default:
                    return null;
            }
        }

        private void ConfigChanged()
        {
            if (_running)
            {
                Stop("Configuration changed \u2014 press Run (or Single) to restart acquisition.");
            }
        }

        private void OnAutoScaleChanged(object sender, RoutedEventArgs e)
        {
            if (ScopeChart == null) return;
            if (_running)
            {
                ApplyGraticule();
            }
            else if (_loadedCapture != null)
            {
                DisplayLoadedCapture();
            }
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            Stop(null);
            ScopeChart.ClearAll();
            ResetDisplayBuffers();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }
            _loadedCapture = null;
            _fileTraceNote = null;
            _zoomTraceNote = null;
            _mathTraceNote = null;
            if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
            _loadedFileName = null;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            RetireFileViewJobs();   // the cleared view owns no file jobs or cached results
            RetireReferenceRead();   // cancel I/O and retire any pending delivery
            _refSamples = null;
            _refIndices = null;
            _refSparseProtected = false;
            _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
            _refSeams = null;
            _refTriggerNote = null;
            _refDisplayNote = null;
            UpdateTraceNotices();
            _refFs = 0;
            _refName = null;
            if (RefButton != null) { RefButton.Content = "Ref…"; RefButton.IsEnabled = true; }
            ShowGoControls(false);
            _lastTriggerStatus = "";
            ConfigHint.Text = "";
            UpdateStatus();
        }

        /// <summary>Stage 3.9: report the running state to the workbench rail.</summary>
        private void ReportWorkbenchBusy()
        {
            Workbench.Current.SetBusy(WorkbenchInstruments.Oscilloscope, _running,
                _running ? "acquiring" : null);
        }

        // R152: the app session's device faults land in the hint —
        // the same line the old per-run board.Error handler wrote.
        private void OnBoardSessionError(object sender, DeviceErrorEventArgs ev)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                ConfigHint.Text = "ENF board error: " + ev.Message;
            }));
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            Enf.OcsFFT.App.Services.BoardSession.Error -= OnBoardSessionError;   // R152: the session outlives this window
            Enf.OcsFFT.App.Services.BoardSession.CalibrationChanged -= OnBoardCalibrationChanged;
            // R282at part B (the stop-path matrix, row 10): the close path
            // does not funnel through Stop() — the drain's retire signal
            // goes out HERE, BEFORE FinalizeRecording, so the worker's
            // in-flight recorder Append can never race the .enfcap header
            // close (bounded: one slice; the recorder's own lock
            // serializes whatever is already inside).
            System.Threading.Interlocked.Increment(ref _drainGeneration);
            _fileZoomPyramidClosed = true;
            RetireFileViewJobs();   // a closed window owns no file jobs or cached results
            _fileZoomPyramid.Dispose();
            RetireReferenceRead();   // a closed window owns no reference read or late delivery
            FinalizeRecording();   // stage 4.7: never lose a recording on close
            StopRunDevice();       // R115: never leak a device on close
            // R8-2 (the audit's close-path item): the close path NEVER
            // blocks the UI on the board's teardown — the old
            // _deviceTeardown.Wait(5000) froze the closing UI up to five
            // seconds on EVERY window close. The teardown chain serializes
            // sessions on its own (a later Run joins the chain — the ticket
            // law; StartTriggered's one-session refusal names a busy
            // board), and R255-b's blind-STOP-before-exit law ("a leftover
            // session must not outlive the app") now lives where it
            // belongs: App.OnExit drains the live-teardown registry,
            // bounded, naming any stuck teardown. The window is already
            // closing — nothing on the UI side needs to wait here.
            //
            // R8-2 (the timers): a closed window owns NOTHING that ticks.
            // The settle/dwell/re-arm trio (+ AUTO's sweep and the single's
            // armed watchdog) used to keep firing on a dead window —
            // rooting it until the next tick and scheduling ghost chains
            // (the dwell tick re-arms the settle timer; the re-arm tick
            // even calls RestartAfterTeardown, safe today only by the
            // _running side-effect ordering below, never by law). The
            // stream/status timers and the DMM logger's tick were already
            // stopped here; these five join them.
            _rearmTimer.Stop();
            _timebaseSettleTimer.Stop();
            _timebaseDwellTimer.Stop();
            _timebaseDwellPending = false;   // the ghost chain's head — no pending rung outlives the window
            if (_autoTimer != null) _autoTimer.Stop();
            if (_singleArmTimer != null) _singleArmTimer.Stop();
            StopDmmLogger();       // R192: never leak the CSV logger on close
            _running = false;
            _stopTriggered = true;
            _streamTimer.Stop();
            _statusTimer.Stop();
            CompositionTarget.Rendering -= OnCompositionFrame;
            ReportWorkbenchBusy();
        }

        // ==================================================================
        // Tolerant parsing (Signal Lab conventions)
        // ==================================================================
        private static double Parse(string text, double fallback, ref string error, string field)
        {
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                // R19/V2 S5-02 (the one numeric gateway for 25+ boxes):
                // double.TryParse happily parses "NaN" and "Infinity", and
                // every downstream range check compares with < or > — both
                // false for NaN — so a NaN level/glitch/timeout/holdoff
                // passed as VALID (a "Single — ARMED" that never fires,
                // with no message). One rejection here fixes the whole
                // family. The A-B window box keeps its own "inf"/"∞"
                // shorthand (checked BEFORE Parse) and its +Inf fallback —
                // a typed "Infinity" there reads as "no window", the same
                // meaning the shorthand already carries.
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    if (error == null) error = "Invalid number for " + field + ": \""
                        + (text ?? "").Trim() + "\" (must be finite).";
                    return fallback;
                }
                return value;
            }
            if (error == null) error = "Invalid number for " + field + ": \"" + (text ?? "").Trim() + "\"";
            return fallback;
        }

        private static int ParseInt(string text, int fallback, int min, int max, ref string error, string field)
        {
            int value;
            if (!int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                || value < min || value > max)
            {
                if (error == null)
                {
                    error = "Invalid " + field + " (whole number " + min.ToString(CultureInfo.InvariantCulture)
                        + ".." + max.ToString(CultureInfo.InvariantCulture) + "): \"" + (text ?? "").Trim() + "\"";
                }
                return fallback;
            }
            return value;
        }

        // ==================================================================
        // R184 (Phase 2 Step 2.1): End-to-End Hardware Calibration Studio
        // ==================================================================

        private bool _calUiUpdating;

        private void OnBoardCalibrationChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(SyncScopeCalibrationUi));
        }

        private void SyncScopeCalibrationUi()
        {
            CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            if (_chanCfg != null)
            {
                for (int c = 0; c < _chanCfg.Length; c++)
                {
                    if (_chanCfg[c] != null)
                        _chanCfg[c].SetCalibrationProvenance(cal.IsCalibrated, cal.ProvenanceSummary);
                }
            }

            if (CalJumpButton != null)
            {
                CalJumpButton.Content = cal.ProvenanceBadge;
                CalJumpButton.ToolTip = (_chanCfg != null && _chanCfg.Length > 0 && _chanCfg[0] != null)
                    ? _chanCfg[0].CalibrationLabel
                    : cal.ProvenanceSummary;
                CalJumpButton.BorderBrush = cal.IsCalibrated
                    ? new SolidColorBrush(Color.FromRgb(46, 204, 113))
                    : (Brush)TryFindResource("Brush.Border");
            }
            if (CalProvenanceText != null) CalProvenanceText.Text = cal.ProvenanceSummary;

            _calUiUpdating = true;
            try
            {
                if (CalNominalVrefBox != null)
                    CalNominalVrefBox.Text = cal.NominalVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture);
                if (CalAutoVrefCheck != null)
                    CalAutoVrefCheck.IsChecked = cal.UseMeasuredVref;
                if (CalVrefReadoutText != null)
                {
                    if (cal.MeasuredVrefVolts >= 1.6 && cal.MeasuredVrefVolts <= 3.8)
                    {
                        double deltaMv = (cal.MeasuredVrefVolts - cal.NominalVrefVolts) * 1000.0;
                        CalVrefReadoutText.Text = "VDDA measured: "
                            + cal.MeasuredVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture)
                            + " V (" + deltaMv.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " mV vs nominal)";
                    }
                    else
                    {
                        CalVrefReadoutText.Text = "VDDA measured: — (click Probe VREFINT or import .enfcal)";
                    }
                }
                RefreshSelectedCalChannelFields(cal);
                DacChannelCal d1 = cal.FindDac(0);
                DacChannelCal d2 = cal.FindDac(1);
                if (d1 != null && CalDac1GainBox != null && CalDac1OffsetBox != null)
                {
                    CalDac1GainBox.Text = d1.GainTrim.ToString("0.00000", CultureInfo.InvariantCulture);
                    CalDac1OffsetBox.Text = d1.OffsetVolts.ToString("0.0000", CultureInfo.InvariantCulture);
                }
                if (d2 != null && CalDac2GainBox != null && CalDac2OffsetBox != null)
                {
                    CalDac2GainBox.Text = d2.GainTrim.ToString("0.00000", CultureInfo.InvariantCulture);
                    CalDac2OffsetBox.Text = d2.OffsetVolts.ToString("0.0000", CultureInfo.InvariantCulture);
                }
            }
            finally
            {
                _calUiUpdating = false;
            }
        }

        private void RefreshSelectedCalChannelFields(CalTable cal)
        {
            int idx = (CalChannelCombo != null && CalChannelCombo.SelectedIndex >= 0) ? CalChannelCombo.SelectedIndex : 0;
            string chId = "CH" + (idx + 1).ToString(CultureInfo.InvariantCulture);
            AdcChannelCal adc = cal.FindAdc(chId) ?? new AdcChannelCal { ChannelId = chId };
            if (CalProbeTrimBox != null)
                CalProbeTrimBox.Text = adc.ProbeTrim.ToString("0.####", CultureInfo.InvariantCulture);
            if (CalAdcTrimSummaryText != null)
            {
                CalAdcTrimSummaryText.Text = chId + ": Gain "
                    + adc.GainTrim.ToString("0.00000", CultureInfo.InvariantCulture)
                    + " · Offset " + (adc.OffsetVolts * 1000.0).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)
                    + " mV · Probe " + adc.ProbeTrim.ToString("0.###", CultureInfo.InvariantCulture) + "x";
            }
        }

        private void OnJumpToCalibration(object sender, RoutedEventArgs e)
        {
            if (OptionsPanel != null && OptionsPanel.Visibility != Visibility.Visible)
                OnToggleOptionsPanel(sender, e);
            SelectOptionsTab(0);
            if (HardwareCalibrationExpander != null)
            {
                HardwareCalibrationExpander.IsExpanded = true;
                HardwareCalibrationExpander.BringIntoView();
            }
        }

        private void OnCalChannelSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_calUiUpdating) return;
            RefreshSelectedCalChannelFields(Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration);
        }

        private void OnCalAutoVrefToggled(object sender, RoutedEventArgs e)
        {
            if (_calUiUpdating) return;
            CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            double nomV;
            if (CalNominalVrefBox != null && double.TryParse(CalNominalVrefBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out nomV)
                && nomV >= 0.5 && nomV <= 10.0)
            {
                cal.NominalVrefVolts = nomV;
            }
            bool wantAuto = CalAutoVrefCheck != null && CalAutoVrefCheck.IsChecked == true;
            if (wantAuto && (cal.MeasuredVrefVolts < 1.6 || cal.MeasuredVrefVolts > 3.8))
            {
                if (CalStudioStatusText != null)
                    CalStudioStatusText.Text = "Click 'Probe VREFINT' first to measure the STM32H743 VDDA rail.";
                _calUiUpdating = true;
                CalAutoVrefCheck.IsChecked = false;
                _calUiUpdating = false;
                return;
            }
            cal.UseMeasuredVref = wantAuto;
            if (wantAuto && cal.SourceKind == CalibrationSourceKind.NominalUncalibrated)
                cal.SourceKind = CalibrationSourceKind.SiliconVrefInt;
            var app = Application.Current as App;
            if (app != null && app.Config != null)
            {
                app.Config.EnfBoard.UseSiliconVrefInt = wantAuto;
                app.Config.EnfBoard.VrefVolts = cal.NominalVrefVolts;
                SaveAppConfigQuiet(app);
            }
            Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(cal);
            ReapplyDacHardwareAsync("Active Vref+ rail set to "
                + cal.EffectiveVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture) + " V.");
        }

        private bool _pa4CalRefRunning;
        private bool _expertIndependentAdcTimers;
        private bool _pacingUiUpdating;

        private void SetCalStudioStatus(string message, int tone)
        {
            if (CalStudioStatusText != null)
            {
                CalStudioStatusText.Text = message ?? "";
                if (tone == 1)
                    CalStudioStatusText.Foreground = new SolidColorBrush(Color.FromRgb(46, 204, 113));
                else if (tone == 2)
                    CalStudioStatusText.Foreground = new SolidColorBrush(Color.FromRgb(243, 156, 18));
                else
                    CalStudioStatusText.Foreground = (Brush)TryFindResource("Brush.Text");
            }
            if (CalStudioStatusBorder != null)
            {
                if (tone == 1)
                    CalStudioStatusBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(46, 204, 113));
                else if (tone == 2)
                    CalStudioStatusBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(243, 156, 18));
                else
                    CalStudioStatusBorder.BorderBrush = (Brush)TryFindResource("Brush.Border");
            }
        }

        private void ReapplyDacHardwareAsync(string baseStatus)
        {
            SetCalStudioStatus(baseStatus, 1);
            ThreadPool.QueueUserWorkItem(delegate
            {
                int repushed = 0;
                string err = null;
                try
                {
                    repushed = Enf.OcsFFT.App.Services.BoardSession.ReapplyActiveDacTrims();
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }
                if (repushed > 0 || err != null)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (err != null)
                        {
                            SetCalStudioStatus(baseStatus + " (DAC re-push warning: " + err + ")", 2);
                        }
                        else
                        {
                            SetCalStudioStatus(baseStatus + " · Live re-pushed to "
                                + repushed.ToString(CultureInfo.InvariantCulture)
                                + " active hardware DAC channel(s)!", 1);
                        }
                    }));
                }
            });
        }

        private void OnProbeSiliconVref(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            EnfBoardSettings link = (app != null && app.Config != null) ? app.Config.EnfBoard.Clone() : new EnfBoardSettings();
            double beforeVref = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration.EffectiveVrefVolts;
            if (CalProbeVrefButton != null) CalProbeVrefButton.IsEnabled = false;
            SetCalStudioStatus("Querying STM32H743 internal VREFINT (ADC3_INP19 · 0x1FF1E860)…", 0);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    double measuredV = Enf.OcsFFT.App.Services.BoardSession.ProbeSiliconVref(link);
                    int repushed = 0;
                    if (measuredV >= 1.6 && measuredV <= 3.8)
                    {
                        CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                        cal.MeasuredVrefVolts = measuredV;
                        cal.UseMeasuredVref = true;
                        if (cal.SourceKind == CalibrationSourceKind.NominalUncalibrated)
                            cal.SourceKind = CalibrationSourceKind.SiliconVrefInt;
                        cal.CalibratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                        Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(cal);
                        try { repushed = Enf.OcsFFT.App.Services.BoardSession.ReapplyActiveDacTrims(); } catch { }
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (CalProbeVrefButton != null) CalProbeVrefButton.IsEnabled = true;
                        if (measuredV < 1.6 || measuredV > 3.8)
                        {
                            SetCalStudioStatus("Connected firmware returned 0 V for VREFINT (tag 0x48) — flash R185 firmware or calibrate via DMM.", 2);
                            return;
                        }
                        double deltaMv = (measuredV - beforeVref) * 1000.0;
                        string tail = repushed > 0
                            ? (" · Re-pushed " + repushed.ToString(CultureInfo.InvariantCulture) + " active DAC(s).")
                            : "";
                        SetCalStudioStatus("Silicon VREFINT locked: VDDA = "
                            + measuredV.ToString("0.0000", CultureInfo.InvariantCulture)
                            + " V (" + deltaMv.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                            + " mV vs previous " + beforeVref.ToString("0.0000", CultureInfo.InvariantCulture) + " V)" + tail, 1);
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (CalProbeVrefButton != null) CalProbeVrefButton.IsEnabled = true;
                        SetCalStudioStatus("VREFINT probe failed: " + ex.Message, 2);
                    }));
                }
            });
        }

        private bool TrySampleRawPinVoltsForCal(out double rawPinVolts, out string channelId, out string error)
        {
            rawPinVolts = 0.0;
            int idx = (CalChannelCombo != null && CalChannelCombo.SelectedIndex >= 0) ? CalChannelCombo.SelectedIndex : 0;
            if (idx > 2) idx = 0;
            channelId = "CH" + (idx + 1).ToString(CultureInfo.InvariantCulture);
            if (!_running)
            {
                error = "Live calibration needs a running acquisition; stopped or retained windows cannot prove current settings. Enter the measurement manually.";
                return false;
            }
            ScopeChannel channel = _chanCfg != null && idx < _chanCfg.Length ? _chanCfg[idx] : null;
            if (channel == null)
            {
                error = "Channel front-end settings are unavailable; cannot infer raw calibration samples.";
                return false;
            }
            long observation = channel.BeginFrontEndObservation();
            BumpMeterWindow();
            double t0, span;
            double[] win = MeterWindowCached(idx, out t0, out span);
            if (win == null || win.Length == 0)
            {
                error = "No live samples on " + channelId + " — start acquisition first (or enter voltage manually).";
                return false;
            }
            double sum = 0.0;
            for (int i = 0; i < win.Length; i++) sum += win[i];
            double meanCond = sum / win.Length;
            ChannelFrontEndState observed;
            if (double.IsNaN(meanCond) || double.IsInfinity(meanCond)
                || !channel.TryCompleteFrontEndObservation(observation, out observed))
            {
                error = "Live calibration samples are non-finite or the channel changed during sampling. Reacquire and retry.";
                return false;
            }
            if (observed.Coupling != ChannelCoupling.DC || observed.BwLimit)
            {
                error = "Live calibration sampling needs DC coupling and BW limit off; AC/GND/BW output has no static raw inverse. Reacquire after changing the channel.";
                return false;
            }
            double k = observed.Probe * observed.Scale;
            double afterAdcCal = ((observed.Invert ? -meanCond : meanCond) - observed.Offset) / k;
            if (double.IsNaN(afterAdcCal) || double.IsInfinity(afterAdcCal) || double.IsInfinity(k) || k <= 0)
            {
                error = "Channel scale or live calibration mean is not representable; cannot infer raw calibration samples.";
                return false;
            }
            CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            AdcChannelCal prev = cal.FindAdc(channelId);
            if (prev != null && !prev.IsIdentity && prev.ProbeTrim != 0.0 && prev.GainTrim != 0.0)
                rawPinVolts = ((afterAdcCal / prev.ProbeTrim) - prev.OffsetVolts) / prev.GainTrim;
            else
                rawPinVolts = afterAdcCal;
            if (double.IsNaN(rawPinVolts) || double.IsInfinity(rawPinVolts))
            {
                rawPinVolts = 0.0;
                error = "The inverse ADC calibration is not representable; cannot infer raw calibration samples.";
                return false;
            }
            error = null;
            return true;
        }

        private void OnReadCalLowLive(object sender, RoutedEventArgs e)
        {
            double rawV;
            string chId, err;
            if (!TrySampleRawPinVoltsForCal(out rawV, out chId, out err))
            {
                SetCalStudioStatus(err, 2);
                return;
            }
            if (CalMeasLowBox != null) CalMeasLowBox.Text = rawV.ToString("0.00000", CultureInfo.InvariantCulture);
            SetCalStudioStatus(chId + " Low point sampled: " + rawV.ToString("0.00000", CultureInfo.InvariantCulture)
                + " V. Window history is unverified; reacquire after setting changes and verify independently. Enter DMM Low V on right.", 2);
        }

        private void OnReadCalHighLive(object sender, RoutedEventArgs e)
        {
            double rawV;
            string chId, err;
            if (!TrySampleRawPinVoltsForCal(out rawV, out chId, out err))
            {
                SetCalStudioStatus(err, 2);
                return;
            }
            if (CalMeasHighBox != null) CalMeasHighBox.Text = rawV.ToString("0.00000", CultureInfo.InvariantCulture);
            SetCalStudioStatus(chId + " High point sampled: " + rawV.ToString("0.00000", CultureInfo.InvariantCulture)
                + " V. Window history is unverified; reacquire after setting changes and verify independently. Enter DMM High V on right.", 2);
        }

        private void OnSolveApplyChannelCal(object sender, RoutedEventArgs e)
        {
            try
            {
                int idx = (CalChannelCombo != null && CalChannelCombo.SelectedIndex >= 0) ? CalChannelCombo.SelectedIndex : 0;
                string chId = "CH" + (idx + 1).ToString(CultureInfo.InvariantCulture);
                double mLow = double.Parse(CalMeasLowBox.Text.Trim(), CultureInfo.InvariantCulture);
                double dLow = double.Parse(CalDmmLowBox.Text.Trim(), CultureInfo.InvariantCulture);
                double mHigh = double.Parse(CalMeasHighBox.Text.Trim(), CultureInfo.InvariantCulture);
                double dHigh = double.Parse(CalDmmHighBox.Text.Trim(), CultureInfo.InvariantCulture);
                double probeTrim = double.Parse(CalProbeTrimBox.Text.Trim(), CultureInfo.InvariantCulture);

                AdcChannelCal solved = AdcChannelCal.SolveTwoPoint(chId, mLow, dLow, mHigh, dHigh, probeTrim);
                CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                double nomV;
                if (CalNominalVrefBox != null && double.TryParse(CalNominalVrefBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out nomV)
                    && nomV >= 0.5 && nomV <= 10.0)
                {
                    cal.NominalVrefVolts = nomV;
                }
                cal.UpsertAdc(solved);
                cal.SourceKind = CalibrationSourceKind.BenchTwoPoint;
                cal.CalibratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(cal);
                SetCalStudioStatus("Applied 2-point calibration on " + chId
                    + " (Gain=" + solved.GainTrim.ToString("0.00000", CultureInfo.InvariantCulture)
                    + ", Offset=" + (solved.OffsetVolts * 1000.0).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " mV).", 1);
            }
            catch (Exception ex)
            {
                SetCalStudioStatus("2-point calibration refused: " + ex.Message, 2);
            }
        }

        private void OnDrivePa4CalRef(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            EnfBoardSettings link = (app != null && app.Config != null) ? app.Config.EnfBoard.Clone() : new EnfBoardSettings();
            bool wantStop = _pa4CalRefRunning;
            if (CalDrivePa4Button != null) CalDrivePa4Button.IsEnabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Enf.OcsFFT.Transport.EnfDevice dev = Enf.OcsFFT.App.Services.BoardSession.Device
                        ?? Enf.OcsFFT.App.Services.BoardSession.EnsureOpen(link);
                    if (wantStop)
                    {
                        dev.SetDacStop(0);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _pa4CalRefRunning = false;
                            if (CalDrivePa4Button != null)
                            {
                                CalDrivePa4Button.IsEnabled = true;
                                CalDrivePa4Button.Content = "Drive PA4 Ref (1 kHz)";
                            }
                            SetCalStudioStatus("Stopped PA4 (DAC1) calibration reference output.", 0);
                        }));
                        return;
                    }

                    CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                    double vref = cal.EffectiveVrefVolts;
                    const int nPts = 240;
                    const double refHz = 1000.0;
                    var targetV = new double[nPts];
                    for (int i = 0; i < nPts; i++)
                    {
                        targetV[i] = 1.65 + 1.00 * Math.Sin(2.0 * Math.PI * i / nPts);
                    }
                    double[] compV = cal.CompensateDacTable(0, targetV);
                    var codes = new ushort[nPts];
                    for (int i = 0; i < nPts; i++)
                    {
                        double norm = compV[i] / vref;
                        if (norm < 0.0) norm = 0.0;
                        else if (norm > 1.0) norm = 1.0;
                        codes[i] = (ushort)Math.Round(norm * 4095.0);
                    }
                    DacClock.DacClockPlan plan = DacClock.Solve(240000000.0, refHz, nPts, 1);
                    dev.SetDacWaveform(0, codes, plan.Psc, plan.Arr, refHz);

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _pa4CalRefRunning = true;
                        if (CalDrivePa4Button != null)
                        {
                            CalDrivePa4Button.IsEnabled = true;
                            CalDrivePa4Button.Content = "Stop PA4 Ref";
                        }
                        Enf.OcsFFT.App.Services.ScopeTapHub.ReportAwgLive(0, plan.Fout, plan.Path == "exact");
                        SetCalStudioStatus("PA4 reference commanded: target 1 kHz / 2 Vpp, timing plan "
                            + plan.Fout.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz. Output and physical voltage unverified; jumper PA4 -> PA3 (CH1) to inspect.", 2);
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (CalDrivePa4Button != null) CalDrivePa4Button.IsEnabled = true;
                        SetCalStudioStatus("PA4 Ref output failed: " + ex.Message, 2);
                    }));
                }
            });
        }

        // These checks reject known-inapplicable windows. They do not prove
        // the rolling samples' history, ADC trim epoch, wiring or DAC output.
        private bool TryAutoTrimPa4Preconditions(out string reason)
        {
            reason = null;
            if (!_running || !_pa4CalRefRunning)
                reason = "Start a rolling CH1 acquisition and command the PA4 reference first; no trim applied.";
            else if (_triggerMode || _acquireMode != AcquireMode.Sample
                || _deepWindow == null || _deepWindow.Length == 0
                || (_deepWindow[0] != null && _deepWindow[0].Length > 0))
                reason = "Auto-trim requires a rolling Sample-mode window, not a retained/deep or processed acquisition; no trim applied.";
            else if (_runDevice == null || _sources == null || _sources.Length == 0 || _sources[0] == null)
                reason = "Auto-trim requires the live board CH1 source; no trim applied.";
            else if (_runDevice.State != DeviceState.Streaming)
                reason = "The acquisition device is not streaming; no trim applied.";
            else if (_chanCfg == null || _chanCfg.Length == 0 || _chanCfg[0] == null)
                reason = "CH1 front-end settings are unavailable; no trim applied.";
            else if (double.IsNaN(_activeSampleRate) || double.IsInfinity(_activeSampleRate) || _activeSampleRate < 20000.0)
                reason = "For the 1 kHz reference use a sample rate of at least 20 kS/s; no trim applied.";
            else
            {
                DeviceStreamSource direct = _sources[0] as DeviceStreamSource;
                PumpedSampleSource pumped = _sources[0] as PumpedSampleSource;
                string physicalChannel = direct != null ? direct.ChannelId : pumped != null ? pumped.ChannelId : null;
                bool sameDevice = direct != null ? direct.IsFromDevice(_runDevice)
                    : pumped != null && pumped.IsFromDevice(_runDevice);
                bool timingAnomaly = direct != null
                    ? direct.InvalidRateMetadataFrames > 0 || direct.ObservedRateChanges > 0
                    : pumped != null && (pumped.InvalidRateMetadataFrames > 0 || pumped.ObservedRateChanges > 0);
                bool indexAnomaly = direct != null ? direct.IndexIntegrityAnomaly
                    : pumped != null && pumped.IndexIntegrityAnomaly;
                if (!string.Equals(physicalChannel, "CH1", StringComparison.OrdinalIgnoreCase)
                    || !sameDevice || (pumped != null && pumped.PumpFaulted))
                    reason = "Scope CH1 must be the active, unfaulted source of this board; no trim applied.";
                else if (timingAnomaly)
                    reason = "CH1 rate metadata was invalid or changed during this run; window timing is unverified; no trim applied.";
                else if (indexAnomaly)
                    reason = "CH1 sample index was rejected or its accounting saturated; window continuity is unverified; no trim applied.";
                else
                {
                    long revision = _chanCfg[0].BeginFrontEndObservation();
                    ChannelFrontEndState frontEnd;
                    if (!_chanCfg[0].TryCompleteFrontEndObservation(revision, out frontEnd) || !frontEnd.Passthrough)
                        reason = "Set CH1 to DC, 1X, scale 1, offset 0, BW off and invert off; no trim applied.";
                }
            }
            return reason == null;
        }

        private void OnAutoTrimPa4FromCh1(object sender, RoutedEventArgs e)
        {
            if (CalAutoTrimDacButton != null) CalAutoTrimDacButton.IsEnabled = false;
            bool applied = false;
            bool applyAttempted = false;
            try
            {
                string reason;
                if (!TryAutoTrimPa4Preconditions(out reason))
                {
                    SetCalStudioStatus(reason, 2);
                    return;
                }
                // The cached/ring history can span prior settings and ADC trim
                // epochs. An explicit default-No warning is not provenance.
                if (MessageBox.Show(this,
                    "This estimates PA4 trim using CH1 display samples. Window history and its ADC calibration are unverified; "
                    + "PA4-to-PA3 wiring and the physical reference are not independently verified. "
                    + "This is not a two-point bench calibration. Continue with a tentative correction?",
                    "Unverified PA4 auto-trim", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    SetCalStudioStatus("PA4 auto-trim cancelled; no trim applied.", 2);
                    return;
                }
                // A modal dialog permits the run/source/reference to change.
                if (!TryAutoTrimPa4Preconditions(out reason))
                {
                    SetCalStudioStatus(reason, 2);
                    return;
                }
                IAcquisitionDevice device = _runDevice;
                ISampleSource source = _sources[0];
                ScopeChannel channel = _chanCfg[0];
                long revisionBeforeRead = channel.BeginFrontEndObservation();
                object calibrationToken;
                CalTable cal = Enf.OcsFFT.App.Services.BoardSession.SnapshotCalibration(out calibrationToken);
                BumpMeterWindow();
                double t0, span;
                double[] win = MeterWindowCached(0, out t0, out span);
                ChannelFrontEndState observed;
                if (!TryAutoTrimPa4Preconditions(out reason) || !object.ReferenceEquals(device, _runDevice)
                    || !object.ReferenceEquals(source, _sources[0]) || !object.ReferenceEquals(channel, _chanCfg[0])
                    || !channel.TryCompleteFrontEndObservation(revisionBeforeRead, out observed) || !observed.Passthrough)
                {
                    SetCalStudioStatus("CH1 run, source or front end changed while reading; no trim applied.", 2);
                    return;
                }
                if (win == null || win.Length < 32 || win.Length / _activeSampleRate < 0.004)
                {
                    SetCalStudioStatus("Need a rolling CH1 window covering at least four 1 kHz periods; no trim applied.", 2);
                    return;
                }
                double vMin = double.PositiveInfinity, vMax = double.NegativeInfinity, vSum = 0.0;
                for (int i = 0; i < win.Length; i++)
                {
                    double v = win[i];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                    {
                        SetCalStudioStatus("CH1 window contains non-finite samples; no trim applied.", 2);
                        return;
                    }
                    if (v < vMin) vMin = v;
                    if (v > vMax) vMax = v;
                    vSum += v;
                }
                double measMean = vSum / win.Length;
                double measVpp = vMax - vMin;
                if (double.IsNaN(measMean) || double.IsInfinity(measMean)
                    || double.IsNaN(measVpp) || double.IsInfinity(measVpp)
                    || measVpp < 0.25 || measVpp > 3.6)
                {
                    SetCalStudioStatus("CH1 Vpp/mean is unavailable or out of range; check the PA4 reference and PA4 -> PA3 connection. No trim applied.", 2);
                    return;
                }

                DacChannelCal prevDac = cal.FindDac(0) ?? new DacChannelCal { ChannelIndex = 0, PinName = "PA4" };
                double prevGain = prevDac.GainTrim > 0.0 ? prevDac.GainTrim : 1.0;
                double prevOff = prevDac.OffsetVolts;
                double newGain = prevGain * (measVpp / 2.000);
                double newOff = measMean - (1.650 - prevOff) * (measVpp / 2.000);
                newGain = Math.Max(0.80, Math.Min(1.25, newGain));
                newOff = Math.Max(-0.40, Math.Min(0.40, newOff));

                cal.UpsertDac(new DacChannelCal { ChannelIndex = 0, PinName = "PA4", GainTrim = newGain, OffsetVolts = newOff });
                // Do not relabel this internal estimate as a bench two-point
                // calibration or overwrite the existing table's date.
                // ApplyCalibration can publish the session snapshot before a
                // later device update throws. Once attempted, failure is not
                // proof that the previous table remained unchanged.
                applyAttempted = true;
                if (!Enf.OcsFFT.App.Services.BoardSession.TryApplyCalibrationIfCurrent(cal, calibrationToken, device))
                {
                    applyAttempted = false; // the conditional operation published nothing
                    SetCalStudioStatus("Calibration or the shared board changed during auto-trim; no trim applied.", 2);
                    return;
                }
                applied = true;
                if (CalDac1GainBox != null) CalDac1GainBox.Text = newGain.ToString("0.00000", CultureInfo.InvariantCulture);
                if (CalDac1OffsetBox != null) CalDac1OffsetBox.Text = newOff.ToString("0.0000", CultureInfo.InvariantCulture);
                ReapplyDacHardwareAsync("Tentative PA4 trim from CH1 ("
                    + measVpp.ToString("0.000", CultureInfo.InvariantCulture) + " Vpp / "
                    + measMean.ToString("0.000", CultureInfo.InvariantCulture) + " V, Gain="
                    + newGain.ToString("0.00000", CultureInfo.InvariantCulture) + ", Off="
                    + (newOff * 1000.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                    + " mV). Window history and physical accuracy unverified.");
            }
            catch (Exception ex)
            {
                SetCalStudioStatus(applied ? "PA4 trim was applied, but a subsequent update failed: " + ex.Message
                    : applyAttempted ? "PA4 trim apply failed; calibration may have changed. Inspect it before retrying: " + ex.Message
                    : "PA4 auto-trim refused before apply: " + ex.Message, 2);
            }
            finally
            {
                if (CalAutoTrimDacButton != null) CalAutoTrimDacButton.IsEnabled = true;
            }
        }

        private void OnApplyDacCal(object sender, RoutedEventArgs e)
        {
            try
            {
                double g1 = double.Parse(CalDac1GainBox.Text.Trim(), CultureInfo.InvariantCulture);
                double o1 = double.Parse(CalDac1OffsetBox.Text.Trim(), CultureInfo.InvariantCulture);
                double g2 = double.Parse(CalDac2GainBox.Text.Trim(), CultureInfo.InvariantCulture);
                double o2 = double.Parse(CalDac2OffsetBox.Text.Trim(), CultureInfo.InvariantCulture);

                CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                cal.UpsertDac(new DacChannelCal { ChannelIndex = 0, PinName = "PA4", GainTrim = g1, OffsetVolts = o1 });
                cal.UpsertDac(new DacChannelCal { ChannelIndex = 1, PinName = "PA5", GainTrim = g2, OffsetVolts = o2 });
                if (cal.SourceKind == CalibrationSourceKind.NominalUncalibrated)
                    cal.SourceKind = CalibrationSourceKind.BenchTwoPoint;
                cal.CalibratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(cal);
                ReapplyDacHardwareAsync("Applied DAC trims (PA4 "
                    + g1.ToString("0.0000", CultureInfo.InvariantCulture) + "x/"
                    + (o1 * 1000.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " mV · PA5 "
                    + g2.ToString("0.0000", CultureInfo.InvariantCulture) + "x/"
                    + (o2 * 1000.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " mV)");
            }
            catch (Exception ex)
            {
                SetCalStudioStatus("DAC trim refused: " + ex.Message, 2);
            }
        }

        private void OnImportEnfCal(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Hardware Calibration Certificate (.enfcal)",
                Filter = "ENF Calibration Certificate (*.enfcal)|*.enfcal|JSON Files (*.json)|*.json|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                CalTable loaded = EnfCalFile.Load(dlg.FileName);
                Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(loaded);
                var app = Application.Current as App;
                if (app != null && app.Config != null)
                {
                    app.Config.EnfBoard.CalibrationFilePath = dlg.FileName;
                    SaveAppConfigQuiet(app);
                }
                ReapplyDacHardwareAsync("Imported .enfcal certificate (" + Path.GetFileName(dlg.FileName) + ").");
            }
            catch (Exception ex)
            {
                SetCalStudioStatus("Import .enfcal failed: " + ex.Message, 2);
            }
        }

        private void OnExportEnfCal(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Hardware Calibration Certificate (.enfcal)",
                Filter = "ENF Calibration Certificate (*.enfcal)|*.enfcal|All Files (*.*)|*.*",
                DefaultExt = ".enfcal",
                FileName = "stm32h743_board.enfcal"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                EnfCalFile.Save(dlg.FileName, cal);
                var app = Application.Current as App;
                if (app != null && app.Config != null)
                {
                    app.Config.EnfBoard.CalibrationFilePath = dlg.FileName;
                    SaveAppConfigQuiet(app);
                }
                SetCalStudioStatus("Saved integrity-checked .enfcal certificate: " + Path.GetFileName(dlg.FileName), 1);
            }
            catch (Exception ex)
            {
                SetCalStudioStatus("Export .enfcal failed: " + ex.Message, 2);
            }
        }

        private void OnResetNominalCal(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            if (app != null && app.Config != null)
            {
                app.Config.EnfBoard.CalibrationFilePath = "";
                app.Config.EnfBoard.VrefVolts = CalTable.DefaultNominalVrefVolts;
                SaveAppConfigQuiet(app);
            }
            Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(CalTable.CreateNominal());
            ReapplyDacHardwareAsync("Reset to nominal uncalibrated 3.3000 V.");
        }

        // ---- R185: Expert Silicon Clocking (Shared TIM6_TRGO vs Independent TIM6/TIM8/TIM3) ----

        private void SyncExpertAdcPacingUi()
        {
            _pacingUiUpdating = true;
            try
            {
                if (ExpertAdcPacingExpander != null && _expertIndependentAdcTimers)
                {
                    ExpertAdcPacingExpander.IsExpanded = true;
                }
                if (ExpertAdcPacingUnlockCheck != null)
                {
                    if (_expertIndependentAdcTimers) ExpertAdcPacingUnlockCheck.IsChecked = true;
                }
                bool unlocked = (ExpertAdcPacingUnlockCheck != null && ExpertAdcPacingUnlockCheck.IsChecked == true)
                    || _expertIndependentAdcTimers;
                if (ExpertAdcPacingCombo != null)
                {
                    ExpertAdcPacingCombo.IsEnabled = unlocked;
                    ExpertAdcPacingCombo.SelectedIndex = _expertIndependentAdcTimers ? 1 : 0;
                }
                if (ExpertAdcPacingStatusText != null)
                {
                    ExpertAdcPacingStatusText.Text = _expertIndependentAdcTimers
                        ? "ACTIVE [EXPERT OVERRIDE]: Independent Per-ADC Timers (ADC1=TIM6 · ADC2=TIM8 · ADC3=TIM3). TIM8 & TIM3 claimed by ADC engines; applies on next Run."
                        : "ACTIVE [DEFAULT]: Synchronous Shared TIM6_TRGO across ADC1..ADC3 (0.0 ns inter-channel skew · TIM8 & TIM3 unclocked; PB4/PI2/PC6 free).";
                    ExpertAdcPacingStatusText.Foreground = _expertIndependentAdcTimers
                        ? new SolidColorBrush(Color.FromRgb(243, 156, 18))
                        : new SolidColorBrush(Color.FromRgb(46, 204, 113));
                }
            }
            finally
            {
                _pacingUiUpdating = false;
            }
        }

        private void OnExpertAdcPacingUnlockClicked(object sender, RoutedEventArgs e)
        {
            if (_pacingUiUpdating) return;
            bool unlocked = ExpertAdcPacingUnlockCheck != null && ExpertAdcPacingUnlockCheck.IsChecked == true;
            if (!unlocked && _expertIndependentAdcTimers)
            {
                _expertIndependentAdcTimers = false;
                PersistAdcPacingSetting(false);
            }
            SyncExpertAdcPacingUi();
        }

        private void OnExpertAdcPacingChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pacingUiUpdating || ExpertAdcPacingCombo == null) return;
            bool indep = ExpertAdcPacingCombo.SelectedIndex == 1;
            _expertIndependentAdcTimers = indep;
            PersistAdcPacingSetting(indep);
            SyncExpertAdcPacingUi();
        }

        private void PersistAdcPacingSetting(bool independentTimers)
        {
            Enf.OcsFFT.App.Services.BoardSession.SetIndependentAdcTimers(independentTimers);
            var app = Application.Current as App;
            if (app != null && app.Config != null)
            {
                app.Config.EnfBoard.IndependentAdcTimers = independentTimers;
                SaveAppConfigQuiet(app);
            }
        }

        private static void SaveAppConfigQuiet(App app)
        {
            try
            {
                if (app != null && app.Store != null && app.Config != null)
                    app.Store.Save(app.Config);
            }
            catch (Exception) { }
        }
    }
}
