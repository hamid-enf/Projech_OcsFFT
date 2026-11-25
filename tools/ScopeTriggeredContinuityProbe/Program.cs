using System;
using Enf.OcsFFT.Core.Signals;
class Program {
 static int failures;
 static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
 static double[] Slice(double[] x,int i,int n){var v=new double[n];Array.Copy(x,i,v,0,n);return v;}
 static void Main(){
  var fast=new double[83];var slow=new double[83];
  for(int i=0;i<fast.Length;i++){fast[i]=i%10==1?1:0;slow[i]=i%20==1?1:0;}
  var m=new RunningMeasurements();bool identical=true;
  for(int i=0;i<=80;i+=20){var a=Slice(fast,i,3);var b=Slice(slow,i,3);for(int k=0;k<3;k++)identical &= a[k]==b[k];m.ResetRecord();m.AddWindow(a,i);}
  double hz=m.FrequencyHz(1000), duty=m.Duty;
  Console.WriteLine("100 Hz vs 50 Hz sources, identical short capture samples: reported {0:R} Hz, duty {1:R}",hz,duty);
  Check(identical,"100 Hz and 50 Hz acquisitions are observationally identical");
#if BASELINE
  Check(Math.Abs(hz-50)<1e-9 && duty>0,"baseline guesses 50 Hz and duty from unobserved intervals");
#else
  Check(hz==0 && duty==0,"unknown intervals cannot create a frequency or duty reading");
#endif
  var full=new RunningMeasurements();full.AddWindow(Slice(fast,0,43),0);double real=full.FrequencyHz(1000);
  Check(Math.Abs(real-100)<1e-9,"fully observed multiple cycles retain correct frequency");
  var seam=new RunningMeasurements();seam.AddWindow(new double[]{0,1,0},0);seam.AddWindow(new double[]{1,0,1,0},100);
  Console.WriteLine("gap with first post-gap sample high: frequency {0:R} Hz",seam.FrequencyHz(1000));
#if BASELINE
  Check(seam.FrequencyHz(1000)>0,"baseline interpolates a false edge from a different captured window");
#else
  Check(seam.FrequencyHz(1000)==0,"gap does not fabricate an edge at the first high post-gap sample");
  var cont=new RunningMeasurements();cont.AddWindow(new double[]{0,1,0},0);cont.AddWindow(new double[]{1,0,1,0},3);
  Check(Math.Abs(cont.FrequencyHz(1000)-500)<1e-9,"truly adjacent windows retain continuous edge counting");
  var overlap=new RunningMeasurements();overlap.AddWindow(new double[]{0,1,0,1,0},0);overlap.ResetRecord();overlap.AddWindow(new double[]{1,0,1},1);
  Check(overlap.Count==3 && overlap.FrequencyHz(1000)==0,"overlap starts a fresh edge epoch, preserving the complete current record");
  var rewind=new RunningMeasurements();rewind.AddWindow(new double[]{0,1,0,1,0},10);rewind.ResetRecord();rewind.AddWindow(new double[]{0,1,0,1,0},0);
  Check(Math.Abs(rewind.FrequencyHz(1000)-500)<1e-9,"rewound capture uses its own contiguous samples");
#endif
  var repeated=new RunningMeasurements();for(int pos=0;pos+3<fast.Length;pos++) {repeated.ResetRecord();repeated.AddWindow(Slice(fast,pos,3),pos);}
  Console.WriteLine("100 Hz source, overlapping 3-sample windows advancing by 1: {0:R} Hz",repeated.FrequencyHz(1000));
#if BASELINE
  Check(Math.Abs(repeated.FrequencyHz(1000)-500)<1e-9,"baseline retimes repeatedly observed samples on a forward-only clock");
#else
  Check(repeated.FrequencyHz(1000)==0,"overlapping partial windows cannot mint an artificial frequency");
#endif
  Environment.ExitCode=failures==0?0:1;
 }
}
