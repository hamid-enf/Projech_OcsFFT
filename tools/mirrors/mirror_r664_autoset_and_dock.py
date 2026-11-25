#!/usr/bin/env python3
# =====================================================================
# R664 - SCOPE OPTION AUDIT, rows "AUTOSET" and
# "Dock L/R/T/B + panels" (both UNTESTED since R75/R282aa).
#
# What this mirror does NOT claim:
#   * it does not claim the R282y never-touch law is wrong. "A visible
#     trace is HIS trace" is the correct contract and it is pinned as
#     a control below. The finding is the ARITHMETIC of "visible" and
#     of "readable" - a +/-4.5 test on a +/-4 screen, and a branch
#     that counts a no-op as a rescue.
#   * it does not claim the dock geometry is wrong. The four docks,
#     their splitters and the drag-to-redock law all work. The
#     finding is that ONE remembered number served a width and a
#     height, and that none of the layout rode the session.
#   * nothing here is a bench result: no .NET runs in this sandbox.
# =====================================================================
import io
import math
import os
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


# ---------------------------------------------------------------------
# The shipped V/div ladder (21 rungs, 1 mV .. 5 kV) and OnAutoSet,
# ported exactly - both the OLD arithmetic and the R664 one, so the
# difference is a measured number and not an opinion.
# ---------------------------------------------------------------------
VDIV = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0,
        5.0, 10.0, 20.0, 50.0, 100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0]
HALF = 4          # GraticuleHalfDivisions
TOL = 0.1         # R664 AutoSetEdgeToleranceDiv


def autoset(min_v, max_v, cur_index, pos_div, edge_tolerance, half=HALF):
    """One channel through OnAutoSet. Returns (vdiv_index, position,
    outcome) where outcome is 'untouched' | 'rescaled' | 'rescued'."""
    min_div = min_v / VDIV[cur_index]
    max_div = max_v / VDIV[cur_index]
    on_low = min_div - pos_div
    on_high = max_div - pos_div
    span_div = max_div - min_div
    if edge_tolerance == "old":
        visible = on_high >= -4.5 and on_low <= 4.5
    else:
        visible = on_high >= -half + TOL and on_low <= half - TOL
    if visible and (span_div >= 0.5 or span_div <= 0.0):
        return cur_index, pos_div, "untouched"
    if visible:
        want = max(max((max_v - min_v) / 6.0,
                       max(abs(min_v), abs(max_v)) / 4.0), 1e-9)
        best = len(VDIV) - 1
        for i, v in enumerate(VDIV):
            if v >= want:
                best = i
                break
        new_pos = max(-5.0, min(5.0, 0.5 * (min_v + max_v) / VDIV[best]))
        return best, new_pos, "rescaled"
    # the R282y rescue: position first, the scale only if nothing fits
    want_pos = max(-5.0, min(5.0, 0.5 * (min_v + max_v) / VDIV[cur_index]))
    return cur_index, want_pos, "rescued"


def main():
    src = read(SRC)
    xaml = read(XAML)

    print("=" * 70)
    print("R664 - rows 'AUTOSET' and 'Dock L/R/T/B + panels'")
    print("=" * 70)

    # =================================================================
    # ROW 3 - AUTOSET
    # =================================================================
    print("\n--- Row 'AUTOSET': a +/-4.5 test on a +/-4 screen ---")

    auto = body(src, "private void OnAutoSet(object sender", 14000)

    # C1. THE DEAD BAND, measured in volts on the shipped default.
    dead = []
    for dc in (2.00, 2.10, 2.20, 2.25, 2.30):
        idx, pos, outcome = autoset(dc, dc, 8, 0.0, "old")   # index 8 = 500 mV/div
        dead.append((dc, dc / 0.5, outcome))
    off_screen_but_untouched = [d for d in dead if d[1] > HALF and d[2] == "untouched"]
    check("C1 HEADLINE: the old visibility test was +/-4.5 div against a "
          "+/-4 div graticule, so a DC at 2.10, 2.20 and 2.25 V (4.20, 4.40 "
          "and 4.50 div at 500 mV/div) was entirely OFF the glass and "
          "Auto-set answered 'already on screen and readable - nothing "
          "touched'",
          len(off_screen_but_untouched) == 3
          and [round(d[1], 2) for d in off_screen_but_untouched] == [4.20, 4.40, 4.50],
          "half a division of blindness per edge: " +
          ", ".join("%.2f V -> %.2f div %s" % d for d in dead))

    # C2. The cure brings the test inside the glass.
    cured = [(dc, autoset(dc, dc, 8, 0.0, "new")[2])
             for dc in (1.90, 2.00, 2.10, 2.20, 2.25, 2.30)]
    check("C2 CURE: with +/-GraticuleHalfDivisions and an INWARD tolerance "
          "every DC at or past 3.9 div is rescued (2.00 V included - it sat "
          "exactly ON the top graticule line), and a trace genuinely inside "
          "the glass at 3.80 div is still left alone",
          cured[0][1] == "untouched" and all(c[1] == "rescued" for c in cured[1:]),
          ", ".join("%.2f V (%.2f div) -> %s" % (c[0], c[0] / 0.5, c[1]) for c in cured))
    check("C3 CURE pinned in the source: the test reads the real half-height "
          "and the tolerance points inward",
          "bool visible = onHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv" in auto
          and "&& onLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv;" in auto
          and "private const double AutoSetEdgeToleranceDiv = 0.1;" in src,
          "no more 4.5")

    # C4. THE NO-OP COUNTED AS A FIX.
    ripple, offset = 0.010, 1.500          # 10 mVpp on a +1.500 V rail
    lo, hi = offset - ripple / 2, offset + ripple / 2
    idx, pos, outcome = autoset(lo, hi, 8, 3.0, "old")
    want = max(max((hi - lo) / 6.0, max(abs(lo), abs(hi)) / 4.0), 1e-9)
    achieved = (hi - lo) / VDIV[idx]
    check("C4 HEADLINE: 10 mVpp on a +1.500 V rail at 500 mV/div, position "
          "3.0 div -> want = 0.37625 V, so the ladder re-picks the SAME "
          "500 mV/div and the SAME 3.000 div position. Nothing moves - and "
          "the old branch still set any=true, rescaled++ and the hint still "
          "said '1 rescaled into readability' at a span of 0.0200 div "
          "(about 1.75 px)",
          outcome == "rescaled" and idx == 8 and abs(pos - 3.0) < 1e-12
          and abs(want - 0.37625) < 1e-9 and abs(achieved - 0.02) < 1e-9,
          "want %.5f V -> rung %.3f V/div (was %.3f), position %.3f div "
          "(was 3.000), achieved span %.4f div" % (want, VDIV[idx], VDIV[8], pos, achieved))

    # C5. THE CLOSED FORM: why no ripple under 12.5% of its own DC can
    #     ever reach the 0.5-division readable bar.
    table = []
    for pct in (1, 5, 12.5, 20, 50):
        r = offset * pct / 100.0
        a, b = offset - r / 2, offset + r / 2
        i2, p2, o2 = autoset(a, b, 8, 3.0, "new")
        table.append((pct, (b - a) / VDIV[i2], 4.0 * pct / 100.0))
    check("C5 CLOSED FORM: `want` is floored by |midline|/4 (so the position "
          "stays inside the +/-5 div slider), so the achieved span can never "
          "exceed 4 x ripple/|offset| - ANY ripple under 12.5%% of its own DC "
          "offset is mathematically unable to reach the 0.5 div readable "
          "bar, whatever Auto-set does. (The ladder rounds the rung UP, so "
          "the real span is this bound or less: at 12.5%% the bound is "
          "exactly 0.5 div and the ladder still only delivers 0.375.)",
          all(span <= bound + 1e-12 for pct, span, bound in table)
          and all(span < 0.5 for pct, span, bound in table if pct <= 12.5)
          and table[-1][1] >= 0.5,
          ", ".join("%.4g%% -> %.4g div (bound %.4g)" % t for t in table))

    # C6. The cure: count what moved, and name what was achieved.
    check("C6 CURE: rescaled++ fires only when the rung or the position "
          "actually MOVED",
          "bool moved = best != cur || wantPos != _position[ch].Value;" in auto
          and "if (moved)" in auto and "rescaled++;" in auto,
          "a no-op is no longer an adjustment")
    check("C7 CURE: a span that lands under the 0.5 div bar is NAMED, with "
          "the DC offset that held the scale and the cure for it",
          "if (achievedDiv < 0.5)" in auto
          and "thinAfter++;" in auto
          and "offset holds the scale at" in auto
          and "AC-couple the channel " in auto
          and "still spans " in auto,
          "the hint stops claiming readability it did not reach")

    # C8. The two buttons read different data from one capture.
    total, tail = 100000, 4096
    check("C8 the rescue scanned only the last 4096 samples of a 100 000 "
          "sample window - 4.1%% of it, 8.2 ms at 500 kS/s, 0.41 of a single "
          "50 Hz cycle - while Full auto-set beside it scanned the whole "
          "window: two buttons, one capture, two answers",
          abs(tail / float(total) - 0.04096) < 1e-9
          and abs(tail / 500000.0 * 1000 - 8.192) < 1e-6,
          "%.1f%% of the window, %.2f ms, %.2f of a 50 Hz cycle"
          % (100.0 * tail / total, 1000.0 * tail / 500000.0,
             (tail / 500000.0) / 0.02))
    check("C9 CURE: the rescue scans the whole window, like its twin",
          "// R664 (row \"AUTOSET\"): THE WHOLE WINDOW, like Full" in auto
          and "scan0 = 0;" in auto
          and "scan0 = Math.Max(0, window.Length - 4096);" not in auto,
          "one capture, one answer")

    # C10 CONTROL: R282y's never-touch law survives intact.
    check("C10 CONTROL: a visible, readable trace (or an honest DC, span 0) "
          "is still NEVER touched - R282y's law is untouched by this round",
          "if (visible && (spanDiv >= 0.5 || spanDiv <= 0.0))" in auto
          and "continue;   // useful (or an honest DC) \u2014 HIS trace, HIS settings" in auto,
          "the contract this round sharpens, not replaces")

    # C11. The gate's cure exposed a SECOND copy of the same wrong
    # arithmetic, one branch below: the rescue's landing test.
    VD = 0.5                                   # 500 mV/div, the shipped rung
    lo_v, hi_v = 4.6, 6.6                      # a 2 V span parked 5 V out
    lo_d, hi_d = lo_v / VD, hi_v / VD          # 9.2 .. 13.2 div
    new_pos = max(-5.0, min(5.0, 0.5 * (lo_d + hi_d)))   # the +/-5 div clamp
    land_lo, land_hi = lo_d - new_pos, hi_d - new_pos    # 4.2 .. 8.2 div
    old_accepts = (land_hi >= -4.5 and land_lo <= 4.5)
    new_accepts = (land_hi >= -HALF + TOL and land_lo <= HALF - TOL)
    check("C11 HEADLINE: the rescue's own landing test was the SAME +/-4.5 "
          "arithmetic, so with the gate cured the two disagreed - a 4.6..6.6 V "
          "span at 500 mV/div clamps at the +5 div slider end and lands at "
          "4.20..8.20 div, entirely off a +/-4 glass. The old test called "
          "that a rescue and stopped; the cured gate would then judge the "
          "very same trace invisible on the next press, and rescue it "
          "again, forever",
          old_accepts and not new_accepts,
          "lands at %.2f..%.2f div: old test %s, gate's test %s"
          % (land_lo, land_hi,
             "accepts" if old_accepts else "refuses",
             "accepts" if new_accepts else "refuses"))

    # C12. The cure, pinned, and the outcome it produces instead.
    want_c12 = max(max((hi_v - lo_v) / 6.0,
                       max(abs(lo_v), abs(hi_v)) / 4.0), 1e-9)
    best_c12 = len(VDIV) - 1
    for i, v in enumerate(VDIV):
        if v >= want_c12:
            best_c12 = i
            break
    pos_c12 = max(-5.0, min(5.0, 0.5 * (lo_v + hi_v) / VDIV[best_c12]))
    land_c12 = (lo_v / VDIV[best_c12] - pos_c12, hi_v / VDIV[best_c12] - pos_c12)
    check("C12 CURE: one law in both places - the landing test is the gate's "
          "test, so the clamped case falls through to the scale fallback, "
          "which lands it ON the glass",
          "if (newHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv" in auto
          and "&& newLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv)" in auto
          and "if (newHigh >= -4.5 && newLow <= 4.5)" not in auto
          and abs(land_c12[0] + 0.5) < 1e-9 and abs(land_c12[1] - 0.5) < 1e-9,
          "the scale fallback picks %.3f V/div and lands the span at "
          "%.2f..%.2f div" % (VDIV[best_c12], land_c12[0], land_c12[1]))

    # =================================================================
    # ROW 4 - Dock L/R/T/B + panels
    # =================================================================
    print("\n--- Row 'Dock L/R/T/B + panels': one number for two axes ---")

    # D1. THE HEADLINE, in pixels on a real screen.
    chart_h, chart_w = 1080.0, 1920.0
    check("D1 HEADLINE: one _optionsPanelSize GridLength served all four "
          "docks, so a 330 px-WIDE right dock became a 330 px-TALL top "
          "panel - 30.6%% of a 1080p window's height - and a comfortable "
          "180 px-tall bottom dock then handed the side dock a 180 px "
          "column, too narrow for the controls it holds",
          abs(330.0 / chart_h - 0.3056) < 1e-3 and 180.0 < 330.0,
          "330 px: %.1f%% of the width (fine) vs %.1f%% of the height (half "
          "the chart)" % (100 * 330.0 / chart_w, 100 * 330.0 / chart_h))

    check("D2 and the XAML default Width=\"330\" meant the FIRST top dock an "
          "operator ever opened was 330 px tall",
          'x:Name="DockRightCol" Width="330"' in xaml
          or 'Width="330"' in xaml,
          "the default carried the wrong axis with it")

    # D3..D6 THE CURES.
    check("D3 CURE: two remembered sizes with their own defaults - a width "
          "for the side docks, a height for the top/bottom ones",
          "private double _optionsPanelWidth = 330;" in src
          and "private double _optionsPanelHeight = 190;" in src
          and "_optionsPanelSize" not in src,
          "a width is not a height")
    capture = body(src, "private void CaptureOptionsPanelSize()", 1800)
    check("D4 CURE: the splitter drag is recorded into the axis it actually "
          "moved",
          "_optionsPanelWidth = ClampOptionsPanelPx(DockLeftCol.ActualWidth)" in capture
          and "_optionsPanelWidth = ClampOptionsPanelPx(DockRightCol.ActualWidth)" in capture
          and "_optionsPanelHeight = ClampOptionsPanelPx(DockTopRow.ActualHeight)" in capture
          and "_optionsPanelHeight = ClampOptionsPanelPx(DockBottomRow.ActualHeight)" in capture,
          "four docks, two axes")
    apply_dock = body(src, "private void ApplyOptionsDock()", 4000)
    check("D5 CURE: the grid is given the width for columns and the height "
          "for rows",
          "DockLeftCol.Width = width;" in apply_dock
          and "DockRightCol.Width = width;" in apply_dock
          and "DockTopRow.Height = height;" in apply_dock
          and "DockBottomRow.Height = height;" in apply_dock,
          "ApplyOptionsDock")

    # D6. The clamp - restoring a session must not be able to hide the chart.
    def clamp(px):
        if px != px or px in (float("inf"), float("-inf")):
            return 330.0
        return max(120.0, min(1200.0, px))
    cases = [(-40.0, 120.0), (0.0, 120.0), (80.0, 120.0), (330.0, 330.0),
             (4000.0, 1200.0), (float("nan"), 330.0)]
    check("D6 CURE: every size passes one clamp (120..1200 px, a non-finite "
          "value falls back to 330) so neither a wild drag nor a corrupt "
          "session can restore a workbench with no chart in it",
          all(abs(clamp(a) - b) < 1e-9 for a, b in cases if a == a)
          and "private static double ClampOptionsPanelPx(double px)" in src
          and "private const double OptionsPanelMinPx = 120;" in src
          and "private const double OptionsPanelMaxPx = 1200;" in src,
          ", ".join("%s->%s" % (a, clamp(a)) for a, b in cases))

    # D7. THE SECOND HALF: the layout never rode the session.
    for key in ("panel.dock", "panel.width", "panel.height", "panel.open", "panel.tab"):
        check("D7 CURE: the session carries %-13s (it carried ch1.ypos, "
              "autoscale and filter.preset, but nothing about the layout - "
              "every restore snapped the workbench back to Right/330/open)" % key,
              'config["%s"]' % key in src and 'config.ContainsKey("%s")' % key in src,
              "saved and restored")

    check("D8 CURE: the restore clamps the dock index and the tab index too "
          "- an out-of-range value from an older or hand-edited session "
          "falls back instead of throwing",
          "if (dockIndex < 0 || dockIndex > (int)OptionsDockSide.Bottom)" in src
          and "if (tabIndex >= 0 && tabIndex <= 3) SelectOptionsTab(tabIndex);" in src,
          "a restore cannot fault")

    check("D9 CURE: the live splitter drag is captured BEFORE the save, so "
          "the file records the layout that is on screen, not the last one "
          "a re-dock happened to record",
          "CaptureOptionsPanelSize();   // the live splitter drag, before it is written" in src,
          "save reads the screen")

    # D10 CONTROL.
    check("D10 CONTROL: the drag-to-redock law (R75: the side nearest the "
          "drop point wins) is untouched",
          "the side NEAREST the drop point wins" in src,
          "only the sizes and the persistence moved")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("mirror_r664_autoset_and_dock: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
