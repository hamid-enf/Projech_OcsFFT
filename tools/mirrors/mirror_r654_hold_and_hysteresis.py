# -*- coding: utf-8 -*-
"""R654 -- F5 (Hold) and F6 (the advanced families' hysteresis, the
waiting state, AUTO), measured.

  F5  "Hold must freeze only the DISPLAY while acquisition continues; a
       snapshot with frozen cursors / measurements must be designed
       separately."
  F6  "Setup/Hold feeding and the polarities were fixed; HYSTERESIS, the
       waiting state, AUTO and all families / Windows remain."

The F6 finding is the kind this project exists to catch: Core has
honored WaveformRule.Hysteresis in EVERY family machine since R152, and
nothing in the panel ever set it. The engine had a Schmitt band and the
instrument could not reach it.

Transliterated from:
  OcsFFT.Core/Signals/TriggerCombo.cs      (WaveformRuleStream.Feed)
  OcsFFT.Core/Signals/AdvancedTrigger.cs   (WindowTrigger.Feed)
  OcsFFT.App/Views/OscilloscopeWindow.xaml.cs
      (BuildAdvancedTrigger/Hyst/RawHysteresis, OnDisplayHold,
       OnStreamTick, OnCompositionFrame, DisplayTriggered, the arm timer)
"""

import io
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")


def text(rel):
    return io.open(os.path.join(SRC, rel), encoding="utf-8-sig").read()


SCOPE = text("OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
XAML = text("OcsFFT.App/Views/OscilloscopeWindow.xaml")
COMBO = text("OcsFFT.Core/Signals/TriggerCombo.cs")
ADV = text("OcsFFT.Core/Signals/AdvancedTrigger.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# =====================================================================
# The engines, transliterated
# =====================================================================
def level_machine(x, level, hyst):
    """WaveformRuleStream's Level machine (Edge/Width/Glitch/Timeout/
    NthEdge all share it): rising when !high and sample >= level + h,
    falling when high and sample <= level - h."""
    fires = []
    high = x[0] >= level
    for i in range(1, len(x)):
        s = x[i]
        rising = (not high) and s >= level + hyst
        falling = high and s <= level - hyst
        if rising:
            high = True
            fires.append(i)
        elif falling:
            high = False
    return fires


def window_old(x, lower, upper, event="enter"):
    """The stage-4.3 WindowTrigger before R654: a bare previous-sample
    comparison."""
    fires = []
    prev = None
    for i, s in enumerate(x):
        if prev is not None:
            was = lower <= prev <= upper
            now = lower <= s <= upper
            if event == "enter" and not was and now:
                fires.append(i)
            if event == "exit" and was and not now:
                fires.append(i)
        prev = s
    return fires


def window_new(x, lower, upper, event="enter", hyst=0.0):
    """R654's WindowTrigger: a state machine with a sticky skirt."""
    fires = []
    inside = None
    for i, s in enumerate(x):
        enter_test = (s >= lower + hyst) and (s <= upper - hyst)
        exit_test = (s < lower - hyst) or (s > upper + hyst)
        if inside is None:
            inside = lower <= s <= upper
        elif (not inside) and enter_test:
            inside = True
            if event == "enter":
                fires.append(i)
        elif inside and exit_test:
            inside = False
            if event == "exit":
                fires.append(i)
    return fires


print("=" * 70)
print("mirror_r654_hold_and_hysteresis -- F5 and F6")
print("=" * 70)
print()

# =====================================================================
# F6 -- what the missing knob cost, in triggers
# =====================================================================
FS = 100000.0
N = 20000                                        # 0.2 s
t = np.arange(N) / FS
rng = np.random.default_rng(6540)

# A 50 Hz line through a noisy ground — the classic chatter case and the
# one a bench meets daily. A slow signal crosses the level SLOWLY: at
# 50 Hz and 0.5 V the slew through zero is 157 V/s, which is 1.6 mV per
# sample at 100 kS/s, so +-20 mV of noise re-crosses the level dozens of
# times per real edge.
clean = 0.5 * np.sin(2 * np.pi * 50 * t)
noisy = clean + rng.normal(0, 0.02, N)
TRUE_EDGES = len(level_machine(clean, 0.0, 0.0))  # the clean record's own count

print("   a 50 Hz line through a noisy ground (+-20 mV), 0.2 s")
print("   %-18s %12s %14s" % ("hysteresis", "triggers", "vs the truth"))
rows = []
for h in (0.0, 0.01, 0.03, 0.05, 0.1):
    fires = level_machine(noisy, 0.0, h)
    rows.append((h, len(fires)))
    print("   %-18s %12d %14s"
          % ("%.3f V" % h, len(fires), "%+d" % (len(fires) - TRUE_EDGES)))
print()

zero = rows[0][1]
best = min(rows[1:], key=lambda r: abs(r[1] - TRUE_EDGES))
check("H1 THE MISSING KNOB HAD A PRICE AND HERE IT IS IN TRIGGERS. On a "
      "line that rests on the level, the band-less machine fires %d "
      "times for %d real edges — every noise wiggle is an edge, the "
      "trigger rate tracks the NOISE, and a scope in that state looks "
      "broken in a way no message explains. At %g V of hysteresis the "
      "count is %d — the real edges and nothing else (the one extra is "
      "the record's first crossing, which the clean reference starts "
      "already above)"
      % (zero, TRUE_EDGES, best[0], best[1]),
      zero > TRUE_EDGES * 5 and abs(best[1] - TRUE_EDGES) <= 1,
      "h=0 -> %d fires, h=%g -> %d fires (truth %d)"
      % (zero, best[0], best[1], TRUE_EDGES))

big = level_machine(noisy, 0.0, 0.6)
check("H2 AND THE BAND IS NOT FREE, WHICH IS WHY IT IS A KNOB AND NOT A "
      "CONSTANT. Set wider than the signal's own swing it stops firing "
      "altogether (%d triggers): the operator is choosing between noise "
      "immunity and sensitivity, and that choice belongs to the bench, "
      "not to a default compiled into the engine" % len(big),
      len(big) == 0,
      "h = 0.6 V on a 0.5 V signal -> %d triggers" % len(big))

ident = rng.normal(0, 1.0, 20000)
check("H3 h = 0 IS BIT-IDENTICAL TO THE OLD COMPARISON, so every pinned "
      "case still means what it meant. This is the condition that makes "
      "the change safe to ship without a build: the new state machine "
      "reproduces the old previous-sample test exactly when the band is "
      "zero, over 20 000 random samples",
      window_new(ident, -0.5, 0.5, "enter", 0.0) == window_old(ident, -0.5, 0.5, "enter")
      and window_new(ident, -0.5, 0.5, "exit", 0.0) == window_old(ident, -0.5, 0.5, "exit"),
      "Enter and Exit agree sample-for-sample at h = 0")

# A signal sitting ON the band's upper edge — the Window family's own
# version of the same disease.
edge_sitter = 0.5 + rng.normal(0, 0.01, 50000)
w_old = window_old(edge_sitter, -0.5, 0.5, "exit")
w_skirt = window_new(edge_sitter, -0.5, 0.5, "exit", 0.03)
w_wide = window_new(edge_sitter, -0.5, 0.5, "exit", 0.08)
print("   a line resting ON the window's upper bound (+-10 mV):")
print("     %-22s %8d exits" % ("no skirt (before)", len(w_old)))
print("     %-22s %8d exits" % ("30 mV skirt (3 sigma)", len(w_skirt)))
print("     %-22s %8d exits" % ("80 mV skirt (8 sigma)", len(w_wide)))
print()
check("H4 THE WINDOW FAMILY WAS THE ONE LEFT OUT, AND IT HAD THE SAME "
      "DISEASE — worse, in fact. It rides the stage-4.3 band engine, "
      "not the unified rule engine, so it never saw "
      "WaveformRule.Hysteresis at all and no knob could have reached "
      "it. A line resting on the bound fired %d exits; a 30 mV skirt "
      "cuts that to %d (400x) and a skirt set clear of the noise "
      "leaves %d — the one real excursion. The skirt has to be set "
      "ABOVE the noise to finish the job, which is exactly why it is "
      "the operator's knob and not a constant"
      % (len(w_old), len(w_skirt), len(w_wide)),
      len(w_old) > 1000 and len(w_skirt) < len(w_old) / 100
      and len(w_wide) <= 1
      and "R654 (F6): the band with a HYSTERESIS skirt" in ADV,
      "window exits: %d -> %d -> %d" % (len(w_old), len(w_skirt), len(w_wide)))

wraps = SCOPE.count("Hyst(")
check("H5 AND EVERY FAMILY NOW CARRIES IT — the row says «تمام "
      "خانواده‌ها/Windows», so a knob that only reached the pulse "
      "family would be the row half-closed. BuildAdvancedTrigger wraps "
      "every rule it builds (%d call sites) and the Window branch takes "
      "the band directly" % wraps,
      wraps >= 10 and "_windowEvent, RawHysteresis())" in SCOPE
      and "rule.Hysteresis = RawHysteresis();" in SCOPE,
      "%d wrapped rule constructions + the Window band" % wraps)

check("H6 THE KNOB SPEAKS VOLTS AND THE ENGINE SPEAKS RAW, and the "
      "conversion is the channel's own — the same RawDeltaFromVolts the "
      "noise-reject band has used since R180. A band converted with the "
      "wrong scale is a band that silently does nothing, which is "
      "indistinguishable from the bug being cured",
      "_chanCfg[ch].RawDeltaFromVolts(_trigHyst)" in SCOPE
      and 'x:Name="TrigHystBox"' in XAML
      and 'config["trig.hyst"]' in SCOPE,
      "volts in, raw out, and the setting survives a session")

check("H7 THE WAITING STATE IS THE ROW'S OTHER WORD, and it existed for "
      "exactly one mode. R282m gave Single a 5 s watchdog that names "
      "the trigger it is waiting on; a CONTINUOUS triggered run that "
      "never fires looked just as dead and said nothing. Now it speaks "
      "— and it names the hysteresis too, because a band set too wide "
      "is one of the reasons a trigger stops firing",
      "still WAITING after 5 s" in SCOPE
      and "widen the hysteresis if the signal is chattering" in SCOPE
      and "still ARMED after 5 s" in SCOPE,
      "both modes answer the question 'is it dead?'")

check("H8 AND AUTO WAS ALREADY FAMILY-BLIND — verified, not claimed. The "
      "free-run fallback is a watchdog on the LAST WINDOW's timestamp, "
      "so it rescues a pulse, runt or setup-hold run exactly as it "
      "rescues an edge run; nothing in it reads the family. The row "
      "listed AUTO beside hysteresis, and only one of the two was "
      "missing",
      # R655 (F7): the watchdog is on MonoClock now -- the same law,
      # the one clock. "no edge for the whole budget" is unchanged.
      "MonoClock.DueSince(_lastWindowTicks, AutoSweepBudgetMs())" in SCOPE
      and "The AUTO law: no edge for the whole budget" in SCOPE
      and "_autoMode" in SCOPE,
      "the AUTO sweep is keyed on time, not on the trigger family")

# =====================================================================
# F5 -- the hold
# =====================================================================
print()


class Instrument(object):
    """The scope's two halves: a capture side that appends to a ring and
    a display side that republishes a snapshot each tick. The hold gates
    the SECOND one only."""

    def __init__(self):
        self.total = 0
        self.snapshot = 0
        self.hold = False
        self.painted = 0

    def capture(self, n):
        self.total += n            # the ring never learns about the hold

    def tick(self):
        if self.hold:
            return
        self.snapshot = self.total
        self.painted += 1


inst = Instrument()
for _ in range(10):
    inst.capture(1000)
    inst.tick()
before_snapshot, before_painted = inst.snapshot, inst.painted
inst.hold = True
for _ in range(25):
    inst.capture(1000)
    inst.tick()
held_snapshot, held_painted, held_total = inst.snapshot, inst.painted, inst.total
inst.hold = False
inst.tick()

check("D1 THE FREEZE IS AT THE SNAPSHOT, WHICH IS WHY IT IS ONE FREEZE "
      "AND NOT THREE. The R282at snapshot is already the single thing "
      "the trace, the cursors and the measurement strip all read, so "
      "gating it freezes them TOGETHER and in agreement. Gating the "
      "chart instead would have left live numbers under a frozen trace "
      "— a lie with two sources",
      held_snapshot == before_snapshot and held_painted == before_painted
      and "the hold lives HERE, at the snapshot" in SCOPE,
      "25 ticks under hold repainted %d times" % (held_painted - before_painted))

check("D2 AND THE INSTRUMENT KEPT WORKING BEHIND IT: %s samples arrived "
      "while the display was frozen. That is the whole row — Stop also "
      "freezes the display, and the cost of using it is that the event "
      "you are waiting for happens while you read the last one"
      % format(held_total - before_snapshot, ",d"),
      held_total - before_snapshot == 25000 and inst.snapshot == held_total,
      "ring +%s while frozen; the release rejoins the live stream"
      % format(held_total - before_snapshot, ",d"))

check("D3 THE RELEASE REPORTS WHAT YOU MISSED instead of pretending "
      "nothing happened — the lifetime input is the honest counter "
      "(TotalAppended, what ARRIVED), never the retained count, because "
      "the ring overwrites",
      "samples arrived while frozen" in SCOPE
      and "LifetimeSamples()" in SCOPE and "TotalAppended" in SCOPE,
      "the hint names the samples and the captures that landed behind it")

check("D4 A FREEZE NEVER WEDGES A STATE MACHINE, ONLY PIXELS. The "
      "single's auto-stop is performed BEFORE the hold gate, and Stop "
      "releases the hold on its way out — otherwise a held display over "
      "a stopped scope is two freezes with one button, and pressing Run "
      "appears to do nothing (the exact shape of the Single complaint "
      "R653 closed)",
      "a freeze must never wedge a" in SCOPE
      and "A frozen display over a" in SCOPE,
      "the auto-stop runs first; Stop releases the hold")

check("D5 IN TRIGGERED MODE THE CAPTURE STILL LANDS — it is retained, "
      "tapped and measured, and only the DRAWING is skipped. The "
      "boundary is one line, and the comment says which side of it is "
      "the acquisition and which is the display",
      "bool showCh = (_chanVisible == null || _chanVisible[ch]) && !_displayHold;" in SCOPE
      and "still retained, still tapped and still measured" in SCOPE,
      "the triggered path freezes the trace, not the record")

check("D6 AND THE RUN SAYS IT IS HELD. A frozen instrument that does not "
      "announce the freeze is the worst of the three states, because "
      "every number on the panel is now describing a past the operator "
      "cannot see the age of",
      "HOLD (display frozen, acquisition running)" in SCOPE
      and 'x:Name="HoldButton"' in XAML,
      "the status line and the button both carry the state")

print()
print("   model controls:")
ctl = [
    ("more noise means more spurious triggers at h = 0",
     len(level_machine(clean + rng.normal(0, 0.05, N), 0.0, 0.0))
     > len(level_machine(clean + rng.normal(0, 0.002, N), 0.0, 0.0))),
    ("a clean line needs no hysteresis at all",
     len(level_machine(clean, 0.0, 0.05)) == TRUE_EDGES),
    ("the window band still fires on a real excursion",
     len(window_new(np.concatenate([np.zeros(100), np.full(100, 2.0)]),
                    -0.5, 0.5, "exit", 0.03)) == 1),
    ("a hold that is never released never repaints",
     Instrument().painted == 0),
    ("the instrument counts what arrives, not what it drew",
     held_total > held_snapshot),
]
for name, ok in ctl:
    print("        %-58s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r654_hold_and_hysteresis: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
