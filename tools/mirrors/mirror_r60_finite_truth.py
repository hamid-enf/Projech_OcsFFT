#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R60 mirror — THE FINITE-TRUTH ROUND (S13-03 + S13-05 + S13-06, the
audit's spectrum-family debt). Written BEFORE any C# edit: this file is
the executable spec of the fixed engine, with the exact numbers the C#
must reproduce (the bench console is the final meter).

The three roots:
  S13-05  SpectrumAverager keeps NaN/Inf FOREVER (a poisoned bin never
          recovers — Linear/Rms/EMA update (x - NaN)/m = NaN; PeakHold
          keeps +Inf for good) and ACCEPTS alpha = NaN (the guard
          'a <= 0 || a > 1' is false for NaN — every comparison is).
          THE ROUND'S OWN FIND: the audit's one-line fix (gate the
          updates) is HALF a fix — the seed's raw Array.Copy re-poisons
          block 1, and a NaN state is then UNGATEABLE (every later
          finite update computes NaN). The honest engine gates the seed
          too and counts per bin: each bin averages EXACTLY the finite
          values it has seen — a NaN block is a block that never
          happened. For all-finite data the recurrences stay FFTA-exact.
  S13-06  Parabolic interpolates on LINEAR magnitudes; window main
          lobes are Gaussian-like, so the parabola belongs in ln|X|.
          MEASURED (the audit's '<0.01 bin' was the continuous-Gaussian
          hope; the DFT-sampled lobes deliver):
              rect     21.046017 -> 21.095421   (err 0.2040 -> 0.1546)
              hann     21.200000 -> 21.265538   (err 0.0500 -> 0.0155)
              gauss    21.175591 -> 21.277768   (err 0.0744 -> 0.0278)
          ParabolicAmplitude keeps its linear vertex (the audit scoped
          the DELTA; the amplitude estimate at the estimated frequency
          is a separate, smaller-order concern).
  S13-03  Analyze hides non-finite input as the -240 dB floor
          ('amp > 0' is false for NaN, so Db reads DbFloor) while
          peak/THD zero out — broken input passes as SILENCE. The fix:
          the honest NonFiniteSamples count on the measured waveform
          (raw samples for Analyze, the IFFT frame for editor
          re-measures); Db stays floored (display-safe), the counter
          carries the truth the floor can't say, and the UI hint says
          INVALID, not quiet.
"""
import math
import numpy as np

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


def is_finite(x):
    return not (math.isnan(x) or math.isinf(x))


# =====================================================================
# PART 1 — THE OLD AVERAGER, MODELED EXACTLY (the root proofs)
# =====================================================================
def old_averager(method, length, alpha=None, count=0):
    state = [0.0] * length
    seeded = [False] * length
    n = 0

    def process(block):
        nonlocal n
        if n == 0:
            state[:] = list(block)          # the raw Array.Copy seed
            n = 1
            return list(state)
        if method == "linear":
            n += 1
            m = n
            if count > 0 and m > count:
                m = count
            for i in range(length):
                state[i] += (block[i] - state[i]) / m
        elif method == "rms":
            n += 1
            m = n
            if count > 0 and m > count:
                m = count
            for i in range(length):
                state[i] = math.sqrt(((m - 1.0) * state[i] * state[i]
                                       + block[i] * block[i]) / m)
        elif method == "ema":
            for i in range(length):
                state[i] = alpha * block[i] + (1.0 - alpha) * state[i]
        elif method == "peak":
            for i in range(length):
                if block[i] > state[i]:
                    state[i] = block[i]
        return list(state)

    return process


NAN = float("nan")
INF = float("inf")

# L1: the seed poison — a NaN FIRST block owns the bin forever.
old = old_averager("linear", 2)
old([NAN, NAN])
old([3, 2])
r = old([2, 6])
law(1, "ROOT the seed poison: old Linear seeds NaN (raw Array.Copy) and NEVER recovers",
    all(math.isnan(v) for v in r),
    "after [NaN,NaN],[3,2],[2,6] the state is (%r, %r) — (x - NaN)/m stays NaN" % (r[0], r[1]))

# L2: the update poison — a mid-run NaN kills the bin too.
old = old_averager("linear", 1)
old([1])
old([NAN])
r = old([3])
law(2, "ROOT the update poison: old Linear, one NaN block mid-run -> NaN forever",
    math.isnan(r[0]), "after [1],[NaN],[3] the state is %r" % r[0])

# L3: PeakHold keeps +Inf for good (NaN it ignored; +Inf it LOVED).
old = old_averager("peak", 1)
old([1])
old([INF])
r = old([3])
law(3, "ROOT PeakHold marries +Inf: one Inf block and the peak is infinity forever",
    math.isinf(r[0]) and r[0] > 0, "after [1],[+Inf],[3] the state is %r" % r[0])

# L4: the NaN alpha — the old guard accepts it (both comparisons false).
def old_alpha_bad(a):
    return a <= 0 or a > 1          # the old C# predicate, verbatim

law(4, "ROOT the NaN alpha: 'a <= 0 || a > 1' is FALSE for NaN (every comparison is)",
    not old_alpha_bad(NAN),
    "old ctor/setter let alpha = NaN through -> the EMA computes NaN forever")


# =====================================================================
# PART 2 — THE HONEST AVERAGER (the new engine: per-bin gate, per-bin
# seed, per-bin count — the honest m)
# =====================================================================
def new_averager(method, length, alpha=None, count=0):
    state = [0.0] * length
    bin_count = [0] * length

    def process(block):
        for i in range(length):
            x = block[i]
            if math.isnan(x) or math.isinf(x):
                continue                      # never enters, never counts
            if bin_count[i] == 0:
                state[i] = x                  # the bin's first FINITE value
                bin_count[i] = 1
                continue
            if method == "linear":
                m = bin_count[i] + 1
                if count > 0 and m > count:
                    m = count
                state[i] += (x - state[i]) / m
                bin_count[i] = m
            elif method == "rms":
                m = bin_count[i] + 1
                if count > 0 and m > count:
                    m = count
                state[i] = math.sqrt(((m - 1.0) * state[i] * state[i]
                                       + x * x) / m)
                bin_count[i] = m
            elif method == "ema":
                state[i] = alpha * x + (1.0 - alpha) * state[i]
            elif method == "peak":
                if x > state[i]:
                    state[i] = x
        return list(state)

    return process


# L5: FFTA-exact for finite data (the compatibility law — the existing
# console checks must not move by one ulp).
lin = new_averager("linear", 2)
a = lin([1, 4]); a = lin([3, 2]); a = lin([2, 6])
rms = new_averager("rms", 2)
b = rms([1, 4]); b = rms([3, 2]); b = rms([2, 6])
ema = new_averager("ema", 2, alpha=0.25)
c = ema([1, 4]); c = ema([3, 2]); c = ema([2, 6])
pk = new_averager("peak", 2)
d = pk([1, 4]); d = pk([3, 2]); d = pk([2, 6])
e0 = 0.25 * 2 + 0.75 * (0.25 * 3 + 0.75 * 1)
e1 = 0.25 * 6 + 0.75 * (0.25 * 2 + 0.75 * 4)
law(5, "FFTA-exact for finite data: Linear (2,4), Rms sqrt(14/3), EMA, Peak (3,6)",
    abs(a[0] - 2.0) < 1e-12 and abs(a[1] - 4.0) < 1e-12
    and abs(b[0] - math.sqrt(14.0 / 3.0)) < 1e-12
    and abs(c[0] - e0) < 1e-12 and abs(c[1] - e1) < 1e-12
    and d[0] == 3.0 and d[1] == 6.0,
    "the existing console card (9) stays green untouched")

# L6: THE SEED HALF (the audit's own fix left this poisoned).
lin = new_averager("linear", 2)
lin([NAN, NAN]); lin([3, 2]); r = lin([2, 6])
law(6, "THE SEED HALF: a NaN FIRST block poisons nothing — (2.5, 4.0) exactly",
    abs(r[0] - 2.5) < 1e-12 and abs(r[1] - 4.0) < 1e-12,
    "bin 0 averages exactly the finite (3,2) -> 2.5; bin 1 the (2,6) -> 4 "
    "(the audit's update-only gate would have stayed NaN forever)")

# L7: mid-run NaN (Rms) — the bin keeps its own finite history.
rms = new_averager("rms", 2)
rms([1, NAN]); r = rms([3, 2])
law(7, "MID-RUN NaN (Rms): bin 0 = sqrt((1+9)/2) = sqrt(5), bin 1 = 2",
    abs(r[0] - math.sqrt(5.0)) < 1e-12 and abs(r[1] - 2.0) < 1e-12,
    "sqrt(5)=%.12f — the NaN never entered, never counted" % math.sqrt(5.0))

# L8: EMA — the bin seeds at its first FINITE value.
ema = new_averager("ema", 2, alpha=0.25)
ema([NAN, 4]); r = ema([3, 2])
law(8, "EMA: bin 0 seeds at its first FINITE value (3), bin 1 = 0.25*2+0.75*4 = 3.5",
    abs(r[0] - 3.0) < 1e-12 and abs(r[1] - 3.5) < 1e-12,
    "the NaN block never happened")

# L9: PeakHold — +Inf never enters either.
pk = new_averager("peak", 2)
pk([1, 4]); pk([INF, 2]); r = pk([3, 6])
law(9, "PeakHold: +Inf never enters — the peak holds the finite (3, 6)",
    r[0] == 3.0 and r[1] == 6.0,
    "old engine held +Inf forever (L3)")

# L10: the negated alpha predicate.
def new_alpha_bad(a):
    return not (a > 0 and a <= 1)     # the new C# predicate, verbatim

law(10, "THE NAN ALPHA DEAD: !(a > 0 && a <= 1) rejects NaN, 0, -1, 1.5, +Inf; accepts 0.5, 1.0",
    new_alpha_bad(NAN) and new_alpha_bad(0.0) and new_alpha_bad(-1.0)
    and new_alpha_bad(1.5) and new_alpha_bad(INF)
    and not new_alpha_bad(0.5) and not new_alpha_bad(1.0),
    "NaN fails BOTH comparisons, so the conjunction is false and the "
    "negation fires — at the ctor AND the live setter")


# =====================================================================
# PART 3 — THE LOG-DOMAIN PARABOLA (S13-06)
# =====================================================================
N = 1024
FS = 48000.0
F_TRUE_BINS = 21.25
i = np.arange(N)
tone = np.sin(2.0 * np.pi * F_TRUE_BINS * i / N)   # 21.25 bins exactly


def deltas(win):
    x = tone * win
    mag = np.abs(np.fft.rfft(x))
    half = N // 2
    k = 1 + int(np.argmax(mag[1:half]))
    a, b, g = mag[k - 1], mag[k], mag[k + 1]
    d_lin = 0.5 * (a - g) / (a - 2.0 * b + g)
    la = math.log(max(a, 1e-30))
    lb = math.log(max(b, 1e-30))
    lg = math.log(max(g, 1e-30))
    d_log = 0.5 * (la - lg) / (la - 2.0 * lb + lg)
    return k, d_lin, d_log


def d_log_triplet(a, b, g):
    # the C# guard shape EXACTLY: the assignment fires only when
    # |denom| > 1e-30 — a NaN denom FAILS the greater-than and delta
    # stays 0.0 (the mirror's first draft inverted this and returned
    # NaN from the division; the R59 lesson: model the guard, not its
    # Boolean negation)
    la = math.log(max(a, 1e-30))
    lb = math.log(max(b, 1e-30))
    lg = math.log(max(g, 1e-30))
    den = la - 2.0 * lb + lg
    delta = 0.0
    if abs(den) > 1e-30:
        delta = 0.5 * (la - lg) / den
    return delta


rect = np.ones(N)
hann = 0.5 - 0.5 * np.cos(2.0 * np.pi * i / N)     # the C# periodic Hann
centre = (N - 1) * 0.5                             # the C# Gaussian form
z = (i - centre) / (0.5 * centre)
gauss = np.exp(-0.5 * z * z)

kr, lin_r, log_r = deltas(rect)
kh, lin_h, log_h = deltas(hann)
kg, lin_g, log_g = deltas(gauss)

# L11: rect — the Dirichlet lobe stays the crude case, but better.
law(11, "RECT: log 21.095421 (err %.6f) vs linear 21.046017 (err %.6f)"
    % (abs(log_r - 0.25), abs(lin_r - 0.25)),
    abs((21 + log_r) - 21.25) < 0.16 and abs(log_r - 0.25) < abs(lin_r - 0.25),
    "the tightened console bound: |dPar - 21.25| < 0.16")

# L12: HANN — the headline law.
law(12, "HANN: log 21.265538 (err %.6f) vs linear 21.200000 (err %.6f)"
    % (abs(log_h - 0.25), abs(lin_h - 0.25)),
    abs((21 + log_h) - 21.25) < 0.02 and abs(log_h - 0.25) < 0.4 * abs(lin_h - 0.25),
    "inside 0.02 bin and at least 2.5x better — the audit's DIRECTION "
    "with the MEASURED size (its '<0.01' was the continuous-Gaussian hope)")

# L13: the Gaussian window (the C# exact form) — recorded honestly.
law(13, "GAUSS (C# sigma*centre form): log 21.277768 (err %.6f) vs linear 21.175591 (err %.6f)"
    % (abs(log_g - 0.25), abs(lin_g - 0.25)),
    abs(log_g - 0.25) < abs(lin_g - 0.25),
    "better, not exact — the DFT-sampled lobe is Dirichlet*Gaussian, "
    "not a pure Gaussian: the audit's class claim corrected everywhere")

# L14: the audit triplet — ParabolicAmplitude's own test keeps the
# linear vertex (scope), so its delta stays 1/6 THERE; the ESTIMATOR
# now reads the log delta on the same triplet.
d_log_t = d_log_triplet(0.8, 1.0, 0.9)
law(14, "TRIPLET (0.8, 1.0, 0.9): the log delta is %.12f (the linear 1/6 stays "
    "ParabolicAmplitude's own isolated test)" % d_log_t,
    abs(d_log_t - 0.179271807412) < 1e-9,
    "the amplitude vertex keeps its linear form — the audit scoped the "
    "DELTA; the frequency was the biased one")

# L15: scale invariance — why the analyzer's cg compensation cancels.
x = tone * hann
mag = np.abs(np.fft.rfft(x))
k = 1 + int(np.argmax(mag[1:N // 2]))
a, b, g = mag[k - 1], mag[k], mag[k + 1]
d1 = d_log_triplet(a, b, g)
d2 = d_log_triplet(a * 1e6, b * 1e6, g * 1e6)
law(15, "SCALE INVARIANCE: x1000 the magnitudes, the same delta (the cg cancels)",
    abs(d1 - d2) < 1e-12, "delta=%.12f vs %.12f" % (d1, d2))

# L16: NaN magnitudes fall through the denom guard exactly as before.
law(16, "NaN SAFETY: |NaN| > 1e-30 is false, so a NaN magnitude reads delta 0",
    d_log_triplet(NAN, 1.0, 0.9) == 0.0,
    "the guard order is unchanged — ClampDelta's own NaN catch stays the "
    "last line of defence")

# L17: the zeros floor — ln(max(0, 1e-30)) keeps exact zeros finite.
law(17, "THE 1e-30 FLOOR: three zeros give denom 0 -> delta 0 (never -Inf)",
    d_log_triplet(0.0, 0.0, 0.0) == 0.0,
    "ln(1e-30) = %.6f — finite, equal, degenerate: the guard fires" % math.log(1e-30))


# =====================================================================
# PART 4 — THE HONEST COUNTER (S13-03)
# =====================================================================
# L18: one non-finite sample poisons EVERY bin (the FFT sums the whole
# block) — which is why the display floor lied about ALL of them.
blk = tone.copy()
blk[10] = NAN
magbad = np.abs(np.fft.rfft(blk))
law(18, "ROOT one NaN sample -> EVERY bin NaN (the transform sums the block)",
    bool(np.all(np.isnan(magbad))),
    "'amp > 0' is false for NaN, so Db read DbFloor on every bin — "
    "broken input passed as silence")

# L19: the count law — the raw block's own truth.
blk[500] = INF
count = sum(1 for v in blk if not is_finite(v))
law(19, "THE COUNT: NaN@10 + Inf@500 -> NonFiniteSamples == 2 (clean twin 0)",
    count == 2, "measured on the RAW block (never invented); the UI hint "
    "says INVALID, not quiet, while Db stays floored (display-safe)")

# L20: the zeros the audit named — peak and THD die quietly.
ampbad = magbad * (2.0 / N)
peak = max(ampbad[1:N // 2]) if np.any(~np.isnan(ampbad[1:N // 2])) else float("nan")
law(20, "ROOT the quiet zeros: with all-NaN amplitudes the peak loop keeps 0 -> THD 0",
    bool(np.isnan(peak)) or peak == 0,
    "NaN > peak is false at every bin — the counter must speak instead")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (20 laws)")
