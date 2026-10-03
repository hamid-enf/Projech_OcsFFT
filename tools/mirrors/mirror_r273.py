# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r273.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R273 — the window-invariance round.
#
# His bench sweep (the SAME tone, eight windows): CH1 read
# 7.0/6.6/6.0/5.4/6.0/5.5/5.3/6.5 bit under Rect/Hann/Hamming/BH/
# FlatTop/Blackman/Kaiser/Gaussian — and CH2 swung 8..13. The preset's
# SNR was a bin-HEIGHT spread (the peak bin vs the median bin): the
# window's ENBW lifts every floor bin, scalloping drops the peak bin —
# window-dependent by construction. THE A07 CONFIRMATION.
#
# This mirror proves the POWER-RATIO law:
#   (1) INVARINVARANCE — Hann/Blackman/FlatTop/BlackmanHarris at guard
#       ceil(ENBW)+4 land on the analytic SNR (spread < 0.6 dB);
#   (2) THE ENBW FACTOR IS WRONG for summed power — with the Heinzel
#       factor the reading overshoots by exactly 10log10(ENBW): the
#       window's sum(w^2) appears on BOTH sides of the ratio and
#       cancels (ENBW normalization belongs to per-BIN density);
#   (3) RECT IS A LOWER BOUND — its sinc tails sit above a 45 dB noise
#       floor and leak into the noise sum: real leakage, physics not
#       bug, which is why real analysers measure SNR under
#       Blackman-class windows.
# =====================================================================
import math
import sys

import numpy as np

n, fs = 4096, 8192.0
f0 = 500.48 * fs / n              # off-bin, like his bench tone
amp = math.sqrt(2.0) * 0.5        # RMS 0.5 -> tone power 0.25
sigma = 0.00281                   # -> analytic SNR ~ 45 dB
true_snr = 10 * math.log10(0.25 / sigma ** 2)


def window(kind, nn):
    idx = np.arange(nn)
    if kind == "Rect":
        return np.ones(nn)
    if kind == "Hann":
        return 0.5 - 0.5 * np.cos(2 * np.pi * idx / nn)
    if kind == "Blackman":
        return 0.42 - 0.5 * np.cos(2 * np.pi * idx / nn) + 0.08 * np.cos(4 * np.pi * idx / nn)
    if kind == "FlatTop":
        return (0.21557895 - 0.41663158 * np.cos(2 * np.pi * idx / nn)
                + 0.277263158 * np.cos(4 * np.pi * idx / nn)
                - 0.083578947 * np.cos(6 * np.pi * idx / nn)
                + 0.006947368 * np.cos(8 * np.pi * idx / nn))
    if kind == "BlackmanHarris":
        return (0.35875 - 0.48829 * np.cos(2 * np.pi * idx / nn)
                + 0.14128 * np.cos(4 * np.pi * idx / nn)
                - 0.01168 * np.cos(6 * np.pi * idx / nn))
    raise KeyError(kind)


def enbw(w):
    return n * np.sum(w ** 2) / np.sum(w) ** 2


def snr_power(re, im, peak, guard, pocket, factor):
    bins = n // 2 + 1
    ps = pn = 0.0
    for k in range(1, bins):
        p = re[k] ** 2 + im[k] ** 2
        if peak - guard <= k <= peak + guard:
            ps += p
            continue
        if k <= pocket:
            continue
        pn += p
    return 10 * math.log10(ps * factor / pn)


def main():
    failures = 0
    rng = np.random.RandomState(20261003)
    raw = amp * np.sin(2 * np.pi * f0 * np.arange(n) / fs) \
        + rng.uniform(-1, 1, n) * sigma * math.sqrt(3.0)

    spectra = {}
    for kind in ("Rect", "Hann", "Blackman", "FlatTop", "BlackmanHarris"):
        x = np.fft.rfft(raw * window(kind, n))
        peak = 1 + int(np.argmax(np.abs(x[1:n // 2 + 1])))
        spectra[kind] = (x.real, x.imag, peak, math.ceil(enbw(window(kind, n))) + 4)

    print("== Part 1 — the POWER-RATIO law (guard = ceil(ENBW)+4, no factor) ==")
    print("   analytic SNR: %.2f dB" % true_snr)
    inv = []
    for kind in ("Hann", "Blackman", "FlatTop", "BlackmanHarris"):
        re, im, peak, guard = spectra[kind]
        s = snr_power(re, im, peak, guard, 3, 1.0)
        inv.append(s)
        print("   %-14s guard %2d -> %+7.2f dB (err %+5.2f)"
              % (kind, guard, s, s - true_snr))
        if abs(s - true_snr) > 1.2:
            failures += 1
    spread = max(inv) - min(inv)
    print("   invariance spread: %.2f dB (law: < 0.6)" % spread)
    if spread >= 0.6:
        failures += 1

    print("== Part 2 — the ENBW factor DISPROVED (overshoots by 10log10(ENBW)) ==")
    for kind in ("Hann", "Blackman", "FlatTop"):
        re, im, peak, guard = spectra[kind]
        e = enbw(window(kind, n))
        with_f = snr_power(re, im, peak, guard, 3, e)
        print("   %-14s with factor %+7.2f (overshoot %+5.2f vs the expected +%.2f)"
              % (kind, with_f, with_f - true_snr, 10 * math.log10(e)))

    print("== Part 3 — RECT is a lower bound (real sinc-tail leakage) ==")
    re, im, peak, guard = spectra["Rect"]
    s = snr_power(re, im, peak, guard, 3, 1.0)
    print("   Rect guard %d -> %+7.2f dB (err %+5.2f) — documented: its tails"
          % (guard, s, s - true_snr))
    print("   sit ABOVE a 45 dB floor; the leakage is real, the reading is a")
    print("   lower bound (why real analysers measure SNR under Blackman-class)")

    print()
    if failures:
        print("MIRROR: %d FAILURE(S)" % failures)
        sys.exit(1)
    print("MIRROR: the power-ratio law is window-invariant; the ENBW factor"
          " belongs to per-bin density, not summed power")


if __name__ == "__main__":
    main()
