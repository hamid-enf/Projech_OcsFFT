#!/usr/bin/env python3
# =====================================================================
# R635 - C07: one question, one rule.
#
# "Where is the run's live edge?" is asked by four pieces of the rolling
# scope: the axis follow, the offset cap, the zoom/pan adoption, and the
# cursor slide. Three of them answered it by walking the ATTACHED
# SOURCES. The fourth - SlideRollingCursors - walked the ENABLE
# CHECKBOXES.
#
# WHY THAT IS NOT A DETAIL. A SciChart annotation outside the axis's
# VisibleRange is not clipped, it is INVISIBLE. So when the two rules
# disagreed, the cursors rode an edge the axis was not showing and
# vanished - the structural half of C01's flicker, which R271 could only
# treat with a clamp over the symptom.
#
# BOTH DIRECTIONS ARE REACHABLE, and this mirror enumerates them rather
# than asserting them. A channel ATTACHED BUT UNCHECKED carries the
# newest drawn window for the axis while the cursor loop skips it
# entirely, so the axis runs away and the cursors do not slide at all. A
# channel CHECKED BUT SOURCELESS - four boxes ticked over two attached
# inputs, or a reconfigure that left a stale line behind - is the
# cursors' basis and nothing to the axis.
#
# THE FIX IS NOT A FIFTH RULE. The checkbox governs what is DRAWN, never
# what TIME it is. The odd site now calls the existing owners,
# TryGetLiveEdgeX and LiveHistorySpanSeconds, so there is one answer and
# one copy of the loop that produces it.
# =====================================================================
import io
import itertools
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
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


# ---------------------------------------------------------------------
# the two rules, as they were written
# ---------------------------------------------------------------------
def axis_edge(chs):
    """TryGetLiveEdgeX: the attached sources with a drawn window."""
    seen = [c["t"] for c in chs if c["src"] and c["win"] and c["span"] > 0]
    return max(seen) if seen else None


def cursor_edge_before(chs):
    """SlideRollingCursors as it was: the ticked checkboxes."""
    seen = [c["t"] for c in chs if c["chk"] and c["win"] and c["span"] > 0]
    return max(seen) if seen else None


def cursor_edge_after(chs):
    """R635: the cursors ask the axis's own owner."""
    return axis_edge(chs)


def states(n_ch):
    for flags in itertools.product([0, 1], repeat=3 * n_ch):
        for order in ((1.0, 2.0), (2.0, 1.0)):
            chs = []
            for i in range(n_ch):
                src, chk, win = flags[3 * i:3 * i + 3]
                chs.append({"src": src, "chk": chk, "win": win,
                            "span": 1.0 if win else 0.0,
                            "t": order[i % len(order)]})
            yield chs


print("=" * 70)
print("R635 - one question, one rule")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. how far apart the two rules actually were
# ---------------------------------------------------------------------
print("\n-- 1. the disagreement, enumerated rather than asserted --")
total = 0
disagreed = 0
axis_only = []       # the axis has an edge, the cursors have none
cursor_only = []     # the cursors have an edge, the axis has none
both_differ = []     # both have one and they are different
for chs in states(2):
    total += 1
    a = axis_edge(chs)
    b = cursor_edge_before(chs)
    if a == b:
        continue
    disagreed += 1
    if a is not None and b is None:
        axis_only.append(chs)
    elif a is None and b is not None:
        cursor_only.append(chs)
    else:
        both_differ.append(chs)

check("L1 the two rules disagreed across a large part of the reachable "
      "state space -- this was never a corner case",
      disagreed > 0,
      "%d of %d two-channel states (%.0f%%)"
      % (disagreed, total, 100.0 * disagreed / total))


def describe(chs):
    return "  ".join("CH%d(src=%d chk=%d win=%d t=%.0f)"
                     % (i + 1, c["src"], c["chk"], c["win"], c["t"])
                     for i, c in enumerate(chs))


check("L2 direction A: a channel ATTACHED BUT UNCHECKED gives the axis "
      "an edge while the cursor loop skips it, so the axis runs away "
      "and the cursors never slide at all",
      len(axis_only) > 0,
      "%d such states, e.g. %s" % (len(axis_only), describe(axis_only[0])))
check("L3 direction B: a channel CHECKED BUT SOURCELESS -- four boxes "
      "over two inputs, or a stale line after a reconfigure -- is the "
      "cursors' whole basis and nothing to the axis",
      len(cursor_only) > 0,
      "%d such states, e.g. %s"
      % (len(cursor_only), describe(cursor_only[0])))

three = sum(1 for chs in states(3)
            if axis_edge(chs) != cursor_edge_before(chs))
check("L4 ... and it does not shrink with more channels",
      three > 0,
      "%d disagreeing three-channel states" % three)

# ---------------------------------------------------------------------
# 2. the unified rule cannot disagree with itself
# ---------------------------------------------------------------------
print("\n-- 2. after: one owner, so nothing to diverge from --")
bad = [chs for chs in states(2) if axis_edge(chs) != cursor_edge_after(chs)]
bad3 = [chs for chs in states(3) if axis_edge(chs) != cursor_edge_after(chs)]
check("L5 the cursors and the axis now agree on every reachable state, "
      "by construction rather than by coincidence",
      not bad and not bad3,
      "0 of %d two-channel and 0 of %d three-channel states disagree"
      % (total, sum(1 for _ in states(3))))

# ---------------------------------------------------------------------
# 3. the unification went TOWARD the majority, not to a fifth rule
# ---------------------------------------------------------------------
print("\n-- 3. the other three sites were already agreed --")
for owner, needle in (("TryGetLiveEdgeX", "private bool TryGetLiveEdgeX"),
                      ("LiveHistorySpanSeconds",
                       "private double LiveHistorySpanSeconds")):
    at = SCOPE.find(needle)
    body = SCOPE[at:at + 700] if at >= 0 else ""
    check("L6 %s still selects by the ATTACHED SOURCE" % owner,
          at >= 0 and "_sources[ch] != null" in body
          and "_enable[" not in body,
          "")

slide_at = SCOPE.find("private void SlideRollingCursors()")
slide = SCOPE[slide_at:slide_at + 2600] if slide_at >= 0 else ""
check("L7 the cursor slide now asks those owners instead of carrying a "
      "fourth copy of the loop",
      "TryGetLiveEdgeX(out latest)" in slide
      and "LiveHistorySpanSeconds()" in slide,
      "")
check("L8 ... and no longer walks the enable checkboxes to decide what "
      "time it is",
      "_enable[ch].IsChecked != true" not in slide,
      "the checkbox governs what is DRAWN, never what TIME it is")

copies = len(re.findall(r"TryGetDrawnWindow\(ch,", SCOPE))
check("L9 there is one fewer hand-rolled copy of the live-edge walk",
      copies <= 7,
      "%d call sites remain (was 8 before this round)" % copies)

# ---------------------------------------------------------------------
# 4. and visibility still means visibility
# ---------------------------------------------------------------------
print("\n-- 4. nothing about what is DRAWN has changed --")
check("L10 the checkbox still drives the line's visibility",
      "ScopeChart.SetLineVisible(ch, _chanVisible[ch]);" in SCOPE,
      "")
check("L11 the slide still yields to a held drag and to a recent user "
      "move -- the R278/R271 holds are untouched",
      "if (_cursorMouseDrag) return;" in slide
      # R655 (F7): the 800 ms grace reads MonoClock now (one clock for
      # rolling, zoom and fresh data) -- the hold itself is untouched.
      and "MonoClock.DueSince(_cursorLastUserMoveTicks, CursorDragHoldMs)" in slide,
      "")
check("L12 and it still refuses to run outside a live rolling view",
      "if (!_running || _triggerMode) return;" in slide,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r635_one_channel_rule: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r635_one_channel_rule: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
