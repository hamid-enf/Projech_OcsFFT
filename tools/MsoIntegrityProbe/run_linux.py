#!/usr/bin/env python3
"""Run real extracted MSO file handlers with fake UI and a Framework reader model.

Uses the supplied compiled Core and a partial System.Web reader model. It is
not WPF, Windows, a real Framework serializer or a board. Generated source,
assemblies and capture fixtures remain in a new output directory outside the
checkout.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
from check_window_stubs import generated_source

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--source', type=Path, help='alternate window source for mutation probes')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    out.mkdir(parents=True)
    source = out / 'WindowStubs.cs'; source.write_text(generated_source(a.source), encoding='utf-8')
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    model = out / 'System.Web.Extensions.dll'; dll = out / 'MsoFileHandlers.dll'
    subprocess.run(base + ['-target:library', '-out:' + str(model)] + refs
                   + [str(ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs')], cwd=ROOT, check=True)
    subprocess.run(base + ['-target:exe', '-out:' + str(dll), '-r:' + str(core)] + refs + [str(source)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MsoFileHandlers.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
