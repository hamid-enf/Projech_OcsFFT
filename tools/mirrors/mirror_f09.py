#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f09 — THE MARKER-CONTRACT ROUND (F-09, the cloud+GPT audit's
P1 design-limit item). The audit's anchor: «نشانگرهای دستی FFT خوانش
nearest-bin دارند … دو حالت مجزا در UI: Bin (خوانش واقعی bin) و
Peak-refined (فقط وقتی peak detector معتبر و قله در محدودهٔ مناسب وجود
دارد). مقدار refined نباید بی‌صدا جایگزین اندازه‌گیری bin شود.»

THE FACT, voted on the code before a line moved: the manual markers
(M1..M12) snap to the nearest bin and read its RAW Db/Amplitude — the
API is honest about it («nearest bin», SnappedHz reported, never
hidden). The real gap is the TWO-CONTRACTS-ON-ONE-CHART break: the
auto peak chips ride the analyzer's REFINED numbers (R272: the
interpolated f0 + the lobe-fit amplitude — his 48.8 Hz bench verdict),
so a manual marker on the SAME tone reads DIFFERENT numbers than the
chip above it (the scalloped raw bin vs the fitted tone) — the exact
readout-vs-panel family R6-1 killed on the scope cursor and R7-1
killed on THD's denominator.

THE LAW (the audit's own proposal, drawn honestly):
  * TWO NAMED MODES in the UI — Bin (the default, bit-identical to
    today's law: the regression is pure) and Peak-refined (a checkbox).
  * The refined readout rides the SAME estimator the analyzer's own
    f0 path rides (the InterpCombo selection, clampDelta true — ONE
    law, parity by construction: the same PeakInterpolation functions
    on the same re/im), applied to the LOCAL MAX the marker sits on
    (or is within the estimator's own ±1 window of — a marker on the
    tone's skirt still reads the tone).
  * THE AMPLITUDE CONTRACT follows the analyzer's own: WindowMatched =
    the lobe-fit scale (the fit's failure or a parametric window
    falls back to Jacobsen's frequency + the RAW bin amplitude — the
    analyzer's own fallback); Parabolic = the 3-point parabola's
    corrected amplitude; Jacobsen/Quinn = the frequency refined, the
    amplitude RAW (the analyzer's own contract); None = NO refinement
    (no estimator exists — the honest bin, never a fabricated value).
  * THE HONESTY GATE: no local max in the marker's ±1 window (grass, a
    slope, the DC bin, the last bin) → the plain BIN readout,
    Refined = false — a refined value never appears without a peak
    under it.
  * THE LABEL NAMES THE CONTRACT: the refined line carries the « ·ref»
    mark; the bin line carries none (presence/absence IS the contract
    — the refined value never silently replaces the bin measurement).
    The raw fields (SnappedHz/Db/Amplitude) are NEVER touched — the
    refined fields live beside them.
  * THE DELTA rides the SHOWN numbers (both ends refined → the refined
    delta; any end unrefined → the bin delta), signs preserved.

The twin below ports the analyzer's estimator path (EstimateDelta's
Parabolic/Jacobsen/Quinn laws, EstimateDeltaWindowMatched's bisection
+ the R272 fitted scale) and the marker laws, and holds them to the
analyzer's own numbers bit-for-bit."""

import math
import sys

import numpy as np

DB_FLOOR = -240.0
FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# the window + spectrum twins (MeasureCore's law)
# ----------------------------------------------------------------------

# WindowFunctions.Coefficients' SIGNED convention (CoeffHann = {0.5,-0.5}):
# the window is sum c_i * cos(2*PI*i*n/N) — Hann is 0.5 - 0.5cos
HANN = [0.5, -0.5]
BLACKMAN = [0.42, -0.5, 0.08]


def spectrum(x, coefficients):
    """The twin of MeasureCore's spectrum: window -> full FFT -> the
    one-sided CG-compensated amplitudes (bins 0..N/2), dB clamped -240."""
    n = len(x)
    w = np.zeros(n)
    for i, c in enumerate(coefficients):
        w += c * np.cos(2.0 * math.pi * i * np.arange(n) / n)
    X = np.fft.fft(x * w)
    half = n // 2
    re, im = X.real, X.imag
    mag = np.abs(X[:half + 1])
    cg = w.sum() / n
    scale = np.full(half + 1, 2.0 / n)
    scale[0] = 1.0 / n
    scale[half] = 1.0 / n
    amps = mag * scale / cg
    db = np.maximum(20.0 * np.log10(np.maximum(amps, 1e-300)), DB_FLOOR)
    return dict(n=n, re=re, im=im, amps=amps, db=db,
                bw=1.0, coefficients=coefficients)   # bw set by caller


# ----------------------------------------------------------------------
# the estimator twins (PeakInterpolation, ported)
# ----------------------------------------------------------------------

def clamp_delta(d, enabled=True):
    if math.isnan(d) or math.isinf(d):
        return 0.0
    if not enabled:
        return d
    return max(-0.5, min(0.5, d))


def sinc(x):
    if abs(x) < 1e-9:
        return 1.0
    p = math.pi * x
    return math.sin(p) / p


def lobe(c, s):
    return sum(0.5 * ci * (sinc(s - i) + sinc(s + i)) for i, ci in enumerate(c))


def profile_ratio(c, d):
    al, ar = abs(lobe(c, -1.0 - d)), abs(lobe(c, 1.0 - d))
    if al < 1e-30 or ar < 1e-30:
        return 1e30
    return al / ar


def tau_quinn(x):
    if x < 0.0:
        x = 0.0
    a = 0.8164965809277260
    term1 = 0.25 * math.log(3.0 * x * x + 6.0 * x + 1.0)
    num, den = x + 1.0 - a, x + 1.0 + a
    if num <= 0.0 or den <= 0.0:
        return term1
    return term1 - 0.10206207261596575 * math.log(num / den)


def estimate_delta(re, im, amps, k, method, clamp=True):
    """The twin of PeakInterpolation.EstimateDelta."""
    if method == "None" or k <= 0 or k + 1 >= len(amps):
        return 0.0
    if method == "Parabolic":
        alpha, beta, gamma = amps[k - 1], amps[k], amps[k + 1]
        denom = alpha - 2.0 * beta + gamma
        delta = 0.5 * (alpha - gamma) / denom if abs(denom) > 1e-30 else 0.0
        return clamp_delta(delta, clamp)
    if method == "Jacobsen":
        num_re, num_im = re[k - 1] - re[k + 1], im[k - 1] - im[k + 1]
        den_re = 2.0 * re[k] - re[k - 1] - re[k + 1]
        den_im = 2.0 * im[k] - im[k - 1] - im[k + 1]
        den = den_re * den_re + den_im * den_im
        delta = ((num_re * den_re + num_im * den_im) / den) if den > 1e-30 else 0.0
        return clamp_delta(delta, clamp)
    if method == "QuinnSecond":
        r0, i0 = re[k], im[k]
        x0 = r0 * r0 + i0 * i0
        if x0 <= 1e-30:
            return 0.0
        def ratio_re(ar, ai):
            return (ar * r0 + ai * i0) / x0
        ap = ratio_re(re[k + 1], im[k + 1])
        am = ratio_re(re[k - 1], im[k - 1])
        dp = -ap / (1.0 - ap) if abs(1.0 - ap) > 1e-30 else 0.0
        dm = am / (1.0 - am) if abs(1.0 - am) > 1e-30 else 0.0
        return clamp_delta(0.5 * (dp + dm) + tau_quinn(dp * dp) - tau_quinn(dm * dm), clamp)
    return 0.0


def parabolic_amplitude(alpha, beta, gamma, delta):
    amp = beta - 0.25 * (alpha - gamma) * delta
    return beta if amp < 0.0 else amp


def estimate_delta_window_matched(re, im, k, coefficients, clamp=True):
    """The twin of PeakInterpolation.EstimateDeltaWindowMatched (R270a's
    CENTERED kernel + R272a's converged product + R272's fitted scale).
    Returns (delta, fittedAmplitude)."""
    fitted = 0.0
    if k <= 0 or k + 1 >= len(re):
        return 0.0, fitted
    m_left = math.hypot(re[k - 1], im[k - 1])
    m_right = math.hypot(re[k + 1], im[k + 1])
    if not (m_left > 1e-30 and m_right > 1e-30):
        return 0.0, fitted
    length_is_transform = len(re) > 2 and (len(re) & (len(re) - 1)) == 0
    ratio = m_left / m_right
    kernel = [c if (i & 1) == 0 else -c for i, c in enumerate(coefficients)]
    lo, hi = -0.5, 0.5
    flo = profile_ratio(kernel, lo) - ratio
    fhi = profile_ratio(kernel, hi) - ratio
    if flo == 0.0:
        return clamp_delta(lo, clamp), fitted
    if fhi == 0.0:
        return clamp_delta(hi, clamp), fitted
    if (flo > 0.0) == (fhi > 0.0):
        return 0.0, fitted          # not bracketed — the honest raw bin
    for _ in range(60):
        mid = 0.5 * (lo + hi)
        fm = profile_ratio(kernel, mid) - ratio
        if (fm > 0.0) == (flo > 0.0):
            lo, flo = mid, fm
        else:
            hi = mid
    converged = 0.5 * (lo + hi)
    if length_is_transform:
        lobe_right = abs(lobe(kernel, 1.0 - converged))
        if lobe_right > 1e-12:
            fitted = m_right / (0.5 * len(re) * lobe_right)
    return clamp_delta(converged, clamp), fitted


# ----------------------------------------------------------------------
# the marker twins
# ----------------------------------------------------------------------

def read_old(spec, marker_hz):
    """The twin of SpectrumMarkers.Read — the CURRENT law (nearest bin,
    clamped to the span)."""
    length = len(spec["amps"])
    bwhz = spec["bw"]
    b = int(round(marker_hz / bwhz))
    b = max(0, min(length - 1, b))
    return dict(snapped_hz=b * bwhz, db=spec["db"][b], amp=spec["amps"][b],
                refined=False, refined_hz=None, refined_db=None, refined_amp=None)


def is_local_max(amps, k):
    """FFTA's own law (ffta_peak.c / FftPeakDetector.IsLocalMax)."""
    if k <= 0 or k + 1 >= len(amps):
        return False
    return amps[k] >= amps[k - 1] and amps[k] > amps[k + 1]


def analyzer_f0(spec, method):
    """The twin of MeasureCore's own f0 path (the numbers the Measurement
    panel and the auto chips ride): the global peak + the estimator."""
    amps, re, im = spec["amps"], spec["re"], spec["im"]
    half = len(amps) - 1
    peak_k = -1
    peak = 0.0
    for k in range(1, half):
        if amps[k] > peak:
            peak, peak_k = amps[k], k
    if peak_k < 1 or peak <= 0:
        return None
    used = method
    if method == "WindowMatched":
        delta, fitted = estimate_delta_window_matched(re, im, peak_k, spec["coefficients"])
        if fitted > 0:
            return dict(hz=(peak_k + delta) * spec["bw"], amp=fitted, used=used, delta=delta)
        delta = estimate_delta(re, im, amps, peak_k, "Jacobsen")
        return dict(hz=(peak_k + delta) * spec["bw"], amp=amps[peak_k], used="Jacobsen", delta=delta)
    delta = estimate_delta(re, im, amps, peak_k, method)
    amp = amps[peak_k]
    if method == "Parabolic":
        amp = parabolic_amplitude(amps[peak_k - 1], amps[peak_k], amps[peak_k + 1], delta)
    return dict(hz=(peak_k + delta) * spec["bw"], amp=amp, used=used, delta=delta)


def read_refined(spec, marker_hz, method):
    """The twin of SpectrumMarkers.ReadRefined — F-09's law."""
    r = read_old(spec, marker_hz)
    if method == "None":
        return r                                    # no estimator exists
    amps = spec["amps"]
    length = len(amps)
    b = int(round(marker_hz / spec["bw"]))
    b = max(0, min(length - 1, b))
    # the local-max window (the estimator's own ±1): the marker's bin
    # first, else the strongest valid neighbour
    peak_k = -1
    if is_local_max(amps, b):
        peak_k = b
    else:
        for c in (b - 1, b + 1):
            if is_local_max(amps, c) and (peak_k < 0 or amps[c] > amps[peak_k]):
                peak_k = c
    if peak_k < 1:
        return r                                    # the honesty gate
    re, im = spec["re"], spec["im"]
    if method == "WindowMatched":
        delta, fitted = estimate_delta_window_matched(re, im, peak_k, spec["coefficients"])
        if fitted > 0:
            amp = fitted
        else:
            delta = estimate_delta(re, im, amps, peak_k, "Jacobsen")
            amp = amps[peak_k]
    else:
        delta = estimate_delta(re, im, amps, peak_k, method)
        amp = amps[peak_k]
        if method == "Parabolic":
            amp = parabolic_amplitude(amps[peak_k - 1], amps[peak_k], amps[peak_k + 1], delta)
    db = 20.0 * math.log10(amp) if amp > 0 else DB_FLOOR
    if db < DB_FLOOR:
        db = DB_FLOOR
    r["refined"] = True
    r["refined_hz"] = (peak_k + delta) * spec["bw"]
    r["refined_db"] = db
    r["refined_amp"] = amp
    return r


def label(mode, r):
    """The twin of the UI's marker line: the label NAMES the contract —
    the refined line carries the «·ref» mark, the bin line none."""
    if mode == "bin" or not r["refined"]:
        return "M1 %.4gHz %.1fdB" % (r["snapped_hz"], r["db"])
    return "M1 %.4gHz %.1fdB ·ref" % (r["refined_hz"], r["refined_db"])


# ----------------------------------------------------------------------
# the proofs
# ----------------------------------------------------------------------

def main():
    # the analyzer's own bench class: a 50 Hz tone at 10 kS/s, N=4096
    # sits at bin 20.48 — the scalloping case the R270/R272 rounds lived on
    n = 4096
    fs = 10000.0
    bw = fs / n
    true_bins = 20.48
    f_true = true_bins * bw          # exactly 50.0 Hz
    t = np.arange(n)
    x = np.sin(2.0 * math.pi * f_true * t / fs)   # 1.0 Vpeak
    spec = spectrum(x, HANN)
    spec["bw"] = bw

    peak_bin = 20                    # the tone's peak bin
    marker_hz = peak_bin * bw        # a marker placed on the tone

    # F1 — THE DESIGN LIMIT QUANTIFIED: the manual marker (raw) and the
    # analyzer's own numbers (refined) disagree about the SAME tone —
    # two contracts on one chart.
    raw = read_old(spec, marker_hz)
    refined_panel = analyzer_f0(spec, "WindowMatched")
    gap_db = refined_panel["db"] if "db" in refined_panel else 20 * math.log10(refined_panel["amp"])
    gap_db = 20.0 * math.log10(refined_panel["amp"]) - 20.0 * math.log10(raw["amp"])
    check("F1 the audit's design limit quantified: on the 20.48-bin bench tone "
          "the manual marker reads the scalloped RAW bin (%.3f of the truth) "
          "while the analyzer's panel reads the lobe fit (%.3f) — a %.2f dB "
          "gap between two chips about the SAME tone"
          % (raw["amp"], refined_panel["amp"], gap_db),
          abs(refined_panel["amp"] - 1.0) < 0.02 and raw["amp"] < 0.92 and gap_db > 0.5,
          "raw %.4f V / fit %.4f V / f raw %.2f Hz vs fit %.2f Hz (true %.2f)"
          % (raw["amp"], refined_panel["amp"], raw["snapped_hz"], refined_panel["hz"], f_true))

    # F2 — THE PARITY LAW: the refined marker == the analyzer's own
    # numbers, bit-for-bit, on every estimator (the marker on the peak
    # refines the same peak the analyzer's f0 path refines).
    for method in ("WindowMatched", "Parabolic", "Jacobsen", "QuinnSecond"):
        r = read_refined(spec, marker_hz, method)
        a = analyzer_f0(spec, method)
        same = (r["refined"]
                and abs(r["refined_hz"] - a["hz"]) < 1e-12
                and abs(r["refined_amp"] - a["amp"]) < 1e-12)
        check("F2 the refined marker rides the analyzer's OWN numbers "
              "bit-for-bit (%s: f %.4f Hz, amp %.6f)" % (method, a["hz"], a["amp"]),
              same,
              "marker %.6f / panel %.6f" % (r["refined_hz"], a["hz"]))

    # F3 — THE AMPLITUDE CONTRACTS (the analyzer's own per-method law)
    r_wm = read_refined(spec, marker_hz, "WindowMatched")
    r_pa = read_refined(spec, marker_hz, "Parabolic")
    r_ja = read_refined(spec, marker_hz, "Jacobsen")
    r_no = read_refined(spec, marker_hz, "None")
    check("F3 the amplitude contracts: WindowMatched = the lobe fit's scale "
          "(%.4f, the TRUE tone); Parabolic = the parabola's corrected "
          "amplitude (%.4f, >= the raw %.4f); Jacobsen = the frequency "
          "refined, the amplitude RAW (bit-equal to the bin); None = NO "
          "refinement (Refined false — never a fabricated value)"
          % (r_wm["refined_amp"], r_pa["refined_amp"], raw["amp"]),
          abs(r_wm["refined_amp"] - 1.0) < 0.02
          and r_pa["refined_amp"] > raw["amp"]
          and r_ja["refined_amp"] == raw["amp"]
          and abs(r_ja["refined_hz"] - f_true) < 0.75 * bw   # the classic estimators' documented window bias (R270's own verdict — the reason WindowMatched is the default)
          and not r_no["refined"],
          "WM f %.3f / Par f %.3f / Jac f %.3f (true %.3f)"
          % (r_wm["refined_hz"], r_pa["refined_hz"], r_ja["refined_hz"], f_true))

    # F3b — the skirt marker: a marker ONE BIN off the peak still reads
    # the tone (the estimator's own ±1 window)
    skirt = read_refined(spec, (peak_bin + 1) * bw, "WindowMatched")
    check("F3b the skirt marker: one bin off the peak, the marker still "
          "reads the tone (the estimator's own ±1 window)",
          skirt["refined"] and abs(skirt["refined_hz"] - r_wm["refined_hz"]) < 1e-12
          and abs(skirt["refined_amp"] - r_wm["refined_amp"]) < 1e-12,
          "skirt refined to the same tone (%.4f Hz)" % skirt["refined_hz"])

    # F4 — THE HONESTY GATE: no local max in the ±1 window → the plain
    # bin readout, Refined false (grass, a slope, the DC bin, the last
    # bin, and a peak two bins away — outside the window)
    ramp = np.arange(1, 65, dtype=float)         # a strict slope: no local max
    spec_ramp = dict(n=128, re=np.zeros(65), im=np.zeros(65),
                     amps=ramp, db=np.zeros(65), bw=1.0, coefficients=HANN)
    g_slope = read_refined(spec_ramp, 30.0, "WindowMatched")
    grass = np.full(65, 0.01)
    rng = np.random.default_rng(907)
    grass += rng.uniform(0, 1e-6, 65)            # flat + epsilon: plateau, no strict max
    spec_grass = dict(n=128, re=np.zeros(65), im=np.zeros(65),
                      amps=grass, db=np.zeros(65), bw=1.0, coefficients=HANN)
    g_grass = read_refined(spec_grass, 30.0, "WindowMatched")
    g_dc = read_refined(spec, 0.0, "WindowMatched")
    g_last = read_refined(spec, (n // 2) * bw, "WindowMatched")
    far = np.zeros(65)
    far[10] = 1.0                                # a peak TWO bins from the marker at 13
    spec_far = dict(n=128, re=np.zeros(65), im=np.zeros(65),
                    amps=far, db=np.zeros(65), bw=1.0, coefficients=HANN)
    g_far = read_refined(spec_far, 13.0, "WindowMatched")
    check("F4 the honesty gate: a marker with no local max in its ±1 window "
          "(a slope, a plateau, the DC bin, the last bin, a peak two bins "
          "away) reads the plain BIN — Refined false, never a fabricated "
          "value",
          all(not g["refined"] for g in (g_slope, g_grass, g_dc, g_last, g_far))
          and g_slope["snapped_hz"] == 30.0 and g_far["snapped_hz"] == 13.0,
          "every gate case fell back to the bin readout")

    # F5 — THE REGRESSION + THE LABEL LAW: the bin mode is bit-identical
    # to the old law (the raw fields NEVER touched by refinement), and
    # the label names the contract
    r_bin_mode = read_old(spec, marker_hz)
    r_ref_mode = read_refined(spec, marker_hz, "WindowMatched")
    regression_pure = (r_ref_mode["snapped_hz"] == r_bin_mode["snapped_hz"]
                       and r_ref_mode["db"] == r_bin_mode["db"]
                       and r_ref_mode["amp"] == r_bin_mode["amp"])
    label_bin = label("bin", r_ref_mode)
    label_ref = label("refined", r_ref_mode)
    label_gate = label("refined", g_grass)
    check("F5 the regression is pure (the raw fields untouched — SnappedHz/"
          "Db/Amplitude identical in both modes) and the label NAMES the "
          "contract: «·ref» present iff refined, absent in bin mode and at "
          "the gate",
          regression_pure
          and label_bin == "M1 %.4gHz %.1fdB" % (r_bin_mode["snapped_hz"], r_bin_mode["db"])
          and label_ref.endswith("·ref") and not label_bin.endswith("·ref")
          and not label_gate.endswith("·ref"),
          "bin mode: %s / refined: %s / gate: %s" % (label_bin, label_ref, label_gate))

    # F6 — THE DELTA rides the SHOWN numbers: both ends refined → the
    # refined delta (the true tone spacing); any end unrefined → the bin
    # delta, signs preserved
    f2_bins = 40.48
    f2_true = f2_bins * bw
    x2 = x + 0.5 * np.sin(2.0 * math.pi * f2_true * t / fs)
    spec2 = spectrum(x2, HANN)
    spec2["bw"] = bw
    m1 = read_refined(spec2, 20 * bw, "WindowMatched")
    m2 = read_refined(spec2, 40 * bw, "WindowMatched")
    both_refined_dhz = (m2["refined_hz"] if m2["refined"] else m2["snapped_hz"]) \
        - (m1["refined_hz"] if m1["refined"] else m1["snapped_hz"])
    mixed = read_refined(spec2, 5 * bw, "WindowMatched")     # grass: unrefined
    mixed_dhz = (m2["refined_hz"] if m2["refined"] else m2["snapped_hz"]) \
        - (mixed["refined_hz"] if mixed["refined"] else mixed["snapped_hz"])
    check("F6 the delta rides the SHOWN numbers: both ends refined → the "
          "refined delta (%.3f Hz, the true spacing %.3f); an unrefined end "
          "→ the bin delta (%s), signs preserved",
          m1["refined"] and m2["refined"]
          and abs(both_refined_dhz - (f2_true - f_true)) < 0.05
          and not mixed["refined"]
          and abs(mixed_dhz - ((m2["refined_hz"] if m2["refined"] else m2["snapped_hz"]) - 5 * bw)) < 1e-9,
          "refined delta %.3f / mixed delta %.3f" % (both_refined_dhz, mixed_dhz))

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
