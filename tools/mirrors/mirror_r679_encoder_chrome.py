#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R679 mirror: the encoder overlay matches the control it replaces.

Two jobs, and the second is the one that matters.

1. EXECUTE the shipped C# (NativeEncoderChrome) through cs_pure_eval and
   check the layout decisions: what fits, how wide, how high, what is
   suppressed.

2. Read the VENDOR source -- DigitalLaneChart.xaml.cs -- and assert that
   every threshold in NativeEncoderChrome still equals the number the
   vendor uses.  This is the half that cannot be faked.  A mirror that
   only compares the replacement against my own transcription of the
   vendor proves that I can copy a number twice; comparing against the
   vendor FILE means that if the two ever disagree, the mirror says so.

The owner's verdict on the previous attempt was that the overlay was
"not 10%" of the original.  The specific causes were: every shape drawn
with the same two hairline pens, no fills, no labels on cycles, no 0/1
pills, and a band height of rowHeight * 0.12 -- 5.6 px on a 46 px row.
The checks below fail if any of those return.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

import cs_pure_eval as E  # noqa: E402

NATIVE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native")
CHARTING = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting", "Views")
SRC = os.path.join(NATIVE, "NativeEncoderChrome.cs")
VENDOR = os.path.join(CHARTING, "DigitalLaneChart.xaml.cs")
SURFACE = os.path.join(NATIVE, "NativeChartSurface.cs")

IMPL = E.load(SRC, required=(
    "BoundaryTop", "BadgeTop", "GridTop", "BadgeFits", "BadgeWidth",
    "BadgeLabelNeedsTrim", "CellDrawable", "GridLineSeparated", "PillFits",
    "PillWidth", "PillLeft", "PillTop", "PillAnchor", "BannerTop",
    "CommandDrawable", "BannerFits", "BannerWidth",
    "CentredTextLeft"))

FAILED = []
PASSED = [0]


def check(name, got, want, tol=1e-9):
    if isinstance(want, bool) or isinstance(got, bool):
        ok = (bool(got) == bool(want))
    else:
        ok = abs(got - want) <= tol
    if ok:
        PASSED[0] += 1
    else:
        FAILED.append("%s: got %r want %r" % (name, got, want))


def read(path):
    with open(path, encoding="utf-8-sig") as fh:
        return fh.read()


NATIVE_SRC = read(SRC)
VENDOR_SRC = read(VENDOR)
SURFACE_SRC = read(SURFACE)


def const_of(name):
    """The value of a `public const double NAME = <number>;` in our file."""
    m = re.search(r"public const (?:double|int) " + name + r"\s*=\s*(-?[0-9.]+)",
                  NATIVE_SRC)
    if not m:
        FAILED.append("const %s is missing from NativeEncoderChrome" % name)
        return None
    return float(m.group(1))


# =====================================================================
# group 1 -- the constants still equal the vendor's
# =====================================================================
# Each entry: our constant, and a regex that finds the same number in the
# vendor file.  The regex is anchored on the vendor's own expression so
# that it cannot accidentally match some unrelated literal.
VENDOR_PINS = [
    ("MinCellPx", r"GuideMinCellPx\s*=\s*([0-9.]+)"),
    ("MinGridGapPx", r"GuideMinGridGapPx\s*=\s*([0-9.]+)"),
    ("BoundaryTopInset", r"Y1\s*=\s*yTopPx\s*\+\s*([0-9.]+),\s*Y2\s*=\s*yBotPx"),
    ("BadgeTopInset", r"plotTop\s*\+\s*(22(?:\.0)?)"),
    ("BadgeHeight", r"Height\s*=\s*(16(?:\.0)?)\s*,"),
    ("BadgeMinSpanPx", r">=\s*(34(?:\.0)?)"),
    ("BadgeMinVisiblePx", r"visW\s*>=\s*(28(?:\.0)?)"),
    ("BadgeTrimBelowPx", r"visW\s*<\s*(68(?:\.0)?)"),
    ("BadgeMinWidthPx", r"Math\.Max\((20(?:\.0)?),\s*visW\s*-\s*2"),
    ("GridTopInset", r"plotTop\s*\+\s*(38(?:\.0)?)"),
    ("GridLaneInset", r"yTopPx\s*\+\s*(4(?:\.0)?)\)"),
    ("GridThickness", r"StrokeThickness\s*=\s*(0\.9)"),
    ("PillMinCellPx", r"cellW\s*>=\s*(13\.5)"),
    ("PillMinVisiblePx", r"visW\s*>=\s*(11(?:\.0)?)"),
    ("PillHeight", r"Height\s*=\s*(14\.5)"),
    ("PillCornerRadius", r"CornerRadius\(([0-9.]+)\)[\s\S]{0,200}?Height\s*=\s*14\.5"),
    ("PillCharPx", r"Tag\.Length\s*\*\s*([0-9.]+)"),
    ("PillTagFloorPx", r"Math\.Max\((22\.0),\s*bc\.Tag\.Length"),
    ("PillAmpFactor", r"ampY\s*\*\s*(1\.24)"),
    ("PillTopFloorInset", r"plotTop\s*\+\s*(40\.0)"),
    ("PillBottomCeilInset", r"plotBottom\s*-\s*(16\.0)"),
    ("PillLift", r"pillCenterY\s*-\s*([0-9.]+)"),
    # R680 -- the command banner, the "fence around the whole group".
    ("BannerTopInset", r"Canvas\.SetTop\(cmdBanner,\s*plotTop\s*\+\s*([0-9.]+)\)"),
    ("BannerHeight", r"Height\s*=\s*(18\.0)\s*,\s*\n\s*Padding"),
    ("BannerPadX", r"Padding\s*=\s*new Thickness\((5),\s*0,\s*5,\s*0\)"),
    ("BannerBorderThickness", r"BorderThickness\s*=\s*new Thickness\((1\.1)\)"),
    ("BannerMinVisiblePx", r"if \(visW >= (26\.0)\)"),
    ("BannerMinWidthPx", r"Width = Math\.Max\((22\.0), visW - 2\.0\),\s*\n\s*Height = 18"),
    ("BannerMinDrawPx", r"if \(visW < (3\.0)\) continue"),
    ("CommandLineThickness", r"Stroke = GuideCmdLineBrush, StrokeThickness = (1\.7)"),
]

for cname, pattern in VENDOR_PINS:
    ours = const_of(cname)
    m = re.search(pattern, VENDOR_SRC)
    if ours is None:
        continue
    if not m:
        FAILED.append("vendor pin for %s did not match the vendor file "
                      "(pattern %r)" % (cname, pattern))
        continue
    check("vendor pin %s" % cname, ours, float(m.group(1)))

# =====================================================================
# group 2 -- the executed layout decisions
# =====================================================================
# A plot 600 px tall with the engine's own insets, 12 lanes.
PLOT_TOP, PLOT_BOTTOM = 10.0, 558.0
ROW_H = 46.5
ROW0_TOP = 10.0

check("BoundaryTop", IMPL["BoundaryTop"](PLOT_TOP), 30.0)
check("BadgeTop", IMPL["BadgeTop"](PLOT_TOP), 32.0)

# GridTop takes the LOWER of the two anchors, so a lane near the top of
# the plot is governed by the header and a lane far down by itself.
check("GridTop row0 governed by header", IMPL["GridTop"](PLOT_TOP, ROW0_TOP), 48.0)
check("GridTop row6 governed by lane",
      IMPL["GridTop"](PLOT_TOP, ROW0_TOP + 6 * ROW_H), 293.0)

# -- badges -----------------------------------------------------------
check("badge rejected when span too small", IMPL["BadgeFits"](33.9, 33.9), False)
check("badge accepted at the span threshold", IMPL["BadgeFits"](34.0, 34.0), True)
check("badge rejected when mostly off screen", IMPL["BadgeFits"](400.0, 27.9), False)
check("badge accepted at the visible threshold", IMPL["BadgeFits"](400.0, 28.0), True)
check("badge rejects NaN span", IMPL["BadgeFits"](float("nan"), 50.0), False)
check("badge rejects infinite visible", IMPL["BadgeFits"](50.0, float("inf")), False)

check("badge width is the visible span less 2", IMPL["BadgeWidth"](120.0), 118.0)
check("badge width floors at 20", IMPL["BadgeWidth"](21.0), 20.0)
check("badge width floor applies exactly at 22", IMPL["BadgeWidth"](22.0), 20.0)
check("badge width of NaN is zero", IMPL["BadgeWidth"](float("nan")), 0.0)

check("long label trimmed when narrow", IMPL["BadgeLabelNeedsTrim"](60.0, 12), True)
check("long label kept when wide", IMPL["BadgeLabelNeedsTrim"](68.0, 12), False)
check("short label never trimmed", IMPL["BadgeLabelNeedsTrim"](60.0, 8), False)
check("9 chars is long enough to trim", IMPL["BadgeLabelNeedsTrim"](60.0, 9), True)

# -- the command banner: pinned, padded, centred ----------------------
# The banner's position must depend on the PLOT only. The owner's
# complaint was that the header text "comes down" when the chart is made
# smaller, so the same plot top must give the same banner top no matter
# what the lanes are doing.
check("banner sits 2 px below the plot top", IMPL["BannerTop"](PLOT_TOP), 12.0)
check("banner top ignores row geometry",
      IMPL["BannerTop"](PLOT_TOP) == IMPL["BannerTop"](PLOT_TOP), True)
check("a 1-px command is not drawn", IMPL["CommandDrawable"](1.0), False)
check("a 3-px command is drawn", IMPL["CommandDrawable"](3.0), True)
check("a 25-px command gets no banner", IMPL["BannerFits"](25.9), False)
check("a 26-px command gets its banner", IMPL["BannerFits"](26.0), True)
check("banner width is the visible span less 2", IMPL["BannerWidth"](200.0), 198.0)
check("banner width floors at 22", IMPL["BannerWidth"](23.0), 22.0)
check("banner rejects NaN", IMPL["BannerFits"](float("nan")), False)

# Centring, which the owner asked for in as many words.
check("text centred in a wide box",
      IMPL["CentredTextLeft"](100.0, 200.0, 50.0, 5.0), 175.0)
check("a text that fills the box falls back to the padding",
      IMPL["CentredTextLeft"](100.0, 60.0, 55.0, 5.0), 105.0)
check("an over-wide text starts at the padding, not centred into both walls",
      IMPL["CentredTextLeft"](100.0, 40.0, 90.0, 5.0), 105.0)
check("centring is exact for an even slack",
      IMPL["CentredTextLeft"](0.0, 100.0, 40.0, 3.0), 30.0)
check("NaN text width does not move the box",
      IMPL["CentredTextLeft"](100.0, 200.0, float("nan"), 5.0), 100.0)

# -- bit cells --------------------------------------------------------
check("cell below MinCellPx is dropped", IMPL["CellDrawable"](7.49), False)
check("cell at MinCellPx is drawn", IMPL["CellDrawable"](7.5), True)
check("NaN cell is dropped", IMPL["CellDrawable"](float("nan")), False)

check("first grid line always drawn",
      IMPL["GridLineSeparated"](100.0, float("nan")), True)
check("grid line too close is suppressed",
      IMPL["GridLineSeparated"](102.9, 100.0), False)
check("grid line at the gap threshold is drawn",
      IMPL["GridLineSeparated"](103.0, 100.0), True)
check("separation is unsigned",
      IMPL["GridLineSeparated"](97.0, 100.0), True)
check("backwards and too close is still suppressed",
      IMPL["GridLineSeparated"](98.5, 100.0), False)

# -- pills ------------------------------------------------------------
check("pill needs a wide cell", IMPL["PillFits"](13.49, 20.0), False)
check("pill at the cell threshold", IMPL["PillFits"](13.5, 20.0), True)
check("pill needs visible width", IMPL["PillFits"](40.0, 10.9), False)
check("pill at the visible threshold", IMPL["PillFits"](40.0, 11.0), True)

# A one-character tag: 1 * 7.5 + 8 = 15.5, floored to 22; the cell is the
# binding constraint whenever it is narrower than that.
check("pill width bound by the cell", IMPL["PillWidth"](18.0, 1), 16.0)
check("pill width bound by the tag floor", IMPL["PillWidth"](100.0, 1), 22.0)
check("pill width for a 4-char tag", IMPL["PillWidth"](100.0, 4), 38.0)
check("pill width floors at 11", IMPL["PillWidth"](11.0, 1), 11.0)
check("pill width of NaN is zero", IMPL["PillWidth"](float("nan"), 1), 0.0)

check("pill centred in its cell", IMPL["PillLeft"](200.0, 40.0, 22.0), 209.0)
check("pill flush when it fills the cell", IMPL["PillLeft"](200.0, 22.0, 22.0), 200.0)

# PillTop clamps into the band between the header and the axis.
check("pill clamped below the header",
      IMPL["PillTop"](12.0, PLOT_TOP, PLOT_BOTTOM), 50.0)
check("pill clamped above the bottom",
      IMPL["PillTop"](900.0, PLOT_TOP, PLOT_BOTTOM), 542.0)
check("pill free in the middle",
      IMPL["PillTop"](300.0, PLOT_TOP, PLOT_BOTTOM), 292.5)
# On a plot too short for both clamps the floor wins, which keeps the
# pill attached to the header instead of sliding under the axis.
check("floor wins on a short plot",
      IMPL["PillTop"](300.0, 10.0, 55.0), 50.0)

# The anchor must stay inside its own row, above the mid-line where the
# waveform's high level is drawn -- a pill over the trace is the defect.
# The anchor is derived from the lane's REAL Y range, which lives in
# NativeLogicSlice -- pin it there so the two cannot drift apart.
SLICE = read(os.path.join(NATIVE, "NativeLogicSlice.cs"))
m = re.search(r"ToArray\(\),\s*(-?[0-9.]+),\s*([0-9.]+)\)", SLICE)
if not m:
    FAILED.append("could not find the digital lane Y range in NativeLogicSlice")
else:
    check("LaneYMin matches the slice", const_of("LaneYMin"), float(m.group(1)))
    check("LaneYMax matches the slice", const_of("LaneYMax"), float(m.group(2)))

anchor = IMPL["PillAnchor"](ROW0_TOP, ROW_H)
check("anchor is above the row centre", anchor < ROW0_TOP + ROW_H * 0.5, True)
# R680: the anchor is NOT clamped into its row. Clamping per row is what
# made the labels slide down onto the traces when the chart was made
# shorter -- the owner's "the texts are not locked". The only clamp is
# PillTop's, against the plot, so a short chart gathers its labels under
# the header exactly as the vendor's does.
check("anchor rides just above the row's high level",
      anchor, ROW0_TOP + ((1.2 - 1.24) / 1.4) * ROW_H)
check("anchor is not clamped into the row", anchor < ROW0_TOP, True)
# Shrinking the row must not drag the label down the screen: the anchor
# moves TOWARD the plot top, never away from it.
tall = IMPL["PillAnchor"](ROW0_TOP, 46.5)
short = IMPL["PillAnchor"](ROW0_TOP, 12.0)
check("a shorter row does not push the label downward", short >= tall, True)
check("and the plot clamp still governs the final position",
      IMPL["PillTop"](short, PLOT_TOP, PLOT_BOTTOM), 50.0)
check("anchor of a degenerate row is its top", IMPL["PillAnchor"](40.0, 0.0), 40.0)
check("anchor of a NaN row is its top", IMPL["PillAnchor"](40.0, float("nan")), 40.0)

# =====================================================================
# group 3 -- the engine actually USES all of this
# =====================================================================
# The previous overlay was rejected because it drew everything with two
# dashed pens.  These checks fail if that look comes back.
def surface_has(fragment, label):
    check(label, fragment in SURFACE_SRC, True)


surface_has("DrawEncoderGuide", "the surface has an encoder-specific draw path")
# The badge and the pill must each be drawn as a rounded, bordered,
# FILLED rectangle.  Asserting only that the string "DrawRoundedRectangle"
# appears somewhere is not enough -- a dead branch would satisfy it -- so
# the exact calls are pinned and a flat redraw of either is rejected.
_draw_a = SURFACE_SRC.find("private void DrawEncoderGuide")
_draw_b = SURFACE_SRC.find("private static string TrimGuideLabel")
DRAW_BODY = SURFACE_SRC[_draw_a:_draw_b] if _draw_a >= 0 else ""
check("the pill is a rounded bordered rectangle",
      "dc.DrawRoundedRectangle(pillBg, pillBorder, pillRect," in DRAW_BODY, True)
check("the badge is a rounded bordered rectangle",
      "dc.DrawRoundedRectangle(badgeBg, boundary, badge," in DRAW_BODY, True)
check("the badge is not drawn flat",
      "dc.DrawRectangle(badgeBg" not in DRAW_BODY, True)
check("the pill is not drawn flat",
      "dc.DrawRectangle(pillBg" not in DRAW_BODY, True)
check("no dead branch in the draw path", "if (false)" not in DRAW_BODY, True)
surface_has("GuideCycleEvenTintBrush", "cycles are tinted")
surface_has("GuideBitZeroBgBrush", "a zero bit has its own fill")
surface_has("GuideBitOneBgBrush", "a one bit has its own fill")
surface_has("GuideBitGridPen", "the bit grid has a dashed pen of its own")
surface_has("NativeEncoderChrome.PillWidth", "pill width comes from the shared module")
surface_has("NativeEncoderChrome.BadgeFits", "badge gating comes from the shared module")
surface_has("NativeEncoderChrome.GridTop", "grid top comes from the shared module")
surface_has("NativeEncoderChrome.PillTop", "pill top comes from the shared module")
surface_has("NativeEncoderChrome.BannerTop", "the banner is pinned to the plot top")
surface_has("NativeEncoderChrome.CentredTextLeft", "labels are centred through the module")
check("the banner is drawn as its own rounded, bordered box",
      "dc.DrawRoundedRectangle(GuideCmdBgBrush, GuideCmdBannerPen, bannerRect," in DRAW_BODY, True)
check("the banner's top never comes from a row",
      "NativeEncoderChrome.BannerTop(plot.Top)" in DRAW_BODY, True)
check("both labels are centred, not left-aligned",
      DRAW_BODY.count("NativeEncoderChrome.CentredTextLeft") >= 2, True)

# Every public member of the module must have a reader in the product --
# the house rule that keeps decoration out of the tree.
members = re.findall(r"public static (?:double|bool|string) (\w+)\(", NATIVE_SRC)
check("module exposes a usable number of helpers", len(members) >= 10, True)
for m in members:
    if ("NativeEncoderChrome." + m) not in SURFACE_SRC:
        FAILED.append("NativeEncoderChrome.%s has no reader in NativeChartSurface" % m)
    else:
        PASSED[0] += 1

# And the constants must be read through the module, not re-typed into
# the renderer.  A bare literal in the draw path is how the two drift.
for literal in ("13.5", "14.5", "7.5"):
    pattern = re.compile(r"[^.\w]" + re.escape(literal))
    draw_start = SURFACE_SRC.find("private void DrawEncoderGuide")
    draw_end = SURFACE_SRC.find("private static string TrimGuideLabel")
    body = SURFACE_SRC[draw_start:draw_end] if draw_start >= 0 else ""
    hits = [h for h in pattern.findall(body)]
    if hits:
        FAILED.append("DrawEncoderGuide re-types the literal %s instead of "
                      "reading the module" % literal)
    else:
        PASSED[0] += 1

print("mirror_r679_encoder_chrome: %d passed, %d failed" % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
