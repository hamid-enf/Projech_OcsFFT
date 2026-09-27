# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r227.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R227 — THE TIME/FREQUENCY REALITY AUDIT (ENF:
# «محاسبات رو از بعد زمانی و فرکانسی، چه علمی و چه روی نمودار، کاملاً
# ارزیابی کنی. همه‌چیز واقعی باشه، نه فیک یا صرفاً نمایشی»).
# The scientific core: an N-point table looping on the DAC is a PERIODIC
# signal — its whole spectrum lives on the k·fs/N grid (the Fourier
# series of a discrete periodic signal). So a cursor-measured frequency
# (fs/Δsmp, sample-exact) is the PIN FREQUENCY only when it lands on
# that grid; otherwise the loop actually plays the nearest grid point
# (the fold). The readout must say so — that is the difference between
# a real measurement and a display number.
#   loop_frequency — measured Hz -> (K, grid Hz, onGrid); reuses the R225
#                    law's CycleCount/FoldFrequency by import (one law,
#                    one implementation);
#   envelope       — the min/max decimation honesty pin (the display may
#                    never hide an excursion: a spike between strides
#                    SURVIVES; naive stride sampling can lose it).
# The golden numbers below are the C# SelfTestCases R227 block, one for
# one.
# =====================================================================

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from mirror_r225 import cycle_count, fold_frequency  # noqa: E402 (the R225 law)


# ── the measured frequency vs the loop grid ──────────────────────────

def loop_frequency(measured_hz, fs, n):
    """Returns (K, grid_hz, on_grid): the nearest loop-grid frequency to
    the measurement, and whether the measurement IS a grid point (the
    measured span divides the table — the pin really plays it)."""
    if measured_hz < 0:
        raise ValueError("measured >= 0")
    if fs <= 0 or n < 1:
        raise ValueError("fs > 0, n >= 1")
    if measured_hz == 0:
        return 0, 0.0, True
    k = cycle_count(measured_hz, fs, n)
    grid = fold_frequency(measured_hz, fs, n)
    on_grid = abs(grid - measured_hz) <= 1e-9 * max(1.0, abs(measured_hz))
    return k, grid, on_grid


# ── the display honesty (min/max envelope decimation) ────────────────

def envelope(table, stride):
    """Two points per bucket (min, max at the bucket's x) — any
    excursion becomes a vertical line; nothing can hide."""
    if stride < 1:
        raise ValueError("stride >= 1")
    out = []
    for start in range(0, len(table), stride):
        end = min(start + stride, len(table))
        lo = hi = table[start]
        for i in range(start + 1, end):
            if table[i] < lo:
                lo = table[i]
            if table[i] > hi:
                hi = table[i]
        out.append((lo, hi))
    return out


# ── the pins (the C# goldens, one for one) ───────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # THE TRAP: the default expression's unwrapped pattern measures
    # exactly 1000 Hz (span 48 samples), but the looping pin plays the
    # nearest grid point: K=21 -> 984.375 Hz.
    k, grid, on_grid = loop_frequency(1000.0, 48000, 1024)
    pin("loop grid: 1000 Hz measured @1024/48k -> K=21, the pin plays 984.375",
        k == 21 and abs(grid - 984.375) < 1e-9 and not on_grid,
        "K=%s grid=%.6f onGrid=%s" % (k, grid, on_grid))

    # after the pinned snap the integer-sample measurement is 48000/49;
    # the grid correction still lands on the TRUE pin frequency.
    k, grid, on_grid = loop_frequency(48000.0 / 49, 48000, 1024)
    pin("loop grid: the post-snap measurement (span 49) corrects to 984.375",
        k == 21 and abs(grid - 984.375) < 1e-9 and not on_grid,
        "K=%s grid=%.6f onGrid=%s" % (k, grid, on_grid))

    # a span that divides the table IS a loop component: span 512 @1024
    k, grid, on_grid = loop_frequency(48000.0 / 512, 48000, 1024)
    pin("loop grid: span 512 divides 1024 -> 93.75 Hz IS the pin frequency",
        k == 2 and abs(grid - 93.75) < 1e-9 and on_grid,
        "K=%s grid=%.6f onGrid=%s" % (k, grid, on_grid))

    # the whole table = the loop fundamental itself
    k, grid, on_grid = loop_frequency(48000.0 / 1024, 48000, 1024)
    pin("loop grid: the full-span measurement is the loop fundamental 46.875 Hz",
        k == 1 and abs(grid - 46.875) < 1e-9 and on_grid,
        "K=%s grid=%.6f onGrid=%s" % (k, grid, on_grid))

    # a 2 kHz request folds UP to 2015.625 (K=43)
    k, grid, on_grid = loop_frequency(2000.0, 48000, 1024)
    pin("loop grid: 2000 Hz -> K=43, 2015.625 (the fold goes both ways)",
        k == 43 and abs(grid - 2015.625) < 1e-9 and not on_grid,
        "K=%s grid=%.6f onGrid=%s" % (k, grid, on_grid))

    # the display honesty: a spike between strides SURVIVES the envelope
    spike = [0.0, 0.0, 9.0, 0.0, 0.0]
    pin("envelope: a mid-bucket spike survives the min/max decimation (stride 5)",
        envelope(spike, 5) == [(0.0, 9.0)],
        "buckets=%s" % envelope(spike, 5))
    pin("envelope: alternating extremes stay alternating (stride 3)",
        envelope([0, 5, 0, 5, 0, 5], 3) == [(0, 5), (0, 5)],
        "buckets=%s" % envelope([0, 5, 0, 5, 0, 5], 3))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r227: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
