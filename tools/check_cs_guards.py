#!/usr/bin/env python3
"""check_cs_guards.py - fast whole-solution C# compiler-shape guard runner.

Runs all static C# compiler guards in tools/static_checks.py plus two extra
guards learned from Windows MSBuild regressions:
  1. Undeclared `_field` references (`CS0103`, e.g. `_pulseMinSeconds`)
     across all types and partial files in `OcsFFT_Solution/src`.
  2. Member accesses on WPF `Window`/`UserControl` project classes (`CS1061`,
     e.g. `OscilloscopeWindow.Automation`), which `cs_member_model` skips due
     to framework bases.

Includes synthetic regression probes proving all three error shapes
(`ChannelRequest.SampleRateHz`, `OscilloscopeWindow.Automation`, and
`_pulseMinSeconds`) are caught automatically.
"""
import glob
import os
import re
import sys
import time

TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
ROOT_DIR = os.path.dirname(TOOLS_DIR)
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

import cs_member_model as cm
import static_checks as sc

GUARDS = (
    ("CS1061 member existence (cs_member_model)", sc.check_r167_member_exists),
    ("CS0117/CS0200 object initializers", sc.check_r183a_object_initializer_guard),
    ("CS0136/CS1912 local scope & duplicate init", sc.check_r282b_compiler_shapes),
    ("CS0426 qualified sibling type", sc.check_gpt_cs0426_qualified_sibling),
    ("CS1729 constructor arity/visibility", sc.check_gpt_cs1729_ctor_arity),
    ("CS0104 bare type ambiguity", sc.check_r682a_no_bare_type_name_is_ambiguous),
    ("CS1501/net472-vs-net10 API #if guards", sc.check_r682a_one_framework_apis_are_conditional),
    ("Type-level stray block syntax", sc.check_r682b_no_free_floating_block_at_type_level),
)

WPF_EXTRA_MEMBERS = cm.WPF_CONTROL_MEMBERS | cm.FW_BASE_METHODS | {
    "Title", "Icon", "Owner", "OwnedWindows", "WindowState", "WindowStyle",
    "WindowStartupLocation", "ResizeMode", "ShowInTaskbar", "Topmost",
    "DialogResult", "Content", "DataContext", "Left", "Top", "RestoreBounds",
    "ActualWidth", "ActualHeight", "Closing", "Closed", "SourceInitialized",
    "ContentRendered", "Activated", "Deactivated", "StateChanged",
    "LocationChanged", "Child", "Children", "Text", "IsChecked",
    "SelectedIndex", "SelectedItem", "Items", "Value", "Minimum", "Maximum",
}


def _load_src_context():
    files = {
        p.replace("\\", "/"): open(p, encoding="utf-8", errors="replace").read()
        for p in glob.glob(os.path.join(ROOT_DIR, "OcsFFT_Solution/src/**/*.cs"), recursive=True)
    }
    masked = {p: cm.mask(txt) for p, txt in files.items()}
    model = cm.parse_types(files, masked)
    return files, masked, model


def find_undeclared_underscore_fields(masked, model):
    extra_fields = {}
    for _p, txt in masked.items():
        spans = [
            (tm.end() - 1, cm._match_brace(txt, tm.end() - 1), tm.group(2))
            for tm in cm.TYPE_DECL.finditer(txt)
        ]
        for o, c, tname in spans:
            body = txt[o + 1:c]
            d = 0
            start = 0
            for i, ch in enumerate(body):
                if ch == "{":
                    if d == 0:
                        start = i + 1
                    d += 1
                elif ch == "}":
                    d = max(0, d - 1)
                    if d == 0:
                        start = i + 1
                elif ch == ";" and d == 0:
                    stmt = body[start:i].strip()
                    start = i + 1
                    if not stmt or "(" in stmt.split("=")[0]:
                        continue
                    parts, cur, dp = [], [], 0
                    for c2 in stmt:
                        if c2 in "([{<":
                            dp += 1
                        elif c2 in ")]}>":
                            dp = max(0, dp - 1)
                        elif c2 == "," and dp == 0:
                            parts.append("".join(cur))
                            cur = []
                            continue
                        cur.append(c2)
                    parts.append("".join(cur))
                    for part in parts:
                        lhs = part.split("=", 1)[0].strip()
                        m = re.search(r"\b(_[A-Za-z0-9_]+)\s*$", lhs)
                        if m:
                            extra_fields.setdefault(tname, set()).add(m.group(1))

    def collect_declared(tname, seen=None):
        seen = seen or set()
        if tname in seen or tname not in model:
            return set()
        seen.add(tname)
        out = ({m for m in model[tname]["members"] if m.startswith("_")}
               | extra_fields.get(tname, set()))
        for b in model[tname]["bases"]:
            out |= collect_declared(b, seen)
        return out

    hits = []
    for p, txt in masked.items():
        spans = sorted(
            [(tm.end() - 1, cm._match_brace(txt, tm.end() - 1), tm.group(2))
             for tm in cm.TYPE_DECL.finditer(txt)],
            key=lambda x: x[1] - x[0],
        )
        for idx, (o, c, tname) in enumerate(spans):
            nested = [(no, nc) for j, (no, nc, _) in enumerate(spans)
                      if j != idx and o < no and nc < c]
            allowed = set()
            for eo, ec, et in spans:
                if eo <= o and ec >= c:
                    allowed |= collect_declared(et)
            sub = txt[o:c]
            for m in re.finditer(r"\b(?:var|out|ref|in|[A-Za-z_][\w.<>\[\]?]*)\s+(_[A-Za-z0-9_]+)\b", sub):
                allowed.add(m.group(1))
            for m in re.finditer(r"\bdelegate\s*\(([^)]*)\)|\(\s*([^)]*)\s*\)\s*=>", sub):
                ps = m.group(1) or m.group(2) or ""
                for pm in re.finditer(r"\b(_[A-Za-z0-9_]+)\b", ps):
                    allowed.add(pm.group(1))
            for m in re.finditer(r"(?<![.\w])(_[a-z][A-Za-z0-9_]*)\b", sub):
                abs_pos = o + m.start(1)
                if any(no <= abs_pos <= nc for no, nc in nested):
                    continue
                name = m.group(1)
                if name not in allowed:
                    line = txt.count("\n", 0, abs_pos) + 1
                    hits.append("%s:%d: %s.%s" % (p, line, tname, name))
    return hits


def find_wpf_member_problems(files, masked, model):
    exts = cm.parse_extension_members(files, masked)
    xaml_names = {}
    for xp in glob.glob(os.path.join(ROOT_DIR, "OcsFFT_Solution/src/**/*.xaml"), recursive=True):
        xtxt = open(xp, encoding="utf-8", errors="replace").read()
        m_cls = re.search(r'x:Class\s*=\s*"([^"]+)"', xtxt)
        if m_cls:
            cname = m_cls.group(1).split(".")[-1]
            for nm in re.finditer(r'x:Name\s*=\s*"([^"]+)"', xtxt):
                xaml_names.setdefault(cname, set()).add(nm.group(1))

    wpf_types = {
        t for t, e in model.items()
        if any(b in ("Window", "UserControl") for b in e["bases"])
    }
    hits = []
    for p, txt in masked.items():
        spans = cm.block_spans(txt)
        span_map = {o: c for o, c in spans}
        for m in cm.LOCAL_DECL.finditer(txt):
            tname, var = m.group(1).split(".")[-1], m.group(2)
            if tname not in wpf_types or var in cm.KEYWORDS:
                continue
            scope = cm._declaration_scope(txt, spans, span_map, m.start(1))
            if scope is None:
                continue
            allowed = set(model[tname]["members"]) | xaml_names.get(tname, set()) | WPF_EXTRA_MEMBERS | exts
            lo, hi = scope
            sub = txt[lo:hi]
            for am in re.finditer(r"(?<![\w.])%s\s*\.\s*([A-Za-z_]\w*)" % re.escape(var), sub):
                mem = am.group(1)
                if mem not in allowed:
                    line = txt.count("\n", 0, lo + am.start()) + 1
                    hits.append("%s:%d: %s.%s" % (p, line, tname, mem))
    return hits


def check_regression_probes(files, masked, model):
    problems = []

    # Probe 1: CS1061 indexed collection member (`request.Channels[0].SampleRateHz`)
    dev_model_path = os.path.join(ROOT_DIR, "OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceModel.cs")
    synth_p1 = os.path.join(ROOT_DIR, "OcsFFT_Solution/src/OcsFFT.Transport/__Probe1__.cs")
    p1_files = {
        dev_model_path: open(dev_model_path, encoding="utf-8", errors="replace").read(),
        synth_p1: (
            "namespace Enf.OcsFFT.Transport {\n"
            "  class Probe1 {\n"
            "    void F(Enf.OcsFFT.Core.Devices.AcquisitionRequest request) {\n"
            "      var x = request.Channels[0].SampleRateHz;\n"
            "    }\n"
            "  }\n"
            "}\n"
        ),
    }
    p1_hits = cm.member_access_problems(p1_files)
    if not any(h[0] == synth_p1 and h[2] == "ChannelRequest" and h[3] == "SampleRateHz" for h in p1_hits):
        problems.append("probe 1 failed: ChannelRequest.SampleRateHz was not flagged")

    # Probe 2: CS1061 WPF Window/UserControl member (`scope.Automation`)
    synth_p2 = "__Probe2__.cs"
    p2_code = (
        "namespace Enf.OcsFFT.App {\n"
        "  class Probe2 {\n"
        "    void F(Enf.OcsFFT.App.Views.OscilloscopeWindow scope) {\n"
        "      var x = scope.Automation;\n"
        "    }\n"
        "  }\n"
        "}\n"
    )
    p2_files = dict(files)
    p2_files[synth_p2] = p2_code
    p2_masked = dict(masked)
    p2_masked[synth_p2] = cm.mask(p2_code)
    p2_hits = find_wpf_member_problems(p2_files, p2_masked, model)
    if not any("OscilloscopeWindow.Automation" in h for h in p2_hits):
        problems.append("probe 2 failed: OscilloscopeWindow.Automation was not flagged")

    # Probe 3: CS0103 undeclared _field (`_pulseMinSeconds`)
    synth_p3 = "__Probe3__.cs"
    p3_code = (
        "namespace Enf.OcsFFT.App.Views {\n"
        "  public partial class OscilloscopeWindow {\n"
        "    void F() { double x = _pulseMinSeconds; }\n"
        "  }\n"
        "}\n"
    )
    p3_masked = {synth_p3: cm.mask(p3_code)}
    p3_hits = find_undeclared_underscore_fields(p3_masked, model)
    if not any("OscilloscopeWindow._pulseMinSeconds" in h for h in p3_hits):
        problems.append("probe 3 failed: OscilloscopeWindow._pulseMinSeconds was not flagged")

    return problems


def main():
    failed = 0
    total = 0
    t_start = time.time()

    files, masked, model = _load_src_context()

    for label, fn in (
        ("CS1061/CS0103 regression probes (3/3)", lambda: check_regression_probes(files, masked, model)),
        ("CS0103 undeclared _field guard", lambda: find_undeclared_underscore_fields(masked, model)),
        ("CS1061 WPF Window/UserControl member guard", lambda: find_wpf_member_problems(files, masked, model)),
    ) + GUARDS:
        total += 1
        t0 = time.time()
        res = fn()
        dt = time.time() - t0
        if res:
            failed += 1
            print("[FAIL] %s (%.2fs)" % (label, dt))
            for item in res[:10]:
                print("  -", item)
        else:
            print("[PASS] %s (%.2fs)" % (label, dt))

    print("check_cs_guards: %d/%d passed (%.2fs total)" % (total - failed, total, time.time() - t_start))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
