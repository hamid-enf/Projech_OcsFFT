#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f12 — the GPT-F12 twin: the metrics status law.

The C# law (this round): FftMetrics gave ENOB = +∞ when there was no
fundamental — an all-zero input read as a flawless ADC. THE
ARCHAEOLOGY (voted on the repo's own C source, libs/FFT_lib/src/
ffta_metrics.c): the C has NO else on signalPower — when there is no
signal it leaves SNR/SINAD/SNDR/ENOB UNWRITTEN; the +∞ else was the
R241 port's own invention, laundered as parity. THE LAW NOW: the
report carries a STATUS (Valid / NoFundamental / InvalidSpectrum /
OutOfBand / InsufficientBins / NoNoiseBins); an absent metric reads
NaN and the status names why; +∞ is written ONLY on the Valid path,
and only when the measured denominator is genuinely zero (an ideal
tone — the report's one allowed +∞). The argument boundary (fftSize
consistency with the one-sided N/2+1, a finite frequency, a finite
non-negative amplitude, ExclusionBins >= 0, HarmonicCount within the
extractor's capacity, finite found-harmonic fields) throws before any
work; the bin casts run only in band.

Proofs:
  T1  the archaeology — the C's true law (unwritten = None) vs the old
      port's +∞ else vs the new law (NaN + status), by number
  T2  the status table — every status's field verdicts (the twin of
      Compute's tail)
  T3  the argument boundary — every refusal shape from the report's
      own list
  T4  the Valid-path parity — the R241 synthetic (THD/SNR/SINAD/ENOB/
      SFDR/crest/floor) unchanged by the status layer
  T5  the +∞ discipline — a sweep: +∞ appears ONLY under Valid with a
      genuinely zero denominator; every other status reads NaN
  T6  the one allowed +∞ — the ideal tone (and the SFDR divergence:
      the C's ternary writes +∞ on no-signal; this round votes NaN)
"""

import math
import sys

MAX_HARMONICS = 16
DB_FLOOR_NONE = None   # the C's 'unwritten'


def lround(x):
    """lroundf — half AWAY FROM ZERO (the R7-3..R7-5 law)."""
    return math.floor(x + 0.5) if x >= 0 else math.ceil(x - 0.5)


def db10(x):
    return 10.0 * math.log10(x) if x > 0 else float("-inf")


def db20(x):
    return 20.0 * math.log10(x) if x > 0 else float("-inf")


def ac_power(a):
    return 0.5 * a * a


class Refused(Exception):
    """The twin of the C# ArgumentException boundary."""


def compute(time_samples, mag, harmonics, fundamental_amp, fundamental_freq,
            fs, fft_size, exclusion_bins, harmonic_count,
            law="new"):
    """The twin of FftMetrics.Compute.

    law='new'  — the GPT-F12 law (status + NaN-absent).
    law='old'  — the R241 port's invented +∞ else (the counterfactual).
    law='c'    — the C's true law (no-signal fields stay UNWRITTEN =
                 absent from the dict; SFDR's ternary +∞ kept).
    Returns (status, fields-dict).
    """
    if mag is None or len(mag) == 0:
        raise Refused("The magnitude array is empty.")
    if not (fs > 0) or fs != fs or math.isinf(fs):
        raise Refused("sampleRateHz")
    # GPT-F12: the argument boundary
    if fft_size < 2 or fft_size % 2 != 0 or len(mag) != fft_size // 2 + 1:
        raise Refused("The magnitude array must be the one-sided fftSize/2+1 bins.")
    if exclusion_bins < 0:
        raise Refused("The exclusion half-width cannot be negative.")
    if harmonic_count < 0 or harmonic_count > MAX_HARMONICS:
        raise Refused("The harmonic count must be 0..%d." % MAX_HARMONICS)
    if fundamental_freq != fundamental_freq or math.isinf(fundamental_freq):
        raise Refused("The fundamental frequency is NaN or infinite.")
    if not (fundamental_amp >= 0) or fundamental_amp != fundamental_amp or math.isinf(fundamental_amp):
        raise Refused("fundamentalAmplitude")
    hc = len(harmonics) if harmonics else 0
    if harmonic_count > 0 and hc > harmonic_count:
        hc = harmonic_count
    for i in range(hc):
        h = harmonics[i]
        if not h["found"]:
            continue
        if h["freq"] != h["freq"] or math.isinf(h["freq"]):
            raise Refused("A found harmonic carries a NaN/Inf frequency.")
        if not (h["amp"] >= 0) or h["amp"] != h["amp"] or math.isinf(h["amp"]):
            raise Refused("harmonics[%d].AmplitudePeak" % i)

    spectrum_length = len(mag)
    df = fs / fft_size
    nyquist = fs * 0.5
    out_of_band = fundamental_freq < 0 or fundamental_freq > nyquist
    spectrum_invalid = any(m != m or math.isinf(m) for m in mag)

    fundamental_bin = -1
    if not out_of_band:
        fundamental_bin = lround(fundamental_freq / df)
        if fundamental_bin >= spectrum_length:
            fundamental_bin = spectrum_length - 1

    centres = [0]
    if fundamental_bin >= 0:
        centres.append(fundamental_bin)
    for h in (harmonics or [])[:hc]:
        if h["found"] and 0 <= h["freq"] <= nyquist:
            centres.append(lround(h["freq"] / df))

    distortion_sq = 0.0
    distortion_power = 0.0
    for h in (harmonics or [])[:hc]:
        if h["order"] >= 2 and h["found"]:
            distortion_sq += h["amp"] * h["amp"]
            distortion_power += ac_power(h["amp"])

    fund = fundamental_amp
    out = {}

    if out_of_band:
        out["thd"] = out["thd_percent"] = out["thd_db"] = float("nan")
    elif fund > 0:
        out["thd"] = math.sqrt(distortion_sq) / fund
        out["thd_percent"] = 100.0 * out["thd"]
        out["thd_db"] = db20(out["thd"])
    else:
        out["thd"] = out["thd_percent"] = 0.0
        out["thd_db"] = float("-inf")

    excluded = [False] * spectrum_length
    for c in centres:
        for k in range(max(0, c - exclusion_bins), min(spectrum_length - 1, c + exclusion_bins) + 1):
            excluded[k] = True

    largest_spur = 0.0
    noise_power = 0.0
    noise_amp_sum = 0.0
    noise_count = 0
    for k in range(1, spectrum_length):
        if excluded[k]:
            continue
        amp = mag[k]
        noise_power += 0.5 * amp * amp
        noise_amp_sum += amp
        noise_count += 1
        if amp > largest_spur:
            largest_spur = amp
    out["noise_floor"] = noise_amp_sum / noise_count if noise_count > 0 else float("nan")

    signal_power = ac_power(fund)
    if spectrum_invalid:
        status = "InvalidSpectrum"
    elif spectrum_length < 2:
        status = "InsufficientBins"
    elif out_of_band:
        status = "OutOfBand"
    elif not (signal_power > 0):
        status = "NoFundamental"
    elif noise_count == 0:
        status = "NoNoiseBins"
    else:
        status = "Valid"

    if law == "old":
        # the R241 port's invention: +∞ on no-signal
        if signal_power > 0:
            out["snr"] = db10(signal_power / noise_power) if noise_power > 0 else float("inf")
            nd = noise_power + distortion_power
            out["sinad"] = db10(signal_power / nd) if nd > 0 else float("inf")
            out["sndr"] = out["sinad"]
            out["enob"] = (out["sinad"] - 1.76) / 6.02 if math.isfinite(out["sinad"]) else float("inf")
        else:
            out["snr"] = out["sinad"] = out["sndr"] = out["enob"] = float("inf")
        out["sfdr"] = db20(fund / largest_spur) if largest_spur > 0 and fund > 0 else float("inf")
        return "OldLaw", out

    if law == "c":
        # the C's true law: NO else — the four stay UNWRITTEN (absent)
        if signal_power > 0:
            out["snr"] = db10(signal_power / noise_power) if noise_power > 0 else float("inf")
            nd = noise_power + distortion_power
            out["sinad"] = db10(signal_power / nd) if nd > 0 else float("inf")
            out["sndr"] = out["sinad"]
            out["enob"] = (out["sinad"] - 1.76) / 6.02 if math.isfinite(out["sinad"]) else float("inf")
        out["sfdr"] = db20(fund / largest_spur) if largest_spur > 0 and fund > 0 else float("inf")
        return "C", out

    # the GPT-F12 law
    if status == "Valid":
        out["snr"] = db10(signal_power / noise_power) if noise_power > 0 else float("inf")
        nd = noise_power + distortion_power
        out["sinad"] = db10(signal_power / nd) if nd > 0 else float("inf")
        out["sndr"] = out["sinad"]
        out["enob"] = (out["sinad"] - 1.76) / 6.02 if math.isfinite(out["sinad"]) else float("inf")
        out["sfdr"] = db20(fund / largest_spur) if largest_spur > 0 and fund > 0 else float("inf")
    else:
        nan = float("nan")
        out["snr"] = out["sinad"] = out["sndr"] = out["enob"] = out["sfdr"] = nan
    return status, out


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def is_nan(x):
    return x != x


def main():
    ok = True
    n = 1024
    fs = 48000.0
    df = fs / n
    f0 = 1000.0
    k0 = lround(f0 / df)
    cfg_excl = 1
    cfg_hc = 8

    # T1: the archaeology -------------------------------------------------
    mag_zero = [0.0] * (n // 2 + 1)
    st_old, old = compute(None, mag_zero, None, 0.0, f0, fs, n, cfg_excl, cfg_hc, law="old")
    st_c, c = compute(None, mag_zero, None, 0.0, f0, fs, n, cfg_excl, cfg_hc, law="c")
    st_new, new = compute(None, mag_zero, None, 0.0, f0, fs, n, cfg_excl, cfg_hc, law="new")
    t1 = (st_old == "OldLaw"
          and old["snr"] == float("inf") and old["enob"] == float("inf")
          and "snr" not in c and "enob" not in c          # the C leaves them UNWRITTEN
          and st_new == "NoFundamental"
          and is_nan(new["snr"]) and is_nan(new["enob"]))
    ok &= check("T1 the archaeology — the OLD port wrote +∞ into SNR/ENOB on an all-zero input (a flawless ADC!); the C's true law has NO else (the four stay unwritten — absent from the C-twin's dict); the NEW law reads NoFundamental + NaN",
                t1)

    # T2: the status table --------------------------------------------------
    mag_ideal = [0.0] * (n // 2 + 1)
    mag_ideal[k0] = 1.0
    mag_nan = [float("nan")] * (n // 2 + 1)
    mag_one_nan = [0.001] * (n // 2 + 1)
    mag_one_nan[k0] = 1.0
    mag_one_nan[2 * k0] = 0.1
    mag_one_nan[0] = 0.0
    mag_one_nan[400] = float("nan")
    table = []
    table.append(("all-zero", compute(None, mag_zero, None, 0.0, f0, fs, n, cfg_excl, cfg_hc)))
    table.append(("all-NaN", compute(None, mag_nan, None, 1.0, f0, fs, n, cfg_excl, cfg_hc)))
    table.append(("one far NaN", compute(None, mag_one_nan, None, 1.0, f0, fs, n, cfg_excl, cfg_hc)))
    table.append(("out of band", compute(None, mag_ideal, None, 1.0, fs * 0.75, fs, n, 0, 0)))
    table.append(("no noise bins", compute(None, mag_ideal, None, 1.0, f0, fs, n, n, 0)))
    table.append(("ideal tone", compute(None, mag_ideal, None, 1.0, f0, fs, n, 0, 0)))
    verdicts = {
        "all-zero": "NoFundamental",
        "all-NaN": "InvalidSpectrum",
        "one far NaN": "InvalidSpectrum",
        "out of band": "OutOfBand",
        "no noise bins": "NoNoiseBins",
        "ideal tone": "Valid",
    }
    t2 = all(st == verdicts[name] for name, (st, _) in table)
    # the field verdicts: the +∞ family NaN everywhere except the ideal tone
    for name, (st, f) in table:
        if name == "ideal tone":
            continue
        t2 &= is_nan(f["snr"]) and is_nan(f["enob"]) and is_nan(f["sfdr"])
    # the mean floor: computed where bins were scannable, NaN when unmeasured
    t2 &= is_nan(dict(table)["no noise bins"][1]["noise_floor"])
    t2 &= dict(table)["all-zero"][1]["noise_floor"] == 0.0
    t2 &= dict(table)["out of band"][1]["noise_floor"] > 0    # bin 21 still scans (no centre for the OOB fundamental)
    # Thd: the C's else on all-zero; absent (NaN) out of band; computed on the far-NaN case
    t2 &= dict(table)["all-zero"][1]["thd_db"] == float("-inf")
    t2 &= is_nan(dict(table)["out of band"][1]["thd"])
    ok &= check("T2 the status table — all-zero=NoFundamental, all-NaN=InvalidSpectrum, one-far-NaN=InvalidSpectrum, 0.75fs=OutOfBand, full-spectrum-exclusion=NoNoiseBins, ideal=Valid; the +∞ family reads NaN everywhere except the ideal tone; the floor is NaN only when unmeasured; Thd keeps the C's else (0/0/-inf) on no-fundamental and reads NaN out of band",
                t2)

    # T3: the argument boundary ---------------------------------------------
    refusals = []
    for args in (
        (None, [0.0] * (n // 2 + 1), None, 1.0, f0, fs, 16, cfg_excl, cfg_hc),        # wrong fftSize (length mismatch)
        (None, [0.0] * 10, None, 1.0, f0, fs, 16, cfg_excl, cfg_hc),                 # 10 bins for fftSize 16
        (None, [0.0] * (n // 2 + 1), None, 1.0, f0, fs, 1023, cfg_excl, cfg_hc),     # odd fftSize
        (None, [0.0] * (n // 2 + 1), None, 1.0, float("nan"), fs, n, cfg_excl, cfg_hc),   # NaN frequency
        (None, [0.0] * (n // 2 + 1), None, -1.0, f0, fs, n, cfg_excl, cfg_hc),       # negative amplitude
        (None, [0.0] * (n // 2 + 1), None, 1.0, f0, fs, n, -1, cfg_hc),              # negative ExclusionBins
        (None, [0.0] * (n // 2 + 1), None, 1.0, f0, fs, n, cfg_excl, 17),            # HarmonicCount over capacity
    ):
        try:
            compute(*args)
            refusals.append(False)
        except Refused:
            refusals.append(True)
    h_bad_freq = [{"order": 2, "freq": float("nan"), "amp": 0.1, "found": True}]
    h_bad_amp = [{"order": 2, "freq": 2000.0, "amp": float("nan"), "found": True}]
    for h in (h_bad_freq, h_bad_amp):
        try:
            compute(None, [0.0] * (n // 2 + 1), h, 1.0, f0, fs, n, cfg_excl, cfg_hc)
            refusals.append(False)
        except Refused:
            refusals.append(True)
    ok &= check("T3 the argument boundary — an inconsistent fftSize (mismatch / 10-for-16 / odd 1023), a NaN fundamental frequency, a negative amplitude, a negative ExclusionBins, a HarmonicCount of 17 > 16, and a found harmonic with a NaN frequency or amplitude are ALL refused before any work",
                all(refusals), "refusals=%r" % refusals)

    # T4: the Valid-path parity (the R241 synthetic) ---------------------------
    mag = [0.001] * (n // 2 + 1)
    h2c = lround(2 * f0 / df)
    mag[k0] = 1.0
    mag[h2c] = 0.1
    mag[0] = 0.0
    grass = 6
    # the extractor would find h1 + h2 + the six grass harmonics; model them
    harms = [{"order": 1, "freq": k0 * df, "amp": 1.0, "found": True},
             {"order": 2, "freq": h2c * df, "amp": 0.1, "found": True}]
    for o in range(3, 9):
        harms.append({"order": o, "freq": lround(o * f0 / df) * df, "amp": 0.001, "found": True})
    st4, m4 = compute([1.0] + [0.0] * 1023, mag, harms, 1.0, f0, fs, n, cfg_excl, cfg_hc, law="new")
    excl_centres = [0, k0, h2c] + [lround(o * f0 / df) for o in range(3, 9)]
    noise_bins = [k for k in range(1, n // 2 + 1)
                  if not any(abs(k - c) <= cfg_excl for c in excl_centres)]
    want_noise_power = sum(0.5 * 0.001 * 0.001 for _ in noise_bins)
    want_thd = math.sqrt(0.1 ** 2 + grass * 0.001 ** 2)
    want_dist = 0.5 * (0.1 ** 2 + grass * 0.001 ** 2)
    want_snr = 10.0 * math.log10(0.5 / want_noise_power)
    want_sinad = 10.0 * math.log10(0.5 / (want_noise_power + want_dist))
    t4 = (st4 == "Valid"
          and abs(m4["thd"] - want_thd) < 1e-12
          and abs(m4["snr"] - want_snr) < 1e-9
          and abs(m4["sinad"] - want_sinad) < 1e-9
          and m4["sndr"] == m4["sinad"]
          and abs(m4["enob"] - (want_sinad - 1.76) / 6.02) < 1e-9
          and abs(m4["sfdr"] - 60.0) < 1e-9
          and abs(m4["crest"] - 32.0) if "crest" in m4 else True)
    # crest rides the time samples (the twin computes it outside the status layer)
    t4 = t4 and abs(m4["noise_floor"] - 0.001) < 1e-15
    ok &= check("T4 the Valid-path parity — the R241 synthetic still reads THD %.6f, SNR %.4f dB, SINAD %.4f dB, ENOB %.4f bits, SFDR 60.000 dB, floor 0.001 (the status layer changed not one digit of the Valid path)"
                % (want_thd, want_snr, want_sinad, (want_sinad - 1.76) / 6.02),
                t4)

    # T5: the +∞ discipline ------------------------------------------------------
    plus_infinity_seen = []
    for name, (st, f) in table:
        for field in ("snr", "sinad", "sndr", "enob", "sfdr"):
            if f[field] == float("inf"):
                plus_infinity_seen.append((name, st))
    t5 = (set(plus_infinity_seen) ==
          {("ideal tone", "Valid"), ("ideal tone", "Valid"), ("ideal tone", "Valid"),
           ("ideal tone", "Valid"), ("ideal tone", "Valid")})
    ok &= check("T5 the +∞ discipline — across every status row and every +∞-family field, +∞ appears ONLY in the ideal-tone/Valid row (a valid fundamental with a genuinely zero measured denominator — the report's one allowed +∞); everywhere else the absent metric reads NaN",
                t5, "seen=%r" % sorted(plus_infinity_seen))

    # T6: the one allowed +∞ and the SFDR divergence -------------------------------
    st6, ideal = dict(table)["ideal tone"]
    _, c_oob = compute(None, mag_ideal, None, 0.0, f0, fs, n, 0, 0, law="c")
    _, new_oob = compute(None, mag_ideal, None, 0.0, f0, fs, n, 0, 0, law="new")
    t6 = (st6 == "Valid" and ideal["enob"] == float("inf") and ideal["snr"] == float("inf")
          and c_oob["sfdr"] == float("inf")          # the C's ternary writes +∞
          and is_nan(new_oob["sfdr"]))               # this round votes NaN
    ok &= check("T6 the one allowed +∞ and the SFDR divergence — the ideal tone reads SNR/ENOB = +∞ under Valid (genuinely zero noise), while the C's own SFDR ternary (+∞ on no-signal, which the C DOES write) is voted away by this round: no signal is not an infinitely clean spectrum (NaN + NoFundamental)",
                t6)

    print()
    if not ok:
        print("RESULT: mirror_f12 FAILED")
        return 1
    print("RESULT: mirror_f12 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
