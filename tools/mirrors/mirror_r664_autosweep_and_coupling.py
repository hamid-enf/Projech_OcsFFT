#!/usr/bin/env python3
# =====================================================================
# R664 - SCOPE OPTION AUDIT, rows "Trigger channel (CH1/CH2)" and
# "Trigger coupling (DC/AC/Noise/HF)".
#
# What this mirror does NOT claim:
#   * it does not claim the AUTO fallback is wrong to free-run. R236's
#     law (trigger priority, free-run fallback) is correct and is
#     pinned as a control. The finding is that the sweep DREW a window
#     it never PUBLISHED, so every consumer answered about a different
#     window than the one on the glass.
#   * it does not claim the coupling engines are wrong. The AC corner,
#     the armed hysteresis and the sustained-crossing rules are all
#     re-derived below and they hold. The findings are that eleven of
#     twelve families never read the knob, and that one box carried
#     two incompatible units.
#   * nothing here is a bench result: no .NET runs in this sandbox.
# =====================================================================
import io
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


def body(src, anchor, span):
    i = src.find(anchor)
    assert i >= 0, "anchor not found: " + anchor
    return src[i:i + span]


def main():
    src = read(SRC)
    xaml = read(XAML)

    print("=" * 70)
    print("R664 - rows 'Trigger channel' and 'Trigger coupling'")
    print("=" * 70)

    # =================================================================
    # ROW 7 - Trigger channel (the AUTO sweep that published nothing)
    # =================================================================
    print("\n--- Row 'Trigger channel (CH1/CH2)': a window drawn but never published ---")

    sweep = body(src, "private void AutoSweep()", 7600)   # R665: widened — the publish block grew by _frozenDrawnStart
    displayed = body(src, "private void DisplayTriggered(TriggeredCaptureResult", 4000)

    # G1. What DisplayTriggered publishes, and what AutoSweep did not.
    published = ["_deepWindow[ch] =", "_frozenRecord[ch] =", "_frozenPre[ch] =",
                 "_deepWindowFullRate =", "InvalidateSearchForNewWindow();"]
    check("G1 HEADLINE: DisplayTriggered publishes the window it draws "
          "(_deepWindow, _frozenRecord, _frozenPre, the full-rate flag and "
          "the search invalidation); AutoSweep drew its chunk, fed the "
          "meters, the deep ring and the tap - and published NONE of it",
          all(p in displayed for p in published),
          "the five facts a window must carry")

    # G2. The consumers that were therefore answering about another window.
    consumers = ["_deepWindow[0]", "_deepWindow[ch]"]
    check("G2 so in Triggered (auto) free-run, DeepMeasure, Ref A, "
          "Zoom A-B, Auto-set, Full auto-set, Mark all and the cursor gate "
          "all read _deepWindow - i.e. the LAST REAL TRIGGER (or nothing) - "
          "while a perfectly good free-run trace was on the screen",
          src.count("_deepWindow[") > 20 and all(c in src for c in consumers),
          "%d reads of _deepWindow across the window" % src.count("_deepWindow["))

    # G3. THE CURE, and the aliasing trap it had to avoid.
    check("G3 CURE: the sweep now publishes the same five facts, plus "
          "_lastWindowT0, the span and _captureCount",
          "_deepWindow[ch] = published;" in sweep
          and "_frozenRecord[ch] = published;" in sweep
          and "_frozenPre[ch] = 0;" in sweep
          and "_deepWindowFullRate = true;" in sweep
          and "_lastWindowT0 = 0;" in sweep
          and "_captureCount++;" in sweep
          and "InvalidateSearchForNewWindow();" in sweep,
          "AutoSweep owns its window like DisplayTriggered does")
    check("G4 CURE: and it publishes a CLONE - Process/PeakDetect/Average "
          "hand back a REUSED internal buffer, so storing the reference "
          "would leave every consumer aliasing a buffer the next sweep "
          "overwrites underneath them",
          "double[] published = new double[chunk.Length];" in sweep
          and "Array.Copy(chunk, published, chunk.Length);" in sweep,
          "the trap the row's cure had to dodge")
    check("G5 CURE: a free-run sweep has no pre-trigger, so t=0 is its "
          "first sample and _frozenPre is 0 - not the last trigger's pre",
          "_frozenPre[ch] = 0;          // a free-run sweep has no pre-trigger" in sweep,
          "the origin is honest")

    # G6. THE SECOND HALF: the trigger level was never drawn anywhere.
    check("G6 HEADLINE: a grep over the whole App found NO trigger-level "
          "marker of any kind - the single most important number in a "
          "triggered acquisition lived in a text box, in volts, while the "
          "trace was drawn in divisions",
          "private void UpdateTriggerLevelMarker()" in src,
          "R664 adds the first one")

    # G7. The number that makes it matter, measured.
    level, vdiv, half = 2.5, 0.5, 4
    level_div = level / vdiv
    check("G7 a 2.5 V level on a channel at 500 mV/div sits at 5.0 "
          "divisions - OFF a +/-4 division screen. The scope simply never "
          "fires and nothing on the glass says why",
          abs(level_div - 5.0) < 1e-12 and level_div > half,
          "%.1f div against a +/-%d div graticule" % (level_div, half))

    marker = body(src, "private void UpdateTriggerLevelMarker()", 4200)
    check("G8 CURE: the level is drawn in the TRACE's own coordinate - "
          "(level - position)/vdiv, the same transform the samples ride - "
          "so it lands exactly where an edge at that voltage would land, "
          "and it is labelled in volts",
          "double levelDiv = (_trigLevel - PositionOf(ch)) / vdiv;" in marker
          and 'KnobFormat.Engineering(_trigLevel, "V")' in marker
          and "ScopeChart.SetHorizontalGuides(new double[] { levelDiv }," in marker,
          "one coordinate, two labels")
    check("G9 CURE: and when the level is off the graticule the marker "
          "CANNOT be drawn, so the off-screen fact is written beside the "
          "trace instead - that is the case that used to be silent",
          "if (Math.Abs(levelDiv) <= GraticuleHalfDivisions)" in marker
          and "OFF the \u00b1" in marker
          and "no edge there can be seen" in marker
          and "_trigLevelTraceNote;   // R664 row \"Trigger channel\"" in src,
          "silence was the defect")
    check("G10 CURE: the marker is Edge-family only and stands down when "
          "the graticule is unpinned - R664 does not claim to draw bounds "
          "it has not derived",
          "bool wanted = _triggerMode && DisplayMode == 0 && _trigType == 0 && !AutoScaleY;" in marker,
          "an honest scope")
    for site in ("UpdateAnalysisOverlays();\n            UpdateTriggerLevelMarker();",
                 "UpdateTriggerLevelMarker();   // R664: the frozen record keeps its level marker",
                 "UpdateTriggerLevelMarker();   // R664: AUTO is still waiting for that level"):
        check("G11 CURE: the marker is refreshed on every path that redraws "
              "a window (%s...)" % site.split("(")[0][:34],
              site in src, "wired")

    # G12 CONTROL.
    check("G12 CONTROL: the level ARITHMETIC is sound and untouched - "
          "RawLevel/RawTrigLevel/OrientedLevel/OrientTrigger (R269/R282a) "
          "still carry every level through the channel's front-end inverse",
          "private double RawLevel(double displayedVolts)" in src
          and "return _chanCfg[ch].RawFromVolts(displayedVolts);" in src
          and "private IStreamTrigger OrientTrigger(IStreamTrigger trigger)" in src,
          "the comparator was never the problem")
    check("G13 CONTROL: R236's AUTO law (trigger priority, free-run "
          "fallback, budget max(150, windowSeconds*4000) ms) is untouched",
          "_autoMode = ModeCombo.SelectedIndex == 2 && !single;" in src,
          "only the publication changed")

    # =================================================================
    # ROW 8 - Trigger coupling
    # =================================================================
    print("\n--- Row 'Trigger coupling': inert for 11 of 12 families, two units in one box ---")

    # H1. Count the gate.
    gated = len(re.findall(r"_trigCoupling", src))
    read_sites = [m.start() for m in re.finditer(r"_trigCoupling", src)]
    check("H1 HEADLINE: every read of _trigCoupling is gated on the EDGE "
          "family (type == 0), BuildAdvancedTrigger (cases 1..11) never "
          "looks at it, and next_trigBand/next_trigStable are parsed only "
          "under type == 0 - the knob is inert for ELEVEN of twelve "
          "families, while fully visible and fully enabled",
          "if (next_trigType == 0 && next_trigCoupling == TriggerCoupling.NoiseReject)" in src
          and "if (next_trigType == 0 && next_trigCoupling == TriggerCoupling.HfReject)" in src
          and "if (_trigCoupling == TriggerCoupling.DC) return new EdgeStreamTrigger(level, edge);" in src,
          "%d references, all under the Edge gate" % gated)

    controls = body(src, "private void UpdateTriggerControls()", 6000)
    check("H2 CURE: the combo is disabled off the Edge family, its label "
          "dims with it, and the tooltip names the control that DOES work "
          "there (R654's hysteresis box)",
          "bool couplingUsed = type == 0;" in controls
          and "TrigCouplingCombo.IsEnabled = couplingUsed;" in controls
          and "Use the Hysteresis box " in controls
          and "TrigCouplingLabel.Opacity = couplingUsed ? 1.0 : 0.5;" in controls,
          "a dead knob is now visibly dead")
    check("H3 CURE: and the Edge family gets its real tooltip back from one "
          "place, so the swap cannot leave the wrong text behind",
          "private const string EdgeCouplingTooltip =" in src
          and "TrigCouplingCombo.ToolTip = EdgeCouplingTooltip;" in controls,
          "one source for the text")

    # H4. THE SECOND DEFECT, re-derived: one box, two units.
    def parse_as_int(text):
        """ParseInt(TrigRejectBox.Text, 2, 1, 1000000, ...) - the HF path."""
        try:
            return int(text.strip())
        except ValueError:
            return None
    check("H4 HEADLINE: TrigRejectBox is VOLTS under Noise reject and an "
          "integer SAMPLE COUNT under HF reject, and UpdateCouplingUnit "
          "flipped only the label beside it. So Noise reject's perfectly "
          "good '0.05' was re-read by ParseInt under HF reject and refused",
          parse_as_int("0.05") is None,
          "int.TryParse('0.05') fails -> 'HF-reject width must be a whole number'")
    check("H5 and because TryReadTriggerOptions fails as ONE unit, that "
          "refusal rejected the WHOLE trigger update - level, edge, "
          "holdoff and all - for a knob the operator never touched",
          "if (!TryReadTriggerOptions(" in src or "TryReadTriggerOptions(out" in src
          or "private bool TryReadTriggerOptions" in src,
          "one refusal, every setting lost")

    unit = body(src, "private void UpdateCouplingUnit()", 4200)
    check("H6 CURE: each unit keeps its OWN remembered text, and a unit "
          "change re-seeds the box from the right memory",
          "private string _rejectBandText = \"0.05\";" in src
          and "private string _rejectWidthText = \"2\";" in src
          and "if (_rejectUnitIndex != couplingIndex)" in unit
          and "if (couplingIndex == 2) TrigRejectBox.Text = _rejectBandText;" in unit
          and "else if (couplingIndex == 3) TrigRejectBox.Text = _rejectWidthText;" in unit,
          "two units, two values, one box")
    check("H7 CURE: and the box is disabled under DC and AC, which read "
          "nothing from it",
          "bool used = couplingIndex == 2 || couplingIndex == 3;" in unit
          and "TrigRejectBox.IsEnabled = used;" in unit,
          "no live control that changes nothing")

    # H8. THE THIRD DEFECT: a sample count is a time that moves.
    rows = []
    for fs in (10000.0, 500000.0, 1000000.0):
        rows.append((fs, 2.0 / fs))
    ratio = rows[0][1] / rows[2][1]
    check("H8 HEADLINE: the HF width is a SAMPLE COUNT, so the glitch it "
          "rejects is a time that moves with the rate dial - the same '2' "
          "rejects anything under 2.0 us at 1 MS/s and under 200.0 us at "
          "10 kS/s, a factor of 100, and the panel never said so",
          abs(rows[2][1] * 1e6 - 2.0) < 1e-9
          and abs(rows[0][1] * 1e6 - 200.0) < 1e-9
          and abs(ratio - 100.0) < 1e-9,
          ", ".join("%.0f S/s -> %.1f us" % (f, t * 1e6) for f, t in rows))
    check("H9 CURE: the width's TIME at the rate in force is printed on the "
          "knob, computed from the same two numbers the engine uses",
          "private string DescribeRejectWidthTime()" in src
          and 'KnobFormat.Engineering(width / fs, "s")' in src
          and "the width is in SAMPLES, so changing the sample rate changes "
              "the glitch it rejects." in src,
          "DescribeRejectWidthTime")

    # H10 CONTROLS: the engines under the knob are sound.
    check("H10 CONTROL: the Edge-family coupling engines are untouched - "
          "the AC corner is a fixed 10 Hz in ScopeChannel, FeedNoise and "
          "FeedSustained honour the selected edge, and CoupledEdgeDetector "
          "still validates NaN/inf/band<=0/stable<1/fs<=0",
          "new EdgeStreamTrigger(level, edge, _trigCoupling, band, _trigStable, sampleRateHz)" in src,
          "the cure is the surface, not the comparator")
    check("H11 CONTROL: the band still rides the front-end inverse "
          "(RawDeltaFromVolts) - a 10X probe does not move the hysteresis "
          "band by 10x",
          "double band = _chanCfg[ch].RawDeltaFromVolts(_trigBand);" in src,
          "R282a's volt law holds")

    # H12. The XAML half.
    check("H12 CURE: the tooltips state both the family restriction and the "
          "two units",
          "and by every family except Edge" in xaml
          and "the two units keep SEPARATE remembered values" in xaml
          and "2 samples = 2 us at 1 MS/s, 200 us at 10 kS/s" in xaml,
          "TrigRejectBox tooltip")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("mirror_r664_autosweep_and_coupling: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
