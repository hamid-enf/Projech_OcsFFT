#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r72 — THE NOISE-FLOOR ROUND (R7-2, the cloud+GPT audit's floor
item). The audit's anchor: «NoiseFloorDb میانهٔ dB است
(SpectrumAnalyzer.cs:655–661)، حدود ۱٫۶ dB زیر میانگین توان؛ sort هر
فریم.»

TWO FACTS, voted on the code before a line moved:
  (1) THE BIAS: NoiseFloorDb was the median of the one-sided dB band
      (bins 1..N/2-1) — a robust core, but as a POWER estimate it read
      LOW: for Gaussian noise the FFT bin power is EXPONENTIAL, so
      E[P] = median(P)/ln(2) — the median sits 10*log10(1/ln 2) =
      1.5917 dB below the MEAN NOISE POWER (the audit's own 1.6 dB).
      A floor that underreports the noise power makes every reading
      taken against it (the chart's grass line, the SNR preset's
      clearance) 1.59 dB optimistic.
  (2) THE SORT: the median came from Array.Sort on a fresh band copy
      EVERY FRAME — O(N log N) plus an allocation on the live FFT
      path, for a number whose robust core only needs a selection.

THE VERDICT (both halves, with numbers):
  * The robust core STAYS THE MEDIAN — a display floor on an UNKNOWN
    spectrum cannot take the mean power: a full-scale tone +90 dB over
    the grass reads the band's mean power +54 dB high (a 4096-bin
    band: 10^9/4096 = 2.4e5 = +53.9 dB — the floor would sit at the
    tone's skirt, not the grass). The median is immune to any
    contamination under half the band. Plain mean-power was REJECTED
    with this arithmetic (R4 below).
  * The reported floor carries the EXACT Rayleigh correction
    (+10*log10(1/ln 2), one owner: SpectrumAnalyzer.
    RayleighMedianToMeanPowerDb): the floor now reads the MEAN-POWER
    ESTIMATE (the DANL convention) with the median's robustness
    intact — for Gaussian noise it is UNBIASED (R2/R3 below).
  * The correction rides STATISTICS, never the clamp artifact: at the
    display clamp (a numerically empty band, DbFloor = -240) the
    floor IS the clamp (R6 below).
  * The median no longer sorts: the in-place Hoare selection
    (expected O(band), graceful on the clamp's duplicate sea) picks
    the SAME element the sort's middle picked — bit-identical (R5).
  * ONE law, three sites: the analyzer's floor, the SNR preset's
    floor (its SNR was 1.59 dB optimistic — the same bias), and the
    mask editor's level fit (the fit must not jump 1.59 dB when the
    editor opens) all ride the same constant (R7).
  * The window-RELATIVE display density (the R277 D2 property: the
    per-bin floor moves with the window) is INVARIANT under a
    constant shift — that honest property survives untouched (R9).

The regression law: new_floor == old_floor + 1.5917... on EVERY
spectrum — the median core bit-identical, the correction a pure add
(R8)."""

import math
import sys

import numpy as np

DB_FLOOR = -240.0
CONST = 10.0 * math.log10(1.0 / math.log(2.0))   # 1.5917453... dB

FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# the twins
# ----------------------------------------------------------------------

def select_kth(a, k):
    """The twin of SpectrumAnalyzer.SelectKth: the in-place Hoare
    selection, middle-element pivot, expected O(n). Returns the SAME
    element a full sort's index k would. Explicit bounds asserts — a
    Python negative index must never hide an overrun."""
    lo, hi = 0, len(a) - 1
    while lo < hi:
        p = a[(lo + hi) >> 1]
        i, j = lo - 1, hi + 1
        while True:
            i += 1
            while a[i] < p:
                i += 1
                assert 0 <= i < len(a), "i overrun"
            j -= 1
            while a[j] > p:
                j -= 1
                assert 0 <= j < len(a), "j overrun"
            if i >= j:
                break
            a[i], a[j] = a[j], a[i]
        assert lo <= j < hi, "no progress (infinite loop)"
        if k <= j:
            hi = j
        else:
            lo = j + 1
    return a[k]


def median_floor_new(band):
    """The twin of SpectrumAnalyzer.MedianNoiseFloorDb — MUTATES band."""
    if len(band) == 0:
        return DB_FLOOR
    m = select_kth(band, len(band) // 2)
    return m + CONST if m > DB_FLOOR else m


def median_floor_old(band):
    """The retired law: Array.Sort + the middle element."""
    s = sorted(band)
    return s[len(s) // 2]


def amplitude_db(x, window):
    """MeasureCore's law (the R277 mirror's own): window -> numpy FFT ->
    |X_k|*(2/N)/CG (DC and Nyquist at 1/N) -> 20log10, clamped -240."""
    n = len(x)
    w = window(n)
    X = np.fft.fft(x * w)
    half = n // 2
    mag = np.abs(X[:half + 1])
    scale = np.full(half + 1, 2.0 / n)
    scale[0] = 1.0 / n
    scale[half] = 1.0 / n
    cg = w.sum() / n
    amp = mag * scale / cg
    db = 20.0 * np.log10(np.maximum(amp, 1e-300))
    return np.maximum(db, DB_FLOOR)


def rect(n):
    return np.ones(n)


def hann(n):
    return 0.5 - 0.5 * np.cos(2.0 * math.pi * np.arange(n) / n)


def mean_power_db(band):
    """The MEAN NOISE POWER the audit compares against: 10log10 of the
    mean bin power (the band's dB are amplitude dB -> 10^(db/10) is the
    bin's power in the same reference)."""
    p = np.power(10.0, np.asarray(band) / 10.0)
    return 10.0 * math.log10(p.mean())


def preset_floor(re, im, corrected):
    """SpectrumPresets.SnrAnalyze's floor twin: the median of the
    OTHERS (bins 1..bins-1, |k-peak|>2 excluded), PowerDb =
    20log10|X|; the R7-2 law adds the same Rayleigh constant."""
    bins = len(re)
    peak = 1
    for k in range(2, bins):
        if re[k] ** 2 + im[k] ** 2 > re[peak] ** 2 + im[peak] ** 2:
            peak = k
    others = []
    for k in range(1, bins):
        if abs(k - peak) > 2:
            m = math.hypot(re[k], im[k])
            others.append(math.log10(m) * 20.0 if m > 0 else
                          float("-inf"))
    if not others:
        return None
    s = sorted(others)
    n = len(s)
    med = s[n // 2] if n % 2 == 1 else 0.5 * (s[n // 2 - 1] + s[n // 2])
    return med + CONST if corrected else med


# ----------------------------------------------------------------------
# the proofs
# ----------------------------------------------------------------------

def main():
    rng = np.random.default_rng(72053)

    # R1 — THE AUDIT'S OWN NUMBER: the old law's median reads ~1.59 dB
    # below the mean power on Gaussian noise (the audit's 1.6 dB).
    gaps = []
    for _ in range(40):
        x = rng.normal(0.0, 1.0, 4096)
        db = amplitude_db(x, hann)[1:-1]
        gaps.append(mean_power_db(db) - median_floor_old(list(db)))
    gap = float(np.mean(gaps))
    check("R1 the old law read the mean power low by the audit's own 1.6 dB "
          "(%.4f dB over 40 trials)" % gap,
          abs(gap - CONST) < 0.10,
          "analytic %.4f / measured %.4f / spread %.4f"
          % (CONST, gap, float(np.max(gaps)) - float(np.min(gaps))))

    # R2 — the corrected law reads the MEAN POWER (unbiased): per-trial
    # closeness, and the trial-mean much tighter.
    devs = []
    for _ in range(40):
        x = rng.normal(0.0, 1.0, 4096)
        db = amplitude_db(x, hann)[1:-1]
        devs.append(median_floor_new(list(db)) - mean_power_db(db))
    devs = np.array(devs)
    check("R2 the corrected floor reads the mean noise power "
          "(per-trial |dev| < 0.5 dB, mean |dev| < 0.05 dB)",
          bool(np.all(np.abs(devs) < 0.5) and abs(float(devs.mean())) < 0.05),
          "mean %+.4f dB / worst %+.4f dB"
          % (float(devs.mean()), float(np.max(np.abs(devs)))))

    # R3 — the constant is EXACT analytically: exponential powers ->
    # E[P] = median(P)/ln(2).
    p = rng.exponential(1.0, 8_000_000)
    ratio = p.mean() / np.median(p)
    check("R3 the Rayleigh law is exact: E[P]/median(P) == 1/ln(2) "
          "(simulated %.6f vs %.6f)" % (ratio, 1.0 / math.log(2.0)),
          abs(ratio - 1.0 / math.log(2.0)) < 4e-3,
          "10log10(1/ln2) = %.6f dB" % CONST)

    # R4 — THE REJECTION, with numbers: plain mean power is NOT a
    # display floor (a full-scale tone +90 dB over the grass reads it
    # +54 dB high on a 4096-bin band); the median does not move.
    grass = rng.normal(0.0, 1.0, 4096)
    k0 = 1000
    tone = 1200.0 * np.sin(2.0 * math.pi * k0 * np.arange(4096) / 4096)
    db0 = amplitude_db(grass, hann)
    db1 = amplitude_db(grass + tone, hann)
    b0, b1 = db0[1:-1], db1[1:-1]
    lift = db1[k0] - median_floor_old(list(b0))   # the tone over the grass
    mean_shift = mean_power_db(b1) - mean_power_db(b0)
    med_shift = median_floor_new(list(b1)) - median_floor_new(list(b0))
    check("R4 the mean power is NOT a display floor (a +%.0f dB tone moves "
          "it %.1f dB; the median %.3f dB) — the robust core stays the median"
          % (lift, mean_shift, med_shift),
          lift > 80.0 and mean_shift > 40.0 and abs(med_shift) < 0.5,
          "a full-scale stranger tone must not own the floor")

    # R5 — the selection is BIT-IDENTICAL to the sort's middle on every
    # shape: random, all-equal, clamp sea, sorted, reversed, sawtooth,
    # every length 1..64 and 200 random lengths up to 4096.
    shapes = []
    for n in range(1, 65):
        shapes.append(list(rng.normal(0.0, 1.0, n)))
        shapes.append([-240.0] * n)
        shapes.append([-240.0] * (n // 2) + list(rng.normal(-100.0, 5.0, n - n // 2)))
        shapes.append(sorted(rng.normal(0.0, 1.0, n)))
        shapes.append(list(reversed(sorted(rng.normal(0.0, 1.0, n)))))
        shapes.append([((i * 7919) % 101) - 50.0 for i in range(n)])
    for _ in range(200):
        shapes.append(list(rng.normal(-90.0, 3.0, int(rng.integers(65, 4097)))))
    bad = 0
    for a in shapes:
        k = len(a) // 2
        if select_kth(list(a), k) != sorted(a)[k]:
            bad += 1
    check("R5 the Hoare selection picks the sort's exact element "
          "(%d shapes, bit-identical)" % len(shapes),
          bad == 0, "%d mismatches" % bad)

    # R6 — the clamp guard: the correction rides statistics, never the
    # clamp artifact. An empty band and a clamp-majority band both stay
    # AT the clamp.
    check("R6 the numerically empty band stays at the clamp "
          "(floor == DbFloor, no correction)",
          median_floor_new([-240.0] * 100) == DB_FLOOR
          and median_floor_new([]) == DB_FLOOR
          and median_floor_new([-240.0] * 60 + list(rng.normal(-100.0, 5.0, 40))) == DB_FLOOR,
          "a 60% clamp sea: the median sits at the clamp, the floor IS the clamp")

    # R7 — ONE law, the preset too: the SNR preset's floor and SNR ride
    # the same constant (the old SNR was 1.59 dB optimistic).
    n = 2048
    re = rng.normal(0.0, 1.0, n // 2 + 1)
    im = rng.normal(0.0, 1.0, n // 2 + 1)
    k0 = 200
    re[k0] += 1.0e4
    f_old = preset_floor(re, im, corrected=False)
    f_new = preset_floor(re, im, corrected=True)
    snr_old = (20.0 * math.log10(math.hypot(re[k0], im[k0]))) - f_old
    snr_new = (20.0 * math.log10(math.hypot(re[k0], im[k0]))) - f_new
    check("R7 the SNR preset rides the same law (floor +%.4f, SNR -%.4f — "
          "the old SNR read 1.59 dB optimistic)" % (f_new - f_old, snr_old - snr_new),
          abs((f_new - f_old) - CONST) < 1e-12 and abs((snr_old - snr_new) - CONST) < 1e-12)

    # R8 — the regression law: new == old + CONST on EVERY spectrum
    # (the median core bit-identical, the correction a pure add) —
    # tones + noise, pure tones, windows, sizes.
    worst = 0.0
    for n, window, mix in ((4096, hann, True), (2048, rect, True),
                           (1024, hann, False), (256, rect, True),
                           (64, hann, False)):
        x = rng.normal(0.0, 1.0, n)
        if mix:
            t = n * 0.1234
            x += 5.0 * np.sin(2.0 * math.pi * t * np.arange(n) / n)
        db = list(amplitude_db(x, window)[1:-1])
        d = median_floor_new(list(db)) - (median_floor_old(db) + CONST)
        if abs(d) > worst:
            worst = abs(d)
        # the clamp-guarded corner: old+CONST only where the median
        # sits above the clamp — the empty spectrum stays at the clamp
        db_empty = [DB_FLOOR] * len(db)
        assert median_floor_new(list(db_empty)) == DB_FLOOR
    check("R8 the regression law: new == old + CONST on every spectrum "
          "(worst |diff| %.2e)" % worst,
          worst == 0.0)

    # R9 — the R277 D2 property is INVARIANT: the per-bin floor's window
    # swing (a display density, honest) moves by the same constant —
    # the swing itself is untouched.
    x = rng.normal(0.0, 1.0, 4096)
    floors_old, floors_new = {}, {}
    for name, window in (("Rect", rect), ("Hann", hann),
                         ("Hann2", lambda n: hann(n) ** 2),
                         ("Blackman", lambda n: (0.42 - 0.5 * np.cos(2 * math.pi * np.arange(n) / n)
                                                 + 0.08 * np.cos(4 * math.pi * np.arange(n) / n)))):
        db = list(amplitude_db(x, window)[1:-1])
        floors_old[name] = median_floor_old(db)
        floors_new[name] = median_floor_new(list(db))
    swing_old = max(floors_old.values()) - min(floors_old.values())
    swing_new = max(floors_new.values()) - min(floors_new.values())
    moves = [floors_new[k] - floors_old[k] for k in floors_old]
    check("R9 the window swing (the R277 D2 display-density property) is "
          "invariant under the constant (%.2f dB before, %.2f dB after)"
          % (swing_old, swing_new),
          abs(swing_old - swing_new) < 1e-9
          and all(abs(m - CONST) < 1e-9 for m in moves)
          and 2.0 < swing_new < 4.0,
          "every window moved by exactly +%.4f dB; the swing is the windows' "
          "own ENBW density span (Rect..Blackman ~ 10log10(1.71) = 2.3 dB)" % CONST)

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
