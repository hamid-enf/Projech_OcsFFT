using System;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
class FakeSource : ISampleSource {public double SampleRateHz{get;set;} public long SamplesEmitted{get{return 0;}} public double[] Generate(int n){return new double[n];} public void Reset(){} }
class Program {
 static int fail;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)fail++;}
 static void Main(){
  double[] raw=new double[37000];for(int i=0;i<raw.Length;i++)raw[i]=Math.Sin(2*Math.PI*50*i/3700.0);
  var r=TriggeredDecimation.DecimateResult(new TriggeredCaptureResult{Triggered=true,TriggerIndexInWindow=400,TriggerAbsoluteIndex=10000,Windows=new[]{raw}},4);
  var h=new HistoryHarness(new FakeSource{SampleRateHz=3700});h.Push(r,4,1);HistoryEntry e=h.Latest;
  double f=MeasurementMath.Frequency(e.Channels[0],e.SampleRateHz,0,e.Channels[0].Length-1);
  Console.WriteLine("Captured 50 Hz on a 925 S/s grid; saved rate={0:R}, replay interpretation={1:R} Hz",e.SampleRateHz,f);
#if BASELINE
  Check(e.SampleRateHz==3700 && Math.Abs(f-200)<1,"baseline labels a decimated history record with the raw source clock");
#else
  Check(e.SampleRateHz==925 && Math.Abs(f-50)<.2,"history records the decimated clock and preserves waveform frequency");
  Check(h.Offset(e.Id)==100 && Math.Abs(h.Center(e.Id)-3.0/7400)<1e-12,"history preserves output-grid trigger offset and group centre");
  Check(object.ReferenceEquals(e.Channels[0],r.Windows[0]),"history stores the same coupled output window");
  var full=new TriggeredCaptureResult{Triggered=true,TriggerIndexInWindow=2,Windows=new[]{new double[]{0,1,0,1}}};h.Push(full,1,1);
  Check(h.Latest.SampleRateHz==3700 && h.Center(h.Latest.Id)==0,"factor one retains the source sample rate and zero group shift");
  int before=h.Count;h.RetireBefore=2;h.Push(r,4,1);Check(h.Count==before,"retired trigger generations cannot publish to history");
#endif
  Environment.ExitCode=fail==0?0:1;
 }
}
