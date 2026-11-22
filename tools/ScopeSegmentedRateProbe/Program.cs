using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;
class FakeSource : ISampleSource {public double SampleRateHz{get;set;} public long SamplesEmitted{get{return 0;}} public double[] Generate(int n){return new double[n];} public void Reset(){}}
class Program {
 static int fail;static void Check(bool ok,string n){Console.WriteLine((ok?"PASS ":"FAIL ")+n);if(!ok)fail++;}
 static SegmentedCollector Capture(){var c=new SegmentedCollector(new EdgeStreamTrigger(.5,TriggerEdge.Rising),20,20,1,0,0);for(int i=0;i<150&&!c.Finished;i++)c.Feed(i,i%74<37?0:1);return c;}
 static void Main(){var c=Capture();Check(c.SegmentCount==1 && c.Segments()[0].Samples.Length==40,"real collector returns a 40-point raw segment");
#if BASELINE
  var h=new SegmentHarness(new FakeSource{SampleRateHz=3700},925,4);h.Publish(c);
  double actual=(h.Count-1)/3700.0,shown=(h.Count-1)/h.DisplayRate;
  Console.WriteLine("40 raw samples: actual span={0:R}s, plotted span={1:R}s, history group centre={2:R}s",actual,shown,h.Center);
  Check(h.DisplayRate==925 && Math.Abs(shown/actual-4)<1e-12,"baseline displays raw segmented samples at a four-times slower clock");
  Check(h.HistoryRate==3700 && h.Center>0,"baseline saves a raw segment with a decimation group-centre shift");
#else
  string msg=SegmentHarness.Refusal(true,4);
  Check(msg!=null && msg.Contains("below") && msg.Contains("Segmented off"),"low-rate segmented run is explicitly refused with actionable guidance");
  Check(SegmentHarness.Refusal(false,4)==null && SegmentHarness.Refusal(true,1)==null,"normal low-rate and raw-rate segmented runs remain admitted");
  var h=new SegmentHarness(new FakeSource{SampleRateHz=3700},3700,1);h.Publish(c);
  Check(h.DisplayRate==3700 && h.HistoryRate==3700 && h.Center==0 && h.Count==40,"full-rate segmented publication and history keep the raw clock");
#endif
  Environment.ExitCode=fail==0?0:1;
 }
}
