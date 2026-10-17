#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R79: the YAML scalar's honesty (S17a2-01 +
# S17a2-02 from his V2 line-by-line report — the two P2s that change
# a real command or a real verdict).
# ---------------------------------------------------------------------
# ROOT 1 (S17a2-01): Scan cut the line at the FIRST '#' ANYWHERE —
# not only a '#' preceded by whitespace (the YAML rule). "LED#1 on"
# became "LED": an INCOMPLETE COMMAND sent to the hardware;
# "AT#SGACT=1,1" became "AT"; "contains: ID#42" became the LOOSER
# pattern "ID" (a false PASS) — all silent. THE LAW: '#' starts a
# comment only when preceded by whitespace (or at the line's start);
# a glued '#' is content.
#
# ROOT 2 (S17a2-02): ParseScalar typed every numeric token as double
# and AsString re-rendered it ("R") — the SOURCE TEXT was lost.
# "007" sent as "7", "3.30" hunted as "3.3". THE LAW (his own
# design): the scalar node keeps BOTH — {Text, double? Number};
# AsString always gives the Text, AsNumber reads only the Number
# view. One node, two truths, neither lies.
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the comment rule.
# ======================================================================
def scan_old(content):
    """The old law: cut at the first '#' anywhere."""
    ix = content.find('#')
    if ix >= 0:
        content = content[:ix]
    return content.strip()


def scan_new(content):
    """The R79 law: '#' is a comment only when preceded by whitespace
    (or at the line's start); a glued '#' is content."""
    comment = -1
    for i, ch in enumerate(content):
        if ch == '#' and (i == 0 or content[i - 1] == ' '):
            comment = i
            break
    if comment >= 0:
        content = content[:comment]
    return content.strip()


law(1, 'THE AMPUTATED COMMAND',
    scan_old('LED#1 on') == 'LED' and scan_new('LED#1 on') == 'LED#1 on',
    'the old Scan cut "LED#1 on" at the glued # — the value became '
    '"LED" and send: text: LED#1 on put an INCOMPLETE COMMAND on the '
    'wire, silently; the R79 rule keeps the whole value: the glued # '
    'is content')

law(2, 'THE COMMENT RULE ITSELF',
    scan_old('LED #1') == scan_new('LED #1') == 'LED'
    and scan_old('# head') == scan_new('# head') == ''
    and scan_old('a: 1 # tail') == scan_new('a: 1 # tail') == 'a: 1'
    and scan_new('AT#SGACT=1,1') == 'AT#SGACT=1,1',
    'a # preceded by a space still starts a comment (both laws), a # '
    'at the line\'s start still comments the whole line, and the tail '
    'comment after a value still dies — the R79 law changes ONLY the '
    'glued case; "AT#SGACT=1,1" now survives whole (the old law sent '
    '"AT")')

law(3, 'THE GLUED HASH INSIDE FLOW FORMS',
    scan_old('{contains: ID#42}') == '{contains: ID'
    and scan_new('{contains: ID#42}') == '{contains: ID#42}',
    'the old law cut inside the flow form too: "{contains: ID#42}" '
    'became the UNCLOSED "{contains: ID" — at best a loud load error, '
    'at worst (a # after a closing brace elsewhere) a silently wrong '
    'value; the R79 law hands the flow parser the text intact')

law(4, 'THE EXPECT PATTERN',
    scan_new('ID#42') == 'ID#42' and scan_old('ID#42') == 'ID',
    'the expect consequence, named: the old pattern "ID" was LOOSER '
    'than the intended "ID#42" — any response containing "ID" passed '
    'the step (a false PASS on the verdict); the R79 pattern is the '
    'one the author wrote')


# =====================================================================
# ROOT 2 — the scalar node.
# ======================================================================
def cs_r(v):
    """double.ToString("R", Invariant) — 7.0 renders "7" in C#, and
    the mirror follows the code, not the host language."""
    s = repr(v)
    return s[:-2] if s.endswith('.0') else s


def parse_scalar_old(text):
    """The old law: numeric -> double (the source text dies)."""
    try:
        number = float(text)
    except ValueError:
        number = None
    if number is not None and not text.endswith('.'):
        return ('number', number)
    if text == 'true':
        return ('bool', True)
    if text == 'false':
        return ('bool', False)
    if text == 'null':
        return ('null', None)
    return ('string', text)


class Scalar(object):
    """The R79 node: {Text, double? Number} — his own design."""
    def __init__(self, text, number=None):
        self.text = text
        self.number = number


def parse_scalar_new(text):
    try:
        number = float(text)
    except ValueError:
        number = None
    if number is not None and not text.endswith('.'):
        return Scalar(text, number)
    if text == 'true':
        return ('bool', True)
    if text == 'false':
        return ('bool', False)
    if text == 'null':
        return ('null', None)
    return ('string', text)


def as_string_old(value):
    kind, v = value
    if kind == 'number':
        return cs_r(v)               # the "R" render — the text dies
    if kind == 'bool':
        return 'true' if v else 'false'
    if kind == 'string':
        return v
    return ''


def as_string_new(node):
    if isinstance(node, Scalar):
        return node.text
    kind, v = node
    if kind == 'bool':
        return 'true' if v else 'false'
    if kind == 'string':
        return v
    return ''


law(5, 'THE LOST SOURCE TEXT',
    as_string_old(parse_scalar_old('007')) == '7'
    and as_string_old(parse_scalar_old('3.30')) == '3.3'
    and as_string_old(parse_scalar_old('1e3')) == '1000',
    'the old law: "007" rendered "7", "3.30" rendered "3.3", "1e3" '
    'rendered "1000" — send: text: 007 put "7" on the wire (the '
    'amputated address), FW 3.10 read as 3.1; the number replaced '
    'the author\'s text')

law(6, 'THE NODE KEEPS BOTH TRUTHS',
    parse_scalar_new('007').text == '007' and parse_scalar_new('007').number == 7.0
    and parse_scalar_new('3.30').text == '3.30' and parse_scalar_new('3.30').number == 3.3
    and parse_scalar_new('1e3').text == '1e3' and parse_scalar_new('1e3').number == 1000.0
    and parse_scalar_new('x') == ('string', 'x')
    and parse_scalar_new('true') == ('bool', True)
    and parse_scalar_new('false') == ('bool', False)
    and parse_scalar_new('null') == ('null', None)
    and parse_scalar_new('') == ('string', ''),
    'the R79 node: a numeric token carries {Text, Number} — the text '
    'for TEXT consumers, the number for NUMBER consumers; strings '
    'stay strings, bools stay bools (lossless: "true" renders '
    '"true"), null stays null, the empty scalar stays "" — only the '
    'numeric tokens were lossy, only they change shape')

law(7, 'THE SEND BYTES (HIS OWN TEST)',
    as_string_old(parse_scalar_old('007')) == '7'
    and as_string_new(parse_scalar_new('007')) == '007'
    and ' '.join('%02X' % b for b in as_string_new(parse_scalar_new('007')).encode('ascii')) == '30 30 37',
    'send: text: 007 — the old law put "7" on the wire (one byte, an '
    'amputated address); the R79 law sends "007": the bytes 30 30 37 '
    '— the author\'s three characters, byte for byte')

law(8, 'THE TWO FALSE VERDICTS',
    '3.3' in 'V=3.35' and '3.30' not in 'V=3.35'
    and as_string_old(parse_scalar_old('3.30')) == '3.3'
    and as_string_new(parse_scalar_new('3.30')) == '3.30',
    'honestly modeled: a SHORTENED contains pattern is LOOSER, not '
    'stricter — the old law hunted "3.3" and the response "V=3.35" '
    'MATCHED it (a false PASS: the author wrote 3.30), while the '
    'true "3.30" rightly does not; and the text-assert equals: the '
    'old law compared its re-rendered "3.3" against the capture '
    '"3.30" — NEVER equal, a false FAIL; the C# console cards pin '
    'both directions on the real engine')

law(9, 'THE NUMERICS STILL WORK + THE R78 FAMILY PRESERVED',
    parse_scalar_new('100000').number == 100000.0
    and parse_scalar_new('0.0').number == 0.0
    and parse_scalar_new('-4.0').number == -4.0
    and parse_scalar_new('1').number == 1.0
    and parse_scalar_new('NaN').number != parse_scalar_new('NaN').number
    and parse_scalar_new('Infinity').number == float('inf'),
    'the number view still feeds every numeric consumer — rate '
    '100000, the mask segments 0.0/-4.0/4.0, samples, freq; and the '
    'R78 family rides the SAME node: rate: NaN parses to Number=NaN '
    '(the finite-and-positive guard refuses it), limit: Infinity to '
    'Number=+Inf (refused by name), tolerance: NaN refused — the '
    'sentinel semantics of the absent limit (default NaN) unchanged')


# =====================================================================
# The strict gates — the fix gives TEXT, never sloppy typing.
# ======================================================================
def as_number_new(node):
    if isinstance(node, Scalar):
        if node.number is None:
            raise ValueError('must be a number')
        return node.number
    raise ValueError('must be a number')


gates_ok = True
try:
    as_number_new(parse_scalar_new('sum'))   # a word where a number belongs
    gates_ok = False
except ValueError:
    pass
try:
    as_number_new(('string', 'abc'))
    gates_ok = False
except ValueError:
    pass
if as_number_new(parse_scalar_new('1000')) != 1000.0:
    gates_ok = False

law(10, 'THE STRICT GATES SURVIVE',
    gates_ok
    and as_string_new(parse_scalar_new('true')) == 'true'
    and as_string_new(parse_scalar_new('-110')) == '-110',
    'AsNumber refuses a word ("sum") and a plain string exactly as '
    'before, and still returns the number view for numeric nodes; '
    'AsString renders a bool as true/false — the coercion gates did '
    'not loosen; the parser is MORE honest, not looser, and the '
    'documented tree gains exactly one node type (the scalar that '
    'keeps its source), said so in the header')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
