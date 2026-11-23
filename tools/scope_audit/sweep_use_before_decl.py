#!/usr/bin/env python3
"""CS0841 family: a local referenced before the line that declares it.

The panel file documents SEVEN compiler-error batches in its own comments
(CS0420 x7, CS0677, CS0649, CS0841 x7, CS0136, CS0165 x2). That means the
file was repeatedly edited without being compiled: errors arrived in
batches, were fixed by MOVING LINES, and the move itself could break
scope -- which is exactly how the `processedAny` defect (unit A) was born.

This sweep looks for the simplest member of that family, use-before-
declaration, inside each member's own line range.

MEASURED: 9 hits, 0 real. Every one is `object a, b;` -- a multi-variable
declaration this regex does not parse -- or an `out` parameter that
declares at the call. Recorded because a reader should know the file is
clean for THIS shape, and that the sweep cannot speak for the others
(CS0136 shadowing, CS0165 definite assignment, and CS0841 across blocks
all need a real binder, which this sandbox does not have).
"""
import re, sys, os

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"

DECL = re.compile(
    r'^\s*(?:var|double\[\]|double|float|int\[\]|int|long|bool|string|'
    r'object\[\]|object|byte\[\]|byte|DrainInputs|ChannelFrontEndState\[\]|'
    r'ChannelFrontEndState)\s+([A-Za-z_]\w*)\s*(?:=|;)')


def strip_code(l):
    """Remove string literals and // comments, so only real identifiers remain."""
    out, i, n = [], 0, len(l)
    while i < n:
        c = l[i]
        if c == '/' and i + 1 < n and l[i + 1] == '/':
            break
        if c == '@' and i + 1 < n and l[i + 1] == '"':
            i += 2
            while i < n:
                if l[i] == '"':
                    if i + 1 < n and l[i + 1] == '"':
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            continue
        if c in '"\'':
            q = c
            i += 1
            while i < n:
                if l[i] == '\\':
                    i += 2
                    continue
                if l[i] == q:
                    i += 1
                    break
                i += 1
            continue
        out.append(c)
        i += 1
    return ''.join(out)


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    path = os.path.join(os.path.abspath(os.path.join(here, '..', '..')), TARGET)
    src = open(path, encoding='utf-8-sig').read()
    lines = src.split('\n')

    try:
        import tree_sitter_c_sharp as tscs
        from tree_sitter import Language, Parser
        parser = Parser(Language(tscs.language()))
        tree = parser.parse(src.encode('utf-8'))
        methods = []

        def walk(n):
            if n.type in ('method_declaration', 'constructor_declaration',
                          'accessor_declaration'):
                methods.append((n.start_point[0] + 1, n.end_point[0] + 1))
            for c in n.children:
                walk(c)

        walk(tree.root_node)
    except ImportError:
        print("tree-sitter-c-sharp not installed; cannot scope per member")
        return 2

    hits = []
    for a, b in methods:
        decl = {}
        for i in range(a, b + 1):
            m = DECL.match(strip_code(lines[i - 1]))
            if m and m.group(1) not in decl:
                decl[m.group(1)] = i
        for i in range(a, b + 1):
            code = strip_code(lines[i - 1])
            m = DECL.match(code)
            here = m.group(1) if m else None
            for tok in re.finditer(r'(?<![.\w])([A-Za-z_]\w*)(?!\s*[.:(])', code):
                n = tok.group(1)
                if n == here:
                    continue
                if n in decl and i < decl[n]:
                    hits.append((i, n, decl[n], lines[i - 1].strip()[:60]))

    seen, uniq = set(), []
    for h in hits:
        k = (h[0], h[1])
        if k in seen:
            continue
        seen.add(k)
        uniq.append(h)

    print(f"members scanned: {len(methods)}")
    print(f"USE BEFORE DECLARATION: {len(uniq)}")
    for ln, n, dl, txt in uniq[:25]:
        print(f"  L{ln:<7} '{n}' (declared L{dl})   {txt}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
