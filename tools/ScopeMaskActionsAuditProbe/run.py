#!/usr/bin/env python3
"""Real mask Core and extracted scope methods, controlled fake controls/queue/dispatcher."""
import argparse,json,os,subprocess,sys,tempfile
from pathlib import Path
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser();[p.add_argument('--'+x,required=True) for x in ('dotnet','csc','runtime-dir')];p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
def src(path):return subprocess.check_output(['git','show','7dfe0a5:'+path],cwd=R).decode('utf-8-sig') if a.baseline else (R/path).read_text(encoding='utf-8-sig')
base='OcsFFT_Solution/src/';ui=src(base+'OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
markers=['private void OnMaskChanged(', 'private void ParseMaskSegments(', 'private static bool TryParseEngineering(', 'private void DrawMask(', 'private void FeedMaskVerdict(', 'private string SaveMaskFailCapture(', 'private void DrainMaskSaveQueueR67(']
methods='\n'.join(extract_method(ui,k) for k in markers)
if not a.baseline:
 assert '_maskHasTriggerOrigin = result.Triggered;' in extract_method(ui,'private void DisplayTriggered(')
 assert '_maskHasTriggerOrigin = false;' in extract_method(ui,'private void SetFileMeasurementWindow(')
 auto=extract_method(ui,'private void AutoSweep()')
 assert auto.index('_maskHasTriggerOrigin = false;') < auto.index('_lastTriggerStatus = "AUTO (free-run)";') < auto.index('if (display == 0) DrawMask();')
# Freeze the clock only for the filename collision witness, with everything
# else including queue scheduling unchanged. Existing files are never touched.
methods=methods.replace('DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture)','new DateTime(2026, 1, 1).ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture)')
code=r'''using System;using System.IO;using System.Text;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.App.Services {public class Cal{public void StampCaptureProvenance(Dictionary<string,object> p){}} public static class BoardSession {public static Cal ActiveCalibration=new Cal();}}
class CaptureData {public double SampleRateHz;public double[] Samples;public DateTime CreatedUtc;public string SourceType;public Dictionary<string,object> SourceParams;public object Provenance;public int SchemaVersion;}
static class CaptureFile{public static int SchemaVersion=1;public static bool Fail;public static void Save(string p,CaptureData d){if(Fail)throw new Exception("disk");}}
static class AppPaths{public static string MaskFailDir(){return Path.GetTempPath();}}
class Hub{public object Provenance;}static class ScopeTapHub {public static Hub Current=new Hub();}
class Disp {public List<Action> callbacks=new List<Action>();public void BeginInvoke(Action x){callbacks.Add(x);}public void Flush(){foreach(var f in callbacks)f();callbacks.Clear();}}
class RoutedEventArgs:EventArgs {} class Box {public bool? IsChecked=true;public string Text="0, 1, -1, 1";}class Combo{public int SelectedIndex;}class Label{public string Text="";public object Foreground;}static class Brushes{public static object Gray,IndianRed,MediumSeaGreen;}
static class MonoClock{public static long Ticks=1;public static bool DueSince(long x,double y){return true;}}
class Chart{public void ClearPointMarkers(string s){} public void SetPointMarkers(string s,double[] t,string[] m){}}
class H{ double MaskScreenOffset(int ch){return 0;} public class MaskSaveJobR67{public string Path;public CaptureData Data;public MaskEventLog EventOwner;public MaskEventEntry Event;}
 public object _maskSaveGateR67=new object();public Queue<MaskSaveJobR67> _maskSaveQueueR67=new Queue<MaskSaveJobR67>();public bool _maskSaveWorkerRunningR67=true;public int _maskSaveDroppedR67;const int MaskSaveQueueCapR67=4;
 public Disp Dispatcher=new Disp();public Label ConfigHint=new Label(),MaskStatusText=new Label();public Box MaskCheck=new Box(),MaskSegmentsBox=new Box();public Combo MaskChannelCombo=new Combo();public Chart ScopeChart=new Chart();public int DisplayMode;public bool _running=true,_triggerMode=true,_displayHold,IsChartRenderMuted,_maskValid=true,_maskHasTriggerOrigin=true;public double[][] _deepWindow={new double[]{2}};public double _lastWindowT0;public long _lastMaskMarkerTicks;const double MaskMarkerRefreshSeconds=.25;const int MaskMaxFailMarkers=8;public string _maskParseError,_maskCriteriaText;public int _maskCriteriaChannel=-1;public bool _maskCriteriaEnabled;public List<MaskSegment> _maskSegments=new List<MaskSegment>();public MaskActionPolicy _maskPolicy=new MaskActionPolicy();public MaskEventLog _maskEvents=new MaskEventLog();public bool save=true,log=true;public int displayedStats=-1;public string unit="V";string DisplayDataUnit(int ch){return unit;}
 public void Init(){ParseMaskSegments();}public void Changed(){OnMaskChanged(null,new RoutedEventArgs());}public void Draw(){DrawMask();}public void RunWorker(){DrainMaskSaveQueueR67();}public void Submit(WaveformMaskResult r){FeedMaskVerdict(0,r);}public void UpdateMaskRunStats(){displayedStats=_maskPolicy.TotalVerdicts;}void UpdateMaskActionFeed(){}void UpdateMaskParseStatus(){}void ClearMaskOverlay(string x){}void DrawMaskOverlay(){}void DrawMaskBands(){}bool HasMaskWindow(){return true;}double StaticWindowRateHz(){return 1;}public bool IsLazyFileCapture=false,_deepWindowFullRate=true;public long _deepWindowFileStart;public long _loadedBigCount;public FileOwner _loadedCapture;class Dummy{} public void Stop(string s){_running=false;}MaskActionSettings CurrentMaskActionSettings(){return new MaskActionSettings{SaveCapture=save,LogEvent=log};} /*METHODS*/ }
class FileOwner{public double[] Samples;}
static class CaptureGapBoundaries{public static int[] ForWindow(FileOwner f,long count,long start,int len){return new int[0];}}
class P{static void Check(bool v,string n){if(!v)throw new Exception(n);}static WaveformMaskResult Fail(){return new WaveformMask(new[]{new MaskSegment{StartSeconds=0,EndSeconds=1,MinValue=-1,MaxValue=1}}).Evaluate(new[]{2.0},1,0);}
static int Main(){
 var h=new H();h.Init();h.Draw();int before=h.displayedStats;h._deepWindow[0]=new[]{0.0};h.Draw();int after=h.displayedStats;
 var criteria=new H();criteria.Init();criteria.Draw();criteria.MaskSegmentsBox.Text="0, 1, -2, 1";criteria.Changed();criteria.Draw();int episodes=criteria._maskPolicy.FailEpisodes;
 var gap=new H();gap.Init();gap.Draw();gap._lastWindowT0=5;gap.Draw();gap._lastWindowT0=0;gap.Draw();int gapEpisodes=gap._maskPolicy.FailEpisodes;
 var noTrig=new H();noTrig.Init();noTrig._maskHasTriggerOrigin=false;noTrig.Draw();int nt=noTrig._maskPolicy.TotalVerdicts;
 var current=new H();current.Init();current.unit="A";current.Draw();int currentVerdicts=current._maskPolicy.TotalVerdicts;
 var q=new H();q.Init();for(int i=0;i<4;i++)q._maskSaveQueueR67.Enqueue(new H.MaskSaveJobR67());q.Submit(Fail());string drop=q._maskEvents.Entries[0].SavedFile;
 var x=new H();x.Init();x.Submit(Fail());var first=x._maskEvents.Entries[0];string pending=first.SavedFile;x._maskPolicy.Feed(true,null);x.Submit(Fail());var second=x._maskEvents.Entries[1];string n1=x._maskSaveQueueR67.Peek().Path;var jobs=x._maskSaveQueueR67.ToArray();string n2=jobs[1].Path;x.RunWorker();x.Dispatcher.Flush();string done=first.SavedFile;
 var retired=new H();retired.Init();retired.Submit(Fail());var oldEntry=retired._maskEvents.Entries[0];retired._maskEvents=new MaskEventLog();retired.RunWorker();retired.Dispatcher.Flush();
 var y=new H();y.Init();y.Submit(Fail());CaptureFile.Fail=true;y.RunWorker();y.Dispatcher.Flush();CaptureFile.Fail=false;string failed=y._maskEvents.Entries[0].SavedFile;
 var log=new MaskEventLog();log.Add(DateTime.UtcNow,1,1,1e-9,1e-6,MaskActionKind.LogEvent,null);string[] col=log.ToCsv().Split('\n')[1].Split(',');double tm=double.Parse(col[4],CultureInfo.InvariantCulture),value=double.Parse(col[5],CultureInfo.InvariantCulture);
 Console.WriteLine("stats {0}->{1}; changed episodes={2}; unavailable episodes={3}; untriggered verdicts={4}; dropped logged={5}; same-ms names equal={6}; pending={7}, completed={8}, failed={9}; csv={10:R}/{11:R}",before,after,episodes,gapEpisodes,nt,drop!=null,n1==n2,pending!=null,done!=null,failed!=null,tm,value); Console.WriteLine("current-channel verdicts={0}",currentVerdicts);
#if BASELINE
 Check(before==-1&&after==-1&&episodes==1&&gapEpisodes==1&&nt==1&&drop!=null&&n1==n2&&pending!=null&&done!=null&&failed!=null&&tm==0&&value==0&&currentVerdicts==1,"baseline witnesses");
#else
 Check(before==1&&after==2&&episodes==2&&gapEpisodes==2&&nt==0&&drop==null&&n1!=n2&&pending==null&&done!=null&&failed==null&&tm==1e-9&&value==1e-6&&currentVerdicts==0&&oldEntry.SavedFile==null,"corrected behavior");
#endif
 return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-mask-actions-') as d:
 o=Path(d)
 for n,t in [('P.cs',code),('MaskActions.cs',src(base+'OcsFFT.Core/Signals/MaskActions.cs')),('WaveformMask.cs',src(base+'OcsFFT.Core/Signals/WaveformMask.cs'))]:(o/n).write_text(t)
 (o/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(o/'probe.dll')]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(f) for f in rt.glob('*.dll')]+[str(o/n) for n in ('P.cs','MaskActions.cs','WaveformMask.cs')];subprocess.run(cmd,check=True,env=env);subprocess.run([a.dotnet,str(o/'probe.dll')],check=True,env=env)
