#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R697 / LA rendering audit M3 -- the hover readout measured a bounded
neighbourhood and reported the result as if it were the whole run.

DigitalLaneChart's hover walks left and right from the sample under the
pointer to find the edges bracketing the current level, then the edge
after that, and prints T1 (high time), T0 (low time), the single-cycle
period, the frequency and the duty. The walk is bounded:

    const int MaxHoverWalk = 500000;
    int leftBound  = Math.Max(segStart, i - MaxHoverWalk);
    int rightBound = Math.Min(segEnd,   i + MaxHoverWalk);

The bound is right -- a pointer move must not scan millions of retained
samples -- and the code already does the hard half of the job: it sets
cycleIncomplete when a walk ends on a bound and suppresses period,
frequency and duty. What it did NOT do was say anything about T1 and
T0, which are printed from the same clipped walk, in the same format
as a figure measured end to end.

The error is not a rounding error. The reported run length saturates at
the budget:

    10 MS/s, 1 000 000-sample run   ->  50 ms printed,  100 ms true   50%
    10 MS/s, 2 000 000-sample run   ->  50 ms printed,  200 ms true   25%
    20 MS/s, 3 000 000-sample run   ->  25 ms printed,  150 ms true   17%

A slow lane -- an I2C bus idling between transactions, a reset line, a
chip select held for a long burst -- is exactly where a user hovers to
ask "how long was this low?", and it is exactly the case the budget
clips.

There is a second, quieter point. A walk can also stop at a SEAM or at
the true end of the segment, and that is NOT a truncated measurement:
the run really does end there. The readout already marks a seam with
[burst seam]. So the fix must separate "stopped because the budget ran
out" from "stopped because the data ended", and only the first is a
lower bound. leftBound is max(segStart, i - MaxHoverWalk), so the
budget binds exactly when leftBound > segStart; symmetrically on the
right.

What this mirror holds:

  A. The model. A walk over a synthetic lane, compared against the
     TRUE run lengths computed directly from the pattern. Every case
     where the budget clips must be flagged, every case where it does
     not must not be, and a flagged value must be a genuine lower
     bound (printed <= true), never an over-estimate.
  B. The seam/budget distinction, which is the part that is easy to
     get backwards: a run ending exactly at a segment boundary is
     complete, not truncated, even though the walk also stops there.
  C. The structural laws over the real C#.
  D. Mutants: each law attacked with a mutated copy of the source.
"""

import os
import random
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

CHART_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting",
                         "Views", "DigitalLaneChart.xaml.cs")

PASSED = [0]
FAILED = [0]


def law(name, ok, detail=""):
    if ok:
        PASSED[0] += 1
        print("[PASS] %s%s" % (name, ("  -- " + detail) if detail else ""))
    else:
        FAILED[0] += 1
        print("[FAIL] %s%s" % (name, ("  -- " + detail) if detail else ""))


def read(path):
    with open(path, "r", encoding="utf-8") as fh:
        return fh.read()


def strip_comments(text):
    """The comment explaining the fix must not satisfy the check for it."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def mutate(text, old, new):
    assert text.count(old) >= 1, "mutation anchor missing: " + old[:70]
    return text.replace(old, new, 1)


MAX_WALK = 500000


# ===========================================================================
# A + B -- the model
# ===========================================================================

def hover(levels, i, seg_start, seg_end, max_walk=MAX_WALK):
    """Transcription of the hover walk, returning what the readout would
    say and why it stopped."""
    level = levels[i]
    left_bound = max(seg_start, i - max_walk)
    right_bound = min(seg_end, i + max_walk)

    s_left = i
    while s_left > left_bound and levels[s_left - 1] == level:
        s_left -= 1
    s_right = i + 1
    while s_right < right_bound and levels[s_right] == level:
        s_right += 1
    nxt = 1 - level
    s_next_end = s_right
    while s_next_end < right_bound and levels[s_next_end] == nxt:
        s_next_end += 1

    # The product's distinction, transcribed. Stopping ON the bound is not
    # enough -- the run may have ended exactly there -- so the level must
    # be shown to CONTINUE past it.
    left_budget = ((s_left == left_bound) and (left_bound > seg_start)
                   and levels[left_bound - 1] == level)
    right_budget = ((s_right == right_bound) and (right_bound < seg_end)
                    and levels[right_bound] == level)
    next_budget = ((s_next_end == right_bound) and (right_bound < seg_end)
                   and levels[right_bound] == nxt)
    cur_bound = left_budget or right_budget
    next_bound = next_budget

    t_cur = s_right - s_left
    t_next = s_next_end - s_right
    t_high = t_cur if level == 1 else t_next
    t_low = t_next if level == 1 else t_cur
    high_bound = cur_bound if level == 1 else next_bound
    low_bound = next_bound if level == 1 else cur_bound

    cycle_incomplete = (s_left == left_bound or s_right == right_bound
                        or s_next_end == right_bound)
    return {
        "t_high": t_high, "t_low": t_low,
        "high_is_bound": high_bound, "low_is_bound": low_bound,
        "truncated": cur_bound or next_bound,
        "cycle_incomplete": cycle_incomplete,
        "period": 0 if cycle_incomplete else (t_high + t_low),
    }


def true_run_at(levels, i, seg_start, seg_end):
    """The honest answer: walk with no budget at all."""
    level = levels[i]
    a = i
    while a > seg_start and levels[a - 1] == level:
        a -= 1
    b = i + 1
    while b < seg_end and levels[b] == level:
        b += 1
    return b - a


print("=" * 74)
print("R697 / LA rendering M3 -- the hover readout hid its own search bound")
print("=" * 74)
print()
print("A. a clipped run is detected, and a detected one is a LOWER bound")
print("-" * 74)

# Long constant runs, the case the budget clips.
for run_len, label in [(200000, "inside the budget"),
                       (499999, "one short of the budget"),
                       (500001, "one past the budget"),
                       (1000000, "twice the budget"),
                       (3000000, "six times the budget")]:
    n = run_len + 200000
    levels = [0] * n
    # one long low run, then high
    for k in range(run_len, n):
        levels[k] = 1
    i = run_len // 2
    r = hover(levels, i, 0, n)
    truth = true_run_at(levels, i, 0, n)
    clipped = r["t_low"] < truth
    law("A.%d-sample run (%s)" % (run_len, label),
        r["low_is_bound"] == clipped and r["t_low"] <= truth,
        "printed T0 %d of a true %d, flagged=%s"
        % (r["t_low"], truth, r["low_is_bound"]))

print()
print("B. a run that ends at a SEAM is complete, not truncated")
print("-" * 74)

# A short segment: the walk stops at segEnd, but that IS the end of the
# data, so nothing is a lower bound.
n = 4000
levels = [0] * n
seg_start, seg_end = 0, 1500      # segment shorter than the budget
for k in range(700, 1500):
    levels[k] = 1
r = hover(levels, 300, seg_start, seg_end)
law("B1 a walk stopped by a segment boundary is NOT called truncated",
    r["truncated"] is False,
    "segment is %d samples, far inside the %d budget"
    % (seg_end - seg_start, MAX_WALK))

r = hover(levels, 1000, seg_start, seg_end)
law("B2 ... on the right edge of the segment either",
    r["truncated"] is False,
    "run ends at segEnd=%d, which is real data ending" % seg_end)

# And the inverse: a segment LONGER than the budget must still clip.
n = 2000000
levels = [0] * n
r = hover(levels, 1000000, 0, n)
law("B3 a long segment still clips on the budget",
    r["truncated"] is True and r["low_is_bound"] is True,
    "printed T0 %d, budget %d" % (r["t_low"], MAX_WALK))

# A mid-record segment start (segStart > 0) must behave like a seam too.
n = 3000000
levels = [0] * n
r = hover(levels, 1200000, 1150000, 1250000)
law("B4 a mid-record segment is bounded by its own edges, not the budget",
    r["truncated"] is False,
    "segment [1150000,1250000) is 100 000 samples, inside the budget")

print()
print("C. the magnitude -- why this is not a rounding error")
print("-" * 74)

for rate, run in [(10e6, 1000000), (10e6, 2000000), (20e6, 3000000)]:
    printed = min(run, MAX_WALK) / rate
    truth = run / rate
    law("C %.0f MS/s, %d-sample run" % (rate / 1e6, run),
        printed < truth * 0.55,
        "readout would say %.1f ms for a true %.1f ms (%.0f%%)"
        % (printed * 1e3, truth * 1e3, 100 * printed / truth))

print()
print("D. random corpus -- the flag never lies in either direction")
print("-" * 74)

rng = random.Random(69701)
BAD_OVER = [0]
BAD_MISS = [0]
BAD_FALSE = [0]
CLIPS = [0]
SMALL = 4000                      # a small budget keeps the corpus cheap
for _ in range(300):
    n = rng.randrange(2000, 30000)
    seg_start = 0
    seg_end = n
    # a lane of random run lengths, some far longer than the small budget
    levels = []
    lvl = rng.randrange(2)
    while len(levels) < n:
        runlen = rng.choice([rng.randrange(1, 50), rng.randrange(1, 2000),
                             rng.randrange(1, 20000)])
        levels.extend([lvl] * runlen)
        lvl = 1 - lvl
    levels = levels[:n]
    i = rng.randrange(n)
    r = hover(levels, i, seg_start, seg_end, SMALL)
    truth = true_run_at(levels, i, seg_start, seg_end)
    printed = r["t_high"] if levels[i] == 1 else r["t_low"]
    flagged = r["high_is_bound"] if levels[i] == 1 else r["low_is_bound"]
    if printed > truth:
        BAD_OVER[0] += 1
    if printed < truth:
        CLIPS[0] += 1
        if not flagged:
            BAD_MISS[0] += 1
    if printed == truth and flagged:
        # Flagging a value that happens to be exact is only wrong if the
        # walk could have continued -- at a segment edge it could not.
        BAD_FALSE[0] += 1

law("D1 a printed run is never longer than the truth",
    BAD_OVER[0] == 0, "%d over-estimates in 300 trials" % BAD_OVER[0])
law("D2 every clipped run is flagged", BAD_MISS[0] == 0,
    "%d clipped of 300 trials, %d unflagged" % (CLIPS[0], BAD_MISS[0]))
law("D3 ... and the corpus actually produced clipping", CLIPS[0] > 20,
    "%d of 300 trials clipped against the %d-sample test budget"
    % (CLIPS[0], SMALL))
law("D4 an exact value is not flagged as a bound", BAD_FALSE[0] == 0,
    "%d false flags" % BAD_FALSE[0])

print()
print("E. structural laws over the real DigitalLaneChart.xaml.cs")
print("-" * 74)

src = read(CHART_SRC)


def chart_laws(text):
    body = strip_comments(text)
    return {
        # the budget still exists -- this round does not remove it
        "budget": "const int MaxHoverWalk = 500000;" in body,
        # budget-clipping is distinguished from a seam or a real edge
        "left": ("bool leftBudgetClipped = sLeft == leftBound && leftBound > segStart"
                 in body
                 and "LevelOf(_retainedWords[leftBound - 1], lane) == level;" in body),
        "right": ("bool rightBudgetClipped = sRight == rightBound && rightBound < segEnd"
                  in body
                  and "LevelOf(_retainedWords[rightBound], lane) == level;" in body),
        "next": ("bool nextBudgetClipped = sNextEnd == rightBound && rightBound < segEnd"
                 in body
                 and "LevelOf(_retainedWords[rightBound], lane) == nextLevel;" in body),
        # mapped onto the two values that are printed
        "maps_high": "bool highIsBound = level == 1 ? curIsBound : nextIsBound;" in body,
        "maps_low": "bool lowIsBound = level == 1 ? nextIsBound : curIsBound;" in body,
        # and each printed as a lower bound when it is one
        "prints_high": 'highIsBound ? "\u2265 " : ""' in body,
        "prints_low": 'lowIsBound ? "\u2265 " : ""' in body,
        # with an explicit reason, naming the remedy
        "explains": "searchTruncated" in body and "zoom in or use markers" in text,
        # the existing suppression is untouched
        "period_still_suppressed":
            "double period = (!cycleIncomplete && (tHigh + tLow) > 0.0)" in body,
        # and the seam marker is still its own, separate statement
        "seam_separate": '[burst seam]' in text,
    }


laws = chart_laws(src)
for key in sorted(laws):
    law("E.%s" % key, laws[key] is True)

print()
print("F. mutants -- every law must reject a broken source")
print("-" * 74)

for title, old, new, expect in [
    ("the budget clip is conflated with the segment edge",
     "bool leftBudgetClipped = sLeft == leftBound && leftBound > segStart",
     "bool leftBudgetClipped = sLeft == leftBound && false", "left"),
    ("stopping ON the bound is taken as proof the run continues",
     "&& LevelOf(_retainedWords[rightBound], lane) == level;",
     ";", "right"),
    ("T1 goes back to printing a clipped run as exact",
     'highIsBound ? "\u2265 " : ""', '""', "prints_high"),
    ("T0 goes back to printing a clipped run as exact",
     'lowIsBound ? "\u2265 " : ""', '""', "prints_low"),
    ("high/low mapping is swapped onto the wrong value",
     "bool highIsBound = level == 1 ? curIsBound : nextIsBound;",
     "bool highIsBound = level == 1 ? nextIsBound : curIsBound;", "maps_high"),
    ("the period suppression is dropped",
     "double period = (!cycleIncomplete && (tHigh + tLow) > 0.0)",
     "double period = ((tHigh + tLow) > 0.0)", "period_still_suppressed"),
    ("the budget is silently removed instead of reported",
     "const int MaxHoverWalk = 500000;",
     "const int MaxHoverWalk = int.MaxValue;", "budget"),
]:
    broke = chart_laws(mutate(src, old, new))
    law("F.mutant: " + title, broke[expect] is False,
        "law '%s' must reject it" % expect)

# The model must be falsifiable too: a transcription that forgets the
# segStart test re-breaks B1/B4, and the corpus has to notice.
def hover_naive(levels, i, seg_start, seg_end, max_walk):
    level = levels[i]
    lb = max(seg_start, i - max_walk)
    rb = min(seg_end, i + max_walk)
    s_left = i
    while s_left > lb and levels[s_left - 1] == level:
        s_left -= 1
    return s_left == lb          # the defect: no "lb > seg_start" test

n = 4000
levels = [0] * n
law("F.model forgetting the segStart test turns a seam into a false "
    "'truncated'",
    hover_naive(levels, 300, 0, 1500, MAX_WALK) is True
    and hover(levels, 300, 0, 1500)["truncated"] is False,
    "B1's case: the naive form flags a complete run")

print()
print("=" * 74)
print("mirror_r697_hover_truncation: %d passed, %d failed"
      % (PASSED[0], FAILED[0]))
print("=" * 74)
sys.exit(1 if FAILED[0] else 0)
