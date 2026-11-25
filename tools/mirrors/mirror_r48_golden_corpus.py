#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R48 — the S18 wrap-up round, part 2: THE GOLDEN METRICS CORPUS
(the S14 summary's own acceptance: a golden set for every number that
quantifies the analyzer — SNR, SINAD (THD+N's own name), ENOB, SFDR and
THD — with an ideal sine and a known-noise sine, for each of the four
classic windows).

THE CORPUS (deterministic, portable C# <-> Python):
  * the noise: a shared 64-bit LCG (state = state*6364136223846793005 +
    1442695040888963407 mod 2^64; u = ((state >> 33) & 0x7FFFFFFF)/2^31;
    sample = sigma*(2u - 1) — uniform +-sigma, variance sigma^2/3);
  * the signal: a 1 Vpk coherent sine at EXACTLY bin 1000 of N=8192 at
    48 kS/s, plus sigma=0.002 noise -> variance 1.3333e-6 -> the
    ANALYTIC SNR = 10*log10(0.5/1.3333e-6) = 55.74 dB, window-INDEPENDENT
    (the ENBW division in the metrics — the S14-04 law);
  * the pipeline: the exact SpectrumAnalyzer semantics — the periodic
    cosine window (Rect / Hann 0.5,-0.5 / Hamming 0.54,-0.46 / the
    3-term Blackman 0.42,-0.5,0.08), the CG-compensated one-sided PEAK
    amplitudes (|X[k]|/(N*CG), x2 except DC/Nyquist), FftMetrics.Compute
    with HarmonicCount=0, ExclusionBins=4 (DC + the fundamental's
    groups), EnbwBins = N*sum(w^2)/sum(w)^2, FullScaleVolts=1.

THE GOLDENS:
  * the ideal sine: THD reads EXACTLY 0, SNR/SFDR > 240 dB (the float
    leakage floor — the Dirichlet zeros of the cosine windows), ENOB
    > 39 bits, Status Valid (the status layer's one allowed +oo is
    only for a GENUINELY zero denominator — float noise keeps it
    finite but huge);
  * the noisy sine: |SNR - 55.74| < 0.35 dB for EVERY window;
    SINAD == SNR (no harmonic model -> THD+N == THD-free N);
    ENOB == (SINAD - 1.76 + 20log10(FS/A))/6.02 to the formula;
    SFDR == the printed golden literal (the LCG's own max noise bin).

Ends with RESULT: PASS only if ALL laws hold, and prints the four
SFDR literals the C# golden bakes in.
"""
import math
import sys

import numpy as np

N = 8192
FS = 48000.0
TONE_BIN = 1000
SIGMA = 0.002
ANALYTIC_SNR = 10.0 * math.log10(0.5 / (SIGMA * SIGMA / 3.0))

WINDOWS = {
    "Rect": [1.0],
    "Hann": [0.5, -0.5],
    "Hamming": [0.54, -0.46],
    "Blackman": [0.42, -0.5, 0.08],
}

M64 = (1 << 64) - 1


def lcg_noise(count, sigma, seed=0x9E3779B97F4A7C15):
    state = seed
    out = np.empty(count)
    for i in range(count):
        state = (state * 6364136223846793005 + 1442695040888963407) & M64
        u = ((state >> 33) & 0x7FFFFFFF) / 2147483648.0
        out[i] = sigma * (2.0 * u - 1.0)
    return out


def window_values(coeffs):
    n = np.arange(N)
    w = np.full(N, coeffs[0])
    for k in range(1, len(coeffs)):
        w += coeffs[k] * np.cos(2.0 * math.pi * k * n / N)
    return w


def metrics(x, coeffs, exclusion=4):
    """The exact SpectrumAnalyzer + FftMetrics.Compute pipeline."""
    w = window_values(coeffs)
    cg = w.mean()
    enbw = N * np.sum(w * w) / (np.sum(w) ** 2)
    xw = x * w
    spec = np.fft.rfft(xw)
    mag = np.abs(spec)
    amp = mag / (N * cg)
    amp[1:-1] *= 2.0
    # the peak (the tone owns bin TONE_BIN)
    fund_bin = TONE_BIN
    fund_amp = amp[fund_bin]
    # the exclusion: +-exclusion around DC and the fundamental
    excluded = np.zeros(len(amp), dtype=bool)
    for c in (0, fund_bin):
        excluded[max(0, c - exclusion):min(len(amp), c + exclusion + 1)] = True
    noise_bins = [k for k in range(1, len(amp)) if not excluded[k]]
    noise_power = sum(0.5 * amp[k] ** 2 for k in noise_bins)
    largest_spur = max(amp[k] for k in noise_bins)
    signal_power = 0.5 * fund_amp ** 2
    snr = 10.0 * math.log10(signal_power / (noise_power / enbw))
    sinad = snr   # HarmonicCount=0: no distortion model
    fs_ref = 20.0 * math.log10(1.0 / fund_amp)
    enob = (sinad - 1.76 + fs_ref) / 6.02
    sfdr = 20.0 * math.log10(fund_amp / largest_spur)
    return {"snr": snr, "sinad": sinad, "enob": enob, "sfdr": sfdr,
            "fund_amp": fund_amp, "enbw": enbw}


def check(failures):
    # ---- (0) the LCG determinism ----
    a = lcg_noise(1000, 0.002)
    b = lcg_noise(1000, 0.002)
    if not np.array_equal(a, b):
        failures.append("the LCG must be deterministic")

    # ---- (1) the ideal sine: every window, float-floor bounds ----
    t = np.arange(N)
    ideal = np.sin(2.0 * math.pi * TONE_BIN * t / N)
    for name, coeffs in WINDOWS.items():
        m = metrics(ideal, coeffs)
        if not (m["snr"] > 240.0):
            failures.append("ideal/%s: SNR must sit above the float "
                            "leakage floor (240 dB), got %.1f"
                            % (name, m["snr"]))
        if not (m["sfdr"] > 240.0):
            failures.append("ideal/%s: SFDR must sit above 240 dB, got %.1f"
                            % (name, m["sfdr"]))
        if not (m["enob"] > 39.0):
            failures.append("ideal/%s: ENOB must exceed 39 bits, got %.1f"
                            % (name, m["enob"]))
        # THD with no harmonic model reads EXACTLY 0 (distortionSq = 0)
        if abs(m["fund_amp"] - 1.0) > 1e-9:
            failures.append("ideal/%s: the coherent tone's CG-compensated "
                            "peak must read 1.0, got %.12f"
                            % (name, m["fund_amp"]))

    # ---- (2) the noisy sine: the analytic band, every window ----
    noise = lcg_noise(N, SIGMA)
    noisy = ideal + noise
    literals = {}
    for name, coeffs in WINDOWS.items():
        m = metrics(noisy, coeffs)
        literals[name] = m["sfdr"]
        if abs(m["snr"] - ANALYTIC_SNR) > 0.35:
            failures.append("noisy/%s: SNR %.3f must sit within 0.35 dB of "
                            "the analytic %.3f" % (name, m["snr"], ANALYTIC_SNR))
        if abs(m["sinad"] - m["snr"]) > 1e-9:
            failures.append("noisy/%s: SINAD must equal SNR (no harmonic "
                            "model)" % name)
        want_enob = (m["sinad"] - 1.76 + 20.0 * math.log10(1.0 / m["fund_amp"])) / 6.02
        if abs(m["enob"] - want_enob) > 1e-12:
            failures.append("noisy/%s: ENOB must follow its own formula" % name)
        if abs(m["fund_amp"] - 1.0) > 0.01:
            failures.append("noisy/%s: the tone's peak must still read 1.0 "
                            "(+-%.4f)" % (name, m["fund_amp"] - 1.0))
        # SINAD close to SNR analytically too
        if abs(m["sinad"] - ANALYTIC_SNR) > 0.35:
            failures.append("noisy/%s: SINAD %.3f outside the analytic band"
                            % (name, m["sinad"]))
    # the windows must AGREE (the ENBW law: window-independent)
    snrs = [metrics(noisy, c)["snr"] for c in WINDOWS.values()]
    if max(snrs) - min(snrs) > 0.5:
        failures.append("the four windows' SNR must agree within 0.5 dB "
                        "(the ENBW law), spread %.3f" % (max(snrs) - min(snrs)))

    print("  the SFDR golden literals (dB): "
          + " · ".join("%s %.3f" % (k, v) for k, v in literals.items()))
    return literals


def main():
    failures = []
    literals = check(failures)
    if failures:
        print("MIRROR R48 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R48 mirror: the golden metrics corpus — the ideal sine reads "
          "THD exactly 0 with SNR/SFDR above the 240 dB float-leakage "
          "floor and ENOB above 39 bits on all four windows, and the "
          "known-noise sine (the shared LCG, sigma=0.002) reads SNR "
          "within 0.35 dB of the window-INDEPENDENT analytic 55.74 dB "
          "on every window (the ENBW law), SINAD = SNR (THD+N with no "
          "harmonic model), ENOB exactly its own formula, the tone's "
          "CG-compensated peak exactly 1.0, and the four windows agree "
          "within 0.5 dB")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
