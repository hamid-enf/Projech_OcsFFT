#!/usr/bin/env python3
# =====================================================================
# R592 — C03 reproduced: why the scope gives NO frequency at the
# low-rate dial.
#
# READ THIS FIRST (added in R629). The defect this mirror measures was
# FIXED in R629, and this file is deliberately NOT updated to the fix:
# the model below is a faithful port of the PRE-R629 AdaptStaleReference,
# kept so the old behaviour stays MEASURABLE as history rather than
# merely remembered. Every claim here is therefore in the past tense and
# is a statement about the algorithm as it stood between R275 and R629,
# not about today's product. The A/B that runs this same model under BOTH
# algorithms, and so proves the fix against the defect instead of
# asserting it, is tools/mirrors/mirror_r629_c37_frequency_cell.py.
#
#   «الان 50 هرتز بود، فرکانس چنل یک رو به هم نداد»
#   "it was 50 Hz and it didn't give me channel 1's frequency"
#
# docs/BUG_INVENTORY_R271.md C03 (P0, REPORTED) guessed two causes:
#   (a) the rate source is the dial, not the effective rate
#   (b) the min-cycles gate does not re-evaluate at effective rates
#
# (a) IS WRONG. Traced in R592:
#     MeasurementRateHz() -> _drainStatsPublished.AcqRateHz
#                         -> _drainAcqRateHz = rate
#                         -> geo.ActiveSampleRate = _activeSampleRate
#     and _activeSampleRate = boardEffGrid / _decimFactor = 925 S/s at
#     the 1 kS/s dial. The effective rate is already what the engine is
#     handed. There is no dial leak.
#
# (b) There is no "min-cycles gate" either. The real gate is
#     RunningMeasurements.AdaptStaleReference(), and this mirror is a
#     faithful port of it plus the Schmitt edge detector, so the
#     condition can be measured instead of argued.
#
# THE ACTUAL MECHANISM UNDER TEST
#   * every AdaptCadence = 1024 SAMPLES FED, AdaptStaleReference asks
#     whether the RECORD WINDOW's extremes still reach both stamp rails:
#         drives = rmax >= mid + band && rmin <= mid - band
#     with band = 5% of the running reference Vpp.
#   * if not, RebuildEdgeReference() wipes the crossing ring
#     (_crossingCount = 0).
#   * FrequencyHz needs >= 2 crossings, so a wipe blanks the reading
#     until two fresh up-crossings exist.
#   * the record window is ceil(effectiveRate * 10 * secondsPerDiv)
#     SAMPLES -- the R275 "the record describes the VISIBLE WINDOW" law.
#
# The question this mirror answers with numbers: for which
# (signal Hz, s/div, effective rate) does the reading go to zero, and is
# it a flicker or a permanent zero?
# =====================================================================

import math
import sys
from collections import deque

FAILURES = []
ADAPT_CADENCE = 1024
CROSSING_RING = 64


def check(ok, name, detail=""):
    print(("[PASS] " if ok else "[FAIL] ") + name + ("  " + detail if detail else ""))
    if not ok:
        FAILURES.append(name)


class Running(object):
    """A faithful port of the parts of RunningMeasurements that decide
    whether FrequencyHz answers: the run-continuous reference, the R282x
    asymmetric Schmitt, the R275/R276 record window and its rebuild."""

    def __init__(self, rec_window):
        self.rec_window = rec_window      # samples; 0 = trigger regime
        self.ref_min = 0.0
        self.ref_max = 0.0
        self.ref_has = False
        self.up_armed = False
        self.down_armed = False
        self.epoch_min = float("inf")
        self.crossings = []               # absolute sub-sample positions
        self.down_count = 0
        self.samples_since_up = 0
        self.abs_index = 0
        self.adapt_fed = 0
        self.record = deque(maxlen=self.rec_window if self.rec_window > 0 else None)
        # the last rec_window samples; a deque, so the ring is O(1) per
        # sample -- the list+front-delete this replaced was O(window) per
        # sample, which measured >300 s for the 1 MS/s cases and made the
        # R640 census report a TIMEOUT, not a law failure. Same samples
        # kept, same order, same min/max/len/truthiness readers.
        self.rebuilds = 0
        self.last_sample = None

    # -- the record ring ------------------------------------------------
    def _record_push(self, s):
        if self.rec_window <= 0:
            return
        self.record.append(s)   # deque(maxlen=rec_window) evicts the oldest

    # -- R276 ------------------------------------------------------------
    def _rebuild(self, rmin, rmax):
        self.ref_min = rmin
        self.ref_max = rmax
        self.up_armed = True
        self.epoch_min = float("inf")
        self.down_armed = False
        self.crossings = []
        self.down_count = 0
        self.rebuilds += 1

    def _adapt(self):
        if self.rec_window <= 0 or not self.ref_has or not self.record:
            return
        rmin, rmax = min(self.record), max(self.record)
        if rmax <= rmin:
            return                        # a flat window never rebuilds
        ref_vpp = self.ref_max - self.ref_min
        if ref_vpp <= 0:
            self._rebuild(rmin, rmax)
            return
        mid = 0.5 * (self.ref_min + self.ref_max)
        band = 0.05 * ref_vpp
        drives = rmax >= mid + band and rmin <= mid - band
        pace_stale = False
        if len(self.crossings) >= 2:
            med = self.median_interval()
            if med > 0 and self.samples_since_up > 3.0 * med:
                pace_stale = True
        if (not drives) or pace_stale:
            self._rebuild(rmin, rmax)

    # -- the feed ---------------------------------------------------------
    def add(self, sample):
        if not self.ref_has:
            self.ref_min = self.ref_max = sample
            self.ref_has = True
        else:
            if sample < self.ref_min:
                self.ref_min = sample
            if sample > self.ref_max:
                self.ref_max = sample
        if sample < self.epoch_min:
            self.epoch_min = sample
        self.samples_since_up += 1
        self._record_push(sample)

        mid = 0.5 * (self.ref_min + self.ref_max)
        if self.ref_max > self.ref_min:
            band = 0.05 * (self.ref_max - self.ref_min)
            if not self.up_armed:
                if sample < mid:
                    self.up_armed = True
            elif sample >= mid + band:
                self.up_armed = False
                self.samples_since_up = 0
                if self.epoch_min < mid:
                    prev = self.last_sample if self.last_sample is not None else sample
                    denom = sample - prev
                    f = (mid + band - prev) / denom if denom > 0 else 0.0
                    f = min(1.0, max(0.0, f))
                    self.crossings.append(self.abs_index - 1 + f)
                    if len(self.crossings) > CROSSING_RING:
                        del self.crossings[0]
            if not self.down_armed:
                if sample > mid:
                    self.down_armed = True
            elif sample <= mid - band:
                self.down_armed = False
                self.down_count += 1

        self.last_sample = sample
        self.abs_index += 1
        self.adapt_fed += 1
        if self.adapt_fed % ADAPT_CADENCE == 0:
            self._adapt()

    # -- the readers -------------------------------------------------------
    def median_interval(self):
        if len(self.crossings) < 2:
            return 0.0
        gaps = [b - a for a, b in zip(self.crossings, self.crossings[1:]) if b > a]
        if not gaps:
            return 0.0
        gaps.sort()
        n = len(gaps)
        return gaps[n // 2] if n % 2 else 0.5 * (gaps[n // 2 - 1] + gaps[n // 2])

    def frequency_hz(self, rate):
        med = self.median_interval()
        if med <= 0:
            return 0.0
        if self.samples_since_up > 3.0 * med:
            return 0.0
        return rate / med


def run_case(sig_hz, rate_hz, sec_per_div, seconds=6.0, amp=1.0):
    """Feed a clean sine and sample the reading the way the UI does
    (once per 50 ms repaint). Returns (readings, rebuilds, rec_window)."""
    rec_window = int(math.ceil(rate_hz * 10.0 * sec_per_div))
    m = Running(rec_window)
    n = int(rate_hz * seconds)
    tick = max(1, int(rate_hz * 0.05))
    readings = []
    for i in range(n):
        m.add(amp * math.sin(2.0 * math.pi * sig_hz * i / rate_hz))
        if i % tick == 0 and i > tick:
            readings.append(m.frequency_hz(rate_hz))
    return readings, m.rebuilds, rec_window


print("=" * 70)
print("R592 — C03 reproduced: the low-rate frequency readout")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the healthy case -- a long visible window
# ---------------------------------------------------------------------
print("\n-- 1. control: 50 Hz at the 1 kS/s dial, 100 ms/div --")
r, rebuilds, win = run_case(50.0, 925.0, 0.100)
good = sum(1 for v in r if abs(v - 50.0) < 0.5)
check(good == len(r) and rebuilds == 0,
      "R592: a visible window holding many cycles reads 50 Hz on every tick",
      "window %d samples, %d/%d good, %d rebuilds" % (win, good, len(r), rebuilds))

# ---------------------------------------------------------------------
# 2. THE BUG -- the visible window is shorter than one cycle
# ---------------------------------------------------------------------
print("\n-- 2. the failure: the same signal, a short timebase --")
r, rebuilds, win = run_case(50.0, 925.0, 0.001)
zeros = sum(1 for v in r if v == 0.0)
check(zeros > 0,
      "R592: at 1 ms/div the reading COLLAPSES TO ZERO -- C03 reproduced",
      "window %d samples (%.1f%% of a cycle), %d/%d ticks blank, %d rebuilds"
      % (win, 100.0 * win / (925.0 / 50.0), zeros, len(r), rebuilds))

check(rebuilds > 0,
      "R592: and the cause is AdaptStaleReference wiping the crossing ring",
      "%d rebuilds in 6 s" % rebuilds)

# ---------------------------------------------------------------------
# 3. the condition, swept -- window vs one signal period
# ---------------------------------------------------------------------
print("\n-- 3. the exact condition --")
rows = []
for spd in (0.0005, 0.001, 0.0018, 0.002, 0.005, 0.010, 0.050):
    r, rb, win = run_case(50.0, 925.0, spd)
    cycles = (10.0 * spd) * 50.0          # visible window in signal periods
    blank = sum(1 for v in r if v == 0.0)
    rows.append((spd, cycles, win, blank, len(r), rb))
    print("     %7.4f s/div  window %6.2f cycles (%4d samples)  "
          "blank %2d/%2d ticks  rebuilds %d"
          % (spd, cycles, win, blank, len(r), rb))

broken = [x for x in rows if x[3] > 0]
healthy = [x for x in rows if x[3] == 0]
# State only what was measured: every blanking window is strictly below
# one period, and the worst healthy window is at or below one period too,
# so the boundary is BRACKETED, not pinned. Do not claim a sharp edge the
# sweep did not resolve.
check(broken and healthy
      and max(x[1] for x in broken) < min(x[1] for x in healthy),
      "R592: blanking is confined to the SHORTEST windows and the two "
      "regimes are cleanly separated by window length",
      "blanks up to %.2f cycles; clean from %.2f cycles"
      % (max(x[1] for x in broken), min(x[1] for x in healthy)))

# ---------------------------------------------------------------------
# 4. it is NOT the sample rate -- the same window fails at 1 MS/s
# ---------------------------------------------------------------------
print("\n-- 4. the inventory blamed the dial; the dial is innocent --")
r_lo, rb_lo, win_lo = run_case(50.0, 925.0, 0.001)
r_hi, rb_hi, win_hi = run_case(50.0, 1.0e6, 0.001, seconds=2.0)
blank_lo = sum(1 for v in r_lo if v == 0.0)
blank_hi = sum(1 for v in r_hi if v == 0.0)
check(blank_lo > 0 and blank_hi > 0,
      "R592 (PRE-R629 ALGORITHM): the SAME 1 ms/div window blanked at "
      "925 S/s AND at 1 MS/s -- fixed in R629, measured there",
      "925 S/s: %d blank (%d samples) | 1 MS/s: %d blank (%d samples)"
      % (blank_lo, win_lo, blank_hi, win_hi))

check(rb_hi > rb_lo,
      "R592: a high rate feeds 1024 samples sooner, so it rebuilds MORE "
      "often -- the dial only changes the CADENCE, never the verdict",
      "rebuilds %d at 925 S/s vs %d at 1 MS/s" % (rb_lo, rb_hi))

# ---------------------------------------------------------------------
# 5. the real rate dependency: how long a blank LASTS
# ---------------------------------------------------------------------
print("\n-- 5. severity vs rate, MEASURED (not modelled) --")
# The adapt cadence is 1024 SAMPLES FED, so a FASTER rate reaches the
# check more often in wall-clock terms. Measure the blanking directly at
# each rate instead of predicting it.
sev = []
for rate in (925.0, 3700.0, 1.0e6):
    rr, rbb, ww = run_case(50.0, rate, 0.001, seconds=2.0)
    blanks = sum(1 for v in rr if v == 0.0)
    sev.append((rate, blanks, len(rr), rbb))
    print("     %9.0f S/s  window %6d samples  blank %3d/%3d ticks  "
          "rebuilds %4d  (adapt every %.4f s)"
          % (rate, ww, blanks, len(rr), rbb, ADAPT_CADENCE / rate))

lo = [x for x in sev if x[0] == 925.0][0]
hi = [x for x in sev if x[0] == 1.0e6][0]
check(hi[1] > lo[1] and hi[3] > lo[3],
      "R592 (THE INVENTORY IS WRONG ABOUT THE DIAL): this mechanism is "
      "STRICTLY WORSE at HIGH rates -- the low-rate dial suffers it LEAST, "
      "so the ring-wipe alone does NOT explain a low-rate complaint",
      "925 S/s: %d/%d blank, %d rebuilds | 1 MS/s: %d/%d blank, %d rebuilds"
      % (lo[1], lo[2], lo[3], hi[1], hi[2], hi[3]))

check(lo[1] * 10 < lo[2],
      "R592 (SCOPE LIMIT): at 925 S/s the blanking is a brief FLICKER, "
      "not the permanent dead reading the bench reported -- C03's "
      "persistent zero still has an UNFOUND cause",
      "only %d of %d ticks blank at the low-rate dial" % (lo[1], lo[2]))

# ---------------------------------------------------------------------
# 6. the fix's acceptance test: a window floor of one period
# ---------------------------------------------------------------------
print("\n-- 6. what a fix must satisfy --")
# A record window of at least ~2 signal periods removes every rebuild.
for cycles in (0.5, 0.9, 1.0, 2.0):
    spd = cycles / (10.0 * 50.0)
    r, rb, win = run_case(50.0, 925.0, spd)
    blank = sum(1 for v in r if v == 0.0)
    print("     window %.1f cycles -> %d blank ticks, %d rebuilds"
          % (cycles, blank, rb))

r2, rb2, win2 = run_case(50.0, 925.0, 2.0 / (10.0 * 50.0))
check(rb2 == 0 and all(abs(v - 50.0) < 0.5 for v in r2),
      "R592: a record window of TWO signal periods removes every rebuild "
      "and every blank -- the fix is a floor on the record window, not a "
      "change to the rate source",
      "%d rebuilds, %d readings all 50 Hz" % (rb2, len(r2)))

# ---------------------------------------------------------------------
# 7. THE BENCH'S ACTUAL REPORT -- the first-Run warm-up
# ---------------------------------------------------------------------
# R592 follow-up. Asked for the timebase, the bench corrected the report:
#   «همون لحظه که برای بار اول بخوایم ران بزنیم یک کمی طول میبره تا خودشو
#    بروز کنه ... مثل سافت‌استارت ... بار چندم که ران میزنم همه چیز دقیق
#    برای 50 هرتز»  -- "on the FIRST Run it takes a while to update, like
#   a soft start; by the next Run everything is exact for 50 Hz", and the
#   symptom named: «نوسان اولیه» -- an INITIAL TRANSIENT.
# So C03 is not a dead readout at all. It is settling time. Measure it.
#
# At Run the reference starts at the first sample and only WIDENS, so an
# input that begins away from its final swing leaves the reference stale,
# and only AdaptStaleReference can repair it -- every 1024 SAMPLES FED.
# That cadence is counted in samples, so the repair's wall-clock delay
# scales INVERSELY with the sample rate. This is the true low-rate
# asymmetry, and the one the bench actually felt.
print("\n-- 7. the first-Run warm-up, MEASURED --")


def warmup_seconds(rate_hz, sig_hz=50.0, sec_per_div=0.001, settle=0.25):
    """Time from Run to the first correct reading, with a realistic
    start: the input sits near zero for `settle` seconds (relay/coupling
    settling) and then the sine appears. Returns None if it never
    recovers within 8 s."""
    rec_window = int(math.ceil(rate_hz * 10.0 * sec_per_div))
    m = Running(rec_window)
    n = int(rate_hz * 8.0)
    quiet = int(rate_hz * settle)
    for i in range(n):
        if i < quiet:
            s = 0.02 * math.sin(2.0 * math.pi * 7.0 * i / rate_hz)
        else:
            j = i - quiet
            s = 1.0 * math.sin(2.0 * math.pi * sig_hz * j / rate_hz)
        m.add(s)
        if i > quiet and abs(m.frequency_hz(rate_hz) - sig_hz) < 0.5:
            return (i - quiet) / rate_hz
    return None


warm = []
for rate in (925.0, 3700.0, 1.0e6):
    w = warmup_seconds(rate)
    warm.append((rate, w))
    print("     %9.0f S/s  adapt cadence %7.4f s  ->  frequency appears "
          "%s after the signal starts"
          % (rate, ADAPT_CADENCE / rate,
             ("%.3f s" % w) if w is not None else "NEVER (>8 s)"))

w_lo = [x[1] for x in warm if x[0] == 925.0][0]
w_hi = [x[1] for x in warm if x[0] == 1.0e6][0]

# THIS MIRROR REFUTED ITS OWN AUTHOR. The hypothesis written directly
# above -- that the sample-counted adapt cadence makes the low-rate dial
# warm up slowly -- is WRONG, and the measurement says so: the low-rate
# dial settles in two signal periods, while the FAST rate is the one that
# never recovers. The prose above is kept exactly as it was written so
# the dead end stays visible; these checks record the real result.
check(w_lo is not None and w_lo <= 3.0 / 50.0,
      "R592 (HYPOTHESIS REFUTED): the low-rate dial does NOT warm up "
      "slowly -- it answers within TWO signal periods, so C03's "
      "'it didn't give me the frequency' is NOT the measurement engine",
      "925 S/s answers %.3f s after the signal starts (2 periods = "
      "%.3f s)" % (w_lo, 2.0 / 50.0))

check(w_hi is None,
      "R592 (THE DEFECT THAT WAS REAL -- CLOSED BY R629): at 1 MS/s with "
      "the same 1 ms/div the frequency NEVER appeared, because the ring "
      "was wiped every 1024 samples (1 ms), far faster than two 50 Hz "
      "periods can accumulate. This mirror still models the PRE-R629 "
      "algorithm on purpose, so this check measures the old defect and "
      "must keep passing; mirror_r629_c37_frequency_cell.py measures "
      "today's engine, where the reading appears on every tick",
      "no correct reading in 8 s of signal (pre-R629 algorithm)")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r592_lowrate_frequency: %d FAILED" % len(FAILURES))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r592_lowrate_frequency: all invariants hold")
print("=" * 70)
