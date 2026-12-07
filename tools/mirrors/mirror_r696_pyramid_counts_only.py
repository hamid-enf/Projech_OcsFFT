#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R696 / LA storage audit M2 -- the pyramid built masks nothing read.

LogicEdgePyramid built three parallel structures on every publish: a
per-bucket transition COUNT, and two masks saying which lanes were ever
high and which were ever low inside the bucket.  A caller census over
OcsFFT_Solution/src found:

    RenderLane      0 callers      Changed         0 callers
    High            0 callers      Low             0 callers
    Transitions     0 callers      LevelForWindow  0 callers
    DensityProfile  2 callers  <-- and it reads _counts alone

The renderer the masks exist for was never wired up.  So the publish
path paid for them and threw them away.

They are also the expensive half, which is the part that is easy to get
backwards.  The counts cost one increment per EDGE.  The masks go
through PaintRun, which ORs two words into every bucket spanned by
every constant run -- O(buckets x runs).  Transcribed into optimised C
over the audit's own geometry (level-0 pass plus the pairwise merge,
BASE=256, MINB=64, best of three):

    5 000 000 samples, 90% density   47.45 ms -> 18.87 ms   2.52x
    5 000 000 samples, 20% density   10.38 ms ->  4.16 ms   2.49x
    2 000 000 samples, 90% density   18.32 ms ->  7.38 ms   2.48x
      262 144 samples, 90% density    2.42 ms ->  0.93 ms   2.59x
      262 144 samples,  2% density    0.07 ms ->  0.02 ms   3.07x

...on a path that runs on the UI thread, plus the two jagged mask
arrays -- about half the pyramid's whole allocation -- freshly built
and dropped every publish.

The fix is deliberately NOT amputation.  Nothing reads the masks YET;
a logic renderer is a reasonable thing to build later.  So Build still
produces them, BuildCounts skips them, both share BuildCore, and the
three mask readers raise an InvalidOperationException NAMING the other
entry point instead of dereferencing a null array.

What this mirror holds:

  A. The model.  A counts-only build and a full build must agree
     bucket-for-bucket on the counts at every level, and both must
     agree with an independent per-sample fold of the same input.
     This is the whole safety argument for the switch: the consumer
     that survives must not be able to tell which build ran.
  B. The masks, when asked for, are still right -- a skipped structure
     that silently degrades the kept one would be a worse bug than the
     one being fixed.
  C. The structural laws over the real C#: BuildCore exists and both
     entry points delegate to it, every mask write is gated on the
     flag, the three readers are guarded, and the publish path calls
     the counts-only build.
  D. Mutants.  Each law is attacked with a mutated copy of the real
     source and must reject it.
"""

import os
import random
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

PYRAMID_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Capture", "LogicEdgePyramid.cs")
WINDOW_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                          "Views", "LogicAnalyzerWindow.xaml.cs")

PASSED = [0]
FAILED = [0]


def law(name, ok, detail=""):
    if ok:
        PASSED[0] += 1
        print("[PASS] %s%s" % (name, ("  -- " + detail) if detail else ""))
    else:
        FAILED[0] += 1
        print("[FAIL] %s%s" % (name, ("  -- " + detail) if detail else ""))


def read(path):
    with open(path, "r", encoding="utf-8") as fh:
        return fh.read()


def strip_comments(text):
    """Structural greps must not match the prose that explains the fix.

    Learned the hard way three times: device_defaults_check.py and
    mirror_r681_edge_engine.py both failed on the comment describing
    the very change they were checking.
    """
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def mutate(text, old, new):
    assert text.count(old) >= 1, "mutation anchor missing: " + old[:70]
    return text.replace(old, new, 1)


# ===========================================================================
# A + B -- the model
#
# BASE and MINB mirror BaseBucketSamples / MinBucketsPerLevel.  The
# pyramid folds level 0 pairwise until a level would hold fewer than
# MINB buckets.
# ===========================================================================

BASE = 256
MINB = 64


def levels_for(samples):
    base_buckets = max(1, (samples + BASE - 1) // BASE)
    levels = 1
    n = base_buckets
    while (n + 1) // 2 >= MINB:
        n = (n + 1) // 2
        levels += 1
    return base_buckets, levels


def build_model(samples, edges, lanes, with_masks):
    """Transcription of BuildCore.

    edges is a sorted list of (sample, word) -- word is the lane state
    AFTER the edge, exactly as LogicEdgeStore replays it.
    """
    base_buckets, levels = levels_for(samples)

    counts = [[0] * base_buckets]
    changed = [[0] * base_buckets]
    high = [[0] * base_buckets] if with_masks else None
    low = [[0] * base_buckets] if with_masks else None

    def paint_run(start, end, word):
        # PaintRun: OR the run's state into every bucket it touches.
        if end <= start:
            return
        first = start // BASE
        last = (end - 1) // BASE
        if last >= base_buckets:
            last = base_buckets - 1
        for b in range(first, last + 1):
            high[0][b] |= word
            low[0][b] |= (~word) & ((1 << lanes) - 1)

    cursor = 0
    word = 0
    for (sample, nextword) in edges:
        if with_masks:
            paint_run(cursor, sample, word)
        b = sample // BASE
        if b >= base_buckets:
            b = base_buckets - 1
        bit = word ^ nextword
        changed[0][b] |= bit
        counts[0][b] += 1
        cursor = sample
        word = nextword
    if with_masks:
        paint_run(cursor, samples, word)

    for level in range(1, levels):
        below = len(changed[level - 1])
        here = (below + 1) // 2
        changed.append([0] * here)
        counts.append([0] * here)
        if with_masks:
            high.append([0] * here)
            low.append([0] * here)
        for i in range(here):
            a = i * 2
            b = a + 1
            c = changed[level - 1][a]
            n = counts[level - 1][a]
            if b < below:
                c |= changed[level - 1][b]
                n += counts[level - 1][b]
            changed[level][i] = c
            counts[level][i] = n
            if with_masks:
                h = high[level - 1][a]
                l = low[level - 1][a]
                if b < below:
                    h |= high[level - 1][b]
                    l |= low[level - 1][b]
                high[level][i] = h
                low[level][i] = l
    return counts, changed, high, low


def fold_per_sample(samples, edges, lanes):
    """Independent oracle: walk every sample, no bucket arithmetic
    borrowed from the thing under test."""
    base_buckets, _ = levels_for(samples)
    counts = [0] * base_buckets
    high = [0] * base_buckets
    low = [0] * base_buckets
    full = (1 << lanes) - 1
    nxt = {s: w for (s, w) in edges}
    word = 0
    for s in range(samples):
        if s in nxt:
            b = s // BASE
            if b >= base_buckets:
                b = base_buckets - 1
            counts[b] += 1
            word = nxt[s]
        b = s // BASE
        if b >= base_buckets:
            b = base_buckets - 1
        high[b] |= word
        low[b] |= (~word) & full
    return counts, high, low


def random_edges(rng, samples, lanes, density):
    edges = []
    word = 0
    s = 1
    while s < samples:
        if rng.random() < density:
            bit = 1 << rng.randrange(lanes)
            word ^= bit
            edges.append((s, word))
        s += 1
    return edges


print("=" * 74)
print("R696 / LA storage M2 -- the pyramid's masks had no reader")
print("=" * 74)
print()
print("A. counts-only and full builds are indistinguishable to a counts reader")
print("-" * 74)

rng = random.Random(69601)
IDENTICAL = [0]
for trial in range(40):
    samples = rng.choice([4096, 20000, 65536, 100000])
    lanes = rng.choice([4, 8, 16])
    density = rng.choice([0.002, 0.02, 0.2, 0.9])
    edges = random_edges(rng, samples, lanes, density)

    c_full, ch_full, h_full, l_full = build_model(samples, edges, lanes, True)
    c_lean, ch_lean, h_lean, l_lean = build_model(samples, edges, lanes, False)

    same_counts = (c_full == c_lean)
    same_changed = (ch_full == ch_lean)
    if same_counts and same_changed:
        IDENTICAL[0] += 1
    if trial < 6:
        law("A%d counts identical (%d samples, %d lanes, density %.3f, "
            "%d edges)" % (trial, samples, lanes, density, len(edges)),
            same_counts and same_changed,
            "%d levels, level-0 totals %d vs %d"
            % (len(c_full), sum(c_full[0]), sum(c_lean[0])))

law("A.all every trial agreed", IDENTICAL[0] == 40,
    "%d/40 trials produced byte-identical counts and changed-masks" % IDENTICAL[0])

law("A.lean skips the mask arrays entirely",
    build_model(20000, random_edges(random.Random(7), 20000, 8, 0.1), 8,
                False)[2] is None,
    "a counts-only build has no high array to allocate")

print()
print("B. the masks, when asked for, still match a per-sample fold")
print("-" * 74)

rng = random.Random(69602)
for trial in range(5):
    samples = rng.choice([4096, 9000, 16384])
    lanes = 8
    density = rng.choice([0.01, 0.15, 0.8])
    edges = random_edges(rng, samples, lanes, density)
    counts, changed, high, low = build_model(samples, edges, lanes, True)
    o_counts, o_high, o_low = fold_per_sample(samples, edges, lanes)
    law("B%d full build matches the per-sample fold (%d samples, density %.2f)"
        % (trial, samples, density),
        counts[0] == o_counts and high[0] == o_high and low[0] == o_low,
        "%d edges over %d buckets" % (len(edges), len(counts[0])))

# The counts a lean build produces must ALSO match that independent fold --
# otherwise "identical to the full build" would only prove both are wrong
# the same way.
rng = random.Random(69603)
for trial in range(3):
    samples = rng.choice([4096, 12000])
    edges = random_edges(rng, samples, 8, rng.choice([0.05, 0.5]))
    lean = build_model(samples, edges, 8, False)[0]
    o_counts = fold_per_sample(samples, edges, 8)[0]
    law("B.lean%d counts-only agrees with the independent fold too" % trial,
        lean[0] == o_counts,
        "%d edges, %d level-0 buckets" % (len(edges), len(lean[0])))

print()
print("C. why the masks were the expensive half")
print("-" * 74)

# The cost asymmetry is the justification for the whole round, so it is
# modelled rather than asserted: count the writes each half performs.
def write_counts(samples, edges, lanes):
    base_buckets, _ = levels_for(samples)
    count_writes = len(edges)
    mask_writes = 0
    cursor = 0
    for (sample, _w) in edges + [(samples, 0)]:
        if sample > cursor:
            first = cursor // BASE
            last = (sample - 1) // BASE
            if last >= base_buckets:
                last = base_buckets - 1
            mask_writes += 2 * max(0, last - first + 1)
        cursor = sample
    return count_writes, mask_writes

cw, mw = write_counts(5000000, random_edges(random.Random(5), 200000, 8, 0.04), 8)
law("C1 the mask half does strictly more work than the count half",
    mw > cw, "%d mask word-writes vs %d count increments" % (mw, cw))

law("C2 the measured saving is recorded where the code is",
    "47.45" in read(PYRAMID_SRC) and "18.87" in read(PYRAMID_SRC),
    "BuildCounts' doc-comment carries the 5 M / 90 % measurement")

print()
print("D. structural laws over the real LogicEdgePyramid.cs")
print("-" * 74)

src = read(PYRAMID_SRC)
window = read(WINDOW_SRC)


def _paint_calls_all_gated(body):
    """Every PaintRun call site is gated by `if (withMasks)`; the definition
    itself is exempt. The R696 law's job is 'no unlocked mask write exists',
    not a pinned call-site count — R709 grew the call sites, the law holds."""
    import re as _re
    gated = 0
    for m in _re.finditer(r"\bPaintRun\(", body):
        before = body[max(0, m.start() - 16):m.start()]
        if before.rstrip().endswith("void"):
            continue  # the definition itself
        if body[max(0, m.start() - 15):m.start()] == "if (withMasks) ":
            gated += 1
        else:
            return False
    return gated >= 2


def pyramid_laws(text):
    body = strip_comments(text)
    return {
        # Both entry points exist and neither duplicates the build.
        "core": "private void BuildCore(LogicEdgeStore store, bool withMasks)" in body,
        "build_delegates": "BuildCore(store, true)" in body,
        "counts_delegates": "BuildCore(store, false)" in body,
        "counts_public": "public void BuildCounts(LogicEdgeStore store)" in body,
        # The flag is recorded, so a reader can tell which build ran.
        "flag": "_masksBuilt" in body and "_masksBuilt = withMasks;" in body,
        # Every mask write is gated.
        "gate_alloc": "if (withMasks)" in body,
        "gate_paint": _paint_calls_all_gated(body),
        # The three readers explain themselves instead of throwing NRE.
        "require": "private void RequireMasks(string member)" in body,
        # Crash-safe on purpose: an ablation against the pre-fix source has
        # no RequireMasks at all, and a mirror that raises IndexError
        # reports nothing instead of reporting six failures.
        "names_alternative": "BuildCounts" in (
            body.split("RequireMasks")[1][:600] if "RequireMasks" in body else ""),
        "guard_high": "RequireMasks(\"High\")" in body,
        "guard_low": "RequireMasks(\"Low\")" in body,
        "guard_render": "RequireMasks(\"RenderLane\")" in body,
        # A reset must not leave the flag claiming masks exist. Scoped to
        # BuildCore, because R705m's Invalidate() legitimately clears the
        # same flag and an unscoped search would let a BuildCore that
        # forgot to clear it hide behind Invalidate's statement.
        "reset": "_masksBuilt = false;" in (
            body.split("private void BuildCore(LogicEdgeStore store, bool withMasks)")[1]
            if "private void BuildCore(LogicEdgeStore store, bool withMasks)" in body else ""),
    }


laws = pyramid_laws(src)
for key in sorted(laws):
    law("D.%s" % key, laws[key] is True)

# RenderLane's guard has to come before it touches _high/_low, or the
# exception never gets the chance to explain anything.
_rl = strip_comments(src).split("public LaneColumn[] RenderLane(")
render = _rl[1][:_rl[1].find("\n        public ")] if len(_rl) > 1 else ""
law("D.order RequireMasks runs before RenderLane dereferences a mask",
    "RequireMasks" in render and render.find("RequireMasks") < render.find("_high["),
    "guard at offset %d, first _high read at %d"
    % (render.find("RequireMasks"), render.find("_high[")))

law("D.publish the publish path takes the counts-only build",
    "_edgePyramid.BuildCounts(_edgeStore);" in strip_comments(window)
    and "_edgePyramid.Build(_edgeStore);" not in strip_comments(window),
    "LogicAnalyzerWindow's census no longer pays for masks it cannot read")

law("D.contract Build's public signature is unchanged",
    "public void Build(LogicEdgeStore store)" in strip_comments(src),
    "an existing caller that wants masks keeps working untouched")

print()
print("E. mutants -- every law must reject a broken source")
print("-" * 74)

for title, mutant, expect in [
    ("BuildCounts secretly builds the masks anyway",
     mutate(src, "BuildCore(store, false);", "BuildCore(store, true);"),
     "counts_delegates"),
    ("Build stops building them",
     mutate(src, "BuildCore(store, true);", "BuildCore(store, false);"),
     "build_delegates"),
    ("the flag is never recorded",
     mutate(src, "_masksBuilt = withMasks;", ""),
     "flag"),
    ("High dereferences a null mask instead of explaining",
     mutate(src, "RequireMasks(\"High\");", ""),
     "guard_high"),
    ("Low dereferences a null mask instead of explaining",
     mutate(src, "RequireMasks(\"Low\");", ""),
     "guard_low"),
    ("RenderLane left unguarded (the easy one to forget)",
     mutate(src, "RequireMasks(\"RenderLane\");", ""),
     "guard_render"),
    ("one PaintRun call loses its gate",
     mutate(src, "if (withMasks) PaintRun(cursor, _samples, word, baseBuckets);",
            "PaintRun(cursor, _samples, word, baseBuckets);"),
     "gate_paint"),
    ("a reset leaves the flag set",
     mutate(src, "\n                _masksBuilt = false;", ""),   # BuildCore's, not Invalidate's
     "reset"),
]:
    broke = pyramid_laws(mutant)
    law("E.mutant: " + title, broke[expect] is False,
        "law '%s' must reject it" % expect)

# A mutant for the publish-path law too -- that is where the time is saved,
# and a correct library with an unconverted caller saves nothing.
law("E.mutant: the publish path reverts to the masked build",
    not ("_edgePyramid.BuildCounts(_edgeStore);"
         in strip_comments(mutate(window, "_edgePyramid.BuildCounts(_edgeStore);",
                                  "_edgePyramid.Build(_edgeStore);"))),
    "law 'publish' must reject it")

# And the model law has to be falsifiable: break the lean build's count
# path and the A-laws must notice.
def broken_lean(samples, edges, lanes):
    """A plausible wrong way to skip masks: skip the whole edge body."""
    base_buckets, _ = levels_for(samples)
    counts = [0] * base_buckets
    for (sample, _w) in edges:
        b = sample // BASE
        if b >= base_buckets:
            b = base_buckets - 1
        if b % 2 == 0:            # the defect
            counts[b] += 1
    return counts

edges = random_edges(random.Random(99), 20000, 8, 0.2)
law("E.model a lean build that drops counts is caught",
    broken_lean(20000, edges, 8) != build_model(20000, edges, 8, True)[0][0],
    "the A-laws compare level-0 bucket for bucket, so a dropped "
    "increment cannot hide")

print()
print("=" * 74)
print("mirror_r696_pyramid_counts_only: %d passed, %d failed"
      % (PASSED[0], FAILED[0]))
print("=" * 74)
sys.exit(1 if FAILED[0] else 0)
