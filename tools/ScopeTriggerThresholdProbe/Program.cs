using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int errors; static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)errors++;}
 static void Main(){var t=ThresholdSet.Absolute(.2,.5,.8);double neg=ThresholdMath.NegativeWidth(new double[]{1,0,1},1,0,2,t);double duty=ThresholdMath.DutyCycle(new double[]{1,0,1,1,0,0,0,1},1,0,7,t);
 double rise=ThresholdMath.RiseTime(new double[]{.5,1,0,.3,1},1,0,4,t);double fall=ThresholdMath.FallTime(new double[]{.5,0,1,.7,0},1,0,4,t);
 int a=EdgeTrigger.Find(new double[]{-1,double.PositiveInfinity},1,0,TriggerEdge.Rising);var trigger=new EdgeStreamTrigger(0,TriggerEdge.Rising,TriggerCoupling.AC,.1,1,1000); long[] hit=new long[5];double[] x={0,double.NaN,0,-1,1};for(int i=0;i<x.Length;i++)hit[i]=trigger.Feed(i,x[i]);
 var both=new EdgeStreamTrigger(.5,TriggerEdge.Both,TriggerCoupling.DC,.1,1,1000);int fires=0;double[] toggles={0,1,0,1};for(int i=0;i<toggles.Length;i++)if(both.Feed(i,toggles[i])>=0)fires++;
 int noise=EdgeTrigger.Find(new double[]{0,1},1,.5,TriggerEdge.Rising,TriggerCoupling.NoiseReject,.1,1,1000);
 bool crash=false;int none=-9;try{none=EdgeTrigger.Find(new double[]{-1,1},5,0,TriggerEdge.Rising,TriggerCoupling.NoiseReject,.1,1,1000);}catch(IndexOutOfRangeException){crash=true;}
 Console.WriteLine("negative pulse={0:R}, duty={1:R}; infinite edge={2}; AC after gap last hit={3}; out-of-range crashes={4}",neg,duty,a,hit[4],crash);
#if BASELINE
 Check(double.IsNaN(rise)&&double.IsNaN(fall),"baseline stops after an incomplete first edge despite a later complete transition");
 Check(double.IsNaN(neg),"baseline skips the first complete low pulse in a high-start window");
 Check(a==1,"baseline treats infinity as an edge observation");
 Check(hit[4]<0,"baseline AC coupling never recovers after a missing sample");
 Check(crash,"baseline coupled array edge search indexes past the end of an empty search range");
 Check(noise==-1,"baseline noise-reject ignores the initial qualifying arm sample");
 Check(fires==2,"baseline coupled both-edge trigger misses an adjacent edge after firing");
#else
 Check(!double.IsNaN(rise)&&!double.IsNaN(fall)&&rise>0&&fall>0,"rise/fall search proceeds to the first fully observed edge");
 Check(Math.Abs(neg-1)<1e-12,"complete negative pulse does not need an earlier rising edge");
 Check(Math.Abs(duty-2.0/5)<1e-12,"duty uses widths from the same rising-anchored cycle");
 Check(a==-1,"non-finite observations cannot become edges");
 Check(hit[4]==4,"AC coupling resets on a missing sample and recovers on the next finite epoch");
 Check(!crash&&none==-1,"coupled array search after the end is an empty result");
 Check(noise==1,"noise reject arms from the first observed qualifying sample");
 Check(fires==3,"coupled both-edge trigger retains the just-observed sample after firing");
 Check(EdgeTrigger.Find(new double[]{-1,1},1,0,TriggerEdge.Rising)==1,"ordinary finite rising edge remains detected");
 double[] bothWiggle={.6,.52,.48,.52,.48,0,1,0};Check(EdgeTrigger.Find(bothWiggle,1,.5,TriggerEdge.Both,TriggerCoupling.NoiseReject,.05,2,48000)==2,"existing both-edge fixture now arms from its initial high sample");
 var noiseBoth=new EdgeStreamTrigger(.5,TriggerEdge.Both,TriggerCoupling.NoiseReject,.1,1,1000);int noiseFires=0;for(int i=0;i<toggles.Length;i++)if(noiseBoth.Feed(i,toggles[i])>=0)noiseFires++;Check(noiseFires==3,"noise-reject both-edge rearms after every qualifying edge");
 var hf=new EdgeStreamTrigger(.5,TriggerEdge.Both,TriggerCoupling.HfReject,.1,2,1000);var hfx=new double[]{0,0,1,1,0,0,1,1};var h= new System.Collections.Generic.List<long>();for(int i=0;i<hfx.Length;i++){long v=hf.Feed(i,hfx[i]);if(v>=0)h.Add(v);}Check(h.Count==3&&h[0]==2&&h[1]==4&&h[2]==6,"HF-reject confirms each stable crossing once and retains prior run");
 var ac=new EdgeStreamTrigger(0,TriggerEdge.Rising,TriggerCoupling.AC,.1,1,1000);double[] data=new double[60];for(int i=25;i<32;i++)data[i]=-1;for(int i=33;i<42;i++)data[i]=-1;int acFires=0;for(int i=0;i<data.Length;i++)if(ac.Feed(i,data[i])>=0)acFires++;Check(acFires==2,"AC filter remains continuous across fires and retains the next crossing");
#endif
 Environment.ExitCode=errors==0?0:1;}
}
