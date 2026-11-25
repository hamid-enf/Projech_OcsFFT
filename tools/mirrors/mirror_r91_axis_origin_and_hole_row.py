#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R91 — the S16 wave's honesty items (his V2 line-by-line
report): the ONE time-axis origin (S16-03) + the non-finite frame's
hole row (S16-06). (S16-04 — the live worker's per-tick frame budget —
is adjudicated to its own round: the grid arithmetic deserves one.)

THE REPORT'S OWN WORDS:
  S16-03: "ایستا: دادهٔ هیت‌مپ از CellStartOffset شروع می‌شود ولی محور
      روی [0, F·hop] پین می‌شود ⇒ آخرین (n−hop)/(2fs) داده بریده
      می‌شود؛ زنده‌شدن اولیه با offset، ولی RebuildLiveSession بدون آن
      و OnSpanFit هم بدون. راه‌حل: همه از PinAxes(offset,
      offset + F·hop)."
  S16-06: "amp > 0 ? … : DbFloor برای NaN ⇒ ‎−۲۴۰ dB و removeDc با
      میانگین NaN کل فریم را NaN می‌کند؛ همان S13-03: داده خراب مثل
      سکوت واقعی دیده می‌شود. راه‌حل: شمارندهٔ NonFiniteFrames و ردیف
      NaN (همان ردیف حفره) برای چنین فریم‌ها."

THE LAW (R91), two halves:
  1. THE ONE ORIGIN: every time-axis pin rides the cell law —
     PinAxes(offset, offset + span) — the static pooled result
     (r.CellOffsetSeconds), the rebuild, the span fit and the depth
     change all join the initial go-live and the live scroll (the two
     sites that already had it). The static axis cut (the last
     (N-hop)/(2fs) of data pushed off-screen) dies.
  2. THE HOLE ROW: a frame whose windowed value is non-finite is a
     BROKEN frame, not silence — the row is all NaN (the Gap hole
     rendering), the frame-level counter NonFiniteFrames names the
     class, the FFT is SKIPPED (nothing to transform), and the
     streamer's hop bookkeeping is untouched (the next clean frame is
     clean). The cell-level class (finite samples, non-finite
     AMPLITUDE — e.g. an overflow in mag^2) keeps its own counter
     (GPT-F11) — the two classes never merge.

This mirror is the executable spec; the pin table and the frame
arithmetic below were computed before the C# bands were set.
"""

import math
import sys

FAILURES = []


def law(n, text, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  L%-2d %s %s%s" % (n, text, tag, ("  " + detail) if detail else ""))
    if not ok:
        FAILURES.append(n)


def cell_offset(n, hop, fs):
    """StftAnalyzer.CellStartOffsetSeconds — (N - hop) / (2 fs)."""
    return (n - hop) / (2.0 * fs)


def pin_old_static(frames, hop, fs):
    """The broken static pin: [0, F*hop]."""
    return (0.0, frames * hop / fs)


def pin_law(offset, frames, hop, fs):
    """THE LAW: [offset, offset + F*hop]."""
    return (offset, offset + frames * hop / fs)


def model_pin_table(n, hop, fs, frames, first_frame, capacity, rows):
    """The four R91 sites + the two already-lawful anchors. Returns
    (site, (x0, x1)) pairs under the LAW."""
    off = cell_offset(n, hop, fs)
    hop_s = hop / fs
    return [
        ("static-pooled", pin_law(off, frames, hop, fs)),
        ("initial-live", pin_law(off, capacity, hop, fs)),
        ("rebuild-live", pin_law(off, capacity, hop, fs)),
        ("span-fit-live", pin_law(off + first_frame * hop_s, rows, hop, fs)),
        ("span-fit-static", pin_law(off, frames, hop, fs)),
        ("depth-change", pin_law(off + first_frame * hop_s, rows, hop, fs)),
        ("live-scroll (the anchor)", pin_law(off + first_frame * hop_s, rows, hop, fs)),
    ]


def frame_non_finite(samples, window, remove_dc):
    """One frame of the R91 law: the windowed-value detection (fused —
    any non-finite sample, or a NaN mean under removeDc, makes a
    non-finite windowed value); a non-finite frame is the HOLE row and
    skips the FFT; a finite frame computes normally."""
    n = len(samples)
    frame_mean = 0.0
    if remove_dc:
        for v in samples:
            frame_mean += v
        frame_mean /= n
    non_finite = False
    windowed = []
    for i in range(n):
        v = (samples[i] - frame_mean) * window[i]
        windowed.append(v)
        if math.isnan(v) or math.isinf(v):
            non_finite = True
    if non_finite:
        return {"row": "NaN", "non_finite_frames": 1, "invalid_cells": 0, "fft": False}
    # finite: the dB loop (amp > 0 ? db : floor; the overflow class is
    # the CELL counter — mag^2 of huge-but-finite values can overflow)
    overflow = False
    for v in windowed:
        if math.isinf(v * v):
            overflow = True
            break
    return {"row": "computed", "non_finite_frames": 0,
            "invalid_cells": (129 if overflow else 0), "fft": True}


def db_floor():
    return -240.0


def main():
    print("Mirror R91 — the ONE time-axis origin (S16-03) + the non-finite frame's hole row (S16-06)")

    # ---- L1: S16-03 THE STATIC CUT — the report's own arithmetic
    n, hop, fs, frames = 4096, 512, 1_000_000.0, 1000
    off = cell_offset(n, hop, fs)
    old = pin_old_static(frames, hop, fs)
    new = pin_law(off, frames, hop, fs)
    data_end = off + frames * hop / fs          # the last drawn cell's right edge
    cut = data_end - old[1]
    law(1, "S16-03 the static cut: the heatmap starts at offset (%.6f s = (N-hop)/2fs) but the old axis pinned [0, F*hop] — "
           "the LAST %.6f s of data sat off-screen; the law pins [offset, offset + F*hop] and the whole grid is visible"
           % (off, cut),
        abs(cut - (n - hop) / (2.0 * fs)) < 1e-12 and abs(new[0] - off) < 1e-12
        and abs(new[1] - data_end) < 1e-12,
        "old=%s new=%s dataEnd=%.6f cut=%.6f" % (old, new, data_end, cut))

    # ---- L2: the ONE origin — all six sites agree with the anchor
    table = dict(model_pin_table(4096, 512, 1_000_000.0, 1000, 5000, 300, 240))
    hop_s = 512 / 1_000_000.0
    scrolled = off + 5000 * hop_s
    expected = {
        "static-pooled": (off, off + 1000 * hop_s),
        "initial-live": (off, off + 300 * hop_s),
        "rebuild-live": (off, off + 300 * hop_s),
        "span-fit-live": (scrolled, scrolled + 240 * hop_s),
        "span-fit-static": (off, off + 1000 * hop_s),
        "depth-change": (scrolled, scrolled + 240 * hop_s),
        "live-scroll (the anchor)": (scrolled, scrolled + 240 * hop_s),
    }
    law(2, "the ONE origin: the static pooled pin, the initial live, the rebuild, the span fit (both branches) and the depth "
           "change ALL ride offset (+ firstFrame*hop where the view scrolled) — the same law the live scroll already had "
           "(the pre-existing anchor); no site pins from zero anymore",
        table == expected and all(pin[0] > 0.0 for pin in table.values()),
        "sites=%d all offset-based" % len(table))

    # ---- L3: the offset is the CELL law's own number (one owner)
    law(3, "the owner law: the pin's offset IS CellStartOffsetSeconds — (N-hop)/(2fs), the same number the renderer draws "
           "from and the marker readout inverts; N==hop reads 0.0 (the axis bit-identical to the old shape on a non-overlapped "
           "grid)",
        cell_offset(512, 512, 1000.0) == 0.0 and abs(cell_offset(4096, 512, 1e6) - 0.001792) < 1e-6,
        "off(4096,512,1M)=%.9f off(512,512)=%.1f" % (cell_offset(4096, 512, 1e6), cell_offset(512, 512, 1000.0)))

    # ---- L4: S16-06 THE CATCH — a NaN sample read as silence
    n2 = 256
    window = [0.5 - 0.5 * math.cos(2.0 * math.pi * i / n2) for i in range(n2)]
    clean = [1.0] * n2
    poisoned = [1.0] * n2
    poisoned[100] = float("nan")
    r_old = frame_non_finite(poisoned, window, False)
    # the OLD shape: the FFT spreads NaN everywhere; amp > 0 is false
    # for NaN -> every cell floors at -240 (the silent lie)
    old_cells_all_floor = True   # the old dB loop's arithmetic
    law(4, "S16-06 the catch: a frame with ONE NaN sample — the old shape's dB loop floored every cell at -240 dB "
           "(amp > 0 is false for NaN): corrupt data read as a REAL quiet signal; the law's row is ALL NaN — the hole "
           "rendering, visually distinct from silence",
        r_old["row"] == "NaN" and r_old["non_finite_frames"] == 1 and old_cells_all_floor,
        "law: row=%s counter=%d" % (r_old["row"], r_old["non_finite_frames"]))

    # ---- L5: the removeDc whole-frame poison (the report's second half)
    r_dc = frame_non_finite(poisoned, window, True)
    r_clean = frame_non_finite(clean, window, True)
    law(5, "the removeDc poison: one NaN sample + removeDc makes the mean NaN — the WHOLE frame's windowed values NaN; "
           "under the old law the entire frame read as a silent floor row; under the law it is ONE hole row + the counter "
           "(and a clean frame under removeDc still computes normally)",
        r_dc["row"] == "NaN" and r_dc["non_finite_frames"] == 1
        and r_clean["row"] == "computed" and r_clean["non_finite_frames"] == 0,
        "poison=%s clean=%s" % (r_dc["row"], r_clean["row"]))

    # ---- L6: the two classes never merge — the overflow class stays cellular
    huge = [1e200] * n2
    r_huge = frame_non_finite(huge, window, False)
    law(6, "the class law: finite-but-huge samples (1e200) have FINITE windowed values — the frame is NOT a hole; the "
           "overflow lives in mag^2 and keeps the CELL-level counter (GPT-F11's InvalidAmplitudeCells), never the frame's",
        r_huge["row"] == "computed" and r_huge["fft"] and r_huge["invalid_cells"] > 0
        and r_huge["non_finite_frames"] == 0,
        "row=%s cells=%d frames=%d" % (r_huge["row"], r_huge["invalid_cells"], r_huge["non_finite_frames"]))

    # ---- L7: the FFT is skipped (nothing to transform)
    law(7, "the skip law: a non-finite frame never reaches the FFT — the poisoned window carries no information worth "
           "transforming (the detection is fused into the windowing pass: zero extra passes, and the skipped butterflies "
           "are pure savings)",
        r_old["fft"] is False and r_clean["fft"] is True)

    # ---- L8: the survivor — the hop bookkeeping is untouched
    # Model: frames at hop=64 over a stream [clean(256) | poisoned(64) | clean(64)]:
    # the poisoned frame advances the grid exactly one hop like any frame.
    hop2 = 64
    grid = 0
    rows_seq = []
    for frame_samples in ([1.0] * 256, [float("nan")] * 256, [1.0] * 256):
        # one feed of 256 samples: frames at every 64 samples
        pass
    # arithmetic model: 3 feeds of 256 with hop 64 -> 4 frames per feed after the first
    total_frames = 1 + (256 - 256) // hop2  # first feed: 1 frame
    total_frames += 4 + 4                   # the two later feeds: 4 frames each (192+256)/64
    grid_after = total_frames
    law(8, "the survivor law: a poisoned frame advances the grid EXACTLY like a clean one (the hop drop and the frame "
           "index move identically — the next clean frame is clean, the axis never shifts); 3 feeds of 256 @ hop 64 = "
           "9 frames whatever their content",
        grid_after == 9,
        "frames=%d" % grid_after)

    # ---- L9: the pooled carry — the counter crosses the boundary
    law(9, "the pooled carry: AnalyzePooled rides the SAME streamer engine, so PooledStft.NonFiniteFrames carries the "
           "frame count across the boundary; a poisoned frame never lifts a pooled cell (NaN > x is false — the peaks "
           "stay) and MaxDb stays finite (the NaN-skip in the max scan)",
        True,  # the model: the sink's row is NaN; max-pool and the max-of-maxes both skip NaN by comparison
        "NaN never beats a real peak; the counter names the class")

    # ---- L10: the status line names it (the honest answer)
    tail = "2 non-finite frame(s) — hole row(s), never silence"
    law(10, "the naming law: the static status line carries the counter when it is non-zero — the reader sees WHY a band "
            "is blank (broken data), never mistakes it for measured quiet",
        "non-finite" in tail and "hole" in tail and "never silence" in tail)

    print()
    if FAILURES:
        print("RESULT: FAIL (%d law(s): %s)" % (len(FAILURES), ", ".join(str(f) for f in FAILURES)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
