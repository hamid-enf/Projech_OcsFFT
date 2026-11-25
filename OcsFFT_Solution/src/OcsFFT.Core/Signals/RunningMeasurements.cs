// =====================================================================
// ENF OcsFFT — Core / Signals / RunningMeasurements.cs
// ---------------------------------------------------------------------------
// Chunk-continuous running measurements over a live sample stream: V
// min/max/Vpp, mean, RMS, plus frequency (the median pace of the last
// Schmitt up-crossings) and duty (R254-a: the EDGE law — the median of the
// last complete cycles' high-times, measured Schmitt up-crossing to
// down-crossing over the full period; the old "fraction of samples above
// the running mid-level" answered a different question and wobbled with
// the startup-converging reference).
//
// Every accumulator advances per sample in stream order, so the result is
// identical no matter how the stream was chunked (the Signals/ house
// rule — verified by self-test).
//
// Record statistics and edge state are separate. ResetRecord clears the
// record per acquisition; edges survive only while the samples are known
// contiguous. AddWindow retires edge state on gaps or overlaps, so a short
// disjoint triggered record can honestly have no measured period.
//
// Honest-metrology notes (shown to users, not hidden): the mid-level
// reference is (min+max)/2 of everything seen so far, so the first cycle
// of a run contributes a small startup error; frequency accuracy is
// bounded by the crossing jitter of the last 64 crossings (the Schmitt
// level rides the running extremes) and by one sample of the median
// period. Nothing is windowed, smoothed or invented silently.
//
// R248-3 (the live ENF round): the FREQUENCY law is the bench's proven
// estimator, in running form. The live 50 Hz board tone measured
// "160 Hz drifting down" with the old bare mid-level crossing count:
// at 1 MS/s a 50 Hz tone's per-sample slew is ~0.3 mV while its noise
// is tens of mV, so a signal hugging the (still-converging) mid-level
// minted spurious crossings that the since-start average then diluted
// for minutes. The new law, per sample (chunk-invariance untouched):
//   * SCHMITT HYSTERESIS — a crossing fires only when the signal exits
//     mid + band, and re-arms only below mid - band;
//   * a CHATTER-PROOF band floor: band = max(5% of the running Vpp,
//     2 x the largest REVERSAL seen so far). A reversal is the smaller
//     of an in-step and an out-step (an up-then-down wobble) — noise
//     chatter, never a square edge (an edge's neighbours are quiet).
//     With the floor, no wobble can bridge the hysteresis gap;
//   * a LAST-64-CROSSINGS ring, read as the MEDIAN interval between
//     them — converges within a few cycles instead of averaging over
//     the whole run. The median (round 6; round 5 read the ring as a
//     density (n-1)/span) because a SHORT capture never fills the ring,
//     so startup contamination is never evicted: the machine's round-5
//     run read 50.99 Hz for a true noisy 50 Hz — a noise spike rode the
//     still-tiny startup band (crossing #1 at sample 3 of a 1 s
//     capture), and density counted 51 crossings over 49 true periods.
//     The median outvotes stowaways (half the intervals must lie at
//     once); genuine periods agree to the sample. Bit-exact Random
//     replication of the failing stream: 50.99 -> 50.01; a 12-seed
//     sweep stays within 0.02 Hz; clean families read exact.
// A flat stream (no Vpp) never crosses. Everything else (Vpp, mean,
// RMS, duty) keeps its exact since-Reset semantics.
//
// R275 (the rolling-window round — his rolling-Vpp verdict: «توی مود
// رولینگ ولتاژ Vpp سینوس رو 4 و 4 دهم ولت حساب می‌کنه ولی توی مود
// تریگر همچین مشکلی نداره ... هر بار که رانش می‌کنم یک طوری حساب
// می‌کنه در حالی که ماکسیمومش 3 باید باشه»): the rolling run fed the
// RECORD meters since RUN START — min/max/Vpp could only WIDEN, so a
// startup transient (or any spike at any moment of the run) stayed in
// Vpp FOREVER while the chart scrolled on and forgot it; each run
// caught a different transient and read a different number. The DC
// case is the same law read from the other end: after sine -> DC the
// old extremes kept the sine's span and the crossing rings kept
// announcing the sine's pace («فرکانس قبلی روش می‌مونه اصلاً، باید
// دوباره رانش کنم که صفرش نشون بده»). TWO laws close it:
//   * THE RECORD WINDOW — SetRecordWindow(W) makes the record describe
//     the LAST W SAMPLES (rolling sets W = the visible window,
//     10 x s/div, capped at the deep-memory class of 1M samples).
//     W <= 8192 is an EXACT sliding window (a circular buffer, the
//     sums re-anchored by a full recompute every wrap — amortized one
//     op/sample, the add/subtract drift bounded to a single wrap);
//     larger windows quantize to 1024-sample SEGMENT SUMMARIES (the
//     described span is the last W..W+1023 samples — under 0.26% at
//     his 2 s / 200 kS/s bench, documented here, never silent). The
//     trigger/AUTO paths keep window 0: ResetRecord() per capture,
//     bench semantics, bit-identical to R256.
//   * THE STALE-EDGE GUARD — the crossing rings are deliberately
//     RUN-continuous (R256: a per-record rebuild mints false
//     crossings), so a flat stream mints no new crossings and the old
//     median would answer forever. FrequencyHz and Duty now return 0
//     once SAMPLES ADDED SINCE THE NEWEST UP-CROSSING exceed 3x the
//     median period: a live tone can never trip it (its newest
//     crossing is under one period old), a flat stream zeroes within
//     three periods of silence, and a stream that stops arriving
//     (trigger idle between captures) advances no samples, so its
//     frozen reading survives honestly.
//
// R276 (the wire-swap round — his bench: «ورودی چنل 2 رو تغییر دادم ...
// سیگنال نمایشی درسته، ولی توی جزئیات و محاسبات نه؛ حتی پیک‌تو‌پیک
// درست می‌زنه ولی فرکانسش رو نه»): changing the INPUT mid-run left the
// edge instrument stranded — the Schmitt reference (mid/band) is
// RUN-continuous since R256, built for a stationary signal. A wire swap
// (tone -> PWM, big -> small, offset change) can leave the new signal
// entirely above the old mid (it arms once and never re-arms), or
// entirely inside the old hysteresis band (it never crosses at all):
// no new crossings, the frequency froze at 0 or the old pace until a
// Stop->Run — exactly his «مشکلات الکی که با یه ران و ساب حل می‌شن».
// THE REFERENCE-ADAPTATION LAW: on a fixed internal cadence (every
// 1024 samples fed — chunk-independent), when a record window is active, the edge
// instrument compares its reference against the record window's OWN
// extremes and rebuilds when the signal has clearly left it:
//   * the window can no longer reach BOTH Schmitt thresholds, the
//     AddSample band law verbatim (a new level, a smaller signal inside
//     the old band, or a transient that poisoned the reference — his
//     first incident: a startup spike set refMax and the tone never
//     cleared the poisoned mid+band again, freq 0 from sample one),
//   * the reference is flat while the window is alive (DC -> signal),
//   * the pace went stale (3x the median period without an up — the
//     R275 guard's own condition, here a rebuild trigger too).
// The rebuild re-references from the window's extremes, clears the
// crossing rings (they describe a signal that no longer exists) and
// re-arms the Schmitt — the reading converges within a couple of
// cycles of the NEW source, no restart. A FLAT window never rebuilds
// (silence stays the R275 guard's honest 0 — a flat reference has no
// crossings to miss). Window 0 (trigger/AUTO) never adapts. Captured
// windows retain edges only when their indexed samples are contiguous.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One coherent read of a channel's record and edge meters.
    /// Individual property getters are thread-safe but separate reads can
    /// straddle ResetRecord/AddWindow on the capture worker.</summary>
    public struct RunningMeasurementSnapshot
    {
        public long Count;
        public double Mean;
        public double Min;
        public double Max;
        public double Vpp;
        public double Rms;
        public double FrequencyHz;
    }

    public sealed class RunningMeasurements
    {
        private const int CrossingRing = 64;

        // R282at (the drain-off-UI round, part A — the agents' verdict,
        // agent 1 F-07): this class's thread-safety was "by construction"
        // (the s/div comment pinned it: the drain and the knob both ride
        // the UI thread) — the exact assumption the drain-off-UI move
        // kills, and a THIRD thread already exists today (the triggered
        // capture task calls AddWindow while the UI census reads). One
        // leaf gate covers every public mutator and every walking
        // getter; the holds are a slice's Add (tens of us) against
        // readers at 1-15 Hz. The _recOpenBuf null-then-realloc window
        // (SetRecordWindow) vs RecordAdd's null-check/Length pair — the
        // NRE mechanism — closes with it. Bit-identical single-threaded.
        private readonly object _gate = new object();

        private long _count;
        private double _min;
        private double _max;
        private double _sum;
        private double _sumSquares;
        // R282z (his console caught the R282x port's one structural hole —
        // the R241 gap golden read 12.5 Hz for a true 50): the UP detector
        // rests ARMED. Every law before the asymmetric port armed
        // IMPLICITLY (the old above-states started "not above" = the next
        // rise stamps), so a run born on the LOW phase stamped its FIRST
        // rise the moment the reference span opened — the whole first low
        // phase has refMin == refMax, the edge guard is CLOSED there, and
        // an EXPLICIT arm can never have fired; at the first high sample
        // the arm test sees a HIGH sample and fails. The R282x port's
        // explicit _upArmed therefore lost every run's first up-crossing:
        // invisible in the long-stream goldens (the median outvotes one
        // lost edge — the five R282x sims all passed) and fatal in the
        // three-crossing gap golden (the within-window span never existed,
        // the 4000-sample gap decided the median — 12.5 Hz). Armed-at-rest
        // restores the implicit semantics exactly: a born-low run stamps
        // its first rise, everything after the first stamp is
        // bit-identical to the R282x law. R127 (A-14) retires the one
        // remaining artifact of that shape: a born-high run no longer
        // RECORDS a pseudo-stamp for a rise it never observed (the old
        // shape stamped the epoch's first high sample, and the first
        // interval + duty cycle read the partial span as a period).
        // The epoch-min witness at the stamp site owns the call; the
        // born-low first rise this comment defends is untouched by
        // construction (its low phase is the witness).
        // ---- R667 (MM-09): the running TRANSITION instrument ----------
        //
        // THE HOLE. The run instrument has period, frequency and duty, and
        // it has had them since R254. It has never had RISE or FALL, and
        // the row has said so for ten rounds: "full state/level and
        // rise/fall review remains". A scope that reports a pulse's
        // frequency and duty and cannot report its edge is not reporting
        // the pulse - the edge is where the instrument's own bandwidth,
        // the probe's compensation and the board's front end all show up.
        //
        // WHY IT IS A SEPARATE MACHINE. The R282x arm/stamp state above is
        // the result of eight rounds of bench corrections (f/2 lock-ups,
        // armed-at-rest false rises, the poisoned mid+band). Nothing below
        // touches it: these rails, rings and counters are read by nothing
        // the period path reads and written by nothing it writes. If the
        // transition instrument is wrong, frequency and duty are still
        // exactly what they were.
        //
        // THE LAW. On the run's own reference span, lowRail = refMin +
        // 10% of Vpp and highRail = refMin + 90%. A RISE is the elapsed
        // samples from the last upward crossing of lowRail to the next
        // upward crossing of highRail, with no intervening fall below
        // lowRail; a FALL is its mirror. Both stamps are the same
        // sub-sample interpolation the period path uses, so an edge that
        // takes a tenth of a sample is not reported as zero. A transition
        // that never completes is never stamped - a signal that rises to
        // 50% and stops contributes nothing rather than a fabricated
        // number - and the reported value is the MEDIAN of the ring, for
        // the same reason the period is: one glitch must not move it.
        //
        // DECLARED LIMIT, because the row asks about STATE/LEVEL too: the
        // 10%/90% rails here are built on the run's MIN/MAX span, not on
        // IEEE 181 top/base. On a pulse with overshoot those differ, and
        // min/max rails read the edge FASTER than IEEE 181 does (the span
        // they cross is inflated by the overshoot while the edge is not).
        // TransitionReferenceIsStateBased reports false so no caller can
        // mistake this for a certified IEEE 181 reading; the gated
        // IeeePulseMetrics path is where top/base lives, and R667 (MM-02)
        // made that one declare its refusals.
        private const int TransitionRing = 64;
        private readonly double[] _riseSamples = new double[TransitionRing];
        private readonly double[] _fallSamples = new double[TransitionRing];
        private int _riseHead, _riseCount, _fallHead, _fallCount;
        // -1 = below the low rail, 0 = between the rails, +1 = above high.
        private int _transZone;
        private bool _transHas;
        private double _lowRailEntry = double.NaN;    // stamp of the last upward low-rail crossing
        private double _highRailEntry = double.NaN;   // stamp of the last downward high-rail crossing

        private bool _upArmed = true;     // R282x: the asymmetric edge state (arm at mid, stamp at the band); R282z: rests ARMED
        private double _epochMin = double.PositiveInfinity;   // R127 (A-14): the lowest sample since the edge epoch began — the witness that a low phase was observed
        private bool _downArmed;          // never armed at rest — a down stamps only after an up stamp armed it (the old laws' own asymmetry)
        // S11-03 (the V2 audit's resolution item): the crossing stamps are
        // FRACTIONAL stream positions — the linearly interpolated crossing
        // between the two bracketing samples. The integer stamp read a
        // 100.4-sample period as 100 or 101 (median 100): a 9.960 kHz tone
        // at 1 MS/s reported 10.000 kHz (+0.4%). The ring, the window
        // serials, the stale guard and the R282x rails are UNTOUCHED — only
        // the stamp's precision changed.
        private readonly double[] _crossings = new double[CrossingRing];
        private int _crossingCount;       // crossings held in the ring (<= 64)
        private int _crossingHead;        // next write position
        // R254-a (the duty EDGE law): the down-crossing ring — the Schmitt
        // law's other half, recorded when the armed state falls below
        // mid - band. Together with the up-ring it yields complete cycles:
        // duty_k = (down_k - up_k) / (up_(k+1) - up_k).
        private readonly double[] _downCrossings = new double[CrossingRing];
        private int _downCount;
        private int _downHead;
        // Crossings are tagged with a contiguous observation epoch. Indexed
        // capture gaps and overlaps retire the prior edge state; truly
        // adjacent windows retain the same serial.
        private readonly int[] _crossingWindow = new int[CrossingRing];
        private readonly int[] _downWindow = new int[CrossingRing];
        private int _windowSerial;   // 0 = the contiguous stream (rolling never bumps it)
        // Record counters may reset independently of the continuous edge
        // epoch. Unobserved gaps and overlapping replays cannot share it.
        private long _absIndex;
        private double _refMin;
        private double _refMax;
        private bool _refHas;
        // Derived edge thresholds change only when the run reference widens
        // or is rebuilt. Recomputing them for every sample was redundant on
        // stable signals (the common case after the first few cycles).
        private bool _refHasSpan;
        private double _refMid;
        private double _refBand;
        private double _refUpStampRail;
        private double _refDownStampRail;
        private double _refLowTransitionRail;
        private double _refHighTransitionRail;
        // R275 (the record window — the rolling-Vpp law): when positive,
        // the RECORD statistics (Vpp/min/max/mean/RMS) describe the LAST
        // _recWindow SAMPLES instead of everything since Reset — the
        // visible window of a rolling run, what the chart actually shows.
        // 0 keeps the since-reset law of the trigger/AUTO paths untouched.
        private long _recWindow;
        // the record's own sample clock (the eviction key; not the edge
        // clock _absIndex — AddWindow adopts true stream positions for the
        // EDGES, while the record simply counts what it was fed).
        private long _recTotal;
        // W <= ExactWindowMax: the exact sliding window — a circular buffer
        // of W samples with incremental sums, re-anchored every full wrap.
        // W > ExactWindowMax: no buffer; the OPEN segment (running
        // extremes, <= 1024 samples) plus closed 1024-sample summaries.
        private const int RecSegment = 1024;
        private const long ExactWindowMax = 8192;
        // R5-2 (the audit's 1M-ceiling find): the memory-depth ladder's
        // own TOP (100 k / 1 M / 5 M) — the stale 1 M silently clipped the
        // rolling record at the long rungs (1 s/div x 1 MS/s asks 10 M
        // samples for the VISIBLE window; the record quietly described a
        // 1 M tail — a TENTH of the span the chart showed, the R275 law
        // broken with Vpp/mean/RMS none the wiser). The segment summaries
        // keep the memory honest at the cap (~195 KB per channel); an ask
        // past the cap is NAMED by the caller (ApplyRecordWindow), never
        // silent. Public: the caller's honest answer key.
        public const long RecWindowCap = 5000000;
        private double[] _recOpenBuf;
        // Small exact windows are partitioned by physical buffer slot. Only
        // blocks touched since the last query need rescanning. Slot order
        // preserves the original strict-comparison tie behavior.
        private const int ExactExtremaBlockSize = 64;
        private double[] _exactBlockMin, _exactBlockMax;
        private bool[] _exactBlockHas, _exactBlockDirty;
        private double _recOpenMin;
        private double _recOpenMax;
        private double _recOpenSum;
        private double _recOpenSumSq;
        private long _recOpenCount;       // time slots, including gaps
        private long _recOpenFiniteCount; // finite observations among those slots
        private double[] _segMin;         // closed segment summaries (each exactly RecSegment samples)
        private double[] _segMax;
        private double[] _segSum;
        private double[] _segSumSq;
        private long[] _segFinite;        // finite observations per closed segment
        private long _segFiniteTotal;      // O(1) total across the live segment ring
        private long[] _segEnd;           // each closed segment's END record index (the eviction key)
        private int _segRingCap;
        private int _segRingHead;
        private int _segRingCount;
        // Monotone queues of closed segment slots. Equal extrema stay in
        // arrival order, matching the scan (including signed zero).
        private int[] _segMinQueue, _segMaxQueue;
        private int _segMinHead, _segMinTail, _segMaxHead, _segMaxTail;
        // R275 (the stale-edge guard): samples ADDED since the newest
        // up-crossing. A live tone keeps this under one period; a flat
        // stream grows it without bound; an idle stream (trigger waiting)
        // adds no samples, so its reading survives frozen — exactly the
        // asymmetry a bench counter shows.
        private long _samplesSinceUp;
        // S11-03: the previous FINITE sample + its presence — the
        // interpolation's left bracket (retired at non-finite samples).
        private double _lastSample;
        private bool _hasLastSample;
        // S11-08 (the V2 audit's finite-guard item): non-finite samples
        // fed to the run instrument — named, never silently zero.
        private long _nonFinite;
        // R276 (the fixed adaptation cadence): the reference check fires on
        // this counter's grid — every 1024 samples FED, whatever the caller's
        // chunk sizes (chunk-independence is the Signals/ house rule; an
        // end-of-chunk hook would make the rebuild timing chunk-dependent
        // and break it).
        private long _adaptFed;
        // Number of finite samples in the current edge epoch, capped above
        // the largest record. Record moments can retain pre-gap samples;
        // those must not seed a post-gap Schmitt reference.
        private long _edgeEpochFinite;
        private const long AdaptCadence = 1024;

        /// <summary>Read the SCPI set from ONE meter state. Monitor locks
        /// are reentrant: the existing property/frequency laws below run
        /// under this outer gate without changing their single-field behavior.
        /// A reset between two independent callers may still give them two
        /// different snapshots; this call only promises one coherent reply.</summary>
        public RunningMeasurementSnapshot Snapshot(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            lock (_gate)
            {
                return new RunningMeasurementSnapshot
                {
                    Count = Count,
                    Mean = Mean,
                    Min = Min,
                    Max = Max,
                    Vpp = Vpp,
                    Rms = Rms,
                    FrequencyHz = FrequencyHz(sampleRateHz)
                };
            }
        }

        /// <summary>Samples measured since the last Reset (with the R275
        /// record window active: the finite samples in the covered time
        /// slots — the last W..W+1023 slots for a segmented window).</summary>
        public long Count
        {
            get { lock (_gate) { return _recWindow > 0 ? RecordCount() : _count; } }
        }

        /// <summary>Minimum sample so far (0 before the first sample; with
        /// the record window: the minimum over the covered window).</summary>
        public double Min
        {
            get { lock (_gate) { return _recWindow > 0 ? RecordMin() : (_count == 0 ? 0.0 : _min); } }
        }

        /// <summary>Maximum sample so far (0 before the first sample; with
        /// the record window: the maximum over the covered window).</summary>
        public double Max
        {
            get { lock (_gate) { return _recWindow > 0 ? RecordMax() : (_count == 0 ? 0.0 : _max); } }
        }

        /// <summary>Peak-to-peak amplitude (0 before the first sample; with
        /// the record window: the peak-to-peak over the covered window — a
        /// transient that scrolled out of the window leaves the reading,
        /// exactly like the chart forgot it).</summary>
        public double Vpp
        {
            get { lock (_gate) { return _recWindow > 0 ? RecordMax() - RecordMin() : (_count == 0 ? 0.0 : _max - _min); } }
        }

        /// <summary>Arithmetic mean of all samples (0 before the first
        /// sample; with the record window: the mean over the covered
        /// window).</summary>
        public double Mean
        {
            get
            {
                lock (_gate)
                {
                    if (_recWindow > 0)
                    {
                        long n = RecordCount();
                        return n == 0 ? 0.0 : RecordSum() / n;
                    }
                    return _count == 0 ? 0.0 : _sum / _count;
                }
            }
        }

        /// <summary>Population RMS of all samples (0 before the first
        /// sample; with the record window: the RMS over the covered
        /// window).</summary>
        public double Rms
        {
            get
            {
                lock (_gate)
                {
                    if (_recWindow > 0)
                    {
                        long n = RecordCount();
                        return n == 0 ? 0.0 : Math.Sqrt(RecordSumSq() / n);
                    }
                    return _count == 0 ? 0.0 : Math.Sqrt(_sumSquares / _count);
                }
            }
        }

        /// <summary>R254-a (the duty EDGE law): the median high-time
        /// fraction over the LAST COMPLETE CYCLES in the crossing rings —
        /// per cycle, duty = (Schmitt down-crossing - up-crossing) /
        /// (next up-crossing - up-crossing), exactly what a scope's duty
        /// measurement is: edge to edge, immune to where the reference
        /// level sits, converging within a few cycles and stabilized by
        /// the same median outvoting as the frequency law. The OLD law
        /// (fraction of samples at/above the running mid-level) answered a
        /// different question: its reference converges FROM THE START of
        /// the run (early samples are misclassified forever), it has no
        /// hysteresis, and on a square whose period divides the sample
        /// rate unevenly it quantizes in phase-dependent steps (ENF's
        /// board round read 32%/36% "jumping every reading" on a signal
        /// he knew was 50%). A flat stream (no Vpp) reports 1.0 — always
        /// at the level; a stream with no COMPLETE cycle yet reports 0
        /// (nothing measured, honestly).</summary>
        public double Duty
        {
            get
            {
                lock (_gate)
                {
                if (_recWindow > 0)
                {
                    if (RecordCount() == 0) return 0.0;   // R275: the record law covers this getter too
                }
                else if (_count == 0) return 0.0;
                if (!_refHas) return 0.0; // no finite sample in the current edge epoch
                if (_refMax == _refMin) return 1.0;   // flat RUN: the level IS the high
                if (_crossingCount < 2 || _downCount < 1) return 0.0;   // no complete cycle yet
                // R275 (the stale-edge guard): the rings are run-continuous
                // by design, so after the signal goes flat the old cycles
                // would pair forever («duty از ۵۰٪ به ۲۸٫۵٪ پرید و ماند»).
                // Once the samples added since the newest up-crossing
                // exceed 3x the median period there is no recent cycle —
                // the honest answer is 0, not the ghost of the last sine.
                double livePeriod = MedianUpInterval();
                if (livePeriod > 0 && (double)_samplesSinceUp > 3.0 * livePeriod) return 0.0;

                // Walk both rings oldest -> newest (they are in stream
                // order by construction) and pair each up-crossing with
                // the first down-crossing after it; a cycle is complete
                // when that down precedes the NEXT up.
                int ups = _crossingCount;
                int oldestUp = (_crossingHead - _crossingCount + CrossingRing) % CrossingRing;
                int oldestDown = (_downHead - _downCount + CrossingRing) % CrossingRing;
                double[] duties = new double[ups - 1 < _downCount ? ups - 1 : _downCount];
                int found = 0;
                int downCursor = 0;   // index into the walked downs (0 = oldest)
                for (int k = 0; k + 1 < ups; k++)
                {
                    double up = _crossings[(oldestUp + k) % CrossingRing];
                    double nextUp = _crossings[(oldestUp + k + 1) % CrossingRing];
                    // advance the cursor to the first down AFTER this up
                    while (downCursor < _downCount
                        && _downCrossings[(oldestDown + downCursor) % CrossingRing] <= up)
                    {
                        downCursor++;
                    }
                    if (downCursor >= _downCount) break;
                    double down = _downCrossings[(oldestDown + downCursor) % CrossingRing];
                    if (down < nextUp && nextUp > up)
                    {
                        duties[found++] = (double)(down - up) / (nextUp - up);
                    }
                }
                if (found == 0) return 0.0;
                // the median over the complete cycles (reuse the tail
                // array; sort the filled prefix only)
                Array.Sort(duties, 0, found);
                return found % 2 == 1
                    ? duties[found / 2]
                    : 0.5 * (duties[found / 2 - 1] + duties[found / 2]);
                }
            }
        }

        /// <summary>Return to the initial state (nothing measured). Also
        /// clears the R275 record window (back to the since-reset law —
        /// StartTriggered's fresh-slate reset relies on this).</summary>
        public void Reset()
        {
            lock (_gate)
            {
            _count = 0;
            _min = 0;
            _max = 0;
            _sum = 0;
            _sumSquares = 0;
            _upArmed = true;    // R282z: armed-at-rest — the next rise stamps (the pre-R282x implicit law)
            _epochMin = double.PositiveInfinity;   // R127 (A-14): the witness restarts with the epoch
            _downArmed = false;
            _crossingCount = 0;
            _crossingHead = 0;
            _downCount = 0;
            _downHead = 0;
            ResetTransitionsLocked();   // R667 (MM-09)
            _absIndex = 0;      // R256: the whole instrument starts over
            _windowSerial = 0;
            _refMin = 0;
            _refMax = 0;
            _refHas = false;
            ClearEdgeThresholdsLocked();
            _samplesSinceUp = 0;   // R275: the stale-edge clock starts with the run
            _hasLastSample = false;   // S11-03: the interpolation's bracket starts with the run
            _lastSample = 0;
            _nonFinite = 0;   // S11-08
            _adaptFed = 0;      // R276: the adaptation cadence starts with the run
            _edgeEpochFinite = 0;
            _recWindow = 0;     // R275: a full reset returns to the since-reset law
            _recOpenBuf = null;
            _exactBlockMin = _exactBlockMax = null;
            _exactBlockHas = _exactBlockDirty = null;
            _segMin = null;
            _segMax = null;
            _segMinQueue = _segMaxQueue = null;
            _segSum = null;
            _segSumSq = null;
            _segEnd = null;
            _segFinite = null;
            _segRingCap = 0;
            ClearWindowedRecord();
            }
        }

        /// <summary>
        /// Reset record statistics only: count, min/max, sum and sumSquares.
        /// Edge state and its clock remain unchanged by this operation.
        /// AddWindow separately retires edges when indexed captures are not
        /// adjacent; callers without an index must mark a discontinuity.
        /// </summary>
        public void ResetRecord()
        {
            lock (_gate)
            {
            _count = 0;
            _min = 0;
            _max = 0;
            _sum = 0;
            _sumSquares = 0;
            // R275: with a record window active the windowed record restarts
            // too (the record is the thing this method resets, whatever its
            // law); the window CONFIGURATION survives — it is the run's own
            // law, set at StartRolling. The edge rings, the Schmitt state
            // and the reference are untouched (R256, unchanged).
            ClearWindowedRecord();
            }
        }

        /// <summary>R275 (the rolling record window): make the record
        /// statistics — Vpp/min/max/mean/RMS — describe the LAST
        /// windowSamples SAMPLES instead of everything since Reset.
        /// Rolling calls this with the VISIBLE window (10 x s/div at the
        /// run's rate); the trigger/AUTO paths never call it (window 0 =
        /// the R256 per-capture law, bit-identical). The value is capped
        /// at RecWindowCap (the deep-memory class) and CLAMPED, not
        /// refused. Setting the value it already has is a no-op, so a
        /// live knob drag never churns the record. The edge rings, the
        /// Schmitt state and the run-continuous reference all survive:
        /// this law touches the RECORD only.
        /// R5-3 (the audit's stats item): a CHANGE of value KEEPS THE
        /// OVERLAP — the record is the stream's own contiguous history,
        /// not the knob's shadow (the mirror's rate-change philosophy:
        /// the pre-change history STAYS at its own truth). The old law
        /// restarted the record from ZERO on every change: Vpp/mean/RMS
        /// read an empty (then partial) record until a full W of NEW
        /// samples arrived — seconds of knowingly wrong numbers after one
        /// knob turn. The reshape (ReshapeRecordLocked) keeps the newest
        /// min(held, W) samples (exact-to-exact, sums re-anchored in one
        /// pass), folds them into segment summaries (exact-to-segment,
        /// RecordAdd's own arithmetic), or keeps the summaries whole
        /// (segment-to-segment — the per-1024 summaries are W-independent;
        /// the stale tail drops by the new W's own eviction). ONE lossy
        /// corner, NAMED: segment-to-exact restarts honestly (summaries
        /// cannot become samples; the refill is bounded by
        /// ExactWindowMax samples), and so does a to/from-zero change
        /// (the since-Reset clock is that law's own semantics). Proven in
        /// tools/mirrors/mirror_r53.py.</summary>
        public void SetRecordWindow(long windowSamples)
        {
            lock (_gate)
            {
            if (windowSamples < 0) throw new ArgumentOutOfRangeException("windowSamples");
            long w = windowSamples > RecWindowCap ? RecWindowCap : windowSamples;
            if (w == _recWindow && (w == 0 || RecordShapeAllocated(w))) return;   // same law, no restart
            _recWindow = w;   // R5-3: the reshape's eviction reads the NEW law
            ReshapeRecordLocked(w);
            }
        }

        /// <summary>R5-3: the record's shape allocation (the plain tail —
        /// the first set, the honest restarts). The segment ring:
        /// floor(W/1024) + 3 — the eviction keeps at most
        /// floor((W+1023)/1024)+1 live summaries, so the ring can never
        /// legitimately overflow; the +3 is the head-room guard.</summary>
        private void AllocateRecordShapeLocked(long w)
        {
            if (w > ExactWindowMax)
            {
                _segRingCap = (int)(w / RecSegment) + 3;
                _segMin = new double[_segRingCap];
                _segMax = new double[_segRingCap];
                _segSum = new double[_segRingCap];
                _segSumSq = new double[_segRingCap];
                _segEnd = new long[_segRingCap];
                _segFinite = new long[_segRingCap];
                InitSegmentExtrema();
            }
            else if (w > 0)
            {
                _recOpenBuf = new double[(int)w];   // the exact sliding window (int-cast: an array index is int)
                InitExactBlocks();
            }
        }

        /// <summary>R5-3 (the audit's stats item): the RESHAPE — carry the
        /// record's live data across a window change (the caller owns the
        /// gate and has already set _recWindow to the NEW law). The exact
        /// shape's live samples gather in TIME ORDER (young: slots
        /// 0..live-1; full: the oldest sits at the next write slot); the
        /// newest min(live, W) survive. A window change is a rare user
        /// action — the O(W) gather and the fresh shape allocation are the
        /// change's own cost, never the per-sample hot path's (the R251c
        /// law).</summary>
        private void ReshapeRecordLocked(long w)
        {
            bool oldExact = _recOpenBuf != null;
            bool oldSegment = _segMin != null;

            if (w == 0 || (oldSegment && w <= ExactWindowMax) || (!oldExact && !oldSegment))
            {
                // the plain tail: to-zero (the since-Reset clock is that
                // law's own semantics), segment-to-exact (the NAMED lossy
                // corner — summaries cannot become samples; the refill is
                // bounded by ExactWindowMax samples), or the shapeless
                // first set.
                _recOpenBuf = null;
                _exactBlockMin = _exactBlockMax = null;
                _exactBlockHas = _exactBlockDirty = null;
                _segMin = null;
                _segMax = null;
                _segMinQueue = _segMaxQueue = null;
                _segSum = null;
                _segSumSq = null;
                _segEnd = null;
                _segFinite = null;
                _segRingCap = 0;
                ClearWindowedRecord();
                AllocateRecordShapeLocked(w);
                return;
            }

            if (oldExact)
            {
                // gather the live samples, oldest first
                int cap = _recOpenBuf.Length;
                int live = (int)(_recOpenCount < cap ? _recOpenCount : cap);
                var samples = new double[live];
                if (live == cap)
                {
                    int start = (int)(_recTotal % cap);   // the next write slot holds the OLDEST
                    for (int i = 0; i < live; i++)
                    {
                        samples[i] = _recOpenBuf[(start + i) % cap];
                    }
                }
                else
                {
                    Array.Copy(_recOpenBuf, samples, live);   // young: already in time order
                }
                int keep = live > w ? (int)w : live;   // w <= RecWindowCap fits an int
                var kept = new double[keep];
                Array.Copy(samples, live - keep, kept, 0, keep);
                double s = 0, ss = 0;
                long finite = 0;
                for (int i = 0; i < keep; i++)
                {
                    double v = kept[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    s += v;
                    ss += v * v;
                    finite++;
                }

                if (w > ExactWindowMax)
                {
                    // exact -> segment: fold the kept samples through
                    // RecordAdd's OWN arithmetic (the fresh-construction
                    // parity — the mirror's R4 proof)
                    _recOpenBuf = null;
                    _exactBlockMin = _exactBlockMax = null;
                    _exactBlockHas = _exactBlockDirty = null;
                    _segMin = null;
                    _segMax = null;
                    _segSum = null;
                    _segSumSq = null;
                    _segEnd = null;
                    _segFinite = null;
                    _segRingCap = 0;
                    ClearWindowedRecord();
                    AllocateRecordShapeLocked(w);
                    for (int i = 0; i < keep; i++)
                    {
                        RecordAdd(kept[i]);
                    }
                    // nothing evicts: keep <= ExactWindowMax < w
                    return;
                }

                // exact -> exact: the kept tail in time order at slots
                // 0..keep-1, the sums re-anchored in one pass, the clock
                // riding the kept count
                _recOpenBuf = new double[(int)w];
                Array.Copy(kept, _recOpenBuf, keep);
                InitExactBlocks();
                _segMin = null;
                _segMax = null;
                _segSum = null;
                _segSumSq = null;
                _segEnd = null;
                _segFinite = null;
                _segRingCap = 0;
                _recOpenCount = keep;
                _recOpenFiniteCount = finite;
                _segFiniteTotal = 0;
                _recTotal = keep;
                _recOpenSum = s;
                _recOpenSumSq = ss;
                _recOpenMin = 0;
                _recOpenMax = 0;
                return;
            }

            // segment -> segment: the summaries are per-1024 INDEPENDENT of
            // W — keep the live ones (the oldest beyond the new capacity
            // drop), keep the OPEN segment and the record clock, then let
            // the new W's own eviction drop the now-stale tail
            int newCap = (int)(w / RecSegment) + 3;
            int keepSegs = _segRingCount > newCap ? newCap : _segRingCount;
            int dropSegs = _segRingCount - keepSegs;
            var nMin = new double[newCap];
            var nMax = new double[newCap];
            var nSum = new double[newCap];
            var nSumSq = new double[newCap];
            var nEnd = new long[newCap];
            var nFinite = new long[newCap];
            long finiteTotal = 0;
            for (int i = 0; i < keepSegs; i++)
            {
                int from = (_segRingHead + dropSegs + i) % _segRingCap;
                nMin[i] = _segMin[from];
                nMax[i] = _segMax[from];
                nSum[i] = _segSum[from];
                nSumSq[i] = _segSumSq[from];
                nEnd[i] = _segEnd[from];
                nFinite[i] = _segFinite[from];
                finiteTotal += nFinite[i];
            }
            _segMin = nMin;
            _segMax = nMax;
            _segSum = nSum;
            _segSumSq = nSumSq;
            _segEnd = nEnd;
            _segFinite = nFinite;
            _segFiniteTotal = finiteTotal;
            _segRingCap = newCap;
            _segRingHead = 0;
            _segRingCount = keepSegs;
            InitSegmentExtrema();
            for (int i = 0; i < keepSegs; i++) AddSegmentExtrema(i);
            while (_segRingCount > 0)
            {
                long end = _segEnd[_segRingHead];
                if (end <= _recTotal - _recWindow)
                {
                    _segFiniteTotal -= _segFinite[_segRingHead];
                    RemoveSegmentExtrema(_segRingHead);
                    _segRingHead = (_segRingHead + 1) % _segRingCap;
                    _segRingCount--;
                }
                else
                {
                    break;
                }
            }
        }

        /// <summary>R275: the windowed record's shape is allocated for the
        /// CURRENT law (the no-op guard needs to know a restart already
        /// happened — a fresh SetRecordWindow after a reset must not be
        /// swallowed by a stale shape).</summary>
        private bool RecordShapeAllocated(long w)
        {
            if (w > ExactWindowMax) return _segMin != null && _segRingCap >= (int)(w / RecSegment) + 3;
            return _recOpenBuf != null && _recOpenBuf.Length == w;
        }

        /// <summary>R275: clear the windowed record's COUNTERS — the
        /// summaries, the open segment and the record clock restart; the
        /// allocated shape (the buffer / the summary ring) survives, ready
        /// to refill (a ResetRecord inside a windowed run must never leave
        /// the record shapeless — RecordAdd would face a null buffer).
        /// Stale slots are never read: every read is guarded by the
        /// counts. The window value itself is the caller's law and
        /// survives too.</summary>
        private void ClearWindowedRecord()
        {
            _recTotal = 0;
            _recOpenCount = 0;
            _recOpenFiniteCount = 0;
            _segFiniteTotal = 0;
            _recOpenMin = 0;
            _recOpenMax = 0;
            _recOpenSum = 0;
            _recOpenSumSq = 0;
            _segRingHead = 0;
            _segRingCount = 0;
            _segMinHead = _segMinTail = _segMaxHead = _segMaxTail = 0;
            if (_exactBlockDirty != null)
                for (int i = 0; i < _exactBlockDirty.Length; i++) _exactBlockDirty[i] = true;
        }

        /// <summary>R276 (the wire-swap law): runs on the fixed internal
        /// cadence (every AdaptCadence samples fed — chunk-independent by
        /// construction). When a record window is active, the edge
        /// instrument's RUN-continuous reference (R256 — correct for a
        /// stationary signal) is compared against the record window's OWN
        /// extremes; when the signal can no longer drive the Schmitt, the
        /// instrument is re-referenced from the window and the reading
        /// converges on the NEW source within a couple of cycles — no
        /// Stop/Run (his «مشکلات الکی که با یه ران و ساب حل می‌شن»).
        /// The trigger conditions (any one rebuilds):
        ///   * the window can no longer reach BOTH Schmitt thresholds
        ///     (mid+band / mid−band, the AddSample band law verbatim,
        ///     reversal floor included) — a new level arms once and never
        ///     re-arms (his frozen-frequency wire swap), a smaller signal
        ///     sits inside the old band and never crosses at all, and a
        ///     STARTUP TRANSIENT that poisoned the reference (his first
        ///     incident: freq 0 from sample one) leaves the tone's peaks
        ///     under the poisoned mid+band — all the same law: the window
        ///     cannot drive the instrument;
        ///   * the reference is flat while the window is alive — a signal
        ///     arrived after a DC era (the Schmitt block never ran);
        ///   * the pace went stale — 3x the median period without an
        ///     up-crossing (the R275 guard's own condition, promoted here
        ///     to a rebuild trigger: the signal's pace changed that much).
        /// A FLAT window never rebuilds (silence stays the guard's honest
        /// 0 — a flat reference has no crossings to miss, and rebuilding
        /// onto it would turn the after-sine duty 0 into a flat-run 1.0,
        /// breaking the R275 law). A healthy stationary signal never
        /// trips any condition: its window reaches both thresholds of its
        /// own reference (the mirror pins a steady run with zero
        /// rebuilds). Window 0 (trigger/AUTO) returns immediately — the
        /// R256 regime governs there.</summary>
        private void AdaptStaleReference()
        {
            if (_recWindow <= 0) return;   // the rolling law only (window 0 = the R256 trigger regime)
            if (!_refHas) return;
            if (RecordCount() == 0) return;
            // Record extrema may still include samples before a NaN gap.
            // Wait until the retained record lies wholly in this epoch.
            if (_edgeEpochFinite < RecordSlotCount()) return;
            double rmin = RecordMin();
            double rmax = RecordMax();
            if (rmax <= rmin) return;   // a flat window: silence belongs to the R275 guard, not to a rebuild

            double refVpp = _refMax - _refMin;
            if (refVpp <= 0)
            {
                // the reference is flat but the window is alive — a signal
                // arrived after a DC era (the edge law never ran: it needs
                // _refMax > _refMin)
                RebuildEdgeReference(rmin, rmax);
                return;
            }

            // R282x: the drives question follows the asymmetric law — can
            // the window's own extremes still reach BOTH stamp rails? (The
            // arm rails sit at mid, so a composite's shallow dips never
            // starve the detector — only a signal that can no longer reach
            // a stamp rail rebuilds.)
            double mid = 0.5 * (_refMin + _refMax);
            double band = 0.05 * refVpp;
            bool drives = rmax >= mid + band && rmin <= mid - band;
            bool paceStale = false;
            bool havePace = _crossingCount >= 2;
            if (havePace)
            {
                double median = MedianUpInterval();
                if (median > 0 && (double)_samplesSinceUp > 3.0 * median) paceStale = true;
            }
            // R629 (C37): `drives` is a PROXY for "is the signal still
            // driving the detector", and a record window shorter than one
            // cycle cannot answer it -- the extremes of half a sine do not
            // reach both rails however healthy the signal is. The rebuild
            // that followed zeroed _crossingCount, which FrequencyHz needs
            // two of, and because the cadence is counted in SAMPLES a fast
            // rate reached the next check long before two crossings could
            // accumulate: a 50 Hz sine at 1 MS/s on 1 ms/div blanked every
            // tick for eight seconds and the true reading never appeared.
            // Two rules, both the same discipline -- an unanswerable
            // question must not return a verdict:
            //
            //  1. DIRECT EVIDENCE OUTRANKS THE PROXY. Once two crossings
            //     exist the pace is measured, and that measurement answers
            //     the staleness question outright; a short window's
            //     extremes must not overrule it.
            //  2. THE PROXY MAY ONLY CONDEMN WHAT THE WINDOW WATCHED. If
            //     the most recent up-crossing lies outside the record
            //     window, the window never saw the signal drive, so
            //     !drives means "I cannot see it", not "it is gone".
            //     Nothing has ever driven it is the one case where the
            //     proxy is all there is, and there it still rules.
            //
            // A signal that truly stops is unaffected: silence makes the
            // window flat (handled above) or trips paceStale, which rule 1
            // deliberately leaves as the ONLY amplitude-independent way to
            // declare the epoch over. A signal that shrinks while alive
            // still re-references, because its up-crossings keep landing
            // inside the window.
            bool windowWatchedItDrive = _crossingCount == 0
                || (double)_samplesSinceUp <= (double)RecordCount();
            if (paceStale || (!havePace && windowWatchedItDrive && !drives))
            {
                RebuildEdgeReference(rmin, rmax);
            }
        }

        /// <summary>R276: re-reference the edge instrument from the record
        /// window's extremes and start a new edge epoch — the rings, the
        /// Schmitt arm state and the chatter floor belonged to a signal
        /// that no longer exists. The stale clock keeps running: a live
        /// signal's next up-crossing re-zeroes it; silence keeps the R275
        /// guard's honest 0. The run-continuous reference law resumes
        /// per-sample from the new base (it can widen again as the signal
        /// does).</summary>
        private void RebuildEdgeReference(double rmin, double rmax)
        {
            _refMin = rmin;
            _refMax = rmax;
            RefreshEdgeThresholdsLocked();
            _upArmed = true;    // R282z: "re-arm" = ready to stamp the next rise (the R276 rebuild's own word, the pre-R282x semantics)
            _epochMin = double.PositiveInfinity;   // R127 (A-14): the witness restarts with the epoch
            _downArmed = false;
            _crossingCount = 0;
            _crossingHead = 0;
            _downCount = 0;
            _downHead = 0;
            // R667 (MM-09): the reference the transition rails are built
            // on just moved, so the edges timed against the OLD span are
            // not comparable to the ones that follow. Dropping them is
            // the same decision R276 already makes for the crossing
            // rings, for the same reason.
            ResetTransitionsLocked();
        }

        // Called under _gate whenever the run's reference extrema change.
        // Keep the expression order identical to AddSample's former
        // per-sample calculations so cached rails make the same decisions.
        private void RefreshEdgeThresholdsLocked()
        {
            double span = _refMax - _refMin;
            _refHasSpan = _refMax > _refMin;
            _refMid = 0.5 * (_refMin + _refMax);
            _refBand = 0.05 * span;
            _refUpStampRail = _refMid + _refBand;
            _refDownStampRail = _refMid - _refBand;
            _refLowTransitionRail = _refMin + 0.10 * span;
            _refHighTransitionRail = _refMin + 0.90 * span;
        }

        private void ClearEdgeThresholdsLocked()
        {
            _refHasSpan = false;
            _refMid = 0.0;
            _refBand = 0.0;
            _refUpStampRail = 0.0;
            _refDownStampRail = 0.0;
            _refLowTransitionRail = 0.0;
            _refHighTransitionRail = 0.0;
        }

        /// <summary>R667 (MM-09): the transition instrument's own clear.
        /// Called from every place that clears the crossing rings, and
        /// from nowhere else.</summary>
        private void ResetTransitionsLocked()
        {
            _riseCount = 0;
            _riseHead = 0;
            _fallCount = 0;
            _fallHead = 0;
            _transZone = 0;
            _transHas = false;
            _lowRailEntry = double.NaN;
            _highRailEntry = double.NaN;
        }

        // Edges and interpolation brackets are meaningful only inside a
        // continuous epoch. Keep record statistics separate so callers can
        // decide whether the pre-gap finite samples still belong to them.
        private void ResetEdgeEpochLocked()
        {
            _upArmed = true;
            _downArmed = false;
            _epochMin = double.PositiveInfinity;
            _crossingCount = _crossingHead = 0;
            _downCount = _downHead = 0;
            _refHas = false;
            _refMin = _refMax = 0;
            ClearEdgeThresholdsLocked();
            _hasLastSample = false;
            _lastSample = 0;
            _samplesSinceUp = 0;
            _edgeEpochFinite = 0;
            ResetTransitionsLocked();
        }

        /// <summary>Retire the rolling measurement record and edge state at
        /// a known wire/grid discontinuity. The configured rolling window
        /// remains in force; later samples start a new partial record.</summary>
        public void MarkDiscontinuity()
        {
            lock (_gate)
            {
                ResetRecord();
                ResetEdgeEpochLocked();
            }
        }

        /// <summary>Measure a chunk of the stream (in stream order).</summary>
        public void Add(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            lock (_gate)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    AddSample(samples[i]);
                }
            }
        }

        /// <summary>Diagnostic equivalent of Add. Times are Stopwatch ticks
        /// and include descheduling, not just CPU. Use only on sampled chunks.</summary>
        public void AddProfiled(double[] samples, out long waitTicks, out long heldTicks)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            long before = System.Diagnostics.Stopwatch.GetTimestamp();
            lock (_gate)
            {
                long acquired = System.Diagnostics.Stopwatch.GetTimestamp();
                waitTicks = acquired - before;
                for (int i = 0; i < samples.Length; i++) AddSample(samples[i]);
                heldTicks = System.Diagnostics.Stopwatch.GetTimestamp() - acquired;
            }
        }

        /// <summary>
        /// The rolling acquisition's per-tick Vpp accumulator needs only
        /// finite-sample count and extrema. It must not run the full edge,
        /// frequency, duty and transition instrument a second time for the
        /// same slice. This fast path is intentionally limited to the
        /// non-windowed scratch meter used by RecordAcquisitionVpp.
        /// </summary>
        public void AddExtremaOnly(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            lock (_gate)
            {
                if (_recWindow > 0)
                    throw new InvalidOperationException(
                        "AddExtremaOnly is valid only for a per-tick, non-windowed Vpp meter.");

                for (int i = 0; i < samples.Length; i++)
                {
                    double sample = samples[i];
                    if (double.IsNaN(sample) || double.IsInfinity(sample))
                        continue;

                    if (_count == 0)
                    {
                        _min = sample;
                        _max = sample;
                    }
                    else
                    {
                        if (sample < _min) _min = sample;
                        if (sample > _max) _max = sample;
                    }
                    _count++;
                }
            }
        }

        /// <summary>Feed a captured window at its output-grid position.
        /// Only exactly adjacent windows are continuous observations. A gap
        /// may hide any number of edges; an overlap repeats old samples.
        /// Neither may be used to manufacture crossings, periods or partial
        /// transitions across the boundary. Reset edge state but retain the
        /// record, which callers may have reset separately for this capture.
        /// Truly adjacent windows share an edge serial and can be measured
        /// as one observed stream.</summary>
        public void AddWindow(double[] samples, long absoluteStartIndex)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (absoluteStartIndex < 0) throw new ArgumentOutOfRangeException("absoluteStartIndex");
            lock (_gate)
            {
                if (samples.Length == 0) return;
                bool continuous = absoluteStartIndex == _absIndex;
                if (!continuous)
                {
                    ResetEdgeEpochLocked();
                    _absIndex = absoluteStartIndex;
                }
                if (!continuous || _windowSerial == 0) _windowSerial++;
                for (int i = 0; i < samples.Length; i++)
                {
                    AddSample(samples[i]);
                }
            }
        }

        /// <summary>
        /// Measured frequency in Hz: the MEDIAN interval between the LAST
        /// 64 up-crossings (the Schmitt law below), so the reading
        /// converges within a few cycles and stays honest on SHORT
        /// captures too — a density estimate ((crossings-1)/span) is
        /// dragged by every single crossing, and the machine's round-5
        /// run read 50.99 Hz for a true noisy 50 Hz because one noise
        /// spike rode the still-tiny startup band (crossing #1 at sample
        /// 3) and a 1 s capture never fills the ring to evict it. The
        /// median needs HALF the intervals to agree before it moves:
        /// stowaways are outvoted, genuine periods agree to the sample.
        /// Returns 0 until two crossings exist. See the file header for
        /// the full metrology notes.
        /// </summary>
        public double FrequencyHz(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            lock (_gate)
            {
            double median = MedianUpInterval();
            if (median <= 0) return 0.0;
            // R275 (the stale-edge guard — his DC verdict: «DC رو که بهش
            // می‌دم فرکانس قبلی روش می‌مونه»): the rings are run-continuous
            // by design (R256), so a stream that went flat mints no new
            // crossings and the old median would answer FOREVER. The
            // reading now zeroes once the samples added since the newest
            // up-crossing exceed 3x the median period: a live tone cannot
            // trip it (its newest crossing is under one period old), a
            // flat stream zeroes within three periods of silence, and an
            // idle stream (trigger between captures) adds no samples, so
            // its frozen reading survives — the bench counter's own
            // asymmetry.
            if ((double)_samplesSinceUp > 3.0 * median) return 0.0;
            return sampleRateHz / median;
            }
        }

        /// <summary>Median observed up-crossing interval in samples, shared
        /// by FrequencyHz and the Duty stale-edge guard. AddWindow retires
        /// crossings at an unobserved gap or overlap. Returns 0 until two
        /// crossings in a continuous observed epoch exist.</summary>
        private double MedianUpInterval()
        {
            if (_crossingCount < 2) return 0.0;
            int intervals = _crossingCount - 1;
            double[] inWindow = new double[intervals];
            double[] all = new double[intervals];
            int sameWindow = 0, total = 0;
            int oldest = (_crossingHead - _crossingCount + CrossingRing) % CrossingRing;
            for (int k = 0; k < intervals; k++)
            {
                double before = _crossings[(oldest + k) % CrossingRing];
                double after = _crossings[(oldest + k + 1) % CrossingRing];
                if (after <= before) continue;   // defensive: a never-monotone stamp never divides
                all[total++] = after - before;
                if (_crossingWindow[(oldest + k) % CrossingRing]
                    == _crossingWindow[(oldest + k + 1) % CrossingRing])
                {
                    inWindow[sameWindow++] = after - before;
                }
            }
            if (sameWindow >= 1)
            {
                Array.Sort(inWindow, 0, sameWindow);
                return sameWindow % 2 == 1
                    ? (double)inWindow[sameWindow / 2]
                    : 0.5 * (inWindow[sameWindow / 2 - 1] + inWindow[sameWindow / 2]);
            }
            if (total == 0) return 0.0;
            Array.Sort(all, 0, total);
            return total % 2 == 1
                ? (double)all[total / 2]
                : 0.5 * (all[total / 2 - 1] + all[total / 2]);
        }

        private static void AddTransition(double[] ring, ref int head, ref int count, double value)
        {
            ring[head] = value;
            head = (head + 1) % TransitionRing;
            if (count < TransitionRing) count++;
        }

        private static double MedianOf(double[] ring, int count)
        {
            if (count < 1) return 0.0;
            var copy = new double[count];
            Array.Copy(ring, copy, count);
            Array.Sort(copy);
            return (count & 1) == 1
                ? copy[count >> 1]
                : 0.5 * (copy[(count >> 1) - 1] + copy[count >> 1]);
        }

        /// <summary>R667 (MM-09): the median 10%-90% RISE time of the run,
        /// in seconds. Zero when no complete rising transition has been
        /// observed - never a guess, and never the sample interval
        /// standing in for an edge too fast to time.</summary>
        public double RiseSeconds(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            lock (_gate)
            {
                double m = MedianOf(_riseSamples, _riseCount);
                return m > 0.0 ? m / sampleRateHz : 0.0;
            }
        }

        /// <summary>R667 (MM-09): the median 90%-10% FALL time of the run,
        /// in seconds, on the same terms as RiseSeconds.</summary>
        public double FallSeconds(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            lock (_gate)
            {
                double m = MedianOf(_fallSamples, _fallCount);
                return m > 0.0 ? m / sampleRateHz : 0.0;
            }
        }

        /// <summary>R667 (MM-09): how many complete rising and falling
        /// transitions the medians above were taken over. A reading backed
        /// by one edge and a reading backed by sixty-four are not the same
        /// reading, and a caller may now tell them apart.</summary>
        public int RiseCount { get { lock (_gate) { return _riseCount; } } }
        public int FallCount { get { lock (_gate) { return _fallCount; } } }

        /// <summary>R667 (MM-09): FALSE, stated in the API rather than in
        /// a comment. The 10%/90% rails are built on the run's min/max
        /// span, not on IEEE 181 top/base, so on a waveform with overshoot
        /// this reading is OPTIMISTIC - it crosses an inflated span in the
        /// same time. IeeePulseMetrics is the certified-reference path.</summary>
        public bool TransitionReferenceIsStateBased { get { return false; } }

        /// <summary>S11-03: the sub-sample crossing position between the
        /// previous sample (index-1) and the stamping sample (index) —
        /// linear interpolation onto the rail. The R282x rail decisions
        /// (arm/stamp) are UNTOUCHED; only the stamp's precision changed.
        /// Belt: a degenerate bracket (no previous sample, or a vertical
        /// step) stamps AT the sample, exactly the old integer law.</summary>
        private static double InterpolatedCrossing(long index, double rail,
            double prev, double cur)
        {
            // R58 (the console-debt round): only a DEGENERATE bracket
            // (prev == cur) stamps the integer — the born-broken `<= 0`
            // guard ate every FALLING edge since R37 (the down stamp was
            // the integer sample, duty read +0.45 samples on a 0/1
            // square: 0.2545/0.7045 on his bench).
            double denom = cur - prev;
            if (denom == 0) return index;
            double f = (rail - prev) / denom;
            if (f < 0.0) f = 0.0;
            if (f > 1.0) f = 1.0;
            return index - 1 + f;
        }

        private void AddSample(double sample)
        {
            // A non-finite sample does not enter moments, but its slot is
            // still a discontinuity: neither interpolation nor a period or
            // transition may join the finite samples on its two sides.
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                _nonFinite++;
                if (_recWindow > 0) RecordAdd(double.NaN); // missing time still ages the visible window
                ResetEdgeEpochLocked();
                _absIndex++;
                return;
            }
            // R275 (the stale-edge clock): advances on every sample FED —
            // an idle stream (trigger waiting) advances nothing, so a
            // frozen reading survives; zeroed the moment an up-crossing
            // stamps (a live tone keeps it under one period).
            if (_edgeEpochFinite < RecWindowCap + RecSegment) _edgeEpochFinite++;
            if (sample < _epochMin) _epochMin = sample;   // R127 (A-14): every finite sample feeds the witness (it is judged at the stamp site against the then-mid)
            _samplesSinceUp++;

            if (_recWindow > 0)
            {
                RecordAdd(sample);   // R275: the windowed record law
            }
            else
            {
                if (_count == 0)
                {
                    _min = sample;
                    _max = sample;
                }
                else
                {
                    if (sample < _min) _min = sample;
                    if (sample > _max) _max = sample;
                }

                _sum += sample;
                _sumSquares += sample * sample;
                _count++;
            }

            // R256: the run-continuous reference. The RECORD min/max above
            // reset per capture (Vpp/mean/RMS per window — bench semantics);
            // the Schmitt's mid/band must NOT — a window that opens on the
            // low phase would otherwise rebuild the reference FROM the low
            // phase, park mid ON the low level and mint a FALSE up-crossing
            // mid-phase (the python mirror caught ups stamped at a FALLING
            // edge and zero downs with the per-record rebuild). The rings,
            // the Schmitt state and this reference are the RUN's edge
            // measurement — one continuous instrument.
            bool referenceExpanded = false;
            if (!_refHas)
            {
                _refMin = sample;
                _refMax = sample;
                _refHas = true;
                referenceExpanded = true;
            }
            else
            {
                if (sample < _refMin)
                {
                    _refMin = sample;
                    referenceExpanded = true;
                }
                if (sample > _refMax)
                {
                    _refMax = sample;
                    referenceExpanded = true;
                }
            }

            // The thresholds are a pure function of the run extrema. Refresh
            // only when a new extreme arrives; a steady waveform then avoids
            // six multiplications/additions on every sample.
            if (referenceExpanded) RefreshEdgeThresholdsLocked();

            if (_refHasSpan)
            {
                double mid = _refMid;
                double band = _refBand;

                // R282x: the asymmetric Schmitt law. The stamp thresholds
                // retain the original mid +/- 5% calculation; re-arm stays
                // at mid, preserving the composite-waveform correction.
                if (!_upArmed)
                {
                    if (sample < mid) _upArmed = true;
                }
                else if (sample >= _refUpStampRail)
                {
                    _upArmed = false;
                    _samplesSinceUp = 0;
                    if (_epochMin < mid)
                    {
                        _crossings[_crossingHead] = InterpolatedCrossing(_absIndex,
                            _refUpStampRail, _hasLastSample ? _lastSample : sample, sample);
                        _crossingWindow[_crossingHead] = _windowSerial;
                        _crossingHead = (_crossingHead + 1) % CrossingRing;
                        if (_crossingCount < CrossingRing) _crossingCount++;
                    }
                }

                if (!_downArmed)
                {
                    if (sample > mid) _downArmed = true;
                }
                else if (sample <= _refDownStampRail)
                {
                    _downArmed = false;
                    _downCrossings[_downHead] = InterpolatedCrossing(_absIndex,
                        _refDownStampRail, _hasLastSample ? _lastSample : sample, sample);
                    _downWindow[_downHead] = _windowSerial;
                    _downHead = (_downHead + 1) % CrossingRing;
                    if (_downCount < CrossingRing) _downCount++;
                }

                // Transition measurement shares the same reference. The
                // previous-sample bracket is needed only on an actual zone
                // transition, not on every sample in a stable zone.
                int zone = sample <= _refLowTransitionRail
                    ? -1 : (sample >= _refHighTransitionRail ? 1 : 0);
                if (!_transHas)
                {
                    _transZone = zone;
                    _transHas = true;
                }
                else if (zone != _transZone)
                {
                    double prevForEdge = _hasLastSample ? _lastSample : sample;
                    if (zone == 0 && _transZone < 0)
                    {
                        _lowRailEntry = InterpolatedCrossing(_absIndex,
                            _refLowTransitionRail, prevForEdge, sample);
                    }
                    else if (zone > 0 && _transZone == 0 && !double.IsNaN(_lowRailEntry))
                    {
                        double t = InterpolatedCrossing(_absIndex,
                            _refHighTransitionRail, prevForEdge, sample) - _lowRailEntry;
                        if (t > 0.0) AddTransition(_riseSamples, ref _riseHead, ref _riseCount, t);
                        _lowRailEntry = double.NaN;
                    }
                    else if (zone == 0 && _transZone > 0)
                    {
                        _highRailEntry = InterpolatedCrossing(_absIndex,
                            _refHighTransitionRail, prevForEdge, sample);
                    }
                    else if (zone < 0 && _transZone == 0 && !double.IsNaN(_highRailEntry))
                    {
                        double t = InterpolatedCrossing(_absIndex,
                            _refLowTransitionRail, prevForEdge, sample) - _highRailEntry;
                        if (t > 0.0) AddTransition(_fallSamples, ref _fallHead, ref _fallCount, t);
                        _highRailEntry = double.NaN;
                    }
                    else if (zone > 0 && _transZone < 0)
                    {
                        _lowRailEntry = double.NaN;
                        _highRailEntry = double.NaN;
                    }
                    else if (zone < 0 && _transZone > 0)
                    {
                        _lowRailEntry = double.NaN;
                        _highRailEntry = double.NaN;
                    }
                    if (zone < 0) _highRailEntry = double.NaN;
                    if (zone > 0) _lowRailEntry = double.NaN;
                    _transZone = zone;
                }
            }

            _lastSample = sample;   // S11-03: the interpolation's left bracket
            _hasLastSample = true;
            _absIndex++;   // the sample clock never runs backwards within a run

            // R276 (the fixed adaptation cadence): the reference check runs
            // every AdaptCadence SAMPLES FED — a fixed internal grid, so the
            // rebuild decision depends only on the sample sequence, never on
            // how the caller chunked the stream (the Signals/ house rule).
            // A no-op at window 0 (the R256 trigger regime never adapts).
            _adaptFed++;
            if (_adaptFed % AdaptCadence == 0)
            {
                AdaptStaleReference();
            }
        }

        // ------------------------------------------------------------------
        // R275: the windowed record (the rolling-Vpp law). Two shapes:
        // W <= 8192 = an EXACT sliding window (a circular buffer of W
        // samples — every read is exact, the described set is precisely
        // the last W samples); W > 8192 = 1024-sample SEGMENT SUMMARIES
        // (the described set is the last W..W+1023 samples — the
        // granularity that keeps the memory at ~50 KB for a million-sample
        // window instead of 8 MB, documented in the header, never silent).
        // ------------------------------------------------------------------

        private void InitExactBlocks()
        {
            int blocks = (_recOpenBuf.Length + ExactExtremaBlockSize - 1) / ExactExtremaBlockSize;
            _exactBlockMin = new double[blocks]; _exactBlockMax = new double[blocks];
            _exactBlockHas = new bool[blocks]; _exactBlockDirty = new bool[blocks];
            for (int i = 0; i < blocks; i++) _exactBlockDirty[i] = true;
        }

        private void RefreshExactBlocks()
        {
            int live = (int)_recOpenCount;
            for (int b = 0; b < _exactBlockDirty.Length; b++)
            {
                if (!_exactBlockDirty[b]) continue;
                int start = b * ExactExtremaBlockSize;
                int end = Math.Min(start + ExactExtremaBlockSize, live);
                bool has = false; double min = 0, max = 0;
                for (int i = start; i < end; i++)
                {
                    double v = _recOpenBuf[i];
                    if (double.IsNaN(v)) continue;
                    if (!has) { min = max = v; has = true; }
                    else { if (v < min) min = v; if (v > max) max = v; }
                }
                _exactBlockHas[b] = has; _exactBlockMin[b] = min; _exactBlockMax[b] = max;
                _exactBlockDirty[b] = false;
            }
        }

        private void InitSegmentExtrema()
        {
            _segMinQueue = new int[_segRingCap + 1];
            _segMaxQueue = new int[_segRingCap + 1];
            _segMinHead = _segMinTail = _segMaxHead = _segMaxTail = 0;
        }

        private void AddSegmentExtrema(int slot)
        {
            if (_segFinite[slot] == 0) return;
            int cap = _segMinQueue.Length;
            while (_segMinHead != _segMinTail)
            {
                int last = _segMinTail == 0 ? cap - 1 : _segMinTail - 1;
                if (_segMin[_segMinQueue[last]] <= _segMin[slot]) break;
                _segMinTail = last;
            }
            _segMinQueue[_segMinTail] = slot;
            if (++_segMinTail == cap) _segMinTail = 0;
            while (_segMaxHead != _segMaxTail)
            {
                int last = _segMaxTail == 0 ? cap - 1 : _segMaxTail - 1;
                if (_segMax[_segMaxQueue[last]] >= _segMax[slot]) break;
                _segMaxTail = last;
            }
            _segMaxQueue[_segMaxTail] = slot;
            if (++_segMaxTail == cap) _segMaxTail = 0;
        }

        private void RemoveSegmentExtrema(int slot)
        {
            int cap = _segMinQueue.Length;
            if (_segMinHead != _segMinTail && _segMinQueue[_segMinHead] == slot)
                if (++_segMinHead == cap) _segMinHead = 0;
            if (_segMaxHead != _segMaxTail && _segMaxQueue[_segMaxHead] == slot)
                if (++_segMaxHead == cap) _segMaxHead = 0;
        }

        /// <summary>Feed one sample to the windowed record.</summary>
        private void RecordAdd(double sample)
        {
            bool finite = !double.IsNaN(sample) && !double.IsInfinity(sample);
            if (!finite) sample = double.NaN;
            if (_recOpenBuf != null)
            {
                int cap = _recOpenBuf.Length;
                int slot = (int)(_recTotal % cap);
                if (_recTotal >= cap)
                {
                    double leaving = _recOpenBuf[slot];
                    if (!double.IsNaN(leaving))
                    {
                        _recOpenSum -= leaving;
                        _recOpenSumSq -= leaving * leaving;
                        _recOpenFiniteCount--;
                    }
                }
                _recOpenBuf[slot] = sample;
                _exactBlockDirty[slot / ExactExtremaBlockSize] = true;
                if (finite)
                {
                    _recOpenSum += sample;
                    _recOpenSumSq += sample * sample;
                    _recOpenFiniteCount++;
                }
                _recOpenCount = _recTotal >= cap ? cap : _recTotal + 1;
                if (_recOpenCount == cap && (_recTotal + 1) % cap == 0)
                {
                    double sum = 0, sumSq = 0;
                    for (int i = 0; i < cap; i++)
                    {
                        double v = _recOpenBuf[i];
                        if (double.IsNaN(v)) continue;
                        sum += v;
                        sumSq += v * v;
                    }
                    _recOpenSum = sum;
                    _recOpenSumSq = sumSq;
                }
                _recTotal++;
                return;
            }

            // Segment boundaries are time slots, not finite observations.
            // A gap contributes no moments, but can evict old segments.
            if (finite)
            {
                if (_recOpenFiniteCount == 0)
                {
                    _recOpenMin = sample;
                    _recOpenMax = sample;
                }
                else
                {
                    if (sample < _recOpenMin) _recOpenMin = sample;
                    if (sample > _recOpenMax) _recOpenMax = sample;
                }
                _recOpenSum += sample;
                _recOpenSumSq += sample * sample;
                _recOpenFiniteCount++;
            }
            _recOpenCount++;
            if (_recOpenCount == RecSegment)
            {
                int tail = (_segRingHead + _segRingCount) % _segRingCap;
                if (_segRingCount == _segRingCap)
                {
                    _segFiniteTotal -= _segFinite[tail];
                    RemoveSegmentExtrema(tail);
                }
                _segFiniteTotal += _recOpenFiniteCount;
                _segMin[tail] = _recOpenMin;
                _segMax[tail] = _recOpenMax;
                _segSum[tail] = _recOpenSum;
                _segSumSq[tail] = _recOpenSumSq;
                _segFinite[tail] = _recOpenFiniteCount;
                _segEnd[tail] = _recTotal + 1;
                AddSegmentExtrema(tail);
                if (_segRingCount < _segRingCap) _segRingCount++;
                else _segRingHead = (_segRingHead + 1) % _segRingCap;
                _recOpenCount = 0;
                _recOpenFiniteCount = 0;
                _recOpenMin = _recOpenMax = 0;
                _recOpenSum = _recOpenSumSq = 0;
            }
            _recTotal++;
            while (_segRingCount > 0)
            {
                long end = _segEnd[_segRingHead];
                if (end <= _recTotal - _recWindow)
                {
                    _segFiniteTotal -= _segFinite[_segRingHead];
                    RemoveSegmentExtrema(_segRingHead);
                    _segRingHead = (_segRingHead + 1) % _segRingCap;
                    _segRingCount--;
                }
                else break;
            }
        }

        // The time span and the number of finite observations are distinct.
        private long RecordSlotCount()
        {
            return _recOpenCount + (long)_segRingCount * RecSegment;
        }

        private long RecordCount()
        {
            return _recOpenFiniteCount + _segFiniteTotal;
        }

        /// <summary>The windowed record's minimum (0 when empty).</summary>
        private double RecordMin()
        {
            if (RecordCount() == 0) return 0.0;
            bool has = false;
            double m = 0;
            if (_segMinHead != _segMinTail)
            {
                m = _segMin[_segMinQueue[_segMinHead]];
                has = true;
            }
            if (_recOpenBuf != null)
            {
                RefreshExactBlocks();
                for (int b = 0; b < _exactBlockHas.Length; b++)
                {
                    if (!_exactBlockHas[b]) continue;
                    double v = _exactBlockMin[b];
                    if (!has || v < m) { m = v; has = true; }
                }
            }
            else if (_recOpenFiniteCount > 0)
            {
                if (!has || _recOpenMin < m)
                {
                    m = _recOpenMin;
                    has = true;
                }
            }
            return has ? m : 0.0;
        }

        /// <summary>The windowed record's maximum (0 when empty).</summary>
        private double RecordMax()
        {
            if (RecordCount() == 0) return 0.0;
            bool has = false;
            double m = 0;
            if (_segMaxHead != _segMaxTail)
            {
                m = _segMax[_segMaxQueue[_segMaxHead]];
                has = true;
            }
            if (_recOpenBuf != null)
            {
                RefreshExactBlocks();
                for (int b = 0; b < _exactBlockHas.Length; b++)
                {
                    if (!_exactBlockHas[b]) continue;
                    double v = _exactBlockMax[b];
                    if (!has || v > m) { m = v; has = true; }
                }
            }
            else if (_recOpenFiniteCount > 0)
            {
                if (!has || _recOpenMax > m)
                {
                    m = _recOpenMax;
                    has = true;
                }
            }
            return has ? m : 0.0;
        }

        /// <summary>The windowed record's sample sum.</summary>
        private double RecordSum()
        {
            double s = _recOpenSum;
            for (int i = 0; i < _segRingCount; i++)
            {
                s += _segSum[(_segRingHead + i) % _segRingCap];
            }
            return s;
        }

        /// <summary>The windowed record's sum of squares.</summary>
        private double RecordSumSq()
        {
            double s = _recOpenSumSq;
            for (int i = 0; i < _segRingCount; i++)
            {
                s += _segSumSq[(_segRingHead + i) % _segRingCap];
            }
            return s;
        }
    }
}
