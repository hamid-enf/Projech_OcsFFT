#!/usr/bin/env python3
"""Execute actual Ref A, readout and sinc-selection handlers with simulated controls; not WPF."""
import argparse,os,subprocess,tempfile,sys,shutil,re
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','73a60a6:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
chart=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
render=extract_method(chart,'public void RenderStreamWindow(')
assert render.count('sincFactor')==2 and len(re.findall(r'\b_lineSincFactor\b',chart))==3, 're-evaluate native sinc: field may no longer be write-only'
assert 'LoadHistoryEntry' in s and '_frozenPre[ch] = result.Triggered' in s and 'OnMemoryChanged' in s
if not a.baseline:
 assert 'IsEnabled="False" ToolTip="Unavailable: the native chart does not implement sinc reconstruction."' in (ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void OnRefACycle(', 'private void DrawRefA()', 'private void OnSincChanged(', 'private static string FormatCursorVolts(', 'private static string FormatCursorSeconds(', 'private static string FormatCursorDivisions(', 'private static string FormatValue('))
if not a.baseline: methods+='\n'+extract_method(s,'private bool TryCopyContinuousDeepTail(')+'\n'+extract_method(s,'private void DrawRefAValues(')
code=r'''using System;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Units;
class RoutedEventArgs{} class SelectionChangedEventArgs{} class TextBlock{public string Text;} class Button{public object Content;} class Combo{public int SelectedIndex;}
class Chart {public double[] data; public bool TryGetDrawnWindow(int ch,out double latest,out double span){latest=1;span=1;return true;}public void ClearLine(int ch){data=null;} public void SetParametricData(int ch,double[] x,double[] y){data=(double[])y.Clone();}}
class Harness {public bool _displayHold,IsChartRenderMuted=true;public int DisplayMode;
 public double[] _refA,_refAxScratch,_refALiveScratch,_refADiffScratch,_refAPlotScratch;public int _refACh,_refAState,_refAPre;public double _refARateHz,_refAGroupCenterSeconds,_displayGroupCenterSeconds;
 public bool _triggerMode=true,_refAFromWindow,_refAExpired,_trendOn;public AcquireMode _refAAcqMode,_acquireMode;
 public double[][] _deepWindow={null};public double[] _chanSkew={0};public int[] _frozenPre={25},_frozenDrawnStart={0}; public ScopeAcquisition.DeepRing[] _deepBuffer={new ScopeAcquisition.DeepRing(200)};public int _displayWindowSamples=100;public object _deepContinuityGate=new object();public long[] _deepFedTotalR65={0},_deepDroppedSeamR65={-1};public Queue<long>[] _deepSeamsR65={new Queue<long>()};
 public Chart ScopeChart=new Chart();public TextBlock DisplayHint=new TextBlock();public Button RefAButton=new Button(),TrendButton=new Button();public Combo SincCombo=new Combo();public int _sincFactor;
 double VdivOf(int ch){return 1;}double PositionOf(int ch){return 0;}double XPosSeconds(int ch){return 0;}int FirstEnabledChannel(){return 0;}double StaticWindowRateHz(){return 100;}double MeasurementRateHz(){return 100;}string FormatRate(double x){return x.ToString(CultureInfo.InvariantCulture);}
 public void Store(){OnRefACycle(null,null);}public void Draw(){DrawRefA();}public void Sinc(int x){SincCombo.SelectedIndex=x;OnSincChanged(null,null);} public void Feed(int n){_deepBuffer[0].AddRange(new double[n]);_deepFedTotalR65[0]+=n;}
 public static string Voltage(double x){return FormatCursorVolts(x);} public static string Seconds(double x){return FormatCursorSeconds(x);}public static string Divisions(double x){return FormatCursorDivisions(x);}
 public static string Meter(double x){
#if BASELINE
 return FormatValue(x);
#else
 return FormatValue(x,"A");
#endif
 }
/*METHODS*/ }
class Program {static int Main(){
 var r=new Harness();r._deepWindow[0]=new double[100];for(int i=0;i<100;i++)r._deepWindow[0][i]=i-25;r.Store();r.Store();r.Draw();if(r.ScopeChart.data==null)return 2;r._frozenPre[0]=30;for(int i=0;i<100;i++)r._deepWindow[0][i]=i-30;r.Draw();Console.WriteLine("equal-length same trigger-aligned ramp after pre change: difference drawn={0}, first={1}",r.ScopeChart.data!=null,r.ScopeChart.data==null?0:r.ScopeChart.data[0]);
 var q=new Harness();q._triggerMode=false;q.Feed(100);q.Store();q.Store();q.Draw();if(q.ScopeChart.data==null)return 3;q._deepBuffer[0].Clear();q.Feed(10);q.Draw();Console.WriteLine("shorter rolling tail leaves old diff line={0}",q.ScopeChart.data!=null);
 var x=new Harness();x.Sinc(2);Console.WriteLine("sinc x4: factor={0}, selector={1}, label={2}",x._sincFactor,x.SincCombo.SelectedIndex,x.DisplayHint.Text);
 string v=Harness.Voltage(.0001),t=Harness.Seconds(1e-11),d=Harness.Divisions(.0001),m=Harness.Meter(.00001);Console.WriteLine("cursor volts={0}, dt={1}, divisions={2}, quick meter={3}",v,t,d,m);
#if BASELINE
 if(r.ScopeChart.data==null||r.ScopeChart.data[0]!=-5||q.ScopeChart.data==null||x._sincFactor!=4||!x.DisplayHint.Text.Contains("reconstruction")||v!="0.000 V"||t!="0.0 ns"||d!="0.000 div"||m!="0.0000")return 1;
#else
 if(r.ScopeChart.data!=null||q.ScopeChart.data!=null||x._sincFactor!=0||x.SincCombo.SelectedIndex!=0||!x.DisplayHint.Text.Contains("unavailable")||v=="0.000 V"||t=="0.0 ns"||d=="0.000 div"||!m.Contains("A"))return 1;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-reference-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
