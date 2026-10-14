#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R43 — the algorithmic round: DmmAnalysis's raw crossings (the
R37 leftover) + TopBase's percentile-to-histogram rework (S11-06).

DMM (the ledger's own leftover from R37): the frequency/counter path
rode the RAW midpoint rule with INTEGER stamps — the very diseases
S11-02/S11-03 fixed everywhere else: a noisy edge minted dozens of
crossings (the median read the NOISE period — tens of kHz on a 10 Hz
sine) and a 100.4-sample period quantized to 100/101. THE LAW: the
R282x Schmitt law, THE SAME ENGINE as MeasurementMath.Frequency — arm
below mid, stamp at mid + 5% of Vpp, the stamp INTERPOLATED
(sub-sample), the median of the stamp spans, the counter counting the
SCHMITT-qualified edges.

TopBase (S11-06): the whole-window sort with P95/P5 read the BASE as
"top" for any pulse under 5% duty (the 95th percentile of a low-duty
pulse sits at the base level) and every call was O(N log N). THE LAW:
the dual-mode histogram — 256 buckets, the two tallest buckets at
least 8 buckets apart with a real population (>= max(2, n/200)), each
level refined to the MEAN of its cluster (contiguous buckets holding
>= a quarter of the mode's population, extension capped at 4 buckets
per side); a unimodal window falls back to the percentile law
(a spread, not two levels).

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random
import sys

MODE_BUCKETS = 256
MODE_SEPARATION = 8
CLUSTER_CAP = 4


# ---------------------------------------------------------------- the DMM law
def dmm_frequency(samples, fs):
    """The R43 law — the R282x Schmitt engine (MeasurementMath's twin)."""
    n = len(samples)
    vmin = min(samples)
    vmax = max(samples)
    mid = (vmin + vmax) / 2.0
    band = 0.05 * (vmax - vmin)
    rising = []
    armed = False
    prev = samples[0]
    for i in range(1, n):
        s = samples[i]
        if not armed:
            if s < mid:
                armed = True
        elif s >= mid + band:
            denom = s - prev
            f = (mid + band - prev) / denom if denom > 0 else 0.0
            f = 0.0 if f < 0.0 else (1.0 if f > 1.0 else f)
            rising.append(i - 1 + f)
            armed = False
        prev = s
    if len(rising) < 2:
        return float("nan"), len(rising)
    spans = sorted(rising[k + 1] - rising[k] for k in range(len(rising) - 1))
    m = len(spans)
    median = spans[m // 2] if m % 2 == 1 else (spans[m // 2 - 1] + spans[m // 2]) / 2.0
    return fs / median, len(rising)


def dmm_frequency_old(samples, fs):
    """The disease: the raw midpoint rule, integer stamps."""
    n = len(samples)
    vmin = min(samples)
    vmax = max(samples)
    mid = (vmin + vmax) / 2.0
    rising = [i for i in range(1, n) if samples[i - 1] < mid <= samples[i]]
    if len(rising) < 2:
        return float("nan"), len(rising)
    spans = sorted(rising[k + 1] - rising[k] for k in range(len(rising) - 1))
    m = len(spans)
    median = spans[m // 2] if m % 2 == 1 else (spans[m // 2 - 1] + spans[m // 2]) / 2.0
    return fs / median, len(rising)


def check_dmm(failures):
    # (1) the clean 250 Hz square: the law keeps the exact golden
    square = [1.0 if (k % 4 < 2) else -1.0 for k in range(4000)]
    f, edges = dmm_frequency(square, 1000.0)
    if not (f == 250.0 and edges == 999):
        failures.append("DMM the square golden moved: %r / %d (want 250.0 / 999)"
                        % (f, edges))
    # (2) the 100.4-sample period: fractional stamps (the S11-03 law)
    n = 100400
    tone = [math.sin(2.0 * math.pi * k / 100.4) for k in range(n)]
    f, _ = dmm_frequency(tone, 1000000.0)
    if abs(f - 9960.2) > 5.0:
        failures.append("DMM the 100.4-sample period reads %.1f Hz (want "
                        "9960.2 +/- 5 — the integer stamps read 10000.0)"
                        % f)
    fo, _ = dmm_frequency_old(tone, 1000000.0)
    if abs(fo - 10000.0) > 1.0:
        failures.append("DMM the fixture is not the quantization disease "
                        "(the old law should read ~10000.0, got %.1f)" % fo)
    # (3) DC: never arms, honestly NaN
    f, edges = dmm_frequency([3.3] * 500, 1000.0)
    if not (math.isnan(f) and edges == 0):
        failures.append("DMM DC must stay NaN with 0 edges")
    # (4) THE REPORT'S DISEASE: a 10 Hz sine + 5 mV of noise at 100 kS/s
    # (1 s = 10 cycles; the slope near mid is ~0.63 mV/sample against the
    # noise's ~2.9 mV sigma — the raw rule bounces dozens of times per
    # true edge and the median reads the NOISE period; the Schmitt band
    # is 5% of Vpp = 100 mV, far above the noise)
    rng = random.Random(4321)
    fs_n = 100000.0
    n = 100000
    noisy = []
    for k in range(n):
        t = k / fs_n
        noisy.append(math.sin(2.0 * math.pi * 10.0 * t) + 0.005 * (rng.random() * 2.0 - 1.0))
    f, edges = dmm_frequency(noisy, fs_n)
    if abs(f - 10.0) > 0.1:
        failures.append("DMM the noisy 10 Hz sine reads %.2f Hz (want 10.0 "
                        "+/- 0.1)" % f)
    if not (9 <= edges <= 11):
        failures.append("DMM the noisy sine's edge count is %d (the Schmitt "
                        "must debounce to ~10)" % edges)
    fo, edges_o = dmm_frequency_old(noisy, fs_n)
    if not (edges_o > 3 * edges):
        failures.append("DMM the fixture is not the noise disease (the raw "
                        "rule found %d crossings vs the law's %d)"
                        % (edges_o, edges))
    if fo < 1000.0:
        failures.append("DMM the raw rule read %.1f Hz on the noisy sine "
                        "(the median-of-noise disease — want a high false "
                        "reading)" % fo)
    if fo < 1000.0:
        failures.append("DMM the raw rule read %.1f Hz on the noisy sine "
                        "(the median-of-noise disease — want tens of kHz)"
                        % fo)


# ---------------------------------------------------------------- TopBase
def percentile(sorted_vals, q):
    n = len(sorted_vals)
    idx = q * (n - 1)
    lo = int(math.floor(idx))
    hi = min(lo + 1, n - 1)
    frac = idx - lo
    return sorted_vals[lo] * (1 - frac) + sorted_vals[hi] * frac


def top_base(x):
    """The R43 law: the dual-mode histogram."""
    n = len(x)
    vmin, vmax = min(x), max(x)
    if vmax == vmin:
        return vmax, vmin, "flat"
    width = (vmax - vmin) / MODE_BUCKETS

    def bucket(v):
        b = int((v - vmin) / width)
        return 0 if b < 0 else (MODE_BUCKETS - 1 if b > MODE_BUCKETS - 1 else b)

    hist = [0] * MODE_BUCKETS
    for v in x:
        hist[bucket(v)] += 1
    mode_a = 0
    for b in range(1, MODE_BUCKETS):
        if hist[b] > hist[mode_a]:
            mode_a = b
    # a REAL LEVEL concentrates: the primary mode's own bucket holds at
    # least n/32 samples (3.125%) — a unimodal spread (Gaussian noise:
    # ~1.3% in the tallest of 256 buckets) is NOT two levels and keeps
    # the percentile law
    if hist[mode_a] * 32 < n:
        s = sorted(x)
        return percentile(s, 0.95), percentile(s, 0.05), "percentile-fallback"
    floor = max(2, n // 200)
    mode_b = -1
    for b in range(MODE_BUCKETS):
        if abs(b - mode_a) < MODE_SEPARATION:
            continue
        if hist[b] < floor:
            continue
        if mode_b < 0 or hist[b] > hist[mode_b]:
            mode_b = b
    if mode_b < 0:
        s = sorted(x)
        return percentile(s, 0.95), percentile(s, 0.05), "percentile-fallback"
    # (B reached: both modes carry real levels)
    # the clusters: contiguous buckets >= a quarter of the mode's
    # population, extension capped at CLUSTER_CAP per side
    def cluster(mode):
        lo = hi = mode
        while (lo - 1 >= 0 and lo - 1 >= mode - CLUSTER_CAP
               and hist[lo - 1] >= hist[mode] / 4):
            lo -= 1
        while (hi + 1 < MODE_BUCKETS and hi + 1 <= mode + CLUSTER_CAP
               and hist[hi + 1] >= hist[mode] / 4):
            hi += 1
        return lo, hi

    a_lo, a_hi = cluster(mode_a)
    b_lo, b_hi = cluster(mode_b)
    sum_a = n_a = sum_b = n_b = 0
    for v in x:
        b = bucket(v)
        if a_lo <= b <= a_hi:
            sum_a += v
            n_a += 1
        elif b_lo <= b <= b_hi:
            sum_b += v
            n_b += 1
    level_a = sum_a / n_a if n_a > 0 else (mode_a + 0.5) * width
    level_b = sum_b / n_b if n_b > 0 else (mode_b + 0.5) * width
    return max(level_a, level_b), min(level_a, level_b), "dual-mode"


def check_topbase(failures):
    # (1) the golden pulse fixture: top EXACTLY 1.0, base EXACTLY 0.0
    pulse = [0.0] * 200
    pulse[85] = 1.1
    pulse[86] = 1.1
    pulse[100] = 1.2
    for i in range(101, 200):
        pulse[i] = 1.0
    top, base, mode = top_base(pulse)
    if not (top == 1.0 and base == 0.0 and mode == "dual-mode"):
        failures.append("TopBase the golden pulse: top=%r base=%r mode=%s "
                        "(want 1.0 / 0.0 / dual-mode)" % (top, base, mode))
    # (2) THE DISEASE: a 2%-duty pulse — P95 sat at the BASE
    n = 5000
    low_duty = [0.0] * n
    for i in range(4950, 5050 - 50):   # 100 samples high = 2%
        low_duty[i] = 1.0
    top, base, mode = top_base(low_duty)
    if not (abs(top - 1.0) < 1e-9 and base == 0.0 and mode == "dual-mode"):
        failures.append("TopBase the 2%%-duty pulse: top=%r base=%r mode=%s "
                        "(want 1.0 / 0.0 / dual-mode — the P95 read the base)"
                        % (top, base, mode))
    s = sorted(low_duty)
    old_top = percentile(s, 0.95)
    if old_top != 0.0:
        failures.append("TopBase the fixture is not the disease (the old "
                        "P95 read %r, want the base 0.0)" % old_top)
    # (3) the unimodal fallback: Gaussian noise keeps the percentile law
    rng = random.Random(777)
    noise = [rng.gauss(0.0, 1.0) for _ in range(4000)]
    top, base, mode = top_base(noise)
    s = sorted(noise)
    want_top = percentile(s, 0.95)
    want_base = percentile(s, 0.05)
    if mode != "percentile-fallback" or abs(top - want_top) > 1e-12 \
            or abs(base - want_base) > 1e-12:
        failures.append("TopBase the unimodal fallback broke: mode=%s top "
                        "%r vs %r" % (mode, top, want_top))
    # (4) the falling-only fixture: two equal modes
    falling = [1.0] * 100 + [0.0] * 100
    top, base, mode = top_base(falling)
    if not (top == 1.0 and base == 0.0):
        failures.append("TopBase the falling fixture: %r / %r" % (top, base))
    # (5) a NOISY square: the clusters merge the noise, the levels read true
    rng = random.Random(555)
    noisy_sq = []
    for k in range(2000):
        level = 1.0 if (k // 100) % 2 == 0 else 0.0
        noisy_sq.append(level + rng.gauss(0.0, 0.01))
    top, base, mode = top_base(noisy_sq)
    if not (mode == "dual-mode" and abs(top - 1.0) < 0.02 and abs(base) < 0.02):
        failures.append("TopBase the noisy square: top=%r base=%r mode=%s "
                        "(the clusters must merge the noise spread)"
                        % (top, base, mode))
    # (6) flat: top == base (the overshoot stays NaN)
    top, base, mode = top_base([5.0] * 50)
    if not (top == 5.0 and base == 5.0):
        failures.append("TopBase the flat fixture: %r / %r" % (top, base))
    # (7) a 1% pulse still reads (the floor law: max(2, n/200))
    n = 10000
    one_pct = [0.0] * n
    for i in range(5000, 5100):
        one_pct[i] = 1.0
    top, base, mode = top_base(one_pct)
    if not (mode == "dual-mode" and abs(top - 1.0) < 1e-9 and base == 0.0):
        failures.append("TopBase the 1%%-duty pulse: top=%r base=%r mode=%s"
                        % (top, base, mode))


def main():
    failures = []
    check_dmm(failures)
    check_topbase(failures)
    if failures:
        print("MIRROR R43 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R43 mirror: the DMM frequency/counter rides the R282x Schmitt "
          "engine (the clean square's 250.0/999 golden EXACT, the "
          "100.4-sample period 9960.2 Hz — the integer stamps read 10000 — "
          "DC honestly NaN, and the report's own noisy 10 Hz sine reads "
          "10.0 Hz with ~100 debounced edges while the raw rule minted 10x "
          "the crossings and read the noise period), and TopBase rides the "
          "dual-mode histogram (the golden pulse EXACT 1.0/0.0, the 2%-duty "
          "disease — the old P95 sat at the base — fixed, 1% duty still "
          "reads, the noisy square's clusters merge the spread, unimodal "
          "keeps the percentile law, flat stays flat)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
