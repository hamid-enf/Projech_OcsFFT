#!/usr/bin/env python3
"""Extract the real Scope ingress-rate method and test it against a real writer.

Pass a compatible dotnet/csc, runtime directory and freshly built Core DLL.
Outputs are scratch files, not a WPF/Windows build or physical-device test.
"""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core', 'out'):
        parser.add_argument('--' + flag, type=Path, required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    if out == ROOT or ROOT in out.parents:
        parser.error('output must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    scope = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    build = extract_method(scope, 'private bool TryBuildSources(')
    prepare = extract_method(scope, 'private Enf.OcsFFT.Core.Storage.DeepRecordStream PrepareEarlyDeepRecord(')
    call = 'PrepareEarlyDeepRecord(startingTaps, boardEffGrid);'
    if (call not in build or build.index(call) > build.index('board.Start(packedRawRequested);')
            or 'double rate = DeepRecordIngressRate(boardEffGrid, 1);' not in prepare
            or 'path, taps.Count, rate,' not in prepare):
        raise RuntimeError('actual rolling recording does not use the pre-decimation ingress rate before START')
    method = extract_method(scope, 'private static double DeepRecordIngressRate(')
    template = (ROOT / 'tools/StreamRateIntegrityProbe/RecordRateProbe.cs').read_text(encoding='utf-8')
    if template.count('// PRODUCT_METHOD') != 1:
        raise RuntimeError('missing extraction marker')
    shutil.copy2(args.core, out / 'Enf.OcsFFT.Core.dll')
    for dependency in ('Stub.dll', 'System.IO.Ports.dll'):
        src = args.core.parent / dependency
        if src.exists():
            shutil.copy2(src, out / dependency)
    refs = sorted(args.runtime_dir.glob('*.dll'))
    if not refs:
        raise RuntimeError('runtime reference assemblies not found')
    for name, body in [('control', method), ('late-grid-mutant', method.replace(
            'return ingressRate;', 'return displayRate;', 1))]:
        if name != 'control' and body == method:
            raise RuntimeError('mutation did not apply')
        source = out / (name + '.cs')
        source.write_text(template.replace('// PRODUCT_METHOD', body), encoding='utf-8')
        exe = out / (name + '.dll')
        cmd = [str(args.dotnet), str(args.csc), '-nologo', '-target:exe', '-langversion:7.3',
               '-out:' + str(exe), '-r:' + str(out / 'Enf.OcsFFT.Core.dll')]
        cmd.extend('-r:' + str(ref) for ref in refs if ref.name != 'mscorlib.dll')
        cmd.append(str(source))
        subprocess.run(cmd, check=True, cwd=ROOT)
        config = {'runtimeOptions': {'tfm': 'netcoreapp3.1', 'framework': {
            'name': 'Microsoft.NETCore.App', 'version': args.runtime_dir.name}}}
        (out / (name + '.runtimeconfig.json')).write_text(json.dumps(config), encoding='utf-8')
        result = subprocess.run([str(args.dotnet), str(exe)], text=True, capture_output=True, cwd=ROOT)
        print('--- ' + name + ' ---\n' + result.stdout, end='')
        if result.stderr:
            print(result.stderr, file=sys.stderr)
        if name == 'control' and result.returncode != 0:
            raise RuntimeError('control failed')
        if name != 'control' and (result.returncode == 0 or
                'FAIL pre-decimation rate, not display rate' not in result.stdout or
                'FAIL real ENFDEEP2 header, readback and duration use ingress rate' not in result.stdout):
            raise RuntimeError('mutant did not fail the named behavioral checks')
    print('PASS rolling wiring and compiled negative control (no WPF)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
