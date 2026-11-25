#!/usr/bin/env python3
"""Check a real TIE model counterexample and Eye UI wording; not WPF or hardware."""
import argparse,json,os,subprocess,tempfile,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
ui_path='OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs'
ui=subprocess.check_output(['git','show','75f3183:'+ui_path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/ui_path).read_text(encoding='utf-8-sig')
if a.baseline:
 assert 'this is the instrument, not the clock' in ui and 'signal jitter ' in ui
else:
 assert 'not proof of signal jitter' in ui and 'signal/instrument contributions are unresolved' in ui
with tempfile.TemporaryDirectory(prefix='scope-ieee-edge-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'tools/ScopeJitterFloorProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
