# -*- coding: utf-8 -*-
"""R640 — the mirror graveyard, measured and fenced.

The repository's central claim is that each round's mirror IS the
executable spec. That is true only of the mirrors the battery runs. This
checks what happens to the rest, and fences them.

The laws state RELATIONSHIPS and PRINT the counts (R639's lesson): an
inventory nailed into a check is the next false regression the moment
the mirror set grows.
"""

import io
import os
import json
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TOOLS = os.path.join(ROOT, "tools")
MIRRORS = os.path.join(TOOLS, "mirrors")
COVER = os.path.join(TOOLS, "mirror_coverage.py")
CHECKS = os.path.join(TOOLS, "static_checks.py")

# The fence tests prove the census's LOGIC, which needs four mirrors and a
# probe, not the whole corpus: re-censusing 45 mirrors twice cost the
# battery two minutes for nothing. Two that fail, two that pass, all four
# instant.
FENCE_RETIRED = ["mirror_r193_lane_anchor_and_rack_restore.py",
                 "mirror_r193_acquisition_quality_and_la_chart.py"]
FENCE_UNWIRED = ["mirror_manchester_phase_selection.py",
                 "mirror_r174_10_rate_range.py"]

sys.path.insert(0, TOOLS)
import mirror_coverage as MC  # noqa: E402

FAILED = []
TOTAL = [0]


def check(label, ok, detail=""):
    TOTAL[0] += 1
    print(("   [ok]   " if ok else "   [FAIL] ") + label)
    if detail:
        print("          " + detail)
    if not ok:
        FAILED.append(label)


def src(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig",
                   errors="replace").read()


def run_cover():
    done = subprocess.run([sys.executable, COVER], capture_output=True,
                          text=True, timeout=1800, cwd=ROOT)
    return done.returncode, (done.stdout or "") + (done.stderr or "")



def sandbox(extra_retired=None, add_probe=False):
    """Build a throwaway tree whose tools/mirrors is a wall of symlinks to
    the real mirrors, and run a PATCHED COPY of the census inside it.

    The fence tests have to simulate a broken record, and an earlier
    version did that by editing tools/mirror_coverage.py in place and
    restoring it in a finally block. Three killed runs later the real
    file carried six stale probe entries. A control that mutates the
    repository is a control that can corrupt it, so the mutation now
    happens somewhere the repository is not."""
    tmp = tempfile.mkdtemp(prefix="r640_fence_")
    tools = os.path.join(tmp, "tools")
    mirrors = os.path.join(tools, "mirrors")
    os.makedirs(mirrors)
    keep = FENCE_RETIRED + FENCE_UNWIRED + [MC.SELF_MIRROR]
    for name in keep:
        os.symlink(os.path.join(MIRRORS, name), os.path.join(mirrors, name))
    os.symlink(CHECKS, os.path.join(tools, "static_checks.py"))
    body = io.open(COVER, encoding="utf-8").read()
    small = "RETIRED = {\n" + "".join(
        "    %r:\n        \"adjudicated: the superseded single-pass live "
        "decode R603 removed to fix C40.\",\n" % n for n in FENCE_RETIRED)
    if extra_retired:
        small += "    %r:\n        \"injected by the R640 fence test to "\
                 "prove a stale retirement is caught.\",\n" % extra_retired
    small += "}"
    body = re.sub(r"RETIRED = \{.*?\n\}", small, body, count=1, flags=re.S)
    io.open(os.path.join(tools, "mirror_coverage.py"), "w",
            encoding="utf-8").write(body)
    if add_probe:
        io.open(os.path.join(mirrors, "mirror_r640_probe_unrecorded.py"),
                "w", encoding="utf-8").write(
            "import sys\nprint('[FAIL] probe')\nsys.exit(1)\n")
    return tmp, os.path.join(tools, "mirror_coverage.py")


def run_cover_in(path):
    done = subprocess.run([sys.executable, path], capture_output=True,
                          text=True, timeout=1800, cwd=ROOT)
    return done.returncode, (done.stdout or "") + (done.stderr or "")


print("=" * 70)
print("mirror_r640_mirror_coverage")
print("=" * 70)

# One execution of the real census serves every law below: running the
# 45 unrun mirrors twice cost the battery 40 seconds for a second copy
# of the same answer.
_rc, _out = subprocess.run(
    [sys.executable, COVER, "--json"], capture_output=True, text=True,
    timeout=1800, cwd=ROOT), None
CENSUS_RC = _rc.returncode
_line = [l for l in (_rc.stdout or "").split("\n") if l.startswith("JSON ")]
CENSUS = json.loads(_line[0][5:]) if _line else {}

files = CENSUS.get("files", [])
run = CENSUS.get("run", [])
unnamed = [f for f in files if f not in run and f != MC.SELF_MIRROR]
retired = CENSUS.get("retired", [])
unwired = CENSUS.get("unwired", [])
measured_fail = CENSUS.get("measured_fail", [])

# ---------------------------------------------------------------- L1
check("L1 the battery does not run every mirror it owns - the gap is the "
      "whole subject",
      len(unnamed) > 0 and len(run) > 0,
      "%d mirror files on disk, %d named by static_checks.py, %d named by "
      "nobody" % (len(files), len(run), len(unnamed)))

# ---------------------------------------------------------------- L2
check("L2 every mirror sits in exactly one bucket: RUN, UNWIRED or RETIRED",
      len(run) + len(unwired) + len(retired) == len(files)
      and not (set(run) & set(unnamed)),
      "%d + %d + %d = %d" % (len(run), len(unwired), len(retired), len(files)))

check("L2b the census itself exits clean on this tree",
      CENSUS_RC == 0 and CENSUS.get("problems") == [],
      "mirror_coverage.py exit %d; problems=%r; wired_fail=%r"
      % (CENSUS_RC, CENSUS.get("problems"), CENSUS.get("wired_fail")))

# ---------------------------------------------------------------- L3
# The buckets are MEASURED by execution, not declared.
measured = dict((n, n not in measured_fail) for n in unnamed)
check("L3 the retired set is exactly the set that fails when executed - "
      "membership is measured, never asserted",
      sorted(n for n in unnamed if not measured[n]) == sorted(retired),
      "%d of the %d unrun mirrors fail; the record names the same %d"
      % (len([n for n in unnamed if not measured[n]]), len(unnamed),
         len(retired)))

# ---------------------------------------------------------------- L4
check("L4 the other unrun mirrors still pass, so parking them is honest - "
      "and this tool executes them, which is coverage regained",
      all(measured[n] for n in unwired) and len(unwired) > 0,
      "%d unwired mirrors, all passing" % len(unwired))

# ---------------------------------------------------------------- L5
# The contradiction that proves an unrun spec is not merely idle (R603/R698):
# verify_checkout.py pins R603's deleted single-pass call as MUST-BE-ABSENT;
# the R193 mirrors were re-pinned in R698 to PlanLatestContiguousWithGapContext(
# and remain retired after later charting refactoring.
OLD_CALL = "LatestContiguousWithGapContext(LiveDecodeMaxSamples, out liveSeams)"
m193a = src("tools/mirrors/mirror_r193_acquisition_quality_and_la_chart.py")
m193b = src("tools/mirrors/mirror_r193_lane_anchor_and_rack_restore.py")
verify = src("tools/verify_checkout.py")
check("L5 an unrun mirror history ties into living checkout markers: "
      "verify_checkout pins R603's deleted call as MUST-BE-ABSENT while both "
      "R193 mirrors (re-pinned in R698) stay retired",
      OLD_CALL in verify
      and "PlanLatestContiguousWithGapContext(" in m193a
      and "PlanLatestContiguousWithGapContext(" in m193b
      and "mirror_r193_acquisition_quality_and_la_chart.py" in retired
      and "mirror_r193_lane_anchor_and_rack_restore.py" in retired,
      "verify_checkout.py carries the absent-side marker for R603 and both "
      "R193 mirrors stay in RETIRED")

# ---------------------------------------------------------------- L6
logic = src("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
check("L6 and the source settles which of the two is right: the call is "
      "gone, so the marker is correct and the mirrors are wrong",
      OLD_CALL not in logic and "long wantSpan = LiveDecodeSpanSamples();" in logic,
      "the single-pass call is absent; R603's planned-span call is present")

# ---------------------------------------------------------------- L7
scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
waits = re.findall(r"_deviceTeardown\.Wait\(\s*\d+\s*\)", scope)
live_waits = [w for w in waits
              if not re.search(r"//[^\n]*" + re.escape(w),
                               scope)]
m282 = src("tools/mirrors/mirror_r282.py")
check("L7 a retired law can be worse than wrong - it can be a regression "
      "waiting to be obeyed: mirror_r282 S5a demands a 1.5 s teardown wait",
      "_deviceTeardown.Wait(1500)" in m282 and
      not re.search(r"^\s*_deviceTeardown\.Wait\(", scope, re.M),
      "the mirror demands Wait(1500); the close path executes no "
      "_deviceTeardown.Wait at all (%d mention(s), all in comments)"
      % len(waits))

# ---------------------------------------------------------------- L8
check("L8 and the source says why it was removed, so the retirement is a "
      "reading of the code and not a preference",
      "the close path NEVER" in scope and "_deviceTeardown.Wait(5000) froze" in scope,
      "R8-2's comment: the close path never blocks the UI on the board's "
      "teardown")

# ---------------------------------------------------------------- L9
# The fence bites: a failing mirror nobody runs and nobody recorded.
tmp9, cover9 = sandbox(add_probe=True)
try:
    rc, out = run_cover_in(cover9)
finally:
    shutil.rmtree(tmp9, ignore_errors=True)
check("L9 the fence bites: a mirror that nobody runs and nobody recorded "
      "fails the census instead of joining it quietly",
      rc != 0 and "mirror_r640_probe_unrecorded.py" in out,
      "the census exits %d and names the probe" % rc)

# ---------------------------------------------------------------- L10
# ... and in the other direction: a retired mirror that comes back to life.
victim = FENCE_UNWIRED[0]
tmp10, cover10 = sandbox(extra_retired=victim)
try:
    rc2, out2 = run_cover_in(cover10)
finally:
    shutil.rmtree(tmp10, ignore_errors=True)
check("L10 and it bites the other way: a mirror recorded as retired that "
      "starts passing must be delisted, not left asserting a dead reason",
      rc2 != 0 and victim in out2,
      "a passing mirror listed as RETIRED makes the census exit %d" % rc2)

# ---------------------------------------------------------------- L11
missing = [n for n, why in MC.RETIRED.items() if len(why.strip()) < 40]
check("L11 every retirement carries a written reason, long enough to be a "
      "reason and not a shrug",
      not missing,
      "%d retirements, shortest reason %d characters"
      % (len(MC.RETIRED), min(len(w) for w in MC.RETIRED.values())))

# ---------------------------------------------------------------- L12
adj = [n for n, why in MC.RETIRED.items() if why.startswith("adjudicated")]
era = [n for n, why in MC.RETIRED.items() if why.startswith("era-superseded")]
check("L12 and the record separates what was READ from what was merely "
      "dated - a smaller claim, honestly marked",
      len(adj) + len(era) == len(MC.RETIRED) and len(adj) >= 3,
      "%d adjudicated against the current source, %d recorded as "
      "era-superseded and not individually adjudicated" % (len(adj), len(era)))

# ---------------------------------------------------------------- L13
cover_src = src("tools/mirror_coverage.py")
code_only = "\n".join(l for l in cover_src.split("\n")
                      if not l.strip().startswith("#"))
code_only = re.sub(r'"""(?:.|\n)*?"""', "", code_only)
pinned = [n for n in ("318", "273", "45", "32", "13")
          if re.search(r"\b" + n + r"\b", code_only)]
check("L13 the census pins no COUNT - it recomputes every number, so the "
      "engine may grow without manufacturing a false regression",
      not pinned,
      "no literal 318/273/45/32/13 survives in the executable part")

# ---------------------------------------------------------------- L14
inv = src("docs/BUG_INVENTORY_R271.md")
rows = {}
for line in inv.split("\n"):
    m = re.match(r"- \*\*(C4[012]) · (P\d) · (.*?) · ", line)
    if m:
        rows[m.group(1)] = m.group(3) + " · "
stale = [k for k, v in rows.items() if re.search(r"THIS ROUND", v, re.I)]
check("L14 the rows that started this round no longer date themselves "
      "relative to a round that ended 37 rounds ago",
      len(rows) == 3 and not stale,
      "C40/C41/C42 statuses: " + "; ".join(sorted(v.strip(" ·") for v in rows.values())))

# ---------------------------------------------------------------- L15
check("L15 and each names the round that fixed it, so the status token "
      "alone tells the truth a skim-reader will act on",
      all(re.search(r"FIXED-R\d+", v) for v in rows.values()),
      "every one of the three carries a FIXED-Rnnn token")

print()
print("=" * 70)
if FAILED:
    print("mirror_r640_mirror_coverage: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r640_mirror_coverage: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
