#!/usr/bin/env python3
"""Source-wiring audit plus executable retained-grid and math examples, not WPF."""
import argparse,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','3d838d0:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
retained=extract_method(s,'internal static double RetainedTriggeredGridRate(')
expected={'private void DrawZoom(':'double fs = StaticWindowRateHz();','private void StartSearchScan(':'double fs = StaticWindowRateHz();','private void OnRefACycle(':'_refARateHz = StaticWindowRateHz();','private void DrawRefA(':'liveFromWindow ? StaticWindowRateHz()','private void DrawMask(bool':'mask.Evaluate(window, StaticWindowRateHz(), _lastWindowT0)','private string SaveMaskFailCapture(':'SampleRateHz = StaticWindowRateHz(),','private void DrawMath()':'ScopeChart.SetLineData(5, mathView, StaticWindowRateHz(),','private void OnDeepMeasure(':'fs = StaticWindowRateHz();'}
for sig,text in expected.items():
 m=extract_method(s,sig)
 if a.baseline:assert text not in m,sig
 else:assert text in m,sig
math=extract_method(s,'private void DrawMath()');scan=extract_method(s,'private void StartSearchScan(');auto=extract_method(s,'private void AutoSweep(')
if a.baseline:
 assert 'referencedChannels > 1 && !_quickPhaseVerifiedWirePair' not in math
 assert 'if (!_quickPhaseVerifiedWirePair)' not in scan and '_quickPhaseVerifiedWirePair = false;' not in auto
 print('PASS baseline source applies raw clock and permits unverified two-channel math and setup/hold search')
else:
 assert 'referencedChannels > 1 && !_quickPhaseVerifiedWirePair' in math
 assert 'if (!_quickPhaseVerifiedWirePair)' in scan and '_quickPhaseVerifiedWirePair = false;' in auto
 print('PASS static consumers use record rate; AUTO pairing is retired before multi-channel math and setup/hold')
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-static-clock-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text('using System;using System.Collections.Generic;using Enf.OcsFFT.Core.Signals;class P {\n'+retained+'\nstatic int Main(){double raw=1000, recorded=500;double r=RetainedTriggeredGridRate(recorded,raw);double freq=50, periods=4, samples=periods*recorded/freq; Console.WriteLine("AUTO observed rate={0}, raw={1}, interpreting same {2} samples: {3} Hz vs {4} Hz",r,raw,samples,periods*raw/samples,periods*r/samples);var channels=new Dictionary<string,double[]> {{"CH1",new double[]{0,1,0,-1}},{"CH2",new double[]{1,0,-1,0}}}; var diff=MathEngine.Evaluate("CH1-CH2",channels,4);Console.WriteLine("unpaired same signal offset by one sample: CH1-CH2 begins {0}, true coincident difference is 0",diff[0]);return r==500&&periods*raw/samples==100&&periods*r/samples==50&&diff[0]==-1?0:1;}}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
