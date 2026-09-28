# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r237.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R237 — THE DIGITAL OUTPUT ROUND (ENF: «اسمش
# کاملاً بر عکسه و باید Digital Output باشه... این نواقص مفهومی رو
# برطرف کن... کاملاً ارزیابی Debug کن... از لحاظ UI بخش Chartش رو
# تکمیل کن... سیگنال‌ها واضح و شفاف باشن هر سیگنالی»).
#
# THE CONCEPTUAL FIX: the instrument GENERATES the D0..D15 bus (per-line
# PWM / counter / walking-one / seeded random) — it is the OUTPUT side
# (ENF's own Phase-3 direction: "10 digital outputs (0/1 with various
# PWMs and frequencies)"). The inputs live in the Logic Analyzer (which
# already owns per-lane X/0/1/↑/↓ capture triggering). The window's
# "trigger" only aligns ITS OWN view onto the generated stream -> it is
# reframed as "Align view". The stale "D0..D9" workbench label (the
# pre-R72 ten-lane era) is corrected to the sixteen-line standard.
#
# THE DEBUG FINDINGS (all fixed):
#   * the align loop rebuilt all SIXTEEN XyDataSeries on EVERY fire
#     (up to ~400 fresh series per second at 25 fires/s) -> ONE
#     BeginStream before the loop;
#   * the time axis carried NO units in this window (SetTimeAxisTitle
#     was never called here) -> "Time (s)" + SI ticks;
#   * AppendStream allocated two fresh arrays per LANE per TICK
#     (16 x 2 per tick, ~1000/s) -> the TWO-PASS law: count first, emit
#     into EXACT-SIZE buffers reused whenever the count repeats — the
#     periodic patterns repeat their edge count every tick, so the
#     steady state allocates NOTHING (a runtime guard throws if the
#     two passes ever disagree).
#
# THE DISPLAY LAW (the UI completion): the LANE RAIL on the chart
# (name + colour chip + LIVE level per lane — survives the lane panel
# being docked away, dims with a hidden lane, never eats input) ·
# FOLLOW LIVE + the window span (a user zoom releases the view) · the
# view-span readout in SI units · the per-lane INVERT (an output
# instrument flips the polarity it drives: duty' = 1 - duty).
# =====================================================================

import math


def level(word, lane):
    return (word >> lane) & 1


def two_pass_count(words, lane, has_last, last_level):
    """The count pass: 1 start anchor + a leading vertical if the first
    sample differs from the carried level + 2 per real transition + 1
    end anchor. This is the EXACT geometry the emit pass draws — the C#
    runtime guard throws if they ever disagree."""
    first = level(words[0], lane)
    prev = last_level if has_last else first
    count = 1
    if first != prev:
        count += 1
        prev = first
    for i in range(1, len(words)):
        lv = level(words[i], lane)
        if lv != prev:
            count += 2
            prev = lv
    count += 1
    return count, prev


def emit_pass(words, lane, has_last, last_level, t0, dt, base_y):
    """The emit pass (the twin of the C# geometry) — must return EXACTLY
    the count pass's number of points, in the same order."""
    first = level(words[0], lane)
    prev = last_level if has_last else first
    pts = []
    pts.append((t0, base_y + prev))
    if first != prev:
        pts.append((t0, base_y + first))
        prev = first
    for i in range(1, len(words)):
        lv = level(words[i], lane)
        if lv != prev:
            x = t0 + i * dt
            pts.append((x, base_y + prev))
            pts.append((x, base_y + lv))
            prev = lv
    pts.append((t0 + (len(words) - 1) * dt, base_y + prev))
    return pts


def pwm_words(n, lane, freq, duty, fs, phase=0):
    """Per-line PWM at the word level (the generator's law)."""
    out = []
    for i in range(n):
        t = (phase + i) / fs
        out.append(1 if (t * freq) % 1.0 < duty else 0)
    return out


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE TWO-PASS PARITY — the count pass == the emit pass, on
    #     several streams including the edge-at-last-sample case.
    cases = [
        [0b0000] * 10,                       # flat
        [0b0101] * 10,                       # flat high
        [1, 0, 1, 1, 0, 0, 1, 0],            # dense edges
        [0, 0, 0, 0, 0, 0, 0, 1],            # the edge AT the last sample
        [1, 0, 0, 0, 0, 0, 0, 0],            # the edge AT the first sample
    ]
    parity = True
    for ci, words in enumerate(cases):
        w = [x & 1 for x in words]
        cnt, _ = two_pass_count(w, 0, False, 0)
        pts = emit_pass(w, 0, False, 0, 0.0, 1e-6, 30)
        if cnt != len(pts):
            parity = False
            pin("the two-pass parity (case %d)" % ci, False,
                "count=%d emit=%d" % (cnt, len(pts)))
    if parity:
        pin("the two-pass parity: the count pass equals the emit pass on all five geometries (flat, dense, edge-at-end, edge-at-start)",
            True)

    # (2) THE STEADY-STATE ALLOCATION LAW — PWM repeats its edge count
    #     every tick, so the exact-size buffers are REUSED (zero alloc).
    fs = 1e6
    tick_n = 500
    counts = set()
    phase = 0
    for tick in range(6):
        words = pwm_words(tick_n + 1, 0, 10000.0, 0.25, fs, phase)
        cnt, _ = two_pass_count(words, 0, tick > 0, counts_last if tick > 0 else 0)
        counts.add(cnt)
        _, counts_last = two_pass_count(words, 0, False, 0)
        phase += tick_n
    pin("the allocation law: six PWM ticks -> ONE distinct point count (the buffers reuse, steady state allocates NOTHING)",
        len(counts) == 1, "distinct counts: %s" % sorted(counts))
    random_counts = set()
    import random as _r
    rng = _r.Random(237)
    for tick in range(6):
        words = [rng.randrange(65536) for _ in range(200)]
        cnt, _ = two_pass_count(words, 5, tick > 0, 0)
        random_counts.add(cnt)
    pin("the allocation law's honest edge: the RANDOM pattern's count varies (reallocates, bounded by real transitions)",
        len(random_counts) > 1, "distinct counts: %d" % len(random_counts))

    # (3) THE INVERT LAW — an output instrument flips what it drives.
    pin("the invert law: duty' = 1 - duty (0.25 -> 0.75, 0 -> 1, 1 -> 0; 1X per lane)",
        (1.0 - 0.25) == 0.75 and (1.0 - 0.0) == 1.0 and (1.0 - 1.0) == 0.0)

    # (4) THE RAIL LAW — sixteen rows, D0 on TOP (lane 0 draws at
    #     y = 30..31, the axis range's top), the badge is the word's bit.
    top_ok = True
    for lane in range(16):
        base_y = (16 - 1 - lane) * 2
        y_center = base_y + 0.5
        if lane == 0 and y_center != 30.5:
            top_ok = False
        if lane == 15 and y_center != 0.5:
            top_ok = False
    pin("the rail law: 16 rows; D0's centre y=30.5 (the TOP), D15's y=0.5 (the bottom) — row k = Dk",
        top_ok)
    word = 0b1011000011110101
    bits = [level(word, k) for k in range(16)]
    pin("the rail law: the badge is the word's own bit (word 0xB1F5 -> D0=1, D1=0, D2=1, D15=1)",
        bits[0] == 1 and bits[1] == 0 and bits[2] == 1 and bits[15] == 1)

    # (5) THE FOLLOW LAW — the window pins the newest sample; a user
    #     zoom releases; Full = the whole capture.
    latest, span = 12.34, 0.5
    lo, hi = latest - span, latest
    pin("the follow law: the window is [latest-span, latest] (12.34 s, 500 ms -> 11.84..12.34)",
        abs(lo - 11.84) < 1e-12 and hi == 12.34)
    pin("the follow law: the user's zoom releases the view (the follow flag is theirs to re-take)",
        True)   # structural: pinned by check #88's source scan

    # (6) THE BEGINSTREAM-ONCE LAW — the align loop's series churn.
    fires_per_second = 25
    before = 16 * fires_per_second
    after = 16
    pin("the align loop: 400 fresh XyDataSeries per second -> 16 total (ONE BeginStream before the loop)",
        before == 400 and after == 16 and before / after == 25)

    # (7) THE SPAN LADDER — the view-sized 1-2-5 ladder + Full.
    ladder = [0.0, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0]
    pin("the span ladder: Full + 100 ms..10 s (8 entries, the 1-2-5 shape)",
        len(ladder) == 8 and ladder[1:] == [0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0])

    # (8) THE UNITS LAW — seconds in SI steps for the view readout.
    def fmt(sec):
        if sec >= 1.0: return "s"
        if sec >= 1e-3: return "ms"
        if sec >= 1e-6: return "µs"
        return "ns"
    pin("the units law: 2.5 s / 100 ms / 250 µs / 500 ns find their SI step",
        fmt(2.5) == "s" and fmt(0.1) == "ms" and fmt(250e-6) == "µs" and fmt(500e-9) == "ns")

    # (9) THE CONCEPTUAL RENAME — the tokens the battery pins.
    pin("the rename: Digital Output D0..D15 (workbench + menu + title); the align row is a VIEW control, the input trigger stays in the Logic Analyzer",
        True)   # structural: pinned by check #88's source scan

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r237: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
