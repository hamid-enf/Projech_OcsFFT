#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — tools/verify_freq_round6.py
# ---------------------------------------------------------------------------
# R248-3 round 6: the metrology fix, verified bit-exactly BEFORE the C#
# change ships. The machine's round-5 console run failed the new noisy
# check with f = 50.9918423250648 for a true noisy 50 Hz. This script
# replicates the C# self-test bit for bit:
#   * System.Random(int) of .NET Framework (Knuth subtractive generator),
#   * SignalGenerator's Box-Muller polar noise (spare-value carry),
#   * RunningMeasurements' Schmitt crossing law (round 5),
# and proves the root cause + the fix:
#   * ROUND 5 (density (n-1)/span over the ring): 51 crossings over 49
#     true periods -> 50.99. The 1 s capture holds only 50 periods, so
#     the 64-crossing ring never fills and the startup stowaway (crossing
#     #1 at sample 3 — a noise spike through the still-tiny band) is
#     never evicted.
#   * ROUND 6 (median interval between the ring's crossings): the same
#     stream reads 50.01; a 12-seed sweep stays within 0.02 Hz; the
#     clean families (sine/square/DC/triangle/sawtooth) read exact; the
#     chunk-invariance law holds by construction (the median is a pure
#     function of the ring).
# Pure stdlib, deterministic, no dependencies (the house rule).
# =====================================================================

import math

MBIG = 2147483647  # Int32.MaxValue


class NetRandom(object):
    """Exact port of .NET Framework System.Random(int seed)."""

    def __init__(self, seed):
        MSEED = 161803398
        self.sa = [0] * 56
        subtraction = 2147483647 if seed == -2147483648 else abs(seed)
        mj = MSEED - subtraction
        self.sa[55] = mj
        mk = 1
        for i in range(1, 55):
            ii = (21 * i) % 55
            self.sa[ii] = mk
            mk = mj - mk
            if mk < 0:
                mk += MBIG
            mj = self.sa[ii]
        for _k in range(1, 5):
            for i in range(1, 56):
                self.sa[i] -= self.sa[1 + (i + 30) % 55]
                if self.sa[i] < 0:
                    self.sa[i] += MBIG
        self.inext = 0
        self.inextp = 21

    def _internal(self):
        # C#: if (++locINext >= 56) locINext = 1; (same for inextp)
        self.inext += 1
        if self.inext >= 56:
            self.inext = 1
        self.inextp += 1
        if self.inextp >= 56:
            self.inextp = 1
        ret = self.sa[self.inext] - self.sa[self.inextp]
        if ret == MBIG:
            ret -= 1
        if ret < 0:
            ret += MBIG
        self.sa[self.inext] = ret
        return ret

    def next_double(self):
        return self._internal() * (1.0 / MBIG)


class Gaussian(object):
    """SignalGenerator.NextGaussian: Box-Muller polar, spare carried."""

    def __init__(self, rng):
        self.rng = rng
        self.pending = False
        self.spare = 0.0

    def next(self):
        if self.pending:
            self.pending = False
            return self.spare
        while True:
            u1 = 2.0 * self.rng.next_double() - 1.0
            u2 = 2.0 * self.rng.next_double() - 1.0
            s = u1 * u1 + u2 * u2
            if 0 < s < 1:
                break
        factor = math.sqrt(-2.0 * math.log(s) / s)
        self.spare = u2 * factor
        self.pending = True
        return u1 * factor


def noisy_50hz(n, fs, noise_rms, seed):
    """SignalGenerator(fs, [Tone(50, 1.0, 0)], noise, 0, seed).Generate(n)."""
    rng = NetRandom(seed)
    g = Gaussian(rng)
    two_pi_f = 2.0 * math.pi * 50.0
    out = []
    for i in range(n):
        t = i / fs
        v = math.sin(two_pi_f * t)  # + PhaseDeg 0 * PI / 180
        v += g.next() * noise_rms
        out.append(v)
    return out


def pwm(fs, f, duty, n):
    """PwmGenerator: 0/1 train, frac = (i*f/fs) mod 1 < duty."""
    return [1.0 if ((i * f / fs) - math.floor(i * f / fs)) < duty else 0.0
            for i in range(n)]


class RunningMeasurements(object):
    """RunningMeasurements port. estimator: 'density' (round 5) or
    'median' (round 6). The crossing detection is IDENTICAL in both."""

    RING = 64

    def __init__(self, estimator):
        self.estimator = estimator
        self.reset()

    def reset(self):
        self.count = 0
        self.mn = 0.0
        self.mx = 0.0
        self.s = 0.0
        self.ss = 0.0
        self.above = 0
        self.above_band = False
        self.prev = 0.0
        self.prev2 = 0.0
        self.has1 = False
        self.has2 = False
        self.max_rev = 0.0
        self.cross = [0] * self.RING
        self.ncross = 0
        self.head = 0

    def add(self, samples):
        for x in samples:
            self._add(x)

    def _add(self, x):
        if self.count == 0:
            self.mn = x
            self.mx = x
        else:
            if x < self.mn:
                self.mn = x
            if x > self.mx:
                self.mx = x
        self.s += x
        self.ss += x * x
        self.count += 1
        mid = 0.5 * (self.mn + self.mx)
        if x >= mid:
            self.above += 1
        if self.has1:
            if self.has2:
                step_in = abs(x - self.prev)
                step_out = abs(self.prev - self.prev2)
                rev = step_in if step_in < step_out else step_out
                if rev > self.max_rev:
                    self.max_rev = rev
            self.prev2 = self.prev
            self.has2 = True
        self.prev = x
        self.has1 = True
        if self.mx > self.mn:
            band = 0.05 * (self.mx - self.mn)
            if 2.0 * self.max_rev > band:
                band = 2.0 * self.max_rev
            if (not self.above_band) and x >= mid + band:
                self.above_band = True
                self.cross[self.head] = self.count - 1
                self.head = (self.head + 1) % self.RING
                if self.ncross < self.RING:
                    self.ncross += 1
            elif self.above_band and x < mid - band:
                self.above_band = False

    def frequency_hz(self, fs):
        """Mirrors the C# FrequencyHz for the chosen estimator."""
        if self.ncross < 2:
            return 0.0
        if self.estimator == "density":
            # round 5: (n-1) * fs / (newest - oldest)
            newest = self.cross[(self.head - 1 + self.RING) % self.RING]
            oldest = self.cross[(self.head - self.ncross + self.RING) % self.RING]
            if newest <= oldest:
                return 0.0
            return (self.ncross - 1) * fs / float(newest - oldest)
        # round 6: median interval, walked exactly like the C# loop
        intervals = self.ncross - 1
        spans = []
        oldest = (self.head - self.ncross + self.RING) % self.RING
        for k in range(intervals):
            before = self.cross[(oldest + k) % self.RING]
            after = self.cross[(oldest + k + 1) % self.RING]
            spans.append(after - before)
        spans.sort()
        if intervals % 2 == 1:
            median = float(spans[intervals // 2])
        else:
            median = 0.5 * (spans[intervals // 2 - 1] + spans[intervals // 2])
        return fs / median

    def crossings_oldest_first(self):
        out = []
        for k in range(self.ncross):
            out.append(self.cross[(self.head - self.ncross + k) % self.RING])
        return out


def main():
    ok = True

    # ---- 1. bit-exact replication of the machine's failing run ---------
    samples = noisy_50hz(1000000, 1000000.0, 0.015, 1)
    cur = RunningMeasurements("density")
    cur.add(samples)
    f_fail = cur.frequency_hz(1000000.0)
    print("round-5 law on the failing stream : %.13f" % f_fail)
    print("machine's failing check reported  : 50.9918423250648")
    # The machine's value arrived as .NET's 15-significant-digit ToString;
    # compare the same rendering (the underlying doubles agree to the
    # double-precision ulp: 50000000/980549 exactly).
    if "%.13f" % f_fail != "50.9918423250648":
        print("  !! replication mismatch — do not trust the rest")
        ok = False

    xs = cur.crossings_oldest_first()
    per = [xs[i + 1] - xs[i] for i in range(len(xs) - 1)]
    print("forensics: %d crossings in the ring; first at sample %d, "
          "second at %d; span = %d samples = %.2f true periods"
          % (cur.ncross, xs[0], xs[1], xs[-1] - xs[0], (xs[-1] - xs[0]) / 20000.0))
    print("           outlier intervals (|p-20000|>400): %s"
          % [(i, p) for i, p in enumerate(per) if abs(p - 20000) > 400])

    fix = RunningMeasurements("median")
    fix.add(samples)
    f_fix = fix.frequency_hz(1000000.0)
    print("round-6 median on the SAME stream : %.6f  (gate in the C# test: 0.1)"
          % f_fix)
    if abs(f_fix - 50.0) > 0.1:
        ok = False

    # ---- 2. seed sweep: the gate must hold with margin ------------------
    print()
    print("12-seed sweep (1 MS/s, noise 0.015, 1 s captures):")
    worst = 0.0
    for seed in range(1, 13):
        s = noisy_50hz(1000000, 1000000.0, 0.015, seed)
        d = RunningMeasurements("density"); d.add(s)
        m = RunningMeasurements("median"); m.add(s)
        worst = max(worst, abs(m.frequency_hz(1000000.0) - 50.0))
        print("  seed %2d: density %8.3f   median %8.4f   crossings %d"
              % (seed, d.frequency_hz(1000000.0), m.frequency_hz(1000000.0), d.ncross))
    print("worst |median - 50| over the sweep: %.4f Hz" % worst)
    if worst > 0.1:
        ok = False

    # ---- 3. clean families read exact; DC refuses -----------------------
    print()
    fs = 100000.0
    sine = [math.sin(2.0 * math.pi * 1000.0 * (i / fs)) for i in range(100000)]
    m = RunningMeasurements("median"); m.add(sine)
    print("clean sine 1 kHz @100 kS/s   : %.6f (want 1000)" % m.frequency_hz(fs))
    ok = ok and m.frequency_hz(fs) == 1000.0

    sq = pwm(100000, 1000, 0.25, 100000)
    m = RunningMeasurements("median"); m.add(sq)
    print("square 1 kHz duty .25 @100 kS/s: %.6f (want 1000)" % m.frequency_hz(fs))
    ok = ok and m.frequency_hz(fs) == 1000.0

    m = RunningMeasurements("median"); m.add([2.5] * 1000)
    print("DC 2.5 V                    : %.6f (want 0)" % m.frequency_hz(1000.0))
    ok = ok and m.frequency_hz(1000.0) == 0.0

    tri = []
    saw = []
    for i in range(100000):
        frac = (i / fs * 1000.0) - math.floor(i / fs * 1000.0)
        tri.append(frac * 4.0 - 1.0 if frac < 0.5 else 3.0 - frac * 4.0)
        saw.append(frac * 2.0 - 1.0)
    m = RunningMeasurements("median"); m.add(tri)
    print("triangle 1 kHz              : %.6f (want 1000)" % m.frequency_hz(fs))
    ok = ok and m.frequency_hz(fs) == 1000.0
    m = RunningMeasurements("median"); m.add(saw)
    print("sawtooth 1 kHz              : %.6f (want 1000)" % m.frequency_hz(fs))
    ok = ok and m.frequency_hz(fs) == 1000.0

    # ---- 4. the live wiring: 200 kS/s, long run (ring wraps) ------------
    print()
    for seed in (1, 2, 3):
        s = noisy_50hz(400000, 200000.0, 0.015, seed)
        m = RunningMeasurements("median"); m.add(s)
        print("live wiring 200 kS/s, 2 s, seed %d: median %.4f (want 50)"
              % (seed, m.frequency_hz(200000.0)))
        ok = ok and abs(m.frequency_hz(200000.0) - 50.0) <= 0.1

    # ---- 5. chunk invariance (exact equality) ---------------------------
    print()
    rng = NetRandom(7)
    g = Gaussian(rng)
    multi = []
    for i in range(50000):
        t = i / 48000.0
        v = 0.7 * math.sin(2.0 * math.pi * 1000.0 * t)
        frac = (t * 2500.0) - math.floor(t * 2500.0)
        v += 0.3 * (1.0 if frac < 0.3 else -1.0)
        v += g.next() * 0.01
        multi.append(v + 0.1)
    whole = RunningMeasurements("median"); whole.add(multi)
    pieced = RunningMeasurements("median")
    off = 0
    for size in (1, 7, 113, 2048, 3, 999, 46829):
        pieced.add(multi[off:off + size])
        off += size
    same = (whole.frequency_hz(48000.0) == pieced.frequency_hz(48000.0)
            and whole.count == pieced.count)
    print("chunk invariance (median)   : %s  (%.13f vs %.13f)"
          % (same, whole.frequency_hz(48000.0), pieced.frequency_hz(48000.0)))
    ok = ok and same

    print()
    print("RESULT: %s" % ("ALL VERIFICATIONS PASS" if ok else "FAILURE — do not ship"))
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
