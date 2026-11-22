# -*- coding: utf-8 -*-
# =========================================================================
# mirror_r282ah — the time-driven window + pin-truth readout + the DAC
# bench numbers' twin.
#
# HIS 100 s LOG (the round's evidence, from ocsfft-2026-10-06.log): R282ag
# delivered — 713 census seconds, lock!=0 in only FIVE (each 3.8-4.0 kS,
# each named by lead=, each healed the next second), boxs=0 everywhere,
# ep=1/1, xe=0/0 mostly — «تقریبا ۹۹ درصد بهتر شد». The three leftovers:
#   J. THE CHOPPED LIVE ROLL — «سیگنال بریده بریده میشه ... زمانی که
#      سینگلش کنم یا استاپش بکنم به هم پیوسته»: the window repositioned
#      only on the data ticks (g50=18/g95=49-594 ms — irregular) and at
#      2 ms/div each tick replaced 80-300% of the screen: disconnected
#      snapshots to the eye, while Single/Stop froze ONE coherent window.
#   K. THE VREF SCALE — «وی رف رو سه و سه بذارم ... پیک تو پیک دو ولته
#      ... روی دو و یک دهم ... شد سه و یک دهم»: the encode law was right
#      but SILENT (codes and %FS, never the pin's own volts).
#   L. THE >21 kHz ATTENUATION — the pacing is exact (the firmware obeys
#      PSC/ARR verbatim) and the ZOH at N=48 costs 0.9993 — the wall is
#      analog; the bench needs the numbers on the line.
# =========================================================================
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
EDITOR_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
DACCLOCK_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/DacClock.cs")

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
editor = read(EDITOR_PATH)
dacclock = read(DACCLOCK_PATH)

# -------------------------------------------------------------------------
# J. the time-driven window (the chopped roll, computed)
# -------------------------------------------------------------------------
TICK_NOMINAL = 0.016          # the timer's law (16 ms)
WINDOW = 0.020                # his bench: 2 ms/div = a 20 ms window
FRAME = 1.0 / 60.0            # the composition cadence (his fps 44-89)

# his log's own tick cadence: g50=18 ms with g95 spikes to 49 ms and one
# 100 ms UI freeze (the fmax class) — the irregularity IS the disease
TICKS = [0.018] * 12 + [0.049, 0.018, 0.100, 0.018, 0.049, 0.018] + [0.018] * 6

# the frame timeline: 60 fps, EXCEPT no frames inside a UI freeze (a
# stalled UI renders nothing — emitting frames inside the stall would
# count motion nobody ever saw). A freeze = a tick gap > 60 ms.
def build_frames(ticks, frame_s):
    frames = []
    t = 0.0
    next_tick = ticks[0] if ticks else 1e9
    ti = 0
    prev_gap_end = 0.0
    while t < sum(ticks):
        in_freeze = False
        # is t inside a >60ms tick gap? (between pull k and pull k+1)
        acc = 0.0
        for dt in ticks:
            acc += dt
            if dt > 0.060 and (acc - dt) < t <= acc:
                in_freeze = True
                break
        if not in_freeze:
            frames.append(t)
        t += frame_s
    return frames


FRAMES = build_frames(TICKS, FRAME)


def run_windows(ticks, frames, law):
    """Both laws over the same timeline. law='old': the window sits ON the
    pulled edge (frozen between pulls, jumps at pulls). law='new': right =
    xNewest − max(0, L − sincePull), L = the MEASURED previous interval
    (clamped [1,3] x nominal — the product's own law)."""
    events = []
    t = 0.0
    pulled = 0.0
    last_pull = None
    look = TICK_NOMINAL
    ti = 0
    for ft in frames:
        while ti < len(ticks) and t + ticks[ti] <= ft:
            t += ticks[ti]
            interval = ticks[ti]
            pulled += interval
            last_pull = t
            if law == "new":
                lo, hi = TICK_NOMINAL, 3.0 * TICK_NOMINAL
                look = min(hi, max(lo, interval))
            ti += 1
        if law == "old" or last_pull is None:
            right = pulled
        else:
            since = ft - last_pull
            lag = look - since
            if lag < 0:
                lag = 0.0                      # the late-tick clamp
            right = pulled - lag
        events.append((ft, right))
    return events


old_ev = run_windows(TICKS, FRAMES, "old")
new_ev = run_windows(TICKS, FRAMES, "new")


def jump_stats(events):
    jumps = []
    for i in range(1, len(events)):
        jumps.append((events[i][1] - events[i - 1][1]) / WINDOW)
    return jumps


old_jumps = jump_stats(old_ev)
new_jumps = jump_stats(new_ev)
old_frozen = sum(1 for j in old_jumps if abs(j) <= 1e-12) / len(old_jumps)
new_frozen = sum(1 for j in new_jumps if abs(j) <= 1e-12) / len(new_jumps)
old_moving = [j for j in old_jumps if abs(j) > 1e-12]
check("J1: the old law's disease, by the numbers — with his own tick "
      "cadence (g50=18ms, spikes 49ms) the window sat FROZEN between ticks "
      "then jumped: %.0f%% of the visible frames showed NO motion at all, "
      "and the moving frames replaced a MEAN %.0f%% of the screen at once "
      "(max %.0f%%) — the freeze-then-jump strobe he read as «بریده "
      "بریده», while Single/Stop's one coherent window read continuous" % (
          100 * old_frozen, 100 * (sum(old_moving) / len(old_moving)), 100 * max(old_jumps)),
      old_frozen > 0.15 and (sum(old_moving) / len(old_moving)) > 0.8,
      "frozen %.0f%%, moving-mean %.0f%%, max %.0f%%" % (
          100 * old_frozen, 100 * (sum(old_moving) / len(old_moving)), 100 * max(old_jumps)))

# J2: the new law's motion — UNIFORM. The steady advance is the frame's
# own wall-time delta (16.7ms = 83% of a 20ms window at 60fps — the
# physics of a real-time roll: the window must sweep itself every window-
# seconds); the claim is the DISTRIBUTION: every frame moves, the steady
# advance is one value (no bimodal freeze/jump), the spike catch-ups are
# bounded, and the freeze's resume (nothing rendered inside it) is the
# only outlier.
resume_idx = None
for i in range(1, len(new_ev)):
    if new_ev[i][0] - new_ev[i - 1][0] > 2.5 * FRAME:
        resume_idx = i
        break
new_nonfreeze = [j for i, j in enumerate(new_jumps) if i + 1 != resume_idx]
new_sorted = sorted(new_nonfreeze)
new_median = new_sorted[len(new_sorted) // 2]
near_median = sum(1 for j in new_nonfreeze if abs(j - FRAME / WINDOW) < 0.12) / len(new_nonfreeze)
check("J2: the time-driven law's motion — every visible frame advances "
      "(frozen: %.1f%%, only the late spikes' honest rides), the steady "
      "advance is the frame's own wall-time delta (%.0f%% of the window "
      "at 60fps — the real-time roll's physics) taken by %.0f%% of the "
      "frames (the old law's bimodal freeze/jump is GONE), and the worst "
      "non-freeze jump stays under the spike catch-up bound (2x the "
      "clamped excess)" % (
          100 * new_frozen, 100 * FRAME / WINDOW, 100 * near_median),
      new_frozen < 0.12 and near_median > 0.55 and abs(new_median - FRAME / WINDOW) < 0.06
      and max(new_nonfreeze) <= 2.5,
      "frozen %.1f%%, median %.0f%%, at-median %.0f%%, max-nonfreeze %.0f%%" % (
          100 * new_frozen, 100 * new_median, 100 * near_median, 100 * max(new_nonfreeze)))

# J3: continuity at the STEADY pulls — the frame pair that straddles a
# pull (with a normal frame gap; a straddle across the UI freeze is the
# freeze's own resume, excluded): the old law jumps by the whole pull,
# the new law moves at most one frame's worth (the pull's new data lands
# exactly where the window already is).
steady_pulls = []
t = 0.0
for dt in TICKS:
    t += dt
    steady_pulls.append((t, dt))
old_at = []
new_at = []
prev_dt = None
for pt, pdt in steady_pulls:
    spike_adjacent = pdt > 1.5 * TICK_NOMINAL or (prev_dt is not None and prev_dt > 1.5 * TICK_NOMINAL)
    prev_dt = pdt
    if spike_adjacent:
        continue   # a spike's own catch-up or its recovery (the L re-adaptation): the spike's bill, not the steady law's
    fo_pre = max((e for e in old_ev if e[0] < pt), key=lambda e: e[0], default=None)
    fo_post = min((e for e in old_ev if e[0] >= pt), key=lambda e: e[0], default=None)
    fn_pre = max((e for e in new_ev if e[0] < pt), key=lambda e: e[0], default=None)
    fn_post = min((e for e in new_ev if e[0] >= pt), key=lambda e: e[0], default=None)
    if None in (fo_pre, fo_post, fn_pre, fn_post):
        continue
    if fo_post[0] - fo_pre[0] > 2.5 * FRAME or fn_post[0] - fn_pre[0] > 2.5 * FRAME:
        continue   # the pair straddles the UI freeze — the freeze's resume, not the law
    old_at.append(fo_post[1] - fo_pre[1])
    new_at.append(fn_post[1] - fn_pre[1])
check("J3: continuous through the steady pulls — at every on-time pull "
      "the old law's window JUMPED by the whole pull (mean %.1f ms = "
      "%.0f%% of his 20 ms window replaced in one frame), the new law's "
      "window moves at most one frame (max %.2f ms): the pull's new data "
      "lands exactly where the window already is" % (
          1000 * sum(old_at) / len(old_at), 100 * sum(old_at) / len(old_at) / WINDOW,
          1000 * max(new_at)),
      max(new_at) <= FRAME + 1e-9 and (sum(old_at) / len(old_at)) > 0.8 * WINDOW / 1000,
      "old pull-jump mean %.1f ms, new max %.2f ms over %d pulls" % (
          1000 * sum(old_at) / len(old_at), 1000 * max(new_at), len(new_at)))

# J4: never ahead of the data — across EVERY frame (the late-tick clamp):
# the window never passes the pulled edge (no blank strip, no fabricated
# advance), through the 49 ms spikes and out of the 100 ms freeze alike
pulled_at = {}
t = 0.0
p = 0.0
for dt in TICKS:
    t += dt
    p += dt
    pulled_at[t] = p
ok_j4 = True
worst = -1e9
for ft, right in new_ev:
    pts = [k for k in pulled_at if k <= ft]
    xnewest = pulled_at[max(pts)] if pts else 0.0
    ahead = right - xnewest
    worst = max(worst, ahead)
    if ahead > 1e-9:
        ok_j4 = False
        break
check("J4: the late-tick clamp — across every visible frame (the 49 ms "
      "spikes and the 100 ms freeze's resume included) the window NEVER "
      "passes the pulled edge: worst ahead-ness %.2e s (a blank strip or a "
      "fabricated advance is impossible by construction)" % worst,
      ok_j4, "worst ahead = %.2e s" % worst)

# J5: the honest price + the conservation — the new law shows slightly
# OLDER data (the window sits 0..L behind the pulled edge instead of
# riding it: the mean content age rises by <L/2, bounded by the clamp at
# 3x nominal), the position NEVER moves backward, and the motion
# CONSERVES the clock: over the whole timeline the window advances
# exactly the elapsed signal time (no drift, no double-count).
back = min(new_jumps)
live = []
t = 0.0
for dt in TICKS:
    t += dt
    live.append(t)
age_old = []
age_new = []
for events, ages in ((old_ev, age_old), (new_ev, age_new)):
    li = 0
    for ft, right in events:
        while li + 1 < len(live) and live[li + 1] <= ft:
            li += 1
        edge = live[li] if li + 1 >= len(live) else live[li] + (ft - live[li])
        ages.append(edge - right)
total_time = sum(TICKS)
conservation = (new_ev[-1][1] - new_ev[0][1]) - (total_time - new_ev[0][0])
price = (sum(age_new) / len(age_new)) - (sum(age_old) / len(age_old))
check("J5: the honest price, computed — the new window sits 0..L behind "
      "the pulled edge (mean content age +%.1f ms vs the old law's ride, "
      "bounded by the 3x-nominal clamp = 48 ms — inside his accepted "
      "~100 ms structural budget), NEVER moves backward (worst %.2e), "
      "and CONSERVES the clock: the total advance over the timeline "
      "equals the elapsed signal time modulo the bounded end-lag "
      "(residual %.1f ms <= the clamp — no unbounded drift, no "
      "double-count)" % (1000 * price, back, 1000 * abs(conservation)),
      back >= -1e-9 and abs(conservation) <= 3.0 * TICK_NOMINAL + FRAME + 1e-9
      and price < 3.0 * TICK_NOMINAL / 2 + 1e-9,
      "price +%.1f ms, worst backward %.2e, residual %.1f ms" % (
          1000 * price, back, 1000 * abs(conservation)))

# (R282ai evolution: the window LAW is unchanged — right is the same
# function of the wall clock; the DELIVERY split evolved: the method takes
# seriesRewrite, the frame passes false and owns only the viewport pin,
# the series call renders THE SPAN — mirror_r282ai carries the split's own
# proofs)
# R719: J6 was re-pointed at the SHIPPED implementation. The original pin
# froze R282ah's field names (_livePullIntervalSeconds / _livePullTimestamp
# / subTickLag) which the later R282at refactor legitimately replaced with
# the per-view `liveStats` record and the subTickAdvance clamp. The INTENT
# is unchanged and is what stays pinned: the lookahead is MEASURED (never
# the nominal tick), the advance can never run AHEAD of the pull, the
# render happens from one compositor hook, and the axis sits on the SAME
# right edge the newest sample pins to.
ok_j6 = ("private void RenderRollingLiveView(bool seriesRewrite)" in scope
         and "if (!_running || _idleZeroChannelRun || DisplayMode != 0 || _viewLocked) return;" in scope
         and "double lookahead = liveStats.PullIntervalSeconds > 0" in scope
         and "? liveStats.PullIntervalSeconds : TickIntervalMs / 1000.0;" in scope
         and "double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));" in scope
         and "public double PullIntervalSeconds;  // R282ah: the MEASURED pull interval (the lookahead)" in scope
         and "public long PullTimestamp;          // R282ah: the last pull's wall clock (the sub-tick anchor)" in scope
         and "_drainPullIntervalSeconds = pullInterval;" in scope
         and "_drainPullTimestamp = pullNow;" in scope
         and "if (_running) RenderRollingLiveView(false);" in scope
         and "private void RenderRollingLiveView(bool seriesRewrite)" in scope
         and "ScopeChart.SetXRange(right - followWidth, right);" in scope)
check("J6: the wiring pinned — the per-frame method with the MEASURED "
      "lookahead and the never-ahead clamp, the composition hook's call "
      "(R282ai: the pin-only false), the tick's anchor + interval "
      "measurement, and the axis on the SAME right edge", ok_j6)

# -------------------------------------------------------------------------
# K. the pin-truth arithmetic (his two measured cases, computed exactly)
# -------------------------------------------------------------------------
VREF_TRUE = 3.3               # the pin's full scale (VDDA — the log's own
                              # mean=1.645 = Vref/2 midline at Vref=3.3)


def encode_for_pin(vpp, vref, bits=12):
    """The editor's own law: the DC fit (midline -> vref/2) then
    code = round(v/vref * 2^bits) clamped, shifted to the 12-bit wire."""
    levels = 1 << bits
    shift = 12 - bits
    amp = vpp / 2.0
    dc = vref / 2.0           # a bipolar table's midline moves to vref/2
    codes = []
    # a sine's extremes ride the span; sample the extremes exactly
    for v in (-amp, amp):
        ev = v + dc
        code = round(ev / vref * levels)
        code = max(0, min(levels - 1, code))
        codes.append(code << shift)
    return codes


def pin_volts(codes, vref, bits=12):
    # R719 (F-05): the PIN law divides by 2^bits, the same `levels` the
    # ENCODE above scales by, never by 4095. At 12 bits the old divisor
    # disagreed with the encode by 1 LSB (0.024 %, 0.8 mV at Vref 3.3 V).
    return [c / float(1 << bits) * vref for c in codes]


# K1: HIS FIRST CASE — Vref=3.3, the scope read 1.99-2.02 Vpp (runs 1-10
# of his log), mean 1.645 (the Vref/2 midline). A 2.00 Vpp authored table.
c1 = encode_for_pin(2.00, 3.3)
pv1 = pin_volts(c1, 3.3)
check("K1: his first case computed — a 2.00 Vpp table at Vref=3.3 encodes "
      "to codes %d..%d and the pin plays %.3f..%.3f V = %.2f Vpp, mid "
      "%.3f V — his log's OWN numbers (meas= 1.99 V, mean 1.645)" % (
          c1[0], c1[1], pv1[0], pv1[1], pv1[1] - pv1[0], (pv1[0] + pv1[1]) / 2),
      abs((pv1[1] - pv1[0]) - 1.997) < 0.01 and abs((pv1[0] + pv1[1]) / 2 - 1.647) < 0.01,
      "pin %.3f..%.3f V" % (pv1[0], pv1[1]))

# K2: HIS SECOND CASE — he set Vref=2.1 and the scope read 3.00-3.15 Vpp
# (runs 11-12). The SAME table: codes scale by Vref_true/Vref_entered.
c2 = encode_for_pin(2.00, 2.1)
pv2 = pin_volts(c2, VREF_TRUE)   # the pin's own volts use the TRUE ref
check("K2: his second case computed — the same 2.00 Vpp table told "
      "Vref=2.1 encodes to codes %d..%d and the pin plays %.3f..%.3f V = "
      "%.2f Vpp (his readings 3.00-3.15). The law was always "
      "volts/Vref x 4096: Vref is the DIVISOR and the CEILING, never an "
      "output-amplitude knob — the sentence that says so in pin volts was "
      "the missing piece (BuildPinVoltsNote)" % (
          c2[0], c2[1], pv2[0], pv2[1], pv2[1] - pv2[0]),
      abs((pv2[1] - pv2[0]) - 3.142) < 0.02,
      "pin %.3f..%.3f V = %.3f Vpp" % (pv2[0], pv2[1], pv2[1] - pv2[0]))

# K3: the ceiling — a full-scale table fills Vref exactly; a table TOLD a
# smaller Vref than the truth CLIPS (the pin saturates at the truth).
c3 = encode_for_pin(3.30, 3.3)
pv3 = pin_volts(c3, 3.3)
c4 = encode_for_pin(3.30, 2.1)     # 3.3 Vpp told Vref=2.1: clamped
clipped = (c4[0] == 0 and c4[1] == (1 << 12) - 1)
# the exact-full-scale table's +peak rounds to 4096 and clamps by ONE LSB
# (counted, warned — the editor's own law); the pin still sweeps
# 0..Vref: 4095/4095 x 3.3 = 3.300 V
one_lsb = (c3[0] == 0 and c3[1] == (1 << 12) - 1)
check("K3: the ceiling law — a 3.30 Vpp table at Vref=3.3 fills the pin "
      "exactly (%.3f Vpp, codes %d..%d; the +peak's round lands on 4096 "
      "and clamps by ONE LSB — counted and warned, the honest edge); the "
      "SAME table told Vref=2.1 clamps at the rails wholesale (codes "
      "0..4095, CLIPPED): the pin can never exceed its own reference" % (
          pv3[1] - pv3[0], c3[0], c3[1]),
      abs((pv3[1] - pv3[0]) - 3.300) < 0.001 and clipped and one_lsb,
      "full-scale pin %.3f Vpp; told-2.1 codes %d..%d" % (pv3[1] - pv3[0], c4[0], c4[1]))

ok_k4 = ("private static string BuildPinVoltsNote(int codeMin, int codeMax, double vref)" in editor
         and "double fullScale = 4096.0;" in editor
         and "double lo = codeMin / fullScale * vref;" in editor
         and "double hi = codeMax / fullScale * vref;" in editor
         and "public string PinVoltsNote;" in editor
         and "Active.PinVoltsNote = BuildPinVoltsNote(codeMin, codeMax, vref);" in editor
         and "string pinVolts = BuildPinVoltsNote(codeMin, codeMax, vref);" in editor
         and '+ " · " + pinVolts' in editor
         and '(string.IsNullOrEmpty(ch.PinVoltsNote)' in editor
         and " V ceiling; before physical gain/offset, not measured)" in editor)
check("K4: the wiring pinned — the volts come from the CODES (the pin's "
      "truth: code/2^bits x Vref, the ENCODE law's own divisor, R719 F-05), "
      "carried on the readout line (beside the "
      "authoring numbers), the Compute hint and the → DAC verdict, with "
      "the Vref ceiling named", ok_k4)

# -------------------------------------------------------------------------
# L. the >21 kHz numbers (the hunt's instruments, computed)
# -------------------------------------------------------------------------
N_POINTS = 48                 # his loop (the R282y bench's own number)


def zoh(f, fs):
    x = 3.141592653589793 * f / fs
    return 1.0 if x < 1e-12 else __import__("math").sin(x) / x


sweep = []
for f_khz in (15, 18, 20, 21, 22, 25, 30):
    f = f_khz * 1000.0
    fs = N_POINTS * f
    sweep.append((f_khz, fs / 1e6, zoh(f, fs)))

# L1: the ZOH is NOT the attenuator — at his 48-point loops the staircase
# costs 0.9993-0.9996 (−0.006 dB at 21 kHz): the severe attenuation he
# sees is on the ANALOG side (the buffer above its 1 MHz settle spec at
# fs=1.0084 MHz, the pin's load, or the read chain) — the pacing is exact
# (the firmware obeys PSC/ARR verbatim and its DBG line prints fs/Fout).
ok_l1 = all(abs(g - 1.0) < 0.001 for _, _, g in sweep)
check("L1: the zero-order-hold is NOT the >21 kHz attenuator — at N=48 "
      "the staircase gain is 0.9993-0.9996 across 15-30 kHz (−0.006 dB "
      "at 21 kHz); the wall sits where fs = N·f crosses the DAC's 1 MHz "
      "settle spec (%.4f MHz at 21 kHz — the R282y ceiling, back with "
      "numbers): the pacing is exact, the droop is analog — his f-sweep "
      "bench (the card's row) names it" % (48 * 21e3 / 1e6),
      ok_l1 and abs(sweep[3][1] - 1.008) < 0.001,
      "21 kHz: fs=%.4f MHz, ZOH ×%.4f" % (sweep[3][1], sweep[3][2]))

ok_l2 = ('+ " · ZOH ×" + zohGain.ToString("0.####"' in editor
         and "double zohGain = DacClock.ZohGain(plan.Fout, plan.Fs);" in editor
         and "public static double ZohGain(double frequencyHz, double sampleRateHz)" in dacclock)
check("L2: the wiring pinned — the → DAC verdict carries the ZOH gain "
      "beside fs/f (Compute's report already had it; the verdict is what "
      "sits on the bench)", ok_l2)

print()
if all(ok for _, ok in CHECKS):
    print("RESULT: all %d checks passed" % len(CHECKS))
    sys.exit(0)
print("RESULT: FAILURES PRESENT")
sys.exit(1)
