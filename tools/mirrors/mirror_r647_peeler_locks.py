#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R647 FRONT A - MS-03 and MS-11: WHAT THE CARRIER LOCK ACTUALLY DOES.

MS-03 (خرابی) says the coarse stage is now full-rate and the targeted
stride alias is gone, but three things are still open: LEAKAGE,
COMPETING PEAKS, and THE LONG-RECORD FALLBACK.
MS-11 (بهینه‌سازی) says the search-width constants, the padding and the
leakage need A BENCHMARK AND A REFERENCE - measurements first, opinions
after.

This mirror is that reference. It rebuilds the lock from first
principles in Python (NOT by calling the product), measures what the
shipped algorithm does, and only then proposes a change.

THE SHIPPED LOCK (MsoSignalPeeler.LockToneFrequencyHz:1580)
  1. remove the mean;
  2. Welch spectrum, Hann, 50% overlap, transform length 4096 (short
     records: the next power of two above 2n) or 65536 (n >= 32768);
  3. the coarse answer is the ARGMAX BIN inside [fLo, fHi];
  4. refine: multiply the WHOLE record by one Hann window and hand
     f -> |X(f)|^2 to a 28-iteration golden section over
     bestF +- max(2*df, fs/max(16,n)), df = fs/fftLen.

THE DEFECT THIS MIRROR FINDS, in one line: step 4 searches a span fixed
by the WELCH transform while the function it searches has a main lobe
fixed by the RECORD. Those two are the same size only while the record
is no longer than the transform. Past that the span covers several
lobes, the span stops being unimodal, and a golden section on a
multimodal span is a coin toss - it converges, confidently, to whatever
local maximum the first two probes happen to bracket.

Run:  python3 tools/mirrors/mirror_r647_peeler_locks.py
"""

import math
import os
import re
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILED = []
NOTES = []


def check(name, ok, detail=""):
    print("   [%s] %s  -- %s" % ("ok " if ok else "FAIL", name, detail))
    if not ok:
        FAILED.append(name)


def note(key, value):
    NOTES.append((key, value))
    print("   .... %-28s %s" % (key, value))


def read(rel):
    with open(os.path.join(SRC, rel), "rb") as fh:
        return fh.read().decode("utf-8-sig")


def code_only(text):
    """Drop // comments and "string literals" so a source law cannot be
    satisfied by a sentence that merely MENTIONS the thing it pins."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == "\\" else 1
            i += 1
        elif c == "/" and i + 1 < n and text[i + 1] == "/":
            while i < n and text[i] != "\n":
                i += 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


# =====================================================================
# the shipped algorithm, transliterated
# =====================================================================
EVALS = {"n": 0}


def welch_spectrum(x_ac):
    """ComputeHannWelchSpectrum(xAc, applyHann: true, ...)."""
    n = len(x_ac)
    fft_len = 4096
    target = 65536 if n >= 32768 else max(4096, n * 2)
    while fft_len < target:
        fft_len <<= 1
    half = fft_len >> 1
    acc = np.zeros(half + 1)
    seg_len = min(n, (fft_len >> 1) if n <= 32768 else fft_len)
    hop = max(1, seg_len >> 1)
    denom = max(1, seg_len - 1)
    win = 0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(seg_len) / denom))
    max_start = max(0, n - seg_len)
    st, seg_count = 0, 0
    while True:
        buf = np.zeros(fft_len)
        take = min(seg_len, n - st)
        buf[:take] = x_ac[st:st + take] * win[:take]
        spec = np.fft.rfft(buf)
        acc += (spec.real ** 2 + spec.imag ** 2)
        seg_count += 1
        if st >= max_start:
            break
        st = st + hop if hop < max_start - st else max_start
    if seg_count > 1:
        acc /= seg_count
    return acc, fft_len, seg_len


def windowed_power_at(xw, fs, f):
    """WindowedPowerAt: the full-record single-bin projection. The
    product walks a rotation recurrence; this evaluates the angle
    directly. L0 below measures the difference and shows it is nine
    orders of magnitude under anything that matters here."""
    EVALS["n"] += 1
    th = 2.0 * math.pi * f / fs * np.arange(len(xw))
    re = float(np.dot(xw, np.cos(th)))
    im = -float(np.dot(xw, np.sin(th)))
    return re * re + im * im


def windowed_power_recurrence(xw, fs, f):
    """The product's actual loop, step for step - slow on purpose."""
    w = 2.0 * math.pi * f / fs
    cw, sw = math.cos(w), math.sin(w)
    c, s, re, im = 1.0, 0.0, 0.0, 0.0
    for v in xw:
        re += v * c
        im -= v * s
        c, s = c * cw - s * sw, s * cw + c * sw
    return re * re + im * im


def golden_max(fn, a, b, iterations=28):
    """GoldenSectionMax, step for step."""
    if b <= a:
        return a
    inv_phi = 0.6180339887498948
    c_pt = b - inv_phi * (b - a)
    d_pt = a + inv_phi * (b - a)
    ec, ed = fn(c_pt), fn(d_pt)
    for _ in range(iterations):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            ec = fn(c_pt)
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            ed = fn(d_pt)
    return 0.5 * (a + b)


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def lock_tone(x, fs, f_lo, f_hi, cured=False, iterations=28, span_mult=2.0,
              report=None):
    """LockToneFrequencyHz. cured=True adds the lobe-bracketing scan."""
    n = len(x)
    if f_hi <= f_lo or n < 8:
        return 0.5 * (f_lo + f_hi)
    xw = np.asarray(x, dtype=float) - float(np.mean(x))
    spectrum, fft_len, seg_len = welch_spectrum(xw)
    df = fs / fft_len
    first = max(0, int(math.floor(f_lo / df)))
    last = min(len(spectrum) - 1, int(math.ceil(f_hi / df)))
    best_bin = first + int(np.argmax(spectrum[first:last + 1]))
    best_f = clamp(best_bin * df, f_lo, f_hi)

    n_full = max(1, n - 1)
    xw = xw * (0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(n) / n_full)))
    span = max(span_mult * df, fs / max(16, n))
    a = max(f_lo, best_f - span)
    b = min(f_hi, best_f + span)
    if report is not None:
        report.update(coarse=best_f, df=df, span=span, a=a, b=b,
                      fft_len=fft_len, seg_len=seg_len, bin_hz=fs / n)
    if b <= a + 1e-9:
        return best_f

    def power(f):
        return windowed_power_at(xw, fs, f)

    if not cured:
        return golden_max(power, a, b, iterations)

    # ---- THE CURE -------------------------------------------------
    # The full-record Hann main lobe reaches zero 2 record-bins from the
    # peak, so a span of at most 4 record-bins is guaranteed unimodal and
    # is left EXACTLY as it was. A wider span is first sampled at one
    # record-bin, which cannot miss the main lobe, and the golden section
    # then runs inside the one lobe that won.
    bin_hz = fs / n
    points = int(math.ceil((b - a) / bin_hz))
    if points <= 4:
        if report is not None:
            report.update(scan_points=0)
        return golden_max(power, a, b, iterations)
    points = min(points, 512)
    step = (b - a) / points
    best_p, best_v = a, -1.0
    for j in range(points + 1):
        f = a + j * step
        v = power(f)
        if v > best_v:
            best_v, best_p = v, f
    if report is not None:
        report.update(scan_points=points + 1)
    lobe = 2.0 * bin_hz
    return golden_max(power, max(a, best_p - lobe), min(b, best_p + lobe), iterations)


def tone(n, fs, f0, amp=1.0, phase=0.0, extra=None, noise=0.0, seed=7):
    t = np.arange(n) / fs
    x = amp * np.sin(2.0 * math.pi * f0 * t + phase)
    if extra:
        for (f2, a2, p2) in extra:
            x = x + a2 * np.sin(2.0 * math.pi * f2 * t + p2)
    if noise > 0.0:
        x = x + np.random.RandomState(seed).normal(0.0, noise, n)
    return x


print("=" * 70)
print("mirror_r647_peeler_locks  (MS-03 leakage / competing peaks /")
print("                           long-record fallback, MS-11 benchmark)")
print("=" * 70)

FS = 1.0e6

# ---------------------------------------------------------------------
# L0: the transliteration is faithful
# ---------------------------------------------------------------------
small = tone(4096, FS, 73123.0)
mean_removed = small - small.mean()
hann = mean_removed * (0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(4096) / 4095)))
p_exact = windowed_power_at(hann, FS, 73123.0)
p_recur = windowed_power_recurrence(hann, FS, 73123.0)
rel = abs(p_exact - p_recur) / p_exact
note("transliteration.rel_err", "%.3e (exact angle vs the product's rotation)" % rel)
check("L0 CONTROL: this mirror computes the same projection the product "
      "computes - the rotation recurrence and the direct angle agree",
      rel < 1e-9,
      "relative difference %.2e on a 4096-sample record" % rel)

# ---------------------------------------------------------------------
# MS-11 BENCHMARK 1: how good is the COARSE stage, really?
# ---------------------------------------------------------------------
coarse_err = []
for n in (4096, 16384, 32768, 65536, 131072):
    for frac in (0.0, 0.17, 0.33, 0.5, 0.71):
        rep = {}
        df_guess = FS / (65536 if n >= 32768 else max(4096, 1 << (2 * n - 1).bit_length()))
        f0 = 100000.0 + frac * df_guess
        lock_tone(tone(n, FS, f0), FS, 50000.0, 150000.0, report=rep)
        coarse_err.append(abs(rep["coarse"] - f0) / rep["df"])
worst_coarse = max(coarse_err)
note("coarse.worst_err_bins", "%.3f Welch bins over %d cases" % (worst_coarse, len(coarse_err)))
check("L1 MS-11: the +-2*df search width is not a guess - the coarse "
      "argmax is never more than half a Welch bin out, so the shipped "
      "span carries a four-fold margin",
      worst_coarse <= 0.5 + 1e-9,
      "worst coarse error %.3f bins; span = 2.000 bins" % worst_coarse)

# ---------------------------------------------------------------------
# MS-03: THE LONG-RECORD FALLBACK
# ---------------------------------------------------------------------
ratio_rows = []
for n in (16384, 32768, 65536, 131072, 262144, 524288):
    rep = {}
    lock_tone(tone(n, FS, 100333.0), FS, 50000.0, 150000.0, report=rep)
    lobe = 2.0 * rep["bin_hz"]            # Hann main-lobe half-width
    ratio_rows.append((n, rep["span"] / lobe))
note("span_over_lobe", ", ".join("n=%d: %.1f" % r for r in ratio_rows))
check("L2 MS-03 (long record): the refine searches a span set by the "
      "WELCH transform while the function it searches has a main lobe "
      "set by the RECORD - past 65536 samples the span covers several "
      "lobes and stops being unimodal",
      all(r <= 1.01 for (n, r) in ratio_rows if n <= 65536)
      and max(r for (n, r) in ratio_rows) >= 4.0,
      "span/lobe: " + ", ".join("%d->%.1f" % r for r in ratio_rows))

# A clean tone does NOT break, and saying so is part of the measurement:
# the coarse answer sits in the middle of the span, so the golden section
# walks downhill towards the centre from both sides and finds the lobe
# anyway. The geometry alone is not the bug.
clean_rows = []
for n in (65536, 131072, 262144, 524288):
    rep = {}
    got = lock_tone(tone(n, FS, 100333.0), FS, 50000.0, 150000.0, report=rep)
    clean_rows.append((n, abs(got - 100333.0) / rep["bin_hz"]))
note("clean.err_record_bins", ", ".join("n=%d: %.4f" % r for r in clean_rows))
check("L3 CONTROL: a CLEAN tone is locked correctly at every record "
      "length - the multi-lobe span alone does not break the search, and "
      "a mirror that stopped here would have reported a bug that is not "
      "there",
      all(e < 0.01 for (_, e) in clean_rows),
      "worst %.4f record bins over four record lengths"
      % max(e for (_, e) in clean_rows))

# Put ANYTHING else in the span - the leakage of a close neighbour, or
# plain noise - and the comparison that the golden section makes at its
# first two probes is no longer "which side is the lobe on". It is
# "which of these two sidelobes is taller", and the answer to that is
# not a direction.
DFW = FS / 65536.0
cases = []
f_test = 100000.0 + 0.37 * DFW
for n in (32768, 65536, 262144, 524288):
    cases.append(("neighbour 0.70 at +0.6 Welch bins", n,
                  tone(n, FS, f_test, extra=[(f_test + 0.6 * DFW, 0.70, 0.9)]), f_test))
    cases.append(("noise at 0 dB SNR (seed 2)", n,
                  tone(n, FS, f_test, amp=1.0, noise=1.0, seed=2), f_test))
    cases.append(("noise at -6 dB SNR (seed 2)", n,
                  tone(n, FS, f_test, amp=0.5012, noise=1.0, seed=2), f_test))
hard_rows = []
for label, n, x, f0 in cases:
    rep = {}
    got = lock_tone(x, FS, 50000.0, 150000.0, report=rep)
    cured = lock_tone(x, FS, 50000.0, 150000.0, cured=True)
    hard_rows.append((label, n, abs(got - f0) / rep["bin_hz"],
                      abs(cured - f0) / rep["bin_hz"]))
for label, n, before, after in hard_rows:
    note("hard n=%-6d" % n, "%-34s %8.3f -> %6.3f record bins"
         % (label, before, after))
# The three signals at 262144 samples are already measured correctly.
# The SAME three signals, with twice as much data, are not. A longer
# record making a measurement worse is not a tolerance - it is a bug.
pairs = []
for label, n, before, after in hard_rows:
    if n == 524288:
        was = [b for (l2, n2, b, _) in hard_rows if l2 == label and n2 == 262144][0]
        pairs.append((label, was, before, after))
for label, was, now, after in pairs:
    note("doubling the record", "%-34s %6.3f -> %7.3f record bins" % (label, was, now))
check("L4 MS-03: the real defect needs all three of the row's words at "
      "once - a LONG RECORD, and LEAKAGE or a COMPETING PEAK inside the "
      "span. Then DOUBLING THE DATA MAKES THE ANSWER WORSE, silently",
      all(was < 0.01 for (_, was, _, _) in pairs)
      and all(now > 4.0 for (_, _, now, _) in pairs),
      "262144 samples: worst %.3f record bins; 524288 samples: worst "
      "%.3f" % (max(w for (_, w, _, _) in pairs),
                max(nw for (_, _, nw, _) in pairs)))

moved = max(abs(b - a) for (_, n, b, a) in hard_rows if n <= 262144)
check("L5 THE CURE: sample the span at one record-bin first - which "
      "cannot miss a main lobe four record-bins wide - then "
      "golden-section inside the lobe that won",
      all(a < 0.01 for (_, _, _, a) in pairs) and moved < 0.01,
      "the three broken cases land within %.3f record bins (were up to "
      "%.3f), and no case that was already right moves by more than "
      "%.1e" % (max(a for (_, _, _, a) in pairs),
                max(nw for (_, _, nw, _) in pairs), moved))

# THE UNIT WITNESS THE BATTERY USES. A 16,384-sample record searched
# over a span eight lobes wide is the same GEOMETRY as a 524,288-sample
# record searched over the span the Welch transform hands it, and it
# costs a thirty-second of the arithmetic - so the battery can carry it.
# The golden section puts its first two probes at +-6 record bins; park
# a half-amplitude decoy on one of them and the search never looks at
# the carrier again.
UN = 16384
UBIN = FS / UN
uf0 = 100000.0 + 0.37 * UBIN
unit = tone(UN, FS, uf0, extra=[(uf0 + 6.0 * UBIN, 0.5, 0.9)])
uxw = (unit - unit.mean()) * (0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(UN) / (UN - 1))))
ua, ub = uf0 - 16.0 * UBIN, uf0 + 16.0 * UBIN
u_old = (golden_max(lambda f: windowed_power_at(uxw, FS, f), ua, ub, 28) - uf0) / UBIN


def cured_refine(xw, fs, a, b, bin_hz):
    pts = int(math.ceil((b - a) / bin_hz))
    if pts <= 4:
        return golden_max(lambda f: windowed_power_at(xw, fs, f), a, b, 28)
    pts = min(pts, 512)
    stp = (b - a) / pts
    bf, bv = a, -1.0
    for j in range(pts + 1):
        f = a + j * stp
        v = windowed_power_at(xw, fs, f)
        if v > bv:
            bv, bf = v, f
    return golden_max(lambda f: windowed_power_at(xw, fs, f),
                      max(a, bf - 2.0 * bin_hz), min(b, bf + 2.0 * bin_hz), 28)


u_new = (cured_refine(uxw, FS, ua, ub, UBIN) - uf0) / UBIN
note("unit.decoy_witness", "legacy %+.4f, cured %+.4f record bins (decoy at +6.0000)"
     % (u_old, u_new))
check("L5b THE BATTERY'S UNIT WITNESS: a half-amplitude decoy parked on "
      "the golden section's first probe wins outright - the search "
      "returns the DECOY, six record bins from the carrier",
      abs(u_old - 6.0) < 0.1 and abs(u_new) < 0.05,
      "legacy returns %+.4f bins (the decoy), the cure returns %+.4f"
      % (u_old, u_new))

# the span is inside one lobe: the cure must not touch it
nar_a, nar_b = uf0 - 1.5 * UBIN, uf0 + 1.5 * UBIN
check("L5c CONTROL: the same record with a span inside one lobe is "
      "bit-identical under the cure",
      golden_max(lambda f: windowed_power_at(uxw, FS, f), nar_a, nar_b, 28)
      == cured_refine(uxw, FS, nar_a, nar_b, UBIN),
      "a 3-record-bin span never triggers the scan")

# the control that matters: the short-record answer must not move AT ALL
identical = []
for n in (4096, 16384, 32768, 65536):
    for f0 in (100333.0, 71234.5, 123456.7):
        x = tone(n, FS, f0)
        identical.append(lock_tone(x, FS, 50000.0, 150000.0)
                         == lock_tone(x, FS, 50000.0, 150000.0, cured=True))
check("L6 CONTROL: every record the transform already covered gets the "
      "BIT-IDENTICAL answer - the scan cannot run while the span is "
      "inside one lobe",
      all(identical),
      "%d/%d records bit-identical" % (sum(identical), len(identical)))

EVALS["n"] = 0
lock_tone(tone(524288, FS, 100333.0), FS, 50000.0, 150000.0)
shipped_evals = EVALS["n"]
EVALS["n"] = 0
lock_tone(tone(524288, FS, 100333.0), FS, 50000.0, 150000.0, cured=True)
cured_evals = EVALS["n"]
note("refine.evaluations", "shipped %d -> cured %d full-record projections"
     % (shipped_evals, cured_evals))
check("L7 MS-11: and the price of the cure is counted, not estimated",
      cured_evals <= 4 * shipped_evals,
      "%d -> %d projections (+%.0f%%) on the 524288-sample record"
      % (shipped_evals, cured_evals, 100.0 * (cured_evals - shipped_evals) / shipped_evals))

# ---------------------------------------------------------------------
# MS-03: COMPETING PEAKS and LEAKAGE - the reference the row asks for
# ---------------------------------------------------------------------
N2 = 32768
BIN2 = FS / N2
f0 = 100000.0 + 0.3 * BIN2
boundary = []
for amp in (0.5, 0.9, 1.1, 2.0):
    jumped_at = None
    for sep_bins in (0.5, 1.0, 2.0, 4.0, 8.0, 16.0, 32.0):
        x = tone(N2, FS, f0, extra=[(f0 + sep_bins * BIN2, amp, 0.9)])
        got = lock_tone(x, FS, 50000.0, 150000.0)
        on_main = abs(got - f0) < 0.5 * BIN2
        if not on_main and jumped_at is None:
            jumped_at = sep_bins
    boundary.append((amp, jumped_at))
note("competing.jump_separation",
     ", ".join("amp %.1f -> %s" % (a, "never" if s is None else "%.1f bins" % s)
               for (a, s) in boundary))
check("L8 MS-03 (competing peaks): the lock follows the LARGER tone, "
      "with no opinion about which one the operator meant - the "
      "crossover is the amplitude, not the separation",
      all(s is None for (a, s) in boundary if a < 1.0)
      and all(s is not None for (a, s) in boundary if a > 1.0),
      "a weaker neighbour never wins at any separation; a stronger one "
      "always does")

leak_rows = []
for sep_bins in (0.5, 1.0, 2.0, 4.0, 8.0):
    x = tone(N2, FS, f0, extra=[(f0 + sep_bins * BIN2, 0.5, 0.9)])
    got = lock_tone(x, FS, 50000.0, 150000.0)
    leak_rows.append((sep_bins, (got - f0) / BIN2))
note("leakage.pull_record_bins",
     ", ".join("%.1f bins apart -> pulled %+.4f" % r for r in leak_rows))
worst_pull = max(abs(p) for (_, p) in leak_rows)
check("L9 MS-03 (leakage): a half-amplitude neighbour still PULLS the "
      "lock, and the pull is a measured number instead of a worry",
      worst_pull < 0.5,
      "worst pull %.4f record bins, at the closest separation tested" % worst_pull)

# ---------------------------------------------------------------------
# MS-11 BENCHMARK 2: the iteration count
# ---------------------------------------------------------------------
iter_rows = []
x_iter = tone(65536, FS, 100333.0)
for iters in (8, 12, 16, 20, 24, 28):
    got = lock_tone(x_iter, FS, 50000.0, 150000.0, iterations=iters)
    iter_rows.append((iters, abs(got - 100333.0) / (FS / 65536)))
note("iterations.err_record_bins",
     ", ".join("%d: %.2e" % r for r in iter_rows))
floor_28 = iter_rows[-1][1]
check("L10 MS-11: the 28 golden iterations are NOT the accuracy limit - "
      "they converge geometrically to a millionth of a record bin, a "
      "thousand times finer than the leakage pull measured above. The "
      "span is the limit; the iteration count is only the price",
      floor_28 < 1e-5 and iter_rows[2][1] < 1e-3,
      "28 iterations -> %.1e record bins, 16 -> %.1e, while a "
      "half-amplitude neighbour pulls %.3f" % (floor_28, iter_rows[2][1], worst_pull))

# ---------------------------------------------------------------------
# the product carries the cure
# ---------------------------------------------------------------------
peeler_cs = code_only(read("OcsFFT.Core/Signals/MsoSignalPeeler.cs"))
check("L11 the cure is in the product, not only in this mirror",
      "internal static double RefineTonePeakHz(" in peeler_cs
      and "double binHz = fs / n;" in peeler_cs
      and "if (points <= 4)" in peeler_cs
      and "private const int MaxLobeScanPoints = " in peeler_cs
      and "if (points > MaxLobeScanPoints) points = MaxLobeScanPoints;" in peeler_cs,
      "MsoSignalPeeler.RefineTonePeakHz - scan at one record bin, then "
      "golden inside the lobe")
# R667 (MS-03) split the single-expression return so the result can be
# examined before it is handed back (a refinement that came back sitting
# on its own search boundary is a CLAMP, and the quality object now says
# so). The law this check defends is unchanged and is stated directly
# rather than through one line's shape: the lock refines through the
# bracketing scan, and never calls the golden section itself.
_lock_body = peeler_cs[peeler_cs.index("double LockToneFrequencyHz("):]
_lock_body = _lock_body[:_lock_body.index("\n        private static double EnvelopeConstancyDb")]
check("L12 and the lock calls it instead of calling the golden section "
      "straight",
      "RefineTonePeakHz(xFullWin, fs, a, b)" in peeler_cs
      and "GoldenSectionMax(" not in _lock_body,
      "LockToneFrequencyHz hands the refine to the bracketing scan and "
      "calls no golden section of its own")

tests_cs = code_only(read("OcsFFT.Core/SelfTest/PeelerLockTests.cs"))
for needle, label in (("RefineTonePeakHz", "the cure is exercised"),
                      ("524288", "the long record that used to miss"),
                      ("65536", "the record that must not move")):
    check("L13 the battery asserts the measured witness", needle in tests_cs,
          "%s (%s)" % (needle, label))
check("L13a the battery is wired into the suite",
      "PeelerLockTests.Run" in code_only(read("OcsFFT.Core/SelfTest/SelfTestHost.cs")),
      "SelfTestHost.cs calls PeelerLockTests.Run")

print()
print("=" * 70)
if FAILED:
    print("mirror_r647_peeler_locks: %d FAILURE(S)" % len(FAILED))
    for name in FAILED:
        print("   - %s" % name)
    print("=" * 70)
    sys.exit(1)
print("mirror_r647_peeler_locks: all laws hold")
print("=" * 70)
