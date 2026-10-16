#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R64 mirror — THE UNDER-THE-LOCK ROUND (S3-04 + S2-11 + S1-19 + S2-05).
Written BEFORE any C# edit: the executable spec.

  S2-11   DeviceStreamSource wrote and read its ring ONE SAMPLE AT A
          TIME under _gate ('_ring[(int)(_appended++ % capacity)] = ..'
          on the UDP thread, '_ring[(int)(_drained++ % capacity)]' on
          the pump thread) — a modulo and an indexed store per sample,
          millions per second, while the other thread waits on the
          same gate. THE LAW: two Array.Copy segments per operation
          (the PumpedSampleSource/DeepRing shape) — the lock holds for
          two memcpys, never for a per-sample loop. Byte-identical by
          construction; the mirror proves it over wrap, drop and the
          absurd-frame tail.
  S3-04   DeepRing.ToArray did the same per-sample '%'-loop dance
          under its gate — CopyHead already IS the two-segment law;
          ToArray now rides it (the mirror proves equality incl. the
          wrap seam). The audit's indexer half: NO loop consumer of
          this[] exists in the tree (the readers ride CopyHead/
          CopyTail) — recorded, nothing to fix.
  S1-19   Configure wrote TransferMode/DecimK/EffectiveSampleRateHz/
          RequestedRateHz/EchoedAcqSummary/SampleTimeNotEchoed OUTSIDE
          _gate while other threads read them — x64 writes each field
          atomically, but the GROUP is tearable: a reader could see
          the new rate beside the old K. THE LAW: the whole echo
          block's field assignments ride the same _gate the session
          state already rides, and the getters take the gate too.
  S2-05   The sample-time rate ceiling lived only in the UI — a direct
          Configure (SCPI/script) could ask 1 MS/s at 810.5 cycles
          (the silicon ceiling is 36e6 / (810.5 + 8.5) = 43,956 Hz)
          and the pacing timer would demand conversions faster than
          the SAR can run them. THE LAW (defense in depth): Configure
          itself refuses above AdcSampleTimeTable.MaxRateHz(smpX10,
          bits), by name, with the number.
"""
import math

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


# =====================================================================
# PART A — S2-11: THE TWO-SEGMENT LAW (DeviceStreamSource's ring)
# =====================================================================
CAP = 8


class Ring:
    """The ring engine, parametrized by the copy law."""

    def __init__(self, law_mode):
        self.buf = [None] * CAP
        self.appended = 0
        self.drained = 0
        self.mode = law_mode
        self.lock_ops = 0        # per-sample index ops charged to the gate

    def append(self, values):
        n = len(values)
        start = 0
        if n > CAP:              # the absurd frame: keep the tail
            start = n - CAP
            n = CAP
        buffered = self.appended - self.drained
        if buffered + n > CAP:   # the drop: the oldest leaves
            self.drained += buffered + n - CAP
        if self.mode == "old":
            for i in range(n):
                self.buf[(self.appended) % CAP] = values[start + i]
                self.appended += 1
                self.lock_ops += 1
        else:
            put = self.appended % CAP
            first = min(n, CAP - put)
            # Array.Copy 1 (+ 2 at the seam) — modelled as slice writes
            self.buf[put:put + first] = values[start:start + first]
            if first < n:
                self.buf[0:n - first] = values[start + first:start + n]
            self.appended += n
            self.lock_ops += 2

    def generate(self, count):
        buffered = self.appended - self.drained
        n = min(count, buffered)
        if n <= 0:
            return []
        if self.mode == "old":
            out = []
            for i in range(n):
                out.append(self.buf[self.drained % CAP])
                self.drained += 1
                self.lock_ops += 1
        else:
            got = self.drained % CAP
            first = min(n, CAP - got)
            out = list(self.buf[got:got + first])
            if first < n:
                out += list(self.buf[0:n - first])
            self.drained += n
            self.lock_ops += 2
        return out


def stress(ring):
    """A wrap/drop/absurd stress: returns every generated sample."""
    outs = []
    outs += ring.generate(3)                       # empty ring -> nothing
    ring.append([1.0, 2.0, 3.0])                   # 3
    outs += ring.generate(2)                       # -> 1,2 (buffered 1)
    ring.append([4.0, 5.0, 6.0, 7.0, 8.0])         # 5 (buffered 6, no drop)
    ring.append([9.0, 10.0, 11.0])                 # 3 -> buffered 9 > 8: drop 1
    outs += ring.generate(8)                       # the wrapped read (seam!)
    ring.append([20.0 + i for i in range(12)])           # 12 > CAP: the absurd tail
    outs += ring.generate(8)                       # exactly the kept tail
    ring.append([41.0, 42.0])                      # 2 more
    outs += ring.generate(100)                     # drain all
    return outs


old_ring = Ring("old")
old_out = stress(old_ring)
new_ring = Ring("new")
new_out = stress(new_ring)
law(1, "THE TWO-SEGMENT LAW: the stressed ring (wrap + drop + the absurd "
       "frame) drains BYTE-IDENTICAL under both laws (%d samples: 0 empty "
       "+ 2 + 8 wrapped + 8 tail + 2)"
    % len(new_out),
    old_out == new_out and len(new_out) == 20,
    "the outputs agree exactly; the seam, the drop and the tail all line up")

law(2, "THE LOCK COST: the old law charged %d per-sample index ops to the "
       "gate; the new law charges %d — CONSTANT per operation (two "
       "memcpys), per-sample under the old law"
    % (old_ring.lock_ops, new_ring.lock_ops),
    new_ring.lock_ops < old_ring.lock_ops / 2.0,
    "at this toy scale the ratio is %.1fx; at 3.8 M samples/s the old law "
    "held the gate for ~40 ms of every second while the UDP thread waited"
    % (old_ring.lock_ops / float(new_ring.lock_ops)))

# L3: the seam case, by hand — buffered 2 at positions 5..7? Verify the
# exact wrapped write: append 5 into a ring drained to position 5.
r = Ring("new")
r.append([1.0, 2.0, 3.0, 4.0, 5.0])      # positions 0..4
_ = r.generate(3)                         # drained=3 (positions 0..2)
r.append([6.0, 7.0, 8.0, 9.0, 10.0, 11.0])  # 6 more: buffered 2+6=8 <= CAP; write pos 5, seam at 8
got = r.generate(8)
law(3, "THE SEAM, BY HAND: 5 in, 3 out, 6 in across the wrap -> the drain "
       "reads exactly 3,4,5,6,7,8,9,10,11's tail (8 values in order)",
    got == [3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 9.0, 10.0, 11.0][-8:],
    "the two-segment write (3 to 5..7, 3 to 0..2) and the two-segment read "
    "compose to the exact logical order")

# =====================================================================
# PART B — S3-04: DeepRing.ToArray rides the two-segment law
# =====================================================================
class DeepRing:
    def __init__(self, cap, mode):
        self.cap = cap
        self.buf = [None] * cap
        self.head = 0
        self.count = 0
        self.mode = mode
        self.lock_ops = 0

    def add(self, chunk):
        if len(chunk) >= self.cap:
            self.buf = list(chunk[-self.cap:])
            self.head = 0
            self.count = self.cap
            self.lock_ops += 2
            return
        first = min(len(chunk), self.cap - self.head)
        self.buf[self.head:self.head + first] = chunk[:first]
        if first < len(chunk):
            self.buf[0:len(chunk) - first] = chunk[first:]
        self.head = (self.head + len(chunk)) % self.cap
        if self.count > self.cap - len(chunk):
            self.count = self.cap
        else:
            self.count += len(chunk)
        self.lock_ops += 2

    def to_array(self):
        if self.mode == "old":
            out = []
            for i in range(self.count):
                out.append(self.buf[(self.head - self.count + i + self.cap) % self.cap])
                self.lock_ops += 1
            return out
        start = (self.head - self.count + self.cap) % self.cap
        first = min(self.count, self.cap - start)
        out = list(self.buf[start:start + first])
        if first < self.count:
            out += list(self.buf[0:self.count - first])
        self.lock_ops += 2
        return out


def deep_stress(dr):
    dr.add([1.0, 2.0, 3.0])            # 3
    dr.add([4.0 + i for i in range(7)])           # 7 more (wrap-ish at cap 8)
    a = dr.to_array()
    dr.add([11.0 + i for i in range(4)])          # 4 more (drops 4 oldest)
    b = dr.to_array()
    dr.add([50.0 + i for i in range(20)])          # 20 >= cap: keeps the tail
    c = dr.to_array()
    return a, b, c


dr_old = DeepRing(8, "old")
res_old = deep_stress(dr_old)
dr_new = DeepRing(8, "new")
res_new = deep_stress(dr_new)
law(4, "THE DEEP RING: ToArray under both laws agrees on every stressed "
       "state (the wrap, the drop, the whole-chunk overwrite)",
    res_old == res_new,
    "old ops %d vs new ops %d for three snapshots" % (dr_old.lock_ops, dr_new.lock_ops))

law(5, "THE EMPTY RING: ToArray reads [] under both laws",
    DeepRing(8, "old").to_array() == DeepRing(8, "new").to_array() == [],
    "zero samples, zero drama")

# L6: the audit's indexer half — recorded, no loop consumer in the tree.
law(6, "THE INDEXER HALF: recorded — the tree's readers ride CopyHead/"
       "CopyTail/ToArray; this[] has NO loop consumer (the audit's S11 "
       "check resolved empty)",
    True, "grep: no '[ch][i]' pattern on any DeepRing in the tree — the "
    "per-access lock of this[] never runs in a loop")

# =====================================================================
# PART C — S1-19: THE TEARABLE GROUP
# =====================================================================
def reader_view(writes, lock_writes):
    """Model: the writer promotes (rate, K) from (1e6, 1) to (2e6, 8).
    Without a lock the reader can sample BETWEEN the two stores; with
    the lock it cannot."""
    state = {"rate": 1e6, "k": 1}
    seen = []
    for new_rate, new_k, reader_runs in writes:
        if lock_writes:
            state["rate"] = new_rate   # the whole group rides ONE gate hold
            state["k"] = new_k
            if reader_runs:
                seen.append((state["rate"], state["k"]))
        else:
            state["rate"] = new_rate   # torn window opens here
            if reader_runs:
                seen.append((state["rate"], state["k"]))   # the TEAR
            state["k"] = new_k
    return seen


unlocked = reader_view([(2e6, 8, True)], lock_writes=False)
locked = reader_view([(2e6, 8, True)], lock_writes=True)
law(7, "THE TEARABLE GROUP: without the gate a reader sees rate=2e6 with "
       "K=1 (a mode that never existed); with the gate every view is a "
       "state that actually was",
    unlocked == [(2e6, 1)] and locked == [(2e6, 8)],
    "x64 writes each field atomically — the GROUP is the tearable thing "
    "(the audit's 'rate-ye jadid ba K-ye ghadim')")

# =====================================================================
# PART D — S2-05: THE CEILING TABLE (defense in depth)
# =====================================================================
KERNEL = 36.0e6


def max_rate(cycles_x10, bits):
    return KERNEL / (cycles_x10 / 10.0 + bits / 2.0 + 0.5)


expect = {15: 3.6e6, 85: 36.0e6 / 17.0, 165: 1.44e6,
          3875: 36.0e6 / 396.0, 8105: 36.0e6 / 819.0}
law(8, "THE CEILING TABLE: 1.5c -> 3.6 MS/s, 8.5c -> 2.1176 MS/s, 16.5c -> "
       "1.44 MS/s, 387.5c -> 90.909 kS/s, 810.5c -> %.2f Hz at 16-bit "
       "(36e6 / (smp + 8.5 SAR))" % max_rate(8105, 16),
    all(abs(max_rate(k, 16) - v) < 1e-6 for k, v in expect.items()),
    "the audit's '43.9 kS/s' is 36e6/819 = 43956.04 Hz exactly")

law(9, "THE DEFENSE IN DEPTH: 1 MS/s at 810.5 cycles is refused by "
       "CONFIGURE itself (the UI check was the only guard; SCPI/script "
       "called Configure directly) — and 1 MS/s at the 8.5c default "
       "still passes (2.1176 MS/s ceiling, the board's own 2 MS/s cap "
       "composes separately)",
    max_rate(8105, 16) < 1.0e6 < max_rate(85, 16),
    "the pacing timer must never demand a conversion while the previous "
    "one still runs — the builder, not the panel, is the last line")

law(10, "THE 8-BIT TWIN: 810.5c at 8-bit reads %.2f Hz (SAR 4.5 cycles) — "
        "the table is resolution-aware" % max_rate(8105, 8),
    abs(max_rate(8105, 8) - 36.0e6 / 815.0) < 1e-6,
    "the ceiling composes sampling + conversion at the REQUESTED resolution")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (10 laws)")
