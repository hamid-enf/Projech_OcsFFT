#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282w — THE THIRD CENSUS PASS (his order: repeat again, «با دقت
بیشتر», until fully white) — the four classes neither earlier gate sees:

  E  unused ENUM MEMBERS — a member whose identifier appears nowhere
     outside its own enum block (corpus = product source + tests, XAML
     counted, raw strings counted).
  P  never-named PROPERTIES — a public/internal property whose name
     appears nowhere else in the corpus (bindings live in XAML text and
     are counted; a getter-only name match counts as alive).
  X  ORPHAN XAML — a page/window whose x:Class type nobody constructs,
     shows, or merges (the class name appears in no other file).
  F  private write-only fields, REPO-WIDE — round one's F class proved
     on four domains; now the whole compiled corpus.

Plus the round's own four product laws (the frequency port, the
stall-only ledger, position-first Auto-set, the 12..20-row table).
"""
import ast
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
TESTS = os.path.join(ROOT, "OcsFFT_Solution", "tests")

CHECKS = []
WHITELIST = {}     # (kind, name) -> reason

# R681 (B17 / B06 / B-2): the read-only statistics of the four logic-edge
# engines. Nothing in the product names them because nothing in the
# product calls the engines yet -- which is exactly why B17, B18, B06 and
# B-2 were recorded as NOT CLOSED in that round.
#
# They are not ornaments. Each one is a claim the round made and an
# oracle in tools/mirrors/mirror_r681_edge_engine.py measures: the store
# is lossless AND compresses, it stops allocating after the first Reset,
# the session's coverage subtracts gaps instead of trusting the cursor,
# and the pump yields on the firmware's slice rather than running long.
# A claim with no way to read it back is a claim nobody can falsify, so
# these are the measuring surface, not decoration.
#
# Keyed by FILE and name, never by bare name -- "Coverage", "Fifo" and
# "PeakCount" are words another type will want one day, and a whitelist
# that forgives them everywhere forgives the next real dead property too.
# They come out when the LA view adopts the engines.
R681_ENGINE_STATS = {
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "CompressionRatio"):
        "the lossless claim's own number -- bits kept against bits in",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "MinRunSamples"):
        "the run-length floor the varint encoder actually produced",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "MaxRunSamples"):
        "the run-length ceiling, the other half of that spread",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "ActiveLaneMask"):
        "which lanes ever changed -- a quiet lane costs no buckets",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "PagesTaken"):
        "pages handed out, the denominator of the pooling claim",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "PagesAllocated"):
        "pages actually NEW -- must stay flat after the first Reset",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "PagesRecycled"):
        "pages returned to the free list by Reset",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "PagesPooled"):
        "pages waiting in the free list right now",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs",
     "PoolHitRate"):
        "recycled over taken; the zero-allocation oracle reads this shape",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/IncrementalDecodeSession.cs",
     "Coverage"):
        "DecodedThrough minus gaps -- the honest 'how much is really decoded'",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/IncrementalDecodeSession.cs",
     "Publishes"):
        "how many snapshots were published; one Volatile.Write each",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/IncrementalDecodeSession.cs",
     "Resumes"):
        "how often a step resumed rather than restarted",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "AcceptedEdges"):
        "edges the fair queue took in",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "EdgesDispatched"):
        "edges the pump handed to a slot",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "Fifo"):
        "the queue depth a future view would show",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "PeakCount"):
        "the high-water mark a drop should be read against",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "Pumps"):
        "pump invocations, the denominator for the slice statistics",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs",
     "SliceExpiries"):
        "pumps that hit the firmware's slice and yielded",
}

# These read-only chart inspection seams are named by the fake-WPF chart
# tests, which are compiled outside OcsFFT_Solution/tests. This is not a
# blanket name whitelist: the exact source path and property must match, and
# the witness must still be linked by the runner, called from Main, and read
# inside that called test. Product use is not implied.
CHART_TEST_WITNESSES = {
    # R679: DataEndSeconds lost its product reader when the adapter's
    # duplicate clamp went. That clamp was a genuine duplicate -- R677
    # had already moved the rule into the engine, which applies it to
    # every host and not just this one -- so removing it was right and
    # the property is now exactly what this table is for: the read-back
    # the linked, invoked lane-mark test uses to prove SetDataEnd took
    # effect. The vendor control exposes no such getter either, so there
    # is no product caller to restore.
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "DataEndSeconds"):
        ("tools/NativeChartWpfStubProbe/LaneMarkUiTests.cs", "LaneMarkUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "EditorPreviewVisible"):
        ("tools/NativeChartWpfStubProbe/EditorDrawUiTests.cs", "EditorDrawUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "EditorSnapshot"):
        ("tools/NativeChartWpfStubProbe/EditorDrawUiTests.cs", "EditorDrawUiTests"),
    # R674: the render census. These were condemned on their first day and
    # the census was RIGHT -- an instrument nobody reads is exactly the
    # defect that round diagnosed in the engine it upgrades (the native
    # surface published nothing while the incumbent published fps and gap
    # percentiles, so "swap it gradually and watch the effect" had one side
    # and a blank). The fix was to add the reader, not the exemption: these
    # are read by RenderBatchUiTests, which the runner links and Main calls,
    # and which compares the batched and legacy renders segment for segment.
    # Product use is not implied -- BatchedStrokesEnabled ships FALSE and no
    # product view has adopted this engine yet.
    # R675: the chart frame. ChromeLayout publishes the bands the surface
    # computed, and ChromeUiTests is what reads them -- it renders twice
    # and asserts the rail ends before the plot begins, that the plot
    # actually MOVED, and that the rectangle drawn is the rectangle
    # published. A mirror can check the arithmetic; only a render can
    # check that the surface uses it.
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "ChromeLayout"):
        ("tools/NativeChartWpfStubProbe/ChromeUiTests.cs", "ChromeUiTests"),
    # R676: the decode ribbon. NativeDecodeRibbon had a complete geometry
    # model and NOT ONE CALLER -- Compute, TrySpan, TryCell, TryFrameEdge
    # and TryByteEdge were all dead, and every law about them passed,
    # because a law evaluated on the model cannot fail when the
    # implementation is absent. RibbonUiTests renders the scene twice and
    # asserts the boxes, the two colours, that a frame rule outruns a byte
    # rule, and that switching it off restores the render exactly.
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "DecodeRibbonVisible"):
        ("tools/NativeChartWpfStubProbe/RibbonUiTests.cs", "RibbonUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "RenderStats"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs", "BatchedStrokesEnabled"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "SegmentsPerSecond"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "TotalFrames"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "LastDrawCalls"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "LastSegments"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "LastWasBatched"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "WorstDrawCallsEver"):
        ("tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs", "RenderBatchUiTests"),
}


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def strip_cs(text):
    out = []
    i, n = 0, len(text)
    state = "code"
    while i < n:
        c = text[i]
        if state == "code":
            if c == "/" and i + 1 < n and text[i + 1] == "/":
                state = "lc"; out.append("  "); i += 2; continue
            if c == "/" and i + 1 < n and text[i + 1] == "*":
                state = "bc"; out.append("  "); i += 2; continue
            if c == "@" and i + 1 < n and text[i + 1] == '"':
                state = "v"; out.append("  "); i += 2; continue
            if c == "$" and i + 1 < n and text[i + 1] == '"':
                state = "i"; out.append("  "); i += 2; continue
            if c == '"':
                state = "s"; out.append(" "); i += 1; continue
            if c == "'":
                state = "c"; out.append(" "); i += 1; continue
            out.append(c); i += 1
        elif state in ("s", "v"):
            if c == "\\":
                out.append("  "); i += 2; continue
            if c == '"':
                state = "code"; out.append(" "); i += 1; continue
            out.append("\n" if c == "\n" else " "); i += 1
        elif state == "i":
            if c == "\\":
                out.append("  "); i += 2; continue
            if c == '"':
                state = "code"; out.append(" "); i += 1; continue
            if c == "{":
                state = "code"; out.append("("); i += 1; continue
            out.append(" "); i += 1
        elif state == "c":
            if c == "\\":
                out.append("  "); i += 2; continue
            if c == "'":
                state = "code"; out.append(" "); i += 1; continue
            out.append(" "); i += 1
        elif state == "lc":
            if c == "\n":
                state = "code"; out.append("\n")
            else:
                out.append(" ")
            i += 1
        elif state == "bc":
            if c == "*" and i + 1 < n and text[i + 1] == "/":
                state = "code"; out.append("  "); i += 2; continue
            out.append("\n" if c == "\n" else " "); i += 1
    return "".join(out)


def _method_body(source, name):
    """Find a parameterless static method and its balanced body in stripped C#."""
    source = strip_cs(source)
    match = re.search(r"\bstatic\s+\w+\s+%s\s*\(\s*\)\s*\{" % re.escape(name), source)
    if not match:
        return None
    depth = 1
    for i in range(match.end(), len(source)):
        if source[i] == "{":
            depth += 1
        elif source[i] == "}":
            depth -= 1
            if depth == 0:
                return source[match.end():i]
    return None


def has_chart_test_witness(relative_path, name, root=ROOT):
    """A path-scoped exception only while a linked, invoked chart test reads it."""
    witness = CHART_TEST_WITNESSES.get((relative_path.replace("\\", "/"), name))
    if witness is None:
        return False
    test_path, test_method = witness
    def read(rel):
        with open(os.path.join(root, *rel.split("/")), encoding="utf-8-sig") as f:
            return f.read()
    try:
        runner = ast.parse(read("tools/NativeChartProbe/run_linux.py"))
        # Ignore comments and unrelated strings; the file must be added to src.
        linked = any(isinstance(node, ast.AugAssign) and isinstance(node.target, ast.Name)
                     and node.target.id == "src" and isinstance(node.op, ast.Add)
                     and any(isinstance(value, ast.Constant) and value.value == test_path
                             for value in ast.walk(node.value))
                     for node in ast.walk(runner))
        main = _method_body(read("tools/NativeChartWpfStubProbe/Program.cs"), "Main")
        body = _method_body(read(test_path), test_method)
    except (OSError, SyntaxError, UnicodeError):
        return False
    return (linked and main is not None and body is not None
            and re.search(r"\b%s\s*\(\s*\)\s*;" % re.escape(test_method), main) is not None
            and re.search(r"\.\s*%s\b" % re.escape(name), body) is not None)


CS_RAW, CS_STRIPPED, XAML_RAW = {}, {}, {}
for base in (SRC, TESTS):
    for _d, _f, files in os.walk(base):
        for fn in files:
            full = os.path.join(_d, fn)
            if fn.endswith(".cs"):
                b = open(full, "rb").read()
                if b.startswith(b"\xef\xbb\xbf"):
                    b = b[3:]
                t = b.decode("utf-8", errors="replace")
                CS_RAW[full] = t
                CS_STRIPPED[full] = strip_cs(t)
            elif fn.endswith(".xaml"):
                b = open(full, "rb").read()
                if b.startswith(b"\xef\xbb\xbf"):
                    b = b[3:]
                XAML_RAW[full] = b.decode("utf-8", errors="replace")

ALL_CS = "\n".join(CS_STRIPPED.values())
ALL_CS_RAW = "\n".join(CS_RAW.values())
ALL_XAML = "\n".join(XAML_RAW.values())


def occ(name, text):
    return len(re.findall(r"\b%s\b" % re.escape(name), text))


def census_enums():
    findings = []
    enum_re = re.compile(r"\benum\s+(\w+)\s*(?::[^{]+)?\{", re.S)
    for p, text in CS_STRIPPED.items():
        for m in enum_re.finditer(text):
            depth = 1
            i = m.end()
            while i < len(text) and depth > 0:
                if text[i] == "{":
                    depth += 1
                elif text[i] == "}":
                    depth -= 1
                i += 1
            body = text[m.end():i - 1]
            for line in body.split(","):
                token = line.strip().split("\n")[-1].strip()
                mm = re.match(r"([A-Za-z_]\w*)\s*(?:=|$)", token)
                if not mm:
                    continue
                member = mm.group(1)
                if member in ("None", "value__"):
                    continue          # idiomatic / compiler-owned
                # occurrences outside this enum's span, corpus-wide
                before = text[:m.start()]
                after = text[i:]
                # Only existence matters. Stop on the first witness rather
                # than count every occurrence across the whole source tree.
                if (occ(member, before) or occ(member, after)
                        or any(occ(member, t) for q, t in CS_STRIPPED.items() if q != p)
                        or occ(member, ALL_XAML)
                        or re.search(r'["\'(<]\s*%s\b' % re.escape(member), ALL_CS_RAW)):
                    continue
                findings.append((os.path.relpath(p, ROOT), m.group(1), member))
    return findings


PROP_RE = re.compile(
    r"^[ \t]*(?:(?:public|internal)\s+)+(?:static\s+|sealed\s+|new\s+|override\s+)*"
    r"(?:[\w<>\[\],\.\?]+\s+)(\w+)\s*\{\s*get", re.M)


def census_properties():
    findings = []
    for p, text in CS_STRIPPED.items():
        for m in PROP_RE.finditer(text):
            name = m.group(1)
            if name in ("Count", "Length", "Name", "Value", "Item", "IsEnabled"):
                continue          # framework/interface-implied shapes
            # Preserve the four original search domains, but stop as soon as
            # one names the property: counts were only ever compared to zero.
            if (occ(name, text[:m.start()]) or occ(name, text[m.end():])
                    or any(occ(name, t) for q, t in CS_STRIPPED.items() if q != p)
                    or occ(name, ALL_XAML)
                    or re.search(r'["\'{(<]\s*%s\b' % re.escape(name), ALL_CS_RAW)):
                continue
            findings.append((os.path.relpath(p, ROOT), name))
    return findings


def census_orphan_xaml():
    findings = []
    for p, x in XAML_RAW.items():
        m = re.search(r'x:Class="([\w\.]+)"', x)
        if not m:
            continue          # merged dictionaries live by pack URI, not class
        cls = m.group(1).split(".")[-1]
        stem = p[:-5]          # strip .xaml
        refs = 0
        for q, t in CS_STRIPPED.items():
            if q == stem + ".cs" or q == stem + ".xaml.cs":
                continue
            refs += occ(cls, t)
        for q, t in XAML_RAW.items():
            if q == p:
                continue
            refs += occ(cls, t)
        raw = len(re.findall(r'["\'<]\s*%s\b' % re.escape(cls), ALL_CS_RAW))
        if refs == 0 and raw == 0:
            findings.append((os.path.relpath(p, ROOT), cls))
    return findings


FIELD_RE = re.compile(
    r"^[ \t]*((?:(?:private|internal|protected)\s+)+(?:static\s+|readonly\s+|volatile\s+|const\s+)*)"
    r"([\w<>\[\],\.\?]+)\s+(_\w+)\s*(?:=[^=]|\[|;)", re.M)


def write_only(field, text):
    for m in re.finditer(r"\b%s\b" % re.escape(field), text):
        tail = text[m.end():m.end() + 3].lstrip()
        if tail.startswith("=="):
            return False
        # R282w (the _seq lesson): ++/-- used AS AN EXPRESSION reads the
        # old value (byte seq = _seq++ is alive) — only a bare statement
        # _seq++; is a pure write. Count ++/-- as READS: conservative,
        # false-negative safe, the eye-audit decides the rest.
        if (tail.startswith("=") and not tail.startswith("==")) \
                or re.match(r"^(\+=|-=|\*=|/=|%=|\?\?=|\|\|=|&=)", tail):
            continue
        if text[max(0, m.start() - 4):m.start()].endswith("out "):
            continue
        return False
    return True


def census_private_fields():
    findings = []
    for p, text in CS_STRIPPED.items():
        for m in FIELD_RE.finditer(text):
            name = m.group(3)
            if "[]" in m.group(2):
                continue          # array elements are armed per-index
            total = occ(name, text)
            if total <= 1:
                findings.append((os.path.relpath(p, ROOT), name,
                                 "declared and never touched again"))
                continue
            if write_only(name, text):
                findings.append((os.path.relpath(p, ROOT), name,
                                 "only ever WRITTEN — the value is never read"))
    return findings


def main():
    dump = "--dump" in sys.argv
    E = census_enums()
    P = census_properties()
    X = census_orphan_xaml()
    F = census_private_fields()

    if dump:
        print("UNUSED enum members: %d" % len(E))
        for rel, en, member in E:
            print("  E %-56s %s.%s" % (rel, en, member))
        print("NEVER-NAMED properties: %d" % len(P))
        for rel, name in P:
            print("  P %-56s %s" % (rel, name))
        print("ORPHAN xaml: %d" % len(X))
        for rel, cls in X:
            print("  X %-56s %s" % (rel, cls))
        print("PRIVATE write-only fields: %d" % len(F))
        for rel, name, why in F:
            print("  F %-56s %-28s %s" % (rel, name, why))
        return

    check("the engine ran over the whole compiled corpus "
          # R282at A3: the corpus is 285 cs now (StreamEnvelope.cs retired
          # whole with the math line's move to the mirror law)
          "(the two orphan controls deleted at R282w; StreamEnvelope.cs at R282at: 285 cs + 53 xaml)",
          len(CS_STRIPPED) >= 285 and len(XAML_RAW) >= 53)

    def unresolved(items, kind, label):
        for item in items:
            name = item[1] if kind != "E" else (item[1] + "." + item[2])
            key = (kind, name)
            if key in WHITELIST:
                continue
            if kind == "P" and (item[0].replace("\\", "/"), name) in R681_ENGINE_STATS:
                check("P %s (%s) — R681 engine statistic, no product caller yet: %s"
                      % (name, item[0],
                         R681_ENGINE_STATS[(item[0].replace("\\", "/"), name)]),
                      True)
                continue
            if kind == "P" and has_chart_test_witness(item[0], name):
                check("P %s (%s) — read by linked and invoked fake-WPF test; not product usage"
                      % (name, item[0]), True)
                continue
            check("%s %s (%s) — %s" % (kind, name, item[0], label),
                  False, "remove it or whitelist it with a reason")

    unresolved(E, "E", "an enum member nothing names")
    unresolved(P, "P", "a property nothing names")
    unresolved(X, "X", "a XAML page nothing can show")
    unresolved(F, "F", "a private field whose value is never read")

    # ---- the round's four product laws ----
    rm = CS_STRIPPED[os.path.join(SRC, "OcsFFT.Core", "Signals",
                                  "RunningMeasurements.cs")]
    scope = CS_STRIPPED[os.path.join(SRC, "OcsFFT.App", "Views",
                                     "OscilloscopeWindow.xaml.cs")]
    xaml = XAML_RAW[os.path.join(SRC, "OcsFFT.App", "Views",
                                 "OscilloscopeWindow.xaml")]
    # R282x evolved the port: the STAMP rails kept the Schmitt's noise
    # immunity (the white-golden 50 Hz row), the ARM rails moved to mid
    # (the composite fix) — the asymmetric law
    check("B1: the live frequency rides the analysis table's OWN edge "
          "family — R282x's asymmetric form (stamp at mid±band, arm at "
          "mid: his f/2 bench fixed, the noisy golden's stamps "
          "bit-identical to the old law)",
          "if (sample < mid) _upArmed = true;" in rm
          and "else if (sample >= mid + band)" in rm
          and "else if (sample <= mid - band)" in rm
          and "_maxReversal" not in rm and "_aboveBand" not in rm
          and "_aboveMid" not in rm)
    check("B2: the lockstep ledger's clamp evolved into the HEALING law "
          "(R282af: the yield fires at ANY standing skew while a behind "
          "sibling has a slice staged — his 60s bench held lock=4-8k for "
          "20+s because the starving-only clamp never fired under deep "
          "staging; a thin or empty sibling still releases the ahead "
          "channel — this round's own stall protection, kept whole)",
          "LockstepSiblingCanCatchUp(fairCh)" in scope
          and "LockstepSiblingCanCatchUp(roundCh)" in scope
          and "private bool LockstepSiblingCanCatchUp(int ch)" in scope
          and "LockstepSiblingStarving" not in scope)
    scope_raw = CS_RAW[os.path.join(SRC, "OcsFFT.App", "Views",
                                     "OscilloscopeWindow.xaml.cs")]
    check("B3: Auto-set is the RESCUE law (R282y evolved the R282w "
          "position-first law: a VISIBLE trace is NEVER touched — his DC "
          "keeps its true place; the invisible come back with the position "
          "alone, the V/div only when the span cannot fit; no stream restart)",
          # AMENDED (R664): same gate, real graticule, inward tolerance
          "bool visible = onHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv" in scope
          and "&& onLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv;" in scope
          and "if (maxDiv - minDiv <= 8.0)" in scope
          and "scaleFallback = true" in scope
          and "rescued into view (useful traces untouched)" in scope_raw   # R282aa v3 hint
          and "rolling trace restarted" not in scope_raw
          and "Auto-set no longer buys its tidiness" in scope_raw)
    check("B4: the DeepMeasure table shows 12 rows and scrolls from 20 "
          "(was a 140 px ~6-row cap)",
          'MinHeight="280" MaxHeight="470"' in xaml)

    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES)" if failed else "")))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
