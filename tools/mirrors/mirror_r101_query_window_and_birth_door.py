#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R101 mirror — S17a3-06 ADJUDICATED: the query window law + the birth
door (his V2 line-by-line report: «EventDatabase.Intersecting و Query
فقط-زمانی O(N)اند و NaN ترتیب را می‌شکند»).

Written BEFORE any C# edit: the executable spec. The adjudication:

  * Intersecting's O(N) face was already closed by R46 (the maxSpan
    lookback) — what REMAINED is Query: with no keyed filter its
    candidate base is the whole master, and even a keyed query walked
    the ENTIRE chosen list — a whole-list scan per protocol search,
    while Between does the same job by binary search.
  * THE ORDER FACE: _times' invariant is comparability under `<`.
    OrderBy sorts by CompareTo, which puts NaN FIRST — but the binary
    search's `<` cannot see NaN at all (every comparison is false).
    A NaN start therefore leaks into EVERY window whose from <= the
    first finite time — the timeline's DEFAULT view [0..duration]
    included — silently poisoning every query.
  * THE +INF HOLE: the insertion door (AddEvent: `IsNaN || t < 0`)
    and Validate's own arm BOTH let +Inf through — an event that
    never starts enters the corpus by the PUBLIC API, rides
    Count/All/Summary, and no window ever shows it: a phantom in the
    census, invisible in every view.

THE THREE LAWS:
  1. THE QUERY WINDOW LAW: every candidate list is time-sorted by
     construction (the keyed indexes are appended during the walk over
     the sorted master) — Query binary-searches [from..to] on the
     CHOSEN list. O(log N + window) in every shape, keyed or bare; the
     predicate is UNCHANGED. A NaN bound keeps the old scan's
     comparison law exactly (`t < NaN` and `t > NaN` are false — a
     NaN bound excludes nothing; sanitized to unbounded, never
     silently redefined to empty).
  2. THE BIRTH DOOR: a start that is not finite cannot be positioned
     in time — the constructor NAMES it (NonFiniteStarts), refuses it
     the index (no honest window contains it), and never lets it kill
     the healthy events (the R94 family shape: the counter tells the
     story, the view survives).
  3. THE FINITE TIME LAW: event times must be FINITE, non-negative —
     at the insertion door AND at Validate (the S17a4-03 shape,
     events edition). An OPEN SPAN (end = +Inf) stays legal: the
     predicate is coherent with it and the cost is R46's own honest
     degenerate case (the lookback collapses to the list's head —
     every event starting before the window's end is a candidate,
     bounded by the data's own truth, never worse).
"""

import math
import random
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


def dotnet_key(t):
    """OrderBy's Comparer<double>.Default: NaN compares BELOW everything."""
    return (0, 0.0) if math.isnan(t) else (1, t)


class Ev(object):
    __slots__ = ("eid", "start", "end", "kind", "source", "lane", "channel")

    def __init__(self, eid, start, end=None, kind="user", source="user", lane=-1, channel=-1):
        self.eid = eid
        self.start = start
        self.end = end
        self.kind = kind
        self.source = source
        self.lane = lane
        self.channel = channel


def lb(times, value):
    lo, hi = 0, len(times)
    while lo < hi:
        mid = (lo + hi) // 2
        if times[mid] < value:
            lo = mid + 1
        else:
            hi = mid
    return lo


def ub(times, value):
    lo, hi = 0, len(times)
    while lo < hi:
        mid = (lo + hi) // 2
        if times[mid] <= value:
            lo = mid + 1
        else:
            hi = mid
    return lo


def make_db(shape, events, annotations=None):
    """shape: 'r99'  = no birth door, whole-list Query scan (the bench build)
               'r101' = the birth door + the binary query window.
    annotations: list of ('point', t) / ('region', start, end)."""
    refused = 0
    kept = []
    for e in events:
        if shape == "r101" and (math.isnan(e.start) or math.isinf(e.start)):
            refused += 1
            continue
        kept.append(e)
    eid = 10 ** 6
    for a in (annotations or []):
        t = a[1]
        if shape == "r101" and (math.isnan(t) or math.isinf(t)):
            refused += 1
            continue
        eid += 1
        kept.append(Ev(eid, t, a[2] if a[0] == "region" else None,
                       kind="annotation", source="user"))
    # stable sort, .NET CompareTo semantics (NaN first)
    events_sorted = sorted(kept, key=lambda e: dotnet_key(e.start))
    times = [e.start for e in events_sorted]
    max_span = 0.0
    for e in events_sorted:
        if e.end is not None:
            span = e.end - e.start
            if not math.isnan(span) and span > max_span:
                max_span = span

    db = type("Db", (object,), {})()
    db.shape = shape
    db.refused = refused
    db.events = events_sorted
    db.times = times
    db.max_span = max_span
    db.by_kind = {}
    db.by_source = {}
    db.by_lane = {}
    db.by_channel = {}
    for e in events_sorted:
        db.by_kind.setdefault(e.kind, []).append(e)
        db.by_source.setdefault(e.source, []).append(e)
        if e.lane >= 0:
            db.by_lane.setdefault(e.lane, []).append(e)
        if e.channel >= 0:
            db.by_channel.setdefault(e.channel, []).append(e)

    db.count = lambda: len(db.events)

    def between(frm, to):
        if frm > to:
            return []
        return db.events[lb(db.times, frm):ub(db.times, to)]
    db.between = between

    def intersecting(frm, to):
        if frm > to:
            return [], 0
        lo = lb(db.times, frm - db.max_span)
        hi = ub(db.times, to)
        out = []
        for e in db.events[lo:hi]:
            end = e.end if e.end is not None else e.start
            if e.start <= to and end >= frm:
                out.append(e)
        return out, hi - lo
    db.intersecting = intersecting

    def candidates(kind, source, lane, channel):
        cands = db.events
        for want, index in ((kind, db.by_kind), (source, db.by_source),
                            (lane, db.by_lane), (channel, db.by_channel)):
            if want is None:
                continue
            lst = index.get(want)
            if not lst:
                return []
            if len(lst) < len(cands):
                cands = lst
        return cands
    db._candidates = candidates

    def query(kind, source, lane, channel, frm, to):
        """returns (result, walked). frm/to: None = unbounded."""
        cands = candidates(kind, source, lane, channel)
        out = []
        if shape == "r99":
            walked = 0
            for e in cands:
                walked += 1
                if kind is not None and e.kind != kind:
                    continue
                if source is not None and e.source != source:
                    continue
                if lane is not None and e.lane != lane:
                    continue
                if channel is not None and e.channel != channel:
                    continue
                if frm is not None and e.start < frm:
                    continue
                if to is not None and e.start > to:
                    continue
                out.append(e)
            return out, walked
        # r101: NaN keeps the old comparison law (a NaN bound excludes
        # nothing) — sanitized to unbounded, never redefined to empty
        f = frm if (frm is not None and not math.isnan(frm)) else float("-inf")
        t = to if (to is not None and not math.isnan(to)) else float("inf")
        if f > t:
            return [], 0
        lo, hi = 0, len(cands)
        while lo < hi:
            mid = (lo + hi) // 2
            if cands[mid].start < f:
                lo = mid + 1
            else:
                hi = mid
        a = lo
        lo, hi = 0, len(cands)
        while lo < hi:
            mid = (lo + hi) // 2
            if cands[mid].start <= t:
                lo = mid + 1
            else:
                hi = mid
        walked = lo - a
        for e in cands[a:lo]:
            if kind is not None and e.kind != kind:
                continue
            if source is not None and e.source != source:
                continue
            if lane is not None and e.lane != lane:
                continue
            if channel is not None and e.channel != channel:
                continue
            out.append(e)
        return out, walked
    db.query = query
    return db


# ------------------------------------------------------------------
# the randomized corpus (both shapes index the SAME finite events, so
# the parity laws compare motion, not data)

def corpus(seed, n=300, tmax=0.010):
    rng = random.Random(seed)
    kinds = ["decode", "error", "user"]
    sources = ["uart", "can", "user"]
    out = []
    for i in range(n):
        t = rng.random() * tmax
        e = Ev(i, t, None, kinds[rng.randrange(3)], sources[rng.randrange(3)])
        if rng.random() < 0.3:
            e.lane = rng.randrange(3)
        if rng.random() < 0.3:
            e.channel = rng.randrange(2)
        if rng.random() < 0.25:
            e.end = t + rng.random() * 0.001
        out.append(e)
    return out


FILTERS = [
    (None, None, None, None),
    ("decode", None, None, None),
    ("user", "can", None, None),
    (None, None, 1, None),
    (None, None, None, 0),
    ("decode", "uart", None, None),
    ("nope", None, None, None),
]

# ------------------------------------------------------------------
# L1 — QUERY PARITY: the window law returns EXACTLY the old scan's
# answers (same events, same order) over randomized corpora, a window
# sweep, every filter shape — NaN bounds included (the old comparison
# law: a NaN bound excludes nothing).

all_equal = True
where = ""
for seed in (1, 7, 20261018):
    evs = corpus(seed)
    old = make_db("r99", evs)
    new = make_db("r101", evs)
    w = 0.0
    while w <= 0.010:
        for span in (0.0, 0.0007, 0.004, 1.0):
            frm, to = w, w + span
            for frm2, to2 in ((frm, to), (frm, float("nan")), (float("nan"), to)):
                for kind, source, lane, channel in FILTERS:
                    a, _ = old.query(kind, source, lane, channel, frm2, to2)
                    b, _ = new.query(kind, source, lane, channel, frm2, to2)
                    if [e.eid for e in a] != [e.eid for e in b]:
                        all_equal = False
                        where = "seed %s w=%.5f span=%.4f filter=%r" % (seed, w, span, (kind, source, lane, channel))
                        break
        w += 0.0009
    if not all_equal:
        break
law(1, "QUERY PARITY: the binary window == the old whole-list scan, exactly "
       "(events + order) over 3 seeded corpora x a window sweep x 7 filter "
       "shapes x NaN-bound corners",
    all_equal, "diverged at " + where)

# ------------------------------------------------------------------
# L2 — THE LAW OF MOTION: the old scan walked the ENTIRE candidate
# list per query; the window law walks only the time window. A bare
# query walks EXACTLY Between's window (no magic constant — the walked
# set IS the window); a keyed query walks the KEY LIST's window; an
# unbounded query honestly walks everything (never worse).

evs = corpus(99, 20000)
old = make_db("r99", evs)
new = make_db("r101", evs)
res, new_walked = new.query(None, None, None, None, 0.0050, 0.0051)
_, old_walked = old.query(None, None, None, None, 0.0050, 0.0051)
window_size = len(new.between(0.0050, 0.0051))
law(2, "THE LAW OF MOTION: a 0.1 ms window on 20k events — the old scan "
       "walked %d entries; the window law walked %d == the time window "
       "itself (Between(0.0050, 0.0051) = %d, all hits, bare query)"
    % (old_walked, new_walked, window_size),
    new_walked == window_size == len(res) and new_walked * 10 < old_walked,
    "the walked set must BE the window (walked %d, window %d, hits %d, old %d)"
    % (new_walked, window_size, len(res), old_walked))

res_k, new_keyed = new.query("decode", None, None, None, 0.0050, 0.0051)
old_res_k, old_keyed = old.query("decode", None, None, None, 0.0050, 0.0051)
key_list = len(new.by_kind["decode"])
law(2, "THE KEYED ARM: the kind list (its own time-sorted index, %d entries) "
       "rides the same window — %d walked <= the window's %d decode-hits %d "
       "(the old shape walked the whole list: %d)"
    % (key_list, new_keyed, window_size, len(res_k), old_keyed),
    new_keyed <= window_size and new_keyed < old_keyed
    and [e.eid for e in res_k] == [e.eid for e in old_res_k],
    "the keyed candidate base must ride the window law too")

_, old_all = old.query(None, None, None, None, None, None)
_, new_all = new.query(None, None, None, None, None, None)
law(2, "NEVER WORSE: an unbounded query honestly walks everything (%d == %d) "
       "— the degenerate case is bounded by the ask, not hidden"
       % (new_all, old_all),
    new_all == old_all,
    "an unbounded query is the full scan by definition — no dishonesty")

# ------------------------------------------------------------------
# L3 — THE ORDER BREAK (the conviction): OrderBy (CompareTo) sorts NaN
# FIRST; the binary search's `<` cannot see it — under the r99 shape a
# NaN start leaks into the DEFAULT VIEW [0..duration]; the birth door
# refuses it and every window stays clean.

evs = [Ev(1, 0.002), Ev(2, 0.005), Ev(3, 0.009)]
old = make_db("r99", [Ev(0, float("nan"))] + evs)
new = make_db("r101", [Ev(0, float("nan"))] + evs)
leak = [e.eid for e in old.between(0.0, 0.010)]
law(3, "THE ORDER BREAK: under the old shape the NaN start leaks into the "
       "DEFAULT VIEW Between(0, duration) — ids %s (the phantom 0 rides "
       "every window from below the first finite time)"
    % leak,
    0 in leak and sorted(leak) == [0, 1, 2, 3],
    "the leak must be demonstrated before it is fixed (the conviction)")

clean = True
w = -0.001
while w <= 0.012:
    for span in (0.0, 0.001, 0.01):
        for e in new.between(w, w + span):
            if e.eid == 0:
                clean = False
        inter, _ = new.intersecting(w, w + span)
        for e in inter:
            if e.eid == 0:
                clean = False
    w += 0.0008
law(3, "THE BIRTH DOOR: NonFiniteStarts = %d, the offender rides NO window "
       "(Between and Intersecting swept), and all 3 healthy events survive "
       "in the default view" % new.refused,
    new.refused == 1 and clean and [e.eid for e in new.between(0.0, 0.010)] == [1, 2, 3],
    "a start that cannot be positioned belongs to no honest window — and "
    "never kills the healthy events")

# ------------------------------------------------------------------
# L4 — THE +INF HOLE: the old insertion/Validate arm (`IsNaN || t < 0`)
# ACCEPTED +Inf — an event that never starts, entering by the public
# API, riding Count/All but no window: a phantom in the census. The
# finite law closes both doors; the DB door refuses it too.


def old_law(t):
    return not (math.isnan(t) or t < 0.0)


def new_law(t):
    return (not math.isnan(t)) and (not math.isinf(t)) and t >= 0.0


law(4, "THE +INF HOLE: the old arm accepted +Inf (%s) — the phantom entered "
       "by the public API; the finite law rejects it (%s), NaN (%s -> %s) "
       "and negatives unchanged (%s -> %s)"
    % (old_law(float("inf")), new_law(float("inf")),
       old_law(float("nan")), new_law(float("nan")),
       old_law(-1.0), new_law(-1.0)),
    old_law(float("inf")) and not new_law(float("inf"))
    and not old_law(float("nan")) and not new_law(float("nan"))
    and not old_law(-1.0) and not new_law(-1.0),
    "event times must be FINITE, non-negative — the S17a4-03 shape, events "
    "edition")

evs = [Ev(1, 0.002), Ev(2, float("inf"))]      # the phantom at the tail
old = make_db("r99", evs)
new = make_db("r101", evs)
law(4, "THE PHANTOM: under the old shape the +Inf event rode Count (%d) and "
       "All() but NO window showed it (Between(0, 10) = %d ids) — a census "
       "lie; the door refuses it (NonFiniteStarts = %d, Count = %d)"
    % (old.count(), len(old.between(0.0, 10.0)), new.refused, new.count()),
    old.count() == 2 and [e.eid for e in old.between(0.0, 10.0)] == [1]
    and new.refused == 1 and new.count() == 1,
    "+Inf sorts consistently (the tail) so it never broke the search — it "
    "broke the CENSUS: counted everywhere, visible nowhere")

# ------------------------------------------------------------------
# L5 — THE SURVIVAL LAW: the hostile starts + the annotation door.

evs = [Ev(1, 0.001), Ev(2, 0.004), Ev(3, 0.008),
       Ev(4, float("nan")), Ev(5, float("inf"))]
anns = [("point", 0.006), ("point", float("nan")),
        ("region", float("inf"), float("inf")), ("region", 0.002, 0.003)]
new = make_db("r101", evs, anns)
healthy = [e.eid for e in new.between(0.0, 1.0)]
law(5, "THE SURVIVAL LAW: 3 healthy events + 1 healthy point + 1 healthy "
       "region all indexed (Count = %d), the NaN/+Inf event starts and the "
       "NaN point and the +Inf region start refused (NonFiniteStarts = %d) "
       "— the door guards the virtual annotation events too"
    % (new.count(), new.refused),
    new.count() == 5 and new.refused == 4 and sorted(healthy) == [1, 2, 3, 1000001, 1000002],
    "a view never kills healthy data (the R94 family shape): the counter "
    "tells the story, the rest of the view builds")

# ------------------------------------------------------------------
# L6 — THE NaN-BOUND COMPARISON LAW: a NaN bound excluded nothing in
# the old scan (`t < NaN` and `t > NaN` are false) — the window law
# must agree, in both directions, on both shapes.

evs = corpus(5)
old = make_db("r99", evs)
new = make_db("r101", evs)
a, _ = new.query(None, None, None, None, 0.004, float("nan"))
b, _ = new.query(None, None, None, None, 0.004, None)
c, _ = old.query(None, None, None, None, 0.004, float("nan"))
d, _ = old.query(None, None, None, None, 0.004, None)
e1, _ = new.query(None, None, None, None, float("nan"), 0.006)
f1, _ = new.query(None, None, None, None, None, 0.006)
g1, _ = old.query(None, None, None, None, float("nan"), 0.006)
h1, _ = old.query(None, None, None, None, None, 0.006)
law(6, "THE NaN-BOUND LAW: Query(0.004, NaN) == Query(0.004, unbounded) and "
       "Query(NaN, 0.006) == Query(unbounded, 0.006) — on BOTH shapes, ids "
       "equal",
    [x.eid for x in a] == [x.eid for x in b] == [x.eid for x in c] == [x.eid for x in d]
    and [x.eid for x in e1] == [x.eid for x in f1] == [x.eid for x in g1] == [x.eid for x in h1],
    "a NaN bound is the caller's bug — pinned to the old shape (excludes "
    "nothing), never silently redefined to empty")

# ------------------------------------------------------------------
# L7 — THE OPEN SPAN (the carry law): end = +Inf stays LEGAL — the
# predicate is coherent with it, and the cost is R46's own honest
# degenerate case: maxSpan = +Inf collapses the LOOKBACK to the list's
# head (every event starting before the window's end is walked), while
# the upper bound still cuts at `to` — bounded by the data's own
# truth, never worse.

evs = [Ev(1, 0.10), Ev(2, 0.00, float("inf"), kind="decode"), Ev(3, 0.90)]
new = make_db("r101", evs)
inter, walked = new.intersecting(0.50, 0.60)
brute = [e for e in evs
         if e.start <= 0.60 and (e.end if e.end is not None else e.start) >= 0.50]
prefix = len([e for e in evs if e.start <= 0.60])   # everything before `to`
law(7, "THE OPEN SPAN: end = +Inf is legal — Intersecting(0.5, 0.6) returns "
       "exactly the brute-force intersection (ids %s) and honestly walks "
       "the full prefix before `to` (%d of %d: maxSpan = +Inf collapses the "
       "lookback to the head — R46's own degenerate case, bounded by the "
       "data's own truth)"
    % ([e.eid for e in inter], walked, new.count()),
    [e.eid for e in inter] == [e.eid for e in brute] and walked == prefix == 2,
    "an open span never breaks the predicate; it pays the honest "
    "full-prefix lookback, never worse")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (7 laws)")
