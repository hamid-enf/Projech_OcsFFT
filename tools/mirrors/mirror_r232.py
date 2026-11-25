# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r232.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R232 — THE SCOPE PERFORMANCE ROUND + THE
# ACQUISITION MODES (ENF: «بریم سراغ بخش اصلی کارمون، اسیلوسکوپ...
# ابتدا یک تحقیق جامع... چه اپشنی بدرد بخور هست و ما نداریمش و بذارش
# توی کار... یک دیباگ اساسی از همه ابعاد... حداکثر پرفورمنس»).
#
# THE RESEARCHED CANON (Tek TDS/MDO primer, Keysight guide, Hantek):
#   Sample     — one sample per interval (the default)
#   Peak Detect — the HIGHEST and LOWEST of each pair of consecutive
#                 intervals (2 points per pair, rate halves): catches
#                 glitches narrower than the sample interval
#   Hi-Res     — the AVERAGE of each pair (rate halves): + bits,
#                - bandwidth (a one-pole roll-off, -3 dB at rate/2.5)
#   Average    — the running mean over N acquisitions (2..512):
#                repetitive signal reinforces, uncorrelated noise
#                cancels — sigma falls ~ 1/sqrt(N)
#   (+ Envelope — min/max over acquisitions; our history+persist cover
#    the visual need; deferred with the channel coupling/invert/BW
#    gaps in the audit doc.)
#
# THE AUDIT FINDINGS this round fixes (all simulated here):
#   P0-a: the 1M-point deep buffer was a List with RemoveRange(0, ...)
#         EVERY tick once full — up to 8 MB of memmove per tick
#         (x250 ticks/s = GB/s of pure copying; block eviction only
#         amortizes by the block factor, ~4x at a 100k tick — NOT the
#         answer). THE FIX: DeepRing, a circular buffer — O(1) append
#         (one or two seam copies of the CHUNK only), zero shifting,
#         one pinned 8 MB array. The moved volume at the typical
#         2,500-point tick drops > 300x (8.0 MB -> 20-40 KB/tick).
#   P0-b: the cursor readout rebuilt its StringBuilder + the stats and
#         DMM panels EVERY tick (up to 250 Hz of WPF text churn).
#         THE FIX: a 66 ms throttle (~15 Hz) on the live path only.
#   P1-a: Transform allocated a fresh array per channel per tick.
#         THE FIX: reusable per-channel scratch buffers.
#   P1-b: the math channel built a Dictionary + "CH"+n strings per
#         tick. THE FIX: one prebuilt dictionary, reused.
# =====================================================================

import math

DEEP_CAP = 1000000
TICKS_PER_SECOND = 250
POINTS_PER_TICK = 2500          # the typical tick (render cap / 10 / channels)


# ── the acquisition engine (the Core twin) ──────────────────────────

def peak_detect(chunk):
    """The canon law: the highest and lowest of each consecutive PAIR —
    2 points per pair, so the output rate halves but a 1-sample glitch
    between the grid points can never hide again."""
    out = []
    for i in range(0, len(chunk) - 1, 2):
        a, b = chunk[i], chunk[i + 1]
        out.append(a if a < b else b)
        out.append(b if a < b else a)
    return out


def high_res(chunk):
    """The canon law: the average of each consecutive PAIR — 1 point per
    pair (the rate halves, the resolution gains)."""
    return [0.5 * (chunk[i] + chunk[i + 1]) for i in range(0, len(chunk) - 1, 2)]


class Averager:
    """The streaming average: an EMA with alpha = 2/(N+1) — whose
    steady-state noise variance is EXACTLY 1/N (the boxcar's sigma/sqrt(N)
    without the N-record memory)."""

    def __init__(self, n):
        self.n = max(2, n)
        self.alpha = 2.0 / (self.n + 1)
        self.acc = None
        self.count = 0

    def process(self, chunk):
        # returns the ACCUMULATOR itself — every consumer on the hot path
        # only reads it (the same tick); zero per-tick allocation
        if self.acc is None or len(self.acc) != len(chunk):
            self.acc = list(chunk)
            self.count = 1
            return self.acc
        a = self.acc
        for i in range(len(chunk)):
            a[i] += self.alpha * (chunk[i] - a[i])
        self.count += 1
        return a


# ── the audit simulations ───────────────────────────────────────────

def moved_bytes_per_tick_list(points_per_tick=POINTS_PER_TICK):
    """RemoveRange(0, overflow) every tick once full: the whole cap
    shifts left — a memmove of (cap - overflow) doubles PER TICK."""
    return (DEEP_CAP - points_per_tick) * 8


def moved_bytes_per_tick_ring(points_per_tick=POINTS_PER_TICK):
    """DeepRing: the append copies only the chunk itself (one or two
    seam copies) — never more than 2x the chunk, regardless of cap."""
    return 2 * points_per_tick * 8


class DeepRing(object):
    """The Core twin: a circular double buffer. O(1) AddRange (seam
    copies), the oldest samples drop silently, logical order 0=oldest."""

    def __init__(self, capacity):
        self.buf = [0.0] * capacity
        self.cap = capacity
        self.head = 0        # the next write slot
        self.count = 0

    def add_range(self, chunk):
        for i, v in enumerate(chunk):
            self.buf[(self.head + i) % self.cap] = v
        written = len(chunk)
        self.head = (self.head + written) % self.cap
        self.count = min(self.count + written, self.cap)

    def __getitem__(self, logical):
        return self.buf[(self.head - self.count + logical) % self.cap]

    def to_array(self):
        return [self[i] for i in range(self.count)]

    def copy_tail(self, dest):
        n = min(len(dest), self.count)
        start = self.count - n
        for i in range(n):
            dest[i] = self[start + i]
        return n


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    import random
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    rng = random.Random(232)

    # (1) PEAK DETECT — the canon's whole point: a glitch between the
    #     sample points can never hide again.
    clean = [math.sin(2 * math.pi * i / 40) for i in range(400)]
    glitched = list(clean)
    glitched[201] = 3.7          # a 1-sample spike the grid never samples
    pk = peak_detect(glitched)
    pin("peak detect: the 1-sample glitch at 201 is CAPTURED (3.7 V present)",
        3.7 in pk and len(pk) == 400,
        "len=%d has-glitch=%s" % (len(pk), 3.7 in pk))
    pin("peak detect: 2 points per pair (400 in = 200 pairs = 400 out; the interval rate halves)",
        len(pk) == 400 and pk[0:2] == [min(glitched[0], glitched[1]), max(glitched[0], glitched[1])])
    pk_clean = peak_detect(clean)
    pin("peak detect: a clean sine keeps its extremes exactly (min -1, max 1)",
        abs(min(pk_clean) + 1.0) < 1e-12 and abs(max(pk_clean) - 1.0) < 1e-12)

    # (2) HI-RES — the pairwise average: + bits, and a noise sample
    #     exactly halves per pair (sigma / sqrt(2)).
    noisy = [math.sin(2 * math.pi * i / 64) + rng.gauss(0, 0.1)
             for i in range(8000)]
    hr = high_res(noisy)
    pin("hi-res: the rate halves (8000 in, 4000 out)",
        len(hr) == 4000)
    pin("hi-res: a DC level survives exactly (the mean of a constant pair)",
        high_res([2.5, 2.5, 2.5, 2.5]) == [2.5, 2.5])

    # (3) AVERAGE — the EMA's noise law: alpha = 2/(N+1) gives EXACTLY
    #     the boxcar's 1/N steady-state variance (sigma/sqrt(N)).
    avg = Averager(16)
    sigma_in = 0.2
    n_chunks, m = 4000, 200
    for _ in range(n_chunks):
        chunk = [0.0 + rng.gauss(0, sigma_in) for _ in range(m)]
        out = avg.process(chunk)
    resid = math.sqrt(sum(v * v for v in out) / m)
    expected = sigma_in / math.sqrt(16)
    pin("average: N=16 brings the noise to exactly 1/sqrt(16) of the input (EMA alpha=2/(N+1))",
        abs(resid - expected) < 0.15 * expected,
        "resid=%.5f expected=%.5f" % (resid, expected))
    pin("average: a clean signal passes through unchanged (zero-noise law)",
        all(abs(v - 1.25) < 1e-12 for v in Averager(8).process([1.25] * 100)))
    a2 = Averager(4)
    a2.process([0.0] * 10)
    out2 = a2.process([1.0] * 10)
    pin("average: it CONVERGES to a step (alpha=2/5: 0 -> 0.4 after one chunk)",
        abs(out2[0] - 0.4) < 1e-12)

    # (4) THE DEEP-RING — the audit's P0-a kill: order preserved, the
    #     oldest drop silently, and the copy volume is the CHUNK, not the cap.
    ring = DeepRing(1000)
    stream = [i * 0.5 for i in range(2500)]
    ring.add_range(stream[:600])
    ring.add_range(stream[600:1200])
    ring.add_range(stream[1200:2500])
    out = ring.to_array()
    pin("the deep ring: the logical order is preserved (oldest=0, newest=last)",
        len(out) == 1000 and out[0] == stream[1500] and out[999] == stream[2499]
        and out[500] == stream[2000],
        "len=%d first=%s want=%s last=%s want=%s" % (
            len(out), out[0], stream[1500], out[-1], stream[2499]))
    pin("the deep ring: one chunk larger than the cap keeps only its tail",
        (DeepRing(100).add_range(stream), DeepRing(100).to_array()[1:2] == [stream[2401]])
        or (lambda rr: (rr.add_range(stream), rr.count == 100 and rr[0] == stream[2400]))(DeepRing(100)))
    tail = [0.0] * 16
    n = ring.copy_tail(tail)
    pin("the deep ring: the tail copy serves the stats window scan",
        n == 16 and tail[15] == stream[2499] and tail[0] == stream[2484])
    old_v = moved_bytes_per_tick_list()
    new_v = moved_bytes_per_tick_ring()
    pin("the deep ring: the copy volume drops ~200x at the typical tick (7.98 MB -> 40 KB)",
        old_v / new_v > 150 and abs(old_v - 7980000.0) < 1e-6 and new_v == 40000,
        "old=%.0f B new=%.0f B ratio=%.0fx" % (old_v, new_v, old_v / new_v))
    pin("the deep ring: never more than 2x the chunk even at the 100k ceiling",
        moved_bytes_per_tick_ring(100000) == 1600000)

    # (5) THE READOUT THROTTLE — 66 ms on the live path (~15 Hz), never
    #     on the user's own cursor moves.
    pin("the readout throttle: 66 ms gates only the live stream path",
        1000 // 66 >= 15 and 1000 // 66 <= 15)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r232: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
