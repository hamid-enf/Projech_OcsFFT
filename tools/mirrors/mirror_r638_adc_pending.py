#!/usr/bin/env python3
# =====================================================================
# R638 - C10: the nameplate and the silicon, told apart.
#
# His report was «10 بیت گذاشتم، 12-13 نشون داد - این مسخره است»: the
# ADC combo set to 10 bit while the panel measured an ENOB of 12-13.
# Nothing was miscomputed. The combo swaps the HUB HEADER the instant it
# is touched - R262's deliberate law, and the FFT panel's A13 detector
# DEPENDS on it, because comparing the measured ENOB against the SETTING
# is exactly how it catches a run whose samples outclass its nameplate.
# But the BOARD arms its resolution register from the SET_ACQ_CONFIG a
# run start sends. Between a combo touch and the next Run the nameplate
# and the silicon disagree, and nothing beside the combo said so.
#
# THE HALF THE A13 LINE CANNOT SEE. R272's detector fires when the
# measured ENOB sits more than half a bit ABOVE the setting. That is
# only the direction where the ARMED resolution is the higher one -
# armed 16, combo 10, samples visibly too clean. Turn it around: armed
# 8, combo 16. The panel then reads "res 16 bit / ENOB 8", which is not
# suspicious at all - it is what a mediocre 16-bit front end looks like.
# No detector anywhere fires, and the user concludes their hardware is
# poor. L9 enumerates the whole five-rung ladder: of the twenty
# mismatched states, A13 can see exactly ten. The badge measures
# nothing, so it sees all twenty.
#
# THE FIX IS R119'S LAW, NOT A NEW ONE. The transfer family already
# solved this shape, and its XAML comment states the reasoning: "a hint
# is overwritten by the next hint - this badge PERSISTS beside the combo
# while the queued value differs from the streaming one, and clears when
# a run adopts it." R638 gives the ADC combo the same badge, refreshed
# at the same four run start/stop sites plus the combo's own handler.
# The recorded value cannot drift from the announced one because
# ArmRunResolutionBits() is the call that does both.
# =====================================================================
import io
import itertools
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
VIEWS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views")
SCOPE = io.open(os.path.join(VIEWS, "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()
XAML = io.open(os.path.join(VIEWS, "OscilloscopeWindow.xaml"),
               encoding="utf-8-sig").read()
FFT = io.open(os.path.join(VIEWS, "FftAnalyzerWindow.xaml.cs"),
              encoding="utf-8-sig").read()

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


def method_from(src, marker):
    i = src.index(marker)
    j = src.index("\n        {", i) + 1
    open_at = src.index("{", j)
    depth = 0
    for k in range(open_at, len(src)):
        if src[k] == "{":
            depth += 1
        elif src[k] == "}":
            depth -= 1
            if depth == 0:
                return src[open_at:k + 1]
    raise AssertionError("unbalanced braces after %r" % marker)


handler = method_from(SCOPE, "private void OnAdcResolutionChanged(")
pending = method_from(SCOPE, "private bool AdcResolutionPending()")
refresh = method_from(SCOPE, "private void RefreshAdcPendingBadge()")
arm = method_from(SCOPE, "private int ArmRunResolutionBits()")

print("=" * 70)
print("R638 - C10: the ADC nameplate and the silicon, told apart")
print("=" * 70)

print("\n-- 1. the badge, built to R119's shape --")
check("L1 the badge sits beside the combo, collapsed, in the warning "
      "brush - the same shape the transfer family already uses",
      'x:Name="AdcPendingBadge"' in XAML
      and 'x:Name="TransferPendingBadge"' in XAML
      and XAML.index('x:Name="AdcResolutionCombo"')
      < XAML.index('x:Name="AdcPendingBadge"')
      and 'Visibility="Collapsed"' in XAML[XAML.index('x:Name="AdcPendingBadge"'):
                                           XAML.index('x:Name="AdcPendingBadge"') + 200],
      "")

check("L2 the badge is the ONLY new control - the combo keeps its items "
      "and its handler",
      XAML.count('x:Name="AdcPendingBadge"') == 1
      and 'SelectionChanged="OnAdcResolutionChanged"' in XAML
      and XAML.count("<ComboBoxItem Content=\"16 bit\" />") == 1,
      "")

print("\n-- 2. the announced value IS the recorded value --")
check("L3 one call both announces the resolution to the hub and records "
      "it, so they cannot drift apart",
      "_runResolutionBits = AdcResolutionBits();" in arm
      and SCOPE.count("ArmRunResolutionBits()") == 3,
      "%d sites (1 definition + the rolling and triggered run starts)"
      % SCOPE.count("ArmRunResolutionBits()"))

runstarts = [ln.strip() for ln in SCOPE.splitlines()
             if "ScopeTapHub.RunStarted(" in ln]
check("L4 no run start announces a resolution it did not record",
      len(runstarts) == 2
      and all("ArmRunResolutionBits()" in ln for ln in runstarts)
      and all("AdcResolutionBits()" not in ln for ln in runstarts),
      " | ".join(r[:62] for r in runstarts))

print("\n-- 3. the predicate, and where it is read --")
check("L5 pending means exactly: a live run whose armed bits differ from "
      "the combo",
      "if (!_running || AdcResolutionCombo == null) return false;" in pending
      and "return AdcResolutionBits() != _runResolutionBits;" in pending,
      "")

check("L6 the badge refresh rides every site R119's own badge rides, "
      "plus the combo's handler",
      SCOPE.count("RefreshAdcPendingBadge();") == 5
      and SCOPE.count("RefreshTransferPendingBadge();") == 4
      and "RefreshAdcPendingBadge();" in handler
      and "AdcResolutionPending() ? Visibility.Visible" in refresh,
      "")

check("L7 the hint names the bits the run is STILL digitising at - a "
      "number, not a warning",
      "AdcResolutionPending()" in handler
      and "_runResolutionBits.ToString(CultureInfo.InvariantCulture)" in handler
      and "STILL DIGITISING AT" in handler,
      "")

print("\n-- 4. nothing that already worked was disturbed --")
check("L8 R262's deliberate mid-run header swap is untouched - the A13 "
      "detector needs the header to show the SETTING",
      "ScopeTapHub.TrySetResolution(_tapProducer, bits);" in handler
      and "ScopeTapHub.SetResolution(bits);" in handler,
      "")

check("L9 R272's A13 detector is still in the FFT panel, still comparing "
      "the measured ENOB against the nameplate",
      "enobNoise > adcBits + 0.5" in FFT
      and "the samples are CLEANER than the " in FFT,
      "")

print("\n-- 5. what the badge sees that the A13 line cannot --")
LADDER = [8, 10, 12, 14, 16]


def a13_fires(armed, selected):
    """R272: measured ENOB (~ the ARMED resolution) more than half a bit
    above the SETTING shown on the header."""
    return armed > selected + 0.5


def badge_shows(armed, selected):
    return armed != selected


states = list(itertools.product(LADDER, LADDER))
mismatched = [s for s in states if s[0] != s[1]]
seen_by_a13 = [s for s in mismatched if a13_fires(*s)]
blind = [s for s in mismatched if not a13_fires(*s)]
check("L10 over the five-rung ladder the A13 line can see only half the "
      "disagreements: %d of %d" % (len(seen_by_a13), len(mismatched)),
      len(states) == 25 and len(mismatched) == 20
      and len(seen_by_a13) == 10 and len(blind) == 10,
      "blind to all %d states where the ARMED resolution is the lower "
      "one, e.g. armed %d / combo %d reads a plausible 'res %d bit / "
      "ENOB %d'" % (len(blind), blind[0][0], blind[0][1],
                    blind[0][1], blind[0][0]))

check("L11 the badge sees every one of them, because it measures nothing",
      all(badge_shows(*s) for s in mismatched)
      and sum(1 for s in mismatched if badge_shows(*s)) == 20,
      "20 of 20 - the %d A13 is blind to are exactly the ones a user "
      "would read as bad hardware" % len(blind))

check("L12 and it is silent on every matched state - no false positive "
      "on a run that did adopt the value",
      not any(badge_shows(b, b) for b in LADDER),
      "5 of 5 matched states quiet")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r638_adc_pending: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r638_adc_pending: %d/%d laws hold" % (len(PASSES), len(PASSES)))
print("=" * 70)
