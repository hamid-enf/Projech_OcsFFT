#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
cs_definite_assignment.py  --  R601

A narrow lint for ONE C# compile error this repository cannot otherwise catch:

    CS0165: Use of unassigned local variable 'x'

...in its most seductive form, where an `out` argument sits in the RIGHT
operand of `&&` (or `||`) and the value is read afterwards:

    NativeViewport half, back;
    bool trip = Try(start, out half)          // left  operand: always runs
             && Try(half,  out back);         // right operand: MAY be skipped
    Check(trip && back.XMin == 2.0);          // <-- CS0165 on 'back'

Reading it "feels" safe because `trip` can only be true if the right operand
ran.  The C# definite-assignment rules do not reason that way: a variable is
definitely assigned after `a && b` only if it is definitely assigned after `a`
alone, so `back` is NOT definitely assigned and the compiler refuses the read.

WHY THIS TOOL EXISTS
--------------------
This sandbox has no .NET toolchain, and the project's only compiler of record
is the owner's machine.  Five rounds of self-test code (R595..R600) were
written, mirrored and shipped before anything was ever compiled; the very
first real build failed on exactly this pattern, in R596's navigation
round trip.  A lint is the only defence available here.

Like tools/mirror_integrity.py this is deliberately a SEPARATE, sub-second
tool rather than a line in tools/static_checks.py: it must stay cheap enough
to run after every edit to a .cs file.

WHY ONLY ASSIGNMENT STATEMENTS ARE EXAMINED
-------------------------------------------
An earlier draft of this tool also flagged `out` inside `if (...)` headers and
reported 124 hazards across a solution that compiles cleanly today.  Every one
of them was the legal guard idiom:

    double low, high;
    if (!TryFinite(entry, "left", out low) || !TryFinite(entry, "top", out high))
        return null;
    // both ARE definitely assigned here

That is sound C#: when a `||` chain evaluates to FALSE every operand has run,
so on the fall-through path each `out` has happened.  The same holds for a
`&&` chain that evaluates TRUE and a read inside the governed block.  Flagging
those would bury the real signal under noise, so the tool now looks ONLY at
statements that ASSIGN the boolean to a local:

    bool trip = A(out p) && B(out q);   // q is NOT definitely assigned after this

That is the shape that actually shipped broken, and it is the shape where the
short circuit and the later read are separated by a statement boundary.

HONEST LIMITS -- read these before trusting a clean run
-------------------------------------------------------
This is a text heuristic, not a C# front end.  It checks ONE pattern and
makes no claim about any other compile error.  Specifically it does NOT model:

  * `if (A && B(out v)) { ... }` headers -- a read AFTER the closing brace is
    genuinely CS0165, but separating that from the legal guard idiom above
    needs brace-scoped flow analysis.  Deliberately not attempted.
  * ternaries, loops, try/catch, or goto.
  * generics, overloads, or anything requiring type resolution.
  * assignment through a method that takes `ref`.

A clean run means "this one trap is absent", nothing more.

Exit code 0 = clean, 1 = at least one hazard, 2 = usage error.
"""

import os
import re
import sys

DEFAULT_ROOTS = [
    os.path.join("OcsFFT_Solution", "src"),
    os.path.join("OcsFFT_Solution", "tests"),
]

# A bare local declaration: `Type name;` or `Type a, b;` with NO initialiser.
DECL = re.compile(
    r'^\s*([A-Za-z_][\w]*(?:\s*<[^;=]*?>)?(?:\s*\[\s*\])?)'   # type
    r'\s+([a-z_]\w*(?:\s*,\s*[a-z_]\w*)*)\s*;\s*$'            # one or more names
)

# Words that can start a line ending in ';' but are not declarations.
NOT_A_TYPE = {
    "return", "break", "continue", "throw", "goto", "yield",
    "else", "do", "try", "finally", "lock", "using", "case", "default",
}

# A statement that assigns to a local: `bool trip = ...;` or `trip = ...;`.
# This is what separates the broken shape from the legal `if (...) return;`
# guard idiom -- see the header comment.
ASSIGNMENT = re.compile(
    r'^\s*(?:[A-Za-z_][\w<>\[\],\.\?]*(?:\s*\[\s*\])?\s+)?'
    r'[a-z_]\w*\s*=(?!=)'
)

STATEMENT_KEYWORDS = ("if ", "if(", "while ", "while(", "for ", "for(",
                      "foreach ", "foreach(", "return ", "return(", "switch ",
                      "switch(", "else", "do ", "do{", "throw ", "using ",
                      "using(", "lock ", "lock(")

METHOD = re.compile(
    r'^\s*(?:public|private|internal|protected)'
    r'(?:\s+(?:static|sealed|override|virtual|abstract|async|unsafe|new|partial|extern))*'
    r'\s+[\w<>\[\],\.\?]+\s+(\w+)\s*\('
)


def split_statements(body_lines, first_line_no):
    """Yield (start_line, end_line, text) for each ';'-terminated statement.

    Comment-only lines are dropped so that prose like '0..48' in a '//' banner
    can never be mistaken for code.  Trailing '//' comments are trimmed, but
    only when the '//' is outside a string literal.
    """
    out = []
    buf = ""
    start = None
    for offset, raw in enumerate(body_lines):
        line = strip_comment(raw).strip()
        if not line:
            continue
        if start is None:
            start = first_line_no + offset
        buf += " " + line
        if line.endswith(";"):
            out.append((start, first_line_no + offset, buf))
            buf = ""
            start = None
    return out


def strip_comment(line):
    """Remove a trailing // comment that is not inside a string literal."""
    in_string = False
    escaped = False
    for i in range(len(line) - 1):
        ch = line[i]
        if escaped:
            escaped = False
            continue
        if ch == "\\" and in_string:
            escaped = True
            continue
        if ch == '"':
            in_string = not in_string
            continue
        if not in_string and ch == "/" and line[i + 1] == "/":
            return line[:i]
    return line


def depth_map(text):
    """Nesting depth of every character, counting ( ) [ ] { } outside strings."""
    depths = []
    depth = 0
    in_string = False
    in_char = False
    escaped = False
    for ch in text:
        if escaped:
            escaped = False
            depths.append(depth)
            continue
        if ch == "\\" and (in_string or in_char):
            escaped = True
            depths.append(depth)
            continue
        if ch == '"' and not in_char:
            in_string = not in_string
            depths.append(depth)
            continue
        if ch == "'" and not in_string:
            in_char = not in_char
            depths.append(depth)
            continue
        if in_string or in_char:
            depths.append(depth)
            continue
        if ch in "([{":
            depth += 1
            depths.append(depth)
        elif ch in ")]}":
            depths.append(depth)
            depth -= 1
        else:
            depths.append(depth)
    return depths


def short_circuits_before(text, out_position, depths):
    """True if an && / || can skip the `out` at out_position.

    A short circuit only reaches the `out` when the operator sits at a
    SHALLOWER nesting depth than the out argument itself.  An && or || inside
    a nested call, a lambda or a `delegate { ... }` body passed as an earlier
    argument is irrelevant -- it cannot stop the outer call from running.
    """
    out_depth = depths[out_position]
    for m in re.finditer(r'&&|\|\|', text[:out_position]):
        if depths[m.start()] < out_depth:
            return True
    return False


def method_bodies(lines):
    """Crude split into (name, start_index, end_index) spans, one per method."""
    heads = []
    for i, line in enumerate(lines):
        m = METHOD.match(line)
        if m:
            heads.append((m.group(1), i))
    spans = []
    for k, (name, start) in enumerate(heads):
        end = heads[k + 1][1] - 1 if k + 1 < len(heads) else len(lines) - 1
        spans.append((name, start, end))
    return spans


def scan_text(text, path):
    lines = text.split("\n")
    hazards = []

    for name, start, end in method_bodies(lines):
        body = lines[start:end + 1]

        declared = {}
        for offset, raw in enumerate(body):
            line = strip_comment(raw)
            m = DECL.match(line)
            if not m:
                continue
            if m.group(1).split()[0] in NOT_A_TYPE:
                continue
            for var in m.group(2).split(","):
                declared[var.strip()] = start + offset + 1

        if not declared:
            continue

        statements = split_statements(body, start + 1)

        for var, decl_line in declared.items():
            out_guarded = re.compile(r'\bout\s+' + re.escape(var) + r'\b')
            safe_assign = False
            hazard = None

            for (a, b, text_of) in statements:
                stripped = text_of.strip()
                is_guard = stripped.startswith(STATEMENT_KEYWORDS)
                is_assignment = bool(ASSIGNMENT.match(stripped)) and not is_guard
                depths = depth_map(text_of)

                for m in out_guarded.finditer(text_of):
                    short_circuited = short_circuits_before(text_of, m.start(), depths)
                    if short_circuited and is_assignment:
                        if hazard is None and not safe_assign:
                            hazard = (a, b)
                    elif not short_circuited:
                        safe_assign = True
                    else:
                        # Short-circuited inside an if/while guard: legal when
                        # the guard returns, and not modelled. Treat as settled
                        # so the variable is not reported on a later read.
                        safe_assign = True
                # a plain `var = ...;` also settles it
                if re.search(r'(?<![\w.])' + re.escape(var) + r'\s*=(?!=)', text_of):
                    safe_assign = True

            if hazard is None or safe_assign:
                continue

            # A read in the SAME statement, AFTER the out, is legal: within one
            # && chain the short circuit guarantees the assignment ran first.
            # Only a read in a LATER statement is the error.
            read_at = None
            for (a, b, text_of) in statements:
                if a <= hazard[1]:
                    continue
                for m in re.finditer(r'(?<![\w.])' + re.escape(var) + r'(?![\w])', text_of):
                    if re.search(r'\bout\s+$', text_of[:m.start()]):
                        continue
                    read_at = a
                    break
                if read_at:
                    break

            if read_at:
                hazards.append((path, name, var, decl_line, hazard[0], read_at))

    return hazards


def iter_cs_files(roots):
    for root in roots:
        if os.path.isfile(root) and root.endswith(".cs"):
            yield root
            continue
        for dirpath, dirnames, filenames in os.walk(root):
            dirnames[:] = [d for d in dirnames
                           if d not in ("bin", "obj", ".git", ".vs")]
            for filename in filenames:
                if filename.endswith(".cs"):
                    yield os.path.join(dirpath, filename)


def main(argv):
    roots = argv[1:] or DEFAULT_ROOTS
    roots = [r for r in roots if os.path.exists(r)]
    if not roots:
        sys.stderr.write("cs_definite_assignment: no such path\n")
        return 2

    scanned = 0
    hazards = []
    for path in iter_cs_files(roots):
        try:
            with open(path, "r", encoding="utf-8-sig", errors="replace") as handle:
                text = handle.read()
        except IOError:
            continue
        scanned += 1
        hazards.extend(scan_text(text, path))

    print("cs_definite_assignment: scanned %d .cs files" % scanned)
    if not hazards:
        print("cs_definite_assignment: no 'out after &&' hazards found")
        return 0

    print("")
    print("CS0165 HAZARD -- an 'out' in the right operand of && / || is NOT")
    print("definitely assigned afterwards, and the value is read later:")
    print("")
    for path, method, var, decl_line, out_line, read_line in hazards:
        print("  %s" % path)
        print("      method %s, local '%s' declared L%d" % (method, var, decl_line))
        print("      assigned only in a short-circuited operand at L%d" % out_line)
        print("      read at L%d  ->  the compiler will refuse this" % read_line)
        print("")
    print("cs_definite_assignment: %d hazard(s)" % len(hazards))
    return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
