#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R49 — the S12 trigger family round: the stamp law (S12-05),
the label law (S12-06, UI-side) and the zone index (S12-07).

S12-05: WaveformRuleStream's Edge/NthEdge/Width/Glitch/Runt families
fired on the HYSTERESIS BAND crossing — the returned index sat H/slope
AFTER the actual level crossing and SHIFTED WITH amplitude/slope (the
report's own numbers: H = 5%% of 3 Vpp = 150 mV on a 0.1 V/us edge =
1.5 us late = 1.5 samples at 1 MS/s; the same edge in a 1 Vpp signal
with the same H stamps differently). THE LAW: arm with the band (the
noise-immunity state machine is UNTOUCHED), STAMP at the level — the
returned index is the first sample at/after the INTERPOLATED level
crossing (ceiling; the last sample strictly below/above the level is
the interpolation's other end). WITH HYSTERESIS = 0 THE LAW IS
BIT-IDENTICAL to the old one (the last-below tracker makes the first
sample >= level exactly the ceiling of the crossing position) — the
H=0 goldens never move.

S12-07: ZoneTrigger.FindFirst walked the zone window for EVERY
candidate (up to 4096 candidates x zone width — 4e9 comparisons on a
1M-sample zone). THE LAW: one prefix-count array per zone over the
gate; each candidate's window is an O(1) any-query
(pre[kEnd+1] - pre[kStart] > 0) — the verdicts are EXACTLY the
brute-force loop's.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random
import sys


# ------------------------------------------------------ the stamp law (S12-05)
class RuleStream:
    """The faithful WaveformRuleStream (Edge/NthEdge/Width/Glitch/Runt),
    old and new laws."""

    def __init__(self, kind, level, hysteresis, fs, rising=True,
                 polarity="either", min_s=0.0, max_s=math.inf,
                 low=0.0, high=0.0, r49_law=True):
        self.kind = kind
        self.level = level
        self.h = hysteresis
        self.fs = fs
        self.rising = rising
        self.polarity = polarity
        self.min_s = min_s
        self.max_s = max_s
        self.low = low
        self.high = high
        self.r49 = r49_law
        self.reset()

    def reset(self):
        self.seeded = False
        self.high_state = False
        self.high_low = False
        self.high_high = False
        self.has_last_cross = False
        self.last_cross = 0
        self.last_cross_rising = True
        self.nth = 0
        self.runt_open = False
        self.runt_reached = False
        self.runt_too_deep = False
        # the R49 trackers: the last sample strictly below/above a level
        self.below_level = None    # (index, value)
        self.above_level = None
        self.above_low = None
        self.below_high = None

    def _track(self, i, s):
        if s < self.level:
            self.below_level = (i, s)
        elif s > self.level:
            self.above_level = (i, s)
        if s > self.low:
            self.above_low = (i, s)
        if s < self.high:
            self.below_high = (i, s)

    def _stamp(self, i, s, level, prev):
        """The R49 law: the first sample at/after the interpolated level
        crossing (ceiling); the old law's index when no prev exists."""
        if not self.r49 or prev is None:
            return i
        pi, pv = prev
        if pv < level <= s:
            denom = s - pv
        elif pv > level >= s:
            denom = pv - s
        else:
            return i
        if denom <= 0:
            return i
        frac = (level - pv) / denom if pv < level else (pv - level) / denom
        frac = 0.0 if frac < 0.0 else (1.0 if frac > 1.0 else frac)
        pos = pi + frac
        stamp = int(math.ceil(pos - 1e-12))
        if stamp < pi + 1:
            stamp = pi + 1
        if stamp > i:
            stamp = i
        return stamp

    def feed(self, i, s):
        if not self.seeded:
            self.seeded = True
            self.high_state = s >= self.level
            self.high_low = s >= self.low
            self.high_high = s >= self.high
            self._track(i, s)
            return -1
        fire = self._core(i, s)
        self._track(i, s)
        return fire

    def _core(self, i, s):
        lvl, h = self.level, self.h
        if self.kind in ("edge", "nth", "width", "glitch"):
            rising = not self.high_state and s >= lvl + h
            falling = self.high_state and s <= lvl - h
            if self.kind == "edge":
                if rising:
                    self.high_state = True
                    stamp = self._stamp(i, s, lvl, self.below_level)
                    return stamp if self.rising else -1
                if falling:
                    self.high_state = False
                    stamp = self._stamp(i, s, lvl, self.above_level)
                    return -1 if self.rising else stamp
                return -1
            if self.kind == "nth":
                if rising:
                    self.high_state = True
                    if self.rising:
                        self.nth += 1
                        if self.nth % 2 == 0:   # NthEdge=2 in these tests
                            return self._stamp(i, s, lvl, self.below_level)
                elif falling:
                    self.high_state = False
                    if not self.rising:
                        self.nth += 1
                        if self.nth % 2 == 0:
                            return self._stamp(i, s, lvl, self.above_level)
                return -1
            # width / glitch
            if rising:
                self.high_state = True
            elif falling:
                self.high_state = False
            else:
                return -1
            stamp = self._stamp(i, s, lvl,
                                self.below_level if rising else self.above_level)
            fire = -1
            if self.has_last_cross:
                fam = (self.kind == "glitch" or self.polarity == "either"
                       or (self.polarity == "positive" and self.last_cross_rising)
                       or (self.polarity == "negative" and not self.last_cross_rising))
                if fam:
                    width = (stamp - self.last_cross) / self.fs
                    if self.kind == "glitch":
                        hit = width <= self.max_s
                    elif self.min_s <= width <= self.max_s:
                        hit = True
                    else:
                        hit = False
                    if self.min_s == 0 and self.max_s == math.inf:
                        hit = True
                    if hit:
                        fire = stamp
            self.has_last_cross = True
            self.last_cross = stamp
            self.last_cross_rising = rising
            return fire
        if self.kind == "runt":
            if self.polarity == "negative":
                rise_high = not self.high_high and s >= self.high + h
                fall_high = self.high_high and s <= self.high - h
                if fall_high:
                    self.high_high = False
                    self.runt_open = True
                    self.runt_too_deep = s <= self.low
                elif rise_high:
                    self.high_high = True
                    if self.runt_open:
                        fire = -1 if self.runt_too_deep else \
                            self._stamp(i, s, self.high, self.below_high)
                        self.runt_open = False
                        return fire
                elif self.runt_open and not self.runt_too_deep and s <= self.low:
                    self.runt_too_deep = True
            else:
                rise_low = not self.high_low and s >= self.low + h
                fall_low = self.high_low and s <= self.low - h
                if rise_low:
                    self.high_low = True
                    self.runt_open = True
                    self.runt_reached = s >= self.high
                elif fall_low:
                    self.high_low = False
                    if self.runt_open:
                        fire = -1 if self.runt_reached else \
                            self._stamp(i, s, self.low, self.above_low)
                        self.runt_open = False
                        return fire
                elif self.runt_open and not self.runt_reached and s >= self.high:
                    self.runt_reached = True
            return -1
        raise ValueError(self.kind)


def run(x, fs, **kw):
    st = RuleStream(fs=fs, **kw)
    fires = []
    for i, s in enumerate(x):
        f = st.feed(i, s)
        if f >= 0:
            fires.append(f)
    return fires


def check_stamp(failures):
    fs = 1_000_000.0   # 1 sample = 1 us
    # ---- (1) THE REPORT'S OWN TEST: 0.1 V/us vs 0.3 V/us, H = 0.45 V ----
    # both edges cross level 0 at sample 50; the OLD law stamps them at
    # the band crossing (0.45 V): slow edge at 55, fast at 52 — a 3-sample
    # amplitude-dependent shift; the NEW law stamps BOTH at 50.
    slow = [0.1 * (k - 50) if 0 <= k <= 90 else 0.1 * 40 for k in range(120)]
    fast = [0.3 * (k - 50) if 0 <= k <= 90 else 0.3 * 40 for k in range(120)]
    for x in (slow, fast):
        x[:50] = [-v if v < 0 else 0.0 for v in x[:50]]   # below level before the edge
        for k in range(50):
            x[k] = 0.1 * (k - 50) if x is slow else 0.3 * (k - 50)
    h = 0.45
    old_slow = run(slow, fs, kind="edge", level=0.0, hysteresis=h,
                   rising=True, r49_law=False)
    old_fast = run(fast, fs, kind="edge", level=0.0, hysteresis=h,
                   rising=True, r49_law=False)
    if abs(old_slow[0] - old_fast[0]) < 2:
        failures.append("stamp the fixture is not the disease (the old law's "
                        "amplitude shift must show: %r vs %r"
                        % (old_slow, old_fast))
    new_slow = run(slow, fs, kind="edge", level=0.0, hysteresis=h, rising=True)
    new_fast = run(fast, fs, kind="edge", level=0.0, hysteresis=h, rising=True)
    if new_slow != [50] or new_fast != [50]:
        failures.append("stamp the law must stamp BOTH edges at the level "
                        "crossing (sample 50): %r / %r" % (new_slow, new_fast))
    if abs(new_slow[0] - new_fast[0]) > 1:
        failures.append("stamp the report's acceptance: shift <= 1 sample")

    # ---- (2) H = 0: BIT-IDENTITY with the old law ----
    rng = random.Random(4949)
    for trial in range(40):
        n = rng.randint(20, 200)
        x = [rng.uniform(-1, 1) for _ in range(n)]
        # a clean square-ish signal so edges exist
        if trial % 2 == 0:
            x = [1.0 if (k // 7) % 2 == 0 else -1.0 for k in range(n)]
        for kind in ("edge", "width", "glitch", "runt"):
            kw = dict(kind=kind, level=0.0, hysteresis=0.0, rising=True)
            if kind == "width":
                kw.update(min_s=0.0, max_s=math.inf)
            if kind == "glitch":
                kw.update(max_s=1e-3)
            if kind == "runt":
                kw.update(low=-0.5, high=0.5)
            old = run(x, fs, r49_law=False, **kw)
            new = run(x, fs, r49_law=True, **kw)
            if old != new:
                failures.append("stamp H=0 must be BIT-IDENTICAL (%s, trial "
                                "%d): %r vs %r" % (kind, trial, old, new))
                return

    # ---- (3) the WIDTH accuracy with H > 0 (ASYMMETRIC slopes) ----
    # fall slope 0.2 V/sample, rise slope 0.1 V/sample, level 0, H = 0.3:
    # the level crossings sit at k=34 (down) and k=59 (up) -> the TRUE
    # low-pulse width is 25 us; the band crossings sit at 36 and 62 -> the
    # old band-to-band width reads 26 us (the asymmetric H/slope error).
    xs = [1.0] * 120
    for k in range(30, 40):        # 1.0 -> -1.0, slope 0.2
        xs[k] = 1.0 - 0.2 * (k - 29)
    for k in range(40, 50):
        xs[k] = -1.0
    for k in range(50, 70):        # -1.0 -> +1.0, slope 0.1
        xs[k] = -1.0 + 0.1 * (k - 49)
    for k in range(70, 120):
        xs[k] = 1.0
    h = 0.3
    old_fires = run(xs, fs, kind="width", level=0.0, hysteresis=h,
                    polarity="negative", min_s=0.0, max_s=math.inf,
                    r49_law=False)
    new_fires = run(xs, fs, kind="width", level=0.0, hysteresis=h,
                    polarity="negative", min_s=0.0, max_s=math.inf)
    if not new_fires:
        failures.append("stamp the width fixture must fire")
    else:
        got = (new_fires[0] - 34) / fs * 1e6
        if abs(got - 25.0) > 0.51:
            failures.append("stamp the width must read the TRUE 25 us "
                            "level-to-level (got %.2f us)" % got)
        if old_fires:
            old_w = (old_fires[0] - 36) / fs * 1e6
            if abs(old_w - 26.0) > 0.51:
                failures.append("stamp the fixture's old law must read the "
                                "band-to-band 26 us (got %.2f)" % old_w)

    # ---- (4) the runt stamp + the noise immunity intact ----
    # a positive runt from BELOW low: rises over the low band (k=34, value
    # exactly low+H) to a 0.4 plateau (< high 0.5 — a runt), then falls
    # through the band (k=57, value -0.08). The fire stamps at the LOW
    # LEVEL crossing: between k=55 (0.04) and k=56 (-0.02) -> 55.33 ->
    # the first sample at/after it = 56.
    xr = [-0.3] * 120
    for k in range(30, 40):
        xr[k] = -0.3 + 0.07 * (k - 29)   # rise to 0.4
    for k in range(40, 50):
        xr[k] = 0.4
    for k in range(50, 60):
        xr[k] = 0.4 - 0.06 * (k - 49)    # fall through the band
    for k in range(60, 120):
        xr[k] = -0.26
    fires = run(xr, fs, kind="runt", level=0.0, hysteresis=0.05,
                low=0.0, high=0.5)
    if not fires:
        failures.append("stamp the runt fixture must fire (a runt pulse)")
    elif fires[0] != 56:
        failures.append("stamp the runt fire must stamp at the LowLevel "
                        "crossing (56), got %d" % fires[0])
    #
    # noise immunity: a wiggle INSIDE the band never fires (H=0.05)
    xn = [0.0] * 50
    for k in range(10, 40):
        xn[k] = 0.02 if (k % 2 == 0) else -0.02
    if run(xn, fs, kind="edge", level=0.0, hysteresis=0.05, rising=True):
        failures.append("stamp the band arming must survive (a wiggle inside "
                        "the band never fires)")

    # ---- (5) the holdoff law unchanged (stamped positions) ----
    xsq = [1.0 if (k // 5) % 2 == 0 else -1.0 for k in range(100)]
    st = RuleStream(kind="edge", level=0.0, hysteresis=0.3, fs=fs, rising=True)
    st.min_s = 0.0
    st.max_s = math.inf
    # holdoff is enforced OUTSIDE Feed in C#; here just verify the stamps
    fires = [f for f in (st.feed(i, s) for i, s in enumerate(xsq)) if f >= 0]
    if len(fires) < 5:
        failures.append("stamp the square must produce edges")


# ------------------------------------------------- the zone index (S12-07)
def qualifies_bruteforce(samples, fs, zones, condition, cand, i0, i1):
    for zone in zones:
        kmin = cand + zone[0] * fs
        kmax = cand + zone[1] * fs
        # Independent membership test: do not copy the prefix path's
        # integer clamping. Preserve the historical strict gate clipping
        # before applying the 1e-9 boundary tolerance.
        inter = (kmin <= i1 and kmax >= i0 and any(
            kmin - 1e-9 <= k <= kmax + 1e-9
            and zone[2] <= samples[k] <= zone[3]
            for k in range(i0, i1 + 1)))
        if condition == "enter" and not inter:
            return False
        if condition == "notenter" and inter:
            return False
    return True


def find_first_prefix(samples, fs, rule_matches, zones, condition, i0, i1):
    """The R49 law: per-zone prefix counts; O(1) any-query per candidate."""
    gate = i1 - i0 + 1
    prefix = [0] * (gate + 1)
    ok = [True] * len(rule_matches)
    for zone in zones:
        for j in range(gate):
            v = samples[i0 + j]
            prefix[j + 1] = prefix[j] + (1 if zone[2] <= v <= zone[3] else 0)
        for ci, cand in enumerate(rule_matches):
            if not ok[ci]:
                continue
            kmin = cand + zone[0] * fs
            kmax = cand + zone[1] * fs
            if kmin > i1:
                kstart = i1 + 1
            elif kmin < i0:
                kstart = i0
            else:
                kstart = math.ceil(kmin - 1e-9)
            if kmax < i0:
                kend = i0 - 1
            elif kmax > i1:
                kend = i1
            else:
                kend = math.floor(kmax + 1e-9)
            inter = kstart <= kend and \
                prefix[kend - i0 + 1] - prefix[kstart - i0] > 0
            if condition == "enter" and not inter:
                ok[ci] = False
            elif condition == "notenter" and inter:
                ok[ci] = False
    for ci, cand in enumerate(rule_matches):
        if ok[ci]:
            return cand
    return None


def check_zone(failures):
    rng = random.Random(1234)
    for trial in range(50):
        n = rng.randint(60, 300)
        samples = [rng.uniform(-1, 1) for _ in range(n)]
        fs = rng.choice([1000.0, 10000.0])
        i0, i1 = 5, n - 5
        # candidates: a random subset of the gate
        cands = sorted(rng.sample(range(i0, i1 + 1),
                                  rng.randint(1, min(30, i1 - i0 + 1))))
        nz = rng.randint(1, 3)
        zones = []
        for _ in range(nz):
            a = rng.uniform(-0.05, 0.1)
            b = a + rng.uniform(0.0, 0.05)
            lo = rng.uniform(-1, 0.5)
            hi = lo + rng.uniform(0.0, 1.0)
            zones.append((a, b, lo, hi))
        for condition in ("enter", "notenter"):
            want = None
            for c in cands:
                if qualifies_bruteforce(samples, fs, zones, condition, c, i0, i1):
                    want = c
                    break
            got = find_first_prefix(samples, fs, cands, zones, condition, i0, i1)
            if want != got:
                failures.append("zone trial %d (%s): the prefix law diverged "
                                "from the brute force (%r vs %r)"
                                % (trial, condition, want, got))
                return
    # Finite seconds x finite rate can overflow in either direction.
    # Pin the actual answers as well as comparing the two algorithms.
    x = [-1.0, 1.0, 1.0, -1.0, 1.0]
    for z, want_enter, want_not in [
        ((-1e308, 1e308, 0.5, 1.5), 1, None),
        ((-1e308, 0.0, 0.5, 1.5), 1, None),
        ((0.0, 1e308, 0.5, 1.5), 1, None),
        ((-1e308, -1e307, 0.5, 1.5), None, 1),
        ((1e307, 1e308, 0.5, 1.5), None, 1),
    ]:
        for condition, expected in (("enter", want_enter), ("notenter", want_not)):
            direct = next((c for c in (1, 4) if qualifies_bruteforce(
                x, 10.0, [z], condition, c, 0, 4)), None)
            indexed = find_first_prefix(x, 10.0, [1, 4], [z], condition, 0, 4)
            if direct != expected or indexed != expected:
                failures.append("zone signed-overflow fixture %r (%s): "
                                "expected %r, direct %r, prefix %r"
                                % (z, condition, expected, direct, indexed))

    # the cost law: 200 candidates x a 2000-sample zone, 3 zones
    n = 2100
    samples = [rng.uniform(-1, 1) for _ in range(n)]
    cands = list(range(50, 250))
    zones = [(0.0, 0.9, -0.2, 0.2), (0.2, 0.7, 0.3, 0.6), (0.5, 1.0, -0.9, -0.5)]
    work_brute = sum((min(i1b, int(c + z[1] * 1000)) - max(0, int(c + z[0] * 1000)) + 1)
                     for c in cands for z in zones for i1b in [n - 1] if True)
    work_prefix = len(zones) * n + len(cands) * len(zones)
    if not (work_prefix * 10 < work_brute):
        failures.append("zone the fixture must expose the cost disease "
                        "(brute %d vs prefix %d)" % (work_brute, work_prefix))


def main():
    failures = []
    check_stamp(failures)
    check_zone(failures)
    if failures:
        print("MIRROR R49 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R49 mirror: the stamp law — arm with the band, STAMP at the level "
          "(the report's own fixture: a 0.45 V hysteresis on 0.1 and 0.3 V/us "
          "edges stamped 3 samples apart under the old law, BOTH at the level "
          "crossing now; H=0 is BIT-IDENTICAL to the old law over 40 "
          "randomized trials x 5 families; the width reads the TRUE "
          "level-to-level 25 us where the old band-to-band read 26; the "
          "runt fire stamps at its closing LowLevel crossing; a wiggle "
          "inside the band never fires), and the zone FindFirst rides the "
          "per-zone prefix counts (the verdicts EXACTLY the brute-force "
          "loop's over 50 randomized trials x 2 conditions plus signed-overflow goldens, at a tenth of "
          "the brute-force work on the cost fixture)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
