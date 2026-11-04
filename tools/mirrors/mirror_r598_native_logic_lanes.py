#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R598 — the engine battery's FOURTH area: the digital lanes.

R595 the projection spine, R596 navigation, R597 the tick labels. This
is the Logic Analyzer's own path into the engine:
NativeLogicSlice.FromVisibleWords turns captured bus WORDS into drawable
lanes. It is the display half of the same subsystem whose acquisition
P0 was closed in R588, and it had no coverage at all.

THE LAW, read from NativeLogicSlice.cs:

  The visible window is found by BINARY SEARCH on `index / fs`, never by
  multiplying the endpoints by fs -- the source says why in its own
  comment, and L2 below proves it: `time * fs` rounds PAST a sample that
  is exactly visible, and the lane would silently lose its first column.
  Both endpoints are inclusive (`>= min`, `<= max`).

  start = first index whose index/fs >= visibleMinSec
  count = (first index whose index/fs > visibleMaxSec) - start
  2 <= count <= 8192, else refuse.

  Only lanes present in laneMask become series, so LaneCount is the mask's
  popcount. A lane's sample is (word & bit) != 0 -> 1.0 else 0.0.

  Seams break the drawn line. Explicit segmentStarts -- INCLUDING an
  empty array -- take precedence over the uniform segmentLength/Offset.
  A seam counts only when strictly inside the window. RecordBreaks
  counts each seam ONCE, not once per displayed lane.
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


MAX_LANES = 16
MAX_TRACE = 8192


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


class Refused(Exception):
    pass


def from_visible_words(words, fs, lane_count, lane_mask,
                       segment_length, segment_offset, segment_starts,
                       vis_min, vis_max):
    if words is None or len(words) < 2:
        raise Refused("Capture at least two samples first.")
    if not is_finite(fs) or fs <= 0:
        raise Refused("sampleRateHz")
    if not is_finite(vis_min) or not is_finite(vis_max) or vis_max <= vis_min:
        raise Refused("The visible interval must be finite and increasing.")
    if lane_count < 1 or lane_count > MAX_LANES:
        raise Refused("laneCount")
    available = (1 << lane_count) - 1
    if lane_mask == 0 or (lane_mask & ~available) != 0:
        raise Refused("Choose at least one authorized captured lane.")
    if segment_starts is None and segment_length < 0:
        raise Refused("segmentLength")

    low, high = 0, len(words)
    while low < high:
        mid = low + (high - low) // 2
        if mid / fs < vis_min:
            low = mid + 1
        else:
            high = mid
    start = low
    high = len(words)
    while low < high:
        mid = low + (high - low) // 2
        if mid / fs <= vis_max:
            low = mid + 1
        else:
            high = mid
    count = low - start
    if count < 2:
        raise Refused("Zoom to at least two visible capture samples.")
    if count > MAX_TRACE:
        raise Refused("Zoom until at most 8192 capture samples are visible.")

    breaks = [False] * count
    if segment_starts is not None:
        for seam in segment_starts:
            if start < seam < start + count and 0 < seam < len(words):
                breaks[seam - start] = True
    elif segment_length > 1:
        for i in range(1, count):
            if (start + i + segment_offset) % segment_length == 0:
                breaks[i] = True
    record_breaks = sum(1 for i in range(1, len(breaks)) if breaks[i])

    lanes = {}
    for lane in range(lane_count):
        bit = 1 << lane
        if (lane_mask & bit) == 0:
            continue
        lanes[lane] = [1.0 if (words[start + i] & bit) else 0.0 for i in range(count)]
    times = [(start + i) / fs for i in range(count)]
    return {"start": start, "count": count, "breaks": breaks,
            "record_breaks": record_breaks, "lanes": lanes,
            "lane_count": len(lanes), "times": times, "fs": fs}


def refused(fn):
    try:
        fn()
        return False
    except Refused:
        return True


print("=" * 70)
print("R598 — the engine's digital-lane law (the LA's path to the screen)")
print("=" * 70)

W = [0] * 1000
for i in range(1000):
    W[i] = (i & 0xF) | (0x10 if (i // 8) % 2 else 0)

# -------------------------------------------------------------------- L1
s = from_visible_words(W, 1000.0, 8, 0xFF, 0, 0, None, 0.010, 0.020)
check("L1 both endpoints are INCLUSIVE: 10 ms..20 ms at 1 kS/s keeps "
      "samples 10..20, which is eleven of them",
      s["start"] == 10 and s["count"] == 11
      and s["times"][0] == 0.010 and s["times"][-1] == 0.020,
      "start=%d count=%d" % (s["start"], s["count"]))

# -------------------------------------------------------------------- L2
# The source refuses to multiply the endpoints by fs. This is why.
# The first draft of this law used fs = 3 and claimed a divergence that
# does not exist -- (1/3)*3 is exactly 1.0 -- and the mirror failed it.
# A real divergence was then SEARCHED FOR, and the clearest one lands on
# this project's own board rate.
BOARD_FS = 3700.0
vis_min = 31 / BOARD_FS
by_multiply = int(vis_min * BOARD_FS)      # 30, not 31
s2 = from_visible_words([0] * 100, BOARD_FS, 1, 0x1, 0, 0, None, vis_min, 0.02)
check("L2 the window is searched on index/fs, NOT on time*fs — at the "
      "board's own 3700 Hz the two DISAGREE on sample 31",
      by_multiply == 30 and s2["start"] == 31
      and repr(vis_min * BOARD_FS) == "30.999999999999996",
      "multiply=%d start=%d product=%r" % (by_multiply, s2["start"], vis_min * BOARD_FS))
print("      GOLDEN (31/3700)*3700 = %r — index/fs picks 31, time*fs picks %d"
      % (vis_min * BOARD_FS, by_multiply))

# -------------------------------------------------------------------- L3
s3 = from_visible_words(W, 1000.0, 8, 0xFF, 0, 0, None, 0.0, 0.015)
lane0 = s3["lanes"][0]
check("L3 a lane is the bit, nothing else: lane 0 of the counting bus "
      "alternates 0,1,0,1 and lane 4 flips every eight samples",
      lane0[:4] == [0.0, 1.0, 0.0, 1.0]
      and s3["lanes"][4][:9] == [0.0] * 8 + [1.0],
      str(lane0[:4]))

# -------------------------------------------------------------------- L4
s4 = from_visible_words(W, 1000.0, 8, 0b10100000, 0, 0, None, 0.0, 0.010)
check("L4 only the masked lanes become series — LaneCount is the mask's "
      "popcount, and the unselected lanes are absent, not blank",
      s4["lane_count"] == 2 and sorted(s4["lanes"].keys()) == [5, 7],
      str(sorted(s4["lanes"].keys())))

# -------------------------------------------------------------------- L5
seams = [0, 5, 12, 20, 999, 1500]
s5 = from_visible_words(W, 1000.0, 4, 0xF, 0, 0, seams, 0.010, 0.020)
marked = [i for i, b in enumerate(s5["breaks"]) if b]
check("L5 an explicit seam breaks the line only STRICTLY inside the "
      "window; index 0, the far seam and the out-of-range one are ignored",
      marked == [2, 10] and s5["record_breaks"] == 2,
      "marked=%s breaks=%d" % (marked, s5["record_breaks"]))
check("L5b RecordBreaks counts each seam ONCE, not once per displayed lane",
      s5["record_breaks"] == 2 and s5["lane_count"] == 4)

# -------------------------------------------------------------------- L6
s6 = from_visible_words(W, 1000.0, 2, 0x3, 8, 0, None, 0.010, 0.030)
marked6 = [i for i, b in enumerate(s6["breaks"]) if b]
check("L6 a uniform segment length seams on every multiple of itself, "
      "measured in ABSOLUTE capture indices (start+i), not window indices",
      marked6 == [6, 14] and s6["record_breaks"] == 2, str(marked6))
s6b = from_visible_words(W, 1000.0, 2, 0x3, 8, 2, None, 0.010, 0.030)
# First draft expected [4, 12] and forgot that i = 20 is still inside a
# 21-sample window. The mirror caught it.
check("L6b the offset shifts those seams by exactly itself",
      [i for i, b in enumerate(s6b["breaks"]) if b] == [4, 12, 20],
      str([i for i, b in enumerate(s6b["breaks"]) if b]))

# -------------------------------------------------------------------- L7
# An EMPTY explicit array is a statement, not a missing argument.
s7 = from_visible_words(W, 1000.0, 2, 0x3, 8, 0, [], 0.010, 0.030)
check("L7 an EMPTY seam array overrides the uniform length — explicit "
      "beats implicit, so the line is unbroken",
      s7["record_breaks"] == 0 and not any(s7["breaks"]))

# -------------------------------------------------------------------- L8
check("L8 the refusals, every one of them",
      refused(lambda: from_visible_words(None, 1000.0, 2, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words([1], 1000.0, 2, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 0.0, 2, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, -5.0, 2, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, float("nan"), 2, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 0, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 17, 0x3, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0x0, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0xFF, 0, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0x3, -1, 0, None, 0.0, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0x3, 0, 0, None, 0.01, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0x3, 0, 0, None, 0.02, 0.01))
      and refused(lambda: from_visible_words(W, 1000.0, 2, 0x3, 0, 0, None,
                                             float("nan"), 0.01)))
check("L8b a window holding fewer than two samples is refused by name",
      refused(lambda: from_visible_words(W, 1000.0, 2, 0x3, 0, 0, None, 0.0100, 0.0105)))
check("L8c a mask bit above laneCount is unauthorized, even though the "
      "word carries it",
      refused(lambda: from_visible_words(W, 1000.0, 4, 0x1F, 0, 0, None, 0.0, 0.01)))

# -------------------------------------------------------------------- L9
big = [0] * 20000
check("L9 more than 8192 visible samples is refused, never cropped silently",
      refused(lambda: from_visible_words(big, 1000.0, 1, 0x1, 0, 0, None, 0.0, 10.0))
      and from_visible_words(big, 1000.0, 1, 0x1, 0, 0, None,
                             0.0, 8.191)["count"] == 8192)

print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), N[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % N[0])
raise SystemExit(0)
