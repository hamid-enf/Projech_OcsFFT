using System;using Enf.OcsFFT.Core.Signals;
class Program{static int Main(){double[] x=new double[64];for(int i=0;i<x.Length;i++)x[i]=(i/8)%2;var eye=EyeDiagram.Build(x,8,1,0,.5,16,16,-.1,1.1);var tie=TieAnalysis.Analyze(x,8,1,.5);Console.WriteLine("binary level records: crossings={0}, threshold-row width={1:R} UI",tie.EdgeCount,eye.EyeWidthSeconds);
#if BASELINE
 if(tie.EdgeCount!=7||eye.EyeWidthSeconds!=1)return 1;Console.WriteLine("PASS baseline labels an eye with observed transitions 100 percent open");
#else
 long cells=0;foreach(long hit in eye.Histogram)cells+=hit;if(tie.EdgeCount!=7||Math.Abs(eye.EyeWidthSeconds-.9375)>1e-12||cells!=eye.Placed||cells!=x.Length)return 1;Console.WriteLine("PASS interpolated observed transition occupies a phase bin, without fabricating a histogram sample");
 var clean=JitterDemo.Generate(20e6,1e6,400,1234,0,0);var cleanEye=EyeDiagram.Build(clean,20e6,1e6,0,0,100,120,-.6,.6);Console.WriteLine("existing clean eye width={0:R} UI",cleanEye.EyeWidthSeconds*1e6);if(Math.Abs(cleanEye.EyeWidthSeconds*1e6-.99)>1e-9)return 3;
 var gap=new double[]{0,0,double.NaN,1,1};var e=EyeDiagram.Build(gap,8,1,0,.5,16,16,-.1,1.1);if(!double.IsNaN(e.EyeWidthSeconds))return 2;Console.WriteLine("PASS unknown sample is not interpolated as a crossing or certified as a full opening");
#endif
 return 0;}}
