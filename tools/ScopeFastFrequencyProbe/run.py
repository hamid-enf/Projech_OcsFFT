#!/usr/bin/env python3
"""Run real static frequency and AutoSet math, with synthetic signals, not WPF or board."""
import argparse,os,subprocess,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
base='OcsFFT_Solution/src/OcsFFT.Core/Signals/';rt=Path(a.runtime_dir)
def load(name):
 path=base+name
 return subprocess.check_output(['git','show','055acb2:'+path],cwd=ROOT) if a.baseline else (ROOT/path).read_bytes()
env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-fastfreq-') as d:
 out=Path(d)
 for name in ('MeasurementMath.cs','AutoSetPlan.cs'):(out/name).write_bytes(load(name))
 (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'MeasurementMath.cs'),str(out/'AutoSetPlan.cs'),str(ROOT/'tools/ScopeAutoSetProbe/CaptureStub.cs'),str(ROOT/'tools/ScopeFastFrequencyProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
