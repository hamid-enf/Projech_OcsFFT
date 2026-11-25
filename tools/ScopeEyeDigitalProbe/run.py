#!/usr/bin/env python3
"""Compile the actual extracted Port H mapping and real TIE detector; synthetic digital inputs only."""
import argparse,os,subprocess,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs';s=subprocess.check_output(['git','show','4b9b61e:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
start=s.index('                    // Light 3-tap slew kernel') if a.baseline else s.index('                    // These are sampled logic levels')
end=s.index('                    _fs = rec.ActualRateHz',start);snippet=s[start:end].replace('_samples = shaped;','return shaped;').replace('_samples = wave;','return wave;')
assert ('return shaped;' if a.baseline else 'return wave;') in snippet
jitter='OcsFFT_Solution/src/OcsFFT.Core/Signals/JitterAnalysis.cs';js=subprocess.check_output(['git','show','4b9b61e:'+jitter],cwd=ROOT) if a.baseline else (ROOT/jitter).read_bytes()
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-eye-digital-') as d:
 out=Path(d);(out/'JitterAnalysis.cs').write_bytes(js);(out/'Harness.cs').write_text('public static class Harness {public static double[] Prepare(double[] wave){\n'+snippet+'\n}}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'JitterAnalysis.cs'),str(out/'Harness.cs'),str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),str(ROOT/'tools/ScopeEyeDigitalProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
