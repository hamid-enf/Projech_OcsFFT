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
    ('interpolated expression invocation', PROPERTIES + 'class C { void Run(H h) { var s = $"{h.TraceDb()}"; } }', ['TraceDb']),
    ('interpolated literal text is not code', PROPERTIES + 'class C { void Run(H h) { var s = $"literal h.TraceDb()"; } }', []),
    ('interpolated escaped braces are literal', PROPERTIES + 'class C { void Run(H h) { var s = $"{{ h.TraceDb() }}"; } }', []),
    ('multiple interpolation holes', PROPERTIES + 'class C { void Run(H h) { var s = $"{h.Floor()} / {h.Ceiling()}"; } }', ['Floor', 'Ceiling']),
    ('verbatim dollar-at interpolation', PROPERTIES + 'class C { void Run(H h) { var s = $@"{h.TraceDb()}"; } }', ['TraceDb']),
    ('verbatim at-dollar interpolation', PROPERTIES + 'class C { void Run(H h) { var s = @$"{h.TraceDb()}"; } }', ['TraceDb']),
    ('nested ordinary literal and executable call', PROPERTIES + 'class C { void Run(H h) { var s = $"{Call(\"h.TraceDb()\", h.Floor())}"; } }', ['Floor']),
    ('nested interpolation expression', PROPERTIES + 'class C { void Run(H h) { var s = $"{Call($\"{h.TraceDb()}\")}"; } }', ['TraceDb']),
    ('ternary branches inside interpolation', PROPERTIES + 'class C { void Run(H h, bool flag) { var s = $"{flag ? h.Floor() : h.Ceiling()}"; } }', ['Floor', 'Ceiling']),
    ('format section is not expression code', PROPERTIES + 'class C { void Run(H h) { var s = $"{1:h.TraceDb()}"; } }', []),
    ('alignment and format after invocation', PROPERTIES + 'class C { void Run(H h) { var s = $"{h.Floor(),10:h.TraceDb()}"; } }', ['Floor']),
    ('framework receiver in interpolation stays exempt', 'using System;\n' + PROPERTIES + 'class C { void Run() { var s = $"{Math.Floor(1.1)}"; } }', []),
    ('string method declaration cannot spoof exemption', PROPERTIES + 'class C { void Run(H h) { var s = "public void TraceDb()"; h.TraceDb(); } }', ['TraceDb']),
    ('comment method declaration cannot spoof exemption', PROPERTIES + 'class C { void Run(H h) { /* public void TraceDb() */ h.TraceDb(); } }', ['TraceDb']),
    ('null conditional is code, not ternary', PROPERTIES + 'class C { void Run(H h) { var s = $"{h?.Floor()}"; } }', ['Floor']),
    ('null coalescing stays executable', PROPERTIES + 'class C { void Run(H h, H other) { var s = $"{(h ?? other).TraceDb()}"; } }', ['TraceDb']),
    ('global qualifier in interpolation', PROPERTIES + 'class C { void Run() { var s = $"{global::System.Math.Floor(1)}"; } }', []),
    ('nested collection expression', PROPERTIES + 'class C { void Run(H h) { var s = $"{new[] { h.TraceDb() }.Length}"; } }', ['TraceDb']),
    ('verbatim escaped quotes stay literal', PROPERTIES + 'class C { void Run(H h) { var s = $@"literal ""h.TraceDb()"" {h.Floor()}"; } }', ['Floor']),
    ('string containing brace in hole stays literal', PROPERTIES + 'class C { void Run(H h) { var s = $"{Call(\"} h.Floor()\", h.TraceDb())}"; } }', ['TraceDb']),
    ('expression plus literal format', PROPERTIES + 'class C { void Run(H h) { var s = $"{h.Floor():h.TraceDb()}"; } }', ['Floor']),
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
            # A field in another part of the same type can shadow System.Math.
            source.write_text('using System;\n' + PROPERTIES +
                              'namespace A { partial class C { void Run() { Math.Floor(); } } }', encoding='utf-8')
            other = source.parent / 'Other.cs'
            other.write_text('namespace A { partial class C { dynamic Math; } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or "'Floor' is a property" not in found[0]:
                raise AssertionError('cross-file partial Math member: expected Floor; got {}'.format(found))
            # A same-named partial in a different namespace does not shadow this owner.
            other.write_text('namespace B { partial class C { dynamic Math; } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if found:
                raise AssertionError('different namespace Math member: expected none; got {}'.format(found))
            # Explicit global::System.Math remains unambiguous despite a partial member.
            source.write_text('using System;\n' + PROPERTIES +
                              'namespace A { partial class C { void Run() { global::System.Math.Floor(1); } } }', encoding='utf-8')
            other.write_text('namespace A { partial class C { dynamic Math; } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if found:
                raise AssertionError('explicit global receiver despite partial shadow: expected none; got {}'.format(found))
            source.write_text('using System;\n' + PROPERTIES +
                              'namespace A.B { partial class C { void Run() { Math.Floor(); } } }', encoding='utf-8')
            other.write_text('namespace A { namespace B { partial class C { dynamic Math; } } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or "'Floor' is a property" not in found[0]:
                raise AssertionError('equivalent dotted/nested namespaces: expected Floor; got {}'.format(found))
            source.write_text(PROPERTIES +
                              'namespace A { partial class C { void Run() { System.Math.Floor(); } } }', encoding='utf-8')
            other.write_text('namespace A { partial class C { dynamic System; } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or "'Floor' is a property" not in found[0]:
                raise AssertionError('cross-file partial System member: expected Floor; got {}'.format(found))
            source.write_text('using System;\n' + PROPERTIES +
                              'namespace A { partial class Outer { partial class Inner { void Run() { Math.Floor(); } } } }', encoding='utf-8')
            other.write_text('namespace A { partial class Outer { partial class Inner { dynamic Math; } } }', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or "'Floor' is a property" not in found[0]:
                raise AssertionError('nested partial owner: expected Floor; got {}'.format(found))
            source.write_text(PROPERTIES + 'class C { void Run() { global::System.Math.Ceiling(1); } }', encoding='utf-8')
            other.write_text('class Math {}', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if found:
                raise AssertionError('global receiver despite project Math type: expected none; got {}'.format(found))
            other.write_text('', encoding='utf-8')
            source.write_text(PROPERTIES + 'class C {\n void Run(H h) {\n var x = $@"hello\n {h.TraceDb()}";\n }\n}', encoding='utf-8')
            found = checks.check_properties_not_invoked()
            if len(found) != 1 or ':5:' not in found[0] or "'TraceDb' is a property" not in found[0]:
                raise AssertionError('multiline interpolation line position: expected line 5; got {}'.format(found))
    finally:
        checks.ROOT = old
    total = len(CASES) + 9
    print('R162A MATH RECEIVER GUARDS: {}/{} passed'.format(total, total))


if __name__ == '__main__':
    main()
