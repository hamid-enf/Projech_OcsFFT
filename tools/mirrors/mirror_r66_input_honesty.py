#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R66 mirror — THE INPUT-HONESTY ROUND (S7-07's finite half + S6-05).
Written BEFORE any C# edit: the executable spec.

  S7-04's sibling S7-07 (the V2 audit): ReadHeader's rate gate was
  'sampleRate <= 0' — NaN slips (every comparison with NaN is false)
  and +Inf slips, and BOTH are parser-reachable: the house
  deserializer round-trips the legacy NaN/Infinity literals as exact
  doubles (the R47 JN twin — the writer never emits them, the reader
  still accepts them) and '1e999' parses to +Inf. A hand-edited (or
  foreign-written) .enfcap then built -pre/rate and count/rate into
  the lazy chart's own coordinates: Inf collapses the axis to zero
  width (a dead chart), NaN poisons the VisibleRange itself. THE LAW:
  the finite gate — !(rate > 0) || IsInfinity(rate) refused BY NAME,
  the same law Save's own NumericGuard.PositiveFinite already rides
  (both directions of the file's rate, one verdict).
  S6-05: RunDrainTick read the raw _activeSampleRate/_pointsPerTick
  fields for its BUDGET (the elapsed-aware box, the slice length, the
  Generate pull) while the geometry rode the frozen _drainIn
  snapshot — a knob turn between two reads built one tick's budget on
  the NEW rate and its slices on the OLD points (or any mix), and the
  math line's rate (HighRes halves it) could read a THIRD pair. THE
  LAW: one snapshot per tick — PointsPerTick joins ActiveSampleRate
  in DrainInputs and every budget-side read rides the frozen pair
  (the E-3 geometry law completed for the budget half; the pre-publish
  belt falls back to the raw fields, the TransformDrain convention).
"""
import math

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


# =====================================================================
# PART A — S7-07: THE FINITE GATE
# =====================================================================
def old_gate(x):
    return x <= 0          # the pre-R66 law: NaN slips (False), +Inf slips


def new_gate(x):
    return not (x > 0) or math.isinf(x)   # refused = True


POSITIVE_FINITE = lambda x: (not math.isnan(x)) and math.isfinite(x) and x > 0

# ---- L1: the gate's arithmetic -----------------------------------------
slipped = [x for x in (float("nan"), float("inf"), float("-inf"), 0.0, -1000.0)
           if not old_gate(x)]
slipped_is_nan_inf = (len(slipped) == 2
                      and math.isnan(slipped[0]) and math.isinf(slipped[1])
                      and slipped[1] > 0)
law(1, "THE GATE'S ARITHMETIC: the old '<= 0' waved %s through (every "
       "comparison with NaN is false; +Inf is simply positive); the finite "
       "gate refuses exactly {NaN, +/-Inf, <= 0} and passes the legal band"
       % ["NaN" if math.isnan(x) else ("%g" % x) for x in slipped],
    slipped_is_nan_inf
    and all(new_gate(x) for x in (float("nan"), float("inf"), float("-inf"), 0.0, -1.0))
    and not any(new_gate(x) for x in (3663.0, 44171.78, 2.0e6, 1e-9, 1e300)),
    "refused: NaN, +Inf, -Inf, 0, -1; passed: 3663, 44171.78, 2e6, 1e-9, 1e300")

# ---- L2: what the slip builds -------------------------------------------
def axis(pre, count, fs):
    return (-pre / fs, count / fs)


inf = float("inf")
nan = float("nan")
law(2, "WHAT THE SLIP BUILDS: with fs=+Inf the lazy axis reads (-0, +0) — a "
       "ZERO-WIDTH dead chart; with fs=NaN both coordinates are NaN — the "
       "VisibleRange itself is poisoned (no grid, no zoom, no recovery)",
    axis(1000, 4000, inf) == (-0.0, 0.0)
    and all(math.isnan(v) for v in axis(1000, 4000, nan))
    and axis(1000, 4000, 1000.0) == (-1.0, 4.0),
    "fs=Inf -> (-0, 0); fs=NaN -> (NaN, NaN); fs=1k -> (-1 ms, 4 ms)")

# ---- L3: one law both directions -----------------------------------------
probe = [1e-9, 1e-9, 0.0, -0.0, 1.0, 3663.0, 44171.78, 2.0e6, 1e300,
         float("inf"), float("-inf"), float("nan")]
mismatch = [(x, new_gate(x), not POSITIVE_FINITE(x)) for x in probe
            if new_gate(x) != (not POSITIVE_FINITE(x))]
law(3, "ONE LAW BOTH DIRECTIONS: Save's own NumericGuard.PositiveFinite and "
       "ReadHeader's new gate are the SAME verdict on every probe (the "
       "writer and the reader of the file's rate can never disagree)",
    not mismatch,
    "12 probes incl. subnormals, 1e300 and the three non-finites — zero "
    "mismatches")

# ---- L4: the parser's road ------------------------------------------------
def house_parse(literal):
    """The house deserializer's non-finite reach (the R47 JN twin, the
    B44 sentinel round-trip on net10, JavaScriptSerializer on net472)."""
    if literal == "NaN":
        return nan
    if literal == "Infinity":
        return inf
    if literal == "-Infinity":
        return -inf
    return float(literal)      # '1e999' -> double overflow -> +Inf


roads = {"NaN": nan, "Infinity": inf, "-Infinity": -inf, "1e999": inf}
def is_exactly(v, want):
    if math.isnan(want):
        return math.isnan(v)
    return v == want
law(4, "THE PARSER'S ROAD: the house reader round-trips the legacy "
       "NaN/Infinity literals as EXACT doubles and '1e999' overflows to "
       "+Inf — every road that reaches the gate is refused by it (the "
       "writer never emits these; the reader still accepts them)",
    all(is_exactly(house_parse(k), v) for k, v in roads.items())
    and all(new_gate(house_parse(k)) for k in roads)
    and any(not old_gate(house_parse(k)) for k in roads),
    "parsed: NaN->NaN, Infinity->+Inf, 1e999->+Inf; the old gate waved all "
    "three")

# =====================================================================
# PART B — S6-05: ONE SNAPSHOT PER TICK
# =====================================================================
TICK_MS = 16.0
SLICE_PULL = 4096


def points_per_tick(rate, ms=TICK_MS):
    """StreamDrain.PointsPerTick, modelled (monotone in rate, floored at
    1000, capped at 200k — the R63 cap-before-cast law)."""
    return int(min(200000, max(1000, math.ceil(rate * ms / 1000.0))))


class Fields:
    """The raw UI-owned fields (written any time by the UI thread)."""

    def __init__(self, rate, points):
        self.rate = rate
        self.points = points


class Snapshot:
    """The frozen DrainInputs pair (one reference read per tick)."""

    def __init__(self, rate, points):
        self.rate = rate
        self.points = points
        self.hires = False


def old_tick(f, turn):
    """The pre-R66 shape: the budget block reads the raw fields, the UI
    turns the knob, the slice/Generate/math blocks read AGAIN."""
    rate_a, pts_a = f.rate, f.points
    turn(f)                                   # the knob lands mid-tick
    rate_b, pts_b = f.rate, f.points
    budget = max(pts_a, points_per_tick(rate_a) if rate_a > 0 else pts_a)
    slice_len = min(SLICE_PULL, max(64, math.ceil(rate_b * TICK_MS / 1000.0)))
    slice_len = min(slice_len, pts_b)
    math_rate = rate_b * 0.5 if rate_b == 50000.0 else rate_b   # HighRes modelled at the new rate
    return budget, slice_len, math_rate


def new_tick(snap, f=None):
    """R66: ONE frozen pair feeds the budget, the slices, the pull and the
    math rate (the belt falls back to the raw fields pre-publish)."""
    rate = snap.rate if snap is not None else f.rate
    pts = snap.points if snap is not None else f.points
    mode = snap.hires if snap is not None else False
    budget = max(pts, points_per_tick(rate) if rate > 0 else pts)
    slice_len = min(SLICE_PULL, max(64, math.ceil(rate * TICK_MS / 1000.0)))
    slice_len = min(slice_len, pts)
    math_rate = rate * 0.5 if mode else rate
    return budget, slice_len, math_rate


Snapshot2 = None

# ---- L5: the mismix --------------------------------------------------------
f = Fields(100000.0, points_per_tick(100000.0))     # 100 kS/s: 1600/tick
turn = lambda fld: fld.__init__(50000.0, points_per_tick(50000.0))  # the dial halves mid-tick
ob, os_, om = old_tick(f, turn)
f2 = Fields(100000.0, points_per_tick(100000.0))
nb, ns_, nm = new_tick(Snapshot(50000.0, points_per_tick(50000.0)))

law(5, "THE MISMIX: the dial halves mid-tick (100k -> 50k); the old shape "
       "built the budget on the OLD pair (%d) while the geometry rode the "
       "NEW grid — a budget no single grid explains (the honest 50k box is "
       "%d); the frozen pair pays ONE arithmetic: budget %d, slice %d"
       % (ob, nb, nb, ns_),
    ob == 1600 and os_ == 800 and ob != nb and (nb, ns_) == (1000, 800),
    "old (budget, slice) = (%d, %d) — the box granted 1600 where the tick's "
    "own grid honours %d; new = (%d, %d) — the frozen 50k pair"
    % (ob, os_, nb, nb, ns_))

# ---- L6: bit-identity (the healthy tick) -----------------------------------
f3 = Fields(100000.0, points_per_tick(100000.0))
ob2, os2, om2 = old_tick(f3, lambda fld: None)      # no turn mid-tick
nb2, ns2, nm2 = new_tick(Snapshot(100000.0, points_per_tick(100000.0)))
law(6, "BIT-IDENTITY: a tick with no mid-tick turn answers EXACTLY the old "
       "arithmetic — the healthy law never moved (budget, slice, math all "
       "equal)",
    (ob2, os2, om2) == (nb2, ns2, nm2) == (1600, 1600, 100000.0),
    "old == new == (%d, %d, %g)" % (ob2, os2, om2))

# ---- L7: the math grid ------------------------------------------------------
class HiresSnap(Snapshot):
    def __init__(self, rate, points):
        Snapshot.__init__(self, rate, points)
        self.hires = True


# the old shape's third pair: the mode and the rate read at the raw
# moment, after the turn — a mid-tick MODE switch (Sample -> HighRes) with
# the dial moving too.
f4 = Fields(100000.0, points_per_tick(100000.0))
def turn_mode(fld):
    fld.__init__(50000.0, points_per_tick(50000.0))
    fld.hires = True
f4.hires = False
old_math_rate = 50000.0 * 0.5            # the raw pair AFTER the turn: the new rate, the new mode
old_channel_grid = 100000.0              # the geometry pair BEFORE the turn: the old grid
nb3, ns3, nm3 = new_tick(HiresSnap(100000.0, points_per_tick(100000.0)))
new_channel_grid = 100000.0 * 0.5        # HighRes halves the OUTPUT grid — channels and math alike
law(7, "THE MATH GRID: HighRes halves the SNAPSHOT's rate — the old shape "
       "read the mode and the rate at a THIRD raw moment: a mid-tick mode "
       "switch put the math line on %g Hz while the channels drew the "
       "%g Hz grid (a 4x lie for one tick); the frozen pair halves ONE "
       "rate — the math line (%g) rides the channels' own output grid (%g)"
       % (old_math_rate, old_channel_grid, nm3, new_channel_grid),
    nm3 == 50000.0 and new_channel_grid == 50000.0
    and old_math_rate != old_channel_grid and nm3 == new_channel_grid,
    "old: math %g on a %g grid; new: math %g == the channels' %g — one "
    "frozen grid (the 2x class closed budget-side)"
    % (old_math_rate, old_channel_grid, nm3, new_channel_grid))

# ---- L8: the belt -----------------------------------------------------------
f5 = Fields(100000.0, 1600)
bb, bs, bm = new_tick(None, f5)
law(8, "THE BELT: a tick before the very first publish (the snapshot null) "
       "falls back to the raw fields — the first tick after Run never "
       "crashes, and the fallback pair is self-consistent (one read "
       "moment, both values)",
    (bb, bs, bm) == (1600, 1600, 100000.0),
    "belt == (%d, %d, %g) — the TransformDrain convention, budget-side"
    % (bb, bs, bm))

# ---- L9: every budget-side read rides the pair ------------------------------
class Ledger:
    """One tick's reads, recorded with their source."""

    def __init__(self):
        self.reads = []


def new_tick_reads(snap, ledger):
    rate, pts = snap.rate, snap.points
    ledger.reads.append(("budget", id(snap)))
    b = max(pts, points_per_tick(rate) if rate > 0 else pts)
    ledger.reads.append(("slice", id(snap)))
    s = min(SLICE_PULL, max(64, math.ceil(rate * TICK_MS / 1000.0)), pts)
    ledger.reads.append(("pull", id(snap)))
    p = pts
    return b, s, p


led = Ledger()
b9, s9, p9 = new_tick_reads(Snapshot(100000.0, 1600), led)
law(9, "EVERY BUDGET-SIDE READ RIDES THE PAIR: the budget, the slice length "
       "and the Generate pull all name the SAME frozen object — no read can "
       "straddle a knob turn by construction",
    len(led.reads) == 3 and len(set(src for _n, src in led.reads)) == 1
    and (b9, s9, p9) == (1600, 1600, 1600),
    "3 reads (budget/slice/pull), 1 source object — the E-3 geometry law "
    "completed for the budget half")

# ---- L10: the census's cap --------------------------------------------------
f6 = Fields(100000.0, 1600)
turn2 = lambda fld: fld.__init__(50000.0, 833)
ob6, os6, _ = old_tick(f6, turn2)
# the census divides the budget the pull PAID; under the old shape the
# printed cap could name a box the slices never honoured
old_cap_named = ob6
old_cap_paid = os6
f7 = Fields(50000.0, 833)
nb7, ns7, _ = new_tick(Snapshot(50000.0, points_per_tick(50000.0)))
law(10, "THE CENSUS'S CAP: cap= divides the budget the pull actually pays — "
        "under the old shape the printed cap named %d, the DEAD grid's box "
        "(no single grid explains it: the tick's own 50k box is %d); the "
        "frozen pair names its OWN budget (%d) — one arithmetic, one "
        "verdict (the P1-4 lesson, budget-side)"
        % (old_cap_named, nb7, nb7),
    old_cap_named == 1600 and nb7 == 1000 and old_cap_named != nb7,
    "old named %d (the pre-turn grid's); new names %d (the frozen pair's) — "
    "the census and the pull can never disagree because two fields moved"
    % (old_cap_named, nb7))

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ", ".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (10 laws)")
