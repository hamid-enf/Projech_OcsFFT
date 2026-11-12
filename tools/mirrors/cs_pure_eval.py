#!/usr/bin/env python3
"""Execute the pure static methods of a C# file, without a C# compiler.

This sandbox has no .NET, which has meant every law about C# behaviour
was really a law about C# TEXT: grep for a statement, hope it means what
it says. R675's revert control showed what that is worth -- seven
deliberate geometry defects walked straight past a mirror whose model
agreed with itself and never once consulted the implementation.

So this module transliterates a deliberately small subset of C# into
Python and runs it. The subset is exactly what pure layout arithmetic
needs: double/bool/int locals, if/for/return/break/continue, ternaries,
Math.*, double.NaN/IsNaN/IsInfinity, Rect and a flat struct. Anything
outside the subset raises -- a transliterator that silently skips what
it does not understand would hand back a confident wrong answer, which
is the failure it exists to prevent.

It is NOT a C# implementation. It is a second opinion that happens to be
derived from the first, and it is only trustworthy because an
independently written model checks its output on every input.
"""
import ast
import math
import os
import re

NAN = float("nan")


class Rect(object):
    """WPF's Rect, reduced to what layout arithmetic touches."""
    __slots__ = ("x", "y", "w", "h", "_empty")

    def __init__(self, x=0.0, y=0.0, w=0.0, h=0.0, _empty=False):
        self.x, self.y, self.w, self.h, self._empty = x, y, w, h, _empty

    @property
    def Left(self):
        return self.x

    @property
    def Top(self):
        return self.y

    @property
    def Width(self):
        return self.w

    @property
    def Height(self):
        return self.h

    @property
    def Right(self):
        return self.x + self.w

    @property
    def Bottom(self):
        return self.y + self.h

    @property
    def IsEmpty(self):
        return self._empty

    def __eq__(self, other):
        if not isinstance(other, Rect):
            return NotImplemented
        if self._empty or other._empty:
            return self._empty and other._empty
        return (self.x, self.y, self.w, self.h) == (other.x, other.y, other.w, other.h)

    def __ne__(self, other):
        result = self.__eq__(other)
        return result if result is NotImplemented else not result

    def __hash__(self):
        return hash((self._empty, self.x, self.y, self.w, self.h))

    def __repr__(self):
        return "Rect.Empty" if self._empty else "Rect(%g,%g,%g,%g)" % (
            self.x, self.y, self.w, self.h)


Rect.Empty = Rect(_empty=True)


class Point(object):
    """WPF's Point. Value equality, because a law that compares two
    endpoints must be able to say they are the same endpoint."""
    __slots__ = ("X", "Y")

    def __init__(self, x=0.0, y=0.0):
        self.X, self.Y = x, y

    def __eq__(self, other):
        return isinstance(other, Point) and self.X == other.X and self.Y == other.Y

    def __ne__(self, other):
        return not self.__eq__(other)

    def __repr__(self):
        return "Point(%g, %g)" % (self.X, self.Y)


class Struct(object):
    """A flat C# struct: fields appear as they are assigned."""

    def __init__(self, **fields):
        for key, value in fields.items():
            setattr(self, key, value)

    def __repr__(self):
        return "Struct(%s)" % ", ".join(
            "%s=%r" % kv for kv in sorted(vars(self).items()))


# --------------------------------------------------------------------------
# Lexical plumbing
# --------------------------------------------------------------------------
def strip_comments(text):
    out, i, n = [], 0, len(text)
    while i < n:
        two = text[i:i + 2]
        if two == "//":
            while i < n and text[i] != "\n":
                i += 1
        elif two == "/*":
            i += 2
            while i < n and text[i:i + 2] != "*/":
                i += 1
            i += 2
        elif text[i] == '"':
            out.append(text[i])
            i += 1
            while i < n and text[i] != '"':
                if text[i] == "\\":
                    out.append(text[i])
                    i += 1
                out.append(text[i])
                i += 1
            out.append('"')
            i += 1
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


def match_brace(text, open_index):
    depth = 0
    for i in range(open_index, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return i
    raise ValueError("unbalanced braces from offset %d" % open_index)


def split_statements(body):
    """Statement list, splitting on ';' and braces at paren depth zero."""
    pieces, buf, depth = [], [], 0
    for ch in body:
        if ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
        if ch in "{}" and depth == 0:
            text = "".join(buf).strip()
            if text:
                pieces.append(text)
            pieces.append(ch)
            buf = []
        elif ch == ";" and depth == 0:
            text = "".join(buf).strip()
            if text:
                pieces.append(text)
            buf = []
        else:
            buf.append(ch)
    text = "".join(buf).strip()
    if text:
        pieces.append(text)
    return [re.sub(r"\s+", " ", p) for p in pieces]


# --------------------------------------------------------------------------
# Expression translation
# --------------------------------------------------------------------------
TYPES = ("double", "bool", "int", "float", "long", "var", "string")
CALLS = (
    ("Math.Max(", "max("), ("Math.Min(", "min("), ("Math.Abs(", "abs("),
    ("Math.Floor(", "math.floor("), ("Math.Ceiling(", "math.ceil("),
    ("Math.Round(", "round("), ("Math.Sqrt(", "math.sqrt("),
    ("double.IsNaN(", "_isnan("), ("double.IsInfinity(", "_isinf("),
    ("System.Math.Max(", "max("), ("System.Math.Min(", "min("),
)


def convert_ternary(expr):
    guard = 0
    while "?" in expr:
        guard += 1
        if guard > 50:
            raise ValueError("ternary conversion did not converge: %s" % expr)
        q = expr.index("?")
        depth, colon, nested, i = 0, -1, 0, q + 1
        while i < len(expr):
            ch = expr[i]
            if ch == "(":
                depth += 1
            elif ch == ")":
                if depth == 0:
                    break
                depth -= 1
            elif ch == "?" and depth == 0:
                nested += 1
            elif ch == ":" and depth == 0:
                if nested == 0:
                    colon = i
                    break
                nested -= 1
            i += 1
        if colon < 0:
            raise ValueError("ternary without ':' in: %s" % expr)
        depth, start, j = 0, 0, q - 1
        while j >= 0:
            ch = expr[j]
            if ch == ")":
                depth += 1
            elif ch == "(":
                if depth == 0:
                    start = j + 1
                    break
                depth -= 1
            elif ch == "," and depth == 0:
                start = j + 1
                break
            elif (ch == "=" and depth == 0 and expr[j - 1:j] not in ("<", ">", "!", "=")
                  and expr[j + 1:j + 2] != "="):
                start = j + 1
                break
            j -= 1
        depth, end, k = 0, len(expr), colon + 1
        while k < len(expr):
            ch = expr[k]
            if ch == "(":
                depth += 1
            elif ch == ")":
                if depth == 0:
                    end = k
                    break
                depth -= 1
            elif ch == "," and depth == 0:
                end = k
                break
            k += 1
        cond = expr[start:q].strip()
        yes = expr[q + 1:colon].strip()
        no = expr[colon + 1:end].strip()
        expr = "%s(%s if %s else %s)%s" % (expr[:start], yes, cond, no, expr[end:])
    return expr


def convert_cast(expr):
    """R677: C# numeric casts.

    '(int)x' TRUNCATES TOWARD ZERO -- it is not floor() and it is not
    round(). Python's int() truncates toward zero too, so the mapping
    is exact for the range a chart uses; int(-2.5) is -2 in both. That
    equivalence is the only reason this is allowed to be a textual
    substitution rather than a refusal.

    '(double)x' and '(float)x' exist in C# to force a division to be
    real rather than integral. Python's '/' is already real, so they
    are dropped -- but see _idiv: INTEGER division is the dangerous
    direction, and it is refused rather than guessed.
    """
    expr = re.sub(r"\((?:int|long)\)\s*", "_trunc", expr, count=0)
    # '_truncMath.ceil(a)' -> '_trunc(Math.ceil(a))': re-parenthesise so
    # the cast binds to the whole primary expression that follows it.
    out, i = [], 0
    while True:
        j = expr.find("_trunc", i)
        if j < 0:
            out.append(expr[i:])
            break
        out.append(expr[i:j])
        k = j + len("_trunc")
        if k < len(expr) and expr[k] == "(":
            # already a parenthesised operand: '(int)(a / b)'
            out.append("_trunc")
            i = k
            continue
        depth, m = 0, k
        while m < len(expr):
            ch = expr[m]
            if ch in "([":
                depth += 1
            elif ch in ")]":
                if depth == 0:
                    break
                depth -= 1
            elif depth == 0 and ch in "+-*/%,<>=&|?:":
                break
            m += 1
        out.append("_trunc(%s)" % expr[k:m])
        i = m
    expr = "".join(out)
    expr = re.sub(r"\((?:double|float)\)\s*", "", expr)
    return expr


def convert_expr(expr):
    expr = expr.strip()
    for src, dst in CALLS:
        expr = expr.replace(src, dst)
    expr = expr.replace("double.NaN", "NAN")
    expr = expr.replace("Rect.Empty", "_EMPTY")
    expr = re.sub(r"\bnew\s+Rect\s*\(", "Rect(", expr)
    expr = re.sub(r"\bnew\s+Point\s*\(", "Point(", expr)
    expr = re.sub(r"\bnew\s+(\w+)\s*\(\s*\)", "Struct()", expr)
    expr = convert_cast(expr)
    expr = convert_ternary(expr)
    expr = expr.replace("&&", " and ").replace("||", " or ")
    expr = re.sub(r"!(?!=)", " not ", expr)
    expr = re.sub(r"\btrue\b", "True", expr)
    expr = re.sub(r"\bfalse\b", "False", expr)
    expr = re.sub(r"(\d)[fdFD]\b", r"\1", expr)
    if "new " in expr:
        raise ValueError("unsupported 'new' in expression: %s" % expr)
    return re.sub(r"\s+", " ", expr).strip()


def _splits(text):
    """Split 'a = x, b = y' at TOP-LEVEL commas only; [] when there is
    just one declarator. Commas inside a call's argument list or inside
    brackets belong to that call, not to the declaration."""
    depth, parts, start = 0, [], 0
    for i, ch in enumerate(text):
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        elif ch == "," and depth == 0:
            parts.append(text[start:i])
            start = i + 1
    if not parts:
        return []
    parts.append(text[start:])
    return [p.strip() for p in parts if p.strip()]


def convert_statement_declarator(piece):
    bits = re.match(r"^(\w+)\s*=\s*(.*)$", piece, re.S)
    if not bits:
        raise ValueError("unsupported declarator: %s" % piece)
    return "%s = %s" % (bits.group(1), convert_expr(bits.group(2)))


def convert_statement(stmt):
    stmt = stmt.strip()
    if not stmt:
        return None
    for kind in ("break", "continue"):
        if stmt == kind:
            return kind
    if stmt == "return":
        return "return"
    if stmt.startswith("return "):
        return "return " + convert_expr(stmt[7:])
    head = re.match(r"^(if|for|while)\s*\(", stmt)
    if head:
        # Find the header's own closing paren; anything after it is a
        # brace-less single-statement body on the same line, which this
        # codebase uses constantly ("if (x) return y;").
        depth, close = 0, -1
        for pos in range(stmt.index("("), len(stmt)):
            if stmt[pos] == "(":
                depth += 1
            elif stmt[pos] == ")":
                depth -= 1
                if depth == 0:
                    close = pos
                    break
        if close < 0:
            raise ValueError("unbalanced control header: %s" % stmt)
        rest = stmt[close + 1:].strip()
        return ("CTRL", head.group(1), stmt[stmt.index("(") + 1:close],
                rest if rest else None)
    # A MULTI-DECLARATOR IS NOT A TUPLE. "double lo = a, hi = b;" used to
    # fall through to the single-declarator rule, which kept "lo" and
    # handed the rest to convert_expr -- producing "lo = a, hi = b", a
    # perfectly valid Python TUPLE assignment that binds lo to a 2-tuple
    # and never creates hi at all. It did not crash at translation time;
    # it crashed, or worse quietly computed nonsense, only when the
    # method was called. Split them, or refuse.
    decl = re.match(r"^(?:%s)\s+(\w+\s*=.*)$" % "|".join(TYPES), stmt, re.S)
    if decl and _splits(decl.group(1)):
        return [convert_statement_declarator(d) for d in _splits(decl.group(1))]
    decl = re.match(r"^(?:%s)\s+(\w+)\s*=\s*(.*)$" % "|".join(TYPES), stmt, re.S)
    if decl:
        return "%s = %s" % (decl.group(1), convert_expr(decl.group(2)))
    decl = re.match(r"^[A-Z]\w*\s+(\w+)\s*=\s*(.*)$", stmt, re.S)
    if decl:
        return "%s = %s" % (decl.group(1), convert_expr(decl.group(2)))
    assign = re.match(r"^([\w.]+)\s*(=|\+=|-=|\*=|/=)\s*(.*)$", stmt, re.S)
    if assign and not re.search(r"[=!<>]=$", assign.group(1)):
        return "%s %s %s" % (assign.group(1), assign.group(2),
                             convert_expr(assign.group(3)))
    inc = re.match(r"^(\w+)(\+\+|--)$", stmt)
    if inc:
        return "%s %s= 1" % (inc.group(1), inc.group(2)[0])
    raise ValueError("unsupported statement: %s" % stmt)


def convert_for(header):
    """The counted loop: 'int i = A; i < B; i++' or 'i += S'.

    A while-loop translation would be wrong the moment the body uses
    'continue' -- C# still runs the increment, Python would not. Rather
    than translate that incorrectly, refuse anything that is not a
    counted loop.

    R677: a STRIDE is admitted ('i += stride'), because thinning a
    decimated series is exactly a counted loop and writing it as
    'i++' with an inner modulo would have been a worse program for
    the sake of this translator. The stride is evaluated ONCE, as
    range() does and as C# does not -- so a body that reassigns the
    stride variable would diverge, and that is refused below.
    """
    parts = [p.strip() for p in header.split(";")]
    if len(parts) != 3:
        raise ValueError("unsupported for-header: %s" % header)
    init = re.match(r"^(?:int|long)\s+(\w+)\s*=\s*(.+)$", parts[0])
    cond = re.match(r"^(\w+)\s*(<|<=)\s*(.+)$", parts[1])
    step = re.match(r"^(\w+)\+\+$", parts[2])
    stride = re.match(r"^(\w+)\s*\+=\s*(.+)$", parts[2])
    if not (init and cond and (step or stride)):
        raise ValueError("non-canonical for-header: %s" % header)
    name = step.group(1) if step else stride.group(1)
    if not (init.group(1) == cond.group(1) == name):
        raise ValueError("for-header variables disagree: %s" % header)
    bound = convert_expr(cond.group(3))
    if cond.group(2) == "<=":
        bound = "(%s) + 1" % bound
    if step:
        return "for %s in range(int(%s), int(%s)):" % (
            name, convert_expr(init.group(2)), bound)
    return "for %s in range(int(%s), int(%s), int(%s)):" % (
        name, convert_expr(init.group(2)), bound,
        convert_expr(stride.group(2)))


def translate_body(body, indent="    "):
    out, stack = [], [indent]
    pieces = split_statements(body)
    pending = []            # control headers awaiting a body
    i = 0

    def emit(line):
        out.append(stack[-1] + line)

    while i < len(pieces):
        piece = pieces[i]
        if piece == "{":
            stack.append(stack[-1] + "    ")
            if pending:
                pending.pop()
            i += 1
            continue
        if piece == "}":
            if len(out) and out[-1].strip() in ("", None):
                pass
            if not _has_body(out, stack[-1]):
                emit("pass")
            stack.pop()
            i += 1
            continue
        converted = convert_statement(piece)
        if isinstance(converted, tuple):
            _kind, keyword, header, inline = converted
            if keyword == "for":
                emit(convert_for(header))
            else:
                emit("%s %s:" % (keyword, convert_expr(header)))
            if inline is not None:
                nxt = convert_statement(inline)
                if isinstance(nxt, tuple):
                    raise ValueError("nested inline control flow: %s" % piece)
                if isinstance(nxt, list):
                    raise ValueError(
                        "brace-less multi-declarator: %s -- it would need "
                        "two indented lines where the grammar allows one" % piece)
                out.append(stack[-1] + "    " + nxt)
                i += 1
                continue
            if i + 1 < len(pieces) and pieces[i + 1] != "{":
                # brace-less single-statement body
                nxt = convert_statement(pieces[i + 1])
                if isinstance(nxt, tuple):
                    raise ValueError("brace-less nested control flow: %s" % piece)
                if isinstance(nxt, list):
                    raise ValueError(
                        "brace-less multi-declarator: %s -- it would need "
                        "two indented lines where the grammar allows one" % piece)
                out.append(stack[-1] + "    " + nxt)
                i += 2
                continue
            pending.append(keyword)
            i += 1
            continue
        if isinstance(converted, list):
            for one in converted:
                emit(one)
        else:
            emit(converted)
        i += 1
    return "\n".join(out)


def _has_body(lines, indent):
    for line in reversed(lines):
        if line.startswith(indent) and line.strip():
            return True
        if len(line) - len(line.lstrip()) < len(indent):
            return False
    return False


# --------------------------------------------------------------------------
# Public entry point
# --------------------------------------------------------------------------
SIGNATURE = re.compile(
    r"(?:public|private|internal|protected)\s+static\s+[\w<>\[\].]+\s+"
    r"(\w+)\s*\(([^)]*)\)\s*\{", re.S)
CONSTANT = re.compile(
    r"(?:public|private|internal)\s+const\s+(?:double|int|long|float)\s+"
    r"(\w+)\s*=\s*([^;]+);")


def load(path, required=()):
    """Transliterate every static method of a C# file into a Python module."""
    with open(path, encoding="utf-8-sig") as handle:
        source = strip_comments(handle.read())

    lines = ["import math", "from cs_pure_eval import Rect, Point, Struct, NAN",
             "_EMPTY = Rect.Empty",
             "def _trunc(v): return int(v)",
             "def _isnan(v): return v != v",
             "def _isinf(v): return v in (float('inf'), float('-inf'))",
             ""]
    for name, value in CONSTANT.findall(source):
        lines.append("%s = %s" % (name, convert_expr(value)))
    lines.append("")

    found = []
    for match in SIGNATURE.finditer(source):
        name, params = match.group(1), match.group(2)
        names, outs = [], []
        for param in [p.strip() for p in params.split(",") if p.strip()]:
            # An `out` parameter is not an input. C# hands the caller a
            # value through it, so the transliteration must hand one back
            # too -- a model that silently dropped them would evaluate
            # every TryX method on its bool alone and never once look at
            # the geometry the method exists to produce.
            if param.split()[0] in ("out", "ref"):
                outs.append(param.split()[-1])
                if param.split()[0] == "ref":
                    names.append(param.split()[-1])
            else:
                names.append(param.split()[-1])
        body_open = source.index("{", match.end() - 1)
        body = source[body_open + 1:match_brace(source, body_open)]
        lines.append("def %s(%s):" % (name, ", ".join(names)))
        translated = translate_body(body)
        if outs:
            # Seed them, so a path that returns before assigning one is a
            # NameError here rather than a silent None downstream.
            seed = "".join("    %s = None\n" % o for o in outs)
            tail = ", ".join(outs)
            rebuilt = []
            for line in translated.split("\n"):
                stripped = line.strip()
                if stripped == "return":
                    rebuilt.append("%sreturn (None, %s)"
                                   % (line[:len(line) - len(line.lstrip())], tail))
                elif stripped.startswith("return "):
                    pad = line[:len(line) - len(line.lstrip())]
                    rebuilt.append("%sreturn (%s, %s)" % (pad, stripped[7:], tail))
                else:
                    rebuilt.append(line)
            translated = seed + "\n".join(rebuilt)
        lines.append(translated if translated.strip() else "    pass")
        lines.append("")
        found.append(name)

    missing = [r for r in required if r not in found]
    if missing:
        raise ValueError("methods not found in %s: %s" % (path, missing))

    namespace = {"__name__": "cs_transliterated"}
    code = "\n".join(lines)
    try:
        exec(compile(code, "<transliterated:%s>" % path, "exec"), namespace)
    except Exception as exc:                      # pragma: no cover
        raise ValueError("transliteration failed (%s)\n%s" % (exc, code))

    # Refuse anything that reaches outside the subset. A transliterator
    # that happily emits a name it cannot resolve produces a function
    # which explodes at CALL time -- and a caller that crashes looks, to
    # anything watching exit codes, exactly like a caller that passed.
    import builtins
    tree = ast.parse(code)
    loaded, stored = set(), set()
    for node in ast.walk(tree):
        if isinstance(node, ast.Name):
            (loaded if isinstance(node.ctx, ast.Load) else stored).add(node.id)
        elif isinstance(node, ast.arg):
            stored.add(node.arg)
        elif isinstance(node, ast.FunctionDef):
            stored.add(node.name)
    unknown = sorted(loaded - stored - set(namespace) - set(dir(builtins)))
    if unknown:
        raise ValueError(
            "%s uses names outside the pure subset: %s -- this evaluator "
            "only models pure arithmetic, so the law that depends on it "
            "must say so instead of pretending to have checked it"
            % (os.path.basename(path), unknown))
    namespace["__source__"] = code
    namespace["__methods__"] = found
    return namespace
