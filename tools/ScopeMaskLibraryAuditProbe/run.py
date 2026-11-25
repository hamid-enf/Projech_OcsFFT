#!/usr/bin/env python3
"""Run real mask core and extracted panel handlers against baseline/current; fake controls, not WPF."""
import argparse, json, os, subprocess, sys, tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for n in ('dotnet','csc','runtime-dir'): p.add_argument('--'+n,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
def source(path):
 return subprocess.check_output(['git','show','8b2212d:'+path],cwd=root).decode('utf-8-sig') if a.baseline else (root/path).read_text(encoding='utf-8-sig')
base='OcsFFT_Solution/src/'
core=source(base+'OcsFFT.Core/Signals/MaskLibrary.cs');wave=source(base+'OcsFFT.Core/Signals/WaveformMask.cs');s=source(base+'OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
methods='\n'.join(extract_method(s,x) for x in ['private void OnMaskSegmentsChanged(', 'private void OnMaskChanged(', 'private void ParseMaskSegments(', 'private static bool TryParseEngineering('])
build=extract_method(s,'private void OnMaskLibBuild(')
if a.baseline:
 assert build.count('MaskLibrary.SquareMask(_activeSampleRate, freq,')==1 and build.count('MaskLibrary.TriangleMask(_activeSampleRate, freq,')==1 and build.count('MaskLibrary.SineMask(_activeSampleRate, freq,')==1
else:
 assert build.count('MaskLibrary.SquareMask(StaticWindowRateHz(), freq,')==1 and build.count('MaskLibrary.TriangleMask(StaticWindowRateHz(), freq,')==1 and build.count('MaskLibrary.SineMask(StaticWindowRateHz(), freq,')==1
print('library clock source:', 'active' if a.baseline else 'static owner', flush=True)
code=r'''using System; using System.Collections.Generic; using System.Globalization; using Enf.OcsFFT.Core.Signals;
class RoutedEventArgs:EventArgs{} class TextChangedEventArgs:RoutedEventArgs{}
class Box{public string Text="";public bool? IsChecked=true;} class Label{public string Text="";public object Foreground;} static class Brushes{public static object Gray=new object();}
class Policy{public void RetireVerdict(){}} class Combo{public int SelectedIndex;} class H {public Box MaskSegmentsBox=new Box(),MaskCheck=new Box();public Label MaskStatusText=new Label(); public List<MaskSegment> _maskSegments=new List<MaskSegment>();public bool _maskValid=true,_running,_triggerMode;public string _maskParseError;public int DisplayMode;public bool overlay=true;public string _maskCriteriaText;public int _maskCriteriaChannel=-1;public bool _maskCriteriaEnabled;public Policy _maskPolicy=new Policy();public Combo MaskChannelCombo=new Combo();public void Edit(string s){MaskSegmentsBox.Text=s;OnMaskSegmentsChanged(null,new TextChangedEventArgs());} void UpdateMaskParseStatus(){MaskStatusText.Text=_maskValid?"valid":"INVALID "+_maskParseError;} void DrawMaskOverlay(){if(_maskValid && MaskCheck.IsChecked==true)overlay=true;} void ClearMaskOverlay(string n){overlay=false;MaskStatusText.Text=n;} bool HasMaskWindow(){return false;} /*METHODS*/ }
class P {static void Check(bool x,string m){if(!x)throw new Exception(m);} static bool Refuses(Action a){try{a();return false;}catch(ArgumentException){return true;}}
static int Main(){
 var triangle=MaskLibrary.TriangleMask(100,1,1,1,0,0,5);var result=new WaveformMask(triangle).Evaluate(new double[]{1},100,0.25);
 bool squareRefuses=Refuses(()=>{var s=MaskLibrary.SquareMask(100,1,1,1,0,0,0.3);new WaveformMask(s);});
 bool squareBuildRefuses=Refuses(()=>MaskLibrary.SquareMask(100,1,1,1,0,0,0.3));
 int huge=-1;bool hugeRefuses=Refuses(()=>{huge=MaskLibrary.SineMask(100,1,1073741824,1,0,0,4).Count;});
 bool badRefuses=Refuses(()=>MaskLibrary.SineMask(100,1,1,1e308,0,1,4));
 var h=new H();h.Edit("0, 1, -1, 1\n0.5, 2, -1, 1");bool overlap=h._maskValid; h.Edit("bad");bool invalidOverlay=h.overlay;h.Edit("0, 1, -1, 1");h.DisplayMode=1;h.overlay=false;h.Edit("0, 2, -1, 1");bool xyOverlay=h.overlay; h.DisplayMode=0;h._running=true;h._triggerMode=false;h.overlay=false;h.Edit("0, 3, -1, 1");bool rollingOverlay=h.overlay;
 var stats=MaskRunStats.FromVerdicts(1,0);
 Console.WriteLine("triangle fails={0}, square build refuses={1} (engine refuses={2}), huge count={3} refused={4}, overflow refused={5}, overlap valid={6}, invalid overlay={7}, XY overlay={8}, rolling overlay={9}, upper={10}",result.FailCount,squareBuildRefuses,squareRefuses,huge,hugeRefuses,badRefuses,overlap,invalidOverlay,xyOverlay,rollingOverlay,stats.Upper3Sigma);
#if BASELINE
 Check(result.FailCount==1&&!squareBuildRefuses&&squareRefuses&&huge==0&&!hugeRefuses&&!badRefuses&&overlap&&invalidOverlay&&xyOverlay&&rollingOverlay&&stats.Upper3Sigma==3,"baseline witness");
#else
 Check(result.FailCount==0&&squareBuildRefuses&&hugeRefuses&&badRefuses&&!overlap&&!invalidOverlay&&!xyOverlay&&!rollingOverlay&&stats.Upper3Sigma==1,"fixed witness");
 Check(new WaveformMask(MaskLibrary.SquareMask(100,1,1,1,0,.05,.1)).SegmentCount==2,"square control");
 Check(Refuses(()=>MaskLibrary.SquareMask(100,1,1,1,0,0,.25)),"square zero-width boundary");
 Check(MaskLibrary.SineMask(100,1,1,1,0,0,4096).Count==4096,"segment limit control");
 Check(new WaveformMask(triangle).Evaluate(new double[]{-1},100,.75).FailCount==0,"triangle trough");
 h._running=false;h.DisplayMode=0;h.Edit("0, 1, -1, 1\n1, 2, -1, 1");Check(h._maskValid&&h.overlay,"touching control");
 Check(MaskRunStats.FromVerdicts(100,0).Upper3Sigma==.03,"rule of three control");
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-audit-') as d:
 out=Path(d)
 for n,text in [('P.cs',code),('MaskLibrary.cs',core),('WaveformMask.cs',wave)]: (out/n).write_text(text)
 (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/n) for n in ('P.cs','MaskLibrary.cs','WaveformMask.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
