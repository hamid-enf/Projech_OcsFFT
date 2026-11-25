# -*- coding: utf-8 -*-
"""Statements the compiler can never reach — the class of defect this
battery is structurally blind to.

WHY THIS TOOL EXISTS. The sandbox has no dotnet, csc or mono, so 570
checks read C# as text and none of them can ask the compiler anything.
The owner pasted a build log and it carried one warning the battery had
never seen in any round:

    LiveIngestBuffer.cs(530,13): warning CS0162: Unreachable code detected

It was `_nextIsSeam = true;` sitting after `return discarded;` inside
Reset() — in the live capture buffer, on the data-continuity path. The
seam still reached the consumer (ResetFor(true) marks the block, and
the self-test proves it), so this was state hygiene rather than a live
hole; but nothing here could have told us that, because nothing here
could see the statement was dead.

THE RULE. Inside one block, anything substantive after an unconditional
terminator — return, break, continue, throw, goto — is unreachable.

THE ONE EXEMPTION, AND IT WAS EARNED BY MEASUREMENT. A C# local
function may be declared after a return: it is hoisted, so it is
reachable by call even though it follows the terminator textually.
I2sDecoder.cs:233 does exactly this with `void SampleWord(...)`. The
first draft of this census flagged it; the owner's compiler reported
only ONE CS0162 for the whole solution, which is how the false positive
was caught rather than argued about. A declaration with a body is a
declaration, not a statement.

Strings, chars, verbatim strings and both comment forms are blanked
before the walk, and blocks are walked by brace — never by regex over
raw source.
"""

import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SCAN_ROOTS = (os.path.join("OcsFFT_Solution", "src"),)

TERMINATOR = re.compile(
    r"(?:^|[;{}:])\s*(return\b[^;{}]*;|break\s*;|continue\s*;"
    r"|throw\b[^;{}]*;|goto\s+\w+\s*;)")

# A local function: optional modifiers, a return type, a name, a
# parameter list, then a BODY. The body is what separates it from a
# statement -- an expression statement ends in ';'.
LOCAL_FUNC = re.compile(
    r"^(?:static\s+|async\s+|unsafe\s+|extern\s+)*"
    r"[A-Za-z_][\w\.<>,\[\]\?\s]*\s+[A-Za-z_]\w*\s*\([^;{}]*\)\s*\{")


def blank_literals(code):
    """Replace comments and literals with spaces, preserving newlines."""
    out, i, n = [], 0, len(code)
    while i < n:
        c = code[i]
        if c == "/" and i + 1 < n and code[i + 1] == "/":
            j = code.find("\n", i)
            j = n if j < 0 else j
        elif c == "/" and i + 1 < n and code[i + 1] == "*":
            j = code.find("*/", i + 2)
            j = n if j < 0 else j + 2
        elif c == "@" and i + 1 < n and code[i + 1] == '"':
            j = i + 2
            while j < n:
                if code[j] == '"':
                    if j + 1 < n and code[j + 1] == '"':
                        j += 2
                        continue
                    j += 1
                    break
                j += 1
        elif c in "\"'":
            q, j = c, i + 1
            while j < n:
                if code[j] == "\\":
                    j += 2
                    continue
                if code[j] == q:
                    j += 1
                    break
                if code[j] == "\n":
                    break
                j += 1
        else:
            out.append(c)
            i += 1
            continue
        out.append("".join(ch if ch == "\n" else " " for ch in code[i:j]))
        i = j
    return "".join(out)


def scan_text(raw):
    """Unreachable statements in one compilation unit: (line, text, why)."""
    code = blank_literals(raw)
    lines = raw.splitlines()
    hits, depth, after = [], 0, {}
    i, n = 0, len(code)
    while i < n:
        ch = code[i]
        if ch == "{":
            depth += 1
            after.pop(depth, None)
            i += 1
            continue
        if ch == "}":
            after.pop(depth, None)
            depth -= 1
            i += 1
            continue
        m = TERMINATOR.match(code, max(0, i - 1)) or TERMINATOR.match(code, i)
        if m and m.start(1) >= i - 1:
            # R698: a terminator that FOLLOWS a terminator is itself
            # unreachable, and this branch used to swallow it -- it only
            # ever re-armed `after`, so `return a; return b;` reported
            # nothing while `return a; x = 1;` reported correctly. The
            # dead statement this census exists to find is no less dead
            # for being another return.
            #
            # Found by leaving exactly that shape behind while rewriting
            # UartBytes.ObservedIdleBefore: the census walked 545 files,
            # said zero, and the leftover `return true;` was still there.
            if depth in after and after[depth] < m.start(1):
                ln = code.count("\n", 0, m.start(1)) + 1
                hits.append((ln, lines[ln - 1].strip()[:100]))
            after[depth] = m.end(1)
            i = m.end(1)
            continue
        if ch.strip() and depth in after and after[depth] < i:
            tail = code[i:i + 400]
            if code[i:i + 5] == "case " or code[i:i + 8] == "default:" \
                    or ch == "#":
                after.pop(depth, None)          # a label re-enters the block
                i += 1
                continue
            ln = code.count("\n", 0, i) + 1
            if LOCAL_FUNC.match(tail):
                after.pop(depth, None)          # hoisted; reachable by call
                i += 1
                continue
            hits.append((ln, lines[ln - 1].strip()[:100]))
            after.pop(depth, None)
        i += 1
    return hits


def census():
    found = []
    for rel in SCAN_ROOTS:
        for dirpath, _dirs, files in os.walk(os.path.join(ROOT, rel)):
            for name in sorted(files):
                if not name.endswith(".cs"):
                    continue
                path = os.path.join(dirpath, name)
                raw = open(path, encoding="utf-8-sig",
                           errors="replace").read()
                for line, text in scan_text(raw):
                    found.append((os.path.relpath(path, ROOT), line, text))
    return found


def problems():
    out = []
    for path, line, text in census():
        out.append("%s:%d is unreachable: %s" % (path, line, text))
    return out


def main():
    found = census()
    scanned = sum(1 for rel in SCAN_ROOTS
                  for _d, _s, fs in os.walk(os.path.join(ROOT, rel))
                  for f in fs if f.endswith(".cs"))
    print("unreachable_code: %d C# files walked" % scanned)
    for path, line, text in found:
        print("   %s:%d  %s" % (path, line, text))
    print("unreachable statements: %d" % len(found))
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
