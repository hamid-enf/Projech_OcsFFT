using System;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Capture;
class Program {
 static int fail;static void Check(bool v,string s){Console.WriteLine((v?"PASS ":"FAIL ")+s);if(!v)fail++;}
 static void Main(){var c=new SegmentedCollector(new EdgeStreamTrigger(.5,TriggerEdge.Rising),2,2,20,0,0);
  for(int i=0;i<200&&!c.Finished;i++)c.Feed(i,i%4<2?0:1);
  var a=c.Segments();long samples=0;foreach(var x in a)samples+=x.Samples.Length;
  Console.WriteLine("Real collector: retained {0} segment arrays, {1} samples after completion",a.Count,samples);
  Check(a.Count==20&&samples==80,"collector holds every completed trigger array, not just latest history");
#if BASELINE
  Console.WriteLine("Legal UI dimensions 10,000 x 2,000,000 require at least {0} GB for trigger sample arrays alone",10000L*2000000*8/1000000000.0);
  Check(10000L*2000000*8==160000000000L,"baseline source has no segment-payload admission limit");
#else
  string refused=Harness.Refusal(1000000,1000000,10000,1);
  Check(refused!=null&&refused.Contains("128 MiB")&&refused.Contains("Reduce"),"160 GB trigger-array request is refused before collector allocation");
  Check(Harness.Refusal(20,20,8,2)==null,"ordinary segmented acquisition remains admitted");
  Check(Harness.Refusal(1000000,1000000,1,1)==null,"one maximum-sized segment remains admitted");
  Check(Harness.Refusal(1000000,1000000,8,4)!=null,"companion and queued-display arrays count toward the policy");
  Check(Harness.Refusal(int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue)!=null,"large dimensions cannot overflow into admission");
  Check(Harness.Refusal(0,0,1,1)!=null&&Harness.Refusal(0,1,0,1)!=null,"invalid dimensions are refused");
#endif
  Environment.ExitCode=fail==0?0:1;}
}
