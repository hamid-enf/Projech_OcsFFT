#!/usr/bin/env python3
"""Compile isolated mutants and require named runtime failures (not a board test)."""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

from run_linux import CORE, HERE, ROOT

CASES = [
    ('UART bit order labels', 'UartBytes.cs', '(item.Value >> bit) & 1', '(item.Value >> (7 - bit)) & 1',
     'protocol-derived bit labels and boundaries match'),
    ('I2C guessed equal bit spans', 'I2cBytes.cs', 'risingEdges[bit] / fs, risingEdges[bit + 1] / fs',
     '(item.StartSample + (item.EndSample - item.StartSample) * bit / 9.0) / fs, (item.StartSample + (item.EndSample - item.StartSample) * (bit + 1) / 9.0) / fs',
     'data/ACK guides use observed clock edges'),
    ('I2C wrong bit labels', 'I2cBytes.cs', '(item.Value >> (7 - bit)) & 1', '(item.Value >> bit) & 1',
     'data/ACK guides use observed clock edges'),
]


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet', 'csc', 'runtime-dir', 'out'):
        ap.add_argument('--' + arg, required=True, type=Path)
    a = ap.parse_args(); rt = a.runtime_dir.resolve(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        ap.error('out must be outside checkout')
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        ap.error('runtime-dir must contain .NET Core 3.1')
    out.mkdir(parents=True, exist_ok=True)
    base = [HERE / 'Program.cs', CORE / 'NumericGuard.cs', CORE / 'Channels/ChannelCatalog.cs',
            CORE / 'Signals/LogicAnalyzer.cs', CORE / 'Signals/LogicFilter.cs']
    decoders = [CORE / 'Signals/Decoders' / x for x in ('IDecoder.cs', 'UartBytes.cs', 'UartDecoder.cs', 'I2cBytes.cs', 'I2cDecoder.cs')]
    refs = ['-r:' + str(p) for p in sorted(rt.glob('*.dll'))]
    with tempfile.TemporaryDirectory(prefix='digital-mutants-', dir=str(out)) as temp:
        temp = Path(temp)
        for index, (name, target, old, new, assertion) in enumerate(CASES):
            source = next(x for x in decoders if x.name == target)
            text = source.read_text(encoding='utf-8-sig')
            if text.count(old) != 1:
                raise RuntimeError(name + ': mutation anchor is not unique')
            mutant = temp / ('mutant' + str(index) + '.cs')
            mutant.write_text(text.replace(old, new), encoding='utf-8')
            dll = temp / ('DigitalMutation' + str(index) + '.dll')
            sources = base + [mutant if p == source else p for p in decoders]
            build = subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                                    '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll)]
                                   + refs + list(map(str, sources)), cwd=ROOT, capture_output=True, text=True)
            if build.returncode != 0:
                raise RuntimeError(name + ' did not compile: ' + build.stdout + build.stderr)
            (temp / (dll.stem + '.runtimeconfig.json')).write_text(json.dumps({'runtimeOptions': {
                'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
            run = subprocess.run([str(a.dotnet), str(dll), str(HERE / 'vectors_uart_i2c.json')],
                                 cwd=ROOT, capture_output=True, text=True)
            if run.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in run.stdout.splitlines()):
                raise RuntimeError(name + ' escaped its named assertion: ' + run.stdout + run.stderr)
            print('CAUGHT:', name)
    print('DIGITAL GOLDEN MUTATION PROBE: 3/3 compiled mutants caught')


if __name__ == '__main__':
    main()
