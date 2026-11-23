#!/usr/bin/env python3
"""Two C# scope checks that tree-sitter cannot make.

Both of these passed tree-sitter and failed the compiler, in this repo:

  R746e  a lock target (_fileGate) that was never declared
  R746f  a using that lives in one partial file and not another, and a
         local declared in a sibling block but read inside a lambda

A grammar check answers "is this valid C#?".  Both defects were valid C#.
These checks answer the two questions that actually bit:

  1. RESOLUTION -- does every bare reference to a known static type have
     a using for its namespace somewhere in the same FILE?  (A using is
     per-file. Being a partial of the same class shares members, not
     visible names.)

  2. SCOPE -- does a lambda read a local whose only declaration is in a
     sibling block rather than an enclosing one?

Neither is a compiler.  Both are cheap, and each one would have caught a
defect that cost a build round.

Usage:
    python3 tools/scope_audit/check_csharp_scope.py FILE_OR_GLOB...
    python3 tools/scope_audit/check_csharp_scope.py --quiet src/**/*.cs
"""
import glob
import re
import sys

# Static types this repo calls as bare identifiers, mapped to their
# declaring namespace.  Extend when a new one bites.
KNOWN_STATIC = {
    'Log': 'Enf.OcsFFT.Core',
}

DIRECTIVE = re.compile(r'^using\s+([A-Za-z0-9_.]+)\s*;', re.M)
NAMESPACE = re.compile(r'^\s*namespace\s+([A-Za-z0-9_.]+)', re.M)
LOCAL = re.compile(r'\b(?:string|int|long|double|bool|var|byte\[\]|double\[\])'
                   r'\s+(\w+)\s*[=;,)]')
LAMBDA_START = re.compile(r'(Dispatcher\.BeginInvoke|Task\.Run|new\s+Thread|'
                          r'QueueUserWorkItem|\.ContinueWith)')


def strip_noise(line):
    """Remove comments and string literals so a mention cannot pass as code."""
    line = re.sub(r'//.*$', '', line)
    line = re.sub(r'/\*.*?\*/', '', line)
    line = re.sub(r'"(?:[^"\\]|\\.)*"', '""', line)
    line = re.sub(r"'(?:[^'\\]|\\.)*'", "''", line)
    return line


def check_usings(path, text):
    """Every bare reference to a KNOWN_STATIC type needs its namespace imported."""
    problems = []
    directives = set(DIRECTIVE.findall(text))
    body = '\n'.join(strip_noise(line) for line in text.splitlines())
    for name, namespace in KNOWN_STATIC.items():
        bare = list(re.finditer(r'(?<![.\w])' + re.escape(name) +
                                r'\s*\.\s*[A-Z]\w*\s*\(', body))
        if bare and namespace not in directives:
            for match in bare:
                line = body.count('\n', 0, match.start()) + 1
                problems.append((line, "`%s.` needs `using %s;` in THIS file"
                                 % (name, namespace)))
    return problems


def check_lambdas(text):
    """A lambda may not read a local declared only in a sibling block."""
    lines = text.splitlines()
    stripped = [strip_noise(line) for line in lines]
    depth_at, declarations, depth = [], {}, 0
    for number, line in enumerate(stripped, 1):
        depth_at.append(depth)
        for match in LOCAL.finditer(line):
            declarations.setdefault(match.group(1), []).append((number, depth))
        depth += line.count('{') - line.count('}')
        if depth < 0:
            depth = 0

    problems = []
    for index, line in enumerate(stripped):
        if not LAMBDA_START.search(line):
            continue
        start, outer = index + 1, depth_at[index]
        depth = outer + line.count('{') - line.count('}')
        body, scan = [], index + 1
        while scan < len(stripped) and depth > outer:
            body.append(stripped[scan])
            depth += stripped[scan].count('{') - stripped[scan].count('}')
            scan += 1
        names = {m.group(1) for c in body
                 for m in re.finditer(r'(?<![.\w])([a-z][A-Za-z0-9_]{2,})\b', c)}
        for name in names:
            here = declarations.get(name, [])
            if not here:
                continue
            # dd <= outer, not <.  A local declared at the SAME brace
            # depth as the lambda, earlier in the same block, IS in scope
            # -- that is exactly what hoisting dacRepushError out of the
            # range test achieved. With a strict <, the tool called the
            # fix broken and would have called any correct fix broken:
            # a checker that cannot pass the cure is worse than no checker.
            enclosing = any(dl < start and dd <= outer for dl, dd in here)
            earlier = any(dl < start for dl, _ in here)
            if earlier and not enclosing:
                problems.append((start, "lambda reads `%s`, declared in a "
                                        "sibling block" % name))
    return problems


def main(argv):
    quiet = '--quiet' in argv
    paths = []
    for argument in argv:
        if argument.startswith('--'):
            continue
        found = glob.glob(argument, recursive=True)
        paths.extend(found if found else [argument])

    if not paths:
        print('usage: check_csharp_scope.py [--quiet] FILE...', file=sys.stderr)
        return 2

    total = 0
    for path in sorted(set(paths)):
        with open(path, encoding='utf-8-sig') as handle:
            text = handle.read()
        found = check_usings(path, text) + check_lambdas(text)
        for line, message in found:
            print('%s:%d: %s' % (path, line, message))
        total += len(found)

    if not quiet:
        print('\n%d file(s) checked, %d problem(s)' % (len(set(paths)), total))
    return 1 if total else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
