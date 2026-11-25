# R127 mirror -- the frequency/time-truth round (AUDIT V3: A-07, A-09, A-14, A-17)
# A-07: MeasurementMath.Frequency's born-high marker enters the span math.
# A-14: RunningMeasurements stamps a born-high pseudo-rise at 0 the same way.
# A-09: Delay is integer-lag only (and NaN means read a silent 0).
# A-17: RiseTime/FallTime anchors are integer samples in WaveformRuleStream.
import math

fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def median(v):
    s = sorted(v)
    n = len(s)
    return s[n // 2] if n % 2 else 0.5 * (s[n // 2 - 1] + s[n // 2])


NAN = float("nan")

# --------------------------------------------------------------------- A-07
def freq(x, fs, new):
    lo, hi = min(x), max(x)
    mid, band = (lo + hi) / 2.0, 0.05 * (hi - lo)
    rising = []
    armed = not (x[0] >= mid + band)
    if not armed and not new:
        rising.append(0.0)                      # the born-high marker (old)
    prev = x[0]
    for i in range(1, len(x)):
        s = x[i]
        if new and (math.isnan(s) or math.isinf(s)):
            continue                            # prev stays last finite
        if not armed:
            if s < mid:
                armed = True
        elif s >= mid + band:
            d = s - prev
            f = (mid + band - prev) / d if d > 0 else 0.0
            rising.append(i - 1 + max(0.0, min(1.0, f)))
            armed = False
        prev = s
    if len(rising) < 2:
        return NAN
    return fs / median([rising[k + 1] - rising[k] for k in range(len(rising) - 1)])


def square(n, phase, period=100):
    return [1.0 if ((i + phase) % period) < period // 2 else 0.0 for i in range(n)]


FS = 100000.0   # true f = 1000 Hz at period 100 samples
# born-high (phase 40: high at 0, falls at 10, rises at 60/160/260)
g = square(170, 40)
fold, fnew = freq(g, FS, False), freq(g, FS, True)
check("A-07 old: gate of 1.7 periods reads the partial span (median of [59.55,100] -> ~1253 Hz, +25%)",
      abs(fold - FS / 79.775) < 0.5, "old=%.1f Hz vs true 1000" % fold)
check("A-07 new: the same gate reads 1000 Hz", abs(fnew - 1000.0) < 1e-6)
g2 = square(120, 40)    # marker + ONE real rise (at 60)
fold2, fnew2 = freq(g2, FS, False), freq(g2, FS, True)
check("A-07 old: marker+1 edge fabricates ~1679 Hz; new reads NaN (undetermined)",
      abs(fold2 - FS / 59.55) < 0.5 and math.isnan(fnew2), "old=%.0f" % fold2)
g3 = square(300, 50)    # born-low control: unchanged
check("A-07 control: a born-low gate is bit-identical old vs new",
      freq(g3, FS, False) == freq(g3, FS, True) == 1000.0)
g4 = square(300, 50)
g4[137] = NAN           # finite-skip keeps the reading alive
check("A-07 new: a NaN in the gate does not derail the crossing walk",
      not math.isnan(freq(g4, FS, True)))

# --------------------------------------------------------------------- A-09
# R145 note: the 'new' scorer simulated below is R127's covariance;
# the shipped score is the NORMALIZED correlation now (the covariance
# carried a window-energy tilt -- bench 89.908 deg for a true 90,
# reproduced bit-exactly and decomposed in mirror_r145_phase_delay,
# which owns the current accuracy law). This section keeps R127's
# historical verdicts (sub-sample refinement + the finite laws),
# which R145 preserves unchanged.
def delay(a, b, maxlag, new):
    if new:
        fa = [v for v in a if math.isfinite(v)]
        fb = [v for v in b if math.isfinite(v)]
        ma = sum(fa) / len(fa) if fa else 0.0
        mb = sum(fb) / len(fb) if fb else 0.0
    else:
        ma = sum(a) / len(a)
        mb = sum(b) / len(b)
    scores = {}
    best, bestlag = -1e308, 0
    for lag in range(-maxlag, maxlag + 1):
        ssum, ov = 0.0, 0
        for i in range(len(a)):
            j = i + lag
            if j < 0 or j >= len(b):
                continue
            if new and not (math.isfinite(a[i]) and math.isfinite(b[j])):
                continue
            ssum += (a[i] - ma) * (b[j] - mb)
            ov += 1
        sc = ssum / ov if ov > 0 and math.isfinite(ssum) else -1e308
        scores[lag] = sc
        if sc > best or (sc == best and abs(lag) < abs(bestlag)):
            best, bestlag = sc, lag
    if not new:
        return float(bestlag)
    if best == -1e308:
        return NAN
    if -maxlag < bestlag < maxlag:
        ym, y0, yp = scores[bestlag - 1], scores[bestlag], scores[bestlag + 1]
        den = ym - 2 * y0 + yp
        d = 0.5 * (ym - yp) / den if den != 0 else 0.0
        d = max(-1.0, min(1.0, d))
        return bestlag + d
    return float(bestlag)


# period 20 (the regime where Phase accuracy bites: integer lag is
# +-9 deg there); maxLag < period, as any sane caller bounds it.
a = [math.sin(2 * math.pi * i / 20.0) for i in range(600)]
b24 = [math.sin(2 * math.pi * (i - 2.4) / 20.0) for i in range(600)]
check("A-09 old: a 2.4-sample delay reads the integer 2 (0.4 low)",
      delay(a, b24, 9, False) == 2.0)
dnew = delay(a, b24, 9, True)
check("A-09 new: parabolic peak reads the sub-sample delay (measured err < 0.01)",
      abs(dnew - 2.4) < 0.02, "got %.4f" % dnew)
a100 = [math.sin(2 * math.pi * i / 100.0) for i in range(600)]
b25 = [math.sin(2 * math.pi * (i - 25) / 100.0) for i in range(600)]
check("A-09 new: a true integer delay stays integer to <0.01 sample",
      abs(delay(a100, b25, 50, True) - 25.0) < 0.01,
      "got %.6f" % delay(a100, b25, 50, True))
bN = b24[:]
for k in range(0, 600, 37):
    bN[k] = NAN
check("A-09 old: NaN input silently reads delay 0; new judges finite pairs",
      delay(a, bN, 9, False) == 0.0 and abs(delay(a, bN, 9, True) - 2.4) < 0.05)
flat = [1.0] * 600
check("A-09 new: flat channels still read 0 (the tie law is untouched)",
      delay(flat, flat, 50, True) == 0.0)

# --------------------------------------------------------------------- A-14
def live_stamps(x, new):
    lo, hi = min(x), max(x)          # steady refs (the detector's own)
    mid, band = (lo + hi) / 2.0, 0.05 * (hi - lo)
    armed, seen_below, stamps = True, False, []
    for i, s in enumerate(x):
        if s < mid:
            seen_below = True
        if not armed:
            if s < mid:
                armed = True
        elif s >= mid + band:
            armed = False
            if new and not seen_below:
                pass                  # the pseudo is never recorded
            else:
                stamps.append(float(i))
            seen_below = False
    return stamps


x = square(350, 40)   # born-high; real rises at 60, 160, 260
so, sn = live_stamps(x, False), live_stamps(x, True)
check("A-14 old: the born-high pseudo at 0 opens a 60-sample 'period'",
      so[0] == 0.0 and (so[1] - so[0]) == 60.0)
check("A-14 new: no pseudo -- every recorded interval is a true period",
      sn[0] == 60.0 and all(sn[k + 1] - sn[k] == 100.0 for k in range(len(sn) - 1)))
xl = square(350, 50)
check("A-14 control: a born-low stream stamps identically old vs new",
      live_stamps(xl, False) == live_stamps(xl, True))

# --------------------------------------------------------------------- A-17
def frac_pos(i, s, level, pi, pv):
    if pv < level <= s:
        den = s - pv
        f = (level - pv) / den if den > 0 else 0.0
    elif pv > level >= s:
        den = pv - s
        f = (pv - level) / den if den > 0 else 0.0
    else:
        return float(i)
    return pi + max(0.0, min(1.0, f)) * (i - pi)


# one-sample step 0.05 -> 0.95 between i=10 and i=11; levels 0.1/0.9
a_new = frac_pos(11, 0.95, 0.1, 10, 0.05)
c_new = frac_pos(11, 0.95, 0.9, 10, 0.05)
check("A-17: the instant rise reads its true 0.89 samples, not the integer 0",
      abs((c_new - a_new) - 0.8 / 0.9) < 1e-9,
      "fractional=%.3f samples" % (c_new - a_new))
# 1.6-sample ramp: 10:0.0, 11:0.5, 12:1.0
a2 = frac_pos(11, 0.5, 0.1, 10, 0.0)
c2 = frac_pos(12, 1.0, 0.9, 11, 0.5)
check("A-17: a 1.6-sample 10-90 rise reads 1.6 (the integer law read 1)",
      abs((c2 - a2) - 1.6) < 1e-9)

print()
print("R127 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
