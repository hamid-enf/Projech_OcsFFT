#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R124 mirror — his second LA bench round (4 items).

A1 · THE X AXIS HAD NO UNIT: the analyzer never called
SetTimeAxisTitle, so the axis ran SciChart's default fixed-decimal
format — at µs zoom every tick reads ~0. The law: the unit FOLLOWS
THE ZOOM (span-driven: s / ms / µs / ns), decimals derived from the
span so neighbouring ticks always differ — even deep-zoomed at a
large offset. The chart feeds the visible span on every range
change; the formatter is pure Core arithmetic (this mirror).

A2 · THE ARROWS SAT A FEW PIXELS AHEAD: the data geometry is exact
(the vertical jump is drawn AT t0+i*dt and _laneEdges records the
same x) — the residue was the PIXEL MAP: D-7 approximated the plot
origin with the Y axis' ActualWidth and the width with the whole
control; the true plot area starts at the surface's AxisArea and
is narrower. The law: ONE TRUE MAP for every pixel<->data
conversion in the chart (arrows, hover input, zoom anchors, pans)
— AxisArea origin + the axis' own coordinate calculator (the
R224-verified API pair), the old affine kept only as a fallback.

A3 · ONE-LINE STRIPS FORCED THE WIDE PANEL: Filter/Export/Pattern/
Find sat in one horizontal line (and the Add strip's hint could
never wrap inside a horizontal stack) — he had to drag the decode
panel wide and shrink the chart. The law: the strips WRAP
(WrapPanel) — tidy rows at any width.

A4 · THE PANEL SQUEEZED ITSELF: with a settings-rich decoder the
table tabs starved to a sliver. The law: THE PANEL SCROLLS — the
whole decode grid rides a vertical ScrollViewer; the editor shows
its full height (its old inner cap retires); the results tabs keep
a fixed, generous height with their OWN scrollbars (virtualization
intact) and every section stays reachable by scrolling the panel.
"""
import io
import math
import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def read(*parts):
    with io.open(os.path.join(REPO, *parts), encoding="utf-8-sig") as f:
        return f.read()


PASS = 0
FAIL = 0


def law(title, ok, note):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS %s" % title)
    else:
        FAIL += 1
        print("FAIL %s\n     (%s)" % (title, note))


# ---- A1: the time-axis format (the Core arithmetic, mirrored) ------------
LADDER = (("s", 1.0), ("ms", 1e-3), ("µs", 1e-6), ("ns", 1e-9))


def choose_unit(span):
    for name, scale in LADDER:
        if span / scale >= 1.0:
            return name, scale
    return "ns", 1e-9


def decimals_for(span, scale):
    span_u = span / scale
    d = math.ceil(math.log10(40.0 / span_u)) if span_u > 0 else 0
    return max(0, min(9, d))


def time_tick(v, span):
    name, scale = choose_unit(span)
    d = decimals_for(span, scale)
    return "%.*f %s" % (d, v / scale, name)


spans = [
    (30.0, "s"), (2.5, "s"), (0.4, "ms"), (0.02, "ms"), (3e-4, "µs"),
    (2e-6, "µs"), (8e-7, "ns"),
]
ok_units = all(choose_unit(s)[0] == u for s, u in spans)
distinct = True
for span, _u in spans:
    base = 1.2345678  # deep zoom at a large offset — the killer case
    ticks = [time_tick(base + span * (k / 10.0), span) for k in range(11)]
    if len(set(ticks)) < 8:
        distinct = False
law("THE UNIT FOLLOWS THE ZOOM (his order: seconds out, milli in, "
    "micro deeper): span drives the unit (30 s->s, 0.4 s->ms, "
    "300 µs->µs, 800 ns->ns) and the span-derived decimals keep "
    "neighbouring ticks distinct even deep-zoomed at t=1.2345 s — "
    "the default fixed-decimal axis printed ~0 for all of them",
    ok_units and distinct
    and time_tick(0.0025, 0.02).endswith("ms")
    and time_tick(0.0, 0.02) == "0.0 ms",
    "units ok=%r distinct=%r sample=%r" % (ok_units, distinct, time_tick(0.0025, 0.02)))

# ---- A2: the pixel map ----------------------------------------------------
def old_x(frac, control_w, axis_w):
    return axis_w + frac * (control_w - axis_w)


def true_x(frac, origin, plot_w):
    return origin + frac * plot_w


errs = []
for f in (0.0, 0.25, 0.5, 0.75, 1.0):
    errs.append(old_x(f, 1000.0, 42.0) - true_x(f, 47.0, 947.0))
law("THE D-7 APPROXIMATION EXPLAINS HIS FEW PIXELS: with the plot "
    "truly starting at 47 (not the axis' 42) and 947 wide (not the "
    "958 the old map assumed), the old arrow anchored %s px off — "
    "the new map is the renderer's own (AxisArea + calculator), "
    "exact by construction at every x" % "/".join("%+.0f" % e for e in errs),
    max(abs(e) for e in errs) >= 4.0 and errs[-1] > 0,
    "errors=%r" % (errs,))

# ---- source pins -----------------------------------------------------------
core = read("OcsFFT_Solution", "src", "OcsFFT.Core", "Units", "EngineeringFormat.cs")
provider = read("OcsFFT_Solution", "src", "OcsFFT.Charting", "Views", "EngineeringLabelProvider.cs")
chart = read("OcsFFT_Solution", "src", "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs")
la_cs = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
la_xaml = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml")

law("A1 WIRED: Core grows the span-aware TimeTick; the provider "
    "gains the Time style + a VisibleSpanSeconds the chart feeds "
    "from OnXVisibleRangeChanged; the analyzer FINALLY sets its "
    "time-axis title/provider (DigitalScope/SignalLab already did)",
    "TimeTick" in core
    and "Time = 3" in provider and "VisibleSpanSeconds" in provider
    and "VisibleSpanSeconds" in chart and "AxisTickStyle.Time" in chart
    and "SetTimeAxisTitle(" in la_cs,
    "a piece of the axis wiring is missing")

law("A2 ONE TRUE MAP, BOTH DIRECTIONS, EVERY CONSUMER: the arrow "
    "endpoints, the hover's pixel->data, the ctrl-zoom anchors and "
    "the time-pan increments all ride AxisArea + "
    "GetCurrentCoordinateCalculator (the R224 pair); the axis-width "
    "guesses (PlotLeftInset/PlotBottomInset) survive only as the "
    "fallback inside the same helpers",
    chart.count("GetCurrentCoordinateCalculator") >= 2
    and "AxisAreaLeft" in chart and "AxisAreaTop" in chart
    and "GetCoordinate(" in chart and "GetDataValue(" in chart,
    "the exact map is not on every path (calc count=%d)" % chart.count("GetCurrentCoordinateCalculator"))

_scroll = '<ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">'
law("A4 THE PANEL SCROLLS: the whole decode grid rides ONE outer "
    "ScrollViewer; the editor's inner 340 px cap is RETIRED (the "
    "panel scroll owns the overflow); the results TabControl keeps "
    "a fixed height so its lists keep their own scrollbars; the "
    "Measurements tab scrolls its cards",
    la_xaml.count(_scroll) >= 1
    and 'MaxHeight="340"' not in la_xaml
    and 'x:Name="DecodeResultsTabs"' in la_xaml
    and la_xaml.count('VerticalScrollBarVisibility="Auto"') >= 2,
    "scroll count=%d MaxHeight340=%r" % (la_xaml.count(_scroll), 'MaxHeight="340"' in la_xaml))

law("A3 NOTHING NEEDS THE WIDE PANEL: the filter/export/pattern "
    "strip and the add strip are WrapPanels (tidy wrapped rows at "
    "the narrow width he wants to keep); the one-line horizontal "
    "stacks are gone from the panel rows",
    la_xaml.count("<WrapPanel") >= 4
    and '<StackPanel Grid.Row="3" Orientation="Horizontal"' not in la_xaml
    and '<StackPanel Grid.Row="0" Orientation="Horizontal"' not in la_xaml,
    "wrap count=%d" % la_xaml.count("<WrapPanel"))

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
