#!/usr/bin/env python3
"""Execute the extracted asynchronous FFT worker with the real hub/Core and UI stubs."""
import argparse,json,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.LiveFft.cs'
s=subprocess.check_output(['git','show','8b66db4:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private void TriggerScopeLiveFftCompute()', 'private static void ComputeFastLiveDistortionMetrics(', 'private static int LargestPowerOfTwoLE('))
code=r'''using System;using System.Collections.Generic;using System.Globalization;using System.Threading;using System.Threading.Tasks;using Enf.OcsFFT.Core.Fft;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.App.Services;
namespace Enf.OcsFFT.Transport {public sealed class EnfDevice {}} class Log {public static void Error(string x,Exception e){Console.WriteLine(x+e);}}
class Timer {public TimeSpan Interval;}
class Harness {public bool _scopeFftClosed;public int _scopeFftBusy;long _scopeFftSeq;long _scopeFftLastRunId=-1;object _scopeFftLastFeedEpoch;double _scopeFftLastFs;long[] _scopeFftLastWritten=new long[2],_scopeFftLastMeasurementEpoch=new long[2],_scopeFftLastSubscriptionEpoch=new long[2];double[][] _scopeFftReadBuf=new double[2][];int _optionsTab;Timer _scopeFftTimer;
 void UpdateScopeFftStatusLine(ScopeTapHub.LiveFftConfig c,ScopeTapRunHeader h){} void RefreshScopeFftTabUi(){}static int ScopeFftCadenceMs(int n,double f){return 250;}bool WantsLogFftSpectrum(int c){return false;}
 void AcknowledgeScopeFftSnapshot(ScopeTapRunHeader h,long cfg,int ch,long written,ScopeTapHub.LiveFftChannelSnapshot s){_scopeFftLastWritten[ch]=written;if(s.MeasurementEpoch.HasValue){_scopeFftLastMeasurementEpoch[ch]=s.MeasurementEpoch.Value;_scopeFftLastSubscriptionEpoch[ch]=s.SubscriptionEpoch;}}
 public void Run(){TriggerScopeLiveFftCompute();if(!SpinWait.SpinUntil(()=>Interlocked.CompareExchange(ref _scopeFftBusy,0,0)==0,10000))throw new Exception("worker timeout");}
 /*METHODS*/ }
class Program {static double[] Signal(int n){var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Sin(2*Math.PI*i/32);return x;}
 static int Main(){ScopeTapProducer prod;ScopeTapHub.RunStarted(1,1024,"triggered",16,AcquisitionProvenance.Default,out prod);using(var tap=ScopeTapHub.Subscribe()){
 ScopeTapHub.UpdateLiveFftConfig(c=>{c.Enabled=true;c.BlockSize=512;c.ComputeCh1=true;c.ComputeCh2=false;return c;},"probe");
 ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Signal(512),null);var h=new Harness();h.Run();var first=ScopeTapHub.GetLiveFftSnapshot(0);if(first==null||!first.Valid||first.BlockLength!=512)return 2;
 ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Signal(8),null);h.Run();var next=ScopeTapHub.GetLiveFftSnapshot(0);if(next==null)return 3;Console.WriteLine("actual extracted worker: 512 then 8: valid={0}, N={1}, note={2}",next.Valid,next.BlockLength,next.StatusNote);
#if BASELINE
 if(!next.Valid||next.BlockLength!=512)return 1;
#else
 if(next.Valid||next.StatusNote!="waiting for a coherent FFT window")return 1;
#endif
 ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Signal(64),null);h.Run();var recovery=ScopeTapHub.GetLiveFftSnapshot(0);Console.WriteLine("next 64-sample window: valid={0}, N={1}",recovery.Valid,recovery.BlockLength);if(!recovery.Valid||recovery.BlockLength!=64)return 4;
 ScopeTapHub.RunStarted(1,1024,"rolling",16,AcquisitionProvenance.Default,out prod);var front=new ScopeChannel();ScopeTapHub.TryFeedChunk(prod,0,Signal(512),front);h=new Harness();h.Run();first=ScopeTapHub.GetLiveFftSnapshot(0);if(first==null||!first.Valid)return 5;
 front.Configure(10,ChannelCoupling.DC,false,false);ScopeTapHub.TryFeedChunk(prod,0,Signal(64),front);h.Run();next=ScopeTapHub.GetLiveFftSnapshot(0);Console.WriteLine("actual extracted worker after front-end change: valid={0}, N={1}, note={2}",next.Valid,next.BlockLength,next.StatusNote);
#if BASELINE
 if(!next.Valid||next.BlockLength!=512)return 6;
#else
 if(next.Valid||next.StatusNote!="waiting for a coherent FFT window")return 6;
#endif
 }return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-fft-worker-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'),str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
