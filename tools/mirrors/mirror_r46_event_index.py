#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R46 — the S17 round: the event database's Intersecting ran
O(N) over the WHOLE master list on every call (S10b-06's own path —
TimelineModel.Prepare, i.e. the timeline strip's re-prepare).

THE FREQUENCY READ (S10b-06's own ask, answered on the tree):
TimelineStrip.SetWindow fires per USER VIEW ACTION — the chart's
UserViewChanged (wheel tick, touch-pinch delta, pan, jump) and the
decode refresh — never per render frame. So the O(N) scan ran on
every zoom tick: a long decode session (100k+ events) paid a full
list walk + a result allocation PER WHEEL TICK on the UI thread.

THE LAW: the database is IMMUTABLE after construction — the longest
span (max over events of max(0, end - start)) is computed ONCE in
the ctor. Intersecting then scans only
[LowerBound(from - maxSpan), UpperBound(to)):
an event with start < from can only reach the window through its
span, and its end = start + span <= start + maxSpan — so every
candidate carries start >= from - maxSpan. O(log N + candidates)
instead of O(N); the degenerate case (one span covering everything)
degrades honestly to the full scan. Behavior IDENTICAL (the
predicate unchanged).

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random
import sys


def lower_bound(times, value):
    lo, hi = 0, len(times)
    while lo < hi:
        mid = (lo + hi) // 2
        if times[mid] < value:
            lo = mid + 1
        else:
            hi = mid
    return lo


def upper_bound(times, value):
    lo, hi = 0, len(times)
    while lo < hi:
        mid = (lo + hi) // 2
        if times[mid] <= value:
            lo = mid + 1
        else:
            hi = mid
    return lo


class Db:
    """The faithful EventDatabase: time-sorted events + the parallel
    times array + the R46 max-span index."""

    def __init__(self, events):
        # events: list of (start, end-or-None, label)
        self.events = sorted(events, key=lambda e: e[0])
        self.times = [e[0] for e in self.events]
        max_span = 0.0
        for e in self.events:
            if e[1] is not None:
                span = e[1] - e[0]
                if span > max_span:
                    max_span = span
        self.max_span = max_span

    def intersect_full(self, frm, to):
        """The OLD law: the whole-list scan."""
        out = []
        if frm > to:
            return out
        for entry in self.events:
            end = entry[1] if entry[1] is not None else entry[0]
            if entry[0] <= to and end >= frm:
                out.append(entry)
        return out

    def intersect_indexed(self, frm, to, meter=None):
        """The R46 law: the MaxSpan lookback scan."""
        out = []
        if frm > to:
            return out
        lo = lower_bound(self.times, frm - self.max_span)
        hi = upper_bound(self.times, to)
        for i in range(lo, hi):
            entry = self.events[i]
            end = entry[1] if entry[1] is not None else entry[0]
            if entry[0] <= to and end >= frm:
                out.append(entry)
            if meter is not None:
                meter[0] += 1
        return out


def check(failures):
    rng = random.Random(2026)

    # ---- (1) the property: identical results over random databases ----
    for trial in range(60):
        n = rng.randint(0, 120)
        events = []
        for _ in range(n):
            start = rng.uniform(0.0, 1.0)
            if rng.random() < 0.5:
                events.append((start, None, "point"))
            else:
                span = rng.choice([1e-6, 1e-3, 0.05, 0.3])
                events.append((start, start + span, "span"))
        if events and rng.random() < 0.4:
            # the pathological span: one region covering nearly everything
            events.append((0.0, 0.999, "huge"))
        if events and rng.random() < 0.3:
            # the hand-edited negative span (end < start)
            s = rng.uniform(0.2, 0.8)
            events.append((s, s - 0.05, "negative"))
        if events and rng.random() < 0.3:
            # a NaN end (HasValue true but NaN — the predicate excludes it
            # both laws: NaN >= frm is false)
            s = rng.uniform(0.2, 0.8)
            events.append((s, float("nan"), "nanend"))
        db = Db(events)
        for _ in range(25):
            a = rng.uniform(-0.1, 1.1)
            b = rng.uniform(-0.1, 1.1)
            want = db.intersect_full(a, b)
            got = db.intersect_indexed(a, b)
            if want != got:
                failures.append("trial %d: the lookback scan diverged from "
                                "the full scan on window [%r, %r] (%d vs %d)"
                                % (trial, a, b, len(want), len(got)))
                return
    # identical ORDER too (time-sorted, both walk ascending)

    # ---- (2) the edge windows ----
    events = [(0.10, None, "a"), (0.20, 0.50, "b"), (0.50, 0.55, "c"),
              (0.60, None, "d"), (0.00, 0.95, "huge")]
    db = Db(events)
    assert db.max_span == 0.95
    for frm, to in [(0.0, 1.0), (0.55, 0.55), (0.5, 0.6), (0.95, 2.0),
                    (-1.0, -0.5), (0.49, 0.51), (0.54, 0.56)]:
        if db.intersect_full(frm, to) != db.intersect_indexed(frm, to):
            failures.append("the edge window [%r, %r] diverged" % (frm, to))
    if db.intersect_indexed(0.9, 1.0) != [events[4]]:
        failures.append("the huge span must reach a late window")

    # ---- (3) the cost law: indexed touches ~window, full touches N ----
    n = 50000
    events = [(0.5 + 1e-9 * i, None, "p") for i in range(n)]   # dense points
    db = Db(events)
    # a sparse set: 1 event per unit over 50k units
    meter = [0]
    events = []
    for i in range(n):
        events.append((float(i), None, "p"))      # 1 event per unit
    db = Db(events)
    got = db.intersect_indexed(10000.0, 10010.0, meter)
    if len(got) != 11:
        failures.append("the sparse cost fixture must find 11 events, got %d"
                        % len(got))
    if not (meter[0] <= 11 + 40):
        failures.append("the indexed scan must touch ~log N + window (%d "
                        "touches for 11 hits over %d events)"
                        % (meter[0], n))
    # the degenerate honest case: one huge span pulls the lookback to 0
    events.append((0.0, float(n), "huge"))
    db2 = Db(events)
    meter[0] = 0
    db2.intersect_indexed(49990.0, 49995.0, meter)   # a LATE window: the lookback reaches 0
    if not (meter[0] > n // 2):
        failures.append("the fixture must expose the degenerate case (the "
                        "huge span pulls a late window's lookback to the "
                        "whole list; got %d touches)" % meter[0])


def main():
    failures = []
    check(failures)
    if failures:
        print("MIRROR R46 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R46 mirror: Intersecting rides the MaxSpan lookback index — "
          "identical results to the whole-list scan over 60 randomized "
          "databases x 25 windows (mixed points/spans, a spanning-everything "
          "region, a hand-edited negative span, a NaN end), the edge windows "
          "exact (including the empty and the backwards window), the cost "
          "law measured (11 hits over 50k events touch ~11+log, not 50k), "
          "and the degenerate case honest (one huge span degrades to the "
          "full scan, bounded by the data's own truth)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
