using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int failed;static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)failed++;}
 static int ArrayHit(double seconds){var rule=new WaveformRule{Kind=WaveformRuleKind.Timeout,Level=.5,MinSeconds=seconds};var hit=WaveformRules.FindFirst(new double[8],10,rule,0,7);return hit==null?-1:hit.SampleIndex;}
 static long StreamHit(double seconds){var rule=new WaveformRule{Kind=WaveformRuleKind.Timeout,Level=.5,MinSeconds=seconds};var t=new WaveformRuleStream(rule,10,0);for(int i=0;i<8;i++){long hit=t.Feed(i,0);if(hit>=0)return hit;}return -1;}
 static void Main(){int a=ArrayHit(.25),b=ArrayHit(.14),c=ArrayHit(.01);long x=StreamHit(.25),y=StreamHit(.14),z=StreamHit(.01);
 Console.WriteLine("minimum .25/.14/.01 seconds at 10 Hz: array {0}/{1}/{2}; stream {3}/{4}/{5}",a,b,c,x,y,z);
#if BASELINE
 Check(a==2&&b==1&&c==0&&x==2&&y==1&&z==0,"baseline reports timeout before its configured minimum");
#else
 Check(a==3&&b==2&&c==1&&x==3&&y==2&&z==1,"array and live timeout wait for the first sample at or beyond the minimum");
 Check(ArrayHit(.3)==3&&StreamHit(.3)==3,"exact-grid timeout remains exact");
 Check(ArrayHit(double.PositiveInfinity)==-1&&StreamHit(double.PositiveInfinity)==-1,"unbounded timeout cannot fire");
#endif
 Environment.ExitCode=failed==0?0:1;}
}
