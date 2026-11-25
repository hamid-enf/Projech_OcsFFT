#!/usr/bin/env python3
"""Execute original report parallel vectors and enable controls against Core."""
import argparse
import hashlib
import io
import json
import shutil
import subprocess
import zipfile
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
VECTORS_SHA256 = '2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--report', type=Path, default=ROOT / 'Debugs_v0.1.zip')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide a runtime first')
    with zipfile.ZipFile(a.report) as outer:
        with zipfile.ZipFile(io.BytesIO(outer.read('Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip'))) as inner:
            data = inner.read('OcsFFT_Debug_Package/golden/vectors_all.json')
    if hashlib.sha256(data).hexdigest() != VECTORS_SHA256: p.error('report vector hash changed; inspect before updating')
    vectors = json.loads(data); selected = []
    for name in ('parallel4_clk_rise', 'parallel4_enable_gated'):
        found = [v for v in vectors if v['name'] == name]
        if len(found) != 1: p.error('missing or duplicate report vector ' + name)
        selected.append(found[0])
    out.mkdir(parents=True); (out / 'parallel.json').write_text(json.dumps(selected), encoding='utf-8')
    dll = out / 'ParallelEnable.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ParallelEnable.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll), str(out / 'parallel.json')], cwd=out).returncode


if __name__ == '__main__':
    raise SystemExit(main())
