#!/usr/bin/env python3
"""Run extracted app history writer with real decimator, Core history and frequency math; no WPF/device."""
import argparse,json,os,shutil,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','203022b:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
method=extract_method(s,'private void PushCaptureHistory(');guard=extract_method(s,'internal static bool HistoryCaptureMayPublish(');centre=extract_method(s,'private double TriggeredGroupCentreSeconds(')
collect=extract_method(s,'private bool CollectTriggeredWindows(');load=extract_method(s,'private void LoadHistoryEntry(')
assert 'TriggeredDecimation.DecimateResult(result, capDecim)' in collect
assert '_activeSampleRate = entry.SampleRateHz;' in load and 'DisplayTriggered(result, false, null, null, -1L)' in load
if a.baseline:
 assert 'PushCaptureHistory(captured, triggerChannel, triggerType, generation)' in collect
 call='PushCaptureHistory(r,0,0,generation)'
else:
 assert 'PushCaptureHistory(captured, triggerChannel, triggerType, generation, capDecim)' in collect
 call='PushCaptureHistory(r,0,0,generation,factor)'
wrapper='''using System;using System.Collections.Generic;using System.Globalization;
using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Capture;
namespace Core {namespace Signals {public static class DecimationGeometry {public static int GroupSpan(int d,bool p){return Enf.OcsFFT.Core.Signals.DecimationGeometry.GroupSpan(d,p);}public static double GroupCenterOffsetSeconds(int s,double r){return Enf.OcsFFT.Core.Signals.DecimationGeometry.GroupCenterOffsetSeconds(s,r);}}}}
public class HistoryHarness {
 private ISampleSource[] _sources; private HistoryStore _history=new HistoryStore(8); private int _decimFactor; private double _activeSampleRate;
 private readonly object _historySidecarGate=new object(); private int _historyRetireBeforeGeneration;
 private Dictionary<int,int[]> _historyChannelMap=new Dictionary<int,int[]>();
 private Dictionary<int,int> _historyTriggerOffsets=new Dictionary<int,int>();
 private Dictionary<int,double> _historyGroupCenters=new Dictionary<int,double>();
 public HistoryHarness(ISampleSource s){_sources=new[]{s};} public int Count{get{return _history.Count;}}
 public HistoryEntry Latest{get{return _history.MostRecent;}} public int RetireBefore{set{_historyRetireBeforeGeneration=value;}}
 public int Offset(int id){return _historyTriggerOffsets[id];} public double Center(int id){return _historyGroupCenters[id];}
 private static string TriggerFamilyName(int t){return "edge";}
 public void Push(TriggeredCaptureResult r,int factor,int generation){_decimFactor=factor;_activeSampleRate=_sources[0].SampleRateHz/Math.Max(1,factor);CALL;}
 METHOD
 GUARD
 CENTRE
}'''.replace('CALL',call).replace('METHOD',method).replace('GUARD',guard).replace('CENTRE',centre)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-history-clock-') as d:
 out=Path(d);(out/'Harness.cs').write_text(wrapper);shutil.copyfile(core,out/core.name)
 (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeTriggerHistoryClockProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
