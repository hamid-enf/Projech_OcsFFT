#!/usr/bin/env python3
"""Extract actual mode/visibility handlers and reset path with fake chart controls."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53aee46:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void OnDisplayModeChanged(', 'private void ApplyChartRenderVisibility()', 'private void ResetDisplayBuffers()'))
if not a.baseline:
 methods+='\n'+extract_method(s,'private void ResetPersistenceBuffers()')+'\n'+extract_method(s,'private void SetDisplaySelectorsHeld(')
 assert 'SetDisplaySelectorsHeld(true)' in extract_method(s,'private void OnDisplayHold(') and 'SetDisplaySelectorsHeld(false)' in extract_method(s,'private void Stop(string reason)')
hold='_displayHold=true;' if a.baseline else '_displayHold=true;SetDisplaySelectorsHeld(true);'
code=r'''using System;using System.Collections.Generic;using Enf.OcsFFT.Core;using Enf.OcsFFT.Core.Diagnostics;
namespace Core{class Log{public static void Info(string s){}}} enum AxisTickStyle{Si,Plain}enum Visibility{Visible,Collapsed}class SelectionChangedEventArgs:EventArgs{}class Box{public Visibility Visibility;public string Text;}class Check{public bool? IsChecked;public bool IsEnabled;}class Combo{int index;public Action Changed;public int SelectedIndex{get{return index;}set{if(index!=value){index=value;if(Changed!=null)Changed();}}}public Visibility Visibility;public bool IsEnabled=true;}class Host{public bool IsFloating;public Visibility Visibility;public void Redock(){}}class Ring{public int count=4;public void Clear(){count=0;}}class Chart{public bool line=true,IsOverviewVisible;public Visibility Visibility;public void ClearAll(){line=false;}public void SetAxisStyle(string x,string y,AxisTickStyle a,AxisTickStyle b){}public void SetCursors(bool a,bool b,int c,int d,int e,int f){}public void SetAxisAutoRange(bool x,bool y){}public void SetXRange(double x,double y){}public void RestartStreamKeepingSeries(int n){}}class Heat{public Visibility Visibility;public void SetAxisTitles(string x,string y){}public void ClearAll(){}}
class Harness{public bool _maskHasTriggerOrigin;public string _maskOverlaySignature="";public Chart ScopeChart=new Chart();public Heat ScopeHeatmap=new Heat();public Combo DisplayCombo=new Combo(),XyXCombo=new Combo(),XyYCombo=new Combo{SelectedIndex=1},PersistDecayCombo=new Combo{SelectedIndex=1};public Host WaveformHost=new Host();public Check MaskCheck=new Check(),CursorsVerticalCheck=new Check(),CursorsHorizontalCheck=new Check(),OverviewCheck=new Check();public Box ConfigHint=new Box(),CursorReadoutText=new Box(),ScopeZoomBar=new Box(),ZoomPanel=new Box(),QuickChip1=new Box(),QuickChip2=new Box(),ViewModeBadge=new Box(),ChartRenderPausedBanner=new Box();public bool _hideChartRender,_running,_triggerMode=true,_displayHold,_cursorOffsetsValid,_zoomOn,_deepWindowFullRate;public bool[] _chanVisible={true,true};public object _loadedCapture,_persistenceMap,_deepWindowFileSamples;public long _xyLastPaintTick,_deepWindowFileStart;public double _activeSampleRate=1000,_lastWindowT0=-.05,_lastWindowSpanSeconds=.1,_displayGroupCenterSeconds=0.02,_frozenRecordRateHz,_deepWindowFileRate;public int _displayWindowSamples,redrawY,redrawXY,redrawPersist;public object _deepContinuityGate=new object(),_persistRingGate=new object();public Ring[] _persistRings={new Ring()},_deepBuffer={new Ring()};public long[] _deepFedTotalR65={4},_deepDroppedSeamR65={-1},_autoWireEnd={-1};public Queue<long>[] _deepSeamsR65={new Queue<long>()};public bool[] _autoDeepSeamPending={false};public double[][] _deepWindow={new[]{1.0,2}},_frozenRecord={new[]{1.0,2}};public int[] _frozenDrawnStart={0};public int _heldDisplayMode,_heldXyX,_heldXyY,_heldPersistenceDecay;public bool _restoringHeldDisplaySelectors,_restoringFileDisplayMode;bool IsChartRenderMuted{get{return _hideChartRender;}}int DisplayMode{get{return DisplayCombo.SelectedIndex;}}
 public string _rollingFrozenTraceNote;void UpdateTraceNotices(){}void InvalidateSearchForNewWindow(){}void ClearMaskOverlay(string s){}void DrawMaskOverlay(){}void ApplyCursors(){}long WindowSamples(double f){return 100;}void EnsureRollingRetention(){}int RollingMirrorTarget(){return 100;}void ApplyGraticule(){}void RefreshFileZoom(){}void RedrawTriggeredVertical(){redrawY++;ScopeChart.line=true;}void RedrawTriggeredXy(){redrawXY++;}void RedrawTriggeredPersistence(){redrawPersist++;}void UpdateChartRenderPausedBanner(){}void RenderRollingLiveView(bool x){}void RenderXy(){}void RenderPersistenceRolling(){}void RedrawFrozenRecord(){}void DrawZoom(){}
 public void Change(int n){DisplayCombo.SelectedIndex=n;OnDisplayModeChanged(null,null);}public void Hold(){/*HOLD*/}public void Hook(){DisplayCombo.Changed=()=>OnDisplayModeChanged(null,null);XyXCombo.Changed=()=>OnDisplayModeChanged(null,null);}public void Resume(){ApplyChartRenderVisibility();}/*METHODS*/ }
class P{static int Main(){var p=new Harness();p.Change(2);Console.WriteLine("YT->persistence retained deep window={0}, ring count={1}, group centre={2}",p._deepWindow[0]!=null,p._deepBuffer[0].count,p._displayGroupCenterSeconds);
#if BASELINE
 if(p._deepWindow[0]!=null||p._deepBuffer[0].count!=0)return 1;
#else
 if(p._deepWindow[0]==null||p._deepBuffer[0].count!=4||p._displayGroupCenterSeconds!=.02)return 1;
#endif
 var h=new Harness();h.Hold();h.Hook();h.Change(1);Console.WriteLine("HOLD: changing display leaves held curve={0}, selected mode={1}",h.ScopeChart.line,h.DisplayCombo.SelectedIndex);
#if BASELINE
 if(h.ScopeChart.line||h.DisplayCombo.SelectedIndex!=1)return 2;
#else
 if(!h.ScopeChart.line||h.DisplayCombo.SelectedIndex!=0||h.DisplayCombo.IsEnabled)return 2;
#endif
 var u=new Harness{_running=true};u.Resume();Console.WriteLine("triggered YT render resume redraws={0}",u.redrawY);
#if BASELINE
 if(u.redrawY!=0)return 3;
#else
 if(u.redrawY!=1)return 3;
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods).replace('/*HOLD*/',hold)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-display-owner-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
