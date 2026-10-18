#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R85 — S17b5-01 + S17b5-02 (his V2 line-by-line report): the
logic analyzer's lane FIFO that silently beheaded the waveform, and
the unbounded per-call payload riding 16 fresh series per capture.

THE REPORT'S OWN WORDS (1): LogicAnalyzerWindow builds the series with
BeginStream(max(100000, depth + 16)) — the FIFO holds DEPTH + 16
POINTS, but a dense lane (a counter on D0, a random lane at ~50 %
duty) earns 2 + 2 x edges ~= 2 x depth POINTS. At depth 100k that is
~200,000 points against a 100,016-point FIFO: SciChart evicts the
OLDEST points and only the second half of the time is drawn while the
axis shows the whole capture. His test: counter at depth 100k =>
series.XValues.Last - First >= 99.9 % of the span.

THE REPORT'S OWN WORDS (2): series.Append(xs, ys) hands SciChart up
to ~200,000 points in ONE call x 16 lanes (the report's own SciChart
finding: >= 8k-16k points per call already hurts), and BeginStream
builds 16 FRESH XyDataSeries for every capture / lane remap — the
same series-swap disease the scope's live path shed (S9,
RestartStreamKeepingSeries).

THE LAW (R85), four halves — the finite capture stops borrowing the
rolling stream's shape:

  1. THE PIXEL BUDGET (his own threshold: "when the edges exceed 2x
     the chart width"): a lane's WINDOW payload never exceeds
     PixelPayloadFactor x widthPx points (factor 2). When the exact
     geometry fits, it is emitted EXACTLY (the identity: anchors +
     two points per transition, bit-for-bit the old law — sparse
     captures and deep-zoom windows draw exactly as before). When it
     does not fit, the window pools into widthPx blocks by the
     integer block law (the same shape as PoolGrid and the band LOD):
     block edges floor(c*W/B), the last block absorbs the remainder,
     every block non-empty. A block emits its MIN and MAX level (a
     mixed block draws BOTH — the dense-activity bar, the digital
     edition of the analog min/max decimation; a flat block one
     point), plus the end anchor (the level at the window's last
     sample — the view edge stays honest).
  2. THE HONEST SPAN: the first point is always x0 and the last is
     always x[N-1] — the off-window flanks ride three anchor points
     (the left flank: the capture's start level and the seam level at
     the window's edge; the right flank: the capture's end level), so
     the drawn span covers 100 % of the capture at EVERY zoom (his
     99.9 % test passes with margin) and the nav region never lies.
  3. THE VIEW RE-DERIVATION: a genuine X-view change re-derives the
     lanes from the retained words (D-4) at the new density — the
     120 ms coalescing cadence the decoder bands already ride (R80),
     into the SAME series (Clear + Append, never a new series). A
     deep-zoom window resolves its transitions EXACTLY (the window's
     exact geometry fits the budget by construction).
  4. THE SERIES REUSE + THE BUDGET FIFO: the FIFO capacity is the
     pixel budget + margin (max(1024, 2 x widthPx + 16)) —
     N-INDEPENDENT, so a 50M-word document costs the same display
     memory as a 10k one — and since the payload is bounded by the
     same budget, EVICTION IS IMPOSSIBLE BY CONSTRUCTION at any depth
     and any zoom (the old capacity law, depth + 16, is what let the
     head fall off). The series are built once per lane and reused
     (Clear + Append); a new series object appears only when the
     capacity must GROW (a wider window), never per capture or remap.
     The exact rolling path (the digital scope's BeginStream(4096) +
     AppendStream per trigger window) is UNTOUCHED — its FIFO IS its
     product; the LA's finite captures ride the new ShowCapture
     facade instead.

The readouts stay data-honest under pooling: the per-lane transition
list (_laneEdges, the hover readout and the marker snapping) is
collected from the per-sample walk — EVERY true transition survives
pooling; the pixels shape the display, never the data.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

PIXEL_PAYLOAD_FACTOR = 2      # his own number ("2x the chart width")
MIN_CAPACITY = 1024


def budget_points(width_px):
    return PIXEL_PAYLOAD_FACTOR * max(100, width_px)


def capacity_for(width_px):
    return max(MIN_CAPACITY, budget_points(width_px) + 16)


# ------------------------------------------------ the exact law (EmitChunk)
def exact_geometry(levels, x0, w0, w1, seam_level):
    """The old emitter's law over the window [w0, w1): one start
    anchor, two points per transition, one end anchor. seam_level is
    the carried level before w0 (None = the window starts the
    stream). Returns (points, edges): points as (x, level) with x in
    SAMPLES (the caller scales by dt)."""
    first = levels[w0]
    previous = first if seam_level is None else seam_level
    pts = []
    edges = []
    if seam_level is not None and seam_level != first:
        # the leading vertical lands exactly on the window's first sample
        pts.append((w0, seam_level))
        previous = first
    pts.append((w0, previous))
    for i in range(w0 + 1, w1):
        lv = levels[i]
        if lv != previous:
            pts.append((i, previous))
            pts.append((i, lv))
            edges.append(i)
            previous = lv
    pts.append((w1 - 1, previous))
    return pts, edges


# ------------------------------------------------ the old FIFO (the disease)
class OldFifo:
    """The old law's series: capacity points, oldest evicted first."""

    def __init__(self, capacity):
        self.capacity = capacity
        self.points = []

    def append(self, pts):
        self.points.extend(pts)
        if len(self.points) > self.capacity:
            drop = len(self.points) - self.capacity
            self.points = self.points[drop:]

    def span_fraction(self, n_samples):
        if not self.points:
            return 0.0
        first = self.points[0][0]
        last = self.points[-1][0]
        return (last - first) / float(n_samples - 1)


# ------------------------------------------------ the new law (ShowCapture)
class LaneSeriesR85:
    """One lane's reused series: object identity across captures,
    remaps and zooms (a new object only when the capacity must
    grow)."""

    def __init__(self, width_px):
        self.capacity = capacity_for(width_px)
        self.points = []
        self.creates = 1          # born once
        self.clears = 0

    def ensure_capacity(self, needed):
        if needed > self.capacity:
            self.capacity = needed + 16   # grow-only (a new object in C#)
            self.creates += 1
            self.points = []

    def clear(self):
        self.points = []
        self.clears += 1

    def append(self, pts):
        assert len(pts) <= self.capacity, "the payload exceeded the FIFO (eviction!)"
        self.points.extend(pts)


def block_edges(w0, w1, blocks):
    """The integer block law (PoolGrid's own shape): contiguous,
    non-empty, the last block absorbs the remainder."""
    width = w1 - w0
    out = []
    prev = w0
    for c in range(blocks):
        s = w0 + c * width // blocks
        e = max(s + 1, w0 + (c + 1) * width // blocks)
        if s < prev:  # cannot happen with the integer law, guarded anyway
            s = prev
        if e <= s:
            continue
        out.append((s, e))
        prev = e
    return out


def pooled_geometry(levels, w0, w1, blocks):
    """The pooled window: per block the min and max level (a mixed
    block draws BOTH — the bar), then the end anchor at the window's
    last sample."""
    pts = []
    for (s, e) in block_edges(w0, w1, blocks):
        lo = min(levels[s:e])
        hi = max(levels[s:e])
        pts.append((s, lo))
        if hi != lo:
            pts.append((s, hi))
    pts.append((w1 - 1, levels[w1 - 1]))   # the end anchor (the view edge)
    return pts


def emit_for_view(levels, width_px, w0, w1, series):
    """THE R85 LAW: the exact geometry when it fits the budget, the
    pooled blocks when it does not; the honest flanks; the EXACT edge
    list either way; the two-pass count guard; the reused series."""
    n = len(levels)
    w0 = max(0, min(w0, n - 1))
    w1 = max(w0 + 1, min(w1, n))
    seam = levels[w0 - 1] if w0 > 0 else None
    budget = budget_points(width_px)

    # ---- PASS 1: count (the R237 two-pass law rides the new geometry)
    exact_pts, edges = exact_geometry(levels, 0, w0, w1, seam)
    if len(exact_pts) <= budget:
        geometry = exact_pts
        pooled = False
    else:
        blocks = min(width_px, w1 - w0, (budget - 1) // 2)
        geometry = pooled_geometry(levels, w0, w1, blocks)
        pooled = True
    left_flank = []
    right_flank = []
    if w0 > 0:
        left_flank.append((0, levels[0]))
        left_flank.append((w0, levels[w0 - 1]))
    if w1 < n:
        right_flank.append((n - 1, levels[n - 1]))
    total = left_flank + geometry + right_flank
    # the count guard (the two passes must agree — here by construction)
    assert len(total) == len(left_flank) + len(geometry) + len(right_flank)

    # ---- PASS 2: emit into the REUSED series (the capacity law first)
    series.clear()
    series.ensure_capacity(len(total))
    series.append(total)
    return {
        "points": series.points,
        "edges": edges,          # EXACT under pooling (the data readout)
        "pooled": pooled,
        "window_points": len(geometry),
        "span": (total[0][0], total[-1][0]) if total else None,
    }


# ------------------------------------------------ the signals
def counter_levels(n, duty_every=1):
    """A lane that toggles every `duty_every` samples (duty_every=1:
    the maximally dense counter lane — the report's own adversarial
    pattern)."""
    return [(i // duty_every) % 2 for i in range(n)]


def random_levels(n, seed, p=0.5):
    state = seed & 0xFFFFFFFFFFFFFFFF
    out = []
    for _ in range(n):
        state = (state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
        out.append(1 if (state >> 33) < int(p * (1 << 31)) else 0)
    return out


def sparse_levels(n, seed=85):
    """A quiet lane: a handful of transitions (the identity case —
    the exact geometry fits the budget)."""
    lv = random_levels(n, seed, p=0.004)
    return lv


# ------------------------------------------------ the laws
def main():
    failures = []

    def law(idx, name, ok, detail=""):
        print(("  L%-2d %-58s %s %s" % (idx, name, "PASS" if ok else "FAIL", detail)).rstrip())
        if not ok:
            failures.append(idx)

    width_px = 1200
    budget = budget_points(width_px)
    n_dense = 100_000

    # ---- L1: THE HEAD LOSS (the disease, reproduced with his numbers)
    dense = counter_levels(n_dense)          # toggles every sample
    old_cap = max(100_000, n_dense + 16)     # the old law's capacity
    exact_pts, _ = exact_geometry(dense, 0, 0, n_dense, None)
    old_series = OldFifo(old_cap)
    old_series.append(exact_pts)
    old_span = old_series.span_fraction(n_dense)
    new_series = LaneSeriesR85(width_px)
    new_res = emit_for_view(dense, width_px, 0, n_dense, new_series)
    new_span = (new_res["span"][1] - new_res["span"][0]) / float(n_dense - 1)
    law(1, "the head loss: old FIFO keeps %.1f%% of a dense 100k capture; the law draws 100%%" % (100 * old_span),
        old_span < 0.999 and new_span >= 0.999,
        "old=%.3f%% new=%.3f%% (his test: >= 99.9%%)" % (100 * old_span, 100 * new_span))

    # ---- L2: THE IDENTITY — sparse capture, exact geometry point-for-point
    sparse = sparse_levels(50_000)
    res_id = emit_for_view(sparse, width_px, 0, 50_000, LaneSeriesR85(width_px))
    law(2, "identity: a quiet capture emits the EXACT old geometry (no pooling)",
        (not res_id["pooled"])
        and res_id["points"] == exact_geometry(sparse, 0, 0, 50_000, None)[0],
        "points=%d pooled=%s" % (len(res_id["points"]), res_id["pooled"]))

    # ---- L3: THE BUDGET — the payload is pixel-bound, N-independent
    monster = counter_levels(5_000_000)
    res_m = emit_for_view(monster, width_px, 0, 5_000_000, LaneSeriesR85(width_px))
    law(3, "the budget: 5M dense words -> <= %d window points incl. the end anchor (old: ~10M)" % budget,
        res_m["pooled"] and res_m["window_points"] <= budget,
        "window=%d budget=%d" % (res_m["window_points"], budget))

    # ---- L4: THE BLOCK LAW + THE TWO-PASS GUARD
    ok_blocks = True
    for (w0, w1, blocks) in [(0, 100_000, 1200), (500, 100_500, 1200), (0, 7, 5), (3, 100_003, 1200), (0, 1200, 1200)]:
        edges = block_edges(w0, w1, blocks)
        prev = w0
        if len(edges) > blocks:
            ok_blocks = False
            break
        for (s, e) in edges:
            if s != prev or e <= s or e > w1:
                ok_blocks = False
                break
            prev = e
        if prev != w1:
            ok_blocks = False
    # every block of the dense capture is mixed -> 2 points each + the end anchor
    blocks_used = min(width_px, n_dense, (budget - 1) // 2)
    geo = pooled_geometry(dense, 0, n_dense, blocks_used)
    law(4, "the block law: PoolGrid's own shape; dense blocks carry BOTH levels",
        ok_blocks and len(geo) == 2 * blocks_used + 1,
        "pooled points=%d (2*%d blocks + 1 end anchor)" % (len(geo), blocks_used))

    # ---- L5: THE SPAN LAW — 100% at every zoom
    ok_span = new_res["span"] == (0, n_dense - 1)
    zoom_res = emit_for_view(dense, width_px, 40_000, 40_600, LaneSeriesR85(width_px))
    ok_span = ok_span and zoom_res["span"] == (0, n_dense - 1)
    mid_res = emit_for_view(dense, width_px, 99_000, 100_000, LaneSeriesR85(width_px))
    ok_span = ok_span and mid_res["span"] == (0, n_dense - 1)
    law(5, "the span law: first=x0 and last=x[N-1] at full view AND both zoom edges",
        ok_span, "spans=%s" % [new_res["span"], zoom_res["span"], mid_res["span"]])

    # ---- L6: THE VIEW LAW — a deep-zoom window resolves EXACTLY
    win_exact, win_edges = exact_geometry(dense, 0, 40_000, 40_600, dense[39_999])
    res_z = emit_for_view(dense, width_px, 40_000, 40_600, LaneSeriesR85(width_px))
    # the emitted geometry inside the window == the exact law's
    # (points = 2 left-flank anchors + geometry + 1 right-flank anchor)
    geo_pts = res_z["points"][2:-1]
    law(6, "the view law: a 600-sample zoom window is EXACT (its geometry fits the budget)",
        (not res_z["pooled"]) and geo_pts == win_exact
        and res_z["window_points"] == len(win_exact),
        "exact=%d emitted=%d pooled=%s" % (len(win_exact), len(geo_pts), res_z["pooled"]))

    # ---- L7: THE EDGES LAW — pooling never touches the data readout
    res_full_pooled = emit_for_view(dense, width_px, 0, n_dense, LaneSeriesR85(width_px))
    true_edges = []
    prev = dense[0]
    for i in range(1, n_dense):
        if dense[i] != prev:
            true_edges.append(i)
            prev = dense[i]
    law(7, "the edges law: the pooled emit's edge list == the true transitions",
        res_full_pooled["pooled"] and res_full_pooled["edges"] == true_edges,
        "edges=%d pooled=%s" % (len(res_full_pooled["edges"]), res_full_pooled["pooled"]))

    # ---- L8: THE SAWTOOTH LAW — no level is hidden by pooling
    pts = res_full_pooled["points"]
    ok_bar = True
    # every mixed block draws both levels: in the dense capture's pooled
    # BLOCK points (the end anchor excluded — it is a level, not a bar),
    # 0s and 1s ALTERNATE (the min/max sawtooth)
    window_pts = pts[:res_full_pooled["window_points"] - 1]
    levels_seq = [lv for (_x, lv) in window_pts]
    if len(levels_seq) < 2 or levels_seq[0] != 0 or levels_seq[1] != 1:
        ok_bar = False
    for a, b in zip(levels_seq, levels_seq[1:]):
        if a == b:
            ok_bar = False
            break
    # a SILENT capture draws the identity's own two flat anchors (the
    # old law's exact geometry — pooling never invents a bar)
    silent = [0] * 100_000
    res_s = emit_for_view(silent, width_px, 0, 100_000, LaneSeriesR85(width_px))
    ok_bar = ok_bar and (not res_s["pooled"]) and len(res_s["points"]) == 2 \
        and all(lv == 0 for (_x, lv) in res_s["points"])
    # the end anchor is the window's true last level (never a bar)
    ok_bar = ok_bar and res_full_pooled["points"][res_full_pooled["window_points"] - 1][1] == dense[n_dense - 1]
    law(8, "the sawtooth law: mixed blocks alternate BOTH levels; silence draws 2 flat anchors",
        ok_bar, "first10=%s silent=%dpts" % (levels_seq[:6], len(res_s["points"])))

    # ---- L9: THE CAPACITY LAW — eviction impossible at ANY zoom/width/N
    ok_cap = True
    for w in (100, 640, 1200, 1920, 3840):
        cap = capacity_for(w)
        bud = budget_points(w)
        # the worst payload at any zoom: window <= bud, flanks+anchor <= 4
        if cap < bud + 4:
            ok_cap = False
        # the deep-zoom exact case: the window fits because a window
        # wider than the budget pools (emit_for_view guarantees it)
        r = emit_for_view(dense, w, 30_000, 30_000 + 3 * bud, LaneSeriesR85(w))
        if len(r["points"]) > cap:
            ok_cap = False
    law(9, "the capacity law: payload <= budget+4 <= capacity at widths 100..3840 (eviction impossible)",
        ok_cap, "cap@1200=%d worst@1200=%d" % (capacity_for(1200),
            len(emit_for_view(dense, 1200, 30_000, 30_000 + 3 * budget, LaneSeriesR85(1200))["points"])))

    # ---- L10: THE SERIES-REUSE LAW — one object per lane, grows only
    series = LaneSeriesR85(1200)
    emit_for_view(dense, 1200, 0, n_dense, series)          # capture 1
    emit_for_view(dense, 1200, 0, n_dense, series)          # remap
    emit_for_view(dense, 1200, 40_000, 40_600, series)      # zoom
    emit_for_view(sparse, 1200, 0, 50_000, series)          # capture 2 (quiet)
    creates_before = series.creates
    emit_for_view(dense, 3840, 0, n_dense, series)          # a WIDER window grows once
    law(10, "the series-reuse law: 5 re-emits, 1 create (+1 grow on resize); the old law news 16 per capture",
        creates_before == 1 and series.creates == 2 and series.clears >= 4,
        "creates=%d (1 born + 1 grow) clears=%d" % (series.creates, series.clears))

    print()
    if failures:
        print("RESULT: FAIL (%d law(s): %s)" % (len(failures), ", ".join(str(f) for f in failures)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
