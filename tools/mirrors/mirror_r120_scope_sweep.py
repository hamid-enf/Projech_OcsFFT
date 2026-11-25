#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R120 mirror — the compile round (his bench CS0103 x2).

THE DISEASE (mine, in the R118 cards): a new self-test block used
`codes`, a local declared inside the R282m AWG block's `using`
scope — a SIBLING block that had already closed. The name died with
its block; the build stopped at Transport (his log: CS0103, both
TFMs, and the App never even got compiled — the R113 lesson a
fourth time).

THE LAW: A SIBLING BLOCK OWNS ITS NAMES. A card block declares
every local it uses, or the shared name lives in an ENCLOSING
scope. Borrowing a name from a closed sibling is the scope twin of
the R113 diseases (the unborn plan, the name that died with its
using block).

THE SWEEP (this file): a brace-aware scope walk over the
card-hosting self-test files. It learns the file's LOCAL-NAME
UNIVERSE (every name ever introduced by a local declaration), then
flags any USE of a universe name while no live (enclosing) scope
declares it. Member accesses (x.name), calls (name(...)), and
declaration sites are not uses. Fixtures first (the honest
controls), then the real files.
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
# the sweep
# ----------------------------------------------------------------------
_PRIMITIVES = {
    "int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte",
    "bool", "double", "float", "decimal", "char", "string", "object",
    "var",
}
_KEYWORDS = _PRIMITIVES | {
    "if", "else", "for", "foreach", "while", "do", "switch", "case",
    "return", "new", "using", "try", "catch", "finally", "throw",
    "in", "out", "ref", "params", "true", "false", "null", "this",
    "base", "void", "static", "public", "private", "protected",
    "internal", "sealed", "class", "struct", "interface", "enum",
    "delegate", "event", "lock", "checked", "unchecked", "sizeof",
    "typeof", "nameof", "is", "as", "break", "continue", "default",
    "goto", "readonly", "const", "override", "virtual", "abstract",
    "async", "await", "get", "set", "add", "remove", "where",
}


def _strip(text):
    """Blank out strings, chars and comments (positions preserved)."""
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
        elif c == '"' or (c == "@" and nxt == '"') or (c == "$" and nxt == '"'):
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


# Numbers and digraph operators are tokens too — without them `1e-12`
# births a phantom identifier `e`, `0x80` births `x80`, and `a != 0`
# glues into a forged `TYPE NAME =` declaration (R120's adjudications).
_TOKEN = re.compile(
    r"0[xX][0-9A-Fa-f][0-9A-Fa-f_]*|[0-9][0-9_]*(\.[0-9][0-9_]*)?([eE][+-]?[0-9]+)?"
    r"|[A-Za-z_][A-Za-z0-9_]*|==|!=|<=|>=|&&|\|\||=>|\+\+|--|\{|\}|\(|\)|\.|,|;|=|\[|\]")


def sweep(text):
    """Return [(line, name)] uses of local-universe names outside a
    live scope that declares them."""
    clean = _strip(text)
    tokens = []
    for m in _TOKEN.finditer(clean):
        line = clean.count("\n", 0, m.start()) + 1
        tokens.append((m.group(0), line))

    # pass 1: the local-name universe + declaration positions.
    # A declaration:  TYPE NAME (=|;|,|in|of-for...)  |  var NAME
    # where TYPE is a primitive or a Capitalized/dotted/generic token run.
    decl_at = {}          # token index -> name
    universe = set()
    n = len(tokens)

    def tok(i):
        return tokens[i][0] if 0 <= i < n else ""

    def is_type_start(i):
        t = tok(i)
        return t in _PRIMITIVES or (t[:1].isupper() and t not in _KEYWORDS)

    i = 0
    while i < n:
        t = tok(i)
        # ONE declaration rule (the fast paths for for/catch were
        # removed: they skipped tokens and jumped over real decls —
        # the generic path below covers `for (int i =`, `foreach
        # (byte[] f in` ('in'), `catch (Exception ex)` (is_param)).
        # TYPE NAME (=|;|,) — TYPE may be dotted/generic/array; we accept
        # the simple two-token shape plus TYPE[] NAME.
        if is_type_start(i):
            j = i
            while tok(j + 1) == ".":        # dotted type
                j += 2
            if tok(j + 1) == "[" and tok(j + 2) == "]":
                j += 2
            name = tok(j + 1)
            after = tok(j + 2)
            prev = tok(i - 1)
            # R120 adjudication (the sweep's own false positives):
            # (B) a declaration led by an accessibility/static modifier
            # is a MEMBER, not a local — members are visible class-wide
            # and are never this disease (a local shadowing one binds
            # legally after its block). (C) `TYPE NAME )` inside parens
            # is a method PARAMETER (the last one has no comma).
            member_led = prev in ("public", "private", "protected",
                                  "internal", "static", "readonly", "const")
            is_param = after == ")" and _in_parens(tokens, i)
            if (name.isidentifier() and name not in _KEYWORDS
                    and (after in ("=", ";", ",", "in") or is_param)
                    and prev not in (".",)
                    and not member_led):
                decl_at[j + 1] = name
                universe.add(name)
                i = j + 2
                continue
        i += 1

    # pass 2: the scope walk
    problems = []
    scopes = [set()]            # the file/method sea
    brace_kinds = []            # "scope" | "init", one per '{' 
    # fields/methods at class level (depth-1 declarations) live forever:
    # we pop only scopes opened BELOW the class body — track via depth.
    depth = 0
    class_depth = None
    pending = {}                # name -> depth at which its block opened (decl before '{')
    i = 0
    while i < n:
        t = tok(i)
        if t == "{":
            # (A) an object/collection INITIALIZER brace opens no scope
            # (it follows a `new` in the same statement) and must not
            # adopt pending header names — the `using (X x = new T {...})`
            # case that orphaned `device` on the first sweep.
            if _is_initializer_brace(tokens, i):
                brace_kinds.append("init")
                i += 1
                continue
            brace_kinds.append("scope")
            depth += 1
            scopes.append(set())
            if class_depth is None and depth >= 2:
                class_depth = depth - 1
            # names declared in the header just before this brace (using/
            # foreach/catch/method params) belong to the NEW scope.
            for name in pending:
                scopes[-1].add(name)
            pending = {}
            i += 1
            continue
        if t == "}":
            kind = brace_kinds.pop() if brace_kinds else "scope"
            if kind == "scope":
                if len(scopes) > 1:
                    scopes.pop()
                depth -= 1
                pending = {k: v for k, v in pending.items() if v < depth}
            i += 1
            continue
        if i in decl_at:
            name = decl_at[i]
            # a declaration right before a '{' (using/foreach/catch head)
            # is adopted by the block it opens; else it joins this scope.
            # Look ahead: the next '{' before any ';' owned by a stmt end?
            # Approximation used by the fixtures: if the decl is inside
            # parentheses (a header), pend it; else declare in place.
            if _in_parens(tokens, i):
                pending[name] = depth
            else:
                scopes[-1].add(name)
            i += 1
            continue
        if t in universe and t not in _KEYWORDS:
            prevtok = tok(i - 1)
            nxt = tok(i + 1)
            if prevtok == "." or nxt == "(":
                i += 1
                continue
            # an initializer member (`{ Silent = true }`) names a
            # property, never a local
            if nxt == "=" and prevtok in ("{", ",") and brace_kinds and brace_kinds[-1] == "init":
                i += 1
                continue
            if not any(t in s for s in scopes) and t not in pending:
                problems.append((tokens[i][1], t))
        i += 1
    # one report per (name): the first dead use is the tell
    seen = set()
    out = []
    for line, name in problems:
        if name not in seen:
            seen.add(name)
            out.append((line, name))
    return out


def _is_initializer_brace(tokens, idx):
    """'{' opens an object/collection initializer — paren-aware (the
    R120 sweep's own lesson: the `using (X x = new T(...)) {` BODY
    brace follows ')' with a `new` nearby, and a naive scan calls it
    an initializer; the body's scope then never opens).

    - prev == ')': find the matching '('. Its head decides: a keyword
      head (using/for/foreach/catch/if/while/lock/switch/delegate)
      or a declaration head (`void Run() {`) is a BODY brace; only a
      constructor head directly led by `new` (`new T(...) {`) is an
      initializer.
    - prev is a type-ish identifier or ']': an initializer iff a
      `new` appears in the same statement fragment (<= 40 tokens
      back, before any ';' '{' '}')."""
    def tok(i):
        return tokens[i][0] if 0 <= i < len(tokens) else ""
    prev = tok(idx - 1)
    if prev == ")":
        depth = 0
        p = idx - 1
        while p >= 0:
            t = tok(p)
            if t == ")":
                depth += 1
            elif t == "(":
                depth -= 1
                if depth == 0:
                    break
            p -= 1
        head = tok(p - 1)
        if head in ("using", "for", "foreach", "catch", "if", "while",
                    "lock", "switch", "delegate", "fixed"):
            return False
        # walk back over a dotted type run to what leads the head
        lead = p - 2
        while tok(lead) == "." :
            lead -= 2
        return tok(lead) == "new"
    if prev not in ("]",) and not (prev[:1].isalpha() or prev[:1] == "_"):
        return False
    if prev in ("using", "else", "try", "finally", "do", "get", "set"):
        return False
    j = idx - 1
    steps = 0
    while j >= 0 and steps < 40:
        t = tok(j)
        if t == "new":
            return True
        if t in (";", "{", "}"):
            return False
        j -= 1
        steps += 1
    return False


def _in_parens(tokens, idx):
    depth = 0
    j = idx - 1
    while j >= 0:
        t = tokens[j][0]
        if t == ")":
            depth += 1
        elif t == "(":
            if depth == 0:
                return True
            depth -= 1
        elif t in ("{", "}", ";") and depth == 0:
            return False
        j -= 1
    return False


# ----------------------------------------------------------------------
# fixtures (the honest controls)
# ----------------------------------------------------------------------
BROKEN = """
void Run()
{
    using (var device = Open())
    {
        var codes = new ushort[100];
        device.Send(codes);
    }
    {
        using (var device2 = Open())
        {
            device2.Send(codes);   // the R118 disease: codes died above
        }
    }
}
"""

HEALTHY_REDECLARED = """
void Run()
{
    using (var device = Open())
    {
        var codes = new ushort[100];
        device.Send(codes);
    }
    {
        using (var device2 = Open())
        {
            var codes = new ushort[100];   // its OWN (shadowing is legal)
            device2.Send(codes);
        }
    }
}
"""

HEALTHY_ENCLOSING = """
void Run()
{
    var codes = new ushort[100];          // declared in the ENCLOSING scope
    {
        Send(codes);
    }
    {
        Send(codes);                      // still alive — the sea, not a sibling
    }
}
"""

bad = sweep(BROKEN)
law(1, "THE DISEASE, CAUGHT: the sweep flags `codes` used in the "
       "sibling block after its declaring block closed (his CS0103, "
       "reproduced as data)",
    any(name == "codes" for _, name in bad),
    "sweep said %r" % (bad,))

law(2, "THE HONEST CONTROL (re-declared): a sibling that declares "
       "its OWN `codes` is clean — the sweep punishes borrowing, "
       "not the name",
    sweep(HEALTHY_REDECLARED) == [],
    "sweep said %r" % (sweep(HEALTHY_REDECLARED),))

law(3, "THE HONEST CONTROL (enclosing): a name declared in an "
       "enclosing scope serves every nested block — the other "
       "legal shape stays clean",
    sweep(HEALTHY_ENCLOSING) == [],
    "sweep said %r" % (sweep(HEALTHY_ENCLOSING),))

# ----------------------------------------------------------------------
# the real card-hosting files
# ----------------------------------------------------------------------
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FILES = [
    "OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs",
    "OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs",
]
for rel in FILES:
    path = os.path.join(ROOT, rel)
    text = open(path, "r", encoding="utf-8-sig").read()
    found = sweep(text)
    law(4, "THE REAL FILE IS CLEAN (%s): no card block borrows a name "
           "from a closed sibling — the battery now breaks where his "
           "build broke" % os.path.basename(rel),
        found == [],
        "dead uses: %r" % (found[:6],))

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
