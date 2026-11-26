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
using System.Globalization;
using System.Threading;   // R282at A2: Interlocked/Volatile (the counters law)
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Ui;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Streams;   // R682 (F1): LiveEnvelopeIndex / LeiRawRanges
using Enf.OcsFFT.Charting;   // R251l: ChartingBoot.FrameCap (the frame cap law)
using SciChart.Charting;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Visuals.PointMarkers;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.Events;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleLineChart : UserControl, IZoomableChart, IVerticalPanChart
    {
        private readonly FastLineRenderableSeries[] _lines;
        private readonly long[] _streamPosition;
        // Only the bounded file-gap trace overrides rendering policy. Save
        // the actual per-line settings and restore them before any other
        // static, parametric, stream or clear operation owns the line.
        private readonly bool[] _captureTraceMode = new bool[LineCount];
        private readonly SciChart.Data.Numerics.ResamplingMode[] _captureTraceSavedResampling =
            new SciChart.Data.Numerics.ResamplingMode[LineCount];
        private readonly LineDrawMode[] _captureTraceSavedNaNMode = new LineDrawMode[LineCount];

        // R214 (perf wave 1): the streaming X grid, reused per line. Every
        // tick used to allocate a fresh double[count]; at scope/lab tick
        // rates that is a steady MB/s of pure garbage. Safe because (a) all
        // AppendStream callers run on the UI thread (the windows stream
        // from DispatcherTimer ticks), (b) XyDataSeries.Append COPIES into
        // its FIFO, and (c) the mirror/overview path takes scalars, never
        // the array.
        // R215a (ENF's machine catch: "X and Y values should have the same
        // number of values"): the buffer must be EXACTLY the chunk length —
        // SciChart's Append(x[], y[]) refuses mismatched counts, and a
        // grow-only buffer kept the old size on the clamped FINAL tick of a
        // timed run (480 vs 2048). The policy is exact-length-or-reallocate:
        // the steady state (same chunk size every tick) still never
        // allocates; only a size CHANGE (the last timed tick, a finite
        // source's tail) pays one fresh array.
        private readonly double[][] _streamScratchX = new double[LineCount][];
        private readonly double[][] _windowX = new double[LineCount][];   // R282y: the redraw-window scratch
        private readonly double[][] _windowY = new double[LineCount][];
        private bool _streaming;
        // R282at A2: the per-line leaf gates (initialized in the ctor —
        // every mirror writer and every mirror reader meets them)
        private readonly object[] _mirrorGates = new object[LineCount];

        // ---- R682 (F1): the LIVE ENVELOPE INDEX, wired -------------------
        // LiveEnvelopeIndex passed 25/0 inside its own package for two
        // rounds and never entered the product, so the render-cost law it
        // was written for was never actually paid. The writer hooks W1..W9
        // of LEI_Integration_Spec.md are below, each at its named site.
        //
        // THE ROLLOUT IS DELIBERATELY TIMID. Shadow is the default: the
        // index is maintained and QUERIED, its buckets are compared against
        // the legacy fold's, and the LEGACY RESULT IS ALWAYS THE ONE DRAWN.
        // A shadow run therefore costs more than legacy and can never
        // change a pixel -- which is the point. The first disagreement
        // trips the index off for the rest of the run and is counted, so a
        // soak answers the only question that matters before LEI may draw:
        // does it ever differ?
        //
        // ---- R683: THAT LATER ROUND IS THIS ONE -------------------------
        // The shadow's question has an answer, so the index may now draw --
        // and never before it has earned it IN THIS SESSION. (R687 made
        // that the default; OCSFFT_LEI=shadow restores this round's
        // behaviour.) LeiModeDraw does not switch the fold on at startup; it
        // runs the ordinary shadow until the index has agreed
        // LeiProvingFrames consecutive times on this run's own data, and
        // only then stops folding per sample.
        //
        // Why self-proving rather than a flag that trusts yesterday's soak:
        // a mismatch is a property of the DATA, not of the build. A rate
        // change, an epoch seam, a window the previous soak never visited
        // -- any of those could be the first disagreement, and a flag set
        // from a bench that never saw them would draw from an index nobody
        // checked against this signal. The proving phase costs the shadow's
        // double fold for about two seconds of frames and then stops.
        //
        // Nothing about the fallback changes: a refusal falls to the legacy
        // loop for that frame, a mismatch trips the index off for the whole
        // run, and the legacy fold is still the only thing that draws when
        // either happens. The drawn pixels are therefore either the legacy
        // fold's or a fold already proved bit-identical to it -- never a
        // third answer.
        private readonly LiveEnvelopeIndex[] _lei = new LiveEnvelopeIndex[LineCount];
        private LiveEnvelopeIndex Lei(int line)
        {
            return _lei[line] ?? (_lei[line] = new LiveEnvelopeIndex());
        }
        private readonly LeiRawRanges[] _leiRaw = new LeiRawRanges[LineCount];
        private readonly double[][] _leiShadowMin = new double[LineCount][];
        private readonly double[][] _leiShadowMax = new double[LineCount][];
        private readonly bool[][] _leiShadowHas = new bool[LineCount][];
        // OCSFFT_LEI=off kills the index outright (the escape hatch: a
        // field build that must not pay the shadow's cost, or a bisect
        // that needs the index out of the picture).
        //
        // ---- R687: DRAW IS NOW THE DEFAULT -----------------------------
        // R682 wrote "there is no value that makes it DRAW this round --
        // that switch arrives with the bench that earns it", and R683 then
        // added the switch while leaving shadow as the default. The effect
        // was that a default build paid the index's upkeep and the
        // shadow's sampled double fold and drew from the legacy loop
        // regardless: strictly more work than before the index existed,
        // for no benefit. An optimisation nobody runs is not an
        // optimisation, and leaving it opt-in forever is the one outcome
        // the shadow was never meant to produce.
        //
        // The bench R682 asked for is not what makes this safe, and R683
        // already said why: a mismatch is a property of the DATA, not of
        // the build, so a soak on yesterday's signal proves nothing about
        // today's. What makes it safe is that the gate is per-session and
        // self-proving, and NONE of that changes here --
        //   * the index still starts every run in the shadow and must
        //     agree LeiProvingFrames (120) consecutive times on this run's
        //     own samples before it may draw a single pixel;
        //   * the first disagreement still trips it off for the whole run;
        //   * a per-frame refusal still falls back to the legacy loop.
        // Flipping the default changes WHO RUNS THE PROOF -- everyone,
        // instead of whoever set a variable -- not what is required to
        // pass it. The drawn pixels are still either the legacy fold's or
        // a fold already proved bit-identical to it on this very data.
        //
        // Both earlier behaviours stay reachable BY NAME: "off" as before,
        // and "shadow" for the R682/R683 default, so a bisect or a field
        // build can still ask for compare-but-never-draw.
        private static readonly int LeiModeDefault =
            string.Equals(Environment.GetEnvironmentVariable("OCSFFT_LEI"), "off",
                StringComparison.OrdinalIgnoreCase) ? LeiModeOff
            : string.Equals(Environment.GetEnvironmentVariable("OCSFFT_LEI"), "shadow",
                StringComparison.OrdinalIgnoreCase) ? LeiModeShadow
            : LeiModeDraw;
        private int _leiMode = LeiModeDefault;
        // volatile: the render thread trips it, the ingest thread reads
        // it at every append -- a cached false would keep feeding an index
        // already known to be wrong.
        private volatile bool _leiTripped;
        private long _leiFrames, _leiHits, _leiFallbacks, _leiMismatch;

        // ---- R682e (F1): pacing, and the A/B the row actually asked for -
        // The shadow as R682 shipped it ran on EVERY eligible frame, which
        // is the opposite of pacing: the chart paid for two folds at frame
        // rate forever, and the row's own words ask for pacing and for a
        // measurement of real performance.
        //
        // Pacing is not a fixed divisor. While the index is UNPROVEN every
        // frame must be compared -- a shadow that samples one frame in
        // sixty can miss the disagreement it exists to find. Once it has
        // agreed on LeiProvingFrames consecutive frames with no trip, the
        // question changes from "is it ever wrong" to "is it still right",
        // and that is answered by sampling. So: full rate until proven,
        // then one frame in LeiPacedInterval.
        //
        // Both numbers are stated, not tuned: the proving count is the
        // number of frames a two-second soak at sixty hertz delivers, and
        // the paced interval is one second at the same rate. A shadow that
        // speaks once a second costs about 1.7% of a frame budget it used
        // to cost 100% of.
        internal const int LeiProvingFrames = 120;
        internal const int LeiPacedInterval = 60;
        private long _leiSkipped;      // eligible frames the pacer declined
        private long _leiPaceTick;     // ticks since the last compared frame
        // Nanoseconds, summed over compared frames, for the two folds over
        // the IDENTICAL window. Sums rather than averages: an average
        // cannot be combined across lines, and the census divides.
        private long _leiNsIndex, _leiNsLegacy, _leiTimedFrames;

        internal const int LeiModeOff = 0;
        /// <summary>Maintain and query the index, compare it against the
        /// legacy fold, and NEVER draw from it. The R682/R683 default;
        /// since R687 it must be asked for by name
        /// (<c>OCSFFT_LEI=shadow</c>).</summary>
        internal const int LeiModeShadow = 1;
        /// <summary>R683: fold from the index instead of per sample, once
        /// it has proved itself on this run. Until then it behaves exactly
        /// as <see cref="LeiModeShadow"/>. R687: the default.</summary>
        internal const int LeiModeDraw = 2;
        // R683: frames the index actually drew, and frames it was asked to
        // draw and refused (window edges it could not answer for). Separate
        // from _leiFallbacks, which counts refusals during PROVING.
        private long _leiDrawn, _leiDrawRefused;

        /// <summary>R682: the window below which the index is not worth
        /// querying -- the straddler work it hands back to the legacy loop
        /// would dominate. The spec's second term keeps that work at or
        /// under about a quarter of the window.</summary>
        private const double LeiMinWindowSamples = 262144.0;

        // R282at-B48 (the payload arm + the non-finite witness). SinkDrop
        // rides OCSFFT_CHART_SINK=drop: the WHOLE path runs at FULL rate
        // (snapshot, fold, Clear+Append+SuspendUpdates, the transitions) but
        // the series handoff carries a 2-point stub — the slow arm already
        // proved rate-independence (2 ingests/s died at the identical
        // coreclr instruction), so this arm separates the PAYLOAD (the large
        // arrays feeding SciChart's native resampler) from the CALL CHURN.
        private static readonly bool SinkDrop =
            string.Equals(Environment.GetEnvironmentVariable("OCSFFT_CHART_SINK"), "drop", StringComparison.OrdinalIgnoreCase);
        private static bool _nonFiniteWitnessNamed;

        // GPT-F13 (the report's point-cap item): budget:N was not a final
        // point cap — the arm clamped the fold's BUCKETS while the log
        // said "pts/line" (the min/max envelope sends TWO points per
        // bucket, so budget:2048 handed SciChart up to 4096 points), and
        // the static/file/trigger/X-Y/heal handoffs rode
        // ScopeMaxPointsPerRender with NO cap at all (up to 2,000,000
        // points per Append). THE LAW: MaxAppendPoints — the maximum
        // POINTS handed to a series in ONE Append, enforced at the Append
        // boundary itself (the ONE wrapper every handoff passes); the
        // envelope's bucket ceiling is floor(cap/2); a cap below the
        // envelope's 4-point floor is REFUSED at parse (never a vague
        // clamp). The unit migration is honest: the pre-F13 arm counted
        // buckets, so its budget:4096 is this arm's budget:8192.
        private static readonly int MaxAppendPoints =
            Enf.OcsFFT.Core.Streams.AppendPointCap.Parse(
                Environment.GetEnvironmentVariable("OCSFFT_CHART_SINK") ?? string.Empty);

        /// <summary>S9-01 (the V2 audit's heal item): the heal is the ONE
        /// handoff with a DEFAULT ceiling. It fires exactly when a series
        /// sits SICK — the state the SciChart payload report lived in —
        /// so an unarmed environment must not hand it whole mirror
        /// epochs (up to MirrorMaxCapacity = 4M points, ~2 MB/event of
        /// LOH on the UI thread; the render window's own payload ceiling
        /// is 8192). The default matches that ceiling; an armed
        /// budget:N governs when present (the bench's own knob, even
        /// looser). The fold keeps every extremum — the healed trace is
        /// visually the same trace.</summary>
        private const int DefaultHealCapPoints = 8192;
        // the one-shot witness per handoff class (rolling/static/parametric/
        // heal/legacy): a clamped handoff is NAMED, never silent — the
        // bench reads the requested cap against what actually landed
        private static readonly object _capWitnessGate = new object();
        private static readonly HashSet<string> _capWitnesses = new HashSet<string>();

        /// <summary>GPT-F13: THE APPEND BOUNDARY — the ONE place this
        /// chart hands points to a SciChart series. Every path (the
        /// rolling window fold, the static/file/trigger rewrites, the X-Y
        /// parametric pairs, the mirror heal, the legacy append) routes
        /// through here. When the budget arm is OFF (or the payload fits)
        /// the handoff is EXACT — the wrapper is identity, today's
        /// behavior untouched. When the arm is armed and the payload
        /// exceeds the cap: a SORTED handoff is re-folded min/max (the
        /// envelope of an envelope preserves every extremum — the R71
        /// canon) and an UNSORTED one (X-Y: the x is a measurement) is
        /// stride-sampled with its pairs in lockstep. The fold math lives
        /// in Core (AppendPointCap) where the self-tests can reach
        /// it.</summary>
        private static void AppendCapped(XyDataSeries<double, double> series,
            double[] x, double[] y, bool unsorted, string mode)
        {
            int cap = MaxAppendPoints;
            if (cap > 0 && x != null && x.Length > cap)
            {
                double[] fx;
                double[] fy;
                if (unsorted)
                {
                    Enf.OcsFFT.Core.Streams.AppendPointCap.StrideSample(x, y, cap, out fx, out fy);
                }
                else
                {
                    Enf.OcsFFT.Core.Streams.AppendPointCap.FoldEnvelope(x, y, cap, out fx, out fy);
                }
                lock (_capWitnessGate)
                {
                    if (!_capWitnesses.Contains(mode))
                    {
                        _capWitnesses.Add(mode);
                        Core.Log.Info("GPT-F13 append cap (" + mode + "): the handoff exceeded the budget — requested cap="
                            + cap.ToString(CultureInfo.InvariantCulture) + " pts, actual="
                            + x.Length.ToString(CultureInfo.InvariantCulture) + " pts, handed="
                            + fx.Length.ToString(CultureInfo.InvariantCulture)
                            + " pts (the min/max re-fold keeps every extremum visible; the X-Y path stride-samples its pairs).");
                    }
                }
                x = fx;
                y = fy;
            }
            series.Append(x, y);   // the ONE handoff (R4-3's exact-length law rides the wrapper's own arrays)
        }


        /// <summary>
        /// Lines 0..3 = the analog channels (CH1..CH4); line 4 = the reference (dashed); line 5 = math (R104).
        /// reference waveform overlay (stage 4.9).
        /// </summary>
        // R104: 0..3 = CH1..CH4, 4 = reference, 5 = math;
        // R123b: 6 = the waveform-mask envelope (never a channel trace —
        // the first mask round put it on lines 2/3 = CH3/CH4).
        public const int LineCount = 7;

        public SimpleLineChart()
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();
            // R104b: Line5 INCLUDED — R104 raised LineCount to 6 but left
            // this array at 5 elements: every LineCount-bounded loop
            // (ClearAll per Run, the 4 Hz overview) indexed _lines[5] and
            // threw (catch #11 — the user's 'Run errors heavily' report).
            _lines = new[] { Line0, Line1, Line2, Line3, Line4, Line5, Line6 };
            _streamPosition = new long[LineCount];
            // R282at A2 (the mirror gate law, agent 2 §3): per-instance,
            // per-line LEAF gates — never static (fifteen-odd windows host
            // this chart; only the scope's drain becomes a second writer).
            // The writer (the drain's FeedStreamMirror) holds a line's gate
            // for one slice's append (tens of us); the render takes its
            // snapshot under the same gate and folds outside. Every take is
            // a leaf, taken alone — the StreamPump never-nested law.
            for (int i = 0; i < LineCount; i++) _mirrorGates[i] = new object();

            if (SinkDrop)
            {
                Core.Log.Info("Chart sink DROP (OCSFFT_CHART_SINK=drop) — the B48 payload arm: the full path at full rate, but the series handoff carries a 2-point stub (census upd/rnd stay live; the trace itself is a stub by design).");
            }

            // R66: navigation wiring (axis echo detection + overview input)
            // and the 4 Hz overview refresh (region/envelope/minimap).
            WireNavigation();
            // R180: default 12% vertical top/bottom headroom so auto-ranged
            // waveforms never sit glued flush against the chart Min/Max borders.
            SetYMarginFraction(0.12, 0.12);
            // R198: the sticky-zoom input taps (opt-in, see AutoStickyZoom)
            Chart.PreviewMouseWheel += OnStickyWheel;
            Chart.PreviewMouseLeftButtonDown += OnStickyLeftDown;
            // R84 (stage 7.6): touch PINCH — two fingers drive the time axis.
            Chart.IsManipulationEnabled = true;
            Chart.ManipulationDelta += OnChartPinch;
            _overviewTimer.Interval = TimeSpan.FromMilliseconds(250);
            _overviewTimer.Tick += OnOverviewTimer;
            Loaded += delegate { RedrawOverview(); };
            // R251j (the render-pass separator): the R251-i census proved
            // every app phase innocent (tmax/rmax/smax/ovmax all small)
            // while the frame gaps ran 90-557 ms — the time lives INSIDE
            // the render pass. These two subscriptions split that pass:
            // CompositionTarget.Rendering stamps the frame's start, and
            // the chart surface's Rendered event (verified in the repo's
            // own SciChart DLL by a metadata walk: an
            // EventHandler<EventArgs> on the surface type in
            // SciChart.Charting.Visuals) stamps the chart's draw end —
            // the delta is the CHART DRAW time, reported per second as
            // dmax in the census. With the F9 hide-test beside it, the
            // layer is named: dmax big = the chart draw itself; dmax
            // small with fmax still big = WPF layout/DWM/driver.
            // R252-c (the chart lifecycle — bug hunt BUG-001/002): the
            // static hook and the 4 Hz overview timer are LIFECYCLE-BOUND,
            // not constructor-bound. CompositionTarget.Rendering is a
            // STATIC event: subscribing in the constructor with no
            // unsubscribe kept EVERY closed window's whole visual tree
            // alive forever (15 windows host this chart — the "app slows
            // down the longer you use it" signature), and the
            // never-stopped 250 ms timer made the dead charts redraw at
            // 4 Hz on top of it. The other three chart hosts always
            // unhooked on close; the chart now manages its own pair:
            // hook + timer on Loaded (a constructed-but-never-shown chart
            // hooks nothing at all), unhook + timer-stop on Unloaded
            // (fires on window close AND on tab switches — a hidden tab's
            // chart stops riding every WPF frame, a small fps gift), and
            // the stale frame stamp is cleared so the first frame after a
            // re-load cannot report a bogus dmax.
            Loaded += OnChartLifecycleLoaded;
            Unloaded += OnChartLifecycleUnloaded;
            Chart.Rendered += OnChartRendered;
            // R251l: the frame cap (config: performance.render_max_fps,
            // set into ChartingBoot by the App before this ctor runs).
            // 0 = unlimited (the default); 30 halves the redraw rate —
            // a normal DSO refresh — and with it the stall opportunities
            // the R251-k A/B proved backend-independent.
            if (ChartingBoot.FrameCap > 0)
            {
                Chart.MaxFrameRate = ChartingBoot.FrameCap;
            }
            // R251n (the sharpness tax): the per-series line smoothing off
            // switch — the public series property, verified in the repo's
            // own SciChart DLL. Applied once at construction to EVERY line
            // (the channels, the reference, math and the mask envelope ride
            // the same law); false = the DSO look, crisp thin traces. The
            // default (true) path touches nothing.
            if (!ChartingBoot.SeriesAa)
            {
                for (int i = 0; i < _lines.Length; i++)
                {
                    _lines[i].AntiAliasing = false;
                }
            }
        }

        // ------------------------------------------------------------------
        // Static mode
        // ------------------------------------------------------------------

        /// <summary>
        /// R684: the point budget this chart can actually show, derived from
        /// its own width instead of a constant chosen once for every window.
        ///
        /// <para>WHY A CONSTANT WAS THE WRONG SHAPE. The analyzer asked for
        /// 16384 points at every size. On a 1600-pixel chart that is 10.2
        /// BUCKETS per pixel, and each bucket becomes a (min, max) pair, so
        /// 20.5 points land on every pixel column. Nineteen of them cannot
        /// change a single pixel: the column already spans the full
        /// excursion of its samples after the first pair. The cost of the
        /// other nineteen is paid in full - the fold, the array, the
        /// hand-off, and 262144 bytes per line per frame on the Large
        /// Object Heap.</para>
        ///
        /// <para>TWO BUCKETS PER DEVICE-INDEPENDENT PIXEL, and the factor is
        /// argued rather than tuned. One bucket per pixel is the
        /// information ceiling of the display: the min/max pair draws the
        /// column's whole excursion as one vertical segment, and a second
        /// bucket in the same column can only draw over it. The factor of
        /// two is headroom for DPI, because ActualWidth is in DIPs and a
        /// 200% display has two physical pixels per DIP - at that scaling
        /// this budget is still exactly one bucket per physical pixel, and
        /// below it there is slack. The plot area is also narrower than the
        /// control, by the axis and the legend, so measuring the control
        /// over-estimates in the safe direction.</para>
        ///
        /// <para>NOTHING IS LOST, and that is a property of the envelope
        /// rather than a hope. Decimation here is min/max, not sampling: a
        /// one-bin spike inside a bucket sets that bucket's max and is
        /// drawn at full height. Reducing the bucket count cannot hide a
        /// feature; it can only stop drawing several columns' worth of
        /// detail into one column. What a smaller budget DOES coarsen is
        /// the cursor readout, because the readout reads the mirror - and
        /// SetLineData now mirrors the SOURCE at full resolution rather
        /// than the drawn envelope, so that regression is paid for before
        /// it is caused. See the mirror call at the end of SetLineData.</para>
        ///
        /// <para>Before layout, ActualWidth is zero and the fallback is the
        /// old constant: a chart that has never been measured must not be
        /// starved on the first frame. The floor of 512 protects a pane
        /// collapsed to a sliver, where a budget of twenty points would
        /// make the trace a staircase the moment it is expanded again.</para>
        /// </summary>
        public int PointBudget
        {
            get
            {
                // The same width resolution the overview uses (line 2432):
                // the surface first, the control second, and a stated
                // default when neither has been laid out.
                double w = Chart != null && Chart.ActualWidth > 50 ? Chart.ActualWidth
                    : ActualWidth > 50 ? ActualWidth
                    : 0.0;
                if (!(w > 0.0)) return DefaultPointBudget;
                int budget = (int)(w * BucketsPerPixel);
                if (budget < MinPointBudget) budget = MinPointBudget;
                if (budget > DefaultPointBudget) budget = DefaultPointBudget;
                return budget;
            }
        }

        /// <summary>R684: buckets per device-independent pixel. See
        /// <see cref="PointBudget"/> for why it is two.</summary>
        public const double BucketsPerPixel = 2.0;

        /// <summary>R684: the budget before layout, and the ceiling. It is
        /// the constant the analyzer used at every size, so a chart that
        /// has not been measured behaves exactly as it did before this
        /// change, and no chart can ever ask for MORE than it used to.</summary>
        public const int DefaultPointBudget = 16384;

        /// <summary>R684: the floor. A collapsed pane must not publish a
        /// staircase that survives being expanded again.</summary>
        public const int MinPointBudget = 512;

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
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }

            RestoreCaptureTraceMode(line);
            int stride = Math.Max(1, (int)Math.Ceiling((double)samples.Length / Math.Max(1, maxPoints)));
            int drawn = (samples.Length + stride - 1) / stride;

            // ---- R685: the payload is REUSED, not rebuilt ---------------
            // Before R685 this method allocated a new XyDataSeries and a
            // new pair of double[] on every call. The analyzer calls it
            // several times per refresh, once per visible trace, and the
            // shapes do not change between calls: the FFT size is fixed
            // and so is the chart's width, so every one of those arrays
            // was the same length as the one it replaced. At 4K the pair
            // is 104864 bytes each, which is over the 85000-byte Large
            // Object Heap threshold -- so the analyzer was minting LOH
            // objects at frame rate and relying on a generation-2
            // collection to clear up after it. R684 made the arrays
            // smaller; this makes them stop being garbage, which is the
            // half of the problem a smaller budget cannot reach.
            //
            // Exact length is still mandatory, so this is reuse by
            // MATCHING, not a capacity buffer: SciChart's Append takes
            // IEnumerable with no count overload in this build and
            // enumerates the whole array, so a longer buffer would hand
            // over a stale tail as if it were data. The cached pair is
            // therefore kept only while its length is exactly the payload
            // length, and reallocated the moment it is not.
            //
            // Reusing an array across Appends is safe because Append
            // enumerates into the series' own columns rather than keeping
            // the reference -- and that is not an assumption about
            // SciChart, it is what the rolling window has relied on since
            // R4-3, where _windowX/_windowY are reused across every frame
            // and reallocated only on a ladder crossing. This path now
            // uses the same pattern on the same build.
            // THE ARRAYS BELOW ARE NEVER PUBLISHED. They are handed to
            // Append, which reads them into the series' own columns, and
            // then they are the chart's to overwrite. The mirror is given
            // a separate chart-owned copy further down -- never one of
            // these -- because MirrorStaticLocked stores the REFERENCE it
            // is handed (_mirrorY[line] = ys) and the overview reads it
            // from another thread. Reusing a drawing buffer that the
            // mirror had published would rewrite a live measurement
            // surface in place, with no lock held. Keep the two apart.
            int payload = stride == 1 ? drawn : drawn * 2;
            double[] x = _staticX[line];
            bool geometryHeld = x != null && x.Length == payload
                && _staticGeomCount[line] == payload
                && _staticGeomStride[line] == stride
                && _staticGeomT0[line] == t0Seconds
                && _staticGeomRate[line] == sampleRateHz;
            if (x == null || x.Length != payload)
            {
                x = new double[payload];
                _staticX[line] = x;
                geometryHeld = false;
            }

            double[] y;
            if (stride == 1)
            {
                // Exact: every sample is a point. The old code copied
                // samples element by element into a freshly allocated
                // array and appended that; Append reads the sequence and
                // keeps no reference, so appending the caller's array
                // gives the identical result with no buffer and no copy.
                // (The caller must not mutate it during the call, which
                // this method already required in order to read it.)
                if (!geometryHeld)
                {
                    for (int i = 0; i < drawn; i++) x[i] = t0Seconds + i / sampleRateHz;
                }
                y = samples;
            }
            else
            {
                y = _staticY[line];
                if (y == null || y.Length != payload)
                {
                    y = new double[payload];
                    _staticY[line] = y;
                }
                // R71: MIN/MAX ENVELOPE decimation. The old stride sampling
                // took ONE sample per bucket, so a narrow spike between
                // strides vanished (a single high spectrum bin, a glitch).
                // Two points per bucket (min, max at the bucket's x) can
                // never hide anything: any excursion becomes a vertical
                // line — the honest scope display. Cost: <= 2*maxPoints.
                //
                // R685: X is pure geometry -- t0, the rate, the stride and
                // the bucket count, none of which change between the
                // analyzer's refreshes. Recomputing it was two divisions
                // and two stores per bucket to arrive at the numbers
                // already in the array. Y is the data and is always
                // refolded.
                for (int b = 0; b < drawn; b++)
                {
                    int start = b * stride;
                    int end = Math.Min(start + stride, samples.Length);
                    double lo = samples[start];
                    double hi = lo;
                    for (int i = start + 1; i < end; i++)
                    {
                        if (samples[i] < lo) lo = samples[i];
                        if (samples[i] > hi) hi = samples[i];
                    }
                    if (!geometryHeld)
                    {
                        double bx = t0Seconds + start / sampleRateHz;
                        x[b * 2] = bx;
                        x[b * 2 + 1] = bx;
                    }
                    y[b * 2] = lo;
                    y[b * 2 + 1] = hi;
                }
            }
            _staticGeomCount[line] = payload;
            _staticGeomStride[line] = stride;
            _staticGeomT0[line] = t0Seconds;
            _staticGeomRate[line] = sampleRateHz;
            // R685: the SERIES is reused too, and refilled in place.
            //
            // A fresh XyDataSeries per call meant SciChart rebuilt its
            // internal column storage from nothing every refresh and the
            // old one became garbage with the arrays. Clear + Append
            // inside ONE SuspendUpdates scope is the same law the rolling
            // window has used since R282at-B23: one atomic update and one
            // invalidation, and a concurrent render pass can never observe
            // the cleared-empty state between them.
            //
            // The cached series is per line and is NOT the stream series:
            // a streamed series carries a FifoCapacity, which would
            // silently cap a static payload at the FIFO depth. This one is
            // created without one, and the assignment below re-attaches it
            // whenever some other path (a stream start, a capture trace, a
            // RestoreCaptureTraceMode detach) has replaced or nulled it.
            XyDataSeries<double, double> series = _staticSeries[line];
            if (series == null)
            {
                series = new XyDataSeries<double, double>();
                _staticSeries[line] = series;
            }
            using (series.SuspendUpdates())
            {
                series.Clear();
                AppendCapped(series, x, y, false, "static");   // GPT-F13: the boundary (the envelope re-fold keeps every extremum)
            }
            if (!ReferenceEquals(_lines[line].DataSeries, series))
            {
                _lines[line].DataSeries = series;
            }
            // ---- R684: the mirror carries the SOURCE, not the picture ---
            // The mirror is what the cursor readout reads
            // (TryGetDrawnValueAt). Before R684 it was handed `y`, the
            // DECIMATED envelope, which tied the readout's resolution to
            // the drawing budget: cut the budget to fit the screen and the
            // readout got coarse with it. That is the regression a
            // width-derived budget would otherwise cause, and it is the
            // one thing about this change that could have cost accuracy.
            //
            // So the mirror now gets the samples themselves at their own
            // spacing. The readout becomes EXACT instead of merely
            // finer-than-before -- it reports the value of the bin the
            // cursor is on, not the extremum of the bucket that bin fell
            // into -- and it stops moving when the window is resized.
            //
            // The copy is into a chart-owned buffer that is grown on
            // demand and reused, never a fresh array: the caller's array
            // may be a pooled frame buffer it overwrites two frames later
            // (the analyzer's _livePool alternates two slots), so a
            // reference would alias, and a fresh copy per call would put
            // the very 262144-byte object on the Large Object Heap that
            // this round exists to remove. Steady state allocates nothing.
            //
            // S10-02 is thereby retired rather than worked around. Its
            // half-width dx existed because the mirror held (min, max)
            // PAIRS -- two grid elements per stride -- so the static
            // record's time axis doubled unless dx was halved. A
            // full-resolution mirror has one element per sample and dx is
            // 1/fs, which is what the span always meant. stride == 1 is
            // unchanged in every respect.
            // R685 made this UNIFORM across both strides. It used to hand
            // the mirror the drawing array `y` when stride == 1, which was
            // safe only while that array was freshly allocated every call.
            // Now that the drawing buffers are reused, publishing one
            // would mean the next frame overwrites a live measurement
            // surface in place -- unlocked, while the overview reads it
            // cross-thread. The mirror therefore always gets its own
            // buffer. At stride == 1 the content is the same as it always
            // was (y was an element-by-element copy of samples); what
            // changes is who owns the array.
            //
            // EXACT length, not capacity with headroom: the mirror takes
            // its count from the array's own Length (MirrorStaticLocked),
            // so a longer buffer would publish a stale tail as if it were
            // data. Reallocation therefore keys on the length CHANGING,
            // not on it being too small -- and a spectrum's length is the
            // FFT size, which is stable frame to frame, so the steady
            // state allocates nothing and only a resolution change pays
            // once.
            double[] src = _staticSource[line];
            if (src == null || src.Length != samples.Length)
            {
                src = new double[samples.Length];
                _staticSource[line] = src;
            }
            Array.Copy(samples, src, samples.Length);
            MirrorStatic(line, src, t0Seconds, 1.0 / sampleRateHz);
            UpdateNavRegion();
        }

        /// <summary>Publish the static-mode values already prepared off the
        /// UI thread. A stride-one array contains the original samples;
        /// otherwise each bucket is min, max at the bucket start. The point
        /// layout and navigation mirror match SetLineData; it remains a
        /// display-only envelope, not the original waveform or proof of
        /// physical continuity. Arrays must remain unchanged during the call.</summary>
        public void SetPreparedStaticData(int line, double[] values, int sourceCount,
            int stride, double sampleRateHz, double t0Seconds)
        {
            CheckLine(line);
            if (values == null) throw new ArgumentNullException("values");
            if (sourceCount < 1 || stride < 1 || stride > sourceCount)
                throw new ArgumentOutOfRangeException("sourceCount", "A positive source and valid stride are required.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            long bucketCount = ((long)sourceCount + stride - 1) / stride;
            long expected = stride == 1 ? bucketCount : bucketCount * 2;
            // Keep validation, X construction and chart handoff bounded even
            // if a caller bypasses the profiler's own preparation limit.
            if (expected > 40000 || values.Length != expected)
                throw new ArgumentException("Prepared static values have an invalid shape or exceed the 40,000-point limit.", "values");
            double lastX = t0Seconds + ((bucketCount - 1) * stride) / sampleRateHz;
            if (double.IsNaN(lastX) || double.IsInfinity(lastX))
                throw new ArgumentException("The prepared static time axis is outside the supported range.", "sampleRateHz");
            for (int i = 0; i < values.Length; i++)
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    throw new ArgumentException("Prepared static values must be finite.", "values");

            var x = new double[values.Length];
            if (stride == 1)
            {
                for (int i = 0; i < x.Length; i++) x[i] = t0Seconds + i / sampleRateHz;
            }
            else
            {
                for (int bucket = 0; bucket < bucketCount; bucket++)
                {
                    double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;
                    x[bucket * 2] = bx;
                    x[bucket * 2 + 1] = bx;
                }
            }
            RestoreCaptureTraceMode(line);
            var series = new XyDataSeries<double, double>();
            AppendCapped(series, x, values, false, "static");
            _lines[line].DataSeries = series;
            // R684 DELIBERATELY DID NOT TOUCH THIS LINE. SetLineData now
            // mirrors the source at full resolution and so uses dx = 1/fs;
            // this method keeps S10-02's half-width dx, and the difference
            // is not an inconsistency to be tidied away. The argument
            // handed to SetLineData is the SOURCE, which the chart can
            // copy and mirror. The argument handed to THIS method is
            // already the prepared (min, max) envelope -- the caller
            // folded it off the UI thread and the source never arrives
            // here at all. With two grid elements per stride and no
            // samples to fall back on, halving dx remains the only way the
            // static record's time axis comes out the right length.
            //
            // The cost is that a cursor on a prepared trace reads the
            // envelope, not the samples. That is inherent to handing over
            // a projection instead of data, and it is the caller's choice
            // to make; the 40000-point admission above keeps the
            // coarseness bounded.
            MirrorStatic(line, values, t0Seconds,
                stride > 1 ? stride / (2.0 * sampleRateHz) : 1.0 / sampleRateHz);
            UpdateNavRegion();
        }

        /// <summary>Render a bounded full-rate file window without joining
        /// declared seams or non-finite samples. The projection may suppress
        /// coarse buckets; it is not an analysis window or continuity proof.
        /// A NaN-aware line mode and no second resampling are mandatory: an
        /// ordinary cap/refold or native resampler could erase the breaks.
        /// The uniform cursor/overview mirror is invalidated for this
        /// irregular trace rather than inventing intermediate values.</summary>
        public int SetCaptureTraceData(int line, double[] samples, double sampleRateHz,
            double t0Seconds, int maxBuckets, int[] seams)
        {
            CheckLine(line);
            int bucketBudget = Math.Max(1, Math.Min(maxBuckets,
                Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets));
            if (MaxAppendPoints > 0)
                bucketBudget = Math.Min(bucketBudget, MaxAppendPoints / Enf.OcsFFT.Core.Capture.CaptureTraceProjection.PointsPerBucket);
            var points = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.Create(
                samples, seams, sampleRateHz, t0Seconds, bucketBudget);
            var series = new XyDataSeries<double, double>();
            ApplyStreamDistributionLaw(series); // sorted, uneven and explicitly NaN-aware
            // The points already fit MaxAppendPoints; the common wrapper is
            // identity here and cannot discard a break through a second fold.
            AppendCapped(series, points.X, points.Y, false, "capture-gap");
            ArmCaptureTraceMode(line);
            _lines[line].DataSeries = series;
            _streaming = false;
            InvalidateMirror(line);
            _streamPosition[line] = 0;
            UpdateNavRegion();
            return points.HiddenBuckets;
        }

        /// <summary>Bound a verified sparse envelope before it is read.
        /// Every bucket can contribute a break and a representative; do
        /// not let the later Append cap refold away those breaks.</summary>
        public int CaptureSparseBucketBudget(int requested)
        {
            if (requested < 1) throw new ArgumentOutOfRangeException("requested");
            int buckets = Math.Min(requested, Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets);
            if (MaxAppendPoints > 0) buckets = Math.Min(buckets, MaxAppendPoints / 2);
            if (buckets < 1) throw new InvalidOperationException("The chart point cap cannot hold a sparse bucket.");
            return buckets;
        }

        /// <summary>Install already projected, sorted sparse file points.
        /// NaN breaks must survive the Append boundary and SciChart's native
        /// processing. This is a display-only line, not a uniform mirror or
        /// analysis stream. An over-budget or malformed input is refused
        /// before the old series and line policy are changed.</summary>
        public void SetCaptureSparseData(int line, double[] xs, double[] ys)
        {
            CheckLine(line);
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length) throw new ArgumentException("Sparse point arrays must have equal lengths.");
            int maximum = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets * 2;
            if (xs.Length > maximum || (MaxAppendPoints > 0 && xs.Length > MaxAppendPoints))
                throw new ArgumentException("Sparse points exceed the safe chart budget.");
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
                    safeY[i] = double.NaN; // a scale overflow is a break, never a drawable value
                }
            }
            var series = new XyDataSeries<double, double>();
            ApplyStreamDistributionLaw(series);
            // Guaranteed to fit; never refold a sequence containing breaks.
            AppendCapped(series, xs, safeY, false, "capture-sparse");
            ArmCaptureTraceMode(line);
            _lines[line].DataSeries = series;
            _streaming = false;
            InvalidateMirror(line);
            _streamPosition[line] = 0;
            UpdateNavRegion();
        }

        private void ArmCaptureTraceMode(int line)
        {
            if (!_captureTraceMode[line])
            {
                _captureTraceSavedResampling[line] = _lines[line].ResamplingMode;
                _captureTraceSavedNaNMode[line] = _lines[line].DrawNaNAs;
                _captureTraceMode[line] = true;
            }
            _lines[line].ResamplingMode = SciChart.Data.Numerics.ResamplingMode.None;
            _lines[line].DrawNaNAs = LineDrawMode.Gaps;
        }

        private void RestoreCaptureTraceMode(int line)
        {
            if (!_captureTraceMode[line]) return;
            // Detach first: if a later replacement fails, the old NaN
            // series must not remain attached under a gap-erasing mode.
            _lines[line].DataSeries = null;
            _lines[line].ResamplingMode = _captureTraceSavedResampling[line];
            _lines[line].DrawNaNAs = _captureTraceSavedNaNMode[line];
            _captureTraceMode[line] = false;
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
            RestoreCaptureTraceMode(line);
            // R234 (the industrial-perf law): ONE series per line, REUSED —
            // Clear + Append refills SciChart's own capacity instead of
            // building a new series (and garbage-collecting the old one)
            // on every call.
            if (_parametricSeries == null)
            {
                _parametricSeries = new XyDataSeries<double, double>[LineCount];
            }
            var series = _parametricSeries[line];
            if (series == null)
            {
                series = new XyDataSeries<double, double>
                {
                    // X-Y (Lissajous) pairs are inherently UNSORTED in X — the
                    // x value oscillates with the X channel. Without this flag
                    // SciChart rejects the append outright (the R48 hands-on
                    // error). Verified API: DataSeries.AcceptsUnsortedData
                    // (shipped v8 XML docs). Point counts here are decimated
                    // (XyFrame), so the unsorted penalty is bounded.
                    AcceptsUnsortedData = true
                };
                _parametricSeries[line] = series;
            }
            if (!ReferenceEquals(_lines[line].DataSeries, series))
            {
                _lines[line].DataSeries = series;   // reattach if another mode stole the line
            }
            // S9-04 (the V2 audit's static X-Y item): only NaN was seamed
            // on this path — ±Inf reached SciChart raw and broke
            // AcceptsUnsortedData's auto-ranging. Any non-finite member of
            // a pair seams BOTH sides to NaN (the honest hole — the same
            // law as TrySnapshotXyPair below). The copy is made ONLY when
            // a non-finite value exists (zero cost on clean data).
            double[] sx = xs, sy = ys;
            for (int i = 0; i < xs.Length; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsInfinity(xs[i])
                    || double.IsNaN(ys[i]) || double.IsInfinity(ys[i]))
                {
                    if (ReferenceEquals(sx, xs))
                    {
                        sx = (double[])xs.Clone();
                        sy = (double[])ys.Clone();
                    }
                    sx[i] = double.NaN;
                    sy[i] = double.NaN;
                }
            }
            using (series.SuspendUpdates())   // R282at-B23: the batch law, uniformly (the parametric pair lands as ONE update)
            {
                series.Clear();
                if (sx.Length > 0)
                {
                    AppendCapped(series, sx, sy, true, "parametric");   // GPT-F13: unsorted — the stride-sample, never a fold
                }
            }
            _streaming = false;
            // R282at-B55 (the frozen pair, convicted by the armed census —
            // his 14:00 bench, three X-Y entries in three, plus the 1 M
            // re-run): the parametric handoff is a VIEW over the data,
            // never its owner. The old law invalidated the line's mirror
            // here unconditionally — but in the scope's X-Y the parametric
            // lives on line 0 WHILE line 0's mirror is the X channel's
            // live stream ring: the first successful pair killed it, the
            // next feed restarted it at total=0, and the pair's common
            // span died forever (xyg=32, xyt=X/Y with a frozen gap, the
            // knob-dead Lissajous — the gap reopened only when a window
            // shrink let ONE draw through, then jumped to the new Y total:
            // 12.8k -> 492.8k -> 1.5M on his bench). A live STREAM grid
            // (uniform, not linear — the drain's own truth ring) now
            // SURVIVES the handoff; everything else (a static mirror, a
            // dead grid) keeps the old invalidation law (the cursor-
            // readout contract: lookups read "—" on parametric lines).
            // _streamPosition rides the same gate: a surviving stream
            // grid keeps its wire clock (zeroing it would make the next
            // no-hint feed land backward and drop).
            bool streamGridLive;
            lock (_mirrorGates[line])
            {
                streamGridLive = _gridUniform[line] && !_gridLinear[line];
            }
            if (!streamGridLive)
            {
                InvalidateMirror(line);   // the old law — a static/dead grid dies with the handoff
                _streamPosition[line] = 0;
            }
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
            BeginStream(fifoCapacity, fifoCapacity);
        }

        /// <summary>R251f (the render-depth law): the render series' FIFO
        /// rides its OWN capacity. The mirror/grid bookkeeping keeps the
        /// full scrollback depth (fifoCapacity — the mirror ring, the
        /// overview's history, the nav span), while the RENDER series is
        /// bounded by the display law (renderFifoCapacity = 4x the
        /// budget): the visible window never holds more than the budget
        /// (the stride law), and a depth-proportional per-frame cost —
        /// the R251 board round's FPS floor tracking the old flat-131072
        /// FIFO as it filled over seconds — is bounded with it. Both
        /// capacities are set at CONSTRUCTION (fresh series, no live
        /// property swap, no in-flight render surprise).</summary>
        public void BeginStream(int fifoCapacity, int renderFifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            if (renderFifoCapacity < 100) renderFifoCapacity = 100;
            _renderFifoSeed = renderFifoCapacity;
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                _streamPosition[i] = 0;
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = renderFifoCapacity
                };
                ApplyStreamDistributionLaw(series);
                _lines[i].DataSeries = series;
                // R282at A2: the lifecycle reset rides the line's leaf gate
                // (the series construction above is SciChart/UI — never
                // under a gate). Part B orders BeginStream before the
                // worker's spawn; the gate costs nothing and keeps the
                // law uniform.
                lock (_mirrorGates[i])
                {
                    _gridUniform[i] = false;   // grid starts at the first AppendStream
                    _gridLinear[i] = false;
                    _gridTotal[i] = 0;
                    _gridFifoCap[i] = Math.Max(fifoCapacity,
                        _mirrorY[i] != null ? _mirrorY[i].Length : 0);   // R282aj: the horizon is the ring's OWN truth (a grown ring keeps its depth across runs)
                    _mirrorCount[i] = 0;
                    _mirrorHead[i] = 0;
                    _mirrorStart[i] = 0;
                    if (_mirrorEpochs[i] != null) _mirrorEpochs[i].Clear();   // R282ac: fresh epoch table
                    if (_lei[i] != null) _lei[i].Reset();   // R682 W1: the index is ring state; it resets with the ring
                }
            }
            _streaming = true;
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteStreamStart, fifoCapacity, renderFifoCapacity, 0);   // R282at-B22: fresh series (the construction law)
            UpdateNavRegion();
        }

        /// <summary>R282s (his vanishing-channel bench: «چنل دو هاید شده
        /// ولی وی‌پی‌پی و فرکانسش اوکیه ... توی اوورویو هم هست» — only
        /// stop/run brought it back): the RENDER CONTRACT's heal. A
        /// streaming line's SERIES can go sick alone (a wipe without the
        /// rebuild — the retired re-anchor's gate; a state the mirror never
        /// shared) while its meters read the drain and the overview reads
        /// the mirror. The mirror ring is the truth (every append fed
        /// it): the line is rebuilt from its own mirror at the SAME
        /// offset — the trace returns at its true grid, the stream
        /// counters are untouched, the next append continues the absolute
        /// grid (the retired re-anchor's law with the offset delta = 0;
        /// R282at-B17: the display X-position lives in the render's window
        /// offset now, so the heal needs no offset arithmetic at all).</summary>
        public void RebuildStreamFromMirror(int line)
        {
            CheckLine(line);
            if (!_streaming) return;
            var series = EnsureStreamSeries(line);
            // R282at-B23 (the batch law, on the heal): Clear + every epoch
            // Append land as ONE update — and the `using` releases the
            // suspend on ANY exit, the early return included.
            using (series.SuspendUpdates())
            {
                series.Clear();
                // R282at A2: the heal takes ONE full-span snapshot under the
                // line's leaf gate (the ~2 MB/event walk was the render
                // contract's own heal — it stays UI), then rebuilds OUTSIDE:
                // the epoch walks and the SciChart Appends never touch the
                // gate.
                MirrorView view = View(line);
                if (!TrySnapshotMirrorAll(line, view))
                {
                    return;   // no coherent mirror grid: nothing to rebuild from
                              // (the next append restarts the ring honestly)
                }
                MirrorEpoch[] pool = view.EpochPool;
                double[] snap = view.Samples;
                long gLo = view.gLo;
                // GPT-F13: the heal owns ONE point budget — the epochs walk
                // separately but the cap covers the REBUILD, allocated by
                // each epoch's share of the remaining span (the allocator's
                // own law; the total never exceeds the cap). R41/S9-01: the
                // budget defaults to DefaultHealCapPoints when the env arm
                // is off — no handoff in this chart may hand SciChart a
                // multi-million-point payload on a sick line.
                Enf.OcsFFT.Core.Streams.AppendPointCap.HealAllocator healBudget = null;
                // S9-01: the budget ALWAYS exists now — the armed cap when
                // the env names one, the DEFAULT ceiling when it does not
                // (the old unarmed shape rebuilt every epoch 1:1: up to 4M
                // points in ONE Append, on a sick chart, on the UI thread).
                int healCap = MaxAppendPoints > 0 ? MaxAppendPoints : DefaultHealCapPoints;
                if (healCap > 0)
                {
                    long totalSpan = 0;
                    for (int ei = 0; ei < view.EpochCount; ei++)
                    {
                        MirrorEpoch ep = pool[ei];
                        long eLo = Math.Max(ep.Start, gLo);
                        long eHi = Math.Min((ei + 1 < view.EpochCount ? pool[ei + 1].Start : view.Total) - 1,
                            view.Total - 1);
                        if (eHi >= eLo) totalSpan += eHi - eLo + 1;
                    }
                    healBudget = new Enf.OcsFFT.Core.Streams.AppendPointCap.HealAllocator(healCap, totalSpan);
                }
                for (int ei = 0; ei < view.EpochCount; ei++)
                {
                    MirrorEpoch ep = pool[ei];
                    long eLo = Math.Max(ep.Start, gLo);
                    long eHi = Math.Min((ei + 1 < view.EpochCount ? pool[ei + 1].Start : view.Total) - 1,
                        view.Total - 1);
                    if (eHi < eLo) continue;
                    int n = (int)(eHi - eLo + 1);
                    var xs = new double[n];
                    var ys = new double[n];
                    for (int j = 0; j < n; j++)
                    {
                        long g = eLo + j;
                        xs[j] = ep.X0 + (g - ep.Start) * ep.Dx;   // the epoch's own true x (the offset already inside — the skew law)
                        ys[j] = snap[g - gLo];
                    }
                    if (healBudget != null)
                    {
                        int alloc = healBudget.Next(n);   // every epoch takes its share, even when it already fits
                        if (n > alloc)
                        {
                            // the armed shape: fold THIS epoch to its own share
                            // (the min/max re-fold keeps every extremum the
                            // epoch's 1:1 walk would have drawn)
                            double[] fxs;
                            double[] fys;
                            Enf.OcsFFT.Core.Streams.AppendPointCap.FoldEnvelope(xs, ys, alloc, out fxs, out fys);
                            xs = fxs;
                            ys = fys;
                        }
                    }
                    AppendCapped(series, xs, ys, false, "heal");   // GPT-F13: the boundary
                }
            }
        }

        /// <summary>R282y (his order: «از حالت تریگر یاد بگیر و حالت
        /// رولینگ رو درست کن» — the triggered path's own display
        /// discipline, ported to the rolling run): feed the MIRROR ONLY
        /// (the truth rings: the overview, the cursors, the scrollback,
        /// the live-edge read) WITHOUT touching the series — the series is
        /// REWRITTEN each display tick by RenderStreamWindow from one shared
        /// tail, exactly like the triggered path's per-window SetLineData.
        /// The per-channel append state machine (each line's own stream
        /// position and FIFO history — the drift, the vanish and the
        /// stale-offset classes of the whole R282 bench family) is gone by
        /// construction: there is no append state left to diverge.</summary>
        public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,
            double tSkewSeconds)
        {
            FeedStreamMirror(line, samples, sampleRateHz, tSkewSeconds,
                _streamPosition[line]);   // the received-count grid (the fallback)
        }

        /// <summary>R282aa (his competition bench: «در محور ایکس دچار شیفت
        /// میشن ... چرا با هم در رقابتن» — live rolling only): the WIRE
        /// CLOCK law. The received-count grid (each line's own append
        /// count) DRIFTS between channels — a per-channel drain imbalance
        /// or an overflow drop shifts that channel's whole grid vs its
        /// sibling, and the drift ACCUMULATES over the run (his traces
        /// walking apart). The device's own per-channel sample indices are
        /// the truth (the R260 triggered law's clock, ported to rolling):
        /// feed each chunk at its TRUE absolute position and every
        /// consumer lands on ONE device clock — the mirror, the live
        /// series, the overview, the cursors and the axis can never
        /// disagree again. wireStartIndex is the chunk's first sample's
        /// device index (the caller computes it from the source's public
        /// counters); with no drops and no gaps it equals the received
        /// count — bit-identical to the fallback grid.</summary>
        /// <summary>R3-1 (the audit's live-deskew round): set one line's
        /// deskew — the calibration offset that shifts the channel's OWN
        /// time grid against its siblings. THE LAW: the deskew is the
        /// chart's own per-line label (_lineSkew), and this call moves
        /// EVERY epoch's X0 by the delta under the line's gate — the
        /// whole history re-anchors AT ONCE, atomically. The old design
        /// baked the knob's value into each chunk's t0 on the drain
        /// thread: a mid-run change landed the next chunk a WHOLE DELTA
        /// away from the rebased grid — a forward delta opened a spurious
        /// epoch (a "hole" that was really a re-label) and a backward
        /// delta hit the anti-backward guard and DROPPED the chunk (the
        /// bw= counter firing on a calibration knob). One owner kills the
        /// race: the feed obeys the label, never its argument, so an
        /// in-flight snapshot carrying the OLD skew still lands contiguous
        /// with the re-based grid. UI thread (beside the knob handler and
        /// the snapshot publish). The rolling rewrite lands the moved line
        /// on the next pull; the readouts (cursors, the drawn window)
        /// read the same epochs, so they follow for free.</summary>
        public void SetLineSkew(int line, double tSkewSeconds)
        {
            CheckLine(line);
            lock (_mirrorGates[line])   // the same leaf gate the feed holds — the rebase and the next feed are one ordered story
            {
                double delta = tSkewSeconds - _lineSkew[line];
                if (delta == 0.0) return;   // the publish re-asserts the label every tick — the common case is free
                _lineSkew[line] = tSkewSeconds;
                _skewSet[line] = true;
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                if (epochs != null)
                {
                    for (int i = 0; i < epochs.Count; i++) epochs[i].X0 += delta;   // the WHOLE history — old epochs and new, one motion
                }
                _gridX0[line] += delta;   // the compat field rides the newest epoch
            }
        }

        public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,
            double tSkewSeconds, long wireStartIndex)
        {
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }
            // R282at A2: the whole feed rides the line's leaf gate — the
            // scalars and the ring mutation land as ONE coherent write (a
            // snapshot can never see a fed ring beside a stale position).
            // Monitor is reentrant: MirrorAppend's own take nests freely.
            lock (_mirrorGates[line])
            {
                // R282at-B17: the skew rides the DATA TIME itself (the
                // physical deskew — t0 carries it); the display X-position
                // rides the render's window offset in the App, so nothing
                // is remembered here anymore.
                // R3-1 (the live-deskew law): the LABEL owns the skew. A
                // fresh line (no label yet) adopts the feed's tSkewSeconds
                // — the argument keeps its meaning for hosts that never
                // touch the knob; once the label is set (the knob, or this
                // first feed) the feed OBEYS THE LABEL and never its
                // argument: an in-flight snapshot carrying the OLD skew
                // must land contiguous with the knob's re-based grid (the
                // old per-chunk bake raced the knob — an epoch split one
                // way, a backward drop the other).
                if (!_skewSet[line])
                {
                    _lineSkew[line] = tSkewSeconds;
                    _skewSet[line] = true;
                }
                double t0 = wireStartIndex / sampleRateHz + _lineSkew[line];
                MirrorAppend(line, samples, t0, 1.0 / sampleRateHz);
                _streamPosition[line] = wireStartIndex + samples.Length;
            }
        }

        /// <summary>R282ac (his standing bench, the remaining 20%:
        /// «مثل این مونه که سیگنال قطع و وصل بشه ... چشمک میزنه»): render
        /// one streaming line's window STRAIGHT OUT OF THE MIRROR, EPOCHS
        /// INCLUDED — in ONE call, inside the chart that owns the truth
        /// ring. The R282ab walk placed every sample at its own true x but
        /// drew the newest run only, and the feed under it still sewed
        /// wire holes shut (the staging counted samples, not wire
        /// positions — a lost datagram landed the post-gap chunk
        /// CONTIGUOUSLY behind the pre-gap tail: the phase jump he watched
        /// on the 10 kHz channel, invisible to every counter). This round
        /// closed both halves: the feed carries each chunk's TRUE wire
        /// index (the segment ledgers), a hole opens a NEW EPOCH (the
        /// pre-hole history STAYS — no more channel that blinks off and
        /// refills from the right), and this render folds EVERY epoch that
        /// intersects the window into ONE bucket grid: the hole reads as
        /// an honest ABSENT pair (a NaN break in the line), never a sewn
        /// jump. The buckets are min/max pairs on the window's own grid
        /// (the R71 canon — nothing can hide between them), the stride
        /// comes from the WINDOW (stable across ticks — the pair count
        /// never moves with the data: the zero-alloc law holds with holes
        /// in view), and the sinc reconstruction (display-only) runs PER
        /// EPOCH — it can never ring across a hole. With no hole in the
        /// window the placement is bit-identical to the retired
        /// SetStreamWindow law (the regression the mirror pins).</summary>
        /// <summary>R282at-B16 (agent 1's S1, the sequential-snapshot
        /// skew — the B15 wave's verdict): the render pass now snapshots
        /// EVERY line's newest-sample X at ONE instant, and every fold in
        /// the pass anchors to THAT. The old law anchored each line to its
        /// own newest sample at ITS render moment: the lines render one
        /// after another (CH1 first), and while CH1's fold ran (~119 ms at
        /// 1 MS/s x 500 ms/div per the B32 bench's pmax fit, 28.6 ns per
        /// held sample) the drain kept feeding CH2 — so CH2 anchored one
        /// CH1-fold later and CH1 drew 100-122 ms behind at BOTH ends:
        /// his «یک‌دهم تا یک‌پونزده» offset, growing ~28 ms/s to the 4.19 s
        /// ring cap (the 5-6 s divergence), invisible at 100 kS/s (~16 ms),
        /// and partially cancelled by his own +100 ms X-position. One pass,
        /// one anchor — the skew dies at its source.</summary>
        public void BeginStreamRenderPass()
        {
            // hold every line's leaf gate at once, ascending order (the
            // A2 leaf law: no writer ever holds two gates, so no
            // inversion is possible) — one instant for ALL heads.
            //
            // R4-4 (the audit's gate item, re-checked against B16 as it
            // asked): the claim — «BeginStreamRenderPass همهٔ gateها را تا
            // پایان فولد نگه می‌دارد در حالی که snapshot زیر gate کپی
            // می‌شود» — described the PRE-B16 shape (the audit's own line
            // anchors predate the rewrite). THE CURRENT LAW: the all-gate
            // hold covers ONLY the anchor scalars (a handful of field
            // reads per line — microseconds), every gate is released in
            // the finally BELOW, BEFORE any fold runs; each fold then
            // takes only ITS OWN line's leaf for the snapshot copy
            // (~0.1-0.3 ms, the A2 arithmetic — folding under a gate was
            // rejected at ~76 ms) and folds outside it. The drain writer
            // stalls at most one anchor read + one snapshot copy per pass
            // (the mirror's schedule twin: ~0.2 ms vs the claimed whole-
            // pass ~30 ms — ~145x). The B16 anchor keeps the folds honest
            // anyway: a line's snapshot may be NEWER than the anchor
            // instant, and the fold's right edge rides the ANCHOR X — the
            // extra samples land beyond the window and are never drawn.
            for (int i = 0; i < LineCount; i++) Monitor.Enter(_mirrorGates[i]);
            try
            {
                for (int i = 0; i < LineCount; i++)
                {
                    long total = _gridTotal[i];
                    List<MirrorEpoch> epochs = _mirrorEpochs[i];
                    if (total < 2 || epochs == null || epochs.Count == 0)
                    {
                        _passAnchorTotal[i] = 0;
                        continue;
                    }
                    MirrorEpoch newest = epochs[epochs.Count - 1];
                    if (newest.Dx <= 0)
                    {
                        _passAnchorTotal[i] = 0;
                        continue;
                    }
                    _passAnchorTotal[i] = total;
                    _passAnchorX[i] = newest.X0 + (total - 1 - newest.Start) * newest.Dx;
                }
            }
            finally
            {
                for (int i = LineCount - 1; i >= 0; i--) Monitor.Exit(_mirrorGates[i]);
            }
            _passAnchorsValid = true;   // UI thread only (Begin/End/Render all ride the UI)
            _passEverRan = true;
        }

        /// <summary>R282at-B16: the pass ends — the anchors go stale and
        /// the xs= meter latches (the spread of this pass's anchors over
        /// the visible lines; the S1 witness: before the fix this read
        /// 100-122 ms at 1 MS/s x 500 ms/div, after it ~0).</summary>
        public void EndStreamRenderPass()
        {
            if (!_passAnchorsValid) return;
            _passAnchorsValid = false;
            double min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < LineCount; i++)
            {
                if (!_lines[i].IsVisible || _passAnchorTotal[i] < 2) continue;
                double x = _passAnchorX[i];
                if (x < min) min = x;
                if (x > max) max = x;
            }
            _lastPassAnchorSpreadSeconds = (min != double.MaxValue && max >= min) ? (max - min) : 0.0;
        }

        /// <summary>R282at-B16 (the xs= census source): the last render
        /// pass's anchor spread over the visible lines, seconds.</summary>
        public double StreamPassAnchorSpreadSeconds()
        {
            return _lastPassAnchorSpreadSeconds;
        }

        /// <summary>R282at-B16: has any render pass ever run? (the census's
        /// xs= prints only once one has — before the first pass there is
        /// no anchor to spread).</summary>
        public bool StreamPassEverRan()
        {
            return _passEverRan;
        }

        public void RenderStreamWindow(int line, double windowSeconds,
            double endOffsetSeconds, int budget, int sincFactor)
        {
            Interlocked.Increment(ref _appendCount);   // R254-a/R282at: the rewrite counts as an update (the update:render census; Interlocked — the census Takes cross-thread)
            CheckLine(line);
            // R282at A2 (THE MIRROR GATE LAW, agent 2 §3): the render takes
            // ONE consistent SNAPSHOT under the line's leaf gate — the
            // scalars, the epoch table deep-copied into the view pool
            // (Reanchor mutates the live epochs' X0 under the gate, so
            // references are not enough), and the window's own samples as
            // a linear view of the ring — then folds OUTSIDE the gate.
            // The hold is the sample copy (~0.1-0.3 ms at the live
            // windows); folding under the gate was rejected with the
            // arithmetic (~76 ms). Never a gate over a SciChart call: the
            // series Clear/Append below stay outside.
            MirrorView view = View(line);
            double left, right, foldDx;
            int buckets, pts;
            double strideR;   // R4-3: the bucket grid's own DOUBLE stride (the ladder's) — the int stride died with its ceil slack
            int effSinc;      // F-row (the audit's table): the EFFECTIVE sinc factor — the skip law below decides it
            // R682 (F1): the window length, hoisted out of the gate so
            // the shadow comparison can apply the spec's eligibility test.
            // Written once, under the gate, with the value the ladder used.
            double windowSamplesForLei = 0.0;
            // R282at (his build's CS0136 x3 — the compiler is the judge):
            // the snapshot locals are DECLARED HERE, at method scope, and
            // only ASSIGNED inside the gate — a second declaration after
            // the lock (the fold's read of the same names) is the
            // block-vs-method collision C# forbids.
            MirrorEpoch[] pool;
            long gLo;
            double[] snap;
            lock (_mirrorGates[line])
            {
                _lineSincFactor[line] = sincFactor;   // R6-1: the readout rides the factor THIS render draws
                if (!_gridUniform[line] || _gridLinear[line]) return;
                long total = _gridTotal[line];
                if (total < 2) return;
                long held = _mirrorCount[line];
                if (held < 2) return;
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                if (epochs == null || epochs.Count == 0) return;
                pool = view.EnsureEpochPool();
                int ec = Math.Min(epochs.Count, pool.Length);
                for (int i = 0; i < ec; i++)
                {
                    MirrorEpoch src = epochs[i];
                    if (pool[i] == null) pool[i] = new MirrorEpoch();
                    pool[i].Start = src.Start;
                    pool[i].X0 = src.X0;
                    pool[i].Dx = src.Dx;
                }
                view.EpochCount = ec;
                MirrorEpoch newest = pool[ec - 1];
                double dx = newest.Dx;
                if (dx <= 0) return;
                double xNewest = newest.X0 + (total - 1 - newest.Start) * dx;
                right = xNewest - endOffsetSeconds;   // R282at-B17: NO clamp — a per-line X-position may place the window AHEAD of the live edge (the honest blank; the fold clamps to the data anyway)
                // R282at-B16: the PASS anchor owns the right edge inside a
                // pass (one instant for every line — see BeginStreamRender
                // Pass). The live xNewest stays the fallback for callers
                // outside a pass (the other hosts' law unchanged). A line
                // whose live total somehow fell below the captured one
                // (a reset mid-pass) falls back to its own edge too.
                if (_passAnchorsValid && _passAnchorTotal[line] > 1
                    && total >= _passAnchorTotal[line])
                {
                    right = _passAnchorX[line] - endOffsetSeconds;   // R282at-B17: same law — no clamp
                }
                left = right - Math.Max(0.0, windowSeconds);
                if (!(right > left)) return;   // no window (or an FP hair) — nothing to draw
                // the fold grid: the sinc path folds the RESAMPLED points
                // (dx/factor) — the bucket count is the same either way
                foldDx = sincFactor > 1 ? dx / sincFactor : dx;
                double windowSamples = (right - left) / foldDx + 1.0;
                if (windowSamples < 2.0) return;
                windowSamplesForLei = windowSamples;
                // GPT-F13 (the report's term separation): the budget param
                // is MaxAppendPoints — POINTS, the payload's own unit (the
                // pre-F13 shape used it as a BUCKET count while the arm's
                // log said "pts/line": the envelope's two-points-per-bucket
                // doubled every number). The envelope's bucket ceiling is
                // HALF of it: MaxBuckets = floor(MaxAppendPoints/2); the
                // ladder below can only floor-shift further, so
                // pts = 2*buckets stays <= budget by construction — and the
                // AppendCapped boundary at the handoff is the assert that
                // never lets a bug in this arithmetic reach the series.
                int maxBuckets = Math.Max(2, budget / 2);   // 2 = the line floor (the honest minimum is one pair at each end)
                int stride = (int)Math.Ceiling(windowSamples / maxBuckets);
                if (stride < 1) stride = 1;
                int bucketsNeeded = (int)Math.Ceiling(windowSamples / stride);
                if (bucketsNeeded < 2) bucketsNeeded = 2;
                // R4-3 (the audit's LOH item: «new double[pts] هنگام تغییر
                // pts (LOH برای pts>=10.6k)»): pts moved with EVERY pixel of
                // a window drag — each step two fresh double[pts] (LOH at
                // pts >= 10625 = 85000 B) plus the bucket scratch, all to
                // hand SciChart an exact-length pair. THE LADDER: the bucket
                // count keeps its 5 most significant bits — the step is a
                // POWER OF TWO per octave (nested grids: monotone, and a
                // drag crosses a ladder line ~60x less often at the cap;
                // the granularity is < 6.25%, invisible under the min/max
                // envelope), the budget stays a CEILING (floor-shifted,
                // never exceeded), the min/max envelope keeps every extremum
                // visible (the R71 canon), and the bucket span rides the
                // DOUBLE strideR = ws/buckets — the window is covered
                // EXACTLY whole (the old int stride's ceil slack painted
                // buckets past the right edge). Below 33 buckets no ladder
                // at all — small arrays are gen0, exactness is free.
                int ladderShift = 0;
                int probe = bucketsNeeded;
                while (probe > 32) { probe >>= 1; ladderShift++; }
                buckets = (bucketsNeeded >> ladderShift) << ladderShift;
                if (buckets < 2) buckets = 2;
                strideR = windowSamples / buckets;
                pts = 2 * buckets;
                // F-row (the audit's table: «وقتی stride≥2 احتمالاً هزینهٔ
                // بی‌فایده است» — the sinc hypothesis): when the fold's
                // stride reaches the sinc FACTOR, every bucket already holds
                // >= 1 RAW sample — the reconstruction's dense output is
                // bucketed away (its only trace is the ringing INFLATION of
                // the envelope at sharp edges) while its full cost is paid:
                // (n-1)*factor+1 dense points x 24 taps each, per epoch, per
                // pass. THE SKIP LAW (the honest boundary — the audit's
                // blanket stride>=2 would open ABSENT buckets below the
                // factor: stride 2 at factor 4 leaves half the buckets
                // unfilled, honest holes that look like data loss): skip
                // iff stride >= sincFactor — no bucket that was filled goes
                // absent, the envelope narrows only by the kernel's ringing
                // overshoot (the mirror's bound), and the readout rides the
                // EFFECTIVE factor so the R6-1 law stays coherent (the
                // cursor's kernel matches the drawn line's own).
                effSinc = (sincFactor > 1 && stride >= sincFactor) ? 1 : sincFactor;
                _lineSincFactor[line] = effSinc;   // R6-1: the EFFECTIVE factor THIS render draws
                // the per-epoch fold ranges, precomputed under the gate with
                // the same clamps the fold applies — the sample copy touches
                // exactly what the fold will read
                long ringStart = _mirrorStart[line];
                gLo = long.MaxValue;
                long gHi = long.MinValue;
                view.EnsureRangePool();
                long[] eLo = view.ELo;
                long[] eHi = view.EHi;
                for (int ei = 0; ei < ec; ei++)
                {
                    eLo[ei] = 0;
                    eHi[ei] = -1;   // empty until proven
                    MirrorEpoch ep = pool[ei];
                    if (ep.Dx <= 0) continue;
                    long eLast = (ei + 1 < ec ? pool[ei + 1].Start : total) - 1;
                    if (eLast < ep.Start || eLast < ringStart) continue;   // dead or fully evicted
                    long iHi = ep.Start + (long)Math.Floor((right - ep.X0) / ep.Dx + 1e-9);
                    if (iHi > eLast) iHi = eLast;
                    long iLo = ep.Start + (long)Math.Ceiling((left - ep.X0) / ep.Dx - 1e-9);
                    long floorIdx = ep.Start < ringStart ? ringStart : ep.Start;
                    if (iLo < floorIdx) iLo = floorIdx;
                    if (iHi < iLo) continue;   // the window misses this epoch
                    eLo[ei] = iLo;
                    eHi[ei] = iHi;
                    if (iLo < gLo) gLo = iLo;
                    if (iHi > gHi) gHi = iHi;
                }
                if (gHi < gLo) return;   // nothing in the window — the last drawn frame stands (the m<2 law)
                // the linear sample view: Samples[i] = gLo + i, the ring's
                // live span walked oldest-first in TWO memcpys (the growth
                // law's own seam — the hold stays tight)
                double[] ring = _mirrorY[line];
                long ringHead = _mirrorHead[line];
                int ringCap = ring.Length;
                int nSnap = (int)(gHi - gLo + 1);
                snap = view.EnsureSamples(nSnap);
                int slotLo = (int)((ringHead + (gLo - ringStart)) % ringCap);
                if (slotLo + nSnap <= ringCap)
                {
                    Array.Copy(ring, slotLo, snap, 0, nSnap);
                }
                else
                {
                    int first = ringCap - slotLo;
                    Array.Copy(ring, slotLo, snap, 0, first);
                    Array.Copy(ring, 0, snap, first, nSnap - first);
                }
                view.gLo = gLo;
                view.gHi = gHi;
            }
            double[] x = _windowX[line];
            double[] y = _windowY[line];
            // R4-3: the pair stays EXACT-LENGTH — series.Append takes
            // IEnumerable and enumerates the WHOLE array (no count overload
            // in this SciChart build), so a capacity buffer would hand it a
            // stale tail; the ladder above is what kills the churn. The
            // allocation now fires only on a ladder crossing.
            if (x == null || x.Length != pts)
            {
                x = new double[pts];
                y = new double[pts];
                _windowX[line] = x;
                _windowY[line] = y;
            }
            double[] bMin = _bucketMin[line];
            double[] bMax = _bucketMax[line];
            bool[] bHas = _bucketHas[line];
            // R4-3 (the R282ae capacity law, live again): the bucket scratch
            // is consumed by count-bounded loops — capacity with headroom,
            // never exact length; a growing window reuses the arrays until
            // the headroom runs out, the steady state allocates NOTHING.
            if (bMin == null || bMin.Length < buckets)
            {
                bMin = new double[buckets + (buckets >> 2) + 8];
                bMax = new double[bMin.Length];
                bHas = new bool[bMin.Length];
                _bucketMin[line] = bMin;
                _bucketMax[line] = bMax;
                _bucketHas[line] = bHas;
            }
            for (int b = 0; b < buckets; b++) bHas[b] = false;
            // R683: hoisted out of the legacy block below so the index
            // path and the legacy path write the SAME two locals. The
            // value is unchanged -- the ladder's double stride, the
            // window covered exactly whole (R4-3).
            double bucketSpan = strideR * foldDx;
            bool any = false;
            // ---- R683: the index draws, if it has earned it ------------
            // Eligibility is the SAME test the shadow uses below, because
            // drawing from a window the shadow never compared would be
            // drawing from an unproved path. If the index answers, the
            // per-sample loop underneath is skipped entirely -- that skip
            // IS the optimisation; running both would cost more than
            // either. A refusal may already have written some buckets --
            // FoldEpoch folds epoch by epoch and can give up on the third
            // one -- so the else arm below blanks the grid and resets
            // `any` before the legacy loop runs. That reset is the whole
            // safety of the refusal path: the legacy fold must start from
            // exactly the state it would have started from if the index
            // had never been asked.
            bool leiDrew = false;
            if (LeiMayDraw() && effSinc == 1
                && windowSamplesForLei >= LeiMinWindowSamples
                && windowSamplesForLei >= 4.0 * buckets * LiveEnvelopeIndex.BlockSize)
            {
                leiDrew = FoldWithLei(line, pool, view, left, right,
                    bucketSpan, buckets, bMin, bMax, bHas, ref any);
                if (leiDrew) Interlocked.Increment(ref _leiDrawn);
                else
                {
                    Interlocked.Increment(ref _leiDrawRefused);
                    // The refusal may have written buckets before it gave
                    // up. Clear them so the legacy fold starts from the
                    // same blank grid it always has.
                    for (int b = 0; b < buckets; b++) bHas[b] = false;
                    any = false;
                }
            }
            if (!leiDrew)
            {
            // R682e (F1): the legacy fold's own clock. Read unconditionally
            // -- a timestamp is two instructions and branching on whether
            // this frame will be sampled would make the measured path
            // differ from the drawn one.
            long foldStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            // R282at A2: the fold runs OUTSIDE the gate, on the snapshot —
            // the pool's epochs (pool), the precomputed per-epoch ranges
            // (ELo/EHi), and the linear sample view (snap/gLo) — the very
            // locals the gate filled above. The UI-owned scratch (buckets,
            // the run and sinc buffers, the window arrays) lives here
            // alone.
            long[] eLoArr = view.ELo;
            long[] eHiArr = view.EHi;
            // walk the epochs newest-first; every epoch that intersects the
            // window folds into the SAME bucket grid at its own true xs
            for (int ei = view.EpochCount - 1; ei >= 0; ei--)
            {
                if (eHiArr[ei] < eLoArr[ei]) continue;   // dead, evicted, Dx<=0, or missed — precomputed under the gate
                MirrorEpoch ep = pool[ei];
                long iLo = eLoArr[ei];
                long iHi = eHiArr[ei];
                long eLast = (ei + 1 < view.EpochCount ? pool[ei + 1].Start : view.Total) - 1;
                if (effSinc > 1)
                {   // F-row: effSinc — the skip law folded this epoch's RAW samples at stride >= factor
                    // display-only, PER EPOCH: the resample can never ring
                    // across a hole (the run is one contiguous wire segment)
                    int n = (int)(iHi - iLo + 1);
                    // R282ae (the capacity law): the window's intersection
                    // with the epoch drifts a sample or two per tick — the
                    // exact-length contract reallocated the run buffer (and
                    // the resampler's scratch below) EVERY tick. Capacity-
                    // check with headroom instead; steady state allocates
                    // NOTHING.
                    double[] run = _epochRun[line];
                    if (run == null || run.Length < n)
                    {
                        run = new double[n + (n >> 2) + 4];
                        _epochRun[line] = run;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        run[i] = snap[iLo - gLo + i];
                    }
                    int resCount;
                    double[] res = SincReconstruct.Resample(run, n, effSinc,
                        ref _epochSinc[line], out resCount);
                    double rx0 = ep.X0 + (iLo - ep.Start) * ep.Dx;
                    // R4-1 (the audit's sticky-bucket family): the dense
                    // step is THIS epoch's own Dx/factor — the values the
                    // resampler just produced interpolate the epoch's OWN
                    // samples, so their xs ride the epoch's OWN spacing.
                    // The old law stepped by foldDx (the NEWEST epoch's
                    // dx/factor): a rate change mid-run opens a new epoch
                    // at a new Dx with the history staying, and every
                    // older epoch's curve then time-scaled by
                    // dxNew/dxOld — its labels ran PAST its true end and
                    // GLUED its values into buckets that belong to other
                    // times (a full-height smear band at the seam that is
                    // in no data; the mirror's bench: Dx 1.0 -> 4.0 with
                    // sinc x4 paints the old epoch's 0.0 V two buckets
                    // deep into the new epoch's flat 10.0 V), and the
                    // other direction compressed it while the guard
                    // silently truncated the tail. The raw branch below
                    // always walked the epoch's own Dx — one law now.
                    double rdx = ep.Dx / effSinc;
                    for (int i = 0; i < resCount; i++)
                    {
                        double xv = rx0 + i * rdx;
                        if (xv < left || xv > right) continue;
                        // the epsilon law (the R282ab lesson, live again):
                        // a sample exactly ON a bucket boundary can come
                        // out 0.99999.. after the division — the truncating
                        // cast would fold it into the PREVIOUS bucket
                        int b = (int)((xv - left) / bucketSpan + 1e-9);
                        if (b < 0) b = 0;
                        if (b >= buckets) b = buckets - 1;
                        double v = res[i];
                        if (!bHas[b]) { bHas[b] = true; bMin[b] = v; bMax[b] = v; }
                        else
                        {
                            if (v < bMin[b]) bMin[b] = v;
                            if (v > bMax[b]) bMax[b] = v;
                        }
                        any = true;
                    }
                }
                else
                {
                    for (long g = iLo; g <= iHi; g++)
                    {
                        double xv = ep.X0 + (g - ep.Start) * ep.Dx;
                        // R4-2 (one boundary law): an x outside the window
                        // is SKIPPED here exactly as the sinc branch skips
                        // it — never GLUED into the edge bucket. The gate
                        // pre-clamps iLo/iHi to the window, so on honest
                        // inputs this guard changes nothing (the mirror's
                        // epsilon audit: every admitted index recomputes
                        // in-window within the gate's own 1e-9 margin) —
                        // it is the LAW, and the cast's clamp below stays
                        // as the FP-epsilon net it is (the R282ab lesson).
                        if (xv < left || xv > right) continue;
                        double v = snap[g - gLo];
                        int b = (int)((xv - left) / bucketSpan + 1e-9);   // the epsilon law (above)
                        if (b < 0) b = 0;
                        if (b >= buckets) b = buckets - 1;
                        if (!bHas[b]) { bHas[b] = true; bMin[b] = v; bMax[b] = v; }
                        else
                        {
                            if (v < bMin[b]) bMin[b] = v;
                            if (v > bMax[b]) bMax[b] = v;
                        }
                        any = true;
                    }
                }
                // older epochs are strictly older — once one sits wholly
                // left of the window, the rest cannot intersect it
                if (ep.X0 + (eLast - ep.Start) * ep.Dx <= left) break;
            }
            // ---- R682 (F1): the SHADOW comparison -----------------------
            // Everything above is the legacy fold and its result is what
            // gets drawn, here and in every mode this round ships. This
            // block runs the index over the SAME window into a second set
            // of arrays and compares, so the soak can answer the one
            // question that must be answered before the index may ever
            // draw: does it EVER disagree?
            //
            // A disagreement is not a tolerance question. Min and max are
            // ORDER STATISTICS -- no arithmetic is performed on a sample
            // value -- so the index either returns the identical double or
            // it has a bug. The comparison is therefore exact, and the
            // first mismatch trips the index off for the whole run.
            if (_leiMode != LeiModeOff && !_leiTripped && effSinc == 1
                && windowSamplesForLei >= LeiMinWindowSamples
                && windowSamplesForLei >= 4.0 * buckets * LiveEnvelopeIndex.BlockSize)
            {
                // R682e (F1): the pacer. Eligibility is decided above; this
                // decides whether an ELIGIBLE frame is actually spent. The
                // legacy fold's cost is measured here, around the work that
                // already happened, so the A/B compares the fold that drew
                // the frame against the index's answer for the same window
                // -- not a re-run on a warmed cache.
                if (LeiPaceAllows())
                {
                    _leiLegacyNsThisFrame = System.Diagnostics.Stopwatch.GetTimestamp()
                        - foldStartTicks;
                    ShadowCompareLei(line, pool, view,
                        left, right, bucketSpan, buckets, bMin, bMax, bHas, any);
                }
                else
                {
                    Interlocked.Increment(ref _leiSkipped);
                }
            }
            }   // R683: end of the legacy-fold branch (if (!leiDrew))
            if (!any) return;   // nothing in the window — the last drawn frame stands (the m<2 law)
            int w = 0;
            int filled = 0;
            for (int b = 0; b < buckets; b++)
            {
                if (bHas[b]) filled++;
                double xb = left + b * bucketSpan;
                x[w] = xb;
                y[w] = bHas[b] ? bMin[b] : double.NaN;   // the absent bucket — the honest hole
                w++;
                x[w] = xb;
                y[w] = bHas[b] ? bMax[b] : double.NaN;
                w++;
            }
            // R282at-B27: the coverage the EYES see — the filled fraction of
            // the window's own bucket grid (a tenth of the signal reads 0.10
            // here, whatever the axis believes). [-1] guards the math lines.
            if (line >= 0 && line < _lastDrawnCoverage.Length)
            {
                _lastDrawnCoverage[line] = buckets > 0 ? (double)filled / buckets : 0.0;
            }
            // R282at-B48 (the non-finite witness): count NaN/Inf in the payload
            // BEFORE any truncation — his «خط بی‌نهایت» observation suspects
            // uncontrolled data reaching the chart; this counter answers it
            // with a number the moment one rides the handoff (one-shot log).
            // R282at-B49 (the B48 lesson — his bench fired "2 of 456"): the
            // fold WRITES NaN pairs for ABSENT buckets by design (the honest
            // hole), so counting NaN in the final y counts our own holes
            // (his 2-of-456 was exactly one absent-bucket pair). The witness
            // now counts non-finite VALUES among FILLED buckets only — a
            // real NaN/Inf sample, never a hole marker.
            if (line >= 0)
            {
                int nonFinite = 0;
                int filledWitness = 0;
                for (int b = 0; b < buckets; b++)
                {
                    if (!bHas[b]) continue;
                    filledWitness++;
                    if (double.IsNaN(bMin[b]) || double.IsInfinity(bMin[b])
                        || double.IsNaN(bMax[b]) || double.IsInfinity(bMax[b]))
                    {
                        nonFinite++;
                    }
                }
                if (nonFinite > 0 && !_nonFiniteWitnessNamed)
                {
                    _nonFiniteWitnessNamed = true;
                    Core.Log.Warn("R282at-B49 witness: " + nonFinite + " of " + filledWitness + " FILLED buckets carry NaN/Inf VALUES (holes excluded) — real non-finite data reached the fold (his «خط بی‌نهایت», now counted as data, not holes).");
                }
            }
            var series = EnsureStreamSeries(line);
            if (SinkDrop)
            {
                // The payload arm rides the SAME single handoff site below
                // (the B23 four-site law is untouched): only the payload
                // shrinks — the locals are reassigned, the cached window
                // scratch arrays stay for the next rewrite.
                x = new double[] { x[0], x[1] };
                y = new double[] { y[0], y[1] };
            }
            // R282at-B23 (the V4 report's one real, applicable find — SciChart's
            // own batch law): Clear + Append inside ONE SuspendUpdates scope =
            // ONE atomic update and ONE invalidation per line per pass, and a
            // concurrent render can never observe the cleared-empty intermediate
            // state. The bare pair paid two invalidations × every line × every
            // pass for the whole project's life.
            using (series.SuspendUpdates())
            {
                series.Clear();
                if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                    Core.ScopeDiag.SiteRenderAppend, line, pts, buckets);   // R282at-B22: the per-rewrite census (the audit's own ask)
                AppendCapped(series, x, y, false, "rolling");   // GPT-F13: the boundary — pts <= budget by construction, the wrapper is the assert
            }
        }

        // R282at A2: the per-line snapshot view (see the MirrorView class
        // below) — the render's snapshot and the heal/reanchor snapshot
        // share it (both ride the UI thread; they are never concurrent
        // with each other)
        private MirrorView View(int line)
        {
            MirrorView v = _mirrorView[line];
            if (v == null)
            {
                v = new MirrorView();
                _mirrorView[line] = v;
            }
            return v;
        }

        /// <summary>R282at-B50 (his «منحنی هیسترزیس ... ساعتشون تحت تأثیر»
        /// verdict): the X-Y pair straight from the two lines' stream
        /// mirrors — paired on the WIRE'S OWN ABSOLUTE GRID INDEX (X[i] with
        /// Y[i] at the SAME device sample), the alignment the old private
        /// rings could not guarantee (they tail-aligned by COUNT: a wire gap
        /// on one channel left it behind and every pair below the gap
        /// skewed — the hysteresis/XY curve's timing drifted with every gap
        /// burst). The rings are index-dense with NaN at holes, so a hole on
        /// EITHER line breaks the pair honestly (a NaN seam, never a lie).
        /// Both leaf gates are held (fixed line order — the drain's writer
        /// takes one leaf at a time, so there is no ordering cycle); the
        /// hold is the budget-bounded value walk. Returns false while
        /// either line has no coherent mirror grid (the caller keeps its
        /// last drawn frame).</summary>
        /// <summary>R282at-B54 (the witness video's frozen pair): the last
        /// TrySnapshotXyPair call's outcome, as guard bits the census carries
        /// as xyg= — 0 never ran; 1 x==y; 2 line out of range; 4 a line's
        /// grid not uniform; 8 a line's grid linear; 16 a total below 2;
        /// 32 the common span below 2 samples (hi-lo&lt;1); 64 no ring; 128
        /// the pair DREW. The witness session froze at ser=400 for 10 s
        /// while tf=40/mir=100%/ep=1/1 — every static path and an exact
        /// port simulation yield n=window there, so the next session's
        /// census line names the guard on its own.</summary>
        public int LastXyGuardBits;

        public bool TrySnapshotXyPair(int xLine, int yLine, long windowSamples, int budget,
            out double[] xs, out double[] ys)
        {
            xs = null;
            ys = null;
            if (xLine == yLine || xLine < 0 || yLine < 0
                || xLine >= LineCount || yLine >= LineCount)
            {
                LastXyGuardBits = xLine == yLine ? 1 : 2;   // R282at-B54: 1 = same line, 2 = range
                return false;
            }
            int first = Math.Min(xLine, yLine);
            int second = Math.Max(xLine, yLine);
            lock (_mirrorGates[first]) lock (_mirrorGates[second])
            {
                if (!_gridUniform[xLine] || !_gridUniform[yLine])
                {
                    LastXyGuardBits = 4;   // R282at-B54: a line's grid not uniform
                    return false;
                }
                if (_gridLinear[xLine] || _gridLinear[yLine])
                {
                    LastXyGuardBits = 8;   // R282at-B54: a line's grid linear
                    return false;
                }
                long xTotal = _gridTotal[xLine];
                long yTotal = _gridTotal[yLine];
                if (xTotal < 2 || yTotal < 2)
                {
                    LastXyGuardBits = 16;   // R282at-B54: a total below 2
                    return false;
                }
                long xStart = _mirrorStart[xLine];
                long yStart = _mirrorStart[yLine];
                long lo = Math.Max(Math.Max(xStart, yStart),
                    Math.Max(xTotal, yTotal) - windowSamples);
                long hi = Math.Min(xTotal, yTotal) - 1;
                if (hi - lo < 1)
                {
                    LastXyGuardBits = 32;   // R282at-B54: the common span below 2 samples
                    return false;
                }
                long n = hi - lo + 1;
                int cap = Math.Max(2, budget);
                long stride = (n + cap - 1) / cap;
                if (stride < 1) stride = 1;
                int drawn = (int)((n + stride - 1) / stride);
                double[] ringX = _mirrorY[xLine];
                double[] ringY = _mirrorY[yLine];
                if (ringX == null || ringY == null)
                {
                    LastXyGuardBits = 64;   // R282at-B54: no ring yet
                    return false;
                }
                long headX = _mirrorHead[xLine];
                long headY = _mirrorHead[yLine];
                int capX = ringX.Length;
                int capY = ringY.Length;
                double[] outX = new double[drawn];
                double[] outY = new double[drawn];
                int w = 0;
                for (long i = lo; i <= hi; i += stride)
                {
                    int slotX = (int)((headX + (i - xStart)) % capX);
                    int slotY = (int)((headY + (i - yStart)) % capY);
                    double xv = ringX[slotX];
                    double yv = ringY[slotY];
                    if (double.IsNaN(xv) || double.IsInfinity(xv)
                        || double.IsNaN(yv) || double.IsInfinity(yv))
                    {
                        outX[w] = double.NaN;   // the honest seam — a hole on either line breaks the pair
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
                LastXyGuardBits = 128;   // R282at-B54: the pair drew
                return w >= 2;
            }
        }

        /// <summary>R282at-B54: the pair's grid state for the census —
        /// the two lines' absolute totals and ring starts, one coherent
        /// look under the same gates the snapshot takes. The witness
        /// session's frozen ser=400 with mir=100% is only nameable with
        /// these on the line.</summary>
        public void ReadXyGridState(int xLine, int yLine,
            out long totalX, out long totalY, out long startX, out long startY)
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

        /// <summary>R282at A2: the full-span snapshot — the rebuild and
        /// reanchor arm of the mirror gate law. Under the line's leaf
        /// gate: the scalars, the epoch table deep-copied into the view
        /// pool, and the WHOLE live span as a linear view (Samples[i] =
        /// gLo + i, gLo = the ring's start). False when there is no
        /// coherent mirror grid (the caller's own last-drawn state
        /// stands).</summary>
        private bool TrySnapshotMirrorAll(int line, MirrorView view)
        {
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line] || _gridLinear[line]) return false;
                view.Total = _gridTotal[line];
                view.Held = _mirrorCount[line];
                if (view.Total < 2 || view.Held < 2) return false;
                double[] ring = _mirrorY[line];
                if (ring == null) return false;
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                if (epochs == null || epochs.Count == 0) return false;
                MirrorEpoch[] pool = view.EnsureEpochPool();
                int ec = Math.Min(epochs.Count, pool.Length);
                for (int i = 0; i < ec; i++)
                {
                    MirrorEpoch src = epochs[i];
                    if (pool[i] == null) pool[i] = new MirrorEpoch();
                    pool[i].Start = src.Start;
                    pool[i].X0 = src.X0;
                    pool[i].Dx = src.Dx;
                }
                view.EpochCount = ec;
                long ringStart = _mirrorStart[line];
                int ringHead = _mirrorHead[line];
                int ringCap = ring.Length;
                int n = view.Held;
                double[] snap = view.EnsureSamples(n);
                int slotLo = ringHead % ringCap;
                if (slotLo + n <= ringCap)
                {
                    Array.Copy(ring, slotLo, snap, 0, n);
                }
                else
                {
                    int first = ringCap - slotLo;
                    Array.Copy(ring, slotLo, snap, 0, first);
                    Array.Copy(ring, 0, snap, first, n - first);
                }
                view.gLo = ringStart;
                view.gHi = ringStart + n - 1;
                return true;
            }
        }

        /// <summary>R267 (the before/after readability law): style one line
        /// — its colour, thickness and an optional dash pattern (WPF/SciChart
        /// POINTS, e.g. {4,3}; null = solid). The palette's fixed per-line
        /// colours cannot express "this trace is the reference/before" — a
        /// dashed thin line says it instantly, in every display mode.</summary>
        public void SetLineStroke(int line, byte r, byte g, byte b, double thickness, double[] dash)
        {
            CheckLine(line);
            _lines[line].Stroke = System.Windows.Media.Color.FromRgb(r, g, b);
            // R267a (his compiler's CS0266/CS0029 catch): SciChart's
            // FastLineRenderableSeries is NOT a WPF Shape — StrokeThickness
            // is INTEGER device pixels and StrokeDashArray a PLAIN double[]
            // (WPF's DoubleCollection is the Shape family's type; the
            // sandbox has no compiler, so the wrong family assumption
            // survived every static check — the R259a lesson again). The
            // thickness rounds to the nearest whole pixel, never below 1
            // (a hairline must stay visible); the dash array passes
            // through as-is.
            _lines[line].StrokeThickness = (int)Math.Max(1.0, Math.Round(thickness));
            _lines[line].StrokeDashArray = dash;
        }

        /// <summary>Append streaming samples to one line (time axis = absolute sample time).</summary>
        public void AppendStream(int line, double[] samples, double sampleRateHz)
        {
            AppendStream(line, samples, sampleRateHz, 0.0);
        }

        /// <summary>R236 (deskew): append with a per-channel time skew —
        /// the channel's calibration offset shifts ITS time grid only (the
        /// trace and the cursor readouts move; the other channels stay).
        /// This is the classic channel-deskew calibration.</summary>
        public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)
        {
            Interlocked.Increment(ref _appendCount);   // R253-c/R282at: the UPDATE side of the update:render ratio (Interlocked — the census Takes it cross-thread)
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }

            var series = EnsureStreamSeries(line);

            double t0 = _streamPosition[line] / sampleRateHz + tSkewSeconds;   // R236: the deskew offset rides the time grid
            double dt = 1.0 / sampleRateHz;
            double[] x = _streamScratchX[line];
            if (x == null || x.Length != samples.Length)
            {
                x = new double[samples.Length];
                _streamScratchX[line] = x;
            }
            for (int i = 0; i < samples.Length; i++)
            {
                x[i] = t0 + i * dt;
            }
            AppendCapped(series, x, samples, false, "legacy-append");   // GPT-F13: the boundary (this path appends per-chunk; each handoff honors the cap)
            _streamPosition[line] += samples.Length;
            MirrorAppend(line, samples, x[0], 1.0 / sampleRateHz);
            // R233 (the industrial-performance round): NO per-append nav
            // refresh — the 250 ms _overviewTimer is the region's owner (it
            // already throttles the overview repaint to the same cadence, so
            // an immediate UpdateNavRegion here bought NOTHING but 6 redundant
            // region walks per tick at 250 ticks/s). One line per tick was
            // still 1500 walks/s; now it is 4/s, and the minimap's visible
            // staleness is bounded by the repaint it already had.
        }

        /// <summary>R282at A3: the anchored append pair is RETIRED — the
        /// math line (their last caller) rides the MIRROR LAW now, exactly
        /// like the channels since R282y: the drain feeds the mirror only
        /// (FeedStreamMirror, the anchor IS the wire index) and the render
        /// tick rewrites the window (RenderStreamWindow). The BUG-016
        /// anchor discipline lives on inside FeedStreamMirror's
        /// wireStartIndex parameter — a gapped stream still never rides
        /// its own counter.</summary>

        private XyDataSeries<double, double> EnsureStreamSeries(int line)
        {
            // A caller can append without first calling BeginStream. Never
            // append live data into a prior file projection or retain its
            // no-resampling mode on the live series.
            if (_captureTraceMode[line])
            {
                RestoreCaptureTraceMode(line);
                _lines[line].DataSeries = null;
            }
            var series = _lines[line].DataSeries as XyDataSeries<double, double>;
            if (series == null)
            {
                // R282at-B13 (FIFO-ONCE): the mid-run retarget swap is GONE
                // — the R104c armor once swapped THIS line's series at the
                // rewrite's own moment, but the whole retarget class died
                // with the fixed ceiling (a run never swaps a series
                // mid-run); this branch is now the plain per-line fallback
                // (the rewrite that called us repopulates it from the
                // mirror, so no scrollback is lost).
                // R104c (catch #12): a PER-LINE FIFO. The old fallback called
                // BeginStream, which swapped EVERY line's series mid-stream —
                // the channels lost their FIFOs and scrollback, and SciChart's
                // in-flight render pass saw the six-series swap and threw
                // (the one-shot "first Apply" error). R251f: the SERIES rides
                // the render law's cap, while the grid bookkeeping (the nav/
                // overview history depth) stays at the MIRROR depth — the
                // scrollback the user pans through is the mirror's, not the
                // render series'.
                series = new XyDataSeries<double, double> { FifoCapacity = _renderFifoSeed };
                ApplyStreamDistributionLaw(series);
                _lines[line].DataSeries = series;
                _gridFifoCap[line] = _mirrorY[line] != null
                    ? _mirrorY[line].Length : StreamMirrorCapacity;   // R282aj: the horizon is the ring's own truth
            }
            return series;
        }

        /// <summary>R251h (the distribution law): the stream series is
        /// SORTED BY CONSTRUCTION — the envelope's anti-backward law
        /// guarantees strictly ascending X (the R251e board fix), and the
        /// exact path appends on a monotone time grid. DECLARING it (the
        /// official UserDefinedDistributionCalculator — verified against
        /// the repo's own SciChart 8.0.0.27737 DLLs: the class, the
        /// parameterless ctor and all three setters exist in
        /// SciChart.Charting.Model.DataSeries) switches SciChart onto its
        /// high-performance resampling algorithms (MinMaxWithUnevenSpacing
        /// — the pairs are not evenly spaced) and kills the per-append
        /// distribution scan. SciChart's own Data Performance Tips: when
        /// IsSortedAscending is false OR UNKNOWN, "the engine falls back
        /// to a no-resampling path that is orders of magnitude slower for
        /// large datasets" — the renderer side's last unexcluded suspect
        /// for the see-saw. The A/B verdict (the software renderer ran
        /// SLOWER on the board machine) already cleared the GPU; this
        /// closes the renderer-side question the honest way.</summary>
        private static void ApplyStreamDistributionLaw(XyDataSeries<double, double> series)
        {
            series.DataDistributionCalculator = new UserDefinedDistributionCalculator<double, double>
            {
                IsSortedAscending = true,   // proven by construction (the anti-backward law)
                IsEvenlySpaced = false,     // honest: the min/max pairs are not uniform
                ContainsNaN = true          // R282at-B13 (agent 1's F-12, fix-today): the empty buckets write REAL NaN pairs (the honest hole) — the declaration must not lie to the engine's kernel selection (the native side ships separate NaN and non-NaN paths)
            };
        }

        /// <summary>R282at A3: the anchored ENVELOPE append is RETIRED with
    /// its plain sibling — the math line rides the mirror law (the feed
    /// carries the anchor; RenderStreamWindow folds the min/max pairs
    /// itself, per epoch, holes honest). The R272 history lesson (a gapped
    /// stream must anchor on the caller's absolute index) is carried by
    /// FeedStreamMirror's wireStartIndex.</summary>

        /// <summary>R251f (the flow census): the deepest live render
        /// series — the growth instrument. If the per-frame cost scales
        /// with the series depth (the board round's ~15 FPS floor), this
        /// number climbing toward the FIFO capacity is the smoking gun
        /// the census line and the status readout (ser) watch live.</summary>
        public int MaxStreamPoints()
        {
            int max = 0;
            for (int i = 0; i < LineCount; i++)
            {
                var s = _lines[i].DataSeries as XyDataSeries<double, double>;
                if (s != null && s.Count > max) max = s.Count;
            }
            return max;
        }

        /// <summary>R282aj (his «پهنای بافر ایکس رو بیشتر نمی کنه ... بیشتر
        /// از یک ثانیه ... پهنای بافر ایکس هم میشه بیشتر کن»
        /// order): grow the truth ring IN PLACE — the held history
        /// copies forward into the bigger ring oldest-first from slot 0,
        /// so the (g - start) mapping every consumer reads is PRESERVED
        /// (render, cursor, overview all keep their xs); the epochs and
        /// the grid counters are global-index bookkeeping and move
        /// nothing. Nothing is dropped (the R282g law). A no-op when a
        /// line's ring already holds the ask; lines with no ring yet only
        /// remember the target (their first append allocates it — an
        /// unused line never pays).</summary>
        public void GrowStreamMirrorCapacity(int newCapacity)
        {
            if (newCapacity < MirrorCapacity) newCapacity = MirrorCapacity;
            if (newCapacity > MirrorMaxCapacity) newCapacity = MirrorMaxCapacity;
            // R282at A4/B (the grow fence to the single writer): the caller
            // posts the ASK — the per-line capacity target is the ask's
            // carrier (the pump's growth-notice pattern). The EXECUTOR is
            // the mirror's writer: while the drain worker is live it
            // executes the asks at its own chunk boundary (never
            // concurrent with its own appends); while no worker is live
            // the caller executes them itself (ExecuteMirrorGrowAsks).
            // Never both — the window nulls its worker only after
            // TeardownDevice's join.
            for (int line = 0; line < LineCount; line++)
            {
                Volatile.Write(ref _mirrorCapTarget[line], newCapacity);
            }
        }

        /// <summary>R282at part B (law 4): the grow arm's executor — the
        /// drain worker's tick head (the ring's writer, at its chunk
        /// boundary) or the UI knob when no worker is live. The seam copy
        /// runs under the line gate (part B's own hardening), so even a
        /// misrouted executor can never race an append — it can only
        /// waste one copy.</summary>
        public void ExecuteMirrorGrowAsks()
        {
            ApplyMirrorGrowAsks();
        }

        /// <summary>R282at A4: execute the posted capacity asks. The
        /// O(held) seam copy runs OUTSIDE the gate (the executor is the
        /// ring's single writer — nobody else can append mid-copy), and
        /// the gate holds only the O(1) swap (the reference + the head +
        /// the horizon). A no-op when a line's ring already holds the ask;
        /// lines with no ring yet only remember the target (their first
        /// append allocates it — an unused line never pays).</summary>
        private void ApplyMirrorGrowAsks()
        {
            for (int line = 0; line < LineCount; line++)
            {
                int newCapacity = Volatile.Read(ref _mirrorCapTarget[line]);
                if (newCapacity < MirrorCapacity) newCapacity = MirrorCapacity;
                double[] old = _mirrorY[line];
                if (old == null || old.Length >= newCapacity) continue;
                double[] grown = new double[newCapacity];   // the allocation stays outside the gate (no GC pressure under the lock)
                // R282at part B (law 4): the WHOLE seam copy moved under
                // the line gate. Part A read held/head and copied outside
                // it — safe as the UI's single executor, but part B's
                // drain worker appends under this same gate, and a
                // concurrent copy would read a torn held/head pair (one
                // sample misplaced at the wrap seam). The hold is one
                // O(held) memcpy per grow ask (<= ~8 ms at the 4M rung,
                // once per memory-depth change) — bounded and rare; the
                // appends wait, they never race.
                lock (_mirrorGates[line])
                {
                    // re-check under the gate: a concurrent executor may
                    // have already grown this line
                    double[] cur = _mirrorY[line];
                    if (cur != old || cur.Length >= newCapacity) continue;
                    long held = _mirrorCount[line];
                    long head = _mirrorHead[line];
                    // R282as (agent C F-14): the ring-seam copy — two
                    // Array.Copies instead of the per-element modulo walk
                    // (the walk was 8-40 ms of UI thread at the 4M rung,
                    // on every navigation gesture; the pump's own growth
                    // uses the same seam pattern).
                    if (head == 0)
                    {
                        Array.Copy(old, grown, (int)held);
                    }
                    else
                    {
                        int first = (int)Math.Min(held, old.Length - head);
                        Array.Copy(old, (int)head, grown, 0, first);
                        if (held > first)
                        {
                            Array.Copy(old, 0, grown, first, (int)(held - first));
                        }
                    }
                    _mirrorY[line] = grown;
                    if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                        Core.ScopeDiag.SiteMirrorGrow, line, old.Length, newCapacity);   // R282at-B22: the retention grow, watched
                    _mirrorHead[line] = 0;   // the oldest sample now sits at slot 0 — the (g - start) reads land on the copy
                    _gridFifoCap[line] = newCapacity;   // the visible horizon IS the retention
                    // R682 W6: the ring grew and head moved to 0, and the
                    // index needs NOTHING rebuilt -- it is keyed by the
                    // GLOBAL sample index, never by a ring slot. Only its
                    // own table is told the new depth so it can size itself
                    // once instead of growing block by block.
                    if (_lei[line] != null) _lei[line].Reserve(grown.Length);
                }
            }
        }

        /// <summary>R282at-B13 (the mitigation round, agent 3's verdict):
        /// FIFO-ONCE — the scope's live render series start at the fixed
        /// 2.10 Mpts ceiling and NEVER retarget mid-run. The R104c swap
        /// class (a fresh XyDataSeries per growing rung while the stateful
        /// native-backed resampler's cached geometry — FifoSize,
        /// LastFifoStartIndex, RenderableSeriesHash — outlives the arrays
        /// it describes) is dead, and so is the retarget's LOH storm: a
        /// 33.5 MB fresh allocation per line per growing rung, 128x
        /// over-allocated for the 16,384 points the budget law actually
        /// appends. The cost is constant and paid once per run: ~32 MB per
        /// line (67 MB at 2ch) against an observed 1.5 GB peak on the x64
        /// process. The other hosts keep the adaptive BeginStream law.</summary>
        public void BeginFixedFifoStream(int fifoCapacity)
        {
            BeginStream(fifoCapacity, RenderFifoMaxCapacity);
        }

        /// <summary>R282at-B20 (the external agents' find): the mid-run
        /// restart that KEEPS its series. The X-Y/Persistence → Y-T return
        /// used BeginFixedFifoStream — a FRESH XyDataSeries for every line
        /// while the run was LIVE, the very swap shape the R104c class
        /// named and B13's FIFO-ONCE law declared dead. The capacity law
        /// was honored (the fixed 2.10 Mpts ceiling) but the OBJECTS were
        /// swapped mid-run. This shape keeps the live series objects,
        /// clears their points, and resets the mirror grid under the
        /// gates — the fresh scrollback the mode return wants, with zero
        /// mid-run construction. A line not yet carrying a stream series
        /// at the fixed ceiling constructs one exactly as BeginStream
        /// does.</summary>
        public void RestartStreamKeepingSeries(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            _renderFifoSeed = RenderFifoMaxCapacity;
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                _streamPosition[i] = 0;
                var series = _lines[i].DataSeries as XyDataSeries<double, double>;
                if (series != null && series.FifoCapacity == RenderFifoMaxCapacity)
                {
                    using (series.SuspendUpdates())   // R282at-B23: the batch law, uniformly
                    {
                        series.Clear();   // the points die; the FIFO object stays — no swap, no native-side state to outlive anything
                    }
                }
                else
                {
                    series = new XyDataSeries<double, double>
                    {
                        FifoCapacity = RenderFifoMaxCapacity
                    };
                    ApplyStreamDistributionLaw(series);
                    _lines[i].DataSeries = series;
                }
                lock (_mirrorGates[i])
                {
                    _gridUniform[i] = false;   // the grid restarts at the next feed
                    _gridLinear[i] = false;
                    _gridTotal[i] = 0;
                    _gridFifoCap[i] = Math.Max(fifoCapacity,
                        _mirrorY[i] != null ? _mirrorY[i].Length : 0);   // the R282aj law, same as BeginStream: a grown ring keeps its depth
                    _mirrorCount[i] = 0;
                    _mirrorHead[i] = 0;
                    _mirrorStart[i] = 0;
                    if (_mirrorEpochs[i] != null) _mirrorEpochs[i].Clear();
                    if (_lei[i] != null) _lei[i].Reset();   // R682 W2: same law, the series-keeping restart
                }
            }
            _streaming = true;
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteStreamStart, fifoCapacity, RenderFifoMaxCapacity, 1);   // R282at-B22: the series-KEEPING restart (c=1)
            UpdateNavRegion();
        }

        /// <summary>R282at-B16 (agent 3's cheapest number): the line's
        /// OLDEST held mirror X — the coverage start. A hole inside the
        /// ring (a hidden channel's plateau, a feed gap) stretches that
        /// line's time coverage by the hole length; once the window asks
        /// for more than the coverage holds, the drawn START clips here
        /// while the END follows the live edge — the offset equals the
        /// hole length (run 2's CH2: hidden ~9 s, then starting 8.4-9.4 s
        /// early at the 100 s window). The census's xo= reads the spread
        /// of these across the visible lines.</summary>
        public double StreamOldestX(int line)
        {
            CheckLine(line);
            lock (_mirrorGates[line])
            {
                if (_mirrorCount[line] < 1) return double.NaN;
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                if (epochs == null || epochs.Count == 0) return double.NaN;
                long ringStart = _mirrorStart[line];
                for (int i = 0; i < epochs.Count; i++)
                {
                    MirrorEpoch ep = epochs[i];
                    long eLast = (i + 1 < epochs.Count ? epochs[i + 1].Start : _gridTotal[line]) - 1;
                    if (eLast < ringStart) continue;   // fully evicted epoch
                    if (ep.Dx <= 0) return double.NaN;
                    long idx = ep.Start >= ringStart ? ep.Start : ringStart;
                    return ep.X0 + (idx - ep.Start) * ep.Dx;
                }
                return double.NaN;
            }
        }

        /// <summary>R282aj: the truth ring's held count (the census's
        /// mir= reads the worst visible channel's fill).</summary>
        public long StreamMirrorHeld(int line)
        {
            CheckLine(line);
            lock (_mirrorGates[line])   // R282at A2: a census read — one coherent look
            {
                return _mirrorY[line] == null ? 0 : _mirrorCount[line];
            }
        }

        /// <summary>Leave stream mode (lines keep their last data until replaced/cleared).</summary>
        public void EndStream()
        {
            _streaming = false;
        }

        /// <summary>True while in stream mode.</summary>

        /// <summary>Detach one line's data (that line goes blank; the others keep theirs).</summary>
        public void ClearLine(int line)
        {
            CheckLine(line);
            RestoreCaptureTraceMode(line);
            if (_parametricSeries != null) _parametricSeries[line] = null;   // R234
            DropStaticCache(line);                                           // R685
            _lines[line].DataSeries = null;
            InvalidateMirror(line);
            UpdateNavRegion();
        }

        /// <summary>R255-a (the channel continuity law, BUG-013): show or
        /// hide one line WITHOUT touching its data — the mid-run channel
        /// toggle is display-only (the series keeps its FIFO; the channel
        /// keeps streaming into the measurements and the census). Verified
        /// against the shipped SciChart build: IsVisible lives on
        /// BaseRenderableSeries (get/set in the DLL's metadata), inherited
        /// by every FastLineRenderableSeries here.</summary>
        /// <summary>R282at-B14 (the B30-a dump verdict): the chart's
        /// automation peer is SUPPRESSED — return null and the UIA tree
        /// walk prunes this element's subtree (R282at-B20 honesty: a child
        /// Control — the chart's own surface — can still fabricate its own
        /// peer through non-tree routes such as element-from-point; the
        /// detector below counts THIS element's asks, not the surface's). The dump put the corruption
        /// boundary inside the automation neighborhood (a dead
        /// AutomationPeer[64], then 24 zeroed bytes where an object head
        /// should be, then a live MARKED AutomationPeer[128] carrying the
        /// SAME children — a UIA walk rebuilding children lists 64->128
        /// DURING the run, in gen0, while the bench churned). WPF builds
        /// peers ONLY when an automation client asks — so every ask this
        /// counter logs is a live UIA walk of our tree: the detector and
        /// the mitigation in one. Returning null is WPF's own documented
        /// shape (FrameworkElement's default IS null — only Control
        /// subclasses fabricate peers); an instrument chart's plot area
        /// has no accessibility semantics worth a crashing process.</summary>
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {
            long ask = Interlocked.Increment(ref _automationPeerAsks);
            if (ask == 1 || ask == 10 || ask == 100 || ask % 1000 == 0)
            {
                Core.Log.Info("automation peer ask #" + ask.ToString(CultureInfo.InvariantCulture)
                    + " for the chart — suppressed (R282at-B14: the UIA walk detector)");
            }
            return null;   // R282at-B14: no peer, no subtree walk, no children arrays
        }

        public void SetLineVisible(int line, bool visible)
        {
            CheckLine(line);
            if (_lines[line].IsVisible == visible) return;   // R282at-B13 (agent 3): redundant IsVisible writes are lifecycle churn — the B11 re-sync and the run-start sync both land here
            _lines[line].IsVisible = visible;
        }

        /// <summary>Detach all data (chart goes blank; nothing is retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                if (_parametricSeries != null) _parametricSeries[i] = null;  // R234
                DropStaticCache(i);                                          // R685
                _lines[i].DataSeries = null;
                _streamPosition[i] = 0;
                InvalidateMirror(i);
            }
            _streaming = false;
            UpdateNavRegion();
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
        // R227: every annotation label carries a solid dark chip (the theme's
        // DefaultTextAnnotationBackground proves the property) — a label must
        // stay readable ON the trace, and labels must never stack into an
        // unreadable smudge.
        private static readonly Brush LabelChipBackground = CreateFrozen(0xE6, 0x1E, 0x1E, 0x24);
        private static readonly SolidColorBrush MarkerRegionBrush = CreateFrozen(0xFF, 0x7A, 0x00);
        private static readonly SolidColorBrush MarkerTextBrush = CreateFrozen(0xE8, 0xE8, 0xEC);

        private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static SolidColorBrush CreateFrozen(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        // R263 (the annotation-group law — his «مارکرهای آبی جابجا نمی‌شن» +
        // the mask regions that vanished): ClearMarkers used to be
        // Chart.Annotations.Clear() — it wiped EVERYTHING, including the
        // A/B CURSOR lines (dragging died: the annotation under the pointer
        // was destroyed every frame) and whatever another part of the same
        // render had just drawn. Each marker FAMILY now owns a TRACKED
        // group; setting a family replaces ITS OWN group only, and
        // ClearMarkers clears the marker families — NEVER the cursors.
        private readonly System.Collections.Generic.List<AnnotationBase> _pointMarkerAnnotations =
            new System.Collections.Generic.List<AnnotationBase>();
        // Independent owners (for example Scope search and mask failures)
        // must not replace each other's point markers on each refresh.
        private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<AnnotationBase>> _namedPointMarkerAnnotations =
            new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<AnnotationBase>>(StringComparer.Ordinal);
        private readonly System.Collections.Generic.List<AnnotationBase> _regionAnnotations =
            new System.Collections.Generic.List<AnnotationBase>();
        private readonly System.Collections.Generic.List<AnnotationBase> _guideAnnotations =
            new System.Collections.Generic.List<AnnotationBase>();

        private void RemoveAnnotationGroup(System.Collections.Generic.List<AnnotationBase> group)
        {
            for (int i = 0; i < group.Count; i++)
            {
                Chart.Annotations.Remove(group[i]);
            }
            group.Clear();
        }

        /// <summary>
        /// Draw point markers: one dashed vertical line per time position
        /// with its label pinned near the top of the viewport. R263: each
        /// call REPLACES this family's own group (no stacking, and the
        /// cursors/regions/guides are untouched).
        /// </summary>
        public void SetPointMarkers(double[] times, string[] labels)
        {
            SetPointMarkersCore(times, labels, _pointMarkerAnnotations);
        }

        /// <summary>Replace one explicitly named point-marker owner, leaving
        /// other named owners, the default point family, regions, guides and
        /// cursors alone. Each owner has its own display cap.</summary>
        public void SetPointMarkers(string owner, double[] times, string[] labels)
        {
            if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("A marker owner is required.", "owner");
            if (times == null || labels == null) throw new ArgumentNullException("times");
            if (times.Length != labels.Length) throw new ArgumentException("times/labels must have equal length.");
            System.Collections.Generic.List<AnnotationBase> group;
            if (!_namedPointMarkerAnnotations.TryGetValue(owner, out group))
            {
                group = new System.Collections.Generic.List<AnnotationBase>();
                _namedPointMarkerAnnotations.Add(owner, group);
            }
            SetPointMarkersCore(times, labels, group);
        }

        private void SetPointMarkersCore(double[] times, string[] labels,
            System.Collections.Generic.List<AnnotationBase> group)
        {
            if (times == null || labels == null) throw new ArgumentNullException("times");
            if (times.Length != labels.Length)
            {
                throw new ArgumentException("times/labels must have equal length.");
            }
            RemoveAnnotationGroup(group);
            // R53 (the V2 audit's S9-05, degree-2): THE CHART OWNS THE
            // CAP. The lane assignment below is O(count^2 * lanes) and
            // every marker is TWO SciChart annotations — the search path
            // hands the fires of a WHOLE deep window (thousands on a
            // chatter capture), and past a few hundred the chart crawls
            // and the UI freezes (the mirror's witness: 236,964,098 lane
            // comparisons at N=5000 under the old law). At most
            // MaxPointMarkers markers are placed — the FIRST ones, time
            // order preserved — and ONE honest "+N more" chip (in this
            // same family group) names the rest. At or below the cap the
            // behavior is bit-identical to the old law.
            const int MaxPointMarkers = 200;
            int hiddenMarkers = times.Length > MaxPointMarkers
                ? times.Length - MaxPointMarkers : 0;
            int count = Math.Min(times.Length, MaxPointMarkers);
            // R282k (his verdict — «مارکرها روی همدیگی میفتن … خودش
            // تشخیص بده بر حسب اینکه چقدر از هم فاصله دارن و متنشون رو
            // بالا پایین کن که روی همدیگه نیفتن روی پیک قبلی یا بعدی»):
            // the R282i order-cycle (i%5) assumed markers five apart in
            // ORDER are five apart in X — clustered peaks (or a wide
            // delta chip) still collided, and a 3.5% lane pitch is
            // VERTICALLY overlapping on a short chart anyway (a 17 px chip
            // on a 400 px chart is 4.3%). The lanes are now assigned by
            // the markers' MEASURED X DISTANCE: each chip claims the
            // horizontal span its text will actually occupy (chars x the
            // 11 px glyph width, relative to the surface), and takes the
            // LOWEST lane whose placed chips it does not touch — close
            // neighbours never share a lane, far-apart markers always do,
            // and the lane pitch is one full chip in PIXELS (no vertical
            // overlap at any chart height). Labels own at most the top
            // 45% of the chart; a pile-up beyond that takes the
            // least-crowded lane (density beats falling off the chart).
            double xMin, xMax;
            if (!TryGetVisibleXRange(out xMin, out xMax))
            {
                xMin = double.PositiveInfinity;
                xMax = double.NegativeInfinity;
                // R53: the fallback span describes the DRAWN markers (the
                // hidden ones are not on the chart).
                for (int i = 0; i < count; i++)
                {
                    if (times[i] < xMin) xMin = times[i];
                    if (times[i] > xMax) xMax = times[i];
                }
                if (!(xMax > xMin))
                {
                    xMin -= 0.5;
                    xMax += 0.5;
                }
            }
            double spanInv = 1.0 / (xMax - xMin);
            double surfaceWidth = Chart.ActualWidth > 50 ? Chart.ActualWidth
                : ActualWidth > 50 ? ActualWidth : 800.0;
            double surfaceHeight = Chart.ActualHeight > 50 ? Chart.ActualHeight
                : ActualHeight > 50 ? ActualHeight : 400.0;
            const double pxPerChar = 6.6;   // the 11 px chip font's average glyph
            const double chipPx = 19.0;     // the 11 px chip's height incl. padding
            double lanePitch = chipPx / surfaceHeight;
            const double topMargin = 0.02;
            int maxLane = Math.Max(0, (int)Math.Floor((0.45 - topMargin) / lanePitch));

            var left = new double[count];
            var right = new double[count];
            var lane = new int[count];
            for (int i = 0; i < count; i++)
            {
                double relX = (times[i] - xMin) * spanInv;
                double halfChip = ((labels[i] ?? "").Length * pxPerChar + 12.0)
                    / (2.0 * surfaceWidth);
                left[i] = relX - halfChip;
                right[i] = relX + halfChip;
            }
            for (int i = 0; i < count; i++)
            {
                int chosen = -1;
                for (int l = 0; l <= maxLane && chosen < 0; l++)
                {
                    bool free = true;
                    for (int j = 0; j < i; j++)
                    {
                        if (lane[j] == l && left[i] < right[j] && left[j] < right[i])
                        {
                            free = false;
                            break;
                        }
                    }
                    if (free) chosen = l;
                }
                if (chosen < 0)
                {
                    // the pile-up fallback: the least-crowded lane in the
                    // span (a dense cluster must still place its chips)
                    int occupancy = int.MaxValue;
                    for (int l = 0; l <= maxLane; l++)
                    {
                        int crowd = 0;
                        for (int j = 0; j < i; j++)
                        {
                            if (lane[j] == l && left[i] < right[j] && left[j] < right[i]) crowd++;
                        }
                        if (crowd < occupancy)
                        {
                            occupancy = crowd;
                            chosen = l;
                        }
                    }
                }
                lane[i] = chosen;
            }

            for (int i = 0; i < count; i++)
            {
                var line = new VerticalLineAnnotation
                {
                    X1 = times[i],
                    Stroke = MarkerLineBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                };
                Chart.Annotations.Add(line);
                group.Add(line);
                // R227: stacked labels at the same height fell on each other —
                // each marker gets its OWN lane plus a solid chip so the
                // text reads over the trace.
                var chip = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = times[i],
                    Y1 = topMargin + lane[i] * lanePitch,
                    Text = labels[i] ?? "",
                    Foreground = MarkerTextBrush,
                    Background = LabelChipBackground,
                    FontSize = 11,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(chip);
                group.Add(chip);
            }
            if (hiddenMarkers > 0)
            {
                // R53: the honest overflow notice — pinned to the
                // top-right corner (fully relative, never tied to a data
                // X), in the SAME family group (cleared with the rest).
                var moreChip = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.Relative,
                    X1 = 0.99,
                    Y1 = 0.02,
                    Text = "+" + hiddenMarkers.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                        + " more markers not shown",
                    Foreground = MarkerTextBrush,
                    Background = LabelChipBackground,
                    FontSize = 11,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Right,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(moreChip);
                group.Add(moreChip);
            }
        }

        /// <summary>R263: clear ONLY the point-marker family (the cursors,
        /// the regions and the guides are other families' business).</summary>
        public void ClearPointMarkers()
        {
            RemoveAnnotationGroup(_pointMarkerAnnotations);
        }

        /// <summary>Clear just the specified named point-marker owner.</summary>
        public void ClearPointMarkers(string owner)
        {
            if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("A marker owner is required.", "owner");
            System.Collections.Generic.List<AnnotationBase> group;
            if (_namedPointMarkerAnnotations.TryGetValue(owner, out group))
            {
                RemoveAnnotationGroup(group);
                _namedPointMarkerAnnotations.Remove(owner);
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
            RemoveAnnotationGroup(_regionAnnotations);   // R263: replace THIS family only
            for (int i = 0; i < starts.Length; i++)
            {
                var startLine = new VerticalLineAnnotation
                {
                    X1 = starts[i],
                    Stroke = MarkerRegionBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 2, 3 }
                };
                Chart.Annotations.Add(startLine);
                _regionAnnotations.Add(startLine);
                var endLine = new VerticalLineAnnotation
                {
                    X1 = ends[i],
                    Stroke = MarkerRegionBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 2, 3 }
                };
                Chart.Annotations.Add(endLine);
                _regionAnnotations.Add(endLine);
                var regionChip = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = 0.5 * (starts[i] + ends[i]),
                    Y1 = 0.02 + i * 0.035,
                    Text = labels[i] ?? "",
                    Foreground = MarkerRegionBrush,
                    Background = LabelChipBackground,
                    FontSize = 11,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(regionChip);
                _regionAnnotations.Add(regionChip);
            }
        }

        /// <summary>R263: clear ONLY the region family.</summary>
        public void ClearRegionMarkers()
        {
            RemoveAnnotationGroup(_regionAnnotations);
        }

        /// <summary>Remove the marker FAMILIES (point markers, regions,
        /// guides) — R263: NEVER the A/B cursors (the old
        /// Annotations.Clear() killed the cursor lines mid-drag: his
        /// «مارکرهای آبی جابجا نمی‌شن»). The scope's restore-after-clear
        /// workarounds stay valid (restoring a cursor that was never
        /// removed is a no-op).</summary>
        public void ClearMarkers()
        {
            RemoveAnnotationGroup(_pointMarkerAnnotations);
            foreach (System.Collections.Generic.List<AnnotationBase> group in _namedPointMarkerAnnotations.Values)
                RemoveAnnotationGroup(group);
            _namedPointMarkerAnnotations.Clear();
            RemoveAnnotationGroup(_regionAnnotations);
            RemoveAnnotationGroup(_guideAnnotations);
        }

        // ------------------------------------------------------------------
        // R226 guides: static dashed HORIZONTAL reference lines with
        // left-pinned labels (the seam gauge: the midline + the table's
        // start/end values — the lines that LAND ON EACH OTHER when the
        // loop is continuous). Same verified annotation API as the
        // cursors (HorizontalLineAnnotation + TextAnnotation with
        // AnnotationCoordinateMode.RelativeX). ADDITIVE — ClearMarkers
        // clears them with everything else.
        // ------------------------------------------------------------------
        private static readonly SolidColorBrush GuideMidBrush = CreateFrozen(0x9E, 0x9E, 0xA6);   // gray
        private static readonly SolidColorBrush GuideStartBrush = CreateFrozen(0x4E, 0xC9, 0xB0); // teal
        private static readonly SolidColorBrush GuideEndBrush = CreateFrozen(0xFF, 0x7A, 0x00);   // orange

        /// <summary>Draw static dashed horizontal guide lines: one per
        /// value, its label pinned at the left edge (above the line when
        /// labelAbove[i], below it otherwise — so a coincident start/end
        /// pair stays readable). The first three lines carry the house
        /// colours mid/start/end; later ones reuse the last. ADDITIVE —
        /// call <see cref="ClearMarkers"/> first for a clean slate.</summary>
        public void SetHorizontalGuides(double[] ys, string[] labels, bool[] labelAbove)
        {
            if (ys == null || labels == null || labelAbove == null)
                throw new ArgumentNullException("ys");
            if (ys.Length != labels.Length || ys.Length != labelAbove.Length)
                throw new ArgumentException("ys/labels/labelAbove must have equal length.");
            RemoveAnnotationGroup(_guideAnnotations);   // R263: replace THIS family only
            SolidColorBrush[] brushes = new SolidColorBrush[]
            {
                GuideMidBrush, GuideStartBrush, GuideEndBrush
            };
            for (int i = 0; i < ys.Length; i++)
            {
                SolidColorBrush brush = brushes[i < brushes.Length ? i : brushes.Length - 1];
                var guide = new HorizontalLineAnnotation
                {
                    Y1 = ys[i],
                    Stroke = brush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 }
                };
                Chart.Annotations.Add(guide);
                _guideAnnotations.Add(guide);
                // R227: the three labels used to pile up at the SAME left
                // edge (mid/start/end sit at nearly the same value on a
                // sine) — each guide gets its OWN horizontal slot (left,
                // quarter, half, ...) so two labels can never fully overlap,
                // whatever the values do. The label stays GLUED to its
                // line's value (data Y), so it tracks every zoom.
                double slot = 0.005 + 0.24 * (i < 4 ? i : 3);
                var guideChip = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = slot,
                    Y1 = ys[i],
                    Text = labels[i] ?? "",
                    Foreground = brush,
                    Background = LabelChipBackground,
                    FontSize = 11,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = labelAbove[i] ? VerticalAnchorPoint.Bottom : VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(guideChip);
                _guideAnnotations.Add(guideChip);
            }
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

        /// <summary>
        /// Pin the X axis to a fixed range. R66: the write is ECHO-MARKED —
        /// the chart knows this range came from code (a window's live
        /// windowing), not from the user, so it never counts as a user view
        /// change. Auto-range is switched off so the range is deterministic.
        /// </summary>
        /// <summary>R282at-B27: the last fold's filled-bucket fraction for
        /// one line (1.0 = the window is fully covered; 0.1 = the thin
        /// trace his eyes reported). The census carries it as cov=.</summary>
        public bool TryGetDrawnCoverage(int line, out double fraction)
        {
            fraction = 0.0;
            if (line < 0 || line >= _lastDrawnCoverage.Length) return false;
            fraction = _lastDrawnCoverage[line];
            return true;
        }

        public void SetXRange(double min, double max)
        {
            // R282at-B22 (the audit's F3): `max <= min` is NaN-BLIND (every
            // NaN comparison is false) — a NaN/Infinity pair sailed through
            // to the axis and the native side behind it. Finite and ordered,
            // or the honest throw.
            if (double.IsNaN(min) || double.IsNaN(max)
                || double.IsInfinity(min) || double.IsInfinity(max)
                || max <= min)
                throw new ArgumentOutOfRangeException("max",
                    "the X range must be finite and ordered — NaN/Infinity are the native axis's poison");
            PushXRange(min, max);
        }

        /// <summary>Pin the Y axis to a fixed range (turn Y auto-range off first).</summary>
        public void SetYRange(double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max)   // R282at-B22: the same finite-and-ordered law
                || double.IsInfinity(min) || double.IsInfinity(max)
                || max <= min) throw new ArgumentOutOfRangeException("max");
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(min, max);
        }

        /// <summary>R180: set relative top/bottom auto-range padding around Y data extents
        /// (default 0.12 = 12% above Max and 12% below Min).</summary>
        public void SetYMarginFraction(double minFraction, double maxFraction)
        {
            if (double.IsNaN(minFraction) || double.IsInfinity(minFraction) || minFraction < 0.0) minFraction = 0.0;
            if (double.IsNaN(maxFraction) || double.IsInfinity(maxFraction) || maxFraction < 0.0) maxFraction = 0.0;
            ((NumericAxis)Chart.YAxis).GrowBy = new SciChart.Data.Model.DoubleRange(minFraction, maxFraction);
        }

        // ------------------------------------------------------------------
        // R198 (the chart epoch, wave 1): TITLED AXES + SI TICKS + ZOOM
        // THAT STICKS. The analysis windows' complaint, three roots:
        //   * the axes carried no units and no prefixes (near-zero
        //     values printed a bare "0") — SetAxisStyle titles the
        //     axes and routes the ticks through the mirror-pinned
        //     EngineeringFormat (Si/Plain/LogDecade styles);
        //   * the XAML default AutoRange="Always" fought every wheel
        //     zoom (the zoom sprang back — "controlling it is very
        //     hard") — AutoStickyZoom turns auto-range OFF the moment
        //     the user takes the view (wheel or rubber band), and adds
        //     double-click-to-fit (ZoomExtentsModifier);
        //   * the scope windows had the ZoomToolbar, the analysis
        //     windows did not — the windows now overlay it.
        // Opt-in on purpose: the scope's live windowing and the FFT
        // analyzer keep today's behavior untouched.
        // ------------------------------------------------------------------
        private bool _autoStickyZoom;
        private bool _zoomExtentsWired;

        /// <summary>Title the axes and pick each axis's tick style
        /// (Plain = dB/deg/samples, Si = decade prefixes, LogDecade =
        /// the axis data is log10(x) and the tick shows 10^x in SI).
        /// Pass null to leave a title untouched.</summary>
        public void SetAxisStyle(string xTitle, string yTitle,
            AxisTickStyle xTicks, AxisTickStyle yTicks)
        {
            var xa = (NumericAxis)Chart.XAxis;
            var ya = (NumericAxis)Chart.YAxis;
            // AxisCore.AxisTitle (the string) - NOT "Title": the shipped v8
            // XML docs carry TitleFontSize/TitleFontWeight but no plain
            // Title; an exact-word doc check, not a grep prefix (R198a)
            if (xTitle != null) xa.AxisTitle = xTitle;
            if (yTitle != null) ya.AxisTitle = yTitle;
            // R270: the SI ticks carry the axis's UNIT — parsed from the
            // title's "(...)" ("Time (s)" -> "s"; "Frequency (Hz)" ->
            // "Hz"): every gridline reads "2 ms"/"5 kHz", so cell-to-cell
            // measuring never leaves the graticule.
            xa.LabelProvider = new EngineeringLabelProvider(xTicks, UnitOfTitle(xa.AxisTitle));
            ya.LabelProvider = new EngineeringLabelProvider(yTicks, UnitOfTitle(ya.AxisTitle));
        }

        /// <summary>R270: the unit inside a title's parentheses, if any —
        /// "Time (s)" gives "s"; a title without parentheses gives "".</summary>
        private static string UnitOfTitle(object title)
        {
            string text = title as string;
            if (text == null) return "";
            int open = text.IndexOf('(');
            int close = text.IndexOf(')');
            if (open < 0 || close <= open + 1 || close - open > 8) return "";
            return text.Substring(open + 1, close - open - 1);
        }

        // R200: the scatter mode's original strokes (per line, cached
        // on the first switch so SetScatterMode(false) restores them).
        // SciChart's Stroke/Fill are COLOR (a struct - the R200a machine
        // catch: five CS0029s from handing Brushes to Color slots), so
        // the "unset" state rides a separate bool, never a null.
        private readonly Color[] _scatterOriginalStrokes = new Color[LineCount];
        private readonly bool[] _scatterStrokeSaved = new bool[LineCount];

        /// <summary>R200 (the modulation epoch): switch one line to
        /// SCATTER mode — the connecting polyline hides and every point
        /// renders as a 5 px ellipse (the constellation view). The
        /// marker keeps the line's own colour; passing on=false
        /// restores the original stroke and removes the marker.
        /// Verified v8 API: BasePointMarker.Fill/Stroke/StrokeThickness,
        /// IPointMarker.Width/Height, BaseRenderableSeries.PointMarker,
        /// EllipsePointMarker (exact-word matches in the shipped XML
        /// docs — the R198a rule).</summary>
        public void SetScatterMode(int line, bool on)
        {
            CheckLine(line);
            var series = _lines[line];
            if (on)
            {
                if (!_scatterStrokeSaved[line])
                {
                    _scatterOriginalStrokes[line] = series.Stroke;
                    _scatterStrokeSaved[line] = true;
                }
                Color colour = _scatterOriginalStrokes[line];
                series.PointMarker = new EllipsePointMarker
                {
                    Width = 5,
                    Height = 5,
                    Fill = colour,
                    Stroke = colour,
                    StrokeThickness = 1
                };
                series.Stroke = Colors.Transparent;
            }
            else
            {
                series.PointMarker = null;
                if (_scatterStrokeSaved[line])
                {
                    series.Stroke = _scatterOriginalStrokes[line];
                }
            }
        }

        /// <summary>Switch whether NaN values render as gaps (needed for stem plots,
        /// histograms, Nyquist/Root-Locus branches, and spec-mask polygons).</summary>
        public void SetGapMode(int line, bool gaps)
        {
            CheckLine(line);
            _lines[line].DrawNaNAs = gaps ? LineDrawMode.Gaps : LineDrawMode.ClosedLines;
        }

        /// <summary>When true, the first user zoom input (wheel,
        /// rubber band) switches both axes off AutoRange so the view
        /// STICKS, and double-click fits all data again. Default
        /// false — the live scope behavior is unchanged.</summary>
        public bool AutoStickyZoom
        {
            get { return _autoStickyZoom; }
            set
            {
                _autoStickyZoom = value;
                if (value && !_zoomExtentsWired)
                {
                    _zoomExtentsWired = true;
                    var group = Chart.ChartModifier as ModifierGroup;
                    if (group != null)
                    {
                        // double-click = fit (the scope's other affordance)
                        group.ChildModifiers.Add(new ZoomExtentsModifier());
                    }
                }
            }
        }

        private void OnStickyWheel(object sender, MouseWheelEventArgs e)
        {
            if (_autoStickyZoom) SetAxisAutoRange(false, false);
            if (_enableMouseDragPan && e.Delta != 0)
            {
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double factor = e.Delta > 0 ? 0.8 : 1.25;
                if (ctrl && !shift)
                {
                    double x0, x1;
                    if (TryGetVisibleXRange(out x0, out x1) && x1 > x0)
                    {
                        double nx0, nx1;
                        ZoomMath.ZoomRange(x0, x1, factor, out nx0, out nx1);
                        _navX.ViewFromAxis(nx0, nx1);
                        PushXRange(nx0, nx1);
                        RaiseUserViewChanged();
                        e.Handled = true;
                    }
                }
                else if (shift && !ctrl)
                {
                    double y0, y1;
                    if (TryGetVisibleYRange(out y0, out y1) && y1 > y0)
                    {
                        double ny0, ny1;
                        ZoomMath.ZoomRange(y0, y1, factor, out ny0, out ny1);
                        ((NumericAxis)Chart.YAxis).AutoRange = AutoRange.Never;
                        SetYRange(ny0, ny1);
                        RaiseUserViewChanged();
                        e.Handled = true;
                    }
                }
            }
        }

        private void OnStickyLeftDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // the rubber band starts with a press: the view is the user's now
            if (_autoStickyZoom) SetAxisAutoRange(false, false);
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
            // R264 (his «این مارکرهای آبی روی اسپکتروم واقعاً مزخرفن … تکون
            // هم نمی‌خورن» — ROOT): this used to RemoveCursors() and RECREATE
            // the annotations on EVERY call. The FFT window calls it on every
            // live frame, so the annotation under his pointer was destroyed
            // before a drag could ever take — the cursors were undraggable
            // while live (and worked the moment he stopped: no renders, no
            // recreation). When the SHAPE is unchanged the existing lines
            // are simply MOVED (the watcher glues the labels); recreation
            // happens only when the shape itself changes.
            bool haveV = _cursorLineA != null && _cursorLineB != null;
            bool haveH = _cursorLineC != null && _cursorLineD != null;
            if (vertical == haveV && horizontal == haveH && (vertical || horizontal))
            {
                if (vertical)
                {
                    _cursorLineA.X1 = timeA;
                    _cursorLineB.X1 = timeB;
                }
                if (horizontal)
                {
                    _cursorLineC.Y1 = voltageC;
                    _cursorLineD.Y1 = voltageD;
                }
                return;
            }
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
                    Background = LabelChipBackground,
                    FontSize = 11,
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
                    Background = LabelChipBackground,
                    FontSize = 11,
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
                    Background = LabelChipBackground,
                    FontSize = 11,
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
                    Background = LabelChipBackground,
                    FontSize = 11,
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
        // R224: the FREEHAND EDIT HOOK — the arb editor's draw-on-chart.
        // The chart owns the pixel->data translation (its axes know the
        // ranges and the plot-area origin); the host owns the table. The
        // SciChart API used here is the shipped-XML-doc-verified set:
        // AxisBase.GetCurrentCoordinateCalculator() -> ICoordinateCalculator
        // .GetDataValue(pixel), and the surface's AxisArea margins for the
        // plot-area origin (pure WPF ActualWidth/ActualHeight).
        // SetEditMode(true): left-drag stops zooming (the rubber-band
        // modifier is disabled; the wheel stays live) and every pointer
        // hop raises FreehandEdit with DATA coordinates. The stroke starts
        // on mouse-down (IsStrokeStart = true) and ends on mouse-up.
        // ==================================================================

        /// <summary>One pointer hop of a draw stroke, in data coordinates.</summary>
        public sealed class FreehandEditEventArgs : EventArgs
        {
            /// <summary>The X (time) value under the pointer, in seconds.</summary>
            public double TimeSec;
            /// <summary>The Y (value) under the pointer.</summary>
            public double Value;
            /// <summary>True on the FIRST hop of a stroke (mouse-down).</summary>
            public bool IsStrokeStart;
        }

        /// <summary>Raised for every pointer hop while the edit mode is on
        /// and the left button is down.</summary>
        public event EventHandler<FreehandEditEventArgs> FreehandEdit;

        private bool _editMode;
        private bool _editWired;
        private bool _strokeActive;

        /// <summary>Switch left-drag between zoom (off) and draw (on).</summary>
        public void SetEditMode(bool enabled)
        {
            _editMode = enabled;
            if (enabled && !_editWired)
            {
                _editWired = true;
                Chart.PreviewMouseLeftButtonDown += OnEditDown;
                Chart.PreviewMouseMove += OnEditMove;
                Chart.PreviewMouseLeftButtonUp += OnEditUp;
            }
            SetZoomModifierEnabled(!enabled);
            _strokeActive = false;
        }

        /// <summary>The rubber-band zoom must not fight the pencil; the
        /// wheel zoom and the fit stay live either way.</summary>
        private void SetZoomModifierEnabled(bool on)
        {
            var group = Chart.ChartModifier as ModifierGroup;
            if (group == null) return;
            foreach (var child in group.ChildModifiers)
            {
                var rubber = child as RubberBandXyZoomModifier;
                if (rubber != null) rubber.IsEnabled = on;
            }
        }

        private void OnEditDown(object sender, MouseButtonEventArgs e)
        {
            if (!_editMode) return;
            double t, v;
            if (!EditPointToData(e, out t, out v)) return;
            _strokeActive = true;
            Chart.CaptureMouse();
            RaiseEdit(t, v, true);
            e.Handled = true;
        }

        private void OnEditMove(object sender, MouseEventArgs e)
        {
            if (!_editMode || !_strokeActive) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _strokeActive = false;
                return;
            }
            double t, v;
            if (!EditPointToData(e, out t, out v)) return;
            RaiseEdit(t, v, false);
            e.Handled = true;
        }

        private void OnEditUp(object sender, MouseButtonEventArgs e)
        {
            if (!_editMode || !_strokeActive) return;
            _strokeActive = false;
            try
            {
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            }
            catch (Exception)
            {
                // capture was already lost — the stroke simply ends
            }
            e.Handled = true;
        }

        /// <summary>Pixel -> data: the pointer position relative to the
        /// surface, shifted by the plot-area origin (the axis margins),
        /// through each axis' current coordinate calculator.</summary>
        private bool EditPointToData(MouseEventArgs e, out double t, out double v)
        {
            t = 0;
            v = 0;
            try
            {
                Point p = e.GetPosition(Chart);
                double originX = Chart.AxisAreaLeft.ActualWidth;
                double originY = Chart.AxisAreaTop.ActualHeight;
                var xCalc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                var yCalc = ((NumericAxis)Chart.YAxis).GetCurrentCoordinateCalculator();
                if (xCalc == null || yCalc == null) return false;
                t = xCalc.GetDataValue(p.X - originX);
                v = yCalc.GetDataValue(p.Y - originY);
                return !double.IsNaN(t) && !double.IsInfinity(t)
                    && !double.IsNaN(v) && !double.IsInfinity(v);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void RaiseEdit(double t, double v, bool start)
        {
            EventHandler<FreehandEditEventArgs> handler = FreehandEdit;
            if (handler != null)
            {
                handler(this, new FreehandEditEventArgs { TimeSec = t, Value = v, IsStrokeStart = start });
            }
        }

        // ==================================================================
        // R66: NAVIGATION — every zoom/pan gesture goes through the Core
        // NavigationModel (mirror71-verified): a REGION (the retained
        // capture) and a WINDOW (what the chart shows). The CAPTURE
        // OVERVIEW strip under the chart shows both (multi-view): drag the
        // window to pan, drag its edges to resize, double-click to fit.
        // Live windows listen to UserViewChanged (freeze their per-tick
        // window writes) and ViewFit (resume following).
        // ==================================================================

        /// <summary>Samples retained per line in stream mode (the scrollback depth).</summary>
        public const int StreamMirrorCapacity = 131072;
        /// <summary>R282aj: the mirror's memory ceiling — 4M samples =
        /// 32 MB per line; beyond it the window under-fills HONESTLY (the
        /// census's mir= names the shortfall).</summary>
        public const int MirrorMaxCapacity = 4 * 1024 * 1024;
        /// <summary>R282aj: the render FIFO's ceiling — 2M points = 32 MB
        /// per line (the span rewrite appends 2 per bucket; the budget law
        /// keeps the ask at or below it at every profile).</summary>
        public const int RenderFifoMaxCapacity = 2 * 1024 * 1024;

        /// <summary>The user moved the view (zoom/pan) — live windows freeze their writes.</summary>
        public event EventHandler UserViewChanged;

        /// <summary>Fit was requested — live windows resume following their data.</summary>
        public event EventHandler ViewFit;

        /// <summary>Show the capture overview strip (default: on). R262
        /// (ENF's FPS report: «اون مینی چارت پایینش داره هزینه رندر ایجاد
        /// می‌کنه … FPS می‌گیره»): turning it OFF also STOPS the 250 ms
        /// overview timer — a hidden strip must cost NOTHING (the envelope
        /// rebuild over a deep rolling buffer was real per-tick render
        /// work).</summary>
        public bool IsOverviewVisible
        {
            get { return _overviewVisible; }
            set
            {
                _overviewVisible = value;
                if (OverviewHost != null)
                {
                    OverviewHost.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                    if (value)
                    {
                        if (IsLoaded) _overviewTimer.Start();
                        // R268 (his FFT-overview verdict: «بار اول می‌زنمشون
                        // چیزی نشون نمی‌ده، باید بزنم بردارم و دوباره بزنم»):
                        // the strip was Collapsed — its envelope throttle
                        // budget is meaningless (and its canvas had no
                        // size), so the first show must always draw the
                        // ENVELOPE, not just the rect. The old path drew at
                        // zero width, consumed the dirty flag, and the 250
                        // ms timer then idled ("not dirty") until the user
                        // toggled a SECOND time — exactly his symptom.
                        _lastEnvelopeRedraw = DateTime.MinValue;
                        RedrawOverview();
                    }
                    else
                    {
                        _overviewTimer.Stop();
                        _overviewDirty = false;   // no repaint debt while hidden
                    }
                }
            }
        }
        private bool _overviewVisible = false;

        private readonly NavigationModel _navX = new NavigationModel();
        private double _axisXMin, _axisXMax;               // the live view window (display truth)
        private double _pushedXMin = double.NaN;           // echo suppression: the range WE pushed
        private double _pushedXMax = double.NaN;
        // R234 (the industrial-perf law): exactly ONE overview-rect redraw
        // per pushed range. The VisibleRangeChanged handler draws it when
        // the event fires synchronously; _rectSerial records that; the
        // trailing call in PushXRange runs only when it did not (the old
        // code drew the rect TWICE per push — every rolling tick).
        private int _pushSerial;
        private int _rectSerial = -1;
        // R234: ONE parametric series per line, REUSED (the old path built
        // a fresh XyDataSeries on every SetParametricData call — up to
        // 250 new series objects per second in X-Y mode).
        private XyDataSeries<double, double>[] _parametricSeries;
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

        // R104d (catch #13): the array must carry ONE COLOUR PER LINE —
        // R104 added line 5 but this array kept five: the FIRST data on
        // line 5 made the overview envelope pass OverviewLineColors[5] and
        // throw exactly ONCE. R123b (catch #27, same class): LineCount
        // rose to 7 with the mask envelope line — the seventh entry is the
        // mask red, matching Line6.
        private static readonly Color[] OverviewLineColors =
        {
            Color.FromRgb(0xFF, 0x7A, 0x00), Color.FromRgb(0x00, 0xC8, 0xD8),
            Color.FromRgb(0x7A, 0xC8, 0x20), Color.FromRgb(0xFF, 0x3D, 0xA8),
            Color.FromRgb(0x9A, 0xA0, 0xAE), Color.FromRgb(0xB4, 0x8C, 0xFF),
            Color.FromRgb(0xFF, 0x17, 0x44)
        };

        private static Brush MakeFrozen(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>Zoom one step in around the viewport centre (X via the model, Y with it).</summary>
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

        /// <summary>R214: pan vertically by a fraction of the window
        /// height (+ = up). This method has lived here un-wired since the
        /// nav wave (the class never declared IVerticalPanChart, so the
        /// toolbar's Y buttons never appeared); R214 declares the interface
        /// and enables the buttons — panning TAKES the view (Y auto-range
        /// off), "fit" hands it back to the data.</summary>
        public void PanY(double fractionOfHeight)
        {
            double yMin, yMax;
            if (!TryGetVisibleYRange(out yMin, out yMax)) return;
            double delta = fractionOfHeight * (yMax - yMin);
            ((NumericAxis)Chart.YAxis).AutoRange = AutoRange.Never;
            SetYRange(yMin + delta, yMax + delta);
            RaiseUserViewChanged();
        }

        /// <summary>Fit all data again and resume live following.</summary>
        public void ZoomExtents()
        {
            _navX.Follow();
            SetAxisAutoRange(true, true);
            EventHandler fit = ViewFit;
            if (fit != null) fit(this, EventArgs.Empty);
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
            // the vertical axis zooms with the same step (R65 behaviour)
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
            RaiseUserViewChanged();
        }

        private void PushXRange(double min, double max)
        {
            var axis = (NumericAxis)Chart.XAxis;
            _pushedXMin = min;
            _pushedXMax = max;
            _pushSerial++;
            axis.AutoRange = AutoRange.Never;
            axis.VisibleRange = new SciChart.Data.Model.DoubleRange(min, max);
            _axisXMin = min;
            _axisXMax = max;
            // R234: the VisibleRangeChanged handler already redrew the rect
            // (it fires on the assignment above) — draw it here only when
            // it did not, so a push costs exactly ONE rect redraw.
            if (_rectSerial != _pushSerial) RedrawOverviewRect();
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

            // R179: opt-in Logic-Analyzer-parity 2D drag-pan + axis-selective
            // wheel zoom + double-click fit (enabled via EnableMouseDragPan).
            Chart.PreviewMouseDown += OnInteractiveMouseDown;
            Chart.PreviewMouseMove += OnInteractiveMouseMove;
            Chart.PreviewMouseUp += OnInteractiveMouseUp;
            Chart.LostMouseCapture += delegate { _dragPanActive = false; };
        }

        private bool _enableMouseDragPan;
        private bool _dragPanActive;
        private bool _dragZoomMode;
        private Point _dragPanStartPt;
        private double _dragPanStartX0, _dragPanStartX1;
        private double _dragPanStartY0, _dragPanStartY1;
        private double _dragZoomAnchorX, _dragZoomAnchorY;
        private MouseButton _dragPanButton;

        /// <summary>R179 / R180: unified workbench mouse ergonomics —
        /// Left-drag (or Middle-drag) smoothly pans in 2D (X + Y),
        /// Right-drag (or Ctrl+drag) smoothly zooms In/Out around the cursor,
        /// Shift+Left-Drag keeps rubber-band box zoom, Wheel zooms, and
        /// Double-Click fits all data with vertical headroom.</summary>
        public bool EnableMouseDragPan
        {
            get { return _enableMouseDragPan; }
            set
            {
                _enableMouseDragPan = value;
                if (RubberBandModifier != null)
                {
                    RubberBandModifier.IsEnabled = !value;
                }
            }
        }

        private static bool HitEditableAnnotation(DependencyObject hit)
        {
            DependencyObject cur = hit;
            while (cur != null)
            {
                var ann = cur as AnnotationBase;
                if (ann != null && ann.IsEditable) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnInteractiveMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_enableMouseDragPan || _editMode) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (RubberBandModifier != null)
            {
                RubberBandModifier.IsEnabled = shift && !ctrl;
            }
            if (e.ChangedButton == MouseButton.Left && shift && !ctrl)
            {
                return; // Shift + Left-drag = rubber-band box zoom
            }
            if (e.ChangedButton == MouseButton.Left && !ctrl && HitEditableAnnotation(e.OriginalSource as DependencyObject))
            {
                return; // Let draggable cursors move freely
            }
            if (e.ChangedButton == MouseButton.Left && !ctrl && e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left
                && e.ChangedButton != MouseButton.Right
                && e.ChangedButton != MouseButton.Middle)
            {
                return;
            }
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1))
            {
                return;
            }
            Point grab = e.GetPosition(Chart);
            double fx = Math.Max(0.0, Math.Min(1.0, grab.X / Math.Max(1.0, Chart.ActualWidth)));
            double fy = Math.Max(0.0, Math.Min(1.0, 1.0 - (grab.Y / Math.Max(1.0, Chart.ActualHeight))));
            try
            {
                var xCalc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                var yCalc = ((NumericAxis)Chart.YAxis).GetCurrentCoordinateCalculator();
                if (xCalc != null && yCalc != null)
                {
                    double axX = xCalc.GetDataValue(grab.X);
                    double axY = yCalc.GetDataValue(grab.Y);
                    if (!double.IsNaN(axX) && !double.IsInfinity(axX) && axX >= x0 && axX <= x1)
                    {
                        fx = (x1 > x0) ? (axX - x0) / (x1 - x0) : 0.5;
                    }
                    if (!double.IsNaN(axY) && !double.IsInfinity(axY) && axY >= y0 && axY <= y1)
                    {
                        fy = (y1 > y0) ? (axY - y0) / (y1 - y0) : 0.5;
                    }
                }
            }
            catch (Exception) { }
            _dragPanActive = true;
            // R180 unified drag law: Right-drag (or Ctrl + drag) = 2D Zoom In/Out; Left-drag = 2D Pan.
            _dragZoomMode = (e.ChangedButton == MouseButton.Right) || ctrl;
            _dragPanButton = e.ChangedButton;
            _dragPanStartPt = grab;
            _dragPanStartX0 = x0;
            _dragPanStartX1 = x1;
            _dragPanStartY0 = y0;
            _dragPanStartY1 = y1;
            _dragZoomAnchorX = x0 + fx * (x1 - x0);
            _dragZoomAnchorY = y0 + fy * (y1 - y0);
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnInteractiveMouseMove(object sender, MouseEventArgs e)
        {
            if (!_enableMouseDragPan || !_dragPanActive) return;
            bool stillPressed =
                (_dragPanButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed) ||
                (_dragPanButton == MouseButton.Right && e.RightButton == MouseButtonState.Pressed) ||
                (_dragPanButton == MouseButton.Middle && e.MiddleButton == MouseButtonState.Pressed);
            if (!stillPressed)
            {
                _dragPanActive = false;
                _dragZoomMode = false;
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
                return;
            }
            double w = Math.Max(40.0, Chart.ActualWidth - 60.0);
            double h = Math.Max(40.0, Chart.ActualHeight - 36.0);
            Point now = e.GetPosition(Chart);
            double dxPx = now.X - _dragPanStartPt.X;
            double dyPx = now.Y - _dragPanStartPt.Y;
            double xSpan = _dragPanStartX1 - _dragPanStartX0;
            double ySpan = _dragPanStartY1 - _dragPanStartY0;
            if (_dragZoomMode)
            {
                // Right-drag / Ctrl+drag: drag Right (+dx) zooms IN on X; drag Up (-dy) zooms IN on Y.
                if (xSpan > 0)
                {
                    double xFactor = Math.Exp(-dxPx / 240.0);
                    double newXSpan = Math.Max(1e-12, Math.Min(1e12, xSpan * xFactor));
                    double anchorFracX = (_dragZoomAnchorX - _dragPanStartX0) / xSpan;
                    double nx0 = _dragZoomAnchorX - anchorFracX * newXSpan;
                    double nx1 = nx0 + newXSpan;
                    if (!double.IsNaN(nx0) && !double.IsInfinity(nx0)
                        && !double.IsNaN(nx1) && !double.IsInfinity(nx1) && nx1 > nx0)
                    {
                        _navX.ViewFromAxis(nx0, nx1);
                        PushXRange(nx0, nx1);
                    }
                }
                if (ySpan > 0)
                {
                    double yFactor = Math.Exp(dyPx / 240.0);
                    double newYSpan = Math.Max(1e-9, Math.Min(1e9, ySpan * yFactor));
                    double anchorFracY = (_dragZoomAnchorY - _dragPanStartY0) / ySpan;
                    double ny0 = _dragZoomAnchorY - anchorFracY * newYSpan;
                    double ny1 = ny0 + newYSpan;
                    if (!double.IsNaN(ny0) && !double.IsInfinity(ny0)
                        && !double.IsNaN(ny1) && !double.IsInfinity(ny1) && ny1 > ny0)
                    {
                        ((NumericAxis)Chart.YAxis).AutoRange = AutoRange.Never;
                        SetYRange(ny0, ny1);
                    }
                }
                RaiseUserViewChanged();
                e.Handled = true;
                return;
            }
            if (xSpan > 0)
            {
                double shiftX = -dxPx / w * xSpan;
                double nx0 = _dragPanStartX0 + shiftX;
                double nx1 = _dragPanStartX1 + shiftX;
                _navX.ViewFromAxis(nx0, nx1);
                PushXRange(nx0, nx1);
            }
            if (ySpan > 0)
            {
                double shiftY = dyPx / h * ySpan;
                ((NumericAxis)Chart.YAxis).AutoRange = AutoRange.Never;
                SetYRange(_dragPanStartY0 + shiftY, _dragPanStartY1 + shiftY);
            }
            RaiseUserViewChanged();
            e.Handled = true;
        }

        private void OnInteractiveMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragPanActive || e.ChangedButton != _dragPanButton) return;
            _dragPanActive = false;
            _dragZoomMode = false;
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnXVisibleRangeChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            if (Chart == null || OverviewCanvas == null) return;
            double a, b;
            if (!TryGetRangeValues(e.NewVisibleRange, out a, out b)) return;
            _axisXMin = a;
            _axisXMax = b;
            RedrawOverviewRect();
            _rectSerial = _pushSerial;                 // R234: this push's rect is drawn
            if (IsEchoOfPush(a, b)) return;            // our own / a window's programmatic write
            // R282at-B54 (the witness video — the empty X-Y, three entries
            // in three: 11:43:08, 11:45:29, 11:46:09, each with "View:
            // frozen" 63-89 ms after the switch): a range change while
            // AutoRange is STILL Always is the ENGINE's own fit — a user
            // zoom cannot survive under Always (the engine re-fits it on
            // the next pass). The old law flipped the axis to Never HERE,
            // so the X-Y switch's own SetAxisAutoRange(true,true) re-fit
            // — arriving over a chart ClearAll had just emptied: no push
            // echo, the nav region dead, LooksLikeAutoRange false — killed
            // the very auto-range it had asked for and pinned the X axis
            // at the stale Y-T TIME range (the render fence named x
            // [176.412 .. 176.912] s). The Lissajous, its X in VOLTS
            // (~±1.4), drew five orders of magnitude off-screen: the
            // empty X-Y with ser>0. The engine's own fits now pass
            // through untouched; a zoom still takes the axis the moment
            // the axis is manual (Never), which is the only state a
            // user zoom can genuinely own.
            if (((NumericAxis)Chart.XAxis).AutoRange == AutoRange.Always) return;   // R282at-B54: the engine's own fit — not a user zoom
            UpdateNavRegion();                          // the region may have grown just now
            if (LooksLikeAutoRange(a, b)) return;       // the auto-range engine, not the user
            // A genuine user zoom (rubber band / mouse wheel on the surface):
            // make it STICK (auto off) and announce it.
            var axis = (NumericAxis)Chart.XAxis;
            if (axis.AutoRange != AutoRange.Never) axis.AutoRange = AutoRange.Never;
            _navX.ViewFromAxis(a, b);
            RaiseUserViewChanged();
        }

        private static bool TryGetRangeValues(SciChart.Data.Model.IRange range, out double a, out double b)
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

        /// <summary>R282ae (the stale-pan law): does the X view sit where
        /// the last programmatic push left it? A view-change event with
        /// the X range UNTOUCHED (a Y pan, a resize) is not an X
        /// navigation — the rolling adopter must not re-derive its history
        /// offset from a range the stream tick itself set against an older
        /// live edge: each such event silently ADDED the un-pushed data
        /// advance (a whole tick's worth — 16 ms at his bench) to the
        /// standing offset, the creeping X-shift no gesture explained.
        /// Only a REAL X move adopts.</summary>
        public bool XViewMatchesPush()
        {
            double a, b;
            return TryGetVisibleXRange(out a, out b)
                && IsEchoOfPush(a, b);
        }

        // ------------------------------------------------------------------
        // Region (the retained capture span) — O(LineCount)
        // ------------------------------------------------------------------
        private void UpdateNavRegion()
        {
            double lo = double.PositiveInfinity;
            double hi = double.NegativeInfinity;
            for (int i = 0; i < LineCount; i++)
            {
                double latestX, spanSeconds;
                if (TryGetDrawnWindow(i, out latestX, out spanSeconds))
                {
                    double x0 = latestX - spanSeconds;
                    if (x0 < lo) lo = x0;
                    if (latestX > hi) hi = latestX;
                }
            }
            if (lo == double.PositiveInfinity || hi <= lo) _navX.SetRegion(0.0, 0.0);
            else _navX.SetRegion(lo, hi - lo);
            long sig = 17;
            sig = sig * 31 + BitConverter.DoubleToInt64Bits(_navX.Base);
            sig = sig * 31 + BitConverter.DoubleToInt64Bits(_navX.Span);
            for (int i = 0; i < LineCount; i++) sig = sig * 31 + _gridTotal[i];
            sig = sig * 31 + Interlocked.Read(ref _dataSerial);   // R282h/R282at: same geometry, new data -> repaint (Interlocked.Read — cross-thread)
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
        // Overview drawing (throttled envelope + cheap viewport rect)
        // ------------------------------------------------------------------
        private void RedrawOverview()
        {
            if (!_overviewVisible || OverviewCanvas == null) return;
            // R268: no layout yet (the host just left Collapsed — the canvas
            // measures zero): draw NOTHING and KEEP the dirty flag. The old
            // path "drew" into a zero-width canvas, consumed the dirty flag,
            // and the timer idled forever — the first-check blank. The
            // canvas's SizeChanged fires the moment it gets a real size and
            // draws for real.
            if (OverviewCanvas.ActualWidth <= 0 || OverviewCanvas.ActualHeight <= 0)
            {
                _overviewDirty = true;
                return;
            }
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

        private void RedrawOverviewEnvelope()
        {
            // R251g (the census's phase maximum): the overview envelope is
            // a PERIODIC GUEST on the UI thread (a canvas rebuild every
            // >= 200 ms per line) — its per-second worst cost lands in the
            // census line (ovmax), so a dip with fmax high and ovmax high
            // names this guest in one read.
            long phase0 = System.Diagnostics.Stopwatch.GetTimestamp();
            RedrawOverviewEnvelopeInner();
            double phaseMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - phase0)
                / System.Diagnostics.Stopwatch.Frequency;
            if (phaseMs > _overviewEnvelopeMaxMs) _overviewEnvelopeMaxMs = phaseMs;
        }

        private double _overviewEnvelopeMaxMs;

        private long _frameStartTicks;      // R251j: this frame's Rendering stamp
        private double _drawMaxMs;          // R251j: the worst chart draw this second

        /// <summary>R252-c (BUG-001/002): the chart's own life rides the
        /// static render hook — subscribe on Loaded (idempotently: the -=
        /// first makes a double-Loaded impossible to double-charge) and
        /// start the overview timer with the visible life, never with the
        /// constructor (a chart that is built but never shown now costs
        /// nothing at all).</summary>
        private void OnChartLifecycleLoaded(object sender, System.Windows.RoutedEventArgs e)
        {
            CompositionTarget.Rendering -= OnFrameStartForDraw;   // idempotent re-subscribe
            CompositionTarget.Rendering += OnFrameStartForDraw;
            // R264: the timer follows the VISIBILITY — a chart created with
            // the overview OFF (the FFT's default) must never start it.
            if (_overviewVisible)
            {
                _overviewTimer.Start();
            }
        }

        /// <summary>R252-c (BUG-001/002): Unloaded fires on window close AND
        /// on tab switches — release the STATIC render hook (the one that
        /// kept every closed chart alive forever) and stop the 4 Hz overview
        /// timer. The frame stamp is cleared so a re-load's first Rendered
        /// cannot be measured against a stale pre-unload stamp (a bogus
        /// giant dmax).</summary>
        private void OnChartLifecycleUnloaded(object sender, System.Windows.RoutedEventArgs e)
        {
            CompositionTarget.Rendering -= OnFrameStartForDraw;
            _overviewTimer.Stop();
            _frameStartTicks = 0;
        }

        private void OnFrameStartForDraw(object sender, EventArgs e)
        {
            _frameStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        private void OnChartRendered(object sender, EventArgs e)
        {
            _renderCount++;   // R253-c: the RENDER side of the update:render ratio
            if (_frameStartTicks == 0) return;
            double ms = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - _frameStartTicks)
                / System.Diagnostics.Stopwatch.Frequency;
            if (ms > _drawMaxMs) _drawMaxMs = ms;
        }

        // R253-c (the FPS forensics round): the update:render ratio meters.
        // _appendCount ticks once per AppendStream CALL (one per line per
        // slice — the drain's per-slice appends); _renderCount ticks once
        // per actual chart RENDER (the surface's Rendered event). Their
        // per-second ratio answers the round's central redundancy
        // question: how much update work the renderer COALESCES versus how
        // much it repeats. Both are plain int counters on the UI thread —
        // zero allocation, zero timing disturbance.
        private int _appendCount;
        private int _renderCount;

        /// <summary>R253-c: AppendStream calls since the last read
        /// (read-and-reset by the census heartbeat).</summary>
        public int TakeAppendCount()
        {
            return Interlocked.Exchange(ref _appendCount, 0);   // R282at A2: the census Takes cross-thread
        }

        /// <summary>R253-c: actual chart renders since the last read
        /// (read-and-reset by the census heartbeat).</summary>
        public int TakeRenderCount()
        {
            return Interlocked.Exchange(ref _renderCount, 0);   // R282at A2: the same shape as its sibling
        }

        /// <summary>R251j: the worst CHART DRAW (Rendering -> Rendered) in
        /// the last second, ms — read-and-reset by the window's census
        /// heartbeat. The separator: dmax big while the app phases are
        /// small = the time is SciChart's draw itself.</summary>
        public double TakeDrawMaxMs()
        {
            double v = _drawMaxMs;
            _drawMaxMs = 0;
            return v;
        }

        /// <summary>R251g: the worst overview-envelope redraw in the last
        /// second (ms) — read-and-reset by the window's census heartbeat.</summary>
        public double TakeOverviewEnvelopeMaxMs()
        {
            double v = _overviewEnvelopeMaxMs;
            _overviewEnvelopeMaxMs = 0;
            return v;
        }

        private void RedrawOverviewEnvelopeInner()
        {
            var canvas = OverviewCanvas;
            canvas.Children.Clear();
            _viewportRect = null;
            double w = canvas.ActualWidth;
            double h = canvas.ActualHeight;
            if (w < 24 || h < 12 || _navX.Span <= 0) return;

            int columns = Math.Max(1, (int)Math.Floor(w));
            var colMin = new double[columns];
            var colMax = new double[columns];
            var colHas = new bool[columns];

            for (int line = 0; line < LineCount; line++)
            {
                // R282at-B22 (the audit's F1, fixed): this read rode NO
                // gate while the drain worker mutated the same scalars and
                // the ring — a torn multi-field read on a 250 ms UI timer.
                // The whole per-line walk now rides the line's leaf gate
                // (two strided passes = tens of microseconds; the leaf-hold
                // law holds), and the canvas draw stays outside as ever.
                double lineMin = double.PositiveInfinity;
                double lineMax = double.NegativeInfinity;
                // R54 (S10-05) snapshot locals (declared here, assigned in
                // the gate — the CS0136 law)
                int snapCount = 0;
                int epochCount = 0;
                double gridX0Snap = 0;
                double gridDxSnap = 0;
                lock (_mirrorGates[line])
                {
                    if (_lines[line].DataSeries == null || !_gridUniform[line]) continue;
                    long total = _gridTotal[line];
                    if (total < 2) continue;
                    double dx = _gridDx[line];
                    if (dx <= 0) continue;
                    long visibleLo = _gridFifoCap[line] > 0
                        ? total - Math.Min(total, _gridFifoCap[line])
                        : 0;
                    long first = Math.Max(visibleLo, _mirrorStart[line]);
                    long last = total - 1;
                    if (last < first) continue;
                    // R68 FPS: sample the mirror with a stride (<= ~8k reads per
                    // line). The overview is a NAVIGATION aid, not a measurement
                    // — a sampled envelope at 68 px is visually identical.
                    long stride = Math.Max(1, (last - first) / 8192);
                    if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                        Core.ScopeDiag.SiteOverviewRead, line, total, _mirrorStart[line]);
                    // R54 (S10-05): THE SNAPSHOT IS THE ONLY WORK UNDER THE
                    // GATE — the scalars, the epoch table deep-copied into
                    // the UI-thread scratches, and the strided sample view
                    // (values WITH their g indices; a missed TryGetSample
                    // skips exactly as the old walk did). One consistent
                    // story: the B22 torn-read fix is intact. Both passes
                    // and every MirrorX run OUTSIDE (the RenderStreamWindow
                    // law) — the drain's FeedStreamMirror waits behind this
                    // copy (~µs), never behind the overview's arithmetic.
                    List<MirrorEpoch> epochs = _mirrorEpochs[line];
                    epochCount = epochs == null ? 0
                        : Math.Min(epochs.Count, MirrorEpochCap);
                    for (int i = 0; i < epochCount; i++)
                    {
                        _ovEpochStart[i] = epochs[i].Start;
                        _ovEpochX0[i] = epochs[i].X0;
                        _ovEpochDx[i] = epochs[i].Dx;
                    }
                    gridX0Snap = _gridX0[line];
                    gridDxSnap = _gridDx[line];
                    snapCount = 0;
                    for (long g = first; g <= last; g += stride)
                    {
                        double v;
                        if (!TryGetSample(line, g, out v)) continue;
                        _ovSnap[snapCount] = v;
                        _ovG[snapCount] = g;
                        snapCount++;
                    }
                }
                if (snapCount == 0) continue;

                // pass 1: per-line vertical extent — OUTSIDE, on the
                // snapshot (each channel normalizes into its own thumbnail
                // scale, like a per-channel monitor)
                for (int i = 0; i < snapCount; i++)
                {
                    double v = _ovSnap[i];
                    // S10-04 (the V2 audit's overview item): a NaN
                    // sample poisoned the column permanently (NaN < x
                    // is false — no later sample ever corrected it) and
                    // the envelope drew a NaN point. Skip non-finite.
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    if (v < lineMin) lineMin = v;
                    if (v > lineMax) lineMax = v;
                }
                if (lineMin > lineMax) continue;

                // pass 2: per-column min/max envelope — OUTSIDE; every
                // MirrorX rides the copied epoch table (R282ac's law,
                // the sample's own epoch, on the snapshot)
                for (int c = 0; c < columns; c++) colHas[c] = false;
                for (int i = 0; i < snapCount; i++)
                {
                    double v = _ovSnap[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;   // S10-04
                    double x = OvSnapshotX(_ovG[i], epochCount, gridX0Snap, gridDxSnap);
                    int col = (int)Math.Floor((x - _navX.Base) / _navX.Span * columns);
                    if (col < 0) col = 0;
                    if (col >= columns) col = columns - 1;
                    if (!colHas[col])
                    {
                        colHas[col] = true;
                        colMin[col] = v;
                        colMax[col] = v;
                    }
                    else
                    {
                        if (v < colMin[col]) colMin[col] = v;
                        if (v > colMax[col]) colMax[col] = v;
                    }
                }
                if (lineMax - lineMin <= 0)
                {
                    lineMin -= 0.5;
                    lineMax += 0.5;
                }
                AddEnvelopePath(canvas, colHas, colMin, colMax, lineMin, lineMax,
                    OverviewLineColors[line], h);
            }
        }

        // R54 (S10-05): the overview's snapshot scratches — UI-THREAD
        // ONLY (the overview timer owns them; RedrawOverviewEnvelope
        // runs on the UI). Sized to the stride law's worst copy: stride
        // stays 1 up to a 16383-sample span, so the view is at most
        // 16384 entries — sized to the LAW, never the hope.
        private readonly long[] _ovEpochStart = new long[MirrorEpochCap];
        private readonly double[] _ovEpochX0 = new double[MirrorEpochCap];
        private readonly double[] _ovEpochDx = new double[MirrorEpochCap];
        private readonly double[] _ovSnap = new double[16385];
        private readonly long[] _ovG = new long[16385];

        /// <summary>R54 (S10-05): the epoch-table replica for the
        /// overview's outside-the-gate walk — MirrorX's exact law over
        /// the snapshot scratch (newest-first scan; the legacy-grid
        /// fallback), so NO sample-to-X mapping runs under the gate.
        /// </summary>
        private double OvSnapshotX(long g, int epochCount,
            double x0Fallback, double dxFallback)
        {
            for (int i = epochCount - 1; i >= 0; i--)
            {
                if (g >= _ovEpochStart[i])
                {
                    return _ovEpochX0[i] + (g - _ovEpochStart[i]) * _ovEpochDx[i];
                }
            }
            return x0Fallback + g * dxFallback;
        }

        private static void AddEnvelopePath(Canvas canvas, bool[] colHas, double[] colMin, double[] colMax,
            double lineMin, double lineMax, Color color, double height)
        {
            double top = 3.0;
            double bottom = height - 3.0;
            double vs = lineMax - lineMin;
            if (vs <= 0) return;
            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                bool started = false;
                for (int c = 0; c < colHas.Length; c++)          // top edge: column maxima
                {
                    if (!colHas[c]) continue;
                    double x = c + 0.5;
                    double y = bottom - (colMax[c] - lineMin) / vs * (bottom - top);
                    if (!started)
                    {
                        ctx.BeginFigure(new Point(x, y), true, false);
                        started = true;
                    }
                    else
                    {
                        ctx.LineTo(new Point(x, y), true, false);
                    }
                }
                if (!started) return;
                for (int c = colHas.Length - 1; c >= 0; c--)      // bottom edge: column minima
                {
                    if (!colHas[c]) continue;
                    double x = c + 0.5;
                    double y = bottom - (colMin[c] - lineMin) / vs * (bottom - top);
                    ctx.LineTo(new Point(x, y), true, false);
                }
            }
            geometry.Freeze();
            var path = new Path
            {
                Data = geometry,
                Fill = new SolidColorBrush(Color.FromArgb(0x90, color.R, color.G, color.B)),
                Stroke = new SolidColorBrush(Color.FromArgb(0xE0, color.R, color.G, color.B)),
                StrokeThickness = 0.75
            };
            canvas.Children.Add(path);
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
        // R282h (his overview verdict — «برای اینکه آپدیت بشه من باید فعال
        // غیر فعالشون کنم»): the data VERSION. The overview's dirty
        // signature was region + POINT COUNTS — a live FFT rewrites the
        // same N points over the same frequency span every frame, so the
        // signature never changed, the envelope never repainted, and only
        // an off/on toggle (which forces RedrawOverview) showed the new
        // frame. Every data mutation bumps this; the signature folds it in.
        private long _dataSerial;   // R282at A2: Interlocked — the overview's repaint signature reads it cross-thread
        private long _backwardChunkDrops;   // R282at-B20: chunks whose x0 landed BACKWARD (dropped + counted — the census prints bw=; Interlocked — the census reads cross-thread)
        private static long _automationPeerAsks;   // R282at-B14: every UIA peer ask for a chart, counted process-wide (the walk detector)
        private readonly long[] _passAnchorTotal = new long[LineCount];   // R282at-B16: the render pass's captured head totals (0 = no anchor)
        private readonly double[] _passAnchorX = new double[LineCount];   // R282at-B16: the pass anchor — every line's newest-sample X at ONE instant (S1 dies here)
        private readonly double[] _lineSkew = new double[LineCount];   // R3-1 (the audit's live-deskew round): the line's deskew LABEL — ONE owner. The feed obeys the label, never its own argument (the drain's in-flight snapshot can never race the knob)
        private readonly bool[] _skewSet = new bool[LineCount];   // R3-1: has the label been set? (the knob, or a fresh line's first feed — until then the feed's tSkewSeconds seeds it)
        private bool _passAnchorsValid;   // R282at-B16: UI-thread pass state (Begin/End/Render all ride the UI)
        private double _lastPassAnchorSpreadSeconds;   // R282at-B16: the xs= census source (latched at EndStreamRenderPass)
        private bool _passEverRan;   // R282at-B16: the census's xs= gate (printed only after the first pass)
        private readonly int[] _gridFifoCap = new int[LineCount];        // stream: visible = newest min(total, cap)
        private int _renderFifoSeed = 100000;   // R251f: the render series' capacity seed (the law cap after BeginStream)
        private readonly int[] _mirrorCapTarget = new int[LineCount];   // R282aj: the ring's own capacity ask (0 = the MirrorCapacity default; R282at A4: the ASK's carrier — Volatile)   // R282at-B13: _renderFifoFixed/_renderFifoRetarget died with the retarget class (the census's law: no dead machinery)
        private readonly double[][] _mirrorY = new double[LineCount][];
        private readonly int[] _mirrorHead = new int[LineCount];
        private readonly int[] _mirrorCount = new int[LineCount];
        private readonly long[] _mirrorStart = new long[LineCount];      // global index of head slot

        // R282at A2 (the mirror gate law): the render's per-line snapshot
        // view — scalars + the epoch table (a DEEP-COPIED pool: Reanchor
        // mutates the live epochs' X0 under the gate, so references are
        // not enough) + a linear sample view of the ring range the fold
        // will touch. One view per line, reused (grow-only pools; the
        // render and the heal both ride the UI thread — never concurrent
        // with each other).
        private sealed class MirrorView
        {
            public long Total;
            public int Held;
            public MirrorEpoch[] EpochPool;
            public int EpochCount;
            public long[] ELo, EHi;      // the render's per-epoch fold ranges (clamped, precomputed under the gate)
            public double[] Samples;     // Samples[i] = gLo + i (the ring's live span, oldest-first)
            public long gLo, gHi;

            public MirrorEpoch[] EnsureEpochPool()
            {
                if (EpochPool == null) EpochPool = new MirrorEpoch[MirrorEpochCap + 1];
                return EpochPool;
            }
            public void EnsureRangePool()
            {
                if (ELo == null || ELo.Length < EpochPool.Length)
                {
                    ELo = new long[EpochPool.Length];
                    EHi = new long[EpochPool.Length];
                }
            }
            public double[] EnsureSamples(int n)
            {
                if (Samples == null || Samples.Length < n)
                {
                    int cap = Samples == null ? 4096 : Samples.Length;
                    while (cap < n) cap *= 2;
                    Samples = new double[cap];
                }
                return Samples;
            }
        }
        private readonly MirrorView[] _mirrorView = new MirrorView[LineCount];

        // R282ac (his «چشمک» bench — the remaining 20%): the EPOCH TABLE.
        // Every sample the ring holds sits at its own TRUE x (the R282ab
        // law), but a wire hole breaks the uniform grid in two — and the
        // R280 law answered a hole by RESTARTING the ring: honest for the
        // post-hole samples, yet it THREW AWAY up to a full mirror of
        // already-received history (his channel blinked off, then refilled
        // from the right — «مثل این مونه که سیگنال قطع وصل بشه»). The
        // table keeps EVERY epoch: a hole opens a new one at the burst's
        // own true x0, and the x of global append-index g is its own
        // epoch's x0 + (g − epochStart)·dx. A sample can never be
        // misplaced, the pre-hole history is never discarded again, and
        // the render folds every epoch that intersects the window — the
        // hole reads as an honest ABSENT bucket pair, never a sewn phase
        // jump, never a wiped channel.
        private sealed class MirrorEpoch
        {
            public long Start;     // the append index of the epoch's first sample
            public double X0;      // its true x (the skew/XPos baked in, as ever)
            public double Dx;      // its sample spacing
        }

        private const int MirrorEpochCap = 64;   // the table's bound — eviction below
        private readonly List<MirrorEpoch>[] _mirrorEpochs = new List<MirrorEpoch>[LineCount];
        // R684: the full-resolution copy of the static source, per line, so
        // the cursor readout does not inherit the drawing budget. Owned by
        // the chart and reused; see the mirror call in SetLineData.
        private readonly double[][] _staticSource = new double[LineCount][];
        // R685: the reused static payload and the series it is appended
        // to, so a refresh at an unchanged shape allocates nothing. The
        // four geometry fields are what decides whether X still holds:
        // X is a function of exactly these and the payload length, so if
        // none has moved, recomputing it would write the numbers already
        // there. Seeded to values no real call can produce, so the FIRST
        // call always computes X.
        private readonly double[][] _staticX = new double[LineCount][];
        private readonly double[][] _staticY = new double[LineCount][];
        private readonly XyDataSeries<double, double>[] _staticSeries =
            new XyDataSeries<double, double>[LineCount];
        private readonly int[] _staticGeomCount = new int[LineCount];
        private readonly int[] _staticGeomStride = new int[LineCount];
        private readonly double[] _staticGeomT0 = new double[LineCount];
        private readonly double[] _staticGeomRate = new double[LineCount];

        /// <summary>R685: release one line's reused static payload.
        /// ClearLine/ClearAll mean "nothing is retained", and a cached
        /// series holding the last trace's points is retention -- the
        /// next SetLineData would re-attach the very series the clear was
        /// asked to drop. The geometry stamp is reset with it so the
        /// following call rebuilds X instead of trusting a stamp whose
        /// array is gone. Mirrors the _parametricSeries resets (R234).</summary>
        private void DropStaticCache(int line)
        {
            _staticSeries[line] = null;
            _staticX[line] = null;
            _staticY[line] = null;
            _staticGeomCount[line] = 0;
            _staticGeomStride[line] = 0;
            _staticGeomT0[line] = 0.0;
            _staticGeomRate[line] = 0.0;
        }
        private readonly double[][] _bucketMin = new double[LineCount][];
        private readonly double[][] _bucketMax = new double[LineCount][];
        private readonly double[] _lastDrawnCoverage = new double[LineCount];   // R282at-B27: cov= — the filled-bucket fraction of the last fold (the thin-trace meter: "a tenth of the signal" reads cov=10%)
        private readonly bool[][] _bucketHas = new bool[LineCount][];
        private readonly double[][] _epochRun = new double[LineCount][];     // the sinc path's per-epoch run scratch
        private readonly double[][] _epochSinc = new double[LineCount][];    // the sinc resampler's own scratch
        // R6-1 (the audit's cursor item): the display sinc the LAST stream
        // render used, per line — the cursor readout must match the pixels,
        // so the read rides the SAME factor the drawn dense curve rode.
        // Written under the line's leaf gate at every RenderStreamWindow
        // entry (even a bailed pass — the factor is the DISPLAY setting,
        // not the pass's outcome); a line never stream-rendered (the FFT
        // pane's static traces) stays 0 = the linear law, untouched.
        private readonly int[] _lineSincFactor = new int[LineCount];
        // R6-1: the cursor's kernel window (<= 2*Taps doubles), reused —
        // zero steady-state allocation.
        private double[] _cursorSincWindow;

        private List<MirrorEpoch> Epochs(int line)
        {
            List<MirrorEpoch> list = _mirrorEpochs[line];
            if (list == null)
            {
                list = new List<MirrorEpoch>();
                _mirrorEpochs[line] = list;
            }
            return list;
        }

        /// <summary>The append index one past the epoch's last sample (the
        /// next epoch's start, or the global total for the newest).</summary>
        private long EpochEnd(int line, int epochIndex)
        {
            List<MirrorEpoch> epochs = _mirrorEpochs[line];
            return epochIndex + 1 < epochs.Count
                ? epochs[epochIndex + 1].Start
                : _gridTotal[line];
        }

        /// <summary>The TRUE x of one global append index — its own
        /// epoch's grid (newest-first search; the tables are tiny and the
        /// common case hits the first probe).</summary>
        private double MirrorX(int line, long g)
        {
            List<MirrorEpoch> epochs = _mirrorEpochs[line];
            if (epochs != null)
            {
                for (int i = epochs.Count - 1; i >= 0; i--)
                {
                    if (g >= epochs[i].Start)
                    {
                        return epochs[i].X0 + (g - epochs[i].Start) * epochs[i].Dx;
                    }
                }
            }
            return _gridX0[line] + g * _gridDx[line];   // no table (should not happen) — the legacy grid
        }

        /// <summary>Retire epochs the ring has evicted, and hold the table
        /// at its cap: the OLDEST epoch is force-evicted first (bounded
        /// memory, oldest history out — the ring's own law; a pathological
        /// wire that holes every chunk cannot grow the table without
        /// bound). R282at A2: CALLER-HOLDS-GATE — MirrorAppend's lock
        /// covers every call; this method never takes one itself.</summary>
        private void PruneEpochs(int line)
        {
            List<MirrorEpoch> epochs = _mirrorEpochs[line];
            if (epochs == null) return;
            while (epochs.Count > 1 && epochs[1].Start <= _mirrorStart[line])
            {
                epochs.RemoveAt(0);   // the ring's wrap evicted it entirely
            }
            while (epochs.Count > MirrorEpochCap)
            {
                long oldestEnd = epochs[1].Start;
                if (oldestEnd > _mirrorStart[line])
                {
                    long drop = oldestEnd - _mirrorStart[line];
                    _mirrorCount[line] -= (int)drop;
                    _mirrorStart[line] = oldestEnd;
                    // R282at-B20 (the external agents' find — simulated
                    // 315-of-320 samples misread before the fix): the
                    // force-evict advanced start/count WITHOUT moving
                    // head, so every head-based read (the snapshot's
                    // slotLo walk, the cursor's TryGetSample) mislabelled
                    // by the dropped span, and the next not-full append
                    // wrote at (head+count) — INSIDE the still-held span.
                    // The head moves with the window: the oldest held
                    // sample stays at the head slot.
                    double[] evictRing = _mirrorY[line];
                    if (evictRing != null && evictRing.Length > 0)
                    {
                        _mirrorHead[line] = (int)((_mirrorHead[line] + drop) % evictRing.Length);
                    }
                    if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                        Core.ScopeDiag.SitePruneEvict, line, drop, epochs.Count);   // R282at-B22: the force-evict, watched (R282at-B23: INSIDE the branch — `drop` lives here; the build caught the scope slip)
                }
                epochs.RemoveAt(0);
            }
            // R682 W9: PruneEpochs has its OWN force-evict, which advances
            // _mirrorStart beyond the natural wrap. Correctness would
            // survive without this line -- a query never starts before
            // _mirrorStart -- but the index would hold blocks the ring no
            // longer has, so its memory and its conservation counters
            // would both drift. The index is told where the ring now
            // begins.
            if (_lei[line] != null) _lei[line].EvictBefore(_mirrorStart[line]);
        }

        private void InvalidateMirror(int line)
        {
            // R282at A2: the lifecycle invalidation rides the line's leaf
            // gate (ClearLine/ClearAll are the UI's own arms)
            lock (_mirrorGates[line])
            {
                _gridUniform[line] = false;
                _gridLinear[line] = false;
                _gridTotal[line] = 0;
                _mirrorCount[line] = 0;
                _mirrorHead[line] = 0;
                _mirrorStart[line] = 0;
                if (_mirrorEpochs[line] != null) _mirrorEpochs[line].Clear();   // R282ac
                if (_lei[line] != null) _lei[line].Reset();   // R682 W3: ClearLine/ClearAll reach here
            }
        }

        private void MirrorStatic(int line, double[] ys, double x0, double dx)
        {
            // R282at A2: the writer's leaf gate (the static path is the
            // analyzer windows' own UI arm — the gate is free there)
            lock (_mirrorGates[line])
            {
                MirrorStaticLocked(line, ys, x0, dx);
            }
        }

        private void MirrorStaticLocked(int line, double[] ys, double x0, double dx)
        {
            Interlocked.Increment(ref _dataSerial);   // R282h: same span, same count, NEW values — the overview must see it (R282at: Interlocked — the overview reads cross-thread)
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
            // R44 (S15/S10-03's consumer — the FFT analyzer's A/B
            // readout): the static mirror is linear AND COMPLETE — ONE
            // whole epoch names it. The R282ac empty table made every
            // cursor read miss (TryGetDrawnValueAtLocked refuses at
            // epochs.Count == 0), so the analyzer's level columns never
            // filled on a static spectrum — "A 1.2 kHz · B 3.4 kHz" with
            // the dB forever absent, while the scope's streamed charts
            // read fine (the append path mints an epoch per grid). The
            // scope-only consumers never run on static charts (the
            // render-pass anchor, StreamOldestX) and the epoch-pool
            // copies early-out on _gridLinear; TryGetSample's linear
            // branch is untouched; a re-publish replaces the epoch whole
            // (no stacking).
            Epochs(line).Clear();
            Epochs(line).Add(new MirrorEpoch { Start = 0, X0 = x0, Dx = dx });
            // R682 W4: a static/loaded trace sets _gridLinear, and the
            // render's dense path returns before the index is ever asked.
            // The index is still RESET rather than left holding the
            // previous stream's blocks -- a stale index that nothing reads
            // today is a stale index something reads tomorrow.
            if (_lei[line] != null) _lei[line].Reset();
        }

        private void MirrorAppend(int line, double[] ys, double x0, double dx)
        {
            // R282at A2: the writer's leaf gate — one slice's append (tens
            // of us) against the render's snapshot; reentrant under
            // FeedStreamMirror's own take
            lock (_mirrorGates[line])
            {
                MirrorAppendLocked(line, ys, x0, dx);
            }
        }

        private void MirrorAppendLocked(int line, double[] ys, double x0, double dx)
        {
            Interlocked.Increment(ref _dataSerial);   // R282h: the streaming half of the data version (R282at: Interlocked — the overview reads cross-thread)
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
                _mirrorY[line] = new double[_mirrorCapTarget[line] > 0
                    ? _mirrorCapTarget[line] : MirrorCapacity];   // R282aj: the window-scaled ask (allocated at the ring's first restart)
                // R682 W5: the ring restarted with a brand-new array, so
                // the index restarts with it and is sized to the new depth.
                if (_leiMode != LeiModeOff && !_leiTripped)
                {
                    Lei(line).Reset();
                    Lei(line).Reserve(_mirrorY[line].Length);
                }
                List<MirrorEpoch> fresh = Epochs(line);
                fresh.Clear();
                fresh.Add(new MirrorEpoch { Start = 0, X0 = x0, Dx = dx });
                if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                    Core.ScopeDiag.SiteMirrorRestart, line, _mirrorY[line].Length, 0);   // R282at-B22: the array realloc, watched
            }
            else
            {
                List<MirrorEpoch> epochs = Epochs(line);
                if (epochs.Count == 0)
                {
                    // a stream grid predating the table (a mid-run upgrade
                    // path): adopt the grid as one epoch, whole
                    epochs.Add(new MirrorEpoch
                    {
                        Start = 0,
                        X0 = _gridX0[line],
                        Dx = _gridDx[line]
                    });
                }
                MirrorEpoch last = epochs[epochs.Count - 1];
                // the predicted next x of the NEWEST epoch (the global
                // total minus the epoch's own start — the R282ab walk's law,
                // per-epoch now)
                double predictedNext = last.X0
                    + (_gridTotal[line] - last.Start) * last.Dx;
                double tol = Math.Max(Math.Abs(last.Dx), Math.Abs(dx)) * 0.5;
                if (dx > 0 && (Math.Abs(x0 - predictedNext) > tol
                        || dx != last.Dx))
                {
                    if (x0 < predictedNext - tol)
                    {
                        // R282at-B20 (the external agents' P0 find, the
                        // enforcement half): a BACKWARD chunk — x0 before
                        // the newest epoch's end — can never append. The
                        // epoch table would carry an epoch whose X range
                        // overlaps its predecessor, every epoch-walking
                        // consumer (the render fold, the heal) would emit
                        // descending X, and the IsSortedAscending contract
                        // we DECLARE to the native resampler would be a
                        // lie. The chunk is DROPPED and COUNTED (bw= in
                        // the census) — the anti-backward law is ENFORCED
                        // now, not just declared. The P0's own writer (the
                        // stale-tail partial) is fixed at its source in
                        // the drain; this guard is the depth behind it:
                        // even a device clock that runs backwards cannot
                        // corrupt the series.
                        Interlocked.Increment(ref _backwardChunkDrops);
                        if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                            Core.ScopeDiag.SiteEpochBackward, line, _backwardChunkDrops, 0);   // R282at-B22: the guard fired — named in the ring
                        return;
                    }
                    // R280 → R282ac (his «چشمک» bench): a hole — or a rate
                    // change — opens a NEW EPOCH at the burst's own true
                    // x0, and the pre-hole history STAYS. The R280 law
                    // restarted the ring here: honest for the post-hole
                    // samples (never sewn, never misread under the cursor —
                    // that law stands), but it THREW AWAY the whole mirror
                    // of already-received history, so the channel blinked
                    // off and refilled from the right on every wire gap —
                    // his «مثل این مونه که سیگنال قطع وصل بشه». The epoch
                    // keeps both halves honest: the cursor reads the burst
                    // exactly AND the pre-hole span at its own true xs; the
                    // render shows the hole as an absent pair. A
                    // sub-half-sample offset is a rounding hair, not a hole.
                    epochs.Add(new MirrorEpoch
                    {
                        Start = _gridTotal[line],
                        X0 = x0,
                        Dx = dx
                    });
                    // R682 W7: a block may never span an epoch, because X
                    // is derived from the epoch at query time -- a block
                    // straddling the seam would be given one epoch's X for
                    // samples belonging to two. Sealing closes the open
                    // block at the exact boundary.
                    if (_leiMode != LeiModeOff && !_leiTripped) Lei(line).Seal();
                    if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                        Core.ScopeDiag.SiteEpochOpen, line, epochs.Count, _gridTotal[line]);   // R282at-B22: a hole/rate change opened an epoch
                    _gridX0[line] = x0;   // the newest epoch owns the compat fields
                    _gridDx[line] = dx;
                    PruneEpochs(line);
                }
            }
            _gridDx[line] = dx;
            double[] ring = _mirrorY[line];
            // R3-3 (the audit's % loop under the gate): the append cursor is
            // CONTIGUOUS — fill writes walk (head + count) % cap forward, and
            // the moment the ring fills, the full-ring writes continue AT
            // head (the same cursor: (head + cap) % cap == head). ONE chunked
            // block move replaces the per-sample modulo + branch + three
            // field-array loads; the common streaming chunk is ONE or TWO
            // Array.Copy calls (the audit's own claim), and an over-cap
            // monster chunk rides the same law (later chunks overwrite the
            // earlier — the ring keeps the NEWEST cap samples, exactly as
            // the per-sample loop did).
            int capR33 = ring.Length;
            int mR33 = ys.Length;
            int dstR33 = (_mirrorHead[line] + _mirrorCount[line]) % capR33;
            int writtenR33 = 0;
            while (writtenR33 < mR33)
            {
                int chunkR33 = Math.Min(mR33 - writtenR33, capR33 - dstR33);
                Array.Copy(ys, writtenR33, ring, dstR33, chunkR33);
                writtenR33 += chunkR33;
                dstR33 = 0;   // wrapped — the next chunk starts at the ring's front
            }
            long evictedR33 = (long)_mirrorCount[line] + mR33 - capR33;
            if (evictedR33 > 0)
            {
                // The ring is (or just became) full: the oldest `evicted`
                // samples scrolled out — head advances with the window, start
                // names the new oldest, count sits at the cap (the R282at-B20
                // law: head and window move together).
                _mirrorHead[line] = (int)((_mirrorHead[line] + evictedR33) % capR33);
                _mirrorStart[line] += evictedR33;
                _mirrorCount[line] = capR33;
            }
            else
            {
                _mirrorCount[line] += mR33;
            }
            // R682 W8: the index is fed the SAME samples the ring just
            // took, at their global indices, BEFORE _gridTotal advances --
            // _gridTotal[line] is still the index of this chunk's first
            // sample here.
            //
            // The skip is the subtle half. An over-capacity chunk
            // overwrites itself inside the ring: only its LAST capR33
            // samples survive, and the head the loop above wrote is the
            // one the ring kept. Appending the whole chunk would index
            // samples the ring does not hold, so the index would claim
            // coverage it cannot back with raw samples when a straddling
            // block has to be re-folded. Skipping the dead head and
            // starting at its true global index leaves a GAP, and a gap is
            // exactly what Append seals -- the index says "I do not have
            // this" instead of guessing.
            int leiSkip = mR33 > capR33 ? mR33 - capR33 : 0;
            if (_leiMode != LeiModeOff && !_leiTripped)
            {
                Lei(line).Append(ys, leiSkip, mR33 - leiSkip,
                    _gridTotal[line] + leiSkip);
                Lei(line).EvictBefore(_mirrorStart[line]);
            }
            _gridTotal[line] += ys.Length;
            PruneEpochs(line);   // R282ac: retire what the ring's wrap evicted
        }

        /// <summary>R682 (F1) — run the live envelope index over the window
        /// the legacy fold just folded, and compare bucket for bucket.
        ///
        /// <para>This is the rollout guard the integration spec asks for,
        /// and it is deliberately the ONLY consumer of the index this
        /// round. The legacy arrays passed in are the ones that will be
        /// drawn; they are never written here. The index folds into a
        /// second set of arrays, the straddling and window-edge samples it
        /// refuses are folded from the ring with the legacy per-sample
        /// loop, and then every bucket is compared EXACTLY.</para>
        ///
        /// <para>Exactly, because min and max are order statistics: no
        /// arithmetic is done on a sample value on either path, so a
        /// difference is a defect and not a rounding hair. A tolerance
        /// here would be a way of not finding the bug.</para>
        ///
        /// <para>The first mismatch sets <c>_leiTripped</c> and the index
        /// is not touched again for the run -- the point of a shadow is to
        /// learn whether it ever differs, not to keep paying for an index
        /// that already has.</para></summary>
        // R682e (F1): ticks the legacy fold cost on the frame being
        // compared. Set by the caller immediately before the shadow runs,
        // read by it, and never read anywhere else -- the two always sit
        // in the same frame on the same thread.
        private long _leiLegacyNsThisFrame;

        /// <summary>
        /// R682e (F1): should this eligible frame be spent on the shadow?
        ///
        /// <para>Full rate until the index has agreed <see
        /// cref="LeiProvingFrames"/> times, then one frame in <see
        /// cref="LeiPacedInterval"/>. The proving phase is not an
        /// optimisation to be skipped: a shadow that samples from the
        /// first frame can miss the only disagreement in a run, and the
        /// question this shadow exists to answer is whether the index is
        /// EVER wrong.</para>
        ///
        /// <para>A refusal does not count towards proving. The index
        /// refusing a window is the index declining to answer, and a
        /// hundred and twenty declined frames prove nothing about the
        /// arithmetic -- counting them would let a stretch of unusable
        /// windows retire the comparison.</para>
        /// </summary>
        private bool LeiPaceAllows()
        {
            if (Volatile.Read(ref _leiHits) < LeiProvingFrames) return true;
            long tick = Interlocked.Increment(ref _leiPaceTick);
            return tick % LeiPacedInterval == 0;
        }

        /// <summary>
        /// R683: may the index draw this frame?
        ///
        /// <para>Three conditions, and all of them are about THIS run.
        /// The build must not have opted out (<c>OCSFFT_LEI=shadow</c> or
        /// <c>=off</c>; R687 made drawing the default); the index must not
        /// have tripped; and it must have agreed with the legacy fold
        /// <see cref="LeiProvingFrames"/> times on this run's own
        /// data.</para>
        ///
        /// <para>The third condition is the one that matters. A mismatch
        /// would be a property of the samples, not of the binary -- a rate
        /// change, an epoch seam, a window shape no previous soak
        /// visited. Trusting a flag set by yesterday's bench would draw
        /// from an index nobody has checked against today's signal. So the
        /// shadow runs first, at full rate, and the switch happens by
        /// itself once the evidence exists. Two seconds of frames at sixty
        /// hertz is the whole price.</para>
        ///
        /// <para>There is no way back to drawing after a trip, by design:
        /// <c>_leiTripped</c> is never cleared except by a Reset, and a
        /// reset index starts proving again from zero.</para>
        /// </summary>
        private bool LeiMayDraw()
        {
            return _leiMode == LeiModeDraw
                && !_leiTripped
                && Volatile.Read(ref _leiHits) >= LeiProvingFrames;
        }

        /// <summary>
        /// R683: fold the window from the index straight into the arrays
        /// that will be drawn.
        ///
        /// <para>This is <see cref="ShadowCompareLei"/> with the second
        /// fold and the comparison removed. It is deliberately NOT a
        /// refactor of that method into a shared helper: the shadow's
        /// contract is that it cannot touch a drawn array, and the two
        /// would stop being independently readable the moment they shared
        /// a body. The arithmetic below is the same arithmetic, and the
        /// mirror checks both against one oracle.</para>
        ///
        /// <para>Returns false if the index refused any epoch. A refusal
        /// is not an error and not a mismatch -- it is the index saying it
        /// cannot be sure for this window, which happens when eviction has
        /// moved the ring's start past the window's own first sample. The
        /// caller then clears the grid and runs the legacy fold, so a
        /// refusal costs one wasted pass over the block table and changes
        /// no pixel.</para>
        ///
        /// <para>The gate discipline is the shadow's, unchanged and for
        /// the same reason: the block table is read under the line's leaf
        /// gate because the ingest thread appends to it, while the raw
        /// straddler fold runs outside the gate on the snapshot the gate
        /// already took. A concurrent eviction can only make the table
        /// start after the window and is answered with a refusal; a
        /// concurrent append only extends it past the window's end, which
        /// is never read.</para>
        /// </summary>
        private bool FoldWithLei(int line, MirrorEpoch[] pool, MirrorView view,
            double left, double right, double bucketSpan, int buckets,
            double[] bMin, double[] bMax, bool[] bHas, ref bool any)
        {
            double[] snap = view.Samples;
            if (snap == null) return false;

            LeiRawRanges raw = _leiRaw[line] ?? (_leiRaw[line] = new LeiRawRanges());
            raw.Clear();
            bool ok = true;
            long gLo = view.gLo;
            long[] eLo = view.ELo;
            long[] eHi = view.EHi;

            lock (_mirrorGates[line])
            {
                LiveEnvelopeIndex lei = Lei(line);
                for (int ei = view.EpochCount - 1; ei >= 0 && ok; ei--)
                {
                    if (eHi[ei] < eLo[ei]) continue;   // dead, evicted, Dx<=0, or missed
                    MirrorEpoch ep = pool[ei];
                    raw.CurrentTag = ei;
                    int interior;
                    ok = lei.FoldEpoch(eLo[ei], eHi[ei], ep.Start, ep.X0, ep.Dx, left,
                        bucketSpan, buckets, bMin, bMax, bHas, raw, ref any, out interior);
                }
            }
            if (!ok) return false;

            // The blocks the index refused -- window-edge and bucket-
            // straddling -- fold raw from the same snapshot, exactly as
            // the legacy loop would have folded them. Every range lies
            // inside [eLo, eHi] and therefore inside [gLo, gHi], so the
            // offset is always in bounds.
            for (int k = 0; k < raw.N; k++)
            {
                MirrorEpoch ep = pool[raw.Tag[k]];
                LiveEnvelopeIndex.FoldRawRange(snap, (int)(raw.Start[k] - gLo),
                    raw.Start[k], raw.Count[k], ep.Start, ep.X0, ep.Dx,
                    left, right, bucketSpan, buckets, bMin, bMax, bHas, ref any);
            }
            return true;
        }

        /// <summary>
        /// R682e (F1): the performance answer, in the units the question
        /// was asked in. Microseconds per fold for each path over the same
        /// window, and the speed-up as a ratio. NaN before anything has
        /// been timed, because a ratio of nothing is not one.
        /// </summary>
        public string LeiPerfLine()
        {
            long frames = Volatile.Read(ref _leiTimedFrames);
            if (frames <= 0) return "lei perf: nothing timed yet";
            double idx = Volatile.Read(ref _leiNsIndex) / (double)frames / 1000.0;
            double leg = Volatile.Read(ref _leiNsLegacy) / (double)frames / 1000.0;
            string ratio = idx > 0.0
                ? (leg / idx).ToString("0.00", CultureInfo.InvariantCulture) + "x"
                : "n/a";
            return "lei perf: index " + idx.ToString("0.000", CultureInfo.InvariantCulture)
                + " us/fold vs legacy " + leg.ToString("0.000", CultureInfo.InvariantCulture)
                + " us/fold over " + frames.ToString(CultureInfo.InvariantCulture)
                + " timed frames (" + ratio + ")";
        }

        private void ShadowCompareLei(int line, MirrorEpoch[] pool, MirrorView view,
            double left, double right, double bucketSpan, int buckets,
            double[] legacyMin, double[] legacyMax, bool[] legacyHas, bool legacyAny)
        {
            double[] snap = view.Samples;
            if (snap == null) return;
            Interlocked.Increment(ref _leiFrames);

            double[] sMin = _leiShadowMin[line];
            if (sMin == null || sMin.Length < buckets)
            {
                sMin = new double[buckets];
                _leiShadowMin[line] = sMin;
                _leiShadowMax[line] = new double[buckets];
                _leiShadowHas[line] = new bool[buckets];
            }
            double[] sMax = _leiShadowMax[line];
            bool[] sHas = _leiShadowHas[line];
            for (int b = 0; b < buckets; b++) sHas[b] = false;

            LeiRawRanges raw = _leiRaw[line] ?? (_leiRaw[line] = new LeiRawRanges());
            raw.Clear();
            bool any = false;
            bool ok = true;
            long gLo = view.gLo;
            long[] eLo = view.ELo;
            long[] eHi = view.EHi;

            // THE RANGES ARE THE LEGACY'S OWN, NOT RECOMPUTED. The ring
            // keeps moving while this runs, so recomputing the clamps here
            // would fold a DIFFERENT window than the one just drawn and
            // report a mismatch that is only a race. eLo/eHi and the
            // sample snapshot were taken together under the gate; the
            // comparison uses exactly those.
            //
            // The index itself is still read under the gate, because the
            // writer appends to it. A concurrent eviction can only make
            // the table START after iLo, and FoldEpoch answers that with
            // false -- a refusal, never a wrong answer. A concurrent
            // append only extends the table forward, past iHi, which the
            // fold does not read. So the gate is held for the table walk
            // and nothing in this method can turn a race into a mismatch.
            long idxStart = System.Diagnostics.Stopwatch.GetTimestamp();
            lock (_mirrorGates[line])
            {
                LiveEnvelopeIndex lei = Lei(line);
                for (int ei = view.EpochCount - 1; ei >= 0 && ok; ei--)
                {
                    if (eHi[ei] < eLo[ei]) continue;   // the legacy skipped this epoch too
                    MirrorEpoch ep = pool[ei];
                    raw.CurrentTag = ei;
                    int interior;
                    ok = lei.FoldEpoch(eLo[ei], eHi[ei], ep.Start, ep.X0, ep.Dx, left,
                        bucketSpan, buckets, sMin, sMax, sHas, raw, ref any, out interior);
                }
            }

            if (!ok)
            {
                // A refusal is not a mismatch: the index said "I cannot be
                // sure" and the legacy fold is the answer. It is counted
                // anyway, because an index that refuses every frame is
                // useless even though it is never wrong.
                Interlocked.Increment(ref _leiFallbacks);
                return;
            }

            // The blocks the index refused -- window-edge and bucket-
            // straddling -- folded raw from the SAME snapshot the legacy
            // read. Every range FoldEpoch emits lies inside [eLo, eHi],
            // which lies inside [gLo, gHi], so the offset is always in
            // bounds.
            for (int k = 0; k < raw.N; k++)
            {
                MirrorEpoch ep = pool[raw.Tag[k]];
                LiveEnvelopeIndex.FoldRawRange(snap, (int)(raw.Start[k] - gLo),
                    raw.Start[k], raw.Count[k], ep.Start, ep.X0, ep.Dx,
                    left, right, bucketSpan, buckets, sMin, sMax, sHas, ref any);
            }

            // R682e (F1): the index path is finished HERE -- the straddler
            // fold above is part of its cost and is counted, because a
            // speed-up that excludes the work the index hands back is not
            // a speed-up, it is an accounting choice. The comparison below
            // is the shadow's own overhead and belongs to neither path.
            long idxTicks = System.Diagnostics.Stopwatch.GetTimestamp() - idxStart;
            double toNs = 1e9 / System.Diagnostics.Stopwatch.Frequency;
            Interlocked.Add(ref _leiNsIndex, (long)(idxTicks * toNs));
            Interlocked.Add(ref _leiNsLegacy, (long)(_leiLegacyNsThisFrame * toNs));
            Interlocked.Increment(ref _leiTimedFrames);

            if (any != legacyAny)
            {
                TripLei(line, -1, any ? 1.0 : 0.0, legacyAny ? 1.0 : 0.0);
                return;
            }
            for (int b = 0; b < buckets; b++)
            {
                if (sHas[b] != legacyHas[b])
                {
                    TripLei(line, b, sHas[b] ? 1.0 : 0.0, legacyHas[b] ? 1.0 : 0.0);
                    return;
                }
                if (!legacyHas[b]) continue;
                if (sMin[b] != legacyMin[b]) { TripLei(line, b, sMin[b], legacyMin[b]); return; }
                if (sMax[b] != legacyMax[b]) { TripLei(line, b, sMax[b], legacyMax[b]); return; }
            }
            Interlocked.Increment(ref _leiHits);
        }

        /// <summary>R682: the index disagreed with the legacy fold. It is
        /// disabled for the rest of the run, the event is counted and it is
        /// named once in the log with both values -- a shadow that trips
        /// silently has told nobody anything.</summary>
        private void TripLei(int line, int bucket, double leiValue, double legacyValue)
        {
            _leiTripped = true;
            Interlocked.Increment(ref _leiMismatch);
            Core.Log.Warn("LEI shadow mismatch on line " + line.ToString(CultureInfo.InvariantCulture)
                + " bucket " + bucket.ToString(CultureInfo.InvariantCulture)
                + ": index " + leiValue.ToString("R", CultureInfo.InvariantCulture)
                + " vs legacy " + legacyValue.ToString("R", CultureInfo.InvariantCulture)
                + " — the index is disabled for this run; the legacy fold draws.");
        }

        /// <summary>R682 (F1): the shadow census — frames compared, frames
        /// that agreed, frames the index refused, and mismatches. A soak
        /// reads this line; it is the evidence the row asks for.</summary>
        public string LeiCensusLine()
        {
            return "lei frames=" + Volatile.Read(ref _leiFrames).ToString(CultureInfo.InvariantCulture)
                + " agreed=" + Volatile.Read(ref _leiHits).ToString(CultureInfo.InvariantCulture)
                + " refused=" + Volatile.Read(ref _leiFallbacks).ToString(CultureInfo.InvariantCulture)
                + " mismatch=" + Volatile.Read(ref _leiMismatch).ToString(CultureInfo.InvariantCulture)
                + (_leiTripped ? " TRIPPED" : "")
                + " paced-out=" + Volatile.Read(ref _leiSkipped).ToString(CultureInfo.InvariantCulture)
                // R683: the two numbers that say whether the index is
                // actually carrying frames. drew=0 with mode=draw means it
                // never finished proving; refused climbing with drew flat
                // means the window keeps outrunning the ring.
                + " mode=" + (_leiMode == LeiModeOff ? "off"
                    : _leiMode == LeiModeDraw ? (LeiMayDraw() ? "draw" : "draw(proving)")
                    : "shadow")
                + " drew=" + Volatile.Read(ref _leiDrawn).ToString(CultureInfo.InvariantCulture)
                + " draw-refused=" + Volatile.Read(ref _leiDrawRefused).ToString(CultureInfo.InvariantCulture)
                + LeiIndexCensusR682()
                + " | " + LeiPerfLine();
        }

        /// <summary>
        /// R682 (F1): the index's own bookkeeping on the census line.
        /// frames/agreed/refused/mismatch describe the COMPARISON; these
        /// describe the INDEX, and the two answer different questions.
        /// A soak reporting agreed=180000 proves nothing if appended
        /// stayed at 0 -- that is an index nobody fed agreeing with the
        /// legacy fold about an empty window, which is precisely the
        /// failure a shadow exists to make visible. evicted tracks the
        /// ring's own trimming: appended minus evicted climbing without
        /// bound is the index outliving the samples it indexes. table is
        /// the largest block-table capacity any line reached; it only
        /// ever doubles, so a table far past the window is the grow path
        /// misfiring. The reads are plain and deliberately unsynchronised
        /// -- this is a once-a-second diagnostic line, and a torn count
        /// is cheaper than a lock on the ingest path.
        /// </summary>
        private string LeiIndexCensusR682()
        {
            long appended = 0;
            long evicted = 0;
            int table = 0;
            for (int i = 0; i < LineCount; i++)
            {
                LiveEnvelopeIndex lei = _lei[i];
                if (lei == null)
                {
                    continue;   // never fed on this line - nothing to report
                }
                appended += lei.AppendedTotal;
                evicted += lei.EvictedTotal;
                if (lei.TableCapacity > table)
                {
                    table = lei.TableCapacity;
                }
            }
            return " appended=" + appended.ToString(CultureInfo.InvariantCulture)
                + " evicted=" + evicted.ToString(CultureInfo.InvariantCulture)
                + " table=" + table.ToString(CultureInfo.InvariantCulture);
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
            // R282at A2: the cursor read rides the gate — a leaf hold of
            // O(epochs) + O(1) sample reads (nanoseconds)
            lock (_mirrorGates[line])
            {
                return TryGetDrawnValueAtLocked(line, t, out value);
            }
        }

        private bool TryGetDrawnValueAtLocked(int line, double t, out double value)
        {
            value = 0.0;
            CheckLine(line);
            // A cursor on a non-finite gap (or an invalid coordinate) is
            // not a measured voltage. Refuse before casting its position
            // to a sample index or printing a plausible-looking number.
            if (double.IsNaN(t) || double.IsInfinity(t)) return false;
            if (!_gridUniform[line]) return false;
            long total = _gridTotal[line];
            if (total == 0) return false;
            double dx = _gridDx[line];
            if (!(dx > 0) || double.IsInfinity(dx)) return false;

            long visibleLo = _gridFifoCap[line] > 0
                ? total - Math.Min(total, _gridFifoCap[line])
                : 0;
            if (visibleLo < _mirrorStart[line]) visibleLo = _mirrorStart[line];

            // R282ac: t names its OWN epoch (newest-first). Inside one: the
            // exact interpolation, its tail clamped (a seam is never
            // interpolated across — a hole is not a signal). Past an
            // epoch's end: the honest miss ("—") — the hole reads as a
            // hole, under the cursor too.
            List<MirrorEpoch> epochs = _mirrorEpochs[line];
            if (epochs == null || epochs.Count == 0) return false;
            for (int ei = epochs.Count - 1; ei >= 0; ei--)
            {
                MirrorEpoch ep = epochs[ei];
                if (ep.Dx <= 0) continue;
                long eLast = Math.Min(EpochEnd(line, ei) - 1, total - 1);
                if (eLast < Math.Max(ep.Start, visibleLo)) continue;
                if (t < ep.X0) continue;   // older — try the older epoch
                double xLast = ep.X0 + (eLast - ep.Start) * ep.Dx;
                if (t > xLast) return false;   // past this epoch's end: a hole (or past live) — honest miss
                double pos = ep.Start + (t - ep.X0) / ep.Dx;
                if (double.IsNaN(pos) || double.IsInfinity(pos)
                    || pos < visibleLo || pos > total - 1) return false;
                long i0 = (long)Math.Floor(pos);
                if (i0 < visibleLo) i0 = visibleLo;
                long i1 = Math.Min(i0 + 1, eLast);   // never past the epoch's tail
                double frac = pos - i0;

                double y0, y1;
                if (!TryGetSample(line, i0, out y0)
                    || double.IsNaN(y0) || double.IsInfinity(y0)) return false;
                if (i1 == i0 || frac <= 0)
                {
                    value = y0;
                    return true; // exact finite endpoint: an invalid NEXT sample is irrelevant
                }
                if (!TryGetSample(line, i1, out y1)
                    || double.IsNaN(y1) || double.IsInfinity(y1)) return false;
                // R6-1 (the audit's cursor item): with the display sinc on,
                // the DRAWN line is the dense Blackman-windowed sinc curve —
                // a linear blend of the raw neighbors disagrees with the
                // pixels everywhere the curve bends (the between-sample
                // peak read low by the curve's own bend). The readout rides
                // the SAME kernel at the SAME fractional position: the
                // window is the kernel's neighborhood [k0-Taps+1, k0+Taps]
                // extracted from the mirror under the bounds TryGetSample
                // honors (the epoch + the visible window — the same clamp
                // the resampler's own edge handling applies; mid-window,
                // where a cursor lives, this is BIT-IDENTICAL to the drawn
                // dense node). Sinc off (factor 1, or a line never
                // stream-rendered — the FFT pane): the linear law, unchanged.
                int sincFactor = _lineSincFactor[line];
                if (sincFactor > 1)
                {
                    long k0 = (long)Math.Floor(pos);
                    long kLo = k0 - SincReconstruct.Taps + 1;
                    long kHi = k0 + SincReconstruct.Taps;
                    long boundLo = ep.Start > visibleLo ? ep.Start : visibleLo;
                    if (kLo < boundLo) kLo = boundLo;
                    if (kHi > eLast) kHi = eLast;
                    if (kHi >= kLo)
                    {
                        int m = (int)(kHi - kLo + 1);
                        double[] win = _cursorSincWindow;
                        if (win == null || win.Length < m)
                        {
                            win = _cursorSincWindow = new double[m + (m >> 2) + 4];
                        }
                        bool whole = true;
                        for (int k = 0; k < m; k++)
                        {
                            if (!TryGetSample(line, kLo + k, out win[k])) { whole = false; break; }
                            if (double.IsNaN(win[k]) || double.IsInfinity(win[k]))
                                return false; // sinc would bridge a non-finite hole
                        }
                        if (whole)
                        {
                            value = SincReconstruct.ValueAt(win, m, pos - kLo);
                            return !double.IsNaN(value) && !double.IsInfinity(value);
                        }
                    }
                    // the window could not be gathered (a boundary state) —
                    // the linear blend below is the honest fallback, never a
                    // fabricated sinc value
                }
                value = y0 * (1.0 - frac) + y1 * frac;
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            return false;   // older than every epoch's start — honest miss
        }

        /// <summary>
        /// The drawn window of one line (O(1)): the X of the newest sample
        /// and the visible span in seconds (stream = the FIFO span,
        /// static = the whole trace). Used by the rolling cursor slide.
        /// </summary>
        /// <summary>R282ag (the census's ep=): the line's live epoch
        /// count — the wire-hole history the mirror carries (the census
        /// prints it per channel every second; a jump names the moment a
        /// hole opened).</summary>
        public int StreamEpochCount(int line)
        {
            CheckLine(line);
            lock (_mirrorGates[line])   // R282at A2: a census read — the count is read beside the mutation
            {
                List<MirrorEpoch> epochs = _mirrorEpochs[line];
                return epochs != null ? epochs.Count : 0;
            }
        }

        /// <summary>R282at-B20: the anti-backward guard's counter — how
        /// many chunks arrived with an x0 BEFORE the newest epoch's end
        /// and were dropped. Zero is the law holding; any nonzero is a
        /// wire-clock bug upstream (the census prints bw=).</summary>
        public long StreamBackwardChunkDrops()
        {
            return Interlocked.Read(ref _backwardChunkDrops);
        }

        public bool TryGetDrawnWindow(int line, out double latestX, out double visibleSpanSeconds)
        {
            latestX = 0.0;
            visibleSpanSeconds = 0.0;
            CheckLine(line);
            // R282at A2: the window read rides the gate (scalars + the
            // newest epoch's own x — one coherent look)
            lock (_mirrorGates[line])
            {
                if (!_gridUniform[line]) return false;
                long total = _gridTotal[line];
                if (total < 2) return false;
                long visible = _gridFifoCap[line] > 0 ? Math.Min(total, _gridFifoCap[line]) : total;
                double dx = _gridDx[line];
                if (dx <= 0) return false;
                latestX = MirrorX(line, total - 1);   // R282ac: the newest sample's own epoch
                visibleSpanSeconds = (visible - 1) * dx;
                return visibleSpanSeconds > 0;
            }
        }

        private void CheckLine(int line)
        {
            if (line < 0 || line >= LineCount)
            {
                throw new ArgumentOutOfRangeException("line", "Line index must be 0.." + (LineCount - 1) + ".");
            }
        }
    }

    /// <summary>R282at-B29 (the z.ai P0-a, on our own B30-a dump evidence):
    /// the SURFACE's own automation peer, suppressed. The B14 parent-side
    /// null was honest about its hole — a child Control fabricates its own
    /// peer through non-tree routes (element-from-point), and the log
    /// carried ~66 asks/s from a live UIA client. The dump put the
    /// corruption boundary inside the automation neighborhood. The child
    /// now overrides the peer away exactly like its parent; the ask counter
    /// still counts, so the patch's effect is measurable in the next log.</summary>
    public sealed class QuietSciChartSurface : SciChart.Charting.Visuals.SciChartSurface
    {
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {
            return null;   // the plot area has no accessibility semantics worth a crashing process
        }
    }
}
