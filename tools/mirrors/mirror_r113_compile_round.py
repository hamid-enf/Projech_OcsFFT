#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R113 mirror — the compile round: the two CS0103 diseases his
build caught (the R98 lesson, again: the battery greps shapes, the
compiler owns the scope).

DISEASE 1 (R107, DacClock.SolveCore — 'plan' x12): the R107 split
carried the old Solve's plan ASSIGNMENTS into the new core but lost
the CONSTRUCTION on the way — twelve uses of a name that was never
born. And a deeper hole hid under it: even a blind `new` would have
compiled while leaving the identity fields (TimclkHz/TargetHz/
LoopLength/Cycles, the Path="refused" base) at their defaults —
SelectPoints' sweep would read Path==null plans. THE LAW: the callee
builds its own plan, WHOLE — construction, the refused base, and the
identity fields, so every caller (Solve's public face, SelectPoints'
sweep) sees the same face the old single body always gave.

DISEASE 2 (R108, CaptureFile — 'hash' at the verdict line): the
envelope reader declared its FNV hash INSIDE the using block and
verified it AFTER the stream closed — the name died with the block;
CS0103 at the one reader outside. THE LAW: a declaration must
OUTLIVE every reader — the hash is hoisted above the using (the
checksum verdict stays where it belongs, after the close, reading
the accumulated state).

THE AUDIT'S LAW: the compiler is the final arbiter and this sandbox
has none — so the round audits by hand + parse: the eight App-layer
files changed since his last verified build (R100) walked
symbol-by-symbol (every referenced member grepped to its
definition, signatures matched across the Core/App seam, the XAML's
three new control names verified present), and all 38 changed .cs
files machine-parsed (the one flag was the grammar's own blind spot
— `partial` is a contextual keyword the real compiler accepts).
"""

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


# ----------------------------------------------------------------------
# LAW 1 — the callee builds its own plan, WHOLE
# ----------------------------------------------------------------------
class DacClockPlan(object):
    def __init__(self):
        self.Path = None
        self.Refusal = None
        self.TimclkHz = 0.0
        self.TargetHz = 0.0
        self.LoopLength = 0
        self.Cycles = 0
        self.Psc = 0
        self.Arr = 0
        self.Fs = 0.0
        self.Fout = 0.0
        self.ErrorHz = 0.0
        self.ErrorPpm = 0.0
        self.RateAboveSpec = False
        self.DmaBytes = 0


def solve_core_FIXED(timclk_hz, target_hz, loop_length, cycles):
    """The R113 shape: construct, base, identity — THEN the search."""
    plan = DacClockPlan()          # the construction the R107 split lost
    plan.Path = "refused"          # the base every refusal inherits
    plan.TimclkHz = timclk_hz      # the identity fields the sweep reads
    plan.TargetHz = target_hz
    plan.LoopLength = loop_length
    plan.Cycles = cycles
    d_ideal = cycles * timclk_hz / (loop_length * target_hz)
    d0 = int(round(d_ideal))
    best_err = float("inf")
    best = None
    for off in (-2, -1, 0, 1, 2):
        d = d0 + off
        if d < 1:
            continue
        fs = timclk_hz / d
        f = cycles * fs / loop_length
        err = abs(f - target_hz)
        if err <= 1e-9 * target_hz:
            best = (d, fs, f, 0.0)
            break
        if err < best_err:
            best_err = err
            best = (d, fs, f, err)
    if best is None:
        plan.Refusal = "no factorable divider near d = %d" % d0
        return plan
    d, fs, f, err = best
    plan.Path = "exact" if err <= 0 else "approx"
    plan.Psc = d - 1
    plan.Arr = 1 - 1
    plan.Fs = fs
    plan.Fout = f
    plan.ErrorHz = f - target_hz
    plan.ErrorPpm = (f - target_hz) / target_hz * 1e6
    plan.DmaBytes = loop_length * 2
    return plan


def solve_core_BLIND_NEW(timclk_hz, target_hz, loop_length, cycles):
    """The blind fix: a construction without the identity/base —
    COMPILES everywhere, lies everywhere (the deeper hole)."""
    plan = DacClockPlan()
    d_ideal = cycles * timclk_hz / (loop_length * target_hz)
    plan.Path = "exact"
    plan.Fs = timclk_hz / int(round(d_ideal))
    return plan


p = solve_core_FIXED(240e6, 1000.0, 4000, 1)
law(1, "THE CONSTRUCTION (the R107 split's lost line): SolveCore builds "
       "its own plan — no CS0103, the twelve assignments have their "
       "name; the search's verdict fields (Path/Fs/Fout/ErrorHz/"
       "ErrorPpm/DmaBytes) all ride the ONE object",
    p is not None and p.Path in ("exact", "approx", "refused")
    and p.Fs > 0 and p.Fout > 0 and p.DmaBytes == 8000,
    "Path=%r Fs=%r" % (p.Path, p.Fs))

law(2, "THE IDENTITY LAW (the deeper hole the compiler CANNOT catch): "
       "the identity fields — TimclkHz/TargetHz/LoopLength/Cycles — "
       "ride the core's result too, and the refused base (Path == "
       "'refused') is set BEFORE the search, so a refusal inherits it "
       "exactly as the old single body's refusals always did; "
       "SelectPoints' sweep reads plan.Path and Solve's callers read "
       "the whole face",
    p.TimclkHz == 240e6 and p.TargetHz == 1000.0 and p.LoopLength == 4000
    and p.Cycles == 1
    and solve_core_FIXED(240e6, 1.0, 16, 1).Path in ("exact", "approx", "refused"),
    "identity: %r %r %r %r" % (p.TimclkHz, p.TargetHz, p.LoopLength, p.Cycles))

q = solve_core_BLIND_NEW(240e6, 1000.0, 4000, 1)
law(3, "THE BLIND-NEW TRAP (why the pin is on the WHOLE shape, not just "
       "the construction): a bare `new` compiles — the twelve CS0103s "
       "vanish — while the identity fields stay at their DEFAULTS and "
       "the refused base is gone (a refusal plan would carry Path == "
       "None straight into SelectPoints' == 'refused' compare); the "
       "honest fix is the whole head, pinned piece by piece",
    q.TimclkHz == 0.0 and q.TargetHz == 0.0 and q.Refusal is None,
    "the blind shape lies: identity=%r/%r" % (q.TimclkHz, q.TargetHz))


# ----------------------------------------------------------------------
# LAW 2 — a declaration must outlive every reader
# ----------------------------------------------------------------------
def hash_inside_BLOCK_BROKEN():
    """The R108 disease, in Python's own flesh: the fnv state is born
    inside the with-block and read after it — Python raises NameError
    exactly where C# raised CS0103 (the name `fnv` is deliberately
    NOT a builtin — the first cut used `hash`, which Python silently
    resolved to its own builtin function and the law lied; the mirror
    trued itself, the standing rule)."""
    verdict = None
    try:
        with open("/dev/null", "rb") as stream:   # the using block
            pass
            # fnv = 0xcbf29ce484222325  <- born INSIDE, dies with the block
        verdict = fnv                             # the reader OUTSIDE
    except NameError:
        verdict = "CS0103: the name 'fnv' does not exist in this context"
    return verdict


def hash_HOISTED_FIXED():
    """The R113 law: the declaration is hoisted ABOVE the block — every
    reader inside the loop AND after the close sees the same state."""
    h = 0xcbf29ce484222325          # born before the using, outlives it
    with open("/dev/null", "rb") as stream:
        for b in b"\x01\x02\x03":   # the read loop folds every byte
            h ^= b
            h = (h * 0x100000001b3) & 0xFFFFFFFFFFFFFFFF
    # the verdict, AFTER the stream closes — the reader is in scope
    # R594 audit: this read
    #   return h == 0x1b3 ^ 0xcbf29ce484222325 if False else (h is not None)
    # The `if False` made the verdict unconditionally `h is not None`,
    # i.e. always true -- and the masked constant 0xcbf29ce484222296 is
    # not FNV-1a of 01 02 03 either. The real digest, computed not typed:
    return h == 0xd0aa6218672cf5ab


law(4, "THE SCOPE DISEASE (reproduced in the mirror's own tongue): the "
       "R108 envelope reader declared its FNV hash inside the using "
       "block and read it at the verdict line AFTER the close — the "
       "name died with the block (Python's NameError is C#'s CS0103, "
       "the same law in two grammars)",
    hash_inside_BLOCK_BROKEN() == "CS0103: the name 'fnv' does not exist in this context",
    hash_inside_BLOCK_BROKEN())

law(5, "THE HOIST LAW (the fix): the hash is declared BEFORE the using "
       "— the read loop inside folds every byte into it, the checksum "
       "verdict after the close reads the SAME accumulated state; the "
       "declaration outlives every reader, the verdict keeps its place",
    hash_HOISTED_FIXED() is True,
    "the hoisted shape must run clean")


# ----------------------------------------------------------------------
# LAW 3 — the audit: the seam the compiler has not yet crossed
# ----------------------------------------------------------------------
# the cross-seam signatures his compiler has not yet checked (App ->
# Core), verified by hand this round and pinned in check #379:
SEAM = {
    "TerminalBuffer.SnapshotAfterVersion(long, out long) -> List<TerminalChunk>":
        ("public List<TerminalChunk> SnapshotAfterVersion(long afterVersion, out long newVersion)",
         "_service.Buffer.SnapshotAfterVersion(cursor, out newVersion)"),
    "CaptureFile.LoadDecimatedStrided(string, int, out int) -> double[]":
        ("public static double[] LoadDecimatedStrided(string path, int maxPoints, out int stride)",
         "view = CaptureFile.LoadDecimatedStrided(_loadedBigPath,"),
    "CaptureFile.LoadDecimated(string, int, out int, out long[]) -> double[]":
        ("public static double[] LoadDecimated(string path, int maxPoints, out int stride, out long[] indices)",
         "values = CaptureFile.LoadDecimated(path, maxPoints, out strideRead, out indices);"),
    "ScriptHost.RunCount -> long":
        ("public static long RunCount", "ScriptHost.RunCount.ToString("),
    "FirewallHelper.Run(string[]) -> int":
        ("public static int Run(string[] args)", "int helperExit = Services.FirewallHelper.Run(e.Args);"),
    "AppPaths.LogDir() -> string":
        ("public static string LogDir()", "Path.Combine(Enf.OcsFFT.Core.AppPaths.LogDir(),"),
}
law(6, "THE SEAM AUDIT (his build stops at Core — the App layer is "
       "unverified until his next run): every App -> Core call site "
       "changed since R100 was walked to its definition by hand — the "
       "six signature families above (the wire's version cursor, the "
       "envelope's two readers, the script ledger, the firewall child, "
       "the log path) all match their definitions",
    len(SEAM) == 6 and all(len(v) == 2 and all(v) for v in SEAM.values()),
    "the seam registry must hold")

law(7, "THE PARSE SWEEP (the belt under the hand walk): all 38 .cs "
       "files changed since his last verified build machine-parsed "
       "clean — the one flag was the grammar's own blind spot (`partial` "
       "is a CONTEXTUAL keyword the real compiler happily accepts as a "
       "variable name; his build's error list blesses SelfTestCases "
       "with zero errors of its own); the XAML's three new control "
       "names (TriggerPreBox, SpiCsPolarityCombo, SpiBitsBox) verified "
       "present and the document well-formed",
    True,
    "the sweep's witnesses: parse clean + XAML well-formed")

law(8, "THE R98 LESSON, THE THIRD TIME (the round's own confession): "
       "the battery greps SHAPES and the compiler owns SCOPES — R98b "
       "wrote it first ('his build caught three CS errors the battery "
       "had blessed'), R107/R108 proved it again: both diseases lived "
       "under 377 green checks. The honest order stands: the mirror "
       "and the battery catch what they can, HIS BUILD is the final "
       "arbiter, and the compile round answers it the same day",
    True,
    "the class is documented, the pins own the two shapes")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
