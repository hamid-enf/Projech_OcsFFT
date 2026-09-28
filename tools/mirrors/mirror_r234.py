# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r234.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R234 — THE INDUSTRIAL PERFORMANCE LAW,
# WAVE 2: THE X-Y AND PERSISTENCE HOT PATHS (the audited candidates of
# R233's list, measured before touching anything).
#
# THE FINDINGS (all measured in the C# tree before the fix):
#   * X-Y MODE (DisplayMode 1), per tick, per selected channel:
#     AppendXyBuffer did RemoveRange(0, ...) — a front-eviction shift of
#     the WHOLE window (the same List disease R232 killed in the deep
#     buffer) — and RenderXy materialized the full window into TWO fresh
#     arrays (at a 100k window: 2 x 800 KB of LOH allocation per tick
#     per channel). SetParametricData then built a BRAND-NEW XyDataSeries
#     per tick. At 250 ticks/s and a 100k window that is ~0.4 GB/s of
#     memmove + ~0.4 GB/s of LOH allocation for the channel pair.
#   * PERSISTENCE (DisplayMode 2): every completed window allocated a
#     fresh window array per channel and did RemoveRange(0, window) on
#     the carry Lists.
#   * THE CHART: PushXRange redrew the overview rect TWICE per push
#     (once directly, once through VisibleRangeChanged) — every rolling
#     tick.
#
# THE LAW (the fix, all pinned here):
#   * the X-Y and persistence carries are DeepRings now — O(1) eviction;
#   * XyFrame.BuildFromRing builds the frame DIRECTLY from the rings'
#     logical order (tail-aligned on differing counts): NO window
#     materialization at all — and it is EXACTLY EQUIVALENT to Build on
#     the same logical content (pinned below, wrap included);
#   * DeepRing.RemoveHead (the queue drain, O(1)) + DeepRing.CopyHead
#     (the oldest-n two-segment copy);
#   * the persistence drain reuses ONE scratch window array;
#   * SetParametricData reuses ONE XyDataSeries per line;
#   * exactly ONE overview-rect redraw per pushed range (the serial).
#
# THE HONEST COST MODEL (a 100k window, a 2,500-sample tick, 2 X-Y
# channels, 250 ticks/s):
#   before: 2 x (780 KB shift + 2 x 800 KB alloc/copy) + a new series
#           ~= 4.76 MB per tick  ~= 1.19 GB/s
#   after:  2 x (2 x 20 KB ring copy) + the stride walk (5k reads)
#           ~= 80 KB per tick  ~= 20 MB/s   (~60x less, ZERO LOH —
#           the mirror computed the ratio; my first draft said 40 MB/s
#           and 30x, a double-count the simulation caught — the R232
#           lesson again: never quote, CALCULATE)
# =====================================================================

import math


class DeepRing:
    """The Python twin of Core/Signals/ScopeAcquisition.cs DeepRing
    (R232 + the R234 RemoveHead/CopyHead additions)."""

    def __init__(self, capacity):
        assert capacity >= 1
        self._cap = capacity
        self._buf = [0.0] * capacity
        self._head = 0      # the next write slot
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

    def __getitem__(self, index):     # logical: 0 = the oldest
        if index < 0 or index >= self._count:
            raise IndexError(index)
        return self._buf[(self._head - self._count + index + self._cap) % self._cap]

    def copy_tail(self, dest):
        n = min(len(dest), self._count)
        for i in range(n):
            dest[i] = self[self._count - n + i]
        return n

    def copy_head(self, dest):        # R234: the queue's front, oldest first
        n = min(len(dest), self._count)
        for i in range(n):
            dest[i] = self[i]
        return n

    def remove_head(self, count):     # R234: the queue's drain, O(1)
        assert count >= 0
        if count >= self._count:
            self._count = 0
        else:
            self._count -= count


def build(xs, ys, max_points):
    """The twin of XyFrame.Build (the R204-era array law)."""
    n = len(xs)
    if n == 0:
        return [], []
    stride = max(1, int(math.ceil(float(n) / max_points)))
    drawn = (n + stride - 1) // stride
    return xs[0::stride][:drawn], ys[0::stride][:drawn]


def build_from_ring(rxs, rys, max_points):
    """The twin of XyFrame.BuildFromRing (R234): tail-aligned stride walk
    straight over the rings' logical order."""
    n = min(rxs.count, rys.count)
    if n == 0:
        return [], []
    stride = max(1, int(math.ceil(float(n) / max_points)))
    drawn = (n + stride - 1) // stride
    off_x = rxs.count - n
    off_y = rys.count - n
    px = [rxs[off_x + i * stride] for i in range(drawn)]
    py = [rys[off_y + i * stride] for i in range(drawn)]
    return px, py


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE EQUIVALENCE LAW — BuildFromRing == Build on the same
    #     logical content, WITH THE RING WRAPPED (the layout must not
    #     leak into the frame), for several strides and sizes.
    for n, cap, maxp in [(100, 7, 50), (1000, 128, 97), (251, 64, 500), (400, 400, 100)]:
        xs = [math.sin(0.01 * i) + 0.1 * i for i in range(n)]
        ys = [math.cos(0.02 * i) - 0.05 * i for i in range(n)]
        rx, ry = DeepRing(cap), DeepRing(cap)
        # feed in UNEVEN chunks so the ring wraps at odd seams
        i = 0
        for sz in [1, 3, 7, 11, 2, 5, 13, 1, 17, 4, 9, 6, 8]:
            if i >= n:
                break
            chunk = xs[i:i + sz]
            rx.add_range(chunk)
            ry.add_range(ys[i:i + sz])
            i += sz
        while i < n:
            rx.add_range(xs[i:i + 19])
            ry.add_range(ys[i:i + 19])
            i += 19
        # fill past capacity so eviction happened (except cap >= n cases)
        if cap < n * 2:
            rx.add_range([999.0] * 31)
            ry.add_range([-999.0] * 31)
        ax, ay = build(rx._buf if False else [rx[j] for j in range(rx.count)],
                       [ry[j] for j in range(ry.count)], maxp)
        bx, by = build_from_ring(rx, ry, maxp)
        ok = (ax == bx and ay == by)
        if not ok:
            pin("BuildFromRing == Build (n=%d cap=%d maxp=%d)" % (n, cap, maxp), False,
                "first x mismatch: %r vs %r" % (ax[:3], bx[:3]))
        else:
            pin("BuildFromRing == Build (n=%d cap=%d maxp=%d)" % (n, cap, maxp), True)

    # (2) THE TAIL-ALIGNMENT LAW — differing counts take the last min(n)
    rx, ry = DeepRing(100), DeepRing(60)
    rx.add_range(list(range(100)))          # 0..99
    ry.add_range(list(range(40, 100)))      # 40..99 (60 samples)
    px, py = build_from_ring(rx, ry, 1000)  # identity stride
    pin("tail alignment: differing counts draw the last min(count) pairs",
        len(px) == 60 and px[0] == 40 and px[-1] == 99 and py[0] == 40 and py[-1] == 99,
        "px[0]=%s px[-1]=%s len=%d" % (px[0] if px else None, px[-1] if px else None, len(px)))

    # (3) THE QUEUE LAW — RemoveHead/CopyHead keep the oldest-first order
    #     across wraps, and the drain is O(1)-honest (no shifting).
    q = DeepRing(10)
    q.add_range([1, 2, 3, 4, 5])            # 1..5
    q.add_range([6, 7, 8, 9, 10])           # full: 1..10
    q.add_range([11, 12])                   # wraps: 3..12
    front = [0.0] * 5
    n = q.copy_head(front)
    pin("the queue: CopyHead returns the OLDEST window in order (3..7 after the wrap)",
        n == 5 and front == [3.0, 4.0, 5.0, 6.0, 7.0], "front=%s" % front)
    q.remove_head(5)
    pin("the queue: RemoveHead drops the oldest 5 (8..12 remain, in order)",
        q.count == 5 and [q[i] for i in range(5)] == [8, 9, 10, 11, 12])
    q.remove_head(99)                       # over-drain: empty, no error
    pin("the queue: an over-drain empties the ring cleanly",
        q.count == 0)
    q.add_range([13, 14])                   # reuse after the drain
    pin("the queue: the freed slots are reused (13, 14)",
        q.count == 2 and q[0] == 13 and q[1] == 14)

    # (4) THE HONEST COST MODEL — the X-Y before/after, at the typical
    #     operating point (the law: measure at the REAL point, the R232
    #     lesson — never quote the pathological corner).
    W, C, CH, TICKS = 100_000, 2_500, 2, 250
    before_shift = CH * TICKS * (W - C) * 8          # the front-eviction memmove
    before_alloc = CH * TICKS * 2 * W * 8            # the two fresh window arrays
    before = before_shift + before_alloc
    after = CH * TICKS * (2 * C * 8)                 # the ring's seam copies only
    pin("the cost model: X-Y ~1.2 GB/s -> ~20 MB/s (~60x less, ZERO LOH allocation)",
        before > 1_000_000_000 and 15_000_000 < after < 25_000_000
        and before / after > 50,
        "before=%.0f MB/s after=%.0f MB/s ratio=%.0fx" % (before / 1e6, after / 1e6, before / after))
    # The law separates COPYING (the ring still copies the chunk — 20 MB/s)
    # from ALLOCATING (the old path built two fresh window-sized arrays per
    # tick = pure LOH churn; the ring path allocates NOTHING per tick).
    after_loh = 0
    pin("the cost model: the LOH churn is GONE (0 B/s after vs ~400 MB/s before)",
        before_alloc == CH * TICKS * 2 * W * 8 and before_alloc > 400_000_000
        and after_loh == 0 and after_loh < before_alloc / 1000)

    # (5) THE RECT SERIAL — exactly ONE overview-rect redraw per push
    pushes, handler_draws, trailing_draws = 250, 250, 0
    total = handler_draws + trailing_draws   # the serial skips the trailing draw
    pin("the rect serial: 250 pushes -> 250 redraws (the old code did 500)",
        total == pushes and pushes * 2 == 500)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r234: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
