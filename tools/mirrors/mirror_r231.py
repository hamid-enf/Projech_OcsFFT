# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r231.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R231 — POINT ON POINT, THE TRUTH ABOUT THE
# WRAP (ENF: «چرا وقتی دکمه snap رو میزنم نقطه با نقطه برابر نیست؟
# از 256 تا 1024×16 دستو باز گذاشتم بازم نمی‌تونی نقطه پایان رو با
# نقطه شروع هماهنگ کنی!»).
#
# THE MATHEMATICAL FACT (simulated here, then pinned): for a loop
# table of a NON-constant signal, "the last sample EQUALS the first"
# is precisely what a PERFECT loop must NOT do. The loop plays
# ..., x[S-2], x[S-1], x[0], x[1], ... — the wrap itself supplies
# the step from x[S-1] to x[0]. A perfect loop therefore ends ONE
# NATURAL STEP below its start (the step the wrap completes):
#   x[0] - x[S-1] == x[1] - x[0]        (the staircase is uniform)
# Forcing end == start (appending the return sample) is even worse
# than a duplicated value — it makes the loop S+1 long, so:
#   1. the start value plays TWICE IN A ROW (a one-sample hold
#      once per loop — a REAL waveform distortion);
#   2. the loop length changes: the direct frequency folds to
#      K*fs/(S+1) = 996.54 Hz for the 1 kHz @ 48 kHz cut — a
#      -3,460 ppm frequency ERROR (the exactness ENF demands dies).
# The R229 cut's loop, by contrast, replays the SAME samples forever
# (bit-exactly periodic) and matches the true signal to float
# rounding (<= 3.3e-14 over 4 loops).
#
# WHAT WAS ACTUALLY BROKEN (ENF is right): THE CHART never drew the
# wrap — the trace stopped one step short of the start and LOOKED
# unmatched. THE FIX (display-only, the data is never touched): the
# channel render appends the first sample as one display point —
# display = table + [table[0]] — the trace now LANDS ON the start
# point (point on point), which is also the truth: that IS the next
# value the pin plays. The seam readout and the SNAP hint say it in
# words, with the numbers.
# =====================================================================

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from mirror_r225 import TWO_PI  # noqa: E402 (the shared law)

FS = 48000.0


def loop_playback(table, loops):
    """What the pin plays: the table, repeated `loops` times."""
    return table * loops


def closed_table(table):
    """The 'end == start' convention: append the start value as the
    last sample (the duplicate-sample table)."""
    return list(table) + [table[0]]


def display_closure(table):
    """THE R231 FIX (display-only): the render draws one extra point —
    the first sample — so the trace lands ON its start. The DATA is
    never touched (a new list, the table itself unchanged)."""
    return list(table) + [table[0]]


def rms(values):
    return math.sqrt(sum(v * v for v in values) / len(values))


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # the flagship signal: 1 kHz at 48 kHz, cut at the first return
    # (mirror_r229's law: S = 288 = 6 whole cycles of 48 samples)
    true = [math.sin(TWO_PI * 1000 * i / FS) for i in range(4 * 288)]
    cut = true[:288]

    # (1) THE PERFECT LOOP IS EXACT — the pin replays the SAME samples
    #     forever (bit-equal periodicity) and matches the true signal
    #     to float rounding: the wrap supplies exactly the missing step.
    played = loop_playback(cut, 4)
    max_diff = max(abs(a - b) for a, b in zip(played, true))
    pin("the R229 cut's loop is BIT-EXACTLY periodic (the same samples forever)",
        all(played[i + 288] == played[i] for i in range(3 * 288)))
    pin("the R229 cut's loop matches the true signal to float rounding (<= 3.3e-14)",
        max_diff <= 3.3e-14,
        "max|diff| = %.3g" % max_diff)
    step = cut[1] - cut[0]
    pin("the end sits EXACTLY one natural step below the start (the wrap supplies it)",
        abs((cut[0] - cut[-1]) - step) <= 1e-14
        and abs(cut[-1] - (-0.130526)) < 1e-4,
        "start=%.6f end=%.6f step=%.6f wrap-step=%.6f" % (
            cut[0], cut[-1], step, cut[0] - cut[-1]))

    # (2) THE 'END == START' CONVENTION — TWO REAL COSTS:
    #     the duplicate hold AND the frequency fold (S grows to S+1).
    closed = closed_table(cut)
    played_closed = loop_playback(closed, 4)
    pin("forcing end == start plays the start value TWICE (a one-sample hold)",
        closed[-1] == closed[0] and len(closed) == 289
        and played_closed[288] == 0.0 and played_closed[289] == 0.0
        and abs(true[289] - 0.130526) < 1e-4,
        "p[288]=%.6f p[289]=%.6f but the true t[289]=%.6f — the step is LOST" % (
            played_closed[288], played_closed[289], true[289]))
    f_closed = 6 * FS / 289
    pin("and the loop length grows to 289: the frequency folds to 996.54 Hz (-3,460 ppm)",
        abs(f_closed - 996.5398) < 1e-3 and (f_closed - 1000.0) / 1000.0 * 1e6 < -3400,
        "f = 6*48000/289 = %.4f Hz (%.1f ppm off 1000)" % (
            f_closed, (f_closed - 1000.0) / 1000.0 * 1e6))

    # (3) THE DISPLAY CLOSURE (the fix): point on point, data untouched
    disp = display_closure(cut)
    pin("the render now lands ON the start point: last displayed == first",
        len(disp) == 289 and disp[-1] == disp[0] == cut[0])
    pin("the display closure never touches the data (the table is unchanged)",
        len(cut) == 288 and cut[-1] != cut[0])

    # (4) THE SAME LAW AT ANOTHER CUT — the 60 Hz table (S = 800):
    true60 = [math.sin(TWO_PI * 60 * i / FS) for i in range(3 * 800)]
    cut60 = true60[:800]
    played60 = loop_playback(cut60, 3)
    step60 = cut60[1] - cut60[0]
    pin("the 60 Hz cut: the same wrap law (one step below, float-exact playback)",
        max(abs(a - b) for a, b in zip(played60, true60)) <= 1e-13
        and abs((cut60[0] - cut60[-1]) - step60) <= 1e-13)

    # (5) THE NON-INTEGER PERIOD (997 Hz) — the honest residual: the
    #     BEST cut still steps; the numbers are reported, never faked.
    odd = [math.sin(TWO_PI * 997 * i / FS) for i in range(1024)]
    s = 337
    ey = abs(odd[0] - odd[s])
    ex = abs((odd[1] - odd[0]) - (odd[s + 1] - odd[s]))
    pin("997 Hz: no cut can make end == start (the period is not a whole number of samples)",
        ey > 1e-6 and 0.001 < ey < 0.002 and ex < 1e-4,
        "best-cut ey=%.6f V ex=%.6f V (the honest residual)" % (ey, ex))

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r231: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
