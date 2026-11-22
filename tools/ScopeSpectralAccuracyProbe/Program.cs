using System;using Enf.OcsFFT.Core.Signals;class Program{static int Main(){int n=1024;foreach(double f in new[]{100.0,100.25,100.5,100.75}){var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Cos(2*Math.PI*64*i/n)+.1*Math.Cos(2*Math.PI*f*i/n);var r=IeeePulseMetrics.AnalyzeSpectralQuality(x,1024);Console.WriteLine("spur={0} measured={1} SFDR={2:R} SINAD={3:R} THD={4:R}",f,r.SpurHz,r.SfdrDb,r.SinadDb,r.ThdPercent);
#if BASELINE
 if(f==100.5 && r.SfdrDb<20.8)return 1;
#else
 if(!r.IsValid||Math.Abs(r.SfdrDb-20)>.03||Math.Abs(r.SinadDb-20)>.05)return 2;
#endif
}
 var harmonic=new double[4096];for(int i=0;i<harmonic.Length;i++){double ph=2*Math.PI*1015.625*i/100000.0;harmonic[i]=1.65+Math.Sin(ph)+.01*Math.Sin(3*ph)+.0001*Math.Cos(7.3*ph);}var e=IeeePulseMetrics.AnalyzeSpectralQuality(harmonic,100000);Console.WriteLine("existing harmonic THD={0:R} SFDR={1:R} SNR={2:R}",e.ThdDb,e.SfdrDb,e.SnrDb);if(!e.IsValid||Math.Abs(e.ThdDb+40)>.4||Math.Abs(e.SfdrDb-40)>.6||e.SnrDb<70)return 3;
 return 0;}}
