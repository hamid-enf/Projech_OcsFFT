#!/usr/bin/env python3
"""R157 mirror — the record navigator + the deep record.

His order: «عمق رکورد دیتا رو داشته باشیم که چارت عقب رو کنیم ببینیم چه
اتفاقاتی افتاده، کنترلش خیلی راحت باشه».

The navigator is pure geometry, so it can be pinned without a window:
  1. DensityProfile   — transitions per column, one linear pass
  2. the click law    — a click outside the glass centres the view, clamped
  3. the drag law     — the glass never leaves the record
  4. the edge law     — a resize keeps the other edge where it was
  5. the wheel law    — zoom keeps the pointer's instant fixed
  6. the depth law    — 4 bytes per sample, and the duration at 1 MS/s
Transcribed from RecordNavigator.cs / LogicAnalyzerWindow.xaml.cs.
"""
import math
import sys

passed = 0
failed = 0


def law(n, title, ok, why=""):
    global passed, failed
    if ok:
        passed += 1
        print("PASS  %s" % title)
    else:
        failed += 1
        print("FAIL  %s%s" % (title, ("  [" + why + "]") if why else ""))


FS = 1000000.0


def clamp(v, lo, hi):
    return lo if v < lo else hi if v > hi else v


def density(words, lane_count, buckets):
    """The C# DensityProfile: per-bucket counts of sample steps where the
    lane mask CHANGED."""
    if not words or buckets < 1:
        return []
    profile = [0] * buckets
    mask = (1 << lane_count) - 1 if lane_count < 32 else 0xFFFFFFFF
    last_bucket = -1
    previous = words[0] & mask
    for i in range(1, len(words)):
        here = words[i] & mask
        if here != previous:
            b = int(i * buckets / len(words))
            b = max(0, min(buckets - 1, b))
            if b != last_bucket and profile[b] == 0:
                profile[b] = 1
            else:
                profile[b] += 1
            last_bucket = b
            previous = here
    return profile


def click_to_window(click_seconds, span, total):
    """A click outside the glass: centre there, clamped to the record."""
    frm = clamp(click_seconds - span / 2.0, 0, max(0.0, total - span))
    return frm, frm + span


def drag_window(from0, anchor, pointer, span, total):
    delta = pointer - anchor
    frm = clamp(from0 + delta, 0, max(0.0, total - span))
    return frm, frm + span


def resize_left(pointer, to, total):
    frm = clamp(pointer, 0, to - total * 1e-6)
    return frm, to


def resize_right(frm, pointer, total):
    to = clamp(pointer, frm + total * 1e-6, total)
    return frm, to


def wheel_zoom(at, frm, to, factor, total):
    span = max(1e-12, to - frm)
    new_span = clamp(span * factor, total * 1e-6, total)
    fraction = (at - frm) / span
    start = at - new_span * fraction
    if start < 0:
        start = 0
    if start + new_span > total:
        start = total - new_span
    return start, start + new_span


print("R157 — the record navigator\n")

# ---- 1. the density profile ------------------------------------------
# a counter on lanes 0..3: bit 0 flips every sample -> the profile is flat
words = [i & 0xF for i in range(10000)]
prof = density(words, 16, 100)
law(1, "a counter's density profile fills every column (the LSB flips every sample)",
    all(c > 0 for c in prof), str(prof[:8]))
law(2, "the profile has exactly one entry per column",
    len(prof) == 100)
# a quiet record: one edge only -> one column lit
quiet = [0] * 5000 + [1] * 5000
qprof = density(quiet, 16, 100)
law(3, "one edge lights exactly one column (a quiet record stays readable)",
    sum(1 for c in qprof if c > 0) == 1 and qprof[50] >= 1,
    str(sum(1 for c in qprof if c > 0)))

# ---- 2. the click law -------------------------------------------------
f, t = click_to_window(5.0, 0.1, 10.0)
law(4, "a click centres the window there", abs((f + t) / 2 - 5.0) < 1e-12, "%.6f" % ((f + t) / 2))
f, t = click_to_window(0.01, 0.1, 10.0)
law(5, "a click near the start clamps (the glass never leaves the record)", f == 0.0 and t == 0.1)
f, t = click_to_window(9.99, 0.1, 10.0)
law(6, "a click near the end clamps too", abs(t - 10.0) < 1e-12 and abs(f - 9.9) < 1e-12)

# ---- 3. the drag law --------------------------------------------------
f, t = drag_window(1.0, 2.0, 3.0, 0.5, 10.0)
law(7, "dragging the glass moves the view by the pointer's delta",
    abs(f - 2.0) < 1e-12 and abs(t - 2.5) < 1e-12)
f, t = drag_window(1.0, 2.0, 40.0, 0.5, 10.0)
law(8, "a drag past the end stops at the record's end", abs(t - 10.0) < 1e-12)

# ---- 4. the edge law --------------------------------------------------
f, t = resize_left(4.0, 6.0, 10.0)
law(9, "dragging the left edge keeps the right one where it was", f == 4.0 and t == 6.0)
f, t = resize_right(4.0, 12.0, 10.0)
law(10, "dragging the right edge clamps at the record", f == 4.0 and abs(t - 10.0) < 1e-12)

# ---- 5. the wheel law -------------------------------------------------
f0, t0 = 2.0, 2.5            # 0.5 s window
at = 2.25                    # the pointer sits in the middle
f, t = wheel_zoom(at, f0, t0, 0.5, 10.0)
law(11, "wheel-up halves the window and keeps the pointer's instant fixed",
    abs((t - f) - 0.25) < 1e-12
    and abs(f + ((at - f0) / 0.5) * (t - f) - at) < 1e-12,
    "%.6f..%.6f" % (f, t))
f, t = wheel_zoom(at, f0, t0, 2.0, 10.0)
law(12, "wheel-down doubles it", abs((t - f) - 1.0) < 1e-12, "%.6f" % (t - f))
f, t = wheel_zoom(0.0, 0.0, 0.1, 2.0, 10.0)
law(13, "zooming out at the record's start cannot push the window negative", f >= 0.0)
f, t = wheel_zoom(9.95, 9.9, 10.0, 2.0, 10.0)
law(14, "nor past the end", abs(t - 10.0) < 1e-12)

# ---- 6. the depth law -------------------------------------------------
DEPTHS = [1000, 10000, 100000, 1000000, 5000000]
law(15, "five depths, and the memory is 4 bytes a sample (5 M = 19.1 MB)",
    abs(DEPTHS[4] * 4 / 1048576.0 - 19.073486328125) < 1e-9,
    "%.3f MB" % (DEPTHS[4] * 4 / 1048576.0))
law(16, "the durations at 1 MS/s: 1 ms · 10 ms · 100 ms · 1 s · 5 s",
    [round(d / FS, 6) for d in DEPTHS] == [0.001, 0.01, 0.1, 1.0, 5.0])

print("\n%d passed, %d failed" % (passed, failed))
sys.exit(0 if failed == 0 else 1)
