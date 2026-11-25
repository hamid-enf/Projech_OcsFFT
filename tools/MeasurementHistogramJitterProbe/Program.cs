// Real Measurement Core: independent exact-rational fixtures and seeded data.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class Program {
 static int pass,fail;
 static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
 static bool Near(double a,double b,double tol){return !double.IsNaN(a)&&!double.IsInfinity(a)&&Math.Abs(a-b)<=tol;}
 static double Property(object obj,string name){var p=obj.GetType().GetProperty(name,BindingFlags.Public|BindingFlags.Instance);return p==null?double.NaN:(double)p.GetValue(obj,null);}
 static double Field(object obj,string name){var p=obj.GetType().GetField(name,BindingFlags.Public|BindingFlags.Instance);return p==null?double.NaN:(double)p.GetValue(obj);}
 static bool Refuses(Action a){try{a();return false;}catch(ArgumentException){return true;}}
 static double[] Wave(double[] rise){
  var a=new double[140];for(int i=0;i<a.Length;i++){double v=-1;foreach(double r in rise){double high=Math.Min(1,Math.Min(i-r,r+8.25-i));v=Math.Max(v,high);}a[i]=v;}return a;
 }
 public static int Main(string[] args){
  var x=new double[]{0,0,1,1,1,2};var h=WaveHistogram.Build(x,4);
  Check("legacy bin counts and moments retain their contract",h.TotalCount==6&&h.Counts[0]==2&&h.Counts[2]==3&&h.Counts[3]==1&&h.Mean==1&&Near(h.StdDev,Math.Sqrt(.3125),1e-15));
  Check("sample moments use actual values, not bin centers",Near(Property(h,"SampleMean"),5.0/6,1e-15)&&Near(Property(h,"SamplePopulationStdDev"),Math.Sqrt(17.0)/6,1e-15));
  var h2=WaveHistogram.Build(x,16);
  Check("sample mean and population sigma do not depend on bins",Near(Property(h,"SampleMean"),Property(h2,"SampleMean"),1e-15)&&Near(Property(h,"SamplePopulationStdDev"),Property(h2,"SamplePopulationStdDev"),1e-15));
  var flat=WaveHistogram.Build(new[]{1e308,1e308,1e308},8);
  Check("large flat values have finite bin and sample moments",flat.Mean==1e308&&flat.StdDev==0&&Property(flat,"SampleMean")==1e308&&Property(flat,"SamplePopulationStdDev")==0);
  double low=1e100, high=low+1e86;var offset=WaveHistogram.Build(new[]{low,low,high,high},4);
  Check("large offset with small span retains finite spread",Near(Property(offset,"SampleMean"),low+(high-low)/2,Math.Abs(high-low)*1e-14)&&Near(Property(offset,"SamplePopulationStdDev"),(high-low)/2,Math.Abs(high-low)*1e-14));
  Check("unrepresentable bin ranges are explicitly refused",Refuses(()=>WaveHistogram.Build(new[]{-double.MaxValue,double.MaxValue},2))&&Refuses(()=>WaveHistogram.Build(new[]{0.0,double.Epsilon},4)));
  Check("nonfinite values are refused",Refuses(()=>WaveHistogram.Build(new[]{0.0,double.NaN,1.0},4))&&Refuses(()=>WaveHistogram.Build(new[]{0.0,double.PositiveInfinity},4)));
  var rng=new Random(507);bool random=true;
  for(int trial=0;trial<1000&&random;trial++){
   int n=2+rng.Next(90);var a=new double[n];decimal sum=0,sq=0;
   for(int i=0;i<n;i++){a[i]=rng.Next(-20000,20001)/8.0;decimal z=(decimal)a[i];sum+=z;sq+=z*z;}
   decimal mean=sum/n,var=sq/n-mean*mean;var q=WaveHistogram.Build(a,2+rng.Next(64));
   random=Near(Property(q,"SampleMean"),(double)mean,2e-10)&&Near(Property(q,"SamplePopulationStdDev"),Math.Sqrt((double)var),2e-10);
  }
  Check("1000 seeded histograms agree with decimal sample oracle",random);
  double[] edges={10.25,30.75,51.25,71.75,93.25,114.75};
  var report=IeeePulseMetrics.Analyze(Wave(edges),1000,ThresholdSet.Relative10_50_90(),IeeeReferenceMode.PeakMinMax);
  Check("six known edge crossings yield five measured periods",report.CycleCount==5&&Near(report.OlsClockFrequencyHz,70000.0/1461,1e-9));
  Check("TIE RMS is OLS residual population over K edges",Near(report.TieRmsSeconds,Math.Sqrt(19.0/105)/1000,1e-12));
  Check("OLS residual standard error uses K minus two degrees",Near(Field(report,"TieResidualStdErrorSeconds"),Math.Sqrt(19.0/70)/1000,1e-12));
  Check("period population and C2C difference RMS use their own counts",Near(report.PeriodJitterRmsSeconds,Math.Sqrt(6.0/25)/1000,1e-12)&&Near(report.C2CJitterRmsSeconds,0.0005,1e-12));
  var minimal=IeeePulseMetrics.Analyze(Wave(new[]{10.25,30.75,51.25}),1000,ThresholdSet.Relative10_50_90(),IeeeReferenceMode.PeakMinMax);
  Check("three observed edges permit one-degree OLS residual error",minimal.CycleCount==2&&Near(Field(minimal,"TieResidualStdErrorSeconds"),0,1e-14));
  var shortOne=IeeePulseMetrics.Analyze(Wave(new[]{10.25,30.75}),1000,ThresholdSet.Relative10_50_90(),IeeeReferenceMode.PeakMinMax);
  Check("no OLS residual error for fewer than three edges",shortOne.CycleCount==1&&shortOne.GetType().GetField("TieResidualStdErrorSeconds")!=null&&double.IsNaN(Field(shortOne,"TieResidualStdErrorSeconds")));
  double[] poison=Wave(edges);poison[20]=double.NaN;var partial=IeeePulseMetrics.Analyze(poison,1000,ThresholdSet.Relative10_50_90(),IeeeReferenceMode.PeakMinMax);
  Check("invalid sample withholds OLS residual error and cycles",partial.NonFiniteSamples==1&&partial.CycleCount==0&&partial.GetType().GetField("TieResidualStdErrorSeconds")!=null&&double.IsNaN(Field(partial,"TieResidualStdErrorSeconds")));
  Console.WriteLine("MEASUREMENT HISTOGRAM/JITTER: "+pass+" passed / "+fail+" failed (synthetic, not WPF/board)");return fail==0?0:1;
 }
}
