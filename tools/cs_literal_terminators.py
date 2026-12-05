#!/usr/bin/env python3
"""cs_literal_terminators.py -- a text splice must not eat a semicolon.

R694 shipped a build that failed with exactly one error:

    BuildInfo.cs(31,1682): error CS1002: ; expected

The line was 1681 characters long.  It ended with the closing quote of a long
const string and no semicolon, because the edit that replaced the Tag used
Python's str.index('";') to find the END of the old value -- which matches the
quote AND the semicolon -- and then wrote back only '"'.  Every character was
'present'; the file simply did not compile.

This is the failure mode the whole toolset keeps tripping on: an edit made by
pattern-matching text rather than by parsing syntax.  The static guards did not
catch it because none of them parse string literals at all -- they all work on
the assumption that the file is at least *lexically* a C# file, and a missing
semicolon breaks nothing inside a string.  So the fix is a lexer, shallow but
real: walk each file, track whether we are inside a string, a character
literal, or a comment, and check the few grammar facts that a text splince can
break:

  1. every file's string literals close               (unterminated string)
  2. every `const <type> <Name> = "...."` ends in ';'  (this round's bug)
  3. every namespace/class body closes                (brace balance, outside strings)

Deliberately NOT a compiler.  It cannot check types, cannot see across files,
and will not tell you a member exists.  It catches exactly the class of damage
that an automated text edit does: a terminator swallowed at a splice point.

Exit 1 on any finding.  Run it after any scripted edit, which is precisely when
nobody is reading the whole file.

Usage:
  python3 tools/cs_literal_terminators.py            # whole source tree
  python3 tools/cs_literal_terminators.py FILE ...   # just these files
  python3 tools/cs_literal_terminators.py --self-test  # prove it can fail
"""
import os
import subprocess
import sys

ROOT = None


def find_root():
    """Ask git, never guess from __file__ -- the preflight's own lesson."""
    g = os.environ.get("GATE_ROOT")
    if g:
        return g
    try:
        out = subprocess.check_output(
            ["git", "rev-parse", "--show-toplevel"],
            cwd=os.path.dirname(os.path.abspath(__file__)) or ".",
            stderr=subprocess.DEVNULL,
        )
        return out.decode("utf-8", "replace").strip()
    except Exception:
        return os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def strip_code(text):
    """Return (code_only, problems).

    code_only has comments and string/char literal CONTENTS blanked out, so
    braces and semicolons inside them cannot confuse the structural pass.
    problems lists unterminated literals.
    """
    out = []
    problems = []
    i = 0
    n = len(text)
    line = 1
    state = None  # None | 'str' | 'verbatim' | 'char' | 'line_comment' | 'block_comment'
    start_line = 0
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""

        if c == "\n":
            line += 1
            if state == "line_comment":
                state = None
            out.append("\n")
            i += 1
            continue

        if state is None:
            if c == "/" and nxt == "/":
                state = "line_comment"
                out.append("  ")
                i += 2
                continue
            if c == "/" and nxt == "*":
                state = "block_comment"
                out.append("  ")
                i += 2
                continue
            # verbatim @"..." or interpolated $"..."
            if c == "@" and nxt == '"':
                state = "verbatim"
                start_line = line
                out.append(" "); out.append(" ")
                i += 2
                continue
            if c == '"':
                state = "str"
                start_line = line
                out.append(" ")
                i += 1
                continue
            if c == "'":
                state = "char"
                start_line = line
                out.append(" ")
                i += 1
                continue
            out.append(c)
            i += 1
            continue

        if state == "line_comment":
            out.append(" ")
            i += 1
            continue

        if state == "block_comment":
            if c == "*" and nxt == "/":
                state = None
                out.append("  ")
                i += 2
                continue
            out.append(" ")
            i += 1
            continue

        if state == "str":
            if c == "\\":
                out.append("  ")
                i += 2
                continue
            if c == '"':
                state = None
                i += 1
                out.append(" ")
                continue
            out.append(" ")
            i += 1
            continue

        if state == "verbatim":
            if c == '"' and nxt == '"':
                out.append("  ")
                i += 2
                continue
            if c == '"':
                state = None
                i += 1
                out.append(" ")
                continue
            out.append(" ")
            i += 1
            continue

        if state == "char":
            if c == "\\":
                out.append("  ")
                i += 2
                continue
            if c == "'":
                state = None
                i += 1
                out.append(" ")
                continue
            out.append(" ")
            i += 1
            continue

    if state in ("str", "verbatim", "char"):
        kind = {"str": "string", "verbatim": "verbatim string", "char": "char literal"}[state]
        problems.append("line %d: a %s literal is never closed" % (start_line, kind))
    elif state == "block_comment":
        problems.append("a /* block comment is never closed")

    return "".join(out), problems


CONST_RE = None


def check_file(path):
    """Return list of problem strings for one file."""
    try:
        text = open(path, encoding="utf-8").read()
    except UnicodeDecodeError:
        text = open(path, encoding="utf-8", errors="replace").read()

    code, problems = strip_code(text)
    rel = os.path.relpath(path, ROOT)

    # 1. brace balance, outside literals and comments
    depth = 0
    for ch in code:
        if ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
            if depth < 0:
                problems.append("a '}' closes more than was opened")
                break
    if depth > 0:
        problems.append("%d unclosed '{'" % depth)

    # 2. constant / field declarations whose initialiser is a plain string
    #    must be followed by ';'
    #
    #    Work on the ORIGINAL text (we need to see the literal) but use the
    #    blanked code to find where statements end.  A declaration is:
    #        [modifiers] const/static/readonly Type Name = "...";
    #    If the character closing the literal is followed (ignoring spaces and
    #    a trailing //comment) by anything other than ';' or ',' -> missing.
    import re
    line_starts = [0]
    for m in re.finditer("\n", text):
        line_starts.append(m.end())

    def lineno(pos):
        lo, hi = 0, len(line_starts) - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if line_starts[mid] <= pos:
                lo = mid
            else:
                hi = mid - 1
        return lo + 1

    for m in re.finditer(
        r"^[ \t]*(?:\[[^\]]*\][ \t]*)*(?:public|internal|private|protected)?[ \t]*"
        r"(?:static[ \t]+)?(?:readonly[ \t]+)?(?:const[ \t]+)?"
        r"[A-Za-z_][\w\.<>,\[\]\?]*[ \t]+[A-Za-z_]\w*[ \t]*=[ \t]*\"",
        text,
        re.M,
    ):
        # A default parameter value looks identical to a field initialiser.
        # At the match position, if the enclosing open bracket is '(' rather
        # than a '{', this is a parameter list -- not a declaration.
        # Track the INNERMOST open bracket -- counters cannot answer this,
        # because a namespace and a class already put two '{' on the stack and
        # "1 paren vs 2 braces" says nothing about which is innermost.
        stack = []
        for ch in code[:m.start()]:
            if ch in "({[":
                stack.append(ch)
            elif ch in ")}]":
                if stack:
                    stack.pop()
        if stack and stack[-1] == "(":
            continue
        # The literal is the START of an initialiser, not the end of it:
        #     static readonly string X = "a" + b + "c";     <- spans lines
        #     public const string Tag = "long ... text";    <- ends here
        # So scan forward from the '=' to the statement terminator, honouring
        # string literals, and demand that the statement ends in ';'.
        j = m.end() - 1                      # at the opening quote
        depth = 0
        end = None
        while j < len(text):
            ch = text[j]
            if ch == '"':
                # skip this literal
                j += 1
                while j < len(text):
                    if text[j] == "\\":
                        j += 2
                        continue
                    if text[j] == '"' or text[j] == "\n":
                        break
                    j += 1
                if j < len(text) and text[j] == '"':
                    j += 1
                continue
            if ch in "([{":
                depth += 1
            elif ch in ")]}":
                if depth == 0:
                    break                    # declaration inside an argument list
                depth -= 1
            elif ch == ";" and depth == 0:
                end = j
                break
            elif ch == "\n" and depth == 0:
                # A statement may continue after ';' but a bare newline at depth 0
                # with no ';' means the declaration ran into the next line.
                # Look ahead: a line starting with '+' or '.' or '?' continues.
                # Strip any comment lines first: a statement may carry a
                # `// ...` between two `+` operands, and the continuation lives
                # after the comment, not on the next physical line.
                nxt = text[j + 1:j + 2000]
                while True:
                    nxt = nxt.lstrip(" \t\r\n")
                    if nxt.startswith("//"):
                        nl = nxt.find("\n")
                        nxt = "" if nl < 0 else nxt[nl + 1:]
                        continue
                    if nxt.startswith("/*"):
                        cend = nxt.find("*/")
                        nxt = "" if cend < 0 else nxt[cend + 2:]
                        continue
                    break
                if nxt[:1] in ("+", ".", "?", ":", "&", "|", ","):
                    j += 1
                    continue
                break
            j += 1

        if end is None:
            # Report at the declaration, but only if the terminator is truly absent
            tail = text[m.end():m.end() + 40].replace("\n", "\\n")
            problems.append(
                "line %d: declaration whose initialiser starts %r never reaches a ';'"
                % (lineno(m.start()), tail)
            )

    return ["%s: %s" % (rel, p) for p in problems]


def self_test():
    """Prove the checker fails on the exact R694 bug, and passes when fixed."""
    import tempfile

    good = (
        "namespace N {\n"
        "    public static class B {\n"
        '        public const string Tag = "hello";\n'
        '        public const string Id = "R1";\n'
        '        static readonly string X = "a\\"b";\n'
        '        // a comment with a { brace and a ; \n'
        '        /* block { comment */\n'
        '        static string Y = "unclosed brace in string { ; ";\n'
        "    }\n"
        "}\n"
    )
    bad = good.replace('"hello";', '"hello"')

    global ROOT
    d = tempfile.mkdtemp()
    ROOT = d
    gp = os.path.join(d, "Good.cs")
    bp = os.path.join(d, "Bad.cs")
    open(gp, "w", encoding="utf-8").write(good)
    open(bp, "w", encoding="utf-8").write(bad)

    ok_problems = check_file(gp)
    if ok_problems:
        print("SELF-TEST FAILED: a clean file was flagged:")
        for p in ok_problems:
            print("   ", p)
        return 1

    bad_problems = check_file(bp)
    if not bad_problems:
        print("SELF-TEST FAILED: the missing semicolon was NOT caught.")
        return 1

    print("self-test: clean file passes; missing ';' is caught")
    print("   caught:", bad_problems[0])
    return 0


def main(argv):
    global ROOT
    ROOT = find_root()

    if "--self-test" in argv:
        return self_test()

    files = [a for a in argv[1:] if not a.startswith("-")]
    if not files:
        base = os.path.join(ROOT, "OcsFFT_Solution", "src")
        files = []
        for dirpath, dirnames, filenames in os.walk(base):
            dirnames[:] = [
                d for d in dirnames
                if d not in ("bin", "obj", ".vs", "packages", "node_modules")
            ]
            for fn in filenames:
                if fn.endswith(".cs"):
                    files.append(os.path.join(dirpath, fn))

    if not files:
        print("cs_literal_terminators: no .cs files found under %s" % ROOT)
        print("  a guard that scans nothing must FAIL, not pass")
        return 1

    all_problems = []
    for f in sorted(files):
        all_problems.extend(check_file(f))

    if all_problems:
        print("cs_literal_terminators: %d problem(s) in %d file(s)"
              % (len(all_problems), len(files)))
        for p in all_problems:
            print("  ", p)
        return 1

    print("cs_literal_terminators: %d file(s) lexically sound -- every literal "
          "closes and every string-initialised declaration ends in ';'" % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
