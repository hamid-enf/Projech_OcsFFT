#!/usr/bin/env python3
"""Exercise real threshold and trigger engines with bounded synthetic records."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();base='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(n):
 path=base+n
 return subprocess.check_output(['git','show','3d838d0:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
measure=load('MeasurementSuite.cs').split('    // ==================================================================\n    // S5 — the waveform histogram')[0]+'\n}\n';advanced=load('AdvancedTrigger.cs');stream=extract_method(advanced,'public sealed class EdgeStreamTrigger : IStreamTrigger');edge=load('EdgeTrigger.cs');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-threshold-') as d:
 out=Path(d);(out/'Measurement.cs').write_text(measure);(out/'Edge.cs').write_text(edge);(out/'Advanced.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals { public interface IStreamTrigger {long Feed(long index,double sample);void Reset();} public static class ScopeChannel {public const double AcCornerHz=10;}\n'+stream+'\n}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Measurement.cs'),str(out/'Edge.cs'),str(out/'Advanced.cs'),str(ROOT/'tools/ScopeTriggerThresholdProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
