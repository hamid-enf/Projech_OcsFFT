# -*- coding: utf-8 -*-
"""R642 — the weaker twin, and why a zero-caller count could not decide it.

TriggeredDecimation.GroupCenterOffsetSeconds(int decimFactor) delegated
R591's law but supplied the rate itself:

    DecimationGeometry.GroupCenterOffsetSeconds(
        decimFactor, DecimationGeometry.BoardLowRateGridHz)

R637 looked straight at it, used the other form, and wrote down why: the
raw rate must be DERIVED (output rate x span, R634's refinement) so a
grid that is not the nominal 3700 Hz still lands right. Then it left the
weaker twin in place, public, correctly named, and sitting beside
Plan(). For five rounds it had zero production callers and two
self-tests.

THREE CENSUSES COULD NOT SEE IT. R639 counts TYPES, R640 counts MIRRORS,
R641 counts CONSTANTS - it is a method. And the obvious fourth census,
"public methods nobody calls", also misses it, because the self-tests
call it: on a pure reference count it looks alive. What condemns it is
not that nobody calls it but that no CORRECT caller can want it.

AND THE SAME COUNT NEARLY CONDEMNED THREE METHODS THAT MUST STAY.
ScopeTapHub.FeedChunk, TryFeedChunk and TryFeedTriggeredWindow have zero
callers of any kind - and they are deliberate compatibility surface,
recorded with reasons in mirror_r282u.py, which the battery runs, while
static_checks pins the 3-argument FeedChunk signature as GPT-F14's law.
Deleting them would have broken a live check and undone a recorded
decision. Third round running that a reference count alone gave the
wrong answer, and the first time the thing that saved it was another
tool's record rather than a reading of the code.

THE LAW: the group-centre offset is never computed against the nominal
grid constant. Its rate argument is derived from what the board
reported, at every call site, in the product and in the tests.
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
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


TRIG = src("OcsFFT_Solution/src/OcsFFT.Core/Signals/TriggeredDecimation.cs")
GEOM = src("OcsFFT_Solution/src/OcsFFT.Core/Signals/DecimationGeometry.cs")
SCOPE = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
TESTS = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/TriggeredDecimationTests.cs")
CHECKS = src("tools/static_checks.py")
VERIFY = src("tools/verify_checkout.py")
R282U = src("tools/mirrors/mirror_r282u.py")
HUB = src("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs")

print("=" * 70)
print("mirror_r642_derived_rate_only")
print("=" * 70)

# ---------------------------------------------------------------- L1
check("L1 the weaker twin is gone from the product",
      "GroupCenterOffsetSeconds(int decimFactor)" not in TRIG
      and "TriggeredDecimation.GroupCenterOffsetSeconds" not in SCOPE + TESTS,
      "TriggeredDecimation declares no group-centre offset of its own, "
      "and nothing names one")

# ---------------------------------------------------------------- L2
# Every call of the law, anywhere in the product, and what rate it passes.
ALL = {}
for root, _d, files in os.walk(os.path.join(ROOT, "OcsFFT_Solution", "src")):
    for name in files:
        if name.endswith(".cs"):
            p = os.path.join(root, name)
            ALL[os.path.relpath(p, ROOT)] = io.open(
                p, encoding="utf-8-sig", errors="replace").read()

def arguments_at(text, open_index):
    """Walk the parentheses instead of trusting a regex: a nested call in
    the argument list truncated the first draft of this law."""
    depth, i = 0, open_index
    while i < len(text):
        if text[i] == "(":
            depth += 1
        elif text[i] == ")":
            depth -= 1
            if depth == 0:
                return text[open_index + 1:i]
        i += 1
    return ""


calls, product_calls = [], []
for path, text in sorted(ALL.items()):
    if path.endswith("DecimationGeometry.cs"):
        continue                      # the law's own definition and summary
    flat = re.sub(r"\s+", " ", text)
    for m in re.finditer(r"GroupCenterOffsetSeconds\(", flat):
        args = arguments_at(flat, m.end() - 1).strip()
        if not args or "///" in args:
            continue
        calls.append((path, args))
        if os.sep + "SelfTest" + os.sep not in path.replace("/", os.sep):
            product_calls.append((path, args))
nominal = [c for c in calls if "BoardLowRateGridHz" in c[1]]
check("L2 no call of the law is handed the nominal grid constant - the "
      "rate always comes from what the board reported",
      not nominal and len(calls) >= 4,
      "%d call sites, %d passing the nominal constant" % (len(calls), len(nominal)))

# ---------------------------------------------------------------- L3
derived = [c for c in product_calls if "*" in c[1]]
check("L3 and in the PRODUCT every one of them derives it the same way, "
      "output rate times span, so there is still exactly one arithmetic "
      "(the self-tests may pin a known rate: they are testing the "
      "arithmetic, not consuming it)",
      len(product_calls) >= 2 and len(derived) == len(product_calls),
      "; ".join("%s -> %s" % (os.path.basename(p), a[:46])
                for p, a in product_calls))

# ---------------------------------------------------------------- L4
check("L4 the two witnesses R593 measured survive the deletion unchanged",
      "0.000405405405405" in TESTS and "== 0.0" in TESTS,
      "the 0.405405 ms offset at x4 and the exact zero at x1 are still "
      "asserted")

# ---------------------------------------------------------------- L5
check("L5 and they now exercise the arithmetic the product actually uses, "
      "not the one it refuses",
      "GroupCenterOffsetSeconds(4, 925.0 * 4)" in TESTS
      and "GroupCenterOffsetSeconds(1, 3700.0 * 1)" in TESTS,
      "both witnesses call the law with a DERIVED raw rate")

# ---------------------------------------------------------------- L6
owner = re.search(r"private double TriggeredGroupCentreSeconds\(\)", SCOPE)
readers = len(re.findall(r"TriggeredGroupCentreSeconds\(\)", SCOPE)) - 1
# AMENDED (R664): a FIFTH reader joined -- RedrawTriggeredVertical(), the
# cure for "the vertical knobs were dead in triggered mode". It is the law
# working: a new triggered origin was needed and it CALLED the owner rather
# than re-deriving the arithmetic, which is exactly what this check exists
# to force.
check("L6 R637's single owner is untouched and every triggered origin still "
      "goes through it (four readers at R637, five since R664's "
      "RedrawTriggeredVertical)",
      owner is not None and readers == 5,
      "TriggeredGroupCentreSeconds() declared once, read %d times" % readers)

# ---------------------------------------------------------------- L7
# The twin's name survives in tools/ only as PROSE in round descriptions
# and as this round's absence-pin. If anyone ever asserts its presence,
# that assertion will not sit on a round-description line, and this
# fails. (The first draft of this law ended in "or True" - unfailable -
# and tools/mirror_integrity.py caught it, which is the guard working.)
NEEDLE = "TriggeredDecimation." + "GroupCenterOffsetSeconds"
prose, live = [], []
for n, line in enumerate(CHECKS.splitlines(), 1):
    if NEEDLE in line:
        (prose if line.strip().startswith('("R') else live).append(n)
check("L7 nothing live ever required the twin - in the battery its name "
      "survives only inside round descriptions, which is why five "
      "batteries were green without it",
      len(prose) >= 2 and not live,
      "%d prose mentions at lines %s, %d assertions"
      % (len(prose), prose, len(live)))

# ---------------------------------------------------------------- L8
check("L8 and the deletion is pinned the only healthy way for a removed "
      "thing: as an absence",
      "GroupCenterOffsetSeconds(int decimFactor)" in VERIFY,
      "verify_checkout carries it as the absent side of the R642 marker")

# ---------------------------------------------------------------- L9
# The counter-example: zero callers, and they must stay.
trio = ["FeedChunk", "TryFeedChunk", "TryFeedTriggeredWindow"]
recorded = [m for m in trio if '"%s"' % m in R282U]
check("L9 the counter-example that stops the next cleanup: three hub "
      "methods have zero callers of ANY kind and must stay",
      len(recorded) == 3 and all(
          "public static" in HUB and m in HUB for m in trio),
      "all three are declared on the hub and recorded in mirror_r282u as "
      "deliberate compatibility surface")

# ---------------------------------------------------------------- L10
check("L10 and a live check pins one of their signatures, so a reference "
      "count that deleted them would have broken the battery it ran in",
      "public static void FeedChunk(int channel, double[] chunk, ScopeChannel fro"
      in CHECKS and "mirror_r282u" in CHECKS,
      "GPT-F14 pins the 3-argument FeedChunk; the battery runs "
      "mirror_r282u, which carries the exemptions")

# ---------------------------------------------------------------- L11
probe = TRIG.replace(
    "        public static TriggeredDecimationPlan Plan(",
    "        public static double GroupCenterOffsetSeconds(int decimFactor)\n"
    "        {\n"
    "            return DecimationGeometry.GroupCenterOffsetSeconds(\n"
    "                decimFactor, DecimationGeometry.BoardLowRateGridHz);\n"
    "        }\n\n"
    "        public static TriggeredDecimationPlan Plan(", 1)
flat = re.sub(r"\s+", " ", probe)
revived = [m.group(1) for m in
           re.finditer(r"GroupCenterOffsetSeconds\(([^;]{0,120}?)\)", flat)
           if "BoardLowRateGridHz" in m.group(1)]
check("L11 the fence bites: a nominal-grid twin put back is caught by the "
      "rate-argument rule, not by anyone remembering this round",
      len(revived) >= 1,
      "a revived twin is detected by its own argument list")

# ---------------------------------------------------------------- L12
# What the twin would have cost, quantified rather than asserted.
def offset(span, raw):
    return (span - 1) / (2.0 * raw)


rows = []
for span in (4, 37, 74):
    for err in (0.005, 0.01, 0.03):
        raw = 3700.0 * (1.0 + err)
        rows.append((span, err, abs(offset(span, 3700.0) - offset(span, raw))))
worst = max(r[2] for r in rows)
check("L12 and the twin was not harmless-but-redundant: off the nominal "
      "grid it reintroduces a fraction of the very error R593 measured",
      worst > 1e-5,
      "; ".join("x%d at %.1f%% off nominal -> %.4f ms"
                % (s, e * 100, d * 1000.0) for s, e, d in rows[-3:]))

# ---------------------------------------------------------------- L13
check("L13 for scale: R593's measured defect, the one that justified the "
      "whole C05 family, was 0.405405 ms at x4",
      abs(offset(4, 3700.0) * 1000.0 - 0.405405405405) < 1e-9,
      "so a 3 %% grid error at x74 costs %.4f ms, %.0f %% of the defect "
      "the project thought worth fixing"
      % (rows[-1][2] * 1000.0, 100.0 * rows[-1][2] / offset(4, 3700.0)))

# ---------------------------------------------------------------- L14
check("L14 at the nominal grid the two forms agree exactly, which is why "
      "no test ever caught it and why the count could not decide it",
      offset(4, 3700.0) == offset(4, 925.0 * 4),
      "identical to the last bit when the board reports the nominal rate")

# ---------------------------------------------------------------- L15
check("L15 the law pins no inventory: it reads the call sites and judges "
      "their arguments, so new call sites are checked rather than counted",
      "BoardLowRateGridHz" in __doc__ and len(calls) >= 4,
      "%d call sites judged this run, none enumerated in the check"
      % len(calls))

print()
print("=" * 70)
if FAILED:
    print("mirror_r642_derived_rate_only: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r642_derived_rate_only: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
