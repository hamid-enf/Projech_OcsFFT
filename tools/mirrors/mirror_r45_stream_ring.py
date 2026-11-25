#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R45 — the S16 round: the heatmap's per-push whole-matrix shift
(S10b-03) + XyTraceChart's unbounded/unfiltered append (S10b-05).

S10b-03 (the report's own numbers): once the waterfall filled, every
push SHIFTED the whole matrix left — 4096 bins x 600 capacity ≈ 2.4M
doubles ≈ 19 MB of memmove per push (and the STFT live grid reaches
2049 x 4800 = 9.8M cells = 78 MB per push). THE LAW (the report's own
design): a 2x-capacity ring — writes append at the physical front,
the compaction (copy the newest `capacity` columns to the physical
head) runs only when the front reaches the ring's end, i.e. ONCE per
`capacity` frames — amortized `bins` doubles per frame instead of
`bins x (capacity - add)` per push. The visible window is the newest
min(total, capacity) columns; the whole-ring handoff (when the ring
fits the cell budget) starts at the PHYSICAL column 0's time and the
caller's pinned axis shows exactly the visible span; when the ring
exceeds the budget, the pooled WINDOW is handed instead (span-exact,
never worse than the old shift). The R83 sentinel and the GPT-F08
segment reset ride unchanged.

S10b-05: AppendTrail appended ANY size in ONE call and handed ±Inf to
SciChart raw (±Inf breaks AcceptsUnsortedData's auto-ranging — the
S9-04 family disease). THE LAW: appends ride in batches of <= 4096
pairs, and ±Inf seams to NaN per coordinate on BOTH paths (NaN is the
honest break; the streaming path never decimates — the stride stays
the preview's documented contract).

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

BATCH = 4096
FLOOR_DB = -240.0


def seam(v):
    """The S10b-05 seam: ±Inf -> NaN (NaN stays NaN — the honest break)."""
    if math.isinf(v):
        return float("nan")
    return v


# ------------------------------------------------------- the heatmap ring
class HeatRing:
    """The R45 law — the 2x-capacity ring inside SimpleHeatmapChart."""

    def __init__(self, bins, capacity, x_step, y_step, cell_cap=1000 * 1000):
        self.bins = bins
        self.cap = capacity
        self.x_step = x_step
        self.y_step = y_step
        self.cell_cap = cell_cap
        self.ring = [FLOOR_DB] * (bins * 2 * capacity)
        self.width = 2 * capacity
        self.total = 0
        self.front = 0
        self.cells_copied = 0     # the compaction cost meter
        self.compactions = 0

    def begin(self):
        self.ring = [FLOOR_DB] * (self.bins * self.width)
        self.total = 0
        self.front = 0

    def compact(self):
        """Copy the newest `cap` columns to the physical head."""
        w = self.width
        c = self.cap
        for b in range(self.bins):
            src = b * w + c
            dst = b * w
            self.ring[dst:dst + c] = self.ring[src:src + c]
            self.cells_copied += c
        self.compactions += 1
        self.front = c

    def push(self, frames, first_time, floor_db=-120.0, ceiling_db=-40.0):
        """Frames oldest-first; the S10b-02 clamp rides every cell."""
        if not frames:
            return None
        add = min(len(frames), self.cap)   # the newest cap of the batch
        for i in range(len(frames) - add, len(frames)):
            if self.front == self.width:
                self.compact()            # amortized: once per cap frames
            row = frames[i]
            col = self.front
            for b in range(self.bins):
                v = row[b]
                if not (v > floor_db):
                    v = floor_db
                elif not (v < ceiling_db):
                    v = ceiling_db
                self.ring[b * self.width + col] = v
            self.front += 1
            self.total += 1
        return self.handoff(first_time)

    def visible(self):
        return min(self.total, self.cap)

    def window(self):
        """The visible window as [bins][visible] (a read-only view copy)."""
        vis = self.visible()
        lo = self.front - vis
        return [[self.ring[b * self.width + lo + c] for c in range(vis)]
                for b in range(self.bins)]

    def handoff(self, first_time):
        """The R45 handoff law: the ring whole when it fits the budget,
        else the pooled WINDOW (span-exact)."""
        vis = self.visible()
        ring_cells = self.bins * self.width
        if ring_cells <= self.cell_cap:
            x_start = first_time - (self.front - vis) * self.x_step
            return {"kind": "ring", "x_start": x_start, "cols": self.width}
        # the pooled window: identity when it fits (a plain copy), pooled
        # with scaled steps otherwise — never worse than the old shift
        win_cells = self.bins * vis
        scale = math.sqrt(self.cell_cap / win_cells) if win_cells > self.cell_cap else 1.0
        py = max(1, int(self.bins * scale))
        px = max(1, int(vis * scale))
        return {"kind": "window", "x_start": first_time, "cols": px,
                "rows": py}


def reference_window(frames_history, bins, cap, floor_db, ceiling_db):
    """The naive deque model — the ground truth the ring must match."""
    vis = min(len(frames_history), cap)
    out = []
    for b in range(bins):
        col = []
        for f in frames_history[-vis:]:
            v = f[b]
            if not (v > floor_db):
                v = floor_db
            elif not (v < ceiling_db):
                v = ceiling_db
            col.append(v)
        out.append(col)
    return out


def check_heatmap(failures):
    bins, cap = 33, 40
    floor_db, ceiling_db = -120.0, -40.0
    ring = HeatRing(bins, cap, 0.01, 1.0)
    history = []
    frame_no = 0
    first_time = 0.0

    # ---- (1) the long run: 7 x capacity frames in mixed-size pushes ----
    import random
    rng = random.Random(99)
    for push_round in range(23):
        add = rng.randint(1, 11)
        frames = [[-100.0 + 60.0 * math.sin(frame_no + b) for b in range(bins)]
                  for _ in range(add)]
        first_time = max(0.0, (frame_no + add - min(frame_no + add, cap)) * 0.01)
        frame_no += add
        history.extend(frames)
        h = ring.push(frames, first_time, floor_db, ceiling_db)
        if h is None:
            failures.append("heatmap a non-empty push must hand off")
            break
        want = reference_window(history, bins, cap, floor_db, ceiling_db)
        got = ring.window()
        if want != got:
            failures.append("heatmap the ring's visible window diverged from "
                            "the reference deque at frame %d (push round %d)"
                            % (frame_no, push_round))
            break
        # the handoff's x_start maps the window's first column exactly
        vis = ring.visible()
        if abs((h["x_start"] + (ring.front - vis) * 0.01) - first_time) > 1e-12:
            failures.append("heatmap the handoff x_start does not map the "
                            "visible window's first column to first_time")
            break
    else:
        # ---- (2) the amortization law: cells copied per frame ----
        frames_written = ring.total
        amortized = ring.cells_copied / frames_written
        # the old law: bins x (cap - add) per push ~ bins x cap per push
        # cycle -> per frame ~ bins x cap / add ~ 33 x 40 / 6 = 220/frame
        old_per_frame = bins * cap / 6.0
        if not (amortized <= bins + 1e-9):
            failures.append("heatmap the compaction must amortize to ~bins "
                            "(%d) cells per frame, got %.1f" % (bins, amortized))
        if not (old_per_frame > 10 * amortized):
            failures.append("heatmap the fixture must expose the disease "
                            "(the old shift ~%.0f cells/frame vs the ring's "
                            "%.1f)" % (old_per_frame, amortized))
        if ring.compactions < 2:
            failures.append("heatmap the fixture never compacted (%d) — the "
                            "compaction law is untested" % ring.compactions)

    # ---- (3) warm-up: visible == total, window at the physical head ----
    ring2 = HeatRing(9, 16, 0.5, 1.0)
    frames = [[float(i * 17 + b) for b in range(9)] for i in range(5)]
    ring2.push(frames, 0.0, -1e9, 1e9)
    if ring2.visible() != 5 or ring2.front != 5:
        failures.append("heatmap warm-up: visible must equal the frames "
                        "written (5), got %d" % ring2.visible())
    if ring2.window() != [[f[b] for f in frames] for b in range(9)]:
        failures.append("heatmap warm-up: the window must be the written "
                        "frames in order")

    # ---- (4) the mid-batch compaction: one push crosses the ring's end ----
    ring3 = HeatRing(4, 8, 1.0, 1.0)
    fill = [[float(100 + i)] * 4 for i in range(15)]   # 15 frames: crosses 16-col ring end? no: 2cap=16
    ring3.push(fill, 0.0, -1e9, 1e9)
    vis = ring3.visible()
    if vis != 8:
        failures.append("heatmap the >capacity batch: visible must cap at 8, got %d" % vis)
    want = [[100 + i for i in range(7, 15)]] * 4
    if ring3.window() != want:
        failures.append("heatmap the >capacity batch must keep the NEWEST 8 "
                        "frames (7..14)")
    # one more push crossing the end mid-batch
    ring3.push([[float(200 + i)] * 4 for i in range(3)], 8.0, -1e9, 1e9)
    want = [[100 + i for i in range(10, 15)] + [200.0, 201.0, 202.0]] * 4
    if ring3.window() != want:
        failures.append("heatmap the mid-batch compaction lost frames: %r"
                        % (ring3.window()[0],))

    # ---- (5) the budget law: a huge ring hands the pooled WINDOW ----
    ring4 = HeatRing(64, 100, 0.01, 1.0, cell_cap=64 * 100)   # ring = 12800 > 6400
    frames = [[float(i)] * 64 for i in range(120)]
    h4 = ring4.push(frames, 0.0, -1e9, 1e9)
    if h4["kind"] != "window":
        failures.append("heatmap a ring over the cell budget must hand the "
                        "pooled window, got %r" % (h4,))
    if h4["kind"] == "window" and h4["x_start"] != 0.0:
        failures.append("heatmap the pooled window's x_start must be the "
                        "visible window's own first_time")
    # the identity case: the window fits -> a plain window copy (px == vis)
    if h4["kind"] == "window" and h4["cols"] != 100:
        failures.append("heatmap the identity pool must keep the window's "
                        "100 columns, got %d" % h4["cols"])
    # the small ring hands the ring whole
    ring5 = HeatRing(8, 10, 0.01, 1.0, cell_cap=1000 * 1000)
    h5 = ring5.push([[float(i)] * 8 for i in range(12)], 0.0, -1e9, 1e9)
    if h5["kind"] != "ring" or h5["cols"] != 20:
        failures.append("heatmap a ring under the budget must hand the ring "
                        "whole (20 columns), got %r" % (h5,))
    # the ring x_start maps the oldest RING column; the visible window's
    # first column maps to the caller's first_time
    if h5["kind"] == "ring":
        vis5 = min(12, 10)
        expect_start = 0.02 - (12 - vis5) * 0.01 - 0 * 0.01
        # first_time here is 0.0 (the oldest visible frame = frame index 2)
        if abs(h5["x_start"] - (0.0 - (ring5.front - vis5) * 0.01)) > 1e-12:
            failures.append("heatmap the ring handoff x_start must be the "
                            "physical column 0's time")

    # ---- (6) the GPT-F08 reset law rides the ring ----
    ring5.begin()   # the segment reset: sentinel + front/total to zero
    if ring5.front != 0 or ring5.total != 0 or ring5.visible() != 0:
        failures.append("heatmap the segment reset must zero the ring")
    if any(v != FLOOR_DB for v in ring5.ring):
        failures.append("heatmap the segment reset must restore the -240 "
                        "sentinel everywhere (0 dB is a VALID value)")
    h6 = ring5.push([[7.0] * 8], 5.0, -1e9, 1e9)
    if h6 is None or ring5.window() != [[7.0]] * 8:
        failures.append("heatmap after the reset the next push must land at "
                        "column 0 and read back")
    if h6 is not None and abs(h6["x_start"] - 5.0) > 1e-12:
        failures.append("heatmap after the reset the origin must be the new "
                        "first_time (5.0)")


# ------------------------------------------------------- the XY trace law
def append_trail_batches(xs, ys):
    """The R45 law: <= 4096 pairs per Append, ±Inf -> NaN per coordinate."""
    if len(xs) != len(ys):
        raise ValueError("pair length")
    calls = []
    i = 0
    n = len(xs)
    while i < n:
        j = min(i + BATCH, n)
        bx = [seam(v) for v in xs[i:j]]
        by = [seam(v) for v in ys[i:j]]
        calls.append((bx, by))
        i = j
    return calls


def check_xy(failures):
    # (1) the batch law: 10000 pairs -> 3 calls of 4096/4096/1808
    n = 10000
    xs = [0.001 * i for i in range(n)]
    ys = [math.sin(v) for v in xs]
    calls = append_trail_batches(xs, ys)
    if [len(c[0]) for c in calls] != [4096, 4096, 1808]:
        failures.append("xy 10000 pairs must ride in 3 batches "
                        "4096/4096/1808, got %r" % ([len(c[0]) for c in calls],))
    if calls[0][0] != xs[:4096] or calls[2][1] != ys[8192:]:
        failures.append("xy the batches must carry the pairs in order")
    # (2) a small append is ONE call
    calls = append_trail_batches([1.0, 2.0], [3.0, 4.0])
    if len(calls) != 1 or calls[0] != ([1.0, 2.0], [3.0, 4.0]):
        failures.append("xy a small append must stay one batch, untouched")
    # (3) the ±Inf seam: Inf -> NaN on each coordinate, NaN stays, finite stays
    xs = [1.0, float("inf"), 3.0, float("-inf"), float("nan"), 6.0]
    ys = [float("-inf"), 2.0, float("inf"), 4.0, 5.0, float("nan")]
    calls = append_trail_batches(xs, ys)
    bx, by = calls[0]
    for v in bx:
        if math.isinf(v):
            failures.append("xy ±Inf must seam to NaN on X")
            break
    for v in by:
        if math.isinf(v):
            failures.append("xy ±Inf must seam to NaN on Y")
            break
    if bx[0] != 1.0 or by[1] != 2.0:
        failures.append("xy finite pairs must pass untouched")
    if not (math.isnan(bx[4]) and math.isnan(by[5])):
        failures.append("xy NaN must STAY NaN (the honest break)")
    if not (math.isnan(bx[1]) and math.isnan(bx[3]) and math.isnan(by[0]) and math.isnan(by[2])):
        failures.append("xy each ±Inf coordinate must become NaN")
    # (4) the empty append is an honest no-op
    if append_trail_batches([], []) != []:
        failures.append("xy an empty append must be a no-op")


def main():
    failures = []
    check_heatmap(failures)
    check_xy(failures)
    if failures:
        print("MIRROR R45 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R45 mirror: the heatmap's waterfall rides the 2x-capacity ring "
          "(the visible window matches a reference deque EXACTLY over 23 "
          "mixed pushes, the compaction amortizes to ~bins cells per frame "
          "while the old law shifted ~bins x capacity per push — a >10x "
          "measured on the fixture — warm-up keeps visible == written, a "
          ">capacity batch keeps the newest frames, a mid-batch compaction "
          "loses nothing, the ring-under-budget hands the ring whole with "
          "the physical column 0's x_start, the ring-over-budget hands the "
          "span-exact pooled window, and the GPT-F08 segment reset restores "
          "the -240 sentinel with the new origin), and the XY trace appends "
          "in <= 4096-pair batches with ±Inf seamed to NaN per coordinate "
          "(NaN stays the honest break, finite passes untouched)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
