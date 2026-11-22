#!/usr/bin/env python3
"""Run actual scope trigger engines on deterministic synthetic streams, not WPF/device."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();base='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(name):
 path=base+name
 return subprocess.check_output(['git','show','f000442:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
c=load('TriggerCombo.cs');adv=load('AdvancedTrigger.cs');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
ui=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
for token in ('new WindowTrigger(loLvl, hiLvl,','new AcCoupledStreamTrigger(trigger, sampleRateHz)','new AcCoupledPairedStreamTrigger(paired, trigAc, dataAc, sampleRateHz)','new SequenceTrigger(arm, fire, _cmbWindowSeconds','new EventCountTrigger(arm, fire, _cmbEvents'):
 assert token in ui,token
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-advanced-integrity-') as d:
 out=Path(d)
 classes='\n'.join(extract_method(c,k) for k in ('public sealed class WaveformRuleStream : IStreamTrigger','public sealed class SequenceTrigger : IStreamTrigger','public sealed class EventCountTrigger : IStreamTrigger'))
 classes+='\n'+'\n'.join(extract_method(adv,k) for k in ('public sealed class WindowTrigger : IStreamTrigger','public sealed class AcCoupledStreamTrigger : IStreamTrigger','public sealed class AcCoupledPairedStreamTrigger : IPairedStreamTrigger'))
 (out/'Classes.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals {public interface IStreamTrigger {long Feed(long i,double v);void Reset();} public interface IPairedStreamTrigger:IStreamTrigger {void SetData(double d);} public enum WindowEvent { Enter,Exit }\n'+classes+'\n}')
 (out/'Diagnostic.cs').write_text(load('TriggerFeasibility.cs'));(out/'WaveformRules.cs').write_text(load('WaveformRules.cs'));(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Classes.cs'),str(out/'Diagnostic.cs'),str(out/'WaveformRules.cs'),str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),str(ROOT/'tools/ScopeAdvancedIntegrityProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
