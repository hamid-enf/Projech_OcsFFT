#!/usr/bin/env python3
"""Run report vectors through real C# sources on a supplied .NET Core 3.1 host.

Outputs only in --out outside this checkout. This is not Windows or hardware.
"""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
HERE = Path(__file__).resolve().parent


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet', 'csc', 'runtime-dir', 'out'):
        ap.add_argument('--' + arg, required=True, type=Path)
    args = ap.parse_args(); rt = args.runtime_dir.resolve(); out = args.out.resolve()
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        ap.error('runtime-dir must be a .NET Core 3.1 runtime')
    if out == ROOT or ROOT in out.parents:
        ap.error('out must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    dll = out / 'DigitalExternalProbe.dll'
    if dll.exists():
        dll.unlink()
    sources = [HERE / 'Program.cs', CORE / 'NumericGuard.cs', CORE / 'Channels/ChannelCatalog.cs',
               CORE / 'Signals/LogicAnalyzer.cs', CORE / 'Signals/LogicFilter.cs'] + [CORE / 'Signals/Decoders' / x for x in ('IDecoder.cs', 'UartBytes.cs', 'ModbusDecoder.cs', 'LinDecoder.cs', 'OneWireDecoder.cs')]
    refs = ['-r:' + str(p) for p in sorted(rt.glob('*.dll'))]
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll)]
                   + refs + list(map(str, sources)), check=True, cwd=ROOT)
    (out / 'DigitalExternalProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    subprocess.run([str(args.dotnet), str(dll), str(HERE / 'vectors_external.json')], check=True, cwd=ROOT)


if __name__ == '__main__':
    main()
