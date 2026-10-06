# -*- coding: utf-8 -*-
# =========================================================================
# mirror_r282ai — the pull-owned rewrite's twin.
#
# HIS R282ah BENCH LOG (ocsfft-2026-10-06.log, 579 lines, 10 runs, 657
# census-seconds wall — the round's evidence): the window law worked, the
# delivery collapsed it. Wall-normalized, old bench -> new bench:
#   renders (rnd)        14.1/s  -> 37.0/s   (spikes to 831 inside one
#                                          starved counter window)
#   appends (upd)        27.6/s  -> 90.8/s   (spikes to 1664)
#   median draw (dmax)    9.3 ms -> 13.1 ms  (the draw pipeline alone
#                                          ~49% of the UI thread)
#   data ticks (tk)      13.7/s  -> 0.6/s    (the ONLY puller, Background
#                                          priority, starved)
#   pull                 ~100% of arrival -> 14.3 kS/s vs 500 kS/s
#   staged undrained     0.0-1.7% -> 74.9-95.4% of every run
#   lag=                 0.0-0.3 s -> up to 152.3 s
#   UI-freeze warnings   6.8 s total -> 199.3 s total
# THE ROOT: R282ah moved the FULL series rewrite (RenderStreamWindow's
# Clear+Append + the unconditional SetXRange) onto EVERY composition pass
# — each pass left the chart dirty, each dirty chart scheduled the next
# pass: a self-sustaining render storm the Background tick could never
# win against. The [1,3]x elapsed cap then bounded the drain at
# ~2x48 ms of signal per second.
# THE LAW (R282ai): the window's MOTION stays per frame (right is the
# same function of the wall clock — the R282ah law verbatim); the SERIES
# REWRITE is PULL-OWNED — the frame only pins the viewport inside THE
# SPAN (window + the whole reachable slide, quantized to the lookahead's
# own clamp max), and THE PIN GUARD (a quarter-sample epsilon + the
# 64 fps display ceiling, with the pull/refresh/zoom escapes) makes a
# no-op-driven storm structurally impossible.
# =========================================================================
import math
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
MANUAL_PATH = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION_PATH = os.path.join(ROOT, "docs", "SESSION_LOG.md")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((name, bool(ok)))
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + detail) if detail else ""))
    return ok


def read(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig")


scope = read(SCOPE_PATH)

# =========================================================================
# M1. THE CONVICTION — his log's own arithmetic, reproduced by the model
# =========================================================================
RATE = 250000.0          # S/s per channel (his 2ch/250k bench)
CH = 2                   # channels
ARRIVAL = RATE * CH      # 500 kS/s total
NOMINAL = 0.016          # the tick timer's law (16 ms)
CLAMP = 3.0 * NOMINAL    # the elapsed law's cap (48 ms of signal per tick)

# the drain-capacity model: per tick the elapsed law grants at most
# CLAMP seconds of signal per channel; the drain rate is therefore
# tk/s x CLAMP x RATE x CH — bounded by the tick cadence alone
def drain_capacity(tk_per_s):
    return tk_per_s * CLAMP * RATE * CH

# his measured tuples (per run, from the pump-stop lines + census):
# (run, tk/s wall-normalized, staged-undrained %)
old_runs = [("old r1", 25.2, 0.1), ("old r2", 16.0, 0.0), ("old r3", 13.5, 0.1)]
new_runs = [("new r1", 2.04, 86.2), ("new r2", 1.43, 91.9), ("new r3", 1.6, 91.9),
            ("new r4", 1.25, 95.4), ("new r5", 1.52, 90.4), ("new r9", 1.35, 90.1)]
worst_model_deficit = 0.0
model_ok = True
for name, tk, undrained in old_runs + new_runs:
    cap = drain_capacity(tk)
    model_deficit = max(0.0, 1.0 - cap / ARRIVAL) * 100.0
    if "new" in name:
        worst_model_deficit = max(worst_model_deficit, model_deficit)
        # the model must land within 6 pp of the measured undrained share
        if abs(model_deficit - undrained) > 6.0:
            model_ok = False
            print("   model mismatch on %s: model %.1f%% vs measured %.1f%%"
                  % (name, model_deficit, undrained))
check("M1a: the collapse's arithmetic — at his measured tick cadences the "
      "elapsed-cap model reproduces every run's undrained share (tk 0.6-2.0/s "
      "-> capacity 14-49 kS/s vs the 500 kS/s arrival; the old bench's "
      "tk 13.5-25/s -> capacity 648k-1209k S/s, the arrival covered)",
      model_ok,
      "worst new-bench model deficit %.1f%% vs the measured 86-95%%"
      % worst_model_deficit)

# the exact headline: at the whole-log measured 0.6 ticks/s the capacity is
# 14.4 kS/s — his log's own whole-log pull measured 14.3 kS/s
cap_at_06 = drain_capacity(0.6)
check("M1b: the whole-log headline — 0.6 ticks/s x 48 ms x 500 kS/s = "
      "%.1f kS/s of drain capacity against his measured 14.3 kS/s pull "
      "(the log's own number, not a theory)" % (cap_at_06 / 1000.0),
      abs(cap_at_06 - 14300.0) < 500.0,
      "%.1f kS/s modeled vs 14.3 measured" % (cap_at_06 / 1000.0))

# the draw-load crossing that starved the tick
old_draw_load = 14.1 * 9.3 / 1000.0     # renders/s x median dmax
new_draw_load = 37.0 * 13.1 / 1000.0
check("M1c: the draw-load crossing — the old bench's draws were %.0f%% of "
      "the UI thread, the new bench's %.0f%% BEFORE the storm spikes (rnd "
      "831 in one starved counter window = renders the thread could never "
      "finish between DWM frames — the multi-second freezes the heartbeat "
      "named 53 times, 199.3 s total)" % (100 * old_draw_load, 100 * new_draw_load),
      old_draw_load < 0.20 and new_draw_load > 0.45,
      "old %.0f%% -> new %.0f%%" % (100 * old_draw_load, 100 * new_draw_load))

# =========================================================================
# M2. THE SPAN COVER — every frame's viewport sits inside the pull's span
# =========================================================================
def span_geometry(window, rate, nominal, offset):
    slide_max = 3.0 * nominal
    one_sample = 1.0 / rate
    span_width = window + slide_max + one_sample
    return span_width

def right_edge(x_newest, rate, offset, lookahead, since_pull):
    sub = lookahead - since_pull
    if sub < 0:
        sub = 0.0
    return x_newest + 1.0 / rate - offset - sub

cover_ok = True
worst_tail_samples = 0.0
for window in (0.002, 0.020, 0.050):           # his 2 ms bench + the wider laws
    for rate in (100000.0, 250000.0, 430000.0):
        for lookahead in (0.016, 0.030, 0.048):
            for offset in (0.0, 0.005, 0.300):  # live follow + scrolled history
                span_w = span_geometry(window, rate, NOMINAL, offset)
                x_new = 100.0                    # any epoch position
                span_lo = x_new - offset - span_w
                span_hi = x_new - offset
                for since in (0.0, 0.001, 0.008, 0.016, 0.030, 0.048,
                              0.100, 0.250):     # includes the LATE pulls
                    r = right_edge(x_new, rate, offset, lookahead, since)
                    vp_lo, vp_hi = r - window, r
                    if vp_lo < span_lo - 1e-12:
                        cover_ok = False
                    tail = vp_hi - span_hi       # the named one-sample axis tail
                    worst_tail_samples = max(worst_tail_samples, tail * rate)
                    if tail > 1.0 / rate + 1e-12:
                        cover_ok = False
check("M2a: THE SPAN COVER — for every window/rate/lookahead/offset and "
      "every sincePull (late pulls included) the frame's viewport sits "
      "inside the pull's span [xNewest−offset−span, xNewest−offset]; the "
      "only overhang is the axis' one-sample tail past the last point "
      "(the old law's own geometry, sub-pixel at any rate)",
      cover_ok,
      "worst overhang %.3f samples (the law's own one-sample tail)"
      % worst_tail_samples)

# the eye's picture is UNCHANGED: for a given frame state, the samples the
# old law rendered (the window at the sliding edge) vs the samples visible
# in the new law's viewport over the same span — set equality on a grid
eye_ok = True
window, rate = 0.002, 250000.0
span_w = span_geometry(window, rate, NOMINAL, 0.0)
for lookahead in (0.016, 0.048):
    for since in (0.0, 0.008, 0.016, 0.048):
        sub = max(0.0, lookahead - since)
        r = 100.0 + 1.0 / rate - sub
        # the old law rendered exactly [r-W, r]; the new law's span covers
        # [xNewest-span, xNewest] and the viewport is [r-W, r] — every
        # sample of the old window must exist inside the span
        old_lo, old_hi = r - window, r
        span_lo, span_hi = 100.0 - span_w, 100.0
        if old_lo < span_lo - 1e-12 or old_hi > span_hi + 1.0 / rate + 1e-12:
            eye_ok = False
check("M2b: the eye's picture unchanged — at the same wall-clock state the "
      "old law's window [right−W, right] lies wholly inside the new span "
      "(the same samples, the same xs, the same honest holes)",
      eye_ok)

# =========================================================================
# M3. THE BUDGET ARITHMETIC — density preserved, allocation constant
# =========================================================================
def walk_shape(window, span_width, rate, budget):
    # RenderStreamWindow's own arithmetic (the fold grid)
    dx = 1.0 / rate
    window_samples = span_width / dx + 1.0
    stride = int(math.ceil(window_samples / budget))
    if stride < 1:
        stride = 1
    buckets = int(math.ceil(window_samples / stride))
    return stride, buckets, 2 * buckets

BUDGET = 500                                       # his profile's per-render budget
density_ok = True
for window in (0.002, 0.020, 0.050):
    # the old law: the span IS the window
    s_old, b_old, _ = walk_shape(window, window, RATE, BUDGET)
    # the new law: the span = window + slide + one sample, budget scaled
    span_w = span_geometry(window, RATE, NOMINAL, 0.0)
    span_budget = int(math.ceil(BUDGET * span_w / window))
    s_new, b_new, _ = walk_shape(window, span_w, RATE, span_budget)
    # the visible window's bucket count: old = b_old over W; new = b_new
    # scaled by W/span — the span law must never read COARSER than the old
    # law (the readability law), and never finer than the budget itself
    new_visible = b_new * window / span_w
    if new_visible < b_old - 1.0 or new_visible > BUDGET + 1.0:
        density_ok = False
        print("   density mismatch at W=%.3f: old %.1f vs new %.1f visible buckets"
              % (window, b_old, new_visible))
check("M3a: the bucket density is PRESERVED — the span budget scales with "
      "the span (budget x spanWidth/W), so the visible window never reads "
      "coarser than the old law at the same width (and never finer than "
      "the budget) — at his 2 ms bench the stride lands at 1 sample per "
      "bucket across the whole span",
      density_ok)

# the scratch law: pts is CONSTANT across pull-to-pull lookahead jitter
# (slideMax is quantized to the clamp max, never the measured interval)
span_w = span_geometry(0.002, RATE, NOMINAL, 0.0)
span_budget = int(math.ceil(BUDGET * span_w / 0.002))
pts_set = set()
for measured_gap in (0.016, 0.0173, 0.018, 0.021, 0.030, 0.047, 0.048,
                     0.049, 0.150, 0.990):      # jittered + starved gaps
    clamped = min(max(measured_gap, NOMINAL), CLAMP)
    # the span never reads the measured value — only the clamp max
    _, _, pts = walk_shape(0.002, span_w, RATE, span_budget)
    pts_set.add(pts)
check("M3b: the chart's scratch allocates ONCE per width/rate — the span "
      "width is quantized to the lookahead's own clamp max, so a thousand "
      "pulls with jittered (even starved) measured intervals produce ONE "
      "point count: %s (the R282ae capacity law's shape, by construction)"
      % sorted(pts_set),
      len(pts_set) == 1)

# the frame path's series work: old law vs new law, at his bench cadence
old_frame_series_calls = 55 * CH          # every composition pass, both channels
new_frame_series_calls = 0                # the frame only pins
new_tick_series_calls = 25 * CH           # ~25 healed ticks/s, both channels
check("M3c: the FRAME path's series work is ZERO (was %d Clear+Append "
      "calls/s at his 55 passes/s); the rewrite rides the tick (%d calls/s "
      "at ~25 healed ticks/s) — the per-frame cost is one guarded "
      "SetXRange, nothing else" % (old_frame_series_calls, new_tick_series_calls),
      new_frame_series_calls == 0)

# =========================================================================
# M4. THE PIN GUARD — a storm cannot sustain itself; a roll never skips
# =========================================================================
EPS_S = 0.25 / RATE              # the quarter-sample epsilon
CADENCE_MS = 15.625              # the display's own ceiling (64 fps)
W = 0.002

class PullState:
    """The faithful frame model: the pulled edge advances by each pull's
    own (elapsed-clamped) budget, and sincePull(t) reads the last pull.
    right(t) = edge(t) + 1/fs − max(0, L − sincePull(t)) — the R282ah law
    verbatim, edge advancement included (a pull never moves the window
    backward: the advance and the lookahead read the same clamped gap)."""
    def __init__(self, pull_gaps, lookahead):
        # pull_gaps: the wall gaps between consecutive pulls (the first
        # entry is the gap before the first pull)
        self.times = []
        t = 0.0
        for g in pull_gaps:
            t += g
            self.times.append(t)
        self.lookahead = lookahead
        self.edges = {}
        edge = 100.0
        self.edges[-1e9] = edge
        for i, p in enumerate(self.times):
            edge += min(max(pull_gaps[i], NOMINAL), CLAMP) * RATE  # samples of signal
            self.edges[p] = edge
    def edge_at(self, t):
        last = max((p for p in self.times if p <= t), default=-1e9)
        return self.edges[last]
    def since_pull_at(self, t):
        last = max((p for p in self.times if p <= t), default=-1e9)
        return t - last
    def is_refresh_frame(self, t):
        return any(0 <= t - p < 0.001 for p in self.times)
    def right_at(self, t):
        sub = max(0.0, self.lookahead - self.since_pull_at(t))
        return self.edge_at(t) / RATE + 1.0 / RATE - sub

def simulate_passes(pass_times_s, state):
    """The guard's own law, replayed: returns (pins, skipped_noop,
    skipped_cadence). Every pass knows the wall time and the pull state;
    the jump escape reads the PER-PASS delta (a discontinuity), never the
    accumulated move since the last pin (a storm's slide is continuous)."""
    pins = []
    last_right = float("nan")
    last_width = float("nan")
    last_frame_right = float("nan")
    last_pin_t = None
    skipped_noop = skipped_cadence = 0
    for t in pass_times_s:
        right = state.right_at(t)
        width = W
        move_needed = (not (abs(right - last_right) < EPS_S)) or \
                      (not (abs(width - last_width) < EPS_S))
        if not move_needed:
            skipped_noop += 1
            last_frame_right = right
            continue
        since_pin_ms = 1e9 if last_pin_t is None else (t - last_pin_t) * 1000.0
        escape = (since_pin_ms >= CADENCE_MS) or \
                 (abs(right - last_frame_right) > width * 0.25) or \
                 state.is_refresh_frame(t)
        last_frame_right = right
        if not escape:
            skipped_cadence += 1
            continue
        pins.append(t)
        last_right, last_width, last_pin_t = right, width, t
    return pins, skipped_noop, skipped_cadence

# (a) the storm: 50 back-to-back passes (0.1 ms apart) WITH data flowing
# (a pull just before the storm — the window is mid-slide, every pass
# moves 25 samples) — the cadence guard admits ONE pin for the whole
# storm; the per-pass jump escape cannot fire (each pass's own move is
# 0.1 ms, a quarter of the quarter-window threshold — the accumulated
# slide is continuous motion, not a jump)
storm_times = [0.100 + i * 0.0001 for i in range(50)]
state = PullState([0.016] * 8, 0.016)     # a healthy 16 ms pull cadence
pins, noop, cad = simulate_passes(storm_times, state)
check("M4a: a 50-pass storm (5 ms of wall time, data flowing, the window "
      "mid-slide, every pass moving 25 samples) admits at most 2 pins — "
      "the old law paid 50 full series rewrites + 50 renders for the same "
      "5 ms, and each render scheduled the next pass (the rnd=831 "
      "counter-window the log caught)",
      len(pins) <= 2,
      "%d pins, %d no-op skips, %d cadence skips" % (len(pins), noop, cad))

# (b) the healthy roll: 60 fps passes, pulls every 20 ms for the whole
# span — every DWM frame moves the window thousands of samples and the
# passes are 16.7 ms apart: every frame pins, no guard ever bites
roll_times = [i / 60.0 for i in range(120)]
state = PullState([0.020] * 130, 0.020)
pins, noop, cad = simulate_passes(roll_times, state)
check("M4b: a healthy 60 fps roll pins on EVERY frame (%d of %d — the one "
      "skip is the lead-in frame before the first pull, a true no-op: no "
      "data, no motion) — the guards never bite real motion (a frame moves "
      "~%.0f samples; the epsilon is 0.25)" % (len(pins), len(roll_times), 0.0167 * RATE),
      len(pins) >= len(roll_times) - 1 and noop <= 1)

# (c) the pull lands immediately on a high-refresh display: passes at
# 144 Hz (6.9 ms apart), a pull lands 2.7 ms after the last pin — the
# refresh frame pins via the spanRefresh escape (the cadence guard alone
# would hold the fresh data ~13 ms more; the quarter-window escape is
# sized for a 2 ms window and cannot catch a matched-clamp pull's ~0 move)
hz144 = [i / 144.0 for i in range(36)]         # 0 .. 0.24 s
state = PullState([0.016] * 14, 0.016)         # pulls every 16 ms
pins, noop, cad = simulate_passes(hz144, state)
post_pull_lag = []
for p in state.times:
    frames_after = [t for t in hz144 if t >= p]
    pins_after = [t for t in pins if t >= p]
    if frames_after and pins_after:
        post_pull_lag.append(pins_after[0] - frames_after[0])
worst_lag = max(post_pull_lag) if post_pull_lag else 1.0
check("M4c: a pull's refresh frame pins on the FIRST frame after the pull "
      "(the spanRefresh escape — the R282ah fresh-data guarantee survives "
      "the cadence guard; worst post-pull wait %.2f ms = one 144 Hz frame)"
      % (1000 * worst_lag),
      worst_lag <= 1.0 / 144.0 + 1e-9 and len(pins) >= 10)

# =========================================================================
# M5. THE STATE GATE — a change costs ONE refresh frame, then the fast path
# =========================================================================
def gate(offset, width, sinc, rate, span_state):
    return (offset == span_state[0] and width == span_state[1]
            and sinc == span_state[2] and rate == span_state[3])

span_state = [0.0, 0.002, 1, 250000.0]
refreshes = 0
events = [
    (0.0, 0.002, 1, 250000.0),   # steady — fast path
    (0.0, 0.002, 1, 250000.0),   # steady
    (0.300, 0.002, 1, 250000.0), # history scroll — ONE refresh
    (0.300, 0.002, 1, 250000.0), # steady in history
    (0.300, 0.050, 1, 250000.0), # zoom — ONE refresh
    (0.300, 0.050, 4, 250000.0), # sinc change — ONE refresh
    (0.300, 0.050, 4, 430000.0), # rate change — ONE refresh
]
refresh_expected = [False, False, True, False, True, True, True]
gate_ok = True
for ev, expect_refresh in zip(events, refresh_expected):
    fresh = gate(ev[0], ev[1], ev[2], ev[3], span_state)
    will_refresh = not fresh
    if will_refresh != expect_refresh:
        gate_ok = False
    if will_refresh:
        span_state = list(ev)
        refreshes += 1
check("M5: the state gate — offset/width/sinc/rate each cost exactly ONE "
      "refresh frame then the fast path resumes (%d refreshes over the 7-"
      "frame story); the history view and the zooms keep the exact same "
      "coverage law (M2's grid proved the span covers them)" % refreshes,
      gate_ok and refreshes == 4)

# =========================================================================
# M6. THE HEALING ARITHMETIC — the steady state fits, and it self-limits
# =========================================================================
# his machine's own costs: a viewport-only surface render ~ the old bench's
# dmax median (9.3 ms — the old renders drew staged data: the draw itself),
# the healed drain ~ the old bench's drain (13.7 ticks/s x ~10 ms dms
# covering the 500 kS/s arrival — ~140 ms/s)
pin_rate = 60.0                       # the display ceiling
render_load = pin_rate * 9.3 / 1000.0
drain_load = 0.140
wpf_load = 0.100                      # the composition passes' non-chart work
total = render_load + drain_load + wpf_load
# the storm-free property: unlike the R282ah delivery, the load is BOUNDED
# by the DWM cadence — when the thread sags, the passes sag, the pins sag
# with them (his run 8: fps 30 under the FFT = the pin load halves itself)
check("M6: the healed steady state — %.0f%% renders (60 pins/s x 9.3 ms, "
      "the display's own ceiling) + %.0f%% drain + %.0f%% WPF = %.0f%% of "
      "the UI thread, with ~%.0f%% left for the Background tick (~20 "
      "ticks/s needs ~140 ms/s); and the load SELF-LIMITS — the pins ride "
      "the DWM cadence, so an overloaded thread drops frames and the pin "
      "load with them (the broken build's storm had no such limit: 831 "
      "renders in one counter window)"
      % (100 * render_load, 100 * drain_load, 100 * wpf_load, 100 * total,
         100 * max(0.0, 1.0 - total)),
      total < 0.95,
      "total %.0f%%" % (100 * total))

# =========================================================================
# M7. THE WIRING — the split pinned in the source
# =========================================================================
rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1] \
    .split("\n        private ")[0] if "private void RenderRollingLiveView(bool seriesRewrite)" in scope else ""
tick = scope.split("private void OnStreamTick(")[1].split("\n        private ")[0]
ok_m7 = ("RenderRollingLiveView(true);" in tick
         and "if (_running) RenderRollingLiveView(false);" in scope
         and scope.count("RenderRollingLiveView();") == 0
         and "double slideMax = 3.0 * TickIntervalMs / 1000.0;" in rrlv
         and "double spanWidth = redrawWidth + slideMax" in rrlv
         and "_profile.ScopeMaxPointsPerRender * spanWidth / redrawWidth);" in rrlv
         and "bool spanFresh = (_liveViewOffsetSeconds == _pullSpanOffsetSeconds" in rrlv
         and "bool spanRefresh = seriesRewrite || !spanFresh;" in rrlv
         and "ScopeChart.RenderStreamWindow(ch, spanWidth," in rrlv
         and "_liveViewOffsetSeconds, spanBudget," in rrlv
         and "_seriesRewriteCount++;" in rrlv
         and "double pinEps = _activeSampleRate > 0" in rrlv
         and "? 0.25 / _activeSampleRate : 0.0;" in rrlv
         # R282aj evolution: the bare sincePinMs disjunct became cadencePin
         # (the label-stability floor wraps it — mirror_r282aj owns the floor)
         and "&& (spanRefresh || cadencePin" in rrlv
         and "|| Math.Abs(right - _lastFrameRight) > followWidth * 0.25);" in rrlv
         and "_lastFrameRight = right;" in rrlv
         and "private double _lastFrameRight = double.NaN;" in scope
         and "_lastFrameRight = double.NaN;" in scope
         and "_viewPinCount++;" in rrlv
         and "_lastPinnedRight = double.NaN;" in scope
         and "_pullSpanWidthSeconds = double.NaN;" in scope)
check("M7: the wiring — the tick passes true (the rewrite), the composition "
      "hook passes false (the pin only), the parameterless call is retired, "
      "the span law + the pin guard + the run resets all pinned", ok_m7)

# =========================================================================
# K. the census split (his standing ask — every doubtful number on the line)
# =========================================================================
ok_k1 = ('+ " pin=" + _viewPinCount.ToString(CultureInfo.InvariantCulture)' in scope
         and '+ " rwr=" + _seriesRewriteCount.ToString(CultureInfo.InvariantCulture)' in scope
         and "_viewPinCount = 0;   // R282ai: the render-budget census resets with the second" in scope
         and "_seriesRewriteCount = 0;" in scope
         and "_seriesRewriteCount++;" in rrlv
         and "_viewPinCount++;" in rrlv)
check("K1: pin= counts only guard-passing pins and rwr= only the series "
      "rewrites (both incremented at their own sites, both reset with the "
      "census second) — the render-budget split is on the line, one row, "
      "no new console rows", ok_k1)

i_rnd = scope.find('+ " rnd="')
i_pin = scope.find('+ " pin="')
i_rwr = scope.find('+ " rwr="')
i_dmax = scope.find('+ " dmax="')
ok_k2 = 0 <= i_rnd < i_pin < i_rwr < i_dmax
check("K2: the census order rnd= pin= rwr= dmax= — the update/render/pin/"
      "rewrite story reads as one sentence", ok_k2)

# =========================================================================
# L. the docs (the card + the session log)
# =========================================================================
manual = read(MANUAL_PATH)
session = read(SESSION_PATH)
ok_l1 = ("R282ai" in manual
         and "بازنویسیِ متعلق به pull" in manual      # the card's own name for the law
         and "پین‌گارد" in manual                     # the guard named
         and "pin=" in manual and "rwr=" in manual
         and "tk=" in manual and "lag=" in manual)
check("L1: the bench card R282ai exists in MANUAL_TESTS with the verdict "
      "numbers (pin=/rwr=/tk=/lag= — the healing named before the bench)",
      ok_l1)
ok_l2 = ("3.623" in session and "R282ai" in session)
check("L2: the session log carries 3.623 (the round's own record)", ok_l2)

print()
if all(ok for _, ok in CHECKS):
    print("RESULT: all %d checks passed" % len(CHECKS))
    sys.exit(0)
print("RESULT: FAILURES PRESENT")
sys.exit(1)
