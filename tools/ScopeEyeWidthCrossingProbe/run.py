#!/usr/bin/env python3
"""Compile real eye and jitter Core code on synthetic inputs, no WPF/device."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.Core/Signals/JitterAnalysis.cs'
s=subprocess.check_output(['git','show','f75cdc1:'+path],cwd=ROOT) if a.baseline else (ROOT/path).read_bytes();rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
ui='OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs'
u=subprocess.check_output(['git','show','f75cdc1:'+ui],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/ui).read_text(encoding='utf-8-sig')
assert 'EyeDiagram.Build(_samples, _fs, bitRate' in u and 'ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement' in u
t=extract_method(u,'private static string FormatTime(')
if a.baseline: v=''
else:
 v=extract_method(u,'private static string FormatValue(')
 assert 'FormatValue(eye.EyeWidthSeconds / ui * 100.0' in u
wrapper='using System;using System.Globalization; public static class UiFormat {public static string Time(double v){return FormatTime(v);} '+('public static string Value(double v){return FormatValue(v, "0.00");}' if not a.baseline else '')+t+v+'}'
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-eye-width-') as d:
 out=Path(d);(out/'JitterAnalysis.cs').write_bytes(s);(out/'UiFormat.cs').write_text(wrapper);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'JitterAnalysis.cs'),str(out/'UiFormat.cs'),str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),str(ROOT/'tools/ScopeEyeWidthCrossingProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
