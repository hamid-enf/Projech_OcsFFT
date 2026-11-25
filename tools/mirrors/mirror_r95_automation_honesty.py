# -*- coding: utf-8 -*-
"""R95 (S17a2-06 + S17a2-07 + S17a2-09, his V2 line-by-line report):
the automation bench's honesty/hardening trio — the fail-closed
assert, the nesting cap, the dev-path leak.

S17a2-06 (P3): `assert op: "!="` on a NaN measurement PASSED —
`value != step.Limit` is TRUE for NaN (every comparison with NaN is
true's opposite: NaN compares false to everything, so != is the ONE
operator that inverts the fail-closed law). The other six ops
(<, <=, >, >=, ==, ~=) already fail closed (a NaN comparison is
false, Math.Abs(NaN-x) <= tol is false). A bench measuring a dead
channel (NaN) auto-PASSED a "!= 0" assert — a lying verdict with no
human in sight. THE LAW (his fix): `!=` is fail-closed like the rest
— !IsNaN(value) && value != limit — and a FAILING NaN verdict is
NAMED "NOT MEASURABLE", never "OUT OF LIMITS" (the R94 family law:
NaN is named, never laundered; a dead channel is not "out of
limits", it is not measurable at all).

S17a2-07 (P3): YamlSubset's nesting had NO cap — ParseBlock ->
ParseMapping -> ParseBlock (block nesting, one line per level) AND
the flow pair ParseFlowOrScalar -> ParseFlowMap -> ParseFlowOrScalar
(flow nesting, `a: {{{...}}}` on ONE line) both recurse without
bound: a hostile or corrupt file with a few thousand levels kills
the process with an UNCATCHABLE StackOverflow (a crash, not an
error). THE LAW (his number): the cap is 64 — far above any honest
sequence shape — and BOTH recursion paths refuse by name
(ArgumentException, the offending line number, the cap itself)
before the stack grows. The block gate rides the cursor (one
counter, every recursive path passes the hub); the flow chain
carries its own depth.

S17a2-09 (P3): the Python notebook's SDK fallback hint leaked the
DEVELOPER'S OWN PATH — when the SDK folder is not found, the
generated notebook suggested `sys.path.insert(0,
"D:/Projech_OcsFFT/git3/sdk/python")`: a machine-specific path that
is wrong on every other machine (and tells the user where the
developer works). THE LAW (the doc comment's own words: "never a
guessed path"): the fallback keeps its TODO shape with a
PLACEHOLDER, no drive letter, no machine path — actionable (it
names what to do) without pretending to know the user's disk. The
found-SDK case keeps emitting the machine's own true path.

The round's adjudication: S17a2-04 (the report step's absolute/UNC
write) is deferred — his own fix ends "or with user confirmation",
a UX decision this Core round cannot take alone; S17a2-05 (acquire
makes a synthetic signal) is a capability gap, not a bug; S17a2-08
(ScriptHost) is net472-only surface with thread-abort semantics —
its own round if ever.

Ten laws, executable spec. The models mirror the assert truth table,
both recursion paths, and the hint strings as pure functions; the
console cards run the REAL engine.
"""

RESULT = None

NAN = float("nan")
MAX_DEPTH = 64


# ---- the assert truth table (S17a2-06) ---------------------------------
def resolve_old(value, op, limit, tol=0.0):
    if op == "<":
        return value < limit
    if op == "<=":
        return value <= limit
    if op == ">":
        return value > limit
    if op == ">=":
        return value >= limit
    if op == "==":
        return value == limit
    if op == "!=":
        return value != limit          # NaN != x is TRUE — the catch
    return abs(value - limit) <= tol   # ~=


def resolve_new(value, op, limit, tol=0.0):
    if op == "!=":
        return value == value and value != limit   # fail-closed (NaN != NaN is False)
    return resolve_old(value, op, limit, tol)


def verdict_detail(passed, value):
    """The FAIL suffix names the class (the R94 family law)."""
    if passed:
        return ""
    if value != value:
        return " — NOT MEASURABLE"
    return " — OUT OF LIMITS"


# ---- the two recursion paths (S17a2-07) ----------------------------------
def parse_block(depth):
    """The block gate: nested mappings, one line per level."""
    if depth >= MAX_DEPTH:
        raise ValueError("Nesting deeper than %d levels — the document is "
                         "hostile or corrupt." % MAX_DEPTH)
    return depth


def parse_flow(flow_depth):
    """The flow gate: `a: {{{...}}}` nests on ONE line."""
    if flow_depth >= MAX_DEPTH:
        raise ValueError("Flow nesting deeper than %d levels." % MAX_DEPTH)
    return flow_depth


def block_depth_ok(levels):
    depth = 0
    try:
        for _ in range(levels):
            parse_block(depth)
            depth += 1
        return True
    except ValueError:
        return False


def flow_depth_ok(levels):
    try:
        for i in range(levels):
            parse_flow(i)
        return True
    except ValueError:
        return False


# ---- the SDK hint (S17a2-09) ----------------------------------------------
def sdk_hint_old(sdk_path):
    if sdk_path:
        return 'sys.path.insert(0, "%s")   # the enf SDK' % sdk_path
    return ('# TODO: point sys.path at the enf SDK folder first, e.g.:\n'
            'sys.path.insert(0, "D:/Projech_OcsFFT/git3/sdk/python")')


def sdk_hint_new(sdk_path):
    if sdk_path:
        return 'sys.path.insert(0, "%s")   # the enf SDK' % sdk_path
    return ('# TODO: point sys.path at the enf SDK folder first, e.g.:\n'
            'sys.path.insert(0, "<your-checkout>/sdk/python")   # the enf SDK')


LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE CATCH -----------------------------------------------------------
@law
def l01_the_catch():
    """The old != passed a NaN measurement — a dead channel auto-PASSED
    a '!= 0' assert (NaN != 0 is TRUE), a lying verdict with no human
    in sight."""
    assert resolve_old(NAN, "!=", 0.0) is True
    assert resolve_old(NAN, "!=", 5.0) is True


# L2 — THE FAIL-CLOSED LAW ----------------------------------------------------
@law
def l02_fail_closed():
    """The new != is fail-closed like the other six: NaN FAILS every
    op (<, <=, >, >=, ==, !=, ~=), while real values keep their exact
    semantics (== passes on equal, != passes on different, < on
    less...)."""
    for op in ("<", "<=", ">", ">=", "==", "!=", "~="):
        assert resolve_new(NAN, op, 0.0) is False, op
    assert resolve_new(5.0, "==", 5.0) is True
    assert resolve_new(5.0, "==", 4.0) is False
    assert resolve_new(5.0, "!=", 4.0) is True
    assert resolve_new(5.0, "!=", 5.0) is False
    assert resolve_new(-1.0, "<", 0.0) is True
    assert resolve_new(1.0, "~=", 1.0, 0.1) is True
    assert resolve_new(NAN, "~=", 1.0, 1e9) is False      # ~= was already closed


# L3 — NaN IS NAMED --------------------------------------------------------------
@law
def l03_nan_named():
    """A FAILING NaN verdict says NOT MEASURABLE, never OUT OF LIMITS
    (the R94 family law: a dead channel is not 'out of limits', it is
    not measurable at all); a failing FINITE value keeps the honest
    OUT OF LIMITS; a pass carries no suffix."""
    assert verdict_detail(False, NAN) == " — NOT MEASURABLE"
    assert verdict_detail(False, 7.75) == " — OUT OF LIMITS"
    assert verdict_detail(True, NAN) == ""
    assert verdict_detail(True, 1.0) == ""


# L4 — THE BLOCK CAP ----------------------------------------------------------------
@law
def l04_block_cap():
    """64 nested block levels parse; the 65th refuses — an
    ArgumentException (catchable, named), never the uncatchable
    StackOverflow the old shape died of."""
    assert block_depth_ok(64) is True
    assert block_depth_ok(65) is False
    assert block_depth_ok(10000) is False      # the hostile file: refused, not crashed


# L5 — THE FLOW CAP --------------------------------------------------------------------
@law
def l05_flow_cap():
    """The SECOND recursion path: `a: {{{...}}}` nests flow maps on ONE
    line — the same 64 cap refuses the 65th brace pair; a one-line
    hostile file is as dead as the 10k-line one."""
    assert flow_depth_ok(64) is True
    assert flow_depth_ok(65) is False
    assert flow_depth_ok(10000) is False


# L6 — HONEST DOCUMENTS NEVER HIT THE CAP -------------------------------------------------
@law
def l06_honest_shapes():
    """A real sequence nests ~4 block levels (steps: -> a step -> its
    expect: -> the pattern) and ~3 flow levels — the cap 64 sits an
    order of magnitude above any honest shape; nothing real is
    refused."""
    sequence_levels = 4      # steps: -> step -> expect: -> contains:
    flow_levels = 3          # a flow map of flow lists of scalars
    assert block_depth_ok(sequence_levels) and sequence_levels * 16 <= MAX_DEPTH
    assert flow_depth_ok(flow_levels) and flow_levels * 16 <= MAX_DEPTH


# L7 — THE REFUSAL IS NAMED -----------------------------------------------------------------
@law
def l07_named_refusal():
    """The refusal carries the cap and the offending line — the
    plain-language law (Scan numbered every line; the message says
    which one sank it)."""
    try:
        parse_block(MAX_DEPTH)
        raised = False
    except ValueError as ex:
        raised = True
        msg = str(ex)
    assert raised
    assert "64" in msg and "hostile or corrupt" in msg
    try:
        parse_flow(MAX_DEPTH)
        raised2 = False
    except ValueError as ex2:
        raised2 = True
        msg2 = str(ex2)
    assert raised2 and "64" in msg2 and "Flow" in msg2


# L8 — THE DEV-PATH LEAK ---------------------------------------------------------------------
@law
def l08_the_leak():
    """The old fallback leaked the developer's own path
    (D:/Projech_OcsFFT/git3/sdk/python) into the user's notebook —
    wrong on every other machine and a tell of where the developer
    works; the new fallback contains no drive letter and no machine
    path."""
    old = sdk_hint_old(None)
    assert "D:/Projech_OcsFFT" in old and "git3" in old
    new = sdk_hint_new(None)
    assert "D:" not in new and "D:/" not in new
    assert "git3" not in new
    # R594 audit: this used to end in `or True`, and for good reason --
    # it could never pass. It tested "no colons at all" as a proxy for
    # "no leaked drive path", but the legitimate hint says "# TODO:" and
    # "e.g.:", and the whitelist stripped those WORDS while leaving their
    # colons. The law being defended is that the hint must not leak the
    # developer's own absolute path, so test exactly that instead.
    import re as _re
    leak = _re.search(r"[A-Za-z]:[\\/]", new)
    assert leak is None, "the hint leaks an absolute drive path: %r" % (leak and leak.group(0))
    assert "Projech_OcsFFT" not in new and "git3" not in new and "git4" not in new
    # no absolute-looking path (a drive root or a leading /)
    for token in new.split('"'):
        if token.startswith("/") or (len(token) > 1 and token[1] == ":"):
            assert token.startswith("<"), token


# L9 — THE FALLBACK STAYS ACTIONABLE ------------------------------------------------------------
@law
def l09_actionable():
    """The TODO names WHAT to do (point sys.path at the SDK folder) with
    a PLACEHOLDER — actionable without pretending to know the user's
    disk (the doc comment's own law: 'never a guessed path'); the
    found-SDK case keeps emitting the machine's own TRUE path."""
    new = sdk_hint_new(None)
    assert "TODO" in new and "sys.path.insert" in new and "SDK" in new
    assert "<your-checkout>" in new           # a placeholder, not a guess
    found = sdk_hint_new("C:/Users/bench/enf/sdk/python")
    assert found == 'sys.path.insert(0, "C:/Users/bench/enf/sdk/python")   # the enf SDK'


# L10 — THE ROUND'S ADJUDICATION ------------------------------------------------------------------
@law
def l10_adjudication():
    """S17a2-04 (the report step's absolute/UNC write) is deferred —
    his own fix ends 'or with user confirmation', a UX decision a
    Core round cannot take alone; S17a2-05 (acquire is synthetic) is
    a capability gap, not a bug; S17a2-08 (ScriptHost) is net472-only
    surface with thread-abort semantics — its own round if ever. The
    trio closes the S17a2 P3s that are pure Core."""
    deferred = {"S17a2-04": "user-confirmation UX", "S17a2-05": "capability gap",
                "S17a2-08": "net472-only + thread semantics"}
    fixed = {"S17a2-06": "R95", "S17a2-07": "R95", "S17a2-09": "R95"}
    assert len(fixed) == 3 and all(v == "R95" for v in fixed.values())
    assert len(deferred) == 3 and all(deferred.values())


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
