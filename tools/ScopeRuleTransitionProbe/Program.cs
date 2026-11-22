using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int failed;static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)failed++;}
 static WaveformRule Rule(WaveformRuleKind kind,double lo,double hi){return new WaveformRule{Kind=kind,LowLevel=.2,HighLevel=.8,MinSeconds=lo,MaxSeconds=hi,Mode=WaveformWidthMode.Inside};}
 static void Main(){double[] up={0,.3,0,.3,.7,1};double[] down={1,.7,1,.7,.3,0};
 var r=WaveformRules.FindAll(up,1,Rule(WaveformRuleKind.RiseTime,3.5,4),0,5);var f=WaveformRules.FindAll(down,1,Rule(WaveformRuleKind.FallTime,3.5,4),0,5);
 Console.WriteLine("aborted then completed transition: long-rise hits={0}; long-fall hits={1}",r.Count,f.Count);
#if BASELINE
 Check(r.Count==1&&r[0].SampleIndex==1&&f.Count==1&&f[0].SampleIndex==1,"baseline pairs an abandoned transition with the later edge");
#else
 Check(r.Count==0&&f.Count==0,"re-anchored transitions cannot reuse an earlier incomplete edge");
 var r2=WaveformRules.FindAll(up,1,Rule(WaveformRuleKind.RiseTime,1.5,2),0,5);var f2=WaveformRules.FindAll(down,1,Rule(WaveformRuleKind.FallTime,1.5,2),0,5);
 Check(r2.Count==1&&r2[0].SampleIndex==3&&f2.Count==1&&f2[0].SampleIndex==3,"later complete rises and falls retain their true anchor");
 var jumps=new double[]{0,1,0,1};var instant=WaveformRules.FindAll(jumps,1,Rule(WaveformRuleKind.RiseTime,.5,.7),0,3);Check(instant.Count==2&&instant[0].SampleIndex==1&&instant[1].SampleIndex==3,"same-sample full-range rises still match twice");
#endif
 Environment.ExitCode=failed==0?0:1;}
}
