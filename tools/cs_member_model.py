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
import os
import re
import xml.etree.ElementTree as ET

OBJECT_MEMBERS = {"ToString", "Equals", "GetHashCode", "GetType",
                  "MemberwiseClone", "ReferenceEquals"}

WPF_CONTROL_BASES = {"UserControl", "Control", "FrameworkElement", "Canvas", "Border", "Panel"}

WPF_CONTROL_MEMBERS = {
    "Visibility", "IsEnabled", "IsVisible", "IsLoaded", "IsFocused", "IsMouseOver",
    "IsKeyboardFocusWithin", "Focusable", "Width", "Height", "MinWidth", "MaxWidth",
    "MinHeight", "MaxHeight", "ActualWidth", "ActualHeight", "Margin", "Padding",
    "HorizontalAlignment", "VerticalAlignment", "HorizontalContentAlignment", "VerticalContentAlignment",
    "Background", "Foreground", "BorderBrush", "BorderThickness", "Opacity", "Cursor",
    "ToolTip", "Tag", "Uid", "Name", "DataContext", "Resources", "Style", "Parent",
    "RenderTransform", "LayoutTransform", "RenderTransformOrigin", "ClipToBounds", "Clip",
    "SnapsToDevicePixels", "UseLayoutRounding", "Effect", "ContextMenu", "InputBindings",
    "CommandBindings", "Triggers", "Dispatcher", "DesiredSize", "RenderSize",
    "Focus", "CaptureMouse", "ReleaseMouseCapture", "InvalidateVisual", "InvalidateMeasure",
    "InvalidateArrange", "UpdateLayout", "Measure", "Arrange", "ApplyTemplate",
    "FindName", "FindResource", "TryFindResource", "SetResourceReference", "BringIntoView",
    "PointToScreen", "PointFromScreen", "TransformToAncestor", "TransformToDescendant",
    "TransformToVisual", "GetValue", "SetValue", "ClearValue", "AddHandler", "RemoveHandler",
    "BeginAnimation", "Loaded", "Unloaded", "SizeChanged", "LayoutUpdated", "IsVisibleChanged",
    "MouseDown", "MouseUp", "MouseMove", "MouseEnter", "MouseLeave", "MouseWheel",
    "MouseLeftButtonDown", "MouseLeftButtonUp", "MouseRightButtonDown", "MouseRightButtonUp",
    "MouseDoubleClick", "PreviewMouseDown", "PreviewMouseUp", "PreviewMouseMove", "PreviewMouseWheel",
    "PreviewMouseLeftButtonDown", "PreviewMouseLeftButtonUp", "PreviewMouseRightButtonDown",
    "KeyDown", "KeyUp", "PreviewKeyDown", "PreviewKeyUp", "GotFocus", "LostFocus",
    "ContextMenuOpening", "ToolTipOpening",
} | OBJECT_MEMBERS

FW_BASE_METHODS = {
    "InitializeComponent", "Close", "Show", "ShowDialog", "Activate", "Hide", "DragMove",
    "Focus", "CaptureMouse", "ReleaseMouseCapture", "InvalidateVisual", "InvalidateMeasure",
    "InvalidateArrange", "UpdateLayout", "BringIntoView", "TryFindResource", "FindResource",
    "SetResourceReference", "GetValue", "SetValue", "ClearValue", "PointToScreen", "PointFromScreen",
    "ApplyTemplate", "GetTemplateChild", "FindName", "OnStartup", "OnExit", "Shutdown", "BeginInit", "EndInit",
    "OnRender", "OnMouseDown", "OnMouseUp", "OnMouseMove", "OnMouseWheel", "OnMouseLeave",
    "OnMouseEnter", "OnMouseLeftButtonDown", "OnMouseLeftButtonUp", "OnMouseRightButtonDown",
    "OnMouseRightButtonUp", "OnKeyDown", "OnKeyUp", "OnPreviewKeyDown", "OnClosed", "OnClosing",
    "OnSourceInitialized", "OnContentRendered", "OnPropertyChanged", "VerifyAccess", "CheckAccess",
    "Dispose", "Finalize", "GetEnumerator",
} | OBJECT_MEMBERS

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



def mask_interpolation_expressions(text):
    """Position-preserving C# 7.x mask for invocation checks.

    Unlike mask(), executable expressions inside interpolated strings survive;
    literal text, escaped braces, comments, character/string literals and
    interpolation format text do not. It is a conservative lexer, not a C#
    parser or a replacement for a compiler. Raw strings (C# 11) are out of
    scope for this net472/C# 7.3 tree.
    """
    n = len(text)
    out = ['\n' if ch == '\n' else ('\r' if ch == '\r' else ' ') for ch in text]

    def literal(i, verbatim=False, char=False):
        # i is the opening quote; @ (if any) is already skipped.
        quote = "'" if char else '"'
        i += 1
        while i < n:
            if not verbatim and text[i] == '\\':
                i += 2
            elif text[i] == quote:
                if verbatim and not char and i + 1 < n and text[i + 1] == '"':
                    i += 2
                else:
                    return i + 1
            else:
                i += 1
        return n

    def format_tail(i):
        # Format text after an interpolation colon is literal, not code.
        while i < n:
            if text[i] == '}':
                return i + 1
            if text[i] == '\\' and i + 1 < n:
                i += 2
            else:
                i += 1
        return n

    def interpolation(i, prefix_length, verbatim):
        i += prefix_length
        while i < n:
            if not verbatim and text[i] == '\\':
                i += 2
            elif text[i] == '"':
                if verbatim and i + 1 < n and text[i + 1] == '"':
                    i += 2
                else:
                    return i + 1
            elif text.startswith('{{', i) or text.startswith('}}', i):
                i += 2
            elif text[i] == '{':
                i = code(i + 1, True)
            else:
                i += 1
        return n

    def code(i, hole=False):
        braces = parens = brackets = ternaries = 0
        while i < n:
            if text.startswith('//', i):
                j = text.find('\n', i + 2)
                i = n if j < 0 else j
            elif text.startswith('/*', i):
                j = text.find('*/', i + 2)
                i = n if j < 0 else j + 2
            elif text.startswith('$@"', i) or text.startswith('@$"', i):
                i = interpolation(i, 3, True)
            elif text.startswith('$"', i):
                i = interpolation(i, 2, False)
            elif text.startswith('@"', i):
                i = literal(i + 1, verbatim=True)
            elif text[i] == '"':
                i = literal(i)
            elif text[i] == "'":
                i = literal(i, char=True)
            else:
                ch = text[i]
                if hole and ch == '}' and braces == 0:
                    return i + 1
                if hole and ch == ':' and braces == 0 and parens == 0 and brackets == 0:
                    if (i > 0 and text[i - 1] == ':') or (i + 1 < n and text[i + 1] == ':'):
                        pass
                    elif ternaries:
                        ternaries -= 1
                    else:
                        return format_tail(i + 1)
                if hole and ch == '?' and braces == 0 and parens == 0 and brackets == 0:
                    previous = text[i - 1] if i > 0 else ''
                    following = text[i + 1] if i + 1 < n else ''
                    if previous != '?' and following not in ('?', '.', '['):
                        ternaries += 1
                if ch == '{': braces += 1
                elif ch == '}': braces -= 1
                elif ch == '(': parens += 1
                elif ch == ')': parens -= 1
                elif ch == '[': brackets += 1
                elif ch == ']': brackets -= 1
                out[i] = ch
                i += 1
        return n

    code(0)
    return ''.join(out)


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


def _strip_trailing_type_params(part):
    p = part.strip().rstrip(")").strip()
    while p.endswith(">") and "<" in p:
        depth = 0
        for k in range(len(p) - 1, -1, -1):
            if p[k] == ">":
                depth += 1
            elif p[k] == "<":
                depth -= 1
                if depth == 0:
                    p = p[:k].strip()
                    break
        else:
            break
    return p


def _member_names(head):
    """Every name a declaration head introduces (a field list has several).

    `public IReadOnlyList<Profile> Profiles`          -> [Profiles]
    `private static ushort[] PullRecord(int d)`       -> [PullRecord]
    `public bool HasOutput, HasPsc, HasArr;`          -> [HasOutput, HasPsc, HasArr]
    `public static void CheckEqual<T>)`               -> [CheckEqual]  (R184a)
    `public static T Coerce<T>) where T : struct`     -> [Coerce]      (R184a)
    """
    head = _strip_attributes(head).strip()
    if not head:
        return []
    head = re.sub(r"\bwhere\s+[A-Za-z_]\w*\s*:.*$", "", head, flags=re.S).strip()
    if "(" in head:
        head = _strip_trailing_type_params(head[:head.index("(")])
        names = [n for n in IDENT.findall(head) if n not in MODIFIER_WORDS]
        return [names[-1]] if names else []
    # comma-separated declarators, at angle-bracket depth 0
    parts = []
    angle = 0
    current = ""
    for ch in head:
        if ch == "<":
            angle += 1
        elif ch == ">":
            angle = max(0, angle - 1)
        if ch == "," and angle == 0:
            parts.append(current)
            current = ""
        else:
            current += ch
    parts.append(current)
    out = []
    for part in parts:
        clean = _strip_trailing_type_params(part)
        names = [n for n in IDENT.findall(clean) if n not in MODIFIER_WORDS]
        if names:
            out.append(names[-1])
    return out


def _top_level_declarations(body, enum=False):
    """Yield each declaration head at depth 0 of a type body (linear scan).

    The counters matter: `public ConfigStore(string path = null)` carries an
    `=` INSIDE its parameter list — treating that as a field initializer
    swallowed the whole constructor and desynchronised the scan (the R167
    calibration: `MarkDirty` and `Save` were missing from ConfigStore's
    surface while its locals were in it). Comma-separated initialized field
    lists (`public double A = 1.0, B, C;`) preserve their type prefix across
    each top-level comma."""
    buf = []
    brace = 0
    paren = 0
    square = 0
    angle = 0
    skipping = False
    for ch in body:
        if skipping:
            if ch == "(":
                paren += 1
            elif ch == ")":
                paren = max(0, paren - 1)
            elif ch == "[":
                square += 1
            elif ch == "]":
                square = max(0, square - 1)
            elif ch == "{":
                brace += 1
            elif ch == "}":
                brace = max(0, brace - 1)
            elif ch == ";" and brace == 0 and paren == 0 and square == 0:
                skipping = False
                angle = 0
                buf = []
            elif ch == "," and brace == 0 and paren == 0 and square == 0 and not enum:
                prefix = re.sub(r"[A-Za-z_]\w*\s*$", "", "".join(buf))
                skipping = False
                angle = 0
                buf = list(prefix)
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
                # R297: an OPERATOR OVERLOAD is not a field initializer.
                # `public static bool operator ==(A a, A b)` put the first
                # `=` at depth 0 with no paren open yet, so the scan started
                # SKIPPING and never stopped -- the skip ends only at a
                # depth-0 `;`, and a struct has none after its last operator.
                # Everything declared AFTER the first operator therefore
                # vanished from the type's surface: StateVariableId.Of was
                # reported as a member that does not exist, while PinId.Of
                # (declared BEFORE its operators) was seen. Same file, same
                # shape, opposite verdict -- which is how the defect was
                # found, and it would have hidden any member placed after an
                # operator in any type in the solution.
                _tail = "".join(buf).rstrip()
                if re.search(r"\boperator\s*[=!<>+\-*/%&|^~]*$", _tail):
                    buf.append(ch)
                    continue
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


def _declared_member_type(head):
    """R186a: extract the declared return/field/property type name from a
    top-level member head when it is a plain non-array, non-generic type
    (e.g. `public readonly LogicBlockHeader Header` -> `'LogicBlockHeader'`,
    `public static LogicBlock Parse(byte[] payload)` -> `'LogicBlock'`).
    Returns `'__COMPLEX__'` for arrays/generics/nullables/constructors so
    downstream multi-hop resolution stays 100% false-positive-free."""
    # Strip only leading `[Attr(...)]` blocks before modifiers/type, keeping `T[]` / `T[,]` intact!
    h = re.sub(r"^\s*(?:\[[^\[\]]+\]\s*)+", "", head).strip()
    if not h or "~" in h or "operator" in h:
        return "__COMPLEX__"
    if re.search(r"\b(class|struct|interface|enum|delegate)\b", h):
        return "__COMPLEX__"
    h = re.sub(r"\bwhere\s+[A-Za-z_]\w*\s*:.*$", "", h, flags=re.S).strip()
    is_method = "(" in h
    if is_method:
        pre = h[:h.index("(")].strip()
        if pre.endswith(">"):
            return "__COMPLEX__"
        toks = pre.split()
    else:
        first = []
        ang = 0
        for ch in h:
            if ch == "<":
                ang += 1
            elif ch == ">":
                ang = max(0, ang - 1)
            if ch == "," and ang == 0:
                break
            first.append(ch)
        toks = "".join(first).strip().split()
    toks = [t for t in toks if t not in MODIFIER_WORDS]
    if len(toks) < 2:
        return "__COMPLEX__"
    type_tok = "".join(toks[:-1]).strip()
    if not type_tok or any(ch in type_tok for ch in "<>[]?*"):
        return "__COMPLEX__"
    if not re.match(r"^[A-Za-z_][\w.]*$", type_tok):
        return "__COMPLEX__"
    short_t = type_tok.split(".")[-1]
    if short_t in KEYWORDS or short_t == "void":
        return "__COMPLEX__"
    return short_t


def _declared_element_type(head):
    """R189a: extract unambiguous element project type `T` when declaration head
    has collection/array type `T[]`, `List<T>`, `IList<T>`, or `IReadOnlyList<T>`."""
    h = re.sub(r"^\s*(?:\[[^\]]*\]\s*)+", "", head.strip()).strip()
    if not h:
        return "__COMPLEX__"
    h = re.sub(r"\bwhere\s+[A-Za-z_]\w*\s*:.*$", "", h, flags=re.S).strip()
    if "(" in h:
        pre = h[:h.index("(")].strip()
        if pre.endswith(">"):
            return "__COMPLEX__"
        toks = pre.split()
    else:
        first = []
        ang = 0
        for ch in h:
            if ch == "<":
                ang += 1
            elif ch == ">":
                ang = max(0, ang - 1)
            if ch == "," and ang == 0:
                break
            first.append(ch)
        toks = "".join(first).strip().split()
    toks = [t for t in toks if t not in MODIFIER_WORDS]
    if len(toks) < 2:
        return "__COMPLEX__"
    type_tok = "".join(toks[:-1]).strip()
    m_arr = re.match(r"^([A-Za-z_][\w.]*)\[\]$", type_tok)
    if m_arr:
        short_t = m_arr.group(1).split(".")[-1]
        return short_t if (short_t not in KEYWORDS and short_t != "void") else "__COMPLEX__"
    m_lst = re.match(r"^(?:[\w.]*\.)?(?:List|IList|IReadOnlyList)<([A-Za-z_][\w.]*)>$", type_tok)
    if m_lst:
        short_t = m_lst.group(1).split(".")[-1]
        return short_t if (short_t not in KEYWORDS and short_t != "void") else "__COMPLEX__"
    return "__COMPLEX__"


def _match_square(text, open_at):
    depth = 1
    pos = open_at + 1
    n = len(text)
    while pos < n and depth > 0:
        ch = text[pos]
        if ch == "[":
            depth += 1
        elif ch == "]":
            depth -= 1
            if depth == 0:
                return pos
        pos += 1
    return -1


def _match_paren(text, open_at):
    depth = 1
    pos = open_at + 1
    n = len(text)
    while pos < n and depth > 0:
        ch = text[pos]
        if ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
            if depth == 0:
                return pos
        pos += 1
    return -1


def _statement_end(text, pos, depth=0):
    """End of a simple/compound C# statement in already-masked source.

    Handles braced bodies, nested if/else and common parenthesized control
    statements. Unknown/unbalanced shapes return -1 instead of granting a
    variable class-wide scope. This is not a complete C# parser.
    """
    if depth > 64:
        return -1
    n = len(text)
    while pos < n and text[pos].isspace():
        pos += 1
    if pos >= n:
        return -1
    if text[pos] == "{":
        return _match_brace(text, pos)
    try_head = re.compile(r"try\s*\{").match(text, pos)
    if try_head:
        end = _match_brace(text, try_head.end() - 1)
        has_handler = False
        while True:
            catch = re.compile(r"\s*catch\b").match(text, end + 1)
            if not catch:
                break
            p = catch.end()
            while p < n and text[p].isspace(): p += 1
            if p < n and text[p] == "(":
                cp = _match_paren(text, p)
                if cp < 0: return -1
                p = cp + 1
            when = re.compile(r"\s*when\s*\(").match(text, p)
            if when:
                cp = _match_paren(text, when.end() - 1)
                if cp < 0: return -1
                p = cp + 1
            while p < n and text[p].isspace(): p += 1
            if p >= n or text[p] != "{": return -1
            end = _match_brace(text, p)
            has_handler = True
        final = re.compile(r"\s*finally\s*\{").match(text, end + 1)
        if final:
            end = _match_brace(text, final.end() - 1)
            has_handler = True
        return end if has_handler else -1
    control = re.compile(r"(if|for|foreach|while|using|lock|switch)\s*\(").match(text, pos)
    if control:
        close = _match_paren(text, control.end() - 1)
        if close < 0:
            return -1
        end = _statement_end(text, close + 1, depth + 1)
        if end < 0:
            return -1
        if control.group(1) == "if":
            otherwise = re.compile(r"\s*else\b").match(text, end + 1)
            if otherwise:
                return _statement_end(text, otherwise.end(), depth + 1)
        return end
    paren = square = brace = 0
    for i in range(pos, n):
        ch = text[i]
        if ch == "(": paren += 1
        elif ch == ")": paren -= 1
        elif ch == "[": square += 1
        elif ch == "]": square -= 1
        elif ch == "{": brace += 1
        elif ch == "}":
            if brace == 0:
                return -1
            brace -= 1
        elif ch == ";" and paren == 0 and square == 0 and brace == 0:
            return i
    return -1


def parse_types(files, masked=None):
    """{type_name: {bases: [...], members: set(), writable: set(), member_types: {}, instance_fields: {}, kind: str, files: [...], non_private: bool, namespaces: set()}}"""
    model = {}
    for path, raw in files.items():
        text = masked[path] if masked is not None else mask(raw)
        ns_matches = [(nm.start(), nm.group(1))
                      for nm in re.finditer(r"^\s*namespace\s+([A-Za-z_][\w.]*)", text, re.M)]
        for m in TYPE_DECL.finditer(text):
            kind, name = m.group(1), m.group(2)
            pre_start = max(0, m.start() - 120)
            pre_chunk = text[pre_start:m.start()]
            for sep in (";", "{", "}"):
                sep_i = pre_chunk.rfind(sep)
                if sep_i >= 0:
                    pre_chunk = pre_chunk[sep_i + 1:]
            is_private = re.search(r"\bprivate\b", pre_chunk) is not None
            decl_ns = None
            for ns_pos, ns_val in ns_matches:
                if ns_pos < m.start():
                    decl_ns = ns_val
            bases = _split_bases(m.group(3))
            open_at = text.rindex("{", m.start(), m.end())
            close_at = _match_brace(text, open_at)
            body = text[open_at + 1:close_at]
            entry = model.setdefault(name, {"bases": [], "members": set(),
                                            "writable": set(),
                                            "member_types": {},
                                            "elem_types": {},
                                            "instance_fields": {},
                                            "kind": kind, "files": [],
                                            "non_private": False,
                                            "namespaces": set()})
            entry["bases"] = entry["bases"] or bases
            entry["files"].append(path)
            if not is_private:
                entry["non_private"] = True
            if decl_ns:
                entry["namespaces"].add(decl_ns)
            for head in _top_level_declarations(body, enum=(kind == "enum")):
                mtype = _declared_member_type(head) if kind != "enum" else "__COMPLEX__"
                etype = _declared_element_type(head) if kind != "enum" else "__COMPLEX__"
                is_callable = "(" in _strip_attributes(head)
                # Enum initializers can reference other members (for example,
                # All = Bands | Bits). Only the left-hand declarator is a new
                # member; RHS names must not become phantom members.
                name_head = _strip_attributes(head).split("=", 1)[0] if kind == "enum" else head
                for member in _member_names(name_head):
                    if member and member not in KEYWORDS:
                        entry["members"].add(member)
                        if kind != "enum":
                            prev = entry["member_types"].get(member)
                            if prev is None:
                                entry["member_types"][member] = mtype
                            elif prev != mtype:
                                entry["member_types"][member] = "__COMPLEX__"
                            prev_e = entry["elem_types"].get(member)
                            if prev_e is None:
                                entry["elem_types"][member] = etype
                            elif prev_e != etype:
                                entry["elem_types"][member] = "__COMPLEX__"
                            if not is_callable and member[:1].islower() or member.startswith("_"):
                                prev_f = entry["instance_fields"].get(member)
                                if prev_f is None:
                                    entry["instance_fields"][member] = mtype
                                elif prev_f != mtype:
                                    entry["instance_fields"][member] = "__COMPLEX__"
            if kind != "enum":
                entry["writable"] |= _scan_writable_members(body)
    return model


def _walk_chained_hops(path, text, raw, start_pos, cur_type, prev_member,
                       model, rm_cache, inst_arities, extensions, problems, indexed=False):
    """R186a / R189a: starting right after `receiver.prev_member`, `receiver.Method(...)`,
    or `receiver.Collection[idx]`, walk any chained `.M2.M3...` (including `[idx]`
    hops on `List<T>`/`IList<T>`/`IReadOnlyList<T>`/`T[]`), checking member existence
    AND call arity at every hop."""
    pos = start_pos
    host_type = (_resolve_member_element_type(model, rm_cache, cur_type, prev_member)
                 if indexed
                 else _resolve_member_project_type(model, rm_cache, cur_type, prev_member))
    while host_type is not None:
        m_next = re.match(r"^\s*\.\s*([A-Za-z_]\w*)", text[pos:pos + 96])
        if not m_next:
            break
        nxt_mem = m_next.group(1)
        nxt_end = pos + m_next.end()
        nxt_members = rm_cache.get(host_type)
        if nxt_members is None:
            break
        if nxt_mem not in nxt_members and nxt_mem not in OBJECT_MEMBERS and nxt_mem not in extensions:
            line = text.count("\n", 0, pos + m_next.start(1)) + 1
            problems.append((path, line, host_type, nxt_mem))
            break
        if nxt_mem in OBJECT_MEMBERS or nxt_mem in extensions:
            break
        tail = text[nxt_end:nxt_end + 80]
        cm_open = re.match(r"^\s*(?:<[^>{};()]*>)?\s*\(", tail)
        if cm_open:
            open_paren = nxt_end + cm_open.end() - 1
            ars = _reachable_method_arities(model, inst_arities, host_type, nxt_mem)
            if ars:
                nargs = _count_call_args(raw, open_paren)
                if not any(mn <= nargs <= mx for mn, mx in ars):
                    line = text.count("\n", 0, pos + m_next.start(1)) + 1
                    problems.append((path, line, host_type, nxt_mem))
                    break
            close_paren = _match_paren(text, open_paren)
            if close_paren < 0:
                break
            after_call = text[close_paren + 1:close_paren + 40]
            m_sq_call = re.match(r"^\s*\[", after_call)
            if m_sq_call:
                open_sq = close_paren + 1 + m_sq_call.end() - 1
                close_sq = _match_square(text, open_sq)
                if close_sq < 0 or "," in text[open_sq + 1:close_sq]:
                    break
                pos = close_sq + 1
                host_type = _resolve_member_element_type(model, rm_cache, host_type, nxt_mem)
                continue
            pos = close_paren + 1
            host_type = _resolve_member_project_type(model, rm_cache, host_type, nxt_mem)
            continue
        m_sq = re.match(r"^\s*\[", tail)
        if m_sq:
            open_sq = nxt_end + m_sq.end() - 1
            close_sq = _match_square(text, open_sq)
            if close_sq < 0 or "," in text[open_sq + 1:close_sq]:
                break
            pos = close_sq + 1
            host_type = _resolve_member_element_type(model, rm_cache, host_type, nxt_mem)
            continue
        pos = nxt_end
        host_type = _resolve_member_project_type(model, rm_cache, host_type, nxt_mem)


def _resolve_member_element_type(model, rm_cache, type_name, member, visited=None):
    """R189a: resolve element project type `T` of `receiver.member[idx]`."""
    visited = visited or set()
    if type_name in visited or type_name not in model or rm_cache.get(type_name) is None:
        return None
    visited.add(type_name)
    entry = model[type_name]
    et = entry.get("elem_types", {}).get(member)
    if et is not None:
        return et if (et in model and et != "__COMPLEX__") else None
    for base in entry["bases"]:
        if base in ("object", "Object", "ValueType", "Enum") or base in KNOWN_BCL_INTERFACES:
            continue
        sub = _resolve_member_element_type(model, rm_cache, base, member, visited)
        if sub is not None:
            return sub
    return None


def _resolve_member_project_type(model, rm_cache, type_name, member, visited=None):
    """R186a: resolve the static type of `receiver.member` when `receiver` is a
    closed project type `type_name` and `member` has an unambiguous project type."""
    visited = visited or set()
    if type_name in visited or type_name not in model or rm_cache.get(type_name) is None:
        return None
    visited.add(type_name)
    entry = model[type_name]
    mt = entry.get("member_types", {}).get(member)
    if mt is not None:
        return mt if (mt in model and mt != "__COMPLEX__") else None
    for base in entry["bases"]:
        if base in ("object", "Object", "ValueType", "Enum") or base in KNOWN_BCL_INTERFACES:
            continue
        sub = _resolve_member_project_type(model, rm_cache, base, member, visited)
        if sub is not None:
            return sub
    return None


def parse_extension_members(files, masked=None):
    """Every `this T x` first parameter's method name — a name any receiver
    could reach through an extension method (conservative: type ignored)."""
    names = set()
    for path, raw in files.items():
        text = masked[path] if masked is not None else mask(raw)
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

# R297: a FOREACH variable is a declared local with a known static type, and
# it was invisible to LOCAL_DECL because the token after the name is `in`, not
# `= ; , )`. That is a real hole, not a cosmetic one: it is exactly how
# `ComponentInstanceId owner = id.Owner;` slipped through -- `id` came from
# `foreach (StateVariableId id in ...)`, so no member on any foreach variable in
# the solution was ever checked. The defect shipped and the COMPILER found it
# (CS1061, LabProject.cs:350) while this guard reported zero problems.
#
# Only a project-typed element is judged, exactly like every other local: the
# type comes from the `foreach (Type name in` prefix and is validated against
# the model before anything is reported, so a framework collection stays silent.
FOREACH_DECL = re.compile(
    r"\bforeach\s*\(\s*(?:" + MODIFIERS + r")"
    r"([A-Za-z_][\w.]*(?:<[^>()]*>)?(?:\[\])?)\s+([a-z_]\w*)\s+in\b")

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


def _is_type_visible(model, tname, path, visible_ns=None, file_usings=None, qualified=False):
    tentry = model.get(tname)
    if tentry is None:
        return False
    if not tentry.get("non_private", True) and path not in tentry["files"]:
        return False
    if not qualified and visible_ns is not None:
        decl_nss = tentry.get("namespaces")
        if decl_nss and path not in tentry["files"] and not (decl_nss & visible_ns):
            if not (file_usings and any(u.endswith("." + tname) for u in file_usings)):
                return False
    return True


def _object_initializer_problems_in_text(path, text, model, visible_ns=None, file_usings=None):
    """R183a: catch CS0117 (non-existent member) and CS0200 (read-only property /
    const / readonly field assigned `Prop = expr`) inside `new T(...) { ... }`."""
    out = []
    n = len(text)
    for nm in NEW_OBJ_HEAD.finditer(text):
        raw_t = nm.group(1)
        type_name = raw_t.split(".")[-1]
        if type_name not in model:
            continue
        if not _is_type_visible(model, type_name, path, visible_ns, file_usings, qualified=("." in raw_t)):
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


METHOD_HEAD = re.compile(
    r"(?:^|[;{}])[ \t]*(?:(?:public|private|protected|internal|static|virtual|override|"
    r"abstract|sealed|new|async|unsafe|extern|partial)[ \t]+)+"
    r"([A-Za-z_][\w.<>\[\], ?]*?)[ \t]+([A-Za-z_]\w*)[ \t]*(?:<[^>{};()]*>)?[ \t]*\(",
    re.M,
)


def _parse_param_arity(param_str, skip_extension=False):
    s = param_str.strip()
    if not s:
        return (0, 0)
    parts = []
    depth = 0
    cur = []
    for ch in s:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth = max(0, depth - 1)
        elif ch == "," and depth == 0:
            parts.append("".join(cur).strip())
            cur = []
            continue
        cur.append(ch)
    if "".join(cur).strip():
        parts.append("".join(cur).strip())
    if skip_extension and parts and re.match(r"^this\b", parts[0]):
        return None
    mn = 0
    mx = 0
    for part in parts:
        if re.search(r"\bparams\b", part):
            return (mn, 999)
        mx += 1
        if "=" not in part:
            mn += 1
    return (mn, mx)


def _collect_method_arities(files, masked=None):
    instance_arities = {}
    static_arities = {}
    for path, raw in files.items():
        text = masked[path] if masked is not None else mask(raw)
        tspans = [
            (tm.end() - 1, _match_brace(text, tm.end() - 1), tm.group(2))
            for tm in TYPE_DECL.finditer(text)
        ]
        tspans.sort(key=lambda x: x[1] - x[0])
        for mm in METHOD_HEAD.finditer(text):
            mname = mm.group(2)
            if mname in KEYWORDS:
                continue
            pos = mm.start(2)
            owner = next((tn for o, c, tn in tspans if o < pos < c), None)
            if not owner or mname == owner:
                continue
            close_p = _match_paren(text, mm.end() - 1)
            if close_p < 0:
                continue
            param_str = text[mm.end():close_p]
            ar_inst = _parse_param_arity(param_str, skip_extension=True)
            if ar_inst is not None:
                instance_arities.setdefault((owner, mname), []).append(ar_inst)
            ar_stat = _parse_param_arity(param_str, skip_extension=False)
            if ar_stat is not None:
                static_arities.setdefault((owner, mname), []).append(ar_stat)
    return instance_arities, static_arities


def _reachable_method_arities(model, arity_map, type_name, method_name):
    if type_name not in model:
        return None
    seen = set()
    stack = [type_name]
    out = []
    while stack:
        cur = stack.pop()
        if cur in seen:
            continue
        seen.add(cur)
        info = model.get(cur)
        if info is None:
            return None
        out.extend(arity_map.get((cur, method_name), []))
        for b in info["bases"]:
            if b in KNOWN_BCL_INTERFACES:
                continue
            if b in WPF_CONTROL_BASES and method_name not in WPF_CONTROL_MEMBERS:
                continue
            stack.append(b)
    return out


def _count_call_args(raw, open_paren):
    n = len(raw)
    i = open_paren + 1
    d_par = 1
    buf = []
    while i < n and d_par > 0:
        c = raw[i]
        if c == "/" and i + 1 < n and raw[i + 1] == "/":
            nl = raw.find("\n", i + 2)
            i = n if nl < 0 else nl + 1
            continue
        if c == "/" and i + 1 < n and raw[i + 1] == "*":
            end = raw.find("*/", i + 2)
            i = n if end < 0 else end + 2
            continue
        if c == "@" and i + 1 < n and raw[i + 1] == "\"":
            i += 2
            while i < n:
                if raw[i] == "\"":
                    if i + 1 < n and raw[i + 1] == "\"":
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            buf.append("_")
            continue
        if c in ("\"", "'"):
            q = c
            i += 1
            while i < n:
                if raw[i] == "\\":
                    i += 2
                    continue
                if raw[i] == q:
                    i += 1
                    break
                i += 1
            buf.append("_")
            continue
        if c == "(":
            d_par += 1
            buf.append(c)
        elif c == ")":
            d_par -= 1
            if d_par == 0:
                break
            buf.append(c)
        else:
            buf.append(c)
        i += 1
    s = "".join(buf)
    prev = None
    while prev != s:
        prev = s
        s = re.sub(r"(?<=[A-Za-z0-9_])\s*<[A-Za-z0-9_., \t\r\n\[\]?]+>", "", s)
    if not s.strip():
        return 0
    d_par = 0
    d_br = 0
    d_sq = 0
    commas = 0
    for ch in s:
        if ch == "(":
            d_par += 1
        elif ch == ")":
            d_par = max(0, d_par - 1)
        elif ch == "{":
            d_br += 1
        elif ch == "}":
            d_br = max(0, d_br - 1)
        elif ch == "[":
            d_sq += 1
        elif ch == "]":
            d_sq = max(0, d_sq - 1)
        elif ch == "," and d_par == 0 and d_br == 0 and d_sq == 0:
            commas += 1
    return commas + 1


def member_access_problems(files):
    """[(path, line, type_name, member)] for a member that cannot resolve on a
    receiver whose project type is known, an object-initializer assignment
    (`new T { Member = ... }`) referencing an unknown (`CS0117`) or read-only
    (`CS0200`) member, a nonexistent static `TypeName.Member` (`CS0117`), or a
    method call whose argument count matches no declared overload (`CS7036` /
    `CS1501`)."""
    masked = {p: mask(r) for p, r in files.items()}
    model = parse_types(files, masked=masked)
    extensions = parse_extension_members(files, masked=masked)
    inst_arities, stat_arities = _collect_method_arities(files, masked=masked)
    rm_cache = {tn: reachable_members(model, tn) for tn in model}
    ns_segments = {"System", "Microsoft", "SciChart"}
    declared_namespaces = set()
    fq_types = set()
    file_namespaces = {}
    for p_ns, text_ns in masked.items():
        cur_ns_list = []
        for nm in re.finditer(r"^\s*namespace\s+([A-Za-z_][\w.]*)", text_ns, re.M):
            full_ns = nm.group(1)
            cur_ns_list.append(full_ns)
            parts = full_ns.split(".")
            for k in range(1, len(parts) + 1):
                declared_namespaces.add(".".join(parts[:k]))
            for seg in parts:
                ns_segments.add(seg)
        file_namespaces[p_ns] = cur_ns_list
        for tm in TYPE_DECL.finditer(text_ns):
            tshort = tm.group(2)
            for full_ns in cur_ns_list:
                fq_types.add(full_ns + "." + tshort)

    project_roots = {ns.split(".")[0] for ns in declared_namespaces}
    ui_ctrl_types = {
        tn for tn, info in model.items()
        if any(b in WPF_CONTROL_BASES for b in info["bases"])
    }
    ui_ctrl_re = (
        re.compile(r"\b(" + "|".join(re.escape(u) for u in sorted(ui_ctrl_types))
                   + r")\s+([A-Za-z_]\w*)\s*(?:;|\{|=|,|\))")
        if ui_ctrl_types else None
    )
    non_call_words = KEYWORDS | {
        "nameof", "typeof", "sizeof", "default", "checked", "unchecked", "delegate",
        "catch", "using", "lock", "fixed", "when", "where", "base", "this", "return", "throw", "new", "await", "async",
    }

    def _ui_control_members(tname, seen=None):
        seen = seen or set()
        if tname in seen or tname not in model:
            return set()
        seen.add(tname)
        out = set(model[tname]["members"]) | WPF_CONTROL_MEMBERS | extensions
        for b in model[tname]["bases"]:
            if b in model:
                out |= _ui_control_members(b, seen)
            elif b in KNOWN_BCL_INTERFACES:
                out |= KNOWN_BCL_INTERFACES[b]
        return out

    def _all_class_callables(tname, seen=None):
        seen = seen or set()
        if tname in seen or tname not in model:
            return set()
        seen.add(tname)
        out = set(model[tname]["members"])
        for b in model[tname]["bases"]:
            if b in model:
                out |= _all_class_callables(b, seen)
            elif b not in ("object", "Object") and b not in KNOWN_BCL_INTERFACES:
                out |= FW_BASE_METHODS
        return out

    def _mask_attributes(s):
        out = list(s)
        n = len(s)
        i = 0
        while i < n:
            if out[i] == "[":
                k = i - 1
                while k >= 0 and out[k] in " \t\r\n":
                    k -= 1
                prev_c = out[k] if k >= 0 else ";"
                if not (prev_c.isalnum() or prev_c in "_)]"):
                    depth = 1
                    j = i + 1
                    while j < n and depth > 0:
                        if out[j] == "[":
                            depth += 1
                        elif out[j] == "]":
                            depth -= 1
                        j += 1
                    for m_idx in range(i, j):
                        if out[m_idx] != "\n":
                            out[m_idx] = " "
                    i = j
                    continue
            i += 1
        return "".join(out)

    ui_members_cache = {tn: _ui_control_members(tn) for tn in ui_ctrl_types}
    class_callables_cache = {tn: _all_class_callables(tn) for tn in model}

    problems = []
    for path, raw in files.items():
        text = masked[path]
        # R186b-1: Per-concrete-type XAML & field project UI-control member + arity check
        xctrl_map = {}
        if ui_ctrl_types and path.endswith(".xaml.cs"):
            xf = path[:-3]
            xaml_src = files.get(xf)
            if xaml_src is None and os.path.exists(xf):
                try:
                    xaml_src = open(xf, encoding="utf-8-sig", errors="replace").read()
                except OSError:
                    xaml_src = None
            if xaml_src:
                try:
                    xroot = ET.fromstring(xaml_src)
                    for el in xroot.iter():
                        tag_short = el.tag.split("}")[-1]
                        if tag_short in ui_ctrl_types:
                            for ak, av in el.attrib.items():
                                if ak.split("}")[-1] == "Name":
                                    xctrl_map[av] = tag_short
                except Exception:
                    pass
        if ui_ctrl_re is not None:
            for fm_ui in ui_ctrl_re.finditer(text):
                xctrl_map[fm_ui.group(2)] = fm_ui.group(1)
        for cname, ctype in xctrl_map.items():
            allowed_ui = ui_members_cache.get(ctype, set())
            for m_ui in re.finditer(r"(?<![.\w])%s\s*\.\s*([A-Za-z_]\w*)" % re.escape(cname), text):
                mem_ui = m_ui.group(1)
                if mem_ui not in allowed_ui:
                    line = text.count("\n", 0, m_ui.start()) + 1
                    problems.append((path, line, ctype, mem_ui))
                    continue
                tail_ui = text[m_ui.end():m_ui.end() + 80]
                cm_ui = re.match(r"^\s*(?:<[^>{};()]*>)?\s*\(", tail_ui)
                if cm_ui and mem_ui not in WPF_CONTROL_MEMBERS and mem_ui not in extensions:
                    ars_ui = _reachable_method_arities(model, inst_arities, ctype, mem_ui)
                    if ars_ui:
                        open_p_ui = m_ui.end() + cm_ui.end() - 1
                        nargs_ui = _count_call_args(raw, open_p_ui)
                        if not any(mn <= nargs_ui <= mx for mn, mx in ars_ui):
                            line = text.count("\n", 0, m_ui.start()) + 1
                            problems.append((path, line, ctype, mem_ui))

        # R186b-2: Whole-solution unqualified method call check (CS0103)
        static_imports = set()
        for usm in re.finditer(r"^\s*using\s+static\s+([A-Za-z_][\w.]*)\s*;", text, re.M):
            st_t = usm.group(1).split(".")[-1]
            if st_t in model:
                static_imports |= model[st_t]["members"]
        tspans_call = []
        for tm_c in TYPE_DECL.finditer(text):
            if tm_c.group(1) == "enum":
                continue
            ob_c = text.rindex("{", tm_c.start(), tm_c.end())
            cb_c = _match_brace(text, ob_c)
            tspans_call.append((ob_c, cb_c, tm_c.group(2)))
        if tspans_call:
            tspans_call.sort(key=lambda x: x[1] - x[0])
            txt_no_attr = _mask_attributes(text)
            txt_flat_gen = txt_no_attr
            prev_fg = None
            while prev_fg != txt_flat_gen:
                prev_fg = txt_flat_gen
                txt_flat_gen = re.sub(
                    r"<[A-Za-z0-9_., \t\r\n\[\]\?]+>",
                    lambda mg: " " * len(mg.group(0)),
                    txt_flat_gen)
            for ob_c, cb_c, tname_c in tspans_call:
                allowed_calls = set(static_imports) | OBJECT_MEMBERS
                for ob2, cb2, tn2 in tspans_call:
                    if ob2 <= ob_c and cb_c <= cb2:
                        allowed_calls |= class_callables_cache.get(tn2, set())
                body_c = txt_no_attr[ob_c + 1:cb_c]
                body_fg = txt_flat_gen[ob_c + 1:cb_c]
                local_decls = set(re.findall(
                    r"\b[A-Za-z_][\w.]*(?:\[\])?\s+([a-z_]\w*)\s*(?:=|,|\)|;)", body_fg))
                # A foreach variable can itself be a delegate, but it is
                # callable only INSIDE that foreach body: adding it to the
                # whole class would hide a CS0103 in a sibling method.
                # Generic arguments have been blanked in body_fg already.
                foreach_scopes = []
                for fm in re.finditer(
                        r"\bforeach\s*\(\s*[A-Za-z_][\w.]*(?:\s*\[\])?\s+([a-z_]\w*)\s+in\b", body_fg):
                    op = body_fg.find("(", fm.start(), fm.end())
                    cp = _match_paren(body_fg, op)
                    if cp < 0:
                        continue
                    start = cp + 1
                    while start < len(body_fg) and body_fg[start].isspace():
                        start += 1
                    # Includes nested if/else or for/while statements, with
                    # their own semicolons/blocks; never leak to the next one.
                    end = _statement_end(body_fg, start)
                    if end >= start:
                        foreach_scopes.append((fm.group(1), start, end))
                local_fns = {name for declared_type, name in re.findall(
                    r"\b([A-Za-z_][\w.]*(?:\[\])?)\s+([A-Za-z_]\w*)\s*\(", body_fg)
                    if declared_type not in KEYWORDS}
                allowed_here = allowed_calls | local_decls | local_fns
                for cm_hit in re.finditer(
                        r"(?<![.\w])([A-Za-z_]\w*)\s*(?:<[A-Za-z0-9_., \t\[\]]+>)?\s*\(",
                        body_c):
                    fn_c = cm_hit.group(1)
                    if fn_c in non_call_words or fn_c == tname_c or fn_c in allowed_here:
                        continue
                    if any(fn_c == v and lo <= cm_hit.start() <= hi for v, lo, hi in foreach_scopes):
                        continue
                    pre_c = body_fg[max(0, cm_hit.start() - 60):cm_hit.start()]
                    if re.search(r"(?:\bnew|\bdelegate|\bevent|\bclass|\bstruct|\binterface)\s+$", pre_c):
                        continue
                    if (re.search(r"[A-Za-z0-9_>\[\]\?]\s+$", pre_c)
                            and not re.search(r"\b(?:return|throw|await|yield|case|else)\s+$", pre_c)):
                        continue
                    abs_pos_c = ob_c + 1 + cm_hit.start()
                    innermost_c = next((tn2 for o2, c2, tn2 in tspans_call if o2 < abs_pos_c < c2), None)
                    if innermost_c != tname_c:
                        continue
                    line = text.count("\n", 0, abs_pos_c) + 1
                    problems.append((path, line, tname_c, fn_c))
        # R186: Validate `using Namespace;` directives across project namespaces:
        #   - CS0138: `using` applied to a declared type (e.g. `using Enf.OcsFFT.Core.Workbench;`)
        #   - CS0234: nonexistent sub-namespace under a project root (e.g. `using Enf.OcsFFT.Core.Logic;`)
        cur_file_ns = file_namespaces.get(path) or []
        for um in re.finditer(
                r"^\s*using\s+(?!static\b)(?![A-Za-z_]\w*\s*=)([A-Za-z_][\w.]*)\s*;",
                text, re.M):
            target = um.group(1)
            candidates = [target]
            for fn in cur_file_ns:
                parts = fn.split(".")
                for k in range(len(parts), 0, -1):
                    candidates.append(".".join(parts[:k]) + "." + target)
            if any(c in declared_namespaces for c in candidates):
                continue
            hit_type = next((c for c in candidates if c in fq_types), None)
            root_seg = target.split(".")[0]
            if hit_type is not None:
                parent, leaf = hit_type.rsplit(".", 1)
                line = text.count("\n", 0, um.start()) + 1
                problems.append((path, line, parent, leaf))
            elif root_seg in project_roots and "." in target:
                parent, leaf = target.rsplit(".", 1)
                line = text.count("\n", 0, um.start()) + 1
                problems.append((path, line, parent, leaf))

        file_usings = {
            um.group(1)
            for um in re.finditer(r"^\s*using\s+(?:static\s+)?([A-Za-z_][\w.]*)\s*;", text, re.M)
        }
        visible_ns = set(file_usings)
        for fn_ns in cur_file_ns:
            parts = fn_ns.split(".")
            for k in range(1, len(parts) + 1):
                visible_ns.add(".".join(parts[:k]))

        problems.extend(_object_initializer_problems_in_text(
            path, text, model, visible_ns=visible_ns, file_usings=file_usings))

        # R184a: Static `TypeName.Member` existence (`CS0117`) + static method
        # call arity (`CS1501`/`CS7036`) when `TypeName` is a known project type
        # and not shadowed by a PascalCase property/field of another type.
        cap_fields = {}
        for fm in re.finditer(r"\b([A-Za-z_][\w.<>\[\]]*)\s+([A-Z]\w*)\s*(?:;|\{|=|,|\))", text):
            ft = fm.group(1).split("<")[0].split("[")[0].split(".")[-1]
            cap_fields[fm.group(2)] = ft if ft in model else "__OTHER__"

        for sm in re.finditer(r"(?<![\w.])([A-Z]\w*)\s*\.\s*([A-Za-z_]\w*)", text):
            tname, member = sm.group(1), sm.group(2)
            if tname not in model or tname in ns_segments or cap_fields.get(tname) == "__OTHER__":
                continue
            if not _is_type_visible(model, tname, path, visible_ns, file_usings, qualified=False):
                continue
            cand_types = [tname] + ([cap_fields[tname]] if tname in cap_fields else [])
            ok_member = False
            for ct in cand_types:
                rm = rm_cache.get(ct)
                if (rm is None or member in rm or member in OBJECT_MEMBERS
                        or member in extensions or member in model or member in ns_segments):
                    ok_member = True
                    break
            if not ok_member:
                line = text.count("\n", 0, sm.start()) + 1
                problems.append((path, line, tname, member))
                continue
            # Check static call arity if immediately followed by `<...>?(`
            tail = text[sm.end():sm.end() + 80]
            cm_open = re.match(r"^\s*(?:<[^>{};()]*>)?\s*\(", tail)
            if cm_open and member not in OBJECT_MEMBERS and member not in extensions:
                ars = []
                unknown_ar = False
                for ct in cand_types:
                    r_ar = _reachable_method_arities(model, stat_arities, ct, member)
                    if r_ar is None:
                        unknown_ar = True
                        break
                    ars.extend(r_ar)
                if not unknown_ar and ars:
                    open_paren = sm.end() + cm_open.end() - 1
                    nargs = _count_call_args(raw, open_paren)
                    if not any(mn <= nargs <= mx for mn, mx in ars):
                        line = text.count("\n", 0, sm.start()) + 1
                        problems.append((path, line, tname, member))
                        continue
                if tname not in cap_fields and member not in model:
                    close_paren = _match_paren(text, sm.end() + cm_open.end() - 1)
                    if close_paren >= 0:
                        _walk_chained_hops(path, text, raw, close_paren + 1, tname, member,
                                           model, rm_cache, inst_arities, extensions, problems)
            elif (not cm_open and not re.match(r"^\s*\[", tail)
                  and tname not in cap_fields and member not in OBJECT_MEMBERS
                  and member not in extensions and member not in model):
                _walk_chained_hops(path, text, raw, sm.end(), tname, member,
                                   model, rm_cache, inst_arities, extensions, problems)

        spans = block_spans(text)
        span_map = {o: c for o, c in spans}
        # locals/fields/params: Type name = / ; / , / ) — each with the block it lives in
        declared = []
        file_local_names_in_span = set()
        for m in LOCAL_DECL.finditer(text):
            raw_tn = m.group(1)
            type_name, var = raw_tn.split(".")[-1], m.group(2)
            if (type_name in model and var not in KEYWORDS
                    and _is_type_visible(model, type_name, path, visible_ns, file_usings, qualified=("." in raw_tn))):
                scope = _declaration_scope(text, spans, span_map, m.start(1))
                if scope is not None:
                    declared.append((var, type_name, scope, m.start(1)))
                    file_local_names_in_span.add((scope, var))
        # R186a: propagate project-typed instance fields across `partial` class files
        for tm in TYPE_DECL.finditer(text):
            tname_part = tm.group(2)
            tentry = model.get(tname_part)
            if tentry and len(tentry.get("files", ())) > 1:
                open_b = text.rindex("{", tm.start(), tm.end())
                close_b = _match_brace(text, open_b)
                cscope = (open_b, close_b)
                for fname, ftype in tentry.get("instance_fields", {}).items():
                    if ftype in model and ftype != "__COMPLEX__" and (cscope, fname) not in file_local_names_in_span:
                        if not re.search(r"\b" + re.escape(fname) + r"\s*(?:=|;|,|\))", text[open_b:close_b]):
                            declared.append((fname, ftype, cscope, open_b + 1))
        _new_initializer = re.compile(r"\s*\{")
        _new_semicolon = re.compile(r"\s*;")
        _new_hop = re.compile(r"\s*\.\s*([A-Za-z_]\w*)")
        _new_call = re.compile(r"\s*(?:<[^>{};()]*>)?\s*\(")

        def _new_expression_type(type_name, opening):
            # `var x = new A().Decode()` has Decode's result type, NOT A.
            # Walk only statically known project-member return types. If any
            # hop is unknown/generic/framework, do not guess a receiver type.
            pos = opening
            if text[pos] == "(":
                close = _match_paren(text, pos)
                if close < 0:
                    return None
                pos = close + 1
                after = _new_initializer.match(text, pos)
                if after:
                    brace = after.end() - 1
                    pos = _match_brace(text, brace) + 1
            else:
                pos = _match_brace(text, pos) + 1
            cur = type_name
            while cur is not None:
                if _new_semicolon.match(text, pos):
                    return cur
                hop = _new_hop.match(text, pos)
                if not hop:
                    return None
                member = hop.group(1)
                pos = hop.end()
                next_type = _resolve_member_project_type(model, rm_cache, cur, member)
                call = _new_call.match(text, pos)
                if call:
                    close = _match_paren(text, call.end() - 1)
                    if close < 0:
                        return None
                    pos = close + 1
                cur = next_type
            return None

        # R297: `foreach (ProjectType name in ...)` declares a local exactly
        # like `ProjectType name = ...`. Without this the receiver type is
        # unknown, every member access through such a variable is skipped, and
        # a whole class of CS1061 is invisible (see FOREACH_DECL).
        for m in FOREACH_DECL.finditer(text):
            raw_tn = m.group(1)
            type_name = raw_tn.split("<")[0].split("[")[0].split(".")[-1]
            var = m.group(2)
            if (type_name in model and var not in KEYWORDS
                    and _is_type_visible(model, type_name, path, visible_ns, file_usings,
                                         qualified=("." in raw_tn))):
                # Scope is the LOOP BODY, not the enclosing method. Scanning to
                # the end of the method instead reported `c.Length` at line
                # 16169 (`foreach (double[] c in evenChunks)`) against an
                # unrelated `foreach (TerminalChunk c in chunks)` 1 500 lines
                # away -- a false positive with no limit, because the nearest
                # earlier binding of the name won. Walk forward from the `in`
                # expression to the loop's opening brace and use that block.
                body_open = -1
                depth = 0
                for i2 in range(m.end(), min(len(masked[path]), m.end() + 4000)):
                    ch2 = masked[path][i2]
                    # Depth is clamped at zero. The search starts AFTER the
                    # `in` keyword, so a `)` belonging to the collection
                    # expression (`project.State.Values.Keys)`) closes a paren
                    # this scan never opened; without the clamp the depth went
                    # to -1, the first `{` of the loop body was skipped, and the
                    # "loop body" became the inner `if` block -- which is why
                    # `id.Owner` (declared just before that `if`) was missed.
                    if ch2 in "([":
                        depth += 1
                    elif ch2 in ")]":
                        depth = max(0, depth - 1)
                    elif ch2 == "{" and depth == 0:
                        body_open = i2
                        break
                    elif ch2 == ";" and depth == 0:
                        break        # a one-line `foreach` without braces
                if body_open >= 0:
                    body_close = _match_brace(masked[path], body_open)
                    # The loop body must be CLIPPED to the enclosing block. If
                    # the loop is nested inside another loop, the inner body's
                    # close brace can be the outer loop's, and an unrelated
                    # statement after the inner loop would be judged -- which is
                    # how `c.Length` inside `foreach (double[] c ...)` was
                    # reported against `foreach (TerminalChunk c ...)` 1 500
                    # lines away. Clipping keeps the variable visible inside its
                    # own body (including nested blocks, which is where the
                    # original `id.Owner` defect lived) and nothing outside it.
                    outer = innermost_span(spans, m.end())
                    if outer is not None:
                        body_open = max(body_open, outer[0])
                        body_close = min(body_close, outer[1])
                    if body_close > body_open:
                        declared.append((var, type_name, (body_open, body_close), m.end()))

        for m in VAR_NEW_DECL.finditer(text):
            raw_tn = m.group(2)
            var, type_name = m.group(1), raw_tn.split(".")[-1]
            if (type_name in model and var not in KEYWORDS
                    and _is_type_visible(model, type_name, path, visible_ns, file_usings, qualified=("." in raw_tn))):
                inferred = _new_expression_type(type_name, m.end() - 1)
                scope = innermost_span(spans, m.start(1))
                if inferred is not None and scope is not None:
                    declared.append((var, inferred, scope, m.start(1)))

        def _finish_var_rhs_type(cur_t, delim, delim_pos):
            if cur_t is None:
                return None
            if delim == ";":
                return cur_t
            cp = _match_paren(text, delim_pos)
            if cp < 0:
                return None
            rest = text[cp + 1:cp + 80]
            if re.match(r"^\s*;", rest):
                return cur_t
            m_prop = re.match(r"^\s*\.\s*([A-Za-z_]\w*)\s*;", rest)
            if m_prop:
                return _resolve_member_project_type(model, rm_cache, cur_t, m_prop.group(1))
            return None

        # R186a: `var x = TypeName.Factory(...)` or `var x = TypeName.Prop;`
        for m in re.finditer(
                r"\bvar\s+([A-Za-z_]\w*)\s*=\s*([A-Z]\w*)\s*\.\s*([A-Za-z_]\w*)\s*(\(|;)",
                text):
            var, tsrc, msrc, delim = m.group(1), m.group(2), m.group(3), m.group(4)
            if (var not in KEYWORDS and tsrc in model and tsrc not in ns_segments
                    and tsrc not in cap_fields):
                base_t = _resolve_member_project_type(model, rm_cache, tsrc, msrc)
                inferred = _finish_var_rhs_type(base_t, delim, m.end() - 1)
                if inferred is not None:
                    scope = innermost_span(spans, m.start(1))
                    if scope is not None:
                        declared.append((var, inferred, scope, m.start(1)))
        # R186a: `var y = receiver.Member(...)` or `var y = receiver.Prop;` from known locals/fields
        known_by_name = {}
        for v_nm, t_nm, _sc, _at in declared:
            known_by_name.setdefault(v_nm, set()).add(t_nm)
        for m in re.finditer(
                r"\bvar\s+([A-Za-z_]\w*)\s*=\s*([a-z_]\w*)\s*\.\s*([A-Za-z_]\w*)\s*(\(|;)",
                text):
            var, rcv, msrc, delim = m.group(1), m.group(2), m.group(3), m.group(4)
            if var not in KEYWORDS and len(known_by_name.get(rcv, ())) == 1:
                rcv_t = next(iter(known_by_name[rcv]))
                base_t = _resolve_member_project_type(model, rm_cache, rcv_t, msrc)
                inferred = _finish_var_rhs_type(base_t, delim, m.end() - 1)
                if inferred is not None:
                    scope = innermost_span(spans, m.start(1))
                    if scope is not None:
                        declared.append((var, inferred, scope, m.start(1)))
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
            members = rm_cache.get(type_name)
            if members is None:
                continue
            lo, hi = scope if scope else (0, len(text))
            sub = text[lo:hi]
            for m in re.finditer(r"(?<![\w.])%s\s*\.\s*([A-Za-z_]\w*)" % re.escape(var),
                                 sub):
                member = m.group(1)
                if member not in members and member not in OBJECT_MEMBERS and member not in extensions:
                    line = text.count("\n", 0, lo + m.start()) + 1
                    problems.append((path, line, type_name, member))
                    continue
                if member in OBJECT_MEMBERS or member in extensions:
                    continue
                tail = sub[m.end():m.end() + 80]
                cm_open = re.match(r"^\s*(?:<[^>{};()]*>)?\s*\(", tail)
                if cm_open:
                    open_paren = lo + m.end() + cm_open.end() - 1
                    ars = _reachable_method_arities(model, inst_arities, type_name, member)
                    if ars:
                        nargs = _count_call_args(raw, open_paren)
                        if not any(mn <= nargs <= mx for mn, mx in ars):
                            line = text.count("\n", 0, lo + m.start()) + 1
                            problems.append((path, line, type_name, member))
                            continue
                    close_paren = _match_paren(text, open_paren)
                    if close_paren >= 0:
                        _walk_chained_hops(path, text, raw, close_paren + 1, type_name, member,
                                           model, rm_cache, inst_arities, extensions, problems)
                elif re.match(r"^\s*\[", tail):
                    m_sq0 = re.match(r"^\s*\[", tail)
                    open_sq0 = lo + m.end() + m_sq0.end() - 1
                    close_sq0 = _match_square(text, open_sq0)
                    if close_sq0 >= 0 and "," not in text[open_sq0 + 1:close_sq0]:
                        _walk_chained_hops(path, text, raw, close_sq0 + 1, type_name, member,
                                           model, rm_cache, inst_arities, extensions, problems, indexed=True)
                else:
                    _walk_chained_hops(path, text, raw, lo + m.end(), type_name, member,
                                       model, rm_cache, inst_arities, extensions, problems)
    return problems
