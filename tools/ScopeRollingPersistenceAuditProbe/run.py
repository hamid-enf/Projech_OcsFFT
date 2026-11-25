#!/usr/bin/env python3
"""Baseline/current extracted rolling persistence + clock with real Core rings and map.

Controls, scheduler, logging and the configured sample rate are simulated.
A deterministic barrier is inserted just after the real append selects a ring.
"""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53c1270:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void AppendPersistCarry(', 'private void EnsurePersistRings(', 'private void RenderPersistenceRolling('))
methods=methods.replace('var ring = _persistRings[ch];\n            if (ring != null)', 'var ring = _persistRings[ch];\n            BarrierPause();\n            if (ring != null)') if a.baseline else methods.replace('var ring = _persistRings[ch];\n                if (ring != null)', 'var ring = _persistRings[ch];\n                BarrierPause();\n                if (ring != null)')
assert 'BarrierPause();' in methods
if not a.baseline:methods+='\n'+extract_method(s,'private void RefreshRollingDisplayWindow()')
code=r'''using System;using System.Globalization;using System.Threading;using System.Threading.Tasks;using Enf.OcsFFT.Core.Signals;
static class ChannelCatalog{public const int AnalogInputCount=2;}static class Log{public static void Warn(string s){}}static class MonoClock{public static long Ticks=1;public static bool DueSince(long t,double s){return true;}}
class H{public ScopeAcquisition.DeepRing[] _persistRings;public int _persistRingCap,_displayWindowSamples=4,_pointsPerTick=1,_persistWindowScratchCap;public object _persistRingGate=new object();public object[] _sources={new object(),new object()};public bool[] _chanVisible={true,true};public bool _triggerMode=true;public double[] _persistWindowScratch;public long _persistPaintedCount,_persistDroppedWindows,_persistDropWarnTicks;public double _activeSampleRate=1000,acquiredRate=500,span,_persistRollingRateHz;public int DisplayMode=2;public PersistenceMap map=new PersistenceMap(4,4,-1,1);public ManualResetEventSlim entered=new ManualResetEventSlim(),release=new ManualResetEventSlim();public bool pause;
 void BarrierPause(){if(pause){entered.Set();if(!release.Wait(5000))throw new Exception("barrier timeout");}}PersistenceMap EnsurePersistence(){return map;}double DecayFactorFromCombo(){return 1;}void RenderPersistenceHeatmap(double x,double s){span=s;}double MeasurementRateHz(){return acquiredRate;}long WindowSamples(double rate){return (long)rate;}void ResetPersistenceBuffers(){lock(_persistRingGate){if(_persistRings!=null)foreach(var r in _persistRings)r.Clear();}map.Clear();}
 public void Add(int ch,double[] v){AppendPersistCarry(ch,v);}public void Render(){RenderPersistenceRolling();}public void Refresh(){/*REFRESH*/}public void Rebuild(){lock(_persistRingGate){_pointsPerTick=10000;EnsurePersistRings();}}/*METHODS*/}
class P{static int Main(){var h=new H();h.Add(0,new[]{0.0,0,0,0});h.Render();Console.WriteLine("CH1 samples with stalled CH2: hits={0}",h.map.TotalHits);
#if BASELINE
 if(h.map.TotalHits!=0)return 1;
#else
 if(h.map.TotalHits!=4)return 1;
#endif
 var t=new H();t._displayWindowSamples=1000;t.Refresh();Console.WriteLine("raw rate=1000 acquired=500, one second window samples={0}",t._displayWindowSamples);
#if BASELINE
 if(t._displayWindowSamples!=1000)return 2;
#else
 if(t._displayWindowSamples!=500)return 2;
#endif
 var q=new H();q.Add(0,new[]{0.0});q.pause=true;Task worker=Task.Run(()=>q.Add(0,new[]{1.0}));if(!q.entered.Wait(3000))return 3;var ready=new ManualResetEventSlim();var done=new ManualResetEventSlim();Task rebuild=Task.Run(()=>{ready.Set();q.Rebuild();done.Set();});if(!ready.Wait(3000))return 4;bool early=done.Wait(300);q.release.Set();if(!Task.WaitAll(new[]{worker,rebuild},5000))return 5;int count=q._persistRings[0].Count;Console.WriteLine("rebuild passes paused append={0}; retained samples={1}",early,count);
#if BASELINE
 if(!early||count!=1)return 6;
#else
 if(early||count!=2)return 6;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods).replace('/*REFRESH*/','' if a.baseline else 'RefreshRollingDisplayWindow();')
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-persist-rolling-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
