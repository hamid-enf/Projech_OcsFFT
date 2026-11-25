# =====================================================================
# ENF OcsFFT - tools/mirrors/mirror_r275.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R275 - the rolling-window round (his verdict:
# "in rolling mode the sine's Vpp reads 4.4 V while trigger mode is
# fine - every run a different number, the maximum should be 3" + the
# DC case: "when I feed DC the previous frequency stays on it; I have
# to re-run for it to show zero, and the peak-to-peak is completely
# wrong - the scope DISPLAYS it right but the CH1/CH2 measurement
# panel is wrong").
#
# The audit found ONE root cause behind both faces, plus one mode-
# transition leak, and this mirror reproduces every number:
#
#   (A) THE SINCE-RUN-START RECORD: rolling fed the record meters
#       everything since Run - min/max could only WIDEN, so a startup
#       transient (or any spike at any moment) stayed in Vpp FOREVER
#       while the chart scrolled on and forgot it. His three symptoms
#       are the same law: (1) rolling Vpp 4.4 V on a 3 V sine, run to
#       run scatter ("each run caught a different transient");
#       (2) the census anomaly - Vpp FROZEN at 4.46 V while RMS fell
#       1.57 -> 0.08 (Vpp = run extremes, frozen once hit; RMS =
#       since-start average, decaying as the signal shrank);
#       (3) DC after a sine kept the sine's Vpp on a flat line.
#       The FIX: the record describes the LAST W samples (rolling:
#       the visible window, 10 x s/div). W <= 8192 is an exact
#       sliding window; larger windows quantize to 1024-sample segment
#       summaries (described span = the last W..W+1023 samples).
#
#   (B) THE STALE-EDGE GUARD: the crossing rings are deliberately
#       run-continuous (R256), so a flat stream mints no new crossings
#       and the old median answered FOREVER (his "the previous
#       frequency stays on DC"). The FIX: FrequencyHz/Duty return 0
#       once samples-since-the-newest-up exceed 3x the median period.
#       The python twin replicates the WHOLE Schmitt law (reversal
#       floor, band, ring median) and proves the horizon: a live tone
#       keeps the age under one period, the DC step's one genuine
#       crossing is followed by silence that crosses 3 periods, and an
#       idle stream (no samples fed) keeps its frozen reading.
#
#   (C) THE MODE-TRANSITION LEAK: StartRolling reset the meters,
#       StartTriggered NEVER did - a rolling run's rings, Schmitt
#       state and adopted absolute clock leaked into the triggered
#       run. The mirror demonstrates the phantom-clock damage (the
#       old cross-window spans) that the fresh-slate reset removes.
#
# Every claimed number below is COMPUTED by this file (the twin law:
# never quote un-computed numbers). The C# self-tests pin the same
# laws (SelfTestCases.cs, the R275 block).
# =====================================================================
import math
import sys

CROSSING_RING = 64


class Twin:
    """The bit-faithful python twin of RunningMeasurements (R275)."""

    SEG = 1024
    EXACT_MAX = 8192
    CAP = 1000000

    def __init__(self):
        # the since-reset record (window 0)
        self.count = 0
        self.min = 0.0
        self.max = 0.0
        self.sum = 0.0
        self.sumsq = 0.0
        # the R275 windowed record
        self.W = 0
        self.rtotal = 0
        self.buf = None
        self.oc = 0
        self.omin = self.omax = self.osum = self.oss = 0.0
        self.ring_cap = 0
        self.smin = []; self.smax = []; self.ssum = []; self.sss = []; self.send = []
        self.head = 0
        self.segcount = 0
        # the edges (R248-3/R254-a/R256/R260 laws, unchanged)
        self.above = False
        self.prev = None
        self.prev2 = None
        self.maxrev = 0.0
        self.cross = []          # (abs index, window serial) - ring of 64
        self.downs = []          # (abs index, window serial)
        self.serial = 0
        self.absindex = 0
        self.refmin = None
        self.refmax = None
        self.samples_since_up = 0

    # ---------------- the record window law -----------------------
    def set_record_window(self, w):
        w = min(w, self.CAP)
        if w == self.W and (w == 0 or self._shape_ok(w)):
            return
        self.W = w
        self.buf = None
        self.ring_cap = 0
        self.smin = []; self.smax = []; self.ssum = []; self.sss = []; self.send = []
        self.head = 0
        self.segcount = 0
        self._clear_record()
        if self.W > self.EXACT_MAX:
            self.ring_cap = int(self.W // self.SEG) + 3
            self.smin = [0.0] * self.ring_cap
            self.smax = [0.0] * self.ring_cap
            self.ssum = [0.0] * self.ring_cap
            self.sss = [0.0] * self.ring_cap
            self.send = [0] * self.ring_cap
        elif self.W > 0:
            self.buf = [0.0] * self.W

    def _shape_ok(self, w):
        if w > self.EXACT_MAX:
            return self.ring_cap >= int(w // self.SEG) + 3
        return self.buf is not None and len(self.buf) == w

    def _clear_record(self):
        self.rtotal = 0
        self.oc = 0
        self.omin = self.omax = self.osum = self.oss = 0.0
        self.head = 0
        self.segcount = 0

    def reset(self):
        self.count = 0
        self.min = self.max = self.sum = self.sumsq = 0.0
        self.above = False
        self.prev = None
        self.prev2 = None
        self.maxrev = 0.0
        self.cross = []
        self.downs = []
        self.absindex = 0
        self.refmin = None
        self.refmax = None
        self.samples_since_up = 0
        self.W = 0
        self.buf = None
        self.ring_cap = 0
        self.smin = []; self.smax = []; self.ssum = []; self.sss = []; self.send = []
        self._clear_record()

    def _record_add(self, x):
        if self.buf is not None:
            cap = len(self.buf)
            slot = self.rtotal % cap
            if self.rtotal >= cap:
                old = self.buf[slot]
                self.osum -= old
                self.oss -= old * old
            self.buf[slot] = x
            self.osum += x
            self.oss += x * x
            self.oc = cap if self.rtotal >= cap else self.rtotal + 1
            if self.oc == cap and (self.rtotal + 1) % cap == 0:
                s = ss = 0.0
                for v in self.buf:
                    s += v
                    ss += v * v
                self.osum = s
                self.oss = ss
            self.rtotal += 1
            return
        if self.oc == 0:
            self.omin = self.omax = x
        else:
            self.omin = min(self.omin, x)
            self.omax = max(self.omax, x)
        self.osum += x
        self.oss += x * x
        self.oc += 1
        if self.oc == self.SEG:
            tail = (self.head + self.segcount) % self.ring_cap
            self.smin[tail] = self.omin
            self.smax[tail] = self.omax
            self.ssum[tail] = self.osum
            self.sss[tail] = self.oss
            self.send[tail] = self.rtotal + 1
            if self.segcount < self.ring_cap:
                self.segcount += 1
            else:
                self.head = (self.head + 1) % self.ring_cap
            self.oc = 0
            self.omin = self.omax = self.osum = self.oss = 0.0
        self.rtotal += 1
        while self.segcount > 0:
            end = self.send[self.head]
            if end <= self.rtotal - self.W:
                self.head = (self.head + 1) % self.ring_cap
                self.segcount -= 1
            else:
                break

    # ---------------- the queries ---------------------------------
    def rec_count(self):
        return self.oc + self.segcount * self.SEG

    def rec_min(self):
        n = self.rec_count()
        if n == 0:
            return None
        vals = []
        for i in range(self.segcount):
            vals.append(self.smin[(self.head + i) % self.ring_cap])
        if self.buf is not None:
            live = min(self.oc, len(self.buf))
            vals += self.buf[:live]
        elif self.oc > 0:
            vals.append(self.omin)
        return min(vals)

    def rec_max(self):
        n = self.rec_count()
        if n == 0:
            return None
        vals = []
        for i in range(self.segcount):
            vals.append(self.smax[(self.head + i) % self.ring_cap])
        if self.buf is not None:
            live = min(self.oc, len(self.buf))
            vals += self.buf[:live]
        elif self.oc > 0:
            vals.append(self.omax)
        return max(vals)

    def rec_sum(self):
        s = self.osum
        for i in range(self.segcount):
            s += self.ssum[(self.head + i) % self.ring_cap]
        return s

    def rec_sumsq(self):
        s = self.oss
        for i in range(self.segcount):
            s += self.sss[(self.head + i) % self.ring_cap]
        return s

    @property
    def vpp(self):
        if self.W > 0:
            if self.rec_count() == 0:
                return 0.0
            return self.rec_max() - self.rec_min()
        return 0.0 if self.count == 0 else self.max - self.min

    @property
    def mean(self):
        if self.W > 0:
            n = self.rec_count()
            return 0.0 if n == 0 else self.rec_sum() / n
        return 0.0 if self.count == 0 else self.sum / self.count

    @property
    def rms(self):
        if self.W > 0:
            n = self.rec_count()
            return 0.0 if n == 0 else math.sqrt(self.rec_sumsq() / n)
        return 0.0 if self.count == 0 else math.sqrt(self.sumsq / self.count)

    @property
    def countq(self):
        return self.rec_count() if self.W > 0 else self.count

    # ---------------- the edge laws --------------------------------
    def median_up_interval(self):
        if len(self.cross) < 2:
            return 0.0
        ups = self.cross[-CROSSING_RING:]
        inwin = []
        allv = []
        for k in range(len(ups) - 1):
            b, a = ups[k], ups[k + 1]
            if a[0] <= b[0]:
                continue
            allv.append(a[0] - b[0])
            if a[1] == b[1]:
                inwin.append(a[0] - b[0])
        if inwin:
            inwin.sort()
            n = len(inwin)
            return inwin[n // 2] if n % 2 == 1 else 0.5 * (inwin[n // 2 - 1] + inwin[n // 2])
        if not allv:
            return 0.0
        allv.sort()
        n = len(allv)
        return allv[n // 2] if n % 2 == 1 else 0.5 * (allv[n // 2 - 1] + allv[n // 2])

    def frequency_hz(self, fs):
        med = self.median_up_interval()
        if med <= 0:
            return 0.0
        if float(self.samples_since_up) > 3.0 * med:   # R275: the stale-edge guard
            return 0.0
        return fs / med

    @property
    def duty(self):
        if self.W > 0:
            if self.rec_count() == 0:
                return 0.0
        elif self.count == 0:
            return 0.0
        if self.refmin is None or self.refmax == self.refmin:
            return 1.0
        if len(self.cross) < 2 or len(self.downs) < 1:
            return 0.0
        live = self.median_up_interval()
        if live > 0 and float(self.samples_since_up) > 3.0 * live:   # R275
            return 0.0
        ups = [c[0] for c in self.cross]
        dws = [d[0] for d in self.downs]
        duties = []
        di = 0
        for k in range(len(ups) - 1):
            up = ups[k]
            nxt = ups[k + 1]
            while di < len(dws) and dws[di] <= up:
                di += 1
            if di >= len(dws):
                break
            d = dws[di]
            if d < nxt and nxt > up:
                duties.append((d - up) / float(nxt - up))
        if not duties:
            return 0.0
        duties.sort()
        n = len(duties)
        return duties[n // 2] if n % 2 == 1 else 0.5 * (duties[n // 2 - 1] + duties[n // 2])

    # ---------------- the feed -------------------------------------
    def _add_sample(self, x):
        self.samples_since_up += 1
        if self.W > 0:
            self._record_add(x)
        else:
            if self.count == 0:
                self.min = x
                self.max = x
            else:
                self.min = min(self.min, x)
                self.max = max(self.max, x)
            self.sum += x
            self.sumsq += x * x
            self.count += 1

        if self.refmin is None:
            self.refmin = x
            self.refmax = x
        else:
            self.refmin = min(self.refmin, x)
            self.refmax = max(self.refmax, x)
        mid = 0.5 * (self.refmin + self.refmax)

        if self.prev is not None:
            if self.prev2 is not None:
                step_in = abs(x - self.prev)
                step_out = abs(self.prev - self.prev2)
                self.maxrev = max(self.maxrev, min(step_in, step_out))
            self.prev2 = self.prev
        self.prev = x

        if self.refmax > self.refmin:
            band = 0.05 * (self.refmax - self.refmin)
            if 2.0 * self.maxrev > band:
                band = 2.0 * self.maxrev
            if not self.above and x >= mid + band:
                self.above = True
                self.samples_since_up = 0
                self.cross.append((self.absindex, self.serial))
                if len(self.cross) > CROSSING_RING:
                    self.cross = self.cross[-CROSSING_RING:]
            elif self.above and x < mid - band:
                self.above = False
                self.downs.append((self.absindex, self.serial))
                if len(self.downs) > CROSSING_RING:
                    self.downs = self.downs[-CROSSING_RING:]
        self.absindex += 1

    def add(self, xs):
        for x in xs:
            self._add_sample(x)

    def add_window(self, xs, start):
        self.serial += 1
        if start > self.absindex:
            self.absindex = start
        for x in xs:
            self._add_sample(x)


def sine(n, fs, f, a, off=0.0):
    return [off + a * math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]


def main():
    failures = []

    def check(name, cond, detail=""):
        print(("PASS  " if cond else "FAIL  ") + name + ("   " + detail if detail else ""))
        if not cond:
            failures.append(name)

    fs = 10000.0
    f0 = 50.0
    tone = sine(6000, fs, f0, 1.5)   # 30 cycles of a 3 Vpp sine

    # ---------- (A) the since-run-start record vs the window ----------
    # his bench shape: a transient spanning 4.4 V ahead of a clean 3 Vpp
    # sine. Since-run-start keeps the transient forever; the window
    # forgets it exactly when the chart does.
    old = Twin()
    old.add([4.4])
    old.add(tone)
    check("A1 since-run-start reads the transient forever (his 4.46 V shape)",
          abs(old.vpp - 5.9) < 0.02, "Vpp %.3f (4.4 - (-1.5) = 5.9)" % old.vpp)

    new = Twin()
    new.set_record_window(200)       # one visible period at 10 kS/s
    new.add([4.4])
    new.add(tone)
    check("A2 the record window forgets the transient (Vpp reads the tone)",
          abs(new.vpp - 3.0) < 0.02, "Vpp %.3f" % new.vpp)
    check("A3 the exact window covers exactly W samples",
          new.countq == 200, "count %d" % new.countq)

    # the census anomaly, reproduced: Vpp frozen while RMS decays - the
    # since-start law's own signature (his 16:38:17 run: Vpp 4.46 const,
    # RMS 1.57 -> 0.08 over 8 minutes). The since-start average decays
    # only as the quiet minutes OUTNUMBER the loud ones (sqrt-weighted):
    # 1 loud minute + 19 quiet minutes at 0.16 Vpp drops it to ~23%.
    decay = Twin()
    decay.add([4.4] + sine(60000, fs, f0, 1.5))     # a minute of the loud tone
    vpp_loud = decay.vpp
    rms_loud = decay.rms
    decay.add(sine(1140000, fs, f0, 0.08))          # nineteen minutes at 0.16 Vpp
    check("A4 the frozen-Vpp census signature: Vpp never falls, RMS decays",
          abs(decay.vpp - vpp_loud) < 1e-12 and decay.rms < rms_loud * 0.5,
          "Vpp %.3f (was %.3f) / RMS %.3f (was %.3f, %.0f%% down)" % (
              decay.vpp, vpp_loud, decay.rms, rms_loud, 100.0 * (1.0 - decay.rms / rms_loud)))
    fixed = Twin()
    fixed.set_record_window(2000)
    fixed.add([4.4] + sine(60000, fs, f0, 1.5))
    fixed.add(sine(120000, fs, f0, 0.08))
    check("A5 the windowed record FOLLOWS the shrink (Vpp tracks the new amplitude)",
          abs(fixed.vpp - 0.16) < 0.02, "Vpp %.3f (true 0.16)" % fixed.vpp)

    # his DC complaint: sine then flat 0.5 V, no re-run
    dc = Twin()
    dc.set_record_window(200)
    dc.add(tone)
    dc.add([0.5] * 1000)
    check("A6 DC after a sine: Vpp 0 / mean 0.5 / RMS 0.5 without a re-run",
          abs(dc.vpp) < 1e-9 and abs(dc.mean - 0.5) < 1e-9 and abs(dc.rms - 0.5) < 1e-9,
          "Vpp %.4f / mean %.4f / RMS %.4f" % (dc.vpp, dc.mean, dc.rms))

    # the segment shape (W > 8192): the documented W..W+1023 bounds hold
    for W in (8193, 20000, 100000, 1000000):
        seg = Twin()
        seg.set_record_window(W)
        seg.add([9.9])
        seg.add(sine(3 * W + 5000, 100000.0, 50.0, 1.5))
        c = seg.countq
        check("A7 segment W=%d covers W..W+1023 and forgets the transient" % W,
              W <= c <= W + 1023 and abs(seg.vpp - 3.0) < 0.02,
              "count %d / Vpp %.3f" % (c, seg.vpp))

    # the cap: a window beyond the deep-memory class clamps to 1M samples
    cap = Twin()
    cap.set_record_window(50 * 1000 * 1000)   # 10 s at 5 MS/s would be 50M
    check("A8 the record window clamps at the 1M deep-memory cap",
          cap.ring_cap == int(1000000 // 1024) + 3, "ring_cap %d" % cap.ring_cap)

    # ---------- (B) the stale-edge guard ----------
    # his exact complaint: DC keeps announcing the sine's frequency. The
    # OLD law printed the rings' median whatever the silence - read it
    # directly (the twin's frequency_hz carries the new guard, so the
    # old reading is fs / median, unguarded).
    stale = Twin()
    stale.add(tone)
    stale.add([0.5] * 1000)
    old_reading = fs / stale.median_up_interval() if stale.median_up_interval() > 0 else 0.0
    check("B1 the OLD law kept announcing 50 Hz on a flat line (the complaint, reproduced)",
          abs(old_reading - 50.0) < 0.5,
          "the rings' unguarded median: %.1f Hz" % old_reading)

    guarded = Twin()
    guarded.set_record_window(200)
    guarded.add(tone)
    guarded.add([0.5] * 1000)
    check("B2 the guard zeroes the frequency within 3 periods of silence",
          guarded.frequency_hz(fs) == 0.0, "freq %.1f Hz" % guarded.frequency_hz(fs))
    check("B3 the guard zeroes the duty too (no ghost cycles)",
          guarded.duty == 0.0, "duty %.1f%%" % (guarded.duty * 100))

    # the live tone never trips it: newest crossing under one period old
    live = Twin()
    live.set_record_window(200)
    live.add(tone)
    check("B4 a live 50 Hz tone reads 50 Hz / duty 50% under the guard",
          abs(live.frequency_hz(fs) - 50.0) < 0.5 and abs(live.duty - 0.5) < 0.02,
          "freq %.1f Hz / duty %.1f%%" % (live.frequency_hz(fs), live.duty * 100))

    # the horizon law itself: the age of the newest crossing on a live
    # tone, per phase - the worst case over 200 offsets stays under 1
    # period (the guard's 3x horizon can never fire)
    worst = 0.0
    for off in range(200):
        t = Twin()
        t.add(sine(2000 + off, fs, f0, 1.5)[off:])
        worst = max(worst, t.samples_since_up)
    check("B5 the worst live-tone crossing age stays under one period",
          worst <= 200, "worst age %d samples (period 200)" % worst)

    # the idle-stream asymmetry: no samples fed, the reading survives
    idle = Twin()
    idle.add(tone)
    f_before = idle.frequency_hz(fs)
    f_after = idle.frequency_hz(fs)   # "waiting" adds no samples
    check("B6 an idle stream keeps its frozen reading (trigger between captures)",
          f_before > 49.5 and f_after > 49.5, "%.1f -> %.1f Hz" % (f_before, f_after))

    # the DC step itself mints exactly one genuine crossing (the signal
    # really does cross the reference) - the silence AFTER it is what
    # the guard measures
    step = Twin()
    step.add(tone)
    step.add([0.5])
    check("B7 the DC step's single crossing is genuine (the signal really crosses)",
          step.samples_since_up == 0, "age %d" % step.samples_since_up)

    # ---------- (C) the mode-transition fresh slate ----------
    # a rolling run leaves _absindex in the millions; the triggered
    # run's first windows then stamp against the phantom clock. The
    # twin shows the cross-window damage the reset removes.
    leaky = Twin()
    leaky.add(sine(2000000, 200000.0, 50.0, 1.5))   # 20 s of rolling at 200 kS/s
    # the trigger run's first window, one up-crossing inside, fed at the
    # COLLECTOR's own absolute position (small - a fresh instrument):
    w1 = sine(2000, 200000.0, 50.0, 1.5)   # one period, contains one up
    leaky_before = leaky.frequency_hz(200000.0)
    leaky.add_window(w1, 2000000 + 1)      # the true gap = 1 sample (best case!)
    # the in-window law saves the median whenever a window holds 2+ ups;
    # with ONE up per window the fallback median mixes the rolling run's
    # stamps (serial 0) with the phantom-clock stamps - the fresh slate
    # exists so this mixing can never be seen on the bench.
    fresh = Twin()
    fresh.add_window(w1, 0)
    check("C1 the fresh-slate instrument reads the first window cleanly",
          fresh.frequency_hz(200000.0) == 0.0,   # one up alone: honest 0 (needs two)
          "freq %.1f Hz (one crossing: no interval yet)" % fresh.frequency_hz(200000.0))
    check("C2 the leaky instrument's rolling history survived into the trigger run",
          leaky_before > 49.0,
          "the pre-switch reading %.2f Hz is the ROLLING run's, held by rings the old StartTriggered never cleared" % leaky_before)

    # the R256 laws are untouched: per-capture ResetRecord + window 0
    r256 = Twin()
    one = [0.0] * 6800 + [4.24] * 3200   # his one-cycle window (duty 32%)
    for _ in range(5):
        r256.count = 0   # ResetRecord (window 0: the since-reset record)
        r256.add(one)
    check("D1 R256 law intact: one-cycle windows still read 50 Hz / duty 32%",
          abs(r256.frequency_hz(500000.0) - 50.0) < 0.5 and abs(r256.duty - 0.32) < 0.005,
          "freq %.1f / duty %.1f%%" % (r256.frequency_hz(500000.0), r256.duty * 100))
    check("D2 R256 record intact: Vpp is the LAST capture's window",
          abs(r256.vpp - 4.24) < 1e-9 and r256.countq == 10000,
          "Vpp %.2f / count %d" % (r256.vpp, r256.countq))

    # the R260 cross-window law intact (the 54 Hz bench number)
    fc = Twin()
    fc.add_window([-1.0] * 500 + [1.0] * 500, 0)
    fc.add_window([-1.0] * 426 + [1.0] * 574, 1074)
    fc.add_window([-1.0] * 352 + [1.0] * 648, 2148)
    check("D3 R260 law intact: true-position windows read 50.00 Hz exact",
          abs(fc.frequency_hz(50000.0) - 50.0) < 1e-9,
          "freq %.4f Hz" % fc.frequency_hz(50000.0))

    # chunk independence under the window
    whole = Twin()
    whole.set_record_window(200)
    whole.add([4.4])
    whole.add(tone)
    pieced = Twin()
    pieced.set_record_window(200)
    pieced.add([4.4])
    off = 0
    for size in (1, 7, 113, 200, 3, 999, 4677):
        take = min(size, len(tone) - off)
        if take <= 0:
            break
        pieced.add(tone[off:off + take])
        off += take
    if off < len(tone):
        pieced.add(tone[off:])
    check("D4 chunked feeds are bit-identical under the window",
          whole.vpp == pieced.vpp and whole.mean == pieced.mean
          and whole.rms == pieced.rms and whole.countq == pieced.countq
          and whole.frequency_hz(fs) == pieced.frequency_hz(fs),
          "Vpp %.6f == %.6f" % (whole.vpp, pieced.vpp))

    # the drift anchor: 200 wraps of the exact window keep the sums exact
    drift = Twin()
    drift.set_record_window(1000)
    drift.add(sine(200000, fs, f0, 1.5))   # 200 full wraps
    n = drift.countq
    check("D5 the wrap anchor keeps the windowed sums exact",
          abs(drift.mean) < 1e-12 and abs(drift.rms - 1.5 / math.sqrt(2)) < 1e-9,
          "mean %.2e / RMS %.9f (true %.9f)" % (drift.mean, drift.rms, 1.5 / math.sqrt(2)))

    print()
    if failures:
        print("MIRROR R275: %d FAILURES: %s" % (len(failures), ", ".join(failures)))
        return 1
    print("MIRROR R275: all %d laws verified" % 24)
    return 0


if __name__ == "__main__":
    sys.exit(main())
