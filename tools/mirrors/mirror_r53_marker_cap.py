#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R53 — the S9-05 round: THE CHART OWNS THE MARKER CAP.

The report's own words: SetPointMarkers is degree-2 — the lane
allocation is a nested O(count^2 * lanes) loop and every marker adds
TWO SciChart annotations; tens of thousands of annotations slow
SciChart and freeze the UI. The caller caps were checked on the tree:
the mask path caps at 8, the peak paths at 8 — but the SEARCH path
hands the fires of a WHOLE deep window (a chatter capture produces
thousands; a 1M-sample noise window tens of thousands). THE FIX (the
report's own): a cap of 200 IN THE CHART ITSELF + an honest "+N more".

THE LAW (R53): SetPointMarkers places AT MOST MaxPointMarkers = 200
markers — the FIRST ones (time order preserved) — plus ONE "+N more"
chip in the SAME family group when input exceeded the cap. At or below
the cap the behavior is BIT-IDENTICAL to the old law (every marker, no
more-chip). The cap bounds BOTH costs regardless of N: the lane loop's
comparison count (<= 200^2 * lanes) and the annotation count
(<= 2*200 + 1 = 401) — the freeze is structurally gone.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math

MAX_POINT_MARKERS = 200


class ChartReplica:
    """The faithful SetPointMarkers flow: the capped lane assignment +
    the annotation bookkeeping (the family group), with counters."""

    def __init__(self, surface_width=800.0, surface_height=400.0):
        self.width = surface_width
        self.height = surface_height
        self.annotations = []          # (kind, x1, y1, text)
        self.family = []               # indices into annotations (the group)
        self.lane_comparisons = 0

    def set_point_markers(self, times, labels, r53_law=True):
        self.annotations = []
        self.family = []
        self.lane_comparisons = 0
        if times is None or labels is None:
            raise ValueError("times")
        if len(times) != len(labels):
            raise ValueError("times/labels must have equal length.")
        # the R53 cap
        if r53_law:
            hidden = max(0, len(times) - MAX_POINT_MARKERS)
            count = min(len(times), MAX_POINT_MARKERS)
        else:
            hidden = 0
            count = len(times)
        # the R282k lane law (unchanged) on the CAPPED set
        x_min = min(times[:count]) if count else 0.0
        x_max = max(times[:count]) if count else 1.0
        if not (x_max > x_min):
            x_min, x_max = x_min - 0.5, x_max + 0.5
        span_inv = 1.0 / (x_max - x_min)
        px_per_char = 6.6
        chip_px = 19.0
        lane_pitch = chip_px / self.height
        top_margin = 0.02
        max_lane = max(0, int(math.floor((0.45 - top_margin) / lane_pitch)))
        left = [0.0] * count
        right = [0.0] * count
        lane = [0] * count
        for i in range(count):
            rel_x = (times[i] - x_min) * span_inv
            half = ((len(labels[i] or "") * px_per_char + 12.0)
                    / (2.0 * self.width))
            left[i] = rel_x - half
            right[i] = rel_x + half
        for i in range(count):
            chosen = -1
            for l in range(max_lane + 1):
                if chosen >= 0:
                    break
                free = True
                for j in range(i):
                    self.lane_comparisons += 1
                    if lane[j] == l and left[i] < right[j] and left[j] < right[i]:
                        free = False
                        break
                if free:
                    chosen = l
            if chosen < 0:
                occupancy = float("inf")
                for l in range(max_lane + 1):
                    crowd = 0
                    for j in range(i):
                        self.lane_comparisons += 1
                        if lane[j] == l and left[i] < right[j] and left[j] < right[i]:
                            crowd += 1
                    if crowd < occupancy:
                        occupancy = crowd
                        chosen = l
            lane[i] = chosen
        for i in range(count):
            self.annotations.append(("line", times[i], None, None))
            self.family.append(len(self.annotations) - 1)
            self.annotations.append(("chip", times[i],
                                     top_margin + lane[i] * lane_pitch,
                                     labels[i] or ""))
            self.family.append(len(self.annotations) - 1)
        if hidden > 0:
            self.annotations.append(("more", 0.99, 0.02,
                                     "+%d more markers not shown" % hidden))
            self.family.append(len(self.annotations) - 1)
        return hidden


# ------------------------------------------------------------- the checks
def main():
    failures = []

    # ---- (1) THE CAP: 5000 clustered fires -> exactly 200 placed, ONE
    # more-chip naming the hidden 4800; the shown are the FIRST 200.
    times = [0.001 * k for k in range(5000)]
    labels = ["m%d" % k for k in range(5000)]
    chart = ChartReplica()
    hidden = chart.set_point_markers(times, labels)
    placed = [a for a in chart.annotations if a[0] == "line"]
    chips = [a for a in chart.annotations if a[0] == "chip"]
    more = [a for a in chart.annotations if a[0] == "more"]
    if hidden != 4800 or len(placed) != 200 or len(chips) != 200 or len(more) != 1:
        failures.append("cap 5000 inputs must place exactly 200 markers + "
                        "ONE more-chip (hidden %d, placed %d, chips %d, "
                        "more %d)" % (hidden, len(placed), len(chips), len(more)))
    if more and more[0][3] != "+4800 more markers not shown":
        failures.append("cap the more-chip must name the hidden count "
                        "(got %r)" % more[0][3])
    if [a[1] for a in placed] != times[:200]:
        failures.append("cap the shown markers must be the FIRST 200 "
                        "(time order preserved)")
    if [a[3] for a in chips] != labels[:200]:
        failures.append("cap the shown labels must be the FIRST 200")
    print("    the cap: 5000 -> 200 markers + '+4800 more markers not shown'")

    # ---- (2) BELOW/AT THE CAP: BIT-IDENTICAL with the old law — every
    # marker placed, NO more-chip; the annotation stream equals the old
    # law's exactly (same lanes, same order).
    for n in (0, 1, 7, 199, 200):
        t2 = [0.0007 * k + 0.0001 * (k % 13) for k in range(n)]
        l2 = ["x%d" % (k % 97) for k in range(n)]
        new_chart = ChartReplica()
        old_chart = ChartReplica()
        new_chart.set_point_markers(t2, l2, r53_law=True)
        old_chart.set_point_markers(t2, l2, r53_law=False)
        if new_chart.annotations != old_chart.annotations:
            failures.append("identity at n=%d the capped law must be "
                            "BIT-IDENTICAL below the cap" % n)
        if any(a[0] == "more" for a in new_chart.annotations):
            failures.append("identity at n=%d no more-chip may appear at "
                            "or below the cap" % n)
    # exactly 201: 200 + "+1 more"
    t3 = [0.001 * k for k in range(201)]
    chart3 = ChartReplica()
    h3 = chart3.set_point_markers(t3, ["m"] * 201)
    more3 = [a for a in chart3.annotations if a[0] == "more"]
    if h3 != 1 or len(more3) != 1 or more3[0][3] != "+1 more markers not shown":
        failures.append("identity 201 inputs must cap at 200 with '+1 more' "
                        "(hidden %d, %r)" % (h3, more3[0][3] if more3 else None))
    print("    identity: 0/1/7/199/200 bit-identical; 201 -> '+1 more'")

    # ---- (3) THE COST BOUNDS: at N=5000 the lane loop does the SAME
    # work as N=200 (the comparisons are capped, not scaled); the
    # annotation count never exceeds 401 for ANY N. The OLD law at 5000
    # does ~millions of comparisons (the freeze witness).
    # the SAME first-200 content at three different total Ns (the
    # comparisons depend on the CAPPED set's content, never on N)
    def mk(n):
        return ([0.001 * k for k in range(n)], ["m%d" % k for k in range(n)])
    chart200 = ChartReplica()
    chart200.set_point_markers(*mk(200))
    chart5000 = ChartReplica()
    chart5000.set_point_markers(*mk(5000))
    chart10000 = ChartReplica()
    chart10000.set_point_markers(*mk(10000))
    old5000 = ChartReplica()
    old5000.set_point_markers(times, labels, r53_law=False)
    if chart5000.lane_comparisons != chart200.lane_comparisons:
        failures.append("cost the capped lane loop at N=5000 must do the "
                        "N=200 work (%d), got %d"
                        % (chart200.lane_comparisons, chart5000.lane_comparisons))
    if chart10000.lane_comparisons != chart5000.lane_comparisons:
        failures.append("cost the capped lane loop must be N-INDEPENDENT "
                        "past the cap (5000: %d vs 10000: %d)"
                        % (chart5000.lane_comparisons, chart10000.lane_comparisons))
    if len(chart10000.annotations) > 2 * MAX_POINT_MARKERS + 1:
        failures.append("cost the annotation count must never exceed 401 "
                        "(got %d at N=10000)" % len(chart10000.annotations))
    if old5000.lane_comparisons <= chart5000.lane_comparisons:
        failures.append("cost the OLD law at N=5000 must do MORE work than "
                        "the capped law (the freeze witness: %d vs %d)"
                        % (old5000.lane_comparisons, chart5000.lane_comparisons))
    print("    cost: lane loop %d (N=200) == %d (N=5000) == %d (N=10000); "
          "the old law at N=5000 did %d comparisons; annotations <= 401"
          % (chart200.lane_comparisons, chart5000.lane_comparisons,
             chart10000.lane_comparisons, old5000.lane_comparisons))

    # ---- (4) THE FAMILY GROUP: the more-chip belongs to the point-marker
    # family — ClearPointMarkers removes it with the rest, and it is the
    # LAST family entry (the group bookkeeping stays contiguous).
    fam_ids = set(chart5000.family)
    more_idx = next(i for i, a in enumerate(chart5000.annotations)
                    if a[0] == "more")
    if more_idx not in fam_ids:
        failures.append("family the more-chip must live in the point-marker "
                        "family group (cleared with the rest)")
    if chart5000.family[-1] != more_idx:
        failures.append("family the more-chip must be the family's LAST "
                        "entry (the bookkeeping stays contiguous)")
    # every family member is a real annotation index
    if not all(0 <= i < len(chart5000.annotations) for i in chart5000.family):
        failures.append("family the group's indices must be real")

    # ---- (5) THE CALLER MAP (checked on the tree): the search path is
    # uncapped (thousands on a chatter window), the mask path caps at 8,
    # the FFT peak paths ride MaxPeaks — the cap in the CHART covers
    # every consumer once, forever. Pinned as the law's motivation.
    print("    callers: search=uncapped (the disease), mask=8, peaks=8 "
          "-> the chart's own cap covers all")

    if failures:
        print("R53 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R53 mirror: THE CHART OWNS THE MARKER CAP — SetPointMarkers "
          "places at most 200 markers (the FIRST ones, time order "
          "preserved) plus ONE honest '+N more' chip in the same family "
          "group: 5000 clustered fires -> 200 markers + '+4800 more "
          "markers not shown'; at or below the cap the law is "
          "BIT-IDENTICAL (0/1/7/199/200 verified, 201 -> '+1 more'); the "
          "lane loop's work is N-INDEPENDENT past the cap (the same %d "
          "comparisons at N=200/5000/10000 where the old law did %d at "
          "N=5000 — the freeze witness) and the annotation count never "
          "exceeds 401 — the degree-2 item is structurally dead"
          % (chart5000.lane_comparisons, old5000.lane_comparisons))
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
