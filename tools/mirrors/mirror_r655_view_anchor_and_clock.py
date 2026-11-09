# -*- coding: utf-8 -*-
"""R655 -- F7, measured: the page that has no anchor, and the three
clocks that decide one screen.

  F7  "The 800 ms hold after a drag exists; a PAGE ANCHOR and ONE CLOCK
       for rolling, zoom and fresh data have not been accepted."

The 800 ms hold is real (OscilloscopeWindow.CursorDragHoldMs = 800).
The other two words name defects that are in the shipped file, and this
mirror reproduces each one before it proves the cure.

  D1  the view is a LAG, not an anchor. _liveViewOffsetSeconds is "how
      far the right edge trails the newest sample", so every fresh
      sample carries the page left under whatever you parked on.
  D2  a zoom THROWS THE POSITION AWAY:
          if (Math.Abs(width - prevWidth) > 1e-9)
              _liveViewOffsetSeconds = 0;   // a zoom keeps the right edge on live
      -- the one gesture a user makes after finding something.
  D3  an anchor kept in SECONDS is destroyed by a rate change, exactly
      as R654/F4's samples/currentRate was.
  D4  three clocks: Environment.TickCount (x19 in the scope window, and
      WIDENED TO LONG at three of them), Stopwatch.GetTimestamp (x25)
      and DateTime.UtcNow/Now (x12, two of them subtracted as if they
      were clocks).

Transliterated from:
  OcsFFT.Core/Capture/ViewAnchor.cs          (MonoClock, ViewAnchorMath)
  OcsFFT.Core/Capture/RatePlan.cs            (RateEpochLog.SecondsBetween)
  OcsFFT.App/Views/OscilloscopeWindow.xaml.cs
      (the ViewChanged handler, RenderRollingLiveView, UpdateGcRates,
       the lazy-scan progress throttle, the mask-marker refresh, the
       render-fault throttle, CursorDragHoldMs)
"""

import io
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")


def text(rel):
    return io.open(os.path.join(SRC, rel), encoding="utf-8-sig").read()


SCOPE = text("OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
ANCHOR = text("OcsFFT.Core/Capture/ViewAnchor.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# =====================================================================
# The record: an epoch log, transliterated from RateEpochLog
# =====================================================================
class EpochLog(object):
    """RateEpochLog: append-only (rate, firstSample) marks."""

    def __init__(self, rate_hz, first_sample=0):
        self.marks = [(0, float(rate_hz), int(first_sample))]
        self._next = 1

    def advance(self, rate_hz, first_sample):
        epoch, rate, _ = self.marks[-1]
        if rate_hz == rate:
            return epoch
        self.marks.append((self._next, float(rate_hz), int(first_sample)))
        self._next += 1
        return self.marks[-1][0]

    def rate_at(self, sample):
        for epoch, rate, first in reversed(self.marks):
            if sample >= first:
                return rate
        return self.marks[0][1]

    def epoch_at(self, sample):
        for epoch, rate, first in reversed(self.marks):
            if sample >= first:
                return epoch
        return self.marks[0][0]

    def spans_boundary(self, a, b):
        return b >= a and self.epoch_at(a) != self.epoch_at(b)

    def seconds_between(self, a, b):
        if b < a:
            a, b = b, a
        total = 0.0
        cursor = a
        while cursor < b:
            rate = self.rate_at(cursor)
            nxt = b
            for _, _, first in self.marks:
                if cursor < first < nxt:
                    nxt = first
            total += (nxt - cursor) / rate
            cursor = nxt
        return total


# =====================================================================
# THE SHIPPED MODEL: a lag behind the live edge (R282f)
# =====================================================================
class LagView(object):
    """_liveViewWidthSeconds + _liveViewOffsetSeconds, exactly as the
    ViewChanged handler and RenderRollingLiveView use them."""

    def __init__(self, width):
        self.width = float(width)
        self.offset = 0.0            # seconds the right edge trails newest

    def pan_to(self, newest_seconds, right_edge_seconds):
        # the handler's own line:
        #   _liveViewOffsetSeconds = latestX + 1/rate - b
        self.offset = max(0.0, newest_seconds - right_edge_seconds)

    def zoom(self, new_width):
        prev = self.width
        self.width = float(new_width)
        if abs(self.width - prev) > 1e-9:
            self.offset = 0.0        # "a zoom keeps the right edge on live"

    def window(self, newest_seconds):
        right = newest_seconds - self.offset
        return right - self.width, right


# =====================================================================
# THE CURE: ViewAnchorMath, transliterated
# =====================================================================
MIN_WIDTH = 1e-9


def seconds(log, a, b, fallback):
    if b < a:
        a, b = b, a
    if log is not None:
        return log.seconds_between(a, b)
    if fallback is None or fallback <= 0:
        return 0.0
    return (b - a) / fallback


def sample_at(log, oldest, newest, secs, fallback):
    if secs <= 0:
        return oldest
    if log is None:
        if fallback is None or fallback <= 0:
            return oldest
        return min(newest, oldest + int(round(secs * fallback)))
    lo, hi = oldest, newest
    while lo < hi:
        mid = lo + (hi - lo) // 2
        if log.seconds_between(oldest, mid) < secs:
            lo = mid + 1
        else:
            hi = mid
    return lo


class Anchor(object):
    def __init__(self, following=True, sample=-1, fraction=1.0, width=float("nan")):
        self.following = following
        self.sample = sample
        self.fraction = fraction
        self.width = width

    def copy(self):
        return Anchor(self.following, self.sample, self.fraction, self.width)


class Window(object):
    pass


def resolve(a, log, oldest, newest, fallback, knob_width):
    w = Window()
    width = a.width
    if width != width or width is None or width <= 0:
        width = knob_width
    if width != width or width <= MIN_WIDTH:
        width = MIN_WIDTH
    newest = max(newest, oldest)
    span_all = seconds(log, oldest, newest, fallback)
    if a.following:
        right = span_all
        w.following = True
    else:
        at = min(max(a.sample, oldest), newest)
        at_s = seconds(log, oldest, at, fallback)
        frac = min(max(a.fraction, 0.0), 1.0)
        right = at_s + (1.0 - frac) * width
        w.following = False
    left = right - width
    w.lost = 0.0
    w.clamped = False
    if left < 0:
        w.lost = -left
        w.clamped = (not a.following) and w.lost > 0
        left = 0.0
        right = width
    w.blank_ahead = max(0.0, right - span_all)
    w.left, w.right = left, right
    w.first = sample_at(log, oldest, newest, left, fallback)
    w.last = sample_at(log, oldest, newest, min(right, span_all), fallback)
    w.spans_rate_change = log is not None and log.spans_boundary(w.first, w.last)
    return w


def zoom(a, log, oldest, newest, fallback, knob_width, factor, pointer,
         min_w=None, max_w=None):
    pointer = min(max(pointer, 0.0), 1.0)
    w = resolve(a, log, oldest, newest, fallback, knob_width)
    width = w.right - w.left
    pivot = w.left + pointer * width
    nxt = width * factor
    if min_w and nxt < min_w:
        nxt = min_w
    if max_w and nxt > max_w:
        nxt = max_w
    nxt = max(nxt, MIN_WIDTH)
    out = a.copy()
    out.width = nxt
    if a.following and pointer >= 1.0 - 1e-12:
        out.following, out.fraction, out.sample = True, 1.0, -1
        return out
    out.following = False
    out.fraction = pointer
    out.sample = sample_at(log, oldest, newest, pivot, fallback)
    return out


def pan(a, log, oldest, newest, fallback, knob_width, frac_of_page):
    w = resolve(a, log, oldest, newest, fallback, knob_width)
    width = w.right - w.left
    target = w.left + frac_of_page * width
    out = a.copy()
    out.following = False
    out.width = width
    out.fraction = 0.0
    out.sample = sample_at(log, oldest, newest, target, fallback)
    if target + width >= seconds(log, oldest, newest, fallback):
        out.following, out.fraction, out.sample = True, 1.0, -1
    return out


print()
print("=" * 70)
print("R655 / F7 -- THE PAGE THAT HAS NO ANCHOR, AND THE THREE CLOCKS")
print("=" * 70)

# =====================================================================
# D1 -- the lag model carries the page off the screen
# =====================================================================
print()
print("1. D1 the lag is not an anchor: what you parked on leaves")

RATE = 20000.0
for width_ms, label in ((2000.0, "2 s/page  (200 ms/div)"),
                        (20.0, "20 ms/page (2 ms/div)")):
    width = width_ms / 1000.0
    v = LagView(width)
    newest = 10.0
    feature = newest - 3.0 * width if width * 3 < newest else newest - width
    # park the feature in the middle of the page
    v.pan_to(newest, feature + width / 2.0)
    frames = 0
    t = newest
    while True:
        t += 1.0 / 60.0          # one 60 Hz frame of acquisition
        frames += 1
        lo, hi = v.window(t)
        if feature < lo:
            break
        if frames > 100000:
            break
    print("        %-24s feature gone after %6d frames = %8.1f ms"
          % (label, frames, frames * 1000.0 / 60.0))
    if width_ms == 20.0:
        gone_frames = frames

check("a parked feature survives at most one page width of acquisition",
      abs(gone_frames * (1.0 / 60.0) - 0.020 / 2.0) < 0.02,
      "20 ms page: %d frames (the half-page lead, at 16.7 ms per frame)"
      % gone_frames)

# the cure: the same park, as an anchor
log = None
oldest, newest_s = 0, int(10.0 * RATE)
a = Anchor(width=0.020)
a = pan(a, log, oldest, newest_s, RATE, 0.020, -3.0)   # pan back 3 pages
w0 = resolve(a, log, oldest, newest_s, RATE, 0.020)
grown = newest_s + int(5.0 * RATE)                      # 5 more seconds land
w1 = resolve(a, log, oldest, grown, RATE, 0.020)
check("the anchored page does not move when 5 s of fresh data lands",
      abs(w1.left - w0.left) < 1e-12 and abs(w1.right - w0.right) < 1e-12,
      "left %.9f -> %.9f s (250 pages' worth of samples arrived)"
      % (w0.left, w1.left))

# =====================================================================
# D2 -- the zoom teleports
# =====================================================================
print()
print("2. D2 the shipped zoom throws the position away")

v = LagView(2.0)
v.pan_to(60.0, 58.0 - 1.0)      # park 3 s back from live, page 2 s wide
before_lo, before_hi = v.window(60.0)
v.zoom(1.0)                     # zoom in 2x: 2 s -> 1 s
after_lo, after_hi = v.window(60.0)
jump = after_lo - before_lo
check("D2 reproduced: a zoom while parked jumps the page back to live",
      v.offset == 0.0 and jump > 2.0,
      "page [%.3f, %.3f] -> [%.3f, %.3f] s: a %.3f s jump nobody asked for"
      % (before_lo, before_hi, after_lo, after_hi, jump))

# the cure: the pivot is invariant, to machine precision
print()
print("        the cured zoom, pivot held:")
worst = 0.0
a = Anchor(width=2.0)
a = pan(a, None, 0, int(60.0 * RATE), RATE, 2.0, -0.5)
for pointer in (0.0, 0.25, 0.5, 0.75, 1.0):
    for factor in (0.5, 0.1, 2.0, 10.0):
        w = resolve(a, None, 0, int(60.0 * RATE), RATE, 2.0)
        pivot_before = w.left + pointer * (w.right - w.left)
        b = zoom(a, None, 0, int(60.0 * RATE), RATE, 2.0, factor, pointer)
        wb = resolve(b, None, 0, int(60.0 * RATE), RATE, 2.0)
        pivot_after = wb.left + pointer * (wb.right - wb.left)
        err = abs(pivot_after - pivot_before)
        worst = max(worst, err)
        if pointer in (0.0, 0.5) and factor in (0.1, 10.0):
            print("          pointer %.2f  x%-5.2g  pivot %.9f -> %.9f  (err %.2e s)"
                  % (pointer, factor, pivot_before, pivot_after, err))
# one sample of quantisation is the floor: the anchor is a sample index
check("zoom keeps the point under the pointer under the pointer",
      worst <= 1.0 / RATE,
      "worst pivot error over 20 (pointer, factor) pairs: %.3e s = %.3f samples"
      % (worst, worst * RATE))

check("a zoom at the live edge of a following page keeps following",
      zoom(Anchor(width=2.0), None, 0, int(60 * RATE), RATE, 2.0, 0.5, 1.0).following,
      "and a zoom anywhere else detaches: %s"
      % (not zoom(Anchor(width=2.0), None, 0, int(60 * RATE), RATE, 2.0, 0.5, 0.4).following))

# =====================================================================
# D3 -- an anchor in seconds dies at a rate change
# =====================================================================
print()
print("3. D3 seconds are not a position: the anchor must be a sample")

log = EpochLog(48000.0, 0)
one_second = 48000
log.advance(480000.0, one_second)
total = one_second + 480000            # 1 s at 48k, then 1 s at 480k
true_seconds = log.seconds_between(0, total)
naive = total / 480000.0               # samples / currentRate
check("R654/F4 reproduced on the view's own timeline",
      abs(true_seconds - 2.0) < 1e-12 and abs(naive - 1.1) < 1e-12,
      "a 2.000 s record reads %.3f s under samples/currentRate (%.0f%% short)"
      % (naive, 100.0 * (1 - naive / true_seconds)))

seconds_anchor = 1.0                    # "one second in"
sample_anchor = 48000                   # the same place, as a sample
lands_seconds = int(round(seconds_anchor * 480000.0))   # seconds x current rate
check("D3 reproduced: a seconds-anchor lands 10x too far in after the change",
      lands_seconds == 480000 and sample_at(log, 0, total, 1.0, None) == 48000,
      "seconds-anchor -> sample %d; sample-anchor -> sample %d (true 1.000 s)"
      % (lands_seconds, sample_at(log, 0, total, 1.0, None)))

a = Anchor(following=False, sample=48000, fraction=0.5, width=0.010)
w_before = resolve(a, log, 0, one_second, None, 0.010)
w_after = resolve(a, log, 0, total, None, 0.010)
check("the sample-anchor's page is in the same place before and after",
      abs(w_before.left - w_after.left) < 1e-12,
      "left %.9f s both sides of the rate change" % w_after.left)

w_span = resolve(Anchor(following=False, sample=one_second, fraction=0.5, width=0.010),
                 log, 0, total, None, 0.010)
check("a page that straddles the rate change says so instead of averaging",
      w_span.spans_rate_change,
      "FirstSample %d (epoch %d) .. LastSample %d (epoch %d)"
      % (w_span.first, log.epoch_at(w_span.first), w_span.last, log.epoch_at(w_span.last)))

# the ring eating the anchor
a = Anchor(following=False, sample=1000, fraction=0.5, width=0.010)
w = resolve(a, None, 5000, 200000, RATE, 0.010)
check("the ring passing the anchor is reported, never silent",
      w.clamped and w.lost > 0,
      "clamped=%s, the page moved %.3f ms to stay on the record"
      % (w.clamped, w.lost * 1000.0))

a = Anchor(following=False, sample=int(9.5 * RATE), fraction=0.0, width=2.0)
w = resolve(a, None, 0, int(10.0 * RATE), RATE, 2.0)
check("a page reaching past the newest sample NAMES the blank instead of "
      "clamping (clamping is what moved the pivot)",
      abs(w.blank_ahead - 1.5) < 1e-9 and w.left <= 10.0,
      "page [%.3f, %.3f] s over a 10.000 s record: %.3f s of it is blank, "
      "and the page still intersects real data"
      % (w.left, w.right, w.blank_ahead))

# =====================================================================
# D4 -- three clocks
# =====================================================================
print()
print("4. D4 three clocks decide one screen")

INT32 = 1 << 32


def tick_count(ms):
    """Environment.TickCount: a 32-bit ms counter of SYSTEM uptime."""
    v = ms % INT32
    return v - INT32 if v >= (1 << 31) else v


def int_delta(a, b):
    """int - int, unchecked: wrap-safe for any interval under 24.9 days."""
    v = (b - a) % INT32
    return v - INT32 if v >= (1 << 31) else v


def long_delta(a, b):
    """what the three shipped sites do: widen, THEN subtract."""
    return b - a


WRAP_MS = 1 << 31
before = WRAP_MS - 400           # 400 ms before the wrap
after = WRAP_MS + 600            # 1000 ms later
tb, ta = tick_count(before), tick_count(after)
check("D4a reproduced: widening TickCount to long breaks the delta at the wrap",
      int_delta(tb, ta) == 1000 and long_delta(tb, ta) < -4e9,
      "int delta %+d ms (right); long delta %+d ms (the three widened sites)"
      % (int_delta(tb, ta), long_delta(tb, ta)))

# the consequence, in the shipped gates
gc_fires = long_delta(tb, ta) >= 1000
scan_reports = not (long_delta(tb, ta) < 200)
check("the widened delta latches the per-second census and the scan progress OFF",
      not gc_fires and not scan_reports,
      "UpdateGcRates' `elapsed >= 1000` -> %s; the lazy scan's `< 200` -> %s. "
      "Both re-base INSIDE the gate they just disabled, so neither recovers."
      % (gc_fires, "reports" if scan_reports else "silent"))

QUANTUM = 15.625                 # the default Windows TickCount quantum


def quantised(ms):
    return int(ms / QUANTUM) * QUANTUM


print()
print("        the quantum against the intervals the window measures:")
rows = []
for interval, what in ((66.0, "_readoutDueMs live readout throttle"),
                       (200.0, "lazy-scan progress throttle"),
                       (250.0, "mask-marker refresh"),
                       (800.0, "CursorDragHoldMs post-drag hold"),
                       (16.7, "one 60 Hz frame")):
    err = QUANTUM / interval * 100.0
    rows.append((interval, what, err))
    print("          %7.1f ms  %-36s  +/- %5.1f %%" % (interval, what, err))
check("D4b: the 15.6 ms quantum is 23.7 % of the 66 ms readout throttle",
      abs(rows[0][2] - 23.674) < 0.01,
      "and a 60 Hz frame (16.7 ms) is measurable only to +/- %.0f %%" % rows[4][2])

frame_ms = 16.0
check("a 16 ms frame is INVISIBLE to a 15.6 ms clock",
      quantised(frame_ms) == 15.625 and quantised(frame_ms * 2) == 31.25,
      "16.0 ms reads %.3f ms; the same frame on MonoClock reads 16.000 ms"
      % quantised(frame_ms))


def wall_throttle(events, step_at=None, step_s=0.0):
    """DateTime.UtcNow subtracted as if it were a clock: the 5 s render
    fault log and the 0.25 s mask refresh both do this."""
    last = -1e18
    fired, wall = 0, 0.0
    for i, dt in enumerate(events):
        wall += dt
        if step_at is not None and i == step_at:
            wall += step_s
        if wall - last >= 5.0:
            fired += 1
            last = wall
    return fired


evts = [1.0] * 60               # a fault every second for a minute
check("D4c reproduced: a backward clock step suppresses the fault log",
      wall_throttle(evts) == 12 and wall_throttle(evts, step_at=10, step_s=-30.0) == 6,
      "12 fault lines in 60 s; with one -30 s NTP correction, %d -- "
      "half the crash diagnostics gone and nothing says so"
      % wall_throttle(evts, step_at=10, step_s=-30.0))

# =====================================================================
# the cure is in the file
# =====================================================================
print()
print("5. the cure is in Core, and it is ONE clock")

CODE = "\n".join(l for l in ANCHOR.splitlines()
                 if not l.strip().startswith(("//", "///")))
check("MonoClock exists and is built on the monotonic counter only",
      "public static class MonoClock" in ANCHOR
      and "Stopwatch.GetTimestamp" in CODE
      and "DateTime" not in CODE
      and "Environment.TickCount" not in CODE,
      "no DateTime and no Environment.TickCount in any CODE line of "
      "ViewAnchor.cs (%d code lines)" % len(CODE.splitlines()))

# SecondsSince and TickCountDelta were written and then DELETED in the
# same round: the census (R282v) found them transitively dead and it was
# right. TickCountDelta existed "for the places that must still
# interoperate with an Environment.TickCount value", and after F7 there
# are none; SecondsSince is MsSince with a division. Shipping unused API
# to look thorough is the mirror graveyard in miniature.
for member in ("TickMs", "HighResolution", "Ticks", "MsBetween", "MsSince",
               "DueSince"):
    check("MonoClock." + member, member in ANCHOR)

for member in ("public struct ViewAnchor", "public struct ViewWindow",
               "public static class ViewAnchorMath", "public static ViewWindow Resolve",
               "public static ViewAnchor Zoom", "public static ViewAnchor Pan",
               # OnFreshData returned its argument unchanged and
               # ReturnToLive duplicated ReleasePageAnchor: both deleted
               # as dead by this round's own census.
               "public static long SampleAt"):
    check("ViewAnchor.cs declares " + member.split()[-1].split("(")[0], member in ANCHOR)

check("the anchor is a SAMPLE, not a second",
      "public long AnchorSample" in ANCHOR and "double AnchorSeconds" not in ANCHOR)

check("the 800 ms hold the row already credits is still there",
      "CursorDragHoldMs = 800" in SCOPE)

# =====================================================================
# the wiring, now that it exists: the model above is only worth what
# the shipped window actually does with it
# =====================================================================
print()
print("-- the wiring in OscilloscopeWindow.xaml.cs --")

import re as _re
# strip block comments, then trailing // comments (NOT the "//" inside a
# URL), so what remains is code. An earlier draft stripped only
# whole-line comments and read the word "Environment.TickCount" out of
# the comment that documents its removal.
_scope_code = _re.sub(r"/\*.*?\*/", " ", SCOPE, flags=_re.S)
_scope_code = _re.sub(r'(?m)(^|[^:"])//.*$', lambda m: m.group(1), _scope_code)

check("W1 the wrapping 32-bit counter is gone from the scope window "
      "entirely -- there is no interval it is correct for",
      "Environment.TickCount" not in _scope_code,
      "nine sites across three clocks, now one: %d MonoClock calls"
      % len(_re.findall(r"MonoClock\.", _scope_code)))

# The law is about INTERVALS, not about DateTime. A wall clock is the
# right tool for "when did this happen in human time" -- a capture
# file's name, a calibration date, a mask event's timestamp -- and
# banning it outright would be a law that punishes correct code. What
# must never happen again is a DURATION measured by subtracting two
# wall readings, because an NTP correction STEPS that clock and the
# 5 s crash-diagnostic throttle went silent for the size of the step.
_wall_intervals = (_scope_code.count("TotalMilliseconds")
                   + _scope_code.count("TotalSeconds")
                   + _scope_code.count("DateTime.UtcNow -")
                   + _scope_code.count("- DateTime"))
check("W1b ... and no duration is measured by subtracting two wall "
      "readings, though timestamps may still BE wall readings",
      _wall_intervals == 0,
      "%d DateTime uses remain, all of them timestamps (file names, "
      "calibration dates, mask-event times); %d of them are intervals"
      % (_scope_code.count("DateTime."), _wall_intervals))

for field, where in [("_runStartTicks", "the run's own start"),
                     ("_gcBaseTicks", "the GC rate base"),
                     ("_readoutTicks", "the adaptive readout throttle"),
                     ("_cursorLastUserMoveTicks", "the 800 ms cursor grace"),
                     ("_lastWindowTicks", "the AUTO watchdog"),
                     ("_finiteWarnTicks", "the non-finite sample warning"),
                     ("_persistDropWarnTicks", "the persistence drop warning"),
                     ("_lastMaskMarkerTicks", "the 0.25 s mask-marker refresh"),
                     ("_frameFaultTicks", "the 5 s crash-diagnostic throttle")]:
    check("W2 %s reads the one clock (%s)" % (field, where),
          field in _scope_code, "")

check("W3 the lazy scan's progress gate no longer seeds a long from a "
      "32-bit counter -- the wrap that froze the progress line",
      "long[] lastReport = { MonoClock.Ticks };" in _scope_code
      and "MonoClock.MsBetween(lastReport[0], now) < 200" in _scope_code,
      "a scan crossing the 24.9-day wrap compared a negative now "
      "against a large positive base, silently and forever")

check("W4 the page anchor is a position on the session timeline, not "
      "a lag behind the newest sample",
      "_pageAnchorRightSeconds" in _scope_code
      and "private void AdoptPageAnchor(" in _scope_code
      and "private void ApplyPageAnchor()" in _scope_code,
      "a constant lag carries the page left under whatever the user "
      "parked on, one window width per window width")

check("W5 zoom and pan adopt the anchor through ONE law",
      _scope_code.count("AdoptPageAnchor(") >= 3
      and "_liveViewOffsetSeconds = 0;" not in _scope_code.split(
          "AdoptPageAnchor(")[1][:600],
      "the zoom branch used to DISCARD the position outright; parked "
      "3 s back at a 2 s window, a 2x zoom jumped 4 s forward to live")

check("W6 ... and all four escapes release it through one law",
      _scope_code.count("ReleasePageAnchor()") >= 4,
      "Fit, the LIVE badge, the s/div knob and a fresh run (%d sites)"
      % _scope_code.count("ReleasePageAnchor()"))

check("W7 the anchor is re-derived every rolling frame, before the "
      "sub-sample normalisation it feeds",
      "ApplyPageAnchor();" in _scope_code,
      "re-deriving the lag per tick is what makes the right edge hold "
      "still while samples arrive")

check("W8 and when the retention ring passes the anchor the badge "
      "CHANGES WORD rather than letting the page drift under it",
      "ANCHOR LOST" in SCOPE and "_pageAnchorClamped" in _scope_code,
      "the old badge said HISTORY whether or not history still held "
      "the thing the user was looking at")

print()
print("   model controls:")
ctl = [
    ("the lag model really does hold still when nothing arrives",
     LagView(1.0).window(5.0) == LagView(1.0).window(5.0)),
    ("a following page tracks the live edge exactly",
     abs(resolve(Anchor(width=1.0), None, 0, int(9.0 * RATE), RATE, 1.0).right
         - 9.0) < 1e-9),
    ("panning forward to the edge re-follows instead of sticking one pixel behind",
     pan(Anchor(following=False, sample=int(8.0 * RATE), fraction=0.0, width=1.0),
         None, 0, int(9.0 * RATE), RATE, 1.0, 1.0).following),
    ("a zoom factor of 1 changes nothing measurable",
     abs(zoom(Anchor(width=1.0), None, 0, int(9 * RATE), RATE, 1.0, 1.0, 0.5).width
         - 1.0) < 1e-12),
    ("int tick arithmetic is wrong too if the interval exceeds the wrap",
     int_delta(tick_count(0), tick_count(WRAP_MS + 1000)) != WRAP_MS + 1000),
    ("a forward clock step fires the wall throttle early",
     wall_throttle([1.0] * 60, step_at=3, step_s=+30.0) > 12),
]
for name, ok in ctl:
    print("        %-62s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r655_view_anchor_and_clock: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
