#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R602 — the engine battery's SEVENTH area: snapping a cursor to an edge.

R595 projection spine, R596 navigation, R597 ticks, R598 the LA lanes,
R599 XY, R600 the spectrum display path. This is NativeDigitalEdges:
the lookup behind "drag the cursor and it clicks onto the transition".

It is the most dangerous helper in the engine, because its output is
read as a MEASUREMENT. A cursor that lands on a transition tells the
operator "the edge is HERE", and every timing number they then write
down inherits that claim. So the file carries three contracts, not one,
and the third exists purely to refuse.

THE LAW, read from NativeDigitalEdges.cs:

  An edge is an ACTUAL 0/1 change between two adjacent supplied
  samples. Equal neighbours are not an edge. A sample marked
  BreakBefore is not an edge. A non-finite neighbour is not an edge --
  a gap is unknown, and unknown is never a transition.

  The edge is reported at the LATER sample's time, so the earliest
  edge a lane can report is its SECOND sample. Index 0 has no
  predecessor and can never be an edge.

  maxDistance is INCLUSIVE and may be zero. On a TIE the EARLIER
  sample time wins.

  The viewport overload admits only edges inside the inclusive visible
  interval. An edge one step outside it is not a visible edge, however
  close the cursor is.

  TryNearestCovered adds the honest refusal. It first demands that the
  cursor's OWN interval be known -- if the segment bracketing the
  cursor carries a break or a non-finite end, nothing is snapped at
  all. It then walks outward only through known segments, and the
  nearest edge beyond a break is UNREACHABLE even though the plain
  lookup would happily return it.

WHAT IS CROSS-CHECKED, NOT JUST RESTATED:

  TryNearestCore is not a scan; it binary-searches for its first
  candidate and breaks out early. Both shortcuts are opportunities to
  be wrong. This mirror therefore carries an INDEPENDENT exhaustive
  reference (naive_nearest) and an INDEPENDENT definition of the
  covered window (reference_covered) that expands through the whole
  known run with no radius shortcut, and sweeps both against the real
  algorithm.
"""
import math

FAIL = []
N = [0]


def check(name, ok, detail=""):
    N[0] += 1
    if ok:
        print("PASS  " + name)
    else:
        FAIL.append(name)
        print("FAIL  " + name + ("   " + detail if detail else ""))


INF = float("inf")
NAN = float("nan")
COORDINATE_LIMIT = 1000000000.0
MINIMUM_SPAN = 0.000000001
MAX_SAMPLES = 8192

ANALOG = "Analog"
DIGITAL_STEP = "DigitalStep"


def is_finite(value):
    return not math.isnan(value) and not math.isinf(value)


def is_bounded(value):
    return is_finite(value) and -COORDINATE_LIMIT <= value <= COORDINATE_LIMIT


class Refused(Exception):
    pass


class Trace(object):
    """Mirror of NativeTrace's constructor contract."""

    def __init__(self, x, y, break_before, mode):
        if x is None or y is None:
            raise Refused("null array")
        if len(x) != len(y) or len(x) < 2 or len(x) > MAX_SAMPLES:
            raise Refused("Trace requires 2..8192 paired samples.")
        if break_before is not None and len(break_before) != len(x):
            raise Refused("Break markers must match the sample count.")
        if mode not in (ANALOG, DIGITAL_STEP):
            raise Refused("mode")
        self.x = list(x)
        self.y = list(y)
        self.bb = [False] * len(x) if break_before is None else list(break_before)
        self.mode = mode
        for i in range(len(self.x)):
            if not is_bounded(self.x[i]) or (i > 0 and self.x[i] <= self.x[i - 1]):
                raise Refused("X must be finite, bounded and strictly increasing.")
            if is_finite(self.y[i]):
                if not is_bounded(self.y[i]):
                    raise Refused("Finite Y exceeds the lab limit.")
                if mode == DIGITAL_STEP and self.y[i] != 0.0 and self.y[i] != 1.0:
                    raise Refused("Digital values must be 0, 1 or a non-finite gap.")
        if self.x[-1] - self.x[0] < MINIMUM_SPAN:
            raise Refused("Trace X span is too small for the lab.")

    @property
    def count(self):
        return len(self.x)


# ---------------------------------------------------------------- the real
def known_segment(tr, left):
    return (left >= 0 and left + 1 < tr.count and not tr.bb[left + 1]
            and is_finite(tr.y[left]) and is_finite(tr.y[left + 1]))


def try_nearest_core(tr, time, max_distance, visible_min, visible_max):
    """Exact mirror of NativeDigitalEdges.TryNearestCore. Returns edge or None."""
    if (tr is None or tr.mode != DIGITAL_STEP or not is_finite(time)
            or not is_finite(max_distance) or max_distance < 0.0):
        return None
    lo, hi = 1, tr.count
    while lo < hi:
        mid = lo + (hi - lo) // 2
        x = tr.x[mid]
        if x < visible_min or (x < time and abs(x - time) > max_distance):
            lo = mid + 1
        else:
            hi = mid
    best = max_distance
    found = False
    edge = NAN
    for i in range(lo, tr.count):
        x = tr.x[i]
        distance = abs(x - time)
        if x > visible_max or (x > time and distance > best):
            break
        a, b = tr.y[i - 1], tr.y[i]
        if tr.bb[i] or not is_finite(a) or not is_finite(b) or a == b:
            continue
        if distance <= best and ((not found) or distance < best):
            found = True
            best = distance
            edge = x
    return edge if found else None


def try_nearest(tr, time, max_distance):
    """The three-argument overload: no viewport at all."""
    return try_nearest_core(tr, time, max_distance, -INF, INF)


def try_nearest_view(tr, time, max_distance, visible_min, visible_max):
    if (not is_finite(visible_min) or not is_finite(visible_max)
            or visible_max < visible_min):
        return None
    return try_nearest_core(tr, time, max_distance, visible_min, visible_max)


def try_nearest_covered(tr, time, max_distance, visible_min, visible_max):
    """Exact mirror of TryNearestCovered."""
    if (tr is None or tr.mode != DIGITAL_STEP
            or not is_finite(time) or not is_finite(max_distance) or max_distance < 0.0
            or not is_finite(visible_min) or not is_finite(visible_max)
            or visible_max < visible_min
            or time < visible_min or time > visible_max
            or time < tr.x[0] or time > tr.x[tr.count - 1]):
        return None
    lo, hi = 0, tr.count
    while lo < hi:
        mid = lo + (hi - lo) // 2
        if tr.x[mid] <= time:
            lo = mid + 1
        else:
            hi = mid
    left = lo - 1
    right = left
    if not is_finite(tr.y[left]):
        return None
    if tr.x[left] != time:
        if not known_segment(tr, left):
            return None
        right += 1
    while left > 0 and time - tr.x[left] <= max_distance and known_segment(tr, left - 1):
        left -= 1
    while (right + 1 < tr.count and tr.x[right] - time <= max_distance
           and known_segment(tr, right)):
        right += 1
    covered_min = max(visible_min, tr.x[left])
    covered_max = min(visible_max, tr.x[right])
    return try_nearest_core(tr, time, max_distance, covered_min, covered_max)


# -------------------------------------------------- independent references
def naive_nearest(tr, time, max_distance, visible_min, visible_max):
    """Exhaustive reference: no binary search, no early break.

    Collect every real edge inside the inclusive visible window and within
    the radius, then take the minimum distance, earliest time winning ties.
    """
    if (tr is None or tr.mode != DIGITAL_STEP or not is_finite(time)
            or not is_finite(max_distance) or max_distance < 0.0):
        return None
    best_edge = None
    best_distance = None
    for i in range(1, tr.count):
        x = tr.x[i]
        if x < visible_min or x > visible_max:
            continue
        a, b = tr.y[i - 1], tr.y[i]
        if tr.bb[i] or not is_finite(a) or not is_finite(b) or a == b:
            continue
        distance = abs(x - time)
        if distance > max_distance:
            continue
        if best_distance is None or distance < best_distance:
            best_distance = distance
            best_edge = x
    return best_edge


def reference_covered(tr, time, max_distance, visible_min, visible_max):
    """Independent definition of the covered lookup.

    The covered window is the MAXIMAL run of consecutive known segments
    containing the cursor -- expanded with no radius shortcut at all,
    unlike the shipped loops. Radius filtering is then left entirely to
    the exhaustive scan. If the shipped early stop were ever tighter than
    the radius it claims to respect, this reference would disagree.
    """
    if (tr is None or tr.mode != DIGITAL_STEP
            or not is_finite(time) or not is_finite(max_distance) or max_distance < 0.0
            or not is_finite(visible_min) or not is_finite(visible_max)
            or visible_max < visible_min
            or time < visible_min or time > visible_max
            or time < tr.x[0] or time > tr.x[tr.count - 1]):
        return None
    left = 0
    for i in range(tr.count):
        if tr.x[i] <= time:
            left = i
        else:
            break
    right = left
    if not is_finite(tr.y[left]):
        return None
    if tr.x[left] != time:
        if not known_segment(tr, left):
            return None
        right = left + 1
    while left > 0 and known_segment(tr, left - 1):
        left -= 1
    while right + 1 < tr.count and known_segment(tr, right):
        right += 1
    return naive_nearest(tr, time, max_distance,
                         max(visible_min, tr.x[left]),
                         min(visible_max, tr.x[right]))


# ------------------------------------------------------------------- LCG
class Lcg(object):
    """The battery's shared generator (same constants as R595..R600)."""

    def __init__(self, seed):
        self.state = seed & 0xFFFFFFFFFFFFFFFF

    def next_double(self):
        self.state = (self.state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
        return (self.state >> 11) * (1.0 / 9007199254740992.0)

    def next_int(self, lo, hi):
        return lo + int(self.next_double() * (hi - lo))


def refused(thunk):
    try:
        thunk()
        return False
    except Refused:
        return True


# =================================================================== fixtures
# A uniform lane: twenty samples one unit apart, two samples per level.
# y = [0,0,1,1,0,0,1,1,...] so a real edge lands on every even index >= 2.
UNIFORM_X = [float(i) for i in range(20)]
UNIFORM_Y = [float((i // 2) % 2) for i in range(20)]
lane = Trace(UNIFORM_X, UNIFORM_Y, None, DIGITAL_STEP)
UNIFORM_EDGES = [float(i) for i in range(2, 20, 2)]

# A deliberately NON-uniform lane. Even spacing makes every break look
# symmetric and hides the difference between the plain and the covered
# lookup; uneven spacing is what exposes it.
GAPPY_X = [0.0, 10.0, 20.0, 30.0, 40.0, 41.0, 50.0, 60.0]
GAPPY_Y = [0.0, 0.0, 1.0, 1.0, 0.0, 0.0, 1.0, 1.0]
GAPPY_BB = [False, False, False, False, False, True, False, False]
gappy = Trace(GAPPY_X, GAPPY_Y, GAPPY_BB, DIGITAL_STEP)

print("=" * 70)
print("R602 — NativeDigitalEdges: a cursor must not snap across a break")
print("=" * 70)

# -------------------------------------------------------------------- L1
check("L1a the trace contract: digital levels are 0, 1 or a non-finite gap",
      refused(lambda: Trace([0.0, 1.0], [0.0, 0.5], None, DIGITAL_STEP))
      and Trace([0.0, 1.0], [0.0, NAN], None, DIGITAL_STEP).count == 2
      and Trace([0.0, 1.0], [0.0, INF], None, DIGITAL_STEP).count == 2)

check("L1b the lookup refuses a null trace, an ANALOG trace and a bad radius",
      try_nearest(None, 0.0, 1.0) is None
      and try_nearest(Trace(UNIFORM_X, UNIFORM_Y, None, ANALOG), 3.0, 5.0) is None
      and try_nearest(lane, NAN, 5.0) is None
      and try_nearest(lane, 3.0, NAN) is None
      and try_nearest(lane, 3.0, -0.000001) is None)

check("L1c a radius of exactly ZERO is legal and lands only on the edge itself",
      try_nearest(lane, 2.0, 0.0) == 2.0
      and try_nearest(lane, 2.000001, 0.0) is None)

# -------------------------------------------------------------------- L2
check("L2 an edge is reported at the LATER sample of the changing pair",
      try_nearest(lane, 2.0, 0.0) == 2.0
      and lane.y[1] == 0.0 and lane.y[2] == 1.0)

first = Trace([0.0, 1.0, 2.0, 3.0], [0.0, 1.0, 1.0, 1.0], None, DIGITAL_STEP)
check("L2b index 0 has no predecessor, so the EARLIEST edge a lane can "
      "report is its SECOND sample",
      try_nearest(first, 0.0, 10.0) == 1.0
      and naive_nearest(first, 0.0, 10.0, -INF, INF) == 1.0)

# -------------------------------------------------------------------- L3
flat = Trace(UNIFORM_X, [0.0] * 20, None, DIGITAL_STEP)
check("L3 equal neighbours are NOT an edge: a lane that never changes has "
      "nothing to snap to, at any radius",
      try_nearest(flat, 9.0, 1000000.0) is None)

# -------------------------------------------------------------------- L4
broken = Trace(UNIFORM_X, UNIFORM_Y, [i == 4 for i in range(20)], DIGITAL_STEP)
check("L4 a sample marked BreakBefore is never an edge, even though the "
      "levels either side really do differ",
      lane.y[3] != lane.y[4]
      and try_nearest(lane, 4.0, 0.0) == 4.0
      and try_nearest(broken, 4.0, 0.0) is None
      and try_nearest(broken, 4.0, 2.0) == 2.0)

# -------------------------------------------------------------------- L5
holed_y = list(UNIFORM_Y)
holed_y[6] = NAN
holed = Trace(UNIFORM_X, holed_y, None, DIGITAL_STEP)
check("L5 a non-finite neighbour is never an edge: the gap at sample 6 "
      "erases the transition that was there",
      try_nearest(lane, 6.0, 0.5) == 6.0
      and try_nearest(holed, 6.0, 0.5) is None
      and try_nearest(holed, 6.0, 2.5) == 4.0)

# -------------------------------------------------------------------- L6
check("L6 on a TIE the EARLIER sample time wins",
      try_nearest(lane, 3.0, 2.0) == 2.0
      and abs(3.0 - 2.0) == abs(4.0 - 3.0))

# -------------------------------------------------------------------- L7
check("L7 maxDistance is INCLUSIVE at its exact boundary",
      try_nearest(lane, 3.0, 1.0) == 2.0
      and try_nearest(lane, 3.0, 0.9999999999) is None)

# -------------------------------------------------------------------- L8
check("L8a the viewport overload refuses a non-finite or inverted window, "
      "but a ZERO-WIDTH window is legal and still inclusive",
      try_nearest_view(lane, 3.0, 5.0, NAN, 10.0) is None
      and try_nearest_view(lane, 3.0, 5.0, 0.0, NAN) is None
      and try_nearest_view(lane, 3.0, 5.0, 10.0, 9.0) is None
      and try_nearest_view(lane, 3.0, 5.0, 4.0, 4.0) == 4.0)

check("L8b the visible window is INCLUSIVE at its lower bound",
      try_nearest_view(lane, 3.0, 5.0, 2.0, 19.0) == 2.0
      and try_nearest_view(lane, 3.0, 5.0, 2.0000001, 19.0) == 4.0)

check("L8c the visible window is INCLUSIVE at its upper bound",
      try_nearest_view(lane, 19.0, 5.0, 0.0, 18.0) == 18.0
      and try_nearest_view(lane, 19.0, 5.0, 0.0, 17.9) == 16.0)

check("L8d an edge just outside the window is not a visible edge, however "
      "near the cursor stands",
      try_nearest(lane, 10.1, 0.5) == 10.0
      and try_nearest_view(lane, 10.1, 0.5, 10.5, 19.0) is None)

# -------------------------------------------------------------------- L9
check("L9 the three-argument overload has NO viewport: it answers the same "
      "whatever is on screen",
      try_nearest(lane, 19.0, 5.0) == 18.0
      and try_nearest_core(lane, 19.0, 5.0, -INF, INF) == 18.0)

# ------------------------------------------------------------------- L10
check("L10a TryNearestCovered refuses a cursor outside the visible window",
      try_nearest_covered(lane, 3.0, 5.0, 4.0, 19.0) is None
      and try_nearest_covered(lane, 3.0, 5.0, 0.0, 2.0) is None
      and try_nearest_covered(lane, 3.0, 5.0, 0.0, 19.0) is not None)

check("L10b TryNearestCovered refuses a cursor outside the trace's own span",
      try_nearest_covered(lane, -0.5, 5.0, -10.0, 30.0) is None
      and try_nearest_covered(lane, 19.5, 5.0, -10.0, 30.0) is None
      and try_nearest_covered(lane, 19.0, 5.0, -10.0, 30.0) == 18.0)

nan_at_10 = list(UNIFORM_Y)
nan_at_10[10] = NAN
unknown_here = Trace(UNIFORM_X, nan_at_10, None, DIGITAL_STEP)
# The first draft of this law claimed the plain lookup answers 12.0 here,
# reasoning that the gap at sample 10 pushes the cursor onto the next
# transition. It does not. Killing sample 10 leaves edges at 8 and 12
# EQUIDISTANT from the cursor, and L6's tie rule hands it to the earlier
# one. Guessed goldens keep losing to the arithmetic; this is the tenth
# round in a row where the mirror refuted its own author.
check("L10c TryNearestCovered refuses when the cursor stands ON an unknown "
      "sample -- while the plain lookup happily answers 8.0, the nearer of "
      "the two edges the gap left equidistant",
      try_nearest_covered(unknown_here, 10.0, 5.0, 0.0, 19.0) is None
      and try_nearest(unknown_here, 10.0, 5.0) == 8.0
      and abs(8.0 - 10.0) == abs(12.0 - 10.0))

# ------------------------------------------------------------------- L11
check("L11 the cursor's OWN interval must be known first: a break inside "
      "the bracketing segment refuses the snap outright",
      try_nearest(gappy, 40.5, 15.0) == 40.0
      and try_nearest_covered(gappy, 40.5, 15.0, 0.0, 60.0) is None)

# ------------------------------------------------------------------- L12
check("L12 THE HEADLINE: the plain lookup snaps ACROSS a break to the "
      "nearest edge; the covered lookup cannot reach it and returns the "
      "nearer-in-its-own-run edge instead",
      try_nearest(gappy, 44.0, 15.0) == 40.0
      and try_nearest_covered(gappy, 44.0, 15.0, 0.0, 60.0) == 50.0,
      "plain=%s covered=%s" % (try_nearest(gappy, 44.0, 15.0),
                               try_nearest_covered(gappy, 44.0, 15.0, 0.0, 60.0)))

check("L12b and the covered answer is still bounded by the visible window",
      try_nearest_covered(gappy, 44.0, 15.0, 0.0, 45.0) is None)

# ------------------------------------------------------------------- L13
check("L13 a cursor exactly ON a sample skips the bracketing-segment "
      "demand, because there is no interval to be ignorant about",
      try_nearest_covered(gappy, 41.0, 15.0, 0.0, 60.0) == 50.0
      and try_nearest_covered(gappy, 40.0, 15.0, 0.0, 60.0) == 40.0)

# ============================================================ L14: sweeps
def random_lane(rng, n):
    x = [0.0]
    for _ in range(n - 1):
        x.append(x[-1] + 0.25 + rng.next_double() * 3.0)
    y = []
    level = 0.0
    for i in range(n):
        if rng.next_int(0, 100) < 8:
            y.append(NAN)
        else:
            if rng.next_int(0, 100) < 40:
                level = 1.0 - level
            y.append(level)
    bb = [rng.next_int(0, 100) < 6 for _ in range(n)]
    bb[0] = False
    return Trace(x, y, bb, DIGITAL_STEP)


rng = Lcg(0x4544474553525F36)
sweeps = 0
core_mismatch = 0
covered_mismatch = 0
covered_answers = 0
covered_refusals = 0
covered_nearer = 0
plain_beats_covered = 0

for _ in range(40):
    tr = random_lane(rng, 60)
    span = tr.x[-1] - tr.x[0]
    for _ in range(30):
        time = tr.x[0] + rng.next_double() * span
        max_distance = rng.next_double() * span * 0.3
        a = tr.x[0] + rng.next_double() * span
        b = tr.x[0] + rng.next_double() * span
        vmin, vmax = min(a, b), max(a, b)
        sweeps += 1

        if try_nearest_core(tr, time, max_distance, vmin, vmax) != \
                naive_nearest(tr, time, max_distance, vmin, vmax):
            core_mismatch += 1

        real = try_nearest_covered(tr, time, max_distance, vmin, vmax)
        ref = reference_covered(tr, time, max_distance, vmin, vmax)
        if real != ref:
            covered_mismatch += 1
        plain = try_nearest_view(tr, time, max_distance, vmin, vmax)
        if real is None:
            covered_refusals += 1
        else:
            covered_answers += 1
            # The covered window is a SUBSET of the visible one, so the
            # covered answer can only ever be the same edge or a farther
            # one. If it were ever nearer, the narrowing would have
            # produced a candidate the wider search could not see.
            if plain is None or abs(real - time) < abs(plain - time):
                covered_nearer += 1
            if plain is not None and abs(plain - time) < abs(real - time):
                plain_beats_covered += 1

check("L14a the binary search plus early break is EXACTLY an exhaustive "
      "scan: %d queries, %d disagreements" % (sweeps, core_mismatch),
      sweeps == 1200 and core_mismatch == 0,
      "sweeps=%d mismatch=%d" % (sweeps, core_mismatch))

check("L14b the shipped covered window equals an independent full-run "
      "expansion: %d queries, %d disagreements" % (sweeps, covered_mismatch),
      covered_mismatch == 0,
      "mismatch=%d" % covered_mismatch)

check("L14c the sweep actually exercised BOTH outcomes, so a mirror that "
      "always refused could not have passed it",
      covered_answers > 100 and covered_refusals > 100,
      "answers=%d refusals=%d" % (covered_answers, covered_refusals))

check("L14d the covered window is a SUBSET of the visible one, so the "
      "covered lookup can only refuse or fall back -- it may never invent "
      "an edge nearer than the plain lookup found: %d violations"
      % covered_nearer,
      covered_nearer == 0,
      "covered_nearer=%d" % covered_nearer)

check("L14e and the fall-back really happens, so L14d is not vacuous: the "
      "plain lookup was strictly nearer %d times" % plain_beats_covered,
      plain_beats_covered > 0,
      "plain_beats_covered=%d" % plain_beats_covered)

print("=" * 70)
print("sweep: %d queries | covered answered %d, refused %d"
      % (sweeps, covered_answers, covered_refusals))
print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), N[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % N[0])
raise SystemExit(0)
