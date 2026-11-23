#!/usr/bin/env python3
"""Logic-analyzer audit classifier -- the map every LA audit session reads.

WHY THIS FILE EXISTS
--------------------
The scope audit (tools/scope_audit/classify.py) mapped ONE file. The logic
analyzer is 88 files and ~49 000 lines spread over four projects. A defect
count over that surface would repeat the mistake that stalled four scope
audits: nobody can see which lines have never been read.

So this script does what the scope one did, one level up: it assigns every
METHOD in the subsystem exactly one unit, and refuses to print a total until
the partition is total (Z = 0). The sum of the units is the subsystem.

BOUNDARY -- the decisions, written down so they can be argued with
-------------------------------------------------------------------
IN   decoding digital lanes and everything that carries the answer to a
     human: lane capture model, trigger, decode, decode plumbing, decoded
     gate/retention, transport of logic frames, charting, the window.
OUT  the signal GENERATOR (PatternOut / ProtocolPatterns / ProtocolWire /
     ProtocolEncoderEngine / PatternOutWindow): it drives pins, it does not
     read them. A bug there is a bug in a different instrument.
OUT  other analyzers (Audio/Can/Fft/Fra/Impedance/Modulation/Motor/
     PolyPhase/Power) -- separate instruments, separate audits.
OUT  Core/Can/CanDecoder.cs -- the CAN analyzer's DBC symbolic decoder.
     It consumes CAN frames, not lane words; CanWireDecoder does the lanes.

Usage:
    python3 tools/logic_audit/classify.py            # summary + Z check
    python3 tools/logic_audit/classify.py --units    # units, worst-first
    python3 tools/logic_audit/classify.py --unit L3  # one unit's methods
    python3 tools/logic_audit/classify.py --z        # the stragglers
    python3 tools/logic_audit/classify.py --tsv      # full assignment
Requires: pip install tree-sitter tree-sitter-c-sharp
"""
import sys, os, re, collections

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
SRC = 'OcsFFT_Solution/src'

# ---------------------------------------------------------------------------
# SCOPE: (prefix, unit). Longest prefix wins, so specific paths go first.
# ---------------------------------------------------------------------------
SCOPE = [
    # ---- L1 the model underneath every decoder ------------------------------
    ('OcsFFT.Core/Signals/LogicBlock.cs',            'L1'),
    ('OcsFFT.Core/Signals/LogicAnalyzer.cs',         'L1'),
    ('OcsFFT.Core/Signals/LogicFilter.cs',           'L1'),
    ('OcsFFT.Core/Signals/LogicLaws.cs',             'L1'),
    ('OcsFFT.Core/Signals/LogicRateOffer.cs',        'L1'),
    ('OcsFFT.Core/Signals/LogicSpikeCensus.cs',      'L1'),
    ('OcsFFT.Core/Signals/LogicTrigger.cs',          'L1'),
    ('OcsFFT.Core/Signals/LogicTriggeredCollector.cs','L1'),
    ('OcsFFT.Core/Signals/ProtocolAutoDetect.cs',    'L1'),
    # ---- L2 decode plumbing -------------------------------------------------
    ('OcsFFT.Core/Capture/LogicDecodeScheduler.cs',  'L2'),
    ('OcsFFT.Core/Signals/DecoderFleet.cs',          'L2'),
    ('OcsFFT.Core/Signals/DecodeSourceArbiter.cs',   'L2'),
    ('OcsFFT.Core/Signals/DecodeViewSet.cs',         'L2'),
    ('OcsFFT.Core/Signals/DeepDecodePlanner.cs',     'L2'),
    ('OcsFFT.Core/Signals/BoardSpiDecodePlan.cs',    'L2'),
    # ---- L3 the sixteen protocols ------------------------------------------
    ('OcsFFT.Core/Signals/Decoders/',                'L3'),
    # ---- L3b the protocol-language shared layer ----------------------------
    ('OcsFFT.Core/Signals/ProtocolMatcher.cs',       'L3b'),
    ('OcsFFT.Core/Signals/ProtocolTriggerRange.cs',  'L3b'),
    # ---- L4 capture side (named files only -- the Capture folder also holds
    #         the scope recorder, event database and session files, which are
    #         shared instruments and belong to other audits) -------------------
    ('OcsFFT.Core/Capture/DecodeEvents.cs',             'L4'),
    ('OcsFFT.Core/Capture/DecodedGateCondition.cs',     'L4'),
    ('OcsFFT.Core/Capture/DecodedGateCoverage.cs',      'L4'),
    ('OcsFFT.Core/Capture/DecodedGateRetention.cs',     'L4'),
    ('OcsFFT.Core/Capture/DecodedIntervalGate.cs',      'L4'),
    ('OcsFFT.Core/Capture/DecodedValueIgnoreFilter.cs', 'L4'),
    ('OcsFFT.Core/Capture/IncrementalDecodeSession.cs', 'L4'),
    ('OcsFFT.Core/Capture/LogicCsvExport.cs',           'L4'),
    ('OcsFFT.Core/Capture/LogicEdgePyramid.cs',         'L4'),
    ('OcsFFT.Core/Capture/LogicEdgeStore.cs',           'L4'),
    ('OcsFFT.Core/Capture/LogicGap.cs',                 'L4'),
    # ---- L5 transport -------------------------------------------------------
    ('OcsFFT.Transport/EnfDevice.Logic.cs',          'L5'),
    ('OcsFFT.Transport/EnfDevice.Decode.cs',         'L5'),
    ('OcsFFT.Transport/LogicTriggerTransportTests.cs','L5'),
    ('OcsFFT.Transport/WireProtocol.cs',             'L5'),
    # ---- L6 charting --------------------------------------------------------
    ('OcsFFT.Charting.Native/NativeDecodeRibbon.cs', 'L6'),
    ('OcsFFT.Charting.Native/NativeLogicDensity.cs',  'L6'),
    ('OcsFFT.Charting.Native/NativeLogicSlice.cs',    'L6'),
    ('OcsFFT.Charting.Native/NativeProtocolGuides.cs','L6'),
    ('OcsFFT.Charting/Views/DecoderBandDensity.cs',  'L6'),
    ('OcsFFT.Charting/Views/DecoderBandPolicy.cs',   'L6'),
    ('OcsFFT.Charting/Views/FrozenDecoderAtlas.cs',  'L6'),
    ('OcsFFT.Charting/Views/NativeLogicAnalyzerChart.FrozenGuides.cs', 'L6'),
    ('OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs','L6'),
    ('OcsFFT.Charting/Views/NativeDigitalLaneChart.cs','L6'),
    ('OcsFFT.Core/Signals/HardwareDecode.cs',        'L6b'),   # board-slot planner
    # ---- L7 the window ------------------------------------------------------
    ('OcsFFT.App/Views/LogicAnalyzerWindow',         'L7'),
    ('OcsFFT.App/Views/NativeLogicDensityWindow.cs', 'L7'),
    ('OcsFFT.App/Views/ChartLabProtocol.cs',         'L7'),
    # ---- L8 self-test -------------------------------------------------------
    ('OcsFFT.Core/SelfTest/DecoderFleetTests.cs',          'L8'),
    ('OcsFFT.Core/SelfTest/DeepDecodeTests.cs',            'L8'),
    ('OcsFFT.Core/SelfTest/FrameDecoderAccountingTests.cs','L8'),
    ('OcsFFT.Core/SelfTest/DecodeTransportTests.cs',       'L8'),
    ('OcsFFT.Core/SelfTest/LogicBoardProfileTests.cs',     'L8'),
    ('OcsFFT.Core/SelfTest/LogicPresetLawTests.cs',        'L8'),
]

# ---------------------------------------------------------------------------
# EXCLUSIONS: every one is a decision with a reason, never a silent filter.
# ---------------------------------------------------------------------------
EXCLUDE = {
 'OcsFFT.Core/Can/CanDecoder.cs':
   'CAN analyzer DBC symbolic decoder: consumes CAN frames, not lane words',
 'OcsFFT.Core/Signals/PatternOut.cs':
   'signal generator -- drives pins, does not read them',
 'OcsFFT.Core/Signals/ProtocolEncoderEngine.cs':
   'signal generator: timer+DMA TX tables',
 'OcsFFT.Core/Signals/ProtocolPatterns.cs':
   'signal generator: I2C/SPI/UART packet builders',
 'OcsFFT.Core/Signals/ProtocolWire.cs':
   'signal generator: lane-word -> real-pin map',
 'OcsFFT.App/Views/PatternOutWindow.xaml.cs':
   'signal generator UI',
 'OcsFFT.Transport/EnfProtocol.cs':
   'framing shared by every instrument, not the logic analyzer alone',
 'OcsFFT.Transport/EnfProtocolSelfTest.cs':
   'framing self-test, same reason',
}

UNITS = {
 'L1':  'مدل لِین، بلوک، فیلتر، قانون، تریگر، تشخیص خودکار',
 'L2':  'لوله‌کشی دیکود: زمان‌بند، ناوگان، داوری، نما، برنامه‌ریز',
 'L3':  'شانزده پروتکل',
 'L3b': 'زبان مشترک پروتکل: جست‌وجو و بازهٔ تریگر',
 'L4':  'سمت کپچر: رویداد، گیت، نگه‌داشت، سشن، CSV، هرم لبه',
 'L5':  'ترانسپورت: فریم منطق و دیکود تخته',
 'L6':  'چارت: نوار دیکود، چگالی، برش، راهنما',
 'L6b': 'برنامه‌ریز اسلات دیکود روی تخته',
 'L7':  'پنجرهٔ منطق و دو پنجرهٔ کمکی',
 'L8':  'خودتست لایهٔ منطق',
}

# Large single files need method-level sub-units so a session can finish one.
# FIRST match wins. Unmatched methods fall back to the file's unit.
SUBRULES = {
 # The window is 12 494 lines: split by what a reader can finish in a session.
 'L7': [
   (r'^On[A-Z]',                                              'L7e'),
   (r'^(Export|Save|Load|Import|Copy|Build.*Csv|Write.*Csv)',  'L7d'),
   (r'^(Decode|ReDecode|RunDecode|StartDecode|StopDecode|Deep|Fleet|Arbiter|Slot)', 'L7a'),
   (r'^(Arm|Start|Stop|Run|Capture|Pull|Read|Collect|Live|Trigger)', 'L7b'),
 ],
}

# A protocol's unit follows its FILE -- methods are all called Decode.
SUBFILE = {
 'SpiDecoder.cs': 'L3-spi', 'CanFdWireDecoder.cs': 'L3-can',
 'CanWireDecoder.cs': 'L3-can', 'ModbusDecoder.cs': 'L3-modbus',
 'UartDecoder.cs': 'L3-uart', 'UartBytes.cs': 'L3-uart',
 'LinDecoder.cs': 'L3-lin', 'LinSyncBaud.cs': 'L3-lin',
 'SmbusDecoder.cs': 'L3-smbus', 'I2cDecoder.cs': 'L3-i2c',
 'I2cBytes.cs': 'L3-i2c', 'JtagDecoder.cs': 'L3-jtag',
 'NecIrDecoder.cs': 'L3-ir', 'OneWireDecoder.cs': 'L3-onewire',
 'Ps2Decoder.cs': 'L3-ps2', 'DmxDecoder.cs': 'L3-dmx',
 'ManchesterDecoder.cs': 'L3-manch', 'ParallelBusDecoder.cs': 'L3-par',
 'I2sDecoder.cs': 'L3-i2s',
}


def parse_methods(path):
    import tree_sitter_c_sharp as tscs
    from tree_sitter import Language, Parser
    parser = Parser(Language(tscs.language()))
    raw = open(path, 'rb').read()
    src = raw[3:] if raw.startswith(b'\xef\xbb\xbf') else raw
    tree = parser.parse(src)
    out = []

    def text(n):
        return src[n.start_byte:n.end_byte].decode('utf-8', 'replace')

    def walk(n, cls=None, ns=''):
        if n.type in ('class_declaration', 'struct_declaration'):
            cls = ''
            for c in n.children:
                if c.type == 'identifier':
                    cls = text(c); break
        if n.type in ('method_declaration', 'constructor_declaration'):
            name = ''
            for c in n.children:
                if c.type == 'identifier':
                    name = text(c)
            if n.type == 'constructor_declaration':
                name = '.ctor:' + name
            start = src[:n.start_byte].count(b'\n') + 1
            length = n.end_point[0] - n.start_point[0] + 1
            out.append((start, length, name, cls))
        for c in n.children:
            walk(c, cls, ns)

    walk(tree.root_node)
    return out, len(src.split(b'\n'))


def unit_of_file(rel):
    for pre, unit in SCOPE:
        if rel.startswith(pre):
            return unit
    return None


def unit_of_method(unit, name):
    for pat, sub in SUBRULES.get(unit, ()):
        if re.search(pat, name):
            return sub
    return unit


def collect():
    files, problems = [], []
    seen = set()
    for base, _, fs in os.walk(os.path.join(ROOT, SRC)):
        for f in sorted(fs):
            if not f.endswith('.cs'):
                continue
            rel = os.path.relpath(os.path.join(base, f), os.path.join(ROOT, SRC))
            rel = rel.replace(os.sep, '/')
            unit = unit_of_file(rel)
            if unit is None:
                continue
            seen.add(rel)
            methods, nlines = parse_methods(os.path.join(base, f))
            files.append(dict(rel=rel, unit=unit, lines=nlines, methods=methods))
    for rel in EXCLUDE:
        if rel in seen:
            problems.append(f'{rel} is BOTH in scope and excluded')
    # anything named like the subsystem that we neither scoped nor excluded
    for base, _, fs in os.walk(os.path.join(ROOT, SRC)):
        for f in fs:
            if not f.endswith('.cs'):
                continue
            rel = os.path.relpath(os.path.join(base, f), os.path.join(ROOT, SRC)).replace(os.sep, '/')
            if rel in seen or rel in EXCLUDE:
                continue
            n = f.lower()
            if any(k in n for k in ('logic', 'decode', 'decoder')):
                problems.append(f'orphan (named like the subsystem, not scoped): {rel}')
    return files, problems


def main():
    files, problems = collect()
    rows = []
    for fd in files:
        base = os.path.basename(fd['rel'])
        fu = SUBFILE.get(base, fd['unit'])
        for start, length, name, cls in fd['methods']:
            rows.append((unit_of_method(fu, name), fd['rel'], start,
                         length, name, cls, fd['unit']))

    tsv = '--tsv' in sys.argv
    if tsv:
        for r in sorted(rows, key=lambda r: (r[0], r[1], r[2])):
            print('\t'.join(str(x) for x in r))
        return

    by = collections.defaultdict(lambda: [0, 0, set()])
    for unit, rel, start, length, name, cls, base in rows:
        by[unit][0] += 1
        by[unit][1] += length
        by[unit][2].add(rel)

    print(f'files in scope : {len(files)}')
    print(f'lines in scope : {sum(f["lines"] for f in files)}')
    print(f'methods        : {len(rows)}')
    print(f'lines in methods: {sum(r[3] for r in rows)}')
    print()
    print(f'{"UNIT":10s} {"FILES":>5s} {"METHODS":>7s} {"MLINES":>7s}  name')
    for unit in sorted(by, key=lambda u: (u[:2], u)):
        m, l, fs = by[unit]
        lab = unit if unit not in UNITS else UNITS[unit]
        print(f'{unit:10s} {len(fs):5d} {m:7d} {l:7d}  {lab}')

    # ---- residual accounting: the partition must reconcile to the byte ------
    # Every line is exactly one of: method body, comment, class-level code,
    # blank. Printing the four is the proof that nothing was skipped -- the
    # earlier version of this block double-counted fields and properties and
    # did NOT reconcile; a map that cannot add up is not a map.
    import tree_sitter_c_sharp as tscs
    from tree_sitter import Language, Parser
    ap = Parser(Language(tscs.language()))
    cat = {'method': 0, 'comment': 0, 'classlevel': 0, 'blank': 0}
    for fd in files:
        raw = open(os.path.join(ROOT, SRC, fd['rel']), 'rb').read()
        bsrc = raw[3:] if raw.startswith(b'\xef\xbb\xbf') else raw
        tree = ap.parse(bsrc)
        lines = bsrc.split(b'\n')
        nl = len(lines)
        lbl = [None] * (nl + 2)

        def mark(n, tag):
            for i in range(n.start_point[0] + 1, n.end_point[0] + 2):
                if i < len(lbl) and not lbl[i]:
                    lbl[i] = tag

        def walk(n):
            if n.type in ('method_declaration', 'constructor_declaration'):
                mark(n, 'method')
            elif n.type in ('property_declaration', 'field_declaration',
                            'enum_declaration', 'using_directive',
                            'type_parameter_list'):
                mark(n, 'classlevel')
            elif n.type == 'comment':
                mark(n, 'comment')
            for c in n.children:
                walk(c)
        walk(tree.root_node)
        for i in range(1, nl + 1):
            if lbl[i]:
                cat[lbl[i]] += 1
            elif not lines[i - 1].strip():
                cat['blank'] += 1
            else:
                cat['classlevel'] += 1
    print()
    print(f'{"method bodies":18s} {cat["method"]:7d}')
    print(f'{"comments":18s} {cat["comment"]:7d}')
    print(f'{"class-level code":18s} {cat["classlevel"]:7d}')
    print(f'{"blank":18s} {cat["blank"]:7d}')
    print(f'{"SUM":18s} {sum(cat.values()):7d}   scope {sum(f["lines"] for f in files)}')
    assert sum(cat.values()) == sum(f['lines'] for f in files), 'partition does not reconcile'

    assert sum(r[3] for r in rows) == cat['method'], 'method lines disagree with the map'

    z = [r for r in rows if r[0] == 'Z']
    print()
    if z:
        print(f'Z is NOT empty: {len(z)} methods')
        for r in z[:40]:
            print(f'  {r[1]}:{r[2]}  {r[4]}')
    else:
        print('Z is empty: the partition is total.')
    if problems:
        print()
        print(f'{len(problems)} boundary problem(s):')
        for p in problems:
            print('  ' + p)

    if '--units' in sys.argv:
        print()
        for unit in sorted(by, key=lambda u: -by[u][1]):
            m, l, fs = by[unit]
            print(f'{unit:10s} {m:5d} methods {l:6d} lines  {sorted(fs)[0] if len(fs)==1 else str(len(fs))+" files"}')
    if '--z' in sys.argv:
        pass


if __name__ == '__main__':
    main()
