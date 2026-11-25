using System;using Enf.OcsFFT.Core.Signals;
partial class Program{
 static int Main(){int fail=0;Action<bool,string> check=(b,m)=>{Console.WriteLine((b?"PASS ":"FAIL ")+m);if(!b)fail++;};
 var x=new[]{-.1,.1};double h=Input(0,TriggerCoupling.DC,1,.25);string d=TriggerFeasibility.Diagnose(x,10,0,0,0,0,h,0,0,0,1);var edge=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Edge,Level=0},10,0);edge.Feed(0,x[0]);long hit=edge.Feed(1,x[1]);
 double lim=.1-1e-11;var g=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Glitch,Level=.5,MaxSeconds=lim,GlitchPolarityEnabled=true,Polarity=WaveformPolarity.Positive},10,0);double[] p={0,1,0};long gh=-1;for(int i=0;i<p.Length;i++){long t=g.Feed(i,p[i]);if(t>=0)gh=t;}string gd=TriggerFeasibility.Diagnose(p,10,4,.5,0,0,0,0,lim,0,1);
 Console.WriteLine("dc edge hit={0} input hysteresis={1} diagnosis={2}; boundary glitch hit={3} diagnosis={4}",hit,h,d,gh,gd);
#if BASELINE
 check(hit==1&&d!=null,"baseline feeds stale advanced hysteresis into DC edge diagnosis");check(gh==2&&gd!=null&&gd.Contains("shorter"),"baseline rules out a tolerance-accepted one-sample glitch");
#else
 check(hit==1&&d==null,"DC edge diagnosis ignores stale family hysteresis");check(Input(0,TriggerCoupling.NoiseReject,1,.25)==.25&&Input(1,TriggerCoupling.DC,1,.25)==1,"noise reject and advanced families use their own bands");check(gh==2&&gd==null,"glitch diagnosis honors engine boundary tolerance");check(TriggerFeasibility.Diagnose(p,10,4,.5,0,0,0,0,.05,0,1)!=null,"unambiguously sub-sample glitch remains diagnosed");
#endif
 return fail==0?0:1;}}
