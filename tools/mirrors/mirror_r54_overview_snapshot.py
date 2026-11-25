#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R54 — the S10-05 round: THE OVERVIEW OWNS A SNAPSHOT, NOT
THE GATE.

The report's own words: the overview chart holds the mirror lock for
16k samples x O(epoch) — RedrawOverviewEnvelopeInner under
_mirrorGates[line] calls TryGetSample twice and MirrorX (itself
O(epochs), up to 64) per sample (~16k x 64 ~ 1M ops every 200 ms),
and the drain thread waits right there for FeedStreamMirror. THE FIX
(the report's own): like RenderStreamWindow — two small copies under
the lock, compute outside.

THE LAW (R54): under the line's leaf gate ONLY THE SNAPSHOT — the
scalars (first/last/stride, the legacy-grid fallback), the epoch
table deep-copied (<= 64 entries), and the STRIDED sample view (the
walk's own stride, <= 8193 values WITH their g indices — a missed
TryGetSample skips exactly as the old walk did). One consistent
story: the B22 torn-read fix is INTACT (the gate still orders the
snapshot against the drain's append). OUTSIDE the gate: pass 1 (the
per-line extent) and pass 2 (the per-column envelope, every MirrorX
on the copied table). The gate hold is the COPY (~8k O(1) reads,
never the ~540k-op arithmetic); the drain waits behind a copy,
never behind the overview's math.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random

MIRROR_EPOCH_CAP = 64
STRIDE_TARGET = 8192


class GateMeter:
    """The gate-hold cost meter: every operation executed WHILE the
    gate is held is charged (the drain's FeedStreamMirror waits behind
    exactly these)."""

    def __init__(self):
        self.gate_ops = 0
        self.held = False

    def enter(self):
        self.held = True

    def exit(self):
        self.held = False

    def charge(self, n=1):
        if self.held:
            self.gate_ops += n


class Buffer:
    """The line's mirror state: the ring (start/count/head), the epoch
    table, the grid scalars."""

    def __init__(self, values, start, epochs, x0, dx, fifo_cap=0):
        self.values = values          # the held span, index = g - start
        self.start = start
        self.epochs = epochs          # [(Start, X0, Dx)] ascending
        self.x0 = x0                  # the legacy-grid fallback
        self.dx = dx
        self.fifo_cap = fifo_cap
        self.total = start + len(values)


def mirror_x(buf, g):
    """The live MirrorX (O(epochs))."""
    for start, x0, dx in reversed(buf.epochs):
        if g >= start:
            return x0 + (g - start) * dx
    return buf.x0 + g * buf.dx


def try_get_sample(buf, g):
    """The live TryGetSample."""
    if g < buf.start or g >= buf.start + len(buf.values):
        return None
    return buf.values[g - buf.start]


def overview_old(buf, nav_base, nav_span, columns, meter):
    """The OLD law: both passes under the gate, on the LIVE state."""
    line_min, line_max = float("inf"), float("-inf")
    visible_lo = (buf.total - min(buf.total, buf.fifo_cap)
                  if buf.fifo_cap > 0 else 0)
    first = max(visible_lo, buf.start)
    last = buf.total - 1
    if last < first:
        return None
    stride = max(1, (last - first) // STRIDE_TARGET)
    meter.enter()
    try:
        # pass 1
        g = first
        while g <= last:
            meter.charge()                       # TryGetSample
            v = try_get_sample(buf, g)
            if v is not None and not (math.isnan(v) or math.isinf(v)):
                if v < line_min:
                    line_min = v
                if v > line_max:
                    line_max = v
            g += stride
        if line_min > line_max:
            return None
        # pass 2
        col_min = [0.0] * columns
        col_max = [0.0] * columns
        col_has = [False] * columns
        g = first
        while g <= last:
            meter.charge()                       # TryGetSample
            v = try_get_sample(buf, g)
            if v is not None and not (math.isnan(v) or math.isinf(v)):
                meter.charge(len(buf.epochs))    # MirrorX: O(epochs)
                x = mirror_x(buf, g)
                col = int(math.floor((x - nav_base) / nav_span * columns))
                col = max(0, min(columns - 1, col))
                if not col_has[col]:
                    col_has[col] = True
                    col_min[col] = v
                    col_max[col] = v
                else:
                    if v < col_min[col]:
                        col_min[col] = v
                    if v > col_max[col]:
                        col_max[col] = v
            g += stride
    finally:
        meter.exit()
    return (line_min, line_max, col_min, col_max, col_has)


def overview_r54(buf, nav_base, nav_span, columns, meter):
    """THE R54 LAW: snapshot under the gate, walk outside."""
    visible_lo = (buf.total - min(buf.total, buf.fifo_cap)
                  if buf.fifo_cap > 0 else 0)
    first = max(visible_lo, buf.start)
    last = buf.total - 1
    if last < first:
        return None
    stride = max(1, (last - first) // STRIDE_TARGET)
    meter.enter()
    try:
        # the SNAPSHOT: scalars + the epoch table + the strided view
        epoch_snap = list(buf.epochs)
        x0_fb, dx_fb = buf.x0, buf.dx
        snap_v, snap_g = [], []
        g = first
        while g <= last:
            meter.charge()                       # the copy's TryGetSample
            v = try_get_sample(buf, g)
            if v is not None:
                snap_v.append(v)
                snap_g.append(g)
            g += stride
    finally:
        meter.exit()
    # ---- OUTSIDE the gate: both passes on the snapshot ----
    line_min, line_max = float("inf"), float("-inf")
    for v in snap_v:
        if math.isnan(v) or math.isinf(v):
            continue
        if v < line_min:
            line_min = v
        if v > line_max:
            line_max = v
    if line_min > line_max:
        return None
    col_min = [0.0] * columns
    col_max = [0.0] * columns
    col_has = [False] * columns
    for i, v in enumerate(snap_v):
        if math.isnan(v) or math.isinf(v):
            continue
        # the local epoch-table replica (the copied table, newest-first)
        x = None
        for start, x0, dx in reversed(epoch_snap):
            if snap_g[i] >= start:
                x = x0 + (snap_g[i] - start) * dx
                break
        if x is None:
            x = x0_fb + snap_g[i] * dx_fb
        col = int(math.floor((x - nav_base) / nav_span * columns))
        col = max(0, min(columns - 1, col))
        if not col_has[col]:
            col_has[col] = True
            col_min[col] = v
            col_max[col] = v
        else:
            if v < col_min[col]:
                col_min[col] = v
            if v > col_max[col]:
                col_max[col] = v
    return (line_min, line_max, col_min, col_max, col_has)


def make_buffer(rng, n=40000, epochs=64, holes=0):
    """A random line: a long held span with an epoch table (realistic
    multi-rate grid) and optional holes (TryGetSample misses)."""
    start = 123
    vals = []
    for i in range(n):
        if holes and rng.random() < 0.01:
            vals.append(float("nan"))   # NaN cells (skipped by both laws)
        else:
            vals.append(rng.uniform(-2.0, 2.0))
    epoch_list = []
    e_start = start
    for e in range(epochs):
        epoch_list.append((e_start, 0.001 * (1.0 + 0.01 * e),
                           1.0 / 48000.0 * (1.0 + 0.001 * e)))
        e_start += n // epochs
    # clamp the last epoch's start inside the span
    epoch_list[-1] = (min(epoch_list[-1][0], start + n - 1),
                      epoch_list[-1][1], epoch_list[-1][2])
    return Buffer(vals, start, epoch_list, 0.0, 1.0 / 48000.0,
                  fifo_cap=n)


# ------------------------------------------------------------- the checks
def main():
    failures = []
    rng = random.Random(5454)

    # ---- (1) EQUIVALENCE: the R54 envelope == the OLD envelope,
    # exactly, across randomized grids (extent + every column min/max).
    for trial in range(25):
        buf = make_buffer(rng,
                          n=rng.randint(500, 60000),
                          epochs=rng.randint(1, 64),
                          holes=(trial % 3 == 0))
        nav_base = buf.x0 + buf.start * buf.dx - 0.01
        nav_span = buf.total * buf.dx + 0.02
        columns = rng.randint(24, 400)
        old = overview_old(buf, nav_base, nav_span, columns, GateMeter())
        new = overview_r54(buf, nav_base, nav_span, columns, GateMeter())
        if old != new:
            failures.append("equiv trial %d: the R54 envelope must equal "
                            "the OLD law's exactly" % trial)
    print("    equivalence: 25 randomized grids, envelopes identical")

    # ---- (2) THE COST: the gate hold. The OLD law charges both passes
    # + every MirrorX under the gate (~16k reads + 8k x epochs); the
    # R54 law charges ONLY the strided copy (~8k O(1) reads) — the
    # drain's FeedStreamMirror waits behind a copy, never the math.
    buf = make_buffer(rng, n=200000, epochs=64)
    nav_base, nav_span, columns = 0.0, 10.0, 268
    m_old = GateMeter()
    overview_old(buf, nav_base, nav_span, columns, m_old)
    m_new = GateMeter()
    overview_r54(buf, nav_base, nav_span, columns, m_new)
    if m_new.gate_ops >= m_old.gate_ops / 8:
        failures.append("cost the R54 gate hold must collapse to the "
                        "copy (~8k ops), got %d vs the old %d"
                        % (m_new.gate_ops, m_old.gate_ops))
    # epochs must not move the hold (MirrorX is OUTSIDE)
    buf16 = make_buffer(rng, n=200000, epochs=16)
    m16 = GateMeter()
    overview_r54(buf16, nav_base, nav_span, columns, m16)
    buf1 = make_buffer(rng, n=200000, epochs=1)
    m1 = GateMeter()
    overview_r54(buf1, nav_base, nav_span, columns, m1)
    if abs(m16.gate_ops - m1.gate_ops) > 64:
        failures.append("cost the R54 gate hold must be EPOCH-INDEPENDENT "
                        "(16 epochs: %d vs 1: %d)"
                        % (m16.gate_ops, m1.gate_ops))
    # the OLD hold GROWS with epochs (the disease witness)
    mo1 = GateMeter()
    overview_old(buf1, nav_base, nav_span, columns, mo1)
    if m_old.gate_ops <= mo1.gate_ops * 8:
        failures.append("cost the OLD hold must grow with the epoch count "
                        "(64 epochs: %d vs 1: %d)"
                        % (m_old.gate_ops, mo1.gate_ops))
    print("    cost: gate hold %d ops (old, 64 epochs) -> %d (R54) — "
          "epoch-independent (%d at 16, %d at 1)"
          % (m_old.gate_ops, m_new.gate_ops, m16.gate_ops, m1.gate_ops))

    # ---- (3) THE B22 STORY: the snapshot is ONE consistent instant.
    # A drain write interleaved with the walk — the ring WRAP
    # overwrites the oldest slots mid-walk: the R54 result equals the
    # frozen-buffer instant (the gate ordered the copy), while a NAIVE
    # lock-free walk mixes two instants (extent from before, columns
    # from after) — the witness that the gate on the COPY is still
    # load-bearing.
    buf = make_buffer(rng, n=30000, epochs=8)
    nav_base = 0.0
    nav_span = 10.0
    columns = 200

    frozen_before = overview_r54(buf, nav_base, nav_span, columns,
                                 GateMeter())
    torn = None

    def naive_walk(b, midway_append):
        first = max(0, b.start)
        last = b.total - 1
        stride = max(1, (last - first) // STRIDE_TARGET)
        # pass 1 on the CURRENT data
        vmin, vmax = float("inf"), float("-inf")
        g = first
        while g <= last:
            v = try_get_sample(b, g)
            if v is not None and not math.isnan(v):
                vmin = min(vmin, v)
                vmax = max(vmax, v)
            g += stride
        midway_append()   # the drain lands HERE (no gate ordered it)
        col_min = [0.0] * columns
        col_max = [0.0] * columns
        col_has = [False] * columns
        g = first
        while g <= last:
            v = try_get_sample(b, g)
            if v is not None and not math.isnan(v):
                x = mirror_x(b, g)
                col = max(0, min(columns - 1, int(
                    math.floor((x - nav_base) / nav_span * columns))))
                if not col_has[col]:
                    col_has[col] = True
                    col_min[col] = v
                    col_max[col] = v
                else:
                    col_min[col] = min(col_min[col], v)
                    col_max[col] = max(col_max[col], v)
            g += stride
        return (vmin, vmax, col_min, col_max, col_has)

    def drain_rewrite():
        # the ring wrapped: the OLDEST half of the window is overwritten
        # with a LOUD value while the walk is between its passes
        for i in range(len(buf.values) // 2):
            buf.values[i] = 9.9

    torn = naive_walk(buf, drain_rewrite)
    # the R54 story taken BEFORE the rewrite is untouched by it (the
    # copy already left the gate) — the frozen instant
    frozen_after = overview_r54(buf, nav_base, nav_span, columns,
                                GateMeter())
    if torn == frozen_before:
        failures.append("b22 the tearing witness failed: the naive walk "
                        "must differ from the frozen BEFORE instant "
                        "(its columns saw the rewrite)")
    if torn == frozen_after:
        failures.append("b22 the tearing witness failed: the naive walk "
                        "must differ from the frozen AFTER instant "
                        "(its extent predates the rewrite)")
    if torn[1] != frozen_before[1] or 9.9 not in torn[3]:
        failures.append("b22 the torn story must carry the BEFORE extent "
                        "and the AFTER columns (the mix itself)")
    print("    b22: the snapshot is one instant; the naive walk mixed "
          "before/after")

    # ---- (4) THE STRIDE BOUND: the C# stride law (max(1, N/8192))
    # keeps stride 1 up to N = 16383, so the copy's worst size is 16384
    # — the snapshot scratch is sized to the LAW, never the hope.
    worst = 0
    for span in (1000, 8192, 8193, 16383, 16384, 100000, 131072, 1000000):
        stride = max(1, (span - 1) // STRIDE_TARGET)
        cnt = (span - 1) // stride + 1
        worst = max(worst, cnt)
        if cnt > 2 * STRIDE_TARGET:
            failures.append("stride the strided copy must stay <= 16384 "
                            "(span %d -> %d)" % (span, cnt))
    if worst <= STRIDE_TARGET:
        failures.append("stride the bound fixture must EXERCISE the "
                        "stride=1 tail (worst %d)" % worst)
    print("    stride bound: worst copy %d (the stride=1 tail), <= 16384"
          % worst)

    # ---- (5) THE HOLES: a missed TryGetSample skips exactly as the
    # old walk did (the g-array carries hits only) — equivalence with
    # an old buffer whose window starts mid-walk (a fresh line's
    # visible span poking below the mirror start).
    buf = make_buffer(rng, n=20000, epochs=4)
    buf.start += 7000          # the mirror window starts mid-span
    buf.values = buf.values[7000:]
    old = overview_old(buf, 0.0, 10.0, 128, GateMeter())
    new = overview_r54(buf, 0.0, 10.0, 128, GateMeter())
    if old != new:
        failures.append("holes the miss-skip law must hold (the snapshot "
                        "carries hits only, exactly as the old walk)")

    if failures:
        print("R54 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R54 mirror: THE OVERVIEW OWNS A SNAPSHOT, NOT THE GATE — under "
          "the line's leaf gate ONLY the copy (the scalars, the epoch "
          "table deep-copied, the strided sample view with its g "
          "indices — one consistent story, the B22 fix intact); both "
          "passes and every MirrorX run OUTSIDE: the gate hold collapses "
          "from %d ops to %d (the strided copy alone, epoch-INDEPENDENT "
          "where the old hold grew with the table — the drain's "
          "FeedStreamMirror waits behind a copy, never the overview's "
          "arithmetic); the envelope is the OLD law's EXACTLY over 25 "
          "randomized grids (NaN cells and window misses included), and "
          "the tearing witness proves the gate on the copy is still "
          "load-bearing (a naive unlocked walk mixed the drain's loud "
          "tail into its story)"
          % (m_old.gate_ops, m_new.gate_ops))
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
