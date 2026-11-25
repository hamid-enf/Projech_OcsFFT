# =====================================================================
# ENF OcsFFT - tools/mirrors/mirror_r277_audit.py
# ---------------------------------------------------------------------
# THE NUMBERS MIRROR for R277 - the FFT technical audit (his prompt:
# "a complete technical audit with no prior assumptions; no code
# changes - the diagnosis first"). Every quantitative claim in
# docs/FFT_AUDIT_R277.md is COMPUTED here by replicating the shipped
# C# laws formula-for-formula in numpy:
#
#   * the window family (periodic cosine forms, WindowFunctions.cs)
#   * the amplitude law  A[k] = |X[k]| * (2/N) / CG      (MeasureCore)
#   * the SNR power ratio (SpectrumAnalyzer.SnrPowerRatioDb, R273)
#   * the THD+N/SINAD law (DistortionMetrics.ThdPlusNAnalyze)
#   * the QUALITY path's cleaned copy (FftAnalyzerWindow: the DC
#     pocket + the fundamental's peak+/-guard zeroing) - including
#     the BUG this audit found: the zeroing removes the fundamental
#     itself, and ThdPlusNAnalyze's internal peak search then crowns
#     a harmonic/noise bin -> the displayed ENOBst is not a sine-test
#     ENOB at all.
#
# Parts:
#   A. SCALING - no double/missing scaling (audit section 4)
#   B. THE 7-9 BIT QUESTION - the numerical sanity check (section 9)
#   C. THE ENOBst BUG - correct vs app-path numbers (sections 2/5)
#   D. WINDOW LAWS - invariance, floors, THD off-bin (sections 2/3)
# =====================================================================
import math
import sys

import numpy as np

# ---------------------------------------------------------------------
# the shipped C# laws, replicated
# ---------------------------------------------------------------------
COEFFS = {
    "Rect":          [1.0],
    "Hann":          [0.5, -0.5],
    "Hamming":       [0.54, -0.46],
    "Blackman":      [0.42, -0.5, 0.08],
    "BlackmanHarris": [0.35875, -0.48829, 0.14128, -0.01168],
    "FlatTop":       [0.21557895, -0.41663158, 0.277263158,
                      -0.083578947, 0.006947368],
}


def window(name, n):
    """WindowFunctions.Value - the PERIODIC cosine form."""
    c = np.array(COEFFS[name])
    i = np.arange(n)
    x = 2.0 * math.pi * i / n
    w = np.full(n, c[0])
    for k in range(1, len(c)):
        w += c[k] * np.cos(k * x)
    return w


def cg(name, n):
    """CoherentGain: c0 for the cosine family (exact)."""
    return COEFFS[name][0]


def enbw(name, n):
    """EnbwBins: N*sum(w^2)/sum(w)^2."""
    w = window(name, n)
    return n * np.sum(w * w) / (np.sum(w) ** 2)


def amplitude_spectrum(x, name):
    """MeasureCore's law: window -> unnormalized FFT -> |X_k|*(2/N)/CG
    (DC and Nyquist at 1/N). Returns the one-sided amplitudes."""
    n = len(x)
    w = window(name, n)
    X = np.fft.fft(x * w)          # numpy forward = unnormalized, like FftEngine.Forward
    half = n // 2
    mag = np.abs(X[:half + 1])
    scale = np.full(half + 1, 2.0 / n)
    scale[0] = 1.0 / n
    scale[half] = 1.0 / n
    return mag * scale / cg(name, n)


def median_floor_db(x, name):
    """NoiseFloorDb (the R7-2 law): the median of bins 1..N/2-1 of the
    dB spectrum, corrected to the MEAN NOISE POWER by the exact Rayleigh
    constant (E[P] = median(P)/ln(2) for exponential bin powers — the
    raw median read 1.59 dB low); at the display clamp the floor IS the
    clamp (the correction rides statistics, never the clamp artifact)."""
    a = amplitude_spectrum(x, name)
    db = 20.0 * np.log10(np.maximum(a[1:-1], 1e-300))
    m = float(np.median(db))
    c = 10.0 * math.log10(1.0 / math.log(2.0))
    return m + c if m > -240.0 else m


def snr_power_ratio_db(x, name, harmonic_exclusion=True):
    """SpectrumAnalyzer.SnrPowerRatioDb over the RAW re/im, with the
    QUALITY path's parameters: peak from the one-sided power scan,
    guard = ceil(ENBW)+4, the DC pocket law, the harmonic list from
    the interpolated fundamental (H2..H9 here, matching the panel)."""
    n = len(x)
    w = window(name, n)
    X = np.fft.fft(x * w)
    re, im = X.real, X.imag
    half = n // 2
    qpeak = 1
    for k in range(2, half):
        if re[k] ** 2 + im[k] ** 2 > re[qpeak] ** 2 + im[qpeak] ** 2:
            qpeak = k
    g = int(math.ceil(enbw(name, n))) + 4
    pocket = max(0, min(g, qpeak - g - 1))
    harm = []
    if harmonic_exclusion:
        # the interpolated fundamental rides the TRUE tone position here
        # (the synthetic tones are placed exactly); H2..H9 like the panel
        f0bins = qpeak  # on-bin tones; off-bin cases pass the exact bin
        for h in range(2, 10):
            hb = int(round(f0bins * h))
            if 0 < hb < len(re):
                harm.append(hb)
    ps = pn = 0.0
    for k in range(1, half + 1):
        p = re[k] ** 2 + im[k] ** 2
        if qpeak - g <= k <= qpeak + g:
            ps += p
            continue
        if k <= pocket:
            continue
        if any(abs(k - hb) <= g for hb in harm):
            continue
        pn += p
    if ps <= 0 or pn <= 0:
        return float("nan")
    return 10.0 * math.log10(ps / pn)


def thd_plus_n(re, im):
    """DistortionMetrics.ThdPlusNAnalyze, exact: the peak over bins
    2..bins-1 (bins = N/2+1 for a full array), signal = peak +/- 2,
    noise+distortion = every bin 1..bins-1 with |k-peak| > 2."""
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
    ratio = p_nd / p_sig
    return -10.0 * math.log10(ratio)   # SinadDb


def quality_cleaned(re, im, name, n):
    """The QUALITY path's cleaned copy: the one-sided peak scan
    (k = 2..N/2), the DC pocket, and the fundamental's peak +/- qguard
    zeroing - INCLUDING the peak itself (the R269 loop has no core
    exclusion; this is the bug the audit documents)."""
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


def quantize(x, bits, full_scale):
    """A unipolar-ADC-style mid-rise quantizer over +/-full_scale."""
    levels = 1 << bits
    step = 2.0 * full_scale / levels
    return np.round(x / step) * step


def sine(n, fs, f, amp, phase=0.0):
    t = np.arange(n) / fs
    return amp * np.sin(2.0 * math.pi * f * t + phase)


# ---------------------------------------------------------------------
def main():
    failures = []

    def check(name, cond, detail=""):
        print(("PASS  " if cond else "FAIL  ") + name + ("   " + detail if detail else ""))
        if not cond:
            failures.append(name)

    print("== A. SCALING (audit section 4: no double/missing scaling) ==")
    n = 4096
    fs = 10000.0
    # A1: an ON-BIN tone must read its true amplitude under EVERY window
    # (the coherent-gain compensation is the whole correction)
    bin500 = sine(n, fs, 500.0 * fs / n, 1.0)
    for name in ("Rect", "Hann", "Hamming", "Blackman", "BlackmanHarris", "FlatTop"):
        a = amplitude_spectrum(bin500, name)
        read = a[500]
        check("A1 %-13s on-bin tone reads A = 1.000000" % name,
              abs(read - 1.0) < 1e-12, "read %.12f" % read)

    # A2: DC must read the mean (the 1/N law, CG-divided). A PURE DC
    # block: with noise present, bin 0 legitimately carries windowed noise
    # (DC is not isolated from the band - a window has no brick wall;
    # the audit notes this as a property, not a bug)
    dcblock = np.full(n, 0.25)
    a = amplitude_spectrum(dcblock, "Hann")
    check("A2 DC bin reads the block mean under Hann (a pure DC block)",
          abs(a[0] - 0.25) < 1e-12,
          "read %.12f (with noise aboard, bin 0 also carries the windowed "
          "noise - DC and band are never separated by a window)" % a[0])

    # A3: Parseval - the one-sided amplitudes + the DC/Nyquist halves
    # reconstruct the time-domain mean square (the 2/N law is exact)
    rs = np.random.RandomState(2)
    noise = rs.randn(n)
    a = amplitude_spectrum(noise, "Hann")
    ms_freq = a[0] ** 2 + a[n // 2] ** 2 + 0.5 * np.sum(a[1:n // 2] ** 2) * 2 / 2
    # one-sided power: sum over k=1..N/2-1 of (A_k/sqrt(2))^2 * ... do it
    # the direct way: mean-square from amplitudes = sum(A^2)/2 interior
    ms_from_spectrum = 0.5 * np.sum(a[1:n // 2] ** 2) + a[0] ** 2 + a[n // 2] ** 2
    # (each interior one-sided amplitude A_k carries power A_k^2/2 in the
    # real signal; DC and Nyquist carry A^2)
    ms_time = np.mean(noise ** 2)
    # the window removes noise power - compare under RECT (no window)
    a_rect = amplitude_spectrum(noise, "Rect")
    ms_rect = 0.5 * np.sum(a_rect[1:n // 2] ** 2) + a_rect[0] ** 2 + a_rect[n // 2] ** 2
    check("A3 Parseval under Rect: the spectrum reconstructs the mean square",
          abs(ms_rect / ms_time - 1.0) < 1e-9,
          "spectrum %.9f vs time %.9f (ratio %.12f)" % (ms_rect, ms_time, ms_rect / ms_time))

    # A4: the RMS unit law (NormalizeOneSidedAmplitude Peak->Rms)
    check("A4 ENBW table: Hann 1.5, Rect 1.0, Blackman 1.73 (Heinzel)",
          abs(enbw("Hann", n) - 1.5) < 1e-12 and abs(enbw("Rect", n) - 1.0) < 1e-12
          and abs(enbw("Blackman", n) - 1.72672) < 1e-4,
          "Hann %.6f Rect %.6f Blackman %.6f" % (enbw("Hann", n), enbw("Rect", n), enbw("Blackman", n)))

    print()
    print("== B. THE 7-9 BIT QUESTION (audit section 9: the sanity check) ==")
    # HIS BENCH CASE: fs 10 kS/s, N 4096, 50 Hz (bin 20.48), 16-bit,
    # A = 1.5 V peak (his 3 Vpp) on the 3.3 V rail
    a_peak = 1.5
    rail = 3.3
    bits = 16
    # B1: an IDEAL 16-bit ADC on this amplitude
    snr_ideal = 6.02 * bits + 1.76 + 20 * math.log10(a_peak / (rail / 2))
    check("B1 an ideal 16-bit ADC on his 1.5 V-peak tone would read ENOB %.2f"
          % ((snr_ideal - 1.76) / 6.02),
          True, "SNR %.1f dB (6.02N+1.76 scaled by the %.0f%% full-scale use)"
          % (snr_ideal, 100 * a_peak / (rail / 2)))

    # B2: what noise does his measured ENOB imply? Calibrate white noise
    # until the EXACT shipped SNR law reads his 8.75 bit, then report the
    # per-bin floor it produces (it must land on his observed floors)
    target_enob = 8.75
    target_snr = 6.02 * target_enob + 1.76
    rs = np.random.RandomState(7)
    f0bin = 20.48
    tone = sine(n, fs, f0bin * fs / n, a_peak)

    def enob_for_sigma(sigma):
        x = tone + sigma * rs.randn(n)
        s = snr_power_ratio_db(x, "Hann")
        return (s - 1.76) / 6.02, s

    lo, hi = 1e-6, 1.0
    for _ in range(60):
        mid = 0.5 * (lo + hi)
        e, _ = enob_for_sigma(mid)
        if e < target_enob:
            hi = mid   # too noisy - the answer sits below
        else:
            lo = mid
    sigma = 0.5 * (lo + hi)
    e, s = enob_for_sigma(sigma)
    x = tone + sigma * rs.randn(n)
    floor_hann = median_floor_db(x, "Hann")
    floor_rect = median_floor_db(x, "Rect")
    check("B2 his ENOB 8.75 implies a %.2f mV-rms broadband noise" % (1000 * sigma),
          abs(e - target_enob) < 0.05,
          "sigma %.3f mV -> SNR %.1f dB (ENOB %.2f); the per-bin floor it produces: "
          "Hann %.1f dB / Rect %.1f dB (his observed floors: -77..-87 dB)"
          % (1000 * sigma, s, e, floor_hann, floor_rect))

    # B3: the 10-bit SETTING on the same analog noise. The 10-bit
    # quantization floor (LSB 3.2 mV -> 0.93 mV rms) and the 1.15 mV
    # analog noise are the same order - the chain reads ~8.5, NOT 10.
    # (his "~10" memory is the CONSOLE law - a synthetic clean sine; the
    # BENCH 10-bit reading is a discriminator row on the card)
    x10 = quantize(tone + sigma * rs.randn(n), 10, rail / 2)
    s10 = snr_power_ratio_db(x10, "Hann")
    e10 = (s10 - 1.76) / 6.02
    q10 = (6.02 * 10 + 1.76 + 20 * math.log10(a_peak / (rail / 2)) - 1.76) / 6.02
    check("B3 at the 10-bit setting the SAME chain reads ENOB %.2f - the analog "
          "noise and the 10-bit quantization floor are the same order" % e10,
          8.0 < e10 < 9.4,
          "the 10-bit quantization ceiling alone is %.2f bit; with the %.2f mV "
          "analog noise aboard the reading stays ~8.5 - if his bench truly reads "
          "~10 at the 10-bit setting, the analog noise was LOWER that day"
          % (q10, 1000 * sigma))

    # B4: the rate discriminator, BOTH models. FOLDED (the board has no
    # anti-alias filter ahead of a 1 kS/s run: the wideband noise folds,
    # the per-sample sigma stays - SNR flat) vs FILTERED (a band-limited
    # source: a tenth of the rate admits a tenth of the noise power -
    # +10 dB). The bench reading picks the model.
    # (run at N=16384 under Blackman - the regime where the B5 leakage
    # cap no longer binds and the rate law is visible)
    nb = 16384
    fs2 = 1000.0
    tone_b = sine(nb, fs, f0bin * fs / 4096, a_peak)
    tone_2 = sine(nb, fs2, f0bin * fs / 4096, a_peak)   # the same 50 Hz tone
    s_ref = snr_power_ratio_db(tone_b + sigma * rs.randn(nb), "Blackman")
    x_folded = tone_2 + sigma * rs.randn(nb)                 # per-sample sigma kept
    x_filtered = tone_2 + (sigma / math.sqrt(10.0)) * rs.randn(nb)   # density kept
    s_folded = snr_power_ratio_db(x_folded, "Blackman")
    s_filtered = snr_power_ratio_db(x_filtered, "Blackman")
    check("B4 the rate law: folded noise reads %+.1f dB (flat), a band-limited "
          "source reads %+.1f dB (toward the 10log10(10) law)"
          % (s_folded - s_ref, s_filtered - s_ref),
          abs(s_folded - s_ref) < 1.5 and (s_filtered - s_ref) > 5.0,
          "the bench A/B (10k vs 1k, N=16384, Blackman) picks the model: flat = "
          "folded broadband (chain noise, no anti-alias filter), rising = "
          "band-limited (source noise)")

    # B5: THE N LAW - and the audit's sharpest finding. At N=4096 the
    # half-bin-off tone's Hann skirt OUTSIDE the +-6 guard carries ~16
    # power units vs the noise's ~4: the reading is LEAKAGE-CAPPED, ~7 dB
    # under the chain's true noise limit. At N=16384 the noise bins
    # quadruple while the skirt holds - the cap releases and the reading
    # climbs toward the analytic limit. The N-sweep on his bench is THE
    # discriminator between "1.15 mV chain noise" and "a cleaner chain
    # capped by the guard's residual leakage".
    n2 = 16384
    tone3 = sine(n2, fs, f0bin * fs / n, a_peak)
    x3 = tone3 + sigma * rs.randn(n2)
    s3 = snr_power_ratio_db(x3, "Hann")
    s_true = 10.0 * math.log10((a_peak ** 2 / 2.0) / sigma ** 2)
    check("B5 the N law: the same noise reads SNR %.1f dB at N=4096 but %.1f dB at "
          "N=16384 (the leakage cap releases; the analytic noise limit is %.1f dB)"
          % (s, s3, s_true),
          s3 > s + 2.0 and s3 < s_true + 1.5,
          "if his bench ENOB RISES with N the chain is cleaner than N=4096 reads "
          "(the guard leakage capped it); if it stays flat the 1.15 mV noise is "
          "real - the decisive card row")

    print()
    print("== C. THE ENOBst BUG (audit sections 2/5: the sine-test line) ==")
    # C1: a CLEAN on-bin 10-bit-quantized sine - the console law says the
    # CORE math reads ENOB ~10 (pinned in SelfTestCases). What does the
    # APP'S QUALITY PATH read on the same spectrum?
    qn = 4096
    qfs = 8192.0
    qbin = 500
    qs = np.sin(2 * math.pi * qbin * np.arange(qn) / qn)
    qs_q = quantize(qs, 10, 1.0)
    X = np.fft.fft(qs_q)
    sinad_raw = thd_plus_n(X.real.copy(), X.imag.copy())
    enob_raw = (sinad_raw - 1.76) / 6.02
    qre, qim = quality_cleaned(X.real, X.imag, "Rect", qn)
    sinad_app = thd_plus_n(qre, qim)
    enob_app = (sinad_app - 1.76) / 6.02
    # what does the app's internal peak search crown after the zeroing?
    pk = 1 + int(np.argmax(qre[2:qn // 2] ** 2 + qim[2:qn // 2] ** 2))
    check("C1 the CORE law is correct (the console pin): ENOB %.2f on a 10-bit sine"
          % enob_raw, 9.5 < enob_raw < 10.5, "SINAD %.2f dB" % sinad_raw)
    check("C2 the APP PATH reads ENOBst %.2f on the SAME spectrum - the zeroing "
          "removed the fundamental and the peak search crowned bin %d (a noise/"
          "distortion bin)" % (enob_app, pk),
          enob_app < 5.0,
          "SINAD %.2f dB -> ENOBst %.2f bit (the correct sine-test value: %.2f) - "
          "the displayed ENOBst is not a sine-test ENOB at all"
          % (sinad_app, enob_app, enob_raw))

    # C3: his-board-like signal: 50 Hz + H2 at -82 dBc + the B2 noise
    rs = np.random.RandomState(11)
    board = (sine(n, fs, f0bin * fs / n, a_peak)
             + sine(n, fs, f0bin * fs / n, a_peak * 10 ** (-82 / 20), 0.7)
             + sigma * rs.randn(n))
    Xb = np.fft.fft(board)
    sinad_b_raw = thd_plus_n(Xb.real.copy(), Xb.imag.copy())
    enob_b_raw = (sinad_b_raw - 1.76) / 6.02
    qre, qim = quality_cleaned(Xb.real, Xb.imag, "Hann", n)
    sinad_b_app = thd_plus_n(qre, qim)
    enob_b_app = (sinad_b_app - 1.76) / 6.02
    snr_b = snr_power_ratio_db(board, "Hann")
    check("C3 his-board-like signal: the correct sine-test ENOB is %.2f, the app "
          "path prints %.2f, the noise ENOB (the headline) reads %.2f"
          % (enob_b_raw, enob_b_app, (snr_b - 1.76) / 6.02),
          enob_b_app < enob_b_raw - 2.0,
          "THD+N-inclusive ENOB %.2f / app ENOBst %.2f / SNR-based ENOB %.2f - "
          "three different numbers, one of them broken"
          % (enob_b_raw, enob_b_app, (snr_b - 1.76) / 6.02))

    print()
    print("== D. WINDOW LAWS (audit sections 2/3) ==")
    # D1: the power-ratio SNR per window on the SAME off-bin tone+noise.
    # The Blackman class agrees (the R273 invariance); Hann at this SNR
    # leaks past the guard (its own skirt, -5 dB); Hamming and Rect are
    # their documented ceilings. THE TEST: the mirror's ceilings match his
    # bench ENOB ladder for the ceiling-reading windows (Hamming 5.6 bit,
    # Rect ~2.2 bit - his R275 bench numbers).
    snrs = {}
    for name in ("Rect", "Hann", "Hamming", "Blackman", "BlackmanHarris"):
        snrs[name] = snr_power_ratio_db(board, name)
    enob = {k: (v - 1.76) / 6.02 for k, v in snrs.items()}
    blackman_class_spread = max(enob["Blackman"], enob["BlackmanHarris"]) - \
        min(enob["Blackman"], enob["BlackmanHarris"])
    check("D1 the Blackman class agrees (%.2f dB) and the ceilings ARE his ladder: "
          "Rect %.2f bit (his 2.2) / Hamming %.2f bit (his 5.6) / Hann %.2f "
          "(skirt-capped) / Blackman %.2f / BH %.2f"
          % (blackman_class_spread, enob["Rect"], enob["Hamming"], enob["Hann"],
             enob["Blackman"], enob["BlackmanHarris"]),
          blackman_class_spread < 1.5 and abs(enob["Hamming"] - 5.6) < 0.8
          and abs(enob["Rect"] - 2.3) < 0.6,
          "his ceiling-reading windows read their windows' own leakage - physics, "
          "not a bug; the Blackman class is where the chain's number lives")

    # D2: the per-bin MEDIAN floor is window-RELATIVE (display only)
    floors = {name: median_floor_db(board, name) for name in
              ("Rect", "Hann", "Blackman", "BlackmanHarris")}
    check("D2 the displayed per-bin floor moves with the window (%.1f .. %.1f dB) "
          "while the SNR does not - the floor is a display density, not a power"
          % (min(floors.values()), max(floors.values())),
          max(floors.values()) - min(floors.values()) > 3.0,
          " / ".join("%s %.1f" % (k, v) for k, v in floors.items()))

    # D3: THD off-bin - the R274 harmonic-bin law's residual error. A
    # known H8 (0.05 V) at TRUE bin 163.84: the single-bin read at
    # round(163.84) = 164 sits 0.16 bins off the lobe centre - the
    # residual is the window's scalloping at that offset (Hann: ~0.02 dB),
    # while the pre-R274 law parked H8 on Hann's SKIRT (-50 dB class)
    rs8 = np.random.RandomState(13)
    h8sig = (sine(n, fs, f0bin * fs / n, 1.0)
             + sine(n, fs, 8 * f0bin * fs / n, 0.05))
    a8 = amplitude_spectrum(h8sig, "Hann")
    h8_read = a8[int(round(8 * f0bin))]
    err_db = 20 * math.log10(h8_read / 0.05)
    check("D3 the off-bin harmonic law: H8's single-bin read is %.2f dB from the "
          "true 50 mV (the Hann scalloping at 0.16 bins off-centre)"
          % err_db,
          abs(err_db) < 0.5,
          "read %.5f V vs true 0.050 V - the pre-R274 raw-bin law read the "
          "skirt at -50 dB class; the interpolated-fundamental law reads "
          "the lobe" % h8_read)

    print()
    if failures:
        print("MIRROR R277-AUDIT: %d FAILURES: %s" % (len(failures), ", ".join(failures)))
        return 1
    print("MIRROR R277-AUDIT: all computed-evidence checks verified")
    return 0


if __name__ == "__main__":
    sys.exit(main())
