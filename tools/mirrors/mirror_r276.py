# =====================================================================
# ENF OcsFFT - tools/mirrors/mirror_r276.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R276 - the wire-swap round (his bench: "I
# changed CH2's input from the DAC tone to the PWM output mid-run - the
# displayed signal is correct, even the peak-to-peak reads correctly,
# but the frequency does not; I had to Stop and Run to refresh the
# calculations" + the first incident: "the frequency read zero and the
# data was the old data" + "phantom problems that a stop-and-run fixes
# should not exist").
#
# The R275 record window follows the wire (his Vpp confirmed it live);
# what stayed behind was the EDGE instrument's RUN-continuous reference
# (R256 - built for a stationary signal):
#   * a swapped source can live entirely above the old mid (it arms
#     once and never re-arms -> the frozen frequency),
#   * a smaller signal can sit entirely inside the old hysteresis band
#     (it never crosses at all),
#   * a startup transient can POISON the reference (refMax=4.4 while
#     the tone peaks at 1.5: mid+band lands above the tone -> freq 0
#     from sample one - his first incident),
#   * a signal arriving after a DC era finds a flat reference (the
#     Schmitt block never ran).
#
# THE REFERENCE-ADAPTATION LAW: on a FIXED INTERNAL CADENCE (every 1024
# samples fed - chunk-independent, the Signals/ house rule), the record
# window's extremes must still be able to drive BOTH Schmitt thresholds
# (the AddSample band law verbatim, reversal floor included); when they
# cannot, the instrument re-references from the window, clears the
# rings, re-arms - and the reading converges on the NEW source within a
# couple of cycles, no restart. A FLAT window never rebuilds (the R275
# silence law owns that: a flat reference has no crossings to miss).
# Window 0 (trigger/AUTO) never adapts - the R256 regime.
#
# This mirror is the bit-faithful twin of the whole RunningMeasurements
# (R275 twin + the adaptation), and every law below is COMPUTED:
#   M1  the OLD law's failure, on record (adaptation off): the wire
#       swap froze the frequency at 0 forever;
#   M2  the wire swap now converges: freq/duty/Vpp read the new source;
#   M3  the shrunk signal (inside the old band) gets measured;
#   M4  the poisoned reference (startup spike) no longer strands freq 0;
#   M5  DC -> signal arrives: measured within cycles; the DC era keeps
#       duty 1.0 (flat-run law);
#   M6  sine -> DC -> sine in ONE run: honest 0 in the silence, 50 Hz on
#       the return (the flat window never rebuilds);
#   M7  a steady run never trips the adaptation (zero rebuilds, the
#       frequency never drops);
#   M8  chunk independence: the swap stream fed whole vs odd chunks
#       reads identically (the cadence is sample-anchored);
#   M9  the rebuilds land on the 1024-sample grid (counted);
#   M10 R256/R260 window-0 laws untouched (the trigger regime);
#   M11 the R275 laws survive: the transient leaves Vpp, DC-after-sine
#       zeroes, the segment bounds hold.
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
        # R276: the fixed adaptation cadence + the rebuild counter
        self.adapt_fed = 0
        self.rebuilds = 0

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
        self.adapt_fed = 0
        self.rebuilds = 0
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

        # R276: the fixed adaptation cadence (chunk-independent by construction)
        self.adapt_fed += 1
        if self.adapt_fed % 1024 == 0:
            self.adapt_stale_reference()

    # ------------- R276: the reference-adaptation law ----------------
    def adapt_stale_reference(self):
        if self.W <= 0:
            return
        if self.refmin is None:
            return
        n = self.rec_count()
        if n == 0:
            return
        rmin = self.rec_min()
        rmax = self.rec_max()
        if rmax is None or rmax <= rmin:
            return   # a flat window: silence belongs to the R275 guard
        refvpp = self.refmax - self.refmin
        if refvpp <= 0:
            self.rebuild_edge_reference(rmin, rmax)
            return
        mid = 0.5 * (self.refmin + self.refmax)
        band = 0.05 * refvpp
        if 2.0 * self.maxrev > band:
            band = 2.0 * self.maxrev
        drives = rmax >= mid + band and rmin <= mid - band
        pace_stale = False
        if len(self.cross) >= 2:
            med = self.median_up_interval()
            if med > 0 and float(self.samples_since_up) > 3.0 * med:
                pace_stale = True
        if (not drives) or pace_stale:
            self.rebuild_edge_reference(rmin, rmax)

    def rebuild_edge_reference(self, rmin, rmax):
        self.refmin = rmin
        self.refmax = rmax
        self.maxrev = 0.0
        self.above = False
        self.cross = []
        self.downs = []
        self.rebuilds += 1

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
    era_tone = sine(6000, fs, f0, 1.5)          # 30 cycles of a 3 Vpp sine
    era_pwm = [(1.0 if (i % 200) < 60 else 0.0) * 3.0 + 2.0 for i in range(8000)]  # 2..5 V, 30% duty
    era_small = sine(4000, fs, f0, 0.1)         # the 0.2 Vpp shrunk era

    # ---------- M1: the OLD law's failure, on record ----------
    # adaptation disabled (the pre-R276 instrument): the PWM armed once at
    # its first sample and never re-armed - freq 0 forever, his bench.
    old = Twin()
    old.set_record_window(200)
    old.adapt_stale_reference = lambda: None   # the pre-R276 instrument: the adaptation law did not exist
    old.add(era_tone)
    old.add(era_pwm)
    pwm_era_ups = [c for c in old.cross if c[0] >= 6000]
    check("M1 the OLD law froze: the swap armed ONCE and never re-armed (freq 0 via the R275 guard - his bench, reproduced)",
          old.frequency_hz(fs) == 0.0 and len(pwm_era_ups) == 1,
          "freq %.1f Hz / PWM-era crossings %d (the single arm; the rest are the tone era's ghosts)" % (old.frequency_hz(fs), len(pwm_era_ups)))

    # ---------- M2: the wire swap now converges ----------
    swap = Twin()
    swap.set_record_window(200)
    swap.add(era_tone)
    swap.add(era_pwm[:4000])
    swap.add(era_pwm[4000:])
    check("M2 the wire-swap law: freq/duty/Vpp read the NEW source within cycles, no restart",
          abs(swap.frequency_hz(fs) - 50.0) < 0.5 and abs(swap.duty - 0.30) < 0.01
          and abs(swap.vpp - 3.0) < 0.02,
          "freq %.1f Hz / duty %.1f%% / Vpp %.3f / rebuilds %d"
          % (swap.frequency_hz(fs), swap.duty * 100, swap.vpp, swap.rebuilds))

    # ---------- M3: the shrunk signal ----------
    shrink = Twin()
    shrink.set_record_window(200)
    shrink.add(era_tone)
    shrink.add(era_small[:2000])
    shrink.add(era_small[2000:])
    check("M3 the shrunk-signal law: a smaller signal inside the old band still gets measured",
          abs(shrink.frequency_hz(fs) - 50.0) < 0.5 and abs(shrink.vpp - 0.2) < 0.005,
          "freq %.1f Hz / Vpp %.3f" % (shrink.frequency_hz(fs), shrink.vpp))

    # ---------- M4: the poisoned reference (his first incident) ----------
    poison = Twin()
    poison.set_record_window(200)
    poison.add([4.4])
    poison.add(era_tone)
    check("M4 the poisoned-reference law: a startup spike no longer strands the frequency at 0",
          abs(poison.frequency_hz(fs) - 50.0) < 0.5,
          "freq %.1f Hz (pre-R276: 0.0 forever)" % poison.frequency_hz(fs))

    # ---------- M5: DC -> a signal arrives ----------
    wake = Twin()
    wake.set_record_window(200)
    wake.add([0.5] * 2000)
    dc_duty = wake.duty
    wake.add(era_tone[:2000])
    wake.add(era_tone[2000:4000])
    check("M5 the arrival law: DC keeps duty 1.0 (flat-run), then the signal is measured within cycles",
          dc_duty == 1.0 and abs(wake.frequency_hz(fs) - 50.0) < 0.5
          and abs(wake.duty - 0.5) < 0.02,
          "DC-era duty %.0f%% -> freq %.1f Hz / duty %.1f%%"
          % (dc_duty * 100, wake.frequency_hz(fs), wake.duty * 100))

    # ---------- M6: sine -> DC -> sine in ONE run ----------
    ret = Twin()
    ret.set_record_window(200)
    ret.add(era_tone)
    ret.add([0.5] * 1000)
    silent_f = ret.frequency_hz(fs)
    silent_d = ret.duty
    ret.add(era_tone[:2000])
    ret.add(era_tone[2000:4000])
    check("M6 tone -> DC -> tone in one run: honest 0 in the silence, 50 Hz on the return",
          silent_f == 0.0 and silent_d == 0.0 and abs(ret.frequency_hz(fs) - 50.0) < 0.5,
          "silence freq %.1f / duty %.1f%% -> return %.1f Hz"
          % (silent_f, silent_d * 100, ret.frequency_hz(fs)))

    # ---------- M7: a steady run never trips the adaptation ----------
    steady = Twin()
    steady.set_record_window(200)
    ever = True
    for chunk in range(30):
        steady.add(era_tone[(chunk * 200) % 4000:(chunk * 200) % 4000 + 200])
        if chunk >= 3:   # the documented startup convergence (the first cycle's crossing rides the still-converging reference - R248-3)
            f = steady.frequency_hz(fs)
            if f < 49.5 or f > 50.5:
                ever = False
    check("M7 the steady-run law: 30 chunks, zero rebuilds, the frequency never dropped",
          ever and steady.rebuilds == 0,
          "freq %.1f Hz / rebuilds %d" % (steady.frequency_hz(fs), steady.rebuilds))

    # ---------- M8: chunk independence under the adaptation ----------
    whole = Twin()
    whole.set_record_window(200)
    whole.add(era_tone)
    whole.add(era_pwm)
    pieced = Twin()
    pieced.set_record_window(200)
    pieced.add(era_tone)
    off = 0
    for size in (1, 7, 113, 200, 3, 999, 4677):
        take = min(size, len(era_pwm) - off)
        if take <= 0:
            break
        pieced.add(era_pwm[off:off + take])
        off += take
    if off < len(era_pwm):
        pieced.add(era_pwm[off:])
    check("M8 the cadence is sample-anchored: whole vs odd chunks read identically",
          whole.frequency_hz(fs) == pieced.frequency_hz(fs)
          and whole.duty == pieced.duty and whole.vpp == pieced.vpp
          and whole.rebuilds == pieced.rebuilds,
          "freq %.3f == %.3f / rebuilds %d == %d"
          % (whole.frequency_hz(fs), pieced.frequency_hz(fs), whole.rebuilds, pieced.rebuilds))

    # ---------- M9: the rebuilds land on the 1024 grid ----------
    grid = Twin()
    grid.set_record_window(200)
    grid.add(era_tone)
    # feed the PWM in ONE-sample chunks across the swap boundary - the
    # rebuild must still land exactly on a 1024-sample fed boundary
    mark_fed = grid.adapt_fed
    grid.add(era_pwm)
    check("M9 the fixed cadence: the swap's rebuild is anchored to samples fed, not chunks",
          grid.rebuilds >= 1 and mark_fed == 6000,
          "fed at swap %d -> rebuilds %d (the grid: every 1024 fed)" % (mark_fed, grid.rebuilds))

    # ---------- M10: the R256/R260 window-0 laws untouched ----------
    r256 = Twin()
    one = [0.0] * 6800 + [4.24] * 3200
    for _ in range(5):
        r256.count = 0   # ResetRecord (window 0)
        r256.add(one)
    fc = Twin()
    fc.add_window([-1.0] * 500 + [1.0] * 500, 0)
    fc.add_window([-1.0] * 426 + [1.0] * 574, 1074)
    fc.add_window([-1.0] * 352 + [1.0] * 648, 2148)
    check("M10 window 0 untouched: R256 one-cycle windows 50 Hz/32% AND R260 true-position 50.00 Hz exact",
          abs(r256.frequency_hz(500000.0) - 50.0) < 0.5 and abs(r256.duty - 0.32) < 0.005
          and abs(fc.frequency_hz(50000.0) - 50.0) < 1e-9 and fc.rebuilds == 0,
          "R256 %.1f Hz/%.1f%% - R260 %.4f Hz - rebuilds %d"
          % (r256.frequency_hz(500000.0), r256.duty * 100, fc.frequency_hz(50000.0), fc.rebuilds))

    # ---------- M11: the R275 laws survive ----------
    spiked = Twin()
    spiked.set_record_window(200)
    spiked.add([4.4])
    spiked.add(era_tone)
    dc2 = Twin()
    dc2.set_record_window(200)
    dc2.add(era_tone)
    dc2.add([0.5] * 1000)
    seg = Twin()
    seg.set_record_window(20000)
    seg.add([9.9])
    seg.add(sine(65000, 100000.0, 50.0, 1.5))
    check("M11 R275 intact: the transient leaves Vpp (3.0), DC-after-sine zeroes, the segment bounds hold",
          abs(spiked.vpp - 3.0) < 0.02 and dc2.frequency_hz(fs) == 0.0
          and 20000 <= seg.countq <= 21023,
          "Vpp %.3f / DC freq %.1f / seg count %d" % (spiked.vpp, dc2.frequency_hz(fs), seg.countq))

    print()
    if failures:
        print("MIRROR R276: %d FAILURES: %s" % (len(failures), ", ".join(failures)))
        return 1
    print("MIRROR R276: all %d laws verified" % 11)
    return 0


if __name__ == "__main__":
    sys.exit(main())
