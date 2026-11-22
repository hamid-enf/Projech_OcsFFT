#!/usr/bin/env python3
"""Execute extracted frozen rolling redraw branch on real Core rings/ledgers."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53c1270:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
m=extract_method(s,'private void RedrawFrozenRecord()');branch=m[m.index('            // the rolling freeze:'):m.rfind('}')];helper=extract_method(s,'private bool TrySnapshotDeep(')
code=r'''using System;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Capture;
namespace Enf.OcsFFT.App.Controls{static class NativeScopeChart{public const int MirrorMaxCapacity=10000;}}static class KnobFormat{public static string Engineering(double v,string s){return v.ToString()+s;}}
class Profile{public int ScopeMaxPointsPerRender=1000;}class Box{public string Text;}class Chart{public double[] data;public void ClearLine(int c){data=null;}public void SetLineData(int c,double[] y,double r,double t,int max){data=(double[])y.Clone();}public void SetXRange(double a,double b){}}
class H{public ScopeAcquisition.DeepRing[] _deepBuffer={new ScopeAcquisition.DeepRing(1000)};public long[] _deepFedTotalR65={0},_deepDroppedSeamR65={-1};public Queue<long>[] _deepSeamsR65={new Queue<long>()};public object _deepContinuityGate=new object();public object[] _sources={new object()};public double[][] _deepWindow=new double[1][];public bool[] _chanVisible={true};public bool _deepWindowFullRate,_cursorOffsetsValid;public double _lastWindowT0,_lastWindowSpanSeconds,TimebaseSeconds=.1;public string _refTriggerNote,_rollingFrozenTraceNote;void UpdateTraceNotices(){}public Chart ScopeChart=new Chart();public Box ConfigHint=new Box();public Profile _profile=new Profile();double MeasurementRateHz(){return 100;}long WindowSamples(double r){return 100;}double[] Transform(int ch,double[] x){return x;}double XPosSeconds(int ch){return 0;}void DrawMath(){}void InvalidateSearchForNewWindow(){}void UpdateCursorReadout(){}void DrawReference(){}void RefreshOrInvalidateSearchForNewWindow(bool b){}
 public void Add(int n,bool seam){if(seam)_deepSeamsR65[0].Enqueue(_deepFedTotalR65[0]);var v=new double[n];for(int i=0;i<n;i++)v[i]=i;_deepBuffer[0].AddRange(v);_deepFedTotalR65[0]+=n;}public void Run(){/*BRANCH*/}/*HELPER*/}
class P{static int Main(){var h=new H();h.Add(50,false);h.Add(50,true);h.Run();Console.WriteLine("stopped rolling trace across known seam is drawn={0}",h.ScopeChart.data!=null);
#if BASELINE
 if(h.ScopeChart.data==null)return 1;
#else
 if(h.ScopeChart.data!=null||h._deepWindow[0]!=null||!h.ConfigHint.Text.Contains("withheld"))return 1;
#endif
 var ok=new H();ok.Add(100,false);ok.Run();if(ok.ScopeChart.data==null||ok.ScopeChart.data.Length!=100)return 2;
 return 0;}}
'''.replace('/*BRANCH*/',branch).replace('/*HELPER*/',helper)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-frozen-rolling-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
