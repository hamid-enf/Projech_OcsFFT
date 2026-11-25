#!/usr/bin/env python3
"""Selected MSO alignment fast-path structural pins, not timing or WPF proof."""
import hashlib
import importlib.util
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('mso_extract', ROOT / 'tools/CaptureGapProbe/check_scope_stub.py')
extractor = importlib.util.module_from_spec(spec)
spec.loader.exec_module(extractor)
extract = extractor.extract_method


def code(text):
    # The production methods below have no comment delimiters in literals.
    # Strip comments so commenting out a pin cannot satisfy the code check.
    return re.sub(r'/\*.*?\*/|//[^\n]*', '', text, flags=re.S)


def read_sources():
    paths = {
        'mixed': 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MixedCapture.cs',
        'live': 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoLiveAlignmentGuard.cs',
        'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MsoTimebaseIntegrityTests.cs',
        'time_runner': 'tools/MsoTimebaseIntegrityProbe/Program.cs',
        'runner': 'tools/MsoAlignmentPerfProbe/Program.cs',
        'project': 'tools/MsoAlignmentPerfProbe/MsoAlignmentPerfProbe.csproj',
        'legacy': 'tools/MsoAlignmentPerfProbe/LegacyAlignment.generated.cs',
        'legacy_live': 'tools/MsoAlignmentPerfProbe/LegacyLiveGuard.generated.cs',
        'oracle': 'tools/MsoAlignmentPerfProbe/check_oracle.py',
        'oracle_runner': 'tools/MsoAlignmentPerfProbe/AlignmentOracle.template',
    }
    return {key: (ROOT / path).read_text(encoding='utf-8-sig') for key, path in paths.items()}


def ordered(text, *tokens):
    pos = 0
    for token in tokens:
        found = text.find(token, pos)
        if found < 0: return False
        pos = found + len(token)
    return True


def check(s):
    problems = []
    def need(test, why):
        if not test: problems.append(why)
    try:
        mixed = s['mixed']
        align = code(extract(mixed, 'public static MixedCapture AlignStreams('))
        native = code(extract(mixed, 'private static void ProjectAnalogOnNativeGrid('))
        interpolate = code(extract(mixed, 'private static double InterpolateAnalog('))
        many = code(extract(mixed, 'private static void ProjectSlowAnalogMany('))
        live = code(extract(s['live'], 'public static bool TryAlign('))
        need(ordered(align, 'int cap = Math.Min(maxSamples, fastLength);',
                     'slowGrid.AvailableTicks(slowLength, cap)', 'EnsureFiniteTimeSpan(commonFs, n);',
                     'var alignedAnalog = new double[aCount][];', 'var alignedWords = new uint[n];',
                     'if (equalGrids)', 'Array.Copy(digitalWords, alignedWords, n);',
                     'ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);',
                     'else if (analogIsFast)', 'cursor.Next(false, out dIdx, out unused);',
                     'if (dIdx >= digitalWords.Length) dIdx = digitalWords.Length - 1;',
                     'alignedWords[i] = digitalWords[dIdx];',
                     'ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);',
                     'else', 'if (aCount > 4)', 'ProjectSlowAnalogMany(',
                     'cursor.Next(true, out aIdx, out frac);', 'alignedWords[i] = digitalWords[i];'),
             'mixed paths must preserve bounded grids, native projection and exact slow cursor')
        need('bool equalGrids = analogSampleRateHz == digitalSampleRateHz;' in align,
             'only bit-identical rates may take the equal-clock path')
        need('if (aIdx >= aMinLen - 1) { aIdx = aMinLen - 1; frac = 0.0; }' in align
             and 'int aNext = aIdx + 1 < aMinLen ? aIdx + 1 : aIdx;' in align,
             'interpolation must hold the final available analog sample')
        for c in range(4):
            need('o{0}[i] = InterpolateAnalog(a{0}[aIdx], a{0}[aNext], frac);'.format(c) in align,
                 'unrolled analog channel %d must be mapped' % c)
        need('input[i + 1 < minimumLength ? i + 1 : i]' in native
             and 'output[i] = InterpolateAnalog(v0, v1, 0.0);' in native
             and 'Array.Copy(' not in native, 'native projection must preserve zero-fraction arithmetic')
        need(ordered(interpolate, 'double delta = v1 - v0;', 'double.IsInfinity(delta)',
                     'v0 * (1.0 - frac) + v1 * frac', 'v0 + delta * frac'),
             'interpolation must retain its overflow-safe convex form')
        need(ordered(many, 'cursor.Next(true, out index, out fraction);',
                     'if (index >= minimumLength - 1)', 'for (int c = 0; c < destination.Length; c++)',
                     'destination[c][i] = InterpolateAnalog(', 'alignedWords[i] = words[i];'),
             'future channel-count fallback must map every channel')
        need(ordered(live, 'MsoTapSnapshotGuard.TrySelect(', 'if (!IsFinite(value))',
                     'MixedCapture.AlignStreams(', 'TryValidateAligned(aligned, out reason)'),
             'live validation must still precede and follow alignment')
        need(all(pin in s['tests'] for pin in (
             'faster digital interpolation preserves', 'native-grid interpolation preserves signed-zero arithmetic',
             'faster digital uses finite convex interpolation on overflowing difference',
             'equal-grid full digital words are copied into owned output',
             'channels <= 4; channels++', 'NativeGridSignedZero(true); NativeGridSignedZero(false);')),
             'self-test must cover four channels, signed zero, overflow and ownership')
        need('msoChecks < 62' in s['time_runner'], 'CAP-M4 runner minimum must include eight fast-path checks')
        runner = s['runner']
        for token in ('End(1200);', 'End(400);', 'End(600);', 'End(800);', 'End(19);',
                      'LegacyAlignment.AlignStreams', 'LegacyLiveAlignmentGuard.TryAlign',
                      'MsoLiveAlignmentGuard.TryAlign', 'Bits(old.Analog[c][i])', 'Bits(actual.Analog[c][i])',
                      'for (int i = 0; i < old.SampleCount; i++)',
                      'Unchanged(rows, saved, words, savedWords)', 'Owned(actual, rows, words)',
                      'Parallel.For(0, 64', 'MSO-P1..P8 PASS'):
            need(token in runner, 'focused runner lost ' + token)
        comparison = code(extract(runner, 'private static void Compare('))
        need('Run(LegacyAlignment.AlignStreams, a, af, d, df, lanes, limit)' in comparison
             and 'Run(MixedCapture.AlignStreams, a, af, d, df, lanes, limit)' in comparison,
             'paired checks must call independent historical and current implementations')
        hashes = {
            'legacy': '43d099e59f3cc99a7f7299cb6d0f05ef292ee783dc6211bcff4da0ca7b13eb6b',
            'legacy_live': 'ce0db3d9510cc846e8b37dfffd7653dd8323a9a08ecae3ca1452a2f083231da4',
        }
        for name, expected in hashes.items():
            need(hashlib.sha256(s[name].encode('utf-8')).hexdigest() == expected,
                 'frozen historical fixture changed: ' + name)
        root = ET.fromstring(s['project'])
        need(any(x.attrib.get('Include') == '../../OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj'
                 for x in root.iter('ProjectReference')),
             'focused probe must reference current Core')
        need(any(x.tag == 'TargetFramework' and x.text == 'net472' for x in root.iter()),
             'focused Windows probe target must stay net472')
        need(all(pin in s['oracle'] for pin in ('from fractions import Fraction', 'value.as_integer_ratio()',
             'slow_length * q.denominator // q.numerator', 'tick * q.numerator // q.denominator',
             'actual_word != expected_word', 'math.isclose(', 'default=10000')),
             'independent oracle must use exact clock ratios and check words plus analog')
        need('MixedCapture.AlignStreams(new[] { a }, af, d, df, 16, limit, out note)' in s['oracle_runner'],
             'independent oracle runner must exercise current Core')
    except (KeyError, ValueError, ET.ParseError) as ex:
        problems.append('alignment structural check failed: %r' % ex)
    return problems


def main():
    try: errors = check(read_sources())
    except Exception as ex:
        print('MSO ALIGNMENT CONTRACT ERROR:', repr(ex), file=sys.stderr); return 1
    if errors:
        for error in errors: print('MSO ALIGNMENT CONTRACT FAIL:', error, file=sys.stderr)
        return 1
    print('MSO ALIGNMENT CONTRACT PASS (static only)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
