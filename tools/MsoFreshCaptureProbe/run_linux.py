#!/usr/bin/env python3
"""Run the focused MSO freshness harness with a partial Framework reader model.

This executes the checked-in real hub and extracted fake-window fixtures with
synthetic feeds. It is not Windows/WPF, the actual Framework serializer, a board,
or a full self-test. All generated binaries and data stay in a new scratch dir.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        parser.add_argument('--' + flag, type=Path, required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    runtime = args.runtime_dir.resolve()
    core_dir = args.core_dir.resolve()
    core = core_dir / 'Enf.OcsFFT.Core.dll'
    transport = core_dir / 'Enf.OcsFFT.Transport.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        parser.error('out must be new and outside the checkout')
    if not core.is_file() or not transport.is_file() or not (runtime / 'System.Private.CoreLib.dll').is_file():
        parser.error('compile Core and Transport and provide a runtime directory')

    out.mkdir(parents=True)
    refs = ['-r:' + str(path) for path in sorted(runtime.glob('*.dll'))]
    # The checked-in fake controls intentionally have fields that are never
    # assigned. Keep other compiler warnings fatal, but allow those fixtures.
    compiler = [str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+',
                '-langversion:7.3', '-warnaserror+', '-nowarn:0414,0649']
    model = out / 'System.Web.Extensions.dll'
    subprocess.run(compiler + ['-target:library', '-out:' + str(model)] + refs
                   + [str(ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs')],
                   cwd=ROOT, check=True)
    dll = out / 'MsoFreshCapture.dll'
    sources = sorted(HERE.glob('*.cs')) + [ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs']
    subprocess.run(compiler + ['-target:exe', '-out:' + str(dll), '-r:' + str(core),
                               '-r:' + str(transport)] + refs + [str(path) for path in sources],
                   cwd=ROOT, check=True)
    for path in (core, transport):
        shutil.copyfile(path, out / path.name)
    golden = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/GoldenCaptures'
    if golden.is_dir():
        shutil.copytree(golden, out / 'GoldenCaptures')
    (out / 'MsoFreshCapture.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}) + '\n')
    try:
        return subprocess.run([str(args.dotnet), str(dll)], cwd=out, timeout=180).returncode
    except subprocess.TimeoutExpired:
        print('Synthetic MSO freshness probe timed out; incomplete, not a pass.', flush=True)
        return 124


if __name__ == '__main__':
    raise SystemExit(main())
