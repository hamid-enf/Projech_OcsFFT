#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r73 — THE FFTA PARITY-FAMILY ROUND (R7-3..R7-5, the cloud+GPT
audit's dead-code family). The audit's anchor: «R7-3 تا R7-5 (در مسیر
زنده نیستند): FftPeakDetector.Detect، FftHarmonics.Extract و FftMetrics
در تولید فراخوانی ندارند. حذف قله به ترتیب bin است نه دامنه
(FftPeakDetector.cs:146–156)، قلهٔ Nyquist هرگز local-max نیست (:85)،
هارمونیک بدون گیت نویز است (FftHarmonics.cs:117–131).»

THE VERDICTS, voted on the C sources (libs/FFT_lib — the ground truth
IN THE REPO) before a line moved:

  * NOT DEAD WEIGHT: the three classes are the FFTA PARITY SURFACE —
    the R240/R241 architectural directive («سخت‌افزار رو صرفاً می‌خوام
    نمونه بهمون بده و FFT رو همین‌جا محاسبه کنیم») maps every public
    FFTA function to a C# twin; FftPeakDetector.Detect IS
    FFTA_PeakDetectF32, FftHarmonics.Extract IS FFTA_HarmonicExtractF32,
    FftMetrics.Compute IS FFTA_ComputeMetricsF32. Their consumer is the
    parity contract (FFTA_PARITY.md + the selftest goldens); the UI
    rides its own richer EXTRA forms. The "no production caller" fact
    is BY DESIGN, not a retirement case.
  * THE THREE "DEFECTS" ARE FFTA'S OWN LAWS — every one reproduced on
    the C twin ported literally from the C source, and the C# twin
    (ported from the C# source) agrees bit-for-bit:
      (1) the scan-order tie-break: within minDistance the FIRST-SEEN
          peak (lowest bin) wins even against a STRONGER later one —
          the C's too_close_to_selected → continue (ffta_peak.c);
      (2) the Nyquist edge: the LAST bin is never a local max — the
          C's is_local_max returns false at k+1 >= length (ffta_peak.c);
      (3) the gateless extract: a search window of pure grass reports
          Found with the noise bin — the C sets h->found = true
          whenever the window has bins (ffta_harmonic.c); the gate
          lives in the CONSUMER (the metrics' exclusion law).
  * THE REAL FIND (this round's own 0-to-100): the midpoint law —
    the C converts frequencies to bins with lroundf = HALF AWAY FROM
    ZERO; the C# port used Math.Round's default = HALF TO EVEN. On a
    target exactly between two bins (x.5) the C and the C# picked
    DIFFERENT bins — a behaviour-exact violation at three sites
    (FftHarmonics.cs:109 the search centre; FftMetrics.cs:117 the
    fundamental bin; FftMetrics.cs:136 the harmonic centres). THE FIX:
    MidpointRounding.AwayFromZero at all three sites — the C# now
    matches the C bit-for-bit, and every non-midpoint target is
    unchanged (the pure regression).

The proofs below run TWO independent twins — the C twin (ported from
the C sources) and the C# twin (ported from the C# sources) — and
hold them to agreement on randomized sweeps plus the audit's own
scenarios."""

import math
import sys

FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# the rounding laws
# ----------------------------------------------------------------------

def lround(x):
    """lroundf's law (the C): half AWAY FROM ZERO."""
    return int(math.floor(x + 0.5)) if x >= 0 else int(math.ceil(x - 0.5))


def round_half_even(x):
    """Math.Round's default (the OLD C# law): half TO EVEN."""
    return int(round(x))   # Python's round IS banker's rounding


# ----------------------------------------------------------------------
# the peak twins
# ----------------------------------------------------------------------

def c_peak_detect(mag, cfg, noise_floor):
    """The C twin — a literal port of FFTA_PeakDetectF32
    (libs/FFT_lib/src/ffta_peak.c). Returns the list of
    (binIndex, amplitudePeak) in the C's output order."""
    out = []
    if len(mag) == 0:
        return out
    capacity = cfg["maxPeaks"]
    if capacity > 32:
        capacity = 32
    if capacity <= 0:
        return out
    start = 1 if (cfg["excludeDc"] and len(mag) > 1) else 0
    min_distance = cfg["minDistanceBins"] or 1

    def is_local_max(k):
        if k <= 0 or k + 1 >= len(mag):
            return False
        return mag[k] >= mag[k - 1] and mag[k] > mag[k + 1]

    if cfg["method"] == "max":
        max_bin = start
        for k in range(start + 1, len(mag)):
            if mag[k] > mag[max_bin]:
                max_bin = k
        out.append((max_bin, mag[max_bin]))
        return out

    threshold = cfg["threshold"]
    if cfg["method"] == "adaptive":
        adaptive = noise_floor * cfg["adaptiveMultiplier"]
        if adaptive > threshold:
            threshold = adaptive
    if cfg["thresholdRelativeToMax"] > 0.0:
        max_mag = mag[start]
        for k in range(start + 1, len(mag)):
            if mag[k] > max_mag:
                max_mag = mag[k]
        rel = cfg["thresholdRelativeToMax"] * max_mag
        if rel > threshold:
            threshold = rel

    def too_close(k):
        for (b, _) in out:
            if abs(b - k) < min_distance:
                return True
        return False

    for k in range(start, len(mag)):
        if mag[k] <= threshold:
            continue
        if mag[k] == 0.0:
            continue
        if cfg["method"] in ("localMaximum", "threshold", "adaptive"):
            if not is_local_max(k):
                continue
        if too_close(k):
            continue
        p = (k, mag[k])
        # insert_peak_sorted: amplitude-descending, the weakest falls off
        if len(out) >= capacity:
            if p[1] <= out[-1][1]:
                continue
            pos = len(out) - 1
        else:
            out.append(None)
            pos = len(out) - 1
        while pos > 0 and out[pos - 1][1] < p[1]:
            out[pos] = out[pos - 1]
            pos -= 1
        out[pos] = p
    return out


def cs_peak_detect(mag, cfg, noise_floor):
    """The C# twin — a literal port of FftPeakDetector.Detect (the C#
    source's own shapes: the Max scan by index, the TooClose helper,
    the pos-- capacity overwrite)."""
    out = []
    if len(mag) == 0:
        return out
    capacity = cfg["maxPeaks"]
    if capacity > 32:
        capacity = 32
    if capacity <= 0:
        return out
    start = 1 if (cfg["excludeDc"] and len(mag) > 1) else 0
    min_distance = cfg["minDistanceBins"] or 1

    def is_local_max(k):
        if k <= 0 or k + 1 >= len(mag):
            return False
        return mag[k] >= mag[k - 1] and mag[k] > mag[k + 1]

    if cfg["method"] == "Max":
        max_bin = start
        for k in range(start + 1, len(mag)):
            if mag[k] > mag[max_bin]:
                max_bin = k
        out.append((max_bin, mag[max_bin]))
        return out

    threshold = cfg["threshold"]
    if cfg["method"] == "Adaptive":
        adaptive = noise_floor * cfg["adaptiveMultiplier"]
        if adaptive > threshold:
            threshold = adaptive
    if cfg["thresholdRelativeToMax"] > 0.0:
        max_mag = mag[start]
        for k in range(start + 1, len(mag)):
            if mag[k] > max_mag:
                max_mag = mag[k]
        rel = cfg["thresholdRelativeToMax"] * max_mag
        if rel > threshold:
            threshold = rel

    for k in range(start, len(mag)):
        if mag[k] <= threshold:
            continue
        if mag[k] == 0.0:
            continue
        if cfg["method"] in ("LocalMaximum", "Threshold", "Adaptive"):
            if not is_local_max(k):
                continue
        if any(abs(b - k) < min_distance for (b, _) in out):
            continue
        p = (k, mag[k])
        pos = len(out)
        if pos >= capacity:
            if p[1] <= out[pos - 1][1]:
                continue
            pos -= 1
        else:
            out.append(None)
        while pos > 0 and out[pos - 1][1] < p[1]:
            out[pos] = out[pos - 1]
            pos -= 1
        out[pos] = p
    return out


# ----------------------------------------------------------------------
# the harmonic twins
# ----------------------------------------------------------------------

def alias_frequency(f, fs):
    """FFTA_AliasFrequencyF32 / FftHarmonics.AliasFrequency (identical)."""
    if fs <= 0:
        return 0.0
    f = math.fmod(f, fs)
    if f < 0:
        f += fs
    if f > fs * 0.5:
        f = fs - f
    return abs(f)


def c_harmonic_extract(mag, f0, fs, n, cfg):
    """The C twin — a literal port of FFTA_HarmonicExtractF32
    (libs/FFT_lib/src/ffta_harmonic.c), lroundf = half away from zero."""
    capacity = cfg["maxHarmonics"]
    if capacity > 16:
        capacity = 16
    if f0 <= 0 or capacity <= 0:
        return []
    nyquist = fs * 0.5
    df = fs / n
    out = []
    for order in range(1, capacity + 1):
        target = f0 * order
        found = True
        search_freq = target
        if target > nyquist:
            if cfg["enableAliasing"]:
                search_freq = alias_frequency(target, fs)
            else:
                found = False
        h = dict(order=order, freq=search_freq, amp=0.0, found=False)
        if found:
            center = lround(search_freq / df)      # lroundf
            lo = center - cfg["searchWidthBins"]
            hi = center + cfg["searchWidthBins"]
            if lo < 0:
                lo = 0
            if hi >= len(mag):
                hi = len(mag) - 1
            if lo <= hi:
                best = lo
                best_amp = mag[lo]
                for b in range(lo + 1, hi + 1):
                    if mag[b] > best_amp:
                        best_amp = mag[b]
                        best = b
                h["freq"] = best * fs / n
                h["amp"] = best_amp
                h["found"] = True
        out.append(h)
    return out


def cs_harmonic_extract(mag, f0, fs, n, cfg, rnd):
    """The C# twin — FftHarmonics.Extract's shapes, parameterized by the
    centre-rounding law: round_half_even = the OLD C# (Math.Round's
    default), lround = the FIXED law (MidpointRounding.AwayFromZero)."""
    capacity = cfg["maxHarmonics"]
    if capacity > 16:
        capacity = 16
    if f0 <= 0 or capacity <= 0:
        return []
    nyquist = fs * 0.5
    df = fs / n
    out = []
    for order in range(1, capacity + 1):
        target = f0 * order
        found = True
        search_freq = target
        if target > nyquist:
            if cfg["enableAliasing"]:
                search_freq = alias_frequency(target, fs)
            else:
                found = False
        h = dict(order=order, freq=search_freq, amp=0.0, found=False)
        if found:
            center = rnd(search_freq / df)         # the contested law
            lo = center - cfg["searchWidthBins"]
            hi = center + cfg["searchWidthBins"]
            if lo < 0:
                lo = 0
            if hi >= len(mag):
                hi = len(mag) - 1
            if lo <= hi:
                best = lo
                best_amp = mag[lo]
                for b in range(lo + 1, hi + 1):
                    if mag[b] > best_amp:
                        best_amp = mag[b]
                        best = b
                h["freq"] = best * fs / n
                h["amp"] = best_amp
                h["found"] = True
        out.append(h)
    return out


# ----------------------------------------------------------------------
# the proofs
# ----------------------------------------------------------------------

def main():
    fs = 48000.0
    n = 1024
    df = fs / n            # 46.875 — exact in binary

    # R1 — THE AUDIT'S VERDICT, item by item, on the C twin: the three
    # "defects" are the C library's own laws, and the C# twin agrees.
    #
    # (1) the scan-order tie-break: a STRONGER peak 5 bins later loses
    #     to the first-seen one inside minDistance.
    mag = [0.0] * (n // 2 + 1)
    mag[300] = 1.0
    mag[305] = 1.5      # stronger, later, 5 bins away
    cfg = dict(method="threshold", threshold=0.01, thresholdRelativeToMax=0.0,
               adaptiveMultiplier=1.0, minDistanceBins=10, excludeDc=True,
               maxPeaks=8)
    cfg_cs = dict(cfg, method="Threshold")
    c_res = c_peak_detect(mag, cfg, 0.0)
    cs_res = cs_peak_detect(mag, cfg_cs, 0.0)
    check("R1a the scan-order tie-break is FFTA's own law: the stronger "
          "later peak LOSES to the first-seen inside minDistance — the C "
          "twin (ffta_peak.c's too_close_to_selected) and the C# twin agree",
          c_res == [(300, 1.0)] and cs_res == [(300, 1.0)],
          "C %s / C# %s — the audit's 'removal by bin order' is the C's law, "
          "not a port defect" % (c_res, cs_res))

    # (2) the Nyquist edge: the LAST bin is never a local max.
    mag_n = [0.01] * (n // 2 + 1)
    mag_n[n // 2] = 1.0                     # the only tone, AT Nyquist
    cfg_lm = dict(cfg, method="localMaximum")
    cfg_lm_cs = dict(cfg, method="LocalMaximum")
    cfg_max = dict(cfg, method="max")
    cfg_max_cs = dict(cfg, method="Max")
    c_lm = c_peak_detect(mag_n, cfg_lm, 0.0)
    cs_lm = cs_peak_detect(mag_n, cfg_lm_cs, 0.0)
    c_mx = c_peak_detect(mag_n, cfg_max, 0.0)
    cs_mx = cs_peak_detect(mag_n, cfg_max_cs, 0.0)
    check("R1b the Nyquist edge is FFTA's own law: the last bin is NEVER a "
          "local max (Max still finds it) — the C twin (ffta_peak.c's "
          "is_local_max) and the C# twin agree",
          c_lm == [] and cs_lm == [] and c_mx == [(n // 2, 1.0)]
          and cs_mx == [(n // 2, 1.0)],
          "LocalMaximum C %s / C# %s; Max C %s / C# %s" % (c_lm, cs_lm, c_mx, cs_mx))

    # (3) the gateless extract: a window of pure grass reports Found.
    mag_g = [0.01] * (n // 2 + 1)           # pure grass, no tone anywhere
    hcfg = dict(maxHarmonics=8, searchWidthBins=2, enableAliasing=True)
    c_h = c_harmonic_extract(mag_g, 1000.0, fs, n, hcfg)
    cs_h = cs_harmonic_extract(mag_g, 1000.0, fs, n, hcfg, lround)
    check("R1c the gateless extract is FFTA's own law: a pure-grass window "
          "reports Found at the grass bin (the gate lives in the CONSUMER — "
          "the metrics' exclusion law) — the C twin (ffta_harmonic.c's "
          "h->found = true) and the C# twin agree",
          len(c_h) == 8 and all(h["found"] and h["amp"] == 0.01 for h in c_h)
          and c_h == cs_h,
          "all 8 'harmonics' found at amplitude 0.01 in both twins")

    # R2 — the parity sweep: two independent twins (the C source's shapes
    # vs the C# source's shapes) agree bit-for-bit on randomized spectra.
    import random
    rng = random.Random(7300)
    disagree = 0
    for _ in range(400):
        length = rng.randint(8, 66)
        m = [0.0] * length
        for _ in range(rng.randint(0, 6)):
            m[rng.randrange(length)] = round(rng.uniform(0.0, 2.0), 3)
        if rng.random() < 0.3:
            m.append(max(m) if m else 1.0)   # a tone AT the last bin
            length += 1
        method = rng.choice(["max", "threshold", "adaptive", "localMaximum"])
        cfg_r = dict(method=method, threshold=rng.choice([0.0, 0.01, 0.3]),
                     thresholdRelativeToMax=rng.choice([0.0, 0.1, 0.5]),
                     adaptiveMultiplier=rng.uniform(0.5, 3.0),
                     minDistanceBins=rng.choice([0, 1, 3, 10]),
                     excludeDc=rng.random() < 0.5,
                     maxPeaks=rng.randint(0, 40))
        nf = rng.choice([0.0, 0.05, 0.2])
        if c_peak_detect(m, cfg_r, nf) != cs_peak_detect(
                m, dict(cfg_r, method=method.capitalize().replace(
                    "Localmaximum", "LocalMaximum")), nf):
            disagree += 1
    check("R2 the peak parity sweep: the C twin and the C# twin agree on "
          "400 randomized spectra (all 4 methods, ties, last-bin tones)",
          disagree == 0, "%d disagreements" % disagree)

    # R3 — THE REAL FIND, reproduced: at a target exactly x.5 bins the C
    # (lroundf = half away from zero) and the OLD C# (Math.Round = half
    # to even) pick DIFFERENT bins.
    f0 = 4.5 * df            # 210.9375 Hz — exactly 4.5 bins
    mag_m = [0.0] * (n // 2 + 1)
    mag_m[5] = 1.0           # the tone AT the away-bin; bin 4 is empty
    hcfg0 = dict(maxHarmonics=1, searchWidthBins=0, enableAliasing=False)
    c_one = c_harmonic_extract(mag_m, f0, fs, n, hcfg0)[0]
    old_one = cs_harmonic_extract(mag_m, f0, fs, n, hcfg0, round_half_even)[0]
    new_one = cs_harmonic_extract(mag_m, f0, fs, n, hcfg0, lround)[0]
    check("R3 the midpoint defect reproduced: f0 at exactly 4.5 bins — the C "
          "searches bin 5 (lroundf), the OLD C# searched bin 4 (half-to-even); "
          "the FIXED C# (AwayFromZero) matches the C",
          c_one["found"] and abs(c_one["freq"] - 5 * df) < 1e-12 and c_one["amp"] == 1.0
          and old_one["found"] and old_one["amp"] == 0.0
          and new_one == c_one,
          "C bin %s amp %s / old C# bin %.0f amp %s / fixed C# == C"
          % (c_one["freq"] / df, c_one["amp"], old_one["freq"] / df, old_one["amp"]))

    # R4 — the metrics site: the fundamental-bin conversion. f0 at 4.5
    # bins: the C excludes bin 5 (the tone there), the OLD C# excluded
    # bin 4 and counted the tone as the largest spur (SFDR finite vs inf).
    def metrics_sfdr(fund_bin, fund_amp, spur_bin, spur_amp, length):
        # the exclusion law of FFTA_ComputeMetricsF32 / FftMetrics.Compute
        excluded = {0, fund_bin}
        largest_spur = 0.0
        for k in range(1, length):
            if k in excluded:
                continue
            if k == spur_bin:
                largest_spur = spur_amp
        return (fund_amp / largest_spur if largest_spur > 0
                else float("inf"))

    sfdr_c = metrics_sfdr(lround(4.5), 1.0, 5, 100.0, n // 2 + 1)
    sfdr_old = metrics_sfdr(round_half_even(4.5), 1.0, 5, 100.0, n // 2 + 1)
    sfdr_new = metrics_sfdr(lround(4.5), 1.0, 5, 100.0, n // 2 + 1)
    check("R4 the metrics site: the fundamental at 4.5 bins excludes bin 5 "
          "in the C (the spur there is NOT a spur, SFDR infinite); the OLD "
          "C# excluded bin 4 and read the tone as the spur (SFDR -40 dB)",
          math.isinf(sfdr_c) and abs(sfdr_old - 0.01) < 1e-12
          and sfdr_new == sfdr_c,
          "C SFDR inf / old C# SFDR %.1f dB / fixed C# == C"
          % (20 * math.log10(sfdr_old)))

    # R5 — the harmonic-centre site is midpoint-SAFE by construction in
    # the standard flow: Extract reports the WINNING bin's frequency, and
    # (best*fs/n)/(fs/n) == best EXACTLY in IEEE double (both operands
    # are exact), so the centre conversion never sees a fraction at all.
    worst = 0.0
    for best in range(1, 513):
        for (fss, nn) in ((48000.0, 1024), (44100.0, 2048), (1000000.0, 4096),
                          (8000.0, 256), (48000.0, 512)):
            freq = best * fss / nn
            back = freq / (fss / nn)
            worst = max(worst, abs(back - best))
    check("R5 the harmonic-centre site is midpoint-safe by construction: "
          "Extract's reported frequency inverts to the integer bin EXACTLY "
          "(worst |round-trip - bin| %.2e over 5 rate/size grids)"
          % worst,
          worst == 0.0,
          "the .136 site still rides the away-from-zero law for hand-built "
          "inputs — one law, three sites")

    # R6 — the regression: every NON-midpoint target is unchanged by the
    # fix (the old and new C# agree bit-for-bit), and at EVERY midpoint
    # in the band the fixed C# now matches the C.
    mismatches = 0
    mid_old_diverge = 0
    mid_new_diverge = 0
    for half_bin in range(1, 500):
        f0r = half_bin * df + 0.5 * df      # every x.5 target in the band
        mag_r = [0.0] * (n // 2 + 1)
        c_r = c_harmonic_extract(mag_r, f0r, fs, n, hcfg0)[0]
        old_r = cs_harmonic_extract(mag_r, f0r, fs, n, hcfg0, round_half_even)[0]
        new_r = cs_harmonic_extract(mag_r, f0r, fs, n, hcfg0, lround)[0]
        if new_r != c_r:
            mid_new_diverge += 1
        if old_r != c_r:
            mid_old_diverge += 1
    for _ in range(300):
        f0r = rng.uniform(1.0, 0.45 * fs)
        if abs(f0r / df - math.floor(f0r / df) - 0.5) < 1e-9:
            continue                          # skip exact midpoints here
        mag_r = [0.0] * (n // 2 + 1)
        for _ in range(rng.randint(0, 4)):
            mag_r[rng.randrange(len(mag_r))] = round(rng.uniform(0.0, 1.0), 3)
        hc = dict(maxHarmonics=rng.randint(1, 16),
                  searchWidthBins=rng.randint(0, 3),
                  enableAliasing=rng.random() < 0.5)
        if cs_harmonic_extract(mag_r, f0r, fs, n, hc, round_half_even) != \
           cs_harmonic_extract(mag_r, f0r, fs, n, hc, lround):
            mismatches += 1
    # the old half-even law agreed with the C only where the floor was
    # ODD (both rounded up); it diverged at every EVEN-floor midpoint
    evens = len([b for b in range(1, 500) if b % 2 == 0])
    check("R6 the regression law: non-midpoint targets bit-identical old vs "
          "new over 300 random spectra; at the 499 in-band midpoints the "
          "fixed C# matches the C at every one, the OLD C# diverged at "
          "exactly the even floors (half-to-even rounds the odd floors up "
          "to the bin the C picks)",
          mismatches == 0 and mid_new_diverge == 0 and mid_old_diverge == evens,
          "old diverged at %d/%d midpoints (the even floors); fixed at %d/499"
          % (mid_old_diverge, evens, mid_new_diverge))

    # R7 — the fixed-law parity sweep: the C twin and the FIXED C# twin
    # agree on randomized fundamentals (midpoints included), aliasing on
    # and off, all widths.
    disagree = 0
    for _ in range(300):
        f0r = rng.choice([rng.uniform(1.0, 0.45 * fs),
                          (rng.randint(1, 500) + rng.choice([0.25, 0.5, 0.75])) * df])
        mag_r = [round(rng.uniform(0.0, 0.02), 4) for _ in range(n // 2 + 1)]
        for _ in range(rng.randint(0, 5)):
            mag_r[rng.randrange(len(mag_r))] = round(rng.uniform(0.0, 1.0), 3)
        hc = dict(maxHarmonics=rng.randint(1, 16),
                  searchWidthBins=rng.randint(0, 3),
                  enableAliasing=rng.random() < 0.5)
        if c_harmonic_extract(mag_r, f0r, fs, n, hc) != \
           cs_harmonic_extract(mag_r, f0r, fs, n, hc, lround):
            disagree += 1
    check("R7 the fixed-law parity sweep: the C twin and the FIXED C# twin "
          "agree on 300 randomized fundamentals (quarter/half/three-quarter "
          "bin targets included)",
          disagree == 0, "%d disagreements" % disagree)

    # R8 — the capacity clamps are the C's own constants (the ports'
    # 32/16 vs ffta_types.h's FFTA_MAX_PEAKS/FFTA_MAX_HARMONICS).
    big = dict(maxHarmonics=64, searchWidthBins=1, enableAliasing=True)
    check("R8 the capacity clamps are FFTA's own constants: 64 asked, 16 "
          "returned (FFTA_MAX_HARMONICS, ffta_types.h:31)",
          len(c_harmonic_extract([0.01] * 9, 100.0, fs, 16, big)) == 16
          and len(cs_harmonic_extract([0.01] * 9, 100.0, fs, 16, big, lround)) == 16)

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
