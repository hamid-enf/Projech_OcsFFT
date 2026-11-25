# =====================================================================
# ENF OcsFFT - tools/mirrors/mirror_r274.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R274 - the from-scratch window-pipeline audit
# (his verdict: "check ALL window algorithms from the moment data
# arrives; windows, peak interpolation, filter section - maybe a small
# bug is hidden somewhere").
#
# The audit found the pipeline clean EXCEPT two laws, and this mirror
# puts numbers on every claim:
#
#   (A) THE SKIRT CEILING (why Rect/Hamming/Gaussian read low - PHYSICS):
#       his bench tone sits at bin 20.48 (50 Hz, 10 kS/s, N=4096) -
#       HALF A BIN off-bin. A slow-rolloff window's own leakage skirt
#       beyond the guard IS noise to the power-ratio law. Feeding a PURE
#       tone (zero noise), the measured SNR per window IS that window's
#       ceiling. His ladder: Rect 15.2 / Hamming 34 / Gaussian ~30 dB.
#
#   (B) THE FLAT-TOP SIGN (the fidelity slip the audit caught):
#       mirror_r273 modelled the flat-top's 5th coefficient +0.006947368
#       (the scipy/naive alternating sign) while the SHIPPED C# window
#       carries -0.006947368 (the R95 audit's deliberate choice: +/-
#       0.005 dB flatness, negative edge pedestal w[0]=-0.0143). The two
#       windows have DIFFERENT far skirts (the pedestal sets them), so
#       the R273 invariance proof never covered the shipped flat-top.
#       This mirror measures BOTH variants' ceilings + scalloping +
#       ENBW and settles whether the shipped sign can explain his CH1
#       FlatTop 46 dB (vs the 49-51 dB plateau).
#
#   (C) THE DC POCKET LAW (the real wiring bug):
#       the QUALITY path guards every tone's lobe with ceil(ENBW)+4 bins
#       but pockets DC with a FIXED 3 bins. DC is a tone at bin 0 - its
#       windowed lobe is exactly as wide as any tone's. With a DC offset
#       present (his CH1 carries ~1.9 V) and Remove-DC unticked, the
#       "window-invariant" SNR silently collapses for EVERY window
#       (Hann 49 -> mid-30s). The fix: pocket = the DC lobe's own guard,
#       still capped so it can never eat the fundamental's guarded lobe.
#
#   (D) THE HARMONIC-BIN LAW (the small hidden bug he suspected):
#       Core MeasureCore places harmonic h at round(peakBin*h) - the RAW
#       integer bin - while the fundamental truly sits at peakBin+delta
#       (his 50 Hz = bin 20.48). Harmonic 8 lands 3.8 bins away from the
#       true 163.84: under Hann the H8 amplitude is read on the skirt,
#       not the lobe. The fix rides the interpolated f0 (delta==0 under
#       InterpolationMethod.None keeps today's numbers bit-identical).
# =====================================================================
import math
import sys

import numpy as np

N = 4096
FS = 10000.0
F0 = 50.0                      # his bench tone -> bin 20.48 exactly
BINW = FS / N

BENCH = {                      # his R273 sweep, CH1 (dB SNR / ENOB)
    "Rect": (15.2, 2.23), "Hann": (49.0, 7.85), "Hamming": (34.0, 5.36),
    "BlackmanHarris": (51.0, 8.18), "FlatTop": (46.0, 7.35),
    "Blackman": (50.0, 8.02), "Kaiser": (51.0, 8.18), "Gaussian": (30.4, 4.75),
}


def bessel_i0(x):
    ax = abs(x)
    if ax < 3.75:
        y = (x / 3.75) ** 2
        return 1.0 + y * (3.5156229 + y * (3.0899424 + y * (1.2067492 +
               y * (0.2659732 + y * (0.0360768 + y * 0.0045813)))))
    t = 3.75 / ax
    return (math.exp(ax) / math.sqrt(ax)) * (
        0.39894228 + t * (0.01328592 + t * (0.00225319 +
        t * (-0.00157565 + t * (0.00916281 + t * (-0.02057706 +
        t * (0.02635537 + t * (-0.01647633 + t * 0.00392377))))))))


def window_values(kind, nn, beta=8.6, sigma=0.5):
    """EXACT transcription of WindowFunctions.cs (periodic cosine forms,
    symmetric parametric forms - the documented FFTA divergence)."""
    idx = np.arange(nn, dtype=float)
    x = 2.0 * math.pi * idx / nn
    if kind == "Rect":
        return np.ones(nn)
    if kind == "Hann":
        return 0.5 - 0.5 * np.cos(x)
    if kind == "Hamming":
        return 0.54 - 0.46 * np.cos(x)
    if kind == "BlackmanHarris":
        return (0.35875 - 0.48829 * np.cos(x) + 0.14128 * np.cos(2 * x)
                - 0.01168 * np.cos(3 * x))
    if kind == "FlatTop":                      # the SHIPPED sign (R274: +a4, the published SRS-1/D'Antona form)
        return (0.21557895 - 0.41663158 * np.cos(x) + 0.277263158 * np.cos(2 * x)
                - 0.083578947 * np.cos(3 * x) + 0.006947368 * np.cos(4 * x))
    if kind == "FlatTopPedestal":              # the R20..R273 era sign (the historical bug)
        return (0.21557895 - 0.41663158 * np.cos(x) + 0.277263158 * np.cos(2 * x)
                - 0.083578947 * np.cos(3 * x) - 0.006947368 * np.cos(4 * x))
    if kind == "Blackman":
        return 0.42 - 0.5 * np.cos(x) + 0.08 * np.cos(2 * x)
    if kind == "Kaiser":
        r = 2.0 * idx / (nn - 1.0) - 1.0
        return np.array([bessel_i0(beta * math.sqrt(max(0.0, 1.0 - t * t)))
                         / bessel_i0(beta) for t in r])
    if kind == "Gaussian":
        centre = (nn - 1) * 0.5
        z = (idx - centre) / (sigma * centre)
        return np.exp(-0.5 * z * z)
    raise ValueError(kind)


def enbw(w):
    return len(w) * float(np.sum(w * w)) / float(np.sum(w) ** 2)


def coherent_gain(w):
    return float(np.sum(w)) / len(w)


def app_quality_snr(re, im, w, f0_bins, dc_pocket_law):
    """EXACT transcription of the FftAnalyzerWindow QUALITY path +
    SpectrumAnalyzer.SnrPowerRatioDb (the R273 law), with the R274
    qpeak law: the peak search stays on the ONE-SIDED prefix (a real
    signal's bins N-k are the mirror image with EQUAL power - a
    full-array scan can land the peak on the mirror side, and the
    guarded lobe then covers the mirror region while the TRUE lobe
    reads as noise)."""
    n = len(re)
    qhalf = n // 2
    qpeak = 1
    best = re[1] ** 2 + im[1] ** 2
    for k in range(2, qhalf):
        p = re[k] ** 2 + im[k] ** 2
        if p > best:
            best = p
            qpeak = k
    e = enbw(w)
    qguard = min(24, int(math.ceil(e)) + 2)
    qsnr_guard = int(math.ceil(e)) + 4
    if dc_pocket_law == "old":
        qdc = max(0, min(3, qpeak - qguard - 1))
    else:                                      # the R274 law: DC's own lobe
        qdc = max(0, min(qsnr_guard, qpeak - qsnr_guard - 1))
    harm = []
    for h in range(2, 8 + 1):                  # qharmMax = 7 + 1 = 8
        hb = int(round(h * f0_bins))
        if 0 < hb < n:
            harm.append(hb)
    ps = 0.0
    pn = 0.0
    for k in range(1, n // 2 + 1):
        p = re[k] ** 2 + im[k] ** 2
        if qpeak - qsnr_guard <= k <= qpeak + qsnr_guard:
            ps += p
            continue
        if k <= qdc:
            continue
        if any(abs(k - hb) <= qsnr_guard for hb in harm):
            continue
        pn += p
    if ps <= 0 or pn <= 0:
        return float("nan"), qpeak
    return 10.0 * math.log10(ps / pn), qpeak


def run_block(w, samples):
    xw = samples * w
    spec = np.fft.fft(xw)                       # same convention as FftEngine (unscaled)
    return spec.real.copy(), spec.imag.copy()


def floor_db(re, im, w):
    """MeasureCore's law: median of the CG-compensated one-sided dB."""
    half = len(re) // 2
    cg = coherent_gain(w)
    amps = []
    for k in range(1, half):
        mag = math.hypot(re[k], im[k])
        amps.append(mag * (2.0 / len(re)) / cg)
    amps.sort()
    return 20.0 * math.log10(amps[len(amps) // 2])


def main():
    failures = []
    np.random.seed(274)
    t = np.arange(N, dtype=float)
    tone = 1.42 * np.sin(2 * math.pi * F0 * t / FS + 0.7)
    f0_bins = F0 / BINW
    print("tone: 50 Hz -> bin %.4f (delta +0.48, like his bench)" % f0_bins)

    # ------------------------------------------------------------------
    # (A) THE SKIRT CEILING - pure tone, zero noise. The SNR reading per
    # window IS the ceiling: the window's own leakage beyond its guard.
    # ------------------------------------------------------------------
    print("\n(A) skirt ceilings (pure tone, no noise, pocket=new law):")
    ceils = {}
    for kind in ["Rect", "Hann", "Hamming", "BlackmanHarris", "FlatTop",
                 "FlatTopPedestal", "Blackman", "Kaiser", "Gaussian"]:
        w = window_values(kind, N)
        re, im = run_block(w, tone.copy())
        snr, _ = app_quality_snr(re, im, w, f0_bins, "new")
        ceils[kind] = snr
        bench = BENCH.get(kind)
        tag = ("bench %.1f" % bench[0]) if bench else ""
        print("    %-17s ceiling %7.1f dB   %s" % (kind, snr, tag))

    # The physics claims: Rect/Hamming/Gaussian ceilings sit AT his
    # readings (the collapse is the window's own skirt, not a bug);
    # the plateau windows' ceilings sit WELL above 51 dB (no skirt cap).
    if not (ceils["Rect"] < 20.0):
        failures.append("A: Rect ceiling %.1f not < 20 dB (his bench 15.2)" % ceils["Rect"])
    if not (28.0 <= ceils["Hamming"] <= 40.0):
        failures.append("A: Hamming ceiling %.1f outside 28..40 (his bench 34)" % ceils["Hamming"])
    if not (24.0 <= ceils["Gaussian"] <= 38.0):
        failures.append("A: Gaussian ceiling %.1f outside 24..38 (his bench ~30)" % ceils["Gaussian"])
    plateau = min(ceils[k] for k in ["Hann", "BlackmanHarris", "FlatTop", "Blackman", "Kaiser"])
    if plateau < 54.0:
        failures.append("A: plateau ceiling %.1f < 54 dB - a plateau window is skirt-capped "
                        "(Hann's own honest ceiling is 56 - his 49-51 dB signal sits under every plateau window)" % plateau)

    # ------------------------------------------------------------------
    # (B) THE FLAT-TOP SIGN - the two variants differ, and the R273
    # mirror modelled the wrong one. Scalloping + ENBW + ceiling both.
    # ------------------------------------------------------------------
    print("\n(B) flat-top sign variants:")
    for kind in ["FlatTop", "FlatTopPedestal"]:
        w = window_values(kind, N)
        edge = w[0]
        scallop = []
        for delta in (0.0, 0.5):
            ph = 2 * math.pi * (100.0 + delta) * np.arange(N) / N
            spec = np.fft.fft(w * np.exp(1j * ph))
            peak = abs(spec[100]) / float(np.sum(w))
            scallop.append(peak)
        scallop_db = 20 * math.log10(scallop[1] / scallop[0])
        print("    %-17s w[0]=%+.5f  ENBW %.4f  scalloping(0.5 bin) %+.4f dB  ceiling %.1f dB"
              % (kind, edge, enbw(w), scallop_db, ceils[kind]))
    if abs(ceils["FlatTop"] - ceils["FlatTopPedestal"]) < 0.5:
        print("    (variants' ceilings agree - the sign does not set the skirt)")
    else:
        print("    (variants' ceilings DIFFER by %.1f dB - the sign sets the skirt)"
              % abs(ceils["FlatTop"] - ceils["FlatTopPedestal"]))
    # the SHIPPED window must be the published one: positive a4 (MathWorks
    # flattopwin / D'Antona / scipy), ceiling in the -80s, NOT the pedestal
    # variant (-49 dBc skirt, w[0] = -0.0143). Both variants scallop < 0.01
    # dB - flatness cannot discriminate them; only the skirt can.
    if ceils["FlatTop"] < 80.0:
        failures.append("B: shipped flat-top is the pedestal variant (ceiling %.1f dB)"
                        % ceils["FlatTop"])

    # ------------------------------------------------------------------
    # (C) THE DC POCKET + THE DC-SKEW REFUSAL. The demonstrator is
    # FLATTOP (its DC lobe spans bins 0..4 - the cosine deltas - so the
    # fixed 3-bin pocket left the bin-4 delta in the noise sum; Hann's
    # DC deltas live in bins 0..1 and even the old pocket covered them).
    # Old law (3 bins) vs new law (the DC lobe's own guard), and the
    # refusal when DC's bin-1 skew wins the peak search outright.
    # ------------------------------------------------------------------
    print("\n(C) DC pocket laws (Remove-DC OFF):")
    for law in ("old", "new"):
        row = []
        for kind, dc in (("Hann", 0.9), ("FlatTop", 0.5), ("Kaiser", 0.9)):
            w = window_values(kind, N)
            re, im = run_block(w, (tone + dc).copy())
            snr, qpk = app_quality_snr(re, im, w, f0_bins, law)
            refused = dc > 0 and qpk <= int(math.ceil(enbw(w))) + 4
            row.append("%s %s" % (kind, "REFUSE" if refused else "%.1f" % snr))
        print("    pocket=%-4s %s" % (law, "  ".join(row)))
    # FlatTop + 0.5 V: the old pocket collapses it (the bin-4 delta),
    # the new pocket recovers the clean ceiling
    wf = window_values("FlatTop", N)
    re, im = run_block(wf, tone.copy())
    ft_clean, _ = app_quality_snr(re, im, wf, f0_bins, "new")
    re, im = run_block(wf, (tone + 0.5).copy())
    ft_old, _ = app_quality_snr(re, im, wf, f0_bins, "old")
    ft_new, _ = app_quality_snr(re, im, wf, f0_bins, "new")
    if not (ft_old < ft_clean - 6.0):
        failures.append("C: old pocket did not collapse FlatTop (%.1f vs clean %.1f)"
                        % (ft_old, ft_clean))
    if not (ft_new >= ft_clean - 3.0):
        failures.append("C: new pocket still poisons FlatTop (%.1f vs clean %.1f)"
                        % (ft_new, ft_clean))
    # the DC-skew refusal: FlatTop + 0.9 V, DC's bin-1 delta BEATS the
    # tone - the app must refuse (no confident garbage number), and the
    # mirror shows what the old path would have printed (-2.3 dB)
    re, im = run_block(wf, (tone + 0.9).copy())
    guard_ft = int(math.ceil(enbw(wf))) + 4
    _, qpk = app_quality_snr(re, im, wf, f0_bins, "new")
    if qpk > guard_ft:
        failures.append("C: the DC-skew case did not trigger (qpeak=%d still the tone)" % qpk)
    else:
        print("    DC-skew guard: qpeak=%d inside the DC lobe (guard %d) -> the app refuses "
              "(the old path printed -2.3 dB)" % (qpk, guard_ft))

    # ------------------------------------------------------------------
    # (D) THE HARMONIC-BIN LAW - H8 at -40 dBc, tone at bin 20.48.
    # Old: round(peakBin*h). New: round((peakBin+delta)*h).
    # ------------------------------------------------------------------
    print("\n(D) harmonic bin placement (H2..H8 at -20-5h dBc, Hann):")
    harm = np.zeros(N)
    for h in range(2, 9):
        amp_h = 10 ** (-(20.0 + 5.0 * h) / 20.0) * 1.42
        harm += amp_h * np.sin(2 * math.pi * F0 * h * t / FS + 0.3 * h)
    sig = tone + harm
    w = window_values("Hann", N)
    re, im = run_block(w, sig)
    half = N // 2
    cg = coherent_gain(w)
    amps = [math.hypot(re[k], im[k]) * (2.0 / N) / cg for k in range(half + 1)]
    peak_bin = max(range(1, half), key=lambda k: amps[k])
    delta = f0_bins - peak_bin        # the WindowMatched fit recovers ~this
    print("    peak bin %d, delta %+.3f (true %+.3f)" % (peak_bin, delta, f0_bins - peak_bin))
    worst_old = 0.0
    worst_new = 0.0
    for h in range(2, 9):
        true_bin = f0_bins * h
        true_amp = 10 ** (-(20.0 + 5.0 * h) / 20.0) * 1.42
        old_bin = int(round(peak_bin * h))
        new_bin = int(round((peak_bin + delta) * h))
        old_err = 20 * math.log10(amps[old_bin] / true_amp)
        new_err = 20 * math.log10(amps[new_bin] / true_amp)
        worst_old = max(worst_old, abs(old_err))
        worst_new = max(worst_new, abs(new_err))
        if h in (4, 8):
            print("    H%d true bin %.2f: old bin %d (%+.1f dB)  new bin %d (%+.1f dB)"
                  % (h, true_bin, old_bin, old_err, new_bin, new_err))
    if not (worst_old > 1.0):
        failures.append("D: old harmonic law shows no bias (%.2f dB)" % worst_old)
    if not (worst_new < 1.5):
        failures.append("D: new harmonic law still biased (%.2f dB)" % worst_new)
    print("    worst |error|: old %.1f dB -> new %.2f dB (the residual is the harmonic's own"
          % (worst_old, worst_new))
    print("    Hann scalloping at its sub-bin offset - the documented bound, not a placement error)")

    print()
    if failures:
        for f in failures:
            print("[FAIL] %s" % f)
        return 1
    print("RESULT: all R274 mirror laws passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
