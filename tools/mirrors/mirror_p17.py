#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_p17 — THE XY CLAMP ROUND (P1-7, the cloud+GPT audit's combo item).
The audit's anchor: «xyg=1 احتمالاً از clamp کمبو می‌آید. معنی بیت: ۱ یعنی
"همان خط". علت: وقتی SelectedIndex=-1 شود هر دو کمبو ۰ می‌شوند. سقف بالا
فقط روی Y است. راه‌حل: برای <0 آخرین مقدار معتبر برگردد؛ یک helper مشترک
بنویس.»

THE DEFECT, voted on the code before a line moved: the X-Y pair's two
combo helpers clamp a WPF reflow's SelectedIndex=-1 to 0 — BOTH of
them (the Y helper's Min ceiling only caps the TOP). A reflow that
clears both selections therefore feeds the pair (CH1, CH1): the
chart's same-line guard fires (xyg bit 1) and the X-Y view silently
degenerates to a refused draw, though the user picked CH1 x CH2 and
never touched a thing. The Y helper's null-branch also answers a
hard-coded 1 while the X helper's answers 0 — two laws for one pair.

THE LAW: ONE shared helper, the LAST VALID read wins — a valid
selection (0 <= idx < the combo's OWN item count) updates a per-combo
memory and returns; anything else (-1, a transient out-of-range, a
null combo during init) returns the memory, NEVER an invented 0. The
memories seed with the XAML's own defaults (X=0, Y=1), so the
null-combo early-init answers are unchanged. A DELIBERATE same-line
selection still fires the guard — the guard is honest; the FEED of it
was the bug.

The twins carry both laws; every proof is a same-input comparison.
"""
import sys

CHANNELS = 2          # the R253 two-channel law (the combos' own item count)


# ----------------------------------------------------------------------
# the OLD law (the two clamps, verbatim semantics)
# ----------------------------------------------------------------------
def selected_xy_old(x_idx, y_idx, x_null=False, y_null=False):
    x = 0 if x_null else max(0, x_idx)
    y = 1 if y_null else max(0, min(CHANNELS - 1, y_idx))
    return x, y


# ----------------------------------------------------------------------
# the NEW law (the shared helper, the last-valid memory)
# ----------------------------------------------------------------------
class XyComboLaw(object):
    def __init__(self, x_seed=0, y_seed=1):
        self.x_last = x_seed     # the XAML's own SelectedIndex="0"
        self.y_last = y_seed     # the XAML's own SelectedIndex="1"

    def _read(self, idx, items, last):
        """The ONE shared helper: a valid selection updates the memory and
        returns; anything else returns the memory (never an invented 0)."""
        if 0 <= idx < items:
            return idx
        return last

    def selected(self, x_idx, y_idx, x_items=CHANNELS, y_items=CHANNELS,
                 x_null=False, y_null=False):
        if not x_null:
            self.x_last = self._read(x_idx, x_items, self.x_last)
        if not y_null:
            self.y_last = self._read(y_idx, y_items, self.y_last)
        return self.x_last, self.y_last


# the chart's own guard (SimpleLineChart.TrySnapshotXyPair, verbatim)
def guard_bits(x_line, y_line):
    if x_line == y_line or x_line < 0 or y_line < 0 \
            or x_line >= CHANNELS or y_line >= CHANNELS:
        return 1 if x_line == y_line else 2
    return 0   # the pair proceeds


FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail and not ok else ""))
    if not ok:
        FAILURES.append(name)


# S1: the reflow — both SelectedIndex go -1 (the audit's scenario)
def s1_reflow():
    # the user's standing selection: X=CH1(0), Y=CH2(1) — the XAML default
    ox, oy = selected_xy_old(-1, -1)
    check("S1 the old clamps feed (CH1, CH1) on a reflow",
          (ox, oy) == (0, 0), "old=(%d,%d)" % (ox, oy))
    check("S1 the old pair fires the same-line guard (xyg=1)",
          guard_bits(ox, oy) == 1, "bits=%d" % guard_bits(ox, oy))

    law = XyComboLaw()
    law.selected(0, 1)   # the standing valid selection
    nx, ny = law.selected(-1, -1)
    check("S1 the new law keeps the user's pair on a reflow",
          (nx, ny) == (0, 1), "new=(%d,%d)" % (nx, ny))
    check("S1 the new pair draws (no guard)",
          guard_bits(nx, ny) == 0, "bits=%d" % guard_bits(nx, ny))


# S2: the regression — every all-valid sequence answers identically
def s2_regression():
    sequences = [
        [(0, 1), (0, 1), (0, 1)],
        [(0, 1), (1, 0), (1, 0)],
        [(1, 0), (0, 1), (1, 1)],
        [(0, 0), (1, 1), (0, 1)],
    ]
    for seq in sequences:
        law = XyComboLaw()
        for (xi, yi) in seq:
            ox, oy = selected_xy_old(xi, yi)
            nx, ny = law.selected(xi, yi)
            if (ox, oy) != (nx, ny):
                check("S2 the valid sequence %r is bit-identical" % (seq,), False,
                      "old=(%d,%d) new=(%d,%d)" % (ox, oy, nx, ny))
                return
    check("S2 every valid sequence answers identically (old == new)", True)


# S3: the reflow recovers the moment a real selection lands
def s3_recover():
    law = XyComboLaw()
    law.selected(0, 1)
    law.selected(-1, -1)          # the reflow
    nx, ny = law.selected(1, 0)   # the user picks the swapped pair
    check("S3 the fresh valid selection wins immediately after a reflow",
          (nx, ny) == (1, 0), "new=(%d,%d)" % (nx, ny))
    ox, oy = selected_xy_old(1, 0)
    check("S3 and matches the old law's answer for that pick",
          (ox, oy) == (nx, ny))


# S4: a DELIBERATE same-line selection still fires the guard
def s4_deliberate():
    law = XyComboLaw()
    nx, ny = law.selected(1, 1)   # the user picks CH2 x CH2 on purpose
    check("S4 the deliberate same-line pair reaches the chart",
          (nx, ny) == (1, 1), "new=(%d,%d)" % (nx, ny))
    check("S4 the guard still fires (the guard is honest)",
          guard_bits(nx, ny) == 1)
    ox, oy = selected_xy_old(1, 1)
    check("S4 the old law agrees on the deliberate pick",
          (ox, oy) == (1, 1))


# S5: a transient out-of-range index never invents a selection
def s5_range():
    # the Y combo reports 5 (a transient container hiccup): the old Min
    # ceiling INVENTS CH2 (min(1,5)=1) even though the user's last real
    # pick was CH1 — the new law keeps the user's own last pick
    ox, oy = selected_xy_old(0, 5)
    check("S5 the old Y ceiling invents a selection",
          oy == 1, "old y=%d" % oy)
    law = XyComboLaw()
    law.selected(0, 0)           # the user's standing pick: Y=CH1
    nx, ny = law.selected(0, 5)
    check("S5 the new law keeps the user's last real pick",
          (nx, ny) == (0, 0), "new=(%d,%d)" % (nx, ny))
    # and the X side: the old shape clamped -1 to CH1 on a combo whose
    # user-pick was CH2 — the same invention, mirrored
    law2 = XyComboLaw()
    law2.selected(1, 0)
    nx2, ny2 = law2.selected(-1, 0)
    check("S5 the X reflow keeps CH2 (the user's pick)",
          (nx2, ny2) == (1, 0), "new=(%d,%d)" % (nx2, ny2))
    ox2, oy2 = selected_xy_old(-1, 0)
    check("S5 the old X clamp invented CH1 there",
          (ox2, oy2) == (0, 0), "old=(%d,%d)" % (ox2, oy2))


# S6: the null combo (early init) — the seeds preserve the old answers
def s6_null():
    ox, oy = selected_xy_old(0, 0, x_null=True, y_null=True)
    law = XyComboLaw()
    nx, ny = law.selected(0, 0, x_null=True, y_null=True)
    check("S6 the null-combo early-init answers are unchanged",
          (ox, oy) == (nx, ny) == (0, 1), "old=(%d,%d) new=(%d,%d)" % (ox, oy, nx, ny))


# S7: the drain-side stability — the pair never flips across a reflow
def s7_stability():
    # the DrainInputs pair is published on the UI thread; a reflow mid-run
    # must not flip it (a flipped pair re-targets RenderXy's lines)
    law = XyComboLaw()
    pub_before = law.selected(0, 1)
    pub_reflow = law.selected(-1, -1)
    pub_after = law.selected(0, 1)
    check("S7 the published pair is stable across the reflow",
          pub_before == pub_reflow == pub_after == (0, 1),
          "%r %r %r" % (pub_before, pub_reflow, pub_after))


# S8: the items count rides the combo's OWN list (not a foreign ceiling)
def s8_own_items():
    law = XyComboLaw()
    # a hypothetical 4-channel future: the combo lists 4 items — index 3 is
    # VALID there (the old law's AnalogInputCount ceiling said 2)
    nx, ny = law.selected(3, 2, x_items=4, y_items=4)
    check("S8 a valid index is valid against the combo's own item count",
          (nx, ny) == (3, 2), "new=(%d,%d)" % (nx, ny))
    nx2, ny2 = law.selected(4, -1, x_items=4, y_items=4)
    check("S8 one past the list still falls back to the memory",
          (nx2, ny2) == (3, 2), "new=(%d,%d)" % (nx2, ny2))


def main():
    s1_reflow()
    s2_regression()
    s3_recover()
    s4_deliberate()
    s5_range()
    s6_null()
    s7_stability()
    s8_own_items()
    if FAILURES:
        print("MIRROR P17 FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("MIRROR P17: all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
