// ENF OcsFFT — R681 (B-2): the edge FIFO, the slot table and the scheduler,
// brought from the firmware into the product.
// ---------------------------------------------------------------------------
// WHAT WAS ALREADY HERE AND WHAT WAS NOT. B-2 lists three firmware ideas as
// un-ported: the edge FIFO, the slot/scheduler, and the budget. The budget
// arrived in R656 and lives in DecodeBudget (Available / Needed / Fits /
// MaxRate) — this file does NOT re-implement it, it CALLS it, because two
// copies of an admission rule is how the two ends start disagreeing. The
// FIFO and the scheduler are the parts that never crossed, and they are
// what this file is.
//
// THE EDGE FIFO. enf_logic_decode.c feeds its slots from a bounded queue and
// counts what it had to drop. Bounded is the point: an unbounded queue in
// front of a consumer that cannot keep up does not prevent loss, it converts
// a counted drop into an uncounted memory climb, and then into a stall. So
// this FIFO has a hard capacity, refuses the oldest-first, and keeps
// DroppedEdges as a first-class number the UI can show. A drop you can see
// is a measurement; a drop you cannot is a bug report six months later.
//
// THE SCHEDULER. ENF_Poll drains for a TIME SLICE, not for a fixed number of
// items (enf.h, R614: "THE POLL IS BOUNDED BY TIME, NOT BY A BLOCK COUNT").
// The firmware learned that the hard way — a per-poll count of 4 silently
// demanded 551 polls a second at 5 MS/s and produced a saturation cliff
// rather than a slope, because the work per poll grows with the backlog
// while the service rate does not. The same law is enforced here: a pump
// call drains until its slice is spent, then yields, so throughput rises
// with the host instead of being pinned to a constant chosen today.
//
// Round-robin across slots, resuming where it stopped, is the other half:
// a scheduler that always restarts at slot 0 starves slot 3 under exactly
// the load where slot 3 matters.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R681 (B-2) — the bounded edge queue that feeds the decode
    /// slots. Mirrors the firmware's: fixed capacity, oldest-first refusal,
    /// and a drop count that is never silently reset.</summary>
    public sealed class LogicEdgeFifo
    {
        /// <summary>Default depth. The firmware ships 340 RLE pairs in one
        /// datagram (ENF_LOGIC_STREAM_MAX_PAIRS), so a queue of four
        /// datagrams' worth absorbs a burst without pretending it can
        /// absorb a backlog.</summary>
        public const int DefaultCapacity = 340 * 4;

        private readonly LogicEdge[] _ring;
        private int _head;
        private int _count;
        private long _accepted;
        private long _dropped;
        private int _peak;

        public LogicEdgeFifo() : this(DefaultCapacity) { }

        public LogicEdgeFifo(int capacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException("capacity",
                    "The FIFO needs room for at least one edge, got " + capacity + ".");
            }
            _ring = new LogicEdge[capacity];
        }

        public int Capacity { get { return _ring.Length; } }
        public int Count { get { return _count; } }
        /// <summary>Deepest the queue has ever been. The number that says
        /// whether the capacity is right, which a current depth cannot.</summary>
        public int PeakCount { get { return _peak; } }
        public long AcceptedEdges { get { return _accepted; } }
        /// <summary>Edges the queue had to refuse. Never reset by
        /// <see cref="Clear"/> — a loss that disappears when you clear the
        /// view did not happen as far as the user is concerned.</summary>
        public long DroppedEdges { get { return _dropped; } }

        /// <summary>Enqueue one edge. Returns false when the queue was
        /// full and the edge was refused.</summary>
        public bool TryEnqueue(LogicEdge edge)
        {
            if (_count >= _ring.Length)
            {
                _dropped++;
                return false;
            }
            int at = _head + _count;
            if (at >= _ring.Length) at -= _ring.Length;
            _ring[at] = edge;
            _count++;
            _accepted++;
            if (_count > _peak) _peak = _count;
            return true;
        }

        public bool TryDequeue(out LogicEdge edge)
        {
            if (_count == 0)
            {
                edge = default(LogicEdge);
                return false;
            }
            edge = _ring[_head];
            _head++;
            if (_head >= _ring.Length) _head = 0;
            _count--;
            return true;
        }

        /// <summary>Put an edge back at the HEAD, where it came from.
        ///
        /// R695b (LA storage audit M3). Pump dequeues an edge before it
        /// knows whether any slot will take it, and the last unfinished
        /// slot can refuse after the edge has already left the queue. The
        /// edge was then simply gone: not delivered, not re-queued, and not
        /// counted as a drop, because it had never been offered to anyone.
        ///
        /// It goes back at the head, not the tail: every decoder reads
        /// edges in time order, so appending it behind newer edges would
        /// turn a lost edge into a corrupt stream, which is worse.
        ///
        /// Returns false only if the queue filled while the caller held the
        /// edge -- impossible from Pump, which is single-threaded against
        /// its own FIFO and has just made room -- and in that case the edge
        /// IS a genuine drop and is counted as one.</summary>
        public bool Requeue(LogicEdge edge)
        {
            if (_count >= _ring.Length)
            {
                _dropped++;
                return false;
            }
            _head--;
            if (_head < 0) _head = _ring.Length - 1;
            _ring[_head] = edge;
            _count++;
            if (_count > _peak) _peak = _count;
            return true;
        }

        /// <summary>R701: record that <paramref name="count"/> further edges
        /// were refused, without offering them one at a time.
        ///
        /// This exists because of an asymmetry in TryEnqueue. While there is
        /// room it does real work -- it stores the edge, advances the ring
        /// and raises the peak. Once the queue is full it does exactly one
        /// thing: it adds one to the drop count. Offering it a million more
        /// edges therefore cannot change anything except that one number,
        /// and cannot make the queue any fuller.
        ///
        /// The caller that needs this is the publish-path census, which
        /// clears the queue and then offers it every edge in the record so
        /// that DroppedEdges is REPORTED rather than inferred (R695b: an
        /// earlier `break` left it reading 1 while four and a half million
        /// edges went unoffered). That honesty is the point and is kept --
        /// but reaching it by decoding two varints per edge, on the UI
        /// thread, to increment a counter is not. The caller now stops at
        /// the first refusal and states the remainder here.
        ///
        /// This is an accounting entry, not a queue operation: it moves no
        /// data, and a caller that has not actually run out of room must
        /// not use it.</summary>
        public void CountRefused(long count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException("count",
                    "A refusal count cannot be negative, got " + count + ".");
            }
            if (_count < _ring.Length && count > 0)
            {
                throw new InvalidOperationException(
                    "CountRefused is only meaningful once the queue is full: it "
                    + "stands in for refusals that TryEnqueue would have made, and "
                    + "the queue still has room for " + (_ring.Length - _count)
                    + " edge(s).");
            }
            _dropped += count;
        }

        /// <summary>Drop the queued edges. Deliberately leaves
        /// <see cref="DroppedEdges"/> alone.</summary>
        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        /// <summary>Reset the per-record counters this FIFO reports:
        /// <see cref="AcceptedEdges"/>, <see cref="DroppedEdges"/> and
        /// <see cref="PeakCount"/>. Where <see cref="Clear"/> forgets the
        /// queued edges but keeps the loss history (mid-record use), this
        /// forgets the loss history too — call it exactly once per
        /// published record, before the record's edges are offered, so the
        /// numbers printed for that record are about that record and not
        /// about every record since the window opened.</summary>
        public void ResetDrops()
        {
            _accepted = 0;
            _dropped = 0;
            _peak = 0;
        }
    }

    /// <summary>R681 (B-2) — one decode slot's state in the product's
    /// scheduler.</summary>
    public sealed class LogicDecodeSlot
    {
        public HwDecodeConfig Config;
        /// <summary>Edges this slot has consumed.</summary>
        public long EdgesProcessed;
        /// <summary>Times the scheduler came back to this slot.</summary>
        public long Visits;
        /// <summary>Set when the slot's engine asked to stop.</summary>
        public bool Finished;
    }

    /// <summary>R681 (B-2) — the product-side copy of the firmware's slot
    /// scheduler: a fixed slot table, round-robin that RESUMES, and a pump
    /// bounded by time rather than by a count.</summary>
    public sealed class LogicDecodeScheduler
    {
        /// <summary>Slots that can run at once. Mirrors ENF_DEC_SLOTS —
        /// the product must not offer a configuration the board cannot
        /// accept, so the number is the board's, not a UI preference.</summary>
        public const int MaxSlots = 4;

        /// <summary>The pump's time slice. Mirrors
        /// ENF_LOGIC_POLL_SLICE_US (2000 us): about 1/8 of the 16 ms a
        /// 60 Hz host expects, so a full slice can never by itself cost a
        /// frame.</summary>
        public const int PollSliceMicroseconds = 2000;

        /// <summary>A ceiling on edges per pump call, mirroring the
        /// firmware's ENF_LOGIC_POLL_MAX_BLOCKS. This is a SAFETY STOP,
        /// not the scheduling rule: the slice is the rule. It exists so a
        /// clock that misbehaves cannot turn one call into an unbounded
        /// one.</summary>
        public const int PollMaxEdges = 64 * 340;

        private readonly LogicDecodeSlot[] _slots = new LogicDecodeSlot[MaxSlots];
        private readonly LogicEdgeFifo _fifo;
        private int _next;              // round-robin cursor: RESUMES
        private long _pumps;
        private long _sliceExpiries;
        private long _edgesDispatched;

        public LogicDecodeScheduler() : this(new LogicEdgeFifo()) { }

        public LogicDecodeScheduler(LogicEdgeFifo fifo)
        {
            if (fifo == null) throw new ArgumentNullException("fifo");
            _fifo = fifo;
        }

        public LogicEdgeFifo Fifo { get { return _fifo; } }
        public long Pumps { get { return _pumps; } }
        /// <summary>Pump calls that ended because the slice ran out rather
        /// than because the queue drained. A healthy session reports a few
        /// of these under burst and none at idle; a session where every
        /// pump expires is a session that is behind.</summary>
        public long SliceExpiries { get { return _sliceExpiries; } }
        public long EdgesDispatched { get { return _edgesDispatched; } }

        /// <summary>The slot table. Null entries are free slots.</summary>
        public LogicDecodeSlot SlotAt(int index)
        {
            if (index < 0 || index >= MaxSlots)
            {
                throw new ArgumentOutOfRangeException("index",
                    "Slot must be 0.." + (MaxSlots - 1) + ", got " + index + ".");
            }
            return _slots[index];
        }

        /// <summary>Slots that are installed, whether or not they have
        /// finished. This is the occupancy the admission budget asks
        /// about.</summary>
        public int ActiveSlots
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxSlots; i++) if (_slots[i] != null) n++;
                return n;
            }
        }

        /// <summary>Slots that can still accept an edge.
        ///
        /// R695b (LA storage audit M3). Pump used ActiveSlots to decide
        /// whether it was worth dequeuing, but ActiveSlots counts finished
        /// slots too. With every installed slot finished the guard passed,
        /// an edge was removed from the FIFO, the round-robin skipped every
        /// slot, and the edge was gone -- not re-queued, not counted in
        /// DroppedEdges, not counted in EdgesDispatched. The caller saw a
        /// clean 0 and the edge had simply evaporated.
        ///
        /// Pump asks THIS instead; the name and the use now agree.</summary>
        public int DeliverableSlots
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxSlots; i++)
                {
                    LogicDecodeSlot s = _slots[i];
                    if (s != null && !s.Finished) n++;
                }
                return n;
            }
        }

        /// <summary>The configurations currently installed, in slot order
        /// — what the budget is asked about.</summary>
        public List<HwDecodeConfig> ActiveConfigs()
        {
            var list = new List<HwDecodeConfig>();
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_slots[i] != null && _slots[i].Config != null) list.Add(_slots[i].Config);
            }
            return list;
        }

        /// <summary>Install a configuration, subject to the SAME budget the
        /// board uses. The admission is DecodeBudget's — this does not
        /// re-derive it, because a second copy of an admission rule is how
        /// the host starts accepting what the board refuses.</summary>
        public bool TryAdmit(HwDecodeConfig config, double rateHz, double meanRun,
            out int slot, out string refusal)
        {
            slot = -1;
            refusal = null;
            if (config == null) throw new ArgumentNullException("config");

            int free = -1;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_slots[i] == null) { free = i; break; }
            }
            if (free < 0)
            {
                refusal = "all " + MaxSlots + " decode slots are in use.";
                return false;
            }

            List<HwDecodeConfig> proposed = ActiveConfigs();
            proposed.Add(config);
            if (!DecodeBudget.Fits(proposed, rateHz, meanRun))
            {
                refusal = DecodeBudget.Describe(proposed, rateHz, meanRun)
                    + " \u2014 highest rate this set still runs at: "
                    + (DecodeBudget.MaxRate(proposed, meanRun) / 1e6).ToString("0.###")
                    + " MS/s.";
                return false;
            }

            _slots[free] = new LogicDecodeSlot { Config = config };
            slot = free;
            return true;
        }

        public void Release(int slot)
        {
            if (slot < 0 || slot >= MaxSlots)
            {
                throw new ArgumentOutOfRangeException("slot");
            }
            _slots[slot] = null;
        }

        /// <summary>R682e: empty every slot. A caller that re-asks the
        /// admission question for a fresh selection has to start from an
        /// empty board, or the second question is answered against the
        /// leftovers of the first and the budget says no for a reason the
        /// user cannot see. The FIFO is deliberately NOT cleared: edges
        /// already accepted are data, and dropping them because the slot
        /// map changed would turn a configuration change into data
        /// loss.</summary>
        public void ReleaseAll()
        {
            for (int i = 0; i < MaxSlots; i++) _slots[i] = null;
        }

        /// <summary>Drain the FIFO for one time slice, round-robin across
        /// the live slots, resuming at the slot the last call stopped on.
        /// Returns the edges dispatched.
        ///
        /// <para><paramref name="deliver"/> is the slot's engine. It
        /// returns false when that slot wants no more edges.</para></summary>
        public int Pump(Func<int, LogicDecodeSlot, LogicEdge, bool> deliver)
        {
            return Pump(deliver, PollSliceMicroseconds);
        }

        /// <summary>The slice is a parameter so a test can prove the
        /// time bound rather than wait for it.</summary>
        public int Pump(Func<int, LogicDecodeSlot, LogicEdge, bool> deliver,
            int sliceMicroseconds)
        {
            if (deliver == null) throw new ArgumentNullException("deliver");
            if (sliceMicroseconds < 0)
            {
                throw new ArgumentOutOfRangeException("sliceMicroseconds");
            }
            _pumps++;
            int dispatched = 0;
            long ticksBudget = (long)(sliceMicroseconds
                * (Stopwatch.Frequency / 1000000.0));
            long start = Stopwatch.GetTimestamp();

            while (dispatched < PollMaxEdges)
            {
                // R695b (M3): deliverable, not merely installed -- see
                // DeliverableSlots. Dequeuing with nowhere to put the edge
                // destroyed it silently.
                if (DeliverableSlots == 0) break;
                LogicEdge edge;
                if (!_fifo.TryDequeue(out edge)) break;

                // Round-robin that RESUMES. Restarting at slot 0 every
                // call starves the later slots under exactly the load
                // where they matter.
                bool delivered = false;
                for (int step = 0; step < MaxSlots; step++)
                {
                    int index = _next;
                    _next++;
                    if (_next >= MaxSlots) _next = 0;
                    LogicDecodeSlot s = _slots[index];
                    if (s == null || s.Finished) continue;
                    s.Visits++;
                    if (!deliver(index, s, edge))
                    {
                        s.Finished = true;
                        continue;
                    }
                    s.EdgesProcessed++;
                    delivered = true;
                    break;
                }
                if (!delivered)
                {
                    // R695b (M3): the last unfinished slot can refuse mid-pass
                    // -- deliver() returning false marks it Finished a few
                    // lines up -- and this edge has already left the queue.
                    // Give it back rather than dropping it on the floor: it
                    // was never offered to anybody, so it is not a drop, and
                    // the next Pump (after a slot is admitted) must still see
                    // it. Requeue restores it at the HEAD so edge order,
                    // which every decoder depends on, is preserved.
                    _fifo.Requeue(edge);
                    break;
                }
                dispatched++;
                _edgesDispatched++;

                if (ticksBudget > 0
                    && Stopwatch.GetTimestamp() - start >= ticksBudget)
                {
                    _sliceExpiries++;
                    break;
                }
            }
            return dispatched;
        }
    }
}
