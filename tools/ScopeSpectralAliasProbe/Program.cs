using System;using Enf.OcsFFT.Core.Signals;
class Program {static int Main(){const int n=1024;var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Cos(2*Math.PI*384*i/n)+.1*Math.Cos(2*Math.PI*768*i/n);var r=IeeePulseMetrics.AnalyzeSpectralQuality(x,1024);var slow=new double[n];for(int i=0;i<n;i++)slow[i]=Math.Cos(2*Math.PI*2*i/n);var low=IeeePulseMetrics.AnalyzeSpectralQuality(slow,1024);Console.WriteLine("2 Hz low-bin signal: valid={0} estimated f={1:R}",low.IsValid,low.FundamentalHz);Console.WriteLine("f={0:R}, THD={1:R} dB ({2:R}%), SNR={3:R}, SINAD={4:R}",r.FundamentalHz,r.ThdDb,r.ThdPercent,r.SnrDb,r.SinadDb);
#if BASELINE
 if(!low.IsValid||Math.Abs(low.FundamentalHz-5)>.01)return 2;Console.WriteLine("PASS baseline reports 5 Hz for a 2 Hz carrier");
 if(!r.IsValid||r.ThdPercent>.01||Math.Abs(r.SinadDb-20)>1)return 1;Console.WriteLine("PASS baseline classifies the 10 percent aliased harmonic as noise");
#else
 if(low.IsValid)return 2;Console.WriteLine("PASS unresolved DC-adjacent carrier is refused instead of mislabelled");
 if(!r.IsValid||Math.Abs(r.ThdPercent-10)>.2||Math.Abs(r.SinadDb-20)>1)return 1;Console.WriteLine("PASS aliased second harmonic is included in THD");
#endif
 var control=new double[n];for(int i=0;i<n;i++)control[i]=Math.Cos(2*Math.PI*64*i/n)+.1*Math.Cos(2*Math.PI*100*i/n);var normal=IeeePulseMetrics.AnalyzeSpectralQuality(control,1024);Console.WriteLine("64 Hz carrier, unrelated 100 Hz tone: f={0:R} THD={1:R}% SNR={2:R}",normal.FundamentalHz,normal.ThdPercent,normal.SnrDb);if(!normal.IsValid||Math.Abs(normal.FundamentalHz-64)>.1||normal.ThdPercent>.1||Math.Abs(normal.SnrDb-20)>.2)return 3;Console.WriteLine("PASS unrelated resolved spur remains noise in the control");
 return 0;}}
