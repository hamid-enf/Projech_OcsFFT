#!/usr/bin/env python3
"""Execute verbatim App normal trigger worker/tail with a fake dispatcher/device.
Uses a freshly compiled actual Core, not WPF or a board.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
from segmented_probe import block

ROOT = Path(__file__).resolve().parents[2]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--scope-source', type=Path, help='isolated product copy for mutation testing')
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file(): p.error('compile current Core first')
    app_path = a.scope_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
    app = app_path.read_text(encoding='utf-8-sig')
    signatures = ('private bool CollectTriggeredWindows(int generation, ScopeTapProducer producer)',
                  'private void TriggerLoopTail(int generation, bool faulted)',
                  'private double RawLevel(', 'private double RawTrigLevel(', 'private double OrientedLevel(',
                  'private IStreamTrigger OrientTrigger(', 'private IStreamTrigger BuildEdgeStream(')
    methods = [block(app, app.index(s)) for s in signatures]
    harness = Path(__file__).with_name('TriggerTailHarness.cs').read_text(encoding='utf-8')
    token = '// BEGIN_METHODS_INSERTED_HERE\n    // END_METHODS_INSERTED_HERE'
    if harness.count(token) != 1: raise ValueError('expected one harness insertion point')
    out.mkdir(parents=True); source = out / 'ActualWorkerAndTail.cs'; source.write_text(harness.replace(token, '\n'.join(methods)))
    exe = out / 'TriggerTailProbe.exe'
    refs = ['-r:' + str(a.refs / (n + '.dll')) for n in ('mscorlib', 'System', 'System.Core')]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-warnaserror+', '-target:exe', '-out:' + str(exe), '-r:' + str(core), str(source)] + refs, cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'TriggerTailProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)
if __name__ == '__main__': main()
