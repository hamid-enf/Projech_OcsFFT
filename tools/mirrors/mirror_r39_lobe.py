#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R39 — the V2 audit's S14 family (the metrics' window math).

S14-03: the exclusion guards of the distortion family (THD+N/SINAD, SFDR,
IMD, SNR) rode a FIXED +/-2 bins. The cosine-sum windows are exact on a
bin-centered tone — a K-term window's DTFT samples vanish beyond
+/-(K-1) bins — so the true guard is the WINDOW'S main-lobe half-width
(Rect 1, Hann 2, Hamming 2, Blackman 3, BH 4, FlatTop 5). The fixed +/-2
leaked the signal's own lobe into "noise+distortion": the audit's table
read an ideal tone at THD+N -27.3 dB (BH) / -13.8 dB (FlatTop).

S14-04: the noise power (the per-bin 0.5*amp^2 sum) is ENBW*sigma^2 by
Parseval, not sigma^2 — the undivided sum over-reports noise by
10*log10(ENBW): +1.73 dB (Hann), +2.99 dB (BH), +5.74 dB (FlatTop).

S14-05: the datasheet pair — SFDR including the harmonics (SfdrTotal)
and the FULL-SCALE ENOB ((SINAD - 1.76 + 20log10(FS/A))/6.02; a
-6.02 dBFS tone gains exactly 1.000 bit).

This mirror re-derives every law with numpy's own FFT (pocketfft — an
engine independent of the C# radix-2) and the audit's own numbers.
It ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys

import numpy as np

COSETS = [
    # (name, [a0, a1, ...] cosine coefficients, half-width guard)
    ("Rect", [1.0], 1),
    ("Hann", [0.5, 0.5], 2),
    ("Hamming", [0.53836, 0.46164], 2),
    ("Blackman", [0.42, 0.5, 0.08], 3),
    ("BlackmanHarris", [0.35875, 0.48829, 0.14128, 0.01168], 4),
    ("FlatTop", [0.215578948, 0.41663158, 0.277263158,
                 0.083578947, 0.006947368], 5),
]


def window_vector(coeffs, n):
    w = np.full(n, coeffs[0])
    for k, a in enumerate(coeffs[1:], start=1):
        w += a * np.cos(2.0 * math.pi * k * np.arange(n) / n)
    return w


def enbw_bins(coeffs, n):
    w = window_vector(coeffs, n)
    return n * float(np.sum(w * w)) / float(np.sum(w) ** 2)


def main():
    failures = []
    fs = 48000.0

    # ---- Law 1 (S14-03): the cosine-sum exactness. A bin-centered tone
    # through a K-term window has EXACTLY zero energy beyond +/-(K-1)
    # bins; with the window's own guard the THD+N is the fp dust.
    n1 = 4096
    p1 = 100
    t = np.arange(n1)
    tone = np.sin(2.0 * math.pi * p1 * t / n1)
    for name, coeffs, guard in COSETS:
        w = window_vector(coeffs, n1)
        spec = np.fft.rfft(tone * w)
        mag2 = np.abs(spec) ** 2          # one-sided power bins
        peak = p1
        # the THD+N split exactly as DistortionMetrics does it
        p_sig = float(np.sum(mag2[max(1, peak - guard):peak + guard + 1]))
        far = np.ones(len(mag2), dtype=bool)
        far[0] = False
        far[max(1, peak - guard):peak + guard + 1] = False
        p_nd = float(np.sum(mag2[far]))
        thdn_own = 10.0 * math.log10(p_nd / p_sig) if p_nd > 0 else -math.inf
        if not (thdn_own <= -180.0):
            failures.append("S14-03 %s: own-guard THD+N %.1f dB (want <= -180)"
                            % (name, thdn_own))
        # the exactness itself: beyond +/-(K-1) the samples are the dust
        k_terms = len(coeffs)
        beyond = np.ones(len(mag2), dtype=bool)
        beyond[0] = False
        beyond[peak - (k_terms - 1):peak + k_terms] = False
        if 10.0 * math.log10(float(np.sum(mag2[beyond])) / p_sig) > -180.0:
            failures.append("S14-03 %s: energy beyond +/-(K-1) is NOT the dust"
                            % name)

    # ---- Law 2 (S14-03): the disease — the SAME spectra behind the old
    # fixed +/-2 guard (the Hann-width windowless overloads).
    leaks = {}
    for name, coeffs, guard in COSETS:
        w = window_vector(coeffs, n1)
        spec = np.fft.rfft(tone * w)
        mag2 = np.abs(spec) ** 2
        peak = p1
        p_sig = float(np.sum(mag2[max(1, peak - 2):peak + 3]))
        far = np.ones(len(mag2), dtype=bool)
        far[0] = False
        far[max(1, peak - 2):peak + 3] = False
        p_nd = float(np.sum(mag2[far]))
        leaks[name] = 10.0 * math.log10(p_nd / p_sig)
    # BH and FlatTop must show the leaked lobe (the audit: -27.3 / -13.8
    # off-bin; bin-centered the analytic skirt is even cleaner)
    if not (-60.0 < leaks["BlackmanHarris"] < -10.0):
        failures.append("S14-03 BH +/-2 leak %.1f dB (want the visible lobe)"
                        % leaks["BlackmanHarris"])
    if not (-60.0 < leaks["FlatTop"] < -5.0):
        failures.append("S14-03 FlatTop +/-2 leak %.1f dB (want the visible lobe)"
                        % leaks["FlatTop"])

    # ---- Law 3 (S14-04): ENBW. The audit's numbers: Hann +1.73,
    # BH +2.99, FlatTop +5.74 dB; and sigma=0.1 + 1 Vpk -> SNR 17.0 dB.
    # the audit's table (1.73 / 2.99 / 5.74) carries ~0.03 dB of its own
    # rounding; the exact laws are 1.761 / 3.020 / 5.764 dB
    for name, want_db in (("Hann", 1.73), ("BlackmanHarris", 2.99),
                          ("FlatTop", 5.74)):
        coeffs = dict((c[0], c[1]) for c in COSETS)[name]
        e = enbw_bins(coeffs, 65536)
        got = 10.0 * math.log10(e)
        if abs(got - want_db) > 0.1:
            failures.append("S14-04 %s ENBW %.4f -> %.3f dB (audit says %.2f)"
                            % (name, e, got, want_db))
    n3 = 65536
    rng = np.random.default_rng(777)
    noise = rng.uniform(-math.sqrt(3.0) * 0.1, math.sqrt(3.0) * 0.1, n3)
    sig = np.sin(2.0 * math.pi * 1000.0 * np.arange(n3) / n3)
    bh = dict((c[0], c[1]) for c in COSETS)["BlackmanHarris"]
    w3 = window_vector(bh, n3)
    spec3 = np.fft.rfft((sig + noise) * w3)
    amp3 = 2.0 * np.abs(spec3) / n3        # the one-sided amplitude bins
    amp3[0] /= 2.0
    amp3[-1] /= 2.0
    peak3 = int(np.argmax(amp3[1:]) + 1)
    fund_amp = float(amp3[peak3])
    enbw3 = enbw_bins(bh, n3)
    excl = np.ones(len(amp3), dtype=bool)
    excl[0] = False
    excl[max(1, peak3 - 4):peak3 + 5] = False     # ExclusionBins = 4
    noise_sum = float(np.sum(0.5 * amp3[excl] ** 2))
    snr_on = 10.0 * math.log10((0.5 * fund_amp ** 2) / (noise_sum / enbw3))
    snr_off = 10.0 * math.log10((0.5 * fund_amp ** 2) / noise_sum)
    if abs(snr_on - 17.0) > 0.5:
        failures.append("S14-04 sigma=0.1 SNR with ENBW %.2f dB (want 17.0+/-0.5)"
                        % snr_on)
    # undivided noise is LARGER -> SNR lower by exactly 10log10(ENBW)
    if abs((snr_on - snr_off) - 10.0 * math.log10(enbw3)) > 0.15:
        failures.append("S14-04 the ENBW delta %.3f (want 10log10(ENBW)=%.3f)"
                        % (snr_on - snr_off, 10.0 * math.log10(enbw3)))

    # ---- Law 4 (S14-05): the datasheet pair on the hand-checked
    # synthetic — fund 1.0, 3rd harmonic 0.01, a non-harmonic spur 0.002,
    # floor 0.0005, FS = 2.0 V.
    fund, h3, spur, floor = 1.0, 0.01, 0.002, 0.0005
    sfdr = 20.0 * math.log10(fund / spur)          # the C-twin: non-harmonic
    sfdr_total = 20.0 * math.log10(fund / h3)      # the datasheet: worst incl.
    if abs(sfdr - 20.0 * math.log10(500.0)) > 1e-9:
        failures.append("S14-05 Sfdr %.6f (want 20log10(500)=53.9794)" % sfdr)
    if abs(sfdr_total - 40.0) > 1e-9:
        failures.append("S14-05 SfdrTotal %.6f (want 40.0)" % sfdr_total)
    # ENOB: the signal-referred law vs the full-scale law — a half-scale
    # tone gains exactly 20log10(2)/6.02 = 1.0001 bit
    delta = 20.0 * math.log10(2.0 / fund) / 6.02
    if abs(delta - 1.0001) > 0.0005:
        failures.append("S14-05 the FS ENOB delta %.6f (want 1.0001)" % delta)

    if failures:
        print("MIRROR R39 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R39 mirror: lobe guards exact on all 6 cosine windows "
          "(own-guard THD+N <= -180 dB), the +/-2 leak pinned "
          "(BH %.1f dB, FlatTop %.1f dB), ENBW %.4f/%.4f/%.4f dB "
          "(Hann/BH/FlatTop), sigma=0.1 SNR %.2f dB, the ENBW delta %.3f dB, "
          "Sfdr/SfdrTotal 53.98/40 dB, the FS ENOB delta %.4f bit"
          % (leaks["BlackmanHarris"], leaks["FlatTop"],
             10 * math.log10(enbw_bins(dict((c[0], c[1]) for c in COSETS)["Hann"], 65536)),
             10 * math.log10(enbw3),
             10 * math.log10(enbw_bins(dict((c[0], c[1]) for c in COSETS)["FlatTop"], 65536)),
             snr_on, snr_off - snr_on, delta))
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
