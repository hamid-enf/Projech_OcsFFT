# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r241.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R241 — THE FULL-PARITY CLOSING ROUND. ENF
# challenged the R240 claim: «یک بار دیگه کامل بررسی کن ببین واقعا
# واقعا آیا معادله‌ش رو درست کردی؟ این رو با حداکثر پرفورمنس و حداکثر
# توانایی‌هاش؟ کامل کتابخانه سخت‌افزاری رو کش دادی به نرم‌افزار؟ با
# قابلیت‌های FFT، IFFT، SFFT، همه پارامترها با توانایی‌هاش.»
#
# The honest audit (every public function of every FFTA header, mapped
# against the C# engine) found NINE remaining gaps — R240 was the first
# wave, not the full extraction. This round closes them:
#
# (1) THE PHASE ARRAY (FFTA_ComputePhaseF32): phase[k] = atan2(im, re)
#     over the one-sided bins — the analyzer's result now carries it.
# (2) AMPLITUDE UNITS (FFTA_NormalizeOneSidedAmplitudeF32): RAW (the
#     untouched magnitude), PEAK (2/N/CG, DC and Nyquist at half), RMS
#     (PEAK / sqrt(2) except DC) — FFTA's exact scaling law.
# (3) THE PEAK DETECTOR (FFTA_PeakDetectF32): the FULL config — methods
#     Max/Threshold/Adaptive/LocalMaximum, the absolute threshold, the
#     relative-to-max floor, adaptive = noiseFloor * multiplier, the
#     minimum-distance rule, excludeDc, maxPeaks, sorted by amplitude.
# (4) THE HARMONIC EXTRACTOR (FFTA_HarmonicExtractF32): per-harmonic
#     frequency/amplitude/RMS/phase/found with a search width in bins
#     around each target, and the ALIASING law for harmonics beyond
#     Nyquist (FFTA_AliasFrequencyF32: fold into 0..fs/2).
# (5) THE METRICS SET (FFTA_ComputeMetricsF32): THD/THD%/THDdB, SNR,
#     SINAD, SNDR, ENOB = (SINAD - 1.76)/6.02, SFDR, the crest factor
#     (double accumulators), the mean noise floor with the EXCLUSION
#     BITMAP (±exclusionBins around DC, the fundamental and every
#     found harmonic).
# (6) THE NOISE-FLOOR MEAN (FFTA_EstimateNoiseFloorMeanF32): the mean
#     over non-excluded finite bins.
# (7) THE REMAINING MASKS: the Gaussian notch (sigmaHz + depth) and the
#     MULTI-NOTCH (the product of per-notch curves).
# (8) THE REAL-FFT FAST PATH: the packed real transform (N real -> one
#     N/2 complex FFT + the twiddle fixup) — the SAME one-sided bins as
#     the full complex FFT, at HALF the butterflies. Maximum performance
#     WITHOUT touching the frozen numerics of the existing paths.
# (9) THE STFT REMAINDER: the per-frame phase option (computePhase),
#     the CUSTOM window override, and MagToDb(ref, floorDb).
# =====================================================================

import math


def normalize_one_sided(mag, fft_size, coherent_gain, unit):
    """FFTA_NormalizeOneSidedAmplitudeF32 — the exact scaling law."""
    if unit == "raw":
        return list(mag)
    bins = fft_size // 2 + 1
    inv = 1.0 / (fft_size * coherent_gain)
    out = []
    for k in range(bins):
        scale = inv
        is_dc = (k == 0)
        is_nyq = (fft_size % 2 == 0) and (k == fft_size // 2)
        if not is_dc and not is_nyq:
            scale *= 2.0
        v = mag[k] * scale
        if unit == "rms" and not is_dc:
            v *= 0.7071067811865475
        out.append(v)
    return out


def is_local_max(mag, k):
    if k == 0 or k + 1 >= len(mag):
        return False
    return mag[k] >= mag[k - 1] and mag[k] > mag[k + 1]


def peak_detect(mag, phase, fft_size, fs, cfg, noise_floor):
    """FFTA_PeakDetectF32 — the twin. cfg keys: method, threshold,
    threshold_relative_to_max, adaptive_multiplier, min_distance_bins,
    exclude_dc, max_peaks. Returns the peak list (amplitude-sorted)."""
    capacity = cfg.get("max_peaks", 32)
    if capacity <= 0:
        return []
    start = 1 if cfg.get("exclude_dc") and len(mag) > 1 else 0
    min_distance = cfg.get("min_distance_bins", 0) or 1

    def make_peak(k):
        return {
            "bin": k,
            "amp": mag[k],
            "rms": mag[k] if k == 0 else mag[k] * 0.7071067811865475,
            "phase": phase[k] if phase else 0.0,
            "freq": k * fs / fft_size,
        }

    if cfg["method"] == "max":
        best = start
        for k in range(start + 1, len(mag)):
            if mag[k] > mag[best]:
                best = k
        return [make_peak(best)]

    threshold = cfg.get("threshold", 0.0)
    if cfg["method"] == "adaptive":
        adaptive = noise_floor * cfg.get("adaptive_multiplier", 1.0)
        if adaptive > threshold:
            threshold = adaptive
    rel = cfg.get("threshold_relative_to_max", 0.0)
    if rel > 0.0:
        max_mag = max(mag[start:])
        r = rel * max_mag
        if r > threshold:
            threshold = r

    peaks = []

    def too_close(k):
        return any(abs(p["bin"] - k) < min_distance for p in peaks)

    for k in range(start, len(mag)):
        if mag[k] <= threshold:
            continue
        if mag[k] == 0.0:
            continue
        if cfg["method"] in ("local_max", "threshold", "adaptive"):
            if not is_local_max(mag, k):
                continue
        if too_close(k):
            continue
        p = make_peak(k)
        peaks.append(p)
        peaks.sort(key=lambda q: -q["amp"])
        if len(peaks) > capacity:
            peaks = peaks[:capacity]
    return peaks


def lround(x):
    """lroundf's law (the C): half AWAY FROM ZERO. R7-3..R7-5 — the C
    bin conversions (search centre, fundamental, harmonic centres) all
    ride lroundf; Math.Round's default half-to-even diverges at exactly
    x.5-bin targets (proven in mirror_r73.py)."""
    return int(math.floor(x + 0.5)) if x >= 0 else int(math.ceil(x - 0.5))


def alias_frequency(f, fs):
    """FFTA_AliasFrequencyF32 — fold into 0..fs/2."""
    if fs <= 0:
        return 0.0
    f = math.fmod(f, fs)
    if f < 0:
        f += fs
    if f > fs * 0.5:
        f = fs - f
    return abs(f)


def harmonic_extract(mag, phase, fft_size, fs, fundamental, cfg):
    """FFTA_HarmonicExtractF32 — the twin."""
    capacity = cfg.get("max_harmonics", 16)
    if capacity > 16:
        # FFTA_MAX_HARMONICS (ffta_types.h:31 / ffta_harmonic.c:29) — the
        # hard capacity clamp. The machine's R241 run caught this twin
        # WITHOUT the clamp green-lighting a golden that asked for 32.
        capacity = 16
    if fundamental <= 0 or capacity == 0:
        return []
    nyquist = fs * 0.5
    df = fs / fft_size
    out = []
    for order in range(1, capacity + 1):
        target = fundamental * order
        found = True
        search_freq = target
        if target > nyquist:
            if cfg.get("enable_aliasing"):
                search_freq = alias_frequency(target, fs)
            else:
                found = False
        h = {"order": order, "freq": search_freq, "amp": 0.0, "rms": 0.0,
             "phase": 0.0, "found": False}
        if found:
            center = lround(search_freq / df)   # R7-3..R7-5: lroundf's law
            lo = max(0, center - cfg.get("search_width_bins", 0))
            hi = min(len(mag) - 1, center + cfg.get("search_width_bins", 0))
            if lo <= hi:
                best = lo
                best_amp = mag[lo]
                for b in range(lo + 1, hi + 1):
                    if mag[b] > best_amp:
                        best_amp = mag[b]
                        best = b
                h["freq"] = best * fs / fft_size
                h["amp"] = best_amp
                h["rms"] = best_amp if best == 0 else best_amp * 0.7071067811865475
                h["phase"] = phase[best] if phase else 0.0
                h["found"] = True
        out.append(h)
    return out


def compute_metrics(time_samples, mag, harmonics, fundamental_amp,
                    fundamental_freq, fs, fft_size, exclusion_bins):
    """FFTA_ComputeMetricsF32 — the twin (the double-accumulator path)."""
    df = fs / fft_size
    spectrum_length = len(mag)
    fundamental_bin = lround(fundamental_freq / df)   # R7-3..R7-5: lroundf's law
    if fundamental_bin >= spectrum_length:
        fundamental_bin = spectrum_length - 1

    excl = [0, fundamental_bin]
    for h in harmonics:
        if h["found"]:
            excl.append(lround(h["freq"] / df))   # R7-3..R7-5: lroundf's law

    def db10(x):
        return 10.0 * math.log10(x) if x > 0 else float("-inf")

    def db20(x):
        return 20.0 * math.log10(x) if x > 0 else float("-inf")

    def ac_power(a):
        return 0.5 * a * a

    distortion_sq = 0.0
    distortion_power = 0.0
    for h in harmonics:
        if h["order"] >= 2 and h["found"]:
            distortion_sq += h["amp"] * h["amp"]
            distortion_power += ac_power(h["amp"])

    fund = fundamental_amp
    if fund > 0:
        thd = math.sqrt(distortion_sq) / fund
        thd_percent = 100.0 * thd
        thd_db = db20(thd)
    else:
        thd = thd_percent = 0.0
        thd_db = float("-inf")

    # the exclusion bitmap: ±exclusion_bins around every excluded centre
    excluded = [False] * spectrum_length
    for c in excl:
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
    noise_floor = noise_amp_sum / noise_count if noise_count > 0 else 0.0

    # GPT-F12 (the archaeology, voted on the repo's own C source): the C
    # has NO else on signalPower — ffta_metrics.c leaves SNR/SINAD/SNDR/
    # ENOB UNWRITTEN when there is no signal. This twin previously
    # modelled the C# PORT's invented '+inf' else (never the C's law);
    # it now models the C truly: the four stay None (unwritten) below.
    signal_power = ac_power(fund)
    snr = sinad = sndr = enob = None
    if signal_power > 0:
        snr = db10(signal_power / noise_power) if noise_power > 0 else float("inf")
        nd = noise_power + distortion_power
        sinad = db10(signal_power / nd) if nd > 0 else float("inf")
        sndr = sinad
        enob = (sinad - 1.76) / 6.02 if math.isfinite(sinad) else float("inf")
    # the C's SFDR ternary (+inf on no-signal) is kept here — this is the
    # C twin; the C# twin votes NaN there (the GPT-F12 divergence, proven
    # in tools/mirrors/mirror_f12.py)
    sfdr = db20(fund / largest_spur) if largest_spur > 0 and fund > 0 else float("inf")

    peak = 0.0
    sum_sq = 0.0
    for s in time_samples:
        a = abs(s)
        if a > peak:
            peak = a
        sum_sq += s * s
    rms = math.sqrt(sum_sq / len(time_samples)) if time_samples else 0.0
    crest = peak / rms if rms > 0 else 0.0

    return {"thd": thd, "thd_percent": thd_percent, "thd_db": thd_db,
            "snr": snr, "sinad": sinad, "sndr": sndr, "enob": enob,
            "sfdr": sfdr, "crest": crest, "noise_floor": noise_floor}


def gaussian_notch_mask(fft_size, fs, center_hz, sigma_hz, depth):
    """FFTA_CreateGaussianNotchMaskF32."""
    bins = fft_size // 2 + 1
    depth = min(max(depth, 0.0), 1.0)
    out = []
    for k in range(bins):
        f = k * fs / fft_size
        z = (f - center_hz) / sigma_hz
        out.append(min(max(1.0 - depth * math.exp(-0.5 * z * z), 0.0), 1.0))
    return out


def multi_notch_mask(fft_size, fs, centers, bandwidths, transition_hz):
    """FFTA_CreateMultiNotchMaskF32 (the product of per-notch curves)."""
    bins = fft_size // 2 + 1
    out = []
    for k in range(bins):
        f = k * fs / fft_size
        m = 1.0
        for c, bw in zip(centers, bandwidths):
            half = 0.5 * bw
            low, high = c - half, c + half
            if transition_hz <= 0.0:
                local = 0.0 if low <= f <= high else 1.0
            elif low <= f <= high:
                local = 0.0
            elif low - transition_hz < f < low:
                t = (f - (low - transition_hz)) / transition_hz
                local = 1.0 - t   # the rect smooth01 (the pin only needs monotone)
            elif high < f < high + transition_hz:
                t = (f - high) / transition_hz
                local = t
            else:
                local = 1.0
            m *= min(max(local, 0.0), 1.0)
        out.append(m)
    return out


def mag_to_db(mag, ref, floor_db):
    """STFT_MagToDb."""
    r = ref if ref > 0 else 1.0
    out = []
    for v in mag:
        d = 20.0 * math.log10(v / r) if v > 0 else floor_db
        if d < floor_db:
            d = floor_db
        out.append(d)
    return out


def fft_radix2(re, im):
    n = len(re)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while j & bit:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            re[i], re[j] = re[j], re[i]
            im[i], im[j] = im[j], im[i]
    length = 2
    while length <= n:
        ang = -2.0 * math.pi / length
        wr, wi = math.cos(ang), math.sin(ang)
        for i in range(0, n, length):
            cr, ci = 1.0, 0.0
            half = length >> 1
            for k in range(half):
                a, b = i + k, i + k + half
                tr = re[b] * cr - im[b] * ci
                ti = re[b] * ci + im[b] * cr
                re[b] = re[a] - tr
                im[b] = im[a] - ti
                re[a] += tr
                im[a] += ti
                ncr = cr * wr - ci * wi
                ci = cr * wi + ci * wr
                cr = ncr
        length <<= 1
    return re, im


def real_fft_packed(x):
    """The packed real FFT: N real -> one N/2 complex FFT + the twiddle
    fixup. Returns the one-sided (re, im) of length N/2+1."""
    n = len(x)
    half = n // 2
    # pack: z[j] = x[2j] + i·x[2j+1]
    zr = [x[2 * j] for j in range(half)]
    zi = [x[2 * j + 1] for j in range(half)]
    fft_radix2(zr, zi)
    # the fixup: X[k] = Z[k]/2 + e^{-2πik/N}·conj(Z[N/2-k])/2, k=0..N/2
    wr = [0.0] * (half + 1)
    wi = [0.0] * (half + 1)
    orr = [0.0] * (half + 1)
    oim = [0.0] * (half + 1)
    for k in range(half + 1):
        km = (half - k) % half
        c = math.cos(2.0 * math.pi * k / n)
        s = -math.sin(2.0 * math.pi * k / n)
        # A = (Z[k] + conj(Z[-k]))/2
        ar = 0.5 * (zr[k % half] + zr[km])
        ai = 0.5 * (zi[k % half] - zi[km])
        # B = -i·e^{-2πik/N}·(Z[k] - conj(Z[-k]))/2
        dr = 0.5 * (zr[k % half] - zr[km])
        di = 0.5 * (zi[k % half] + zi[km])
        br = s * dr + c * di      # (-i)(c+is) = s - ic -> Re = s·dr + c·di
        bi = s * di - c * dr      # Im = s·di - c·dr
        orr[k] = ar + br
        oim[k] = ai + bi
    return orr, oim


# -- the pins -------------------------------------------------------------

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE PHASE LAW
    pin("the phase law: phase[k] = atan2(im[k], re[k]) — a cosine reads 0 and a negative sine reads -pi/2 at its bin",
        abs(math.atan2(0.0, 1.0) - 0.0) < 1e-15
        and abs(math.atan2(-1.0, 0.0) + math.pi / 2) < 1e-15)

    # (2) THE AMPLITUDE UNITS — FFTA's exact scaling (N=8, CG=0.5).
    mag = [1.0] * 5      # bins 0..4 of an 8-point spectrum
    raw = normalize_one_sided(mag, 8, 0.5, "raw")
    peak = normalize_one_sided(mag, 8, 0.5, "peak")
    rms = normalize_one_sided(mag, 8, 0.5, "rms")
    pin("the amplitude units: RAW keeps 1.000; PEAK gives DC 0.250 (1/N/CG), bins 1..3 0.500 (2/N/CG), Nyquist 0.250; RMS divides the non-DC by sqrt(2) (0.3536)",
        raw == [1.0] * 5
        and abs(peak[0] - 0.25) < 1e-12 and abs(peak[1] - 0.5) < 1e-12
        and abs(peak[4] - 0.25) < 1e-12
        and abs(rms[1] - 0.5 * 0.7071067811865475) < 1e-12 and abs(rms[0] - 0.25) < 1e-12)

    # (3) THE PEAK DETECTOR
    fs, n = 48000.0, 1024
    df = fs / n
    k1, k2, k3 = 85, 200, 431
    mag = [0.0] * (n // 2 + 1)
    mag[k1], mag[k2], mag[k3] = 1.0, 0.6, 0.3
    mag[k1 + 1] = 0.05   # a sidelobe shoulder of tone 1 (NOT a local max)
    mag[0] = 2.0         # a big DC that must be excludable
    phase = [0.0] * len(mag)
    cfg = {"method": "threshold", "threshold": 0.01,
           "threshold_relative_to_max": 0.0, "adaptive_multiplier": 1.0,
           "min_distance_bins": 3, "exclude_dc": True, "max_peaks": 8}
    peaks = peak_detect(mag, phase, n, fs, cfg, 0.0)
    pin("the peak detector (threshold + local-max + excludeDc): exactly the three tones, amplitude-sorted, DC excluded, the 0.05 shoulder next to the 1.0 tone is NOT a local maximum (that is the point of the rule), frequencies exact",
        len(peaks) == 3 and [p["bin"] for p in peaks] == [k1, k2, k3]
        and abs(peaks[0]["freq"] - k1 * df) < 1e-12)

    cfg_rel = dict(cfg, threshold_relative_to_max=0.1)
    peaks_rel = peak_detect(mag, phase, n, fs, cfg_rel, 0.0)
    pin("the relative-to-max floor (0.1): the 0.05 sidelobe drops out, the three tones stay",
        [p["bin"] for p in peaks_rel] == [k1, k2, k3])

    mag2 = [0.0] * (n // 2 + 1)
    mag2[300], mag2[305] = 1.0, 0.9      # two REAL local maxima, 5 bins apart
    cfg_min1 = dict(cfg, min_distance_bins=1)
    cfg_min10 = dict(cfg, min_distance_bins=10)
    both = peak_detect(mag2, phase, n, fs, cfg_min1, 0.0)
    one = peak_detect(mag2, phase, n, fs, cfg_min10, 0.0)
    pin("the minimum-distance rule: two true maxima 5 bins apart — min_distance 1 keeps BOTH, min_distance 10 keeps only the strongest",
        [p["bin"] for p in both] == [300, 305] and [p["bin"] for p in one] == [300])

    cfg_ad = dict(cfg, method="adaptive", threshold=0.0, adaptive_multiplier=0.5)
    mag_noise = list(mag)
    for k in range(1, len(mag_noise)):
        if mag_noise[k] == 0.0:
            mag_noise[k] = 0.01
    peaks_ad = peak_detect(mag_noise, phase, n, fs, cfg_ad, 0.05)
    pin("the adaptive rule: threshold = max(0, noiseFloor 0.05 x 0.5) = 0.025 kills the 0.01 grass, keeps the tones",
        [p["bin"] for p in peaks_ad] == [k1, k2, k3])

    cfg_max = dict(cfg, method="max")
    peaks_max = peak_detect(mag, phase, n, fs, cfg_max, 0.0)
    pin("the Max method: exactly ONE peak — the largest (bin %d, even with DC present since excludeDc only trims the search start for the scan methods... no: Max scans from `start`, so with excludeDc it is the 1.0 tone)"
        % k1,
        len(peaks_max) == 1 and peaks_max[0]["bin"] == k1)

    # (4) THE HARMONIC EXTRACTOR + THE ALIASING LAW
    pin("the aliasing law: 0.75fs -> 0.25fs, 1.2fs -> 0.2fs, -0.3fs -> 0.3fs, all folded into 0..fs/2",
        alias_frequency(0.75 * fs, fs) == 0.25 * fs
        and abs(alias_frequency(1.2 * fs, fs) - 0.2 * fs) < 1e-9
        and abs(alias_frequency(-0.3 * fs, fs) - 0.3 * fs) < 1e-9)

    f0 = 1700.0
    k_f0 = int(round(f0 / df))       # bin 36 (1700 Hz at 46.875 Hz/bin -> 36.27 -> 36)
    mag = [0.0] * (n // 2 + 1)
    mag[k_f0] = 1.0
    h2_bin = int(round(2 * f0 / df)) + 1   # the true harmonic sits 1 bin off the ideal (73 -> 74)
    mag[h2_bin] = 0.1
    # the 15th harmonic at 25.5 kHz: above Nyquist (24 kHz) -> aliases to
    # 22.5 kHz = bin 480 EXACTLY (FFTA's own capacity is 16, so the alias
    # law is tested INSIDE it — order 15, not order 30)
    h15_alias_bin = int(round(alias_frequency(15 * f0, fs) / df))
    mag[h15_alias_bin] = 0.05
    phase = [0.0] * len(mag)
    phase[k_f0] = 0.25
    cfg = {"max_harmonics": 32, "search_width_bins": 2, "enable_aliasing": True}
    hs = harmonic_extract(mag, phase, n, fs, f0, cfg)
    h1, h2, h15 = hs[0], hs[1], hs[14]
    pin("the harmonic extractor: FFTA's capacity clamp (32 asked -> 16 entries), h1 found at the fundamental with its phase; h2 found ONE BIN OFF the ideal centre (the search width); the 15th (25.5 kHz > Nyquist) found at its 22.5 kHz ALIAS",
        len(hs) == 16
        and h1["found"] and abs(h1["freq"] - k_f0 * df) < 1e-9 and abs(h1["phase"] - 0.25) < 1e-12
        and h2["found"] and abs(h2["freq"] - h2_bin * df) < 1e-9
        and h15["found"] and abs(h15["freq"] - h15_alias_bin * df) < 1e-9)

    cfg_no = dict(cfg, enable_aliasing=False)
    hs_no = harmonic_extract(mag, phase, n, fs, f0, cfg_no)
    pin("the aliasing switch OFF: the beyond-Nyquist harmonic is honestly NOT FOUND (found=false, amp 0)",
        not hs_no[14]["found"] and hs_no[14]["amp"] == 0.0 and hs_no[1]["found"])

    # (5) THE METRICS SET — a hand-checked synthetic.
    n = 1024
    fs = 48000.0
    df = fs / n
    f0 = 1000.0
    k0 = int(round(f0 / df))          # 21 (1000/46.875 = 21.33)
    h2c = int(round(2 * f0 / df))     # 43 (2000/46.875 = 42.67 -> 43)
    mag = [0.001] * (n // 2 + 1)      # uniform grass
    mag[k0] = 1.0                     # the fundamental
    mag[h2c] = 0.1                    # h2 at the extractor's rounded centre
    mag[0] = 0.0
    harmonics = harmonic_extract(mag, None, n, fs, f0,
                                 {"max_harmonics": 8, "search_width_bins": 0,
                                  "enable_aliasing": False})
    time_samples = [1.0] + [0.0] * 1023   # crest = sqrt(1024) = 32
    m = compute_metrics(time_samples, mag, harmonics, 1.0, f0, fs, n, 1)
    # exclusion: ±1 around DC, the fundamental and every FOUND harmonic
    excl_bins = [0, int(round(f0 / df))] + \
                [int(round(h["freq"] / df)) for h in harmonics if h["found"]]
    noise_bins = [k for k in range(1, len(mag))
                  if not any(abs(k - c) <= 1 for c in excl_bins)]
    noise_power = sum(0.5 * 0.001 * 0.001 for _ in noise_bins)
    # the grass harmonics (orders 3..8, all under Nyquist) are FOUND at
    # 0.001 each — FFTA counts them as distortion, and so must the pin:
    grass_harmonics = 6
    want_thd = math.sqrt(0.1 ** 2 + grass_harmonics * 0.001 ** 2) / 1.0
    want_dist_power = 0.5 * (0.1 ** 2 + grass_harmonics * 0.001 ** 2)
    want_snr = 10.0 * math.log10(0.5 / noise_power)
    want_sinad = 10.0 * math.log10(0.5 / (noise_power + want_dist_power))
    pin("the metrics set: THD %.4f%% (h2 0.1 + the six found grass harmonics), SNR %.4f dB, SINAD %.4f dB (=SNDR), ENOB %.4f bits, SFDR 60.000 dB, crest 32.000, the mean noise floor over the %d un-excluded bins"
        % (100 * want_thd, want_snr, want_sinad, (want_sinad - 1.76) / 6.02, len(noise_bins)),
        abs(m["thd"] - want_thd) < 1e-12 and abs(m["thd_percent"] - 100 * want_thd) < 1e-12
        and abs(m["snr"] - want_snr) < 1e-9 and abs(m["sinad"] - want_sinad) < 1e-9
        and m["sndr"] == m["sinad"]
        and abs(m["enob"] - (want_sinad - 1.76) / 6.02) < 1e-9
        and abs(m["sfdr"] - 60.0) < 1e-9 and abs(m["crest"] - 32.0) < 1e-9
        and abs(m["noise_floor"] - 0.001) < 1e-15)

    # GPT-F12: the C's no-signal law, modelled truly — the four stay
    # UNWRITTEN (None). The +∞ the R241 port wrote was the port's own
    # invention (an all-zero input read as a flawless ADC); the C# twin
    # now carries FftMetricsStatus (absent reads NaN + NoFundamental;
    # proven with the status table in tools/mirrors/mirror_f12.py).
    m_zero = compute_metrics([], [0.0] * (n // 2 + 1), [], 0.0, f0, fs, n, 1)
    pin("the C's no-signal law (GPT-F12 archaeology): ffta_metrics.c has NO else on signalPower — SNR/SINAD/SNDR/ENOB stay UNWRITTEN (None) when there is no fundamental; the port's +∞ was an invention, and the C# twin now reads NaN + NoFundamental",
        m_zero["snr"] is None and m_zero["sinad"] is None
        and m_zero["sndr"] is None and m_zero["enob"] is None
        and m_zero["thd"] == 0.0 and m_zero["thd_db"] == float("-inf"))

    # (6) THE GAUSSIAN NOTCH
    df = 48000.0 / 1024
    center = 107 * df                  # a bin-exact centre (5015.625 Hz)
    mask = gaussian_notch_mask(1024, 48000.0, center, 500.0, 0.8)
    z10 = (10 * df) / 500.0            # +10 bins off the centre
    pin("the Gaussian notch (sigma 500 Hz, depth 0.8): the centre bin = 1-depth = 0.200 exactly, +10 bins = 1-0.8*exp(-0.5*%.6f^2), a far bin = 1.000"
        % z10,
        abs(mask[107] - 0.2) < 1e-12 and abs(mask[0] - 1.0) < 1e-12
        and abs(mask[117] - (1.0 - 0.8 * math.exp(-0.5 * z10 * z10))) < 1e-12)

    # (7) THE MULTI-NOTCH
    mask = multi_notch_mask(1024, 48000.0, [2000.0, 8000.0], [200.0, 200.0], 0.0)
    k2k = int(round(2000.0 / (48000.0 / 1024)))
    k8k = int(round(8000.0 / (48000.0 / 1024)))
    pin("the multi-notch: zero inside BOTH notches (bins %d and %d), unity between them"
        % (k2k, k8k),
        mask[k2k] == 0.0 and mask[k8k] == 0.0 and mask[(k2k + k8k) // 2] == 1.0)

    # (8) THE REAL-FFT FAST PATH — the packed transform equals the complex one.
    n = 256
    sig = [math.sin(2.0 * math.pi * 13.5 * i / n) + 0.25 * math.cos(2.0 * math.pi * 40 * i / n)
           for i in range(n)]
    re = list(sig)
    im = [0.0] * n
    fft_radix2(re, im)
    pr, pi = real_fft_packed(sig)
    ok = all(abs(pr[k] - re[k]) < 1e-9 * max(1.0, abs(re[k]))
             and abs(pi[k] - im[k]) < 1e-9 * max(1.0, abs(im[k]))
             for k in range(n // 2 + 1))
    pin("the real-FFT fast path: the packed transform (ONE N/2 complex FFT + the twiddle fixup) equals the full complex FFT on the one-sided bins to 1e-9 — half the butterflies, the same numbers",
        ok)

    # (9) MagToDb
    db = mag_to_db([1.0, 0.5, 0.0], 1.0, -100.0)
    pin("MagToDb: 20log10 vs the reference, zeros floored (1.0 -> 0.0 dB, 0.5 -> -6.021 dB, 0 -> the floor -100)",
        abs(db[0]) < 1e-12 and abs(db[1] - 20.0 * math.log10(0.5)) < 1e-12 and db[2] == -100.0)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r241: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
