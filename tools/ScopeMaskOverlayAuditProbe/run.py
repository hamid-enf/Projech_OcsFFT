#!/usr/bin/env python3
"""Mask overlay and trend isolation, actual extracted methods and fake chart."""
import argparse,json,os,subprocess,sys,tempfile,re
from pathlib import Path
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser();[p.add_argument('--'+x,required=True) for x in ('dotnet','csc','runtime-dir')];p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','7dfe0a5:'+path],cwd=R).decode('utf-8-sig') if a.baseline else (R/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,k) for k in ('private void DrawMaskOverlay(', 'private void ClearMaskOverlay(', 'private void DrawMaskBands(', 'private void DrawTrend('))
# Execute the exact clear statement sequence at triggered run start. The
# fake chart deliberately tracks only ownership, not WPF pixels.
start=s.index('ScopeChart.ClearAll();',s.index('private void StartTriggered(')) if 'private void StartTriggered(' in s else -1
assert start>=0
seq='ScopeChart.ClearAll();'
if not a.baseline:
 assert '_maskOverlaySignature = "";' in s[start:s.index('\n',s.index('\n',start)+1)]
 seq+='\n_maskOverlaySignature = "";'
code=r'''using System;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Charting.Views {public enum AxisTickStyle{Plain,Si}}
class Segment:MaskSegment{} class Box{public bool? IsChecked=true;public string Text="a";}class Combo{public int SelectedIndex;}class Label{public string Text;public object Foreground;}static class Brushes{public static object Gray;}
class Chart{public void SetAxisStyle(string a,string b,Enf.OcsFFT.Charting.Views.AxisTickStyle c,Enf.OcsFFT.Charting.Views.AxisTickStyle d){}public void SetAxisAutoRange(bool a,bool b){} public string[] lines=new string[7];public void SetParametricData(int i,double[] x,double[] y){lines[i]="line";}public void ClearLine(int i){lines[i]=null;}public void ClearAll(){Array.Clear(lines,0,lines.Length);}public void ClearPointMarkers(string s){}public void ClearRegionMarkers(){}public void SetRegionMarkers(double[] x,double[] y,string[] l){}}
class Ring{public double[] ToArray(){return new double[]{1,2};}}
class H{double MaskScreenOffset(int ch){return 0;}string DisplayDataUnit(int ch){return "V";}public bool _triggerMode;public Chart ScopeTrendChart=new Chart();public Label ScopeTrendTitle=new Label();const int MaskOverlayLine=2;public Box MaskCheck=new Box(),MaskSegmentsBox=new Box();public Combo MaskChannelCombo=new Combo();public Label MaskStatusText=new Label();public Chart ScopeChart=new Chart();public bool _maskValid=true;public string _maskOverlaySignature="";public List<MaskSegment> _maskSegments=new List<MaskSegment>{new MaskSegment{StartSeconds=0,EndSeconds=1,MinValue=-1,MaxValue=1}};public Ring[] _trendRing={new Ring()};int FirstEnabledChannel(){return 0;}double VdivOf(int c){return 1;}double PositionOf(int c){return 0;}public void Draw(){DrawMaskOverlay();}public void Trend(){DrawTrend();}public void ClearMask(){ClearMaskOverlay("off");}public void NewTrigger(){/*CLEAR*/}/*METHODS*/}
class P{static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}static int Main(){var h=new H();h.Draw();int maskLine=h.ScopeChart.lines[2]!=null?2:6;h.Trend();bool intact=h.ScopeChart.lines[maskLine]!=null && maskLine!=6;h.ClearMask();bool trendKept=h.ScopeChart.lines[6]!=null || h.ScopeTrendChart.lines[0]!=null;var x=new H();x.Draw();x.NewTrigger();x.Draw();bool redrawn=x.ScopeChart.lines[maskLine]!=null;Console.WriteLine("mask line={0}, coexists with trend={1}, trend survives mask off={2}, redraw after chart clear={3}",maskLine,intact,trendKept,redrawn);
#if BASELINE
Check(maskLine==6&&!intact&&!trendKept&&!redrawn,"baseline witness");
#else
Check(maskLine==2&&intact&&trendKept&&redrawn,"fixed witness");
#endif
return 0;}}
'''.replace('class Segment:MaskSegment{} ','').replace('/*CLEAR*/',seq).replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-overlay-') as d:
 o=Path(d);(o/'P.cs').write_text(code);(o/'W.cs').write_text((R/'OcsFFT_Solution/src/OcsFFT.Core/Signals/WaveformMask.cs').read_text(encoding='utf-8-sig'));(o/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}));cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(o/'probe.dll')]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(f) for f in rt.glob('*.dll')]+[str(o/'P.cs'),str(o/'W.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(o/'probe.dll')],env=env,check=True)
