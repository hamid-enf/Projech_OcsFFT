#!/usr/bin/env python3
"""Execute extracted mode, retained X-Y and capture branches; fake chart, no WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';phase='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.QuickPhase.cs'
def src(path):return subprocess.check_output(['git','show','53aee46:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
s=src(path);methods='\n'.join(extract_method(s,x) for x in ('private void OnDisplayModeChanged(', 'private void RefreshVerticalIfIdle(', 'private double[] Transform(int ch, double[] raw, double[][] scratch, double vdiv, double position)', 'private static double[] TrimTo('))
if not a.baseline:methods+='\n'+extract_method(s,'private void RedrawTriggeredXy()')+'\n'+extract_method(src(phase),'internal static bool QuickPhaseStaticGridAligned(')
display=extract_method(s,'private void DisplayTriggered(')
if a.baseline:
 capture=display[display.index('else if (display == 1 && xyX != null'):display.index('else if (display == 2 && persistWindows.Count > 0)')].replace('else if (display == 1 && xyX != null && xyY != null)','if (display == 1 && xyX != null && xyY != null)',1)
else:
 assert 'else if (display == 1 && !IsChartRenderMuted && !_displayHold)' in display and 'RedrawTriggeredXy();' in display
 capture='if (display == 1 && !IsChartRenderMuted && !_displayHold) RedrawTriggeredXy();'
code=r'''using System;using Enf.OcsFFT.Core;using Enf.OcsFFT.Core.Diagnostics;using Enf.OcsFFT.Core.Signals;
namespace Core{class Log{public static void Info(string s){}}}enum AxisTickStyle{Si,Plain}enum Visibility{Visible,Collapsed}class SelectionChangedEventArgs:EventArgs{}class TextBlock{public string Text;}class Combo{public int SelectedIndex;public Visibility Visibility;public bool IsEnabled;}class Check{public bool? IsChecked;public bool IsEnabled;}class Host{public bool IsFloating;public void Redock(){}}class Profile{public int ScopeMaxPointsPerRender=100;}
class Chart{public double[] x,y;public bool line;public bool auto;public Visibility Visibility;public void SetParametricData(int i,double[] a,double[] b){x=a;y=b;line=true;}public void ClearLine(int i){line=false;x=y=null;}public void ClearAll(){line=false;x=y=null;}public void SetAxisStyle(string a,string b,AxisTickStyle c,AxisTickStyle d){}public void SetCursors(bool a,bool b,int c,int d,int e,int f){}public void SetAxisAutoRange(bool x,bool y){auto=x;}public void SetXRange(double x,double y){}public void RestartStreamKeepingSeries(int n){}}
class Heat{public Visibility Visibility;public void SetAxisTitles(string x,string y){}}
class Harness{public string _maskOverlaySignature="";public Chart ScopeChart=new Chart();public Heat ScopeHeatmap=new Heat();public Combo DisplayCombo=new Combo(),XyXCombo=new Combo(),XyYCombo=new Combo(),PersistDecayCombo=new Combo();public Check MaskCheck=new Check(),CursorsVerticalCheck=new Check(),CursorsHorizontalCheck=new Check();public TextBlock ConfigHint=new TextBlock(),CursorReadoutText=new TextBlock(),DisplayHint=new TextBlock();public Host WaveformHost=new Host();public Profile _profile=new Profile();public bool _hideChartRender,_running,_triggerMode=true,_displayHold,_cursorOffsetsValid,_quickPhaseVerifiedWirePair=true;public int _heldDisplayMode,_heldXyX,_heldXyY,_heldPersistenceDecay;public bool _restoringHeldDisplaySelectors,_restoringFileDisplayMode;public bool[] _chanVisible={true,true};public object _loadedCapture,_deepBuffer;public long _loadedBigCount,_xyLastPaintTick;public int _displayWindowSamples;public double _activeSampleRate=1000,_lastWindowT0=-.05,_lastWindowSpanSeconds=.1,scale=1;public double[][] _deepWindow={new[]{1.0,2,3,4},new[]{5.0,6,7,8}},scratch=new double[2][];public int[] _frozenPre={2,2},_frozenDrawnStart={0,0};bool IsChartRenderMuted{get{return _hideChartRender;}}int DisplayMode{get{return DisplayCombo.SelectedIndex;}}
 int SelectedXyXChannel(){return XyXCombo.SelectedIndex;}int SelectedXyYChannel(){return XyYCombo.SelectedIndex;}double[] Transform(int ch,double[] a){return Transform(ch,a,scratch,scale,0);}
 public string _rollingFrozenTraceNote;void UpdateTraceNotices(){}void InvalidateSearchForNewWindow(){}void ClearMaskOverlay(string s){}void DrawMaskOverlay(){}void ApplyCursors(){}void ResetDisplayBuffers(){}void ResetPersistenceBuffers(){}void RedrawTriggeredPersistence(){}long WindowSamples(double f){return 100;}void EnsureRollingRetention(){}int RollingMirrorTarget(){return 100;}void ApplyGraticule(){}void RefreshFileZoom(){}void RedrawFrozenRecord(){}void RedrawTriggeredVertical(){}void DisplayLoadedCapture(){}
 public void Change(int n){DisplayCombo.SelectedIndex=n;OnDisplayModeChanged(null,null);}public void Refresh(){RefreshVerticalIfIdle();}public void Capture(){int display=DisplayMode;double[] xyX=Transform(0,_deepWindow[0]),xyY=Transform(1,_deepWindow[1]);/*CAPTURE*/}/*METHODS*/ }
class P{static int Main(){var h=new Harness();h.XyYCombo.SelectedIndex=1;h.Change(1);Console.WriteLine("retained verified Single YT->XY curve visible={0}",h.ScopeChart.line);
#if BASELINE
 if(h.ScopeChart.line)return 1;h.Capture();
#else
 if(!h.ScopeChart.line)return 1;
#endif
 h.scale=2;h.Refresh();Console.WriteLine("stopped X-Y scale 1->2 changes first plotted X={0}",h.ScopeChart.x[0]);
#if BASELINE
 if(h.ScopeChart.x[0]!=1)return 2;
#else
 if(h.ScopeChart.x[0]!=.5)return 2;
#endif
 h._quickPhaseVerifiedWirePair=false;h.Capture();Console.WriteLine("unverified triggered pair is drawn={0}",h.ScopeChart.line);
#if BASELINE
 if(!h.ScopeChart.line)return 3;
#else
 if(h.ScopeChart.line||!h.DisplayHint.Text.StartsWith("X-Y unavailable:"))return 3;h._quickPhaseVerifiedWirePair=true;h._frozenPre[1]=1;h.Capture();if(h.ScopeChart.line)return 4;h._frozenPre[1]=2;h.Capture();if(!h.ScopeChart.line||h.DisplayHint.Text.StartsWith("X-Y unavailable:"))return 5;h._displayHold=true;h._quickPhaseVerifiedWirePair=false;h.Capture();if(!h.ScopeChart.line)return 6;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods).replace('/*CAPTURE*/',capture)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-xy-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
