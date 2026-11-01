#!/usr/bin/env python3
"""Run focused file-trigger cases plus extracted Scope handlers on Linux.

Uses a partial Framework JSON reader model and fake UI controls. This is not
Windows, real WPF/SciChart, a board, or the master self-test. All compiled
artifacts stay in a new external scratch directory; never ship the model DLL.
"""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide a runtime first')
    subprocess.run([sys.executable, str(HERE / 'generate_scope_checks.py'), '--verify'], cwd=ROOT, check=True)
    out.mkdir(parents=True); exe = out / 'FileTrigger.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    model = ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs'
    subprocess.run(base + ['-target:library', '-out:' + str(out / 'System.Web.Extensions.dll')] + refs + [str(model)], cwd=ROOT, check=True)
    # Fake partials deliberately leave some fields at their default values.
    subprocess.run(base + ['-nowarn:0649', '-target:exe', '-out:' + str(exe), '-r:' + str(core)] + refs
                   + [str(HERE / name) for name in ('Program.cs', 'ScopeChecks.generated.cs', 'TriggerOracle.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    shutil.copytree(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/GoldenCaptures', out / 'GoldenCaptures')
    (out / 'FileTrigger.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(exe)], cwd=out, timeout=120).returncode


if __name__ == '__main__':
    raise SystemExit(main())
