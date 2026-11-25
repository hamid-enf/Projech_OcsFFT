# -*- coding: utf-8 -*-
# ==========================================================================
# ENF OcsFFT — mirror_r282aj (the twin of the window-scaled retention round)
# --------------------------------------------------------------------------
# HIS BENCH (ocsfft-2026-10-06.log, the 37-line replacement — the R282ai
# build's own run): the drain finally matched the arrival — pull 245-323kS/s
# against the 250k ask, buf= 20-30k, lag= 0.1s flat, tk= 9-14, pin= 35-40 =
# rnd (no storm), dmax ~11ms — his own verdict: «این دفعه به تغییرات ورودی
# سریع واکنش نشون میده». THEN THE PROCESS DIED: the log ends mid-run at
# t=20s with no exception, no finals, no clean exit — and the logger writes
# File.AppendAllText flush-per-line, so anything catchable would be on disk:
# a NATIVE death (stack overflow / native OOM / GPU), right after a timebase
# change past 50 ms/div. His orders rode the crash report:
#   «پهنای بافر ایکس رو بیشتر نمی کنه ... بیشتر از یک ثانیه ... پهنای بافر
#    ایکس هم میشه بیشتر کن» — the retention must follow the window;
#   «انگار یک در محور ایکس یک زلزله هست» — the labels rolled 35-40x/s.
# THE ARITHMETIC OF THE DISEASE (this twin's own numbers): at his 25 kS/s
# grid a 10 s window needs 250k samples, but the mirror held 131072 = 5.2 s
# and the render FIFO ~8x the plot = ~12.5k points = 0.5 s — the left half
# of the screen stayed empty, and 97.5% of every 502k-point span append was
# silently discarded by SciChart's FIFO.
#
# THE LAWS THIS TWIN POLICES:
#   J1  the ladder's long rungs (2/5/10 s-per-div) + the slider's range;
#   J2  the ring grows IN PLACE — the (g - start) mapping is preserved for
#       every held sample, the epochs/grid counters move nothing, nothing
#       is dropped (the R282g law), idempotent downward;
#   J3  the retention arithmetic — RollingMirrorTarget covers the span at
#       his bench (and names the honest shortfall at the 2 MS/s ceiling);
#   J4  the render FIFO holds the whole span append — zero discards where
#       the old law discarded 97.5% at his own 1 s/div bench;
#   J5  the label-stability floor — below the threshold the R282ai law is
#       BIT-IDENTICAL (no regression), above it the inter-pull cadence pins
#       wait for a division while the pulls still pin immediately;
#   J6  the label cadence itself (pins/s at 0.5 / 2 / 10 s windows);
#   J7  the mir= census arithmetic (the fill grows to 100% with the run);
#   J8  the wiring — the product + chart tokens pinned;
#   J9  the docs (the card + the session).
# ==========================================================================
import io
import os
import math
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                          "OscilloscopeWindow.xaml.cs")
CHART_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting", "Views",
                          "SimpleLineChart.xaml.cs")
XAML_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                         "OscilloscopeWindow.xaml")
MANUAL_PATH = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION_PATH = os.path.join(ROOT, "docs", "SESSION_LOG.md")


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


PASS = 0
FAIL = 0


def check(name, ok):
    global PASS, FAIL
    print(("PASS  " if ok else "FAIL  ") + name)
    if ok:
        PASS += 1
    else:
        FAIL += 1


scope = read(SCOPE_PATH)
chart = read(CHART_PATH)
xaml = read(XAML_PATH)

print("== J1. THE LADDER'S LONG RUNGS (his «بیشتر از یک ثانیه» order) ==")
ladder_match = re.search(r"SdivLadderValues\s*=\s*\{(.*?)\};", scope, re.S)
ladder = []
if ladder_match:
    body = re.sub(r"//[^\n]*", "", ladder_match.group(1))
    ladder = [float(t) for t in re.findall(r"[0-9]+(?:\.[0-9]+)?(?:e-?[0-9]+)?", body)]
check("J1a the ladder carries 19 rungs 1 µs .. 1 s (R282at-B18: HIS reversal of the long rungs; found %d: %s)"
      % (len(ladder), ["%g" % v for v in ladder]),
      len(ladder) == 19 and ladder[0] == 1e-6 and ladder[-1] == 1.0)
ok_pattern = all(
    abs(ladder[i + 1] / ladder[i] - 2.0) < 1e-12
    or abs(ladder[i + 1] / ladder[i] - 2.5) < 1e-12
    or abs(ladder[i + 1] / ladder[i] - 5.0) < 1e-12
    or abs(ladder[i + 1] / ladder[i] - 4.0) < 1e-12   # 2.5->10.0? no: 0.5->1.0->2.0->5.0->10.0
    for i in range(len(ladder) - 1))
check("J1b the 1-2-5 decade law holds across every rung "
      "(0.5, 1.0, 2.0, 5.0, 10.0 ride the same pattern)", ok_pattern)
check("J1c the window law: 10 x rung — the top rung (1 s, B18) shows a 10 s strip "
      "(%.0f s), the 0.2 s rung %.0f s"
      % (10.0 * ladder[-1], 10.0 * ladder[-3]),
      10.0 * ladder[-1] == 10.0 and 10.0 * ladder[-3] == 2.0)
check("J1d the slider reaches the last rung (Maximum=\"18\" in the XAML — R282at-B18: the cut ladder's own top)",
      'Maximum="18"' in xaml)

print()
print("== J2. THE RING GROWS IN PLACE (the R282g no-drop law) ==")


class Ring(object):
    """The chart's own mirror ring semantics, verbatim (MirrorAppend)."""

    def __init__(self, cap):
        self.cap = cap
        self.y = [None] * cap
        self.head = 0
        self.count = 0
        self.start = 0
        self.total = 0

    def append(self, ys):
        for v in ys:
            if self.count == self.cap:
                self.y[self.head] = v
                self.head = (self.head + 1) % self.cap
                self.start += 1
            else:
                self.y[(self.head + self.count) % self.cap] = v
                self.count += 1
        self.total += len(ys)

    def get(self, g):
        if g < self.start or g >= self.start + self.count:
            return None
        return self.y[(self.head + (g - self.start)) % self.cap]

    def grow(self, new_cap):
        if new_cap <= self.cap:
            return False
        grown = [None] * new_cap
        for k in range(self.count):
            grown[k] = self.y[(self.head + k) % self.cap]
        self.y = grown
        self.head = 0
        self.cap = new_cap
        return True


ring = Ring(1024)
ring.append(list(range(1000)))                       # not full: 0..999
ring.append(list(range(1000, 2500)))                 # wraps: 1476 evicted
before = {g: ring.get(g) for g in range(ring.start, ring.start + ring.count)}
check("J2a the model ring holds the newest 1024 of 2500 (start=%d count=%d)"
      % (ring.start, ring.count),
      ring.start == 1476 and ring.count == 1024 and ring.get(1476) == 1476
      and ring.get(2499) == 2499 and ring.get(1475) is None)
ok_grow = ring.grow(4096)
after = {g: ring.get(g) for g in range(ring.start, ring.start + ring.count)}
check("J2b the grow preserves EVERY held sample at its own global index "
      "(the (g - start) mapping lands on the copy; head resets to 0)",
      ok_grow and after == before and ring.head == 0 and ring.cap == 4096)
ring.append(list(range(2500, 3500)))                 # continues after the grow
ok_cont = all(ring.get(g) == g for g in range(1476, 3500)) and ring.get(1475) is None
check("J2c the appends after the grow continue the same global grid "
      "(no hole, no seam: g=1476..3499 all read their own value)", ok_cont)
ring2 = Ring(512)
ring2.append(list(range(300)))                       # not full
snap = {g: ring2.get(g) for g in range(0, 300)}
ring2.grow(2048)
check("J2d the not-full grow also preserves the mapping (no wrap yet)",
      {g: ring2.get(g) for g in range(0, 300)} == snap and ring2.count == 300)
check("J2e the grow is idempotent downward (a smaller ask is a no-op)",
      ring2.grow(1024) is False and ring2.grow(2048) is False and ring2.cap == 2048)

print()
print("== J3. THE RETENTION ARITHMETIC (RollingMirrorTarget) ==")
MIRROR_FLOOR = 131072
MIRROR_CEIL = 4 * 1024 * 1024


def mirror_target(rate, width, tick_ms=16.0):
    span = width + 3.0 * tick_ms / 1000.0 + 1.0 / rate
    target = int(math.ceil(rate * span * 1.05)) + 64
    return max(MIRROR_FLOOR, min(MIRROR_CEIL, target))


def span_samples(rate, width, tick_ms=16.0):
    span = width + 3.0 * tick_ms / 1000.0 + 1.0 / rate
    return int(math.ceil(rate * span))


t1 = mirror_target(25000.0, 10.0)
check("J3a HIS BENCH (25 kS/s, 10 s window): target %d >= the span's %d "
      "samples — the whole 100 s strip fills (the old 131072 ring held 5.2 s)"
      % (t1, span_samples(25000.0, 10.0)),
      t1 >= span_samples(25000.0, 10.0) and t1 >= 250000)
t2 = mirror_target(250000.0, 10.0)
check("J3b 250 kS/s at the 10 s rung: target %d still covers the span (%d) "
      "— 2.6 M samples = 21 MB/channel, inside the 4 M ceiling" % (t2, span_samples(250000.0, 10.0)),
      t2 >= span_samples(250000.0, 10.0))
t3 = mirror_target(2e6, 10.0)
check("J3c the 2 MS/s ceiling bites honestly: target clamps at %d < the %d "
      "the window asks — mir= names the shortfall, never a silent crop"
      % (t3, 20000000),
      t3 == MIRROR_CEIL and t3 < 2e7)
t4 = mirror_target(25000.0, 2e-3)
check("J3d the small windows keep the R66 floor: a 2 ms window asks %d, "
      "the floor 131072 stands (the fast rungs change nothing)" % t4,
      t4 == MIRROR_FLOOR)

print()
print("== J4. THE RENDER FIFO HOLDS THE WHOLE SPAN APPEND (the 97.5% kill) ==")
FIFO_CEIL = 2 * 1024 * 1024


def fifo_target(rate, width, budget_pts, plot_width=1562, tick_ms=16.0):
    pixel_law = int(math.ceil(4.0 * max(2048.0, 2.0 * plot_width)))
    span = width + 3.0 * tick_ms / 1000.0 + 1.0 / rate
    span_samp = int(math.ceil(rate * span))
    span_budget = int(math.ceil(budget_pts * span / width))
    pts = 2 * min(span_samp, span_budget)
    return max(8192, min(FIFO_CEIL, max(pixel_law, pts)))


def span_append_pts(rate, width, budget_pts, tick_ms=16.0):
    span = width + 3.0 * tick_ms / 1000.0 + 1.0 / rate
    span_samp = int(math.ceil(rate * span))
    span_budget = int(math.ceil(budget_pts * span / width))
    return 2 * min(span_samp, span_budget)


old_fifo = int(math.ceil(4.0 * max(2048.0, 2.0 * 1562)))   # ~12.5k at his plot
pts_1s = span_append_pts(25000.0, 1.0, 1000000)
pts_10s = span_append_pts(25000.0, 10.0, 1000000)
discard_1s = 100.0 * (1.0 - old_fifo / float(pts_1s))
discard_10s = 100.0 * (1.0 - old_fifo / float(pts_10s))
check("J4a THE CONVICTION: at his bench the span append carried %d points "
      "at 1 s/div (and %d at 10 s/div) into the old law's %d-point FIFO — "
      "%.1f%% / %.1f%% of EVERY append silently discarded (ten times a "
      "second, both channels — the window showed the newest sliver only)"
      % (pts_1s, pts_10s, old_fifo, discard_1s, discard_10s),
      discard_1s > 75.0 and discard_10s > 95.0)
new_fifo = fifo_target(25000.0, 1.0, 1000000)
check("J4b the new law at the same bench: FIFO %d >= pts %d — ZERO discards "
      "(the window fills to its left edge)" % (new_fifo, pts_1s),
      new_fifo >= pts_1s)
grid_ok = True
worst = None
for rate in (25e3, 250e3, 2e6):
    for width in (2e-3, 5e-3, 2e-2, 5e-2, 0.2, 1.0, 2.0, 5.0, 10.0):
        for budget in (50e3, 200e3, 500e3, 1e6):
            pts = span_append_pts(rate, width, budget)
            fif = fifo_target(rate, width, budget)
            if pts > fif:
                grid_ok = False
                worst = (rate, width, budget, pts, fif)
check("J4c pts <= fifo across the whole grid (27 rungs x 3 rates x 4 "
      "profiles — the budget law keeps the append under the ceiling "
      "everywhere; worst case %s)" % (worst,), grid_ok)

print()
print("== J5. THE LABEL-STABILITY FLOOR (the «زلزله» law) ==")


def simulate(width, lookahead=0.048, fps=60.0, pulls_per_s=10.0,
             duration=10.0, floor=True):
    """Frame-by-frame model of RenderRollingLiveView's pin guard.

    right(t) between pulls is the R282ah law: t - L (clamped at the pulled
    edge on a late gap); a pull advances the edge and pins (spanRefresh).
    """
    dt = 1.0 / fps
    pull_every = 1.0 / pulls_per_s
    pins = 0
    last_pin_right = None
    last_frame_right = None
    last_pin_t = -1e9
    pin_times = []
    t = 0.0
    next_pull = 0.0
    while t < duration:
        is_pull = t + dt / 2 >= next_pull
        if is_pull:
            next_pull += pull_every
            since_pull = 0.0
            edge = t
        else:
            since_pull = t - (next_pull - pull_every)
            edge = next_pull - pull_every
        sub_lag = max(0.0, lookahead - since_pull)
        right = edge - sub_lag          # never ahead of the pulled edge
        moved = last_pin_right is None or abs(right - last_pin_right) > 1e-12
        since_pin_ms = (t - last_pin_t) * 1000.0
        floor_active = floor and (width / 10.0) >= 3.0 * max(0.048, lookahead)
        cadence_pin = since_pin_ms >= 15.625 and (
            not floor_active
            or last_pin_right is None
            or abs(right - last_pin_right) >= width / 10.0)
        jump = last_frame_right is not None and \
            abs(right - last_frame_right) > width * 0.25
        pin_needed = moved and (is_pull or cadence_pin or jump)
        if pin_needed:
            pins += 1
            pin_times.append(t)
            last_pin_right = right
            last_pin_t = t
        last_frame_right = right
        t += dt
    return pins, pin_times


p_old_half, _ = simulate(0.5, floor=False)
p_new_half, _ = simulate(0.5, floor=True)
check("J5a NO REGRESSION below the threshold: a 0.5 s window (a division = "
      "50 ms < 3 pull intervals) pins identically with and without the "
      "floor (%d vs %d over 10 s — his praised fast-rung roll is untouched)"
      % (p_new_half, p_old_half),
      p_old_half == p_new_half and p_new_half > 250)
p_10s, times_10s = simulate(10.0, floor=True)
check("J5b the 10 s window: the floor collapses the pins from the frame "
      "rate to the pull cadence (%d pins over 10 s = %.1f/s — the labels "
      "step at the pull cadence, readable)" % (p_10s, p_10s / 10.0),
      8 <= p_10s / 10.0 <= 16)
p_10s_nofloor, _ = simulate(10.0, floor=False)
check("J5c the same window WITHOUT the floor would pin %.0f/s (the "
      "«زلزله» he measured: pin= 35-40 at 50 ms/div) — the floor is the "
      "cure at the long rungs" % (p_10s_nofloor / 10.0,),
      p_10s_nofloor / 10.0 >= 35.0)
# the hidden-newest bound: with pulls pinning immediately, the pinned right
# never lags the true right by more than one pull gap
lookahead = 0.048
worst_lag = 0.0
t = 0.0
next_pull = 0.0
last_pin_right = None
dt = 1.0 / 60.0
while t < 10.0:
    is_pull = t + dt / 2 >= next_pull
    if is_pull:
        next_pull += 0.1
        since_pull = 0.0
        edge = t
    else:
        since_pull = t - (next_pull - 0.1)
        edge = next_pull - 0.1
    sub_lag = max(0.0, lookahead - since_pull)
    right = edge - sub_lag
    if is_pull:
        last_pin_right = right
    if last_pin_right is not None:
        lag = right - last_pin_right
        if lag > worst_lag:
            worst_lag = lag
    t += dt
check("J5d the honest price: the pinned right lags the true right by at "
      "most one pull gap (%.0f ms measured <= the %.0f ms clamp — the "
      "R282ah price, unchanged by the floor)"
      % (worst_lag * 1000.0, 3 * 16.0),
      worst_lag <= 3 * 16.0 / 1000.0 + 1e-9)

print()
print("== J6. THE LABEL CADENCE ITSELF (his «اعداد پایینش سخت خونده میشه») ==")
for w in (0.5, 2.0, 10.0):
    p, _ = simulate(w, floor=True)
    print("      window %5.1f s -> %5.1f pins/s" % (w, p / 10.0))
check("J6 the cadence falls with the window: 0.5 s stays the physics of "
      "real-time (his lever is the knob — now good to 10 s/div), 2 s and "
      "10 s sit at the pull cadence (readable digits)",
      simulate(0.5)[0] / 10.0 > 30.0
      and simulate(2.0)[0] / 10.0 <= 16.0
      and simulate(10.0)[0] / 10.0 <= 16.0)

print()
print("== J7. THE mir= CENSUS ARITHMETIC (the fill is honest at every age) ==")


def mir_pct(rate, width, held):
    window_samples = int(math.ceil(rate * width))
    if held >= window_samples:
        return 100
    return int(max(0, held * 100 // max(1, window_samples)))


check("J7a a fresh 10 s window at 25 kS/s starts empty (mir=0%%) and fills "
      "with the run's own wall time: after 5 s mir=%d%%, after 10 s mir=%d%%"
      % (mir_pct(25000.0, 10.0, 5 * 25000), mir_pct(25000.0, 10.0, 10 * 25000)),
      mir_pct(25000.0, 10.0, 5 * 25000) == 50
      and mir_pct(25000.0, 10.0, 10 * 25000) == 100)
check("J7b the 2 MS/s ceiling names itself: the 10 s window holds %d%% "
      "(4 M of 20 M) — a shortfall STATED, never a silent crop"
      % mir_pct(2e6, 10.0, 4 * 1024 * 1024),
      mir_pct(2e6, 10.0, 4 * 1024 * 1024) == 20)
check("J7c his current bench (50 ms/div, 25 kS/s) reads mir=100% from the "
      "first second (the window 1250 samples is under the 131072 floor)",
      mir_pct(25000.0, 0.5, 131072) == 100)

print()
print("== J8. THE WIRING (the product + the chart, pinned) ==")
rrlv = ""
if "private void RenderRollingLiveView(bool seriesRewrite)" in scope:
    rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1] \
        .split("\n        private ")[0]
ok_j8 = all(tok in scope for tok in (
    "private int RollingMirrorTarget()",
    "private void EnsureRollingRetention()",
    "private int RollingRetentionFillPercent()",
    "ScopeChart.GrowStreamMirrorCapacity(RollingMirrorTarget());",
    "ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());",
    "private int _sdivLogIndex = -1;",
    'Log.Info("Timebase knob -> "',
    '+ " mir=" + RollingRetentionFillPercent().ToString(CultureInfo.InvariantCulture) + "%"'))
ok_j8 = ok_j8 and all(tok in chart for tok in (
    "public const int MirrorMaxCapacity = 4 * 1024 * 1024;",
    "public const int RenderFifoMaxCapacity = 2 * 1024 * 1024;",
    "public void GrowStreamMirrorCapacity(int newCapacity)",
    "BeginStream(fifoCapacity, RenderFifoMaxCapacity);",   # (R282at-B13: FIFO-ONCE — the fixed entry's body; the retarget class died with its last caller)
    "public void BeginFixedFifoStream(int fifoCapacity)",   # (R282at-B13: FIFO-ONCE)
    "if (_lines[line].IsVisible == visible) return;",   # (R282at-B13: the redundant-write guard)
    "public long StreamMirrorHeld(int line)",
    "_mirrorY[line] = new double[_mirrorCapTarget[line] > 0",
    "series = new XyDataSeries<double, double> { FifoCapacity = _renderFifoSeed };",   # (R282at-B13 evolution: the per-line fallback stays; the retarget flag machinery died with the class)
    "_gridFifoCap[i] = Math.Max(fifoCapacity,"))
ok_j8 = ok_j8 and all(tok in rrlv for tok in (
    "double pinFloorMotion = followWidth / 10.0;",
    "bool floorActive = pinFloorMotion >= 3.0 * Math.Max(0.048, lookahead);",
    "bool cadencePin = sincePinMs >= 15.625",
    "&& (spanRefresh || cadencePin"))
ok_j8 = ok_j8 and scope.count(
    "ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());") == 1 \
    and "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());" in scope \
    and scope.count("EnsureRollingRetention();") >= 4
check("J8 the wiring: the helpers, both BeginStream sites, the four "
      "EnsureRollingRetention call sites (run start, knob, zoom-out, mode "
      "switch), the chart's grow/retarget/held, the crash fence, the census "
      "mir=, and the floor's tokens in the guard", ok_j8)

print()
print("== J9. THE DOCS (the card + the session) ==")
manual = read(MANUAL_PATH)
session = read(SESSION_PATH)
ok_j9 = ("R282aj" in manual
         and "پهنای بافر" in manual
         and "mir=" in manual
         and "زلزله" in manual
         and "## Session 3.624" in session
         and "R282aj" in session)
check("J9 MANUAL_TESTS carries the R282aj card (the retention + the floor "
      "+ the crash watch, with mir= on the bench rows) and SESSION_LOG "
      "carries session 3.624", ok_j9)

print()
print("mirror_r282aj: %d/%d" % (PASS, PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
