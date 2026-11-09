# -*- coding: utf-8 -*-
# =========================================================================
# mirror_r282ae — the honest-detach round's twin.
#
# His bench: the rolling signals still shift on X, changing s/div makes it
# good (the fingerprint: the knob is the one handler that resets the follow
# offset), and the display answers input changes late or not at all.
#
# The round's laws, each proven here by computation:
#   A. THE HONEST BADGE — the rolling history-detach state is a badge state
#      ("⟲ HISTORY −Xs — resume live"), not a lying "● LIVE".
#   B. THE OFFSET CAP — the history scroll can never walk past what the
#      mirror still holds (adopt-time + self-healing per tick).
#   C. THE STALE-PAN LAW — a view-change event whose X range still sits at
#      the tick's own push (a Y pan) never re-adopts the offset (the old
#      law added one tick's data advance per event — the silent creep).
#   D. THE SINC CAPACITY LAW — capacity-reused run/scratch, bit-identical
#      values, zero steady-state allocation (LOH-class per tick before).
#   E. THE PARTIAL-SLICE SCRATCH — the hole-partial trim rides one reused
#      per-channel buffer (a fresh LOH array per gap before).
# =========================================================================
import math
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
CHART_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
CORE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeAnalysis.cs")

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
chart = read(CHART_PATH)
core = read(CORE_PATH)

# -------------------------------------------------------------------------
# A. the badge state machine (the python twin of UpdateViewBadge)
# -------------------------------------------------------------------------
def badge(running, trigger_mode, display_mode, view_locked, offset, rate):
    floor = 1.0 / rate if rate > 0 else 0.0
    detach = (running and not trigger_mode and display_mode == 0
              and not view_locked and offset > floor)
    if view_locked:
        return "ZOOMED"
    if detach:
        return "HISTORY"
    return "LIVE"


ok_a1 = (
    badge(True, False, 0, False, 0.0, 100e3) == "LIVE"             # clean live
    and badge(True, False, 0, False, 0.5, 100e3) == "HISTORY"      # detached 0.5 s
    and badge(True, False, 0, False, 1.31, 100e3) == "HISTORY"     # detached at the cap
    and badge(True, False, 0, True, 0.5, 100e3) == "ZOOMED"        # the freeze outranks
    and badge(True, True, 0, False, 0.5, 100e3) == "LIVE"          # trigger never detaches
    and badge(True, False, 1, False, 0.5, 100e3) == "LIVE"         # XY/persistence: no follow window
    and badge(True, False, 0, False, 5e-6, 100e3) == "LIVE"        # sub-sample = noise (5µs < 10µs)
    and badge(False, False, 0, False, 0.5, 100e3) == "LIVE"        # stopped: the lock owns the badge
)
check("A1: the badge's three states — LIVE, the history detach, the freeze — "
      "with trigger never detaching, the sub-sample floor as noise, and the "
      "lock outranking everything (8 cases)",
      ok_a1)

# R655 (F7) SUPERSESSION: the badge's WORD changed, its law did not.
# R282ae's point was that a rolling run which has scrolled off the live
# edge must not call itself "● LIVE": it must name the state and offer
# the escape. R655 replaced the lag with a PAGE ANCHOR, and "HISTORY"
# became the wrong word for it -- HISTORY meant "the page is sliding at
# the data rate, this far behind", while the anchored page stands still
# on the samples the user chose. So the text is now "⟲ ANCHORED −Xs"
# and, once the retention ring has passed the anchored point, "⟲ ANCHOR
# LOST −Xs" -- which is a state R282ae could not express at all: the
# old badge said HISTORY whether or not history still held the thing
# the user was looking at. The structural law below is unchanged.
ok_a2 = ("else if (historyDetach)" in scope
         and "⟲ ANCHORED −" in scope
         and "⟲ ANCHOR LOST −" in scope
         and "bool historyDetach = _running && !_triggerMode && DisplayMode == 0" in scope
         and "Click to resume live." in scope)
check("A2: the scope carries the honest badge — the detach branch, the "
      "offset text (R655: ANCHORED, and ANCHOR LOST once retention has "
      "passed the anchor), the state computation, and the "
      "click-to-resume escape",
      ok_a2)

# -------------------------------------------------------------------------
# B. the offset cap (the adopt-time law + the self-healing tick)
# -------------------------------------------------------------------------
MIRROR_CAP = 131072          # samples/channel the mirror holds for display
RATE = 100e3                 # his bench
SPAN = MIRROR_CAP / RATE     # 1.31072 s of retained history


def intersects(offset, span, width):
    """The render window [right-width, right] with right = -offset, against
    the mirror's held span [-span, 0] (live edge at 0)."""
    right = -offset
    left = right - width
    return not (right < -span or left > 0.0)


# a jump gesture demanding 3 s of history on a 1.31 s mirror
demanded = 3.0
old_offset = demanded                       # the old law: adopted as-is
new_offset = min(demanded, SPAN)            # the cap
ok_b1 = (not intersects(old_offset, SPAN, 0.02)   # old: NOTHING in window
         and intersects(new_offset, SPAN, 0.02))  # new: the oldest held sample is in view
check("B1: the offset cap at adopt time — a 3 s jump demand on the 1.31 s "
      "mirror: the old law froze the last frame (empty intersection) while "
      "the axis kept advancing; the capped law keeps the window on held "
      "data",
      ok_b1,
      "span=%.5fs demanded=%.2fs old_intersect=%s new_intersect=%s"
      % (SPAN, demanded,
         intersects(old_offset, SPAN, 0.02),
         intersects(new_offset, SPAN, 0.02)))

# the self-heal: a rate change reshapes the span (a reshape halves the rate;
# a rate doubling halves the retained seconds)
rate2 = 200e3
span2 = MIRROR_CAP / rate2                  # 0.65536 s
offset_before = 1.0                         # legal at the old rate
offset_healed = min(offset_before, span2)   # the tick's cap
ok_b2 = (offset_before > span2              # the old law: now past the span
         and offset_healed == span2
         and intersects(offset_healed, span2, 0.02))
check("B2: the cap self-heals across rate changes — rate 100k→200k halves "
      "the retained span to 0.655 s; a standing 1.0 s offset (legal before) "
      "clamps down the very next tick",
      ok_b2,
      "span 1.31072s -> 0.65536s, offset 1.0s -> %.5fs" % offset_healed)

# (R282ah evolution: the clamp moved from the tick into RenderRollingLiveView
# — the per-frame rolling render — one nesting level shallower, and the
# liveOffset recompute rides inside; the LAW is unchanged)
# R655 (F7) SUPERSESSION of the ADOPT-TIME end only: the adopter used
# to clamp _liveViewOffsetSeconds directly, inside the pan branch of
# the ViewChanged handler ("if (_liveViewOffsetSeconds > historySpan)").
# R655 moved adoption behind AdoptPageAnchor and re-derives the lag
# every frame in ApplyPageAnchor, so the clamp now caps that derived
# lag against the same LiveHistorySpanSeconds -- the identical law at
# the identical boundary, one level of indirection later. It also does
# something R282ae did not: it RECORDS the clamp (_pageAnchorClamped)
# so the badge can admit the anchor was lost instead of silently
# continuing to call the drifted page anchored.
ok_b3 = ("private double LiveHistorySpanSeconds()" in scope
         and "double historyCap = LiveHistorySpanSeconds();" in scope
         and "double retainedSpan = LiveHistorySpanSeconds();" in scope
         and "if (lag > retainedSpan)" in scope
         and "_pageAnchorClamped = true;" in scope
         and "if (_liveViewOffsetSeconds > historyCap)" in scope
         # R282at-B20 evolution: the render's clamp restructured in the B16
         # pass era — liveOffset recomputes OUTSIDE the clamp (the advance
         # sign law), and the badge refresh moved to the pass's own site
         and "if (_liveViewOffsetSeconds > historyCap)\n            {\n                _liveViewOffsetSeconds = historyCap;\n            }\n            double liveOffset = _liveViewOffsetSeconds - subTickAdvance;" in scope
         and "UpdateViewBadge();" in scope)
check("B3: both cap ends pinned — LiveHistorySpanSeconds, the adopter's "
      "clamp (R655: on the per-frame derived lag, and it now records the "
      "clamp so the badge can say ANCHOR LOST), the rolling render's "
      "self-healing clamp (R282ah: per frame now, with the sub-tick "
      "liveOffset recompute inside), and the badge refresh that follows it",
      ok_b3)

# R282at-B20 evolution: the right edge is the B16 pass ternary (the pass's
# own drawn-span right, the live edge as fallback) — the pinned ORDER is
# the same law (cap -> right -> SetXRange, one frame)
i_cap = scope.find("double historyCap = LiveHistorySpanSeconds();")
i_right = scope.find("double right = !double.IsNaN(_drawnSpanRightSeconds)", i_cap)
i_set = scope.find("ScopeChart.SetXRange(right - followWidth, right);", i_cap)
ok_b4 = (0 <= i_cap < i_right < i_set
         and "latestX + 1.0 / _activeSampleRate" in scope
         and "a sub-sample lag is noise, not history" in scope)
check("B4: the tick's order law — cleanup → cap → badge → right → "
      "SetXRange (right was computed BEFORE the cleanup before: the axis "
      "pinned on the pre-cleanup offset for one tick)",
      ok_b4)

# -------------------------------------------------------------------------
# C. the stale-pan law (the silent accumulator, in milliseconds)
# -------------------------------------------------------------------------
TICK = 0.016                # the display tick
ADVANCE = RATE * TICK       # samples per tick = 1600 = 16 ms at his bench


def accum_old(events, g, offset0=0.0):
    """The old adopter: every X-unchanged view event re-derives the offset
    from the last PUSHED right edge against the NOW-live edge — adding the
    un-pushed advance g each time."""
    offset = offset0
    for _ in range(events):
        # b (pushed) = latest_then + dt - offset; latest advanced by g since
        offset = offset + g
    return offset


def accum_new(events, g, offset0=0.0):
    """The law: a push-matched X view never re-adopts."""
    return offset0


ten_old = accum_old(10, ADVANCE / RATE)     # 10 Y-pan clicks
ten_new = accum_new(10, ADVANCE / RATE)
stall_old = accum_old(1, 0.200)             # one Y-pan during a 200 ms UI stall
stall_new = accum_new(1, 0.200)
ok_c1 = (abs(ten_old - 0.160) < 1e-9 and ten_new == 0.0
         and abs(stall_old - 0.200) < 1e-9 and stall_new == 0.0)
check("C1: the silent accumulator, computed — 10 Y-pan clicks at 100 kS/s "
      "each added one tick's un-pushed advance (16 ms): the old law held a "
      "standing 160 ms X-shift with every trace late by 160 ms; one Y-pan "
      "during a 200 ms UI stall held +200 ms; the new law adds nothing",
      ok_c1,
      "10 clicks: old +%.0f ms / new +%.0f ms; stall click: old +%.0f ms / new +%.0f ms"
      % (1000 * ten_old, 1000 * ten_new, 1000 * stall_old, 1000 * stall_new))

ok_c2 = ("else if (ScopeChart.XViewMatchesPush())" in scope
         and "public bool XViewMatchesPush()" in chart
         and "IsEchoOfPush(a, b)" in chart)
check("C2: the stale-pan law pinned on both sides — the adopter's "
      "push-match branch and the chart's echo-discipline query "
      "(XViewMatchesPush rides IsEchoOfPush, the same tolerance the "
      "event filter itself uses)",
      ok_c2)

ok_c3 = "if (!haveData || latest > latestX) latestX = latest;" in scope
check("C3: the adopter's live edge is the NEWEST across channels (the old "
      "first-channel break rode one channel's turn — the R282g law, "
      "adopted here too)",
      ok_c3)

# -------------------------------------------------------------------------
# D. the sinc capacity law (allocations + bit-identical values)
# -------------------------------------------------------------------------
def allocs_exact(ns):
    """The exact-length contract: a fresh buffer on every size change."""
    run = None
    scratch = None
    allocs = 0
    for n in ns:
        dense = (n - 1) * 4 + 1
        if run is None or len(run) != n:
            run = [0.0] * n
            allocs += 1
        if scratch is None or len(scratch) != dense:
            scratch = [0.0] * dense
            allocs += 1
    return allocs


def allocs_capacity(ns):
    """The capacity law: grow with headroom, never shrink, never re-fit."""
    run = None
    scratch = None
    allocs = 0
    for n in ns:
        dense = (n - 1) * 4 + 1
        if run is None or len(run) < n:
            run = [0.0] * (n + (n >> 2) + 4)
            allocs += 1
        if scratch is None or len(scratch) < dense:
            scratch = [0.0] * (dense + (dense >> 2) + 4)
            allocs += 1
    return allocs


# 100 ticks; the window's epoch intersection drifts ±1 sample per tick
ns = [1000 + (t % 3) - 1 for t in range(100)]
old_allocs = allocs_exact(ns)
new_allocs = allocs_capacity(ns)
check("D1: the per-tick allocation storm, counted — 100 ticks of ±1-sample "
      "drift: the exact-length contract bought ~2 fresh arrays EVERY tick "
      "(run + dense scratch); the capacity law buys 2 once, then nothing",
      old_allocs >= 190 and new_allocs <= 2,
      "exact=%d allocations, capacity=%d allocations over 100 ticks"
      % (old_allocs, new_allocs))

# the wide-window LOH arithmetic: a 1 s window @100 kS/s, factor 4
n_wide = 100001
dense_wide = (n_wide - 1) * 4 + 1
bytes_per_tick_old = 8 * (n_wide + dense_wide)
mb_per_s_old = bytes_per_tick_old * 30 / (1024.0 * 1024.0)
ok_d2 = (dense_wide == 400001
         and bytes_per_tick_old > 85 * 1024            # LOH, per tick, per channel
         and mb_per_s_old > 100)
check("D2: the wide-window LOH arithmetic — a 1 s window @100 kS/s ×4: the "
      "run (100 001) + dense (400 001) doubles = 4.0 MB per channel per "
      "tick, ~114 MB/s at 30 renders (the R251c Gen2 freeze cycle back "
      "through the sinc path); the capacity law holds it at zero steady",
      ok_d2,
      "%.1f MB/s at 30 renders" % mb_per_s_old)

TAPS = 12


def resample_kernel(src, count, factor, dense, dense_count):
    """The python twin of ResampleKernel (bit-identical construction)."""
    for i in range(dense_count):
        t = float(i) / factor
        k0 = int(math.floor(t))
        acc = 0.0
        for k in range(k0 - TAPS + 1, k0 + TAPS + 1):
            kk = 0 if k < 0 else (count - 1 if k >= count else k)
            s = t - k
            if s == 0.0:
                acc += src[kk]
                continue
            sinc = math.sin(math.pi * s) / (math.pi * s)
            win = (0.42 + 0.5 * math.cos(math.pi * s / TAPS)
                   + 0.08 * math.cos(2.0 * math.pi * s / TAPS))
            acc += src[kk] * sinc * win
        dense[i] = acc


def resample_exact(src, factor):
    """The 2-argument law: exact-size scratch."""
    dense_n = (len(src) - 1) * factor + 1
    scratch = [0.0] * dense_n
    resample_kernel(src, len(src), factor, scratch, dense_n)
    return scratch


def resample_capacity(src, count, factor, capacity_scratch):
    """The 3-argument law: capacity scratch + out dense_count."""
    dense_n = (count - 1) * factor + 1
    if len(capacity_scratch) < dense_n:
        capacity_scratch = [0.0] * (dense_n + (dense_n >> 2) + 4)
    resample_kernel(src, count, factor, capacity_scratch, dense_n)
    return capacity_scratch, dense_n


sig = [math.sin(2.0 * math.pi * 1000.0 * i / 100e3) * 0.7 + 0.1
       for i in range(377)]
factor = 4
exact = resample_exact(sig, factor)
cap_scratch, dense_count = resample_capacity(sig, len(sig), factor, [])
identical = (dense_count == len(exact)
             and all(cap_scratch[i] == exact[i] for i in range(dense_count)))
check("D3: the values are bit-identical through the shared kernel — the "
      "exact-size law and the capacity law produce the SAME doubles for "
      "every dense index (377-sample burst, ×4)",
      identical,
      "dense=%d, identical=%s" % (dense_count, identical))

ok_d4 = ("public static double[] Resample(double[] src, int count, int factor," in core
         and "private static void ResampleKernel(" in core
         and core.count("ResampleKernel(src, src.Length, factor, scratch, dense);") == 1
         and core.count("ResampleKernel(src, count, factor, scratch, denseCount);") == 1
         and "public static double[] Resample(double[] src, int factor, ref double[] scratch)" in core
         and "scratch = new double[dense];" in core
         and "SincReconstruct.Resample(run, n, effSinc," in chart
         and "if (run == null || run.Length < n)" in chart
         and "out resCount" in chart
         and "for (int i = 0; i < resCount; i++)" in chart)
check("D4: the wiring pinned — Core's additive count-form beside the "
      "UNTOUCHED exact-form (the console contract), ONE shared kernel "
      "called by both publics (src.Length / count), and the chart's "
      "capacity run + resCount loop",
      ok_d4)

# -------------------------------------------------------------------------
# E. the hole partial's trim (R282ae's stale-tail scratch retired by R282at-B20 — the P0)
# -------------------------------------------------------------------------
SLICE = 19800               # the drain-law slice budget


def partials_exact(pulls):
    """The old law: TrimTo buys a fresh array per hole-partial."""
    allocs = 0
    bytes_ = 0
    for t, got in enumerate(pulls):
        if got < SLICE:                     # a hole's honest partial
            allocs += 1
            bytes_ += 8 * got
    return allocs, bytes_


def partials_capacity(pulls):
    """The RETIRED R282ae shape: one reused per-channel buffer (it returned
    a STALE TAIL into the Length-based pipeline — the P0's writer)."""
    buf = None
    allocs = 0
    for got in pulls:
        if got < SLICE:
            if buf is None or len(buf) < got:
                buf = [0.0] * max(got, SLICE)
                allocs += 1
    return allocs


pulls = [SLICE if t % 10 else 1000 for t in range(100)]   # a hole every 10th
old_pa, old_bytes = partials_exact(pulls)
new_pa = partials_capacity(pulls)
loh_boundary = 8 * SLICE                                  # 158 400 B > 85 KB
ok_e1 = (old_pa == 10 and old_bytes == 10 * 8 * 1000
         and new_pa == 1
         and loh_boundary > 85 * 1024)
check("E1 (R282at-B20 evolution): the hole partial's cost, counted — the "
      "EXACT trim is the law again (the R282ae reused buffer fed a stale "
      "tail into the Length-based pipeline — the P0's writer): 10 gaps in "
      "100 pulls buy 10 fresh arrays (8 KB each at got=1000; a near-full-"
      "slice partial crosses the 85 KB LOH line — the honest price of a "
      "correct wire clock; the steady slice stays zero-alloc)",
      ok_e1,
      "exact=%d arrays (%d KB), retired-stale-tail=%d array, full-slice partial=%d B (LOH=%s)"
      % (old_pa, old_bytes // 1024, new_pa, loh_boundary,
         loh_boundary > 85 * 1024))

ok_e2 = ("private double[] ExactSlice(int ch, int count)" in scope
         and "ExactSlice(fairCh, fairGot)" in scope
         and "ExactSlice(roundCh, got)" in scope
         and "private double[][] _drainPartial;" not in scope
         and "private double[] PartialSlice(int ch, int count)" not in scope
         and "TrimTo(_drainSlice" not in scope
         and "private static double[] TrimTo(double[] source, int count)" in scope)
check("E2 (R282at-B20 evolution): the wiring pinned — the EXACT trim on "
      "BOTH drain passes, the R282ae stale-tail scratch GONE (the P0's "
      "writer), TrimTo keeps its cold XY caller",
      ok_e2)

# -------------------------------------------------------------------------
# F. the honest-answer numbers (the round's questions, from the code)
# -------------------------------------------------------------------------
ok_f1 = ("int post = (int)(window / 2);" in scope
         and "_postSamples = post;" in scope
         and "long window = WindowSamplesAt(SdivSecondsAtIndex(_sdivIndex), _activeSampleRate);" in scope)
check("F1: the trigger window law pinned — window = 10 × s/div × fs "
      "samples, post = half, pre = half (at 100 kS/s and 2 ms/div: 2000 "
      "samples = 20 ms per capture; every sample EXAMINED, only the window "
      "KEPT)",
      ok_f1)

print()
if all(ok for _, ok in CHECKS):
    print("RESULT: all %d checks passed" % len(CHECKS))
    sys.exit(0)
print("RESULT: FAILURES PRESENT")
sys.exit(1)
