#!/usr/bin/env python3
"""Compile actual CrashWatch and Log separately; run synthetic Linux tests.

.NET Core 3.1 is used as the executable harness with actual C# sources. This
is not Windows/WPF, WER, cdb, net472 or .NET 10 runtime execution. Mutants
must compile and fail their named assertion. Scratch output is outside Git.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = ROOT / 'tools/CrashEvidenceProbe'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
PRODUCT = [CORE / 'Diagnostics/CrashWatch.cs', CORE / 'Logging.cs']
INPUTS = PRODUCT + [HERE / 'Program.cs', HERE / 'run_linux.py']


def hashes():
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in INPUTS}


def run(cmd):
    return subprocess.run([str(x) for x in cmd], cwd=ROOT, text=True,
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=90)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for k in ('dotnet', 'csc', 'runtime-dir', 'out'):
        p.add_argument('--' + k, required=True, type=Path)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be NEW and outside the checkout')
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('runtime-dir must contain .NET Core 3.1 runtime assemblies')
    before = hashes(); out.mkdir(parents=True)
    refs = ['-r:' + str(f) for f in sorted(rt.glob('*.dll'))]
    common = [a.dotnet, a.csc, '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+'] + refs
    original = PRODUCT[0].read_text(encoding='utf-8-sig')
    mutations = [
        ('entry-version', 'if (entry != null) entryVersion = entry.GetName().Version;',
         'if (entry != null) entryVersion = typeof(CrashWatch).Assembly.GetName().Version;',
         'managed report contains the actual entry assembly version, not Core version'),
        ('wrong-script', 'tools\\\\diagnostics\\\\Enable-CrashDumps.ps1',
         'scripts\\\\Enable-CrashDumps.ps1', 'managed report advertises the real optional WER script and folder'),
        ('false-guarantee', 'A future dump is not guaranteed.', 'A future dump is guaranteed.',
         'managed report warns that dump collection and privacy are not guaranteed'),
    ]
    for name, old, new, expected in [('control', None, None, None)] + mutations:
        folder = out / name; folder.mkdir()
        src = folder / 'CrashWatch.cs'
        if old is not None and original.count(old) != 1:
            raise RuntimeError(name + ': mutation anchor missing or ambiguous')
        src.write_text(original if old is None else original.replace(old, new, 1), encoding='utf-8-sig')
        version = folder / 'CoreVersion.cs'
        version.write_text('using System.Reflection; [assembly: AssemblyVersion("1.2.3.4")]\n')
        dll = folder / 'CrashEvidenceProduct.dll'
        b = run(common + ['-target:library', '-out:' + str(dll), str(src), str(PRODUCT[1]), str(version)])
        (folder / 'build-core.log').write_text(b.stdout)
        if b.returncode or not dll.is_file():
            raise RuntimeError(name + ': Core build failed; not a mutation catch')
        exe = folder / 'CrashEvidenceProbe.exe'
        b = run(common + ['-target:exe', '-r:' + str(dll), '-out:' + str(exe), str(HERE / 'Program.cs')])
        (folder / 'build-probe.log').write_text(b.stdout)
        if b.returncode or not exe.is_file():
            raise RuntimeError(name + ': probe build failed; not a mutation catch')
        (folder / 'CrashEvidenceProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
        report_dir = folder / 'reports'; report_dir.mkdir()
        r = run([a.dotnet, exe, 'report', report_dir]); (folder / 'report.log').write_text(r.stdout)
        if old is None:
            if r.returncode or 'CrashWatch synthetic: 7 passed / 0 failed' not in r.stdout:
                raise RuntimeError('control report failed; see report.log')
            blocked = folder / 'not-a-directory'; blocked.write_text('fixture')
            r2 = run([a.dotnet, exe, 'unwritable', blocked]); (folder / 'unwritable.log').write_text(r2.stdout)
            if r2.returncode or 'CrashWatch synthetic: 1 passed / 0 failed' not in r2.stdout:
                raise RuntimeError('unwritable-directory control failed')
            print('CrashWatch actual-source: report 7/7 and failure containment 1/1', flush=True)
        else:
            if r.returncode != 1 or 'FAIL ' + expected not in r.stdout:
                raise RuntimeError(name + ': expected behavioral failure absent; see report.log')
            print('MUTANT caught: ' + name, flush=True)
    if before != hashes():
        raise RuntimeError('source changed during test')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('CrashWatch mutations 3/3; synthetic Linux, not Windows or a native crash')
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr)
        sys.exit(2)
