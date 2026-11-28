// =====================================================================
// ENF OcsFFT — Core / Devices / StreamPump.cs
// ---------------------------------------------------------------------------
// R251m (the stall wall): the pump that takes the border ring's drain
// OFF the UI thread. The R251-l A/B on the board machine closed the
// question of WHERE the loss lives:
//
//   * the ~500 ms stalls are ENVIRONMENTAL — they survived D3D9 and
//     D3D11 (R251-k), unlimited and 30-FPS caps, force-wait on and off,
//     a 200-point window and a 2 000-point one, and they hit in two
//     FLAVOURS (an fmax-only freeze of the UI thread while the chart
//     draw stays clean, and a dmax-only freeze of the chart's render
//     pass while the UI thread keeps ticking) — whichever thread touches
//     the graphics stack next is the one that pays;
//   * with force-wait ON + unlimited the run survived them ALL with
//     drop=0 every second (buf peaking at 136k of the 262k ring);
//   * with force-wait OFF + cap-30 the stalls clustered (25 stall-
//     seconds of 45), the ring PINNED at 262 144 and bled 2 449 723
//     samples — the UI thread could not repay between stalls.
//
// The UI thread cannot be made stall-proof (that layer is the driver's,
// not ours) — but the RING can be made stall-IMMUNE. This file moves
// the drain to a dedicated pump thread that never renders, never
// layouts, never touches WPF: it memcpy's frames from the border ring
// into a staging ring an order of magnitude deeper (1M samples per
// channel — ten seconds at 100 kS/s). A UI freeze of any length now
// only makes the DISPLAY lag; the data waits in staging, counted,
// ordered, and drop-free. Loss becomes possible again only if the UI
// thread stays dead longer than the staging wall — and that is a hang,
// not a stutter, a different bug with a different owner.
//
// Semantics (the same LIVE-STREAM contract as the border ring):
//   * the consumer (the scope's tick) pulls from the STAGING ring;
//     PumpOnce (the pump thread) moves everything the tap holds;
//   * ordering is preserved exactly — the pump never reorders, never
//     invents, never duplicates;
//   * a staging overflow drops the OLDEST and counts it
//     (OverflowDroppedSamples) — never silently, never laundered by
//     Reset;
//   * thread-safe: the pump thread and the UI thread may race freely
//     (one lock per ring; the pump takes the tap's lock and the
//     staging's lock strictly in sequence, never nested — no
//     lock-order deadlock is possible);
//   * the hop costs at most one pump pass (a 1 ms sleep cadence; up to
//     one scheduler quantum on systems without a 1 ms timer
//     resolution) — the tick pulls every 16 ms anyway, so the added
//     display latency is bounded by the tick the data would have
//     waited for regardless.
//
// Rolling runs only: the triggered collector already drains on its own
// background task and needs no wall.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>The staging ring: one device channel's samples as the UI
    /// thread sees them. Same interface, same honesty counters, same
    /// live-stream contract as the border ring it shields — the tick's
    /// slice law (R251c) engages on it unchanged.</summary>
    // R-8G-5: legacy staging — replaced by PlanarAcquisitionStore pages + SimdEnvelopePyramid (report #2/#3).
    public sealed class PumpedSampleSource : IWireIndexedSampleSource, IBufferedSampleSource,
        ILiveSampleSource, IDisposable
    {
        /// <summary>Default staging depth: 1M samples per channel — ten
        /// seconds at 100 kS/s, four border-rings deep. The wall must be
        /// long enough that a CLUSTER of stalls (the R251-l cap-30 arm
        /// measured one every ~1.8 s) still cannot reach its end.</summary>
        public const int DefaultStagingCapacity = 1 << 20;

        private readonly DeviceStreamSource _tap;
        private double[] _staging;   // R282g: no longer readonly — the growth law re-seats the ring
        private readonly object _gate = new object();

        private long _appended;      // samples written into staging (ring-relative; re-seated on growth)
        private long _drained;       // samples removed (Generate; ring-relative)
        private long _emitted;       // samples handed out by Generate/GenerateInto
        private long _overflowDropped;
        private long _totalAppended;   // R282g: the monotonic total (PumpedSamples) — survives growth re-seating
        private bool _accountingSaturated; // diagnostic totals are lower bounds when true
        private bool _disposed;
        private double[] _pumpSlice;   // the PUMP thread's own buffer (never the UI's)
        private string _growthNotice;   // R282ao: the growth fence's handoff — written under _gate, fired OUTSIDE it
        // R32/V2 S2-02: the growth protocol's handoff — the verdict's plan,
        // stashed under _gate by AppendCore, consumed by
        // GrowStagingAndAppend on the SAME pump thread (the only writer of
        // staging). No fence needed: single-thread by construction.
        private int _growCapPending;
        private long _growCeilingDropped;
        // R32/V2 S2-03: the stage's own honest death — set when its PumpOnce
        // threw on the pump thread; the pump disarms the stage and keeps
        // the others alive, and the tap's own overflow accounting keeps
        // counting the loss where it happens (never silently).
        private volatile bool _pumpFaulted;

        // R282ac (the segment ledger — his «چشمک» bench): the staging sits
        // BETWEEN the tap's holes and the UI, and for its whole life it
        // HID them — its counters counted samples, so a wire gap (or a tap
        // overflow under a stalled pass) landed the post-gap batch
        // contiguously behind the pre-gap tail and the rolling mirror fed
        // a SEWN stream: the trace showed a phase jump where the wire
        // honestly lost samples (his 10 kHz channel's «قطع و وصل»). The
        // ledger records, per staged batch that starts past a hole, the
        // staging-local index where the new segment begins and its TRUE
        // device index (read from the tap's own ledger at handover); the
        // segment pull stops there and EmitWireIndex carries the exact
        // wire position of the next sample the UI will get. The growth law
        // (R282g) and every existing counter are untouched.
        private readonly Queue<long> _segLocal = new Queue<long>();
        private readonly Queue<long> _segWire = new Queue<long>();
        private long _wireCursorLocal;   // the local index the wire accounting has reached
        private long _stagedWireHead;    // the device index one past the newest staged sample
        private long _emitWire;          // the device index of the sample at the read pointer
        private bool _emitWireArmed;
        private long _synchronizedSkippedSamples;

        // =================================================================
        // R756 (Round 2 of the shared-axis rewrite): THE LIVE WINDOW.
        //
        // The staging used to grow without bound "by order" (R282g: "no data
        // is ever thrown away"). That order is right about RECORDS and wrong
        // about a live view: an unbounded staging is not a policy, it is a
        // deferred crash -- the reported run reached 9,227 MB private /
        // 7,747 MB managed in 93 seconds, with a 33.5 M-sample lag.
        //
        // The streaming literature is unambiguous about the split:
        //     "the complete option space is buffer, block, or drop; an
        //      unbounded buffer is a deferred crash"
        //     "size the bound to your LATENCY BUDGET, not your memory limit:
        //      max_queue_depth = target_latency x processing_rate"
        //     "perishable samples -> drop-oldest; a late sample is worthless"
        //
        // So the bound here is expressed in SECONDS OF SIGNAL, not in samples:
        // a sample count means a different latency at every rate, and this
        // application runs 1 kS/s to 3 MS/s. One number, one meaning, at any
        // rate -- which is exactly the headroom property the user asked for.
        //
        // Recording is attached at DeviceStreamSource ingress, before either
        // bounded display ring can evict samples. This staging ring is therefore
        // display-only: its live-window evictions move the read pointer, while
        // no-sink display loss is counted and surfaced (LiveWindowDropped).
        // =================================================================

        /// <summary>Longest live window the staging will hold, in seconds of
        /// signal. Chosen from the latency budget, not from memory: a live
        /// trace 2 s behind the ADC is still readable, and the render window
        /// tops out well under it. 0 (or negative) disables the bound and
        /// restores the old grow-forever behaviour.</summary>
        private double _liveWindowSeconds = DefaultLiveWindowSeconds;
        public const double DefaultLiveWindowSeconds = 2.0;

        /// <summary>Samples evicted from the FRONT of staging because the live
        /// window filled. Zero while the consumer keeps up — which is the
        /// normal state; a non-zero value is a fact to report, not an outage
        /// to discover.</summary>
        private long _liveWindowDropped;

        /// <summary>Configure the live window. <paramref name="seconds"/> is
        /// clamped to [0, 600]; 0 disables the bound.</summary>
        public void SetLiveWindow(double seconds)
        {
            lock (_gate)
            {
                if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                    throw new ArgumentOutOfRangeException("seconds");
                _liveWindowSeconds = Math.Min(seconds, 600.0);
            }
        }

        /// <summary>How many seconds of signal the staging is holding right
        /// now (0 when the rate is unknown). This is the latency the live view
        /// is carrying — the number the bound exists to cap.</summary>
        public double StagedSeconds
        {
            get
            {
                // DEADLOCK LAW: _tap.SampleRateHz takes the TAP's own gate.
                // Calling it while holding ours is a lock-order hazard that
                // shows up only under contention. Read it FIRST, outside.
                double rate = InferredRateHz();
                if (!(rate > 0)) return 0.0;
                lock (_gate)
                {
                    return (_appended - _drained) / rate;
                }
            }
        }

        // R283: compatibility surface for the run owner. The sink is now
        // installed on DeviceStreamSource itself, before the display tap's
        // bounded ring can overflow; the pump is exclusively a display drain.
        public void SetRecordSink(Action<long, double[], int> sink)
        {
            _tap.SetRecordSink(sink);
        }

        public void SetApproximateRecordSink(Enf.OcsFFT.Core.Storage.DeepRecordStream recorder, int channel)
        {
            _tap.SetApproximateRecordSink(recorder, channel);
        }

        public long RecordOffered { get { return _tap.RecordOfferedSamples; } }
        public long RecordSinkFaults { get { return _tap.RecordSinkFaults; } }
        public long RecordUnindexedSamples { get { return _tap.RecordUnindexedSamples; } }
        public long RecordPreAttachOverflowDropped { get { return _tap.RecordPreAttachOverflowDropped; } }
        public bool RecordAccountingSaturated { get { return _tap.RecordAccountingSaturated; } }

        public long LiveWindowDropped { get { lock (_gate) { return _liveWindowDropped; } } }
        public double LiveWindowSeconds { get { lock (_gate) { return _liveWindowSeconds; } } }
        public int StagingCapacity { get { lock (_gate) { return _staging.Length; } } }

        /// <summary>The rate this staging is actually receiving, inferred from
        /// the tap's announced grid. Used ONLY to convert the live window from
        /// seconds to samples; a zero/unknown rate disables the bound rather
        /// than guessing (a wrong guess would silently shorten the window).</summary>
        private double InferredRateHz()
        {
            double rate = _tap.SampleRateHz;
            if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0) return 0.0;
            return rate;
        }

        /// <summary>Bridge the tap into a staging ring of the given
        /// capacity. The tap keeps its own accounting (gaps, duplicates,
        /// wire honesty); the staging adds only its own overflow count.</summary>
        public PumpedSampleSource(DeviceStreamSource tap, int stagingCapacity)
            : this(tap, stagingCapacity, 0.0)
        {
        }

        /// <summary>
        /// The run owner may know the acquisition grid before the first frame
        /// reaches DeviceStreamSource. Use that rate to pre-size staging at
        /// construction; the tap's announced rate is only a fallback because
        /// the pump is attached before the first sample is normally delivered.
        /// </summary>
        public PumpedSampleSource(DeviceStreamSource tap, int stagingCapacity,
            double expectedSampleRateHz)
        {
            if (tap == null) throw new ArgumentNullException("tap");
            if (stagingCapacity < 1)
            {
                throw new ArgumentOutOfRangeException("stagingCapacity",
                    "Staging capacity must be >= 1.");
            }
            _tap = tap;

            // R283: avoid resize/copy stalls on the pump thread during a
            // normal acquisition. The live window is expressed in seconds.
            int initialCapacity = stagingCapacity;
            double initialRate = expectedSampleRateHz;
            if (double.IsNaN(initialRate) || double.IsInfinity(initialRate)
                || initialRate <= 0.0)
                initialRate = tap.SampleRateHz;
            if (!double.IsNaN(initialRate) && !double.IsInfinity(initialRate)
                && initialRate > 0.0)
            {
                double required = Math.Ceiling(initialRate * DefaultLiveWindowSeconds);
                if (required > initialCapacity && required <= MaxStagingElements)
                    initialCapacity = (int)required;
            }
            _staging = new double[initialCapacity];
        }

        /// <summary>Identity of the underlying subscription owner only; this
        /// does not verify the staged samples or their acquisition epoch.</summary>
        public bool IsFromDevice(IAcquisitionDevice device)
        {
            return _tap.IsFromDevice(device);
        }

        public double SampleRateHz
        {
            get { return _tap.SampleRateHz; }
        }

        /// <summary>Rate anomalies belong to the tap; staging does not repair
        /// sample timing or turn the exposed compatibility rate into proof.</summary>
        public long InvalidRateMetadataFrames { get { return _tap.InvalidRateMetadataFrames; } }
        public long ObservedRateChanges { get { return _tap.ObservedRateChanges; } }
        /// <summary>Staging cannot repair a rejected/uncertain source index.</summary>
        public bool IndexIntegrityAnomaly { get { return _tap.IndexIntegrityAnomaly; } }

        public long SamplesEmitted
        {
            get { lock (_gate) { return _emitted; } }
        }

        /// <summary>Samples staged but not yet consumed by the UI thread
        /// (the display's debt — the census's buf watches this).</summary>
        public int BufferedCount
        {
            get { lock (_gate) { return (int)(_appended - _drained); } }
        }

        /// <summary>Samples dropped because the UI thread stayed frozen
        /// past the staging wall (the OLDEST went first, counted — never
        /// silent, never laundered).</summary>
        public long OverflowDroppedSamples
        {
            get { lock (_gate) { return _overflowDropped; } }
        }

        /// <summary>Total samples the pump moved tap->staging (the pump
        /// summary line's number. If AccountingSaturated is true, this or
        /// the overflow count is a lower bound rather than an exact total).</summary>
        public long PumpedSamples
        {
            get { lock (_gate) { return _totalAppended; } }   // R282g: the monotonic total, never re-seated
        }

        /// <summary>At least one staging diagnostic total saturated; its
        /// maximum represents a lower bound, not an exact count. Sticky
        /// across Reset, and not proof of physical loss or continuity.</summary>
        public bool AccountingSaturated
        {
            get { lock (_gate) { return _accountingSaturated; } }
        }

        /// <summary>R32/V2 S2-03: this stage's pump pass threw — the pump
        /// disarmed it (named once, logged, the StageFaulted event fired)
        /// and kept the OTHER stages alive. A faulted stage pulls nothing;
        /// its tap keeps its own overflow accounting, so the loss is
        /// counted where it happens.</summary>
        public bool PumpFaulted
        {
            get { return _pumpFaulted; }
        }

        internal void MarkPumpFaulted()
        {
            _pumpFaulted = true;
            lock (_gate) Monitor.PulseAll(_gate);
        }

        /// <summary>R32/V2 S2-03: the tap's own channel id — the honest
        /// name for the fault notices and the UI's one-line hint.</summary>
        public string ChannelId
        {
            get { return _tap.ChannelId; }
        }

        /// <summary>One pump pass (PUMP THREAD ONLY): move EVERYTHING the
        /// tap currently holds into staging, in order, in slices of
        /// StreamDrain.SlicePointsPerPull. Returns the samples moved,
        /// capped at Int32.MaxValue if an unusually long pass exceeds it. A
        /// disposed stage pulls nothing — data the pump never took stays
        /// in the tap, counted there, never lost mid-chain.</summary>
        public int PumpOnce()
        {
            return PumpOnce(int.MaxValue);
        }

        /// <summary>A bounded share for a multi-channel pump round. The
        /// remaining tap samples stay at their ORIGINAL indices for the
        /// next round; a busy first stage cannot monopolize the worker.</summary>
        public int PumpOnce(int maxSlices)
        {
            if (maxSlices <= 0) throw new ArgumentOutOfRangeException("maxSlices");
            lock (_gate)
            {
                if (_disposed) return 0;
                // Rebase before pulling upstream; no extra lock per slice.
                RebaseLocalIndicesIfNeeded(StreamDrain.SlicePointsPerPull);
            }
            if (_pumpSlice == null)
            {
                _pumpSlice = new double[StreamDrain.SlicePointsPerPull];
            }
            int moved = 0;
            int slices = 0;
            int got;
            long batchWire;
            bool growthPending;   // R32/V2 S2-02: the verdict's handoff — the growth protocol runs OUTSIDE the gate
            // R282ac: the SEGMENT pull — a batch never spans a wire hole,
            // and its own true device start rides along. Direct PumpOnce()
            // still empties the tap; the worker uses bounded, rotating
            // shares so a continuously refilling CH1 cannot starve CH2.
            while (slices < maxSlices && (got = _tap.GenerateIntoSegments(_pumpSlice,
                       _pumpSlice.Length, out batchWire)) > 0)
            {
                slices++;
                growthPending = false;
                lock (_gate)
                {
                    if (_disposed) return moved;
                    if (_appended == _drained)
                    {
                        // the staging's un-emitted span is empty: the hole (if
                        // any) fell below the read pointer — the emit base
                        // re-arms at the batch's own truth
                        _emitWireArmed = true;
                        _emitWire = batchWire;
                        _wireCursorLocal = _drained;
                    }
                    else if (batchWire != _stagedWireHead)
                    {
                        // a hole crossed under the pump: the boundary between
                        // the staged pre-gap tail and this batch
                        _segLocal.Enqueue(_appended);
                        _segWire.Enqueue(batchWire);
                    }
                    _stagedWireHead = batchWire + got;
                    growthPending = !AppendCore(_pumpSlice, got);
                    if (!growthPending) RebaseLocalIndicesIfNeeded(_pumpSlice.Length);
                }
                if (growthPending)
                {
                    // R32/V2 S2-02: the growth's expensive half runs with the
                    // gate OPEN — the allocation and the copy of the live
                    // contents may never hold the UI's reads hostage at the
                    // deep rungs (the old shape held _gate across
                    // new double[newCap] + the copy: growth only ever fired
                    // while the UI was ALREADY behind, and the growth itself
                    // pushed it further behind — the audit's reinforcing
                    // loop).
                    GrowStagingAndAppend(_pumpSlice, got);
                    lock (_gate)
                    {
                        if (_disposed) return moved;
                        RebaseLocalIndicesIfNeeded(_pumpSlice.Length);
                    }
                }
                // R282ao: the growth notice fires OUTSIDE the gate — the
                // logger can never stall the ring, and the re-seat it reports
                // already happened atomically under the gate. Pump-thread-only
                // state: written under _gate above, consumed here.
                if (_growthNotice != null)
                {
                    string notice = _growthNotice;
                    _growthNotice = null;
                    Log.Info(notice);   // R282ao: the growth fence — fired outside the gate
                }
                moved = moved > int.MaxValue - got ? int.MaxValue : moved + got;
            }
            return moved;
        }

        // Subtract whole rotations without changing physical ring slots,
        // pending wire boundaries, absolute wire positions or sample order.
        // Caller holds _gate, before the upstream tap is consumed.
        private void RebaseLocalIndicesIfNeeded(int incoming)
        {
            if (_appended <= long.MaxValue - incoming) return;
            long shift = (_drained / _staging.Length) * (long)_staging.Length;
            if (shift <= 0) throw new InvalidOperationException("Invalid staging ring coordinates cannot be rebased.");
            _appended -= shift;
            _drained -= shift;
            if (_emitWireArmed) _wireCursorLocal -= shift;
            else _wireCursorLocal = 0;
            int boundaries = _segLocal.Count;
            for (int i = 0; i < boundaries; i++)
                _segLocal.Enqueue(_segLocal.Dequeue() - shift);
        }

        private void AddAccounting(ref long total, long amount)
        {
            if (total > long.MaxValue - amount)
            {
                total = long.MaxValue;
                _accountingSaturated = true;
            }
            else total += amount;
        }

        /// <summary>The staging append (caller holds _gate). R282g: the
        /// staging GROWS — an over-long pass or a full ring never drops on
        /// a wall (his data-integrity law); only the absolute array
        /// ceiling keeps the newest, counted.</summary>
        // R282at-B21 (the outside audit's CM-1, with the arithmetic it
        // proved): THE BYTE-CEILING LAW. A double[268,435,456] is
        // 2,147,483,648 bytes — 57 bytes past the .NET Framework
        // single-array ceiling — so the rung AFTER 1<<27 was an
        // OutOfMemoryException ("Array dimensions exceeded supported
        // range") on a thread that had no catch: his 13:32:49 death, 0.7 s
        // after buf= crossed 133.55 M. 1<<27 (1 GiB) is the LAST
        // power-of-two rung that allocates.
        private const int MaxStagingElements = 1 << 27;

        /// <summary>Drop-oldest down to the live window. Returns how many
        /// samples left the front. Must be called with _gate held by the
        /// caller's append path.
        ///
        /// The window is expressed in SECONDS, so its sample count follows
        /// the acquisition rate exactly: at 1 kS/s a 2 s window holds 2,000
        /// samples, at 3 MS/s it holds 6,000,000. That is the property a
        /// sample-count bound cannot have, and the reason the reported run's
        /// staging could reach 33.5 M while "1 M per channel" was assumed.
        ///
        /// A zero/unknown rate disables the bound (returning 0): guessing a
        /// rate here would silently shorten the window, and a silent bound is
        /// worse than an honest unbounded one.</summary>
        private int EvictBeyondLiveWindowLocked()
        {
            // TWO GATES, DELIBERATELY, IN A FIXED ORDER:
            //   the TAP's rate first (outside our gate -- InferredRateHz --
            //   because _tap.SampleRateHz takes the tap's own lock), THEN our
            //   gate for the eviction.
            //
            // Taking our gate around the tap read would be a lock-order
            // hazard that only fires under contention; taking _drained without
            // our gate would break the one-owner law the growth protocol
            // states ("the gate's other users only ever advance _drained").
            double rate = InferredRateHz();
            if (!(rate > 0)) return 0;
            double seconds;
            lock (_gate)
            {
                seconds = _liveWindowSeconds;
            }
            if (!(seconds > 0)) return 0;
            double maxSamples = seconds * rate;
            if (maxSamples < 1 || double.IsInfinity(maxSamples)) return 0;
            long cap = (long)maxSamples;
            lock (_gate)
            {
                long buffered = _appended - _drained;
                if (buffered <= cap) return 0;
                long drop = buffered - cap;
                if (drop <= 0) return 0;
                // R756b: NO COPY IS TAKEN HERE, and that is the point.
                //
                // The record sink is fed at DeviceStreamSource ingress BEFORE the tap ring can overflow,
                // so by the time a sample is evicted the record already
                // holds it. Copying the doomed span "just in case" would
                // allocate and memcpy data nobody reads on the one thread
                // that must never be slowed down -- the acquisition pump.
                // The eviction only has to move the READ POINTER.
                _drained += drop;
                _liveWindowDropped += drop;
                // The oldest left, so the wire ledger must cross with it --
                // the same law the ceiling branch already applies.
                AdvanceWire(_drained);
                // The count is reported for the log/census; nothing consumes
                // the return today, and the method is called for its effect.
                return 1;
            }
        }

        private bool AppendCore(double[] values, int count)
        {
            // R282g (his data-integrity law — «هیچ دیتایی رو نریزی دور ...
            // ممکنه تاخیر نمایش داشته باشیم ولی دیتایی نباید از دست بره»):
            // the staging GROWS instead of dropping. The old law dropped the
            // OLDEST when the UI stalled past the wall (his 1 MS/s run
            // reported 134,598 overflow-dropped) — display lag is
            // acceptable, lost samples are not. The ring doubles
            // (geometric growth, amortized O(1) append); the overflow
            // counter stays for the conservation account and now reads 0
            // forever. Growth is unbounded BY HIS ORDER («ما توی سیستم که
            // مدیریت حافظه نداریم») — the census's buf= watches the debt.
            int n = count;
            // R756: enforce the LIVE WINDOW before deciding whether to grow.
            // This runs BEFORE the growth ladder, so the ladder is reached
            // only by a consumer that is genuinely behind by more than the
            // window -- which is what the ladder's "no data is thrown away"
            // law was always meant to cover, not an unbounded backlog.
            // The ingress RECORD sink already holds these samples before the
            // tap ring and pump; staging eviction is only a read-pointer move:
            // no copy, no allocation, nothing for the pump to do afterwards.
            // Display-window eviction is not a recording loss when the ingress sink is attached.
            EvictBeyondLiveWindowLocked();
            long buffered = _appended - _drained;
            if (buffered + n > _staging.Length)
            {
                int oldCap = _staging.Length;   // R282ao: the fence names the rung being left
                int newCap = oldCap;
                long ceilingDropped = 0;   // R282ao: this growth's tail-loss (0 until the absolute ceiling)
                // R282at-B21: the ladder stops at the BYTE ceiling (the last
                // allocatable rung), not int.MaxValue-1 ELEMENTS — a 16 EiB
                // fantasy the 2 GiB allocation death reached first. His
                // no-drop law holds through the honest 1 GiB depth (a
                // staging that deep is a dead UI, not a stall); past it the
                // ceiling branch below — keep the NEWEST, counted, never
                // silent — finally engages. The death alternative loses
                // EVERYTHING: the anti-law.
                while (buffered + n > newCap && newCap < MaxStagingElements)
                {
                    int doubled = newCap * 2;
                    newCap = doubled < 0 || doubled > MaxStagingElements
                        ? MaxStagingElements : doubled;
                }
                if (buffered + n > newCap)
                {
                    // The absolute ceiling of a single array: keep the
                    // NEWEST (the tail) — the last resort, counted, never
                    // silent (a 1 GiB staging depth is a dead UI, not a
                    // stall).
                    long drop = buffered + n - newCap;
                    _drained += drop;
                    AddAccounting(ref _overflowDropped, drop);
                    ceilingDropped = drop;   // R282ao: the fence reports it with the rung
                    AdvanceWire(_drained);   // R282ac: the oldest left — the ledger crosses with it
                    buffered = _appended - _drained;
                }
                // R32/V2 S2-02: THE VERDICT. The ladder and the ceiling
                // accounting (pure bookkeeping) stay under the gate; the
                // EXPENSIVE half — the allocation and the copy of the live
                // contents — no longer runs here. The old shape held _gate
                // across `new double[newCap]` + the copy (hundreds of ms at
                // the deep rungs) while GenerateInto/BufferedCount on the
                // UI thread queued behind it: growth only ever fired while
                // the UI was ALREADY behind, and the growth itself pushed it
                // further behind — the audit's reinforcing loop. The plan
                // hands to the pump thread (the staging's only writer);
                // PumpOnce runs GrowStagingAndAppend with the gate OPEN.
                _growCapPending = newCap;
                _growCeilingDropped = ceilingDropped;
                return false;
            }
            AppendPlainLocked(values, n);
            return true;
        }

        /// <summary>The plain in-gate append — the old AppendCore tail,
        /// the fast path every batch takes when the ring has room.</summary>
        private void AppendPlainLocked(double[] values, int n)
        {
            int capacity = _staging.Length;
            int write = (int)(_appended % capacity);
            int first2 = Math.Min(n, capacity - write);
            Array.Copy(values, 0, _staging, write, first2);
            if (first2 < n) Array.Copy(values, first2, _staging, 0, n - first2);
            _appended += n;
            AddAccounting(ref _totalAppended, n);
            Monitor.PulseAll(_gate); // wake triggered post/round waiters
        }

        /// <summary>R32/V2 S2-02: the R282ao fence's ONE composer — the
        /// fast path and the in-gate fallback both name the rung through
        /// it, so the notice composes exactly once in the source (the B21
        /// OOM fallback keeps its own FAILED notice, its own law).</summary>
        private void ComposeGrowthNoticeLocked(int oldCap, int newCap,
            long buffered, long ceilingDropped)
        {
            _growthNotice = "Stream pump — staging grew: "
                + oldCap.ToString("#,0", CultureInfo.InvariantCulture)
                + " -> " + newCap.ToString("#,0", CultureInfo.InvariantCulture)
                + " samples/ch (undrained "
                + buffered.ToString("#,0", CultureInfo.InvariantCulture)
                + "; ceiling-dropped "
                + ceilingDropped.ToString("#,0", CultureInfo.InvariantCulture)
                + "; R282g).";
        }

        /// <summary>R32/V2 S2-02: the growth protocol — the expensive half
        /// of the staging growth, run on the pump thread with the gate
        /// OPEN. THE SAFETY (the single-writer law): only this thread
        /// appends (_appended is ours alone — PumpOnce is the only caller),
        /// and the gate's other users only ever advance _drained (readers
        /// consuming from the front). So while the gate is open: no append
        /// can land (the appender is parked right here), the old ring's
        /// live contents are FROZEN for us, and a reader may only SHRINK
        /// what must be carried, never move it. The commit re-verifies the
        /// world and either swaps the pre-built ring in (the common case:
        /// no big copy under the gate at all) or falls back to the old
        /// in-gate growth when a drain slipped through the window (rare,
        /// bounded — and a drain that beats us there is exactly why the UI
        /// was behind in the first place).</summary>
        private void GrowStagingAndAppend(double[] values, int n)
        {
            // Phase 1 — the snapshot (one cheap gate pass): the world the
            // copy will be based on
            double[] oldRing;
            int oldCap;
            long read0;
            long buffered0;
            int newCap;
            lock (_gate)
            {
                oldRing = _staging;
                oldCap = oldRing.Length;
                read0 = _drained;
                buffered0 = _appended - read0;
                newCap = _growCapPending;
            }

            // Phase 2 — the expensive half, gate OPEN. The relief check
            // first: a drain that slipped in since the verdict may have
            // made the whole growth unnecessary (the commit re-verifies —
            // this is only the allocation guard).
            double[] grown = null;
            if (buffered0 + n > oldCap)
            {
                try
                {
                    grown = new double[newCap];
                }
                catch (OutOfMemoryException)
                {
                    // the commit's fallback re-runs the old law under the
                    // gate, its own B21 net included
                    grown = null;
                }
                if (grown != null)
                {
                    // the copy, OUTSIDE the gate: [read0.._appended) of the
                    // old ring -> [0..buffered0) of the new one — exactly
                    // the old law's copy, one gate-window early
                    int read = (int)(read0 % oldCap);
                    int first = Math.Min((int)buffered0, oldCap - read);
                    Array.Copy(oldRing, read, grown, 0, first);
                    if (first < (int)buffered0)
                    {
                        Array.Copy(oldRing, 0, grown, first, (int)buffered0 - first);
                    }
                }
            }

            // Phase 3 — the commit (gate held): re-verify, swap, or fall back
            lock (_gate)
            {
                if (_disposed) return;   // the teardown owns the world now
                long bufferedNow = _appended - _drained;
                if (bufferedNow + n <= _staging.Length)
                {
                    // the drain relieved the wall while we worked — no
                    // growth after all (the honest cheap exit)
                    AppendPlainLocked(values, n);
                    return;
                }
                if (grown != null && _drained == read0
                    && ReferenceEquals(_staging, oldRing))
                {
                    // THE FAST PATH: the world is exactly the one we copied
                    // — swap the pre-built ring in, rebase, append. No big
                    // copy under the gate: the UI's reads waited only for
                    // this swap (microseconds), never for the allocation or
                    // the copy that built it.
                    long reseatShift = read0;
                    if (reseatShift != 0 && _segLocal.Count > 0)
                    {
                        long[] locals = _segLocal.ToArray();
                        _segLocal.Clear();
                        for (int i = 0; i < locals.Length; i++)
                        {
                            _segLocal.Enqueue(locals[i] - reseatShift);
                        }
                    }
                    if (reseatShift != 0) _wireCursorLocal -= reseatShift;
                    _staging = grown;
                    _drained = 0;              // re-seat: the ring's origin moves
                    _appended = bufferedNow;
                    ComposeGrowthNoticeLocked(oldCap, newCap, bufferedNow,
                        _growCeilingDropped);
                    if (ScopeDiag.Enabled) ScopeDiag.Mark(
                        ScopeDiag.SiteStagingGrow, oldCap, newCap, bufferedNow);   // R282at-B22: the array-growth king, watched
                    AppendPlainLocked(values, n);
                    return;
                }
                // THE FALLBACK: a drain slipped through the window (or the
                // outside allocation failed) — the old law, whole, under
                // the gate, with the pre-built ring reused when it is
                // exactly the rung the ladder names
                GrowInGateLocked(values, n, grown);
            }
        }

        /// <summary>R32/V2 S2-02: the fallback — the old growth law,
        /// whole, under the gate (a drain slipped through the growth
        /// window, or the outside allocation failed). The pre-built ring is
        /// reused when it is exactly the rung the ladder names; a fresh
        /// in-gate allocation stays the rare arm's rare arm, and the B21
        /// OOM net is verbatim.</summary>
        private void GrowInGateLocked(double[] values, int n, double[] prebuilt)
        {
            int oldCap = _staging.Length;   // R282ao: the fence names the rung being left
            int newCap = oldCap;
            long ceilingDropped = 0;   // R282ao: this growth's tail-loss (0 until the absolute ceiling)
            long buffered = _appended - _drained;
            while (buffered + n > newCap && newCap < MaxStagingElements)
            {
                int doubled = newCap * 2;
                newCap = doubled < 0 || doubled > MaxStagingElements
                    ? MaxStagingElements : doubled;
            }
            if (buffered + n > newCap)
            {
                // The absolute ceiling of a single array: keep the
                // NEWEST (the tail) — the last resort, counted, never
                // silent (a 1 GiB staging depth is a dead UI, not a
                // stall).
                long drop = buffered + n - newCap;
                _drained += drop;
                AddAccounting(ref _overflowDropped, drop);
                ceilingDropped = drop;   // R282ao: the fence reports it with the rung
                AdvanceWire(_drained);   // R282ac: the oldest left — the ledger crosses with it
                buffered = _appended - _drained;
            }
            double[] grown = prebuilt != null && prebuilt.Length == newCap
                ? prebuilt : null;   // R32/V2 S2-02: reuse the gate-open allocation when the rung matches
            if (grown == null)
            {
                try
                {
                    grown = new double[newCap];
                }
                catch (OutOfMemoryException)
                {
                    // R282at-B21: even a LEGAL rung can fail (a fragmented
                    // LOH, system pressure). Keep the CURRENT ring and
                    // ceiling-drop to fit it — counted, named outside the
                    // gate; the pump thread must never die. The copy below
                    // writes into the OLD ring, which now has room.
                    long drop = buffered + n - oldCap;
                    if (drop > 0)
                    {
                        _drained += drop;
                        AddAccounting(ref _overflowDropped, drop);
                        AdvanceWire(_drained);   // R282ac: the oldest left — the ledger crosses with it
                    }
                    _growthNotice = "Stream pump — staging growth FAILED (OutOfMemory at "
                        + newCap.ToString("#,0", CultureInfo.InvariantCulture)
                        + " samples/ch); holding the "
                        + oldCap.ToString("#,0", CultureInfo.InvariantCulture)
                        + " ring, ceiling-dropped "
                        + Math.Max(0, drop).ToString("#,0", CultureInfo.InvariantCulture)
                        + " oldest (R282at-B21).";
                    if (ScopeDiag.Enabled) ScopeDiag.Mark(
                        ScopeDiag.SiteStagingFallback, newCap, oldCap, Math.Max(0, drop));   // R282at-B22: the fallback, watched
                    int cap2 = _staging.Length;
                    int write2 = (int)(_appended % cap2);
                    int first3 = Math.Min(n, cap2 - write2);
                    Array.Copy(values, 0, _staging, write2, first3);
                    if (first3 < n) Array.Copy(values, first3, _staging, 0, n - first3);
                    _appended += n;
                    AddAccounting(ref _totalAppended, n);
                    return;
                }
            }
            int read = (int)(_drained % _staging.Length);
            int first = Math.Min((int)buffered, _staging.Length - read);
            Array.Copy(_staging, read, grown, 0, first);
            if (first < (int)buffered)
            {
                Array.Copy(_staging, 0, grown, first, (int)buffered - first);
            }
            _staging = grown;
            // R282ac: the ledger rides the re-seat — every queued boundary
            // and the accounting cursor shift by the same origin (the
            // CONTENT and its holes are unchanged; only the indices move)
            long reseatShift = _drained;
            if (reseatShift != 0 && _segLocal.Count > 0)
            {
                long[] locals = _segLocal.ToArray();
                _segLocal.Clear();
                for (int i = 0; i < locals.Length; i++)
                {
                    _segLocal.Enqueue(locals[i] - reseatShift);
                }
            }
            if (reseatShift != 0) _wireCursorLocal -= reseatShift;
            _drained = 0;              // re-seat: the ring's origin moves
            _appended = buffered;
            ComposeGrowthNoticeLocked(oldCap, newCap, buffered, ceilingDropped);
            if (ScopeDiag.Enabled) ScopeDiag.Mark(
                ScopeDiag.SiteStagingGrow, oldCap, newCap, buffered);   // R282at-B22: the array-growth king, watched
            AppendPlainLocked(values, n);
        }

        /// <summary>The pump can be dry between passes even though the
        /// underlying device is still streaming. Wait on staging's own
        /// gate, not on the tap (the pump may already have drained it).</summary>
        public bool WaitForData(int timeoutMs)
        {
            if (timeoutMs < 0) timeoutMs = 0;
            lock (_gate)
            {
                if (_disposed || _pumpFaulted) return false;
                if (_appended > _drained) return true;
                Monitor.Wait(_gate, timeoutMs);
                return !_disposed && !_pumpFaulted && _appended > _drained;
            }
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)count, buffered);
                if (n <= 0) return new double[0];
                EnsureEmissionFits(n);
                double[] result = new double[n];
                int capacity = _staging.Length;
                int read = (int)(_drained % capacity);
                int first = Math.Min(n, capacity - read);
                Array.Copy(_staging, read, result, 0, first);
                if (first < n) Array.Copy(_staging, 0, result, first, n - first);
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);   // R282ac: the sewn path keeps the ledger exact
                return result;
            }
        }

        /// <summary>The zero-alloc slice path (R251c law) — same contract
        /// as the border ring's GenerateInto, same accounting.</summary>
        public int GenerateInto(double[] buffer, int maxCount)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxCount < 0) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCount > buffer.Length)
            {
                throw new ArgumentException(
                    "maxCount exceeds the buffer length.", "maxCount");
            }
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)maxCount, buffered);
                if (n <= 0) return 0;
                EnsureEmissionFits(n);
                int capacity = _staging.Length;
                int read = (int)(_drained % capacity);
                int first = Math.Min(n, capacity - read);
                Array.Copy(_staging, read, buffer, 0, first);
                if (first < n) Array.Copy(_staging, 0, buffer, first, n - first);
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);   // R282ac: same law as Generate
                return n;
            }
        }

        /// <summary>R282ac (the segment ledger): the TRUE device index of the
        /// next sample the UI's drain will pull — holes included. The
        /// rolling mirror feed reads it after each chunk and lands the chunk
        /// at its own true x; the old received-count sum (emitted +
        /// overflowed) was the SEWN grid — every wire gap below the staging
        /// moved the whole post-gap grid back by the gap and the mirror
        /// never knew.
        ///
        /// R753 (the frozen readout this property was): it used to answer 0
        /// while UNARMED, and the arm condition is "the staging's un-emitted
        /// span is empty" (see PumpOnce) — i.e. the staging was CAUGHT UP.
        /// On a saturated run it is never caught up, so this answered 0 for
        /// the whole run. Every consumer of the ledger then read a zero:
        /// LockstepWireIndex returned 0 on every channel, LockstepMinWireIndex
        /// returned 0, the skew the lockstep gate computes was 0-0, and the
        /// gate that exists to stop the channels walking apart could never
        /// fire. The census printed lock=0 and the bench read that as "the
        /// channels agree" when it meant "the question was never asked".
        ///
        /// The honest answer while unarmed is the HEAD OF THE SYNCED
        /// STAGING: the oldest sample still held, which is exactly the next
        /// sample the drain will pull. `_drained` is the read pointer, so
        /// the wire index of the next pull is derivable from the same
        /// arithmetic AdvanceWire uses for the pre-boundary span. Before a
        /// single batch has ever been staged, the answer is honestly 0 —
        /// nothing exists to name.</summary>
        /// <summary>Total samples discarded via M3 channel-aligned skip
        /// (distinct from asymmetric single-channel overflow drops).</summary>
        public long SynchronizedSkippedSamples
        {
            get { lock (_gate) { return _synchronizedSkippedSamples; } }
        }

        /// <summary>Advance this staging ring's read pointer to the first
        /// staged sample at or after <paramref name="targetWireIndex"/> so
        /// lockstep channels jump synchronously rather than overflowing
        /// independently. Returns the number of staged samples skipped.</summary>
        public long SkipBeforeWireIndex(long targetWireIndex)
        {
            if (targetWireIndex < 0) return 0;
            lock (_gate)
            {
                if (_disposed || !_emitWireArmed) return 0;
                long buffered = _appended - _drained;
                if (buffered <= 0 || _emitWire >= targetWireIndex) return 0;
                long curLocal = _drained;
                long curWire = _emitWire;
                long stopLocal = curLocal;
                bool found = false;
                if (_segLocal.Count > 0)
                {
                    var el = _segLocal.GetEnumerator();
                    var ew = _segWire.GetEnumerator();
                    while (el.MoveNext() && ew.MoveNext())
                    {
                        long bLocal = el.Current;
                        long bWire = ew.Current;
                        if (bLocal > _appended) break;
                        if (bLocal > curLocal)
                        {
                            long span = bLocal - curLocal;
                            if (targetWireIndex - curWire <= span)
                            {
                                stopLocal = curLocal + Math.Max(0L, targetWireIndex - curWire);
                                found = true;
                                break;
                            }
                            curLocal = bLocal;
                            curWire = bWire;
                        }
                        else if (bWire > curWire)
                        {
                            curWire = bWire;
                        }
                        if (curWire >= targetWireIndex)
                        {
                            stopLocal = curLocal;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found && curLocal < _appended)
                {
                    long rem = _appended - curLocal;
                    long take = Math.Min(rem, Math.Max(0L, targetWireIndex - curWire));
                    stopLocal = curLocal + take;
                }
                long skip = stopLocal - _drained;
                if (skip <= 0) return 0;
                _drained = stopLocal;
                _synchronizedSkippedSamples += skip;
                AdvanceWire(_drained);
                return skip;
            }
        }

        public long EmitWireIndex
        {
            get
            {
                lock (_gate)
                {
                    if (_emitWireArmed) return _emitWire;
                    // Unarmed: the staged span runs from the next pull to
                    // _stagedWireHead, and its length is the pending count.
                    // Walk BACK from the head — the sampling is uniform, so
                    // the arithmetic is exact. `_stagedWireHead` is "one past
                    // the newest staged sample" (see PumpOnce), never an index
                    // of a sample: subtracting the pending count lands on the
                    // first sample the drain has not yet taken.
                    long pending = _appended - _drained;
                    if (pending <= 0) return 0;
                    long next = _stagedWireHead - pending;
                    return next < 0 ? 0 : next;
                }
            }
        }

        /// <summary>R282ac: drain up to maxCount samples WITHOUT ever
        /// crossing a staged hole — one contiguous WIRE segment per call,
        /// with its first sample's true device index as the out. A short
        /// return with data still buffered means the segment ended at a
        /// hole (the next call starts the post-hole segment at its own
        /// truth); with nothing buffered it is the momentary-dry, exactly
        /// like GenerateInto. The stream of samples is IDENTICAL to
        /// GenerateInto's — only the chunk boundaries now tell the truth,
        /// so the drain can hand the mirror hole-free chunks.</summary>
        public int GenerateIntoSegments(double[] buffer, int maxCount,
            out long wireStartIndex)
        {
            wireStartIndex = 0;
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxCount < 0) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCount > buffer.Length)
            {
                throw new ArgumentException(
                    "maxCount exceeds the buffer length.", "maxCount");
            }
            lock (_gate)
            {
                long buffered = _appended - _drained;
                if (buffered <= 0 || !_emitWireArmed) return 0;
                long cap = buffered;
                if (_segLocal.Count > 0)
                {
                    long b = _segLocal.Peek();
                    if (b > _drained && b - _drained < cap) cap = b - _drained;
                }
                int n = (int)Math.Min((long)maxCount, cap);
                if (n <= 0) return 0;
                EnsureEmissionFits(n);
                wireStartIndex = _emitWire;
                int capacity = _staging.Length;
                int read = (int)(_drained % capacity);
                int first = Math.Min(n, capacity - read);
                Array.Copy(_staging, read, buffer, 0, first);
                if (first < n) Array.Copy(_staging, 0, buffer, first, n - first);
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);
                return n;
            }
        }

        public object WireClockIdentity { get { return _tap.WireClockIdentity; } }
        public long WireEpoch { get { return _tap.WireEpoch; } }
        public long NextWireIndex { get { return EmitWireIndex; } }
        public bool WireIndexVerified
        {
            get { lock (_gate) { return !_disposed && !_pumpFaulted && _tap.WireIndexVerified; } }
        }

        /// <summary>Approximate verified: same as tap's approximate, but never across a pump fault.</summary>
        public bool WireIndexApproximatelyVerified
        {
            get
            {
                lock (_gate)
                {
                    if (WireIndexVerified) return true;
                    if (_disposed || _pumpFaulted) return false;
                    // Delegate to tap's approximate view — it already distinguishes estimated-only.
                    return _tap.WireIndexApproximatelyVerified;
                }
            }
        }

        public double[] GenerateWireSegment(int count, out long wireStartIndex)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            wireStartIndex = 0;
            if (count == 0) return new double[0];
            var buffer = new double[count];
            int got = GenerateIntoSegments(buffer, count, out wireStartIndex);
            if (got == 0) return new double[0];
            if (got != count) Array.Resize(ref buffer, got);
            return buffer;
        }

        // Caller holds _gate. Refuse before copying or moving the read
        // pointer, so an unrepresentable emitted count cannot wrap or
        // silently consume the still-buffered samples.
        private void EnsureEmissionFits(int count)
        {
            if (_emitted > long.MaxValue - count)
                throw new InvalidOperationException("Stream emission counter exhausted; buffered samples remain undrained.");
        }

        /// <summary>R282ac: advance the wire accounting to a local index —
        /// every path that moves the read pointer calls it (emits, the
        /// ceiling drop, Reset). Boundaries at or below the target pop and
        /// JUMP the wire index across their hole. Caller holds _gate.</summary>
        private void AdvanceWire(long toLocal)
        {
            if (!_emitWireArmed) return;
            while (_segLocal.Count > 0 && _segLocal.Peek() <= toLocal)
            {
                long bLocal = _segLocal.Dequeue();
                long bWire = _segWire.Dequeue();
                _emitWire += bLocal - _wireCursorLocal;   // the pre-boundary span
                _emitWire = bWire;                        // the hole jumps here
                _wireCursorLocal = bLocal;
            }
            _emitWire += toLocal - _wireCursorLocal;
            _wireCursorLocal = toLocal;
        }

        /// <summary>Documented stream semantics (mirrors the tap): the tap
        /// resets first, then the staging discards its pending and zeroes
        /// the emission counter. A pump pass racing the two resets can only
        /// rescue data that arrived after the reset began. The honesty
        /// counters (overflow drops) are KEPT — a reset must never launder
        /// losses.</summary>
        public void Reset()
        {
            _tap.Reset();
            lock (_gate)
            {
                _drained = _appended;
                _emitted = 0;
                // R282ac: the pending ledger dies with the pending data (the
                // overflow counters above still stand — a reset never
                // launders losses); the next pumped batch re-arms the base.
                _segLocal.Clear();
                _segWire.Clear();
                _emitWireArmed = false;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>The pump thread: one dedicated thread draining every stage
    /// of a run. Never renders, never layouts, never allocates per pass
    /// (one slice buffer per stage) — a thread the graphics stack has no
    /// reason to freeze. AboveNormal per the worker law; background so a
    /// lost Join can never keep the process alive.</summary>
    // R-8G-5: legacy pump — replaced by PlanarLiveSession ingest (report #1).
    public sealed class StreamPump : IDisposable
    {
        private readonly object _gate = new object();
        private readonly List<PumpedSampleSource> _stages =
            new List<PumpedSampleSource>();
        private readonly string _threadName;
        private Thread _thread;
        // Retain the actual Thread even through Run's finally, until a later
        // Start replaces an already-dead worker. Join can then prove real exit
        // instead of treating the cleared registration as a completed thread.
        private Thread _worker;
        private volatile bool _stop;

        /// <param name="threadName">The pump thread's name (visible in
        /// thread dumps — a named thread is a debuggable thread).</param>
        public StreamPump(string threadName)
        {
            _threadName = string.IsNullOrEmpty(threadName)
                ? "ENF stream pump"
                : threadName;
        }

        /// <summary>True while the pump thread is on the air.</summary>
        public bool IsRunning
        {
            get { lock (_gate) { return _worker != null && _worker.IsAlive; } }
        }

        /// <summary>Add a stage to the pump. Stages are fixed at Start —
        /// the thread then reads the list lock-free (it is never mutated
        /// again; Thread.Start is the publication barrier).</summary>
        public void Add(PumpedSampleSource stage)
        {
            if (stage == null) throw new ArgumentNullException("stage");
            lock (_gate)
            {
                if (_worker != null && _worker.IsAlive)
                {
                    throw new InvalidOperationException(
                        "Stages are added before Start.");
                }
                _stages.Add(stage);
            }
        }

        /// <summary>R32/V2 S2-03: one stage's pump pass threw — the pump
        /// disarmed that stage and kept the others alive. Raised on the
        /// pump thread; a throwing consumer is named and swallowed (the
        /// pump thread never dies for a listener's sake).</summary>
        public event Action<PumpedSampleSource, Exception> StageFaulted;

        /// <summary>Start the pump thread. Refuses a second Start (one
        /// thread per pump — the ownership is the whole design).</summary>
        public void Start()
        {
            Thread thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = _threadName;
            thread.Priority = ThreadPriority.AboveNormal;
            lock (_gate)
            {
                if (_worker != null && _worker.IsAlive)
                {
                    throw new InvalidOperationException(
                        "The pump is already running or still stopping.");
                }
                _stop = false;
                _thread = thread;
                _worker = thread;
                // Publish only a started worker. StopAndWait must never see an
                // unstarted Thread and mistake a Join exception for exit.
                try { thread.Start(); }
                catch
                {
                    _thread = null;
                    _worker = null;
                    _stop = true;
                    throw;
                }
            }
        }

        /// <summary>The pump loop: drain every stage each pass, then sleep
        /// 1 ms — a fixed cadence whether or not work was found (a
        /// work-dependent sleep would busy-spin at full load), ~0.1% of one
        /// core, immune to every stall the UI thread can suffer.</summary>
        private void Run()
        {
            // R32/V2 S2-03: the stages still on the rotation — a faulted
            // stage is disarmed for the pump's life (a code fault throws
            // every pass; retrying it would only spin the log), and when
            // the LAST one dies the loop below ends: a pump with no live
            // work exits honestly instead of spinning dead.
            int live = 0;
            for (int i = 0; i < _stages.Count; i++)
            {
                PumpedSampleSource first = _stages[i];
                if (first != null && !first.PumpFaulted) live++;
            }
            // Each channel gets at most 16 x 4096 samples per round.
            // Rotate the starting channel as well as the share: a busy CH1
            // cannot defer CH2 until its own tap becomes empty, nor always
            // take the first slice when the CPU is oversubscribed.
            const int stageSlicesPerRound = 16;
            int head = 0;
            try
            {
                while (!_stop && live > 0)
                {
                    for (int i = 0; i < _stages.Count; i++)
                    {
                        PumpedSampleSource stage = _stages[(head + i) % _stages.Count];
                        if (stage == null || stage.PumpFaulted) continue;
                        try
                        {
                            stage.PumpOnce(stageSlicesPerRound);
                        }
                        catch (Exception stageEx)
                        {
                            // R32/V2 S2-03: THE ISOLATION LAW. The old shape
                            // wrapped the WHOLE loop in one try: the first
                            // stage to throw killed the pump for EVERY
                            // channel (one channel's fault froze all the
                            // displays, silently, while their taps kept
                            // counting overflows) — and the thread died with
                            // _thread still set, so IsRunning lied forever.
                            // Now: the faulted stage is disarmed (named
                            // once; its tap's own overflow accounting keeps
                            // counting the loss where it happens), the other
                            // stages keep pumping, and the UI hears it.
                            stage.MarkPumpFaulted();
                            live--;
                            string faultName = stage.ChannelId != null
                                ? stage.ChannelId : "?";
                            ScopeDiag.FaultDump("stream pump stage fault — "
                                + faultName + ": " + stageEx.GetType().Name);   // R282at-B22: the ring's tail rides the fault
                            Log.Error("Stream pump — stage fault on "
                                + faultName + " (stage disarmed, the pump lives)", stageEx);
                            Action<PumpedSampleSource, Exception> faulted = StageFaulted;
                            if (faulted != null)
                            {
                                try { faulted(stage, stageEx); }
                                catch (Exception evEx)
                                {
                                    Log.Error("Stream pump — a StageFaulted consumer failed", evEx);
                                }
                            }
                        }
                    }
                    head = (head + 1) % _stages.Count;
                    if (live > 0) Thread.Sleep(1);
                }
            }
            catch (Exception pumpEx)
            {
                // R282at-B21 (the outside audit's F-07): this thread had NO
                // catch — any fault (the 2 GiB growth OOM among them) was an
                // unhandled thread exception: a silent process death. It
                // names itself and disarms; the app lives. (R32: now the
                // LAST RESORT — the per-stage net above keeps one channel's
                // fault from ever reaching it.)
                ScopeDiag.FaultDump("stream pump thread fault — " + pumpEx.GetType().Name);   // R282at-B22: the ring's tail rides the fault
                Log.Error("Stream pump — thread fault (pump disarmed)", pumpEx);
            }
            finally
            {
                // R32/V2 S2-03: the honest exit — a dead thread clears its
                // own registration (the E-1 ReferenceEquals ownership law: a
                // restarted pump's fresh thread can never be clobbered by
                // the old thread's dying breath). The separate _worker reference
                // remains joinable until that thread has actually exited.
                lock (_gate)
                {
                    if (ReferenceEquals(_thread, Thread.CurrentThread)) _thread = null;
                }
            }
        }

        /// <summary>Request a stop and wait for the captured worker's real
        /// exit. Returns false on timeout, interrupted join, or a call from
        /// that worker itself; those cases do not make its resources free.
        /// A timeout retains ownership through Run's finally and real exit.
        /// The caller must serialize lifecycle changes if it intends to reuse the
        /// pump; this does not stop the board or drain a physical ADC tail.</summary>
        public bool StopAndWait(int millisecondsTimeout)
        {
            if (millisecondsTimeout < Timeout.Infinite)
                throw new ArgumentOutOfRangeException("millisecondsTimeout");
            Thread thread;
            lock (_gate)
            {
                thread = _worker;
                if (thread == null) return true;
                _stop = true;
            }
            if (ReferenceEquals(thread, Thread.CurrentThread)) return false;
            try { return thread.Join(millisecondsTimeout); }
            catch (ThreadStateException) { return false; }
            catch (ThreadInterruptedException) { return false; }
        }

        /// <summary>Request a stop and wait up to two seconds. If it times
        /// out, IsRunning remains true and the worker still owns its bundle;
        /// use StopAndWait when a teardown needs the explicit verdict.</summary>
        public void Dispose()
        {
            StopAndWait(2000);
        }
    }
}
