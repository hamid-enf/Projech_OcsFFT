#!/usr/bin/env python3
"""R162a: narrowly distinguish framework Math methods from invoked properties."""
import collections
import re
import sys
import tempfile
from pathlib import Path

# An optional repo root allows safe execution against a scratch checkout.
root = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / 'tools'))
import static_checks as checks

PROPERTIES = 'class H { public double Floor { get; } public double Ceiling { get; } public double TraceDb { get; } }\n'
CASES = [
    ('Math methods and three bad property invocations', 'using System;\n' + PROPERTIES +
        'class C { void Run(H h) { Math.Floor(1.0); Math.Ceiling(1.0); h.Floor(); h.Ceiling(); h.TraceDb(); } }',
        ['Floor', 'Ceiling', 'TraceDb']),
    ('explicit System.Math', PROPERTIES + 'class C { void Run() { System.Math.Floor(1.0); System.Math.Ceiling(1.0); } }', []),
    ('explicit global System.Math', PROPERTIES + 'class C { void Run() { global::System.Math.Floor(1.0); } }', []),
    ('missing using does not grant a Math exemption', PROPERTIES + 'class C { void Run() { Math.Floor(1.0); } }', ['Floor']),
    ('property TraceDb is never a Math method exemption', 'using System;\n' + PROPERTIES + 'class C { void Run() { Math.TraceDb(); } }', ['TraceDb']),
    ('nested receiver is not the framework', 'using System;\n' + PROPERTIES + 'class C { void Run(dynamic other) { other.Math.Floor(1.0); } }', ['Floor']),
    ('Math alias is ambiguous', 'using System;\nusing Math = Other;\n' + PROPERTIES + 'class C { void Run() { Math.Floor(1.0); } }', ['Floor']),
    ('System alias is ambiguous', 'using System = Other;\n' + PROPERTIES + 'class C { void Run() { System.Math.Ceiling(1.0); } }', ['Ceiling']),
    ('local Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { void Run(dynamic h) { var Math = h; Math.Floor(); } }', ['Floor']),
    ('field Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { dynamic Math; void Run() { Math.Ceiling(); } }', ['Ceiling']),
    ('property Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { dynamic Math { get; } void Run() { Math.Floor(); } }', ['Floor']),
    ('declared Math type is ambiguous', 'using System;\n' + PROPERTIES + 'class Math {} class C { void Run() { Math.Floor(); } }', ['Floor']),
    ('shadow in comment is ignored', 'using System;\n// class Math {}\n' + PROPERTIES + 'class C { void Run() { Math.Floor(1); } }', []),
    ('Math in a string does not shadow', 'using System;\n' + PROPERTIES + 'class C { void Run() { var s = "class Math {}"; Math.Ceiling(1); } }', []),
    ('parameter Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { void Run(dynamic Math) { Math.Floor(); } }', ['Floor']),
    ('second local Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { void Run() { int other = 0, Math = 1; Math.Ceiling(); } }', ['Ceiling']),
    ('escaped Math shadows the framework', 'using System;\n' + PROPERTIES + 'class C { void Run(dynamic @Math) { @Math.Floor(); } }', ['Floor']),
    ('local System shadows an unqualified System.Math', PROPERTIES + 'class C { void Run(dynamic System) { System.Math.Floor(); } }', ['Floor']),
    ('global qualifier bypasses a local System shadow', PROPERTIES + 'class C { void Run(dynamic System) { global::System.Math.Floor(1); } }', []),
    ('nested System receiver is not the framework', PROPERTIES + 'class C { void Run(dynamic other) { other.System.Math.Ceiling(); } }', ['Ceiling']),
    ('different Math-like type is not the framework', 'using System;\n' + PROPERTIES + 'class C { void Run(dynamic myMath) { myMath.Floor(); } }', ['Floor']),
    ('unimported alias remains ambiguous', 'using M = System.Math;\n' + PROPERTIES + 'class C { void Run() { M.Ceiling(1); } }', ['Ceiling']),
    ('comment and string invocations are not code', PROPERTIES + 'class C { void Run() { // h.Floor();\n var s = "h.Ceiling()"; } }', []),
    ('plain property reads remain legal', PROPERTIES + 'class C { void Run(H h) { double x = h.Floor; double y = h.Ceiling; } }', []),
]


def main():
    old = checks.ROOT
    try:
        with tempfile.TemporaryDirectory(prefix='r162a-math-receiver-') as temp:
            checks.ROOT = temp
            source = Path(temp) / 'OcsFFT_Solution' / 'Fixture.cs'
            source.parent.mkdir()
            for label, code, expected in CASES:
                source.write_text(code, encoding='utf-8')
                found = checks.check_properties_not_invoked()
                names = []
                for msg in found:
                    match = re.search(r"'([A-Za-z_]\w*)' is a property", msg)
                    if not match:
                        raise AssertionError(label + ': unexpected diagnostic: ' + msg)
                    names.append(match.group(1))
                if collections.Counter(names) != collections.Counter(expected):
                    raise AssertionError('{}: expected {}; got {} / {}'.format(label, expected, names, found))
            # A type declared in a different file makes even an otherwise
            # framework-looking simple receiver ambiguous. Refuse exemption.
            source.write_text('using System;\n' + PROPERTIES +
                              'class C { void Run() { Math.Floor(1); } }', encoding='utf-8')
            (source.parent / 'Other.cs').write_text('class Math {}', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or "'Floor' is a property" not in found[0]:
                raise AssertionError('cross-file Math type: expected Floor; got {}'.format(found))
    finally:
        checks.ROOT = old
    total = len(CASES) + 1
    print('R162A MATH RECEIVER GUARDS: {}/{} passed'.format(total, total))


if __name__ == '__main__':
    main()
