#!/usr/bin/env python3
"""Write a synthetic certificate with an old Core and verify it with current Core.

Supply independently compiled legacy/current Core directories. The stub reader
models selected Framework behavior; neither assembly is a Windows execution,
and no personal certificate or device is used.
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
    for flag in ('dotnet', 'csc', 'runtime-dir', 'legacy-core-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    cores = [a.legacy_core_dir.resolve() / 'Enf.OcsFFT.Core.dll', a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll']
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not all(c.is_file() for c in cores) or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile both Core versions and provide runtime')
    out.mkdir(parents=True); refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    for name, core in zip(('legacy', 'current'), cores):
        case = out / name; case.mkdir(); exe = case / 'CertificateCompatibility.dll'
        subprocess.run(base + ['-target:library', '-out:' + str(case / 'System.Web.Extensions.dll')] + refs
                       + [str(HERE / 'FrameworkReaderModel.cs')], cwd=ROOT, check=True)
        subprocess.run(base + ['-target:exe', '-out:' + str(exe), '-r:' + str(core)] + refs
                       + [str(HERE / 'CertificateCompatibility.cs')], cwd=ROOT, check=True)
        shutil.copyfile(core, case / core.name)
        (case / 'CertificateCompatibility.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    fixture = out / 'synthetic-legacy.enfcal'
    subprocess.run([str(a.dotnet), str(out / 'legacy/CertificateCompatibility.dll'), 'write', str(fixture)], cwd=out, check=True)
    return subprocess.run([str(a.dotnet), str(out / 'current/CertificateCompatibility.dll'), 'verify', str(fixture)], cwd=out).returncode


if __name__ == '__main__':
    raise SystemExit(main())
