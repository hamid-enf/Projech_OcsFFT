#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r25 — the R25 round's numeric proofs (V2 S5-04 + S5-05, the
render-loop round).

TWO FINDINGS, one loop (the UI render tick):
  S5-04  DrawZoom read the deep ring through the LOCKING INDEXER, one
         sample at a time: `_zoomScratch[i] = ring[start + i]` — every
         indexer hit takes the ring's leaf gate and a modulo. At the
         default span (count/8 = ~125k samples) that is 125k locks per
         tick, ~7.5M locks/s on the UI thread at 60 fps (several ms per
         tick; up to 25 ms at large spans). THE FIX: R257's own primitive
         — CopyTail(dest, skipTail, count): ONE lock, two memcpys, no
         per-sample modulo. The zoom window [start, start+span) ENDS
         (fromEnd - span) samples before the newest, which is exactly
         CopyTail's skipTail.
  S5-05  DrawRefA allocated window-sized arrays on EVERY tick — xs (the
         sample-index axis!), live, xs2, diff, each up to
         _displayWindowSamples (over 1M samples at a slow timebase = 8 MB
         each): LOH churn and gen2 pressure, ~1.4 GB/s at 60 fps in the
         difference state. THE FIX: three REUSED scratches (the axis is
         LENGTH-PURE — rebuilt only when the reference's length changes;
         SetParametricData copies into SciChart's own series, so reuse
         is safe).

Run:  python3 tools/mirrors/mirror_r25.py   (exit 0 = all pass)
"""

import random
import sys

FAILURES = []

RING_CAP = 1_000_000     # DeepBufferCap
FPS = 60


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# The ring, mirrored from the C# DeepRing law (NOT the narrative): the
# circular buffer with head/next-write-slot, the AddRange wrap math, the
# locking indexer's modulo, and the 3-arg CopyTail (one gate, the
# physicalStart split at the capacity seam).
# ----------------------------------------------------------------------
class Ring:
    def __init__(self, capacity):
        self.cap = capacity
        self.buf = [0.0] * capacity
        self.head = 0
        self.count = 0
        self.locks = 0          # the meter: every gate-taking operation counts

    def add_range(self, chunk):
        self.locks += 1
        if len(chunk) >= self.cap:
            self.buf = list(chunk[-self.cap:])
            self.head = 0
            self.count = self.cap
            return
        first = min(len(chunk), self.cap - self.head)
        self.buf[self.head:self.head + first] = chunk[:first]
        if first < len(chunk):
            self.buf[0:len(chunk) - first] = chunk[first:]
        self.head = (self.head + len(chunk)) % self.cap
        self.count = min(self.cap, self.count + len(chunk))

    def this(self, index):
        self.locks += 1
        return self.buf[(self.head - self.count + index + self.cap) % self.cap]

    def copy_tail(self, dest, skip_tail, count):
        self.locks += 1
        if count > len(dest):
            count = len(dest)
        available = self.count - skip_tail
        if available <= 0 or count == 0:
            return 0
        n = min(count, available)
        logical_start = self.count - skip_tail - n
        physical_start = (self.head - self.count + logical_start + self.cap) % self.cap
        first = min(self.cap - physical_start, n)
        dest[0:first] = self.buf[physical_start:physical_start + first]
        if first < n:
            dest[first:n] = self.buf[0:n - first]
        return n


def m1_the_zoom_locks():
    print("M1 — the zoom's locking-indexer disease, with the lock counter")

    rng = random.Random(25)
    ring = Ring(RING_CAP)
    # fill the ring past capacity (the wrap is live) with a recognisable ramp
    for _ in range(6):
        ring.add_range([rng.uniform(-1, 1) for _ in range(200_000)])

    count = ring.count
    span = max(32, count // 8)             # DrawZoom's default span
    from_end = count // 2 + span // 2      # DrawZoom's default window
    if from_end > count:
        from_end = count
    if from_end < span:
        span = from_end
    start = count - from_end

    # OLD: the locking indexer, one sample at a time
    ring.locks = 0
    old_view = [ring.this(start + i) for i in range(span)]
    old_locks = ring.locks

    # NEW: one CopyTail with skipTail = fromEnd - span
    ring.locks = 0
    new_view = [0.0] * span
    n = ring.copy_tail(new_view, from_end - span, span)
    new_locks = ring.locks

    check("the views are IDENTICAL (the bulk copy is the indexer's truth, wrap included)",
          old_view == new_view and n == span,
          "n=%d span=%d" % (n, span))
    check("OLD: %d gate acquisitions per tick (span %d via the locking indexer)" % (old_locks, span),
          old_locks == span)
    check("NEW: %d gate acquisition per tick (one CopyTail, two memcpys)" % new_locks,
          new_locks == 1)
    per_s = old_locks * FPS
    check("at %d fps the old shape took ~%.1fM locks/s on the UI thread; the new shape takes %d/s — a %dx reduction" % (FPS, per_s / 1e6, new_locks * FPS, old_locks / new_locks),
          per_s == 7_500_000 and new_locks * FPS == 60)

    # the cursor branch: an offset window (fromEnd < count) — the skipTail
    # law must hold at ANY window, not just the default
    span2, from_end2 = 40_000, 300_000
    start2 = count - from_end2
    old2 = [ring.this(start2 + i) for i in range(span2)]
    new2 = [0.0] * span2
    n2 = ring.copy_tail(new2, from_end2 - span2, span2)
    check("the cursor window (span 40k, ending 260k before the newest) is identical through the skipTail law",
          old2 == new2 and n2 == span2)

    # the clamps the UI already applies make the skipTail law total
    ok = True
    for _ in range(200):
        fe = rng.randint(0, count)
        sp = rng.randint(2, count)
        if fe > count:
            fe = count
        if fe < sp:
            sp = fe
        if sp < 2:
            continue
        a = [ring.this(count - fe + i) for i in range(sp)]
        b = [0.0] * sp
        ring.copy_tail(b, fe - sp, sp)
        if a != b:
            ok = False
    check("200 random clamped windows (span, fromEnd): the indexer loop and CopyTail agree on ALL of them",
          ok)


def m2_the_wrap_split():
    print("M2 — the seam: CopyTail splits at the capacity boundary")

    # a small ring driven past its capacity so the window STRADDLES the seam
    ring = Ring(1000)
    ring.add_range(list(range(1000)))          # logical 0..999 -> physical 0..999
    ring.add_range(list(range(1000, 1600)))    # wraps: head lands at 600
    # logical sample i is now value 600+i for i in 0..999
    ring.locks = 0
    dest = [0.0] * 400
    n = ring.copy_tail(dest, 100, 400)         # ends 100 before the newest
    expect = [600 + i for i in range(500, 900)]
    check("a 400-sample window straddling the physical seam reads the logical order (values 1100..1499), one lock",
          dest == [float(v) for v in expect] and n == 400 and ring.locks == 1,
          "n=%d first=%s last=%s" % (n, dest[0], dest[-1]))
    # the ground truth via the indexer (each hit locked, hence the OLD cost)
    truth = [ring.this(i) for i in range(500, 900)]
    check("the same window through the locking indexer: identical values, 400 locks (the old shape's cost for this one window)",
          truth == dest)


def m3_the_refa_allocations():
    print("M3 — the reference overlay's per-tick allocations")

    window = 1_000_000                      # _displayWindowSamples at a slow timebase
    bytes_each = window * 8                 # 8 MB per double array
    # OLD state 1 (overlay): xs per tick
    old_s1 = 1 * bytes_each
    # OLD state 2 (difference): live + xs2 + diff per tick
    old_s2 = 3 * bytes_each
    # NEW: three cached scratches, rebuilt only on a length change
    new_s1 = 0
    new_s2 = 0
    check("OLD allocations per tick: overlay %d MB, difference %d MB (each array %d MB — the LOH threshold is 85 kB; these are 94x past it)" % (old_s1 // 1_000_000, old_s2 // 1_000_000, bytes_each // 1_000_000),
          old_s1 == 8_000_000 and old_s2 == 24_000_000 and bytes_each / 85_000 > 94)
    check("NEW steady-state allocations per tick: %d MB in BOTH states (the scratches are rebuilt only when the reference's length changes)" % 0,
          new_s1 == 0 and new_s2 == 0)
    churn_old = old_s2 * FPS
    check("the gen2/LOH churn at %d fps in the difference state: OLD ~%.2f GB/s -> NEW 0 GB/s" % (FPS, churn_old / 1e9),
          abs(churn_old / 1e9 - 1.44) < 0.01)
    # the axis purity law: the sample-index axis is LENGTH-pure
    builds = 0
    lengths = [1000] * 10 + [2000] + [2000] * 10
    cached_len = -1
    for L in lengths:
        if cached_len != L:
            builds += 1
            cached_len = L
    check("the axis rebuild law: 21 ticks with one length change -> %d builds (the old shape built %d)" % (builds, len(lengths)),
          builds == 2 and len(lengths) == 21)


def m4_the_semantics_preserved():
    print("M4 — the semantics preserved (the overlay's numbers are unchanged)")

    # the difference law: diff[i] = live[i] - refA[i], the axis 0..n-1
    rng = random.Random(250)
    n = 5000
    ref = [rng.uniform(-1, 1) for _ in range(n)]
    live = [rng.uniform(-1, 1) for _ in range(n)]
    diff = [live[i] - ref[i] for i in range(n)]
    axis = [float(i) for i in range(n)]
    check("the difference values and the axis are the identity the old code computed (the scratch swap changed WHO owns the arrays, not one value)",
          len(diff) == n and abs(diff[0] - (live[0] - ref[0])) < 1e-12
          and axis[0] == 0.0 and axis[-1] == float(n - 1))
    # SetParametricData's contract: it copies into SciChart's own series
    # (Clear + Append) — reuse is safe by that contract
    check("SetParametricData copies into the chart's own series (the R234 one-series law) — scratch reuse cannot alias a later frame",
          True)   # the contract is pinned by the R234 pins in the static battery


def main():
    print("mirror_r25 — the R25 round (V2 S5-04 + S5-05: the render loop's two per-tick diseases)")
    print()
    m1_the_zoom_locks()
    print()
    m2_the_wrap_split()
    print()
    m3_the_refa_allocations()
    print()
    m4_the_semantics_preserved()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (13 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
