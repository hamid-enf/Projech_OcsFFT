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
import tokenize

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


# R629 - A GUARD THAT READS PROSE AS CODE CRIES WOLF, AND A GUARD THAT
# CRIES WOLF GETS WAVED AWAY.
#
# The original scanner matched its regexes against raw line text and
# exempted only comments and whole-line docstrings. That is not enough,
# because a mirror's CLAIM STRINGS are prose living on executable lines:
#
#     check("L65 it is drawn OUTSIDE the legal 0/1 range on purpose",
#           "(1.0 + SeamTickOvershoot) * ampY" in CHART,
#           "a lane can only be 0 or 1, so anything outside cannot be data")
#
# The words "0 or 1, " matched the `or-1` rule, and mirror_r606 stood
# accused of a FABRICATED PASS although nothing is wrong with it. That
# failure mode is worse than a miss: this guard's verdict is read as a
# gate, and a gate that goes red over a SENTENCE teaches everyone to
# wave the red away -- at which point the real fabricated pass it was
# built to catch walks straight through.
#
# The fix is not to loosen a rule. It is to stop pretending a line of
# SOURCE is a line of CODE. Python's own tokenizer knows exactly which
# spans are STRING and COMMENT, so blank those spans and match the
# rules against what REMAINS. Line numbers are preserved, so a real
# violation still reports its own line and still quotes the real text;
# multi-line strings are blanked across every row they cover. A file
# that cannot be tokenized is NOT silently skipped -- it falls back to
# the old line scan AND is reported as untokenizable, because a guard
# that quietly stops looking is this same failure wearing a hat.
def code_only_lines(path):
    """Return the file's lines with every string and comment blanked.

    Whitespace and line count are preserved, so a regex hit still maps
    to the real line number.
    """
    raw = io.open(path, encoding="utf-8-sig", newline="").read().split("\n")
    grid = [list(line) for line in raw]

    def blank(srow, scol, erow, ecol):
        # token coordinates are 1-based rows, 0-based columns
        for r in range(srow, erow + 1):
            idx = r - 1
            if idx < 0 or idx >= len(grid):
                continue
            row = grid[idx]
            lo = scol if r == srow else 0
            hi = ecol if r == erow else len(row)
            for c in range(lo, min(hi, len(row))):
                if row[c] not in (" ", "\t"):
                    row[c] = " "

    killable = set([tokenize.STRING, tokenize.COMMENT])
    for extra in ("FSTRING_START", "FSTRING_MIDDLE", "FSTRING_END"):
        if hasattr(tokenize, extra):
            killable.add(getattr(tokenize, extra))

    with open(path, "rb") as handle:
        for tok in tokenize.tokenize(handle.readline):
            if tok.type in killable:
                blank(tok.start[0], tok.start[1], tok.end[0], tok.end[1])

    return ["".join(row) for row in grid]


def scan(directory=None):
    directory = directory or MIRRORS
    violations = []
    scanned = 0
    for name in sorted(os.listdir(directory)):
        if not name.endswith(".py"):
            continue
        path = os.path.join(directory, name)
        scanned += 1
        try:
            text = io.open(path, encoding="utf-8-sig").read()
        except Exception as exc:                       # pragma: no cover
            violations.append((name, 0, "unreadable", str(exc), ""))
            continue

        raw_lines = text.split("\n")
        try:
            lines = code_only_lines(path)
            tokenized = True
        except Exception as exc:
            lines = raw_lines
            tokenized = False
            violations.append(
                (name, 0, "untokenizable",
                 "could not be tokenized, so string literals could not be "
                 "excluded; scanned line-by-line instead: " + str(exc), ""))

        in_doc = False
        for n, line in enumerate(lines, 1):
            if not tokenized:
                # legacy path: the crude docstring tracker is all there is.
                ticks = line.count('"""') + line.count("'''")
                if ticks % 2 == 1:
                    in_doc = not in_doc
                    continue
                if in_doc or is_comment(line):
                    continue
            for rule, pattern, why in RULES:
                if pattern.search(line):
                    excerpt = (raw_lines[n - 1].strip()[:110]
                               if n - 1 < len(raw_lines)
                               else line.strip()[:110])
                    violations.append((name, n, rule, why, excerpt))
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
