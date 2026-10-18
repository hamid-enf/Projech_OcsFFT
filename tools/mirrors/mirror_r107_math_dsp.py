#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R107 mirror — the math/DSP cluster (wave 5 of the open-36: S17c-01 +
S17c-03 + S17c-04 + S17c2-03 + S17c2-04). Written BEFORE any C# edit.

  S17c-01 THE BILLION-OP PLANNER: SelectPoints calls Solve per N
    (N = floor..cap, cap up to 65535) and each Solve scans d0+-2 with
    TryFactor16 (up to ~46k iterations each) — a low target with a
    big cap is ~1e9 operations. THE LAW (the pair): (a) EARLY EXACT —
    the scan's own priority makes the FIRST exact plan final (an
    exact beats every approx; a second exact is not 'better'), so the
    scan returns the moment it holds one — pass 0 ascending = the
    smallest-N exact, pass 1 descending = the largest-N exact, both
    the scan's own tie laws; (b) THE FACTOR CACHE — TryFactor16 is
    pure, so one dictionary per selection spans the whole N-sweep
    (successive Ns revisit the same d values: d(N) = C/N falls by
    less than 1 per step once N > sqrt(C), so the large-N tail — the
    worst region — is where the repeats cluster).

  S17c-03 THE TWO LSBs: Quantize12 reported lsbVolts = span/4096
    while building the codes with span/4095 (code k maps back to
    vmin + k*span/4095 — the actual code step is span/4095): a
    0.024% lie in the reported LSB. THE LAW: one convention — the
    reported LSB is the ACTUAL code step, span/4095.

  S17c-04 THE EVALUATOR TRIO: (1) ParseUnary/ParseAtom recursion is
    unbounded — a formula with thousands of '(' or '-' breaks the
    stack (an uncatchable StackOverflow); LAW: a depth cap of 64
    (every atom entered is one frame) -> a plain FormatException
    (TryEvaluate catches it; honest formulas sit far under 64).
    (2) CallNode.Evaluate allocated new double[args] per call per
    SAMPLE (three calls in a formula at 1 MS/s = ~3M allocations/s);
    LAW: one reusable buffer per call NODE (the walk is
    single-threaded and nested calls own their own buffers).
    (3) sign(NaN) threw ArithmeticException — TryEvaluate only
    catches FormatException, so sign(sqrt(-1)) killed the math
    channel; LAW: sign propagates NaN (double.IsNaN(v) ? v :
    Math.Sign(v)) — the channel-level finite-hold law does the rest.

  S17c2-03 THE DC GLUE: CrossCorrelation normalised by the TOTAL
    energies (no mean removal) — a DC offset on both signals glued
    the main peak to lag 0 and drowned the true alignment. THE LAW:
    subtract each signal's mean before BOTH the correlation and the
    energies (the Pearson shape per lag). r[0] of an autocorrelation
    stays exactly 1; even symmetry survives; the delayed-copy peak
    keeps its lag. (The FFT-based rewrite is the perf half — held,
    its numeric identity deserves its own round.)

  S17c2-04 THE PERIODIC WINDOW: FirDesign multiplied the sinc kernel
    by the PERIODIC window (2*pi*k/N — the spectral-analysis form);
    a linear-phase filter needs the SYMMETRIC one (2*pi*k/(N-1)) —
    h[k] != h[N-1-k] and the group delay drifted (5.24 instead of
    5.00 at 11 taps). THE LAW: WindowFunctions.SymmetricValue (the
    same cos series at 2*pi*k/(N-1)) and FirDesign uses it: odd-tap
    designs come out EXACTLY symmetric (max|h[k]-h[N-1-k]| < 1e-12)
    and the delay is exactly (taps-1)/2.
"""

import math
import random
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


TMAX = 65536


def try_factor16(d):
    """The shipped scan: from root(d) down to ceil(d/65536), then up."""
    if d < 1:
        return None
    lo = max(1, -(-d // TMAX))
    root = int(math.sqrt(d))
    for cand in range(root, lo - 1, -1):
        if d % cand == 0:
            return (cand, d // cand)
    for cand in range(root + 1, TMAX + 1):
        if d % cand == 0:
            return (cand, d // cand)
    return None


def solve(timclk, target, loop, cycles, cache=None):
    """The shipped d-scan (d0+-2), with an optional factor cache."""
    d_ideal = cycles * timclk / (loop * target)
    d0 = int(round(d_ideal))
    best_err = float("inf")
    best = None
    for off in (-2, -1, 0, 1, 2):
        d = d0 + off
        if d < 1:
            continue
        if cache is None:
            factors = try_factor16(d)
        else:
            if d not in cache:
                cache[d] = try_factor16(d)
            factors = cache[d]
        if factors is None:
            continue
        a, b = factors
        fs = timclk / d
        f = cycles * fs / loop
        err = abs(f - target)
        if err <= 1e-9 * target:
            return ("exact", d, a, b, fs, f, 0.0)
        if err < best_err:
            best_err = err
            best = ("approx", d, a, b, fs, f, err)
    return best


def select_points(timclk, target, floor, cap, spec_max, early=False, cache=False):
    """The two-pass scan. early=True adds the R107 early-exact break;
    cache=True threads one factor dictionary through the sweep."""
    memo = {} if cache else None
    for p in (0, 1):
        lo = floor if p == 0 else 16
        hi = cap if p == 0 else min(cap, floor - 1)
        if hi < lo:
            continue
        rng_ = range(lo, hi + 1) if p == 0 else range(hi, lo - 1, -1)
        best = None
        best_n = 0
        for n in rng_:
            if n * target > spec_max:
                continue
            plan = solve(timclk, target, n, 1, memo)
            if plan is None or plan[0] == "refused":
                continue
            if best is None:
                best, best_n = plan, n
                if early and plan[0] == "exact":
                    break
                continue
            better = False
            if plan[0] == "exact" and best[0] != "exact":
                better = True
            elif (plan[0] == "approx" and best[0] == "approx"
                    and plan[6] < best[6] - 1e-12):
                better = True
            if better:
                best, best_n = plan, n
            if early and plan[0] == "exact":
                break
        if best is not None:
            return (best_n, best)
    return None


# ------------------------------------------------------------------
# L1 — the early-exact equivalence

rng = random.Random(20261018)
cases_ok = True
cases_worst = None
CASES = [
    (240000000.0, 10.0, 64, 4096),
    (240000000.0, 997.0, 64, 4096),
    (240000000.0, 1250.0, 64, 4096),
    (240000000.0, 20000.0, 64, 4096),
    (240000000.0, 100000.0, 64, 4096),
    (240000000.0, 61.3, 64, 4096),
    (240000000.0, 3333.7, 200, 20000),
    (240000000.0, 77.77, 64, 65535),
]
for timclk, target, floor, cap in CASES:
    full = select_points(timclk, target, floor, cap, 1e6, early=False)
    fast = select_points(timclk, target, floor, cap, 1e6, early=True, cache=True)
    if full != fast:
        cases_ok = False
        cases_worst = (target, full, fast)
        break
law(1, "THE EARLY-EXACT EQUIVALENCE: eight planner cases (10 Hz .. 100 kHz, "
       "including 61.3/3333.7/77.77 approx targets and a 65535 cap) — the "
       "early-exit + cache scan returns the SAME (N, plan) as the full "
       "sweep%s" % ("" if cases_worst is None else " (first miss: %r)" % (cases_worst,)),
    cases_ok,
    "an exact plan is final by the scan's own priority — a second exact is "
    "never 'better', and no approx beats one; the cache is a pure-function "
    "memo")

# the tie laws survive: ascending pass keeps the SMALLEST-N exact,
# descending pass keeps the LARGEST-N exact
sm = select_points(240000000.0, 10.0, 64, 4096, 1e6, early=True, cache=True)
law(2, "THE TIE LAWS: the 10 Hz case still lands on N=64 PSC=599 ARR=624 "
       "(fs = 640 Hz, f = 10.000000 Hz EXACT — the smallest N at the "
       "floor, the shipped pin)",
    sm is not None and sm[0] == 64 and sm[1][0] == "exact"
    and sm[1][1] == 375000 and sm[1][2] == 600 and sm[1][3] == 625,
    "the early exit returns the FIRST exact the ascending scan meets — "
    "the smallest N, exactly the shipped law")

# the cache's honest reach: d(N) = C/N falls by < 1 per step once
# N > sqrt(C) — the repeats cluster in the large-N tail (the worst
# region of the billion-op sweep)
C = 240000000.0
repeats = 0
prev_d = None
for n in range(4096, 65536):
    d = int(round(C / (n * 77.77)))
    if d == prev_d:
        repeats += 1
    prev_d = d
law(3, "THE CACHE'S REACH: in the 77.77 Hz sweep's large-N tail "
       "(N = 4096..65535) successive Ns revisit the same d %d times of "
       "%d — the memo eats the worst region" % (repeats, 65535 - 4096),
    repeats > 30000,
    "d(N) = C/N falls by less than 1 per step once N > sqrt(C): the "
    "large-N tail is where the billion-op cost lived and where the "
    "repeats cluster")

# ------------------------------------------------------------------
# L4 — the two LSBs (Quantize12)

def quantize12(table, new=False):
    vmin = min(table)
    vmax = max(table)
    span = vmax - vmin
    if span <= 0:
        return [], 0.0
    lsb = span / 4095.0 if new else span / 4096.0
    codes = []
    worst = 0.0
    for v in table:
        code = int(round((v - vmin) / span * 4095.0))
        codes.append(code)
        back = vmin + code * span / 4095.0
        worst = max(worst, abs(v - back))
    return codes, lsb

TABLE = [math.sin(2 * math.pi * k / 64) for k in range(64)]
codes_old, lsb_old = quantize12(TABLE, new=False)
codes_new, lsb_new = quantize12(TABLE, new=True)
actual_step = 2.0 / 4095.0            # the back-map's own step (span = 2.0)
law(4, "THE TWO LSBs: the codes and the back-map never change; the REPORTED "
       "LSB becomes the actual code step (span/4095 = %.6e, was span/4096 "
       "= %.6e — a %.3f%% lie in the reported LSB); the worst error stays "
       "the same quantization truth"
    % (lsb_new, lsb_old, (lsb_new - lsb_old) / lsb_new * 100),
    codes_old == codes_new
    and abs(lsb_new - actual_step) < 1e-15
    and abs(lsb_old - actual_step) > 1e-7
    and abs(lsb_old / lsb_new - 4095.0 / 4096.0) < 1e-12,
    "one convention: the reported LSB is the step the codes actually take")

# ------------------------------------------------------------------
# L5-L7 — the evaluator trio

MAX_DEPTH = 64

class DepthError(Exception):
    pass


def parse_depth(formula):
    """A frame model of the recursive-descent parse: every atom AND every
    unary link is one frame (his 'thousands of (' and thousands of '-'
    shapes)."""
    depth = 0
    max_seen = 0
    for ch in formula:
        if ch == "(" or ch == "-":
            depth += 1
            max_seen = max(max_seen, depth)
            if max_seen > MAX_DEPTH:
                raise DepthError("expression nests deeper than %d" % MAX_DEPTH)
        elif ch == ")":
            depth -= 1
    return max_seen


deep_ok = parse_depth("(" * 40 + "1+2" + ")" * 40)
try:
    parse_depth("(" * 1000 + "1" + ")" * 1000)
    bomb = "parsed"
except DepthError:
    bomb = "FormatException"
try:
    parse_depth("-" * 1000 + "1")
    minusbomb = "parsed"
except DepthError:
    minusbomb = "FormatException"
law(5, "THE DEPTH CAP: an honest 40-deep formula parses (deepest frame %d, "
       "cap 64); a 1000-deep '(' bomb AND a 1000-minus chain are plain "
       "FormatExceptions — TryEvaluate catches them and returns false, "
       "NEVER an uncatchable StackOverflow" % deep_ok,
    deep_ok == 40 and bomb == "FormatException" and minusbomb == "FormatException",
    "the unary chain is a frame too — the cap must see both bomb shapes; "
    "honest formulas sit far under 64 frames")


def sign_new(v):
    return v if math.isnan(v) else float(math.copysign(1.0, v) if v != 0 else 0.0)


def sign_old(v):
    if math.isnan(v):
        raise ArithmeticException if False else ArithmeticError()
    return float(math.copysign(1.0, v) if v != 0 else 0.0)


law(6, "THE NaN SIGN: sign(NaN) propagates NaN (never a throw — the old "
       "Math.Sign(NaN) raised ArithmeticException, which TryEvaluate's "
       "FormatException-only catch let through, killing the math channel "
       "on sign(sqrt(-1))); sign of +-x and 0 unchanged",
    math.isnan(sign_new(float("nan")))
    and sign_new(3.5) == 1.0 and sign_new(-2.0) == -1.0 and sign_new(0.0) == 0.0
    and sign_new(-0.0) == 0.0,
    "NaN in, NaN out — the channel-level finite-hold law does the rest")

# the call buffer: per-node reuse, zero steady-state allocation
allocs_old = 0
allocs_new = 0
CALLS_PER_SAMPLE = 3          # his 'three calls in a formula'
SAMPLES = 1000000
for _ in range(SAMPLES):
    for _c in range(CALLS_PER_SAMPLE):
        allocs_old += 1       # new double[args] per call per sample
# new: one buffer per NODE, built at parse time
allocs_new = CALLS_PER_SAMPLE  # the parse-time buffers, once
law(7, "THE CALL BUFFER: three function calls in a formula at 1 MS/s used "
       "to allocate %s double[] per second; the per-node reusable buffer "
       "allocates %s arrays ONCE at parse time — zero in the steady state"
    % (format(allocs_old, ","), format(allocs_new, ",")),
    allocs_old == SAMPLES * CALLS_PER_SAMPLE
    and allocs_new == CALLS_PER_SAMPLE
    and allocs_new < allocs_old / 1000,
    "the walk is single-threaded and nested calls own their own buffers — "
    "one buffer per call node is the whole law")

# ------------------------------------------------------------------
# L8-L10 — the correlation + the FIR window

def cross_correlation_old(a, b, max_lag):
    na = sum(v * v for v in a)
    nb = sum(v * v for v in b)
    norm = math.sqrt(na * nb)
    out = []
    for lag in range(-max_lag, max_lag + 1):
        lo = max(0, -lag)
        hi = min(len(a) - 1, len(b) - 1 - lag)
        acc = sum(a[n] * b[n + lag] for n in range(lo, hi + 1))
        out.append(acc / norm)
    return out


def cross_correlation_new(a, b, max_lag):
    ma = sum(a) / len(a)
    mb = sum(b) / len(b)
    aa = [v - ma for v in a]
    bb = [v - ma for v in b] if False else [v - mb for v in b]
    na = sum(v * v for v in aa)
    nb = sum(v * v for v in bb)
    norm = math.sqrt(na * nb)
    out = []
    for lag in range(-max_lag, max_lag + 1):
        lo = max(0, -lag)
        hi = min(len(aa) - 1, len(bb) - 1 - lag)
        acc = sum(aa[n] * bb[n + lag] for n in range(lo, hi + 1))
        out.append(acc / norm)
    return out


# THE DC GLUE (his own shape): two INDEPENDENT noises, both carrying
# a +10 DC offset — the old total-energy shape reads them as a NEAR-
# PERFECT match at lag 0 (the DC cross-term dominates); the
# mean-removed shape says the truth: nothing above noise.
base_a = [rng.uniform(-1, 1) for _ in range(512)]
base_b = [rng.uniform(-1, 1) for _ in range(512)]
a_dc = [v + 10.0 for v in base_a]
b_dc = [v + 10.0 for v in base_b]
old_r = cross_correlation_old(a_dc, b_dc, 16)
new_r = cross_correlation_new(a_dc, b_dc, 16)
old_peak = old_r.index(max(old_r)) - 16
old_best = max(old_r)
new_best = max(new_r)
# and the aligned pair keeps its peak WITH contrast: the same noise
# delayed by 5, both offset — the old shape's winner sits ~0.003 above
# its lag-0 neighbour (the DC flattened the landscape); the new shape
# holds a real contrast.
a_al = [v + 10.0 for v in base_a]
b_al = [0.0] * 5 + [v + 10.0 for v in base_a[:-5]]
old_al = cross_correlation_old(a_al, b_al, 16)
new_al = cross_correlation_new(a_al, b_al, 16)
old_contrast = max(old_al) - old_al[16]
new_contrast = max(new_al) - sorted(new_al)[-2]
law(8, "THE DC GLUE: two INDEPENDENT offset noises — the old shape peaks "
       "at lag %d with %.4f (a NEAR-PERFECT match out of unrelated "
       "signals: the DC cross-term is the 'correlation'); the mean-removed "
       "shape reads %.4f (the truth — noise). And the delayed aligned pair: "
       "the old winner sits %.4f above its runner-up (a flattened "
       "landscape), the new one %.4f (a real peak at lag 5)"
    % (old_peak, old_best, new_best, old_contrast, new_contrast),
    old_peak == 0 and old_best > 0.95 and new_best < 0.15
    and new_al.index(max(new_al)) - 16 == 5 and new_contrast > 10 * old_contrast,
    "subtract each mean before BOTH the correlation and the energies — "
    "the Pearson shape per lag")

# the autocorrelation laws survive: r[0] exactly 1, even symmetry
n = 512
tone = [math.cos(2 * math.pi * 4 * k / n) for k in range(n)]
ac = cross_correlation_new(tone, tone, 8)
symmetric = all(abs(ac[8 + l] - ac[8 - l]) < 1e-12 for l in range(1, 9))
law(9, "THE AUTOCORRELATION SURVIVES: a zero-mean tone's autocorrelation "
       "still reads r[0] = 1.0 EXACTLY (the mean-removed energy normalises "
       "itself), the peak at lag 0, even symmetry to 1e-12",
    abs(ac[8] - 1.0) < 1e-12 and symmetric and ac[8] == max(ac),
    "mean removal changes nothing a zero-mean signal already satisfied")

# the delayed copy: the lag keeps, the value becomes the Pearson
# expectation (the exact formula, computable from the fixture)
xs = [rng.uniform(-1, 1) for _ in range(2048)]
d = 17
ys = [0.0] * d + xs[:]
mx = sum(xs) / len(xs)
my = sum(ys) / len(ys)
ex = sum((v - mx) ** 2 for v in xs)
ey = sum((v - my) ** 2 for v in ys)
num = sum((xs[k] - mx) * (ys[k + d] - my) for k in range(len(xs)))
expected = num / math.sqrt(ex * ey)
r_new = cross_correlation_new(xs, ys, 64)
peak_idx = r_new.index(max(r_new))
law(10, "THE DELAYED COPY: the peak keeps its lag +17 and the value is the "
        "exact Pearson expectation of the fixture (%.15f — the formula the "
        "shipped card will pin inline)" % expected,
    peak_idx - 64 == 17 and abs(r_new[64 + 17] - expected) < 1e-12,
    "mean removal shifts the value by a computable epsilon — the lag is "
    "the invariant, the value the formula")

# ------------------------------------------------------------------
# L11 — the symmetric FIR window

def window_periodic(kind_coefs, k, N):
    x = 2.0 * math.pi * k / N
    return sum(c * math.cos(j * x) for j, c in enumerate(kind_coefs))


def window_symmetric(kind_coefs, k, N):
    if N <= 1:
        return 1.0
    x = 2.0 * math.pi * k / (N - 1)
    return sum(c * math.cos(j * x) for j, c in enumerate(kind_coefs))


HAMMING = [0.54, -0.46]


def fir_lowpass(taps, fc, fs, symmetric):
    center = (taps - 1) // 2
    h = []
    for k in range(taps):
        p = k - center
        v = 2.0 * fc / fs if p == 0 else math.sin(2 * math.pi * fc * p / fs) / (math.pi * p)
        w = window_symmetric(HAMMING, k, taps) if symmetric else window_periodic(HAMMING, k, taps)
        h.append(v * w)
    s = sum(h)
    return [v / s for v in h]


def worst_asym(h):
    return max(abs(h[k] - h[len(h) - 1 - k]) for k in range(len(h)))


def centroid_delay(h):
    s = sum(h)
    return sum(k * h[k] for k in range(len(h))) / s


a11 = worst_asym(fir_lowpass(11, 0.1, 1.0, False))
s11 = worst_asym(fir_lowpass(11, 0.1, 1.0, True))
d11 = centroid_delay(fir_lowpass(11, 0.1, 1.0, True))
d11p = centroid_delay(fir_lowpass(11, 0.1, 1.0, False))
law(11, "THE SYMMETRIC WINDOW: the periodic window broke odd-tap symmetry "
        "(11 taps: max|h[k]-h[N-1-k]| = %.2e, the group delay %.3f instead "
        "of 5.000) — the symmetric window (2*pi*k/(N-1)) lands at %.2e "
        "and the delay EXACTLY (taps-1)/2 = 5.000; 21/51/101 taps land "
        "under 1e-12 too (the periodic: %.1e / %.1e / %.1e — his numbers)"
    % (a11, d11p, s11, worst_asym(fir_lowpass(21, 0.1, 1.0, False)),
       worst_asym(fir_lowpass(51, 0.1, 1.0, False)),
       worst_asym(fir_lowpass(101, 0.1, 1.0, False))),
    s11 < 1e-12 and abs(d11 - 5.0) < 1e-9 and a11 > 1e-2
    and worst_asym(fir_lowpass(21, 0.1, 1.0, True)) < 1e-12
    and worst_asym(fir_lowpass(51, 0.1, 1.0, True)) < 1e-12
    and worst_asym(fir_lowpass(101, 0.1, 1.0, True)) < 1e-12,
    "a symmetric window makes an odd-tap windowed-sinc filter exactly "
    "linear-phase — the delay (taps-1)/2 is the promise the designer "
    "always made")

# the symmetric window itself is the textbook closed form
w_ok = all(abs(window_symmetric(HAMMING, k, 11)
               - (0.54 - 0.46 * math.cos(2 * math.pi * k / 10))) < 1e-15
           for k in range(11))
law(12, "THE SYMMETRIC WINDOW IS THE TEXTBOOK: w[k] = 0.54 - "
        "0.46*cos(2*pi*k/(N-1)) at every k of an 11-tap Hamming — the "
        "linear-phase convention, not a new invention",
    w_ok,
    "the cos series at 2*pi*k/(N-1) IS the symmetric definition")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (12 laws)")
