#!/usr/bin/env python3
# =====================================================================
# mirror_r170_live_record.py — R170: the live ring + the settle law,
# without a compiler
# ---------------------------------------------------------------------
# His bench report after a visit to Digital Output:
#
#     Board capture failed — status 0x03 (bad parameter) … this flash
#     predates the logic engine
#
# The flash was current. Two host-side laws were wrong, and both are pinned
# here with the same arithmetic the C# uses:
#
#   1. THE SETTLE WINDOW. The engine fills exactly depth/rate seconds; the
#      old call site passed THAT number as the settle time, so STOP could
#      arrive before the DMA had written a sample. An empty record is
#      ENF_ST_PARAM ("bad parameter") from LOGIC_BLOCK (enf_ctl.c), never
#      "no engine". The law: fill + max(25 ms, fill/4).
#
#   2. THE RING. A live record is budgeted in BYTES (4 per sample), and when
#      it fills the OLDEST samples leave — exactly enough to fit, never a
#      whole-chunk cliff — and the drop is counted.
#
# Exit 0 with "N/N" only when every law holds.
# =====================================================================
import sys

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    ok = got == want
    if ok:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


# ---- law 1: the settle window (LogicLaws.SettleMsFor) --------------------
MIN_RATE_HZ = 1000
SETTLE_MARGIN_MS = 25


def settle_ms_for(depth, rate_hz):
    rate = rate_hz if rate_hz > 0 else MIN_RATE_HZ
    fill = depth * 1000 // rate            # long division, exactly as C#
    if fill < 1:
        fill = 1
    if fill > 60000:
        fill = 60000
    margin = fill // 4
    if margin < SETTLE_MARGIN_MS:
        margin = SETTLE_MARGIN_MS
    return min(60000, fill + margin)


check("10k @ 1 MS/s = 10 ms fill + 25 ms margin", settle_ms_for(10000, 1000000), 35)
check("24576 @ 1 MS/s (the board's two-group ceiling)",
      settle_ms_for(24576, 1000000), 49)
check("1k @ 1 MS/s has the floor margin", settle_ms_for(1000, 1000000), 26)
check("256k @ 1 MS/s = 262 + 65", settle_ms_for(262144, 1000000), 327)
check("10k @ 1 kS/s = 10 s + a quarter", settle_ms_for(10000, 1000), 12500)
check("the fill time ALONE is never the answer",
      settle_ms_for(10000, 1000000) > 10, True)


# ---- law 2: the ring (LiveRecord) -------------------------------------
class LiveRecord(object):
    def __init__(self, budget_bytes, chunk_samples=1 << 20):
        self.chunk = max(16, min(chunk_samples, 1 << 20))
        budget_bytes = max(budget_bytes, self.chunk * 4)
        self.capacity = budget_bytes // 4
        self.chunks = []      # [array, count]
        self.head = 0         # samples consumed at the FRONT of chunks[0]
        self.count = 0
        self.dropped = 0

    def trim(self):
        while self.count > self.capacity and self.chunks:
            count = self.chunks[0][1]
            have = count - self.head
            if have <= 0:
                self.chunks.pop(0)
                self.head = 0
                continue
            need = self.count - self.capacity
            take = min(have, need)
            self.head += take
            self.count -= take
            self.dropped += take
            if self.head >= self.chunks[0][1]:
                self.chunks.pop(0)
                self.head = 0

    def append(self, words):
        at = 0
        while at < len(words):
            if not self.chunks or self.chunks[-1][1] >= len(self.chunks[-1][0]):
                self.chunks.append([[0] * min(self.chunk, max(1, self.capacity)), 0])
            array, used = self.chunks[-1]
            room = len(array) - used
            take = min(room, len(words) - at)
            array[used:used + take] = words[at:at + take]
            self.chunks[-1][1] = used + take
            self.count += take
            at += take
            self.trim()

    def snapshot(self):
        out = []
        for i, (array, count) in enumerate(self.chunks):
            front = self.head if i == 0 else 0
            out.extend(array[front:count])
        return out

    def tail(self, n):
        return self.snapshot()[-n:]


ring = LiveRecord(64, 16)          # 16 samples of budget
ring.append(list(range(20)))
check("the ring holds its capacity, not more", ring.count, 16)
check("the drop is counted (20 - 16)", ring.dropped, 4)
check("the newest sample survives", ring.snapshot()[-1], 19)
check("the oldest kept sample is the 5th", ring.snapshot()[0], 4)
check("a tail is the newest end", ring.tail(8)[-1], 19)
check("a tail never exceeds the record", len(ring.tail(999)), 16)

# his four budgets, in bytes, 4 per sample
BUDGETS = [100 * 1024 * 1024, 1024 * 1024 * 1024,
           10 * 1024 * 1024 * 1024, 100 * 1024 * 1024 * 1024]
check("the budget list is his four numbers", BUDGETS[0], 104857600)
check("100 MB is 26.2 M samples", BUDGETS[0] // 4, 26214400)
check("100 GB stays under the long ceiling", BUDGETS[3] // 4 < 2 ** 63, True)

# an append that fits drops nothing
small = LiveRecord(1 << 20, 1024)
small.append([7] * 500)
check("a fitting append drops nothing", (small.count, small.dropped), (500, 0))
check("and it reads back in order", small.snapshot()[499], 7)

print("%d/%d" % (_pass, _pass + _fail))
sys.exit(0 if _fail == 0 else 1)
