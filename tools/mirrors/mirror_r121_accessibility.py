#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R121 mirror — the accessibility-escape round (his CS0051).

THE DISEASE (mine, R117): DecoderWindow.Refresh is PUBLIC on a
PUBLIC window and took IEnumerable<DecodeRowItem> — but
DecodeRowItem was INTERNAL. C#'s consistency law: a signature type
must be at least as accessible as the member exposing it. The R120
seam audit verified the type EXISTED and was reachable (internal
IS reachable in-assembly) — it never asked whether it may legally
APPEAR in a public signature. His compiler asked.

THE LAW: A PUBLIC SURFACE CARRIES ONLY PUBLIC TYPES. A display DTO
shared between windows is public currency — declare it public, or
keep the consuming member no more accessible than the type.

THE SWEEP: per assembly (App here), learn every type's declared
accessibility (top-level defaults internal, nested private), then
walk braces tracking the enclosing-class accessibility stack; a
`public` member header scanned while EVERY enclosing class is
public may not mention a less-accessible type (same-file names or
the qualified Outer.Inner form). Members INSIDE a less-accessible
class are capped by it (their `public` is not a public surface —
the private rows' public constructors are the standing example),
so they are never flagged.
"""
import os
import re
import sys

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


# ----------------------------------------------------------------------
# tokenize (comments/strings blanked; the R120 tokenizer's lessons:
# numbers + digraphs are real tokens)
# ----------------------------------------------------------------------
def _strip(text):
    out = []
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i))
            i = j
        elif c == "/" and nxt == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append("".join("\n" if ch == "\n" else " " for ch in text[i:j]))
            i = j
        elif c == '"' or (c in "@$" and nxt == '"'):
            verbatim = c == "@"
            if c in "@$":
                out.append(" ")
                i += 1
                c = text[i]
            out.append(" ")
            i += 1
            while i < n:
                if not verbatim and text[i] == "\\":
                    out.append("  ")
                    i += 2
                    continue
                if verbatim and text[i] == '"' and i + 1 < n and text[i + 1] == '"':
                    out.append("  ")
                    i += 2
                    continue
                ch = text[i]
                out.append("\n" if ch == "\n" else " ")
                i += 1
                if ch == '"':
                    break
        elif c == "'":
            out.append(" ")
            i += 1
            while i < n:
                if text[i] == "\\":
                    out.append("  ")
                    i += 2
                    continue
                ch = text[i]
                out.append("\n" if ch == "\n" else " ")
                i += 1
                if ch == "'":
                    break
        else:
            out.append(c)
            i += 1
    return "".join(out)


_TOKEN = re.compile(
    r"0[xX][0-9A-Fa-f][0-9A-Fa-f_]*|[0-9][0-9_]*(\.[0-9][0-9_]*)?([eE][+-]?[0-9]+)?"
    r"|[A-Za-z_][A-Za-z0-9_]*|==|!=|<=|>=|&&|\|\||=>|\{\}|\{|\}|\(|\)|\.|,|;|=|<|>")


def _tokens(text):
    clean = _strip(text)
    out = []
    line = 1
    prev = 0
    for m in _TOKEN.finditer(clean):
        pos = m.start()
        line += clean.count("\n", prev, pos)
        prev = pos
        out.append((m.group(0), line))
    return out


_ACCESS = {"public", "private", "protected", "internal"}
_MODS = {"sealed", "static", "abstract", "partial", "readonly",
         "unsafe", "new", "virtual", "override", "extern", "async",
         "volatile", "const", "event"}
_TYPE_KW = {"class", "struct", "interface", "enum"}


def _type_declarations(tokens):
    """token-index of NAME -> (name, accessibility, brace-for-body-follows).

    Accessibility: the explicit modifier when present; defaults are
    decided by the caller (needs nesting depth)."""
    decls = {}
    n = len(tokens)

    def tok(i):
        return tokens[i][0] if 0 <= i < n else ""

    for i in range(n):
        if tok(i) not in _TYPE_KW:
            continue
        name = tok(i + 1)
        if not (name[:1].isalpha() or name[:1] == "_"):
            continue
        # walk back over modifiers to an accessibility token
        acc = None
        j = i - 1
        while tok(j) in _MODS or tok(j) in _ACCESS:
            if tok(j) in _ACCESS:
                acc = tok(j)
                break
            j -= 1
        decls[i + 1] = (name, acc)
    return decls


def sweep_files(file_texts):
    """file_texts: {label: text}. Returns [(label, line, type_name)] —
    public-surface mentions of a less-accessible type."""
    # universe per file (same-file simple names) + qualified map
    per_file = {}
    qualified = {}      # (outer, inner) -> inner accessibility
    tokenized = {}
    for label, text in file_texts.items():
        toks = _tokens(text)
        tokenized[label] = toks
        decls = _type_declarations(toks)

        def tok(i, toks=toks):
            return toks[i][0] if 0 <= i < len(toks) else ""

        # nesting: a decl is nested iff a previous type body encloses it
        stack = []              # names of enclosing types
        pending_type = None     # (name, acc) awaiting its '{'
        acc_of = {}
        for i in range(len(toks)):
            if i in decls:
                name, acc = decls[i]
                nested = len(stack) > 0
                if acc is None:
                    acc = "private" if nested else "internal"
                acc_of[name] = acc
                if nested:
                    qualified[(stack[-1], name)] = acc
                pending_type = name
                continue
            t = tok(i)
            if t == "{":
                stack.append(pending_type)
                pending_type = None
            elif t == "}":
                if stack:
                    stack.pop()
            elif t == ";":
                pending_type = None
        per_file[label] = acc_of

    problems = []
    for label, text in file_texts.items():
        toks = tokenized[label]
        decls = _type_declarations(toks)
        acc_same_file = per_file[label]

        def tok(i, toks=toks):
            return toks[i][0] if 0 <= i < len(toks) else ""

        def is_less_accessible(name, outer):
            if outer is not None:
                acc = qualified.get((outer, name))
                return acc is not None and acc != "public"
            acc = acc_same_file.get(name)
            return acc is not None and acc != "public"

        # walk: frames track whether each '{' opens a type and its acc
        frames = []             # (is_type, accessibility or None)
        pending = None          # (name, acc) of a type awaiting '{'
        i = 0
        n = len(toks)
        while i < n:
            if i in decls:
                name, acc = decls[i]
                nested = any(f[0] for f in frames)
                if acc is None:
                    acc = "private" if nested else "internal"
                pending = (name, acc)
                i += 1
                continue
            t = tok(i)
            if t == "{":
                frames.append((pending is not None,
                               pending[1] if pending else None))
                pending = None
                i += 1
                continue
            if t == "}":
                if frames:
                    frames.pop()
                i += 1
                continue
            if t == ";":
                pending = None
                i += 1
                continue
            if t == "public":
                # public surface only if every enclosing type is public
                if all((not f[0]) or f[1] == "public" for f in frames):
                    # scan the header: until '{' ';' '=' at paren depth 0
                    j = i + 1
                    depth = 0
                    header = []
                    while j < n:
                        u = tok(j)
                        if u == "(":
                            depth += 1
                        elif u == ")":
                            depth -= 1
                        elif depth == 0 and u in ("{", ";", "="):
                            break
                        header.append(j)
                        j += 1
                    # the member's own name: identifier before first '(',
                    # else the last identifier of the header (property…)
                    idents = [k for k in header
                              if (tok(k)[:1].isalpha() or tok(k)[:1] == "_")]
                    member_name_idx = None
                    for k in header:
                        if tok(k) == "(":
                            before = [x for x in idents if x < k]
                            if before:
                                member_name_idx = before[-1]
                            break
                    if member_name_idx is None and idents:
                        member_name_idx = idents[-1]
                    for k in idents:
                        if k == member_name_idx:
                            continue          # the ctor/member's own name
                        name = tok(k)
                        outer = tok(k - 2) if tok(k - 1) == "." else None
                        if is_less_accessible(name, outer):
                            problems.append((label, toks[k][1],
                                             (outer + "." if outer else "") + name))
                i += 1
                continue
            i += 1
    # de-dupe (a name may appear twice in one signature)
    out, seen = [], set()
    for p in problems:
        if p not in seen:
            seen.add(p)
            out.append(p)
    return out


# ----------------------------------------------------------------------
# fixtures
# ----------------------------------------------------------------------
BROKEN = {
    "a.cs": """
    public class Outer
    {
        internal sealed class RowItem { public string Text; }
    }
    public class Window2
    {
        public void Refresh(System.Collections.Generic.IEnumerable<Outer.RowItem> rows) { }
    }
    """,
}
HEALTHY_PUBLIC = {
    "a.cs": """
    public class Outer
    {
        public sealed class RowItem { public string Text; }
    }
    public class Window2
    {
        public void Refresh(System.Collections.Generic.IEnumerable<Outer.RowItem> rows) { }
    }
    """,
}
HEALTHY_CAPPED = {
    "a.cs": """
    public class Outer
    {
        private sealed class RowItem
        {
            public RowItem(string t) { }
            public RowItem Clone() { return null; }
            public string Text { get; set; }
        }
    }
    """,
}
BROKEN_SAME_FILE = {
    "a.cs": """
    public class Outer
    {
        private sealed class Secret { }
        public Secret Leaks() { return null; }
    }
    """,
}

law(1, "THE DISEASE, CAUGHT (his CS0051 verbatim): an INTERNAL "
       "nested DTO in a public method's parameter list (qualified "
       "Outer.RowItem) is flagged",
    sweep_files(BROKEN) != [] and sweep_files(BROKEN)[0][2].endswith("RowItem"),
    "sweep said %r" % (sweep_files(BROKEN),))

law(2, "THE FIX'S SHAPE IS CLEAN: the same signature over a PUBLIC "
       "nested DTO passes (the R121 fix exactly)",
    sweep_files(HEALTHY_PUBLIC) == [],
    "sweep said %r" % (sweep_files(HEALTHY_PUBLIC),))

law(3, "CAPPED MEMBERS ARE NOT A PUBLIC SURFACE: a private row "
       "class's public constructor/methods/properties (the codebase "
       "has 34 such rows) never flag — their effective accessibility "
       "is the class's own",
    sweep_files(HEALTHY_CAPPED) == [],
    "sweep said %r" % (sweep_files(HEALTHY_CAPPED),))

law(4, "THE SAME-FILE FORM: a public method of the OUTER class "
       "returning its own private nested type flags too (CS0050's "
       "twin — the escape needs no second file)",
    sweep_files(BROKEN_SAME_FILE) != [],
    "sweep said %r" % (sweep_files(BROKEN_SAME_FILE),))

# ----------------------------------------------------------------------
# the real assembly
# ----------------------------------------------------------------------
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
APP = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App")
texts = {}
for base, _dirs, names in os.walk(APP):
    for nm in names:
        if nm.endswith(".cs"):
            p = os.path.join(base, nm)
            texts[os.path.relpath(p, APP)] = open(p, "r", encoding="utf-8-sig").read()
found = sweep_files(texts)
law(5, "THE REAL ASSEMBLY IS CLEAN: no public surface in OcsFFT.App "
       "(%d files) carries a less-accessible type — the battery now "
       "breaks where his wpftmp compile broke" % len(texts),
    found == [],
    "escapes: %r" % (found[:8],))

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
