# -*- coding: utf-8 -*-
"""R648 / MS-07 - THE LOCK THAT NEVER SAYS IT DID NOT FIND ANYTHING.

The row: «کیفیت lock و fallback/non-finite باید صریح بمانند، نه خروجی
مطمئن جعلی» - lock quality and the fallback / non-finite paths must stay
EXPLICIT, not a confident-looking output.

WHAT IS ALREADY HONEST, AND MUST NOT BE RE-LITIGATED. MsoSignalPeeler
.Process refuses at the door: a non-finite sample, a non-finite rate, a
non-finite parameter, a missing reference channel and a non-finite input
RMS each return Unavailable(reason) with every number set to NaN. That
half of the row is DONE and this mirror asserts it as a control, so the
round cannot claim credit for it.

WHAT IS NOT. Past the door, LockToneFrequencyHz ALWAYS returns a
double, and MsoPeelerResult has no field that says how much that double
is worth:

  * `if (fHi <= fLo || n < 8) return 0.5 * (fLo + fHi);` - with fewer
    than eight samples the function returns the MIDPOINT OF THE USER'S
    OWN SEARCH BAND. It is not a measurement of anything; it is the
    user's parameter handed back, and it reaches ImpactText as
    "Fc=3.500 kHz" exactly like a real lock.
  * White noise with no tone in it locks just as confidently: the argmax
    of noise is a bin, a bin is a frequency, and the frequency is
    printed with no statement that nothing was there.
  * A DC-only or zero-energy record does the same.

THE SHAPE OF THE CURE THIS MIRROR MEASURES. One statistic, computed
from the spectrum the lock already builds: the prominence of the chosen
peak over the median of the search band, in dB. The threshold is NOT
chosen by taste - L4 measures where the lock's own frequency error
crosses half a record bin, and L5 shows the statistic crosses its
threshold at the same place, which is the only thing that makes a
quality number worth printing.

Laws L0-L6 measure today's product. L7+ read the C# source.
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
    print("   .... %-28s %s" % (key, value))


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
# The product's own arithmetic, transliterated (verified against the C#
# by mirror_r647_peeler_locks.py L0 at 1.70e-13 relative).
# =====================================================================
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
    th = 2.0 * math.pi * f / fs * np.arange(len(xw))
    re = float(np.dot(xw, np.cos(th)))
    im = -float(np.dot(xw, np.sin(th)))
    return re * re + im * im


def golden_max(fn, a, b, iterations=28):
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


def lock_tone(x, fs, f_lo, f_hi, report=None):
    """LockToneFrequencyHz AS SHIPPED after R647 (with the lobe scan)."""
    n = len(x)
    if f_hi <= f_lo or n < 8:
        if report is not None:
            report.update(fallback="midpoint", quality_db=None)
        return 0.5 * (f_lo + f_hi)
    xw = np.asarray(x, dtype=float) - float(np.mean(x))
    spectrum, fft_len, seg_len = welch_spectrum(xw)
    df = fs / fft_len
    first = max(0, int(math.floor(f_lo / df)))
    last = min(len(spectrum) - 1, int(math.ceil(f_hi / df)))
    best_bin = first + int(np.argmax(spectrum[first:last + 1]))
    best_f = clamp(best_bin * df, f_lo, f_hi)

    band = spectrum[first:last + 1]
    peak = float(band.max())
    med = float(np.median(band))
    quality = float("-inf") if (peak <= 0.0 or med <= 0.0) else 10.0 * math.log10(peak / med)

    n_full = max(1, n - 1)
    xw = xw * (0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(n) / n_full)))
    span = max(2.0 * df, fs / max(16, n))
    a = max(f_lo, best_f - span)
    b = min(f_hi, best_f + span)
    if report is not None:
        report.update(coarse=best_f, df=df, bin_hz=fs / n, quality_db=quality,
                      fallback=None, band_bins=len(band))
    if b <= a + 1e-9:
        if report is not None:
            report.update(fallback="degenerate-span")
        return best_f

    def power(f):
        return windowed_power_at(xw, fs, f)

    bin_hz = fs / n
    points = int(math.ceil((b - a) / bin_hz))
    if points <= 4:
        return golden_max(power, a, b, 28)
    points = min(points, 512)
    step = (b - a) / points
    best_p, best_v = a, -1.0
    for j in range(points + 1):
        f = a + j * step
        v = power(f)
        if v > best_v:
            best_v, best_p = v, f
    lobe = 2.0 * bin_hz
    return golden_max(power, max(a, best_p - lobe), min(b, best_p + lobe), 28)


def tone(n, fs, f0, amp=1.0, phase=0.0, noise=0.0, seed=7):
    t = np.arange(n) / fs
    x = amp * np.sin(2.0 * math.pi * f0 * t + phase)
    if noise > 0.0:
        x = x + np.random.RandomState(seed).normal(0.0, noise, n)
    return x


print("=" * 70)
print("mirror_r648_lock_quality  (MS-07: the lock that never says it")
print("                           did not find anything)")
print("=" * 70)

FS = 1.0e6

# ---------------------------------------------------------------------
# L1 - THE MANUFACTURED NUMBER.
# ---------------------------------------------------------------------
f_lo, f_hi = 50000.0, 150000.0
short_zero = np.zeros(4)
short_tone = tone(4, FS, 100000.0)
r1, r2 = {}, {}
a1 = lock_tone(short_zero, FS, f_lo, f_hi, r1)
a2 = lock_tone(short_tone, FS, f_lo, f_hi, r2)
mid = 0.5 * (f_lo + f_hi)
note("4 samples of silence", "%.3f Hz" % a1)
note("4 samples of a 100 kHz tone", "%.3f Hz" % a2)
check("L1 MS-07: with fewer than eight samples the lock returns the "
      "MIDPOINT OF THE USER'S OWN BAND - silence and a real tone produce "
      "the identical number, so the output carries no information about "
      "the input at all",
      a1 == mid and a2 == mid and r1["fallback"] == "midpoint",
      "both return %.1f Hz = 0.5*(%.0f+%.0f), and nothing in the result "
      "says it was not measured" % (a1, f_lo, f_hi))

# ---------------------------------------------------------------------
# L2 - NOISE IS LOCKED AS CONFIDENTLY AS A TONE.
# ---------------------------------------------------------------------
N = 8192
NOISE_TRIALS = 200
noise_locks, noise_q = [], []
for seed in range(NOISE_TRIALS):
    xn = np.random.RandomState(1000 + seed).normal(0.0, 1.0, N)
    rep = {}
    noise_locks.append(lock_tone(xn, FS, f_lo, f_hi, rep))
    noise_q.append(rep["quality_db"])
rep_t = {}
f_true = 100000.0
clean = lock_tone(tone(N, FS, f_true), FS, f_lo, f_hi, rep_t)
spread = max(noise_locks) - min(noise_locks)
note("%d noise-only locks span" % NOISE_TRIALS, "%.0f Hz of the %.0f Hz band"
     % (spread, f_hi - f_lo))
note("clean tone lock error", "%.6f Hz" % abs(clean - f_true))
check("L2 MS-07: with NO tone present the lock still returns a frequency, "
      "scattered across the whole search band - it is the argmax of "
      "noise, reported in the same field, with the same confidence, as a "
      "real carrier",
      spread > 0.5 * (f_hi - f_lo) and abs(clean - f_true) < 1.0,
      "noise answers spread over %.0f Hz; the tone is found to %.3f Hz; "
      "NOTHING in MsoPeelerResult distinguishes the two"
      % (spread, abs(clean - f_true)))

# ---------------------------------------------------------------------
# L3 - A STATISTIC THAT DOES DISTINGUISH THEM.
# ---------------------------------------------------------------------
worst_noise_q = max(noise_q)
note("noise prominence (%d trials)" % NOISE_TRIALS,
     "max %.2f dB, median %.2f dB" % (worst_noise_q, float(np.median(noise_q))))
note("clean tone prominence", "%.2f dB" % rep_t["quality_db"])
check("L3 MS-07: the peak-over-band-median prominence of the SAME "
      "spectrum the lock already builds separates them by orders of "
      "magnitude - this is a measurement the product throws away",
      worst_noise_q < 20.0 and rep_t["quality_db"] > 60.0,
      "noise never exceeds %.2f dB; the tone reaches %.2f dB"
      % (worst_noise_q, rep_t["quality_db"]))

# ---------------------------------------------------------------------
# L4 - WHERE THE LOCK ACTUALLY STOPS WORKING (measured, not assumed).
# ---------------------------------------------------------------------
bin_hz = FS / N
rows = []
for snr_db in (30.0, 20.0, 10.0, 0.0, -10.0, -18.0, -24.0, -28.0,
               -32.0, -34.0, -36.0, -38.0, -40.0, -44.0):
    amp = math.sqrt(2.0) * (10.0 ** (snr_db / 20.0))
    errs, qs = [], []
    for seed in range(12):
        x = tone(N, FS, f_true, amp=amp, noise=1.0, seed=300 + seed)
        rep = {}
        got = lock_tone(x, FS, f_lo, f_hi, rep)
        errs.append(abs(got - f_true))
        qs.append(rep["quality_db"])
    rows.append((snr_db, float(np.median(errs)), max(errs),
                 float(np.median(qs)), min(qs)))
print("   .... SNR(dB)  median err   worst err   median Q   worst Q"
      "   (err in record bins of %.1f Hz)" % bin_hz)
for snr_db, mederr, maxerr, medq, minq in rows:
    print("        %6.1f   %9.3f   %9.3f   %8.2f   %7.2f"
          % (snr_db, mederr / bin_hz, maxerr / bin_hz, medq, minq))
good = [r for r in rows if r[2] < 0.5 * bin_hz]
bad = [r for r in rows if r[2] >= 0.5 * bin_hz]
check("L4 MS-07 (and the lock is GOOD, which is why this matters): every "
      "trial lands inside half a record bin all the way down to %s dB "
      "SNR, and only then does the answer start coming back wrong by "
      "whole bins - the product prints both with the same confidence"
      % (("%.0f" % min(r[0] for r in good)) if good else "n/a"),
      len(good) > 0 and len(bad) > 0,
      "accurate to %.1f dB SNR (worst %.3f bins); broken at %.1f dB "
      "(worst %.2f bins)"
      % (min(r[0] for r in good), max(r[2] for r in good) / bin_hz,
         max(r[0] for r in bad), bad[0][2] / bin_hz))

# ---------------------------------------------------------------------
# L5 - THE STATISTIC PREDICTS THE FAILURE (what makes it worth printing).
# ---------------------------------------------------------------------
q_at_last_good = min(r[4] for r in good)
q_at_first_bad = max(r[3] for r in bad)
note("worst Q where the lock is good", "%.2f dB" % q_at_last_good)
note("best median Q where it is bad", "%.2f dB" % q_at_first_bad)
note("noise ceiling over %d trials" % NOISE_TRIALS, "%.2f dB" % worst_noise_q)
check("L5 MS-07 (ROW-WISE, and L17 below is the stricter test): the "
      "prominence collapses where the accuracy does and never reaches "
      "that level on noise, so a threshold between them is MEASURED "
      "rather than a taste. Read this per SNR ROW, not per trial",
      q_at_last_good > q_at_first_bad and q_at_last_good > worst_noise_q,
      "rows where every trial is accurate never score below %.2f dB; "
      "rows that are broken never median above %.2f dB; %d noise-only "
      "records never above %.2f dB"
      % (q_at_last_good, q_at_first_bad, NOISE_TRIALS, worst_noise_q))

# ---------------------------------------------------------------------
# L6 - A DC-ONLY RECORD.
# ---------------------------------------------------------------------
rep_dc = {}
dc = lock_tone(np.full(N, 2.5), FS, f_lo, f_hi, rep_dc)
check("L6 MS-07: a record with no AC content at all still produces a "
      "frequency and a straight face",
      f_lo <= dc <= f_hi,
      "constant 2.5 V -> %.3f Hz, prominence %.2f dB" % (dc, rep_dc["quality_db"]))

# =====================================================================
# SOURCE-TEXT LAWS - today's product, before the cure.
# =====================================================================
peeler = read("OcsFFT.Core/Signals/MsoSignalPeeler.cs")
peeler_code = code_only(peeler)

check("L7 CONTROL (already honest, not this round's credit): Process "
      "refuses non-finite input, rate, parameters and RMS at the door, "
      "with a named reason",
      'Unavailable("Source A contains a non-finite sample at index "' in peeler
      and "Unavailable(\"Input RMS is outside the finite numerical range.\")" in peeler
      and "Unavailable(\"The Peeler sample rate must be finite" in peeler,
      "four named refusals before any lock runs")

check("L8 CONTROL: AutoEstimateCarrierAndMod already answers with a "
      "bool and refuses a dead band - the honest pattern exists in this "
      "very file",
      "public static bool AutoEstimateCarrierAndMod(" in peeler_code
      and "if (maxGridP <= 1e-18) return false;" in peeler_code,
      "the estimator refuses; the lock does not")


# ---------------------------------------------------------------------
# THE CURE, and the battery's own witnesses.
#
# LockQualityTests.cs cannot be compiled in this sandbox, so every
# constant it asserts is computed here first - including a
# transliteration of its noise generator, because that battery draws
# from a linear congruential stream while the laws above draw from
# numpy's Mersenne Twister. The two are NOT the same samples; these
# laws exist so the C# numbers are measured rather than hoped for.
# ---------------------------------------------------------------------

MASK64 = (1 << 64) - 1
LCG_M = 6364136223846793005
LCG_C = 1442695040888963407


def cs_noise(n, seed, rms):
    """Exactly LockQualityTests.Noise - C# ulong arithmetic wraps."""
    s = (seed * LCG_M + LCG_C) & MASK64
    out = np.empty(n, dtype=float)
    for i in range(n):
        s = (s * LCG_M + LCG_C) & MASK64
        u1 = ((s >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
        s = (s * LCG_M + LCG_C) & MASK64
        u2 = ((s >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
        if u1 < 1e-12:
            u1 = 1e-12
        out[i] = rms * math.sqrt(-2.0 * math.log(u1)) * math.cos(2.0 * math.pi * u2)
    return out


bat_lo, bat_hi = double_lo, double_hi = 50000.0, 150000.0
bat_worst_q = float("-inf")
bat_f_min, bat_f_max = float("inf"), float("-inf")
for seed in range(1, 25):
    rep_b = {}
    fb = lock_tone(cs_noise(8192, seed, 0.1), FS, bat_lo, bat_hi, rep_b)
    q = rep_b.get("quality_db")
    if q is not None and q > bat_worst_q:
        bat_worst_q = q
    bat_f_min = min(bat_f_min, fb)
    bat_f_max = max(bat_f_max, fb)

note("battery noise spread (24 LCG seeds)", "%.0f Hz of %.0f Hz"
     % (bat_f_max - bat_f_min, bat_hi - bat_lo))
note("battery worst noise prominence", "%.2f dB" % bat_worst_q)
check("L9 BATTERY WITNESS: on the battery's OWN noise stream the two "
      "assertions in LockQualityTests hold - the locks scatter over more "
      "than half the band, and none of them scores 20 dB",
      (bat_f_max - bat_f_min) > 0.5 * (bat_hi - bat_lo) and bat_worst_q < 20.0,
      "spread %.0f Hz > %.0f Hz; worst prominence %.2f dB < 20 dB"
      % (bat_f_max - bat_f_min, 0.5 * (bat_hi - bat_lo), bat_worst_q))

rep_c = {}
f_clean_b = lock_tone(tone(8192, FS, 97300.0, amp=1.0, phase=0.4), FS,
                      bat_lo, bat_hi, rep_c)
note("battery clean-tone error", "%.6f Hz" % abs(f_clean_b - 97300.0))
note("battery clean-tone prominence", "%.2f dB" % rep_c["quality_db"])
check("L10 BATTERY WITNESS: the clean tone the battery locks is found to "
      "better than 1 Hz and scores above 60 dB, as that battery asserts",
      abs(f_clean_b - 97300.0) < 1.0 and rep_c["quality_db"] > 60.0,
      "error %.6f Hz; prominence %.2f dB" % (abs(f_clean_b - 97300.0),
                                             rep_c["quality_db"]))

FLOOR_DB = 14.0
check("L11 BATTERY WITNESS: the floor the product ships sits strictly "
      "between the battery's two populations, so neither assertion is "
      "resting on the edge of it",
      bat_worst_q < FLOOR_DB <= rep_c["quality_db"],
      "noise %.2f dB < floor %.1f dB <= tone %.2f dB"
      % (bat_worst_q, FLOOR_DB, rep_c["quality_db"]))

# ---- the cure is actually in the product -----------------------------
check("L12 CURE: the manufactured midpoint is no longer anonymous - the "
      "same line that returns 0.5*(fLo+fHi) now also reports that nothing "
      "was measured, and says which of the two reasons applies",
      'quality = LockQuality.NotMeasured(fHi <= fLo' in peeler_code
      and "return 0.5 * (fLo + fHi);" in peeler_code
      and '? "the search band is empty"' in peeler
      and ': "the record is shorter than 8 samples");' in peeler,
      "the fallback names itself, in both of its two cases")

check("L13 CURE: a mode that needs a frequency refuses a record too "
      "short to lock one, at the door, instead of letting the midpoint "
      "reach a window",
      "if (UsesPrimaryFrequencyParam(req.Mode) && n < 8)" in peeler_code
      and "return Unavailable(" in peeler_code
      and '+ " samples; at least 8 are needed before a tone can be located, "'
          in peeler,
      "Process refuses before any lock runs")

check("L14 CURE: the quality reaches the result object and the telemetry "
      "sentence, so neither a reader nor a caller has to guess",
      "quality = LockQuality.From(ProminenceDb(spectrum, first, last));"
          in peeler_code
      and "public double LockQualityDb;" in peeler_code
      and "LockQualityDb = quality.Measured ? quality.ProminenceDb : double.NaN,"
          in peeler_code
      and "+ lockQ.Describe()" in peeler_code
      and "public const double FloorDb = 14.0;" in peeler_code,
      "field, telemetry and floor all present")

n_out = peeler_code.count("LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ)")
check("L15 CURE: every lock that feeds a printed Fc now asks for the "
      "evidence, and the old four-argument entry point still exists and "
      "simply delegates - so untouched callers stay bit-identical",
      n_out == 5
      and "return LockToneFrequencyHz(x, fs, fLo, fHi, out ignored);" in peeler_code,
      "%d of 5 printing locks report; the plain overload delegates" % n_out)


# A mutation control caught this one: "+ lockQ.Describe()" appears twice,
# so deleting either copy left the law satisfied by the other. Each
# printed Fc is now pinned to its own verdict, by name. This is a law
# about PLACEMENT, not a count, so a sixth reporting mode tomorrow does
# not turn it red.
DOT = u"\u00b7"
am_line = (u'TelemetrySummary = "AM Envelope Demod ' + DOT + u' Fc=" + FormatHz(fLock)\n'
           u'                    + " ' + DOT + u' " + lockQ.Describe()')
ask_line = (u'TelemetrySummary = "ASK/OOK Envelope ' + DOT + u' Fc=" + FormatHz(fLock)\n'
            u'                    + " ' + DOT + u' " + lockQ.Describe()')
check("L16 CURE: each printed Fc carries its verdict in the SAME "
      "statement - the two inline demod summaries are pinned "
      "individually, so removing either one is caught",
      am_line in peeler and ask_line in peeler
      and '? (" ' + DOT + ' " + quality.Describe()) : ""' in peeler,
      "AM, ASK and the shared peel funnel each state the quality")


# ---------------------------------------------------------------------
# L17 - A CORRECTION TO THIS MIRROR, MADE IN R649.
#
# L4 and L5 above compare the WORST prominence of an SNR row in which
# every trial was accurate against the MEDIAN of a row that was broken.
# That is a fair description of the two populations in distribution,
# and it is NOT the same statement as "an accurate lock always scores
# above a broken one". R649 applied the stricter per-trial test to its
# own statistic, found that it failed there, and then applied the same
# test here. It fails here too, and the honest thing is to pin that
# fact in the same file that made the looser claim.
#
# The floor still errs in the SAFE direction: the handful of accurate
# trials that score low are labelled "below the floor; treat as NOT
# FOUND", which is a false alarm, not a false confidence. But nobody
# should read FloorDb as a guarantee that a lock above it is accurate.
# ---------------------------------------------------------------------
per_trial = []
for snr_db in (30.0, 20.0, 10.0, 0.0, -10.0, -18.0, -24.0, -28.0, -32.0):
    amp_pt = 10.0 ** (snr_db / 20.0)
    for seed in range(12):
        rep_pt = {}
        x_pt = tone(N, FS, f_true, amp=amp_pt, noise=1.0, seed=300 + seed)
        got_pt = lock_tone(x_pt, FS, f_lo, f_hi, rep_pt)
        per_trial.append((abs(got_pt - f_true) / bin_hz, rep_pt["quality_db"]))

acc_q = [q for (e, q) in per_trial if e < 0.5]
brk_q = [q for (e, q) in per_trial if e >= 0.5]
overlap_n = len([q for q in acc_q if q <= max(brk_q)])
note("per-trial accurate", "%d, lowest Q %.2f dB" % (len(acc_q), min(acc_q)))
note("per-trial broken", "%d, highest Q %.2f dB" % (len(brk_q), max(brk_q)))
check("L17 CORRECTION (R649): per INDIVIDUAL TRIAL the populations "
      "OVERLAP - %d accurate trials score at or below the best broken "
      "one - so FloorDb is a PRESENCE screen and must never be read as "
      "a per-lock accuracy guarantee. L4/L5 are row-wise statements and "
      "now say so." % overlap_n,
      overlap_n > 0,
      "accurate trials reach down to %.2f dB while a broken trial "
      "reaches %.2f dB; the floor errs toward false alarm, which is the "
      "safe direction" % (min(acc_q), max(brk_q)))


# ---------------------------------------------------------------------
# L18 - A SECOND BLIND SPOT, FOUND BY R649's MUTATION CONTROLS.
#
# L15 counts the lock CALLS that ask for a quality and L16 pins the two
# inline demod summaries. Neither notices if the quality is computed,
# asked for, and then simply NOT PASSED to BuildPeelResult: deleting
# the "lockQ);" argument line from a peel path left every law green
# while that path silently went back to printing a bare Fc. Each of the
# four R648 peel call sites is pinned here by its own telemetry text.
# ---------------------------------------------------------------------
peel_calls = [
    ('"VARPRO Tone Lock " + FormatHz(fLock) + " (H=" + '
     'activeH.ToString(CultureInfo.InvariantCulture) + ")",\n'
     '                lockQ);'),
    ('"AM Sideband VARPRO Fc=" + FormatHz(fcLock2) + ", Fm=" + '
     'FormatHz(fmLock),\n                            lockQ);'),
    ('"AM 8th-Ord Lock Fc=" + FormatHz(fLock) + ", EnvBW=" + '
     'FormatHz(bwSafe),\n                lockQ);'),
    ('+ "%, Edges=" + edgeCount.ToString(CultureInfo.InvariantCulture),\n'
     '                lockQ);'),
]
missing = [c.split("\n")[0][:46] for c in peel_calls if c not in peeler]
check("L18 (R649): every peel path that measured a quality also PASSES "
      "it - a computed statistic that is dropped on the way to the "
      "result object is worth nothing, and no earlier law noticed",
      not missing,
      "four peel call sites carry lockQ"
      if not missing else "DROPPED: " + "; ".join(missing))

print()
print("=" * 70)
if FAILED:
    print("mirror_r648_lock_quality: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r648_lock_quality: all laws hold")
print("=" * 70)
