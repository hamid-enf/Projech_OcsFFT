#!/usr/bin/env python3
"""Execute actual App history publication with real Core and fake frontend/UI."""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
from segmented_probe import block
ROOT = Path(__file__).resolve().parents[2]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--scope-source', type=Path, help='isolated product copy for mutation testing')
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file(): p.error('compile current Core first')
    app = (a.scope_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    signatures = ('private void PushSegmentHistory(', 'private void PushCaptureHistory(',
        'private static double[] QueueTail(', 'private static string TriggerFamilyName(')
    methods = [block(app, app.index(s)) for s in signatures]
    harness = Path(__file__).with_name('HistoryHarness.cs').read_text(encoding='utf-8')
    token = '// BEGIN_METHODS_INSERTED_HERE\n    // END_METHODS_INSERTED_HERE'
    if harness.count(token) != 1: raise ValueError('expected one harness insertion point')
    out.mkdir(parents=True); src = out / 'ActualHistory.cs'; src.write_text(harness.replace(token, '\n'.join(methods)))
    exe = out / 'HistoryProbe.exe'; refs = ['-r:' + str(a.refs / (n + '.dll')) for n in ('mscorlib', 'System', 'System.Core')]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-warnaserror+', '-target:exe', '-out:' + str(exe), '-r:' + str(core), str(src)] + refs, cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'HistoryProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)
if __name__ == '__main__': main()
