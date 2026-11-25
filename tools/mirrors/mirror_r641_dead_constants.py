# -*- coding: utf-8 -*-
"""R641 — a constant that outlived its own fix, and two that only look
like it.

The census core is a pure function over {path: text}, so every law below
mutates a COPY in memory. R640 learned why that matters: its first fence
tests patched the real tool and restored it in a finally block, and
three killed runs later the repository carried six stale entries. A
control that touches the repository is a control that can corrupt it.
"""

import io
import os
import re
import sys
import time

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TOOLS = os.path.join(ROOT, "tools")
sys.path.insert(0, TOOLS)
import dead_constants as DC  # noqa: E402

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


print("=" * 70)
print("mirror_r641_dead_constants")
print("=" * 70)

t0 = time.time()
SOURCES = DC.read_sources()
C = DC.census(SOURCES)
elapsed = time.time() - t0

names_dead = [n for _p, _i, n in C["dead"]]
names_interior = [n for _p, _i, n in C["interior"]]
names_recorded = [n for _p, _i, n in C["recorded"]]

# ---------------------------------------------------------------- L1
check("L1 the census answers the question it was asked: of every private "
      "constant, which does nothing",
      len(C["declarations"]) > 100 and not names_dead,
      "%d private const declarations, %d referenced by nobody, %d dead"
      % (len(C["declarations"]), len(C["unused"]), len(names_dead)))

# ---------------------------------------------------------------- L2
all_src = "\n".join(SOURCES.values())
check("L2 the C40 leftover is gone from the product: the cap the P0 was "
      "named for no longer sits in the window it broke",
      "LiveDecodeMaxSamples" not in all_src,
      "no occurrence of LiveDecodeMaxSamples anywhere under src/")

# ---------------------------------------------------------------- L3
verify = src("tools/verify_checkout.py")
logic = src("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
check("L3 and it is gone for the right reason - R603's replacement is "
      "what the repository actually pins",
      "LatestContiguousWithGapContext(LiveDecodeMaxSamples, out liveSeams)"
      in verify and "long wantSpan = LiveDecodeSpanSamples();" in logic,
      "verify_checkout still pins the old call as MUST-BE-ABSENT; the "
      "planned-span call is present in the window")

# ---------------------------------------------------------------- L4
# The original form of this law said "no live check names the
# declaration". That was true for 38 rounds and is deliberately false
# now: R641 pins the name as MUST-BE-ABSENT, which is the only healthy
# way for a check to mention a deleted thing. The law is therefore about
# the DIRECTION of every mention, not their absence.
import mirror_coverage as MC  # noqa: E402

# Built from pieces on purpose: spelled out, this file would match
# its own search and report itself as a mirror demanding the
# constant back.
NEEDLE = "private const int " + "LiveDecode" + "MaxSamples"
MIRRORS = os.path.join(ROOT, "tools", "mirrors")
naming = [f for f in sorted(os.listdir(MIRRORS))
          if f.endswith(".py") and NEEDLE in io.open(
              os.path.join(MIRRORS, f), encoding="utf-8-sig",
              errors="replace").read()]
check("L4 every mention of the declaration now points the same way: the "
      "only mirrors demanding it are retired, and verify_checkout names "
      "it solely to forbid its return",
      all(f in MC.RETIRED for f in naming)
      and ('"%s")' % NEEDLE) in verify,
      "%d mirror(s) still demand it (%s), all RETIRED; verify_checkout "
      "carries it as the absent side of the R641 marker"
      % (len(naming), ", ".join(n.replace("mirror_", "")[:28] for n in naming)))

# ---------------------------------------------------------------- L5
check("L5 the other two unreferenced constants are NOT dead - they are "
      "the interior of a family the code reads as a range",
      sorted(names_interior) == ["SrcScopeCh2", "SrcScopeCh3"],
      "kept: " + ", ".join(sorted(names_interior)))

# ---------------------------------------------------------------- L6
meas = src("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs")
range_tests = [l.strip() for l in meas.split("\n")
               if "SrcScopeCh1" in l and "SrcScopeCh4" in l]
check("L6 and the proof is lines of the source, not an opinion - the "
      "family is read as a range in more than one place",
      len(range_tests) >= 2,
      "%d range tests read the endpoints: %s" % (len(range_tests),
      " | ".join(t[:46] for t in range_tests)))

# ---------------------------------------------------------------- L7
vals = dict(re.findall(
    r"private const int (SrcScopeCh\d)\s*=\s*(\d+);", meas))
check("L7 deleting an interior member would leave an unexplained gap: the "
      "family is exactly consecutive",
      sorted(int(v) for v in vals.values()) == [0, 1, 2, 3],
      "SrcScopeCh1..4 = " + ", ".join(
          "%s=%s" % (k, vals[k]) for k in sorted(vals)))

# ---------------------------------------------------------------- L8
check("L8 the one exemption the source cannot derive is recorded AND "
      "explained where a reader meets it",
      names_recorded == ["WhdrPrepared"]
      and len(DC.RECORDED["WhdrPrepared"]) > 120,
      "WhdrPrepared: R217's total-silence bug, %d characters of reason in "
      "the record and a comment block at the declaration"
      % len(DC.RECORDED["WhdrPrepared"]))

# ---------------------------------------------------------------- L9
stripped = dict(SOURCES)
wave = "OcsFFT_Solution/src/OcsFFT.Core/Audio/WaveOutSpeaker.cs"
stripped[wave] = "\n".join(
    l for l in SOURCES[wave].split("\n")
    if not (l.strip().startswith("//") and "WHDR_PREPARED" in l.upper()
            or l.strip().startswith("//") and "waveOutPrepareHeader" in l
            or l.strip().startswith("//") and "not prepared" in l
            or l.strip().startswith("//") and "after prepare" in l
            or l.strip().startswith("//") and "DONE bit" in l
            or l.strip().startswith("//") and "is set by" in l))
c9 = DC.census(stripped)
check("L9 a recorded exemption whose explanation disappears from the "
      "source stops being exempt - the list cannot outlive its reason",
      "WhdrPrepared" in [n for _p, _i, n in c9["dead"]],
      "with the comment block gone the census calls it dead again")

# ---------------------------------------------------------------- L10
probe = dict(SOURCES)
probe[wave] = SOURCES[wave].replace(
    "        private const uint WhdrDone = 0x1;",
    "        private const uint WhdrDone = 0x1;\n"
    "        private const int R641ProbeOrphan = 7;", 1)
c10 = DC.census(probe)
check("L10 the fence bites: a new private constant nobody references is "
      "reported, not absorbed",
      "R641ProbeOrphan" in [n for _p, _i, n in c10["dead"]],
      "the probe lands in the dead bucket")

# ---------------------------------------------------------------- L11
legit = dict(SOURCES)
legit["OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs"] = \
    meas.replace("        private const int SrcScopeCh4 = 3;",
                 "        private const int SrcScopeCh4 = 3;\n"
                 "        private const int SrcScopeCh5 = 4;\n"
                 "        private const int SrcScopeCh6 = 5;", 1) \
        .replace("src <= SrcScopeCh4", "src <= SrcScopeCh6")
c11 = DC.census(legit)
check("L11 and it does NOT bite a legitimate one: widening the range "
      "keeps the new interior members exempt, so the law costs no false "
      "alarms",
      "SrcScopeCh5" in [n for _p, _i, n in c11["interior"]]
      and not [n for _p, _i, n in c11["dead"]],
      "SrcScopeCh5 is exempted as interior; dead stays empty")

# ---------------------------------------------------------------- L12
norange = dict(SOURCES)
# Every range test, not the first: the first draft of this control
# removed one of the two and the census rightly stayed unconvinced.
norange["OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs"] = \
    "\n".join(("// endpoints removed by the R641 control"
                if ("SrcScopeCh1" in l and "SrcScopeCh4" in l) else l)
               for l in meas.split("\n"))
c12 = DC.census(norange)
check("L12 the exemption is earned by the RANGE TEST, not by the naming "
      "pattern: replace the endpoints with bare numbers and the interior "
      "is dead again",
      {"SrcScopeCh2", "SrcScopeCh3"} <= set(n for _p, _i, n in c12["dead"]),
      "with every endpoint test removed the census condemns both "
      "interiors")

# ---------------------------------------------------------------- L13
gap = dict(SOURCES)
gap["OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs"] = \
    meas.replace("private const int SrcScopeCh3 = 2;",
                 "private const int SrcScopeCh3 = 9;", 1)
c13 = DC.census(gap)
check("L13 and by CONSECUTIVENESS: a family with a hole is not a range, "
      "so its gaps are not interiors",
      "SrcScopeCh3" in [n for _p, _i, n in c13["dead"]],
      "moving SrcScopeCh3 to 9 breaks the run and the census says so")

# ---------------------------------------------------------------- L14
check("L14 the census is cheap enough to stand in a battery that already "
      "runs for forty minutes",
      elapsed < 20.0,
      "full census of %d files in %.1f s (the first draft, one scan per "
      "name, took about a hundred)" % (len(SOURCES), elapsed))

# ---------------------------------------------------------------- L15
tool = src("tools/dead_constants.py")
code_only = re.sub(r'"""(?:.|\n)*?"""', "", tool)
code_only = "\n".join(l for l in code_only.split("\n")
                      if not l.strip().startswith("#"))
pinned = [n for n in ("204", "81") if re.search(r"\b" + n + r"\b", code_only)]
check("L15 the census pins no inventory count - it recomputes, so the "
      "codebase may grow without manufacturing a false regression",
      not pinned,
      "no literal 204/81 survives in the executable part")

print()
print("=" * 70)
if FAILED:
    print("mirror_r641_dead_constants: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r641_dead_constants: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
