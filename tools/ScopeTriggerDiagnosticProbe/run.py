#!/usr/bin/env python3
"""Actual array rule and extracted live rule state machine; finite synthetic stream."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
base='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(name):
 path=base+name
 return subprocess.check_output(['git','show','f75cdc1:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
stream=extract_method(load('TriggerCombo.cs'),'public sealed class WaveformRuleStream : IStreamTrigger');src=load('WaveformRules.cs');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
ui=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
assert ui.count('TriggerFeasibility.Diagnose(')==2
assert 'Hyst(TimeoutRule(rawLevel, _timeoutSeconds))' in ui
assert 'loLvl, hiLvl, _rfMin, _rfMax)' in ui
assert 'case PulseCondition.GreaterThan:' in ui and 'max = minSeconds;' in ui
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-diagnostic-') as d:
 out=Path(d);(out/'WaveformRules.cs').write_text(src);(out/'Diagnostic.cs').write_text(load('TriggerFeasibility.cs'));(out/'Stream.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals { public interface IStreamTrigger {long Feed(long index,double sample);void Reset();}\n'+stream+'\n}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'WaveformRules.cs'),str(out/'Stream.cs'),str(out/'Diagnostic.cs'),str(ROOT/'tools/ScopeTriggerDiagnosticProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
