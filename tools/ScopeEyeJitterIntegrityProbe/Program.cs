using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int failed;static void Check(bool ok,string s){Console.WriteLine((ok?"PASS ":"FAIL ")+s);if(!ok)failed++;}
 static void Main(){
  var empty=EyeDiagram.Build(new[]{5.0,5.0,5.0,5.0},8,2,0,0,8,8,-1,1);
  bool nanCrash=false;try {EyeDiagram.Build(new[]{-1.0,double.NaN,1.0},8,2,0,0,8,8,-2,2);}catch(IndexOutOfRangeException){nanCrash=true;}
  var none=TieAnalysis.Analyze(new double[20],8,2,.5);var one=TieAnalysis.Analyze(new double[]{0,0,1,1},8,2,.5);
  var fake=TieAnalysis.Analyze(new[]{0.0,double.PositiveInfinity,0.0,double.PositiveInfinity,0.0},8,2,.5);
  var noFloor=TieAnalysis.Analyze(new[]{0.0,1,0,1,0,1,0},8,2,.5);
  var dd=JitterClockRecovery.DecomposeDualDirac(none,2,.5);
  Console.WriteLine("empty eye: placed={0}, width={1}; invalid sample crash={2}; no-edge TIE={3}, single-edge TIE={4}, infinite-input edges={5}; unknown noise floor={6}; insufficient dual-dirac TJ={7}",empty.Placed,empty.EyeWidthSeconds,nanCrash,none.RmsSeconds,one.RmsSeconds,fake.EdgeCount,noFloor.FloorSeconds,dd.TjBer12Seconds);
#if BASELINE
  Check(empty.Placed==0&&empty.EyeWidthSeconds==.5,"baseline claims 100% eye opening with no plotted samples");
  Check(nanCrash,"baseline NaN sample indexes outside histogram and crashes eye analysis");
  Check(none.EdgeCount==0&&none.RmsSeconds==0&&one.EdgeCount==1&&one.RmsSeconds==0&&dd.TjBer12Seconds==0,"baseline reports zero jitter without enough observed edges");
  Check(fake.EdgeCount==4,"baseline turns infinite samples into artificial crossings");
  Check(double.IsNaN(noFloor.EdgeNoiseVoltsRms)&&noFloor.FloorSeconds==0&&!double.IsNaN(noFloor.TrueRmsSeconds),"baseline assigns zero when the noise floor cannot be estimated");
#else
  Check(empty.Placed==0&&double.IsNaN(empty.EyeWidthSeconds)&&double.IsNaN(empty.EyeHeightV),"an empty eye has unavailable opening dimensions");
  var n=EyeDiagram.Build(new[]{-1.0,double.NaN,1.0},8,2,0,0,8,8,-2,2);Check(n.Placed==2&&n.Dropped==1,"NaN is accounted as dropped without creating a histogram hit");
  var oneRail=EyeDiagram.Build(new[]{-.8,-.8,-.8,-.8},8,2,0,0,8,8,-1,1);Check(double.IsNaN(oneRail.EyeWidthSeconds),"a single-level record does not certify an eye opening");
  Check(double.IsNaN(none.RmsSeconds)&&double.IsNaN(none.PeakToPeakSeconds)&&double.IsNaN(one.RmsSeconds)&&double.IsNaN(dd.TjBer12Seconds),"insufficient edges leave TIE and Dual-Dirac estimates unavailable");
  Check(fake.EdgeCount==0&&double.IsNaN(fake.RmsSeconds),"infinite values cannot become threshold edges");
  Check(double.IsNaN(noFloor.EdgeNoiseVoltsRms)&&double.IsNaN(noFloor.FloorSeconds)&&double.IsNaN(noFloor.TrueRmsSeconds),"unmeasured noise floor and corrected jitter remain unavailable");
  Check(UiFormat.Time(double.NaN)=="—" && UiFormat.Value(double.NaN)=="—" && UiFormat.Value(.5)=="0.50", "UI formatting labels unavailable results rather than zero");
  var clean=JitterDemo.Generate(200,10,100,77,0,0);var good=TieAnalysis.Analyze(clean,200,10,0);var eye=EyeDiagram.Build(clean,200,10,0,0,20,20,-.6,.6);var enough=JitterClockRecovery.DecomposeDualDirac(good,10,0);
  Console.WriteLine("clean PRBS width: {0:R}",eye.EyeWidthSeconds);
  Check(good.EdgeCount>4&&good.RmsSeconds<1e-12&&eye.Placed==clean.Length&&Math.Abs(eye.EyeWidthSeconds-.095)<1e-12&&!double.IsNaN(enough.TjBer12Seconds),"clean PRBS retains histogram, TIE and dual-dirac results");
  double ui=1.0/1000000.0;var jitter=JitterDemo.Generate(20000000,1000000,2000,77,.02*ui,.04);
  var jitterEye=EyeDiagram.Build(jitter,20000000,1000000,0,0,100,120,-.6,.6);
  var jitterTie=TieAnalysis.Analyze(jitter,20000000,1000000,0);
  Check(jitterEye.Placed==jitter.Length&&jitterEye.EyeWidthSeconds>=.6*ui&&jitterEye.EyeWidthSeconds<=.97*ui&&jitterTie.RmsSeconds>=.4*.02*ui&&jitterTie.RmsSeconds<=2*.02*ui,"existing jittered demo control retains bounded eye and TIE behavior");
  bool invalid=false;try{EyeDiagram.Build(clean,200,10,double.NaN,0,20,20,-.6,.6);}catch(ArgumentException){invalid=true;}Check(invalid,"non-finite eye phase is rejected before indexing");
#endif
 Environment.ExitCode=failed==0?0:1;
 }
}
