#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R50 — the S14-10 option-2 round: THE ALIAS LAW for THD's
beyond-Nyquist harmonics.

The report's own words: THD took the harmonics above Nyquist DIFFERENTLY
in two places — FftHarmonics.Extract folds them (FFTA's own
FFTA_AliasFrequencyF32 law) while SpectrumAnalyzer.MeasureCore DROPPED
them (the bin >= half guard) — the live measurement path silently
under-read THD whenever a harmonic crossed Nyquist.

THE LAW (R50): ONE fold law everywhere. MeasureCore folds the harmonic
position into the band — bins: b mod N, then mirrored around N/2 (the
exact bin-domain image of FftHarmonics.AliasFrequency) — and MEASURES
the alias: the sampled record genuinely contains it (the ADC folded the
analog harmonic into the band; a 49.2 kHz 7th on a 48 kS/s run IS the
1.22 kHz bin). Below Nyquist the fold is the IDENTITY — every existing
golden is bit-identical. A fold landing at DC (bin 0) or the Nyquist
bin stays honestly unmeasured (the old guard keeps ruling: a harmonic
aliased exactly onto DC is indistinguishable from offset). Extract's
EnableAliasing flag stays (the C parity surface); the two surfaces now
share the same fold.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random

import numpy as np


# ------------------------------------------------ the MeasureCore replica
def one_sided_amplitudes(x, n, window):
    """The MeasureCore convention: |X_k|*(2/N)/CG (DC and Nyquist at 1/N),
    Hann windowed."""
    w = window_values(window, n)
    cg = float(np.mean(w))
    spec = np.fft.rfft(x * w)
    half = n // 2
    amps = np.abs(spec) * (2.0 / n) / cg
    amps[0] = abs(spec[0]) * (1.0 / n) / cg
    if half * 2 == n:
        amps[half] = abs(spec[half]) * (1.0 / n) / cg
    return amps


def window_values(kind, nn):
    if kind == "hann":
        return 0.5 - 0.5 * np.cos(2.0 * np.pi * np.arange(nn) / nn)
    raise ValueError(kind)


def thd_measure(amps, n, harmonic_count, r50_law=True):
    """MeasureCore's THD loop, InterpolationMethod.None (the raw-bin law):
    the peak bin over [1, half), then each harmonic at round(pos* h) —
    OLD: the raw position (dropped when the bin leaves [1, half));
    R50: the FOLDED position (b mod N, mirrored around N/2)."""
    half = n // 2
    peak_bin = 1
    peak = amps[1]
    for k in range(2, half):
        if amps[k] > peak:
            peak = amps[k]
            peak_bin = k
    if peak <= 0:
        return peak_bin, peak, [], 0.0
    fundamental_bins = float(peak_bin)   # None -> delta = 0
    entries = []
    hss = 0.0
    for h in range(2, harmonic_count + 1):
        pos = fundamental_bins * h
        if r50_law:
            folded = pos % n
            if folded > half:
                folded = n - folded
            pos = folded
        b = int(round(pos))
        amp = 0.0
        if 1 <= b < half:
            amp = amps[b]
            hss += amp * amp
        entries.append(amp)
    return peak_bin, peak, entries, 100.0 * math.sqrt(hss) / peak


def lroundf(x):
    """The C's centre conversion — half AWAY FROM ZERO (R7-4's law)."""
    return int(math.floor(x + 0.5)) if x >= 0 else -int(math.floor(-x + 0.5))


def extract_replica(amps, n, fs, f0, max_h=8, search_bins=0, aliasing=True):
    """FftHarmonics.Extract's faithful shape (the FFTA twin)."""
    df = fs / n
    out = []
    for order in range(1, max_h + 1):
        target = f0 * order
        found = True
        search = target
        if target > fs * 0.5:
            if aliasing:
                f = target % fs
                if f < 0:
                    f += fs
                if f > fs * 0.5:
                    f = fs - f
                search = abs(f)
            else:
                found = False
        h = {"order": order, "freq": search, "amp": 0.0, "found": False}
        if found:
            center = lroundf(search / df)
            lo = max(0, center - search_bins)
            hi = min(len(amps) - 1, center + search_bins)
            if lo <= hi:
                best = lo
                for b in range(lo, hi + 1):
                    if amps[b] > amps[best]:
                        best = b
                h["freq"] = best * fs / n
                h["amp"] = amps[best]
                h["found"] = True
        out.append(h)
    return out


def alias_frequency(f, fs):
    """FftHarmonics.AliasFrequency — the law both surfaces share."""
    if fs <= 0:
        return 0.0
    v = f % fs
    if v < 0:
        v += fs
    if v > fs * 0.5:
        v = fs - v
    return abs(v)


# ------------------------------------------------------------- the checks
def main():
    failures = []

    # ---- (1) THE DISEASE + THE CURE: f0 at bin 600 of N=4096 (fs 48k);
    # H2/H3 in band, H4..H6 mirror-folded, H7/H8 wrapped past fs. The
    # analog harmonics alias INTO the record when sampled — the alias
    # bins carry their full energy.
    n1 = 4096
    fs1 = 48000.0
    f0bin = 600
    amps_h = [1.0, 0.2, 0.1, 0.15, 0.05, 0.08, 0.04, 0.03]   # H1..H8
    t = np.arange(n1)
    x1 = np.zeros(n1)
    for h, a in enumerate(amps_h, start=1):
        x1 += a * np.sin(2.0 * np.pi * f0bin * h * t / n1 + 0.3 * h + 0.7)
    amps1 = one_sided_amplitudes(x1, n1, "hann")
    truth1 = 100.0 * math.sqrt(sum(a * a for a in amps_h[1:]))
    pk1, peak1, entries_old1, thd_old1 = thd_measure(amps1, n1, 8, r50_law=False)
    pk1b, peak1b, entries_new1, thd_new1 = thd_measure(amps1, n1, 8, r50_law=True)
    if pk1 != f0bin or abs(peak1 - 1.0) > 0.01:
        failures.append("alias the fixture's fundamental must land at bin 600 "
                        "with amplitude 1.0 (got %d, %.4f)" % (pk1, peak1))
    if abs(thd_old1 - 100.0 * math.sqrt(0.2 ** 2 + 0.1 ** 2)) > 0.1:
        failures.append("alias the OLD law must show the disease (only H2/H3 "
                        "counted: ~22.36%%, got %.3f)" % thd_old1)
    if truth1 - thd_old1 < 5.0:
        failures.append("alias the fixture's disease must be LOUD (truth %.3f "
                        "vs old %.3f)" % (truth1, thd_old1))
    if abs(thd_new1 - truth1) > 0.1:
        failures.append("alias the R50 law must read the TRUE THD (truth "
                        "%.4f%%, got %.4f%%)" % (truth1, thd_new1))
    if abs(entries_new1[2] - 0.15) > 0.005 or abs(entries_new1[5] - 0.04) > 0.005:
        failures.append("alias H4/H7 must be read at their ALIAS bins with "
                        "their true amplitudes (0.15/0.04, got %.4f/%.4f)"
                        % (entries_new1[2], entries_new1[5]))
    print("    fixture A: old %.4f%% -> R50 %.4f%% (truth %.4f%%)"
          % (thd_old1, thd_new1, truth1))

    # ---- (2) BIT-IDENTITY below Nyquist: the fold is the identity there
    rng = random.Random(5050)
    for trial in range(30):
        n2 = 4096
        f0b = rng.randint(2, 200)
        count = rng.randint(2, 8)
        xs = [rng.uniform(0.02, 0.3) for _ in range(count)]
        xs[0] = max(xs) + 0.3   # the fundamental owns the peak (MeasureCore's own law)
        t2 = np.arange(n2)
        x2 = np.zeros(n2)
        for h, a in enumerate(xs, start=1):
            x2 += a * np.sin(2.0 * np.pi * f0b * h * t2 / n2 + 0.11 * h)
        amps2 = one_sided_amplitudes(x2, n2, "hann")
        _, _, e_old, thd_old = thd_measure(amps2, n2, count, r50_law=False)
        _, _, e_new, thd_new = thd_measure(amps2, n2, count, r50_law=True)
        if e_old != e_new or thd_old != thd_new:
            failures.append("alias below Nyquist the R50 law must be "
                            "BIT-IDENTICAL (trial %d): %r/%r vs %r/%r"
                            % (trial, e_old, thd_old, e_new, thd_new))
            break

    # ---- (3) THE UNIFICATION: Extract with EnableAliasing=true finds the
    # SAME aliases MeasureCore now measures (the report's exact complaint
    # was the two surfaces disagreeing); with false the twin stays honest
    # (NOT FOUND — the R7-x pinned surface, unchanged).
    ex_on = extract_replica(amps1, n1, fs1, f0bin * fs1 / n1, aliasing=True)
    ex_off = extract_replica(amps1, n1, fs1, f0bin * fs1 / n1, aliasing=False)
    for i, a in enumerate(amps_h[1:], start=2):
        hz = ex_on[i - 1]
        want_bin = f0bin * i
        if want_bin > n1 // 2:
            want_bin = alias_frequency(f0bin * i * fs1 / n1, fs1) / (fs1 / n1)
        if not hz["found"]:
            failures.append("alias Extract(aliasing=true) must find H%d" % i)
        elif abs(hz["amp"] - a) > 0.005:
            failures.append("alias Extract(aliasing=true) H%d must read its "
                            "true amplitude (%.3f, got %.4f)" % (i, a, hz["amp"]))
        elif abs(hz["freq"] - want_bin * fs1 / n1) > fs1 / n1:
            failures.append("alias Extract(aliasing=true) H%d must land on the "
                            "alias bin (%.1f Hz, got %.1f)"
                            % (i, want_bin * fs1 / n1, hz["freq"]))
        if i >= 4 and ex_off[i - 1]["found"]:
            failures.append("alias Extract(aliasing=false) must stay honest "
                            "NOT FOUND for beyond-Nyquist H%d (the pinned twin)" % i)

    # ---- (4) THE EDGE (synthetic — the fold arithmetic itself): f0 at
    # bin 512 of N=4096. H4 lands EXACTLY on Nyquist (2048) and H8 wraps
    # to DC (4096 mod 4096 = 0) — both honestly unmeasured (a harmonic
    # aliased onto DC is indistinguishable from offset). H5/H6/H7 fold
    # onto H3/H2/f0's OWN bins — the collision honesty: sampling already
    # merged those energies; the law attributes the merged bin to every
    # order that folds onto it. The OLD law dropped H4..H8 wholesale.
    n4 = 4096
    amps4 = np.zeros(n4 // 2 + 1)
    amps4[512] = 1.0      # the fundamental
    amps4[1024] = 0.2     # H2 (in band) — H6 folds onto it too
    amps4[1536] = 0.15    # H3 (in band) — H5 folds onto it too
    want4 = [0.2, 0.15, 0.0, 0.15, 0.2, 1.0, 0.0]   # H2..H8
    _, _, e_old4, thd_old4 = thd_measure(amps4, n4, 8, r50_law=False)
    _, _, e_new4, thd_new4 = thd_measure(amps4, n4, 8, r50_law=True)
    if e_old4 != [0.2, 0.15, 0.0, 0.0, 0.0, 0.0, 0.0]:
        failures.append("alias the OLD law must drop H4..H8 wholesale (%r)"
                        % e_old4)
    if e_new4 != want4:
        failures.append("alias the edge folds must read exactly the merged "
                        "bins (want %r, got %r)" % (want4, e_new4))
    truth4 = 100.0 * math.sqrt(0.2 ** 2 + 0.15 ** 2 + 0.15 ** 2
                               + 0.2 ** 2 + 1.0 ** 2)
    if abs(thd_new4 - truth4) > 1e-9:
        failures.append("alias the edge THD must be the merged-bin sum "
                        "(%.4f, got %.4f)" % (truth4, thd_new4))
    print("    fixture D (edge): old %.4f%% -> R50 %.4f%% (the merged-bin sum)"
          % (thd_old4, thd_new4))

    # ---- (5) the fold IS AliasFrequency (one law, both surfaces)
    for b in range(1, 3 * 4096, 37):
        f = b * (fs1 / n1)
        folded_bins = b % n1
        if folded_bins > n1 // 2:
            folded_bins = n1 - folded_bins
        if abs(alias_frequency(f, fs1) - folded_bins * fs1 / n1) > 1e-9:
            failures.append("alias the bin-domain fold must equal "
                            "AliasFrequency exactly (bin %d)" % b)
            break

    if failures:
        print("R50 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R50 mirror: THE ALIAS LAW — one law everywhere: MeasureCore folds "
          "beyond-Nyquist harmonics with FFTA's own AliasFrequency law and "
          "MEASURES the alias (the ADC already folded the analog harmonic "
          "into the record; a 49.2 kHz 7th on a 48 kS/s run IS the 1.22 kHz "
          "bin): the fixture's THD climbs from the old 22.361% (H4..H8 "
          "silently dropped) to the true 28.965%, Extract(aliasing=true) "
          "finds the SAME aliases (the two surfaces agree — the report's "
          "exact complaint), below Nyquist the law is BIT-IDENTICAL over 30 "
          "randomized trials, the DC/Nyquist folds stay honestly unmeasured, "
          "and the collision folds read the merged bins (the synthetic edge: "
          "the old law's 25.000% vs the merged-bin truth 106.066%)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys_exit = main()
    raise SystemExit(sys_exit)
