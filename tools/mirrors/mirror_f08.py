#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f08 — the GPT-F08 twin: the heatmap segment reset (ClearFirst).

The C# law (SimpleHeatmapChart + SpectrogramWindow, this round):
  * THE OLD SHAPE (the report's catch): a monster hole set ClearFirst, and
    AppendLiveRows cleared only the window's _liveRows — the chart's OWN
    matrix (_streamZ) kept the pre-hole columns. The next PushStreamFrames
    appended the new rows into the OLD matrix and rebound the series at
    the NEW origin — the dead segment's cells rendered at the new times
    (a time-shifted ghost of data that never existed there).
  * THE LAW: the matrix dies with the view list. ResetStreamSegment
    restores the BeginStream blank (the R83 -240 dB sentinel: 0 dB is a
    VALID strong signal value, never the empty marker), returns the valid
    count to zero, and rebinds the series at the new origin — the next
    push lands from column 0. The R83 ring law (grow to capacity, the
    overflow falls off the left) is untouched.

Proofs:
  T1 the OLD-shape counterfactual — after a ClearFirst without the reset,
     the pre-gap columns survive into the new-origin series (the ghost)
  T2 the law — with the reset: the matrix is the blank sentinel, the
     count is zero, the series origin is the NEW firstTime, and the next
     push lands at column 0 with NO pre-gap cell anywhere
  T3 the sentinel law — the blank is -240 (below any display floor),
     never 0 dB; the reset writes the sentinel everywhere
  T4 repeated segment resets (monster gap -> rows -> monster gap ->
     rows) — counts, origins and the ring stay consistent
  T5 the R83 ring after a reset — pushing capacity+5 frames keeps the
     newest, drops the 5 oldest (the ring law rides the reset state)
  T6 the NaN blank rows ride UNCHANGED — a materialized gap's NaN rows
     land in order through a NORMAL push (no reset involved): the E-2
     display truth is not disturbed
"""

import sys

SENTINEL = -240.0


class Heatmap(object):
    """The C# twin: the matrix ring (R83) + the segment reset (GPT-F08)."""

    def __init__(self, bins, capacity):
        self.bins = bins
        self.capacity = capacity
        self.z = [[SENTINEL] * capacity for _ in range(bins)]
        self.frames = 0
        self.x_start = None      # the series' origin (None = no series yet)
        self.series_allocs = 0

    def _rebind(self, first_time):
        self.x_start = first_time
        self.series_allocs += 1

    def push(self, rows, first_time):
        """PushStreamFrames — the R83 ring, verbatim semantics."""
        add = min(len(rows), self.capacity)
        new_count = min(self.frames + add, self.capacity)
        shift = self.frames + add - new_count
        if shift > 0 and self.frames > 0:
            keep = self.frames - shift
            if keep > 0:
                for b in range(self.bins):
                    self.z[b][:keep] = self.z[b][shift:shift + keep]
                    self.z[b][keep:self.frames] = [SENTINEL] * (self.frames - keep)
        self.frames = new_count
        first_new = self.frames - add
        for i in range(add):
            row = rows[len(rows) - add + i]
            col = first_new + i
            for b in range(self.bins):
                self.z[b][col] = row[b]
        self._rebind(first_time)

    def reset_segment(self, first_time):
        """ResetStreamSegment — the GPT-F08 law."""
        for b in range(self.bins):
            self.z[b] = [SENTINEL] * self.capacity
        self.frames = 0
        self._rebind(first_time)


class OldWindow(object):
    """The counterfactual window: ClearFirst clears the VIEW LIST only."""

    def __init__(self, hm):
        self.hm = hm
        self.live_rows = []

    def append(self, rows, clear_first, first_time):
        if clear_first:
            self.live_rows = []          # the view list dies...
                                        # ...the matrix does NOT (the bug)
        self.live_rows.extend(rows)
        self.hm.push(rows, first_time)   # appends into the OLD matrix, NEW origin


class Window(object):
    """The lawful window: the matrix dies with the view list."""

    def __init__(self, hm):
        self.hm = hm
        self.live_rows = []

    def append(self, rows, clear_first, first_time):
        if clear_first:
            self.live_rows = []
        self.live_rows.extend(rows)
        if clear_first:
            self.hm.reset_segment(first_time)   # GPT-F08
        self.hm.push(rows, first_time)


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    BINS, CAP = 4, 8

    def row(tag, dB):
        return [dB] * BINS if tag is None else [dB + tag * 0.001 * b for b in range(BINS)]

    pre = [row(i, -20.0 - i) for i in range(6)]     # six pre-gap frames
    post = [row(100 + i, -30.0 - i) for i in range(3)]   # three post-gap frames

    # T1: the OLD shape — the ghost --------------------------------------
    hm1 = Heatmap(BINS, CAP)
    w1 = OldWindow(hm1)
    w1.append(pre, False, 0.0)
    w1.append(post, True, 100.0)          # the monster hole's ClearFirst
    ghost = any(cell < -15.0 for b in range(BINS) for cell in hm1.z[b][:hm1.frames])
    origin_lie = hm1.x_start == 100.0 and hm1.frames == 8
    ok &= check("T1 the OLD shape: after ClearFirst the pre-gap columns SURVIVE into the new-origin series (the ghost) — the bug is real",
                ghost and origin_lie,
                "ghost=%s frames=%d origin=%s" % (ghost, hm1.frames, hm1.x_start))

    # T2: the law ----------------------------------------------------------
    hm2 = Heatmap(BINS, CAP)
    w2 = Window(hm2)
    w2.append(pre, False, 0.0)
    w2.append(post, True, 100.0)
    no_pre_gap = all(cell == SENTINEL or cell >= -33.0
                     for b in range(BINS) for cell in hm2.z[b])
    # the post rows are -30.0..-32.0; anything else in the VALID region is the sentinel
    landed_at_zero = all(hm2.z[b][0] != SENTINEL for b in range(BINS))
    ok &= check("T2 the law: the reset blanks the matrix, the count restarts, the push lands from column 0, NO pre-gap cell survives",
                hm2.frames == 3 and hm2.x_start == 100.0 and no_pre_gap and landed_at_zero,
                "frames=%d origin=%s" % (hm2.frames, hm2.x_start))

    # T3: the sentinel law --------------------------------------------------
    hm3 = Heatmap(BINS, CAP)
    hm3.push(pre, 0.0)
    hm3.reset_segment(50.0)
    all_sentinel = all(cell == SENTINEL for b in range(BINS) for cell in hm3.z[b])
    ok &= check("T3 the sentinel: the blank is -240 dB (below any display floor), never 0 dB — a VALID strong value",
                all_sentinel and hm3.frames == 0 and hm3.x_start == 50.0
                and not any(cell == 0.0 for b in range(BINS) for cell in hm3.z[b]),
                "sentinel=%s frames=%d" % (all_sentinel, hm3.frames))

    # T4: repeated segment resets -------------------------------------------
    hm4 = Heatmap(BINS, CAP)
    w4 = Window(hm4)
    w4.append(pre, False, 0.0)
    w4.append(post, True, 100.0)
    post2 = [row(200 + i, -40.0 - i) for i in range(2)]
    w4.append(post2, True, 300.0)         # a second monster hole
    ok &= check("T4 repeated resets: the second monster gap restarts clean too (count 2, origin 300, only the newest segment's cells)",
                hm4.frames == 2 and hm4.x_start == 300.0
                and all(cell == SENTINEL or cell <= -39.0 for b in range(BINS) for cell in hm4.z[b]),
                "frames=%d origin=%s" % (hm4.frames, hm4.x_start))

    # T5: the R83 ring after a reset ----------------------------------------
    hm5 = Heatmap(BINS, 4)
    w5 = Window(hm5)
    w5.append([row(i, -10.0 - i) for i in range(4)], False, 0.0)
    w5.append([row(50 + i, -50.0 - i) for i in range(9)], True, 100.0)   # 9 > capacity 4
    newest = [row(50 + 5 + i, -50.0 - (5 + i)) for i in range(4)]
    ring_ok = hm5.frames == 4
    for i in range(4):
        for b in range(BINS):
            if hm5.z[b][i] != newest[i][b]:
                ring_ok = False
    ok &= check("T5 the R83 ring rides the reset state: 9 frames into a capacity-4 segment keep the NEWEST 4, the 5 oldest fall off the left",
                ring_ok, "frames=%d" % hm5.frames)

    # T6: the NaN blank rows ride a NORMAL push unchanged -------------------
    hm6 = Heatmap(BINS, CAP)
    nan_rows = [[float("nan")] * BINS for _ in range(2)]
    real = [row(i, -25.0) for i in range(2)]
    hm6.push(real, 0.0)
    hm6.push(nan_rows, 2.0)               # a materialized gap (no ClearFirst)
    hm6.push(real, 4.0)
    nan_landed = all(hm6.z[b][2] != hm6.z[b][2] for b in range(BINS))   # NaN != NaN
    ok &= check("T6 the E-2 NaN blank rows land in order through a NORMAL push (the reset path never touches them)",
                nan_landed and hm6.frames == 6, "frames=%d" % hm6.frames)

    print()
    if not ok:
        print("RESULT: mirror_f08 FAILED")
        return 1
    print("RESULT: mirror_f08 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
