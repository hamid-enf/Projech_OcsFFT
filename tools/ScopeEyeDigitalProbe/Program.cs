using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int fail; static void Check(bool ok,string n){Console.WriteLine((ok?"PASS ":"FAIL ")+n);if(!ok)fail++;}
 static void Main(){var wave=new double[100];for(int i=5;i<wave.Length;i+=10)wave[i]=3.3;
  double[] result=Harness.Prepare(wave);var raw=TieAnalysis.Analyze(wave,100,10,2.5);var got=TieAnalysis.Analyze(result,100,10,2.5);
  Console.WriteLine("digital one-sample pulses: raw edge count={0}, delivered edge count={1}; pulse max={2:R}",raw.EdgeCount,got.EdgeCount,result[5]);
#if BASELINE
  Check(raw.EdgeCount==20&&got.EdgeCount==0&&Math.Abs(result[5]-1.98)<1e-12,"baseline cosmetic three-tap filter removes all 20 real threshold crossings");
#else
  Check(raw.EdgeCount==20&&got.EdgeCount==20&&result[5]==3.3,"raw logic samples preserve all recorded edges");
  Check(object.ReferenceEquals(wave,result),"no unrequested waveform transform or second full buffer");
#endif
  Environment.ExitCode=fail==0?0:1;
 }
}
