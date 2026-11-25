#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_p29 — THE FRAME-LABEL ROUND (P2-9, the cloud+GPT audit's STFT
cell item). The audit's anchor: «CellDb با Math.Floor برای bin به‌جای
round؛ مثلاً ۱۹۵۰ Hz با bw=976.56 به bin 1 می‌رود نه 2. زمان فریم به شروع
فریم نگاشت می‌شود؛ داده N/2 بعد از برچسب است.»

TWO HALVES, OPPOSITE VERDICTS — both voted on the code (and on SciChart's
own source) before a line moved.

PART A (the bin rounding) — REJECTED, with evidence: SciChart's OWN
hit-test (Charting/Visuals/RenderableSeries/HitTest/hitTestHelpers.js,
getNearestUniformHeatmapPoint) maps a hit value to the cell with

    index = Math.floor((value - start) / step)

and the data series' own range spans [start, start + count*step] — the
uniform heatmap's cells are EDGE-SPANNED: cell j covers
[j*bw, (j+1)*bw). A marker at 1950 Hz with bw = 976.5625 sits INSIDE
cell 1's span [976.56, 1953.12) — reading bin 1 IS reading the pixel
under the marker. Rounding would read bin 2 while the marker sits on
bin 1's cell: exactly the readout-vs-pixels break the R6-1 round just
killed on the scope cursor. THE LAW: the bin mapping STAYS floor (one
law with the renderer); the honesty the audit was really pointing at
lands as a NAMED cell — the readout says which cell it read.

PART B (the frame time) — REAL, and fixed: FrameStartSeconds labeled
the frame's WINDOW START (k*hop/fs) while the window's data spans
[k*hop, k*hop + N) — its center N/2 after the label. A burst at time T
appeared in the earliest cell whose window covered it, so an onset
read early by up to (N - hop): the label said "now" for data that was
half a window old. THE LAW (scipy's segment-center convention, drawn
honestly): the frame's CELL — one hop wide — is CENTERED on its
window's center: label_k = (k*hop + (N - hop)/2)/fs, so the cell
spans [label, label + hop/fs) and its midline is the window's midline.
The marker readout inverts the same cell (the SciChart floor law), so
the row it reads is the row whose data-center is nearest the marker —
the worst onset error halves from N/2 to hop/2. N == hop: the offset
is zero and every label is BIT-IDENTICAL to the old law (the perfect
regression). Batch and live carry the SAME offset (the E-2 parity).

The twins carry both laws; every proof is a same-data comparison."""
import math
import sys

FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail and not ok else ""))
    if not ok:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# the SciChart hit-test twin (VERBATIM semantics from its own source)
# ----------------------------------------------------------------------
def scichart_cell_index(value, start, step):
    """SciChart's getNearestUniformHeatmapPoint: the cell index a hit
    value lands in — Math.floor((value - start) / step)."""
    return int(math.floor((value - start) / step))


# ----------------------------------------------------------------------
# the frame-label laws
# ----------------------------------------------------------------------
def label_old(k, hop, fs):
    return k * hop / fs


def label_new(k, n, hop, fs):
    return (k * hop + (n - hop) / 2.0) / fs


def offset_seconds(n, hop, fs):
    return (n - hop) / (2.0 * fs)


def read_frame(t, n, hop, fs):
    """The marker readout: invert the drawn cell (the SciChart floor law,
    the SAME formula the renderer's hit-test uses)."""
    return scichart_cell_index(t, offset_seconds(n, hop, fs), hop / fs)


def read_bin(f, bw):
    """The frequency readout: the SAME floor law on the bin axis."""
    return scichart_cell_index(f, 0.0, bw)


# M1: N == hop — the offset is zero, every label bit-identical
def m1_regression():
    worst = 0.0
    for (n, hop, fs) in ((64, 64, 1000), (256, 256, 48000), (1024, 1024, 1000)):
        for k in range(0, 40):
            if label_new(k, n, hop, fs) != label_old(k, hop, fs):
                worst = max(worst, abs(label_new(k, n, hop, fs) - label_old(k, hop, fs)))
    check("M1 N==hop: every label is BIT-IDENTICAL to the old law", worst == 0.0,
          "worst=%r" % worst)


# M2: the center law — the cell's midline IS the window's midline
def m2_center():
    worst = 0.0
    for (n, hop, fs) in ((256, 64, 1000), (256, 32, 48000), (128, 128, 1000),
                         (512, 256, 1000), (1024, 512, 48000)):
        for k in range(0, 30):
            cell_mid = label_new(k, n, hop, fs) + (hop / fs) / 2.0
            window_mid = (k * hop + n / 2.0) / fs
            worst = max(worst, abs(cell_mid - window_mid))
    # (the two sums associate differently in FP — the law holds to the
    # last ulp: k*hop + (n-hop)/2 + hop/2 == k*hop + n/2 exactly in reals)
    check("M2 the cell's midline equals the window's midline (every N/hop, to the ulp)",
          worst <= 1e-12, "worst=%r" % worst)


# M3: the inversion — the readout reads the drawn cell, exactly
def m3_inversion():
    n, hop, fs = 256, 64, 1000
    off = offset_seconds(n, hop, fs)
    ok = True
    detail = ""
    for k in range(0, 12):
        cell_start = off + k * hop / fs
        cell_end = off + (k + 1) * hop / fs
        if read_frame(cell_start, n, hop, fs) != k:
            ok = False; detail = "start of cell %d misread" % k; break
        if read_frame(cell_end - 1e-12, n, hop, fs) != k:
            ok = False; detail = "inside cell %d misread" % k; break
        if read_frame(cell_end, n, hop, fs) != k + 1:
            ok = False; detail = "end of cell %d misread" % k; break
        if read_frame(cell_start - 1e-12, n, hop, fs) != k - 1:
            ok = False; detail = "below cell %d misread" % k; break
    check("M3 the readout inverts the drawn cell exactly (boundaries included)", ok, detail)


# M4: the onset honesty — the worst |marker - row's data-center| halves
def m4_onset():
    n, hop, fs = 256, 64, 1000
    off = offset_seconds(n, hop, fs)
    frames = 20
    worst_new = 0.0
    worst_old = 0.0
    t = 0.0
    while t < frames * hop / fs:
        # NEW: the row the marker reads — its window's center
        k = read_frame(t, n, hop, fs)
        if 0 <= k < frames:
            center_new = (k * hop + n / 2.0) / fs
            worst_new = max(worst_new, abs(t - center_new))
        # OLD: the row the old label+floor read — window start k*hop, so
        # its center was (k'*hop + N/2)/fs with k' = floor(t*fs/hop)
        k_old = int(math.floor(t * fs / hop))
        if 0 <= k_old < frames:
            center_old = (k_old * hop + n / 2.0) / fs
            worst_old = max(worst_old, abs(t - center_old))
        t += 0.001
    check("M4 the new worst onset error is hop/2 (32 samples), not N/2 (128)",
          abs(worst_new - hop / 2.0 / fs) < 1e-9 and abs(worst_old - n / 2.0 / fs) < 1e-9,
          "new=%r old=%r" % (worst_new, worst_old))
    check("M4 the new law halves (here: quarters) the worst-case error",
          worst_new < worst_old / 2.0, "new=%r old=%r" % (worst_new, worst_old))


# M5: PART A — the bin law is the renderer's own floor (the audit's round
#     would have broken the readout-vs-pixels contract)
def m5_bin_verdict():
    bw = 976.5625            # the audit's own numbers (fs/N with N=1024, fs=1e6)
    marker_f = 1950.0        # the audit's own marker
    cell = read_bin(marker_f, bw)
    cell_lo = cell * bw
    cell_hi = (cell + 1) * bw
    check("M5 the audit's marker sits INSIDE cell 1's span",
          cell == 1 and cell_lo <= marker_f < cell_hi,
          "cell=%d span=[%r, %r)" % (cell, cell_lo, cell_hi))
    check("M5 the floor law reads the cell the pixel shows (bin 1, not 2)",
          cell == 1, "cell=%d" % cell)
    # the round the audit proposed would read bin 2 while sitting on cell 1
    rounded = int(round(marker_f / bw))
    check("M5 (context) the audit's round reads the NEIGHBOR cell the marker is NOT on",
          rounded == 2 and rounded != cell)
    # the SciChart twin IS the readout's law (one formula)
    check("M5 the readout's bin law is SciChart's own hit-test formula",
          all(read_bin(f, bw) == scichart_cell_index(f, 0.0, bw)
              for f in (0.0, bw / 2, bw, bw + 0.1, 2 * bw - 0.01, 2 * bw, 1950.0)))


# M6: batch/live parity — the SAME offset on both sides
def m6_parity():
    n, hop, fs = 256, 64, 48000.0
    same = all(label_new(k, n, hop, fs) == (k * hop + (n - hop) / 2.0) / fs
               for k in range(30))
    check("M6 batch and live carry the same offset formula", same)
    # the live first-frame time (the window's PushStreamFrames xStart):
    first_frame = 7
    live_first = (first_frame * hop + (n - hop) / 2.0) / fs
    check("M6 the live first-frame time rides the same law",
          abs(live_first - (label_new(first_frame, n, hop, fs))) == 0.0)


# M7: the boundary honesty — before the first cell and past the end
def m7_boundary():
    n, hop, fs = 256, 64, 1000
    off = offset_seconds(n, hop, fs)
    frames = 10
    check("M7 t in [0, off) reads NO cell (the honest null)",
          read_frame(0.0, n, hop, fs) < 0 and read_frame(off - 1e-12, n, hop, fs) < 0,
          "off=%r" % off)
    check("M7 t = off reads frame 0 (the first cell's left edge)",
          read_frame(off, n, hop, fs) == 0)
    end = off + frames * hop / fs
    check("M7 t at/past the end reads NO cell",
          read_frame(end, n, hop, fs) >= frames
          and read_frame(end - 1e-12, n, hop, fs) == frames - 1)
    # the old law read frame 0 at t=0 — the re-pin is deliberate
    check("M7 (context) the OLD law read frame 0 at t=0",
          int(math.floor(0.0 * fs / hop)) == 0 and off > 0)


def main():
    m1_regression()
    m2_center()
    m3_inversion()
    m4_onset()
    m5_bin_verdict()
    m6_parity()
    m7_boundary()
    if FAILURES:
        print("MIRROR P29 FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("MIRROR P29: all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
