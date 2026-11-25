#!/usr/bin/env python3
"""Execute actual XY render and extracted native line setters against mirror stubs; no WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
ui='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';chart='OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs'
def src(path):return subprocess.check_output(['git','show','0d9d15b:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
s=src(ui);c=src(chart);render=extract_method(s,'private void RenderXy()');assert 'TransformDrain(ch, chunk)' in s
methods=extract_method(c,'public void SetParametricData(')
if not a.baseline:
 for sig in ('public void SetLiveXyData(', 'public void ClearLiveXyData(', 'private void SetParametricDataCore('):methods+='\n'+extract_method(c,sig)
code=r'''using System;
class Profile{public int ScopeMaxPointsPerRender=4096;}
class Chart {enum LineKind{None,Parametric}class LineRenderState{public LineKind Kind;public bool TimeAxisSkew;public object StaticY,StaticOverview,OverviewSourceX,OverviewSourceY;public int BucketCount;public double[] ParamX,ParamY;}
 LineRenderState[] _renderLines={new LineRenderState()};bool[] _staticHasBounds={false};double[] _lastDrawnCoverage={0};bool _autoRangeX,_autoRangeY;public bool mirror=true,available=true;public int LastXyGuardBits;public bool line{get{return _renderLines[0].Kind==LineKind.Parametric;}}
 void CheckLine(int i){}void InvalidateMirror(int i){mirror=false;}void UpdateBoundsForParametric(int i,double[] x,double[] y){}void FitDataBounds(bool a,bool b){}void InvalidateTraces(){}
 public bool TrySnapshotXyPair(int x,int y,long window,int budget,out double[] px,out double[] py){px=new[]{1.0,2.0};py=new[]{2.0,3.0};LastXyGuardBits=available&&mirror?128:4;return available&&mirror;}
 /*CHARTMETHODS*/ }
class Harness{public bool _triggerMode;void RefreshRollingDisplayWindow(){}public Chart ScopeChart=new Chart();public Profile _profile=new Profile();public long _xyLastPaintTick,_xyCensusWindow;public int _xyCensusGuard,_xyCensusN,_displayWindowSamples=100;int ChartSinkBudgetCap{get{return 0;}}int SelectedXyXChannel(){return 0;}int SelectedXyYChannel(){return 1;}public void Run(){_xyLastPaintTick=0;RenderXy();}/*RENDER*/ }
class Program{static int Main(){var h=new Harness();h.Run();Console.WriteLine("first XY frame: drawn={0}, CH1 mirror retained={1}",h.ScopeChart.line,h.ScopeChart.mirror);
#if BASELINE
 if(!h.ScopeChart.line||h.ScopeChart.mirror)return 1;
#else
 if(!h.ScopeChart.line||!h.ScopeChart.mirror)return 1;
#endif
 h.ScopeChart.mirror=true;h.ScopeChart.available=false;h.Run();Console.WriteLine("incoherent XY pair: old curve visible={0}, CH1 mirror retained={1}",h.ScopeChart.line,h.ScopeChart.mirror);
#if BASELINE
 if(!h.ScopeChart.line)return 2;
#else
 if(h.ScopeChart.line||!h.ScopeChart.mirror)return 2;
 h.ScopeChart.available=true;h.Run();if(!h.ScopeChart.line||!h.ScopeChart.mirror)return 3;
 // The ordinary parametric API must continue to retire unrelated mirrors.
 h.ScopeChart.SetParametricData(0,new[]{1.0,2},new[]{1.0,2});if(h.ScopeChart.mirror)return 4;
#endif
 return 0;}}
'''.replace('/*CHARTMETHODS*/',methods).replace('/*RENDER*/',render)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-xy-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
