#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R63 mirror — THE ACQUISITION-HONESTY ROUND (S3-06 + S3-08 + S3-09 +
S2-09). Written BEFORE any C# edit: the executable spec.

  S3-06   PeakDetect's pair sort parks NaN in the MAX slot ('a <= b'
          is false for NaN -> the else branch swaps b into min and
          NaN into max), and Envelope keeps a poisoned max for up to
          N acquisitions (every comparison with NaN is false). THE
          LAW: the file's own R19 doctrine, verbatim — a non-finite
          sample never enters a min or a max. One finite sample in a
          pair: the honest envelope of what was observed (x, x).
          None: the honest no-observation (NaN, NaN) — a gap, never
          a fabricated value. A poisoned seed re-seeds from the next
          finite pair (the Averager's own law, three classes up).
  S3-08   ScopeTapHub.Clear() reset everything EXCEPT
          _lastChunkLength — the previous run's triggered WINDOW size
          lingered until the new run's first feed (the FFT analyzer
          reads it to size its one-window analysis). Clear resets it
          to 0 now.
  S3-09   StreamDrain.PointsPerTick casts BEFORE capping: a perTick
          past int.MaxValue casts to int.MinValue and the FLOOR
          clamp answers 1000 points where the ceiling meant MAX —
          the drain starves on its own overflow. Cap BEFORE the cast
          (both the plain and the Debt twin).
  S2-09   SimulationBackend advanced its frame index by the REQUESTED
          length while ArbitrarySignal (finite, non-looping) returns
          SHORT chunks — the axis ran past the data and a synthetic
          hole opened (table 10, frame 4: indexes 0,4,8,12 with
          lengths 4,4,2,0 — the axis claims 12, only 10 exist). THE
          LAW: the lockstep law (EnfDevice's own) — the frame's
          length is the SHORTEST actual channel; the axis never
          advances past the data.
"""
import math

FAILS = []
NAN = float("nan")


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


def finite(x):
    return not (math.isnan(x) or math.isinf(x))


# =====================================================================
# PART 1 — S3-06: THE PAIR LAW (PeakDetect + Envelope)
# =====================================================================
def old_pair(a, b):
    """The old C# pair sort, verbatim: 'if (a <= b) min=a max=b else
    min=b max=a' — NaN fails the comparison and lands in MAX."""
    if a <= b:
        return a, b
    return b, a


def new_pair(a, b):
    """R63: the R19 doctrine for pairs — non-finite never enters a min
    or a max; one finite is the honest (x, x); none is (NaN, NaN)."""
    af, bf = finite(a), finite(b)
    if af and bf:
        return (a, b) if a < b else (b, a)
    if af:
        return a, a
    if bf:
        return b, b
    return NAN, NAN


# L1: the old poison, the new honesty.
law(1, "THE PAIR LAW: old (NaN, 5) -> (5, NaN) — NaN in the MAX slot; new "
       "(NaN, 5) -> (5, 5), (1, NaN) -> (1, 1), (NaN, NaN) -> (NaN, NaN)",
    old_pair(NAN, 5) == (5, NAN)
    and new_pair(NAN, 5) == (5, 5)
    and new_pair(1, NAN) == (1, 1)
    and all(math.isnan(v) for v in new_pair(NAN, NAN)),
    "the honest envelope of ONE observed sample is (x, x); of none, a gap")

# L2: finite data is BIT-IDENTICAL (the R232 goldens never move).
cases = [(0.0, 1.0), (1.0, 0.0), (-3.5, 2.25), (7.0, 7.0), (1e-9, -1e-9)]
law(2, "FINITE COMPATIBILITY: every finite pair sorts identically "
       "(the R232 peak-detect goldens are untouched)",
    all(old_pair(a, b) == new_pair(a, b) for a, b in cases),
    "5 adversarial pairs incl. equal values and mixed signs")

# L3: the OLD Envelope persistence — a poisoned max sits for N
# acquisitions (every comparison with NaN is false).
def old_env_trace(pairs_seq, n):
    """Model of the old Envelope: seed min/max per pair, then the
    comparison-based update. Returns the trace of pair-0's (min,max)."""
    trace = []
    mn = mx = None
    for k, (a, b) in enumerate(pairs_seq):
        if k == 0 or k >= n:
            mn = a if a < b else b
            mx = a if a < b else b
            mn, mx = old_pair(a, b)
        else:
            if a < mn:
                mn = a
            if b < mn:
                mn = b
            if a > mx:
                mx = a
            if b > mx:
                mx = b
        trace.append((mn, mx))
    return trace


old_trace = old_env_trace([(NAN, 4.0), (1.0, 5.0), (0.0, 6.0), (2.0, 3.0)], 512)
law(3, "ROOT the old Envelope: a NaN-seeded max stays NaN for N acquisitions "
       "(trace pair0: %s)" % [("%.1f" % v if finite(v) else "NaN") for v in old_trace[-1]],
    all(math.isnan(mx) for _, mx in old_trace),
    "S3-06: 'the NaN stays for up to N (<= 512) acquisitions' — the "
    "displayed envelope was a gap where data existed")

# L4: the NEW Envelope — seed, skip, re-seed (the R19 law verbatim).
def new_env_trace(pairs_seq, n):
    trace = []
    mn = mx = NAN
    seeded = False
    for k, (a, b) in enumerate(pairs_seq):
        fmin, fmax = new_pair(a, b)
        if not seeded or k >= n:
            mn, mx = fmin, fmax
            seeded = True
        elif math.isnan(fmin):
            pass                      # nothing observed — never happened
        elif math.isnan(mn) or math.isnan(mx):
            mn, mx = fmin, fmax       # the poisoned seed re-seeds (R19)
        else:
            if fmin < mn:
                mn = fmin
            if fmax > mx:
                mx = fmax
        trace.append((mn, mx))
    return trace


t = new_env_trace([(NAN, 4.0), (1.0, 5.0), (0.0, 6.0)], 512)
law(4, "THE NEW ENVELOPE: (NaN,4) seeds (4,4); (1,5) widens to (1,5); "
       "(0,6) widens to (0,6) — the NaN never entered",
    t[0] == (4.0, 4.0) and t[1] == (1.0, 5.0) and t[2] == (0.0, 6.0),
    "one finite sample IS an observation; the non-finite never happened")

t = new_env_trace([(NAN, NAN), (3.0, 7.0)], 512)
law(5, "THE RE-SEED: an all-NaN pair seeds the honest gap (NaN, NaN) and the "
       "next finite pair re-seeds (3, 7) — the Averager's own R19 law",
    all(math.isnan(v) for v in t[0]) and t[1] == (3.0, 7.0),
    "a poisoned seed is cured by the next observation, not by Reset")

# L6: finite Envelope compatibility (the seeded-cycle semantics unchanged).
t_old = old_env_trace([(1.0, 4.0), (0.0, 6.0), (2.0, 3.0)], 512)
t_new = new_env_trace([(1.0, 4.0), (0.0, 6.0), (2.0, 3.0)], 512)
law(6, "FINITE ENVELOPE COMPATIBILITY: (1,4)->(0,6)->(0,6) under both laws",
    t_old == t_new == [(1.0, 4.0), (0.0, 6.0), (0.0, 6.0)],
    "the min/max recursion for finite data is unchanged")

# =====================================================================
# PART 2 — S3-09: THE OVERFLOW (cap BEFORE the cast)
# =====================================================================
INT_MIN = -(2 ** 31)
INT_MAX = 2 ** 31 - 1
MIN_PPT = 1000
MAX_PPT = 200000
CATCH_UP = 3.0


def old_points_per_tick(rate, tick_ms):
    per_tick = rate * (tick_ms / 1000.0) * CATCH_UP
    budget = int(per_tick) if per_tick < INT_MAX else INT_MIN   # the C# (int) cast of an overflowing double
    budget = math.ceil(per_tick) if per_tick < INT_MAX else INT_MIN
    if budget < MIN_PPT:
        budget = MIN_PPT
    if budget > MAX_PPT:
        budget = MAX_PPT
    return int(budget)


def new_points_per_tick(rate, tick_ms):
    per_tick = rate * (tick_ms / 1000.0) * CATCH_UP
    budget = MAX_PPT if per_tick >= MAX_PPT else int(math.ceil(per_tick))   # cap BEFORE the cast
    if budget < MIN_PPT:
        budget = MIN_PPT
    return budget


law(7, "THE OVERFLOW: rate 1e12 Hz, tick 33 ms -> perTick 9.9e13; the OLD "
       "cast overflowed to int.MinValue and the FLOOR answered %d (the drain "
       "starves on its own overflow); the NEW cap-before-cast answers MAX %d"
    % (old_points_per_tick(1e12, 33.0), new_points_per_tick(1e12, 33.0)),
    old_points_per_tick(1e12, 33.0) == MIN_PPT
    and new_points_per_tick(1e12, 33.0) == MAX_PPT,
    "S3-09: '(int)Math.Ceiling(perTick)' with perTick > int.MaxValue goes "
    "negative and the Min clamp fires instead of the Max")

law(8, "THE LEGAL RANGE UNTOUCHED: 100 kS/s @33 ms -> 9900; 100 MS/s -> MAX; "
       "100 Hz -> the floor (the existing goldens never move)",
    new_points_per_tick(100000.0, 33.0) == 9900
    and new_points_per_tick(100000000.0, 33.0) == MAX_PPT
    and new_points_per_tick(100.0, 33.0) == MIN_PPT
    and old_points_per_tick(100000.0, 33.0) == 9900,
    "only the past-int.MaxValue domain changes — from the floor to the cap")

# =====================================================================
# PART 3 — S2-09: THE LOCKSTEP INDEX (the axis never passes the data)
# =====================================================================
TABLE = 10
FRAME = 4


def old_sim_index(extra_spins=2):
    """The old law: index += the REQUESTED length — even past depletion
    (the empty frames' axis RACES while delivering nothing)."""
    frames = []
    index = 0
    emitted = 0
    spins = 0
    while emitted < TABLE or spins < extra_spins:
        length = min(FRAME, max(0, TABLE - emitted))   # ArbitrarySignal's honest short/empty return
        frames.append((index, length))
        emitted += length
        index += FRAME          # the requested length, not the delivered one
        if emitted >= TABLE:
            spins += 1
    return frames


def new_sim_index(extra_spins=2):
    """R63: the lockstep law — the frame's length is the SHORTEST actual
    channel; the axis advances by exactly what was delivered."""
    frames = []
    index = 0
    emitted = 0
    spins = 0
    while emitted < TABLE or spins < extra_spins:
        length = min(FRAME, max(0, TABLE - emitted))
        frames.append((index, length))
        emitted += length
        index += length         # the delivered length (the lockstep law)
        if emitted >= TABLE:
            spins += 1
    return frames


old_frames = old_sim_index()
new_frames = new_sim_index()
law(9, "THE LOCKSTEP INDEX: a 10-sample table at 4/frame — the OLD frames "
       "run (0,4)(4,4)(8,2)(12,0): the axis claims 12, a synthetic hole at "
       "10..12 (and the empty frames keep RACING, one FRAME per spin); the "
       "NEW frames run (0,4)(4,4)(8,2)(10,0) — the axis is EXACTLY the "
       "delivered 10 and parks there",
    old_frames == [(0, 4), (4, 4), (8, 2), (12, 0)]
    and new_frames == [(0, 4), (4, 4), (8, 2), (10, 0)]
    and sum(l for _, l in new_frames) == 10,
    "EnfDevice's own law: the frame's length is the shortest actual "
    "channel — the axis never advances past the data")

# =====================================================================
# PART 4 — S3-08: THE STALE WINDOW (Clear resets it)
# =====================================================================
def make_hub_state():
    return {"ring": 12345, "written": 987, "gaps": 3, "lastChunkLength": 0}


def feed(state, chunk_len):
    state["ring"] += chunk_len
    state["written"] += chunk_len
    state["lastChunkLength"] = chunk_len


def old_clear(state):
    """The old Clear: everything EXCEPT _lastChunkLength (S3-08)."""
    state["ring"] = 0
    state["written"] = 0
    state["gaps"] = 0


def new_clear(state):
    """R63: the window dies with its run too."""
    state["ring"] = 0
    state["written"] = 0
    state["gaps"] = 0
    state["lastChunkLength"] = 0


hub_old = make_hub_state()
feed(hub_old, 400)
old_clear(hub_old)
hub_new = make_hub_state()
feed(hub_new, 400)
new_clear(hub_new)
law(10, "THE STALE WINDOW: after a 400-sample run, the OLD Clear left "
        "LastChunkLength at 400 (the FFT analyzer sized its one-window "
        "analysis on the PREVIOUS run until the new run's first feed); the "
        "NEW Clear reads 0 — a new run starts with NO window",
    hub_old["lastChunkLength"] == 400 and hub_old["ring"] == 0
    and hub_new["lastChunkLength"] == 0 and hub_new["ring"] == 0,
    "the ring, the written count and the gaps all died with the run — the "
    "window size is the same class of run state, not a fixture")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (10 laws)")
