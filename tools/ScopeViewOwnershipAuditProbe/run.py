#!/usr/bin/env python3
"""Extracted display handlers and data-owner helpers with fake WPF controls."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53c1270:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void OnDisplayModeChanged(', 'private void RefreshStoppedHoldView('))
status=extract_method(s,'private void UpdateStatusInner()');stats=extract_method(s,'private void UpdateStatsPanel()');cursor=extract_method(s,'private void UpdateCursorReadout()')
if a.baseline:
 assert 'ChannelUnit(ch)' in status and 'ChannelUnit(ch)' in stats and 'ChannelUnit(ch)' in cursor and 'ScopeTapHub.SpectrumPeakHz(ch, 8.0)' in status
 unit='ChannelUnit(ch)';peak='Enf.OcsFFT.App.Services.ScopeTapHub.SpectrumPeakHz(ch, 8.0)'
else:
 assert 'DisplayDataUnit(ch)' in status and 'DisplayDataUnit(ch)' in stats and 'DisplayDataUnit(ch)' in cursor and 'DisplayLiveFftPeakHz(ch)' in status
 methods+='\n'+extract_method(s,'private string DisplayDataUnit(')+'\n'+extract_method(s,'private double DisplayLiveFftPeakHz(');unit='DisplayDataUnit(ch)';peak='DisplayLiveFftPeakHz(ch)'
 assert 'if (_displayHold)' in extract_method(s,'private void LoadHistoryEntry(') and 'if (_displayHold)' in extract_method(s,'private void OnOpenCapture(')
code=r'''using System;using Enf.OcsFFT.Core;using Enf.OcsFFT.Core.Diagnostics;
namespace Enf.OcsFFT.App.Services{static class ScopeTapHub{public static double SpectrumPeakHz(int ch,double age){return 123;}}}namespace Core{class Log{public static void Info(string s){}}} enum AxisTickStyle{Si,Plain}enum Visibility{Visible,Collapsed}static class Brushes{public static object Gray;}class SelectionChangedEventArgs:EventArgs{}class Box{public Visibility Visibility;public string Text;public object Foreground;}class Check{public bool? IsChecked;public bool IsEnabled;}class Combo{int index;public Action Changed;public int SelectedIndex{get{return index;}set{if(index!=value){index=value;if(Changed!=null)Changed();}}}public Visibility Visibility;public bool IsEnabled=true;}class Host{public bool IsFloating;public Visibility Visibility;public void Redock(){}}class Chart{public bool line=true;public Visibility Visibility;public void ClearAll(){line=false;}public void SetAxisStyle(string x,string y,AxisTickStyle a,AxisTickStyle b){}public void SetCursors(bool a,bool b,int c,int d,int e,int f){}public void SetAxisAutoRange(bool x,bool y){}public void SetXRange(double x,double y){}public void RestartStreamKeepingSeries(int n){}public void ClearPointMarkers(string s){}}class Heat{public Visibility Visibility;public void SetAxisTitles(string x,string y){}}
class H{public string _maskOverlaySignature="";public Chart ScopeChart=new Chart();public Heat ScopeHeatmap=new Heat();public Combo DisplayCombo=new Combo(),XyXCombo=new Combo(),XyYCombo=new Combo(),PersistDecayCombo=new Combo();public Host WaveformHost=new Host();public Check MaskCheck=new Check(),CursorsVerticalCheck=new Check(),CursorsHorizontalCheck=new Check();public Box ConfigHint=new Box(),CursorReadoutText=new Box(),MaskStatusText=new Box();public bool _hideChartRender,_running,_triggerMode=true,_displayHold,_cursorOffsetsValid,_restoringHeldDisplaySelectors,_restoringFileDisplayMode,_stopHoldRefreshPending,_viewLocked;public object _loadedCapture,_deepBuffer;public long _xyLastPaintTick;public int _displayWindowSamples,_heldDisplayMode,_heldXyX,_heldXyY,_heldPersistenceDecay,_triggerGeneration=2,redrawXY,redrawPersist,redrawFrozen,resetPersist;public double _activeSampleRate=1000,_lastWindowT0=-.05,_lastWindowSpanSeconds=.1;bool IsChartRenderMuted{get{return _hideChartRender;}}int DisplayMode{get{return DisplayCombo.SelectedIndex;}}string ChannelUnit(int c){return "A";}
 public string _rollingFrozenTraceNote;void UpdateTraceNotices(){}void InvalidateSearchForNewWindow(){}void ClearMaskOverlay(string s){}void DrawMaskOverlay(){}void ApplyCursors(){}void ResetPersistenceBuffers(){resetPersist++;}long WindowSamples(double f){return 100;}void EnsureRollingRetention(){}int RollingMirrorTarget(){return 100;}void ApplyGraticule(){}void RefreshFileZoom(){}void RedrawTriggeredVertical(){}void RedrawTriggeredXy(){redrawXY++;}void RedrawTriggeredPersistence(){redrawPersist++;}void RedrawFrozenRecord(){redrawFrozen++;ScopeChart.line=true;}void RenderXy(){}void RenderPersistenceRolling(){}
 public void Hook(){DisplayCombo.Changed=()=>OnDisplayModeChanged(null,null);}public void Change(int n){DisplayCombo.SelectedIndex=n;OnDisplayModeChanged(null,null);}public void DecayChange(){OnDisplayModeChanged(PersistDecayCombo,null);}public void Stopped(){RefreshStoppedHoldView(2,true);}public string Unit(int ch){return /*UNIT*/;}public double Peak(int ch){return /*PEAK*/;}/*METHODS*/}
class P{static int Main(){var h=new H{_loadedCapture=new object()};h.Hook();h.Change(1);Console.WriteLine("file switching to XY: file trace={0}, mode={1}",h.ScopeChart.line,h.DisplayCombo.SelectedIndex);
#if BASELINE
 if(h.ScopeChart.line||h.DisplayCombo.SelectedIndex!=1)return 1;
#else
 if(!h.ScopeChart.line||h.DisplayCombo.SelectedIndex!=0||!h.ConfigHint.Text.Contains("Y-T only"))return 1;
#endif
 var z=new H();z.DisplayCombo.SelectedIndex=1;z.Stopped();Console.WriteLine("triggered HOLD then Stop: XY redraw count={0}",z.redrawXY);
#if BASELINE
 if(z.redrawXY!=0)return 2;
#else
 if(z.redrawXY!=1)return 2;
#endif
 var decay=new H();decay.DisplayCombo.SelectedIndex=2;decay.DecayChange();Console.WriteLine("changing persistence decay resets phosphor={0}",decay.resetPersist>0);
#if BASELINE
 if(decay.resetPersist==0)return 7;
#else
 if(decay.resetPersist!=0)return 7;
#endif
 var rolling=new H{_triggerMode=false,_deepBuffer=new object()};rolling.ScopeChart.line=false;rolling.Change(0);Console.WriteLine("stopped rolling XY to YT: redraw count={0}",rolling.redrawFrozen);
#if BASELINE
 if(rolling.redrawFrozen!=0)return 6;
#else
 if(rolling.redrawFrozen!=1||!rolling.ScopeChart.line)return 6;
#endif
 var f=new H{_loadedCapture=new object()};Console.WriteLine("file voltage data with current-channel configuration: unit={0}, stale live peak={1}",f.Unit(0),f.Peak(0));
#if BASELINE
 if(f.Unit(0)!="A"||f.Peak(0)!=123)return 3;
#else
 if(f.Unit(0)!="V"||f.Peak(0)!=0)return 3;f._loadedCapture=null;f._running=true;if(f.Unit(0)!="A"||f.Peak(0)!=0)return 4;f._triggerMode=false;if(f.Peak(0)!=123)return 4;f._displayHold=true;if(f.Peak(0)!=0)return 5;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods).replace('/*UNIT*/',unit).replace('/*PEAK*/',peak)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-view-owner-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
