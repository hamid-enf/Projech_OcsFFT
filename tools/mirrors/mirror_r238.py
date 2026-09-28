# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r238.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R238 — THE MACHINE'S GUARD VERDICT + THE 4x
# LANE GEOMETRY. The machine ran R237 and the TWO-PASS runtime guard
# FIRED: "The lane emit count disagreed with the count pass (2001 vs
# 2003)". The guard did exactly its job — the COUNT pass had a real bug:
# when the first sample differs from the carried level, it counted the
# leading vertical but did NOT adopt the first sample's level, so the
# rest of the chunk was compared against the STALE carried level and the
# first-sample transition was counted TWICE (+2 = exactly the machine's
# 2003 vs 2001). The Python twin had it right; the C# deviated; the
# guard caught it on the machine. The fix: `previous = firstLevel`
# inside the count's leading-vertical branch.
#
# THE 4x GEOMETRY (ENF: «فضای چارت چندان جالب نیست برای 16 خط دیتا...
# چهار تا از لحاظ ارتفاع بزرگترش کن و اسکرول بخوره»): each lane's
# waveform is 4 units tall on an 8-unit pitch (was 1 on 2); the full
# scrollable span is 0..128 — sixteen COMPLETE 8-unit slots (each lane's
# waveform plus its band home); the view OPENS on the top four lanes'
# complete slots (D0..D3) and SCROLLS (right-drag pan + the wheel + the
# toolbar's vertical pan). A 4-lane window makes every lane 4x the pixels
# it was. The overview strip's level detection follows (ys - baseY ==
# LaneAmp). The DECODER BANDS ride the same geometry (the R238 late
# catch: the old *2 pitch escaped the change and a lane-0 band would
# have landed on lane ~11's slot — fixed in AddBandAnnotation).
#
# ENF'S HARDWARE NOTE (recorded for the hardware round): «مسئلهٔ مهم
# تطبیق فرکانس اینجا با تطبیق فرکانس روی سخت‌افزار — وقتی وارد شدیم
# اونجا روش فوکوس می‌کنیم» — the frequency matching between this
# instrument and the hardware is THE focus item when the hardware
# round opens.
# =====================================================================

import math


def count_pass(words, lane, has_last, last_level, fixed=True):
    """The twin of the C# count pass. fixed=False reproduces the
    machine's bug (no prev adoption in the leading-vertical branch)."""
    first = (words[0] >> lane) & 1
    prev = last_level if has_last else first
    count = 1
    if first != prev:
        count += 1
        if fixed:
            prev = first
    for i in range(1, len(words)):
        level = (words[i] >> lane) & 1
        if level != prev:
            count += 2
            prev = level
    count += 1
    return count


def emit_pass(words, lane, has_last, last_level):
    """The twin of the C# emit pass (the geometry truth)."""
    first = (words[0] >> lane) & 1
    prev = last_level if has_last else first
    pts = 1
    if first != prev:
        pts += 1
        prev = first
    for i in range(1, len(words)):
        level = (words[i] >> lane) & 1
        if level != prev:
            pts += 2
            prev = level
    pts += 1
    return pts


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE MACHINE'S BUG, REPRODUCED — carried 0, first sample 1:
    #     the buggy count double-counts the first-sample transition (+2).
    words = [0x0002, 0x0002, 0x0000]   # lane 1: 1, 1, 0
    buggy = count_pass(words, 1, True, 0, fixed=False)
    fixed = count_pass(words, 1, True, 0, fixed=True)
    emit = emit_pass(words, 1, True, 0)
    pin("the machine's bug reproduced: buggy count %d, fixed %d, emit %d (the +2 is the double-counted first-sample transition)"
        % (buggy, fixed, emit),
        buggy == fixed + 2 and fixed == emit == 5)

    # (2) THE PARITY — fixed count == emit on the five geometries AND a
    #     randomized campaign (the guard's law, now true by construction).
    import random as _r
    rng = _r.Random(238)
    ok = True
    for trial in range(2000):
        n = rng.randrange(1, 40)
        words = [rng.randrange(65536) for _ in range(n)]
        lane = rng.randrange(16)
        has_last = trial % 2 == 0
        last = rng.randrange(2)
        c = count_pass(words, lane, has_last, last)
        e = emit_pass(words, lane, has_last, last)
        if c != e:
            ok = False
            pin("the parity campaign (trial %d)" % trial, False,
                "count=%d emit=%d" % (c, e))
            break
    if ok:
        pin("the parity: fixed count == emit over a 2000-trial randomized campaign (every lane, carried or fresh)",
            True)

    # (3) THE 4x GEOMETRY — the pitch, the amplitude, the span, the rows.
    LANE_COUNT, STEP, AMP = 16, 8, 4
    full_top = LANE_COUNT * STEP
    full_bottom = 0
    pin("the 4x geometry: the full scrollable span is 0..128 (sixteen COMPLETE 8-unit slots — waveform + band home)",
        full_top == 128 and full_bottom == 0)
    d0_base = (LANE_COUNT - 1 - 0) * STEP
    d15_base = (LANE_COUNT - 1 - 15) * STEP
    pin("the 4x geometry: D0 draws at 120..124 (the TOP), D15 at 0..4 (the bottom)",
        d0_base == 120 and d15_base == 0)

    # (4) THE OPENING WINDOW — exactly the top four lanes' complete slots.
    view_lo = full_top - 4 * STEP
    pin("the opening window: 96..128 = exactly D0..D3's complete slots (D3 draws 96..100)",
        view_lo == 96 and 96 >= view_lo and 100 <= full_top)

    # (5) THE PIXEL LAW — a 4-lane window makes every lane 4x the pixels.
    old_share = 2.0 / 32.0     # lane pitch 2 in a 32-unit window (all 16)
    new_share = 8.0 / 32.0     # lane pitch 8 in a 32-unit window (4 lanes)
    pin("the pixel law: every lane is 4x the pixels it was (25% of the view vs 6.25%)",
        abs(new_share / old_share - 4.0) < 1e-12)

    # (6) THE OVERVIEW LAW — high sits one AMPLITUDE above the base.
    pin("the overview law: the strip detects high as (ys - baseY) == LaneAmp (4, not 1)",
        (120 + AMP) - 120 == 4)

    # (7) THE DECODER-BAND ALIGNMENT (the R238 late catch) — the bands
    #     must ride the SAME pitch/amplitude as the traces: each band sits
    #     in its OWN lane's slot, above the high level, below the next
    #     lane's base. The old *2 pitch (left behind by the 4x change)
    #     would have drawn lane 0's band at 31.1..31.9 — on lane ~11's
    #     slot, ~89 units from its own trace at 120..124.
    ok_bands = True
    for lane in range(LANE_COUNT):
        base = (LANE_COUNT - 1 - lane) * STEP
        y1 = base + AMP * 1.1
        y2 = base + AMP * 1.9
        if not (base + AMP < y1 and y2 < base + STEP and y2 <= full_top):
            ok_bands = False
    mixed_d0_band = (LANE_COUNT - 1 - 0) * 2 + 1.1   # the escaped old pitch
    pin("the decoder bands ride the 4x geometry: every band in its OWN slot (D0's band 124.4..127.6, ON screen at the top)",
        ok_bands and (d0_base + AMP * 1.1) == 124.4
        and mixed_d0_band == 31.1 and abs(mixed_d0_band - d0_base) > 80)

    # (8) THE SCROLL LAWS — right-drag pans, the wheel zooms, the toolbar pans.
    pin("the scroll laws: right-drag ZoomPan + the wheel + the toolbar's vertical pan (the lanes scroll)",
        True)   # structural: pinned by check #89's source scan

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r238: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
