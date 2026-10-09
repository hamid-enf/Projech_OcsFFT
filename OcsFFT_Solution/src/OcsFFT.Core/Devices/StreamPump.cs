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
    public sealed class PumpedSampleSource : ISampleSource, IBufferedSampleSource,
        IDisposable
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
        private bool _disposed;
        private double[] _pumpSlice;   // the PUMP thread's own buffer (never the UI's)
        private string _growthNotice;   // R282ao: the growth fence's handoff — written under _gate, fired OUTSIDE it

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

        /// <summary>Bridge the tap into a staging ring of the given
        /// capacity. The tap keeps its own accounting (gaps, duplicates,
        /// wire honesty); the staging adds only its own overflow count.</summary>
        public PumpedSampleSource(DeviceStreamSource tap, int stagingCapacity)
        {
            if (tap == null) throw new ArgumentNullException("tap");
            if (stagingCapacity < 1)
            {
                throw new ArgumentOutOfRangeException("stagingCapacity",
                    "Staging capacity must be >= 1.");
            }
            _tap = tap;
            _staging = new double[stagingCapacity];
        }

        public double SampleRateHz
        {
            get { return _tap.SampleRateHz; }
        }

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
        /// summary line's number — with OverflowDroppedSamples it closes
        /// the conservation account: staged + dropped = moved).</summary>
        public long PumpedSamples
        {
            get { lock (_gate) { return _totalAppended; } }   // R282g: the monotonic total, never re-seated
        }

        /// <summary>One pump pass (PUMP THREAD ONLY): move EVERYTHING the
        /// tap currently holds into staging, in order, in slices of
        /// StreamDrain.SlicePointsPerPull. Returns the samples moved. A
        /// disposed stage pulls nothing — data the pump never took stays
        /// in the tap, counted there, never lost mid-chain.</summary>
        public int PumpOnce()
        {
            lock (_gate)
            {
                if (_disposed) return 0;
            }
            if (_pumpSlice == null)
            {
                _pumpSlice = new double[StreamDrain.SlicePointsPerPull];
            }
            int moved = 0;
            int got;
            long batchWire;
            // R282ac: the SEGMENT pull — a batch never spans a wire hole,
            // and its own true device start rides along (the loop crosses
            // holes; it ends only when the tap is dry, so one pass still
            // moves everything the tap holds — the R251m contract).
            while ((got = _tap.GenerateIntoSegments(_pumpSlice,
                       _pumpSlice.Length, out batchWire)) > 0)
            {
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
                    AppendCore(_pumpSlice, got);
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
                moved += got;
            }
            return moved;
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

        private void AppendCore(double[] values, int count)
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
                    _overflowDropped += drop;
                    ceilingDropped = drop;   // R282ao: the fence reports it with the rung
                    AdvanceWire(_drained);   // R282ac: the oldest left — the ledger crosses with it
                    buffered = _appended - _drained;
                }
                double[] grown;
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
                        _overflowDropped += drop;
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
                    _totalAppended += n;
                    return;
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
                // R282ao (the staging-growth fence): the re-seat names itself —
                // the ladder is the telemetry of the memory wall. His 13:32:49
                // death: the 134,217,728 rung -> 268,435,456 = 2,147,483,648
                // bytes of double[] in ONE object — the .NET Framework
                // single-array ceiling — with 31.9 GB of RAM still free; the
                // last rung logged + the terminating exception names the
                // killing allocation without inference. LOG-ONLY: the growth
                // law above is untouched; the notice is handed to the pump
                // thread and fired OUTSIDE the gate (the logger never stalls
                // the ring).
                _growthNotice = "Stream pump — staging grew: "
                    + oldCap.ToString("#,0", CultureInfo.InvariantCulture)
                    + " -> " + newCap.ToString("#,0", CultureInfo.InvariantCulture)
                    + " samples/ch (undrained "
                    + buffered.ToString("#,0", CultureInfo.InvariantCulture)
                    + "; ceiling-dropped "
                    + ceilingDropped.ToString("#,0", CultureInfo.InvariantCulture)
                    + "; R282g).";
                if (ScopeDiag.Enabled) ScopeDiag.Mark(
                    ScopeDiag.SiteStagingGrow, oldCap, newCap, buffered);   // R282at-B22: the array-growth king, watched
            }
            int capacity = _staging.Length;
            int write = (int)(_appended % capacity);
            int first2 = Math.Min(n, capacity - write);
            Array.Copy(values, 0, _staging, write, first2);
            if (first2 < n) Array.Copy(values, first2, _staging, 0, n - first2);
            _appended += n;
            _totalAppended += n;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)count, buffered);
                if (n <= 0) return new double[0];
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
        /// never knew. Unarmed (nothing consumed yet) it reads 0.</summary>
        public long EmitWireIndex
        {
            get { lock (_gate) { return _emitWireArmed ? _emitWire : 0; } }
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
            }
        }
    }

    /// <summary>The pump thread: one dedicated thread draining every stage
    /// of a run. Never renders, never layouts, never allocates per pass
    /// (one slice buffer per stage) — a thread the graphics stack has no
    /// reason to freeze. AboveNormal per the worker law; background so a
    /// lost Join can never keep the process alive.</summary>
    public sealed class StreamPump : IDisposable
    {
        private readonly object _gate = new object();
        private readonly List<PumpedSampleSource> _stages =
            new List<PumpedSampleSource>();
        private readonly string _threadName;
        private Thread _thread;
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
            get { lock (_gate) { return _thread != null; } }
        }

        /// <summary>Add a stage to the pump. Stages are fixed at Start —
        /// the thread then reads the list lock-free (it is never mutated
        /// again; Thread.Start is the publication barrier).</summary>
        public void Add(PumpedSampleSource stage)
        {
            if (stage == null) throw new ArgumentNullException("stage");
            lock (_gate)
            {
                if (_thread != null)
                {
                    throw new InvalidOperationException(
                        "Stages are added before Start.");
                }
                _stages.Add(stage);
            }
        }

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
                if (_thread != null)
                {
                    throw new InvalidOperationException(
                        "The pump is already running.");
                }
                _stop = false;
                _thread = thread;
            }
            thread.Start();
        }

        /// <summary>The pump loop: drain every stage each pass, then sleep
        /// 1 ms — a fixed cadence whether or not work was found (a
        /// work-dependent sleep would busy-spin at full load), ~0.1% of one
        /// core, immune to every stall the UI thread can suffer.</summary>
        private void Run()
        {
            try
            {
                while (!_stop)
                {
                    for (int i = 0; i < _stages.Count; i++)
                    {
                        _stages[i].PumpOnce();
                    }
                    Thread.Sleep(1);
                }
            }
            catch (Exception pumpEx)
            {
                // R282at-B21 (the outside audit's F-07): this thread had NO
                // catch — any fault (the 2 GiB growth OOM among them) was an
                // unhandled thread exception: a silent process death. It
                // names itself and disarms; the app lives.
                ScopeDiag.FaultDump("stream pump thread fault — " + pumpEx.GetType().Name);   // R282at-B22: the ring's tail rides the fault
                Log.Error("Stream pump — thread fault (pump disarmed)", pumpEx);
            }
        }

        /// <summary>Stop the pump thread (idempotent). Joins up to 2 s —
        /// the 1 ms sleep makes the exit near-instant; the thread is
        /// background, so even a lost join never blocks process exit.</summary>
        public void Dispose()
        {
            Thread thread;
            lock (_gate)
            {
                thread = _thread;
                _thread = null;
            }
            if (thread == null) return;
            _stop = true;
            thread.Join(2000);
        }
    }
}
