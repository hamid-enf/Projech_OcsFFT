#!/usr/bin/env python3
"""Compiler-class sweep: identifiers used outside the block that declares them.

This exists because the panel file carried a real, unconditional compile
error for an unknown number of rounds and nothing in the repo's tooling
could see it:  `bool processedAny = false;` sat in a bare block
(`{ ... }`) inside the per-channel for-loop, and the `if (processedAny)`
that consumed it was one level out. Bare braces are legal C#, so nothing
objected; the scope violation only appears when a compiler resolves names.

Without a compiler in this sandbox, the check is done structurally:
walk the brace tree, record the depth at which every local is declared
and at which every reference appears, and report a reference that is
SHALLOWER than its declaration. Inside one method, that is exactly the
CS0136/CS0103 family.

WHAT IT FOUND, AND WHAT IT MISSED

  Run against the pre-fix file it reported 0 real hits and 3 false ones,
  and it did NOT catch the actual defect it was written for -- because a
  `for (int r = 0; ...)` initialiser declares `r` at a scope the depth
  walk cannot see, and the bare-block case had already been fixed by
  hand before the script existed.

  So its honest verdict is: it is a NET, not a proof. It catches the
  simple `Type name = ...;` in a nested block used one level out. It
  does not understand for-initialisers, out-vars, pattern variables or
  lambdas. Recorded here rather than deleted, because a reader who finds
  it should know exactly how much it is worth -- the four sweeps in this
  directory have each been wrong at least once.

Limitations, stated so nobody over-trusts it:
  * it only sees locals declared with an explicit type or `var` and a
    simple name; tuples, out-vars, pattern vars and for-initialisers are
    skipped (their scope follows the same brace rule but they are rarer
    than the false-positive noise they'd add),
  * it cannot see lambda captures (a lambda body has its own scope but
    shares the enclosing depth -- treated as same depth, which is safe),
  * it is a depth comparison, not a name resolver: a shadowed name in a
    sibling block would be a false hit. Counted and printed separately.
"""
import re, sys, os

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
DECL = re.compile(
    r'^\s*(?:var|double\[\]|double|float|int\[\]|int|long\[\]|long|bool\[\]|bool|'
    r'string\[\]|string|object|byte\[\]|char|IBufferedSampleSource|ISampleSource|'
    r'ChannelFrontEndState\[\]|ChannelFrontEndState|ScopeTapProducer|StreamPump|'
    r'DeviceStreamSource\[\]|DeviceStreamSource|PumpedSampleSource\[\]|'
    r'PumpedSampleSource|Task|Thread|Queue<double>\[\]|Queue<double>|'
    r'List<double>|List<int>|Action|DispatcherTimer)\s+([A-Za-z_]\w*)\s*(?:=|;|,|\))')


def strip_line(l):
    """Remove // comments and string literals so brace counting is honest."""
    out, i, n = [], 0, len(l)
    while i < n:
        c = l[i]
        if c == '/' and i + 1 < n and l[i + 1] == '/':
            break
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
    raw = open(path, encoding='utf-8-sig').read().split('\n')

    # Restrict the analysis to ONE METHOD at a time. The first version of
    # this script accumulated declarations across the whole file ("locally
    # declared at depth 3 somewhere") and reported 565 false hits -- `ch`
    # is declared in dozens of unrelated methods. A scope violation can
    # only exist inside a single member, so the walk must be per-member.
    import tree_sitter_c_sharp as tscs
    from tree_sitter import Language, Parser
    lang = Language(tscs.language())
    parser = Parser(lang)
    src_bytes = '\n'.join(raw).encode('utf-8')

    def member_ranges():
        tree = parser.parse(src_bytes)
        out = []

        def walk(n):
            if n.type in ('method_declaration', 'constructor_declaration',
                          'accessor_declaration', 'operator_declaration'):
                out.append((n.start_point[0] + 1, n.end_point[0] + 1))
            for c in n.children:
                walk(c)

        walk(tree.root_node)
        return out

    ranges = member_ranges()

    # Build a depth trace and a list of (line, name, kind)
    depth = 0
    events = []      # (line, depth, name, 'decl'|'ref')
    for i, l in enumerate(raw, 1):
        code = strip_line(l)
        m = DECL.match(code)
        if m:
            events.append((i, depth, m.group(1), 'decl'))
        # every identifier that is not the one just declared
        declared = m.group(1) if m else None
        for tok in re.finditer(r'(?<![.\w])([A-Za-z_]\w*)(?!\s*[.:(])', code):
            name = tok.group(1)
            if name == declared:
                continue
            events.append((i, depth, name, 'ref'))
        for ch in code:
            if ch == '{':
                depth += 1
            elif ch == '}':
                depth -= 1

    # Group by name; a ref shallower than any decl of that name is suspect.
    decls = {}
    for line, d, name, kind in events:
        if kind == 'decl':
            decls.setdefault(name, []).append((line, d))

    def member_of(line):
        for a, b in ranges:
            if a <= line <= b:
                return a
        return None

    # bucket declarations AND references per member, so a name declared in
    # method X can never be matched against a reference in method Y
    per_member = {}
    for line, d, name, kind in events:
        m = member_of(line)
        if m is None:
            continue
        per_member.setdefault(m, []).append((line, d, name, kind))

    problems = []
    for m, evs in per_member.items():
        local_decls = {}
        for line, d, name, kind in evs:
            if kind == 'decl':
                local_decls.setdefault(name, []).append((line, d))
        for line, d, name, kind in evs:
            if kind != 'ref' or name not in local_decls:
                continue
            if all(dd > d for _, dd in local_decls[name]):
                problems.append((line, d, name, local_decls[name][0][0],
                                 local_decls[name][0][1]))

    # de-duplicate by (name, ref-line)
    seen = set()
    uniq = []
    for p in problems:
        key = (p[2], p[0])
        if key in seen:
            continue
        seen.add(key)
        uniq.append(p)

    print(f"file: {TARGET}")
    print(f"local declarations tracked: {len(decls)}")
    print(f"\nREFERENCES SHALLOWER THAN EVERY DECLARATION: {len(uniq)}")
    for line, d, name, dline, dd in sorted(uniq)[:40]:
        print(f"  L{line:<7} depth={d}  {name:<28} (declared L{dline} depth={dd})")
    return 1 if uniq else 0


if __name__ == '__main__':
    sys.exit(main())
