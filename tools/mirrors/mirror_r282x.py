#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282x — THE FIX ROUND for the two regressions his bench caught in
R282w/R282v (his console 2859/1 + the serial window's two resource errors):

  A. THE WRONGLY-REMOVED KEYS — the R282v census killed 'DangerButton' and
     'Brush.Timestamp' because the first engine version only counted direct
     FindResource("K") shapes, while the live code calls them through a
     TERNARY (FindResource(connected ? "DangerButton" : "PrimaryButton"))
     and a local HELPER (ResolveBrush("Brush.Timestamp")). Both keys are
     RESTORED (both themes), and the justification now runs LIVE: every key
     the round removed must still have zero quoted occurrences in the raw
     .cs corpus — the hole-closer, so this class can never repeat.
  B. THE ASYMMETRIC EDGE LAW — the R282w port (zero-hysteresis mid-edge)
     broke the noisy-50 Hz golden (250 kHz: white Gaussian chatter near
     every true crossing stamped whole bursts into the ring and the median
     collapsed onto the chatter interval). The final law keeps BOTH
     benches: the STAMP rails keep the Schmitt's noise immunity
     (mid ± 5% of the run's Vpp — chatter and the falling-zone wobble can
     never reach them), the ARM rails sit at the MID itself (his
     composite's shallow mid-dips re-arm the detector; the old full
     Schmitt ignored them and read exactly f/2). For any signal that
     swings past both rails the stamps are BIT-IDENTICAL to the old law —
     the noisy golden reproduces the old law's own measurement.
"""
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
TESTS = os.path.join(ROOT, "OcsFFT_Solution", "tests")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def read(path):
    b = open(path, "rb").read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    return b.decode("utf-8", errors="replace")


def main():
    # ---- A. the restored keys + the live justification ----
    dark = read(os.path.join(SRC, "OcsFFT.App", "Themes", "Dark.xaml"))
    light = read(os.path.join(SRC, "OcsFFT.App", "Themes", "Light.xaml"))
    check("A1: DangerButton is ALIVE in both themes (his serial window: "
          "FindResource(connected ? \"DangerButton\" : \"PrimaryButton\") — "
          "the ternary the first census engine could not see)",
          'x:Key="DangerButton"' in dark and 'x:Key="DangerButton"' in light)
    check("A2: Brush.Timestamp is ALIVE in both themes "
          "(TerminalView's ResolveBrush helper)",
          'x:Key="Brush.Timestamp"' in dark and 'x:Key="Brush.Timestamp"' in light)

    # the live justification: every key R282v removed must have ZERO quoted
    # occurrences in the raw .cs corpus (if one appears, it is USED and the
    # removal was wrong)
    raw_cs = []
    for base in (SRC, TESTS):
        for _d, _f, files in os.walk(base):
            for fn in files:
                if fn.endswith(".cs"):
                    raw_cs.append(read(os.path.join(_d, fn)))
    corpus = "\n".join(raw_cs)
    removed_keys = ("ControlBase", "PanelBorder", "Size.CornerRadius", "TextDim")
    offenders = [k for k in removed_keys
                 if re.search(r'"%s"' % re.escape(k), corpus)]
    check("A3: the four keys that stayed removed are justified LIVE (zero "
          "quoted occurrences in the whole compiled corpus — the hole-closer "
          "law: a key with a quoted reference can never be removed again)",
          not offenders, "offenders: %s" % offenders if offenders else "")

    # ---- B. the asymmetric edge law ----
    rm = read(os.path.join(SRC, "OcsFFT.Core", "Signals", "RunningMeasurements.cs"))
    check("B1: the STAMP rails keep the noise immunity (mid ± 5% Vpp — the "
          "white-golden 50 Hz row's own geometry)",
          "else if (sample >= mid + band)" in rm
          and "else if (sample <= mid - band)" in rm
          and "double band = 0.05 * (_refMax - _refMin);" in rm)
    check("B2: the ARM rails sit at the MID itself (the composite fix — "
          "every shallow mid-dip re-arms; the f/2 lock is impossible)",
          "if (sample < mid) _upArmed = true;" in rm
          and "if (sample > mid) _downArmed = true;" in rm)
    check("B3: the interim laws left no machinery (no refractory, no "
          "mid-edge state — the census would flag them)",
          "RefractorySamples" not in rm
          and "_aboveMid" not in rm
          and "_lastUpStamp" not in rm)
    check("B4: the drives question follows the stamp rails (only a signal "
          "that can no longer reach a rail rebuilds)",
          "bool drives = rmax >= mid + band && rmin <= mid - band;" in rm)
    golden = read(os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs"))
    check("B5: both goldens stand in the console — the noisy 50 Hz row (the "
          "oracle his bench just fired) and the composite row (the f/2 fix)",
          "noisy 50 Hz tone measures 50 Hz" in golden
          and "composite frequency = 1 kHz (the mid-edge law" in golden)

    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES)" if failed else "")))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
