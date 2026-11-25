#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282u — THE DEAD-CODE CENSUS (his order: «تمرکز روی کدهای مرده
یا کدهایی که اعمال نمیشن یا در جای مناسب اعمال نمیشن ... روی اسیلوسکوپ
روی FFT روی STFT و روی ویفام ایدیتور ... میخوام از اینجا به بعد بدونم
که دیگه کد مرده‌ای نیست»).

The engine is MECHANICAL — every finding class is provable from the
bytes, no compiler needed:

  M  a METHOD whose name occurs NOWHERE else in the product source
     (comments and string literals stripped; XAML wiring counted) —
     nothing can ever call it.
  A  a method whose only other occurrences are OTHER same-named
     declarations (overloads or same-name members in other classes) —
     ambiguous, EYE-AUDITED here and the verdict recorded.
  F  a FIELD that is only ever WRITTEN (assignments, ++/--, out) —
     its value can never be read: a dead store.
  B  a BOOL GATE that is never armed (tested true but never assigned
     true, or tested false-armed but the arming constant never
     appears) — the R282t class: a law that exists but can never fire.
  U  an x:Name'd CONTROL the code-behind never touches — dead UI.

The census runs over the four domains he named — the Oscilloscope, the
FFT Analyzer, the STFT Spectrogram, the Waveform Editor — plus their
own engine layer (SimpleLineChart, the scope's chart; ScopeTapHub, the
tap bus). The WHITELIST below carries every justified exception with
its reason; anything outside it fails the check, so the next dead code
that lands in these files is named by the build, not by a bench day.
"""
import os
import re
import sys
from collections import Counter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

DOMAINS = [
    ("Oscilloscope", "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow"),
    ("FFT", "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow"),
    ("STFT", "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow"),
    ("Editor", "OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow"),
    ("Chart", "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart"),
    ("TapHub", "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub"),
]

# Justified exceptions — every entry carries its reason and stays
# auditable. Anything not listed is a finding.
WHITELIST = {
    # CAP-M15: public legacy wrappers are compatibility entry points. The
    # dedicated ProducerChecks/HubChecks exercise both unguarded behavior and
    # refusal against a guarded run. Limit each exemption to the TapHub domain.
    ("M", "TapHub", "FeedChunk"): "legacy feed remains available to unguarded callers",
    # CAP-M19: the former guarded producers remain public compatibility APIs.
    # ProducerChecks exercises both; they observe the epoch at feed time only.
    ("M", "TapHub", "TryFeedChunk"): "guarded rolling compatibility feed, tested by ProducerChecks",
    ("M", "TapHub", "TryFeedTriggeredWindow"): "guarded triggered compatibility feed, tested by ProducerChecks",
    ("M", "TapHub", "RunStopped"): "legacy stop remains available to unguarded callers",
    ("M", "TapHub", "SetProvenance"): "legacy provenance remains available to unguarded callers",
    ("M", "TapHub", "SetStreamRate"): "legacy rate remains available to unguarded callers",
}

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


# ---------------------------------------------------------------- corpus

def strip_cs(text):
    """Comments and string/char literals -> spaces (code identifiers
    survive; comment prose that merely MENTIONS a method must not count
    as a reference)."""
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
        elif state == "s":
            if c == "\\": out.append("  "); i += 2; continue
            if c == '"': state = "code"; out.append(" "); i += 1; continue
            out.append("\n" if c == "\n" else " "); i += 1
        elif state == "i":  # interpolated: keep holes, drop text
            if c == "\\": out.append("  "); i += 2; continue
            if c == '"': state = "code"; out.append(" "); i += 1; continue
            if c == "{": state = "code"; out.append("("); i += 1; continue
            out.append(" "); i += 1
        elif state == "v":
            if c == '"' and i + 1 < n and text[i + 1] == '"':
                out.append("  "); i += 2; continue
            if c == '"': state = "code"; out.append(" "); i += 1; continue
            out.append("\n" if c == "\n" else " "); i += 1
        elif state == "c":
            if c == "\\": out.append("  "); i += 2; continue
            if c == "'": state = "code"; out.append(" "); i += 1; continue
            out.append(" "); i += 1
        elif state == "lc":
            if c == "\n": state = "code"; out.append("\n")
            else: out.append(" ")
            i += 1
        elif state == "bc":
            if c == "*" and i + 1 < n and text[i + 1] == "/":
                state = "code"; out.append("  "); i += 2; continue
            out.append("\n" if c == "\n" else " "); i += 1
    return "".join(out)


CS_FILES = []
XAML_FILES = []
for base, _dirs, files in os.walk(SRC):
    for fn in files:
        if fn.endswith(".cs"):
            CS_FILES.append(os.path.join(base, fn))
        elif fn.endswith(".xaml"):
            XAML_FILES.append(os.path.join(base, fn))
CS_FILES.sort()
XAML_FILES.sort()

CS_STRIPPED = {}       # path -> stripped text
for p in CS_FILES:
    with open(p, "rb") as f:
        raw = f.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    CS_STRIPPED[p] = strip_cs(raw.decode("utf-8", errors="replace"))

XAML_TEXT = {}
for p in XAML_FILES:
    with open(p, "rb") as f:
        raw = f.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    XAML_TEXT[p] = raw.decode("utf-8", errors="replace")

ALL_CS = "\n".join(CS_STRIPPED.values())
ALL_XAML = "\n".join(XAML_TEXT.values())


def word_counts(text):
    """Index exactly the same regex word boundaries used by occurrences().

    Precompute once for the two whole-corpus strings; scanning the multi-MB
    corpus again for every candidate method dominated the old census. Local
    scope strings still use the original exact regex.
    """
    return Counter(m.group(0) for m in re.finditer(r"\b\w+\b", text))


ALL_CS_WORDS = word_counts(ALL_CS)
ALL_XAML_WORDS = word_counts(ALL_XAML)


# ------------------------------------------------------------ finders

METHOD_RE = re.compile(
    r"^[ \t]*((?:(?:public|private|protected|internal|static|override|"
    r"sealed|new|partial|async|virtual|extern)\s+)+)"
    r"([\w<>\[\],\.\?]+(?:\s*\[\s*\])?)\s+(\w+)\s*\(", re.M)
FIELD_RE = re.compile(
    r"^[ \t]*((?:(?:public|private|protected|internal|static|readonly|"
    r"volatile|const)\s+)+)([\w<>\[\],\.\?]+)\s+(_\w+)\s*(?:=[^=]|\[|;)", re.M)
KEYWORDS = {"if", "while", "for", "foreach", "switch", "catch", "using",
            "lock", "return", "new", "typeof", "sizeof", "nameof", "base",
            "this", "get", "set", "add", "remove", "value", "var", "do"}

CLASS_RE = re.compile(r"(?:public|internal|private|partial)?[a-z\s]*class\s+(\w+)")


def class_names(path):
    return set(CLASS_RE.findall(CS_STRIPPED[path]))


def repo_method_decls():
    """name -> number of declarations across the product source."""
    counts = {}
    for p, text in CS_STRIPPED.items():
        skip = class_names(p)
        for m in METHOD_RE.finditer(text):
            name = m.group(3)
            if name in KEYWORDS or name in skip:
                continue
            counts[name] = counts.get(name, 0) + 1
    return counts


def occurrences(name, text):
    # METHOD_RE/FIELD_RE/x:Name produce nonempty word-only names. For any
    # other caller retain the exact old regex rather than guessing.
    if re.fullmatch(r"\w+", name):
        if text is ALL_CS:
            return ALL_CS_WORDS.get(name, 0)
        if text is ALL_XAML:
            return ALL_XAML_WORDS.get(name, 0)
    return len(re.findall(r"\b%s\b" % re.escape(name), text))


def write_only(field, text):
    """True when every occurrence in the text is a write."""
    for m in re.finditer(r"\b%s\b" % re.escape(field), text):
        tail = text[m.end():m.end() + 3].lstrip()
        head = text[max(0, m.start() - 4):m.start()]
        if tail.startswith("=="):
            return False   # a comparison reads it
        if (tail.startswith("=") and not tail.startswith("==")) \
                or tail.startswith("++") or tail.startswith("--") \
                or re.match(r"^(\+=|-=|\*=|/=|%=|\?\?=|\|\|=|&=)", tail):
            continue        # a write
        if head.endswith("out "):
            continue        # an out argument is a write
        return False        # any other position reads it
    return True


def census():
    """Returns (findings, stats): findings is a list of dicts."""
    findings = []
    stats = {"methods": 0, "fields": 0, "controls": 0, "gates": 0}
    decls = repo_method_decls()

    for domain, stem in DOMAINS:
        cs = os.path.join(ROOT, stem + ".xaml.cs")
        if not os.path.exists(cs):
            cs = os.path.join(ROOT, stem + ".cs")
        xaml = os.path.join(ROOT, stem + ".xaml")
        text = CS_STRIPPED[cs]
        klasses = class_names(cs)

        # ---- methods ----
        for m in METHOD_RE.finditer(text):
            name = m.group(3)
            if name in KEYWORDS or name in klasses:
                continue
            stats["methods"] += 1
            if "override" in m.group(1):
                continue        # the framework's own call path
            refs_cs = occurrences(name, ALL_CS) - 1     # its own decl
            refs_xaml = occurrences(name, ALL_XAML)
            same_name_decls = decls.get(name, 1) - 1
            if refs_cs <= 0 and refs_xaml == 0:
                if same_name_decls == 0:
                    findings.append({"kind": "M", "domain": domain,
                                     "name": name, "line": text[:m.start()].count("\n") + 1,
                                     "why": "no occurrence anywhere else in the product source"})
                else:
                    findings.append({"kind": "A", "domain": domain,
                                     "name": name, "line": text[:m.start()].count("\n") + 1,
                                     "why": "only same-named declarations elsewhere (%d) — eye-audit" % same_name_decls})

        # ---- fields ----
        for m in FIELD_RE.finditer(text):
            name = m.group(3)
            stats["fields"] += 1
            mods = m.group(1)
            scope_text = ALL_CS if ("public" in mods or "internal" in mods) else text
            total = occurrences(name, scope_text)
            if total <= 1:
                findings.append({"kind": "F", "domain": domain, "name": name,
                                 "line": text[:m.start()].count("\n") + 1,
                                 "why": "declared and never touched again"})
                continue
            if write_only(name, scope_text):
                findings.append({"kind": "F", "domain": domain, "name": name,
                                 "line": text[:m.start()].count("\n") + 1,
                                 "why": "only ever WRITTEN — the value is never read"})

        # ---- bool gates ----
        for m in FIELD_RE.finditer(text):
            if "bool" not in m.group(2) or "[]" in m.group(2):
                continue        # array elements are armed per-index — no
                                # scalar proof is possible
            name = m.group(3)
            scope_text = ALL_CS if ("public" in m.group(1) or "internal" in m.group(1)) else text
            has_true = re.search(r"\b%s\s*=\s*true\b" % name, scope_text) is not None
            has_expr = re.search(r"\b%s\s*=\s*(?!true\b|false\b)[\w(!.]" % name,
                                 scope_text) is not None
            tested_pos = re.search(r"(?:\(|&&|\|\||[?;]\s*)\s*%s\b" % name, scope_text) is not None
            tested_neg = re.search(r"!\s*%s\b" % name, scope_text) is not None
            if tested_pos and not has_true and not has_expr:
                findings.append({"kind": "B", "domain": domain, "name": name,
                                 "line": text[:m.start()].count("\n") + 1,
                                 "why": "tested TRUE but never assigned true — the branch can never fire"})
            if tested_neg and not has_true and not has_expr:
                findings.append({"kind": "B", "domain": domain, "name": name,
                                 "line": text[:m.start()].count("\n") + 1,
                                 "why": "tested !flag but the flag is never armed at all — always-true gate"})

        # ---- x:Name'd controls ----
        if os.path.exists(xaml):
            xt = XAML_TEXT[xaml]
            for m in re.finditer(r'x:Name="(\w+)"', xt):
                name = m.group(1)
                stats["controls"] += 1
                if occurrences(name, text) == 0:
                    findings.append({"kind": "U", "domain": domain, "name": name,
                                     "line": 0,
                                     "why": "named in XAML but the code-behind never touches it"})
    return findings, stats


def main():
    dump = "--dump" in sys.argv
    findings, stats = census()

    unresolved = [f for f in findings
                  if (f["kind"], f["domain"], f["name"]) not in WHITELIST]

    if dump:
        print("corpus: %d .cs + %d .xaml under the product source"
              % (len(CS_FILES), len(XAML_FILES)))
        print("censused: %d methods · %d fields · %d named controls"
              % (stats["methods"], stats["fields"], stats["controls"]))
        print()
        for f in findings:
            print("%s %-11s %-32s line %-5d %s"
                  % (f["kind"], f["domain"], f["name"], f["line"], f["why"]))
        print()
        print("findings: %d (whitelisted %d, unresolved %d)"
              % (len(findings), len(findings) - len(unresolved), len(unresolved)))
        return

    check("the census ran over the four domains + their engine layer",
          stats["methods"] > 500 and stats["fields"] > 300)
    for f in unresolved:
        check("%s %s: %s (%s)" % (f["kind"], f["domain"], f["name"], f["why"]),
              False, "dead code — remove it or whitelist it with a reason")

    # ---- the round's own three laws (R282u) ----
    scope = CS_STRIPPED[os.path.join(ROOT, DOMAINS[0][1] + ".xaml.cs")]
    check("A: the three dead methods are GONE from the product source "
          "(CreateBuffers the R232 orphan · StreamPositionOf the R264 "
          "reader R269's raw counter superseded · the unwired "
          "OnPulseCondChanged)",
          occurrences("CreateBuffers", ALL_CS) == 0
          and occurrences("StreamPositionOf", ALL_CS) == 0
          and occurrences("OnPulseCondChanged", ALL_CS) == 0)
    check("A2: the pulse-condition law is APPLIED where the combo really "
          "fires (the never-applied find: the ranged Max row now follows "
          "the condition)",
          "ReferenceEquals(sender, PulseCondCombo)" in scope
          and "UpdateTriggerControls();" in scope)
    editor_xaml = XAML_TEXT[os.path.join(ROOT, DOMAINS[3][1] + ".xaml")]
    check("A3: the twenty dead names stayed stripped (the PageChart "
          "wrappers carry no name; the alive chart names carry the "
          "structure)",
          'x:Name="PageChartA"' not in editor_xaml
          and 'x:Name="GenerateButton"' not in editor_xaml)

    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
