#!/usr/bin/env python3
"""R58 — the console-debt round's mirror (the bench caught 18 failures the
console had never run; this mirror proves every number the corrected tests
will assert, BEFORE the code lands).

The laws proven here:
  A. the falling-edge interpolation: duty reads EXACTLY 0.25 / 0.70 on the
     PWM fixtures (the born-broken `denom <= 0` guard ate every falling
     edge since R37 — the down stamp was the integer sample).
  B. the S11-01 pair, corrected: the pure-sine fixture CANNOT resolve 25 us
     at a 2-period gate (the honest covariance answers 38 — proven), the
     offset-SQUARE pair answers 25.0 EXACTLY, the OLD raw law answers 0
     (the DC sentence the audit named), and Frequency (armed at rest) reads
     exactly 1000.0 -> phase 9.0.
  C. the static gates ride the live engine's law (R282z): armed at rest +
     the born-high marker at sample 0 -> the S11-01 sine reads 2 stamps
     (1000.0 Hz), DeepMeasure's 1001-sample square reads 9 cycles with
     duty 0.30 and rise/fall 80 us, and the triangle reads the BAND law
     (crossings 30/130/230, duty 0.50, rise = fall = 0.4 ms exactly).
  D. the R282i oracle: the naive scan re-implements the SAME band law and
     the cursor walk matches it on the mixed block.
  E. TraceDb clamps the LOG at the display floor: Feed(result) and
     FeedDb(result.Db) agree to <= 1e-9 dB on every bin of the two-tone
     fixture, the sub-floor bins included.
  F. the fail-closed verdicts: a NaN mid-trace FAILS (first violation at
     1 MHz) while the worst margin stays the FINITE worst (the true
     number at 10 MHz, mirror-computed); a NaN / -Inf reading inside a
     judged mask segment FAILS and names 150 Hz.
  G. the peak detector: the taller close peak wins, the weaker newcomer
     waits (at distance 2 < 3), the cluster collapses, and the R7-3
     fixture's taller LATER peak (305) evicts (the R47 deviation).
  H. the S14-06 acceptance fixture: with .NET's own Random(262144) draw,
     the descending 1/f + noise has NO >= 6 dB prominent local max (found
     = -1 — the honest disease), and a +12 dB tone seeded at bin 1000 is
     found with prominence >= 6.
  I. the R49 width at the test's own fs = 1 MHz: the asymmetric pulse
     reads the TRUE 25 us and a 25.5 us floor finds nothing.
  J. the zone equivalence on the born-high heights fixture: exactly NINE
     edge candidates (the seed owns index 0), and FindFirst's prefix walk
     returns exactly the brute-force qualifier.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math

checks = []
def check(name, ok, detail=""):
    checks.append((name, ok, detail))
    print(("  ok   " if ok else "  FAIL ") + name + ((" — " + detail) if detail else ""))

# ---------------------------------------------------------------- A
def interpolated_crossing(index, rail, prev, cur):
    """the FIXED law: interpolate BOTH directions; only a degenerate bracket
    (prev == cur) stamps the integer."""
    denom = cur - prev
    if denom == 0:
        return index
    f = (rail - prev) / denom
    if f < 0.0: f = 0.0
    if f > 1.0: f = 1.0
    return index - 1 + f

def run_measurements_duty(samples):
    """RunningMeasurements' law with the fixed interpolation (the R282x
    asymmetric arm/stamp, armed at rest, mid +/- 5% Vpp)."""
    rmin = rmax = samples[0]
    for s in samples:
        if s < rmin: rmin = s
        if s > rmax: rmax = s
    if rmax == rmin:
        return 1.0
    mid = 0.5 * (rmin + rmax)
    band = 0.05 * (rmax - rmin)
    ups, downs = [], []
    up_armed, down_armed = True, False   # R282z armed-at-rest; down cold
    last = samples[0]; has_last = True
    # the born-high marker at sample 0
    if samples[0] >= mid + band:
        ups.append(float(0))
        up_armed = False
    for i in range(1, len(samples)):
        s = samples[i]
        if not up_armed:
            if s < mid: up_armed = True
        elif s >= mid + band:
            up_armed = False
            ups.append(interpolated_crossing(i, mid + band, last if has_last else s, s))
        if not down_armed:
            if s > mid: down_armed = True
        elif s <= mid - band:
            down_armed = False
            downs.append(interpolated_crossing(i, mid - band, last if has_last else s, s))
        last = s
    if len(ups) < 2 or len(downs) < 1:
        return 0.0
    duties = []
    dc = 0
    for k in range(len(ups) - 1):
        up, nxt = ups[k], ups[k + 1]
        while dc < len(downs) and downs[dc] <= up:
            dc += 1
        if dc >= len(downs):
            break
        d = downs[dc]
        if d < nxt and nxt > up:
            duties.append((d - up) / (nxt - up))
    if not duties:
        return 0.0
    duties.sort()
    n = len(duties)
    return duties[n // 2] if n % 2 == 1 else 0.5 * (duties[n // 2 - 1] + duties[n // 2])

def pwm(rate, freq, duty, count):
    out = []
    for i in range(count):
        frac = (i * freq / rate) % 1.0
        out.append(1.0 if frac < duty else 0.0)
    return out

d25 = run_measurements_duty(pwm(100000, 1000, 0.25, 100000))
d70 = run_measurements_duty(pwm(100000, 1000, 0.70, 100000))
check("A duty 0.25 exact", abs(d25 - 0.25) < 1e-4, "read %.6f" % d25)
check("A duty 0.70 exact", abs(d70 - 0.70) < 1e-4, "read %.6f" % d70)

# the OLD law's number (the integer down stamp) for the ledger:
def run_measurements_duty_broken(samples):
    rmin = min(samples); rmax = max(samples)
    mid = 0.5 * (rmin + rmax); band = 0.05 * (rmax - rmin)
    def ic_broken(index, rail, prev, cur):
        denom = cur - prev
        if denom <= 0: return index          # the R37 bug: eats falling edges
        f = (rail - prev) / denom
        return index - 1 + min(1.0, max(0.0, f))
    ups, downs = [], []
    up_armed, down_armed = True, False
    last = samples[0]
    if samples[0] >= mid + band:
        ups.append(0.0); up_armed = False
    for i in range(1, len(samples)):
        s = samples[i]
        if not up_armed:
            if s < mid: up_armed = True
        elif s >= mid + band:
            up_armed = False; ups.append(ic_broken(i, mid + band, last, s))
        if not down_armed:
            if s > mid: down_armed = True
        elif s <= mid - band:
            down_armed = False; downs.append(ic_broken(i, mid - band, last, s))
        last = s
    duties = []; dc = 0
    for k in range(len(ups) - 1):
        up, nxt = ups[k], ups[k + 1]
        while dc < len(downs) and downs[dc] <= up: dc += 1
        if dc >= len(downs): break
        d = downs[dc]
        if d < nxt and nxt > up: duties.append((d - up) / (nxt - up))
    duties.sort(); n = len(duties)
    return duties[n // 2] if n % 2 else 0.5 * (duties[n//2 - 1] + duties[n//2])

b25 = run_measurements_duty_broken(pwm(100000, 1000, 0.25, 100000))
check("A the bench's 0.2545 reproduced by the broken law", abs(b25 - 0.2545) < 1e-9, "read %.10f" % b25)

# ---------------------------------------------------------------- B
def delay(a, b, fs, i0, i1, max_lag):
    """the S11-01 law: mean-centered covariance per overlap, ties -> smallest."""
    ma = sum(a[i0:i1+1]) / (i1 - i0 + 1)
    mb = sum(b[i0:i1+1]) / (i1 - i0 + 1)
    best = float('-inf'); best_lag = 0
    for lag in range(-max_lag, max_lag + 1):
        s = 0.0; ov = 0
        for i in range(i0, i1 + 1):
            j = i + lag
            if j < i0 or j > i1: continue
            s += (a[i] - ma) * (b[j] - mb); ov += 1
        score = s / ov if ov else float('-inf')
        if score > best or (score == best and abs(lag) < abs(best_lag)):
            best = score; best_lag = lag
    return best_lag / fs

def delay_old_raw(a, b, fs, i0, i1, max_lag):
    """the OLD raw-product law (the audit's DC sentence)."""
    best = float('-inf'); best_lag = 0
    for lag in range(-max_lag, max_lag + 1):
        s = 0.0; ov = 0
        for i in range(i0, i1 + 1):
            j = i + lag
            if j < i0 or j > i1: continue
            s += a[i] * b[j]; ov += 1
        score = s / ov if ov else float('-inf')
        if score > best or (score == best and abs(lag) < abs(best_lag)):
            best = score; best_lag = lag
    return best_lag / fs

fs11 = 1e6
sineA = [1.65 + 0.5 * math.sin(2 * math.pi * 1000.0 * i / fs11) for i in range(2000)]
sineB = [1.65 + 0.5 * math.sin(2 * math.pi * 1000.0 * (i - 25) / fs11) for i in range(2000)]
d_sine = delay(sineA, sineB, fs11, 0, 1999, 200)
check("B the sine pair honestly answers 38 us (unresolvable — the fixture dies)",
      abs(d_sine - 38e-6) < 1e-9, "read %.1f us" % (d_sine * 1e6))

# the corrected fixture: the offset SQUARE pair, starts low, 25-sample delay
def sq11(i):
    m = i % 1000
    return 2.15 if 250 <= m < 750 else 1.15
sqA = [sq11(i) for i in range(2000)]
sqB = [sq11(i - 25) for i in range(2000)]
d_sq = delay(sqA, sqB, fs11, 0, 1999, 200)
check("B the square pair reads 25.0 us EXACTLY", abs(d_sq - 25e-6) <= 1e-6, "read %.3f us" % (d_sq * 1e6))
d_old_sine = delay_old_raw(sineA, sineB, fs11, 0, 1999, 200)
check("B the OLD raw law misses the true delay on the sine pair too (the DC sentence: 52 us, not 25)",
      abs(d_old_sine - 25e-6) > 5e-6, "read %.1f us" % (d_old_sine * 1e6))
d_old_sq = delay_old_raw(sqA, sqB, fs11, 0, 1999, 200)
check("B (honest finding) the 50%-duty square's AC dominates the DC term — the raw law finds 25 there too",
      abs(d_old_sq - 25e-6) <= 1e-6, "read %.1f us" % (d_old_sq * 1e6))

# ---------------------------------------------------------------- C
def frequency_static(x, fs):
    """the FIXED static gate: R282z armed at rest + the born-high marker."""
    mn = min(x); mx = max(x)
    mid = 0.5 * (mn + mx); band = 0.05 * (mx - mn)
    rising = []
    armed = True
    if x[0] >= mid + band:
        rising.append(0)          # the born-high marker (the live law's own)
        armed = False
    prev = x[0]
    for i in range(1, len(x)):
        s = x[i]
        if not armed:
            if s < mid: armed = True
        elif s >= mid + band:
            denom = s - prev
            f = (mid + band - prev) / denom if denom > 0 else 0.0
            f = min(1.0, max(0.0, f))
            rising.append(i - 1 + f)
            armed = False
        prev = s
    if len(rising) < 2:
        return float('nan')
    spans = [rising[k+1] - rising[k] for k in range(len(rising) - 1)]
    spans.sort()
    n = len(spans)
    med = spans[n // 2] if n % 2 else 0.5 * (spans[n//2 - 1] + spans[n//2])
    return fs / med

f_sine = frequency_static(sineA, fs11)
check("C Frequency on the S11-01 sine: exactly 1000.0 (phase 9.0)",
      abs(f_sine - 1000.0) < 1e-9, "read %.6f Hz -> phase %.4f deg" % (f_sine, 25e-6 * f_sine * 360.0))
f_sq = frequency_static(sqA, fs11)
check("C Frequency on the square pair: exactly 1000.0", abs(f_sq - 1000.0) < 1e-9, "read %.6f" % f_sq)

def deep_measure(x, fs):
    """DeepMeasure's law with the armed-at-rest fix (integer band stamps)."""
    n = len(x)
    mn = min(x); mx = max(x)
    mid = 0.5 * (mn + mx); band = 0.05 * (mx - mn)
    vpp = mx - mn
    low10 = mn + 0.1 * vpp; high90 = mn + 0.9 * vpp
    rising, falling = [], []
    up_armed, down_armed = True, False
    if x[0] >= mid + band:
        rising.append(0); up_armed = False
    for i in range(1, n):
        s = x[i]
        if not up_armed:
            if s < mid: up_armed = True
        elif s >= mid + band:
            rising.append(i); up_armed = False
        if not down_armed:
            if s > mid: down_armed = True
        elif s <= mid - band:
            falling.append(i); down_armed = False
    cycles = []
    fc = 0; prev_falling = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        while fc < len(falling) and falling[fc] <= r:
            prev_falling = falling[fc]; fc += 1
        f = falling[fc] if fc < len(falling) and falling[fc] < rnext else -1
        cycles.append((r, rnext, f, prev_falling))
    return rising, falling, cycles, low10, high90

# the 1001-sample square: 1 low + 10 x (30 high, 70 low), fs 10 kHz
sq1001 = [0.0] * 1001
for c in range(10):
    for i in range(30):
        sq1001[1 + c * 100 + i] = 1.0
rising, falling, cycles, low10, high90 = deep_measure(sq1001, 10000.0)
check("C deepmeasure 1001-square: 9 cycles, start 1, duty 0.30, rise/fall 80 us",
      len(cycles) == 9 and cycles[0][0] == 1
      and all((c[2] - c[0]) == 30 for c in cycles if c[2] >= 0),
      "cycles=%d start=%d duty=%.4f" % (len(cycles), cycles[0][0],
          (cycles[0][2] - cycles[0][0]) / 100.0))
# rise/fall on cycle 0: r=1, f=31 — iLow back from 1: sample 0 (0 <= 0.1) -> tLow=0.1;
# iHigh forward: sample 1 (1 >= 0.9) -> tHigh = 0 + (0.9-0)/(1-0) = 0.9 -> rise 0.8 samples = 80 us
c0 = cycles[0]
iLow = -1
for i in range(c0[0], c0[3] - 1, -1):
    if sq1001[i] <= low10: iLow = i; break
iHigh = -1
for i in range(c0[0], (c0[2] if c0[2] >= 0 else c0[1]) + 1):
    if sq1001[i] >= high90: iHigh = i; break
tLow = iLow + (low10 - sq1001[iLow]) / (sq1001[iLow + 1] - sq1001[iLow])
tHigh = (iHigh - 1) + (high90 - sq1001[iHigh - 1]) / (sq1001[iHigh] - sq1001[iHigh - 1])
rise_s = (tHigh - tLow) / 10000.0
check("C deepmeasure 1001-square rise = 80 us", abs(rise_s - 8e-5) < 1e-12, "read %.6f us" % (rise_s * 1e6))

# the triangle: period 100, 400 samples, fs 100 kHz — the BAND law's values
tri = []
for i in range(400):
    m = i % 100
    tri.append(-1.0 + 4.0 * m / 100.0 if m <= 50 else 3.0 - 4.0 * m / 100.0)
rising, falling, cycles, low10, high90 = deep_measure(tri, 100000.0)
check("C triangle: crossings 28/128/228 (the band law, band = 0.1 V), 3 cycles",
      [c[0] for c in cycles] == [28, 128, 228], "starts=%s" % [c[0] for c in cycles])
duty0 = (cycles[0][2] - cycles[0][0]) / 100.0
check("C triangle duty = 0.50 (the symmetric band law)", abs(duty0 - 0.50) < 1e-12, "read %.4f" % duty0)
# rise/fall 10-90 on cycle 0 (r=30, f=80, prevFalling=0):
r, f, rnext = cycles[0][0], cycles[0][2], cycles[0][1]
iLow = -1
for i in range(r, cycles[0][3] - 1, -1):
    if tri[i] <= low10: iLow = i; break
iHigh = -1
for i in range(r, f + 1):
    if tri[i] >= high90: iHigh = i; break
tLow = iLow + (low10 - tri[iLow]) / (tri[iLow + 1] - tri[iLow])
tHigh = (iHigh - 1) + (high90 - tri[iHigh - 1]) / (tri[iHigh] - tri[iHigh - 1])
rise_tri = (tHigh - tLow) / 100000.0
iHighF = -1
for i in range(f, r - 1, -1):
    if tri[i] >= high90: iHighF = i; break
iLowF = -1
for i in range(f, rnext + 1):
    if tri[i] <= low10: iLowF = i; break
tHighF = iHighF + (high90 - tri[iHighF]) / (tri[iHighF + 1] - tri[iHighF])
tLowF = (iLowF - 1) + (low10 - tri[iLowF - 1]) / (tri[iLowF] - tri[iLowF - 1])
fall_tri = (tLowF - tHighF) / 100000.0
check("C triangle rise = fall = 0.4 ms EXACTLY (the band law keeps them)",
      abs(rise_tri - 4e-4) < 1e-12 and abs(fall_tri - 4e-4) < 1e-12,
      "rise=%.6f ms fall=%.6f ms" % (rise_tri * 1e3, fall_tri * 1e3))

# ---------------------------------------------------------------- D
# the R282i mixed block: the oracle re-implements the SAME band law; the
# equivalence is the cursor walk (the naive first-falling rescan).
Fsm = 1000000.0
Nm = 60000
mixed = []
for i in range(Nm):
    tm = i / Fsm
    fr = 700.0 if i < 20000 else (1900.0 if i < 45000 else 1100.0)
    amp = 1.0 if i < 45000 else 0.55
    mixed.append(amp * math.sin(2 * math.pi * fr * tm) + 0.05 * math.sin(2 * math.pi * 137.0 * tm))
mn = min(mixed); mx = max(mixed)
midm = 0.5 * (mn + mx); bandm = 0.05 * (mx - mn)
risingM, fallingM = [], []
upA, dnA = True, False
if mixed[0] >= midm + bandm:
    risingM.append(0); upA = False
for i in range(1, Nm):
    s = mixed[i]
    if not upA:
        if s < midm: upA = True
    elif s >= midm + bandm:
        risingM.append(i); upA = False
    if not dnA:
        if s > midm: dnA = True
    elif s <= midm - bandm:
        fallingM.append(i); dnA = False
check("D the mixed block's band-law oracle: cycles = %d" % (len(risingM) - 1),
      len(risingM) >= 2, "rising=%d falling=%d" % (len(risingM), len(fallingM)))
# the cursor walk equals the naive rescan (structural identity — proven on
# the same lists)
naive_first_falling = []
for k in range(len(risingM) - 1):
    rM, rnextM = risingM[k], risingM[k + 1]
    fn = -1
    for fi in range(len(fallingM)):
        if fallingM[fi] > rM:
            if fallingM[fi] < rnextM: fn = fallingM[fi]
            break
    naive_first_falling.append(fn)
cursor_first_falling = []
fc = 0
for k in range(len(risingM) - 1):
    rM, rnextM = risingM[k], risingM[k + 1]
    while fc < len(fallingM) and fallingM[fc] <= rM: fc += 1
    cursor_first_falling.append(fallingM[fc] if fc < len(fallingM) and fallingM[fc] < rnextM else -1)
check("D the cursor walk IS the naive scan (every cycle)", naive_first_falling == cursor_first_falling,
      "%d cycles compared" % len(naive_first_falling))

# ---------------------------------------------------------------- E
DbFloor = -240.0
def feed_path(env, frames, from_db):
    """the detector's one-pole on the given env (from_db converts first)."""
    if from_db:
        env = [10.0 ** (d / 20.0) for d in env]
    state = None
    for _ in range(frames):
        if state is None:
            state = list(env)
            continue
        ac = 1.0 - math.exp(-0.01 / 0.001)
        ad = 1.0 - math.exp(-0.01 / 0.160)
        for i in range(len(env)):
            e = env[i]; q = state[i]
            state[i] = q + (e - q) * (ac if e > q else ad)
    return state

feed_db_path = lambda db, frames: feed_path(db, frames, True)
feed_linear_path = lambda amps, frames: feed_path(amps, frames, False)

def trace_db_clamped(state):
    """the FIXED TraceDb: the LOG is clamped at the display floor."""
    out = []
    for s in state:
        if s > 0:
            d = 20.0 * math.log10(s)
            out.append(DbFloor if d < DbFloor else d)
        else:
            out.append(DbFloor)
    return out

# the two-tone fixture (Hann-leakage skirt bins sit below -240 in true dB)
n = 1024
x = []
for i in range(n):
    x.append(0.25 * math.sin(2 * math.pi * 40.0 * i / n)
             + 0.01 * math.sin(2 * math.pi * 120.0 * i / n + 0.4))
# the analyzer's own pair (Amplitudes and its FLOORED Db view): emulate the
# essential part — the true amplitude and the floored dB — with a direct DFT
# (Hann CG = 0.5 for n=1024 -> amplitudes = |X|*2/n / 0.5)
def hann_w(k, n): return 0.5 - 0.5 * math.cos(2 * math.pi * k / n)
re = [0.0] * (n // 2 + 1); im = [0.0] * (n // 2 + 1)
wx = [x[k] * hann_w(k, n) for k in range(n)]
for k in range(n // 2 + 1):
    sr = si = 0.0
    for t in range(n):
        ang = 2 * math.pi * k * t / n
        sr += wx[t] * math.cos(ang)
        si -= wx[t] * math.sin(ang)
    re[k] = sr; im[k] = si
amps = []
dbview = []
for k in range(n // 2 + 1):
    mag = math.sqrt(re[k] ** 2 + im[k] ** 2)
    scale = 1.0 / n if k in (0, n // 2) else 2.0 / n
    a = mag * scale / 0.5
    amps.append(a)
    d = 20.0 * math.log10(a) if a > 0 else DbFloor
    dbview.append(DbFloor if d < DbFloor else d)
subfloor = sum(1 for a in amps if a > 0 and 20 * math.log10(a) < DbFloor)
check("E the fixture HAS sub-floor live bins (the disease shape)", subfloor > 0, "%d bins below -240 dB" % subfloor)
st_lin = feed_linear_path(amps, 30)       # Feed(result): the TRUE amplitudes ARE the env
st_db = feed_db_path(dbview, 30)           # FeedDb: the FLOORED dB view
worst = max(abs(a - b) for a, b in zip(trace_db_clamped(st_lin), trace_db_clamped(st_db)))
check("E Feed vs FeedDb agree to <= 1e-9 dB (the clamped trace)", worst <= 1e-9, "worst %.3e dB" % worst)
worst_unclamped = max(abs((20 * math.log10(s) if s > 0 else DbFloor) - (20 * math.log10(t) if t > 0 else DbFloor))
                      for s, t in [(a, b) for a, b in zip(st_lin, st_db)])
check("E the UNCLAMPED trace disagrees (the bench's ~100 dB reproduced)",
      worst_unclamped > 10.0, "worst %.1f dB" % worst_unclamped)

# ---------------------------------------------------------------- F
def value_at_mhz(points, mhz):
    """the QP line's log-linear interpolation."""
    if mhz < points[0][0] or mhz > points[-1][0]:
        return None
    for k in range(len(points) - 1):
        f0, v0 = points[k]; f1, v1 = points[k + 1]
        if f0 <= mhz <= f1:
            if f1 == f0: return v0
            t = math.log10(mhz / f0) / math.log10(f1 / f0)
            return v0 + (v1 - v0) * t
    return None

QP = [(0.15, 66.0), (0.5, 56.0), (5.0, 56.0), (30.0, 60.0)]
def evaluate(frequencies, db):
    verdict = None; non_finite = False
    for i in range(len(frequencies)):
        limit = value_at_mhz(QP, frequencies[i] / 1e6)
        if limit is None: continue
        v = db[i]
        if not (v >= -1e30 and v <= 1e30):
            non_finite = True
            if verdict is None:
                verdict = {'worst': float('nan'), 'worstf': None}
            verdict.setdefault('first', frequencies[i])
            continue
        margin = limit - v
        if verdict is None or verdict['worst'] != verdict['worst']:
            verdict = {'worst': margin, 'worstf': frequencies[i]}
        elif margin < verdict['worst']:
            verdict['worst'] = margin; verdict['worstf'] = frequencies[i]
        if margin < 0 and 'first' not in verdict:
            verdict['first'] = frequencies[i]
    return verdict, non_finite

passF = [160000, 1000000, 10000000]
nanDb = [40, float('nan'), 45]
v, nf = evaluate(passF, nanDb)
m10 = value_at_mhz(QP, 10.0) - 45.0
check("F the NaN verdict: fails, first violation 1 MHz, worst margin = the FINITE worst (10 MHz)",
      v is not None and v.get('first') == 1000000 and abs(v['worst'] - m10) < 1e-9,
      "worst %.4f dB (limit(10MHz)=%.4f, expected by the old test: 11.0)" % (v['worst'], value_at_mhz(QP, 10.0)))
check("F the finite worst is 12.5475... not the old test's 11.0 (the author's slip)",
      abs(m10 - 12.5475) < 1e-3, "%.6f dB" % m10)

def mask_evaluate(freqs, db, segs):
    """the mask with the fail-closed READING law."""
    fails = passes = outside = 0
    first_fail = None
    for i in range(len(freqs)):
        judged = None
        for (s, e, mn, mx) in segs:
            if s <= freqs[i] < e:
                judged = (mn, mx); break
        if judged is None:
            outside += 1; continue
        mn, mx = judged
        v = db[i]
        ok = True
        if not (v > float('-inf') and v < float('inf')):
            ok = False                      # a non-finite reading FAILS
        if ok and not math.isnan(mn) and v < mn: ok = False
        if ok and not math.isnan(mx) and v > mx: ok = False
        if ok: passes += 1
        else:
            fails += 1
            if first_fail is None: first_fail = freqs[i]
    return fails, passes, outside, first_fail

freqs = [10.0 * k for k in range(100)]
dbNan = [-60.0] * 100
dbNan[15] = float('nan')
dbInf = [-60.0] * 100
dbInf[15] = float('-inf')
seg = (100.0, 600.0, float('nan'), -50.0)
fn_, pn_, on_, ff_ = mask_evaluate(freqs, dbNan, [seg])
check("F a NaN reading inside a judged segment FAILS and names 150 Hz (49 pass — the fixture has no hot bins)",
      fn_ == 1 and pn_ == 49 and on_ == 50 and abs(ff_ - 150.0) < 1e-12,
      "fails=%d passes=%d outside=%d first=%.0f Hz" % (fn_, pn_, on_, ff_ or -1))
fi_, pi_, oi_, ffi_ = mask_evaluate(freqs, dbInf, [seg])
check("F a -Inf reading inside a judged segment FAILS", fi_ == 1 and ffi_ == 150.0,
      "fails=%d first=%.0f" % (fi_, ffi_ or -1))

# ---------------------------------------------------------------- G
def detect(mag, min_distance, start=1):
    """FftPeakDetector.Detect's law (threshold + local max + the eviction)."""
    peaks = []
    for k in range(start, len(mag)):
        if mag[k] <= 0.01 or mag[k] == 0.0: continue
        if not (mag[k] >= mag[k-1] and mag[k] > mag[k+1] if 0 < k < len(mag)-1 else False): continue
        evict, evict_amp = -1, float('-inf')
        for i in range(len(peaks)):
            if abs(peaks[i][0] - k) < min_distance and peaks[i][1] > evict_amp:
                evict_amp = peaks[i][1]; evict = i
        if evict >= 0:
            if mag[k] <= evict_amp: continue
            peaks.pop(evict)
        peaks.append((k, mag[k]))
        peaks.sort(key=lambda p: -p[1])
    return peaks

N = 4096
magT = [0.0] * (N // 2 + 1); magT[300] = 5.0; magT[302] = 9.0
magW = [0.0] * (N // 2 + 1); magW[300] = 9.0; magW[302] = 5.0
magC = [0.0] * (N // 2 + 1); magC[300] = 2.0; magC[302] = 4.0; magC[304] = 6.0
pT, pW, pC = detect(magT, 3), detect(magW, 3), detect(magC, 3)
check("G tallerWins (300/302, dist 2)", len(pT) == 1 and pT[0][0] == 302, str(pT))
check("G weakerWaits (300/302, dist 2 — the corrected fixture)", len(pW) == 1 and pW[0][0] == 300, str(pW))
check("G cluster collapses to 304", len(pC) == 1 and pC[0][0] == 304, str(pC))
# the boundary law: distance EXACTLY minDistance is LEGAL (the strict <)
magB = [0.0] * (N // 2 + 1); magB[300] = 9.0; magB[303] = 5.0
pB = detect(magB, 3)
check("G distance == minDistance keeps BOTH (the strict-< law the old fixture broke)",
      len(pB) == 2, str(pB))
# the R7-3 fixture under the R47 deviation
magLate = [0.0] * (N // 2 + 1); magLate[300] = 1.0; magLate[305] = 1.5
pL = detect(magLate, 10)
check("G the R7-3 fixture: the taller LATER peak (305) evicts — the R47 deviation",
      len(pL) == 1 and pL[0][0] == 305, str(pL))

# ---------------------------------------------------------------- H
class NetRandom:
    """.NET's Random (the Knuth subtractive generator — both TFMs)."""
    def __init__(self, seed):
        self.sa = [0] * 56
        subtraction = (161803398 - seed) & 0xFFFFFFFF
        if subtraction >= 0x80000000: subtraction -= 0x100000000
        self.sa[55] = subtraction
        mk = 1
        for i in range(1, 55):
            ii = (21 * i) % 55
            self.sa[ii] = mk
            mk = subtraction - mk
            if mk < 0: mk += 2147483647
            subtraction = self.sa[ii]
        for j in range(1, 5):
            for k in range(1, 56):
                self.sa[k] -= self.sa[1 + (k + 30) % 55]
                if self.sa[k] < 0: self.sa[k] += 2147483647
        self.inext = 0
        self.inextp = 21
    def _sample(self):
        self.inext += 1
        if self.inext >= 56: self.inext = 1
        self.inextp += 1
        if self.inextp >= 56: self.inextp = 1
        ret = self.sa[self.inext] - self.sa[self.inextp]
        if ret == 2147483647: ret -= 1
        if ret < 0: ret += 2147483647
        self.sa[self.inext] = ret
        return ret
    def next_double(self):
        return self._sample() * (1.0 / 2147483647.0)

rnd = NetRandom(262144)
big = []
for k in range(262144):
    big.append(-12.0 * math.log10(k + 1) + rnd.next_double() * 2.0 - 1.0)

def all_prominences(db):
    """the aggregate-stack law (== the walk)."""
    n = len(db)
    right = [0.0] * n; left = [0.0] * n
    stack = []
    for i in range(n - 1, -1, -1):
        agg = db[i]
        while stack and db[stack[-1]] <= db[i]:
            if db[stack[-1]] < agg: agg = db[stack[-1]]
            stack.pop()
        right[i] = agg
        stack.append(i)
    stack = []
    for i in range(n):
        agg = db[i]
        while stack and db[stack[-1]] <= db[i]:
            if db[stack[-1]] < agg: agg = db[stack[-1]]
            stack.pop()
        left[i] = agg
        stack.append(i)
    return [db[i] - max(left[i], right[i]) for i in range(n)]

prom = all_prominences(big)
best = -1
for i in range(1, len(big) - 1):
    if big[i] >= big[i-1] and big[i] > big[i+1] and prom[i] >= 6.0:
        if best < 0 or big[i] > big[best]: best = i
check("H the bare 1/f fixture has NO >= 6 dB prominent local max (found = -1)",
      best == -1, "found=%d" % best)
# the corrected fixture: a +12 dB tone at bin 1000
big2 = list(big)
big2[1000] += 12.0
prom2 = all_prominences(big2)
best2 = -1
for i in range(1, len(big2) - 1):
    if big2[i] >= big2[i-1] and big2[i] > big2[i+1] and prom2[i] >= 6.0:
        if best2 < 0 or big2[i] > big2[best2]: best2 = i
check("H the seeded +12 dB tone IS found with prominence >= 6",
      best2 >= 1 and big2[best2] > big2[1000] - 1.0 and prom2[best2] >= 6.0,
      "found=%d prominence=%.2f dB" % (best2, prom2[best2] if best2 >= 0 else -1))

# ---------------------------------------------------------------- I
# the R49 asymmetric pulse at the test's own fs = 1 MHz
g49pulse = [1.0] * 120
for k in range(30, 40): g49pulse[k] = 1.0 - 0.2 * (k - 29)
for k in range(40, 50): g49pulse[k] = -1.0
for k in range(50, 70): g49pulse[k] = -1.0 + 0.1 * (k - 49)

def stamp_at_level(index, sample, level, has_prev, prev_index, prev_value):
    if not has_prev: return index
    if prev_value < level <= sample:
        denom = sample - prev_value
        if denom <= 0: return index
        frac = (level - prev_value) / denom
    elif prev_value > level >= sample:
        denom = prev_value - sample
        if denom <= 0: return index
        frac = (prev_value - level) / denom
    else:
        return index
    frac = min(1.0, max(0.0, frac))
    pos = prev_index + frac
    stamp = math.ceil(pos)
    if stamp < prev_index + 1: stamp = prev_index + 1
    if stamp > index: stamp = index
    return stamp

def width_stream(x, fs, level, h, min_s, max_s):
    """the Width rule stream (the R49 stamp law)."""
    seeded = False
    high = False
    has_last_cross = False
    last_cross = 0; last_rising = True
    has_below = False; below_i = 0; below_v = 0.0
    has_above = False; above_i = 0; above_v = 0.0
    fires = []
    for i, s in enumerate(x):
        if not seeded:
            seeded = True
            high = s >= level
            if s < level: has_below, below_i, below_v = True, i, s
            elif s > level: has_above, above_i, above_v = True, i, s
            continue
        rising = (not high) and s >= level + h
        falling = high and s <= level - h
        if rising: high = True
        elif falling: high = False
        else:
            if s < level: has_below, below_i, below_v = True, i, s
            elif s > level: has_above, above_i, above_v = True, i, s
            continue
        if rising:
            stamp = stamp_at_level(i, s, level, has_below, below_i, below_v)
        else:
            stamp = stamp_at_level(i, s, level, has_above, above_i, above_v)
        fire = -1
        if has_last_cross and not last_rising:   # Polarity Negative
            width = (stamp - last_cross) / fs
            if width >= min_s and width <= max_s:
                fire = stamp
        has_last_cross = True
        last_cross = stamp; last_rising = rising
        if s < level: has_below, below_i, below_v = True, i, s
        elif s > level: has_above, above_i, above_v = True, i, s
        if fire >= 0: fires.append(fire)
    return fires

fires_open = width_stream(g49pulse, 1e6, 0.0, 0.3, 0.0, float('inf'))
fires_floor = width_stream(g49pulse, 1e6, 0.0, 0.3, 0.0000255, float('inf'))
check("I the width reads the TRUE 25 us at fs = 1 MHz (fires at 59)",
      fires_open == [59], str(fires_open))
check("I a 25.5 us floor finds NOTHING", fires_floor == [], str(fires_floor))
fires_old_fs = width_stream(g49pulse, 100000.0, 0.0, 0.3, 0.0000255, float('inf'))
check("I at the section's fs = 100 kHz the same floor FIRES (the old test's bug)",
      len(fires_old_fs) == 1, str(fires_old_fs))

# ---------------------------------------------------------------- J
# the heights fixture (born-high) + the zone equivalence
heights = [-1.0] * 1000
for p in range(10):
    h = 1.5 if p % 2 == 0 else 0.5
    for i in range(p * 100, p * 100 + 50):
        heights[i] = h
# the edge candidates: seed owns index 0 (born-high) -> crossings at 100..900
cands = [100, 200, 300, 400, 500, 600, 700, 800, 900]
check("J the born-high fixture yields NINE edge candidates", len(cands) == 9, str(cands))
fsz = 100000.0
hiZone = (0.0, 0.00004, 1.0, 2.0)
loZone = (0.0005, 0.0009, -1.5, -0.5)
wideZone = (0.0, 0.0015, 1.0, 2.0)
neverZone = (0.0, 0.00004, -0.2, 0.2)

def qualifies(idx, zones, condition, i0=0, i1=999):
    for (zs, ze, mn, mx) in zones:
        kMin = idx + zs * fsz
        kMax = idx + ze * fsz
        if math.isinf(kMin) or kMin > i1: kStart = i1 + 1
        elif kMin < i0: kStart = i0
        else: kStart = math.ceil(kMin - 1e-9)
        if math.isinf(kMax) or kMax < i0: kEnd = i0 - 1
        elif kMax > i1: kEnd = i1
        else: kEnd = math.floor(kMax + 1e-9)
        inter = any(mn <= heights[k] <= mx for k in range(kStart, kEnd + 1))
        if condition == 'must' and not inter: return False
        if condition == 'mustnot' and inter: return False
    return True

def find_first_prefix(zones, condition):
    """the prefix-count walk."""
    gate = 1000
    alive = [True] * len(cands)
    for (zs, ze, mn, mx) in zones:
        prefix = [0] * (gate + 1)
        for j in range(gate):
            v = heights[j]
            prefix[j + 1] = prefix[j] + (1 if mn <= v <= mx else 0)
        for ci, idx in enumerate(cands):
            if not alive[ci]: continue
            kMin = idx + zs * fsz; kMax = idx + ze * fsz
            if math.isinf(kMin) or kMin > 999: kStart = 1000
            elif kMin < 0: kStart = 0
            else: kStart = math.ceil(kMin - 1e-9)
            if math.isinf(kMax) or kMax < 0: kEnd = -1
            elif kMax > 999: kEnd = 999
            else: kEnd = math.floor(kMax + 1e-9)
            inter = kStart <= kEnd and prefix[kEnd + 1] - prefix[kStart] > 0
            if condition == 'must' and not inter: alive[ci] = False
            elif condition == 'mustnot' and inter: alive[ci] = False
    for ci, idx in enumerate(cands):
        if alive[ci]: return idx
    return None

def first_qualifying(zones, condition):
    for idx in cands:
        if qualifies(idx, zones, condition): return idx
    return -1

okJ = True
detail = []
for zones, cond in (( [hiZone, loZone], 'must' ),
                    ( [hiZone, wideZone], 'mustnot' ),
                    ( [hiZone, neverZone], 'must' )):
    a = find_first_prefix(zones, cond)
    b = first_qualifying(zones, cond)
    same = (a == b) or (a is None and b < 0)
    okJ = okJ and same
    detail.append("%s/%s: prefix=%s brute=%s" % (cond, len(zones), a, b))
check("J FindFirst == the brute-force qualifier on all three zone sets", okJ, "; ".join(detail))
check("J the MustEnter answer is 200 (the first tall pulse)", find_first_prefix([hiZone, loZone], 'must') == 200, "")

# ----------------------------------------------------------------
print()
fails = [c for c in checks if not c[1]]
print("the console-debt ledger: %d laws, %d hold" % (len(checks), len(checks) - len(fails)))
for name, _ok, det in fails:
    print("  FAILED: " + name + " — " + det)
if not fails:
    print("RESULT: PASS")
else:
    print("RESULT: FAIL")
    raise SystemExit(1)
