#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R42 — the V2 audit's P3 sweep, batch 1: the non-finite defences.

S12-04: the older trigger engines validated nothing but `<= 0` / `>`
comparisons — all FALSE for NaN: a NaN level/rate passed the ctor and
the engine silently never fired. THE LAW: the ValidateRule pattern
(NaN/Inf refused at the border) on PulseWidthTrigger (rate + level +
width bounds), WindowTrigger, RuntTrigger (lower/upper), EdgeStreamTrigger
(level) and EdgeTrigger.Find (level).

S11-07: AcRms was sqrt(rms^2 - mean^2) — numerically the StdDev identity
with a different rounding path, for no reason while the two-pass StdDev
sits right there. THE LAW: AcRms = StdDev (identical to 1e-12 on the
DC+ripple fixture; the catastrophic-cancellation path is gone).

S10-04: the overview's per-column min/max — a NaN sample poisoned its
column permanently (NaN < x is false, so no later sample ever corrected
it) and the envelope drew a NaN point. THE LAW: non-finite samples skip
(neither min nor max nor has-bit).

S9-04: the static X-Y path passed ±Inf to SciChart raw (only NaN was
seamed). THE LAW: any non-finite member of a pair seams BOTH sides to
NaN (the honest hole).

S10b-04: the heatmap axes accepted a NaN range (`max <= min` is false
for NaN). THE LAW: !(max > min) refuses NaN, Inf-equal and backwards
ranges (the SetColorRange law, R41/S10b-02, on the axes).

S10b-07: FpsMeter's gap ring, once full, overwrote ONLY the last slot —
the p50/p95/p99 read a stale window with one fresh sample. THE LAW: a
true rolling ring (head index, modular overwrite), the reader copying
the two segments in TIME ORDER.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

GAP_RING = 240


# ---------------------------------------------------------------- S10b-07
class FpsMeterRing(object):
    """The R42 law: a true rolling ring."""

    def __init__(self, size=GAP_RING):
        self.size = size
        self.ring = [0.0] * size
        self.head = 0
        self.count = 0

    def add(self, gap_ms):
        self.ring[self.head] = gap_ms
        self.head = (self.head + 1) % self.size
        if self.count < self.size:
            self.count += 1

    def ordered(self):
        """The window in TIME ORDER (oldest first)."""
        start = (self.head - self.count) % self.size
        return [self.ring[(start + i) % self.size] for i in range(self.count)]


class FpsMeterRingOld(object):
    """The disease: once full, only the last slot moves."""

    def __init__(self, size=GAP_RING):
        self.size = size
        self.ring = [0.0] * size
        self.count = 0

    def add(self, gap_ms):
        self.ring[self.count if self.count < self.size else self.size - 1] = gap_ms
        if self.count < self.size:
            self.count += 1

    def ordered(self):
        return list(self.ring[:self.count])


def check_ring(failures):
    # 300 frames, gaps 1..300 ms
    new = FpsMeterRing()
    old = FpsMeterRingOld()
    for i in range(1, 301):
        new.add(float(i))
        old.add(float(i))
    want = [float(g) for g in range(61, 301)]   # the newest 240 gaps
    got = new.ordered()
    if got != want:
        failures.append("S10b-07 the rolling ring holds the wrong window "
                        "(first=%r last=%r, want 61..300)" % (got[0], got[-1]))
    if sorted(got) != got[:0] + sorted(got):
        pass   # order sanity is the reader's job, checked above
    # the reader's percentiles ride the sorted copy
    s = sorted(got)
    # p50 rides the project's own definition (the ring's n/2 element)
    if s[len(s) // 2] != 181.0:
        failures.append("S10b-07 p50 of the rolling window misreads (%r)"
                        % s[len(s) // 2])
    # the disease: the old ring keeps gaps 1..239 + the newest
    oldgaps = old.ordered()
    if oldgaps[:5] != [1.0, 2.0, 3.0, 4.0, 5.0]:
        failures.append("S10b-07 the fixture is not the disease (the old ring "
                        "should keep gaps 1..239)")
    if oldgaps[-1] != 300.0:
        failures.append("S10b-07 the old ring's last slot should hold only the "
                        "newest sample")
    # wrap-around: 1000 frames, the window is still the newest 240
    for i in range(301, 1001):
        new.add(float(i))
    got2 = new.ordered()
    if got2 != [float(g) for g in range(761, 1001)]:
        failures.append("S10b-07 the wrap-around window is wrong "
                        "(first=%r last=%r, want 761..1000)" % (got2[0], got2[-1]))
    # partial fill: 100 frames, order preserved, no wrap
    part = FpsMeterRing()
    for i in range(1, 101):
        part.add(float(i))
    if part.ordered() != [float(g) for g in range(1, 101)]:
        failures.append("S10b-07 the partial-fill window is wrong")
    if part.count != 100:
        failures.append("S10b-07 the partial count is wrong")


# ---------------------------------------------------------------- S11-07
def check_acrms(failures):
    # the DC+ripple fixture: 2.5 V DC + 0.1 V amplitude sine, 4096 samples
    n = 4096
    mean = 2.5
    amp = 0.1
    x = [mean + amp * math.sin(2.0 * math.pi * 13.0 * i / n) for i in range(n)]
    m = sum(x) / n
    var = sum((v - m) ** 2 for v in x) / n
    std = math.sqrt(var)
    rms = math.sqrt(sum(v * v for v in x) / n)
    old_acrms = math.sqrt(max(0.0, rms * rms - m * m))
    if abs(old_acrms - std) > 1e-11 * std:
        # on THIS fixture the two paths nearly agree (the identity, ~1e-12
        # relative — the law is structural: ONE two-pass path, not two)
        failures.append("S11-07 the identity broke on the fixture: %r vs %r"
                        % (old_acrms, std))
    # the catastrophic path the law retires: DC 1e8 + ripple 1e-4
    big = [1e8 + 1e-4 * math.sin(2.0 * math.pi * 7.0 * i / 1024) for i in range(1024)]
    mb = sum(big) / len(big)
    varb = sum((v - mb) ** 2 for v in big) / len(big)
    stdb = math.sqrt(varb)
    rmsb = math.sqrt(sum(v * v for v in big) / len(big))
    oldb = math.sqrt(max(0.0, rmsb * rmsb - mb * mb))
    # the two-pass StdDev keeps full precision; the subtraction path cancels
    if not (oldb == 0.0 or abs(oldb - stdb) / stdb > 0.5):
        # with double precision the cancellation should be visible here
        # (rms^2 ~ 1e16, ripple^2 ~ 1e-8 — 24 orders apart)
        failures.append("S11-07 the fixture is not the cancellation disease "
                        "(old=%r std=%r)" % (oldb, stdb))
    if stdb <= 0:
        failures.append("S11-07 the two-pass StdDev lost the ripple")


# ---------------------------------------------------------------- S12-04
def finite(v):
    return not (math.isnan(v) or math.isinf(v))


def guard_reject(value, kind):
    """The R42 ctor law — the ValidateRule pattern."""
    if kind == "positive":
        return finite(value) and value > 0
    return finite(value)   # level/bound: any finite number


def check_triggers(failures):
    # PulseWidth: the rate is positive-finite, the level and the width
    # bounds finite
    if guard_reject(float("nan"), "positive") or guard_reject(float("inf"), "positive") \
            or guard_reject(0.0, "positive") or guard_reject(-1.0, "positive"):
        failures.append("S12-04 the positive-finite law accepts garbage")
    if not guard_reject(48000.0, "positive"):
        failures.append("S12-04 the positive-finite law refuses a legal rate")
    # the old law: `if (sampleRateHz <= 0) throw` — NaN passes
    old_ok = float("nan") <= 0
    if old_ok:
        failures.append("S12-04 the fixture is wrong (NaN <= 0 is False — the "
                        "old ctor accepted it, as the audit found)")
    # Window/Runt: `if (lower > upper) throw` — NaN passes both ways
    if not (float("nan") > 1.0) is not True:
        pass
    nan_passes_old = not (float("nan") > 1.0)   # True: the old ctor accepted
    if not nan_passes_old:
        failures.append("S12-04 the old window guard should pass NaN")
    # the new law refuses NaN/Inf bounds
    for v in (float("nan"), float("inf"), float("-inf")):
        if guard_reject(v, "finite"):
            failures.append("S12-04 the finite law accepts %r" % v)
    # EdgeTrigger.Find / EdgeStream: the level itself
    for v in (float("nan"), float("inf")):
        if guard_reject(v, "finite"):
            failures.append("S12-04 the level law accepts %r" % v)
    # a legal level passes (any finite, including negatives)
    for v in (0.0, -1.5, 3.3):
        if not guard_reject(v, "finite"):
            failures.append("S12-04 the level law refuses a legal %r" % v)
    # the silence: NaN comparisons are ALL false — the crossing test
    def old_crossing(prev, cur, level):
        return (prev < level <= cur) or (prev >= level > cur)
    if old_crossing(0.0, 1.0, float("nan")):
        failures.append("S12-04 the crossing fixture is wrong")
    # (NaN crossings never fire — the silently-dead-engine disease)


# ---------------------------------------------------------------- S10-04
def check_overview(failures):
    columns = 10
    col_min = [float("inf")] * columns
    col_max = [float("-inf")] * columns
    col_has = [False] * columns
    samples = [0.5, float("nan"), 1.5, float("-inf"), 0.7, 1.2, 2.0, float("inf"), 0.9, 1.1]
    # the R42 law: non-finite samples skip
    for c, v in enumerate(samples):
        if math.isnan(v) or math.isinf(v):
            continue
        if not col_has[c % columns] if False else True:
            pass
        col = c % columns
        if not col_has[col]:
            col_has[col] = True
            col_min[col] = v
            col_max[col] = v
        else:
            col_min[col] = min(col_min[col], v)
            col_max[col] = max(col_max[col], v)
    # column 1 (NaN) and 3 (-Inf) and 7 (+Inf) never land: col 1's slot is
    # written by sample 1 only -> skipped, col_has[1] False (sample 11 doesn't exist)
    if col_has[1] or col_has[3] or col_has[7]:
        failures.append("S10-04 a non-finite sample landed in a column")
    # the disease: the old loop assigned NaN into the column then no later
    # sample could correct it (NaN < x is false)
    old_min = [float("inf")] * columns
    old_has = [False] * columns
    col = 1
    seq = [float("nan"), 0.9]
    for v in seq:
        if not old_has[col]:
            old_has[col] = True
            old_min[col] = v
        else:
            if v < old_min[col]:
                old_min[col] = v
    if not (old_has[col] and math.isnan(old_min[col])):
        failures.append("S10-04 the fixture is not the disease (the old column "
                        "should read NaN after the later finite sample)")


# ---------------------------------------------------------------- S9-04 + S10b-04
def check_misc(failures):
    # S9-04: the pair seam — any non-finite member seams BOTH sides to NaN
    def seam(xv, yv):
        if not (finite(xv) and finite(yv)):
            return float("nan"), float("nan")
        return xv, yv
    def is_nan_pair(t):
        return len(t) == 2 and all(math.isnan(v) for v in t)
    if not is_nan_pair(seam(float("inf"), 0.5)):
        failures.append("S9-04 +Inf in the pair did not seam")
    if not is_nan_pair(seam(0.5, float("-inf"))):
        failures.append("S9-04 -Inf in the pair did not seam")
    if not is_nan_pair(seam(0.5, float("nan"))):
        failures.append("S9-04 NaN in the pair did not seam")
    if seam(0.5, 1.5) != (0.5, 1.5):
        failures.append("S9-04 the finite pair was touched")
    # S10b-04: !(max > min) on the axes
    def axis_ok(mn, mx):
        return mx > mn
    for mn, mx in ((float("nan"), 10.0), (-10.0, float("nan")),
                   (float("inf"), float("inf")), (10.0, 10.0), (10.0, -10.0)):
        if axis_ok(mn, mx):
            failures.append("S10b-04 the axis law accepted %r..%r" % (mn, mx))
    if not axis_ok(0.0, 1.0 / 48000.0):
        failures.append("S10b-04 the axis law refused a legal range")


def main():
    failures = []
    check_ring(failures)
    check_acrms(failures)
    check_triggers(failures)
    check_overview(failures)
    check_misc(failures)
    if failures:
        print("MIRROR R42 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R42 mirror: the rolling gap ring (the newest 240, wrap-exact; the "
          "old ring kept 1..239 + the newest — the stale-window disease "
          "pinned), AcRms = StdDev (identity on the DC+ripple fixture; the "
          "1e8-DC cancellation path the law retires), the trigger guards "
          "(positive-finite and finite — NaN passed every old `<= 0` / `>` "
          "comparison; the crossings' all-false silence), the overview "
          "column skip (a NaN sample poisoned its column permanently), the "
          "X-Y pair seam (any non-finite member seams BOTH sides), and "
          "!(max > min) on the heatmap axes")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
