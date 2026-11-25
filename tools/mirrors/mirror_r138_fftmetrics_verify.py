# R138 mirror -- independent verification of FftMetrics' DEFINITIONS
# (the "spectral descriptors" of the V3 adjudication's unexamined
# list; our own audit). Compute's algorithm is ported from
# FftMetrics.cs and its outputs are judged against CLOSED-FORM
# expectations computed straight from the metric definitions on
# hand-built one-sided magnitude fixtures -- the goldens pin FFTA
# parity; this pins physics (THD/SNR/SINAD/ENOB/SFDR/CrestFactor,
# the exclusion law incl. its edge clamps, the ENBW division, the
# full-scale ENOB reference, the status layer, and the lroundf
# half-away bin law).
import math

fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def close(a, b, tol=1e-12):
    return abs(a - b) <= tol * max(1.0, abs(a), abs(b))


def round_away(x):
    return int(math.floor(x + 0.5)) if x >= 0 else -int(math.floor(-x + 0.5))


def db10(x):
    return 10.0 * math.log10(x) if x > 0 else float("-inf")


def db20(x):
    return 20.0 * math.log10(x) if x > 0 else float("-inf")


def compute(mag, harmonics, fund_amp, fund_freq, fs, fft, excl,
            enbw=0.0, fullscale=0.0, harm_count_cfg=0, time=None):
    """The line-for-line port. harmonics: (order, freqHz, ampPeak, found)."""
    df = fs / fft
    spec_len = len(mag)
    nyq = fs * 0.5
    out_of_band = fund_freq < 0 or fund_freq > nyq
    spectrum_invalid = any(math.isnan(m) or math.isinf(m) for m in mag)
    if out_of_band:
        fund_bin = -1
    else:
        fund_bin = min(round_away(fund_freq / df), spec_len - 1)
    harmonic_count = len(harmonics)
    if harm_count_cfg > 0 and harmonic_count > harm_count_cfg:
        harmonic_count = harm_count_cfg
    centres = [0]
    if fund_bin >= 0:
        centres.append(fund_bin)
    for i in range(harmonic_count):
        o, fq, ap, found = harmonics[i]
        if found and 0 <= fq <= nyq:
            centres.append(round_away(fq / df))
    dist_sq = sum(ap * ap for (o, fq, ap, f) in harmonics[:harmonic_count]
                  if o >= 2 and f)
    dist_power = 0.5 * dist_sq
    r = {}
    if out_of_band:
        r["Thd"] = r["ThdPercent"] = r["ThdDb"] = float("nan")
    elif fund_amp > 0:
        r["Thd"] = math.sqrt(dist_sq) / fund_amp
        r["ThdPercent"] = 100.0 * r["Thd"]
        r["ThdDb"] = db20(r["Thd"])
    else:
        r["Thd"], r["ThdPercent"], r["ThdDb"] = 0.0, 0.0, float("-inf")
    excluded = [False] * spec_len
    for c in centres:
        lo = c - excl if c > excl else 0
        hi = c + excl if c + excl < spec_len else spec_len - 1
        for k in range(lo, hi + 1):
            excluded[k] = True
    largest_spur = noise_power = noise_sum = 0.0
    noise_count = 0
    for k in range(1, spec_len):
        if excluded[k]:
            continue
        amp = mag[k]
        noise_power += 0.5 * amp * amp
        noise_sum += amp
        noise_count += 1
        largest_spur = max(largest_spur, amp)
    r["NoiseFloor"] = noise_sum / noise_count if noise_count > 0 else float("nan")
    total_spur = 0.0
    if len(centres) >= 2:
        for k in range(1, spec_len):
            if abs(k - centres[1]) <= excl:
                continue
            total_spur = max(total_spur, mag[k])
    signal_power = 0.5 * fund_amp * fund_amp
    if spectrum_invalid:
        status = "InvalidSpectrum"
    elif spec_len < 2:
        status = "InsufficientBins"
    elif out_of_band:
        status = "OutOfBand"
    elif not (signal_power > 0):
        status = "NoFundamental"
    elif noise_count == 0:
        status = "NoNoiseBins"
    else:
        status = "Valid"
    r["Status"] = status
    if status == "Valid":
        eb = enbw if enbw > 0 else 1.0
        npe = noise_power / eb
        r["Snr"] = db10(signal_power / npe) if npe > 0 else float("inf")
        nd = npe + dist_power
        r["Sinad"] = db10(signal_power / nd) if nd > 0 else float("inf")
        r["Sndr"] = r["Sinad"]
        fs_ref = db20(fullscale / fund_amp) if (fullscale > 0 and fund_amp > 0) else 0.0
        r["Enob"] = ((r["Sinad"] - 1.76 + fs_ref) / 6.02
                     if not math.isinf(r["Sinad"]) else float("inf"))
        r["Sfdr"] = db20(fund_amp / largest_spur) if largest_spur > 0 else float("inf")
        r["SfdrTotal"] = db20(fund_amp / total_spur) if total_spur > 0 else float("inf")
    else:
        for f in ("Snr", "Sinad", "Sndr", "Enob", "Sfdr", "SfdrTotal"):
            r[f] = float("nan")
    r["_noise_count"] = noise_count
    r["_centres"] = centres
    return r


def crest(samples):
    if not samples:
        return 0.0
    rms = math.sqrt(sum(s * s for s in samples) / len(samples))
    return max(abs(s) for s in samples) / rms if rms > 0 else 0.0


# ---- Fixture A: tone + H2(0.05) + H3(0.005) + spur(0.02) + flat floor -----
FFT, FS = 8192, 8192.0
BINS = FFT // 2 + 1
magA = [0.001] * BINS
magA[100], magA[200], magA[300], magA[777] = 1.0, 0.05, 0.005, 0.02
HARMS = [(1, 100.0, 1.0, True), (2, 200.0, 0.05, True), (3, 300.0, 0.005, True)]
A = compute(magA, HARMS, 1.0, 100.0, FS, FFT, excl=2)

thd = math.sqrt(0.05 ** 2 + 0.005 ** 2)
check("A: THD = sqrt(H2^2+H3^2)/A1 (orders>=2 only)",
      close(A["Thd"], thd) and close(A["ThdDb"], 20 * math.log10(thd))
      and close(A["ThdPercent"], 100 * thd), "thd=%.15g" % A["Thd"])
# excluded among k>=1: {1,2} + [98..102] + [198..202] + [298..302] = 2+15
exp_count = (BINS - 1) - 17
check("A: the noise scan counts 4079 bins (DC/fund/H2/H3 groups excluded)",
      A["_noise_count"] == exp_count == 4079)
noise_p = (exp_count - 1) * 0.5 * 0.001 ** 2 + 0.5 * 0.02 ** 2   # the spur IS noise here
check("A: SNR = 10log10(0.5 / sum 0.5 amp^2) (spur bin included in noise)",
      close(A["Snr"], 10 * math.log10(0.5 / noise_p)), "snr=%.12g" % A["Snr"])
nd = noise_p + 0.5 * (0.05 ** 2 + 0.005 ** 2)
sinad = 10 * math.log10(0.5 / nd)
check("A: SINAD = SNDR = 10log10(sig/(noise+dist)); ENOB = (SINAD-1.76)/6.02",
      close(A["Sinad"], sinad) and A["Sndr"] == A["Sinad"]
      and close(A["Enob"], (sinad - 1.76) / 6.02), "sinad=%.12g enob=%.12g" % (A["Sinad"], A["Enob"]))
check("A: SFDR excludes harmonics (spur 0.02 -> 33.979 dB); SfdrTotal sees H2 (26.021 dB)",
      close(A["Sfdr"], 20 * math.log10(1.0 / 0.02))
      and close(A["SfdrTotal"], 20 * math.log10(1.0 / 0.05)))
check("A: NoiseFloor = mean over scanned bins; status Valid",
      close(A["NoiseFloor"], ((exp_count - 1) * 0.001 + 0.02) / exp_count)
      and A["Status"] == "Valid")

# ---- ENBW + full-scale variants ---------------------------------------------
B = compute(magA, HARMS, 1.0, 100.0, FS, FFT, excl=2, enbw=1.5)
check("ENBW=1.5: SNR gains exactly 10log10(1.5); SINAD recomputes on noise/1.5 + dist",
      close(B["Snr"], A["Snr"] + 10 * math.log10(1.5))
      and close(B["Sinad"], 10 * math.log10(0.5 / (noise_p / 1.5 + 0.5 * (0.05 ** 2 + 0.005 ** 2)))))
C = compute(magA, HARMS, 1.0, 100.0, FS, FFT, excl=2, fullscale=2.0)
check("FullScale=2*A1: ENOB gains 20log10(2)/6.02; SINAD itself untouched",
      close(C["Sinad"], A["Sinad"])
      and close(C["Enob"], A["Enob"] + 20 * math.log10(2.0) / 6.02))

# ---- the status layer ---------------------------------------------------------
zero_sig = compute(magA, HARMS, 0.0, 100.0, FS, FFT, excl=2)
check("no fundamental: NoFundamental + NaNs (never +inf); THD family the C's 0/0/-inf; floor measured",
      zero_sig["Status"] == "NoFundamental" and math.isnan(zero_sig["Snr"])
      and math.isnan(zero_sig["Sfdr"]) and zero_sig["Thd"] == 0.0
      and zero_sig["ThdDb"] == float("-inf") and math.isfinite(zero_sig["NoiseFloor"]))
pure = [0.0] * BINS
pure[100] = 1.0
P = compute(pure, [(1, 100.0, 1.0, True)], 1.0, 100.0, FS, FFT, excl=2)
check("ideal tone, empty spectrum: the ONE allowed +inf (Valid, zero denominators)",
      P["Status"] == "Valid" and math.isinf(P["Snr"]) and math.isinf(P["Sinad"])
      and math.isinf(P["Enob"]) and math.isinf(P["Sfdr"]))
oob = compute(magA, HARMS, 1.0, 9000.0, FS, FFT, excl=2)
check("fundamental above Nyquist: OutOfBand; the THD family is NaN, never a number",
      oob["Status"] == "OutOfBand" and math.isnan(oob["Thd"]) and math.isnan(oob["Snr"]))
bad = list(magA); bad[55] = float("nan")
Bs = compute(bad, HARMS, 1.0, 100.0, FS, FFT, excl=2)
check("a NaN bin: InvalidSpectrum; the spectrum-scan metrics NaN, THD (argument-fed) still computes",
      Bs["Status"] == "InvalidSpectrum" and math.isnan(Bs["Snr"]) and close(Bs["Thd"], thd))

# ---- exclusion edge clamps -----------------------------------------------------
edge = compute(magA, [(2, 4096.0, 0.05, True)], 1.0, 1.0, FS, FFT, excl=5,
               )
# centres: DC(0), fund(1), H2 at last bin(4096). Excl: [0..5],[0..6],[4091..4096]
exp_edge_count = (BINS - 1) - (6 + 6)     # bins 1..6 and 4091..4096 among k>=1
check("edge clamps: fund at bin 1 (lo clamps to 0), harmonic at the last bin (hi clamps)",
      edge["_noise_count"] == exp_edge_count, "count=%d want %d" % (edge["_noise_count"], exp_edge_count))

# ---- the half-away bin law (R7-5) ------------------------------------------------
# excl=0, fundamental claimed at 100.5 bins: the away-from-zero centre
# is 101, so the big spur sitting AT 101 is excluded from the
# harmonic-blind SFDR; a half-to-even centre (100) would count it.
magH = [0.001] * BINS
magH[101] = 0.5
H = compute(magH, [], 1.0, 100.5, FS, FFT, excl=0)
H_even_centre_excludes_100 = 20 * math.log10(1.0 / 0.5)   # what even would report
check("100.5-bin fundamental: the centre is 101 (away), SFDR misses the on-centre spur "
      "(half-to-even would report %.3f dB)" % H_even_centre_excludes_100,
      H["_centres"][1] == 101 and close(H["Sfdr"], 20 * math.log10(1.0 / 0.001)))

# ---- CrestFactor ------------------------------------------------------------------
sine = [math.sin(2 * math.pi * i / 256) for i in range(8192)]
check("crest(sine) = sqrt(2); crest(square) = 1; crest(DC) = 1; crest(silence/empty) = 0",
      abs(crest(sine) - math.sqrt(2)) < 1e-3
      and crest([1.0, -1.0] * 100) == 1.0
      and crest([2.5] * 100) == 1.0
      and crest([0.0] * 10) == 0.0 and crest([]) == 0.0)

print()
print("R138 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
raise SystemExit(1 if fails else 0)
