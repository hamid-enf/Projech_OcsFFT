#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""persian_bidi_lint.py — the checkable half of the owner's Persian law (R739).

The owner's instruction, verbatim:

    «این قانون رو همیشه داشته باش و بهش پایبند باش. وقتی فارسی توضیح
     میدی، ۱ بحث RTL و LTR کاملاً دقت کن. ۲ واضح و انسان‌محور هم صحبت کن.»

Part 1 (RTL/LTR) has a checkable core. Part 2 (clear, human) does not — no
linter can decide "clear", and one that pretended to would be worse than
none. This tool therefore enforces only what is mechanically decidable,
and the module docstring of PERSIAN_WRITING_RULES.md carries the rest.

WHY THE SOURCE-LEVEL RULE IS SO NARROW. Three attempts at "flag every
Persian→Latin boundary without an RLM" all failed, in both directions,
and the failures are worth recording because they are the reason this
tool does not claim that rule:

  - `بی‌ACK` (Persian «without» + ZWNJ + Latin term) is CORRECT Persian
    and was flagged. 67 such lines exist across docs/.
  - `کارکرد36MHz` (a genuinely broken run) was MISSED, because a digit
    sits between the Persian and the Latin.

The reason is not a bad regex. It is rule N1 of the Unicode Bidi
Algorithm: a neutral between two runs takes the PARAGRAPH direction, so
`سقف ADC` (space) and `سقف‌ADC` (ZWNJ) resolve differently, and whether
a given join is broken depends on the rendered context, not the bytes.
Measuring it needs a bidi implementation, not a pattern. So P1 was
removed rather than shipped wrong.

WHAT REMAINS, and why each one IS decidable:

  P2  RLM inside a fenced code block. Code is Latin and must stay
      byte-clean; an invisible control byte there is a bug, full stop.
      No rendering context changes that.
  P3  Mixed digit systems inside one number ("۳6", "2۵"). Pure byte
      fact -- the two sets are disjoint codepoint ranges.
  P4  A Latin word with a Persian suffix glued on ("guardهای"). Here the
      boundary is inside a single whitespace-delimited token, so N1 has
      no neutral to work with and the reordering is deterministic.

P4 is the one that catches a real authoring mistake, and it is where
every hit in this repo's own my-round files came from.

USAGE
    python3 tools/persian_bidi_lint.py FILE [FILE ...]
    python3 tools/persian_bidi_lint.py --all
    python3 tools/persian_bidi_lint.py --selftest    # check the checker

EXIT
    0  no problems
    1  at least one problem, or a failed self-test
"""

from __future__ import annotations

import io
import os
import re
import sys

RLM = "\u200f"
LRM = "\u200e"
ZWNJ = "\u200c"

# Arabic-script letters as used by Persian.
FA_LETTER = r"[\u0620-\u064a\u066e-\u06d3\u06fa-\u06ff]"

PERSIAN_DIGIT = r"[۰-۹]"
ASCII_DIGIT = r"[0-9]"

# P3: the two digit sets interleaved inside one number.
P3 = re.compile(
    PERSIAN_DIGIT + r"+[,٬.]?" + ASCII_DIGIT
    + r"|" + ASCII_DIGIT + r"+[,.]?" + PERSIAN_DIGIT
)

# P4: one whitespace-delimited token, Latin run + Persian run, nothing
# between. The lookbehind stops the pattern from starting mid-Latin-word
# (which produced 69 false positives on correct pre-existing lines).
P4 = re.compile(
    r"(?<![A-Za-z0-9_])[A-Za-z][A-Za-z0-9_]*" + FA_LETTER
    + r"|" + FA_LETTER + r"[A-Za-z]"
)

CLASSES = {
    "P2": "RLM inside a fenced code block",
    "P3": "mixed digit systems inside one number",
    "P4": "Latin word with a Persian suffix glued on",
}


def _has_persian(line: str) -> bool:
    return re.search(FA_LETTER, line) is not None


def lint_text(text: str, name: str = "<text>"):
    """Return (errors, warnings); each a list of (line_no, cls, detail)."""
    errors = []
    warnings = []
    in_fence = False
    for ln, line in enumerate(text.split("\n"), 1):
        stripped = line.lstrip()
        if stripped.startswith("```"):
            in_fence = not in_fence
            continue

        if in_fence:
            if RLM in line:
                errors.append((ln, "P2", "RLM inside fenced code"))
            continue

        # Inline code spans are skipped for the same reason fences are:
        # a document that DOCUMENTS the rule has to be able to show the
        # broken shape. The linter flagged its own examples twice before
        # this line existed.
        scan = re.sub(r"`[^`]*`", lambda m: " " * len(m.group(0)), line)

        if not _has_persian(scan):
            continue

        if P3.search(scan):
            errors.append((ln, "P3", "mixed digit systems"))

        m4 = P4.search(scan)
        if m4:
            errors.append((ln, "P4", repr(m4.group(0))))

    return errors, warnings


def read_text(path: str) -> str:
    with io.open(path, "r", encoding="utf-8-sig", errors="replace") as f:
        return f.read()


def _selftest() -> int:
    """A checker nobody checks stops working silently.

    Each case is a real shape from this repo, reduced to one line. The
    two "correct" cases are the ones that broke earlier versions.
    """
    cases = [
        ("correct: Persian, space, Latin",        "سقف ADC است",                    False),
        ("correct: Persian + ZWNJ + Latin",       "بی" + ZWNJ + "ACK همراه STOP",   False),
        ("correct: RLM + Latin + ZWNJ + suffix",  RLM + "ADC" + ZWNJ + "های",       False),
        ("correct: fenced code skipped",          "```\nx = ADC\n```",               False),
        ("correct: pure Latin line",              "port_rate_ceiling_hz()",         False),
        ("P4: Latin + Persian suffix",            "guardهای خروجی",                 True),
        ("P4: Persian + Latin glued",             "ریRootPath فریز",                True),
        ("P3: mixed digit systems",               "عدد ۳6 است",                     True),
        ("P2: RLM inside a fence",                "```\n" + RLM + "x\n```",         True),
        ("correct: broken shape inside inline code", "شکل خراب `guardهای` است",       False),
        ("P4 still fires outside inline code",    "این guardهای خراب است",          True),
    ]
    bad = 0
    for name, text, want in cases:
        errs, _ = lint_text(text)
        got = bool(errs)
        if got != want:
            print("  FAIL: %-40s want=%-5s got=%-5s %r"
                  % (name, want, got, errs))
            bad += 1
    if bad:
        print("persian_bidi_lint SELFTEST: %d/%d FAILED" % (bad, len(cases)))
        return 1
    print("persian_bidi_lint SELFTEST: %d/%d ok" % (len(cases), len(cases)))
    return 0


def _iter_repo_files():
    for root, dirs, names in os.walk("."):
        dirs[:] = [d for d in dirs
                   if d not in (".git", "node_modules", "build", "dist",
                                "bin", "obj", ".vs")]
        for n in names:
            if n.endswith((".md", ".txt")):
                yield os.path.join(root, n)


def main(argv):
    if "--selftest" in argv:
        return _selftest()

    want_all = "--all" in argv
    argv = [a for a in argv if a not in ("--all", "--strict")]

    files = list(_iter_repo_files()) if want_all else []
    files.extend(argv)

    if not files:
        print("usage: persian_bidi_lint.py FILE... | --all | --selftest")
        return 2

    total = 0
    checked = 0
    for path in sorted(set(files)):
        if not os.path.isfile(path):
            continue
        try:
            text = read_text(path)
        except OSError:
            continue
        checked += 1
        errors, _ = lint_text(text, path)
        if not errors:
            continue
        print("\n%s" % path)
        seen = set()
        for ln, cls, detail in sorted(errors):
            if (ln, cls) in seen:
                continue
            seen.add((ln, cls))
            print("  L%-6d %-3s %-44s %s" % (ln, cls, CLASSES[cls], detail))
        total += len(errors)

    print()
    print("persian_bidi_lint: %d file(s) checked, %d problem(s)"
          % (checked, total))
    if total:
        print("  see docs/PERSIAN_WRITING_RULES.md")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
