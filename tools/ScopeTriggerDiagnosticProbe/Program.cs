using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int errors;static void Check(bool b,string s){Console.WriteLine((b?"PASS ":"FAIL ")+s);if(!b)errors++;}
 static string D(double[] x,int type,double lo,double hi,double max){return TriggerFeasibility.Diagnose(x,10,type,1,lo,hi,0,0,max,0,1);}
 static void Main(){double[] flat={0,0,0,0};var timeout=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Timeout,Level=1,MinSeconds=.2},10,0);long h=-1;for(int i=0;i<flat.Length;i++){long q=timeout.Feed(i,flat[i]);if(q>=0)h=q;}string dt=D(flat,5,0,0,.2);
 double[] edge={0,1};var rise=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.RiseTime,LowLevel=.2,HighLevel=.8,MinSeconds=0,MaxSeconds=.08},10,0);rise.Feed(0,0);long rh=rise.Feed(1,1);string dr=D(edge,7,.2,.8,.08);
 double[] pulse={0,2,2,0};var width=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Width,Level=1,Polarity=WaveformPolarity.Positive,Mode=WaveformWidthMode.Outside,MinSeconds=0,MaxSeconds=.08},10,0);long ph=-1;for(int i=0;i<pulse.Length;i++){long q=width.Feed(i,pulse[i]);if(q>=0)ph=q;}string dp=D(pulse,1,0,0,.08);
 Console.WriteLine("timeout actual hit={0}, diagnosis={1}; fractional rise hit={2}, diagnosis={3}; greater-than pulse hit={4}, diagnosis={5}",h,dt,rh,dr,ph,dp);
#if BASELINE
 Check(h==2&&dt!=null&&dt.Contains("above"),"baseline claims an actual quiet timeout cannot fire because level is outside span");Check(rh==1&&dr!=null&&dr.Contains("shorter"),"baseline rejects a valid interpolated sub-sample rise");Check(ph>=0&&dp!=null&&dp.Contains("shorter"),"baseline rejects greater-than pulse using an irrelevant upper bound");
#else
 Check(h==2&&dt==null,"a quiet timeout is possible even when the level is outside the waveform span");Check(rh==1&&dr==null,"fractional rise is not ruled out by integer sample spacing");Check(ph>=0&&dp==null,"greater-than pulse is not ruled out by an irrelevant upper bound");
 Check(D(new[]{0.0,0.0},0,0,0,.2)!=null,"an actually unreachable edge level remains diagnosed");
#endif
 Environment.ExitCode=errors==0?0:1; }
}
