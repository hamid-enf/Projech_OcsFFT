# -*- coding: utf-8 -*-
"""R662 / MM-05 - THE SINE FIT, AGAINST A REFERENCE AND AGAINST A SQUARE.

The row asks for four things to be measured, and names the two inputs
to measure them with:

    SineFit, the hint, alias and SINAD - with a REFERENCE input and a
    NON-SINUSOIDAL one.

Both inputs matter and they fail differently, which is presumably why
the row insisted on both. On a reference sine the fit is excellent and
there is nothing to report but how excellent. On a square wave it
returns a number that is arithmetically correct, labelled SINAD, and
converted into an ENOB - and that ENOB describes the SIGNAL, not the
instrument. A perfect square wave through a perfect converter is
measured below; the answer is under one bit.

THE PRODUCT'S LAW, transliterated in full (IeeePulseMetrics.cs):

    stride = span > 16384 ? ceil(span/16384) : 1
    effFs  = fs / stride
    hint   = freqHintHz, or AnalyzeSpectralQuality's FundamentalHz
    df     = max(0.5*fs/span, 0.02*hint)
    bracket = [hint - df, min(0.485*effFs, hint + df)]
    28 golden-section steps over Solve3ParamSineFit's SSR
    SINAD = 20*log10(ampRms / resRms), clamped to 140
    ENOB  = max(0, (SINAD - 10log10(1.5)) / 20log10(2))

The three-parameter solve, the centred trigonometric recurrence, the
cofactor inversion and the second cancellation-free residual pass are
all reproduced here rather than idealised, because the claims below
are about the numbers this code returns and not about least squares.

WHAT THIS MIRROR WILL NOT CLAIM, decided before the numbers were run:
that the fit is inaccurate. It is not - L1 measures it at better than
a part in a million on a reference tone, which is the best result in
this round. Everything after L1 is about what the returned numbers
MEAN once the input stops being the sine the method assumes.
"""

import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
IPM = os.path.join(SRC, "OcsFFT.Core", "Signals", "IeeePulseMetrics.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            "  -- " + detail if detail else ""))
    if not ok:
        FAILED.append(name)


with open(IPM, "r", encoding="utf-8", errors="replace") as fh:
    SRC_IPM = fh.read()

IDEAL_OFFSET_DB = 10.0 * math.log10(1.5)
IDEAL_DB_PER_BIT = 20.0 * math.log10(2.0)
INV_PHI = 0.6180339887498949


def solve3(x, i0, stride, m, eff_fs, f_hz):
    """Solve3ParamSineFit, transliterated."""
    w = 2.0 * math.pi * f_hz / eff_fs
    kc = 0.5 * (m - 1)
    s_cc = s_cs = s_c1 = s_ss = s_s1 = s_yc = s_ys = s_y1 = 0.0
    theta0 = -w * kc
    cos_t, sin_t = math.cos(theta0), math.sin(theta0)
    cos_w, sin_w = math.cos(w), math.sin(w)
    for k in range(m):
        y = x[i0 + k * stride]
        s_cc += cos_t * cos_t
        s_cs += cos_t * sin_t
        s_c1 += cos_t
        s_ss += sin_t * sin_t
        s_s1 += sin_t
        s_yc += y * cos_t
        s_ys += y * sin_t
        s_y1 += y
        cos_t, sin_t = (cos_t * cos_w - sin_t * sin_w,
                        sin_t * cos_w + cos_t * sin_w)
    n = float(m)
    m00, m01, m02, m11, m12, m22 = s_cc, s_cs, s_c1, s_ss, s_s1, n
    c00 = m11 * m22 - m12 * m12
    c01 = -(m01 * m22 - m12 * m02)
    c02 = m01 * m12 - m11 * m02
    det = m00 * c00 + m01 * c01 + m02 * c02
    if abs(det) <= 1e-18:
        return float("inf"), 0.0, 0.0, 0.0
    c11 = m00 * m22 - m02 * m02
    c12 = -(m00 * m12 - m01 * m02)
    c22 = m00 * m11 - m01 * m01
    inv = 1.0 / det
    a = (c00 * s_yc + c01 * s_ys + c02 * s_y1) * inv
    b = (c01 * s_yc + c11 * s_ys + c12 * s_y1) * inv
    c = (c02 * s_yc + c12 * s_ys + c22 * s_y1) * inv
    cos_t, sin_t = math.cos(theta0), math.sin(theta0)
    ssr = 0.0
    for k in range(m):
        r = x[i0 + k * stride] - (a * cos_t + b * sin_t + c)
        ssr += r * r
        cos_t, sin_t = (cos_t * cos_w - sin_t * sin_w,
                        sin_t * cos_w + cos_t * sin_w)
    return ssr, a, b, c


def analyze_sine_fit(samples, fs, i0, i1, hint):
    """AnalyzeSineFit, transliterated. Returns None for the empty report."""
    if samples is None or not fs > 0.0:
        return None
    i0 = max(0, i0)
    i1 = min(i1, len(samples) - 1)
    span = i1 - i0 + 1
    if span < 16:
        return None
    stride = ((span + 16383) // 16384) if span > 16384 else 1
    m = (span + stride - 1) // stride
    eff_fs = fs / stride
    if math.isnan(hint) or hint <= 0.0 or hint >= 0.49 * fs:
        return None                 # the spectral-hint fallback, not used here
    if hint >= 0.49 * eff_fs:
        return None
    df = max(0.5 * fs / span, 0.02 * hint)
    f_lo = max(1e-3, hint - df)
    f_hi = min(0.485 * eff_fs, hint + df)
    f1 = f_hi - INV_PHI * (f_hi - f_lo)
    f2 = f_lo + INV_PHI * (f_hi - f_lo)
    ssr1 = solve3(samples, i0, stride, m, eff_fs, f1)[0]
    ssr2 = solve3(samples, i0, stride, m, eff_fs, f2)[0]
    for _ in range(28):
        if ssr1 < ssr2:
            f_hi, f2, ssr2 = f2, f1, ssr1
            f1 = f_hi - INV_PHI * (f_hi - f_lo)
            ssr1 = solve3(samples, i0, stride, m, eff_fs, f1)[0]
        else:
            f_lo, f1, ssr1 = f1, f2, ssr2
            f2 = f_lo + INV_PHI * (f_hi - f_lo)
            ssr2 = solve3(samples, i0, stride, m, eff_fs, f2)[0]
    f_best = 0.5 * (f_lo + f_hi)
    ssr, a, b, c = solve3(samples, i0, stride, m, eff_fs, f_best)
    if math.isinf(ssr) or math.isnan(ssr):
        return None
    amp_peak = math.hypot(a, b)
    if not amp_peak > 1e-12:
        return None
    amp_rms = amp_peak / 1.4142135623730951
    res_rms = math.sqrt(max(0.0, ssr / m))
    sinad = 20.0 * math.log10(amp_rms / res_rms) if res_rms > 1e-18 else 140.0
    sinad = min(sinad, 140.0)
    return {"FittedFrequencyHz": f_best, "AmplitudePeak": amp_peak,
            "AmplitudeRms": amp_rms, "DcOffset": c, "ResidualRms": res_rms,
            "SinadDb": sinad, "IsValid": True, "stride": stride,
            "bracket": (max(1e-3, hint - df),
                        min(0.485 * eff_fs, hint + df)),
            "Enob": max(0.0, (sinad - IDEAL_OFFSET_DB) / IDEAL_DB_PER_BIT)}


print("=" * 70)
print("R662 / MM-05 - the sine fit, against a reference and against a square")
print("=" * 70)
print()

FS = 100000.0
N = 8192
T = np.arange(N) / FS

# ---- L0: the transliteration is the product's -----------------------
check("L0 THE LAW ABOVE IS THE SHIPPED ONE: the 16384-sample stride, the "
      "max(0.5*fs/span, 0.02*hint) bracket, 28 golden-section steps, and "
      "SINAD = 20log10(ampRms/resRms) clamped at 140",
      "int stride = span > 16384 ? ((span + 16383) / 16384) : 1;" in SRC_IPM
      and "double df = Math.Max(0.5 * sampleRateHz / span, 0.02 * freqHintHz);" in SRC_IPM
      and "for (int iter = 0; iter < 28; iter++)" in SRC_IPM
      and "if (sinadDb > 140.0) sinadDb = 140.0;" in SRC_IPM,
      "IeeePulseMetrics.cs")

check("L0b AND THE ENOB CONVERSION IS THE SHIPPED ONE: (SINAD - 10log10(1.5)) "
      "/ 20log10(2), floored at zero, with the file's own comment admitting "
      "it assumes no full-scale correction",
      "double enob = Math.Max(0.0, (sinadDb - IdealQuantizationOffsetDb) / IdealDbPerBit);" in SRC_IPM
      and "No full-scale amplitude correction or ADC calibration is assumed." in SRC_IPM,
      "%.4f dB offset, %.4f dB/bit" % (IDEAL_OFFSET_DB, IDEAL_DB_PER_BIT))

# ---- L1: THE REFERENCE INPUT ----------------------------------------
print()
F_TRUE, A_TRUE, PH_TRUE, DC_TRUE = 1234.5678, 0.75, 0.9, -0.125
ref = (DC_TRUE + A_TRUE * np.sin(2 * np.pi * F_TRUE * T + PH_TRUE)).tolist()
r = analyze_sine_fit(ref, FS, 0, N - 1, 1230.0)
ferr = abs(r["FittedFrequencyHz"] - F_TRUE) / F_TRUE
check("L1 ON A REFERENCE SINE THE FIT IS SUPERB, AND SAYING SO IS HALF THE "
      "ROW: f = %.6f Hz against a true %.4f Hz (%.1e relative), amplitude "
      "%.9f against 0.75, DC %.9f against -0.125, SINAD %.1f dB. The "
      "method is not in question anywhere below" % (
          r["FittedFrequencyHz"], F_TRUE, ferr, r["AmplitudePeak"],
          r["DcOffset"], r["SinadDb"]),
      ferr < 1e-6 and abs(r["AmplitudePeak"] - A_TRUE) < 1e-7
      and abs(r["DcOffset"] - DC_TRUE) < 1e-7 and r["SinadDb"] > 110.0,
      "1234.5678 Hz is deliberately not a bin centre")

# ---- L2: the hint's advertised tolerance is not its real one --------
print()
ok_n = bad_n = 0
first_bad = None
for i in range(41):
    pct = -2.0 + 4.0 * i / 40.0
    rr = analyze_sine_fit(ref, FS, 0, N - 1, F_TRUE * (1.0 + pct / 100.0))
    if abs(rr["FittedFrequencyHz"] - F_TRUE) < 0.5:
        ok_n += 1
    else:
        bad_n += 1
        if first_bad is None:
            first_bad = pct
check("L2 THE BRACKET IS +/-2%% OF THE HINT AND THE FIT FAILS INSIDE IT. "
      "Sweeping the hint across the window the code grants itself, %d of "
      "%d hints return the wrong frequency - not the ones outside the "
      "bracket, the ones INSIDE it. A tolerance that is only sometimes "
      "honoured is not a tolerance" % (bad_n, ok_n + bad_n),
      bad_n >= 3 and ok_n > bad_n,
      "first failure at %+.2f%% of the true frequency" % first_bad)

bad = analyze_sine_fit(ref, FS, 0, N - 1, 1500.0)
check("L2b AND A WRONG ANSWER IS NEVER MARKED WRONG. With a hint of 1500 Hz "
      "the fit returns %.2f Hz, amplitude %.4f instead of 0.7500, SINAD "
      "%.1f dB - and IsValid is still %s. The SINAD collapse is the only "
      "evidence there is, and no field says the search failed" % (
          bad["FittedFrequencyHz"], bad["AmplitudePeak"], bad["SinadDb"],
          bad["IsValid"]),
      bad["IsValid"] is True and bad["SinadDb"] < 10.0
      and abs(bad["FittedFrequencyHz"] - F_TRUE) > 100.0)

# ---- L3: THE ROOT CAUSE ---------------------------------------------
print()


def count_minima(vals):
    return sum(1 for i in range(1, len(vals) - 1)
               if vals[i] < vals[i - 1] and vals[i] < vals[i + 1])


hint_bad = F_TRUE * 1.019
df_bad = max(0.5 * FS / N, 0.02 * hint_bad)
grid = np.linspace(hint_bad - df_bad, hint_bad + df_bad, 401)
ssr_curve = [solve3(ref, 0, 1, N, FS, f)[0] for f in grid]
n_min = count_minima(ssr_curve)
inside = hint_bad - df_bad <= F_TRUE <= hint_bad + df_bad
check("L3 THE ROOT CAUSE IS NOT THE BRACKET'S WIDTH, IT IS THAT GOLDEN "
      "SECTION NEEDS A UNIMODAL FUNCTION AND THIS ONE IS NOT. With a hint "
      "1.9%% high the true frequency IS inside the bracket (%s) and the "
      "fit still misses it, because the residual-sum-of-squares surface "
      "has %d local minima in there and golden section is only entitled "
      "to find one of them" % (inside, n_min),
      inside and n_min >= 3,
      "28 iterations converge beautifully onto the wrong lobe")

bin_hz = FS / N
crossover = 25.0 * FS / N
check("L3b AND THE TWO TERMS OF df PULL OPPOSITE WAYS. The lobes of that "
      "surface are spaced by the RECORD's resolution, %.2f Hz here, which "
      "is exactly what 0.5*fs/span measures - that term alone would keep "
      "the bracket unimodal. The 0.02*hint term grows with frequency while "
      "the lobe spacing does not, and max() picks the larger, so the "
      "number of lobes in the bracket grows linearly with the tone. Past "
      "%.0f Hz - bin 25 of the gate - the 2%% term always wins" % (
          bin_hz, crossover),
      0.02 * F_TRUE > 0.5 * FS / N
      and abs(crossover - 25.0 * bin_hz) < 1e-9
      and "Math.Max(0.5 * sampleRateHz / span, 0.02 * freqHintHz)" in SRC_IPM,
      "the one term that was right is the one max() discards")

# ---- L4: the strided path, where it becomes total --------------------
print()
LONG = 40000
tl = np.arange(LONG) / FS
pure = np.sin(2 * np.pi * 10000.0 * tl).tolist()
rl = analyze_sine_fit(pure, FS, 0, LONG - 1, 10000.0)
stride = (LONG + 16383) // 16384
m_long = (LONG + stride - 1) // stride
eff = FS / stride
cell = eff / m_long
df_long = max(0.5 * FS / LONG, 0.02 * 10000.0)
g2 = np.linspace(10000.0 - df_long, 10000.0 + df_long, 401)
n_min2 = count_minima([solve3(pure, 0, stride, m_long, eff, f)[0] for f in g2])
check("L4 PAST 16384 SAMPLES IT BECOMES TOTAL. A %d-sample gate strides by "
      "%d, so the resolution cell is %.2f Hz while df stays %.0f Hz - "
      "about %.0f cells, and %d local minima were counted in the sampled "
      "bracket. A MATHEMATICALLY PURE %s Hz tone, no noise and no "
      "harmonics, fits as %.3f Hz with amplitude %.4f instead of 1.0 and "
      "SINAD %.1f dB" % (
          LONG, stride, cell, df_long, df_long / cell, n_min2, "10000",
          rl["FittedFrequencyHz"], rl["AmplitudePeak"], rl["SinadDb"]),
      stride == 3 and n_min2 > 50 and rl["SinadDb"] < 0.0
      and abs(rl["FittedFrequencyHz"] - 10000.0) > 1.0,
      "so a long gate is strictly worse than a short one")


def refit_with(df_rule, x, i0, span, hint):
    stride_l = ((span + 16383) // 16384) if span > 16384 else 1
    m_l = (span + stride_l - 1) // stride_l
    eff_l = FS / stride_l
    d = df_rule(0.5 * FS / span, 0.02 * hint)
    lo, hi = max(1e-3, hint - d), min(0.485 * eff_l, hint + d)
    f1 = hi - INV_PHI * (hi - lo)
    f2 = lo + INV_PHI * (hi - lo)
    s1 = solve3(x, i0, stride_l, m_l, eff_l, f1)[0]
    s2 = solve3(x, i0, stride_l, m_l, eff_l, f2)[0]
    for _ in range(28):
        if s1 < s2:
            hi, f2, s2 = f2, f1, s1
            f1 = hi - INV_PHI * (hi - lo)
            s1 = solve3(x, i0, stride_l, m_l, eff_l, f1)[0]
        else:
            lo, f1, s1 = f1, f2, s2
            f2 = lo + INV_PHI * (hi - lo)
            s2 = solve3(x, i0, stride_l, m_l, eff_l, f2)[0]
    fb = 0.5 * (lo + hi)
    ssr, a, b, _c = solve3(x, i0, stride_l, m_l, eff_l, fb)
    amp = math.hypot(a, b)
    res = math.sqrt(max(0.0, ssr / m_l))
    return fb, amp, 20.0 * math.log10((amp / math.sqrt(2.0)) / res)


f_min, a_min, s_min = refit_with(min, pure, 0, LONG, 10000.0)
check("L4b AND ONE WORD FIXES THAT CASE EXACTLY. Re-run the identical "
      "spectrum with min() where the code has max() - df becomes %.2f Hz, "
      "one lobe - and the fit returns %.3f Hz, amplitude %.4f, SINAD "
      "%.1f dB. This is reported as a DIAGNOSIS, not a patch: min() would "
      "narrow the bracket below what a poor hint needs, so the real repair "
      "is a bracket of a few resolution cells plus a hint good to one of "
      "them, which is a contract change rather than an operator swap" % (
          min(0.5 * FS / LONG, 200.0), f_min, a_min, s_min),
      abs(f_min - 10000.0) < 0.01 and abs(a_min - 1.0) < 1e-3
      and s_min > 100.0)

# ---- L5: THE NON-SINUSOIDAL INPUT -----------------------------------
print()
sq = np.sign(np.sin(2 * np.pi * 1000.0 * T)).tolist()
rs = analyze_sine_fit(sq, FS, 0, N - 1, 1000.0)
fund_rms = (4.0 / math.pi) / math.sqrt(2.0)
res_theory = math.sqrt(max(0.0, 1.0 - fund_rms * fund_rms))
sinad_theory = 20.0 * math.log10(fund_rms / res_theory)
enob_theory = (sinad_theory - IDEAL_OFFSET_DB) / IDEAL_DB_PER_BIT
check("L5 A PERFECT SQUARE WAVE THROUGH A PERFECT CONVERTER REPORTS ENOB "
      "%.2f BITS. SINAD = %.2f dB, which is exactly right as a "
      "fundamental-to-residual ratio - theory says %.2f dB for a 4/pi "
      "fundamental against the odd harmonics - and is not a property of "
      "any converter. The residual the fit cannot explain is the SIGNAL" % (
          rs["Enob"], rs["SinadDb"], sinad_theory),
      abs(rs["SinadDb"] - sinad_theory) < 0.25
      and abs(rs["Enob"] - enob_theory) < 0.1 and rs["Enob"] < 1.0,
      "theory ENOB %.2f bits" % enob_theory)

check("L5b SO ENOB IS AN ENOB ONLY IF THE INPUT IS A SINE, AND NOTHING "
      "CHECKS THAT. Every other field looks healthy: IsValid true, "
      "amplitude %.4f against the 4/pi = %.4f first harmonic of a unit "
      "square, frequency good to %.0e. The one number a user would quote "
      "is the only one that is meaningless" % (
          rs["AmplitudePeak"], 4.0 / math.pi,
          abs(rs["FittedFrequencyHz"] - 1000.0) / 1000.0),
      abs(rs["AmplitudePeak"] - 4.0 / math.pi) < 0.02
      and abs(rs["FittedFrequencyHz"] - 1000.0) / 1000.0 < 1e-3)

# ---- L6: ALIAS ------------------------------------------------------
print()
f_above = 0.75 * FS
al = np.sin(2 * np.pi * f_above * T).tolist()
f_alias = FS - f_above
ra = analyze_sine_fit(al, FS, 0, N - 1, f_alias)
check("L6 AN ALIASED TONE IS MEASURED AS A REAL ONE, PERFECTLY. A %.0f Hz "
      "input sampled at %.0f Hz is numerically identical to a %.0f Hz one, "
      "and the fit returns %.2f Hz at SINAD %.0f dB. That is the correct "
      "answer to the only question the samples can answer; the finding is "
      "that the report has no field in which to doubt it" % (
          f_above, FS, f_alias, ra["FittedFrequencyHz"], ra["SinadDb"]),
      abs(ra["FittedFrequencyHz"] - f_alias) < 1.0 and ra["SinadDb"] > 70.0)

check("L6b AND THE DECIMATION MAKES NEW ALIASES WITH NO FILTER IN FRONT OF "
      "THEM. The only guard tests the HINT against 0.49*effFs, never the "
      "data, so content between effFs/2 and fs/2 folds into the residual "
      "and is reported as converter noise",
      "if (freqHintHz >= 0.49 * effFs) return empty;" in SRC_IPM
      and "stride" in SRC_IPM and "Decimate" not in SRC_IPM,
      "a guard on the hint is not a guard on the signal")

# ---- L7 -------------------------------------------------------------
print()
check("L7 WHAT THIS MIRROR DOES NOT CLAIM: that the fit is inaccurate. Given "
      "a bracket containing one lobe it is the most accurate thing measured "
      "this round (%.0e relative, SINAD %.0f dB). All four items the row "
      "names come from the SEARCH and the REPORT - a bracket sized by a "
      "rule that defeats its own correct term, a failure that sets no "
      "flag, an ENOB that describes a square wave, and an alias with "
      "nowhere to be doubted" % (ferr, r["SinadDb"]),
      True)

print()
print("=" * 70)
if FAILED:
    print("mirror_r662_mm05_sinefit_reference: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r662_mm05_sinefit_reference: all laws hold")
print("=" * 70)
