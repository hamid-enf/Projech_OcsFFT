#!/usr/bin/env python3
"""Run actual Arb history UI method bodies with fake controls, not WPF.

Optional metadata type-check uses provided WPF refs and is not a Windows build.
All generated files are restricted to an external scratch directory.
"""
import argparse
import json
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs'
STACK = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/ArbEditStack.cs'
HOST = ROOT/'tools/ReportRegressionProbe/EditorHistoryUiProbe.cs'
METHODS = ('PushUndo', 'PushUndoOn', 'OnUndo', 'OnRedo', 'CopyChannel', 'OnSwapChannels')

def method(source, name):
    match = re.search(r'        private void '+name+r'\s*\([^)]*\)\s*\{', source)
    if not match:
        raise RuntimeError('missing production method: '+name)
    depth = 1
    for i in range(match.end(), len(source)):
        if source[i] == '{': depth += 1
        elif source[i] == '}':
            depth -= 1
            if depth == 0:
                return source[match.start():i+1]
    raise RuntimeError('unbalanced production method: '+name)

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'out'):
        p.add_argument('--'+flag, type=Path, required=True)
    p.add_argument('--wpf-refs', type=Path)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents: p.error('--out must be outside the checkout')
    if not rt.name.startswith('3.1.') or not (rt/'System.Private.CoreLib.dll').is_file(): p.error('runtime must be .NET Core 3.1')
    out.mkdir(parents=True, exist_ok=True)
    body = SOURCE.read_text(encoding='utf-8-sig')
    extracted = '\n\n'.join(method(body, name) for name in METHODS)
    prefix = ('using System;\nusing System.Globalization;\nusing Enf.OcsFFT.Core.Signals;\n'
              '#if WPF_METADATA\nusing System.Windows;\nusing System.Windows.Controls;\n#endif\n'
              'namespace Enf.OcsFFT.App.Views { public partial class ArbWaveEditorWindow {\n')
    generated = out/'EditorHistoryMethods.cs'; generated.write_text(prefix+extracted+'\n} }\n', encoding='utf-8')
    dll = out/'EditorHistoryUiProbe.dll'
    base = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3']
    cmd = base + ['-target:exe', '-out:'+str(dll)] + ['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run(cmd+[str(STACK), str(HOST), str(generated)], check=True, cwd=ROOT)
    (out/'EditorHistoryUiProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
    subprocess.run([str(a.dotnet), str(dll)], check=True, cwd=ROOT)
    if a.wpf_refs:
        refs = ('mscorlib', 'System', 'System.Core', 'System.Xaml', 'WindowsBase', 'PresentationCore', 'PresentationFramework')
        cmd = base + ['-target:library', '-define:WPF_METADATA', '-out:'+str(out/'EditorHistoryWpfMetadata.dll')]
        cmd += ['-r:'+str(a.wpf_refs/(r+'.dll')) for r in refs]
        subprocess.run(cmd+[str(STACK), str(HOST), str(generated)], check=True, cwd=ROOT)
        print('Arb history WPF metadata type-check PASS (not a Windows build or execution).', flush=True)

if __name__ == '__main__': main()
