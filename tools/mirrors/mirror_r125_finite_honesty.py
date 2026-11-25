# R125 mirror -- the finite-honesty round (AUDIT V3: A-01, A-02, A-05, A-10, A-11, A-16)
# Pure-Python models of the OLD and NEW laws; every rule must hold before the
# C# moves. The codified house law (R19): a non-finite sample is SKIPPED,
# never fed to state, never counted; an output that must exist carries NaN
# (the honest gap), never a plausible number.
import math

NAN = float("nan")
INF = float("inf")
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def finite(v):
    return not (math.isnan(v) or math.isinf(v))


# ---------------------------------------------------------------- A-01/A-02
class EnvOld:
    """StreamEnvelope as-is: sliding min/max over the last n pushed FINITE
    samples, emitted per input pair, odd tail carried across chunks."""

    def __init__(self, n):
        self.n = n
        self.win = []            # (idx, val) finite history
        self.pushed = 0
        self.carry = None
        self.stale_min = 0.0     # _minVal[_minHead] default
        self.stale_max = 0.0

    def push(self, v):
        if not finite(v):
            return
        self.win.append((self.pushed, v))
        self.pushed += 1

    def process(self, chunk):
        extra = 1 if self.carry is not None else 0
        pairs = (extra + len(chunk)) // 2
        out = []
        for k in range(pairs):
            a = self.carry if (k == 0 and extra) else chunk[2 * k - extra]
            b = chunk[2 * k + 1 - extra]
            self.push(a); self.push(b)
            live = [v for (i, v) in self.win if i >= self.pushed - self.n]
            mn = min(live) if live else self.stale_min
            mx = max(live) if live else self.stale_max
            if live:
                self.stale_min, self.stale_max = mn, mx
            out += [mn, mx]
        consumed = 2 * pairs - extra
        if len(chunk) - consumed == 1:
            self.carry = chunk[len(chunk) - 1]     # <-- A-01: len==0 -> chunk[-1]
        else:
            self.carry = None
        return out


class EnvNew(EnvOld):
    def process(self, chunk):
        if len(chunk) == 0:
            return chunk                            # A-01 guard: state untouched
        extra = 1 if self.carry is not None else 0
        pairs = (extra + len(chunk)) // 2
        out = []
        for k in range(pairs):
            a = self.carry if (k == 0 and extra) else chunk[2 * k - extra]
            b = chunk[2 * k + 1 - extra]
            self.push(a); self.push(b)
            live = [v for (i, v) in self.win if i >= self.pushed - self.n]
            out += [min(live) if live else NAN,      # A-02: honest gap
                    max(live) if live else NAN]
        consumed = 2 * pairs - extra
        self.carry = chunk[len(chunk) - 1] if len(chunk) - consumed == 1 else None
        return out


# A-01 reproduction: odd chunk (carry set), then EMPTY chunk
e = EnvOld(8)
e.process([1.0, 2.0, 3.0])
try:
    e.process([])
    check("A-01 old crashes on carry+empty", False, "no exception raised")
except IndexError:
    check("A-01 old crashes on carry+empty (chunk[-1])", True)

e = EnvNew(8)
e.process([1.0, 2.0, 3.0])
ok_empty = e.process([]) == []
nxt = e.process([4.0])           # pairs with the carried 3.0 -> one pair out
check("A-01 new: empty is a no-op, carry survives and pairs next call",
      ok_empty and nxt == [1.0, 4.0], "nxt=%s" % nxt)

# A-02: all-NaN input on a fresh envelope
o_old = EnvOld(8).process([NAN, NAN, NAN, NAN])
o_new = EnvNew(8).process([NAN, NAN, NAN, NAN])
check("A-02 old fabricates 0.0 (or stale) for an all-NaN window",
      o_old == [0.0, 0.0, 0.0, 0.0], "old=%s" % o_old)
check("A-02 new emits NaN (the honest gap)",
      all(math.isnan(v) for v in o_new), "new=%s" % o_new)
# finite behavior unchanged
src = [math.sin(i * 0.1) * 2 for i in range(200)]
check("A-02 new == old on all-finite input",
      EnvNew(16).process(src[:]) == EnvOld(16).process(src[:]))

# --------------------------------------------------------------------- A-05
def chan_old(xs, a=0.99):
    y, px, out = 0.0, 0.0, []
    for v in xs:
        y = a * (y + v - px); px = v
        out.append(y)
    return out


def chan_new(xs, a=0.99):
    y, px, out = 0.0, 0.0, []
    for v in xs:
        if not finite(v):
            out.append(NAN)      # skipped: state untouched
            continue
        y = a * (y + v - px); px = v
        out.append(y)
    return out


xs = [1.0] * 50 + [NAN] + [1.0] * 50
o_old, o_new = chan_old(xs), chan_new(xs)
check("A-05 old: one NaN poisons the AC capacitor forever",
      all(math.isnan(v) for v in o_old[50:]))
check("A-05 new: NaN out at the bad sample, state evolves as if it never arrived",
      math.isnan(o_new[50]) and all(finite(v) for v in o_new[51:])
      and o_new[51:] == chan_new([1.0] * 100)[50:], "tail=%g" % o_new[-1])
check("A-05 new == old on all-finite input",
      chan_new([1.0] * 20) == chan_old([1.0] * 20))

# --------------------------------------------------------------------- A-10
i32 = lambda v: ((v + 2**31) % 2**32) - 2**31
check("A-10: int32 hist*32 wraps negative above ~67M (wrong branch)",
      i32(67_108_864 * 32) < 0 and (67_108_864 * 32) > 0)

# --------------------------------------------------------------------- A-11
def stats_old(x):
    s = sum(x)
    return s / len(x), len(x)


def stats_new(x):
    f = [v for v in x if finite(v)]
    return (sum(f) / len(f), len(f)) if f else (NAN, 0)


m_old, c_old = stats_old([1.0, NAN, 3.0, 5.0])
m_new, c_new = stats_new([1.0, NAN, 3.0, 5.0])
check("A-11 Statistics: old mean NaN + count lies; new counts finite only",
      math.isnan(m_old) and c_old == 4 and m_new == 3.0 and c_new == 3)
check("A-11 Statistics all-NaN gate: NaN mean, count 0",
      stats_new([NAN, NAN]) == (stats_new([NAN, NAN])[0], 0)
      and math.isnan(stats_new([NAN, NAN])[0]))

def median_old(x):   # .NET Array.Sort puts NaN before everything
    s = sorted(x, key=lambda v: (0, 0) if math.isnan(v) else (1, v))
    n = len(s)
    return s[n // 2] if n % 2 else 0.5 * (s[n // 2 - 1] + s[n // 2])


def median_new(x):
    s = sorted(v for v in x if finite(v))
    if not s:
        return NAN
    n = len(s)
    return s[n // 2] if n % 2 else 0.5 * (s[n // 2 - 1] + s[n // 2])


check("A-11 Median: old biased by the sunk NaN, new is the finite median",
      median_old([1.0, NAN, 3.0]) == 1.0 and median_new([1.0, NAN, 3.0]) == 2.0
      and math.isnan(median_new([NAN])))

# --------------------------------------------------------------------- A-16
class WelfordOld:
    def __init__(self):
        self.n, self.mean, self.m2 = 0, 0.0, 0.0

    def add(self, v):
        self.n += 1
        d = v - self.mean
        self.mean += d / self.n
        self.m2 += d * (v - self.mean)


class WelfordNew(WelfordOld):
    def add(self, v):
        if not finite(v):
            return
        super().add(v)


w1, w2 = WelfordOld(), WelfordNew()
for v in [1.0, 2.0, NAN, 3.0]:
    w1.add(v); w2.add(v)
check("A-16 AcquisitionStats: old poisoned forever, new skips non-finite",
      math.isnan(w1.mean) and w2.n == 3 and w2.mean == 2.0)

def hist_new(values, bins):
    f = [v for v in values if finite(v)]
    if not f:
        return None
    lo, hi = min(f), max(f)
    counts = [0] * bins
    if hi <= lo:
        counts[0] = len(f)
        return counts
    for v in f:
        b = int((v - lo) / (hi - lo) * bins)
        counts[min(bins - 1, max(0, b))] += 1
    return counts


check("A-16 Histogram1D: NaN never lands in bin 0; all-NaN -> null",
      hist_new([0.0, 10.0, NAN, NAN], 2) == [1, 1]
      and hist_new([NAN, INF], 4) is None
      and hist_new([5.0, 5.0, NAN], 3) == [2, 0, 0])

print()
print("R125 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
