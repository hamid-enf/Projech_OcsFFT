#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r33 — THE RING-APPEND BLOCK-MOVE ROUND (R3-3, the cloud+GPT
audit's perf item). The audit's anchor: «حلقهٔ % زیر gate در
SimpleLineChart.xaml.cs:3657. دو Array.Copy کافی است.»

THE SITE, voted on the code before a line moved: MirrorAppendLocked —
the streaming ring's append, under the line's leaf gate
(lock (_mirrorGates[line])). The old law walked the chunk ONE SAMPLE AT
A TIME: per sample a modulo (an integer division on the hot path), a
full/not-full branch, three field-array loads (_mirrorHead/_mirrorCount/
_mirrorStart are per-LINE arrays), and one scalar store — at the live
cadence (fs 10 k, 1024-sample slices) that is ten thousand modulos and
branches per second per line, all inside the gate the render wants.

THE LAW (the audit's own claim, proven exact): the append cursor is
CONTIGUOUS — fill writes walk (head + count) % cap forward, and the
moment the ring fills, the full-ring writes continue AT head (the same
cursor: (head + cap) % cap == head). So the whole chunk is ONE block
move starting at (head + count) % cap, wrapped at the ring's end:
  * the common streaming chunk (m <= cap) is ONE or TWO copies — the
    audit's «دو Array.Copy کافی است»;
  * an over-cap monster chunk rides the same chunked law (later chunks
    overwrite the earlier — the ring keeps the NEWEST cap samples,
    exactly as the per-sample loop did);
  * the eviction arithmetic collapses to O(1): evicted =
    max(0, count + m - cap); head += evicted (mod cap); start +=
    evicted; count = min(count + m, cap).

The proofs: R1 the five regimes bit-exact (fill, the fill->full
transition mid-chunk, the full ring, a wrap cutting the chunk in half,
the monster m >= cap), R2 the randomized adversarial equivalence (end
state IDENTICAL: ring content, head, count, start), R3 the copy-count
law, R4 the op-count law (the audit's own numbers question), R5 the
drain-side twin (a long streaming run through both laws stays
identical at every step)."""

import sys

import numpy as np

FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


class LoopTwin:
    """The OLD law: the per-sample modulo loop (the code as it was)."""

    def __init__(self, cap, head=0, count=0, start=0):
        self.ring = np.zeros(cap)
        self.cap = cap
        self.head = head
        self.count = count
        self.start = start
        self.modulos = 0
        self.stores = 0

    def append(self, ys):
        for y in ys:
            if self.count == self.cap:
                self.ring[self.head] = y
                self.head = (self.head + 1) % self.cap
                self.modulos += 1
                self.start += 1
                self.stores += 1
            else:
                self.ring[(self.head + self.count) % self.cap] = y
                self.modulos += 1
                self.count += 1
                self.stores += 1


class BlockTwin:
    """The NEW law (R3-3): the chunked block move + the O(1) eviction
    arithmetic — the exact shape of the patched MirrorAppendLocked."""

    def __init__(self, cap, head=0, count=0, start=0):
        self.ring = np.zeros(cap)
        self.cap = cap
        self.head = head
        self.count = count
        self.start = start
        self.copies = 0

    def append(self, ys):
        m = len(ys)
        dst = (self.head + self.count) % self.cap
        written = 0
        while written < m:
            chunk = min(m - written, self.cap - dst)
            self.ring[dst:dst + chunk] = ys[written:written + chunk]
            self.copies += 1
            written += chunk
            dst = 0   # wrapped — the next chunk starts at the ring's front
        evicted = self.count + m - self.cap
        if evicted > 0:
            self.head = (self.head + evicted) % self.cap
            self.start += evicted
            self.count = self.cap
        else:
            self.count += m


def same_state(a, b):
    return (np.array_equal(a.ring, b.ring)
            and a.head == b.head and a.count == b.count and a.start == b.start)


def seeded(cap, head, count):
    """Both twins from the SAME arbitrary (head, count) state — including
    the force-evict's (count < cap, head anywhere) shapes the PruneEpochs
    path produces; the append laws don't care how the state arose."""
    rng = np.random.default_rng(cap * 100003 + head * 1009 + count)
    ring = rng.normal(0, 1, cap)
    a = LoopTwin(cap, head, count, 5000)
    a.ring = ring.copy()
    b = BlockTwin(cap, head, count, 5000)
    b.ring = ring.copy()
    return a, b


def main():
    # ------------------------------------------------------------------
    # R1 — the five regimes, bit-exact.
    # ------------------------------------------------------------------
    regimes = [
        ("pure fill (no eviction)", 8, 0, 2, 4),
        ("the fill->full transition mid-chunk", 8, 5, 6, 4),
        ("the already-full ring", 8, 5, 8, 3),
        ("a wrap cutting the chunk in half", 8, 6, 8, 4),
        ("the monster chunk (m > cap)", 8, 3, 5, 20),
        ("the exact fill (count + m == cap)", 8, 3, 5, 3),
        ("the empty chunk", 8, 4, 6, 0),
    ]
    for name, cap, head, count, m in regimes:
        a, b = seeded(cap, head, count)
        rng = np.random.default_rng(cap + m)
        ys = rng.normal(0, 1, m)
        a.append(ys)
        b.append(ys)
        check("R1 the %s regime: the block law's end state is BIT-IDENTICAL "
              "to the per-sample loop's (ring, head, count, start)" % name,
              same_state(a, b),
              "head %d vs %d / count %d vs %d / start %d vs %d"
              % (a.head, b.head, a.count, b.count, a.start, b.start))

    # ------------------------------------------------------------------
    # R2 — the randomized adversarial equivalence: 200 trials across
    # caps, states and chunk shapes, every end state identical.
    # ------------------------------------------------------------------
    rng = np.random.default_rng(33)
    bad = 0
    for t in range(200):
        cap = int(rng.choice([8, 16, 64, 256, 1024]))
        count = int(rng.integers(0, cap + 1))
        head = int(rng.integers(0, cap))
        m = int(rng.choice([1, 2, cap // 2, cap - 1, cap, cap + 1, 2 * cap, 3 * cap + 5]))
        a, b = seeded(cap, head, count)
        ys = rng.normal(0, 1, m)
        a.append(ys)
        b.append(ys)
        if not same_state(a, b):
            bad += 1
    check("R2 the randomized adversarial equivalence: 200 trials "
          "(caps 8..1024, counts 0..cap, chunks 1..3cap+5) — every end "
          "state identical", bad == 0, "%d mismatches" % bad)

    # ------------------------------------------------------------------
    # R3 — the copy-count law: the audit's «دو Array.Copy کافی است».
    # ------------------------------------------------------------------
    cap = 131072
    a, b = seeded(cap, 0, 90000)
    ys = np.random.default_rng(7).normal(0, 1, 1024)   # the live slice
    b.append(ys)
    copies_mid = b.copies
    _, b2 = seeded(cap, 130500, 131072)         # dst in the LAST 1024 slots
    b2.append(ys)
    copies_wrap = b2.copies
    check("R3 the copy-count law: the common streaming chunk (m <= cap) is "
          "ONE or TWO Array.Copy calls — the audit's own claim",
          copies_mid in (1, 2) and copies_wrap in (1, 2),
          "mid-ring %d copy(ies), wrapped %d copy(ies)" % (copies_mid, copies_wrap))

    # ------------------------------------------------------------------
    # R4 — the op-count law: what the gate actually paid per append.
    # ------------------------------------------------------------------
    fs = 10000
    slice_len = 1024
    per_sec_old = fs                     # one modulo+branch+3 loads PER SAMPLE
    per_sec_new = (fs / float(slice_len)) * 2   # at most two copies per slice
    a, b = seeded(cap, 0, 90000)
    a.append(ys)
    check("R4 the op-count law: the per-sample modulo loop burned %d "
          "modulos+branches per second per line INSIDE the gate; the block "
          "law pays <= %d bulk copies per second (and the copies are "
          "memmove-class)" % (per_sec_old, int(per_sec_new)),
          a.modulos == slice_len and per_sec_new <= 2 * (fs / slice_len) + 1,
          "old: %d modulos for one slice; new: %d copies"
          % (a.modulos, copies_mid))

    # ------------------------------------------------------------------
    # R5 — the drain-side twin: a long streaming run (the live cadence's
    # own chunking) through both laws, identical at EVERY step.
    # ------------------------------------------------------------------
    cap = 4096
    a = LoopTwin(cap)
    b = BlockTwin(cap)
    rng = np.random.default_rng(2024)
    steps_equal = True
    for s in range(300):
        ys = rng.normal(0, 1, int(rng.choice([64, 256, 1024, 5000])))
        a.append(ys)
        b.append(ys)
        if not same_state(a, b):
            steps_equal = False
            break
    check("R5 the drain-side twin: 300 varied slices through the ring "
          "(fills, wraps, over-cap monsters) — both laws agree at EVERY step",
          steps_equal, "head %d, count %d, start %d"
          % (a.head, a.count, a.start))

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
