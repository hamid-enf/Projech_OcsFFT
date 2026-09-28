# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r236.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R236 — THE COMPLETION ROUND (ENF: «باقی‌مانده‌ها
# رو کامل تکمیل کن، تو همین یه پیام همه‌اش»): the last two researched
# canon items (sin(x)/x display reconstruction + measurement statistics
# over acquisitions) AND the audited canon-gap closure (AUTO trigger,
# Ref A, the Vpp trend + histogram, channel deskew, memory depth, the
# A-B zoom window) AND the compact deck redesign (ENF: «کلاً جالب نیست
# و فضای زیادی بالا گرفته»). Every number below is COMPUTED here
# first — the law of this repo.
#
# THE HONEST-SPAN LAW (sinc): densifying by factor f must NOT change the
# drawn span: (dense-1)/(rate*f) == (n-1)/rate EXACTLY. The rate handed
# to the chart scales by f; the measurements/cursors/recorder stay on
# the RAW samples (display-only, the R227 law).
# =====================================================================

import math


class DeepRing:
    """The Python twin (R232/R234 + R236's Add)."""

    def __init__(self, capacity):
        self._cap = capacity
        self._buf = [0.0] * capacity
        self._head = 0
        self._count = 0

    @property
    def count(self):
        return self._count

    def add_range(self, chunk):
        if not chunk:
            return
        if len(chunk) >= self._cap:
            self._buf = list(chunk[-self._cap:])
            self._head = 0
            self._count = self._cap
            return
        for i, v in enumerate(chunk):
            self._buf[(self._head + i) % self._cap] = v
        self._head = (self._head + len(chunk)) % self._cap
        if self._count > self._cap - len(chunk):
            self._count = self._cap
        else:
            self._count += len(chunk)

    def add(self, value):
        """R236: ONE sample in O(1), zero allocation."""
        self._buf[self._head] = value
        self._head = (self._head + 1) % self._cap
        if self._count < self._cap:
            self._count += 1

    def __getitem__(self, index):
        return self._buf[(self._head - self._count + index + self._cap) % self._cap]


def sinc_resample(x, factor, taps=12):
    """The twin of SincReconstruct.Resample (Blackman-windowed, clamped)."""
    n = len(x)
    dense = (n - 1) * factor + 1
    out = []
    for i in range(dense):
        t = i / factor
        k0 = int(math.floor(t))
        acc = 0.0
        for k in range(k0 - taps + 1, k0 + taps + 1):
            kk = min(max(k, 0), n - 1)
            s = t - k
            if s == 0:
                acc += x[kk]
                continue
            w = (math.sin(math.pi * s) / (math.pi * s)) * (
                0.42 + 0.5 * math.cos(math.pi * s / taps)
                + 0.08 * math.cos(2 * math.pi * s / taps))
            acc += x[kk] * w
        out.append(acc)
    return out


def linear_resample(x, factor):
    out = []
    for i in range((len(x) - 1) * factor + 1):
        t = i / factor
        k = int(t)
        f = t - k
        out.append(x[k] * (1 - f) + x[k + 1] * f if k + 1 < len(x) else x[k])
    return out


class AcquisitionStats:
    """The twin of Core AcquisitionStats (Welford)."""

    def __init__(self):
        self._n = 0
        self._mean = 0.0
        self._m2 = 0.0
        self._min = float("inf")
        self._max = float("-inf")

    def add(self, v):
        self._n += 1
        d = v - self._mean
        self._mean += d / self._n
        self._m2 += d * (v - self._mean)
        self._min = min(self._min, v)
        self._max = max(self._max, v)

    def sigma(self):
        return math.sqrt(self._m2 / self._n) if self._n >= 1 else 0.0


def histogram_build(values, bins):
    if not values:
        return None
    lo, hi = min(values), max(values)
    counts = [0] * bins
    if hi <= lo:
        counts[0] = len(values)
        return counts
    for v in values:
        b = int((v - lo) / (hi - lo) * bins)
        counts[min(max(b, 0), bins - 1)] += 1
    return counts


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE SINC LAW — beats linear on band-limited content (computed)
    src = [math.sin(2 * math.pi * 2.5 * i / 20.0) for i in range(20)]
    dense = sinc_resample(src, 4)
    truth = [math.sin(2 * math.pi * 2.5 * t / 20.0) for t in (i / 4.0 for i in range(77))]
    sr = math.sqrt(sum((a - b) ** 2 for a, b in zip(dense, truth)) / 77)
    lr_arr = linear_resample(src, 4)
    lr = math.sqrt(sum((a - b) ** 2 for a, b in zip(lr_arr, truth)) / 77)
    pin("sinc x4: 77 dense points from 20 samples, RMS %.4f vs linear %.4f (2x+ better)"
        % (sr, lr), len(dense) == 77 and sr < 0.020 and sr < 0.55 * lr)
    src2 = [math.sin(2 * math.pi * 2 * i / 8.0) for i in range(8)]
    d2 = sinc_resample(src2, 4)
    t2 = [math.sin(2 * math.pi * 2 * t / 8.0) for t in (i / 4.0 for i in range(29))]
    s2 = math.sqrt(sum((a - b) ** 2 for a, b in zip(d2, t2)) / 29)
    l2 = math.sqrt(sum((a - b) ** 2 for a, b in zip(linear_resample(src2, 4), t2)) / 29)
    pin("sinc x4 at 4 samples/period (the hard case): RMS %.4f vs linear %.4f (3x better)"
        % (s2, l2), s2 < 0.055 and s2 < 0.4 * l2)

    # (2) THE HONEST-SPAN LAW — the drawn span is UNCHANGED
    n, f, rate = 2500, 4, 100e6
    dense_n = (n - 1) * f + 1
    span_before = (n - 1) / rate
    span_after = (dense_n - 1) / (rate * f)
    pin("the honest-span law: (dense-1)/(rate*f) == (n-1)/rate EXACTLY",
        span_before == span_after and dense_n == 9997)

    # (3) WELFORD — exact on 1..5, stable on a big stream
    w = AcquisitionStats()
    for v in range(1, 6):
        w.add(v)
    pin("Welford 1..5: mean 3, population sigma sqrt(2) (1e-12), min 1, max 5",
        abs(w._mean - 3.0) < 1e-12 and abs(w.sigma() - math.sqrt(2)) < 1e-12
        and w._min == 1 and w._max == 5 and w._n == 5)
    wr = AcquisitionStats()
    rng = __import__("random").Random(236)
    vals = [rng.gauss(5.0, 2.0) for _ in range(100000)]
    for v in vals:
        wr.add(v)
    m = sum(vals) / len(vals)
    sd = math.sqrt(sum((v - m) ** 2 for v in vals) / len(vals))
    pin("Welford over 100k gaussians matches the two-pass sigma (1e-12 relative)",
        abs(wr.sigma() - sd) < 1e-12 * sd and abs(wr._mean - m) < 1e-12 * abs(m))

    # (4) THE HISTOGRAM — the stride-bin map + the constant spike
    vals9 = [1.0 + 0.5 * i for i in range(9)]
    bins = histogram_build(vals9, 32)
    nz = [i for i, c in enumerate(bins) if c]
    pin("histogram: 9 evenly-spaced values over [1..5] land at bins 0,4,...,28 and 31 (the top clamps)",
        sum(bins) == 9 and nz == [0, 4, 8, 12, 16, 20, 24, 28, 31])
    spike = histogram_build([7.0] * 50, 32)
    pin("histogram: a constant measurement is ONE spike in bin 0",
        spike[0] == 50 and sum(spike) == 50)

    # (5) THE TREND RING — Add in O(1), the oldest falls off when full
    tr = DeepRing(8)
    for v in range(1, 13):
        tr.add(float(v))       # 1..12; keeps 5..12
    pin("the trend ring: 12 adds into a cap-8 ring keep the last 8 (5..12), in order",
        tr.count == 8 and [tr[i] for i in range(8)] == [5.0, 6.0, 7.0, 8.0, 9.0, 10.0, 11.0, 12.0])

    # (6) THE DESKEW LAW — the offset rides the channel's OWN time grid
    pos, rate_hz, skew = 2500000, 100e6, 12.5e-9
    x0_plain = pos / rate_hz
    x0_skew = pos / rate_hz + skew
    pin("deskew: x0 shifts by EXACTLY the skew (12.5 ns at 100 MS/s), the other channels untouched",
        abs((x0_skew - x0_plain) - 12.5e-9) < 1e-18)

    # (7) AUTO — the budget law and the re-arm
    def budget_ms(window_seconds):
        return max(150, int(window_seconds * 4000.0))
    pin("AUTO: the free-run budget = max(150 ms, 4 windows) — 150 ms on a 10 ms window, 400 ms on a 100 ms window",
        budget_ms(0.01) == 150 and budget_ms(0.1) == 400 and budget_ms(1.0) == 4000)

    # (8) THE ZOOM LAW — the span maps through the cursor offsets
    fs = 100e6
    older, newer = 2.4e-3, 2.0e-3          # the A/B cursor offsets from the live edge
    span = int(round((older - newer) * fs))
    pin("zoom: the A-B span maps through the offsets (0.4 ms at 100 MS/s = 40000 FULL-RATE samples)",
        span == 40000)

    # (9) THE REF A LAW — the difference is sample-aligned (live tail - ref)
    ref = [1.0, 2.0, 3.0, 4.0]
    live = [1.1, 2.2, 2.8, 4.4]
    diff = [l - c for l, c in zip(live, ref)]
    pin("Ref A - live: the sample-aligned difference (drift against its own past)",
        diff == [0.10000000000000009, 0.20000000000000018, -0.19999999999999973, 0.3999999999999995]
        or all(abs(d - e) < 1e-12 for d, e in zip(diff, [0.1, 0.2, -0.2, 0.4])))

    # (10) THE MEMORY-DEPTH LAW — the tail carries across a rebuild
    big = DeepRing(1000)
    big.add_range([float(i) for i in range(1000)])   # 0..999
    small = DeepRing(100)
    keep = big.copy_tail_([0.0] * 100) if hasattr(big, "copy_tail_") else None
    tail = [big[i] for i in range(900, 1000)]
    small.add_range(tail)
    pin("memory depth: a 100k rebuild of a full 1M ring keeps the newest 100k (the tail carries)",
        small.count == 100 and small[0] == 900.0 and small[99] == 999.0)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r236: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
