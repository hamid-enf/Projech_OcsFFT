using System;
using Enf.OcsFFT.Core.Signals;
class Program {
 static int fail;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)fail++;}
 static void Main(){
   var meter=new RunningMeasurements();
   for(int i=0;i<8;i++) {var result=new TriggeredCaptureResult{Triggered=true,TriggerAbsoluteIndex=10000+1000*i,TriggerIndexInWindow=1,Windows=new[]{new double[]{0,1,0}}}; MeterHarness.Feed(meter,result,4);}
   var noIndex=new RunningMeasurements();
   for(int i=0;i<4;i++) {noIndex.ResetRecord();MeterHarness.Feed(noIndex,new TriggeredCaptureResult{Triggered=false,TriggerAbsoluteIndex=-1,Windows=new[]{new double[]{0,1,0}}},1);}
   Console.WriteLine("Unindexed captured windows: {0:R} Hz",noIndex.FrequencyHz(1000));
#if BASELINE
   Check(noIndex.FrequencyHz(1000)>0,"baseline sews unindexed capture windows together");
#else
   Check(noIndex.FrequencyHz(1000)==0,"unindexed capture windows cannot imply continuity");
   Check(MeterHarness.Freq(0)=="—" && MeterHarness.Duty(noIndex,0)=="—", "unavailable period and duty are labelled as unavailable");
   Check(MeterHarness.Freq(50)=="50.0 Hz", "a measured frequency retains its numeric label");
#endif
   double observed=meter.FrequencyHz(925);Console.WriteLine("One edge/capture, 1000 raw samples between captures: observed {0:R} Hz (3.7 Hz only if no cycles were missed)",observed);
#if BASELINE
   Check(Math.Abs(observed-.925)<1e-9,"baseline mixes raw index and decimated meter clock");
#else
   Check(observed==0,"unobserved cross-window cycles are not claimed after the continuity fix");
   Check(MeterHarness.Start(10000,1,4)==2499,"raw trigger index maps to output-grid start");
   var adjacent=new RunningMeasurements();
   for(int i=0;i<3;i++) MeterHarness.Feed(adjacent,new TriggeredCaptureResult{Triggered=true,TriggerAbsoluteIndex=4+12*i,TriggerIndexInWindow=1,Windows=new[]{new double[]{0,1,0}}},4);
   Check(Math.Abs(adjacent.FrequencyHz(925)-925.0/3)<1e-9,"adjacent decimated windows retain the output-grid continuity and frequency");
   Check(MeterHarness.Start(10000,1,1)==9999,"factor 1 retains raw-grid indexing");
   Check(MeterHarness.Start(10003,1,4)==2499,"unaligned raw trigger is floored to output tick");
   Check(MeterHarness.Start(2,2,4)==0,"near-origin window start clamps to zero");
   var inside=new RunningMeasurements();MeterHarness.Feed(inside,new TriggeredCaptureResult{Triggered=true,TriggerAbsoluteIndex=1000,TriggerIndexInWindow=1,Windows=new[]{new double[]{0,1,0,1,0,1,0}}},4);
   Check(Math.Abs(inside.FrequencyHz(925)-462.5)<1e-9,"within-window periods are unchanged");
#endif
   Environment.ExitCode=fail==0?0:1;
 }
}
