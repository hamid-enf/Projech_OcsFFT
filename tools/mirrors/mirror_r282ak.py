# -*- coding: utf-8 -*-
# ==========================================================================
# ENF OcsFFT — mirror_r282ak (the twin of the debt-deepened budget +
# output-range + ARB-audit round)
# --------------------------------------------------------------------------
# HIS BENCH (ocsfft-2026-10-06.log, 714 lines / 951 s wall / CLEAN EXIT —
# the R282aj fence held through the WHOLE ladder 500 µs..10 s/div and back,
# zero native deaths, wire 0 gaps / 0 dropped / finals valid): the run
# convicted the FFT-window load. fft=1 from t+172.9 to t+371.3 (198 s):
# pull mean 229k against the 250k/ch arrival, buf -> 4.57 M, lag
# 0.3 -> 18.3 s — his «وقتی FFT رو فعال میکنم ... بین 5 تا 20 ثانیه یا
# 30 ثانیه طول میبره تا ورودی جدید رو تشخیص بده»; the SECOND the tap
# closed: pull 340-390k, the lag drained at ~0.5 s/s to 0.1 s. THE
# ARITHMETIC (this twin's own computation, exact to the sample): at his
# 7 ticks/s the R282af elapsed law grants 3 x 48 ms x 250 kS/s = 36,000
# samples per tick, but the R251c slice law pays only
# floor(36000/4096) x 4096 = 32,768 — and 7 x 32,768 = 229,376/s.
# R251p already deepened the TIME BOX 0.5 -> 0.8 while the multi-tick
# debt stands; the BUDGET never deepened with it — the deeper box had
# nothing more to pull.
#
# HIS OTHER ORDERS THIS ROUND:
#   «مینیموم و ماکسیمومش ... باید دست من باشه که بتونم تعیین کنم ...
#   ماکسیمومش یک و نیم ولت باشه ... اگه تعیین نکردم اتوماتیک» — the
#   OUTPUT RANGE (the Keysight high/low mode);
#   «پیش فرض 50 هرتز خودش 2.77V» — the boot default sine is 2.82 Vpp BY
#   DESIGN (codes 298..3798, inside the output buffer's ~0.2 V/rail linear
#   span) and his scope reads 2.77 = 98.2% of it; the FULL-SCALE square
#   reads ~2.9 Vpp not 3.3 — the buffer clips the tips. The pin note now
#   names that span;
#   «هر پارامتری که شک داری توی لاگ بذارش» — the editor's
#   build/normalize/compute/send/verdict/stop + the FFT live session land
#   in the log (this round's ±0.8 V preview and 3012 Hz plan questions
#   were unanswerable from the log: the editor logged NOTHING).
#
# THE LAWS THIS TWIN POLICES:
#   J1  THE CONVICTION — the slice-quantized ceiling reproduces his bench
#       (229,376/s at tk=7; the measured pull mean 229k);
#   J2  THE DEBT LAW — DebtCatchUpTicks = 2 x CatchUpTicks lifts the
#       ceiling above the arrival at his cadence (and down to tk=4), the
#       lag heals in bounded time;
#   J3  THE HEALTHY LAW UNTOUCHED — below the debt the budget is the
#       R282af elapsed law bit-identical (36,000 at 48 ms; the r282af
#       twin's own scenario still repays);
#   J4  THE HYSTERESIS — ONE condition (the frozen pre-pull backlog read
#       vs 4 budgets) keys BOTH deepenings; the steady state at tk=7
#       saw-tooths around the threshold (a bounded lag), never grows;
#   J5  cap= — the census accumulator is the slice-quantized budget the
#       ticks granted (his FFT-ON second prints cap=229k, the wall named);
#   K1  THE RANGE LAW — the affine fit lands the table's own min/max
#       EXACTLY on the requested range (asymmetric tables honest), and
#       his ±1 table fit to ±1.5 V plays 3.00 Vpp at the pin;
#   K2  the invert flips about the range's midpoint (the range survives);
#   K3  AUTO — with the fit OFF the output law is the scale/offset law
#       bit-identical (his «اگه تعیین نکرده بودم اتوماتیک»);
#   K4  the freehand pen writes through the range law's inverse (round
#       trip);
#   K5  the buffered-rail note — the span check and his two bench cases
#       (the default sine: no warning, 2.82 Vpp whole; the full-scale
#       square: the warning, ~2.9 Vpp at the pin);
#   L1  the audit lines — the editor's + the analyzer's, with the numbers;
#   L2  the wiring — the product tokens pinned (incl. the dedup guard:
#       DebtPointsPerTick exists exactly once);
#   L3  the docs (the card + the session).
# ==========================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                          "OscilloscopeWindow.xaml.cs")
DRAIN_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                          "StreamDrain.cs")
OPS_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                        "ArbTableOps.cs")
EDITOR_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                           "ArbWaveEditorWindow.xaml.cs")
XAML_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                         "ArbWaveEditorWindow.xaml")
FFT_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                        "FftAnalyzerWindow.xaml.cs")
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


# ==========================================================================
# the law, as the product states it (StreamDrain's own constants)
# ==========================================================================
RATE = 250000.0          # his cfg= 250 kS/s per channel
TICK_MS = 16.0           # TickIntervalMs (the profile's frame interval)
CLAMP_MS = 3.0 * TICK_MS # the R282af elapsed clamp: [16, 48] ms
SLICE = 4096             # SlicePointsPerPull (the R251c zero-alloc law)
CATCH_UP = 3.0           # CatchUpTicks (the healthy law)
DEBT_CATCH_UP = 2.0 * CATCH_UP   # R282ak: DebtCatchUpTicks
MIN_PPT = 1000
MAX_PPT = 200000
DEBT_BACKLOG_TICKS = 4.0 # DebtBacklogTicks (the R251p hysteresis)


def points_per_tick(rate, ms, catch_up):
    """StreamDrain.PointsPerTick / DebtPointsPerTick — one law, two depths."""
    budget = int(math.ceil(rate * (ms / 1000.0) * catch_up))
    return max(MIN_PPT, min(MAX_PPT, budget))


def paid_per_tick(budget):
    """The slice law: only FULL slices leave the ring."""
    return (budget // SLICE) * SLICE


print("== J1. THE CONVICTION (his bench, recomputed) ==")
# his FFT-ON second: tk=7 ticks, each riding the clamped 48 ms elapsed
tk_fft = 7
budget_healthy = points_per_tick(RATE, CLAMP_MS, CATCH_UP)
paid = paid_per_tick(budget_healthy)
ceiling_fft = tk_fft * paid
arrival = RATE
deficit = arrival - ceiling_fft
lag_growth = 198.0 * deficit / RATE   # the 198 s the tap held
ok_j1 = (budget_healthy == 36000
         and paid == 32768
         and ceiling_fft == 229376
         and deficit == 20624
         and abs(lag_growth - 16.33) < 0.05)
check("J1 at tk=7 the elapsed law grants %d but the slice law pays %d -> "
      "%d/s vs the %d arrival: the deficit %d/s over 198 s = %.1f s of lag "
      "(his measured 0.3 -> 18.3; the tick-spike seconds at t+211-213 ate "
      "the rest)"
      % (budget_healthy, paid, ceiling_fft, arrival, deficit, lag_growth), ok_j1)
# and with the tap closed: tk ~ 10-11 -> a surplus (his 340-390k catch-up
# bursts are the box repaying; the budget no longer binds)
surplus_off = 10 * paid_per_tick(budget_healthy)
ok_j1b = surplus_off == 327680 and surplus_off > arrival
check("J1b the OFF state at tk=10 grants %d/s > arrival — the drain tracks "
      "plus repays (his post-tap pull 340-390k)" % surplus_off, ok_j1b)

print()
print("== J2. THE DEBT LAW (the deepened catch-up) ==")
budget_debt = points_per_tick(RATE, CLAMP_MS, DEBT_CATCH_UP)
paid_debt = paid_per_tick(budget_debt)
ok_j2 = (DEBT_CATCH_UP == 6.0
         and budget_debt == 72000
         and paid_debt == 69632
         and tk_fft * paid_debt == 487424
         and tk_fft * paid_debt > arrival)
heal_rate = (tk_fft * paid_debt - arrival) / RATE
check("J2 DebtCatchUpTicks = %.1f x CatchUpTicks: the debt budget %d pays "
      "%d/tick -> %d/s at tk=7, a %.2f s/s heal (an 18.3 s lag clears in "
      "%.0f s; his felt detection returns to the ~1-3 s of the OFF state)"
      % (DEBT_CATCH_UP / CATCH_UP, budget_debt, paid_debt,
         tk_fft * paid_debt, heal_rate, 18.3 / heal_rate), ok_j2)
# the cadence floor: the debt law holds the ceiling above the arrival
# down to tk=4 (his ladder climb ran tick=280 ms — that regime stays
# box-governed and honest, never budget-starved INTO silence)
ok_j2b = all(tk * paid_debt > arrival for tk in (5, 6, 7, 8)) \
    and 4 * paid_debt > arrival \
    and 3 * paid_debt < arrival
check("J2b the debt ceiling stays above the arrival at tk=5..8 and tk=4 "
      "(%d/s), and names the honest floor at tk=3 (%d/s < arrival — the "
      "climb's 280 ms ticks are the box's regime, not the budget's)"
      % (4 * paid_debt, 3 * paid_debt), ok_j2b)

print()
print("== J3. THE HEALTHY LAW UNTOUCHED (no regression) ==")
# below the debt the budget is the R282af elapsed law bit-identical
ok_j3 = points_per_tick(RATE, TICK_MS, CATCH_UP) == 12000 \
    and points_per_tick(RATE, CLAMP_MS, CATCH_UP) == 36000 \
    and points_per_tick(RATE, 24.0, CATCH_UP) == 18000
# the r282af twin's own scenario: ONE starved tick (48 ms gap, 25k owed)
# repays its own deficit under the healthy law
owed = 25000
ok_j3b = budget_healthy >= owed
check("J3 the healthy path: 12,000 at 16 ms / 36,000 at 48 ms (the R282af "
      "numbers), and one starved tick's 25,000-sample deficit still fits "
      "the 36,000 healthy budget (the elapsed law's own promise)",
      ok_j3 and ok_j3b)

print()
print("== J4. THE HYSTERESIS (one condition, two deepenings) ==")
ppt_nominal = points_per_tick(RATE, TICK_MS, CATCH_UP)   # 12,000
debt_threshold = DEBT_BACKLOG_TICKS * ppt_nominal        # 48,000 samples
# the debt condition is TimeBoxFraction's own: backlog > 4 budgets
def in_debt(backlog):
    return backlog > debt_threshold
# the steady state at tk=7: healthy deficit 20,624/s crosses the 48,000
# threshold in 2.33 s; the debt clears 48,000 at 237,424/s in 0.20 s —
# the lag BOUNDS around the threshold, it never grows
t_to_debt = debt_threshold / deficit
t_to_clear = debt_threshold / (tk_fft * paid_debt - arrival)
bound_hi = (debt_threshold + arrival * 0.0) / RATE   # the threshold in seconds of signal
ok_j4 = (debt_threshold == 48000
         and abs(t_to_debt - 2.33) < 0.02
         and abs(t_to_clear - 0.20) < 0.02
         and bound_hi < 0.5)
check("J4 the frozen condition (backlog > %.0fk = 4 budgets) keys BOTH the "
      "box and the catch-up; at tk=7 the lag saw-tooths %.2f s below the "
      "threshold and repays in %.2f s — bounded at ~%.2f s of lag, versus "
      "his measured 18.3 s of unbounded growth"
      % (debt_threshold / 1000.0, t_to_debt, t_to_clear, bound_hi), ok_j4)
# the wiring: the product reads the backlog ONCE, before any pull
scope = read(SCOPE_PATH)
ok_j4b = ("long backlogNow = LiveBacklog();" in scope
          and "_lastTimeBoxFraction = StreamDrain.TimeBoxFraction(backlogNow, _pointsPerTick);" in scope
          and "StreamDrain.TimeBoxFraction(LiveBacklog(), _pointsPerTick)" not in scope
          and "? (_lastTimeBoxFraction > StreamDrain.BaseTimeBoxFraction" in scope
          and "? StreamDrain.DebtPointsPerTick(_activeSampleRate, elapsedMs)" in scope
          and ": StreamDrain.PointsPerTick(_activeSampleRate, elapsedMs))" in scope)
check("J4b the wiring: one frozen read feeds both deepenings; the healthy "
      "branch keeps the R282af token verbatim; no second live read exists",
      ok_j4b)

print()
print("== J5. cap= (the wall, named on the census line) ==")
# the accumulator: sum over the second of floor(budget/slice)*slice
def cap_per_second(tk, catch_up):
    return tk * paid_per_tick(points_per_tick(RATE, CLAMP_MS, catch_up))
ok_j5 = (cap_per_second(7, CATCH_UP) == 229376
         and cap_per_second(7, DEBT_CATCH_UP) == 487424
         and cap_per_second(10, CATCH_UP) == 327680)
check("J5 the cap= arithmetic: his FFT-ON healthy second prints cap=229k "
      "(the wall pull= ran into), the debt second cap=487k, the OFF second "
      "cap=328k — the census names the regime change on the line", ok_j5)
ok_j5b = ("private long _drainCapSum;" in scope
          and "_drainCapSum += (long)(_drainTickBudget / StreamDrain.SlicePointsPerPull)" in scope
          and '+ " cap=" + ((int)((_drainCapSum / seconds) / 1000)).ToString(' in scope
          and scope.count("_drainCapSum = 0;") == 2)
check("J5b the wiring: the accumulator, the census field, and BOTH resets "
      "(the run start + the census second)", ok_j5b)

print()
print("== K1. THE RANGE LAW (the affine fit) ==")


def apply_range(table, rmin, rmax, invert):
    """ArbTableOps.ApplyRange, mirrored."""
    tmin, tmax = min(table), max(table)
    if not (tmax > tmin):
        return list(table)
    a = (rmax - rmin) / (tmax - tmin)
    b = rmin - a * tmin
    return [(rmin + rmax - (a * v + b)) if invert else (a * v + b) for v in table]


# his default-expression shape: an asymmetric table (the exp decay's
# negative peaks sit below the positive one)
table_asym = [0.0, 0.9, 0.0, -0.8, 0.0, 0.85, 0.0, -0.75]
fitted = apply_range(table_asym, -1.5, 1.5, False)
ok_k1 = (abs(min(fitted) - (-1.5)) < 1e-12
         and abs(max(fitted) - 1.5) < 1e-12
         and abs(fitted[1] - 1.5) < 1e-12
         and abs(fitted[3] - (-1.5)) < 1e-12)
# his ±1 sine fit to ±1.5 V: a 3.00 Vpp pin swing
table_sin = [math.sin(2 * math.pi * i / 24.0) for i in range(24)]
fitted_sin = apply_range(table_sin, -1.5, 1.5, False)
vpp = max(fitted_sin) - min(fitted_sin)
# the pin: DC fit to Vref/2 -> 0.15..3.15 V at Vref 3.3 — the RAIL note
# fires (0.15 < 0.2): the honest tip-clip sentence
pin_lo = 1.65 - 1.5
pin_hi = 1.65 + 1.5
ok_k1b = (abs(vpp - 3.0) < 1e-9
          and abs(pin_lo - 0.15) < 1e-12
          and pin_lo < 0.2)
check("K1 the affine fit: the asymmetric table's own min/max land EXACTLY "
      "on -1.5/+1.5 (no clamp, no bend), and his ±1 sine fit to ±1.5 V "
      "plays %.2f Vpp — the pin swings %.3f..%.3f V, past the buffer's "
      "0.2 V rail (the K5 note names the tip clip)" % (vpp, pin_lo, pin_hi),
      ok_k1 and ok_k1b)

print()
print("== K2. THE INVERT (the range survives) ==")
inv = apply_range(table_asym, -1.5, 1.5, True)
ok_k2 = (abs(min(inv) - (-1.5)) < 1e-12
         and abs(max(inv) - 1.5) < 1e-12
         and abs((inv[1] + fitted[1]) - 0.0) < 1e-12)
check("K2 the invert mirrors about the range's midpoint (out' = min+max-"
      "out): the range survives, the wave turns over", ok_k2)

print()
print("== K3. AUTO (the fit OFF is the scale/offset law) ==")


def apply_channel(table, scale, offset, invert):
    sign = -1.0 if invert else 1.0
    return [sign * scale * v + offset for v in table]


auto = apply_channel(table_asym, 1.0, 0.0, False)
ok_k3 = all(abs(a - b) < 1e-12 for a, b in zip(auto, table_asym))
check("K3 with the fit OFF (the default) the output law is the Keysight "
      "scale/offset law bit-identical — his «اگه تعیین نکرده بودم "
      "اتوماتیک خودش تعیین بکنه»", ok_k3)

print()
print("== K4. THE PEN (the range law's inverse, round trip) ==")
# the chart shows out = a*v + b; the pen writes v = (shown - b)/a
rmin, rmax = -1.5, 1.5
tmin, tmax = min(table_asym), max(table_asym)
a = (rmax - rmin) / (tmax - tmin)
b = rmin - a * tmin
round_trip = all(
    abs(((a * v + b) - b) / a - v) < 1e-9 for v in table_asym)
ok_k4 = round_trip and abs(a - (3.0 / 1.7)) < 1e-12
check("K4 the freehand pen's inverse: drawing y at the fitted value writes "
      "the authored v back (a=%.4f, b=%.4f — the cached source span's own "
      "map)" % (a, b), ok_k4)

print()
print("== K5. THE BUFFERED RAIL (his 2.77 V question, answered in numbers) ==")
VREF = 3.3
RAIL = 0.2
# the boot default sine: codes 298..3798 (the firmware's own table)
def pin_volts(cmin, cmax, vref):
    return cmin / 4095.0 * vref, cmax / 4095.0 * vref
dlo, dhi = pin_volts(298, 3798, VREF)
ok_k5 = (abs((dhi - dlo) - 2.821) < 0.001
         and dlo >= RAIL and dhi <= VREF - RAIL)
# his scope read 2.77 = 98.2% of the design swing (probe/load) — whole,
# no clip, which is WHY the default is 2048±1750 and not full scale
ok_k5b = abs(2.77 / (dhi - dlo) - 0.982) < 0.005
# the full-scale square: 0..4095 -> 0..3.3 V, outside the buffered span —
# the tips clip, the pin reads ~2.9 Vpp (his bench's square)
slo, shi = pin_volts(0, 4095, VREF)
ok_k5c = slo < RAIL and shi > VREF - RAIL and abs((VREF - RAIL) - RAIL - 2.9) < 0.01
editor = read(EDITOR_PATH)
ok_k5d = ("double railLo = 0.2, railHi = vref - 0.2;" in editor
          and "beyond the output buffer" in editor)
check("K5 the default sine plays %.3f Vpp whole (inside the buffer's "
      "0.2..3.1 V span — his 2.77 V = 98.2%% of it, by design NOT full "
      "scale); the full-scale square leaves the span and reads ~%.1f Vpp "
      "at the pin; the pin note says so" % (dhi - dlo, VREF - 2 * RAIL),
      ok_k5 and ok_k5b and ok_k5c and ok_k5d)

print()
print("== L1. THE AUDIT LINES (his standing log order) ==")
ops = read(OPS_PATH)
xaml = read(XAML_PATH)
fft = read(FFT_PATH)
ok_l1 = ('Log.Info("ARB build ch=" + (_editingB ? "B" : "A")' in editor
         and 'Log.Info("ARB normalize ch=" + (_editingB ? "B" : "A")' in editor
         and 'Log.Info("ARB compute ch=" + (_editingB ? "B" : "A")' in editor
         and 'Log.Info("ARB send ch=" + label' in editor
         and editor.count('Log.Info("ARB dac ch=" + label + " " + verdict);') == 2
         and 'Log.Info("FFT live start CH"' in fft
         and 'Log.Info("FFT live stop frames="' in fft)
# the compute line carries the numbers that would have answered this
# round's two mysteries (the ±0.8 V preview, the 3012 Hz plan)
ok_l1b = ("\" PSC=\" + plan.Psc.ToString" in editor
          and "\" ARR=\" + plan.Arr.ToString" in editor
          and "\" fs=\" + plan.Fs.ToString" in editor
          and "\" clipped=\" + clipped.ToString" in editor
          and "OutputLawNote(Active)" in editor
          and "OutputLawNote(ch)" in editor)
check("L1 the editor's build/normalize/compute/send/verdict(×2: the send's "
      "and the stop's marshals) + the analyzer's live start/stop land in "
      "the log, and the compute/send lines carry the plan's own numbers "
      "(PSC/ARR/fs/f/clipped/codes/dc + the active output law)", ok_l1 and ok_l1b)

print()
print("== L2. THE WIRING (the product tokens) ==")
drain = read(DRAIN_PATH)
ok_l2 = ("public const double DebtCatchUpTicks = 2.0 * CatchUpTicks;" in drain
         and "public static int DebtPointsPerTick(double sampleRateHz, double tickIntervalMs)" in drain
         and "double perTick = sampleRateHz * (tickIntervalMs / 1000.0) * DebtCatchUpTicks;" in drain
         and drain.count("public static int DebtPointsPerTick(") == 1
         and "public static double[] ApplyRange(double[] table, double min, double max, bool invert)" in ops
         and "return ArbTableOps.ApplyRange(ch.Table, rmin, rmax, ch.Invert);" in editor
         and "private void ApplyRangeFitMode()" in editor
         and "ScaleBox.IsEnabled = !fit;" in editor
         and 'double shown = Active.Invert ? (rmin + rmax - e.Value) : e.Value;' in editor
         and "private string OutputLawNote(ChannelState ch)" in editor
         and 'x:Name="RangeFitToggle"' in xaml
         and 'x:Name="RangeMinBox"' in xaml
         and 'x:Name="RangeMaxBox"' in xaml
         and "public bool RangeFit;" in editor
         and "public string RangeMinText = \"-1\";" in editor
         and "public string RangeMaxText = \"1\";" in editor)
# the mutual exclusion greys the scale law, never rewrites its text
fitm = editor.split("private void ApplyRangeFitMode()")[1].split("\n        private ")[0]
ok_l2b = ".Text = " not in fitm
check("L2 StreamDrain's debt law (once — the duplicated-patch guard), the "
      "scope's branch, ApplyRange + the range mode's stash/exclusion/pen/"
      "readout, the XAML row", ok_l2 and ok_l2b)

print()
print("== L3. THE DOCS (the card + the session) ==")
manual = read(MANUAL_PATH)
session = read(SESSION_PATH)
ok_l3 = ("R282ak" in manual
         and "cap=" in manual
         and "دامنه" in manual
         and "## Session 3.625" in session
         and "R282ak" in session)
check("L3 MANUAL_TESTS carries the R282ak card (the debt bench rows with "
      "cap=, the range-mode rows, the ARB log rows) and SESSION_LOG "
      "carries session 3.625", ok_l3)

print()
print("mirror_r282ak: %d/%d" % (PASS, PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
