#!/usr/bin/env python3
"""Portable bootstrap logic and static wiring tests; not a WPF runtime test."""
import argparse, json, subprocess
from pathlib import Path
import tempfile
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--dotnet',type=Path,required=True);p.add_argument('--csc',type=Path,required=True);p.add_argument('--runtime-dir',type=Path,required=True)
a=p.parse_args()
refs=list(a.runtime_dir.glob('*.dll'))
if not refs:p.error('no runtime references')
with tempfile.TemporaryDirectory(prefix='chartboot-') as d:
    tmp=Path(d); exe=tmp/'probe.dll'
    sources=[root/'OcsFFT_Solution/src/OcsFFT.Charting/LazyChartInitialization.cs',root/'tools/ChartBootProbe/Program.cs']
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-langversion:7.3','-target:exe','-out:'+str(exe)]
    cmd += ['-r:'+str(r) for r in refs if r.name!='mscorlib.dll']
    subprocess.run(cmd+[str(x) for x in sources],check=True)
    (tmp/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    subprocess.run([str(a.dotnet),str(exe)],check=True,timeout=15)
chartdir=root/'OcsFFT_Solution/src/OcsFFT.Charting/Views'
views=[]
for xaml in chartdir.glob('*.xaml'):
    if 'SciChartSurface' in xaml.read_text(encoding='utf-8-sig'):
        code=Path(str(xaml)+'.cs').read_text(encoding='utf-8-sig')
        before=code.index('InitializeComponent();')
        assert 'ChartingBoot.EnsureInitialized();' in code[max(0,before-100):before], xaml
        views.append(xaml.name)
assert len(views)==6,views
app=(root/'OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs').read_text()
startup=app[app.index('protected override void OnStartup'):app.index('private static void InitializeSciChart')]
assert 'ConfigureLazyInitialization' in startup
for method in ('ApplyRuntimeLicense(', 'ApplyRendererPreference(', 'ApplyEngineTuning(', 'DescribeEngineBackend(', 'DescribeEngineAntiAliasing('):
    assert method not in startup,method
print('PASS all six SciChart XAML constructors initialize first; app startup defers GPU/engine API (static only)')
