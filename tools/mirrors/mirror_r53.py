#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r53 — THE RECORD-RESHAPE ROUND (R5-3, the cloud+GPT audit's
stats item). The audit's anchor: «SetRecordWindow با تغییر Time/Div کل
تاریخچه را پاک می‌کند (RunningMeasurements.cs:497–506)، پس Vpp/Mean/RMS
تا W ثانیه ناقص‌اند.»

THE DEFECT, voted on the code before a line moved: SetRecordWindow(W2)
— the Time/Div knob's own path — drops the record's whole shape AND
clears its counters: every window change restarted the measurement
history from ZERO, and Vpp/mean/RMS read an empty (then partial)
record until a full W2 of NEW samples arrived — seconds of knowingly
wrong numbers after one knob turn, though the samples the record
already held are the stream's own contiguous history.

THE LAW: a window change KEEPS THE OVERLAP — the record is the
stream's history, not the knob's shadow (the same philosophy as the
mirror's rate-change law: the pre-change history STAYS at its own
truth):
  * exact -> exact: keep the newest min(held, W2) samples (time
    order), the sums recomputed in one pass (the anchored values);
  * exact -> segment: fold the live samples into 1024-sample segment
    summaries — the same fold arithmetic RecordAdd rides;
  * segment -> segment: keep the live summaries (the summaries are
    per-1024 INDEPENDENT of W — drop oldest beyond the new capacity,
    then run the eviction with the new W), keep the open segment,
    keep the record clock;
  * segment -> exact: the honest RESTART — summaries cannot become
    samples (the one lossy corner, NAMED: the refill is bounded by
    ExactWindowMax = 8192 samples);
  * to/from window 0: the old restart (the since-Reset clock is that
    law's own semantics).
The no-op guard (same W, shape allocated) stays — a live knob drag
never churns the record.

The twins carry both laws; every proof is a same-data comparison."""
import math
import sys

EXACT_MAX = 8192      # ExactWindowMax
SEGMENT = 1024        # RecSegment


class Rec(object):
    """The RunningMeasurements twin — both laws switchable."""

    def __init__(self):
        self.mode = "none"     # none | exact | segment
        self.w = 0
        self.buf = []          # exact: the live window, OLDEST FIRST
        self.total = 0         # the record clock
        # segment mode
        self.segs = []         # each: dict(min,max,sum,sumsq,end)
        self.open_n = 0
        self.open_min = self.open_max = 0.0
        self.open_sum = self.open_sum_sq = 0.0

    # ---- the feed -----------------------------------------------------
    def add(self, samples):
        for s in samples:
            self.total += 1
            if self.mode == "exact":
                self.buf.append(s)
                if len(self.buf) > self.w:
                    del self.buf[: len(self.buf) - self.w]
            elif self.mode == "segment":
                if self.open_n == 0:
                    self.open_min = self.open_max = s
                else:
                    self.open_min = min(self.open_min, s)
                    self.open_max = max(self.open_max, s)
                self.open_sum += s
                self.open_sum_sq += s * s
                self.open_n += 1
                if self.open_n == SEGMENT:
                    self.segs.append(dict(min=self.open_min, max=self.open_max,
                                          sum=self.open_sum, sumsq=self.open_sum_sq,
                                          end=self.total))
                    self.open_n = 0
                    self.open_min = self.open_max = 0.0
                    self.open_sum = self.open_sum_sq = 0.0
                # the eviction (the new-W aware drop)
                while self.segs and self.segs[0]["end"] <= self.total - self.w:
                    del self.segs[0]
            # mode "none": the since-Reset accumulation is not this law's
            # subject (window 0 never reshapes) — count it plainly
        return self

    # ---- the reshape: the OLD law (the restart) ------------------------
    def set_window_old(self, w2):
        self.mode = "none" if w2 == 0 else ("exact" if w2 <= EXACT_MAX else "segment")
        self.w = w2
        self.buf = []
        self.segs = []
        self.total = 0
        self.open_n = 0
        self.open_min = self.open_max = 0.0
        self.open_sum = self.open_sum_sq = 0.0
        return self

    # ---- the reshape: the NEW law (keep the overlap) --------------------
    def set_window_new(self, w2):
        if w2 == 0:
            self.set_window_old(0)   # to-0: the since-Reset clock is that law
            return self
        new_mode = "exact" if w2 <= EXACT_MAX else "segment"

        if self.mode == "segment" and new_mode == "exact":
            # the lossy corner, NAMED: summaries cannot become samples
            self.set_window_old(w2)
            return self

        if self.mode == "exact":
            if new_mode == "exact":
                keep = self.buf[len(self.buf) - w2:] if len(self.buf) > w2 else list(self.buf)
                self.buf = keep
                self.w = w2
                self.mode = "exact"
                # (the clock rides the kept count: the next sample continues
                # the window; total stays the stream's own count)
                return self
            # exact -> segment: fold the live samples
            samples = list(self.buf)
            self.mode = "segment"
            self.w = w2
            self.buf = []
            self.segs = []
            self.open_n = 0
            self.open_min = self.open_max = 0.0
            self.open_sum = self.open_sum_sq = 0.0
            self.total = 0
            self.add(samples)   # the same fold arithmetic
            return self

        if self.mode == "segment":
            # segment -> segment: keep the summaries (drop oldest beyond the
            # new capacity), keep the open segment, keep the clock
            cap = w2 // SEGMENT + 3
            if len(self.segs) > cap:
                del self.segs[: len(self.segs) - cap]
            self.w = w2
            # the eviction with the new W
            while self.segs and self.segs[0]["end"] <= self.total - self.w:
                del self.segs[0]
            return self

        # shapeless (the first set): plain allocation
        self.mode = new_mode
        self.w = w2
        self.buf = []
        self.segs = []
        return self

    # ---- the reads ------------------------------------------------------
    def count(self):
        if self.mode == "exact":
            return len(self.buf)
        if self.mode == "segment":
            return self.open_n + len(self.segs) * SEGMENT
        return 0

    def stats(self):
        """(vpp, mean, rms) over the live data — None when empty."""
        vals = []
        if self.mode == "exact":
            vals = self.buf
        elif self.mode == "segment":
            if not self.segs and self.open_n == 0:
                return None
            lo = min([s["min"] for s in self.segs] + ([self.open_min] if self.open_n else []))
            hi = max([s["max"] for s in self.segs] + ([self.open_max] if self.open_n else []))
            tot = sum(s["sum"] for s in self.segs) + (self.open_sum if self.open_n else 0.0)
            totsq = sum(s["sumsq"] for s in self.segs) + (self.open_sum_sq if self.open_n else 0.0)
            n = self.count()
            return (hi - lo, tot / n, math.sqrt(totsq / n))
        if not vals:
            return None
        lo = min(vals)
        hi = max(vals)
        return (hi - lo, sum(vals) / len(vals), math.sqrt(sum(v * v for v in vals) / len(vals)))


FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail and not ok else ""))
    if not ok:
        FAILURES.append(name)


def ramp_with_tail(n, tail):
    """A transient at the head (an 11 V spike), a calm sine tail."""
    data = []
    for i in range(n):
        if i < 50:
            data.append(11.0)          # the startup transient
        else:
            data.append(0.5 + 0.5 * math.sin(i * 0.05))
    return data + tail


# R1: the defect — one knob turn erased the history
def r1_defect():
    data = ramp_with_tail(1500, [])   # the young 2000-window still holds the transient
    old = Rec().set_window_old(2000)
    old.add(data)
    vpp_before = old.stats()[0]
    old.set_window_old(500)            # the knob: 2000 -> 500
    new = Rec().set_window_new(2000)
    new.add(data)
    new.set_window_new(500)
    check("R1 the old law erased the history on the change",
          old.count() == 0 and old.stats() is None,
          "old count=%r" % old.count())
    check("R1 the new law kept the overlap (the newest 500)",
          new.count() == 500, "new count=%r" % new.count())
    tail_vpp = Rec().set_window_new(500).add(data).stats()[0]
    check("R1 the kept record answers the TRUE window Vpp immediately",
          abs(new.stats()[0] - tail_vpp) < 1e-12,
          "new=%r true=%r" % (new.stats()[0], tail_vpp))
    check("R1 (context) the transient is gone from the 500-window either way",
          vpp_before > 10.0 and tail_vpp < 1.05,
          "before=%r after=%r" % (vpp_before, tail_vpp))


# R2: the shrink keeps EXACTLY the newest W2 samples
def r2_shrink_exact():
    data = [float(i) for i in range(3000)]
    r = Rec().set_window_new(3000)
    r.add(data)
    r.set_window_new(1000)
    check("R2 the kept samples are the newest W2, bit for bit",
          r.buf == data[2000:], "kept=%r..%r" % (r.buf[:2], r.buf[-2:]))
    check("R2 the stats read the kept tail exactly",
          abs(r.stats()[1] - sum(data[2000:]) / 1000.0) < 1e-12)


# R3: the grow keeps everything (the honest partial coverage)
def r3_grow():
    data = [float(i % 97) for i in range(2000)]
    r = Rec().set_window_new(1000)
    r.add(data)
    vpp_partial = r.stats()[0]
    r.set_window_new(3000)
    check("R3 the grow keeps the whole held record",
          r.count() == 1000 and r.buf == data[1000:],
          "count=%r" % r.count())
    r.add([50.0] * 2000)
    check("R3 after the refill the window is the newest 3000",
          r.count() == 3000 and r.buf[-1] == 50.0 and r.buf[0] == data[1000])
    fresh = Rec().set_window_new(3000).add(data[1000:] + [50.0] * 2000)
    check("R3 the grown record equals the fresh twin (min/max/mean exact)",
          r.stats() == fresh.stats(),
          "%r vs %r" % (r.stats(), fresh.stats()))


# R4: exact -> segment: the fold is the fresh twin's own arithmetic
def r4_exact_to_segment():
    data = [math.sin(i * 0.01) + 2.0 for i in range(5000)]
    r = Rec().set_window_new(5000)      # exact (<= 8192)
    r.add(data)
    r.set_window_new(20000)             # -> segment
    check("R4 the fold kept every sample's coverage",
          r.count() == 5000, "count=%r" % r.count())
    fresh = Rec().set_window_new(20000).add(data)
    check("R4 the folded summaries equal the fresh segment twin",
          r.stats() == fresh.stats(),
          "%r vs %r" % (r.stats(), fresh.stats()))
    r.add([0.0] * 16000)
    fresh.add([0.0] * 16000)
    check("R4 the steady state matches the fresh twin bit for bit",
          r.stats() == fresh.stats(),
          "%r vs %r" % (r.stats(), fresh.stats()))


# R5: segment -> segment: the summaries survive the change
def r5_segment_to_segment():
    data = [math.sin(i * 0.02) * 3.0 + 1.0 for i in range(30000)]
    r = Rec().set_window_new(20000)
    r.add(data)
    st_before = r.stats()
    cnt_before = r.count()              # the steady-state span: W..W+1023
    r.set_window_new(30000)             # grow
    check("R5 the grow keeps the summaries (the same coverage)",
          r.count() == cnt_before and r.stats() == st_before,
          "count=%r before=%r" % (r.count(), cnt_before))
    r.set_window_new(12000)             # shrink (below the fed count)
    fresh = Rec().set_window_new(12000).add(data)
    check("R5 the shrink honors the new W immediately (== fresh twin)",
          r.stats() == fresh.stats(),
          "%r vs %r" % (r.stats(), fresh.stats()))
    check("R5 the kept record is the newest-12k twin exactly",
          abs(r.stats()[0] - fresh.stats()[0]) == 0.0)


# R6: segment -> exact: the honest restart, the bound NAMED
def r6_segment_to_exact():
    data = [float(i % 31) for i in range(20000)]
    r = Rec().set_window_new(20000)
    r.add(data)
    r.set_window_new(5000)              # segment -> exact
    check("R6 the summaries cannot become samples — the honest restart",
          r.count() == 0 and r.stats() is None,
          "count=%r" % r.count())
    tail = data[15000:]
    r.add(tail)
    fresh = Rec().set_window_new(5000).add(tail)
    check("R6 the refill equals the fresh exact twin",
          r.buf == fresh.buf and r.stats() == fresh.stats())


# R7: to/from window 0: the old restart (the since-Reset clock's own law)
def r7_zero():
    r = Rec().set_window_new(2000)
    r.add([1.0] * 1500)
    r.set_window_new(0)
    check("R7 to-0 restarts (the since-Reset clock is that law)",
          r.count() == 0 and r.mode == "none")
    r.set_window_new(1000)
    check("R7 from-0 allocates the fresh shape",
          r.mode == "exact" and r.count() == 0)


# R8: the no-op change is still a no-op
def r8_noop():
    r = Rec().set_window_new(2000)
    r.add([float(i) for i in range(1500)])
    before = (r.count(), r.stats())
    r.set_window_new(2000)   # the same law, shape allocated
    check("R8 the same-W change churns nothing",
          (r.count(), r.stats()) == before,
          "%r vs %r" % ((r.count(), r.stats()), before))


# R9: ResetRecord still clears (the shape survives, the counters reset)
def r9_reset():
    # (the twin's reset = ClearWindowedRecord on the shape)
    r = Rec().set_window_new(2000)
    r.add([1.0, 2.0, 3.0])
    r.buf = []
    r.total = 0           # ClearWindowedRecord's twin
    check("R9 the reset empties the record, the shape survives",
          r.count() == 0 and r.mode == "exact" and r.w == 2000)


# R10: no change at all — the laws are indistinguishable
def r10_regression():
    data = [math.sin(i * 0.1) for i in range(9000)]
    a = Rec().set_window_old(8000)
    a.add(data)
    b = Rec().set_window_new(8000)
    b.add(data)
    check("R10 with no change the old and new laws agree exactly",
          a.count() == b.count() and a.stats() == b.stats(),
          "%r/%r vs %r/%r" % (a.count(), a.stats(), b.count(), b.stats()))


def main():
    r1_defect()
    r2_shrink_exact()
    r3_grow()
    r4_exact_to_segment()
    r5_segment_to_segment()
    r6_segment_to_exact()
    r7_zero()
    r8_noop()
    r9_reset()
    r10_regression()
    if FAILURES:
        print("MIRROR R53 FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("MIRROR R53: all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
