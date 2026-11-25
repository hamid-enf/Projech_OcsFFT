#!/usr/bin/env python3
"""Real mask action policy plus actual HOLD-release source checks; no WPF."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
def load(path):return subprocess.check_output(['git','show','3d838d0:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
s=load('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs');m=extract_method(s,'private void DrawMask(bool forceMarkers = false)');hold=extract_method(s,'private void OnDisplayHold(');assert 'DrawMask(true)' in hold
if a.baseline:assert 'if (_running) FeedMaskVerdict(ch, verdict);' in m;print('PASS baseline HOLD release re-feeds the already-counted verdict')
else:assert 'if (_running && !forceMarkers) FeedMaskVerdict(ch, verdict);' in m and 'if (display == 0) DrawMask();' in s;print('PASS release redraw suppresses policy feed; new triggered captures still feed')
core=load('OcsFFT_Solution/src/OcsFFT.Core/Signals/MaskActions.cs');classes=[extract_method(core,'public enum MaskActionKind'),extract_method(core,'public sealed class MaskActionSettings'),extract_method(core,'public sealed class MaskActionPolicy')]
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-hold-') as d:
 out=Path(d);(out/'Policy.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals {\n'+'\n'.join(classes)+'\n}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Policy.cs'),str(ROOT/'tools/ScopeMaskHoldProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
