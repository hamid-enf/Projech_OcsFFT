#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282v — THE SECOND CENSUS PASS (his order: repeat «با دقت بیشتر
تا زمانی که خروجی کاملا سفید نشده» — round one swept his four domains;
this pass goes REPO-WIDE and DEEPER, with the three classes round one
could not see:

  T  TRANSITIVE dead methods — a method referenced ONLY by other dead
     methods is dead too (round one could only see the first hop). The
     engine runs a fixpoint: methods whose references all sit inside
     dead spans join the dead set, until nothing new dies.
  C  dead CLASSES — a type nobody names outside its own span (XAML
     wiring counted: x:Class, local:, views:, DataType, StaticResource).
  R  broken or dead RESOURCE KEYS — a {DynamicResource K}/{StaticResource
     K} with no x:Key="K" anywhere (UI text that can never apply — his
     «کدهایی که اعمال نمیشن» in the UI's own language), and an x:Key
     nobody uses (raw .cs strings counted — Resources["K"] lives in a
     literal).

The four domains of round one stay under their own permanent gate
(check #174 / mirror_r282u); this pass covers the WHOLE product source
(287 .cs + 55 .xaml) and becomes the second permanent gate.
"""
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

CHECKS = []
WHITELIST = {}     # (kind, name) -> reason

# CAP-M15: these public compatibility wrappers are intentionally retained for
# callers outside the app's compiled corpus. ProducerChecks and HubChecks in
# tools/MsoFreshCaptureProbe exercise them on guarded and unguarded runs. Keep
# the exception tied to the exact product file and method, not just its name.
TAP_COMPAT_METHODS = {
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "FeedChunk"):
        "legacy feed is refused on a guarded run; synthetic hub regressions exercise it",
    # CAP-M19: retained guarded compatibility feeds are exercised by
    # ProducerChecks; unlike the new APIs, their epoch is observed at feed.
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "TryFeedChunk"):
        "guarded rolling compatibility feed; ProducerChecks exercises it",
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "TryFeedTriggeredWindow"):
        "guarded triggered compatibility feed; ProducerChecks exercises it",
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "RunStopped"):
        "legacy stop is refused on a guarded run; synthetic hub regressions exercise it",
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "SetProvenance"):
        "legacy provenance is refused on a guarded run; synthetic hub regressions exercise it",
    ("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs", "SetStreamRate"):
        "legacy rate is refused on a guarded run; synthetic hub regressions exercise it",
}


# Public direct-read API remains available to callers outside the scanned
# product tree. LogicRecordIntegrityProbe exercises success and status errors.
# Exact kind/path/name only; do not exempt unrelated dead code.
PUBLIC_COMPAT_METHODS = {
    # ------------------------------------------------------------------
    # R606: the decode transport glue has NO CALLER YET, and the census is
    # right to say so. Both halves of the reason are worth recording,
    # because the second one is a decision and not an oversight:
    #
    #  1. THE FIRMWARE HANDLER DOES NOT EXIST. enf_ctl.c does not yet
    #     answer 0x24/0x25/0x26. A board flashed today replies
    #     ST_BAD_CMD, which this layer turns into an honest "host decode"
    #     sentence. Wiring a caller would exercise the fallback and
    #     nothing else.
    #
    #  2. THE OBVIOUS CALL SITE WOULD BE A REGRESSION. The natural place
    #     is LogicAnalyzerWindow.DescribeDecodeOffload, which runs on the
    #     UI thread every time the readout refreshes. QueryDecodeCaps
    #     issues a SERIAL COMMAND and blocks for up to CommandTimeoutMs.
    #     Putting a blocking link round-trip in a readout path would
    #     freeze the window on every settings change - in a round whose
    #     subject is performance. It needs an async or cached-at-connect
    #     path, which is its own piece of work.
    #
    # These stay whitelisted until the firmware handler lands; at that
    # point the caller arrives with it and these five lines come out.
    # See docs/HARDWARE_DECODE_R603.md §17.4.
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs", "QueryDecodeCaps"):
        "R606 transport glue; no caller until enf_ctl.c answers 0x24 (see HARDWARE_DECODE_R603.md §17.4)",
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs", "ConfigureDecode"):
        "R606 transport glue; no caller until enf_ctl.c answers 0x25",
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs", "ReadDecodeFrames"):
        "R606 transport glue; no caller until enf_ctl.c answers 0x26",
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs", "DrainDecodeFrames"):
        "R606 transport glue; the drain loop over ReadDecodeFrames, same gate",
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs", "LaneByte"):
        "R606 transport glue; the LANE_NONE 0xFF/-1 conversion ConfigureDecode uses",
    ("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs", "ReadLogicBlock"):
        "public direct logic block read, independently exercised by LogicRecordIntegrityProbe",
    # R526 preserves the voltage-only public wrapper for external callers;
    # the product now uses the generic-value API for math traces. Its refusal
    # of a math reference and analog compatibility are exercised by the
    # separately compiled MsoPhysicalMathProbe UI fixture.
    ("OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs", "TryGetVoltageCursors"):
        "public voltage-only compatibility wrapper; MsoPhysicalMathProbe exercises analog and math references",
    # R511: public fault-recovery diagnostics are intentionally available to
    # external callers before Reset discards retained samples. The compiled
    # product census cannot see the probe's reflection-based consumers; the
    # actual Core SignalPairIntegrityProbe exercises both paths and failures.
    ("OcsFFT_Solution/src/OcsFFT.Core/Signals/DualChannelSource.cs", "SnapshotPendingA"):
        "public retained-A diagnostic; SignalPairIntegrityProbe verifies values",
    ("OcsFFT_Solution/src/OcsFFT.Core/Signals/DualChannelSource.cs", "SnapshotPendingB"):
        "public retained-B diagnostic; SignalPairIntegrityProbe verifies values",
    # R674: the one-line render census, for a bench log or a paste into an
    # issue -- the figure set the incumbent FpsMeter publishes, in the same
    # order and the same InvariantCulture. No product view has adopted this
    # engine yet, so there is deliberately no product caller; the separately
    # compiled NativeChartProbe RenderStatsTests exercises its figures and
    # pins the culture (a decimal comma would make two benches disagree
    # about a number neither of them changed).
    ("OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeRenderStats.cs", "CensusLine"):
        "R674 one-line render census for bench logs; RenderStatsTests exercises its figures and culture",
    # ------------------------------------------------------------------
    # R681 (B17 / B18 / B06 / B-2): the four logic-edge engines have NO
    # PRODUCTION CALLER, and the census is right to say so. This is not
    # an oversight being papered over -- it is the reason all six of
    # those rows were recorded as NOT CLOSED in the same round. An
    # engine nobody calls is a proven engine, not a finished row.
    #
    # They are not unexercised. Each is modelled and oracled by
    # tools/mirrors/mirror_r681_edge_engine.py (156 laws), which
    # reconstructs the store sample-by-sample, proves the pyramid merge
    # is an exact set union rather than an average, feeds the session in
    # six pieces and compares against one whole pass, and starves the
    # scheduler to prove its fairness is not vacuous. Six static laws in
    # tools/static_checks.py pin the same properties in the C# itself.
    #
    # These lines come out when the LA view adopts the engines; that
    # work is the rest of B17/B18/B06/B-2, not this round.
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs", "Reconstruct"):
        "R681 B17 engine; no product caller yet (mirror_r681_edge_engine proves it lossless)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgePyramid.cs", "BucketSamples"):
        "R681 B18 engine; no product caller yet (the level/bucket arithmetic its render uses)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgePyramid.cs", "LevelForWindow"):
        "R681 B18 engine; no product caller yet (picks the level for a pixel width)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgePyramid.cs", "RenderLane"):
        "R681 B18 engine; no product caller yet (the single-pass render itself)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgePyramid.cs", "ResetReadCount"):
        "R681 B18 engine; no product caller yet (the performance oracle's counter)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/IncrementalDecodeSession.cs", "Extend"):
        "R681 B06 engine; no product caller yet (feeds one decode step into the session)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/IncrementalDecodeSession.cs", "NoteStreamSamples"):
        "R681 B06 engine; no product caller yet (the stream length coverage is measured against)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs", "TryEnqueue"):
        "R681 B-2 engine; no product caller yet (the fair-queue admission)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs", "TryAdmit"):
        "R681 B-2 engine; no product caller yet (asks DecodeBudget, never restates it)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs", "SlotAt"):
        "R681 B-2 engine; no product caller yet (slot read-out for a future view)",
    ("OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicDecodeScheduler.cs", "ActiveConfigs"):
        "R681 B-2 engine; no product caller yet (the set TryAdmit proposes to the budget)",
}


def is_exempt(kind, relative_path, name):
    key = (relative_path.replace("\\", "/"), name)
    return ((kind, name) in WHITELIST
            or (kind == "T" and (key in TAP_COMPAT_METHODS or key in PUBLIC_COMPAT_METHODS)))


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


CS = []
XAML = []
# the corpus is EVERYTHING the solution compiles: the product source
# AND the test project (tests/OcsFFT.Core.Tests) — a method the tests
# exercise is ALIVE, and a census that ignores tests lies (R282v's own
# first run flagged ApplyProvider/AddRule until the tests joined)
CORPUS_ROOTS = (SRC, os.path.join(ROOT, "OcsFFT_Solution", "tests"))
for base in CORPUS_ROOTS:
    for _d, _f, files in os.walk(base):
        for fn in files:
            full = os.path.join(_d, fn)
            if fn.endswith(".cs"):
                CS.append(full)
            elif fn.endswith(".xaml"):
                XAML.append(full)
CS.sort()
XAML.sort()

STRIPPED = {}
RAW = {}
for p in CS:
    with open(p, "rb") as f:
        b = f.read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    t = b.decode("utf-8", errors="replace")
    STRIPPED[p] = strip_cs(t)
    RAW[p] = t

XRAW = {}
for p in XAML:
    with open(p, "rb") as f:
        b = f.read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    XRAW[p] = b.decode("utf-8", errors="replace")

ALL_CS = "\n".join(STRIPPED.values())
ALL_CS_RAW = "\n".join(RAW.values())
ALL_XAML = "\n".join(XRAW.values())

METHOD_RE = re.compile(
    r"^[ \t]*((?:(?:public|private|protected|internal|static|override|"
    r"sealed|new|partial|async|virtual|extern)\s+)+)"
    r"([\w<>\[\],\.\?]+(?:\s*\[\s*\])?)\s+(\w+)\s*\(", re.M)
KEYWORDS = {"if", "while", "for", "foreach", "switch", "catch", "using",
            "lock", "return", "new", "typeof", "sizeof", "nameof", "base",
            "this", "get", "set", "add", "remove", "value", "var", "do"}
CLASS_RE = re.compile(r"\b(?:class|struct)\s+(\w+)")


def method_span(text, start):
    """The decl's body span: brace-matched block, or the expression body."""
    i = text.find("(", start)
    depth_p = 0
    while i < len(text):
        if text[i] == "(":
            depth_p += 1
        elif text[i] == ")":
            depth_p -= 1
            if depth_p == 0:
                break
        i += 1
    j = text.find("{", i)
    semi = text.find(";", i)
    if j < 0 or (0 <= semi < j):
        return (semi, semi + 1)      # expression-bodied / abstract: no block
    depth = 0
    k = j
    while k < len(text):
        if text[k] == "{":
            depth += 1
        elif text[k] == "}":
            depth -= 1
            if depth == 0:
                return (j, k + 1)
        k += 1
    return None


def collect_methods():
    """[(path, name, decl_start, span)] — overrides and interface-implied
    members ride the framework's call path and are skipped."""
    out = []
    for p, text in STRIPPED.items():
        klasses = set(CLASS_RE.findall(text))
        for m in METHOD_RE.finditer(text):
            name = m.group(3)
            if name in KEYWORDS or name in klasses:
                continue
            if "override" in m.group(1):
                continue
            span = method_span(text, m.start())
            if span is None:
                continue
            out.append((p, name, m.start(), span))
    return out


def census_transitive():
    """The fixpoint, done right: each iteration BLANKS the bodies of the
    currently-dead methods (the masked corpus), then re-counts every
    name across ALL files — a method whose only surviving occurrence is
    its own declaration (and no XAML wiring) is dead; dead bodies stop
    counting as references, so the chains unravel to the fixpoint."""
    methods = collect_methods()
    masked = dict(STRIPPED)
    dead = set()
    ident_re = re.compile(r"[A-Za-z_]\w*")
    while True:
        # one token pass: name -> {path: count}
        counts = {}
        for p, text in masked.items():
            for m in ident_re.finditer(text):
                counts.setdefault(m.group(0), {}).setdefault(p, 0)
                counts[m.group(0)][p] += 1
        newly = []
        for p, name, ds, span in methods:
            key = (p, name, ds)
            if key in dead:
                continue
            # An explicitly exempt API is a live root: its body must remain
            # visible, otherwise the fixpoint falsely declares its helpers
            # dead even though callers outside the corpus can reach them.
            if is_exempt("T", os.path.relpath(p, ROOT), name):
                continue
            per_file = counts.get(name)
            if per_file is None:
                newly.append(key)   # not even the decl survived: impossible
                continue
            own = per_file.get(p, 0)
            others = sum(c for q, c in per_file.items() if q != p)
            xaml = re.search(r"\b%s\b" % re.escape(name), ALL_XAML) is not None
            if own <= 1 and others == 0 and not xaml:
                newly.append(key)
        if not newly:
            break
        dead.update(newly)
        # re-mask: blank every dead method's span (the decl survives —
        # it is the "only the declaration" signal)
        by_path = {}
        for p, name, ds, span in methods:
            if (p, name, ds) in dead:
                by_path.setdefault(p, []).append(span)
        for p, spans in by_path.items():
            t = STRIPPED[p]
            t = list(t)
            for a, b in spans:
                for i in range(a, min(b, len(t))):
                    if t[i] != "\n":
                        t[i] = " "
            masked[p] = "".join(t)
    seeds = []
    for p, name, ds in sorted(dead):
        seeds.append((os.path.relpath(p, ROOT), name,
                      STRIPPED[p][:ds].count("\n") + 1))
    return seeds


def census_classes():
    findings = []
    for p, text in STRIPPED.items():
        for m in re.compile(r"^[ \t]*(?:(?:public|internal|private|partial|"
                            r"static|sealed)\s+)*(?:class|struct)\s+(\w+)",
                            re.M).finditer(text):
            cname = m.group(1)
            span = method_span(text, m.start())
            if span is None:
                continue
            refs = 0
            for mm in re.finditer(r"\b%s\b" % re.escape(cname), text):
                pos = mm.start()
                if pos >= span[0] and pos < span[1]:
                    continue
                refs += 1
            if refs == 0:
                outside = 0
                for q, t2 in STRIPPED.items():
                    if q == p:
                        continue
                    if re.search(r"\b%s\b" % re.escape(cname), t2):
                        outside += 1
                        break
                xaml = re.search(r"\b%s\b" % re.escape(cname), ALL_XAML)
                rawcs = re.search(r'["\'<]\s*%s\b' % re.escape(cname), ALL_CS_RAW)
                if outside == 0 and not xaml and not rawcs:
                    findings.append((os.path.relpath(p, ROOT), cname,
                                     text[:m.start()].count("\n") + 1))
    return findings


def census_resources():
    used = set()
    for p, x in XRAW.items():
        for m in re.finditer(r'\{(?:DynamicResource|StaticResource)\s+([\w.\-]+)\}', x):
            used.add((p, m.group(1)))
    defined = set()
    for p, x in XRAW.items():
        for m in re.finditer(r'x:Key="([^"]+)"', x):
            defined.add((p, m.group(1)))

    def used_anywhere(key):
        if re.search(r'\{(?:DynamicResource|StaticResource)\s+%s[\s}]' % re.escape(key),
                     ALL_XAML):
            return True
        # THE STRING-KEY LAW (this round's own lesson, paid in three
        # brushes): TerminalView.BrushKeyFor returns the key FROM a
        # string literal, and FindResource/TryFindResource/RAII helpers
        # take it as text — ANY quoted occurrence of the key in the raw
        # .cs corpus is a use. The first engine version caught only the
        # direct FindResource("K") shape and 'killed' three live keys.
        if re.search(r'"%s"' % re.escape(key), ALL_CS_RAW):
            return True
        return False

    broken = []
    for p, key in sorted(used):
        if key.startswith("System") or key.startswith("{"):
            continue          # the platform's own keys
        if not any(k == key for _p, k in defined) and not used_anywhere(key):
            # not defined as x:Key anywhere — a WPF theme dictionary or a
            # merged pack URI could still own it; report for the audit
            broken.append((os.path.relpath(p, ROOT), key))

    dead_keys = []
    for p, key in sorted(defined):
        if not used_anywhere(key):
            dead_keys.append((os.path.relpath(p, ROOT), key))
    return broken, dead_keys


def main():
    dump = "--dump" in sys.argv
    t = census_transitive()
    c = census_classes()
    broken, dead_keys = census_resources()

    if dump:
        print("TRANSITIVE dead methods: %d" % len(t))
        for rel, name, line in t:
            print("  T %-58s %-34s line %d" % (rel, name, line))
        print("DEAD classes: %d" % len(c))
        for rel, name, line in c:
            print("  C %-58s %-34s line %d" % (rel, name, line))
        print("BROKEN resource refs: %d" % len(broken))
        for rel, key in broken:
            print("  R-used-undefined  %-58s %s" % (rel, key))
        print("DEAD resource keys: %d" % len(dead_keys))
        for rel, key in dead_keys:
            print("  R-defined-unused  %-58s %s" % (rel, key))
        return

    check("the engine ran over the whole compiled corpus "
          "(the product source AND the test project; R282w deleted the two "
          # R282at A3: the corpus is 285 cs now (StreamEnvelope.cs retired
          # whole with the math line's move to the mirror law)
          "orphan controls at R282w; StreamEnvelope.cs at R282at: 285 cs + 53 xaml)",
          len(STRIPPED) >= 285 and len(XRAW) >= 53)
    for rel, name, line in t:
        if is_exempt("T", rel, name):
            continue
        check("T %s (%s line %d) — transitively dead" % (name, rel, line),
              False, "remove it or whitelist it with a reason")
    for rel, name, line in c:
        key = ("C", name)
        if key in WHITELIST:
            continue
        check("C %s (%s line %d) — nobody names this type" % (name, rel, line),
              False, "remove it or whitelist it with a reason")
    for rel, key in broken:
        check("R {Resource %s} (%s) — used but never defined" % (key, rel),
              False, "define it or drop the reference")
    for rel, key in dead_keys:
        check("R x:Key=%s (%s) — defined but never used" % (key, rel),
              False, "dead resource — remove it or whitelist it")

    # ---- the round's own laws (R282v): the sixteen removed helpers stay
    #      gone, the nine dead theme keys stay gone, and the two
    #      test-project-referenced methods survived the sweep ----
    gone = ["MessageNameOf", "ConfigBackupFile", "ResetCacheForTests",
            "IsValidDigitalOutput", "DescribeAll", "CopyOriginalSpectrumIm",
            "SetCeiling", "IsLineEnabled", "LineDuty", "LineFrequencyHz",
            "BitAt", "RangeText", "FrequencyAt", "ClearModified",
            "DacReceived", "InjectRx"]
    check("A: the sixteen transitively-dead helpers stay removed "
          "(every one an unreferenced leftover of a past round)",
          all(occ == 0 for occ in
              [len(re.findall(r"\b%s\b" % re.escape(n), ALL_CS_RAW))
               for n in gone]))
    check("A2: the methods the TEST project exercises survived the sweep "
          "(ApplyProvider, AddRule — a census that ignores tests lies)",
          re.search(r"\bApplyProvider\b", ALL_CS) is not None
          and re.search(r"\bAddRule\b", ALL_CS) is not None)
    themes = ""
    for t in ("Dark", "Light"):
        themes += XRAW[os.path.join(SRC, "OcsFFT.App", "Themes", t + ".xaml")]
    # R282x (his bench caught the second hole): DangerButton (a ternary in
    # ConnectionBar) and Brush.Timestamp (TerminalView's ResolveBrush
    # helper) were LIVE too — restored. FOUR keys stay removed.
    check("A3: the FOUR dead theme keys stay removed from BOTH themes "
          "(ControlBase, PanelBorder, Size.CornerRadius, TextDim)",
          all(('x:Key="%s"' % k) not in themes for k in
              ("ControlBase", "PanelBorder", "Size.CornerRadius", "TextDim")))
    check("A4: the string-law keys are ALIVE in both themes (Brush.Tx/"
          "Info/Wire — TerminalView.BrushKeyFor returns them as strings; "
          "the first engine version killed them by counting only direct "
          "FindResource shapes)",
          all(('x:Key="%s"' % k) in themes for k in
              ("Brush.Tx", "Brush.Info", "Brush.Wire")))
    check("A5: the R282x-restored keys are ALIVE in both themes "
          "(DangerButton — ConnectionBar's ternary; Brush.Timestamp — "
          "TerminalView's ResolveBrush helper; his serial window's own two "
          "runtime errors named them)",
          all(('x:Key="%s"' % k) in themes for k in
              ("DangerButton", "Brush.Timestamp")))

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
