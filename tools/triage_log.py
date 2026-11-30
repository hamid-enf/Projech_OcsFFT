#!/usr/bin/env python3
# =====================================================================
# triage_log.py — R166: DATE the log before fixing the error
# ---------------------------------------------------------------------------
# His workflow sends a build log every round. Three times in a row the log was
# from a tree OLDER than the tree that fixed the error (R163's CS0111 arrived
# twice, at a line that no longer holds that declaration), and "fixing" it
# again would have been busywork on code that no longer exists.
#
# The evidence is inside the log: every compiler error carries file(line,col).
# If the tree's file is shorter than that line, the log CANNOT come from this
# tree. That is a proof, not a guess.
#
#   usage:  python3 tools/triage_log.py [log] [--quiet]
#           (default log: error.txt in the repo root)
#
# Verdicts:
#   STALE   — every located error points at a line this tree does not have
#             (or at a symbol it does not declare). Rebuild the current commit.
#   LIVE    — at least one located error matches this tree. That one is real.
#   UNKNOWN — the log has no locatable errors (e.g. only a linker summary).
# =====================================================================
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cs_member_model  # noqa: E402  (the same type model the R167 guard uses)

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)

ERR = re.compile(
    r"^(?P<path>(?:[A-Za-z]:)?[^\s:][^\n]*?)\((?P<line>\d+),(?P<col>\d+)\):\s*"
    r"(?P<kind>error|warning)\s+(?P<code>[A-Z]+\d+):\s*(?P<msg>.*)$")

STACK_EX = re.compile(r"^(?P<code>System\.[A-Za-z0-9_.]+Exception):\s*(?P<msg>.*)$")
STACK_FRAME = re.compile(
    r"^\s*at\s+(?P<fqm>[A-Za-z0-9_.<>`]+)\([^)]*\)\s+in\s+(?P<path>.+?):line\s+(?P<line>\d+)\s*$"
)

# the round that answered each class, so a STALE verdict can say which guard
# already covers it (this table is what makes the tool useful, not decorative)
GUARDS = {
    "CS0111": "R164 — one member, one declaration across partial files (check_r164_partial_members)",
    "CS0136": "R162 — one local name, one scope (check_r162_scope_class)",
    "CS0128": "R162 — one local name, one scope (check_r162_scope_class)",
    "CS7036": "R165 — a call must fit a declaration's arity (check_r165_partial_call_arity)",
    "CS1501": "R165 — a call must fit a declaration's arity (check_r165_partial_call_arity)",
    "CS1061": "R167 — a local of a project type is swept for members that do not "
              "exist on it (tools/cs_member_model.py)",
    "CS0103": "the CS0103/CS1503 sweep in static_checks",
    "CS1503": "the CS0103/CS1503 sweep in static_checks",
    "System.NullReferenceException": "R174.11 — XAML InitializeComponent order guard (check_r174_11_crash_and_carrier_parity)",
}

# every source file in the tree, by basename (his logs carry Windows paths)
INDEX = {}
MEMBERS = {}


def member_surfaces():
    """{type: members} for the project's own types (the R167 model)."""
    global MEMBERS
    if MEMBERS:
        return MEMBERS
    index_sources()
    files = {}
    for paths in INDEX.values():
        for path in paths:
            if path.endswith(".cs"):
                try:
                    files[path] = open(path, encoding="utf-8-sig",
                                       errors="replace").read()
                except OSError:
                    continue
    model = cs_member_model.parse_types(files)
    for name, entry in model.items():
        MEMBERS[name] = entry["members"]
    return MEMBERS


def index_sources():
    for base in ("OcsFFT_Solution", "firmware", "libs", "tools"):
        start = os.path.join(ROOT, base)
        for dirpath, dirnames, filenames in os.walk(start):
            dirnames[:] = [d for d in dirnames
                           if d not in (".git", "bin", "obj", "build", "node_modules")]
            for name in filenames:
                if name.endswith((".cs", ".c", ".h", ".xaml", ".csproj")):
                    INDEX.setdefault(name, []).append(os.path.join(dirpath, name))


def resolve(reported):
    """The path in the log is his machine's; the tree's is ours."""
    base = os.path.basename(reported.replace("\\", "/"))
    hits = INDEX.get(base, [])
    if len(hits) == 1:
        return hits[0]
    if not hits:
        return None
    # several files share a name: keep the one whose path suffix matches most
    tail = reported.replace("\\", "/").lower()
    best = max(hits, key=lambda p: len(os.path.commonprefix(
        [p.replace("\\", "/").lower()[::-1], tail[::-1]])))
    return best


DECL = (r"^\s*(?:\[(?:[^\]]*)\]\s*)*"
        r"(?:public|private|protected|internal|static|partial|override|virtual|"
        r"sealed|async|extern|unsafe|new|abstract|readonly|const|void|int|uint|"
        r"long|ulong|short|ushort|byte|sbyte|bool|char|float|double|decimal|"
        r"string|object|var|[A-Z][\w<>\[\],.?]*)\s+"
        r"(?:[A-Za-z_][\w<>\[\],.?]*\s+)*%s\s*\(")


def declared_near(path, line, name):
    """Is `name` DECLARED within a few lines of the reported one?

    A call site is not a declaration — the R166 lesson: at HEAD, his old
    CS0111 line 215 belongs to a *call* of ReadU32 two dozen lines earlier,
    so a plain `name(` search would call a stale log LIVE."""
    try:
        lines = open(path, encoding="utf-8-sig", errors="replace").read().splitlines()
    except OSError:
        return False
    pattern = re.compile(DECL % re.escape(name))
    lo = max(0, line - 6)
    hi = min(len(lines), line + 6)
    return any(pattern.match(lines[i]) for i in range(lo, hi))


MEMBER_HITS = []


def has_locatable_evidence(text):
    """Whether the existing parsers could locate any compiler or stack entry.

    Timestamped first-chance messages and a Windows Event without a managed
    stack are not, by themselves, a fatal exception stack.  Keep their verdict
    UNKNOWN and avoid building the expensive source model when no supported
    input is present.  Warnings still count as candidates for normal output.
    """
    has_exception = False
    has_frame = False
    for raw in text.splitlines():
        if ERR.match(raw.strip()):
            return True
        has_exception = has_exception or bool(STACK_EX.match(raw.strip()))
        has_frame = has_frame or bool(STACK_FRAME.match(raw))
    return has_exception and has_frame


def _ensure_member_hits():
    global MEMBER_HITS
    member_surfaces()
    if not MEMBER_HITS:
        corpus = {}
        for paths in INDEX.values():
            for path in paths:
                if path.endswith(".cs") and path not in corpus:
                    try:
                        corpus[path] = open(path, encoding="utf-8-sig",
                                            errors="replace").read()
                    except OSError:
                        continue
        MEMBER_HITS = cs_member_model.member_access_problems(corpus)
    return MEMBER_HITS


def triage(text):
    if not has_locatable_evidence(text):
        return []
    index_sources()
    findings = []
    for raw in text.splitlines():
        m = ERR.match(raw.strip())
        if not m:
            continue
        reported = m.group("path").strip()
        path = resolve(reported)
        line = int(m.group("line"))
        code = m.group("code")
        kind = m.group("kind")
        if path is None:
            findings.append((kind, code, reported, line, "FILE NOT IN THIS TREE", m.group("msg")))
            continue
        try:
            count = sum(1 for _ in open(path, encoding="utf-8-sig", errors="replace"))
        except OSError:
            findings.append((kind, code, reported, line, "UNREADABLE", m.group("msg")))
            continue
        if line > count:
            findings.append((kind, code, reported, line,
                             "STALE (the file has %d lines today)" % count, m.group("msg")))
            continue
        # CS1061 names both sides: 'Type' does not contain a definition for
        # 'Member'. If the tree's type DOES declare that member now, the log
        # predates the fix — a verdict no line number can give.
        nsm = re.search(r"'(?P<type>[^']+)' does not contain a definition for "
                        r"'(?P<member>[^']+)'", m.group("msg"))
        if nsm:
            # the R167 model IS the law for this error class: if it flags no
            # unresolvable access at that place today, the pattern is gone —
            # the log predates the fix (his CS1061 was answered exactly so).
            hits = _ensure_member_hits()
            near = [p for p in hits
                    if os.path.basename(p[0]) == os.path.basename(path)
                    and abs(p[1] - line) <= 3]
            if not near:
                findings.append((kind, code, reported, line,
                                 "STALE ('%s.%s' is not reached unresolved here today "
                                 "— fixed or moved)" % (nsm.group("type"),
                                                        nsm.group("member")),
                                 m.group("msg")))
                continue

        # the location exists -- does the message's own symbol exist there?
        sym = re.search(r"member called '([^']+)'", m.group("msg"))
        if sym and not declared_near(path, line, sym.group(1)):
            findings.append((kind, code, reported, line,
                             "STALE (no declaration of '%s' near that line)"
                             % sym.group(1), m.group("msg")))
            continue
        findings.append((kind, code, reported, line, "LIVE", m.group("msg")))

    # R174.11: also triage .NET runtime exception stacktraces (e.g. NullReferenceException
    # during WPF InitializeComponent) when no MSBuild compiler error lines were present.
    if not findings:
        ex_code = None
        ex_msg = ""
        frames = []
        raw_lines = text.splitlines()
        in_init_component = any(".InitializeComponent()" in r for r in raw_lines)
        for raw in raw_lines:
            em = STACK_EX.match(raw.strip())
            if em and ex_code is None:
                ex_code = em.group("code")
                ex_msg = em.group("msg")
                continue
            fm = STACK_FRAME.match(raw)
            if fm:
                frames.append((fm.group("fqm"), fm.group("path").strip(), int(fm.group("line"))))
        if ex_code and frames:
            fqm, reported, line = frames[0]
            method = fqm.split(".")[-1]
            path = resolve(reported)
            if path is None:
                findings.append(("error", ex_code, reported, line, "FILE NOT IN THIS TREE", ex_msg))
            else:
                try:
                    src_lines = open(path, encoding="utf-8-sig", errors="replace").read().splitlines()
                except OSError:
                    src_lines = None
                if src_lines is None:
                    findings.append(("error", ex_code, reported, line, "UNREADABLE", ex_msg))
                elif line > len(src_lines):
                    findings.append(("error", ex_code, reported, line,
                                     "STALE (the file has %d lines today)" % len(src_lines), ex_msg))
                else:
                    stale_reason = None
                    if in_init_component and path.endswith(".xaml.cs"):
                        xaml_pair = path[:-3]
                        if os.path.exists(xaml_pair):
                            xaml_txt = open(xaml_pair, encoding="utf-8-sig", errors="replace").read()
                            if ('="' + method + '"') not in xaml_txt:
                                stale_reason = (
                                    "STALE (paired XAML no longer wires %s during InitializeComponent)"
                                    % method
                                )
                    if stale_reason is None and not declared_near(path, line, method):
                        # Check whether `line` still sits inside `method`'s body without an init guard
                        src_full = "\n".join(src_lines)
                        mm = re.search(r"\bvoid\s+" + re.escape(method) + r"\s*\([^)]*\)\s*\{", src_full)
                        if mm:
                            m_start_line = src_full[:mm.start()].count("\n") + 1
                            if line < m_start_line:
                                stale_reason = (
                                    "STALE (%s now starts at line %d, after crash line %d)"
                                    % (method, m_start_line, line)
                                )
                    findings.append(("error", ex_code, reported, line,
                                     stale_reason or "LIVE", ex_msg))
    return findings


def main(argv):
    args = [a for a in argv[1:] if not a.startswith("--")]
    quiet = "--quiet" in argv
    log = args[0] if args else os.path.join(ROOT, "error.txt")
    if not os.path.exists(log):
        print("triage: no log at %s" % log)
        return 2
    text = open(log, encoding="utf-8-sig", errors="replace").read()
    findings = triage(text)

    # one line per distinct location: his logs repeat the same error for every
    # target the build touched (net472, net10.0, net10.0-windows)
    seen = set()
    unique = []
    for f in findings:
        key = (f[0], f[1], os.path.basename(f[2].replace("\\", "/")), f[3])
        if key in seen:
            continue
        seen.add(key)
        unique.append(f)
    errors = [f for f in unique if f[0] == "error"]
    warnings = [f for f in unique if f[0] == "warning"]
    if not quiet:
        print("log: %s" % log)
        print("-" * 70)
        for kind, code, reported, line, state, msg in errors:
            print("%-8s %s:%d" % (code, os.path.basename(reported.replace("\\", "/")), line))
            print("         %s" % state)
            print("         %s" % (msg[:110]))
            guard = GUARDS.get(code)
            if guard:
                print("         guard: %s" % guard)
        if warnings:
            print("%d distinct warning(s), all located in this tree: %s"
                  % (len(warnings), ", ".join(sorted({w[1] for w in warnings}))))
        if "overflowed by" in text:
            print("\nthe log also carries a LINK overflow -- that one is never stale by"
                  "\nline number: re-run the link and read the new byte count.")
        print("-" * 70)
    if not errors:
        print("VERDICT: UNKNOWN (no error located by this tool; first-chance "
              "messages alone are not a fatal verdict)")
        return 0
    live = [f for f in errors if f[4] == "LIVE"]
    if live:
        print("VERDICT: LIVE (%d of %d error(s) match this tree -- fix them)"
              % (len(live), len(errors)))
        return 1
    print("VERDICT: STALE (0 of %d error(s) match this tree -- this log predates"
          " it; rebuild the current commit)" % len(errors))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
