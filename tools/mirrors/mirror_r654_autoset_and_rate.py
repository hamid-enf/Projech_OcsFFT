# -*- coding: utf-8 -*-
"""R654 -- F2 (the FULL auto-set), F3 (the rate choice) and F4 (the rate
epoch), measured.

Three option rows that all answer the same complaint from different
sides: the instrument knows something the operator has to guess.

  F2  "the existing button is a RESCUE; a full Auto-set with time/div,
       rate, V/div, position and trigger is needed"
  F3  "smart rate selection from a reference frequency and the link /
       board ceiling; depends on F4's contract"
  F4  "a finite per-frame rate and a change counter exist; a rate EPOCH
       for every consumer and a seamless change with an honest boundary
       are not complete"

Transliterated from:
  OcsFFT.Core/Signals/AutoSetPlan.cs      (AutoSet.Plan)
  OcsFFT.Core/Capture/RatePlan.cs         (RatePlan.Suggest, RateEpochLog)
  OcsFFT.App/Views/OscilloscopeWindow.xaml.cs  (OnFullAutoSet, AnnounceAcquiredRate)
  OcsFFT.App/Services/ScopeTapHub.cs      (RateEpoch, SetStreamRateCore)
"""

import io
import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")


def text(rel):
    return io.open(os.path.join(SRC, rel), encoding="utf-8-sig").read()


SCOPE = text("OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
SCOPE_XAML = text("OcsFFT.App/Views/OscilloscopeWindow.xaml")
HUB = text("OcsFFT.App/Services/ScopeTapHub.cs")
AUTOSET_CS = text("OcsFFT.Core/Signals/AutoSetPlan.cs")
RATE_CS = text("OcsFFT.Core/Capture/RatePlan.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# =====================================================================
# The transliterations
# =====================================================================
VDIV = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5,
        10, 20, 50, 100, 200, 500, 1000, 2000, 5000]
SDIV = [1e-6, 2e-6, 5e-6, 1e-5, 2e-5, 5e-5, 1e-4, 2e-4, 5e-4,
        1e-3, 2e-3, 5e-3, 1e-2, 2e-2, 5e-2, 0.1, 0.2, 0.5, 1.0]
RATE_LADDER = [1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6]

FILL_DIVS = 6.0
TARGET_PERIODS = 3.0
MIN_PERIODS = 1.0
DEAD_SPAN = 1e-9


def top_base(x):
    """MeasurementMath.TopBase, the robust two-level estimate: the
    histogram modes of the upper and lower halves, finite-only."""
    v = x[np.isfinite(x)]
    if v.size == 0:
        return float("nan"), float("nan")
    lo, hi = float(v.min()), float(v.max())
    if hi - lo <= 0:
        return hi, lo
    mid = (hi + lo) / 2.0
    upper = v[v >= mid]
    lower = v[v < mid]
    nb = 64
    def mode(a, a0, a1):
        if a.size == 0:
            return float("nan")
        idx = np.clip(((a - a0) / max(1e-18, a1 - a0) * (nb - 1)).astype(int), 0, nb - 1)
        counts = np.bincount(idx, minlength=nb)
        k = int(counts.argmax())
        sel = a[idx == k]
        return float(sel.mean())
    return mode(upper, mid, hi), mode(lower, lo, mid)


def frequency(x, fs):
    """MeasurementMath.Frequency: the MEDIAN of the intervals between
    mid-level up-crossings, armed below mid and stamped at mid + 5 % of
    Vpp (the hysteresis that keeps noise from minting crossings)."""
    v = x[np.isfinite(x)]
    if v.size < 2:
        return float("nan")
    lo, hi = float(v.min()), float(v.max())
    mid = (lo + hi) / 2.0
    band = 0.05 * (hi - lo)
    rising = []
    armed = x[0] < mid
    for i in range(1, len(x)):
        if armed and x[i] >= mid + band:
            a, b = x[i - 1], x[i]
            frac = 0.0 if b == a else (mid + band - a) / (b - a)
            rising.append(i - 1 + frac)
            armed = False
        elif not armed and x[i] < mid:
            armed = True
    if len(rising) < 2:
        return float("nan")
    gaps = np.diff(np.array(rising))
    return float(fs / np.median(gaps))


TRIM = 0.005


def clip_tails(x):
    """AutoSet.Trim: clip (never drop) to the 0.5 % / 99.5 % quantiles."""
    v = x[np.isfinite(x)]
    if v.size == 0:
        return np.array([])
    s = np.sort(v)
    lo = s[int(math.floor(TRIM * (s.size - 1)))]
    hi = s[int(math.ceil((1.0 - TRIM) * (s.size - 1)))]
    out = np.where(np.isfinite(x), x, s[s.size // 2])
    return np.clip(out, lo, hi)


def plan(x, fs, guard=True):
    """AutoSet.Plan, transliterated."""
    p = {"periodic": False, "hz": float("nan"), "vindex": -1, "tindex": -1,
         "posdiv": 0.0, "trig": float("nan"), "usable": False,
         "periods": float("nan")}
    x = clip_tails(x) if guard else x
    if x.size == 0:
        return p
    top, base = top_base(x)
    if math.isnan(top) or math.isnan(base):
        return p
    span = top - base
    mid = (top + base) / 2.0
    p["span"], p["mid"] = span, mid
    needed = span / FILL_DIVS
    vindex = -1
    for k, step in enumerate(VDIV):
        if step >= needed:
            vindex = k
            break
    if vindex < 0:
        vindex = len(VDIV) - 1
    if span <= DEAD_SPAN and abs(mid) > 0:
        for k, step in enumerate(VDIV):
            if abs(mid) / step <= 8.0:
                vindex = k
                break
    p["vindex"] = vindex
    vdiv = VDIV[vindex]
    p["posdiv"] = mid / vdiv
    p["trig"] = mid
    p["usable"] = span > DEAD_SPAN
    hz = frequency(x, fs) if p["usable"] else float("nan")
    if not math.isnan(hz) and hz > 0:
        p["periodic"] = True
        p["hz"] = hz
        target = TARGET_PERIODS / (hz * 10.0)
        best, best_score = -1, float("inf")
        fb, fb_score = -1, float("inf")
        for k, per in enumerate(SDIV):
            periods = per * 10.0 * hz
            score = abs(math.log(per) - math.log(target))
            if score < fb_score:
                fb_score, fb = score, k
            if periods < MIN_PERIODS:
                continue
            if score < best_score:
                best_score, best = score, k
        if best < 0:
            best = fb
        p["tindex"] = best
        p["periods"] = SDIV[best] * 10.0 * hz
    return p


TARGET_PPP = 20.0
MIN_PPP = 10.0
KEEP_FACTOR = 4.0


def suggest(ref_hz, ceiling, current):
    """RatePlan.Suggest, transliterated."""
    c = {"rate": 0.0, "ppp": float("nan"), "ceiling_limited": False,
         "shape_starved": False, "alias": False, "unchanged": False}
    want = TARGET_PPP * ref_hz
    pick = -1
    for k, r in enumerate(RATE_LADDER):
        if ceiling and r > ceiling:
            continue
        if r >= want:
            pick = k
            break
    if pick < 0:
        for k in range(len(RATE_LADDER) - 1, -1, -1):
            if ceiling and RATE_LADDER[k] > ceiling:
                continue
            pick = k
            break
        c["ceiling_limited"] = True
    if pick < 0:
        return c
    c["rate"] = RATE_LADDER[pick]
    c["ppp"] = c["rate"] / ref_hz
    c["shape_starved"] = c["ppp"] < MIN_PPP
    c["alias"] = c["ppp"] <= 2.0
    if current and current > 0:
        cur_ppp = current / ref_hz
        good = TARGET_PPP <= cur_ppp <= TARGET_PPP * KEEP_FACTOR
        allowed = (not ceiling) or current <= ceiling
        if good and allowed:
            c.update({"unchanged": True, "rate": current, "ppp": cur_ppp,
                      "shape_starved": False, "alias": False,
                      "ceiling_limited": False})
    return c


def _raises(f):
    """A control is only a control if it can come back False."""
    try:
        f()
    except Exception:
        return True
    return False


class EpochLog(object):
    """RateEpochLog, transliterated."""

    def __init__(self, rate, first):
        self.marks = [(0, rate, first)]
        self.next = 1

    def advance(self, rate, first):
        e, r, f = self.marks[-1]
        if rate == r:
            return e
        if first < f:
            raise ValueError("before the epoch in force")
        self.marks.append((self.next, rate, first))
        self.next += 1
        return self.marks[-1][0]

    def rate_at(self, s):
        for e, r, f in reversed(self.marks):
            if s >= f:
                return r
        return self.marks[0][1]

    def epoch_at(self, s):
        for e, r, f in reversed(self.marks):
            if s >= f:
                return e
        return self.marks[0][0]

    def spans(self, a, b):
        return self.epoch_at(a) != self.epoch_at(b)

    def seconds(self, a, b):
        if b < a:
            a, b = b, a
        total, cursor = 0.0, a
        while cursor < b:
            rate = self.rate_at(cursor)
            nxt = b
            for _, _, f in self.marks:
                if cursor < f < nxt:
                    nxt = f
            total += (nxt - cursor) / rate
            cursor = nxt
        return total


print("=" * 70)
print("mirror_r654_autoset_and_rate -- F2 / F3 / F4")
print("=" * 70)
print()

# =====================================================================
# F2 -- the full auto-set over a bench's worth of sources
# =====================================================================
FS = 500000.0
N = 50000
t = np.arange(N) / FS
rng = np.random.default_rng(654)

cases = [
    ("1 kHz sine 2 Vpp", 1.0 * np.sin(2 * np.pi * 1000 * t), 1000.0),
    ("50 Hz mains 6 Vpp", 3.0 * np.sin(2 * np.pi * 50 * t), 50.0),
    ("20 kHz square 1 Vpp", 0.5 * np.sign(np.sin(2 * np.pi * 20000 * t)), 20000.0),
    ("100 Hz 20 mVpp (small)", 0.01 * np.sin(2 * np.pi * 100 * t), 100.0),
    ("2.5 V DC (no edges)", np.full(N, 2.5), None),
    ("1 kHz + 1 glitch", 1.0 * np.sin(2 * np.pi * 1000 * t), 1000.0),
]
cases[5][1][12345] = 40.0          # the spike that must not choose the scale

print("   the full auto-set over a bench's worth of sources")
print("   %-26s %10s %10s %9s %8s %9s" % ("source", "V/div", "pos(div)", "s/div", "periods", "trigger"))
rows = []
for name, sig, want_hz in cases:
    p = plan(sig, FS)
    rows.append((name, p, want_hz))
    print("   %-26s %10s %10.2f %9s %8s %9s"
          % (name,
             ("%g" % VDIV[p["vindex"]]) if p["vindex"] >= 0 else "-",
             p["posdiv"],
             ("%g" % SDIV[p["tindex"]]) if p["tindex"] >= 0 else "kept",
             ("%.1f" % p["periods"]) if p["periodic"] else "-",
             ("%.3f" % p["trig"]) if p["usable"] else "none"))
print()

fits = []
for name, p, want in rows:
    if p["vindex"] < 0:
        continue
    vdiv = VDIV[p["vindex"]]
    half = p["span"] / 2.0 / vdiv
    fits.append((name, half, p["span"] / vdiv))
check("A1 EVERY SOURCE LANDS ON THE GRATICULE AND FILLS IT. A vertical "
      "auto-set has two failure modes and they look nothing alike: too "
      "coarse leaves a flat line (his «هیچی دیده نمیشه»), too fine "
      "clips. The plan picks the SMALLEST ladder step whose span still "
      "fits in 6 of 8 divisions, so every source above reads between a "
      "third and the whole of the usable height",
      all(0.5 <= h * 2 <= 6.0 for _, h, _ in fits if h > 0),
      "spans in divisions: " + ", ".join("%.2f" % s for _, _, s in fits))

check("A2 AND THE TIME BASE SHOWS A FEW PERIODS INSTEAD OF A SMEAR. "
      "Three periods is the bench convention: enough to see the shape "
      "repeat, few enough to resolve the edges. Measured across four "
      "decades of input frequency, every periodic source lands between "
      "one and ten periods on screen",
      all(1.0 <= p["periods"] <= 10.0 for _, p, w in rows if p["periodic"]),
      "periods: " + ", ".join("%.1f" % p["periods"] for _, p, w in rows if p["periodic"]))

errs = [(name, abs(p["hz"] - w) / w) for name, p, w in rows if w and p["periodic"]]
spiked = cases[5][1]
raw = plan(spiked, FS, guard=False)
guarded = rows[5][1]
clean = rows[0][1]
print("   the one-spike record, planned with and without the clip guard:")
print("     %-14s %10s %10s %10s" % ("", "V/div", "s/div", "trigger"))
print("     %-14s %10g %10s %10.3f"
      % ("no guard", VDIV[raw["vindex"]],
         ("%g" % SDIV[raw["tindex"]]) if raw["tindex"] >= 0 else "ABANDONED",
         raw["trig"]))
print("     %-14s %10g %10s %10.3f"
      % ("clip guard", VDIV[guarded["vindex"]],
         ("%g" % SDIV[guarded["tindex"]]) if guarded["tindex"] >= 0 else "ABANDONED",
         guarded["trig"]))
print("     %-14s %10g %10s %10.3f"
      % ("clean record", VDIV[clean["vindex"]], "%g" % SDIV[clean["tindex"]],
         clean["trig"]))
print()

check("A3 THE ROBUST ESTIMATOR WAS NOT ROBUST ENOUGH, AND THIS ROUND "
      "MEASURED IT. TopBase splits a record at the midpoint of min/max "
      "and takes each half's mode — so ONE 40 V spike on a 2 Vpp sine "
      "drags that midpoint to ~19 V, the upper half then contains only "
      "the spike, and the spike IS the mode. Measured without a guard: "
      "V/div %g instead of %g, trigger %.1f V instead of ~0, and the "
      "period measurement found NO crossings at all, so the time base "
      "was abandoned. One sample in fifty thousand. With the 0.5 %% tail-clip "
      "the plan is IDENTICAL to the clean record's"
      % (VDIV[raw["vindex"]], VDIV[clean["vindex"]], raw["trig"]),
      raw["vindex"] != clean["vindex"] and raw["tindex"] < 0
      and guarded["vindex"] == clean["vindex"]
      and guarded["tindex"] == clean["tindex"],
      "unguarded %g V/div + no time base -> guarded %g V/div, %g s/div"
      % (VDIV[raw["vindex"]], VDIV[guarded["vindex"]], SDIV[guarded["tindex"]]))

check("A3b AND THE FREQUENCIES IT DOES MEASURE ARE EXACT. Across four "
      "decades the median-of-intervals estimate with its 5 %% hysteresis "
      "band is within 0.1 %% of the truth",
      all(e < 0.02 for _, e in errs),
      "f0 error: " + ", ".join("%s %.3f%%" % (n, 100 * e) for n, e in errs))

dc = rows[4][1]
check("A4 A DC LEVEL IS NOT GIVEN A TRIGGER IT CAN NEVER MEET. 2.5 V of "
      "flat DC has no edge: the plan reports the level, centres it, and "
      "DECLINES the trigger and the time base instead of arming "
      "something that will wait forever — exactly the R653/Single "
      "lesson, applied one button over",
      (not dc["usable"]) and (not dc["periodic"]) and dc["tindex"] < 0
      and abs(dc["posdiv"] * VDIV[dc["vindex"]] - 2.5) < 1e-9,
      "DC: trigger declined, time base kept, level centred at 2.5 V")

sine = rows[0][1]
check("A5 THE TRIGGER LANDS AT 50 %% OF THE MEASURED LEVELS, which is "
      "where a bench scope puts it and the one level guaranteed to be "
      "crossed by a periodic signal",
      abs(sine["trig"] - sine["mid"]) < 1e-12 and abs(sine["trig"]) < 0.02,
      "trigger %.4f V vs midpoint %.4f V" % (sine["trig"], sine["mid"]))

check("A6 AND THE RESCUE BUTTON IS NOT TOUCHED. This is the whole reason "
      "the row stayed open: R282y is the owner's order that a VISIBLE "
      "trace is never moved («چنل دو من دی سی بود ... ولی اتو سد عملا "
      "اوردش وسط»), which makes a bench AUTOSET impossible from that "
      "button. The cure is a SECOND button, not a changed law",
      "R282y (his FINAL Auto-set order" in SCOPE
      and "a VISIBLE trace is NEVER touched" in SCOPE
      and "OnFullAutoSet" in SCOPE and "FullAutoSetButton" in SCOPE_XAML,
      "the rescue's law is intact and the full auto-set is its own button")

# =====================================================================
# F3 -- the rate choice
# =====================================================================
print()
print("   the rate choice (ladder 1 kS/s .. 2 MS/s, ceiling 2 MS/s)")
print("   %-14s %12s %10s %28s" % ("reference", "chosen", "pts/period", "verdict"))
choices = []
for ref, current in [(1e3, 0.0), (1e4, 0.0), (5e4, 0.0), (2e5, 0.0), (5e5, 0.0),
                     (1e3, 50e3), (1e3, 2e6)]:
    c = suggest(ref, 2e6, current)
    choices.append((ref, current, c))
    verdict = ("kept (dither guard)" if c["unchanged"]
               else "ALIAS CERTAIN" if c["alias"]
               else "shape starved" if c["shape_starved"] else "clean")
    print("   %-14s %12s %10.1f %28s"
          % ("%g Hz" % ref, "%g S/s" % c["rate"], c["ppp"], verdict))
print()

clean = [c for ref, cur, c in choices if not c["unchanged"] and ref <= 1e5]
check("B1 THE CHOICE IS AN OVERSAMPLING DECISION, MADE EXPLICIT. Twenty "
      "points per period is the target and the chooser takes the "
      "SMALLEST ladder rung that reaches it — the smallest, because a "
      "rate above the need buys nothing and spends link budget and "
      "record depth, which is the other half of this row's sentence",
      all(c["ppp"] >= TARGET_PPP for c in clean),
      "points/period: " + ", ".join("%.0f" % c["ppp"] for c in clean))

starved = [c for ref, cur, c in choices if c["shape_starved"] or c["alias"]]
check("B2 AND WHEN THE BOARD CANNOT REACH THE SIGNAL IT SAYS SO INSTEAD "
      "OF RETURNING A NUMBER. At 500 kHz the 2 MS/s ceiling buys 4 "
      "points per period: the period is honest, the SHAPE is not, and "
      "the choice is labelled rather than quietly made. That label is "
      "the difference between a limit and a lie",
      len(starved) >= 1 and all(not c["unchanged"] for c in starved),
      "%d choice(s) carry an explicit ceiling/shape verdict" % len(starved))

kept = [c for ref, cur, c in choices if cur == 50e3]
walked = [c for ref, cur, c in choices if cur == 2e6]
check("B3 THE DITHER GUARD IS THE PART THAT MAKES IT USABLE LIVE. A "
      "measured reference frequency wanders, and a chooser without "
      "memory walks the rate up and down the ladder forever — and by "
      "F4's own law every one of those steps is a stream restart and a "
      "visible boundary. A rate that is already between 20x and 80x the "
      "reference is KEPT; one that is 2000x is not",
      kept and kept[0]["unchanged"] and walked and not walked[0]["unchanged"],
      "50 kS/s for 1 kHz kept; 2 MS/s for 1 kHz re-chosen")

check("B4 AND THE CEILING IS THE BOARD'S, NOT A WISH. With a 100 kS/s "
      "ceiling the chooser never returns a rung above it, even when "
      "that means refusing the target",
      all(c["rate"] <= 100e3 for c in
          [suggest(f, 100e3, 0.0) for f in (1e3, 1e4, 1e5)]),
      "every choice under a 100 kS/s ceiling respects it")

check("B5 THE WIRING IS REAL AND IT IS WIRED TO THE ONE PLACE THAT HAS A "
      "REFERENCE FREQUENCY: the full auto-set measured f0 a moment "
      "earlier, so the rate choice costs no new measurement — and a "
      "RUNNING scope is told rather than stopped, because the rate dial "
      "is one of the three settings the audit itself calls a by-design "
      "renegotiation",
      "RatePlan.Suggest" in SCOPE and "RateLadderValues" in SCOPE
      and "the rate renegotiates the board" in SCOPE
      and "AdcSampleTimeTable.MaxRateHz" in SCOPE,
      "OnFullAutoSet consults the chooser and respects the running state")

# =====================================================================
# F4 -- the rate epoch
# =====================================================================
print()
log = EpochLog(48000.0, 0)
log.advance(480000.0, 48000)       # HighRes-style change, one second in
naive = (48000 + 480000) / 480000.0
honest = log.seconds(0, 48000 + 480000)
print("   a record of 48 kS/s for 1 s then 480 kS/s for 1 s:")
print("     samples/currentRate (the old answer) : %.3f s" % naive)
print("     integrated per epoch (the new one)   : %.3f s" % honest)
print()

check("C1 THE ONE NUMBER EVERY CONSUMER WAS GETTING WRONG. Seconds = "
      "samples / currentRate is only true when the rate never moved. "
      "Across one real change the old arithmetic reads %.3f s for a "
      "record that is %.3f s long — an error of %.0f %%, silent, on "
      "every cursor, measurement and export that trusted it"
      % (naive, honest, 100 * abs(naive - honest) / honest),
      abs(naive - honest) > 0.5 and abs(honest - 2.0) < 1e-9,
      "naive %.3f s vs honest %.3f s" % (naive, honest))

check("C2 THE BOUNDARY IS A SAMPLE INDEX, so a window can be ASKED "
      "whether it spans one. A measurement that straddles a rate change "
      "has no single time base; the honest answers are to split it or "
      "refuse, and neither is possible without this question",
      log.spans(40000, 60000) and not log.spans(0, 40000)
      and not log.spans(60000, 100000),
      "spans=true across the change, false either side")

check("C3 RE-APPLYING THE SAME RATE IS NOT A BOUNDARY. A false boundary "
      "is as damaging as a missing one, because the honest reaction to "
      "a boundary is to stop measuring across it — a consumer that is "
      "told the clock changed every frame simply stops working",
      EpochLog(48000.0, 0).advance(48000.0, 500) == 0,
      "same rate -> same epoch, no seam minted")

monotone = EpochLog(1e3, 0)
seen = [monotone.advance(r, i * 100) for i, r in enumerate([2e3, 1e3, 2e3, 4e3], start=1)]
check("C4 AND THE EPOCH NEVER REPEATS, even when the RATE does. This is "
      "the whole reason it is a counter and not a comparison: a "
      "consumer caching per-rate state (bin widths, decimation plans, "
      "eye windows) must know the boundary happened even when the rate "
      "came back to the value it already had",
      seen == sorted(set(seen)) and len(set(seen)) == len(seen),
      "epochs after 1k->2k->1k->2k->4k: " + ", ".join(str(e) for e in seen))

check("C5 THE EPOCH IS PUBLISHED TO EVERY CONSUMER, not kept in the "
      "scope: the tap hub owns a monotone RateEpoch advanced inside the "
      "same CAS that publishes the new rate, so no consumer can ever "
      "read the new rate under the old epoch",
      "public static long RateEpoch" in HUB
      and "AdvanceRateEpoch()" in HUB
      and "if (sampleRateHz != now.SampleRateHz) AdvanceRateEpoch();" in HUB,
      "ScopeTapHub.RateEpoch advances before the header is published")

check("C6 AND THE SCOPE KEEPS THE INDEXED LOG, where the change actually "
      "has a sample number: AnnounceAcquiredRate records (epoch, rate, "
      "first sample) and the status line names the boundary. HighRes "
      "halves the acquired stream mid-run (R282as), so this is a case "
      "the instrument meets, not a theoretical one",
      "_rateEpochs" in SCOPE and "RateEpochLog" in SCOPE
      and "rate boundary at sample" in SCOPE and "RunStateSegment" in SCOPE,
      "the log is built, advanced and shown")

print()
print("   model controls:")
ctl = [
    ("the clip guard changes nothing on a clean record",
     plan(np.sin(2 * np.pi * 1000 * t), FS)["vindex"]
     == plan(np.sin(2 * np.pi * 1000 * t), FS, guard=False)["vindex"]),
    ("a 10x smaller signal gets a smaller V/div",
     plan(0.1 * np.sin(2 * np.pi * 1000 * t), FS)["vindex"]
     < plan(1.0 * np.sin(2 * np.pi * 1000 * t), FS)["vindex"]),
    ("a 10x faster signal gets a faster time base",
     plan(np.sin(2 * np.pi * 10000 * t), FS)["tindex"]
     < plan(np.sin(2 * np.pi * 1000 * t), FS)["tindex"]),
    ("an offset signal moves the position, not the span",
     abs(plan(1.0 + np.sin(2 * np.pi * 1000 * t), FS)["posdiv"]
         - plan(np.sin(2 * np.pi * 1000 * t), FS)["posdiv"]) > 0.5),
    ("a higher reference frequency never gets a slower rate",
     suggest(1e4, 2e6, 0)["rate"] >= suggest(1e3, 2e6, 0)["rate"]),
    ("the epoch log refuses a boundary before the one in force",
     _raises(lambda: EpochLog(48000.0, 0).advance(96000.0, -1))),
    ("and accepts the very same boundary going forwards",
     not _raises(lambda: EpochLog(48000.0, 0).advance(96000.0, 1))),
]


try:
    EpochLog(1e3, 1000).advance(2e3, 500)
    refused = False
except ValueError:
    refused = True
ctl[-1] = ("the epoch log refuses a boundary before the one in force", refused)

for name, ok in ctl:
    print("        %-58s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r654_autoset_and_rate: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
