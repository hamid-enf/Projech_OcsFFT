using System;using Enf.OcsFFT.App.Services;using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Transport {public sealed class EnfDevice {}}
class Program {
 static int failed;static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)failed++;}
 static double[] Window(double v){var x=new double[20];for(int i=0;i<x.Length;i++)x[i]=v;return x;}
 static void Main(){ScopeTapHub.RunStarted(1,1000,"triggered",16,AcquisitionProvenance.Default,out ScopeTapProducer producer);
  Check(!ScopeTapHub.HasSubscribers,"a scope starts without a tap subscriber");
  int count=ScopeTapHub.Channels.Length;
#if BASELINE
  int selected=Math.Min(count-1,3);Console.WriteLine("UI selection CH4 with {0} actual channels reads CH{1}",count,selected+1);
  Check(count==2&&selected==1,"baseline aliases the nonexistent CH4 selection to CH2");
#else
  Check(count==2&&EyeChannel.Resolve(3,count)==-1&&EyeChannel.Resolve(-1,count)==-1,"nonexistent or missing channel selections are refused");
  Check(EyeChannel.Resolve(0,count)==0&&EyeChannel.Resolve(1,count)==1,"available channel selections keep their identities");
#endif
  if(ScopeTapHub.HasSubscribers)ScopeTapHub.TryFeedTriggeredWindow(true,producer,new object(),0,Window(1),null);
  Check(ScopeTapHub.Channels[0].Written==0,"scope's subscriber gate omits feeds when no window subscribes");
  using(ScopeTapHub.Tap tap=ScopeTapHub.Subscribe()){
   Check(ScopeTapHub.HasSubscribers,"subscribing makes the scope feed eligible");
   ScopeTapHub.TryFeedTriggeredWindow(true,producer,new object(),0,Window(1),null);
   ScopeTapHub.TryFeedTriggeredWindow(true,producer,new object(),0,Window(2),null);
   var buf=new double[100];int old=ScopeTapHub.Channels[0].SnapshotLatest(buf);long end;int good=ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(buf,ScopeTapHub.Current,out end);
   Console.WriteLine("triggered windows of 20 + 20: legacy snapshot={0}; epoch-aware snapshot={1}",old,good);
   Check(old==40&&good==20&&buf[0]==2&&buf[19]==2,"guarded snapshot retains only the newest triggered window");
   var prior=ScopeTapHub.Current;ScopeTapHub.RunStarted(1,2000,"rolling",16,AcquisitionProvenance.Default,out producer);
   ScopeTapHub.TryFeedChunk(producer,0,Window(3),null);
   Check(ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(buf,prior,out end)==0,"old header cannot label a new run's samples");
  }
  Check(!ScopeTapHub.HasSubscribers,"disposing the eye's last subscription releases the feed gate");
  Environment.ExitCode=failed==0?0:1;
 }
}
