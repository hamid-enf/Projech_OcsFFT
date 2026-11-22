#!/usr/bin/env python3
"""Real hub and extracted async FFT worker with deterministic publication barriers; no WPF/device."""
import argparse,json,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
paths=['OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.LiveFft.cs','OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs']
def source(p):return subprocess.check_output(['git','show','0d9d15b:'+p],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/p).read_text(encoding='utf-8-sig')
s=source(paths[0]);worker=extract_method(s,'private void TriggerScopeLiveFftCompute()');needle='if (ScopeTapHub.PublishLiveFftSnapshot(ch, snap, h, cfg.Version';assert worker.count(needle)==1
worker=worker.replace(needle,'BarrierBeforePublish();\n                        '+needle)
methods=worker+'\n'+'\n'.join(extract_method(s,x) for x in ('private static void ComputeFastLiveDistortionMetrics(', 'private static int LargestPowerOfTwoLE('))
code=r'''using System;using System.Collections.Generic;using System.Globalization;using System.Threading;using System.Threading.Tasks;using Enf.OcsFFT.Core.Fft;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.App.Services;
namespace Enf.OcsFFT.Transport {public sealed class EnfDevice {}} class Log{public static void Error(string m,Exception e){Console.WriteLine(m+e);}}class Timer{public TimeSpan Interval;}
class Harness{public bool _scopeFftClosed;public int _scopeFftBusy;long _scopeFftSeq,_scopeFftLastRunId=-1;object _scopeFftLastFeedEpoch;double _scopeFftLastFs;long[] _scopeFftLastWritten=new long[2],_scopeFftLastMeasurementEpoch=new long[2],_scopeFftLastSubscriptionEpoch=new long[2];double[][] _scopeFftReadBuf=new double[2][];int _optionsTab;Timer _scopeFftTimer;
 public bool pause;public ManualResetEvent ready=new ManualResetEvent(false),go=new ManualResetEvent(false);void BarrierBeforePublish(){if(pause){ready.Set();if(!go.WaitOne(10000))throw new Exception("barrier timeout");}}
 void UpdateScopeFftStatusLine(ScopeTapHub.LiveFftConfig c,ScopeTapRunHeader h){}void RefreshScopeFftTabUi(){}static int ScopeFftCadenceMs(int n,double f){return 250;}bool WantsLogFftSpectrum(int c){return false;}
 void AcknowledgeScopeFftSnapshot(ScopeTapRunHeader h,long cfg,int ch,long written,ScopeTapHub.LiveFftChannelSnapshot s){_scopeFftLastWritten[ch]=written;
#if !BASELINE
 if(s.MeasurementEpoch.HasValue){_scopeFftLastMeasurementEpoch[ch]=s.MeasurementEpoch.Value;_scopeFftLastSubscriptionEpoch[ch]=s.SubscriptionEpoch;}
#endif
 }
 public void Start(){TriggerScopeLiveFftCompute();}public void Wait(){if(!SpinWait.SpinUntil(()=>Interlocked.CompareExchange(ref _scopeFftBusy,0,0)==0,10000))throw new Exception("FFT timeout");}public void Run(){Start();Wait();}
 /*METHODS*/ }
class Program {static double[] Signal(int n){var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Sin(2*Math.PI*i/32);return x;}
 static void Feed(ScopeTapProducer p,int n,ScopeChannel front){if(!ScopeTapHub.TryFeedChunk(p,0,Signal(n),front))throw new Exception("feed refused");}
 static ScopeTapHub.LiveFftChannelSnapshot Snap(){return ScopeTapHub.GetLiveFftSnapshot(0);}
 static int Main(){ScopeTapProducer prod;ScopeTapHub.RunStarted(1,1024,"rolling",16,AcquisitionProvenance.Default,out prod);using(var tap=ScopeTapHub.Subscribe()){
 ScopeTapHub.UpdateLiveFftConfig(c=>{c.Enabled=true;c.BlockSize=512;c.ComputeCh1=true;c.ComputeCh2=false;return c;},"probe");var front=new ScopeChannel();Feed(prod,512,front);var h=new Harness();h.Run();if(Snap()==null||!Snap().Valid)return 1;
 if(!ScopeTapHub.TryMarkFrontEndUnverified(prod,0,ScopeTapHub.MsoSubscriptionEpoch))return 2;bool still=Snap()!=null&&Snap().Valid;h.Run();var marked=Snap();Console.WriteLine("unverified marker with no samples: prior valid still available={0}; next valid={1} note={2}",still,marked!=null&&marked.Valid,marked==null?"null":marked.StatusNote);
#if BASELINE
 if(!still||marked==null||!marked.Valid)return 3;
#else
 if(still||marked==null||marked.Valid)return 3;
#endif
 Feed(prod,512,front);h.Run();if(Snap()==null||!Snap().Valid)return 4;front.Configure(10,ChannelCoupling.DC,false,false);Feed(prod,1,front);still=Snap()!=null&&Snap().Valid;h.Run();marked=Snap();Console.WriteLine("one post-change sample at low rate: prior valid still available={0}; next valid={1}",still,marked!=null&&marked.Valid);
#if BASELINE
 if(!still||marked==null||!marked.Valid)return 5;
#else
 if(still||marked==null||marked.Valid)return 5;
#endif
 ScopeTapHub.RunStarted(1,1024,"rolling",16,AcquisitionProvenance.Default,out prod);front=new ScopeChannel();Feed(prod,512,front);h=new Harness();h.Run();if(Snap()==null||!Snap().Valid)return 6;Feed(prod,64,front);h.pause=true;h.Start();if(!h.ready.WaitOne(10000))return 7;if(!ScopeTapHub.TryNoteGap(prod,0,5))return 8;h.go.Set();h.Wait();var after=Snap();Console.WriteLine("declared gap during FFT: visible valid result={0}",after!=null&&after.Valid);
#if BASELINE
 if(after==null||!after.Valid)return 9;
#else
 if(after!=null&&after.Valid)return 9;
#endif
 Feed(prod,512,front);h=new Harness();h.Run();if(Snap()==null||!Snap().Valid)return 10;Feed(prod,64,front);h.pause=true;h.Start();if(!h.ready.WaitOne(10000))return 11;Feed(prod,64,front);h.go.Set();h.Wait();after=Snap();Console.WriteLine("ordinary same-epoch feed during FFT: valid result={0}",after!=null&&after.Valid);if(after==null||!after.Valid)return 12;
 ScopeTapHub.RunStarted(1,1024,"rolling",16,AcquisitionProvenance.Default,out prod);front=new ScopeChannel();Feed(prod,512,front);h=new Harness();h.pause=true;h.Start();if(!h.ready.WaitOne(10000))return 16;front.Configure(10,ChannelCoupling.DC,false,false);Feed(prod,64,front);h.go.Set();h.Wait();after=Snap();Console.WriteLine("front-end change during FFT: old population visible={0}",after!=null&&after.Valid);
#if BASELINE
 if(after==null||!after.Valid)return 17;
#else
 if(after!=null&&after.Valid)return 17;h.pause=false;h.Run();after=Snap();if(after==null||after.Valid)return 18;Feed(prod,448,front);h.Run();after=Snap();Console.WriteLine("front-end recovery after 512 samples: valid={0}",after!=null&&after.Valid);if(after==null||!after.Valid)return 19;
#endif
 ScopeTapHub.RunStarted(1,1024,"triggered",16,AcquisitionProvenance.Default,out prod);object window=new object();ScopeTapHub.TryFeedTriggeredWindow(true,prod,window,0,Signal(512),null);h=new Harness();h.pause=true;h.Start();if(!h.ready.WaitOne(10000))return 13;ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Signal(64),null);h.go.Set();h.Wait();after=Snap();Console.WriteLine("new triggered window during FFT: previous window still visible={0}",after!=null&&after.Valid);
#if BASELINE
 if(after==null||!after.Valid)return 14;
#else
 if(after!=null&&after.Valid)return 14;
 h.pause=false;h.Run();after=Snap();Console.WriteLine("new triggered window recovery: valid={0}, N={1}",after!=null&&after.Valid,after==null?0:after.BlockLength);if(after==null||!after.Valid||after.BlockLength!=64)return 15;
#endif
 }return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-fft-epoch-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'Hub.cs').write_text(source(paths[1]));(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Hub.cs'),str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
