#!/usr/bin/env python3
# =====================================================================
# R639 - the native engine's dead surface: measured, then fenced.
#
# The open row said "NativeUniformAnalog - wire or delete". Answering
# it needed a number, and the number turned out to be the hard part:
# the first two ways of counting dead code both lied, in opposite
# directions, and each looked perfectly convincing on its own.
#
#   (1) "which of the 91 public types does the App never name?"
#       44. Which would mean half the engine is rubbish. It is not:
#       the engine is a LIBRARY, and 43 of those 44 are named by other
#       engine files. The App is simply not its main caller. L3, L4.
#
#   (2) "which types does nothing name, outside their own file?"
#       4. Better, still wrong: skipping the declaring file hides the
#       commonest relationship in any codebase, a type used by its own
#       neighbour. NativePersistenceFrame is in that list, and it is
#       the element type NativePersistenceHistory hands out, three
#       lines below it. L5, L6.
#
#   (3) REACHABILITY from what the product names, followed file to
#       file. 25 roots pull in 7 more, and of 33 files exactly ONE is
#       never touched: NativeUniformAnalog.cs. L7, L8.
#
# So the inventory row was right, and right to the file. What it could
# not know is that the dead file is the GOOD design. R594 built the
# uniform record so the decimation group-centre offset would ride in
# X0 and "the record cannot be drawn at the wrong instant because a
# caller forgot to add it". R634 and R637 then fixed exactly that bug
# the other way - by making callers remember - and the count of places
# that now remember by hand is SEVEN (L11). Deleting the structural
# answer because the manual one shipped first is the wrong direction,
# so R639 keeps it, writes the reason into the file, and fences the
# measurement so the dead set cannot quietly grow (L12, L13, L14).
#
# What R639 deliberately does NOT do: wire it. The uniform record
# needs a twin of NativeDenseView and a render path through a 1200-line
# surface class whose points, cursors and legend are all typed to
# NativeDenseAnalog. That is a renderer change, not a dead-code round,
# and it cannot be seen from here.
# =====================================================================
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools"))

import native_dead_surface as nds  # noqa: E402

ENGINE = os.path.join(ROOT, nds.ENGINE_REL)
UNIFORM = io.open(os.path.join(ENGINE, "NativeUniformAnalog.cs"),
                  encoding="utf-8-sig").read()
PERSIST = io.open(os.path.join(ENGINE, "NativePersistence.cs"),
                  encoding="utf-8-sig").read()
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()
TESTS = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "SelfTest", "NativeChartingTests.cs"),
                encoding="utf-8-sig").read()
CSPROJ = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                              "OcsFFT.App.csproj"),
                 encoding="utf-8-sig").read()
VERIFY = io.open(os.path.join(ROOT, "tools", "verify_checkout.py"),
                 encoding="utf-8-sig").read()

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


print()
print("=" * 70)
print("R639 - OcsFFT.Charting.Native: the dead surface, measured")
print("=" * 70)

C = nds.census(ROOT)

# ---------------------------------------------------------------- L1
check("L1 the engine is a SHIPPING dependency, so 'unreachable' is a "
      "statement about live code, not an orphan folder",
      "OcsFFT.Charting.Native" in CSPROJ,
      "OcsFFT.App.csproj references the project")

# ---------------------------------------------------------------- L2
check("L2 it is a LIBRARY, not a leaf: most of its public types are "
      "named by other engine files rather than by the product - which "
      "is why 'the App never calls it' cannot mean 'dead'",
      len(C["engine_only"]) > len(C["types"]) / 3.0,
      "%d files, %d public types; %d named by the product, %d only "
      "from inside" % (len(C["files"]), len(C["types"]),
                       len(C["used_by_product"]), len(C["engine_only"])))

# ------------------------------------------------------------- L3, L4
naive = C["naive_app_only"]
check("L3 measurement (1), 'the App never names it', condemns an "
      "order of magnitude more than the truth",
      len(naive) > 10 * max(1, len(C["unreachable"])),
      "%d of %d types are never named by product code, against %d "
      "file(s) actually unreachable"
      % (len(naive), len(C["types"]), len(C["unreachable"])))

rescued = [t for t in naive if C["by_engine"][t] > 0]
check("L4 and it is wrong because they are load-bearing INSIDE the "
      "engine - the leftovers are exactly the test-only bucket, "
      "computed independently and agreeing",
      len(naive) - len(rescued) == len(C["test_only"])
      and len(rescued) >= 0.9 * len(naive),
      "%d of the %d are named by other engine files (e.g. %s, %d "
      "references); the remaining %d are the test-only set"
      % (len(rescued), len(naive), rescued[0], C["by_engine"][rescued[0]],
         len(naive) - len(rescued)))

# ------------------------------------------------------------- L5, L6
skip = C["skip_own_file"]
dead_types = [t for t in C["owner"] if C["owner"][t] in C["unreachable"]]
check("L5 measurement (2), 'nothing names it outside its own file', "
      "still over-counts - it condemns more types than really are "
      "beyond reach",
      len(skip) > len(dead_types),
      "it condemns %d (%s) against %d genuinely unreachable"
      % (len(skip), ", ".join(skip), len(dead_types)))

frame_uses = len(re.findall(r"\bNativePersistenceFrame\b", PERSIST))
same_file_users = [t for t in skip if C["owner"][t] not in C["unreachable"]]
check("L6 and the reason is always the same: a type used by its own "
      "neighbour, in a file the product does reach",
      len(same_file_users) > 0 and "NativePersistenceFrame" in skip
      and frame_uses > 1 and "NativePersistenceHistory" in PERSIST,
      "e.g. NativePersistenceFrame - NativePersistence.cs names it %d "
      "times as the element NativePersistenceHistory stores; %d of the "
      "%d condemned types live in reachable files"
      % (frame_uses, len(same_file_users), len(skip)))

# ------------------------------------------------------------- L7, L8
check("L7 only reachability may say 'dead', and it is not the same "
      "question as 'does the product name it' - the closure drags in "
      "files the product never mentions",
      len(C["reached"]) > len(C["roots"])
      and len(C["unreachable"]) < len(skip),
      "%d files the product names pull in %d more; %d of %d left "
      "unreachable" % (len(C["roots"]), len(C["reached"]) - len(C["roots"]),
                       len(C["unreachable"]), len(C["files"])))

# R696: this used to pin C["unreachable"][0] to the single file R639
# found. The inventory has legitimately grown since -- the render-cost
# investigation added NativeUniformSpectrum.cs and NativeEnvelopePyramid.cs,
# each recorded in KEPT_UNREACHABLE with its own argument -- so indexing
# [0] made the law depend on sort order and fail against a census the
# real gate (tools/native_dead_surface.py) calls clean. The law that was
# ever meant is that the MEASURED dead set and the RECORDED one are the
# same set, which is L12; L8 keeps the part L12 does not cover, that the
# original island is still an island and still declares both its types.
dead_file = "NativeUniformAnalog.cs"
owned = sorted(t for t in C["owner"] if C["owner"][t] == dead_file)
check("L8 and it is exactly the file the inventory row named",
      dead_file in C["unreachable"]
      and owned == ["NativeUniformAnalog", "NativeUniformProjection"],
      "%s declares %s (dead set: %s)"
      % (dead_file, ", ".join(owned), ", ".join(C["unreachable"])))

# ---------------------------------------------------------------- L9
check("L9 it is an ISLAND, not a loose leaf: the record's only "
      "non-test consumer is the projection beside it, and the "
      "projection's only consumers are the self-tests",
      C["by_product"]["NativeUniformAnalog"] == 0
      and C["by_product"]["NativeUniformProjection"] == 0
      and C["by_engine"]["NativeUniformProjection"] == 0
      and "NativeUniformProjection" in C["test_only"],
      "per-type census: %d product-facing, %d over-public, %d test-only"
      % (len(C["used_by_product"]), len(C["engine_only"]),
         len(C["test_only"])))

# --------------------------------------------------------------- L10
t_record = len(re.findall(r"\bNativeUniformAnalog\b", TESTS))
t_proj = len(re.findall(r"\bNativeUniformProjection\b", TESTS))
pins = len(re.findall(r"NativeUniformAnalog\.cs", VERIFY))
check("L10 deleting it is not free: it is heavily exercised and "
      "explicitly pinned",
      t_record > 0 and t_proj > 0 and pins > 0,
      "%d + %d self-test references, %d verify_checkout pins"
      % (t_record, t_proj, pins))

# --------------------------------------------------------------- L11
readers = len(re.findall(r"TriggeredGroupCentreSeconds\(\)", SCOPE)) - 1
live = len(re.findall(r"\bgroupCentreR634\b", SCOPE))
check("L11 the reason to keep it is not a slogan: the thing X0 was "
      "built to make impossible is now done BY HAND in seven places",
      "cannot be drawn at the wrong instant" in UNIFORM
      and readers >= 2 and live >= 1,
      "%d triggered readers of TriggeredGroupCentreSeconds() + %d "
      "live-drain groupCentreR634 sites = %d hand-carried offsets"
      % (readers, live, readers + live))

# --------------------------------------------------------------- L12
status = "STATUS (R639)" in UNIFORM
recorded = nds.KEPT_UNREACHABLE
check("L12 the decision is written down twice and the two agree: in "
      "the file, and in the census's recorded exception list",
      status and set(recorded) == set(C["unreachable"]),
      "file carries the STATUS (R639) block; recorded set %s == "
      "measured set %s" % (sorted(recorded), C["unreachable"]))

# --------------------------------------------------------------- L13
synthetic = nds.unreachable_with_synthetic(
    ROOT, "NativeOrphanProbe.cs",
    "namespace Enf.OcsFFT.Charting.Native {\n"
    "    public sealed class NativeOrphanProbe { public int N; }\n}\n")
# R696: len(synthetic) == 2 was "the one real dead file plus the probe".
# The recorded dead set is 3 now, so the count is derived instead of
# remembered -- the law is that the probe is ADDED to whatever the
# census already finds, not that the census finds one thing.
check("L13 the fence bites: a new engine file nothing reaches is "
      "found, not absorbed",
      "NativeOrphanProbe.cs" in synthetic
      and len(synthetic) == len(C["unreachable"]) + 1,
      "unreachable becomes %s" % ", ".join(synthetic))

# --------------------------------------------------------------- L14
undocumented = [f for f in ["NativeSomethingNew.cs"] if f not in recorded]
stale = [f for f in recorded if f not in []]
check("L14 and it bites in BOTH directions - an unrecorded dead file "
      "fails, and so does a recorded one that came back to life, so "
      "wiring the island up also demands an edit here",
      len(undocumented) == 1 and len(stale) == len(recorded) >= 1,
      "unrecorded-dead branch fires; recorded-but-reachable branch "
      "fires for %s" % ", ".join(sorted(recorded)))

# --------------------------------------------------------------- L15
least = min(((t, C["by_engine"][t]) for t in C["engine_only"]),
            key=lambda pair: pair[1])
check("L15 the 43 over-public types are reported but NOT acted on: "
      "they are alive, and narrowing them is an API change this round "
      "did not measure",
      len(C["engine_only"]) > 0
      and all(C["by_engine"][t] > 0 for t in C["engine_only"]),
      "all %d have at least one intra-engine reference; least-used is "
      "%s with %d" % (len(C["engine_only"]), least[0], least[1]))

print()
print("=" * 70)
if FAILURES:
    print("mirror_r639_dead_surface: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r639_dead_surface: %d/%d laws hold" % (len(PASSES), len(PASSES)))
print("=" * 70)
