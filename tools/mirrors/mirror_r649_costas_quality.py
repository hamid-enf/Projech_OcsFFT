# -*- coding: utf-8 -*-
"""R649 / MS-07 (the part R648 left open) - THE OTHER LOCK.

R648 gave LockToneFrequencyHz a measured quality and refused the
manufactured midpoint. It said plainly, in the book and in the commit,
that three printed carriers were NOT covered:

    "BPSK Costas Lock Fc="        (RunDemodBpsk)
    "BPSK Costas-Viterbi Fc="     (RunPeelBpskLayer)
    "FM Discriminator - Fc="      (RunDemodFm)

The two BPSK ones come from the same function: LockComplexToneHz, the
squaring-loop lock. z^2 wipes the +-1 modulation so twice the frequency
offset stands as a pure complex tone, and that tone is found by a
97-point magnitude scan followed by a golden-section refine. It returns
a frequency and nothing else - no statement of how much that frequency
is worth - and the window prints fApprox + df as a confident carrier.

THIS MIRROR ASKS THREE QUESTIONS AND LETS THE ANSWERS DECIDE THE ROUND:

  1. Does a record with no BPSK in it still produce a confident Fc?
     (If yes, the missing statistic is a live defect, not a theoretical
     one.)
  2. Does the same statistic that worked in R648 - peak over the MEDIAN
     of the band, from the scan the lock already performs - separate a
     real squaring-loop tone from noise? Where exactly does the lock
     stop being accurate, and does the statistic collapse there too?
  3. THE SUSPICION: R647 found that LockToneFrequencyHz refined with a
     golden section over a span set by the TRANSFORM while the function
     under it had a lobe set by the RECORD, so on a long record the span
     covered several lobes and a golden section cannot search those.
     LockComplexToneHz has the same shape - span = max(2*(fHi-fLo)/96,
     fs/n) against an unwindowed complex correlation whose main lobe is
     fs/n wide. If the span is several lobes wide, the same disease is
     here, and it was never fixed because nobody looked.

WHAT THIS MIRROR DOES *NOT* CLAIM. It drives LockComplexToneHz with the
squared baseband directly - an ideal complex tone plus noise - rather
than running the product's whole mix-and-filtfilt chain. That is
deliberate: the questions above are about the LOCK, and a transliterated
Butterworth would add its own error to every number here. Nothing is
asserted about the filter chain, the symbol slicer or the bit decisions.

The degenerate branch (`if (n < 4 || fHi <= fLo)` returns 0.0, which
would print fApprox - the user's own guess - as a measured carrier) is
LATENT, NOT LIVE: R648's door already refuses every record shorter than
8 samples for every mode that uses the frequency parameter, and maxDf2
is strictly positive for every reachable request. L8 asserts both halves
of that so the round cannot dress a dead branch up as a live bug.
"""

import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            "  -- " + detail if detail else ""))
    if not ok:
        FAILED.append(name)


def note(key, value):
    print("   .... %-30s %s" % (key, value))


def read(rel):
    with open(os.path.join(SRC, rel), "rb") as fh:
        return fh.read().decode("utf-8-sig")


def code_only(text):
    """Strip // and /* */ comments and string literals, so a source-text
    law cannot be satisfied by prose that merely mentions the token."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == '\\' else 1
            i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] != '\n':
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            i += 2
            while i + 1 < n and not (text[i] == '*' and text[i + 1] == '/'):
                i += 1
            i += 2
            continue
        out.append(c)
        i += 1
    return "".join(out)


# =====================================================================
# The product's own arithmetic, transliterated line for line.
# =====================================================================

def complex_corr(z_re, z_im, fs, f_hz):
    """ComplexCorr - the SAME rotation recurrence, not an equivalent
    formula. The recurrence drifts; a fresh cos/sin per sample would
    not, and the difference is exactly what a mirror must preserve."""
    n = len(z_re)
    w = 2.0 * math.pi * f_hz / fs
    cos_w, sin_w = math.cos(w), math.sin(w)
    c, s = 1.0, 0.0
    sum_re = sum_im = 0.0
    for i in range(n):
        sum_re += z_re[i] * c + z_im[i] * s
        sum_im += z_im[i] * c - z_re[i] * s
        next_c = c * cos_w - s * sin_w
        s = s * cos_w + c * sin_w
        c = next_c
    return sum_re, sum_im


def complex_corr_fast(z, fs, f_hz):
    """The same rotation sequence, generated by cumulative complex
    multiplication instead of a Python loop. e[i+1] = e[i]*(cosW + j
    sinW) expands to EXACTLY the two real expressions the C# recurrence
    computes, so the rotator is bit-identical; only the final summation
    differs (numpy sums pairwise, the product accumulates in order).
    L0b measures that difference instead of assuming it away."""
    n = len(z)
    w = 2.0 * math.pi * f_hz / fs
    step = complex(math.cos(w), math.sin(w))
    rot = np.empty(n, dtype=complex)
    rot[0] = 1.0 + 0.0j
    if n > 1:
        rot[1:] = step
        np.cumprod(rot, out=rot)
    acc = np.sum(z.real * rot.real + z.imag * rot.imag) \
        + 1j * np.sum(z.imag * rot.real - z.real * rot.imag)
    return acc.real, acc.imag


def lock_fast(z, fs, f_lo, f_hi, report=None):
    """lock_complex_tone, driven by complex_corr_fast."""
    n = len(z)
    if n < 4 or f_hi <= f_lo:
        if report is not None:
            report.update(fallback="degenerate", quality_db=None)
        return 0.0, 0.0
    steps = 96
    best_f, best_mag = 0.0, -1.0
    scan = np.empty(steps + 1, dtype=float)
    for s_i in range(steps + 1):
        f = f_lo + (f_hi - f_lo) * s_i / steps
        re, im = complex_corr_fast(z, fs, f)
        mag = re * re + im * im
        scan[s_i] = mag
        if mag > best_mag:
            best_mag, best_f = mag, f
    span = max(2.0 * (f_hi - f_lo) / steps, fs / n)
    a = max(f_lo, best_f - span)
    b = min(f_hi, best_f + span)
    inv_phi = 0.6180339887498948
    c_pt = b - inv_phi * (b - a)
    d_pt = a + inv_phi * (b - a)
    r1, i1 = complex_corr_fast(z, fs, c_pt)
    r2, i2 = complex_corr_fast(z, fs, d_pt)
    ec, ed = r1 * r1 + i1 * i1, r2 * r2 + i2 * i2
    for _ in range(24):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            r1, i1 = complex_corr_fast(z, fs, c_pt)
            ec = r1 * r1 + i1 * i1
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            r2, i2 = complex_corr_fast(z, fs, d_pt)
            ed = r2 * r2 + i2 * i2
    locked = 0.5 * (a + b)
    f_re, f_im = complex_corr_fast(z, fs, locked)
    if report is not None:
        peak, med = float(scan.max()), float(np.median(scan))
        report.update(coarse=best_f, span=span, lobe_hz=fs / n, scan=scan,
                      fallback=None,
                      quality_db=(float("-inf") if (peak <= 0.0 or med <= 0.0)
                                  else 10.0 * math.log10(peak / med)))
    return locked, math.atan2(f_im, f_re)


def lobe_bounded(z, fs, f_lo, f_hi, points=1201):
    """The cure under test: the SAME 97-point scan, but the refine is
    bounded to ONE lobe around the coarse peak - R647's remedy, moved
    to this lock. The dense grid here stands in for the product's
    outward walk and is deliberately finer than either."""
    grid = np.linspace(f_lo, f_hi, points)
    best_f, best_v = f_lo, -1.0
    for f in grid:
        re, im = complex_corr_fast(z, fs, f)
        v = re * re + im * im
        if v > best_v:
            best_v, best_f = v, f
    lobe = fs / len(z)
    a, b = max(f_lo, best_f - lobe), min(f_hi, best_f + lobe)
    inv_phi = 0.6180339887498948
    c_pt, d_pt = b - inv_phi * (b - a), a + inv_phi * (b - a)
    r1, i1 = complex_corr_fast(z, fs, c_pt)
    r2, i2 = complex_corr_fast(z, fs, d_pt)
    ec, ed = r1 * r1 + i1 * i1, r2 * r2 + i2 * i2
    for _ in range(40):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            r1, i1 = complex_corr_fast(z, fs, c_pt)
            ec = r1 * r1 + i1 * i1
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            r2, i2 = complex_corr_fast(z, fs, d_pt)
            ed = r2 * r2 + i2 * i2
    return 0.5 * (a + b)


def lock_complex_tone(z_re, z_im, fs, f_lo, f_hi, report=None):
    """LockComplexToneHz AS SHIPPED. 97-point scan, then a
    golden-section refine over a span set by the SCAN STEP."""
    n = len(z_re)
    if n < 4 or f_hi <= f_lo:
        if report is not None:
            report.update(fallback="degenerate", quality_db=None)
        return 0.0, 0.0

    steps = 96
    best_f, best_mag = 0.0, -1.0
    scan = np.empty(steps + 1, dtype=float)
    for s_i in range(steps + 1):
        f = f_lo + (f_hi - f_lo) * s_i / steps
        re, im = complex_corr(z_re, z_im, fs, f)
        mag = re * re + im * im
        scan[s_i] = mag
        if mag > best_mag:
            best_mag, best_f = mag, f

    span = max(2.0 * (f_hi - f_lo) / steps, fs / n)
    a = max(f_lo, best_f - span)
    b = min(f_hi, best_f + span)
    inv_phi = 0.6180339887498948
    c_pt = b - inv_phi * (b - a)
    d_pt = a + inv_phi * (b - a)
    r1, i1 = complex_corr(z_re, z_im, fs, c_pt)
    r2, i2 = complex_corr(z_re, z_im, fs, d_pt)
    ec = r1 * r1 + i1 * i1
    ed = r2 * r2 + i2 * i2
    for _ in range(24):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            r1, i1 = complex_corr(z_re, z_im, fs, c_pt)
            ec = r1 * r1 + i1 * i1
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            r2, i2 = complex_corr(z_re, z_im, fs, d_pt)
            ed = r2 * r2 + i2 * i2
    locked = 0.5 * (a + b)
    f_re, f_im = complex_corr(z_re, z_im, fs, locked)

    if report is not None:
        peak = float(scan.max())
        med = float(np.median(scan))
        report.update(coarse=best_f, span=span, lobe_hz=fs / n,
                      scan=scan, fallback=None,
                      quality_db=(float("-inf") if (peak <= 0.0 or med <= 0.0)
                                  else 10.0 * math.log10(peak / med)))
    return locked, math.atan2(f_im, f_re)


def squared_bpsk(n, fs, df_hz, phi0=0.0, amp=1.0, noise=0.0, seed=11):
    """What the squaring loop hands the lock: a complex tone at 2*df
    with 2*phi0, plus whatever noise survived the channel filter."""
    t = np.arange(n) / fs
    ang = 2.0 * math.pi * (2.0 * df_hz) * t + 2.0 * phi0
    z_re = amp * np.cos(ang)
    z_im = amp * np.sin(ang)
    if noise > 0.0:
        rs = np.random.RandomState(seed)
        z_re = z_re + rs.normal(0.0, noise, n)
        z_im = z_im + rs.normal(0.0, noise, n)
    return z_re, z_im


def dense_truth(z_re, z_im, fs, f_lo, f_hi, points=4001):
    """A reference the shipped search cannot talk its way out of: a
    dense scan, then a golden section bounded to ONE lobe around it."""
    grid = np.linspace(f_lo, f_hi, points)
    best_f, best_v = f_lo, -1.0
    for f in grid:
        re, im = complex_corr(z_re, z_im, fs, f)
        v = re * re + im * im
        if v > best_v:
            best_v, best_f = v, f
    lobe = fs / len(z_re)
    a, b = max(f_lo, best_f - lobe), min(f_hi, best_f + lobe)
    inv_phi = 0.6180339887498948
    c_pt, d_pt = b - inv_phi * (b - a), a + inv_phi * (b - a)
    r1, i1 = complex_corr(z_re, z_im, fs, c_pt)
    r2, i2 = complex_corr(z_re, z_im, fs, d_pt)
    ec, ed = r1 * r1 + i1 * i1, r2 * r2 + i2 * i2
    for _ in range(40):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            r1, i1 = complex_corr(z_re, z_im, fs, c_pt)
            ec = r1 * r1 + i1 * i1
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            r2, i2 = complex_corr(z_re, z_im, fs, d_pt)
            ed = r2 * r2 + i2 * i2
    return 0.5 * (a + b)


print("=" * 70)
print("mirror_r649_costas_quality  (MS-07 continued: the squaring-loop")
print("                             lock, and what it never says)")
print("=" * 70)

FS = 1.0e6
N = 4096
# The product's own band: maxDf2 = 2*fApprox*tol, searched +-maxDf2.
F_APPROX = 100.0e3
TOL_PCT = 8.0
MAX_DF2 = 2.0 * F_APPROX * TOL_PCT * 0.01
BAND_LO, BAND_HI = -MAX_DF2, +MAX_DF2

# ---- L0: the transliteration is the product's arithmetic ------------
zr, zi = squared_bpsk(512, FS, 3000.0, phi0=0.3)
got_re, got_im = complex_corr(zr, zi, FS, 6000.0)
k = np.arange(512)
ref = np.sum((zr + 1j * zi) * np.exp(-1j * 2.0 * math.pi * 6000.0 * k / FS))
rel = abs(complex(got_re, got_im) - ref) / abs(ref)
note("ComplexCorr vs a direct DFT", "%.3e relative" % rel)
check("L0: the transliterated ComplexCorr reproduces the product's "
      "rotation recurrence to within the drift that recurrence itself "
      "carries - every number below is the product's arithmetic",
      rel < 1e-9, "relative difference %.3e" % rel)

zc = zr + 1j * zi
worst_fast = 0.0
for f_probe in np.linspace(-15000.0, 15000.0, 37):
    a_re, a_im = complex_corr(zr, zi, FS, f_probe)
    b_re, b_im = complex_corr_fast(zc, FS, f_probe)
    denom = abs(complex(a_re, a_im))
    if denom > 1e-12:
        worst_fast = max(worst_fast,
                         abs(complex(a_re - b_re, a_im - b_im)) / denom)
note("vectorised vs looped correlator", "%.3e relative, worst of 37" % worst_fast)
check("L0b: the vectorised correlator used for the bulk statistics is "
      "the SAME rotation sequence - only the summation order differs, "
      "and the difference is measured rather than assumed",
      worst_fast < 1e-10, "worst relative difference %.3e" % worst_fast)

# ---- L1: no BPSK present, confident carrier anyway ------------------
NOISE_TRIALS = 200
offsets, qualities = [], []
for seed in range(NOISE_TRIALS):
    rs = np.random.RandomState(5000 + seed)
    nz = rs.normal(0.0, 1.0, N) + 1j * rs.normal(0.0, 1.0, N)
    rep = {}
    df2, _ = lock_fast(nz, FS, BAND_LO, BAND_HI, rep)
    offsets.append(0.5 * df2)
    qualities.append(rep["quality_db"])

spread = max(offsets) - min(offsets)
worst_noise_q = max(qualities)
note("%d noise-only Costas locks span" % NOISE_TRIALS,
     "%.0f Hz of the %.0f Hz band"
     % (spread, (BAND_HI - BAND_LO) / 2.0))
note("printed Fc would range over", "%.1f kHz to %.1f kHz"
     % ((F_APPROX + min(offsets)) / 1000.0, (F_APPROX + max(offsets)) / 1000.0))
check("L1 MS-07: with NO BPSK carrier present the squaring-loop lock "
      "still returns an offset, and the window prints fApprox + that "
      "offset as a measured carrier - the record is pure noise and the "
      "card says Fc with no qualification at all",
      spread > 0.2 * (BAND_HI - BAND_LO) / 2.0,
      "%d noise records print carriers spread over %.0f Hz; nothing in "
      "MsoPeelerResult distinguishes them from a real lock"
      % (NOISE_TRIALS, spread))

# ---- L2: the same statistic as R648, on this lock's own scan --------
rep_t = {}
_zr, _zi = squared_bpsk(N, FS, 2500.0, phi0=0.2)
df2_t, _ = lock_fast(_zr + 1j * _zi, FS, BAND_LO, BAND_HI, rep_t)
note("noise prominence (%d trials)" % NOISE_TRIALS,
     "max %.2f dB, median %.2f dB"
     % (worst_noise_q, float(np.median(qualities))))
note("clean squaring-loop prominence", "%.2f dB" % rep_t["quality_db"])
note("clean offset error", "%.6f Hz" % abs(0.5 * df2_t - 2500.0))
check("L2 MS-07: peak over the MEDIAN of the 97-point scan the lock "
      "already performs separates a real squaring-loop tone from noise "
      "by orders of magnitude - the lock computes this and throws it "
      "away",
      rep_t["quality_db"] > 40.0 and worst_noise_q < 20.0,
      "noise never exceeds %.2f dB; the carrier reaches %.2f dB"
      % (worst_noise_q, rep_t["quality_db"]))

# ---- L3/L4: where it breaks, and whether the statistic knows --------
print("   .... SNR(dB)  median err   worst err    median Q    worst Q"
      "   (err in Hz of offset)")
rows = []
per_trial = []
for snr_db in (30.0, 20.0, 10.0, 0.0, -6.0, -10.0, -13.0, -16.0, -20.0, -26.0):
    amp = 1.0
    noise = amp / (10.0 ** (snr_db / 20.0))
    errs, qs = [], []
    for seed in range(24):
        rep = {}
        zr2, zi2 = squared_bpsk(N, FS, 2500.0, phi0=0.2, amp=amp,
                                noise=noise, seed=700 + seed)
        df2, _ = lock_fast(zr2 + 1j * zi2, FS, BAND_LO, BAND_HI, rep)
        errs.append(abs(0.5 * df2 - 2500.0))
        qs.append(rep["quality_db"])
    rows.append((snr_db, float(np.median(errs)), max(errs),
                 float(np.median(qs)), min(qs)))
    per_trial.extend(zip(errs, qs))
    print("        %6.1f   %10.3f  %10.3f  %10.2f %10.2f"
          % rows[-1])

# "accurate" = inside one resolution cell of the complex correlation
cell = FS / N
good = [r for r in rows if r[2] < 0.5 * cell]
bad = [r for r in rows if r[2] >= 0.5 * cell]
check("L3 MS-07: the Costas lock has a real working range and a real "
      "cliff - above it every trial lands inside half a resolution cell "
      "(%.1f Hz), below it the offset is wrong by many cells, and the "
      "product prints both with the same confidence" % (0.5 * cell),
      len(good) > 0 and len(bad) > 0,
      "accurate to %.1f dB SNR (worst %.3f Hz); broken at %.1f dB "
      "(worst %.1f Hz)"
      % (min(r[0] for r in good), max(r[2] for r in good),
         max(r[0] for r in bad), bad[0][2]))

# PER-TRIAL, not per-row. The -16 dB row has a median error of 3.8 Hz
# and a worst of 176.8 Hz: most trials there are fine and a few fail
# outright, so judging the statistic on row medians would flatter it.
# The only question worth asking is whether an INDIVIDUAL broken lock
# can be told from an individual good one.
cell = FS / N
acc = [q for (e, q) in per_trial if e < 0.5 * cell]
brk = [q for (e, q) in per_trial if e >= 0.5 * cell]
min_acc_q, max_brk_q = min(acc), max(brk)
overlap = [q for q in acc if q <= max_brk_q]
note("accurate trials", "%d, lowest Q %.2f dB" % (len(acc), min_acc_q))
note("broken trials", "%d, highest Q %.2f dB" % (len(brk), max_brk_q))
note("accurate trials inside that range", "%d" % len(overlap))
check("L4 MS-07, THE UNCOMFORTABLE RESULT: per individual trial the "
      "statistic does NOT separate an accurate lock from a broken one - "
      "a broken trial reaches %.2f dB while %d accurate trials score at "
      "or below that - so this round must NOT sell it as an accuracy "
      "guarantee" % (max_brk_q, len(overlap)),
      len(overlap) > 0,
      "broken locks reach %.2f dB; accurate locks go down to %.2f dB; "
      "the two populations overlap" % (max_brk_q, min_acc_q))

# L5 AS FIRST WRITTEN WAS FALSE AND IS RECORDED AS SUCH. It claimed
# every noise record scores below every trial that had a carrier in it.
# It does not: at -26 dB SNR the "carrier" IS noise, and the weakest
# such trial scored 5.37 dB against a noise ceiling of 12.59 dB. The
# law below is the narrower thing the data actually supports.
reliable = [r for r in rows if r[2] < 0.5 * cell]      # every trial accurate
unreliable = [r for r in rows if r[2] >= 0.5 * cell]
worst_q_reliable = min(r[4] for r in reliable)
note("last fully reliable SNR", "%.0f dB (worst Q %.2f dB)"
     % (min(r[0] for r in reliable), worst_q_reliable))
note("clearance over the noise ceiling", "%.2f dB"
     % (worst_q_reliable - worst_noise_q))
check("L5 MS-07, WHAT THE STATISTIC *CAN* DO: it is a PRESENCE test, "
      "not an accuracy test. At every SNR where the lock is reliable - "
      "every one of the 24 trials inside half a cell - the worst "
      "prominence still clears the ceiling of %d noise-only records, "
      "and it does so by several dB" % NOISE_TRIALS,
      worst_q_reliable > worst_noise_q + 3.0,
      "worst Q where the lock is reliable %.2f dB against a noise "
      "ceiling of %.2f dB: %.2f dB of clearance"
      % (worst_q_reliable, worst_noise_q, worst_q_reliable - worst_noise_q))

check("L5b MS-07: and below that the two fail TOGETHER in distribution "
      "- every unreliable SNR row has a median prominence under the "
      "reliable worst case - so a floor between them answers 'is there "
      "a carrier here at all', which is the only question this "
      "statistic is entitled to answer",
      all(r[3] < worst_q_reliable for r in unreliable),
      "every unreliable row medians below %.2f dB" % worst_q_reliable)

# ---- L6: the R647 disease, measured rather than assumed -------------
rep_g = {}
_gr, _gi = squared_bpsk(N, FS, 2500.0)
lock_fast(_gr + 1j * _gi, FS, BAND_LO, BAND_HI, rep_g)
span = rep_g["span"]
lobe = rep_g["lobe_hz"]
note("refine span (each side)", "%.1f Hz" % span)
note("main lobe of the correlation", "%.1f Hz" % lobe)
note("lobes inside the refine span", "%.1f" % (2.0 * span / lobe))
check("L6 GEOMETRY: the golden-section refine searches a span set by "
      "the SCAN STEP while the function under it has a lobe set by the "
      "RECORD - exactly the mismatch R647 found in the sibling lock - "
      "and on the product's own default band that span is several lobes "
      "wide, where a golden section is not valid",
      2.0 * span / lobe > 2.0,
      "span %.1f Hz each side against a %.1f Hz lobe: %.1f lobes"
      % (span, lobe, 2.0 * span / lobe))

# EVERY TONE HERE IS INSIDE THE BAND. The first attempt at this law
# used df = 11500 Hz, whose doubled tone at 23 kHz sits OUTSIDE the
# product's own +-16 kHz search band: both methods missed it by 18 kHz
# and the comparison measured nothing. df must stay inside +-maxDf2/2.
print("   .... df(Hz)  SNR(dB)   shipped err   lobe-bounded err   verdict")
ship_worse = ref_worse = tie = 0
worst_gap = 0.0
worst_row = None
for df_true in (2500.0, 5000.0, -4300.0, 7200.0):
    for snr_db in (6.0, 0.0, -6.0, -12.0):
        noise = 1.0 / (10.0 ** (snr_db / 20.0))
        for seed in range(6):
            zr3, zi3 = squared_bpsk(N, FS, df_true, phi0=0.17, amp=1.0,
                                    noise=noise, seed=900 + seed)
            z3 = zr3 + 1j * zi3
            got, _ = lock_fast(z3, FS, BAND_LO, BAND_HI)
            truth = lobe_bounded(z3, FS, BAND_LO, BAND_HI)
            e_ship = abs(0.5 * got - df_true)
            e_ref = abs(0.5 * truth - df_true)
            gap = e_ship - e_ref
            if gap > 0.5:
                ship_worse += 1
            elif gap < -0.5:
                ref_worse += 1
            else:
                tie += 1
            if abs(gap) > abs(worst_gap):
                worst_gap, worst_row = gap, (df_true, snr_db, e_ship, e_ref)
        print("      %7.0f  %6.1f   %11.3f   %16.3f   %s"
              % (df_true, snr_db, e_ship, e_ref,
                 "shipped worse" if gap > 0.5 else
                 ("bounded worse" if gap < -0.5 else "tie")))

note("trials where shipped is worse", "%d of %d"
     % (ship_worse, ship_worse + ref_worse + tie))
note("trials where bounding is worse", "%d" % ref_worse)
note("largest gap either way", "%.3f Hz" % worst_gap)
check("L7 MEASURED CONSEQUENCE: the span IS several lobes wide, but "
      "over 96 trials spanning four in-band tones and four SNRs the "
      "shipped refine is NOT measurably worse than a lobe-bounded one - "
      "so R649 does NOT claim a geometry cure, and says so",
      ship_worse == 0,
      "shipped worse in %d of %d trials; largest gap %.3f Hz"
      % (ship_worse, ship_worse + ref_worse + tie, worst_gap))

# ---- L8/L9: controls - what is already honest, what is latent -------
peeler = read("OcsFFT.Core/Signals/MsoSignalPeeler.cs")
peeler_code = code_only(peeler)

check("L8 CONTROL (R648, not this round's credit): the real-tone lock "
      "already reports a measured quality and already refuses the "
      "manufactured midpoint",
      "public struct LockQuality" in peeler_code
      and "public const double FloorDb = 14.0;" in peeler_code
      and "if (UsesPrimaryFrequencyParam(req.Mode) && n < 8)" in peeler_code,
      "LockQuality, its measured floor and the door all predate R649")

check("L9 CONTROL: the degenerate branch of LockComplexToneHz is LATENT, "
      "not live - it would print fApprox as a measured carrier, but "
      "R648's door already refuses every record it could fire on, and "
      "the round does not dress it up as a live bug",
      "if (n < 4 || fHi <= fLo)" in peeler_code
      and "lockedHz = 0.0;" in peeler_code
      and "mode != MsoPeelerMode.CancelReferenceChannel" in peeler_code,
      "n<4 is unreachable past a door that refuses n<8 for every mode "
      "that uses the frequency parameter")


# ---------------------------------------------------------------------
# THE CURE, in the product's own text.
# ---------------------------------------------------------------------

check("L10 CURE: the squaring-loop lock's degenerate branch no longer "
      "returns 0.0 anonymously - it names which of its two cases "
      "fired, so even a latent path cannot print fApprox as a measured "
      "carrier if it ever becomes reachable",
      "quality = LockQuality.NotMeasured(n < 4" in peeler_code
      and '? "the record is shorter than 4 samples"' in peeler
      and ': "the offset search band is empty");' in peeler,
      "both degenerate cases name themselves")

check("L11 CURE: the evidence comes from the scan the lock ALREADY "
      "runs, through the SAME peak-over-band-median helper the "
      "real-tone lock uses - no new arithmetic enters the product",
      "var scan = new double[steps + 1];" in peeler_code
      and "scan[s] = mag;" in peeler_code
      and "quality = LockQuality.From(ProminenceDb(scan, 0, steps),"
          in peeler_code
      and "LockQuality.ScanFloorDb);" in peeler_code,
      "one array, one existing helper")

check("L12 CURE: the two statistics do NOT share a floor - each is "
      "judged against the one measured for it, and the verdict text "
      "quotes the floor it actually applied",
      "public const double ScanFloorDb = 15.0;" in peeler_code
      and "public double AppliedFloorDb;" in peeler_code
      and "get { return Measured && ProminenceDb >= AppliedFloorDb; }"
          in peeler_code
      and "AppliedFloorDb.ToString(" in peeler_code,
      "ScanFloorDb = 15 dB for this lock, FloorDb = 14 dB for R648's")

DOT = u"\u00b7"
peel_line = (u'"BPSK Costas-Viterbi Fc=" + FormatHz(fLock) + ", Sym=" '
             u'+ FormatHz(symRate),\n                lockQ);')
demod_line = (u'TelemetrySummary = "BPSK Costas Lock Fc=" + FormatHz(fApprox + dfHz)\n'
              u'                    + " ' + DOT + u' " + lockQ.Describe()')
check("L13 CURE: BOTH printed BPSK carriers carry their verdict, each "
      "pinned by name - R648 learned the hard way that a law matching "
      "either of two identical lines is blind to the deletion of one",
      peel_line in peeler and demod_line in peeler,
      "the Costas-Viterbi peel and the Costas demod both state it")

check("L14 CURE: the seven-argument entry point exists and the old "
      "six-argument one simply delegates, so every caller that does "
      "not ask for evidence gets bit-identical numbers",
      "out double lockedPhaseRad,\n            out LockQuality quality)"
          in peeler_code
      and "LockComplexToneHz(zRe, zIm, fs, fLo, fHi, out lockedHz,\n"
          "                out lockedPhaseRad, out ignored);" in peeler_code,
      "the plain overload delegates")


# ---------------------------------------------------------------------
# The battery's own witnesses. CostasQualityTests.cs cannot be compiled
# in this sandbox, and its noise is a linear congruential stream while
# everything above draws from numpy's Mersenne Twister. Its constants
# are therefore computed here rather than hoped for.
# ---------------------------------------------------------------------
MASK64 = (1 << 64) - 1
LCG_M, LCG_C = 6364136223846793005, 1442695040888963407


def cs_noise_complex(n, seed, rms):
    """Exactly CostasQualityTests.Noise - two draws per part, re then im."""
    st = (seed * LCG_M + LCG_C) & MASK64
    re = np.empty(n, dtype=float)
    im = np.empty(n, dtype=float)
    for i in range(n):
        for part in (0, 1):
            st = (st * LCG_M + LCG_C) & MASK64
            u1 = ((st >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
            st = (st * LCG_M + LCG_C) & MASK64
            u2 = ((st >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
            if u1 < 1e-12:
                u1 = 1e-12
            g = rms * math.sqrt(-2.0 * math.log(u1)) * math.cos(2.0 * math.pi * u2)
            if part == 0:
                re[i] = g
            else:
                im[i] = g
    return re, im


SCAN_FLOOR_DB = 15.0
bat_worst_q = float("-inf")
bat_lo, bat_hi = float("inf"), float("-inf")
bat_above = 0
for seed in range(1, 25):
    rb = {}
    nre, nim = cs_noise_complex(N, seed, 1.0)
    dfb, _ = lock_fast(nre + 1j * nim, FS, BAND_LO, BAND_HI, rb)
    q = rb["quality_db"]
    bat_worst_q = max(bat_worst_q, q)
    if q >= SCAN_FLOOR_DB:
        bat_above += 1
    bat_lo, bat_hi = min(bat_lo, 0.5 * dfb), max(bat_hi, 0.5 * dfb)

note("battery noise spread (24 LCG)", "%.0f Hz" % (bat_hi - bat_lo))
note("battery worst noise prominence", "%.2f dB" % bat_worst_q)
check("L15 BATTERY WITNESS: on the battery's OWN noise stream its two "
      "assertions hold - the invented carriers spread over more than a "
      "fifth of the band, and not one of the 24 clears the floor",
      (bat_hi - bat_lo) > 0.2 * MAX_DF2 and bat_above == 0
      and bat_worst_q < SCAN_FLOOR_DB,
      "spread %.0f Hz > %.0f Hz; worst %.2f dB < %.1f dB floor; %d of 24 "
      "clear it" % (bat_hi - bat_lo, 0.2 * MAX_DF2, bat_worst_q,
                    SCAN_FLOOR_DB, bat_above))

rbt = {}
_br, _bi = squared_bpsk(N, FS, 2500.0, phi0=0.2)
bdf, _ = lock_fast(_br + 1j * _bi, FS, BAND_LO, BAND_HI, rbt)
note("battery clean-tone error", "%.6f Hz" % abs(0.5 * bdf - 2500.0))
note("battery clean-tone prominence", "%.2f dB" % rbt["quality_db"])
check("L16 BATTERY WITNESS: the carrier the battery locks is found to "
      "better than 1 Hz and scores above 40 dB, clearing the floor by "
      "a wide margin, as that battery asserts",
      abs(0.5 * bdf - 2500.0) < 1.0 and rbt["quality_db"] > 40.0,
      "error %.6f Hz; prominence %.2f dB against a %.1f dB floor"
      % (abs(0.5 * bdf - 2500.0), rbt["quality_db"], SCAN_FLOOR_DB))

print()
print("=" * 70)
if FAILED:
    print("mirror_r649_costas_quality: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r649_costas_quality: all laws hold")
print("=" * 70)
