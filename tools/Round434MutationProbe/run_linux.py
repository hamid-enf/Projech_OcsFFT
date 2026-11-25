#!/usr/bin/env python3
"""Compile isolated product mutants and demand named behavioral failures.

Requires the response file and fresh Core build from net472_compile_probe.py.
Never edits the checkout. Evidence is synthetic; it is not a board or WPF test.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
CASES = [
    ('recorder block offset', 'Capture/DeepRecorder.cs',
     'Buffer.BlockCopy(samples, offset * 8, _block, _blockFill, take * 8);',
     'Buffer.BlockCopy(samples, 0, _block, _blockFill, take * 8);',
     'DeepRecorderProbe/Program.cs', 'checkpoint bytes, FNV, count and gap ledger'),
    ('recorder payload hash', 'Capture/DeepRecorder.cs', '_hash ^= _block[i];', '_hash ^= 0;',
     'DeepRecorderProbe/Program.cs', 'checkpoint bytes, FNV, count and gap ledger'),
    ('loop flat continuation', 'Signals/LoopSeam.cs',
     'if (flatStart && !FlatReturnHasEvidence(table, s, firstChange, period, strength, ref flatBudget))',
     'if (flatStart && firstChange < 0 && !FlatReturnHasEvidence(table, s, firstChange, period, strength, ref flatBudget))',
     'LoopSeamRegressionProbe/Program.cs', 'pulse p128'),
    ('loop whole-cycle count', 'Signals/LoopSeam.cs',
     '? (int)Math.Round(s / period) : exactHits;', '? 0 : exactHits;',
     'LoopSeamRegressionProbe/Program.cs', 'pulse p128'),
    ('1-Wire false post-gap alignment', 'Signals/Decoders/OneWireDecoder.cs',
     'sampleOffset, resetSeconds, resetSamples, segment == 0, result);',
     'sampleOffset, resetSeconds, resetSamples, true, result);',
     'DigitalExternalProbe/Program.cs', '1-Wire alignment is unknown after gap until a reset'),
    ('setup/hold supplies clock as data', 'Signals/TriggeredAcquisition.cs',
     'paired.SetData(chunks[pairedIndex][i]);', 'paired.SetData(triggerChunk[i]);',
     'SetupHoldCaptureProbe/Program.cs', 'data edge 22'),
    ('setup/hold accepts short post-window', 'Signals/TriggeredAcquisition.cs',
     'windows[pairedIndex].Length != windows[triggerChannel].Length', 'false',
     'SetupHoldCaptureProbe/Program.cs', 'short paired post-window is refused'),
    ('setup/hold accepts equally short post-windows', 'Signals/TriggeredAcquisition.cs',
     'windows[triggerChannel].Length - triggerIndexInWindow < postTrigger', 'false',
     'SetupHoldCaptureProbe/Program.cs', 'equally short paired post-windows are refused'),
    ('pulse-state dwell check removed', 'Signals/IeeePulseMetrics.cs',
     '&& loNear >= 0.55 * loPopulation && hiNear >= 0.55 * hiPopulation)',
     '&& loPopulation > 0 && hiPopulation > 0)',
     'MeasurementRegressionProbe/CoreFixtures.cs', 'sine 4 cycles'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); original = a.core_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not (original / 'OcsFFT.Core.rsp').is_file() or not (original / 'Enf.OcsFFT.Core.dll').is_file():
        p.error('need a freshly built Core and OcsFFT.Core.rsp')
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('need a .NET Core 3.1 runtime')
    rsp = (original / 'OcsFFT.Core.rsp').read_text(encoding='utf-8')
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    out.mkdir(parents=True)
    with tempfile.TemporaryDirectory(prefix='mutants-', dir=str(out)) as t:
        temp = Path(t)
        for i, (name, rel, before, after, probe, assertion) in enumerate(CASES):
            target = CORE / rel; text = target.read_text(encoding='utf-8-sig')
            # The loop flat guard appears once for small and once for large tables;
            # mutate only the first, which is what the named small-table fixture tests.
            expected = 2 if name == 'loop flat continuation' else 1
            if text.count(before) != expected: raise RuntimeError(name + ': mutation anchor count changed')
            case = temp / str(i); case.mkdir()
            mutated = case / 'Mutated.cs'; mutated.write_text(text.replace(before, after, 1), encoding='utf-8')
            dll = case / 'Enf.OcsFFT.Core.dll'
            src_string = '"' + str(target) + '"'; out_string = '"' + str(original / dll.name) + '"'
            if rsp.count(src_string) != 1 or rsp.count(out_string) != 1: raise RuntimeError(name + ': response-file paths changed')
            response = case / 'Core.rsp'; response.write_text(rsp.replace(src_string, '"' + str(mutated) + '"')
                .replace(out_string, '"' + str(dll) + '"'), encoding='utf-8')
            build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)], cwd=ROOT, capture_output=True, text=True)
            if build.returncode or not dll.is_file(): raise RuntimeError(name + ': mutant did not compile: ' + build.stdout + build.stderr)
            exe = case / 'Probe.dll'
            fixture_sources = [ROOT / 'tools' / probe]
            fixture_refs = []
            if probe.startswith('DigitalExternal'):
                # The fixture intentionally exercises an internal UART helper;
                # compile the same product files into its assembly as the
                # normal digital runner does, replacing only this decoder.
                fixture_sources += [CORE / 'NumericGuard.cs', CORE / 'Channels/ChannelCatalog.cs',
                    CORE / 'Signals/LogicAnalyzer.cs', CORE / 'Signals/LogicFilter.cs']
                fixture_sources += [mutated if n == 'OneWireDecoder.cs' else CORE / 'Signals/Decoders' / n
                    for n in ('IDecoder.cs', 'UartBytes.cs', 'ModbusDecoder.cs', 'LinDecoder.cs', 'OneWireDecoder.cs')]
            else:
                fixture_refs = ['-r:' + str(dll)]
            build = subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(exe)]
                + fixture_refs + refs + list(map(str, fixture_sources)), cwd=ROOT, capture_output=True, text=True)
            if build.returncode: raise RuntimeError(name + ': fixture did not compile: ' + build.stdout + build.stderr)
            (case / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
                'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
            args = []
            if probe.startswith('DeepRecorder'): args = [str(case / 'data')]
            if probe.startswith('DigitalExternal'): args = [str(ROOT / 'tools/DigitalExternalProbe/vectors_external.json')]
            result = subprocess.run([str(a.dotnet), str(exe)] + args, cwd=ROOT, capture_output=True, text=True)
            if result.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in result.stdout.splitlines()):
                raise RuntimeError(name + ': named assertion did not catch mutant (exit ' + str(result.returncode)
                    + '):\n' + result.stdout + result.stderr)
            print('CAUGHT:', name, flush=True)
    print('ROUND 434 MUTATION: ' + str(len(CASES)) + '/' + str(len(CASES)) + ' compiled mutants caught')


if __name__ == '__main__': main()
