#!/usr/bin/env python3
"""Execute extracted actual WPF scheduling/logging methods with controlled dispatcher and analyzer stubs."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
s=subprocess.check_output(['git','show','0892da5:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
methods='\n'.join(extract_method(s,name) for name in ('private void OnLiveMeasureTick(', 'private void RefreshMeasurementsOnly(', 'private void ApplyMeasurementPass(', 'private void MaybeAutoLog(', 'private void OnLog(', 'private void OnResetCaptureStats('))
if 'private void DiscardPendingStatistics(' in s: methods+='\n'+extract_method(s,'private void DiscardPendingStatistics(')
assert s.count('MaybeAutoLog();')==4 and 'ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement' in s
with tempfile.TemporaryDirectory(prefix='scope-measure-async-') as d:
 out=Path(d);(out/'Methods.cs').write_text('using System;using System.Globalization;partial class Harness {\n'+methods+'\n}')
 (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Methods.cs'),str(ROOT/'tools/ScopeMeasurementStatsProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
