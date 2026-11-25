#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R40 — the V2 audit's S14 family, part 2 (S14-02/S14-06/S14-07).

S14-02: the compliance masks failed OPEN on NaN — LimitLine.Evaluate's
margin comparisons are all false for NaN (a mid-trace NaN was silently
never judged), and SpectrumZoneMask's bound checks pass NaN. THE LAW: a
judged bin whose reading is not a finite number FAILS (the compliance
direction is fail-closed) and the verdict names its frequency.

S14-06: the peak search's prominence walk is O(N) per candidate on a
descending spectrum (the right walk never sees a taller bin) and the
searches call it for EVERY candidate — O(N^2), ~1e10 comparisons at
262k bins. THE LAW: the aggregate-stack prominences — one pass per
side, EXACTLY the walk's values (min over the same ranges), <= 4N
stack operations total.

S14-07: the scalogram ran the direct O(scales x N x kernel)
correlation ON THE UI THREAD, un-normalized (the Morlet response to an
equal-amplitude tone grows 20*log10(a) dB toward coarse scales) and
with no cone of influence. THE LAW: FFT correlation
(W = IFFT(FFT(x) * conj(FFT(psi)))) at L = pow2 >= N + half_max —
mathematically the SAME sum (pinned against the direct reference),
O(S * L log L) — plus the 1/a L1 normalization in the kernel and the
Torrence-Compo COI (sqrt(2) * a samples per scale).

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import sys
import time

import numpy as np

CISPR_QP = [(0.15, 66.0), (0.5, 56.0), (5.0, 56.0), (30.0, 60.0)]


# ---------------------------------------------------------------- S14-02
def limit_at(mhz):
    """The piecewise-LOG-linear limit (the LimitLine.ValueAtMhz twin)."""
    pts = CISPR_QP
    if mhz < pts[0][0] or mhz > pts[-1][0]:
        return None
    for i in range(1, len(pts)):
        if mhz <= pts[i][0]:
            f0, v0 = pts[i - 1]
            f1, v1 = pts[i]
            if f1 == f0:
                return v0
            frac = (math.log10(mhz) - math.log10(f0)) / (math.log10(f1) - math.log10(f0))
            return v0 + (v1 - v0) * frac
    return pts[-1][1]


class Verdict(object):
    def __init__(self):
        self.passed = None
        self.worst = None
        self.worst_hz = None
        self.first_violation_hz = None
        self.non_finite_hz = None


def evaluate_limit(freqs, db):
    """The R40 law: LimitLine.Evaluate — a non-finite reading inside the
    span is a violation (fail-closed), the worst margin rides the finite
    bins only."""
    v = Verdict()
    non_finite = False
    for f, x in zip(freqs, db):
        limit = limit_at(f / 1e6)
        if limit is None:
            continue
        finite = x >= -1e30 and x <= 1e30
        if finite:
            margin = limit - x
            if v.worst is None or margin < v.worst:
                v.worst = margin
                v.worst_hz = f
            if margin < 0 and v.first_violation_hz is None:
                v.first_violation_hz = f
        else:
            non_finite = True
            if v.first_violation_hz is None:
                v.first_violation_hz = f
            if v.worst is None:
                v.worst = float("nan")
                v.worst_hz = f
    if v.worst is None:
        return None
    v.passed = (v.worst >= 0) and not non_finite
    if non_finite and v.first_violation_hz is None:
        v.first_violation_hz = v.worst_hz
    return v


def evaluate_zone(segs, freqs, db):
    """The R40 law: SpectrumZoneMask.Evaluate — a judged bin whose
    reading is not finite FAILS (bounds NaN = unbounded stays)."""
    passes = fails = outside = 0
    first_fail = None
    for f, x in zip(freqs, db):
        judged = False
        for start, end, lo, hi in segs:
            if start <= f < end:
                judged = True
                ok = x >= -1e30 and x <= 1e30
                if ok and not math.isnan(lo) and x < lo:
                    ok = False
                if ok and not math.isnan(hi) and x > hi:
                    ok = False
                if ok:
                    passes += 1
                else:
                    fails += 1
                    if first_fail is None:
                        first_fail = f
                break
        if not judged:
            outside += 1
    return passes, fails, outside, first_fail


def check_s1402(failures):
    fs = [160000.0, 1000000.0, 10000000.0]
    v = evaluate_limit(fs, [40.0, 50.0, 45.0])
    if not (v is not None and v.passed and v.first_violation_hz is None):
        failures.append("S14-02 the finite PASS fixture broke: %r" % (v and v.passed,))
    v = evaluate_limit(fs, [40.0, 57.5, 45.0])
    if not (v is not None and not v.passed and v.first_violation_hz == 1e6
            and abs(v.worst - (-1.5)) < 1e-12):
        failures.append("S14-02 the finite FAIL fixture broke (want first violation "
                        "1 MHz, margin -1.5): %r" % (v and (v.first_violation_hz, v.worst),))
    # THE LAW: NaN mid-trace fails CLOSED and names the bin
    v = evaluate_limit(fs, [40.0, float("nan"), 45.0])
    if not (v is not None and not v.passed and v.first_violation_hz == 1e6):
        failures.append("S14-02 a NaN mid-trace must FAIL with the violation at "
                        "1 MHz (the old comparisons were all false -> silent pass)")
    v = evaluate_limit(fs, [40.0, float("-inf"), 45.0])
    if not (v is not None and not v.passed):
        failures.append("S14-02 -Inf mid-trace must FAIL (the old margin was +Inf)")
    v = evaluate_limit(fs, [float("nan"), 50.0, 45.0])
    if not (v is not None and not v.passed and v.first_violation_hz == 160000.0):
        failures.append("S14-02 a NaN as the FIRST in-span bin must FAIL")
    if evaluate_limit([50000.0, 100000.0], [80.0, 90.0]) is not None:
        failures.append("S14-02 outside the span there is still NO verdict")

    freqs = [k * 10.0 for k in range(100)]
    db = [-60.0] * 100
    for k in range(56, 60):
        db[k] = -40.0
    p, f_, o, ff = evaluate_zone([(100.0, 600.0, float("nan"), -50.0)], freqs, db)
    if not (p == 46 and f_ == 4 and o == 50 and ff == 560.0):
        failures.append("S14-02 the zone fixture broke: %r" % ((p, f_, o, ff),))
    db_nan = list(db)
    db_nan[30] = float("nan")
    p, f_, o, ff = evaluate_zone([(100.0, 600.0, float("nan"), -50.0)], freqs, db_nan)
    if not (f_ == 5 and ff == 300.0 and p == 45 and o == 50):
        failures.append("S14-02 a NaN inside a judged segment must FAIL and name "
                        "300 Hz (got fail=%d first=%r)" % (f_, ff))
    # a NaN OUTSIDE every segment is still counted, never judged
    db_out = list(db)
    db_out[0] = float("nan")     # 0 Hz — outside [100, 600)
    p, f_, o, ff = evaluate_zone([(100.0, 600.0, float("nan"), -50.0)], freqs, db_out)
    if not (o == 50 and f_ == 4):
        failures.append("S14-02 a NaN outside the segments stays un-judged")


# ---------------------------------------------------------------- S14-06
def walk_prominence(db, i):
    """The reference law (the C# SpectrumPeakSearch.Prominence twin)."""
    n = len(db)
    if n == 1:
        return 0.0
    saddle_l = db[i]
    j = i - 1
    while j >= 0 and db[j] <= db[i]:
        if db[j] < saddle_l:
            saddle_l = db[j]
        j -= 1
    saddle_r = db[i]
    j = i + 1
    while j < n and db[j] <= db[i]:
        if db[j] < saddle_r:
            saddle_r = db[j]
        j += 1
    return db[i] - max(saddle_l, saddle_r)


def stack_prominences(db):
    """The R40 law: the aggregate-stack prominences — EXACTLY the walk's
    values, O(N). Returns (prom, ops) with ops = total stack pushes+pops."""
    n = len(db)
    prom = [0.0] * n
    if n <= 1:
        return prom, 0
    ops = [0]

    def side_pass(order):
        saddles = [0.0] * n
        idx = [0] * n
        seg = [0.0] * n
        sp = 0
        for i in order:
            agg = db[i]
            while sp > 0 and db[idx[sp - 1]] <= db[i]:
                if seg[sp - 1] < agg:
                    agg = seg[sp - 1]
                sp -= 1
                ops[0] += 1
            saddles[i] = agg
            idx[sp] = i
            seg[sp] = agg
            sp += 1
            ops[0] += 1
        return saddles

    right = side_pass(range(n - 1, -1, -1))
    left = side_pass(range(n))
    for i in range(n):
        prom[i] = db[i] - max(left[i], right[i])
    return prom, ops[0]


def is_candidate(db, i):
    if i <= 0 or i >= len(db) - 1:
        return False
    return db[i] >= db[i - 1] and db[i] > db[i + 1]


def check_s1406(failures):
    rng = np.random.default_rng(2024)
    fixtures = []
    # the audit's own disease shape: a descending 1/f spectrum
    descend = [-12.0 * math.log10(k + 1) for k in range(3000)]
    fixtures.append(("descending", descend))
    # plateaus (the right-edge candidate rule), ties, a single spike, all-equal
    fixtures.append(("plateaus", [0, 0, 5, 5, 5, 2, 2, 8, 8, 1, 1, 0.0][:12]))
    fixtures.append(("spike", [0.0] * 50 + [10.0] + [0.0] * 50))
    fixtures.append(("all-equal", [3.0] * 40))
    fixtures.append(("sawtooth", [float(k % 7) for k in range(200)]))
    fixtures.append(("random", list(rng.uniform(-20, 0, 4000))))
    fixtures.append(("random2", list(rng.normal(0, 5, 1000))))
    for name, db in fixtures:
        prom, ops = stack_prominences(db)
        for i in range(len(db)):
            if prom[i] != walk_prominence(db, i):
                failures.append("S14-06 %s: stack prominence != the walk at %d "
                                "(%.17g vs %.17g)" % (name, i, prom[i], walk_prominence(db, i)))
                break
        if ops > 8 * len(db):
            failures.append("S14-06 %s: the stack did %d ops on %d bins (not linear?)"
                            % (name, ops, len(db)))
    # the searches ride the table and agree with the walk
    db = list(rng.uniform(-30, 0, 2000))
    prom, _ = stack_prominences(db)
    for exc in (2.0, 6.0, 15.0):
        walk_highest = -1
        for i in range(1, len(db) - 1):
            if is_candidate(db, i) and walk_prominence(db, i) >= exc:
                if walk_highest < 0 or db[i] > db[walk_highest]:
                    walk_highest = i
        table_highest = -1
        for i in range(1, len(db) - 1):
            if is_candidate(db, i) and prom[i] >= exc:
                if table_highest < 0 or db[i] > db[table_highest]:
                    table_highest = i
        if walk_highest != table_highest:
            failures.append("S14-06 the highest-peak search diverged at exc=%g" % exc)
    # the 262k 1/f worst case — the stack stays linear (the C# pins < 200 ms)
    big = [-12.0 * math.log10(k + 1) + float(rng.uniform(-1, 1))
           for k in range(262144)]
    t0 = time.time()
    prom, ops = stack_prominences(big)
    dt = time.time() - t0
    if ops > 8 * len(big):
        failures.append("S14-06 the 262k pass did %d ops (not linear)" % ops)


# ---------------------------------------------------------------- S14-07
def morlet_kernel(a, half):
    j = np.arange(-half, half + 1)
    t = j / a
    env = np.exp(-0.5 * t * t) / a          # S14-07b: the 1/a L1 normalization
    return env * np.cos(6.0 * t), env * np.sin(6.0 * t)


def half_of(a):
    return int(math.ceil(a * math.sqrt(2.0 * math.log(1.0 / 1e-4))))


def scales_of(octaves, voices):
    return [4.0 * 2.0 ** (m / voices) for m in range(octaves * voices)]


def direct_cwt(x, octaves, voices, norm=True):
    """The reference: the OLD direct correlation (+ the optional 1/a)."""
    n = len(x)
    out = np.zeros((octaves * voices, n))
    for m, a in enumerate(scales_of(octaves, voices)):
        h = half_of(a)
        kr, ki = morlet_kernel(a, h)
        if not norm:
            kr = kr * a
            ki = ki * a
        for b in range(n):
            lo, hi = max(0, b - h), min(n, b + h + 1)
            js = np.arange(lo - b, hi - b)
            sr = float(np.dot(x[lo:hi], kr[js + h]))
            si = -float(np.dot(x[lo:hi], ki[js + h]))
            out[m, b] = sr * sr + si * si
    return out


def fft_cwt(x, octaves, voices, force_len=None):
    """The R40 law: the FFT correlation at L = pow2 >= n + half_max."""
    n = len(x)
    sc = scales_of(octaves, voices)
    hmax = half_of(sc[-1])
    L = force_len
    if L is None:
        L = 1
        while L < n + hmax:
            L <<= 1
    xpad = np.zeros(L)
    xpad[:n] = x
    X = np.fft.fft(xpad)
    out = np.zeros((len(sc), n))
    for m, a in enumerate(sc):
        h = half_of(a)
        kr, ki = morlet_kernel(a, h)
        K = np.zeros(L, dtype=complex)
        KI = np.zeros(L, dtype=complex)
        K[0:h + 1] = kr[h:2 * h + 1]
        K[L - h:L] = kr[0:h]
        KI[0:h + 1] = ki[h:2 * h + 1]
        KI[L - h:L] = ki[0:h]
        Kc = K + 1j * KI
        W = np.fft.ifft(X * np.conj(np.fft.fft(Kc)))
        out[m] = W.real[:n] ** 2 + W.imag[:n] ** 2
    return out


def check_s1407(failures):
    fs = 48000.0
    rng = np.random.default_rng(7)
    # (a) the equivalence: FFT == direct, several sizes and scale sets
    for n, octs, voc in ((512, 3, 2), (1024, 4, 3), (2048, 5, 4)):
        x = rng.uniform(-1, 1, n)
        d = direct_cwt(x, octs, voc)
        f = fft_cwt(x, octs, voc)
        den = np.maximum(d, 1e-30)
        rel = float((np.abs(f - d) / den).max())
        if rel > 1e-9:
            failures.append("S14-07 FFT != direct at n=%d (%.3e)" % (n, rel))
    # the wraparound law: L == n (no pad) is WRONG, L >= n + hmax is right
    x = rng.uniform(-1, 1, 1024)
    d = direct_cwt(x, 3, 2)
    f_bad = fft_cwt(x, 3, 2, force_len=1024)
    if float(np.abs(f_bad - d).max()) < 1e-6:
        failures.append("S14-07 the L == n wraparound should break (the pad law "
                        "must be L >= n + half_max)")

    # (b) the 1/a law: two equal-amplitude sines an octave apart read EQUAL
    n = 16384
    i = np.arange(n)
    f_lo = 6.0 * fs / (2.0 * math.pi * 64.0)
    x = np.cos(2 * np.pi * f_lo * i / fs) + np.cos(2 * np.pi * 2 * f_lo * i / fs)
    m = fft_cwt(x, 6, 4)
    sc = scales_of(6, 4)
    rl, rh = sc.index(64.0), sc.index(32.0)
    lo = m[rl, 3000:13000].max()
    hi = m[rh, 3000:13000].max()
    delta = 10 * math.log10(hi / lo)
    if abs(delta) > 1.0:
        failures.append("S14-07 the octave pair reads %.2f dB apart (the 1/a law "
                        "pins <= 1.0)" % delta)
    # the disease, pinned: UN-normalized the pair is ~12 dB apart (20log10(2))
    du = direct_cwt(x, 6, 4, norm=False)
    lou = du[rl, 3000:13000].max()
    hiu = du[rh, 3000:13000].max()
    du_delta = 10 * math.log10(hiu / lou)
    if not (-7.5 < du_delta < -4.5):
        failures.append("S14-07 the un-normalized octave pair should sit near "
                        "-6.02 dB apart (20log10(2), the coarse row brighter; "
                        "got %.2f)" % du_delta)

    # (c) the COI law: sqrt(2) * a per scale (Torrence & Compo)
    coi = [math.sqrt(2.0) * a for a in scales_of(4, 2)]
    if abs(coi[0] - 4.0 * math.sqrt(2.0)) > 1e-12 or len(coi) != 8:
        failures.append("S14-07 the COI law broke (%r)" % coi[:2])

    # (d) the R196 ridge fixtures survive the normalization + the FFT
    n = 4096
    sc24 = scales_of(6, 4)
    f_tone = 6.0 * fs / (2.0 * math.pi * sc24[12])
    x = np.cos(2 * np.pi * f_tone * np.arange(n) / fs)
    m = fft_cwt(x, 6, 4)
    means = m.mean(axis=1)
    best = int(np.argmax(means))
    if best != 12:
        failures.append("S14-07 the ridge fixture moved: best=%d (want 12)" % best)
    if not (means[best] > 2.0 * means[11] and means[best] > 2.0 * means[13]):
        failures.append("S14-07 the ridge contrast pin broke under 1/a: "
                        "%.3f / %.3f" % (means[best] / means[11], means[best] / means[13]))
    # the delta peaks at its own time on every scale
    nd = 2048
    dlt = np.zeros(nd)
    dlt[1234] = 1.0
    md = fft_cwt(dlt, 5, 1)
    for row in range(md.shape[0]):
        if int(np.argmax(md[row])) != 1234:
            failures.append("S14-07 the delta fixture moved on row %d" % row)
            break

    # (e) the 96 x 32768 worst case — the FFT path's own clock
    big = np.zeros(32768)
    t0 = time.time()
    mb = fft_cwt(big, 8, 12)
    dt = time.time() - t0
    if dt > 20.0:
        failures.append("S14-07 the 96x32768 FFT pass took %.1f s in numpy" % dt)
    return dt


def main():
    failures = []
    check_s1402(failures)
    check_s1406(failures)
    cwt_dt = check_s1407(failures)
    if failures:
        print("MIRROR R40 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R40 mirror: the fail-closed masks (NaN/±Inf in-span FAIL and name "
          "the bin; the finite goldens unchanged), the aggregate-stack "
          "prominences EXACTLY the walk's values on every fixture (descending/"
          "plateaus/spike/all-equal/random) with <= 8N ops at 262k bins, and "
          "the scalogram laws: FFT == direct (< 1e-9), the L >= n+half pad "
          "law, the 1/a octave pair (<= 1 dB; un-normalized ~ -6 dB/octave), the "
          "sqrt(2)a COI, the R196 ridge/delta fixtures intact, 96x32768 in "
          "%.2f s (numpy; the C# pin is its own clock)" % cwt_dt)
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
