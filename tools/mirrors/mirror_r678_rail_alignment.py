#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R678 mirror: the name rail sits exactly on the trace it names.

This does not re-implement the band arithmetic and then congratulate
itself for agreeing.  It EXECUTES the shipped C# -- NativeLaneMarks
.TryRowBand and .RowCenter -- through cs_pure_eval, and checks the
numbers the renderer and the rail will both receive.

The defect it exists to prevent is specific and was shipped: the rail
was a sixteen-row uniform grid over the whole control, while the engine
drew N rows inside a plot inset by 10 px at the top and 32 px at the
bottom.  Every assertion below is written so that restoring any one of
those three mistakes fails it.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

import cs_pure_eval as E  # noqa: E402

SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                   "NativeLaneMarks.cs")
IMPL = E.load(SRC, required=("TryRowBand", "RowCenter"))

# The engine's own plot geometry, read from NativeChartSurface.PlotRectBase:
#     plot = new Rect(left, 10, width, ActualHeight - 42.0)
PLOT_TOP = 10.0
PLOT_BOTTOM_BAND = 42.0

FAILED = []
PASSED = [0]


def check(name, got, want, tol=1e-9):
    ok = (got == want) if isinstance(want, bool) else abs(got - want) <= tol
    if ok:
        PASSED[0] += 1
    else:
        FAILED.append("%s: got %r want %r" % (name, got, want))


def check_true(name, got):
    check(name, bool(got), True)


def check_false(name, got):
    check(name, bool(got), False)


def main():
    def band(plot_top, plot_height, start, span, row):
        """Returns (ok, top, height) from the shipped C#."""
        return IMPL["TryRowBand"](plot_top, plot_height, start, span, row)

    # ---- group 1: the band is inside the plot, not the control ----------
    # A 400 px control gives a plot of top 10, height 358.
    H = 400.0
    plot_h = H - PLOT_BOTTOM_BAND
    ok, top, height = band(PLOT_TOP, plot_h, 0.0, 16.0, 0)
    check_true("row0 placed", ok)
    check("row0 height", height, plot_h / 16.0)
    check("row0 top", top, PLOT_TOP)
    # The uniform-grid bug put row 0 at 0 and row 15 at 375.  Both are
    # wrong, and the error GROWS down the stack -- that is what the
    # operator saw as names drifting away from their signals.
    check("row0 top is not the control top", top != 0.0, True)

    ok, top15, h15 = band(PLOT_TOP, plot_h, 0.0, 16.0, 15)
    check_true("row15 placed", ok)
    check("row15 top", top15, PLOT_TOP + 15.0 * (plot_h / 16.0))
    check("row15 bottom is the plot bottom", top15 + h15, PLOT_TOP + plot_h)
    old_grid_top15 = 15.0 * (H / 16.0)
    check("the old grid was wrong by >18px at row15",
          abs(top15 - old_grid_top15) > 18.0, True)

    # ---- group 2: the row count is the DOCUMENT's, not sixteen ----------
    # Eight visible lanes means eight rows, each twice as tall.  The old
    # rail kept sixteen entries: sixteen cramped names beside eight fat
    # signals -- the "all bunched together" report.
    ok, top, height = band(PLOT_TOP, plot_h, 0.0, 8.0, 0)
    check_true("8-lane row0 placed", ok)
    check("8-lane row height", height, plot_h / 8.0)
    check("8-lane row is twice a 16-lane row", height, 2.0 * (plot_h / 16.0))
    ok, top7, h7 = band(PLOT_TOP, plot_h, 0.0, 8.0, 7)
    check("8-lane last row ends at the plot bottom", top7 + h7, PLOT_TOP + plot_h)

    # ---- group 3: the lane window moves the rows -------------------------
    # Panned down by two rows, row 2 occupies what row 0 used to.
    ok, top, height = band(PLOT_TOP, plot_h, 2.0, 16.0, 2)
    check_true("panned row2 placed", ok)
    check("panned row2 top", top, PLOT_TOP)
    ok0, _, _ = band(PLOT_TOP, plot_h, 2.0, 16.0, 0)
    check_false("panned-off row0 refused", ok0)
    ok1, _, _ = band(PLOT_TOP, plot_h, 2.0, 16.0, 1)
    check_false("panned-off row1 refused", ok1)

    # A zoomed lane window (span 4 of 16) makes rows four times taller.
    ok, _, hz = band(PLOT_TOP, plot_h, 0.0, 4.0, 0)
    check("lane-zoom row height", hz, plot_h / 4.0)

    # ---- group 4: half-open edges -- no zero-area placement --------------
    # A row whose bottom lands exactly on the plot top has no visible
    # area.  Placing a name there is placing it on nothing.
    ok, _, _ = band(PLOT_TOP, plot_h, 1.0, 16.0, 0)
    check_false("row exactly above the window refused", ok)
    ok, _, _ = band(PLOT_TOP, plot_h, 0.0, 16.0, 16)
    check_false("row exactly below the window refused", ok)
    ok, _, _ = band(PLOT_TOP, plot_h, 0.0, 16.0, -1)
    check_false("negative row refused", ok)

    # ---- group 5: unusable geometry is refused, not guessed --------------
    ok, _, _ = band(PLOT_TOP, 0.0, 0.0, 16.0, 0)
    check_false("zero-height plot refused", ok)
    ok, _, _ = band(PLOT_TOP, plot_h, 0.0, 0.0, 0)
    check_false("zero span refused", ok)
    ok, _, _ = band(PLOT_TOP, plot_h, 0.0, -4.0, 0)
    check_false("negative span refused", ok)
    ok, _, _ = band(float("nan"), plot_h, 0.0, 16.0, 0)
    check_false("NaN plot top refused", ok)
    ok, _, _ = band(PLOT_TOP, float("inf"), 0.0, 16.0, 0)
    check_false("infinite height refused", ok)
    ok, _, _ = band(PLOT_TOP, plot_h, float("nan"), 16.0, 0)
    check_false("NaN window start refused", ok)

    # ---- group 6: the label centre is the band centre --------------------
    ok, top, height = band(PLOT_TOP, plot_h, 0.0, 16.0, 3)
    centre = IMPL["RowCenter"](top, height)
    check("row3 centre", centre, top + height / 2.0)
    check("row3 centre is inside its own band",
          top < centre < top + height, True)
    # Across every row, consecutive centres are exactly one row apart --
    # the property the drifting rail violated.
    centres = []
    for r in range(16):
        ok, t, h = band(PLOT_TOP, plot_h, 0.0, 16.0, r)
        check_true("row%d placed" % r, ok)
        centres.append(IMPL["RowCenter"](t, h))
    steps = [centres[i + 1] - centres[i] for i in range(15)]
    for i, step in enumerate(steps):
        check("centre step %d is one row" % i, step, plot_h / 16.0, tol=1e-9)

    # ---- group 7: the rail and the renderer get the SAME band ------------
    # Not a tautology: both callers are proven to route through this one
    # function by check_r678_rail_is_placed_by_the_engine in
    # static_checks.py.  Here we only pin that the function is a pure
    # function of its arguments -- the same question asked twice gets the
    # same answer, so two callers cannot drift.
    for args in [(PLOT_TOP, plot_h, 0.0, 16.0, 5),
                 (PLOT_TOP, plot_h, 2.5, 9.0, 4),
                 (0.0, 120.0, 0.0, 3.0, 1)]:
        a = band(*args)
        b = band(*args)
        check("deterministic %r" % (args,), a == b, True)

    # ---- group 8: a real 1080p-ish window, numbers an eye can check ------
    # 600 px control, 12 lanes: plot height 558, row height 46.5.
    ph = 600.0 - PLOT_BOTTOM_BAND
    ok, t0, h0 = band(PLOT_TOP, ph, 0.0, 12.0, 0)
    check("12-lane row height", h0, 46.5)
    check("12-lane row0 top", t0, 10.0)
    ok, t11, h11 = band(PLOT_TOP, ph, 0.0, 12.0, 11)
    check("12-lane row11 top", t11, 10.0 + 11 * 46.5)
    check("12-lane row11 top value", t11, 521.5)
    check("12-lane stack ends at", t11 + h11, 568.0)

    print("mirror_r678_rail_alignment: %d passed, %d failed"
          % (PASSED[0], len(FAILED)))
    for line in FAILED:
        print("  FAIL " + line)
    return 1 if FAILED else 0


if __name__ == "__main__":
    sys.exit(main())
