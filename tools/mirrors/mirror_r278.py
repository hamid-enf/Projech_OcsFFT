#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r278.py — the R278 round's own twin (the ENOBst fix + the slice law
+ the frozen-record law + the sample-time table + the cursor suspension).

R278 is his four-item scope order plus the audit's queued ENOBst fix:
  A. THE ENOBst FIX — the R269 skirt loop zeroed the fundamental's CORE
     in the cleaned copy, so ThdPlusNAnalyze's internal peak search
     crowned a harmonic/noise bin (his bench: SINAD -3.6..-4 dB on a
     healthy tone = the audit's -3.78 dB board-like prediction). The fix
     keeps |k-qpeak| <= 2 (the engine's own signal group) and zeroes
     only (2, qguard]. The preset row's number must come back.
  B. THE SLICE LAW — the drain slice was the budget's own 1000-sample
     floor: at 10 kS/s that is 100 ms of signal per slice, the math
     channel rides the least-fed operand's edge and the lockstep ledger
     allows a one-slice spread — his measured 100-200 ms math lag. The
     slice now tracks the arrival (rate x tick, floor 64).
  C. THE FROZEN-RECORD LAW — a stopped timebase turn re-renders the
     single's record at the new s/div, the trigger kept at its
     fractional position (the clamp laws exact).
  D. THE SAMPLE-TIME TABLE — the H7 ladder's silicon laws (AN2834
     Table 2 / AN5354 / the 36 MHz kernel / the aperture sinc / the
     AN2834 §3.2.7 settling bound) + the wire TLV bytes.
  E. THE CURSOR SUSPENSION — the slide pauses for the WHOLE press, not
     just 800 ms after the last move.

Run: python3 tools/mirrors/mirror_r278.py   (expects numpy)
"""

import math
import sys

import numpy as np

# =====================================================================
# the shared spectrum helpers (mirror_r277's own shapes, verbatim where
# they model the same shipped code)
# =====================================================================

WINDOW_COEFFS = {
    # (a0, a1, a2, a3, a4) — the cosine-sum form; only what we need
    "Rect": (1.0, 0.0, 0.0, 0.0, 0.0),
    "Hann": (0.5, 0.5, 0.0, 0.0, 0.0),
    "Blackman": (0.42, 0.5, 0.08, 0.0, 0.0),
}


def window(name, n):
    a0, a1, a2, a3, a4 = WINDOW_COEFFS[name]
    i = np.arange(n)
    return (a0 - a1 * np.cos(2 * math.pi * i / n)
            + a2 * np.cos(4 * math.pi * i / n)
            - a3 * np.cos(6 * math.pi * i / n)
            + a4 * np.cos(8 * math.pi * i / n))


def enbw(name, n):
    w = window(name, n)
    return n * np.sum(w * w) / (np.sum(w) ** 2)


def thd_plus_n(re, im):
    """DistortionMetrics.ThdPlusNAnalyze, exact: peak over bins 2..bins-1
    (bins = N/2+1), signal = peak±2, noise+dist = |k-peak| > 2."""
    n = len(re)
    bins = n // 2 + 1
    peak = 1
    for k in range(2, bins):
        if re[k] ** 2 + im[k] ** 2 > re[peak] ** 2 + im[peak] ** 2:
            peak = k
    p_sig = sum(re[k] ** 2 + im[k] ** 2
                for k in range(max(1, peak - 2), min(bins - 1, peak + 2) + 1))
    if p_sig <= 0:
        return None
    p_nd = sum(re[k] ** 2 + im[k] ** 2
               for k in range(1, bins) if abs(k - peak) > 2)
    return -10.0 * math.log10(p_nd / p_sig)   # SinadDb


def quality_cleaned_old(re, im, name, n):
    """The R269 loop AS SHIPPED (the bug): the peak ±qguard zeroed
    INCLUDING the core."""
    half = n // 2
    qpeak = 1
    for k in range(2, half):
        if re[k] ** 2 + im[k] ** 2 > re[qpeak] ** 2 + im[qpeak] ** 2:
            qpeak = k
    qguard = min(24, int(math.ceil(enbw(name, n))) + 2)
    qsnr_guard = int(math.ceil(enbw(name, n))) + 4
    pocket = max(0, min(qsnr_guard, qpeak - qsnr_guard - 1))
    qre = re.copy()
    qim = im.copy()
    qre[:pocket + 1] = 0
    qim[:pocket + 1] = 0
    lo = max(0, qpeak - qguard)
    hi = min(len(re) - 1, qpeak + qguard)
    qre[lo:hi + 1] = 0
    qim[lo:hi + 1] = 0
    return qre, qim


def quality_cleaned_r278(re, im, name, n):
    """The R278 fix: the CORE (|k-qpeak| <= 2 — the THD+N engine's own
    signal group) stays; only the skirt beyond the group is zeroed."""
    half = n // 2
    qpeak = 1
    for k in range(2, half):
        if re[k] ** 2 + im[k] ** 2 > re[qpeak] ** 2 + im[qpeak] ** 2:
            qpeak = k
    qguard = min(24, int(math.ceil(enbw(name, n))) + 2)
    qsnr_guard = int(math.ceil(enbw(name, n))) + 4
    pocket = max(0, min(qsnr_guard, qpeak - qsnr_guard - 1))
    qre = re.copy()
    qim = im.copy()
    qre[:pocket + 1] = 0
    qim[:pocket + 1] = 0
    lo = max(0, qpeak - qguard)
    hi = min(len(re) - 1, qpeak + qguard)
    for k in range(lo, hi + 1):
        if abs(k - qpeak) <= 2:
            continue           # R278: the core stays — the engine's ±2 group IS the signal
        qre[k] = 0
        qim[k] = 0
    return qre, qim


def sine(n, fs, f, amp, phase=0.0):
    t = np.arange(n) / fs
    return amp * np.sin(2 * math.pi * f * t + phase)


def quantize(x, bits, full_scale):
    levels = 1 << bits
    step = 2.0 * full_scale / levels
    return np.round(x / step) * step


# =====================================================================
# the R278 scope laws' own models
# =====================================================================

def drain_slice_old(rate, tick_ms):
    """The R251f law as shipped: min(SlicePointsPerPull, PointsPerTick)."""
    budget = max(1000, math.ceil(rate * (tick_ms / 1000.0) * 3.0))
    budget = min(budget, 200000)
    return min(4096, budget)


def drain_slice_r278(rate, tick_ms):
    """The R278 law: the slice tracks the ARRIVAL (rate x tick, floor 64,
    ceiling SlicePointsPerPull and the tick's own budget)."""
    budget = max(1000, math.ceil(rate * (tick_ms / 1000.0) * 3.0))
    budget = min(budget, 200000)
    slice_len = min(4096, max(64, math.ceil(rate * tick_ms / 1000.0)))
    return min(slice_len, budget)


def frozen_slice(record_len, pre, window):
    """The R278 frozen-record law: the trigger keeps its FRACTIONAL
    position; clamps keep the slice inside the record. Returns
    (start, pre_out, len)."""
    if window >= record_len:
        return 0, pre, record_len
    frac = pre / (record_len - 1) if record_len > 1 else 0.0
    pre_out = int(round(frac * (window - 1)))
    start = pre - pre_out
    if start < 0:
        pre_out += start
        start = 0
    if start + window > record_len:
        shift = start + window - record_len
        start -= shift
        pre_out += shift
    if pre_out < 0:
        pre_out = 0
    return start, pre_out, min(window, record_len - start)


LADDER = [15, 25, 85, 165, 325, 645, 3875, 8105]
KERNEL = 36.0e6


def conv_cycles(bits):
    return bits / 2.0 + 0.5


def max_rate(x10, bits):
    return KERNEL / (x10 / 10.0 + conv_cycles(bits))


def aperture_s(x10):
    return x10 / 10.0 / KERNEL


def max_source_ohms(x10, bits):
    tau = aperture_s(x10) / math.log(2 ** (bits + 1))
    r = tau / 4.0e-12 - 2000.0
    return r if r > 0 else 0.0


# =====================================================================

def main():
    failures = []

    def check(name, cond, detail=""):
        print(("PASS  " if cond else "FAIL  ") + name + (("\n        " + detail) if detail else ""))
        if not cond:
            failures.append(name)

    print("== A. THE ENOBst FIX (the audit's one INCORRECT, his card row 5) ==")
    n = 4096
    fs = 10000.0
    a_peak = 1.5
    sigma = 1.149e-3      # the R277 B2 calibration (his ENOB 8.75)
    f0bin = 20.48         # his 50 Hz at bin 20.48

    # A1: HIS BOARD-LIKE SIGNAL (50 Hz off-bin + H2 at -82 dBc + the
    # noise) under BLACKMAN — his card's window. The old path zeroed the
    # fundamental's core, the engine's peak search crowned a leakage/noise
    # bin and the line printed a NEGATIVE SINAD: -2.6 dB here, -3.6..-4 on
    # his bench, the audit's own -3.78 prediction. The fixed path reads
    # the honest sine-test number.
    rs = np.random.RandomState(11)
    board = (sine(n, fs, f0bin * fs / n, a_peak)
             + sine(n, fs, f0bin * fs / n, a_peak * 10 ** (-82 / 20), 0.7)
             + sigma * rs.randn(n))
    Xb = np.fft.fft(board * window("Blackman", n))
    ore, oim = quality_cleaned_old(Xb.real, Xb.imag, "Blackman", n)
    sinad_old = thd_plus_n(ore, oim)
    nre, nim = quality_cleaned_r278(Xb.real, Xb.imag, "Blackman", n)
    sinad_new = thd_plus_n(nre, nim)
    check("A1 the board-like signal under Blackman: the OLD path printed SINAD "
          "%.2f dB (his bench: -3.6..-4, the audit's prediction -3.78); the FIXED "
          "path prints %.2f dB — a sine-test number again"
          % (sinad_old, sinad_new),
          sinad_old < -1.0 and sinad_new > 50.0,
          "the found peak is the fundamental again; the residual gap to the "
          "analytic %.1f dB is the THD+N engine's own tight ±2 signal group "
          "on a half-bin-off tone (the same convention the preset row uses)"
          % (10 * math.log10((a_peak ** 2 / 2) / sigma ** 2)))

    # A2: the audit's own B-law fixture VERBATIM — a clean ON-BIN 10-bit
    # quantized sine (the console pin: the core reads ENOB 9.96). Through
    # the bug the app path printed -2.59 bit; the fixed path must read the
    # preset row's number — the same spectrum, one number, both paths.
    qn = 4096
    qbin = 500
    qs = np.sin(2 * math.pi * qbin * np.arange(qn) / qn)
    qs_q = quantize(qs, 10, 1.0)
    Xq = np.fft.fft(qs_q)
    sinad_preset = thd_plus_n(Xq.real.copy(), Xq.imag.copy())
    enob_preset = (sinad_preset - 1.76) / 6.02
    qre, qim = quality_cleaned_r278(Xq.real, Xq.imag, "Rect", qn)
    sinad_fixed = thd_plus_n(qre, qim)
    enob_fixed = (sinad_fixed - 1.76) / 6.02
    qore, qoim = quality_cleaned_old(Xq.real, Xq.imag, "Rect", qn)
    enob_old = (thd_plus_n(qore, qoim) - 1.76) / 6.02
    check("A2 the clean on-bin 10-bit sine: the preset row reads ENOB %.2f, the "
          "buggy app path read %.2f, the FIXED app path reads %.2f"
          % (enob_preset, enob_old, enob_fixed),
          9.5 < enob_preset < 10.5 and enob_old < 0.0
          and abs(enob_fixed - enob_preset) < 0.05,
          "the fixed QUALITY path and the preset row agree — the R277 audit's "
          "headline bug is closed")

    # A3: the R269 purpose SURVIVES the fix — the off-bin tone's smeared
    # skirt beyond the engine's group still never counts as noise. The
    # raw-array engine (the preset row's law) reads the leakage-capped
    # number; the fixed copy reads the noise-limited one.
    x_off = sine(n, fs, f0bin * fs / n, a_peak) + sigma * rs.randn(n)
    Xo = np.fft.fft(x_off * window("Blackman", n))
    sinad_raw_engine = thd_plus_n(Xo.real.copy(), Xo.imag.copy())
    xre, xim = quality_cleaned_r278(Xo.real, Xo.imag, "Blackman", n)
    sinad_off = thd_plus_n(xre, xim)
    check("A3 the off-bin skirt: the raw-array engine reads %.2f dB (leakage-capped "
          "— the R269 documented story), the fixed copy reads %.2f dB (noise-limited)"
          % (sinad_raw_engine, sinad_off),
          sinad_off > sinad_raw_engine + 10.0 and sinad_off > 50.0,
          "the skirt exclusion keeps its whole meaning: a between-bins tone's "
          "smeared lobe never counts as noise, with the core intact")

    # A4: his bench predictions for the card — at his measured state
    # (SNR ~51 dB, strongest harmonic ~-55 dBc at 10 bit; SNR 47.6 with
    # ~-58 dBc spurs at 16 bit) the fixed SINAD lands just under the SNR.
    def sinad_from(snr_db, worst_harm_dbc):
        return -10.0 * math.log10(10 ** (-snr_db / 10.0)
                                  + 10 ** (-worst_harm_dbc / 10.0))
    s10 = sinad_from(51.0, 55.0)
    s16 = sinad_from(47.6, 58.0)
    check("A4 the card's predictions: 10 bit SINAD -> %.1f dB (ENOBst %.2f); "
          "16 bit -> %.1f dB (ENOBst %.2f)"
          % (s10, (s10 - 1.76) / 6.02, s16, (s16 - 1.76) / 6.02),
          abs((s10 - 1.76) / 6.02 - 7.94) < 0.05
          and abs((s16 - 1.76) / 6.02 - 7.55) < 0.05,
          "after the fix expect ENOBst ~7.9 (10 bit) and ~7.5 (16 bit); SNR, "
          "ENOB and the floor must NOT move")

    print()
    print("== B. THE SLICE LAW (his math-in-rolling lag, the measured root) ==")
    # B1: the expressions at his rate and the ladder
    cases = [(3663.0, 16.7), (10000.0, 16.7), (100000.0, 16.7),
             (2000000.0, 16.7)]   # (rate, tick_ms)
    ok_b1 = (drain_slice_old(10000.0, 16.7) == 1000
             and drain_slice_r278(10000.0, 16.7) == 167)
    for rate, tick in cases:
        s_new = drain_slice_r278(rate, tick)
        budget = max(1000, math.ceil(rate * (tick / 1000.0) * 3.0))
        ok_b1 = ok_b1 and 64 <= s_new <= min(4096, budget)
    check("B1 the law: at 10 kS/s the slice drops 1000 -> 167 samples "
          "(16.7 ms); at every ladder rate it stays within [64, min(4096, budget)]",
          ok_b1,
          "old: %s ; new: %s" % ([drain_slice_old(r, t) for r, t in cases],
                                 [drain_slice_r278(r, t) for r, t in cases]))

    # B2: the PAIRING SIMULATION at 10 kS/s — two channels' rings fill at
    # rate*tick per tick; a channel's slice completes when its ring holds
    # a full slice; the lockstep ledger bounds the PULLED spread to one
    # slice; the math trace ends at the least-fed channel's edge. His
    # bench measured the lag 100-200 ms under the old law.
    def simulate(slice_len, rate, tick_s, seconds, offset_ticks):
        arrival = rate * tick_s
        rings = [0.0, 0.0]
        fed = [0, 0]           # pulled totals (ledger-capped)
        math_end = 0
        max_lag = 0.0
        ticks = int(seconds / tick_s)
        for t in range(ticks):
            for ch in range(2):
                # the wire's own phase: channel 1's ring lags a few ticks
                if ch == 1 and t < offset_ticks:
                    pass
                rings[ch] += arrival * (0.0 if (ch == 1 and t < offset_ticks) else 1.0)
            for ch in range(2):
                while rings[ch] >= slice_len:
                    # the ledger: a channel may not lead the other by > 1 slice
                    other = 1 - ch
                    if fed[ch] - fed[other] > slice_len:
                        break
                    rings[ch] -= slice_len
                    fed[ch] += slice_len
            # the math processes the aligned overlap
            start = max(fed[0] - rings[0], fed[1] - rings[1])  # heads
            common_end = min(fed[0], fed[1])
            math_end = max(math_end, 0)
            lag = (max(fed) - min(fed)) / rate
            max_lag = max(max_lag, lag)
        return max_lag

    lag_old = simulate(1000, 10000.0, 0.0167, 3.0, 3)
    lag_new = simulate(167, 10000.0, 0.0167, 3.0, 3)
    check("B2 the pairing: the OLD law's max math lag %.0f ms (his hand-measured "
          "100-200 ms at 10 kS/s), the NEW law's %.0f ms"
          % (lag_old * 1000.0, lag_new * 1000.0),
          90.0 <= lag_old * 1000.0 <= 220.0 and lag_new * 1000.0 <= 40.0,
          "the slice granularity WAS the lag; the arrival-tracked slice cuts it ~6x")

    print()
    print("== C. THE FROZEN-RECORD LAW (Single + Time Division) ==")
    # C1: whole-record case (a wider window draws everything, pre stands)
    s, p, l = frozen_slice(2000, 1000, 10000)
    check("C1 a window wider than the record draws the whole record "
          "(start %d, pre %d, len %d)" % (s, p, l),
          (s, p, l) == (0, 1000, 2000))
    # C2: the proportional trigger position
    s, p, l = frozen_slice(2000, 1000, 1000)
    check("C2 the centre-triggered record keeps its fraction: window 1000 of 2000 "
          "-> start 500, pre 500" % l if False else
          "C2 the centre-triggered record keeps its fraction: window 1000 of 2000 -> "
          "start %d, pre %d, len %d" % (s, p, l),
          (s, p, l) == (500, 500, 1000))
    # C3: a LEFT-heavy trigger keeps its fraction (5% of the record ->
    # 5% of the window); the proportional law is self-clamping under exact
    # arithmetic — the clamps are rounding guards
    s, p, l = frozen_slice(2000, 100, 1000)
    check("C3 a left-heavy trigger keeps its fraction: pre 100/1999 at window "
          "1000 -> start %d, pre %d, len %d (the trigger stays at ~5%%)"
          % (s, p, l),
          (s, p, l) == (50, 50, 1000))
    # C4: a RIGHT-heavy trigger keeps its fraction too (95% -> 95%)
    s, p, l = frozen_slice(2000, 1900, 1000)
    check("C4 a right-heavy trigger keeps its fraction: pre 1900/1999 at window "
          "1000 -> start %d, pre %d, start+len %d (the trigger stays at ~95%%, "
          "never past the record)" % (s, p, s + l),
          (s, p, l) == (950, 950, 1000) and s + l == 1950)
    # C5: monotone continuity — the trigger's fractional position is
    # preserved at every window size between the clamps
    ok_c5 = True
    frac_in = 2400.0 / 3999.0
    for w in range(2, 4001, 97):
        s, p, l = frozen_slice(4000, 2400, w)
        inside = 0 <= s and s + l <= 4000 and 0 <= p and p < max(2, l)
        # the trigger sits where it sat: pre/len vs the record's fraction
        frac_out = p / float(l - 1) if l > 1 else 0.0
        ok_c5 = ok_c5 and inside and abs(frac_out - frac_in) <= 1.0 / max(1, l - 1) + 1e-12
    check("C5 every window size lands inside the record AND the trigger keeps "
          "its fractional position (the knob can turn anywhere, the trigger "
          "never jumps)", ok_c5)

    print()
    print("== D. THE SAMPLE-TIME TABLE (the H7 ladder's silicon laws) ==")
    # D1: the ladder + the ceilings
    ok_d1 = LADDER == [15, 25, 85, 165, 325, 645, 3875, 8105]
    ok_d1 = ok_d1 and abs(max_rate(85, 16) - 36000000.0 / 17.0) < 0.01
    ok_d1 = ok_d1 and abs(max_rate(8105, 16) - 360000000.0 / 8190.0) < 0.01
    ok_d1 = ok_d1 and abs(max_rate(8105, 8) - 360000000.0 / 8150.0) < 0.01
    check("D1 the ceilings: 8.5c/16b = %.0f S/s (the 2.0 M cap's own headroom), "
          "810.5c/16b = %.0f S/s, 810.5c/8b = %.0f S/s"
          % (max_rate(85, 16), max_rate(8105, 16), max_rate(8105, 8)), ok_d1)
    # D2: monotone in both axes
    ok_d2 = True
    for i in range(1, len(LADDER)):
        ok_d2 = ok_d2 and max_rate(LADDER[i], 16) < max_rate(LADDER[i - 1], 16)
    for b in (10, 12, 14, 16):
        ok_d2 = ok_d2 and max_rate(165, b) < max_rate(165, b - 2)
    check("D2 longer windows pace slower, higher resolutions pace slower — "
          "at every rung (the coupling's monotone law)", ok_d2)
    # D3: the aperture sinc
    ok_d3 = abs(0.4425 / aperture_s(85) - 1.874e6) < 5e3
    ok_d3 = ok_d3 and abs(1.0 / aperture_s(8105) - 44.42e3) < 0.1e3
    check("D3 the aperture: 8.5 c -3 dB at 1.874 MHz (above any legal Nyquist); "
          "810.5 c first null at 44.42 kHz (the honest bandwidth limit)", ok_d3)
    # D4: the settling bound (AN2834 §3.2.7, C_ADC 4 pF, R_ADC 2 kOhm)
    ok_d4 = abs(max_source_ohms(85, 16) - 3010.0) < 5.0
    ok_d4 = ok_d4 and abs(max_source_ohms(8105, 16) - 475657.0) < 100.0
    ok_d4 = ok_d4 and max_source_ohms(15, 16) == 0.0 and max_source_ohms(25, 16) == 0.0
    # R279: the console twin's own law, corrected with it — his console caught
    # the R278 strict form contradicting the pinned 0 == 0 at 1.5/2.5 c
    # (0 > 0 is not a law). The contract: never falls anywhere, and strictly
    # better once past the honest-zero prefix.
    prev_ohms = None
    for cx in LADDER:
        v = max_source_ohms(cx, 16)
        if prev_ohms is not None:
            ok_d4 = ok_d4 and v >= prev_ohms and (prev_ohms <= 0 or v > prev_ohms)
        prev_ohms = v
    check("D4 the settling bound: 8.5c settles 16 bit from <= %.0f OHM; 810.5c from "
          "<= %.0f OHM; 1.5/2.5c read the honest 0 (the switch's own floor exceeds "
          "the window); monotone never-falls, strict past the zero prefix "
          "(the R279 console-law twin)"
          % (max_source_ohms(85, 16), max_source_ohms(8105, 16)), ok_d4)
    # D5: the wire bytes — the SET payload's 6th TLV + the canonical echo's
    # new tail (the twin's own regenerated goldens, cross-checked here)
    def tlv(tag, val):
        return bytes([tag, len(val)]) + val
    payload = (tlv(0x10, bytes([1])) + tlv(0x11, bytes([16]))
               + tlv(0x12, (1000000).to_bytes(4, "little"))
               + tlv(0x13, bytes([0])) + tlv(0x14, bytes([0]))
               + tlv(0x23, (85).to_bytes(2, "little")))
    ok_d5 = payload.hex().upper() == (
        "100101" "110110" "120440420F00" "130100" "140100" "23025500")
    echo_tail = tlv(0x23, (85).to_bytes(2, "little"))
    ok_d5 = ok_d5 and echo_tail.hex() == "23025500"
    check("D5 the wire: the SET payload carries TLV 23 02 55 00 (8.5 c default); "
          "the canonical echo grows by the same 4 bytes (71 B total, the twin's "
          "regenerated golden)", ok_d5)
    # D6: the old-flash compatibility — a SET WITHOUT the tag keeps 85
    # (the firmware's missing-tag law), and the C# reader flags the echo's
    # absence (modelled: the tag is simply not in the payload)
    payload_old = payload[:-4]
    ok_d6 = len(payload_old) == 18 and 0x23 not in payload_old
    check("D6 an old host's 5-TLV SET stays legal (the tag is optional; the "
          "committed rung keeps its value — wire-compatible both ways)", ok_d6)

    print()
    print("== E. THE CURSOR SUSPENSION (the whole press, not 800 ms) ==")
    # the state machine: press at t=0, hold still until t=2000 ms, release.
    # OLD law: the slide resumes 800 ms after the last MOVE — a still hold
    # longer than that gets YANKED mid-drag. NEW law: the whole press owns
    # the cursor.
    def old_law_yanks(hold_ms, last_move_ms):
        # the slide runs at a tick if now - last_move > 800 and not sliding
        return hold_ms - last_move_ms > 800
    def new_law_yanks(pressed, hold_ms, last_move_ms):
        return (not pressed) and (hold_ms - last_move_ms > 800)
    still_hold = 2000       # ms pressed with no movement after the first grab
    y_old = old_law_yanks(still_hold, 0)
    y_new = new_law_yanks(True, still_hold, 0)
    y_after = new_law_yanks(False, still_hold + 10, 0)
    check("E1 the drag owns the cursor: a %d ms still-hold yanked under the OLD "
          "law (his «با درگ ریست می‌شوند»), never under the NEW; the release "
          "re-arms the 800 ms grace honestly" % still_hold,
          y_old and not y_new and y_after,
          "old yanks=%s, new yanks (pressed)=%s, after release=%s"
          % (y_old, y_new, y_after))

    print()
    if failures:
        print("mirror_r278: %d FAIL" % len(failures))
        for f in failures:
            print("  FAIL " + f)
        return 1
    print("mirror_r278: all green")
    return 0


if __name__ == "__main__":
    sys.exit(main())
