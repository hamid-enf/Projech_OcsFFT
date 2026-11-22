#!/usr/bin/env python3
"""Execute the real extracted live/triggered Zoom handler with fake controls and real Core ring; not WPF."""
import argparse,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','73a60a6:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void DrawZoom()', 'private bool TryGetGateSeconds(double', 'private bool MeterTailIsContinuous('))
code=r'''using System;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;
class Check {public bool? IsChecked;} class Chart {public double[] data;public double rate;public void ClearAll(){data=null;}public void SetLineData(int c,double[] y,double fs,double t,int p){data=(double[])y.Clone();rate=fs;}}
class P {
 public bool _running=true,_triggerMode=true,_cursorOffsetsValid=false; public int DisplayMode=0;
 public object _loadedCapture;public Check[] _enable={new Check{IsChecked=true}};public Check CursorsVerticalCheck=new Check{IsChecked=true};
 public double _activeSampleRate=100,_lastWindowT0=-.5,_lastWindowSpanSeconds=1,_cursorTimeA=-.3,_cursorTimeB=-.2,_cursorOffsetA=.8,_cursorOffsetB=.6,_displayGroupCenterSeconds=0;
 public double[][] _deepWindow={null};public int[] _frozenPre={50},_frozenDrawnStart={0};public double[] _chanSkew={0};
 public ScopeAcquisition.DeepRing[] _deepBuffer={new ScopeAcquisition.DeepRing(1000)};public long[] _deepFedTotalR65={0},_deepDroppedSeamR65={-1};public Queue<long>[] _deepSeamsR65={new Queue<long>()}; public object _deepContinuityGate=new object();
 public double[] _zoomScratch; public string _zoomTraceNote; public Chart ScopeZoomChart=new Chart();public double xpos=0; const int MaxWindowSamples=2000000;
 int FirstEnabledChannel(){return 0;}void DrawFileZoom(int i){}void UpdateTraceNotices(){} double StaticWindowRateHz(){return 100;}double MeasurementRateHz(){return 100;}double XPosSeconds(int i){return xpos;} double[] Transform(int i,double[] x){return x;}
 public void Feed(int n,bool seam){double[] x=Values(n);if(seam)_deepSeamsR65[0].Enqueue(_deepFedTotalR65[0]);_deepBuffer[0].AddRange(x);_deepFedTotalR65[0]+=n;}
 public static double[] Values(int n){double[] x=new double[n];for(int i=0;i<n;i++)x[i]=i;return x;}
 public void Run(){DrawZoom();}
/*METHODS*/
 static int Main(){
 int gi0,gi1; MeasurementMath.GateWindow(100,100,-.3-(-.4),-.2-(-.4),out gi0,out gi1);Console.WriteLine("rounded cursor gate indices={0}..{1}",gi0,gi1);
 int fractional0,fractional1;MeasurementMath.GateWindow(100,100,.101,.199,out fractional0,out fractional1);if(fractional0!=11||fractional1!=19)return 8;
 int zero0,zero1;MeasurementMath.GateWindow(1,2,1e-16,1.1,out zero0,out zero1);if(zero0!=1||zero1!=1)return 9;
 var shorty=new P();shorty._deepWindow[0]=Values(20);shorty.CursorsVerticalCheck.IsChecked=false;shorty.Run();Console.WriteLine("short trigger zoom length={0}",shorty.ScopeZoomChart.data==null?0:shorty.ScopeZoomChart.data.Length);
 var stale=new P();stale._deepWindow[0]=Values(100);stale._cursorOffsetsValid=true;stale.Run();Console.WriteLine("trigger A/B with stale rolling offsets starts={0} count={1}",stale.ScopeZoomChart.data==null?-1:stale.ScopeZoomChart.data[0],stale.ScopeZoomChart.data==null?0:stale.ScopeZoomChart.data.Length);
 var shifted=new P();shifted._deepWindow[0]=Values(100);shifted.xpos=.1;shifted.Run();Console.WriteLine("trigger A/B with +.1 s X position starts={0}",shifted.ScopeZoomChart.data==null?-1:shifted.ScopeZoomChart.data[0]);
 var missing=new P();missing.Feed(100,false);missing.Run();Console.WriteLine("missing trigger window falls back to old ring={0}",missing.ScopeZoomChart.data!=null);
 var xy=new P();xy.DisplayMode=1;xy._deepWindow[0]=Values(100);xy.Run();Console.WriteLine("XY mode still draws Y-T zoom={0}",xy.ScopeZoomChart.data!=null);
 var g=new P();g._triggerMode=false;g.CursorsVerticalCheck.IsChecked=false;g.Feed(50,false);g.Feed(50,true);g.Run();Console.WriteLine("zoom crossing known ring seam draws={0}",g.ScopeZoomChart.data!=null);
 var continuous=new P();continuous._triggerMode=false;continuous.CursorsVerticalCheck.IsChecked=false;continuous.Feed(100,false);continuous.Run();if(continuous.ScopeZoomChart.data==null||continuous.ScopeZoomChart.data.Length!=32)return 10;
#if BASELINE
 if(gi0!=11||gi1!=20)return 4;
 if(shorty.ScopeZoomChart.data!=null||stale.ScopeZoomChart.data==null||Math.Abs(stale.ScopeZoomChart.data[0]-20)>1e-9||Math.Abs(shifted.ScopeZoomChart.data[0]-20)>1e-9||missing.ScopeZoomChart.data==null||xy.ScopeZoomChart.data==null||g.ScopeZoomChart.data==null)return 1;
#else
 if(gi0!=10||gi1!=20)return 4;
 if(shorty.ScopeZoomChart.data==null||shorty.ScopeZoomChart.data.Length!=20||stale.ScopeZoomChart.data==null||stale.ScopeZoomChart.data[0]!=20||stale.ScopeZoomChart.data.Length!=11||shifted.ScopeZoomChart.data==null||shifted.ScopeZoomChart.data[0]!=10||missing.ScopeZoomChart.data!=null||xy.ScopeZoomChart.data!=null||g.ScopeZoomChart.data!=null)return 1;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-zoom-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
