#!/usr/bin/env python3
"""Run reported production self-test cases with a partial Framework reader model.

This is NOT actual System.Web.Extensions, a Windows/Framework build, WPF,
hardware, or a master self-test. The substitute assembly and all outputs stay
in a new caller-supplied scratch directory and must never be shipped.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--section', help='run this actual filtered Core section instead of the four report cases')
    p.add_argument('--master', action='store_true', help='attempt the modelled master; Linux platform cases may time out')
    p.add_argument('--extra-class', help='also run this actual Core case under the selected section; synthetic only')
    p.add_argument('--timeout', type=int, default=120, help='seconds before a stuck synthetic run is stopped (default: 120)')
    a = p.parse_args()
    if a.extra_class and not a.section: p.error('--extra-class requires --section')
    if a.master and (a.section or a.extra_class): p.error('--master cannot be combined with filters')
    out, runtime = a.out.resolve(), a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file() or not (runtime / 'System.Private.CoreLib.dll').is_file():
        p.error('compile current Core first and provide a runtime directory')
    out.mkdir(parents=True)
    refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))]
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    model = out / 'System.Web.Extensions.dll'
    exe = out / 'ReportedCases.dll'
    subprocess.run(base + ['-target:library', '-out:' + str(model)] + refs + [str(HERE / 'FrameworkReaderModel.cs')], cwd=ROOT, check=True)
    subprocess.run(base + ['-target:exe', '-out:' + str(exe), '-r:' + str(core)] + refs + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    golden = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/GoldenCaptures'
    if golden.is_dir(): shutil.copytree(golden, out / 'GoldenCaptures')
    (out / 'ReportedCases.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}) + '\n')
    args = ['--master'] if a.master else (['--section', a.section] if a.section else [])
    if a.extra_class: args += ['--extra-class', a.extra_class]
    try:
        # Some actual platform tests write relative to the current directory
        # on Linux. Keep those artifacts out of the checkout as well.
        return subprocess.run([str(a.dotnet), str(exe)] + args, cwd=out, timeout=a.timeout).returncode
    except subprocess.TimeoutExpired:
        print('Synthetic self-test timed out; it is incomplete, not a pass.', flush=True)
        return 124


if __name__ == '__main__':
    raise SystemExit(main())
