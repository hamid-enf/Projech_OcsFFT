# -*- coding: utf-8 -*-
"""
ENF OcsFFT - mirror R603: the deep-decode window planner.

THE BUG THIS ENGINE EXISTS FOR
------------------------------
LogicAnalyzerWindow.RunDecodersCore() decodes

  * in Live: `_liveRecord.LatestContiguousWithGapContext(LiveDecodeMaxSamples)`
    with `LiveDecodeMaxSamples = 250000` - the newest 250k samples and
    NOTHING else, no matter how deep the retention record is (the record
    budget goes to 100 GB).  At 1 MS/s that is 0.25 s of decode out of
    minutes of captured traffic: "above 1 Msample the decode stops working".

  * when frozen: the WHOLE capture in one synchronous pass on the UI
    thread, unbounded, with no progress and no cancel.

Both are the same missing idea: a RECORD IS NOT A WINDOW.  A deep record
has to be decoded as a SEQUENCE of bounded windows that

  1. together cover every sample exactly once (no hole, no double row),
  2. overlap enough that a protocol frame sitting on a window boundary is
     still decoded whole by exactly one window,
  3. never splice two hardware bursts across a seam,
  4. stay inside a per-window sample budget so the UI never blocks,
  5. say out loud which part of the record the plan actually covers.

This mirror is the independent model of that planner.  It is written
FIRST, its goldens are derived from the arithmetic here, and the C#
(Core/Signals/DeepDecodePlanner.cs) is then made to match it.

THE PLAN SHAPE
--------------
Each window is four numbers:

    Start <= OwnedStart < OwnedEnd <= End

  [Start, End)             - the samples handed to the decoder
  [OwnedStart, OwnedEnd)   - the samples whose ROWS this window keeps

  leadIn  = OwnedStart - Start   lets a decoder re-synchronise before it
                                 reaches the samples it is responsible for
  leadOut = End - OwnedEnd       lets a frame that STARTS inside the owned
                                 range finish inside the same window

Owned ranges tile the record exactly, so the union of the kept rows is
the same set a single infinite-memory decode would have produced, for
every frame no longer than (guard + 1) samples.

Nothing here is WPF, nothing here is C#-specific: it is the arithmetic.
"""

import sys

FAILURES = []
CHECKS = [0]


def check(ok, name, detail=""):
    CHECKS[0] += 1
    if not ok:
        FAILURES.append(name + ((" - " + detail) if detail else ""))


# ---------------------------------------------------------------------------
# scopes
# ---------------------------------------------------------------------------
SCOPE_WHOLE = 0      # the whole record, oldest first
SCOPE_NEWEST = 1     # the newest windows (the old 250k behaviour, now named)
SCOPE_AROUND = 2     # a run of windows centred on a focus sample


class Window(object):
    __slots__ = ("start", "end", "owned_start", "owned_end", "index")

    def __init__(self, start, end, owned_start, owned_end, index):
        self.start = start
        self.end = end
        self.owned_start = owned_start
        self.owned_end = owned_end
        self.index = index

    @property
    def length(self):
        return self.end - self.start

    @property
    def lead_in(self):
        return self.owned_start - self.start

    @property
    def lead_out(self):
        return self.end - self.owned_end

    def owns(self, sample):
        return self.owned_start <= sample < self.owned_end

    def __repr__(self):
        return "W(%d,%d|%d,%d)" % (self.start, self.end,
                                   self.owned_start, self.owned_end)


class Plan(object):
    def __init__(self):
        self.windows = []
        self.total_windows = 0      # before the budget cap
        self.complete = False
        self.covered_start = 0
        self.covered_end = 0
        self.stride = 0
        self.guard = 0
        self.max_window = 0
        self.absolute_base = 0

    @property
    def count(self):
        return len(self.windows)

    @property
    def sample_work(self):
        return sum(w.length for w in self.windows)


def clamp_guard(max_window, guard):
    """A guard wider than half the budget would leave no room to advance.
    The planner never silently keeps a guard it cannot honour."""
    if max_window < 1:
        max_window = 1
    if guard < 0:
        guard = 0
    limit = (max_window - 1) // 2
    if guard > limit:
        guard = limit
    return guard


def normalise_seams(total, seams):
    """Seams are sample indices strictly inside (0, total): the first
    sample of a new hardware burst.  Out-of-range values are ignored,
    duplicates collapse, the result is sorted ascending."""
    out = []
    if seams:
        seen = set()
        for s in seams:
            if s <= 0 or s >= total:
                continue
            if s in seen:
                continue
            seen.add(s)
            out.append(s)
        out.sort()
    return out


def plan_windows(total, max_window, guard, seams):
    """Every window of the record, before any scope/budget selection."""
    windows = []
    if total <= 0:
        return windows, 0
    max_window = int(max_window)
    if max_window < 1:
        max_window = 1
    guard = clamp_guard(max_window, guard)
    stride = max_window - 2 * guard
    if stride < 1:
        stride = 1
    bounds = [0] + normalise_seams(total, seams) + [total]
    idx = 0
    for b in range(len(bounds) - 1):
        seg_start = bounds[b]
        seg_end = bounds[b + 1]
        owned_start = seg_start
        while owned_start < seg_end:
            owned_end = min(seg_end, owned_start + stride)
            start = max(seg_start, owned_start - guard)
            end = min(seg_end, owned_end + guard)
            windows.append(Window(start, end, owned_start, owned_end, idx))
            idx += 1
            owned_start = owned_end
    return windows, stride


def select(windows, scope, max_windows, focus_sample):
    """The contiguous run of windows the budget allows."""
    n = len(windows)
    if n == 0:
        return 0, 0
    if max_windows < 1:
        max_windows = 1
    take = min(n, max_windows)
    if scope == SCOPE_NEWEST:
        first = n - take
    elif scope == SCOPE_AROUND:
        focus_idx = 0
        for w in windows:
            if w.owns(focus_sample):
                focus_idx = w.index
                break
        else:
            if focus_sample >= windows[-1].owned_end:
                focus_idx = n - 1
            else:
                focus_idx = 0
        first = focus_idx - (take - 1) // 2
        if first < 0:
            first = 0
        if first > n - take:
            first = n - take
    else:
        first = 0
    return first, take


def build_plan(total, max_window, guard, seams=None,
               scope=SCOPE_WHOLE, max_windows=1 << 30,
               focus_sample=0, absolute_base=0):
    plan = Plan()
    plan.max_window = max(1, int(max_window))
    plan.guard = clamp_guard(plan.max_window, guard)
    plan.absolute_base = absolute_base
    all_windows, stride = plan_windows(total, max_window, guard, seams)
    plan.stride = stride
    plan.total_windows = len(all_windows)
    if not all_windows:
        plan.complete = (total <= 0)
        return plan
    first, take = select(all_windows, scope, max_windows, focus_sample)
    chosen = all_windows[first:first + take]
    # the public indices are re-numbered 0..take-1 but the owned tiling of
    # the SELECTED run is still exact and contiguous
    plan.windows = [Window(w.start, w.end, w.owned_start, w.owned_end, i)
                    for i, w in enumerate(chosen)]
    plan.complete = (take == len(all_windows))
    plan.covered_start = chosen[0].owned_start
    plan.covered_end = chosen[-1].owned_end
    return plan


def absolute_start(plan, w):
    return plan.absolute_base + w.start


# ---------------------------------------------------------------------------
# A brute reference: the set of frame start samples a single infinite
# decode would report, and the set the planner's ownership rule keeps.
# ---------------------------------------------------------------------------
def brute_rows(total, seams, frame_len, first_start):
    """Frames of fixed length laid end to end from `first_start`, restarting
    at every seam (a real decoder re-synchronises after a burst gap)."""
    bounds = [0] + normalise_seams(total, seams) + [total]
    rows = []
    for b in range(len(bounds) - 1):
        a = bounds[b]
        e = bounds[b + 1]
        s = a + (first_start if b == 0 else 0)
        while s + frame_len <= e:
            rows.append(s)
            s += frame_len
    return rows


def planned_rows(plan, total, seams, frame_len, first_start):
    """What the planner actually keeps: decode each window in isolation,
    then keep a row only when its owning window owns the start sample."""
    kept = []
    truth = set(brute_rows(total, seams, frame_len, first_start))
    for w in plan.windows:
        for s in sorted(truth):
            if s < w.start or s + frame_len > w.end:
                continue           # this window could not decode it whole
            if w.owns(s):
                kept.append(s)
    return kept


# ===========================================================================
# THE LAWS
# ===========================================================================

def law_tiling():
    """L1 - the owned ranges tile [0,total) exactly: in order, no gap, no
    overlap, first starts at 0, last ends at total."""
    seen_multi = 0
    for total, mw, g, seams in [
            (1, 8, 2, None), (7, 8, 2, None), (8, 8, 2, None),
            (9, 8, 2, None), (1000, 64, 7, None), (1000, 64, 7, [313]),
            (1000, 64, 7, [1, 999]), (250001, 4096, 128, None),
            (1 << 21, 1 << 16, 1024, [1000, 500000, 2000000])]:
        ws, _ = plan_windows(total, mw, g, seams)
        check(len(ws) >= 1, "L1 non-empty", "%d" % total)
        if len(ws) > 1:
            seen_multi += 1
        check(ws[0].owned_start == 0, "L1 first owns 0", repr(ws[0]))
        check(ws[-1].owned_end == total, "L1 last owns total", repr(ws[-1]))
        for i in range(len(ws) - 1):
            check(ws[i].owned_end == ws[i + 1].owned_start,
                  "L1 contiguous ownership",
                  "%r -> %r" % (ws[i], ws[i + 1]))
        for w in ws:
            check(w.owned_start < w.owned_end, "L1 owned non-empty", repr(w))
    check(seen_multi >= 7, "L1 anti-vacuity: multi-window cases exercised",
          "saw %d" % seen_multi)


def law_window_contains_owned():
    """L2 - Start <= OwnedStart < OwnedEnd <= End, always."""
    strict_in = 0
    strict_out = 0
    for total, mw, g, seams in [
            (1000, 64, 7, None), (1000, 64, 0, None),
            (1000, 64, 31, None), (999, 100, 10, [250, 500, 750])]:
        ws, _ = plan_windows(total, mw, g, seams)
        for w in ws:
            check(w.start <= w.owned_start, "L2 start<=owned", repr(w))
            check(w.owned_start < w.owned_end, "L2 owned order", repr(w))
            check(w.owned_end <= w.end, "L2 owned<=end", repr(w))
            if w.lead_in > 0:
                strict_in += 1
            if w.lead_out > 0:
                strict_out += 1
    check(strict_in > 0, "L2 anti-vacuity: some windows have lead-in",
          "%d" % strict_in)
    check(strict_out > 0, "L2 anti-vacuity: some windows have lead-out",
          "%d" % strict_out)


def law_budget_never_exceeded():
    """L3 - no window is longer than the sample budget. This is the law
    that makes the UI bounded."""
    touched_cap = 0
    for total, mw, g in [(1000, 64, 7), (1000, 64, 0), (5, 64, 7),
                         (1 << 20, 1 << 14, 512), (1 << 14, 3, 5)]:
        ws, _ = plan_windows(total, mw, g, None)
        for w in ws:
            check(w.length <= max(1, mw), "L3 window <= budget",
                  "%r mw=%d" % (w, mw))
            if w.length == max(1, mw):
                touched_cap += 1
    check(touched_cap > 0, "L3 anti-vacuity: the cap is actually reached",
          "%d windows sit exactly on the budget" % touched_cap)


def law_guard_exact():
    """L4 - the guard is taken in full whenever the segment allows it, and
    is never invented beyond the segment edge."""
    full_in = 0
    clipped_in = 0
    for total, mw, g, seams in [(1000, 64, 7, None),
                                (1000, 64, 7, [200, 640])]:
        ws, _ = plan_windows(total, mw, g, seams)
        bounds = [0] + normalise_seams(total, seams) + [total]
        for w in ws:
            seg_start = max(b for b in bounds if b <= w.owned_start)
            seg_end = min(b for b in bounds if b > w.owned_start)
            want = clamp_guard(mw, g)
            check(w.lead_in == min(want, w.owned_start - seg_start),
                  "L4 lead-in exact", repr(w))
            check(w.lead_out == min(want, seg_end - w.owned_end),
                  "L4 lead-out exact", repr(w))
            if w.lead_in == want and want > 0:
                full_in += 1
            if w.lead_in < want:
                clipped_in += 1
    check(full_in > 0, "L4 anti-vacuity: full guards occur", "%d" % full_in)
    check(clipped_in > 0, "L4 anti-vacuity: clipped guards occur",
          "%d" % clipped_in)


def law_no_window_crosses_a_seam():
    """L5 - a burst seam is a hard wall. No window may contain samples from
    two bursts: splicing them would invent an edge that never happened."""
    crossings = 0
    walls_hit = 0
    for total, mw, g, seams in [
            (1000, 64, 7, [313]), (1000, 64, 7, [1, 2, 999]),
            (1000, 1000, 100, [500]), (1 << 20, 1 << 15, 777,
                                       [5, 40000, 40001, 900000])]:
        ws, _ = plan_windows(total, mw, g, seams)
        norm = normalise_seams(total, seams)
        for s in norm:
            for w in ws:
                if w.start < s < w.end:
                    crossings += 1
            # and the tiling must put a window boundary exactly on the seam
            on_wall = [w for w in ws if w.owned_start == s]
            if on_wall:
                walls_hit += 1
        check(crossings == 0, "L5 no window spans a seam",
              "total=%d seams=%r" % (total, norm))
    check(walls_hit >= 6, "L5 anti-vacuity: seams really did split windows",
          "%d" % walls_hit)


def law_frames_survive_the_boundary():
    """L6 - THE POINT OF THE GUARD. Decode each window in isolation, keep a
    row only if the window owns its start sample, and the union must equal
    the single-pass truth for every frame no longer than guard+1."""
    exercised_boundary = 0
    for total, mw, g, seams, flen, first in [
            (1000, 64, 8, None, 9, 0),
            (1000, 64, 8, None, 9, 3),
            (1000, 64, 8, None, 5, 1),
            (1000, 64, 8, [333], 7, 2),
            (4096, 256, 16, [1000, 3000], 17, 5),
            (4096, 256, 16, None, 1, 0)]:
        plan = build_plan(total, mw, g, seams)
        truth = brute_rows(total, seams, flen, first)
        kept = planned_rows(plan, total, seams, flen, first)
        check(sorted(kept) == sorted(truth),
              "L6 union == single-pass truth",
              "total=%d flen=%d missing=%r extra=%r"
              % (total, flen,
                 sorted(set(truth) - set(kept))[:6],
                 sorted(set(kept) - set(truth))[:6]))
        check(len(kept) == len(set(kept)), "L6 no duplicate rows",
              "total=%d flen=%d" % (total, flen))
        # a frame really did straddle an owned boundary in these fixtures
        for w in plan.windows[:-1]:
            for s in truth:
                if s < w.owned_end < s + flen:
                    exercised_boundary += 1
    check(exercised_boundary > 0,
          "L6 anti-vacuity: frames really straddled owned boundaries",
          "%d straddles" % exercised_boundary)


def law_short_record_is_one_window():
    """L7 - a record that already fits the budget is decoded in ONE pass
    with no guard overhead at all: the planner must not make small work
    bigger."""
    for total, mw, g in [(1, 4096, 128), (100, 4096, 128),
                         (4096 - 2 * 128, 4096, 128)]:
        ws, stride = plan_windows(total, mw, g, None)
        check(len(ws) == 1, "L7 single window", "total=%d got %d" % (total, len(ws)))
        check(ws[0].start == 0 and ws[0].end == total,
              "L7 covers everything", repr(ws[0]))
        check(ws[0].lead_in == 0 and ws[0].lead_out == 0,
              "L7 no guard overhead", repr(ws[0]))
    # and one past the line really does split (anti-vacuity for L7)
    ws, _ = plan_windows(4096 - 2 * 128 + 1, 4096, 128, None)
    check(len(ws) == 2, "L7 anti-vacuity: one sample past the stride splits",
          "got %d" % len(ws))


def law_overhead_is_linear():
    """L8 - the duplicated work is bounded by 2*guard per boundary. The
    planner must never turn a deep record into quadratic work."""
    saw_overhead = 0
    for total, mw, g in [(1 << 20, 1 << 14, 512), (1 << 22, 1 << 16, 1024),
                         (100000, 4096, 128)]:
        plan = build_plan(total, mw, g)
        overhead = plan.sample_work - total
        bound = 2 * clamp_guard(mw, g) * (plan.count - 1)
        check(overhead <= bound, "L8 overhead within 2*guard per boundary",
              "total=%d overhead=%d bound=%d" % (total, overhead, bound))
        check(plan.sample_work < 3 * total, "L8 work stays O(n)",
              "work=%d total=%d" % (plan.sample_work, total))
        if overhead > 0:
            saw_overhead += 1
    check(saw_overhead == 3, "L8 anti-vacuity: overhead was non-zero",
          "%d" % saw_overhead)


def law_scope_selection():
    """L9 - the three scopes pick the run they promise, and `complete`
    tells the truth about whether the whole record was planned."""
    total, mw, g = 10000, 1000, 50
    allw, _ = plan_windows(total, mw, g, None)
    n = len(allw)
    check(n >= 11, "L9 fixture is deep enough", "%d windows" % n)

    whole = build_plan(total, mw, g, scope=SCOPE_WHOLE, max_windows=3)
    check(whole.count == 3 and whole.covered_start == 0,
          "L9 WHOLE takes the oldest run", repr(whole.windows))
    check(whole.complete is False, "L9 WHOLE budgeted is not complete")

    newest = build_plan(total, mw, g, scope=SCOPE_NEWEST, max_windows=3)
    check(newest.count == 3 and newest.covered_end == total,
          "L9 NEWEST takes the newest run", repr(newest.windows))
    check(newest.covered_start == allw[n - 3].owned_start,
          "L9 NEWEST start is exact", "%d" % newest.covered_start)

    full = build_plan(total, mw, g, scope=SCOPE_WHOLE, max_windows=10 ** 9)
    check(full.complete is True, "L9 unbudgeted plan is complete")
    check(full.covered_start == 0 and full.covered_end == total,
          "L9 complete plan covers everything")

    focus = allw[n // 2].owned_start + 1
    around = build_plan(total, mw, g, scope=SCOPE_AROUND, max_windows=3,
                        focus_sample=focus)
    check(around.count == 3, "L9 AROUND takes 3")
    check(around.covered_start <= focus < around.covered_end,
          "L9 AROUND actually contains the focus",
          "focus=%d covered=[%d,%d)" % (focus, around.covered_start,
                                        around.covered_end))
    edge = build_plan(total, mw, g, scope=SCOPE_AROUND, max_windows=3,
                      focus_sample=0)
    check(edge.covered_start == 0, "L9 AROUND clamps at the left edge")
    edge2 = build_plan(total, mw, g, scope=SCOPE_AROUND, max_windows=3,
                       focus_sample=total - 1)
    check(edge2.covered_end == total, "L9 AROUND clamps at the right edge")


def law_selected_run_is_contiguous():
    """L10 - whatever the budget keeps is a CONTIGUOUS interval of the
    record. A decode table must never be a lace of disconnected islands."""
    for scope in (SCOPE_WHOLE, SCOPE_NEWEST, SCOPE_AROUND):
        for budget in (1, 2, 5, 10 ** 9):
            plan = build_plan(10000, 1000, 50, scope=scope,
                              max_windows=budget, focus_sample=4321)
            for i in range(plan.count - 1):
                check(plan.windows[i].owned_end
                      == plan.windows[i + 1].owned_start,
                      "L10 contiguous run", "scope=%d budget=%d" % (scope, budget))
            check(plan.covered_start == plan.windows[0].owned_start,
                  "L10 covered start exact")
            check(plan.covered_end == plan.windows[-1].owned_end,
                  "L10 covered end exact")
            check(plan.count == min(budget, plan.total_windows),
                  "L10 budget honoured exactly",
                  "scope=%d budget=%d count=%d total=%d"
                  % (scope, budget, plan.count, plan.total_windows))


def law_clamped_guard():
    """L11 - a guard wider than the budget allows is clamped, and the
    clamp is visible in the plan rather than silently assumed."""
    check(clamp_guard(4096, 128) == 128, "L11 normal guard untouched")
    check(clamp_guard(100, 500) == 49, "L11 huge guard clamped to (mw-1)/2")
    check(clamp_guard(1, 7) == 0, "L11 budget of 1 leaves no guard")
    check(clamp_guard(2, 7) == 0, "L11 budget of 2 leaves no guard")
    check(clamp_guard(3, 7) == 1, "L11 budget of 3 leaves one")
    plan = build_plan(1000, 100, 500)
    check(plan.guard == 49 and plan.stride == 2,
          "L11 the plan reports the clamped guard and stride",
          "guard=%d stride=%d" % (plan.guard, plan.stride))
    for w in plan.windows:
        check(w.length <= 100, "L11 clamped plan still inside budget", repr(w))


def law_absolute_time_base():
    """L12 - THE SECOND BUG. A live ring that has wrapped has dropped
    samples; the absolute position of record sample 0 is DroppedSamples,
    not 0. The planner carries that base so decode timestamps keep
    advancing after the ring wraps instead of freezing."""
    base = 26214400          # a 100 MB ring that wrapped once
    plan = build_plan(250000, 65536, 2048, absolute_base=base)
    check(plan.count >= 4, "L12 fixture has several windows")
    prev = -1
    for w in plan.windows:
        a = absolute_start(plan, w)
        check(a == base + w.start, "L12 absolute start is base + start", repr(w))
        check(a > prev, "L12 absolute starts strictly increase", repr(w))
        prev = a
    check(absolute_start(plan, plan.windows[0]) == base,
          "L12 the first window sits exactly on the base")
    # the honest elapsed time of the newest sample
    rate = 1.0e6
    newest = (base + 250000) / rate
    check(abs(newest - 26.4644) < 1e-4,
          "L12 newest sample time includes the dropped samples",
          "%r" % newest)
    naive = 250000 / rate
    check(abs(naive - 0.25) < 1e-12 and newest > 100 * naive,
          "L12 anti-vacuity: the naive Count-only base is wildly wrong",
          "naive=%r honest=%r" % (naive, newest))


def law_determinism_and_longs():
    """L13 - the plan is a pure function, and it still holds when the
    record is bigger than a 32-bit sample index."""
    a = build_plan(1 << 20, 1 << 14, 512, seams=[7, 100000])
    b = build_plan(1 << 20, 1 << 14, 512, seams=[7, 100000])
    check([repr(w) for w in a.windows] == [repr(w) for w in b.windows],
          "L13 deterministic")
    big = (1 << 32) + 12345
    plan = build_plan(big, 1 << 20, 4096, scope=SCOPE_NEWEST, max_windows=4)
    check(plan.total_windows > 4000, "L13 huge record plans many windows",
          "%d" % plan.total_windows)
    check(plan.covered_end == big, "L13 newest run ends at the record end")
    check(plan.complete is False, "L13 and says it is not complete")
    for w in plan.windows:
        check(w.length <= (1 << 20), "L13 budget holds past 2^32", repr(w))


def law_empty_and_degenerate():
    """L14 - zero samples is a plan with no windows that admits it, and a
    one-sample record still gets one honest window."""
    p0 = build_plan(0, 4096, 128)
    check(p0.count == 0 and p0.total_windows == 0, "L14 empty record")
    check(p0.complete is True, "L14 an empty record is trivially complete")
    p1 = build_plan(1, 4096, 128)
    check(p1.count == 1 and p1.windows[0].end == 1, "L14 one sample")
    check(p1.covered_start == 0 and p1.covered_end == 1, "L14 covers it")
    pneg = build_plan(-5, 4096, 128)
    check(pneg.count == 0, "L14 a negative total is empty, not a crash")


def law_seam_normalisation():
    """L15 - seams outside the record, duplicated seams and unsorted seams
    all normalise to the same plan: the UI cannot feed the planner a shape
    it silently mis-reads."""
    ref = plan_windows(1000, 64, 7, [200, 600])[0]
    for variant in ([600, 200], [200, 200, 600], [0, 200, 600, 1000],
                    [-9, 200, 600, 5000], [200, 600, 600]):
        got = plan_windows(1000, 64, 7, variant)[0]
        check([repr(w) for w in got] == [repr(w) for w in ref],
              "L15 seam normalisation", repr(variant))
    differs = plan_windows(1000, 64, 7, [201, 600])[0]
    check([repr(w) for w in differs] != [repr(w) for w in ref],
          "L15 anti-vacuity: a genuinely different seam set differs")


# ---------------------------------------------------------------------------
# GOLDENS - the exact numbers the C# must reproduce
# ---------------------------------------------------------------------------
def goldens():
    """G - small plans written out in full, so the C# port has something
    to fail against rather than a vague 'looks right'."""
    ws, stride = plan_windows(20, 8, 2, None)
    check(stride == 4, "G1 stride = 8 - 2*2", "%d" % stride)
    got = [repr(w) for w in ws]
    want = ["W(0,6|0,4)", "W(2,10|4,8)", "W(6,14|8,12)",
            "W(10,18|12,16)", "W(14,20|16,20)"]
    check(got == want, "G1 the 20/8/2 plan", "%r" % got)

    ws2, _ = plan_windows(20, 8, 2, [9])
    got2 = [repr(w) for w in ws2]
    want2 = ["W(0,6|0,4)", "W(2,9|4,8)", "W(6,9|8,9)",
             "W(9,15|9,13)", "W(11,19|13,17)", "W(15,20|17,20)"]
    check(got2 == want2, "G2 the same plan with a seam at 9", "%r" % got2)
    for w in ws2:
        check(not (w.start < 9 < w.end), "G2 nothing crosses the seam", repr(w))

    ws3, stride3 = plan_windows(20, 8, 0, None)
    check(stride3 == 8, "G3 guard 0 gives stride = budget")
    check([repr(w) for w in ws3] == ["W(0,8|0,8)", "W(8,16|8,16)",
                                     "W(16,20|16,20)"],
          "G3 the guardless plan", "%r" % [repr(w) for w in ws3])

    # the real LA numbers: a 10-second 1 MS/s record, 64k windows, 4k guard
    plan = build_plan(10 * 1000 * 1000, 1 << 16, 4096)
    check(plan.stride == 65536 - 8192, "G4 stride", "%d" % plan.stride)
    check(plan.total_windows == 175, "G4 window count for 10 MSa",
          "%d" % plan.total_windows)
    check(plan.complete is True, "G4 and it is a complete plan")
    check(plan.sample_work == 11425408, "G4 total sample work",
          "%d" % plan.sample_work)
    check(plan.sample_work * 100 // (10 * 1000 * 1000) == 114,
          "G4 the guard costs 14 percent, not a multiple",
          "%d" % (plan.sample_work * 100 // (10 * 1000 * 1000)))

    # what the SHIPPED code does today, said in the planner's own terms
    old = build_plan(10 * 1000 * 1000, 250000, 0,
                     scope=SCOPE_NEWEST, max_windows=1)
    check(old.count == 1 and old.covered_start == 9750000
          and old.covered_end == 10000000,
          "G5 today's 250k live cap covers only the last 2.5 percent",
          repr(old.windows))
    check(old.complete is False, "G5 and the planner calls it incomplete")
    covered = (old.covered_end - old.covered_start) * 100.0 / (10 * 1000 * 1000)
    check(abs(covered - 2.5) < 1e-9, "G5 exactly 2.5 percent", "%r" % covered)


def law_seconds_roundtrip():
    """L16 - THE MERGE'S WEAK POINT. A decoder reports times in SECONDS, so
    the merge has to turn a time back into a sample index to decide which
    window owns a row. That round-trip must be exact, or a row at a window
    boundary silently changes owner."""
    import math
    rates = [1000.0, 3700.0, 12500.0, 100000.0, 250000.0, 1.0e6, 2.0e6,
             3.58e6, 5.0e6, 10.0e6, 48000.0, 44100.0]
    mismatches = 0
    tested = 0
    for r in rates:
        for k in (0, 1, 2, 4095, 4096, 57343, 57344, 61439, 65535, 65536,
                  100000, 1000000):
            back = int(math.floor((k / r) * r + 0.5))
            tested += 1
            if back != k:
                mismatches += 1
    check(mismatches == 0, "L16 index -> seconds -> index is exact",
          "%d of %d" % (mismatches, tested))
    check(tested == len(rates) * 12,
          "L16 anti-vacuity: the whole rate ladder was exercised", "%d" % tested)


def law_subsample_bias_cannot_split_a_row():
    """L17 - a decoder may report a frame start half a sample late (a bit
    cell's centre, a filtered edge). The merge must still give every row to
    EXACTLY ONE window. It does, because both neighbouring windows apply the
    SAME bias to the SAME physical sample and therefore land on the same
    absolute index - the bias moves the boundary, never the uniqueness."""
    import math
    total, mw, g = 4096, 256, 16
    flen, first = 17, 5
    rate = 1.0e6
    plan = build_plan(total, mw, g, None)
    truth = brute_rows(total, None, flen, first)
    biased_ok = 0
    for bias in (0.0, 0.5, -0.25, 0.49, -0.5):
        kept = []
        for w in plan.windows:
            for s in truth:
                if s < w.start or s + flen > w.end:
                    continue
                local_seconds = (s - w.start + bias) / rate
                recovered = w.start + int(math.floor(local_seconds * rate + 0.5))
                if w.owns(recovered):
                    kept.append(s)
        check(len(kept) == len(set(kept)),
              "L17 a biased time never duplicates a row", "bias=%r" % bias)
        check(sorted(kept) == sorted(truth),
              "L17 a biased time never loses a row",
              "bias=%r missing=%r" % (bias, sorted(set(truth) - set(kept))[:5]))
        biased_ok += 1
    check(biased_ok == 5 and len(truth) > 200,
          "L17 anti-vacuity: five biases over a real row set",
          "%d rows" % len(truth))


# the shipped defaults, mirrored so the C# constants cannot drift silently
DEFAULT_WINDOW = 1 << 20
DEFAULT_GUARD = 1 << 16
DEFAULT_MAX_WINDOWS = 4096
BOARD_MAX_DEPTH = 262144          # LogicLaws.MaxDepth
OLD_LIVE_CAP = 250000             # the constant R603 removed


def law_defaults_protect_everything_that_worked():
    """L19 - THE SAFETY ZONE. The default window and guard are chosen so that
    any capture inside the owned stride takes the OLD single-pass path, byte
    for byte. That zone must contain the deepest capture the board itself can
    take AND the live cap R603 removed, so nothing that worked before can
    change behaviour - the windowing engages only above about one megasample,
    which is exactly where he said the instrument breaks."""
    stride = DEFAULT_WINDOW - 2 * DEFAULT_GUARD
    check(stride == 917504, "L19 the default stride", "%d" % stride)
    check(BOARD_MAX_DEPTH <= stride,
          "L19 every on-device capture stays a single pass",
          "%d <= %d" % (BOARD_MAX_DEPTH, stride))
    check(OLD_LIVE_CAP <= stride,
          "L19 the old 250k live window stays a single pass",
          "%d <= %d" % (OLD_LIVE_CAP, stride))
    one = plan_windows(stride, DEFAULT_WINDOW, DEFAULT_GUARD, None)[0]
    check(len(one) == 1 and one[0].lead_in == 0 and one[0].lead_out == 0,
          "L19 a record exactly on the stride is one window with no overhead",
          repr(one))
    two = plan_windows(stride + 1, DEFAULT_WINDOW, DEFAULT_GUARD, None)[0]
    check(len(two) == 2,
          "L19 anti-vacuity: one sample past the stride really does split",
          "%d" % len(two))
    for total, windows, work in ((1000000, 2, 1131072),
                                 (10000000, 11, 11310720),
                                 (26214400, 29, 29884416)):
        plan = build_plan(total, DEFAULT_WINDOW, DEFAULT_GUARD)
        check(plan.count == windows and plan.sample_work == work,
              "L19 the default plan for %d samples" % total,
              "%d windows / %d read" % (plan.count, plan.sample_work))
        check(plan.sample_work < total * 115 // 100,
              "L19 and it costs under 15 percent",
              "%.2f%%" % ((plan.sample_work - total) * 100.0 / total))
    check(DEFAULT_MAX_WINDOWS * stride > 3000000000,
          "L19 the default window budget reaches past 3 Gsamples",
          "%d" % (DEFAULT_MAX_WINDOWS * stride))


def main():
    law_tiling()
    law_window_contains_owned()
    law_budget_never_exceeded()
    law_guard_exact()
    law_no_window_crosses_a_seam()
    law_frames_survive_the_boundary()
    law_short_record_is_one_window()
    law_overhead_is_linear()
    law_scope_selection()
    law_selected_run_is_contiguous()
    law_clamped_guard()
    law_absolute_time_base()
    law_determinism_and_longs()
    law_empty_and_degenerate()
    law_seam_normalisation()
    law_seconds_roundtrip()
    law_subsample_bias_cannot_split_a_row()
    law_defaults_protect_everything_that_worked()
    goldens()

    print("mirror R603 - deep-decode window planner")
    print("checks run: %d" % CHECKS[0])
    if FAILURES:
        print("FAILED: %d" % len(FAILURES))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("RESULT: all %d laws passed" % CHECKS[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
