# R142 mirror -- SelfTest runner reachability, censused before the
# bench's first run. The failure class: a test class that compiles
# perfectly but is never registered in SelfTest.RunAll -- invisible
# to the compiler, and the suite would report a FALSE GREEN while
# whole card families never execute. (The dual class -- registered
# but undeclared -- is the compiler's; the census asserts it too for
# symmetry.) Laws: every runnable class in SelfTestCases.cs is
# registered exactly once; the four cross-file registrations resolve
# to real declarations; every campaign-era marker (R125..R139 cards)
# sits inside a REGISTERED owner; the App's external registrations
# resolve; and RunCase's honesty shape stands (a crashing case is a
# loud UNCAUGHT Fail, never silence).
import os
import re
import sys
from collections import Counter

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


RUNNER_REL = "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs"
CASES_REL = "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs"
runner = read(RUNNER_REL)
case_lines = read(CASES_REL).split("\n")

# ---- the runner side ----------------------------------------------------------
registrations = re.findall(r"RunCase\(\s*\"[^\"]*\"\s*,\s*(\w+)\.Run\s*\)", runner)
registered = set(registrations)
dups = sorted(n for n, c in Counter(registrations).items() if c > 1)
check("the runner registers %d case classes, each exactly once" % len(registrations),
      len(registrations) >= 160 and not dups, "dups: %s" % dups)

# ---- the cases side --------------------------------------------------------------
TOP = re.compile(r"^    (?:internal|public|private)?\s*(?:static\s+|sealed\s+|abstract\s+|partial\s+)*class\s+(\w+)")
RUNSIG = re.compile(r"(?:public|internal)\s+static\s+void\s+Run\s*\(\s*\)")
owners = [(i, m.group(1)) for i, l in enumerate(case_lines, 1) if (m := TOP.match(l))]


def owner_of(line):
    cur = None
    for s, n in owners:
        if s <= line:
            cur = n
        else:
            break
    return cur


runnable = sorted({owner_of(i) for i, l in enumerate(case_lines, 1) if RUNSIG.search(l)} - {None})
stranded = [n for n in runnable if n not in registered]
check("every runnable case class in SelfTestCases.cs (%d) is registered -- none stranded"
      % len(runnable), not stranded, "stranded: %s" % stranded)

# registered-but-not-in-this-file must still resolve to a declaration in Core
core_text = ""
for dirpath, _d, files in os.walk(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")):
    for fn in files:
        if fn.endswith(".cs"):
            core_text += read(os.path.relpath(os.path.join(dirpath, fn), ROOT))
cross_file = sorted(n for n in registered if n not in runnable)
unresolved = [n for n in cross_file if not re.search(r"class %s\b" % re.escape(n), core_text)]
check("the %d cross-file registrations resolve to real Core declarations %s"
      % (len(cross_file), cross_file), not unresolved, "unresolved: %s" % unresolved)

# ---- campaign markers sit in registered owners -------------------------------------
MARK = re.compile(r"\bR1(?:2[5-9]|3[0-9])\b|\bmirror_r13\d\b")
rounds_found = set()
bad_owners = Counter()
for i, l in enumerate(case_lines, 1):
    m = MARK.search(l)
    if m:
        rounds_found.add(m.group(0))
        if owner_of(i) not in registered:
            bad_owners[owner_of(i)] += 1
card_rounds = {"R125", "R126", "R127", "R128", "R129", "R130", "R131", "R132",
               "R133", "R135", "R136", "R137", "R138"}
missing_rounds = sorted(r for r in card_rounds if r not in rounds_found)
check("every campaign round's cards sit inside REGISTERED owners (no false-green)",
      not bad_owners and not missing_rounds,
      "bad owners: %s; rounds without markers: %s" % (dict(bad_owners), missing_rounds))

# ---- the App's external registrations resolve -----------------------------------------
app_cs = read("OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs")
externals = sorted(set(re.findall(r"(\w+SelfTest)\.Run\b", app_cs)))
src_text = ""
for proj in ("OcsFFT.Licensing", "OcsFFT.Transport", "OcsFFT.Charting"):
    base = os.path.join(ROOT, "OcsFFT_Solution", "src", proj)
    for dirpath, _d, files in os.walk(base):
        for fn in files:
            if fn.endswith(".cs"):
                src_text += read(os.path.relpath(os.path.join(dirpath, fn), ROOT))
unresolved_ext = [n for n in externals if not re.search(r"class %s\b" % re.escape(n), src_text)]
check("the App's external SelfTest registrations resolve %s" % externals,
      bool(externals) and not unresolved_ext, "unresolved: %s" % unresolved_ext)

# ---- RunCase honesty ----------------------------------------------------------------------
check("a crashing case is a loud UNCAUGHT Fail (never a silent pass); sectionless too",
      'Fail("UNCAUGHT in " + name, ex.ToString());' in runner
      and '"UNCAUGHT — sectionless case: " + name' in runner)

print()
print("R142 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
sys.exit(1 if fails else 0)
