#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f11 — the GPT-F11 twin: the custom STFT window validation.

The C# law (this round):
  * The custom window's coefficients were copied with NO checks (both
    the batch analyzer and the live streamer): an all-zero window made
    the coherent gain 0 (amp = mag/0 = +Inf or NaN), a NaN coefficient
    made EVERY amplitude NaN — and the dB loop's 'amp > 0' quietly
    turned both into the DISPLAY FLOOR (or left +Inf in the row): an
    error masquerading as a very weak signal.
  * THE LAW: WindowFunctions.ValidateCustomWindow — the ONE boundary
    both halves share — rejects non-finite coefficients, non-finite
    sums, and gains at/below 1e-12 (a mean-zero window such as a
    high-pass kernel cannot carry coherent-gain amplitude metrology;
    an energy/ENBW normalization is a different semantics) BEFORE any
    window state is built; a refused construction leaves the previous
    valid window running; and a non-finite amplitude that still occurs
    (non-finite DATA) is COUNTED (InvalidAmplitudeCells), never
    silently floored.

Proofs:
  T1  the validator's verdicts — the report's acceptance list
  T2  the OLD-law counterfactual, by number — cg=0 and cg=NaN through
      the OLD dB loop: +Inf cells and the all-floor masquerade,
      reproduced by construction
  T3  the high-pass kernel — rejected, and its ENBW computed (the
      energy normalization EXISTS — the honest alternative semantics)
  T4  the tolerance boundary — 5e-13 refused / 2e-12 admitted, and the
      Gaussian at its clamped sigma floor reads ~1e-2 (ten orders
      above it: nothing dialable is refused)
  T5  the never-silent counter — NaN data floors cells AND counts them
  T6  the calibration twin — a coherent sine through a custom Hann
      reads its true amplitude at N = 64/256/1024 (numpy rfft, the
      C# loop's own math)
  T7  the survivor law — the refused window never lands; the previous
      streamer keeps streaming
"""

import math
import sys

import numpy as np

MIN_CG = 1e-12
DB_FLOOR = -240.0


def validate_custom_window(w, n):
    """The twin of WindowFunctions.ValidateCustomWindow — returns the
    coherent gain or raises ValueError."""
    if w is None:
        raise ValueError("customWindow")
    if n < 1:
        raise ValueError("blockLength")
    if len(w) < n:
        raise ValueError("The custom window must hold fftSize samples.")
    total = 0.0
    for i in range(n):
        v = w[i]
        if v != v or v in (float("inf"), float("-inf")):
            raise ValueError("non-finite coefficient at %d" % i)
        total += v
    if total != total or total in (float("inf"), float("-inf")):
        raise ValueError("non-finite sum")
    cg = total / n
    if cg <= MIN_CG:
        raise ValueError("coherent gain %g cannot carry amplitude metrology" % cg)
    return cg


def cdiv(a, b):
    """C# double division semantics (Python raises where C# gives Inf/NaN)."""
    if b != b:
        return float("nan")
    if b == 0.0:
        if a == 0.0 or a != a:
            return float("nan")
        return math.copysign(float("inf"), a)
    return a / b


def old_db_loop(mag, scale, cg):
    """The OLD law's cell: amp > 0 ? 20*log10(amp) : DbFloor, floored."""
    amp = cdiv(mag * scale, cg)
    db = 20.0 * math.log10(amp) if amp > 0 else DB_FLOOR
    if db < DB_FLOOR:
        db = DB_FLOOR
    return db


def new_db_loop(mag, scale, cg, counter):
    """The NEW law's cell: the finite path identical; the non-finite
    path COUNTED."""
    amp = cdiv(mag * scale, cg)
    if amp > 0:
        db = 20.0 * math.log10(amp)
        if db < DB_FLOOR:
            db = DB_FLOOR
    else:
        db = DB_FLOOR
        if amp != amp or amp in (float("inf"), float("-inf")):
            counter[0] += 1
    return db


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    N = 256

    # T1: the validator's verdicts ---------------------------------------
    hann = [0.5 - 0.5 * math.cos(2.0 * math.pi * i / N) for i in range(N)]
    all_zero = [0.0] * N
    with_nan = [0.5] * N
    with_nan[17] = float("nan")
    with_inf = [0.5] * N
    with_inf[200] = float("inf")
    high_pass = [1.0 if i % 2 == 0 else -1.0 for i in range(N)]
    tiny = [5e-13] * N
    tiny_legal = [2e-12] * N
    negative = [-1.0] * N
    verdicts = True
    for bad in (all_zero, with_nan, with_inf, high_pass, tiny, negative):
        try:
            validate_custom_window(bad, N)
            verdicts = False
        except ValueError:
            pass
    cg_hann = validate_custom_window(hann, N)
    verdicts &= abs(cg_hann - 0.5) < 1e-12
    verdicts &= validate_custom_window(tiny_legal, N) > 0
    # the short-window rejection too (the length law rides the same boundary)
    try:
        validate_custom_window(hann[:100], N)
        verdicts = False
    except ValueError:
        pass
    ok &= check("T1 the validator's verdicts — the all-zero window, NaN/Inf carriers, the mean-zero high-pass kernel, the sub-floor gain, the non-positive mean and the short array are all refused; Hann returns exactly its mean (0.5) and the above-floor tiny window passes",
                verdicts, "cg=%r" % cg_hann)

    # T2: the OLD-law counterfactual, by number ---------------------------
    # an all-zero window: cg = 0. mag = 1 (a real tone bin), scale = 2/N
    scale = 2.0 / N
    cell_inf = old_db_loop(1.0, scale, 0.0)          # amp = +Inf -> db = +Inf, the floor does NOT catch it
    cell_nan0 = old_db_loop(0.0, scale, 0.0)         # 0/0 = NaN -> the floor (the masquerade)
    # a NaN coefficient: cg = NaN -> every amp NaN -> every cell the floor
    nan_cg = float("nan")
    cells = [old_db_loop(m, scale, nan_cg) for m in (0.0, 0.5, 1.0, 2.0)]
    masquerade = all(c == DB_FLOOR for c in cells)
    ok &= check("T2 the OLD-law counterfactual, by number — cg=0 left +Inf IN THE ROW (%.1f dB — not even the floor) and 0/0 NaN went to the floor; cg=NaN floored EVERY cell (%.0f dB) — the error masquerading as a very weak signal; the new law refuses all of it at the boundary"
                % (cell_inf, cells[0]),
                cell_inf == float("inf") and cell_nan0 == DB_FLOOR and masquerade)

    # T3: the high-pass kernel ---------------------------------------------
    try:
        validate_custom_window(high_pass, N)
        hp_rejected = False
    except ValueError:
        hp_rejected = True
    # its ENBW is finite and computable — the energy normalization EXISTS
    # (the honest alternative semantics the report names)
    w = np.array(high_pass)
    enbw = N * float(np.sum(w * w)) / float(np.sum(w) ** 2) if float(np.sum(w)) != 0 else None
    # sum == 0 -> the ENBW formula itself divides by zero: even the energy
    # normalization needs the MEAN-OF-SQUARES form for this kernel
    enbw_ms = N * float(np.sum(w * w)) / max(1e-300, float(np.sum(w)) ** 2)
    ok &= check("T3 the high-pass kernel — refused by the coherent-gain law (mean 0), and the reason is structural: the ENBW formula's own denominator is the squared sum (0), so even the energy normalization must switch semantics (mean-of-squares) for it",
                hp_rejected and enbw is None and enbw_ms > 0)

    # T4: the tolerance boundary --------------------------------------------
    tol = True
    try:
        validate_custom_window(tiny, N)
        tol = False
    except ValueError:
        pass
    tol &= validate_custom_window(tiny_legal, N) > 0
    # the Gaussian at its clamped sigma floor (0.01, the N-1 symmetric form)
    # — the smallest legitimate shape the family can express
    n_g = 256
    half = (n_g - 1) / 2.0
    sigma = 0.01
    gauss = [math.exp(-0.5 * ((i - half) / (sigma * half)) ** 2) for i in range(n_g)]
    cg_gauss = sum(gauss) / n_g
    tol &= cg_gauss > 1e-2 * 0.5   # ~1e-2 — ten orders above the floor
    ok &= check("T4 the tolerance boundary — 5e-13 refused, 2e-12 admitted, and the Gaussian at its clamped sigma floor reads a gain of %.4f (ten orders above the floor: nothing dialable is refused by the 1e-12 line)"
                % cg_gauss,
                tol)

    # T5: the never-silent counter -------------------------------------------
    counter = [0]
    nan_data = [float("nan")] * N
    cells5 = [new_db_loop(m, scale, 0.5, counter) for m in nan_data[:8]]
    ok &= check("T5 the never-silent counter — NaN data floors the cells AND every one is counted (the display never pretends a fault is a real weak signal)",
                all(c == DB_FLOOR for c in cells5) and counter[0] == len(cells5))

    # T6: the calibration twin -------------------------------------------------
    cal = True
    for n in (64, 256, 1024):
        w6 = np.array([0.5 - 0.5 * math.cos(2.0 * math.pi * i / n) for i in range(n)])
        cg6 = float(np.sum(w6)) / n
        bin_k = 4
        sine = np.array([0.707 * math.sin(2.0 * math.pi * bin_k * i / n) for i in range(n)])
        spec = np.fft.rfft(sine * w6)
        mag = float(np.abs(spec[bin_k]))
        amp = mag * (2.0 / n) / cg6
        db = 20.0 * math.log10(amp) if amp > 0 else DB_FLOOR
        cal &= abs(db - 20.0 * math.log10(0.707)) < 0.1
    ok &= check("T6 the calibration twin — a coherent sine through a custom Hann reads its true amplitude within 0.1 dB at N = 64/256/1024 (numpy rfft, the C# loop's own math; the mean law untouched by the validator)",
                cal)

    # T7: the survivor law -------------------------------------------------------
    class StreamerTwin(object):
        def __init__(self, window):
            self.window_set = window

        def try_swap(self, bad_window):
            try:
                cg = validate_custom_window(bad_window, N)
            except ValueError:
                return False            # refused BEFORE any state is built
            self.window_set = (bad_window, cg)
            return True
    survivor = StreamerTwin((hann, 0.5))
    swapped = survivor.try_swap(with_nan)
    ok &= check("T7 the survivor law — the refused window never lands (the swap never runs); the previous valid window keeps its state",
                not swapped and survivor.window_set == (hann, 0.5))

    print()
    if not ok:
        print("RESULT: mirror_f11 FAILED")
        return 1
    print("RESULT: mirror_f11 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
