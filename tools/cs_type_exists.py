#!/usr/bin/env python3
"""R615: do the project types named in signatures actually EXIST?

There is no C# compiler in the development sandbox, so a mistyped or
invented type name survives every check we have and only surfaces when
the owner runs `dotnet build`. That happened: R613 declared a helper
taking `EnfLogicPushEvent`, a type that has never existed -- the real
one is `EnfLogicStreamEvent` -- and it reached him as a broken build.

A full resolver needs a compiler. This does not try to be one. It
answers a much narrower question that is cheap and still catches the
whole class of defect: every `Enf`-prefixed identifier used in a
PARAMETER POSITION must be declared somewhere in the solution.

Scoped deliberately:
  * only `Enf*` names, because those are ours and cannot come from the
    BCL or a NuGet package;
  * only parameter lists, because that is where a bad name hides from
    every other lint we run and where it broke the build.

A check that is narrow and true beats a check that is broad and noisy.
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

DECL = re.compile(
    r"\b(?:class|struct|interface|enum|delegate)\s+(Enf[A-Za-z0-9_]*)")
# "Type name" pairs inside a (...) parameter list.
PARAM = re.compile(r"\b(Enf[A-Za-z0-9_]*)(?:<[^()<>]*>)?(?:\[\])?\s+[a-z_][A-Za-z0-9_]*\s*(?=[,)=])")
SIG = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:public|private|internal|protected|static|sealed|override|virtual|async|partial|\s)+[A-Za-z_][^;{}=]*\(([^()]*)\)")


def main():
    files = []
    for base, _dirs, names in os.walk(SRC):
        if any(p in base for p in (os.sep + "bin", os.sep + "obj")):
            continue
        for n in names:
            if n.endswith(".cs"):
                files.append(os.path.join(base, n))

    declared = set()
    texts = {}
    for f in files:
        with open(f, "r", encoding="utf-8-sig", errors="replace") as fh:
            t = fh.read()
        texts[f] = t
        declared.update(DECL.findall(t))
    # Namespace roots and aliases are not types; neither is the root `Enf`.
    declared.add("Enf")

    bad = []
    for f, t in sorted(texts.items()):
        for ln, line in enumerate(t.splitlines(), 1):
            m = SIG.match(line)
            if not m:
                continue
            # The closing paren is outside the captured group; restore it so
            # the last parameter has the same terminator as every other one.
            for name in PARAM.findall(m.group(1) + ")"):
                if name not in declared:
                    bad.append((os.path.relpath(f, ROOT), ln, name, line.strip()))

    if bad:
        for rel, ln, name, line in bad:
            print("%s:%d: '%s' is used as a parameter type but is declared nowhere"
                  % (rel, ln, name))
            print("    %s" % line[:120])
        print("\ncs_type_exists: %d undeclared project type(s) in parameter position"
              % len(bad))
        return 1
    print("cs_type_exists: %d Enf* types declared; every parameter type resolves"
          % len(declared))
    return 0


if __name__ == "__main__":
    sys.exit(main())
