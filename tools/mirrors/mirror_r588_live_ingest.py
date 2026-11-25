#!/usr/bin/env python3
# =====================================================================
# R588 mirror — LiveIngestBuffer (Core/Capture/LiveIngestBuffer.cs)
# ---------------------------------------------------------------------
# WHY A MIRROR EXISTS FOR THIS ONE
#   The agent sandbox has no C# compiler. Every round that wrote a
#   self-test witness by eye paid for it on ENF's bench the next round
#   (6283/8, 6288/3, 6325/2, 6336/2 — the failures were the agent's own
#   wrong expected values, not product bugs). So: model the type here in
#   Python, EXECUTE the scenarios, and copy the numbers this file prints
#   into LiveIngestBufferTests.cs. The witnesses are then measured, not
#   guessed.
#
#   The mirror is a line-for-line transcription of the C# semantics:
#   producer-owned fill block, ready FIFO, free pool, grow-instead-of-drop
#   bounded by a hard in-flight budget, seam-starts-a-block.
#
# Run:  python3 tools/mirrors/mirror_r588_live_ingest.py
# Exit: 0 when every invariant holds.
# =====================================================================

import random
import sys

BYTES_PER_SAMPLE = 4
MIN_BLOCK_SAMPLES = 16


class Block(object):
    __slots__ = ("words", "count", "is_seam")

    def __init__(self, capacity):
        self.words = [0] * capacity
        self.count = 0
        self.is_seam = False

    @property
    def capacity(self):
        return len(self.words)

    @property
    def room(self):
        return len(self.words) - self.count

    def reset_for(self, seam):
        self.count = 0
        self.is_seam = seam


class LiveIngestBuffer(object):
    def __init__(self, hard_budget_bytes, block_samples, staging_blocks):
        if block_samples < MIN_BLOCK_SAMPLES:
            block_samples = MIN_BLOCK_SAMPLES
        if staging_blocks < 2:
            staging_blocks = 2
        self.block_samples = block_samples
        floor = block_samples * BYTES_PER_SAMPLE * staging_blocks
        self.hard_budget_bytes = floor if hard_budget_bytes < floor else hard_budget_bytes

        self.ready = []          # FIFO
        self.free = []           # LIFO
        self.total_written = 0
        self.total_drained = 0
        self.dropped = 0
        self.pending = 0
        self.peak_pending = 0
        self.allocated_blocks = 0
        self.growth_events = 0
        self.budget_refusals = 0

        for _ in range(staging_blocks):
            self.free.append(Block(block_samples))
            self.allocated_blocks += 1
        self.fill = self.free.pop()
        self.fill.reset_for(True)
        self.next_is_seam = True

    @property
    def hard_budget_samples(self):
        return self.hard_budget_bytes // BYTES_PER_SAMPLE

    @property
    def ready_blocks(self):
        return len(self.ready)

    def _bump_pending(self, delta):
        self.pending += delta
        if self.pending > self.peak_pending:
            self.peak_pending = self.pending

    def _publish_fill(self, next_is_seam):
        outgoing = self.fill
        pending_bytes = self.pending * BYTES_PER_SAMPLE
        if not self.free:
            after = pending_bytes + self.block_samples * BYTES_PER_SAMPLE
            if after > self.hard_budget_bytes:
                return False
            replacement = Block(self.block_samples)
            self.allocated_blocks += 1
            self.growth_events += 1
        else:
            replacement = self.free.pop()
        self.ready.append(outgoing)
        replacement.reset_for(next_is_seam)
        self.fill = replacement
        return True

    def write(self, words, count, is_discontinuity):
        if not words or count <= 0:
            return 0
        if count > len(words):
            count = len(words)

        if is_discontinuity or self.next_is_seam:
            if self.fill.count > 0:
                if not self._publish_fill(True):
                    self.dropped += count
                    self.budget_refusals += 1
                    # R611: a refused write TORE the stream. Declaring the
                    # hole is the whole point -- counting it was never
                    # enough. Mirrors the C# RefuseAll.
                    self.next_is_seam = True
                    return count
            else:
                self.fill.is_seam = True
            self.next_is_seam = False

        refused = 0
        at = 0
        while at < count:
            if self.fill.room <= 0:
                if not self._publish_fill(False):
                    refused += count - at
                    break
            take = min(self.fill.room, count - at)
            self.fill.words[self.fill.count:self.fill.count + take] = words[at:at + take]
            self.fill.count += take
            at += take
            self.total_written += take
            self._bump_pending(take)

        if refused > 0:
            self.dropped += refused
            self.budget_refusals += 1
            # R611: the common path -- a write PARTLY accepted that then
            # hits the budget. It was the quietest of the two, because the
            # caller sees a small non-zero return and the record looks fine.
            self.next_is_seam = True
        return refused

    def flush(self):
        if self.fill.count <= 0:
            return True
        return self._publish_fill(False)

    def try_take(self):
        if not self.ready:
            return None
        return self.ready.pop(0)

    def recycle(self, block):
        if block is None:
            return
        drained = block.count
        if drained > 0:
            self.total_drained += drained
            self.pending -= drained
        block.count = 0
        block.is_seam = False
        self.free.append(block)

    def drain_to(self, sink):
        delivered = 0
        while True:
            block = self.try_take()
            if block is None:
                break
            if block.count > 0:
                sink(block.words[:block.count], block.count, block.is_seam)
                delivered += block.count
            self.recycle(block)
        return delivered

    def reset(self):
        while self.ready:
            b = self.ready.pop(0)
            b.count = 0
            b.is_seam = False
            self.free.append(b)
        self.total_written = 0
        self.total_drained = 0
        self.dropped = 0
        self.pending = 0
        self.peak_pending = 0
        self.growth_events = 0
        self.budget_refusals = 0
        self.fill.reset_for(True)
        self.next_is_seam = True


# ---------------------------------------------------------------------
FAILED = []
WITNESS = []


def check(cond, name, detail=""):
    if cond:
        print("[ok]   %s%s" % (name, (" — " + detail) if detail else ""))
    else:
        FAILED.append(name)
        print("[FAIL] %s%s" % (name, (" — " + detail) if detail else ""))


def witness(label, value):
    WITNESS.append((label, value))
    print("   >> %-46s = %s" % (label, value))


def scenario_shape():
    print("\n--- 1. declared shape -------------------------------------")
    b = LiveIngestBuffer(0, 16, 3)                 # budget below the floor
    witness("floor-raised HardBudgetBytes", b.hard_budget_bytes)
    witness("HardBudgetSamples", b.hard_budget_samples)
    witness("AllocatedBlocks after ctor", b.allocated_blocks)
    witness("free pool after ctor", len(b.free))
    check(b.hard_budget_bytes == 16 * 4 * 3, "a sub-floor budget is raised to hold the staging blocks")
    check(b.allocated_blocks == 3 and len(b.free) == 2, "ctor pre-allocates 3 and keeps 1 as the fill block")
    check(b.ready_blocks == 0 and b.pending == 0, "nothing is pending before the first write")


def scenario_roundtrip():
    print("\n--- 2. lossless round trip --------------------------------")
    b = LiveIngestBuffer(1 << 20, 16, 3)
    src = list(range(100))
    b.write(src, 100, True)
    witness("pending after writing 100 (block=16)", b.pending)
    witness("ready blocks before flush", b.ready_blocks)
    b.flush()
    witness("ready blocks after flush", b.ready_blocks)

    got, seams = [], []

    def sink(words, count, is_seam):
        got.extend(words[:count])
        seams.append(is_seam)

    delivered = b.drain_to(sink)
    witness("delivered samples", delivered)
    witness("segment count", len(seams))
    witness("seam flags", seams)
    witness("TotalWritten", b.total_written)
    witness("TotalDrained", b.total_drained)
    witness("DroppedSamples", b.dropped)
    witness("pending after drain", b.pending)

    check(got == src, "every sample arrives, in order, exactly once")
    check(delivered == 100 and b.total_drained == 100, "delivered == written")
    check(b.dropped == 0, "nothing is dropped inside the budget")
    check(seams[0] is True and all(s is False for s in seams[1:]),
          "only the first segment is a seam; continuation blocks are not")
    check(b.pending == 0, "pending returns to zero once recycled")


def scenario_seams():
    print("\n--- 3. seam placement -------------------------------------")
    b = LiveIngestBuffer(1 << 20, 16, 3)
    b.write([1] * 4, 4, True)      # seam, partial block
    b.write([2] * 4, 4, False)     # continues the same block
    b.write([3] * 4, 4, True)      # gap -> must publish and open a marked block
    b.flush()

    segs = []
    b.drain_to(lambda w, c, s: segs.append((list(w[:c]), s)))
    witness("segments", [(len(w), s) for w, s in segs])
    check(len(segs) == 2, "a mid-stream gap splits the run into two segments")
    check(segs[0] == ([1] * 4 + [2] * 4, True), "continuous writes coalesce inside one segment")
    check(segs[1] == ([3] * 4, True), "the post-gap segment is marked as a seam")


def scenario_growth():
    print("\n--- 4. grow instead of drop (his order) -------------------")
    # 3 staging blocks of 16 samples; budget big enough for 10 blocks.
    b = LiveIngestBuffer(16 * 4 * 10, 16, 3)
    witness("budget bytes", b.hard_budget_bytes)
    b.write(list(range(16 * 8)), 16 * 8, True)   # 8 blocks' worth, consumer asleep
    witness("TotalWritten", b.total_written)
    witness("DroppedSamples", b.dropped)
    witness("GrowthEvents", b.growth_events)
    witness("AllocatedBlocks", b.allocated_blocks)
    witness("PeakPendingSamples", b.peak_pending)
    check(b.dropped == 0, "a stalled consumer costs RAM, never samples")
    check(b.growth_events > 0, "the pool genuinely grew past its staging floor")
    check(b.peak_pending == 16 * 8, "peak backlog equals everything written")


def scenario_budget_ceiling():
    print("\n--- 5. the hard ceiling is honest -------------------------")
    # Exactly 4 blocks of 16 samples fit in flight.
    b = LiveIngestBuffer(16 * 4 * 4, 16, 3)
    witness("budget bytes", b.hard_budget_bytes)
    witness("budget samples", b.hard_budget_samples)
    refused = b.write(list(range(16 * 10)), 16 * 10, True)
    witness("refused by one oversized write", refused)
    witness("accepted (TotalWritten)", b.total_written)
    witness("DroppedSamples", b.dropped)
    witness("BudgetRefusals", b.budget_refusals)
    witness("ready blocks", b.ready_blocks)
    witness("pending", b.pending)
    check(refused > 0, "past the ceiling the write refuses rather than growing without bound")
    check(b.total_written + b.dropped == 16 * 10, "accepted + refused accounts for every offered sample")
    check(b.dropped == refused, "the refusal is counted, never silent")

    # draining frees the ceiling again
    b.drain_to(lambda w, c, s: None)
    after = b.write(list(range(16)), 16, False)
    witness("refused after the consumer caught up", after)
    check(after == 0, "the stream recovers once the backlog clears")


def scenario_reset():
    print("\n--- 6. reset ----------------------------------------------")
    b = LiveIngestBuffer(1 << 20, 16, 3)
    b.write(list(range(40)), 40, True)
    b.flush()
    b.reset()
    witness("pending after reset", b.pending)
    witness("ready after reset", b.ready_blocks)
    witness("TotalWritten after reset", b.total_written)
    check(b.pending == 0 and b.ready_blocks == 0 and b.total_written == 0,
          "reset forgets everything")
    b.write([7] * 3, 3, False)
    b.flush()
    segs = []
    b.drain_to(lambda w, c, s: segs.append(s))
    witness("first segment after reset is a seam", segs)
    check(segs == [True], "the first block after a reset always begins a segment")


def scenario_interleaved_fuzz():
    print("\n--- 7. interleaved producer/consumer fuzz -----------------")
    rng = random.Random(588)
    b = LiveIngestBuffer(1 << 22, 64, 3)
    expected, got = [], []
    next_val = 0
    for _ in range(4000):
        n = rng.randint(1, 200)
        chunk = list(range(next_val, next_val + n))
        next_val += n
        expected.extend(chunk)
        b.write(chunk, n, False)
        if rng.random() < 0.3:
            b.drain_to(lambda w, c, s: got.extend(w[:c]))
    b.flush()
    b.drain_to(lambda w, c, s: got.extend(w[:c]))
    witness("samples offered", len(expected))
    witness("samples received", len(got))
    witness("DroppedSamples", b.dropped)
    witness("GrowthEvents", b.growth_events)
    witness("AllocatedBlocks", b.allocated_blocks)
    check(got == expected, "4000 interleaved writes/drains lose nothing and reorder nothing")
    check(b.dropped == 0, "no drop across the fuzz")
    check(b.total_written == len(expected) and b.total_drained == len(got),
          "the counters agree with the payload")


def scenario_r611():
    print("\n--- R611. every path that discards a sample declares a seam ---")
    _ref, _w, _m = r611_scenario(64 * 1024, 1024, 2, 1024)
    witness("64 KB/1024/2: refused", _ref)
    witness("64 KB/1024/2: writes to exhaust", _w)
    witness("64 KB/1024/2: blocks after drain", len(_m))
    witness("64 KB/1024/2: that block IsSeam", _m[0] if _m else None)
    check(len(_m) == 1 and _m[0] is True,
          "post-refusal samples must open a new segment")

    _ref2, _w2, _m2 = r611_scenario(32 * 1024, 512, 2, 512)
    witness("32 KB/512/2: refused", _ref2)
    witness("32 KB/512/2: blocks after drain", len(_m2))
    witness("32 KB/512/2: that block IsSeam", _m2[0] if _m2 else None)
    check(len(_m2) == 1 and _m2[0] is True,
          "the law must hold at a second shape, or it is a coincidence")

    # The control. A regression test that cannot FAIL on the old code is not
    # evidence of anything, so reproduce the defect on demand: same scenario,
    # the one line removed.
    class _Unfixed(LiveIngestBuffer):
        def write(self, words, count, is_discontinuity):
            before = self.next_is_seam
            n = LiveIngestBuffer.write(self, words, count, is_discontinuity)
            if n > 0:
                self.next_is_seam = before   # undo R611
            return n


    def _control():
        b = _Unfixed(64 * 1024, 1024, 2)
        refused = 0
        w = 0
        while w < 500 and refused == 0:
            refused += b.write(list(range(w * 1024, (w + 1) * 1024)), 1024, False)
            w += 1
        for _ in range(10):
            b.drain_to(lambda a, n, s: None)
            b.flush()
        b.drain_to(lambda a, n, s: None)
        marks = []
        b.write([0xABCD] * 512, 512, False)
        b.flush()
        b.drain_to(lambda a, n, s: marks.append(s))
        return marks


    _ctl = _control()
    witness("control (fix removed): IsSeam", _ctl[0] if _ctl else None)
    check(len(_ctl) == 1 and _ctl[0] is False,
          "the control must reproduce the defect, or these laws prove nothing")


def main():
    print("=" * 66)
    print("R588 mirror — LiveIngestBuffer")
    print("=" * 66)
    scenario_shape()
    scenario_roundtrip()
    scenario_seams()
    scenario_growth()
    scenario_budget_ceiling()
    scenario_reset()
    scenario_interleaved_fuzz()
    scenario_r611()
    scenario_pressure_fuzz()

    print("\n" + "=" * 66)
    if FAILED:
        print("FAILED (%d): %s" % (len(FAILED), "; ".join(FAILED)))
        return 1
    print("mirror_r588_live_ingest: all invariants hold")
    print("=" * 66)
    return 0



# =====================================================================
# R611 - the refusal seam. These two scenarios are the measured source
# for the C# witnesses in LiveIngestBufferTests.RefusalDeclaresItsHole*.
# The first draft of those witnesses asserted on the FIRST drained block
# and would have failed: after a refusal the fill block still holds
# samples from BEFORE the hole, and that block is correctly not a seam.
# Drain to empty first, then the single block that follows is the one
# carrying post-gap data.
# =====================================================================
def r611_scenario(budget, block, staging, chunk):
    b = LiveIngestBuffer(budget, block, staging)
    refused = 0
    writes = 0
    while writes < 500 and refused == 0:
        refused += b.write(list(range(writes * chunk, (writes + 1) * chunk)),
                           chunk, False)
        writes += 1
    for _ in range(10):
        b.drain_to(lambda w, n, s: None)
        b.flush()
    b.drain_to(lambda w, n, s: None)
    marks = []
    b.write([0xABCD] * (chunk // 2), chunk // 2, False)
    b.flush()
    b.drain_to(lambda w, n, s: marks.append(s))
    return refused, writes, marks




# =====================================================================
# R645 - the pressure fuzz. The R588 fuzz asserts RefusedSamples == 0:
# it runs a 4 MB budget against 64-sample blocks and never once reaches
# the refusal path, so R611's law -- every discarded sample must be
# DECLARED by a seam on the next accepted one -- has never been
# exercised under load, only in two hand-built single-refusal cases.
#
# The chunk sizes come from an LCG written out by hand rather than from
# random.Random, because Python's Mersenne Twister and C#'s System.Random
# produce different sequences from the same seed. The same arithmetic in
# both languages is the only way a measured witness transfers.
# =====================================================================
def lcg_next(state):
    return (state * 1103515245 + 12345) & 0xFFFFFFFF


def scenario_pressure_fuzz():
    b = LiveIngestBuffer(4096, 64, 3)
    state = 645
    offered = refused = 0
    nxt = 0
    delivered = []          # (value, is_first_of_block, block_is_seam)
    gaps_inside_a_block = 0

    def sink(words, count, is_seam):
        for i in range(count):
            delivered.append((words[i], i == 0, is_seam))

    for _ in range(4000):
        state = lcg_next(state)
        n = 1 + (state % 200)
        chunk = list(range(nxt, nxt + n))
        nxt += n
        offered += n
        refused += b.write(chunk, n, False)
        state = lcg_next(state)
        if (state >> 24) % 10 < 3:
            b.drain_to(sink)
    b.flush()
    b.drain_to(sink)

    accepted = b.total_written
    gaps = []
    for i in range(1, len(delivered)):
        if delivered[i][0] != delivered[i - 1][0] + 1:
            gaps.append(i)
            if not delivered[i][1]:
                gaps_inside_a_block += 1
    undeclared = [i for i in gaps if not delivered[i][2]]

    witness("pressure.offered", offered)
    witness("pressure.accepted", accepted)
    witness("pressure.refused", refused)
    witness("pressure.delivered", len(delivered))
    witness("pressure.budget_refusals", b.budget_refusals)
    witness("pressure.gaps", len(gaps))
    witness("pressure.gaps_inside_a_block", gaps_inside_a_block)
    witness("pressure.undeclared_gaps", len(undeclared))

    check(refused > 0,
          "R645: the pressure fuzz actually reaches the refusal path "
          "(a control that never fires proves nothing)",
          "refused=%d over %d budget refusals" % (refused, b.budget_refusals))
    check(offered == accepted + refused,
          "R645: every offered sample is either accepted or refused - "
          "none vanishes unaccounted",
          "offered=%d accepted=%d refused=%d" % (offered, accepted, refused))
    check(accepted == len(delivered) and b.pending == 0,
          "R645: everything accepted is eventually delivered",
          "accepted=%d delivered=%d pending=%d"
          % (accepted, len(delivered), b.pending))
    check(gaps_inside_a_block == 0,
          "R645: a hole NEVER appears inside a block - the record never "
          "splices two non-adjacent instants into one contiguous segment",
          "%d gaps, %d of them interior" % (len(gaps), gaps_inside_a_block))
    check(not undeclared,
          "R645: and every hole is DECLARED - R611's law holds under load, "
          "not only in the two hand-built cases",
          "%d gaps, %d undeclared" % (len(gaps), len(undeclared)))
    return offered, accepted, refused, len(delivered), len(gaps)


if __name__ == "__main__":
    sys.exit(main())
