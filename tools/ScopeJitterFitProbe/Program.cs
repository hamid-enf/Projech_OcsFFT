using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int fails;static void Check(bool v,string n){Console.WriteLine((v?"PASS ":"FAIL ")+n);if(!v)fails++;}static bool Near(double a,double b,double eps=1e-10){return Math.Abs(a-b)<eps;}
 static void Main(){double[] ny=new double[32];for(int i=0;i<ny.Length;i++)ny[i]=i%2==0?1:-1;var a=JitterDecomposition.Analyze(ny,32);
 double[] z=new double[24];for(int i=0;i<z.Length;i++)z[i]=Math.Cos(2*Math.PI*4*i/32);var b=JitterDecomposition.Analyze(z,32);
 int[] slots={0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,23,25,27,29,31,33,35,37,39,41,43,45,47,49,51,53,55,57,59,61,63};var times=new double[slots.Length];var sig=new double[slots.Length];for(int i=0;i<slots.Length;i++){times[i]=slots[i];sig[i]=Math.Cos(2*Math.PI*slots[i]/63.0+.7);}var c=JitterDecomposition.AnalyzeTimed(sig,times,1);
 Console.WriteLine("Nyquist PJ={0:R}, RJ={1:R}; 24/32 padded PJ={2:R}, RJ={3:R}, bin={4}; irregular pure tone f={5:R}, RJ={6:R}, total={7:R}",a.PjRmsSeconds,a.RjSeconds,b.PjRmsSeconds,b.RjSeconds,b.SpurBin,c.PjFrequencyHz,c.RjSeconds,c.TjRmsSeconds);
#if BASELINE
 Check(Near(a.PjRmsSeconds,Math.Sqrt(2))&&Near(a.RjSeconds,1),"baseline doubles the unique Nyquist-bin reconstruction");
 Check(Near(b.PjRmsSeconds,Math.Sqrt(.5)*.75)&&Near(b.RjSeconds,Math.Sqrt(.5)*.25),"baseline scales a 24-point tone by the 32-point padded length");
 Check(Near(c.PjFrequencyHz,1.0/63)&&c.RjSeconds>.01,"baseline does not restore the fitted intercept for irregular edges");
#else
 Check(Near(a.PjRmsSeconds,1)&&a.RjSeconds<1e-10,"Nyquist PJ and residual honor its single real bin");
 Check(Near(b.PjRmsSeconds,Math.Sqrt(.5))&&b.RjSeconds<1e-10,"padded tone is fitted over the observed samples");
 Check(Near(c.PjFrequencyHz,1.0/63)&&c.RjSeconds<1e-10,"irregular pure tone subtracts the centered fitted basis");
 double[] pure=new double[64];for(int i=0;i<pure.Length;i++)pure[i]=.5*Math.Cos(2*Math.PI*7*i/64+.3);var d=JitterDecomposition.Analyze(pure,64);Check(d.SpurBin==7&&Near(d.PjRmsSeconds,.5/Math.Sqrt(2))&&d.RjSeconds<1e-10,"uniform exact-bin non-Nyquist control");
#endif
 Environment.ExitCode=fails==0?0:1; }
}
