#!/usr/bin/env python3
"""R594 — the guard that keeps a mirror's witness honest.

WHY THIS EXISTS. Mirror-first is the project's whole evidence rule: every
expected value in the C# battery must first be PRINTED by a Python model
under tools/mirrors/. That rule is worthless if a mirror's check cannot
fail. The R594 audit found nine `or True` occurrences and several more
fabricated passes of other shapes, and two of them were hiding genuinely
WRONG constants:

  * mirror_r113_compile_round.py asserted FNV-1a(01 02 03) was
    0xcbf29ce484222296 behind an `if False`. The real digest is
    0xd0aa6218672cf5ab.
  * mirror_r106_la_acquisition.py compared tail[3] with ITSELF behind
    `448 if False else tail[3]`. The real examined count is 400.

Neither would ever have been caught, because neither check could fail.

This script scans tools/mirrors/ for constructs that make an assertion
unconditionally true and exits non-zero if any are found. It is
deliberately a STANDALONE tool rather than a case inside
tools/static_checks.py, so it can be run in seconds without paying for
the full battery.

Run:  python3 tools/mirror_integrity.py
"""
import io
import os
import re
import sys

MIRRORS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "mirrors")

# Each rule: (name, compiled regex, why it fabricates a pass).
RULES = [
    ("or-True",
     re.compile(r"\bor\s+True\b"),
     "`X or True` is always true, so the check cannot fail"),
    ("or-1",
     re.compile(r"\bor\s+1\s*[,)]"),
     "`X or 1` is always truthy, so the check cannot fail"),
    ("and-True-tail",
     re.compile(r"\band\s+True\s*[,)]"),
     "`X and True` adds nothing and usually marks an abandoned clause"),
    ("comprehension-if-False",
     re.compile(r"\bfor\s+\w+\s+in\s+[^\n]*\bif\s+False\b"),
     "`if False` empties the comprehension, so all()/any() is vacuous"),
    ("empty-iterable-all",
     re.compile(r"\b(all|any)\([^\n]*\bfor\s+\w+\s+in\s+(\(\)|\[\])"),
     "all()/any() over an empty literal is vacuously true"),
    ("dead-ternary",
     re.compile(r"\bif\s+False\s+else\b"),
     "`A if False else B` silently discards A -- usually the real check"),
    ("assert-True",
     re.compile(r"\bassert\s+True\b"),
     "`assert True` asserts nothing"),
]

# Lines that merely TALK about the patterns (the audit's own comments and
# docstrings) are not violations. A line is exempt when it is a comment.
def is_comment(line):
    return line.lstrip().startswith("#")


def scan():
    violations = []
    scanned = 0
    for name in sorted(os.listdir(MIRRORS)):
        if not name.endswith(".py"):
            continue
        path = os.path.join(MIRRORS, name)
        scanned += 1
        try:
            text = io.open(path, encoding="utf-8-sig").read()
        except Exception as exc:                       # pragma: no cover
            violations.append((name, 0, "unreadable", str(exc), ""))
            continue
        in_doc = False
        for n, line in enumerate(text.split("\n"), 1):
            # a crude but sufficient docstring tracker: mirrors use
            # triple-quoted prose heavily and it is not executable.
            ticks = line.count('"""') + line.count("'''")
            if ticks % 2 == 1:
                in_doc = not in_doc
                continue
            if in_doc or is_comment(line):
                continue
            for rule, pattern, why in RULES:
                if pattern.search(line):
                    violations.append((name, n, rule, why, line.strip()[:110]))
    return scanned, violations


def main():
    scanned, violations = scan()
    print("mirror_integrity: scanned %d mirrors under tools/mirrors/" % scanned)
    if not violations:
        print("mirror_integrity: no fabricated-pass constructs found")
        return 0
    print("mirror_integrity: %d FABRICATED-PASS CONSTRUCT(S) FOUND" % len(violations))
    for name, line_no, rule, why, text in violations:
        print("  %s:%d  [%s]" % (name, line_no, rule))
        print("      %s" % why)
        if text:
            print("      %s" % text)
    return 1


if __name__ == "__main__":
    sys.exit(main())
