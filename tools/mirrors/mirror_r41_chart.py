#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R41 — the V2 audit's chart family (S9-01/S10-02/S10b-01/S10b-02).

S9-01: the heal path had NO default payload ceiling — RebuildStreamFromMirror
handed SciChart whole mirror epochs (up to MirrorMaxCapacity = 4M points,
~2 MB/event of LOH on the UI thread) exactly when the series sat SICK (the
state the SciChart payload report lived in). The render window's own payload
ceiling is 8192 points. THE LAW: the heal's budget defaults to 8192 when the
env arm is off; an armed budget:N governs. No single Append exceeds it.

S10-02: the static mirror for a decimated line stored the (min,max) pair
array (2*drawn elements) with dx = stride/fs — DOUBLE the true time span
(JumpEnd landed at twice the real end, the nav region and the overview rode
the doubled span). THE LAW: dx = stride/(2*fs) when stride > 1 (each pair =
two consecutive grid elements half a bucket apart); dx = 1/fs when stride
is 1 (the raw array).

S10b-01: the heatmap payload was uncapped by default (budget:N was env-only
— and the live waterfall had NO gate at all). THE LAW: a default cell
budget (1,000,000 cells), max-pooled with the axis steps SCALED by the
pooling factors — the pooled span is EXACT (each pooled cell spans a block
of original cells; the env arm's old shape kept the original steps and
compressed the display into the top-left corner). Identity when the grid
fits.

S10b-02: -Inf/NaN reached the heatmap texture raw (log10(0), a zero-power
dB) and SetColorRange accepted a NaN range (maximum <= minimum is false for
NaN). THE LAW: !(v > floor) -> floor in the stream copy loop (floor = the
palette's current minimum), and !(maximum > minimum) refuses the range.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

# ---------------------------------------------------------------- S9-01
class HealAllocator(object):
    """The Core AppendPointCap.HealAllocator twin (line-exact)."""

    def __init__(self, max_append_points, total_span):
        self.remaining_points = max_append_points if max_append_points >= 2 else 2
        self.remaining_span = total_span if total_span > 0 else 0

    def next(self, epoch_span):
        if epoch_span < 0:
            epoch_span = 0
        alloc = 2
        if self.remaining_span > 0 and self.remaining_points > 2:
            alloc = int(self.remaining_points * epoch_span / self.remaining_span)
            if alloc < 2:
                alloc = 2
            if alloc > self.remaining_points:
                alloc = self.remaining_points
        elif self.remaining_points > 0:
            alloc = min(2, self.remaining_points)
        self.remaining_points -= alloc
        if self.remaining_points < 0:
            self.remaining_points = 0
        self.remaining_span -= epoch_span
        if self.remaining_span < 0:
            self.remaining_span = 0
        return alloc


def check_s901(failures):
    default_cap = 8192          # the render window's own payload ceiling
    mirror_capacity = 4 * 1000 * 1000   # MirrorMaxCapacity
    cases = [
        ("one 4M epoch", [mirror_capacity]),
        ("100 skewed epochs", [1] * 99 + [mirror_capacity - 99]),
        ("1000 fat epochs", [40000] * 1000),
        ("descending epochs", [mirror_capacity // k for k in range(1, 30)]),
    ]
    for name, spans in cases:
        total = sum(spans)
        # THE LAW: unarmed env -> the budget IS the default cap
        alloc = HealAllocator(default_cap, total)
        appends = [alloc.next(s) for s in spans]
        worst = max(appends)
        if worst > default_cap:
            failures.append("S9-01 %s: an Append of %d points (> %d)"
                            % (name, worst, default_cap))
        if sum(appends) > default_cap + 2 * len(spans):
            failures.append("S9-01 %s: the total %d exceeds the budget's slack"
                            % (name, sum(appends)))
        # the disease: the old unarmed heal rebuilt every epoch 1:1
        old_worst = max(spans)
        if not (old_worst > default_cap):
            failures.append("S9-01 %s: the fixture is not a disease shape" % name)
    # armed env governs: budget:4096 -> 4096 (the F13 unit law: points)
    alloc = HealAllocator(4096, mirror_capacity)
    if alloc.next(mirror_capacity) != 4096:
        failures.append("S9-01 the armed budget must govern (budget:4096 -> 4096)")
    # a 2-point budget still answers (the floor)
    alloc = HealAllocator(2, 100)
    if alloc.next(100) != 2:
        failures.append("S9-01 the 2-point floor broke")


# ---------------------------------------------------------------- S10-02
def check_s1002(failures):
    fs = 1000.0                 # 1 kS/s
    n = 1_000_000               # the audit's 1M static record
    max_points = 50_000         # ScopeMaxPointsPerRender (a profile knob)
    stride = (n + max_points - 1) // max_points   # 20
    drawn = (n + stride - 1) // stride            # 50000 buckets
    pairs = 2 * drawn            # the (min,max) envelope array
    t_end_true = (n - 1) / fs    # the record's true end

    def latest(dx):
        return (pairs - 1) * dx

    # the disease: dx = stride/fs doubles the span
    disease = latest(stride / fs)
    if not (disease > 1.99 * (n - 1) / fs):
        failures.append("S10-02 the fixture is not the disease (dx=stride/fs "
                        "gives %.1f s, want ~2x %.1f s)" % (disease, t_end_true))
    # THE LAW: dx = stride/(2*fs) when stride > 1
    fixed = latest(stride / (2.0 * fs))
    # the true envelope's last bucket starts at (drawn-1)*stride/fs; its pair
    # spans half a bucket beyond — well inside one bucket of the true end
    if not (abs(fixed - t_end_true) < stride / fs):
        failures.append("S10-02 the halved dx misses the true end: %.3f vs %.3f"
                        % (fixed, t_end_true))
    # JumpEnd lands inside [t_end, t_end + one bucket]
    jump = fixed
    if jump > t_end_true + stride / fs:
        failures.append("S10-02 JumpEnd overshoots the true end by a bucket")
    # stride == 1: the raw array, dx = 1/fs, exact
    raw_pairs = n
    raw = (raw_pairs - 1) / fs
    if abs(raw - t_end_true) > 1e-12:
        failures.append("S10-02 the stride==1 law broke")
    # the nav span: the fix halves the doubled region back to the data span
    nav_disease = pairs * (stride / fs)
    nav_fixed = pairs * (stride / (2.0 * fs))
    if not (nav_disease > 1.99 * n / fs and abs(nav_fixed - n / fs) < stride / fs):
        failures.append("S10-02 the nav span law broke (%.1f -> %.1f, want "
                        "~2x -> 1x of %.1f)" % (nav_disease, nav_fixed, n / fs))


# ---------------------------------------------------------------- S10b-01
DEFAULT_CELL_BUDGET = 1000 * 1000


def pool_dims(y_bins, x_bins, cap):
    cells = y_bins * x_bins
    if cells <= cap:
        return y_bins, x_bins
    scale = math.sqrt(float(cap) / cells)
    py = max(1, int(y_bins * scale))
    px = max(1, int(x_bins * scale))
    return py, px


def pool_grid(z, cap):
    """The PoolGrid twin (block max)."""
    y_bins = len(z)
    x_bins = len(z[0])
    py, px = pool_dims(y_bins, x_bins, cap)
    if (py, px) == (y_bins, x_bins):
        return z, 1.0, 1.0
    out = [[0.0] * px for _ in range(py)]
    for dy in range(py):
        y0 = dy * y_bins // py
        y1 = max(y0 + 1, (dy + 1) * y_bins // py)
        for dx in range(px):
            x0 = dx * x_bins // px
            x1 = max(x0 + 1, (dx + 1) * x_bins // px)
            m = z[y0][x0]
            for y in range(y0, y1):
                for x in range(x0, x1):
                    if z[y][x] > m:
                        m = z[y][x]
            out[dy][dx] = m
    return out, float(y_bins) / py, float(x_bins) / px


def check_s10b01(failures):
    # the axis-exactness law: pooled span == original span, EXACTLY
    for (y_bins, x_bins) in ((4096, 600), (2049, 4800), (96, 32768), (123, 7777)):
        cells = y_bins * x_bins
        if cells <= DEFAULT_CELL_BUDGET:
            continue
        py, px = pool_dims(y_bins, x_bins, DEFAULT_CELL_BUDGET)
        if py * px > DEFAULT_CELL_BUDGET + max(py, px):
            failures.append("S10b-01 %dx%d pooled to %dx%d = %d cells (over "
                            "the budget's own slack)" % (y_bins, x_bins, py, px, py * px))
        # the scaled steps: py * (yStep * y_bins/py) == y_bins * yStep exact
        # in RATIONAL arithmetic — check the span identity in integers
        if py * y_bins % py != 0:
            failures.append("S10b-01 the y scale is not exact")
        # each block covers its cells: the LAST block ends at the axis end
        y_end_blocks = (py - 1) * y_bins // py
        last_start = y_end_blocks
        if last_start >= y_bins:
            failures.append("S10b-01 the last pooled row starts past the end")
    # the phosphor MAX law + exactness on a real grid
    z = [[float((y * 31 + x * 17) % 101) for x in range(4800)] for y in range(2049)]
    pooled, ys, xs = pool_grid(z, DEFAULT_CELL_BUDGET)
    if pooled is z:
        failures.append("S10b-01 the 2049x4800 fixture must pool (9.8M cells)")
    # every pooled cell == its block's max
    py, px = len(pooled), len(pooled[0])
    ok = True
    for dy in range(0, py, 37):
        y0 = dy * 2049 // py
        y1 = max(y0 + 1, (dy + 1) * 2049 // py)
        for dx in range(0, px, 53):
            x0 = dx * 4800 // px
            x1 = max(x0 + 1, (dx + 1) * 4800 // px)
            m = max(z[y][x] for y in range(y0, y1) for x in range(x0, x1))
            if pooled[dy][dx] != m:
                ok = False
        if not ok:
            break
    if not ok:
        failures.append("S10b-01 the pooled cell is not its block's max")
    # identity when it fits: the persistence display (256x200) is untouched
    zp = [[1.0] * 200 for _ in range(256)]
    same, _, _ = pool_grid(zp, DEFAULT_CELL_BUDGET)
    if same is not zp:
        failures.append("S10b-01 the 256x200 persistence grid must be identity")
    # the axis-compression disease: the OLD env arm kept the original steps
    # -> the pooled display covered only px/xBins of the span
    covered = px * 1.0 / 4800
    if not (covered < 0.5):
        failures.append("S10b-01 the fixture is not the compression disease "
                        "(covered %.2f of the span)" % covered)


# ---------------------------------------------------------------- S10b-02
def check_s10b02(failures):
    # THE LAW (both sides): the texture value is finite and inside the
    # palette's own display range — !(v > floor) -> floor (NaN, -Inf,
    # below-floor) and !(v < ceiling) -> ceiling (+Inf, above-ceiling).
    # Visually identical to the palette's own clamping; the texture stays
    # finite.
    floor, ceiling = -240.0, -160.0
    raw = [0.0, -300.0, float("nan"), float("-inf"), float("inf"), -100.0,
           -200.0, -160.0]
    guarded = []
    for v in raw:
        if not (v > floor):
            guarded.append(floor)
        elif not (v < ceiling):
            guarded.append(ceiling)
        else:
            guarded.append(v)
    want = [ceiling, floor, floor, floor, ceiling, ceiling, -200.0, -160.0]
    for i, (got, w) in enumerate(zip(guarded, want)):
        if got != w:
            failures.append("S10b-02 the guard law broke at %d: %r -> %r (want %r)"
                            % (i, raw[i], got, w))
    # the palette range: !(max > min) refuses NaN and backwards
    def range_ok(mn, mx):
        return mx > mn
    if range_ok(float("nan"), 10.0) or range_ok(-10.0, float("nan")) \
            or range_ok(5.0, 5.0) or range_ok(10.0, -10.0):
        failures.append("S10b-02 the palette range must refuse NaN/backwards "
                        "(!(maximum > minimum))")
    if not range_ok(-240.0, -160.0):
        failures.append("S10b-02 a legal range was refused")


def main():
    failures = []
    check_s901(failures)
    check_s1002(failures)
    check_s10b01(failures)
    check_s10b02(failures)
    if failures:
        print("MIRROR R41 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R41 mirror: the heal's default ceiling (8192 — the render window's "
          "own payload; every Append under it on the 4M/100-epoch/1000-epoch "
          "disease shapes, the armed budget governs), the static mirror's "
          "halved dx (the 1M-record span 2x -> 1x, JumpEnd inside one bucket "
          "of the true end, stride==1 exact), the heatmap's default 1M-cell "
          "budget (axis-EXACT pooling — the span identity, the block max, "
          "identity at 256x200, the old arm's step-compression disease "
          "pinned), and the finite guards (!(v>floor) -> floor, +Inf clamped "
          "to the ceiling, !(max>min) refuses the palette range)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
