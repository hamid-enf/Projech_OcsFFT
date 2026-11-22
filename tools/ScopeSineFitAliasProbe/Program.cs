using System;using Enf.OcsFFT.Core.Signals;
class Program{static int Main(){const int n=32768;var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Cos(2*Math.PI*64*i/1024.0)+.5*Math.Cos(2*Math.PI*448*i/1024.0);var r=IeeePulseMetrics.AnalyzeSineFit(x,1024,0,n-1,64);Console.WriteLine("valid={0} f={1:R} amplitude={2:R} residual={3:R} SINAD={4:R}",r.IsValid,r.FittedFrequencyHz,r.AmplitudePeak,r.ResidualRms,r.SinadDb);
#if BASELINE
 if(!r.IsValid||Math.Abs(r.AmplitudePeak-1.5)>.001||r.SinadDb<80)return 1;Console.WriteLine("PASS baseline strides away a 0.5-amplitude aliased distortion");
#else
 if(!r.IsValid||Math.Abs(r.AmplitudePeak-1)>.005||Math.Abs(r.ResidualRms-.5/Math.Sqrt(2))>.005||Math.Abs(r.SinadDb-6.0206)>.1)return 1;Console.WriteLine("PASS final fit and residual use the complete observed gate");
#endif
 var high=new double[n];for(int i=0;i<n;i++)high[i]=Math.Cos(2*Math.PI*384*i/1024.0);var q=IeeePulseMetrics.AnalyzeSineFit(high,1024,0,n-1,384);Console.WriteLine("384 Hz long gate valid={0} frequency={1:R}",q.IsValid,q.FittedFrequencyHz);
#if BASELINE
 if(q.IsValid)return 1;Console.WriteLine("PASS baseline rejects carrier above decimated Nyquist");
#else
 if(!q.IsValid||Math.Abs(q.FittedFrequencyHz-384)>.01||Math.Abs(q.AmplitudePeak-1)>.01)return 1;Console.WriteLine("PASS long gate retains carrier above prior decimated Nyquist");
#endif
 return 0;}}
