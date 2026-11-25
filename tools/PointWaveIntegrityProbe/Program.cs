// Product PointWave with independent rational and shape-property oracles.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
 static int pass,fail;
 static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
 static bool Near(double a,double b){return Math.Abs(a-b)<1e-10*Math.Max(1,Math.Max(Math.Abs(a),Math.Abs(b)));}
 static bool IsFinite(double x){return !double.IsNaN(x)&&!double.IsInfinity(x);}
 static List<WavePoint> P(params double[] x){var p=new List<WavePoint>();for(int i=0;i<x.Length;i+=2)p.Add(new WavePoint((int)x[i],x[i+1]));return p;}
 static bool Reject(PointInterpolation mode,List<WavePoint> p){try{PointWave.Build(p,mode,9);return false;}catch(ArgumentException){return true;}}
 public static int Main()
 {
  var legacy=P(0,0,4,4,8,8);var smooth=PointWave.Build(legacy,PointInterpolation.Smooth,9);var lin=PointWave.Build(legacy,PointInterpolation.Linear,9);var step=PointWave.Build(legacy,PointInterpolation.Step,9);
  Check("legacy smooth stays raised cosine",Near(smooth[1],2*(1-Math.Cos(Math.PI/4)))&&Near(smooth[5],4+2*(1-Math.Cos(Math.PI/4))));
  Check("legacy linear and step remain unchanged",Near(lin[1],1)&&Near(lin[5],5)&&step[1]==0&&step[5]==4);
  PointInterpolation mode;bool present=Enum.TryParse("MonotoneCubic",out mode);
  Check("optional monotone cubic mode exists",present);
  if(!present){Console.WriteLine("POINT WAVE INTEGRITY: "+pass+" passed / "+fail+" failed (synthetic Core)");return 1;}
  var linear=PointWave.Build(legacy,mode,9);bool straight=true;for(int i=0;i<9;i++)straight &= Near(linear[i],i);
  Check("collinear nonzero slopes remain a straight line rather than flat anchors",straight);
  var two=PointWave.Build(P(2,3,6,7),mode,9);
  Check("two anchors use the linear limit and constant outside holds",Near(two[0],3)&&Near(two[2],3)&&Near(two[3],4)&&Near(two[5],6)&&Near(two[6],7)&&Near(two[8],7));
  var irregular=PointWave.Build(P(0,0,3,6,7,8),mode,8);
  Check("uneven-spacing PCHIP agrees with independent exact fractions",Near(irregular[1],2728.0/1071)&&Near(irregular[2],4997.0/1071)&&Near(irregular[4],1843.0/272)&&Near(irregular[5],126.0/17)&&Near(irregular[6],2133.0/272));
  var turn=PointWave.Build(P(0,0,5,4,10,0,15,0,20,-2),mode,21);bool bounded=true;
  for(int i=0;i<20;i++){double low=i<5?0:i<10?0:i<15?0:-2;double high=i<5?4:i<10?4:i<15?0:0;bounded &= turn[i]>=low-1e-12&&turn[i]<=high+1e-12;}
  Check("local extrema and flat intervals do not overshoot",bounded&&turn[5]==4&&turn[10]==0&&turn[15]==0&&turn[20]==-2);
  var crest=PointWave.Build(P(0,0,1000,1,2000,0),mode,2001);
  Check("extremum has a zero PCHIP tangent from both sides",Math.Abs(crest[1000]-crest[999])<5e-6&&Math.Abs(crest[1001]-crest[1000])<5e-6);
  bool randomOk=true;var r=new Random(505);int trials=4000;
  for(int q=0;q<trials;q++){
   var pts=new List<WavePoint>();int pos=0;double value=r.Next(-2000,2001)/10.0;pts.Add(new WavePoint(pos,value));int n=r.Next(3,10);
   for(int k=1;k<n;k++){pos+=r.Next(2,20);value+=r.Next(-150,151)/10.0;pts.Add(new WavePoint(pos,value));}
   double[] got=PointWave.Build(pts,mode,pos+1);
   for(int k=0;k<n-1;k++){int a=pts[k].Index,b=pts[k+1].Index;double lo=Math.Min(pts[k].Value,pts[k+1].Value),hi=Math.Max(pts[k].Value,pts[k+1].Value);randomOk &= got[a]==pts[k].Value&&got[b]==pts[k+1].Value;for(int i=a;i<=b;i++){randomOk &= IsFinite(got[i])&&got[i]>=lo-1e-9&&got[i]<=hi+1e-9;if(i>a)randomOk &= pts[k+1].Value>=pts[k].Value ? got[i]>=got[i-1]-1e-9 : got[i]<=got[i-1]+1e-9;}}
  }
  Check("4000 seeded irregular monotone segments stay within anchors",randomOk);
  Check("nonfinite and overflowing derivatives are refused rather than invented",Reject(mode,P(0,double.NaN,8,1))&&Reject(mode,P(0,double.MaxValue,8,-double.MaxValue))&&Reject(mode,P(0,0,8,double.PositiveInfinity)));
  Check("input anchors are not mutated",legacy[0].Value==0&&legacy[1].Value==4&&legacy[2].Value==8);
  Console.WriteLine("POINT WAVE INTEGRITY: "+pass+" passed / "+fail+" failed (synthetic Core)");return fail==0?0:1;
 }
}
