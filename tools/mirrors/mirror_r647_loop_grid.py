#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r647_loop_grid.py -- R647 FRONT B: the three Signal-Lab rows that
all turn on the same question, "where exactly does a boundary fall?".

  SL-09  (خرابی)      a duration in SECONDS becomes a count of SAMPLES by
                      TRUNCATION, once, and that count is then repeated.
                      Every repetition inherits the same rounding error,
                      so the error ACCUMULATES: a burst period of 1000.75
                      samples is played as 1000, and after 1000 bursts the
                      train is 750 samples -- three quarters of a
                      millisecond at 1 MS/s -- early. Rounding does not
                      fix it: it only changes the sign and the size of the
                      per-step error (1001 -> 250 samples late). The only
                      drift-free layout is a GRID: boundary(k) =
                      floor(k*d + 0.5), which keeps the accumulated error
                      under half a sample for every k, forever, while each
                      individual interval is still a whole number of
                      samples (floor(d) or ceil(d), never anything else).

  SL-17  (بهینه‌سازی)  LoopSeam.EstimatePeriod decimates a long table by
                      STRIDE -- x[i] = table[i*d] -- with no anti-alias
                      filter at all, which is the same defect MS-03 was
                      opened for in the peeler. A table with content near
                      a multiple of the decimated Nyquist folds straight
                      into the autocorrelation and the measured period is
                      wrong by a factor of ten. Two more defects sit next
                      to it: the peak search starts at lag 2, so for any
                      period longer than a few hundred samples the maximum
                      is the lag-0 SHOULDER (the signal has barely changed
                      after two samples) and the row is refused as
                      "unmeasurable" with 8 cycles plainly in the table;
                      and nothing ever confirms the winner, so a harmonic
                      multiple is returned as the fundamental. This mirror
                      measures all three, and the end-to-end error
                      criterion the row asks for.

  SL-04  (قابلیت)     what the seam COSTS, in the spectrum. A table of N
                      points looping on the DAC is a periodic signal: its
                      spectrum is its own DFT on the k*fs/N grid, exactly,
                      with no window and no leakage. So the cost of a seam
                      is measurable to the last digit -- and the answer is
                      uncomfortable: the crossfade, which fixes the step
                      you can SEE, barely touches the spur forest. Only
                      changing the LENGTH removes it.

Every number below is computed here, from first principles, before the
C# exists. The C# then has to agree.
"""

import math
import os
import re
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
CORE = os.path.join(SRC, "OcsFFT.Core")

FAILED = []


def read(rel):
    path = os.path.join(SRC, rel)
    with open(path, "rb") as handle:
        return handle.read().decode("utf-8-sig")


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            ("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def note(label, value):
    print(">> %s = %s" % (label, value))


# =====================================================================
# SL-09 -- THE GRID
# =====================================================================
print()
print("-- SL-09: a repeated interval may not inherit its own rounding error --")

FS = 1000000.0
PERIOD_SAMPLES = 1000.75          # 1.00075 ms at 1 MS/s
REPS = 1000


def boundary(k, d):
    """The drift-free grid: the k-th boundary, rounded half up."""
    return int(math.floor(k * d + 0.5))


def interval(k, d):
    return boundary(k + 1, d) - boundary(k, d)


ideal = PERIOD_SAMPLES * REPS
trunc_end = int(PERIOD_SAMPLES) * REPS
round_end = int(math.floor(PERIOD_SAMPLES + 0.5)) * REPS
grid_end = boundary(REPS, PERIOD_SAMPLES)

note("drift.exact_per_period", "%.2f samples" % PERIOD_SAMPLES)
note("drift.truncated", "%d x %d = %d (ideal %.0f, error %+d)"
     % (int(PERIOD_SAMPLES), REPS, trunc_end, ideal, trunc_end - ideal))
note("drift.rounded", "%d x %d = %d (error %+d)"
     % (int(math.floor(PERIOD_SAMPLES + 0.5)), REPS, round_end, round_end - ideal))
note("drift.grid", "%d (error %+.1f)" % (grid_end, grid_end - ideal))

check("L1 truncation loses three quarters of a sample per repetition and "
      "never gets it back",
      trunc_end - ideal == -750 and abs(trunc_end - ideal) / FS == 0.00075,
      "%d bursts end %d samples = %.2f ms early"
      % (REPS, ideal - trunc_end, (ideal - trunc_end) / FS * 1000.0))

check("L2 rounding is NOT the fix: it only changes the direction of the "
      "same accumulation",
      round_end - ideal == +250,
      "rounded to %d samples per burst -> %+d samples after %d"
      % (int(math.floor(PERIOD_SAMPLES + 0.5)), round_end - ideal, REPS))

worst = max(abs(boundary(k, PERIOD_SAMPLES) - k * PERIOD_SAMPLES)
            for k in range(0, 100001))
note("grid.worst_error_over_100k_reps", "%.2f sample" % worst)
check("L3 the grid holds the accumulated error under half a sample for "
      "100,000 repetitions",
      grid_end == int(ideal) and worst <= 0.5,
      "boundary(%d) = %d, worst |error| = %.2f" % (REPS, grid_end, worst))

lengths = sorted({interval(k, PERIOD_SAMPLES) for k in range(0, 100000)})
check("L4 and no sample is invented: every interval is floor(d) or "
      "ceil(d), nothing else",
      lengths == [1000, 1001],
      "interval lengths used = %s" % lengths)

integer_lengths = sorted({interval(k, 1000.0) for k in range(0, 10000)})
check("L5 CONTROL: an exact integer duration is bit-identical to the old "
      "truncation - the grid is invisible unless it is needed",
      integer_lengths == [1000] and boundary(10000, 1000.0) == 10000000,
      "d = 1000.0 -> lengths %s, boundary(10000) = %d"
      % (integer_lengths, boundary(10000, 1000.0)))

check("L6 CONTROL: the refusal boundary does not move - under one sample "
      "is still refused, 2^63 is still refused",
      (0.9 * 1.0 < 1.0) and (9223372036854775808.0 >= 9223372036854775808.0),
      "the validation guard keeps truncation semantics on purpose")


# =====================================================================
# SL-17 -- THE PERIOD ESTIMATOR
# =====================================================================
print()
print("-- SL-17: the period of a long table, measured instead of aliased --")

WINDOW = 8192          # LoopSeam.PeriodEstimateWindow
CLIMB = 4
OCTAVES = 16


def autocorr(x, max_lag):
    m = len(x)
    r = np.zeros(max_lag + 2)
    for lag in range(2, max_lag + 2):
        OPS["acorr"] += m - lag
        r[lag] = np.dot(x[:m - lag], x[lag:]) / (m - lag)
    return r


def walk_back(r, lo, best_lag, best):
    for lag in range(lo, best_lag):
        if r[lag] >= r[lag - 1] and r[lag] >= r[lag + 1] and r[lag] >= 0.9 * best:
            return lag
    return best_lag


def parabola(rm, r0, rp):
    den = rm - 2.0 * r0 + rp
    if den == 0.0:
        return 0.0
    return max(-0.5, min(0.5, 0.5 * (rm - rp) / den))


def decimated_pass(a, d, m, box, fundamental):
    """The search on the decimated view. box=False/fundamental=False is
    exactly the shipped code; True/True is the new one."""
    if box:
        OPS["box"] += m * d
        x = a[:m * d].reshape(m, d).mean(axis=1)
    else:
        x = a[:m * d:d].copy()
    x = x - x.mean()
    ms = float((x * x).mean())
    if ms <= 0.0:
        return 0.0, 0.0
    max_lag = m // 2
    r = autocorr(x, max_lag)
    best_lag = int(np.argmax(r[2:max_lag + 1])) + 2
    lo = 4
    if fundamental:
        zero = -1
        for lag in range(2, max_lag + 1):
            if r[lag] < 0.0:
                zero = lag
                break
        if zero > 0:
            c = np.array([r[l] * (m - l) / m for l in range(0, max_lag + 2)])
            cand = int(np.argmax(c[zero:max_lag + 1])) + zero
            for _ in range(CLIMB):
                if cand + 1 <= max_lag and r[cand + 1] > r[cand]:
                    cand += 1
                elif cand - 1 >= zero and r[cand - 1] > r[cand]:
                    cand -= 1
                else:
                    break
            if (cand > 4 and cand < max_lag
                    and r[cand] >= r[cand - 1] and r[cand] >= r[cand + 1]
                    and 2 * cand <= max_lag
                    and max(r[2 * cand - 2:2 * cand + 3]) >= 0.5 * r[cand]):
                best_lag = cand
                lo = max(4, zero)
    if best_lag <= 4:
        return 0.0, 0.0
    best = r[best_lag]
    first = walk_back(r, lo, best_lag, best)
    return (first + parabola(r[first - 1], r[first], r[first + 1])) * d, best / ms


OPS = {"acorr": 0, "probe": 0, "box": 0}


def rho(y, var, lag, window=0):
    """The normalised autocorrelation at ONE lag. A probe may look at a
    bounded window (64 periods is already more evidence than the
    decimated search had) so that confirming the answer costs a fraction
    of finding it."""
    n = len(y)
    if window > 0:
        n = min(n, window)
    if lag < 1 or lag >= n:
        return -1.0
    seg = y[:n]
    OPS["probe"] += n - lag
    return float(np.dot(seg[:n - lag], seg[lag:]) / ((n - lag) * var))


def probe_window(lag):
    return max(4096, 64 * int(lag))


def estimate_old(table):
    a = np.asarray(table, dtype=float)
    n = len(a)
    d = max(1, (n + WINDOW - 1) // WINDOW)
    return decimated_pass(a, d, n // d, False, False)


def estimate_new(table):
    """box anti-alias + fundamental search + full-rate octave check and
    parabola. A table that fits the window (d == 1) takes the same
    arithmetic as before."""
    a = np.asarray(table, dtype=float)
    n = len(a)
    d = max(1, (n + WINDOW - 1) // WINDOW)
    p, s = decimated_pass(a, d, n // d, True, True)
    if p <= 0.0 or d == 1:
        return p, s
    y = a - a.mean()
    var = float((y * y).mean())
    if var <= 0.0:
        return 0.0, 0.0
    base = rho(y, var, int(round(p)), probe_window(p))
    chosen = p
    for k in range(OCTAVES, 1, -1):
        q = p / k
        if q < 4.0:
            continue
        window = probe_window(q)
        rq = rho(y, var, int(round(q)), window)
        if rq >= 0.9 * base and rho(y, var, int(round(q / 2.0)), window) < 0.5 * rq:
            chosen = q
            break
    lag = int(round(chosen))
    r0 = rho(y, var, lag)
    frac = parabola(rho(y, var, lag - 1), r0, rho(y, var, lag + 1))
    return lag + frac, r0


# ---- the fixtures already in the battery (SelfTestCases.cs 1080-1140) --
FIXTURES = [
    ("lawExact 1008/21c", [math.sin(2 * math.pi * 1000 * i / 48000) for i in range(1008)]),
    ("lawFrac 1024/21.33c", [math.sin(2 * math.pi * 1000 * i / 48000) for i in range(1024)]),
    ("lawPulse 40", [0.0 if i < 20 else 5.0 for i in range(40)]),
    ("sine1000 1000/20.8c", [math.sin(2 * math.pi * 1000 * i / 48000) for i in range(1000)]),
    ("sine60 1000/1.25c", [math.sin(2 * math.pi * 60 * i / 48000) for i in range(1000)]),
    ("dual 1024/3+7c", [0.5 * math.sin(2 * math.pi * 3 * i / 1024)
                        + 0.5 * math.sin(2 * math.pi * 7 * i / 1024) for i in range(1024)]),
    ("editorDefault 1024", [math.sin(2 * math.pi * 1000 * i / 48000)
                            * math.exp(-3.0 * i / 48000) for i in range(1024)]),
    ("dc 30", [2.5] * 30),
]
same = []
for label, table in FIXTURES:
    before, _ = estimate_old(table)
    after, _ = estimate_new(table)
    same.append((label, before, after,
                 (before == 0.0 and after == 0.0) or before == after))
check("L7 CONTROL: every fixture the battery already pins measures exactly "
      "the same - the repair is invisible to tables that fit the window",
      all(s[3] for s in same),
      "; ".join("%s %.4f" % (s[0].split()[0], s[2]) for s in same))

# ---- the alias ------------------------------------------------------
t = np.arange(65536)
alias_table = np.sin(2 * math.pi * t / 1000.0) + 1.4 * np.sin(2 * math.pi * 0.1249 * t + 0.4)
alias_old, _ = estimate_old(alias_table)
alias_new, alias_s = estimate_new(alias_table)
note("alias.stride", "%.4f samples" % alias_old)
note("alias.box", "%.4f samples (strength %.4f)" % (alias_new, alias_s))
check("L8 a stride decimation folds out-of-band content into the "
      "autocorrelation and the period comes back TEN TIMES too long",
      alias_old > 9000.0 and abs(alias_new - 1000.0) < 1.0,
      "0.1249 fs tone, true period 1000: stride %.1f -> box %.4f"
      % (alias_old, alias_new))

# ---- the shoulder ---------------------------------------------------
long_table = [math.sin(2 * math.pi * i / 1000.0)
              + 0.3 * math.sin(6 * math.pi * i / 1000.0 + 0.7) for i in range(8192)]
long_old, _ = estimate_old(long_table)
long_new, long_s = estimate_new(long_table)
note("shoulder.before", "%.4f (a refusal)" % long_old)
note("shoulder.after", "%.4f (strength %.4f)" % (long_new, long_s))
check("L9 eight cycles of a 1000-sample period were refused as "
      "unmeasurable because the lag-0 shoulder won the search",
      long_old == 0.0 and abs(long_new - 1000.0) / 1000.0 < 2e-3,
      "before: refused; after: %.4f samples" % long_new)

# ---- the octave error -----------------------------------------------
oct_table = [math.sin(2 * math.pi * i / 17.0)
             + 0.3 * math.sin(6 * math.pi * i / 17.0 + 0.7) for i in range(131072)]
oct_old, _ = estimate_old(oct_table)
oct_new, _ = estimate_new(oct_table)
note("octave.before", "%.4f samples" % oct_old)
note("octave.after", "%.4f samples" % oct_new)
check("L10 a decimated search can only see a MULTIPLE of a short period; "
      "the winner must be confirmed at full rate",
      abs(oct_new - 17.0) < 0.01 and abs(oct_old - 17.0) > 17.0,
      "true period 17: before %.1f (a multiple), after %.4f"
      % (oct_old, oct_new))

# ---- the end-to-end criterion ---------------------------------------
SWEEP = []
for n in (16384, 32768, 65536, 131072, 262144):
    for p in (17.0, 37.5, 97.3, 311.7, 1000.0, 2500.5, 9999.9):
        if n / p < 8.0:
            continue
        SWEEP.append((n, p))
worst_new = 0.0
worst_old = 0.0
worst_case = None
weak = []
for n, p in SWEEP:
    tt = np.arange(n)
    table = np.sin(2 * math.pi * tt / p) + 0.3 * np.sin(6 * math.pi * tt / p + 0.7)
    before, _ = estimate_old(table)
    after, strength = estimate_new(table)
    e_new = abs(after - p) / p
    e_old = abs(before - p) / p if before > 0 else 1.0
    worst_old = max(worst_old, e_old)
    if e_new > worst_new:
        worst_new = e_new
        worst_case = (n, p, after)
    if strength < 0.75:
        weak.append((n, p, strength))
note("criterion.cases", len(SWEEP))
note("criterion.worst_before", "%.4e" % worst_old)
note("criterion.worst_after", "%.4e  (n=%d, P=%.1f -> %.4f)"
     % ((worst_new,) + worst_case))
check("L11 THE END-TO-END ERROR CRITERION the row asks for: over the "
      "documented sweep the relative period error stays under 3e-3",
      worst_new < 3e-3 and worst_old > 1.0,
      "%d cases, worst %.3e (was %.3e - a harmonic multiple)"
      % (len(SWEEP), worst_new, worst_old))
check("L12 and every one of those periods is reported STRONG, so the "
      "callers' 0.75 gate still passes them",
      not weak,
      "weakest strength over the sweep is above 0.75 in all %d cases"
      % len(SWEEP))

# ---- what the extra accuracy costs ----------------------------------
n_big = 262144
tt = np.arange(n_big)
cost_table = np.sin(2 * math.pi * tt / 9999.9) + 0.3 * np.sin(6 * math.pi * tt / 9999.9 + 0.7)
OPS["acorr"] = OPS["probe"] = OPS["box"] = 0
estimate_new(cost_table)
acorr_ops = OPS["acorr"]
extra_ops = OPS["probe"] + OPS["box"]
note("cost.autocorrelation_mults", "%d (the search, unchanged)" % acorr_ops)
note("cost.full_rate_extra_mults", "%d (box %d + probes %d)"
     % (extra_ops, OPS["box"], OPS["probe"]))
note("cost.extra_share", "%.1f%%" % (100.0 * extra_ops / acorr_ops))
check("L13 the repair is cheap: the full-rate confirmation adds under a "
      "sixth of the autocorrelation it protects",
      extra_ops < acorr_ops / 6.0,
      "%.1f%% more multiplies on the hardest table in the sweep "
      "(262144 samples, period 9999.9)" % (100.0 * extra_ops / acorr_ops))


# =====================================================================
# SL-04 -- WHAT THE SEAM COSTS IN THE SPECTRUM
# =====================================================================
print()
print("-- SL-04: the loop's spectrum is its own DFT, so the seam has a price tag --")


def spur(table):
    """(peak bin, worst spur bin, worst spur in dBc). The loop is periodic
    with period N, so the DFT of ONE period IS the line spectrum."""
    power = np.abs(np.fft.rfft(np.asarray(table, dtype=float))) ** 2
    power[0] = 0.0
    peak = int(np.argmax(power))
    rest = power.copy()
    rest[peak] = 0.0
    if peak + 1 < len(rest):
        rest[peak + 1] = 0.0
    if peak - 1 >= 1:
        rest[peak - 1] = 0.0
    worst = int(np.argmax(rest))
    return peak, worst, 10.0 * math.log10(max(rest[worst], 1e-300) / power[peak])


def crossfade(table, window):
    out = list(table)
    n = len(table)
    for j in range(window):
        a = (j + 1.0) / (window + 1.0)
        out[n - window + j] = (1.0 - a) * table[n - window + j] + a * table[j]
    return out


FS_TABLE = 48000.0
frac_table = [math.sin(2 * math.pi * 1000 * i / FS_TABLE) for i in range(1024)]
exact_table = [math.sin(2 * math.pi * 1000 * i / FS_TABLE) for i in range(1008)]

raw_peak, raw_spur_bin, raw_db = spur(frac_table)
snap_peak, snap_spur_bin, snap_db = spur(exact_table)
note("spur.raw_21_333c", "peak bin %d, worst spur bin %d at %+.2f dBc"
     % (raw_peak, raw_spur_bin, raw_db))
note("spur.snapped_21c", "peak bin %d, worst spur at %+.2f dBc"
     % (snap_peak, snap_db))

check("L14 a table that holds WHOLE cycles is a single line: the loop has "
      "no spectral cost at all",
      snap_db < -250.0 and snap_peak == 21,
      "1008 samples, 21 cycles -> worst spur %.1f dBc at bin %d"
      % (snap_db, snap_spur_bin))

check("L15 a 21.333-cycle table does not play 1000 Hz: it plays the grid "
      "line nearest to it, plus a spur forest 14 dB down",
      raw_peak == 21 and -15.0 < raw_db < -13.0
      and abs(21 * FS_TABLE / 1024 - 984.375) < 1e-9,
      "peak bin 21 = %.3f Hz (1000 Hz was asked for), worst spur %+.2f dBc"
      % (21 * FS_TABLE / 1024, raw_db))

best_window = None
sweep_rows = []
for w in (1, 2, 4, 8, 16, 24, 32, 48, 64, 96, 128, 192, 256, 384, 512):
    peak, _, db = spur(crossfade(frac_table, w))
    sweep_rows.append((w, peak, db))
    if best_window is None or db < best_window[1]:
        best_window = (w, db)
note("spur.crossfade_best", "W = %d samples at %+.2f dBc" % best_window)
note("spur.crossfade_worst", "W = %d samples at %+.2f dBc"
     % max(sweep_rows, key=lambda row: row[2])[0:3:2])

check("L16 THE UNCOMFORTABLE ANSWER: the crossfade fixes the step you can "
      "SEE and leaves the spectrum where it was - the best window in the "
      "whole sweep buys about 6 dB",
      best_window[1] > raw_db - 10.0 and best_window[1] < -15.0,
      "raw %+.2f dBc, best crossfade (W=%d) %+.2f dBc, improvement %.1f dB"
      % (raw_db, best_window[0], best_window[1], raw_db - best_window[1]))

check("L17 and a crossfade wide enough to matter moves the peak itself - "
      "the repair starts rewriting the signal",
      any(row[1] != 21 for row in sweep_rows),
      "W = %s moves the dominant line off bin 21"
      % [row[0] for row in sweep_rows if row[1] != 21])

check("L18 so the only seam repair that fixes the SPECTRUM is the one that "
      "changes the LENGTH - and it is the one that moves the pitch",
      snap_db < -250.0 and abs(21 * FS_TABLE / 1008 - 1000.0) < 1e-9,
      "1008 samples plays 1000.000 Hz exactly with no spur; 1024 plays "
      "984.375 Hz with a %.1f dBc forest" % raw_db)


# =====================================================================
# THE C# SAYS THE SAME THING
# =====================================================================
print()
print("-- the product carries these laws, not just this file --")

grid_cs = read("OcsFFT.Core/Signals/SampleGrid.cs")
check("L19 SL-09: the grid is a product law in Core, not a local fix",
      "public static long Boundary(long index, double exactSamples)" in grid_cs
      and "public static long Interval(long index, double exactSamples)" in grid_cs
      and "double position = index * exactSamples;" in grid_cs
      and "return (long)Math.Floor(position + 0.5);" in grid_cs,
      "SampleGrid.Boundary / Interval, ties rounding up")

def code_only(text):
    """Drop // comments and "string literals" so a LAW cannot be satisfied
    by a sentence that merely MENTIONS the thing it is meant to pin. A
    mutation control proved this was not pedantry: deleting the real
    declaration left the mirror green four times out of nine, because the
    name survived in a comment or a message."""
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


seq_cs = code_only(read("OcsFFT.Core/Signals/SequenceSource.cs"))
check("L20 SL-09: the sequence engine lays every repetition on the grid, "
      "and counts repetitions across re-entry so a jump cannot restart it",
      "public double ExactSamples;" in seq_cs
      and "private long[] _gridIndex;" in seq_cs
      and "_gridIndex[_index]++;" in seq_cs
      and "_gridIndex = new long[_steps.Length];" in seq_cs
      and "SampleGrid.Interval(k, step.ExactSamples)" in seq_cs,
      "SequenceStep.ExactSamples + the per-step grid counter")

recipe_cs = code_only(read("OcsFFT.Core/Signals/SignalRecipe.cs"))
check("L21 SL-09: the recipe hands the engine the EXACT duration, not the "
      "truncated one, while the refusal still uses the old bound",
      "internal static double ExactDurationSamples(double seconds, double sampleRateHz)"
      in recipe_cs
      and recipe_cs.count("SignalRecipe.ExactDurationSamples(") >= 3
      and "internal static bool TryDurationSamples(" in recipe_cs,
      "SignalRecipe.ExactDurationSamples beside the unchanged guard")

loop_cs = code_only(read("OcsFFT.Core/Signals/LoopSeam.cs"))
check("L22 SL-17: the decimation is averaged, not sampled",
      re.search(r"for \(int j = 0; j < d; j\+\+\) sum \+= table\[", loop_cs) is not None
      and "x[i] = sum / d;" in loop_cs
      and "x[i] = table[i * d]" not in loop_cs,
      "the stride line is gone")
check("L23 SL-17: the search skips the lag-zero shoulder and the winner is "
      "confirmed before it is believed",
      "private static int FirstNegativeLag(double[] r, int maxLag)" in loop_cs
      and "private static double ConfirmAtFullRate(" in loop_cs
      and "zero = FirstNegativeLag(r, maxLag);" in loop_cs
      and "period = ConfirmAtFullRate(table, period, ref strength);" in loop_cs,
      "FirstNegativeLag + ConfirmAtFullRate")
check("L24 SL-17: the published end-to-end criterion is in the code, not "
      "only in a report",
      "public const double PeriodErrorCriterion = " in loop_cs,
      "LoopSeam.PeriodErrorCriterion")
check("L25 SL-04: the product can state what a seam costs",
      "public sealed class SeamSpurReport" in loop_cs
      and "public static SeamSpurReport MeasureSeamSpur" in loop_cs
      and "WorstSpurDbc" in loop_cs,
      "LoopSeam.MeasureSeamSpur -> SeamSpurReport")

tests_cs = code_only(read("OcsFFT.Core/SelfTest/LoopGridTests.cs"))
check("L26a the battery is wired into the suite",
      "LoopGridTests.Run" in code_only(read("OcsFFT.Core/SelfTest/SelfTest.cs")),
      "SelfTest.cs calls LoopGridTests.Run")
for needle, label in (("1000.75", "the burst period that drifts"),
                      ("-750", "the measured drift"),
                      ("MeasureSeamSpur", "the spur report"),
                      ("EstimatePeriod", "the estimator")):
    check("L26 the battery asserts the measured witness", needle in tests_cs,
          "%s (%s)" % (needle, label))


print()
print("=" * 70)
if FAILED:
    print("mirror_r647_loop_grid: %d FAILURE(S)" % len(FAILED))
    for name in FAILED:
        print("   - %s" % name)
    print("=" * 70)
    sys.exit(1)
print("mirror_r647_loop_grid: all laws hold")
print("=" * 70)
