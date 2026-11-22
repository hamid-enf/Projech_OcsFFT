#!/usr/bin/env python3
"""Real mask engine plus UI source ordering checks; no WPF event execution."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
def load(path):return subprocess.check_output(['git','show','3d838d0:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
mask=load('OcsFFT_Solution/src/OcsFFT.Core/Signals/WaveformMask.cs');ui=load('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs');method=extract_method(ui,'private void DrawMask(bool forceMarkers = false)');guard='result.PassCount + result.FailCount == 0';
if a.baseline:
 assert guard not in method and 'if (result.Passed)' in method and 'verdict = result;' in method
 print('PASS baseline UI treats zero judged samples as PASS and feeds its policy')
else:
 assert method.index(guard)<method.index('verdict = result;') and method.index('return;',method.index(guard))<method.index('verdict = result;')
 assert 'no samples overlap' in method
 print('PASS UI refuses zero-evidence verdict before policy and status')
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-verdict-') as d:
 out=Path(d);(out/'Mask.cs').write_text(mask);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Mask.cs'),str(ROOT/'tools/ScopeMaskVerdictProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
