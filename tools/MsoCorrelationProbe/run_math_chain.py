#!/usr/bin/env python3
"""Compile the real MSO math worker against Core with fake job inputs.

No WPF, chart, physical acquisition, or Windows runtime is exercised.
"""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args()
    out, rt = a.out.resolve(), a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('out must be new and outside checkout')
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('compile current Core and supply runtime first')
    out.mkdir(parents=True)
    src = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
    fixture = (HERE / 'MathChainFixture.cs').read_text(encoding='utf-8')
    for marker, signature in (
        ('// JOB_CLASS', 'private sealed class MathEvalJob'),
        ('// UNIT_METHOD', 'private static MsoMathUnit UnitOfStage('),
        ('// WORKER_METHOD', 'private static void EvaluateMathJobs('),
    ):
        if fixture.count(marker) != 1: raise ValueError('bad fixture marker: ' + marker)
        fixture = fixture.replace(marker, extract_method(src, signature))
    generated = out / 'MathChainFixture.cs'
    generated.write_text(fixture, encoding='utf-8')
    exe = out / 'MsoMathChain.dll'
    command = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
               '-langversion:7.3', '-warnaserror+', '-nowarn:0649',
               '-target:exe', '-out:' + str(exe),
               '-r:' + str(core)]
    command += ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run(command + [str(generated)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MsoMathChain.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
    return subprocess.run([str(a.dotnet), str(exe)], cwd=out, timeout=60).returncode


if __name__ == '__main__':
    raise SystemExit(main())
