#!/usr/bin/env python3
# =====================================================================
# R593 — C04: triggered mode below the board's 3.7 kS/s floor.
#
#   «سامپل ریت در فرکانس های پایین تر در حالت تریگر اجرا نمیشه»
#   "at lower sample rates it won't run in triggered mode"
#
# R269 refused and told the truth. R270 lifted the refusal for ROLLING
# (the board runs at its 3.7 kS/s floor and the scope averages every D
# samples into one) but left TRIGGERED refusing, with this reason in
# OscilloscopeWindow.xaml.cs:6460 --
#
#   "TRIGGERED mode still refuses: its pre/post window counts live on
#    the RAW grid and decimation would change their meaning mid-flight."
#
# That objection is real for a LIVE stream and dissolves at a BUFFER
# boundary. A triggered capture is not a stream: it is a finite window
# that is complete before anything is drawn. So capture on the raw grid
# with pre/post counts scaled by D, and boxcar-decimate the RESULT.
# TriggeredAcquisition itself is not touched at all.
#
# This mirror computes every number the C# battery will assert.
# =====================================================================

import math
import sys

FAILURES = []
GRID = 3700.0          # DecimationGeometry.BoardLowRateGridHz


def check(ok, name, detail=""):
    print(("[PASS] " if ok else "[FAIL] ") + name + ("  " + detail if detail else ""))
    if not ok:
        FAILURES.append(name)


# ---------------------------------------------------------------------
# the law under test
# ---------------------------------------------------------------------
def decim_factor(requested_hz):
    """R270's rolling law, reused verbatim: ceil(3700 / fs)."""
    if requested_hz >= GRID:
        return 1
    return int(math.ceil(GRID / requested_hz))


def effective_rate(d):
    return GRID / d


def plan(requested_hz, pre_eff, post_eff, max_raw):
    """The capture plan. Returns (ok, D, rawPre, rawPost, rawTotal)."""
    d = decim_factor(requested_hz)
    raw_pre = pre_eff * d
    raw_post = post_eff * d
    total = raw_pre + raw_post
    return (total <= max_raw, d, raw_pre, raw_post, total)


def decimate(window, d):
    """Boxcar-average D consecutive grid samples. A trailing partial
    group is DROPPED -- an averaged partial group would be a different
    measurement wearing the same x spacing."""
    if d <= 1:
        return list(window)
    n = len(window) // d
    return [sum(window[k * d:(k + 1) * d]) / float(d) for k in range(n)]


def trigger_index_out(trig_raw, d):
    """Where the trigger lands after decimation."""
    return trig_raw // d


def group_center_offset_s(d):
    """R591's law, unchanged: the group's centre of mass sits (D-1)/2
    raw samples after its first sample."""
    return (d - 1) / 2.0 / GRID


print("=" * 70)
print("R593 — C04: decimating the triggered capture at the buffer boundary")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the plan agrees with the rolling path's own factors
# ---------------------------------------------------------------------
print("\n-- 1. D and the effective rate match R270/R591 --")
table = []
for dial in (1000.0, 500.0, 100.0, 50.0, 3700.0, 10000.0):
    d = decim_factor(dial)
    table.append((dial, d, effective_rate(d)))
    print("     dial %8.1f S/s -> D = %3d -> effective %10.4f S/s"
          % (dial, d, effective_rate(d)))

check(decim_factor(1000.0) == 4 and abs(effective_rate(4) - 925.0) < 1e-9,
      "R593: the 1 kS/s dial is D=4 and 925 S/s, the SAME pair rolling uses",
      "D=4, 925.0000 S/s")
check(decim_factor(3700.0) == 1 and decim_factor(10000.0) == 1,
      "R593: at or above the floor D is 1 -- the triggered path is "
      "byte-for-byte what it is today",
      "no decimation above the floor")
check(decim_factor(50.0) == 74 and abs(effective_rate(74) - 50.0) < 1e-9,
      "R593: the 50 S/s floor is D=74 and lands exactly on 50 S/s",
      "D=74")

# ---------------------------------------------------------------------
# 2. pre/post counts keep their meaning -- that was the whole objection
# ---------------------------------------------------------------------
print("\n-- 2. the objection answered: pre/post survive decimation --")
ok, d, rp, rq, tot = plan(1000.0, pre_eff=512, post_eff=1536, max_raw=5000000)
check(ok and d == 4 and rp == 2048 and rq == 6144 and tot == 8192,
      "R593: asking 512 pre + 1536 post at the 1 kS/s dial captures "
      "2048 + 6144 = 8192 RAW samples",
      "D=%d raw pre %d post %d total %d" % (d, rp, rq, tot))

# the captured raw window, decimated, must return EXACTLY the asked counts
raw_window = list(range(tot))
out = decimate(raw_window, d)
t_out = trigger_index_out(rp, d)
check(len(out) == 512 + 1536 and t_out == 512,
      "R593: after decimation the user gets back EXACTLY 512 pre and "
      "1536 post, with the trigger on sample 512 -- the counts mean what "
      "they said they meant",
      "len %d, trigger at %d" % (len(out), t_out))

check(rp % d == 0,
      "R593: and the trigger lands on a GROUP BOUNDARY by construction "
      "(rawPre = pre x D), so no group ever straddles the trigger",
      "rawPre %d is %d x D" % (rp, rp // d))

# ---------------------------------------------------------------------
# 3. the averaging is honest: DC, noise, bits
# ---------------------------------------------------------------------
print("\n-- 3. what the boxcar buys --")
dc = decimate([2.5] * 296, 74)
check(len(dc) == 4 and all(abs(v - 2.5) < 1e-12 for v in dc),
      "R593: a DC rail survives decimation exactly (no scale error)",
      "4 groups, all 2.5 V")

import random
random.seed(20593)
noisy = [random.gauss(0.0, 1.0) for _ in range(74 * 2000)]


def rms(xs):
    return math.sqrt(sum(x * x for x in xs) / len(xs))


for dd in (4, 37, 74):
    red = rms(decimate(noisy[:dd * 2000], dd)) / rms(noisy[:dd * 2000])
    print("     D = %3d -> noise x %.4f (theory 1/sqrt(D) = %.4f), "
          "resolution +%.4f bits"
          % (dd, red, 1.0 / math.sqrt(dd), 0.5 * math.log(dd, 2)))

red74 = rms(decimate(noisy[:74 * 2000], 74)) / rms(noisy[:74 * 2000])
check(abs(red74 - 1.0 / math.sqrt(74)) < 0.05,
      "R593: white noise falls as 1/sqrt(D) -- the averaging is a real "
      "anti-alias filter, not cosmetics",
      "measured x%.4f vs theory x%.4f" % (red74, 1.0 / math.sqrt(74)))

check(abs(0.5 * math.log(74, 2) - 3.1047266828144746) < 1e-12,
      "R593: D=74 buys +3.1047266828144746 bits (printed, never typed)",
      "matches R591's ResolutionGainBits law")

# ---------------------------------------------------------------------
# 4. the time origin is R591's, reused
# ---------------------------------------------------------------------
print("\n-- 4. the x axis of a decimated capture --")
for dd in (4, 37, 74):
    print("     D = %3d -> group centre offset %.6f ms"
          % (dd, 1000.0 * group_center_offset_s(dd)))
check(abs(group_center_offset_s(4) - 0.000405405405405) < 1e-12,
      "R593: D=4 carries R591's 0.405405 ms group-centre offset -- the "
      "triggered path inherits the SAME time origin, no second law",
      "%.6f ms" % (1000.0 * group_center_offset_s(4)))
check(abs(group_center_offset_s(1)) == 0.0,
      "R593: at D=1 the offset is exactly zero, so today's triggered "
      "captures do not move by a hair",
      "0 ms")

# ---------------------------------------------------------------------
# 5. a real 50 Hz capture at the dial that used to refuse
# ---------------------------------------------------------------------
print("\n-- 5. the bench's actual case: 50 Hz, triggered, 1 kS/s dial --")
d = decim_factor(1000.0)
pre_eff, post_eff = 256, 768
raw_pre, raw_post = pre_eff * d, post_eff * d
# a rising-edge trigger at the sine's zero crossing, captured on the grid
sig = []
for i in range(-raw_pre, raw_post):
    sig.append(math.sin(2.0 * math.pi * 50.0 * i / GRID))
out = decimate(sig, d)
eff = effective_rate(d)

# recover the frequency from the decimated window by zero crossings
ups = []
for i in range(1, len(out)):
    if out[i - 1] < 0.0 <= out[i]:
        frac = (0.0 - out[i - 1]) / (out[i] - out[i - 1])
        ups.append(i - 1 + frac)
gaps = [b - a for a, b in zip(ups, ups[1:])]
measured = eff / (sum(gaps) / len(gaps))
print("     decimated to %d samples at %.4f S/s, %d up-crossings, "
      "frequency %.4f Hz" % (len(out), eff, len(ups), measured))
check(abs(measured - 50.0) < 0.05,
      "R593: the capture that triggered mode REFUSED now reconstructs "
      "50 Hz from the decimated buffer",
      "measured %.4f Hz" % measured)

# THE MIRROR CAUGHT ME AGAIN. The first draft asserted that the sample
# at the trigger index still reads ~0 (the zero crossing). It reads
# 0.126446. That is not an error -- it is the group's AVERAGE, and the
# average's true instant is (D-1)/2 = 1.5 raw samples after the trigger.
# The naive reading is off by 0.12645, and the honest law is R591's:
# the sample belongs to the group CENTRE, not to the group's first
# sample. This is exactly why a decimated triggered capture needs
# GroupCenterOffsetSeconds on its x axis -- without it the trigger
# marker appears to miss the crossing by 0.405 ms.
w = 2.0 * math.pi * 50.0 / GRID
v_trig = out[trigger_index_out(raw_pre, d)]
boxcar = sum(math.sin(w * i) for i in range(d)) / float(d)
check(abs(v_trig - boxcar) < 1e-12,
      "R593: the sample at the trigger is EXACTLY the boxcar mean of its "
      "D raw samples -- no interpolation, no fabrication",
      "%.12f" % v_trig)

check(abs(v_trig - math.sin(w * (d - 1) / 2.0)) < 1e-3,
      "R593 (WHY THE x0 OFFSET IS MANDATORY HERE): that value matches "
      "the signal at the GROUP CENTRE, (D-1)/2 raw samples after the "
      "trigger -- so the trigger instant is NOT where the naive index "
      "says, and R591's offset is the correct x origin for triggered too",
      "sample %.6f vs signal at centre %.6f (curvature %.1e); the naive "
      "'zero crossing' expectation is off by %.5f"
      % (v_trig, math.sin(w * (d - 1) / 2.0),
         abs(v_trig - math.sin(w * (d - 1) / 2.0)), abs(v_trig)))

# ---------------------------------------------------------------------
# 6. the honest refusal that REMAINS: depth
# ---------------------------------------------------------------------
print("\n-- 6. the refusal that must survive --")
# D multiplies the raw depth, so a deep capture at a deep decimation can
# genuinely exceed the capture buffer. That refusal is physics and stays.
ok_small, d1, _, _, tot1 = plan(50.0, 4096, 4096, max_raw=1000000)
ok_big, d2, _, _, tot2 = plan(50.0, 65536, 65536, max_raw=1000000)
print("     50 S/s dial, D=%d: 4096+4096 asks %d raw -> %s" %
      (d1, tot1, "fits" if ok_small else "refuses"))
print("     50 S/s dial, D=%d: 65536+65536 asks %d raw -> %s" %
      (d2, tot2, "fits" if ok_big else "refuses"))
check(ok_small and not ok_big,
      "R593: the plan accepts what fits the capture buffer and still "
      "refuses what does not -- with the RAW number named",
      "%d raw fits, %d raw does not" % (tot1, tot2))

# ---------------------------------------------------------------------
# 7. boundary behaviour
# ---------------------------------------------------------------------
print("\n-- 7. boundaries --")
check(decimate([1.0, 2.0, 3.0], 1) == [1.0, 2.0, 3.0],
      "R593: D=1 is the identity -- no copy, no rounding, no drift")
check(decimate([1.0, 2.0, 3.0, 4.0, 5.0], 2) == [1.5, 3.5],
      "R593: a trailing partial group is DROPPED, never averaged short",
      "5 samples at D=2 -> 2 groups, the 5th discarded")
check(decimate([], 4) == [] and decimate([1.0, 2.0], 4) == [],
      "R593: fewer samples than one group yields an EMPTY window, not a "
      "fabricated sample")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r593_triggered_decimation: %d FAILED" % len(FAILURES))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r593_triggered_decimation: all invariants hold")
print("=" * 70)
