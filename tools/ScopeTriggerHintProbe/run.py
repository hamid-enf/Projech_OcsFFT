#!/usr/bin/env python3
"""Run real rule/diagnostic code and extract scope diagnostic input selection."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();base='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(path):return subprocess.check_output(['git','show','f000442:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
u=load('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs');combo=load(base+'TriggerCombo.cs');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.baseline:
 assert u.count('_trigLower, _trigUpper, _trigHyst,')>=2
 helper='static double Input(int t,TriggerCoupling c,double h,double n){return h;}'
else:
 assert u.count('DiagnosticTriggerHysteresis(_trigType, _trigCoupling, _trigHyst, _trigBand)')==2
 helper=extract_method(u,'private static double DiagnosticTriggerHysteresis(')+'\nstatic double Input(int t,TriggerCoupling c,double h,double n){return DiagnosticTriggerHysteresis(t,c,h,n);}'
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-hint-') as d:
 out=Path(d);(out/'Rules.cs').write_text(load(base+'WaveformRules.cs'));(out/'Diag.cs').write_text(load(base+'TriggerFeasibility.cs'));(out/'Stream.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals {public interface IStreamTrigger {long Feed(long i,double s);void Reset();}\n'+extract_method(combo,'public sealed class WaveformRuleStream : IStreamTrigger')+'\n}');(out/'Helper.cs').write_text('using System;partial class Program {enum TriggerCoupling {DC,AC,NoiseReject,HfReject}\n'+helper+'\n}')
 (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Rules.cs'),str(out/'Diag.cs'),str(out/'Stream.cs'),str(out/'Helper.cs'),str(ROOT/'tools/ScopeTriggerHintProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
