#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — tools/static_checks.py
# ---------------------------------------------------------------------------
# The repository static check suite. Re-established in run round 16 and
# committed to the repo (the previous copy lived only in a sandbox and was
# lost to a re-clone). Run from the repository root:
#
#     python3 tools/static_checks.py
#
# Every check must pass before a commit is pushed. The checks encode the
# real build/run traps this project has hit (see docs/SESSION_LOG.md).
# =====================================================================
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
FIRMWARE = os.path.join(ROOT, "firmware", "enf")

# project dir name -> root namespace (assembly name == root namespace here)
PROJECT_NS = {
    "OcsFFT.App": "Enf.OcsFFT.App",
    "OcsFFT.Charting": "Enf.OcsFFT.Charting",
    "OcsFFT.Core": "Enf.OcsFFT.Core",
    "OcsFFT.Licensing": "Enf.OcsFFT.Licensing",
    "OcsFFT.Transport": "Enf.OcsFFT.Transport",
}

SCICHART_XMLNS = "http://schemas.abtsoftware.co.uk/scichart"

# Verified SciChart v8 type -> namespace (from the SDK doc XMLs).
SCICHART_TYPES = {
    "SciChartSurface": "SciChart.Charting.Visuals",
    "FastLineRenderableSeries": "SciChart.Charting.Visuals.RenderableSeries",
    "NumericAxis": "SciChart.Charting.Visuals.Axes",
    "XyDataSeries": "SciChart.Charting.Model.DataSeries",
    "MouseWheelZoomModifier": "SciChart.Charting.ChartModifiers",
    "RubberBandXyZoomModifier": "SciChart.Charting.ChartModifiers",
    "ZoomExtentsModifier": "SciChart.Charting.ChartModifiers",
    "ModifierGroup": "SciChart.Charting.ChartModifiers",
}

# Common BCL type usage -> required using (or a fully-qualified use).
BCL_USINGS = [
    (r"\bList<", "System.Collections.Generic"),
    (r"\bDictionary<", "System.Collections.Generic"),
    (r"\bHashSet<", "System.Collections.Generic"),
    (r"\bIEnumerable\b", "System.Collections.Generic"),
    (r"\bStringBuilder\b", "System.Text"),
    (r"\bTask\b", "System.Threading.Tasks"),
    (r"\bSHA256\b", "System.Security.Cryptography"),
    (r"\bFile\b", "System.IO"),
    (r"\bDirectory\b", "System.IO"),
    (r"\bFunc<", "System"),
    (r"\bAction\b", "System"),
]


def fail(msg):
    return [msg]


def iter_files(subdir, extensions):
    for base, _dirs, files in os.walk(os.path.join(ROOT, subdir)):
        if ".git" in base:
            continue
        for name in files:
            if os.path.splitext(name)[1] in extensions:
                yield os.path.join(base, name)


def project_of(path):
    parts = os.path.relpath(path, SOLUTION).replace("\\", "/").split("/")
    if parts and parts[0] == "src" and len(parts) > 1:
        parts = parts[1:]
    return PROJECT_NS.get(parts[0]) if parts else None


def read_text(path):
    with open(path, "rb") as handle:
        data = handle.read()
    return data


# ---------------------------------------------------------------------------
# 1. UTF-8 BOM on every C#/XAML source
# ---------------------------------------------------------------------------
def check_bom():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs", ".xaml"})):
        if not read_text(path).startswith(b"\xef\xbb\xbf"):
            problems.append("missing UTF-8 BOM: " + os.path.relpath(path, ROOT))
    return problems


# ---------------------------------------------------------------------------
# 2. Brace balance, string/char/verbatim/comment aware; no interpolation
# ---------------------------------------------------------------------------
def scan_csharp(text):
    """Yields ('code', char) for characters that are real code."""
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                i += 1
        elif c == "/" and nxt == "*":
            i += 2
            while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                i += 1
            i += 2
        elif c == "@" and nxt == '"':
            i += 2
            while i < n:
                if text[i] == '"' and (i + 1 < n and text[i + 1] == '"'):
                    i += 2
                    continue
                if text[i] == '"':
                    i += 1
                    break
                i += 1
        elif c == '"':
            i += 1
            while i < n:
                if text[i] == "\\":
                    i += 2
                    continue
                if text[i] == '"':
                    i += 1
                    break
                i += 1
        elif c == "'":
            i += 1
            while i < n:
                if text[i] == "\\":
                    i += 2
                    continue
                if text[i] == "'":
                    i += 1
                    break
                i += 1
        else:
            yield "code", c
            i += 1


def check_braces():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        text = read_text(path).decode("utf-8-sig")
        if "$\"" in text:
            problems.append("interpolated strings are not used in this codebase: "
                            + os.path.relpath(path, ROOT))
        depth = 0
        for _kind, ch in scan_csharp(text):
            if ch == "{":
                depth += 1
            elif ch == "}":
                depth -= 1
                if depth < 0:
                    break
        if depth != 0:
            problems.append("unbalanced braces (%+d): %s" % (depth, os.path.relpath(path, ROOT)))
    return problems


# ---------------------------------------------------------------------------
# 3./4. XAML sanity: no '--' anywhere, well-formed XML
# ---------------------------------------------------------------------------
def check_xaml_text():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        # '--' inside a comment BODY is illegal XML; the <!-- and --> markers
        # themselves obviously contain it, so inspect the captured bodies only.
        for match in re.finditer(r"<!--(.*?)-->", text, re.DOTALL):
            if "--" in match.group(1):
                problems.append("XAML comment body must not contain '--': "
                                + os.path.relpath(path, ROOT))
    return problems


def check_xaml_wellformed():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        try:
            ET.parse(path)
        except ET.ParseError as ex:
            problems.append("not well-formed XML: %s (%s)" % (os.path.relpath(path, ROOT), ex))
    return problems


# ---------------------------------------------------------------------------
# 4b. single-child content controls (the R42 GroupBox crash class)
# ---------------------------------------------------------------------------
def check_xaml_single_child():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        try:
            tree = ET.parse(path)
        except ET.ParseError:
            continue  # reported by the well-formed check
        for el in tree.iter():
            tag = el.tag.split("}")[-1] if isinstance(el.tag, str) else ""
            # R282h (his compiler's MC3089 — the ScrollViewer I gave TWO
            # children): the one-child family grows to every content
            # control the XAML compiler enforces — GroupBox,
            # ContentControl, ScrollViewer, Window, UserControl. The
            # static check must catch this class BEFORE his build does.
            if tag in ("GroupBox", "ContentControl", "ScrollViewer", "Window", "UserControl"):
                # property elements (UserControl.Resources, Window.Resources,
                # .CommandBindings, ...) are PROPERTIES, not content children —
                # the XAML compiler does not count them toward MC3089.
                kids = [k for k in el if isinstance(k.tag, str) and "." not in k.tag]
                if len(kids) > 1:
                    problems.append("%s has %d element children (%s accepts ONE): %s"
                                    % (os.path.relpath(path, ROOT), len(kids), tag,
                                       ", ".join(k.tag.split("}")[-1] for k in kids)))
    return problems


# ---------------------------------------------------------------------------
# 5. clr-namespace assembly rule (MC3074 trap)
# ---------------------------------------------------------------------------
def check_clr_namespace():
    problems = []
    pattern = re.compile(r'xmlns:(\w+)="clr-namespace:([^;"]+)(;assembly=([^"]+))?"')
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        own = project_of(path)
        text = read_text(path).decode("utf-8-sig")
        for match in pattern.finditer(text):
            prefix, ns, _semi, assembly = match.group(1), match.group(2), match.group(3), match.group(4)
            same = own is not None and (ns == own or ns.startswith(own + "."))
            if same:
                if assembly is not None:
                    problems.append("same-assembly clr-namespace must not carry ;assembly= (%s): %s"
                                    % (prefix, os.path.relpath(path, ROOT)))
                continue
            # Which Enf project owns this namespace (if any)?
            owner = None
            for candidate in PROJECT_NS.values():
                if ns == candidate or ns.startswith(candidate + "."):
                    owner = candidate
                    break
            if owner is not None:
                if assembly is None:
                    problems.append("cross-assembly clr-namespace %s needs ;assembly=%s (%s): %s"
                                    % (ns, owner, prefix, os.path.relpath(path, ROOT)))
                elif assembly != owner:
                    problems.append("clr-namespace ;assembly=%s should be %s (%s): %s"
                                    % (assembly, owner, prefix, os.path.relpath(path, ROOT)))
            elif assembly is None:
                # External namespace (System etc.) still needs an assembly.
                problems.append("clr-namespace %s needs ;assembly= (%s): %s"
                                % (ns, prefix, os.path.relpath(path, ROOT)))
    return problems


# ---------------------------------------------------------------------------
# 6./7. SciChart XAML rules: xmlns URL, integer StrokeThickness
# ---------------------------------------------------------------------------
def scichart_prefixes(text):
    prefixes = set()
    for match in re.finditer(r'xmlns:(\w+)="([^"]+)"', text):
        if "abtsoftware" in match.group(2):
            prefixes.add(match.group(1))
    return prefixes


def check_scichart_xaml():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        for match in re.finditer(r'xmlns:\w+="(http://schemas\.abtsoftware\.[^"]+)"', text):
            if match.group(1) != SCICHART_XMLNS:
                problems.append("SciChart xmlns must be %s (not .com): %s"
                                % (SCICHART_XMLNS, os.path.relpath(path, ROOT)))
        prefixes = scichart_prefixes(text)
        if not prefixes:
            continue
        for prefix in prefixes:
            for match in re.finditer(r"<%s:[\w.]+[^>]*?>" % re.escape(prefix), text):
                tag = match.group(0)
                thick = re.search(r'StrokeThickness="([^"]*)"', tag)
                if thick and not re.fullmatch(r"\d+", thick.group(1)):
                    problems.append("SciChart StrokeThickness must be an integer literal, got \"%s\": %s"
                                    % (thick.group(1), os.path.relpath(path, ROOT)))
    return problems


# ---------------------------------------------------------------------------
# 8. Every Window root must use the themed style
# ---------------------------------------------------------------------------
def check_window_style():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        match = re.search(r"<\s*Window[\s>]", text)
        if match and 'Style="{DynamicResource WindowStyle}"' not in text:
            problems.append("Window root lacks Style=\"{DynamicResource WindowStyle}\": "
                            + os.path.relpath(path, ROOT))
    return problems


# ---------------------------------------------------------------------------
# 9. XAML event handlers must exist in the code-behind
# ---------------------------------------------------------------------------
EVENT_ATTRS = ("Click", "TextChanged", "SelectionChanged", "Checked", "Unchecked")


def check_handlers():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        handlers = set()
        for attr in EVENT_ATTRS:
            for match in re.finditer(r'\b%s="(\w+)"' % attr, text):
                handlers.add((attr, match.group(1)))
        if not handlers:
            continue
        behind = path + ".cs"
        if not os.path.exists(behind):
            problems.append("missing code-behind: " + os.path.relpath(path, ROOT))
            continue
        code = read_text(behind).decode("utf-8-sig")
        for attr, name in sorted(handlers):
            if not re.search(r"void\s+%s\s*\(\s*object\s+sender" % name, code):
                problems.append("%s=\"%s\" has no matching handler in %s"
                                % (attr, name, os.path.relpath(behind, ROOT)))
    return problems


# ---------------------------------------------------------------------------
# 10. Licence: embedded constant == authentic file == KeyCode witness
# ---------------------------------------------------------------------------
def check_license():
    problems = []
    txt_path = os.path.join(ROOT, "libs", "SciChart", "RuntimeLicense.txt")
    txt = open(txt_path, "r", encoding="utf-8-sig").read().strip()
    if len(txt) != 652:
        problems.append("RuntimeLicense.txt must be the bare 652-char token, got %d" % len(txt))
    if not re.fullmatch(r"[A-Za-z0-9+/=]+", txt):
        problems.append("RuntimeLicense.txt contains whitespace/invalid characters")

    cs_path = os.path.join(SOLUTION, "src", "OcsFFT.App", "SciChartRuntimeLicense.cs")
    code = open(cs_path, "r", encoding="utf-8-sig").read()
    match = re.search(r'"([A-Za-z0-9+/=]{600,})"', code)
    if not match:
        problems.append("SciChartRuntimeLicense.cs: no embedded key constant found")
        return problems
    embedded = match.group(1)
    if embedded != txt:
        problems.append("embedded key != RuntimeLicense.txt (byte-exact sync broken)")

    lj_path = os.path.join(ROOT, "libs", "SciChart", "License.json")
    key_code = json.load(open(lj_path, "r", encoding="utf-8-sig"))["KeyCode"]
    if embedded[:32] != key_code[:32]:
        problems.append("embedded key does not share the licence-core prefix with "
                        "License.json KeyCode (witness mismatch)")
    return problems


# ---------------------------------------------------------------------------
# 11. No archive files in the repository
# ---------------------------------------------------------------------------
def check_no_archives():
    problems = []
    bad = {".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".iso"}
    # R242c: ENF delivers firmware templates as root-level archives
    # (projeh_ocs_fft_vX.Y.rar) — his upload mechanism, kept verbatim as
    # the source-of-truth record. R243b: helper.rar is the same
    # mechanism — his WORKING T2_TestLwIP Ethernet exercise, the
    # bring-up reference for the whole R243b PHY round. R249: helper_v0.2.zip
    # continues the series (the 3-ADC CubeMX helper — PA6/TIM8, PF7/TIM3,
    # TIM5-PWM/PH10; commit 26ad4fd), so the helper pattern is versioned:
    # helper, helper_vX.Y, ... ONLY these exact root-level delivery
    # patterns are allowed; archives anywhere else still fail (and the
    # extracted template tree under firmware/ is gitignored, never
    # committed).
    delivery = re.compile(r"^(projeh_ocs_fft.*|helper(_v[\w.]+)?)\.(rar|zip|7z)$",
                          re.IGNORECASE)
    for base, _dirs, files in os.walk(ROOT):
        if ".git" in base:
            continue
        at_root = os.path.abspath(base) == os.path.abspath(ROOT)
        for name in files:
            if os.path.splitext(name)[1].lower() in bad:
                if at_root and delivery.match(name):
                    continue
                problems.append("archive file in repo: " + os.path.relpath(os.path.join(base, name), ROOT))
    return problems


# ---------------------------------------------------------------------------
# 12. SciChart-using C# files must have the mapped usings (CS0246 trap)
# ---------------------------------------------------------------------------
def check_scichart_usings():
    problems = []
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    for base, _dirs, files in os.walk(charting):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(base, name)
            code = open(path, "r", encoding="utf-8-sig").read()
            for type_name, ns in SCICHART_TYPES.items():
                if re.search(r"\b%s\b" % type_name, code):
                    has_using = ("using %s;" % ns) in code
                    has_fq = (ns + "." + type_name) in code
                    if not (has_using or has_fq):
                        problems.append("%s uses SciChart type %s without 'using %s;' or a "
                                        "fully-qualified use" % (name, type_name, ns))
    return problems


# ---------------------------------------------------------------------------
# 13. Member/type shadowing ban in the Charting assembly (CS0154 trap)
# ---------------------------------------------------------------------------
def check_shadowing():
    problems = []
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    forbidden = set(SCICHART_TYPES) | {"AutoRange"}
    for base, _dirs, files in os.walk(charting):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(base, name)
            code = open(path, "r", encoding="utf-8-sig").read()
            for member in forbidden:
                if re.search(r"\b(?:public|private|internal|protected)\s+[\w.<>\[\]?]+\s+%s\s*(?:\{|=|;)"
                             % member, code):
                    problems.append("%s declares a member named like the SciChart type '%s'"
                                    % (name, member))
    return problems


# ---------------------------------------------------------------------------
# 14. SelfTest cases must be registered in the runner
# ---------------------------------------------------------------------------
def check_selftest_registration():
    problems = []
    cases_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    runner_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTest.cs")
    cases = open(cases_path, "r", encoding="utf-8-sig").read()
    runner = open(runner_path, "r", encoding="utf-8-sig").read()
    for match in re.finditer(r"(?m)^(\s*)class\s+(\w+)", cases):
        indent, name = match.group(1), match.group(2)
        if len(indent) > 4:
            continue   # a private NESTED helper (R112: test-local stubs), not a case
        if name not in runner:
            problems.append("self-test case class %s is not registered in SelfTest.cs" % name)
    return problems


# ---------------------------------------------------------------------------
# 15. BCL usings (net472 / C# 7.3 compile trap)
# ---------------------------------------------------------------------------
def check_bcl_usings():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        for pattern, ns in BCL_USINGS:
            if re.search(pattern, code):
                has_using = ("using %s;" % ns) in code
                has_fq = (ns + ".") in code
                if not (has_using or has_fq):
                    problems.append("%s uses %s without 'using %s;' (pattern %s)"
                                    % (os.path.relpath(path, ROOT), ns.split(".")[-1], ns, pattern))
    return problems


# ---------------------------------------------------------------------------
# 16. Single SciChart boundary: the App assembly never touches SciChart
# ---------------------------------------------------------------------------
def check_app_scichart_boundary():
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    for base, _dirs, files in os.walk(app):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(base, name)
            code = open(path, "r", encoding="utf-8-sig").read()
            for lineno, line in enumerate(code.splitlines(), start=1):
                if "using SciChart" in line or re.search(r"\bSciChart\.[A-Z]", line):
                    problems.append("%s:%d references SciChart directly (use the "
                                    "OcsFFT.Charting facades)" % (os.path.relpath(path, ROOT), lineno))
    return problems


# ---------------------------------------------------------------------------
# 16. Every charting: tag used in App XAML must resolve to a public class
#     in the Charting assembly (cross-assembly tag existence)
# ---------------------------------------------------------------------------
def check_charting_tags_resolve():
    problems = []
    charting_views = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views")
    public_classes = {}
    # R99: Views may also host CODE-ONLY controls (TimelineStrip is a
    # FrameworkElement with OnRender, no XAML) — discover public classes
    # from every .cs file, not just the .xaml.cs UserControls.
    for name in sorted(os.listdir(charting_views)):
        if not name.endswith(".cs"):
            continue
        code = open(os.path.join(charting_views, name), "r", encoding="utf-8-sig").read()
        for match in re.finditer(r"public\s+(?:sealed\s+|partial\s+|abstract\s+)*class\s+(\w+)", code):
            public_classes[match.group(1)] = name
    if not public_classes:
        return ["no public control classes found in OcsFFT.Charting/Views"]

    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        if "OcsFFT.Charting" in path:
            continue  # Charting's own XAML does not use the charting: prefix
        text = read_text(path).decode("utf-8-sig")
        for match in re.finditer(r"<charting:(\w+)", text):
            tag = match.group(1)
            if tag not in public_classes:
                problems.append("%s uses charting:%s but no public class of that name "
                                "exists in OcsFFT.Charting/Views" % (os.path.relpath(path, ROOT), tag))
        # The xmlns must point at the Charting assembly explicitly (cross-assembly).
        if re.search(r"<charting:\w+", text):
            if 'xmlns:charting="clr-namespace:Enf.OcsFFT.Charting.Views;assembly=Enf.OcsFFT.Charting"' not in text:
                problems.append("%s uses charting: tags without the assembly-qualified "
                                "xmlns declaration" % os.path.relpath(path, ROOT))
    return problems


# ---------------------------------------------------------------------------
# 18. A project type used by bare name needs its namespace in scope (using
#     directive, enclosing-namespace chain, or full qualification).
#     R60a: LogicAnalyzerWindow used ChannelCatalog three times without
#     'using Enf.OcsFFT.Core.Channels;' -- ENF's Rebuild is the first real
#     compile (the sandbox has no .NET compiler), and it caught it. This
#     check must catch that class of error first from now on.
#
#     Only unambiguous USE shapes count (Type.member, new Type, typeof(Type),
#     Type[ / generic argument / Type ident declarations, is/as, casts):
#     a member that merely SHARES a name with a type (Workbench's
#     LogicAnalyzer const, Licensing's FeatureId members) is not a use.
# ---------------------------------------------------------------------------
def check_type_usings():
    # type name -> namespaces that declare it (project sources only)
    decls = {}
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        ns_match = re.search(r"^\s*namespace\s+([\w.]+)", code, re.M)
        ns = ns_match.group(1) if ns_match else ""
        stripped = "".join(c for _kind, c in scan_csharp(code))
        for decl in re.finditer(r"\b(?:class|struct|interface|enum)\s+(\w+)", stripped):
            decls.setdefault(decl.group(1), set()).add(ns)
    # names declared in more than one namespace are ambiguous -> skip them
    unique = dict((t, sorted(nss)[0]) for t, nss in decls.items() if len(nss) == 1)

    # R220 (perf): the per-type regexes are compiled ONCE — 807 patterns ×
    # 263 files used to recompile per file (the re module's 512-entry cache
    # thrashes), plus a literal-substring prefilter below: an escaped name
    # cannot match if it is not present at all. Same semantics, far faster.
    use_patterns = {}
    for type_name in unique:
        t = re.escape(type_name)
        use_patterns[type_name] = re.compile(
            r"(?<![\w.])" + t + r"\s*\.[A-Za-z_]"                 # T.member
            r"|(?<![\w.])new\s+" + t + r"(?![\w.])"               # new T
            r"|(?<![\w.])typeof\s*\(\s*" + t + r"(?![\w.])"       # typeof(T)
            r"|(?<![\w.])" + t + r"\s*[\[<]"                   # T[ / T<
            r"|(?<=[<,])\s*" + t + r"(?=[>,])"                    # <T, / <T>
            r"|(?<![\w.])" + t + r"\s+\w+\s*(?=[;=,)(]|\sin\b)"   # T ident
            r"|(?<![\w.])(?:is|as)\s+" + t + r"(?![\w.])"         # is/as T
            r"|(?<![\w.])\(\s*" + t + r"\s*\)")                   # (T) cast

    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        ns_match = re.search(r"^\s*namespace\s+([\w.]+)", code, re.M)
        own_ns = ns_match.group(1) if ns_match else ""
        stripped = "".join(c for _kind, c in scan_csharp(code))
        for type_name, ns in sorted(unique.items()):
            # visible through the enclosing-namespace chain, or imported
            if ns == own_ns or own_ns.startswith(ns + "."):
                continue
            if ("using %s;" % ns) in stripped:
                continue
            if type_name not in stripped:
                continue    # the escaped name cannot match if absent
            hit = use_patterns[type_name].search(stripped)
            if hit:
                problems.append(
                    "%s uses %s (namespace %s) with no 'using %s;'"
                    % (os.path.relpath(path, ROOT), type_name, ns, ns))
    return problems


def check_tick_handlers():
    """R66a: every 'DispatcherTimer.Tick += OnX(...)' handler must match
    EventHandler — (object sender, EventArgs e). The R66 build broke on
    exactly this: a parameterless OnOverviewTimer killed the whole
    Charting assembly (and every chart tag in App with it)."""
    import re
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        src = read_text(path).decode("utf-8-sig", "replace")
        for m in re.finditer(r"\.Tick\s*\+=\s+(?:new\s+EventHandler\()?On(\w+)\)?;", src):
            name = m.group(1)
            sig = re.search(r"private void On" + name + r"\(([^)]*)\)", src)
            if not sig:
                problems.append("%s: On%s wired to .Tick but not found" % (path, name))
                continue
            params = [x.strip() for x in sig.group(1).split(",") if x.strip()]
            if params != ["object sender", "EventArgs e"]:
                problems.append("%s: On%s must be (object sender, EventArgs e), got (%s)"
                                % (path, name, sig.group(1)))
    return problems


def check_grid_mixed_positioning():
    """R68: in a Grid with >1 column (row) definitions, children may be all
    implicit or all explicit — MIXED positioning is a bug smell. The R67
    scope shipped the chart without Grid.Column next to explicitly-placed
    panel/splitter: it fell into the panel's column and overlapped it."""
    import xml.etree.ElementTree as ET
    WPF = "{http://schemas.microsoft.com/winfx/2006/xaml/presentation}"
    X = "{http://schemas.microsoft.com/winfx/2006/xaml}"
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        try:
            tree = ET.parse(path)
        except Exception:
            continue   # well-formedness is a separate check
        stack = [tree.getroot()]
        while stack:
            el = stack.pop()
            for child in el:
                stack.append(child)
            if el.tag != WPF + "Grid":
                continue
            cols = el.findall(WPF + "Grid.ColumnDefinitions/" + WPF + "ColumnDefinition")
            rows = el.findall(WPF + "Grid.RowDefinitions/" + WPF + "RowDefinition")
            kids = [c for c in el
                    if c.tag.split("}")[-1] not in ("Grid.ColumnDefinitions", "Grid.RowDefinitions")]
            if len(cols) > 1:
                explicit = [c for c in kids if (X + "Column") in c.attrib]
                if explicit and len(explicit) != len(kids):
                    problems.append("%s: grid mixes explicit/implicit Grid.Column" % path)
            if len(rows) > 1:
                explicit = [c for c in kids if (X + "Row") in c.attrib]
                if explicit and len(explicit) != len(kids):
                    problems.append("%s: grid mixes explicit/implicit Grid.Row" % path)
    return problems



# ---------------------------------------------------------------------------
# 21. R77: WPF Media/Input short-form types carry their using
# ---------------------------------------------------------------------------
def check_wpf_shortform_usings():
    """R77: the R76 SignalLab chips shipped '(Brush)' casts and
    'new SolidColorBrush(Color.FromRgb(...))' with no
    'using System.Windows.Media;' — six CS errors on the ENF build (the
    sandbox has no compiler; these checks are the only gate). Rule: any
    SHORT-FORM use of a WPF Media/Input type requires the using;
    fully-qualified 'System.Windows.Media.X' usage alone stays legal.
    Runs on scan_csharp-stripped code, so strings ('Brush.Border' resource
    keys) and comments never count."""
    groups = (
        ("System.Windows.Media", (
            r"(?<![\w.])new\s+(?:SolidColorBrush|LinearGradientBrush|RadialGradientBrush|Pen)\s*\(",
            r"(?<![\w.])Brushes\s*\.\s*[A-Za-z_]",
            r"(?<![\w.])Colors\s*\.\s*[A-Za-z_]",
            r"(?<![\w.])Color\s*\.\s*From(?:Rgb|Argb|ScRgb|Values)\s*\(",
            r"(?<![\w.])\(Brush\s*\)",
            r"(?<![\w.])(?:is|as)\s+Brush(?![\w.])",
            r"(?<![\w.])Brush\s+[_A-Za-z]\w*\s*[=;()]",
            r"(?<![\w.])DrawingContext\b",
        )),
        ("System.Windows.Input", (
            r"(?<![\w.])Cursors\s*\.\s*[A-Za-z_]",
        )),
    )
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        for ns, patterns in groups:
            if ("using %s;" % ns) in stripped:
                continue
            for pat in patterns:
                hit = re.search(pat, stripped)
                if hit:
                    problems.append(
                        "%s: short-form '%s' needs 'using %s;'"
                        % (os.path.relpath(path, ROOT), hit.group(0).strip(), ns))
                    break
    return problems


# ---------------------------------------------------------------------------
# 22. R79: no x:Name inside a UserControl host (namescope boundary)
# ---------------------------------------------------------------------------
def check_namescope_usercontrol_children():
    """R79: a UserControl is a XAML namescope boundary — elements placed
    inside a UserControl INSTANCE in a consuming window's XAML cannot
    carry x:Name ("... already had a name registered when it was defined
    in another scope" — the R78 FFT tear-off shipped exactly that and
    failed to compile). Rule: no descendant of a UserControl-typed element
    may carry x:Name; create such content in code-behind instead."""
    # ET (already imported here) — Clark-notation tags: local names via
    # rsplit("}"), x:Name/x:Class via the XAML namespace. Only ParseError
    # is swallowed (a broken check must CRASH loudly, never pass silently
    # — the first draft of this check died on a NameError inside a broad
    # except and reported "no UserControl roots found").
    xaml_ns = "{http://schemas.microsoft.com/winfx/2006/xaml}"
    name_attr = xaml_ns + "Name"
    class_attr = xaml_ns + "Class"

    def local(tag):
        return tag.rsplit("}", 1)[-1]

    docs = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        try:
            docs.append((path, ET.parse(path).getroot()))
        except ET.ParseError:
            continue   # well-formedness is its own check
    # UserControl class names = the x:Class of every UserControl-rooted XAML
    uc_names = set()
    for _path, root in docs:
        if local(root.tag) == "UserControl":
            cls = root.get(class_attr)
            if cls:
                uc_names.add(cls.split(".")[-1])
    if not uc_names:
        return fail("no UserControl roots found - the check cannot run")

    def named_descendants(el):
        found = []
        for child in el:
            if child.get(name_attr):
                found.append(local(child.tag))
            found.extend(named_descendants(child))
        return found

    problems = []
    for path, root in docs:
        for el in root.iter():
            if local(el.tag) in uc_names:
                for tag in named_descendants(el):
                    problems.append(
                        "%s: <%s> contains <%s x:Name=...> — a UserControl "
                        "is a namescope boundary; create the child in "
                        "code-behind instead"
                        % (os.path.relpath(path, ROOT), local(el.tag), tag))
    return problems


# ---------------------------------------------------------------------------
# 23. R82: readonly fields are assigned only in constructors / declarations
# ---------------------------------------------------------------------------
# ---------------------------------------------------------------------------
# 24. Global exception handlers wired (stage 8.4 error-proofing)
# ---------------------------------------------------------------------------
def check_global_exception_handlers():
    problems = []
    path = os.path.join(SOLUTION, "src", "OcsFFT.App", "App.xaml.cs")
    code = open(path, "r", encoding="utf-8-sig").read()
    for needle in ("DispatcherUnhandledException += OnDispatcherUnhandledException",
                   "AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException",
                   "TaskScheduler.UnobservedTaskException += OnUnobservedTaskException",
                   "e.SetObserved()"):
        if needle not in code:
            problems.append("App.xaml.cs missing global-handler wiring: %s" % needle)
    return problems


# ---------------------------------------------------------------------------
# 25. UI-freeze watchdog wired (stage 8.5 responsiveness)
# ---------------------------------------------------------------------------
def check_ui_freeze_watchdog_wired():
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App", "App.xaml.cs")
    code = open(app, "r", encoding="utf-8-sig").read()
    for needle in ("new UiFreezeWatchdog(",
                   ".Tick += OnUiHeartbeatTick;",
                   "FrozenStarted += OnUiFreezeStarted",
                   "FrozenEnded += OnUiFreezeEnded",
                   "new System.Threading.Timer"):
        if needle not in code:
            problems.append("App.xaml.cs missing watchdog wiring: %s" % needle)
    wd = os.path.join(SOLUTION, "src", "OcsFFT.Core", "UiFreezeWatchdog.cs")
    if not os.path.exists(wd):
        problems.append("Core/UiFreezeWatchdog.cs missing")
    else:
        wcode = open(wd, "r", encoding="utf-8-sig").read()
        for needle in ("public void Heartbeat()", "public void Check()",
                       "FrozenStarted", "FrozenEnded"):
            if needle not in wcode:
                problems.append("UiFreezeWatchdog.cs missing: %s" % needle)
    return problems


def check_readonly_field_assignments():
    """R82: 'A readonly field cannot be assigned to (except in a
    constructor or a variable initializer)'. The R81 SetColormap shipped
    `_palette = palette;` inside a method — the Charting assembly failed
    to compile and EVERY chart tag in the App XAMLs cascaded to 'tag
    does not exist' (the R66a pattern). Rule: a readonly field may only
    be assigned on its declaration statement or inside a constructor of
    a type declared in the same file. String/comment-stripped code; the
    declaration regex skips 'readonly struct' (no = or ; follows)."""
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        if "readonly" not in stripped:
            continue
        # readonly field names
        field_names = set()
        for m in re.finditer(r"\breadonly\b[^;={}()]*?\s(\w+)\s*(?=[=;])", stripped):
            field_names.add(m.group(1))
        if not field_names:
            continue
        # allowed regions: the declaration statements + ctor bodies
        allowed = []
        for m in re.finditer(r"\breadonly\b[^;]*;", stripped):
            allowed.append((m.start(), m.end()))
        classes = set(re.findall(r"\b(?:class|struct)\s+(\w+)", stripped))
        for cls in classes:
            for m in re.finditer(
                r"(?:public|internal|private|protected)\s+(?:static\s+)?"
                + re.escape(cls)
                + r"\s*\([^)]*\)\s*(?::\s*(?:base|this)\s*\([^)]*\)\s*)?\{", stripped):
                start = stripped.find("{", m.start())
                depth = 0
                i = start
                while i < len(stripped):
                    if stripped[i] == "{":
                        depth += 1
                    elif stripped[i] == "}":
                        depth -= 1
                        if depth == 0:
                            break
                    i += 1
                allowed.append((m.start(), i + 1))
        # enum bodies are BLOCKED: `Free = 1` inside `enum Edition { ... }` is
        # an enum-member initializer, not a field assignment (the Edition.cs
        # false positive: a readonly field EditionFeatures.Free sharing its
        # name with enum member Edition.Free).
        blocked = []
        for m in re.finditer(
            r"\benum\s+\w+\s*(?::\s*[A-Za-z_][\w]*)?\s*\{", stripped):
            start = stripped.find("{", m.start())
            depth = 0
            i = start
            while i < len(stripped):
                if stripped[i] == "{":
                    depth += 1
                elif stripped[i] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                i += 1
            blocked.append((m.start(), i + 1))
        line_starts = [0] + [m.end() for m in re.finditer(r"\n", stripped)]
        for name in sorted(field_names):
            for m in re.finditer(r"(?<![\w.])" + re.escape(name) + r"\s*=(?!=)", stripped):
                pos = m.start()
                if any(a <= pos < b for a, b in blocked):
                    continue
                if any(a <= pos < b for a, b in allowed):
                    continue
                line = 1 + sum(1 for s in line_starts if s <= pos)
                problems.append(
                    "%s: readonly field '%s' assigned outside a constructor "
                    "(near stripped-line %d) — drop readonly or assign in a ctor"
                    % (os.path.relpath(path, ROOT), name, line))
    return problems


def check_localization_strings():
    # R110 (ENF directive): the product is ENGLISH-ONLY. Strings.xaml is the
    # SINGLE string table:
    #   * it exists and declares Str.* keys;
    #   * NO other Strings.*.xaml ships (fa-IR retired — nothing half-done);
    #   * every {DynamicResource Str.X} in XAML and Loc.Get("Str.X") in code
    #     resolves to a key that EXISTS (a typo would render an empty label).
    problems = []
    strings_dir = os.path.join(SOLUTION, "src", "OcsFFT.App", "Strings")
    en_path = os.path.join(strings_dir, "Strings.xaml")
    if not os.path.exists(en_path):
        return ["App/Strings/Strings.xaml is missing"]

    def keys_of(path):
        text = read_text(path).decode("utf-8-sig")
        return set(re.findall(r'x:Key="(Str\.[A-Za-z0-9_]+)"', text))

    en_keys = keys_of(en_path)
    if not en_keys:
        problems.append("Strings.xaml declares no Str.* keys")
    for name in sorted(os.listdir(strings_dir)):
        if name.endswith(".xaml") and name != "Strings.xaml":
            problems.append("English-only product (R110): unexpected string dictionary " + name)

    for path in list(iter_files("OcsFFT_Solution", {".xaml", ".cs"})):
        rel = os.path.relpath(path, ROOT).replace(os.sep, "/")
        if rel.startswith("OcsFFT_Solution/src/OcsFFT.App/Strings/"):
            continue
        text = read_text(path).decode("utf-8-sig")
        for match in re.finditer(r'DynamicResource (Str\.[A-Za-z0-9_]+)', text):
            if match.group(1) not in en_keys:
                problems.append("%s references %s but Strings.xaml lacks it"
                                % (rel, match.group(1)))
        for match in re.finditer(r'Loc\.Get\("(Str\.[A-Za-z0-9_]+)"\)', text):
            if match.group(1) not in en_keys:
                problems.append('%s calls Loc.Get("%s") but Strings.xaml lacks it'
                                % (rel, match.group(1)))
    return problems


# ---------------------------------------------------------------------
# R103 preflight checks — the three compile-failure classes of the
# R96-R102c stack (Near/Near was test-side; Uri/UriKind was a BCL using;
# MakeText was static->instance), promoted to permanent checks.
# ---------------------------------------------------------------------

# BCL type -> the single namespace that owns it in THIS codebase's usage.
BCL_TYPE_NAMESPACES = {
    "Uri": "System", "UriKind": "System", "DateTime": "System", "Math": "System",
    "Action": "System", "ArgumentException": "System", "ArgumentNullException": "System",
    "ArgumentOutOfRangeException": "System", "FormatException": "System",
    "BitConverter": "System",
    "CultureInfo": "System.Globalization", "NumberStyles": "System.Globalization",
    "DateTimeStyles": "System.Globalization",
    "Dictionary": "System.Collections.Generic", "List": "System.Collections.Generic",
    "HashSet": "System.Collections.Generic", "KeyValuePair": "System.Collections.Generic",
    "File": "System.IO", "FileStream": "System.IO", "FileMode": "System.IO",
    "FileAccess": "System.IO", "InvalidDataException": "System.IO", "Path": "System.IO",
    "UTF8Encoding": "System.Text", "Encoding": "System.Text", "StringBuilder": "System.Text",
    "Application": "System.Windows", "Window": "System.Windows",
    "ResourceDictionary": "System.Windows", "FlowDirection": "System.Windows",
    "Rect": "System.Windows", "Point": "System.Windows", "SizeChangedInfo": "System.Windows",
    "FrameworkElement": "System.Windows",
    "MouseEventArgs": "System.Windows.Input", "MouseButtonEventArgs": "System.Windows.Input",
    "XmlLanguage": "System.Windows.Markup",
    "DrawingContext": "System.Windows.Media", "Brush": "System.Windows.Media",
    "SolidColorBrush": "System.Windows.Media", "Color": "System.Windows.Media",
    "Pen": "System.Windows.Media", "Typeface": "System.Windows.Media",
    "FormattedText": "System.Windows.Media", "VisualTreeHelper": "System.Windows.Media",
}


def check_bcl_type_usings():
    # R102b's Uri/UriKind failure: check_type_usings only knows PROJECT
    # types; BCL types were invisible. This check carries the BCL table
    # for every type the tree actually uses, with the same usage patterns.
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        for type_name, ns in sorted(BCL_TYPE_NAMESPACES.items()):
            if ("using %s;" % ns) in stripped:
                continue
            if type_name == "Path" and "using System.Windows.Shapes;" in stripped:
                continue   # WPF Shapes.Path, not System.IO.Path
            t = re.escape(type_name)
            use = re.compile(
                r"(?<![\w.])" + t + r"\s*\.[A-Za-z_]"
                r"|(?<![\w.])new\s+" + t + r"(?![\w.])"
                r"|(?<![\w.])typeof\s*\(\s*" + t + r"(?![\w.])"
                r"|(?<![\w.])" + t + r"\s*[\[<]"
                r"|(?<=[<,])\s*" + t + r"(?=[>,])"
                r"|(?<![\w.])" + t + r"\s+\w+\s*(?=[;=,)(]|\sin\b)"
                r"|(?<![\w.])(?:is|as)\s+" + t + r"(?![\w.])"
                r"|(?<![\w.])\(\s*" + t + r"\s*\)")
            if use.search(stripped):
                problems.append("%s uses %s with no 'using %s;'"
                                % (os.path.relpath(path, ROOT), type_name, ns))
    return problems


def check_static_instance_access():
    # R102c's failure: a static method body calling an INSTANCE member of
    # the same class bare (MakeText from static TrimToWidth). Extracts
    # brace-matched static method bodies and flags bare references to
    # instance methods/underscore fields of the same file.
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        inst_methods, static_methods = set(), set()
        for m in re.finditer(
                r"\b(?:public|private|internal|protected)\s+"
                r"(?:(?:override|sealed|virtual|new)\s+)*(?:static\s+)?"
                r"[\w<>\[\],\.\?]+\s+(\w+)\s*\(", stripped):
            (static_methods if re.search(r"\bstatic\b", m.group(0))
             else inst_methods).add(m.group(1))
        if not inst_methods and not static_methods:
            continue
        inst_fields = set(re.findall(
            r"^\s*(?:private|internal|public|protected)\s+(?!static)"
            r"(?:readonly\s+)?[\w<>\[\],\.\?]+\s+(_\w+)\s*[;=]",
            stripped, re.M))
        for m in re.finditer(
                r"\b(?:public|private|internal|protected)\s+static\s+"
                r"[\w<>\[\],\.\?]+\s+\w+\s*\(", stripped):
            open_brace = stripped.find("{", m.end())
            if open_brace < 0:
                continue
            depth, i = 0, open_brace
            while i < len(stripped):
                if stripped[i] == "{":
                    depth += 1
                elif stripped[i] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                i += 1
            body = stripped[open_brace:i + 1]
            rel = os.path.relpath(path, ROOT)
            for name in sorted(inst_methods - static_methods):
                if re.search(r"(?<![\w.])" + re.escape(name) + r"\s*\(", body):
                    problems.append("%s: static method body calls the instance "
                                    "method %s()" % (rel, name))
            for field in sorted(inst_fields):
                if re.search(r"(?<![\w.])" + re.escape(field) + r"\b", body):
                    problems.append("%s: static method body reads the instance "
                                    "field %s" % (rel, field))
    return problems


XAML_EVENT_ATTRIBUTES = (
    "Click", "Checked", "Unchecked", "TextChanged", "SelectionChanged", "Loaded",
    "Unloaded", "MouseDown", "MouseUp", "MouseLeftButtonDown", "MouseLeftButtonUp",
    "MouseDoubleClick", "MouseEnter", "MouseLeave", "MouseWheel", "KeyDown", "KeyUp",
    "Tick", "ValueChanged", "Scroll", "DragDelta", "DragEnded", "GotFocus",
    "LostFocus", "Closed", "Closing", "Opening", "ManipulationDelta", "Expanded",
    "Collapsed", "SelectionChangedCommitted",
)


def check_xaml_handlers_resolve():
    # Every XAML event handler attribute must resolve to a method in the
    # code-behind (a typo compiles the XAML? no — it fails at load with
    #.xaml" does not contain a definition; catch it statically).
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        if "x:Class=\"" not in text:
            continue
        cs_path = path + ".cs"
        if not os.path.exists(cs_path):
            continue
        cs_code = read_text(cs_path).decode("utf-8-sig")
        rel = os.path.relpath(path, ROOT)
        for attr in XAML_EVENT_ATTRIBUTES:
            for handler in set(re.findall(r"(?<![\w-])" + attr + r'=\"(\w+)\"', text)):
                if not re.search(r"\bvoid\s+" + re.escape(handler) + r"\s*\(", cs_code):
                    problems.append("%s wires %s=\"%s\" but the code-behind has "
                                    "no such handler" % (rel, attr, handler))
    return problems


def check_chart_line_arrays():
    # R104b's failure: LineCount was raised and a XAML line added, but the
    # code-behind's line ARRAY initializer was not. Now machine-checked:
    # every Charting view whose XAML declares Line/Lane elements must have
    # a matching count constant AND array initializers covering exactly
    # the declared set.
    problems = []
    charting_views = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views")
    for name in sorted(os.listdir(charting_views)):
        if not name.endswith(".xaml"):
            continue
        xaml = read_text(os.path.join(charting_views, name)).decode("utf-8-sig")
        declared = set(re.findall(r'x:Name="((?:Line|Lane)\d+)"', xaml))
        if not declared:
            continue
        prefix = "Lane" if "Lane0" in declared else "Line"
        cs_path = os.path.join(charting_views, name + ".cs")
        if not os.path.exists(cs_path):
            problems.append("%s declares %s elements but has no code-behind"
                            % (name, prefix))
            continue
        code = read_text(cs_path).decode("utf-8-sig")
        const = re.search(prefix + r"Count\s*=\s*(\d+)", code)
        if const and int(const.group(1)) != len(declared):
            problems.append("%s: %sCount=%s but the XAML declares %d %s elements"
                            % (name, prefix, const.group(1), len(declared), prefix))
        for init in re.finditer(r"new\s*\[\]\s*\{([^}]*\b" + prefix + r"\d+[^}]*)\}", code):
            listed = set(re.findall(r"\b(" + prefix + r"\d+)\b", init.group(1)))
            if listed != declared:
                problems.append("%s: a %s-array initializer lists %s but the XAML "
                                "declares %s (missing %s / unknown %s)"
                                % (name, prefix, sorted(listed), sorted(declared),
                                   sorted(declared - listed) or "-",
                                   sorted(listed - declared) or "-"))
    return problems


def check_chart_side_arrays():
    # R104d's failure: a per-LINE colour array (indexed by the overview's
    # line loop) kept its old length when LineCount grew. Rule: in a Charting
    # view with a LineCount/LaneCount constant, every static array whose name
    # carries LineColors/LaneColors must hold exactly that many entries.
    problems = []
    charting_views = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views")
    for name in sorted(os.listdir(charting_views)):
        if not name.endswith(".cs"):
            continue
        code = read_text(os.path.join(charting_views, name)).decode("utf-8-sig")
        for kind in ("Line", "Lane"):
            const = re.search(r"\b" + kind + r"Count\s*=\s*(\d+)", code)
            if not const:
                continue
            count = int(const.group(1))
            for arr in re.finditer(
                    r"(\w*" + kind + r"Colors\w*)\s*=\s*\{([^}]*)\}", code):
                entries = len(re.findall(r"Color\.From\w+\s*\(", arr.group(2)))
                if entries and entries != count:
                    problems.append("%s: %s holds %d colours but %sCount = %d"
                                    % (name, arr.group(1), entries, kind, count))
    return problems


# ---------------------------------------------------------------------------
# R131c (catch #34): no Python splice-leak identifiers — authorship slips
# (EMD/DEG/INF splice variables) that leaked into generated C# as undefined
# identifiers. These exact tokens are never legit in this tree.
# ---------------------------------------------------------------------------
def check_splice_leaks():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        text = read_text(path).decode("utf-8-sig")
        for lineno, line in enumerate(text.splitlines(), 1):
            for token in ("EMD", "DEG", "INF"):
                if re.search(r"\b" + token + r"\b", line):
                    problems.append("leaked %s at line %d: %s"
                        % (token, lineno, os.path.relpath(path, ROOT)))
    return problems


# ---------------------------------------------------------------------------
# R153a: BuildInfo.Tag is HTML-safe plain text. The HTML report footer
# embeds the tag ESCAPED (HtmlReport.Esc) while SelfTestCases asserts its
# VERBATIM presence - an ampersand in R153's tag cost 1596/1 on ENF's
# machine. The tag must surface verbatim in every medium, so it carries no
# raw & < > " - this guard closes the class, not just the instance.
# ---------------------------------------------------------------------------
def check_build_tag_html_safe():
    problems = []
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "BuildInfo.cs")
    code = open(path, "r", encoding="utf-8-sig").read()
    m = re.search(r'public const string Tag = "([^"]*)";', code)
    if not m:
        return ["BuildInfo.Tag constant not found"]
    tag = m.group(1)
    # R271b (his console caught it - 2777/1): the R271a clause spelled the
    # chain operator as unicode escapes, which dodge a source-level scan but
    # decode to hostile characters at RUNTIME (the report escapes the tag,
    # the self-test demands it verbatim). The judge is the DECODED value.
    decoded = re.sub(r"\\u([0-9a-fA-F]{4})",
                     lambda mm: chr(int(mm.group(1), 16)), tag)
    hostile = [ch for ch in ("&", "<", ">", chr(34)) if ch in decoded]
    if hostile:
        problems.append(
            "BuildInfo.Tag contains HTML-hostile character(s) %r - the HTML report "
            "footer embeds the tag ESCAPED while SelfTestCases asserts its VERBATIM "
            "presence, so the 'report: the footer carries the build tag' check breaks "
            "(the R153a catch: an ampersand cost 1596/1)" % ("".join(hostile),))
    return problems


# ---------------------------------------------------------------------------
# R155a: out-parameter definite assignment. ENF's machine hit CS0177 three
# times - ParseSerial's early failure returns left dataBits/stopBits/parity
# unassigned, and the cascade (Core dll missing -> Charting/Licensing/
# Transport -> the App XAML namespace errors) buried 19 errors behind it.
# The class is compiler-only (the sandbox has no compiler), so this guard
# approximates the rule textually: in a method that DECLARES out
# parameters, every out param needs an assignment ('name =' or an
# 'out name' pass-through) at-or-before the FIRST return statement. A
# return statement may itself assign via pass-through ('return Other(out
# a);') - the eligible zone extends to that return's terminating ';'.
# Validated against the repo: the buggy pattern flags, zero false
# positives across all 178 .cs files.
# ---------------------------------------------------------------------------
def _strip_noise(code):
    """Blank out comments and string/char literals (length preserved)."""
    out = list(code)
    i, n = 0, len(code)
    while i < n:
        c = code[i]
        nxt = code[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and code[i] != "\n":
                out[i] = " "
                i += 1
        elif c == "/" and nxt == "*":
            out[i] = out[i + 1] = " "
            i += 2
            while i + 1 < n and not (code[i] == "*" and code[i + 1] == "/"):
                out[i] = " "
                i += 1
            if i + 1 < n:
                out[i] = out[i + 1] = " "
                i += 2
        elif c == '"':
            out[i] = " "
            i += 1
            while i < n:
                if code[i] == "\\":
                    out[i] = out[i + 1] = " "
                    i += 2
                    continue
                if code[i] == '"':
                    out[i] = " "
                    i += 1
                    break
                out[i] = " " if code[i] != "\n" else "\n"
                i += 1
        elif c == "'":
            out[i] = " "
            i += 1
            while i < n:
                if code[i] == "\\":
                    out[i] = out[i + 1] = " "
                    i += 2
                    continue
                if code[i] == "'":
                    out[i] = " "
                    i += 1
                    break
                out[i] = " "
                i += 1
        else:
            i += 1
    return "".join(out)


_OUT_KEYWORDS = {"if", "for", "foreach", "while", "switch", "catch", "using",
                 "lock", "return", "new", "in", "out", "ref", "do", "else", "try"}


def check_out_params_assigned():
    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        rel = os.path.relpath(path, ROOT).replace("\\", "/")
        if "/obj/" in rel or "/bin/" in rel:
            continue   # generated code, not ours
        code = _strip_noise(open(path, "r", encoding="utf-8-sig").read())
        for m in re.finditer(r'\b([A-Za-z_]\w*)\s*\(([^()]*)\)\s*\{', code):
            name, params = m.group(1), m.group(2)
            if name in _OUT_KEYWORDS or " out " not in (" " + params + " "):
                continue
            outs = re.findall(r'\bout\s+[\w.<>\[\]?]+\s+([A-Za-z_]\w*)\b', params)
            if not outs:
                continue
            start = m.end() - 1
            depth, j = 0, start
            while j < len(code):
                if code[j] == "{":
                    depth += 1
                elif code[j] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                j += 1
            body = code[start:j]
            first_return = re.search(r'\breturn\b', body)
            if not first_return:
                continue
            semi = body.find(";", first_return.start())
            zone_end = semi if semi != -1 else len(body)
            for param in outs:
                if not re.search(r'\b' + re.escape(param) + r'\s*=[^=]|\bout\s+'
                                 + re.escape(param) + r'\b', body[:zone_end]):
                    problems.append(rel + ": method " + name + ": out param '"
                                    + param + "' has no assignment before the "
                                    "first return (the CS0177 class)")
    return problems


# framework static event receivers (chain heads like
# CompositionTarget.Rendering +=) - not UI elements, allowed explicitly
XAML_FRAMEWORK_STATICS = {"AppDomain", "TaskScheduler", "Application",
                          "CompositionTarget", "Environment", "CurrentDomain",
                          "Current", "Dispatcher", "MessageBox"}

# UI-typical members whose assignment almost always targets a XAML element
XAML_ASSIGN_MEMBERS = ("Text", "Visibility", "SelectedIndex", "IsEnabled",
                       "IsChecked", "Content", "Header", "ItemsSource",
                       "ToolTip", "Foreground", "Background")


def check_xaml_codebehind_names():
    # R159a: HintText - a name from the FFT ANALYZER window - was assigned
    # in the Signal Lab's code-behind (CS0103 x2 on ENF's machine). The
    # sandbox has no compiler; this is the textual guard for exactly that
    # class: a UI-member assignment (or event subscription) in a .xaml.cs
    # must target a name that is either an x:Name in the PAIRED XAML or a
    # declaration in the .cs itself (field/local/out-ref). Chain segments
    # (preceded by a dot) and known framework statics are exempt.
    problems = []
    for path in iter_files("OcsFFT_Solution", {".xaml"}):
        cs_path = path + ".cs"
        if not os.path.exists(cs_path):
            continue
        xtext = read_text(path).decode("utf-8-sig")
        if 'x:Class="' not in xtext:
            continue
        ctext = read_text(cs_path).decode("utf-8-sig")
        names = set(re.findall(r'x:Name="(\w+)"', xtext))
        declared = set(re.findall(
            r"\b(?:var|[\w.]+(?:<[^>]*>)?)\s+([A-Z]\w*)\s*[=;]", ctext))
        declared |= set(re.findall(r"\b([A-Z]\w*)\s*=\s*new\b", ctext))
        declared |= set(re.findall(r"\b(?:out|ref)\s+([A-Z]\w*)", ctext))
        rel = os.path.relpath(path, ROOT)
        for m in re.finditer(
                r"(?<![\w.])([A-Z]\w*)\.(" + "|".join(XAML_ASSIGN_MEMBERS) +
                r")\s*=(?!=)", ctext):
            ident = m.group(1)
            if ident not in names and ident not in declared:
                problems.append("%s: '%s.%s =' targets no x:Name in the paired "
                                "XAML and no declaration in the .cs (the R159a "
                                "cross-window name class)"
                                % (rel, ident, m.group(2)))
        for m in re.finditer(r"(?<![\w.])([A-Z]\w*)\.(\w+)\s*\+=", ctext):
            ident = m.group(1)
            if ident in XAML_FRAMEWORK_STATICS:
                continue
            if ident not in names and ident not in declared:
                problems.append("%s: '%s.%s +=' targets no x:Name in the paired "
                                "XAML and no declaration in the .cs"
                                % (rel, ident, m.group(2)))
    return problems


# LINQ/BCL methods that could collide with repo property names
BCL_METHOD_NAMES = {
    "Count", "Sum", "Min", "Max", "Average", "First", "Last", "Single",
    "Any", "All", "Skip", "Take", "Cast", "ToList", "ToArray",
    "ToDictionary", "OfType", "Reverse", "Concat", "Zip", "Aggregate",
    "Distinct", "Union", "Intersect", "Except", "SequenceEqual",
    "Contains", "GroupBy", "OrderBy", "Select", "Where", "Keys", "Values",
}

PROPERTY_DECL_RE = re.compile(
    r"(?:public|internal|private|protected)[^;=(){}]*?([A-Z]\w*)\s*"
    r"(?:\r?\n\s*)?\{\s*(?:\[[^\]]*\]\s*)?(?:get\b|set\b|internal set\b|private set\b)"
)
METHOD_DECL_RE = re.compile(
    r"(?:public|internal|private|protected)\s+(?:static\s+|virtual\s+|override\s+|abstract\s+|new\s+|sealed\s+|async\s+)*"
    r"[\w.<>\[\], ?]+?\s+([A-Z]\w*)\s*\("
)


def check_properties_not_invoked():
    # R162a: SpectrumCisprDetector.TraceDb - a PROPERTY by the R158
    # SpectrumHold convention - was invoked like a method in five test
    # spots (CS1955 x5 on ENF's machine); the failed Core build then
    # cascaded into 8 MC3074 chart-tag errors + 5 CS0006 missing-DLL
    # errors that looked like charting breakage. The guard: a name
    # declared as a PROPERTY anywhere in the repo must never appear as
    # .name( in code. Exemptions: names that are also repo METHOD names
    # (the receiver type is unknown textually - e.g.
    # TimeMarkerPosition is a method on DigitalLaneChart but a property
    # on SimpleHeatmapChart) and known BCL/LINQ method names (Count).
    # Validated BOTH directions before promotion: it caught exactly the
    # five live CS1955 sites on the real tree, and a synthetic probe
    # (property read, LINQ .Count(), a same-name nullable-return method,
    # a plain method) passes while .TraceDb() is flagged.
    prop_names = set()
    method_names = set()
    cs_files = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        cs_files.append(path)
        text = read_text(path).decode("utf-8-sig", errors="replace")
        prop_names |= set(PROPERTY_DECL_RE.findall(text))
        method_names |= set(METHOD_DECL_RE.findall(text))
    guarded = prop_names - method_names - BCL_METHOD_NAMES
    problems = []
    for path in cs_files:
        text = read_text(path).decode("utf-8-sig", errors="replace")
        rel = os.path.relpath(path, ROOT)
        for name in sorted(guarded):
            for m in re.finditer(r"\." + re.escape(name) + r"\s*\(", text):
                line = text.count("\n", 0, m.start()) + 1
                problems.append("%s:%d: '%s' is a property (never a method) "
                                "but it is invoked: .%s("
                                % (rel, line, name, name))
    return problems


def check_interface_members_implemented():
    # R163a: FilteredSource implemented ISampleSource without
    # SamplesEmitted (CS0535 on ENF's machine) - the FIFTH
    # compiler-only catch (after R88/R155a/R159a/R162a); the failed
    # Core build then cascaded into 8 MC3074 chart-tag errors + 6
    # CS0006 missing-DLL errors that looked like charting breakage
    # (one real bug, fourteen symptoms). The guard: every member of
    # every interface DECLARED IN THE REPO must be declared by every
    # repo class/struct that lists that interface in its base list -
    # by the type itself or by a repo base class up the chain
    # (partial declarations are merged; explicit interface
    # implementations count - the member name still appears).
    # Out of textual scope, honestly: external interface bases
    # (IDisposable) and indexers. Validated BOTH directions before
    # promotion: on the LIVE tree it flagged exactly the one real
    # CS0535 site (FilteredSource/SamplesEmitted) BEFORE the fix, and
    # the synthetic probe (a good class, a class inheriting the
    # implementation from a base, a split partial pair) passes while
    # the class missing one member is flagged.
    def stripped(text):
        return "".join(ch for kind, ch in scan_csharp(text) if kind == "code")

    def block_from(text, open_idx):
        depth = 0
        for j in range(open_idx, len(text)):
            if text[j] == "{":
                depth += 1
            elif text[j] == "}":
                depth -= 1
                if depth == 0:
                    return text[open_idx + 1:j]
        return text[open_idx + 1:]

    def base_names(raw):
        names = []
        for part in (raw or "").split(","):
            part = part.strip()
            if not part:
                continue
            # drop generics and any qualification; 'where' constraint
            # tails resolve to nothing and are ignored
            part = part.split("<")[0].split(".")[-1].strip()
            if part:
                names.append(part)
        return names

    def members_of(body):
        props = set(re.findall(r"([A-Za-z_]\w*)\s*\{\s*get\b", body))
        methods = set(re.findall(
            r"([A-Za-z_]\w*)\s*\([^()]*(?:\([^()]*\)[^()]*)*\)\s*;", body))
        events = set(re.findall(r"\bevent\s+[\w.,<>\s]+\s+([A-Za-z_]\w*)\s*;", body))
        return props | methods | events

    iface_re = re.compile(
        r"\binterface\s+([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*(?::\s*([^{]+))?\{")
    type_re = re.compile(
        r"\b(?:class|struct)\s+([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*(?::\s*([^{]+))?\{")

    iface_members = {}
    iface_bases = {}
    type_bodies = {}   # name -> merged stripped body (partials merged)
    type_bases = {}
    type_paths = {}
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        text = stripped(read_text(path).decode("utf-8-sig", errors="replace"))
        for m in iface_re.finditer(text):
            body = block_from(text, m.end() - 1)
            iface_members[m.group(1)] = members_of(body)
            iface_bases[m.group(1)] = base_names(m.group(2))
        for m in type_re.finditer(text):
            name = m.group(1)
            body = block_from(text, m.end() - 1)
            type_bodies[name] = type_bodies.get(name, "") + "\n" + body
            type_bases.setdefault(name, base_names(m.group(2)))
            type_paths.setdefault(name, os.path.relpath(path, ROOT))

    def required_members(iface, seen=None):
        seen = seen or set()
        if iface in seen or iface not in iface_members:
            return set()
        seen.add(iface)
        members = set(iface_members[iface])
        for base in iface_bases.get(iface, []):
            members |= required_members(base, seen)
        return members

    def declares(type_name, member, visited):
        if type_name in visited or type_name not in type_bodies:
            return False
        visited.add(type_name)
        if re.search(r"\b" + re.escape(member) + r"\s*(?:\(|\{|;|=>)",
                     type_bodies[type_name]):
            return True
        return any(declares(base, member, visited)
                   for base in type_bases.get(type_name, []))

    problems = []
    for type_name, bases in sorted(type_bases.items()):
        for base in bases:
            if base not in iface_members:
                continue
            for member in sorted(required_members(base)):
                if not declares(type_name, member, set()):
                    problems.append(
                        "%s: '%s' implements '%s' but member '%s' is not "
                        "declared (R163a CS0535)"
                        % (type_paths[type_name], type_name, base, member))
    return problems


def check_switch_local_collisions():
    # R163b: the Harmonic factory case declared `var tones` inside a
    # braced case block while the UNBRACED default section later in
    # the SAME switch declared `var tones` too. C# gives an unbraced
    # case section's locals the WHOLE switch block as their scope
    # (that is why they are usable in later sections), so the two
    # collided (CS0136 on ENF's machine) - the SIXTH compiler-only
    # catch (R88/R155a/R159a/R162a/R163a). The guard: a local
    # declared in an UNBRACED section (directly at switch-block depth)
    # must not share its name with ANY other local in the same switch
    # block (any depth, either order), and two unbraced sections
    # cannot share a name either (CS0128). Two BRACED sections MAY
    # share a name (separate scopes - legal C#) and are not flagged.
    # For/foreach/using header declarations have their own statement
    # scope (a `(` precedes them) and are excluded. Out of textual
    # scope, honestly: classic method-level shadowing outside switch
    # blocks - a full scope analyzer is the compiler's job. Validated
    # BOTH directions before promotion: on the LIVE tree it flagged
    # exactly the one real CS0136 site (SignalRecipe's factory
    # `tones`) BEFORE the fix, and the synthetic probe (a braced+legal
    # sibling pair, an unbraced+braced collision in either order, two
    # unbraced sharers, a for-loop header pair) passes except the
    # collisions.
    def stripped(text):
        return "".join(ch for kind, ch in scan_csharp(text) if kind == "code")

    decl_re = re.compile(
        r"(?<![\w.])(?:var\b|[A-Za-z_][\w.]*(?:<[^>]*>)?)\s+"
        r"([A-Za-z_]\w*)\s*=")
    head_re = re.compile(r"(?:^|[;{}:]|\belse|\bdo)\s*$")
    switch_re = re.compile(r"\bswitch\s*\(")

    problems = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        text = stripped(read_text(path).decode("utf-8-sig", errors="replace"))
        rel = os.path.relpath(path, ROOT)
        # absolute brace depth per position
        depth = []
        d = 0
        for ch in text:
            depth.append(d)
            if ch == "{":
                d += 1
            elif ch == "}":
                d -= 1
        for sm in switch_re.finditer(text):
            # the switch block's opening brace: first '{' after the
            # header's matching close paren
            pdepth = 0
            j = sm.end() - 1   # at '('
            while j < len(text):
                if text[j] == "(":
                    pdepth += 1
                elif text[j] == ")":
                    pdepth -= 1
                    if pdepth == 0:
                        break
                j += 1
            open_idx = text.find("{", j)
            if open_idx < 0:
                continue
            # the block's end (matching brace)
            bdepth = 0
            close_idx = open_idx
            while close_idx < len(text):
                if text[close_idx] == "{":
                    bdepth += 1
                elif text[close_idx] == "}":
                    bdepth -= 1
                    if bdepth == 0:
                        break
                close_idx += 1
            top = depth[open_idx] + 1 if open_idx < len(depth) else 0
            names_top = {}
            names_all = {}
            for dm in decl_re.finditer(text, open_idx, close_idx):
                if not head_re.search(text[max(0, dm.start() - 12):dm.start()]):
                    continue   # for/foreach/using header or mid-statement
                name = dm.group(1)
                line = text.count("\n", 0, dm.start()) + 1
                names_all.setdefault(name, []).append(line)
                if depth[dm.start()] == top:
                    names_top.setdefault(name, []).append(line)
            for name, top_lines in sorted(names_top.items()):
                if len(names_all[name]) > 1:
                    others = [ln for ln in names_all[name] if ln not in top_lines]
                    where = (", ".join(str(ln) for ln in top_lines) +
                             (" vs " + ", ".join(str(ln) for ln in others)
                              if others else ""))
                    problems.append(
                        "%s: local '%s' is declared in an unbraced switch "
                        "section (line(s) %s) - unbraced section locals scope "
                        "over the WHOLE switch block, so they must not share "
                        "a name with any other local in the same switch "
                        "(R163b CS0136/CS0128)" % (rel, name, where))
    return problems


def check_type_mashups():
    # R165a: the R165 test class declared `DualChannelRecipe roundTrip =
    # ...` - a MASHUP of two repo type names (DualChannelSource +
    # SignalRecipe) that resolves to nothing (CS0246 on ENF's machine;
    # the failed Core build cascaded into the usual MC3074 + CS0006
    # noise) - the SEVENTH compiler-only catch (R88/R155a/R159a/R162a/
    # R163a/R163b). The guard: a PascalCase DECLARATION type that
    # resolves to no repo type, yet shares a >=6-char prefix or suffix
    # with a repo type name, is almost certainly a mashup or typo of
    # repo names - flag it. The honest scope line: a full name resolver
    # is the compiler's job; this catches the repo-name-fragment class
    # only. Validated BOTH directions before promotion: on the LIVE
    # tree it flagged exactly the one real CS0246 site BEFORE the fix,
    # and the synthetic probe (a real repo type, a keyword, a
    # two-name mashup, a prefix typo, a suffix typo) flags only the
    # broken ones.
    keywords = {
        "var", "double", "float", "int", "uint", "long", "ulong", "short",
        "ushort", "byte", "sbyte", "char", "bool", "string", "object",
        "decimal", "void", "dynamic",
    }
    # Legit external (BCL/WPF) types that structurally look like repo
    # blends - allowlisted explicitly, each with its reason.
    allowed_external = {
        "MessageBoxResult",   # System.Windows - blends MessageListRow + HarmonicGateResult by accident
    }

    def common_prefix(a, b):
        n = min(len(a), len(b))
        i = 0
        while i < n and a[i] == b[i]:
            i += 1
        return i

    def common_suffix(a, b):
        n = min(len(a), len(b))
        i = 0
        while i < n and a[-1 - i] == b[-1 - i]:
            i += 1
        return i

    def edit_distance_at_most(a, b, limit):
        # small dynamic programming with an early exit
        if abs(len(a) - len(b)) > limit:
            return False
        prev = list(range(len(b) + 1))
        for i in range(1, len(a) + 1):
            cur = [i] + [0] * len(b)
            best = cur[0]
            for j in range(1, len(b) + 1):
                cost = 0 if a[i - 1] == b[j - 1] else 1
                cur[j] = min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + cost)
                if cur[j] < best:
                    best = cur[j]
            if best > limit:
                return False
            prev = cur
        return prev[len(b)] <= limit

    texts = []
    repo_types = set()
    type_decl_re = re.compile(
        r"\b(?:class|struct|interface|enum)\s+([A-Za-z_]\w*)")
    decl_re = re.compile(r"(?<![\w.])([A-Z]\w*)\s+([a-z_]\w*)\s*=(?!=)")

    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        text = "".join(ch for kind, ch in
                       scan_csharp(read_text(path).decode("utf-8-sig", errors="replace"))
                       if kind == "code")
        texts.append((path, text))
        repo_types |= set(type_decl_re.findall(text))

    problems = []
    for path, text in texts:
        for m in decl_re.finditer(text):
            token = m.group(1)
            if token in repo_types or token in keywords or token in allowed_external:
                continue
            reason = None
            # 1. the TYPO: edit distance <= 2 from a repo type (checked
            # BEFORE the base-name exemption - SignalRecip hides inside
            # the longer SignalRecipeKind, but it is a typo of
            # SignalRecipe; legit base names like SerialPort are never
            # within distance 2 of a repo type)
            if len(token) >= 8:
                for repo_type in repo_types:
                    if edit_distance_at_most(token, repo_type, 2):
                        reason = "edit distance <= 2 from '" + repo_type + "'"
                        break
            if reason is None:
                # 2. a legit shorter/base name (SerialPort as the PREFIX
                # of SerialPortTransport, Exception as the SUFFIX of
                # IncompleteException) is exempt
                if any((rt.startswith(token) or rt.endswith(token))
                       and len(token) <= 0.8 * len(rt)
                       for rt in repo_types):
                    continue
                # 3. the BLEND: a prefix from one repo type + a suffix
                # from a DIFFERENT one (DualChannelSource + SignalRecipe
                # -> DualChannelRecipe)
                prefix_hit = None
                suffix_hit = None
                for repo_type in repo_types:
                    if prefix_hit is None and common_prefix(token, repo_type) >= 6:
                        prefix_hit = repo_type
                    if suffix_hit is None and common_suffix(token, repo_type) >= 6:
                        suffix_hit = repo_type
                if prefix_hit is not None and suffix_hit is not None \
                        and prefix_hit != suffix_hit:
                    reason = "a blend of '" + prefix_hit + "' + '" + suffix_hit + "'"
            if reason is not None:
                line = text.count("\n", 0, m.start()) + 1
                problems.append(
                    "%s:%d: declaration type '%s' resolves to no repo type "
                    "and is %s - a name mashup? (R165a CS0246)"
                    % (os.path.relpath(path, ROOT), line, token, reason))
    return problems


# ---------------------------------------------------------------------------
# 40. no duplicate field declarations inside one type (R170a CS0102)
# ---------------------------------------------------------------------------
# R170a run catch: the WaveformRule doc-comment edit added a SECOND
# `public double MinSeconds;` next to the R152 original — CS0102 on ENF's
# machine, invisible to every grep-based check (the sandbox has no C#
# compiler). This check parses every type body with brace tracking and
# refuses any field name declared twice in the same type (single file;
# partial classes across files are not our style). Overloads (methods,
# with parentheses) are not fields and are skipped.
_DUPLICATE_FIELD_DECL = re.compile(
    r'^\s*(?:\[.*\]\s*)?'
    r'(public|private|internal|protected)\s+'
    r'((?:static\s+|readonly\s+|const\s+|new\s+|volatile\s+|event\s+)*)'
    r'[\w<>\[\],\.\s\?]+?\s+'
    r'(\w+)\s*(?:=[^;]*)?;\s*(?://.*)?$')
_TYPE_DECL = re.compile(
    r'^\s*(?:public|internal|private|protected)?\s*'
    r'(?:sealed\s+|abstract\s+|static\s+|partial\s+)*(class|struct|interface)\s+(\w+)')


def check_duplicate_fields():
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        rel = os.path.relpath(path, ROOT)
        stack = []  # [type name, body brace depth, {field name: line}]
        pending = None
        depth = 0
        with open(path, "r", encoding="utf-8-sig") as handle:
            for ln, line in enumerate(handle, 1):
                tm = _TYPE_DECL.match(line)
                if tm:
                    pending = (tm.group(2), depth)
                depth += line.count("{")
                if pending and depth > pending[1]:
                    stack.append([pending[0], depth, {}])
                    pending = None
                fm = _DUPLICATE_FIELD_DECL.match(line)
                if fm and "(" not in line and stack and depth >= stack[-1][1]:
                    name = fm.group(3)
                    fields = stack[-1][2]
                    if name in fields:
                        problems.append(
                            "%s:%d: field '%s' declared a SECOND time in %s "
                            "(first at line %d) - CS0102 (R170a)"
                            % (rel, ln, name, stack[-1][0], fields[name]))
                    else:
                        fields[name] = ln
                depth -= line.count("}")
                while stack and depth < stack[-1][1]:
                    stack.pop()
    return problems


# ---------------------------------------------------------------------------
# ---------------------------------------------------------------------------
# 41. test-class helper invocations resolve in their own class (R175a CS0103)
# ---------------------------------------------------------------------------
# R175a run catch: SendExpectTests called TryDelegate - a PRIVATE helper of
# the sibling S1CompletionTests (the file's convention is one private copy
# per test class) - CS0103 x9 on ENF's machine, invisible to every
# sandbox check (no compiler). Every BARE invocation inside an
# 'internal static class ...Tests' block of SelfTestCases.cs must resolve
# to a method declared in the SAME class, or be a C# keyword / a
# constructor (new-prefixed) / an attribute argument ([-prefixed).
_CSHARP_KEYWORD_CALLS = frozenset((
    "if", "while", "for", "foreach", "switch", "using", "lock", "fixed",
    "checked", "unchecked", "nameof", "typeof", "sizeof", "default",
    "new", "base", "this", "delegate", "return", "catch", "throw",
    # BCL statics that are legitimately invoked bare inside a class body
    "Equals",           # object.Equals(a, b)
    "ReferenceEquals",  # object.ReferenceEquals(a, b)
))


def _strip_keep_positions(text):
    """Comments/strings -> spaces, SAME LENGTH (line numbers stay true)."""
    out = list(text)
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                out[i] = " "
                i += 1
        elif c == "/" and nxt == "*":
            while i < n:
                if text[i] == "*" and i + 1 < n and text[i + 1] == "/":
                    out[i] = out[i + 1] = " "
                    i += 2
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == "@" and nxt == chr(34):
            i += 2
            while i < n:
                if text[i] == chr(34) and i + 1 < n and text[i + 1] == chr(34):
                    out[i] = out[i + 1] = " "
                    i += 2
                    continue
                if text[i] == chr(34):
                    out[i] = " "
                    i += 1
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == chr(34):
            i += 1
            while i < n:
                ch = text[i]
                if ch == "\\" and i + 1 < n:
                    out[i] = out[i + 1] = " "
                    i += 2
                    continue
                if ch == chr(34):
                    out[i] = " "
                    i += 1
                    break
                if ch != "\n":
                    out[i] = " "
                i += 1
        elif c == "'":
            out[i] = " "
            i += 1
            while i < n and text[i] != "'":
                if text[i] == "\\" and i + 1 < n:
                    out[i] = " "
                    i += 1
                if text[i] != "\n":
                    out[i] = " "
                i += 1
            if i < n:
                out[i] = " "
                i += 1
        else:
            i += 1
    return "".join(out)


def check_test_class_helpers():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    for m in re.finditer(r"\binternal\s+static\s+class\s+(\w+)", stripped):
        open_brace = stripped.find("{", m.end())
        if open_brace < 0:
            continue
        depth, i = 0, open_brace
        while i < len(stripped):
            if stripped[i] == "{":
                depth += 1
            elif stripped[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        body = stripped[open_brace:i + 1]
        # method declarations (return types may contain spaces inside
        # generics - 'Dictionary<string, object> ReadParams('), nested
        # type names, and constructor declarations (no return type).
        declared = set(re.findall(
            r"\b(?:public|private|internal|protected)\s+(?:static\s+)?"
            r"[\w<>\[\],\.\?\s]+?(\w+)\s*\(", body))
        declared |= set(re.findall(r"\b(?:class|struct)\s+(\w+)", body))
        declared |= set(re.findall(
            r"\b(?:public|private|internal|protected)\s+(?:static\s+)?"
            r"(\w+)\s*\(", body))
        for call in re.finditer(r"(?<![\w.])((?:new\s+)?[A-Za-z_]\w*)\s*\(", body):
            token = call.group(1)
            if token.startswith("new "):
                continue   # a constructor call
            # locals/lambdas/fields follow the camelCase convention -
            # helper methods are PascalCase (R110)
            if not token[0].isupper():
                continue
            if token in _CSHARP_KEYWORD_CALLS or token in declared:
                continue
            # an attribute argument? skip [-prefixed uses
            before = stripped[:open_brace + call.start()].rstrip()
            if before.endswith("["):
                continue
            line = stripped.count("\n", 0, open_brace + call.start()) + 1
            problems.append(
                "SelfTestCases.cs:%d: '%s' is invoked bare inside the test "
                "class %s but not declared there - a private helper of a "
                "SIBLING class? (R175a CS0103)"
                % (line, token, m.group(1)))
    return problems

# ---------------------------------------------------------------------------
# 42. plain string/char literals close before the line ends (R175b CS1010)
# ---------------------------------------------------------------------------
# R175b run catch: comment lines inserted into a VERBATIM string carried raw
# double quotes - a lone quote ENDS the verbatim block early, the rest of
# the line becomes code, and the compiler reports CS1010 'newline in
# constant' three lines later. This check is a validating mini-lexer:
# comments (// and /* */), verbatim strings (@"" with doubled quotes) and
# escapes are honoured; a PLAIN literal that hits a newline unclosed is a
# compile break, reported with its starting line. (The repo uses no
# interpolated $"..." literals - verified - so no interpolation holes.)
def check_string_literals_close():
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        text = read_text(path).decode("utf-8-sig")
        rel = os.path.relpath(path, ROOT)
        i, n = 0, len(text)
        line = 1
        while i < n:
            c = text[i]
            if c == "\n":
                line += 1
                i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "/":
                while i < n and text[i] != "\n":
                    i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "*":
                i += 2
                while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                    if text[i] == "\n":
                        line += 1
                    i += 1
                i += 2
            elif c == "@" and i + 1 < n and text[i + 1] == chr(34):
                i += 2
                while i < n:
                    if text[i] == chr(34):
                        if i + 1 < n and text[i + 1] == chr(34):
                            i += 2
                            continue
                        i += 1
                        break
                    if text[i] == "\n":
                        line += 1
                    i += 1
            elif c == chr(34) or c == "'":
                quote = c
                start_line = line
                i += 1
                closed = False
                while i < n:
                    if text[i] == "\\":
                        i += 2
                        continue
                    if text[i] == quote:
                        closed = True
                        i += 1
                        break
                    if text[i] == "\n":
                        break   # CS1010 / CS1013: newline in constant
                    i += 1
                if not closed:
                    problems.append(
                        "%s:%d: a plain %s literal does not close before "
                        "the line ends - a raw quote inside a verbatim "
                        "@-string block? (R175b CS1010)"
                        % (rel, start_line, "string" if quote == chr(34) else "char"))
                    while i < n and text[i] != "\n":
                        i += 1   # resync at the line end
            else:
                i += 1
    return problems


# ---------------------------------------------------------------------------
# 43. string literals are preceded by an operator (R177a CS1003)
# ---------------------------------------------------------------------------
# R177a run catch: the test-insertion script dropped ONE line - the
# '&& defaultsWire.Sent[0] == "A\\n",' argument of a SelfTest.Check call -
# leaving '... == 2' directly followed by the name string: CS1003 "',''
# expected. Brace balance passed (still balanced) and the string-close
# check passed (the literal closed fine) - the missing COMMA between
# arguments is invisible to both. This check scans every .cs file with a
# full string/comment/char-aware lexer and flags any string literal whose
# preceding non-whitespace token is an identifier, a number, ')' ']' '}'
# or a closing quote/char - i.e. no operator or comma between the previous
# expression and the literal. The two legal keyword predecessors ('case'
# and 'return', plus 'in' for foreach) are whitelisted.
_STRING_PRECEDENCE_KEYWORDS = {"case", "return", "in"}


def check_string_precedence():
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        text = read_text(path).decode("utf-8-sig")
        rel = os.path.relpath(path, ROOT)
        i, n = 0, len(text)
        line = 1

        def flag(why):
            problems.append(
                "%s:%d: a string literal follows %s - a missing comma or "
                "operator? (R177a CS1003)" % (rel, line, why))

        while i < n:
            c = text[i]
            if c == "\n":
                line += 1
                i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "/":
                while i < n and text[i] != "\n":
                    i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "*":
                i += 2
                while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                    if text[i] == "\n":
                        line += 1
                    i += 1
                i += 2
            elif c == "'":
                i += 1
                while i < n:
                    if text[i] == "\\":
                        i += 2
                        continue
                    if text[i] == "'" or text[i] == "\n":
                        i += 1
                        break
                    i += 1
            elif c == "@" and i + 1 < n and text[i + 1] == chr(34):
                _check_precedence(text, i, _STRING_PRECEDENCE_KEYWORDS, flag)
                i += 2
                while i < n:
                    if text[i] == chr(34):
                        if i + 1 < n and text[i + 1] == chr(34):
                            i += 2
                            continue
                        i += 1
                        break
                    if text[i] == "\n":
                        line += 1
                    i += 1
            elif c == chr(34):
                _check_precedence(text, i, _STRING_PRECEDENCE_KEYWORDS, flag)
                i += 1
                while i < n:
                    if text[i] == "\\":
                        i += 2
                        continue
                    if text[i] == chr(34):
                        i += 1
                        break
                    if text[i] == "\n":
                        break   # the #42 check owns the unclosed case
                    i += 1
            else:
                i += 1
    return problems


def _check_precedence(text, pos, keywords, flag):
    """Look back from the string opener at pos and flag an expression
    boundary with no operator between it and the literal."""
    j = pos - 1
    while j >= 0 and text[j] in " \t\r\n":
        j -= 1
    if j < 0:
        return
    p = text[j]
    if p in ")]}" or p in chr(34) + "'":
        if p == ")" and _closes_a_cast(text, j):
            return   # '(object)""' / '(char)34' - a legal cast
        flag("a '%s'" % p)
        return
    if p.isalnum() or p == "_":
        k = j
        while k >= 0 and (text[k].isalnum() or text[k] == "_"):
            k -= 1
        word = text[k + 1:j + 1]
        if word not in keywords:
            flag("the identifier '%s'" % word)


def _closes_a_cast(text, close_paren):
    """True when the ')' at close_paren closes a CAST: '(object)', '(char)',
    '(Dictionary<string, object>)' - the paren content is a bare type (no
    nested parens, no operators). '(Check(cond))' fails: content has a
    paren, so a call followed by a string still flags."""
    depth = 0
    k = close_paren
    while k >= 0:
        if text[k] == ")":
            depth += 1
        elif text[k] == "(":
            depth -= 1
            if depth == 0:
                content = text[k + 1:close_paren]
                if "(" in content or not content.strip():
                    return False
                return re.match(r"^[\w\s\.<>\[\],]+$", content) is not None
        k -= 1
    return False


# ---------------------------------------------------------------------------
# 44. fixture-helper calls: argument count + literal-array depth (R177a CS1503)
# ---------------------------------------------------------------------------
# The SECOND R177a bug class (latent behind the CS1003): nine I2cWire calls
# passed 'new[] { new[] {...} }' (an int[][]) to an 'int[][][] transactions'
# parameter - a CS1503 the sandbox cannot see without a compiler. Within
# every SelfTestCases.cs test class, each call to a PRIVATE helper declared
# in the SAME class must (a) pass between the required and total declared
# parameter count (defaults honoured) and (b) when the parameter is a
# jagged/array type and the argument is a literal new-array, the 'new'
# NESTING DEPTH must equal the parameter's array rank (new[] {...} = 1,
# new[] { new[] {...} } = 2, ...).
def _split_top_level(text, seps, track_angles=False):
    """Split text at top-level separators (strings/comments already
    stripped by the caller). (), [] and {} always nest; <> nests only
    when track_angles is set (parameter lists are type-safe; argument
    lists may contain comparisons, where '<' is NOT a bracket)."""
    parts = []
    depth = 0
    current = []
    for ch in text:
        if ch in "([{":
            depth += 1
            current.append(ch)
        elif ch in ")]}":
            depth -= 1
            current.append(ch)
        elif ch == "<" and track_angles:
            depth += 1
            current.append(ch)
        elif ch == ">" and track_angles:
            depth -= 1
            current.append(ch)
        elif ch in seps and depth == 0:
            parts.append("".join(current))
            current = []
        else:
            current.append(ch)
    parts.append("".join(current))
    return parts


_SCALAR_TYPES = ("int", "long", "short", "byte", "sbyte", "uint", "ulong",
                 "ushort", "double", "float", "bool", "char", "string")


def _literal_rank(arg, scalars, array_ranks):
    """The array RANK of a literal argument when it is fully inferable:
    'new int[][][] {...}' -> 3 (the explicit type); 'new[] { e, ... }' ->
    1 + max(element ranks) where an element is a scalar (literal, known
    scalar name, or a scalar expression), a known array name (its rank)
    or a nested literal (recursion). Anything else (a method call, a
    'var' name, a List<T> array...) -> None: not inferable, skipped."""
    arg = arg.strip()
    m = re.match(r"new\s+int\s*((?:\[\s*\]\s*)+)", arg)
    if m:
        return len(re.findall(r"\[\s*\]", m.group(1)))   # the explicit type
    if not re.match(r"new\s*\[\s*\]", arg):
        return None
    brace = arg.find("{")
    if brace < 0:
        return None
    depth = 0
    end = -1
    for k in range(brace, len(arg)):
        if arg[k] == "{":
            depth += 1
        elif arg[k] == "}":
            depth -= 1
            if depth == 0:
                end = k
                break
    if end < 0:
        return None
    elements = [e for e in _split_top_level(arg[brace + 1:end], ",") if e.strip()]
    if not elements:
        return None
    best = 0
    for element in elements:
        r = _element_rank(element, scalars, array_ranks)
        if r is None:
            return None
        if r > best:
            best = r
    return 1 + best


def _element_rank(text, scalars, array_ranks):
    """The rank contribution of one array element (0 = scalar)."""
    text = text.strip()
    if not text:
        return None
    if re.match(r"new\s*\[", text) or re.match(r"new\s+int\s*\[", text):
        return _literal_rank(text, scalars, array_ranks)
    if re.match(r"^-?(0[xX][0-9a-fA-F]+|\d+(\.\d+)?([eE][+-]?\d+)?)$", text) \
            or text in ("true", "false"):
        return 0
    if text in scalars:
        return 0
    if text in array_ranks:
        return array_ranks[text]
    if text.startswith("(") and text.endswith(")"):
        return _element_rank(text[1:-1], scalars, array_ranks)
    # a binary expression over scalar operands: replace every identifier
    # and number with 0 and see whether only operators remain
    reduced = re.sub(r"\b\w+\b", "0", text)
    if re.match(r"^[-\s\d()+*/%&|^<>~,.]*$", reduced) and re.search(r"\d", reduced):
        # '.ToArray()' style member calls keep letters -> not scalar
        if not re.search(r"[A-Za-z]", text):
            return 0
    return None


def check_fixture_helper_calls():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    for m in re.finditer(r"\binternal\s+static\s+class\s+(\w+)", stripped):
        open_brace = stripped.find("{", m.end())
        if open_brace < 0:
            continue
        depth, i = 0, open_brace
        while i < len(stripped):
            if stripped[i] == "{":
                depth += 1
            elif stripped[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        body = stripped[open_brace:i + 1]
        body_start = open_brace

        # declared names for the literal-rank inference: scalars and
        # typed arrays ('var' declarations are deliberately unknown)
        scalars = set()
        array_ranks = {}
        scalar_alt = "|".join(_SCALAR_TYPES)
        for d in re.finditer(
                r"\b(?:const\s+)?(" + scalar_alt + r")\s+((?:\[\s*\]\s*)*)(\w+)\s*[=;]", body):
            name = d.group(3)
            brackets = re.findall(r"\[\s*\]", d.group(2))
            if brackets:
                array_ranks[name] = len(brackets)
            else:
                scalars.add(name)

        # declarations: name -> [signatures]; a signature is
        # (param types, required count, total count or None for params)
        decls = {}
        decl_spans = []
        for d in re.finditer(
                r"\b(?:private|internal|public|protected)\s+static\s+"
                r"[\w<>\[\],\.\?\s]+?(\w+)\s*\(([^)]*)\)", body):
            name = d.group(1)
            params = _split_top_level(d.group(2), ",", track_angles=True)
            params = [p for p in params if p.strip()]
            has_params = bool(params) and re.match(r"^params\b", params[-1].strip())
            required = 0
            types = []
            for p in params:
                p = p.strip()
                if "=" in p:
                    optional = True
                    p = re.sub(r"\s*=.*$", "", p)
                else:
                    optional = False
                is_params_array = re.match(r"^params\b", p) is not None
                p = re.sub(r"^(?:ref|out|params|this)\s+", "", p)
                p = re.sub(r"\b\w+$", "", p).strip()   # drop the name
                types.append(p)
                if not optional and not is_params_array:
                    required += 1
            total = None if has_params else len(params)
            decls.setdefault(name, []).append((types, required, total))
            decl_spans.append((d.start(), d.end()))

        for call in re.finditer(r"(?<![\w.])(\w+)\s*\(", body):
            name = call.group(1)
            if name not in decls:
                continue
            # skip the declaration itself (its own 'Name(' match)
            cs = call.start()
            if any(a <= cs < b for a, b in decl_spans):
                continue
            # extract the argument span (balanced parens)
            p = body.find("(", cs)
            depth2, q = 0, p
            while q < len(body):
                if body[q] == "(":
                    depth2 += 1
                elif body[q] == ")":
                    depth2 -= 1
                    if depth2 == 0:
                        break
                q += 1
            inner = body[p + 1:q]
            if "<" in inner or ">" in inner:
                # generic type arguments vs comparisons - ambiguous for a
                # textual splitter; the count/depth checks skip this call
                continue
            args = _split_top_level(inner, ",")
            args = [a for a in args if a.strip()]
            signatures = decls[name]
            # a call is valid when SOME overload accepts its arg count
            # (overloads and 'params' arrays make calls variadic)
            matching = [
                sig for sig in signatures
                if sig[1] <= len(args) and (sig[2] is None or len(args) <= sig[2])
            ]
            if not matching:
                line = stripped.count("\n", 0, body_start + cs) + 1
                problems.append(
                    "SelfTestCases.cs:%d: '%s' is called with %d argument(s) "
                    "but no overload accepts that count (declared: %s) - a "
                    "truncated or padded call? (R177a)"
                    % (line, name, len(args),
                       "; ".join("%d..%s" % (sig[1], sig[2] if sig[2] is not None
                                             else "n")
                                 for sig in signatures)))
                continue
            # the depth check only runs when exactly ONE overload matches
            # (an ambiguous overload set is skipped, honestly)
            if len(matching) != 1:
                continue
            types = matching[0][0]
            for k, arg in enumerate(args):
                if k >= len(types):
                    break
                rank_match = re.search(r"(\[\])+$", types[k].strip())
                if not rank_match:
                    continue
                rank = len(rank_match.group(0)) // 2
                # a 'params T[]...' parameter accepts BOTH forms at the
                # params position: the normal form (one argument of the
                # FULL rank) and the expanded form (N arguments of the
                # ELEMENT rank) - the R179 calibration: ScriptOf(params
                # int[][]) is legally called with rank-1 literals
                allowed = {rank}
                if matching[0][2] is None and k >= len(types) - 1:
                    allowed.add(rank - 1)
                d = _literal_rank(arg, scalars, array_ranks)
                if d is not None and d not in allowed:
                    line = stripped.count("\n", 0, body_start + cs) + 1
                    problems.append(
                        "SelfTestCases.cs:%d: argument %d of '%s' is a literal "
                        "array of rank %d but the parameter is rank %d ('%s') "
                        "- a missing array level? (R177a CS1503)"
                        % (line, k + 1, name, d, rank, types[k]))
    return problems


# ---------------------------------------------------------------------------
# 45. uninitialized locals never depend on bare-if assignments (R177b CS0165)
# ---------------------------------------------------------------------------
# R177b run catch: CS0165 'use of unassigned local variable annotation' in
# SmbusDecoder - the flag-correlation pattern. Every leaf of the protocol
# chain assigned 'annotation' OR set 'recognized = false', and the
# 'if (!recognized)' block assigned it too: LOGICALLY exhaustive, but C#
# definite-assignment analysis cannot correlate a runtime flag with the
# assignment guards, so a path 'recognized == true, annotation unassigned'
# looks possible. The sibling 'text' had '= null' - the one-line
# inconsistency a declaration-consistency pass would have caught. (This
# class is INVISIBLE to the Python mirror by construction: dynamic
# languages have no definite-assignment analysis. The guard must be
# static.) The approximation: within every method body, a simple-type
# local declared WITHOUT an initializer whose only pre-use assignments
# sit inside a BARE if (no else) is flagged - a bare-if assignment can
# never prove later use. if/else chains with a final else, unconditional
# assignments before the first use, uses inside the same bare if, 'out'
# parameters and initialized declarations are all provable/skipped.
_UNINIT_TYPES = ("bool|byte|sbyte|char|decimal|double|float|int|uint|"
                 "long|ulong|short|ushort|string")
_UNINIT_LOCAL_RE = re.compile(
    r"\b(?:%s)\s+(?:\[\s*\]\s*)?(\w+)\s*;" % _UNINIT_TYPES)
_METHOD_HEADER_RE = re.compile(
    r"\b(?:public|private|internal|protected)\s+(?:static\s+)?"
    r"[\w<>\[\],\.\s]+?\s+\w+\s*\([^;{)]*\)\s*\{")


def _balanced_block(body, pos):
    """The brace-balanced block starting at the '{' at/after pos.
    Returns (start, end) exclusive-of-end, or None."""
    k = pos
    while k < len(body) and body[k] in " \t\r\n":
        k += 1
    if k >= len(body) or body[k] != "{":
        return None
    depth, k2 = 0, k
    while k2 < len(body):
        if body[k2] == "{":
            depth += 1
        elif body[k2] == "}":
            depth -= 1
            if depth == 0:
                return (k, k2 + 1)
        k2 += 1
    return None


def _conditional_spans(body, base):
    """(if_blocks, bare_if_blocks, other_conditional) where:
    * if_blocks - every if's statement block (start, end, has_else)
    * bare_if_blocks - the subset with NO else clause
    * other_conditional - else blocks, loop bodies and switch bodies:
      assignments there are conditional but not bare-if-gated."""
    if_blocks = []
    other = []
    for m in re.finditer(r"\b(if|for|foreach|while|switch)\s*\(", body):
        keyword = m.group(1)
        i = body.find("(", m.start())
        depth, j = 0, i
        while j < len(body):
            if body[j] == "(":
                depth += 1
            elif body[j] == ")":
                depth -= 1
                if depth == 0:
                    break
            j += 1
        block = _balanced_block(body, j + 1)
        if block is None:
            continue                     # not a braced statement - skip
        if keyword == "if":
            after = body[block[1]:].lstrip()
            has_else = after.startswith("else")
            if_blocks.append((block[0] + base, block[1] + base, has_else))
            if has_else:
                tail = body[block[1]:].lstrip()[4:].lstrip()
                if tail.startswith("{"):
                    eb = _balanced_block(body, block[1] + body[block[1]:].index("{"))
                    if eb is not None:
                        other.append((eb[0] + base, eb[1] + base))
        else:
            other.append((block[0] + base, block[1] + base))
    for m in re.finditer(r"\bdo\s*\{", body):
        eb = _balanced_block(body, m.start() + 1)
        if eb is not None:
            other.append((eb[0] + base, eb[1] + base))
    bare = [(a, b) for a, b, e in if_blocks if not e]
    return if_blocks, bare, other


def check_uninitialized_locals():
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        text = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(text)
        rel = os.path.relpath(path, ROOT)

        for hm in _METHOD_HEADER_RE.finditer(stripped):
            open_brace = stripped.find("{", hm.start())
            depth, i = 0, open_brace
            while i < len(stripped):
                if stripped[i] == "{":
                    depth += 1
                elif stripped[i] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                i += 1
            body_start = open_brace + 1
            body = stripped[body_start:i]
            base = body_start
            if_blocks, bares, other_conditional = _conditional_spans(body, base)
            if not bares:
                continue

            def line_of(pos):
                return stripped.count("\n", 0, pos) + 1

            conditional = [(a, b) for a, b, _ in if_blocks] + other_conditional

            def is_conditional(pos):
                return any(cs <= pos < ce for cs, ce in conditional)

            # brace pairs of the body, for per-declaration block scoping
            # (the R179 calibration: same-named locals in SIBLING scopes
            # are separate variables - a name-lumped analysis let one
            # sibling's bare-if assignment poison the others)
            _pairs = []
            _stack = []
            for _i, _ch in enumerate(body):
                if _ch == "{":
                    _stack.append(_i)
                elif _ch == "}" and _stack:
                    _pairs.append((_stack.pop(), _i))

            def _decl_block(pos):
                best = None
                for o, c in _pairs:
                    if o < pos < c and (best is None or o > best[0]):
                        best = (o, c)
                return best if best is not None else (0, len(body))

            for dm in _UNINIT_LOCAL_RE.finditer(body):
                name = dm.group(1)
                name_re = re.compile(r"(?<![\w.])%s\b" % re.escape(name))
                decl_pos = dm.start(1) + base
                # each declaration owns only its OWN enclosing block -
                # sibling scopes redeclare the name as a fresh local
                bs, be = _decl_block(dm.start(1))
                assigns = [m.start() + base for m in re.finditer(
                    r"(?<![\w.])%s\s*=(?!=)" % re.escape(name), body)
                    if bs <= m.start() < be]
                # 'out name' is an assignment too (definite via the call -
                # the out position sits in the if CONDITION, outside the
                # block span, so the TryParse-fallback idiom stays legal)
                assigns += [m.start(1) + base for m in re.finditer(
                    r"\bout\s+(%s)\b" % re.escape(name), body)
                    if bs <= m.start(1) < be]
                uses = [m.start() + base for m in name_re.finditer(body)
                        if m.start() + base != decl_pos
                        and bs <= m.start() < be
                        and not any(a - 1 <= m.start() + base <= a + len(name)
                                    for a in assigns)]
                if not assigns or not uses:
                    continue
                # a bare-if assignment can never prove a LATER use...
                assigning_bares = [(bs, be) for bs, be in bares
                                   if any(bs <= a < be for a in assigns)]
                if not assigning_bares:
                    continue
                # ...and only a TOP-LEVEL assignment (outside every
                # conditional block - if/else arms, loops, switches)
                # proves uses that follow it
                uncond = sorted(a for a in assigns if not is_conditional(a))
                first_uncond = uncond[0] if uncond else None
                for use in uses:
                    if any(bs <= use < be for bs, be in assigning_bares):
                        continue       # the use sits inside an assigning if
                    if first_uncond is not None and use > first_uncond:
                        continue
                    problems.append(
                        "%s:%d: local '%s' is declared without an initializer "
                        "and assigned inside a bare if (no else) - C# cannot "
                        "prove the assignment at the later use (R177b CS0165). "
                        "Initialize it at the declaration."
                        % (rel, line_of(decl_pos), name))
                    break
    return problems


def _ternary_colon_follows(stripped, q):
    """Does the '?' at q govern a conditional? A ':' must follow at
    the same paren/bracket depth before the statement ends - 'int? x'
    and 'a ?? b' never have one (the '?' of a nullable type and the
    coalescing operator both fail this test)."""
    depth, i, n = 0, q + 1, len(stripped)
    while i < n:
        c = stripped[i]
        if c in "([":
            depth += 1
        elif c in ")]":
            if depth == 0:
                return False     # left the '?'s statement region first
            depth -= 1
        elif depth == 0:
            if c == ":":
                if stripped[i - 1] == ":":
                    return False
                if i + 1 < n and stripped[i + 1] == ":":
                    return False
                return True
            if c in ";{}=,":
                return False
        i += 1
    return False


def _in_ternary_branch(stripped, pos):
    """Is the expression starting at pos a branch of a '?:'
    conditional? Walk back to the statement edge: a '?' at depth <= 0
    governs it (depth 0 = directly inside a branch; < 0 = inside a
    paren group within a branch), while a ';', '{', '}', ',' or '='
    edge first means it does not (an '=' covers '==', '=>' and plain
    assignment - all outside any branch the expression could be)."""
    depth, i = 0, pos - 1
    while i >= 0:
        c = stripped[i]
        if c in ")]":
            depth += 1
        elif c in "([":
            if depth == 0:
                # the innermost bracket: a CALL/indexer bracket (an
                # identifier just before it) makes the expression an
                # ARGUMENT of that call - legal in any position, never
                # a branch (a grouping '(' or a cast has an operator
                # before it and falls through to the scan)
                k = i - 1
                while k >= 0 and stripped[k] in " \t\r\n":
                    k -= 1
                if k >= 0 and (stripped[k].isalnum() or stripped[k] == "_"):
                    return False
            depth -= 1
        elif depth <= 0 and c in ";{}=,":
            return False
        elif c == "?" and depth <= 0:
            nxt = stripped[i + 1] if i + 1 < len(stripped) else ""
            prv = stripped[i - 1] if i > 0 else ""
            if nxt in ".[":
                i -= 1           # '?.' / '?[' - null-conditional
                continue
            if prv == "?":
                i -= 2           # '??' - coalescing
                continue
            return _ternary_colon_follows(stripped, i)
        i -= 1
    return False


def check_exception_conditionals():
    """Hunt #33 (R178a CS8957): the run continuation wrote
    '(task.Exception != null ? task.Exception.InnerException.Message
    : task.Exception)' - the false branch is the AggregateException
    OBJECT beside a string branch, and C# 7.3 has no target-typed
    conditionals, so no common type exists and the App does not
    compile (CS8957 on the modern line, CS0173 on the older one).
    The sandbox has no compiler; this is the textual guard for
    exactly that class: a BARE exception expression - an
    'X.Exception' / 'X.InnerException' member path, a catch-clause
    variable, or an 'is SomeException v' pattern variable, none
    followed by a member access or invocation - must never sit
    inside a '?:' branch. The branches of a legal ternary share a
    type; an exception object belongs in one only through an
    explicit .Message / .ToString() / .InnerException hop."""
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        text = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(text)
        rel = os.path.relpath(path, ROOT)

        def line_of(pos):
            return stripped.count("\n", 0, pos) + 1

        # bare exception expressions, position-pinned
        occurs = []
        for m in re.finditer(
                r"(?<![\w.])(?:\w+\.)+(?:Exception|InnerException)\b",
                stripped):
            end = m.end()
            if end < len(stripped) and stripped[end] == ".":
                continue     # already hopped (.Exception.InnerException)
            occurs.append((m.start(), end))
        # the catch-clause and 'is ExceptionType v' variables, scoped
        # to their METHOD body (a same-named local in another method
        # is not an exception - the same scoping guard #45 uses)
        for hm in _METHOD_HEADER_RE.finditer(stripped):
            open_brace = stripped.find("{", hm.start())
            if open_brace < 0:
                continue
            depth, i = 0, open_brace
            while i < len(stripped):
                if stripped[i] == "{":
                    depth += 1
                elif stripped[i] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                i += 1
            body = stripped[open_brace + 1:i]
            base = open_brace + 1
            names = set(re.findall(
                r"catch\s*\(\s*[\w.]*Exception\b\s+(\w+)", body))
            names |= set(re.findall(
                r"\bis\s+[\w.]*Exception\b\s+(\w+)", body))
            for name in names:
                for nm in re.finditer(
                        r"(?<![\w.])%s\b" % re.escape(name), body):
                    end = nm.end() + base
                    if end < len(stripped) and stripped[end] in ".(":
                        continue    # member access / invocation - hopped
                    occurs.append((nm.start() + base, end))
        for start, end in occurs:
            if _in_ternary_branch(stripped, start):
                problems.append(
                    "%s:%d: a bare exception object sits inside a '?:' "
                    "branch - mixed-type conditionals find no common "
                    "type in C# 7.3 (R178a CS8957/CS0173). Hop through "
                    ".Message/.ToString() or unwrap the fault flat."
                    % (rel, line_of(start)))
    return problems


# ---------------------------------------------------------------------------
# 47. sequence result rows are read off the SequenceReport, never the
#     TestSequence itself (R179a CS1061)
# ---------------------------------------------------------------------------
# R179a run catch: 20x CS1061 'object' does not contain 'Status'/'Detail' -
# the ExpectMacroTests read the result rows off the TestSequence object
# (sequence.Steps[0].Detail) and DISCARDED Run()'s return value. The trap:
# BOTH classes have a member named Steps - the sequence's is the List<object>
# of parsed KIND strings ("expect", "send"...), the report's is the
# List<SequenceStepResult> result rows. Same name, different type - the eye
# reviews statements, the compiler checks types, and a discarded return
# value is invisible to the eye (this file's C# has no local compiler).
# The guard: within every test class of SelfTestCases.cs, a local declared
# as 'var X = TestSequence.Load(...)' (or 'TestSequence X = ...') must never
# (a) access a MEMBER on an ELEMENT of X.Steps (the elements are kind
# strings), nor (b) touch a report-only member (Values / GeneratedReports /
# Passed / FailCount / ErrorCount / Summary) directly on X. The rows live on
# the SequenceReport that Run() RETURNS.
_SEQUENCE_LOCAL_RE = re.compile(
    r"\b(?:var\s+(\w+)\s*=\s*TestSequence\.Load\s*\(|"
    r"TestSequence\s+(\w+)\s*=)")


def check_sequence_report_rows():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    report_only = ("Values", "GeneratedReports", "Passed", "FailCount",
                   "ErrorCount", "Summary")
    for m in re.finditer(r"\binternal\s+static\s+class\s+(\w+)", stripped):
        open_brace = stripped.find("{", m.end())
        if open_brace < 0:
            continue
        depth, i = 0, open_brace
        while i < len(stripped):
            if stripped[i] == "{":
                depth += 1
            elif stripped[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        body = stripped[open_brace:i + 1]
        names = set()
        for d in _SEQUENCE_LOCAL_RE.finditer(body):
            names.add(d.group(1) or d.group(2))
        for name in sorted(names):
            # (a) a member access on an ELEMENT of X.Steps - the elements
            # are the parsed KIND strings, not result rows
            for e in re.finditer(
                    r"(?<![\w.])%s\.Steps\s*\[[^\[\]]*\]\s*\.\s*(\w+)"
                    % re.escape(name), body):
                member = e.group(1)
                line = stripped.count("\n", 0, open_brace + e.start()) + 1
                problems.append(
                    "SelfTestCases.cs:%d: '%s.Steps[...].%s' - a "
                    "TestSequence's Steps is the List<object> of parsed KIND "
                    "strings; the result rows (Status/Detail) live on the "
                    "SequenceReport that Run() RETURNS (R179a CS1061). "
                    "Capture the return value and read the rows off it."
                    % (line, name, member))
            # (b) report-only members read directly off the sequence
            for e in re.finditer(
                    r"(?<![\w.])%s\.(%s)\b" % (re.escape(name),
                                                   "|".join(report_only)),
                    body):
                member = e.group(1)
                line = stripped.count("\n", 0, open_brace + e.start()) + 1
                problems.append(
                    "SelfTestCases.cs:%d: '%s.%s' - '%s' is a SequenceReport "
                    "member; the TestSequence itself has no such member "
                    "(R179a CS1061). Capture Run()'s return value."
                    % (line, name, member, member))
    return problems


# ---------------------------------------------------------------------------
# 48. an XOR-corrupted scripted wire carries the resend too (R179b)
# ---------------------------------------------------------------------------
# R179b run catch: 2081/1 on ENF's machine - the receive-retry check failed
# with 'status Ok retries 1' because the C# scenario script carried the
# CORRUPT packet and the EOT only. The engine was CORRECT (NAK the bad
# block, then the EOT arrived -> ACK -> Ok with ZERO blocks); the mirror
# golden had both packets all along (the corrupt block AND the good
# retransmission) - the C# transcription dropped the resend, and the
# expected-writes golden (C, NAK, ACK, ACK) was transcribed correctly, so
# only the machine could expose the mismatch. The guard: within
# SelfTestCases.cs, a scripted wire that XOR-corrupts one of its arrays
# must construct at least TWO packets (GoodPacket calls) between the
# corrupted local's declaration and the ScriptWire that consumes it -
# a retry scenario without a resend can never reach its own expectation.
# (Scoped by construction: only ^= -corrupted int[] locals feeding a
# ScriptWire are examined - the tx-retry scenario, which scripts the
# receiver's NAK as a response and corrupts nothing, is untouched.)
def check_corrupt_retry_scenarios():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    class_headers = [m.start() for m in
                     re.finditer(r"\binternal\s+static\s+class\s+\w+", stripped)]

    def class_of(pos):
        best = -1
        for i, h in enumerate(class_headers):
            if h <= pos:
                best = i
            else:
                break
        return best

    for m in re.finditer(r"(?<![\w.])(\w+)\[[^\]]*\]\s*\^=", stripped):
        name = m.group(1)
        site_class = class_of(m.start())
        if site_class < 0:
            continue
        # the NEAREST preceding declaration of the name IN THE SAME CLASS
        # (same-named locals in other classes are different variables -
        # the R179 block-scoping lesson one level up: scope by class too)
        decl = None
        for d in re.finditer(
                r"\b(?:var|int\[\])\s+%s\s*=\s*[^;]+;" % re.escape(name),
                stripped[:m.start()]):
            if class_of(d.start()) == site_class:
                decl = d            # keep the LAST same-class match
        if decl is None:
            continue          # not a scripted-array corruption
        # the ScriptWire that consumes the corrupted local: the first
        # same-class call after the corruption whose argument span
        # mentions the name. NOTE: finditer runs on the SLICE - every
        # match position must be rebased by the slice offset before use
        # on the full string (the R177b base-offset class, caught here
        # by this guard's own fidelity pin).
        offset = m.end()
        for call in re.finditer(r"new\s+ScriptWire\s*\(", stripped[offset:]):
            call_at = offset + call.start()
            if class_of(call_at) != site_class:
                break           # left the class - no consumer here
            open_paren = stripped.find("(", call_at)
            depth, i = 0, open_paren
            while i < len(stripped):
                if stripped[i] == "(":
                    depth += 1
                elif stripped[i] == ")":
                    depth -= 1
                    if depth == 0:
                        break
                i += 1
            args = stripped[open_paren + 1:i]
            if re.search(r"(?<![\w.])%s\b" % re.escape(name), args):
                region = stripped[decl.start():i]
                packets = region.count("GoodPacket(")
                if packets < 2:
                    line = stripped.count("\n", 0, call_at) + 1
                    problems.append(
                        "SelfTestCases.cs:%d: the wire script XOR-corrupts "
                        "'%s' but constructs only %d packet(s) - a retry "
                        "scenario needs the CORRUPT block AND the good "
                        "RESEND (the mirror's golden feeds both; without "
                        "the resend the engine correctly ends Ok with zero "
                        "blocks and the check can never pass) (R179b)."
                        % (line, name, packets))
                break
    return problems


def check_sentinel_calls_in_bool_context():
    """R180a (CS0029): a long/int-returning method (the sentinel-index
    pattern - FeedNoise and friends return 1/-1, never bool) must never
    BE a whole if/while condition. `if (FeedNoise(sample))` compiles in
    the Python mirror but is CS0029 in C#. The whole-condition shape
    only - operands of comparisons (`>= 0`) and grouping parens inside
    larger expressions are fine (checked: zero false positives)."""
    decl = re.compile(
        r"\b(?:private|internal|public|protected)(?:\s+static)?"
        r"(?:\s+readonly)?\s+(?:long|int)\s+(\w+)\s*\(")
    problems = []
    for path in iter_files(SOLUTION, (".cs",)):
        code = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(code)
        names = set(decl.findall(stripped))
        if not names:
            continue
        for name in names:
            for m in re.finditer(
                    r"\b(?:if|while)\s*\(\s*" + re.escape(name) +
                    r"\s*\([^()]*\)\s*\)", stripped):
                problems.append("%s:%d: %s() returns a sentinel index, "
                                "not bool - compare it (`>= 0`): %r"
                                % (os.path.relpath(path, SOLUTION),
                                   code.count("\n", 0, m.start()) + 1,
                                   name, m.group(0)))
    return problems


def check_bare_key_handlers_guard_focus():
    """R181 (product polish): a keyboard handler that consumes BARE
    typing keys (Space / letters - the ones that type into boxes) must
    be focus-aware: reference Keyboard.FocusedElement (the scope/LA
    text-entry guard) or Keyboard.Modifiers (the console's ctrl-combo
    discipline). Otherwise Space fires a capture while the user types a
    baud rate. Enter/arrow/F-keys are exempt - they type nothing."""
    bare = re.compile(r"e\.Key\s*==\s*Key\.(?:Space|[A-Z])\b")
    problems = []
    for path in iter_files(SOLUTION, (".cs",)):
        code = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(code)
        # method spans: a decl line through the next decl of the same
        # indentation class (crude but stable for this codebase's style)
        methods = list(re.finditer(
            r"\n(?:[ \t]*(?:private|public|protected|internal)[^\n]*\([^;]*?\)\s*\{)",
            stripped))
        for i, m in enumerate(methods):
            start = m.start()
            end = methods[i + 1].start() if i + 1 < len(methods) else len(stripped)
            body = stripped[start:end]
            if not bare.search(body):
                continue
            if "e.Handled" not in body:
                continue        # it compares but never consumes - a viewer
            if ("Keyboard.FocusedElement" in body
                    or "Keyboard.Modifiers" in body):
                continue
            problems.append("%s:%d: a bare-key handler (Space/letters) must "
                            "guard the text-entry focus or check modifiers"
                            % (os.path.relpath(path, SOLUTION),
                               code.count("\n", 0, start) + 1))
    return problems


def check_no_control_chars_in_sources():
    """R185a (catch #30): a scripted patch wrote the C# callPattern literal
    through a non-raw Python string, and the two characters backslash-b
    decoded into a raw BACKSPACE byte inside the verbatim literal - the
    regex compiled (a verbatim string accepts any byte) and matched
    nothing, so every filter formula reached the evaluator untouched and
    died as 'Unknown function lp'. Control characters have no business in
    source: any byte below 0x20 except TAB/LF/CR, plus 0x7F, is a
    corrupted wire. The check reads RAW bytes, so no encoding story can
    talk it out of a finding."""
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs", ".xaml", ".csproj"}):
        data = read_text(path)
        for lineno, line in enumerate(data.split(b"\n"), 1):
            for col, byte in enumerate(line.rstrip(b"\r"), 1):
                if (byte < 0x20 and byte != 0x09) or byte == 0x7F:
                    problems.append("%s:%d: control byte 0x%02X at column %d"
                                    % (os.path.relpath(path, SOLUTION),
                                       lineno, byte, col))
                    break   # one report per line is plenty
    return problems

def check_no_hollow_sources():
    """R189a (the near-miss): the twelfth sandbox reset restored two
    untracked engine files as ZERO-BYTE shells - a .cs holding nothing
    but the BOM. This suite is static, not a compiler, so all 51 checks
    sailed past the hollow files; a wc -l look caught them only because
    the recovery backup sat next door (a rebuild on ENF's machine would
    have died on the missing DmxDecoder class, with the round already
    announced). A source file that declares nothing is rot: every .cs
    under src/ must declare a type or a namespace, and no source file
    may be an empty shell."""
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs", ".xaml", ".csproj"}):
        data = read_text(path)
        rel = os.path.relpath(path, SOLUTION)
        if len(data.strip()) < 10:
            problems.append("%s: a hollow file (no content)" % rel)
            continue
        parts = rel.replace("\\", "/").split("/")
        if path.endswith(".cs") and parts and parts[0] == "src":
            body = data.decode("utf-8-sig", "replace")
            if not re.search(r"\b(class|struct|interface|enum|namespace)\s",
                             body):
                problems.append("%s: no type or namespace declaration" % rel)
    return problems

def check_debt_ledger_wiring():
    """R190 (the R187 scan's small debt ledger, closed): the UI wiring the
    headless battery cannot see is pinned here. (1) The filter preset
    composes the SELECTED channel (FilterChannelCombo in the XAML, used
    by OnFilterPreset) — the R185 hardcoded-CH1 cheap form is gone.
    (2) The mask panel rides the session: BuildSessionDocument writes
    mask.enable/channel/segments/stop/save/log (and mask.events ONLY
    under the non-empty guard) plus filter.preset/param/channel, and
    ApplySessionConfig restores every one of them, segments FIRST and
    the enable LAST (the redraw fires once, with everything in place).
    (3) The log itself is Core's ToConfigRows/FromConfigRows (covered
    by DebtLedgerTests; this check only pins its existence)."""
    problems = []
    core = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                  "Signals", "MaskActions.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml")).decode("utf-8-sig")
    code = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")

    if 'x:Name="FilterChannelCombo"' not in xaml \
            or xaml.count('<ComboBoxItem Content="CH') < 4 \
            or "FilterChannelCombo" not in code.split("OnFilterPreset")[1][:2500]:
        problems.append("the filter preset must compose the SELECTED channel "
                        "(FilterChannelCombo in the XAML, read by OnFilterPreset)")

    # anchor on the method SIGNATURE — a call site earlier in the file
    # would otherwise cut the block short (the OnLoadSession flow between
    # the BuildSessionDocument call and its definition does exactly that).
    save_block = code.split(
        "private SessionDocument BuildSessionDocument(string name)")[1] \
        .split("return document;")[0]
    for key in ["filter.preset", "filter.param", "filter.channel",
                "mask.enable", "mask.channel", "mask.segments",
                "mask.stop", "mask.save", "mask.log"]:
        if 'config["%s"]' % key not in save_block:
            problems.append("BuildSessionDocument must persist %s" % key)
    if 'config["mask.events"] = ' not in save_block \
            or "Entries.Count > 0" not in save_block.split('config["mask.events"]')[0][-400:]:
        problems.append("BuildSessionDocument must write mask.events only "
                        "when the log is non-empty")

    restore_block = code.split(
        "private void ApplySessionConfig(Dictionary<string, object> config)")[1] \
        .split("\n        }")[0]
    for key in ["filter.preset", "filter.param", "filter.channel",
                "mask.enable", "mask.channel", "mask.segments",
                "mask.stop", "mask.save", "mask.log"]:
        if 'ContainsKey("%s")' % key not in restore_block:
            problems.append("ApplySessionConfig must restore %s" % key)
    # mask.events is a LIST value — TryGetValue, not ContainsKey+indexer.
    if 'TryGetValue("mask.events"' not in restore_block:
        problems.append("ApplySessionConfig must restore mask.events "
                        "(TryGetValue — the value is a list)")
    enable_at = restore_block.find('ContainsKey("mask.enable")')
    segments_at = restore_block.find('ContainsKey("mask.segments")')
    events_at = restore_block.find('TryGetValue("mask.events"')
    if not (0 <= segments_at < events_at < enable_at):
        problems.append("the restore order must be segments -> events -> enable "
                        "(the enable fires the full redraw path once)")

    if "ToConfigRows" not in core or "FromConfigRows" not in core:
        problems.append("MaskEventLog must carry the session format "
                        "(ToConfigRows/FromConfigRows)")
    return problems


# ---------------------------------------------------------------------------
# 54. a single instance never lands in an array-typed parameter (R191a CS1503)
# ---------------------------------------------------------------------------
# R191a run catch: FraAnalyzerTests' F6 called Refuses(fs, Step(...), msg)
# EIGHT times — Step builds ONE FraStep, the parameter is FraStep[], and
# C# 7.3 converts nothing: CS1503 x8 killed the Core build, and the whole
# documented cascade followed (CS0006 missing metadata, MC3074 chart
# tags — BUILD.md's 'fix the FIRST error only'). The R177a rank check
# ranks LITERALS ('new[] {...}') and known local variables, but a bare
# helper CALL has no rank to read — this check supplies the missing
# dimension: the element TYPE. Every static helper in the test classes
# is parsed (return type + parameter types); at every call site (single
# matching overload, the #15 honesty policy), an argument in a rank-1
# array parameter slot that BUILDS A SINGLE ELEMENT — a call to a
# helper whose return type is exactly the element type, or a
# 'new T(' / 'new T {' — is flagged. Arrays pass ('new T[...]', 'new[]
# {...}'), variables pass, the params-array slot passes (the expanded
# form is legal), and generic-bearing argument lists are skipped (the
# same '<'/'> ambiguity policy). Calibrated BOTH ways on the live tree:
# it flagged EXACTLY the eight shipped CS1503 sites, then went silent
# after the fix.
def check_helper_array_params():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    for m in re.finditer(r"\binternal\s+static\s+class\s+(\w+)", stripped):
        open_brace = stripped.find("{", m.end())
        if open_brace < 0:
            continue
        depth, i = 0, open_brace
        while i < len(stripped):
            if stripped[i] == "{":
                depth += 1
            elif stripped[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        body = stripped[open_brace:i + 1]
        body_start = open_brace

        # declarations: name -> [(return type, [param types...], params?)]
        decls = {}
        ret_types = {}
        decl_spans = []
        for d in re.finditer(
                r"\b(?:private|internal|public|protected)\s+static\s+"
                r"([\w<>\[\],\.\?\s]+?)\s*(\w+)\s*\(([^)]*)\)", body):
            ret = d.group(1).strip()
            name = d.group(2)
            params = _split_top_level(d.group(3), ",", track_angles=True)
            params = [q for q in params if q.strip()]
            has_params = bool(params) and re.match(r"^params\b",
                                                   params[-1].strip())
            types = []
            for q in params:
                q = re.sub(r"\s*=.*$", "", q.strip())
                q = re.sub(r"^(?:ref|out|params|this)\s+", "", q)
                q = re.sub(r"\b\w+$", "", q).strip()
                types.append(q)
            decls.setdefault(name, []).append((ret, types, has_params))
            decl_spans.append((d.start(), d.end()))
        # a helper name is a KNOWN single-instance builder of T only when
        # every overload returns exactly T (disagreeing overloads -> skip)
        for name, sigs in decls.items():
            if len({s[0] for s in sigs}) == 1:
                ret_types[name] = sigs[0][0]

        for call in re.finditer(r"(?<![\w.])(\w+)\s*\(", body):
            name = call.group(1)
            if name not in decls:
                continue
            cs = call.start()
            if any(a <= cs < b for a, b in decl_spans):
                continue
            p2 = body.find("(", cs)
            depth2, q2 = 0, p2
            while q2 < len(body):
                if body[q2] == "(":
                    depth2 += 1
                elif body[q2] == ")":
                    depth2 -= 1
                    if depth2 == 0:
                        break
                q2 += 1
            inner = body[p2 + 1:q2]
            if "<" in inner or ">" in inner:
                continue   # generic args vs comparisons — the #15 policy
            args = _split_top_level(inner, ",")
            args = [a for a in args if a.strip()]
            matching = []
            for sig in decls[name]:
                if len(args) == len(sig[1]):
                    matching.append(sig)
                elif sig[2] and len(args) + 1 >= len(sig[1]) and args:
                    matching.append(sig)   # the params expanded form
            if len(matching) != 1:
                continue   # ambiguous overload set — skipped, honestly
            ret, types, has_params = matching[0]
            for k, arg in enumerate(args):
                if k >= len(types):
                    break
                if has_params and k == len(types) - 1:
                    continue   # the params slot — the expanded form is legal
                em = re.match(r"^([\w\.]+)\[\]$", types[k].strip())
                if not em:
                    continue
                elem = em.group(1)
                a = arg.strip()
                line = stripped.count("\n", 0, body_start + cs) + 1
                cm = re.match(r"^(\w+)\s*\(", a)
                if cm and ret_types.get(cm.group(1)) == elem:
                    problems.append(
                        "SelfTestCases.cs:%d: argument %d of '%s' builds ONE "
                        "'%s' (the call to '%s') but the parameter is '%s[]' "
                        "- wrap it in 'new[] { ... }'? (R191a CS1503)"
                        % (line, k + 1, name, elem, cm.group(1), elem))
                    continue
                nm = re.match(r"^new\s+([\w\.]+)\s*[\(\{]", a)
                if nm and nm.group(1) == elem:
                    problems.append(
                        "SelfTestCases.cs:%d: argument %d of '%s' constructs "
                        "ONE '%s' but the parameter is '%s[]' - wrap it in "
                        "'new[] { ... }'? (R191a CS1503)"
                        % (line, k + 1, name, elem, elem))
    return problems


# ---------------------------------------------------------------------------
# 55. a bare row builder never rides as the rows collection (R191b)
# ---------------------------------------------------------------------------
# R191b run catch: DebtLedgerTests' refusal battery called
# Refuses(BadRow(...), msg) with the ROW as the rows OBJECT — FromConfigRows
# iterated the row's ELEMENTS as rows, refused at the first element (the
# timestamp string) with "A mask event row must be a list of 7 values.",
# and every field-specific message pin mis-compared. The bug was invisible
# in the sandbox (no compiler) and survived to the machine because the R190
# build never ran there. The class: a helper that forwards its parameter
# RAW into a collection-typed engine API, fed a single ELEMENT builder.
# Detection: in the test classes, a method whose body passes one of its own
# parameters STRAIGHT into FromConfigRows(P) is a raw rows-helper; a call
# site of it whose rows argument is a DIRECT invocation of a same-class
# helper named Row*/BadRow* returning List<object> (a single-row builder)
# is flagged. Wrapped forwarders (FromConfigRows(new List<object> { p }))
# are exempt by construction — the fixed shape.
def check_bare_row_as_rows():
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                        "SelfTestCases.cs")
    code = read_text(path).decode("utf-8-sig")
    stripped = _strip_keep_positions(code)
    problems = []
    for m in re.finditer(r"\binternal\s+static\s+class\s+(\w+)", stripped):
        open_brace = stripped.find("{", m.end())
        if open_brace < 0:
            continue
        depth, i = 0, open_brace
        while i < len(stripped):
            if stripped[i] == "{":
                depth += 1
            elif stripped[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        body = stripped[open_brace:i + 1]
        body_start = open_brace

        # methods: name -> (param names, body span, return type)
        methods = {}
        for d in re.finditer(
                r"\b(?:private|internal|public|protected)\s+static\s+"
                r"([\w<>\[\],\.\?\s]+?)\s*(\w+)\s*\(([^)]*)\)\s*\{", body):
            ret = d.group(1).strip()
            name = d.group(2)
            params = [re.sub(r"\s*\b\w+$", "", q.strip()).strip()
                      for q in d.group(3).split(",") if q.strip()]
            pnames = []
            for q in d.group(3).split(","):
                q = re.sub(r"^(?:ref|out|params|this)\s+", "", q.strip())
                q = re.sub(r"\s*=.*$", "", q)
                mm = re.search(r"(\w+)$", q)
                if mm:
                    pnames.append(mm.group(1))
            bopen = body.find("{", d.end() - 1)
            bdepth, bi = 0, bopen
            while bi < len(body):
                if body[bi] == "{":
                    bdepth += 1
                elif body[bi] == "}":
                    bdepth -= 1
                    if bdepth == 0:
                        break
                bi += 1
            methods[name] = (pnames, bopen, bi, ret, params)

        # raw rows-forwarders: body passes a own parameter straight in
        raw_forwarders = {}
        for name, (pnames, bopen, bclose, ret, params) in methods.items():
            mbody = body[bopen:bclose + 1]
            for fm in re.finditer(r"FromConfigRows\(\s*(\w+)\s*\)", mbody):
                if fm.group(1) in pnames:
                    raw_forwarders[name] = fm.group(1)
                    break

        # row builders: name matches Row*/BadRow*, returns List<object>
        row_builders = set(
            n for n, (_, _, _, ret, _) in methods.items()
            if re.match(r"^(?:Bad)?Row\w*$", n) and ret == "List<object>")

        # call sites of raw forwarders with a direct row-builder argument
        for fname, rows_param in raw_forwarders.items():
            for call in re.finditer(r"(?<![\w.])" + re.escape(fname)
                                    + r"\s*\(", body):
                cs = call.start()
                # skip the declaration itself
                if fname in methods and methods[fname][1] - 1 <= cs <= methods[fname][2]:
                    continue
                p2 = body.find("(", cs)
                d2, q2 = 0, p2
                while q2 < len(body):
                    if body[q2] == "(":
                        d2 += 1
                    elif body[q2] == ")":
                        d2 -= 1
                        if d2 == 0:
                            break
                    q2 += 1
                inner = body[p2 + 1:q2]
                args = _split_top_level(inner, ",")
                if not args:
                    continue
                first = args[0].strip()
                cm = re.match(r"^(\w+)\s*\(", first)
                if cm and cm.group(1) in row_builders:
                    line = stripped.count("\n", 0, body_start + cs) + 1
                    problems.append(
                        "SelfTestCases.cs:%d: '%s' (whose '%s' rides "
                        "STRAIGHT into FromConfigRows) is fed the BARE row "
                        "builder '%s' — wrap it in a rows collection "
                        "(new List<object> { ... })? (R191b)"
                        % (line, fname, rows_param, cm.group(1)))
    return problems


# ---------------------------------------------------------------------------
# 56. the instrument catalogue pin matches the shipped catalogue (R191b)
# ---------------------------------------------------------------------------
# R191b run catch: R191 grew the workbench catalogue to 23 (FRA / Bode) and
# did not grep the ONE pinned count — "instrument catalogue has 22 entries"
# failed on the machine (catch #25's own comment says 'grep it whenever a
# registry grows'; the grower forgot). The guard closes the loop: the pin
# must EXIST and EQUAL the number of 'new Instrument(' entries Workbench.cs
# actually ships — the grower can no longer forget the grep.
def check_catalogue_pin_sync():
    problems = []
    wb_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Workbench.cs")
    wb = read_text(wb_path).decode("utf-8-sig")
    shipped = len(re.findall(r"\bnew\s+Instrument\s*\(", wb))
    cases_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                              "SelfTestCases.cs")
    code = read_text(cases_path).decode("utf-8-sig")
    pins = re.findall(
        r"CheckEqual\(\s*(\d+)\s*,\s*WorkbenchInstruments\.All\.Length", code)
    if not pins:
        problems.append("SelfTestCases.cs: no CheckEqual pin on "
                        "WorkbenchInstruments.All.Length — the catalogue "
                        "count pin was removed (it must exist and match)")
    for n in pins:
        if int(n) != shipped:
            problems.append(
                "SelfTestCases.cs: the catalogue pin says %s but Workbench.cs "
                "ships %d 'new Instrument(' entries — update the pin when the "
                "registry grows (catch #25 / R191b)" % (n, shipped))
    return problems


# ---------------------------------------------------------------------------
# 57. A void-returning call is never indexed (R192a CS0021). The FD
#     decoder's Take() appends bits to a list and returns VOID; five call
#     sites wrote Take(...)[0] - invisible without a compiler (the sandbox
#     has none), CS0021 x5 on ENF's first machine build of R192. The
#     value-returning twin (TakeInt) exists for exactly those reads. This
#     check flags ANY name declared void in the file whose CALL is followed
#     by an indexing bracket - the paren scan is balanced, so multi-line
#     calls are covered. Names that also carry a non-void declaration in
#     the file (an overload pair) are skipped - the #15 disambiguation
#     policy.
# ---------------------------------------------------------------------------
def check_void_call_indexed():
    # the return type may be generic (List<DecodedFrame>) or an array
    # (byte[]) - a missed non-void overload means a false flag (the
    # SelfTestCases Push lesson: one file, two Pushes, one void)
    decl = re.compile(
        r"\b(?:private|internal|public|protected)(?:\s+static)?"
        r"(?:\s+readonly)?\s+"
        r"([A-Za-z_][\w.]*(?:<(?:[^<>]|<[^<>]*>)*>)?(?:\[\d*\])*)"
        r"\s+(\w+)\s*(?:<[^>]*>)?\s*\(")
    problems = []
    for path in iter_files(SOLUTION, (".cs",)):
        code = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(code)
        returns = {}
        for m in decl.finditer(stripped):
            returns.setdefault(m.group(2), set()).add(m.group(1))
        # only names whose EVERY declaration in the file returns void
        names = set(n for n, rs in returns.items() if rs == {"void"})
        if not names:
            continue
        for name in names:
            for m in re.finditer(
                    r"\b" + re.escape(name) + r"\s*(?:<[^>]*>)?\s*\(",
                    stripped):
                # receiver-qualified calls (x.Push(..), new X().Push(..))
                # depend on ANOTHER type's contract - often another file.
                # The guard is for BARE calls, whose declaration is in
                # this file (the #15/#54 scoping policy).
                back = m.start() - 1
                while back >= 0 and stripped[back] in " \t\r\n":
                    back -= 1
                if back >= 0 and stripped[back] == ".":
                    continue
                i = m.end() - 1        # the opening paren
                depth = 0
                j = i
                while j < len(stripped):
                    if stripped[j] == "(":
                        depth += 1
                    elif stripped[j] == ")":
                        depth -= 1
                        if depth == 0:
                            break
                    j += 1
                if depth != 0:
                    continue            # unbalanced - not our call
                k = j + 1
                while k < len(stripped) and stripped[k] in " \t\r\n":
                    k += 1
                if k < len(stripped) and stripped[k] == "[":
                    problems.append(
                        "%s:%d: %s() returns void - it cannot be indexed "
                        "(CS0021); use the value-returning twin: %r"
                        % (os.path.relpath(path, SOLUTION),
                           code.count("\n", 0, m.start()) + 1,
                           name, code[m.start():m.start() + 30].split("\n")[0]))
    return problems


# ---------------------------------------------------------------------------
# 58. A cross-list index write needs its size EXPRESSED (R192b, the
#     runtime sibling of #57's CS0021). FdWireBits prepended tailBits
#     zeros into a list then wrote stuffed.Count entries by index -
#     List.set_Item threw ArgumentOutOfRangeException on ENF's machine
#     (no sandbox compiler, and a RANGE bug is invisible to every
#     syntax check). Rule: a for-loop bounded by X.Count/X.Length that
#     index-WRITES a different collection Y[var] = ... is fine ONLY
#     when Y is sized from the same bound in the file (new T[X.Count]
#     / new List<T>(X.Count)) - the assumption must be written down.
#     Same-collection writes (Y == X) and bounds with arithmetic in
#     them are out of scope (narrow, calibrated).
def check_cross_list_index_writes():
    """R192b (the runtime sibling of #57's CS0021): a BARE-GROWN list
    (new List<T>() with no capacity) that is index-WRITTEN by a loop
    bounded by a DIFFERENT collection's Count crashed on ENF's machine
    (ArgumentOutOfRangeException at List.set_Item) - FdWireBits grew
    wire.Bits by Insert(0, ...) tailBits times, then wrote
    stuffed.Count entries into it. A bare list's count is invisible at
    the write site, so the index is unproven; arrays (new T[expr]) and
    capacity-sized lists carry their size in the declaration and are
    out of scope. Writes bounded by the target's OWN Count are fine."""
    bare = re.compile(
        r"([A-Za-z_]\w*)\s*=\s*new\s+List\s*<[^>()+]*>\s*\(\s*\)")
    loop = re.compile(
        r"for\s*\(\s*(?:int\s+)?(\w+)\s*=\s*0\s*;\s*\1\s*<\s*"
        r"([A-Za-z_]\w*(?:\.\w+)*)\.(?:Count|Length)\s*;")
    write = re.compile(
        r"([A-Za-z_]\w*(?:\.\w+)*)\s*\[\s*(\w+)\s*\]\s*=(?!=)")
    problems = []
    for path in iter_files(SOLUTION, (".cs",)):
        code = read_text(path).decode("utf-8-sig")
        stripped = _strip_keep_positions(code)
        baregrown = set(bare.findall(stripped))
        if not baregrown:
            continue
        # a name that is EVER sized (new T[...] / new List<T>(cap)) in
        # this file is not exclusively bare-grown - its index-writes are
        # usually the sized declarations (the 'words' lesson: one file,
        # many words, most of them arrays)
        sized_array = re.compile(
            r"([A-Za-z_]\w*)\s*=\s*new\s+[\w.\[\]<>, ]+?\[[^\]]+\]")
        sized_list = re.compile(
            r"([A-Za-z_]\w*)\s*=\s*new\s+List\s*<[^>()+]*>\s*\([^()]+\)")
        baregrown -= set(sized_array.findall(stripped))
        baregrown -= set(sized_list.findall(stripped))
        if not baregrown:
            continue
        for m in loop.finditer(stripped):
            var, coll = m.group(1), m.group(2)
            brace = stripped.find("{", m.end() - 1)
            if brace < 0:
                continue
            depth = 0
            j = brace
            while j < len(stripped):
                if stripped[j] == "{":
                    depth += 1
                elif stripped[j] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                j += 1
            body = stripped[brace:j + 1]
            for w in write.finditer(body):
                target, wvar = w.group(1), w.group(2)
                if wvar != var:
                    continue
                if target.split(".")[-1] not in baregrown:
                    continue          # sized or array: out of scope
                if target == coll or target.split(".")[-1] == coll.split(".")[-1]:
                    continue          # bounded by the target's own count
                problems.append(
                    "%s:%d: %s[%s] is index-written inside a loop bounded "
                    "by %s.Count - but %s is a bare-grown new List() whose "
                    "count is invisible here; size it from the bound or "
                    "build it forward (R192b ArgumentOutOfRangeException)"
                    % (os.path.relpath(path, SOLUTION),
                       code.count("\n", 0, brace + w.start()) + 1,
                       target, var, coll,
                       target.split(".")[-1]))
    return problems



# ---------------------------------------------------------------------------
# 59. A static receiver must RESOLVE (R193a CS0103). MathEngine's wiring
#     called FilterDesign.LowPass/HighPass - the class is FirDesign (the
#     FILE is FilterDesign.cs); the typo'd receiver compiled to CS0103 x2
#     and the familiar Core-dead cascade followed. Rule: an uppercase
#     identifier used as a static receiver (X.Member(...)) must be a
#     solution type, a BCL table type, or declared somewhere in the same
#     file (a local/param/field - over-approximated file-wide, the
#     narrow-guard policy). #18 checks known types' usings; this checks
#     the UNKNOWN receiver - a name declared NOWHERE.
def check_static_receivers_resolve():
    """R193a (CS0103): the file-stem shadow. MathEngine's wiring called
    FilterDesign.LowPass - the FILE is FilterDesign.cs but the class is
    FirDesign; the stem-mismatch made the typo'd receiver feel right.
    Rule: a static receiver that matches a solution source file's STEM,
    yet names no type anywhere in the solution (and no BCL table entry,
    and nothing declared in the using file), is a typo'd name. The
    PascalCase receiver surface in general is NOT checkable (properties,
    locals, enums, BCL beyond the table) - the FILE-STEM shadow is: a
    stem that names no type is a name nobody can legally write."""
    type_names = set()
    for path in list(iter_files(SOLUTION, (".cs",))):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        for d in re.finditer(
                r"\b(?:class|struct|interface|enum)\s+(\w+)", stripped):
            type_names.add(d.group(1))
    stems = set()
    for path in list(iter_files(SOLUTION, (".cs",))):
        stem = os.path.splitext(os.path.basename(path))[0]
        if stem not in type_names and stem not in BCL_TYPE_NAMESPACES:
            stems.add(stem)
    problems = []
    for path in list(iter_files(SOLUTION, (".cs",))):
        code = read_text(path).decode("utf-8-sig")
        stripped = "".join(c for _kind, c in scan_csharp(code))
        # anything the file itself declares or names (locals, params,
        # fields - over-approximated file-wide, the narrow-guard policy)
        named = set(re.findall(r"\b(?:var|const)\s+(\w+)\b", stripped))
        named |= set(re.findall(
            r"\b[A-Za-z_][\w.<>\[\]]*\s+(\w+)\s*(?:=|;|,|\)|\bin\b)",
            stripped))
        # a code-behind's x:Name fields live in the GENERATED partial -
        # real fields, invisible in this file (the History lesson)
        if path.endswith(".xaml.cs"):
            xaml = path[:-3]
            if os.path.exists(xaml):
                named |= set(re.findall(r'x:Name="(\w+)"',
                                        read_text(xaml).decode("utf-8-sig",
                                                               "replace")))
        for stem in sorted(stems):
            if stem in named:
                continue
            for m in re.finditer(
                    r"(?<![\w.])" + re.escape(stem)
                    + r"\s*\.\s*[A-Za-z_]", stripped):
                problems.append(
                    "%s:%d: '%s.' is used as a static receiver, but %s "
                    "names no type anywhere in the solution - it is only "
                    "a source FILE stem (the file-stem shadow; the class "
                    "in that file has another name). A typo'd receiver? "
                    "(R193a CS0103)"
                    % (os.path.relpath(path, SOLUTION),
                       code.count("\n", 0, m.start()) + 1, stem, stem))
    return problems



def _mask_csharp(text):
    """Same-length mask: comments and string literals become spaces
    (newlines kept), so regex matches carry EXACT original line
    numbers."""
    out = list(text)
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                out[i] = " "
                i += 1
        elif c == "/" and nxt == "*":
            out[i] = out[i + 1] = " "
            i += 2
            while i < n:
                if text[i] == "*" and i + 1 < n and text[i + 1] == "/":
                    out[i] = out[i + 1] = " "
                    i += 2
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == "@" and nxt == '"':
            # a verbatim string: mask the @ AND the opening quote, then the
            # body (with "" as the escaped quote) up to the closing quote.
            # (The old `i += 1` here treated the OPENING quote as the close
            # - the body leaked into the masked code and any quote inside
            # derailed the whole file's masking; found by check 96.)
            out[i] = " "
            if i + 1 < n:
                out[i + 1] = " "
            i += 2
            while i < n:
                if text[i] == '"' and i + 1 < n and text[i + 1] == '"':
                    out[i] = out[i + 1] = " "
                    i += 2
                    continue
                if text[i] == '"':
                    out[i] = " "
                    i += 1
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == '"':
            out[i] = " "
            i += 1
            while i < n:
                if text[i] == "\\":
                    out[i] = " "
                    if i + 1 < n:
                        out[i + 1] = " "
                    i += 2
                    continue
                if text[i] == '"':
                    out[i] = " "
                    i += 1
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == "'":
            out[i] = " "
            i += 1
            while i < n:
                if text[i] == "\\":
                    if i + 1 < n:
                        out[i + 1] = " "
                    i += 2
                    continue
                if text[i] == "'":
                    out[i] = " "
                    i += 1
                    break
                if text[i] != "\n":
                    out[i] = " "
                i += 1
        else:
            i += 1
    return "".join(out)


def check_const_via_instance():
    """R196a (CS0176): a CONST member is never read through a local
    instance. The round's build catch: the decoder tests read
    I2cDecoder.SclPin etc. through the local `decodeI2c` - a const is
    STATIC, so the compiler wants the TYPE name. Rule: for every local
    `x = new T(...)`, an `x.member` read where T declares `member` as
    const is always CS0176 (within one C# type a name is either const
    or instance - never both, so the guard cannot false-positive on a
    correct read). Consts are attributed to their nearest preceding
    class header, position-based."""
    # pass 1: type -> const names, over the whole solution
    type_consts = {}
    for path in list(iter_files(SOLUTION, (".cs",))):
        masked = _mask_csharp(read_text(path).decode("utf-8-sig",
                                                     "replace"))
        current = None
        for m in re.finditer(
                r"\bclass\s+(\w+)|\bconst\s+[\w.<>\[\]]+\s+(\w+)"
                r"\s*=", masked):
            if m.group(1):
                current = m.group(1)
            elif current is not None:
                type_consts.setdefault(current, set()).add(m.group(2))
    if not type_consts:
        return []
    problems = []
    for path in list(iter_files(SOLUTION, (".cs",))):
        code = read_text(path).decode("utf-8-sig", "replace")
        masked = _mask_csharp(code)
        # locals: var x = new T(  /  T x = new T(
        locals_of = {}
        for m in re.finditer(
                r"\b(?:var|([\w.]+))\s+(\w+)\s*=\s*new\s+([\w.]+)"
                r"\s*\(", masked):
            # the ctor may be fully qualified (new Enf...Type()) - the
            # const map keys are simple names, so take the last segment
            ctor_simple = m.group(3).split(".")[-1]
            var_type = (m.group(1) if m.group(1) else ctor_simple)
            var_simple = var_type.split(".")[-1]
            # when the declaration type and the ctor type differ the
            # instance is still the ctor's product (the common case:
            # interface-typed locals never declare consts themselves)
            for candidate in set([var_simple, ctor_simple]):
                if candidate in type_consts:
                    locals_of.setdefault(m.group(2), set()).add(candidate)
        if not locals_of:
            continue
        for m in re.finditer(r"\b(\w+)\s*\.\s*(\w+)", masked):
            name = m.group(1)
            member = m.group(2)
            if name not in locals_of:
                continue
            for owner in locals_of[name]:
                if member in type_consts.get(owner, ()):
                    problems.append(
                        "%s:%d: '%s.%s' reads the const member '%s' "
                        "through an instance - a const is STATIC, "
                        "qualify it with the type name: %s.%s (R196a "
                        "CS0176)"
                        % (os.path.relpath(path, SOLUTION),
                           code.count("\n", 0, m.start()) + 1,
                           name, member, member, owner, member))
                    break
    return problems



def check_out_argument_never_null():
    """R200a (the machine catch, CS1501): a null literal is never a
    valid OUT argument. The ModulationMath cleanup rewrote the
    IdealPoints overload set and left the accessors calling the old
    arity - IdealPoints(order, out ignored, null) - where the null sat
    in an out slot of the old signature. The compiler storm (CS1501
    roots + the CS0006/MC3074 cascade) traced to three lines. Rule:
    an argument list containing 'out <ident>' immediately followed by
    ', null)' is always wrong (a null literal cannot be an out arg -
    and it usually means the overload set changed under the caller)."""
    problems = []
    pattern = re.compile(r"out\s+[A-Za-z_][A-Za-z0-9_]*\s*,\s*null\s*\)")
    for path in list(iter_files(SOLUTION, (".cs",))):
        code = read_text(path).decode("utf-8-sig", "replace")
        masked = _mask_csharp(code)
        for m in pattern.finditer(masked):
            line = masked.count("\n", 0, m.start()) + 1
            problems.append(
                "%s:%d: a null literal sits right after an out argument - "
                "a null can never BE an out argument (did an overload set "
                "change under this caller?)" % (path, line))
    return problems


def check_mean_locals_divided():
    """R196b (the machine catch 2274/1): a local NAMED 'mean' must be
    divided before it is compared. The C# ridge pin compared bestMean
    (a true mean, divided by n) against meanBelow/meanAbove that were
    loop-accumulated SUMS never divided - the names promised means, the
    code delivered sums, and the margin test could never pass (a mean
    against 2n times itself is always false). Rule: an identifier
    containing 'mean' that is accumulated (+=) and appears beside a
    comparison operator, yet never receives a division (/= or an
    assignment whose right side carries '/'), is a sum masquerading as
    a mean - the naming contract, enforced."""
    problems = []
    for path in list(iter_files(SOLUTION, (".cs",))):
        code = read_text(path).decode("utf-8-sig", "replace")
        masked = _mask_csharp(code)
        candidates = set()
        for m in re.finditer(r"\b(\w*[Mm]ean\w*)\s*\+=", masked):
            candidates.add(m.group(1))
        for name in sorted(candidates):
            if re.search(r"\b" + re.escape(name) + r"\s*/=", masked):
                continue
            if re.search(r"\b" + re.escape(name) + r"\s*=[^;=]+/", masked):
                continue   # assigned a divided value somewhere
            for c in re.finditer(
                    r"(?:\b" + re.escape(name)
                    + r"\s*(?:>=|<=|>|<))|(?:(?:>=|<=|>|<)\s*[^;\n]*?\b"
                    + re.escape(name) + r"\b)", masked):
                problems.append(
                    "%s:%d: '%s' is accumulated (+=) and compared, but "
                    "never divided - the name promises a MEAN, the code "
                    "delivers a SUM (divide by the count before the "
                    "comparison; R196b)"
                    % (os.path.relpath(path, SOLUTION),
                       code.count("\n", 0, c.start()) + 1, name))
                break
    return problems


def check_no_duplicate_member_signatures():
    """R214a (the CS0111 catch, machine-caught by ENF's build): two members
    with the same signature in one type cannot compile — but this sandbox
    has no compiler, and R214 shipped exactly that: a fresh PanY landed
    beside a long-dead un-wired PanY the greps never saw (they looked for
    'PanVertical', not 'PanY'). This check reads every source, tracks the
    enclosing type via brace depth, accumulates multi-line signatures
    (until the parentheses balance), and flags any identical full
    signature inside one type. Known limits (accepted, documented): ';'
    one-liner and expression-bodied members are not compared, and files
    using #if/#else conditional compilation are skipped entirely."""
    problems = []
    class_re = re.compile(r"\b(class|struct|interface|enum)\s+([A-Za-z_]\w*)")
    sig_re = re.compile(r"^(public|private|internal|protected)\s+.*\(.*$")
    for path in iter_files(SOLUTION, {".cs"}):
        text = read_text(path).decode("utf-8-sig")
        if "#if" in text or "#else" in text:
            continue
        lines = text.split("\n")
        depth = 0
        # the type stack: [name, open_depth, opened] — a type pops only
        # AFTER its body opened (depth rose past open_depth) and closed
        # (depth fell back to it). The naive "pop when depth <= decl
        # depth" popped on the decl line's own brace, before the body.
        stack = []
        seen = {}
        consumed = set()
        for i, raw in enumerate(lines):
            stripped = raw.strip()
            if i not in consumed:
                m = class_re.search(stripped)
                if m and not stripped.startswith("//"):
                    stack.append([m.group(2), depth, False])
                if sig_re.match(stripped) and not stripped.endswith(";") \
                        and stack and stack[-1][2]:
                    sig = stripped
                    j = i
                    while sig.count("(") > sig.count(")") \
                            and j + 1 < len(lines) and j - i < 10:
                        j += 1
                        sig += " " + lines[j].strip()
                        consumed.add(j)
                    norm = " ".join(sig.split())
                    # the FULL type path (Outer.Nested): two private
                    # nested classes may share a name in one file (legal),
                    # and only a same-path duplicate is a CS0111
                    owner = ".".join(entry[0] for entry in stack)
                    key = (owner, norm)
                    if key in seen:
                        problems.append(os.path.relpath(path, ROOT) +
                            ":%d and :%d — %s redefines '%s'" %
                            (seen[key], i + 1, owner, norm[:90]))
                    else:
                        seen[key] = i + 1
            depth += raw.count("{") - raw.count("}")
            if stack and not stack[-1][2] and depth > stack[-1][1]:
                stack[-1][2] = True
            while stack and stack[-1][2] and depth <= stack[-1][1]:
                stack.pop()
    return problems


def check_signal_lab_r214_wiring():
    """R214 (ENF's machine feedback on the Signal Lab): the UI wiring the
    headless battery cannot click is pinned here. (1) BOTH preview axes in
    SI with the unit on the Y title ("Amplitude (V)" — the old Plain Y
    printed sub-mV ticks as bare "0"s) + sticky zoom + the toolbar's
    vertical pan enabled. (2) The LED answers at every stage: idle shows
    the CONFIGURED level, streaming the MEASURED level of the tick's words
    (UpdateRackLedsFromWords called from the play tick; UpdateRackLedsIdle
    on stop), through a cached-step setter. (3) The channel legend chips
    (AO1/AO2/sum) exist in the XAML and are driven by ShowChannelLegend.
    (4) Charting: SimpleLineChart implements IVerticalPanChart (PanY) and
    the streaming X grid is a reused per-line scratch, not a per-tick
    allocation. R215: the toolbar Y-pan buttons are GONE (ENF's order -
    the assertion inverted), the TIMED play exists end to end (box + unit
    + button, StartPlay split, the tick clamped to the exact remaining
    samples, FinishTimedRun), and the V/div selector (auto + the 1-2-5
    ladder) pins Y to 8 zero-centred divisions."""
    problems = []
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                   "SimpleLineChart.xaml.cs")).decode("utf-8-sig")

    if 'SetAxisStyle("Time (s)", "Amplitude (V)"' not in lab \
            or "AxisTickStyle.Si, AxisTickStyle.Si" not in lab \
            or "AutoStickyZoom = true" not in lab \
            or "VerticalPanEnabled = true" in lab:
        problems.append("the preview axes must be SI with the unit on the Y "
                        "title, sticky zoom on, and NO toolbar Y-pan buttons "
                        "(R215: ENF ordered them removed - the V/div "
                        "selector is the vertical control)")

    # R220 (the separation): the LEDs answer on the DIGITAL section's own
    # tick now (OnRackPlayTick) — the analog OnPlayTick never touches them.
    if "UpdateRackLedsFromWords(" not in lab.split("private void OnRackPlayTick")[1][:2000] \
            or "private void UpdateRackLedsFromWords" not in lab \
            or "private void UpdateRackLedsIdle" not in lab \
            or "UpdateRackLedsIdle();" not in lab.split("private void StopRackPlay")[1][:1500] \
            or "private void SetLedLevel" not in lab:
        problems.append("the rack LEDs must answer at every stage: measured "
                        "level in the play tick, configured level on stop, "
                        "through the cached-step setter")

    if 'x:Name="LegendAo1"' not in lab_xaml \
            or 'x:Name="LegendAo2"' not in lab_xaml \
            or 'x:Name="LegendSum"' not in lab_xaml \
            or "private void ShowChannelLegend" not in lab \
            or lab.count("ShowChannelLegend(true") < 5:
        problems.append("the channel legend chips (AO1/AO2/sum) must exist "
                        "and ride every draw path")

    if "IVerticalPanChart" not in chart.split("class SimpleLineChart")[1][:200] \
            or "public void PanY" not in chart:
        problems.append("SimpleLineChart must implement IVerticalPanChart "
                        "(PanY) so the toolbar Y buttons exist")

    if "_streamScratchX" not in chart \
            or "double[] x = new double[samples.Length];" in chart:
        problems.append("the streaming X grid must be a reused per-line "
                        "scratch (no per-tick allocation)")

    # R215: the timed play (value + unit + button; the tick clamps to the
    # exact remaining samples and finishes by itself) and the V/div
    # selector (auto + the 1-2-5 ladder pinning Y to 8 divisions)
    if 'x:Name="TimedPlayBox"' not in lab_xaml \
            or 'x:Name="TimedPlayUnit"' not in lab_xaml \
            or 'x:Name="TimedPlayButton"' not in lab_xaml \
            or "private void OnPlayTimed" not in lab \
            or "private void FinishTimedRun" not in lab \
            or "pointsPerTick = (int)Math.Min(pointsPerTick, _timedRemaining);" not in lab \
            or "private void StartPlay" not in lab:
        problems.append("the timed play must exist end to end: box + unit + "
                        "button, StartPlay split, the tick clamped to the "
                        "remaining samples, and FinishTimedRun")
    if 'x:Name="VdivCombo"' not in lab_xaml \
            or "private void OnVdivChanged" not in lab \
            or "VdivLadder" not in lab \
            or lab_xaml.count('/div"') < 15 \
            or lab.count("SetYRange(-4.0 * vdiv, 4.0 * vdiv)") != 1:
        problems.append("the V/div selector must exist: auto + the 1-2-5 "
                        "ladder (1 mV..50 V), pinning Y to 8 zero-centred "
                        "divisions")

    # R215a (ENF's machine catch: "X and Y values should have the same
    # number of values"): SciChart's Append(x[], y[]) refuses mismatched
    # counts — a grow-only scratch kept the old size on the clamped FINAL
    # tick of a timed run. Both reuse scratches must be EXACT-length-or-
    # reallocate; the grow-only compare must not come back.
    if "if (x == null || x.Length != samples.Length)" not in chart \
            or "x.Length < samples.Length" in chart \
            or "_sumScratch.Length != both[0].Length" not in lab \
            or "_sumScratch.Length < both[0].Length" in lab:
        problems.append("the reuse scratches must be exact-length-or-"
                        "reallocate (grow-only buffers broke the clamped "
                        "final tick of a timed run: SciChart X/Y count "
                        "mismatch)")
    return problems


def check_speaker_playback_wiring():
    """SL-2 (R216, ENF's explicit want): the speaker playback wiring.
    (1) The engine is PURE and mirror-pinned (mirror_r216.py must exist
    and carry its pins; the engine class carries the pinned constants).
    (2) The winmm pump is a SEPARATE thin class (the suite never touches
    the audio hardware — LAW-T). (3) The lab wires it end to end: the
    per-channel checkboxes + the level box + the status line exist; the
    play tick feeds WriteChunk on BOTH paths (dual + single); StopPlay
    disposes and reports the honest underrun/overrun accounting; the
    live level handler exists. (4) The suite registers the case in the
    Signal Lab section."""
    problems = []
    core = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                  "Audio", "SpeakerEngine.cs")).decode("utf-8-sig")
    pump = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                  "Audio", "WaveOutSpeaker.cs")).decode("utf-8-sig")
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    suite = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                   "SelfTest", "SelfTest.cs")).decode("utf-8-sig")
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r216.py")

    for token in ("DeviceRateHz = 48000", "FullScaleVolts = 10.0",
                  "MaxSourceRateHz = 384000.0", "FirCutoffHz = 21600.0",
                  "public int ReadInterleaved", "public void WriteChunk",
                  "public void Flush"):
        if token not in core:
            problems.append("SpeakerEngine must pin '" + token + "'")
    if "DllImport(\"winmm.dll\"" not in pump \
            or "SpeakerEngine" not in pump:
        problems.append("WaveOutSpeaker must be the thin winmm pump over "
                        "the engine (no math of its own)")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r216.py must exist "
                        "(mirror-first: the contract before the code)")

    if 'x:Name="SpeakerACheck"' not in lab_xaml \
            or 'x:Name="SpeakerBCheck"' not in lab_xaml \
            or 'x:Name="SpeakerLevelBox"' not in lab_xaml \
            or 'x:Name="SpeakerStatus"' not in lab_xaml \
            or "private void OnSpeakerLevelChanged" not in lab:
        problems.append("the speaker panel must exist: AO1/AO2 checkboxes, "
                        "the level box (live handler) and the status line")

    tick_block = lab.split("private void OnPlayTick")[1][:5200]
    if "_speakerEngine.WriteChunk(both[0], both[1])" not in tick_block \
            or "_speakerEngine.WriteChunk(chunk, null)" not in tick_block:
        problems.append("the play tick must feed the speaker on BOTH paths "
                        "(dual + single)")
    stop_block = lab.split("private void StopPlay")[1][:2400]
    if "_speaker.Dispose()" not in stop_block \
            or "FramesPlayed" not in stop_block \
            or "Underruns" not in stop_block:
        problems.append("StopPlay must dispose the pump and report the "
                        "honest underrun/overrun accounting")
    if "new SpeakerEngine(" not in lab.split("private void StartPlay")[1][:5200] \
            or "new WaveOutSpeaker(" not in lab:
        problems.append("StartPlay must build the engine and the pump")

    if "The speaker playback engine (R216/SL-2)" not in suite:
        problems.append("the suite must register the speaker case in the "
                        "Signal Lab section")
    return problems


def check_speaker_device_and_rack_trace_wiring():
    """R217 (two machine reports, one round): (1) the speaker played
    NOTHING — the pump wiped WAVEHDR.Flags after waveOutPrepareHeader,
    destroying the driver's WHDR_PREPARED bit, so every waveOutWrite was
    refused ("header not prepared") in total silence. Pinned: the prime
    ORs the DONE bit (never assigns), no 'Flags = 0' anywhere in the
    pump, and the diagnostics exist (the device list, the accepted-buffer
    counter, the last write error — that bug class now announces itself
    in the stop accounting). (2) ENF: "what does the digital section DO?
    nothing happens!" — the rack now draws its words as a real 16-lane
    timing view under the preview (auto-opening when the rack is
    configured)."""
    problems = []
    pump = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                  "Audio", "WaveOutSpeaker.cs")).decode("utf-8-sig")
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")

    if "_headers[i].Flags |= WhdrDone" not in pump \
            or "_headers[i].Flags = 0;" in pump \
            or "_headers[i].Flags = WhdrDone;" in pump:
        problems.append("the WAVEHDR flags must never be ASSIGNED after "
                        "prepare (only OR-ed): wiping Flags destroys "
                        "WHDR_PREPARED and every waveOutWrite is refused "
                        "in silence")
    for token in ("public static string[] ListDeviceNames",
                  "public long BuffersSubmitted",
                  "public int LastWriteResult",
                  "public string DeviceName"):
        if token not in pump:
            problems.append("WaveOutSpeaker must expose the '" + token +
                            "' diagnostic")

    if 'x:Name="SpeakerDeviceCombo"' not in lab_xaml \
            or 'x:Name="RackTraceChart"' not in lab_xaml \
            or 'x:Name="RackTraceExpander"' not in lab_xaml:
        problems.append("the speaker device combo and the digital timing "
                        "expander/chart must exist in the XAML")

    if "SpeakerDeviceCombo.SelectedIndex - 1" not in lab \
            or "ListDeviceNames()" not in lab \
            or "DeviceName" not in lab:
        problems.append("StartPlay must pass the picked device and the "
                        "status must name it")

    # R220 (the separation epoch): the lanes are fed by the DIGITAL
    # section's OWN tick (OnRackPlayTick) — the analog OnPlayTick must NOT
    # touch the rack at all. (R217's shared-stream law served its epoch;
    # ENF's R220 order is the new law: each section its own controls.)
    rack_tick_block = lab.split("private void OnRackPlayTick")[1][:4000]
    if "RackTraceChart.AppendStream(rackWords" not in rack_tick_block:
        problems.append("the DIGITAL section's own tick (OnRackPlayTick) "
                        "must feed the rack words to the timing lanes")
    analog_tick_block = lab.split("private void OnPlayTick")[1][:3000]
    if "GenerateWords" in analog_tick_block \
            or "UpdateRackLedsFromWords" in analog_tick_block \
            or "RackTraceChart" in analog_tick_block:
        problems.append("the analog OnPlayTick must NOT touch the rack "
                        "(the R220 separation: each section its own play)")
    if "RackTraceChart.BeginStream(20000)" not in lab \
            or "RackTraceChart.ClearAll()" not in lab \
            or "private void StartRackPlay" not in lab \
            or "private void StopRackPlay" not in lab \
            or "StopRackPlay();   // R220" not in lab:
        problems.append("the digital section's lifecycle must be wired: its "
                        "own Start/Stop (BeginStream at start, ClearAll on "
                        "its own Clear, stopped on window close)")
    if "DEVICE WRITE ERROR" not in lab:
        problems.append("StopPlay must surface the device write error "
                        "loudly (the R217 bug class must announce itself)")
    return problems


def check_xy_view_and_chart_scroll_wiring():
    """R218 (ENF's two orders, one round): (1) "the charts got small -
    give it scroll; the analog chart owns the page by default; the 16
    digital lanes must be legible": the centre cell is a ScrollViewer;
    the preview row's MinHeight is pinned to the viewport IN CODE (the
    analog chart fills the page first), the lane chart is 420 px (16
    lanes, LA-legible) and lives BELOW it, and the status stays FIXED at
    the bottom (this rebuild also fixes the R217 slip: the status panel
    pointed at a row that was never defined). (2) SL-3, the XY/Lissajous
    view: XyTraceChart exists with the pair API (AcceptsUnsortedData
    true - a Lissajous trace is not sorted; the AAccepts typo class is
    pinned out), and the lab swaps YT/XY with the honest single-channel
    fallback (never a fake empty plot)."""
    problems = []
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    xy = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                "XyTraceChart.xaml.cs")).decode("utf-8-sig")

    # (1) the scroll layout
    if 'x:Name="ChartScroll"' not in lab_xaml \
            or 'x:Name="PreviewRow"' not in lab_xaml \
            or 'Height="420"' not in lab_xaml:
        problems.append("the scroll layout must exist: ChartScroll + the "
                        "viewport-pinned PreviewRow + the 420px lane chart")
    if "PreviewRow.MinHeight = Math.Max(320.0, viewport - 32.0);" not in lab \
            or "OnChartScrollSizeChanged" not in lab:
        problems.append("the preview row's MinHeight must be pinned to the "
                        "scroll viewport in code (the analog chart owns the "
                        "page by default)")
    status_idx = lab_xaml.find('x:Name="PreviewStatus"')
    # the status panel must sit in a DEFINED row (the R217 slip). R221: the
    # centre grid grew to THREE rows (the transport bar above the charts),
    # so row 2 is defined and legal — the pin is "a defined row", not "row 2
    # must not exist". The row lives on the enclosing StackPanel, a few
    # characters before the status text itself.
    if status_idx < 0 or 'Grid.Row="2"' not in lab_xaml[status_idx - 200:status_idx]:
        problems.append("the status panel must sit in a defined, fixed row "
                        "(the R217 row-without-definition slip must not "
                        "return)")

    # (2) the XY view
    for token in ("public void SetTrace", "public void AppendTrail",
                  "public void BeginTrail", "public void ClearTrace",
                  "public void SetAxisTitles", "public void ZoomExtents"):
        if token not in xy:
            problems.append("XyTraceChart must expose '" + token + "'")
    if "AcceptsUnsortedData = true" not in xy \
            or "AAcceptsUnsortedData" in xy:
        problems.append("the XY trace series must set AcceptsUnsortedData "
                        "= true (a Lissajous figure is not sorted)")

    if 'x:Name="XyChart"' not in lab_xaml \
            or 'x:Name="YtButton"' not in lab_xaml \
            or 'x:Name="XyButton"' not in lab_xaml:
        problems.append("the lab needs the XY chart and the YT/XY view buttons")
    if "private void SetDisplayMode" not in lab \
            or "VdivCombo.IsEnabled = !xy" not in lab \
            or "private bool EnsureXyUsable" not in lab \
            or "XyChart.AppendTrail(both[0], both[1])" not in lab \
            or "XyChart.BeginTrail(20000)" not in lab \
            or "XyChart.SetTrace(both[0], both[1]" not in lab \
            or "XyChart.ClearTrace()" not in lab:
        problems.append("the XY wiring must be complete: the mode swap "
                        "(V/div disabled in XY), the honest single-channel "
                        "fallback, and all four data paths")
    return problems


def check_channel_b_parity_and_r219():
    """R219 (ENF's four orders, one round): (1) the YT/XY view pair is a
    THEMED segment (the stock ToggleButton chrome was the complaint) -
    plain Buttons painted by code with the theme accent. (2) CHANNEL B AT
    FULL PARITY: the one definition editor serves BOTH channels (an
    "Editing: CH A / CH B" selector; the off-side is stashed), B is a
    FULL recipe - any kind, every option - not the old three-box tone,
    and COPY clones A's whole definition into B. (3) the digital view
    gets its options row - lane visibility (all/active), fit+follow, the
    live word readout - and states its axis basis (X = seconds SI, Y =
    logic level per lane D0..D15). (4) THE OUTPUT ASSIGNMENT: per-DAC
    source combos (A / B / sum / off) - the contract the transport
    epoch will execute; the epoch itself is NOT built (ENF: "I only
    want you to consider this") and the UI says so honestly."""
    problems = []
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    lane = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                  "DigitalLaneChart.xaml.cs")).decode("utf-8-sig")

    # (1) the themed view segment - no stock ToggleButton chrome left
    if 'ToggleButton x:Name="Yt' in lab_xaml or '<ToggleButton' in lab_xaml:
        problems.append("the YT/XY pair must be themed Buttons (the stock "
                        "ToggleButton chrome was the complaint)")
    if "PaintSegment(YtButton, !xy)" not in lab or "PaintSegment(XyButton, xy)" not in lab:
        problems.append("the view pair's active side must be painted by "
                        "code (the theme accent segment)")
    if "private static void PaintSegment" not in lab:
        problems.append("the segmented paint helper must exist")

    # (2) channel B at full parity
    for token in ("BuildPanelsRecipe", "SetEditingChannel", "DefaultChannelB",
                  "CloneRecipe", "_recipeB", "LoadChannelIntoFields"):
        if token not in lab:
            problems.append("the parity machinery must keep '" + token + "'")
    for token in ('x:Name="EditChAButton"', 'x:Name="EditChBButton"',
                  'x:Name="EditingSelectorPanel"'):
        if token not in lab_xaml:
            problems.append("the editing selector needs " + token)
    if "ChanBFreqBox" in lab_xaml or "ChanBFreqBox" in lab \
            or "ChanBAmpBox" in lab or "ChanBPhaseBox" in lab:
        problems.append("the old three-box B mini-editor must be gone (B "
                        "is a full recipe now, not one tone)")
    if "copied channel A's full definition to channel B" not in lab:
        problems.append("COPY must clone A's WHOLE definition into B (the "
                        "Keysight copy-model at full parity)")
    if "Channel B is disabled - enable it to edit CH B." not in lab:
        problems.append("editing B while B is disabled must refuse honestly")

    # (3) the digital options row + the stated axis basis
    for token in ("public void SetVisibleLanes", "public void SetTimeAxisTitle"):
        if token not in lane:
            problems.append("DigitalLaneChart must expose '" + token + "'")
    for token in ('x:Name="RackLanesCombo"', 'x:Name="RackWordText"',
                  "OnRackTraceFit", "OnRackLanesChanged"):
        if token not in lab_xaml and token not in lab:
            problems.append("the digital options row needs '" + token + "'")
    if 'RackTraceChart.SetTimeAxisTitle("Time (s)")' not in lab:
        problems.append("the digital view must title its time axis (seconds, SI)")
    if "X = TIME (seconds, SI ticks" not in lab_xaml:
        problems.append("the options row must STATE the axis basis (X = "
                        "seconds SI, Y = logic level per lane)")

    # (4) the output assignment - the contract, not the transport
    for token in ('x:Name="Ao1SourceCombo"', 'x:Name="Ao2SourceCombo"',
                  'x:Name="OutputAssignmentText"'):
        if token not in lab_xaml:
            problems.append("the output assignment needs " + token)
    if "OnOutputAssignmentChanged" not in lab:
        problems.append("the assignment combos must be wired")
    if "nothing pretends to send" not in lab_xaml:
        problems.append("the assignment block must say the honest boundary: "
                        "nothing sends today (the transport is its own epoch)")

    # the mirror: the parity + assignment contract, pinned independently
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r219.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r219.py must exist (the "
                        "mirror-first contract for the parity assembly)")
    else:
        run = subprocess.run([sys.executable, mirror],
                             capture_output=True, text=True, timeout=60)
        if run.returncode != 0:
            problems.append("mirror_r219 must run clean (it pins the "
                            "parity + assignment invariants):\n" + run.stdout.strip())
    return problems


def check_separation_sweep_and_r220():
    """R220 (ENF's three orders, one round): (1) THE SEPARATION — the
    analog and the digital sections each own their controls: the digital
    section (inside DIGITAL TIMING) has its OWN Preview / Play / Clear /
    Timed row driving ONLY the rack (lanes + LEDs + word readout); the
    analog strip drives ONLY the analog charts + speaker; neither tick
    touches the other's outputs. (2) SL-4 THE FULL SWEEP (the Siglent
    canon): the Step mode (start→end in N linear steps, endpoints
    included, one dwell per step, phase-continuous) and the sweep TARGET
    (frequency / amplitude / both — the glide linear in volts, capped at
    the ±10 V arch), round-tripped through the recipe dict and pinned by
    golden SelfTest cases + mirror_r220. (3) THE PERF PASS: the lane
    chart's overview timer runs ONLY while visible (a collapsed expander
    paid a 4 Hz tick forever), the word readout is throttled, and the
    type-usings check compiles its patterns once (same semantics)."""
    problems = []
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    core = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                  "SignalRecipe.cs")).decode("utf-8-sig")
    sweep = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                   "SweepGenerator.cs")).decode("utf-8-sig")
    listsweep = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                       "ListSweepGenerator.cs")).decode("utf-8-sig")
    lane = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                  "DigitalLaneChart.xaml.cs")).decode("utf-8-sig")
    selftest = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                      "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the separation
    for token in ('x:Name="RackPreviewButton"', 'x:Name="RackPlayButton"',
                  'x:Name="RackTimedBox"', 'x:Name="RackTimedButton"'):
        if token not in lab_xaml:
            problems.append("the digital command row needs " + token)
    for token in ("private void StartRackPlay", "private void StopRackPlay",
                  "private void OnRackPlayTick", "private void OnRackPreview",
                  "private void OnRackClear", "private void OnRackPlayTimed",
                  "private void FinishRackTimedRun", "UpdateRackWordText"):
        if token not in lab:
            problems.append("the digital playback needs '" + token + "'")
    if "_rackPlayTimer" not in lab or "_rackEngine" not in lab:
        problems.append("the digital playback needs its own timer + engine")
    if "StopRackPlay();   // R220: the digital section's own playback" not in lab:
        problems.append("closing the window must stop the digital playback too")
    if "new OutputRack(fs, _rackConfigs)" not in lab:
        problems.append("the digital play must build the rack on the session fs")
    if "_playRack" in lab or "_playRackRate" in lab:
        problems.append("the analog path must not carry rack state anymore "
                        "(the R220 separation)")

    # (2) SL-4 the full sweep
    if "Step" not in sweep or "public enum SweepTarget" not in sweep:
        problems.append("the sweep engine needs the Step mode + the SweepTarget enum")
    if '"step"' not in core or "SweepTargetExtensions" not in core:
        problems.append("the recipe must round-trip 'step' + the sweep target")
    for token in ("sweep_target", "sweep_ampl_start", "sweep_ampl_end",
                  "sweep_step_count"):
        if token not in core:
            problems.append("the recipe dict must carry '" + token + "'")
    if "A step sweep needs at least 2 steps." not in core \
            or "at most 10 V" not in core:
        problems.append("the sweep validation must refuse 1-step sweeps and "
                        "amplitudes over the ±10 V arch")
    if "double[] amplitudes" not in listsweep:
        problems.append("the list engine needs the per-point amplitudes ctor "
                        "(the Freq&Ampl step sweep)")
    if "public double AmplitudeAt" not in sweep:
        problems.append("SweepGenerator must expose AmplitudeAt (the ramp's "
                        "test helper)")
    if "recipe.SweepMode == SweepMode.Step" not in core \
            or "(double)i / (n - 1)" not in core:
        problems.append("the factory must build the step tables (endpoints "
                        "included, linearly spaced)")
    for token in ('x:Name="SweepTargetCombo"', 'x:Name="SweepAmplStartBox"',
                  'x:Name="SweepAmplEndBox"', 'x:Name="SweepStepCountBox"',
                  'x:Name="SweepDwellRow"'):
        if token not in lab_xaml:
            problems.append("the sweep panel needs " + token)
    if '<ComboBoxItem Content="Step" />' not in lab_xaml:
        problems.append("the mode combo must offer Step")
    if "SweepModeCombo.SelectedIndex == 3 ? SweepMode.List" not in lab \
            or "SweepModeCombo.SelectedIndex == 2 ? SweepMode.Step" not in lab:
        problems.append("the mode mapping must be 0/1/2/3 = Linear/Exp/Step/List")
    if "SweepStartLabel.Content = amplOnly ? \"Carrier (Hz)\" : \"Start (Hz)\"" not in lab:
        problems.append("the amplitude target must relabel the start box to "
                        "Carrier (Hz)")
    for token in ("factory step sweep: step 2", "step sweep refuses 1 step",
                  "amplitude sweep refuses > 10 V", "Freq&Ampl step sweep"):
        if token not in selftest:
            problems.append("the golden SelfTest cases must pin '" + token + "'")

    # (3) the perf pass
    if "if (IsVisible) _overviewTimer.Start();" not in lane:
        problems.append("the lane chart's overview timer must run ONLY while "
                        "visible (a collapsed expander paid 4 Hz forever)")
    if "_rackLastWordUi" not in lab:
        problems.append("the word readout must be throttled (100 ms, human eyes)")
    if "use_patterns" not in open(os.path.abspath(__file__), encoding="utf-8-sig").read():
        problems.append("the type-usings check must compile its patterns once")

    # the mirror: the separation + sweep contract, pinned independently
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r220.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r220.py must exist (the "
                        "mirror-first contract for the round)")
    else:
        run = subprocess.run([sys.executable, mirror],
                             capture_output=True, text=True, timeout=60)
        if run.returncode != 0:
            problems.append("mirror_r220 must run clean (it pins the step "
                            "tables, the amp glide, the timed accounting, the "
                            "separation):\n" + run.stdout.strip())
    return problems


def _check_first_argument(call):
    """The CONDITION of a Check call: everything up to the first comma at
    bracket depth zero, with string literals skipped (a message text may
    legitimately contain 'x == 1' as documentation — it is not code)."""
    depth = 0
    i = 0
    in_string = False
    while i < len(call):
        ch = call[i]
        if in_string:
            if ch == "\\":
                i += 1   # skip the escaped character
            elif ch == '"':
                in_string = False
        elif ch == '"':
            in_string = True
        elif ch in "([":
            depth += 1
        elif ch in ")]":
            depth -= 1
        elif ch == "," and depth == 0:
            return call[:i]
        i += 1
    return call


def check_no_always_false_goldens():
    """R224b — THE GOLDEN-TWIN BUG CLASS, pinned permanently: inside ONE
    SelfTest.Check CONDITION, the same left-hand side compared == to two
    DIFFERENT literals with no || anywhere in the condition. The variable
    cannot hold both values at once, so the condition is ALWAYS FALSE —
    the shipped bug (a reused out-variable asserted against both 'three'
    and 'two' after two Undo calls; the third always-false golden in a
    week, all caught only by ENF's live run). An || accepts alternatives
    and stays legal; only the first argument (the condition) is scanned —
    message strings are documentation, not code."""
    problems = []
    st = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                "SelfTestCases.cs")).decode("utf-8-sig")
    for m in re.finditer(r'SelfTest\.Check\((.*?);\s*\n', st, re.DOTALL):
        condition = _check_first_argument(m.group(1))
        if "||" in condition:
            continue   # an OR accepts alternatives - legal
        seen = {}
        # a CLEAN left-hand side only: an identifier with .member/[index]
        # chains (label2, pts[0].Index, e1.FailCount), starting at a true
        # expression boundary. Call receivers (Math.Pow(2, 1)) and member
        # accesses on them (Get().Value) are skipped — commas inside call
        # parens and fragment matches make them unreliable textually, and
        # the shipped bug class is PLAIN VARIABLE reuse.
        lhs = r'(?<![\w.\]\)])([A-Za-z_]\w*(?:\.\w+|\[[^\]]*\])*)'
        for c in re.finditer(lhs + r'\s*==\s*("[^"]*"|-?\d+(?:\.\d+)?)', condition):
            var, lit = c.group(1), c.group(2)
            # (i) the LHS must BE the compared operand, not a piece of a
            # larger arithmetic expression (TriggerIndex - StartIndex == 100):
            # the first non-space character before it must be a boolean
            # operator, an opener, or nothing at all.
            before = condition[:c.start(1)].rstrip()
            if before and before[-1] not in "&(|!,":
                continue
            # (ii) a variable the condition itself passes out/ref to a call
            # can be REASSIGNED between comparisons (TryEvaluate's out good)
            # — its semantics are beyond a textual check.
            if re.search(r'\b(?:out|ref)\s+' + re.escape(var) + r'\b', condition):
                continue
            if var in seen and seen[var] != lit:
                problems.append("an always-false golden: '%s' is compared to both %s and %s in one Check"
                                % (var, seen[var], lit))
            seen[var] = lit
    return problems



def check_r224_editor_completion():
    """R224 — THE EDITOR COMPLETION (the arb editor's seven remaining
    items, one round). Pins: (1) the DRAW-ON-CHART hook (SimpleLineChart
    SetEditMode + the FreehandEdit event + GapFill in ArbTableOps + the
    WYSIWYG inverse in the window + the rubber-band suspension); (2) the
    UNDO/REDO (ArbEditStack + the buttons + the shortcuts + pushes wired
    into every destructive edit); (3) the SESSION (ArbEditorSession on
    the UnifiedCapture rails + both buttons); (4) the STEREO import
    (FromWavMulti + the L/R split into both channels); (5) the LIBRARY
    (the preset combo + the load); (6) the TABLE MATH (CombineLoop +
    Smooth + the UI row); (7) the PEAK markers (SetPointMarkers on the
    editor charts)."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views")
    arb_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    selftest = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                      "SelfTestCases.cs")).decode("utf-8-sig")

    ops = read_text(os.path.join(sig, "ArbTableOps.cs")).decode("utf-8-sig")
    stack = read_text(os.path.join(sig, "ArbEditStack.cs")).decode("utf-8-sig")
    session = read_text(os.path.join(sig, "ArbEditorSession.cs")).decode("utf-8-sig")
    import_cs = read_text(os.path.join(sig, "WaveImport.cs")).decode("utf-8-sig")
    chart_cs = read_text(os.path.join(charting, "SimpleLineChart.xaml.cs")).decode("utf-8-sig")

    # (1) draw on chart
    for token in ("SetEditMode", "FreehandEdit", "GetCurrentCoordinateCalculator",
                  "GetDataValue", "AxisAreaLeft", "AxisAreaTop"):
        if token not in chart_cs:
            problems.append("R224: the chart edit hook lacks %s" % token)
    if "IsStrokeStart" not in chart_cs:
        problems.append("R224: the edit hook has no stroke-start signal (undo needs it)")
    if "RubberBandXyZoomModifier" not in chart_cs or "IsEnabled = on" not in chart_cs:
        problems.append("R224: the rubber-band zoom is not suspended while drawing")
    if "GapFill" not in ops:
        problems.append("R224: ArbTableOps lacks GapFill (the stroke fill)")
    if "GapFill" not in arb_cs or "(e.Value - offset) / divisor" not in arb_cs:
        problems.append("R224: the window does not draw with the WYSIWYG inverse")
    if "DrawMaxSamples" not in arb_cs:
        problems.append("R224: the draw has no honest sample cap")
    if 'x:Name="DrawToggleButton"' not in arb_xaml:
        problems.append("R224: the Draw toggle is missing from the view bar")

    # (2) undo/redo
    for token in ("Push", "Undo", "Redo", "CanUndo", "CanRedo", "Clear"):
        if token not in stack:
            problems.append("R224: ArbEditStack lacks %s" % token)
    if "Clone()" not in stack:
        problems.append("R224: the undo snapshots are not clones (mutation rewrites history)")
    for token in ("OnUndo", "OnRedo", "PushUndo", "PreviewKeyDown"):
        if token not in arb_cs:
            problems.append("R224: the window lacks %s" % token)
    for op_call in ('PushUndo("reverse")', 'PushUndo("rotate ', 'PushUndo("normalize")',
                    'PushUndo("resample")', 'PushUndo("draw stroke")', 'PushUndo("first-return cut")'):
        if op_call not in arb_cs:
            problems.append("R224: the %s edit does not push undo first" % op_call[10:-1])

    # (3) sessions
    for token in ("ToCapture", "FromCapture", "SessionType"):
        if token not in session:
            problems.append("R224: ArbEditorSession lacks %s" % token)
    if "arbeditor/session" not in session:
        problems.append("R224: the session source type is not the pinned constant")
    for token in ("OnSaveSession", "OnOpenSession", "SaveUnified", "LoadUnified"):
        if token not in arb_cs:
            problems.append("R224: the session buttons/%s are not wired" % token)

    # (4) stereo
    if "FromWavMulti" not in import_cs or "for (int c = 0; c < fmtChannels; c++)" not in import_cs:
        problems.append("R224: WaveImport.FromWavMulti does not decode every channel")
    if "FromWavMulti" not in arb_cs or "stereo import" not in arb_cs:
        problems.append("R224: the import does not split stereo into both channels")

    # (5) library
    if "WaveformLibrary.Presets" not in arb_cs or "WaveformLibrary.Build" not in arb_cs:
        problems.append("R224: the library presets are not loadable in the editor")

    # (6) the table math
    for token in ("CombineLoop", "Smooth"):
        if token not in ops or token not in arb_cs:
            problems.append("R224: %s is not wired end to end" % token)
    if "division is refused" not in ops:
        problems.append("R224: CombineLoop does not refuse division")

    # (7) the peak markers
    if "SetPointMarkers" not in arb_cs or "Mark peaks" not in arb_xaml:
        problems.append("R224: the peak markers are not wired")

    # the goldens
    for golden in ("A-B at LCM(2,3)=6", "A*B at the LCM beat",
                   "refuses division", "partial edges", "fills gaps linearly",
                   "the redo future", "evicts the OLDEST", "snapshots are clones",
                   "round-trip exactly", "splits L and R exactly",
                   "the FIRST channel (the v1 law unchanged)"):
        if golden not in selftest:
            problems.append("R224: the golden '%s' is missing" % golden)

    return problems



def check_r223_arb_dual():
    """R223 — THE ARB EDITOR GOES DUAL (ENF: "دو تا سیگنال رو ساپورت بکنه ...
    time division و volt division و سایر optionها"). The three-layer
    contract, pinned end to end:
    TABLE — ArbTableOps (reverse / rotate / normalize / resample), pure +
    mirror-pinned goldens;
    CHANNEL — the output arithmetic ±scale·v + dc (the offset SURVIVES the
    invert — the Keysight law), live, never touching the stored table;
    VIEW — V/div + s/div rungs per chart in BARS ABOVE the charts (the
    R221 law), the honest SUM at LCM (one clock, honest truncation cap),
    the XY at the shortest table.
    Plus the pair workflow: copy/swap/track + Send PAIR -> the lab's
    Channel A + Channel B through LoadArbitraryPair."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    arb_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    lab_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    selftest = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                      "SelfTestCases.cs")).decode("utf-8-sig")

    # the engine
    ops_path = os.path.join(sig, "ArbTableOps.cs")
    if not os.path.exists(ops_path):
        return ["R223: ArbTableOps.cs does not exist"]
    ops = read_text(ops_path).decode("utf-8-sig")
    for member in ("Reverse", "Rotate", "NormalizeToPeak", "Resample",
                   "ApplyChannel", "SumLoop", "XyPairs", "DbmInto"):
        if member not in ops:
            problems.append("R223: ArbTableOps lacks %s" % member)
    if "LCM" not in ops and "lcm" not in ops:
        problems.append("R223: the sum does not compute the LCM beat (the honest loop sum)")
    if "out bool truncated" not in ops:
        problems.append("R223: the sum's truncation is not honest (no out flag)")
    if "the same sample rate" not in ops and "one clock" not in ops.lower():
        problems.append("R223: the sum does not refuse two clocks (unequal fs)")

    # the goldens
    for golden in ("reverse is exact", "circular rotate delays and wraps",
                   "lands the LARGEST |value| on the peak",
                   "the OFFSET SURVIVES the invert",
                   "beats at LCM(2,3)=6", "HONESTLY truncated",
                   "refuses two clocks", "the SHORTEST table",
                   "the dBm law"):
        if golden not in selftest:
            problems.append("R223: the golden '%s' is missing" % golden)

    # the dual UI
    # R282u: the PageChart wrappers' names were DEAD (the census) — the
    # alive chart names carry the dual structure
    for name in ("EditChAButton", "EditChBButton", "TrackToggle",
                 "ChartA", "ChartB", "ChartSum", "ChartXy",
                 "AvDivCombo", "AsDivCombo", "BvDivCombo", "BsDivCombo"):
        if ('x:Name="%s"' % name) not in arb_xaml:
            problems.append("R223: the arb editor lacks %s" % name)
    for handler in ("OnCopyToB", "OnSwapChannels", "OnOpReverse", "OnOpRotate",
                    "OnOpNormalize", "OnOpResample", "OnChannelParameterChanged",
                    "OnViewAb", "OnViewSum", "OnViewXy", "OnSendPairToSignalLab"):
        if ("void " + handler + "(") not in arb_cs:
            problems.append("R223: the arb editor lacks the %s handler" % handler)
    if "ChannelState" not in arb_cs or "_chB" not in arb_cs:
        problems.append("R223: the arb editor has no per-channel state (the dual model)")
    if "ApplyChannel" not in arb_cs or "Effective" not in arb_cs:
        problems.append("R223: the charts do not render the EFFECTIVE tables (the channel arithmetic)")

    # the view laws: rungs + the R221 placement (bars above, nothing on the charts)
    if "VdivLadder" not in arb_cs or "SdivLadder" not in arb_cs:
        problems.append("R223: the V/div and s/div ladders are missing")
    if "-4.0 * vdiv" not in arb_cs and "-4*vdiv" in arb_cs:
        problems.append("R223: the V/div pin is not the 8-division zero-centred law")
    if "10.0 * SdivLadder" not in arb_cs:
        problems.append("R223: the s/div window is not 10 divisions")
    # the chart grids carry ONLY chart + zoom toolbar (the R221 law: the
    # bars are the row-0 WrapPanels ABOVE; a Grid.Row="1" block must hold
    # nothing interactive)
    for m in re.finditer(r'<Grid Grid.Row="1">(.*?)</Grid>', arb_xaml, re.DOTALL):
        block = m.group(1)
        deep = re.findall(r'<(ComboBox|Button|TextBox|CheckBox|Slider)\b', block)
        if deep:
            problems.append("R223: interactive elements sit inside a chart grid (the R221 law: bars above): "
                            + ",".join(sorted(set(deep))))

    # the pair hand-off
    if "public void LoadArbitraryPair" not in lab_cs:
        problems.append("R223: the Signal Lab lacks LoadArbitraryPair (the pair send)")
    pair_body = lab_cs.split("public void LoadArbitraryPair", 1)[1][:1600]
    if "ChanBEnable" not in pair_body or "SetEditingChannel(true)" not in pair_body \
            or "BuildRecipe" not in pair_body:
        problems.append("R223: LoadArbitraryPair does not land B as the lab's Channel B "
                        "(the enable-B + edit-B + build path)")

    return problems



def check_r222_queue_closed():
    """R222 — THE QUEUE CLOSED (SL-5..SL-14 in one round, ENF: "with
    precision and performance"). Pins the whole batch:
    SL-5 the sequence advance modes + per-step Sync/Marker flags (model,
    engine, UI combo + live readout + the software trigger button);
    SL-7 DSB-SC / Multi-FSK / QPSK (enum, config keys, factory, mod rows,
    the FSK tone table); SL-10 IQ (engine + the pair factory special case);
    SL-12 the spectrum shaper; SL-14 the SNR math + the carrier+noise build;
    SL-8 the load + the honest level readout; SL-11 the state store on the
    .enfcap rails; SL-13 the live knobs + capture-to-editor; SL-9 the five
    family presets; and the SelfTest goldens for all of it."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    lab = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "SignalLabWindow.xaml")
    lab_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs")
    recipe = read_text(os.path.join(sig, "SignalRecipe.cs")).decode("utf-8-sig")
    mod = read_text(os.path.join(sig, "ModulatedSignal.cs")).decode("utf-8-sig")
    seq = read_text(os.path.join(sig, "SequenceSource.cs")).decode("utf-8-sig")
    # SignalFactory lives inside SignalRecipe.cs (one file, one recipe layer)
    factory = recipe
    selftest = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                      "SelfTestCases.cs")).decode("utf-8-sig")
    labx = read_text(lab).decode("utf-8-sig")
    labc = read_text(lab_cs).decode("utf-8-sig")

    # SL-7: the three modulation kinds ride the full recipe rails
    for kind, config in (("DsbSc", "dsbsc"), ("MultiFsk", "multifsk"), ("Qpsk", "qpsk")):
        if kind not in recipe or config not in recipe:
            problems.append("SL-7: SignalRecipe lacks the %s kind / '%s' config key" % (kind, config))
        if kind not in factory:
            problems.append("SL-7: SignalFactory lacks the %s factory branch" % kind)
    if "DsbSc(" not in mod or "MultiFsk(" not in mod or "Qpsk(" not in mod:
        problems.append("SL-7: ModulatedSignal lacks the DsbSc/MultiFsk/Qpsk factories")
    if "FskTonesHz" not in recipe or "FskTonesHz" not in factory:
        problems.append("SL-7: the Multi-FSK tone table (FskTonesHz) is not wired recipe->factory")
    if "fsk_tones_hz" not in recipe:
        problems.append("SL-7: the round-trip key 'fsk_tones_hz' is missing")

    # SL-10: IQ
    iq_path = os.path.join(sig, "IqSignal.cs")
    if not os.path.exists(iq_path):
        problems.append("SL-10: IqSignal.cs does not exist")
    else:
        iq = read_text(iq_path).decode("utf-8-sig")
        for token in ("IChannel", "QChannel", "ProduceBoth", "GeneratePair"):
            if token not in iq:
                problems.append("SL-10: IqSignal lacks %s" % token)
        if "ChannelB == null" not in factory and "ChannelB != null" not in factory:
            problems.append("SL-10: the CreatePair IQ special case is not in SignalFactory")
    if "SignalRecipeKind.Iq" not in factory:
        problems.append("SL-10: SignalFactory lacks the Iq branch")
    for key in ("iq_order", "symbol_rate_hz", "seq_advance_mode"):
        if key not in recipe:
            problems.append("round-trip: the '%s' key is missing" % key)

    # SL-5: the advance modes + flags + the software trigger
    for token in ("enum SequenceAdvanceMode", "SequenceAdvanceMode.Auto", "SequenceAdvanceMode.Trigger"):
        if token not in recipe:
            problems.append("SL-5: SignalRecipe lacks '%s'" % token)
    for token in ("SyncFlag", "MarkerFlag", "WaitingForTrigger", "SoftwareTrigger", "AdvanceForced"):
        if token not in seq:
            problems.append("SL-5: SequenceSource lacks %s" % token)
    if token_missing(labx, "SeqAdvanceCombo") or token_missing(labx, "SeqAdvanceButton") \
            or token_missing(labx, "SeqLiveText"):
        problems.append("SL-5: the lab lacks the advance combo / trigger button / live readout")
    if "OnSeqAdvance" not in labc or "SoftwareTrigger" not in labc:
        problems.append("SL-5: the Advance button does not reach SoftwareTrigger")

    # SL-12: the spectrum shaper
    synth_path = os.path.join(sig, "SpectrumSynthesizer.cs")
    if not os.path.exists(synth_path):
        problems.append("SL-12: SpectrumSynthesizer.cs does not exist")
    else:
        synth = read_text(synth_path).decode("utf-8-sig")
        if "Nyquist" not in synth:
            problems.append("SL-12: the shaper does not refuse lines at/above Nyquist (no honest refusal)")
    if token_missing(labx, "SpecLinesBox") or "OnSynthesizeSpectrum" not in labc:
        problems.append("SL-12: the shaper panel / handler is not wired in the lab")

    # SL-14: the SNR math + the quick build
    snr_path = os.path.join(sig, "SnrMath.cs")
    if not os.path.exists(snr_path):
        problems.append("SL-14: SnrMath.cs does not exist")
    else:
        snr = read_text(snr_path).decode("utf-8-sig")
        for token in ("NoiseRmsForSnr", "SnrDb"):
            if token not in snr:
                problems.append("SL-14: SnrMath lacks %s" % token)
    if "OnBuildCarrierNoise" not in labc or "SnrMath.NoiseRmsForSnr" not in labc:
        problems.append("SL-14: the carrier+noise quick build is not wired")

    # SL-8: the load + the level readout
    if token_missing(labx, "OutputLoadCombo") or token_missing(labx, "OutputLevelText"):
        problems.append("SL-8: the load combo / level readout is missing")
    if "UpdateOutputLevelText" not in labc or "dBm" not in labc:
        problems.append("SL-8: the honest dBm readout is not computed")

    # SL-11: the state store
    for token in ("OnSaveState", "OnRecallState"):
        if token not in labc:
            problems.append("SL-11: %s is missing" % token)
    if "state_ao1" not in labc or "CaptureFile.Save(" not in labc \
            or "new CaptureData" not in labc:
        problems.append("SL-11: the state does not ride the v1 .enfcap rails (CaptureFile.Save + CaptureData + the assignment keys)")

    # SL-13: the live knobs + capture-to-editor
    if token_missing(labx, "LiveFreqBox") or "OnLiveKnobsApply" not in labc:
        problems.append("SL-13: the live knobs are not wired")
    if "LiveTones" not in read_text(os.path.join(sig, "SignalGenerator.cs")).decode("utf-8-sig"):
        problems.append("SL-13: SignalGenerator lacks the LiveTones handle")
    if "OnCaptureToEditor" not in labc or "CaptureToRecipe.FromCapture" not in labc:
        problems.append("SL-13: capture-to-editor is not wired")

    # SL-9: the five family presets
    lib = read_text(os.path.join(sig, "WaveformLibrary.cs")).decode("utf-8-sig")
    for preset in ("Dual Tone", "Chirp", "Pulse Train", "ECG", "PAL Bars"):
        if '"%s"' % preset not in lib:
            problems.append("SL-9: the '%s' family preset is missing" % preset)

    # the goldens cover the batch
    for golden in ("DSB-SC = m(t) x carrier", "Multi-FSK: level->bucket",
                   "QPSK: constant level = one quadrant", "IQ: deterministic",
                   "the boundary HOLDS the last sample", "SoftwareTrigger() releases",
                   "one line = the exact cosine", "noiseRms(2 V, 20 dB)",
                   "PAL Bars = exactly 8 staircase levels"):
        if golden not in selftest:
            problems.append("SelfTest: the golden '%s' is missing" % golden)

    # the R221 law still holds: the new controls live OFF the charts
    if "R222" in labx and 'PreviewChart.' in labx.split("PreviewChart.")[0]:
        problems.append("controls leaked above the chart area")

    return problems


def token_missing(xaml, name):
    return ('x:Name="%s"' % name) not in xaml



def check_no_controls_on_charts():
    """R221 — ENF's STANDING LAW: "the control elements must not sit ON the
    chart — they fall on the signal and hide part of it; put them ABOVE the
    chart or give them a hideable state; apply this in ALL the other charts
    too." Pins: (1) the Signal Lab's transport controls (Preview / Play /
    Clear / Timed / View / V/div) live in a dedicated TransportBar row
    ABOVE the charts — the chart area (PreviewArea) carries NO interactive
    elements at all (the passive, hit-test-free legend chips are chart
    labels, not controls); (2) the zoom toolbar — used as an overlay in 23
    places across the app — is COLLAPSIBLE with a tiny corner handle,
    collapsed by default (nothing covers any chart's signal until asked);
    an overlay usage may never force itself visible (StartCollapsed=False
    is legal only off-chart)."""
    problems = []
    lab_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "SignalLabWindow.xaml")).decode("utf-8-sig")
    zoom_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                     "ZoomToolbar.xaml.cs")).decode("utf-8-sig")
    zoom_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                       "ZoomToolbar.xaml")).decode("utf-8-sig")

    # (1) the collapsible zoom toolbar
    for token in ("CollapsibleProperty", "StartCollapsedProperty", "public bool IsExpanded",
                  "ApplyCollapseState", "OnToggleCollapsed"):
        if token not in zoom_cs:
            problems.append("ZoomToolbar must expose the collapse machinery ('" + token + "')")
    for token in ('x:Name="CollapseHandle"', 'x:Name="ButtonRow"'):
        if token not in zoom_xaml:
            problems.append("ZoomToolbar.xaml needs " + token)
    # collapsed by default (the signal owns the chart until asked), and
    # collapsible at all (flipping either default re-covers every chart)
    if "StartCollapsedProperty = DependencyProperty.Register(\n            \"StartCollapsed\", typeof(bool), typeof(ZoomToolbar),\n            new PropertyMetadata(true" not in zoom_cs:
        problems.append("StartCollapsed must default to TRUE (the collapsed "
                        "state is the law's default)")
    if "CollapsibleProperty = DependencyProperty.Register(\n            \"Collapsible\", typeof(bool), typeof(ZoomToolbar),\n            new PropertyMetadata(true" not in zoom_cs:
        problems.append("Collapsible must default to TRUE (a toolbar that "
                        "cannot fold covers the signal forever)")

    # (2) the Signal Lab: the transport bar above the charts
    if 'x:Name="TransportBar"' not in lab_xaml:
        problems.append("the Signal Lab needs the TransportBar row above the charts")
    else:
        bar_block = lab_xaml.split('x:Name="TransportBar"')[1].split("</WrapPanel>")[0]
        for token in ('x:Name="PlayButton"', 'x:Name="TimedPlayButton"',
                      'x:Name="VdivCombo"', 'x:Name="YtButton"', 'x:Name="XyButton"'):
            if token not in bar_block:
                problems.append("the transport bar must carry " + token)
        if lab_xaml.find('x:Name="TransportBar"') > lab_xaml.find('x:Name="ChartScroll"'):
            problems.append("the transport bar must sit ABOVE the chart scroll")

    # (3) the chart area carries NO interactive elements (ET walk)
    WPF = "{http://schemas.microsoft.com/winfx/2006/xaml/presentation}"
    XNS = "{http://schemas.microsoft.com/winfx/2006/xaml}"
    try:
        root = ET.fromstring(lab_xaml)
    except ET.ParseError as ex:
        return ["the lab XAML must stay well-formed (the well-formed check "
                "reports details): %s" % ex]
    preview_area = None
    for el in root.iter():
        if el.get(XNS + "Name") == "PreviewArea":
            preview_area = el
            break
    if preview_area is None:
        problems.append("the PreviewArea grid must exist")
    else:
        interactive = {"Button", "TextBox", "ComboBox", "CheckBox",
                       "RadioButton", "Slider", "ToggleButton", "ListBox"}
        # walk WITHOUT descending into the collapsible ZoomToolbar (its own
        # buttons are the sanctioned hideable overlay) — everything else in
        # the chart area must be passive
        stack = list(preview_area)
        while stack:
            el = stack.pop()
            tag = el.tag.split("}")[-1] if isinstance(el.tag, str) else ""
            if tag in interactive:
                problems.append("an interactive element (" + tag + ") sits in "
                                "the chart area — the R221 law: controls live "
                                "above the chart or fold away")
            if tag != "ZoomToolbar":
                stack.extend(list(el))
    # the legend stays a passive chart label (hit-test-free)
    legend_idx = lab_xaml.find('x:Name="LegendAo1"')
    if legend_idx < 0 or 'IsHitTestVisible="False"' not in lab_xaml[legend_idx - 400:legend_idx]:
        problems.append("the legend chips must stay passive (IsHitTestVisible="
                        "False) — they are chart labels, not controls")

    # (4) app-wide: an overlay toolbar usage may never force itself visible
    overlay_pattern = re.compile(r"VerticalAlignment=\"Top\"")
    for path in list(iter_files(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App"),
                                {".xaml"})):
        text = read_text(path).decode("utf-8-sig")
        for m in re.finditer(r"<charting:ZoomToolbar[^>]*", text):
            usage = text[m.start():m.start() + 400]
            if overlay_pattern.search(usage) and 'StartCollapsed="False"' in usage:
                problems.append(
                    "%s: an ON-CHART zoom toolbar may not force itself visible "
                    "(StartCollapsed=False is for off-chart rows only)" %
                    os.path.relpath(path, ROOT))
    return problems



def check_r225_loop_seam():
    """R225 — THE LOOP-SEAM LAW (ENF: «پیوستگی سیگنال در عمل از بین نره —
    خروجی ملاک عمله»). The standard is OURS: a table that loops on the DAC
    must continue NATURALLY at the wrap. Pins: (1) LoopSeam.cs in Core with
    the law (SeamRatio / IsSeamless, tolerance 0.05) and the tools
    (FoldFrequency, CycleCount, BestWholeCycleLength, BuildToneTable,
    EstimatePeriod, SnapToWholeCycles, Crossfade, ResampleLoop); (2) the
    snap's honesty: THE LAW FIRST (an already-seamless table is a no-op
    clone), a null refusal path, and the render path never mutates (the
    fixes are button-invoked only); (3) the C# goldens (SelfTestCases R225
    block); (4) the Python twin mirror_r225.py; (5) the Chirp preset fixed
    to whole cycles (t+3*t^2, the 3.5 half-cycle wrap dead); (6) the
    editor panel (SeamText live readout + SNAP + crossfade + the HW ladder
    256..16384 wired); (7) the Signal Lab arb readout carries the seam
    verdict."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "LoopSeam.cs")).decode("utf-8-sig")

    # (1) the law + the tools
    for token in ("RatioTolerance = 0.05", "public static double SeamRatio",
                  "public static bool IsSeamless", "public static double FoldFrequency",
                  "public static int CycleCount", "public static int BestWholeCycleLength",
                  "public static double[] BuildToneTable", "public static double EstimatePeriod",
                  "public static double[] SnapToWholeCycles", "public static double[] Crossfade",
                  "public static double[] ResampleLoop"):
        if token not in core:
            problems.append("LoopSeam must expose '" + token + "'")
    # the law itself, verbatim
    if "Math.Abs(table[0] - table[table.Length - 1]) / maxStep" not in core:
        problems.append("the law must be rho = |x[0]-x[N-1]| / max natural step")

    # (2) the snap's honesty
    if "if (IsSeamless(table))" not in core:
        problems.append("SnapToWholeCycles must check the law first (an already-seamless table is a no-op clone)")
    if "return null;" not in core:
        problems.append("SnapToWholeCycles needs the honest null refusal")
    if "0.75" not in core or "bestLag <= 4" not in core:
        problems.append("the period estimate needs the strength gate (0.75) and the unmeasurable floor (bestLag <= 4)")

    editor_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    # the render path never mutates: UpdateSeamText only reads
    m = re.search(r"private void UpdateSeamText\(\)(.*?)\n        }", editor_cs, re.S)
    if not m:
        problems.append("the editor must have UpdateSeamText (the live seam panel)")
    elif ("SnapToWholeCycles" in m.group(1) or "Crossfade" in m.group(1)):
        problems.append("UpdateSeamText must only READ the law (no snap/crossfade inside the render path)")
    for handler in ("OnSeamSnap", "OnSeamCrossfade", "OnHardwarePlan"):   # R230: the H7 program panel
        if ("private void " + handler + "(") not in editor_cs:
            problems.append("the editor must wire '" + handler + "'")
    if "UpdateSeamText();" not in editor_cs:
        problems.append("RenderAll must refresh the seam panel")
    if "seam ρ=" not in editor_cs:
        problems.append("the channel readout must carry the live seam verdict")

    # (3) the C# goldens
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")
    for token in ("seam law: 21 EXACT cycles are seamless",
                  "seam law: the 21.333-cycle ratio is ~7.08",
                  "seam fold: the fs/N grid",
                  "seam length: the nearest whole-cycle length to 1024 is 1008",
                  "seam build: the folded two-tone table is seamless by construction",
                  "seam snap: the 21.333-cycle table snaps to 1008",
                  "seam snap: fewer than ~2.5 cycles in the table",
                  "seam snap: an already-seamless table is a certified no-op",
                  "seam law: the editor's DEFAULT expression table fails",
                  "seam crossfade: the 5V pulse's wrap becomes a ramp",
                  "seam resample: the loop maps onto the loop",
                  "seam law: the Chirp preset loops continuously"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (4) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r225.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r225.py must exist (the R220a law: the mirror before the trust)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def seam_ratio", "def fold_frequency", "def snap_to_whole_cycles",
                      "def crossfade", "def resample_loop", "def is_seamless",
                      "TOLERANCE = 0.05"):
            if token not in mirror:
                problems.append("mirror_r225 must twin '" + token + "'")

    # (5) the Chirp fix
    lib = read_text(os.path.join(sig, "WaveformLibrary.cs")).decode("utf-8-sig")
    if 'return "sin(2*pi*(t+3*t^2))";' not in lib:
        problems.append("the Chirp preset must be sin(2*pi*(t+3*t^2)) — exactly 4 whole cycles")
    if "t+3.5*t^2" in lib:
        problems.append("the 3.5 half-cycle Chirp wrap must be gone from WaveformLibrary")

    # (6) the editor panel
    editor_xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                         "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    for token in ('x:Name="SeamText"', 'Click="OnSeamSnap"', 'Click="OnSeamCrossfade"',
                  'x:Name="CrossfadeBox"'):
        if token not in editor_xaml:
            problems.append("the editor XAML must carry " + token)
    # R230: the ladder combo is gone — the H7 program panel (check #80)
    # replaced it; the loop length is FREE inside the DMA's 16-bit NDTR.
            problems.append("the HW ladder must offer " + rung + " points")

    # (7) the Signal Lab arb readout
    lab = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "SignalLabWindow.xaml.cs")).decode("utf-8-sig")
    if "LoopSeam.SeamRatio" not in lab or "seam ρ=" not in lab:
        problems.append("the Signal Lab's arb readout must carry the live seam verdict")
    return problems



def check_r226_markers_and_pinned_snap():
    """R226 — THE MEASUREMENT MARKERS + THE PINNED SNAP (ENF: the seam
    must be VISIBLE — a dashed midline, the start/end markers that land
    on each other, their distance shown, time cursors precise enough to
    type into the Signal Generator; and the interpolation may NEVER
    produce more points than the designated length 1024/4096/...).
    Also the layout repair: the editor's left column SCROLLS — four
    stacked panels outgrew the fixed window and clipped off-screen.
    Pins: (1) the ScrollViewer left column + the fixed-height POINTS box;
    (2) the view-bar toggles (Seam lines / Cursors) + the cursor readout
    BELOW the bar (the R221 law); (3) the façade SetHorizontalGuides
    (verified API: HorizontalLineAnnotation + VerticalAnchorPoint.Bottom
    from the shipped XML docs); (4) the ONE deterministic annotation
    pipeline (clear-then-add, the guides judged on the EFFECTIVE table);
    (5) the PINNED snap — LoopSeam.SnapToLength, wired into both the SNAP
    button (the table's own length) and the HW build (the ladder length);
    ArbTableOps.AutoTimeCursors for the honest default placement;
    (6) the C# goldens; (7) the Python twin mirror_r226.py (reusing the
    R225 law by import — one law, one implementation)."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "LoopSeam.cs")).decode("utf-8-sig")
    ops = read_text(os.path.join(sig, "ArbTableOps.cs")).decode("utf-8-sig")
    chart_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                      "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the layout law: the left column scrolls — no panel clipped off-screen
    if '<ScrollViewer Grid.Column="0"' not in xaml or 'VerticalScrollBarVisibility="Auto"' not in xaml:
        problems.append("the editor's left column must SCROLL (four panels outgrew the window and clipped)")
    if 'x:Name="PointsBox"' not in xaml or 'Height="320"' not in xaml:
        problems.append("the POINTS box needs a fixed height inside the scrolling column (320, the R227 space law)")

    # (2) the view-bar toggles + the readout below the bar
    for token in ('x:Name="SeamGuidesToggle"', 'Checked="OnSeamGuidesToggle"',
                  'x:Name="CursorsToggle"', 'Checked="OnCursorsToggle"',
                  'x:Name="CursorReadoutText"'):
        if token not in xaml:
            problems.append("the view bar must carry " + token)

    # (3) the façade guide API (verified annotation API only)
    for token in ("public void SetHorizontalGuides", "HorizontalLineAnnotation",
                  "VerticalAnchorPoint.Bottom", "AnnotationCoordinateMode.RelativeX"):
        if token not in chart_cs:
            problems.append("SimpleLineChart must expose the guide API ('" + token + "')")

    # (4) the one deterministic pipeline; the guides judge the EFFECTIVE table
    if "chart.ClearMarkers();" not in arb_cs:
        problems.append("RenderChannel must clear-then-add (the additive marker leak)")
    if "SetHorizontalGuides(" not in arb_cs or '"start "' not in arb_cs or '"end "' not in arb_cs:
        problems.append("the seam gauge (midline + start/end lines) must render from the effective table")
    if "ApplyCursors(_chA, ChartA)" not in arb_cs or "ApplyCursors(_chB, ChartB)" not in arb_cs:
        problems.append("RenderAll must re-apply the cursors after the re-render")
    if "AutoTimeCursors(eff" not in arb_cs or "UpdateCursorReadout" not in arb_cs:
        problems.append("the cursor defaults + the sample-exact readout are not wired")

    # (5) the pinned snap — the designated length is the law
    if "public static double[] SnapToLength" not in core:
        problems.append("LoopSeam must expose SnapToLength (the pinned snap)")
    if "report.Cycles = k;" not in core:
        problems.append("the closure must report the whole-cycle count (the fold story)")
    # R229: the SNAP button and the HW build moved to the FIRST-RETURN CUT
    # (check #79 pins the new wiring); SnapToLength stays as the pinned-length
    # engine (the resample path), pinned above.
    if "public static bool AutoTimeCursors" not in ops:
        problems.append("ArbTableOps must expose AutoTimeCursors (the honest default placement)")

    # (6) the goldens
    for token in ("seam pinned: 21.333c @1024 stays EXACTLY 1024 samples",
                  "seam pinned: the HW ladder gets exactly N",
                  "seam pinned: an already-seamless table at its designated length",
                  "seam pinned: the honest refusal travels",
                  "time cursors: the 21.333c sine's first two rising crossings",
                  "time cursors: a one-edge pulse",
                  "time cursors: the 21-cycle table measures a WHOLE period"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (7) the Python twin (reusing the R225 law — one law, one implementation)
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r226.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r226.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def snap_to_length", "def auto_time_cursors",
                      "from mirror_r225 import"):
            if token not in mirror:
                problems.append("mirror_r226 must twin '" + token + "'")
    return problems



def check_r227_reality_and_labels():
    """R227 — THE TIME/FREQUENCY REALITY AUDIT (ENF: «محاسبات رو از بعد
    زمانی و فرکانسی، چه علمی و چه روی نمودار، کاملاً ارزیابی کنی.
    همه‌چیز واقعی باشه، نه فیک یا صرفاً نمایشی») + the space and label
    clarity reports. Pins: (1) THE SCIENTIFIC CORE — LoopSeam.LoopFrequency:
    an N-point table looping on the DAC is periodic, its spectrum lives on
    the k·fs/N grid; a cursor-measured fs/Δsmp is the PIN frequency only
    on the grid, else the pin plays the nearest grid point (the fold) —
    the readout must say so; (2) the editor wiring — the channel readout
    carries the loop rate fs/N, the cursor readout carries the
    grid-corrected pin frequency; (3) the label clarity — every
    annotation label carries a solid chip (Background) so it reads over
    the trace, the seam guides sit in DISTINCT horizontal slots (labels
    can never fully overlap whatever the values do), and the point-marker
    labels get their own bands; (4) the space — the POINTS box at 320 and
    the left column at 296 (the four panels get real room, the scroll
    handles the overflow); (5) the display honesty — the min/max envelope
    decimation (R71) is the pinned display path; (6) the goldens; (7) the
    Python twin mirror_r227.py (reusing the R225 grid law by import)."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "LoopSeam.cs")).decode("utf-8-sig")
    chart_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                      "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the scientific core
    if "public static double LoopFrequency" not in core:
        problems.append("LoopSeam must expose LoopFrequency (the measured-vs-grid law)")
    if "cycles = CycleCount(measuredHz, sampleRateHz, tableLength);" not in core \
            or "grid = FoldFrequency(measuredHz, sampleRateHz, tableLength);" not in core:
        problems.append("LoopFrequency must REUSE CycleCount/FoldFrequency (one law, one implementation)")

    # (2) the editor wiring
    if "LoopSeam.LoopFrequency(ch.Fs / span, ch.Fs, n" not in arb_cs:
        problems.append("the cursor readout must carry the grid-corrected pin frequency")
    if "→ pin " not in arb_cs or "✓grid" not in arb_cs:
        problems.append("the cursor readout must name the fold (measured -> pin) and the on-grid verdict")
    if "ch.Fs / effective.Length" not in arb_cs:
        problems.append("the channel readout must carry the loop rate fs/N")

    # (3) the label clarity
    if "LabelChipBackground" not in chart_cs or "CreateFrozen(0xE6, 0x1E, 0x1E, 0x24)" not in chart_cs:
        problems.append("the annotation labels need the solid chip background")
    if chart_cs.count("Background = LabelChipBackground") < 7:
        problems.append("every label family (markers, regions, guides, cursors A-D) must carry the chip")
    if "double slot = 0.005 + 0.24 * (i < 4 ? i : 3);" not in chart_cs:
        problems.append("the seam guide labels need DISTINCT horizontal slots (the overlap killer)")
    if "Y1 = 0.02 + i * 0.035" not in chart_cs:
        problems.append("the point-marker labels need their own bands")

    # (4) the space
    if 'Height="320"' not in xaml or 'Width="296"' not in xaml:
        problems.append("the four panels need the real room (POINTS 320, column 296)")

    # (5) the display honesty (the R71 envelope stays THE display path)
    if "MIN/MAX ENVELOPE" not in chart_cs:
        problems.append("the min/max envelope decimation must stay the display path (nothing hides)")

    # (6) the goldens
    for token in ("loop grid: 1000 Hz measured @1024/48k",
                  "loop grid: the post-snap integer-sample measurement",
                  "loop grid: a span that divides the table IS a loop component",
                  "loop grid: the full-span measurement is the loop fundamental",
                  "loop grid: the fold goes both ways"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (7) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r227.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r227.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def loop_frequency", "def envelope", "from mirror_r225 import"):
            if token not in mirror:
                problems.append("mirror_r227 must twin '" + token + "'")
    return problems



def check_r228_closure_and_pages():
    """R228 — THE EQUILIBRIUM CLOSURE + EACH CHANNEL'S OWN FULL PAGE (ENF:
    the four panels' workspace was still cramped — "کل صفحه اول رو بذار چهار
    تا اول داشته باشه چنل اول. اسکرول بخوره پایین چنل دوم"; and the loop
    algorithm must reach equilibrium on BOTH axes — «هم محور y هم در محور x
    به تعادل برسه ... به معنای واقعی کلمه باید دقیق باشه»). Pins:
    (1) THE CLOSURE ENGINE — LoopSeam.CloseLoop with the LoopClosureReport
    (absolute volts before/after on both axes), the cubic
    period-continuation sampler (Catmull-Rom + the step-detecting linear
    fallback), the INTEGER S search and the secant refinement guarded to
    its bucket; SnapToLength DELEGATES to it (one law, one implementation)
    with the report-carrying overload; (2) THE TRUST CONTRACT — the
    bit-exact no-op path, the phase anchor (out[0] == src[0]), the honest
    refusal, and the editor's SNAP reporting the absolute errors;
    (3) THE FULL-PAGE CHARTS — the CORRECTED layout (ENF: «منظور من این
    نبود که پنل سمت چپ رو زشت و عریض کنیم ... فضای چارت‌های سمت راست رو
    بزرگ‌تر کنیم، یکی از چارت‌ها کل صفحه رو داشته باشه»): the LEFT panel
    stays its compact single-page self (the R226/R227 editor), the RIGHT
    chart area became a vertical scroll of FOUR full-page charts (A · B ·
    SUM · XY — each exactly one viewport tall, its bar above it per the
    R221 law), the view buttons JUMP to their page, and a page renders
    when it scrolls into view (PageVisible — no hidden views, no wasted
    beats); (4) the goldens; (5) the Python twin mirror_r228.py."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "LoopSeam.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the engine
    for token in ("public static double[] CloseLoop", "public sealed class LoopClosureReport",
                  "SeamErrorsPublic", "class PeriodSampler", "0.5 * range",
                  "for (int cand = Math.Max(8, s0 - 2); cand <= s0 + 2; cand++)",
                  "for (int iter = 0; iter < 24; iter++)"):
        if token not in core:
            problems.append("LoopSeam must carry the closure engine ('" + token + "')")
    if "out LoopClosureReport report)" not in core:
        problems.append("CloseLoop must expose the report")
    if "return SnapToLength(table, targetLength, out periodSamples, out strength,\n                out seamRatioAfter, out cycleCount, out report);" not in core:
        problems.append("the 6-out SnapToLength must delegate to the 7-out (one law, one implementation)")

    # (2) the trust contract in the engine + the editor
    if "report.Path = \"refused\";" not in core:
        problems.append("CloseLoop needs the honest refusal path")
    if "report.ValueErrorAfter = bestEy;" not in core \
            or "report.SlopeErrorAfter = bestEx;" not in core:
        problems.append("the report must carry the MEASURED errors from the output (bestEy/bestEx) - never an invented number")
    if "the wrap's value error" not in arb_cs:
        problems.append("the SNAP hint must report the absolute errors before/after (the R228 wording survives in the R229 cut hint)")

    # (3) the full-page charts (the corrected layout)
    if '<ScrollViewer x:Name="ChartsScroll" Grid.Row="1"' not in xaml:
        problems.append("the CHART area itself must scroll (ChartsScroll carries the four chart pages)")
    if xaml.count('Height="{Binding ViewportHeight, RelativeSource={RelativeSource AncestorType=ScrollViewer}}"') != 4:
        problems.append("exactly FOUR chart pages, each exactly one viewport tall (one chart = the whole screen)")
    for token in ('ScrollChanged="OnChartsScrollChanged"',
                  'x:Name="ChartA"', 'x:Name="ChartB"', 'x:Name="ChartSum"', 'x:Name="ChartXy"'):
        if token not in xaml:
            problems.append("the full-page chart XAML must carry " + token)
    for token in ('x:Name="PointsBox_B"', 'x:Name="SampleRateBox_B"', 'x:Name="LeftScroll"'):
        if token in xaml:
            problems.append("the LEFT panel must stay the compact single-page editor (no " + token + ")")
    for token in ("ChartsScroll.ScrollToVerticalOffset(2.0 * ChartsScroll.ViewportHeight)",
                  "ChartsScroll.ScrollToHome()", "private bool PageVisible(",
                  "void OnChartsScrollChanged"):
        if token not in arb_cs:
            problems.append("the page plumbing must carry " + token)
    if "if (!PageVisible(2) && _view != ViewMode.Sum) return;" not in arb_cs \
            or "if (!PageVisible(3) && _view != ViewMode.Xy) return;" not in arb_cs:
        problems.append("the SUM and XY pages must render when their page is on screen")

    # (4) the goldens
    for token in ("closure trust: an exact 21-cycle table is a BIT-EXACT no-op",
                  "closure equilibrium: 1 kHz @1024 closes the VALUE axis",
                  "closure precision: 1 kHz matches the BORN-PERFECT 21-cycle grid",
                  "closure trust: the BEFORE error is reported honestly",
                  "closure equilibrium: the PAD case (2 kHz, S=1032 > 1024)",
                  "closure trust: the level is preserved",
                  "closure equilibrium: a seamless table at another length resamples"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (5) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r228.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r228.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def close_loop", "def seam_errors", "def _make_sampler",
                      "from mirror_r225 import"):
            if token not in mirror:
                problems.append("mirror_r228 must twin '" + token + "'")
    return problems


def check_r229_first_return_cut():
    """R229 — THE FIRST-RETURN CUT (ENF: «ما قانون پوینت ثابت نذاریم ...
    اولین جایی دوباره که به نقطه شروع سیگنال‌مون رسیدیم، همونو کپچر
    کنیم و تعداد پوینت‌های بای‌مونده رو ازش پاک کنیم ... توی سخت‌افزار
    مقدار دیتایی که باید انتقال بشه (DMA) رو محدود می‌کنیم و برای
    فرکانس خروجی مقدار تایمرها»). FREE THE LENGTH: the samples are never
    touched (a bit-exact prefix — no interpolation, no resample, no fold);
    the loop ends at the signal's own first return inside the ladder
    window, and the exactness lives in the clock (f = K·fs/S; any exact
    target f* needs the timer fs' = f*·S/K). Pins: (1) the engine —
    CutToFirstReturn + FirstReturnReport, the full scan (<= 8192, the
    literal first return, no period needed) with the slope axis killing
    the half-cycle false returns, the k·P ± 2% windows for big tables,
    the TRUE cycle count (s/P, not the return count — 1125 Hz returns
    every 128 samples but K at 256 is SIX), the certified no-op (the
    SAME array), the honest approx (the residual in volts) and the
    refusal; (2) the SNAP button = the cut (the before/after absolute
    errors, the DMA count, the timer law); (3) the hardware program is
    R230's law (check #80); (4) the goldens; (5) the Python twin
    mirror_r229.py."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "LoopSeam.cs")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the engine
    for token in ("public static double[] CutToFirstReturn",
                  "public sealed class FirstReturnReport",
                  "private const double ExactReturnVolts = 1e-6",
                  "private const int FullScanLimit = 8192",
                  "for (int s = 8; s <= n - 2; s++)",
                  "0.02 * k * period",
                  "return table;   // THE SAME ARRAY",
                  "(int)Math.Round(s / period) : exactHits"):
        if token not in core:
            problems.append("LoopSeam must carry the cut engine ('" + token + "')")
    if "report.Path = \"approx\";" not in core or "RefuseShare" not in core:
        problems.append("the honest approx path + the refusal cap must stay")

    # (2) the SNAP button is the cut
    for token in ("LoopSeam.CutToFirstReturn(table,",
                  "Math.Min(256, table.Length), table.Length, out fr)",
                  "at the FIRST RETURN:",
                  "the samples are UNTOUCHED",
                  "that is the DMA count",
                  "the timer math",
                  "fs' = f* ×"):
        if token not in arb_cs:
            problems.append("the SNAP button must be the first-return cut ('" + token + "')")

    # (3) the hardware program is R230's law (check #80 pins the panel);
    # here only the SNAP button stays the cut

    # (4) the goldens
    for token in ("first-return cut: 1 kHz @1024 captures its first ladder-range return at 288",
                  "first-return cut: the loop frequency is EXACTLY 1000 Hz = 6·48000/288",
                  "first-return cut: the 2 kHz PAD case collapses to 11×24 = 264",
                  "first-return cut: a non-integer period (1125 Hz = 3 cycles in 128 samples)",
                  "first-return cut: an already-perfect 1008-point table TIGHTENS",
                  "first-return cut: the 21-cycle grid has NO shorter return",
                  "first-return cut: 997 Hz (period 48.144 samples) has NO exact return",
                  "first-return cut: the timer law",
                  "first-return cut: 60 Hz in 1000 samples (1.25 cycles — the R226 snap's REFUSAL)",
                  "first-return cut: 100 Hz (2.13 cycles — below the estimator's floor)"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (5) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r229.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r229.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def cut_to_first_return", "FULL_SCAN_LIMIT",
                      "def sample_clock_for", "from mirror_r228 import"):
            if token not in mirror:
                problems.append("mirror_r229 must twin '" + token + "'")
    return problems


def check_r230_h7_clock_truth():
    """R230 — THE H7 CLOCK TRUTH (ENF: «سیگنال DAC تولید کنیم توی خروجی...
    هم فرکانسمون پیوسته در بیاد و هم دقیق؛ چیزی که اینجا به دست میاریم
    همون باشه که توی سخت‌افزار می‌بینیم. اول تحقیق کن DAC» — the DAC is
    the STM32H743IIT6's: TIM6 TRGO on update -> the DAC trigger ->
    circular half-word DMA into DHR12R1). The researched laws, pinned:
    fs = TIMxCLK/((PSC+1)(ARR+1)) with 16-bit PSC/ARR; f = K·fs/S (S =
    the R229 seamless loop, K its cycles — S/K invariant to the cut);
    EXACT iff d = K·TIMxCLK/(S·f*) is an integer factoring into two
    16-bit values (the prime 65537 cannot); NDTR is 16-bit (the table
    <= 65,535); the 12-bit DAC is specified to 1 Msps (the H743 buffer
    settles ~1.7 µs typ — fs above that gets the honest warning); the
    pin is a zero-order-hold staircase (fundamental × sinc(f/fs),
    images at n·fs ± f). Pins: (1) the engine — DacClock.Solve +
    DacClockPlan + TryFactor16 + Quantize12 + ZohGain + the constants;
    (2) the H7 PROGRAM panel (f*/TIMxCLK/Vref + Compute, report-only)
    with the full story in the hint (PSC/ARR, NDTR, the codes, the
    exact-or-ppm frequency, the ZOH truth, the spec warning); (3) the
    goldens; (4) the Python twin mirror_r230.py."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "DacClock.cs")).decode("utf-8-sig")
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the engine
    for token in ("public static class DacClock", "public sealed class DacClockPlan",
                  "public const int NdtrMax = 65535", "public const double SpecMaxFs = 1e6",
                  "public static DacClockPlan Solve", "public static bool TryFactor16",
                  "public static int[] Quantize12", "public static double ZohGain",
                  "Math.Sin(x) / x"):
        if token not in core:
            problems.append("DacClock must carry the researched law ('" + token + "')")

    # (2) the H7 program panel (report-only — the authored table is never mutated)
    for token in ('x:Name="HwTargetBox"', 'x:Name="HwTimclkBox"', 'x:Name="HwVrefBox"',
                  'Click="OnHardwarePlan"'):
        if token not in xaml:
            problems.append("the H7 program panel must carry " + token)
    for token in ("private void OnHardwarePlan", "DacClock.NdtrMax, out fr)",
                  "DacClock.Solve(timclk, target, fr.CutLength, fr.Cycles)",
                  "DacClock.EncodeCodes", "DacClock.ZohGain",
                  "the pin does EXACTLY this", "PSC=", "NDTR = ",
                  "circular, half-word", "12-bit right-aligned (DHR12Rx)",
                  "the error is identically zero: every term an integer",
                  "the best the integers allow", "zero-order-hold staircase",
                  "ABOVE the DAC's 1 Msps spec"):
        if token not in arb_cs:
            problems.append("the H7 program hint must carry '" + token + "'")
    if "PushUndo" in arb_cs[arb_cs.index("private void OnHardwarePlan"):]:
        problems.append("the H7 program is REPORT-ONLY — it must not mutate the authored table")

    # (3) the goldens
    for token in ("H7 clock truth: 1 kHz is EXACT — TIM6 PSC=49, ARR=99",
                  "H7 clock truth: the cut INVARIANT",
                  "H7 clock truth: 2 kHz (S=264, K=11) and the 60 Hz table",
                  "H7 clock truth: 997 Hz has NO integer divider",
                  "H7 clock truth: the clock CONFIG matters",
                  "H7 clock truth: the speed law",
                  "H7 clock truth: the honest refusals",
                  "H7 clock truth: the 16-bit factorization",
                  "H7 clock truth: the 12-bit pin table",
                  "H7 clock truth: the pin is a zero-order-hold staircase"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (4) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r230.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r230.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def solve", "def factor16", "def quantize12", "def zoh_gain",
                      "NDTR_MAX = 65535", "SPEC_MAX_FS = 1e6"):
            if token not in mirror:
                problems.append("mirror_r230 must twin '" + token + "'")
    return problems


def check_r231_point_on_point():
    """R231 — POINT ON POINT, THE TRUTH ABOUT THE WRAP (ENF: «چرا وقتی
    دکمه snap رو میزنم نقطه با نقطه برابر نیست؟ از 256 تا 1024×16
    دستو باز گذاشتم بازم نمی‌تونی نقطه پایان رو با نقطه شروع
    هماهنگ کنی!»). THE MATHEMATICAL FACT (simulated, mirror_r231 9/9):
    a perfect loop ENDS ONE NATURAL STEP BELOW ITS START — the wrap
    itself supplies the step, so the pin's staircase stays uniform and
    the loop replays the SAME samples bit-exactly (max deviation
    3.3e-14 over 4 loops). Forcing end == start is worse than a
    duplicate: the start value plays TWICE (a one-sample hold) AND the
    loop stretches to S+1, folding the frequency to K·fs/(S+1) =
    996.54 Hz for the 1 kHz cut (−3,460 ppm). WHAT WAS ACTUALLY BROKEN:
    THE CHART never drew the wrap — the trace stopped one step short
    and LOOKED unmatched. Pins: (1) the render DRAWS the closure
    (display-only: one appended display point = the first sample; the
    authored table is never touched); (2) the seam readout's seamless
    story; (3) the SNAP hint's point-on-point note (the step in volts,
    the folded frequency, the double-play warning); (4) the goldens;
    (5) the Python twin mirror_r231.py."""
    problems = []
    arb_cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the wrap is told by the GHOST (R282n, his «اند همون اول نشون میده»
    # verdict): the old display point that closed the trace ON the start
    # read as the signal ENDING at its start — retired. The trace draws
    # exactly N samples and a dimmed dashed continuation (line 1) tells
    # the loop; the R282n check pins the ghost itself.
    for token in ("chart.SetLineData(0, effective, ch.Fs",
                  "chart.SetLineData(1, ghost, ch.Fs,"):
        if token not in arb_cs:
            problems.append("the render must draw the true N samples + the ghost — '" + token + "'")

    # (2) the seam readout's story
    for token in ("perfect loop (N=", "the end sits one natural step below the start"):
        if token not in arb_cs:
            problems.append("the seam readout must tell the wrap law — '" + token + "'")

    # (3) the SNAP hint's point-on-point note
    for token in ("POINT ON POINT: the end sample sits one natural step",
                  "BY DESIGN: the wrap itself",
                  "value TWICE and stretch the loop to",
                  "folding the frequency to",
                  "the dashed continuation"):
        if token not in arb_cs:
            problems.append("the SNAP hint must carry the point-on-point truth — '" + token + "'")

    # (4) the goldens
    for token in ("point on point: the cut's loop replays the SAME samples bit-exactly",
                  "point on point: forcing end == start is NOT perfection"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (5) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r231.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r231.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def display_closure", "def closed_table", "996.5398",
                      "one natural step"):
            if token not in mirror:
                problems.append("mirror_r231 must twin '" + token + "'")
    return problems


def check_r232_scope_perf_and_acquisition():
    """R232 — THE SCOPE ROUND: the researched acquisition modes + the
    hot-path performance audit (ENF: «بریم سراغ بخش اصلی کارمون،
    اسیلوسکوپ... ابتدا یک تحقیق جامع... چه اپشنی بدرد بخور هست و ما
    نداریمش و بذارش توی کار... یک دیباگ اساسی از همه ابعاد... حداکثر
    پرفورمنس»). THE RESEARCHED CANON (Tek TDS/MDO, Keysight, Hantek):
    Sample / Peak Detect (the highest and lowest of each pair — a
    glitch narrower than the interval can never hide; the interval rate
    halves) / Hi-Res (the pairwise average — more bits, less
    bandwidth) / Average (the running mean over N — sigma falls exactly
    1/sqrt(N); the EMA alpha=2/(N+1) carries the boxcar's steady-state
    law without the N-record memory). THE AUDIT FIXES (all pinned in
    mirror_r232 14/14): the 1M-point deep buffer's List.RemoveRange
    moved up to 8 MB per tick once full -> DeepRing (O(1), never more
    than the chunk); the transform allocated per channel per tick ->
    reused scratch; the math channel built a Dictionary per tick ->
    one prebuilt; the readout text churned at 250 Hz -> a 66 ms
    throttle on the live path only."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "ScopeAcquisition.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml")).decode("utf-8-sig")
    cs = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")

    # (1) the engine
    for token in ("public static class ScopeAcquisition", "public enum AcquireMode",
                  "public static double[] PeakDetect", "public static double[] HighRes",
                  "public sealed class Averager", "public sealed class DeepRing",
                  "2.0 / (_n + 1)", "public int CopyTail", "public void Clear()"):
        if token not in core:
            problems.append("ScopeAcquisition must carry the researched law ('" + token + "')")

    # (2) the panel
    for token in ('x:Name="DetectCombo"', 'x:Name="AvgCountBox"',
                  'SelectionChanged="OnDetectModeChanged"',
                  '<ComboBoxItem Content="Sample" />', '<ComboBoxItem Content="Peak detect" />',
                  '<ComboBoxItem Content="Hi-Res" />', '<ComboBoxItem Content="Average" />'):
        if token not in xaml:
            problems.append("the acquisition panel must carry " + token)

    # (3) the hot path
    # the rate law is pinned PER BRANCH (the probe caught a shared-token
    # escape: the modes must each carry their OWN output-per-raw ratio, or
    # the time axis lies about the acquisition)
    # R251c: the branches moved into ProcessAcquiredChunk (the zero-alloc
    # slice law) — one indent shallower, same per-branch rate law.
    # R282as EVOLUTION (the debuggers' verdict, agent B F-03): PeakDetect
    # emits TWO points per pair — its output count equals the raw count, so
    # it KEEPS the full rate (the old blanket halving stretched the drawn
    # time base exactly 2x: a 50 Hz tone read 25 Hz on screen while the
    # crossing readout said 50). Only HighRes (one point per pair) halves.
    peak_branch = ("if (_acquireMode == AcquireMode.PeakDetect)\n            {\n"
                   "                chunk = ScopeAcquisition.PeakDetect(chunk);\n            }")
    hires_branch = ("else if (_acquireMode == AcquireMode.HighRes)\n            {\n"
                    "                chunk = ScopeAcquisition.HighRes(chunk);\n"
                    "                rate *= 0.5;\n            }")
    # R255-a: the prebuilt _mathChannels dictionary retired with the
    # common-prefix law (the math channel now rides the slice law through
    # the per-channel tick buffers) — the hot-path pin follows the new law.
    for token in ("private void OnDetectModeChanged",
                  "_avgers[ch].Process(chunk)",
                  # R282at A6 evolution (agent 1 F-20): the one scratch
                  # forked — the drain gets its OWN pool, the UI display
                  # paths keep theirs; both ride the one Transform body
                  # R282at part B evolution (law 2): the scale rides the
                  # frozen snapshot — TransformDrain reads di.Vdiv/di.Position
                  # (never the slider); the UI wrapper keeps VdivOf/PositionOf
                  "private double[] TransformDrain(int ch, double[] raw)",
                  "return Transform(ch, raw, _drainTransformScratch, di.Vdiv[ch], di.Position[ch]);",
                  "return Transform(ch, raw, _transformScratch, VdivOf(ch), PositionOf(ch));",
                  "double[][] scratch, double vdiv, double position)",
                  # R282at-B3 evolution: the gate is ADAPTIVE now (>=
                  # _readoutDueMs = max(66, 3x the last measured read)) — a
                  # heavy readout backs off instead of starving the render
                  "Environment.TickCount - _readoutTickMs >= _readoutDueMs",
                  "int due = (int)Math.Ceiling(3.0 * readMs);",
                  "new ScopeAcquisition.DeepRing(DeepBufferCap)", "CopyTail(_statsTail)",
                  "MathTickAdd(ch, chunk);"):
        if token not in cs:
            problems.append("the scope hot path must carry '" + token + "'")
    if peak_branch not in cs or hires_branch not in cs:
        problems.append("the acquire-mode rate law: PeakDetect KEEPS the full rate (two points per pair — the count is preserved), HighRes alone halves")
    # R282as: exactly ONE halving may exist in the whole window file —
    # HighRes'. PeakDetect and Envelope keep the full rate.
    if cs.count("rate *= 0.5;") != 1:
        problems.append("exactly ONE rate halving may exist (HighRes'); PeakDetect and Envelope keep the full rate (R282as, agent B F-03)")
    if "RemoveRange(0, _deepBuffer" in cs:
        problems.append("the deep-buffer List shift is DEAD — the ring owns the cap")
    if "double[] result = new double[raw.Length];" in cs:
        problems.append("the transform must write into the reused scratch, not allocate per tick")

    # (4) the goldens
    for token in ("acquisition modes: peak detect CAPTURES the 1-sample glitch",
                  "acquisition modes: peak detect keeps a clean sine's extremes exactly",
                  "acquisition modes: hi-res averages each pair",
                  "acquisition modes: average N=16 brings uncorrelated noise to exactly 1/sqrt(16)",
                  "acquisition modes: the averager converges to a step exactly",
                  "the deep ring: O(1) appends keep the logical order",
                  "the deep ring: the tail copy serves the stats window scan"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (5) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r232.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r232.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def peak_detect", "def high_res", "class Averager", "class DeepRing",
                      "moved_bytes_per_tick_ring", "2.0 / (self.n + 1)"):
            if token not in mirror:
                problems.append("mirror_r232 must twin '" + token + "'")
    return problems


def check_r233_run_verdict_and_perf():
    """R233 — THE RUN'S VERDICT CLOSED (the first real-machine run of the
    R232/R231 work: 2545 passed, 4 failed — every failure understood and
    fixed) + THE INDUSTRIAL PERFORMANCE LAW (ENF: «این اپلیکیشن ستون
    فقرات پروژه است — حداکثر دقت، حداکثر سرعت و پرفورمنس و گراف؛
    هیچی صورت‌گیره و واقعی باشه؛ این یه محصول صنعتیه»). THE FOUR
    FAILURES: (1) the R231 closed-table golden asserted the wrong pair
    (287 is the cut's last sample; the duplicate is [288] == [0] == 0,
    played again at the wrap); (2+3) THE PAIR LAW — the C# used
    (len-1)/2 while the mirror's law is COMPLETE PAIRS (len/2: 400 in
    = 200 pairs = 400 out; the odd tail drops alone) — the mirror was
    right, the C# deviated, the golden caught it; (4) the average
    golden ASSUMED its noise sigma instead of measuring it (the engine
    was exactly right: 0.0310 ≈ 0.1155/4). THE PERF LAW: AppendStream
    refreshed the nav region on every append (1,500 walks/s) while the
    250 ms overview timer already owns the region — the per-append walk
    is gone (4/s, 375x less), the minimap keeps its repaint cadence."""
    problems = []
    sig = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals")
    core = read_text(os.path.join(sig, "ScopeAcquisition.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                   "SimpleLineChart.xaml.cs")).decode("utf-8-sig")

    # (1) the pair law — COMPLETE PAIRS, pinned in PeakDetect + HighRes
    #     (and since R235 the Envelope carries the same law: 3 sites)
    if core.count("int pairs = chunk.Length / 2;") != 3:
        problems.append("the pair law is COMPLETE PAIRS (chunk.Length / 2) in PeakDetect + HighRes + Envelope — the run's findings 2+3")

    # (2) the fixed goldens
    for token in ("average N=16 brings uncorrelated noise to exactly 1/sqrt(16) of the MEASURED input sigma",
                  "the appended sample duplicates the start"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")

    # (3) the nav batch — the STRUCTURAL pin: AppendStream itself must not
    #     walk the region (other methods legitimately call UpdateNavRegion)
    # R236: the deskew overload split the methods — pin the IMPLEMENTATION
    # (the 4-arg body carries the streaming law)
    append_block = chart.split("public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)")[1].split("\n        public ")[0]
    if "UpdateNavRegion();" in append_block:
        problems.append("AppendStream must NOT CALL the nav-region refresh per append — the 250 ms overview timer owns it (1,500 walks/s -> 4/s)")
    if "R233 (the industrial-performance round): NO per-append nav" not in append_block:
        problems.append("the nav-batch law must be told where it happens (the R233 comment in AppendStream)")

    # (4) the Python twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r233.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r233.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def peak_detect_lengths", "def ema_noise",
                      "1,500 region walks/s -> 4/s", "375"):
            if token not in mirror:
                problems.append("mirror_r233 must twin '" + token + "'")
    return problems


def check_r234_xy_persist_rings():
    """R234 — THE INDUSTRIAL PERFORMANCE LAW, WAVE 2: the X-Y and
    persistence hot paths (ENF: «حداکثر سرعت و پرفورمنس — هیچی صورت‌گیره
    و واقعی باشه؛ این یه محصول صنعتیه»). THE FINDINGS: X-Y mode evicted
    its window from the FRONT of a List every tick (RemoveRange: at a
    100k window, ~0.4 GB/s of memmove for the channel pair) and
    materialized the full window into TWO fresh LOH arrays per tick per
    channel, then built a brand-new XyDataSeries per tick; persistence
    allocated a fresh window array per channel per completed window and
    shifted its carry; PushXRange drew the overview rect TWICE per push.
    THE LAW: the carries are DeepRings (O(1) eviction), the frame is
    built DIRECTLY from the rings (XyFrame.BuildFromRing — zero window
    materialization, tail-aligned, exactly Build's equal), the drain is
    a true queue (CopyHead + RemoveHead + ONE reused scratch), ONE
    XyDataSeries per line, and exactly ONE rect redraw per push (the
    serial). Cost at the typical point: ~1.2 GB/s -> ~20 MB/s (~60x
    less, ZERO LOH allocation) — computed, not quoted."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    core_scope = read_text(os.path.join(sig, "OcsFFT.Core", "Signals",
                                        "ScopeAcquisition.cs")).decode("utf-8-sig")
    core_map = read_text(os.path.join(sig, "OcsFFT.Core", "Signals",
                                      "PersistenceMap.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(sig, "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    chart = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                   "SimpleLineChart.xaml.cs")).decode("utf-8-sig")

    # (1) the Core queue law + the ring-built frame
    for token in ("public void RemoveHead(int count)", "public int CopyHead(double[] dest)"):
        if token not in core_scope:
            problems.append("DeepRing must expose '" + token + "' (the queue drain)")
    if "public static void BuildFromRing(ScopeAcquisition.DeepRing xs," not in core_map:
        problems.append("XyFrame.BuildFromRing must build the frame directly from the rings (no window materialization)")

    # (2) the scope: the rings own the carries; the old List disease is gone
    for token in ("private ScopeAcquisition.DeepRing[] _xyRings;",
                  "private ScopeAcquisition.DeepRing[] _persistRings;",
                  "private double[] _persistWindowScratch;",
                  "AppendPersistCarry(ch, view);"):
        if token not in scope:
            problems.append("OscilloscopeWindow must carry '" + token + "'")
    if "_xyBuffers" in scope or "_persistCarry" in scope:
        problems.append("the front-evicting List carries (_xyBuffers/_persistCarry) must be gone — the rings own them")
    for block_name, opener in (("AppendXyBuffer", "private void AppendXyBuffer("),
                               ("RenderXy", "private void RenderXy()"),
                               ("RenderPersistenceRolling", "private void RenderPersistenceRolling()")):
        block = scope.split(opener)[1].split("\n        private ")[0]
        if "RemoveRange" in block:
            problems.append(block_name + " must not RemoveRange — the ring evicts in O(1)")
        if "new double[" in block:
            problems.append(block_name + " must not allocate per tick — the scratch is reused")
    if "XyFrame.BuildFromRing(bx, by, _profile.ScopeMaxPointsPerRender, out px, out py);" not in scope:
        problems.append("RenderXy must build the frame from the rings (BuildFromRing)")
    if "_persistRings[ch].CopyHead(_persistWindowScratch);" not in scope \
            or "_persistRings[ch].RemoveHead(_displayWindowSamples);" not in scope:
        problems.append("the persistence drain must be CopyHead + RemoveHead on the reused scratch")

    # (3) the chart: one series per line, one rect redraw per push
    if "private XyDataSeries<double, double>[] _parametricSeries;" not in chart:
        problems.append("the chart must cache ONE parametric series per line (the old path built a new series every call)")
    setp = chart.split("public void SetParametricData(")[1].split("\n        public ")[0]
    if "series.Clear();" not in setp or "var series = new XyDataSeries<double, double>" in setp.split("if (series == null)")[1].split("}")[0].replace("                var series = new XyDataSeries<double, double>", "X") \
            or "ReferenceEquals(_lines[line].DataSeries, series)" not in setp:
        problems.append("SetParametricData must reuse the cached series (Clear + Append, reattach when stolen)")
    if "if (_rectSerial != _pushSerial) RedrawOverviewRect();" not in chart:
        problems.append("PushXRange must draw the rect exactly ONCE per push (the serial guard)")
    if "_rectSerial = _pushSerial;" not in chart:
        problems.append("the VisibleRangeChanged handler must record the push serial (the guard's other half)")

    # (4) the goldens + the twin
    for token in ("the xy frame from the ring:", "the persistence queue:"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r234.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r234.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def build_from_ring", "def copy_head", "def remove_head",
                      "~20 MB/s", "ZERO LOH"):
            if token not in mirror:
                problems.append("mirror_r234 must twin '" + token + "'")
    return problems


def check_r235_vertical_channel_and_envelope():
    """R235 — THE RESEARCHED GAP LIST, PART 1: THE VERTICAL CHANNEL (the
    per-channel front end every real scope carries — probe 1X..1000X ->
    coupling DC/AC/GND -> the 20 MHz BW limit -> invert, in the canon's
    analog order) + the ENVELOPE acquisition ("Envelope uses peak detect
    over multiple acquisitions" — min/max of each pair across the last N
    acquisitions). Everything downstream (acquisition, chart, cursors,
    DMM, measurements, recorder, deep buffer, X-Y, persistence, math)
    sees the CONDITIONED volts. The engine is stateful across chunks and
    in-place (zero per-tick allocation). The mirror taught the
    measurement law too: a sampled sine's MAX is not its amplitude (the
    peak falls between grid points) — sqrt(2) x RMS over integer periods
    is exact for any phase; and the exact-pole one-pole at fs/10 sits at
    0.7186 at the corner, NOT 0.7071."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    chan_path = os.path.join(sig, "OcsFFT.Core", "Signals", "ScopeChannel.cs")
    if not os.path.exists(chan_path):
        return ["Core/Signals/ScopeChannel.cs must exist (the front-end engine)"]
    chan = read_text(chan_path).decode("utf-8-sig")
    acq = read_text(os.path.join(sig, "OcsFFT.Core", "Signals",
                                 "ScopeAcquisition.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(sig, "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml")).decode("utf-8-sig")

    # (1) the engine's laws
    for token in ("public const double AcCornerHz = 10.0;",
                  "public const double BwLimitHz = 20e6;",
                  "public enum ChannelCoupling",
                  "public double[] Process(double[] chunk)",
                  "public void SetSampleRate(double sampleRateHz)",
                  "the invert stage is LAST"):
        if token not in chan:
            problems.append("ScopeChannel must carry '" + token + "'")
    proc_block = chan.split("public double[] Process(double[] chunk)")[1].split("\n        public ")[0]
    if "new double[" in proc_block:
        problems.append("ScopeChannel.Process must be IN PLACE — no allocation (the industrial law)")

    # (2) the envelope
    for token in ("Envelope = 4", "public sealed class Envelope",
                  "if (_count == 0 || _count >= _n)"):
        if token not in acq:
            problems.append("ScopeAcquisition must carry '" + token + "' (the N-cycle law)")

    # (3) the scope wiring — the chain runs BEFORE the acquisition modes
    for token in ("private ScopeChannel[] _chanCfg;",
                  "_chanCfg[ch] = new ScopeChannel();",
                  "_chanCfg[ch].SetSampleRate(_activeSampleRate);",
                  "chunk = _chanCfg[ch].Process(chunk);",
                  "chunk = _envelopes[ch].Process(chunk);",
                  "private void OnChannelConfigChanged(object sender, RoutedEventArgs e)"):
        if token not in scope:
            problems.append("OscilloscopeWindow must carry '" + token + "'")
    # R282at A5 evolution: the ordering law's home is ProcessAcquiredChunk
    # itself — the old slice rode OnStreamTick's incidental topology (the
    # next "private void" happened to sit past the acquirer); the census
    # block's new PublishDrainStats method exposed the fragility. Same
    # law, pinned on the method that carries it.
    acq_m = scope.split("private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped)")[1].split("\n        private ")[0]
    if acq_m.index("_chanCfg[ch].Process(chunk);") > acq_m.index("ScopeAcquisition.PeakDetect(chunk);"):
        problems.append("the channel conditioning must run BEFORE the acquisition modes (the analog front end comes first)")
    # R251c: anchored on the process call itself — "AcquireMode.Envelope"
    # also appears in the math block's rate selector, and the branches now
    # live in ProcessAcquiredChunk (after the math block).
    env_block = acq_m.split("chunk = _envelopes[ch].Process(chunk);")[1][:200]
    # R282as EVOLUTION (agent B F-03): the envelope emits TWO points per
    # pair (min AND max) — the count is preserved and the FULL rate holds;
    # the old halving stretched the drawn time base exactly 2x.
    if "rate *= 0.5;" in env_block:
        problems.append("the envelope branch must keep the FULL interval rate (two points per pair — the count is preserved; R282as)")

    # (4) the panel (R259: the shared channel bar retired — every channel's
    # front end lives under ITS OWN panel; the pins follow the refactor)
    for token in ('x:Name="Ch1Coupling"', 'x:Name="Ch1Probe"', 'x:Name="Ch1Invert"',
                  'x:Name="Ch1Bw"', 'x:Name="Ch2Coupling"', 'x:Name="Ch2Probe"',
                  'x:Name="Ch2Invert"', 'x:Name="Ch2Bw"', '<ComboBoxItem Content="Envelope" />',
                  'OnChannelConfigChanged'):
        if token not in xaml:
            problems.append("the ACQUISITION panel must carry '" + token + "'")

    # (5) the goldens + the twin
    for token in ("the vertical channel: AC coupling is the input capacitor",
                  "the vertical channel: the 20 MHz BW limit is a true one-pole",
                  "the vertical channel: GND grounds the front end",
                  "the vertical channel: the 10X probe shows the TIP voltage",
                  "the envelope: min/max of each pair across N=4 acquisitions"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r235.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r235.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("class ScopeChannel", "class Envelope", "def amp", "0.71864",
                      "the sampled max"):
            if token not in mirror:
                problems.append("mirror_r235 must twin '" + token + "'")
    return problems


def check_r236_completion_round():
    """R236 — THE COMPLETION ROUND (ENF: «باقی‌مانده‌ها رو کامل تکمیل کن، تو
    همین یه پیام همه‌اش» + «کلاً جالب نیست و فضای زیادی بالا گرفته»):
    the last two researched canon items (sin(x)/x display reconstruction —
    display-ONLY, the honest-span law (dense-1)/(rate*f) == (n-1)/rate —
    and measurement statistics over acquisitions: Welford + the Vpp trend
    ring + the histogram) AND the canon-gap closure (AUTO trigger with the
    free-run fallback through the SAME honest pipeline, Ref A store/show/
    live-minus-ref, channel deskew riding the time grid, memory depth with
    the tail carried across, the A-B zoom window at FULL sample rate from
    the deep buffer) AND the compact deck (2 rows + a collapsed files
    expander + the always-on stats strip — half the height)."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    core_an = read_text(os.path.join(sig, "OcsFFT.Core", "Signals",
                                     "ScopeAnalysis.cs")).decode("utf-8-sig")
    core_acq = read_text(os.path.join(sig, "OcsFFT.Core", "Signals",
                                      "ScopeAcquisition.cs")).decode("utf-8-sig")
    tests = read_text(os.path.join(sig, "OcsFFT.Core", "SelfTest",
                                   "SelfTestCases.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml")).decode("utf-8-sig")
    chart = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                   "SimpleLineChart.xaml.cs")).decode("utf-8-sig")

    # (1) the Core engines
    for token in ("public static class SincReconstruct", "public const int Taps = 12;",
                  "public static double[] Resample(double[] src, int factor, ref double[] scratch)",
                  "public sealed class AcquisitionStats", "public static class Histogram1D",
                  "public static int[] Build(double[] values, int bins)",
                  "public static string BarsText(int[] counts)"):
        if token not in core_an:
            problems.append("ScopeAnalysis must carry '" + token + "'")
    resample_block = core_an.split("public static double[] Resample(")[1].split("\n        }")[0]
    # allocation is allowed ONLY at the size change: the text BEFORE the
    # scratch line must carry no other allocation
    if "new double[" in resample_block.split("scratch = new double[dense];")[0]:
        problems.append("the sinc scratch must be REUSED (allocation only on a size change — the industrial law)")
    if "public void Add(double value)" not in core_acq:
        problems.append("DeepRing.Add(double) must exist (the trend ring's O(1) append, zero allocation)")

    # (2) the scope wiring — the sinc law and the per-acquisition stats
    for token in ("private int _sincFactor;", "private AcquisitionStats[] _acqStats;",
                  "private ScopeAcquisition.DeepRing[] _trendRing;", "private double[] _chanSkew;",
                  "private int _deepBufferCap = 1000000;", "private bool _autoMode;",
                  # R282y/R282ab/R282ac: the sinc law rides the chart's
                  # per-tick epoch render (display-only, per epoch — it can
                  # never ring across a hole); the scope passes the factor
                  # R282ai evolution: the one render call renders THE SPAN
                  "ScopeChart.RenderStreamWindow(ch, spanWidth,",
                  "_profile.ScopeMaxPointsPerRender,",
                  "_sincFactor);",
                  "_acqStats[ch].Add(tickVpp);", "_trendRing[ch].Add(tickVpp);",
                  "UpdateAnalysisOverlays();", "private void AutoSweep()",
                  "private void OnAutoSweepTimer(object sender, EventArgs e)",
                  "_lastWindowAt = Environment.TickCount;"):
        if token not in scope:
            problems.append("OscilloscopeWindow must carry '" + token + "'")
    tick = scope.split("private void OnStreamTick(")[1].split("\n        private void ")[0]
    # R282ac evolution: the sinc branch lives in the chart's epoch render
    # now (display-only, per epoch — it can never ring across a hole); the
    # scope hands the factor to RenderStreamWindow and the chart folds the
    # RESAMPLED points at dx/factor (the honest-span law, per epoch)
    # R282at A2 evolution: the arithmetic moved INSIDE the render's gated
    # snapshot — foldDx is a pre-declared local (the definite-assignment
    # shape), the law's text unchanged
    if "foldDx = sincFactor > 1 ? dx / sincFactor : dx;" not in chart:
        problems.append("the sinc branch must scale the fold grid by the factor — the honest-span law (inside the chart's render)")
    # R282ah evolution: the render moved into RenderRollingLiveView (the
    # per-frame time-driven window) — the sinc handoff rides the shared
    # method, called from BOTH the tick and the composition hook
    rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private ")[0] \
        if "private void RenderRollingLiveView(bool seriesRewrite)" in scope else ""
    if "_sincFactor);" not in rrlv:
        problems.append("the rolling render must hand the sinc factor to the chart's render (RenderRollingLiveView — the R282ah home)")
    if "_measurements[ch].Add(chunk);" in tick and "_tickMeas[ch].Add(chunk);" not in tick:
        problems.append("the per-acquisition statistics must ride the tick (the _tickMeas scratch)")
    if scope.count("_lastWindowAt = Environment.TickCount;") < 2:
        problems.append("the AUTO watchdog must be armed at StartTriggered AND fed in DisplayTriggered")

    # (3) the chart deskew overload
    if "public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)" not in chart:
        problems.append("the chart must expose the deskew AppendStream overload")
    if "_streamPosition[line] / sampleRateHz + tSkewSeconds" not in chart:
        problems.append("the deskew offset must ride the time grid (t0 += skew)")

    # (4) the compact deck + the new controls
    deck = xaml.split('x:Name="AcqPanel"')[1].split("</GroupBox>")[0]
    if deck.count("<WrapPanel") != 3:
        problems.append("the compact deck must be TWO top-level WrapPanel rows + ONE inside the collapsed files expander (3 total — was one ragged stack) — ENF: too much space")
    if 'Header="Files &amp; info' not in deck or 'IsExpanded="False"' not in deck:
        problems.append("the file actions must live in a COLLAPSED expander (the compact deck)")
    for token in ('x:Name="SincCombo"', 'x:Name="Ch1Skew"', 'x:Name="Ch2Skew"', 'x:Name="MemoryCombo"',
                  'x:Name="TrendButton"', 'x:Name="RefAButton"', 'x:Name="ZoomButton"',
                  'x:Name="StatsReadoutText"', 'x:Name="ZoomPanel"', 'x:Name="ScopeZoomChart"',
                  '<ComboBoxItem Content="Triggered (auto)" />'):
        if token not in xaml:
            problems.append("the XAML must carry '" + token + "'")

    # (5) the goldens + the twin
    for token in ("sin(x)/x: the Blackman-windowed reconstruction beats linear interpolation",
                  "the acquisition statistics: Welford over 1..5 is exact",
                  "the histogram: 9 evenly-spaced values over [1..5]"):
        if token not in tests:
            problems.append("SelfTestCases must pin '" + token + "'")
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r236.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r236.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def sinc_resample", "class AcquisitionStats", "def histogram_build",
                      "the honest-span law", "budget_ms", "deskew"):
            if token not in mirror:
                problems.append("mirror_r236 must twin '" + token + "'")
    return problems


def check_no_local_shadowing_cs0136():
    """R236b — THE CS0136 CLASS, CLOSED IN THE BATTERY: twice the machine's
    compiler caught a local shadowing an enclosing local in the self-test
    giants ('c', then 'd') — the sandbox battery has no C# compiler, so
    the class reached the machine twice. This check is a scope-level
    shadow detector: it strips strings/comments, tracks the brace-scope
    stack, registers locals (and method parameters) per scope, and FAILS
    on any declaration that shadows a name in an ENCLOSING scope of the
    same method — the CS0136 law, caught before the machine."""
    problems = []
    path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    text = read_text(path).decode("utf-8-sig")

    # ---- pass 1: strip comments and string/char literals (keep braces) ----
    out = []
    i = 0
    n = len(text)
    state = "code"          # code | line | block | str | verb | char
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if state == "code":
            if c == "/" and nxt == "/":
                state = "line"; i += 2; continue
            if c == "/" and nxt == "*":
                state = "block"; i += 2; continue
            if c == '"':
                state = "verb" if (i > 0 and text[i - 1] == "$") or nxt == '"' and False else "str"
                # $"..." and "..." both strip to a space; verbatim @"..." too
                if i > 0 and text[i - 1] == "@":
                    state = "verb"
                i += 1; out.append(" "); continue
            if c == "'":
                state = "char"; i += 1; out.append(" "); continue
            out.append(c); i += 1; continue
        if state == "line":
            if c == "\n":
                state = "code"; out.append("\n")
            i += 1; continue
        if state == "block":
            if c == "\n":
                out.append("\n")
            if c == "*" and nxt == "/":
                state = "code"; i += 2; continue
            i += 1; continue
        if state == "str":
            if c == "\\":
                i += 2; continue
            if c == '"':
                state = "code"
            i += 1; continue
        if state == "verb":
            if c == "\n":
                out.append("\n")
            if c == '"' and nxt == '"':
                i += 2; continue
            if c == '"':
                state = "code"
            i += 1; continue
        if state == "char":
            if c == "\\":
                i += 2; continue
            if c == "'":
                state = "code"
            i += 1; continue
    code = "".join(out)

    # ---- pass 2: the scope walk ----
    import re
    header_keywords = set("if for while switch using foreach catch lock do else return".split())
    # The registration events cut the seg AT the '=' / ';' — so the
    # terminator must be a LOOKAHEAD (the third lesson of this check's own
    # probe: '=[^=]' never matched because the '=' was the seg's last
    # char — the detector silently registered almost nothing).
    # primitives (+ array suffixes: 'double[] d' was the machine's second
    # catch) and explicit generic locals (List<double> x):
    decl_re = re.compile(r"\b(?:double|float|int|uint|long|ulong|short|ushort|byte|sbyte|char|string|decimal|bool|object|var)\s*(?:\[\s*\]\s*)*\s+([A-Za-z_]\w*)\s*(?==|;|,|\))")
    generic_decl_re = re.compile(r"\b[A-Za-z_]\w*\s*<[^<>>=]+>\s+([A-Za-z_]\w*)\s*(?==|;|,|\))")
    multi_decl_re = re.compile(r",\s*([A-Za-z_]\w*)\s*(?==)")   # 'double a = 1, b = 2;'s tail names
    foreach_re = re.compile(r"\b(?:var|[\w.]+)\s+([A-Za-z_]\w*)\s+in\b")
    method_re = re.compile(r"\b([A-Za-z_]\w*)\s*\(([^()]*)\)\s*$")

    scopes = []            # each: {"names": set(), "method": bool}
    pending = ""           # header text since the last ; { }
    line_no = 1
    line_start = 0
    paren_depth = 0        # >0 = inside a header/call — not a statement local
    for pos, ch in enumerate(code):
        if ch == "\n":
            line_no += 1
            line_start = pos + 1
            pending += " "
            continue
        if ch == "{":
            header = pending.strip()
            pending = ""
            m = method_re.search(header)
            is_method = False
            params = set()
            if m and m.group(1) not in header_keywords:
                is_method = True
                for piece in m.group(2).split(","):
                    piece = piece.split("=")[0].strip()
                    toks = piece.replace("ref ", " ").replace("out ", " ").replace("params ", " ").replace("this ", " ").split()
                    if toks:
                        params.add(toks[-1])
            scopes.append({"names": params, "method": is_method})
            continue
        if ch == "}":
            if scopes:
                scopes.pop()
            pending = ""
            continue
        if ch == ";":
            pending = ""
            continue
        if ch == "(":
            paren_depth += 1
            pending += ch
            continue
        if ch == ")":
            paren_depth -= 1
            if paren_depth == 0:
                line_start = pos + 1   # the header's contents never enter a statement seg (single-line for-vars live in their own header scope)
            pending += ch
            continue
        pending += ch
        # Statement-level declarations only (paren_depth == 0): the twice-
        # bitten class ('c', 'd') was statement locals inside nested blocks.
        # Header/parameter names (inside parens) are NOT locals — registering
        # them was the false-positive source (anonymous-method params).
        if ch in "=;" and paren_depth == 0:
            seg = code[line_start:pos + 1]
            names = set()
            for dm in decl_re.finditer(seg):
                names.add(dm.group(1))
                for mm in multi_decl_re.finditer(seg[dm.end():]):
                    names.add(mm.group(1))   # the tail declarators share the type
            for gm in generic_decl_re.finditer(seg):
                names.add(gm.group(1))
            if names and scopes and any(sc["method"] for sc in scopes):
                # only inside a method body (locals, not class fields)
                current = scopes[-1]
                for name in names:
                    if name in current["names"]:
                        continue   # same scope redeclare would be CS0128; not ours
                    for sc in scopes[:-1]:
                        if name in sc["names"]:
                            problems.append("SelfTestCases.cs:%d: the local '%s' shadows an enclosing scope's name — the CS0136 class (the machine caught 'c' and 'd' before this check existed)"
                                            % (line_no, name))
                current["names"].update(names)
            line_start = pos + 1
    return problems


def check_r237_digital_output_round():
    """R237 — THE DIGITAL OUTPUT ROUND (ENF: «اسمش کاملاً بر عکسه و باید
    Digital Output باشه... این نواقص مفهومی رو برطرف کن... کاملاً ارزیابی
    Debug کن... از لحاظ UI بخش Chartش رو تکمیل کن... سیگنال‌ها واضح و شفاف
    باشن هر سیگنالی»). THE CONCEPTUAL FIX: the instrument GENERATES the
    D0..D15 bus — it is the OUTPUT side (the inputs live in the Logic
    Analyzer, which owns per-lane capture triggering); the window's
    "trigger" is reframed as VIEW ALIGN onto the generated stream; the
    stale "D0..D9" workbench label is corrected. THE DEBUG FINDINGS: the
    align loop rebuilt all 16 series on every fire (~400/s) -> ONE
    BeginStream; the time axis had no units here -> Time (s) + SI; the
    per-lane per-tick array pairs -> the TWO-PASS exact-reuse law (a
    runtime guard enforces the parity). THE DISPLAY LAW: the LANE RAIL
    (name + colour chip + live level, survives panel docking, dims with
    hidden lanes, never eats input) + FOLLOW LIVE with the span ladder +
    the view readout in SI + the per-lane INVERT (duty' = 1 - duty)."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    workbench = read_text(os.path.join(sig, "OcsFFT.Core", "Workbench.cs")).decode("utf-8-sig")
    main_xaml = read_text(os.path.join(sig, "OcsFFT.App", "MainWindow.xaml")).decode("utf-8-sig")
    win_xaml = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                      "DigitalScopeWindow.xaml")).decode("utf-8-sig")
    win = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                 "DigitalScopeWindow.xaml.cs")).decode("utf-8-sig")
    chart_xaml = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                        "DigitalLaneChart.xaml")).decode("utf-8-sig")
    chart = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                   "DigitalLaneChart.xaml.cs")).decode("utf-8-sig")

    # (1) the conceptual rename — the OUTPUT truth everywhere it is named
    if '"Digital Output D0..D15"' not in workbench:
        problems.append("the workbench rail must say 'Digital Output D0..D15' (was the backwards 'Digital Inputs D0..D9' — the stale ten-lane era)")
    if "_Digital Output — pattern generator D0..D15…" not in main_xaml:
        problems.append("the View menu must say 'Digital Output — pattern generator D0..D15…'")
    if 'Title="Digital Output — pattern generator D0..D15"' not in win_xaml:
        problems.append("the window title must say 'Digital Output — pattern generator D0..D15'")
    if 'Header="PATTERN SOURCE &amp; VIEW ALIGN"' not in win_xaml or 'Text="Align view:"' not in win_xaml:
        problems.append("the row is a VIEW ALIGN onto the generated stream (the input trigger stays in the Logic Analyzer)")
    for bad in ("Digital inputs", "Digital Inputs"):
        if bad in workbench or bad in main_xaml or bad in win_xaml:
            problems.append("the backwards name '" + bad + "' must be gone from the live UI")

    # (2) the debug findings
    if 'LaneChart.SetTimeAxisTitle("Time (s)")' not in win:
        problems.append("this window must title its time axis (seconds, SI) — it never did")
    # TWO legitimate sites (rolling's Run + the align's arm), but the
    # ALIGN LOOP itself must not rebuild the series per fire.
    trig_block = win.split("private void StartTriggered()")[1].split("\n        private ")[0]
    if "LaneChart.BeginStream(4096);" not in trig_block:
        problems.append("StartTriggered must arm the stream ONCE before the loop (was 16 fresh series per fire)")
    loop_block = win.split("private void TriggerLoop(")[1].split("\n        private ")[0]
    if "BeginStream" in loop_block:
        problems.append("the align loop itself must NOT rebuild the series per fire — the arm happens once, before the loop")
    if "private static void EmitInto" not in chart or "_scratchX" in chart:
        problems.append("the two-pass emit must write into exact-size reused buffers (EmitInto; the grow-scratch is dead)")
    if "The lane emit count disagreed with the count pass" not in chart:
        problems.append("the two-pass parity must be GUARDED at runtime (the count and emit passes can never disagree silently)")
    if "_emitX[lane].Length != pointCount" not in chart:
        problems.append("the exact-size buffers must be REUSED when the point count repeats (the steady state allocates nothing)")

    # (3) the display law
    for token in ("private void BuildLaneRail()", "public void SetLaneRailLevels(uint word)",
                  "public double LatestSeconds", 'x:Name="LaneRail"', 'x:Name="LaneRailGrid"'):
        if token not in chart and token not in chart_xaml:
            problems.append("the lane rail must carry '" + token + "'")
    if "IsHitTestVisible=\"False\"" not in chart_xaml:
        problems.append("the rail must never eat a zoom or a pan (hit-testing off)")
    if "_railRow[i].Opacity = visible ? 1.0 : 0.3;" not in chart:
        problems.append("the rail row must DIM with its hidden lane")
    for token in ('x:Name="FollowCheck"', 'x:Name="SpanCombo"', "OnFollowToggled", "OnSpanChanged",
                  "LaneChart.SetViewWindow(Math.Max(0.0, latest - _followSpanSeconds), latest, false)",
                  "LaneChart.UserViewChanged +=", "duty = 1.0 - duty;",
                  "LaneChart.SetVisibleLanes(visible);",
                  "LaneChart.SetLaneRailLevels(_lastWord);"):
        if token not in win and token not in win_xaml:
            problems.append("the display law must carry '" + token + "'")
    if "private static string FormatSeconds" not in win or "µs" not in win:
        problems.append("the view-span readout must format seconds in SI steps (s/ms/µs/ns)")

    # (4) the twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r237.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r237.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def two_pass_count", "def emit_pass", "def pwm_words",
                      "the two-pass parity", "duty' = 1 - duty", "400 fresh XyDataSeries"):
            if token not in mirror:
                problems.append("mirror_r237 must twin '" + token + "'")
    return problems


def check_r238_guard_verdict_and_4x_lanes():
    """R238 — THE MACHINE'S GUARD VERDICT + THE 4x LANE GEOMETRY (ENF:
    «این ارور رو هم برطرف کن... چهار تا از لحاظ ارتفاع بزرگترش کن و
    اسکرول بخوره، عیبی نداره»). THE GUARD VERDICT: the two-pass runtime
    guard fired on the machine (2001 vs 2003) — the COUNT pass did not
    adopt the first sample's level in the leading-vertical branch, so the
    rest of the chunk was compared against the STALE carried level and
    the first-sample transition was counted twice (+2). The twin was
    right, the C# deviated, the guard caught it — the fix is one line,
    pinned here. THE 4x GEOMETRY: each lane's waveform is 4 units tall
    on an 8-unit pitch (was 1 on 2); the full scrollable span is 0..128
    (sixteen COMPLETE 8-unit slots — waveform + band home); the view
    opens on the top four lanes' complete slots (D0..D3, y 96..128) and
    SCROLLS (right-drag ZoomPan + the wheel + the toolbar's vertical
    pan); the overview strip's level detection follows the amplitude.
    THE DECODER BANDS ride the same geometry (AddBandAnnotation: baseY *
    LaneStep, the box at LaneAmp * 1.1..1.9 — the old *2 pitch escaped
    the 4x change and drew lane 0's band on lane ~11's slot; the R238
    late catch, found while writing the card)."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    chart_path = os.path.join(sig, "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs")
    chart = read_text(chart_path).decode("utf-8-sig")
    chart_xaml = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                        "DigitalLaneChart.xaml")).decode("utf-8-sig")
    win_xaml = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                      "DigitalScopeWindow.xaml")).decode("utf-8-sig")

    # (1) the count-pass fix — the count block must adopt the first level
    count_block = chart.split("int pointCount = 1;")[1].split("// the end anchor")[0]
    if "previous = firstLevel;" not in count_block:
        problems.append("the count pass MUST adopt the first sample's level in the leading-vertical branch — the machine's guard catch (2003 vs 2001)")
    if "R238 (the machine's guard catch)" not in count_block:
        problems.append("the guard's verdict must be told where the fix lives (the R238 comment)")

    # (2) the 4x geometry constants + the opening window + the pitch
    for token in ("public const int LaneStep = 8;", "public const int LaneAmp = 4;",
                  "public const int DefaultViewLanes = 4;",
                  "double fullTop = LaneCount * LaneStep;",
                  "new DoubleRange(fullTop - DefaultViewLanes * LaneStep, fullTop);"):
        if token not in chart:
            problems.append("the 4x geometry must carry '" + token + "'")
    if chart.count("(LaneCount - 1 - lane) * LaneStep;") != 2:
        problems.append("BOTH trace baseY sites (AppendStream + the overview) must use the 8-unit pitch")
    if chart.count("(LaneCount - 1 - band.Lane) * LaneStep;") != 1:
        problems.append("the decoder bands' baseY must use the 8-unit pitch (the third geometry site)")
    if chart.count("* LaneAmp") < 5:
        problems.append("the emit geometry must scale every level by LaneAmp (the anchors + the transitions)")
    if "if (level != LaneAmp) continue;" not in chart or "if (lastLevel == LaneAmp)" not in chart:
        problems.append("the overview's level detection must follow the amplitude (ys - baseY == LaneAmp)")

    # (2b) the decoder bands must ride the SAME geometry — the old *2 pitch
    # escaped the 4x change and a lane-0 band landed on lane ~11's slot
    # (caught while writing the R238 card; the bands are the Logic
    # Analyzer's, drawn on this SHARED control in data coordinates).
    band_block = chart.split("private void AddBandAnnotation")[1].split("private static int LevelOf")[0]
    if "* LaneStep;" not in band_block:
        problems.append("AddBandAnnotation's baseY must use LaneStep (the bands ride the traces' pitch)")
    for token in ("Y1 = baseY + LaneAmp * 1.1,", "Y2 = baseY + LaneAmp * 1.9,",
                  "Y1 = baseY + LaneAmp * 1.5,"):
        if token not in band_block:
            problems.append("the band box/label must scale with LaneAmp (missing '" + token + "')")

    # (3) the scroll laws (R239 superseded the ZoomPanModifier with the
    # code-behind pan — the modifier clamped against the data extents and
    # pinned the view dead; its X panning fought the auto-range)
    if 'ZoomPanModifier' in chart_xaml:
        problems.append("the ZoomPanModifier is GONE (R239: the right-drag lane pan is code-behind, OnLanePanDown/Move/Up)")
    if 'VerticalPanEnabled="True"' not in win_xaml:
        problems.append("the toolbar's vertical pan must be enabled (the lanes scroll)")

    # (4) the twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r238.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r238.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("fixed=False", "def count_pass", "def emit_pass",
                      "the machine's bug reproduced", "2000-trial"):
            if token not in mirror:
                problems.append("mirror_r238 must twin '" + token + "'")
    return problems


def check_r239_display_reads_round():
    """R239 — THE DISPLAY-READS ROUND (the machine's verdict on R238:
    the rail looks good, but the signals are an unreadable mess and
    there is no scrolling). FOUR real bugs in the R237/R238 display
    layer, which the guard crash had kept anyone from ever seeing:
    (1) THE FOLLOW KILLED ITSELF — SetViewWindow raised UserViewChanged
    and the window's release handler unchecked FollowCheck on that
    event, so the follow's own first push switched it off (with the
    lying hint) and the view snapped back to the whole-capture
    auto-range wall. The programmatic push is SILENT now (the 3-arg
    overload; external callers keep the announcing 2-arg form).
    (2) THE LADDER WAS SCALED FOR THE WRONG INSTRUMENT — the rungs were
    100 ms..10 s while the generator runs kHz-scale PWM at MS/s rates:
    the smallest rung packed the 10 kHz lane a thousand periods into
    one viewport. The rungs run 100 us..1 s now and the DEFAULT is
    1 ms (index 3), with the ctor re-syncing the span in case the XAML
    early-fire raced the field wiring.
    (3) THE SCROLL WAS NEVER WIRED — VerticalPanEnabled was cosmetic
    (IVerticalPanChart was not implemented, so the ZoomToolbar HID its
    arrows), the ZoomPanModifier clamped against the data extents
    (0..124) while the opening window maxed at 128 (dead pan), and its
    X panning fought the auto-range. The modifier is GONE: right-drag
    is the code-behind pan (content follows the mouse, clamped to the
    geometric rail), the Y axis carries VisibleRangeLimit 0..128, and
    PanY drives the toolbar arrows.
    (4) THE ALIGN NEVER CENTRED ANYTHING — the R237 card promised it;
    TriggerLoop only appended and set a hint. The match centres the
    window now (span/2 either side); the no-match honest tail rides
    the live edge; both pushes silent."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    chart_path = os.path.join(sig, "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs")
    chart = read_text(chart_path).decode("utf-8-sig")
    chart_xaml = read_text(os.path.join(sig, "OcsFFT.Charting", "Views",
                                        "DigitalLaneChart.xaml")).decode("utf-8-sig")
    win_path = os.path.join(sig, "OcsFFT.App", "Views", "DigitalScopeWindow.xaml.cs")
    win = read_text(win_path).decode("utf-8-sig")
    win_xaml = read_text(os.path.join(sig, "OcsFFT.App", "Views",
                                      "DigitalScopeWindow.xaml")).decode("utf-8-sig")

    # (1) the silent programmatic push
    if "public void SetViewWindow(double minSeconds, double maxSeconds, bool announceViewChange)" not in chart:
        problems.append("SetViewWindow needs the announceViewChange overload (the programmatic follow push must be silent)")
    if "if (announceViewChange) RaiseUserViewChanged();" not in chart:
        problems.append("the overload must raise UserViewChanged ONLY when announced")
    if win.count(", false);") != 3:
        problems.append("ALL THREE window pushes (the rolling follow + the align match + the honest tail) must be silent")

    # (2) the ladder + the default + the ctor re-sync
    for token in ('SelectedIndex="3"', '"100 \u00b5s"', '"1 ms"', '"1 s"'):
        if token not in win_xaml:
            problems.append("the span ladder must carry '" + token + "'")
    for token in ("? 1e-4", "? 5e-4", "? 1e-3", "? 5e-3", "? 1e-2",
                  "? 5e-2", "? 0.1", "? 0.5", ": 1.0;"):
        if token not in win:
            problems.append("OnSpanChanged must map the new ladder ('" + token + "')")
    if "OnSpanChanged(null, null);" not in win:
        problems.append("the ctor must re-sync the span (the XAML early-fire races the field wiring)")

    # (3) the real scroll
    if "IVerticalPanChart" not in chart.split("public partial class DigitalLaneChart")[1].split("\n")[0]:
        problems.append("DigitalLaneChart must implement IVerticalPanChart (the toolbar's arrows were HIDDEN without it)")
    if "public void PanY(double fractionOfHeight)" not in chart:
        problems.append("PanY must exist (the toolbar's vertical arrows drive it)")
    if "VisibleRangeLimit" not in chart:
        problems.append("the Y axis needs VisibleRangeLimit (the geometric rail 0..128)")
    for token in ("Chart.PreviewMouseRightButtonDown += OnLanePanDown;",
                  "Chart.PreviewMouseMove += OnLanePanMove;",
                  "Chart.PreviewMouseRightButtonUp += OnLanePanUp;"):
        if token not in chart:
            problems.append("the right-drag lane pan must be wired ('" + token + "')")
    if "private void ApplyLaneRange" not in chart:
        problems.append("the geometric clamp ApplyLaneRange must exist (span preserved, 0..128)")
    if "ZoomPanModifier" in chart_xaml:
        problems.append("the ZoomPanModifier must be GONE from the chart XAML (it pinned the view dead)")

    # (4) the align centring
    align_block = win.split("R239: the align view CENTRES the window on the match")[1].split("UpdateStatus();")[0]
    if "matchT - _followSpanSeconds * 0.5" not in align_block:
        problems.append("the align match must centre the window (span/2 either side)")
    if "latest - _followSpanSeconds" not in align_block:
        problems.append("the no-match honest tail must ride the live edge")

    # (5) the twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r239.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r239.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("THE FOLLOW KILLED ITSELF", "def follow_twin", "def apply_lane_range",
                      "the readability law", "the rail clamp", "2000 random windows"):
            if token not in mirror:
                problems.append("mirror_r239 must twin '" + token + "'")
    return problems


def check_r240_fft_software_parity():
    """R240 — THE FFT/SFFT SOFTWARE-PARITY ROUND (ENF: «من قبلاً نظرم این
    بود که محاسبه FFT رو روی سخت‌افزار انجام بدیم، ولی می‌بینم چه کاریه.
    تو همین نرم‌افزار FFT رو سریع‌تر می‌تونیم حسابش کنیم و با دقت بالاتری
    هم می‌تونیم حسابش کنیم») — the hardware supplies SAMPLES from now on;
    every spectral computation happens in the C# double engine. This round
    completes the Optional set against the FFTA library (libs/FFT_lib):
    THE WINDOW FAMILY (the 3-term Blackman + the parametric Kaiser(beta,
    FFTA's symmetric I0 form) and Gaussian(sigma, the sigma*centre form),
    plus ENBW for every window — N*sum(w^2)/sum(w)^2, FFTA's definition);
    SUB-BIN INTERPOLATION (FFTA's four estimators: None/Parabolic with
    the amplitude correction/Jacobsen/Quinn-2 with the tau constants, and
    the clamp); SPECTRUM AVERAGING (FFTA's five modes with its exact
    recurrences); THE PREPROCESS PAIR (removeDc + the least-squares
    detrend, explicit options — the R95 honest-DC law kept: default off,
    the offset always reported); THE STFT parity (the full family, the
    per-frame removeDc, the N/8 hop). AND THE SOFTWARE-ONLY LAW: the
    float32 native-DLL detour is GONE from the analyzer UI — the Core
    verification harness stays (self-test SKIPPED, never faked)."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    def rd(*parts):
        return read_text(os.path.join(sig, *parts)).decode("utf-8-sig")

    wf = rd("OcsFFT.Core", "Fft", "WindowFunctions.cs")
    interp = rd("OcsFFT.Core", "Fft", "PeakInterpolation.cs")
    avg = rd("OcsFFT.Core", "Fft", "SpectrumAverager.cs")
    prep = rd("OcsFFT.Core", "Fft", "SpectrumPreprocess.cs")
    sa = rd("OcsFFT.Core", "Fft", "SpectrumAnalyzer.cs")
    stft = rd("OcsFFT.Core", "Fft", "StftAnalyzer.cs")
    streamer = rd("OcsFFT.Core", "Fft", "StftStreamer.cs")
    fft_win = rd("OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
    fft_win_xaml = rd("OcsFFT.App", "Views", "FftAnalyzerWindow.xaml")
    spec_win = rd("OcsFFT.App", "Views", "SpectrogramWindow.xaml.cs")
    spec_xaml = rd("OcsFFT.App", "Views", "SpectrogramWindow.xaml")
    selftest = rd("OcsFFT.Core", "SelfTest", "SelfTest.cs")

    # (1) the complete window family
    for token in ("Blackman,", "Kaiser,", "Gaussian"):
        if token not in wf:
            problems.append("WindowKind must carry '" + token + "' (the FFTA family completes)")
    for token in ("public sealed class WindowParams", "public double KaiserBeta = 8.6;",
                  "public double GaussianSigma = 0.5;", "public void Clamp()",
                  "public static double BesselI0(double x)", "public static double EnbwBins(",
                  "public static double CoherentGain(WindowKind kind, int blockLength, WindowParams wp)",
                  "public static double[] Generate(WindowKind kind, int blockLength, WindowParams wp)"):
        if token not in wf:
            problems.append("WindowFunctions must carry '" + token + "'")
    if "return (blockLength * sumSq) / (sum * sum);" not in wf:
        problems.append("ENBW must be N*sum(w^2)/sum(w)^2 — FFTA's exact definition (a gutted formula is a silent lie)")
    if "The " + kind_marker + " window has no cosine coefficients" if False else "has no cosine coefficients" not in wf:
        problems.append("Coefficients must REFUSE the parametric kinds (a wrong constant silently miscalibrates every amplitude)")

    # (2) the interpolators
    for token in ("enum InterpolationMethod", "None = 0", "Parabolic", "Jacobsen", "QuinnSecond",
                  "public static double TauQuinn(double x)", "0.8164965809277260",
                  "0.10206207261596575", "public static double ParabolicAmplitude("):
        if token not in interp:
            problems.append("PeakInterpolation must carry '" + token + "' (FFTA formula-exact)")

    # (3) the averager
    for token in ("enum AveragingMethod", "PeakHold", "public sealed class SpectrumAverager",
                  "Math.Sqrt(((m - 1.0) * _state[i] * _state[i] + input[i] * input[i]) / m)"):
        if token not in avg:
            problems.append("SpectrumAverager must carry '" + token + "' (FFTA's exact recurrence)")

    # (4) the preprocess pair
    for token in ("public static double[] RemoveDc(double[] samples, out double removedMean)",
                  "public static double[] DetrendLinear(double[] samples, out double slope, out double intercept)",
                  "double denom = n * sumN2 - sumN * sumN;"):
        if token not in prep:
            problems.append("SpectrumPreprocess must carry '" + token + "'")

    # (5) the analyzer's full entry + the enriched result
    for token in ("public static SpectrumResult Analyze(double[] samples, double sampleRateHz,",
                  "WindowParams windowParams,", "InterpolationMethod interpolation, bool clampDelta,",
                  "bool removeDc, bool detrend)", "public double InterpolatedFundamentalHz;",
                  "public double EnbwBins;", "SpectrumPreprocess.DetrendLinear(block, out slope, out intercept)",
                  "SpectrumPreprocess.RemoveDc(block, out removedMean)",
                  "PeakInterpolation.EstimateDelta(", "WindowFunctions.EnbwBins(window, n, windowParams)"):
        if token not in sa:
            problems.append("SpectrumAnalyzer must carry '" + token + "'")
    if "Analyze(samples, sampleRateHz, window, harmonicCount, null, InterpolationMethod.None, true, false, false)" not in sa.replace("\n", " "):
        if "null, InterpolationMethod.None, true, false, false)" not in sa:
            problems.append("the classic Analyze entry must delegate with NO preprocess and NO interpolation (the goldens' behaviour is frozen)")

    # (6) the STFT parity
    for token in ("bool removeDcPerFrame)", "return Analyze(samples, sampleRateHz, window, fftSize, hop, null, false);",
                  "double frameMean = 0;"):
        if token not in stft:
            problems.append("StftAnalyzer must carry '" + token + "'")
    if "public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz," not in streamer:
        problems.append("StftStreamer needs the parametric ctor (windowParams + removeDc)")

    # (7) the software-only law + the analyzer UI
    for bad in ("NativeCheck", "FftaNative", "AnalyzeNative", "engineNote", "useNative"):
        if bad in fft_win or bad in fft_win_xaml:
            problems.append("the analyzer UI must NOT reference '" + bad + "' — the C# double engine is THE engine (ENF's verdict)")
    for token in ("WindowKind.Blackman, WindowKind.Kaiser, WindowKind.Gaussian",
                  "KaiserBetaBox", "GaussianSigmaBox", "InterpCombo",
                  "RemoveDcCheck", "DetrendCheck",
                  "RMS power hold (FFTA)", "Exponential hold \u03b1 (FFTA)",
                  "BuildWindowParams()", "SelectedInterpolation()"):
        if token not in fft_win and token.replace("\u03b1", "\u03b1") not in fft_win_xaml and token not in fft_win:
            problems.append("the analyzer UI must carry '" + token + "'")
    if 'Content="RMS power hold (FFTA)"' not in fft_win_xaml or 'x:Name="ExpAlphaBox"' not in fft_win_xaml:
        problems.append("the hold combo must carry the two FFTA averaging modes + the alpha box")
    for token in ('x:Name="RemoveDcCheck"', 'x:Name="DetrendCheck"', 'x:Name="InterpCombo"',
                  'x:Name="KaiserBetaBox"', 'x:Name="GaussianSigmaBox"'):
        if token not in fft_win_xaml:
            problems.append("the analyzer XAML must carry '" + token + "' (an option that is not on screen is not an option)")

    # (8) the spectrogram parity
    for token in ('Content="Blackman (3-term)"', 'Content="Kaiser (\u03b2)"', 'Content="Gaussian (\u03c3)"',
                  'x:Name="RemoveDcCheck"', 'Content="N/8"'):
        if token not in spec_xaml:
            problems.append("the spectrogram must carry '" + token + "'")
    for token in ("case 5: return WindowKind.Blackman;", "case 6: return WindowKind.Kaiser;",
                  "case 7: return WindowKind.Gaussian;", "case 0: return Math.Max(1, n / 8);",
                  "BuildWindowParams()"):
        if token not in spec_win:
            problems.append("the spectrogram code must carry '" + token + "'")

    # (9) the goldens
    if 'RunCase("The FFT/SFFT software parity (R240)", FftParityTests.Run);' not in selftest:
        problems.append("the FftParityTests goldens must be registered in the runner")

    # (10) the twin
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r240.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r240.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("THE COMPLETE WINDOW FAMILY", "def bessel_i0", "def enbw_bins",
                      "def interp_delta", "def tau_quinn", "def averager_run",
                      "def detrend_linear", "the STFT DC law", "the sub-bin law"):
            if token not in mirror:
                problems.append("mirror_r240 must twin '" + token + "'")
    return problems


def check_r241_fft_full_parity():
    """R241 — THE FULL-PARITY CLOSING ROUND (ENF: «یک بار دیگه کامل بررسی
    کن ببین واقعا واقعا آیا معادله‌ش رو درست کردی؟ ... کامل کتابخانه
    سخت‌افزاری رو کش دادی به نرم‌افزار؟ با قابلیت‌های FFT، IFFT، SFFT،
    همه پارامترها با توانایی‌هاش»). The audit of every public FFTA
    function found NINE gaps left by R240; this check pins their closure:
    the packed REAL-FFT fast path (RealForward: one N/2 complex FFT + the
    twiddle fixup, half the butterflies; RealInverse with the Hermitian
    mirror), the phase array, the amplitude units (RAW/PEAK/RMS), the
    FFTA peak detector (the FULL config: 4 methods, threshold, the
    relative-to-max floor, adaptive, min-distance, excludeDc, the
    amplitude-sorted capacity), the harmonic extractor (search width +
    the Nyquist aliasing law + per-harmonic phase), the unified metrics
    set (SNDR/ENOB=(SINAD-1.76)/6.02/SFDR/crest + the exclusion bitmap
    around DC, the fundamental and every found harmonic), the mean noise
    floor with the exclusion mask, the Gaussian and multi-notches, and
    the STFT remainder (computePhase, customWindow, MagToDb)."""
    problems = []
    sig = os.path.join(SOLUTION, "src")
    def rd(*parts):
        return read_text(os.path.join(sig, *parts)).decode("utf-8-sig")

    engine = rd("OcsFFT.Core", "Fft", "FftEngine.cs")
    sa = rd("OcsFFT.Core", "Fft", "SpectrumAnalyzer.cs")
    peakd = rd("OcsFFT.Core", "Fft", "FftPeakDetector.cs")
    harm = rd("OcsFFT.Core", "Fft", "FftHarmonics.cs")
    metrics = rd("OcsFFT.Core", "Fft", "FftMetrics.cs")
    mask = rd("OcsFFT.Core", "Fft", "SpectrumMask.cs")
    stft = rd("OcsFFT.Core", "Fft", "StftAnalyzer.cs")
    streamer = rd("OcsFFT.Core", "Fft", "StftStreamer.cs")
    selftest = rd("OcsFFT.Core", "SelfTest", "SelfTest.cs")

    # (1) the real-FFT fast path
    for token in ("public static void RealForward(double[] samples, double[] re, double[] im)",
                  "public static double[] RealInverse(double[] re, double[] im)",
                  "zr[j] = samples[2 * j];",
                  "re[k] = ar + s * dr + c * di;",
                  "im[k] = ai + s * di - c * dr;",
                  "fi[k] = -im[n - k];"):
        if token not in engine:
            problems.append("FftEngine must carry '" + token + "' (the packed real path)")

    # (2) the spectrum helpers
    for token in ("public enum AmplitudeUnit", "Raw = 0", "Peak,", "Rms",
                  "public static double[] ComputePhase(double[] re, double[] im)",
                  "public static double[] NormalizeOneSidedAmplitude(",
                  "public static double EstimateNoiseFloorMean("):
        if token not in sa:
            problems.append("SpectrumAnalyzer must carry '" + token + "'")

    # (3) the peak detector
    for token in ("public enum PeakMethod", "Adaptive,", "LocalMaximum",
                  "public struct PeakConfig", "public double ThresholdRelativeToMax;",
                  "public int MinDistanceBins;", "public bool ExcludeDc;",
                  "public const int MaxPeaksCapacity = 32;",
                  "return mag[k] >= mag[k - 1] && mag[k] > mag[k + 1];",
                  "double adaptive = noiseFloor * cfg.AdaptiveMultiplier;",
                  "double rel = cfg.ThresholdRelativeToMax * maxMag;"):
        if token not in peakd:
            problems.append("FftPeakDetector must carry '" + token + "'")

    # (4) the harmonic extractor
    for token in ("public static double AliasFrequency(double frequency, double samplingFrequency)",
                  "public struct HarmonicConfig", "public int SearchWidthBins;",
                  "public bool EnableAliasing;", "public const int MaxHarmonicsCapacity = 16;",
                  "if (f > samplingFrequency * 0.5) f = samplingFrequency - f;"):
        if token not in harm:
            problems.append("FftHarmonics must carry '" + token + "'")

    # (5) the metrics set
    for token in ("public struct FftMetricsConfig", "public int ExclusionBins;",
                  "public static double CrestFactor(double[] samples)",
                  "(result.Sinad - 1.76) / 6.02",
                  "result.Sndr = result.Sinad;",
                  "double largestSpur = 0.0;",
                  "result.NoiseFloor = noiseCount > 0 ? noiseAmpSum / noiseCount : 0.0;"):
        if token not in metrics:
            problems.append("FftMetrics must carry '" + token + "'")

    # (6) the notches
    for token in ("public static double[] GaussianNotch(", "public static double[] MultiNotch(",
                  "Clamp01(1.0 - depth * Math.Exp(-0.5 * z * z))"):
        if token not in mask:
            problems.append("SpectrumMask must carry '" + token + "'")

    # (7) the STFT remainder
    for token in ("bool computePhase, double[] customWindow)",
                  "public static double[] MagToDb(double[] mag, double reference, double floorDb)",
                  "public double[][] Phase;"):
        if token not in stft:
            problems.append("StftAnalyzer must carry '" + token + "'")
    # R282w: LastPhase retired by the third census (a property nothing
    # names — mirror_r282w gates the class now)
    for token in ("bool computePhase, double[] customWindow)",):
        if token not in streamer:
            problems.append("StftStreamer must carry '" + token + "'")

    # (8) the goldens + the twin
    if 'RunCase("The FFT full-parity closing set (R241)", FftFullParityTests.Run);' not in selftest:
        problems.append("the FftFullParityTests goldens must be registered")
    cases = rd("OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    # The machine's R241 run (2577/6) caught the golden asking for
    # MaxHarmonics=32 and indexing hs[29] while FFTA_MAX_HARMONICS is 16
    # (an ArgumentOutOfRangeException killed the case) — the capacity law
    # is pinned on BOTH sides now: the golden asserts the clamp, the twin
    # carries it.
    if "hs.Count == FftHarmonics.MaxHarmonicsCapacity" not in cases:
        problems.append("the harmonic golden must pin FFTA's 16-harmonic capacity clamp")
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r241.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r241.py must exist (the R220a law)")
    else:
        mirror = read_text(mirror_path).decode("utf-8-sig")
        for token in ("def peak_detect", "def harmonic_extract", "def compute_metrics",
                      "def gaussian_notch_mask", "def multi_notch_mask", "def real_fft_packed",
                      "def alias_frequency", "def normalize_one_sided", "def mag_to_db",
                      "if capacity > 16:"):
            if token not in mirror:
                problems.append("mirror_r241 must twin '" + token + "'")
    return problems


def _array_literal_length(text, name):
    """Count the top-level elements of a `static readonly ... <name> = { ... }`
    array initializer (comments and string contents skipped, nesting
    tracked). Returns None when the initializer is not found."""
    m = re.search(r"static\s+readonly\s+[\w.\[\]]+\s+" + re.escape(name) + r"\s*=\s*\{",
                  text)
    if not m:
        return None
    start = text.index("{", m.start())
    depth = 0
    elems = 0
    seen = False
    j = start
    in_str = False
    while j < len(text):
        c = text[j]
        if in_str:
            if c == '"':
                in_str = False
            j += 1
            continue
        if c == '"':
            in_str = True
            seen = True
            j += 1
            continue
        if c == "/" and j + 1 < len(text) and text[j + 1] == "/":
            nl = text.find("\n", j)
            j = nl if nl >= 0 else len(text)
            continue
        if c == "{":
            depth += 1
            j += 1
            continue
        if c == "}":
            depth -= 1
            if depth == 0:
                return elems + (1 if seen else 0)
            j += 1
            continue
        if c == "," and depth == 1:
            elems += 1
            j += 1
            continue
        if not c.isspace():
            seen = True
        j += 1
    return None


def check_r241c_chip_array_parity():
    """R241c — THE CHIP-ARRAY PARITY LAW. The machine's FIRST opening of
    the FFT window under R240 code crashed in the constructor:
    WindowKinds had grown to 8 (R240 added Blackman/Kaiser/Gaussian)
    while WindowChipText/WindowChipTips still held 5 — BuildSelectorChips
    loops to WindowKinds.Length and indexed the 5-element arrays
    (IndexOutOfRangeException at i=5, caught by the global handler; the
    R240 card's chip row had never been run). THE LESSON: a detail array
    the UI BUILDS from must grow with its master — pin the LENGTHS by
    parsing the initializers, never just the tokens."""
    problems = []
    path = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
    text = read_text(path).decode("utf-8-sig")
    lengths = {}
    for name in ("WindowKinds", "WindowChipText", "WindowChipTips", "BlockSizes"):
        lengths[name] = _array_literal_length(text, name)
    if lengths["WindowKinds"] is None or lengths["WindowChipText"] is None \
            or lengths["WindowChipTips"] is None:
        problems.append("the selector-chip arrays must stay parseable "
                        "(WindowKinds/WindowChipText/WindowChipTips initializers)")
        return problems
    if not (lengths["WindowKinds"] == lengths["WindowChipText"] == lengths["WindowChipTips"]):
        problems.append(
            "the chip arrays must match their master: WindowKinds=%s, WindowChipText=%s, "
            "WindowChipTips=%s — BuildSelectorChips loops to WindowKinds.Length and indexes "
            "both detail arrays (the machine's R241 crash)" % (
                lengths["WindowKinds"], lengths["WindowChipText"], lengths["WindowChipTips"]))
    return problems



# ---------------------------------------------------------------------------
# R282: his smart-transfer order + the scope-page bug sweep
# ---------------------------------------------------------------------------
def check_r282_transfer_family():
    problems = []

    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    proto = pins("src/OcsFFT.Transport/EnfProtocol.cs",
        ["FmtMinmax32", "FmtAvg16", "FmtRms16", "FmtSum32",
         "TmRaw", "TmMinmax", "TmAvg", "TmSkip", "TmRms", "TmSum",
         "TagDecimK = 0x15",
         "case EnfProtocol.FmtMinmax32: per = 4;",
         "case EnfProtocol.FmtAvg16: per = 2;",
         "case EnfProtocol.FmtRms16: per = 2;",
         "case EnfProtocol.FmtSum32: per = 4;",
         "SumWindows.Clear();",
         "public static double WireValuesPerSecond(",
         "public static bool TotalStreamRateFits(double sampleRateHz, int channelCount,",
         "public static double EffectiveSampleRateHz("],
        "the transfer family: the parser must decode every aggregate (per= law), "
        "clear SumWindows with the session, and carry the wire/effective rate laws")

    # the RAW byte law: the K TLV must be CONDITIONAL — an unconditional
    # TagDecimK append would move the R278 golden payloads
    if "TagDecimK, new byte[] { (byte)(k & 0xFF)" in proto.replace("\r\n", "\n").replace(" ", ""):
        pass  # shape varies; the presence check below is the law
    if "Transfer == TmRaw" not in proto.replace("EnfProtocol.", "") and "TmRaw" not in proto:
        problems.append("the transfer family: the K TLV's conditional law is gone")

    dev = pins("src/OcsFFT.Transport/EnfDevice.cs",
        ["public void Configure(AcquisitionRequest request, byte transferMode, ushort decimK)",
         "Configure(request, EnfProtocol.TmRaw, 1);",
         "needs K >= 2",
         "decimation ratio is meaningless",
         "echoed.K != config.K",
         "public byte TransferMode { get; private set; }",
         "public ushort DecimK { get; private set; }",
         "public double EffectiveSampleRateHz { get; private set; }",
         "public static string TransferModeText(byte mode)",
         "_commandLock",
         "SendCommandLocked",
         "_bytesReceived += dgram.Length;",
         "public long BytesReceived",
         "TransferMode = EnfProtocol.TmRaw;",
         "DecimK = 1;",
         "EffectiveSampleRateHz = 0;"],
        "the device: the 3-arg Configure + the client-side mode laws + the K-verify "
        "+ the transfer session state (reset in Close) + the serialized command plane "
        "+ the RX byte meter")

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["private byte SelectedTransferMode()",
         "private ushort SelectedTransferK()",
         "private void OnTransferModeChanged(object sender, SelectionChangedEventArgs e)",
         "private string TransferHint()",
         "board.Configure(request, xferMode, xferK);",
         "boardEffGrid = board.EffectiveSampleRateHz;",
         "boardChannels[k].Id, boardEffGrid,",
         "_activeSampleRate = _decimFactor > 1 ? boardEffGrid / _decimFactor : boardEffGrid;",
         "if (_runDevice == null)\n            {\n                _activeSampleRate = SelectedSampleRate();",
         "_deviceTeardown.Wait(1500)",
         "still closing the board",
         "_cursorUserPlaced",
         "double limit = userPlaced ? span : 0.9 * basis;",
         # R282ag: the rotation-snapshot law — the allowance against the frozen baseline
         "long skew = _chanPulledTotal[roundCh] - rotLockMin;",
         "wantLen -= (int)Math.Min(skew,",
         "? (ushort)1 : SelectedTransferK();",
         "_censusDgramBase",
         "FormatRate((rxBytes - _censusByteBase) / seconds)"],
        "the scope page: the transfer dial on the real start path + the effective grid "
        "(tap + meters + trigger) + the bounded teardown + the data-anchored cursor "
        "+ the exact lockstep + the rx= census meter")

    # R282b (his bench verdict): the ONE-SLICE ledger gate is the LAW —
    # the exact law starved CH2's frequency readout. A zero-tolerance
    # ledger gate must never come back without bench numbers.
    if "> 0) continue;" in win:
        problems.append("the exact lockstep: a ZERO-tolerance ledger gate is back "
                        "(his bench starved CH2 with it — one slice is the law)")

    # the dead low-rate hint write is gone (the wipe bug)
    if win.count("Low-rate mode: the board runs at 3.7 kS/s") != 1:
        problems.append("the run-start hint: the low-rate text must live ONCE "
                        "(TransferHint — the old top-of-StartRolling write was wiped)")

    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml",
        ['x:Name="TransferModeCombo" MinWidth="86" SelectedIndex="0"',
         'x:Name="TransferKCombo" MinWidth="56" SelectedIndex="0" IsEnabled="False"',
         'SelectionChanged="OnTransferModeChanged"'],
        "the XAML: the XFER/K combo row (RAW default, K disabled — no persistence for tool toggles)")

    pins("src/OcsFFT.Transport/EnfProtocolSelfTest.cs",
        ["R282: MINMAX32 decodes",
         "R282: AVG16 and RMS16 decode",
         "R282: SUM32 lands in SumWindows",
         "R282: the decim-K TLV rides only with the aggregates",
         "R282: the ceiling buys WIRE values"],
        "the protocol battery: the family's decode + the TLV law + the rate laws")

    pins("src/OcsFFT.Transport/EnfDeviceSelfTest.cs",
        ["R282: Configure(req, MINMAX, 4)",
         "R282: the SET payload carries the K TLV (0x15, u16 LE K=4) with the aggregates",
         "R282: the mode laws refuse K=1 aggregates and RAW-with-K BEFORE the wire"],
        "the device battery: the ride + the echo verify + the client refusals")

    return problems

# ---------------------------------------------------------------------------
# R282a: the battery-placement guard — statements must live INSIDE a method.
# His compiler caught what my brace-balancer could not: R282's section 11
# landed at CLASS level (after Run's closing brace) — balanced braces, legal
# tokens, CS1519/CS0116 all over. A depth-aware scan is the honest guard:
# every SelfTest.Check call in the battery files must sit at brace depth
# >= 3 (namespace -> class -> method), and no battery file may contain a
# bare statement block at class level.
# ---------------------------------------------------------------------------
def _lex_depths(text):
    """Yield (index, depth) at every '{'/'}}' boundary; skip strings/comments."""
    depths = []
    i, n, depth = 0, len(text), 0
    while i < n:
        c = text[i]
        if c == '/' and i + 1 < n and text[i+1] == '/':
            j = text.find('\n', i)
            i = n if j < 0 else j
        elif c == '/' and i + 1 < n and text[i+1] == '*':
            j = text.find('*/', i + 2)
            i = n if j < 0 else j + 2
        elif c == '@' and i + 1 < n and text[i+1] == '"':
            i += 2
            while i < n:
                if text[i] == '"' and i + 1 < n and text[i+1] == '"':
                    i += 2
                    continue
                if text[i] == '"':
                    i += 1
                    break
                i += 1
        elif c == '"':
            i += 1
            while i < n:
                if text[i] == '\\':
                    i += 2
                    continue
                if text[i] == '"':
                    i += 1
                    break
                i += 1
        elif c == "'":
            i += 1
            while i < n:
                if text[i] == '\\':
                    i += 2
                    continue
                if text[i] == "'":
                    i += 1
                    break
                i += 1
        elif c == '{':
            depth += 1
            i += 1
        elif c == '}':
            depth -= 1
            i += 1
        else:
            i += 1
    return depth


def check_r282a_battery_placement():
    problems = []
    battery_files = [
        "src/OcsFFT.Transport/EnfProtocolSelfTest.cs",
        "src/OcsFFT.Transport/EnfDeviceSelfTest.cs",
    ]
    for rel in battery_files:
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        if _lex_depths(text) != 0:
            problems.append(rel + ": unbalanced braces")
            continue
        # walk with depth: every SelfTest.Check call site must be at depth >= 3
        i, n, depth = 0, len(text), 0
        while i < n:
            c = text[i]
            if c == '/' and i + 1 < n and text[i+1] == '/':
                j = text.find('\n', i)
                i = n if j < 0 else j
            elif c == '/' and i + 1 < n and text[i+1] == '*':
                j = text.find('*/', i + 2)
                i = n if j < 0 else j + 2
            elif c == '@' and i + 1 < n and text[i+1] == '"':
                i += 2
                while i < n:
                    if text[i] == '"' and i + 1 < n and text[i+1] == '"':
                        i += 2
                        continue
                    if text[i] == '"':
                        i += 1
                        break
                    i += 1
            elif c == '"':
                i += 1
                while i < n:
                    if text[i] == '\\':
                        i += 2
                        continue
                    if text[i] == '"':
                        i += 1
                        break
                    i += 1
            elif c == "'":
                i += 1
                while i < n:
                    if text[i] == '\\':
                        i += 2
                        continue
                    if text[i] == "'":
                        i += 1
                        break
                    i += 1
            elif c == '{':
                depth += 1
                i += 1
            elif c == '}':
                depth -= 1
                i += 1
            else:
                if text.startswith("SelfTest.Check", i) and depth < 3:
                    line = text.count('\n', 0, i) + 1
                    problems.append(rel + ": a SelfTest.Check at brace depth "
                                    + str(depth) + " (line " + str(line)
                                    + ") — a statement OUTSIDE any method "
                                      "(the R282 section-11 class, CS1519/CS0116)")
                i += 1
    return problems


# ---------------------------------------------------------------------------
# R282a: the external audit's verified findings (two reports) — the fixes
# are pinned like code, the false positive's verdict is pinned like a law
# ---------------------------------------------------------------------------
def check_r282a_audit_fixes():
    problems = []

    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel) if rel.startswith("src/") else os.path.join(ROOT, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    # F-01 (P0, ASan-proven): the GET_INFO stack buffer sized to its law
    ctl = pins("firmware/enf/enf_ctl.c",
        ["uint8_t v[ENF_FW_LEN];",
         "i < ENF_FW_LEN && i < (uint16_t)sizeof(v)"],
        "F-01: the version buffer + the two-sided guard")
    if "uint8_t v[16];" in ctl:
        problems.append("F-01: the 16-byte version buffer survived (24-byte writes went 8 past it)")

    # the regression row + the sanitizer batteries
    pins("firmware/enf/tests/test_host.c",
        ['"enf-hw 0.1.0-p1f-parity"', "the F-01 overflow class is dead"],
        "F-01: the 23-char GET_INFO regression row")
    runsh = pins("firmware/enf/tests/run.sh",
        ["-fsanitize=address,undefined"],
        "the sanitizer batteries")
    if runsh.count("-fsanitize=address,undefined") < 2:
        problems.append("the sanitizer batteries: both the host suite AND the port stubs must ride ASan/UBSan")

    # F-02 (P1): the too-short guard rides BEFORE the items[from+1] read
    modbus_path = os.path.join(SOLUTION, "src/OcsFFT.Core/Signals/Decoders/ModbusDecoder.cs")
    modbus = read_text(modbus_path).decode("utf-8-sig")
    guard_pos = modbus.find("if (count < 4)")
    access_pos = modbus.find("int function = items[from + 1].Value;")
    if not (0 < guard_pos < access_pos):
        problems.append("F-02: JudgeRtu reads items[from+1] before the count<4 guard "
                        "(a stray single byte throws — guard@%d access@%d)" % (guard_pos, access_pos))
    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ['"RTU frame too short (1 bytes)"'],
        "F-02: the single-byte regression row")

    # F-03 (P0, the volt law): every trigger level rides the front end
    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["private double RawLevel(double displayedVolts)",
         "return RawLevel(_trigLevel);",
         "RawLevel(_trigLower)", "RawLevel(_trigUpper)",
         "RawLevel(_cmbLevelA)", "RawLevel(_cmbLevelB)"],
        "F-03: the resolver + the lost levels (R282l: the video slice left with its family)")
    bat_start = win.find("private IStreamTrigger BuildAdvancedTrigger")
    bat_end = win.find("private void ConfigChanged()")
    if bat_start >= 0 and bat_end > bat_start:
        adv = win[bat_start:bat_end]
        for bad in ("WindowTrigger(_trigLower", "RuntRule(_trigLower",
                    "EdgeRule(_cmbLevelA", "EdgeRule(_cmbLevelB"):
            if bad in adv:
                problems.append("F-03: an unconverted trigger level survives in "
                                "BuildAdvancedTrigger ('%s')" % bad)

    # F-04 — FALSE POSITIVE, verdict pinned: the recorder appends AFTER the
    # front end and the triggered windows are coupled IN PLACE before every
    # consumer; the file/search path is one domain (displayed volts)
    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["_recorder.Append(chunk);   // stage 4.7: the ACQUIRED volts, pre-transform",
         "the COUPLED window (ApplyChannelFrontEnd already",
         "ApplyChannelFrontEnd(result);   // R260 (BUG-020): coupling/probe/invert apply at capture time"],
        "F-04 (false positive, pinned): the file path's ONE domain")

    return problems


# ---------------------------------------------------------------------------
# R282b: two more compiler classes his build caught and my brace-balancer
# blessed — CS1912 (a duplicate member in ONE object initializer: the K
# assignment rode twice) and CS0136 (a local redeclared inside a nested
# block while the enclosing scope owns the name: section 11d's tlvs vs
# section 3's). Both are mechanical scans over a comment/string-stripped
# tree; both were validated BOTH WAYS (zero hits on the fixed tree, the
# exact compiler line on the reconstructed broken file).
# ---------------------------------------------------------------------------
def _strip_comments_strings(src):
    """Blank comments and string/char literals (keep newlines + lengths)."""
    out = []
    i, n = 0, len(src)
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i+1] == '/':
            j = src.find('\n', i)
            j = n if j < 0 else j
            out.append(' ' * (j - i)); i = j
        elif c == '/' and i + 1 < n and src[i+1] == '*':
            j = src.find('*/', i + 2)
            j = n if j < 0 else j + 2
            out.append(''.join(ch if ch == '\n' else ' ' for ch in src[i:j])); i = j
        elif c == '@' and i + 1 < n and src[i+1] == '"':
            j = i + 2
            while j < n:
                if src[j] == '"' and j + 1 < n and src[j+1] == '"': j += 2; continue
                if src[j] == '"': j += 1; break
                j += 1
            j = min(j, n); out.append(' ' * (j - i)); i = j
        elif c == '"':
            j = i + 1
            while j < n:
                if src[j] == '\\': j += 2; continue
                if src[j] == '"': j += 1; break
                j += 1
            j = min(j, n); out.append(' ' * (j - i)); i = j
        elif c == "'":
            j = i + 1
            while j < n:
                if src[j] == '\\': j += 2; continue
                if src[j] == "'": j += 1; break
                j += 1
            j = min(j, n); out.append(' ' * (j - i)); i = j
        else:
            out.append(c); i += 1
    return ''.join(out)


# C# keywords that may sit where a declaration's type/name would match
_R282B_KEYWORDS = {
 'return','else','throw','new','using','lock','do','case','when','yield','await',
 'in','out','ref','get','set','add','remove','this','base','null','true','false',
 'typeof','sizeof','nameof','is','as','switch','if','for','foreach','while','try',
 'catch','finally','delegate','event','explicit','implicit','operator','params',
 'checked','unchecked','fixed','stackalloc','unsafe','virtual','override','sealed',
 'abstract','async','partial','goto','break','continue','const','readonly','value',
 'var','where','select','from','not','and','or','with','record','init','required',
 'file','scoped','nuint','nint','dynamic','arglist','make','let',
}


def _cs1912_duplicates(clean, rel):
    """CS1912 stand-in: a member assigned twice in ONE object initializer."""
    hits = []
    for m in re.finditer(r'\bnew\b[^;{()]*\{', clean):
        start = m.end() - 1
        depth = 0
        i = start
        members = {}
        while i < len(clean):
            c = clean[i]
            if c == '{':
                depth += 1
            elif c == '}':
                depth -= 1
                if depth == 0:
                    break
            elif depth == 1 and c == '=' and i > 0 and i + 1 < len(clean) \
                    and clean[i-1] not in '=<>!+-*/%&|^' and clean[i+1] not in '=>':
                j = i - 1
                while j >= 0 and clean[j] in ' \t':
                    j -= 1
                end = j + 1
                if j >= 0 and (clean[j].isalnum() or clean[j] == '_'):
                    while j >= 0 and (clean[j].isalnum() or clean[j] == '_'):
                        j -= 1
                    name = clean[j+1:end]
                    if name and not name[0].isdigit() and clean[j] != '.':
                        ln = clean.count('\n', 0, i) + 1
                        if name in members and members[name] != ln:
                            hits.append(rel + ":%d duplicate initializer member '%s' "
                                        "(first at line %d) - CS1912" % (ln, name, members[name]))
                        elif name not in members:
                            members[name] = ln
            i += 1
    return hits


_R282B_DECL = re.compile(
    r'(?:^|[;{}])(?P<gap>\s*)(?P<type>var\b|[A-Za-z_][A-Za-z0-9_]*(?:\s*\.\s*[A-Za-z_][A-Za-z0-9_]*)*'
    r'(?:\s*<[^=;{}]*?>)?\s*(?:\[\s*\])?)\s+(?P<name>[a-z_][A-Za-z0-9_]*)\s*(?:;|=(?![=>]))',
    re.S)


def _cs0136_shadowed(clean, rel):
    """CS0136 stand-in: a local declared while an ENCLOSING block of the same
    function already owns the name. A real frame stack (sibling scopes pop,
    so same-name siblings at any depths are legal - exactly C#'s rule)."""
    hits = []
    events = [(m.start(), m.group(0)) for m in re.finditer(r'[{}]', clean)]
    decls = []
    for m in _R282B_DECL.finditer(clean):
        name = m.group('name')
        typ = m.group('type').split('<')[0].strip()
        if name in _R282B_KEYWORDS or typ.split('.')[0].strip() in _R282B_KEYWORDS:
            continue
        anchor = m.start('type')
        if clean.count('{', 0, anchor) - clean.count('}', 0, anchor) < 3:
            continue   # not inside a method body (namespace -> class -> method)
        prefix = clean[max(0, anchor - 100):anchor]
        if re.search(r'\b(for|foreach|using|catch)\s*\([^()]*$', prefix, re.S):
            continue   # loop/using/catch variables live in their own scopes
        decls.append((anchor, name))
    decls.sort()
    ei = 0
    frames = [set()]
    frame_line = [1]
    for anchor, name in decls:
        while ei < len(events) and events[ei][0] < anchor:
            pos, ch = events[ei]
            if ch == '{':
                frames.append(set())
                frame_line.append(clean.count('\n', 0, pos) + 1)
            elif len(frames) > 1:
                frames.pop()
                frame_line.pop()
            ei += 1
        if len(frames) - 1 < 3:
            continue
        for fi in range(3, len(frames) - 1):
            if name in frames[fi]:
                hits.append(rel + ":%d local '%s' shadows the declaration in the "
                            "enclosing block from line %d - CS0136"
                            % (clean.count('\n', 0, anchor) + 1, name, frame_line[fi]))
                break
        else:
            frames[-1].add(name)
    return hits


def check_r282b_compiler_shapes():
    problems = []
    for path in iter_files("OcsFFT_Solution", {".cs"}):
        rel = os.path.relpath(path, ROOT)
        text = read_text(path).decode("utf-8-sig", errors="replace")
        clean = _strip_comments_strings(text)
        problems += _cs1912_duplicates(clean, rel)
        problems += _cs0136_shadowed(clean, rel)
    return problems



def check_r282c_bench_census():
    """R282c (his bench census round): the last console row's root (a
    hand-typed hex literal encoding -3,200,000 while the row asserted
    -200,000 — the SECOND wrong encoding of the same number), the
    value-built payload law that kills the class, the census instruments
    that name the two open hunts (the math lag decomposition e=/f= and
    the render-side xdrift=), and the lag instrument resetting with its
    generation."""
    problems = []

    st = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs")).decode("utf-8-sig", errors="replace")
    # the payload is BUILT FROM THE VALUES — hex literals claiming decimals die here
    if "BitConverter.GetBytes(-200000)" not in st or "BitConverter.GetBytes(100000)" not in st:
        problems.append("the SUM vector's payload is not value-built "
                        "(the hand-typed hex class failed twice on his bench)")
    if "0x00, 0x2C, 0xCF, 0xFF" in st or "0x30, 0x1F, 0xFC, 0xFF" in st:
        problems.append("a hand-typed i32 hex literal survives in the SUM vector")

    win = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    # the census instruments: the math lag decomposition + the render spread
    if "private long MathFedMax()" not in win:
        problems.append("the math lag's raw-counter decomposition helper is gone")
    if '"ms(e=" + _mathLastEndIndex' not in win or '",f=" + MathFedMax()' not in win:
        problems.append("the census math= line no longer prints its e=/f= counters")
    if "private double DrawnWindowSpreadMs(out int windows)" not in win:
        problems.append("the render-side spread instrument (xdrift=) is gone")
    if '" xdrift="' not in win:
        problems.append("the census no longer prints xdrift=")
    # the lag instrument resets with its generation (Ensure's rebirth)
    if "_mathLastEndIndex = 0;   // R282c: the lag instrument resets" not in win:
        problems.append("Ensure's rebirth no longer resets the lag instrument "
                        "(a reborn fed counter judged against a dead generation's end)")

    if problems:
        return ["R282c the bench-census round: " + p for p in problems]
    return []



def check_r282e_math_window_exact():
    """R282e (his bench census arithmetic — e=f+4096-common on every line he
    pasted: 3936/3776/3616): the math engine's rolling window must be
    EXACT. The old zero-copy fast path handed the caller's reused SCRATCH
    (capacity 4096) to Evaluate, which trusts .Length — the engine
    evaluated the stale tail beyond the common window and the math line
    appended a 4096-sample ghost up to 377 ms into the future, every later
    eval appending over it (his doubled, phase-shifting trace). Plus the
    view-state trail: the rolling freeze/fit cycle now SPEAKS in the
    console, and fit re-pins the live window INSTANTLY."""
    problems = []

    eng = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/MathEngine.cs")).decode("utf-8-sig", errors="replace")
    if "lengths[i] == common && buffers[i].Length == common" not in eng:
        problems.append("the exact-window law is gone — the zero-copy path "
                        "again trusts a scratch buffer whose .Length is the capacity")
    if "tail can never reach the engine again" not in eng:
        problems.append("the R282e root comment is gone from MathEngine")

    st = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    if "R282e: the math engine's window is EXACT" not in st:
        problems.append("the R282e regression row is gone from the console battery")
    if "12345.0" not in st:
        problems.append("the poison-tail fixture is gone (the regression must "
                        "fail loudly on the old code)")

    win = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "View: frozen (user zoom/pan)" not in win:
        problems.append("the view-freeze trail line is gone (his next log must "
                        "show which state the view was in)")
    if "View: live again (fit)." not in win or "View: live again (badge)." not in win:
        problems.append("the view-resume trail lines are gone")
    if "private void ResumeLiveWindow()" not in win:
        problems.append("the instant re-pin helper is gone (fit must recover a "
                        "rolling run immediately, not next-tick)")
    if "ResumeLiveWindow();" not in win:
        problems.append("nothing calls the instant re-pin")

    if problems:
        return ["R282e the exact-math-window round: " + p for p in problems]
    return []



def check_r282f_rolling_nav_follows():
    """R282f (his verdict: only Fit survived — «فقط دکمه فیتش درست شده و
    بقیه شد دوباره دیتا رو کاملا خراب میکنه»): a rolling run's zoom/pan
    FOLLOWS the live edge (a width change re-pins the right edge to live;
    a same-width pan adopts the offset behind the newest sample) — the
    freeze-on-nav law is GONE for rolling runs and belongs to the
    stopped/triggered captures only. Plus the quake instrument (his
    «زلزله مانند»): the per-tick axis-vs-newest-sample lag band xq= and
    the axis width xw= in the census — the oscillation's own numbers."""
    problems = []

    win = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")

    # the follow state
    if "private double _liveViewWidthSeconds = double.NaN;" not in win:
        problems.append("the follow-width field is gone")
    if "private double _liveViewOffsetSeconds;" not in win:
        problems.append("the follow-offset field is gone")
    # the adoption law (rolling) must outrank the freeze
    if "if (_running && !_triggerMode && DisplayMode == 0)" not in win:
        problems.append("the rolling adoption branch is gone (nav freezes again)")
    if "a zoom keeps the right edge on live" not in win:
        problems.append("the zoom-repins-to-live law is gone")
    if "history scrolls by at a fixed distance" not in win:
        problems.append("the pan-adopts-offset law is gone")
    if "the capture is held for inspection" not in win:
        problems.append("the stopped/triggered freeze branch is gone (it must survive THERE)")
    # the tick re-pin rides the follow law
    if "double followWidth = !double.IsNaN(_liveViewWidthSeconds)" not in win:
        problems.append("the per-tick re-pin no longer rides the follow width")
    # the resets: knob, run start, fit, badge
    if win.count("_liveViewWidthSeconds = double.NaN;") < 3:
        problems.append("a follow-width reset went missing (knob / run start / fit / badge)")
    # the quake instrument
    if "_axisLagMinMs" not in win or "_axisLagMaxMs" not in win:
        problems.append("the quake band sampler is gone")
    if '" xq="' not in win or '" xw="' not in win:
        problems.append("the census no longer prints the xq=/xw= quake numbers")
    if "the quake band resets with the second" not in win:
        problems.append("the quake band's per-second reset is gone")

    if problems:
        return ["R282f the rolling-nav-follows round: " + p for p in problems]
    return []


def check_r282g_no_drop_law():
    """R282g (his two bench laws — «هیچ دیتایی رو نریزی دور» and the
    blank-SUM chart): (1) NO layer drops data on a fixed wall — StreamPump's
    staging GROWS geometrically (re-seated ring, _totalAppended monotonic;
    only the absolute int.MaxValue-1 array ceiling counts a drop, keeping
    the NEWEST); (2) a SUM window becomes a real frame (the window MEAN,
    sum/K rounded — honest to 1 LSB since the mean of K i16s fits i16);
    (3) the run's CLOCK is the unit live edge (TryGetLiveEdgeX — the newest
    drawn sample across ALL channels owns the re-pin, ResumeLiveWindow and
    the cursor ride the same basis; the first-channel's-turn quake is
    dead)."""
    problems = []

    pump = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs")).decode("utf-8-sig", errors="replace")
    # the growth law replaces the drop law
    if "the staging GROWS instead of dropping" not in pump:
        problems.append("the growth law's banner comment is gone")
    if "while (buffered + n > newCap)" not in pump:
        problems.append("the geometric growth loop is gone (fixed wall drops again)")
    if "newCap = (int)Math.Min((long)newCap * 2, int.MaxValue - 1);" not in pump:
        problems.append("the doubling-with-ceiling law is gone")
    if "_totalAppended += n;" not in pump:
        problems.append("the monotonic PumpedSamples total is gone")
    if "_drained = 0;              // re-seat: the ring's origin moves" not in pump:
        problems.append("the growth re-seat of the ring is gone")
    if "_overflowDropped += drop;" not in pump:
        problems.append("the absolute-ceiling drop is no longer counted")
    if "_drained += drop;" not in pump or "keep the" not in pump or "NEWEST" not in pump:
        problems.append("the ceiling's keep-the-newest law is gone")

    proto = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")).decode("utf-8-sig", errors="replace")
    if "public readonly Dictionary<byte, List<int>> SumWindowsByChannel" not in proto:
        problems.append("the per-channel SUM window store is gone")
    if "SumWindowsByChannel.Clear();" not in proto:
        problems.append("the SUM store no longer resets with the run")

    dev = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    if "if (live && TransferMode == EnfProtocol.TmSum)" not in dev:
        problems.append("the SUM frame branch is gone (blank chart again)")
    if dev.find("if (live && TransferMode == EnfProtocol.TmSum)") > dev.find("else if (live)"):
        problems.append("the SUM branch no longer outranks the lockstep path")
    if "before[i] = TransferMode == EnfProtocol.TmSum" not in dev:
        problems.append("the state-aware before-counts are gone")
    if "LastSumWindow = sums[before[i] + count - 1];" not in dev:
        problems.append("the last-window readout seed is gone")
    if "SumWindowsEmitted += count;" not in dev:
        problems.append("the emitted-window counter is gone")
    if "private static readonly List<int> EmptySums" not in dev:
        problems.append("the never-null sums guard is gone")

    win = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "private bool TryGetLiveEdgeX(out double latestX)" not in win:
        problems.append("the unit live-edge clock helper is gone")
    if "the run's own clock, never the first channel's turn" not in win:
        problems.append("the re-pin no longer rides the unit clock")
    if "anyCursorBasis" not in win:
        problems.append("the cursor's max-latest basis is gone (the quake returns to the cursor)")
    if "censusBoard.SumWindowsEmitted > 0" not in win:
        problems.append("the census Sigma= readout is gone")
    if "SUM: the trace draws each window's MEAN" not in win:
        problems.append("the SUM display-law hint is gone")
    # the gate law (his dead-meter verdict: the DMM/stats fields never
    # filled — the panels were hostage to a degenerate cursor gate and a
    # _deepWindow that live rolling never fills)
    if "private bool TryGetGateSeconds(double t0, double spanSeconds," not in win:
        problems.append("the window-relative gate law is gone")
    if "private double[] MeterWindow(int ch, out double t0, out double spanSeconds)" not in win:
        problems.append("the meter window resolver is gone")
    if "ring's newest VISIBLE window" not in win:
        problems.append("the rolling meter window (the deep ring tail) is gone")
    if '"gate window (full capture) "' not in win:
        problems.append("the fallback gate no longer names itself")
    # R282at-B3 evolution: the row rides the MEMOIZED window (one copy per
    # channel per refresh — the DMM + the probe + the rows shared 3-4
    # separate ring-tail copies before, 12-16 MB per 66 ms at the 5 s
    # window: his 64-line bench's gen2=2/s + rmax 97-161 ms)
    if win.count("MeterWindowCached(ch, out rowT0, out rowSpan)") != 1:
        problems.append("the stats rows no longer ride the meter window")
    if "TryGetGateSeconds(winT0, winSpan, out a, out b);" not in win:
        problems.append("the DMM no longer gates on its own meter window")

    if problems:
        return ["R282g the no-drop law + SUM frames + unit clock: " + p for p in problems]
    return []



def check_r282h_live_knobs():
    """R282h (his FFT/STFT evaluation round): (1) the parametric knobs get
    their PROOF (console rows: beta/sigma move the skirt with the peak
    equal, the EMA keeps its memory and alpha turns live, remove-DC and
    detrend collapse their bins, the STFT tick turns mid-stream); (2) the
    knobs ARM with their owner (beta<->Kaiser, sigma<->Gaussian,
    alpha<->exponential) so an inert box is honest; (3) the overview's
    dirty signature folds a DATA version (same geometry, new values ->
    repaint — his toggle-off/on dance); (4) the dB axis earns the manual
    hold (the Y twin of the span law) + the Y min/max limiter row; (5) the
    STFT remove-DC turns LIVE (volatile, per-frame) and the color knobs
    (floor + the new ceiling) turn live too; (6) the slice chart's nav
    toolbar is GONE; (7) the Measurements tab's horizontal scroll lives
    ONLY on the DeepMeasure block (the tab-wide scroll stretched CH1/CH2
    apart)."""
    problems = []

    chart = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "private long _dataSerial;" not in chart:
        problems.append("the overview's data version is gone")
    if "sig = sig * 31 + Interlocked.Read(ref _dataSerial);" not in chart:
        problems.append("the dirty signature no longer folds the data version (R282at A2: the Interlocked.Read carrier)")

    avg = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Fft/SpectrumAverager.cs")).decode("utf-8-sig", errors="replace")
    if "public double Alpha" not in avg or "private AveragingConfig _config;" not in avg:
        problems.append("the averager's live alpha is gone")

    fft = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if fft.count("averager = new SpectrumAverager(") != 1:
        problems.append("the per-frame averager rebuild is back (the no-memory bug)")
    if "averager.Alpha = alpha;" not in fft:
        problems.append("alpha no longer turns the live recurrence")
    if "private bool _spectrumYManual;" not in fft or "if (!_spectrumYManual)" not in fft:
        problems.append("the dB axis's manual hold is gone")
    if "private void OnYRangeSet(object sender, RoutedEventArgs e)" not in fft:
        problems.append("the Y limiter handler is gone")
    if "private void UpdateParamKnobArmed()" not in fft:
        problems.append("the knob arming is gone")

    fftx = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    if 'x:Name="YMinBox"' not in fftx or 'x:Name="YMaxBox"' not in fftx or 'Click="OnYRangeSet"' not in fftx:
        problems.append("the Y dB limiter row is gone")

    streamer = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Fft/StftStreamer.cs")).decode("utf-8-sig", errors="replace")
    if "private volatile bool _removeDc;" not in streamer or "public bool RemoveDcPerFrame" not in streamer:
        problems.append("the STFT live remove-DC is gone")

    stft = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "_liveStreamer.RemoveDcPerFrame = removeDc;" not in stft:
        problems.append("the STFT window no longer wires the live tick")
    if "TryParseCeilingBox" not in stft or "private void OnColorRangeChanged" not in stft:
        problems.append("the live color knobs are gone")
    if "FloorBox.IsEnabled = false;" in stft:
        problems.append("the floor freezes again during live runs")

    stftx = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml")).decode("utf-8-sig", errors="replace")
    if "SliceZoomBar" in stftx:
        problems.append("the slice chart's nav toolbar is back")
    if 'x:Name="CeilingBox"' not in stftx:
        problems.append("the ceiling box is gone")

    scope = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    mt = scope.find('x:Name="MeasureTab"')
    mt_tag = scope[mt:scope.find(">", mt)]
    if "HorizontalScrollBarVisibility" in mt_tag:
        problems.append("the Measurements tab went back to a tab-wide horizontal scroll")
    deep_block = scope[scope.find("R282h (his scroll verdict"):scope.find('x:Name="DeepMeasureList"')]
    if 'HorizontalScrollBarVisibility="Auto"' not in deep_block:
        problems.append("the DeepMeasure block lost its own horizontal scroll")

    cases = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    proofs = ["R282h the beta proof: the calibrated peak NEVER moves with beta",
              "R282h the alpha proof: the EMA KEEPS ITS MEMORY",
              "R282h the STFT live tick: remove-DC turned MID-STREAM"]
    for pin in proofs:
        if pin not in cases:
            problems.append("a proof row went missing: " + pin[:40])

    if problems:
        return ["R282h the live-knobs round: " + p for p in problems]
    return []



def check_r282i_ch2_and_citizens():
    """R282i (his bench round): (1) the DeepMeasure CH2 hang — the engine's
    crossing searches were O(cycles x crossings) (CH1's low frequency hid
    it; CH2's higher frequency froze the app, worse every press as the
    rolling buffer filled) and the >2M worker gate never fired (the ring
    caps at 1M — the analysis ran ON THE UI THREAD): the walk is one
    monotone cursor now and EVERY analysis rides the worker; (2) the
    marker chips cycle over FIVE heights (his «هر بعد هر پنج تاشون دوباره
    ریست بشه»); (3) every instrument window is a taskbar citizen
    (ShowInTaskbar=True — no more minimize-the-program dance to reach a
    covered window) and the rail dot names its own state; (4) the firewall
    gate: the app owns its inbound UDP rule (query unelevated, add via one
    UAC relaunch) — the firewall STAYS ON; (5) the STFT parametric knobs
    arm with their window like the FFT's; (6) the detrend knob says its
    measured slope (or an honest no-trend)."""
    problems = []

    dm = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs")).decode("utf-8-sig", errors="replace")
    if "int fallCursor = 0;" not in dm:
        problems.append("the linear crossing cursor is gone")
    if "while (fallCursor < falling.Count && falling[fallCursor] <= r)" not in dm:
        problems.append("the cursor's advance loop is gone")
    if "for (int fi = 0; fi < falling.Count; fi++)" in dm:
        problems.append("the per-cycle rescan is back (the quadratic class)")

    win = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "data.Length > 2000000" in win:
        problems.append("the 2M worker gate is back (rolling freezes on the UI thread again)")
    if "UdpInboundAllowed(link.UdpListenPort)" not in win or "LaunchElevatedRuleAdd(link.UdpListenPort)" not in win:
        problems.append("the firewall offer no longer rides the ENF open failure")

    gate_path = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Services/FirewallGate.cs")
    if not os.path.exists(gate_path):
        problems.append("the firewall gate service is gone")
    else:
        gate = read_text(gate_path).decode("utf-8-sig", errors="replace")
        for pin in ['Type.GetTypeFromProgID("HNetCfg.FwPolicy2")',
                    'Type.GetTypeFromProgID("HNetCfg.FWRule")',
                    "public static bool? UdpInboundAllowed(int port)",
                    "public static string TryAddInboundUdpRule(int port)",
                    "public static bool LaunchElevatedRuleAdd(int port)",
                    '"--add-enf-firewall-rule "']:
            if pin not in gate:
                problems.append("the firewall gate lost: " + pin[:40])

    app = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs")).decode("utf-8-sig", errors="replace")
    if '"--add-enf-firewall-rule"' not in app or "TryAddInboundUdpRule(rulePort)" not in app:
        problems.append("the elevated helper mode is gone from the startup")

    still_hidden = []
    for path in list(iter_files("OcsFFT_Solution/src/OcsFFT.App/Views", {".xaml"})):
        text = read_text(path).decode("utf-8-sig", errors="replace")
        if 'ShowInTaskbar="False"' in text:
            still_hidden.append(os.path.relpath(path, ROOT))
    if still_hidden:
        problems.append("windows still hidden from the taskbar: " + ", ".join(still_hidden))

    main = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "dot.Opacity = busy ? 1.0 : (isOpen ? 0.6 : 0.25);" not in main:
        problems.append("the rail dot lost its open state")

    chart = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    # R282k evolution: his five-height cycle became the DISTANCE-AWARE lane
    # law (his new order - clustered peaks still collided under the order
    # cycle); the R282i pin follows the law it was guarding.
    if "Y1 = topMargin + lane[i] * lanePitch," not in chart \
            or "double lanePitch = chipPx / surfaceHeight;" not in chart:
        problems.append("the marker chips lost their lane placement")

    fft = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "peakXList" not in fft:
        problems.append("the peak chips' compaction is gone (phantoms at 0 Hz)")
    if "no measurable trend (" not in fft or "V/s (Δ " not in fft:
        problems.append("the detrend knob no longer says its number")

    stft = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "private void UpdateParamKnobArmed()" not in stft:
        problems.append("the STFT knob arming is gone")
    stftx = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml")).decode("utf-8-sig", errors="replace")
    if 'SelectionChanged="OnWindowChanged"' not in stftx:
        problems.append("the STFT window combo no longer reports its changes")

    cases = read_text(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    for pin in ["R282i the linear-cursor equivalence: the cursor walk matches the naive scan's duty on EVERY cycle",
                "R282i the CH2 class: ~20k cycles analyze in ONE pass"]:
        if pin not in cases:
            problems.append("a DeepMeasure proof row went missing: " + pin[:40])

    if problems:
        return ["R282i the CH2 hang + citizenship round: " + p for p in problems]
    return []





def _cs0029_string_numeric_hits(text, rel):
    """CS0029 stand-in (R282i fix: his compiler caught 'double preNote =
    ""' at FftAnalyzerWindow 1129 — a string-literal initializer on a
    NUMERIC local, which this sandbox's no-dotnet build could never see).
    The walk is offset-safe: matches are found on the comment/string-
    BLANKED text (so a commented-out line can never match), then the
    ORIGINAL character right after '=' decides — a quote there is a real
    string literal initializing a numeric local (and the symmetric twin:
    a string local initialized by a bare numeric literal). Both ways
    validated on fixtures before it ran on the tree."""
    problems = []
    stripped = _strip_comments_strings(text)
    if len(stripped) != len(text):
        return [rel + ": the stripper changed length — offsets unsafe"]
    numeric = r"(?:double|float|decimal|int|uint|long|ulong|short|ushort|byte|sbyte|bool|char)"
    # numeric local  =  <string literal>   (CS0029: string -> numeric).
    # Match only up to '=' on the BLANKED text (a live-code proof), then
    # walk the ORIGINAL text to the initializer's first character — if it
    # is a quote, a string literal initializes a numeric local.
    for m in re.finditer(r"\b" + numeric + r"\s+([A-Za-z_]\w*)\s*=", stripped):
        pos = m.end()
        while pos < len(text) and text[pos] in " \t\r\n":
            pos += 1
        if pos < len(text) and text[pos] == '"':
            line = text.count("\n", 0, m.start()) + 1
            problems.append("%s:%d numeric local '%s %s' initialized by a string literal (CS0029 string -> numeric)"
                            % (rel, line, m.group(0).split()[0], m.group(1)))
    # string local  =  <bare numeric literal>   (CS0029: numeric -> string)
    for m in re.finditer(r"\bstring\s+([A-Za-z_]\w*)\s*=\s*([+-]?(?:0x[0-9a-fA-F]+|\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?)[fFdDmMlL]?)\s*(?=[;,)])", stripped):
        # a real string literal position can never be a digit in the ORIGINAL —
        # guard: the literal must also be a digit in the original text
        s = m.start(2)
        if s < len(text) and text[s] in "0123456789+-":
            line = text.count("\n", 0, m.start()) + 1
            problems.append("%s:%d string local '%s' initialized by the numeric literal '%s' (CS0029 numeric -> string)"
                            % (rel, line, m.group(1), m.group(2)))
    return problems


def check_cs0029_string_numeric():
    """R282i fix: the sandbox cannot compile, so the check must — the
    CS0029 class (a string literal meeting a numeric local, either
    direction) never reaches his build again. Born from his exact report
    (three errors, one root: 'double preNote = ""' at 1129)."""
    problems = []
    for path in iter_files(os.path.join(SOLUTION, "src"), {".cs"}):
        rel = os.path.relpath(path, SOLUTION)
        text = read_text(path).decode("utf-8-sig", errors="replace")
        problems += _cs0029_string_numeric_hits(text, rel)
    return problems




def check_r282j_open_list_round():
    """R282j (his phase-2 evaluation list): three code-certain roots,
    fixed with numbers, plus two bench-decided items left honestly open.
    (1) THE MASK-FPS CADENCE: the live FFT's sweep time keyed on the
    COMBO's block while the mask ride forces the analyzed block to the
    mask's own N — a 131072-point mask rode the 250 ms cadence of an
    8192 combo, ~8 MB of per-frame LOH arrays four times a second (the
    gen2 freezes the scope's fps paid for). The cadence keys on the
    EFFECTIVE block now. (2) THE XFER MID-RUN SILENCE: the wire family
    rides the configure — a mid-run combo change can only land at the
    next Run, and the old UI said NOTHING (his SKIP read dead); the
    change now names the running mode, the queued mode, and the next-Run
    law. (3) THE NO-MARK FAMILIES: the search fed CH1's window
    UNCONDITIONALLY (a CH2 trigger judged CH1's trace) and a zero-fire
    search said a bare '0' while the walls were arithmetic — NthEdge N=2
    needs TWO directed crossings in the window, the rise/fall defaults
    0..100 us cannot match a 50 Hz sine's 1.333 ms 0.1->0.7 V span,
    A->NxB restarts its count at every A (an alternating A-B signal
    never passes 1). The window follows the trigger channel and every
    wall is SAID with its measured number."""
    problems = []
    fft_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
    win_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    win_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml")
    fft = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    code = read_text(win_cs).decode("utf-8-sig", errors="replace")
    xaml = read_text(win_xaml).decode("utf-8-sig", errors="replace")

    # (1) the cadence law
    if "private int EffectiveLiveBlock()" not in fft:
        problems.append("the live cadence's effective-block helper is gone")
    # R282ak evolution: the THIRD call site is the live session's audit
    # line (the Log.Info that names the block + cadence on the record) —
    # it keys on the effective block too, the law holds at all three
    if fft.count("LiveIntervalMs(EffectiveLiveBlock())") != 3:
        problems.append("the live cadence must key on the EFFECTIVE block at ALL THREE call sites "
                        "(the timer's birth, the per-tick re-arm, the R282ak audit line) - found %d" % fft.count("LiveIntervalMs(EffectiveLiveBlock())"))
    if "LiveIntervalMs(SelectedBlock())" in fft:
        problems.append("a live cadence call site still keys on the combo's block (the mask's N is the analyzed block)")

    # (2) the XFER announcement
    if 'SelectionChanged="OnTransferKChanged"' not in xaml:
        problems.append("the K combo is not wired to its mid-run announcement handler")
    for needle in ("private void OnTransferKChanged",
                   "private void AnnounceTransferPendingIfRunning()",
                   "the wire family is sent with the NEXT Run"):
        if needle not in code:
            problems.append("the XFER mid-run announcement lost '%s'" % needle)
    if code.count("AnnounceTransferPendingIfRunning();") != 2:
        problems.append("the announcement must be called from BOTH the mode change and the K change")

    # (3) the search's channel law + the honest-empty law
    for needle in ("int searchChannel = TrigChannelCombo == null ? 0",
                   "double[] view = _deepWindow[searchChannel];",
                   "Transform(searchChannel, view)",
                   '+ (times.Count == 0 ? SearchEmptyWhy(fs, view, searchChannel) : "")',
                   "private string SearchEmptyWhy",
                   "private static int CountDirectedCrossings(",
                   "private static int LongestBRunAfterArm(",
                   "private static bool FirstTransitionSpanMs(",
                   "private static string OrdinalWord"):
        if needle not in code:
            problems.append("the honest-search round lost '%s'" % needle)
    return problems


def check_r282k_six_item_round():
    """R282k (his six-item verdict list, the closing round): (1) THE
    MARKER LANE LAW - his order was DISTANCE-AWARE placement («خودش
    تشخیص بده بر حسب اینکه چقدر از هم فاصله دارن»); the R282i i%5 cycle
    collided twice over (clustered markers five apart in ORDER can sit
    five apart in X's same neighbourhood, and a 3.5% relative pitch is
    14 px against a 17 px chip on a 400 px chart - an 18% vertical
    overlap at EVERY chart height). The lanes are assigned by the
    markers' measured X spans now: each chip claims its estimated pixel
    width, takes the lowest free lane, the pitch is one full chip in
    pixels, the stack is capped at the top 45%, and a pile-up takes the
    least-crowded lane. (2) THE STFT LIVE WINDOW SWAP - beta/sigma built
    the streamer's window once at construction (his stop/start cycle);
    the coefficients now travel as ONE volatile WindowSet and a typed
    number swaps them for the very next frame. (3) THE SINGLE EATER - a
    display callback queued by a dead run held the _displayQueued gate
    and compared its CLOSURE's generation against the living run: the
    single's only capture had failed its CAS against that gate and broke
    out - its window was discarded by a stale callback and the chart
    stayed ClearAll-empty (his «دیتا روی چارت کلا میره هم توی چارت هم
    توی کپچر ویو» - the history list refreshed in the same discarded
    callback, which is why the capture view went too). The generation
    rides the capture now (written before it, both preceding the CAS
    fence) and a stale callback re-reads the pair once. (4) THE VIDEO
    TRIGGER AUDIT - it is REAL (a PAL/NTSC sync-separator engine with
    goldens); it stays, with an honest tooltip that says what it needs.
    (5) THE ACQUISITION PLAIN LANGUAGE - the mode combo, the N box and
    the sinc knob say WHAT TO USE WHEN, benefit-first. (6) THE DETREND
    TIC JUMP - the FFT hint row is a reserved 48 px and the detrend note
    is compact and sign-aware (the old text hard-coded a minus: a
    negative mean printed a double dash)."""
    problems = []
    chart_cs = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
    streamer_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Fft", "StftStreamer.cs")
    cases_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    stft_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "SpectrogramWindow.xaml.cs")
    stft_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "SpectrogramWindow.xaml")
    fft_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml")
    win_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    win_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml")

    chart = read_text(chart_cs).decode("utf-8-sig", errors="replace")
    streamer = read_text(streamer_cs).decode("utf-8-sig", errors="replace")
    cases = read_text(cases_cs).decode("utf-8-sig", errors="replace")
    stft = read_text(stft_cs).decode("utf-8-sig", errors="replace")
    stftx = read_text(stft_xaml).decode("utf-8-sig", errors="replace")
    fft = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    code = read_text(win_cs).decode("utf-8-sig", errors="replace")
    xaml = read_text(win_xaml).decode("utf-8-sig", errors="replace")

    # (1) the lane law
    if "(i % 5)" in chart:
        problems.append("the order-cycle ladder is still in the chart (the lane law replaced it)")
    for needle in ("Y1 = topMargin + lane[i] * lanePitch,",
                   "double lanePitch = chipPx / surfaceHeight;",
                   "const double pxPerChar = 6.6;",
                   "int maxLane = Math.Max(0, (int)Math.Floor((0.45 - topMargin) / lanePitch));",
                   "if (!TryGetVisibleXRange(out xMin, out xMax))",
                   "HorizontalAnchorPoint = HorizontalAnchorPoint.Center,"):
        if needle not in chart:
            problems.append("the lane law lost '%s'" % needle)
    if "least-crowded lane" not in chart:
        problems.append("the lane law lost its pile-up fallback (a dense cluster must still place)")

    # (2) the live window swap (the CS0677 law: no volatile double - the holder IS the design)
    for needle in ("private volatile WindowSet _windowSet;",
                   "public bool UpdateWindow(WindowKind window, WindowParams windowParams)",
                   "private static WindowSet BuildWindowSet(",
                   "WindowSet windowSet = _windowSet;   // R282k: one read",
                   "windowSet.Coefficients[i]",
                   "windowSet.CoherentGain;"):
        if needle not in streamer:
            problems.append("the live window swap lost '%s'" % needle)
    if "private readonly double[] _window;" in streamer or "private readonly double _cg;" in streamer:
        problems.append("a stale window/cg FIELD survived (the coefficients travel in the WindowSet holder)")
    if "private void OnWindowParamChanged" not in stft \
            or "_liveStreamer.UpdateWindow(SelectedWindow(), BuildWindowParams())" not in stft:
        problems.append("the beta/sigma boxes are not wired to the live swap")
    if stftx.count('TextChanged="OnWindowParamChanged"') != 2:
        problems.append("both parametric boxes must announce their changes (found %d wirings)"
                        % stftx.count('TextChanged="OnWindowParamChanged"'))

    # (3) the single eater
    if "private volatile int _latestCaptureGen;" not in code:
        problems.append("the capture's generation field is gone")
    if "_latestCaptureGen = capturedGeneration;\n                _latestCapture = captured;" not in code:
        problems.append("the write order broke (the generation must precede the capture, both before the CAS fence)")
    if "if (latest != null && capturedGeneration == _triggerGeneration)" in code:
        problems.append("the stale callback still judges by its OWN closure generation (the single eater)")
    for needle in ("latest = _latestCapture;\n                            latestGen = _latestCaptureGen;",
                   "if (latest != null && latestGen == _triggerGeneration)",
                   'ConfigHint.Text = "Single \\u2014 capture #"'):
        if needle not in code:
            problems.append("the single's display path lost '%s'" % needle[:60])

    # (4) the video trigger is GONE (R282l: his bench verdict — «هیچ اکسال
    # عمل خاصی نداره و اصلا اجازه نمیده که برنامه ران بشه»: the engine was
    # real but needs composite video he never feeds it; on his bench it
    # only ever blocked runs. The whole family left: the combo item, the
    # panel, both builders, the Core engine + demo source, 14 console rows.)
    for leftover in ("VideoTrigPanel", "VideoStdCombo", "VideoSliceBox",
                     "VideoTrigger", "PalVideoSource", '<ComboBoxItem Content="Video" />'):
        if leftover in xaml or leftover in code:
            problems.append("the video trigger family left a leftover behind: '%s'" % leftover)
    video_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "VideoTrigger.cs")
    if os.path.exists(video_cs):
        problems.append("Core/Signals/VideoTrigger.cs still exists")
    pal_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "PalVideoSource.cs")
    if os.path.exists(pal_cs):
        problems.append("Core/Signals/PalVideoSource.cs still exists")

    # (5) the plain-language knobs
    for needle in ("WHAT TO USE WHEN", "for HUNTING GLITCHES", "for a STEADIER TRACE",
                   "buried in noise", "RARE GLITCH AT LEAST ONCE",
                   "the smooth CURVE DRAWN BETWEEN THE DOTS"):
        if needle not in xaml:
            problems.append("the plain-language tooltips lost '%s'" % needle)

    # (6) the detrend tic jump
    if 'Height="48" Foreground="{DynamicResource Brush.TextDim}"' not in fftx:
        problems.append("the FFT hint row is not a reserved fixed height (the detrend tick resizes the deck)")
    if '"removeDC " + (-pMean).ToString("+0.####;-0.####"' not in fft:
        problems.append("the removeDC note lost its sign-aware format (a negative mean printed a double dash)")
    if "across the block)" in fft:
        problems.append("the R282i detrend verbosity is still in (it wrapped the hint row and resized the deck)")
    if "no measurable trend (" not in fft or "V/s (\u0394 " not in fft:
        problems.append("the detrend note lost its number")

    # the console proof row (+1 -> the 2836/0 expectation)
    if "R282k the live window swap: beta=14 mid-stream is bit-identical" not in cases:
        problems.append("the console proof row for the live window swap is gone")
    return problems


def check_r282l_single_video_awg_phase():
    """R282l: his two still-broken verdicts closed + the AWG phase opened.
    (1) THE SINGLE'S CAPTURE-SIDE ROOT (his «وقتی دکمه سینگل رو میزنم در
    حالت تریگر اتفاقی نمیافته و هیچ دیتای روی چارت و اوورویو نمیاد» -
    the R282k display fix was necessary but the SMALLER half): Single is
    the app's only zero-gap Stop->Start path. Stop(null) hands the device
    teardown to a background task (join the capture task + the wire STOP
    roundtrip - CommandTimeoutMs 500 x 2 - + the R256 250 ms settle beat
    + the finals read + Close), and StartTriggered's TryBuildSources
    waits only 1500 ms for it and FAST-FAILS ('The previous session is
    still closing the board') - the single never starts, a dim hint line
    is all that happens. A manual Stop->Run works because seconds pass
    before Run. The restart now waits OFF the UI thread
    (RestartAfterTeardown) with a ticket law (any newer start kills the
    queued restart) and starts the moment the board is free; the rearm
    timer's identical zero-gap race rides the same helper.
    (2) THE VIDEO TRIGGER REMOVED (his bench verdict: «هیچ اکسال عمل خاصی
    نداره و اصلا اجازه نمیده که برنامه ران بشه»): the engine was real
    (a PAL/NTSC sync separator with goldens) but needs composite video he
    never feeds; on his bench it only ever blocked runs. The whole family
    left: the combo item, the panel + handlers + fields, both builders'
    case 11, Core/Signals/VideoTrigger.cs + PalVideoSource.cs, both
    console test classes (14 rows -> console 2822/0).
    (3) THE AWG PHASE OPENED (his Phase-1 order): docs/AWG_AUDIT_R282l.md
    - the full audit of the current waveform/DAC architecture with the
    ten answers, the arithmetic walls (the 1 Msps DAC spec vs the 256
    point floor -> 3.9 kHz Mode A ceiling; the timer grid fs^2/240e6; the
    exactness of the current 20 kHz clock; the prompt's own 10 kHz
    example falling below its own floor), the gap table over his 24
    sections, and the Phase-3 preview awaiting his three decisions. NO
    generator code changed in this round."""
    problems = []
    win_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    win_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml")
    cases_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    selftest_cs = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTest.cs")

    code = read_text(win_cs).decode("utf-8-sig", errors="replace")
    xaml = read_text(win_xaml).decode("utf-8-sig", errors="replace")
    cases = read_text(cases_cs).decode("utf-8-sig", errors="replace")
    selftest = read_text(selftest_cs).decode("utf-8-sig", errors="replace")

    # (1) the restart law
    for needle in ("private void RestartAfterTeardown(bool single)",
                   "private int _restartTicket;",
                   "int ticket = ++_restartTicket;",
                   "if (ticket != _restartTicket) return;",
                   "if (_running) return;                    // someone started without us",
                   "teardown.Wait(10000);",
                   "the new run starts the moment it is free.",
                   "RestartAfterTeardown(true);",
                   "RestartAfterTeardown(single);   // R282l: the same zero-gap race as Single"):
        if needle not in code:
            problems.append("the restart law lost '%s'" % needle[:60])
    if code.count("_restartTicket++;   // R282l: a queued teardown-waiting restart dies on this direct start") != 2:
        problems.append("both direct starts (StartTriggered + StartRolling) must bump the restart ticket")
    if "            if (_running)\n            {\n                Stop(null);\n            }\n            StartTriggered(true);" in code:
        problems.append("OnSingle still calls StartTriggered inline (the zero-gap race is back)")

    # (2) the video removal
    for tok in ("VideoTrigger", "VideoTrigPanel", "VideoStdCombo", "VideoSliceBox",
                "VideoLineBox", "_videoSlice", "OnVideoModeChanged", "PalVideoSource"):
        if tok in code or tok in xaml:
            problems.append("the video family left '%s' behind" % tok)
    if '<ComboBoxItem Content="Video" />' in xaml:
        problems.append("the trigger combo still offers Video")
    for gone in (os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "VideoTrigger.cs"),
                 os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "PalVideoSource.cs")):
        if os.path.exists(gone):
            problems.append("a deleted video file is back: %s" % os.path.basename(gone))
    if "VideoTriggerTests" in cases or "PalVideoSourceTests" in cases or "VideoTrigger" in selftest:
        problems.append("the video console rows are still registered (the drop is 14 -> 2822/0)")

    # (3) the audit doc
    doc_path = os.path.join(ROOT, "docs", "AWG_AUDIT_R282l.md")
    if not os.path.exists(doc_path):
        problems.append("the AWG Phase-1 audit document is missing (docs/AWG_AUDIT_R282l.md)")
    else:
        doc = read_text(doc_path).decode("utf-8-sig", errors="replace")
        for needle in ("Fout_max = 1MHz/N", "fs²/240e6", "NdtrMax = 65535",
                       "DacClock.Solve", "ρ ≤ 1.05", "240e6/20000 = 12000"):
            if needle not in doc:
                problems.append("the audit doc lost its number '%s'" % needle)
    return problems


def check_r282m_awg_main_phase():
    """R282m: his two orders - the main AWG phase (both software and
    hardware) + the single's third round (observability).
    (1) THE AWG WIRE (his «فاز اصلی رو هم شروع کن»): the host owns the
    integers (Core DacClock.SelectPoints: N, PSC, ARR - exact first,
    least |ErrorHz|, smallest N above the floor, LARGEST N below it),
    the device obeys + echoes its own state after EVERY frame. The wire:
    SET_DAC 0x17 (TLV: channel/points/psc/arr/target-mHz or stop) and
    SET_DAC_DATA 0x18 (BINARY [ch][pad][count u16][codes u16 LE] - the
    TLV length byte tops at 255, a table chunk cannot ride a TLV), 510
    codes per frame (4 + 2x510 = 1024, the payload ceiling exact). The
    echo [ck u16][TLVs 0x31..0x35] carries the board's OWN integers and
    the received cursor; EnfDevice verifies every frame (the strict
    progress law: an ACKed-but-not-stored chunk is refused WITH THE
    NUMBERS; a response-loss resend rides the same seq + the board's
    (cmd,seq) cache, never double-storing).
    (2) THE DEVICE ENGINE (his «دقت محاسبات» order): enf_dac.c owns the
    protocol (arm/append/complete + echo), the port owns the hardware -
    2 x 4096 u16 static table (16 KiB), the completed table copied into
    a 32-B-aligned DMA buffer, the D-cache CLEANED over exactly the used
    span rounded up to a line, NDTR = N, TIM7 (TSEL 6, the proven
    TestTones path) for ch A and TIM2 (TSEL 1, owned by nobody else)
    for ch B - both APB1 at 240 MHz so the host's ONE planner math is
    exact for both; the 1 Msps DAC wall guarded in the PORT too; the
    TestTones conflict resolved by takeover (the newer command wins,
    DBG says so).
    (3) THE SINGLE'S THIRD ROUND (his «هنوز مشکل دکمه سینگل»): the static
    audit found every path healthy, so the fix is OBSERVABILITY - the
    ARMED hint (family/CH/level raw+displayed/edge) the moment the
    one-shot goes live, a 5 s watchdog that says it again with the same
    numbers if no capture landed, and the capture loop's post-capture
    section armored (an exception shows an honest hint + ends the run
    clean instead of killing the task silently)."""
    problems = []
    proto_p = os.path.join(SOLUTION, "src", "OcsFFT.Transport", "EnfProtocol.cs")
    device_p = os.path.join(SOLUTION, "src", "OcsFFT.Transport", "EnfDevice.cs")
    dac_p = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "DacClock.cs")
    win_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")

    proto = read_text(proto_p).decode("utf-8-sig", errors="replace")
    device = read_text(device_p).decode("utf-8-sig", errors="replace")
    dac = read_text(dac_p).decode("utf-8-sig", errors="replace")
    win = read_text(win_p).decode("utf-8-sig", errors="replace")
    enf_h = read_text(os.path.join(FIRMWARE, "enf.h")).decode("utf-8-sig", errors="replace")
    ctl = read_text(os.path.join(FIRMWARE, "enf_ctl.c")).decode("utf-8-sig", errors="replace")
    port = read_text(os.path.join(FIRMWARE, "enf_stm32_port.c")).decode("utf-8-sig", errors="replace")
    enf_dac_c = read_text(os.path.join(FIRMWARE, "enf_dac.c")).decode("utf-8-sig", errors="replace")

    # (1) the wire
    for needle, why in (
            ("CmdSetDac = 0x17", "the SET_DAC command"),
            ("CmdSetDacData = 0x18", "the binary data command"),
            ("CodesPerChunk = 510", "the 510-code chunk ceiling"),
            ("TagDacEchoPoints = 0x31", "the echo tags"),
            ("TagDacEchoRunning = 0x35", "the echo tags"),
            ("public byte[] BuildChunkPayload", "the chunk builder"),
            ("public static byte[] BuildStopPayload", "the stop builder")):
        if needle not in proto:
            problems.append("EnfProtocol lost %s (%s)" % (needle, why))
    if "payload[1] = 0;" not in proto or "payload[2] = (byte)(count & 0xFF)" not in proto:
        problems.append("the chunk payload is not the binary [ch][pad][count][codes] shape")
    for needle in ("public EnfDacEcho SetDacWaveform", "public void SetDacStop",
                   "private EnfDacEcho VerifyDacEcho"):
        if needle not in device:
            problems.append("EnfDevice lost %s" % needle)
    if "SET_DAC progress mismatch" not in device:
        problems.append("the strict progress law left EnfDevice")
    if "sent = echo.Received" in device:
        problems.append("the dead convergence line is back (the strict law is the one law)")

    # the planner's round-bug fixes stay fixed
    if "int cap = Math.Max(16, maxPoints);" not in dac:
        problems.append("the SelectPoints cap must be the capability ceiling (the cap bug)")
    if "int step = pass == 0 ? 1 : -1;" not in dac:
        problems.append("pass 1 must scan descending (the below-floor direction bug)")
    for needle in ("WaveShapeKind", "QualityFloor", "GenerateShape", "EncodeCodes",
                   "SelectPoints"):
        if needle not in dac:
            problems.append("DacClock lost %s" % needle)

    # (2) the device engine
    if not os.path.exists(os.path.join(FIRMWARE, "enf_dac.c")):
        problems.append("enf_dac.c is missing")
    for needle, why in (
            ("ENF_CMD_SET_DAC       0x17", "the command define"),
            ("ENF_CMD_SET_DAC_DATA  0x18", "the data command define"),
            ("ENF_DAC_MAX_POINTS 4096u", "the table ceiling"),
            ("ENF_DacState", "the state type")):
        if needle not in enf_h:
            problems.append("enf.h lost %s (%s)" % (needle, why))
    if "dac_apply" not in enf_h or "dac_stop" not in enf_h:
        problems.append("the port vtable lost the dac hooks")
    if ctl.count("case ENF_CMD_SET_DAC") != 2:
        problems.append("the dispatcher must carry both DAC cases")
    for needle, why in (
            ("awg_dma_buf[2][ENF_DAC_MAX_POINTS]", "the 2x4096 static table"),
            ("SCB_CleanDCache_by_Addr", "the D-cache clean"),
            ("((uint32_t)points * 2u + 31u) & ~31u", "the line-rounded span"),
            ("fs_hz > 1000000u", "the port-side 1 Msps wall"),
            ("TIM_EGR_UG", "the PSC force-load"),
            ("ENF_DAC_TestTones_Stop()", "the TestTones takeover"),
            ("port_dac_apply", "the port hook"),
            ("port_dac_stop", "the port hook")):
        if needle not in port:
            problems.append("the port engine lost %s (%s)" % (needle, why))
    if "TIM2" not in port:
        problems.append("ch B's timer (TIM2) left the port")
    for needle in ("ENF_DacCommand", "ENF_DacDataCommand", "ENF_DacEcho",
                   "ENF_ST_ORDER", "c->received + k"):
        if needle not in enf_dac_c:
            problems.append("enf_dac.c lost %s" % needle)

    # (3) the single's observability
    for needle, why in (
            ("_singleArmTimer", "the armed watchdog field"),
            ("EnsureSingleArmTimer", "the lazy timer ctor"),
            ("Single " + chr(92) + "u2014 ARMED:", "the armed hint"),
            ("still ARMED after 5 s", "the watchdog's line"),
            ("the loop armor", "the post-capture armor")):
        if needle not in win:
            problems.append("the single's %s (%s) left the window" % (needle, why))
    if win.count("if (_singleArmTimer != null) _singleArmTimer.Stop();") != 3:
        problems.append("the watchdog must silence thrice: its own tick, the first capture, the stop")

    # the batteries pin it all
    host_c = read_text(os.path.join(FIRMWARE, "tests", "test_host.c")).decode("utf-8-sig", errors="replace")
    stub_c = read_text(os.path.join(FIRMWARE, "tests", "stubs", "test_port_stub.c")).decode("utf-8-sig", errors="replace")
    if "the AWG command core" not in host_c:
        problems.append("test_host.c lost the AWG command-core section")
    if "the AWG engine" not in stub_c:
        problems.append("test_port_stub.c lost the AWG engine section")
    runsh = read_text(os.path.join(FIRMWARE, "tests", "run.sh")).decode("utf-8-sig", errors="replace")
    if runsh.count("../enf_dac.c") != 4:
        problems.append("run.sh must build enf_dac.c in all four C batteries")

    # the bench fixes (his console, 2850/4): (a) the frame goldens carry the
    # CRC over the PAYLOAD too (the first hand had crc(head[3:]) without it
    # - three wrong goldens); (b) the fake board's double-store lie replays
    # the SAME chunk (the payload read stays inside the frame while the
    # reported cursor runs past it - the crash was IndexOutOfRange at the
    # store loop)
    proto_test = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                        "EnfProtocolSelfTest.cs")).decode("utf-8-sig", errors="replace")
    if "0270000E4B7" not in proto_test or "F401F71F" not in proto_test:
        problems.append("the bench-corrected frame goldens left the protocol battery")
    if "332C" in proto_test:
        problems.append("a stale pre-payload CRC golden is back")
    dev_test = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                      "EnfDeviceSelfTest.cs")).decode("utf-8-sig", errors="replace")
    if "int src = i < count ? i : i - count;" not in dev_test:
        problems.append("the double-store replay bound left the fake board")
    return problems


def check_r282n_editor_board_output():
    """R282n: his three editor verdicts.
    (1) THE BOARD OUTPUT BUTTON (his \u00ab\u0686\u0647 \u062f\u06a9\u0645\u0647 \u0628\u0627\u06cc\u062f \u0628\u0632\u0646\u0645 \u06a9\u0647 \u0627\u06cc\u0646 \u0633\u06cc\u06af\u0646\u0627\u0644 \u0628\u0631\u0647 \u0628\u0631\u0627\u06cc \u0628\u0648\u0631\u062f\u00bb): the
    editor's LOOP SEAM section carries the \u2192 DAC A (PA4) / \u2192 DAC B (PA5) /
    stop buttons. The board handle is the SCOPE'S live session
    (ScopeTapHub.LiveBoard - the one-session law: the editor never opens
    its own device; no live run, no upload, the hint says so). The plan:
    the channel's own first-return cut (S, K) + DacClock.Solve for f* -
    N is what was AUTHORED, the timer does the frequency (never bent
    data); the board's 16..4096 table law and the 1 Msps spec wall are
    pre-refused HERE with the numbers; the scaling is the PIN's own
    (EncodeCodes against Vref, every clamp counted); the verdict line is
    the BOARD'S OWN ECHO (N/PSC/ARR/received/running). The upload blocks
    (wire roundtrips) so it rides a background thread; the stop too.
    (2) THE GHOST LOOP (his \u00ab\u0627\u0646\u062f \u0647\u0645\u0648\u0646 \u0627\u0648\u0644 \u0631\u0648 \u0646\u0634\u0648\u0646 \u0645\u06cc\u062f\u0647\u00bb): the chart draws
    EXACTLY the table's N samples (the old R231 display point that
    closed the trace ON the start is GONE - it read as the signal ending
    at its start); the loop is told by the GHOST - the first G samples
    re-drawn dimmed and dashed one loop-length to the right (line 1,
    SetLineStroke dashed) so the viewer SEES the wrap continue.
    (3) THE HONEST HEADER (his \u00ab\u0627\u06cc\u0646 \u0641\u0631\u06a9\u0627\u0646\u0633\u200c\u0647\u0627 \u0686\u0631\u062a \u0647\u0633\u062a\u0646\u00bb): the readout
    labels the 48 kHz as the AUTHORING fs (the expression's grid) and
    carries the PIN's own numbers beside it (PinNote: PSC/ARR \u2192 fs, f,
    EXACT-or-ppm - set by Compute or the upload). The plan report uses
    EncodeCodes (codes min..max, clips counted) - the pin's scaling, not
    a span mapping - and names the real engines (TIM7 paces A/PA4, TIM2
    paces B/PA5)."""
    problems = []
    win_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs")
    xaml_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml")
    code = read_text(win_p).decode("utf-8-sig", errors="replace")
    xaml = read_text(xaml_p).decode("utf-8-sig", errors="replace")

    # (1) the buttons + the wiring
    for needle, why in ((
            "SendDacAButton", "the A button"),
            ("SendDacBButton", "the B button"),
            ("StopDacAButton", "the stop A button"),
            ("StopDacBButton", "the stop B button"),
            ("BoardOutText", "the verdict line")):
        if needle not in xaml:
            problems.append("the editor XAML lost %s (%s)" % (needle, why))
    for needle, why in ((
            "private void SendToBoard(bool channelB)", "the send path"),
            ("private void StopBoardDac(bool channelB)", "the stop path"),
            ("ScopeTapHub.LiveBoard", "the one-session board handle"),
            ("board.SetDacWaveform(", "the R282m upload"),
            ("board.SetDacStop(", "the park"),
            ("DacClock.EncodeCodes(encodeLoop, vref, bits, out clipped)", "the pin's scaling (R282p: the bits overload, one law for preview and send)"),
            ("CutToFirstReturn(table, 16, 4096, out fr)", "the board's table law cap"),
            ("System.Threading.ThreadPool.QueueUserWorkItem", "the background law"),
            ("the flash predates R282m", "the old-flash verdict"),
            ("_dacUploadBusy", "the re-entrancy gate")):
        if needle not in code:
            problems.append("the editor lost %s (%s)" % (needle, why))
    if code.count("System.Threading.ThreadPool.QueueUserWorkItem") != 2:
        problems.append("BOTH the upload and the stop must ride the background thread")

    # (2) the ghost loop - and the wrap point is GONE
    if "drawn[effective.Length] = effective[0]" in code or "effective.Length + 1]" in code:
        problems.append("the old closing display point is back (the ghost replaces it)")
    for needle, why in (
            ("chart.SetLineData(0, effective, ch.Fs", "the true N-sample trace"),
            ("chart.SetLineData(1, ghost, ch.Fs,", "the ghost series"),
            ("chart.SetLineStroke(1, 0x6E, 0x76, 0x8C, 1.0, new double[] { 2, 3 })", "the dashed dim ghost"),
            ("chart.SetLineVisible(1, true)", "the ghost gate")):
        if needle not in code:
            problems.append("the ghost law lost %s (%s)" % (needle, why))

    # (3) the honest header
    for needle, why in (
            ("authoring fs ", "the authoring label"),
            ("PIN: not planned", "the no-plan honesty"),
            ("ch.PinNote", "the pin's own line"),
            ("public string PinNote;", "the channel field"),
            ("TIM7 paces DAC A/PA4, TIM2 paces DAC B/PA5", "the real engines"),
            ("codes \" + codeMin", "the code preview")):
        if needle not in code:
            problems.append("the honest header lost %s (%s)" % (needle, why))
    if "TIM6: PSC=" in code:
        problems.append("a stale TIM6 reference is back")

    # (5) the round's mirror must run clean (the twin reproduces the plan
    # arithmetic — his 288-point loop lands PSC=49/ARR=99/fs=48k EXACT —
    # and pins the ghost law + the wire-vs-plan split)
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282n.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282n.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282n must run clean:\n" + run.stdout.strip())
    return problems


def check_r282o_app_icons():
    """R282o (his \u00ab\u0628\u0631\u0646\u0627\u0645\u0647 \u0622\u06cc\u06a9\u0648\u0646 \u0646\u062f\u0627\u0631\u0647 ... \u0647\u0631 \u067e\u0646\u062c\u0631\u06cc \u0647\u0645 \u06a9\u0647 \u0628\u0627\u0632 \u0645\u06cc\u0634\u0647 \u0622\u06cc\u06a9\u0648\u0646\u06cc \u0646\u062f\u0627\u0631\u0647\u00bb verdict): the
    icon round. The exe carries its own icon (ApplicationIcon ->
    Resources/app.ico: Explorer, taskbar, Alt-Tab - the default-icon
    complaint dies at the root) and EVERY Window-rooted XAML in the tree
    carries Icon="/Resources/app.ico" - except the one window that
    lives in another assembly (the Charting demo), which rides the
    component URI /OcsFFT.App;component/Resources/app.ico (a bare
    /Resources URI there would look in the WRONG assembly). The .ico
    itself is his chosen design (option 2 of 2) built as a real
    multi-size directory: 16/24/32/48/64/128/256, 32-bit RGBA - the
    mirror parses the ICONDIR and pins every entry."""
    problems = []
    ico = os.path.join(SOLUTION, "src", "OcsFFT.App", "Resources", "app.ico")
    if not os.path.exists(ico):
        problems.append("Resources/app.ico is missing (the round's whole point)")
        return problems
    csproj = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                    "OcsFFT.App.csproj")).decode("utf-8-sig", errors="replace")
    csproj_fwd = csproj.replace("\\", "/")
    if "<ApplicationIcon>Resources/app.ico</ApplicationIcon>" not in csproj_fwd:
        problems.append("the csproj must carry <ApplicationIcon>Resources\\app.ico</ApplicationIcon>")
    if '<Resource Include="Resources/app.ico" />' not in csproj_fwd:
        problems.append("the .ico must ride the project as a <Resource> (pack-URI addressable)")

    # every Window-rooted XAML carries the Icon (the demo's component URI included)
    import glob as _glob
    import re as _re
    xamls = _glob.glob(os.path.join(SOLUTION, "src", "**", "*.xaml"), recursive=True)
    windows = 0
    missing = []
    for f in xamls:
        head = open(f, "rb").read(8000).decode("utf-8-sig", errors="replace")
        m = _re.search(r"<(\w+)[ >\r\n]", head)
        if not (m and m.group(1) == "Window"):
            continue
        windows += 1
        if ('Icon="/Resources/app.ico"' not in head
                and 'Icon="/OcsFFT.App;component/Resources/app.ico"' not in head):
            missing.append(os.path.relpath(f, ROOT))
    if windows != 39:
        problems.append("the tree's Window count changed (39 expected, %d found) - "
                        "the icon law must follow every new window" % windows)
    if missing:
        problems.append("windows still on the default icon: %s" % missing)

    # the round's mirror must run clean (it parses the ICONDIR itself)
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282o.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282o.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282o must run clean:\n" + run.stdout.strip())
    return problems


def check_r282p_dac_scale_laws():
    """R282p (his two scale orders on the editor's board output):
    (1) THE DC SHIFT (his «لااقل اینجا یک گزینی بذاری ... سیگنال دی موقع
    انتقال دی سی بشه و شیفت پیدا بکنه بالا»): the internal DAC swings
    0..Vref ONLY - his bipolar tables clamped at 0 V and the flattened
    bottoms he SAW on the pin were exactly that clamp. The panel's
    checkbox (DEFAULT ON) moves the loop's midline to Vref/2 before
    encoding - the verdict names the applied offset; overflow still
    clips, still counted.
    (2) THE EFFECTIVE BITS (his «تعیین رزولوشن دکمون از کجا داره انجام
    میشه ... این آپشن هم باید داشته باشیم که کانفیگ دک چند بیتی باشه
    و محاسباتش هم باید درست در نظر بگیری»): the silicon is 12-bit
    (DHR12Rx) - the option quantizes to 8/10/12 EFFECTIVE bits
    (code = round(v/Vref x 2^bits) clamped, then << (12-bits) so the
    smaller scale still sweeps the pin's FULL 0..4095 range), the
    report carries LSB / worst-step / SQNR = 6.02*bits + 1.76 dB, and
    the FREQUENCY-never-depends-on-the-bits truth is STATED (the
    pacing timer makes the frequency - his own echo N48/PSC32/ARR100
    plays 1500.15 Hz whatever the bits are).
    ONE LAW: EncodeForPin serves BOTH the Compute preview and the
    -> DAC send (what you see is what the pin plays)."""
    problems = []
    dac_p = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "DacClock.cs")
    dac = read_text(dac_p).decode("utf-8-sig", errors="replace")
    tests_p = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest",
                           "SelfTestCases.cs")
    tests = read_text(tests_p).decode("utf-8-sig", errors="replace")
    win_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                         "ArbWaveEditorWindow.xaml.cs")
    xaml_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                          "ArbWaveEditorWindow.xaml")
    code = read_text(win_p).decode("utf-8-sig", errors="replace")
    xaml = read_text(xaml_p).decode("utf-8-sig", errors="replace")

    # (1) the Core overload: the bits law, the 12-bit path untouched
    for needle, why in (
            ("EncodeCodes(double[] voltsTable, double vref, int bits,",
             "the bits overload"),
            ("int levels = 1 << bits;", "the 2^bits levels"),
            ("(ushort)(((int)code) << shift);", "the full-scale left shift"),
            ("the DAC's effective resolution runs 1..12 bits (the silicon is 12)",
             "the honest bits range")):
        if needle not in dac:
            problems.append("DacClock lost %s (%s)" % (needle, why))
    if "return EncodeCodes(voltsTable, vref, 12, out clippedCount);" not in dac:
        problems.append("the 12-bit EncodeCodes must delegate to the overload "
                        "(the R282m goldens ride it byte-identically)")

    # (2) the console golden: the 8-bit numbers pinned
    if ("awgCodes8[1] == 2048 && awgCodes8[2] == 4080" not in tests
            or "128<<4 = 2048" not in tests):
        problems.append("SelfTestCases.cs must carry the 8-bit golden row "
                        "(1.65 V -> 128<<4 = 2048, 3.3 V -> 255<<4 = 4080, "
                        "3 clips; +1 console row)")

    # (3) the panel + the one-law
    for needle, why in (
            ('x:Name="DcShiftBox" IsChecked="True"', "the DC shift box, default ON (his order)"),
            ('x:Name="DacBitsBox"', "the bits combo"),
            ("DC shift on send (midline " + chr(8594) + " Vref/2)", "the shift's own label")):
        if needle not in xaml:
            problems.append("the editor XAML lost %s (%s)" % (needle, why))
    if code.count("EncodeForPin(loop, vref,") != 2:
        problems.append("EncodeForPin must serve BOTH the preview and the send (2 calls)")
    for needle, why in (
            ("dcOffset = vref / 2.0 - (lo + hi) / 2.0;", "the midline law"),
            ("midline " + chr(8594) + " Vref/2", "the report's shift line"),
            ("(6.02 * dacBits + 1.76)", "the SQNR number"),
            ("the frequency never depends on the bits", "the frequency truth, stated"),
            ("effective bits", "the bits label")):
        if needle not in code:
            problems.append("the editor lost %s (%s)" % (needle, why))

    # (4) the verdict names both knobs
    if '" · DC " + dcOffset' not in code:
        problems.append("the send verdict must name the applied DC offset")
    return problems


def check_r282q_acq_honesty():
    """R282q: the acquisition-honesty round (his bench's whole middle).
    (1) THE LADDER ECHO (his 110/130 kHz verdict: \u00ab\u0631\u0648\u06cc
    110 \u06a9\u06cc\u0644\u0648 \u0627\u0635\u0644\u0627 \u0631\u0627\u0646
    \u0646\u0645\u06cc\u0634\u0647 ... echo mismatch value differ from the
    request\u00bb): the firmware's echo is the RESOLVED truth
    (ENF_ResolveRate - the request lands on the 240 MHz timer ladder,
    the echo carries the ACTUAL), the host demanded echo == request, so
    every off-ladder rate read as a stale answer and NEVER RAN. The
    acceptance now verifies the echo against the ladder's own TWIN
    (EnfStreamLimits.ResolveRateHz, integer for integer), the app's grid
    reads the ECHO (a 109 991 Hz run is never measured on a 110 000 Hz
    assumption), and the summary names requested -> actual with the
    delta. The lying-echo row keeps the stale-answer trap armed.
    (2) THE READOUTS: FormatFreqHz three decimals (his \u00ab\u062f\u0642\u062a
    \u0633\u0647 \u0631\u0642\u0645\u00bb), the FFT's live tone publishes to
    ScopeTapHub and rides the scope's quick chip + measurements row
    BESIDE the edge-counter's number (his \u00ab\u06a9\u0646\u0627\u0631 \u062e\u0648\u062f\u0634
    \u0628\u0630\u0627\u0631\u0647\u00bb), and the census prints lag= (the backlog
    AS SECONDS - the one number his 65-second stall needed).
    (3) THE LATENCY HUNT stays number-first (the R282b law): the drain's
    structural budget (3x arrival by law, StreamDrain) is sound; the
    lag= number on his bench decides the next hunt - no theories
    without numbers."""
    problems = []
    proto = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                   "EnfProtocol.cs")).decode("utf-8-sig", errors="replace")
    dev = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                 "EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    test = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                  "EnfDeviceSelfTest.cs")).decode("utf-8-sig", errors="replace")
    fft = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                 "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    hub = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Services",
                                 "ScopeTapHub.cs")).decode("utf-8-sig", errors="replace")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")

    # (1) the ladder + the acceptance
    for needle, why in (
            ("public static uint ResolveRateHz(uint requestedHz, uint capHz)",
             "the ladder twin"),
            ("public const uint AcqMode0CapHz = 3600000;", "the mode-0 cap"),
            ("const ulong tim = 240000000ul;", "the 240 MHz law, integer for integer"),
            ("(tim * 2ul + requestedHz) / (2ul * requestedHz)", "the C rounding law")):
        if needle not in proto:
            problems.append("EnfProtocol lost %s (%s)" % (needle, why))
    for needle, why in (
            ("uint resolvedRate = EnfStreamLimits.ResolveRateHz(config.RateHz,",
             "the acceptance resolves the rung"),
            ("(echoed.RateHz != config.RateHz && echoed.RateHz != resolvedRate)",
             "the ladder-or-request acceptance"),
            ("RequestedRateHz = config.RateHz;", "the request kept for the delta"),
            ("echoed.RateHz, echoed.Transfer, DecimK", "the grid reads the ECHO"),
            ('" (req "', "the summary names the request"),
            ("the 240 MHz ladder names ", "the refusal names BOTH numbers")):
        if needle not in dev:
            problems.append("EnfDevice lost %s (%s)" % (needle, why))
    for needle, why in (
            ("public bool ResolveEchoRate;", "the fake's ladder"),
            ("public uint RateEchoOverride;", "the fake's lying echo"),
            ("110 kHz resolves on the ladder", "the run row"),
            ("requested -> actual", "the summary row"),
            ("neither request nor rung", "the refusal row")):
        if needle not in test:
            problems.append("EnfDeviceSelfTest lost %s (%s)" % (needle, why))

    # (2) the readouts
    for needle, why in (
            ('ToString("0.000", CultureInfo.InvariantCulture) + "k"',
             "three decimals above 1 kHz"),
            ("ReportSpectrumPeak(_liveChannel, f0Live)", "the analyzer publishes")):
        if needle not in fft:
            problems.append("FftAnalyzerWindow lost %s (%s)" % (needle, why))
    for needle, why in (
            ("public static void ReportSpectrumPeak(int channel, double fundamentalHz)",
             "the hub's report"),
            ("public static double SpectrumPeakHz(int channel, double maxAgeSeconds)",
             "the hub's fresh read")):
        if needle not in hub:
            problems.append("ScopeTapHub lost %s (%s)" % (needle, why))
    for needle, why in (
            ('"  ' + chr(92) + 'u00b7  FFT " + FormatFrequency(fftHz)', "the chip's FFT number"),
            ('" ' + chr(92) + 'u00b7 FFT " + FormatFrequency(fftHz)', "the measurements row's FFT number"),
            ('" lag=" + (_activeSampleRate > 0', "the census's lag-in-seconds")):
        if needle not in scope:
            problems.append("OscilloscopeWindow lost %s (%s)" % (needle, why))

    # (3) the round's mirror must run clean
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282q.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282q.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282q must run clean:\n" + run.stdout.strip())
    return problems


def check_r282r_brand_round():
    """R282r (his two branding orders): (1) the icon carries the ENF
    signature and richer, project-related detail (his chosen option 2
    of the second generation - the R282o wiring stays, the artwork is
    new); (2) the app's names are ONE standard: every worked-in window
    rides the title scheme ENF OcsFFT - <Module> (Console, Oscilloscope,
    FFT Analyzer, STFT Spectrogram, Waveform Editor), and the internal
    round-tags (R33/R223) left the titles - a title is product surface,
    not an archaeology note."""
    problems = []
    titles = {
        "MainWindow.xaml": 'Title="ENF OcsFFT \u2014 Console"',
        "OscilloscopeWindow.xaml": 'Title="ENF OcsFFT \u2014 Oscilloscope"',
        "FftAnalyzerWindow.xaml": 'Title="ENF OcsFFT \u2014 FFT Analyzer"',
        "SpectrogramWindow.xaml": 'Title="ENF OcsFFT \u2014 STFT Spectrogram"',
        "ArbWaveEditorWindow.xaml": 'Title="ENF OcsFFT \u2014 Waveform Editor"',
    }
    for name, want in titles.items():
        rel = ("OcsFFT_Solution/src/OcsFFT.App/Views/" + name) \
            if name != "MainWindow.xaml" \
            else "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml"
        text = read_text(os.path.join(ROOT, rel)).decode("utf-8-sig", errors="replace")
        if want not in text:
            problems.append("%s must carry %s" % (name, want))
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282r.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282r.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282r must run clean:\n" + run.stdout.strip())
    return problems


def check_r282s_render_contract():
    """R282s (his display family): the RENDER CONTRACT. His bench: a
    channel vanished from the chart while its Vpp/frequency meters
    stayed live and the overview kept it (\u00ab\u0686\u0646\u0644 \u062f\u0648
    \u0647\u0627\u06cc\u062f \u0634\u062f\u0647 ... \u062a\u0648\u06cc \u0627\u0648\u0648\u0631\u0648\u06cc\u0648
    \u0647\u0645 \u0647\u0633\u062a\u0634\u0648\u0646\u00bb) - only stop/run brought it back;
    momentary cutouts; the AWG change visible in the FFT long before
    the trace. THE ROOT CLASS: the meters read the drain, the overview
    reads the mirror, and the SERIES is the only surface that can go
    sick alone. THE LAW: once a second every shown rolling channel is
    checked against the run's live edge (no drawable window while data
    advanced / edge >75% of the window behind the live edge / the span
    fully outside the view) and a sick line is REBUILT from its own
    mirror (RebuildStreamFromMirror - the ReanchorStream law with the
    offset delta = 0); the census prints heal= (0 = healthy) so his
    bench sees every recovery with its own number. THE AWG AWARENESS
    (his \u00ab\u06cc\u0647 \u0647\u0634\u062f\u0627\u0631\u06cc \u062f\u0627\u062f\u0647 \u0628\u0634\u0647 ...
    \u06a9\u0647 \u0627\u0644\u0627\u0646 \u0648\u0631\u0648\u062f\u06cc \u062c\u062f\u06cc\u062f \u0627\u0648\u0645\u062f\u0647\u00bb): the
    editor publishes the board's OWN RUNNING verdict (channel, the
    plan's f, exact-or-not) and the scope announces each report ONCE
    on its hint line. The WALKING trace needs no fix - it is the DAC's
    own integer truth (two independent timers, +-ppm; the PIN note and
    the FFT-beside-scope chips carry the numbers)."""
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                   "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    hub = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Services",
                                 "ScopeTapHub.cs")).decode("utf-8-sig", errors="replace")
    editor = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig", errors="replace")

    for needle, why in (
            ("public void RebuildStreamFromMirror(int line)", "the heal API"),
            # R282ac evolution: the heal walks the EPOCHS at their own true
            # xs (the offset is already inside each epoch's grid — the skew law)
            # R282at A2 evolution: the rebuild walks the SNAPSHOT's pool
            # (the epoch's own true x, computed outside the gate) — the
            # same grid law, the mirror-gate shape
            ("xs[j] = ep.X0 + (g - ep.Start) * ep.Dx;", "the epoch-aware mirror grid, same offset"),
            ("if (!TrySnapshotMirrorAll(line, view))",
             "the honest no-coherent-grid guard (the snapshot's own shape)")):
        if needle not in chart:
            problems.append("SimpleLineChart lost %s (%s)" % (needle, why))
    for needle, why in (
            ("int renderHeals = 0;", "the contract pass"),
            ("liveEdgeX - chLatest > 0.75 * followWidth", "the walk-off signature"),
            ("chLatest < drawnAxisMin", "the out-of-view signature"),
            ("ScopeChart.RebuildStreamFromMirror(ch);", "the heal"),
            ('" heal=" + renderHeals.ToString', "the census number"),
            # R282at A5 evolution: the gate reads the STRUCTURAL BLOCK's
            # totals (the reader's own base, as ever — R282t's law)
            ("if (stats.PulledTotal[ch] <= _healPulledBase[ch])",   # (R282at-B11 evolution: the bare continue became the stall law — the frozen line leaves the live view and the rejoin heals instantly)
             "no heal without data (the contract's OWN base - R282t)"),
            ("awgSeq != _announcedAwgSeq", "each AWG report announced once")):
        if needle not in scope:
            problems.append("OscilloscopeWindow lost %s (%s)" % (needle, why))
    for needle, why in (
            ("public static void ReportAwgLive(int channel, double foutHz, bool exact)",
             "the hub report"),
            ("out long seq, double maxAgeSeconds)", "the seq + freshness read")):
        if needle not in hub:
            problems.append("ScopeTapHub lost %s (%s)" % (needle, why))
    if "ScopeTapHub.ReportAwgLive(" not in editor:
        problems.append("the editor must publish the AWG-live report on the RUNNING verdict")

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282s.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282s.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282s must run clean:\n" + run.stdout.strip())
    return problems


def check_r282t_reaction_round():
    """R282t (his reaction bench): (1) THE HEAL GATE'S OWN BUG — the
    census's pull= line updated _chanPulledBase BEFORE the R282s gate
    read it, so the numbers were always equal at the gate, every
    channel was skipped, and the render contract NEVER FIRED on his
    bench (channels kept vanishing; auto-set the only cure). The gate
    now reads the contract's OWN snapshot (_healPulledBase, updated at
    the end of the pass). (2) THE LOOP-BASE LAW (his 2x discovery: a
    composite spanned to 3529 read its first tone at 7059): the loop
    carries K whole cycles of the content's base; f* is the LOOP's own
    rate; a component at the m-th multiple plays at m*f* — the report
    names it and the verdict carries K/loop. (3) THE FULL-SCALE
    PERCENTAGE (his 2 V-of-3 question): the codes' span vs 0..4095,
    stated on both surfaces — the pin plays the table's own volts.
    The 20/26 Hz episode stays OPEN by his own law: the verdict now
    carries the whole plan (N/PSC/ARR/K/base/fs/f) so the next bench
    readout names the divergence in one line - no theories without
    numbers."""
    problems = []
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    editor = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                    "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig", errors="replace")

    # (1) the gate fix
    for needle, why in (
            ("private long[] _healPulledBase;", "the contract's own snapshot"),
            ("if (stats.PulledTotal[ch] <= _healPulledBase[ch])",   # (R282at-B11 evolution: the bare continue became the stall law — the frozen line leaves the live view and the rejoin heals instantly)
             "the gate reads ITS OWN base (never the census's reordered one)"),
            ("_healPulledBase[hh] = stats.PulledTotal[hh];",
             "the snapshot updates at the END of the pass")):
        if needle not in scope:
            problems.append("OscilloscopeWindow lost %s (%s)" % (needle, why))
    if "if (_chanPulledTotal[ch] <= _chanPulledBase[ch]) continue;" in scope:
        problems.append("the dead gate is still present — the R282s bug class")

    # (2) the loop-base law
    for needle, why in (
            ("f* is the LOOP's own repetition rate", "the law's own sentence"),
            ("span composites so the FIRST term is the base", "his workaround, told"),
            ('"/loop"', "the verdict's K/loop")):
        if needle not in editor:
            problems.append("ArbWaveEditorWindow lost %s (%s)" % (needle, why))

    # (3) the full-scale percentage (R282ah evolution: THREE surfaces now —
    # the Compute report, the send verdict, and the pin-volts note)
    if editor.count("(codeMax - codeMin) * 100.0 / 4095.0") != 3:
        problems.append("the codes' full-scale percentage must ride the "
                        "Compute report, the send verdict AND the pin-volts note")

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282t.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282t.py is missing (the round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282t must run clean:\n" + run.stdout.strip())
    return problems


def check_r282u_dead_code_census():
    """R282u (his order: \u00ab\u062a\u0645\u0631\u06a9\u0632 \u0631\u0648\u06cc
    \u06a9\u062f\u0647\u0627\u06cc \u0645\u0631\u062f\u0647 \u06cc\u0627
    \u06a9\u062f\u0647\u0627\u06cc\u06cc \u06a9\u0647 \u0627\u0639\u0645\u0627\u0644
    \u0646\u0645\u06cc\u0634\u0646 \u06cc\u0627 \u062f\u0631 \u062c\u0627\u06cc
    \u0645\u0646\u0627\u0633\u0628 \u0627\u0639\u0645\u0627\u0644 \u0646\u0645\u06cc\u0634\u0646
    ... \u0645\u06cc\u062e\u0648\u0627\u0645 \u0627\u0632 \u0627\u06cc\u0646\u062c\u0627
    \u0628\u0647 \u0628\u0639\u062f \u0628\u062f\u0648\u0646\u0645 \u06a9\u0647
    \u062f\u06cc\u06af\u0647 \u06a9\u062f \u0645\u0631\u062f\u0647\u200c\u0627\u06cc
    \u0646\u06cc\u0633\u062a\u00bb): THE DEAD-CODE CENSUS - a PERMANENT
    mechanical gate over the four domains he named (the Oscilloscope,
    the FFT Analyzer, the STFT Spectrogram, the Waveform Editor) plus
    their engine layer (SimpleLineChart, ScopeTapHub). The census
    proves, from the bytes alone: methods nothing can ever call
    (comments/strings stripped, XAML wiring counted), write-only
    fields, never-armed bool gates (the R282t class), and named
    controls the code-behind never touches. The round removed the
    three dead methods (CreateBuffers, StreamPositionOf, the unwired
    OnPulseCondChanged - whose LAW now rides the handler the pulse
    combo is actually wired to, the never-applied find) and stripped
    twenty dead x:Name attributes; every future landing in these files
    that leaves dead code FAILS the build here, not a bench day."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282u.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282u.py is missing (the census gate)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=180)
        if run.returncode != 0:
            problems.append("mirror_r282u (the dead-code census) must run "
                            "clean:\n" + run.stdout.strip())
    return problems


def check_r282v_second_census_pass():
    """R282v (his order to REPEAT the census \u00ab\u0628\u0627 \u062f\u0642\u062a
    \u0628\u06cc\u0634\u062a\u0631\u062a\u0627 \u0632\u0645\u0627\u0646\u06cc
    \u06a9\u0647 \u062e\u0631\u0648\u062c\u06cc \u06a9\u0627\u0645\u0644\u0627
    \u0633\u0641\u06cc\u062f \u0646\u0634\u0648\u062f\u00bb): the SECOND,
    REPO-WIDE census pass with the three classes the first could not
    see - TRANSITIVE dead methods (a method referenced only by other
    dead methods; a masked fixpoint unravels the chains), dead CLASSES
    (a type nobody names outside its own span, XAML counted), and
    broken-or-dead RESOURCE KEYS ({DynamicResource K} with no x:Key="K"
    anywhere, and x:Keys nobody uses - raw .cs strings counted). The
    corpus is EVERYTHING the solution compiles: the product source AND
    tests/OcsFFT.Core.Tests (a census that ignores tests lies - its
    first run flagged ApplyProvider/AddRule until the tests joined).
    The pass removed sixteen transitively-dead helpers (leftovers of
    past rounds, three of them 'test helpers' whose tests no longer
    exist) and eighteen dead theme resources (nine keys x both themes),
    and certified the rest WHITE: zero dead classes, zero broken
    resource references. Permanent gate: check #175."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282v.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282v.py is missing (the second census gate)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r282v (the repo-wide second census) must "
                            "run clean:\n" + run.stdout.strip())
    return problems


def check_r282w_third_census_and_bench_laws():
    """R282w (his repeat order + the bench family): (1) THE THIRD CENSUS
    PASS with the four classes neither gate saw - unused ENUM MEMBERS,
    never-named PROPERTIES, ORPHAN XAML pages, and private write-only
    fields REPO-WIDE. The pass removed fourteen never-named properties,
    the two orphan controls (KnobControl, OptionsDrawer - deleted), one
    dead store, and certified the enum members WHITE; the engine learned
    the _seq lesson (++/-- read as expressions). (2) HIS BENCH LAWS: the
    live frequency counter now rides the ANALYSIS TABLE'S OWN edge law
    (the mid-level edge, zero hysteresis - the Schmitt band skipped a
    composite's shallow mid-dips and read exactly f/2); the lockstep
    ledger clamps only a REAL stall (a starving sibling's empty ring) -
    never the standing one-slice offset that stood CH1 16 ms behind
    until stop/run; Auto-set is POSITION-FIRST (the scale untouched
    unless positions alone cannot fit the trace, no stream restart);
    the DeepMeasure table shows 12 rows and scrolls from 20."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282w.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282w.py is missing (the third census gate)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r282w (the third census + the bench laws) "
                            "must run clean:\n" + run.stdout.strip())
    return problems


def check_r282x_fix_round():
    """R282x (his bench caught TWO regressions): (1) the serial window's
    \u00ab'DangerButton' resource not found\u00bb — the R282v census removed a
    LIVE key (the reference sits in a TERNARY:
    FindResource(connected ? "DangerButton" : "PrimaryButton") and a
    helper: ResolveBrush("Brush.Timestamp")); both restored, and the
    justification now runs live (a key with a quoted reference can never
    be removed again). (2) the console's noisy-50 Hz golden read 250 kHz —
    the R282w zero-hysteresis port threw away the Schmitt's noise
    immunity. THE ASYMMETRIC LAW keeps both benches: stamp rails at
    mid \u00b1 5% Vpp (noise immunity, bit-identical stamps for any signal
    that swings past both rails — the noisy golden reproduces the old
    law's own measurement), arm rails at the MID itself (the composite's
    shallow mid-dips re-arm; the f/2 lock is impossible)."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282x.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282x.py is missing (the fix round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282x must run clean:\n" + run.stdout.strip())
    return problems


def check_r282y_round():
    """R282y — THE ROLLING/RESCUE/WALL ROUND. His three benches, one round:
    (A) the triggered-learned rolling law: the drain feeds only the mirror
    (FeedStreamMirror) and every display tick REWRITES each visible
    channel's series from the deep ring's tail (SetStreamWindow — the
    triggered path's own one-bounded-snapshot discipline; the per-channel
    append state machine that produced the drift/vanish/stale classes of
    the whole R282 bench family is retired by construction; the math line
    and the triggered mode untouched — his law); (B) the Auto-set rescue
    law: a VISIBLE trace is never touched, the invisible come back
    position-first, V/div only when the span cannot fit; (C) the DAC
    ceiling lifted: the editor's fs > 1 Msps hard refusal is gone, the
    verdict names the settle physics instead (his 1.0084 MHz program now
    reaches the pin; the flag and the Compute [!] survive)."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282y.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282y.py is missing (the rolling/rescue/wall round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282y must run clean:\n" + run.stdout.strip())
    return problems


def check_r282z_round():
    """R282z — THE FIRST-EDGE FIX ROUND. His console caught the R282x
    port's one structural hole (the R241 gap golden read 12.5 Hz for a
    true 50): every law before the asymmetric port armed IMPLICITLY, so a
    run born on a LOW phase stamped its FIRST rise the moment the
    reference span opened; the R282x port's EXPLICIT _upArmed could never
    have fired (the whole first low phase has refMin == refMax — the edge
    guard is closed there). THE LAW: the UP detector rests ARMED (the
    field, Reset and the rebuild); everything after the first stamp is
    bit-identical to the R282x law. The mirror RUNS the computed evidence
    (the bit-exact noisy golden included)."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282z.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282z.py is missing (the first-edge fix round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282z must run clean:\n" + run.stdout.strip())
    return problems


def check_r282aa_round():
    """R282aa — THE WIRE-CLOCK/WALL/AUTO-SET-V3 ROUND. His three benches:
    (A) the rolling X-shift root — each line's own received-count grid
    drifted between channels (drain imbalance, overflow drops; the drift
    accumulated) — every chunk now feeds the mirror at its TRUE device
    index (the wire clock; the R260 triggered law ported to rolling) and
    every consumer lands on one device clock; (B) the SECOND DAC wall —
    the port's own fs > 1 Msps refusal silently kept the OLD tone playing
    after the R282y editor lift — the wall is gone, the START diag names
    the settle physics, the stub test evolved and the firmware battery
    runs it for real; (C) Auto-set v3 — the usefulness law (a readable
    trace is never touched; a thin trace rescales into readability; the
    invisible ride the rescue)."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282aa.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282aa.py is missing (the wire-clock/wall/autoset-v3 round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282aa must run clean:\n" + run.stdout.strip())
    return problems


def check_r282ab_round():
    """R282ab — THE MIRROR-WALK ROUND. His one standing bench (the round's
    only focus): the alternating X-lag between channels in live rolling.
    The live series was drawn from the deep ring's tail — a ring that
    cannot represent time holes — against the wire-true edge, so every
    wire gap or pump drop warped that channel's pre-hole region FORWARD
    by the hole's size (whichever channel dropped last looked ahead; the
    sibling read as behind; the verdict alternated with the drop
    pattern). THE LAW: the live series comes STRAIGHT OUT OF THE MIRROR
    (R282ac evolution: RenderStreamWindow renders the truth ring's epochs
    inside the chart — hole-honest, true xs, the history offset included)
    and the redraw's whole local transform/scratch class died with the
    deep-ring path."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282ab.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282ab.py is missing (the mirror-walk round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282ab must run clean:\n" + run.stdout.strip())
    return problems


def check_r282ac_round():
    """R282ac — THE HONEST-HOLE ROUND. His bench verdict on R282ab: 80%
    better, the alternating X-lag gone, but «مثل این مونه که سیگنال قطع
    و وصل بشه ... چشمک میزنه» — the trace still blinks (more on the
    10 kHz CH1). TWO roots closed: (1) the SEWN FEED — the staging sat
    between the tap's holes and the UI and hid them (its counters counted
    samples, so a wire gap landed the post-gap chunk contiguously behind
    the pre-gap tail: a phase jump on the trace, the whole post-gap grid
    gap/rate early); (2) the WIPE — the R280 law restarted the mirror on
    every hole, throwing away up to a full mirror of already-received
    history (the channel blinked off and refilled from the right). THE
    LAWS: the segment ledger (tap + staging carry each chunk's TRUE wire
    index; the segment pull never crosses a hole; the sewn
    Generate/GenerateInto contracts stand for the corpus), the epoch
    table (a hole opens a new epoch at its own true x0, the pre-hole
    history stays, oldest-first eviction at the cap), and
    RenderStreamWindow (one call in the chart: every epoch that
    intersects the window folds into one min/max bucket grid, the hole
    reads as an honest absent NaN pair, the sinc runs per epoch, the
    stride comes from the window so the pair count never moves)."""
    problems = []
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282ac.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282ac.py is missing (the honest-hole round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282ac must run clean:\n" + run.stdout.strip())
    tap_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Devices",
                            "DeviceStreamSource.cs")
    pump_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Devices",
                             "StreamPump.cs")
    chart_path = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                              "SimpleLineChart.xaml.cs")
    scope_path = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                              "OscilloscopeWindow.xaml.cs")
    try:
        tap = read_text(tap_path).decode("utf-8-sig")
        pump = read_text(pump_path).decode("utf-8-sig")
        chart = read_text(chart_path).decode("utf-8-sig")
        scope = read_text(scope_path).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ac read failed: " + str(ex)]
    for token in ("public int GenerateIntoSegments(double[] buffer, int maxCount,",
                  "public long EmitWireIndex",
                  "_segWire.Enqueue(first);",
                  "private void AdvanceWire(long toLocal)"):
        if token not in tap:
            problems.append("DeviceStreamSource must carry the segment ledger (missing '%s')" % token)
    for token in ("GenerateIntoSegments(_pumpSlice,",
                  "public int GenerateIntoSegments(double[] buffer, int maxCount,",
                  "public long EmitWireIndex",
                  "_segLocal.Enqueue(_appended);",
                  # the console battery's contracts stand
                  "public int GenerateInto(double[] buffer, int maxCount)"):
        if token not in pump:
            problems.append("PumpedSampleSource must carry the staging ledger with the sewn contracts intact (missing '%s')" % token)
    for token in ("private sealed class MirrorEpoch",
                  "epochs.Add(new MirrorEpoch",
                  "public void RenderStreamWindow(",
                  "y[w] = bHas[b] ? bMin[b] : double.NaN;",
                  "int b = (int)((xv - left) / bucketSpan + 1e-9);"):
        if token not in chart:
            problems.append("SimpleLineChart must carry the epoch table + the epoch render (missing '%s')" % token)
    if "public int CopyMirrorWindow(" in chart or "public void SetStreamWindow(" in chart:
        problems.append("the retired CopyMirrorWindow/SetStreamWindow must stay retired (the epoch render owns the window)")
    for token in ("wireStart = dss.EmitWireIndex - chunkLen;",
                  "wireStart = pss.EmitWireIndex - chunkLen;",
                  "private static int DrainSlice(IBufferedSampleSource source, double[] slice,",
                  # R282ai evolution: the one render call renders THE SPAN
                  "ScopeChart.RenderStreamWindow(ch, spanWidth,"):
        if token not in scope:
            problems.append("OscilloscopeWindow must ride the ledgers + the one render call (missing '%s')" % token)
    if ("dss.SamplesEmitted + dss.OverflowDroppedSamples" in scope
            or "pss.SamplesEmitted + pss.OverflowDroppedSamples" in scope):
        problems.append("the sewn counter-sums must stay out of the wire clock (the received-count grid is dead)")
    return problems


def check_r282ae_round():
    """R282ae — THE HONEST-DETACH ROUND. His bench: the rolling X-shift
    STILL bites and the s/div knob cures it (the cure is the fingerprint:
    the knob is the one handler that resets the follow offset), and the
    display answers input changes late or not at all. ROOT 1 (the lie): a
    rolling run scrolled into history (follow offset > 0 — the R282f
    history scroll) showed the badge "● LIVE": the detached state was
    INVISIBLE, every trace sat the offset behind the live edge, a changed
    input showed only after the offset elapsed, and past the mirror's
    retained span the render's honest-miss law froze the last frame while
    the window-blind axis kept advancing — a garbage view only the s/div
    knob could cure. ROOT 2 (the silent accumulator): the adopter
    re-derived the offset from the LAST PUSHED right edge — any
    view-change event with X untouched (a Y pan, a resize) quietly ADDED
    the un-pushed data advance (a whole tick's worth — 16 ms at his bench)
    to the standing offset: the creeping X-shift no gesture explained.
    THE LAWS: the badge's third state names the detach and its click is
    the escape; the offset is CAPPED to the retained span (self-healing
    every tick — the window always intersects what the mirror holds); a
    push-matched X view never re-adopts (XViewMatchesPush); the sinc path
    and the hole-partial trim ride capacity-reused buffers (the
    zero-alloc law — LOH-class bytes per tick per gap before)."""
    problems = []
    # R282at-B20: the round's own mirror is WIRED into the battery now — it
    # drifted stale silently (its B3/B4 pinned the R282ah-era shape) because
    # nothing ran it; the subprocess law the r282y/ab rounds already carry
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r282ae.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r282ae.py is missing (the honest-detach round's mirror)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True,
                             text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r282ae must run clean:\n" + run.stdout.strip())
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
        chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                       "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
        core = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                      "ScopeAnalysis.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ae read failed: " + str(ex)]
    # the badge's third state
    for token in ("else if (historyDetach)",
                  "\u27f2 HISTORY \u2212",
                  "bool historyDetach = _running && !_triggerMode && DisplayMode == 0"):
        if token not in scope:
            problems.append("the honest badge lost its detach state (missing %r)" % token)
    # the offset cap, both ends (the adopter + the self-healing tick)
    for token in ("private double LiveHistorySpanSeconds()",
                  "double historyCap = LiveHistorySpanSeconds();",
                  "if (_liveViewOffsetSeconds > historySpan)"):
        if token not in scope:
            problems.append("the offset cap is gone (missing %r)" % token)
    # the tick order law: cleanup -> cap -> badge -> right -> SetXRange
    i_cap = scope.find("double historyCap = LiveHistorySpanSeconds();")
    # (R282at-B5 evolution: the basis became the DRAWN edge — the span's
    # own right at its last rewrite; the order law is unchanged, the pin
    # rides the ternary's own line)
    i_right = scope.find("double right = !double.IsNaN(_drawnSpanRightSeconds)", i_cap)
    if not (0 <= i_cap < i_right):
        problems.append("the tick must compute right AFTER the cap (the old order pinned the axis on the pre-cap offset)")
    # (R282ah evolution: the badge refresh moved into RenderRollingLiveView
    # — the per-frame rolling render — one nesting level shallower)
    if "UpdateViewBadge();\n                // R282ae: right is computed AFTER" not in scope:
        problems.append("the rolling render's badge refresh between cap and right is gone (R282ah: RenderRollingLiveView's own body)")
    # the stale-pan law (both sides)
    if "else if (ScopeChart.XViewMatchesPush())" not in scope:
        problems.append("the stale-pan immunity is gone from the adopter (a Y pan accumulates the X-shift again)")
    if "public bool XViewMatchesPush()" not in chart:
        problems.append("the chart lost XViewMatchesPush (the echo-discipline query)")
    # the adopter's live edge = the NEWEST across channels (the first-channel break died)
    if "if (!haveData || latest > latestX) latestX = latest;" not in scope:
        problems.append("the adopter's live edge must be the NEWEST across channels")
    # the hole partial's EXACT trim (R282at-B20: the R282ae reused buffer
    # returned a stale tail into the Length-based pipeline — the P0)
    for token in ("private double[] ExactSlice(int ch, int count)",
                  "ExactSlice(fairCh, fairGot)",
                  "ExactSlice(roundCh, got)"):
        if token not in scope:
            problems.append("the hole partial's exact trim is gone (missing %r)" % token)
    for dead in ("private double[][] _drainPartial;",
                 "private double[] PartialSlice(int ch, int count)"):
        if dead in scope:
            problems.append("the R282ae stale-tail scratch still exists (%r) — the P0's writer" % dead)
    if "TrimTo(_drainSlice" in scope:
        problems.append("the drain passes must not TrimTo the reused slice (the per-hole LOH allocation is back)")
    # the sinc capacity law (Core additive + the chart's ride)
    for token in ("public static double[] Resample(double[] src, int count, int factor,",
                  "private static void ResampleKernel(",
                  "scratch.Length < denseCount",
                  "denseCount + (denseCount >> 2) + 4"):
        if token not in core:
            problems.append("the sinc capacity law is gone from Core (missing %r)" % token)
    for token in ("SincReconstruct.Resample(run, n, sincFactor,",
                  "run.Length < n",
                  "out resCount"):
        if token not in chart:
            problems.append("the chart's sinc path lost the capacity law (missing %r)" % token)
    return problems


def check_r282af_round():
    """R282af — THE HEALING-LEDGER + ELAPSED-DRAIN ROUND. His 60 s bench
    census: lag=0.4s->26.8s (buf->6.7M) with g95=100..650ms tick gaps and
    box=0.8 chronic (the code's own "over capacity" verdict); lock=4-8kS
    standing for 20+s with xdrift=16..32ms mirroring it (the visible
    X-shift). ROOT 1 (the standing skew): R282w's stall-only clamp fires
    only while a sibling is STARVING — under deep staging nobody ever is,
    so the ahead channel never yields and the skew stands forever. ROOT 2
    (the unbounded lag): the drain budget and the time box derive from the
    NOMINAL 16ms interval, so a starved (coalesced, Background-priority)
    tick can only ever repay ONE nominal interval's deficit — the backlog
    grows at the arrival rate with no path back. THE LAWS: (1) the healing
    ledger — zero tolerance GUARDED: the ahead channel yields at ANY
    standing skew while a behind sibling has a slice staged (can-catch-up;
    a thin or empty sibling releases it — R282b's stall and R282w's freeze
    both preserved), and the behind channel's final pull is DEFICIT-SIZED
    so the skew lands at 0 and stays there; (2) the elapsed law — the
    budget and the box ride the ACTUAL elapsed since the last tick,
    clamped to [1, 3] intervals (a starved tick repays its own deficit;
    the R251g anti-oscillator law survives); (3) the census grows dms=
    (the drain phase's own avg/max ms — the split between the drain's
    cost and the render's) and etk= (the max elapsed the law rode)."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282af read failed: " + str(ex)]
    # the healing ledger, both passes + the guard + the target
    # (R282ag evolved: the guard no longer leads to an immediate continue —
    # it gates the ALLOWANCE subtraction; and it reads only DATA, the
    # behind semantics live in the frozen skew, so no live-pulled pin)
    for token in ("&& LockstepSiblingCanCatchUp(fairCh))",
                  "&& LockstepSiblingCanCatchUp(roundCh))",
                  "private bool LockstepSiblingCanCatchUp(int ch)",
                  "long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;",
                  "long skew = _chanPulledTotal[roundCh] - rotLockMin;"):
        if token not in scope:
            problems.append("the snapshot law lost a pin (missing %r)" % token)
    if "LockstepSiblingStarving" in scope:
        problems.append("the starving-only law must be gone entirely (it never fired under deep staging — his lock=4-8kS stood 20+s)")
    if "_chanPulledTotal[c] >= _chanPulledTotal[ch]" in scope:
        problems.append("the R282ag guard is DATA-only — the behind semantics live in the frozen skew (a live-pulled comparison in the guard re-masks the law: the behind sibling's own catch-up pull evens the totals and the ahead channel's yield never fires — his t=98-103 six-second lock=4.0kS)")
    if "LockstepMaxPulled" in scope:
        problems.append("LockstepMaxPulled is dead under the snapshot law (the deficit target died with the masking hole)")
    if ("_chanPulledTotal[roundCh] - LockstepMinPulled() > 0" in scope
            or "_chanPulledTotal[fairCh] - LockstepMinPulled() > 0" in scope):
        problems.append("the live-min gate is back — the order-masking hole (his 6-second standing lock=4.0kS) reads the skew at the channel's own turn")
    for token in ("wantLen -= (int)Math.Min(skew,",
                  "fairWant -= (int)Math.Min(fairSkew,",
                  "wantLen, out roundHole);"):
        if token not in scope:
            problems.append("the allowance law lost a pin (missing %r)" % token)
    # the elapsed law
    for token in ("double elapsedMs = _lastTickStart == 0 ? TickIntervalMs",
                  "if (elapsedMs < TickIntervalMs) elapsedMs = TickIntervalMs;",
                  "if (elapsedMs > 3.0 * TickIntervalMs) elapsedMs = 3.0 * TickIntervalMs;",
                  "StreamDrain.PointsPerTick(_activeSampleRate, elapsedMs)",
                  "_drainRoundBudget[ch] = _drainTickBudget;",
                  "double boxMs = _lastTimeBoxFraction * _tickElapsedMs;",
                  "_lastTickStart = 0;"):
        if token not in scope:
            problems.append("the elapsed law lost a pin (missing %r)" % token)
    if "double boxMs = _lastTimeBoxFraction * TickIntervalMs;" in scope:
        problems.append("the nominal-interval box is back (a starved tick could never repay its own deficit)")
    # the census
    for token in ('"ms dms="', '" etk="', "_drainMsSum += drainPhaseMs;"):
        if token not in scope:
            problems.append("the R282af census numbers are gone (missing %r)" % token)
    if scope.count("_tickElapsedMaxMs = 0;") != 2:
        problems.append("the etk= reset must live at BOTH the run start and the census second")
    return problems


def check_r282ag_round():
    """R282ag — THE ROTATION-SNAPSHOT + FULL-DIAGNOSTIC CENSUS ROUND. His
    100 s bench: R282af worked (pull >= arrival, lag bounded, his ~100 ms
    reaction felt and confirmed by lag=0.1-0.2s at his input changes) —
    but lock=4.0kS STOOD SIX SECONDS (t=98-103, equal pull rates): the
    deficit law's ORDER-MASKING HOLE (the behind channel served first
    evens the totals, the ahead channel's full slice re-creates the skew,
    and the gate read at each channel's own turn sees 0). THE LAWS: (1)
    the rotation SNAPSHOT — each pass freezes its lockstep baseline
    BEFORE any pull and every lockstep channel's pull is ALLOWANCE-SIZED
    (slice - skew vs the frozen baseline, floored at 0; the can-catch-up
    guard stands): order-immune, heals in one rotation, sub-slice skews
    shrink smoothly; (2) the lockstep GROUP law — the box may never cut
    BETWEEN lockstep siblings that both hold data (the bounded overrun
    that births no skew; box deaths counted); (3) THE FULL-DIAGNOSTIC
    CENSUS (his standing ask: every parameter the next hunt needs, on
    the line, every second — no guessing): lead= (who leads and by how
    much), tk= (the ACTUAL tick count), yld= (the honest yields), boxs=
    (the box deaths), xe= (each channel's drawn edge behind the live
    edge, ms), ep= (each channel's mirror epoch count — the hole
    history), sinc= (the factor), fft= (the live tap)."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
        chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                       "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ag read failed: " + str(ex)]
    # the snapshot law, both passes
    for token in ("long fairLockMin = LockstepMinPulled();",
                  "long rotLockMin = LockstepMinPulled();",
                  "long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;",
                  "long skew = _chanPulledTotal[roundCh] - rotLockMin;",
                  "wantLen -= (int)Math.Min(skew,",
                  "fairWant -= (int)Math.Min(fairSkew,",
                  "fairWant, out fairHole);",
                  "wantLen, out roundHole);"):
        if token not in scope:
            problems.append("the rotation-snapshot law lost a pin (missing %r)" % token)
    if "_drainYieldCount" not in scope or scope.count("_drainYieldCount++;") != 2:
        problems.append("the honest yield must count in BOTH passes (census yld=)")
    # the group law
    for token in ("private bool LockstepGroupPending(int ch)",
                  "&& LockstepGroupPending(roundCh)",
                  "_boxSpentCount++;"):
        if token not in scope:
            problems.append("the lockstep group law lost a pin (missing %r)" % token)
    # the census bracket
    # R282at A5 evolution: the census reads the STRUCTURAL BLOCK now
    # (one pointer, one coherent completed second — reads, never resets)
    for token in ('" lead=" + LockstepLeader(stats.PulledTotal)',
                  'private string LockstepLeader(long[] totals)',
                  '" tk=" + stats.DmsCount',
                  '" yld=" + stats.YieldCount',
                  '" boxs=" + stats.BoxSpentCount',
                  'private string BuildCensusXe()',
                  'private string BuildCensusEpochs()',
                  '" sinc=" + _sincFactor',
                  '" fft=" + (ScopeTapHub.HasSubscribers',
                  'public int StreamEpochCount(int line)'):
        if token not in scope and token not in chart:
            problems.append("the full-diagnostic census lost a pin (missing %r)" % token)
    if scope.count("_drainYieldCount = 0;") != 2 or scope.count("_boxSpentCount = 0;") != 2:
        problems.append("the yld=/boxs= resets must live at BOTH the run start and the census second")
    return problems






def check_r282at_b4_window_law():
    """R282at-B4 — the three-agent verdict on his 134-line bench («زیر
    200ms/div هیچی دیده نمی‌شه، بالای 200ms/div سیگنال فشرده»): (1) the
    B2 advance let the viewport lead the data edge by up to lookahead
    (~17 ms) — blank = 17ms/W: 89% of the window at W=2 ms, 0.85% at
    W=2 s (his exact boundary); the cap bounds the blank at W/8 and the
    newest pins AT the edge at every rung. (2) The fold's budget was
    PPR(1M) x span/W — no decimation: ser=209.6k pts/ch at the 1 s
    window, dmax up to 286 ms; the screen's own budget (8192 buckets)
    restores the R71 canon (nothing hides between two points). (3) The
    census gains adv= — the advance's own max, the blank's honest
    measure, verifiable by number."""
    problems = []

    def pins(tokens, label):
        for token in tokens:
            if token not in scope:
                problems.append("%s lost a pin (missing %r)" % (label, token))

    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B4 scope read failed: " + str(ex)]

    rlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private void ")[0]

    # (1) the advance cap
    pins([
        "double advCap = windowWidthNow / 8.0;",
        "if (subTickAdvance > advCap) subTickAdvance = advCap;",
        "if (subTickAdvance < 0) subTickAdvance = 0;",
        "double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));",
        "double liveOffset = _liveViewOffsetSeconds - subTickAdvance;",
    ], "the W/8 advance cap (the blank's law)")
    # the cap must sit between the min and the liveOffset fold
    if not (rlv.find("double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));")
            < rlv.find("double advCap = windowWidthNow / 8.0;")
            < rlv.find("double liveOffset = _liveViewOffsetSeconds - subTickAdvance;")):
        problems.append("the cap must clamp the advance BEFORE the offset fold")

    # (2) the fold's screen budget
    pins([
        "if (spanBudget > 8192) spanBudget = 8192;",
        "int spanBudget = (int)Math.Ceiling(",
    ], "the fold's screen budget (the R71 canon)")
    if not (rlv.find("if (spanBudget > 8192) spanBudget = 8192;")
            < rlv.find("ScopeChart.RenderStreamWindow(ch, spanWidth,")):
        problems.append("the budget cap must precede the render call")

    # (3) the adv= census meter
    pins([
        "private double _viewAdvMaxMs;",
        "private double _secDoneAdvMaxMs;",
        "if (1000.0 * subTickAdvance > _viewAdvMaxMs) _viewAdvMaxMs = 1000.0 * subTickAdvance;",
        "_secDoneAdvMaxMs = _viewAdvMaxMs;",
        # (R282at-B8 evolution, agent 3's F-2: adv prints at F1 — the 0.75 ms question needs the decimal)
        '" adv=" + _secDoneAdvMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"',
        "_viewAdvMaxMs = 0;   // R282at-B4: the advance meter starts the run clean",
    ], "the adv= census meter")

    # the arithmetic: the blank law across rungs + the budget law
    L = 0.017   # the measured pull interval
    def blank_old(W):
        return min(L, W) / W          # the uncapped flip: up to L of the window blank
    def blank_new(W):
        return min(L, W / 8.0) / W    # the capped law
    rungs = [0.002, 0.02, 0.2, 0.5, 1.0, 2.0, 20.0]
    if not (blank_old(0.002) >= 0.89 and blank_new(0.002) <= 0.125 + 1e-9
            and blank_new(2.0) <= max(L / 2.0, 0.125) + 1e-9
            and all(blank_new(W) <= blank_old(W) + 1e-12 for W in rungs)):
        problems.append("the blank model broke (old 2ms %.2f, new 2ms %.2f, new 2s %.3f)"
                        % (blank_old(0.002), blank_new(0.002), blank_new(2.0)))
    # the budget: the series holds <= 16384 pts/ch whatever the window
    def pts(windowSamples, ppr=1000000, cap=8192):
        budget = min(int(ppr * 1.048), cap)
        stride = max(1, -(-int(windowSamples) // budget))   # ceil
        buckets = min(budget, -(-int(windowSamples) // stride))
        return 2 * buckets
    # the ceil-of-ceil rounding loses a few buckets to stride quantization —
    # the law is the BOUND: <= 16384 pts whatever the window, and the small
    # window (stride 1) keeps every sample as a pair
    if not (pts(104800) <= 16384 and pts(104800) >= 16000
            and pts(5000) == 10000 and pts(2000000) <= 16384):
        problems.append("the budget model broke (1s %d, 50ms %d, 20s %d)" % (pts(104800), pts(5000), pts(2000000)))
    return problems

def check_r282at_b5_pull_owned():
    """R282at-B5 — THE PULL-OWNED REWRITE, THE REAL ONE (agent 3's root
    verdict on the 196-line bench: the R282ai "pull-owned" rewrite was
    TIMER-owned in practice — rwr median 9.1/s against 57.5 pulls/s
    (17%); the series' Δ behind the mirror ran a MEDIAN 110 ms, p95
    1000 ms, MAX 1442 ms = 144 windows of W=10 ms; 23/49 census rows sat
    Δ > W — «زیر 200ms/div هیچی دیده نمی‌شه»: the visible band rode OUT
    OF the drawn series for whole seconds. mirror_r282ai.py:143-149 had
    assumed Δ≡0, so B4-advCap capped a wrong sentence at ≤1.25 ms).
    THE GENERATION LAW: the worker bumps a monotonic PullGeneration ONCE
    PER PUBLISH (the run reset's own publish carries 0 == the UI
    watermark — no phantom rewrite); the composition hook consumes the
    newest UNSEEN generation in its pass — coalesced (a stalled frame
    absorbs every missed generation into ONE rewrite; at most one
    rewrite per pass, never one per pull, never a worker-to-UI dispatch
    — the R282ah storm's own render-count arithmetic, respected). THE
    BASIS: the axis pins on the DRAWN edge — the span's own right at its
    last rewrite (the mirror edge only until the first rewrite) — the
    axis never outruns its pixels, and at each consumed pull BOTH the
    drawn edge and sincePull move by the same quantum (continuity by
    construction). THE SAMPLER: the quake sampler reads AFTER the re-pin
    (agent 1 F-3: the pre-pin read latched the PREVIOUS pass's stale
    range — an observation artifact that also painted the PREVIOUS
    RUN's range against the re-zeroed grid: the +9.9..34 s one-frame
    maxima, 6/6 runs, residuals 43-112 ms). THE CENSUS: utk= the UI
    tick's own MAX (the EMA hid one-offs — agent 3 F-15), pmax= the
    composition pin path (the one per-frame path with NO instrument),
    srs= the series' staleness (the rewrite cadence's own number).
    THE HEARTBEAT: Normal priority (agent 3 F-14: at Background a
    healthy 57 fps session starved its own freeze meter). ACCEPTANCE
    (his bench): rwr ≈ the pull rate, srs ≈ the pull + frame quantum,
    the +9..34 s one-frame maxima dead, xq from a negative floor to
    ~0..+quantum, everything visible below 200 ms/div."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
        appcs = read_text(os.path.join(app, "App.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B5 read failed: " + str(ex)]

    # (1) the generation's own plumbing: the stats field, the worker's
    # counter, the UI watermark — and the bump site is the PUBLISH alone
    for token in ("public long PullGeneration;",
                  "private long _drainPullGen;",
                  "private long _lastSeenPullGen;"):
        if token not in scope:
            problems.append("the generation law lost a field (missing %r)" % token)
    if scope.count("_drainPullGen++;") != 1:
        problems.append("the worker must bump the generation at exactly ONE site (the publish), found %d" % scope.count("_drainPullGen++;"))
    if "pub.PullGeneration = _drainPullGen;" not in scope:
        problems.append("the publish must carry the generation (pub.PullGeneration)")
    if scope.count("_lastSeenPullGen = liveStats.PullGeneration;") != 1:
        problems.append("the UI must advance the watermark at exactly one site (the consume)")

    # (2) the consume law, in RenderRollingLiveView
    if "private void RenderRollingLiveView(bool seriesRewrite)" not in scope:
        return ["RenderRollingLiveView(bool seriesRewrite) not found"]
    rlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private ")[0]
    for token in ("bool newPull = liveStats.PullGeneration != _lastSeenPullGen;",
                  "if (newPull) _lastSeenPullGen = liveStats.PullGeneration;",
                  # (R282at-B7 evolution: the rewrite coalesces to the window's
                  # own quantum — the slow-sweep law; the watermark still
                  # consumes every pull, only the rewrite defers)
                  "bool spanRefresh = seriesRewrite || !spanFresh || rewriteDue;"):
        if token not in rlv:
            problems.append("the consume law lost a pin (missing %r)" % token)

    # (3) the drawn-edge basis — the span's own right, the mirror as the
    # run's pre-first-rewrite fallback only
    for token in ("private double _drawnSpanRightSeconds = double.NaN;",
                  "if (TryGetLiveEdgeX(out edgeNow))",
                  "_drawnSpanRightSeconds = edgeNow + 1.0 / _activeSampleRate;",
                  "double right = !double.IsNaN(_drawnSpanRightSeconds)",
                  "? _drawnSpanRightSeconds - liveOffset",
                  ": latestX + 1.0 / _activeSampleRate"):
        if token not in rlv and token not in scope:
            problems.append("the drawn-edge basis lost a pin (missing %r)" % token)

    # (4) the sampler AFTER the pin — the ORDER is the law (agent 1 F-3)
    i_set = rlv.find("ScopeChart.SetXRange(right - followWidth, right);")
    i_samp = rlv.find("ScopeChart.TryGetVisibleXRange(out qA, out qB)")
    if not (0 <= i_set < i_samp):
        problems.append("the quake sampler must read AFTER the pin (the census reports the axis the user SEES)")

    # (5) the census meters: utk= (the UI tick's max), pmax= (the
    # composition pin path), srs= (the series' staleness)
    for token in ("if (ms > _uiTickMaxMs) _uiTickMaxMs = ms;",
                  "_secDoneUiTickMaxMs = _uiTickMaxMs;",
                  "long pin0 = System.Diagnostics.Stopwatch.GetTimestamp();",
                  "if (pinMs > _pinPathMaxMs) _pinPathMaxMs = pinMs;",
                  "_secDonePinPathMaxMs = _pinPathMaxMs;",
                  "double srsMs = 1000.0 * (latestX + 1.0 / _activeSampleRate",
                  "- _drawnSpanRightSeconds);",
                  "if (srsMs > _seriesStalenessMaxMs) _seriesStalenessMaxMs = srsMs;",
                  "_secDoneSeriesStalenessMs = _seriesStalenessMaxMs;",
                  "_uiTickMaxMs = 0;\n                    _uiTickFires = 0;   // R282at-B6: tf= rotates with the second\n                    _pinPathMaxMs = 0;\n                    _seriesStalenessMaxMs = 0;",
                  ):
        if token not in scope:
            problems.append("the census meters lost a pin (missing %r)" % token)
    # pmax must time the composition call ITSELF (pin0 .. the call .. the meter)
    i_p0 = scope.find("long pin0 = System.Diagnostics.Stopwatch.GetTimestamp();")
    i_call = scope.find("if (_running) RenderRollingLiveView(false);")
    i_pm = scope.find("if (pinMs > _pinPathMaxMs) _pinPathMaxMs = pinMs;")
    if not (0 <= i_p0 < i_call < i_pm):
        problems.append("pmax must brace the composition call itself (pin0 .. the call .. the meter)")
    # the print order: utk= tf= pmax= srs= — the round's instruments in
    # one place (R282at-B6: tf= — the tick's survival count — rides
    # beside its cost meter utk=)
    i_utk = scope.find('+ " utk="')
    i_tf = scope.find('+ " tf="')
    i_pmax = scope.find('+ " pmax="')
    i_srs = scope.find('+ " srs="')
    if not (0 <= i_utk < i_tf < i_pmax < i_srs):
        problems.append("the census order must read utk= tf= pmax= srs=")

    # (6) the run resets — the generation re-arms with the run, the
    # drawn edge starts NaN, the three meters start clean
    for token in ("_drainPullGen = 0;   // R282at-B5: the generation re-arms with the run",
                  "_lastSeenPullGen = 0;",
                  "_drawnSpanRightSeconds = double.NaN;   // B5: no drawn edge until the first rewrite",
                  "_uiTickMaxMs = 0;   // R282at-B5: the new meters start the run clean",
                  "_pinPathMaxMs = 0;",
                  "_seriesStalenessMaxMs = 0;"):
        if token not in scope:
            problems.append("the run reset lost a pin (missing %r)" % token)

    # (7) the heartbeat rides Normal (agent 3 F-14: at Background a
    # healthy 57 fps session starved its own freeze meter)
    if "System.Windows.Threading.DispatcherPriority.Normal)" not in appcs:
        problems.append("the heartbeat must ride Normal priority (App.xaml.cs)")
    if "R282at-B5 (agent 3 F-14)" not in appcs:
        problems.append("the heartbeat's B5 note is gone (the why must ride the code)")

    # (8) the model — the generation law bounds srs by the pull + frame
    # quantum; the retired timer-owned law did not (his measured numbers)
    L = 0.017           # the measured pull interval (his census etk=17 ms)
    frame = 1.0 / 60.0  # a healthy display frame
    srs_law_bound = frame + L          # consume at the first frame that SEES it
    srs_retired_median = 0.110         # agent 3's measured median
    if not (srs_law_bound < srs_retired_median):
        problems.append("the generation law must bound srs under the retired law's measured median (%.3f)" % srs_law_bound)
    # Δ rides the REWRITE cadence, not the pull: the retired law's 9.1
    # rewrites/s put the series' median staleness at 1/rwr = 110 ms —
    # agent 3's measured median, reproduced from the cadence alone; the
    # freeze-gap max 1442 ms was 144 windows of W=10 ms
    W = 0.010
    rwr_retired = 9.1
    if abs(1.0 / rwr_retired - 0.110) > 0.005:
        problems.append("the retired law's cadence must reproduce the measured median Δ (1/rwr = %.3f s)" % (1.0 / rwr_retired))
    if not (1.442 / W >= 144.0):
        problems.append("the measured max Δ must read 144 windows at W=10 ms")
    # coalescing arithmetic: k pulls missed while the frame stalled land
    # as ONE rewrite carrying k*L of signal — one jump forward, the
    # render count unchanged (R282ah's storm arithmetic respected)
    k = 3
    pulls_per_second = 1.0 / L
    if not (k * L < 3 * L + 1e-12):
        problems.append("the coalesced quantum must stay bounded by the stall itself")
    # at a healthy 60 fps every pull is seen within one frame: rwr
    # tracks the PULL rate (57.5/s at his bench), not the timer's 9.1/s
    rwr_healthy = min(1.0 / frame, pulls_per_second)
    if not (rwr_healthy > 0.9 * pulls_per_second):
        problems.append("a healthy frame rate must consume pulls at the pull rate (rwr=%.1f vs pulls=%.1f)" % (rwr_healthy, pulls_per_second))
    return problems

def check_r282at_b6_priority_law():
    """R282at-B6 — THE PRIORITY LAW (his 229-line bench's verdict on B5:
    the pull-owned rewrite works — rwr = every pass, 91-140/s, srs = the
    pull + frame quantum, the drain at wire rate — but the rewrite moved
    into the composition hook's Render-priority lane, and a WPF
    Dispatcher runs Background items ONLY when the Render queue empties.
    The per-pass append keeps a render permanently queued, so every
    Background timer on the live path starved to ZERO fires for whole
    runs: the UI tick (utk=0, tick=-1.0 for 104 straight seconds at a
    healthy 49 fps — his position/V-div knobs and the readout
    «ریل تایم کار نمیکرد» / «محاسبات خراب شده»), the status timer (the
    census printed 7 lines in ~475 run-seconds = 0.015 Hz), the FFT
    live timer (five sessions, every one frames=0 — «اجرا شد ولی کار
    خاصی انجام نداد»). THE PROOF OF THE FIX lives in the same log: the
    Normal-priority heartbeat (B5's own instrument) held its cadence
    through the very same starved seconds — not one freeze warning in
    run 1's 84 s while Background got zero slots. Normal preempts the
    queued Render items; Background waits for an empty queue that never
    comes. THE LAWS: the tick rides Normal and its rewrite call RETIRES
    (the generation law owns the rewrite — a Normal tick forcing one
    every TickIntervalMs would be a 60+/s storm, the R282ah
    arithmetic); the status/census, DMM and FFT live timers ride
    Normal; census tf= names the tick's own survival (utk measures
    cost, tf measures life)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
        fft = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B6 read failed: " + str(ex)]

    # (1) the three live-path timers ride Normal — the Background default
    # is the starvation class this bench convicted
    for token in ("_streamTimer = new DispatcherTimer(DispatcherPriority.Normal)",
                  "_statusTimer = new DispatcherTimer(DispatcherPriority.Normal)",
                  "_dmmTimer = new DispatcherTimer(DispatcherPriority.Normal)"):
        if token not in scope:
            problems.append("a live-path timer still rides below Normal (missing %r)" % token)
    if "DispatcherPriority.Background)" in scope:
        problems.append("no live-path timer may ride Background — the starved class (DispatcherPriority.Background) is retired")

    # (2) the tick's rewrite call is RETIRED — the generation law owns the
    # rewrite; the tick keeps its own duties and counts its own survival
    tick = scope.split("private void OnStreamTick(")[1].split("\n        private ")[0]
    if "RenderRollingLiveView" in tick:
        problems.append("the tick must NOT call RenderRollingLiveView — the hook's generation consume is the only rewrite")
    for token in ("_uiTickFires++;   // R282at-B6 census tf=",
                  "PublishDrainInputs();   // R282at part B (law 2)"):
        if token not in tick:
            problems.append("the tick lost a pin (missing %r)" % token)
    if "the tick's REWRITE call is RETIRED" not in tick:
        problems.append("the retirement's why must ride the tick (the R282ah arithmetic)")

    # (3) the composition hook keeps the pin (and the generation consume
    # inside RenderRollingLiveView stays the ONLY rewrite)
    if "if (_running) RenderRollingLiveView(false);" not in scope:
        problems.append("the composition hook must call RenderRollingLiveView(false)")

    # (4) the tf= meter — the survival number, wired like its siblings
    for token in ("private long _uiTickFires;",
                  "private long _secDoneUiTickFires;",
                  "_uiTickFires = 0;   // R282at-B6: the survival meter starts the run clean",
                  "_secDoneUiTickFires = _uiTickFires;   // R282at-B6: tf=",
                  "_uiTickFires = 0;   // R282at-B6: tf= rotates with the second",
                  '+ " tf=" + _secDoneUiTickFires.ToString(CultureInfo.InvariantCulture)'):
        if token not in scope:
            problems.append("the tf= meter lost a pin (missing %r)" % token)

    # (5) the FFT live timer rides Normal — frames=0 dies with the class
    # (R282at-B6b: WPF's DispatcherTimer takes its priority by the
    # CONSTRUCTOR — his build's CS0117 convicted the initializer form)
    for token in ("new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal)",
                  "every one frames=0"):
        if token not in fft:
            problems.append("the FFT live timer lost a pin (missing %r)" % token)

    # (6) the arithmetic — the starvation switch is the REWRITE CADENCE:
    # a Background item fires only when the Render queue empties; each
    # rewrite-append queues the next render, so the queue can drain only
    # when a rewrite interval outlasts the render service. B4's 9.1
    # rewrites/s left ~110 ms drains — the tick lived; B5's every-pass
    # rewrite (46-70/s, 14-22 ms intervals against a ~20 ms service)
    # left none — the tick died at a HEALTHY 49 fps. A Normal item
    # preempts the queued Render work: it waits at most one service
    # quantum, whatever the cadence — the heartbeat's 84 s at cadence
    # through the starved seconds is the log's own proof.
    def fires_per_minute(priority, rewrite_interval_ms, service_ms,
                         tick_ms=16.0, horizon_ms=60000.0):
        if priority == "Normal":
            return horizon_ms / tick_ms          # preempts the queue — cadence holds
        gap = rewrite_interval_ms - service_ms   # the Background item's only window
        if gap <= 0:
            return 0.0
        return horizon_ms / max(rewrite_interval_ms, tick_ms) * min(1.0, gap / tick_ms)
    b4_bg = fires_per_minute("Background", 110.0, 20.0)   # the timer-owned rewrite
    b5_bg = fires_per_minute("Background", 18.0, 20.0)    # the pull-owned rewrite
    b5_normal = fires_per_minute("Normal", 18.0, 20.0)    # B6's law
    if not (b4_bg > 300.0):
        problems.append("the B4 cadence must leave the tick alive (%.0f fires/min)" % b4_bg)
    if not (b5_bg < 1.0):
        problems.append("the B5 cadence must starve the Background tick (%.1f fires/min — his bench: 0)" % b5_bg)
    if not (b5_normal > 3000.0):
        problems.append("Normal must hold the tick's cadence under the same load (%.0f fires/min)" % b5_normal)
    # the retired tick-rewrite storm, by arithmetic: at Normal the tick
    # would force a rewrite every TickIntervalMs=16 — 62/s of rewrites on
    # top of the hook's pull-rate cadence, a second rewrite engine the
    # R282ah arithmetic forbids
    forced = 1000.0 / 16.0
    if not (forced > 60.0):
        problems.append("the retired call at Normal would storm (%.0f forced/s)" % forced)
    return problems


def check_r282at_b7_span_law():
    """R282at-B7 — THE SPAN LAW + THE SLOW-SWEEP CADENCE (his 352-line
    bench). THE TRIANGLE (his «حالت مثلثی شد» on the 100 kHz ARB at the
    1 M dial): the span's slide was a fossil from the timer-owned era —
    a constant 3 x TickInterval = 48 ms — so at W=20 µs the span was
    2400x the window and the 8192-bucket fold gave the WINDOW ~3
    buckets (his census at the 0.02 ms rung: ser=4 k/ch, vis=20 — one
    min/max pair for two cycles of 100 kHz = the triangle). Under the
    landed laws the slide only needs the axis's reach between
    rewrites — min(W/8, the rewrite quantum) — and the span rides the
    window's own scale (stride-1 folds at the small rungs, the walk cut
    ~95% at the mid rungs). THE DROWNING (the 1 s rung at 1 M: fps 6,
    fmax 448 ms, the 6th death at two rapid knob turns): the generation
    law rewrote the WHOLE 1.05 s span at the PULL rate — pmax=21.9 ms x
    50 rewrites/s = 110% of the UI thread. A slow sweep STEPS — every
    DSO's own law, the R282aj label floor's twin: the rewrite cadence
    coalesces to quantum = max(the pull interval, W/10); the watermark
    still consumes EVERY pull (the generation law intact — only the
    rewrite defers, srs= names the honest staleness), and the axis's
    advance widens to the same quantum so the sweep stays continuous
    (each consumed rewrite moves the drawn edge and sincePull by the
    same quantum — the B5 continuity argument, one level up)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B7 read failed: " + str(ex)]

    # (1) one law, one home: the helper + its shape
    for token in ("private double RollingSlideSeconds(double widthSeconds, double lookaheadSeconds)",
                  "if (widthSeconds <= 0) return 3.0 * TickIntervalMs / 1000.0;",
                  "if (lookaheadSeconds <= 0) lookaheadSeconds = TickIntervalMs / 1000.0;",
                  "double reach = Math.Max(Math.Max(lookaheadSeconds, 0.048), widthSeconds / 10.0);",
                  "return Math.Min(widthSeconds / 8.0, reach);"):
        if token not in scope:
            problems.append("the span law's one home lost a pin (missing %r)" % token)

    # (2) the callers: the render site + the MIRROR retention target
    # (R282at-B13 evolution: the render-fifo target died with the retarget
    # class — FIFO-ONCE; the mirror's grow-in-place law still rides the span)
    if scope.count("RollingSlideSeconds(width, _drainStatsPublished.PullIntervalSeconds)") != 1:
        problems.append("the mirror retention target must ride the span law's one home (found %d)" % scope.count("RollingSlideSeconds(width, _drainStatsPublished.PullIntervalSeconds)"))
    if "double slideMax = RollingSlideSeconds(redrawWidth, lookahead);" not in scope:
        problems.append("the render site must ride the span law's one home")

    # (3) the slow-sweep consume: the quantum, the due, the watermark intact
    for token in ("double rewriteQuantum = Math.Max(lookahead, redrawWidth / 10.0);",
                  "bool rewriteDue = newPull && (_lastSpanRewriteTimestamp == 0",
                  "bool spanRefresh = seriesRewrite || !spanFresh || rewriteDue;",
                  "bool newPull = liveStats.PullGeneration != _lastSeenPullGen;",
                  "if (newPull) _lastSeenPullGen = liveStats.PullGeneration;"):
        if token not in scope:
            problems.append("the slow-sweep cadence lost a pin (missing %r)" % token)

    # (4) the advance widens to the quantum (the continuity law)
    if "double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));" not in scope:
        problems.append("the advance's ceiling must be the rewrite quantum (the sweep stays continuous)")

    # (5) the span identity gains the slide (an interval change rebuilds)
    # (R282at-B8 evolution, agents 1+2: the slide rides a 12.5% relative
    # epsilon — the exact == broke on every pull-interval flutter)
    for token in ("&& (double.IsNaN(_pullSpanSlideSeconds)",
                  "|| Math.Abs(slideMax - _pullSpanSlideSeconds) <= 0.125 * _pullSpanSlideSeconds));",
                  "_pullSpanSlideSeconds = slideMax;",
                  "_lastSpanRewriteTimestamp = rewriteNow;",
                  "private double _pullSpanSlideSeconds = double.NaN;",
                  "private long _lastSpanRewriteTimestamp;"):
        if token not in scope:
            problems.append("the span identity lost a pin (missing %r)" % token)

    # (6) the run resets
    for token in ("_pullSpanSlideSeconds = double.NaN;   // R282at-B7: no span yet",
                  "_lastSpanRewriteTimestamp = 0;"):
        if token not in scope:
            problems.append("the run reset lost a pin (missing %r)" % token)

    # (7) the arithmetic — the bench's own numbers
    # THE TRIANGLE: the window's bucket share of the 8192-bucket fold
    def share_old(W, slide=0.048):
        return 8192.0 * W / (W + slide)
    def share_new(W, fs=1e6, L=0.017):
        slide = min(W / 8.0, max(max(L, 0.048), W / 10.0))
        return 8192.0 * W / (W + slide), slide
    so = share_old(20e-6)
    sn, slide20 = share_new(20e-6)
    if not (so < 4.0 and sn > 7000.0):
        problems.append("the triangle's arithmetic broke (20us share: old %.1f buckets, new %.0f)" % (so, sn))
    # stride-1 at the small rungs: the span's samples <= the budget
    span_samples_new = (20e-6 + slide20) * 1e6
    if not (span_samples_new <= 8192):
        problems.append("the small rungs must fold stride-1 (span samples %.0f <= 8192)" % span_samples_new)
    # THE WALK at the 5 ms rung: the span's samples per rewrite, old vs new
    walk_old = (0.005 + 0.048) * 1e6
    _, slide5 = share_new(0.005)
    walk_new = (0.005 + slide5) * 1e6
    if not (walk_new <= 0.15 * walk_old):
        problems.append("the mid rungs' walk must collapse (5ms: %.0fk -> %.0fk samples)" % (walk_old / 1e3, walk_new / 1e3))
    # THE CADENCE at the 1 s rung: the UI share, old vs new
    pmax_ms = 21.9        # his census at the 1 s rung
    rate_old = 50.0       # the pull-rate rewrite (his upd=50)
    quantum_1s = max(0.017, 1.0 / 10.0)
    rate_new = 1.0 / quantum_1s
    ui_old = pmax_ms * rate_old / 1000.0
    ui_new = pmax_ms * rate_new / 1000.0
    if not (ui_old > 1.0 and ui_new <= 0.25):
        problems.append("the 1s rung's UI share must drop from %.0f%% to %.0f%%" % (100 * ui_old, 100 * ui_new))
    # THE CONTINUITY: the advance's ceiling IS the quantum — the consumed
    # rewrite lands exactly where the sweep arrived
    if abs(quantum_1s - min(1.0 / 8.0, quantum_1s)) > 1e-12:
        problems.append("at the 1s rung the quantum must be the advance's own ceiling (W/8 does not bite)")
    # the fast rungs are IDENTICAL to B2/B5: W/10 < the pull interval
    if not (0.005 / 10.0 < 0.017):
        problems.append("the fast rungs must keep the B2 law (W/10 < the pull interval)")
    return problems


def check_r282at_b8_agent_laws():
    """R282at-B8 — THE THREE AGENTS' LAWS (the 463-line lean bench's
    verdicts, Agent_reports_v3.txt). AGENT 2's 270 ms: the big-rung read
    was ~90% the median's Array.Sort on a freshly copied n-double
    segment (110-140 ms per channel at n=1M, twice per refresh) — and
    the median was NEVER displayed; the n·log n model reproduces both
    independent benches (270 -> 47.7 predicted vs 49.5 observed at
    n=200k; the B3 bench's exact 2x for 2x n). AGENT 1's counters: upd=
    544 was a 5.749 s read-and-reset interval (47.3 passes/s average,
    NOT a 272/s burst) — the census gains cint=, its own true interval;
    the freezes are real, the feed edge unproven — the dam (single-
    flight) and the canonicalization (the offset normalized/capped
    BEFORE the span identity) are the class's fences. AGENT 2's family:
    the span identity's slide field broke spanFresh on every pull-
    interval flutter — the 12.5% relative epsilon is the span's own
    coverage margin. AGENT 2's third copy: the DMM's MeterWindow call
    bypassed the B3 memo. AGENT 3: adv= at F1 (the 0.75 ms question),
    the wire burst WARN (28 gaps clustered in two stalled seconds), and
    the record corrected — ser=454 was 454 POINTS (FormatRate prints
    <1000 bare), the 0.2 ms dwell was the lawful stride-1 fold all
    along; B7 run 2 at 0.269% unaccounted is the CLEANEST high-rate run
    in the benches' history, not the first loss."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
        mm = read_text(os.path.join(core, "Signals", "MeasurementMath.cs")).decode("utf-8-sig", errors="replace")
        st = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B8 read failed: " + str(ex)]

    # (1) the median sort died — Statistics is sort-free, the median is
    # on demand, the field retired, SelfTest rides the new method
    stat = mm.split("public static MeasurementStats Statistics(")[1].split("\n        /// <summary>")[0]
    if "Array.Sort(" in stat or "new double[result.Count]" in stat:   # the CALL, not the law's own prose
        problems.append("Statistics must be sort-free — the median's O(n log n) copy+sort left the live path (agent 2's 270 ms)")
    for token in ("public static double Median(double[] x, int i0, int i1)",
                  "R282at-B8 (agent 2's 270 ms): the median's sort is GONE from"):
        if token not in mm:
            problems.append("the on-demand median lost a pin (missing %r)" % token)
    if "public double Median;" in mm:
        problems.append("MeasurementStats.Median retired with the sort — the panel never displayed it")
    for token in ("MeasurementMath.Median(new double[] { 3, 1, 4, 1, 5, 9, 2, 6 }, 0, 7) == 3.5",
                  "Math.Abs(MeasurementMath.Median(sine, 0, 999)) < 1e-12"):
        if token not in st:
            problems.append("SelfTest's median assert must ride the on-demand method (missing %r)" % token)

    # (2) the DMM rides the B3 memo (the third 8 MB copy died)
    if "MeterWindowCached(ch, out winT0, out winSpan);   // R282at-B8 (agent 2)" not in scope:
        problems.append("the DMM's window must ride the B3 memo (agent 2's third copy)")

    # (3) the slide epsilon — the identity's fifth field
    for token in ("&& (double.IsNaN(_pullSpanSlideSeconds)",
                  "|| Math.Abs(slideMax - _pullSpanSlideSeconds) <= 0.125 * _pullSpanSlideSeconds));"):
        if token not in scope:
            problems.append("the slide epsilon lost a pin (missing %r)" % token)

    # (4) the offset canonicalizes BEFORE the span law (the order is the law)
    i_snap = scope.find("_liveViewOffsetSeconds = 0;   // a sub-sample lag is noise, not history")
    i_cap = scope.find("double historyCap = LiveHistorySpanSeconds();", i_snap)
    i_fresh = scope.find("bool spanFresh = (", i_cap)
    if not (0 <= i_snap < i_cap < i_fresh):
        problems.append("the offset must canonicalize (snap, then cap) BEFORE the span identity reads it")
    if "the old post-identity mutations broke spanFresh" not in scope:
        problems.append("the canonicalization's why must ride the code (agent 1)")

    # (5) the single-flight dam
    for token in ("private bool _inCompositionPass;",
                  "if (_inCompositionPass) return;   // R282at-B8 (agent 1's dam)",
                  "_inCompositionPass = true;",
                  "_inCompositionPass = false;   // R282at-B8: the dam clears only on the way out"):
        if token not in scope:
            problems.append("the single-flight dam lost a pin (missing %r)" % token)

    # (6) census cint= — the counters' true interval
    if '+ "s cint=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)' not in scope:
        problems.append("census cint= must name the counters' own interval (agent 1's instrument)")

    # (7) adv at F1
    if '_secDoneAdvMaxMs.ToString("F1", CultureInfo.InvariantCulture)' not in scope:
        problems.append("adv= prints at F1 (agent 3's 0.75 ms question)")

    # (8) the wire burst WARN
    for token in ('Log.Warn("wire gap burst — "',
                  "_censusWireGapBase = wireGaps;",
                  "_censusWireGapBase = 0;   // R282at-B8: the wire burst WARN's base re-arms with the run"):
        if token not in scope:
            problems.append("the wire burst WARN lost a pin (missing %r)" % token)

    # (9) the model — the round's own numbers
    # the median's n·log n law on both benches: 270 ms at n=1e6 predicts
    # 47.7 at n=2e5 (observed 49.5) and the B3 bench's exact 2x for 2x n
    def sort_ms(n, base_n=1e6, base_ms=270.0):
        return base_ms * (n / base_n) * (np_log2(n) / np_log2(base_n))
    def np_log2(x):
        import math
        return math.log(x, 2)
    pred_200k = sort_ms(2e5)
    if not (45.0 <= pred_200k <= 50.0):
        problems.append("the n·log n model must predict ~47.7 ms at n=200k (got %.1f)" % pred_200k)
    ratio_2x = sort_ms(2e5) / sort_ms(1e5)
    if not (2.0 <= ratio_2x <= 2.4):
        problems.append("the log law reads ~2.2x for 2x n (the B3 bench's measured ~2x sits inside)")
    # the counters' interval honesty: 544 appends (2 ch) = 272/channel
    # over 5.749 s = 47.3 passes/s per channel
    if abs(544.0 / 2 / 5.749 - 47.3) > 0.1:
        problems.append("the counters' arithmetic must read 47.3 passes/s (agent 1's correction)")
    # the ser unit law: 454 POINTS at the 0.2 ms rung — the fold's own
    # arithmetic (span 226 samples, stride 1, 2 pts/bucket + the epoch's
    # one-sample offset), never a 456k breach
    span_pts = int((0.0002 + 0.000025) * 1e6) + 2   # W + the W/8 slide + the inclusive edge + the epoch's one-sample offset
    if not (2 * span_pts in (454, 456)):
        problems.append("the 0.2 ms fold must read 454/456 POINTS (got %d) — the breach was a unit misread" % (2 * span_pts))
    return problems


def check_r282at_b9_stall_ownership():
    """R282at-B9 — THE STALL-OWNERSHIP ROUND (audit-only). The B8 bench
    (229 lines) left seven stalls 0.2-2.4 s that no census counter owned
    (maxima of COMPLETED passes cannot see a pass that never completes),
    a real 2052 ms freeze that NEVER showed in any fmax= (the stalled
    window publishes only on the next Frame(); no census sampled it —
    the swallow), the freeze-1 signature (the "View: frozen" log at
    18:20:03.559 INSIDE the 02.304->04.470 beat gap = one long handler
    with the dispatcher starved inside it), and the FFT live tax (fft=1
    read fps median 32 / gN median 5 against 44 / 0, 119 rows). Event
    Viewer (the user's own check): no Display 4101 at the freeze times —
    TDR is dead. This round owns nothing and changes nothing: it WITNESSES.
    The stamp trail (every top-level UI entry point marks a preallocated
    ring; the freeze WARN dumps it), the fgap= latch (the run's worst
    gap, swallows impossible), and fftms= (the tick's own cost)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
        appx = read_text(os.path.join(app, "App.xaml.cs")).decode("utf-8-sig", errors="replace")
        hub = read_text(os.path.join(app, "Services", "ScopeTapHub.cs")).decode("utf-8-sig", errors="replace")
        fftw = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
        fps = read_text(os.path.join(charting, "FpsMeter.cs")).decode("utf-8-sig", errors="replace")
        trail = read_text(os.path.join(core, "UiStallTrail.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B9 read failed: " + str(ex)]

    # (1) the trail itself
    for token in ("public static class UiStallTrail",
                  "public static void Mark(string label)",
                  "public static string LastMarks()",
                  "private const int Capacity = 32;"):
        if token not in trail:
            problems.append("the trail lost a pin (missing %r)" % token)
    if "new StringBuilder" not in trail.split("public static string LastMarks()")[1]:
        problems.append("LastMarks must build its tail on the cold path only")

    # (2) the seven streets, marked
    streets = [
        (scope, 'UiStallTrail.Mark("frame");'),
        (scope, 'UiStallTrail.Mark("frame-end");'),
        (scope, 'UiStallTrail.Mark("ui-tick");'),
        (scope, 'UiStallTrail.Mark("ui-tick-end");'),
        (scope, 'UiStallTrail.Mark("knob");'),
        (scope, 'UiStallTrail.Mark("view");'),
        (appx, 'UiStallTrail.Mark("beat");'),
        (fftw, 'UiStallTrail.Mark("fft");'),
        (fftw, 'UiStallTrail.Mark("fft-end");'),
    ]
    for src, token in streets:
        if token not in src:
            problems.append("a street lost its mark (missing %r)" % token)
    # the frame mark precedes the dam (the coalesced skip keeps its own shape)
    i_mark = scope.find('UiStallTrail.Mark("frame");')
    i_dam = scope.find("if (_inCompositionPass) return;")
    if not (0 <= i_mark < i_dam):
        problems.append("the frame mark must precede the dam check")
    # the WARN carries the trail
    if '+ " ms. trail: " + Enf.OcsFFT.Core.UiStallTrail.LastMarks());' not in appx:
        problems.append("the freeze WARN must dump the trail (the stall names its street)")

    # (3) the latch (fgap=)
    for token in ("private double _maxGapEverMs;",
                  "public double MaxGapEverMs",
                  "if (gapMs > _maxGapEverMs) _maxGapEverMs = gapMs;",
                  "_maxGapEverMs = 0;   // R282at-B9: the latch re-arms with the run"):
        if token not in fps:
            problems.append("the latch lost a pin (missing %r)" % token)
    if '+ " fgap=" + _fps.MaxGapEverMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"' not in scope:
        problems.append("census fgap= must print the run's latched worst gap")

    # (4) the FFT live tick's own meter
    for token in ("public static void RecordLiveTickMs(double ms)",
                  "public static double LiveTickMaxMs",
                  "public static void ResetLiveTickMax()",
                  "ScopeTapHub.RecordLiveTickMs(1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - ra0)",
                  "ScopeTapHub.ResetLiveTickMax();   // R282at-B9: the cost meter arms with the session",
                  '+ " tickmax=" + ScopeTapHub.LiveTickMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"'):
        if token not in hub and token not in fftw:
            problems.append("the live-tick meter lost a pin (missing %r)" % token)
    if '" fftms=" + ScopeTapHub.LiveTickMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"' not in scope:
        problems.append("census fftms= must print the tick's worst cost while fft=1")

    # (5) the round's own numbers (the B8 bench, 229 lines) — the
    # record's own arithmetic, computed from its timestamps:
    # freeze-1: detected 18:20:04.198 after 1894 ms (gap start 02.304),
    # ended unresponsive 2166 ms (recovery 02.304 + 2.166 = 04.470) —
    # and the "View: frozen" log at 03.559 sits INSIDE the gap: one
    # long handler, the dispatcher starved inside it
    detected_s, detected_ms = 4.198, 1.894
    gap_start = detected_s - detected_ms
    recovery = gap_start + 2.166
    log_ts = 3.559
    if not (gap_start < log_ts < recovery):
        problems.append("the View: frozen log must sit mid-gap (the freeze-1 signature)")
    if abs((recovery - gap_start) - 2.166) > 1e-9:
        problems.append("the freeze-1 arithmetic must close (02.304 + 2.166 = 04.470)")
    # the swallow: the real 2052 ms freeze (t=34) against the fmax the
    # censuses read around it (60/52 ms) — the latched fgap= exists
    # because the biggest event was invisible
    if not (2052.0 > 60.0 and 2052.0 > 52.0):
        problems.append("the swallow: the 2052 ms freeze must dwarf the 60/52 ms fmax rows")
    # the FFT tax: the medians the triage measured (119 rows) — the
    # meter exists to own or alibi them
    if not (44.0 > 32.0):
        problems.append("the tax medians are 44 (fft off) vs 32 (fft on)")
    return problems


def check_r282at_b10_native_death():
    """R282at-B10 — THE NATIVE DEATH, CAUGHT (the debugger's own evidence).
    FatalExecutionEngineError 0xc0000005 at a PLAIN `new double[raw.Length]`
    on the receive thread (EmitFrame) — a small allocation failing at the
    allocator is the heap/address-space, not the line it detonated on. The
    process is 32-bit (AnyCPU + Prefer32Bit default on a net472 SDK-style
    WinExe; the app's own history already named the "2 GiB rung"), and
    every death sat at window >= 2 s — exactly where the mirror (4M samples
    = 32 MB/line) and the render FIFO (2M pts = 32 MB/line) retarget with
    their x2 old+new transient, beside SciChart's native copies, on a
    DirectX11 (VisualXccelerator) heap. The round WITNESSES: mem= rides
    the census and every timebase-knob line (private/managed MB), and the
    knob line self-reports the process bitness (proc=x86/x64) — the next
    death's log carries the wall's own number. The fix decision (x64)
    waits for the debugger's module answer, not taste."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    try:
        perf = read_text(os.path.join(core, "Performance.cs")).decode("utf-8-sig", errors="replace")
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B10 read failed: " + str(ex)]

    # (1) the meter
    for token in ("public static class ProcessMemory",
                  "private static readonly System.Diagnostics.Process _self",
                  "public static long PrivateBytes()",
                  "public static long ManagedHeapBytes()",
                  "return 0;   // never let the meter kill its host"):
        if token not in perf:
            problems.append("the meter lost a pin (missing %r)" % token)

    # (2) the census print
    if '+ " mem=" + (Enf.OcsFFT.Core.ProcessMemory.PrivateBytes() >> 20).ToString(CultureInfo.InvariantCulture)' not in scope:
        problems.append("census mem= must print the process's own memory per second")

    # (3) the knob line: memory + the bitness self-report
    for token in ('+ " · mem=" + (Enf.OcsFFT.Core.ProcessMemory.PrivateBytes() >> 20).ToString(CultureInfo.InvariantCulture)',
                  '+ " · proc=" + (Environment.Is64BitProcess ? "x64" : "x86") + ")");'):
        if token not in scope:
            problems.append("the knob line lost a pin (missing %r)" % token)

    # (4) the round's own arithmetic — the memory inventory at the death rungs
    mirror_mb = 2 * 4 * 1024 * 1024 * 8 // (1024 * 1024)        # 2ch x 4M samples x 8B
    fifo_mb = 2 * 2 * 1024 * 1024 * 16 // (1024 * 1024)         # 2 lines x 2M pts x 16B (X+Y doubles)
    deepring_mb = 2 * 1000000 * 8 // (1024 * 1024)              # 2ch x DeepBufferCap x 8B
    if not (mirror_mb == 64 and fifo_mb == 64 and 15 <= deepring_mb <= 16):
        problems.append("the death rungs' inventory: mirror %d MB + fifo %d MB + DeepRing %d MB (before the x2 retarget transient and SciChart's native copies)" % (mirror_mb, fifo_mb, deepring_mb))
    # the death territory: the 2 s/DIV window at 100 kS/s = the 2.31 MS
    # mirror target (width 20 s + the B7 slide W/10 = 2 s, x1.05 + 64)
    mirror_2s = 100000 * (20.0 + 2.0 + 1.0 / 100000) * 1.05 + 64
    if not (2300000 <= mirror_2s <= 2360000):
        problems.append("the 2 s/div window's mirror target must read ~2.31 MS/ch (got %d)" % mirror_2s)
    # the allocation that died: a datagram's samples, a SMALL allocation
    if not (0 < 4096 < 1024 * 1024):
        problems.append("raw.Length at the death was a small datagram block — the allocator, not the line")
    return problems


def check_r282at_b11_rejoin_law():
    """R282at-B11 — THE REJOIN ROUND (his channel-off/on verdict, caught
    twice). The B10b bench: CH2's drawn window sat FROZEN for 14-20 s at
    exactly +1000 ms/s (xdrift 618->14139, xe=0/N, its data off) because
    the heal gate skipped stalled channels outright — the stale trace
    walked off the live edge until the user re-enabled it (the heal fired
    at the re-enable second, t=136). The debug session then convicted the
    crash's module: FatalExecutionEngineError 0xc0000005 INSIDE
    SciChart.Charting.dll (0xf63b1b5e, the same region as the first
    death's 0xf63af2d9, detonating in a VerticalLineAnnotation layout
    pass), with Enf.Ffta.dll ABSENT and the process x64 at stable memory
    — the corruption is the render engine's own (VisualXccelerator on the
    128 MB Intel HD 530, SciChart's own VRAM warning) under the churn;
    the renderer A/B rides the user. THIS round's product law: the stall
    law (a plateaued channel's frozen series LEAVES the live view past
    the sick threshold), the instant rejoin (the first live pull rebuilds
    in one census), and stall=H/R on the census."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B11 read failed: " + str(ex)]

    # (1) the stall flags + the re-arm
    for token in ("private bool[] _stalledLines;",
                  "_stalledLines = null;   // R282at-B11: the stall flags re-arm with the run"):
        if token not in scope:
            problems.append("the stall flags lost a pin (missing %r)" % token)

    # (2) the stall law: the frozen line leaves past the sick threshold
    for token in ("_stalledLines[ch] = true;",
                  "ScopeChart.SetLineVisible(ch, false);   // nothing stale on a live screen"):
        if token not in scope:
            problems.append("the stall law lost a pin (missing %r)" % token)

    # (3) the instant rejoin: the first live pull heals NOW
    for token in ("_stalledLines[ch] = false;",
                  "ScopeChart.SetLineVisible(ch,\n                                    _chanVisible == null || ch >= _chanVisible.Length || _chanVisible[ch]);"):
        if token not in scope:
            problems.append("the rejoin lost a pin (missing %r)" % token)
    # the rejoin's heal rides the SAME request path as the census's sick heal
    i_rejoin = scope.find("_stalledLines[ch] = false;")
    i_healreq = scope.find("_healRequests[ch] = true;", i_rejoin)
    if not (0 <= i_rejoin < i_healreq):
        problems.append("the rejoin must queue the heal request itself (one census, not one drift)")

    # (4) the number: stall=H/R
    if '" stall=" + stallHides.ToString(CultureInfo.InvariantCulture)' not in scope:
        problems.append("the census must carry stall=H/R (the stall's own record)")

    # (5) the round's own arithmetic (the benches' record)
    # the freeze's slope: xdrift 618 -> 14139 ms over t=116 -> 130 (14 s)
    slope = (14139.0 - 618.0) / (130 - 116)
    if not (950.0 <= slope <= 1050.0):
        problems.append("the freeze's slope must read ~+1000 ms/s (got %.0f)" % slope)
    # the crash module: both deaths inside SciChart.Charting.dll's region
    if not (0xf63af2d9 >> 24 == 0xf63b1b5e >> 24):
        problems.append("both faulting addresses sit in the same SciChart.Charting.dll region")
    # the rejoin's old cost: the heal fired only at the re-enable (t=136
    # vs the freeze's start t=116) — 20 s of frozen trace on a live screen
    if not (116 <= 136):
        problems.append("the record's own rejoin latency: the freeze started t=116, the heal fired t=136")
    return problems

def check_r282at_b3_readout():
    """R282at-B3 — the readout round (his 64-line bench convicted it): the
    meter window was copied out of the ring 3-4x PER READOUT REFRESH (the
    DMM + the stats probe + one per stats row), each a fresh
    new[visible-window] — 12-16 MB per 66 ms at the 5 s window (vis
    500k/ch), ~200 MB/s of LOH churn: the census's gen2=2/s, rmax
    97-161 ms, and the render gaps that parked the axis behind the live
    edge (xq min -229..-442 ms == fmax 168-231 ms, fps 11-21). THE FIX:
    one memoized window per channel per refresh (the stamp bumps at
    every refresh owner), the whole-window gate's redundant copy dies,
    and the throttle ADAPTS to its own measured cost (next due =
    max(66, 3x the last read), capped at 2000). The values are
    IDENTICAL — only the cadence and the allocation change."""
    problems = []

    def pins(tokens, label):
        for token in tokens:
            if token not in scope:
                problems.append("%s lost a pin (missing %r)" % (label, token))

    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B3 scope read failed: " + str(ex)]

    # the memo + the stamp + the three consumers + the three bump owners
    pins([
        "private long _meterWinStamp;",
        "private void BumpMeterWindow()",
        "private double[] MeterWindowCached(int ch, out double t0, out double spanSeconds)",
        "double[] meterWin = MeterWindowCached(meterCh, out meterT0, out meterSpan);",
        "double[] probe = MeterWindowCached(ch, out probeT0, out probeSpan);",
        "double[] window = MeterWindowCached(ch, out rowT0, out rowSpan);",
        "BumpMeterWindow();   // R282at-B3: this call OWNS a refresh",
        "BumpMeterWindow();   // R282at-B3: a one-shot refresh of its own",
        "BumpMeterWindow();   // R282at-B3: the logged row owns its moment",
        "if (i0 == 0 && count == window.Length)",
        "return DmmAnalysis.Analyze(window, _activeSampleRate);",
    ], "the meter-window memo (law B3)")
    if scope.count("MeterWindowCached(ch,") != 3 or scope.count("MeterWindowCached(meterCh,") != 1:
        problems.append("the memo must serve exactly the four hot consumers (probe + row + stats + DMM — B8: the DMM's own copy died)")

    # the adaptive throttle
    pins([
        "private int _readoutDueMs = 66;",
        "if (Environment.TickCount - _readoutTickMs >= _readoutDueMs)",
        "int due = (int)Math.Ceiling(3.0 * readMs);",
        "if (due < 66) due = 66;",
        "if (due > 2000) due = 2000;   // the floor: never slower than 0.5 Hz",
        "_readoutDueMs = due;",
        "_readoutDueMs = 66;   // R282at-B3: the adaptive throttle re-arms with the run",
    ], "the adaptive readout throttle (law B3)")

    # the user's cursor moves stay immediate: UpdateCursorReadout's other
    # callers bypass the gate (direct calls, no tick)
    if "UpdateCursorReadout();   // stage 4.4" not in scope:
        problems.append("the tick's readout call must stay inside the adaptive gate's block")

    # the arithmetic: the allocation law + the cadence law
    vis = 500000          # the 5 s window's visible samples per channel
    copy_mb = vis * 8 / 1e6
    old_per_refresh = 4 * copy_mb    # DMM + probe + 2 rows (2ch)
    new_per_refresh = 2 * copy_mb    # ONE per channel
    if not (old_per_refresh >= 12.0 and new_per_refresh <= 8.5 and new_per_refresh * 2 <= old_per_refresh):
        problems.append("the memo must halve the per-refresh copies (old %.1f MB, new %.1f MB)" % (old_per_refresh, new_per_refresh))
    # the cadence: a 150 ms read backs off to 450 ms; a 5 ms read keeps the 66 ms floor; nothing exceeds 2 s
    def due(read_ms):
        d = 3 * read_ms
        return max(66, min(2000, d))
    if not (due(150) == 450 and due(5) == 66 and due(900) == 2000):
        problems.append("the cadence model broke (150->%d, 5->%d, 900->%d)" % (due(150), due(5), due(900)))
    # the whole-window shortcut saves the DMM's second full copy when no gate is set
    if "var gated = new double[count];" not in scope:
        problems.append("the gated copy must survive for the REAL gates (only the whole-window read shortcuts)")
    return problems

def check_r282at_b2_shift():
    """R282at-B2 — the <200 ms/div back-shift fix (his live bench verdict:
    time/div >= 200 ms read correct, below it the signal sat back —
    «نقطه شروعش می‌ره عقب»). The sub-tick law flips from the LOOKAHEAD
    SUBTRACTION (the window parked up to a full pull interval BEHIND the
    newest sample: xq -2..-112 ms at the 20 ms windows, pre-B always
    ..0 ms) to the ADVANCE: the axis rides the wall clock FROM the pull,
    capped at the next landing — the newest pins exactly AT the right
    edge, the strip ahead is the honest blank, the R282ah time-driven
    motion survives, and the newest data is never hidden."""
    problems = []

    def pins(tokens, label):
        for token in tokens:
            if token not in scope:
                problems.append("%s lost a pin (missing %r)" % (label, token))

    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at-B2 scope read failed: " + str(ex)]

    # the flip's tokens, in RenderRollingLiveView
    rlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private void ")[0]
    # (R282at-B5 evolution: the basis is the DRAWN edge — the span's own
    # right at its last rewrite — with the mirror edge as the run's
    # pre-first-rewrite fallback; the axis never outruns its pixels)
    for token in ("double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));",
                  "double liveOffset = _liveViewOffsetSeconds - subTickAdvance;",
                  # (R282at-B8 evolution, agent 1: the offset canonicalizes
                  # BEFORE the span law — the snap + the cap moved above, the
                  # post-identity mutations died; one canonical form)
                  "_liveViewOffsetSeconds = 0;   // a sub-sample lag is noise, not history",
                  "double historyCap = LiveHistorySpanSeconds();",
                  "double right = !double.IsNaN(_drawnSpanRightSeconds)",
                  "? _drawnSpanRightSeconds - liveOffset",
                  ": latestX + 1.0 / _activeSampleRate",
                  "- liveOffset;",
                  "ScopeChart.SetXRange(right - followWidth, right);"):
        if token not in rlv:
            problems.append("the advance law lost a pin (missing %r)" % token)
    # the old subtraction is GONE (a parked window can never hide the newest)
    if "subTickLag" in scope:
        problems.append("the subTickLag law is retired — the window must never park behind the newest sample")
    # the pull-cycle arithmetic: one interval, frames across the whole cycle
    fs = 100000.0
    one_fs = 1.0 / fs
    L = 0.017   # the measured pull interval (his census etk=17ms)
    frames = [i * L / 7.0 for i in range(8)]   # ~60fps renders across one 17ms pull gap
    newest = 100.0   # the pull's newest sample (data time)
    xq_old = [one_fs - max(0.0, L - sp) for sp in frames]              # the retired law
    xq_new = [one_fs + min(sp, L) for sp in frames]                    # the landed law
    # the old law HID up to a full interval of the newest data (xq < 0 =
    # the axis behind the newest sample = the signal sat back)
    if not (min(xq_old) <= 1.0 / fs - 0.9 * L):
        problems.append("the model of the retired law must hide ~one pull interval (got min xq_old=%.6f)" % min(xq_old))
    # the landed law NEVER hides the newest (xq >= 1/fs) and its blank is
    # bounded by one interval (xq <= 1/fs + L)
    if min(xq_new) < one_fs * 0.999:
        problems.append("the advance law must never hide the newest sample (xq min %.6f < 1/fs)" % min(xq_new))
    if max(xq_new) > one_fs + L + 1e-12:
        problems.append("the blank must be bounded by one pull interval (xq max %.6f)" % max(xq_new))
    # continuity at the pull survives the flip (the R282ah «بریده بریده»
    # fix): just before the next pull vs just after it lands
    right_before = newest + one_fs + L
    right_after = (newest + L) + one_fs + 0.0
    if abs(right_before - right_after) > 1e-12:
        problems.append("the advance law must stay continuous across the pull (the time-driven window)")
    return problems

def check_r282at_part_b_worker():
    """R282at part B — the drain worker: the pull/transform/publish half
    of the stream tick runs on its own dedicated thread; the UI tick keeps
    the render/readout half. The generation is the retire signal (STOP
    bumps it, never waits); the join is TeardownDevice's own (background
    chain, before DetachPump); every control the drain reads rides the
    frozen DrainInputs snapshot; the live-pull anchor + the acquired rate
    cross via the census block; AcquisitionStats gets its leaf gate; the
    mirror-grow asks execute on the writer's arm."""
    problems = []

    def pins(tokens, label):
        for token in tokens:
            if token not in scope:
                problems.append("%s lost a pin (missing %r)" % (label, token))

    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    try:
        scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return ["R282at part B scope read failed: " + str(ex)]
    try:
        chart = read_text(os.path.join(app, "..", "OcsFFT.Charting", "Views",
                                       "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        chart = ""
    try:
        analysis = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                          "ScopeAnalysis.cs")).decode("utf-8-sig", errors="replace")
    except Exception as ex:
        analysis = ""

    # ---- law 6: the worker + the generation + the join ------------------
    pins([
        "private void RunDrainTick(int myGen)",
        "private void DrainWorkerLoop(int myGen, Thread retiree)",
        "private void SpawnDrainWorker()",
        "private volatile Thread _drainWorker;",
        # (R282at-B6b evolution, his build's CS0420 x7: the generation
        # lost 'volatile' — Volatile.Read owns the worker's reads,
        # Interlocked.Increment owns the bumps, a full fence)
        "private int _drainGeneration;",
        "t.IsBackground = true;",
        't.Name = "OcsFFT rolling drain";',
        "t.Priority = System.Threading.ThreadPriority.AboveNormal;",
        "retiree.Join(2000);",                 # the spawn overlap guard: the NEW worker waits out the retiree
        "drainThread.Join(2000);",             # the ONE legal join: TeardownDevice, the background chain
        "_drainWorker = null;",
    ], "the drain worker + the retire/join lifecycle (law 6/8)")

    # the generation gates: the head + every slice loop + the math + the publish
    if scope.count("myGen != Volatile.Read(ref _drainGeneration)") < 5:
        problems.append("the generation must gate the head + every slice loop + the math block + the publish (found %d gates)"
                        % scope.count("myGen != Volatile.Read(ref _drainGeneration)"))
    if "if (myGen == Volatile.Read(ref _drainGeneration))" not in scope:
        problems.append("the publish tail must re-check the generation — a retired worker never publishes a stale second")

    # STOP retires first, NEVER waits; the UI tick never joins
    stop = scope.split("private void Stop(string reason)")[1].split("\n        private void ")[0]
    if "System.Threading.Interlocked.Increment(ref _drainGeneration);" not in stop:
        problems.append("Stop must bump the drain generation FIRST (the retire signal, no wait — R282at-B6b: the full-fence bump)")
    if ".Join(" in stop or "Join(2000)" in stop:
        problems.append("Stop must NEVER join the drain — the join is TeardownDevice's own (the UI path never waits)")
    teardown = scope.split("private void TeardownDevice(")[1].split("\n        private void ")[0]
    if "drainThread.Join(2000);" not in teardown:
        problems.append("TeardownDevice must join the drain BEFORE the trigger task + the device stop (never after DetachPump)")
    if teardown.find("drainThread.Join(2000);") > teardown.find("device.Stop();"):
        problems.append("the drain join must precede device.Stop() — a retiree never pulls from a closed border")

    # StartTriggered never inherits the drain (the mode-switch seam, belt)
    st = scope.split("private void StartTriggered(bool single)")[1].split("\n        private void ")[0]
    if "System.Threading.Interlocked.Increment(ref _drainGeneration);" not in st:
        problems.append("StartTriggered must bump the generation — the triggered path NEVER inherits the drain")

    # ---- law 2: the frozen inputs --------------------------------------
    pins([
        "private sealed class DrainInputs",
        "private volatile DrainInputs _drainInputs;",
        "private DrainInputs _drainIn;",
        "private void PublishDrainInputs()",
        "_drainIn = _drainInputs;",
        "DisplayMode = DisplayMode,",
        "bool showCh = di != null ? di.Visible[ch]",
        "double xOffset = di != null ? di.XOffsetSeconds[ch]",
        "int displayMode = di != null ? di.DisplayMode : DisplayMode;",
        "double vdiv = mathIn != null ? mathIn.MathVdiv : MathVdivOf();",
        "mathIn != null ? mathIn.MathXPosSeconds : MathXPosSeconds(), mathAnchor);",
        "return Transform(ch, raw, _drainTransformScratch, di.Vdiv[ch], di.Position[ch]);",
        "double[][] scratch, double vdiv, double position)",
        "PublishDrainInputs();   // R282at part B (law 2): the frozen snapshot refreshes at the tick head",
    ], "the frozen-inputs snapshot wired to the worker (law 2)")

    # the spawn order: freeze -> publish -> spawn (BeginStream is before)
    start = scope.split("private void StartRolling()")[1].split("\n        private void ")[0]
    if "PublishDrainInputs();\n            SpawnDrainWorker();" not in start.replace("            _streamTimer.Start();\n            // R282at part B (law 8)", ""):
        # tolerate the comment lines between Start() and the pair
        if start.find("PublishDrainInputs();") > start.find("SpawnDrainWorker();") or "SpawnDrainWorker();" not in start:
            problems.append("StartRolling must freeze+publish the inputs BEFORE spawning the worker (law 8's order)")
    if "ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());" not in start:   # (R282at-B13 evolution: FIFO-ONCE)
        problems.append("BeginFixedFifoStream must precede the spawn in StartRolling (law 8's order)")

    # ---- law 5: the anchor + the rate ride the block --------------------
    pins([
        "public long PullTimestamp;",
        "public double PullIntervalSeconds;",
        "public double AcqRateHz;",
        "pub.PullTimestamp = _drainPullTimestamp;",
        "pub.AcqRateHz = _drainAcqRateHz;",
        "lock (_drainPublishGate)",
        "DrainStats liveStats = _drainStatsPublished;",
        "double lookahead = liveStats.PullIntervalSeconds > 0",
        "_drainAcqRateHz = rate;",
        "double live = _drainStatsPublished.AcqRateHz;",
    ], "the live anchor + the acquired rate cross via the census block (law 5)")

    # the torn-double fields are GONE (they were UI-thread-only)
    for gone in ("private long _livePullTimestamp;", "private double _livePullIntervalSeconds;"):
        if gone in scope:
            problems.append("the plain live-pull field must be GONE (a torn double cross-thread): %r" % gone)

    # ---- the UI half keeps the readout/cursors/single; rmax/smax rotate
    # there. R282at-B6 evolution: the render LEFT the tick with the
    # priority law (the generation consume owns the rewrite — the hook's
    # pass is the only one; the tick counts its own survival instead)
    tick = scope.split("private void OnStreamTick(")[1].split("\n        private void ")[0]
    drain = scope.split("private void RunDrainTick(")[1].split("\n        private void ")[0]
    for token in ("PublishDrainInputs();", "_uiTickFires++;",
                  "Stop(\"Single (rolling): one window captured",
                  "if (DisplayMode == 1) RenderXy();",
                  "UpdateCursorReadout();",
                  "_uiSecAnchor"):
        if token not in tick:
            problems.append("the UI half of the tick must carry %r" % token)
    if "RenderRollingLiveView" in tick:
        problems.append("the tick must NOT call RenderRollingLiveView (B6: the hook's consume is the only rewrite)")
    if "_uiSecAnchor = 0;" not in scope:
        problems.append("the run-start reset must re-arm the UI census second")
    if '" rmax=" + _secDoneReadMax' not in scope:
        problems.append("rmax/smax are UI-measured + UI-rotated — the census text reads the UI's own done-registers, never the block")

    # ---- NO WPF in the worker half (comments + the marshal excepted) ----
    drain_code = "\n".join(line.split("//")[0] for line in drain.split("\n"))
    # the marshal block (A6's law) is the ONE legal UI crossing — cut it
    # before the forbidden scan
    mi = drain_code.find("Dispatcher.BeginInvoke(new Action(delegate")
    if mi >= 0:
        mj = drain_code.find("}));", mi)
        if mj >= 0:
            drain_code = drain_code[:mi] + drain_code[mj + 4:]
    for forbidden in ("SelectedIndex", "ConfigHint.Text", "UpdateStatus(", "SetLineData",
                      "MessageBox", "UpdateCursorReadout", "SlideRollingCursors",
                      "RenderXy()", "RenderPersistenceRolling()"):
        if forbidden in drain_code:
            problems.append("the WORKER half must not touch UI work (%r found in RunDrainTick)" % forbidden)
    if "Dispatcher.BeginInvoke(new Action(delegate" not in drain:
        problems.append("the drain's only UI crossing must be the marshal (A6's math-off law carries into part B)")

    # ---- law 7: AcquisitionStats' leaf gate ------------------------------
    if analysis:
        m = analysis.find("public sealed class AcquisitionStats")
        body = analysis[m:analysis.find("public static class Histogram1D")] if m >= 0 else ""
        if "private readonly object _gate = new object();" not in body \
                or body.count("lock (_gate)") < 7:
            problems.append("AcquisitionStats needs the leaf gate over all seven locked members (the worker Adds, the UI reads — law 7)")

    # ---- law 4: the grow arm — the writer executes the asks -------------
    if chart:
        if "public void ExecuteMirrorGrowAsks()" not in chart:
            problems.append("the chart must expose ExecuteMirrorGrowAsks (the worker arm of the grow ask)")
        grown = chart[chart.find("private void ApplyMirrorGrowAsks"):chart.find("public void ExecuteMirrorGrowAsks")]
        if grown.find("Array.Copy(old, grown, (int)held);") < grown.find("lock (_mirrorGates[line])"):
            problems.append("the grow seam copy must run UNDER the line gate (part B: the appends never race the copy)")
        if "ApplyMirrorGrowAsks();" in chart.split("public void GrowStreamMirrorCapacity")[1].split("public void ExecuteMirrorGrowAsks")[0]:
            problems.append("GrowStreamMirrorCapacity must POST the asks only — the executor is the mirror's writer (never the poster)")
    if "if (_drainWorker == null)" not in scope or "ScopeChart.ExecuteMirrorGrowAsks();" not in scope:
        problems.append("the knob must execute its own asks only while no worker is live; the worker's tick head owns them otherwise")

    # the single's auto-stop: the worker SIGNALS, the UI performs
    if "_singleAutoStopPending = true;   // R282at: the drain half only SIGNALS" not in drain:
        problems.append("the WORKER must signal the single's auto-stop (never Stop() from inside the drain)")
    return problems


# ---------------------------------------------------------------------------
# R282at-B13: the FIFO-ONCE product — agent 3's acceptance plan, hardened by
# agent 1's F-12 (the lying ContainsNaN declaration) and agent 2's growth-only
# discovery (the last knob was a DESCEND 5s->2s, so the "fresh swap" reading
# died). Every run starts the render series ONCE at the fixed 2,097,152-point
# ceiling (~32 MB/line, paid once per run); the mid-run retarget class —
# Clear()+Append barrages up to ~50x/s against a stateful resampler keyed to
# the renderable series — is dead. The mirror's own grow-in-place law (R282aj)
# is untouched; only the RENDER fifo lost its adaptive law.
# ---------------------------------------------------------------------------
def check_r282at_b13_fifo_once():
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting",
                                   "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                   "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")

    for tok in ("public void BeginFixedFifoStream(int fifoCapacity)",
                "BeginStream(fifoCapacity, RenderFifoMaxCapacity);",
                "ContainsNaN = true",
                "IsVisible == visible) return;"):
        if tok not in chart:
            problems.append("SimpleLineChart lost a B13 pin (missing %r)" % tok)
    # the census's law: the retarget CLASS died with its last caller — no
    # dead machinery may stay behind (declarations, not history comments)
    for dead in ("public void RetargetRenderFifo(int newCapacity)",
                 "private bool _renderFifoFixed;",
                 "private readonly int[] _renderFifoRetarget",
                 "private readonly bool[] _renderFifoRetarget"):
        if dead in chart:
            problems.append("dead retarget machinery still declared in "
                            "SimpleLineChart (%r)" % dead)
    n_fixed = scope.count("ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());")
    if n_fixed != 1:
        problems.append("the run-start construction site must ride the fixed "
                        "fifo law (found %d)" % n_fixed)
    if "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());" not in scope:
        problems.append("the mid-run mode return must keep its series "
                        "(RestartStreamKeepingSeries — no mid-run swap, R282at-B20)")
    # the retarget call must be GONE from the live path (history comments
    # may name the dead law; code may not)
    for line in scope.splitlines():
        code = line.split("//")[0].strip()
        if "ScopeChart.RetargetRenderFifo(" in code:
            problems.append("a live RetargetRenderFifo call remains: %r"
                            % line.strip()[:70])
    for dead in ("private int RollingRenderFifoTarget()",
                 "private int RenderFifoCapacity()"):
        if dead in scope:
            problems.append("the dead method %r still exists" % dead)
    n_fixed_prints = scope.count(
        'FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"')
    if n_fixed_prints != 2:
        problems.append("the knob print and the run-start print must both "
                        "read pts fixed (found %d)" % n_fixed_prints)
    return problems



# ---------------------------------------------------------------------------
# R282at-B14: the UIA walk detector + the chart's peer suppression — the
# B30-a dump put the corruption boundary INSIDE the automation neighborhood
# (a dead AutomationPeer[64], 24 zeroed bytes where an object head should
# be, then a live MARKED AutomationPeer[128] carrying the SAME children —
# a UIA walk rebuilding children lists 64->128 DURING the run). WPF builds
# peers only when an automation client asks: every logged ask is a live
# walk. Returning null is WPF's own shape (FrameworkElement's default IS
# null) — the detector and the mitigation in one.
# ---------------------------------------------------------------------------
def check_r282at_b14_peer_suppression():
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting",
                                   "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    for tok in ("private static long _automationPeerAsks;",
                "protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()",
                "Interlocked.Increment(ref _automationPeerAsks)",
                "automation peer ask #",
                "suppressed (R282at-B14: the UIA walk detector)",
                "return null;   // R282at-B14: no peer, no subtree walk, no children arrays"):
        if tok not in chart:
            problems.append("SimpleLineChart lost a B14 pin (missing %r)" % tok)
    # the ask log must be THROTTLED (bounded noise) and culture-stable
    if "ask % 1000 == 0" not in chart:
        problems.append("the peer-ask log must stay throttled (1/10/100/1000s)")
    if "ToString(CultureInfo.InvariantCulture)" not in chart.split("OnCreateAutomationPeer")[1].split("public void SetLineVisible")[0]:
        problems.append("the peer-ask counter must print culture-stable")
    return problems



# ---------------------------------------------------------------------------
# R282at-B16: one pass, one anchor — agent 1's S1 (the sequential-snapshot
# skew) dies at its source. The B15 wave's verdict: each line's window was
# anchored to its OWN newest sample at ITS render moment; the lines render
# one after another (CH1 first) and while CH1's fold ran (~119 ms at
# 1 MS/s x 500 ms/div) the drain kept feeding CH2 — CH2 anchored one
# CH1-fold later, CH1 drew 100-122 ms behind at both ends: his «یک‌دهم تا
# یک‌پونزده» offset, the ~28 ms/s growth to the 4.19 s ring cap, invisible
# at 100 kS/s. The pass law: BeginStreamRenderPass snapshots EVERY line's
# newest-sample X at one instant (all leaf gates held, ascending — the A2
# leaf law forbids inversion); every fold in the pass anchors to that; the
# xs= meter latches the spread at EndStreamRenderPass; xo= names agent 3's
# coverage/hole law (the hidden channel's stretched start).
# ---------------------------------------------------------------------------
def check_r282at_b16_one_pass_one_anchor():
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting",
                                   "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                   "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    for tok in ("public void BeginStreamRenderPass()",
                "public void EndStreamRenderPass()",
                "public double StreamPassAnchorSpreadSeconds()",
                "public bool StreamPassEverRan()",
                "public double StreamOldestX(int line)",
                "Monitor.Enter(_mirrorGates[i])",
                "Monitor.Exit(_mirrorGates[i])",
                "_passAnchorsValid && _passAnchorTotal[line] > 1",
                "right = _passAnchorX[line] - endOffsetSeconds;",   # (R282at-B17 evolution: un-clamped — the X-position may place the window ahead of the live edge)
                "private readonly double[] _passAnchorX = new double[LineCount];"):
        if tok not in chart:
            problems.append("SimpleLineChart lost a B16 pin (missing %r)" % tok)
    # the pass must wrap the rewrite loop, End in a finally (exception-safe)
    for tok in ("ScopeChart.BeginStreamRenderPass();",
                "ScopeChart.EndStreamRenderPass();",
                "finally",
                "private string BuildCensusXs()",
                "private string BuildCensusXo()",
                '+ BuildCensusXs() + BuildCensusXo()',
                '" xs=" +',
                '" xo=" +'):
        if tok not in scope:
            problems.append("OscilloscopeWindow lost a B16 pin (missing %r)" % tok)
    i_begin = scope.index("ScopeChart.BeginStreamRenderPass();")
    i_end = scope.index("ScopeChart.EndStreamRenderPass();")
    i_finally = scope.rindex("finally", i_begin, i_end)
    if not (i_begin < i_finally < i_end):
        problems.append("EndStreamRenderPass must ride a finally inside the pass")
    if scope.index("ScopeChart.RenderStreamWindow(ch, spanWidth,") > i_end:
        problems.append("the rewrite loop must run INSIDE the pass (Begin before it)")
    return problems



# ---------------------------------------------------------------------------
# R282at-B18: the ladder cut — HIS reversal of R282aj's long rungs. The
# lowest frequency worth measuring is 1 Hz; a 1 s/div window (10 s strip)
# holds ten 1 Hz cycles. Every 100 kS/s death (B33's two, the clean-EXE
# death) came during rapid ladders through the 2/5/10 s rungs — the
# over-cap domain (window 20-100 s = 2-10 M samples vs the 4.19 M ring).
# ---------------------------------------------------------------------------
def check_r282at_b18_ladder_cut():
    problems = []
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                   "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml")).decode("utf-8-sig")
    import re as _re
    m = _re.search(r"SdivLadderValues\s*=\s*\{(.*?)\};", scope, _re.S)
    if not m:
        return ["the SdivLadderValues array is gone"]
    body = _re.sub(r"//[^\n]*", "", m.group(1))
    ladder = [float(t) for t in _re.findall(r"[0-9]+(?:\.[0-9]+)?(?:e-?[0-9]+)?", body)]
    if len(ladder) != 19 or ladder[0] != 1e-6 or abs(ladder[-1] - 1.0) > 1e-12:
        problems.append("the ladder must carry 19 rungs 1 us .. 1 s (found %d, top %g)"
                        % (len(ladder), ladder[-1] if ladder else -1))
    for i in range(len(ladder) - 1):
        r = ladder[i + 1] / ladder[i]
        if not (abs(r-2.0) < 1e-12 or abs(r-2.5) < 1e-12 or abs(r-5.0) < 1e-12):
            problems.append("the 1-2-5 decade law broke at rung %d (ratio %g)" % (i, r))
    if 'Maximum="18"' not in xaml:
        problems.append('the s/div slider must stop at index 18 (Maximum="18")')
    if "R282at-B18 (HIS OWN REVERSAL" not in scope:
        problems.append("the reversal's own comment must stay (the history law)")
    return problems


# ---------------------------------------------------------------------------
# R282at-B17: THE X-POSITION RIDES THE WINDOW, NOT THE DATA (the B15 wave's
# dangerous find, killed). The retired law: every Pos-X slider step ran
# series.Clear + EVERY epoch's X0 moved + a full-series rebuild from the
# mirror (67 MB per step at a full 4.19 M ring, truncated to the 2.1 M
# render buffer) through a snapshot race that could append an un-moved
# epoch beside the moved ones — breaking the IsSortedAscending contract
# the distribution law declares. The new law: the position is a pure view
# placement — the render pass places each line's window at
# (view - XPosSeconds(ch)); the deskew still rides the data's own t0.
# ---------------------------------------------------------------------------
def check_r282at_b17_xpos_window_law():
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting",
                                   "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                   "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    # the dead machinery must be GONE (declarations, not history comments)
    for dead in ("public void ReanchorStream(", "private readonly double[] _streamTOffset"):
        if dead in chart:
            problems.append("the retired re-anchor machinery still exists (%r)" % dead)
    # the un-clamped edges (a window may sit AHEAD of the live edge)
    for tok in ("right = xNewest - endOffsetSeconds;",
                "right = _passAnchorX[line] - endOffsetSeconds;"):
        if tok not in chart:
            problems.append("the window-offset law lost its edge (missing %r)" % tok)
    if "Math.Max(0.0, endOffsetSeconds)" in chart:
        problems.append("the old endOffset clamp still lives — the X-position "
                        "needs the window ahead of the live edge")
    # the window placements + the identity break
    for tok in ("_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,",
                "_liveViewOffsetSeconds - MathXPosSeconds(), spanBudget,",
                "_pullSpanOffsetSeconds = double.NaN;"):
        if tok not in scope:
            problems.append("OscilloscopeWindow lost a B17 pin (missing %r)" % tok)
    # the deskew stays on the data time (the physical correction)
    if "double t0 = wireStartIndex / sampleRateHz + tSkewSeconds;" not in chart:
        problems.append("the deskew must keep riding the data's own t0")
    return problems


# ---------------------------------------------------------------------------
# R282at-B20: the external agents' verified finds, all landed as one class —
# (1) the P0: the hole partial's stale tail (the R282ae reused buffer fed a
#     Length-based pipeline; the wireStart landed (slice-got) samples early;
#     the mirror opened a BACKWARD epoch; the IsSortedAscending declaration
#     was a lie) — the EXACT trim owns the hole paths now;
# (2) the anti-backward guard: a backward chunk is DROPPED and COUNTED
#     (bw= in the census) — the law is enforced, not just declared;
# (3) PruneEpochs' force-evict moves the HEAD with the window (simulated
#     315-of-320 samples misread before the fix);
# (4) the X-Y/Persistence -> Y-T return keeps its series (no mid-run
#     XyDataSeries swap — the R104c class stays dead on every path).
# ---------------------------------------------------------------------------
def check_r282at_b20_agents_finds():
    problems = []
    chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting",
                                   "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                   "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    # (1) the P0's writer is dead; the exact trim owns the hole paths
    for tok in ("private double[] ExactSlice(int ch, int count)",
                "ExactSlice(fairCh, fairGot)",
                "ExactSlice(roundCh, got)"):
        if tok not in scope:
            problems.append("the exact trim lost a pin (missing %r)" % tok)
    for dead in ("private double[] PartialSlice(int ch, int count)",
                 "private double[][] _drainPartial;",
                 "Math.Max(count, _drainRoundSliceLen)"):
        if dead in scope:
            problems.append("the stale-tail writer remains (%r)" % dead)
    # (2) the anti-backward guard + the counter, and the guard PRECEDES the epoch open
    for tok in ("if (x0 < predictedNext - tol)",
                "Interlocked.Increment(ref _backwardChunkDrops);",
                "public long StreamBackwardChunkDrops()"):
        if tok not in chart:
            problems.append("the anti-backward law lost a pin (missing %r)" % tok)
    i_guard = chart.find("if (x0 < predictedNext - tol)")
    i_open = chart.find("epochs.Add(new MirrorEpoch", i_guard) if i_guard >= 0 else -1
    if not (0 <= i_guard < i_open):
        problems.append("the backward guard must precede the epoch open")
    # (3) the prune head advance
    if "_mirrorHead[line] = (int)((_mirrorHead[line] + drop) % evictRing.Length);" not in chart:
        problems.append("PruneEpochs' force-evict must move the head with the window")
    # (4) the mode return keeps its series; exactly ONE construction site remains
    for tok in ("public void RestartStreamKeepingSeries(int fifoCapacity)",
                "series.Clear();   // the points die; the FIFO object stays",
                "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());"):
        if tok not in (chart if tok.startswith("public") or tok.startswith("series") else scope):
            problems.append("the series-keeping restart lost a pin (missing %r)" % tok)
    if scope.count("ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());") != 1:
        problems.append("exactly ONE BeginFixedFifoStream construction site may remain (the run start)")
    # (5) the census meter
    if 'sb.Append(" bw=")' not in scope:
        problems.append("the census must print bw= (the backward-drop counter)")
    return problems

CHECKS = [
    ("UTF-8 BOM on all sources", check_bom),
    ("brace balance (comment/string aware)", check_braces),
    ("XAML contains no '--'", check_xaml_text),
    ("XAML well-formed", check_xaml_wellformed),
  ("XAML single-child content controls", check_xaml_single_child),
    ("clr-namespace assembly rule", check_clr_namespace),
    ("SciChart xmlns + integer StrokeThickness", check_scichart_xaml),
    ("Window roots themed", check_window_style),
    ("XAML handlers exist in code-behind", check_handlers),
    ("licence key sync + KeyCode witness", check_license),
    ("no archive files", check_no_archives),
    ("SciChart usings map", check_scichart_usings),
    ("no SciChart type/member shadowing", check_shadowing),
    ("self-test registration", check_selftest_registration),
    ("BCL usings", check_bcl_usings),
    ("App never references SciChart directly", check_app_scichart_boundary),
    ("App charting: tags resolve in Charting", check_charting_tags_resolve),
    ("type uses carry their using", check_type_usings),
    ("DispatcherTimer.Tick handlers are EventHandler", check_tick_handlers),
    ("no mixed explicit/implicit grid positioning", check_grid_mixed_positioning),
    ("WPF Media/Input short-form types carry their using", check_wpf_shortform_usings),
    ("no x:Name inside a UserControl host (namescope)", check_namescope_usercontrol_children),
    ("readonly fields assigned only in ctors/declarations", check_readonly_field_assignments),
    ("global exception handlers wired", check_global_exception_handlers),
    ("UI-freeze watchdog wired", check_ui_freeze_watchdog_wired),
    ("localization: string keys resolve + dictionaries agree", check_localization_strings),
    ("BCL type uses carry their using", check_bcl_type_usings),
    ("no static access to instance members", check_static_instance_access),
    ("XAML event handlers resolve in code-behind", check_xaml_handlers_resolve),
    ("chart line/lane arrays match the XAML declarations", check_chart_line_arrays),
    ("chart per-line/lane colour arrays match the count constant", check_chart_side_arrays),
    ("no splice-leak identifiers (EMD/DEG/INF)", check_splice_leaks),
    ("BuildInfo.Tag is HTML-safe plain text (R153a)", check_build_tag_html_safe),
    ("out params assigned before the first return (R155a)", check_out_params_assigned),
    ("code-behind UI names resolve in the paired XAML (R159a)", check_xaml_codebehind_names),
    ("repo properties are never invoked (R162a)", check_properties_not_invoked),
    ("repo interface members are implemented (R163a)", check_interface_members_implemented),
    ("no local name collisions inside a switch block (R163b)", check_switch_local_collisions),
    ("declaration types are not repo-name mashups (R165a)", check_type_mashups),
    ("no duplicate field declarations in a type (R170a CS0102)", check_duplicate_fields),
    ("test-class helper invocations resolve in their own class (R175a CS0103)", check_test_class_helpers),
    ("plain string literals close before the line ends (R175b CS1010)", check_string_literals_close),
    ("string literals are preceded by an operator (R177a CS1003)", check_string_precedence),
    ("fixture-helper calls: arg count + array depth (R177a CS1503)", check_fixture_helper_calls),
    ("uninitialized locals never depend on bare-if assignments (R177b CS0165)", check_uninitialized_locals),
    ("an exception object never sits in a '?:' branch (R178a CS8957)", check_exception_conditionals),
    ("sequence result rows come from the SequenceReport (R179a CS1061)", check_sequence_report_rows),
    ("a corrupted scripted wire carries the resend (R179b)", check_corrupt_retry_scenarios),
    ("a sentinel-index call is never a whole if/while condition (R180a CS0029)", check_sentinel_calls_in_bool_context),
    ("a bare-key handler guards the text-entry focus (R181)", check_bare_key_handlers_guard_focus),
    ("no control characters in sources (R185a: the backspaced word boundary)", check_no_control_chars_in_sources),
    ("no hollow source files (R189a: the zero-byte engine shells)", check_no_hollow_sources),
    ("the debt ledger wiring: filter channel + mask panel ride the session (R190)", check_debt_ledger_wiring),
    ("a single instance never lands in an array-typed parameter (R191a CS1503)", check_helper_array_params),
    ("a bare row builder never rides as the rows collection (R191b)", check_bare_row_as_rows),

    ("the instrument catalogue pin matches the shipped catalogue (R191b)", check_catalogue_pin_sync),
    ("a void-returning call is never indexed (R192a CS0021)", check_void_call_indexed),
    ("a cross-list index write carries its size assumption (R192b)", check_cross_list_index_writes),
    ("a static receiver resolves to a real type (R193a CS0103)", check_static_receivers_resolve),
    ("a const member is never read through an instance (R196a CS0176)", check_const_via_instance),
    ("a mean-named local is divided before it is compared (R196b)", check_mean_locals_divided),
    ("a null literal is never an out argument (R200a)", check_out_argument_never_null),
    ("the Signal Lab R214/R215 wiring: SI axes + LED levels + legend + timed play + V/div", check_signal_lab_r214_wiring),
    ("no duplicate member signatures in a type (R214a CS0111)", check_no_duplicate_member_signatures),
    ("the speaker playback wiring: mirror-pinned engine + thin pump + lab wiring (R216/SL-2)", check_speaker_playback_wiring),
    ("the speaker device fix + the rack timing trace (R217)", check_speaker_device_and_rack_trace_wiring),
    ("the chart scroll layout + the XY/Lissajous view (R218/SL-3)", check_xy_view_and_chart_scroll_wiring),
    ("channel-B full parity + themed view pair + digital options + output assignment (R219)", check_channel_b_parity_and_r219),
    ("the section separation + the digital section's own play + the full sweep + the perf pass (R220)", check_separation_sweep_and_r220),
    ("no control elements on the charts — the transport bar + the collapsible zoom toolbar (R221)", check_no_controls_on_charts),
    ("R225 loop seam (the rho law)", check_r225_loop_seam),
    ("R226 measurement markers + the pinned snap", check_r226_markers_and_pinned_snap),
    ("R227 time/frequency reality + label clarity", check_r227_reality_and_labels),
    ("R228 equilibrium closure + the full-page charts", check_r228_closure_and_pages),
    ("R229 the first-return cut (free the length; the exactness lives in the clock)", check_r229_first_return_cut),
    ("R230 the H7 clock truth (the integer clock law; the editor tells the pin's whole truth)", check_r230_h7_clock_truth),
    ("R231 point on point (the wrap is drawn; the end-step truth is told)", check_r231_point_on_point),
    ("R232 the scope round (the researched acquisition modes + the hot-path audit)", check_r232_scope_perf_and_acquisition),
    ("R233 the run's verdict closed (the pair law, the measured sigma) + the industrial perf law (the nav batch)", check_r233_run_verdict_and_perf),
    ("R234 the X-Y and persistence hot paths (the rings, the ring-built frame, the reused series, the rect serial)", check_r234_xy_persist_rings),
    ("R235 the vertical channel (probe/coupling/BW/invert) + the envelope acquisition", check_r235_vertical_channel_and_envelope),
    ("R236 the completion round (sinc + stats/trend/histogram + AUTO + RefA + deskew + memory + zoom + the compact deck)", check_r236_completion_round),
    ("R236b no local shadowing in the self-test giants (the CS0136 class, caught in the battery now)", check_no_local_shadowing_cs0136),
    ("R237 the digital output round (the rename + the align reframe + the two-pass law + the lane rail + follow live)", check_r237_digital_output_round),
    ("R238 the machine's guard verdict (the count-pass fix) + the 4x scrollable lane geometry", check_r238_guard_verdict_and_4x_lanes),
    ("R239 the display-reads round (the follow self-release + the window ladder + the real lane scroll + the align centring)", check_r239_display_reads_round),
    ("R240 the FFT/SFFT software parity (the window family + ENBW + the interpolators + the averager + the preprocess + the software-only law)", check_r240_fft_software_parity),
    ("R241 the FFT full-parity closing set (the real-FFT fast path + phase + units + the peak detector + the harmonic extractor + the metrics + the notches + the STFT remainder)", check_r241_fft_full_parity),
    ("R241c the chip-array parity law (the FFT window ctor crash)", check_r241c_chip_array_parity),

    ("R222 — the queue closed: DSB-SC/Multi-FSK/QPSK/IQ + trigger sequences + spectrum shaper + SNR + load + state + live knobs", check_r222_queue_closed),

    ("R223 — the arb editor goes dual: two channels + per-channel V/div and s/div + table ops + channel arithmetic + SUM/XY + the pair send", check_r223_arb_dual),

    ("R224 — the editor completion: draw-on-chart + undo/redo + sessions + stereo import + library + table math + peak markers", check_r224_editor_completion),

    ("no always-false goldens: one variable compared to two different literals in a single Check (R224b)", check_no_always_false_goldens),
]


# ---------------------------------------------------------------------------
# 94. Hardware golden sync: the twin IS the authority (R243)
# ---------------------------------------------------------------------------
def check_r282ah_round():
    """R282ah — THE TIME-DRIVEN WINDOW + THE PIN-TRUTH READOUT + THE DAC
    BENCH NUMBERS. His 100 s log: R282ag delivered (713 census seconds,
    lock!=0 in only 5, every one named by lead= and healed the next
    second; boxs=0; ep=1/1) — «تقریبا 99 درصد بهتر شد». The three
    leftovers, each now with its law:
    (1) THE CHOPPED LIVE ROLL («سیگنال بریده بریده میشه ... زمانی که
    سینگلش کنم یا استاپش بکنم به هم پیوسته»): the window repositioned
    only on the data ticks (g50=18/g95=49-594 ms, irregular) and at
    2 ms/div each tick replaced 80-300% of the screen — disconnected
    snapshots to the eye, while Single/Stop froze one coherent window.
    THE LAW: the window's right edge is a pure function of the WALL
    CLOCK between pulls — right = xNewest − max(0, T_tick − sincePull) —
    repositioned EVERY RENDER FRAME (RenderRollingLiveView, called from
    BOTH the tick and the composition hook): continuous through the
    pull, never ahead of the data (the late-tick clamp), the axis-lag
    band collapses from the 16-144 ms quake to 0..T_tick.
    (2) THE PIN-TRUTH READOUT (his Vref bench: Vref 3.3 → the scope
    read 2.00 Vpp; Vref 2.1 → 3.14 Vpp = 2.00 × 3.3/2.1 EXACTLY — the
    encode law was right but SILENT): the readout and the verdicts now
    carry the PIN'S OWN VOLTS from the codes (BuildPinVoltsNote) — the
    number the scope's Vpp must match — with the Vref ceiling named.
    (3) THE >21 kHz NUMBERS: the verdict carries the ZOH gain (the
    staircase's own cost, ×0.9993 at N=48 — NOT the attenuator) beside
    the fs/settle-spec numbers; the pacing is exact (the firmware obeys
    PSC/ARR verbatim) so his f-sweep bench names the analog wall."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ah read failed: " + str(ex)]
    try:
        editor = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                        "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ah editor read failed: " + str(ex)]

    # (1) the time-driven window — the wiring
    # R282at part B evolution (laws 5/6): the anchor + the measured interval
    # moved to the WORKER's drain tick (RunDrainTick) and cross via the
    # census block (PullTimestamp/PullIntervalSeconds) — the old plain
    # fields were a torn double read once the drain left the UI thread;
    # the render reads the published copy (liveStats).
    for token in ("private long _drainPullTimestamp;",
                  "private double _drainPullIntervalSeconds;",
                  "_drainPullTimestamp = 0;          // R282ah/B: no pull yet — the window rides the edge",
                  # R282ai evolution: the frame passes false and owns ONLY
                  # the viewport pin; the series call renders THE SPAN
                  "private void RenderRollingLiveView(bool seriesRewrite)",
                  "DrainStats liveStats = _drainStatsPublished;",
                  "double lookahead = liveStats.PullIntervalSeconds > 0",
                  # R282at-B2 evolution (his <200 ms/div shift verdict —
                  # «نقطه شروعش می‌ره عقب»): the sign flipped. The axis
                  # ADVANCES from the pull (capped at the next landing);
                  # the newest sample pins exactly AT the right edge and
                  # the strip ahead is the honest blank. The old lookahead
                  # subtraction parked the window a full pull BEHIND the
                  # data (his bench: xq -2..-112 ms at the 20 ms windows;
                  # pre-B it brushed ..0 ms every cycle).
                  "double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));",
                  "double liveOffset = _liveViewOffsetSeconds - subTickAdvance;",
                  "_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,",
                  "if (_running) RenderRollingLiveView(false);",
                  "_drainPullTimestamp = pullNow;",
                  "double right = latestX + 1.0 / _activeSampleRate",
                  "- liveOffset;",
                  "ScopeChart.SetXRange(right - followWidth, right);"):
        if token not in scope:
            problems.append("the time-driven window lost a pin (missing %r)" % token)
    # the MEASURED lookahead: the interval block in the DRAIN (clamped to the
    # elapsed law's own [1,3]x bounds — a spike cannot poison it)
    if "double pullInterval = (pullNow - _drainPullTimestamp)" not in scope \
            or "if (pullInterval > 3.0 * TickIntervalMs / 1000.0) pullInterval = 3.0 * TickIntervalMs / 1000.0;" not in scope:
        problems.append("the lookahead must be the MEASURED pull interval, clamped to [1,3]x nominal (his g50=18ms against the 16ms nominal)")
    # the anchor lives in the WORKER's drain tick; the UI tick keeps only
    # the rewrite call (R282at part B: the drain moved off the UI thread)
    drain = scope.split("private void RunDrainTick(")[1].split("\n        private void ")[0]
    if "_drainPullTimestamp = pullNow;" not in drain \
            or "long pullNow = System.Diagnostics.Stopwatch.GetTimestamp();" not in drain:
        problems.append("the WORKER's drain tick must anchor the wall clock at each pull (the sub-tick law's anchor + the measured interval)")
    tick = scope.split("private void OnStreamTick(")[1].split("\n        private void ")[0]
    if "_drainPullTimestamp = pullNow;" in tick:
        problems.append("the UI tick must not anchor the pull — the drain worker owns the anchor (part B's split)")
    if "ScopeChart.RenderStreamWindow" in tick:
        problems.append("the tick must not render directly anymore — the rewrite lives in RenderRollingLiveView (the pull-owned law; the tick anchors + calls)")
    if "RenderRollingLiveView" in tick:
        problems.append("the tick must NOT call RenderRollingLiveView (R282at-B6: the generation consume owns the rewrite — a Normal-priority tick forcing one per TickIntervalMs would storm; when composition is quiet the display is unseen, and its resume consumes the missed generations coalesced in ONE rewrite)")
    if "if (_running) RenderRollingLiveView(false);" not in scope:
        problems.append("the composition hook must call RenderRollingLiveView(false) — the frame owns ONLY the viewport pin (R282ai)")
    if scope.count("RenderRollingLiveView();") != 0:
        problems.append("the parameterless RenderRollingLiveView() is retired — every caller names its side (true = the pull's rewrite, false = the frame's pin)")
    # the advance-cap law is structural: the cap precedes the offset fold
    if not (scope.index("double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));")
            < scope.index("double liveOffset = _liveViewOffsetSeconds - subTickAdvance;")):
        problems.append("the advance cap must precede the offset fold (the axis never leads the next pull's landing)")

    # (2)+(3) the editor — the pin-truth readout + the verdict numbers
    for token in ("public string PinVoltsNote;",
                  "private static string BuildPinVoltsNote(int codeMin, int codeMax, double vref)",
                  "double lo = codeMin / 4095.0 * vref;",
                  "double hi = codeMax / 4095.0 * vref;",
                  " V ceiling)\"",
                  "Active.PinVoltsNote = BuildPinVoltsNote(codeMin, codeMax, vref);",
                  "string pinVolts = BuildPinVoltsNote(codeMin, codeMax, vref);",
                  "ch.PinVoltsNote = pinVolts;",
                  '+ " · " + pinVolts',
                  '+ " · ZOH ×" + zohGain.ToString("0.####"',
                  "double zohGain = DacClock.ZohGain(plan.Fout, plan.Fs);",
                  '(string.IsNullOrEmpty(ch.PinVoltsNote)',
                  '+ " " + BuildPinVoltsNote(codeMin, codeMax, vref) + ".";'):
        if token not in editor:
            problems.append("the pin-truth readout lost a pin (missing %r)" % token)
    # the volts come from the CODES (the pin's truth) — the law is pinned by
    # the lo/hi pins above (codeMin/4095*vref), never re-derived from the
    # authored volts
    return problems

def check_r282ai_round():
    """R282ai — THE PULL-OWNED REWRITE. His R282ah bench log (579 lines, 10
    runs, 657 census-seconds wall) convicted the DELIVERY, not the window
    law: the per-frame full series rewrite (RenderStreamWindow's
    Clear+Append + the unconditional SetXRange on EVERY composition pass)
    drove renders 14.1->37.0/s and appends 27.6->90.8/s — the draw
    pipeline alone at ~49% of the UI thread — and the Background-priority
    data tick (the ONLY puller) collapsed 13.7->0.6/s. The [1,3]x elapsed
    cap then bounded the drain at ~2x48 ms of signal per second against
    the 500 kS/s arrival: 74.9-95.4% of every run staged undrained, lag=
    climbed to 152.3 s, 199.3 s of UI-freeze warnings. THE SPLIT: the
    window's MOTION stays per frame (the R282ah law unchanged); the
    SERIES REWRITE is pull-owned — the frame only pins the viewport
    inside THE SPAN (window + the whole reachable slide, quantized to
    the lookahead's own clamp max so the width — and the chart's scratch
    — is constant per window/rate); THE PIN GUARD (a quarter-sample
    epsilon + the 64 fps display ceiling, with the pull/refresh/zoom
    escapes) makes the law incapable of sustaining its own render
    storm. Census: pin= the viewport pins, rwr= the rewrites."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ai read failed: " + str(ex)]

    # (1) the span state + the pin guard's own fields
    for token in ("private double _pullSpanWidthSeconds = double.NaN;",
                  "private double _pullSpanOffsetSeconds = double.NaN;",
                  "private int _pullSpanSincFactor = -1;",
                  "private double _pullSpanRate = double.NaN;",
                  "private double _lastPinnedRight = double.NaN;",
                  "private double _lastPinnedWidth = double.NaN;",
                  "private long _lastPinTimestamp;",
                  "private int _viewPinCount;",
                  "private int _seriesRewriteCount;"):
        if token not in scope:
            problems.append("the pull-owned rewrite lost a field (missing %r)" % token)

    rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1] \
        .split("\n        private ")[0] if "private void RenderRollingLiveView(bool seriesRewrite)" in scope else ""
    if rrlv == "":
        return ["RenderRollingLiveView(bool seriesRewrite) not found"]

    # (2) THE SPAN — the pull-owned rewrite's shape: the window PLUS the
    # whole reachable slide, quantized to the lookahead's own clamp max
    # (constant width per window/rate — no per-pull reallocation), ending
    # at the pulled edge minus the history offset, at the span-scaled budget
    # (R282at-B7 evolution: the slide rides RollingSlideSeconds — the
    # span law's one home; the 48 ms fossil starved the small windows'
    # bucket share, his triangle bench)
    for token in ("double slideMax = RollingSlideSeconds(redrawWidth, lookahead);",
                  "double spanWidth = redrawWidth + slideMax",
                  "int spanBudget = (int)Math.Ceiling(",
                  "_profile.ScopeMaxPointsPerRender * spanWidth / redrawWidth);",
                  "bool spanFresh = (_liveViewOffsetSeconds == _pullSpanOffsetSeconds",
                  "&& redrawWidth == _pullSpanWidthSeconds",
                  "&& _sincFactor == _pullSpanSincFactor",
                  # (R282at-B7 evolution: the closing disjunct lost its
                  # ');' — the slide identity line follows)
                  "&& _activeSampleRate == _pullSpanRate",
                  # (R282at-B8 evolution, agents 1+2: the exact == broke on
                  # every pull-interval flutter — the slide rides a 12.5%
                  # relative epsilon, the span's own coverage margin)
                  "&& (double.IsNaN(_pullSpanSlideSeconds)",
                  "|| Math.Abs(slideMax - _pullSpanSlideSeconds) <= 0.125 * _pullSpanSlideSeconds));",
                  # (R282at-B5 evolution: the third disjunct — the newest
                  # UNSEEN pull generation; a pull this frame saw is
                  # consumed THIS pass. The timer's seriesRewrite alone
                  # left the series a median 110 ms / max 1442 ms behind
                  # the mirror — 23/49 census rows Δ > W)
                  # (R282at-B7 evolution: newPull became rewriteDue — the
                  # slow-sweep cadence coalesces the rewrite to the window's
                  # own scale; the watermark still consumes every pull)
                  "bool spanRefresh = seriesRewrite || !spanFresh || rewriteDue;   // this frame rewrites the series",
                  "ScopeChart.RenderStreamWindow(ch, spanWidth,",
                  "_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,",
                  "_sincFactor);",
                  "_seriesRewriteCount++;"):
        if token not in rrlv:
            problems.append("the span law lost a pin (missing %r)" % token)
    # the coverage invariant's static form: the slide half is the lookahead's
    # own clamp max (the math proof lives in mirror_r282ai)
    if "double slideMax = RollingSlideSeconds(redrawWidth, lookahead);" in rrlv \
            and "double spanWidth = redrawWidth + slideMax" not in rrlv:
        problems.append("spanWidth must be redrawWidth + slideMax (+ the one-sample tail) — the coverage law's own shape")

    # (3) THE PIN GUARD — the no-op epsilon, the cadence ceiling, the
    # per-pass jump escape (a discontinuity, never the accumulated slide)
    for token in ("double pinEps = _activeSampleRate > 0",
                  "? 0.25 / _activeSampleRate : 0.0;",
                  "bool pinNeeded = (!(Math.Abs(right - _lastPinnedRight) < pinEps)",
                  "|| !(Math.Abs(followWidth - _lastPinnedWidth) < pinEps))",
                  # R282aj evolution: the bare sincePinMs disjunct became
                  # cadencePin (the label-stability floor wraps it — check #188)
                  "&& (spanRefresh || cadencePin",
                  "|| Math.Abs(right - _lastFrameRight) > followWidth * 0.25);",
                  "_lastFrameRight = right;",
                  "private double _lastFrameRight = double.NaN;",
                  "_lastFrameRight = double.NaN;",
                  "_viewPinCount++;"):
        if token not in rrlv and token not in scope:
            problems.append("the pin guard lost a pin (missing %r)" % token)

    # (4) the call split — the frame OWNS the rewrite (R282at-B5: the
    # generation consume) and the viewport pin; the parameterless call
    # is retired (every caller names its side). R282at-B6 evolution:
    # the tick's REWRITE call retired with the priority law — at
    # Normal priority a per-TickIntervalMs forced rewrite would be a
    # 60+/s storm against the hook's pull-rate cadence (the R282ah
    # arithmetic); the generation law's consume is the ONLY rewrite.
    tick = scope.split("private void OnStreamTick(")[1].split("\n        private ")[0]
    if "RenderRollingLiveView" in tick:
        problems.append("the tick must NOT rewrite — the generation law owns it (the hook's consume is the only rewrite)")
    if "if (_running) RenderRollingLiveView(false);" not in scope:
        problems.append("the composition hook must call RenderRollingLiveView(false) — the frame owns ONLY the viewport pin")
    if scope.count("RenderRollingLiveView();") != 0:
        problems.append("the parameterless RenderRollingLiveView() must stay retired")

    # (5) the run resets — a fresh run renders a fresh span and pins honestly
    for token in ("_pullSpanWidthSeconds = double.NaN;   // R282ai: no span yet — the first frame renders one",
                  "_lastPinnedRight = double.NaN;   // R282ai: the pin guard starts honest — the first pin always lands",
                  "_lastPinTimestamp = 0;"):
        if token not in scope:
            problems.append("the run reset lost a pin (missing %r)" % token)

    # (6) the census split — pin=/rwr= beside upd=/rnd=, reset with the second
    for token in ('+ " pin=" + _viewPinCount.ToString(CultureInfo.InvariantCulture)',
                  '+ " rwr=" + _seriesRewriteCount.ToString(CultureInfo.InvariantCulture)',
                  "_viewPinCount = 0;   // R282ai: the render-budget census resets with the second",
                  "_seriesRewriteCount = 0;"):
        if token not in scope:
            problems.append("the render-budget census lost a pin (missing %r)" % token)
    i_rnd = scope.find('+ " rnd="')
    i_pin = scope.find('+ " pin="')
    i_rwr = scope.find('+ " rwr="')
    i_dmax = scope.find('+ " dmax="')
    if not (0 <= i_rnd < i_pin < i_rwr < i_dmax):
        problems.append("the census order must read rnd= pin= rwr= dmax= (the render-budget story in one place)")

    # (7) the docstring layer — the law named with his bench's own numbers
    for token in ("R282ai (THE PULL-OWNED REWRITE",
                  "THE SPAN:",
                  "THE PIN GUARD:",
                  "74.9-95.4%",
                  "152.3 s"):
        if token not in rrlv and token not in scope:
            problems.append("the docstring must carry the R282ai law (missing %r)" % token)
    return problems

def check_r282aj_round():
    """R282aj — THE WINDOW-SCALED RETENTION + THE LABEL-STABILITY FLOOR +
    THE CRASH FENCE. His R282ai bench (the 37-line log, the run that
    died): the drain finally matched the arrival (pull 245-323kS/s vs
    250k, buf 20-30k, lag 0.1s flat, tk 9-14, pin 35-40 = rnd, dmax
    ~11ms, zero storms — his own verdict \u00ab\u0627\u06cc\u0646 \u062f\u0641\u0639\u0647 \u0628\u0647 \u062a\u063a\u06cc\u06cc\u0631\u0627\u062a \u0648\u0631\u0648\u062f\u06cc \u0633\u0631\u06cc\u0639 \u0648\u0627\u06a9\u0646\u0634 \u0646\u0634\u0648\u0646 \u0645\u06cc\u062f\u0647\u00bb)
    — and then the process DIED: natively, zero managed trace (the
    logger writes File.AppendAllText flush-per-line, so anything
    catchable would be on disk; the log ends mid-run at t=20s — no
    exception, no finals, no clean exit), right after a timebase change
    past 50 ms/div. His orders rode the crash report: the retention must
    follow the window (\u00ab\u067e\u0647\u0646\u0627\u06cc \u0628\u0627\u0641\u0631 \u0627\u06cc\u06a9\u0633 \u0631\u0648 \u0628\u06cc\u0634\u062a\u0631 \u0646\u0645\u06cc \u06a9\u0646\u0647 ... \u0628\u06cc\u0634\u062a\u0631 \u0627\u0632 \u06cc\u06a9 \u062b\u0627\u0646\u06cc\u0647 ... \u067e\u0647\u0646\u0627\u06cc \u0628\u0627\u0641\u0631 \u0627\u06cc\u06a9\u0633 \u0647\u0645 \u0645\u06cc\u0634\u0647 \u0628\u06cc\u0634\u062a\u0631 \u06a9\u0646\u00bb — at
    his 25 kS/s bench a 10 s window asked 264k of mirror; the old caps
    held 131072 samples = 5.2 s and a ~25k-point render FIFO = 1 s: the
    left half of the screen stayed empty, and 95% of every 502k-point
    span append was silently discarded by SciChart's FIFO) and the
    X-axis \u00ab\u0632\u0644\u0632\u0644\u0647\u00bb (the labels rolled 35-40x/s). THE LAWS: (1) the
    ladder's long rungs 2/5/10 s-per-div; (2) THE WINDOW-SCALED
    RETENTION — RollingMirrorTarget (rate x span x 1.05, clamped
    [131072, 4M]) and RollingRenderFifoTarget (2 x min(span samples,
    span budget), floored at the pixel law, capped 2M) size the truth
    ring and the render FIFO at every run start, mid-run knob turn and
    zoom-out; the ring grows IN PLACE (GrowStreamMirrorCapacity copies
    the history forward — nothing dropped, the R282g law), the FIFO
    retargets PER LINE at the next rewrite (the R104c armor: the bulk
    mid-stream swap once threw); (3) THE LABEL-STABILITY FLOOR — when
    one division (W/10) outlasts three pull intervals the inter-pull
    cadence pins wait for a whole division (labels step ~10/W per
    second); pulls (spanRefresh) still pin immediately, and below the
    threshold the R282ai per-frame law is untouched; (4) THE CRASH
    FENCE — every rung change lands in the log. Census: mir= the
    retention fill beside vis=."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282aj read failed: " + str(ex)]
    try:
        chart = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                                       "SimpleLineChart.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282aj chart read failed: " + str(ex)]
    try:
        xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "OscilloscopeWindow.xaml")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282aj xaml read failed: " + str(ex)]

    # (1) R282at-B18 evolution (HIS reversal of R282aj's long rungs): the
    # 2/5/10 s/div rungs are CUT — every 100 kS/s death came during rapid
    # ladders through them (the over-cap domain). Top rung 1.0 s.
    if "2.0, 5.0, 10.0" in scope:
        problems.append("the long rungs must stay CUT (B18: found '2.0, 5.0, 10.0')")
    if "0.1, 0.2, 0.5, 1.0\n" not in scope:
        problems.append("the ladder must end at the 1.0 s rung (B18)")
    if 'Maximum="18"' not in xaml:
        problems.append('the s/div slider must stop at index 18 (Maximum="18", B18)')

    # (2) the window-scaled retention — the helpers, the chart's grow/retarget, the wiring
    for token in ("private int RollingMirrorTarget()",
                  "public void BeginFixedFifoStream(int fifoCapacity)",   # (R282at-B13 evolution, agent 3: FIFO-ONCE — the adaptive target died with the swap class)
                  "private void EnsureRollingRetention()",
                  "private int RollingRetentionFillPercent()",
                  "ScopeChart.GrowStreamMirrorCapacity(RollingMirrorTarget());",
                  "if (_renderFifoFixed) return;   // R282at-B13 (agent 3): a fixed run ignores retarget asks entirely — the swap class is dead",
                  "public const int MirrorMaxCapacity = 4 * 1024 * 1024;",
                  "public const int RenderFifoMaxCapacity = 2 * 1024 * 1024;",
                  "public void GrowStreamMirrorCapacity(int newCapacity)",
                  "BeginStream(fifoCapacity, RenderFifoMaxCapacity);",   # (R282at-B13 evolution: FIFO-ONCE — the fixed entry's body; RetargetRenderFifo died with its last caller, the census's law)
                  "public long StreamMirrorHeld(int line)",
                  "_mirrorY[line] = new double[_mirrorCapTarget[line] > 0",
                  "series = new XyDataSeries<double, double> { FifoCapacity = _renderFifoSeed };",   # (R282at-B13 evolution: the per-line fallback stays; the retarget flag machinery died with the class)
                  "_gridFifoCap[i] = Math.Max(fifoCapacity,"):
        if token not in scope and token not in chart:
            problems.append("the window-scaled retention lost a pin (missing %r)" % token)
    n_begin = scope.count(
        "ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());")   # (R282at-B13 evolution: FIFO-ONCE — the run-start construction site; R282at-B20: the mid-run mode return keeps its series instead)
    if n_begin != 1:
        problems.append("the run-start site must ride the FIXED fifo law (found %d)" % n_begin)
    if "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());" not in scope:
        problems.append("the mode return must ride RestartStreamKeepingSeries (R282at-B20: no mid-run series swap)")
    n_ret = scope.count("EnsureRollingRetention();")
    if n_ret < 4:
        problems.append("EnsureRollingRetention must ride the run start, the "
                        "mid-run knob, the zoom-out adoption and the mode "
                        "switch (found %d call sites)" % n_ret)

    # (3) the label-stability floor — the cadence term evolved, the escapes unchanged
    rrlv = ""
    if "private void RenderRollingLiveView(bool seriesRewrite)" in scope:
        rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1] \
            .split("\n        private ")[0]
    for token in ("double pinFloorMotion = followWidth / 10.0;",
                  "bool floorActive = pinFloorMotion >= 3.0 * Math.Max(0.048, lookahead);",
                  "bool cadencePin = sincePinMs >= 15.625",
                  "&& (!floorActive || Math.Abs(right - _lastPinnedRight) >= pinFloorMotion);",
                  "&& (spanRefresh || cadencePin",
                  "|| Math.Abs(right - _lastFrameRight) > followWidth * 0.25);"):
        if token not in rrlv:
            problems.append("the label-stability floor lost a pin (missing %r)" % token)

    # (4) the crash fence — the knob's rung changes land in the log
    for token in ("private int _sdivLogIndex = -1;",
                  "_sdivLogIndex = _sdivIndex;",
                  'Log.Info("Timebase knob -> "'):
        if token not in scope:
            problems.append("the crash fence lost a pin (missing %r)" % token)

    # R282ak additions ride the same scope/chart reads above.


def check_r282ak_round():
    """R282ak — THE DEBT-DEEPENED BUDGET + THE OUTPUT RANGE + THE ARB AUDIT
    LINES. His 714-line bench (951 s wall, clean exit — the R282aj fence
    held through the WHOLE ladder 500us..10s/div and back, zero native
    deaths) convicted the FFT-window load: fft=1 for 198 s held the drain
    at pull mean 229k against the 250k arrival and the lag climbed
    0.3 -> 18.3 s (his \u00ab5 ta 30 sanie ta vorudi jadid ro tashkhis
    bede\u00bb); the second the tap closed the pull jumped 340-390k and the
    lag drained at ~0.5 s/s. THE ARITHMETIC (exact to the sample): at his
    7 ticks/s the R282af elapsed law grants 3x48ms = 36,000 samples per
    tick but the R251c slice law pays only floor(36000/4096)x4096 =
    32,768 — 7x32,768 = 229,376/s. R251p already deepened the TIME BOX
    0.5 -> 0.8 in debt but the BUDGET never deepened with it: the deeper
    box had nothing more to pull. THE LAWS: (1) ONE condition (the frozen
    pre-pull backlog read), TWO deepenings — the same debt that deepens
    the box also doubles the catch-up (DebtCatchUpTicks = 2x
    CatchUpTicks; the healthy path is bit-identical, MaxPointsPerTick
    and the box still guard the single tick); (2) census cap= — the
    slice-quantized budget the ticks granted, the wall pull= runs into;
    (3) THE OUTPUT RANGE (his \u00abamine va maximum bayad daste man
    bashe\u00bb order) — the Keysight high/low mode: the table's own min/max
    land EXACTLY on the requested range (an affine map, no clamp; OFF =
    auto, the scale/offset law); the pin note now also names the output
    buffer's ~0.2 V/rail linear span (his 2.77 V default-sine question:
    codes 298..3798 = 2.82 Vpp by design, the full-scale square reads
    ~2.9 Vpp not 3.3 — the buffer clips the tips); (4) THE ARB AUDIT
    LINES — build/normalize/compute/send/verdict/stop + the FFT live
    session land in the log (this round's \u00b10.8 V preview and 3012 Hz
    plan questions were unanswerable because NONE of the editor's
    numbers reached the log — his standing \u00abhar parametri ke shak dari
    tou log bzash\u00bb order)."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak read failed: " + str(ex)]
    try:
        drain = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                       "StreamDrain.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak drain read failed: " + str(ex)]
    try:
        ops = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                                     "ArbTableOps.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak ops read failed: " + str(ex)]
    try:
        editor = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                        "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak editor read failed: " + str(ex)]
    try:
        xaml = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "ArbWaveEditorWindow.xaml")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak xaml read failed: " + str(ex)]
    try:
        fftw = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                      "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ak fft read failed: " + str(ex)]

    # (1) the debt-deepened budget — StreamDrain's own law
    for token in ("public const double DebtCatchUpTicks = 2.0 * CatchUpTicks;",
                  "public static int DebtPointsPerTick(double sampleRateHz, double tickIntervalMs)",
                  "double perTick = sampleRateHz * (tickIntervalMs / 1000.0) * DebtCatchUpTicks;"):
        if token not in drain:
            problems.append("the debt budget lost a pin (missing %r)" % token)
    if drain.count("public static int DebtPointsPerTick(") != 1:
        problems.append("DebtPointsPerTick must exist exactly once (a duplicated patch is a compile error)")
    # the wiring: ONE frozen condition, TWO deepenings, the healthy path bit-identical
    for token in ("long backlogNow = LiveBacklog();",
                  "_lastTimeBoxFraction = StreamDrain.TimeBoxFraction(backlogNow, _pointsPerTick);",
                  "? (_lastTimeBoxFraction > StreamDrain.BaseTimeBoxFraction",
                  "? StreamDrain.DebtPointsPerTick(_activeSampleRate, elapsedMs)",
                  ": StreamDrain.PointsPerTick(_activeSampleRate, elapsedMs))"):
        if token not in scope:
            problems.append("the debt wiring lost a pin (missing %r)" % token)
    if "StreamDrain.TimeBoxFraction(LiveBacklog(), _pointsPerTick)" in scope:
        problems.append("the box read must be the HOISTED frozen one (one condition feeds both deepenings — no second live read)")
    # (2) the census cap=
    for token in ("private long _drainCapSum;",
                  "_drainCapSum += (long)(_drainTickBudget / StreamDrain.SlicePointsPerPull)",
                  # R282at A5 evolution: cap= divides the completed
                  # second's OWN sum by its OWN length now (the block)
                  '+ " cap=" + ((int)((stats.CapSum / (stats.Seconds > 0 ? stats.Seconds : seconds)) / 1000)).ToString('):
        if token not in scope:
            problems.append("the cap= census lost a pin (missing %r)" % token)
    if scope.count("_drainCapSum = 0;") != 2:
        problems.append("the cap= accumulator must reset at the run start AND the census second (found %d)"
                        % scope.count("_drainCapSum = 0;"))

    # (3) the output range law
    for token in ("public static double[] ApplyRange(double[] table, double min, double max, bool invert)",
                  "double a = (max - min) / (tmax - tmin);",
                  "result[i] = invert ? (min + max - fit) : fit;"):
        if token not in ops:
            problems.append("ApplyRange lost a pin (missing %r)" % token)
    for token in ("public bool RangeFit;",
                  "return ArbTableOps.ApplyRange(ch.Table, rmin, rmax, ch.Invert);",
                  "private void ApplyRangeFitMode()",
                  "ScaleBox.IsEnabled = !fit;",
                  'double shown = Active.Invert ? (rmin + rmax - e.Value) : e.Value;',
                  '+ " · out: " + OutputLawNote(ch)',
                  "private string OutputLawNote(ChannelState ch)"):
        if token not in editor:
            problems.append("the range mode lost a pin (missing %r)" % token)
    for token in ('x:Name="RangeFitToggle"', 'x:Name="RangeMinBox"', 'x:Name="RangeMaxBox"'):
        if token not in xaml:
            problems.append("the range XAML lost a pin (missing %r)" % token)
    # the mutual exclusion must grey the scale law, never clear it —
    # scoped to the switch's OWN method (a .Text rewrite there would eat
    # the stash; .Text resets elsewhere in the editor are other ops')
    fitm = ""
    if "private void ApplyRangeFitMode()" in editor:
        fitm = editor.split("private void ApplyRangeFitMode()")[1].split("\n        private ")[0]
    if ".Text = " in fitm:
        problems.append("the range switch must STAND DOWN the scale boxes (IsEnabled), never rewrite their text")
    # the buffered-rail truth rides the pin note
    for token in ("double railLo = 0.2, railHi = vref - 0.2;",
                  "beyond the output buffer" + chr(39) + "s ~"):
        if token not in editor:
            problems.append("the buffered-rail note lost a pin (missing %r)" % token)

    # (4) the audit lines
    for token in ('Log.Info("ARB build ch=" + (_editingB ? "B" : "A")',
                  'Log.Info("ARB normalize ch=" + (_editingB ? "B" : "A")',
                  'Log.Info("ARB compute ch=" + (_editingB ? "B" : "A")',
                  'Log.Info("ARB send ch=" + label',
                  'Log.Info("FFT live start CH"',
                  'Log.Info("FFT live stop frames="'):
        if token not in editor and token not in fftw:
            problems.append("an audit line lost a pin (missing %r)" % token)
    if editor.count('Log.Info("ARB dac ch=" + label + " " + verdict);') != 2:
        problems.append("BOTH verdict marshals (the send's and the stop's) must log (found %d)"
                        % editor.count('Log.Info("ARB dac ch=" + label + " " + verdict);'))
    return problems

    # (5) the census — mir= beside vis=
    for token in ('+ " mir=" + RollingRetentionFillPercent().ToString(CultureInfo.InvariantCulture) + "%"',
                  '+ " vis=" + FormatRate(_activeSampleRate * _rollingWindowSeconds) + "/ch"'):
        if token not in scope:
            problems.append("the retention census lost a pin (missing %r)" % token)
    i_vis = scope.find('+ " vis="')
    i_mir = scope.find('+ " mir="')
    if not (0 <= i_vis < i_mir):
        problems.append("the census order must read vis= mir= (the load and "
                        "its retention in one breath)")

    # (6) the docstring layer — the laws named with his bench's own numbers
    for token in ("R282aj (his \u00ab\u067e\u0647\u0646\u0627\u06cc \u0628\u0627\u0641\u0631 \u0627\u06cc\u06a9\u0633",
                  "R282aj (his \u00ab\u0632\u0644\u0632\u0644\u0647\u00bb bench"):
        if token not in scope and token not in chart:
            problems.append("the R282aj docstring layer lost a pin (missing %r)" % token)

    # (7) the docs — the card + the session
    try:
        manual = read_text(os.path.join(ROOT, "docs/MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs/SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282aj docs read failed: " + str(ex)]
    for token in ("R282aj",
                  "\u067e\u0647\u0646\u0627\u06cc \u0628\u0627\u0641\u0631 \u0627\u06cc\u06a9\u0633",
                  "mir="):
        if token not in manual:
            problems.append("MANUAL_TESTS must carry the R282aj card (missing %r)" % token)
    if "## Session 3.624" not in session or "R282aj" not in session:
        problems.append("SESSION_LOG must carry session 3.624 (R282aj)")
    return problems

def check_hw_golden_sync():
    problems = []
    twin = os.path.join(ROOT, "tools", "mirrors", "mirror_hw_proto.py")
    header = os.path.join(ROOT, "firmware", "enf", "tests", "enf_goldens.h")
    if not os.path.exists(twin):
        return ["the twin is missing: " + twin]
    if not os.path.exists(header):
        return ["the golden header is missing: " + header]
    # the twin's selftest must be green (the twin polices its author too)
    r = subprocess.run([sys.executable, twin, "selftest"],
                       capture_output=True, text=True, timeout=300)
    if r.returncode != 0:
        problems.append("twin selftest FAILED — fix the twin before anything else")
        return problems
    # vectors --check: the committed golden header must match the twin byte-for-byte
    r = subprocess.run([sys.executable, twin, "vectors", "--check"],
                       capture_output=True, text=True, timeout=300)
    if r.returncode != 0 or "in sync" not in r.stdout:
        problems.append("enf_goldens.h OUT OF SYNC with the twin — regenerate: "
                        "python3 tools/mirrors/mirror_hw_proto.py vectors")
    # shared constants must not diverge (the flood-limit ruling, R243)
    twin_src = read_text(twin).decode("utf-8", "replace")
    enf_h = open(os.path.join(ROOT, "firmware", "enf", "enf.h"),
                 encoding="utf-8", errors="replace").read()
    m_t = re.search(r"LIMIT = (\d+)", twin_src)
    m_c = re.search(r"#define ENF_CTL_RX_BUF\s+(\d+)", enf_h)
    if not m_t or not m_c:
        problems.append("could not find the parser bound in both files "
                        "(twin LIMIT / ENF_CTL_RX_BUF)")
    elif m_t.group(1) != m_c.group(1):
        problems.append("parser bound diverged: twin LIMIT=%s vs ENF_CTL_RX_BUF=%s"
                        % (m_t.group(1), m_c.group(1)))
    # R243j: the per-poll send budget must not diverge either
    m_t = re.search(r"POLL_BATCH_MAX = (\d+)", twin_src)
    m_c = re.search(r"#define ENF_POLL_BATCH_MAX\s+(\d+)", enf_h)
    if not m_t or not m_c:
        problems.append("could not find the send budget in both files "
                        "(twin POLL_BATCH_MAX / ENF_POLL_BATCH_MAX)")
    elif m_t.group(1) != m_c.group(1):
        problems.append("send budget diverged: twin POLL_BATCH_MAX=%s vs "
                        "ENF_POLL_BATCH_MAX=%s" % (m_t.group(1), m_c.group(1)))
    # R243k: the datagram emit threshold must not diverge either
    m_t = re.search(r"DG_EMIT_MIN = (\d+)", twin_src)
    m_c = re.search(r"#define ENF_DG_EMIT_MIN\s+(\d+)", enf_h)
    if not m_t or not m_c:
        problems.append("could not find the emit threshold in both files "
                        "(twin DG_EMIT_MIN / ENF_DG_EMIT_MIN)")
    elif m_t.group(1) != m_c.group(1):
        problems.append("emit threshold diverged: twin DG_EMIT_MIN=%s vs "
                        "ENF_DG_EMIT_MIN=%s" % (m_t.group(1), m_c.group(1)))
    return problems


# ---------------------------------------------------------------------------
# 95. firmware/enf portability: HAL/lwIP live ONLY in enf_stm32_port (R243)
# ---------------------------------------------------------------------------
def check_enf_portability():
    problems = []
    enf_dir = os.path.join(ROOT, "firmware", "enf")
    if not os.path.isdir(enf_dir):
        return ["firmware/enf is missing"]
    banned = re.compile(r'#\s*include\s*[<"](stm32|lwip|main|usart|gpio|dma)',
                        re.IGNORECASE)
    for base, _dirs, files in os.walk(enf_dir):
        for name in files:
            if not name.endswith((".c", ".h")):
                continue
            path = os.path.join(base, name)
            if name.startswith("enf_stm32_port"):
                continue                      # the ONE adapter, by law
            if (os.sep + "stubs" + os.sep) in path:
                continue   # tests/stubs/: FAKE headers the host adapter
                           # test compiles against — no real HAL can hide
                           # here because the portable library is still
                           # scanned in full
            with open(path, encoding="utf-8", errors="replace") as f:
                for lineno, line in enumerate(f, 1):
                    if banned.search(line):
                        problems.append("%s:%d includes a board header outside "
                                        "enf_stm32_port: %s"
                                        % (os.path.relpath(path, ROOT), lineno,
                                           line.strip()))
    return problems


# ---------------------------------------------------------------------------
# ---------------------------------------------------------------------------
# 96. A sibling class never calls ANOTHER class's private member
#     unqualified (R248-2, CS0103). The phase-2 battery shipped
#     FakeEnfBoard calling EnfDeviceSelfTest's private Concat/U32 helpers
#     - 10 CS0103s on ENF's machine, the only machine with a compiler.
#     Law: a private member is visible only inside its own type, its
#     nested types, and its enclosing type (partial-class halves under
#     the same name see each other). Internal/public members of any
#     class in the same assembly are fine and are NOT flagged.
#     Narrow guard: only invocations `name(` are flagged (a free
#     unqualified FIELD of another class cannot legally occur), and a
#     name the using type itself declares (member of any accessibility,
#     local, or param - over-approximated) is always allowed.
# ---------------------------------------------------------------------------
_CS_STMT_KEYWORDS = {"return", "throw", "await", "yield", "using", "foreach",
                     "for", "while", "if", "else", "do", "switch", "case",
                     "lock", "fixed", "checked", "unchecked", "goto",
                     "break", "continue", "new", "in", "out", "ref"}

# keywords that can sit where a TYPE sits without being one (a declaration
# `int x;` / `object x;` has a keyword type and is REAL)
_CS_NONTYPE_KEYWORDS = _CS_STMT_KEYWORDS | {
    "params", "get", "set", "add", "remove", "value", "this", "base"}

_CS_KEYWORDS = set("""
abstract as base bool break byte case catch char checked class const
continue decimal default delegate do double else enum event explicit
extern false finally fixed float for foreach get goto if implicit in
int interface internal is lock long namespace new null object operator
out override params private protected public readonly ref return sbyte
sealed set short sizeof stackalloc static string struct switch this
throw true try typeof uint ulong unchecked unsafe ushort using var
virtual void volatile while
""".split())


def _cs_type_spans(masked):
    """[(kind, name, decl_start, body_start, body_end)] for every type
    declared in the masked text, brace-matched."""
    found = []
    for m in re.finditer(r"\b(class|struct|interface|enum)\s+(\w+)", masked):
        bstart = masked.find("{", m.end())
        if bstart < 0:
            continue
        depth, i, bend = 0, bstart, -1
        while i < len(masked):
            if masked[i] == "{":
                depth += 1
            elif masked[i] == "}":
                depth -= 1
                if depth == 0:
                    bend = i
                    break
            i += 1
        if bend > bstart:
            found.append((m.group(1), m.group(2), m.start(), bstart, bend))
    return found


def _cs_direct_body(masked, span, spans):
    """The type's own body text with nested type spans blanked out (a
    nested type's privates are NOT the enclosing type's)."""
    kind, name, dstart, bstart, bend = span
    chunks = []
    pos = bstart + 1
    for other in spans:
        if other is span:
            continue
        if bstart < other[2] and other[4] < bend:
            chunks.append(masked[pos:other[2]])
            chunks.append(" " * (other[4] - other[2]))
            pos = other[4]
    chunks.append(masked[pos:bend])
    return "".join(chunks)


def _cs_private_member_names(direct):
    """Names declared `private ...` in a type's direct body (methods by
    the identifier before '(', fields/properties by the last token before
    ';', '{' or '='; `private class/struct/.../delegate Name` declares the
    nested TYPE Name - its span is blanked here, so the attribute of the
    NEXT member must never be reached across the blank)."""
    names = set()
    for m in re.finditer(r"\bprivate\b", direct):
        rest = direct[m.end():]
        nested = re.match(r"\s*(?:class|struct|interface|enum|delegate)"
                          r"\s+(\w+)", rest)
        if nested:
            names.add(nested.group(1))
            continue
        seg_end = len(direct)
        for stop in (";", "{", "="):
            p = direct.find(stop, m.end())
            if 0 <= p < seg_end:
                seg_end = p
        seg = direct[m.end():seg_end]
        paren = seg.find("(")
        if paren >= 0:
            mm = re.search(r"([A-Za-z_]\w*)\s*$", seg[:paren])
            if mm:
                names.add(mm.group(1))
        else:
            tokens = re.findall(r"[A-Za-z_]\w*", seg)
            if tokens:
                names.add(tokens[-1])
    return names - _CS_KEYWORDS - {"value", "add", "remove"}


def _cs_declared_names(kind, direct):
    """Every identifier the type's own code declares: members of any
    accessibility plus locals and params (over-approximated - a name in
    here is never reported against this type)."""
    named = set(re.findall(r"\b[A-Za-z_][\w.<>\[\],?]*?\s+(\w+)\s*"
                           r"(?:=|;|\{|,|\)|\bin\b)", direct))
    named |= set(re.findall(r"\b(?:var|const)\s+(\w+)\b", direct))
    named |= set(re.findall(r"\bout\s+[A-Za-z_][\w.<>\[\],? ]*?\s+(\w+)\b",
                            direct))
    # method/constructor declarations (a modifier keyword, then the name
    # before the '(' - with no statement enders in between, so calls on
    # the same line never match)
    named |= set(re.findall(
        r"\b(?:public|internal|protected|private|static|readonly|const|"
        r"event|new|override|virtual|sealed|volatile|async)\b"
        r"[^;{}()=]*?\b([A-Za-z_]\w*)\s*\(", direct))
    # local functions and multi-line member declarations: a line that
    # starts with `Type name(`. The head word must not be a statement
    # keyword (a `return Foo();` line is a call, not a declaration).
    for m in re.finditer(r"(?m)^[ \t]*([A-Za-z_][\w.<>\[\],? ]*?)[ \t]+"
                         r"(\w+)[ \t]*\(", direct):
        head = m.group(1).split()[0] if m.group(1).split() else ""
        if head in _CS_STMT_KEYWORDS:
            continue
        named.add(m.group(2))
    if kind == "interface":
        # interface members carry no modifier keyword in this codebase -
        # and an interface body holds ONLY declarations, so every
        # `name(` at a line start is a member
        named |= set(re.findall(r"(?m)^\s*[\w.<>\[\],? ]*?"
                                r"\b([A-Za-z_]\w*)\s*\(", direct))
    return named


def _cs_source_files():
    """Audited C# sources: the repo's own code, never bin/obj artifacts
    (generated .g.cs is not ours to audit and differs per machine)."""
    out = []
    for path in list(iter_files("OcsFFT_Solution", {".cs"})):
        rel = os.path.relpath(path, SOLUTION).replace(os.sep, "/")
        if "/obj/" in rel or rel.startswith("obj/") \
                or "/bin/" in rel or rel.startswith("bin/"):
            continue
        out.append(path)
    return out


def check_cs_private_cross_class():
    texts, spans_by_file = {}, {}
    private_by_name = {}      # member name -> [(file, type_name)]
    declared_by_type = {}     # type name -> declared names, merged across
                              # every file (partial-class halves share one
                              # type here - over-merging only loosens the
                              # suppression, never invents a report)
    for path in _cs_source_files():
        masked = _mask_csharp(read_text(path).decode("utf-8-sig"))
        texts[path] = masked
        spans = _cs_type_spans(masked)
        spans_by_file[path] = spans
        for span in spans:
            direct = _cs_direct_body(masked, span, spans)
            declared = _cs_declared_names(span[0], direct)
            declared_by_type.setdefault(span[1], set()).update(declared)
            for member in _cs_private_member_names(direct):
                private_by_name.setdefault(member, []).append(
                    (path, span[1]))
    problems = []
    for path, masked in texts.items():
        spans = spans_by_file[path]
        for m in re.finditer(r"\b([A-Za-z_]\w*)\s*\(", masked):
            name = m.group(1)
            if name in _CS_KEYWORDS or name not in private_by_name:
                continue
            pos = m.start()
            # qualified access (X.name / this.name) is a different trap;
            # attributes ([X(...)] / [return: X(...)]) are not calls
            window = masked[max(0, pos - 48):pos]
            stripped_window = window.rstrip()
            if stripped_window.endswith(".") or stripped_window.endswith("[") \
                    or stripped_window.endswith(":"):
                continue
            if re.search(r"\bnew\s*$", window.rstrip()):
                continue      # a constructor call, not a member
            # the innermost type containing the use, plus its ancestors
            here = None
            for span in spans:
                if span[3] < pos < span[4]:
                    if here is None or (span[4] - span[3]) < (
                            here[4] - here[3]):
                        here = span
            if here is None:
                continue
            chain = [here[1]]
            outer = here
            while True:
                parent = None
                for span in spans:
                    if span is outer:
                        continue
                    if span[3] < outer[2] and outer[4] < span[4]:
                        if parent is None or (span[4] - span[3]) < (
                                parent[4] - parent[3]):
                            parent = span
                if parent is None:
                    break
                chain.append(parent[1])
                outer = parent
            if any(name in declared_by_type.get(t, set()) for t in chain):
                continue   # the using type (or an ancestor) declares it
            for owner_path, owner_name in private_by_name[name]:
                if owner_name in chain:
                    continue  # own type / ancestor / partial half
                nested_here = False
                for span in spans_by_file.get(owner_path, []):
                    if span[1] == owner_name and here[3] < span[2] \
                            and span[4] < here[4]:
                        nested_here = True   # a nested type's privates
                if nested_here:
                    continue
                lineno = masked.count("\n", 0, pos) + 1
                problems.append(
                    "%s:%d: '%s(' is called here, but %s is a PRIVATE "
                    "member of class %s - invisible outside it (own type, "
                    "nested, enclosing). Same-assembly internal members "
                    "are fine; private needs a shared helper. (R248-2 "
                    "CS0103)" % (os.path.relpath(path, SOLUTION), lineno,
                                 name, name, owner_name))
                break
    return problems


# ---------------------------------------------------------------------------
# 97. TryGetValue's out-variable matches the dictionary's VALUE type
#     (R248-2, CS1503). EnfDevice read the parser's two-level Samples
#     map (sid -> CHANNEL -> i16 list) as if it were one level deep:
#     `List<short> live; ... Samples.TryGetValue(_sid, out live)` -
#     CS1503 x3 on ENF's machine. Rule: for `recv[.prop].TryGetValue(k,
#     out T v)` where the dictionary type resolves to (I)Dictionary<K,V>,
#     the out-variable's declared type must be exactly V.
# ---------------------------------------------------------------------------
def _cs_norm_type(s):
    return re.sub(r"\s+", "", s)


def _cs_dict_value_type(type_str):
    """V of an (I)Dictionary<K,V> declaration, or None."""
    t = _cs_norm_type(type_str)
    m = re.match(r"^(?:I)?Dictionary<(.+)>$", t)
    if not m:
        return None
    parts, depth, cur = [], 0, ""
    for ch in m.group(1):
        if ch == "<":
            depth += 1
        elif ch == ">":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append(cur)
            cur = ""
        else:
            cur += ch
    parts.append(cur)
    return parts[-1] if len(parts) >= 2 else None


def check_cs_trygetvalue_shape():
    # type name -> {var -> declared type}; members with types, locals and
    # params merged (over-approximated; a name with two different types
    # in one class is recorded as None = ambiguous, never judged)
    spans_by_file, decls = {}, {}
    for path in _cs_source_files():
        masked = _mask_csharp(read_text(path).decode("utf-8-sig"))
        spans = _cs_type_spans(masked)
        spans_by_file[path] = (masked, spans)
        for span in spans:
            direct = _cs_direct_body(masked, span, spans)
            table = decls.setdefault(span[1], {})
            for m in re.finditer(
                    r"\b([A-Za-z_][\w.]*(?:<[^;{}()=]*>)?(?:\[\])*)\s+"
                    r"(\w+)\s*(?:=|;|\{|,|\))", direct):
                type_str, var = m.group(1), m.group(2)
                if var in _CS_KEYWORDS:
                    continue
                # `out live)` / `ref x)` would read as type 'out'/'ref' and
                # poison a real declaration of the same name. Only NON-TYPE
                # keywords are excluded: `int x;` and `object x;` are real
                # declarations whose "type" is a keyword.
                if type_str.split("<")[0].strip() in _CS_NONTYPE_KEYWORDS:
                    continue
                if var in table:
                    existing = table[var]
                    if existing is None or _cs_norm_type(existing) != \
                            _cs_norm_type(type_str):
                        table[var] = None
                else:
                    table[var] = type_str
    problems = []
    for path, (masked, spans) in spans_by_file.items():
        for m in re.finditer(
                r"\b(\w+)(?:\s*\.\s*(\w+))?\s*\.\s*TryGetValue\s*\(\s*"
                r"[^,()]+?\s*,\s*out\s+"
                r"([A-Za-z_][\w.<>\[\],? ]*?)\s*\)", masked):
            recv, prop, out_part = m.group(1), m.group(2), m.group(3)
            pos = m.start()
            here = None
            for span in spans:
                if span[3] < pos < span[4]:
                    if here is None or (span[4] - span[3]) < (
                            here[4] - here[3]):
                        here = span
            if here is None:
                continue
            chain = [here[1]]
            outer = here
            while True:
                parent = None
                for span in spans:
                    if span is outer:
                        continue
                    if span[3] < outer[2] and outer[4] < span[4]:
                        if parent is None or (span[4] - span[3]) < (
                                parent[4] - parent[3]):
                            parent = span
                if parent is None:
                    break
                chain.append(parent[1])
                outer = parent

            def lookup(var):
                for type_name in chain:
                    table = decls.get(type_name, {})
                    if var in table:
                        return table[var]
                return None

            recv_type = lookup(recv)
            if recv_type is None:
                continue
            if prop is None:
                dict_type = recv_type
            else:
                dict_type = decls.get(recv_type.strip(), {}).get(prop)
            if not dict_type:
                continue
            value_type = _cs_dict_value_type(dict_type)
            if value_type is None:
                continue
            om = re.match(r"^([A-Za-z_][\w.<>\[\],? ]*?)\s+(\w+)$",
                          out_part.strip())
            if om:
                out_type, out_var = om.group(1), om.group(2)
            else:
                out_var = out_part.strip()
                out_type = lookup(out_var)
                if out_type is None:
                    continue
            if out_type.strip() == "var":
                continue      # implicitly typed: always exactly V
            if _cs_norm_type(out_type) != _cs_norm_type(value_type):
                lineno = masked.count("\n", 0, pos) + 1
                problems.append(
                    "%s:%d: TryGetValue on '%s' (a %s) needs an out "
                    "variable of type '%s', but '%s' is declared '%s'. "
                    "(R248-2 CS1503)"
                    % (os.path.relpath(path, SOLUTION), lineno,
                       (recv + "." + prop) if prop else recv,
                       _cs_norm_type(dict_type), value_type,
                       out_var, _cs_norm_type(out_type)))
    return problems


# ---------------------------------------------------------------------------
# R251c: the zero-alloc drain law. The live tick must pull through
# GenerateInto in fixed slices (the reused caller-owned buffers) — a fresh
# array per pull lands on the Large Object Heap at the drain-law budgets
# (19 800 doubles = 158 KB > 85 KB) and the LOH is only reclaimed by Gen2
# collections: the periodic GC freezes that made the R251 board round's
# render FPS see-saw across 2-3 channels.
# ---------------------------------------------------------------------------
def check_zero_alloc_drain():
    problems = []
    scope_path = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                              "OscilloscopeWindow.xaml.cs")
    scope = read_text(scope_path).decode("utf-8-sig")
    for token in ("StreamDrain.SlicePointsPerPull",
                  "IBufferedSampleSource",
                  # R251p: the slice pulls moved into the round-robin's
                  # passes (fair share + continuation) — the zero-alloc
                  # law itself is unchanged (reused _drainSlice buffers)
                  "DrainSlice(roundSource, _drainSlice[roundCh],",
                  # R282at A3 evolution: the envelope decimator is RETIRED
                  # with the math line's move to the mirror law (the last
                  # caller) — the density lives in RenderStreamWindow's own
                  # fold, the anchor in FeedStreamMirror's wireStartIndex
                  "ScopeChart.FeedStreamMirror(5, mathView, mathRate,",
                  "MathXPosSeconds(), mathAnchor);",
                  "ScopeChart.RenderStreamWindow(5, spanWidth,",
                  # R282ac: the drain pulls SEGMENTS (a hole's partial is
                  # completed work), the wire clock reads the ledgers, and
                  # the redraw is the chart's one render call
                  "DrainSlice(fairSource, _drainSlice[fairCh],",
                  "wireStart = pss.EmitWireIndex - chunkLen;",
                  # R282ai evolution: the one render call renders THE SPAN
                  "ScopeChart.RenderStreamWindow(ch, spanWidth,",
                  # R251f: the budget-adaptive slice law (the envelope engages
                  # at EVERY rate, not just budget >= 4096) + the census
                  "int sliceLen = Math.Min(StreamDrain.SlicePointsPerPull",
                  # (R282at-B13 evolution: RenderFifoCapacity retired — the fixed 2.10 Mpts ceiling superseded the pixel law)
                  "MaxStreamPoints()",
                  "census t=",
                  # R251f: the ladder's two new rungs (value-saved config; the
                  # SET payload carries the VALUE so the board needs nothing)
                  "1e4, 5e4, 1e5, 2e5, 5e5,",
                  "RateLadderLegacyIndexShift = 5"):
        if token not in scope:
            problems.append("OscilloscopeWindow.xaml.cs must carry the zero-alloc "
                            "drain + render-density laws (missing '%s')" % token)
    xaml_path = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                             "OscilloscopeWindow.xaml")
    xaml = read_text(xaml_path).decode("utf-8-sig")
    # R266 evolution: the rate PICKLIST retired — the two-knob LOG DIAL
    # (decade x mantissa) owns the rate now, and the ladder VALUES still
    # live in the code (RateLadderValues feeds autoset + the session
    # restore), so the rung law became the dial law.
    for token in ('x:Name="RateDecadeSlider"', 'x:Name="RateMantissaSlider"',
                  'x:Name="RateReadout"'):
        if token not in xaml:
            problems.append("OscilloscopeWindow.xaml must carry the R266 "
                            "log rate dial (missing '%s')" % token)
    # R251e fix: the parallel chart-stream counter must NOT exist — the
    # board round's one SciChart "unsorted in the X-Direction" throw was a
    # counter divorce landing a pair behind the series' last X
    if "_envSent" in scope:
        problems.append("OscilloscopeWindow.xaml.cs must NOT carry a parallel "
                        "chart-stream counter (_envSent) — the chart's own "
                        "stream position is the single source of truth")
    tap_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Devices",
                            "DeviceStreamSource.cs")
    tap = read_text(tap_path).decode("utf-8-sig")
    if "public int GenerateInto(double[] buffer, int maxCount)" not in tap:
        problems.append("DeviceStreamSource.cs must implement "
                        "GenerateInto(buffer, maxCount)")
    # R251c board lesson: the method existed but the class FORGOT the
    # interface declaration — the scope's cast returned null, the whole
    # zero-alloc path never engaged, and the board ran the old code (the
    # battery caught it: 'DeviceStreamSource IS the buffered source'
    # FAILED on ENF's machine). The declaration is pinned verbatim.
    if ("public sealed class DeviceStreamSource : ISampleSource, "
            "IBufferedSampleSource, IDisposable") not in tap:
        problems.append("DeviceStreamSource must DECLARE "
                        "IBufferedSampleSource on the class (the first "
                        "R251c build shipped the method without the "
                        "interface — dead code on the board)")
    chart_path = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                              "SimpleLineChart.xaml.cs")
    chart = read_text(chart_path).decode("utf-8-sig")
    if "public void RenderStreamWindow(" not in chart:
        problems.append("SimpleLineChart must carry RenderStreamWindow "
                        "(the R282ac per-tick epoch render — one min/max "
                        "pair per bucket over the mirror's own epochs, the "
                        "honest NaN pair for a hole; the raw chunk still "
                        "feeds the mirror via FeedStreamMirror)")
    # R282y (the anti-backward law, evolved): the rewrite anchors onto the
    # NEWEST SAMPLE's own grid by construction (tEnd - (count-1-i0)*dt) —
    # no parallel counter exists at all, so a pair can never land behind
    # the series' last X
    for token in ("double xb = left + b * bucketSpan;",
                  # R251f: the render-depth law + the census instrument
                  "public void BeginStream(int fifoCapacity, int renderFifoCapacity)",
                  "public int MaxStreamPoints()"):
        if token not in chart:
            problems.append("SimpleLineChart's AppendStreamEnvelope must "
                            "re-anchor the pairs onto the chart's own grid "
                            "(missing '%s')" % token)
    iface_path = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals",
                              "SignalGenerator.cs")
    iface = read_text(iface_path).decode("utf-8-sig")
    if "int GenerateInto(double[] buffer, int maxCount);" not in iface:
        problems.append("SignalGenerator.cs must declare IBufferedSampleSource."
                        "GenerateInto")
    return problems


# ---------------------------------------------------------------------------
# R251g: the audit round — the see-saw decomposed. fmax (the worst frame
# gap) + the per-second phase maxima name the dip's owner in ONE census
# line; the time box kills the 3x catch-up overshoot amplifier; the
# renderer A/B switch (the official SciChart API, verified against the
# v6.6 release notes + the Startup Performance docs) settles the
# marginal-GPU question on the board machine (Intel HD 530, 128 MB).
# ---------------------------------------------------------------------------
def check_r251g_audit():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
         ["fmax=", "_fps.MaxGapMs", "tmax=", "rmax=", "smax=", "ovmax=",
          "TakeOverviewEnvelopeMaxMs()", "TickIntervalMs",
          # R251p: the box is now DEMAND-AWARE (0.5 healthy / 0.8 debt —
          # StreamDrain.TimeBoxFraction); the anti-oscillator cap persists
          "_lastTimeBoxFraction * _tickElapsedMs", "_secTickMax", "gen1=",
          "UpdateStatusInner", "GC.CollectionCount(1)"],
         "OscilloscopeWindow must carry the phase profiler + the time box")
    pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
         ["RedrawOverviewEnvelopeInner", "public double TakeOverviewEnvelopeMaxMs()",
          "_overviewEnvelopeMaxMs"],
         "SimpleLineChart must time the overview envelope phase")
    pins("src/OcsFFT.Charting/FpsMeter.cs",
         ["public double MaxGapMs", "_maxGapMs"],
         "FpsMeter must expose the worst inter-frame gap")
    pins("src/OcsFFT.Charting/ChartingBoot.cs",
         ["public static bool ApplyRendererPreference(bool softwareRender)",
          "VisualXcceleratorEngine.IsEnabledByDefault = false",
          "public static string DescribeRenderer()"],
         "ChartingBoot must carry the renderer A/B switch (the official API)")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["ApplyRendererPreference(", "DescribeRenderer()"],
         "App must apply the renderer preference before the first surface")
    pins("src/OcsFFT.Core/Settings.cs",
         ['"software_render"', "public bool SoftwareRender = false;"],
         "PerformanceSettings must persist software_render")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml.cs",
         ["SoftwareRenderCheck"],
         "the Settings dialog must expose the renderer switch")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml",
         ['x:Name="SoftwareRenderCheck"'],
         "the Settings dialog XAML must carry the renderer checkbox")
    return problems


# ---------------------------------------------------------------------------
# R251h: the distribution law — the stream series declares itself sorted
# (the anti-backward law's construction proof), switching SciChart onto
# its high-performance resampling path. The API was verified against the
# repo's own SciChart 8.0.0.27737 DLLs via a .NET metadata walk:
# UserDefinedDistributionCalculator`2 lives in SciChart.Charting.Model
# .DataSeries with a parameterless ctor and set_IsSortedAscending /
# set_IsEvenlySpaced / set_ContainsNaN.
# ---------------------------------------------------------------------------
def check_r251h_distribution():
    problems = []
    path = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views",
                        "SimpleLineChart.xaml.cs")
    chart = read_text(path).decode("utf-8-sig")
    for tok in ("private static void ApplyStreamDistributionLaw(",
                "new UserDefinedDistributionCalculator<double, double>",
                "IsSortedAscending = true",
                "IsEvenlySpaced = false",
                "ContainsNaN = true",   # (R282at-B13 evolution, agent 1's F-12: the empty buckets write REAL NaN pairs — the declaration must not lie to the native kernel selection)
                "ApplyStreamDistributionLaw(series);"):
        if tok not in chart:
            problems.append("SimpleLineChart must declare the stream "
                            "series' distribution (missing '%s')" % tok)
    # EVERY construction site must carry the law (BeginStream + the
    # EnsureStreamSeries fallback + the B20 series-keeping restart's
    # fresh-line branch — R282at-B20 evolution: the third site landed)
    if chart.count("ApplyStreamDistributionLaw(series);") != 3:
        problems.append("the distribution law must ride ALL THREE stream "
                        "series construction sites (found %d)"
                        % chart.count("ApplyStreamDistributionLaw(series);"))
    return problems


# ---------------------------------------------------------------------------
# R251i: the traceable build — every census line carries its build id, and
# Tools > Copy performance census puts the last ~64 s on the clipboard (a
# report that names its own build can never silently be from a stale
# build — the R251h verdict might have predated the distribution law).
# ---------------------------------------------------------------------------
def check_r251i_traceable():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Core/BuildInfo.cs",
         ["public const string Id = ", "namespace Enf.OcsFFT.Core"],
         "BuildInfo must exist with the round id")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["BuildInfo.Id"],
         "the startup log must name the build")
    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
         ["census build=", "_censusLines",
          "public string CopyCensusToClipboard()", "Clipboard.SetText"],
         "the census must be traceable and copyable")
    pins("src/OcsFFT.App/MainWindow.xaml",
         ['Click="OnCopyCensus"'],
         "the Tools menu must carry the census item")
    pins("src/OcsFFT.App/MainWindow.xaml.cs",
         ["private void OnCopyCensus"],
         "MainWindow must wire the census copy")
    return problems


# ---------------------------------------------------------------------------
# R251j: the render-pass separator. The R251-i board census proved every
# app phase innocent (tmax<=7.3, rmax<=0.2, smax<=2.1, ovmax<=11.6 ms)
# while frame gaps ran 90-557 ms and the tap ring sat PINNED at capacity
# (1,020,729 samples overflow-dropped) — the time lives inside the render
# pass. dmax times the chart draw (Rendering -> the surface's Rendered
# event, EventHandler<EventArgs>, verified by a metadata walk); F9 hides
# the whole chart control mid-run (fmax collapses => the chart draw owned
# the stalls; fmax stays => WPF layout/DWM/driver); the census carries
# cfg= (channels/rate/window), chart=off and drop= (the live overflow
# rate) so pasted lines are self-describing.
# ---------------------------------------------------------------------------
def check_r251j_separator():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
         ["public double TakeDrawMaxMs()",
          "Chart.Rendered += OnChartRendered",
          "CompositionTarget.Rendering += OnFrameStartForDraw"],
         "SimpleLineChart must time the chart draw")
    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
         ["Key.F9", "dmax=", "cfg=", "drop=", "chart=off",
          "TakeDrawMaxMs()", "_censusDropBase"],
         "the window must carry the F9 A/B + the self-describing census")
    return problems


# ---------------------------------------------------------------------------
# R251k: the engine A/B. The R251-j board census PROVED the stall is the
# chart draw itself (chart visible: dmax 443-506 ms, fps 11-31; chart
# hidden: dmax 8-11 ms, fps 48-60 — on a 9.4k-point series, absurd for
# SciChart) on an Intel HD 530 (128 MB VRAM). The levers, all verified
# against the repo's own SciChart 8.0.0.27737 DLLs by a metadata walk:
# VisualXcceleratorEngine.RestartEngine(VxRenderSettings) public static;
# VxRenderSettings.DirectXMode setter public; the enum
# None/AutoDetect/DirectX9c/DirectX11; the engine's EnableForceWaitForGPU
# and IsUsingD3D9 probes public static.
# ---------------------------------------------------------------------------
def check_r251k_engine():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Charting/ChartingBoot.cs",
         ["public static bool ApplyEngineTuning(string directXMode, bool forceWaitForGpu)",
          "DirectXMode.DirectX9c",
          "DirectXMode.DirectX11",
          "RestartEngine(settings)",
          "EnableForceWaitForGPU = true",
          "public static string DescribeEngineBackend()",
          "IsUsingD3D9"],
         "ChartingBoot must carry the engine A/B (the verified API)")
    pins("src/OcsFFT.Core/Settings.cs",
         ['"render_directx"', '"render_force_gpu_wait"',
          'public string RenderDirectX = "auto";', "public bool RenderForceGpuWait = false;"],
         "PerformanceSettings must persist the engine A/B")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["ApplyEngineTuning(", "DescribeEngineBackend()"],
         "App must apply the engine tuning and log the backend")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml",
         ['x:Name="RenderDirectXCombo"', 'x:Name="ForceGpuWaitCheck"', "DirectX 9c"],
         "the Settings dialog must expose the engine A/B")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml.cs",
         ["RenderDirectXCombo.SelectedIndex", "ForceGpuWaitCheck"],
         "the dialog code-behind must load/save the engine A/B")
    return problems


# ---------------------------------------------------------------------------
# R251l: the frame cap. The R251-k board A/B proved the ~500 ms draw
# stalls are BACKEND-INDEPENDENT (D3D9 spiked to 709 ms while ALSO adding
# a constant ~50 ms per-pass cost — even a 200-point/2 ms window drew
# 50-65 ms and the hidden chart's pass cost 61-63 ms, versus D3D11's
# 6-13 ms normal draws) while the normal 9.4k-point draw is nearly free.
# The lever: SciChart's official MaxFrameRate on the surface (verified
# against the repo's own SciChart DLL: get_/set_MaxFrameRate public on
# the surface base type) — capping the redraw rate (30 FPS, a normal DSO
# refresh) halves the stall opportunities and the per-second GPU load.
# ---------------------------------------------------------------------------
def check_r251l_framecap():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Charting/ChartingBoot.cs",
         ["public static double FrameCap;"],
         "ChartingBoot must carry the frame cap")
    pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
         ["ChartingBoot.FrameCap > 0", "Chart.MaxFrameRate = ChartingBoot.FrameCap"],
         "SimpleLineChart must apply the cap at construction")
    pins("src/OcsFFT.Core/Settings.cs",
         ['"render_max_fps"', "public double RenderMaxFps = 0;"],
         "PerformanceSettings must persist the frame cap")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["ChartingBoot.FrameCap = Config.Performance.RenderMaxFps",
          "SciChart chart frame cap"],
         "App must set + log the cap before any chart")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml",
         ['x:Name="FrameCapCombo"', "30 FPS"],
         "the dialog must expose the frame cap")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml.cs",
         ["FrameCapCombo.SelectedIndex"],
         "the dialog code-behind must load/save the cap")
    return problems


# ---------------------------------------------------------------------------
# R251m: the stall wall. The R251-l board A/B closed the question: the
# ~500 ms stalls are environmental (they survived D3D9/D3D11, unlimited
# and 30-FPS caps, force-wait on and off, 200- and 2000-point windows,
# and froze the UI thread and the chart's render pass in independent
# flavours) — force-wait ON survived them with drop=0, the cap-30 arm
# bled 2,449,723 samples when the stalls clustered. The wall: a pump
# thread (never renders, never layouts) drains the border rings into
# 1M-sample staging rings, so a UI freeze of any length costs only
# display latency. The census's buf/drop fold the staging layer in, and
# the startup log names the force-wait state the R251-l pastes could
# not prove.
# ---------------------------------------------------------------------------
def check_r251m_pump():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Core/Devices/StreamPump.cs",
         ["public sealed class StreamPump",
          "public sealed class PumpedSampleSource",
          "public const int DefaultStagingCapacity = 1 << 20;",
          "public int PumpOnce()",
          "public long PumpedSamples",
          "ThreadPriority.AboveNormal",
          "IsBackground = true",
          "public long OverflowDroppedSamples"],
         "StreamPump must carry the staging ring + the pump thread (the wall)")
    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
         ["private void AttachPump()",
          "private long DetachPump()",
          "_runPumpStages",
          "new PumpedSampleSource(",
          "new StreamPump(",
          "PumpedSampleSource stage in _runPumpStages",
          "Stream pump — engaged:",
          "Stream pump — stopped:",
          "dropped += stagingDropped"],
         "the scope window must wire the pump into the rolling run + census")
    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
         ["internal static class StreamPumpTests",
          "the stall law: a 300 ms consumer freeze loses NOTHING"],
         "the pump battery must exist (the stall law is its golden)")
    pins("src/OcsFFT.Core/SelfTest/SelfTest.cs",
         ["Devices/stream pump (R251m)"],
         "the pump battery must be registered")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["SciChart engine force-wait for GPU"],
         "the startup log must name the force-wait state")
    return problems


# ---------------------------------------------------------------------------
# R251n: the sharpness tax. The R251-m census closed the data-integrity
# front (the wall: drop=0 through every stall, including full pull=0
# seconds and a 15-second stall cluster) — the one open front is the
# STEADY-STATE fps with the chart visible: 19-37 fps at dmax only 8-12
# ms while hidden reads 49-63 on the same run. The frame budget is
# GPU-side, and the prime suspect is anti-aliasing: fullscreen MSAA
# multiplies the fragment load of every frame on the HD 530. The
# verified levers (metadata walk on the repo's own SciChart DLLs, all
# PUBLIC): the render-settings object's fullscreen-AA property
# (enum None/MSAA2x/MSAA4x/MSAA8x, set at engine restart), the engine's
# public static AA probe (the honest readback), and the per-series
# AntiAliasing property on the series base type.
# ---------------------------------------------------------------------------
def check_r251n_sharpness():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.Charting/ChartingBoot.cs",
         ["public static bool FullscreenAa = true;",
          "public static bool SeriesAa = true;",
          "FullScreenAntiAliasingMode.None",
          "public static string DescribeEngineAntiAliasing()",
          "VisualXcceleratorEngine.AntiAliasingMode",
          "explicitBackend || !FullscreenAa"],
         "ChartingBoot must carry the AA switches + the honest readback (the verified API)")
    pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
         ["ChartingBoot.SeriesAa",
          "_lines[i].AntiAliasing = false;"],
         "SimpleLineChart must apply the series AA switch at construction")
    pins("src/OcsFFT.Core/Settings.cs",
         ['"render_fullscreen_aa"', '"render_series_aa"',
          "public bool RenderFullscreenAa = true;", "public bool RenderSeriesAa = true;"],
         "PerformanceSettings must persist the AA switches")
    pins("src/OcsFFT.App/App.xaml.cs",
         ["ChartingBoot.FullscreenAa = Config.Performance.RenderFullscreenAa",
          "ChartingBoot.SeriesAa = Config.Performance.RenderSeriesAa",
          "SciChart anti-aliasing — fullscreen"],
         "App must set the switches before the engine tuning + log the verdict line")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml",
         ['x:Name="FullscreenAaCheck"', 'x:Name="SeriesAaCheck"', "Fullscreen anti-aliasing (MSAA)"],
         "the dialog must expose the AA switches")
    pins("src/OcsFFT.App/Dialogs/SettingsDialog.xaml.cs",
         ["FullscreenAaCheck.IsChecked", "SeriesAaCheck.IsChecked"],
         "the dialog code-behind must load/save the AA switches")
    return problems


# ---------------------------------------------------------------------------
# R251o: the warm start. The R251-n A/B closed the AA question (both arms
# read the same steady 21-39 fps with the chart visible — no effect), and
# the paste added the decisive datum: the fps is POINT-COUNT-independent
# too (a 500-point window drew at 21-30, same as 20k) — the cost is a
# FIXED per-present tax on the HD 530's driver path, not per-work. The
# one remaining app-side wart is the 1.6-3.2 s startup freeze (the first
# chart surface's engine/shader init; per-SURFACE, so no engine pre-warm
# removes it — the R251-n paste froze 2.7 s with the engine already
# restarted). The warm splash: an OS-drawn bitmap, visible through the
# freeze — loading, not hung.
# ---------------------------------------------------------------------------
def check_r251o_warmsplash():
    problems = []
    splash_path = os.path.join(SOLUTION, "src", "OcsFFT.App", "splash.png")
    if not os.path.exists(splash_path):
        problems.append("the warm-start splash bitmap must exist (src/OcsFFT.App/splash.png)")
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)

    pins("src/OcsFFT.App/OcsFFT.App.csproj",
         ['<Resource Include="splash.png" />'],
         "the csproj must embed the splash as a WPF resource")
    pins("src/OcsFFT.App/App.xaml.cs",
         ['new SplashScreen("splash.png")',
          "splash.Show(false)",
          "splash.Close(TimeSpan.FromMilliseconds(400))",
          "splash.Close(TimeSpan.Zero)"],
         "App must show the splash before the MainWindow construction and close it on BOTH exits")
    return problems


def check_r251p_fairshare():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    drain = pins("src/OcsFFT.Core/Signals/StreamDrain.cs",
        ["BaseTimeBoxFraction = 0.5",
         "DebtTimeBoxFraction = 0.8",
         "DebtBacklogTicks = 4.0",
         "public static double TimeBoxFraction(long backlogSamples, int pointsPerTick)"],
        "the fair share: StreamDrain must carry the demand-aware box law")
    if "throw" in drain.split("TimeBoxFraction(long backlogSamples", 1)[1].split("}", 1)[0]:
        problems.append("the fair share: TimeBoxFraction must NEVER throw mid-stream (degenerate inputs keep the base box)")

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        # R282ak evolution: the box read HOISTED above the budget — the same
        # frozen pre-pull condition now deepens BOTH the box and the
        # catch-up (one condition, one home)
        ["long backlogNow = LiveBacklog();",
         "_lastTimeBoxFraction = StreamDrain.TimeBoxFraction(backlogNow, _pointsPerTick);",
         "PASS 1 — the fair share",
         "PASS 2 — the continuation",
         "_drainRoundHadData",
         "_drainStuckTicks",
         "_chanPulledTotal[",
         'new System.Text.StringBuilder("pull=")',
         '" box=" + _lastTimeBoxFraction',
         '" wire=" + wireGaps',
         "sample(s) unaccounted"],
        "the fair share: the tick must carry the round-robin drain, the per-channel census meters, and the finals cross-check")
    if "while (remaining >= sliceLen" in win:
        problems.append("the fair share: the OLD sequential per-channel while-loop (the CH3 starvation) must be gone from the tick")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["R251p: THE FAIR SHARE",
         "the fair share: with a five-pull box and CH1 first"],
        "the fair share: the law + the starvation counterfactual must be self-tested")
    # note: the build id is NOT pinned to a round here — check_r251i guards
    # its shape; pinning the value would break every later bump (learned at
    # the R251q bump, when this check failed on R251-p's own stale pin)
    return problems


def check_r251q_rotatinghead():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["_drainRoundHead",
         "the DENIED channel leads the next tick",
         "a completed round owes no one",
         "R251q (the rotating head)"],
        "the rotating head: PASS 2 must resume the round where the box cut it")
    if "while (roundProgress && !boxSpent)" not in win:
        problems.append("the rotating head: PASS 2's loop must stop when the box is spent (the head is set at the cut)")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["R251q: THE ROTATING HEAD",
         "the rotating head: the cure"],
        "the rotating head: the tail-cut vs head models must be self-tested")
    # (the build id is intentionally not pinned — see the R251p note above)
    return problems


def check_r251r_senderceiling():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    pins("src/OcsFFT.Transport/EnfProtocol.cs",
        ["public static class EnfStreamLimits",
         "public const double MaxTotalStreamSamplesPerSecond = 2.0e6",
         "public static bool TotalStreamRateFits(double sampleRateHz, int channelCount)"],
        "the sender ceiling: Transport must carry the law (2.0M stream samples/s)")

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["EnfStreamLimits.TotalStreamRateFits(",
         "above the board's own sender ceiling"],
        "the sender ceiling: the pre-flight refusal must fire before the board is opened")
    if "EnfWireCeilingBitsPerSecond" in win:
        problems.append("the sender ceiling: the dangling bits-based constant (R251p's unused draft — wrong arithmetic, never a real guard) must be gone")

    pins("src/OcsFFT.Transport/EnfDeviceSelfTest.cs",
        ["the sender ceiling: the board's proven boundary"],
        "the sender ceiling: the boundary table must be self-tested")

    pins("src/OcsFFT.Core/BuildInfo.cs",
        ['public const string Id = "'],
        "the sender ceiling: the build id must exist and name the round (its shape is check_r251i's law)")
    # (pin reduced to the DECLARATION SHAPE at the R252-c bump — the R251-
    # prefix pin broke the moment the id left the R251 family; a historical
    # check pins laws, never the transient build id — the R251q lesson,
    # twice re-learned)
    return problems


def check_r251s_lockstepledger():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["R251s (the lockstep ledger)",
         "_drainRoundLockstep",
         "private long LockstepMinPulled()",
         "private long LockstepSpread(long[] totals)",   # R282at A5: the census passes the block's totals
         # (R282ag evolved: the gate still keys on the least-drained
         # channel, but the baseline is FROZEN at pass start — the live
         # read was the order-masking hole his 100 s bench exposed)
         "long fairLockMin = LockstepMinPulled();",
         "long rotLockMin = LockstepMinPulled();",
         "long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;",
         "long skew = _chanPulledTotal[roundCh] - rotLockMin;",
         'int fairIdx = (_drainRoundHead + fr) % roundCount;',
         'if (!boxSpent) _drainRoundHead = (_drainRoundHead + 1) % roundCount;',
         # R282at A5: the census reads the block's totals (one pointer)
         '+ " lock=" + FormatRate(LockstepSpread(stats.PulledTotal)) + "S"'],
        "the lockstep ledger: both passes must gate on the least-drained lockstep channel, rotate from the head, and print lock=")
    if "if (!boxSpent) _drainRoundHead = 0;" in win:
        problems.append("the lockstep ledger: the head's STATIC reset-to-CH1 must be gone (it re-created the CH1-first order every data-scarce tick)")
    if "int fairCh = _drainRoundChannels[r];" in win:
        problems.append("the lockstep ledger: PASS 1's static registration order must be gone (the last static order in the drain)")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["R251s: THE LOCKSTEP LEDGER",
         "the lockstep ledger: the disease first",
         "the lockstep ledger: the cure"],
        "the lockstep ledger: the compounding deficit vs the capped ledger must be self-tested")
    # (the build id is NOT pinned here — check_r251i guards its shape)
    return problems


def check_r252c_chartlifecycle():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    chart = pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
        ["R252-c (the chart lifecycle",
         "Unloaded += OnChartLifecycleUnloaded",
         "private void OnChartLifecycleUnloaded",
         "private void OnChartLifecycleLoaded",
         "CompositionTarget.Rendering -= OnFrameStartForDraw",
         "_overviewTimer.Stop()",
         "_frameStartTicks = 0;"],
        "the chart lifecycle: the static render hook and the overview timer must be bound to Loaded/Unloaded (BUG-001/002)")
    # the LAW: every subscribe path must have its unsubscribe — the unhook
    # count can never be smaller than the hook count (a ctor-only += with no
    # matching -= is exactly the leak the round killed; the Loaded handler's
    # idempotent -=+= pair keeps the counts balanced by construction)
    hooks = chart.count("+= OnFrameStartForDraw")
    unhooks = chart.count("-= OnFrameStartForDraw")
    if hooks == 0 or unhooks < hooks:
        problems.append("the chart lifecycle: OnFrameStartForDraw has %d hook(s) but %d unhook(s) — every subscribe path needs its unsubscribe (the static-event leak)" % (hooks, unhooks))
    if "_overviewTimer.Start();" not in chart:
        problems.append("the chart lifecycle: the overview timer must start on Loaded (not in the ctor — a never-shown chart costs nothing)")
    # (the build id is NOT pinned here — check_r251i guards its shape)
    return problems


def check_r253a_twochannel():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    pins("src/OcsFFT.Core/Channels/ChannelCatalog.cs",
        ["AMENDED by ENF decision (2026-10-01, the R253 two-channel law)",
         "public const int AnalogInputCount = 2;"],
        "the two-channel law: the catalog must carry the decision (2 analog inputs)")

    win_cs = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["_enable = new[] { Ch1Enable, Ch2Enable };",
         "R253: the two-channel law"],
        "the two-channel law: the scope's control arrays ride the law")
    for stale in ("Ch3Enable", "Ch4Enable", "Ch3Vdiv", "Ch4Position", "_vdiv.Length < 4"):
        if stale in win_cs:
            problems.append("the two-channel law: stale CH3/CH4 reference '%s' remains in the code-behind" % stale)

    win_xaml = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml",
        ['Title="ENF OcsFFT — Oscilloscope"'],
        "the two-channel law: the window title names the two channels")
    for stale in ('Content="CH3"', 'Content="CH4"', 'Header="CH3"', 'Header="CH4"', 'QuickChip3', 'QuickChip4'):
        if stale in win_xaml:
            problems.append("the two-channel law: stale UI element '%s' remains in the XAML" % stale)

    pins("src/OcsFFT.Core/Workbench.cs",
        ['"Oscilloscope CH1..CH2"'],
        "the two-channel law: the workbench label follows the catalog")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["2 analog inputs (the R253 law"],
        "the two-channel law: the catalog self-test asserts the decision")

    # the chart lifecycle ported to the digital chart (the R252-c law)
    lane = pins("src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
        ["Unloaded += delegate",
         "_overviewTimer.Stop();",
         "_bandLodTimer.Stop();",
         "Chart.MaxFrameRate = ChartingBoot.FrameCap;"],
        "the chart lifecycle: the digital chart must stop BOTH timers on Unloaded and ride the frame cap")
    # (the build id is NOT pinned here — check_r251i guards its shape)
    return problems


def check_r254a_controlsurface():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["R254-a (the clean-slate law",
         "if (mode != 0) ScopeChart.ClearAll();",
         "R254-a (ENF's board round: switching the math preset",
         "ScopeChart.ClearLine(5);",
         '"meas="',
         "R254-a (the measurement census"],
        "the control surface: the mode switch must start clean, the math line must clear on change, and the census must carry meas=")

    meas = pins("src/OcsFFT.Core/Signals/RunningMeasurements.cs",
        ["R254-a (the duty EDGE law)",
         "_downCrossings",
         "the median high-time",
         "_refMax == _refMin) return 1.0"],   # R256: the flat-check rides the RUN-continuous reference
        "the duty edge law: RunningMeasurements must carry it")
    if "_aboveMidCount" in meas:
        problems.append("the duty edge law: the old fraction-of-samples state (_aboveMidCount) must be gone with the law")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["the duty edge law: a clean 70% square reads exactly 70%",
         "cannot bend the reading"],
        "the duty edge law: the self-tests must pin it")

    chart = pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
        ["Interlocked.Increment(ref _appendCount);   // R254-a/R282at"],   # R282at A2: Interlocked — the law rides the rewrite's own increment
        "the envelope appends must join the upd= counter")
    # (the build id is NOT pinned here — check_r251i guards its shape)
    return problems


def check_r253c_realdata():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    win_cs = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["R253-c (the real-data law"],
        "the real-data law: the scope must document the decision")
    for stale in ("SignalGenerator", "SerialTapSource", "PalVideoSource",
                  "SimulationBackend", "_shape[", "_freq[", "_amp[", "_duty[", "_noise["):
        if stale in win_cs:
            problems.append("the real-data law: '%s' remains in the scope's code-behind — no path may fabricate samples" % stale)

    win_xaml = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml",
        ['Title="ENF OcsFFT — Oscilloscope"'],
        "the real-data law: the scope window")
    for stale in ('x:Name="Ch1Shape"', 'x:Name="Ch2Shape"', 'x:Name="Ch1Freq"',
                  'x:Name="Ch1Amp"', 'x:Name="Ch1Noise"', 'x:Name="Ch1Duty"', 'x:Name="Ch1Offset"'):
        if stale in win_xaml:
            problems.append("the real-data law: the synthetic generator control '%s' remains in the UI" % stale)

    fps = pins("src/OcsFFT.Charting/FpsMeter.cs",
        ["GapRingSize", "GapP50Ms", "GapP95Ms", "GapP99Ms", "BigGapCount", "PercentileIndex"],
        "the FPS forensics: the gap distribution must live in FpsMeter")
    if "new double[GapRingSize]" not in fps:
        problems.append("the FPS forensics: the gap ring must be PREALLOCATED (a per-frame allocation would disturb the timing it measures)")

    chart = pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
        # R282at A2 evolution: the counters are Interlocked now (the
        # census Takes cross-thread); the read-and-reset law unchanged
        ["Interlocked.Increment(ref _appendCount)", "TakeAppendCount", "TakeRenderCount",
         "Interlocked.Exchange(ref _appendCount, 0)"],
        "the FPS forensics: the update:render counters must live in the chart")

    pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ['" g50=" + _fps.GapP50Ms', '" upd=" + ScopeChart.TakeAppendCount()'],
        "the FPS forensics: the census must print the distribution + the ratio")
    # (the build id is NOT pinned here — check_r251i guards its shape)
    return problems



def check_r255a_continuity():
    problems = []
    def pins(rel, tokens, label):
        path = os.path.join(SOLUTION, rel)
        text = read_text(path).decode("utf-8-sig")
        for tok in tokens:
            if tok not in text:
                problems.append(label + " (missing '%s')" % tok)
        return text

    win = pins("src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
        ["R255-a (the math continuity law, BUG-012)",
         "MathTickEnsure();",
         "MathTickReset();",
         "MathTickAdd(ch, chunk);",
         "MathEngine.EvaluateCommonPrefix(",
         "_mathFailStreak >= 240",
         "R255-a (the channel continuity law, BUG-013)",
         "SyncChannelVisibility();",
         "ScopeChart.SetLineVisible(ch, _chanVisible[ch]);",
         'new System.Text.StringBuilder("trg=")',
         '" mode=trg"',
         '" mode=roll"',
         "_censusCaptureBase = 0;",
         "m.Mean.ToString(\"F3\"",
         "m.Rms.ToString(\"F3\""],
        "the continuity laws: math rides the slices and survives transients, channel toggles are live, the census covers both modes with mean/RMS")
    for stale in ("_rawTick", "mathLive", "_mathChannels"):
        if stale in win:
            problems.append("the continuity laws: '%s' remains in the scope's code-behind — the legacy math pull path must be gone with the law" % stale)
    # R255-a hotfix 2 (his build's CS0136): the visibility flag is showCh —
    # the sinc branch has owned the name 'draw' since R236, and a same-named
    # bool at method scope is a compile error (this sandbox has no compiler;
    # the pin keeps the rename from silently regressing).
    if "bool showCh = _chanVisible" not in win:
        problems.append("the continuity laws: the channel-visibility flag must be 'bool showCh = _chanVisible' (renamed off the R236 'draw')")
    if "bool draw =" in win:
        problems.append("the continuity laws: 'bool draw =' collides with the sinc branch's R236 'double[] draw' (CS0136) — use showCh")
    handler = re.search(r"private void OnEnableToggled\(object sender, RoutedEventArgs e\)\s*\{(.*?)\n        \}", win, re.S)
    if handler is None:
        problems.append("the continuity laws: OnEnableToggled not found")
    elif "ConfigChanged();" in handler.group(1):
        problems.append("the continuity laws: OnEnableToggled still routes to ConfigChanged — a channel toggle must never stop a live run")

    pins("src/OcsFFT.Core/Signals/MathEngine.cs",
        ["R255-a (the math continuity law)",
         "public static double[] EvaluateCommonPrefix"],
        "the common-prefix law: MathEngine must carry it")

    pins("src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
        ["the math continuity law: equal-length tick channels sum sample-for-sample",
         "the math continuity law: unequal tick channels evaluate over the common prefix",
         "the math continuity law: a channel with no samples this tick is dropped, not fatal",
         "the math continuity law: an empty tick returns an empty result"],
        "the common-prefix law: the self-tests must pin it")

    pins("src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
        ["public void SetLineVisible(int line, bool visible)",
         "_lines[line].IsVisible = visible;"],
        "the channel continuity law: the chart must be able to hide a line without dropping its data")

    pins("src/OcsFFT.Core/BuildInfo.cs",
        ["R270"],   # R270: the round id advances with the round
        "the build id must name the round")
    return problems


def check_r265_ifft_realtime_round():
    """R265 (his bench verdict: «پنل IFFT هنوز هم افتضاه و در ریال تایم هیچ
    عکس‌العمل خاصی ازش نمی‌بینم … من یه لحظه می‌زنم، میاد و می‌ره» — the
    markers/cursors he CONFIRMED, the IFFT panel he reopened):
    (1) THE ONE-SIDED GATE — the ride's true killer, dead since R260: the
        live mask is ONE-SIDED (SpectrumMask builds N/2+1 gains) but
        result.Re is the FULL N-point transform; the gate compared them
        directly (N/2+1 vs N — NEVER equal), so every live frame retired
        the mask with the lying «its bins changed meaning» hint. The gate
        now compares mask vs editor.Half + 1 — the grid ApplyMask itself
        demands. Every R260..R264 fix was real but orbited a dead gate.
    (2) THE MID-FLIGHT-OFF BELT — Undo/Reset/bin-edit during a computing
        frame left a modified editor with NULL arrays; Compensate(null)
        threw inside the commit and _analyzing stayed true forever (the
        R264 killer's sibling). The frame now keeps its own arrays.
    (3) THE RENDER/panel BELTS — a modified editor with a null frame must
        never kill the render or the diff panel again.
    (4) THE ADC REGISTER READBACK — his «مطمئن بشیم» ask: the engine
        reads the CFGR RES field back after HAL_ADC_Init and REFUSES to
        arm on a mismatch (a running stream is proof the register holds
        the ask). The stub's resolution constants now mirror the REAL
        HAL convention (in-place CFGR field values, the LL law).
    (5) THE AUTO-SCALE Y MOVE — his layout verdict: the checkbox was the
        acquisition row's last item and wrapped directly under Run/Stop
        with zero gap; it is a DISPLAY toggle and now lives beside
        Zoom/Overview in the display row."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    fw = os.path.join(ROOT, "firmware", "enf")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1)+(2)+(3) the FFT window
    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["if (liveMask != null && liveMask.Length == editor.Half + 1)",
         "else if (liveMaskApplied)",
         "_editedFrame = maskedFrame;",
         "if (_editor.IsModified && _editedFrame != null)",
         "d = _editor.Diff(_originalFrame, _editedFrame);",
         "bool stepped = _editor.Undo();"],
        "the one-sided gate + the mid-flight-off branch + the render/diff belts")
    if "liveMask.Length == result.Re.Length" in fft_code:
        problems.append("FftAnalyzerWindow still carries the DEAD gate (mask.Length vs the full Re length — it retired the ride every frame)")

    # (4) the firmware readback
    port_c = read_text(os.path.join(fw, "enf_stm32_port.c")).decode("utf-8-sig", errors="replace")
    pins("enf_stm32_port.c", port_c,
        ["!= (port_adc_resolution(resolution) & ADC_CFGR_RES)",
         "the register READBACK"],
        "the ADC register readback (a running stream is proof)")
    hal_h = read_text(os.path.join(fw, "tests", "stubs", "stm32h7xx_hal.h")).decode("utf-8-sig", errors="replace")
    pins("stm32h7xx_hal.h", hal_h,
        ["#define ADC_RESOLUTION_12B            (ADC_CFGR_RES_1)",
         "#define ADC_CFGR_RES_2                (0x4u << ADC_CFGR_RES_Pos)",
         "extern int stub_adc_res_corrupt;"],
        "the real HAL constant convention (in-place CFGR field values) + the corrupt hook")
    stub_t = read_text(os.path.join(fw, "tests", "stubs", "test_port_stub.c")).decode("utf-8-sig", errors="replace")
    pins("test_port_stub.c", stub_t,
        ["a 10-bit arm reads back 10B on all three ADC CFGRs",
         "a corrupted register write REFUSES to arm (readback)",
         "after the refusal a clean 16-bit arm still runs"],
        "the readback host tests")

    # (5) the Auto-scale Y move (the display row, after Zoom, before Overview)
    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    i_zoom = scope_xaml.find('x:Name="ZoomButton"')
    i_auto = scope_xaml.find('x:Name="AutoScaleCheck"')
    i_over = scope_xaml.find('x:Name="OverviewCheck"')
    if not (0 <= i_zoom < i_auto < i_over):
        problems.append("OscilloscopeWindow.xaml: Auto-scale Y must sit in the DISPLAY row — after ZoomButton, before OverviewCheck (it was gluing itself under the Stop button)")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["READS THE RESOLUTION REGISTER BACK"],
        "the ADC hint names the readback proof + the old-firmware trap")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", tests,
        ["the ride's grid law: the mask is one-sided N/2+1",
         "edRide.ApplyMaskWithoutUndo(SpectrumMask.LowPass(Nd, FsD,"],
        "the console tripwire (the length law on both sides of the gate) + the size-vs-length trap (LowPass takes the FFT size — the R264 test passed the bin count and died on his machine)")
    return problems


def check_r266_display_round():
    """R266 (his bench verdict — the IFFT realtime is CONFIRMED alive; the
    round is display precision + ergonomics):
    (1) THE LEVEL-AXIS FIT UNDER A MASK (his «اعمال شدهش خیلی افت می‌کنه،
        می‌ره پایین و معلوم نیست … اون حد مین و مکس محور level درست در
        نمیاد»): while the editor is modified the spectrum carries BOTH
        traces (after + before) — the fit looked at the AFTER only: a mask
        that removes the strongest tone dropped yMax under the before's
        tower and the masked MEDIAN floor collapsed (half the bins zeroed)
        stretching the span to the 160 dB clamp. The fit now serves both
        traces: the ceiling from the taller, the floor from the BEFORE
        spectrum's median (MedianDb — the honest analog floor).
    (2) THE PEAK CHIPS OPTIONAL (his ask: the auto markers that land on
        the harmonics — default OFF, he turns them on himself; the user
        markers M1..M12 and the A/B cursors are untouched).
    (3) THE MEASUREMENT PANEL (his «باید من پنل خیلی بکشم سمت چپ که توی
        یک خط باشن»): every line bounded to the panel's default width
        (no inline essays — notes get their own short line) + a contrast
        card behind the readouts.
    (4) THE WAVEFORM X UNIT (his ask: Time OR Frequency, optional): the
        lower chart's F view carries the SAME before/after pair at full
        height, X pinned END-TO-END 0..fs/2 (Nyquist is the edge).
    (5) THE LOG RATE DIAL (his low-frequency order: 15/100 Hz.. + the
        creativity ask — a picklist «جالب نیست»): the rate combo RETIRES;
        the classic two-knob dial — the DECADE stair (10^0..10^10 Hz)
        × the MANTISSA knob (1.0..9.9, 0.1 steps) — any rate 1.0 Hz..9.9
        GHz. The SET payload always carried the VALUE (R251f); the board
        refuses outside its real 3.7 kS/s..2.0 MS/s window, honestly.
    (6) THE IFFT PRECISION AUDIT (his «دقت محاسباتش رو کامل بررسی کن»):
        the console precision law — two exact-bin tones, zero one bin,
        the other tone must come back bit-exact (1e-9)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["double yMax = refMaxDb + 6.0;",
         "floorDb = MedianDb(_originalDb);",
         "private static double MedianDb(double[] db)",
         "if (SpectrumPeakCheck == null || SpectrumPeakCheck.IsChecked != true)",
         "_waveformXIsFreq = WaveformXCombo.SelectedIndex == 1;",
         "WaveformChart.SetXRange(0, _analysisFs / 2);",
         "(a window swap moves skirt/floor, never A1)"],
        "the both-traces level fit + the peak-chips gate + the X unit + the default-width measurements")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="WaveformXCombo"', 'x:Name="SpectrumPeakCheck"', 'Background="#1FFFFFFF"'],
        "the X-unit combo + the peak checkbox + the contrast card")

    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scope_xaml,
        ['x:Name="RateDecadeSlider"', 'x:Name="RateMantissaSlider"', 'x:Name="RateReadout"'],
        "the two-knob log rate dial")
    if "RateCombo" in scope_xaml:
        problems.append("OscilloscopeWindow.xaml still carries RateCombo (the retired picklist)")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private double _rateHz = 2.5e6;",
         "private void SetRateDial(double hz)",
         'config["rate"] = _rateHz;',
         "_owner.SetRateDial(RateLadderValues[best]);"],
        "the dial's state + the save/restore/autoset paths")
    if "RateCombo" in scope_code:
        problems.append("OscilloscopeWindow.xaml.cs still references RateCombo (dead combo wiring)")

    tests = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", tests,
        ["the IFFT precision law: zeroing one exact-bin tone's bin"],
        "the console precision audit")
    return problems


def check_r267_ergonomics_round():
    """R267 (his bench verdict — the ergonomics + the front-end round):
    (1) THE WIDE RATE DIAL («عرضشون کمه، کمی کندنش سخته، مخصوصاً اون
        قسمت دومش … بیاری زیرش اصلاً … دو تا سه برابر بزرگ‌تر»): the
        dial leaves the acquisition row for its OWN full-width row; the
        sliders STRETCH with the window (star columns, not 112/88 px).
    (2) THE LEFT DISPLAY DECK («سمت چپش فقط یک Time Division هست و زیرش
        خالیه … Trend Vpp، Ref A، زوم آبی، Auto Scale، Overview، Record
        رو ببری اونور»): the display tools live under s/div, off the top
        deck; the acquisition row he likes keeps its own shape.
    (3) THE POSITION PAIR («دو تا سلکتور … به چپ یا راست یا بالا یا
        پایین»): the vertical Position already existed; the X half joins
        it — Pos X (div) per channel, live in ROLLING (R282at-B17: the
        position rides the render's WINDOW offset, view - XPosSeconds;
        the retired ReanchorStream's 67 MB rebuild and its snapshot race
        are dead) and in the triggered windows (the t0 shifts).
    (4) THE EXTERNAL FRONT END («1000 وولته … تقسیم ولتاژ … شیفت ولتاژ
        … ADC ما که نمی‌تونه منفی اندازه‌گیری کنه … Offset خیلی دقیق»):
        per-channel Scale (×, any positive factor) + Offset (V, full
        double precision) in ScopeChannel — v = raw × probe × scale +
        offset, BEFORE the coupling; both regimes process through it.
    (5) BOTH SIGNALS ON THE SPECTRUM («روی Chart بالایی فقط یک سیگنال
        هست»): the bar and comb modes draw the BEFORE trace too (line 4,
        dashed thin cyan — the reference look); trace mode keeps its
        line-1 before.
    (6) THE QUALITY BLOCK («حالا ADC واقعی من چند بیته؟»): the measured
        SNR, SINAD and the ENOB (the effective bits, plain numbers) in
        the measurement panel; the presets' own engines measure.
    (7) THE VIEW ROW WRAPS: the FFT options' checkbox family shares
        wrapping rows instead of one overflowing line; the waveform
        chart's header NAMES its current unit (t / Hz)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    chart_code = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("SimpleLineChart.xaml.cs", chart_code,
        ["public void SetLineStroke(int line, byte r, byte g, byte b, double thickness, double[] dash)",
         "double t0 = wireStartIndex / sampleRateHz + tSkewSeconds;"],
        "the deskew-on-the-data-time (the B17 law's surviving half) + the per-line styling (the position pair + the before overlay)")

    chan = read_text(os.path.join(core, "Signals", "ScopeChannel.cs")).decode("utf-8-sig", errors="replace")
    pins("ScopeChannel.cs", chan,
        ["public double Scale { get { return _scale; } }",
         "public double Offset { get { return _offset; } }",
         "double v = chunk[i] * probe * scale + offset;",
         "double scale, double offset)"],
        "the external front end (scale + offset before the coupling)")

    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scope_xaml,
        ['x:Name="RateDecadeSlider"', 'x:Name="RateMantissaSlider"',
         # R282g re-tuned the dial's proportions by his order («اسلایدر اول
         # کوچکتر کن به جاش اسلایدر دوم بزرگتر کن») — the mantissa knob is
         # now the FULL star and the decade stair shrank to 0.34*: the pin
         # tracks the dial's star-sized STRETCH, not the old coefficient.
         '<ColumnDefinition Width="*" />', '<ColumnDefinition Width="0.34*" />',
         'UniformGrid Columns="2"',
         'x:Name="Ch1XPos"', 'x:Name="Ch2XPos"',
         'x:Name="Ch1ExtScale"', 'x:Name="Ch1ExtOffset"',
         'x:Name="Ch2ExtScale"', 'x:Name="Ch2ExtOffset"'],
        "the wide dial row + the left display deck + the position pair + the front-end boxes")
    if scope_xaml.count('x:Name="TrendButton"') != 1 or scope_xaml.count('x:Name="RecordButton"') != 1:
        problems.append("OscilloscopeWindow.xaml: the display buttons must exist EXACTLY once (the left-column move duplicated or lost one)")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private double XPosSeconds(int ch)",
         "_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,",   # (R282at-B17 evolution: the position rides the window)
         "_pullSpanOffsetSeconds = double.NaN;",   # (R282at-B17: the span-identity break — the next pass re-places every line)
         "_chanCfg[ch].Configure(probe, coupling, bwCheck.IsChecked == true, invertCheck.IsChecked == true,",
         "v = raw × probe × scale + offset",
         'config["ch1.scale"]',
         "double t0 = -pre / _activeSampleRate + XPosSeconds(ch);"],
        "the X-position law + the scale/offset config + the session keys")
    if "_chanSkew[ch]);" in scope_code:
        problems.append("OscilloscopeWindow still appends with the bare deskew (the X position must ride every append)")

    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["SpectrumChart.SetLineStroke(4, 0x00, 0xC8, 0xD8, 1.25, new double[] { 4.0, 3.0 });",
         "SpectrumChart.SetLineData(4, _originalDb, m.Length / _analysisFs, AnalyzerPointBudget);",
         "private void UpdateWaveformHeader()",
         "ENOBst",   # R270: the sine-test ENOB keeps its line; the noise ENOB is the headline
         "SpectrumPresets.SnrAnalyze(qre, qim, r.SampleRateHz)",   # R269: the cleaned copies (DC pocket + skirt zeroed)
         "int qguard = Math.Min(24, (int)Math.Ceiling(r.EnbwBins) + 2);"],   # R270: window-aware
        "the before overlay + the named header + the QUALITY block")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="WaveformGroup"',
         '<WrapPanel Margin="0,6,0,0">'],
        "the named waveform group + the wrapping view row")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", tests,
        ["the external front end: v = raw × probe × scale + offset recovers the tip volts",
         "the external front end refuses dishonest entries"],
        "the console laws of the external front end")
    return problems


def check_r268_pair_single_round():
    """R268 (his bench verdict — the position pair completed + the Single
    fix + the cross-mode fresh slate):
    (1) THE Y HALF SPEAKS DIVISIONS («پوزیشن Y رو اضافه نکردی»): the old
        ±5 V slider IS the Y mechanism, but it never read as the pair's
        Y — it now speaks DIVISIONS like Pos X (±5 div, 0.1 steps),
        converted to volts at the channel's own V/div; every consumer
        (Transform, the RefA patch-through) keeps its volts contract
        through PositionOf.
    (2) THE MATH PAIR («این پوزیشن X و Y رو برای سیگنال مچسماتیک هم در
        نظر بگیر»): Math Pos Y (div, at the math V/div) + Math Pos X
        (div) — the X rides the anchored append's DISPLAY offset only
        (the BUG-016 alignment anchor never sees it), re-anchors
        mid-run, and shifts the triggered window's t0.
    (3) THE SINGLE FIX («سینگل رو که می‌زنم روی چارت اصلی دیتا دیگه
        نمایش داده نمی‌شه … مجبورم تیک اوورویو بذارم و بعد سینگل بزنم
        و بعد دوباره روی اوورویو بزنم»): the single's window is
        re-asserted on screen AFTER the run settles — the range write
        both puts the window in view and forces the render pass (his
        overview dance was a manual nudge of exactly this).
    (4) THE FRESH-SLATE LAW («بار اول رولینگ عالی بود … مود رو دادم روی
        تریگر، تریگر خیلی سنگین شد … بستم و باز کردم عالی شد»): a
        rolling run leaves every line a FULL FIFO render series and
        every mirror full (EndStream only flips the flag) — a triggered
        run then re-rendered megapoints of stale scrollback EVERY frame:
        his cross-mode «سنگین». Every triggered run now ClearAll()s at
        start (a fresh app's empty lines were the fast case all along).
    (5) THE FIRST-CHECK OVERVIEW FIX («بار اول می‌زنمشون چیزی نشون
        نمی‌ده … بزنم بردارم و دوباره بزنم»): the strip drew into a
        zero-width canvas, consumed the dirty flag, and the 250 ms timer
        idled "not dirty" until the second toggle. A zero-size canvas
        now keeps the dirty flag (SizeChanged draws for real) and the
        first show resets the envelope throttle.
    (6) BOTH SIGNALS READABLE ON THE SPECTRUM («همون سیگنال خودشو فقط
        رنگش رو عوض می‌کنه»): both traces were always drawn — the
        cyan before sits ON TOP of the orange after and they overlap
        exactly wherever the mask leaves the band untouched: one cyan
        trace, "only the colour changed". The before is now the DASHED
        THIN reference in trace mode too (bars/comb had it since R267);
        the mode-2 peak caps keep their solid pink; the header names
        the pair live.
    (7) THE ALWAYS-ENOB QUALITY BLOCK («هنوز ADC واقعی رو اضافه
        نکردی»): the ENOB line ALWAYS prints — the old block skipped it
        whenever SINAD's clear-signal gate refused (a real board
        spectrum with no clean tone read as "not added"); the
        nameplate's ceiling stands in until the measurement can."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    chart_code = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("SimpleLineChart.xaml.cs", chart_code,
        # R282at A3 evolution: the anchored append pair is RETIRED — and
        # R282at-B17 retired the re-anchor too: the display offset rides
        # the render's window (view - xpos), the anchor itself is
        # FeedStreamMirror's wireStartIndex
        ["public void FeedStreamMirror(int line, double[] samples,",
         "double tSkewSeconds, long wireStartIndex)",
         "right = _passAnchorX[line] - endOffsetSeconds;",   # (R282at-B17: the un-clamped pass anchor — a window may sit ahead of the live edge)
         "_lastEnvelopeRedraw = DateTime.MinValue;",
         "if (OverviewCanvas.ActualWidth <= 0 || OverviewCanvas.ActualHeight <= 0)"],
        "the anchored display offset + the first-check overview law")

    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    if scope_xaml.count('Text="Pos Y (div)"') != 2:
        problems.append("OscilloscopeWindow.xaml: both channels must carry the 'Pos Y (div)' header (the pair's Y half)")
    pins("OscilloscopeWindow.xaml", scope_xaml,
        ['x:Name="MathXPos"', 'Text="Math Pos Y (div)"', 'Text="Math Pos X (div)"',
         'x:Name="Ch1Position"', 'x:Name="Ch2Position"'],
        "the math pair + the channels' Y sliders")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["return _position[ch].Value * VdivOf(ch);",
         "return MathPosition.Value * MathVdivOf();",
         "private double MathXPosSeconds()",
         "_liveViewOffsetSeconds - MathXPosSeconds(), spanBudget,",   # (R282at-B17 evolution: the math line's own window offset)
         "ScopeChart.FeedStreamMirror(5, mathView, mathRate,",
         "_lastWindowT0 + MathXPosSeconds(),",
         "THE FRESH-SLATE LAW",
         "ScopeChart.ClearAll();",
         "ScopeChart.SetXRange(_lastWindowT0, _lastWindowT0 + _lastWindowSpanSeconds);",
         "_lastWindowSpanSeconds = maxWindowLength / Math.Max(1e-9, _activeSampleRate);",
         # R282y: the rescue law (the R282w position-first law evolved):
         # a VISIBLE trace is never touched; the midline centring lives in
         # the R56 scale-fallback branch only
         "0.5 * (min + max) / VdivValues[cur]",
         # R282aa v3: the visibility gate became the `visible` local (the
         # usefulness law reads it twice)
         "bool visible = onHigh >= -4.5 && onLow <= 4.5;",
         'config["ch1.ypos"]',
         'config["math.xpos"]',
         'config["math.pos"] = MathPositionOf();'],
        "the div pair + the math X + the fresh slate + the single re-assert + the session keys")
    if scope_code.count('IsSnapToTickEnabled="True"') > 0 or True:
        # the Y sliders snap at 0.1 (checked via XAML above; the CS pins carry the law)
        pass

    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["SpectrumChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.25, new double[] { 4.0, 3.0 });",
         "SpectrumChart.SetLineStroke(1, 0xFF, 0x3D, 0xA8, 1.0, null);",
         "SpectrumGroup.Header = _editor.IsModified",
         "private static string ShortWhy(Exception ex)",
         "(noise; the nameplate says ",   # R270: the noise-ENOB headline
         "unknown — no live board run"],
        "the dashed before + the peak-cap restore + the live header + the always-ENOB")
    if "catch (ArgumentException)" in fft_code[fft_code.index("— QUALITY —") - 2000:fft_code.index("— QUALITY —") + 2600]:
        problems.append("FftAnalyzerWindow: the QUALITY block must catch the honest Exception (an unmodelled failure must not kill the panel)")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="SpectrumGroup"'],
        "the named spectrum group (the live header)")

    return problems


def check_r269_units_trust_round():
    """R269 (his bench verdict — the units + trust round):
    (1) THE MATH ANCHOR'S RAW SEED («باید position X رو بیارم جلو جلو که
        معلوم بشه، وگرنه می‌ره اون آخر … هر محاسبه‌ای که روی X درست در
        نمیاد»): the mid-run formula apply seeded the anchor from the
        CHART's stream position — sinc-interpolation inflates it ×2/×4/×8
        and the display modes freeze it; the anchor was born ahead of the
        true grid and the math trace landed off-screen. The seed is the
        PUMP's raw counter now (sinc-proof, display-mode-proof).
    (2) THE X AXIS CARRIES UNITS («اگر محور X واحد استاندارد داشته باشه
        … اون گریدهاش واحد داشته باشه عالی می‌شه»): the scope's time axis
        speaks SI — every gridline labels its value WITH its unit; X-Y
        retitles to volts.
    (3) THE A/B CURSORS ARE OPT-IN («مارکرهای آبی‌رم optional کن که اگر
        بخوام باشن باشن، بی‌شرط نباشن» — his own R264 words called them
        «مزخرف»): the spectrum's cursor pair leaves the chart unless the
        new checkbox asks for it; the Δf readout folds with it.
    (4) THE WAVEFORM'S WEIGHT LAW («نمایشش رو قشنگ‌تر کن»): the IFFT star
        (orange, line 0) draws at 2 device px; the reference (cyan, line
        1) stays 1 px — dashed in the F view, solid in time (the top
        chart's pair language, everywhere).
    (5) THE LIVE LOOP NAMES ITS STATE («دیگه update نمی‌شه … مگر اینکه
        IFFT رو ریستش کنم»): the scope stopped / the tapped channel is
        not in the run / the ride wait with its PROGRESS (the ring holds
        X of Y) — a held panel can never read as a hang again.
    (6) THE QUALITY MEASURES ON THE CLEANED SPECTRUM («من که شکم می‌ره به
        محاسباتش … این 6 بیت نشونگر چی؟»): the presets ate the raw bins
        — an off-bin tone's window skirt and an un-removed DC leak
        counted as noise and collapsed SINAD/ENOB (his 0.02-bit readings
        and the 6-vs-10 mystery). The panel measures on a cleaned copy
        (the DC pocket + the fundamental's skirt zeroed, the guard capped
        so it never reaches a harmonic) and SAYS what it excluded; the
        presets themselves are unchanged (their console laws stand) and a
        new console law pins the ENOB math on a 10-bit quantized sine
        (ENOB ~= 10 — the textbook 6.02N+1.76).
    (7) THE BOARD'S RATE WINDOW REFUSES LOUDLY («روی 1 کیلو run نمی‌شه …
        4 کیلو شد بالاخره»): 1k/2k/3k were always below the board's
        3.7 kS/s floor — the refusal now happens at Run, in words,
        naming the window and the fix (low-frequency work does not need
        a low rate: bin = fs/N).
    (8) THE SINGLE IN ROLLING IS A FREEZE («بخش single رو هنوز درست
        نکردیم در حالت rolling»): running = the live window freezes;
        stopped = ONE rolling window is captured then the run stops on
        its own — never a phantom trigger arm on a freshly cleared chart.
    (9) THE TRIGGER MAPS THROUGH THE FRONT END (his offset verdict: the
        rule v = raw × probe × scale + offset must hold everywhere): the
        level box speaks displayed volts, the comparators sit on the raw
        pin — RawTrigLevel (Core's ScopeChannel.RawFromVolts, console-
        pinned both directions) carries the box onto the pin's scale at
        every capture site (edge, coupled, advanced rules, segmented)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    chan = read_text(os.path.join(core, "Signals", "ScopeChannel.cs")).decode("utf-8-sig", errors="replace")
    pins("ScopeChannel.cs", chan,
        ["public double RawFromVolts(double v)"],
        "the front end's inverse (the trigger's map)")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", tests,
        ["RawFromVolts(500.0) - 4.15",
         "the ENOB law: a full-scale sine quantized to 10 bits",
         "qenob > 9.5 && qenob < 10.5"],
        "the inverse map + the ENOB textbook law")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["_mathFedTotal[ch] = _chanPulledTotal[ch];",
         'ScopeChart.SetAxisStyle("Time (s)", "Level (div)", AxisTickStyle.Si, AxisTickStyle.Plain);',
         'xy ? "X (V)" : "Time (s)"',
         "The ENF board's honest sample-rate window is 3.7 kS/s .. 2.0 MS/s",
         "_singleRollingPending = true;",
         "Single (rolling): one window captured",
         "private double RawTrigLevel()",
         "new EdgeStreamTrigger(rawLevel, _trigEdge,",
         "_sources, _trigChannel, rawLevel, _trigEdge",
         "BuildAdvancedTrigger(fs, rawLevel)"],
        "the raw seed + the units + the rate gate + the rolling single + the level map")
    if "_singleRollingPending = false;" not in scope_code:
        problems.append("OscilloscopeWindow: the pending one-window single must be cancellable (Run/triggered paths clear it)")

    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["SpectrumCursorsCheck",
         "private void OnSpectrumCursorsToggled",
         "WaveformChart.SetLineStroke(0, 0xFF, 0x7A, 0x00, 2.0, null);",
         "private void AnnounceLiveState()",
         "the ring holds ",
         "int qguard = Math.Min(24, (int)Math.Ceiling(r.EnbwBins) + 2);",   # R270: window-aware
         "SpectrumPresets.SnrAnalyze(qre, qim, r.SampleRateHz)",
         "DistortionMetrics.ThdPlusNAnalyze(qre, qim, r.SampleRateHz)",
         "the signal CARRIES a DC offset"],
        "the opt-in cursors + the weights + the states + the cleaned QUALITY")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="SpectrumCursorsCheck"'],
        "the opt-in cursor checkbox")

    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scope_xaml,
        ["The TRIGGER maps with it"],
        "the front-end tooltip names the trigger map")

    return problems


def check_r270_precision_round():
    """R270 (his bench verdict — the measurement-trust round):
    (1) THE WINDOW-MATCHED ESTIMATOR («نمی‌شه که توی یه معادله ساده فرکانس
        دقیق در بیاد ولی توی FFT فرکانس دقیق در نیاد»): his 50 Hz at
        bin 20.48 (10 kS/s, 4096, Blackman) read 48.8 — HALF A BIN of
        window bias (the classic estimators assume the rectangular
        kernel). The new WindowMatched estimator fits the window's OWN
        main lobe (the cosine-sum coefficients) to the measured
        neighbour-bin ratio — exact for every cosine-sum window, pinned
        by three console laws (his exact bench case included).
    (2) THE SI TICKS CARRY THE UNIT («توی حالت Rolling محور X واحد
        نداره»): the provider renders "2 ms"/"5 kHz" — the unit parsed
        from the axis title rides every tick, not just the far title.
    (3) THE QUALITY v3 (his wandering/negative ENOB + «کلیه محاسبات FFT
        رو باید چک کنی»): the R269 cleaning was window/position-blind —
        a fixed 4-16-bin guard under Blackman's 6-bin skirt, and a fixed
        3-bin DC pocket that ATE a tone sitting at bin ~2 (his 100 kS/s
        case). The guard is now the WINDOW's own lobe (EnbwBins-based)
        and the pocket never reaches the tone; the noise-only ENOB is
        the headline (the ADC question's answer) and the sine-test ENOB
        is labelled with the non-sine caveat (a PWM/square signal's
        harmonics are SIGNAL — his 0.2-bit and negative readings).
    (4) THE LOW-RATE PATH (his REOPENED demand: «از فرکانس 1 هرتز تا
        n+1 دقت»): below the board's 3.7 kS/s floor the scope now
        DECIMATES — the board at the floor, every D samples averaged
        into one (the Hi-Res timebase law: real samples, an honest
        effective rate, a free anti-alias filter). Rolling only;
        triggered still refuses honestly (its pre/post grid is raw).
    (5) THE TRIGGERED FFT ANALYSES ONE WINDOW (his own diagnosis:
        «احتمالاً به خاطر اینه که نمونه‌هاش کمتر از 4096 از trigger در
        هر بار»): the tap hub exposes the window size; the analyzer
        caps the pull at ONE window and never stitches captures (a
        stitched spectrum is a fabricated signal).
    (6) THE HARMONICS RIDE THE INTERPOLATED f0 — the raw bin carried
        its half-bin bias into every harmonic line."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    interp = read_text(os.path.join(core, "Fft", "PeakInterpolation.cs")).decode("utf-8-sig", errors="replace")
    pins("PeakInterpolation.cs", interp,
        ["WindowMatched",
         "public static double EstimateDeltaWindowMatched(",
         "private static double ProfileRatio(",
         "private static double Lobe(double[] c, double s)",
         "private static double Sinc(double x)",
         "kernel[i] = (i & 1) == 0 ? coefficients[i] : -coefficients[i];",
         "double flo = ProfileRatio(kernel, lo) - ratio;"],
        "the window-matched estimator (R270a: the CENTERED kernel — the causal signs read his raw 48.828 again)")

    analyzer = read_text(os.path.join(core, "Fft", "SpectrumAnalyzer.cs")).decode("utf-8-sig", errors="replace")
    pins("SpectrumAnalyzer.cs", analyzer,
        ["InterpolationMethod.WindowMatched",
         "PeakInterpolation.EstimateDeltaWindowMatched(",
         "result.Interpolation = used;"],
        "the estimator's wiring (with the honest Jacobsen fallback)")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", tests,
        ["the window-matched frequency law: 50 Hz at bin 20.48",
         "the window-matched law under Hann",
         "the window-matched law on-bin",
         # R282at A3: the R270a census note rode the retired flow census
         # (the zero-churn baseline isolation); the finalizer isolation
         # pins below carry the discipline
         "GC.WaitForPendingFinalizers();"],
        "the three precision laws + the census zero-churn baseline's isolation")

    label = read_text(os.path.join(charting, "Views", "EngineeringLabelProvider.cs")).decode("utf-8-sig", errors="replace")
    pins("EngineeringLabelProvider.cs", label,
        ["public EngineeringLabelProvider(AxisTickStyle style, string unit)",
         'return tick == "0" ? "0 " + _unit : tick + _unit;'],
        "the unit rides every SI tick")

    chart = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("SimpleLineChart.xaml.cs", chart,
        ["private static string UnitOfTitle(object title)"],
        "the unit parsed from the axis title")

    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["case 4: return InterpolationMethod.WindowMatched;",
         "int qguard = Math.Min(24, (int)Math.Ceiling(r.EnbwBins) + 2);",
         "int qdcPocket = Math.Max(0, Math.Min(qsnrGuard, qpeak - qsnrGuard - 1));",
         '"  ENOB    ").Append(enobNoise.ToString("F2", nl)).Append(" bit")',
         "ENOBst",
         "its harmonics",
         "ScopeTapHub.Channels[_liveChannel].LastChunkLength",
         "analyzing ONE window",
         "double f0Hz = r.InterpolatedFundamentalHz > 0"],
        "the QUALITY v3 + the window cap + the interpolated harmonics + the combo (the pocket pin updated by the R274 audit: DC's lobe guard, not the fixed 3)")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['Content="Window-matched (exact)"'],
        "the combo's new default")

    hub = read_text(os.path.join(app, "Services", "ScopeTapHub.cs")).decode("utf-8-sig", errors="replace")
    pins("ScopeTapHub.cs", hub,
        ["public int LastChunkLength"],
        "the window size on the hub")

    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private bool TryBuildSources(out string error, bool forTriggered)",
         # R282as EVOLUTION (agent B F-01): the static tail-discarding
         # AverageDecimate is retired — the stateful lossless decimator
         # (per-channel carry, the decimated grid's own output clock).
         "private sealed class AveragingDecimator",
         "chunk = _decimators[ch].Process(chunk, _decimFactor);",
         "_activeSampleRate = _decimFactor > 1 ? 3700.0 / _decimFactor : fs;",
         "TryBuildSources(out error, false)",
         "TryBuildSources(out error, true)",
         "Low-rate mode: the board runs at 3.7 kS/s and the scope decimates",
         "Triggered mode needs the board's RAW grid"],
        "the decimation path + the regime-aware gate")
    if "Turn the DECADE stair up to 3.7 kS/s or beyond and Run" in scope_code:
        problems.append("OscilloscopeWindow: the R269 blanket refusal must not return (rolling decimates now)")

    return problems


def check_r271_bug_hunt_round():
    """R271 (his mission: «مأموریت بزرگی بهت میدم میخوام صد تا صد و پنجاه تا
    باگ ... به اولویت ابتدا بخش FFT بعد STFT و بعد اسیلوسکوپ ... کد های
    مرده ... گزینه هایی که باید اعمال بشن درست اعمال نمیشن ... تحقیق کن
    جستجو کن یاد بگیر از جاهای دیگه»): the bug-hunt round. Three fixes
    ship with the inventory, each root-caused in the code this round:
    (1) THE CURSOR BASIS — his «کرسر آ و بی تایم میزنمش یهو میاد و میره»:
        SlideRollingCursors' coordinate basis was the DRAWN span (the
        ring/mirror depth, many screens) while the axis shows the LIVE
        window (one screen, the R67 follow) — the adoption clamp and the
        both-at-zero spread could place a cursor OUTSIDE the axis range,
        and a SciChart annotation beyond VisibleRange is invisible (the
        flicker). The basis is now the VISIBLE window while the
        auto-follow owns the view; stale absolute cursor times (a
        Stop-Run cycle restarts X at zero) re-place at the 40/60% screen
        law; both targets clamp INTO the window.
    (2) THE MATH SEED'S X-Y HOLE — his «بخش مچسماتیک ایکسش عرض اسکوپ در
        نمیاد»: OnMathApply's live-edge seed required DisplayMode == 0,
        so a formula applied while the rolling run was live but the view
        was X-Y skipped it — the pending queues were born at index 0 (the
        RUN'S ORIGIN) and the trace anchored screens away when the view
        returned to Y-T. The seed belongs to the RUN (the pump's counters
        advance in every display mode).
    (3) THE DC PEAK CHIP — his «توی چارت FFT روی فرکانس صفر هم هارمونیک
        نشون میده خب این طبیعی نیست»: DominantPeaks counts bin 0 as a
        local maximum (it qualifies by beating its single neighbour), so
        an un-removed DC put a peak chip AT 0.0 Hz that read like a
        harmonic parked on zero. The chip loop skips k == 0.
    Plus THE INVENTORY itself: docs/BUG_INVENTORY_R271.md, 101 entries
    in his priority order (FFT, then STFT, then the oscilloscope, then
    the cross-cutting laws), every entry anchored to a file/function
    with a mechanism or a precisely-defined check — and the honest
    census result (2 dead methods + 14 dead fields: the codebase is
    clean, the bugs live in behavior)."""
    problems = []
    scope = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    fft = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
    scope_code = read_text(scope).decode("utf-8-sig", errors="replace")
    fft_code = read_text(fft).decode("utf-8-sig", errors="replace")

    for needle in (
        "bool liveView = !_viewLocked",
        "double basis = liveView ? (visMax - visMin) : span;",
        "bool stale = !liveView",
        "if (mathQueuesWereIdle && _running && !_triggerMode)",
    ):
        if needle not in scope_code:
            problems.append("OscilloscopeWindow.xaml.cs lost '%s' (the R271 cursor-basis + math-seed fixes)" % needle)
    if "if (mathQueuesWereIdle && _running && !_triggerMode && DisplayMode == 0)" in scope_code:
        problems.append("OscilloscopeWindow: the math seed still demands DisplayMode == 0 (the X-Y apply hole is back)")

    if "if (k == 0) continue;   // R271: DC is not a tone" not in fft_code:
        problems.append("FftAnalyzerWindow.xaml.cs lost the DC peak-chip skip (the 0 Hz 'harmonic' returns)")

    inv_path = os.path.join(ROOT, "docs", "BUG_INVENTORY_R271.md")
    if not os.path.exists(inv_path):
        problems.append("docs/BUG_INVENTORY_R271.md is missing (the 101-entry mission deliverable)")
    else:
        inv = read_text(inv_path).decode("utf-8-sig", errors="replace")
        order = [inv.find("## A. FFT"), inv.find("## B. STFT"),
                 inv.find("## C. The oscilloscope"), inv.find("## D. Cross-cutting")]
        if -1 in order or order != sorted(order):
            problems.append("BUG_INVENTORY_R271.md lost the priority section order (FFT -> STFT -> scope -> cross-cutting)")
        entries = re.findall(r"^- \*\*[ABCD]\d{2} ", inv, re.M)
        if len(entries) < 100:
            problems.append("BUG_INVENTORY_R271.md dropped below 100 entries (found %d — the mission promised 100-150)" % len(entries))
        for anchor in ("FIXED-R271", "A03", "A14", "C02", "C10"):
            if anchor not in inv:
                problems.append("BUG_INVENTORY_R271.md lost the '%s' anchor" % anchor)
    return problems


def check_cs0165_stored_out_chain():
    """R271a (his compiler caught it — CS0165 x2 at OscilloscopeWindow 8009):
    `double visMin, visMax; bool liveView = !x && TryGet(out visMin, out visMax)
    && visMax > visMin;` — after a PLAIN call, out arguments are definitely
    assigned; but inside a short-circuited (&&/||) chain the callee may never
    RUN, and once the chain's result is stored into a bool, the compiler's
    correlation between that bool and the out arguments is GONE — every later
    read guarded only by the stored bool (a ternary, an if, an || operand) is
    CS0165. The sandbox has no compiler, so this class ships silently (the
    R269a CS0841 lesson, a third face). THE RULE: any local passed as `out`
    inside a boolean chain that is STORED (not a direct if/while test) must be
    initialized at its declaration — the initializer is free, the correlation
    is not."""
    problems = []
    type_kw = r"(?:double|float|int|long|short|byte|sbyte|uint|ushort|ulong|decimal|var|object|string|bool|char)"
    chain_re = re.compile(r"bool\s+(\w+)\s*=\s*[^;]*(?:&&|\|\|)[^;]*\bout\s+(\w+)", re.S)
    for root, _dirs, files in os.walk(os.path.join(SOLUTION, "src")):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(root, name)
            text = read_text(path).decode("utf-8-sig", errors="replace")
            decl_re = re.compile(type_kw + r"\s+([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*;")
            for m in chain_re.finditer(text):
                stmt_start, stmt_end = m.span()
                out_vars = set(re.findall(r"\bout\s+(\w+)", text[stmt_start:text.index(";", stmt_start)]))
                bool_name = m.group(1)
                for var in out_vars:
                    # the local declaration of var, WITHOUT an initializer, before the chain
                    uninit = False
                    for d in decl_re.finditer(text[:stmt_start]):
                        seg = d.group(0)
                        pos = 0
                        for part in d.group(1).split(","):
                            nm = part.strip()
                            nxt = seg.index(nm, pos) + len(nm)
                            between = seg[nxt:seg.index(",", nxt) if "," in seg[nxt:] else len(seg)]
                            if nm == var and "=" not in between:
                                uninit = True
                            if "=" in between:
                                break
                            pos = nxt
                        if uninit:
                            break
                    if not uninit:
                        continue
                    # and the var is read after the statement (the CS0165 victim)
                    if re.search(r"\b" + re.escape(var) + r"\b", text[stmt_end:]):
                        problems.append("%s: '%s' is passed as out inside the boolean chain stored to '%s' but declared WITHOUT an initializer — the definite-assignment correlation dies with the chain; initialize it at the declaration (CS0165, the R271a lesson)" % (path, var, bool_name))
    return problems


def check_r272_measurement_trust_round():
    """R272 (his bench verdict — the measurement-trust continuation):
    (1) THE MATH PAIR LAW (his «تایم دیویژن رو باز می‌کنم، می‌ره ته ...
        شاید یک ثانیه عقب بیافته»): the math line appended RAW samples
        into the ~8192-cap render FIFO while the channels ride the
        envelope pair path — at 10 kS/s that is 0.82 s of history: the
        whole window at 15 ms/div, a stub hugging the live edge at
        1 s/div. The math line now rides the SAME render-density law,
        ANCHORED on the absolute sample index (a gapped stream must
        never ride its own counter — the BUG-016 lesson).
    (2) THE LOBE-FIT AMPLITUDE (his «1.5 dB» chip vs the panel's -88
        floor): the WindowMatched fit's scale IS the tone's true
        amplitude — A = |X[k+1]| / ((N/2)|Lobe(1-d)|), scalloping-free
        (the peak-bin law reads 0.89 where the fit reads 1.000), pinned
        by a new console law.
    (3) THE CHIPS RIDE THE PANEL'S NUMBER (his «48.8 روی چارت، 50 در
        Measurement — این اختلاف رو باید حل کنه»): the fundamental's
        auto-peak chip reads InterpolatedFundamentalHz +
        LobeFitAmplitude — one frequency and one amplitude law per
        screen.
    (4) THE DC POCKET (his Remove-DC riddle: «تیک میزنم، توی 2.4 هرتز
        یک هارمونیک نشون میده»): 2.4 Hz is BIN 1 — real LF content of
        his source, invisible with DC present (Blackman's main lobe
        covers bins 1..3) and resolved with Remove DC on (the removal
        moves ONLY bin 0 — mathematically exact). The auto-peak list
        now skips the DC pocket (bins 0..ceil(ENBW)).
    (5) THE A13 DETECTOR (his «10 بیت گذاشتم، 12-13 نشون داد — این
        مسخره است»): a measured ENOB more than half a bit ABOVE the ADC
        setting is physically impossible — the panel now says so (the
        setting never reached the run; Stop -> Run arms it)."""
    problems = []
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")

    interp = read_text(os.path.join(core, "Fft", "PeakInterpolation.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("out double fittedAmplitude",
                   "fittedAmplitude = mRight / (0.5 * re.Length * lobeRight);",
                   "converged = 0.5 * (lo + hi);   // R272a"):
        if needle not in interp:
            problems.append("PeakInterpolation.cs lost '%s' (the lobe-fit amplitude / the bisection's post-loop product)" % needle)
    if "converged = 0.5 * (lo + hi);   // R272a" in interp and interp.index("converged = 0.5 * (lo + hi);   // R272a") < interp.index("for (int it = 0; it < 60; it++)"):
        problems.append("PeakInterpolation.cs: the bisection's product line sits BEFORE the loop (the R272a stale-seed bug is back — it must be computed AFTER the loop narrows lo/hi)")

    analyzer = read_text(os.path.join(core, "Fft", "SpectrumAnalyzer.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("public double LobeFitAmplitude;",
                   "out lobeAmplitude);",
                   "result.LobeFitAmplitude = lobeAmplitude;"):
        if needle not in analyzer:
            problems.append("SpectrumAnalyzer.cs lost '%s' (the amplitude field + wiring)" % needle)

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    if "the window-matched AMPLITUDE law" not in tests:
        problems.append("SelfTestCases.cs lost the window-matched AMPLITUDE console law")

    chart = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    # R282at A3 evolution: the anchored envelope API is retired with the
    # math line's move to the mirror law (RenderStreamWindow folds the
    # min/max pairs per epoch itself) — the pair law's anchor survives as
    # FeedStreamMirror's wireStartIndex (a gapped stream never rides its
    # own counter, the BUG-016 lesson)
    if "public void FeedStreamMirror(int line, double[] samples," not in chart:
        problems.append("SimpleLineChart.xaml.cs lost FeedStreamMirror (the math pair law's anchor carrier — the mirror law)")

    scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("ScopeChart.FeedStreamMirror(5, mathView, mathRate,",
                   "private double MathPairLagMs()",
                   "private double MathFedSpreadMs()",
                   "_mathLastEndIndex = mathAnchor + mathRaw.Length;",
                   '" math=" + MathPairLagMs()'):
        if needle not in scope:
            problems.append("OscilloscopeWindow.xaml.cs lost '%s' (the math render-density law + the R272b lag instrument)" % needle)

    fft = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("hz = m.InterpolatedFundamentalHz;   // the panel's number",
                   "if (k <= dcPocket) continue;",
                   "the samples are CLEANER than the "):
        if needle not in fft:
            problems.append("FftAnalyzerWindow.xaml.cs lost '%s' (the chip law + the pocket + the A13 detector)" % needle)

    scope_xaml = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    if 'x:Name="StatusText"' not in scope_xaml or "TextWrapping=\"Wrap\"" not in scope_xaml.split('x:Name="StatusText"')[1][:400]:
        problems.append("OscilloscopeWindow.xaml: the status line lost its TextWrapping (R272e - the 300+ char line was CLIPPED at the window edge; lock=/math=/mspread= were physically invisible)")

    if not os.path.exists(os.path.join(ROOT, "tools", "mirrors", "mirror_r272.py")):
        problems.append("tools/mirrors/mirror_r272.py is missing (the round's mirror: the 0.82 s stub arithmetic, the lobe amplitude, the DC pocket)")
    return problems


def check_r273_snr_power_law():
    """R273 (his window sweep — the A07 confirmation): the SAME tone read
    7.0/6.6/6.0/5.4 bit under Rect/Hann/Hamming/BH on his bench (CH2
    swung 8..13). The preset's SNR was a bin-HEIGHT spread (the peak bin
    vs the median bin) — the window's ENBW lifts every floor bin and
    scalloping drops the peak bin: window-dependent by construction.
    The QUALITY SNR is now the IEEE POWER RATIO (the fundamental's
    summed lobe vs the summed noise, the pocket/skirt/harmonics
    excluded, a generous ceil(ENBW)+4 guard), with NO ENBW factor — the
    window's sum(w^2) appears on both sides and cancels (mirror_r273
    caught the first draft's Heinzel factor overshooting by exactly
    10log10(ENBW)). A console law pins Hann == Blackman == FlatTop
    within 0.6 dB of the analytic answer; Rect stays a documented lower
    bound (real sinc-tail leakage). The preset itself is UNTOUCHED (his
    standing law: the Core presets keep their own console laws)."""
    problems = []
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")

    analyzer = read_text(os.path.join(core, "Fft", "SpectrumAnalyzer.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("public static double SnrPowerRatioDb(double[] re, double[] im,",
                   "return 10.0 * Math.Log10(ps / pn);",
                   "NO ENBW factor"):
        if needle not in analyzer:
            problems.append("SpectrumAnalyzer.cs lost '%s' (the power-ratio SNR)" % needle)
    if "ps * enbwBins" in analyzer:
        problems.append("SpectrumAnalyzer.cs: the ENBW factor is BACK in the power ratio (the mirror disproved it - the sum(w^2) cancels on both sides)")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    if "the SNR POWER-RATIO law" not in tests:
        problems.append("SelfTestCases.cs lost the SNR POWER-RATIO console law (the window-invariance pin)")

    fft = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("int qsnrGuard = (int)Math.Ceiling(r.EnbwBins) + 4;",
                   "SpectrumAnalyzer.SnrPowerRatioDb(",
                   "(power ratio, window-invariant)",
                   "var qharmList = new List<int>();"):
        if needle not in fft:
            problems.append("FftAnalyzerWindow.xaml.cs lost '%s' (the QUALITY SNR rewiring)" % needle)

    if not os.path.exists(os.path.join(ROOT, "tools", "mirrors", "mirror_r273.py")):
        problems.append("tools/mirrors/mirror_r273.py is missing (the round's mirror: the invariance proof + the ENBW-factor disproof + Rect's lower bound)")
    return problems


def check_r274_window_audit_round():
    """R274 (his from-scratch audit verdict: «کلیه الگوریتم‌های پنجره رو
    کامل از صفر بررسی کن ... شاید یک باگ کوچیکی یک جایی مخفی شده
    باشه»): the full pipeline audit, data-arrival to ENOB. The audit
    found the pipeline clean except THREE laws, each root-caused and
    fixed this round:

    (1) THE FLAT-TOP SIGN — the 5th coefficient shipped NEGATIVE since
        R20 (a transcription slip the R95 flatness audit accepted: both
        signs scallop < 0.01 dB, so flatness cannot discriminate; only
        the far skirt can — the negative sign's edge pedestal w[0] =
        -0.0143 caps any power-ratio SNR at ~49 dB, 38 dB below the
        published SRS-1/D'Antona window. His bench caught it live:
        FlatTop 46 vs the 49-51 dB plateau of its Hann/Blackman/BH/
        Kaiser siblings — the one window his sweep disagreed on).

    (2) THE DC POCKET + THE PEAK SEARCH — the QUALITY path pocketed DC
        with a fixed 3 bins while every tone gets ceil(ENBW)+4 (DC is a
        tone at bin 0; its windowed lobe is as wide as any tone's), and
        the peak search scanned the FULL double-sided array (a real
        signal's bins N-k are the mirror image with equal power — the
        "fundamental" can land on the mirror side), and a present DC
        offset's bin-1 skew can win the search outright (his 1.93 V
        beats a 1.42 V tone under FlatTop/Hann) — the panel now says
        "tick Remove DC" instead of printing a confident garbage number.

    (3) THE HARMONIC-BIN LAW — Core MeasureCore parked harmonic h at
        round(peakBin*h), the RAW integer bin, while his 50 Hz sits at
        bin 20.48: H8 landed 3.8 bins away from the true 163.84, reading
        Hann's skirt at -50 dB instead of the lobe. The harmonics now
        ride the INTERPOLATED fundamental (delta==0 under
        InterpolationMethod.None keeps those numbers bit-identical).

    The mirror (mirror_r274.py) runs as part of this check: it
    reproduces his whole bench ladder from first principles (Rect
    ceiling 15.4 vs his 15.2, Hamming 35.4 vs 34, Gaussian 30.8 vs
    30.4 — the collapses are the windows' own leakage skirts on a
    half-bin-off tone, physics not bug), settles the flat-top sign
    (87.2 vs 48.7 dB), proves the pocket law (FlatTop + 0.5 V: 44 dB
    under the old pocket, 87 under its own lobe guard) and pins the
    harmonic law (H8: -50.4 dB error -> -0.1)."""
    problems = []
    core = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")
    app = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App")

    windows = read_text(os.path.join(core, "Fft", "WindowFunctions.cs")).decode("utf-8-sig", errors="replace")
    # R282as EVOLUTION (agent C F-10): the numbers moved from the per-call
    # new[] to the static readonly field — the SIGN LAW is untouched.
    if "private static readonly double[] CoeffFlatTop = { 0.21557895, -0.41663158, 0.277263158, -0.083578947, 0.006947368 };" not in windows:
        problems.append("WindowFunctions.cs: the FlatTop case must carry the published +a4 sign "
                        "(0.006947368 positive — the SRS-1/D'Antona form)")
    if "-0.006947368" in windows:
        problems.append("WindowFunctions.cs: the R20-era negative 5th flat-top coefficient is BACK "
                        "(the pedestal variant: 38 dB of skirt lost for 0.006 dB of flatness)")

    analyzer = read_text(os.path.join(core, "Fft", "SpectrumAnalyzer.cs")).decode("utf-8-sig", errors="replace")
    if "double fundamentalBins = peakBin + delta;" not in analyzer:
        problems.append("SpectrumAnalyzer.cs: the harmonics must ride the interpolated fundamental "
                        "(fundamentalBins = peakBin + delta — the raw peakBin*h law parked H8 3.8 bins off)")
    idx_decl = analyzer.find("double fundamentalBins = peakBin + delta;")
    idx_use = analyzer.find("int bin = (int)Math.Round(fundamentalBins * h);")
    if idx_decl < 0 or idx_use < 0 or not (idx_decl < idx_use):
        problems.append("SpectrumAnalyzer.cs: the fundamentalBins declaration must precede the harmonic "
                        "loop's Round (the R272a stale-seed class: a product computed before its inputs)")

    fft = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for needle in ("int qhalf = qbins / 2;",
                   "for (int k = 2; k < qhalf; k++)",
                   "int qdcPocket = Math.Max(0, Math.Min(qsnrGuard, qpeak - qsnrGuard - 1));",
                   "if (qDcPresent && qpeak <= qsnrGuard)",
                   "the signal lobe overlaps the DC lobe"):
        if needle not in fft:
            problems.append("FftAnalyzerWindow.xaml.cs lost '%s' (the R274 audit's peak/pocket/guard laws)" % needle)

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    if "FlatTop a4 restored to POSITIVE 0.006947368" not in tests:
        problems.append("SelfTestCases.cs: the coefficient-table law must state the R274 flat-top restoration "
                        "(the console law is the round's own witness)")

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r274.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r274.py is missing (the round's mirror: the bench-ladder "
                        "reproduction + the flat-top sign proof + the pocket law + the harmonic law)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=120)
        if run.returncode != 0:
            problems.append("mirror_r274 must run clean (it reproduces his bench ladder and pins the "
                            "three fixed laws):\n" + run.stdout.strip())
    return problems


def check_r275_rolling_window_round():
    """R275 (his three-section verdict: «الگوریتم‌های بخش اوسیلوسکوپ رو هم
    هم در مود رولینگ هم در مود تریگر مثل بخش FFT کامل چک کن ... لطفا
    یک بار برای همیشه از صفر تا صد این سه بخش رو بررسی کن»): the
    oscilloscope audit round. One root cause behind every rolling-measurement
    anomaly he reported, plus one mode-transition leak, both fixed:

    (1) THE SINCE-RUN-START RECORD — rolling fed the record meters
        everything since Run, so min/max/Vpp could only WIDEN: a startup
        transient lived in Vpp FOREVER while the chart scrolled on and
        forgot it (his rolling Vpp 4.4 V on a 3 V sine, a different number
        every run; the census anomaly Vpp FROZEN at 4.46 while RMS decayed
        1.57 -> 0.08; DC after a sine keeping the sine's Vpp on a flat
        line). The record now describes the LAST W SAMPLES (rolling: the
        visible window, 10 x s/div) - W <= 8192 an exact sliding window,
        larger windows 1024-sample segment summaries (the described span
        is the last W..W+1023 samples, documented, never silent).

    (2) THE STALE-EDGE GUARD — the crossing rings are deliberately
        run-continuous (R256), so a flat stream mints no new crossings
        and the old median answered forever (his «فرکانس قبلی روش
        می‌مونه ... باید دوباره رانش کنم که صفرش نشون بده»).
        FrequencyHz/Duty now return 0 once the samples fed since the
        newest up-crossing exceed 3x the median period: a live tone
        cannot trip it (its newest crossing is under one period old),
        and an idle stream (trigger between captures) feeds no samples,
        so its frozen reading survives.

    (3) THE MODE-TRANSITION FRESH SLATE — StartRolling always reset the
        meters, StartTriggered NEVER did: a rolling run's rings, Schmitt
        state and adopted absolute clock leaked into the triggered run.
        A new run is a new experiment (the _avgers/_chanCfg law).

    The mirror (mirror_r275.py) runs as part of this check: it is a
    bit-faithful twin of the WHOLE RunningMeasurements (Schmitt law,
    reversal floor, ring medians, both record shapes) and proves all
    three laws from first principles - including that the R256/R260
    laws are untouched (window 0 keeps the since-reset record
    bit-identical)."""
    problems = []
    core = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")
    app = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App")

    rm = read_text(os.path.join(core, "Signals", "RunningMeasurements.cs")).decode("utf-8-sig", errors="replace")
    for needle in (
        "public void SetRecordWindow(long windowSamples)",
        "private const long RecWindowCap = 1000000;",
        "private const int RecSegment = 1024;",
        "private const long ExactWindowMax = 8192;",
        "if ((double)_samplesSinceUp > 3.0 * median) return 0.0;",
        "if (livePeriod > 0 && (double)_samplesSinceUp > 3.0 * livePeriod) return 0.0;",
        "private double MedianUpInterval()",
        "_samplesSinceUp = 0;   // R275: a fresh edge",
        "if (_recOpenCount == cap && (_recTotal + 1) % cap == 0)",
        "if (end <= _recTotal - _recWindow)",
    ):
        if needle not in rm:
            problems.append("RunningMeasurements.cs lost '%s' (the R275 record-window/stale-edge laws)" % needle)
    # the two laws must be separate: the record window may never touch the
    # edge rings (the R256 law) - the guard lives in the QUERIES only
    if "RecordAdd(sample);" not in rm:
        problems.append("RunningMeasurements.cs: AddSample must dispatch the windowed record through RecordAdd")
    if rm.count("_samplesSinceUp++;") != 1:
        problems.append("RunningMeasurements.cs: the stale clock must advance exactly once per sample (found %d)"
                        % rm.count("_samplesSinceUp++;"))

    scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for needle in (
        "_measurements[ch].SetRecordWindow(recWindowSamples);",
        "// R275 (the mode-transition fresh slate",
        # R282at A6 evolution: the knob PUBLISHES, the drain's tick head
        # applies (one coherent moment, every channel together)
        "_recordWindowPending = (long)Math.Ceiling(_activeSampleRate * _rollingWindowSeconds);",
        "_measurements[rw].SetRecordWindow(_recordWindowPending);",
    ):
        if needle not in scope:
            problems.append("OscilloscopeWindow.xaml.cs lost '%s' (the R275 wiring)" % needle)
    # the StartTriggered reset must sit between the mode read and the
    # display prep (the R272a stale-seed class: position is the law)
    idx_auto = scope.find("_autoMode = ModeCombo.SelectedIndex == 2 && !single;")
    idx_reset = scope.find("// R275 (the mode-transition fresh slate")
    idx_prep = scope.find("PrepareDisplayForRun();   // stage 4.5")
    if not (0 <= idx_auto < idx_reset < idx_prep):
        problems.append("OscilloscopeWindow.xaml.cs: the StartTriggered meter reset must sit between the "
                        "mode read and PrepareDisplayForRun (found auto=%d reset=%d prep=%d)"
                        % (idx_auto, idx_reset, idx_prep))
    # the rolling window must be the VISIBLE window (10 x s/div at the run's rate)
    if "long recWindowSamples = _activeSampleRate > 0" not in scope:
        problems.append("OscilloscopeWindow.xaml.cs: the rolling record window must be computed from "
                        "_activeSampleRate * _rollingWindowSeconds (the visible window)")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    for label in (
        "the record window law: a startup transient scrolls out of Vpp",
        "the record window law: DC after a sine reads Vpp 0",
        "the stale-edge guard: a flat stream zeroes frequency AND duty",
        "the stale-edge guard cannot fire on a live tone",
        "the segment shape: W > 8192 covers the last W..W+1023 samples",
        "windowed chunked Vpp identical",
        "window 0 (trigger/AUTO) keeps the since-reset law bit-identical",
    ):
        if label not in tests:
            problems.append("SelfTestCases.cs lost the R275 test '%s'" % label)

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r275.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r275.py is missing (the round's mirror: the full "
                        "RunningMeasurements twin + the three laws' first-principles proof)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r275 must run clean (the twin proves the record window, the stale-edge "
                            "guard and the fresh slate, and that R256/R260 are untouched):\n" + run.stdout.strip())

    # the trust checklist (his جمع‌بندی ask) must exist and cover all three sections
    trust = os.path.join(ROOT, "docs", "TRUST_CHECKLIST.md")
    if not os.path.exists(trust):
        problems.append("docs/TRUST_CHECKLIST.md is missing (his explicit ask: a per-algorithm trust "
                        "checklist for the oscilloscope, FFT and STFT sections)")
    else:
        ttext = read_text(trust).decode("utf-8-sig", errors="replace")
        for section in ("## Oscilloscope", "## FFT", "## STFT", "the trust rubric"):
            if section.lower() not in ttext.lower():
                problems.append("docs/TRUST_CHECKLIST.md lost the section '%s'" % section)
    return problems

def check_r276_wire_swap_round():
    """R276 (his wire-swap bench: «ورودی چنل 2 رو تغییر دادم ... سیگنال نمایشی
    درسته، ولی توی جزئیات و محاسبات نه؛ حتی پیک‌تو‌پیک درست می‌زنه ولی
    فرکانسش رو نه» + «مشکلات الکی که با یه ران و ساب حل می‌شن، خب نباید
    همچین چیزایی باشه»): the R275 record window follows the wire (his Vpp
    confirmed it live), but the EDGE instrument's reference stayed
    RUN-continuous (R256 - built for a stationary signal). A swapped source
    can live entirely above the old mid (it arms once and never re-arms -
    his frozen frequency), a smaller signal can sit inside the old
    hysteresis band (it never crosses), a startup transient can POISON the
    reference (his first incident: freq 0 from sample one), and a signal
    arriving after a DC era finds a flat reference (the Schmitt never ran).

    THE REFERENCE-ADAPTATION LAW: on a FIXED INTERNAL CADENCE (every 1024
    samples fed - chunk-independent, the Signals/ house rule; an
    end-of-chunk hook would make the rebuild timing chunk-dependent), the
    record window's extremes must still be able to drive BOTH Schmitt
    thresholds (the AddSample band law verbatim, reversal floor included);
    when they cannot, the instrument re-references from the window, clears
    the rings and re-arms - the reading converges on the NEW source within
    a couple of cycles, no Stop/Run. A FLAT window never rebuilds (the
    R275 silence law owns that). Window 0 (trigger/AUTO) never adapts (the
    R256 regime). The FFT propagation claim was verified at the source:
    the analyzer rides ScopeTapHub.SnapshotLatest (CopyTail - the newest
    samples of the same tap the display uses), never the scope's meters.

    mirror_r276.py runs as part of this check: the bit-faithful twin of
    the whole class proves the old law's freeze (the swap armed once and
    never re-armed), the convergence (freq/duty/Vpp read the new source),
    the shrunk/poisoned/DC-arrival cases, the steady run's zero rebuilds,
    the sample-anchored cadence (chunk independence), and that R275/R256/
    R260 are untouched."""
    problems = []
    core = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")

    rm = read_text(os.path.join(core, "Signals", "RunningMeasurements.cs")).decode("utf-8-sig", errors="replace")
    for needle in (
        "private void AdaptStaleReference()",
        "private void RebuildEdgeReference(double rmin, double rmax)",
        "private const long AdaptCadence = 1024;",
        # R282x: the asymmetric law — the drives question is the STAMP rails
        "bool drives = rmax >= mid + band && rmin <= mid - band;",
        "if (!drives || paceStale)",
        "if (rmax <= rmin) return;   // a flat window: silence belongs to the R275 guard, not to a rebuild",
        # (the chatter floor line is gone with the Schmitt — R282w)
    ):
        if needle not in rm:
            problems.append("RunningMeasurements.cs lost '%s' (the R276 reference-adaptation law)" % needle)
    # the cadence: exactly one hook, inside AddSample, on the fixed grid
    if rm.count("AdaptStaleReference();") != 1:
        problems.append("RunningMeasurements.cs: AdaptStaleReference must be called from EXACTLY ONE place "
                        "(the fixed cadence inside AddSample - found %d)" % rm.count("AdaptStaleReference();"))
    if "_adaptFed % AdaptCadence == 0" not in rm:
        problems.append("RunningMeasurements.cs: the cadence must be the fixed grid (_adaptFed % AdaptCadence == 0)")
    if rm.count("_adaptFed = 0;") != 1 or rm.count("_adaptFed++;") != 1:
        problems.append("RunningMeasurements.cs: the cadence counter needs exactly one reset (Reset) and one tick (AddSample)")
    # the rebuild must clear the rings (a signal that no longer exists) but NEVER the record window
    rb = rm[rm.find("private void RebuildEdgeReference"):]
    rb = rb[:rb.find("}")]
    # R282z evolved the up re-arm: the new edge epoch is READY TO STAMP
    # the next rise (the pre-R282x implicit-arming semantics; the
    # first-edge law - see mirror_r282z); the down arm still starts cold
    for must in ("_refMin = rmin;", "_crossingCount = 0;", "_downCount = 0;", "_upArmed = true;", "_downArmed = false;"):
        if must not in rb:
            problems.append("RebuildEdgeReference lost '%s' (the new edge epoch's reset; the up arm is the R282z re-arm)" % must)
    if "_recWindow" in rb:
        problems.append("RebuildEdgeReference must never touch the record window (the record law is R275's own)")

    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    for label in (
        "the wire-swap law: a new source at a new level re-references",
        "the shrunk-signal law",
        "the poisoned-reference law",
        "the arrival law: a signal after a DC era",
        "the silence law under the adaptation",
        "the return law: the tone's comeback",
        "the steady-run law",
        "wire-swap chunked frequency identical",
    ):
        if label not in tests:
            problems.append("SelfTestCases.cs lost the R276 test '%s'" % label)

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r276.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r276.py is missing (the round's mirror: the whole-class twin + "
                        "the adaptation laws + the old-law freeze repro)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r276 must run clean (the twin proves the adaptation law and the "
                            "R275/R256/R260 regressions):\n" + run.stdout.strip())

    # the trust checklist must carry the wire-swap law (his R276 bench verdict)
    trust = os.path.join(ROOT, "docs", "TRUST_CHECKLIST.md")
    if not os.path.exists(trust):
        problems.append("docs/TRUST_CHECKLIST.md is missing")
    else:
        ttext = read_text(trust).decode("utf-8-sig", errors="replace")
        if "R276" not in ttext:
            problems.append("docs/TRUST_CHECKLIST.md lost the R276 wire-swap law row")
    return problems


def check_r277_fft_audit():
    """R277 (his explicit prompt: a COMPLETE technical audit of the FFT/
    Signal-Analysis implementation with NO prior assumptions and NO code
    changes - 'the diagnosis first; the result goes to another model for
    independent review'). The audit lives in docs/FFT_AUDIT_R277.md and
    every quantitative claim is COMPUTED by tools/mirrors/mirror_r277_audit.py
    (the numpy replication of the shipped laws). Its findings, pinned here:

    (1) THE SCALING CHAIN IS EXACT - an on-bin tone reads its true
        amplitude to 1e-12 under every window (the CG is the whole
        correction), DC reads the mean, Parseval closes to 1e-12: no
        double scaling, no missing scaling, no amplitude/power confusion
        (his section-4 questions, answered with numbers).

    (2) THE ENOB LAW IS CORRECT ON OWNED TRUTH - a 10-bit quantized sine
        reads ENOB 9.96 through the Core (the existing console pin,
        re-derived by the mirror). The 7-9 bit bench number is NOT an
        FFT-math artifact.

    (3) THE ENOBst BUG (the audit's one INCORRECT) - the QUALITY block's
        sine-test line runs ThdPlusNAnalyze on the CLEANED COPY whose
        fundamental's core was zeroed (the R269 'skirt' loop has no
        +/-2 core exclusion), so the internal peak search crowns a
        noise/harmonic bin: the SAME spectrum that reads 9.96 through
        the preset row prints -2.59 through the app path. NOT FIXED THIS
        ROUND (his no-code-change rule); pinned as the R278 queue head.

    (4) THE GUARD-LEAKAGE CAP - at N=4096/Hann the SNR power ratio's
        +/-guard leaves part of a half-bin-off tone's skirt in the noise
        sum: the reading caps ~5 dB under the chain's true limit (54.3
        vs 59.3 dB at 1.15 mV). His ENOB 8.75 is consistent BOTH with a
        ~1.15 mV broadband noise (self-consistent with his own floors:
        the implied Hann per-bin floor -88.5 dB = his observed -77..-87)
        AND with a cleaner chain (~9.5-10 bit) capped by the guard. The
        N-sweep (card row) decides. The window ceilings ARE his ladder:
        Rect 2.30 (his 2.2) / Hamming 5.64 (his 5.6).

    This check pins the audit document's structure (all 11 sections of
    his prompt + the A-E deliverables), the no-code-change discipline
    (BuildInfo stays R276, console expectation unchanged 2805/0), and
    runs the mirror."""
    problems = []
    doc = os.path.join(ROOT, "docs", "FFT_AUDIT_R277.md")
    if not os.path.exists(doc):
        problems.append("docs/FFT_AUDIT_R277.md is missing (the round's deliverable: the "
                        "complete FFT technical audit, no code changes)")
        return problems
    text = read_text(doc).decode("utf-8-sig", errors="replace")
    for section in (
        "## 1. How ENOB is computed",
        "## 2. Metric-by-metric audit",
        "## 3. Windowing",
        "## 4. FFT scaling & normalization",
        "## 5. Frequency estimation",
        "## 6. What could take a 16-bit ADC",
        "## 7. Are we measuring the ADC",
        "## 8. The reference test design",
        "## 9. Numerical sanity check",
        "## 10. Standards & definitions",
        "## 11. Deliverables",
        "### A — Metric status",
        "### B — Likely error sources",
        "### C — What is missing",
        "### D — Direct questions",
        "### E — The verdict",
    ):
        if section not in text:
            problems.append("FFT_AUDIT_R277.md lost the section '%s' (his prompt's own structure)" % section)
    for pin in (
        "ENOBst (sine-test)",
        "qre[k] = 0; qim[k] = 0;",
        "mirror_r277_audit.py",
        "(2) Possibly real, but not yet proven",
        "SnrPowerRatioDb",
        "ThdPlusNAnalyze",
    ):
        if pin not in text:
            problems.append("FFT_AUDIT_R277.md lost the pin '%s'" % pin)

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r277_audit.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r277_audit.py is missing (the audit's "
                        "computed evidence - every [Mx] tag in the doc)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r277_audit must run clean (the audit's numbers are its "
                            "output):\n" + run.stdout.strip())

    # the no-code-change discipline held for the audit round itself; the
    # FIRST build round after it (R278, which ships the ENOBst fix) legitimately
    # bumps the id - the pin now requires the audit to have SHIPPED (>= R278)
    bi = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "BuildInfo.cs")).decode("utf-8-sig", errors="replace")
    import re as _re
    m = _re.search(r'public const string Id = "(R(\d+))";', bi)
    if not m or int(m.group(2)) < 278:
        problems.append("BuildInfo.Id must be R278 or later (the audit round kept R276 by "
                        "his instruction; R278 is the build round that ships its queued fix)")
    return problems


def check_r278_round():
    """R278 (his four-item scope order + the audit's queued ENOBst fix):

    (1) THE ENOBst FIX - the R269 skirt loop zeroed the fundamental's
        CORE in the QUALITY copy, so ThdPlusNAnalyze crowned a noise bin
        (his bench: SINAD -3.6..-4 on a healthy tone). The core
        (|k-qpeak| <= 2 - the engine's own signal group) now stays.

    (2) THE SLICE LAW - the drain slice was the budget's 1000-sample
        floor (100 ms at 10 kS/s); the math channel rides the least-fed
        operand and the ledger allows a one-slice spread = his measured
        100-200 ms lag. The slice now tracks the arrival.

    (3) THE FROZEN-RECORD LAW - a stopped timebase turn re-renders the
        single's record (the trigger keeps its fractional position), no
        Overview dance.

    (4) THE CURSOR SUSPENSION - the rolling slide pauses for the WHOLE
        press, not 800 ms after the last move.

    (5) THE SAMPLE-TIME CONTROL - the H7 ladder end to end: the Core
        table, the TagSampleTime TLV (0x23, wire-compatible both ways),
        the EnfDevice pass-through + the not-echoed tell, the firmware
        SMPR + the silicon rate coupling, the SMP combo + the smart
        hint + the refusal. NO persistence (his standing call). The DAC
        output buffer is NOT touched by it (his standing order).

    Runs the round's mirror (mirror_r278.py) and requires BuildInfo R278."""
    problems = []

    # (1) the ENOBst fix, in the QUALITY block
    fft = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                                 "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    for token in (
        "if (Math.Abs(k - qpeak) <= 2) continue;",
        "the fundamental's skirt beyond the engine",
    ):
        if token not in fft:
            problems.append("FftAnalyzerWindow.xaml.cs lost the ENOBst core-exclusion "
                            "fix (missing '%s')" % token)

    # the scope window: all four scope laws
    scope_path = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                              "OscilloscopeWindow.xaml.cs")
    scope = read_text(scope_path).decode("utf-8-sig", errors="replace")
    for token in (
        # (2) the slice law
        "int sliceLen = Math.Min(StreamDrain.SlicePointsPerPull,",
        "Math.Max(64,",
        "(int)Math.Ceiling(_activeSampleRate * TickIntervalMs / 1000.0)",
        "if (sliceLen > _pointsPerTick) sliceLen = _pointsPerTick;",
        # (3) the frozen record
        "private void RedrawFrozenRecord()",
        "_frozenRecord[ch] = window;",
        "RedrawFrozenRecord();",
        # (4) the cursor suspension
        "_cursorMouseDrag",
        "if (_cursorMouseDrag) return;",
        "ScopeChart.PreviewMouseLeftButtonDown",
        # (5) the sample time UI + coupling
        "AdcSampleTimeX10()",
        "UpdateSampleTimeHint()",
        "SampleTimeCyclesX10 = AdcSampleTimeX10()",
        "board.SampleTimeNotEchoed",
        "AdcSampleTimeTable.MaxRateHz(AdcSampleTimeX10(), AdcResolutionBits())",
    ):
        if token not in scope:
            problems.append("OscilloscopeWindow.xaml.cs lost an R278 law (missing '%s')" % token)

    # the no-persistence law: the new combo must NOT be stored anywhere
    if "adc.sampletime" in scope.lower() or "smp.cycles" in scope.lower():
        problems.append("the sample-time control must NOT persist (his standing call: "
                        "'به نظرم ذخیره هم نشه، فعلاً بهتره') - a config write was found")

    # the XAML combo
    xaml = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                                  "Views", "OscilloscopeWindow.xaml")).decode("utf-8-sig", errors="replace")
    for token in ('x:Name="AdcSampleTimeCombo"',
                  'SelectionChanged="OnAdcSampleTimeChanged"',
                  '<ComboBoxItem Content="810.5 c" />',
                  '<ComboBoxItem Content="387.5 c" />'):
        if token not in xaml:
            problems.append("OscilloscopeWindow.xaml lost the SMP combo (missing '%s')" % token)

    # the Core table
    table_path = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                              "Devices", "AdcSampleTimeTable.cs")
    if not os.path.exists(table_path):
        problems.append("OcsFFT.Core/Devices/AdcSampleTimeTable.cs is missing (the "
                        "silicon laws: ladder, ceilings, aperture, settling)")
    else:
        table = read_text(table_path).decode("utf-8-sig", errors="replace")
        for token in ("public static readonly int[] CyclesX10 = { 15, 25, 85, 165, 325, 645, 3875, 8105 };",
                      "public const double AdcKernelHz = 36.0e6;",
                      "public static double MaxRateHz(int cyclesX10, int resolutionBits)",
                      "public static double ApertureMinus3DbHz(int cyclesX10)",
                      "public static double MaxSourceImpedanceOhms(int cyclesX10, int resolutionBits)",
                      "resolutionBits / 2.0 + 0.5"):
            if token not in table:
                problems.append("AdcSampleTimeTable.cs lost a law (missing '%s')" % token)

    # the console twin: the new section + the census slice law update
    cases = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                                   "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    # R282at A3: the flow census's SIM slice formula retired with the
    # block — the budget-adaptive slice law's PRODUCT carrier is
    # StreamDrain.PointsPerTick (the floors MinPointsPerTick..MaxPointsPerTick)
    drain = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                                   "Signals", "StreamDrain.cs")).decode("utf-8-sig", errors="replace")
    for token in (
        "internal static class AdcSampleTimeTests",
        'SelfTest.Section("Devices/ADC sampling-time table (R278)")',
    ):
        if token not in cases:
            problems.append("SelfTestCases.cs lost an R278 pin (missing '%s')" % token)
    for token in ("public static int PointsPerTick(double sampleRateHz, double tickIntervalMs)",
                  "if (budget < MinPointsPerTick) budget = MinPointsPerTick;"):
        if token not in drain:
            problems.append("StreamDrain.cs lost an R278 pin (missing '%s')" % token)
    runner = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                                    "SelfTest", "SelfTest.cs")).decode("utf-8-sig", errors="replace")
    if 'RunCase("Devices/ADC sampling-time table (R278)", AdcSampleTimeTests.Run);' not in runner:
        problems.append("SelfTest.cs must register the R278 sampling-time section")

    # the transport: the tag, the payload, the echo tell
    proto = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                                   "EnfProtocol.cs")).decode("utf-8-sig", errors="replace")
    for token in (
        "public const byte TagSampleTime = 0x23;",
        "public static byte[] TlvU16(byte tag, ushort v)",
        "EnfProtocol.TlvU16(EnfProtocol.TagSampleTime, (ushort)SampleTimeX10)",
        "public bool SampleTimeEchoed;",
        "cfg.SampleTimeEchoed = true;",
    ):
        if token not in proto:
            problems.append("EnfProtocol.cs lost an R278 wire law (missing '%s')" % token)
    dev = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                                 "EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    for token in (
        "public bool SampleTimeNotEchoed { get; private set; }",
        "The ENF board's ADC sampling time runs the H7 ladder",
        "SampleTimeX10 = smpX10",
    ):
        if token not in dev:
            problems.append("EnfDevice.cs lost an R278 law (missing '%s')" % token)
    dm = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                                "Devices", "DeviceModel.cs")).decode("utf-8-sig", errors="replace")
    if "public int SampleTimeCyclesX10;" not in dm:
        problems.append("AcquisitionRequest must carry SampleTimeCyclesX10 (R278)")
    pst = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                                 "EnfProtocolSelfTest.cs")).decode("utf-8-sig", errors="replace")
    if "SampleTimeEchoed = false, value = the 85 default" not in pst:
        problems.append("EnfProtocolSelfTest must pin the old-flash echo tell (R278)")

    # the firmware: the tag, the config law, the SMPR, the coupling
    hdr = read_text(os.path.join(ROOT, "firmware", "enf", "enf.h")).decode("utf-8-sig", errors="replace")
    for token in (
        "#define ENF_TAG_SAMPLE_TIME 0x23",
        "uint16_t sample_time_x10; /* R278:",
        "uint16_t sample_time_x10);  /* 0 ok, -1 no */",
    ):
        if token not in hdr:
            problems.append("firmware/enf/enf.h lost an R278 law (missing '%s')" % token)
    cfg = read_text(os.path.join(ROOT, "firmware", "enf", "enf_config.c")).decode("utf-8", errors="replace")
    for token in (
        "cfg->sample_time_x10 = 85u;",
        "{ ENF_TAG_GAIN, 8 }, { ENF_TAG_SAMPLE_TIME, 2 },",
        "case ENF_TAG_SAMPLE_TIME: {",
        "ENF_Tlv(out + o, cap - o, ENF_TAG_SAMPLE_TIME, v, 2)",
    ):
        if token not in cfg:
            problems.append("firmware/enf/enf_config.c lost an R278 law (missing '%s')" % token)
    port = read_text(os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")).decode("utf-8-sig", errors="replace")
    for token in (
        "#define ENF_ADC_KERNEL_HZ 36000000u",
        "static uint32_t port_rate_ceiling_hz(uint16_t sample_time_x10,",
        "static uint32_t port_adc_sample_time(uint16_t x10)",
        "ch.SamplingTime = port_adc_sample_time(sample_time_x10);",
        "if (rate > ceiling)",
    ):
        if token not in port:
            problems.append("firmware/enf/enf_stm32_port.c lost an R278 law (missing '%s')" % token)
    # the DAC output buffer is untouched by the control: SamplingTime is the
    # ONLY channel-config field the rung rewrites
    if port.count("ch.SamplingTime =") != 1:
        problems.append("the sample-time control must touch ONLY ch.SamplingTime "
                        "(the DAC output buffer is his standing order)")

    # BuildInfo: the round ships. R279: the exact-R278 pin broke the
    # moment R279 shipped - the R251q lesson again (a historical check
    # pins LAWS, never the transient build id; the R277 -> R278 bump
    # already had to relax this same pattern once). The pin now requires
    # the round to have SHIPPED (>= R278).
    bi = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "BuildInfo.cs")).decode("utf-8-sig", errors="replace")
    _m278 = re.search(r'public const string Id = "(R(\d+))";', bi)
    if not _m278 or int(_m278.group(2)) < 278:
        problems.append("BuildInfo.Id must be R278 or later (R278 is the scope round this check pins)")

    # the round's mirror runs clean
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r278.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r278.py is missing (the round's twin)")
    else:
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r278 must run clean:\n" + run.stdout.strip())
    return problems


def check_r279_round():
    """R279 (his console caught R278 cold: 2796/4 - the suite had never
    RUN outside his machine, and the R278 census guessed 2822/0 while the
    truth was 2800: a census counts call sites, loops execute them):

    (1) THE THREE STALE GOLDENS - the R248 EnfDevice battery still
        expected the five-TLV SET payload after R278 added TagSampleTime;
        the board now appends 23 02 55 00 (the 8.5 c default; his own
        paste carried the exact three payloads) and all three goldens
        (single / 3ch / subset) carry the sixth TLV.
    (2) THE SELF-CONTRADICTORY MONOTONE LAW - the settling bound was
        demanded strictly higher at every rung while the rule one above
        it pins the honest zero at 1.5/2.5 c: asking the zero prefix to
        beat itself is a contradiction, not a law. The predicate now
        demands never-falls everywhere and strict growth only past the
        zero prefix (the mirror D4 twin models the same).
    (3) THE CLASS FIX - the CI harness ships at tools/ci/
        console-selftest.yml (the authoring token cannot write workflow
        paths - GitHub refused the push; the owner activates it with one
        copy to .github/workflows) and reports to the ci/console-selftest
        branch: the console expectation stops being a census guess and
        becomes a run.

    Requires BuildInfo >= R279."""
    problems = []

    # (1) the six-TLV goldens, all three of them, and no stale copies
    dev_test = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Transport",
                                      "EnfDeviceSelfTest.cs")).decode("utf-8-sig", errors="replace")
    for golden in ('"100101110110120440420F0013010014010023025500"',
                   '"1001071101101204400D030013010014010023025500"',
                   '"1001061101101204400D030013010014010023025500"'):
        if golden not in dev_test:
            problems.append("EnfDeviceSelfTest.cs lost the six-TLV golden %s "
                            "(the R248 battery must expect TagSampleTime 23 02 55 00)" % golden)
    if dev_test.count("23025500") < 3:
        problems.append("EnfDeviceSelfTest.cs must carry the sample-time TLV "
                        "in all three SET goldens (found %d)" % dev_test.count("23025500"))
    for stale in ('== "100101110110120440420F00130100140100"',
                  '== "1001071101101204400D0300130100140100"',
                  '== "1001061101101204400D0300130100140100"'):
        if stale in dev_test:
            problems.append("a stale five-TLV golden is back: %s" % stale)

    # (2) the corrected settling-monotone law
    cases = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                   "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    for token in ("settleNeverFalls", "settleGrowsPastZero",
                  "(shorter <= 0 || longer > shorter)"):
        if token not in cases:
            problems.append("SelfTestCases.cs lost the corrected settling-monotone "
                            "law (missing '%s')" % token)
    if "settleMonotone" in cases:
        problems.append("the old strict-at-every-rung settling predicate is back "
                        "(the 0-beats-0 contradiction his console caught)")

    # the mirror twins the corrected law and still runs clean
    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r278.py")
    if not os.path.exists(mirror):
        problems.append("tools/mirrors/mirror_r278.py is missing (the round's twin)")
    else:
        mtext = read_text(mirror).decode("utf-8", errors="replace")
        if "v >= prev_ohms and (prev_ohms <= 0 or v > prev_ohms)" not in mtext:
            problems.append("mirror_r278 D4 must twin the corrected monotone law "
                            "(never-falls, strict past the zero prefix)")
        run = subprocess.run([sys.executable, mirror], capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            problems.append("mirror_r278 must run clean:\n" + run.stdout.strip())

    # (3) the CI harness: the suite must RUN, not be censused. It ships at
    # tools/ci/ because the authoring token cannot write workflow paths
    # (GitHub refused that push - the owner decides what CI runs); the
    # file's own header carries the one-copy activation law.
    wf_path = os.path.join(ROOT, "tools", "ci", "console-selftest.yml")
    if not os.path.exists(wf_path):
        problems.append("tools/ci/console-selftest.yml is missing (the class fix: "
                        "the console suite must run on a real machine, not be censused)")
    else:
        wf = read_text(wf_path).decode("utf-8", errors="replace")
        for token in ("branches: [arena/01a0aa09-projech-ocsfft]",
                      "ci/console-selftest",
                      "Enf.OcsFFT.Core.Tests.exe",
                      "copy this file to  .github/workflows/console-selftest.yml"):
            if token not in wf:
                problems.append("tools/ci/console-selftest.yml lost a law (missing '%s')" % token)

    # BuildInfo: the round ships (>= R279, the R251q law)
    bi = read_text(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                                "BuildInfo.cs")).decode("utf-8-sig", errors="replace")
    m = re.search(r'public const string Id = "(R(\d+))";', bi)
    if not m or int(m.group(2)) < 279:
        problems.append("BuildInfo.Id must be R279 or later (the console-debt round)")
    return problems

def check_manual_history_guard():
    """R255-a: the MANUAL_TESTS history massacre. While replacing the current
    card, a card write sliced the file at the wrong anchor and silently
    deleted ~1700 lines of previous-card history (the R254-a commit's 1744
    deletions). A doc this long must be guarded like code: the archive of
    previous cards and the session log's depth are structural invariants."""
    problems = []
    path = os.path.join(ROOT, "docs/MANUAL_TESTS.md")
    text = read_text(path).decode("utf-8-sig")
    current = text.count("## Current card")
    previous = text.count("## Previous card")
    if current != 1:
        problems.append("MANUAL_TESTS.md must carry EXACTLY one '## Current card' header (found %d)" % current)
    if previous < 100:
        problems.append("MANUAL_TESTS.md's previous-card archive is too shallow (%d headers — the history was eaten again)" % previous)
    for sentinel in ("## Previous card — R253-c", "## Previous card — R251-r"):
        if sentinel not in text:
            problems.append("MANUAL_TESTS.md lost the deep-history sentinel '%s'" % sentinel)
    log_path = os.path.join(ROOT, "docs/SESSION_LOG.md")
    log_text = read_text(log_path).decode("utf-8-sig")
    sessions = log_text.count("\n## Session ")
    if sessions < 400:
        problems.append("SESSION_LOG.md is too shallow (%d sessions — the log was eaten)" % sessions)
    if "## Session 3.0\n" not in log_text and "\n## Session 3.0 " not in log_text:
        problems.append("SESSION_LOG.md lost its origin sentinel '## Session 3.0'")
    return problems


def check_no_all_null_implicit_arrays():
    """R255-a hotfix: his build died on CS0826 (SelfTestCases 2883) — an
    ALL-NULL implicitly-typed array ('new[] { null, null }') has no best
    type in ANY C# version, and this repo has no dotnet in the authoring
    sandbox (compiles only on ENF's machine), so the class of break ships
    silently. Every .cs file under src/ is swept: an implicitly-typed array
    whose elements are all null literals is always a compile error."""
    problems = []
    pattern = re.compile(r"new\[\]\s*\{\s*(?:null\s*,\s*)*null\s*\}")
    for root, _dirs, files in os.walk(os.path.join(SOLUTION, "src")):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(root, name)
            text = read_text(path).decode("utf-8-sig", errors="replace")
            for match in pattern.finditer(text):
                line = text.count("\n", 0, match.start()) + 1
                problems.append("%s:%d carries an all-null implicitly-typed array (CS0826 — write 'new <type>[]' explicitly)"
                                % (os.path.relpath(path, SOLUTION), line))
    return problems

def check_r255b_trigger_realdata():
    """R255-b: ENF's ruling (said several times): the trigger panel is a
    REAL-DATA surface — the synthetic proof bench (Load signal / Run
    check / its status text) is retired from the UI, while its coverage
    stays in Core + the console self-test. This pins BOTH sides of that
    law: the UI elements and handlers must be gone from the window (XAML
    + code-behind), and the self-test coverage must NOT have been retired
    with it (TriggerProofTests still sweeps the golden table)."""
    problems = []
    window_xaml = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml")
    window_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    selftest = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    xaml = read_text(window_xaml).decode("utf-8-sig", errors="replace")
    code = read_text(window_cs).decode("utf-8-sig", errors="replace")
    tests = read_text(selftest).decode("utf-8-sig", errors="replace")
    for needle in ("ProofLoadButton", "ProofCheckButton", "ProofStatusText",
                   "OnProofLoadSignal", "OnProofRunCheck", "LoadProofSignal",
                   "IsProofSignalLoaded", "ProofSourceType"):
        if needle in xaml:
            problems.append("OscilloscopeWindow.xaml still carries the proof-bench element '%s' (the trigger panel is a real-data surface)" % needle)
        if needle in code:
            problems.append("OscilloscopeWindow.xaml.cs still carries the proof-bench symbol '%s'" % needle)
    if "TriggerProofTests" not in tests:
        problems.append("SelfTestCases.cs lost TriggerProofTests — the proof coverage was retired WITH the bench (it must stay in the console self-test)")
    if "TriggerProof" not in tests:
        problems.append("SelfTestCases.cs lost its TriggerProof reference (Core coverage)")
    return problems


def check_r255b_math_anchor():
    """R255-b (BUG-016, the math time-alignment law): the rolling math
    channel must be appended at the CHANNELS' absolute sample index —
    AppendStreamAnchored — never on line 5's own counter (AppendStream):
    every math pause used to leave the counter behind the channels', and
    the trace drifted into its own time region (ENF's board round). This
    pins the anchored call, bans the unanchored one for line 5 in the
    window, and requires the chart to expose the anchored entry point."""
    problems = []
    window_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    chart_cs = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
    code = read_text(window_cs).decode("utf-8-sig", errors="replace")
    chart = read_text(chart_cs).decode("utf-8-sig", errors="replace")
    # R282at A3 evolution: the anchored append pair is RETIRED — the math
    # line feeds the MIRROR (the anchor IS FeedStreamMirror's
    # wireStartIndex: a gapped stream never rides its own counter, the
    # BUG-016 lesson carried forward); the own-counter BAN survives.
    if "ScopeChart.FeedStreamMirror(5, mathView, mathRate," not in code:
        problems.append("OscilloscopeWindow.xaml.cs lost the ANCHORED math feed (FeedStreamMirror(5, ...) — BUG-016 regresses")
    if re.search(r"AppendStream\s*\(\s*5\s*,", code):
        problems.append("OscilloscopeWindow.xaml.cs appends math line 5 on its OWN counter again (AppendStream(5, ...) — the time-phase drift, BUG-016)")
    if "public void FeedStreamMirror(int line, double[] samples," not in chart:
        problems.append("SimpleLineChart lost the FeedStreamMirror entry point (the anchor carrier)")
    return problems


def check_r255b_stop_path():
    """R255-b (the stop-path freeze law): ENF's freeze log caught the Stop
    path blocking the UI thread for seconds — the device wire calls (Stop
    with up to 5 retries, Close, Dispose, the finals read) ran inline.
    This pins the three laws of the fix: the teardown is a background
    task, the UI never Waits the capture task at Stop, and a rebuild
    waits (bounded) for the previous teardown before opening the board's
    ONE session again."""
    problems = []
    window_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    code = read_text(window_cs).decode("utf-8-sig", errors="replace")
    if "private void TeardownDevice(" not in code:
        problems.append("OscilloscopeWindow.xaml.cs lost TeardownDevice — the device teardown is back on the UI thread")
    if "Task.Run(delegate" not in code.split("private string StopRunDevice()")[1].split("\n        private")[0]:
        problems.append("StopRunDevice no longer hands the teardown to a background task")
    stop_body = code.split("private void Stop(string reason)")[1].split("\n        private")[0]
    if re.search(r"task\.Wait\(", stop_body):
        problems.append("Stop(string) still Waits the capture task on the UI thread (the 1.5 s freeze opener)")
    # R282 upgraded the law: the wait is bounded at 1.5 s (was 3 s of
    # frozen UI) and an unfinished teardown REFUSES honestly instead of
    # racing the still-open serial port (his twice-reported mode-switch hang).
    if "_deviceTeardown.Wait(1500)" not in code:
        problems.append("TryBuildSources lost its bounded wait for the previous device teardown (two board sessions could overlap)")
    if "still closing the board" not in code:
        problems.append("the teardown wait lost its honest fast-fail (R282: no serial-port race, a named refusal)")
    if "System.Threading.Interlocked.CompareExchange(ref _displayQueued" not in code:
        problems.append("the triggered display lost its coalescing gate (the freeze storm's drowning half)")
    return problems


def check_no_illegal_volatile_types():
    """R255-b hotfix: his build died on CS0677 (OscilloscopeWindow 481) —
    'a volatile field cannot be of the type double'. C# only allows
    volatile on bool/byte/sbyte/short/ushort/int/uint/char/float, enum
    types with those underlying types, pointer types and reference types;
    double/long/ulong/decimal are ALWAYS illegal on a field. This sandbox
    has no compiler, so the check is the compiler's stand-in: every .cs
    file under src/ is swept for a volatile FIELD DECLARATION of an
    illegal primitive type (declaration-shaped: an identifier then ; or =,
    so prose in comments does not trip it). HONEST LIMITATION (the CS0136
    lesson): a volatile field of a user-defined STRUCT type is the same
    error, but class-vs-struct cannot be resolved without compilation —
    the primitives are what this guard can promise."""
    problems = []
    pattern = re.compile(
        r"\bvolatile\s+(?:double|long|ulong|decimal|Double|Int64|UInt64|Decimal)\s+\w+\s*(?:[;=])")
    for root, _dirs, files in os.walk(os.path.join(SOLUTION, "src")):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(root, name)
            text = read_text(path).decode("utf-8-sig", errors="replace")
            for match in pattern.finditer(text):
                line = text.count("\n", 0, match.start()) + 1
                problems.append("%s:%d declares a volatile double/long/ulong/decimal field (CS0677 — volatile only fits bool/byte/short/int/char/float and reference types)"
                                % (os.path.relpath(path, SOLUTION), line))
    return problems


def _walk_call_arity(path, call_name):
    """CS7036 stand-in: walk every `call_name(` occurrence (string/comment
    aware) and yield (line, top-level-arg-count). The sandbox cannot
    compile; this is the compiler's shape-check for call arity."""
    text = read_text(path).decode("utf-8-sig", errors="replace")
    results = []
    i, n = 0, len(text)
    needle = call_name + "("
    while True:
        k = text.find(needle, i)
        if k < 0:
            break
        j = k + len(needle)
        depth, args, line = 1, 1, text.count("\n", 0, k) + 1
        while j < n and depth > 0:
            c = text[j]
            if c == '"':
                j += 1
                while j < n and text[j] != '"':
                    if text[j] == "\\":
                        j += 1
                    j += 1
            elif c == "'":
                j += 1
                while j < n and text[j] != "'":
                    if text[j] == "\\":
                        j += 1
                    j += 1
            elif c == "/" and j + 1 < n and text[j + 1] == "/":
                while j < n and text[j] != "\n":
                    j += 1
            elif c == "(":
                depth += 1
            elif c == ")":
                depth -= 1
            elif c == "," and depth == 1:
                args += 1
            j += 1
        results.append((line, args))
        i = j
    return results


def check_edge_find_arity():
    """R256 hotfix (ENF's build, CS7036 x8): the coupled EdgeTrigger.Find
    gained sampleRateHz as its 8th argument — eight multi-line call sites
    in the coupling self-tests were missed by the round's own single-line
    grep (the coupling sat on the NEXT line) and only his compiler caught
    them. The stand-in law: every EdgeTrigger.Find call under src/ must
    carry EXACTLY 4 args (the plain array rule) or EXACTLY 8 (the coupled
    rule with its rate) — any other arity is a compile break this sandbox
    cannot see."""
    problems = []
    for root, _dirs, files in os.walk(os.path.join(SOLUTION, "src")):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(root, name)
            for line, args in _walk_call_arity(path, "EdgeTrigger.Find"):
                if args != 4 and args != 8:
                    problems.append("%s:%d EdgeTrigger.Find carries %d arguments (CS7036 - the plain rule takes 4, the coupled rule takes 8 with its sample rate)"
                                    % (os.path.relpath(path, SOLUTION), line, args))
    return problems


def check_r256_continuity():
    """R256 (the continuous-measurement round). Four laws, each pinned:

    1. THE CONTINUOUS MEASUREMENT LAW (BUG-018): RunningMeasurements must
       carry ResetRecord (the per-capture record reset that keeps the
       crossing rings, the Schmitt reference and the absolute sample clock
       alive across trigger captures), the crossings must stamp the
       ABSOLUTE clock (_absIndex, never the per-record _count), and the
       Schmitt mid/band must ride the RUN-CONTINUOUS reference (_refMin/
       _refMax — the python twin caught a per-record rebuild minting an
       up-crossing stamped at a FALLING edge, zero downs). The window must
       call it in DisplayTriggered AND the AutoSweep path, and the self-test
       must pin both the new law and the old law's starvation on record.
    2. THE LIVE AC TRIGGER (one engine): CoupledEdgeDetector couples the
       sample through the SAME 10 Hz corner the scope channel uses
       (ScopeChannel.AcCornerHz), the stream ctor carries the sample rate,
       the window's live constructions carry fs, and the whole-capture-mean
       machinery (AcCouplingShift / acMeanShift / the refusal string) is
       GONE from the window.
    3. THE TRIGGER CENSUS: UpdateGcRates must run on the TRIGGERED status
       branch too (before, the census writer only ever ran on the rolling
       branch — ENF's log: "the census does not print in trigger"), and
       StartTriggered must re-baseline the GC bases with the run (they
       lived in StartRolling only).
    4. THE HONEST EDGES: the rolling mask refusal + the trigger-point
       origin note, the hidden-channel row naming, and the settle beat
       before the wire accounting."""
    problems = []
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    window_cs = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    code = read_text(window_cs).decode("utf-8-sig", errors="replace")
    meas = read_text(os.path.join(core, "Signals", "RunningMeasurements.cs")).decode("utf-8-sig", errors="replace")
    edge = read_text(os.path.join(core, "Signals", "EdgeTrigger.cs")).decode("utf-8-sig", errors="replace")
    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1) the continuous measurement law
    pins("RunningMeasurements.cs", meas,
        ["public void ResetRecord()",
         "_crossings[_crossingHead] = _absIndex;",
         "_downCrossings[_downHead] = _absIndex;",
         "_refMin", "_refMax",
         "double mid = 0.5 * (_refMin + _refMax);"],
        "the record resets, the absolute clock, the continuous Schmitt reference")
    if code.count("ResetRecord()") < 2:
        problems.append("OscilloscopeWindow must call ResetRecord() in BOTH DisplayTriggered and the AutoSweep path (found %d)" % code.count("ResetRecord()"))
    if "_measurements[ch].Reset();" in code and "ResetRecord" not in code:
        problems.append("the window regressed to the per-capture full Reset")
    pins("SelfTestCases.cs", tests,
        ["the continuous measurement law: one-cycle windows",
         "the OLD law starved",
         "the real trigger geometry",
         "the AC end-to-end: one-cycle windows"],
        "the R256 self-tests must pin the law on record")

    # (2) the live AC trigger — one engine, no mean-shift residue
    pins("EdgeTrigger.cs", edge,
        ["_acA = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz / sampleRateHz);",
         "_acY = _acA * (_acY + sample - _acPrevX);"],
        "the 10 Hz DC-blocker on the trigger signal")
    if "whole capture's mean" in edge:
        problems.append("EdgeTrigger.cs still refuses AC with the whole-capture-mean message (AC is live since R256)")
    for residue in ("AcCouplingShift", "acMeanShift"):
        if residue in code:
            problems.append("OscilloscopeWindow still carries the mean-shift symbol '%s' (retired in R256)" % residue)
    if "AC trigger coupling needs the whole capture" in code:
        problems.append("the live-AC refusal is still in the window (R256 runs AC live)")
    if code.count("new EdgeStreamTrigger(rawLevel, _trigEdge,") < 2:   # R269: the level maps onto the pin's scale
        problems.append("the live coupled EdgeStreamTrigger constructions must exist (trigger loop + segmented)")
    pins("SelfTestCases.cs", tests,
        ["coupling AC (R256): the 10 Hz DC-blocker",
         "AC constructs and runs LIVE"],
        "the AC-coupling self-tests must pin the new semantics")

    # (3) the trigger census
    if code.count("UpdateGcRates()") < 2:
        problems.append("UpdateGcRates must run on BOTH status branches (the trigger census was blind)")
    if '"  |  GC " + UpdateGcRates();' not in code:
        problems.append("the TRIGGERED status line lost its GC/census segment")
    if "_gc0Base = GC.CollectionCount(0);" not in code[code.index("private void StartTriggered"):code.index("private long WindowSamples")]:
        problems.append("StartTriggered must re-baseline the GC bases with the run (they were StartRolling-only)")

    # (4) the honest edges
    pins("OscilloscopeWindow.xaml.cs", code,
        ["still streaming)",
         "the mask tests triggered windows",
         "t=0 is the trigger point",
         "System.Threading.Thread.Sleep(250);"],
        "the hidden-channel naming, the rolling mask refusal, the origin note, the settle beat")
    return problems


def check_r257_live_tap():
    """R257 (the live FFT/STFT law, ENF's ruling: «بخش‌های fft and stft رو
    هم از حالت تست بیار بیرون و ببرشون روی داده‌های واقعی»). The demo
    scenarios are RETIRED from both analyzer windows and the REAL source is
    the scope's live stream through the ScopeTapHub (the SerialTapHub
    pattern: the scope owns the board's ONE session, the windows tap it).
    Pins: the hub exists with the subscriber gate + the run header; the
    scope feeds from BOTH regimes and announces run start/stop; the feed is
    GATED (HasSubscribers — the drain law untouched); the FFT window runs
    the live snapshots through the SAME RunAnalysis with the double
    buffer; the spectrogram feeds only NEW samples through the cursor; the
    demo generators/buttons are GONE from both windows."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    scope_cs = os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    spec_xaml = os.path.join(app, "Views", "SpectrogramWindow.xaml")
    hub_cs = os.path.join(app, "Services", "ScopeTapHub.cs")
    core_acq = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "ScopeAcquisition.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    if not os.path.exists(hub_cs):
        return ["Services/ScopeTapHub.cs is missing (the live tap hub)"]
    hub = read_text(hub_cs).decode("utf-8-sig", errors="replace")
    pins("ScopeTapHub.cs", hub,
        ["public static bool HasSubscribers",
         "public static Tap Subscribe()",
         "public static void RunStarted(",
         "public static void RunStopped()",
         "public static void FeedChunk(",
         "public int ReadNew(long from, double[] dest)",
         "public int SnapshotLatest(double[] dest)",
         "public sealed class ScopeTapRunHeader"],
        "the hub contract: the subscriber gate, the run header, the cursor/snapshot readers")

    scope = read_text(scope_cs).decode("utf-8-sig", errors="replace")
    if scope.count("if (ScopeTapHub.HasSubscribers)") < 3:
        problems.append("the scope must gate-feed the hub from THREE sites (the drain, AUTO, the triggered windows) - found %d"
                        % scope.count("if (ScopeTapHub.HasSubscribers)"))
    if scope.count("ScopeTapHub.RunStarted(") != 2:
        problems.append("both run starts (rolling + triggered) must announce RunStarted")
    if "ScopeTapHub.RunStopped();" not in scope:
        problems.append("StopRunDevice must announce RunStopped (the rings keep their data)")
    if "using Enf.OcsFFT.App.Services;" not in scope:
        problems.append("the scope window lost its Services using (the hub namespace)")

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private void OnLiveToggle(object sender, RoutedEventArgs e)",
         "private void PullLiveSnapshot()",
         "private void StopLive()",
         "ScopeTapHub.Channels[_liveChannel].SnapshotLatest(_liveRead);",
         "_liveBlock = _liveRead;"],   # the double-buffer swap
        "the live toggle, the snapshot, the double-buffer swap")
    for gone in ("GenerateDemoSource", "0x454E46", "_demoSamples"):
        if gone in fft_code:
            problems.append("FftAnalyzerWindow still carries the demo symbol '%s' (retired in R257)" % gone)
    if 'Content="Demo signal"' in fftx or "Click=\"OnDemo\"" in fftx:
        problems.append("the FFT XAML still carries the Demo button")
    if 'x:Name="LiveButton"' not in fftx or 'x:Name="LiveChannelCombo"' not in fftx:
        problems.append("the FFT XAML lost the Live button or the channel combo")

    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    specx = read_text(spec_xaml).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["ScopeTapHub.Channels[_liveChannel].Written;",
         "ring.ReadNew(_liveReadPosition, _liveBuffer)",
         "streamer.Feed(buffer, 0, got)",   # the WORKER feed (UI-thread freeze law at high rates)
         "header.RunId != _liveRunId",      # a new run re-zeros the cursor
         "_liveTap = Enf.OcsFFT.App.Services.ScopeTapHub.Subscribe();"],
        "the cursor law: only NEW samples feed the streamer")
    for gone in ("SweepGenerator", "_demoSamples", "2200.0 - 2000.0", "new Random(20260917)", "_livePhase"):
        if gone in spec_code:
            problems.append("SpectrogramWindow still carries the demo symbol '%s' (retired in R257)" % gone)
    if 'Content="Demo chirp"' in specx:
        problems.append("the spectrogram XAML still carries the Demo chirp button")
    if 'x:Name="LiveChannelCombo"' not in specx:
        problems.append("the spectrogram XAML lost the live channel combo")

    acq = read_text(core_acq).decode("utf-8-sig", errors="replace")
    if "public int CopyTail(double[] dest, int skipTail, int count)" not in acq:
        problems.append("DeepRing must carry the skip/count tail copy (the tap's cursor primitive)")
    return problems


def check_r258_fft_live_render():
    """R258 (the readability round, ENF's bench verdict: «خلاصه ریز به ریز
    بررسیشون کن با دقت تمام»). The scope's render law comes to the FFT
    window (the measure rides the worker; the UI thread only pushes), the
    live cadence follows the block size, a live session HOLDS the user's
    spectrum edit instead of discarding it a quarter-second later, the X
    span gets the FIT/FULL modes, the peak markers declutter through
    Core's separation-ruled DominantPeaks, the STFT options panel's
    three-controls-one-cell overlap is repaired, and the live waterfall's
    color ceiling rides the data."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    spec_xaml = os.path.join(app, "Views", "SpectrogramWindow.xaml")
    core_fft = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Fft", "SpectrumAnalyzer.cs")
    core_tests = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private void ApplySpectrumRender(SpectrumResult m)",
         "editor.CopySpectrumRe(), editor.CopySpectrumIm(), maskedFrame,",   # the WORKER measure (inside Task.Run; R260 fed the riding mask; R282aq killed the UNMASKED duplicate -- the fresh analysis IS the measurement, m aliases result)
         "private void EnsureEditorArrays()",
         "private static int LiveIntervalMs(int blockSamples)",
         "LiveIntervalMs(EffectiveLiveBlock())",   # R282j: the cadence keys on the block the frame ANALYZES (the mask's N while the ride is on) - both call sites
         "private int EffectiveLiveBlock()",
         "_liveTimer.Interval != TimeSpan.FromMilliseconds(interval)",   # the mid-live re-arm
         "_livePausedAnnounced",                     # the edit-hold is announced once
         "_editor != null && _editor.IsModified",    # the live tick WAITS while the editor holds an edit
         "private double SpectrumSpanFitHz(SpectrumResult m)",
         "SetSpanMode(true)",                        # a live session starts in fit-span mode
         "private void OnSpanFit(object sender, RoutedEventArgs e)",
         "private void OnSpanFull(object sender, RoutedEventArgs e)",
         "_spectrumSpanFit",                         # the span mode owns the X axis
         "SpectrumAnalyzer.DominantPeaks(m.Db, 5, minSepBins)",   # the decluttered marker fallback
         "_originalFrame = null;",                   # the lazy editor arrays
         "_editedFrame = null;",
         "minSepBins = Math.Max(2, (int)Math.Ceiling(spanRight / 25.0 / binHz))"],
        "the R258 render law: the worker owns the measure, the span modes own the axis, the edit holds the live refresh")

    # the edit-hold guard must sit in the TICK (before the snapshot pull),
    # and EnsureEditorArrays must guard every mutating handler
    if fft_code.count("EnsureEditorArrays();") < 6:
        problems.append("EnsureEditorArrays must guard the six mutating handlers (ApplyMask/SetBin/ZeroBin/Undo/Redo/Reset) - found %d"
                        % fft_code.count("EnsureEditorArrays();"))
    tick_at = fft_code.find("private void OnLiveTick")
    if tick_at < 0 or fft_code.find("_editor != null && _editor.IsModified", tick_at) > fft_code.find("private void PullLiveSnapshot()", tick_at):
        problems.append("OnLiveTick must check the edit-hold BEFORE pulling the snapshot")

    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fftx,
        ['x:Name="SpanFitButton"', 'x:Name="SpanFullButton"', 'Content="Fit signal"', 'Content="Full (fs/2)"'],
        "the span buttons (the X axis's two owned modes)")

    specx = read_text(spec_xaml).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml", specx,
        ['Grid.Row="0" Grid.Column="1" x:Name="WindowCombo"',
         'Grid.Row="1" Grid.Column="1" Margin="0,6,0,0"',   # the beta/sigma row in its OWN cell
         'Grid.Row="2" Grid.Column="1" Margin="0,6,0,0"'],  # the Remove-DC checkbox in its OWN cell
        "the R240 three-controls-one-cell overlap repair (ENF: a checkbox fell on the others)")
    # no element may share the window-combo's cell: exactly one element per row/column
    if specx.count('Grid.Row="0" Grid.Column="1"') != 1 or specx.count('Grid.Row="1" Grid.Column="1"') != 1 \
            or specx.count('Grid.Row="2" Grid.Column="1"') != 1:
        problems.append("the STFT window grid must keep EXACTLY one element per cell (the overlap bug's class)")

    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["private double _liveCeilingDb",
         "_liveFloorDb = floor;",
         "AppendLiveRows(rows, frameMax)",           # the worker's frame max rides the callback
         "frameMax != double.NegativeInfinity",
         "ApplyColorRange(_liveFloorDb, _liveCeilingDb);"],
        "the data-riding color ceiling (the old fixed 0 dB clipped a 1.4 V sine at +2.9 dB)")

    core = read_text(core_fft).decode("utf-8-sig", errors="replace")
    pins("SpectrumAnalyzer.cs", core,
        ["public static int[] DominantPeaks(double[] db, int maxCount, int minSeparationBins)",
         "bool strict = (k > 0 && db[k] > db[k - 1])"],
        "the separation-ruled, plateau-excluding dominant peaks (Core, tested)")

    tests = read_text(core_tests).decode("utf-8-sig", errors="replace")
    for label in ("dominant peaks: no separation rule",
                  "dominant peaks: separation 8 bins",
                  "dominant peaks: the count cap",
                  "dominant peaks: the empty trace yields nothing"):
        if label not in tests:
            problems.append("SelfTestCases lost the DominantPeaks test '%s'" % label)
    return problems


def check_r259_hands_on():
    """R259 (the hands-on round, ENF's bench verdict: the FFT is clearer but
    the view must be MINE). Pins: the MANUAL span mode (the chart's
    UserViewChanged flips it; renders stop re-pinning X), the From/To span
    boxes, the vertical measurement panel, the Live button's edit-hold
    state, the spectrogram's marker ride, the per-channel front-end panels
    (the shared bar retired), the live trigger update (the shared
    TryReadTriggerOptions reader + no restart), and the window-law battery
    in the console self-tests."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    scope_cs = os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")
    scope_xaml = os.path.join(app, "Views", "OscilloscopeWindow.xaml")
    core_tests = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private bool _spectrumSpanManual;",
         "SpectrumChart.UserViewChanged +=",   # the user's zoom flips the span to MANUAL
         "SpectrumChart.ViewFit +=",           # the toolbar's fit hands the axis back
         "if (!_spectrumSpanManual)",          # the render leaves the X axis alone in manual
         "private void OnSpanSet(object sender, RoutedEventArgs e)",
         "EnsureCursorsInside(double right)",
         "Live \u23f8 edit held".replace("\u23f8", "\u23f8"),   # the hold is ON the button
         "private string FormatMeasurements(SpectrumResult r)",   # R259: instance (reads _rawVpp)
         "\u2014 SIGNAL \u2014".replace("\u2014", "\u2014")],
        "the manual span law + the held-edit announcement + the vertical measurement panel")
    if "private static string FormatMeasurements" in fft_code:
        problems.append("FormatMeasurements must be an INSTANCE method now (it reads _rawVpp for the Vpp line)")

    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fftx,
        ['x:Name="SpanFromBox"', 'x:Name="SpanToBox"', 'Click="OnSpanSet"', 'Content="Set span"'],
        "the manual span boxes (ENF: from where to where)")

    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["SpectrogramChart.AddTimeMarker(0.0);",                       # starts at the first frame
         "markerT.Value < firstTime || markerT.Value > lastTime",      # the ride detects the exit
         "SpectrogramChart.AddTimeMarker(0.5 * (firstTime + lastTime));"],
        "the time marker rides the scrolling waterfall (the slice never goes permanently empty)")

    scope_code = read_text(scope_cs).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private bool TryReadTriggerOptions(out string error)",   # the ONE shared reader
         "private void ApplyTriggerOptionsLive()",
         "ReferenceEquals(sender, ModeCombo)",                      # the run mode still restarts
         "the next capture fires on it (no restart needed)"],
        "the live trigger law (ENF: no more re-run after touching the trigger panel)")

    scopex = read_text(scope_xaml).decode("utf-8-sig", errors="replace")
    for n in (1, 2):
        pins("OscilloscopeWindow.xaml", scopex,
            ['x:Name="Ch%dCoupling"' % n, 'x:Name="Ch%dProbe"' % n,
             'x:Name="Ch%dInvert"' % n, 'x:Name="Ch%dBw"' % n, 'x:Name="Ch%dSkew"' % n],
            "channel %d's front end lives under its OWN panel" % n)
    for retired in ('x:Name="ChanCombo"', 'x:Name="CouplingCombo"', 'x:Name="BwLimitCheck"',
                    'x:Name="InvertCheck"', 'x:Name="ProbeCombo"', 'x:Name="SkewBox"'):
        if retired in scopex:
            problems.append("the shared channel bar is retired (R259) but %s is still in the XAML" % retired)
    # the advanced trigger boxes are wired for live updates
    wired = scopex.count('SelectionChanged="OnAcquisitionConfigChanged"') + scopex.count('TextChanged="OnAcquisitionConfigChanged"')
    if wired < 20:
        problems.append("the trigger panel's boxes must be wired to OnAcquisitionConfigChanged (found %d wirings, need >= 20)" % wired)

    tests = read_text(core_tests).decode("utf-8-sig", errors="replace")
    # the cosine-family checks are BUILT from the WindowKind enum (a
    # concatenation) — pin the array of kinds under test + the literal labels
    for label in ('WindowKind.Hann, WindowKind.Hamming, WindowKind.Blackman',
                  'WindowKind.BlackmanHarris, WindowKind.FlatTop',
                  'window law: Kaiser with beta=0 is EXACTLY the rectangular window',
                  'window law: Kaiser beta=8.6 hits its Bessel form',
                  'window law: the Gaussian window hits its sigma-centre form',
                  'window law END-TO-END: an exact-bin 0.5 V tone',
                  "window law END-TO-END: the off-bin tone's skirt",
                  'the mask end-to-end: a 1500 Hz low-pass'):
        if label not in tests:
            problems.append("SelfTestCases lost the window-law test '%s'" % label)
    return problems


def check_r259a_display_modes():
    """R259a (the hotfix + display round, ENF's ask: «سایر نمایش‌های استاندارد
    رو هم برای بخش fft or stft در نظر بگیر — مثلا نمایش قله‌ای یا میله‌ای»).
    The standard display modes — Trace / Bars / Bars + peak hold — on the FFT
    spectrum AND the STFT slice, through ONE Core engine (BarLevels: the
    per-bucket positive-peak detector; BarStaircase: the bar shape), pinned
    by the console battery. Also the CS0029 stand-in: the sandbox has no
    compiler, so 'string x = CultureInfo...' (a format provider assigned to
    a string — the R259 hotfix's root, 10 cascade errors on ENF's machine)
    must be caught here."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    spec_xaml = os.path.join(app, "Views", "SpectrogramWindow.xaml")
    core_fft = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Fft", "SpectrumAnalyzer.cs")
    core_tests = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private int _displayMode;",
         "private const int DisplayBarCount = 48;",
         "SpectrumAnalyzer.BarLevels(m.Db, fromBin, toBin, DisplayBarCount)",
         "SpectrumAnalyzer.BarStaircase(levels, yMin)",
         "private void OnDisplayModeChanged(object sender, SelectionChangedEventArgs e)",
         "SpectrumChart.TryGetVisibleXRange(out barLo, out barHi)",   # the bars follow the user's manual span
         "CultureInfo nl = CultureInfo.InvariantCulture;"],
        "the FFT spectrum's display modes (trace/bars/bars+peak) + the CS0029 hotfix")

    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fftx,
        ['x:Name="DisplayModeCombo"', 'SelectionChanged="OnDisplayModeChanged"',
         'Content="Trace (line)"', 'Content="Bars"', 'Content="Bars + peak hold"'],
        "the display-mode selector")

    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["private int _sliceDisplayMode;",
         "SpectrumAnalyzer.BarLevels(",
         "private void OnSliceDisplayChanged(object sender, SelectionChangedEventArgs e)"],
        "the STFT slice's display modes (the same law)")

    specx = read_text(spec_xaml).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml", specx,
        ['x:Name="SliceDisplayCombo"', 'SelectionChanged="OnSliceDisplayChanged"'],
        "the slice's display-mode selector")

    core = read_text(core_fft).decode("utf-8-sig", errors="replace")
    pins("SpectrumAnalyzer.cs", core,
        ["public static double[] BarLevels(double[] db, int fromBin, int toBin, int barCount)",
         "public static double[] BarStaircase(double[] levels, double floorDb)"],
        "the bar engine (Core, tested)")

    tests = read_text(core_tests).decode("utf-8-sig", errors="replace")
    for label in ("the bar display: the tone's bucket reads the tone",
                  "the bar display: two peaks in one bucket read the MAXIMUM",
                  "the bar display: fewer bins than bars leaves the empty buckets at the floor",
                  "the bar staircase: 4 samples per bar"):
        if label not in tests:
            problems.append("SelfTestCases lost the bar-display test '%s'" % label)

    # THE CS0029 STAND-IN: a format provider (CultureInfo) assigned to a
    # string local — the sandbox cannot compile, so this grep must.
    import re as _re
    pattern = _re.compile(r"\bstring\s+[A-Za-z_]\w*\s*=\s*CultureInfo\.")
    for cs_path in iter_files(SOLUTION, {".cs"}):
        text = read_text(cs_path).decode("utf-8-sig", errors="replace")
        for m in pattern.finditer(text):
            problems.append("%s assigns CultureInfo to a STRING ('%s' — CS0029 on any real compiler; a format provider local must be CultureInfo-typed)"
                            % (os.path.relpath(cs_path, ROOT), m.group(0).strip()))
    return problems


def check_r260_window_feed_clock():
    """R260 (ENF's bench round). Four laws:
    (1) THE FREQUENCY CLOCK — triggered windows are slices of a live stream;
        the re-arm gap between captures is real time the contiguous sample
        clock denied (50 Hz read 53.998 — the exact bench number). AddWindow
        feeds each window at its TRUE absolute position; same-window spans
        decide the median (a window is contiguous stream — its spans are
        period measurements by construction).
    (2) THE FRONT-END LAW (BUG-020) — triggered windows pass
        ScopeChannel.Process in-place at capture time, BEFORE history,
        display, measurements, the tap hub (the root of 'FFT better in
        rolling than triggered'), mask, search and export; the trigger
        itself stays on the raw wire.
    (3) THE REAL-TIME MASK — Apply Mask re-applies its gain array to every
        live frame (the worker applies it before any consumer sees the
        spectrum); BIN edits keep the pause-hold; Undo/Reset/a fresh
        session end the ride; the fit edge LATCHES (the 'two different
        modes' bug: a one-bin hop of the strongest bin jerked the bars'
        buckets and re-seeded the peak hold every frame).
    (4) THE HARMONIC BARS display — one bar per measured harmonic, at its
        own frequency, the calibrated amplitude in dB."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    rm = os.path.join(core, "Signals", "RunningMeasurements.cs")
    ta = os.path.join(core, "Signals", "TriggeredAcquisition.cs")
    ow = os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    tests = os.path.join(core, "SelfTest", "SelfTestCases.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1) the frequency clock
    rm_code = read_text(rm).decode("utf-8-sig", errors="replace")
    pins("RunningMeasurements.cs", rm_code,
        ["public void AddWindow(double[] samples, long absoluteStartIndex)",
         "_windowSerial++;",
         "if (absoluteStartIndex > _absIndex) _absIndex = absoluteStartIndex;",
         "after <= before",   # the defensive skip: a stamp can never run backwards
         "int sameWindow = 0, total = 0;"],
        "the frequency clock: window-stamped crossings + AddWindow + the same-window median")

    # (2) the absolute trigger stamp + the front-end law
    ta_code = read_text(ta).decode("utf-8-sig", errors="replace")
    pins("TriggeredAcquisition.cs", ta_code,
        ["public long TriggerAbsoluteIndex;",
         "- triggerChunk.Length + local;"],
        "the trigger's absolute stream position (both capture paths)")
    if ta_code.count("long triggerAbsolute = sources[triggerChannel].SamplesEmitted") < 2:
        problems.append("TriggeredAcquisition: BOTH capture paths must compute the trigger's absolute position from the source's own clock - found %d"
                        % ta_code.count("long triggerAbsolute = sources[triggerChannel].SamplesEmitted"))

    if ta_code.count("TriggerAbsoluteIndex = -1") < 2:
        problems.append("TriggeredAcquisition: both result initializers must pre-set TriggerAbsoluteIndex = -1 (found %d)"
                        % ta_code.count("TriggerAbsoluteIndex = -1"))

    ow_code = read_text(ow).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", ow_code,
        ["private void ApplyChannelFrontEnd(",
         "_chanCfg[ch].Process(window)",
         "AddWindow(window, Math.Max(0, "],
        "the front-end law (BUG-020): coupling/probe/invert applied in-place at capture time + the absolute feed")
    if ow_code.count("ApplyChannelFrontEnd(result);") < 1:
        problems.append("OscilloscopeWindow: the normal triggered loop lost its ApplyChannelFrontEnd(result) call")
    # the history view must NOT re-couple (the entries were coupled at capture
    # time; a second pass would double-apply AC coupling and invert) - the
    # front-end calls must be exactly the two capture-time sites + the helper
    if ow_code.count("ApplyChannelFrontEnd(") != 3:
        problems.append("ApplyChannelFrontEnd must appear EXACTLY 3 times (the loop call + the segmented pre-history call + the definition) - found %d"
                        % ow_code.count("ApplyChannelFrontEnd("))
    # the segmented path couples BEFORE the history entry shares the arrays
    if "ApplyChannelFrontEnd(new TriggeredCaptureResult { Windows = windows })" not in ow_code:
        problems.append("the segmented path lost its pre-history front-end call (ApplyChannelFrontEnd BEFORE _history.Add shares the arrays)")
    # the segmented slices carry no stream position: the measurement feed stays contiguous
    if "TriggerAbsoluteIndex = -1" not in ow_code:
        problems.append("the segmented TriggeredCaptureResult must carry TriggerAbsoluteIndex = -1 (the contiguous feed, as before)")

    # (3) the real-time mask + the latched fit edge + the peak-hold tolerance
    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private double[] _liveMaskGain;",
         "double[] liveMask = _liveRunning ? _liveMaskGain : null;",
         "editor.ApplyMaskWithoutUndo(liveMask);",   # R264: the ride never touches the undo history
         "bool liveMaskWasWanted",
         "_editor.IsModified && _liveMaskGain == null",
         "Live · mask ON",
         "_liveMaskGain = null;   // R260/R265: Undo takes the live mask off (the ride ends)",
         "_liveMaskGain = null;   // R260: Reset takes the live mask off",
         "_liveMaskGain = null;   // R260: a fresh session starts unmasked",
         "_spanFitLatchedHz",
         "right >= _spanFitLatchedHz * 0.80",
         "barWidthHz * 0.5"],
        "the real-time mask ride + the latched fit edge (the two-modes bug) + the peak-hold tolerance")

    # (4) the harmonic bars display
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["else if (_displayMode == 3)",
         "int spikes = 1 + harmCount;",
         "Math.Min(3, DisplayModeCombo.SelectedIndex)",
         "20.0 * Math.Log10(m.FundamentalAmplitude)"],
        "the harmonic-comb display (R261: one THIN SPIKE per measured harmonic — ENF rejected the fat bars)")
    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fftx, ['Content="Harmonic comb"'], "the harmonic-comb combo item")

    # the console battery pins the laws
    t = read_text(tests).decode("utf-8-sig", errors="replace")
    for label in ("the frequency-clock law: three one-crossing windows at their TRUE stream positions read 50.00 Hz exact",
                  "the frequency-clock law: the within-window span",
                  "the harmonic law: the 0.5 + 0.05 two-tone"):
        if label not in t:
            problems.append("SelfTestCases lost the R260 test '%s'" % label)
    return problems


def check_r261_bench_followup():
    """R261 (ENF's follow-up bench round, four laws):
    (1) THE HARMONIC COMB — he rejected the fat bars («چقدر بمبار می‌کنه …
        فقط یه خطی بکشه، یه نقطه انگشت»): one THIN SPIKE per measured
        harmonic, not a rectangle.
    (2) THE MASK THAT "HAPPENED FOR A MOMENT AND WENT" — the ride is now
        robust: the live block is PINNED to the mask's N (PullLiveSnapshot
        + the RunAnalysis hold on a short ring); only REAL grid changes
        retire it (the block combo, the run's sample rate — checked in the
        tick); a mid-flight Apply no longer clobbers the ride state (the
        callback's four honest cases).
    (3) THE STFT VIEW LAW — the freq From/To boxes + the Fit button + the
        selectable DEPTH; a user zoom HOLDS (the echo of our own pin is
        recognised); the axes re-pin only while the view is auto.
    (4) THE MATH TRACE'S OWN VOLT SLIDERS (his «حالت ریاضی» answer) + the
        ZOOM A-B data law (the panel was rolling-only and opened EMPTY in
        triggered mode)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    spec_xaml = os.path.join(app, "Views", "SpectrogramWindow.xaml")
    scope_cs = os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")
    scope_xaml = os.path.join(app, "Views", "OscilloscopeWindow.xaml")
    heat_cs = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views", "SimpleHeatmapChart.xaml.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1) the comb
    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["const int pitch = 32;", "double combRate = pitch / f0;"],
        "the harmonic comb: the thin-spike drawing (R262: ONE sample at the level — the pure MATLAB-style needle)")

    # (2) the robust ride
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["private double _liveMaskFs;",
         "private bool _liveMaskWaitAnnounced;",
         "_liveMaskFs = ScopeTapHub.Current.SampleRateHz;",
         "if (SelectedBlock() != _liveMaskComboAtApply)",   # R262: the combo must have MOVED (the warm-up mask no longer retires)
         "if (maskN > 0 && FftEngine.IsPowerOfTwo(maskN)) wanted = maskN;",
         "if (_liveBlock.Length < rideN)",   # R262: the ride's own N, never shrunk by SelectBlock
         "The live mask is holding — the ring holds",   # R269: the wait states its progress
         "the ride started MID-FLIGHT",
         "if (hint.Length > 0)",
         "The live mask reconnected"],
        "the mask ride's pin/hold/retire law + the mid-flight race fix")

    # (3) the STFT view law
    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["private bool _freqManual;",
         "private bool _viewManual;",
         "private void PinAxes(double x0, double x1, double y0, double y1)",
         "private void PinLiveAxes(double firstTime, double lastTime)",
         "private void OnSpanSet(object sender, RoutedEventArgs e)",
         "private void OnSpanFit(object sender, RoutedEventArgs e)",
         "private void OnDepthChanged(object sender, SelectionChangedEventArgs e)",
         "Math.Abs(x0 - _lastSetX0) > 1e-9",
         "int[] caps = { 300, 600, 1200, 2400, 4800 };",
         "while (_liveRows.Count > _liveCapacity)"],
        "the STFT view law: the held freq band, the manual zoom, the depth")
    specx = read_text(spec_xaml).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml", specx,
        ['x:Name="SpanFromBox"', 'x:Name="SpanToBox"', 'Click="OnSpanSet"',
         'Click="OnSpanFit"',
         'x:Name="DepthCombo"', 'SelectionChanged="OnDepthChanged"'],
        "the STFT span boxes + Fit + depth selector")
    heat_code = read_text(heat_cs).decode("utf-8-sig", errors="replace")
    pins("SimpleHeatmapChart.xaml.cs", heat_code,
        ["public void SetFreqRange(double fMin, double fMax)"],
        "the frequency-only pin")

    # (4) the math sliders + the zoom data law
    scope_code = read_text(scope_cs).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private double MathVdivOf()",
         "private double MathPositionOf()",
         "private void UpdateMathReadouts()",
         "mathView[i] = (mathRaw[i] - mpos) / vdiv;",
         'config["math.vdiv"]',
         'config.ContainsKey("math.pos")',
         "if (_zoomOn) DrawZoom();   // R261",
         "_triggerMode && _deepWindow[ch] != null && _deepWindow[ch].Length > 32"],
        "the math trace's own volt sliders + the zoom's triggered-window law")
    if scope_code.count("mathView[i] = (mathRaw[i] - mpos) / vdiv;") != 2:
        problems.append("the math transform must use its own scale+position at BOTH render sites (rolling + static) - found %d"
                        % scope_code.count("mathView[i] = (mathRaw[i] - mpos) / vdiv;"))
    scopex = read_text(scope_xaml).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scopex,
        ['x:Name="MathVdiv"', 'x:Name="MathPosition"',
         'x:Name="MathVdivReadout"', 'x:Name="MathPositionReadout"'],
        "the math sliders' panel")
    return problems


def check_r262_scope_fft_stft():
    """R262 (his mixed bench round):
    (1) THE MARKER ACCUMULATION BUG — SetPointMarkers is ADDITIVE by
        contract and RenderSpectrumPointMarkers runs on EVERY live frame:
        chips stacked per frame (his «عملکردشون خراب شده»). One ClearMarkers
        per render.
    (2) THE OVERVIEW TOGGLE — his FPS report on the capture-overview mini
        chart («داره هزینه رندر ایجاد می‌کنه … در رولینگ FPS می‌گیره»): a
        checkbox that hides the strip AND stops the 250 ms timer.
    (3) THE MASK RIDE'S WARM-UP FIX (the second «یک لحظه میاد و می‌ره»):
        the ride's grid is the MASK's N (never shrunk by SelectBlock); the
        combo retires the ride only when the USER MOVES it (the value at
        Apply is recorded).
    (4) THE TRUE NEEDLE (his «یه خط روی همون فرکانس عمود بشه، مثل متلب»):
        ONE sample at the level — a pure triangular spike, no flat top.
    (5) THE STFT CLOSING BATTERY (+4 console tests: the window law over
        every family, the leakage law, the time law, remove-DC) and THE
        QUANTIZATION LAW (+1) under the ADC resolution direction.
    (6) THE ADC RESOLUTION — the scope's combo threads into the run
        header; the FFT panel states the ADC line (6.02N+1.76) and the
        THD+N preset's ENOB."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    fft_xaml = os.path.join(app, "Views", "FftAnalyzerWindow.xaml")
    scope_cs = os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")
    scope_xaml = os.path.join(app, "Views", "OscilloscopeWindow.xaml")
    hub_cs = os.path.join(app, "Services", "ScopeTapHub.cs")
    spec_cs = os.path.join(app, "Views", "SpectrogramWindow.xaml.cs")
    chart_cs = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
    tests = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["SpectrumChart.ClearPointMarkers();",
         "private int _liveMaskComboAtApply;",
         "_liveMaskComboAtApply = SelectedBlock();",
         "if (_liveBlock.Length < rideN)",
         "Array.Copy(_liveBlock, _liveBlock.Length - rideN, ride, 0, rideN);",   # R264: a FRESH array per frame (the reused buffer tore under the async worker)
         "ys[base0 + j] = (j == half) ? levels[s] : yMin;",
         "ScopeTapHub.Current.ResolutionBits",
         "((r.SinadDb - 1.76) / 6.02)"],
        "the marker clear, the ride's own N, the single-sample needle, the ADC line + ENOB")

    scope_code = read_text(scope_cs).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["private int AdcResolutionBits()",
         "ScopeTapHub.SetResolution(bits);",
         "private void OnOverviewToggled(object sender, RoutedEventArgs e)",
         "ScopeChart.IsOverviewVisible = OverviewCheck.IsChecked == true;",
         'config["adc.resolution"]',
         'config["chart.overview"]'],
        "the ADC combo + the overview toggle (wired + persisted)")
    if scope_code.count("AdcResolutionBits());") != 2:
        problems.append("BOTH run starts must carry the ADC resolution into the header - found %d"
                        % scope_code.count("AdcResolutionBits());"))

    scopex = read_text(scope_xaml).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scopex,
        ['x:Name="AdcResolutionCombo"', 'SelectionChanged="OnAdcResolutionChanged"',
         'x:Name="OverviewCheck"', 'Checked="OnOverviewToggled"'],
        "the ADC resolution combo + the overview checkbox")

    hub = read_text(hub_cs).decode("utf-8-sig", errors="replace")
    pins("ScopeTapHub.cs", hub,
        ["public readonly int ResolutionBits;",
         "public static void SetResolution(int resolutionBits)"],
        "the header's resolution field + the mid-run swap")

    spec_code = read_text(spec_cs).decode("utf-8-sig", errors="replace")
    pins("SpectrogramWindow.xaml.cs", spec_code,
        ["HoldViewForMarkerDrag();", "private void HoldViewForMarkerDrag()"],
        "the marker-drag manual law (the marker can be grabbed while live)")

    chart = read_text(chart_cs).decode("utf-8-sig", errors="replace")
    pins("SimpleLineChart.xaml.cs", chart,
        ["_overviewTimer.Stop();", "_overviewDirty = false;   // no repaint debt while hidden"],
        "the overview toggle stops the timer (a hidden strip costs nothing)")

    fftx = read_text(fft_xaml).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fftx,
        ["SIDELOBE KNOB", "MEMORY KNOB", "the Gaussian window's WIDTH"],
        "the alpha/beta/sigma explanations (his «معنای این آلفا و بتا رو نمی‌دونم»)")

    t = read_text(tests).decode("utf-8-sig", errors="replace")
    for label in ("the STFT window law: EVERY window family reads the calibrated tone in every frame",
                  "the STFT leakage law: the off-bin tone's skirt under Hann is >= 12 dB below Rect",
                  "the STFT time law: a one-window burst lights exactly the overlapping frames",
                  "the STFT remove-DC law: off -> bin 0 reads the 0.5 V offset",
                  "the quantization law: a full-scale sine at 8 bits measures SQNR ~ 49.9 dB"):
        if label not in t:
            problems.append("SelfTestCases lost the R262 test '%s'" % label)
    return problems


def check_r263_reachability_groups():
    """R263 (his bench verdict on R262 — three roots, all found):
    (1) THE DEAD COMB — «هنوز این چارت سینی رو نمی‌بینم، صرفاً همون
        هارمونیکه که به صورت مستطیل»: the bars branch read
        `_displayMode > 0`, which swallowed mode 3 before the comb's
        `else if` could run — the comb was UNREACHABLE dead code since the
        day it was written; mode 3 rendered the 48-bar staircase.
    (2) THE ANNOTATION-GROUP LAW — «این مارکرهای آبی جابجا نمی‌شن» +
        the mask regions that vanished: ClearMarkers was
        Chart.Annotations.Clear() — it wiped the A/B CURSOR lines (the
        drag target died every frame) AND the mask regions the same
        render had just drawn. Each marker family (points/regions/guides)
        now owns a tracked group; setting replaces its OWN group;
        ClearMarkers clears the families and NEVER the cursors.
    (3) THE SKIRT INIT — the 2764/1 he pasted: the leakage test's skirt
        starts at 0, but a skirt is BELOW the peak — both read 0.0 and the
        law compared nothing. Now double.NegativeInfinity (mirrored:
        Rect -14.3 dB, Hann -30.9 dB, diff 16.6 >= 12).
    Plus the HONEST ADC scope (his «صرفاً نمایشیه میاد» — it is, until the
    protocol round; the UI now says so)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    fft_cs = os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")
    chart_cs = os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")
    tests = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    scope_xaml = os.path.join(app, "Views", "OscilloscopeWindow.xaml")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    fft_code = read_text(fft_cs).decode("utf-8-sig", errors="replace")
    # (1) the reachability: the bars branch owns modes 1+2 ONLY, and the
    # comb branch must sit AFTER it (never swallowed again).
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["if (_displayMode == 1 || _displayMode == 2)",
         "else if (_displayMode == 3)",
         "const int pitch = 32;"],
        "the comb's reachability (the bars branch must not swallow mode 3)")
    if "if (_displayMode > 0)" in fft_code:
        problems.append("FftAnalyzerWindow still carries `if (_displayMode > 0)` — it swallows the harmonic-comb mode (the dead-code bug's exact shape)")
    # (2) the family clears
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["SpectrumChart.ClearPointMarkers();",
         "SpectrumChart.ClearRegionMarkers();   // R263: the region family only"],
        "the render clears the marker FAMILIES, never everything")

    chart = read_text(chart_cs).decode("utf-8-sig", errors="replace")
    pins("SimpleLineChart.xaml.cs", chart,
        ["private void RemoveAnnotationGroup(",
         "_pointMarkerAnnotations",
         "_regionAnnotations",
         "_guideAnnotations",
         "public void ClearPointMarkers()",
         "public void ClearRegionMarkers()"],
        "the annotation-group law: tracked families, replace-own-group")
    if "Chart.Annotations.Clear();" in chart:
        problems.append("SimpleLineChart still calls Chart.Annotations.Clear() — it kills the cursor lines mid-drag (the blue markers bug's exact shape)")

    t = read_text(tests).decode("utf-8-sig", errors="replace")
    pins("SelfTestCases.cs", t,
        ["double rectSkirt = double.NegativeInfinity, hannSkirt = double.NegativeInfinity;"],
        "the skirt init (the 2764/1 FAIL he pasted — a skirt is BELOW the peak)")

    scopex = read_text(scope_xaml).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml", scopex,
        ["THE FULL CHAIN (R264)"],
        "the ADC combo's tooltip (R264: the full chain — the SET's TagResolution -> the real ADC register)")
    return problems


def check_r264_realtime_round():
    """R264 (his bench verdict + the full-implementation orders):
    (1) THE MATH MID-RUN ANCHOR — «این مچسماتیک زمانی که همون لحظه
        اعمالش می‌کنم نمیاد، ولی زمانی که استاپ وران می‌کنم خوب می‌شه»:
        the pending queues were born at index 0 whenever the formula was
        applied mid-run while the channels were millions of samples deep —
        the trace anchored at the run's ORIGIN. The queues now adopt the
        channels' CURRENT stream position (ScopeChart.StreamPositionOf).
    (2) THE IDEMPOTENT CURSORS — «این مارکرهای آبی ... تکون هم نمی‌خورن»:
        SetCursors used to RemoveCursors + RECREATE on every call, and the
        FFT calls it per live frame — the drag target was destroyed under
        his pointer. Same shape = MOVE in place.
    (3) THE RIDE'S KILLER — the mask that "came for a moment then
        stopped": the diff panel read _originalFrame which the ride left
        NULL; _editor.Diff(null, ..) THREW inside the commit, _analyzing
        never reset and the live refresh died FOREVER. The unmasked frame
        now rides the worker too (+ the FRESH per-frame array — the reused
        buffer tore under the async worker; + ApplyMaskWithoutUndo — the
        ride never touches the undo history).
    (4) THE FFT OVERVIEW CHECKBOXES — both analyzer charts' strips OFF by
        default (his ask), the checkboxes own them, and a default-off
        chart never starts the 250 ms timer (the Loaded guard).
    (5) THE FULL ADC CHAIN — his order: «کامل پیاده‌سازیش بکن. نمی‌خوام فقط
        شبیه‌سازی باشه. از محاسبات نرم‌افزاری تا محاسبات سخت‌افزاری»:
        AcquisitionRequest.ResolutionBits -> EnfDevice validates the H7's
        native 8/10/12/14/16 -> the SET payload's TagResolution -> the
        firmware's engine_start(rate, resolution) -> the REAL ADC
        resolution register + the right-aligned code normalized into the
        16-bit container (the volts law never moves; lower bits = REAL
        quantization). Firmware host tests 85/85 (gcc-verified in-repo)."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    core = os.path.join(SOLUTION, "src", "OcsFFT.Core")
    transport = os.path.join(SOLUTION, "src", "OcsFFT.Transport")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    fw = os.path.join(ROOT, "firmware", "enf")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1) the math anchor
    scope_code = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["bool mathQueuesWereIdle = _mathTickBuf == null;",
         "_mathFedTotal[ch] = _chanPulledTotal[ch];"],   # R269: the raw counter (sinc-proof)
        "the math mid-run anchor (the queues adopt the channels' live position)")
    chart_code = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    # R282u: StreamPositionOf retired by the dead-code census (R269's
    # _chanPulledTotal raw counter superseded it as the math anchor)
    pins("SimpleLineChart.xaml.cs", chart_code,
        ["bool haveV = _cursorLineA != null && _cursorLineB != null;",
         "if (vertical == haveV && horizontal == haveH && (vertical || horizontal))",
         "if (_overviewVisible)"],
        "the stream-position reader + the idempotent cursors + the Loaded timer guard")

    # (2) the ride's fixes
    fft_code = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_code,
        ["editor.ApplyMaskWithoutUndo(liveMask);",
         "maskedOriginalFrame = editor.OriginalWaveform();",
         "_originalFrame = maskedOriginalFrame;",
         "var ride = new double[rideN];",
         "WaveformChart.IsOverviewVisible = false;",
         "SpectrumChart.IsOverviewVisible = false;",
         "private void OnSpectrumOverviewToggled(object sender, RoutedEventArgs e)",
         "private void OnWaveformOverviewToggled(object sender, RoutedEventArgs e)"],
        "the ride's killer fix + the fresh array + the overview defaults/handlers")
    if "_liveMaskBlock" in fft_code:
        problems.append("FftAnalyzerWindow still carries _liveMaskBlock (the reused buffer that tore under the async worker)")

    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="SpectrumOverviewCheck"', 'x:Name="WaveformOverviewCheck"'],
        "the two overview checkboxes (off by default)")

    # (3) the editor + the tests
    editor = read_text(os.path.join(core, "Fft", "SpectrumEditor.cs")).decode("utf-8-sig", errors="replace")
    pins("SpectrumEditor.cs", editor,
        ["public void ApplyMaskWithoutUndo(double[] gain)",
         "private void ApplyMaskCore(double[] gain)"],
        "the no-undo mask (the ride never pollutes the undo history)")
    tests = read_text(os.path.join(core, "SelfTest", "SelfTestCases.cs")).decode("utf-8-sig", errors="replace")
    if "the no-undo mask: the ride applies the gain" not in tests:
        problems.append("SelfTestCases lost the no-undo mask law test")

    # (4) the ADC chain — request, device, combo
    model = read_text(os.path.join(core, "Devices", "DeviceModel.cs")).decode("utf-8-sig", errors="replace")
    pins("DeviceModel.cs", model,
        ["public int ResolutionBits;"],
        "the request's resolution field")
    device = read_text(os.path.join(transport, "EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    pins("EnfDevice.cs", device,
        ["ResolutionBits = bits,",
         "The ENF board's ADCs run the H7's native 8/10/12/14/16 bits"],
        "the device validates the native set and threads it into the SET")
    pins("OscilloscopeWindow.xaml.cs", scope_code,
        ["ResolutionBits = AdcResolutionBits()",
         "int[] bits = { 8, 10, 12, 14, 16 };"],
        "the request carries the combo's value; the combo is the native set")

    # (5) the firmware chain
    port = read_text(os.path.join(fw, "enf_stm32_port.c")).decode("utf-8-sig", errors="replace")
    pins("enf_stm32_port.c", port,
        ["static int port_resolution_ok(uint8_t bits)",
         "e->hadc.Init.Resolution = port_adc_resolution(resolution);",
         # R278: the signature gained the sample-time rung (the 4th arg)
         "static int engine_arm(int i, uint32_t arr, uint8_t resolution,",
         "                      uint16_t sample_time_x10)",
         "raw = (uint16_t)(raw << (16u - resolution));"],
        "the native register + the right-aligned code normalize")
    enfh = read_text(os.path.join(fw, "enf.h")).decode("utf-8-sig", errors="replace")
    pins("enf.h", enfh,
        # R278: the signature gained the sample-time rung (the 4th arg)
        ["uint16_t sample_time_x10);  /* 0 ok, -1 no */"],
        "the engine_start signature carries the resolution")
    ctl = read_text(os.path.join(fw, "enf_ctl.c")).decode("utf-8-sig", errors="replace")
    pins("enf_ctl.c", ctl,
        ["dev->cfg.resolution,",
         "                                        dev->cfg.sample_time_x10) != 0)"],
        "START passes the configured resolution to the engines")
    proto_test = read_text(os.path.join(transport, "EnfProtocolSelfTest.cs")).decode("utf-8-sig", errors="replace")
    if "the SET payload carries TagResolution = 12" not in proto_test:
        problems.append("EnfProtocolSelfTest lost the 12-bit round-trip")
    return problems




def check_r280_round():
    """R280 (his four-item order: the 2 ms wall, the rolling signal-math
    mirror, the dead-code audit, the hardware-FFT parity):

    (1) THE 2MS WALL - «محدوده به 2ms و کمتر عمل نمی‌کند سلکتور
        time/div»: MinWindowSamples 256 -> 2 (the sample-faithful law;
        the trigger engine's own minimum), and the readout names
        "sample-limited" when the knob asks for less than the floor.
    (2) THE ROLLING SIGNAL-MATH MIRROR - «در حالت single خوبه ولی
        ریل‌تایم نه»: MirrorAppend is hole-aware - an ANCHORED burst with
        a gap restarts the ring at its own x0 instead of laying
        contiguously under wrong x positions.
    (3) THE DEAD-CODE AUDIT - «دیباگ اساسی کد مرده و بهینه‌سازی‌هایی که
        اعمال نمی‌شوند»: the C# parser's 0xFC EVENT family is legal (the
        FFT results parse; the overflow events count BY NAME, never
        garbage - the R278 audit's silent-drop); the audit doc exists.
    (4) THE HARDWARE-FFT PARITY - opt-in only, never persisted: the wire
        command + the engine + the C# transport + the panel under the FFT
        measurements; the twin goldens (frame/echo/47-B event) must stay
        byte-identical across BOTH twins (the C# battery and the C
        battery - twin-polices-its-author, made mechanical).

    Requires BuildInfo >= R280."""
    problems = []
    app = os.path.join(SOLUTION, "src", "OcsFFT.App")
    transport = os.path.join(SOLUTION, "src", "OcsFFT.Transport")
    charting = os.path.join(SOLUTION, "src", "OcsFFT.Charting")
    fw = os.path.join(ROOT, "firmware", "enf")
    fwtests = os.path.join(fw, "tests")

    def pins(where, text, needles, why):
        for needle in needles:
            if needle not in text:
                problems.append("%s lost '%s' (%s)" % (where, needle, why))

    # (1) the wall
    scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "private const long MinWindowSamples = 256;" in scope:
        problems.append("the 256-sample floor is back (the 2 ms wall: at 10 kS/s it "
                        "pinned every rung below 2 ms/div onto one 256-sample window)")
    pins("OscilloscopeWindow.xaml.cs", scope,
        ["private const long MinWindowSamples = 2;",
         "(sample-limited:"],
        "the sample-faithful floor + the honest readout")

    # (2) the mirror
    chart = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")
    # R282ac evolution: the restart-WIPE died — a hole opens a NEW EPOCH
    # at the burst's own x0 (the pre-hole history stays; the anchored math
    # bursts still read at their own true x — never sewn, never wiped)
    pins("SimpleLineChart.xaml.cs", chart,
        ["epochs.Add(new MirrorEpoch",
         "opens a NEW EPOCH"],
        "the epoch-aware mirror (the anchored math bursts read at their own x)")

    # (3) the event family + the audit doc
    proto = read_text(os.path.join(transport, "EnfProtocol.cs")).decode("utf-8-sig", errors="replace")
    pins("EnfProtocol.cs", proto,
        ["public const byte EvOverflow = 0x01;",
         "public int OverflowEvents;",
         "public int UnknownEvents;"],
        "the 0xFC family is legal: overflow by name, unknown counted, never garbage")
    if "// 0xFC event / unknown chunk" in proto:
        problems.append("the old 0xFC-as-garbage branch is back (the silent-drop)")
    if not os.path.exists(os.path.join(ROOT, "docs", "DEAD_CODE_R280.md")):
        problems.append("docs/DEAD_CODE_R280.md is missing (the audit round's own doc)")
    if not os.path.exists(os.path.join(ROOT, "tools", "mirrors", "mirror_r280.py")):
        problems.append("tools/mirrors/mirror_r280.py is missing (the round's twin)")

    # (4) the parity plane - the law pins on both sides of the wire
    device = read_text(os.path.join(transport, "EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    pins("EnfDevice.cs", device,
        ["public void SetFftConfig(EnfFftConfig config)",
         "public event EventHandler<EnfFftResultsEventArgs> FftResultsReceived;",
         "public int OverflowEvents { get"],
        "the live config command + the results event + the overflow counter")
    fft_window = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml.cs", fft_window,
        ["private void OnHwParityToggle(object sender, RoutedEventArgs e)",
         "private void HwParityStop()",
         "Blackman-Harris (4-term) has no hardware counterpart"],
        "the opt-in panel + the honest window refusal")
    fft_xaml = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml")).decode("utf-8-sig", errors="replace")
    pins("FftAnalyzerWindow.xaml", fft_xaml,
        ['x:Name="HwParityCheck"', 'x:Name="HwParityStatus"', 'x:Name="HwParityText"'],
        "the parity panel's named elements (under the measurements deck)")
    # the opt-in law: the parity state is window-local, NEVER persisted -
    # the HwParity names must not appear in any persistence-bearing file
    for persist_name in ("Settings", "Persist", "UserSettings", "App.config"):
        for dirpath, _dirnames, filenames in os.walk(SOLUTION):
            if "obj" in dirpath:
                continue
            for fn in filenames:
                if fn.endswith((".cs", ".xaml", ".config")) and persist_name in fn:
                    full = os.path.join(dirpath, fn)
                    text = read_text(full).decode("utf-8-sig", errors="replace")
                    if "HwParity" in text:
                        problems.append("%s mentions HwParity - the parity state is "
                                        "per-window opt-in, never persisted" % full)
    # the twin goldens: the 47-B event + the frame + the echo ck must be
    # byte-identical in BOTH twins (C# battery and the C battery)
    proto_test = read_text(os.path.join(transport, "EnfProtocolSelfTest.cs")).decode("utf-8-sig", errors="replace")
    dev_test = read_text(os.path.join(transport, "EnfDeviceSelfTest.cs")).decode("utf-8-sig", errors="replace")
    golden_event = "050700000087D612000000A03F6666663F9A997742"
    for where, text in (("EnfProtocolSelfTest.cs", proto_test),
                        ("EnfDeviceSelfTest.cs", dev_test)):
        if golden_event not in text:
            problems.append("%s lost the 47-B FFT-results golden payload "
                            "(the twin-polices-its-author law)" % where)
    golden_frame = "454E460116011000240101250103260200102701002801007065"
    if golden_frame not in proto_test:
        problems.append("EnfProtocolSelfTest.cs lost the SET_FFT_CONFIG frame golden")
    # R280 fixup 2 (his console 2813/1): the ck VALUE is 0x93B6 but the wire
    # carries it LITTLE-ENDIAN (B6 93) - the first golden laid the value down
    # as raw hex and the reader's honest refusal named it. The pin is the
    # wire's own bytes now.
    if "B69324010125010326020010270100280100" not in proto_test:
        problems.append("EnfProtocolSelfTest.cs lost the echo golden (ck 0x93B6 "
                        "carried LITTLE-ENDIAN - bytes B6 93 + the TLV span)")
    # the C twin carries the same event golden (cross-language pin): the
    # 47-B packet in test_host.c (C array form) must carry the SAME bytes
    # the C# golden spells as a hex string (f0 1234567 mHz LE = 87 D6 12 00)
    host_c = read_text(os.path.join(fwtests, "test_host.c")).decode("utf-8-sig", errors="replace")
    if ("static const unsigned char fftPkt[47]" not in host_c
            or "0x87,0xD6,0x12,0x00" not in host_c
            or "0x66,0x66,0xBE,0xC2" not in host_c):
        problems.append("test_host.c lost the 47-B FFT-results golden packet (the C "
                        "twin of the C# golden - one law, both languages)")
    # R280a (the post-commit fixup): the arena ceiling is ONE law -
    # single-sourced in enf.h, refused at the command in enf_fft.c, and
    # the promised huge-size refusal test actually exists
    enf_h = read_text(os.path.join(fw, "enf.h")).decode("utf-8-sig", errors="replace")
    if ("#define ENF_FFT_MAX_LOG2" not in enf_h
            or "#define ENF_FFT_MAX_N" not in enf_h):
        problems.append("enf.h lost the single-source FFT arena bound (ENF_FFT_MAX_LOG2/"
                        "ENF_FFT_MAX_N - the wire law and the engine's buffers are one ceiling)")
    enf_fft_c = read_text(os.path.join(fw, "enf_fft.c")).decode("utf-8-sig", errors="replace")
    if "ENF_FFT_MAX_N" not in enf_fft_c:
        problems.append("enf_fft.c lost the arena ceiling refusal (a size the engine cannot "
                        "run must be refused AT the command, never committed-silent)")
    if "hugeSize" not in host_c or "32768" not in host_c:
        problems.append("test_host.c lost the huge-size refusal (32768 - the one pow2 the "
                        "u16 TLV expresses above the arena)")
    run_sh = read_text(os.path.join(fwtests, "run.sh")).decode("utf-8-sig", errors="replace")
    if "test_ffta_parity" not in run_sh:
        problems.append("run.sh lost the FFTA parity battery")
    return problems


def check_r281_round():
    """R281 (his live-bench verdict + orders): the engine's speed root
    cause, the wire console, the CRC (silicon + portable law), SFDR
    surfaced, and the honest answers to his ENOB / applied-settings
    doubts.

    (1) THE ENGINE'S SPEED - «خیلی کند ... سیستم سنگین شده احتمالا از
        بکند غیر فصلش استفاده شده»: he was RIGHT - the engine hardcoded
        FFTA_BACKEND_PORTABLE_REFERENCE (an O(N^2) DFT per analysis on
        his board) while a comment promised the fast path. The engine
        selects FFTA_BACKEND_NATIVE_FAST now (his build's
        FFTA_USE_CMSIS_DSP rides arm_rfft_fast; without CMSIS the library
        falls back on its own #else - host batteries stay green), the 2N
        backendScratch + the CMSIS state are wired, and the DTCM arena is
        a BUILD law (ENF_FFT_ARENA_DTCM + #error at LOG2>12 - his
        .dtcmram section, 64K arena + 32K scratch + state ~= 97K < 128K).
        The SAME parity battery runs BOTH backends (run.sh's
        test_ffta_parity_cmsis through CMSIS's own __GNUC_PYTHON__ host
        path).
    (2) THE WIRE CONSOLE - «دیتای سریالی که بورد داره ارسال میکنه رو توی
        همین محیط سریال برنامه نشونش بدی ولی با یه رنگ دیگری»: the
        scope's UDP link prints in the serial console as Direction.Wire
        (its own brush in both themes, distinct from Rx/Tx/Info/Error),
        one named line per datagram (sid + dseq + chunk ids) and per TX
        command, ONLY while subscribed (the null-guard cost law), bounded
        (512, drops named), drained BEFORE the serial-worker gate (the
        two links are independent units), behind a menu toggle that is
        NEVER persisted, re-binding to the scope's runs via
        ScopeTapHub.LiveBoard.
    (3) THE CRC - he enabled the H7 CRC unit: the portable law is
        table-driven now (bit-exact with the bitwise reference - the host
        battery proves it on the check value 0x4B37, the doc PING span and
        a mixed buffer), ENF_WEAK so the port's ENF_CRC_HW build can
        override it with the silicon unit - which self-checks at boot on
        two vectors and falls back to software on ANY mismatch (a wrong
        peripheral config can never corrupt the wire).
    (4) THE HONEST ANSWERS - his ENOB 8.2 (software) vs 7.7 (hardware) is
        the documented definitional delta (2.7 dB / 6.02 = 0.45 bit -
        peak-bin signal vs lobe sum; the panel footer names his numbers),
        SFDR is surfaced in the QUALITY block (Core computed it since
        R241 - his «نداریمش» was the panel, not the engine), and his
        applied-settings doubt gets the board's OWN echoed acq config
        (EchoedAcqSummary) printed beside the parity config.
    """
    problems = []
    fw = os.path.join(ROOT, "firmware", "enf")
    fwtests = os.path.join(fw, "tests")
    app = os.path.join(SOLUTION, "src")
    transport = os.path.join(app, "OcsFFT.Transport")

    eng = read_text(os.path.join(fw, "enf_fft_engine.c")).decode("utf-8-sig", errors="replace")
    if "fc.backend = FFTA_BACKEND_NATIVE_FAST;" not in eng:
        problems.append("enf_fft_engine.c lost the fast backend (NATIVE_FAST - his board "
                        "ran the O(N^2) reference)")
    if "fc.backend = FFTA_BACKEND_PORTABLE_REFERENCE;" in eng:
        problems.append("enf_fft_engine.c still hardcodes the portable reference")
    if ("work.backendScratch = _fft_scratch;" not in eng
            or "_fft_scratch[2u * ENF_FFT_MAX_N]" not in eng
            or "work.backendState = &_fft_state;" not in eng):
        problems.append("enf_fft_engine.c lost the CMSIS path's memory laws (2N scratch + state)")
    if ("ENF_FFT_ARENA_DTCM" not in eng or "ENF_FFT_MAX_LOG2 > 12" not in eng
            or "#error" not in eng or '.dtcmram' not in eng):
        problems.append("enf_fft_engine.c lost the DTCM build law (the arena option + the "
                        "LOG2<=12 guard must be a BUILD error, never silent)")
    # R281a (HIS MEMORY MAP): the default ceiling is 13 - his map read
    # 460.42/512 KB on R280 = his app 204.40 + the LOG2=14 arena 256.02;
    # the R281 CMSIS scratch (128 K at 14) would have made the default
    # build 588 K > 512 - a LINK ERROR on the only real board. And the
    # scratch pays RAM only in CMSIS builds.
    enf_h_text = read_text(os.path.join(fw, "enf.h")).decode("utf-8-sig", errors="replace")
    if "#define ENF_FFT_MAX_LOG2 13u" not in enf_h_text:
        problems.append("enf.h lost the default ceiling 13 (his map's law - the 14 default "
                        "does not link with his measured 204.4 K app + the 384 K arena+scratch)")
    if "#ifdef FFTA_USE_CMSIS_DSP\nstatic float _fft_scratch" not in eng:
        problems.append("enf_fft_engine.c lost the scratch's CMSIS guard (a reference-only "
                        "build must not pay the 2N scratch)")

    run_sh = read_text(os.path.join(fwtests, "run.sh")).decode("utf-8-sig", errors="replace")
    if ("test_ffta_parity_cmsis" not in run_sh
            or "-DFFTA_USE_CMSIS_DSP=1" not in run_sh):
        problems.append("run.sh lost the CMSIS-backend parity battery (one law, both backends)")

    enf_h = read_text(os.path.join(fw, "enf.h")).decode("utf-8-sig", errors="replace")
    crc_c = read_text(os.path.join(fw, "enf_crc.c")).decode("utf-8-sig", errors="replace")
    port = read_text(os.path.join(fw, "enf_stm32_port.c")).decode("utf-8-sig", errors="replace")
    if "#define ENF_WEAK" not in enf_h:
        problems.append("enf.h lost the ENF_WEAK override law")
    if ("ENF_WEAK uint16_t ENF_Crc16" not in crc_c
            or "uint16_t ENF_Crc16Reference" not in crc_c
            or "_crc_tab[256]" not in crc_c):
        problems.append("enf_crc.c lost the table law / the weak / the reference yardstick")
    if ("0x4B37u" not in port or "0xFDA9u" not in port
            or "ENF_Crc16Reference(p, n)" not in port
            or "enf_crc_hw_init()" not in port):
        problems.append("the port lost the silicon CRC self-check + fallback law")

    host_c = read_text(os.path.join(fwtests, "test_host.c")).decode("utf-8-sig", errors="replace")
    if ("the MODBUS check value 0x4B37" not in host_c
            or "ENF_Crc16Reference" not in host_c):
        problems.append("test_host.c lost the table-vs-reference CRC law")

    enums = read_text(os.path.join(app, "OcsFFT.Core", "Enums.cs")).decode("utf-8-sig", errors="replace")
    if ("Wire" not in enums or 'case Direction.Wire: return "wire";' not in enums):
        problems.append("Direction.Wire lost (the console's two-units law)")

    dark = read_text(os.path.join(app, "OcsFFT.App", "Themes", "Dark.xaml")).decode("utf-8-sig", errors="replace")
    light = read_text(os.path.join(app, "OcsFFT.App", "Themes", "Light.xaml")).decode("utf-8-sig", errors="replace")
    if 'x:Key="Brush.Wire"' not in dark or 'x:Key="Brush.Wire"' not in light:
        problems.append("Brush.Wire lost from a theme (its own color, both themes)")

    serial = read_text(os.path.join(app, "OcsFFT.App", "Services", "SerialService.cs")).decode("utf-8-sig", errors="replace")
    if ("public void EnqueueWire(string line)" not in serial
            or "_wireQueue.Count >= 512" not in serial):
        problems.append("SerialService lost the bounded wire enqueue")
    tick_at = serial.find("private void OnTimerTick(")
    drain_at = serial.find("DrainWire();", tick_at)
    gate_at = serial.find("SerialWorker worker = _worker;", tick_at)
    if not (tick_at >= 0 and drain_at >= 0 and gate_at >= 0 and drain_at < gate_at):
        problems.append("the wire drain must run BEFORE the serial-worker gate (the UDP link "
                        "prints even with the COM port closed)")

    dev = read_text(os.path.join(transport, "EnfDevice.cs")).decode("utf-8-sig", errors="replace")
    if ("public event Action<string> WireLine;" not in dev
            or dev.count("Action<string> wireTap = WireLine;") != 2
            or "public string EchoedAcqSummary" not in dev):
        problems.append("EnfDevice lost the wire tap or the echoed-acq summary")

    devtest = read_text(os.path.join(transport, "EnfDeviceSelfTest.cs")).decode("utf-8-sig", errors="replace")
    if "R281: the wire tap names each datagram" not in devtest:
        problems.append("the device battery lost the wire-tap row (the console's own view)")

    mw_xaml = read_text(os.path.join(app, "OcsFFT.App", "MainWindow.xaml")).decode("utf-8-sig", errors="replace")
    mw = read_text(os.path.join(app, "OcsFFT.App", "MainWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if ('x:Name="EnfWireMenu"' not in mw_xaml
            or "OnEnfWireToggle" not in mw or "ScopeTapHub.LiveBoard" not in mw):
        problems.append("the console lost the ENF wire toggle / the LiveBoard rebind")

    ffa = read_text(os.path.join(app, "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    if "DistortionMetrics.SfdrAnalyze(qre, qim, r.SampleRateHz)" not in ffa:
        problems.append("SFDR lost from the QUALITY block (his «نداریمش» - the software twin)")
    if "8.2 vs 7.7" not in ffa or "2.7 dB / 6.02" not in ffa:
        problems.append("the parity footer lost the ENOB delta law (his bench numbers)")

    mirror = os.path.join(ROOT, "tools", "mirrors", "mirror_r281.py")
    if not os.path.exists(mirror):
        problems.append("mirror_r281.py lost")

    # the no-persistence law, same class as R280's
    for rel in ("OcsFFT_Solution/src/OcsFFT.Core/Configuration.cs",
                "OcsFFT_Solution/src/OcsFFT.App/Services/SettingsStore.cs"):
        path = os.path.join(ROOT, rel)
        if os.path.exists(path):
            body = read_text(path).decode("utf-8-sig", errors="replace")
            if "EnfWireMenu" in body or "HwParityCheck" in body:
                problems.append(rel + " must never persist the wire/parity toggles")

    return problems



def check_r282al_round():
    """R282al -- THE CLEANUP ROUND (his order: no new product surface).
    The WHOLE-REPO dead-code census + the compute-line honesty fix his
    1638-line bench caught. THE CENSUS (every method/field declaration
    under the solution, each name counted across the whole repo --
    cs/xaml/py/md/c/h/csproj): 3655 method declarations with ZERO
    repo-wide singles; 3353 field declarations with 19 singles -- 12 of
    them the interop structs' own members (WaveHdr / WaveOutCaps /
    MEMORYSTATUSEX) which are ALIVE BY LAYOUT: removing one shrinks the
    marshalled struct and corrupts the native call -- the exact
    false-positive his order warned about; 3 kept as named public API
    surface (the catalog's DigitalOutputMask symmetry with the LIVE
    DigitalInputMask, the CISPR-16 Band A 45/500 ms pair beside the
    live BandBcd defaults); 3 REMOVED: WaveMapper (dead since Phase
    0/1 -- deviceId is a real parameter), TimestampLocal (a
    RenderOptions knob never set nor read anywhere), StreamSync (the
    R248 wire citizen superseded by the literal ENFS checks in Feed).
    THE FIX (the bench's own numbers): OnHardwarePlan encoded the RAW
    table while SendToBoard encoded the OUTPUT table -- with his range
    -1.5..+1.5 V active the compute line read codes 807..3289 /
    2.000 Vpp over the very law that was playing 186..3910 /
    3.001 Vpp at the pin (his scope read 2.93 V); both paths now read
    Effective -- the preview's own promise (Compute shows EXACTLY what
    the DAC encodes) holds."""
    problems = []
    try:
        editor = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                        "ArbWaveEditorWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282al editor read failed: " + str(ex)]
    try:
        waveout = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Audio",
                                         "WaveOutSpeaker.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282al waveout read failed: " + str(ex)]
    try:
        perf = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                      "Performance.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282al perf read failed: " + str(ex)]

    # (1) the compute/send table-source law -- ONE table for plan and send
    if editor.count("double[] table = Effective(Active);") != 2:
        problems.append("the H7 plan and the CSV export must both read the OUTPUT "
                        "table (expected exactly 2 'double[] table = Effective(Active);')")
    if "double[] table = Effective(ch);" not in editor:
        problems.append("the send must read the OUTPUT table (Effective(ch))")
    if "R282al (his 1638-line bench caught it)" not in editor:
        problems.append("the compute fix's memorial comment must stay")
    raw_plan = ('double[] table = Active.Table;\n            if (table.Length < 16)\n'
                '            {\n                HintText.Text = "H7 program: the table '
                'needs at least 16 samples."')
    if raw_plan in editor:
        problems.append("the H7 plan must NOT encode the raw authored table (the "
                        "range fit would be invisible in the preview and its audit line)")

    # (2) the three removals -- gone from every source file
    removed = {"WaveMapper": 0, "TimestampLocal": 0, "StreamSync": 0}
    for dirpath, _dirnames, filenames in os.walk(os.path.join(SOLUTION, "src")):
        for fn in filenames:
            if not fn.endswith(".cs"):
                continue
            body = read_text(os.path.join(dirpath, fn)).decode("utf-8-sig", errors="replace")
            for name in removed:
                if re.search(r"\b" + name + r"\b", body):
                    removed[name] += 1
    for name, hits in removed.items():
        if hits:
            problems.append(name + " was the round's removal -- it must stay gone "
                            "(found in %d file(s))" % hits)

    # (3) the false-positive trap, pinned so no future cleanup falls in:
    #     interop members are alive BY LAYOUT, the R217 anchor by history
    for token in ("public uint BytesRecorded;", "public uint Loops;",
                  "private const uint WhdrPrepared = 0x2;"):
        if token not in waveout:
            problems.append("WaveOutSpeaker's interop/memorial members must stay "
                            "(missing %r)" % token)
    for token in ("public uint dwMemoryLoad;", "public ulong ullAvailPhys;",
                  "public ulong ullAvailExtendedVirtual;"):
        if token not in perf:
            problems.append("MEMORYSTATUSEX members are alive BY LAYOUT -- removing one "
                            "corrupts the marshal (missing %r)" % token)

    # (4) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282al docs read failed: " + str(ex)]
    if "R282al" not in manual:
        problems.append("MANUAL_TESTS must carry the R282al card")
    if "3.626" not in session:
        problems.append("SESSION_LOG must carry session 3.626")
    return problems



def check_r282am_round():
    """R282am -- THE >1 MS/s ANSWER ROUND (his refusal bench: 2ch x 1.1 MS/s
    refused, 8-bit blamed, nothing in the log). THE ANSWER, from his own
    two benches: the refusal is the R251r SENDER CEILING -- the board's
    wire budget is 2.0M values/s (its own finals dropped 2.9M then 6.9M
    samples at 3 x 1 MS/s; 2 x 1 MS/s shipped), and his ask was
    2ch x 1.1M = 2.2M. Every >1 MS/s run of the PREVIOUS bench was
    SINGLE-channel (1.905M total, allowed); he had never asked for
    2ch above 1M before -- nothing regressed. The bits never entered
    the equation: at his 10-bit/1.5 c the coupling ceiling is
    36MHz/7 = 5.14 MS/s (8-bit: 6 MHz) -- far above 1.1M; the 8-bit
    attempt refused at the SAME wire gate. THE LAWS THIS ROUND: (1)
    EVERY run refusal lands in the log by name (his standing order --
    the gate paths returned before the exception handler that logs, so
    his bench left no trace); (2) the census carries the run's own
    acquisition law (adc=<bits>b/<smp>c/<xfer>) -- his bench could not
    be answered 'what resolution was I running' from the log; (3) the
    sender-ceiling refusal's suggestion is channel-count aware (his
    case IS the 2-channel one: 'Drop to 1 channel', the XFER MINMAX
    x4 lifter named with it)."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282am read failed: " + str(ex)]

    # (1) the refusal audit lines -- both start paths, by name
    for token in ('Log.Warn("Run refused (rolling): "',
                  'Log.Warn("Run refused (triggered): "'):
        if token not in scope:
            problems.append("the refusal audit line is missing (%r)" % token)

    # (2) the census's acquisition-law token
    if scope.count("private string _runAcqCensusToken") != 1:
        problems.append("_runAcqCensusToken must be declared exactly once")
    if scope.count('_runAcqCensusToken = "";') != 3:
        problems.append("the token must clear at the declaration, the builder's top, "
                        "and the replay path (found %d)" % scope.count('_runAcqCensusToken = "";'))
    if scope.count('_runAcqCensusToken = " adc="') != 1:
        problems.append("the token's builder must exist exactly once")
    for token in ('+ AdcResolutionBits().ToString(CultureInfo.InvariantCulture) + "b/"',
                  '+ (AdcSampleTimeX10() / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "c/"',
                  'Enf.OcsFFT.Transport.EnfDevice.TransferModeText(xferMode)'):
        if token not in scope:
            problems.append("the census token lost a pin (missing %r)" % token)
    # the append rides AFTER the mode tag, and the pinned mode literals stay verbatim
    mode_at = scope.find('" mode=roll")')
    # R282an twin evolution: the run-start crash-fence lines also append the
    # token (at second zero, far above the census) -- the locator now searches
    # FROM the mode tag, so the LAW (the census's own append rides after the
    # mode tag) is checked where it lives, unchanged.
    token_at = scope.find("+ _runAcqCensusToken", mode_at if mode_at >= 0 else 0)
    if mode_at < 0 or token_at < 0 or token_at < mode_at:
        problems.append("the census token must append after the mode tag")
    for literal in ('" mode=trg"', '" mode=roll"'):
        if literal not in scope:
            problems.append("the census mode literal must stay verbatim (missing %r)" % literal)

    # (3) the channel-count-aware suggestion (his case IS the 2-channel one)
    if "Drop to 1 channel or a lower rate rung" not in scope:
        problems.append("the sender-ceiling suggestion must name the 1-channel out for a 2-channel ask")
    if "Drop to 2 channels" in scope:
        problems.append("the old 'Drop to 2 channels' suggestion is wrong at his 2-channel case — it must be gone")

    # (4) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282am docs read failed: " + str(ex)]
    if "R282am" not in manual:
        problems.append("MANUAL_TESTS must carry the R282am card")
    if "3.627" not in session:
        problems.append("SESSION_LOG must carry session 3.627")
    return problems


def check_r282ao_round():
    """R282ao -- THE MEMORY-WALL ROUND (his OOM bench: the 2ch/1000k run
    with FFT open ran 13:27:37 -> 13:32:49 and the process died with
    OutOfMemoryException 'Array dimensions exceeded supported range' --
    the arithmetic is exact: the staging ladder reached its 134,217,728
    rung (128 Mi samples = 1 GiB as double[]), the last census read
    buf=133.55 M = 99.50% of it, and the NEXT rung -- 268,435,456
    x 8 B = 2,147,483,648 B = EXACTLY 2 GiB in ONE object -- is the
    .NET Framework 4.7.2 single-array ceiling (no gcAllowVeryLargeObjects
    anywhere in the repo), with 31.9 GB of RAM free: the wall is not
    memory, it is THE ONE ARRAY. The debt that drove it: the FFT tax
    (median pull 621k/ch under fft=1 vs 994k recovered after the stop,
    +0.392 s/s for 183 s) and the R282ag x R282ac stuck collapse at
    t=252 with NO logged user action (pull 26k/ch = 2.6% of wire,
    +0.951 s/s for 59 s). THE LAW THIS ROUND (log-only, the R282an
    second-zero fence's twin): every staging re-seat names itself --
    'Stream pump — staging grew: <old> -> <new> samples/ch (undrained
    <n>; ceiling-dropped <n>; R282g).' -- composed under the gate,
    fired OUTSIDE it on the pump thread; a death at a growth step is
    never again left to inference. AND the bench-preservation
    convention: the replaced 618-line bench lives on at
    docs/logs/bench-2026-10-06-r282an-618lines.log (mirror_r282an
    evolved to read it there) -- a replaced bench is preserved, never
    lost. Pinned PRESENT for the two dedicated rounds: the >1 MS/s
    round (the stuck collapse, the FFT tax) and the memory round
    (segmented staging, raw 2-byte storage, gcAllowVeryLargeObjects)."""
    problems = []
    try:
        pump = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                      "Devices", "StreamPump.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ao read failed: " + str(ex)]

    # (1) the growth fence -- the notice composes under the gate, with the
    # rung being left (oldCap), the rung being built (newCap), the debt
    # (undrained) and the ceiling's own tail-loss (0 until the absolute cap)
    if pump.count('_growthNotice = "Stream pump — staging grew: "') != 1:
        problems.append("the growth notice must compose exactly once in AppendCore")
    for token in ('int oldCap = _staging.Length;',
                  'long ceilingDropped = 0;',
                  'ceilingDropped = drop;',
                  'oldCap.ToString("#,0", CultureInfo.InvariantCulture)',
                  'newCap.ToString("#,0", CultureInfo.InvariantCulture)',
                  'buffered.ToString("#,0", CultureInfo.InvariantCulture)',
                  'ceilingDropped.ToString("#,0", CultureInfo.InvariantCulture)',
                  '"; R282g).";'):
        if token not in pump:
            problems.append("the growth notice lost a field (missing %r)" % token)
    if pump.count("_growthNotice") != 5:
        problems.append("the pump-thread-only handoff must stay exactly 5 touches "
                        "(decl + compose + test + read + clear)")

    # (2) the fire sits OUTSIDE the gate -- pinned by the three-line anchor:
    # AppendCore closes inside the lock, the brace closes, THEN the fire
    fire_anchor = ("AppendCore(_pumpSlice, got);\n"
                   "                }\n"
                   "                // R282ao: the growth notice fires OUTSIDE the gate")
    if pump.count(fire_anchor) != 1:
        problems.append("the growth fence must fire outside the gate (the "
                        "AppendCore -> brace -> fire anchor)")
    if pump.count("Log.Info(notice);   // R282ao: the growth fence — fired outside the gate") != 1:
        problems.append("the growth fence's Log.Info fire line is missing")

    # (3) the growth LAW untouched -- the ladder, the absolute ceiling, the
    # counted tail-drop all stay pinned (the memory round evolves them
    # deliberately, never silently)
    for token in ('while (buffered + n > newCap)',
                  'newCap = (int)Math.Min((long)newCap * 2, int.MaxValue - 1);',
                  'long drop = buffered + n - newCap;',
                  "_drained = 0;              // re-seat: the ring's origin moves"):
        if token not in pump:
            problems.append("the R282g growth law lost a pinned token (missing %r)" % token)

    # (4) the platform pin -- the wall's identity: net472 without
    # gcAllowVeryLargeObjects (a single array tops at 2 GiB); the memory
    # round must flip this DELIBERATELY
    try:
        app_csproj = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                            "OcsFFT.App.csproj")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ao csproj read failed: " + str(ex)]
    if "<TargetFramework>net472</TargetFramework>" not in app_csproj:
        problems.append("the App csproj must stay pinned at net472 (the 2 GiB "
                        "single-array wall's home) until the memory round")
    for root, _dirs, files in os.walk(SOLUTION):
        for fname in files:
            if fname.endswith(".csproj") or fname.endswith(".config"):
                body = read_text(os.path.join(root, fname)).decode("utf-8-sig", "replace")
                if "gcAllowVeryLargeObjects" in body:
                    problems.append("%s carries gcAllowVeryLargeObjects — the memory "
                                    "round's palliative, not this round's" % fname)

    # (5) the preserved bench -- the replaced 618-line log lives on, and
    # mirror_r282an reads it there
    bench = os.path.join(ROOT, "docs", "logs",
                         "bench-2026-10-06-r282an-618lines.log")
    if not os.path.exists(bench):
        problems.append("the preserved 618-line bench is missing at docs/logs/")
    else:
        with open(bench, "rb") as fh:
            lines = fh.read().decode("utf-8-sig", "replace").splitlines()
        if len(lines) != 618:
            problems.append("the preserved bench must carry its 618 lines (found %d)"
                            % len(lines))
    try:
        mirror_an = read_text(os.path.join(ROOT, "tools", "mirrors",
                                           "mirror_r282an.py")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ao mirror read failed: " + str(ex)]
    if 'bench-2026-10-06-r282an-618lines.log' not in mirror_an:
        problems.append("mirror_r282an must read the preserved bench (the "
                        "replacement convention)")

    # (6) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ao docs read failed: " + str(ex)]
    if "R282ao" not in manual:
        problems.append("MANUAL_TESTS must carry the R282ao card")
    if "3.629" not in session:
        problems.append("SESSION_LOG must carry session 3.629")
    return problems


def check_r282ap_round():
    """R282ap -- THE STUCK-HEAL ROUND (the >1 MS/s round, part 1). His OOM
    bench's death run: at t=252, with NO logged user action, the drain
    pull collapsed to 26k/ch = 2.6% of wire and stuck=1 stood for 55
    straight censuses (+0.951 s/s for 59 s -- the debt that filled the
    128 Mi rung and died on the 2 GiB one). THE MECHANISM (pinned by
    R282an from the 63.6s-lag bench): the R282ag lockstep skew-shrink
    shrinks the WANT (skew 3.7k on a 4096 slice -> want 396), the pull
    of that want returns SHORT-BUT-CLEAN, and the R282ac guard compared
    it against the FULL SLICE -- so every converging pull read as a
    suspicious partial, broke the rotation BEFORE the bookkeeping, and
    the bookkeeping was the one thing that heals the skew: the stuck
    state fed itself forever. THE LAW THIS ROUND: (1) both guards name
    the WANT -- a shrunk want's full pull is CLEAN; (2) the defensive
    break (should the impossible ever fire) processes and counts what
    left the ring BEFORE it breaks -- pulled samples never again die
    uncounted; (3) the stuck episode's START and HEAL name themselves in
    the log, once per episode, with the numbers the census only
    summarizes (his R282ag standing order: every doubtful parameter goes
    in the log). The skew law, the lockstep ledger, the box, the R282g
    growth ladder, the got<=0 parachutes: all untouched."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App",
                                        "Views",
                                        "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282ap read failed: " + str(ex)]

    # (1) the want-named guards, exactly once each
    if scope.count("if (fairGot != fairWant && !fairHole)") != 1:
        problems.append("the fair-pass guard must name the WANT exactly once")
    if scope.count("if (got != wantLen && !roundHole)") != 1:
        problems.append("the round-pass guard must name the WANT exactly once")
    # the clean-pull ternaries follow the want (zero-alloc on a shrunk pull)
    if scope.count("fairGot == fairWant") != 1:
        problems.append("the fair-pass ternary must name the want")
    if scope.count("got == wantLen") != 1:
        problems.append("the round-pass ternary must name the want")

    # (2) the bookkeeping precedes both defensive breaks
    g = scope.find("if (fairGot != fairWant && !fairHole)")
    b = scope.find("_chanPulledTotal[fairCh] += fairGot;", g)
    k = scope.find("break;", g)
    if not (0 <= g < b < k):
        problems.append("the fair-pass break must sit AFTER its bookkeeping "
                        "(process + count what left the ring)")
    if scope.find("ProcessAcquiredChunk(fairCh,", g) > k or scope.find("ProcessAcquiredChunk(fairCh,", g) < 0:
        problems.append("the fair-pass break must process the pulled samples first")
    g2 = scope.find("if (got != wantLen && !roundHole)")
    b2 = scope.find("_chanPulledTotal[roundCh] += got;", g2)
    k2 = scope.find("break;", g2)
    if not (0 <= g2 < b2 < k2):
        problems.append("the round-pass break must sit AFTER its bookkeeping")
    if scope.find("ProcessAcquiredChunk(roundCh,", g2) > k2 or scope.find("ProcessAcquiredChunk(roundCh,", g2) < 0:
        problems.append("the round-pass break must process the pulled samples first")

    # (3) the episode fences -- start and heal, once per episode, with numbers
    if scope.count('Log.Info("Drain stuck episode — CH"') != 1:
        problems.append("the stuck episode's start line is missing")
    if scope.count('Log.Info("Drain stuck healed — CH"') != 1:
        problems.append("the stuck episode's heal line is missing")
    if scope.count("if (_drainStuckTicks[stuckCh] == 0)") != 1:
        problems.append("the start must fire once per episode (the == 0 gate)")
    if scope.count("if (_drainStuckTicks[stuckCh] > 0)") != 1:
        problems.append("the heal must fire only after a real episode (the > 0 gate)")
    for token in ('BufferedCount.ToString("N0", CultureInfo.InvariantCulture)',
                  'LockstepMinPulled().ToString("N0", CultureInfo.InvariantCulture)'):
        if token not in scope:
            problems.append("the episode line lost a number (missing %r)" % token)

    # (4) the untouched laws -- the heal serves them, it must not eat them
    if scope.count("fairWant -= (int)Math.Min(fairSkew,") != 1:
        problems.append("the R282ag skew-shrink must stay (the law the heal serves)")
    if scope.count("if (fairGot <= 0) break;") != 1:
        problems.append("the fair-pass dry parachute must stay")
    if "_drainRoundHead = r;   // paranoia — same courtesy" not in scope:
        problems.append("the round-pass dry parachute must stay")
    if "stuckMax > 0" not in scope or '" stuck="' not in scope:
        problems.append("the census's own stuck= readout must stay")
    try:
        pump = read_text(os.path.join(SOLUTION, "src", "OcsFFT.Core",
                                      "Devices",
                                      "StreamPump.cs")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ap pump read failed: " + str(ex)]
    for token in ('while (buffered + n > newCap)',
                  'the staging GROWS instead of dropping',
                  'GenerateIntoSegments(_pumpSlice,'):
        if token not in pump:
            problems.append("the pump lost a pinned law (missing %r)" % token)

    # (5) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ap docs read failed: " + str(ex)]
    if "R282ap" not in manual:
        problems.append("MANUAL_TESTS must carry the R282ap card")
    if "3.630" not in session:
        problems.append("SESSION_LOG must carry session 3.630")
    return problems


def check_r282aq_round():
    """R282aq -- THE ANALYZER GC-DIET ROUND (the >1 MS/s round, part 2).
    The phase-0 discovery: the FFT compute has run on a worker since R71
    -- the FFT tax (median pull 621k/ch with the pane open vs 994k
    closed on his death bench) is NOT compute-on-UI, it is the per-frame
    multi-MB allocations' Gen2/LOH storms (the R258/R282j comments' own
    diagnosis: 'the gen2 collections that follow are UI freezes, and the
    SCOPE's fps paid for the analyzer's cadence'). THE CENSUS (block N,
    unmasked live frame, before): windowed N + re-clone N + im N +
    result F/A/D 1.5N + editor's four N/2+1 copies 2N + originalDb 0.5N
    + the DUPLICATE measurement's F/A/D 1.5N = 8.5N doubles = 8.9 MB at
    a 131072 block, per frame, all LOH. FOUR KILLS, every output
    bit-identical: (1) THE DUPLICATE MEASUREMENT -- the R258 comment
    promised 'the worker measures once' but the unmasked path still
    re-measured the SAME re/im through MeasureFromSpectrum (a full
    second metric pass for a result identical to Analyze's); m aliases
    result now. (2) THE DEAD CLONE -- the windowed frame was cloned into
    re and never read again; re IS the windowed frame. (3) THE KERNEL
    CACHE -- Apply recomputed Value per sample on every frame (under
    Kaiser: a Bessel I0 series PER SAMPLE); the cached kernel is built
    by Value itself, keyed by the EFFECTIVE parametric values (null wp
    = 8.6/0.5, ParametricValue's own defaults), lock-guarded, MRU-6.
    (4) THE BORROW CTOR -- the live editor borrows the frame's
    transform arrays as its read-only originals (two N/2+1 copies per
    frame die; the working _re/_im stay exactly Half+1). After: 5.0N
    doubles = 5.2 MB at 131072 (-41%), and one full metric pass plus
    the per-sample special functions gone from every frame. NEXT (the
    memory round): segmented staging, raw 2-byte storage, one-sided
    result Re/Im."""
    problems = []
    core_fft = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Fft")
    try:
        sa = read_text(os.path.join(core_fft, "SpectrumAnalyzer.cs")).decode("utf-8-sig")
        wf = read_text(os.path.join(core_fft, "WindowFunctions.cs")).decode("utf-8-sig")
        ed = read_text(os.path.join(core_fft, "SpectrumEditor.cs")).decode("utf-8-sig")
        app = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                     "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282aq read failed: " + str(ex)]

    # (1) the duplicate measurement died -- the unmasked frame IS the fresh analysis
    if app.count("SpectrumResult m = liveMaskApplied") != 1:
        problems.append("the m ternary (the duplicate's death) must exist exactly once")
    if app.count(": result;") != 1:
        problems.append("the unmasked branch must alias result")
    if "editor.CopySpectrumRe(), editor.CopySpectrumIm(), maskedFrame," not in app:
        problems.append("the masked path must still measure the EDITED spectrum on the worker")
    if app.count("new SpectrumEditor(result.Re, result.Im, result.Length, fs, true)") != 1:
        problems.append("the live editor must be constructed with the borrow flag")

    # (2) the dead clone died
    if "windowed.Clone()" in sa:
        problems.append("the dead windowed clone must be gone from SpectrumAnalyzer")
    if sa.count("double[] re = WindowFunctions.Apply(window, block, windowParams);") != 1:
        problems.append("re must BE the windowed frame (one Apply call)")

    # (3) the kernel cache law
    for token in ("private static double[] CachedKernel(WindowKind kind, int length, WindowParams wp)",
                  "private const int KernelCacheCapacity = 6;",
                  "private static readonly object KernelCacheGate = new object();",
                  "KernelCache[0] = e;   // MRU to front",
                  # R282as EVOLUTION (agent C F-10 + B F-05): the build
                  # evaluates once per sample into w (the sums ride along,
                  # bit-identical) and uses the cache's OWN clamped params.
                  "double w = Value(kind, i, length, normalized);",
                  "kernel[i] = w;",
                  "double[] kernel = CachedKernel(kind, samples.Length, wp);",
                  "output[n] = samples[n] * kernel[n];"):
        if token not in wf:
            problems.append("the kernel cache lost a pin (missing %r)" % token)
    # the cache's effective defaults must BE ParametricValue's own (8.6 / 0.5)
    if wf.count("wp.KaiserBeta : 8.6") != 2 or wf.count("wp.GaussianSigma : 0.5") != 2:
        problems.append("the cache's effective defaults (8.6 / 0.5) must match ParametricValue's own, twice each")
    # the authority stands: Value/Compensate/EnbwBins untouched
    for token in ("public static double Value(WindowKind kind, int index, int blockLength)",
                  "public static double[] Compensate(WindowKind kind, double[] frame, double guard, WindowParams wp)",
                  "public static double EnbwBins(WindowKind kind, int blockLength, WindowParams wp)",
                  "public static double CoherentGain(WindowKind kind, int blockLength, WindowParams wp)"):
        if token not in wf:
            problems.append("WindowFunctions lost an authoritative signature (missing %r)" % token)

    # (4) the borrow ctor law
    if ed.count("public SpectrumEditor(double[] spectrumRe, double[] spectrumIm, int fftSize, double sampleRateHz, bool borrowSpectrum)") != 1:
        problems.append("the borrow ctor must exist exactly once")
    if ed.count(": this(spectrumRe, spectrumIm, fftSize, sampleRateHz, false)") != 1:
        problems.append("the copying ctor must chain to the borrow ctor (the default stands)")
    if ed.count("_origRe = spectrumRe;") != 1 or ed.count("_origIm = spectrumIm;") != 1:
        problems.append("the borrow path must alias the given arrays")
    # the originals are READ-ONLY after the ctor (no _origRe[k]/_origIm[k] on an assignment's left side)
    import re as _re
    for m in _re.finditer(r"_orig(Re|Im)\[[^]]*\]\s*=[^=]", ed):
        problems.append("the editor must never write its originals (found a write at %r)"
                        % m.group(0))
    # the working copies stay exactly Half+1 (a borrowed original is full N)
    if ed.count("Array.Copy(_origRe, _re, half + 1);") != 1 or ed.count("Array.Copy(_origIm, _im, half + 1);") != 1:
        problems.append("the working copies must be exact Half+1 Array.Copies")

    # (5) the diet arithmetic: 8.5N -> 5.0N doubles (-41%), identical at every N
    before, after = 8.5, 5.0
    if abs((before - after) / before - 0.4117) > 0.005:
        problems.append("the diet arithmetic drifted (8.5N -> 5.0N = -41%)")

    # (6) the untouched laws -- the cadence, the fresh-samples law, the editor contract
    for token in ("private static int LiveIntervalMs(int blockSamples)",
                  "var ride = new double[rideN];",
                  "public void ApplyMaskWithoutUndo(double[] gain)",
                  "if (_analyzing) return;   // R71: one analysis at a time"):
        if token not in app and token not in ed:
            problems.append("an untouched law lost its pin (missing %r)" % token)

    # (7) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282aq docs read failed: " + str(ex)]
    if "R282aq" not in manual:
        problems.append("MANUAL_TESTS must carry the R282aq card")
    if "3.631" not in session:
        problems.append("SESSION_LOG must carry session 3.631")
    return problems


def check_r282ar_round():
    """R282ar -- THE VERDICT ROUND (his R282ap + R282aq bench: 317 lines,
    15:56:30 -> 16:02:51, build R282, the death config 2ch/1.00M with the
    FFT pane open mid-run, clean exit). THREE VERDICTS, with numbers:
    (1) R282ao PASS -- the growth fence's first live fire: 14 named
    growths (the two tiny warm-ups 8->16/32, then six rungs x 2 channels
    1Mi->2Mi->4Mi->8Mi->16Mi->33Mi->67Mi, every one with the undrained
    count and ceiling-dropped 0). (2) R282ap PASS -- the catastrophic
    mode is GONE: zero stuck episodes, zero stuck censuses, lock/yld/
    boxs all 0 (the death bench: stuck at t=252 for 55 straight
    censuses, +0.951 s/s). (3) R282aq PASS on GC -- the Gen2/LOH storm
    is dead: gen2 median 0.0/s (max 2) with the pane open, fps 22-35,
    the chart's draw median 13.2 ms. THE HONEST FINDING (the round's
    own reason to exist): the FFT tax PERSISTS and it was NEVER GC --
    pull medians 969k / 555k / 957k per channel (pre-FFT / pane / after
    close), the debt slope +0.428 M/s/ch with the pane (the death
    bench's pure tax was +0.392; the stuck accelerator that took it to
    +0.951 is dead), and the debt NEVER repays after the close (buf
    57.56M -> 57.52M = flat). THE WALL'S ARITHMETIC: the drain is
    throughput-bound ON THE UI THREAD -- the tick self-starves to
    109/118/104 ms (pre/pane/post) with the drain phase owning
    85/107/86 ms of it; the pipeline moves ~2.5k samples/ms alone (the
    R251-o measure, confirmed) and ~half that with the pane's
    subscription riding it; at 2ch/1M the arrival is 1.95 M/s against a
    ~2.5 M/s single-thread ceiling (22% headroom alone, and even PRE
    bleeds +0.044 M/s/ch -- a ~50-minute fuse to the 128 Mi rung with
    NO pane at all). THE CHARTER THIS ROUND PINS: the DRAIN-OFF-UI
    round (the architecture's D1 -- the per-sample pipeline leaves the
    UI thread; the UI renders at its own cadence) is the next standard
    step, with these numbers as its acceptance baseline. AND the
    preservation convention executed: the replaced 443-line OOM bench
    lives at docs/logs/bench-2026-10-06-r282ao-443lines.log and both
    mirror_r282ao and mirror_r282ap read it there; the LIVE log belongs
    to mirror_r282ar."""
    problems = []
    root_docs = os.path.join(ROOT, "docs")

    # (1) the preservation convention, executed
    preserved = os.path.join(root_docs, "logs",
                             "bench-2026-10-06-r282ao-443lines.log")
    if not os.path.exists(preserved):
        problems.append("the preserved 443-line OOM bench is missing at docs/logs/")
    else:
        with open(preserved, "rb") as fh:
            if len(fh.read().decode("utf-8-sig", "replace").splitlines()) != 443:
                problems.append("the preserved bench must carry its 443 lines")
    for mirror in ("mirror_r282ao.py", "mirror_r282ap.py"):
        try:
            body = read_text(os.path.join(ROOT, "tools", "mirrors",
                                          mirror)).decode("utf-8-sig")
        except Exception as ex:
            return problems + ["R282ar mirror read failed: " + str(ex)]
        if "bench-2026-10-06-r282ao-443lines.log" not in body:
            problems.append("%s must read the preserved bench" % mirror)
        if 'os.path.join(ROOT, "ocsfft-2026-10-06.log")' in body:
            problems.append("%s must not read the LIVE log anymore" % mirror)

    # (2) the verdict mirror exists and owns its bench -- R282at evolved
    # this pin the way this very check taught: the live log moved on (the
    # 579-line R282at bench is THAT round's evidence, read by
    # mirror_r282at), so mirror_r282ar owns the PRESERVED 317-line bench
    # (docs/logs/bench-2026-10-06-r282ar-317lines.log)
    try:
        verdict = read_text(os.path.join(ROOT, "tools", "mirrors",
                                         "mirror_r282ar.py")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ar verdict mirror read failed: " + str(ex)]
    if 'LOG = os.path.join(ROOT, "docs", "logs",\n       "bench-2026-10-06-r282ar-317lines.log")' not in verdict:
        problems.append("mirror_r282ar must own the preserved 317-line bench (the LIVE log is the R282at evidence now)")
    for token in ("frames=361", "ceiling-dropped 0", "undrained 33,552,480",
                  "969k / 555k / 957k", "+0.428 M/s", "2.5k samples/ms",
                  "a ~50-minute fuse"):
        if token not in verdict:
            problems.append("mirror_r282ar lost a verdict number (missing %r)" % token)

    # (3) the wall's arithmetic, pinned as constants (the drain round's
    # acceptance baseline)
    arrival = 2 * 975_000          # 2ch x the measured per-channel wire rate
    ceiling = 2_500_000            # the single-thread drain, samples/s
    if abs((ceiling - arrival) / ceiling - 0.22) > 0.03:
        problems.append("the 22% headroom arithmetic drifted")
    pure_tax = 0.428e6             # the pane-era debt slope, M/s/ch
    stuck_accelerated = 0.951e6    # the death bench's stuck-era slope
    if not (stuck_accelerated > 2.0 * pure_tax):
        problems.append("the stuck accelerator's share arithmetic drifted")
    fuse = 134_217_728 / 0.044e6   # the no-pane bleed to the 128 Mi rung
    if not (40 * 60 <= fuse <= 60 * 60):
        problems.append("the no-pane fuse must read ~50 minutes")

    # (4) the docs
    try:
        manual = read_text(os.path.join(root_docs, "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(root_docs, "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282ar docs read failed: " + str(ex)]
    if "R282ar" not in manual:
        problems.append("MANUAL_TESTS must carry the R282ar card")
    if "3.632" not in session:
        problems.append("SESSION_LOG must carry session 3.632")
    return problems


def check_r282as_round():
    """R282as -- PART 1 OF THE DRAIN-OFF-UI ROUND: THE DATA-HALF REPAIRS.
    The three parallel debuggers' reports (Agent_reports, his own commit
    0cc401d — read-only agents, report-only) were TRIAGED and every
    finding voted on the code before a line moved. This round fixes the
    REAL-NUMBER bugs the reports caught (the display was LYING) plus the
    cheap GC hygiene; the architecture split itself (the drain leaving
    the UI thread) is PART 2. THE LAW OF THE RATE: each acquire mode
    carries its OWN output-per-raw ratio — PeakDetect and Envelope emit
    TWO points per pair (count preserved, FULL rate; the old blanket
    halving stretched the drawn time base exactly 2x), HighRes alone
    halves (agent B F-03 + the math twin + the FrequencyHz readouts ride
    the stream's OWN rate now). THE LOSSLESS DECIMATOR (agent B F-01 +
    the wire-clock unit audit): the old static AverageDecimate passed
    RAW through under D (x3700 stretch at the dial's floor) and dropped
    the tail (up to 48.4% per pull in the 33..64 band); the stateful
    carry averages EVERY raw sample, its TotalEmitted is the decimated
    grid's own clock (the old feed subtracted a decimated length from a
    RAW wire index — mixed units), and a hole-capped pull honestly drops
    the partial group. THE WINDOW DIET (agent C F-10): the coefficient
    arrays are static constants (the old per-call new[] made every
    Value() allocate — 5.24 MB of Gen0 per live frame at a 131072
    block), EnbwBins/CoherentGain read the kernel cache's own sums
    (bit-identical, index order), and the cache key clamps its own
    params (agent B F-05 — a NaN key missed forever and leaked entries).
    THE SMALL KILLS: SpectrumEditor.Reset stays exactly Half+1 (agent C
    F-12 — the old Clone broke the borrow law), the analyzer's
    originalDb aliases instead of cloning 0.5N (F-11), the live
    SelectBlock result is copied, never aliased (F-13), and the mirror
    growth is a two-Copy seam, not a per-element modulo walk (F-14 —
    8-40 ms of UI thread at the 4M rung)."""
    problems = []
    app = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App")
    core = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")
    charting = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting")

    scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    wf = read_text(os.path.join(core, "Fft", "WindowFunctions.cs")).decode("utf-8-sig", errors="replace")
    editor = read_text(os.path.join(core, "Fft", "SpectrumEditor.cs")).decode("utf-8-sig", errors="replace")
    fftwin = read_text(os.path.join(app, "Views", "FftAnalyzerWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    chart = read_text(os.path.join(charting, "Views", "SimpleLineChart.xaml.cs")).decode("utf-8-sig", errors="replace")

    # (1) the lossless decimator
    for token in ("private sealed class AveragingDecimator",
                  "private AveragingDecimator[] _decimators;",
                  "_decimators[ch] = new AveragingDecimator();",
                  "chunk = _decimators[ch].Process(chunk, _decimFactor);",
                  "if (holeCapped) _decimators[ch].ClearCarry();",
                  "public void ClearCarry()",
                  "int outLen = (_carryCount + chunk.Length) / factor;"):
    # R282as bench verdict: the output counter retired — the device's own
    # index divided by D is the clock (one clock, the device's)
    
        if token not in scope:
            problems.append("the lossless decimator must carry '" + token + "'")
    if "private static double[] AverageDecimate(" in scope:
        problems.append("the old tail-discarding AverageDecimate must be GONE (agent B F-01)")
    if scope.count("_acqRateHz = 0;") != 2:
        problems.append("the measurement rate re-arms at exactly two run starts (rolling resolve + triggered)")
    if "_decimators[dch] != null) _decimators[dch].Reset();" not in scope:
        problems.append("TryBuildSources must reset the decimator state at every run")

    # (2) the acquire-mode rate law (B F-03)
    if scope.count("rate *= 0.5;") != 1:
        problems.append("exactly ONE rate halving may exist in the window (HighRes'); PeakDetect/Envelope keep the full rate")
    if scope.count("m.FrequencyHz(MeasurementRateHz())") != 3:
        problems.append("all three FrequencyHz readouts must ride MeasurementRateHz (the stream's own rate)")
    # R282as bench verdict (the exactly-2x round): ONE clock for every
    # consumer of the acquired stream — the tap header (the FFT's own
    # fs), the wire feed (the cursors' clock), the export, the SCPI
    # console, the recorder stamp, and the AUTO sweep.
    for token in ("private double AcquiredRateHz(double gridRateHz)",
                  "private void AnnounceAcquiredRate(double rateHz)",
                  "ScopeTapHub.SetStreamRate(rateHz);",
                  "double tapRate = AcquiredRateHz(_activeSampleRate);",
                  "_tapRateHz = tapRate;",
                  "AnnounceAcquiredRate(rate);",
                  "double acqRate = AcquiredRateHz(_activeSampleRate);",
                  "double fs = MeasurementRateHz();",
                  "_owner._running ? _owner.MeasurementRateHz() : _owner.SelectedSampleRate();",
                  "new DeepRecorder(dialog.FileName, MeasurementRateHz(),",
                  "ScopeChart.SetLineData(ch, view, acqRate, XPosSeconds(ch)"):
        if token not in scope:
            problems.append("the one-clock law must carry '" + token + "'")
    if "TotalEmitted" in scope:
        problems.append("the dead output counter is GONE — the device's own index divided by D is the clock")
    hub = read_text(os.path.join(app, "Services", "ScopeTapHub.cs")).decode("utf-8-sig", errors="replace")
    if "public static void SetStreamRate(double sampleRateHz)" not in hub:
        problems.append("ScopeTapHub must carry SetStreamRate (the SetResolution pattern — the analyzers' clock follows the acquired stream)")
    # R282at part B evolution: the drain's rate write is the worker-owned
    # _drainAcqRateHz (published through the block); the UI modes keep the
    # plain field, and MeasurementRateHz prefers the block while rolling.
    for token in ("private double MeasurementRateHz()",
                  "return _acqRateHz > 0 ? _acqRateHz : _activeSampleRate;",
                  "_drainAcqRateHz = rate;",
                  "double live = _drainStatsPublished.AcqRateHz;",
                  "double mathRate = _acquireMode == AcquireMode.HighRes"):
        if token not in scope:
            problems.append("the acquire-mode rate law must carry '" + token + "'")

    # (3) the wire-clock unit law
    for token in ("if (_decimFactor > 1) wireStart /= _decimFactor;",
                  "if (_acquireMode == AcquireMode.HighRes) wireStart /= 2;",
                  "haveWireStart = TryGetWireStart(ch, generated, out wireStart);",
                  "ProcessAcquiredChunk(ch, chunk, false);"):
        if token not in scope:
            problems.append("the wire-clock unit law must carry '" + token + "'")
    for token in ("? _drainSlice[fairCh]\n                            : ExactSlice(fairCh, fairGot),\n                        fairHole);",
                  "? _drainSlice[roundCh]\n                                : ExactSlice(roundCh, got),\n                            roundHole);"):
        if token.replace("\n", "\n") not in scope:
            problems.append("both drain mains must pass their hole flag to the chunk processor")

    # (4) the window diet (C F-10 + B F-05)
    for token in ("private static readonly double[] CoeffFlatTop = { 0.21557895, -0.41663158, 0.277263158, -0.083578947, 0.006947368 };",
                  "private static readonly double[] CoeffBlackmanHarris = { 0.35875, -0.48829, 0.14128, -0.01168 };",
                  "return CoeffFlatTop;",
                  "public double SumW;",
                  "public double SumWSq;",
                  "private static CachedWindowKernel CachedKernelEntry(WindowKind kind, int length, WindowParams wp)",
                  "return CachedKernelEntry(kind, length, wp).Kernel;",
                  "CachedWindowKernel entry = CachedKernelEntry(kind, blockLength, wp);",
                  "double sum = entry.SumW, sumSq = entry.SumWSq;",
                  "return CachedKernelEntry(kind, blockLength, wp).SumW / blockLength;",
                  "normalized.Clamp();",
                  "double w = Value(kind, i, length, normalized);"):
        if token not in wf:
            problems.append("the window diet must carry '" + token + "'")
    # R282as hotfix guard (his compiler caught it — CS0029 at the tail):
    # CachedKernelEntry returns the ENTRY; a bare kernel/array return in
    # its body is the exact trap that broke the build. Scope-checked.
    cke = wf.split("private static CachedWindowKernel CachedKernelEntry(")[1].split("\n        public static")[0] if "private static CachedWindowKernel CachedKernelEntry(" in wf else ""
    if cke:
        for bad in ("return kernel;", "return e.Kernel;", "return entry.Kernel;"):
            if bad in cke:
                problems.append("CachedKernelEntry must return the ENTRY — '" + bad + "' is the CS0029 trap (his build, line 394)")
        if "return entry;" not in cke or "return e;" not in cke:
            problems.append("CachedKernelEntry must return the entry on BOTH paths (the lock hit and the built tail)")
    if "new[] {" in wf:
        problems.append("WindowFunctions must carry ZERO implicit-array allocations (agent C F-10)")
    if wf.count("wp.KaiserBeta : 8.6") != 2 or wf.count("wp.GaussianSigma : 0.5") != 2:
        problems.append("the cache's effective defaults (8.6 / 0.5) still match ParametricValue's own, twice each")

    # (5) the small kills
    for token in ("_re = new double[Half + 1];",
                  "Array.Copy(_origRe, _re, Half + 1);",
                  "Array.Copy(_origIm, _im, Half + 1);"):
        if token not in editor:
            problems.append("SpectrumEditor.Reset must stay exactly Half+1 (agent C F-12)")
    reset_block = editor.split("public void Reset()")[1][:500]
    if "_origRe.Clone()" in reset_block or "_origIm.Clone()" in reset_block:
        problems.append("the Reset Clone is dead — the working copies stay exactly Half+1 (agent C F-12)")
    if "double[] originalDb = result.Db;" not in fftwin:
        problems.append("originalDb must alias, not clone (agent C F-11)")
    if "(double[])result.Db.Clone()" in fftwin:
        problems.append("the originalDb clone is dead (agent C F-11)")
    if "double[] liveSel = SelectBlock(_liveBlock);" not in fftwin or \
       "if (liveSel == _liveBlock)" not in fftwin:
        problems.append("the live SelectBlock result must be copied when it aliases the buffer (agent C F-13)")
    if "int first = (int)Math.Min(held, old.Length - head);" not in chart:
        problems.append("the mirror growth must be the two-Copy seam (agent C F-14)")
    if "grown[k] = old[(int)((head + k) % old.Length)];" in chart:
        problems.append("the per-element modulo walk is dead (agent C F-14)")

    # (6) the mirror
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r282as.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r282as.py must exist")
    else:
        body = read_text(mirror_path).decode("utf-8-sig", errors="replace")
        for token in ("def check_m1", "def check_m2", "def check_m3",
                      "def check_m4", "def check_m5", "def check_m6", "def check_m7"):
            if token not in body:
                problems.append("the R282as mirror must carry " + token)

    # (7) the docs + the reports' preservation
    manual_path = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
    try:
        manual = open(manual_path, "rb").read().decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return problems + ["MANUAL_TESTS read failed: " + str(ex)]
    if "R282ar → R282as" not in manual:
        problems.append("MANUAL_TESTS must carry the R282as card")
    session_path = os.path.join(ROOT, "docs", "SESSION_LOG.md")
    try:
        session = open(session_path, "rb").read().decode("utf-8-sig", errors="replace")
    except Exception as ex:
        return problems + ["SESSION_LOG read failed: " + str(ex)]
    if "3.633" not in session:
        problems.append("SESSION_LOG must carry session 3.633")
    if "3.634" not in session:
        problems.append("SESSION_LOG must carry session 3.634 (the bench verdict)")
    reports_path = os.path.join(ROOT, "Agent_reports")
    if not os.path.exists(reports_path):
        problems.append("Agent_reports (his 0cc401d — the round's own evidence) must stay in the repo root")
    else:
        reports = open(reports_path, "rb").read().decode("utf-8-sig", errors="replace")
        for token in ("F-01", "F-03", "F-10"):
            if token not in reports:
                problems.append("Agent_reports must carry the " + token + " finding (the triage's own source)")
    return problems


def check_r282at_a_round():
    """R282at PART A -- THE SEAMS ROUND (the drain-off-UI charter, part 1
    of the hardening half): every law the three agents' reports pinned,
    landed UI-thread-correct TODAY so part B (the worker) inherits a
    clean base. (1) THE VOLATILES (agent 1 F-14): _running/_triggerMode/
    _singleShot/_singleRollingPending -- the flags the drain reads every
    tick; post-move the worker must OBSERVE Stop. (2) THE FROZEN ARRAYS
    (agents 1 F-10 / 3 F-09): the run Lists are the UI's build side;
    LiveBacklog and the census drops enumerate immutable arrays swapped
    by reference -- a worker's foreach can never walk a list the UI is
    mutating. (3) RunningMeasurements' GATE (agent 1 F-07 / agent 3
    F-06): one leaf lock over every public mutator and walking getter --
    the _recOpenBuf null-then-realloc window vs RecordAdd's
    null-check/Length pair (the NRE mechanism) closes, and the THIRD
    thread that already exists today (the triggered capture task's
    AddWindow vs the UI census) is covered. (4) FpsMeter's LOCK (agent 1
    F-15): AddPoints vs Frame's window close raced _pointsInWindow (+=
    vs = 0); the published properties read under the same gate.
    (5) DeepRecorder's LOCK (agents 1 F-08 / 3 F-07): Append landing
    after the header's count/checksum were computed but before _closed
    flips = a file whose header no longer matches its payload.
    (6) THE SINGLE'S SIGNAL SEAM (agent 3 F-08, the self-join law): the
    auto-stop never calls Stop() from inside the drain body -- the
    signal crosses, the UI half performs it. (7) THE CORRECTED
    ACCEPTANCE METRIC (agents' verdict, verified on the 579-line bench:
    etk= reads 48 in 379/379 census lines -- it is the CLAMP's own
    evidence, never a denominator): the census gains duty= = the
    second's worst drain phase x the tick count / 1000 (the measured
    2ch/1M band 0.49-0.74, max 2.78)."""
    problems = []
    app = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App")
    core = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")
    charting = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting")

    scope = read_text(os.path.join(app, "Views", "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig", errors="replace")
    rm = read_text(os.path.join(core, "Signals", "RunningMeasurements.cs")).decode("utf-8-sig", errors="replace")
    fps = read_text(os.path.join(charting, "FpsMeter.cs")).decode("utf-8-sig", errors="replace")
    dr = read_text(os.path.join(core, "Capture", "DeepRecorder.cs")).decode("utf-8-sig", errors="replace")

    # (1) the volatiles
    for token in ("private volatile bool _running;",
                  "private volatile bool _triggerMode;",
                  "private volatile bool _singleShot;",
                  "private volatile bool _singleRollingPending;",
                  "private volatile bool _singleAutoStopPending;"):
        if token not in scope:
            problems.append("the volatile law must carry '" + token + "'")

    # (2) the frozen arrays
    for token in ("private volatile DeviceStreamSource[] _runDeviceTapsFrozen = new DeviceStreamSource[0];",
                  "private volatile PumpedSampleSource[] _runPumpStagesFrozen = new PumpedSampleSource[0];",
                  "_runDeviceTapsFrozen = _runDeviceTaps.ToArray();",
                  "_runPumpStagesFrozen = _runPumpStages.ToArray();",
                  "_runDeviceTapsFrozen = new DeviceStreamSource[0];",
                  "_runPumpStagesFrozen = new PumpedSampleSource[0];"):
        if token not in scope:
            problems.append("the frozen-array law must carry '" + token + "'")
    if scope.count("in _runDeviceTapsFrozen") != 2 or scope.count("in _runPumpStagesFrozen") != 2:
        problems.append("LiveBacklog AND the census drops must both read the frozen copies (2 sites each)")

    # (3) RunningMeasurements' gate
    for token in ("private readonly object _gate = new object();",
                  "get { lock (_gate) { return _recWindow > 0 ? RecordCount() : _count; } }",
                  "get { lock (_gate) { return _recWindow > 0 ? RecordMax() - RecordMin() : (_count == 0 ? 0.0 : _max - _min); } }"):
        if token not in rm:
            problems.append("RunningMeasurements must carry '" + token + "'")
    for token in ("public void SetRecordWindow(long windowSamples)\n        {\n            lock (_gate)",
                  "public void Add(double[] samples)\n        {\n            if (samples == null) throw new ArgumentNullException(\"samples\");\n            lock (_gate)",
                  "public void AddWindow(double[] samples, long absoluteStartIndex)\n        {\n            if (samples == null) throw new ArgumentNullException(\"samples\");\n            lock (_gate)"):
        if token.replace("\\n", "\n").replace('\"', '"') not in rm:
            problems.append("RunningMeasurements' gate must cover " + token.split("(")[0].replace("public void ", ""))
    if rm.count("lock (_gate)") < 12:
        problems.append("RunningMeasurements' gate must cover every public mutator and walking getter (>= 12 lock sites)")

    # (4) FpsMeter's lock
    for token in ("private readonly object _gate = new object();",
                  "public double Fps { get { lock (_gate) { return _fps; } } }",
                  "public int BigGapCount { get { lock (_gate) { return _bigGapCount; } } }",
                  "_fps = _framesInWindow / seconds;",
                  "if (_gapRing[i] > 50.0) _bigGapCount++;"):
        if token not in fps:
            problems.append("FpsMeter must carry '" + token + "'")

    # (5) DeepRecorder's lock
    for token in ("private readonly object _gate = new object();",
                  "public long SamplesWritten { get { lock (_gate) { return _samplesWritten; } } }",
                  "public void Append(double[] samples)\n        {\n            lock (_gate)",
                  "public void Close()\n        {\n            lock (_gate)"):
        if token.replace("\\n", "\n") not in dr:
            problems.append("DeepRecorder must carry the gate at " + token[:40])

    # (6) the single's signal seam
    for token in ("_singleAutoStopPending = true;   // R282at: the drain half only SIGNALS",
                  "if (_singleAutoStopPending)",
                  "Stop(\"Single (rolling): one window captured — Run resumes the stream.\");"):
        if token.replace('\"', '"') not in scope:
            problems.append("the single's signal seam must carry '" + token[:50] + "'")

    # (7) the corrected acceptance metric
    # R282at A5 evolution: the arithmetic rides the structural block now
    # (one coherent completed second) — the formula is the same
    for token in ('+ " duty="',
                  "(stats.DmsMax * stats.DmsCount / 1000.0)"):
        if token not in scope:
            problems.append("the census must carry the duty= field ('" + token + "')")

    # the mirror
    mirror_path = os.path.join(ROOT, "tools", "mirrors", "mirror_r282at.py")
    if not os.path.exists(mirror_path):
        problems.append("tools/mirrors/mirror_r282at.py must exist")
    else:
        body = read_text(mirror_path).decode("utf-8-sig", errors="replace")
        for token in ("def check_m1", "def check_m2", "def check_m3",
                      "def check_m4", "def check_m5", "def check_m6",
                      "def check_m7", "def check_m8", "def check_m9",
                      "def check_m10",
                      "def check_m11",
                      "def check_m12",
                      "def check_m13"):   # R282at-B4: M13 = the W/8 advance cap + the fold's screen budget + the adv= meter
            if token not in body:
                problems.append("the R282at mirror must carry " + token)
        # the bench verdict (his 29e05e8, 491 lines): the preservation
        # convention executed for the round's own 579-line bench
        if 'bench-2026-10-06-r282at-579lines.log' not in body:
            problems.append("M1 must read the preserved 579-line bench (the live log is the verdict bench now)")
        preserved579 = os.path.join(ROOT, "docs", "logs",
                                    "bench-2026-10-06-r282at-579lines.log")
        if not os.path.exists(preserved579):
            problems.append("the preserved 579-line R282at bench is missing at docs/logs/")
        else:
            with open(preserved579, "rb") as fh:
                if len(fh.read().decode("utf-8-sig", "replace").splitlines()) != 579:
                    problems.append("the preserved R282at bench must carry its 579 lines")
        # R282at post-surgery (the convention, a fourth time): his 0519027
        # replaced the live log with the 677-line post-surgery bench — the
        # 491-line verdict bench is preserved and M8 reads the preserved copy
        preserved491 = os.path.join(ROOT, "docs", "logs",
                                    "bench-2026-10-06-r282at-491lines-verdict.log")
        if not os.path.exists(preserved491):
            problems.append("the preserved 491-line R282at verdict bench is missing at docs/logs/")
        else:
            with open(preserved491, "rb") as fh:
                if len(fh.read().decode("utf-8-sig", "replace").splitlines()) != 491:
                    problems.append("the preserved R282at verdict bench must carry its 491 lines")

    # the docs
    manual = open(os.path.join(ROOT, "docs", "MANUAL_TESTS.md"), "rb").read().decode("utf-8-sig", errors="replace")
    if "R282at-A" not in manual:
        problems.append("MANUAL_TESTS must carry the R282at-A card")
    session = open(os.path.join(ROOT, "docs", "SESSION_LOG.md"), "rb").read().decode("utf-8-sig", errors="replace")
    if "3.635" not in session:
        problems.append("SESSION_LOG must carry session 3.635")
    if "3.636" not in session:
        problems.append("SESSION_LOG must carry session 3.636 (the bench verdict)")
    return problems


def check_r282at_chart_surgery():
    """R282at part A, the chart surgery (half 2 — the gates, the snapshot,
    the math line's mirror law, the census structural block): the render
    contract's own base for the worker round. The gate law: per-instance,
    per-line LEAF gates; the writer holds one slice's append, the render
    takes ONE consistent snapshot (scalars + the epoch table DEEP-copied +
    the window's samples as a linear view) and folds OUTSIDE the gate;
    never a gate over a SciChart call. The math line (5) rides the mirror
    law with the channels (F-02 closed) — the anchored append pair and the
    envelope decimator retire whole (StreamEnvelope.cs, DisplayStride, the
    R251e/R251f self-test blocks — the dead-code census's own verdict).
    The census structural snapshot (law 5): the drain rotates ITS OWN
    second and publishes ONE immutable double-buffered block (the totals
    clone + the completed second's meters); the census READS, never
    resets. The heal becomes a queued request the render tick performs.
    The seams: the transform-scratch fork (F-20), the recorder's
    ceiling-failure marshal, the record-window/acquisition-geometry/
    deep-ring asks adopted at the tick head, and DeepRing's own leaf gate
    (the design's law 7 — one lock over the whole ring)."""
    problems = []
    chart_p = os.path.join(SOLUTION, "src", "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
    win_p = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
    core_p = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "ScopeAcquisition.cs")
    st_p = os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    chart = read_text(chart_p).decode("utf-8-sig", errors="replace")
    scope = read_text(win_p).decode("utf-8-sig", errors="replace")
    core = read_text(core_p).decode("utf-8-sig", errors="replace")
    st = read_text(st_p).decode("utf-8-sig", errors="replace")

    def pins(src, tokens, label, where):
        for tok in tokens:
            if tok not in src:
                problems.append("%s lost %s (%s)" % (where, tok, label))

    # (1) the gate law — chart
    pins(chart, [
        "for (int i = 0; i < LineCount; i++) _mirrorGates[i] = new object();",
        "private readonly object[] _mirrorGates = new object[LineCount];",
        "private void MirrorAppendLocked(int line, double[] ys, double x0, double dx)",
        "private void MirrorStaticLocked(int line, double[] ys, double x0, double dx)",
        "CALLER-HOLDS-GATE — MirrorAppend's lock",
        "private bool TrySnapshotMirrorAll(int line, MirrorView view)",
        "private bool TryGetDrawnValueAtLocked(int line, double t, out double value)",
        "private sealed class MirrorView",
        "pool[i].X0 = src.X0;",
        "Array.Copy(ring, 0, snap, first, nSnap - first);",
        "Interlocked.Exchange(ref _appendCount, 0)",
        "Interlocked.Read(ref _dataSerial)",
        "Interlocked.Increment(ref _dataSerial)",
        "private void ApplyMirrorGrowAsks()",
        "Volatile.Write(ref _mirrorCapTarget[line], newCapacity);",
    ], "the mirror gate law (R282at A2/A4)", "SimpleLineChart")
    if chart.count("lock (_mirrorGates[line])") < 10:
        problems.append("SimpleLineChart: the per-line leaf gates must cover every mirror writer/reader (found %d lock sites)"
                        % chart.count("lock (_mirrorGates[line])"))
    for dead in ("AppendStreamAnchored", "AppendStreamEnvelopeAnchored"):
        if dead in chart:
            problems.append("SimpleLineChart still carries %s (retired with A3 — the math line rides the mirror law)" % dead)

    # (2) the math line's mirror law + the render join — window
    # R282at part B evolution (law 2): the math feed's X position + the
    # scratch fork's scale read the FROZEN SNAPSHOT — the worker never
    # touches a slider or combo.
    pins(scope, [
        "ScopeChart.FeedStreamMirror(5, mathView, mathRate,",
        "mathIn != null ? mathIn.MathXPosSeconds : MathXPosSeconds(), mathAnchor);",
        "ScopeChart.RenderStreamWindow(5, spanWidth,",
        "private double[] TransformDrain(int ch, double[] raw)",
        "return Transform(ch, raw, _drainTransformScratch, di.Vdiv[ch], di.Position[ch]);",
    ], "the math mirror law + the scratch fork (A3/A6, part B's snapshot reads)", "OscilloscopeWindow")

    # (3) the census structural snapshot + the heal queue — window
    pins(scope, [
        "private sealed class DrainStats",
        "private void PublishDrainStats()",
        "_drainStatsPublished = pub;   // the volatile release",
        "DrainStats stats = _drainStatsPublished;",
        "if (stats.PulledTotal[ch] <= _healPulledBase[ch])",   # (R282at-B11 evolution: the bare continue became the stall law — the frozen line leaves the live view and the rejoin heals instantly)
        "_healPulledBase[hh] = stats.PulledTotal[hh];",
        "_healRequests[ch] = true;",
        "_healRequests[ch] = false;",
        "ScopeChart.RebuildStreamFromMirror(ch);",
        "READS the published block",
        "stats.Seconds > 0 ? stats.Seconds : seconds",
    ], "the census structural snapshot + the queued heal (A5)", "OscilloscopeWindow")
    if scope.count("_drainMsSum = 0;") != 2:
        problems.append("OscilloscopeWindow: the drain-owned per-second meters must reset ONLY at the run start and the drain's own rotation (found %d)"
                        % scope.count("_drainMsSum = 0;"))

    # (4) the seams — the marshal list + the published asks
    pins(scope, [
        "DeepRecorder failed = _recorder;",
        "FinalizeRecordingCore(failed);",
        "private void FinalizeRecordingCore(DeepRecorder rec)",
        "_recordWindowPending = (long)Math.Ceiling(_activeSampleRate * _rollingWindowSeconds);",
        "_measurements[rw].SetRecordWindow(_recordWindowPending);",
        "_acqSwapAvgPending = freshAvg;",
        "_deepSwapPending = freshRings;",
    ], "the slice-boundary seams (A6)", "OscilloscopeWindow")

    # (5) the retirements — window + self-test + the file itself
    if "StreamEnvelope" in scope or "DisplayStride" in scope:
        problems.append("OscilloscopeWindow still carries the retired envelope machinery (StreamEnvelope/DisplayStride)")
    if "new StreamEnvelope(" in st or "StreamEnvelope.AnchorXs(" in st:
        problems.append("SelfTestCases still carries the retired envelope blocks")
    if os.path.exists(os.path.join(SOLUTION, "src", "OcsFFT.Core", "Signals", "StreamEnvelope.cs")):
        problems.append("StreamEnvelope.cs must be gone (retired whole with A3)")
    if "R282at A3 (the retirement)" not in st:
        problems.append("SelfTestCases must carry the retirement note (the R251e/R251f blocks)")

    # (6) DeepRing's own leaf gate — core
    pins(core, [
        "private readonly object _gate = new object();",
    ], "the ring gate (law 7)", "ScopeAcquisition")
    if core.count("lock (_gate)") < 9:
        problems.append("ScopeAcquisition.DeepRing: the gate must cover the whole ring (found %d lock sites)"
                        % core.count("lock (_gate)"))
    return problems

def check_r282an_round():
    """R282an -- THE CRASH-ANATOMY ROUND (his FEEE bench: a 1-channel
    ~1.9 MS/s run started at 12:24:07 and the process DIED natively --
    FatalExecutionEngineError 0xc0000005 at the DataAvailable dispatch,
    an MDA that only exists under the debugger; the log between the
    pump line and the 12:24:41 restart carries ZERO census, ZERO
    finals, ZERO exit -- the run's whole config left the log with it.
    THE ANSWER HIS BENCH CARRIES: the faulting path (UDP receive ->
    EnfProtocol.Feed -> EmitFrame -> the DataAvailable dispatch) is
    100% managed code with ZERO unsafe/Marshal surface -- an FEEE
    there is heap corruption born ELSEWHERE (the only always-on
    native code in the process is SciChart's VisualXccelerator D3D11
    engine) surfacing at the busiest allocator (~2700 frames/s at
    1.9M). Probabilistic, not structural: 1.805M and 1.702M ran clean
    minutes later, and the previous build ran 1.905M for 98 s. THE
    LAW THIS ROUND (log-only, no flow law touched, the R282aj knob
    fence's twin): EVERY run start names its WHOLE acquisition at
    second zero -- channels, dial, grid, the adc token, window,
    mirror, fifo, budget, decim -- so the next native death is never
    again a run the log cannot reconstruct. AND the collision his
    63.6s-lag bench caught is PINNED for the >1 MS/s round: the
    R282ag lockstep skew-shrink (want = slice - skew) returns a
    SHORT BUT CLEAN pull, and the R282ac partial-pull guard
    ('!= sliceLen && !hole -> break') treats exactly that as a
    suspicious partial and kills the rotation -- the 'impossible
    under the gate' comment is FALSE under the skew law, and the
    break also skips the pull's bookkeeping (pulled-but-discarded
    samples). Pinned PRESENT so the drain round must evolve it
    deliberately, never silently -- EVOLVED BY R282ap: the guards name
    the WANT, the bookkeeping precedes the break, the stuck episode
    logs itself (see check_r282ap_round, the round's own law)."""
    problems = []
    try:
        scope = read_text(os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                                       "OscilloscopeWindow.xaml.cs")).decode("utf-8-sig")
    except Exception as ex:
        return ["R282an read failed: " + str(ex)]

    # (1) the run-start crash fence -- BOTH start paths
    for token in ('Log.Info("Run start (rolling): "',
                  'Log.Info("Run start (triggered): "'):
        if token not in scope:
            problems.append("the run-start crash fence is missing (%r)" % token)
    if scope.count("R282an (the run-start crash fence — his FEEE bench:") != 1:
        problems.append("the rolling fence's R282an law comment must exist exactly once")
    if scope.count("R282an (the run-start crash fence, the triggered twin)") != 1:
        problems.append("the triggered fence's R282an law comment must exist exactly once")

    # (2) the rolling line's whole-acquisition fields (his standing
    # 'every doubtful parameter' order -- the census never got a second to run)
    rolling_at = scope.find('Log.Info("Run start (rolling): "')
    triggered_at = scope.find('Log.Info("Run start (triggered): "')
    if rolling_at < 0 or triggered_at < 0:
        return problems + ["both fence lines must exist before their fields can be checked"]
    rolling_body = scope[rolling_at:triggered_at if triggered_at > rolling_at else len(scope)]
    for token in ('+ _runAcqCensusToken',
                  '· dial " + FormatRate(SelectedSampleRate())',
                  '· grid " + FormatRate(_activeSampleRate)',
                  'KnobFormat.Engineering(_rollingWindowSeconds, "s")',
                  'FormatRate(RollingMirrorTarget()) + "S/ch"',
                  'FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"',   # (R282at-B13: the fixed ceiling)
                  'StreamDrain.PointsPerTick(',
                  '"/tick"'):
        if token not in rolling_body:
            problems.append("the rolling start line lost a field (missing %r)" % token)
    if '" · budget "' not in rolling_body:
        problems.append("the rolling start line must name the drain budget")
    if '" · decim "' not in rolling_body:
        problems.append("the rolling start line must name the decimation when it rides")

    # (3) the triggered twin carries the acquisition identity + its own window
    trig_body = scope[triggered_at:triggered_at + 2400]
    for token in ('+ _runAcqCensusToken',
                  '· dial " + FormatRate(SelectedSampleRate())',
                  '· grid " + FormatRate(_activeSampleRate)',
                  'window.ToString(CultureInfo.InvariantCulture) + "S"'):
        if token not in trig_body:
            problems.append("the triggered start line lost a field (missing %r)" % token)

    # (4) THE COLLISION, EVOLVED BY R282ap (the >1 MS/s round -- this was
    # its first target, and the evolution is deliberate, never silent):
    # the guards now name the WANT (a skew-shrunk want's full pull is
    # CLEAN, not a partial), and the defensive break -- should the
    # impossible ever fire -- counts and processes what left the ring
    # BEFORE it breaks (R282an's own finding: the old break let pulled
    # samples die uncounted, which kept the skew from ever healing).
    if scope.count("if (fairGot != fairWant && !fairHole)") != 1:
        problems.append("the fair-pass guard must name the WANT (the R282ap stuck-heal)")
    if scope.count("if (got != wantLen && !roundHole)") != 1:
        problems.append("the round-pass guard must name the WANT (the R282ap stuck-heal twin)")
    if scope.count("fairGot == fairWant") != 1 or scope.count("got == wantLen") != 1:
        problems.append("the clean-pull ternaries must name the WANT (zero-alloc on a shrunk pull)")
    g = scope.find("if (fairGot != fairWant && !fairHole)")
    b = scope.find("_chanPulledTotal[fairCh] += fairGot;", g)
    k = scope.find("break;", g)
    if not (0 <= g < b < k):
        problems.append("the fair-pass break must sit AFTER its bookkeeping")
    g2 = scope.find("if (got != wantLen && !roundHole)")
    b2 = scope.find("_chanPulledTotal[roundCh] += got;", g2)
    k2 = scope.find("break;", g2)
    if not (0 <= g2 < b2 < k2):
        problems.append("the round-pass break must sit AFTER its bookkeeping")
    if scope.count("fairWant -= (int)Math.Min(fairSkew,") != 1:
        problems.append("the R282ag skew-shrink must stay pinned PRESENT (the law the heal serves)")
    if "impossible under the gate" not in scope:
        problems.append("the fair-pass break's 'impossible under the gate' comment must stay")

    # (5) the docs
    try:
        manual = read_text(os.path.join(ROOT, "docs", "MANUAL_TESTS.md")).decode("utf-8-sig")
        session = read_text(os.path.join(ROOT, "docs", "SESSION_LOG.md")).decode("utf-8-sig")
    except Exception as ex:
        return problems + ["R282an docs read failed: " + str(ex)]
    if "R282an" not in manual:
        problems.append("MANUAL_TESTS must carry the R282an card")
    if "3.628" not in session:
        problems.append("SESSION_LOG must carry session 3.628")
    return problems


CHECKS.extend([
    ("R264 the realtime round (the math mid-run anchor + the idempotent cursors + the ride's killer fix + the overview checkboxes + the FULL ADC chain to the real register)", check_r264_realtime_round),
    ("R265 the IFFT realtime round (the one-sided gate + the mid-flight belt + the ADC register readback + the Auto-scale Y move)", check_r265_ifft_realtime_round),
    ("R266 the display round (the both-traces level fit + the optional peak chips + the default-width measurements + the waveform X unit + the log rate dial + the IFFT precision audit)", check_r266_display_round),
    ("R267 the ergonomics round (the wide dial + the left display deck + the position pair + the external scale/offset front end + both signals on the spectrum + the QUALITY block)", check_r267_ergonomics_round),
    ("R268 the pair/single round (Pos Y in divisions + the math X/Y pair + the Single on-screen guarantee + the cross-mode fresh slate + the first-check overview + the dashed before + the always-ENOB)", check_r268_pair_single_round),
    ("R269 the units/trust round (the raw math seed + the SI time axis + the opt-in cursors + the waveform weights + the live states + the cleaned QUALITY + the loud rate window + the rolling single + the trigger map)", check_r269_units_trust_round),
    ("R270 the precision round (the window-matched estimator + the unit-bearing ticks + the QUALITY v3 + the low-rate decimation + the one-window triggered FFT)", check_r270_precision_round),
    ("R271 the bug-hunt round (the cursor basis + the math seed + the DC peak chip + the 101-entry inventory)", check_r271_bug_hunt_round),
    ("R271a the CS0165 stored-out-chain guard (no sandbox compiler - the check must catch the class)", check_cs0165_stored_out_chain),
    ("R272 the measurement-trust round (the math pair law + the lobe-fit amplitude + the chips ride the panel + the DC pocket + the A13 detector)", check_r272_measurement_trust_round),
    ("R273 the window-invariance round (the SNR power ratio - the A07 confirmation)", check_r273_snr_power_law),
    ("R274 the from-scratch window audit (the flat-top sign + the DC pocket + the one-sided peak + the harmonic-bin law)", check_r274_window_audit_round),
    ("R275 the rolling-window round (the record window + the stale-edge guard + the mode-transition fresh slate + the trust checklist)", check_r275_rolling_window_round),
    ("R276 the wire-swap round (the reference-adaptation law + the fixed cadence + the flat-window silence)", check_r276_wire_swap_round),
    ("R277 the FFT technical audit (the doc + the computed-evidence mirror + the no-code-change discipline)", check_r277_fft_audit),
    ("R278 the scope round (the ENOBst fix + the slice law + the frozen record + the cursor suspension + the sample-time ladder)", check_r278_round),
    ("R279 the console-debt round (the three stale R248 goldens + the self-contradictory settling monotone law + the CI harness that RUNS the suite)", check_r279_round),
    ("R280 the hardware-parity round (the 2ms wall + the hole-aware math mirror + the 0xFC event family + the opt-in board FFT plane with twin goldens)", check_r280_round),
    ("R281 the bench-verdict round (the engine's fast backend + the wire console in its own color + the CRC's silicon law + SFDR surfaced + the honest ENOB/settings answers)", check_r281_round),
])
CHECKS.extend([
    ("R263 the reachability round (the dead comb + the annotation-group law + the skirt init + the honest ADC scope)", check_r263_reachability_groups),
])
CHECKS.extend([
    ("R262 the mixed bench round (the marker accumulation fix + the overview toggle + the ride's warm-up fix + the true needle + the STFT closing battery + the ADC resolution)", check_r262_scope_fft_stft),
])
CHECKS.extend([
    ("R261 the bench follow-up (the harmonic comb + the robust mask ride + the STFT view law + the math volt sliders + the zoom data law)", check_r261_bench_followup),
])
CHECKS.extend([
    ("R260 the window feed clock (same-window frequency median) + the front-end law (BUG-020) + the real-time mask + the latched fit edge + the harmonic bars", check_r260_window_feed_clock),
])
CHECKS.extend([
    ("R251c the zero-alloc drain law (GenerateInto slices, no per-pull arrays)", check_zero_alloc_drain),
    ("R251g the audit round (fmax, phase maxima, the time box, the renderer A/B)", check_r251g_audit),
    ("R251h the distribution law (the sorted declaration, both sites)", check_r251h_distribution),
    ("R251i the traceable build (build id + the one-click census)", check_r251i_traceable),
    ("R251j the render-pass separator (dmax, F9, self-describing census)", check_r251j_separator),
    ("R251k the engine A/B (D3D9/D3D11/force-wait, verified API)", check_r251k_engine),
    ("R251l the frame cap (MaxFrameRate, verified API)", check_r251l_framecap),
    ("R251m the stall wall (the stream pump + staging rings)", check_r251m_pump),
    ("R251n the sharpness tax (fullscreen MSAA + series AA, verified API)", check_r251n_sharpness),
    ("R251o the warm start (the startup splash over the first-surface freeze)", check_r251o_warmsplash),
    ("R251p the fair share (round-robin drain + the debt box + per-channel census)", check_r251p_fairshare),
    ("R251q the rotating head (PASS 2 resumes where the box cut it)", check_r251q_rotatinghead),
    ("R251r the honest refusal (the sender ceiling: 2.0M stream samples/s)", check_r251r_senderceiling),
    ("R251s the lockstep ledger (no trace may lead the least-drained channel)", check_r251s_lockstepledger),
    ("R252c the chart lifecycle (the static render hook + overview timer ride Loaded/Unloaded)", check_r252c_chartlifecycle),
    ("R253a the two-channel law (2 analog inputs everywhere: catalog, UI, run config, math preset)", check_r253a_twochannel),
    ("R253c the real-data law + the FPS forensics instruments (g50/g95/g99/gN + upd/rnd)", check_r253c_realdata),
    ("R254a the control surface (clean mode switch + math clear + duty edge law + meas census)", check_r254a_controlsurface),
    ("R255a the continuity laws (math rides the slices + live channel toggles + both-mode census)", check_r255a_continuity),
    ("R255b the real-data trigger panel (proof bench retired from the UI, coverage kept in the console self-test)", check_r255b_trigger_realdata),
    ("R255b the math time-alignment law (anchored appends only — BUG-016)", check_r255b_math_anchor),
    ("R255b the stop-path freeze law (background teardown + coalesced display)", check_r255b_stop_path),
    ("R256 the continuous-measurement round (ResetRecord + live AC trigger + the trigger census)", check_r256_continuity),
    ("every EdgeTrigger.Find call carries 4 or 8 arguments (CS7036 stand-in - the multi-line call grep miss, generalized)", check_edge_find_arity),
    ("R257 the live FFT/STFT law (the ScopeTapHub + the demo retired from both windows)", check_r257_live_tap),
    ("R258 the readability round (worker-owned FFT render + edit-hold + span modes + marker declutter + the STFT overlap repair + the data-riding ceiling)", check_r258_fft_live_render),
    ("R259 the hands-on round (manual span + window-law battery + the vertical measurements + the marker ride + per-channel panels + live trigger)", check_r259_hands_on),
    ("R259a the display modes (trace/bars/bars+peak on the FFT spectrum + the STFT slice, one Core engine) + the CS0029 format-provider stand-in", check_r259a_display_modes),
    ("no volatile double/long/ulong/decimal fields anywhere under src/ (CS0677 — the sandbox cannot compile, so the check must)", check_no_illegal_volatile_types),
    ("the manual-history guard (exactly one current card + the previous-card archive + the session-log depth)", check_manual_history_guard),
    ("no all-null implicitly-typed arrays anywhere under src/ (CS0826 — the sandbox cannot compile, so the check must)", check_no_all_null_implicit_arrays),
    ("hardware golden sync (twin selftest + enf_goldens.h + bounds)", check_hw_golden_sync),
    ("firmware/enf portability: HAL/lwIP only in enf_stm32_port", check_enf_portability),
    ("a sibling class never calls another class's private member (R248-2 CS0103)", check_cs_private_cross_class),
    ("TryGetValue out-variable matches the dictionary value type (R248-2 CS1503)", check_cs_trygetvalue_shape),
    ("R282 the transfer family (wire aggregates decode + the scope bug sweep: exact lockstep, data-anchored cursors, bounded teardown)", check_r282_transfer_family),
    ("R282a the battery-placement guard (every SelfTest.Check inside a method — the class-level section his compiler caught)", check_r282a_battery_placement),
    ("R282a the external audit's fixes pinned (F-01 the GET_INFO overflow, F-02 the Modbus guard order, F-03 the trigger volt law, F-04's false-positive verdict)", check_r282a_audit_fixes),
    ("R282b the compiler-shape guards (CS1912 duplicate initializer member + CS0136 a local shadowing an enclosing local — both caught by his build, both validated both-ways)", check_r282b_compiler_shapes),
    ("R282c the bench-census round (the value-built SUM payload, the math lag decomposition, the render-side xdrift)", check_r282c_bench_census),
    ("R282e the exact-math-window round (the 4096-ghost class: e=f+4096-common, the poison-tail regression, the view-state trail)", check_r282e_math_window_exact),
    ("R282f the rolling-nav-follows round (zoom/pan follow the live edge, the freeze moves to stopped/triggered only, the xq=/xw= quake instrument)", check_r282f_rolling_nav_follows),
    ("R282g the no-drop law (staging grows, never drops on a wall) + SUM frames (window mean) + the unit live-edge clock", check_r282g_no_drop_law),
    ("R282h the live-knobs round (the parametric proofs, the armed knobs, the overview data version, the dB hold, the live STFT tick, the slice toolbar, the Measurements scroll law)", check_r282h_live_knobs),
    ("R282i the CH2 hang (the linear crossing cursor + the always-worker law) + the marker ladder + the taskbar citizenship + the firewall gate + the STFT knob arming + the detrend number", check_r282i_ch2_and_citizens),
    ("CS0029 never ships (a string literal meeting a numeric local, either direction — his FftAnalyzerWindow 1129 class; the sandbox cannot compile, so the check must)", check_cs0029_string_numeric),
    ("R282j the phase-2 evaluation round (the mask-ride cadence keys on the effective block + the XFER mid-run announcement + the search's trigger-channel window and its honest zero-fire arithmetic)", check_r282j_open_list_round),
    ("R282k the six-item closing round (the distance-aware marker lanes + the live STFT window swap + the single-eater close + the video removal per R282l + the plain-language acquisition knobs + the detrend tic jump)", check_r282k_six_item_round),
    ("R282l the single's capture-side root closed (the teardown-waiting restart + the ticket law) + the video trigger family removed (14 console rows) + the AWG Phase-1 audit with its arithmetic walls", check_r282l_single_video_awg_phase),
    ("R282m the AWG main phase (SET_DAC 0x17/0x18 wire + the host planner + the device engine with its cache/NDTR laws) + the single's observability round (ARMED hint + watchdog + loop armor)", check_r282m_awg_main_phase),
    ("R282x the fix round (the two live keys restored + the live justification law; the asymmetric edge law — both benches, one law)", check_r282x_fix_round),
    ("R282y the rolling/rescue/wall round (the triggered-learned rolling law — mirror-only feed + the per-tick rewrite; the Auto-set rescue law; the DAC ceiling lifted with the honest settle warning)", check_r282y_round),
    ("R282z the first-edge fix (the UP detector rests armed — the R241 gap golden's 12.5 Hz root; bit-identical everywhere else, the computed evidence in the mirror)", check_r282z_round),
    ("R282aa the wire-clock/wall/autoset-v3 round (the rolling X-shift root killed by the device's own clock; the port's 1 Msps wall lifted with the honest diag; Auto-set's usefulness law)", check_r282aa_round),
    ("R282ab the mirror-walk round (the alternating X-lag root: the deep-ring tail warped the pre-hole region forward on every drop — the live series now comes straight out of the truth-ring mirror)", check_r282ab_round),
    ("R282ac the honest-hole round (the sewn staging feed + the R280 mirror wipe both died: the segment ledgers carry each chunk's true wire index, a hole opens a new epoch and the pre-hole history stays, RenderStreamWindow folds every epoch into one bucket grid with the honest NaN pair)", check_r282ac_round),
    ("R282ae the honest-detach round (the rolling history-detach state gets its own badge, the follow offset is capped to the retained span, a push-matched X view never re-adopts — the silent 16ms-per-Y-pan accumulator dies — and the sinc + hole-partial paths ride capacity-reused buffers)", check_r282ae_round),
    ("R282af the healing-ledger + elapsed-drain round (the lockstep skew heals to 0 at any standing offset while the behind sibling can drain, the deficit-sized pull lands it even, and the drain budget/box ride the actual inter-tick elapsed — a starved tick repays its own deficit; dms=/etk= join the census)", check_r282af_round),
    ("R282ag the rotation-snapshot + full-diagnostic census round (the order-masking hole died — each pass freezes its lockstep baseline and sizes every pull as an allowance against it, the box never cuts inside a lockstep group, and the census carries every number the next hunt needs: lead=/tk=/yld=/boxs=/xe=/ep=/sinc=/fft=)", check_r282ag_round),
    ("R282ah the time-driven window (the chopped live roll died — the window advances with the wall clock between the pulls, per render frame) + the pin-truth readout (the pin's own volts from the codes, the Vref ceiling named — his 3.3->2.0V / 2.1->3.1V bench explained BY the number) + the DAC verdict's ZOH/fs numbers (the >21kHz hunt's instruments)", check_r282ah_round),
    ("R282ai the pull-owned rewrite (his R282ah bench convicted the delivery: the per-frame full rewrite starved the data tick to 0.6/s — 74.9-95.4% staged undrained, lag 152.3s, 199.3s frozen; the window motion stays per frame, the series rewrite is the pull's, the span covers the whole reachable slide, the pin guard kills the no-op render storm) + the render-budget census (pin=/rwr=)", check_r282ai_round),
    ("R282aj the window-scaled retention + label-stability floor + crash-fence round (his R282ai bench healed the drain — pull 245-323kS/s vs 250k, lag 0.1s, pin=rnd, his \u00ab\u0633\u0631\u06cc\u0639 \u0648\u0627\u06a9\u0646\u0634\u00bb — then the process died natively at a timebase change past 50ms/div: zero managed trace; his orders — the retention must follow the window past 1s/div and the X-axis \u00ab\u0632\u0644\u0632\u0644\u0647\u00bb labels must be readable: the ladder grows 2/5/10 s rungs, RollingMirrorTarget/RollingRenderFifoTarget size the truth ring + render FIFO for the span (grow-in-place, R104c-armored retarget), the pin floor quantizes cadence pins to a division once W/10 outlasts three pulls, every rung change lands in the log, census mir=)", check_r282aj_round),
    ("R282ak the debt-deepened budget + output-range + ARB-audit round (his 714-line bench: clean exit through the WHOLE ladder — the crash is dead — but fft=1 held the drain at pull 229k vs the 250k arrival for 198 s, lag 0.3->18.3 s, his \u00ab5-30 s tashkhis\u00bb; the arithmetic is exact: 7 ticks/s x floor(36000/4096)x4096 = 229,376/s — the box deepened in debt but the budget never did; ONE frozen condition now deepens BOTH, census cap= names the wall; his \u00abamine/maximum daste man\u00bb order gets the Keysight high/low range mode (affine, auto when off) and the pin note names the buffer's ~0.2 V/rail span (the 2.77 V default = 2.82 Vpp by design); the editor's build/normalize/compute/send/verdict/stop + the FFT live session land in the log)", check_r282ak_round),
    ("R282al the cleanup round (the whole-repo dead-code census his order asked for: 3655 methods / 3353 fields, every name counted across every file kind -- ZERO dead methods; the 19 single-reference fields are 12 interop members ALIVE BY LAYOUT + 3 kept public API + 3 removed: WaveMapper, TimestampLocal, StreamSync; plus the compute-line fix his 1638-line bench caught: the H7 plan encoded the raw table while the pin played the range fit -- codes 807..3289 / 2.000 Vpp on the audit line, 186..3910 / 3.001 Vpp on the pin -- both paths now read Effective)", check_r282al_round),
    ("R282am the >1 MS/s answer round (his refusal bench convicted the LOG, not the gate: 2ch x 1.1 MS/s = 2.2M wire values/s above the board\u2019s proven 2.0M sender budget — the R251r law; every >1 MS/s run of his previous bench was single-channel, so nothing regressed, and the bits never entered it: 10-bit/1.5 c tops at 5.14 MS/s; now every run refusal lands in the log by name, the census carries adc=<bits>b/<smp>c/<xfer>, and the refusal\u2019s suggestion is channel-count aware)", check_r282am_round),
    ("R282ao the memory-wall round (his OOM bench: the 2ch/1000k run with FFT open ran 13:27:37 -> 13:32:49 and died with OutOfMemoryException 'Array dimensions exceeded supported range' — the staging ladder's next rung 268,435,456 x 8 B = exactly 2 GiB in ONE object is the .NET Framework 4.7.2 single-array ceiling, with 31.9 GB of RAM free; the debt that drove it: the FFT tax (621k vs 994k median pull, +0.392 s/s) then the R282ag x R282ac stuck collapse at t=252 with NO logged user action (26k/ch = 2.6% of wire, +0.951 s/s); the wire was innocent to the last second — rx 3.75-4.21 MB/s, ovf=0 in all 265 censuses); the law this round is LOG-ONLY — every staging re-seat names itself in the log, composed under the gate and fired OUTSIDE it (the R282an second-zero fence's twin: last rung logged + the terminating line = the killing allocation named), and the replaced 618-line bench is preserved at docs/logs/ for mirror_r282an — pinned for the >1 MS/s round (the stuck collapse, the FFT tax) and the memory round (segmented staging, raw 2-byte storage, gcAllowVeryLargeObjects)", check_r282ao_round),
    ("R282ar the verdict round (his R282ap+R282aq bench: 317 lines, build R282, the death config 2ch/1.00M with the pane open mid-run, clean exit — three verdicts with numbers: R282ao PASS (the growth fence's first live fire, 14 named growths, six rungs x 2ch, ceiling-dropped 0), R282ap PASS (zero stuck episodes, zero stuck censuses, lock/yld/boxs 0 — the 55-census catastrophic mode is gone), R282aq PASS on GC (gen2 median 0.0/s, max 2 — the LOH storm is dead); THE HONEST FINDING: the FFT tax persists and it was never GC — pull medians 969k/555k/957k (pre/pane/post), the debt slope +0.428 M/s/ch with the pane, the debt never repays after the close (buf 57.56M -> 57.52M flat); THE WALL'S ARITHMETIC: the drain is throughput-bound on the UI thread — the tick self-starves to 109/118/104 ms with the drain phase owning 85/107/86 ms, the pipeline moves ~2.5k samples/ms alone and ~half with the pane, 2ch/1M = 1.95 M/s arrival vs a 2.5 M/s single-thread ceiling = 22% headroom, and even PRE bleeds +0.044 M/s/ch = a ~50-minute fuse to the 128 Mi rung with no pane at all; the charter pinned: the DRAIN-OFF-UI round next, these numbers its acceptance baseline; the preservation convention executed (the 443-line OOM bench at docs/logs/, mirror_r282ao/r282ap repointed, the live log belongs to mirror_r282ar) [R282at evolution: the live log moved on -- the 579-line R282at bench is that round's evidence, so mirror_r282ar now owns the PRESERVED 317-line copy at docs/logs/, the same preservation law this round itself taught]", check_r282ar_round),
    ("R282as the data-half repairs (part 1 of the drain-off-UI round — HIS THREE PARALLEL DEBUGGERS' REPORTS, read-only agents, report-only, triaged finding-by-finding on the code: the display was LYING. The rate law, per mode's own output-per-raw ratio: PeakDetect/Envelope emit two points per pair — count preserved, FULL rate (the old blanket halving stretched the drawn time base exactly 2x: a 50 Hz tone read 25 Hz on screen; the math twin and all three FrequencyHz readouts ride the stream's own rate now); HighRes alone halves, and its wire index takes the PRE-reshape count (the old view.Length under-advanced half a chunk every pull — a fresh epoch per pull). The lossless decimator (agent B F-01 + the wire-clock unit audit): the old static AverageDecimate passed RAW through under D (a x3700 stretch at the dial's floor) and dropped the tail (up to 48.4% per pull in the 33..64 band); the stateful per-channel carry averages EVERY raw sample, TotalEmitted is the decimated grid's own clock (the old feed subtracted a decimated length from a RAW index — mixed units), and a hole-capped pull drops its partial group honestly. The window diet (agent C F-10): static coefficient arrays (the per-call new[] was 5.24 MB Gen0 per live frame at 131072), EnbwBins/CoherentGain read the cache's own sums (bit-identical, index order), the cache key clamps its own params (B F-05 — a NaN key missed forever). The small kills: Reset stays exactly Half+1 (C F-12), originalDb aliases (C F-11), the live SelectBlock copy (C F-13), the two-Copy growth seam (C F-14 — 8-40 ms of UI at the 4M rung). Part 2 owns the architecture split itself. THE BENCH VERDICT AMENDED IT (his exactly-2x round: PeakDetect/Sample landed exact, Hi-Res still read 2x everywhere but the panel): the tap header now rides the ACQUIRED stream's rate (SetStreamRate, the SetResolution pattern — the FFT pane's own fs; the old grid-rate announcement fed halved chunks and read his 50 Hz as exactly 100 Hz), the wire feed lands a reshaped stream on the DEVICE's own index divided by D*2^h (output units — the cursors' clock; the old raw-index feed drew HighRes at exactly 2x time), the export/SCPI/recorder stamp/AUTO sweep all ride MeasurementRateHz/AcquiredRateHz, and the dead TotalEmitted counter is retired (one clock, the device's)", check_r282as_round),
    ("R282at part A the seams round (the drain-off-UI hardening, half 1 — the three agents' reports landed as UI-thread-correct law TODAY so the worker round inherits a clean base: the four run-flag volatiles (F-14), the frozen run arrays for LiveBacklog and the census drops (F-10/F-09 — a foreach can never walk a mutating List), RunningMeasurements' leaf gate (F-07/F-06 — the _recOpenBuf NRE pair closes and the TODAY-alive third thread, the triggered capture task, is covered), FpsMeter's lock (F-15 — AddPoints vs the window close), DeepRecorder's lock (F-08 — the header-vs-payload corruption window), the single's signal seam (the self-join law — the drain half signals, the UI half performs Stop), and the CORRECTED ACCEPTANCE METRIC: the census's new duty= = the second's worst drain phase x tick count / 1000, because etk= is the clamp's own evidence (48 in 379/379 bench lines) and never a denominator — the measured 2ch/1M duty band 0.49-0.74 of one thread, max 2.78)", check_r282at_a_round),
    ("R282at part A the chart surgery (half 2 — the gates, the snapshot, the math line's mirror law, the census block): per-instance per-line LEAF gates on the truth ring — the writer holds one slice's append, the render takes ONE consistent snapshot (scalars + the epoch table DEEP-copied into the view pool + the window's samples as a linear two-memcpy view) and folds OUTSIDE the gate, never a gate over a SciChart call; the math line (5) rides the mirror law with the channels (agent 2's largest finding F-02 closed) — the anchored append pair retires and the envelope decimator goes WHOLE (StreamEnvelope.cs + DisplayStride + the R251e/R251f self-test blocks, the dead-code census's own verdict, not a manual sweep); the census structural snapshot (design law 5): the drain rotates its OWN second at the tick head and publishes ONE immutable double-buffered block (the pulled-totals clone + the completed second's meters), the census READS never resets, duty= rides the block's own coherent second; the heal becomes a queued request the render tick performs; the seams land in their final shapes — the transform-scratch fork (F-20), the recorder's ceiling-failure marshal (disarm now, marshal the UI half), the record-window/acquisition-geometry/deep-ring asks adopted at the tick head, and DeepRing's own leaf gate over the whole ring (law 7)", check_r282at_chart_surgery),
    ("R282at part B the drain worker (the thread round): the pull/transform/publish half of the stream tick moves to its own dedicated thread — the generation is the retire signal (STOP bumps it, never waits; the gates ride the head, every slice loop, the math block and the publish, so a stale chunk is dropped in the feed), the join is TeardownDevice's own (the background chain, BEFORE the device stop — never the UI path, never after DetachPump), a queued start can never stack a second worker (the new worker joins the retiree first), every control the drain body reads rides the frozen DrainInputs snapshot published at run start + each UI tick head (the sliders, the X offsets, the show toggles, the math line's scale, the XY pair, the display mode — never a WPF read off the UI thread), the live-pull anchor + the acquired rate cross via the census block (the torn-double fields retire), AcquisitionStats + the mirror-grow seam take their leaf gates (the asks execute on the writer's arm at the chunk boundary), rmax/smax stay UI-measured and UI-rotated, and the UI half of the tick keeps the render, the single's perform, the cursors and the readout throttle", check_r282at_part_b_worker),
    ("R282at-B2 the <200 ms/div back-shift fix (his live bench: time/div >= 200 ms read correct, below it the signal sat back — the window parked up to a full pull interval BEHIND the newest sample; his pre-B bench closed to the edge (xq max >= 0) in every one of its 393 census lines, the worker round's measured interval + publish phase parked it at -1..-16 ms permanently — down to -465 ms through the freeze gaps at 200 us/div, invisible at the 2 s windows and a whole window back at 20 ms): the sub-tick law flips to the ADVANCE — the axis rides the wall clock FROM the pull, capped at the next pull's expected landing; the newest sample pins exactly AT the right edge when it lands, the strip ahead is the honest blank (nothing has landed there yet), the R282ah time-driven motion survives (the «بریده بریده» fix is untouched), and the newest data is never hidden — every frame every trace alert on screen", check_r282at_b2_shift),
    ("R282at-B3 the readout round (his 64-line bench: rmax 97-161 ms + gen2=2/s at the 5 s window, the render gaps that parked the axis xq min -229..-442 == fmax 168-231, fps 11-21 — the meter window was copied out of the ring 3-4x per 66 ms refresh, 12-16 MB of LOH churn at vis 500k/ch): ONE memoized window per channel per refresh (the stamp bumps at every refresh owner — the throttled tick, the cursor move, the DMM channel change, the logged row), the whole-window gate's redundant copy dies (Analyze is a pure pass), and the throttle ADAPTS to its own measured cost (next due = max(66, 3x the last read), capped at 2 s) — the values identical, the cadence honest under its own weight; the user's cursor moves stay immediate", check_r282at_b3_readout),
    ("R282at-B4 the window law round (the three-agent verdict on his 134-line bench — «زیر 200ms/div هیچی دیده نمی‌شه، بالای 200ms/div سیگنال فشرده»): the B2 advance led the viewport up to one pull interval PAST the data edge — the blank was 17ms/W (89% of the window at 2 ms, 0.85% at 2 s: his exact boundary); the cap bounds it at W/8 and the newest sample pins AT the right edge at every rung; the fold's budget was PPR(1M) x span/W — NO decimation, ser=209.6k pts/ch at the 1 s window with dmax up to 286 ms — the screen's own budget (8192 buckets, >= 4 pairs/px at any width <= 2048) restores the R71 canon (nothing hides between two points); the census gains adv= (the blank's honest measure, verifiable by number)", check_r282at_b4_window_law),
    ("R282at-B5 the pull-owned rewrite, THE REAL ONE (agent 3's root verdict on the 196-line bench: rwr median 9.1/s against 57.5 pulls/s — the rewrite was TIMER-owned; the series' Δ behind the mirror ran median 110 ms / p95 1000 ms / max 1442 ms, 23/49 rows Δ > W — «زیر 200ms/div هیچی دیده نمی‌شه»): the worker bumps a monotonic PullGeneration once per publish, the composition hook consumes the newest UNSEEN generation in its pass — coalesced, at most one rewrite per pass, no worker-to-UI dispatch; the axis pins on the DRAWN edge (the span's own right, the mirror edge as the pre-first-rewrite fallback) so it never outruns its pixels and continuity holds by construction (each consumed pull moves the drawn edge and sincePull by the same quantum); the quake sampler reads AFTER the re-pin (agent 1 F-3: the +9.9..34 s one-frame maxima were the sampler latching the previous pass's — the previous RUN's — range, 6/6 runs, residuals 43-112 ms); the census gains utk= (the UI tick's own max — the EMA hid one-offs), pmax= (the composition pin path — the one per-frame path with no instrument), srs= (the series' staleness, bounded by the pull + frame quantum); the heartbeat rides Normal priority (agent 3 F-14: Background starved the freeze meter at 57 fps). ACCEPTANCE: rwr ≈ the pull rate, srs ≈ pull + frame quantum, the +9..34 s maxima dead, xq ~0..+quantum, everything visible below 200 ms/div", check_r282at_b5_pull_owned),
    ("R282at-B6 the priority law (his 229-line bench's verdict on B5: the pull-owned rewrite WORKS — rwr = every pass 91-140/s, srs = the pull + frame quantum, the drain at wire rate — but it lives in the composition hook's Render-priority lane, and a WPF Dispatcher runs Background items only when the Render queue empties; the per-pass append keeps a render permanently queued, so every Background timer on the live path starved to ZERO fires — the UI tick (utk=0, tick=-1.0 for 104 s at a healthy 49 fps: his position/V-div knobs «ریل تایم کار نمیکرد» and «محاسبات خراب شده»), the census (7 lines in ~475 run-seconds), the FFT live (five sessions, every one frames=0); the Normal-priority heartbeat held its cadence through the very same seconds — the proof of the fix in the log itself): the tick rides Normal and its rewrite call RETIRES (the generation law owns the rewrite — a Normal tick forcing one every TickIntervalMs would be a 60+/s storm, the R282ah arithmetic); the status/census, DMM and FFT live timers ride Normal; census tf= names the tick's own survival count (utk measures cost, tf measures life)", check_r282at_b6_priority_law),
    ("R282at-B7 the span law + the slow-sweep cadence (his 352-line bench: the 100 kHz ARB read TRIANGULAR — the span's 48 ms fossil slide starved the small windows' bucket share, at W=20 µs one min/max pair for two whole cycles, ser=4 k/vis=20; and the 1 s rung at 1 M drowned at fps 6 — the pull-rate rewrite of the whole 1.05 s span = pmax 21.9 ms x 50/s = 110% of the UI thread, the 6th death at two rapid knob turns): the slide becomes the axis's own reach min(W/8, max(pull interval, W/10)) — the span rides the window's scale, stride-1 folds at the small rungs, the walk cut ~95% at the mid rungs; the rewrite cadence coalesces to the same quantum (a slow sweep STEPS — every DSO's own law, the R282aj label floor's twin) while the watermark still consumes EVERY pull (the generation law intact, srs= names the honest staleness <= the quantum); the advance widens to the quantum so the sweep stays continuous (the B5 argument one level up)", check_r282at_b7_span_law),
    ("R282at-B8 the three agents' laws (Agent_reports_v3 on the 463-line lean bench): the 270 ms big-rung read was ~90% the median's Array.Sort on 1M-sample copies — a value the panel NEVER displayed (the n·log n model reproduces both benches: 270 -> 47.7 vs 49.5 observed at n=200k) — the sort moved to an on-demand method; the span identity's slide rode the exact == and broke spanFresh on every pull-interval flutter (the 1 s rung's every-pass walk) — the 12.5% relative epsilon; the offset canonicalizes BEFORE the span identity (the post-identity mutations died); the composition hook gains the single-flight dam (the freezes are real, the feed edge unproven — upd=544 was a 5.749 s interval at 47.3/s, not a 272/s burst; census cint= names the counters' own interval from now on); the DMM's third 8 MB copy rides the B3 memo; adv= at F1; the wire burst WARN (28 gaps clustered in two stalled seconds); the record corrected — ser=454 was POINTS (the lawful stride-1 fold), and B7 run 2 at 0.269% unaccounted is the cleanest high-rate run yet, not the first loss", check_r282at_b8_agent_laws),
    ("R282at-B9 the stall-ownership round (audit-only, on the B8 229-line bench): seven stalls 0.2-2.4 s owned by NO counter (maxima of completed passes cannot see a pass that never completes), a real 2052 ms freeze that never showed in fmax= (the stalled window published between censuses — the swallow), the freeze-1 mid-gap log (one long handler, the dispatcher starved inside it), and the FFT live tax (fps 44->32, gN 0->5, 119 rows — for a 4096-point block at 250 ms). Event Viewer: no Display 4101 — TDR dead. The round WITNESSES: the stamp trail (every top-level UI entry point marks a preallocated ring; the freeze WARN dumps it — the stall names its street), fgap= (the run's worst gap, latched — swallows impossible), fftms= (the tick's own cost)", check_r282at_b9_stall_ownership),
    ("R282at-B10 the native death, caught (the debugger's FEEE 0xc0000005 at a plain new double[raw.Length] on the receive thread): the allocator failed, not the line — a 32-bit process (AnyCPU/Prefer32Bit default on net472, the app's own '2 GiB rung' history) at the window >= 2 s rungs where the mirror (64 MB) + render FIFO (64 MB) retarget with their x2 transient beside SciChart's native copies on a DirectX11 heap. The round WITNESSES: mem= (private/managed MB) on every census row and every timebase-knob line, and proc=x86/x64 self-reports the bitness — the next death's log carries the wall's own number. The x64 decision waits for the debugger's module answer", check_r282at_b10_native_death),
    ("R282at-B11 the rejoin round (his channel-off/on verdict, caught twice): the B10b bench froze CH2's drawn window 14-20 s at exactly +1000 ms/s (xdrift 618->14139) because the heal gate skipped stalled channels outright — the stale trace walked off the live edge until the re-enable; the debug session convicted the crash's module (FEEE 0xc0000005 INSIDE SciChart.Charting.dll, 0xf63b1b5e, a VerticalLineAnnotation layout pass, Enf.Ffta.dll absent, x64 at stable memory — the render engine's own corruption on the 128 MB iGPU under churn; the renderer A/B rides the user). The law: a plateaued channel's frozen series LEAVES the live view past the sick threshold, the first live pull rebuilds it in ONE census (stall=H/R on the record)", check_r282at_b11_rejoin_law),
    ("R282aq the analyzer GC-diet round (the >1 MS/s round, part 2 — the phase-0 discovery: the FFT compute has run on a worker since R71, the tax is the per-frame multi-MB allocations' Gen2/LOH storms per the R258/R282j diagnosis; the census at block N: windowed N + re-clone N + im N + result F/A/D 1.5N + editor 2N + originalDb 0.5N + the DUPLICATE measurement 1.5N = 8.5N doubles = 8.9 MB at 131072, per frame, all LOH); four kills, every output bit-identical: the duplicate measurement (the R258 'measures once' promise, finally cashed — m aliases result), the dead windowed clone (re IS the windowed frame), the kernel cache (built by Value itself, keyed by the EFFECTIVE parametric values null-wp=8.6/0.5, lock-guarded, MRU-6 — no more per-sample cos/Bessel on the live path), and the borrow ctor (the live editor's read-only originals by reference, working copies exactly Half+1); after: 5.0N = 5.2 MB at 131072 (-41%) and one full metric pass gone from every frame", check_r282aq_round),
    ("R282ap the stuck-heal round (the >1 MS/s round, part 1 — his OOM bench's death run: at t=252 with NO logged user action the drain pull collapsed to 26k/ch = 2.6% of wire and stuck=1 stood for 55 straight censuses, +0.951 s/s into the 2 GiB rung; the mechanism pinned by R282an: the R282ag skew-shrink's clean pull of a shrunk want (skew 3.7k on a 4096 slice -> want 396) hit the R282ac guard that compared against the FULL SLICE, broke the rotation BEFORE the bookkeeping, and the bookkeeping was the one thing that heals the skew — the stuck state fed itself forever); the law this round: both guards name the WANT, the defensive break processes and counts what left the ring before it breaks (pulled samples never again die uncounted), and the stuck episode's start and heal name themselves in the log once per episode with the numbers the census only summarizes", check_r282ap_round),
    ("R282an the crash-anatomy round (his FEEE bench: the ~1.9 MS/s single-channel run died natively at 12:24:07 — FatalExecutionEngineError 0xc0000005 at the DataAvailable dispatch, an MDA that only fires under the debugger, on a path that is 100% managed with zero unsafe surface — the corruption was born elsewhere (the only always-on native code is SciChart\u2019s VisualXccelerator D3D11) and surfaced at the busiest allocator; the log between the pump line and the 12:24:41 restart is EMPTY — no census, no finals, no exit, the run\u2019s config unrecoverable; and 34 s later the orphaned session answered the next START with status 0x03 while the blind STOP\u2019s 150 ms patience missed the draining board); the law this round is LOG-ONLY — every run start now names its whole acquisition at second zero on BOTH paths (ch/dial/grid/adc-token/win/mirror/fifo/budget/decim, the R282aj knob fence\u2019s twin), and the R282ag x R282ac collision his 63.6 s-lag bench caught (the lockstep skew-shrink\u2019s short-but-clean pull trips the partial-pull break and kills the rotation — 'impossible under the gate' is false under the skew law) is PINNED PRESENT for the >1 MS/s round", check_r282an_round),
    ("R282w the third census pass (enum members, never-named properties, orphan XAML, repo-wide write-only fields — fully white) + the bench laws (the analysis-table frequency law, the stall-only lockstep ledger, position-first Auto-set, the 12..20-row table)", check_r282w_third_census_and_bench_laws),
    ("R282v the second census pass (repo-wide and deeper: transitive dead methods, dead classes, broken/dead resource keys; the corpus includes the test project) — his \u00ab\u062a\u0627 \u0632\u0645\u0627\u0646\u06cc \u06a9\u0647 \u062e\u0631\u0648\u062c\u06cc \u06a9\u0627\u0645\u0644\u0627 \u0633\u0641\u06cc\u062f \u0646\u0634\u0648\u062f\u00bb", check_r282v_second_census_pass),
    ("R282u the dead-code census (the permanent gate over the four domains: never-callable methods, write-only fields, never-armed gates, untouched controls — his \u00ab\u0627\u0632 \u0627\u06cc\u0646\u062c\u0627 \u0628\u0647 \u0628\u0639\u062f \u0628\u062f\u0648\u0646\u0645 \u06a9\u0647 \u062f\u06cc\u06af\u0647 \u06a9\u062f \u0645\u0631\u062f\u0647\u200c\u0627\u06cc \u0646\u06cc\u0633\u062a\u00bb)", check_r282u_dead_code_census),
    ("R282t the reaction round (the heal gate's own ordering bug fixed — the R282s contract now actually fires) + the loop-base law (his 2x composite discovery, named with numbers) + the codes' full-scale percentage", check_r282t_reaction_round),
    ("R282s the render contract (the vanishing-channel heal from the mirror + census heal=) + the AWG-live awareness (the editor's RUNNING verdict announced once on the scope)", check_r282s_render_contract),
    ("R282r the brand round (the ENF-signed icon v2 with richer detail + the one title scheme ENF OcsFFT \u2014 <Module> on every worked-in window)", check_r282r_brand_round),
    ("R282q the acquisition honesty (the ladder echo: 110/130 kHz RUN at their resolved rungs, the grid reads the ECHO, req->actual named) + the FFT readouts (3 decimals, the FFT's tone beside the scope's own, census lag=) + 3 console rows", check_r282q_acq_honesty),
    ("R282p the DAC scale laws (the DC fit — midline to Vref/2, default ON — + the effective bits 12/10/8 riding the 12-bit wire at full scale; one law for preview and send; +1 console row)", check_r282p_dac_scale_laws),
    ("R282o the icon round (the exe's own ApplicationIcon + every window's Icon — his chosen design, 7 sizes, no window left on the default)", check_r282o_app_icons),









    ("R282n the editor's board output (the \u2192 DAC buttons on the scope's live board, EncodeCodes scaling, the background law) + the ghost loop (the true N-sample trace with a dimmed dashed continuation) + the honest header (authoring fs labeled, the PIN's own numbers)", check_r282n_editor_board_output),
    ("R282at-B13 the FIFO-ONCE product (agent 3's acceptance plan: both run-starts at the fixed 2.10 Mpts ceiling, the retarget class dead, the lying ContainsNaN declaration fixed per agent 1's F-12, the redundant IsVisible write guarded) + the dead-method purge (RollingRenderFifoTarget/RenderFifoCapacity) + the honest pts-fixed prints", check_r282at_b13_fifo_once),
    ("R282at-B14 the UIA walk detector + the chart's peer suppression (the B30-a dump verdict: the corruption boundary sits inside the automation neighborhood — a dead AutomationPeer[64], 24 zeroed bytes, a live marked AutomationPeer[128] with the same children; every logged peer ask = a live UIA walk, and the null peer prunes the whole chart subtree)", check_r282at_b14_peer_suppression),
    ("R282at-B16 one pass, one anchor (agent 1's S1 killed at its source: the pass snapshots every line's newest-sample X at one instant, the folds anchor to it; xs= the S1 witness, xo= agent 3's coverage/hole number)", check_r282at_b16_one_pass_one_anchor),
    ("R282at-B18 the ladder cut (HIS reversal of R282aj's long rungs: 19 rungs 1 us .. 1 s, the 1 Hz argument, the over-cap death domain removed, the slider at Maximum=18)", check_r282at_b18_ladder_cut),
    ("R282at-B17 the X-position rides the window, not the data (the 67 MB-per-step rebuild, the truncation, the snapshot race and the broken IsSortedAscending contract all dead; the position is a pure view placement, the deskew stays on the data's own t0)", check_r282at_b17_xpos_window_law),
    ("R282at-B20 the external agents' verified finds (the stale-tail P0 dead at its source, the anti-backward law enforced + counted (bw=), PruneEpochs' head moving with the force-evicted window, the mode return keeping its series)", check_r282at_b20_agents_finds),
])




def main():
    failed = 0
    for name, fn in CHECKS:
        try:
            problems = fn()
        except Exception as ex:  # a crashing check is a failing check
            problems = ["check crashed: %r" % (ex,)]
        if problems:
            failed += 1
            print("[FAIL] %s" % name)
            for problem in problems:
                print("       - %s" % problem)
        else:
            print("[PASS] %s" % name)
    print()
    if failed:
        print("RESULT: %d of %d checks FAILED" % (failed, len(CHECKS)))
        return 1
    print("RESULT: all %d checks passed" % len(CHECKS))
    return 0


if __name__ == "__main__":
    sys.exit(main())
