using System;
using Enf.OcsFFT.Core.Signals;
class Program {
 static int fail;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)fail++;}
 static void Main(){
   var meter=new RunningMeasurements();
   for(int i=0;i<8;i++) {var result=new TriggeredCaptureResult{Triggered=true,TriggerAbsoluteIndex=10000+1000*i,TriggerIndexInWindow=1,Windows=new[]{new double[]{0,1,0}}}; MeterHarness.Feed(meter,result,4);}
   double observed=meter.FrequencyHz(925);Console.WriteLine("One edge/capture, 1000 raw samples between captures: observed {0:R} Hz; expected 3.7 Hz",observed);
#if BASELINE
   Check(Math.Abs(observed-.925)<1e-9,"baseline mixes raw index and decimated meter clock");
#else
   Check(Math.Abs(observed-3.7)<1e-9,"decimated trigger windows use the output-grid index");
   Check(MeterHarness.Start(10000,1,1)==9999,"factor 1 retains raw-grid indexing");
   Check(MeterHarness.Start(10003,1,4)==2499,"unaligned raw trigger is floored to output tick");
   Check(MeterHarness.Start(2,2,4)==0,"near-origin window start clamps to zero");
   var inside=new RunningMeasurements();MeterHarness.Feed(inside,new TriggeredCaptureResult{Triggered=true,TriggerAbsoluteIndex=1000,TriggerIndexInWindow=1,Windows=new[]{new double[]{0,1,0,1,0,1,0}}},4);
   Check(Math.Abs(inside.FrequencyHz(925)-462.5)<1e-9,"within-window periods are unchanged");
#endif
   Environment.ExitCode=fail==0?0:1;
 }
}
