using System;
using Enf.OcsFFT.Core.Signals;
class Program
{
 static int failed;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failed++;}
 static double[] Tone(double frequency,double phase,int count) {var x=new double[count];for(int i=0;i<count;i++)x[i]=Math.Sin(2*Math.PI*frequency*i/1000+phase);return x;}
 static double F(double[] x){return MeasurementMath.Frequency(x,1000,0,x.Length-1);}
 static void Main(){
   var x=Tone(400,0,65536);var p=AutoSet.Plan(x,0,x.Length-1,1000,new[]{.1,.5,1.0},new[]{.0005,.001,.002,.005,.01,.1},10,8);
   Console.WriteLine("400 Hz sine / 1000 S/s: static={0:R}, AutoSet={1:R}",F(x),p.MeasuredHz);
   Console.WriteLine("Sparse 12-sample result: {0:R}", F(Tone(400,0,12)));
#if BASELINE
   Check(Math.Abs(F(x)-400)>10 && Math.Abs(p.MeasuredHz-400)>10,"baseline median-of-short-periods produces a 4.7% bias");
#else
   Check(Math.Abs(F(x)-400)<0.1 && Math.Abs(p.MeasuredHz-400)<0.1,"subsample phase jitter does not systematically bias a 400 Hz tone");
   double maxError=0;
   foreach(double f in new[]{150.0,225.0,275.0,300.0,350.0,375.0,400.0,420.0,440.0,450.0})
    foreach(double phase in new[]{0.0,0.17,1.23,2.87}) {double actual=F(Tone(f,phase,12000));maxError=Math.Max(maxError,Math.Abs(actual-f));}
   Console.WriteLine("maximum error over tested high-frequency sinusoids: {0:R} Hz",maxError);
   Check(maxError<0.5,"high-rate sinusoid phase sweep recovers the true periods");
   double squareError=0;
   foreach(double f in new[]{150.0,225.0,275.0,300.0,350.0,375.0,400.0,420.0,440.0})
    foreach(double phase in new[]{0.0,0.13,0.31}) {var sq=new double[12000];for(int i=0;i<sq.Length;i++)sq[i]=((i*f/1000+phase)%1)<.5 ? 1 : -1; squareError=Math.Max(squareError,Math.Abs(F(sq)-f));}
   Console.WriteLine("maximum error over tested high-frequency square waves: {0:R} Hz",squareError);
   Check(squareError<0.5,"the one-sample period dither of a sampled square also averages correctly");

   var glitch=new double[4000];for(int i=0;i<glitch.Length;i++)glitch[i]=i%4<2?1:-1;glitch[2001]=-1;glitch[2002]=1;
   Check(Math.Abs(F(glitch)-250)<1e-9,"single double-cross glitch remains rejected");
   var dropout=new double[4000];for(int i=0;i<dropout.Length;i++)dropout[i]=i%4<2?1:-1;dropout[2000]=-1;dropout[2001]=-1;
   Check(Math.Abs(F(dropout)-250)<1e-9,"one missing pulse remains an excluded dropout interval");
   double noiseError=0;for(int seed=0;seed<8;seed++) {var rng=new Random(seed);var noisy=Tone(350,.31,12000);for(int i=0;i<noisy.Length;i++)noisy[i]+=.01*(rng.NextDouble()*2-1);noiseError=Math.Max(noiseError,Math.Abs(F(noisy)-350));}
   Console.WriteLine("maximum error across eight low-noise seeds: {0:R} Hz",noiseError);
   Check(noiseError<0.5,"low-noise short-period sine remains stable across seeds");
   var slow=Tone(20,0,5000);Check(Math.Abs(F(slow)-20)<0.01,"longer-period baseline remains unchanged");
   Check(double.IsNaN(F(new[]{0.0,1,0,double.NaN,1})),"non-finite seam still blocks false period");
   double sparse=F(Tone(400,0,12));
   Check(Math.Abs(sparse-400)<1,"with fewer than five intervals the estimator deliberately retains the original median");
   double tooFast=F(Tone(480,0,12000));
   Check(double.IsNaN(tooFast),"an over-Nyquist crossing estimate is refused instead of reported");
   Console.WriteLine("Known near-Nyquist limitation: 490 Hz sine reads {0:R} Hz", F(Tone(490,0,12000)));
   var gap=Tone(400,0,12000);gap[6000]=double.NaN;Check(Math.Abs(F(gap)-400)<0.1,"only in-epoch intervals vote across a missing sample");
#endif
   Environment.ExitCode=failed==0?0:1;
 }
}
