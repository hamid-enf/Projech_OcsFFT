# R140 mirror -- the harness-scope census, born from the bench's first
# compiler verdict (CS0246 x4): the R128 cards in MeasurementTests
# constructed R20ScriptedFiniteSource, a PRIVATE NESTED helper owned by
# TriggerTests -- invisible to grep-based authoring (the name and its
# constructor exist), illegal to the compiler (private scope). The
# sandbox battery has no compiler, so this census is the mechanical
# substitute: in the multi-class SelfTest files, every private nested
# helper class may be used ONLY inside its owning top-level class's
# region. Owner regions are taken from the file's uniform layout
# (top-level classes at 4-space indent, nested helpers at 8) -- the
# census prints every offender so a false positive is adjudicable.
#
# Also pinned here: the R140 repair shape -- R20ScriptedFiniteSource
# promoted to ONE namespace-level internal class, with the end-of-data
# tail clamp its shared life needs (the original body never clamped
# by the remaining samples; every existing card was argued clear of
# the tail, so the clamp is unobservable to them and removes the trap
# for the next consumer).
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


TOP = re.compile(r"^    (?:internal|public|private)?\s*(?:static\s+|sealed\s+|abstract\s+|partial\s+)*class\s+(\w+)")
NESTED_PRIVATE = re.compile(r"^        private\s+(?:sealed\s+|static\s+|abstract\s+)*class\s+(\w+)")


def census(rel):
    path = os.path.join(ROOT, rel)
    with open(path, encoding="utf-8-sig") as f:
        lines = f.read().split("\n")
    owners = []  # (start_line_1based, name)
    for i, ln in enumerate(lines, 1):
        m = TOP.match(ln)
        if m:
            owners.append((i, m.group(1)))
    if not owners:
        return ["no top-level classes found in %s (the census is blind)" % rel]
    regions = []
    for j, (start, name) in enumerate(owners):
        end = owners[j + 1][0] - 1 if j + 1 < len(owners) else len(lines)
        regions.append((start, end, name))

    def owner_of(line):
        for start, end, name in regions:
            if start <= line <= end:
                return name
        return None

    problems = []
    helpers = []
    for i, ln in enumerate(lines, 1):
        m = NESTED_PRIVATE.match(ln)
        if m:
            helpers.append((m.group(1), i, owner_of(i)))
    # comment-stripped text per line for use counting (a name inside a
    # // comment is prose, not a use)
    code_lines = []
    for ln in lines:
        cut = ln.find("//")
        code_lines.append(ln if cut < 0 else ln[:cut])
    from collections import defaultdict
    declaring = defaultdict(set)   # name -> owners declaring their own
    for hname, decl, owner in helpers:
        declaring[hname].add(owner)
    for hname, decl, owner in helpers:
        pat = re.compile(r"\b" + re.escape(hname) + r"\b")
        for i, ln in enumerate(code_lines, 1):
            if pat.search(ln) and owner_of(i) not in declaring[hname]:
                problems.append("%s: private helper %s (declared in %s, line %d) "
                                "used at line %d (owner: %s)" % (rel, hname, owner, decl, i, owner_of(i)))
    return problems


for rel in ("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
            "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs"):
    probs = census(rel)
    check("census %s: no private nested helper is used outside its owner class"
          % os.path.basename(rel), not probs, "; ".join(probs[:6]))

cases_path = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
with open(cases_path, encoding="utf-8-sig") as f:
    cases = f.read()

decl = re.findall(r"(?m)^    internal sealed class R20ScriptedFiniteSource : ISampleSource$", cases)
check("R20ScriptedFiniteSource is declared exactly once, namespace-level internal",
      len(decl) == 1, "found %d" % len(decl))
check("no private nested R20ScriptedFiniteSource remains",
      "private sealed class R20ScriptedFiniteSource" not in cases)
check("the promoted Generate clamps by the remaining samples (the tail law)",
      "_samples.Length - _pos" in cases)
uses = len(re.findall(r"new R20ScriptedFiniteSource\(", cases))
check("all five constructions still present (1x R20 TriggerTests + 4x R128 MeasurementTests)",
      uses == 5, "found %d" % uses)

print()
print("R140 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
sys.exit(1 if fails else 0)
