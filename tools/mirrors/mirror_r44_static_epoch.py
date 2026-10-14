#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R44 — the S15 round: the static mirror's cursor read (S10-03's
consumer, the FFT analyzer's A/B readout).

THE DISEASE (S10-03, confirmed on the tree): MirrorStaticLocked — the
SetLineData path — sets the uniform grid, the linear flag, the count,
and then EMPTIES the epoch table («the static mirror is linear — no
epochs», R282ac). But TryGetDrawnValueAtLocked returns false the
moment epochs.Count == 0 — the read walks the table. So every cursor
read on a STATIC chart missed: the FFT analyzer's A/B readout showed
"dB-less" positions («A 1.2 kHz · B 3.4 kHz · Δf 2.2 kHz», the level
columns never filled), forever, on every static spectrum — while the
scope's streamed charts read fine (the append path mints an epoch per
contiguous grid).

THE LAW: the static mirror is linear AND COMPLETE — it publishes ONE
whole epoch {Start=0, X0=x0, Dx=dx}. The read's own doc always said
"static = the decimated trace"; the epoch walk now finds it. Consumers
re-adjudicated: the scope-only paths (BeginStreamRenderPass's anchor,
StreamOldestX) never run on static charts and the epoch-pool copies
early-out on _gridLinear; TryGetSample's linear branch is untouched;
MirrorX's walk returns the same x as the legacy fallback.

Ends with RESULT: PASS only if ALL laws hold.
"""
import sys

LINE = 0


class MirrorLine:
    """The faithful per-line state of SimpleLineChart's mirror half."""

    def __init__(self):
        self.grid_uniform = False
        self.grid_linear = False
        self.grid_x0 = 0.0
        self.grid_dx = 0.0
        self.grid_total = 0
        self.grid_fifo_cap = 0
        self.mirror_y = None
        self.mirror_start = 0
        self.mirror_count = 0
        self.mirror_head = 0
        self.epochs = []   # list of dicts {Start, X0, Dx}

    # ---- the R44 law: one whole epoch names the static grid ----
    def mirror_static(self, ys, x0, dx, r44_law=True):
        self.grid_uniform = True
        self.grid_linear = True
        self.grid_x0 = x0
        self.grid_dx = dx
        self.grid_total = len(ys)
        self.grid_fifo_cap = 0
        self.mirror_y = ys
        self.mirror_start = 0
        self.mirror_count = len(ys)
        self.mirror_head = 0
        self.epochs = []
        if r44_law:
            self.epochs.append({"Start": 0, "X0": x0, "Dx": dx})

    def invalidate(self):
        self.grid_uniform = False
        self.grid_linear = False
        self.grid_total = 0
        self.mirror_count = 0
        self.mirror_head = 0
        self.mirror_start = 0
        self.epochs = []

    def epoch_end(self, ei):
        return self.epochs[ei + 1]["Start"] if ei + 1 < len(self.epochs) \
            else self.grid_total

    def try_get_sample(self, g):
        if g < self.mirror_start or g >= self.mirror_start + self.mirror_count:
            return None
        if self.grid_linear:
            return self.mirror_y[g - self.mirror_start]
        slot = (self.mirror_head + (g - self.mirror_start)) % len(self.mirror_y)
        return self.mirror_y[slot]

    def try_get_drawn_value_at(self, t):
        """The faithful port of TryGetDrawnValueAtLocked."""
        if not self.grid_uniform:
            return None
        total = self.grid_total
        if total == 0:
            return None
        dx = self.grid_dx
        if dx <= 0:
            return None
        visible_lo = total - min(total, self.grid_fifo_cap) \
            if self.grid_fifo_cap > 0 else 0
        if visible_lo < self.mirror_start:
            visible_lo = self.mirror_start
        if len(self.epochs) == 0:
            return None   # THE DISEASE: the empty table always missed
        for ei in range(len(self.epochs) - 1, -1, -1):
            ep = self.epochs[ei]
            if ep["Dx"] <= 0:
                continue
            e_last = min(self.epoch_end(ei) - 1, total - 1)
            if e_last < max(ep["Start"], visible_lo):
                continue
            if t < ep["X0"]:
                continue
            x_last = ep["X0"] + (e_last - ep["Start"]) * ep["Dx"]
            if t > x_last:
                return None   # past the epoch's end: a hole — honest miss
            pos = ep["Start"] + (t - ep["X0"]) / ep["Dx"]
            if pos < visible_lo or pos > total - 1:
                return None
            i0 = int(pos // 1)
            if i0 < visible_lo:
                i0 = visible_lo
            i1 = min(i0 + 1, e_last)
            frac = pos - i0
            y0 = self.try_get_sample(i0)
            if y0 is None:
                return None
            if i1 == i0 or frac <= 0:
                return y0
            y1 = self.try_get_sample(i1)
            if y1 is None:
                return None
            return y0 + (y1 - y0) * frac
        return None


def check(failures):
    # ---- (1) the disease itself: the OLD law (clear-only) misses ----
    line = MirrorLine()
    ys = [10.0 * i for i in range(100)]      # a ramp: y = 10*i
    line.mirror_static(ys, 5.0, 0.25, r44_law=False)
    if line.try_get_drawn_value_at(5.0) is not None:
        failures.append("the fixture is not the disease (the clear-only "
                        "table must miss at every t)")
    if len(line.epochs) != 0:
        failures.append("the clear-only fixture must leave the table empty")

    # ---- (2) THE LAW: one epoch, the read works everywhere ----
    line.mirror_static(ys, 5.0, 0.25, r44_law=True)
    if len(line.epochs) != 1 or line.epochs[0] != \
            {"Start": 0, "X0": 5.0, "Dx": 0.25}:
        failures.append("the static mirror must publish exactly ONE epoch "
                        "{0, x0, dx}: %r" % (line.epochs,))
    v = line.try_get_drawn_value_at(5.0)            # x0 -> y[0]
    if v != 0.0:
        failures.append("the read at x0 must return y[0]=0.0, got %r" % (v,))
    v = line.try_get_drawn_value_at(5.0 + 0.25 * 99)  # xLast -> y[99]
    if v != 990.0:
        failures.append("the read at xLast must return y[99]=990.0, got %r" % (v,))
    v = line.try_get_drawn_value_at(5.0 + 0.25 * 3.5)  # between 3 and 4
    if v != 35.0:
        failures.append("the interpolated read must blend exactly (35.0), "
                        "got %r" % (v,))
    if line.try_get_drawn_value_at(5.0 - 0.25) is not None:
        failures.append("before x0: the honest miss")
    if line.try_get_drawn_value_at(5.0 + 0.25 * 99.5) is not None:
        failures.append("past xLast: the honest miss (no extrapolation)")

    # ---- (3) re-publish: no stale stacking, the new data owns the read ----
    ys2 = [-2.0] * 50
    line.mirror_static(ys2, 100.0, 1.0, r44_law=True)
    if len(line.epochs) != 1:
        failures.append("a re-publish must REPLACE the epoch (no stacking): "
                        "%d epochs" % len(line.epochs))
    v = line.try_get_drawn_value_at(120.0)
    if v != -2.0:
        failures.append("after a re-publish the read must ride the NEW grid "
                        "(-2.0), got %r" % (v,))
    if line.try_get_drawn_value_at(5.0) is not None:
        failures.append("the OLD grid's x must miss after a re-publish")

    # ---- (4) the consumer law: the FFT analyzer's A/B readout fills ----
    # a 4096-pt spectrum, bin rate fs/N — the readout's own call shape
    n = 4096
    fs = 1_000_000.0
    spec = [-60.0 - 40.0 * (i / n) for i in range(n)]   # a falling floor
    line.mirror_static(spec, 0.0, fs / n, r44_law=True)
    has_a = line.try_get_drawn_value_at(1000.0) is not None
    has_b = line.try_get_drawn_value_at(2000.0) is not None
    if not (has_a and has_b):
        failures.append("the FFT readout's A/B columns must FILL on a "
                        "static spectrum (the S15 consumer)")
    v = line.try_get_drawn_value_at(1000.0)
    want = -60.0 - 40.0 * (1000.0 / (fs / n) / n)
    if v is None or abs(v - want) > 1e-9:
        failures.append("the A column must read the true bin level (%r vs "
                        "%r)" % (v, want))

    # ---- (5) the invalidate law: ClearLine still kills the read ----
    line.invalidate()
    if line.try_get_drawn_value_at(1000.0) is not None:
        failures.append("after InvalidateMirror the read must miss")

    # ---- (6) the streamed contrast: the epoch walk's hole law intact ----
    line2 = MirrorLine()
    # two contiguous grids with a hole between them (the stream shape)
    line2.grid_uniform = True
    line2.grid_linear = False
    line2.grid_total = 300
    line2.grid_fifo_cap = 0
    line2.grid_dx = 1.0
    ring = [0.0] * 512
    for i in range(300):
        ring[i] = float(i)
    line2.mirror_y = ring
    line2.mirror_start = 0
    line2.mirror_count = 300
    line2.mirror_head = 0
    line2.epochs = [
        {"Start": 0, "X0": 0.0, "Dx": 1.0},
        {"Start": 200, "X0": 1000.0, "Dx": 1.0},
    ]
    if line2.try_get_drawn_value_at(50.0) != 50.0:
        failures.append("the streamed contrast: the older epoch must read")
    if line2.try_get_drawn_value_at(1050.0) != 250.0:
        failures.append("the streamed contrast: the newer epoch must read "
                        "its own ring slot (250.0)")
    if line2.try_get_drawn_value_at(500.0) is not None:
        failures.append("the streamed contrast: the HOLE must miss (the "
                        "epoch law intact)")
    # static AFTER streamed: the epoch table is replaced whole
    line2.mirror_static([7.0] * 10, 0.0, 2.0, r44_law=True)
    if len(line2.epochs) != 1 or line2.try_get_drawn_value_at(500.0) is not None:
        failures.append("a static publish after a streamed one must REPLACE "
                        "the table (the old stream epochs must not linger)")

    # ---- (7) the parametric law unchanged: non-uniform refuses ----
    line3 = MirrorLine()
    line3.grid_uniform = False
    if line3.try_get_drawn_value_at(0.0) is not None:
        failures.append("the X-Y (parametric) readout must stay an honest "
                        "miss — the R44 law touches uniform grids only")


def main():
    failures = []
    check(failures)
    if failures:
        print("MIRROR R44 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R44 mirror: the static mirror publishes ONE whole epoch "
          "{Start=0, X0, Dx} — the cursor read walks it (the read at x0 "
          "and xLast exact, the between-samples blend exact, the honest "
          "misses before/after preserved, a re-publish replaces without "
          "stacking, the FFT analyzer's A/B columns FILL on a static "
          "spectrum, ClearLine still kills the read, the streamed hole "
          "law is intact, and a static publish after a streamed one "
          "replaces the table whole) — the clear-only table (the disease) "
          "missed at every t")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
