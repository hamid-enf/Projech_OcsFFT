// =====================================================================
// ENF OcsFFT — Core / Capture / LiveIngestBuffer.cs
// ---------------------------------------------------------------------------
// R588 — his standing order, unchanged since the logic-analyzer rounds:
//   «منطقی نیست که دیتا از دست بره … حافظه که زیاد داریم. از بافر حلقوی
//    بیا به double buffer یا حتی triple buffer. تأخیر در نمایش مهم نیست،
//    از دست رفتن دیتا مهمه.»
//   ("Losing data makes no sense — we have plenty of memory. Move from the
//    circular buffer to double or even triple buffering. A delay in the
//    DISPLAY does not matter; losing DATA does.")
//
// WHAT WAS ACTUALLY LOSING DATA
// -----------------------------
// It was never LiveRecord's retention ring (that one only rotates when the
// user's own 100 MB … 100 GB budget is full, and it counts every sample it
// rotates out). The loss is one layer upstream, in the hand-off:
//
//   board --UDP--> parser thread --> _logicPushQueue (CAP 16384 events)
//                                       |
//                                       v
//                       LA live worker: Parse + Expand + widen + Append
//                                       |  (takes _liveGate)
//                                       v
//                                  LiveRecord     <-- UI render ALSO takes
//                                                     _liveGate for Snapshot/Tail
//
// The worker is a SINGLE thread that does every expensive thing inline —
// LogicBlock.Parse, RLE Expand, a per-sample ushort->uint widening loop, a
// fresh allocation per event — and then blocks on the very lock the UI
// holds while it renders. One slow repaint stalls the worker, the parser
// keeps enqueuing, the 16384-event queue hits its cap, and from that moment
// EnfDevice refuses the whole stream until re-arm:
//
//     "Logic push queue overflowed on the host; retained events were
//      drained, N event(s) rejected; missing sample count and continuity
//      are unknown."
//
// That is the sample-drop / queue-overflow pair in his error.txt. It is a
// single-buffer problem: the producer cannot make progress unless the
// consumer is keeping up.
//
// WHAT THIS TYPE IS
// -----------------
// The classic fix he asked for, by name: a triple-buffered hand-off.
//
//   [ fill block ]  ->  [ ready queue ]  ->  [ free pool ]
//    producer-owned      published, FIFO      recycled blocks
//
//   * The PRODUCER never waits for the consumer. It copies into a block it
//     owns outright (no lock), and only takes the gate to publish a full
//     block and pick up a free one — an O(1) reference swap.
//   * When the free pool is empty the producer ALLOCATES A NEW BLOCK rather
//     than dropping a sample. That is the whole point of his order: memory
//     is cheap, data is not. A slow consumer costs RAM and display latency,
//     never samples.
//   * Growth is bounded by an explicit HARD BUDGET so a wedged consumer
//     cannot OOM the app. Crossing it is COUNTED and reported — never
//     silent (the no-fake-data rule).
//   * Seams are preserved exactly. A discontinuous write starts a fresh
//     block, so every published block is ONE contiguous segment carrying a
//     single IsSeam flag — which replays into LiveRecord.Append(w, n, seam)
//     one-for-one, with no change to LiveRecord at all.
//
// CONCURRENCY CONTRACT
// --------------------
// SINGLE producer thread, SINGLE consumer thread. That is exactly the LA
// topology (parser/worker produces, live worker consumes) and it is what
// lets the producer copy outside the lock. Counters are published through
// Interlocked so the UI thread may read them at any time.
//
// UNIT LAW: one sample is one uint (14 lanes) = 4 bytes, identical to
// LiveRecord, so budgets stay comparable between the two layers.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;   // Interlocked (the gate itself needs no Monitor helpers)

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One published, contiguous run of live samples.</summary>
    public sealed class LiveIngestBlock
    {
        /// <summary>Backing store. Only the first <see cref="Count"/> entries
        /// are meaningful; the array is recycled, so never keep a reference
        /// past <see cref="LiveIngestBuffer.Recycle"/>.</summary>
        public uint[] Words;

        /// <summary>Valid samples in <see cref="Words"/>.</summary>
        public int Count;

        /// <summary>True when this block begins a new segment (a reported
        /// stream gap, or the first block after arming). Replays directly as
        /// the isDiscontinuity argument of <see cref="LiveRecord.Append(uint[], int, bool)"/>.</summary>
        public bool IsSeam;

        /// <summary>R667 (B05): HOW BIG the hole in front of this block was,
        /// in samples, or <see cref="LogicGap.Unknown"/> when nobody counted.
        ///
        /// <para>This field is the whole row. The firmware MEASURES the hole
        /// (enf_logic.c hands back a <c>dropped</c> count beside every RLE
        /// peek), the wire carries it, EnfProtocol parses it into
        /// DroppedSamples and EnfDevice reads it — and then this buffer threw
        /// it away, because a seam was one bool. The count was added into a
        /// running total and the question "how long was THIS hole" became
        /// unanswerable one call short of
        /// <see cref="LiveRecord.MarkNextAppendDiscontinuous(long)"/>, which
        /// R647 built for exactly this number and which no product code
        /// called.</para>
        ///
        /// <para>Meaningful only when <see cref="IsSeam"/> is true.</para></summary>
        public long MissingSamples;

        internal LiveIngestBlock(int capacity)
        {
            Words = new uint[capacity];
            Count = 0;
            IsSeam = false;
            MissingSamples = LogicGap.Unknown;
        }

        internal int Capacity { get { return Words.Length; } }

        internal int Room { get { return Words.Length - Count; } }

        internal void ResetFor(bool seam)
        {
            ResetFor(seam, LogicGap.Unknown);
        }

        /// <summary>R667 (B05): the same reset, with the measured hole.
        /// A non-seam block can carry no hole at all, so the count is
        /// forced back to Unknown rather than lingering from the block
        /// this one is recycled from.</summary>
        internal void ResetFor(bool seam, long missingSamples)
        {
            Count = 0;
            IsSeam = seam;
            MissingSamples = seam ? missingSamples : LogicGap.Unknown;
        }
    }

    /// <summary>Triple-buffered, non-dropping hand-off between the live
    /// capture producer and whatever consumes it (the record writer).</summary>
    public sealed class LiveIngestBuffer
    {
        /// <summary>Samples per staging block: 256 Ki samples = 1 MB at
        /// 4 bytes/sample. Small enough that a partial flush is cheap, large
        /// enough that publishing is rare on the hot path.</summary>
        public const int DefaultBlockSamples = 1 << 18;

        /// <summary>Triple buffering: one filling, one in flight, one spare.
        /// This is the pre-allocated floor, not a ceiling — see the class
        /// remarks on growth.</summary>
        public const int DefaultStagingBlocks = 3;

        /// <summary>Default ceiling on IN-FLIGHT (undrained) bytes. This is
        /// not the retention budget — LiveRecord owns that. 512 MB of
        /// in-flight backlog is ~134 M samples, i.e. tens of seconds of slack
        /// at the board's fastest logic rate.</summary>
        public const long DefaultHardBudgetBytes = 512L * 1024 * 1024;

        /// <summary>Smallest block the type will accept (keeps the self-test
        /// able to prove the budget without allocating megabytes).</summary>
        public const int MinBlockSamples = 16;

        private const int BytesPerSample = 4;

        private readonly object _gate = new object();
        private readonly Queue<LiveIngestBlock> _ready = new Queue<LiveIngestBlock>();
        private readonly Stack<LiveIngestBlock> _free = new Stack<LiveIngestBlock>();
        private readonly int _blockSamples;
        private readonly long _hardBudgetBytes;

        // Producer-owned. Never touched by the consumer.
        private LiveIngestBlock _fill;
        private bool _nextIsSeam = true;   // the first block after a reset begins a segment

        /// <summary>R667 (B05): the size of the hole the NEXT seam carries,
        /// in samples, or LogicGap.Unknown. Producer thread only, like
        /// _nextIsSeam beside it — the two always travel together, because a
        /// seam without its size is the defect this row is about.</summary>
        private const long NoPendingGap = -2;
        private long _pendingMissing = NoPendingGap;

        private static long CombineGap(long previous, long incoming)
        {
            if (previous == NoPendingGap) return incoming;
            if (incoming == NoPendingGap) return previous;
            if (!LogicGap.IsKnown(previous) || !LogicGap.IsKnown(incoming))
                return LogicGap.Unknown;
            return incoming > long.MaxValue - previous
                ? LogicGap.Unknown : previous + incoming;
        }

        // Shared counters (Interlocked; readable from any thread).
        private long _totalWritten;
        private long _totalDrained;
        private long _dropped;
        private long _pendingSamples;
        private long _peakPendingSamples;
        private long _allocatedBlocks;
        private long _growthEvents;
        private long _budgetRefusals;

        public LiveIngestBuffer()
            : this(DefaultHardBudgetBytes, DefaultBlockSamples, DefaultStagingBlocks)
        {
        }

        public LiveIngestBuffer(long hardBudgetBytes)
            : this(hardBudgetBytes, DefaultBlockSamples, DefaultStagingBlocks)
        {
        }

        /// <param name="hardBudgetBytes">Ceiling on undrained bytes. Raised to
        /// hold at least <paramref name="stagingBlocks"/> whole blocks, because
        /// a budget that cannot hold the pre-allocation would refuse the very
        /// first write.</param>
        /// <param name="blockSamples">Samples per staging block.</param>
        /// <param name="stagingBlocks">Blocks pre-allocated up front: 2 is
        /// double buffering, 3 is triple. More are allocated on demand.</param>
        public LiveIngestBuffer(long hardBudgetBytes, int blockSamples, int stagingBlocks)
        {
            if (blockSamples < MinBlockSamples) blockSamples = MinBlockSamples;
            if (stagingBlocks < 2) stagingBlocks = 2;      // double buffering is the floor
            _blockSamples = blockSamples;

            long floor = (long)blockSamples * BytesPerSample * stagingBlocks;
            _hardBudgetBytes = hardBudgetBytes < floor ? floor : hardBudgetBytes;

            for (int i = 0; i < stagingBlocks; i++)
            {
                _free.Push(new LiveIngestBlock(blockSamples));
                _allocatedBlocks++;
            }
            _fill = _free.Pop();      // one of the staging blocks starts as the fill block
            _fill.ResetFor(true);
        }

        // ------------------------------------------------------------------
        // Declared shape
        // ------------------------------------------------------------------

        /// <summary>Samples per staging block.</summary>
        public int BlockSamples { get { return _blockSamples; } }

        /// <summary>Ceiling on undrained bytes (after the constructor's floor).</summary>
        public long HardBudgetBytes { get { return _hardBudgetBytes; } }

        /// <summary>How many samples the in-flight budget can hold.</summary>
        public long HardBudgetSamples { get { return _hardBudgetBytes / BytesPerSample; } }

        // ------------------------------------------------------------------
        // Honest counters
        // ------------------------------------------------------------------

        /// <summary>Samples accepted since the last <see cref="Reset"/>.</summary>
        public long TotalWritten { get { return Interlocked.Read(ref _totalWritten); } }

        /// <summary>Samples handed to the consumer since the last <see cref="Reset"/>.</summary>
        public long TotalDrained { get { return Interlocked.Read(ref _totalDrained); } }

        /// <summary>R623 (audit #13) — this was called DroppedSamples, the
        /// same name LiveRecord uses for the OPPOSITE thing. There, dropped
        /// means "the ring budget evicted an old sample": the window moved
        /// and nothing was lost. Here it means "a sample was REFUSED and is
        /// gone for good". One of those belongs in a loss total and the
        /// other must never be, and the two were a single identifier apart.
        /// Nothing read this one yet, which is the only reason the trap had
        /// not sprung.
        ///
        /// Samples refused because the in-flight budget was full.
        /// Zero is the contract; any other value is a reportable fault.</summary>
        public long RefusedSamples { get { return Interlocked.Read(ref _dropped); } }

        /// <summary>R623 (audit #8): samples sitting in the fill block that
        /// have not been published yet. At stop these are lost if Flush
        /// cannot publish them, so the caller needs the number BEFORE it
        /// asks. Read it with the producer stopped.</summary>
        public long PendingFillSamples { get { return _fill != null ? _fill.Count : 0L; } }

        /// <summary>Samples written but not yet drained.</summary>
        public long PendingSamples { get { return Interlocked.Read(ref _pendingSamples); } }

        /// <summary>Worst backlog seen — the honest measure of how far the
        /// consumer fell behind, and what the budget actually needs to be.</summary>
        public long PeakPendingSamples { get { return Interlocked.Read(ref _peakPendingSamples); } }

        /// <summary>Blocks ever allocated (the pre-allocated floor included).</summary>
        public long AllocatedBlocks { get { return Interlocked.Read(ref _allocatedBlocks); } }

        /// <summary>How many times the free pool ran dry and the buffer grew
        /// instead of dropping. Non-zero means the consumer stalled and the
        /// triple buffer did its job.</summary>
        public long GrowthEvents { get { return Interlocked.Read(ref _growthEvents); } }

        /// <summary>How many writes hit the hard budget.</summary>
        public long BudgetRefusals { get { return Interlocked.Read(ref _budgetRefusals); } }

        /// <summary>True once anything was refused. The window title / status
        /// line must say so; the no-fake-data rule forbids hiding it.</summary>
        public bool BudgetExhausted { get { return Interlocked.Read(ref _dropped) > 0; } }

        /// <summary>Published blocks waiting for the consumer.</summary>
        public int ReadyBlocks { get { lock (_gate) { return _ready.Count; } } }

        // ------------------------------------------------------------------
        // Producer side — never blocks on the consumer
        // ------------------------------------------------------------------

        /// <summary>Accept samples. Returns the number refused (0 is the
        /// contract: refusal only happens once the hard budget is full).
        /// Producer thread only.</summary>
        /// <param name="words">Source samples.</param>
        /// <param name="count">How many of them to take.</param>
        /// <param name="isDiscontinuity">True when these samples do not
        /// continue the previous ones (a reported gap, or the first block).</param>
        public long Write(uint[] words, int count, bool isDiscontinuity)
        {
            return Write(words, 0, count, isDiscontinuity, LogicGap.Unknown);
        }

        /// <summary>Offset overload; see <see cref="Write(uint[], int, bool)"/>.</summary>
        public long Write(uint[] words, int offset, int count, bool isDiscontinuity)
        {
            return Write(words, offset, count, isDiscontinuity, LogicGap.Unknown);
        }

        /// <summary>R673: the COUNT-based write that carries the measurement.
        ///
        /// <para>R667 (B05) added <paramref name="missingSamples"/> to the
        /// offset-based overload and stopped there, so the count-based
        /// family had a three-argument form and no four-argument sibling.
        /// `Write(words, count, true, 820)` then bound to
        /// `Write(uint[], int offset, int count, bool)` and the compiler
        /// refused it — argument 3 bool against int, argument 4 long
        /// against bool. The caller is reading `count` in the second slot
        /// because the three-argument overload taught it to; a family that
        /// grows on one branch and not its sibling is the same defect
        /// shape this project keeps finding in C.</para></summary>
        public long Write(uint[] words, int count, bool isDiscontinuity,
            long missingSamples)
        {
            return Write(words, 0, count, isDiscontinuity, missingSamples);
        }

        /// <summary>R667 (B05): the write that CARRIES THE MEASUREMENT.
        ///
        /// <para><paramref name="missingSamples"/> is how many samples the
        /// hole in front of this block swallowed, when somebody counted —
        /// the firmware does, on every RLE peek — or
        /// <see cref="LogicGap.Unknown"/> when nobody did. It is recorded
        /// only when the block actually opens a seam; handing a count to a
        /// continuous write is a caller error and is refused rather than
        /// silently attached to the wrong boundary.</para>
        ///
        /// <para>The three-argument overloads keep the old meaning exactly:
        /// a seam of unknown size. Nothing downstream changes until a caller
        /// has a real number to pass.</para></summary>
        /// <summary>Zero-allocation hot-path ingest for 16-bit LA transport
        /// slices, widening into pre-allocated u32 staging blocks.</summary>
        public long WriteU16(ushort[] words, int count, bool isDiscontinuity,
            long missingSamples = LogicGap.Unknown)
        {
            return WriteU16(words, 0, count, isDiscontinuity, missingSamples);
        }

        public long WriteU16(ushort[] words, int offset, int count, bool isDiscontinuity,
            long missingSamples = LogicGap.Unknown)
        {
            if (missingSamples < LogicGap.Unknown)
                throw new ArgumentOutOfRangeException("missingSamples",
                    "A gap is either a non-negative sample count or LogicGap.Unknown.");
            if (!isDiscontinuity && LogicGap.IsKnown(missingSamples) && !_nextIsSeam)
                throw new ArgumentException(
                    "A measured gap belongs to a seam; this write continues the previous samples.",
                    "missingSamples");
            if (words == null || count <= 0) return 0;
            if (offset < 0) offset = 0;
            if (offset >= words.Length) return 0;
            if (count > words.Length - offset) count = words.Length - offset;
            if (count <= 0) return 0;

            if (isDiscontinuity || _nextIsSeam)
            {
                long holeHere = CombineGap(_pendingMissing,
                    isDiscontinuity ? missingSamples : NoPendingGap);
                if (_fill.Count > 0)
                {
                    if (!PublishFill(true, holeHere == NoPendingGap ? LogicGap.Unknown : holeHere))
                    {
                        _pendingMissing = holeHere;
                        return RefuseAll(count);
                    }
                }
                else
                {
                    _fill.IsSeam = true;
                    _fill.MissingSamples = holeHere == NoPendingGap
                        ? LogicGap.Unknown : holeHere;
                }
                _nextIsSeam = false;
                _pendingMissing = NoPendingGap;
            }

            long refused = 0;
            int at = 0;
            while (at < count)
            {
                if (_fill.Room <= 0)
                {
                    if (!PublishFill(false))
                    {
                        refused += count - at;
                        break;
                    }
                }
                int take = Math.Min(_fill.Room, count - at);
                uint[] dst = _fill.Words;
                int dstOff = _fill.Count;
                int srcOff = offset + at;
                for (int i = 0; i < take; i++) dst[dstOff + i] = words[srcOff + i];
                _fill.Count += take;
                at += take;
                Interlocked.Add(ref _totalWritten, take);
                BumpPending(take);
            }

            if (refused > 0)
            {
                Interlocked.Add(ref _dropped, refused);
                Interlocked.Increment(ref _budgetRefusals);
                _pendingMissing = CombineGap(_pendingMissing, refused);
                _nextIsSeam = true;
            }
            return refused;
        }

        public long Write(uint[] words, int offset, int count, bool isDiscontinuity,
            long missingSamples)
        {
            if (missingSamples < LogicGap.Unknown)
                throw new ArgumentOutOfRangeException("missingSamples",
                    "A gap is either a non-negative sample count or LogicGap.Unknown.");
            if (!isDiscontinuity && LogicGap.IsKnown(missingSamples) && !_nextIsSeam)
                throw new ArgumentException(
                    "A measured gap belongs to a seam; this write continues the previous samples.",
                    "missingSamples");
            if (words == null || count <= 0) return 0;
            if (offset < 0) offset = 0;
            if (offset >= words.Length) return 0;
            if (count > words.Length - offset) count = words.Length - offset;
            if (count <= 0) return 0;

            // A seam must not be swallowed by a block that is already carrying
            // continuous data: publish what is there and open a marked block.
            if (isDiscontinuity || _nextIsSeam)
            {
                // R667 (B05): a seam the buffer itself opened (the budget
                // refusal below) already knows its own size; one handed in
                // from the device knows the firmware's. Whichever opened
                // THIS seam owns the number, and _pendingMissing holds it.
                long holeHere = CombineGap(_pendingMissing,
                    isDiscontinuity ? missingSamples : NoPendingGap);
                // A pending seam produced by a known refusal can also meet a
                // new unknown source gap. The combined duration is unknown.
                if (_fill.Count > 0)
                {
                    if (!PublishFill(true, holeHere == NoPendingGap ? LogicGap.Unknown : holeHere))
                    {
                        _pendingMissing = holeHere;
                        return RefuseAll(count);
                    }
                }
                else
                {
                    _fill.IsSeam = true;
                    _fill.MissingSamples = holeHere == NoPendingGap
                        ? LogicGap.Unknown : holeHere;
                }
                _nextIsSeam = false;
                _pendingMissing = NoPendingGap;
            }

            long refused = 0;
            int at = 0;
            while (at < count)
            {
                if (_fill.Room <= 0)
                {
                    // Continuation blocks are NOT seams — the data is contiguous,
                    // only the storage changed.
                    if (!PublishFill(false))
                    {
                        refused += count - at;
                        break;
                    }
                }
                int take = Math.Min(_fill.Room, count - at);
                Array.Copy(words, offset + at, _fill.Words, _fill.Count, take);
                _fill.Count += take;
                at += take;
                // Account as we go, not at the end: a single large Write can
                // publish several blocks, and the budget check inside
                // PublishFill must see the backlog this very call is building.
                Interlocked.Add(ref _totalWritten, take);
                BumpPending(take);
            }

            if (refused > 0)
            {
                Interlocked.Add(ref _dropped, refused);
                Interlocked.Increment(ref _budgetRefusals);
                // R667 (B05): THIS buffer just made a hole, so this buffer
                // KNOWS how big it is -- it is the count it just refused.
                // Marking that seam Unknown threw away a measurement taken
                // three lines earlier.
                _pendingMissing = CombineGap(_pendingMissing, refused);
                // R611: the same law as RefuseAll. This path is the common
                // one -- a write that is PARTLY accepted and then hits the
                // budget -- and it was the quietest, because the caller sees
                // a small non-zero return and the record looks healthy.
                _nextIsSeam = true;
            }
            return refused;
        }

        /// <summary>Publish the partially filled block so the consumer sees a
        /// slow trickle without waiting for a whole block. Producer thread
        /// only; call it at the end of a drain batch. Returns false when the
        /// hard budget refused the publish (the data stays in the fill block
        /// and the next Flush may still succeed).</summary>
        public bool Flush()
        {
            if (_fill.Count <= 0) return true;
            return PublishFill(false);
        }

        /// <summary>R611: refuse samples AND remember that refusing them
        /// tore the stream.
        ///
        /// This used to only count. The samples vanished and the very next
        /// Write continued as though nothing had happened, so the record
        /// spliced two non-adjacent instants together with no seam between
        /// them. Downstream there is no way to tell that apart from real
        /// data: the planner saw one contiguous run, no window boundary was
        /// placed at the hole, and the decoder read a bit cell that was half
        /// from before the gap and half from after. That is what "the
        /// decode is nonsense above 2 MS/s" was — not a decoder fault at
        /// all, and not the link: the host's own buffer quietly closing a
        /// hole it had just made.
        ///
        /// The rate scaling follows directly. The budget refuses when the
        /// consumer cannot keep up, which is rare at 2 MS/s, common at 5,
        /// and nearly continuous at 10.
        ///
        /// THE LAW, and it has no exceptions: every path that discards a
        /// sample must mark the next accepted sample as a seam. Counting a
        /// loss is not the same as declaring one.</summary>
        private long RefuseAll(int count)
        {
            Interlocked.Add(ref _dropped, count);
            Interlocked.Increment(ref _budgetRefusals);
            _nextIsSeam = true;   // R611: the hole must be visible downstream
            // R667 (B05): and the hole's SIZE is known here too -- this call
            // refused exactly `count` samples.
            _pendingMissing = CombineGap(_pendingMissing, count);
            return count;
        }

        /// <summary>Move the fill block into the ready queue and pick up a
        /// fresh one. Returns false only when the hard budget is full.</summary>
        private bool PublishFill(bool nextIsSeam)
        {
            return PublishFill(nextIsSeam, LogicGap.Unknown);
        }

        /// <summary>R667 (B05): the same publish, carrying the size of the
        /// hole the REPLACEMENT block opens with.</summary>
        private bool PublishFill(bool nextIsSeam, long missingSamples)
        {
            LiveIngestBlock outgoing = _fill;
            LiveIngestBlock replacement;

            lock (_gate)
            {
                // The hard budget is ALLOCATED storage, not occupied words:
                // seam-heavy traffic can queue many nearly-empty arrays.
                // Count free, fill, ready and checked-out consumer blocks.
                bool mustGrow = _free.Count == 0;
                if (mustGrow)
                {
                    if (_allocatedBlocks >= _hardBudgetBytes / ((long)_blockSamples * BytesPerSample))
                    {
                        return false;       // refuse rather than OOM — and say so
                    }
                    replacement = new LiveIngestBlock(_blockSamples);
                    _allocatedBlocks++;
                    _growthEvents++;
                }
                else
                {
                    replacement = _free.Pop();
                }
                _ready.Enqueue(outgoing);
            }

            replacement.ResetFor(nextIsSeam, missingSamples);
            _fill = replacement;
            return true;
        }

        private void BumpPending(int delta)
        {
            long now = Interlocked.Add(ref _pendingSamples, delta);
            long peak = Interlocked.Read(ref _peakPendingSamples);
            while (now > peak)
            {
                long prior = Interlocked.CompareExchange(ref _peakPendingSamples, now, peak);
                if (prior == peak) break;
                peak = prior;
            }
        }

        // ------------------------------------------------------------------
        // Consumer side
        // ------------------------------------------------------------------

        /// <summary>Take the next published block, or null when none is ready.
        /// Hand it back with <see cref="Recycle"/> when finished.</summary>
        public LiveIngestBlock TryTake()
        {
            lock (_gate)
            {
                if (_ready.Count == 0) return null;
                return _ready.Dequeue();
            }
        }

        /// <summary>Return a drained block to the free pool. Its samples stop
        /// counting as pending here — the consumer now owns their fate.</summary>
        public void Recycle(LiveIngestBlock block)
        {
            if (block == null) return;
            int drained = block.Count;
            if (drained > 0)
            {
                Interlocked.Add(ref _totalDrained, drained);
                Interlocked.Add(ref _pendingSamples, -drained);
            }
            block.Count = 0;
            block.IsSeam = false;
            lock (_gate)
            {
                _free.Push(block);
            }
        }

        /// <summary>Drain everything currently published, calling
        /// <paramref name="sink"/> once per contiguous segment, oldest first.
        /// Blocks are recycled as they are consumed. Returns the sample count
        /// delivered. Consumer thread only.</summary>
        public long DrainTo(Action<uint[], int, bool> sink)
        {
            // R667 (B05): the three-argument sink cannot be told a hole's
            // size, so it is not told one. Kept for consumers that genuinely
            // do not care (the buffer's own tests); the live record uses the
            // four-argument form, because throwing the number away here is
            // the whole defect this row names.
            if (sink == null) throw new ArgumentNullException("sink");
            return DrainTo(delegate(uint[] words, int count, bool isSeam, long missing)
            {
                sink(words, count, isSeam);
            });
        }

        /// <summary>R667 (B05): drain, delivering each block's seam flag AND
        /// the measured size of the hole in front of it (LogicGap.Unknown
        /// when nobody counted). A consumer that forwards the number to
        /// <see cref="LiveRecord.MarkNextAppendDiscontinuous(long)"/> gets a
        /// real elapsed axis; one that ignores it gets exactly the behaviour
        /// it had before.</summary>
        public long DrainTo(Action<uint[], int, bool, long> sink)
        {
            if (sink == null) throw new ArgumentNullException("sink");
            long delivered = 0;
            while (true)
            {
                LiveIngestBlock block = TryTake();
                if (block == null) break;
                try
                {
                    if (block.Count > 0)
                    {
                        sink(block.Words, block.Count, block.IsSeam,
                            block.IsSeam ? block.MissingSamples : LogicGap.Unknown);
                        delivered += block.Count;
                    }
                }
                finally
                {
                    Recycle(block);
                }
            }
            return delivered;
        }

        // ------------------------------------------------------------------

        /// <summary>Forget everything and begin a new segment. Call it on arm,
        /// with the producer stopped.
        ///
        /// <para>R623 (audit #9): it throws away every undrained block and
        /// the fill block with them. That is CORRECT on arm and silent
        /// everywhere else, and "silent" is the part the audit objected to:
        /// there is no caller today, so the first one to appear would
        /// discard a live backlog and never find out. It now RETURNS how
        /// many samples it discarded. A caller on the arm path ignores a
        /// zero and loses nothing; a caller anywhere else gets a number it
        /// can report, instead of a hole it cannot see.</para></summary>
        /// <returns>Samples discarded — 0 on the intended (armed) path.</returns>
        public long Reset()
        {
            long discarded = 0;
            lock (_gate)
            {
                while (_ready.Count > 0)
                {
                    LiveIngestBlock b = _ready.Dequeue();
                    discarded += b.Count;
                    b.Count = 0;
                    b.IsSeam = false;
                    b.MissingSamples = LogicGap.Unknown;
                    _free.Push(b);
                }
                if (_fill != null) discarded += _fill.Count;
            }
            Interlocked.Exchange(ref _totalWritten, 0);
            Interlocked.Exchange(ref _totalDrained, 0);
            Interlocked.Exchange(ref _dropped, 0);
            Interlocked.Exchange(ref _pendingSamples, 0);
            Interlocked.Exchange(ref _peakPendingSamples, 0);
            Interlocked.Exchange(ref _growthEvents, 0);
            Interlocked.Exchange(ref _budgetRefusals, 0);
            // R644: this assignment used to sit AFTER the return, so it never
            // ran. The seam still reached the consumer, because ResetFor(true)
            // above marks the fill BLOCK -- the self-test proves it -- but the
            // FIELD kept whatever value the pre-reset history had left in it,
            // so Reset() was not a complete reset of state. Every other
            // discarding path declares the seam this way (see RefuseAll), and
            // the block marking is now the belt, not the only brace: a future
            // change that swaps the fill block between Reset and the first
            // Write can no longer drop the segment boundary in silence.
            _nextIsSeam = true;
            // R667 (B05): Reset's own hole is the backlog it just threw
            // away, and it already counted it. The first block after a
            // reset therefore carries a MEASURED gap, not Unknown -- except
            // on the armed path, where `discarded` is 0 and the seam is the
            // start of the record rather than a hole in it.
            _pendingMissing = discarded > 0 ? discarded : NoPendingGap;
            if (_fill == null)
            {
                lock (_gate) { _fill = _free.Pop(); }
            }
            _fill.ResetFor(true, discarded > 0 ? discarded : LogicGap.Unknown);
            return discarded;
        }

        /// <summary>The honest one-line summary for the status bar.</summary>
        public string Describe()
        {
            const double MB = 1024.0 * 1024.0;
            long pending = PendingSamples;
            long peak = PeakPendingSamples;
            string text = "ingest: "
                + (pending * (double)BytesPerSample / MB).ToString("0.0", CultureInfo.InvariantCulture)
                + " MB in flight (peak "
                + (peak * (double)BytesPerSample / MB).ToString("0.0", CultureInfo.InvariantCulture)
                + " MB of a "
                + (_hardBudgetBytes / MB).ToString("0.#", CultureInfo.InvariantCulture)
                + " MB budget) \u00b7 "
                + AllocatedBlocks.ToString(CultureInfo.InvariantCulture)
                + " blocks";
            long grew = GrowthEvents;
            if (grew > 0)
            {
                text += " \u00b7 grew " + grew.ToString(CultureInfo.InvariantCulture)
                      + "\u00d7 to keep every sample";
            }
            long lost = RefusedSamples;
            text += lost > 0
                ? " \u00b7 BUDGET FULL: " + lost.ToString("N0", CultureInfo.InvariantCulture)
                  + " sample(s) refused"
                : " \u00b7 no sample lost";
            return text;
        }
    }
}
