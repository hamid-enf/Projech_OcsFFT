#!/usr/bin/env python3
"""Compile real ENF2 window and core against fake WPF; not a Windows build."""
import argparse,json,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
for n in ('dotnet','csc','runtime-dir'):p.add_argument('--'+n,required=True,type=Path)
p.add_argument('--quick',action='store_true',help='skip high-rate load and TCP cases')
a=p.parse_args();refs=list(a.runtime_dir.glob('*.dll'))
if not refs:p.error('runtime not found')
with tempfile.TemporaryDirectory(prefix='raw-window-') as d:
 d=Path(d);exe=d/'probe.dll'
 cmd=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-unsafe','-langversion:7.3','-target:exe','-out:'+str(exe)]
 cmd+=['-r:'+str(r) for r in refs if r.name!='mscorlib.dll']
 cmd += [str(p) for p in sorted((root/'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/V2').glob('*.cs'))]
 cmd += [str(root/x) for x in ('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/SimdEnvelopePyramid.cs','OcsFFT_Solution/src/OcsFFT.Core/Fft/FftEngine.cs','OcsFFT_Solution/src/OcsFFT.App/Views/RawV2ScopeWindow.cs','tools/FrameV2Probe/NativeMemoryNet31Shim.cs.txt','tools/FrameV2Probe/PyramidDependenciesNet31Shim.cs.txt','tools/RawV2ScopeProbe/WpfStubs.cs','tools/Enf2SyntheticPeer/SyntheticTcpPeer.cs','tools/RawV2ScopeProbe/Program.cs')]
 subprocess.run(cmd,check=True)
 (d/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
 subprocess.run([str(a.dotnet),str(exe)]+(['--quick'] if a.quick else []),check=True)
# Static wiring: the preview must be explicitly opened, must never create a
# file unless the user selected recording, and does not instantiate SciChart.
import xml.etree.ElementTree as ET
xaml=root/'OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml'
window=root/'OcsFFT_Solution/src/OcsFFT.App/Views/RawV2ScopeWindow.cs'
main=root/'OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs'
ET.parse(str(xaml))
text=window.read_text(); shell=main.read_text(encoding='utf-8-sig')
assert 'Click="OnRawV2Scope"' in xaml.read_text(encoding='utf-8-sig')
assert 'new RawV2ScopeWindow' in shell and 'NativeScopeChart' in text
assert 'SciChart' not in text
assert 'if(_record.IsChecked==true)' in text and 'if(path!=null)' in text and 'FileMode.CreateNew' in text
print('PASS menu wiring, native chart and explicit new-file recording guard (static only)')
