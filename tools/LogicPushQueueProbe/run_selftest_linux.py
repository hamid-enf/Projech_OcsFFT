#!/usr/bin/env python3
"""Run LA section and real Transport self-test with fake hardware and modelled JSON."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + f, type=Path, required=True)
    a = p.parse_args(); out, rt, core = a.out.resolve(), a.runtime_dir.resolve(), a.core_dir.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    dlls = ('Enf.OcsFFT.Core.dll', 'Enf.OcsFFT.Transport.dll')
    if not all((core / n).is_file() for n in dlls) or not (rt/'System.Private.CoreLib.dll').is_file():
        p.error('current product DLLs and runtime are required')
    out.mkdir(parents=True)
    for n in dlls: shutil.copyfile(core/n, out/n)
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    subprocess.run(base + ['-target:library', '-out:' + str(out/'System.Web.Extensions.dll')]
        + refs + [str(ROOT/'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs')], cwd=ROOT, check=True)
    exe = out/'TransportSelfTest.dll'
    subprocess.run(base + ['-target:exe', '-out:' + str(exe)] + refs
        + ['-r:' + str(out/n) for n in dlls] + [str(HERE/'TransportSelfTest.cs')], cwd=ROOT, check=True)
    (out/'TransportSelfTest.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(exe)], cwd=out, timeout=120).returncode
if __name__ == '__main__': raise SystemExit(main())
