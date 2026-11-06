#!/usr/bin/env python3
"""R615: do the project names I write actually EXIST?

There is no C# compiler in the development sandbox, so a mistyped or
invented name survives every check we have and only surfaces when the
owner runs `dotnet build`. It happened twice in one round:

  CS0246  R613 declared a helper taking `EnfLogicPushEvent`, a type that
          has never existed; the real one is `EnfLogicStreamEvent`.
  CS1061  R613 added `ReceiveBufferBytes` to `UdpDatagramSource` -- the
          right place for a socket -- and then read it off `EnfDevice`,
          which did not forward it.

A full resolver needs a compiler. This does not try to be one. It asks
two narrow questions that are cheap and cover both shapes:

  1. every `Enf`-prefixed identifier used in a PARAMETER POSITION must
     be declared somewhere in the solution;
  2. every member read off a local explicitly typed `EnfDevice` must
     exist on `EnfDevice`.

Question 2 is deliberately about ONE type. EnfDevice is the main
cross-project surface, it is split across four partial files -- which
is exactly how a member lands in the wrong class -- and it derives from
no base, so its surface is knowable. A first draft checked every Enf*
type and produced 526 false alarms; that is worse than no check,
because it trains you to ignore it. Narrow and true beats broad and
noisy.

NOTE the `var` trap this exists to close: `cs_member_model` only infers
`var x = new T(...)`, so writing `var` for a property result hides the
access from every guard. Write the explicit type at these boundaries.
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

DECL = re.compile(r"\b(?:class|struct|interface|enum|delegate)\s+(Enf[A-Za-z0-9_]*)")
PARAM = re.compile(
    r"\b(Enf[A-Za-z0-9_]*)(?:<[^()<>]*>)?(?:\[\])?\s+[a-z_][A-Za-z0-9_]*\s*(?=[,)=])")
SIG = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*(?:public|private|internal|protected|static|sealed|"
    r"override|virtual|async|partial|\s)+[A-Za-z_][^;{}=]*\(([^()]*)\)")

DEVICE_DECL = re.compile(r"\bpartial\s+class\s+EnfDevice\b")
# A member declaration inside the EnfDevice partials.
DEVICE_MEMBER = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|internal|protected|static|readonly|"
    r"sealed|override|virtual|abstract|async|const|event|extern|unsafe|partial|new|"
    r"volatile)\s+)+(?:[A-Za-z_][\w.<>,\[\]?]*\s+)?([A-Za-z_]\w*)\s*[({=;]", re.M)
# `Foo.Bar.EnfDevice ident =` or `EnfDevice ident =` -- never an array.
DEVICE_LOCAL = re.compile(
    r"(?:^|[;{}(,])\s*(?:[A-Za-z_][\w.]*\.)?EnfDevice\s+([a-z_]\w*)\s*(?=[=;),])", re.M)

OBJECT_MEMBERS = {"Equals", "GetHashCode", "ToString", "GetType", "ReferenceEquals"}

# Any `Type ident` declaration, whatever the type. Used to find identifiers
# that are REUSED for something else in the same file.
ANY_LOCAL = re.compile(
    r"(?:^|[;{}(,])\s*(?:[A-Za-z_][\w.]*\.)?([A-Za-z_]\w*)(?:<[^<>()]*>)?(?:\[\])?\s+"
    r"([a-z_]\w*)\s*(?=[=;),])", re.M)


def _strip(text):
    """Comments and string literals are not code. Scanning them is how a
    guard ends up reporting that EnfDevice has no member 'The'."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i))
            i = j
        elif c == "/" and i + 1 < n and text[i + 1] == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append("".join(ch if ch == "\n" else " " for ch in text[i:j]))
            i = j
        elif c == '"':
            j = i + 1
            while j < n and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
            j = min(j + 1, n)
            out.append("".join(ch if ch == "\n" else " " for ch in text[i:j]))
            i = j
        else:
            out.append(c)
            i += 1
    return "".join(out)


def _body(text, decl_end):
    start = text.index("{", decl_end)
    depth, i = 0, start
    while i < len(text):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i]
        i += 1
    return text[start:]


def main():
    files = []
    for base, _dirs, names in os.walk(SRC):
        if any(p in base for p in (os.sep + "bin", os.sep + "obj")):
            continue
        for n in names:
            if n.endswith(".cs"):
                files.append(os.path.join(base, n))

    declared, texts = set(), {}
    for f in files:
        with open(f, "r", encoding="utf-8-sig", errors="replace") as fh:
            t = fh.read()
        texts[f] = t
        declared.update(DECL.findall(t))
    declared.add("Enf")

    bad = []

    # (1) parameter types resolve
    for f, t in sorted(texts.items()):
        for ln, line in enumerate(t.splitlines(), 1):
            m = SIG.match(line)
            if not m:
                continue
            # The closing paren is outside the captured group; restore it so
            # the last parameter has the same terminator as every other one.
            for name in PARAM.findall(m.group(1) + ")"):
                if name not in declared:
                    # Keep this sentence on ONE line: verify_checkout.py greps
                    # for it, and a split literal is invisible to a grep.
                    msg = "'%s' is used as a parameter type but is declared nowhere" % name
                    bad.append("%s:%d: %s\n    %s"
                               % (os.path.relpath(f, ROOT), ln, msg, line.strip()[:110]))

    # (2) the EnfDevice surface, gathered across every partial
    surface = set(OBJECT_MEMBERS)
    for t in texts.values():
        for m in DEVICE_DECL.finditer(t):
            surface.update(DEVICE_MEMBER.findall(_body(t, m.end())))
    if len(surface) < 50:
        print("cs_type_exists: refusing to run the EnfDevice check -- only %d "
              "members found, the parser is wrong and would cry wolf" % len(surface))
        return 1

    for f, t_raw in sorted(texts.items()):
        t = _strip(t_raw)
        # An identifier reused for a different type in the same file cannot
        # be resolved without real scoping, so it is not ours to judge.
        seen = {}
        for tname, ident in ANY_LOCAL.findall(t):
            seen.setdefault(ident, set()).add(tname)
        for ident in set(DEVICE_LOCAL.findall(t)):
            if seen.get(ident, set()) - {"EnfDevice"}:
                continue
            for m in re.finditer(r"\b" + re.escape(ident) + r"\s*\.\s*([A-Za-z_]\w*)", t):
                used = m.group(1)
                if used in surface:
                    continue
                ln = t.count("\n", 0, m.start()) + 1
                bad.append("%s:%d: 'EnfDevice' has no member '%s' (read off '%s')"
                           % (os.path.relpath(f, ROOT), ln, used, ident))

    if bad:
        for b in bad:
            print(b)
        print("\ncs_type_exists: %d unresolved project reference(s)" % len(bad))
        return 1
    print("cs_type_exists: %d Enf* types, %d EnfDevice members; everything resolves"
          % (len(declared), len(surface)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
