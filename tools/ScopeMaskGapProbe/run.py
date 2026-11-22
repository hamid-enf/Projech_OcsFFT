#!/usr/bin/env python3
"""Actual gap mapper/mask plus App source guard, synthetic only."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
def load(path):return subprocess.check_output(['git','show','3d838d0:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
ui=load('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs');m=extract_method(ui,'private void DrawMask(bool forceMarkers = false)');g='CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount,'
if a.baseline:assert g not in m;print('PASS baseline UI evaluates file windows without inspecting known seams')
else:assert m.index(g)<m.index('mask.Evaluate(') and 'crosses a recorded gap' in m;print('PASS UI refuses a file window with a declared interior seam before judging')
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-gap-') as d:
 out=Path(d);(out/'Gap.cs').write_text(load('OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureGapBoundaries.cs'));(out/'Mask.cs').write_text(load('OcsFFT_Solution/src/OcsFFT.Core/Signals/WaveformMask.cs'));(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Gap.cs'),str(out/'Mask.cs'),str(ROOT/'tools/ScopeMaskGapProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
