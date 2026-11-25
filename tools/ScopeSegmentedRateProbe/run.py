#!/usr/bin/env python3
"""Real segmented collector and extracted App publisher/refusal; synthetic dispatcher, no WPF/device."""
import argparse,json,os,shutil,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','203022b:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
publish=extract_method(s,'private void PushSegmentHistory(');run=extract_method(s,'private bool RunSegmentedCapture(');start=extract_method(s,'private void StartTriggered(')
queue=extract_method(s,'private static double[] QueueTail(');guard=extract_method(s,'internal static bool HistoryCaptureMayPublish(');centre=extract_method(s,'private double TriggeredGroupCentreSeconds(')
assert 'new SegmentedCollector(trigger, pre, post, _segmentCount, 0, 0)' in run
assert 'windows[triggerChannel] = segment.Samples' in publish and 'DisplayTriggered(captured, true, producer' in publish
if a.baseline:
 assert 'SegmentedRateRefusal(' not in start
 refusal='';expose=''
else:
 refusal=extract_method(s,'internal static string SegmentedRateRefusal(')
 i=start.index('string segmentRateRefusal = SegmentedRateRefusal(');j=start.index('if (segmentRateRefusal != null)',i);k=start.index('// R593/C04 (the refusal',j)
 assert 'ConfigHint.Text = segmentRateRefusal;' in start[j:k] and 'StopRunDevice();' in start[j:k] and 'return;' in start[j:k]
 expose='public static string Refusal(bool s,int d){return SegmentedRateRefusal(s,d);}'
wrapper='''using System;using System.Collections.Generic;using System.Globalization;
using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Capture;
namespace Core {namespace Signals {public static class DecimationGeometry {public static int GroupSpan(int d,bool p){return Enf.OcsFFT.Core.Signals.DecimationGeometry.GroupSpan(d,p);}public static double GroupCenterOffsetSeconds(int s,double r){return Enf.OcsFFT.Core.Signals.DecimationGeometry.GroupCenterOffsetSeconds(s,r);}}}}
public class ScopeTapProducer {} public class DispatcherStub {public void BeginInvoke(Action a){a();}}
public class SegmentHarness {
 private ISampleSource[] _sources; private int _segmentCount=1,_triggerGeneration=1,_historyRetireBeforeGeneration=0,_decimFactor;
 private double _activeSampleRate;private HistoryStore _history=new HistoryStore(8);private object _historySidecarGate=new object();
 private Dictionary<int,int[]> _historyChannelMap=new Dictionary<int,int[]>();private Dictionary<int,int> _historyTriggerOffsets=new Dictionary<int,int>();private Dictionary<int,double> _historyGroupCenters=new Dictionary<int,double>();
 private DispatcherStub Dispatcher=new DispatcherStub(); public double DisplayRate; public int Count;
 public SegmentHarness(ISampleSource src,double active,int factor){_sources=new[]{src};_activeSampleRate=active;_decimFactor=factor;}
 public double HistoryRate {get{return _history.MostRecent.SampleRateHz;}}public double Center{get{return _historyGroupCenters[_history.MostRecent.Id];}}
 private static string TriggerFamilyName(int t){return "edge";} private ChannelFrontEndState[] ApplyChannelFrontEnd(TriggeredCaptureResult r,int d,out long epoch){epoch=1;return null;}
 private void DisplayTriggered(TriggeredCaptureResult r,bool x,ScopeTapProducer p,ChannelFrontEndState[] f,long e){DisplayRate=_activeSampleRate;Count=r.Windows[0].Length;}
 private void RefreshHistoryList(){} private void HandleTriggeredDisplayError(Exception e,int g,string p){throw e;}
 public void Publish(SegmentedCollector c){PushSegmentHistory(c,new Queue<double>[1],0,1,null,0,0);}
 PUBLISH
 QUEUE
 GUARD
 CENTRE
 REFUSAL
 EXPOSE
}'''.replace('PUBLISH',publish).replace('QUEUE',queue).replace('GUARD',guard).replace('CENTRE',centre).replace('REFUSAL',refusal).replace('EXPOSE',expose)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-segment-rate-') as d:
 out=Path(d);(out/'Harness.cs').write_text(wrapper);shutil.copyfile(core,out/core.name)
 (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeSegmentedRateProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
