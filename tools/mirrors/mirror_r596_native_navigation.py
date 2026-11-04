#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R596 — the mirror behind the engine battery's SECOND area: navigation.

R595 covered the projection spine (what becomes pixels). This covers
what the user's hands do to it: zoom and pan. In a scope that is where
the felt bugs live — a zoom that drifts off its anchor, a pan that
changes the span, a wheel that escapes the record.

The law is read from the shipped source (NativeGestureMath.cs,
NativeViewport.cs), not from memory:

  Bounds(fitMin, fitMax)  -> the browsable domain is fit +/- 2*span,
                             clamped to the +/-1e9 lab limit.
  AxisPan(a, b, ...)      -> slide, clamped into [low, high]; the span
                             is preserved unless the clamp bites.
  AxisZoom(a, b, ...)     -> span *= factor, floored at
                             max(1e-9, fitSpan/10000) and ceilinged at
                             the whole domain; the data coordinate under
                             anchorFraction stays put unless clamped.

The same 64-bit LCG as R595, so the C# battery can assert these exact
totals instead of merely agreeing with itself.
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


MASK64 = (1 << 64) - 1


class Lcg(object):
    def __init__(self, seed):
        self.s = seed & MASK64

    def next_u64(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) & MASK64
        return self.s

    def next_double(self):
        return (self.next_u64() >> 11) * (1.0 / 9007199254740992.0)

    def next_int(self, lo, hi):
        return lo + int(self.next_double() * (hi - lo))


LIMIT = 1000000000.0
MIN_SPAN = 0.000000001


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


def is_bounded(v):
    return is_finite(v) and -LIMIT <= v <= LIMIT


def bounds(fit_min, fit_max):
    if not is_bounded(fit_min) or not is_bounded(fit_max) \
            or fit_max - fit_min < MIN_SPAN:
        return None
    span = fit_max - fit_min
    lo = max(-LIMIT, fit_min - 2.0 * span)
    hi = min(LIMIT, fit_max + 2.0 * span)
    if not is_bounded(lo) or not is_bounded(hi) or hi - lo < MIN_SPAN:
        return None
    return lo, hi


def axis_pan(a, b, low, high, shift):
    if not is_finite(shift) or a < low or b > high or b <= a:
        return None
    if shift == 0.0:
        return a, b
    span = b - a
    na = max(low, min(high - span, a + shift))
    nb = min(high, na + span)
    if not is_bounded(na) or not is_bounded(nb) or nb - na < MIN_SPAN:
        return None
    return na, nb


def axis_zoom(a, b, fit_span, low, high, anchor_fraction, factor):
    if not is_finite(anchor_fraction) or anchor_fraction < 0.0 or anchor_fraction > 1.0 \
            or not is_finite(factor) or factor <= 0.0 or a < low or b > high or b <= a:
        return None
    if factor == 1.0:
        return a, b
    original = b - a
    min_span = max(MIN_SPAN, fit_span / 10000.0)
    span = original * factor
    if not is_finite(span):
        span = high - low
    span = max(min_span, min(high - low, span))
    anchor = a + anchor_fraction * original
    na = max(low, min(high - span, anchor - anchor_fraction * span))
    nb = min(high, na + span)
    if not is_bounded(na) or not is_bounded(nb) or nb - na < MIN_SPAN:
        return None
    return na, nb


print("=" * 70)
print("R596 — the engine's navigation law (zoom and pan)")
print("=" * 70)

# -------------------------------------------------------------------- L1
b = bounds(0.0, 10.0)
check("L1 the browsable domain is the fit widened by 2x its span on each side",
      b == (-20.0, 30.0), str(b))
check("L1b the domain clamps to the lab limit instead of overflowing it",
      bounds(-LIMIT, LIMIT) == (-LIMIT, LIMIT)
      and bounds(-4e8, 4e8) == (-LIMIT, LIMIT),
      str(bounds(-4e8, 4e8)))
check("L1c a fit thinner than MinimumSpan has no domain at all",
      bounds(1.0, 1.0) is None and bounds(0.0, 1e-10) is None
      and bounds(float("nan"), 1.0) is None and bounds(0.0, float("inf")) is None)

# -------------------------------------------------------------------- L2
low, high = bounds(0.0, 10.0)
rng = Lcg(0x5234393620504E41)
span_violations = 0
range_violations = 0
clamped = 0
moved = 0
trials = 0
for _ in range(600):
    a = low + rng.next_double() * (high - low)
    width = 0.001 + rng.next_double() * (high - low) * 0.5
    bb = a + width
    if bb > high:
        continue
    shift = (rng.next_double() - 0.5) * (high - low)
    out = axis_pan(a, bb, low, high, shift)
    trials += 1
    if out is None:
        continue
    na, nb = out
    if na < low - 1e-12 or nb > high + 1e-12:
        range_violations += 1
    # the span survives unless the clamp bit
    if abs((nb - na) - (bb - a)) > 1e-9:
        if na > low + 1e-12 and nb < high - 1e-12:
            span_violations += 1
        else:
            clamped += 1
    if na != a:
        moved += 1
check("L2 a pan never leaves the domain and never changes the span "
      "unless the clamp bites",
      range_violations == 0 and span_violations == 0,
      "range=%d span=%d" % (range_violations, span_violations))
print("      GOLDEN pan trials=%d moved=%d clamped=%d"
      % (trials, moved, clamped))

# -------------------------------------------------------------------- L3
check("L3 a huge pan parks exactly against the far wall, span intact",
      axis_pan(0.0, 4.0, low, high, 1e6) == (26.0, 30.0)
      and axis_pan(0.0, 4.0, low, high, -1e6) == (-20.0, -16.0))
check("L3b a zero shift is a legal no-op, not a refusal",
      axis_pan(0.0, 4.0, low, high, 0.0) == (0.0, 4.0))
check("L3c a pan is refused when the window is already outside the domain "
      "or inverted",
      axis_pan(-30.0, 4.0, low, high, 1.0) is None
      and axis_pan(0.0, 40.0, low, high, 1.0) is None
      and axis_pan(4.0, 4.0, low, high, 1.0) is None
      and axis_pan(0.0, 4.0, low, high, float("nan")) is None)

# -------------------------------------------------------------------- L4
rng2 = Lcg(0x5A4F4F4D5F414E43)
anchor_drift = 0
zoom_trials = 0
zoom_clamped = 0
for _ in range(600):
    a = low + rng2.next_double() * (high - low) * 0.5
    width = 0.01 + rng2.next_double() * 10.0
    bb = a + width
    if bb > high:
        continue
    frac = rng2.next_double()
    factor = 0.05 + rng2.next_double() * 4.0
    out = axis_zoom(a, bb, 10.0, low, high, frac, factor)
    zoom_trials += 1
    if out is None:
        continue
    na, nb = out
    # unclamped => the data point under the anchor must not move
    if na > low + 1e-9 and nb < high - 1e-9 \
            and abs((nb - na) - width * factor) < 1e-9:
        before = a + frac * width
        after = na + frac * (nb - na)
        if abs(before - after) > 1e-9:
            anchor_drift += 1
    else:
        zoom_clamped += 1
check("L4 zoom holds its anchor: the data coordinate under the cursor "
      "does not move when nothing clamps",
      anchor_drift == 0, "drift=%d" % anchor_drift)
print("      GOLDEN zoom trials=%d clamped=%d" % (zoom_trials, zoom_clamped))

# -------------------------------------------------------------------- L5
# the floor is fitSpan/10000, not MinimumSpan, whenever that is larger
z = axis_zoom(0.0, 10.0, 10.0, low, high, 0.5, 1e-9)
check("L5 zooming in forever stops at fitSpan/10000, not at 1e-9",
      z is not None and abs((z[1] - z[0]) - 0.001) < 1e-15,
      str(None if z is None else z[1] - z[0]))
z2 = axis_zoom(0.0, 10.0, 10.0, low, high, 0.5, 1e9)
check("L5b zooming out forever stops at the whole domain",
      z2 is not None and abs((z2[1] - z2[0]) - (high - low)) < 1e-9
      and abs(z2[0] - low) < 1e-9,
      str(None if z2 is None else z2[1] - z2[0]))

# -------------------------------------------------------------------- L6
start = (2.0, 6.0)
mid = axis_zoom(start[0], start[1], 10.0, low, high, 0.25, 0.5)
back = axis_zoom(mid[0], mid[1], 10.0, low, high, 0.25, 2.0)
check("L6 zoom in then out by the reciprocal returns to where it began",
      abs(back[0] - start[0]) < 1e-12 and abs(back[1] - start[1]) < 1e-12,
      str(back))

# -------------------------------------------------------------------- L7
check("L7 zoom refuses a bad anchor, a bad factor and a bad window",
      axis_zoom(0.0, 4.0, 10.0, low, high, -0.1, 2.0) is None
      and axis_zoom(0.0, 4.0, 10.0, low, high, 1.1, 2.0) is None
      and axis_zoom(0.0, 4.0, 10.0, low, high, float("nan"), 2.0) is None
      and axis_zoom(0.0, 4.0, 10.0, low, high, 0.5, 0.0) is None
      and axis_zoom(0.0, 4.0, 10.0, low, high, 0.5, -1.0) is None
      and axis_zoom(0.0, 4.0, 10.0, low, high, 0.5, float("inf")) is None
      and axis_zoom(4.0, 4.0, 10.0, low, high, 0.5, 2.0) is None)
check("L7b a factor of exactly 1 is a legal no-op",
      axis_zoom(1.0, 5.0, 10.0, low, high, 0.5, 1.0) == (1.0, 5.0))
check("L7c the anchor's two extremes are both legal",
      axis_zoom(0.0, 4.0, 10.0, low, high, 0.0, 0.5) == (0.0, 2.0)
      and axis_zoom(0.0, 4.0, 10.0, low, high, 1.0, 0.5) == (2.0, 4.0))

print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), N[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % N[0])
raise SystemExit(0)
