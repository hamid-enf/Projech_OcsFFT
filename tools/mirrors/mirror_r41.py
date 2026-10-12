#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r41 — THE STICKY-BUCKET ROUND (R4-1/R4-2, the cloud+GPT audit's
fold family). The audit's anchor: the RenderStreamWindow fold's sinc
branch labels its dense xs with the NEWEST epoch's spacing while the
dense VALUES interpolate the epoch's OWN samples — and the raw branch
GLUES out-of-window xs into the edge buckets where the sinc branch
SKIPS them (two laws for one boundary).

THE DEFECT (R4-1), voted on the code before a line moved: a rate change
mid-run opens a NEW epoch at the new Dx (MirrorAppendLocked: `dx !=
last.Dx` opens the epoch, the pre-change history STAYS at its own true
xs — the R282ac law). The sinc fold then steps every older epoch's
dense labels by foldDx = dxNewest/sinc instead of the epoch's OWN
Dx/sinc: the labels time-scale by dxNew/dxOld, run PAST the old
epoch's true end, and GLUE its values into buckets that belong to other
times (a vertical smear band at the seam); the other direction they
compress and the guard silently truncates the tail. The raw branch
(sinc off) always walked the epoch's own Dx — the two branches
disagreed about the same data, the "two laws" class this project bans.

THE LAW (R4-2): ONE boundary law — out-of-window xs are SKIPPED in BOTH
branches (the sinc branch's own guard), never glued into the edge
buckets; the cast's clamp stays as the FP-epsilon net it is (the
R282ab lesson). And ONE x law — the dense step is the EPOCH's own
Dx/sincFactor (rdx), exactly as the raw branch walks ep.Dx.

The fixtures keep the VALUES flat so the resampler kernel is a
don't-care (the law under test is the x mapping, not the kernel); the
twin carries both the old and the new dense-step laws and both raw
boundary laws so the regression proofs are same-values comparisons.
"""
import math
import os
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
CHART = os.path.join(SRC, "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
STATIC = os.path.join(ROOT, "tools", "static_checks.py")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def read(path):
    b = open(path, "rb").read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    return b.decode("utf-8", errors="replace")


# =====================================================================
# the python twin — the fold, line for line where it matters
# =====================================================================
def resample_dense(src, n, factor):
    """SincReconstruct.Resample's COUNT law: (n-1)*factor + 1 dense points
    spanning the epoch's own intersection. Flat fixtures make the kernel
    a don't-care; sample-hold stands in for it (the x law is under test)."""
    if factor <= 1 or n < 2:
        return list(src[:n])
    dense = [(n - 1) * factor + 1]
    return [src[i // factor] for i in range((n - 1) * factor + 1)]


def fold(epochs, total, ring, ring_start, window_s, offset_s, budget, sinc,
         dense_step_law, raw_guard):
    """RenderStreamWindow's fold. dense_step_law: 'newest' (the OLD law —
    foldDx = newest dx/sinc) or 'epoch' (R4-1 — rdx = ep.Dx/sinc).
    raw_guard: False (the OLD law — clamp glues) or True (R4-2 — the
    window guard skips). Returns (pairs, buckets, stride, left, right,
    span)."""
    newest = epochs[-1]
    dx = newest["dx"]
    x_newest = newest["x0"] + (total - 1 - newest["start"]) * dx
    right = x_newest - max(0.0, offset_s)
    left = right - max(0.0, window_s)
    fold_dx = dx / sinc if sinc > 1 else dx
    window_samples = (right - left) / fold_dx + 1.0
    budget_pts = max(2, budget)
    stride = max(1, int(math.ceil(window_samples / budget_pts)))
    buckets = max(2, int(math.ceil(window_samples / stride)))
    span = stride * fold_dx
    bmin = [None] * buckets
    bmax = [None] * buckets
    for ei in range(len(epochs) - 1, -1, -1):
        ep = epochs[ei]
        e_last = (epochs[ei + 1]["start"] if ei + 1 < len(epochs) else total) - 1
        if e_last < ep["start"] or e_last < ring_start:
            continue
        iHi = ep["start"] + int(math.floor((right - ep["x0"]) / ep["dx"] + 1e-9))
        iHi = min(iHi, e_last)
        iLo = ep["start"] + int(math.ceil((left - ep["x0"]) / ep["dx"] - 1e-9))
        iLo = max(iLo, ep["start"], ring_start)
        if iHi < iLo:
            continue
        if sinc > 1:
            n = iHi - iLo + 1
            dense = resample_dense(ring[iLo:iHi + 1], n, sinc)
            rx0 = ep["x0"] + (iLo - ep["start"]) * ep["dx"]
            step = (dx if dense_step_law == "newest" else ep["dx"]) / sinc
            for i in range(len(dense)):
                xv = rx0 + i * step
                if xv < left or xv > right:
                    continue
                b = int((xv - left) / span + 1e-9)
                b = max(0, min(buckets - 1, b))
                v = dense[i]
                if bmin[b] is None:
                    bmin[b] = v
                    bmax[b] = v
                else:
                    bmin[b] = min(bmin[b], v)
                    bmax[b] = max(bmax[b], v)
        else:
            for g in range(iLo, iHi + 1):
                xv = ep["x0"] + (g - ep["start"]) * ep["dx"]
                if raw_guard and (xv < left or xv > right):
                    continue
                v = ring[g]
                b = int((xv - left) / span + 1e-9)
                b = max(0, min(buckets - 1, b))
                if bmin[b] is None:
                    bmin[b] = v
                    bmax[b] = v
                else:
                    bmin[b] = min(bmin[b], v)
                    bmax[b] = max(bmax[b], v)
    pts = []
    for b in range(buckets):
        xb = left + b * span
        lo = bmin[b] if bmin[b] is not None else float("nan")
        hi = bmax[b] if bmax[b] is not None else float("nan")
        pts.append((xb, lo))
        pts.append((xb, hi))
    return pts, buckets, stride, left, right, span


# =====================================================================
def main():
    # ---- the bench fixture: a rate change mid-run ------------------
    # Epoch A (the OLD rate): Dx 1.0, samples 0..39, flat 0.0 V.
    # Epoch B (the NEW rate, a quarter): Dx 4.0, samples 40..69, flat
    # 10.0 V. total 70; the newest sample x = 40 + 29*4 = 156... (see
    # below — the concrete numbers are computed, not asserted).
    epochs = [
        {"start": 0, "x0": 0.0, "dx": 1.0},
        {"start": 40, "x0": 40.0, "dx": 4.0},
    ]
    total = 70
    ring = [0.0] * 40 + [10.0] * 30
    ring_start = 0
    sinc = 4
    # newest x = 40 + (69-40)*4 = 156.0; window 118 s at offset 0:
    # right = 156, left = 38 (A's tail 38..39 + the seam + B's head).
    # foldDx (newest) = 1.0. windowSamples = 119. budget 60 -> stride 2,
    # buckets 60, span 2.0 s.
    window_s, offset_s, budget = 118.0, 0.0, 60

    # the ground truth: fold the TRUE dense series directly (each
    # epoch's dense values at their true xs = x(iLo) + i*Dx/factor)
    def ground_truth():
        newest = epochs[-1]
        dx = newest["dx"]
        x_newest = newest["x0"] + (total - 1 - newest["start"]) * dx
        right = x_newest - max(0.0, offset_s)
        left = right - max(0.0, window_s)
        fold_dx = dx / sinc if sinc > 1 else dx
        window_samples = (right - left) / fold_dx + 1.0
        stride = max(1, int(math.ceil(window_samples / max(2, budget))))
        buckets = max(2, int(math.ceil(window_samples / stride)))
        span = stride * fold_dx
        bmin = [None] * buckets
        bmax = [None] * buckets
        for ep in epochs:
            e_last = (total - 1) if ep is epochs[-1] else (epochs[epochs.index(ep) + 1]["start"] - 1)
            iHi = min(ep["start"] + int(math.floor((right - ep["x0"]) / ep["dx"] + 1e-9)), e_last)
            iLo = max(ep["start"] + int(math.ceil((left - ep["x0"]) / ep["dx"] - 1e-9)), ep["start"], ring_start)
            if iHi < iLo:
                continue
            n = iHi - iLo + 1
            dense = resample_dense(ring[iLo:iHi + 1], n, sinc)
            rx0 = ep["x0"] + (iLo - ep["start"]) * ep["dx"]
            rdx = ep["dx"] / sinc
            for i in range(len(dense)):
                xv = rx0 + i * rdx
                if xv < left or xv > right:
                    continue
                b = max(0, min(buckets - 1, int((xv - left) / span + 1e-9)))
                v = dense[i]
                if bmin[b] is None:
                    bmin[b] = v
                    bmax[b] = v
                else:
                    bmin[b] = min(bmin[b], v)
                    bmax[b] = max(bmax[b], v)
        return bmin, bmax, buckets, span, left, right

    gt_min, gt_max, gt_buckets, gt_span, gt_left, gt_right = ground_truth()

    pairs_old, b_old, s_old, l_old, r_old, sp_old = fold(
        epochs, total, ring, ring_start, window_s, offset_s, budget, sinc,
        dense_step_law="newest", raw_guard=False)
    pairs_new, b_new, s_new, l_new, r_new, sp_new = fold(
        epochs, total, ring, ring_start, window_s, offset_s, budget, sinc,
        dense_step_law="epoch", raw_guard=True)

    # ---- M1: the sticky bucket across the seam ---------------------
    # The OLD law steps epoch A's dense labels by the NEWEST dx/sinc
    # (1.0) instead of A's own (0.25): the labels run to 38+4 = 42 while
    # A's true end is 39 — its 0.0 V glue into buckets 1 and 2 ([40,42)
    # and [42,44)) where only B's 10.0 V lives. The seam reads min 0 /
    # max 10: a full-height vertical band that is in NO data (both
    # epochs are flat).
    def bucket_lo_hi(pairs, bidx):
        lo = [p[1] for p in pairs if p[1] == p[1]][:0]  # (NaN-filtered below)
        vals = [p[1] for i, p in enumerate(pairs) if i // 2 == bidx and p[1] == p[1]]
        return (min(vals), max(vals)) if vals else (None, None)

    old_b1 = bucket_lo_hi(pairs_old, 1)
    new_b1 = bucket_lo_hi(pairs_new, 1)
    old_b2 = bucket_lo_hi(pairs_old, 2)
    new_b2 = bucket_lo_hi(pairs_new, 2)
    m1_smear = (old_b1[0] == 0.0 and old_b1[1] == 10.0
                and old_b2[0] == 0.0 and old_b2[1] == 10.0)
    m1_new_honest = (new_b1 == (10.0, 10.0) and new_b2 == (10.0, 10.0))
    # the new law equals the ground truth on EVERY bucket
    m1_exact = True
    for b in range(gt_buckets):
        vals = [p[1] for i, p in enumerate(pairs_new)
                if i // 2 == b and p[1] == p[1]]
        lo = min(vals) if vals else None
        hi = max(vals) if vals else None
        if (lo, hi) != (gt_min[b], gt_max[b]):
            m1_exact = False
            break
    # the geometry is shared (the grid anchors on the newest dx by design)
    m1_geom = (b_old, s_old, l_old, r_old, sp_old) == (b_new, s_new, l_new, r_new, sp_new) \
        == (gt_buckets, s_new, gt_left, gt_right, gt_span)
    check("M1 (R4-1 the sticky bucket): a rate change mid-run (Dx 1.0 -> "
          "4.0, sinc x4) — the OLD dense-step law (the NEWEST dx/sinc) "
          "runs epoch A's labels past its true end and GLUES its 0.0 V "
          "into buckets 1 and 2 where only B's 10.0 V lives (the seam "
          "reads min 0 / max 10 — a full-height band that is in NO data); "
          "the epoch's-own-step law reads those buckets 10/10 and equals "
          "the ground-truth fold on EVERY bucket (the grid geometry "
          "unchanged — stride/buckets/span still anchor on the newest dx)",
          m1_smear and m1_new_honest and m1_exact and m1_geom,
          "old b1=%s b2=%s new b1=%s b2=%s exact=%s" %
          (old_b1, old_b2, new_b1, new_b2, m1_exact))

    # ---- M2: the raw branch was ALWAYS epoch-honest -----------------
    # sinc off, the same mixed-Dx fixture: the raw walk (ep.Dx per
    # sample) never smears — A's samples land in bucket 0 only. The
    # smear was the sinc branch's alone (the two branches disagreed
    # about the same data).
    pairs_raw_old, rb, rs, rl, rr, rsp = fold(
        epochs, total, ring, ring_start, window_s, offset_s, budget, 0,
        dense_step_law="newest", raw_guard=False)
    raw_b1 = bucket_lo_hi(pairs_raw_old, 1)
    check("M2 (the two-branches verdict): sinc OFF on the same mixed-Dx "
          "fixture, the raw walk folds A's samples into bucket 0 only — "
          "bucket 1 reads 10/10. The raw branch always walked the "
          "epoch's own Dx; the smear was the sinc branch's alone (two "
          "laws about one data set — the class this project bans)",
          raw_b1 == (10.0, 10.0),
          "raw b1=%s" % (raw_b1,))

    # ---- M3: the boundary law (R4-2) --------------------------------
    # The raw branch GLUES an out-of-window x into the edge bucket
    # (b<0 -> 0) where the sinc branch SKIPS it. Probe the fold
    # primitive directly: a value at xv = left - 5 (far outside) — the
    # OLD law paints it into bucket 0; the guard law leaves bucket 0
    # alone. (On honest inputs the gate pre-clamps iLo/iHi to the
    # window — M4 proves the guard is behaviour-neutral there; the
    # guard is the LAW, the cast's clamp the FP-epsilon net.)
    def raw_point_law(xv, v, guard):
        b = int((xv - l_old) / sp_old + 1e-9)
        if guard and (xv < l_old or xv > r_old):
            return None
        b = max(0, min(b_old - 1, b))
        return b
    glued = raw_point_law(l_old - 5.0, -99.0, False)
    skipped = raw_point_law(l_old - 5.0, -99.0, True)
    check("M3 (R4-2 one boundary law): an x OUTSIDE the window — the OLD "
          "raw law clamps it into the EDGE bucket (b<0 -> 0: off-screen "
          "data painted at the window's edge); the guard law SKIPS it "
          "exactly as the sinc branch does. The gate's pre-clamp makes "
          "honest inputs in-window (M4), so the guard is the LAW and the "
          "cast's clamp stays as the FP-epsilon net",
          glued == 0 and skipped is None,
          "glued=%s skipped=%s" % (glued, skipped))

    # ---- M4: the regressions (the fix changes nothing honest) -------
    def pairs_equal(a, b):
        """NaN-aware pair comparison (an absent bucket is nan != nan in
        plain Python — the honest hole must compare equal to itself)."""
        if len(a) != len(b):
            return False
        for (xa, lo), (xb, hi) in zip(a, b):
            if xa != xb:
                return False
            lo_nan = lo != lo
            hi_nan = hi != hi
            if lo_nan != hi_nan:
                return False
            if not lo_nan and lo != hi:
                return False
        return True

    # (a) raw fold, mixed Dx, sinc off: with and without the guard the
    # pairs are IDENTICAL (the gate pre-clamped every admitted index).
    pairs_raw_new, _, _, _, _, _ = fold(
        epochs, total, ring, ring_start, window_s, offset_s, budget, 0,
        dense_step_law="epoch", raw_guard=True)
    m4a = pairs_equal(pairs_raw_old, pairs_raw_new)
    # (b) single-Dx pool, sinc x4: the old and new dense-step laws agree
    # (rdx == foldDx when every epoch shares the newest Dx — the common
    # case, bit-identical placement).
    single = [{"start": 0, "x0": 0.0, "dx": 2.0}]
    ring1 = [1.0] * 60
    p_sinc_old, _, _, _, _, _ = fold(single, 60, ring1, 0, 40.0, 0.0, 40, 4,
                                     dense_step_law="newest", raw_guard=False)
    p_sinc_new, _, _, _, _, _ = fold(single, 60, ring1, 0, 40.0, 0.0, 40, 4,
                                     dense_step_law="epoch", raw_guard=True)
    m4b = pairs_equal(p_sinc_old, p_sinc_new)
    # (c) the gate's epsilon audit: every gate-admitted index on the
    # mixed-Dx fixture recomputes IN-window (the guard drops nothing a
    # real render would have kept — behaviour-neutral by construction).
    m4c = True
    for ep in epochs:
        e_last = (total - 1) if ep is epochs[-1] else 39
        iHi = min(ep["start"] + int(math.floor((r_old - ep["x0"]) / ep["dx"] + 1e-9)), e_last)
        iLo = max(ep["start"] + int(math.ceil((l_old - ep["x0"]) / ep["dx"] - 1e-9)), ep["start"], ring_start)
        for g in range(iLo, iHi + 1):
            xv = ep["x0"] + (g - ep["start"]) * ep["dx"]
            if xv < l_old - 1e-9 * ep["dx"] * 1.001 or xv > r_old + 1e-9 * ep["dx"] * 1.001:
                m4c = False
    check("M4 (the regressions): (a) raw fold on the mixed-Dx fixture — "
          "with and without the guard the pairs are IDENTICAL (the gate "
          "pre-clamps every admitted index); (b) a single-Dx pool under "
          "sinc x4 — the old and new dense-step laws produce IDENTICAL "
          "pairs (rdx == foldDx when every epoch shares the newest Dx, "
          "the common case); (c) the gate's epsilon audit — every "
          "gate-admitted index recomputes in-window within the gate's "
          "own 1e-9 margin, so the guard is behaviour-neutral on honest "
          "inputs",
          m4a and m4b and m4c,
          "a=%s b=%s c=%s" % (m4a, m4b, m4c))

    # ---- M5: the code pins (the C# carries the laws) ----------------
    chart = read(CHART)
    has_rdx = "double rdx = ep.Dx / effSinc;" in chart   # F-row evolution: the effective factor owns the step (the skip law)
    has_step = "double xv = rx0 + i * rdx;" in chart
    has_raw_guard = chart.count("if (xv < left || xv > right) continue;") == 2
    ban_old_step = "double xv = rx0 + i * foldDx;" not in chart
    check("M5 (the code carries the laws): SimpleLineChart's sinc branch "
          "steps by the epoch's OWN rdx (ep.Dx/sincFactor), the old "
          "newest-dx step is gone, and BOTH branches wear the window "
          "guard (the one boundary law — the raw clamp stays as the "
          "FP-epsilon net)",
          has_rdx and has_step and has_raw_guard and ban_old_step,
          "rdx=%s step=%s guards=%s ban=%s" %
          (has_rdx, has_step, has_raw_guard, ban_old_step))

    # ---- verdict ----
    failed = [c for c in CHECKS if not c[0]]
    for ok, name, detail in CHECKS:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    if failed:
        print("RESULT: %d of %d checks FAILED" % (len(failed), len(CHECKS)))
        sys.exit(1)
    print("RESULT: all %d checks passed" % len(CHECKS))


if __name__ == "__main__":
    main()
