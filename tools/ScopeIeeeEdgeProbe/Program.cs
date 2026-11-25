using System;using Enf.OcsFFT.Core.Signals;
class Program{static int Main(){var x=new double[]{.5,1,0,.3,1};var r=IeeePulseMetrics.Analyze(x,1,ThresholdSet.Absolute(.2,.5,.8),IeeeReferenceMode.PeakMinMax);Console.WriteLine("IEEE pulse fallback: rise={0:R}, fall={1:R}",r.MeanRiseSeconds,r.MeanFallSeconds);
#if BASELINE
 if(!double.IsNaN(r.MeanRiseSeconds))return 1;Console.WriteLine("PASS baseline visible Measurement Suite engine loses a later complete rise");
#else
 if(Math.Abs(r.MeanRiseSeconds-1.0476190476190474)>1e-12)return 1;Console.WriteLine("PASS Measurement Suite IEEE engine reports the later complete rise");
#endif
 return 0;}}
