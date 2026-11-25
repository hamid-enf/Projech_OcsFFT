#!/usr/bin/env python3
"""Execute extracted panel stats, file-meter and vertical-redraw paths with fake controls."""
import argparse,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','8b25da3:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
def get(*xs):return '\n'.join(extract_method(s,x) for x in xs)
harness=r'''using System;using System.IO;using System.Globalization;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Units;using Enf.OcsFFT.Core.Capture;
class TextBlock { public string Text; } class Check {public bool? IsChecked;}
class Stats {
 public TextBlock[][] _statsCells={new TextBlock[7],new TextBlock[7]}; public TextBlock StatsGateText=new TextBlock();
 public int DisplayMode=0; public double[][] _deepWindow={new double[]{.0001,.0001},new double[]{1,1,10,10}};
 public double _activeSampleRate=1,_cursorTimeA=0,_cursorTimeB=0,_lastWindowT0=0,_lastWindowSpanSeconds=2; public bool _running=false,_triggerMode=true;
 public Check CursorsVerticalCheck=new Check{IsChecked=false};
 public Stats(){for(int c=0;c<2;c++)for(int i=0;i<7;i++)_statsCells[c][i]=new TextBlock();}
 double[] MeterWindowCached(int ch,out double t,out double span){t=0;span=_deepWindow[ch].Length;return _deepWindow[ch];}
 double MeterWindowRate(int ch){return 1;} double MeasurementRateHz(){return 1000;} string ChannelUnit(int ch){return "V";} string DisplayDataUnit(int ch){return ChannelUnit(ch);}
 public void Run(){UpdateStatsPanel();} public string Cell(int ch,int col){return _statsCells[ch][col].Text;}
/*STATS*/ }
class FilePane {
 public bool _maskHasTriggerOrigin; public string _rollingFrozenTraceNote; public double _displayGroupCenterSeconds; public double[][] _deepWindow=new double[2][],_frozenRecord=new double[2][];public int[] _frozenDrawnStart=new int[2];
 public bool _deepWindowFullRate,IsLazyFileCapture=false,_running=false; public double _activeSampleRate=1000; public long _loadedBigCount; public long _deepWindowFileStart;public double[] _deepWindowFileSamples;public double _deepWindowFileRate;
 public CaptureData _loadedCapture; public RunningMeasurements[] _measurements={new RunningMeasurements(),new RunningMeasurements()};
 void RetireDeepMeasureForNewOwner(){} void InvalidateSearchForNewWindow(){}
 public AcquisitionStats[] _acqStats={new AcquisitionStats(),new AcquisitionStats()}; public ScopeAcquisition.DeepRing[] _trendRing={new ScopeAcquisition.DeepRing(4),new ScopeAcquisition.DeepRing(4)}; public TextBlock StatsReadoutText=new TextBlock(); public TextBlock StatsGateText=new TextBlock(); public TextBlock StatsTrendText=new TextBlock(); public int DisplayMode=0; public bool _displayHold=false; public bool _triggerMode=true; public bool _hideChartRender=false; public bool IsChartRenderMuted=true; public bool _trendOn=false; public bool _zoomOn=false; public int _refAState=0; public object[] _sources={new object(),new object()}; public Chart ScopeTrendChart=new Chart(); void UpdateChartRenderPausedBanner(){} void DrawTrend(){} void DrawRefA(){} void DrawZoom(){}
 public void Run(double[] x,bool gap){_loadedCapture=new CaptureData{Samples=x,SampleRateHz=1000,Gaps=gap?new[]{new CaptureGap(3,10)}:new CaptureGap[0],GapsTotalMissing=gap?10:0};SetFileMeasurementWindow(x,0);}
/*VALIDATE*/
/*FILE*/ }
class Chart {public double rate,t0;public void ClearAll(){} public void ClearLine(int c){} public void SetLineData(int c,double[] x,double r,double t,int p){rate=r;t0=t;}}
class Profile{public int ScopeMaxPointsPerRender=500;}
class Redraw {
 public bool _triggerMode=true,_displayHold=false,_running=false;public int DisplayMode=0;public double _activeSampleRate=1000,_displayGroupCenterSeconds=0;
 public double[][] _deepWindow={new double[50]}; public object[] _sources={new object()};public int[] _frozenPre={30},_frozenDrawnStart={5};public bool[] _chanVisible={true};public Chart ScopeChart=new Chart();public Profile _profile=new Profile(); public Check MaskCheck=null;
 double XPosSeconds(int ch){return .01;} double StaticWindowRateHz(){return 500;} double[] Transform(int ch,double[] x){return x;}
 void DrawMask(bool forceMarkers=false){} void DrawMath(){} void UpdateCursorReadout(){} void DrawReference(){} void UpdateAnalysisOverlays(){} void UpdateTriggerLevelMarker(){} void DrawMaskOverlay(){}
 public void Run(){RedrawTriggeredVertical();}
/*REDRAW*/ }
class Program {static int Main(){
 var s=new Stats();s.Run();Console.WriteLine("full gate channel1 count={0} mean={1}; channel2 count={2} mean={3}",s.Cell(0,1),s.Cell(0,2),s.Cell(1,1),s.Cell(1,2));
 s._running=true;s._triggerMode=false;s.Run();Console.WriteLine("strided stats label: {0}",s.StatsGateText.Text);
 var r=new Redraw();r.Run();Console.WriteLine("redraw rate={0}, origin={1}",r.ScopeChart.rate,r.ScopeChart.t0);
 var f=new FilePane();double[] x={0,1,0,1,0,1};f.Run(x,true);Console.WriteLine("file declared gap quick meter count={0} frequency={1}",f._measurements[0].Count,f._measurements[0].FrequencyHz(1000));
#if BASELINE
 if(s.StatsGateText.Text.Contains("sampled subset")||s.Cell(1,1)!="3"||s.Cell(0,2)!="0"||r.ScopeChart.rate!=1000||f._measurements[0].Count!=6)return 1;
#else
 if(!s.StatsGateText.Text.Contains("sampled subset")||s.Cell(1,1)!="4"||s.Cell(0,2)=="0"||r.ScopeChart.rate!=500||Math.Abs(r.ScopeChart.t0+.04)>1e-9||f._measurements[0].Count!=0)return 1;
 f.Run(x,false);if(f._measurements[0].Count!=6)return 2;
#endif
 return 0;}}
'''
harness=harness.replace('/*STATS*/',get('private bool TryGetGateSeconds(out','private bool TryGetGateSeconds(double','private void UpdateStatsPanel()','private void BlankStatsRow(')).replace('/*FILE*/',get('private void SetFileMeasurementWindow(','private void ResetAcquisitionMeters(')).replace('/*REDRAW*/',get('private void RedrawTriggeredVertical()')).replace('/*VALIDATE*/',get('private void ValidateFileMathWindow('))
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='panel-stats-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(harness);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
