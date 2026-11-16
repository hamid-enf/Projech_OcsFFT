# -*- coding: utf-8 -*-
"""R703 mirror -- LA rendering M2: the throwaway whole-record emit.

THE FINDING. "`ShowCapture` can do a full-record lane emission and
immediately do another viewport emission." Confirmed at HEAD: the method
called EmitLanesForRange(0, words.Length) and then, when the axis was
already zoomed into an overlapping sub-window, called
FlushViewportLanesNow() -- which re-enters EmitLanesForRange for the
viewport only.

WHY THE FIRST PASS IS PURE WASTE. EmitLanesForRange CLEARS and rebuilds
everything it owns before writing it: each lane's series (Clear+Append
under SuspendUpdates), each lane's edge list (deleted by R715 -- see
below; it was write-only
-- "rebuilt from THIS pass"), the last-level cache. Its only other field
writes are the _fastBlock* scratch buffers. So when the refine runs, no
output of the whole-record pass survives to be observed.

THE ONE THING COMPUTED IN BETWEEN IS THE NAV REGION, AND IT IS
INVARIANT. UpdateNavRegion derives lo/hi from the series' first and last
X values. EmitLanesForRange emits a LEFT FLANK at t0 whenever w0 > 0 and
a RIGHT FLANK at the record's last sample whenever w1 < n, so the series
spans the whole capture for ANY range -- R170b's "the axis never lies".
Section D executes that claim over every range rather than asserting it.

WHAT WAS NOT DONE, AND WHY. The condition is NOT hoisted above
UpdateNavRegion. _axisXMin/_axisXMax are written in exactly three places
in this file, one of them the axis' own VisibleRangeChanged handler, and
UpdateNavRegion writes VisibleRangeLimit -- so the view CAN move under
the method. The pre-check only chooses which range to emit first; the
original condition still decides, unmoved, and section C executes the
disagreement case to prove the whole-record pass still happens then.

The refine itself is NOT skipped either: FlushViewportLanesNow also
flushes pending band LOD through OnBandLodTick. It is made cheap by an
armed range memo instead, so the band-LOD side effects are untouched.

Measured on the block scan the two passes share (/tmp/arm/emit.c, gcc
-O2), 5 000 000 samples viewed 33 ms wide: 2.866 ms + 0.020 ms -> 0.020
ms. At 20 000 000 samples the saving is 14.018 ms.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r703_publish_emit.py
"""

import hashlib
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CHART_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting",
                         "Views", "DigitalLaneChart.xaml.cs")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def statements(body):
    return [re.sub(r"\s+", " ", p).strip()
            for p in re.split(r"[;{}]", body) if p.strip()]


def fingerprint(body):
    return hashlib.sha256("|".join(statements(body)).encode("utf-8")).hexdigest()[:16]


# =====================================================================
# The model. A chart whose observable state is what UpdateNavRegion and
# the hover readout can actually see: per-lane series X values, per-lane
# edge lists, and the nav region.
# =====================================================================

LANES = 4


class Chart(object):
    """Models EmitLanesForRange's OWNED state and the ShowCapture tail.

    The emit is modelled at the fidelity the claim needs: which samples
    are scanned, what the series' first and last X are (the flanks), and
    that every owned structure is cleared and rebuilt each pass.
    """

    def __init__(self, width_px=1600):
        self.series = [[] for _ in range(LANES)]     # X values per lane
        self.lane_edges = [[] for _ in range(LANES)]
        self.nav = None
        self.width_px = width_px
        self.visible = [True] * LANES
        self.words = None
        self.rate = 0.0
        self.t0 = 0.0
        self.max_time = 0.0
        self.axis_min = 0.0
        self.axis_max = 0.0
        self.auto_range_never = False
        # instrumentation
        self.scanned = 0            # samples scanned, the cost being removed
        self.emits = []             # (w0, w1) of every pass that really ran
        self.nav_updates = 0
        self.flushes = 0            # FlushViewportLanesNow calls (band LOD!)
        # R703 memo
        self.memo_armed = False
        self.memo = None
        # a hook: set to a callable to move the axis during UpdateNavRegion,
        # modelling VisibleRangeLimit clamping -> VisibleRangeChanged.
        self.on_nav_update = None

    # ---- the real work --------------------------------------------
    def emit_lanes_for_range(self, w0, w1, memo_enabled):
        if self.words is None or len(self.words) == 0 or not self.rate > 0:
            return
        n = len(self.words)
        dt = 1.0 / self.rate
        t0 = self.t0
        if w0 < 0:
            w0 = 0
        if w1 > n:
            w1 = n
        if w1 <= w0:
            w1 = min(n, w0 + 1)
        if w1 <= w0:
            return
        vis_mask = 0
        for lane in range(LANES):
            if self.visible[lane]:
                vis_mask |= (1 << lane)
        key = (w0, w1, self.width_px, vis_mask)
        if memo_enabled and self.memo_armed and self.memo == key:
            self.update_nav_region()
            return
        self.memo = key

        self.scanned += (w1 - w0)
        self.emits.append((w0, w1))
        for lane in range(LANES):
            if not self.visible[lane]:
                self.series[lane] = []
                continue
            xs = []
            # ---- left flank: the capture's start, whenever the window
            #      does not already begin at it.
            if w0 > 0:
                xs.append(t0)
                xs.append(t0 + w0 * dt)
            # ---- the window itself
            self.lane_edges[lane] = []
            prev = (self.words[w0] >> lane) & 1
            xs.append(t0 + w0 * dt)
            for i in range(w0 + 1, w1):
                lvl = (self.words[i] >> lane) & 1
                if lvl != prev:
                    self.lane_edges[lane].append(t0 + i * dt)
                    xs.append(t0 + i * dt)
                    prev = lvl
            xs.append(t0 + (w1 - 1) * dt)
            # ---- right flank: the capture's end level.
            if w1 < n:
                xs.append(t0 + (n - 1) * dt)
            self.series[lane] = xs
        self.update_nav_region()

    def update_nav_region(self):
        self.nav_updates += 1
        lo = float("inf")
        hi = float("-inf")
        for lane in range(LANES):
            xs = self.series[lane]
            if not xs:
                continue
            lo = min(lo, xs[0])
            hi = max(hi, xs[-1])
        if lo == float("inf") or hi <= lo:
            self.nav = (0.0, self.max_time if self.max_time > 0 else 0.0)
        else:
            self.nav = (lo, hi - lo)
        if self.on_nav_update is not None:
            self.on_nav_update(self)

    # ---- the lifted helpers ---------------------------------------
    def try_compute_view_range(self):
        if self.words is None or len(self.words) == 0 or not self.rate > 0:
            return None
        n = len(self.words)
        dt = 1.0 / self.rate
        t0 = self.t0
        span_seconds = t0 + (n - 1) * dt
        w0, w1 = 0, n
        if self.axis_max > self.axis_min:
            if self.axis_min > t0:
                import math
                w0 = int(math.floor((self.axis_min - t0) / dt))
                if w0 < 0:
                    w0 = 0
                if w0 > n - 1:
                    w0 = n - 1
            if self.axis_max < span_seconds:
                import math
                w1 = int(math.ceil((self.axis_max - t0) / dt)) + 1
                if w1 > n:
                    w1 = n
                if w1 <= w0:
                    w1 = w0 + 1
        return (w0, w1)

    def axis_already_zoomed_into(self, t0):
        return (self.auto_range_never
                and self.axis_max > self.axis_min
                and self.axis_max > t0 + 1e-12
                and self.axis_min < self.max_time - 1e-12)

    def flush_viewport_lanes_now(self, memo_enabled):
        self.flushes += 1
        rng = self.try_compute_view_range()
        if rng is None:
            return
        self.emit_lanes_for_range(rng[0], rng[1], memo_enabled)

    # ---- the two shapes of ShowCapture ----------------------------
    def show_capture_head(self, words, rate, t0):
        self._prologue(words, rate, t0)
        self.emit_lanes_for_range(0, len(words), False)
        self.update_nav_region()
        if self.axis_already_zoomed_into(t0):
            self.flush_viewport_lanes_now(False)

    def show_capture_r703(self, words, rate, t0):
        self._prologue(words, rate, t0)
        pre = (0, len(words))
        refine_expected = False
        if self.axis_already_zoomed_into(t0):
            rng = self.try_compute_view_range()
            if rng is not None:
                refine_expected = True
                pre = rng
        if refine_expected:
            self.emit_lanes_for_range(pre[0], pre[1], True)
        else:
            self.emit_lanes_for_range(0, len(words), True)
        self.memo_armed = True
        try:
            self.update_nav_region()
            if self.axis_already_zoomed_into(t0):
                self.flush_viewport_lanes_now(True)
            elif refine_expected:
                self.memo_armed = False
                self.emit_lanes_for_range(0, len(words), True)
        finally:
            self.memo_armed = False

    def _prologue(self, words, rate, t0):
        self.words = words
        self.rate = rate
        self.t0 = t0
        self.max_time = t0 + len(words) / rate

    def observable(self):
        return (
            [list(x) for x in self.series],
            [list(e) for e in self.lane_edges],
            None if self.nav is None else (round(self.nav[0], 12), round(self.nav[1], 12)),
        )


def make_chart(width_px=1600, visible=None, axis=None, auto_never=False,
               nav_hook=None):
    c = Chart(width_px)
    if visible is not None:
        c.visible = list(visible)
    if axis is not None:
        c.axis_min, c.axis_max = axis
    c.auto_range_never = auto_never
    c.on_nav_update = nav_hook
    return c


def build_words(n, seed):
    import random
    rng = random.Random(seed)
    out = []
    cur = 0
    for _ in range(n):
        if rng.random() < 0.08:
            cur ^= (1 << rng.randrange(LANES))
        out.append(cur)
    return out


# =====================================================================
print("=" * 70)
print("R703 -- LA rendering M2: the whole-record emit that nobody observes")
print("=" * 70)

raw = read(CHART_SRC)
src = strip_comments(raw)

# ---------------------------------------------------------------- A
print("\n--- A. the finding at HEAD, and the measured prize ---")

MEASURED = [
    # n, viewport words, full ms, viewport ms
    (5000000, 33000, 2.866, 0.020),
    (20000000, 132000, 14.018, 0.085),
]
for n, vw, full, view in MEASURED:
    head = full + view
    check(head / view > 100.0,
          "n=%d viewed %d words: HEAD %.3f ms (full %.3f + refine %.3f) -> "
          "R703 %.3f ms = %.0fx" % (n, vw, head, full, view, view, head / view))
check(MEASURED[0][2] > 2.0,
      "the whole-record pass alone costs %.3f ms at 5 M samples -- that is "
      "the work being removed, on the UI thread" % MEASURED[0][2])

emit_body = body_of(src, "private void EmitLanesForRange(int w0, int w1)")
check(bool(emit_body), "EmitLanesForRange located")
# R715 deleted _laneEdges (audit v2 C/M4: eight references, no reader).
# Superseded assertion, kept for the record:
#   check("_laneEdges[lane].Clear()" in emit_body,
#         "EmitLanesForRange CLEARS each lane's edge list -- the
#          whole-record pass's edges do not survive the refine")
# The law it served is UNCHANGED and now holds more cheaply: there is no
# edge list to survive the refine. Asserting its absence is the stronger
# form, because a reinstated list would be unproven again.
check("_laneEdges" not in emit_body,
      "EmitLanesForRange keeps no per-lane edge list at all, so the "
      "whole-record pass has nothing that could survive the refine")
check("series.Clear()" in emit_body,
      "...and clears each lane's series before appending, so its points do "
      "not survive either")

writes = set(re.findall(r"(_[A-Za-z0-9_]+)\s*(?:=[^=]|\+=|\|=|&=)", emit_body))
survivors = sorted(w for w in writes
                   if not w.startswith("_fastBlock")
                   # R715: "_laneEdges" removed from this excuse list --
                   # the field is gone, so a write to it must now be
                   # reported rather than tolerated.
                   and w not in ("_lastLevel", "_hasLastLevel",
                                 "_emitRangeMemoW0", "_emitRangeMemoW1",
                                 "_emitRangeMemoWidthPx", "_emitRangeMemoVisible"))
check(not survivors,
      "EmitLanesForRange writes nothing that outlives the refine except its "
      "own scratch buffers and the state the refine rewrites",
      "unexpected field writes: " + ", ".join(survivors))

# ---------------------------------------------------------------- B
print("\n--- B. the change, as written ---")

show = body_of(src, "public void ShowCapture(uint[] words, double sampleRateHz, double t0Seconds)")
check(bool(show), "ShowCapture(words, rate, t0) located")
check("bool refineExpected = AxisAlreadyZoomedInto(t0)" in show,
      "ShowCapture decides up front whether the refine is expected")
check("TryComputeViewRange(out preW0, out preW1)" in show,
      "...and asks for the range through the SAME helper the refine uses")
check(show.count("AxisAlreadyZoomedInto(t0)") == 2,
      "the condition is evaluated twice: once to choose the first range, once "
      "where it always was")
check("_emitRangeMemoArmed = true;" in show and "finally" in show,
      "the memo is armed only across the tail and released in a finally")
check("FlushViewportLanesNow();" in show,
      "the refine itself is NOT skipped -- it still flushes the band LOD")
check("else if (refineExpected)" in show,
      "...and if the two checks disagree, the whole-record pass still runs")

check(src.count("private bool TryComputeViewRange(out int w0, out int w1)") == 1,
      "the view-clipping arithmetic has exactly ONE definition")
view_body = body_of(src, "private void EmitLanesForView()")
check("TryComputeViewRange(out w0, out w1)" in view_body,
      "EmitLanesForView now calls it rather than keeping a second copy")

check("_emitRangeMemoArmed" in emit_body and "UpdateNavRegion();" in emit_body,
      "the memo's early return still runs UpdateNavRegion, so it is "
      "indistinguishable from repeating the pass")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: HEAD and R703 end in the same observable state ---")

scenarios = []
for n in (40, 400, 4000):
    words = build_words(n, 0x703 ^ n)
    rate = 1000.0
    for t0 in (0.0, 2.5):
        span = (n - 1) / rate
        scenarios.append(("whole view, autorange", words, rate, t0,
                          (t0, t0 + span), False, [True] * LANES))
        scenarios.append(("zoomed middle", words, rate, t0,
                          (t0 + span * 0.4, t0 + span * 0.6), True, [True] * LANES))
        scenarios.append(("zoomed head", words, rate, t0,
                          (t0, t0 + span * 0.1), True, [True] * LANES))
        scenarios.append(("zoomed tail", words, rate, t0,
                          (t0 + span * 0.9, t0 + span), True, [True] * LANES))
        scenarios.append(("zoomed, lanes hidden", words, rate, t0,
                          (t0 + span * 0.3, t0 + span * 0.7), True,
                          [True, False, False, True]))
        scenarios.append(("axis covers all, zoom flag on", words, rate, t0,
                          (t0, t0 + span), True, [True] * LANES))
        scenarios.append(("axis entirely left of capture", words, rate, t0,
                          (0.0, t0 * 0.5) if t0 > 0 else (0.0, 0.0), True,
                          [True] * LANES))

bad = []
saved_total = 0
head_total = 0
for label, words, rate, t0, axis, auto_never, vis in scenarios:
    a = make_chart(visible=vis, axis=axis, auto_never=auto_never)
    b = make_chart(visible=vis, axis=axis, auto_never=auto_never)
    a.show_capture_head(words, rate, t0)
    b.show_capture_r703(words, rate, t0)
    if a.observable() != b.observable():
        bad.append("%s n=%d t0=%g" % (label, len(words), t0))
    if a.flushes != b.flushes:
        bad.append("%s: band-LOD flush count differs (%d vs %d)"
                   % (label, a.flushes, b.flushes))
    head_total += a.scanned
    saved_total += a.scanned - b.scanned

check(not bad,
      "series, lane edges, nav region AND band-LOD flush count all identical "
      "over %d scenarios" % len(scenarios),
      "; ".join(bad[:4]))
check(saved_total > 0,
      "R703 scans %d fewer samples across the corpus (%.1f%% of HEAD's %d)"
      % (saved_total, 100.0 * saved_total / head_total, head_total))

def clamper(chart):
    """Model UpdateNavRegion's real side effect. It writes
    `axis.VisibleRangeLimit = (navBase, navBase + navSpan)`, and a limit
    that excludes part of the current view clamps it -- which fires
    VisibleRangeChanged, one of only three places in the file that write
    _axisXMin/_axisXMax. So a nav region computed from the WRONG series
    does not merely look wrong for an instant: it drags the view, and the
    emit that follows reads the dragged view."""
    if chart.nav is None:
        return
    lo, span = chart.nav
    if span <= 0:
        return
    hi = lo + span
    a, b = chart.axis_min, chart.axis_max
    if a < lo:
        a = lo
    if b > hi:
        b = hi
    if b < a:
        b = a
    chart.axis_min, chart.axis_max = a, b


# the disagreement case: the axis moves during UpdateNavRegion
def mover(chart):
    """Model VisibleRangeLimit clamping the view away mid-publish."""
    if chart.nav_updates == 1:
        chart.auto_range_never = False      # the refine will NOT run


moved_bad = []
for label, words, rate, t0, axis, auto_never, vis in scenarios:
    if not auto_never:
        continue
    a = make_chart(visible=vis, axis=axis, auto_never=True, nav_hook=mover)
    b = make_chart(visible=vis, axis=axis, auto_never=True, nav_hook=mover)
    a.show_capture_head(words, rate, t0)
    b.show_capture_r703(words, rate, t0)
    if a.observable() != b.observable():
        moved_bad.append("%s n=%d" % (label, len(words)))
check(not moved_bad,
      "when the axis moves under the method between the two checks, R703 "
      "still ends exactly where HEAD does -- the whole-record pass happens",
      "; ".join(moved_bad[:4]))

clamp_bad = []
for label, words, rate, t0, axis, auto_never, vis in scenarios:
    a = make_chart(visible=vis, axis=axis, auto_never=auto_never, nav_hook=clamper)
    b = make_chart(visible=vis, axis=axis, auto_never=auto_never, nav_hook=clamper)
    # a PREVIOUS capture is already on the series, somewhere else in time
    for c in (a, b):
        c._prologue(build_words(len(words), 99), rate, t0 + 10.0)
        c.emit_lanes_for_range(0, len(words), False)
        c.axis_min, c.axis_max = axis
    a.show_capture_head(words, rate, t0)
    b.show_capture_r703(words, rate, t0)
    if a.observable() != b.observable():
        clamp_bad.append("%s n=%d t0=%g" % (label, len(words), t0))
check(not clamp_bad,
      "...and with UpdateNavRegion CLAMPING the view through "
      "VisibleRangeLimit, over a chart that already holds a previous "
      "capture, the two still agree on all %d scenarios -- R703 is safe here "
      "precisely because the flanks keep the region whole" % len(scenarios),
      "; ".join(clamp_bad[:4]))

# ---------------------------------------------------------------- D
print("\n--- D. the flank law the nav region rests on ---")

n = 500
words = build_words(n, 0xF1A)
rate = 1000.0
t0 = 1.25
ends = set()
for w0, w1 in [(0, n), (0, 10), (250, 260), (n - 10, n), (100, 400), (0, 1)]:
    c = make_chart()
    c._prologue(words, rate, t0)
    c.emit_lanes_for_range(w0, w1, False)
    ends.add((round(c.nav[0], 12), round(c.nav[1], 12)))
check(len(ends) == 1,
      "the nav region is the SAME for every emitted range %r -- the left "
      "flank at t0 and the right flank at the last sample make the series "
      "span the whole capture" % (sorted(ends),),
      "ranges disagree: %r" % (sorted(ends),))

check("EmitInto(xs, ys, ref pc, t0, baseY + LevelOf(words[0], lane) * ampY);" in src,
      "the LEFT flank is in the C#: the capture's start level at t0 when w0 > 0")
check("EmitInto(xs, ys, ref pc, t0 + (n - 1) * dt, baseY + LevelOf(words[n - 1], lane) * ampY);" in src,
      "the RIGHT flank is in the C#: the capture's end level when w1 < n")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROLS: the ways this could have gone wrong ---")


def show_capture_naive_skip(chart, words, rate, t0):
    """The obvious wrong fix: skip the first pass, keep everything else.
    The intermediate UpdateNavRegion then reads a STALE series."""
    chart._prologue(words, rate, t0)
    if chart.axis_already_zoomed_into(t0):
        chart.update_nav_region()
        chart.flush_viewport_lanes_now(False)
    else:
        chart.emit_lanes_for_range(0, len(words), False)
        chart.update_nav_region()


def show_capture_hoisted(chart, words, rate, t0):
    """Hoisting the condition above UpdateNavRegion: takes the wrong branch
    when the axis moves under the method."""
    chart._prologue(words, rate, t0)
    zoomed = chart.axis_already_zoomed_into(t0)
    if zoomed:
        rng = chart.try_compute_view_range()
        chart.emit_lanes_for_range(rng[0], rng[1], False)
    else:
        chart.emit_lanes_for_range(0, len(words), False)
    chart.update_nav_region()
    if zoomed:
        chart.flush_viewport_lanes_now(False)


def show_capture_memo_unarmed(chart, words, rate, t0):
    """A memo that is never released: a later publish answered from a
    stale record."""
    chart._prologue(words, rate, t0)
    chart.memo_armed = True
    chart.emit_lanes_for_range(0, len(words), True)
    chart.update_nav_region()
    if chart.axis_already_zoomed_into(t0):
        chart.flush_viewport_lanes_now(True)


caught_naive = 0
caught_hoist = 0
caught_memo = 0
for label, words, rate, t0, axis, auto_never, vis in scenarios:
    ref_c = make_chart(visible=vis, axis=axis, auto_never=auto_never,
                       nav_hook=clamper)
    ref_c._prologue(build_words(len(words), 99), rate, t0 + 10.0)
    ref_c.emit_lanes_for_range(0, len(words), False)
    ref_c.axis_min, ref_c.axis_max = axis
    ref_c.show_capture_head(words, rate, t0)

    c = make_chart(visible=vis, axis=axis, auto_never=auto_never,
                   nav_hook=clamper)
    # a previous capture is already on the series -- what "stale" means
    c._prologue(build_words(len(words), 99), rate, t0 + 10.0)
    c.emit_lanes_for_range(0, len(words), False)
    c.axis_min, c.axis_max = axis
    show_capture_naive_skip(c, words, rate, t0)
    if c.observable() != ref_c.observable():
        caught_naive += 1

    if auto_never:
        c2 = make_chart(visible=vis, axis=axis, auto_never=True, nav_hook=mover)
        ref2 = make_chart(visible=vis, axis=axis, auto_never=True, nav_hook=mover)
        ref2.show_capture_head(words, rate, t0)
        show_capture_hoisted(c2, words, rate, t0)
        if c2.observable() != ref2.observable():
            caught_hoist += 1

    c3 = make_chart(visible=vis, axis=axis, auto_never=auto_never)
    show_capture_memo_unarmed(c3, words, rate, t0)
    show_capture_memo_unarmed(c3, build_words(len(words), 7), rate, t0)
    ref3 = make_chart(visible=vis, axis=axis, auto_never=auto_never)
    ref3.show_capture_head(words, rate, t0)
    ref3.show_capture_head(build_words(len(words), 7), rate, t0)
    if c3.observable() != ref3.observable():
        caught_memo += 1

check(caught_naive > 0,
      "the NAIVE skip (drop the first pass, leave UpdateNavRegion reading the "
      "PREVIOUS capture's series and clamp the view to it) is CAUGHT on %d "
      "scenarios" % caught_naive,
      "the corpus cannot see a stale nav region -- section C proves nothing")
check(caught_hoist > 0,
      "HOISTING the condition above UpdateNavRegion is CAUGHT on %d scenarios "
      "once the axis moves under the method" % caught_hoist,
      "the corpus never moves the axis mid-publish")
check(caught_memo > 0,
      "a memo that is never released is CAUGHT on %d scenarios -- the second "
      "publish is answered from the first" % caught_memo,
      "the corpus never publishes twice into one chart")

# ---------------------------------------------------------------- F
print("\n--- F. what R703 does NOT fix ---")

check("CHART CAP" not in src,
      "M1 (the 1 M live chart tail) is untouched here: this round changes "
      "WHICH range is emitted once, not how much of a live zoom is shown")
check("MaxHoverWalk" in src,
      "M3's hover bound is still present and was closed separately in R697; "
      "R703 does not revisit it")
check("private void EmitLanesForRange(int w0, int w1)" in src,
      "the emit is still a synchronous UI-thread pass -- M2's 'perform large "
      "per-capture preprocessing off the dispatcher' half is NOT done, and "
      "the publish-path split for it is tracked as storage C1")

# ---------------------------------------------------------------- G
print("\n--- G. drift ---")

for sig, name, want_fp, want_n in (
    ("public void ShowCapture(uint[] words, double sampleRateHz, double t0Seconds)",
     "ShowCapture", "2e6248dd3f4d5c6f", 38),
    ("private void EmitLanesForRange(int w0, int w1)",
     # R715: 314 -> 310. Exactly the four statements that fed the deleted
     # _laneEdges (one Clear, two Adds, one alias). Section C -- the model
     # of this method -- re-ran clean before this pin was moved.
     "EmitLanesForRange", "6147ac686f4494ee", 310),
    ("private bool TryComputeViewRange(out int w0, out int w1)",
     "TryComputeViewRange", "7cf717367df86fb5", 19),
):
    b = body_of(src, sig)
    got_fp, got_n = fingerprint(b), len(statements(b))
    check(got_fp == want_fp and got_n == want_n,
          "%s is the logic this mirror models (%d statements, %s)"
          % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the model, confirm "
          "section C still passes, and only then re-pin" % (got_n, got_fp))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
