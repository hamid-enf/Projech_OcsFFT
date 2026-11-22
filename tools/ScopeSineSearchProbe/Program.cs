using System;using Enf.OcsFFT.Core.Signals;
class Program{static int Main(){int n=32768;foreach(double f in new[]{32.3,64.0,64.3,65.05,100.31,127.3,150.3,200.3,220.1,240.3,260.3,300.3,384.0,440.3}){var x=new double[n];for(int i=0;i<n;i++)x[i]=Math.Cos(2*Math.PI*f*i/1024);var p=IeeePulseMetrics.Analyze(x,1024,null,IeeeReferenceMode.Ieee181TopBase);double h=p.MeanFrequencyHz;var r=IeeePulseMetrics.AnalyzeSineFit(x,1024,0,n-1,h);Console.WriteLine("f={0}, hint={1:R}, fit={2:R}, valid={3}, SINAD={4:R}",f,h,r.FittedFrequencyHz,r.IsValid,r.SinadDb);
#if BASELINE
 if(f==127.3 && (!r.IsValid||Math.Abs(r.FittedFrequencyHz-f)<.1||r.SinadDb>-20))return 1;
 if(f==384 && r.IsValid)return 2;
#else
 if(!r.IsValid||Math.Abs(r.FittedFrequencyHz-f)>.005||Math.Abs(r.AmplitudePeak-1)>.005||r.SinadDb<80)return 3;
#endif
}
 var shortSine=new double[237];for(int i=0;i<shortSine.Length;i++)shortSine[i]=.25+1.5*Math.Sin(2*Math.PI*1000*i/100000.0+Math.PI/6);var shortFit=IeeePulseMetrics.AnalyzeSineFit(shortSine,100000,0,shortSine.Length-1,990);Console.WriteLine("short existing fit f={0:R}, A={1:R}, dc={2:R}, SINAD={3:R}",shortFit.FittedFrequencyHz,shortFit.AmplitudePeak,shortFit.DcOffset,shortFit.SinadDb);if(!shortFit.IsValid||Math.Abs(shortFit.FittedFrequencyHz-1000)>.2||Math.Abs(shortFit.AmplitudePeak-1.5)>.001||Math.Abs(shortFit.DcOffset-.25)>.001||shortFit.SinadDb<90)return 4;
 return 0;}}
