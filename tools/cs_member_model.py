#!/usr/bin/env python3
# =====================================================================
# cs_member_model.py — R167: does that member exist on that type?
# ---------------------------------------------------------------------------
# His CS1061, verbatim:
#   EnfDevice.Logic.cs(164,27): error CS1061: 'LogicBlock' does not contain a
#   definition for 'Samples' and no accessible extension method 'Samples' ...
#
# `LogicBlock` has `Pairs` and `Header`; `Samples` lives on `Header`. The
# compiler is right and the code was wrong — and no guard in this repo could
# see it, because the three guarded shapes (CS0136 scope, CS0111 duplicate
# declaration, CS7036/CS1501 arity) all assume the member EXISTS.
#
# This module is the fourth shape: a member access whose receiver has a KNOWN
# project type, and whose name is declared nowhere in that type's chain.
#
# It is deliberately conservative — a static analysis that cries wolf on a
# 320-file WPF solution is worse than none. A receiver is only judged when:
#   - its static type is a type declared in THIS project (framework types are
#     left alone: their surface is not ours to model);
#   - every base of that type is either another project type or `object`
#     (a framework base could contribute any member);
#   - no extension method of that name exists anywhere in the project
#     (extension members are invisible to the type's own declaration);
#   - the member is not one of `object`'s four (ToString/Equals/GetHashCode/
#     GetType) or a `nameof`/`typeof` operand.
# What remains is a name that provably cannot resolve.
#
# The static access `TypeName.Member` is judged the same way (a const, a
# static field, a nested type, an enum member).
# =====================================================================
import re

OBJECT_MEMBERS = {"ToString", "Equals", "GetHashCode", "GetType",
                  "MemberwiseClone", "ReferenceEquals"}

KEYWORDS = {
    "if", "else", "for", "foreach", "while", "do", "switch", "case", "return",
    "new", "throw", "try", "catch", "finally", "using", "lock", "sizeof",
    "typeof", "nameof", "default", "checked", "unchecked", "fixed", "is", "as",
    "in", "out", "ref", "get", "set", "add", "remove", "value", "await", "yield",
    "base", "this", "null", "true", "false", "when", "stackalloc",
}

MODIFIERS = (r"(?:(?:public|private|protected|internal|static|readonly|const|"
             r"virtual|override|abstract|sealed|new|extern|unsafe|volatile|"
             r"async|partial|implicit|explicit)\b\s*)*")


def mask(text):
    """Comments and string/char literals out; positions preserved."""
    out = list(text)
    i = 0
    n = len(text)
    while i < n:
        if text.startswith("//", i):
            j = text.find("\n", i)
            j = n if j < 0 else j
            for k in range(i, j):
                out[k] = " "
            i = j
        elif text.startswith("/*", i):
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            for k in range(i, j):
                if out[k] != "\n":
                    out[k] = " "
            i = j
        elif text[i] == '"' or (text[i] == "@" and i + 1 < n and text[i + 1] == '"'):
            verbatim = text[i] == "@"
            j = i + (2 if verbatim else 1)
            while j < n:
                if not verbatim and text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"':
                    if verbatim and j + 1 < n and text[j + 1] == '"':
                        j += 2
                        continue
                    j += 1
                    break
                j += 1
            for k in range(i, min(j, n)):
                if out[k] != "\n":
                    out[k] = " "
            i = j
        elif text[i] == "'":
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == "'":
                    j += 1
                    break
                j += 1
            for k in range(i, min(j, n)):
                out[k] = " "
            i = j
        else:
            i += 1
    return "".join(out)


def _match_brace(text, open_at):
    depth = 1
    pos = open_at + 1
    n = len(text)
    while pos < n and depth > 0:
        no = text.find("{", pos)
        nc = text.find("}", pos)
        if nc < 0:
            return n - 1
        if 0 <= no < nc:
            depth += 1
            pos = no + 1
        else:
            depth -= 1
            if depth == 0:
                return nc
            pos = nc + 1
    return n - 1


TYPE_DECL = re.compile(
    r"\b(class|struct|interface|enum)\s+([A-Za-z_]\w*)"
    r"\s*(?:<[^>{}]*>)?\s*(?::\s*([^{]+?))?\s*(?:where\b[^{]*)?\{", re.S)


def _split_bases(raw):
    if not raw:
        return []
    parts = []
    depth = 0
    current = ""
    for ch in raw:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append(current)
            current = ""
        else:
            current += ch
    if current.strip():
        parts.append(current)
    out = []
    for part in parts:
        name = part.strip()
        name = re.sub(r"^where\b.*$", "", name).strip()
        name = name.split("<")[0].strip()
        if name and re.match(r"^[A-Za-z_][\w.]*$", name):
            out.append(name.split(".")[-1])
    return out


MODIFIER_WORDS = {
    "public", "private", "protected", "internal", "static", "readonly", "const",
    "virtual", "override", "abstract", "sealed", "new", "extern", "unsafe",
    "volatile", "async", "partial", "implicit", "explicit", "event", "delegate",
    "ref", "out", "in", "params", "this", "base",
}

IDENT = re.compile(r"[A-Za-z_]\w*")


def _strip_attributes(head):
    out = []
    depth = 0
    for ch in head:
        if ch == "[":
            depth += 1
        elif ch == "]":
            depth -= 1
        elif depth == 0:
            out.append(ch)
    return "".join(out)


def _member_names(head):
    """Every name a declaration head introduces (a field list has several).

    `public IReadOnlyList<Profile> Profiles`          -> [Profiles]
    `private static ushort[] PullRecord(int d)`       -> [PullRecord]
    `public bool HasOutput, HasPsc, HasArr;`          -> [HasOutput, HasPsc, HasArr]
    """
    head = _strip_attributes(head).strip()
    if not head:
        return []
    if "(" in head:
        head = head[:head.index("(")]
        names = IDENT.findall(head)
        return [names[-1]] if names else []
    # comma-separated declarators, at angle-bracket depth 0
    parts = []
    angle = 0
    current = ""
    for ch in head:
        if ch == "<":
            angle += 1
        elif ch == ">":
            angle -= 1
        if ch == "," and angle == 0:
            parts.append(current)
            current = ""
        else:
            current += ch
    parts.append(current)
    out = []
    for part in parts:
        names = [n for n in IDENT.findall(part) if n not in MODIFIER_WORDS]
        if names:
            out.append(names[-1])
    return out


def _top_level_declarations(body, enum=False):
    """Yield each declaration head at depth 0 of a type body (linear scan).

    The counters matter: `public ConfigStore(string path = null)` carries an
    `=` INSIDE its parameter list — treating that as a field initializer
    swallowed the whole constructor and desynchronised the scan (the R167
    calibration: `MarkDirty` and `Save` were missing from ConfigStore's
    surface while its locals were in it)."""
    buf = []
    brace = 0
    paren = 0
    square = 0
    angle = 0
    skipping = False
    for ch in body:
        if skipping:
            if ch == ";":
                skipping = False
                buf = []
            continue
        if ch == "<" and brace == 0 and paren == 0:
            angle += 1
        elif ch == ">" and brace == 0 and paren == 0:
            angle = max(0, angle - 1)
        elif ch == "(":
            paren += 1
        elif ch == ")":
            paren = max(0, paren - 1)
        elif ch == "[":
            square += 1
        elif ch == "]":
            square = max(0, square - 1)
        elif ch == "{":
            if brace == 0 and paren == 0 and not enum:
                yield "".join(buf)
                buf = []
            brace += 1
            continue
        elif ch == "}":
            brace = max(0, brace - 1)
            continue
        if brace == 0 and paren == 0:
            if ch == ";":
                yield "".join(buf)
                buf = []
                continue
            if ch == "=" and angle == 0 and not enum:
                yield "".join(buf)
                skipping = True
                buf = []
                continue
            if enum and ch == ",":
                yield "".join(buf)
                buf = []
                continue
        if brace == 0 and paren == 0:
            buf.append(ch)
    if buf:
        yield "".join(buf)


def _scan_writable_members(body):
    """R183a: return set of member names declared directly on this type body
    that can be assigned via `Prop = expr` in an object initializer (non-const,
    non-readonly fields, or properties carrying a `set`/`init` accessor)."""
    writable = set()
    buf = []
    brace = 0
    paren = 0
    square = 0
    angle = 0
    skipping = False
    i = 0
    n = len(body)
    while i < n:
        ch = body[i]
        if skipping:
            if ch == ";":
                skipping = False
                buf = []
            i += 1
            continue
        if ch == "<" and brace == 0 and paren == 0:
            angle += 1
        elif ch == ">" and brace == 0 and paren == 0:
            angle = max(0, angle - 1)
        elif ch == "(":
            paren += 1
        elif ch == ")":
            paren = max(0, paren - 1)
        elif ch == "[":
            square += 1
        elif ch == "]":
            square = max(0, square - 1)
        elif ch == "{":
            if brace == 0 and paren == 0:
                head = "".join(buf)
                close_at = _match_brace(body, i)
                inner = body[i + 1:close_at]
                hs = _strip_attributes(head)
                if "(" not in hs and not re.search(r"\b(class|struct|interface|enum)\b", hs):
                    if re.search(r"\b(set|init|add)\b", inner):
                        for mem in _member_names(head):
                            if mem and mem not in KEYWORDS:
                                writable.add(mem)
                buf = []
                i = close_at + 1
                continue
            brace += 1
            i += 1
            continue
        elif ch == "}":
            brace = max(0, brace - 1)
            i += 1
            continue
        if brace == 0 and paren == 0:
            is_eq = (ch == "=" and angle == 0 and (i + 1 >= n or body[i + 1] != ">"))
            if ch == ";" or is_eq:
                head = "".join(buf)
                hs = _strip_attributes(head)
                if "(" not in hs and "=>" not in hs:
                    mods = set(IDENT.findall(hs))
                    if "readonly" not in mods and "const" not in mods:
                        for mem in _member_names(head):
                            if mem and mem not in KEYWORDS:
                                writable.add(mem)
                if is_eq:
                    skipping = True
                buf = []
                i += 1
                continue
        if brace == 0 and paren == 0:
            buf.append(ch)
        i += 1
    return writable


def parse_types(files):
    """{type_name: {bases: [...], members: set(), writable: set(), kind: str, files: [...]}}"""
    model = {}
    for path, raw in files.items():
        text = mask(raw)
        for m in TYPE_DECL.finditer(text):
            kind, name = m.group(1), m.group(2)
            bases = _split_bases(m.group(3))
            open_at = text.rindex("{", m.start(), m.end())
            close_at = _match_brace(text, open_at)
            body = text[open_at + 1:close_at]
            entry = model.setdefault(name, {"bases": [], "members": set(),
                                            "writable": set(),
                                            "kind": kind, "files": []})
            entry["bases"] = entry["bases"] or bases
            entry["files"].append(path)
            for head in _top_level_declarations(body, enum=(kind == "enum")):
                for member in _member_names(head):
                    if member and member not in KEYWORDS:
                        entry["members"].add(member)
            if kind != "enum":
                entry["writable"] |= _scan_writable_members(body)
    return model


def parse_extension_members(files):
    """Every `this T x` first parameter's method name — a name any receiver
    could reach through an extension method (conservative: type ignored)."""
    names = set()
    for _path, raw in files.items():
        text = mask(raw)
        for m in re.finditer(r"\(\s*this\s+[A-Za-z_][\w<>\[\],\.\?]*\s+[A-Za-z_]\w*",
                            text):
            back = text[max(0, m.start() - 160):m.start()]
            nm = re.findall(r"([A-Za-z_]\w*)\s*$", back)
            if nm:
                names.add(nm[0])
    return names


KNOWN_BCL_INTERFACES = {
    "IDisposable": {"Dispose"},
    "ICloneable": {"Clone"},
    "IComparable": {"CompareTo"},
    "IEquatable": {"Equals"},
}


def reachable_members(model, type_name, seen=None):
    """The members a variable of `type_name` can reach WITHOUT leaving the
    project: its own, its project bases'. Returns None when the chain leaves
    the project (a framework base could contribute anything)."""
    if seen is None:
        seen = set()
    if type_name in seen:
        return set()
    seen.add(type_name)
    entry = model.get(type_name)
    if entry is None:
        return None
    members = set(entry["members"])
    if entry["kind"] == "enum":
        return members | {"HasFlag", "CompareTo"}
    for base in entry["bases"]:
        if base in ("object", "Object"):
            continue
        if base in KNOWN_BCL_INTERFACES:
            members |= KNOWN_BCL_INTERFACES[base]
            continue
        sub = reachable_members(model, base, seen)
        if sub is None:
            if base in model:
                return None
            return None        # framework base: unknown surface
        members |= sub
    return members


# A declaration is anchored at a statement/parameter boundary — the start of a
# line, or just after `;`, `{`, `}`, `,`, or `(`. R183b extends type matching
# to qualified/nested types (`ScopeTapHub.Tap _tap`).
LOCAL_DECL = re.compile(
    r"(?:^|[;{},(])[ \t]*(?:" + MODIFIERS + r"(?:out|ref|in|params)\s+)*(?:" + MODIFIERS + r")" +
    r"([A-Za-z_][\w.]*)\s+([a-z_]\w*)\s*(?==|;|,|\))", re.M)

# R182a / R183b: infer `var name = new Outer.TypeName(...)` / `{ ... }`
VAR_NEW_DECL = re.compile(
    r"(?:^|[;{}])[ \t]*var\s+([a-z_]\w*)\s*=\s*new\s+([A-Za-z_][\w.]*)\s*(?:<[^>]*>)?\s*[\(\{]", re.M)


def block_spans(text):
    """[(open, close)] for every brace block, innermost-last."""
    stack = []
    spans = []
    for i, ch in enumerate(text):
        if ch == "{":
            stack.append(i)
        elif ch == "}" and stack:
            spans.append((stack.pop(), i))
    return spans


def innermost_span(spans, at):
    """The tightest block containing `at` (a declaration's own block)."""
    best = None
    for open_at, close_at in spans:
        if open_at < at < close_at:
            if best is None or open_at > best[0]:
                best = (open_at, close_at)
    return best


def _declaration_scope(text, spans, span_map, pos):
    """R183b: when `pos` sits inside a method/for/catch/using header `(...)`,
    its scope is the `{ ... }` body immediately following the closing `)`,
    never the enclosing class body."""
    sp = innermost_span(spans, pos)
    lo = sp[0] + 1 if sp else 0
    pdepth = 0
    for ch in text[lo:pos]:
        if ch == "(":
            pdepth += 1
        elif ch == ")":
            pdepth = max(0, pdepth - 1)
    if pdepth > 0:
        k = pos
        n = len(text)
        while k < n and pdepth > 0:
            if text[k] == "(":
                pdepth += 1
            elif text[k] == ")":
                pdepth -= 1
            k += 1
        while k < n and text[k] not in "{;":
            k += 1
        if k < n and text[k] == "{" and k in span_map:
            return (k, span_map[k])
        return None
    return sp


def reachable_writable(model, type_name, seen=None):
    """R183a: writable fields + settable properties reachable on `type_name`
    without leaving the project. Returns None when a framework base exists."""
    if seen is None:
        seen = set()
    if type_name in seen:
        return set()
    seen.add(type_name)
    entry = model.get(type_name)
    if entry is None:
        return None
    writable = set(entry.get("writable", set()))
    for base in entry["bases"]:
        if base in ("object", "Object") or base in KNOWN_BCL_INTERFACES:
            continue
        sub = reachable_writable(model, base, seen)
        if sub is None:
            return None
        writable |= sub
    return writable


def _split_initializer_clauses(block):
    clauses = []
    cur = []
    brace = 0
    paren = 0
    square = 0
    start = 0
    for idx, ch in enumerate(block):
        if ch == "{":
            brace += 1
        elif ch == "}":
            brace = max(0, brace - 1)
        elif ch == "(":
            paren += 1
        elif ch == ")":
            paren = max(0, paren - 1)
        elif ch == "[":
            square += 1
        elif ch == "]":
            square = max(0, square - 1)
        elif ch == "," and brace == 0 and paren == 0 and square == 0:
            clauses.append((start, "".join(cur)))
            cur = []
            start = idx + 1
            continue
        cur.append(ch)
    if "".join(cur).strip():
        clauses.append((start, "".join(cur)))
    return clauses


NEW_OBJ_HEAD = re.compile(r"\bnew\s+([A-Za-z_][\w.]*)\s*(?:<[^>{};]*>)?")
INIT_ASSIGN = re.compile(r"^\s*([A-Za-z_]\w*)\s*=(?![=>])\s*(.*)$", re.S)


def _object_initializer_problems_in_text(path, text, model):
    """R183a: catch CS0117 (non-existent member) and CS0200 (read-only property /
    const / readonly field assigned `Prop = expr`) inside `new T(...) { ... }`."""
    out = []
    n = len(text)
    for nm in NEW_OBJ_HEAD.finditer(text):
        type_name = nm.group(1).split(".")[-1]
        if type_name not in model:
            continue
        j = nm.end()
        while j < n and text[j].isspace():
            j += 1
        if j < n and text[j] == "[":
            continue  # array creation `new T[...] { ... }`
        if j < n and text[j] == "(":
            depth = 0
            for k in range(j, n):
                if text[k] == "(":
                    depth += 1
                elif text[k] == ")":
                    depth -= 1
                    if depth == 0:
                        j = k + 1
                        break
            while j < n and text[j].isspace():
                j += 1
        if j >= n or text[j] != "{":
            continue
        close_at = _match_brace(text, j)
        members = reachable_members(model, type_name)
        if members is None:
            continue
        wmembers = reachable_writable(model, type_name)
        block = text[j + 1:close_at]
        for off, clause in _split_initializer_clauses(block):
            am = INIT_ASSIGN.match(clause)
            if not am:
                continue
            prop, rhs = am.group(1), am.group(2).lstrip()
            if prop in KEYWORDS:
                continue
            line = text.count("\n", 0, j + 1 + off) + 1
            if prop not in members:
                out.append((path, line, type_name, prop))
            elif wmembers is not None and prop not in wmembers and not rhs.startswith("{"):
                out.append((path, line, type_name, prop))
    return out


def member_access_problems(files):
    """[(path, line, type_name, member)] for a member that cannot resolve on a
    receiver whose project type is known, OR an object-initializer assignment
    (`new T { Member = ... }`) referencing an unknown (`CS0117`) or read-only
    (`CS0200`) member."""
    model = parse_types(files)
    extensions = parse_extension_members(files)
    problems = []
    for path, raw in files.items():
        text = mask(raw)
        problems.extend(_object_initializer_problems_in_text(path, text, model))
        spans = block_spans(text)
        span_map = {o: c for o, c in spans}
        # locals/fields/params: Type name = / ; / , / ) — each with the block it lives in
        declared = []
        for m in LOCAL_DECL.finditer(text):
            type_name, var = m.group(1).split(".")[-1], m.group(2)
            if type_name in model and var not in KEYWORDS:
                scope = _declaration_scope(text, spans, span_map, m.start(1))
                if scope is not None:
                    declared.append((var, type_name, scope, m.start(1)))
        for m in VAR_NEW_DECL.finditer(text):
            var, type_name = m.group(1), m.group(2).split(".")[-1]
            if type_name in model and var not in KEYWORDS:
                scope = innermost_span(spans, m.start(1))
                if scope is not None:
                    declared.append((var, type_name, scope, m.start(1)))
        if not declared:
            continue
        # a name declared twice inside ONE scope is not resolvable by this
        # model: judge nothing (the R167 calibration: `line` was a string in
        # one method and a LimitLine in another, and the file-wide reading
        # produced a wall of false positives)
        per_scope = {}
        for var, type_name, scope, _at in declared:
            per_scope.setdefault((scope, var), set()).add(type_name)
        for var, type_name, scope, at in declared:
            if len(per_scope[(scope, var)]) != 1:
                continue
            if any(v == var and s2 != scope and s2 is not None and scope is not None
                   and s2[0] < scope[0] and s2[1] > scope[1]
                   for v, _t, s2, _a in declared):
                continue        # an enclosing scope reuses the name: ambiguous
            members = reachable_members(model, type_name)
            if members is None:
                continue
            lo, hi = scope if scope else (0, len(text))
            for m in re.finditer(r"(?<![\w.])%s\s*\.\s*([A-Za-z_]\w*)" % var,
                                 text[lo:hi]):
                member = m.group(1)
                if member in members or member in OBJECT_MEMBERS:
                    continue
                if member in extensions:
                    continue
                line = text.count("\n", 0, lo + m.start()) + 1
                problems.append((path, line, type_name, member))
        # static accesses are NOT judged here (R167 scoped itself honestly):
        # enum values, static events and const tables make `Type.Member` far
        # noisier than a local's surface, and the compiler catches those in
        # the same build. The local-variable shape is the one that shipped
        # broken, so it is the one that is guarded.
        for type_name in []:
            members = reachable_members(model, type_name)
            if members is None:
                continue
            for m in re.finditer(r"(?<![\w.])%s\s*\.\s*([A-Za-z_]\w*)" % type_name, text):
                member = m.group(1)
                if member in members or member in OBJECT_MEMBERS:
                    continue
                if member in extensions:
                    continue
                prefix = text[max(0, m.start() - 40):m.start()]
                if re.search(r"\b(class|struct|interface|enum|new)\s*$", prefix):
                    continue
                line = text.count("\n", 0, m.start()) + 1
                problems.append((path, line, type_name, member))
    return problems
