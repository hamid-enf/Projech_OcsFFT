#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R84 — S16-02 (his V2 line-by-line report): the static STFT
analysis that ate the UI thread and the memory.

THE REPORT'S OWN WORDS: OnAnalyze calls StftAnalyzer.Analyze
SYNCHRONOUSLY on the whole loaded capture, on the UI thread; Analyze
builds one double[bins] row per frame, Render copies it ALL into
double[bins, frames], and SetData builds a fresh series — for 100M
samples, N=4096, hop=N/4 that is ~98k frames x 2049 bins x 8 B =
1.6 GB for Db AND 1.6 GB for z: OOM or a multi-minute freeze, with
the UI dead the whole time. His acceptance: a 100M-sample file keeps
the UI responsive with < 200 MB extra memory.

THE LAW (R84), three halves:
  1. THE BOUNDED RESULT: the static analysis pools as it computes —
     the frame rows ride the STREAMER's sink law (one reused row
     buffer) straight into the ONE display matrix z[bins, columns],
     max-pooled, where columns <= MaxPooledColumns (4096, his own
     number) AND bins*columns <= PooledCellBudget (8 Mi cells =
     64 MB). The FULL frame x bin matrix NEVER exists — not even
     transiently. When the frames fit (columns == frames) the result
     is the IDENTITY: z holds every row exactly, and ColumnSeconds
     is HopSeconds BIT-EXACT (the axis does not move by one ulp —
     the existing goldens keep passing untouched).
  2. THE POOLING LAW (one law with the chart's own PoolGrid):
     column c owns frames [c*F/C, max(c*F/C+1, (c+1)*F/C)) —
     integer block edges, the last block absorbs the remainder; a
     column's value is the MAX over its block (peaks kept, his
     words); the seed is the dB FLOOR, so silence pools to the floor
     bit-exact (never 0 dB, never -inf). FrameCount stays the TRUE
     count — the axis and the duration stay honest under pooling.
  3. THE HONEST READOUT + EXPORT: the renderer draws uniform cells
     (x-start = the P2-9 cell offset, x-step = span/columns — the
     span EXACT), and the marker readout inverts THAT cell (floor) —
     the same numbers, one owner. The CSV export streams the FULL
     resolution from the samples through the same frame engine —
     byte-identical to the old WriteStftCsv on the same data — so
     pooling the display never degrades the export.

The engine here is numpy's rfft on BOTH sides (batch and pooled
replicas share ONE frame-row law): this mirror's laws are the
POOLING, budget, block, step, readout and export laws; the frame
numerics' own C# parity is p211's and the stage-5.7 batch/live
bit-parity contract, not re-proven here. The pooled replica models
the C# shape exactly: chunked feeding (64k samples), a staging
buffer that drops exactly hop per frame, a sink that receives
(row, globalFrameIndex) and advances the column by the block law.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

import numpy as np

DB_FLOOR = -240.0
MAX_POOLED_COLUMNS = 4096          # his own number
POOLED_CELL_BUDGET = 8 * 1024 * 1024   # 8 Mi cells = 64 MB of doubles
CHUNK = 65536                      # the C# feed chunk (samples)


# ------------------------------------------------ the shared frame law
def hann(n):
    """The periodic Hann (WindowFunctions.Value's own law)."""
    i = np.arange(n)
    return 0.5 - 0.5 * np.cos(2.0 * np.pi * i / n)


def frame_row(frame, w, cg):
    """window -> rfft -> the one-sided CG-compensated PEAK dB row
    (both replicas share this ONE law — the mirror's comparisons are
    exact by construction, so only the POOLING path is under test)."""
    spec = np.fft.rfft(frame * w)
    bins = len(spec)
    k = np.arange(bins)
    scale = np.where((k == 0) | (k == bins - 1), 1.0, 2.0) / len(frame)
    amp = np.abs(spec) * scale / cg
    with np.errstate(divide="ignore", invalid="ignore"):
        db = 20.0 * np.log10(amp)
    db = np.where(amp > 0, db, DB_FLOOR)
    return np.maximum(db, DB_FLOOR)


def cell_start(f, hop, n, fs):
    """The P2-9 cell law: (k*hop + (N-hop)/2)/fs."""
    return (f * hop + (n - hop) / 2.0) / fs


# ------------------------------------------------ the two analyzers
def analyze_batch(sig, fs, n, hop, cg=0.5):
    """The OLD law's replica: the FULL frames x bins matrix."""
    frames = 1 + (len(sig) - n) // hop
    bins = n // 2 + 1
    w = hann(n)
    db = np.empty((frames, bins))
    starts = np.empty(frames)
    for f in range(frames):
        db[f, :] = frame_row(sig[f * hop:f * hop + n], w, cg)
        starts[f] = cell_start(f, hop, n, fs)
    return {
        "frames": frames, "bins": bins, "db": db, "starts": starts,
        "max_db": float(db.max()), "live_cells": frames * bins,
    }


class Cancelled(Exception):
    pass


def pooled_column_count(frames, bins):
    """The cap law: min(frames, 4096) and the cell budget — >= 1."""
    by_columns = min(frames, MAX_POOLED_COLUMNS)
    by_budget = POOLED_CELL_BUDGET // bins
    return max(1, min(by_columns, by_budget))


def column_frame_block(frames, columns, c):
    """The block law — PoolGrid's own shape: integer block edges, the
    last block absorbs the remainder, every block non-empty."""
    f0 = c * frames // columns
    f1 = max(f0 + 1, (c + 1) * frames // columns)
    return f0, f1


def analyze_pooled(sig, fs, n, hop, cg=0.5, progress=None, cancel=None):
    """The NEW law's replica: the streamer-fed, max-pooled, bounded
    analysis — ONE matrix z[bins, columns], ONE reused row, the full
    frame matrix never exists."""
    length = len(sig)
    frames = 1 + (length - n) // hop
    bins = n // 2 + 1
    columns = pooled_column_count(frames, bins)
    w = hann(n)
    z = np.full((bins, columns), DB_FLOOR)      # the SEED law: the floor
    row = np.empty(bins)                        # the ONE reused row (the sink law)

    # the streamer replica: staging buffer + the hop scheduler
    buf = np.empty(n)
    buf_count = 0
    emitted = 0
    col = 0
    colf0, colf1 = column_frame_block(frames, columns, 0)
    offset = 0
    while offset < length:
        if cancel is not None and cancel():
            raise Cancelled()
        take = min(CHUNK, length - offset)
        for i in range(take):
            buf[buf_count] = sig[offset + i]
            buf_count += 1
            if buf_count == n:
                row[:] = frame_row(buf, w, cg)   # window -> rfft -> dB
                # ---- the sink: (row, globalFrameIndex) ----
                while emitted >= colf1:
                    col += 1
                    colf0, colf1 = column_frame_block(frames, columns, col)
                np.maximum(z[:, col], row, out=z[:, col])   # peaks kept
                emitted += 1
                buf[:n - hop] = buf[hop:]                    # drop exactly hop
                buf_count = n - hop
        offset += take
        if progress is not None:
            progress(offset, length)
    assert emitted == frames, (emitted, frames)

    max_db = float(z.max())                     # max of maxes — associative
    hop_seconds = hop / fs
    step = hop_seconds if columns == frames else frames * hop_seconds / columns
    return {
        "frames": frames, "bins": bins, "columns": columns, "z": z,
        "max_db": max_db,
        "cell_offset": (n - hop) / (2.0 * fs),   # the P2-9 law, one owner
        "step": step,
        "live_cells": bins * columns + bins,     # the matrix + the ONE row
    }


# ------------------------------------------------ the two readouts
def old_cell_db(batch, t, f_hz, fs, n, hop):
    """The OLD CellDb law: floor((t*fs - (N-hop)/2)/hop)."""
    frame = int(math.floor((t * fs - (n - hop) / 2.0) / hop))
    bin_ = int(math.floor(f_hz / (fs / n)))
    if frame < 0 or frame >= batch["frames"] or bin_ < 0 or bin_ >= batch["bins"]:
        return None
    return batch["db"][frame, bin_], frame, bin_


def pooled_cell_db(pooled, t, f_hz, bin_width_hz):
    """(the real law — kept separate so the placeholder above never
    ships; the readout's bin inversion is SciChart's own floor)"""
    if t < 0 or f_hz < 0:
        return None
    if t < pooled["cell_offset"]:
        return None
    col = int(math.floor((t - pooled["cell_offset"]) / pooled["step"]))
    bin_ = int(math.floor(f_hz / bin_width_hz))
    if col < 0 or col >= pooled["columns"] or bin_ < 0 or bin_ >= pooled["bins"]:
        return None
    return pooled["z"][bin_, col], col, bin_


# ------------------------------------------------ the export bridge
def g17(x):
    """A faithful round-trip number text (the C# law rides G17)."""
    x = float(x)   # repr(np.float64) is "np.float64(...)" on numpy>=2 — the text is the DOUBLE's
    if x != x or math.isinf(x):
        return "null"
    return repr(x)


def write_stft_csv_batch(batch, bin_width_hz):
    """The R52 law: one row per frame, field by field."""
    out = ["time_s"]
    for k in range(batch["bins"]):
        out.append(",")
        out.append(g17(k * bin_width_hz))
    out.append("\r\n")
    for f in range(batch["frames"]):
        out.append(g17(batch["starts"][f]))
        for k in range(batch["bins"]):
            out.append(",")
            out.append(g17(batch["db"][f, k]))
        out.append("\r\n")
    return "".join(out)


def write_stft_csv_streaming(sig, fs, n, hop, cg=0.5, bin_width_hz=1.0,
                             progress=None, cancel=None):
    """The R84 export: stream the FULL resolution from the samples
    through the same frame engine — the matrix never exists, not even
    in the writer."""
    frames = 1 + (len(sig) - n) // hop
    bins = n // 2 + 1
    w = hann(n)
    parts = ["time_s"]
    for k in range(bins):
        parts.append(",")
        parts.append(g17(k * bin_width_hz))
    parts.append("\r\n")
    buf = np.empty(n)
    buf_count = 0
    emitted = 0
    offset = 0
    while offset < len(sig):
        if cancel is not None and cancel():
            raise Cancelled()
        take = min(CHUNK, len(sig) - offset)
        for i in range(take):
            buf[buf_count] = sig[offset + i]
            buf_count += 1
            if buf_count == n:
                row = frame_row(buf, w, cg)
                parts.append(g17(cell_start(emitted, hop, n, fs)))
                for k in range(bins):
                    parts.append(",")
                    parts.append(g17(row[k]))
                parts.append("\r\n")
                emitted += 1
                buf[:n - hop] = buf[hop:]
                buf_count = n - hop
        offset += take
        if progress is not None:
            progress(offset, len(sig))
    assert emitted == frames
    return "".join(parts), emitted


# ------------------------------------------------ the laws
def main():
    rng = np.random.default_rng(84)
    failures = []

    def law(idx, name, ok, detail=""):
        print(("  L%-2d %-58s %s %s" % (idx, name, "PASS" if ok else "FAIL", detail)).rstrip())
        if not ok:
            failures.append(idx)

    # ---- L1: THE IDENTITY BRIDGE — frames fit => z IS the matrix,
    #          the step is HopSeconds BIT-EXACT (the axis does not move)
    n, hop, fs = 256, 64, 256.0
    sig = rng.standard_normal(256 + 199 * 64)   # 200 frames
    batch = analyze_batch(sig, fs, n, hop)
    pooled = analyze_pooled(sig, fs, n, hop)
    ok = (pooled["columns"] == pooled["frames"] == 200
          and np.array_equal(pooled["z"], batch["db"].T)
          and pooled["step"] == hop / fs
          and pooled["max_db"] == batch["max_db"])
    law(1, "identity: z == Db^T exactly, step == hop/fs bit-exact", ok,
        "columns=%d frames=%d maxΔ=%s" % (
            pooled["columns"], pooled["frames"],
            "0" if np.array_equal(pooled["z"], batch["db"].T) else "!="))
    # cancelled-before-the-first-chunk never reports progress
    fired = []
    try:
        analyze_pooled(sig, fs, n, hop, progress=lambda d, t: fired.append(d),
                       cancel=lambda: True)
        cancelled_ok = False
    except Cancelled:
        cancelled_ok = len(fired) == 0
    law(1, "identity: a pre-cancelled call refuses before any work", cancelled_ok,
        "progress_fired=%d" % len(fired))

    # ---- L2: THE COLUMN CAP — his own number (4096); the budget does
    #          not bind at small bins
    sig5k = rng.standard_normal(256 + 5000 * 64)   # 5001 frames
    p5k = analyze_pooled(sig5k, fs, n, hop)
    law(2, "the column cap: 5001 frames x 129 bins -> 4096 columns",
        p5k["columns"] == MAX_POOLED_COLUMNS and p5k["frames"] == 5001,
        "columns=%d (budget arm would give %d)" % (
            p5k["columns"], POOLED_CELL_BUDGET // 129))

    # ---- L3: THE CELL BUDGET — the big-N arm binds BEFORE the cap
    n4, hop4, fs4 = 4096, 1024, 48000.0
    sig4 = rng.standard_normal(4096 + 4099 * 1024)   # 4100 frames, 2049 bins
    p4 = analyze_pooled(sig4, fs4, n4, hop4)
    law(3, "the cell budget: 4100 frames x 2049 bins -> 4094 columns (<= 64 MB)",
        p4["columns"] == POOLED_CELL_BUDGET // 2049
        and p4["bins"] * p4["columns"] <= POOLED_CELL_BUDGET,
        "columns=%d cells=%d budget=%d" % (
            p4["columns"], p4["bins"] * p4["columns"], POOLED_CELL_BUDGET))

    # ---- L4: THE BLOCK LAW — one law with PoolGrid: contiguous,
    #          non-empty, the last absorbs; max-pool exact vs batch
    ok_blocks = True
    for (fr, cols) in [(5001, 4096), (4100, 4093), (137, 100), (7, 5), (12, 12)]:
        prev_end = 0
        for c in range(cols):
            f0, f1 = column_frame_block(fr, cols, c)
            if f0 != prev_end or f1 <= f0 or f1 > fr:
                ok_blocks = False
                break
            prev_end = f1
        if prev_end != fr or cols > fr:
            ok_blocks = False
    b5 = analyze_batch(sig5k[: 256 + 400 * 64], fs, n, hop)   # 401 frames (identity-ish twin for exactness)
    p5k_small = analyze_pooled(sig5k[: 256 + 400 * 64], fs, n, hop)
    exact_pool = True
    if p5k_small["columns"] != 401:
        exact_pool = False
    else:
        for c in range(401):
            f0, f1 = column_frame_block(401, 401, c)
            if not np.array_equal(p5k_small["z"][:, c], b5["db"][f0:f1, :].max(axis=0)):
                exact_pool = False
                break
    law(4, "the block law: contiguous non-empty cover + max-pool == max over the block",
        ok_blocks and exact_pool)

    # ---- L5: THE SPAN LAW — the axis stays honest under pooling
    span_true = p5k["frames"] * (hop / fs)
    span_drawn = p5k["columns"] * p5k["step"]
    ok5 = (abs(span_drawn - span_true) <= 1e-9 * span_true
           and abs(span_drawn - span_true) >= 0
           and p5k["step"] == p5k["frames"] * (hop / fs) / p5k["columns"])
    law(5, "the span law: columns x step == frames x hop/fs (the TRUE duration)",
        ok5, "drawn=%.12f true=%.12f" % (span_drawn, span_true))

    # ---- L6: THE READOUT — invert THE DRAWN CELL; the identity
    #          bridge to the old CellDb law; honest misses outside
    binw = fs / n
    ok6 = True
    t = p5k["cell_offset"]   # the walk starts AT the first drawn cell (t=0 is the honest miss before it)
    while t < span_true:
        f_hz = 100.0
        got = pooled_cell_db(p5k, t, f_hz, binw)
        col = int(math.floor((t - p5k["cell_offset"]) / p5k["step"]))
        if got is None or got[0] != p5k["z"][got[2], col]:
            ok6 = False
            break
        t += p5k["step"] * 0.37
    # the identity case reads the OLD law's own cells (away from boundaries)
    for probe in [0.5, 1.13, 2.77, 6.5, 11.1]:
        old = old_cell_db(batch, probe, 100.0, fs, n, hop)
        new = pooled_cell_db(pooled, probe, 100.0, binw)
        if old is None or new is None or old[0] != new[0] or old[1] != new[1] or old[2] != new[2]:
            ok6 = False
    # the honest misses: before the first cell, past the end, past Nyquist
    ok6 = ok6 \
        and pooled_cell_db(pooled, pooled["cell_offset"] - 1e-9, 100.0, binw) is None \
        and pooled_cell_db(pooled, pooled["cell_offset"] + (pooled["frames"] + 1) * pooled["step"], 100.0, binw) is None \
        and pooled_cell_db(pooled, 1.0, fs / 2 + 1.0, binw) is None \
        and pooled_cell_db(pooled, -1.0, 100.0, binw) is None
    law(6, "the readout: the drawn cell's own value; identity == the old CellDb; honest misses", ok6)

    # ---- L7: THE MAX LAW — peaks survive the pool (a loud burst in
    #          one frame owns its column) and MaxDb is the true max
    burst = rng.standard_normal(256 + 199 * 64) * 0.01
    k = 60
    i0 = k * hop
    burst[i0:i0 + n] += 0.9 * np.sin(2.0 * np.pi * 32 * np.arange(n) / n)
    bb = analyze_batch(burst, fs, n, hop)
    # force pooling on this small capture by capping the mirror's law
    # at its real scale: 200 frames is identity, so the burst law rides
    # the 5001-frame capture: inject the burst there instead
    big = rng.standard_normal(256 + 5000 * 64) * 0.01
    kbig = 1234
    big[kbig * hop:kbig * hop + n] += 0.9 * np.sin(2.0 * np.pi * 32 * np.arange(n) / n)
    pb = analyze_pooled(big, fs, n, hop)
    bb2 = analyze_batch(big, fs, n, hop)
    col_of_burst = None
    for c in range(pb["columns"]):
        f0, f1 = column_frame_block(pb["frames"], pb["columns"], c)
        if f0 <= kbig < f1:
            col_of_burst = c
            break
    tone_bin = 32
    ok7 = (col_of_burst is not None
           and pb["z"][tone_bin, col_of_burst] == bb2["db"][kbig, tone_bin]
           and pb["max_db"] == bb2["max_db"])
    law(7, "peaks kept: the burst frame's tone bin survives its column; MaxDb exact",
        ok7, "burst col=%s z=%.6f db=%.6f" % (
            col_of_burst, pb["z"][tone_bin, col_of_burst], bb2["db"][kbig, tone_bin]))

    # ---- L8: THE SEED LAW — silence pools to the FLOOR bit-exact
    silence = np.zeros(256 + 199 * 64)
    ps = analyze_pooled(silence, fs, n, hop)
    ok8 = bool(np.all(ps["z"] == DB_FLOOR)) and ps["max_db"] == DB_FLOOR
    law(8, "the seed law: a silent block pools to the -240 floor bit-exact", ok8)

    # ---- L9: THE NO-MATRIX LAW — the pooled path's live cells are
    #          the matrix + ONE row; the batch's grow with the frames
    sig60k = rng.standard_normal(256 + 60000 * 64)   # 60001 frames
    p60k = analyze_pooled(sig60k, fs, n, hop)
    batch_live = 60001 * 129
    pooled_live = p60k["live_cells"]
    ok9 = (pooled_live == 129 * p60k["columns"] + 129
           and p60k["columns"] == 4096
           and pooled_live * 14 < batch_live)
    law(9, "no matrix: pooled live cells = bins*columns + 1 row (14x less at 60k frames)",
        ok9, "pooled=%d batch=%d ratio=%.1f" % (
            pooled_live, batch_live, batch_live / float(pooled_live)))

    # ---- L10: THE EXPORT BRIDGE — streaming from the samples is
    #           byte-identical to the old row-per-frame writer, and a
    #           POOLED capture still exports FULL resolution
    csv_batch = write_stft_csv_batch(batch, binw)
    csv_stream, rows_small = write_stft_csv_streaming(sig, fs, n, hop, bin_width_hz=binw)
    ok10 = (csv_batch == csv_stream and rows_small == 200)
    csv_pooled, rows_pooled = write_stft_csv_streaming(sig5k, fs, n, hop, bin_width_hz=binw)
    ok10 = ok10 and rows_pooled == 5001   # NOT 4096 — the export never pools
    # and the streamed bytes match the batch law on the pooled capture too
    b5k = analyze_batch(sig5k, fs, n, hop)
    ok10 = ok10 and write_stft_csv_batch(b5k, binw) == csv_pooled
    law(10, "the export bridge: streamed == batch bytes; pooled captures export FULL frames",
        ok10, "rows=%d/%d bytes_equal=%s" % (
            rows_small, rows_pooled, csv_batch == csv_stream))

    print()
    if failures:
        print("RESULT: FAIL (%d law(s): %s)" % (len(failures), ", ".join(str(f) for f in failures)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
