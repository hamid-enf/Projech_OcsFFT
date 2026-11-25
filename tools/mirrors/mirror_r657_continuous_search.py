#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r657_continuous_search.py — R657 (R-05): the search that stopped
answering, and the position that slid.

THE ROW
-------
R-05 listed three things still missing: continuous search, offload, and
qualified equality against raw data. R656 closed the last two by executing
the firmware against the host law. This mirror is the first one: a search
that keeps answering while the capture keeps running.

THE DEFECT
----------
FindPattern() computed `_patternMatches = ProtocolMatcher.Find(_events, p)`
ONCE, against whatever the event database held at that instant. Every
rebuild of that database then ran, from R118:

    _patternMatches.Clear();   // a new decode invalidates the old matches
    _patternMatchIndex = -1;
    SearchStatus.Text = "";

That is correct about invalidation and wrong about what to do next. The
rebuild happens inside RunDecodersCore, which a LIVE capture runs on every
pass. So the user types a pattern, reads "3/17", and a fraction of a second
later the result is gone and the status line is empty - while the pattern
still sits in the box, so the feature looks armed. The only way to see an
answer is to press Find again, and the answer dies again immediately.

A second defect sat behind the first, and only becomes reachable once the
search survives a rebuild: the user's position was an INDEX into a list
that gets rebuilt under it. A live ring discards its oldest samples, so
match #4 of 17 is not match #4 of 19 one pass later. Keeping the index
walks the user quietly down the record. Measured below: C2.

A third was always reachable and always wrong. JumpToNextPatternMatch
scanned _visibleRows for the row that starts the match, and when it did not
find one it simply fell out of the loop and printed the position anyway,
leaving the PREVIOUS selection highlighted under a confident
"4/17 @ 0.012345 s". _visibleRows is whatever survives the decode-table
filter box and stops at a 5000-row display cap, so this is not exotic: any
typed filter, or any long capture, points the user at the wrong row.

THE CURE
--------
  * the armed text is remembered (only after it has parsed AND run, so text
    that was never searched does not start answering on its own);
  * the rebuild re-runs it instead of wiping it;
  * the position is a POSITION IN THE RECORD (seconds), re-acquired after
    each rebuild - and when retention has passed it, the status says
    MATCH LOST rather than landing on a neighbour under the old number.
    This is the same shape as R655's page anchor, deliberately;
  * a match with no row on screen says so.

Everything below is measured against a model of the shipped semantics; the
model is proved against a control (C0) before it is allowed to judge.
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LA = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                  "LogicAnalyzerWindow.xaml.cs")

NAN = float("nan")


class Battery(object):
    def __init__(self):
        self.passed = 0
        self.failed = 0

    def check(self, ok, name, detail=""):
        if ok:
            self.passed += 1
            print("   [ok ] %s%s" % (name, ("  -- " + detail) if detail else ""))
        else:
            self.failed += 1
            print("   [RED] %s%s" % (name, ("  -- " + detail) if detail else ""))


# ----------------------------------------------------------------------
# The model: a live record whose ring keeps the newest RETAIN matches.
# ----------------------------------------------------------------------
STEP = 0.010          # one match every 10 ms
RETAIN = 10           # the ring holds ten of them


def matches_after(passes):
    """The match times visible after `passes` live rebuilds. Each pass adds
    one at the end and retention drops one from the front."""
    first = 1 + passes
    return [round(STEP * i, 12) for i in range(first, first + RETAIN)]


def index_of(times, seconds):
    for i, t in enumerate(times):
        if abs(t - seconds) < 1e-12:
            return i
    return -1


class OldSearch(object):
    """One-shot: a rebuild wipes the result and the status line."""

    def __init__(self):
        self.matches = []
        self.index = -1
        self.status = ""

    def find(self, times):
        self.matches = list(times)
        self.index = 0 if times else -1
        self.status = self._say()

    def rebuild(self, times):
        self.matches = []
        self.index = -1
        self.status = ""          # the search stops answering

    def _say(self):
        if not self.matches:
            return "0 matches"
        return "%d/%d @ %.6f s" % (self.index + 1, len(self.matches),
                                   self.matches[self.index])


class IndexKeeping(object):
    """The tempting half-fix: re-run, but keep the INDEX."""

    def __init__(self):
        self.matches = []
        self.index = -1

    def find(self, times):
        self.matches = list(times)
        self.index = 0 if times else -1

    def rebuild(self, times):
        self.matches = list(times)
        if self.index >= len(self.matches):
            self.index = len(self.matches) - 1

    def where(self):
        return self.matches[self.index] if 0 <= self.index < len(self.matches) else None


class NewSearch(object):
    """R657: re-run, and re-acquire the user's position in SECONDS."""

    def __init__(self):
        self.matches = []
        self.index = -1
        self.anchor = NAN
        self.armed = ""
        self.status = ""

    def find(self, times, text="55"):
        self.armed = text
        self.matches = list(times)
        self.index = -1
        self.anchor = NAN
        if not times:
            self.status = "0 matches"
            return
        self.index = 0
        self.anchor = self.matches[0]
        self.status = self._say(self.index)

    def next(self):
        if not self.matches:
            return
        self.index = (self.index + 1) % len(self.matches)
        self.anchor = self.matches[self.index]
        self.status = self._say(self.index)

    def rebuild(self, times):
        # Order matters and mirrors the shipped method: the old result is
        # dropped FIRST, so a disarmed search cannot leave matches behind.
        anchor = self.anchor
        self.matches = []
        self.index = -1
        if not self.armed:
            self.anchor = NAN
            self.status = ""
            return
        self.matches = list(times)
        if not self.matches:
            self.anchor = NAN
            self.status = "0 matches"
            return
        if anchor != anchor:                       # NaN: parked on nothing
            self.status = "%d matches" % len(self.matches)
            return
        found = index_of(self.matches, anchor)
        if found < 0:
            self.anchor = NAN
            self.status = "MATCH LOST \u00b7 %d matches \u00b7 Find again" % len(self.matches)
            return
        self.index = found
        self.anchor = self.matches[found]
        self.status = self._say(found)

    def _say(self, i):
        return "%d/%d @ %.6f s" % (i + 1, len(self.matches), self.matches[i])


def main():
    b = Battery()
    print("=" * 70)
    print("mirror_r657_continuous_search -- R-05: the search that kept running")
    print("=" * 70)

    start = matches_after(0)

    # ---- C0: the model is proved before it judges anything -------------
    n = NewSearch()
    n.find(start)
    b.check(n.status == "1/10 @ 0.010000 s",
            "C0 control: a fresh search reports the first of ten matches",
            n.status)
    n.next(); n.next()
    b.check(n.status == "3/10 @ 0.030000 s" and abs(n.anchor - 0.030) < 1e-12,
            "C0 control: stepping twice lands on the third and anchors it",
            n.status)
    b.check(index_of(matches_after(3), 0.030) == -1
            and index_of(matches_after(2), 0.030) == 0,
            "C0 control: retention passes the 0.030 s match exactly at pass 3")

    # ---- C1: the defect -- one rebuild and the search stops answering --
    o = OldSearch()
    o.find(start)
    armed_before = o.status
    o.rebuild(matches_after(1))
    b.check(armed_before == "1/10 @ 0.010000 s" and o.status == ""
            and o.matches == [],
            "C1 the defect: ONE live rebuild empties the result and blanks the "
            "status, while the pattern stays in the box looking armed",
            "before=%r after=%r" % (armed_before, o.status))

    passes = 0
    o.find(start)
    for k in range(1, 9):
        o.rebuild(matches_after(k))
        if o.status == "":
            passes += 1
    b.check(passes == 8,
            "C1 and it is not a one-off: the result is destroyed on every "
            "pass, so a live capture can never hold an answer",
            "%d of 8 rebuilds erased it" % passes)

    # ---- C2: keeping the INDEX slides the user down the record ---------
    keep = IndexKeeping()
    keep.find(start)
    keep.index = 2                       # parked on 0.030 s
    parked = keep.where()
    for k in range(1, 9):
        keep.rebuild(matches_after(k))
    slid = keep.where()
    drift_s = slid - parked
    drift_n = int(round(drift_s / STEP))
    b.check(abs(parked - 0.030) < 1e-12 and abs(drift_s - 0.080) < 1e-12,
            "C2 the half-fix is not a fix: re-running while KEEPING the index "
            "walks the user down the record with no indication",
            "parked %.3f s -> reads %.3f s after 8 passes = %.3f s, %d matches away"
            % (parked, slid, drift_s, drift_n))

    # ---- C3: the anchor re-acquires the SAME event ---------------------
    n = NewSearch()
    n.find(start)
    n.next(); n.next()                   # park on 0.030 s
    held = []
    for k in (1, 2):
        n.rebuild(matches_after(k))
        held.append(abs(n.anchor - 0.030) < 1e-12)
    b.check(all(held) and n.status == "1/10 @ 0.030000 s",
            "C3 the cure: across rebuilds the user stays on the SAME event, "
            "and its ordinal changes honestly as the ring moves under it",
            "status now %r" % n.status)

    # ---- C4: when retention passes it, say so --------------------------
    n.rebuild(matches_after(3))
    b.check(n.status.startswith("MATCH LOST") and n.index == -1
            and n.anchor != n.anchor,
            "C4 when retention passes the anchored match it is REPORTED, not "
            "silently replaced by a neighbour under the old number",
            n.status)
    b.check("10 matches" in n.status,
            "C4 and the new count is still published, so the search is lost "
            "but not dead")

    # ---- C5: continuous -- new matches are counted as they arrive ------
    n = NewSearch()
    n.find(matches_after(0))
    counts = []
    for k in range(1, 5):
        n.rebuild(matches_after(k))
        counts.append(len(n.matches))
    b.check(counts == [10, 10, 10, 10] and n.matches[-1] > start[-1],
            "C5 the search is continuous: every rebuild re-runs it against "
            "the events that exist now, including ones decoded after the "
            "user typed the pattern",
            "newest match %.3f s vs %.3f s when the search was typed"
            % (n.matches[-1], start[-1]))

    # ---- C6: armed only after a real search ----------------------------
    idle = NewSearch()
    idle.rebuild(matches_after(1))
    b.check(idle.status == "" and idle.matches == [],
            "C6 text that was never searched does not start answering on its "
            "own -- the re-run is armed by a search, not by the box")

    # ---- C7: a match with no row on screen ------------------------------
    # _visibleRows is the filtered, 5000-capped table. The old loop fell
    # through and printed the position anyway.
    def old_report(visible, match_t, previously_selected):
        sel = previously_selected
        for i, t in enumerate(visible):
            if abs(t - match_t) < 1e-12:
                sel = i
                break
        return sel, "1/10 @ %.6f s" % match_t

    def new_report(visible, match_t, previously_selected):
        sel, on = previously_selected, False
        for i, t in enumerate(visible):
            if abs(t - match_t) < 1e-12:
                sel, on = i, True
                break
        return sel, ("1/10 @ %.6f s" % match_t) + (
            "" if on else " \u00b7 (no row on screen \u2014 clear the table filter)")

    filtered = [t for t in start if t >= 0.060]        # a typed filter
    sel_old, say_old = old_report(filtered, 0.030, 4)
    sel_new, say_new = new_report(filtered, 0.030, 4)
    b.check(sel_old == 4 and "no row" not in say_old,
            "C7 the defect: with the match filtered out of the table, the old "
            "code left row 4 highlighted and printed a confident position "
            "next to it", "%r while row %d stayed selected" % (say_old, sel_old))
    b.check(sel_new == 4 and "no row on screen" in say_new,
            "C7 the cure: the match and its time are still reported -- what "
            "is withdrawn is the claim that the highlighted row is the one",
            say_new)
    b.check(new_report(start, 0.030, 4)[1] == "1/10 @ 0.030000 s",
            "C7 control: when the row IS on screen the note does not appear, "
            "so it cannot become wallpaper")

    # ---- C8: the shipped source says all of this ------------------------
    src = io.open(LA, encoding="utf-8-sig").read()
    b.check("_patternAnchorSeconds" in src and "_patternLiveText" in src,
            "C8 the anchor and the armed text are fields in the shipped view")
    b.check("ReapplyPatternSearch()" in src
            and src.count("ReapplyPatternSearch") >= 2,
            "C8 the rebuild re-runs the search through one named method")
    b.check(re.search(r"_patternMatches\.Clear\(\);\s*// R118", src) is None,
            "C8 the R118 wipe is gone from the rebuild path")
    rebuild = src.index("private void RebuildTimeline")
    tail = src[rebuild:rebuild + 2000]
    b.check("ReapplyPatternSearch();" in tail,
            "C8 and it is RebuildTimeline that calls it, so every decode pass "
            "-- including every live one -- refreshes the answer")
    b.check("MATCH LOST" in src,
            "C8 a lost anchor is named in the UI, not inferred by the user")
    b.check("no row on screen" in src,
            "C8 a match with no visible row says so")
    b.check("TryParseSearchPattern" in src
            and src.count("TryParseSearchPattern(") >= 3,
            "C8 one parser serves the manual search and the re-run, so a "
            "second copy cannot disagree about what the user typed")
    b.check("private void ClearPatternSearch()" in src
            and "_patternLiveText = string.Empty;" in src,
            "C8 a dead or emptied search is disarmed, so it cannot keep "
            "re-running")
    jump = src.index("private void ReportPatternMatch")
    body = src[jump:jump + 2200]
    b.check("_patternAnchorSeconds = match.StartSeconds;" in body,
            "C8 the anchor is set where the user actually lands, so it can "
            "never disagree with the reported position")
    b.check("bool onScreen" in body,
            "C8 and the report knows whether it found a row")

    print()
    print("mirror_r657_continuous_search: %d/%d"
          % (b.passed, b.passed + b.failed))
    return 1 if b.failed else 0


if __name__ == "__main__":
    sys.exit(main())
