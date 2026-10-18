# -*- coding: utf-8 -*-
"""R94 (S17a3-03 + S17a4-03, his V2 line-by-line report): the NaN
honesty family's last two members — the session save and the
annotation times.

S17a3-03 (P3, chained with S11-08): a session holding ONE NaN result
was not saved AT ALL. ResultsToList threw ArgumentException("Session
result value must be finite") on NaN/Inf while BuildSessionDocument
added Vpp/mean/rms UNFILTERED — one poisoned RunningMeasurements
(S11-08's class) killed the WHOLE session file with every capture in
it. THE LAW (his fix, the S17a-01 null law): the row is never dropped
and the save never dies — a non-finite value is WRITTEN AS null (the
only standard-JSON spelling of "not measurable"), and the reader maps
a null/absent numeric to NaN (the round trip: finite stays finite,
not-measurable stays not-measurable, the file always lands).

S17a4-03 (P3): a NaN time in an annotation was ACCEPTED. Validate and
FromDict used `t < 0` (and `t > duration`) — both FALSE for NaN, so a
NaN point sailed through validation, and +Inf too where the ordering
check was the only guard; the NaN then entered EventDatabase and
invalidated LowerBound/UpperBound (the S17a3-06 chain). THE LAW: the
NEGATED CONJUNCTION — a time is valid only if `t >= 0 AND t <=
duration` (NaN fails every comparison, so the conjunction is false and
the negation rejects it; +/-Inf fail a bound each). FromDict rejects
every non-finite (NaN, +/-Inf) and negative time BEFORE the entry is
born — a file can no longer smuggle a NaN into the event database.

With these two the NaN-honesty family closes: S15-03/S16-05
(R78), S17a2-03/S17c-02 (R78), S17b3-01 (on the tree,
NumericGuard.PositiveFinite), and now S17a3-03/S17a4-03 (R94).

Ten laws, executable spec. The models mirror the writer/reader pair
and the validators as pure functions; the console cards run the REAL
SessionFile round-trip and the REAL CaptureAnnotations.
"""

RESULT = None


# ---- the session-results writer/reader (S17a3-03) ---------------------
def results_to_list_old(results):
    """The old shape: one non-finite value kills the whole save."""
    out = []
    for name, value in results:
        if value != value or value in (float("inf"), float("-inf")):
            raise ValueError("Session result value must be finite: " + name)
        out.append((name, value))
    return out


def results_to_list_new(results):
    """R94 + R99 (the first real bench): the row survives, the save never
    dies. NaN — "not measurable" — rides as null (the only standard-JSON
    spelling). +/-Inf are MEASURABLE infinities, not absences: they ride
    the repo Json's OWN non-standard literals (Infinity / -Infinity —
    the writer's dialect, round-tripped by the reader's sentinel bridge).
    The bench caught the first spelling nulling Inf too — the reload
    read NaN where +Inf had been."""
    out = []
    for name, value in results:
        if value != value:
            out.append((name, None))
        elif value == float("inf"):
            out.append((name, "Infinity"))
        elif value == float("-inf"):
            out.append((name, "-Infinity"))
        else:
            out.append((name, value))
    return out


def read_value(row_value, absent=False):
    """R94: null/absent numeric reads NaN (the S17a-01 law); a number
    reads itself. R99: the repo Json's sentinel bridge maps the
    Infinity / -Infinity literals back to the infinities themselves."""
    if absent or row_value is None:
        return float("nan")
    if row_value == "Infinity":
        return float("inf")
    if row_value == "-Infinity":
        return float("-inf")
    return float(row_value)


# ---- the annotation validators (S17a4-03) -----------------------------
def validate_point_old(t, duration):
    return not (t < 0 or t > duration)          # NaN passes both


def validate_point_new(t, duration):
    return (t >= 0 and t <= duration) is True   # NaN fails both -> rejected


def validate_region_new(start, end, duration):
    return (start >= 0 and end <= duration and start <= end) is True


def fromdict_point_ok(t):
    """R94: reject every non-finite and negative time at birth."""
    if t != t or t in (float("inf"), float("-inf")):
        return False
    return t >= 0


def fromdict_region_ok(start, end):
    if any(v != v or v in (float("inf"), float("-inf")) for v in (start, end)):
        return False
    return start >= 0 and end >= start


NAN = float("nan")
INF = float("inf")
NINF = float("-inf")

LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE CATCH (the whole session dies) --------------------------------
@law
def l01_the_catch():
    """The old shape: ONE NaN among three finite results threw and the
    WHOLE session (every capture) was never saved — S11-08's poisoned
    RunningMeasurements reached BuildSessionDocument unfiltered."""
    try:
        results_to_list_old([("Vpp", 2.5), ("mean", NAN), ("rms", 0.9)])
        raised = False
    except ValueError:
        raised = True
    assert raised


# L2 — THE NULL LAW (write) ------------------------------------------------
@law
def l02_null_write():
    """The row is never dropped and the save never dies: NaN rides as
    null (not measurable); +/-Inf ride the repo Json's own Infinity
    literals (measurable infinities); a finite value is written as the
    number itself."""
    rows = results_to_list_new([("Vpp", 2.5), ("mean", NAN), ("rms", 0.9),
                                ("inf result", INF), ("neg inf", NINF)])
    assert rows == [("Vpp", 2.5), ("mean", None), ("rms", 0.9),
                    ("inf result", "Infinity"), ("neg inf", "-Infinity")]


# L3 — THE NULL LAW (read, the round trip) ----------------------------------
@law
def l03_null_read():
    """The reader maps null/absent to NaN (the S17a-01 law); a number
    reads itself — finite stays finite, not-measurable stays
    not-measurable across the round trip."""
    assert read_value(None) != read_value(None)          # NaN
    assert read_value(None, absent=True) != read_value(None)
    assert read_value(2.5) == 2.5
    assert read_value(0.0) == 0.0                        # zero is ZERO, not NaN
    rt = [read_value(v) for _, v in results_to_list_new([("a", 1.5), ("b", NAN)])]
    assert rt[0] == 1.5 and rt[1] != rt[1]
    # R99: the measurable infinities round-trip as themselves (the bench
    # catch: the null spelling read them back as NaN)
    rt2 = [read_value(v) for _, v in results_to_list_new(
        [("rail+", INF), ("rail-", NINF)])]
    assert rt2[0] == INF and rt2[1] == NINF


# L4 — THE FILE ALWAYS LANDS --------------------------------------------------
@law
def l04_file_lands():
    """One poisoned value among three finite: all FOUR rows are written
    (three numbers + one null) — the save completes, the captures ride
    the file, and the honest 'not measurable' row survives for the
    reload to see."""
    results = [("Vpp", 3.3), ("mean", NAN), ("rms", 1.1), ("frequency", 1000.0)]
    rows = results_to_list_new(results)
    assert len(rows) == 4
    assert sum(1 for _, v in rows if v is None) == 1
    assert [n for n, v in rows if v is not None] == ["Vpp", "rms", "frequency"]
    # and the old shape still died on the same input
    try:
        results_to_list_old(results)
        died = False
    except ValueError:
        died = True
    assert died


# L5 — VALIDATE: THE POINT, OLD vs NEW -----------------------------------------
@law
def l05_validate_point():
    """The old `t < 0 || t > duration` passes NaN (both comparisons
    false) — the new negated conjunction `t >= 0 AND t <= duration`
    rejects NaN and both infinities while keeping every honest time,
    including t == 0 and t == duration (the boundary is inclusive)."""
    dur = 1.0
    assert validate_point_old(NAN, dur) is True          # the catch
    assert validate_point_new(NAN, dur) is False
    assert validate_point_new(INF, dur) is False
    assert validate_point_new(NINF, dur) is False
    assert validate_point_new(0.0, dur) is True
    assert validate_point_new(dur, dur) is True
    assert validate_point_new(0.5, dur) is True
    assert validate_point_new(-0.001, dur) is False
    assert validate_point_new(dur + 1e-9, dur) is False


# L6 — VALIDATE: THE REGION ------------------------------------------------------
@law
def l06_validate_region():
    """A region is valid only under the FULL conjunction (start >= 0,
    end <= duration, start <= end) — NaN on either side fails its own
    comparison, +Inf fails the bound or the ordering, -Inf fails the
    lower bound; the degenerate zero-width region (start == end)
    stays legal."""
    dur = 2.0
    assert validate_region_new(0.0, 1.0, dur) is True
    assert validate_region_new(1.0, 1.0, dur) is True
    assert validate_region_new(NAN, 1.0, dur) is False
    assert validate_region_new(1.0, NAN, dur) is False
    assert validate_region_new(0.0, INF, dur) is False
    assert validate_region_new(NINF, 1.0, dur) is False
    assert validate_region_new(1.5, 1.0, dur) is False
    assert validate_region_new(-0.001, 1.0, dur) is False
    assert validate_region_new(1.0, dur + 0.001, dur) is False


# L7 — FROMDICT: THE POINT AT BIRTH -----------------------------------------------
@law
def l07_fromdict_point():
    """The old `t < 0` filter passes NaN (and the +Inf point); the new
    filter rejects every non-finite BEFORE the entry is born — a
    hand-edited or foreign file can no longer smuggle a NaN into the
    event database."""
    assert fromdict_point_ok(0.0) is True
    assert fromdict_point_ok(1.25) is True
    assert fromdict_point_ok(NAN) is False
    assert fromdict_point_ok(INF) is False
    assert fromdict_point_ok(NINF) is False
    assert fromdict_point_ok(-0.001) is False


# L8 — FROMDICT: THE REGION ---------------------------------------------------------
@law
def l08_fromdict_region():
    """The old `start < 0 || end < start` passed (NaN, NaN) and
    (0, +Inf); the new filter rejects every non-finite on either side
    and keeps the honest shapes."""
    assert fromdict_region_ok(0.0, 1.0) is True
    assert fromdict_region_ok(1.0, 1.0) is True
    assert fromdict_region_ok(NAN, 1.0) is False
    assert fromdict_region_ok(0.0, NAN) is False
    assert fromdict_region_ok(0.0, INF) is False       # the old ordering let it in
    assert fromdict_region_ok(NINF, 0.0) is False
    assert fromdict_region_ok(1.5, 1.0) is False
    assert fromdict_region_ok(-1.0, 1.0) is False


# L9 — THE EVENT-DATABASE GUARD (the S17a3-06 chain) -----------------------------------
@law
def l09_event_database_chain():
    """The NaN's victim downstream was EventDatabase's binary-search
    plane (LowerBound/UpperBound) — a NaN time breaks the ordering
    invariant. With the birth filters in place the database never
    sees a NaN: modelled as the sorted-times invariant, every entry
    that passes the filters keeps `all(t[i] <= t[i+1])` decidable
    (no NaN comparisons)."""
    entries = [0.0, 0.5, 1.0, 1.0, 2.0]
    for t in entries:
        assert fromdict_point_ok(t)
    ok = all(entries[i] <= entries[i + 1] for i in range(len(entries) - 1))
    assert ok
    # the smuggled NaN would have made the very same check meaningless
    smuggled = entries + [NAN]
    assert not all(smuggled[i] <= smuggled[i + 1] for i in range(len(smuggled) - 1))


# L10 — THE FAMILY CLOSES ------------------------------------------------------------
@law
def l10_family_closes():
    """With S17a3-03 and S17a4-03 the NaN-honesty family closes:
    S15-03/S16-05 (R78), S17a2-03/S17c-02 (R78), S17b3-01 (on the
    tree, NumericGuard.PositiveFinite), and this round's two — every
    member now answers the same law: NaN is NAMED (a counter, a null,
    a refusal), never silently floored, never silently passed, and
    never allowed to kill honest data."""
    family = {
        "S15-03": "R78", "S16-05": "R78",
        "S17a2-03": "R78", "S17c-02": "R78",
        "S17b3-01": "tree",
        "S17a3-03": "R94", "S17a4-03": "R94",
    }
    assert len(family) == 7
    assert all(v for v in family.values())
    assert family["S17a3-03"] == "R94" and family["S17a4-03"] == "R94"


def main():
    global RESULT
    failed = []
    for fn in LAWS:
        try:
            fn()
            print("PASS L%02d %s" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0]))
        except AssertionError as ex:
            failed.append(fn.__name__)
            print("FAIL L%02d %s -> %r" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0], ex))
    print("RESULT: " + ("PASS" if not failed else "FAIL (%s)" % ", ".join(failed)))
    RESULT = not failed
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
