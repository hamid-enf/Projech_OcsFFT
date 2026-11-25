#!/usr/bin/env python3
"""Build real net472 product DLLs and run the scripted encoder transport fixture.

Requires the same verified SDK/OpenSSL and .NET Framework reference assemblies
as tools/net472_compile_probe.py. Linux uses the .NET Core 3.1 host to execute
the Framework-compiled IL; this is neither a Windows build nor a board test.
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]

def main():
    p = argparse.ArgumentParser()
    p.add_argument('--dotnet', type=Path, required=True)
    p.add_argument('--csc', type=Path, required=True)
    p.add_argument('--refs', type=Path, required=True)
    p.add_argument('--out', type=Path, required=True)
    p.add_argument('--skip-build', action='store_true', help='use product DLLs just compiled by net472_compile_probe')
    p.add_argument('--ui', action='store_true', help='also run actual UI method bodies with a fake dispatcher')
    p.add_argument('--wpf-refs', type=Path, help='optional net472 WPF metadata directory; requires --ui')
    a = p.parse_args()
    out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('--out must be outside the checkout')
    if a.wpf_refs and not a.ui:
        p.error('--wpf-refs requires --ui')
    out.mkdir(parents=True, exist_ok=True)
    if not a.skip_build:
        subprocess.run([sys.executable, str(ROOT/'tools/net472_compile_probe.py'), '--dotnet', str(a.dotnet),
                        '--csc', str(a.csc), '--refs', str(a.refs), '--out', str(out)], check=True)
    runner = out/'EncoderSafetyProbe.exe'
    args = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe', '-out:'+str(runner)]
    args += ['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib', 'System', 'System.Core')]
    args += ['-r:'+str(out/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core', 'Transport')]
    args += [str(ROOT/'tools/EncoderSafetyProbe/Program.cs')]
    subprocess.run(args, check=True, cwd=ROOT)
    (out/'EncoderSafetyProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name':'Microsoft.NETCore.App', 'version':'3.1.2'}}}))
    status = subprocess.run([str(a.dotnet), str(runner)], cwd=ROOT).returncode
    if status or not a.ui:
        return status
    # Extract the contiguous production methods; never maintain a divergent
    # copy. The next method declaration after OnEncoderStopHardware is the end
    # of the partial, so use the class-closing anchor deliberately.
    source = (ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs').read_text(encoding='utf-8-sig')
    start = source.index('        private void WaitPreciseCancelable(double seconds)')
    last = source.index('        private void OnEncoderStopHardware(', start)
    brace = source.index('{', last)
    depth = 0
    end = None
    for i in range(brace, len(source)):
        if source[i] == '{': depth += 1
        elif source[i] == '}':
            depth -= 1
            if depth == 0:
                end = i + 1
                break
    if end is None:
        raise RuntimeError('failed to find encoder UI method boundary')
    generated = out/'EncoderUiMethods.cs'
    generated.write_text('using System;\nusing System.Diagnostics;\nusing System.Globalization;\nusing System.Threading;\n'
                         'using Enf.OcsFFT.Core.Signals;\nusing Enf.OcsFFT.Core.Signals.Decoders;\nusing Enf.OcsFFT.Transport;\n'
                         'namespace Enf.OcsFFT.App.Views { public partial class DigitalScopeWindow {\n'
                         + source[start:end] + '\n} }\n', encoding='utf-8')
    ui_runner = out/'EncoderUiProbe.exe'
    ui_args = args[:-1] + ['-main:EncoderUiProbe', '-out:'+str(ui_runner), str(ROOT/'tools/EncoderSafetyProbe/Program.cs'),
                           str(ROOT/'tools/EncoderSafetyProbe/UiProbe.cs'), str(generated)]
    # Replace, rather than duplicate, the original output argument.
    ui_args = [x for x in ui_args if x != '-out:'+str(runner)]
    subprocess.run(ui_args, check=True, cwd=ROOT)
    (out/'EncoderUiProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name':'Microsoft.NETCore.App', 'version':'3.1.2'}}}))
    status = subprocess.run([str(a.dotnet), str(ui_runner)], cwd=ROOT).returncode
    if status or not a.wpf_refs:
        return status
    wpf_methods = out/'EncoderUiWpfMethods.cs'
    wpf_methods.write_text('using System.Windows;\n' + generated.read_text(encoding='utf-8'), encoding='utf-8')
    refs = ('mscorlib', 'System', 'System.Core', 'System.Xaml', 'WindowsBase', 'PresentationCore', 'PresentationFramework')
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:library',
           '-out:'+str(out/'EncoderUiWpfMetadata.dll')]
    cmd += ['-r:'+str(a.wpf_refs/(r+'.dll')) for r in refs]
    cmd += ['-r:'+str(out/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core', 'Transport')]
    cmd += [str(ROOT/'tools/EncoderSafetyProbe/WpfTypecheck.cs'), str(wpf_methods)]
    subprocess.run(cmd, check=True, cwd=ROOT)
    print('Encoder UI WPF metadata type-check PASS (not a Windows build or execution).', flush=True)
    return 0

if __name__ == '__main__':
    sys.exit(main())
