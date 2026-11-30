# -*- coding: utf-8 -*-
"""R708 - THE PROJECT GRAPH: one generated, machine-checked map of the whole system.

WHY THIS EXISTS
---------------
`docs/REPO_MAP.md` was written by hand and was true on the day it was
written. It says 269 `.cs` files and 185,779 lines; the tree holds 546
and 295,830. It says 260 mirrors; there are 432. A map that drifts is
worse than no map, because it is quoted with confidence.

So this file GENERATES the map, and `--check` fails the battery the day
the generated map stops matching the tree. Nobody has to remember to
update it. Nobody gets to edit the generated half by hand.

WHAT IT PRODUCES  (all under docs/project_graph/, all deterministic)
--------------------------------------------------------------------
    project_graph.json          nodes + edges + every extracted fact
    01_SYSTEM_MAP.md            hardware -> firmware -> wire -> host -> screen
    02_SOFTWARE_GRAPH.md        assemblies, their DAG, subsystems, types
    03_HARDWARE_GRAPH.md        MCU, clocks, memory, peripherals, pins
    04_INTERFACES_AND_FORMATS.md the wire ABI and the file formats
    05_VERIFICATION_MAP.md      mirrors, static checks, self-tests, batteries
    06_INVENTORY.md             every first-party file, by area

NOT generated, hand-owned, never touched by this script:
    README.md                   the contract
    MEMORY.md                   the laws an agent must know before editing
    GAPS_AND_DEBT.md            what the project does NOT have

DETERMINISM IS A HARD REQUIREMENT
---------------------------------
No timestamps, no commit ids, no dict iteration order, no absolute
paths in the output. Two runs on the same tree must produce byte-equal
files, or `--check` becomes noise and gets switched off, and then the
map drifts again - which is the exact failure this round repairs.

USAGE
-----
    python3 tools/build_project_graph.py              # write the docs
    python3 tools/build_project_graph.py --check      # exit 1 if stale
    python3 tools/build_project_graph.py --out DIR    # write elsewhere
    python3 tools/build_project_graph.py --json-only  # just the JSON, to stdout
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from collections import OrderedDict, defaultdict

GENERATOR = "tools/build_project_graph.py"
GENERATOR_VERSION = "1.0.0"          # bump when the OUTPUT SHAPE changes
OUT_DIR_DEFAULT = "docs/project_graph"

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

GENERATED_FILES = [
    "project_graph.json",
    "01_SYSTEM_MAP.md",
    "02_SOFTWARE_GRAPH.md",
    "03_HARDWARE_GRAPH.md",
    "04_INTERFACES_AND_FORMATS.md",
    "05_VERIFICATION_MAP.md",
    "06_INVENTORY.md",
]

BANNER = (
    "<!-- GENERATED FILE - DO NOT EDIT BY HAND.\n"
    "     Produced by {gen} (v{ver}).\n"
    "     Regenerate:  python3 {gen}\n"
    "     The battery check `check_r708_project_graph_fresh` fails if this\n"
    "     file stops matching the tree. Edit the generator, not the output. -->\n"
).format(gen=GENERATOR, ver=GENERATOR_VERSION)


# ---------------------------------------------------------------------------
# small helpers
# ---------------------------------------------------------------------------

def rel(path):
    return os.path.relpath(path, REPO).replace(os.sep, "/")


def read_text(path):
    """Read a source file whatever it is encoded in. Never raises."""
    try:
        with open(path, "rb") as fh:
            raw = fh.read()
    except (IOError, OSError):
        return ""
    for enc in ("utf-8-sig", "utf-8", "cp1252", "latin-1"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            continue
    return raw.decode("latin-1", "replace")


def line_count(path):
    try:
        with open(path, "rb") as fh:
            return fh.read().count(b"\n") + (0 if fh.tell() == 0 else 1) - 1 \
                if False else sum(1 for _ in open(path, "rb"))
    except (IOError, OSError):
        return 0


def git_tracked():
    """Tracked paths, sorted. Falls back to a walk when git is unavailable."""
    try:
        out = subprocess.check_output(
            ["git", "ls-files", "-z"], cwd=REPO, stderr=subprocess.DEVNULL)
        files = [p.decode("utf-8", "replace") for p in out.split(b"\0") if p]
        if files:
            return sorted(files)
    except Exception:
        pass
    files = []
    for root, dirs, names in os.walk(REPO):
        dirs[:] = [d for d in dirs if d not in (".git", "node_modules", "bin", "obj")]
        for n in names:
            files.append(rel(os.path.join(root, n)))
    return sorted(files)


TEXT_EXT = {
    ".cs", ".xaml", ".csproj", ".sln", ".c", ".h", ".py", ".md", ".txt",
    ".json", ".xml", ".yml", ".yaml", ".ld", ".ioc", ".bat", ".sh", ".ps1",
    ".template", ".config", ".props", ".targets", ".csv", ".svg", ".log",
}


def is_text(path):
    return os.path.splitext(path)[1].lower() in TEXT_EXT


def sha256_of(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


# ---------------------------------------------------------------------------
# 1. repository scale
# ---------------------------------------------------------------------------

# This generator writes into OUT_DIR_DEFAULT, and those files are tracked.
# Counting their LINES would make the graph measure its own output: every
# regeneration would change the JSON's size, which would change the docs
# line total, which would change the JSON again. It never converges, and
# `--check` would be permanently red. Files here are still COUNTED (adding
# one is a deliberate act and the count is stable); their lines are not.
SELF_PREFIX = OUT_DIR_DEFAULT + "/"

AREAS = [
    # (area id, human label, predicate on the repo-relative path)
    ("solution",  "Desktop solution (C# / WPF)", lambda p: p.startswith("OcsFFT_Solution/")),
    ("firmware",  "Embedded firmware (C99)",     lambda p: p.startswith("firmware/")),
    ("fft_lib",   "FFTA DSP library (C99, first-party)",
     lambda p: p.startswith("libs/FFT_lib/") and "/CMSIS-" not in p),
    ("vendor",    "Bundled native libraries (CMSIS-DSP, CMSIS-Core, AcqKernel)",
     lambda p: p.startswith("libs/")),
    ("tools",     "Verification tooling (Python + probes)", lambda p: p.startswith("tools/")),
    ("sdk",       "Python capture SDK",          lambda p: p.startswith("sdk/")),
    ("docs",      "Engineering documentation",   lambda p: p.startswith("docs/")),
    ("ci",        "Continuous integration",      lambda p: p.startswith(".github/")),
    ("root",      "Repository root",             lambda p: "/" not in p),
]


def scan_scale(files):
    rows = []
    seen = set()
    for area_id, label, pred in AREAS:
        paths = [p for p in files if pred(p) and p not in seen]
        seen.update(paths)
        text_paths = [p for p in paths if is_text(p)]
        lines = 0
        self_counted = 0
        for p in text_paths:
            if p.startswith(SELF_PREFIX):     # see SELF_PREFIX above
                self_counted += 1
                continue
            lines += line_count(os.path.join(REPO, p))
        ext = defaultdict(int)
        for p in paths:
            ext[os.path.splitext(p)[1].lower().lstrip(".") or "(none)"] += 1
        top = sorted(ext.items(), key=lambda kv: (-kv[1], kv[0]))[:6]
        rows.append(OrderedDict([
            ("id", area_id),
            ("label", label),
            ("files", len(paths)),
            ("text_files", len(text_paths)),
            ("lines", lines),
            ("lines_excluded_self", self_counted),
            ("top_extensions", [OrderedDict([("ext", e), ("files", n)]) for e, n in top]),
        ]))
    leftover = [p for p in files if p not in seen]
    if leftover:
        rows.append(OrderedDict([
            ("id", "other"), ("label", "Unclassified"),
            ("files", len(leftover)), ("text_files", 0), ("lines", 0),
            ("lines_excluded_self", 0),
            ("top_extensions", []),
        ]))
    return rows


# ---------------------------------------------------------------------------
# 2. the C# solution
# ---------------------------------------------------------------------------

RE_PROPERTY = re.compile(r"<(?P<k>TargetFrameworks?|LangVersion|RootNamespace|AssemblyName|"
                         r"OutputType|UseWPF|PlatformTarget|Version|AssemblyTitle)"
                         r"(?:\s[^>]*)?>(?P<v>[^<]*)</(?P=k)>")
RE_PROJREF = re.compile(r'<ProjectReference\s+Include="([^"]+)"')
RE_PKGREF = re.compile(r'<PackageReference\s+Include="([^"]+)"(?:[^>]*Version="([^"]+)")?')
RE_REF = re.compile(r'<Reference\s+Include="([^"]+)"')
RE_HINT = re.compile(r"<HintPath>([^<]+)</HintPath>")

RE_NS = re.compile(r"^\s*namespace\s+([A-Za-z_][\w.]*)", re.M)
RE_TYPE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?P<vis>public|internal)\s+"
    r"(?:(?:static|sealed|abstract|partial|unsafe|readonly|ref)\s+)*"
    r"(?P<kind>class|struct|interface|enum)\s+(?P<name>[A-Za-z_]\w*)", re.M)


def scan_solution(files):
    sln = [p for p in files if p.endswith(".sln")]
    projects = OrderedDict()
    for proj_path in sorted(p for p in files
                            if p.endswith(".csproj") and p.startswith("OcsFFT_Solution/")):
        text = read_text(os.path.join(REPO, proj_path))
        props = {}
        for m in RE_PROPERTY.finditer(text):
            props.setdefault(m.group("k"), []).append(m.group("v").strip())
        name = os.path.splitext(os.path.basename(proj_path))[0]
        proj_dir = os.path.dirname(proj_path)

        refs = []
        for m in RE_PROJREF.finditer(text):
            target = os.path.normpath(os.path.join(proj_dir, m.group(1).replace("\\", "/")))
            refs.append(os.path.splitext(os.path.basename(target))[0])
        pkgs = sorted({(m.group(1), m.group(2) or "") for m in RE_PKGREF.finditer(text)})
        asmrefs = sorted({m.group(1) for m in RE_REF.finditer(text)})
        hints = sorted({m.group(1).replace("\\", "/") for m in RE_HINT.finditer(text)})

        src = sorted(p for p in files
                     if p.startswith(proj_dir + "/") and p.endswith((".cs", ".xaml")))
        cs = [p for p in src if p.endswith(".cs")]
        xaml = [p for p in src if p.endswith(".xaml")]

        namespaces = set()
        types = defaultdict(list)
        file_rows = []
        total_lines = 0
        for p in cs:
            body = read_text(os.path.join(REPO, p))
            n = body.count("\n") + (1 if body and not body.endswith("\n") else 0)
            total_lines += n
            ns = RE_NS.findall(body)
            namespaces.update(ns)
            local = []
            for m in RE_TYPE.finditer(body):
                types[m.group("kind")].append(m.group("name"))
                local.append(m.group("name"))
            file_rows.append(OrderedDict([
                ("path", p),
                ("lines", n),
                ("namespace", sorted(set(ns))[0] if ns else ""),
                ("public_types", sorted(set(local))),
            ]))
        xaml_lines = 0
        for p in xaml:
            xaml_lines += line_count(os.path.join(REPO, p))

        projects[name] = OrderedDict([
            ("name", name),
            ("path", proj_path),
            ("assembly", (props.get("AssemblyName") or [name])[0]),
            ("root_namespace", (props.get("RootNamespace") or [""])[0]),
            ("output_type", (props.get("OutputType") or ["Library"])[0]),
            ("target_frameworks", sorted({tf for v in props.get("TargetFrameworks", []) +
                                          props.get("TargetFramework", [])
                                          for tf in v.split(";") if tf})),
            ("lang_version", sorted(set(props.get("LangVersion", [])))),
            ("uses_wpf", "true" in [v.lower() for v in props.get("UseWPF", [])]),
            ("platform_target", (props.get("PlatformTarget") or [""])[0]),
            ("version", (props.get("Version") or [""])[0]),
            ("title", (props.get("AssemblyTitle") or [""])[0]),
            ("project_references", sorted(set(refs))),
            ("package_references", [OrderedDict([("name", a), ("version", b)]) for a, b in pkgs]),
            ("framework_references", asmrefs),
            ("binary_references", hints),
            ("cs_files", len(cs)),
            ("cs_lines", total_lines),
            ("xaml_files", len(xaml)),
            ("xaml_lines", xaml_lines),
            ("namespaces", sorted(namespaces)),
            ("public_type_counts", OrderedDict(
                (k, len(set(v))) for k, v in sorted(types.items()))),
            ("files", sorted(file_rows, key=lambda r: r["path"])),
        ])
    return OrderedDict([("solution_files", sorted(sln)), ("projects", projects)])


def subsystems_of(project):
    """Roll a project's files up to one row per immediate source folder."""
    root = os.path.dirname(project["path"]) + "/"
    buckets = defaultdict(lambda: {"files": 0, "lines": 0, "types": 0})
    for row in project["files"]:
        tail = row["path"][len(root):]
        folder = tail.split("/")[0] if "/" in tail else "(root)"
        b = buckets[folder]
        b["files"] += 1
        b["lines"] += row["lines"]
        b["types"] += len(row["public_types"])
    out = []
    for folder in sorted(buckets):
        b = buckets[folder]
        out.append(OrderedDict([("folder", folder), ("files", b["files"]),
                                ("lines", b["lines"]), ("public_types", b["types"])]))
    return out


# ---------------------------------------------------------------------------
# 3. hardware: the Cube .ioc, the linker scripts
# ---------------------------------------------------------------------------

RE_PIN = re.compile(r"^(P[A-K]\d+(?:_C)?)\.(\w+)$")


def scan_hardware(files):
    hw = OrderedDict()

    ioc_paths = sorted(p for p in files if p.endswith(".ioc"))
    hw["cube_project"] = ioc_paths[0] if ioc_paths else ""
    kv = {}
    if ioc_paths:
        for line in read_text(os.path.join(REPO, ioc_paths[0])).splitlines():
            line = line.strip("\r\n").strip()
            if "=" in line and not line.startswith("#"):
                k, v = line.split("=", 1)
                kv[k.strip()] = v.strip()

    hw["mcu"] = OrderedDict([
        ("part", kv.get("Mcu.Name", "")),
        ("family", kv.get("Mcu.Family", "")),
        ("package", kv.get("Mcu.Package", "")),
        ("user_name", kv.get("Mcu.UserName", "")),
        ("core", "Cortex-M7" if kv.get("Mcu.IP0", "").startswith("ADC") or True else ""),
        ("pin_count", kv.get("Mcu.PinsNb", "")),
    ])

    clocks = []
    for k in sorted(kv):
        if k.startswith("RCC.") and k.endswith("Freq_Value"):
            label = k[len("RCC."):-len("Freq_Value")]
            try:
                hz = int(kv[k])
            except ValueError:
                continue
            clocks.append(OrderedDict([("domain", label), ("hz", hz)]))
    hw["clocks"] = sorted(clocks, key=lambda r: (-r["hz"], r["domain"]))

    periphs = sorted({v for k, v in kv.items()
                      if re.match(r"^Mcu\.IP\d+$", k) and v})
    hw["peripherals"] = periphs

    pins = {}
    for k, v in kv.items():
        m = RE_PIN.match(k)
        if not m:
            continue
        pin, attr = m.group(1), m.group(2)
        pins.setdefault(pin, {})[attr] = v
    pin_rows = []
    for pin in sorted(pins, key=lambda s: (s[1], int(re.sub(r"\D", "", s) or 0))):
        a = pins[pin]
        pin_rows.append(OrderedDict([
            ("pin", pin),
            ("signal", a.get("Signal", "")),
            ("label", a.get("GPIO_Label", "")),
            ("mode", a.get("Mode", a.get("GPIO_ModeDefaultOutputPP", ""))),
        ]))
    hw["pins"] = pin_rows

    groups = defaultdict(list)
    for row in pin_rows:
        sig = row["signal"] or "(unassigned)"
        fam = re.split(r"[_\d]", sig, 1)[0] or sig
        if sig.startswith("S_TIM") or sig.startswith("TIM"):
            fam = "TIM"
        groups[fam].append(row["pin"])
    hw["pin_groups"] = [OrderedDict([("family", f), ("count", len(v)),
                                     ("pins", sorted(v))])
                        for f, v in sorted(groups.items(), key=lambda kv2: (-len(kv2[1]), kv2[0]))]

    # memory regions, from the reference linker script the Cube project uses
    regions = []
    for ld in sorted(p for p in files if p.endswith(".ld")):
        body = read_text(os.path.join(REPO, ld))
        block = re.search(r"^MEMORY\s*\{(.*?)^\}", body, re.S | re.M)
        if not block:
            continue
        for m in re.finditer(
                r"^\s*(\w+)\s*\(([^)]*)\)\s*:\s*ORIGIN\s*=\s*(0x[0-9A-Fa-f]+)\s*,"
                r"\s*LENGTH\s*=\s*(\w+)", block.group(1), re.M):
            regions.append(OrderedDict([
                ("region", m.group(1)), ("attrs", m.group(2)),
                ("origin", m.group(3)), ("length", m.group(4)),
                ("declared_in", ld),
            ]))
    hw["memory_regions"] = regions
    hw["linker_fragments"] = sorted(
        p for p in files if p.endswith(".ld") and "/reference/" not in p)
    return hw


# ---------------------------------------------------------------------------
# 4. firmware units and the wire ABI
# ---------------------------------------------------------------------------

RE_CMD = re.compile(r"^#define\s+(ENF_CMD_[A-Z0-9_]+)\s+(0x[0-9A-Fa-f]+)", re.M)
RE_DEFINE_NUM = re.compile(
    r"^#define\s+{name}\s+\(?\s*((?:0x[0-9A-Fa-f]+|\d+)[uU]?[lL]?)\s*\)?\s*(?:/\*|//|$)")
RE_CFUNC = re.compile(
    r"^(?!#)(?P<sig>[A-Za-z_][\w \t\*]*?\b(?P<name>[A-Za-z_]\w*)\s*\([^;{]*\))\s*\{",
    re.M)


def c_define(path, name):
    body = read_text(os.path.join(REPO, path))
    rx = re.compile(RE_DEFINE_NUM.pattern.format(name=re.escape(name)), re.M)
    for i, line in enumerate(body.splitlines(), 1):
        m = rx.match(line)
        if m:
            return m.group(1), i
    return None, 0


def scan_firmware(files):
    fw = OrderedDict()
    units = []
    for p in sorted(x for x in files
                    if x.startswith("firmware/enf/") and x.endswith((".c", ".h"))
                    and "/reference/" not in x):
        body = read_text(os.path.join(REPO, p))
        funcs = sorted({m.group("name") for m in RE_CFUNC.finditer(body)
                        if m.group("name") not in ("if", "for", "while", "switch", "do",
                                                   "return", "sizeof")})
        head = ""
        m = re.search(r"/\*+\s*\n?\s*\*?\s*([^\n*][^\n]*)", body[:800])
        if m:
            head = m.group(1).strip().rstrip("*/").strip()
        units.append(OrderedDict([
            ("path", p),
            ("lines", body.count("\n") + (1 if body and not body.endswith("\n") else 0)),
            ("kind", "header" if p.endswith(".h") else "translation unit"),
            ("is_test", "/tests/" in p),
            ("functions", len(funcs)),
            ("summary", head[:180]),
        ]))
    fw["units"] = units

    # --- the command table, with the comment block above each #define
    enf_h = "firmware/enf/enf.h"
    body = read_text(os.path.join(REPO, enf_h))
    lines = body.splitlines()
    cmds = []
    for i, line in enumerate(lines):
        m = RE_CMD.match(line)
        if not m:
            continue
        note = ""
        tail = line.split(m.group(2), 1)[1]
        tm = re.search(r"/\*(.*?)\*/", tail)
        if tm:
            note = tm.group(1).strip()
        if not note:
            j, buf = i - 1, []
            while j >= 0 and (lines[j].lstrip().startswith(("/*", "*", "//"))
                              or lines[j].strip() == ""):
                if lines[j].strip() == "":
                    break
                buf.append(re.sub(r"^\s*(?:/\*+|\*+/?|//)\s?", "", lines[j]).strip())
                j -= 1
            note = " ".join(reversed([b for b in buf if b]))[:200]
        cmds.append(OrderedDict([
            ("name", m.group(1)),
            ("opcode", m.group(2)),
            ("line", i + 1),
            ("note", note),
        ]))
    fw["commands"] = sorted(cmds, key=lambda c: int(c["opcode"], 16))
    fw["command_header"] = enf_h

    # --- the profile slot table (decoded BY INDEX on the host)
    slots = []
    for m in re.finditer(r"^#define\s+(ENF_PROF_[A-Z0-9_]+)\s+(\d+)", body, re.M):
        slots.append(OrderedDict([("name", m.group(1)), ("index", int(m.group(2)))]))
    fw["profile_slots"] = sorted(slots, key=lambda s: (s["index"], s["name"]))
    return fw


# ---------------------------------------------------------------------------
# 5. the limit ladder - constants that drift, extracted from the source
# ---------------------------------------------------------------------------

RE_CS_CONST_TMPL = (
    r"\b(?:const|static\s+readonly)\s+[\w<>\[\]?]+\s+{name}\s*=\s*([^;]+);")


def cs_const(path, name):
    body = read_text(os.path.join(REPO, path))
    rx = re.compile(RE_CS_CONST_TMPL.format(name=re.escape(name)))
    for i, line in enumerate(body.splitlines(), 1):
        m = rx.search(line)
        if m:
            return re.sub(r"\s+", " ", m.group(1).strip()), i
    return None, 0


# (label, language, path, symbol, unit, what it governs)
LIMIT_PROBES = [
    ("ENF_MTU_PAYLOAD", "c", "firmware/enf/enf.h", "ENF_MTU_PAYLOAD",
     "bytes", "UDP payload ceiling - one datagram, never fragmented"),
    ("ENF_LOGIC_STREAM_MAX_PAIRS", "c", "firmware/enf/enf.h", "ENF_LOGIC_STREAM_MAX_PAIRS",
     "pairs", "LA stream slice, firmware side"),
    ("ENF_LOGIC_BLOCK_MAX_PAIRS", "c", "firmware/enf/enf.h", "ENF_LOGIC_BLOCK_MAX_PAIRS",
     "pairs", "LA block reply"),
    ("ENF_LOGIC_STREAM_READ_MAX_PAIRS", "c", "firmware/enf/enf.h",
     "ENF_LOGIC_STREAM_READ_MAX_PAIRS", "pairs", "LA stream read reply"),
    ("ENF_LOGIC_BLOCK_SCAN_MAX", "c", "firmware/enf/enf.h", "ENF_LOGIC_BLOCK_SCAN_MAX",
     "samples", "bounded scan inside one block"),
    ("ENF_LOGIC_POLL_MAX_BLOCKS", "c", "firmware/enf/enf.h", "ENF_LOGIC_POLL_MAX_BLOCKS",
     "blocks", "poll-mode drain budget"),
    ("LA_DIRECT_MAX_RATE", "c", "firmware/enf/enf_stm32_port.c", "LA_DIRECT_MAX_RATE",
     "samples/second",
     "MODE SWITCH: at or below -> direct path; strictly above -> FIFO path + hold-back"),

    ("LogicLaws.MinRateHz", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "MinRateHz", "Hz", "slowest legal LA rate"),
    ("LogicLaws.StandardMinRateHz", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs", "StandardMinRateHz",
     "Hz", "slowest rate in standard mode"),
    ("LogicLaws.MaxRateHz", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "MaxRateHz", "Hz", "fastest LA rate in standard mode"),
    ("LogicLaws.MaxPerfRateHz", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "MaxPerfRateHz", "Hz", "fastest LA rate in Max-Performance mode"),
    ("LogicLaws.TimerClockHz", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "TimerClockHz", "Hz", "the timer clock every LA divisor is solved against"),
    ("LogicLaws.MaxDepth", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "MaxDepth", "samples", "above this the acquisition switches to streaming"),
    ("LogicLaws.GroupLanes", "cs", "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "GroupLanes", "lanes", "lanes in one capture group"),
    ("LogicLaws.StreamSliceMaxSamples", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs", "StreamSliceMaxSamples",
     "samples", "host-side stream slice"),

    ("AutoResumeMaxSamples", "cs",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "AutoResumeMaxSamples", "samples",
     "a COUNT of samples - NOT the firmware's 2 MS/s rate switch"),
    ("LiveChartMaxTailSamples", "cs",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "LiveChartMaxTailSamples", "samples", "live chart tail window"),

    ("LaSessionFile.MaxLaWords", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs", "MaxLaWords",
     "words", "refusal ceiling for a session payload"),
    ("LaSessionFile.MaxHeaderBytes", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs", "MaxHeaderBytes",
     "bytes", "refusal ceiling for a session header"),
    ("LaSessionFile.PayloadChunkBytes", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs", "PayloadChunkBytes",
     "bytes", "streaming chunk size"),
]


def scan_limits():
    rows = []
    for label, lang, path, symbol, unit, why in LIMIT_PROBES:
        if not os.path.exists(os.path.join(REPO, path)):
            rows.append(OrderedDict([("label", label), ("value", None), ("unit", unit),
                                     ("site", path + ":?"), ("status", "FILE MISSING"),
                                     ("governs", why)]))
            continue
        value, line = (c_define(path, symbol) if lang == "c" else cs_const(path, symbol))
        rows.append(OrderedDict([
            ("label", label),
            ("value", value),
            ("unit", unit),
            ("site", "{}:{}".format(path, line) if line else path),
            ("status", "ok" if value is not None else "NOT FOUND"),
            ("governs", why),
        ]))
    return rows


def _num(text):
    """Best-effort numeric value of a C or C# constant expression."""
    if text is None:
        return None
    t = text.strip().rstrip("uUlL").replace("L", "").replace("l", "")
    t = t.replace("_", "")
    if re.fullmatch(r"[0-9 ()*+<>x a-fA-F-]+", t or ""):
        try:
            return int(eval(t, {"__builtins__": {}}, {}))   # noqa: S307 - literals only
        except Exception:
            return None
    return None


def scan_crosschecks(hardware, limits):
    """Facts that live on BOTH sides of a boundary and must agree.

    Each row is cheap. Together they are the only thing in this repository
    that compares a HOST constant with a HARDWARE one, which is exactly the
    kind of disagreement that produces a protocol-agnostic timing fault.
    """
    lim = {r["label"]: r for r in limits}
    val = {k: _num(v["value"]) for k, v in lim.items()}
    clk = {c["domain"]: c["hz"] for c in hardware.get("clocks", [])}
    rows = []

    def row(name, verdict, detail):
        rows.append(OrderedDict([("check", name), ("verdict", verdict),
                                 ("detail", detail)]))

    # 1. the host's timer clock vs what Cube says the timers run at
    host_tim = val.get("LogicLaws.TimerClockHz")
    cube_tim = clk.get("Tim2Output") or clk.get("Tim1Output")
    if host_tim and cube_tim:
        row("host TimerClockHz == Cube timer clock",
            "ok" if host_tim == cube_tim else "MISMATCH",
            "host {:,} Hz vs Cube {:,} Hz ({})".format(
                host_tim, cube_tim,
                "agree" if host_tim == cube_tim
                else "every solved LA divisor is wrong by this ratio"))

    # 2. do the rates the UI offers divide the timer clock exactly?
    if host_tim:
        bad = [r for r in (1000000, 2000000, 5000000, 10000000, 20000000)
               if host_tim % r]
        row("preset LA rates divide the timer clock exactly",
            "ok" if not bad else "INEXACT",
            "1/2/5/10/20 MS-s: " + ("all exact" if not bad else
                                    "inexact at " + ", ".join(str(b) for b in bad)))

    # 3. the two 2,000,000s - different quantities, same number
    rate = val.get("LA_DIRECT_MAX_RATE")
    count = val.get("AutoResumeMaxSamples")
    if rate and count:
        row("LA_DIRECT_MAX_RATE vs AutoResumeMaxSamples",
            "HAZARD" if rate == count else "ok",
            "both are {:,} but one is samples PER SECOND (firmware mode switch) "
            "and one is a COUNT of samples (host UI). One second of capture at "
            "any rate above the first crosses both at once.".format(rate)
            if rate == count else "different values, no ambiguity")

    # 4. the host offers rates the firmware handles on a different path
    for label in ("LogicLaws.MaxRateHz", "LogicLaws.MaxPerfRateHz"):
        v = val.get(label)
        if v and rate:
            row("{} vs LA_DIRECT_MAX_RATE".format(label),
                "INFO" if v > rate else "ok",
                "host offers up to {:,} S/s; firmware leaves the direct path "
                "strictly above {:,} S/s".format(v, rate))

    # 5. the firmware's own buffer inequality (it static-asserts this too)
    a = val.get("ENF_LOGIC_STREAM_READ_MAX_PAIRS")
    b = val.get("ENF_LOGIC_BLOCK_MAX_PAIRS")
    if a and b:
        row("STREAM_READ_MAX_PAIRS <= BLOCK_MAX_PAIRS",
            "ok" if a <= b else "VIOLATION",
            "{} <= {}".format(a, b))

    # 6. one stream slice must fit one datagram
    mtu = val.get("ENF_MTU_PAYLOAD")
    pairs = val.get("ENF_LOGIC_STREAM_MAX_PAIRS")
    if mtu and pairs:
        used = 12 + 3 + 7 + 17 + pairs * 4
        row("one LA stream slice fits one datagram",
            "ok" if used <= mtu else "OVERFLOW",
            "{} B of frame+payload vs {} B payload ceiling".format(used, mtu))

    # 7. streaming threshold vs the host-side slice
    depth = val.get("LogicLaws.MaxDepth")
    slice_ = val.get("LogicLaws.StreamSliceMaxSamples")
    if depth and slice_:
        row("MaxDepth / StreamSliceMaxSamples",
            "ok" if depth % slice_ == 0 else "INFO",
            "{:,} samples = {} slices of {:,}".format(
                depth, depth // slice_ if slice_ else 0, slice_))
    return rows


# ---------------------------------------------------------------------------
# 6. on-disk file formats
# ---------------------------------------------------------------------------

FORMAT_PROBES = [
    ("ENF logic-analyzer session", ".enfla",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs",
     ["Magic", "SchemaVersion", "SegmentedSchemaVersion"]),
    ("ENF unified capture", ".enfcap",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.Unified.cs",
     ["UnifiedMagic", "UnifiedSchemaVersion", "MaxUnifiedPayloadBytes"]),
    ("ENF capture (legacy)", ".enfcap",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs",
     ["Magic", "SchemaVersion"]),
]

RE_CS_STR_CONST = r'\bconst\s+string\s+{name}\s*=\s*"([^"]*)"'


def scan_formats(files):
    out = []
    for label, ext, path, symbols in FORMAT_PROBES:
        if not os.path.exists(os.path.join(REPO, path)):
            continue
        body = read_text(os.path.join(REPO, path))
        fields = []
        for sym in symbols:
            ms = re.search(RE_CS_STR_CONST.format(name=re.escape(sym)), body)
            if ms:
                fields.append(OrderedDict([("symbol", sym), ("value", '"%s"' % ms.group(1))]))
                continue
            v, _ = cs_const(path, sym)
            if v is not None:
                fields.append(OrderedDict([("symbol", sym), ("value", v)]))
        out.append(OrderedDict([
            ("format", label), ("extension", ext), ("writer", path), ("constants", fields),
        ]))
    readers = sorted(p for p in files if p.startswith("sdk/"))
    return OrderedDict([("formats", out), ("sdk_readers", readers)])


# ---------------------------------------------------------------------------
# 7. verification surface
# ---------------------------------------------------------------------------

def scan_verification(files):
    v = OrderedDict()
    mirrors = sorted(p for p in files
                     if p.startswith("tools/mirrors/") and p.endswith(".py"))
    v["mirror_files"] = len(mirrors)

    sc = "tools/static_checks.py"
    sc_body = read_text(os.path.join(REPO, sc))
    v["static_checks_file"] = sc
    v["static_check_functions"] = len(re.findall(r"^def check_", sc_body, re.M))
    named = set()
    for m in re.finditer(r"mirrors?[/\\]([A-Za-z0-9_]+\.py)", sc_body):
        named.add("tools/mirrors/" + m.group(1))
    for m in re.finditer(r'"(mirror_[A-Za-z0-9_]+)\.py"', sc_body):
        named.add("tools/mirrors/" + m.group(1) + ".py")
    v["mirrors_named_by_battery"] = len(named & set(mirrors))
    v["mirrors_named_by_nothing"] = len(set(mirrors) - named)
    v["wiring_measure"] = ("textual reference from tools/static_checks.py; the "
                           "authoritative wired/unwired/retired split comes from "
                           "running tools/mirror_coverage.py")

    st = [p for p in files if p.endswith("SelfTestCases.cs")]
    v["self_test_file"] = st[0] if st else ""
    if st:
        body = read_text(os.path.join(REPO, st[0]))
        v["self_test_lines"] = body.count("\n") + 1
        # The shape of this file: one static class per subject, each with a
        # Run() the harness calls, and Check(...) as the assertion. Counting
        # `Add("` found 26 and would have been published as the case count -
        # a number three orders of magnitude wrong. Count what is there.
        v["self_test_classes"] = len(re.findall(
            r"^\s+(?:public|internal)\s+static\s+(?:partial\s+)?class\s", body, re.M))
        v["self_test_entry_points"] = len(re.findall(
            r"^\s+public\s+static\s+void\s+Run\(", body, re.M))
        v["self_test_assertions"] = len(re.findall(r"\bCheck\(", body))

    v["firmware_batteries"] = sorted(
        p for p in files if p.startswith("firmware/enf/tests/") and p.endswith((".c", ".sh")))
    v["probe_projects"] = sorted(
        {p.split("/")[1] for p in files
         if p.startswith("tools/") and p.count("/") >= 2 and p.endswith(".csproj")})
    v["python_tools"] = sorted(
        p for p in files
        if p.startswith("tools/") and p.endswith(".py") and "/mirrors/" not in p)
    return v


# ---------------------------------------------------------------------------
# 8. libraries and docs
# ---------------------------------------------------------------------------

def scan_libs(files):
    """The FFT library keeps its OWN generated graph. Read it; do not re-derive
    numbers it already owns, or the two will disagree and both will be quoted."""
    out = OrderedDict()
    graph = "libs/FFT_lib/docs/library_graph.json"
    fft = OrderedDict([("path", "libs/FFT_lib")])
    gp = os.path.join(REPO, graph)
    if os.path.exists(gp):
        try:
            data = json.loads(read_text(gp))
        except ValueError:
            data = {}
        fft["own_graph"] = graph
        fft["own_counts"] = OrderedDict(sorted((data.get("counts") or {}).items()))
        fft["modules"] = len(data.get("modules") or {})
        fft["functions_indexed"] = len(data.get("function_index") or {})
        fft["example_programs"] = len(data.get("examples") or [])
        fft["known_inconsistencies"] = data.get("known_inconsistencies") or []
    fft["headers"] = len([p for p in files if p.startswith("libs/FFT_lib/include/")
                          and p.endswith(".h")])
    fft["sources"] = len([p for p in files if p.startswith("libs/FFT_lib/src/")
                          and p.endswith(".c")])
    for folder in ("platform", "backends", "glue", "examples", "tools", "tests"):
        fft[folder + "_files"] = len(
            [p for p in files if p.startswith("libs/FFT_lib/%s/" % folder)])
    fft["docs"] = sorted(p for p in files
                         if p.startswith("libs/FFT_lib/docs/") and p.endswith(".md"))
    out["fft_lib"] = fft

    vendor = defaultdict(int)
    for p in files:
        if not p.startswith("libs/"):
            continue
        parts = p.split("/")
        if p.startswith("libs/FFT_lib/CMSIS-"):
            vendor[parts[2]] += 1
        elif not p.startswith("libs/FFT_lib/"):
            vendor[parts[1]] += 1
    out["vendored"] = [OrderedDict([("name", k), ("files", v)])
                       for k, v in sorted(vendor.items())]
    return out


DOC_FAMILIES = [
    ("ledgers", ("OPTIMIZATION_LEDGER.md", "TASK_LEDGER.md", "SESSION_LOG.md",
                 "ROADMAP.md", "PROGRESS_TABLE.md", "ledger.json")),
    ("architecture", ("ARCHITECTURE.md", "REPO_MAP.md", "BUILD.md",
                      "CAPTURE_FORMATS.md", "HW_PROTOCOLS.md", "HARDWARE_EPOCH.md")),
]


def scan_docs(files):
    docs = [p for p in files if p.startswith("docs/")]
    fam = OrderedDict()
    claimed = set()
    for name, members in DOC_FAMILIES:
        hit = sorted("docs/" + m for m in members if "docs/" + m in docs)
        claimed.update(hit)
        fam[name] = hit
    prefix = defaultdict(int)
    for p in docs:
        base = os.path.basename(p)
        key = re.split(r"[_\-.]", base)[0] if "/" not in p[len("docs/"):] else p.split("/")[1]
        prefix[key] += 1
    fam["audit_prompts"] = sorted(p for p in docs if p.startswith("docs/audit_prompts/"))
    fam["reports"] = sorted(p for p in docs if p.startswith("docs/reports/"))
    return OrderedDict([
        ("total", len(docs)),
        ("families", fam),
        ("largest_groups", [OrderedDict([("group", k), ("files", v)])
                            for k, v in sorted(prefix.items(),
                                               key=lambda kv: (-kv[1], kv[0]))[:12]]),
    ])


# ---------------------------------------------------------------------------
# 9. the graph itself: nodes and edges
# ---------------------------------------------------------------------------

def build_graph(data):
    nodes, edges = [], []

    def node(nid, kind, label, **attrs):
        row = OrderedDict([("id", nid), ("kind", kind), ("label", label)])
        for k in sorted(attrs):
            row[k] = attrs[k]
        nodes.append(row)

    def edge(src, dst, kind, note=""):
        edges.append(OrderedDict([("from", src), ("to", dst),
                                  ("kind", kind), ("note", note)]))

    # --- layers (the spine of the system)
    layers = [
        ("layer.hardware", "Hardware", "STM32H743 board, analog + digital front end"),
        ("layer.firmware", "Firmware", "portable C99 ENF core + STM32 port"),
        ("layer.wire", "Wire", "ENF-CTL command frames and ENF-STREAM datagrams"),
        ("layer.transport", "Transport", "host-side serial/UDP, frame codec"),
        ("layer.core", "Core", "models, DSP, decoders, acquisition and file/stream I/O - no WPF UI"),
        ("layer.charting", "Charting", "chart engine boundary"),
        ("layer.app", "App", "WPF workbench shell"),
        ("layer.verification", "Verification", "mirrors, static battery, self-tests"),
    ]
    for nid, label, note in layers:
        node(nid, "layer", label, note=note)
    spine = [l[0] for l in layers[:7]]
    for a, b in zip(spine, spine[1:]):
        edge(a, b, "feeds")

    # --- hardware
    hw = data["hardware"]
    if hw["mcu"]["part"]:
        node("hw.mcu", "mcu", hw["mcu"]["part"],
             family=hw["mcu"]["family"], cube_project=hw["cube_project"])
        edge("layer.hardware", "hw.mcu", "contains")
    for p in hw["peripherals"]:
        nid = "hw.periph." + p.lower()
        node(nid, "peripheral", p)
        edge("hw.mcu", nid, "hosts")
    for r in hw["memory_regions"]:
        nid = "hw.mem." + r["region"].lower()
        if any(n["id"] == nid for n in nodes):
            continue
        node(nid, "memory", r["region"], origin=r["origin"], length=r["length"])
        edge("hw.mcu", nid, "addresses")

    # --- firmware units
    for u in data["firmware"]["units"]:
        if u["is_test"]:
            continue
        nid = "fw." + os.path.basename(u["path"]).replace(".", "_")
        node(nid, "firmware_unit", os.path.basename(u["path"]),
             path=u["path"], lines=u["lines"], functions=u["functions"])
        edge("layer.firmware", nid, "contains")

    # --- wire commands
    for c in data["firmware"]["commands"]:
        nid = "wire.cmd." + c["opcode"]
        node(nid, "command", c["name"], opcode=c["opcode"])
        edge("layer.wire", nid, "carries")

    # --- assemblies
    projects = data["solution"]["projects"]
    layer_of = {
        "OcsFFT.Core": "layer.core",
        "OcsFFT.Transport": "layer.transport",
        "OcsFFT.Charting": "layer.charting",
        "OcsFFT.Charting.Native": "layer.charting",
        "OcsFFT.App": "layer.app",
        "OcsFFT.Licensing": "layer.core",
        "OcsFFT.Core.Tests": "layer.verification",
    }
    for name, p in projects.items():
        nid = "asm." + name
        node(nid, "assembly", name,
             path=p["path"], target_frameworks=p["target_frameworks"],
             lang_version=p["lang_version"], cs_files=p["cs_files"],
             cs_lines=p["cs_lines"], output_type=p["output_type"])
        edge(layer_of.get(name, "layer.core"), nid, "contains")
    for name, p in projects.items():
        for ref in p["project_references"]:
            if ref in projects:
                edge("asm." + name, "asm." + ref, "references")
        for b in p["binary_references"]:
            bid = "ext." + os.path.basename(b).replace(".dll", "").lower()
            if not any(n["id"] == bid for n in nodes):
                node(bid, "external_binary", os.path.basename(b))
            edge("asm." + name, bid, "references")

    # --- subsystems of the two biggest assemblies
    for name in ("OcsFFT.Core", "OcsFFT.App", "OcsFFT.Transport",
                 "OcsFFT.Charting", "OcsFFT.Charting.Native"):
        if name not in projects:
            continue
        for sub in subsystems_of(projects[name]):
            if sub["files"] < 2:
                continue
            nid = "sub.{}.{}".format(name, sub["folder"]).replace("(root)", "root")
            node(nid, "subsystem", "{} / {}".format(name, sub["folder"]),
                 files=sub["files"], lines=sub["lines"], public_types=sub["public_types"])
            edge("asm." + name, nid, "contains")

    # --- formats
    for f in data["formats"]["formats"]:
        nid = "fmt." + f["extension"].strip(".") + "." + os.path.basename(f["writer"])
        node(nid, "format", f["format"], extension=f["extension"], writer=f["writer"])
        edge("layer.core", nid, "writes")

    # --- verification
    ver = data["verification"]
    node("gate.mirrors", "gate", "mirror corpus", files=ver["mirror_files"],
         wired=ver["mirrors_named_by_battery"], unwired=ver["mirrors_named_by_nothing"])
    node("gate.static_battery", "gate", "static battery",
         checks=ver["static_check_functions"], path=ver["static_checks_file"])
    node("gate.self_test", "gate", "in-product self-test", path=ver.get("self_test_file", ""))
    node("gate.firmware", "gate", "firmware batteries",
         files=len(ver["firmware_batteries"]))
    for g in ("gate.mirrors", "gate.static_battery", "gate.self_test", "gate.firmware"):
        edge("layer.verification", g, "contains")
    edge("gate.static_battery", "gate.mirrors", "executes")
    edge("gate.firmware", "layer.firmware", "verifies")
    edge("gate.self_test", "asm.OcsFFT.Core", "verifies")

    return OrderedDict([("nodes", nodes), ("edges", edges)])


# ---------------------------------------------------------------------------
# 10. assemble everything
# ---------------------------------------------------------------------------

def collect():
    files = git_tracked()
    data = OrderedDict()
    data["schema"] = "enf.project_graph/1"
    data["generator"] = GENERATOR
    data["generator_version"] = GENERATOR_VERSION
    data["scale"] = scan_scale(files)
    data["solution"] = scan_solution(files)
    data["hardware"] = scan_hardware(files)
    data["firmware"] = scan_firmware(files)
    data["limits"] = scan_limits()
    data["cross_checks"] = scan_crosschecks(data["hardware"], data["limits"])
    data["formats"] = scan_formats(files)
    data["verification"] = scan_verification(files)
    data["libraries"] = scan_libs(files)
    data["docs"] = scan_docs(files)
    data["graph"] = build_graph(data)
    data["totals"] = OrderedDict([
        ("tracked_files", len(files)),
        ("nodes", len(data["graph"]["nodes"])),
        ("edges", len(data["graph"]["edges"])),
    ])
    return data


# ---------------------------------------------------------------------------
# 11. markdown renderers
# ---------------------------------------------------------------------------

def md_table(headers, rows, align=None):
    align = align or ["---"] * len(headers)
    out = ["| " + " | ".join(headers) + " |", "|" + "|".join(align) + "|"]
    for r in rows:
        out.append("| " + " | ".join("" if c is None else str(c) for c in r) + " |")
    return "\n".join(out)


def fmt_hz(hz):
    if hz >= 1000000 and hz % 1000000 == 0:
        return "{} MHz".format(hz // 1000000)
    if hz >= 1000 and hz % 1000 == 0:
        return "{} kHz".format(hz // 1000)
    return "{} Hz".format(hz)


def render_system_map(d):
    projects = d["solution"]["projects"]
    hw = d["hardware"]
    cmds = d["firmware"]["commands"]
    ver = d["verification"]
    scale = {r["id"]: r for r in d["scale"]}

    dag = []
    for name in sorted(projects):
        refs = [r for r in projects[name]["project_references"] if r in projects]
        dag.append((name, ", ".join(refs) if refs else "-"))

    out = [BANNER, "# ENF OcsFFT - System Map",
           "",
           "One picture of the whole product: a bench instrument whose hardware,",
           "firmware, desktop application and verification suite all live in this",
           "repository. Every number on this page is read out of the tree by",
           "`{}`.".format(GENERATOR),
           "",
           "## 1. The spine",
           "",
           "```text",
           "  probe tip",
           "      |",
           "      v",
           "  [ HARDWARE ]      {} - {} peripherals, {} assigned pins".format(
               hw["mcu"]["part"] or "(no Cube project found)",
               len(hw["peripherals"]), len(hw["pins"])),
           "      |             analog front end, digital lanes, DAC/PWM out",
           "      v",
           "  [ FIRMWARE ]      {} .c / {} .h (non-test), portable C99 core + STM32 port".format(
               len([u for u in d["firmware"]["units"]
                    if u["kind"] == "translation unit" and not u["is_test"]]),
               len([u for u in d["firmware"]["units"]
                    if u["kind"] == "header" and not u["is_test"]])),
           "      |",
           "      v",
           "  [ WIRE ]          ENF-CTL: {} commands over a 12-byte framed packet".format(len(cmds)),
           "      |             ENF-STREAM: UDP datagrams, payload ceiling in 04_",
           "      v",
           "  [ TRANSPORT ]     OcsFFT.Transport - serial and board transport components",
           "      |",
           "      v",
           "  [ CORE ]          OcsFFT.Core - DSP, decoders, acquisition, capture files. No WPF UI.",
           "      |",
           "      v",
           "  [ CHARTING ]      OcsFFT.Charting and native controls - display components",
           "      |",
           "      v",
           "  [ APP ]           OcsFFT.App - the WPF workbench, {} views".format(
               projects.get("OcsFFT.App", {}).get("xaml_files", 0)),
           "```",
           "",
           "This is an approximate structural map, not proof of runtime wiring or",
           "hardware throughput. Live acquisition uses PlanarLiveSession and",
           "PlanarAcquisitionStore; see [the acquisition handoff](../ACQUISITION_HANDOFF_FA.md).",
           "",
           "## 2. Scale, measured",
           "",
           md_table(["Area", "Tracked files", "Lines", "Largest extensions"],
                    [[r["label"], "{:,}".format(r["files"]), "{:,}".format(r["lines"]),
                      ", ".join("{} x{}".format(e["ext"], e["files"])
                                for e in r["top_extensions"][:4])]
                     for r in d["scale"]],
                    ["---", "---:", "---:", "---"]),
           "",
           "**Total tracked files: {:,}.**".format(d["totals"]["tracked_files"]),
           "",
           "> Line counts exclude the {} files this generator writes into".format(
               sum(r.get("lines_excluded_self", 0) for r in d["scale"])),
           "> `{}/`. A map that measures its own output never".format(OUT_DIR_DEFAULT),
           "> converges: the JSON's size would feed the docs total, which would",
           "> change the JSON. The files are still counted; their lines are not.",
           "",
           "## 3. Assembly dependency DAG",
           "",
           md_table(["Assembly", "References"], dag),
           "",
           "No cycle may exist in that table. `OcsFFT.Core` references nothing",
           "in-solution by design: it is the layer every other assembly is allowed",
           "to depend on, and the layer that may depend on nobody.",
           "",
           "## 4. Where the verification lives",
           "",
           md_table(["Gate", "Size", "What it proves"],
                    [["mirror corpus (`tools/mirrors/`)",
                      "{} files, {} named by the battery".format(
                          ver["mirror_files"], ver["mirrors_named_by_battery"]),
                      "one executable spec per shipped round"],
                     ["static battery (`tools/static_checks.py`)",
                      "{} checks".format(ver["static_check_functions"]),
                      "structural laws over the tree; runs the wired mirrors"],
                     ["in-product self-test",
                      os.path.basename(ver.get("self_test_file", "") or "-"),
                      "runs on the real build, against golden captures"],
                     ["firmware batteries (`firmware/enf/tests/`)",
                      "{} files".format(len(ver["firmware_batteries"])),
                      "the C core compiled and run on the host"]]),
           "",
           "## 5. Reading order for a new agent",
           "",
           "1. `MEMORY.md` - the laws. Read before editing anything.",
           "2. This file - where the pieces are.",
           "3. `02_SOFTWARE_GRAPH.md` or `03_HARDWARE_GRAPH.md` - your half.",
           "4. `04_INTERFACES_AND_FORMATS.md` - whenever you cross a boundary.",
           "5. `05_VERIFICATION_MAP.md` - before you claim something works.",
           "6. `GAPS_AND_DEBT.md` - what is known missing, so you do not re-report it.",
           ""]
    return "\n".join(out)


def render_software(d):
    projects = d["solution"]["projects"]
    out = [BANNER, "# Software Graph", "",
           "Every assembly, what it targets, what it depends on, and what is inside it.",
           ""]

    out += ["## 1. Assemblies", "",
            md_table(["Assembly", "Output", "Targets", "Lang", "C# files", "C# lines",
                      "XAML", "Public types"],
                     [[p["name"], p["output_type"],
                       ", ".join(p["target_frameworks"]) or "-",
                       ", ".join(p["lang_version"]) or "(default)",
                       "{:,}".format(p["cs_files"]), "{:,}".format(p["cs_lines"]),
                       p["xaml_files"],
                       sum(p["public_type_counts"].values())]
                      for _, p in sorted(projects.items())],
                     ["---", "---", "---", "---", "---:", "---:", "---:", "---:"]),
            ""]

    out += ["## 2. Dependencies", ""]
    for name, p in sorted(projects.items()):
        deps = p["project_references"] or ["(none)"]
        pkgs = ["{}{}".format(q["name"], " " + q["version"] if q["version"] else "")
                for q in p["package_references"]] or ["(none)"]
        # one HintPath per target framework is normal; show each dll once
        bins = sorted({os.path.basename(b) for b in p["binary_references"]}) \
            or ["(none)"]
        out += ["### {}".format(name), "",
                "- project references: {}".format(", ".join(deps)),
                "- NuGet packages: {}".format(", ".join(pkgs)),
                "- binary references: {}".format(", ".join(bins)),
                "- framework references: {}".format(
                    ", ".join(p["framework_references"]) or "(none)"),
                ""]

    out += ["## 3. Subsystems", "",
            "One row per source folder, so a change can be located before it is made.",
            ""]
    for name in sorted(projects):
        subs = subsystems_of(projects[name])
        if not subs:
            continue
        out += ["### {}".format(name), "",
                md_table(["Folder", "Files", "Lines", "Public types"],
                         [[s["folder"], s["files"], "{:,}".format(s["lines"]),
                           s["public_types"]] for s in subs],
                         ["---", "---:", "---:", "---:"]),
                ""]

    out += ["## 4. The twenty largest source files", "",
            "Size is not a defect, but every one of these is a place where a change",
            "is hard to review, and the top of this list has historically been where",
            "defects hid longest.", ""]
    allrows = []
    for name, p in projects.items():
        for f in p["files"]:
            allrows.append((f["lines"], f["path"], name))
    allrows.sort(key=lambda r: (-r[0], r[1]))
    out += [md_table(["Lines", "File", "Assembly"],
                     [["{:,}".format(n), p, a] for n, p, a in allrows[:20]],
                     ["---:", "---", "---"]), ""]

    out += ["## 5. Namespaces", ""]
    for name, p in sorted(projects.items()):
        if not p["namespaces"]:
            continue
        out += ["- **{}** ({}): `{}`".format(
            name, len(p["namespaces"]), "`, `".join(p["namespaces"][:14]) +
            ("`, ..." if len(p["namespaces"]) > 14 else ""))]
    out += [""]
    return "\n".join(out)


def render_hardware(d):
    hw = d["hardware"]
    out = [BANNER, "# Hardware Graph", "",
           "The board as the repository describes it. Everything here is extracted",
           "from `{}` and the linker scripts - not from".format(
               hw["cube_project"] or "(no Cube project found)"),
           "memory, and not from a datasheet.", ""]

    out += ["## 1. The part", "",
            md_table(["Field", "Value"],
                     [["Part", hw["mcu"]["part"] or "-"],
                      ["Family", hw["mcu"]["family"] or "-"],
                      ["Cube project", hw["cube_project"] or "-"],
                      ["Peripherals configured", len(hw["peripherals"])],
                      ["Pins assigned", len(hw["pins"])]]),
            ""]

    key_domains = ["CpuClock", "Cortex", "AXIClock", "AHB12", "AHB4", "HCLK",
                   "APB1", "APB2", "APB3", "APB4", "Tim1Output", "Tim2Output",
                   "ADC", "FMC", "MCO2Pin"]
    byname = {c["domain"]: c["hz"] for c in hw["clocks"]}
    out += ["## 2. Clock tree", "",
            "Cube reports a frequency for every peripheral domain whether or not",
            "the peripheral is enabled. These are the ones this design uses:", "",
            md_table(["Domain", "Frequency", "Why it matters here"],
                     [[k, fmt_hz(byname[k]), note] for k, note in [
                         ("CpuClock", "Cortex-M7 core"),
                         ("AXIClock", "AXI / D1 bus matrix"),
                         ("AHB12", "DMA1 / DMA2 reach the peripherals on this"),
                         ("APB1", "TIM2-TIM7, TIM12-TIM14"),
                         ("APB2", "TIM1, TIM8, TIM15-TIM17, USART1"),
                         ("Tim1Output", "APB2 timer clock - LA / PWM divisors"),
                         ("Tim2Output", "APB1 timer clock - LA / PWM divisors"),
                         ("ADC", "analog front end"),
                         ("FMC", "external SDRAM"),
                     ] if k in byname],
                     ["---", "---:", "---"]),
            "",
            "**The timer output clock is the number every Logic Analyzer divisor is",
            "solved against.** The host carries its own copy of it as",
            "`LogicLaws.TimerClockHz`; see the cross-check table in",
            "`04_INTERFACES_AND_FORMATS.md`, which compares the two.",
            "",
            "<details><summary>All {} domains Cube reports</summary>".format(
                len(hw["clocks"])),
            "",
            md_table(["Domain", "Frequency"],
                     [[c["domain"], fmt_hz(c["hz"])] for c in hw["clocks"]],
                     ["---", "---:"]),
            "",
            "</details>",
            ""]

    out += ["## 3. Memory map", "",
            md_table(["Region", "Attributes", "Origin", "Length", "Declared in"],
                     [[r["region"], r["attrs"], r["origin"], r["length"], r["declared_in"]]
                      for r in hw["memory_regions"]]) if hw["memory_regions"]
            else "_No `MEMORY { ... }` block found in any tracked linker script._",
            "",
            "Paste-in linker fragments this repository owns (it never edits your Cube files):",
            ""]
    out += ["- `{}`".format(p) for p in hw["linker_fragments"]] or ["- (none)"]
    out += [""]

    out += ["## 4. Peripherals configured in Cube", "",
            ", ".join("`{}`".format(p) for p in hw["peripherals"]) or "-",
            ""]

    out += ["## 5. Pin map", "",
            "{} pins carry an assigned signal.".format(len(hw["pins"])), "",
            md_table(["Family", "Pins", "Which"],
                     [[g["family"], g["count"], " ".join(g["pins"])]
                      for g in hw["pin_groups"]],
                     ["---", "---:", "---"]),
            "",
            "### Full assignment", "",
            md_table(["Pin", "Signal", "Label"],
                     [[p["pin"], p["signal"] or "-", p["label"] or ""]
                      for p in hw["pins"]]),
            ""]
    return "\n".join(out)


def render_interfaces(d):
    cmds = d["firmware"]["commands"]
    slots = d["firmware"]["profile_slots"]
    out = [BANNER, "# Interfaces, ABI and File Formats", "",
           "Everything that crosses a boundary. Change anything on this page and",
           "you have changed a contract that something on the other side believes.",
           ""]

    out += ["## 1. ENF-CTL command table", "",
            "Declared in `{}`. Opcode order, which is also the order they were added.".format(
                d["firmware"]["command_header"]), "",
            md_table(["Opcode", "Command", "Notes"],
                     [[c["opcode"], "`{}`".format(c["name"]), c["note"][:150]]
                      for c in cmds]),
            ""]

    if slots:
        out += ["## 2. Profile slots", "",
                "The board's own cycle table. **Decoded BY INDEX on the host** - the",
                "index is the ABI, the name is a comment.", "",
                md_table(["Index", "Name"],
                         [[s["index"], "`{}`".format(s["name"])] for s in slots],
                         ["---:", "---"]),
                ""]

    out += ["## 3. Limits and thresholds, extracted from source", "",
            "These are the numbers that have drifted before. Each is read out of the",
            "file named beside it every time this page is generated.", "",
            md_table(["Constant", "Value", "Unit", "Site", "Governs"],
                     [[ "`{}`".format(r["label"]),
                        "**{}**".format(r["value"]) if r["value"] is not None
                        else "_{}_".format(r["status"]),
                        r["unit"], "`{}`".format(r["site"]), r["governs"]]
                      for r in d["limits"]]),
            "",
            "> Two constants in this table are both 2,000,000 and they are **different",
            "> quantities**: one is samples per second in the firmware, one is a count",
            "> of samples in the host UI. Conflating them has already cost time.",
            ""]

    verdicts = d.get("cross_checks", [])
    if verdicts:
        out += ["## 4. Cross-checks between the two sides", "",
                "Facts that exist on BOTH sides of a boundary and must agree. This",
                "is the only place in the repository that compares a host constant",
                "with a hardware one.", "",
                md_table(["Check", "Verdict", "Detail"],
                         [[c["check"],
                           "**{}**".format(c["verdict"]) if c["verdict"] != "ok"
                           else "ok",
                           c["detail"]] for c in verdicts]),
                "",
                "`HAZARD` and `INFO` are not failures - they are shapes a reader",
                "must know about. `MISMATCH`, `VIOLATION` and `OVERFLOW` are.",
                ""]

    out += ["## 5. On-disk formats", ""]
    for f in d["formats"]["formats"]:
        out += ["### {} (`{}`)".format(f["format"], f["extension"]), "",
                "Writer: `{}`".format(f["writer"]), ""]
        if f["constants"]:
            out += [md_table(["Symbol", "Value"],
                             [["`{}`".format(c["symbol"]), "`{}`".format(c["value"])]
                              for c in f["constants"]]), ""]
    if d["formats"]["sdk_readers"]:
        out += ["### Independent readers", "",
                "A second implementation is the only thing that keeps a format honest:",
                ""]
        out += ["- `{}`".format(p) for p in d["formats"]["sdk_readers"]]
        out += [""]
    return "\n".join(out)


def render_verification(d):
    v = d["verification"]
    out = [BANNER, "# Verification Map", "",
           "What proves this product works, and how to run each part.", ""]

    out += ["## 1. The gates", "",
            md_table(["Gate", "Command", "Size"],
                     [["Static battery", "`python3 tools/static_checks.py`",
                       "{} checks".format(v["static_check_functions"])],
                      ["Mirror corpus", "`python3 tools/mirrors/<name>.py`",
                       "{} files".format(v["mirror_files"])],
                      ["Mirror census", "`python3 tools/mirror_coverage.py`",
                       "runs the unwired ones too"],
                      ["Mirror integrity", "`python3 tools/mirror_integrity.py`",
                       "hunts checks that cannot fail"],
                      ["Firmware batteries", "`sh firmware/enf/tests/run.sh`",
                       "{} files".format(len(v["firmware_batteries"]))],
                      ["In-product self-test", "runs inside the built app",
                       os.path.basename(v.get("self_test_file", "") or "-")]]),
            "",
            "> `tools/static_checks.py --help` **times out**. Import it instead:",
            "> `sys.path.insert(0, 'tools')` then load it with `importlib`.",
            ""]

    out += ["## 2. Mirror corpus", "",
            "- files on disk: **{}**".format(v["mirror_files"]),
            "- named somewhere in `tools/static_checks.py`: **{}**".format(
                v["mirrors_named_by_battery"]),
            "- named by nothing in it: **{}**".format(v["mirrors_named_by_nothing"]),
            "",
            "That split is a **textual** measure taken by this generator. The",
            "authoritative one - wired / unwired / retired, and which of the wired",
            "ones are failing on purpose - comes from running the census:",
            "",
            "```sh",
            "python3 tools/mirror_coverage.py     # 4-22 minutes; run it in the background",
            "```",
            "",
            "An unwired mirror still asserts whatever the code looked like the day it",
            "was written, and nothing ever says so. That is why the census exists.",
            ""]

    if v.get("self_test_file"):
        out += ["## 3. In-product self-test", "",
                "- file: `{}` ({:,} lines)".format(
                    v["self_test_file"], v.get("self_test_lines", 0)),
                "- test classes: **{:,}**, entry points (`Run()`): **{:,}**, "
                "assertions (`Check(...)`): **{:,}**".format(
                    v.get("self_test_classes", 0),
                    v.get("self_test_entry_points", 0),
                    v.get("self_test_assertions", 0)),
                "",
                "This is the only gate that runs on the **real build**, with the real",
                "framework, against golden captures.",
                ""]

    out += ["## 4. Firmware batteries", ""]
    out += ["- `{}`".format(p) for p in v["firmware_batteries"]] or ["- (none)"]
    out += ["",
            "Host builds need `-std=gnu99` (plain `-std=c99` fails on `M_PI`); the",
            "batteries themselves build with `-std=c99 -Wall -Wextra -Werror`.",
            ""]

    out += ["## 5. Standalone probe projects", "",
            "{} C# probe projects live under `tools/`. They are built and run".format(
                len(v["probe_projects"])),
            "individually, not by the battery.", ""]

    out += ["## 6. Python tooling", "",
            "{} scripts outside `tools/mirrors/`:".format(len(v["python_tools"])), ""]
    keep = [p for p in v["python_tools"] if p.count("/") == 1]
    out += ["- `{}`".format(p) for p in keep[:40]]
    if len(keep) > 40:
        out += ["- ... and {} more".format(len(keep) - 40)]
    out += [""]
    return "\n".join(out)


def render_inventory(d):
    out = [BANNER, "# Inventory", "",
           "Every first-party source file, by area. Generated - if a file is not",
           "here it is not tracked by git.", ""]

    projects = d["solution"]["projects"]
    out += ["## 1. Desktop solution", ""]
    for name in sorted(projects):
        p = projects[name]
        out += ["### {} ({} files, {:,} lines)".format(name, p["cs_files"], p["cs_lines"]),
                "",
                md_table(["File", "Lines", "Public types"],
                         [[f["path"].split("/", 2)[-1], "{:,}".format(f["lines"]),
                           ", ".join(f["public_types"][:6]) +
                           (", ..." if len(f["public_types"]) > 6 else "")]
                          for f in p["files"]],
                         ["---", "---:", "---"]),
                ""]

    out += ["## 2. Firmware", "",
            md_table(["File", "Kind", "Lines", "Functions", "Summary"],
                     [[u["path"], u["kind"] + (" (test)" if u["is_test"] else ""),
                       "{:,}".format(u["lines"]), u["functions"], u["summary"][:90]]
                      for u in d["firmware"]["units"]],
                     ["---", "---", "---:", "---:", "---"]),
            ""]

    lib = d["libraries"]["fft_lib"]
    out += ["## 3. Libraries", "",
            "### FFTA (`{}`) - first-party".format(lib["path"]), "",
            md_table(["Part", "Count"],
                     [["public headers (`include/`)", lib.get("headers", 0)],
                      ["sources (`src/`)", lib.get("sources", 0)],
                      ["platform shims", lib.get("platform_files", 0)],
                      ["backends", lib.get("backends_files", 0)],
                      ["C# glue", lib.get("glue_files", 0)],
                      ["example programs", lib.get("example_programs", 0)],
                      ["modules in its own graph", lib.get("modules", 0)],
                      ["functions indexed", lib.get("functions_indexed", 0)]],
                     ["---", "---:"]),
            "",
            "This library maintains its **own** generated graph at",
            "`{}` - that file is the authority on".format(lib.get("own_graph", "(none)")),
            "its internals, and this page deliberately does not re-derive them.", ""]
    if lib.get("docs"):
        out += ["Its documentation set:", ""]
        for doc in lib["docs"]:
            out += ["- `{}`".format(doc)]
        out += [""]
    out += ["### Vendored", "",
            md_table(["SDK", "Tracked files"],
                     [[v["name"], "{:,}".format(v["files"])]
                      for v in d["libraries"]["vendored"]],
                     ["---", "---:"]),
            ""]

    docs = d["docs"]
    out += ["## 4. Documentation", "",
            "{} files under `docs/`.".format(docs["total"]), ""]
    for fam, members in docs["families"].items():
        if not members:
            continue
        out += ["### {}".format(fam.replace("_", " ")), ""]
        out += ["- `{}`".format(m) for m in members[:30]]
        if len(members) > 30:
            out += ["- ... and {} more".format(len(members) - 30)]
        out += [""]
    return "\n".join(out)


RENDERERS = OrderedDict([
    ("01_SYSTEM_MAP.md", render_system_map),
    ("02_SOFTWARE_GRAPH.md", render_software),
    ("03_HARDWARE_GRAPH.md", render_hardware),
    ("04_INTERFACES_AND_FORMATS.md", render_interfaces),
    ("05_VERIFICATION_MAP.md", render_verification),
    ("06_INVENTORY.md", render_inventory),
])


def render_all(data):
    """Return {filename: text} for every generated file, deterministically."""
    out = OrderedDict()
    payload = json.dumps(data, indent=2, ensure_ascii=False)
    data_with_hash = OrderedDict(data)
    data_with_hash["content_hash"] = sha256_of(payload)
    out["project_graph.json"] = json.dumps(
        data_with_hash, indent=2, ensure_ascii=False) + "\n"
    for fname, fn in RENDERERS.items():
        text = fn(data)
        if not text.endswith("\n"):
            text += "\n"
        out[fname] = text
    return out


# ---------------------------------------------------------------------------
# main
# ---------------------------------------------------------------------------

def main(argv=None):
    ap = argparse.ArgumentParser(description="Generate the ENF OcsFFT project graph.")
    ap.add_argument("--out", default=OUT_DIR_DEFAULT,
                    help="output directory (default: %s)" % OUT_DIR_DEFAULT)
    ap.add_argument("--check", action="store_true",
                    help="do not write; exit 1 if the committed files are stale")
    ap.add_argument("--json-only", action="store_true",
                    help="print the JSON graph to stdout and exit")
    args = ap.parse_args(argv)

    data = collect()
    if args.json_only:
        sys.stdout.write(render_all(data)["project_graph.json"])
        return 0

    rendered = render_all(data)
    out_dir = os.path.join(REPO, args.out) if not os.path.isabs(args.out) else args.out

    if args.check:
        stale, missing = [], []
        for fname, text in rendered.items():
            path = os.path.join(out_dir, fname)
            if not os.path.exists(path):
                missing.append(fname)
                continue
            if read_text(path) != text:
                stale.append(fname)
        if missing or stale:
            for f in missing:
                print("MISSING : {}/{}".format(args.out, f))
            for f in stale:
                print("STALE   : {}/{}".format(args.out, f))
            print("")
            print("The project graph no longer matches the tree.")
            print("Regenerate it:  python3 {}".format(GENERATOR))
            return 1
        print("project graph is current ({} files, {} nodes, {} edges)".format(
            len(rendered), data["totals"]["nodes"], data["totals"]["edges"]))
        return 0

    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)
    for fname, text in rendered.items():
        with open(os.path.join(out_dir, fname), "w", encoding="utf-8", newline="\n") as fh:
            fh.write(text)
    print("wrote {} files to {}".format(len(rendered), args.out))
    print("  tracked files : {:,}".format(data["totals"]["tracked_files"]))
    print("  graph nodes   : {}".format(data["totals"]["nodes"]))
    print("  graph edges   : {}".format(data["totals"]["edges"]))
    missing_limits = [r["label"] for r in data["limits"] if r["value"] is None]
    if missing_limits:
        print("  NOT FOUND     : {}".format(", ".join(missing_limits)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
