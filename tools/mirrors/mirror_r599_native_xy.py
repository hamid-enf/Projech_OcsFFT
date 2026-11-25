#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R599 — the engine battery's FIFTH area: the XY plot.

R595 projection spine, R596 navigation, R597 ticks, R598 the LA lanes.
This is XY mode: Lissajous figures, I/Q constellations, transfer
curves. Its distinctive duty is one the time-domain path never has --
an XY plot must preserve its ASPECT RATIO, or a circle is drawn as an
ellipse and the instrument lies about the signal.

THE LAW, read from NativeXy.cs:

  NativeXyTrace accepts 1..8192 PAIRS (one pair is legal here, unlike
  the analog record which needs two), rejects a finite coordinate past
  the lab limit, and treats a non-finite member as "no pair".

  NativeXyProjection.Build emits a normalised point ONLY for a pair
  inside the viewport (bounds inclusive), keeping the ORIGINAL
  SampleIndex, and links consecutive pairs unless the index is 0, the
  break flag is set, or the previous pair was non-finite.

  NativeXyDensity bins those normalised points into a fixed 48 x 32
  grid with the top edge clamped into the last cell.

  NativeXyAspect.TryFit picks scale = min(width/XSpan, height/YSpan) --
  the SAME scale on both axes, which is the whole point -- and CENTRES
  the result in the available area. Nothing below 8 units is drawable.

  NativeXyHitTest measures distance in SCREEN units, caps the radius at
  64, and on a TIE retains the FIRST input sample.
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


LIMIT = 1000000000.0
MIN_SPAN = 1e-9
MAX_XY = 8192
COLUMNS, ROWS = 48, 32
MIN_PLOT = 8.0


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


def is_bounded(v):
    return is_finite(v) and -LIMIT <= v <= LIMIT


class Refused(Exception):
    pass


class XyTrace(object):
    def __init__(self, x, y, breaks=None):
        if x is None or y is None:
            raise Refused("null")
        if len(x) != len(y) or len(x) < 1 or len(x) > MAX_XY:
            raise Refused("XY requires 1..8192 paired values.")
        if breaks is not None and len(breaks) != len(x):
            raise Refused("XY break markers must match the pair count.")
        for i in range(len(x)):
            if (is_finite(x[i]) and not is_bounded(x[i])) \
                    or (is_finite(y[i]) and not is_bounded(y[i])):
                raise Refused("Finite XY coordinates exceed the lab limit.")
        self.x, self.y = list(x), list(y)
        self.breaks = [False] * len(x) if breaks is None else list(breaks)

    @property
    def count(self):
        return len(self.x)

    def has_pair(self, i):
        return is_finite(self.x[i]) and is_finite(self.y[i])


class View(object):
    def __init__(self, xmin, xmax, ymin, ymax):
        self.XMin, self.XMax, self.YMin, self.YMax = xmin, xmax, ymin, ymax

    @property
    def XSpan(self):
        return self.XMax - self.XMin

    @property
    def YSpan(self):
        return self.YMax - self.YMin

    @property
    def is_valid(self):
        return (is_bounded(self.XMin) and is_bounded(self.XMax)
                and is_bounded(self.YMin) and is_bounded(self.YMax)
                and self.XSpan >= MIN_SPAN and self.YSpan >= MIN_SPAN)


def xy_build(trace, view):
    """Points only -- the segment list needs NativeProjection.AddClipped,
    so this mirror pins segment COUNT only for traces wholly inside the
    viewport, where each linked pair contributes exactly one."""
    if trace is None:
        raise Refused("trace")
    if not view.is_valid:
        raise Refused("Invalid XY viewport.")
    points = []
    links = 0
    for i in range(trace.count):
        if not trace.has_pair(i):
            continue
        x, y = trace.x[i], trace.y[i]
        if view.XMin <= x <= view.XMax and view.YMin <= y <= view.YMax:
            points.append({"i": i,
                           "X": (x - view.XMin) / view.XSpan,
                           "Y": (y - view.YMin) / view.YSpan})
        if i == 0 or trace.breaks[i] or not trace.has_pair(i - 1):
            continue
        links += 1
    return {"points": points, "links": links}


def density(points):
    counts = {}
    occupied = maximum = 0
    for p in points:
        col = min(COLUMNS - 1, int(p["X"] * COLUMNS))
        row = min(ROWS - 1, int(p["Y"] * ROWS))
        k = (row, col)
        counts[k] = counts.get(k, 0) + 1
        if counts[k] == 1:
            occupied += 1
        if counts[k] > maximum:
            maximum = counts[k]
    return {"counts": counts, "visible": len(points),
            "occupied": occupied, "max": maximum}


def try_fit(view, width, height):
    if not view.is_valid or not is_finite(width) or not is_finite(height) \
            or width < MIN_PLOT or height < MIN_PLOT \
            or width > LIMIT or height > LIMIT:
        return None
    scale = min(width / view.XSpan, height / view.YSpan)
    w = min(width, view.XSpan * scale)
    h = min(height, view.YSpan * scale)
    if not is_finite(w) or not is_finite(h) or w < MIN_PLOT or h < MIN_PLOT:
        return None
    return {"Left": (width - w) / 2.0, "Top": (height - h) / 2.0,
            "Width": w, "Height": h}


def hit_test(points, x, y, width, height, radius):
    if not is_finite(x) or not is_finite(y) or x < 0 or x > 1 or y < 0 or y > 1 \
            or not is_finite(width) or not is_finite(height) or width <= 0 or height <= 0 \
            or width > LIMIT or height > LIMIT \
            or not is_finite(radius) or radius <= 0 or radius > 64:
        return None
    found = None
    best = radius * radius
    for p in points:
        dx = (p["X"] - x) * width
        dy = (p["Y"] - y) * height
        d = dx * dx + dy * dy
        if d <= best and (found is None or d < best):
            found, best = p, d
    return found


def refused(fn):
    try:
        fn()
        return False
    except Refused:
        return True


print("=" * 70)
print("R599 — the engine's XY law (where a circle must stay a circle)")
print("=" * 70)

# -------------------------------------------------------------------- L1
check("L1 XY accepts a SINGLE pair — unlike the analog record, which "
      "needs two; one dot is a legitimate constellation",
      XyTrace([0.5], [0.5]).count == 1)
check("L1b the constructor's refusals",
      refused(lambda: XyTrace(None, [1.0]))
      and refused(lambda: XyTrace([1.0], None))
      and refused(lambda: XyTrace([1.0, 2.0], [1.0]))
      and refused(lambda: XyTrace([], []))
      and refused(lambda: XyTrace([0.0] * (MAX_XY + 1), [0.0] * (MAX_XY + 1)))
      and refused(lambda: XyTrace([1.0, 2.0], [1.0, 2.0], [False]))
      and refused(lambda: XyTrace([2e9], [0.0]))
      and refused(lambda: XyTrace([0.0], [-2e9])))
check("L1c a non-finite member is NOT a refusal — it is 'no pair'",
      XyTrace([float("nan"), 1.0], [0.0, float("inf")]).count == 2)

# -------------------------------------------------------------------- L2
v = View(-1.0, 1.0, -1.0, 1.0)
t = XyTrace([-1.0, 0.0, 1.0], [-1.0, 0.0, 1.0])
g = xy_build(t, v)
check("L2 normalisation puts the viewport's min at 0, its centre at 0.5 "
      "and its max at 1, with both bounds INCLUSIVE",
      len(g["points"]) == 3
      and (g["points"][0]["X"], g["points"][0]["Y"]) == (0.0, 0.0)
      and (g["points"][1]["X"], g["points"][1]["Y"]) == (0.5, 0.5)
      and (g["points"][2]["X"], g["points"][2]["Y"]) == (1.0, 1.0),
      str([(p["X"], p["Y"]) for p in g["points"]]))

# -------------------------------------------------------------------- L3
t3 = XyTrace([0.0, float("nan"), 0.5, 0.25], [0.0, 0.5, float("nan"), 0.25])
g3 = xy_build(t3, v)
check("L3 a pair with a non-finite member yields NO point and the "
      "SampleIndex of the survivors is the ORIGINAL index, not a rank",
      [p["i"] for p in g3["points"]] == [0, 3],
      str([p["i"] for p in g3["points"]]))
check("L3b a non-finite pair also severs the line: the pair after a hole "
      "is not linked to the pair before it",
      g3["links"] == 0, str(g3["links"]))

# -------------------------------------------------------------------- L4
t4 = XyTrace([0.0, 0.2, 0.4, 0.6], [0.0, 0.2, 0.4, 0.6],
             [False, False, True, False])
g4 = xy_build(t4, v)
check("L4 an explicit break severs one link and only one — index 0 is "
      "never a link either, so four points give two",
      g4["links"] == 2 and len(g4["points"]) == 4, str(g4["links"]))

# -------------------------------------------------------------------- L5
t5 = XyTrace([0.0, 5.0, 0.5], [0.0, 5.0, 0.5])
g5 = xy_build(t5, v)
check("L5 a pair outside the viewport yields no POINT, yet it still "
      "links — the line may cross the screen even when its ends do not",
      [p["i"] for p in g5["points"]] == [0, 2] and g5["links"] == 2,
      "%s links=%d" % ([p["i"] for p in g5["points"]], g5["links"]))

# -------------------------------------------------------------------- L6
d = density(xy_build(XyTrace([-1.0, 1.0, 0.0], [-1.0, 1.0, 0.0]), v)["points"])
check("L6 density bins into a fixed 48 x 32 grid and CLAMPS the far edge "
      "into the last cell instead of overflowing it",
      d["counts"].get((0, 0)) == 1
      and d["counts"].get((ROWS - 1, COLUMNS - 1)) == 1
      and d["counts"].get((16, 24)) == 1
      and d["visible"] == 3 and d["occupied"] == 3 and d["max"] == 1,
      str(sorted(d["counts"].keys())))
same = density([{"X": 0.5, "Y": 0.5, "i": i} for i in range(7)])
check("L6b repeated hits stack in one cell: occupied stays 1, max counts",
      same["occupied"] == 1 and same["max"] == 7 and same["visible"] == 7)

# -------------------------------------------------------------------- L7
# THE law of an XY plot: one scale for both axes, then centre it.
fit = try_fit(View(-1.0, 1.0, -1.0, 1.0), 400.0, 200.0)
check("L7 a square viewport in a 400x200 area draws a 200x200 SQUARE, "
      "centred horizontally — the aspect is preserved, not stretched",
      fit == {"Left": 100.0, "Top": 0.0, "Width": 200.0, "Height": 200.0},
      str(fit))
fit2 = try_fit(View(0.0, 2.0, 0.0, 1.0), 400.0, 400.0)
check("L7b a 2:1 viewport in a square area draws 400x200, centred "
      "vertically",
      fit2 == {"Left": 0.0, "Top": 100.0, "Width": 400.0, "Height": 200.0},
      str(fit2))
check("L7c nothing below the 8-unit minimum is drawable, and a NaN area "
      "is refused",
      try_fit(v, 7.9, 100.0) is None and try_fit(v, 100.0, 7.9) is None
      and try_fit(v, float("nan"), 100.0) is None
      and try_fit(v, 2e9, 100.0) is None
      and try_fit(View(0.0, 0.0, 0.0, 1.0), 100.0, 100.0) is None)
check("L7d an extreme aspect is refused rather than drawn as a hairline",
      try_fit(View(0.0, 1e6, 0.0, 1.0), 100.0, 100.0) is None)

# -------------------------------------------------------------------- L8
pts = xy_build(XyTrace([-1.0, 0.0, 1.0, 0.0], [-1.0, 0.0, 1.0, 0.0]), v)["points"]
hit = hit_test(pts, 0.5, 0.5, 100.0, 100.0, 10.0)
check("L8 the hit test finds the nearest ORIGINAL pair, and on a TIE it "
      "retains the FIRST input sample (index 1, not the identical 3)",
      hit is not None and hit["i"] == 1, str(None if hit is None else hit["i"]))
# The first draft queried (0.5, 0.5), which IS one of the points, so the
# distance was 0 at every scale and the law could not be seen. The mirror
# failed it. Query just OFF the point instead.
check("L8b distance is measured in SCREEN units, so the same data offset "
      "is reachable on a small plot and out of reach on a large one",
      hit_test(pts, 0.55, 0.55, 10.0, 10.0, 6.0) is not None
      and hit_test(pts, 0.55, 0.55, 1000.0, 1000.0, 6.0) is None,
      "small=%s large=%s" % (hit_test(pts, 0.55, 0.55, 10.0, 10.0, 6.0) is not None,
                             hit_test(pts, 0.55, 0.55, 1000.0, 1000.0, 6.0) is not None))
check("L8c the hit test's refusals, including the 64-unit radius cap",
      hit_test(pts, -0.1, 0.5, 100.0, 100.0, 10.0) is None
      and hit_test(pts, 1.1, 0.5, 100.0, 100.0, 10.0) is None
      and hit_test(pts, 0.5, 0.5, 0.0, 100.0, 10.0) is None
      and hit_test(pts, 0.5, 0.5, 100.0, 100.0, 0.0) is None
      and hit_test(pts, 0.5, 0.5, 100.0, 100.0, 64.1) is None
      and hit_test(pts, float("nan"), 0.5, 100.0, 100.0, 10.0) is None
      and hit_test(pts, 0.5, 0.5, 100.0, 100.0, 64.0) is not None)

# -------------------------------------------------------------------- L9
check("L9 Build refuses a null trace and an invalid viewport",
      refused(lambda: xy_build(None, v))
      and refused(lambda: xy_build(t, View(0.0, 0.0, -1.0, 1.0))))

print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), N[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % N[0])
raise SystemExit(0)
