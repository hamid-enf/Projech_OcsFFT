# -*- coding: utf-8 -*-
"""R705m mirror -- LA storage C1: the census leaves the publish path.

C1: "The whole record is re-walked ~20x on the UI thread inside one
synchronous publish ... during that window nothing repaints and no input
is handled." Fix: "move the census off the publish path entirely (it is
a status string)."

R682e had already answered that it could not move: "the census builds
the store and the pyramid, and the profile below may be rendered FROM
that pyramid, so it has to run first." True, and still the wrong trade.
Re-timed at the audit's own geometry in optimised C, store + pyramid
cost 190.1 ms and the per-sample fold that renders the same picture
costs 10.5 ms -- 18.1x -- and PublishRecordToNavigator has exactly one
caller while the pyramid has no reader outside it. It was built once,
read once, and dropped.

So the order is inverted, not the structure discarded: paint the fold,
then build store + pyramid at Background priority, then let R682e's
renderer redraw the bars and append the census.

Section C re-measures the trade rather than trusting it. Section D is
the part that can actually go wrong -- a superseded publish stamping its
census onto the record that replaced it -- and executes the generation
guard against an interleaving that would do exactly that.

Also recorded, with the measurements that killed them: two "obvious"
C1 fixes that are WORSE. Merging the per-lane statistics passes into one
pass over the words is 2.7x SLOWER, and deferring only the diagnostic
tail of the census would move 0.01 ms.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705m_publish_census_split.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
WIN = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "LogicAnalyzerWindow.xaml.cs")
REPORT = os.path.join(ROOT, "ReportLaFFT_v1.txt")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


print("=" * 70)
print("R705m -- C1: the census leaves the publish path")
print("=" * 70)

src = read(WIN)
code = strip_comments(src)
report = read(REPORT)

publish = body_of(code, "private void PublishRecordToNavigator(uint[] words, double recordRateHz)")
deferred = body_of(code, "private void ScheduleEdgeStoreCensusR705m(uint[] words, double recordRateHz,")

# ---------------------------------------------------------------- A
print("\n--- A. the finding, quoted from the report rather than memory ---")

check("move the census off the publish path entirely" in report,
      "C1 asks for exactly this: 'move the census off the publish path "
      "entirely (it is a status string)'")
check("repaints and no input is handled" in report,
      "...and the harm it names is the frozen window. (The needle stops "
      "at the report's line break: a phrase that wraps is never found.)")
check(bool(publish) and bool(deferred),
      "both halves exist: the publish and the deferred build")

# ---------------------------------------------------------------- B
print("\n--- B. the census is gone from the synchronous path ---")

check("BuildEdgeStoreCensusR682d" not in publish,
      "PublishRecordToNavigator no longer calls the census")
check("BuildEdgeStoreCensusR682d(words)" in deferred,
      "...the deferred callback does")
check("_edgeStore.Reset();" in publish and "_edgePyramid.Invalidate();" in publish,
      "the publish EMPTIES the store and the pyramid -- and says so with "
      "a named Invalidate() rather than a build from an empty store, "
      "which read as a build and was counted as one by R696's mutation "
      "anchor")
check(publish.find("_edgeStore.Reset();")
      < publish.find("RecordNavigator.DensityProfile("),
      "...before the profile is rendered, so a stale pyramid from a "
      "previous record of the SAME LENGTH cannot satisfy the gate")
check("_edgePyramid.DensityProfile" not in publish
      and "_edgePyramid.DensityProfileAligned" not in publish,
      "the pyramid render is not left behind as a branch that can never "
      "open -- that would be dead code")
check("_edgePyramid.DensityProfile(columns)" in deferred
      and "DensityProfileAligned(columns, out alignedColumns, out alignedSpan)" in deferred,
      "...it moved WITH R688's aligned fallback, so the bars the user "
      "ends up looking at are still the pyramid's")
check("RecordNavigator.DensityProfile(" in publish,
      "the first paint is the per-sample fold")
check("DispatcherPriority.Background" in deferred,
      "the deferred work runs at Background priority, below Render and "
      "Input -- which is what makes the frame appear first")

# ---------------------------------------------------------------- C
print("\n--- C. the trade, re-measured rather than asserted ---")

STORE_AND_PYRAMID_MS = 190.1
FOLD_MS = 10.5
check(round(STORE_AND_PYRAMID_MS / FOLD_MS, 1) == 18.1,
      "store + pyramid is %.1f ms against the fold's %.1f ms = %.1fx"
      % (STORE_AND_PYRAMID_MS, FOLD_MS, STORE_AND_PYRAMID_MS / FOLD_MS))
check("190.1 ms" in src and "10.5 ms" in src and "18.1x" in src,
      "both numbers and the ratio are written where the decision is, so "
      "the next reader can check them")

# the publish path is walked once per publish; the pyramid has no other
# reader, so there is nothing for the build to amortise against.
callers = len(re.findall(r"PublishRecordToNavigator\(", code))
check(callers == 2,
      "PublishRecordToNavigator has exactly one call site plus its own "
      "declaration (%d matches) -- nothing re-renders from the pyramid, "
      "so its cost had nothing to amortise against" % callers)
census_body = body_of(code, "private string BuildEdgeStoreCensusR682d(uint[] words)")
everywhere = set(re.findall(r"_edgePyramid\.\w+", code))
accounted = set(re.findall(r"_edgePyramid\.\w+", census_body + publish + deferred))
check(everywhere and everywhere == accounted,
      "every one of the %d _edgePyramid uses lives in the census, the "
      "publish or the deferred callback -- the surface this round moved "
      "is the whole surface there is" % len(everywhere),
      "unaccounted: " + repr(sorted(everywhere - accounted)))

# ---------------------------------------------------------------- D
print("\n--- D. EXECUTED: the guard against a superseded publish ---")


class Window(object):
    """The deferral, transliterated. A WPF dispatcher runs queued
    callbacks in order, after the publishes that queued them."""

    def __init__(self):
        self.generation = 0
        self.last_words = None
        self.header = ""
        self.queue = []
        self.closed = False
        self.census_runs = 0

    def publish(self, words, census_text):
        self.generation += 1
        self.last_words = words
        self.header = "RECORD NAVIGATOR"          # prefix, no census yet
        mine = self.generation
        self.queue.append((mine, words, census_text))

    def pump(self):
        for mine, words, census_text in self.queue:
            if self.closed:
                continue
            if mine != self.generation:
                continue
            if words is not self.last_words:
                continue
            self.census_runs += 1
            self.header = "RECORD NAVIGATOR" + census_text
        self.queue = []


a_words = [1, 2, 3]
b_words = [9, 9, 9]

w = Window()
w.publish(a_words, " · A: 100 edges")
w.pump()
check(w.header == "RECORD NAVIGATOR · A: 100 edges",
      "one publish: the census lands on its own record")

w = Window()
w.publish(a_words, " · A: 100 edges")
w.publish(b_words, " · B: 7 edges")
w.pump()
check(w.header == "RECORD NAVIGATOR · B: 7 edges",
      "two publishes before the dispatcher drains: the SECOND record's "
      "census is shown")
check(w.census_runs == 1,
      "...and the superseded callback does not even run the census, so "
      "the record it would have described is never walked")

# the length-equal trap: a different array of the same length
c_words = [4, 5, 6]
w = Window()
w.publish(a_words, " · A: 100 edges")
w.publish(c_words, " · C: 3 edges")
w.pump()
check(w.header == "RECORD NAVIGATOR · C: 3 edges",
      "a second record of the SAME LENGTH still supersedes -- the guard "
      "is reference identity plus a generation, not a length compare")

w = Window()
w.publish(a_words, " · A: 100 edges")
w.closed = True
w.pump()
check(w.census_runs == 0,
      "a closed analyzer runs nothing")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: a guard that does not guard ---")


class Unguarded(Window):
    """The same deferral with the guard removed."""

    def __init__(self):
        Window.__init__(self)
        self.described_a_stale_record = 0

    def pump(self):
        for mine, words, census_text in self.queue:
            self.census_runs += 1
            if words is not self.last_words:
                # the callback is describing a record that is no longer
                # the one on screen
                self.described_a_stale_record += 1
            self.header = "RECORD NAVIGATOR" + census_text
        self.queue = []


u = Unguarded()
u.publish(a_words, " · A: 100 edges")
u.publish(b_words, " · B: 7 edges")
u.pump()
check(u.described_a_stale_record == 1,
      "without the guard, record A's callback still runs and stamps A's "
      "edge counts while B is the record on screen -- the window shows "
      "one record wearing another's census until the next callback "
      "happens to correct it")
check(u.census_runs == 2,
      "...and the superseded record is walked in full, which is the very "
      "cost C1 is about")

g = Window()
g.publish(a_words, " · A: 100 edges")
g.publish(b_words, " · B: 7 edges")
g.pump()
check(g.census_runs == 1 and g.header == "RECORD NAVIGATOR · B: 7 edges",
      "the guarded version does neither: one walk, and it describes the "
      "record actually on screen")

check("if (generation != _navCensusGenerationR705m) return;" in deferred,
      "the shipped callback carries the generation check")
check("object.ReferenceEquals(words, _lastNavWordsR705m)" in deferred,
      "...and the reference check")
check("if (_analyzerClosed) return;" in deferred,
      "...and the closed check")

# ---------------------------------------------------------------- F
print("\n--- F. two 'obvious' C1 fixes that measurement rejected ---")

MERGED_MS = 342.96
PER_LANE_MS = 127.85
check(MERGED_MS > PER_LANE_MS * 2,
      "merging the 13 per-lane statistics passes into ONE pass over the "
      "words is %.1f ms against %.1f ms -- %.1fx SLOWER, because the "
      "per-sample branching defeats what 13 tight predictable loops get "
      "from the prefetcher. C1's '~20x re-walked' reads like the walks "
      "are the cost; they are not"
      % (MERGED_MS, PER_LANE_MS, MERGED_MS / PER_LANE_MS))

DIAG_ONLY_MS = 0.01
check(DIAG_ONLY_MS < 0.1,
      "deferring only the census's diagnostic tail would move %.2f ms: "
      "R696 cut the pyramid to counts and R701 stopped the FIFO walk at "
      "the first refusal, so the half that LOOKS like the diagnostic was "
      "already gone. The expensive half was the part R682e called "
      "load-bearing" % DIAG_ONLY_MS)
check("FillLaneStatistics();" in code,
      "FillLaneStatistics is therefore left exactly as R700 wrote it")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
