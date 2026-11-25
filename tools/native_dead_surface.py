#!/usr/bin/env python3
# =====================================================================
# R639 - the native charting engine's dead surface, measured honestly.
#
# OcsFFT.Charting.Native is the in-progress replacement for SciChart.
# The App references it (OcsFFT.App.csproj) and drives it from the
# Native Chart Lab window, so "unused" here never means "abandoned
# project" - it means a corner of the engine that nothing outside the
# self-tests can currently reach.
#
# THREE WAYS TO COUNT, TWO OF THEM WRONG. This module exists because
# the obvious measurements both lie, and they lie in opposite
# directions:
#
#   (1) "which public types does the App never name?"  -> 44 of 91.
#       WRONG, and wrong by a factor of ten. The engine is a library;
#       most of its types are named by OTHER ENGINE FILES, not by the
#       consumer. A type the App never mentions is usually load-bearing.
#
#   (2) "which types does nothing name, ignoring their own file?"
#       -> 4 of 91. Also WRONG. Skipping the whole declaring file hides
#       the commonest relationship there is: a type used by its own
#       neighbour. NativePersistenceFrame looks dead that way, but it
#       is the element type NativePersistenceHistory hands out.
#
#   (3) REACHABILITY. Start from the engine files the product actually
#       names, follow references from file to file, and see what the
#       closure never touches. -> 1 file of 33.
#
# Only (3) answers the question that was asked, so only (3) is allowed
# to call anything dead. The per-type split is still reported, because
# "used, but needlessly public" is a real and separate finding (43 of
# them) that this round deliberately does NOT act on.
#
# Reference detection is textual and therefore GENEROUS: a name
# mentioned in a comment counts as a reference. That bias is the safe
# one - this tool can only ever UNDER-report dead code, never invent it.
# =====================================================================
import io
import os
import re

# R674: this used to read "public ..." only, and the tool's own closing
# promise above -- that it "can only ever UNDER-report dead code, never
# invent it" -- was therefore false. A file whose ONLY type is INTERNAL
# declared nothing as far as the census was concerned, so it entered the
# walk owning no types, could never be reached, and was condemned.
# NativeGestureMath.cs has carried internal NativeAxisMath since R596 and
# never exposed the fault, because its public neighbours kept the FILE
# reachable; the first file to be internal all the way through was
# NativeStrokeSink.cs, and the census called it dead on arrival.
# An invisible declaration is not an absent one.
TYPE_DECL = re.compile(
    r"(?:public|internal) (?:sealed |static |abstract |partial |readonly |unsafe )*"
    r"(?:class|struct|enum|interface) ([A-Za-z0-9_]+)")

ENGINE_REL = os.path.join("OcsFFT_Solution", "src", "OcsFFT.Charting.Native")
APP_REL = os.path.join("OcsFFT_Solution", "src", "OcsFFT.App")
SELFTEST = os.sep + "SelfTest" + os.sep

# The recorded, justified exception. A file may sit in the unreachable
# set only if it is named here together with the reason it was kept.
# Growing this list is a deliberate act that must be argued for; the
# static check fails if the measured set and this list disagree in
# either direction, so wiring the island up also demands an edit here.
KEPT_UNREACHABLE = {
    "NativeUniformAnalog.cs":
        "R594's uniform-grid record and its projection. KEPT at R639, not "
        "deleted: it is the STRUCTURAL answer to the C05 bug class - the "
        "group-centre offset lives in X0 so 'the record cannot be drawn at "
        "the wrong instant because a caller forgot to add it'. R634 and "
        "R637 fixed C05 the other way, by making callers remember, which "
        "is why TriggeredGroupCentreSeconds() now needs four readers. "
        "Deleting the better design because the worse one shipped first "
        "would be the wrong direction. Wiring it needs a uniform twin of "
        "NativeDenseView plus a render path, which is a renderer change "
        "and not a dead-code round.",
    "NativeUniformSpectrum.cs":
        "The frequency-domain twin of NativeUniformAnalog, added by the "
        "2026-11-04 render-cost investigation "
        "(docs/RENDER_COST_INVESTIGATION_2026-11-04.md). Same finding, "
        "measured again on the spectrum side: NativeSpectrumSlice takes an "
        "explicit frequencyHz[] array, locates the visible span with two "
        "binary searches and allocates two arrays to return it, while an "
        "FFT spectrum is uniform (f[k] = f0 + k*df) so all three are "
        "avoidable. Its FoldToDevice hands over (buffer, count) instead of "
        "the exact-length array SciChart's IEnumerable Append forces, which "
        "is what puts a 262144-byte pair on the Large Object Heap every "
        "frame per line. UNREACHED ON PURPOSE: that investigation was "
        "scoped to change no product code, and wiring a spectrum record "
        "into the renderer is a renderer change. VisibleBounds was proved "
        "identical to the binary searches it replaces over 4000 random "
        "cases, and again over 4000 cases with an accumulated frequency "
        "array; wiring it up means deleting this entry.",
    "NativeEnvelopePyramid.cs":
        "Dyadic min/max summaries of an analog window, added by the "
        "2026-11-04 scope-bottleneck round "
        "(docs/SCOPE_RENDER_BOTTLENECK_2026-11-04.md). The round that "
        "preceded it measured the scope's hand-off and found fixing it "
        "bought nothing, because the scope's per-frame cost is the "
        "min/max fold over every visible sample - 512 KB per channel per "
        "frame at a 65536-sample window - and fold cost scales with N "
        "while hand-off cost scales with the bucket count. This record "
        "answers the fold: when the bucket grid is a power of two a "
        "bucket IS a stored block, so the frame is a copy of a "
        "precomputed row, measured at 695x the scalar-double fold it "
        "replaces. The dyadic restriction is the whole design and is why "
        "this is not Core/Streams/EnvelopePyramid.cs, which is a general "
        "snapshot primitive with exact half-open boundary queries and gap "
        "tracking (and which its own header says is wired to no "
        "renderer); an unaligned stride of 41 pays 1.3x where an aligned "
        "32 pays 169x. Exactness was proved before the file was written: "
        "38429 blocks across 400 windows and 13 levels each matched a "
        "direct fold of the same samples, and LevelForWidth never "
        "returned a level coarser than the chart over 35 size-by-width "
        "combinations. UNREACHED ON PURPOSE: that investigation was "
        "scoped to change no product code, and giving the scope a "
        "pyramid-backed draw path is a renderer change. Wiring it up "
        "means deleting this entry - and carrying the display-only rule "
        "in its header with it, because the float levels must never "
        "reach a cursor, a measurement, an export or an FFT.",
}


def _read(path):
    return io.open(path, encoding="utf-8-sig", errors="replace").read()


def census(root):
    """Measure the engine three ways. Returns a dict of findings."""
    engine_dir = os.path.join(root, ENGINE_REL)
    app_dir = os.path.join(root, APP_REL)

    files = sorted(f for f in os.listdir(engine_dir) if f.endswith(".cs"))
    text = {}
    owner = {}          # type name -> declaring file
    decl_line = {}      # type name -> 0-based line of its declaration
    for f in files:
        body = _read(os.path.join(engine_dir, f))
        text[f] = body
        for i, line in enumerate(body.splitlines()):
            m = TYPE_DECL.search(line)
            if m:
                owner[m.group(1)] = f
                decl_line[m.group(1)] = i

    product_src, test_src = [], []
    for base, _dirs, names in os.walk(app_dir):
        for n in names:
            if not (n.endswith(".cs") or n.endswith(".xaml")):
                continue
            p = os.path.join(base, n)
            (test_src if SELFTEST in p else product_src).append(_read(p))
    product_text = "\n".join(product_src)
    test_text = "\n".join(test_src)

    def names_in(blob, t):
        return len(re.findall(r"\b" + t + r"\b", blob))

    # --- per-type split, counting the declaring file but never the
    # --- declaration line itself (that is measurement (3)'s honesty
    # --- applied at type granularity).
    by_product, by_tests, by_engine = {}, {}, {}
    for t in owner:
        by_product[t] = names_in(product_text, t)
        by_tests[t] = names_in(test_text, t)
        n = 0
        for f in files:
            for i, line in enumerate(text[f].splitlines()):
                if f == owner[t] and i == decl_line[t]:
                    continue
                n += names_in(line, t)
        by_engine[t] = n

    used_by_product = sorted(t for t in owner if by_product[t] > 0)
    engine_only = sorted(t for t in owner
                         if by_product[t] == 0 and by_engine[t] > 0)
    test_only = sorted(t for t in owner
                       if by_product[t] == 0 and by_engine[t] == 0)

    # --- the measurement that is allowed to say "dead": file-level
    # --- reachability from whatever the product names.
    roots = set()
    for t in owner:
        if by_product[t] > 0:
            roots.add(owner[t])
    edges = {}
    for f in files:
        out = set()
        for t, home in owner.items():
            if home != f and names_in(text[f], t):
                out.add(home)
        edges[f] = out
    reached = set(roots)
    stack = list(roots)
    while stack:
        f = stack.pop()
        for g in edges[f]:
            if g not in reached:
                reached.add(g)
                stack.append(g)
    unreachable = sorted(f for f in files if f not in reached)

    # --- the two discredited measurements, kept so the mirror can prove
    # --- they are wrong rather than merely assert it.
    # measurement (1) exactly as it was first run: "the App never names
    # it" - which is 44 of 91, and ten times the truth.
    naive_app_only = sorted(t for t in owner if by_product[t] == 0)
    skip_own_file = []
    for t in owner:
        if by_product[t] > 0:
            continue
        n = 0
        for f in files:
            if f == owner[t]:
                continue
            n += names_in(text[f], t)
        if n == 0:
            skip_own_file.append(t)

    return {
        "files": files,
        "owner": owner,
        "types": sorted(owner),
        "by_product": by_product,
        "by_tests": by_tests,
        "by_engine": by_engine,
        "used_by_product": used_by_product,
        "engine_only": engine_only,
        "test_only": test_only,
        "roots": sorted(roots),
        "reached": sorted(reached),
        "unreachable": unreachable,
        "edges": edges,
        "naive_app_only": sorted(naive_app_only),
        "skip_own_file": sorted(skip_own_file),
    }


def unreachable_with_synthetic(root, filename, body):
    """Reachability as it would be if one more file existed. Used as a
    live control: a file nothing names must land in the dead set."""
    c = census(root)
    owner = dict(c["owner"])
    engine_dir = os.path.join(root, ENGINE_REL)
    text = {f: _read(os.path.join(engine_dir, f)) for f in c["files"]}
    text[filename] = body
    for m in TYPE_DECL.finditer(body):
        owner[m.group(1)] = filename
    files = sorted(text)
    roots = set(c["roots"])
    edges = {}
    for f in files:
        out = set()
        for t, home in owner.items():
            if home != f and re.search(r"\b" + t + r"\b", text[f]):
                out.add(home)
        edges[f] = out
    reached, stack = set(roots), list(roots)
    while stack:
        f = stack.pop()
        for g in edges[f]:
            if g not in reached:
                reached.add(g)
                stack.append(g)
    return sorted(f for f in files if f not in reached)


def main():
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    c = census(root)
    print("=" * 70)
    print("OcsFFT.Charting.Native - dead surface census (R639)")
    print("=" * 70)
    print("  engine files                      : %d" % len(c["files"]))
    print("  public types                      : %d" % len(c["types"]))
    print()
    print("  per type:")
    print("    named by the product            : %d" % len(c["used_by_product"]))
    print("    engine-internal only (over-public): %d" % len(c["engine_only"]))
    print("    nothing but the self-tests      : %d" % len(c["test_only"]))
    for t in c["test_only"]:
        print("        %-26s %-24s self-tests %d"
              % (t, c["owner"][t], c["by_tests"][t]))
    print()
    print("  reachability from the product (the measurement that counts):")
    print("    engine files the product names  : %d" % len(c["roots"]))
    print("    reachable in the closure        : %d" % len(c["reached"]))
    print("    UNREACHABLE                     : %d" % len(c["unreachable"]))
    for f in c["unreachable"]:
        kept = KEPT_UNREACHABLE.get(f)
        owned = sorted(t for t in c["owner"] if c["owner"][t] == f)
        print("        %s  declares %s" % (f, ", ".join(owned)))
        print("        %s" % ("KEPT: " + kept if kept
                              else "!! NOT RECORDED - argue for it or delete it"))
    print()
    print("  discredited measurements, for contrast:")
    print("    'App never names it'            : %d  (ignores intra-engine use)"
          % len(c["naive_app_only"]))
    print("    'nothing outside its own file'  : %d  (ignores same-file neighbours)"
          % len(c["skip_own_file"]))
    print("=" * 70)
    undocumented = [f for f in c["unreachable"] if f not in KEPT_UNREACHABLE]
    if undocumented:
        print("FAIL: unreachable and unrecorded: %s" % ", ".join(undocumented))
        return 1
    stale = [f for f in KEPT_UNREACHABLE if f not in c["unreachable"]]
    if stale:
        print("FAIL: recorded as dead but now reachable: %s" % ", ".join(stale))
        return 1
    print("OK: the dead surface is exactly what is recorded (%d file%s)."
          % (len(c["unreachable"]), "" if len(c["unreachable"]) == 1 else "s"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
