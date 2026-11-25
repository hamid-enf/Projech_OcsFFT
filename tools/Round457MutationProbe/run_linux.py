#!/usr/bin/env python3
"""Isolated targeted mutants for R449-R457; no compiler error counts as caught.

Each mutant must compile and fail its named synthetic behavioral assertion.
Neither the source checkout nor the Windows/board environment is modified.
"""
import argparse
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
# name, relative source, before, after, test runner, named failing assertion, source override flag
CASES = [
    ('SPI hide non-byte width', CORE / 'Signals/Decoders/SpiDecoder.cs',
     'string widthTag = wordBits == 8 ? "" : " " + NonByteWordPrefix',
     'string widthTag = wordBits >= 1 ? "" : " " + NonByteWordPrefix',
     'SpiByteEligibilityProbe', 'all 1..32-bit SPI words', None),
    ('SPI non-byte searchable', CORE / 'Capture/ProtocolMatcher.cs',
     '|| label.IndexOf(Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder.NonByteWordPrefix,\n                    StringComparison.Ordinal) >= 0',
     '|| false', 'SpiByteEligibilityProbe', '7-bit 0x55,0x33 cannot satisfy', None),
    ('SPI lose CS identity', CORE / 'Signals/Decoders/SpiDecoder.cs',
     'lane, null, transactionStart));', 'lane, null, null));',
     'SpiByteEligibilityProbe', 'byte matcher must not join adjacent', None),
    ('SPI matcher ignores CS identity', CORE / 'Capture/ProtocolMatcher.cs',
     'Stream = stream; Group = group;', 'Stream = stream; Group = "collapsed";',
     'SpiByteEligibilityProbe', 'byte matcher must not join adjacent', None),
    # R539: R533 replaced the boolean FrameGroup with a string identity
    # (observed CS assertion + owning instance) and added the invalid-frame
    # guard, so the R457-era `FrameGroup = ...HasValue` anchor no longer
    # existed and the R535 battery died here without reaching a mutant. This
    # mutation keeps the same meaning — no CS identity at all — on the current
    # shape. It must compile and trip the named SPI joining assertion.
    ('SPI event adapter loses CS identity', CORE / 'Capture/DecodeEvents.cs',
     'FrameGroup = frameStart.HasValue && !invalidFrame\n'
     '                        ? frameOwner.Length.ToString(CultureInfo.InvariantCulture) + ":" + frameOwner\n'
     '                            + "@" + frameStart.Value.ToString("R", CultureInfo.InvariantCulture)\n'
     '                        : null',
     'FrameGroup = null',
     'SpiByteEligibilityProbe', 'byte matcher must not join adjacent', None),
    ('SPI file loses frame identity', CORE / 'Capture/CaptureFile.Unified.cs',
     'record["frame_group"] = entry.FrameGroup;', 'record["frame_group"] = "";',
     'SpiByteEligibilityProbe', 'frame identity survives actual unified save/load', None),
    ('SPI scope collapses independent decoder results', CORE / 'Capture/DecodeEvents.cs',
     'string frameOwner = frameScope ?? source;', 'string frameOwner = source;',
     'SpiByteEligibilityProbe', 'separate timeline decoder instances never join', None),
    ('timeline scopes every decoder to the same instance', APP / 'LogicAnalyzerWindow.xaml.cs',
     '"timeline:" + i.ToString(CultureInfo.InvariantCulture)', '"timeline:0"',
     'SpiByteEligibilityProbe', 'separate timeline decoder instances never join', '--app-source'),
    ('timeline bypasses scoped event adapter', APP / 'LogicAnalyzerWindow.xaml.cs',
     'AddTimelineDecoderEvents(_eventCapture, results);',
     'foreach (KeyValuePair<string, DecoderResult> e in results) if (e.Value != null && e.Value.Error == null) DecodeEvents.AddTo(_eventCapture, e.Key, e.Value);',
     'SpiByteEligibilityProbe', 'separate timeline decoder instances never join', '--app-source'),
    ('live offset leaves CS time behind', APP / 'LogicAnalyzerWindow.xaml.cs',
     '? (double?)(row.TransactionStartSeconds.Value + offsetSeconds) : null));',
     '? row.TransactionStartSeconds : null));',
     'SpiByteEligibilityProbe', 'actual live offset preserves and shifts', '--app-source'),
    ('batch loses stable equal-time order', CORE / 'Capture/DecodeEvents.cs',
     'capture.Events[oldIndex].TimeSeconds <= sorted[newIndex].TimeSeconds',
     'capture.Events[oldIndex].TimeSeconds < sorted[newIndex].TimeSeconds',
     'DecodeEventBatchProbe', '4000 duplex events exactly equal', None),
    ('batch drops merged tail', CORE / 'Capture/DecodeEvents.cs',
     'while (newIndex < sorted.Count) merged.Add(sorted[newIndex++]);',
     'newIndex = sorted.Count;', 'DecodeEventBatchProbe', 'overlapping merge retains trailing incoming events', None),
    ('batch drops existing tail', CORE / 'Capture/DecodeEvents.cs',
     'while (oldIndex < capture.Events.Count) merged.Add(capture.Events[oldIndex++]);',
     'oldIndex = capture.Events.Count;', 'DecodeEventBatchProbe', '4000 duplex events exactly equal', None),
    ('batch drops append tail', CORE / 'Capture/DecodeEvents.cs',
     'capture.Events.AddRange(sorted);', 'capture.Events.AddRange(sorted.GetRange(0, sorted.Count - 1));',
     'DecodeEventBatchProbe', 'an empty capture retains the entire incoming tail', None),
    ('batch appends before the older events', CORE / 'Capture/DecodeEvents.cs',
     'capture.Events[capture.Events.Count - 1].TimeSeconds <= sorted[0].TimeSeconds',
     'capture.Events[capture.Events.Count - 1].TimeSeconds >= sorted[0].TimeSeconds',
     'DecodeEventBatchProbe', '4000 duplex events exactly equal', None),
    ('batch mistakes disordered input for ordered', CORE / 'Capture/DecodeEvents.cs',
     'if (entry.TimeSeconds < incomingLast) incomingOrdered = false;',
     'if (entry.TimeSeconds < incomingLast) incomingOrdered = true;',
     'DecodeEventBatchProbe', '4000 duplex events exactly equal', None),
    ('Rainflow underflowing extremum predicate', CORE / 'Signals/RainflowAnalysis.cs',
     'return (b > a && b > c) || (b < a && b < c);',
     'return (b - a) * (c - b) < 0;',
     'RainflowIntegrityProbe', 'tiny finite extrema survive underflow', None),
    ('Rainflow no scan budget', APP / 'MeasurementSuiteWindow.xaml.cs',
     'if (len > MaxRainflowScanSamples)', 'if (len < 0)',
     'RainflowIntegrityProbe', 'a gate beyond the scan budget is explicitly refused', '--source'),
    ('I2S keep sampled WS state after seam', CORE / 'Signals/Decoders/I2sDecoder.cs',
     'bitCount = 0;\n                    havePrevRiseWs = false;\n                    continue;',
     'bitCount = 0;\n                    havePrevRiseWs = true;\n                    continue;',
     'I2sIntegrityProbe', 'post-gap words wait for a newly observed WS transition', None),
    ('JTAG keep TAP state across seam', CORE / 'Signals/Decoders/JtagDecoder.cs',
     'state = -1; onesRun = 0; unknownEdges = 0; shiftState = 0;\n                    shiftUncertain = false; shiftOverflow = false;\n                    tdiBits.Clear(); tdoBits.Clear(); seamIndex++;',
     'onesRun = 0; unknownEdges = 0; shiftState = 0;\n                    shiftUncertain = false; shiftOverflow = false;\n                    tdiBits.Clear(); tdoBits.Clear(); seamIndex++;',
     'JtagIntegrityProbe', 'a new observed five-clock reset reacquires after the seam', None),
    ('Scope pulse rising-close polarity swapped', APP / 'OscilloscopeWindow.xaml.cs',
     'WaveformPolarity polarity = edge == TriggerEdge.Rising ? WaveformPolarity.Negative',
     'WaveformPolarity polarity = edge == TriggerEdge.Rising ? WaveformPolarity.Positive',
     'PulseTriggerProbe', 'Rising / negative / Less', '--source'),
]


def anchor_problems():
    """Every mutant's `before` text must occur exactly once in its source.

    R539: the R535 battery died at this very probe because R533 changed
    DecodeEvents' FrameGroup shape and one anchor silently vanished. Building
    the compiler command for 21 mutants to discover that is minutes; this
    preflight is milliseconds and names the dead anchor.
    """
    problems = []
    for name, source, before, _after, _probe, _assertion, _override in CASES:
        count = source.read_text(encoding='utf-8-sig').count(before)
        if count != 1:
            problems.append('%s: anchor count %d' % (name, count))
    return problems


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--anchors-only', action='store_true',
                   help='only verify that every mutant anchor exists exactly once; no build')
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=False)
    a = p.parse_args()
    if a.anchors_only:
        problems = anchor_problems()
        for problem in problems:
            print('[FAIL] ' + problem)
        if problems:
            print('R449-R457 ANCHORS: %d problems in %d mutants' % (len(problems), len(CASES)))
            return 1
        print('R449-R457 ANCHORS: %d/%d unique; nothing compiled or executed' % (len(CASES), len(CASES)))
        return 0
    missing = [flag for flag in ('dotnet', 'csc', 'runtime_dir', 'core_dir', 'out')
               if getattr(a, flag) is None]
    if missing:
        p.error('required: ' + ', '.join('--' + flag.replace('_', '-') for flag in missing))
    out = a.out.resolve(); core = a.core_dir.resolve(); rsp_path = core / 'OcsFFT.Core.rsp'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not (core / 'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core DLL and response required')
    out.mkdir(parents=True); rsp = rsp_path.read_text(encoding='utf-8')
    for i, (name, source, before, after, probe, assertion, override) in enumerate(CASES):
        text = source.read_text(encoding='utf-8-sig')
        if text.count(before) != 1: raise RuntimeError(name + ': mutation anchor count ' + str(text.count(before)))
        case = out / ('case-%02d' % i); case.mkdir(); mutated = case / 'Mutated.cs'; mutated.write_text(text.replace(before, after, 1), encoding='utf-8')
        chosen = core
        if override is None:
            dll = case / 'Enf.OcsFFT.Core.dll'; src = '"' + str(source) + '"'; dst = '"' + str(core / dll.name) + '"'
            if rsp.count(src) != 1 or rsp.count(dst) != 1: raise RuntimeError(name + ': response paths changed')
            response = case / 'Core.rsp'; response.write_text(rsp.replace(src, '"' + str(mutated) + '"').replace(dst, '"' + str(dll) + '"'))
            built = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)], cwd=ROOT, capture_output=True, text=True)
            if built.returncode or not dll.is_file(): raise RuntimeError(name + ': mutant did not compile\n' + built.stdout + built.stderr)
            chosen = case
        command = [sys.executable, str(ROOT / 'tools' / probe / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
                   '--runtime-dir', str(a.runtime_dir), '--core-dir', str(chosen), '--out', str(case / 'run')]
        if override: command += [override, str(mutated)]
        run = subprocess.run(command, cwd=ROOT, capture_output=True, text=True)
        (case / 'result.log').write_text(run.stdout + run.stderr, encoding='utf-8')
        if run.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in run.stdout.splitlines()):
            raise RuntimeError(name + ': expected named failure missing; exit ' + str(run.returncode) + '\n' + run.stdout + run.stderr)
        print('CAUGHT: ' + name, flush=True)
    print('R449-R457 MUTATIONS: %d/%d compiled mutants caught by named synthetic tests; checkout untouched' % (len(CASES), len(CASES)))


if __name__ == '__main__': main()
