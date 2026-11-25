#!/usr/bin/env python3
"""Real meter plus extracted DisplayTriggered meter branch; synthetic, not WPF/hardware."""
import argparse,os,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
app='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';signals='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(path):
 return subprocess.check_output(['git','show','710ba16:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
s=load(app);display=extract_method(s,'private void DisplayTriggered(')
decimate=extract_method(load(signals+'TriggeredDecimation.cs'),'public static TriggeredCaptureResult DecimateResult(')
assert 'dst.TriggerAbsoluteIndex = src.TriggerAbsoluteIndex;' in decimate
assert 'TriggerIndexAfter(src.TriggerIndexInWindow, decimFactor)' in decimate
start=display.index('if (result.Triggered && result.TriggerAbsoluteIndex >= 0)')
end=display.index('// R663 (the option-audit round)',start)
branch=display[start:end]
helper='' if a.baseline else '\n'.join(extract_method(s,signature) for signature in (
 'internal static long TriggeredMeasurementStart(', 'private static string FormatMeasuredFrequency(',
 'private static string FormatMeasuredDuty(', 'private static string FormatFrequency('))
if not a.baseline:
 assert s.count('FormatMeasuredFrequency(measuredHz)') == 2
 assert 'FormatMeasuredDuty(m, measuredHz)' in s
 logger=load('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.ScopeLogger.cs')
 assert 'observedFrequency > 0.0 ? observedFrequency : double.NaN' in logger
 assert 'observedFrequency > 0.0 && observedDuty > 0.0 ? observedDuty * 100.0 : double.NaN' in logger
 assert 'double.IsNaN(values[i])' in logger

if a.baseline: assert 'result.TriggerAbsoluteIndex - result.TriggerIndexInWindow' in branch
else: assert 'TriggeredMeasurementStart(result.TriggerAbsoluteIndex,' in branch and 'result.TriggerIndexInWindow, _decimFactor)' in branch
wrapper='''using System; using System.Globalization; using Enf.OcsFFT.Core.Signals;
class MeterHarness { static RunningMeasurements[] _measurements; static int _decimFactor;
 public static void Feed(RunningMeasurements meter,TriggeredCaptureResult result,int factor){_measurements=new[]{meter};_decimFactor=factor;int ch=0;double[] window=result.Windows[0];BRANCH}
 HELPER
 PUBLICSTART
}'''.replace('BRANCH',branch).replace('HELPER',helper).replace('PUBLICSTART','' if a.baseline else 'public static long Start(long raw,int pre,int factor){return TriggeredMeasurementStart(raw,pre,factor);} public static string Freq(double hz){return FormatMeasuredFrequency(hz);} public static string Duty(RunningMeasurements m,double hz){return FormatMeasuredDuty(m,hz);}')
env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
rt=Path(a.runtime_dir)
with tempfile.TemporaryDirectory(prefix='scope-trigger-meter-') as d:
 out=Path(d);(out/'Harness.cs').write_text(wrapper);(out/'Meter.cs').write_text(load(signals+'RunningMeasurements.cs'))
 (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 # Minimal data carrier, matching fields read by the extracted branch.
 (out/'Result.cs').write_text('namespace Enf.OcsFFT.Core.Signals {public class TriggeredCaptureResult {public bool Triggered; public long TriggerAbsoluteIndex; public int TriggerIndexInWindow; public double[][] Windows;}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),str(out/'Meter.cs'),str(out/'Result.cs'),str(out/'Harness.cs'),str(ROOT/'tools/ScopeTriggeredMeterProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
