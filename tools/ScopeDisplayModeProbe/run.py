#!/usr/bin/env python3
"""Extract actual display-mode handler, fake controls and redraw, no WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','0d9d15b:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig');method=extract_method(s,'private void OnDisplayModeChanged(')+'\n'+extract_method(s,'private double[] Transform(int ch, double[] raw, double[][] scratch, double vdiv, double position)')
code=r'''using System;using Enf.OcsFFT.Core;using Enf.OcsFFT.Core.Diagnostics;
namespace Core {public static class Log{public static void Info(string s){}}} enum AxisTickStyle{Si,Plain} enum Visibility{Visible,Collapsed}
class SelectionChangedEventArgs:EventArgs{} class Check{public bool? IsChecked;public bool IsEnabled;}class Combo{public int SelectedIndex;public Visibility Visibility;public bool IsEnabled;}class Text{public string TextValue;public string Text{get{return TextValue;}set{TextValue=value;}}}class Host{public bool IsFloating;public void Redock(){}}
class Chart{public bool line=true;public bool autoX;public Visibility Visibility;public double lo,hi;public string xTitle,yTitle;public void ClearAll(){line=false;}public void SetAxisStyle(string a,string b,AxisTickStyle c,AxisTickStyle d){xTitle=a;yTitle=b;}public void SetCursors(bool a,bool b,int c,int d,int e,int f){}public void SetAxisAutoRange(bool x,bool y){autoX=x;}public void SetXRange(double a,double b){lo=a;hi=b;}public void RestartStreamKeepingSeries(int n){}}
class Heatmap{public Visibility Visibility;public void SetAxisTitles(string x,string y){}}
class Harness{public string _maskOverlaySignature="";public Chart ScopeChart=new Chart();public Heatmap ScopeHeatmap=new Heatmap();public Combo DisplayCombo=new Combo(),XyXCombo=new Combo(),XyYCombo=new Combo(),PersistDecayCombo=new Combo();public Check MaskCheck=new Check(),CursorsVerticalCheck=new Check(),CursorsHorizontalCheck=new Check();public Host WaveformHost=new Host();public Text ConfigHint=new Text(),CursorReadoutText=new Text();public bool _hideChartRender,_running,_triggerMode=true,_displayHold,_cursorOffsetsValid;public int _heldDisplayMode,_heldXyX,_heldXyY,_heldPersistenceDecay;public bool _restoringHeldDisplaySelectors,_restoringFileDisplayMode;public object _loadedCapture,_deepBuffer;public long _xyLastPaintTick;public int _displayWindowSamples;public double _activeSampleRate=1000,_lastWindowT0=-.05,_lastWindowSpanSeconds=.1;public int redraw;bool IsChartRenderMuted{get{return _hideChartRender;}}int DisplayMode{get{return DisplayCombo.SelectedIndex;}}
 public string _rollingFrozenTraceNote;void UpdateTraceNotices(){}void InvalidateSearchForNewWindow(){}void ClearMaskOverlay(string s){}void DrawMaskOverlay(){}void ApplyCursors(){}void ResetDisplayBuffers(){}void ResetPersistenceBuffers(){}void RedrawTriggeredPersistence(){}long WindowSamples(double f){return 100;}void EnsureRollingRetention(){}int RollingMirrorTarget(){return 100;}void ApplyGraticule(){ScopeChart.SetAxisAutoRange(false,false);}void RefreshFileZoom(){}void RedrawFrozenRecord(){}void RedrawTriggeredVertical(){redraw++;ScopeChart.line=true;}void RedrawTriggeredXy(){}public void Change(int n){DisplayCombo.SelectedIndex=n;OnDisplayModeChanged(null,null);}public double TransformValue(double v){return Transform(0,new[]{v},new double[1][],.5,0)[0];}/*METHOD*/ }
class Program {static int Main(){var h=new Harness();h.Change(1);if(h.ScopeChart.line||!h.ScopeChart.autoX)return 1;Console.WriteLine("XY 1 V at 0.5 V/div => plotted {0}, axes {1}/{2}",h.TransformValue(1),h.ScopeChart.xTitle,h.ScopeChart.yTitle);
#if BASELINE
 if(h.TransformValue(1)!=2||h.ScopeChart.xTitle!="X (V)")return 5;
#else
 if(h.TransformValue(1)!=2||h.ScopeChart.xTitle!="X (div)"||h.ScopeChart.yTitle!="Y (div)")return 5;
#endif
 h.Change(0);Console.WriteLine("stopped triggered record: XY to YT => line={0}, autoX={1}, redraw={2}, range={3}..{4}",h.ScopeChart.line,h.ScopeChart.autoX,h.redraw,h.ScopeChart.lo,h.ScopeChart.hi);
#if BASELINE
 if(h.ScopeChart.line||!h.ScopeChart.autoX||h.redraw!=0)return 2;
#else
 if(!h.ScopeChart.line||h.ScopeChart.autoX||h.redraw!=1||Math.Abs(h.ScopeChart.lo+.05)>1e-10||Math.Abs(h.ScopeChart.hi-.05)>1e-10)return 2;
 var held=new Harness{_displayHold=true};held.Change(1);held.Change(0);if(held.redraw!=0)return 3;var running=new Harness{_running=true};running.Change(1);running.Change(0);if(running.redraw!=1)return 4;var muted=new Harness{_hideChartRender=true};muted.Change(1);muted.Change(0);if(muted.redraw!=0)return 6;var file=new Harness{_loadedCapture=new object()};file.Change(1);file.Change(0);if(file.redraw!=0)return 7;
#endif
 return 0;}}
'''.replace('/*METHOD*/',method).replace('class Text{public string TextValue;public string Text{get{return TextValue;}set{TextValue=value;}}}', 'class TextBlock{public string Text;}').replace('public Text ConfigHint=new Text(),CursorReadoutText=new Text();','public TextBlock ConfigHint=new TextBlock(),CursorReadoutText=new TextBlock();')
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-display-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
