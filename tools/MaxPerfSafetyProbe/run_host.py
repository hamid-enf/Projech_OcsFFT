#!/usr/bin/env python3
"""Compile/run actual EnfDevice against synthetic MAXPERF and STOP responses."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    dlls = [core / 'Enf.OcsFFT.Core.dll', core / 'Enf.OcsFFT.Transport.dll']
    if any(not f.is_file() for f in dlls) or not (rt/'System.Private.CoreLib.dll').is_file(): p.error('compile Core/Transport first')
    out.mkdir(parents=True); exe = out/'MaxPerfHost.dll'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:'+str(exe)]
    cmd += ['-r:'+str(f) for f in dlls] + ['-r:'+str(f) for f in sorted(rt.glob('*.dll'))]
    cmd += [str(HERE/'Program.cs'), str(ROOT/'tools/AdcHandshakeProbe/Board.cs')]
    subprocess.run(cmd, cwd=ROOT, check=True)
    for f in dlls: shutil.copyfile(f, out/f.name)
    (out/'MaxPerfHost.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(exe)],cwd=out,timeout=50).returncode
if __name__=='__main__': raise SystemExit(main())
