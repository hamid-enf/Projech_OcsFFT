#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R65 mirror — THE SEAM'S CHILDREN ROUND (S7-04 + S8-07).
Written BEFORE any C# edit: the executable spec.

  S7-04   DeepMeasure rides a buffer that SEWED the wire holes shut:
          _deepBuffer.AddRange(chunk) put the post-gap samples
          contiguously behind the pre-gap tail, and DeepMeasure minted
          cycles ACROSS the seam — a fabricated period (the next true
          crossing sits somewhere past the gap), a borrowed rise-time
          level sample from the far side, a phase the waveform never
          had. THE LAW: the seam ledger. The app records each seam's
          fed-count position (a wire hole, a grid rebase, ANY
          discontinuity the anchor names); DeepMeasure takes the breaks
          and (1) arms each epoch exactly like a block start — a
          born-high epoch marks its own rising anchor, so the epoch's
          first cycle is measured, never lost; (2) never mints a CYCLE
          across one (the seam's stub is consumed, not measured); (3)
          never lets the rise/fall searches borrow a level sample from
          the far side of one. A seam-free block is BIT-IDENTICAL to
          the old law — the goldens ride it.
  S8-07   The math pipeline rode per-channel FED counts as its pairing
          anchor. On a continuous stream fed == wire, but ONE hole on
          ONE channel desynced them forever: CH1's fed sample #f was
          wire f+gap while CH2's fed #f was wire f, and every pair
          past the seam married samples gap apart in time — the
          difference married two different instants, the filters
          filtered a stitched signal, and the math line's mirror
          anchor (fed) trailed the channels (wire) by the gap, so the
          trace walked off its channels and never came back. THE LAW:
          the wire clock. The pending queues ride the chunk's own wire
          anchor; a named seam CONSUMES the channel's unpaired tail
          (those samples can never pair honestly across it — the other
          channel's same-time samples arrive before the post-seam
          chunk and are consumed as stale by the alignment law); the
          alignment's common-start skip then resyncs the pair ON the
          wire. No-ledger sources keep the fed clock (a source without
          an index cannot name a hole — and never fabricates one).
"""
import bisect

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


# =====================================================================
# PART A — the DeepMeasure engine, old and new (S7-04)
# =====================================================================
def levels(samples):
    vmin = min(samples)
    vmax = max(samples)
    return vmin, vmax, vmax - vmin, (vmin + vmax) / 2.0, 0.05 * (vmax - vmin)


def crossings(samples, breaks, marker=True):
    """The R282x/R58 hysteresis engine; R65 adds the epoch re-arm
    (marker=True: a born-high epoch marks its own rising anchor)."""
    _, _, _, mid, band = levels(samples)
    brk = set(breaks or ())
    rising, falling = [], []

    def arm(i):
        if marker and samples[i] >= mid + band:
            rising.append(i)      # the born-high marker
            return False
        return True               # armed at rest

    up = arm(0)
    down = False
    for i in range(1, len(samples)):
        if i in brk:              # R65: the pair (i-1, i) is not time-adjacent
            up = arm(i)
            down = False
            continue
        s = samples[i]
        if not up:
            if s < mid:
                up = True
        elif s >= mid + band:
            rising.append(i)
            up = False
        if not down:
            if s > mid:
                down = True
        elif s <= mid - band:
            falling.append(i)
            down = False
    return rising, falling


def rise_seconds(samples, fs, r, rnext, f, prev_falling, back_bound):
    vmin, _, vpp, _, _ = levels(samples)
    low10 = vmin + 0.1 * vpp
    high90 = vmin + 0.9 * vpp
    n = len(samples)
    i_low = -1
    for i in range(r, max(prev_falling, back_bound) - 1, -1):
        if samples[i] <= low10:
            i_low = i
            break
    fwd = f if f >= 0 else rnext
    i_high = -1
    for i in range(r, min(fwd, n - 1) + 1):
        if samples[i] >= high90:
            i_high = i
            break
    if i_low >= 0 and i_high >= 0 and i_low + 1 <= rnext and i_high > 0:
        t_low = i_low + (low10 - samples[i_low]) / (samples[i_low + 1] - samples[i_low])
        t_high = (i_high - 1) + (high90 - samples[i_high - 1]) / (samples[i_high] - samples[i_high - 1])
        if t_high > t_low:
            return (t_high - t_low) / fs
    return None


def analyze(samples, fs, breaks=(), old=False, marker=True):
    """The R65 engine; old=True is the pre-R65 law (no epoch knowledge)."""
    rising, falling = crossings(samples, None if old else breaks, marker=marker)
    brks = sorted(set(breaks or ())) if not old else []
    out = []
    fc = 0
    prev_falling = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        j = bisect.bisect_right(brks, r)
        if j < len(brks) and brks[j] <= rnext:
            continue              # R65: the seam's stub — consumed, never measured
        e0 = brks[j - 1] if j > 0 else 0
        while fc < len(falling) and falling[fc] <= r:
            prev_falling = falling[fc]
            fc += 1
        f = falling[fc] if fc < len(falling) and falling[fc] < rnext else -1
        out.append({
            "start": r,
            "period": (rnext - r) / fs,
            "duty": (f - r) / (rnext - r) if f >= 0 else None,
            "rise": rise_seconds(samples, fs, r, rnext, f, prev_falling, 0 if old else e0),
        })
    return {"cycles": out, "seams": 0 if old else len(brks)}


# ---- L1: THE FABRICATED CYCLE -----------------------------------------
# A clean 0/1 square, 8 samples per cycle, 4 cycles; the wire drops
# samples 12..15 (cycle 1's LOW half) — the stitched block is 28 long
# and the seam sits before stitched index 12.
SQ = [1, 1, 1, 1, 0, 0, 0, 0] * 4
STITCHED = SQ[:12] + SQ[16:]           # the ring's own view: sewn shut
FS = 1000.0
old_l1 = analyze(STITCHED, FS, old=True)
new_l1 = analyze(STITCHED, FS, breaks=[12])

law(1, "THE FABRICATED CYCLE: the sewn block mints a 12-sample period "
       "across the seam (the next true crossing sits past the gap); the "
       "breaks consume the stub — both surviving cycles are the REAL 8",
    [round(c["period"] * FS) for c in old_l1["cycles"]] == [8, 12]
    and [round(c["period"] * FS) for c in new_l1["cycles"]] == [8, 8]
    and new_l1["seams"] == 1 and old_l1["seams"] == 0
    and abs(new_l1["cycles"][1]["duty"] - 0.5) < 1e-12,
    "old periods %s vs new %s (samples), seam named: %d"
    % ([round(c["period"] * FS) for c in old_l1["cycles"]],
       [round(c["period"] * FS) for c in new_l1["cycles"]], new_l1["seams"]))

# ---- L2: THE BORN-HIGH EPOCH ------------------------------------------
# A seam lands while the signal is HIGH. With the marker the epoch's
# own rising anchor fires at the seam and the first post-seam cycle
# measures its TRUE period (4); a plain armed-at-rest re-arm skips the
# epoch's first sample, fires one late, and under-measures the cycle
# (3 — a 25% lie on the first cycle past every seam). The cycle that
# ENDS at the seam ([1,4): its rnext IS the epoch start) is a stub —
# consumed by the same law as L1.
B = [0, 1, 1, 0,   1, 1, 0, 0, 1, 1, 0, 0]
with_marker = analyze(B, FS, breaks=[4], marker=True)
plain_rearm = analyze(B, FS, breaks=[4], marker=False)

law(2, "THE BORN-HIGH EPOCH: a seam that lands high marks its OWN rising "
       "anchor — the epoch's first cycle measures its true period 4; the "
       "plain re-arm fires one sample late and reads 3",
    [c["start"] for c in with_marker["cycles"]] == [4]
    and [round(c["period"] * FS) for c in with_marker["cycles"]] == [4]
    and [c["start"] for c in plain_rearm["cycles"]] == [5]
    and [round(c["period"] * FS) for c in plain_rearm["cycles"]] == [3],
    "marker: start %s period %s; plain re-arm: start %s period %s"
    % ([c["start"] for c in with_marker["cycles"]],
       [round(c["period"] * FS) for c in with_marker["cycles"]],
       [c["start"] for c in plain_rearm["cycles"]],
       [round(c["period"] * FS) for c in plain_rearm["cycles"]]))

# ---- L3: BIT-IDENTITY (the goldens' law) -------------------------------
fixtures = [SQ,
            [0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1],
            [0.0, 0.5, 1.0, 0.5, 0.0, 0.5, 1.0, 0.5, 0.0, 0.3, 0.9, 0.4],
            STITCHED]
same = all(analyze(fx, FS, old=True) == analyze(fx, FS, breaks=[])
           for fx in fixtures)
law(3, "BIT-IDENTITY: a seam-free block (null OR empty breaks) answers "
       "EXACTLY the old law — every existing golden rides untouched",
    same and analyze(SQ, FS, old=True)["cycles"][2]["period"] == 8.0 / FS,
    "the two-argument Analyze delegates with null; the engine never sees a "
    "difference")

# ---- L4: THE BOUNDED RISE ----------------------------------------------
# Epoch 0 dips to true 0; epoch 1 (past the seam) rides 0.4..1.0 and
# NEVER reaches the global low10. The old engine scans back ACROSS the
# seam, borrows epoch 0's 0.05 V sample and interpolates a fabricated
# rise between two samples that are not time-adjacent.
E = [1, 1, 0, 0.05, 1, 1, 0, 0.05,
     1, 1, 0.4, 0.4, 1, 1, 0.4, 0.4, 1, 1, 0.4, 0.4]
old_e = analyze(E, FS, old=True)
new_e = analyze(E, FS, breaks=[8])
old_rise = next((c["rise"] for c in old_e["cycles"] if c["start"] == 8), "missing")
new_rise = next((c["rise"] for c in new_e["cycles"] if c["start"] == 8), "missing")

law(4, "THE BOUNDED RISE: the 10%% level sample is never borrowed from the "
       "far side of a seam — the old engine fabricated %.6f ms of rise "
       "between samples the gap tore apart; the epoch-bounded search "
       "answers NULL (honest: this epoch never dips to the global 10%%)"
       % (16.0 / 19.0),
    old_rise is not None and abs(old_rise - 16.0 / 19.0 / FS) < 1e-12
    and new_rise is None
    and len(old_e["cycles"]) == 4 and len(new_e["cycles"]) == 3,
    "old rise %s, new rise %s (the [4,8) stub also consumed: 4 -> 3 cycles)"
    % (old_rise, new_rise))

# ---- L5: THE STRICT LEDGER GUARD ----------------------------------------
def guard(breaks, n):
    """The C# builder's own validation, modelled."""
    if breaks and n == 0:
        return False
    for i, b in enumerate(breaks):
        if b <= 0 or b >= n or (i > 0 and b <= breaks[i - 1]):
            return False
    return True


law(5, "THE STRICT LEDGER GUARD: a break outside (0, n), unsorted, or "
       "duplicated is a bug in the LEDGER, never a measurement — the "
       "builder refuses it by name",
    guard([12], 28) and not guard([0], 28) and not guard([28], 28)
    and not guard([12, 12], 28) and not guard([20, 12], 28)
    and not guard([-1], 28) and not guard([5], 0) and guard([], 28),
    "0 < break < n, strictly increasing — the caller prunes its own window "
    "edges, the engine trusts nothing")

# =====================================================================
# PART B — the math pipeline: the wire clock (S8-07)
# =====================================================================
class Pend:
    """One channel's pending queue. The buf carries the REAL wire index
    of every sample (the bench's truth); `start` is the ANCHOR the law
    under test rides (fed counts for the old law, the wire for R65)."""

    def __init__(self):
        self.buf = []       # [(real_wire, value)]
        self.start = 0
        self.fed = 0
        self.dropped_at_seam = 0

    def add(self, real_wire, values, seam, wire_clock):
        if seam and self.buf:
            # R65: the seam CONSUMES the unpaired tail — those samples can
            # never pair honestly across it
            self.dropped_at_seam += len(self.buf)
            self.buf = []
        if not self.buf:
            self.start = real_wire if (wire_clock and real_wire is not None) else self.fed
        elif wire_clock and real_wire is not None \
                and real_wire != self.start + len(self.buf):
            # R65 (defense in depth): the anchor disagrees with the queue's
            # own arithmetic — a chunk was lost; restart at the wire truth
            self.dropped_at_seam += len(self.buf)
            self.buf = []
            self.start = real_wire
        base = real_wire if real_wire is not None else self.fed
        self.buf.extend((base + i, v) for i, v in enumerate(values))
        self.fed += len(values)


def evaluate(pends):
    """The EvaluateMathAligned law: common start = the LATEST anchor; each
    channel's pre-start samples are consumed as stale; the overlap pairs.
    Returns the REAL wire indices of each paired sample (the truth the
    chart would draw)."""
    live = [p for p in pends if p.buf]
    if not live:
        return [], 0
    start = max(p.start for p in live)
    common = min(p.start + len(p.buf) for p in live) - start
    if common <= 0:
        return [], 0
    stale = sum(max(0, start - p.start) for p in live)
    pairs = [[p.buf[start - p.start + i][0] for p in live] for i in range(common)]
    for p in live:
        eat = (start - p.start) + common
        p.buf = p.buf[eat:]
        if p.buf:
            p.start = p.start + eat
    return pairs, stale


# The bench: CH1 loses wire 20..23 (a 4-sample hole); CH2 runs clean.
CH1_A = list(range(0, 20))          # CH1 wire 0..19
CH1_B = list(range(24, 40))         # CH1 wire 24..39 (the hole: 20..23 gone)
CH2_A = list(range(100, 120))       # CH2 wire 0..19
CH2_B = list(range(120, 140))       # CH2 wire 20..39

# --- the OLD law: fed anchors, no seam knowledge (the wire is invisible
#     to the anchor, so the mismarriage is silent) ---
p1o, p2o = Pend(), Pend()
p1o.add(0, CH1_A, False, False)
p2o.add(0, CH2_A, False, False)
evaluate([p1o, p2o])
p1o.add(24, CH1_B, False, False)    # the old law never looks at the wire
p2o.add(20, CH2_B, False, False)
pairs_o, _ = evaluate([p1o, p2o])

# --- the NEW law: wire anchors + the seam verdict ---
p1n, p2n = Pend(), Pend()
p1n.add(0, CH1_A, False, True)
p2n.add(0, CH2_A, False, True)
evaluate([p1n, p2n])
p1n.add(24, CH1_B, True, True)      # seamR65: the anchor named the hole
p2n.add(20, CH2_B, False, True)
pairs_n, stale_n = evaluate([p1n, p2n])

law(6, "THE WIRE CLOCK: the fed counts married CH1's wire-24 sample to "
       "CH2's wire-20 (a 4-sample mismarriage — every pair past the seam "
       "weds two different instants); the wire anchors resync ON the wire "
       "— the hole's shadow on CH2 is consumed as stale, the first pair "
       "is (24, 24)",
    pairs_o[0] == [24, 20] and pairs_n[0] == [24, 24]
    and all(a == b for a, b in pairs_n)
    and all(a - b == 4 for a, b in pairs_o)
    and stale_n == 4,
    "old first pair (CH1 wire %d, CH2 wire %d) — every old pair 4 apart; "
    "new first pair (%d, %d), CH2 stale-skipped %d"
    % (pairs_o[0][0], pairs_o[0][1], pairs_n[0][0],
       pairs_n[0][1], stale_n))

# ---- L7: THE SEAM'S TAIL -----------------------------------------------
# CH1 holds an unpaired 20-sample tail when the seam lands (CH2 starved
# a tick). The old queue STITCHED the tail to the post-seam chunk; the
# R65 seam consumes the tail — the evaluated window can never span the gap.
p1t, p2t = Pend(), Pend()
p1t.add(0, CH1_A, False, True)                     # 20 queued, unpaired
p1t.add(24, CH1_B, True, True)                     # the seam lands on a full queue
p2t.add(0, CH2_A, False, True)
p2t.add(20, CH2_B, False, True)
pairs_t, _ = evaluate([p1t, p2t])
window = [a for a, _b in pairs_t]
spans = any(b - a != 1 for a, b in zip(window, window[1:]))

law(7, "THE SEAM'S TAIL: a seam landing on a full queue CONSUMES the "
       "unpaired tail (%d samples, named) — the old law stitched it to "
       "the post-seam chunk and every windowed filter (movavg, envmax, "
       "the one-pole) filtered across a gap that was not there"
       % p1t.dropped_at_seam,
    p1t.dropped_at_seam == 20 and not spans
    and window[0] == 24 and window == list(range(24, 40)),
    "the evaluated window's wire indices run %d..%d with every step == 1"
    % (window[0], window[-1]))

# ---- L8: THE MIRROR ANCHOR ---------------------------------------------
# The math line's mirror anchor (baseIndex) fed the mirror beside the
# channels' own wire anchors. Fed-based: after the hole it trails by the
# gap — the trace draws LEFT of its channels, forever. Wire-based it
# ends exactly at the channels' leading edge.
fed_end = 20 + len(CH1_B)          # the fed arithmetic's end: 36
wire_end = 40                       # the channels' wire leading edge
new_end = 24 + len(CH1_B)           # the wire arithmetic's end

law(8, "THE MIRROR ANCHOR: the fed anchor ends the block at %d while the "
       "channels stand at wire %d — a %d-sample permanent left-shift "
       "(every later hole adds more); the wire anchor ends AT %d: the "
       "math line draws ON its channels again"
       % (fed_end, wire_end, wire_end - fed_end, new_end),
    (wire_end - fed_end) == 4 and new_end == wire_end,
    "old lag %d samples (%.2f ms at 10 kS/s), new lag 0"
    % (wire_end - fed_end, 1000.0 * (wire_end - fed_end) / 10000.0))

# =====================================================================
# PART C — the ledger arithmetic (S7-04's App half)
# =====================================================================
# ---- L9: the ledger rides the ring's own window ------------------------
def feed_prune(fed, count, seams, cap=4096):
    """The feed-time prune: a seam at or below (fed - count) fell out of
    the ring's window with the samples it tore; the hard cap is the
    safety valve (a dead link's every-sample seam cannot grow the
    ledger without bound)."""
    q = [s for s in seams if s > fed - count]
    return q[-cap:]


def snapshot_breaks(fed, count, q):
    """The measure-time map: the ring holds the LAST count fed samples
    (offset = fed - count); the exact edges are no-ops (a break at 0 or
    at count names nothing inside the block)."""
    off = fed - count
    return [s - off for s in q if 0 < s - off < count]


law(9, "THE LEDGER ARITHMETIC: the ledger is pruned to the ring's own "
       "window at every feed (a seam that fell out with the samples it "
       "tore is GONE, not remembered), the measure-time map drops the "
       "exact edges, and the cap only bites past %d seams"
       % 4096,
    feed_prune(100, 60, [10, 40, 50, 70, 95, 100]) == [50, 70, 95, 100]
    and snapshot_breaks(100, 60, [50, 70, 95, 100]) == [10, 30, 55]
    and snapshot_breaks(100, 60, [10, 40]) == []
    and snapshot_breaks(100, 100, [1, 50, 99]) == [1, 50, 99]
    and feed_prune(60, 60, list(range(4096 + 10))) == list(range(10, 4096 + 10)),
    "fed=100 count=60: pruned [50,70,95,100] -> breaks [10,30,55]; the "
    "cap keeps the NEWEST 4096")

# ---- L10: THE FALLBACK + THE CAP COMPOSITION -----------------------------
p1f = Pend()
p1f.add(None, [1] * 6, False, True)    # no ledger: the fed clock, no seam named
p1f.add(None, [2] * 6, False, True)    # a "discontinuity" the source cannot see

CAP = 8                                 # the starvation cap, toy-sized
p1c = Pend()
for i in range(6):
    p1c.add(None, [1] * 6, i % 2 == 1, True)     # seams on every odd add
    if len(p1c.buf) > CAP:              # the R255-b starvation cap (oldest half)
        drop = len(p1c.buf) - (CAP >> 1)
        p1c.buf = p1c.buf[drop:]
        p1c.start += drop

law(10, "THE FALLBACK + THE CAP: a source with no ledger keeps the fed "
        "clock and names NO seam (never a fabricated hole — the S7-03 "
        "class), and the seam drop composes with the starvation cap: the "
        "queue never grows past it",
    p1f.start == 0 and p1f.dropped_at_seam == 0 and len(p1f.buf) == 12
    and len(p1c.buf) <= CAP and p1c.dropped_at_seam == 6 + 4 + 4,
    "fallback: %d samples queued on the fed clock, no drop; capped queue "
    "ends at %d <= %d (%d seam-dropped: the cap shrank two tails before "
    "their seams)"
    % (len(p1f.buf), len(p1c.buf), CAP, p1c.dropped_at_seam))

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ", ".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (10 laws)")
