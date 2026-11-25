#!/usr/bin/env python3
# =====================================================================
# R591 — the decimation group's geometry: WHERE the averaged sample sits
# in time, and WHAT the averaging buys.
#
# Two confirmed P1 entries from docs/BUG_INVENTORY_R271.md:
#
#   C05  AverageDecimate stamps the group's START, not its center.
#        result[j] = mean(raw[j*D .. j*D+D-1]) is stamped at the group's
#        FIRST raw sample, but the mean of a boxcar sits at the group's
#        CENTROID. Every decimated sample is (D-1)/2 raw samples EARLY --
#        a constant time offset on the whole trace.
#
#   C06  The decimation announcement omits the resolution gain. Boxcar
#        averaging D samples buys 0.5*log2(D) bits (Tek's HiRes
#        whitepaper). The app states the rate law but never the vertical
#        payoff, so the user cannot see what the mode is for.
#
# A REFINEMENT THE INVENTORY MISSED: the group is NOT D wide. The scope's
# own anchor arithmetic (OscilloscopeWindow.xaml.cs, the wire anchor) is
#
#     rawPerOutput = 1
#     if DecimFactor > 1:              rawPerOutput *= DecimFactor
#     if AcquireMode == HighRes:       rawPerOutput *= 2
#
# so HighRes DOUBLES the averaging group. The offset is
# (rawPerOutput-1)/2 raw samples and the gain is 0.5*log2(rawPerOutput).
# C05's stated formula understates both whenever HighRes is on.
#
# WHY THE OFFSET IS NOT APPLIED TO THE WIRE ANCHOR: that anchor is an
# INTEGER output index governed by a deliberate continuity law (R26/V2
# S6-03 -- "on a continuous raw stream the output start IS the previous
# output end"). Rounding it previously produced false NoteGap(1)s and
# jittered the mirror's epochs. The group-center correction is a TIME
# ORIGIN (x0) in seconds, not an index shift, and this mirror pins it as
# such.
# =====================================================================

import math
import sys

FAILURES = []
RAW_RATE = 3700.0          # the ENF board's low-rate floor (_decimFactor = ceil(3700/fs))


def check(ok, name, detail=""):
    print(("[PASS] " if ok else "[FAIL] ") + name + ("  " + detail if detail else ""))
    if not ok:
        FAILURES.append(name)


# ---------------------------------------------------------------------
# the law under test
# ---------------------------------------------------------------------
def group_span(decim_factor, high_res):
    """rawPerOutput -- the scope's own arithmetic, HighRes included."""
    span = 1
    if decim_factor > 1:
        span *= decim_factor
    if high_res:
        span *= 2
    return span


def group_center_offset_seconds(span, raw_rate_hz):
    if span <= 1 or raw_rate_hz <= 0:
        return 0.0
    return (span - 1) / (2.0 * raw_rate_hz)


def resolution_gain_bits(span):
    if span <= 1:
        return 0.0
    return 0.5 * math.log(span, 2)


def output_rate_hz(raw_rate_hz, span):
    return raw_rate_hz / span if span > 0 else raw_rate_hz


# the honest reference: average a boxcar and ask where its mass sits
def measured_centroid(span):
    """The centroid of the group's raw indices 0..span-1."""
    return sum(range(span)) / float(span)


print("=" * 70)
print("R591 — decimation group geometry (C05 time offset, C06 resolution gain)")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the centroid IS (span-1)/2 -- measured, not asserted
# ---------------------------------------------------------------------
print("\n-- 1. where the averaged sample actually sits --")
ok = all(abs(measured_centroid(s) - (s - 1) / 2.0) < 1e-12 for s in range(1, 200))
check(ok, "R591: a boxcar group's centroid is exactly (span-1)/2 for spans 1..199",
      "measured from the index mass, not assumed")

check(measured_centroid(1) == 0.0,
      "R591: a span of one has no offset (the undecimated grid is already true)",
      "centroid 0")

# ---------------------------------------------------------------------
# 2. the inventory's two bench numbers, reproduced
# ---------------------------------------------------------------------
print("\n-- 2. C05's bench numbers, reproduced --")
off4 = group_center_offset_seconds(group_span(4, False), RAW_RATE)
check(abs(off4 - 0.000405405) < 1e-8,
      "R591: x4 decimation is 0.405 ms early (the inventory said ~0.4 ms)",
      "%.6f ms" % (off4 * 1e3))

off37 = group_center_offset_seconds(group_span(37, False), RAW_RATE)
check(abs(off37 - 0.004864865) < 1e-8,
      "R591: x37 (the 100 S/s dial) is 4.865 ms early (the inventory said ~4.9 ms)",
      "%.6f ms" % (off37 * 1e3))

# the dial's floor: fs = 50 -> D = ceil(3700/50) = 74
d74 = math.ceil(3700.0 / 50.0)
off74 = group_center_offset_seconds(group_span(d74, False), RAW_RATE)
check(d74 == 74 and abs(off74 - 0.009864865) < 1e-8,
      "R591: at the 50 S/s floor (x74) the whole trace is 9.865 ms early",
      "D=%d, %.6f ms" % (d74, off74 * 1e3))

# ---------------------------------------------------------------------
# 3. the refinement the inventory missed: HighRes doubles the group
# ---------------------------------------------------------------------
print("\n-- 3. HighRes doubles the group (C05's formula is incomplete) --")
check(group_span(4, True) == 8,
      "R591: x4 under HighRes averages EIGHT raw samples, not four",
      "rawPerOutput = 8")

off4hr = group_center_offset_seconds(group_span(4, True), RAW_RATE)
check(abs(off4hr - 0.000945946) < 1e-8 and off4hr > 2 * off4,
      "R591: so its offset is 0.946 ms -- MORE than double the x4 figure",
      "%.6f ms vs %.6f ms" % (off4hr * 1e3, off4 * 1e3))

check(group_span(1, True) == 2,
      "R591: HighRes alone (no dial decimation) still averages a PAIR",
      "rawPerOutput = 2, offset %.6f ms"
      % (group_center_offset_seconds(2, RAW_RATE) * 1e3))

# ---------------------------------------------------------------------
# 4. C06 -- the vertical payoff, in bits
# ---------------------------------------------------------------------
print("\n-- 4. C06: what the averaging buys --")
check(abs(resolution_gain_bits(4) - 1.0) < 1e-12,
      "R591: averaging 4 samples buys exactly +1 bit (Tek's HiRes law)", "+1.000 bits")
check(abs(resolution_gain_bits(16) - 2.0) < 1e-12,
      "R591: averaging 16 buys exactly +2 bits", "+2.000 bits")
check(abs(resolution_gain_bits(256) - 4.0) < 1e-12,
      "R591: averaging 256 buys exactly +4 bits", "+4.000 bits")
check(abs(resolution_gain_bits(1) - 0.0) < 1e-12,
      "R591: no decimation buys nothing -- and must not claim to", "+0.000 bits")

g37 = resolution_gain_bits(group_span(37, False))
check(abs(g37 - 2.6047267) < 1e-6,
      "R591: the 100 S/s dial (x37) buys +2.6047 bits -- 16-bit ADC, ~18.6 effective bits",
      "+%.4f bits" % g37)

g74hr = resolution_gain_bits(group_span(74, True))
check(abs(g74hr - 3.6047267) < 1e-6,
      "R591: the floor dial under HighRes (x148) buys +3.6047 bits",
      "+%.4f bits" % g74hr)

# the gain must be monotone -- a bigger group never buys less
mono = all(resolution_gain_bits(s) <= resolution_gain_bits(s + 1) + 1e-15
           for s in range(1, 400))
check(mono, "R591: the gain never decreases as the group grows", "monotone over 1..400")

# ---------------------------------------------------------------------
# 5. the output rate is untouched by the correction
# ---------------------------------------------------------------------
print("\n-- 5. the correction moves TIME, never the rate --")
for d in (4, 37, 74):
    r = output_rate_hz(RAW_RATE, group_span(d, False))
    check(abs(r - RAW_RATE / d) < 1e-9,
          "R591: x%d still yields exactly %.4f S/s" % (d, RAW_RATE / d),
          "the x0 shift is a time origin, not a resampling")

# ---------------------------------------------------------------------
# 6. the offset is always strictly less than one output period
# ---------------------------------------------------------------------
print("\n-- 6. the bound (why it hid for so long) --")
worst = 0.0
bounded = True
for d in range(2, 200):
    for hr in (False, True):
        span = group_span(d, hr)
        off = group_center_offset_seconds(span, RAW_RATE)
        period = 1.0 / output_rate_hz(RAW_RATE, span)
        if off >= period / 2.0 + 1e-15:
            bounded = False
        worst = max(worst, off)
check(bounded,
      "R591: the offset is always < half an OUTPUT period -- a sub-pixel "
      "error on screen, which is exactly why no bench log ever named it",
      "worst case %.3f ms" % (worst * 1e3))

print()
print("=" * 70)
if FAILURES:
    print("mirror_r591_decimation_geometry: %d FAILED" % len(FAILURES))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r591_decimation_geometry: all invariants hold")
print("=" * 70)
