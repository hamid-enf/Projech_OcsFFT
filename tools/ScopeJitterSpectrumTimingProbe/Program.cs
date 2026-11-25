using System;using Enf.OcsFFT.Core.Signals;
class Program{
 static double[] Make(bool irregular,bool idle){const int fs=1000;int edges=64;int[] slots=new int[edges];slots[0]=20;for(int j=1;j<edges;j++)slots[j]=slots[j-1]+(irregular?(j%2==0?3:1):1);int n=(slots[edges-1]+(idle?100:2))*100;var x=new double[n];for(int i=0;i<n;i++)x[i]=-1;int pos=0;for(int j=0;j<edges;j++){int k=slots[j]*100;for(int i=pos;i<k;i++)x[i]=(j%2==0)?-1:1;pos=k;double shift=0.0003*Math.Sin(2*Math.PI*1.0*slots[j]/10.0);double frac=.5+shift*fs; if(frac<.1||frac>.9)throw new Exception(); x[k-1]=(j%2==0)?-2*frac:2*frac;x[k]=(j%2==0)?2*(1-frac):-2*(1-frac);pos=k+1;}for(int i=pos;i<n;i++)x[i]=(edges%2==0)?-1:1;return x;}
 static int Main(){foreach(bool irregular in new[]{false,true}){var x=Make(irregular,!irregular);var tie=TieAnalysis.Analyze(x,1000,10,0);var bad=JitterDecomposition.Analyze(tie.TieSeconds,tie.EdgeCount/(x.Length/1000.0));var times=new double[64];int slot=20;for(int j=0;j<64;j++){if(j>0)slot+=irregular?(j%2==0?3:1):1;times[j]=(slot*100-.5)/1000.0;}var timed=JitterDecomposition.AnalyzeTimed(tie.TieSeconds,times,10);Console.WriteLine("irregular={0} edges={1} baselinePJ={2:R} timedPJ={3:R}",irregular,tie.EdgeCount,bad.PjFrequencyHz,timed.PjFrequencyHz);
#if BASELINE
 if(tie.EdgeCount!=64||Math.Abs(timed.PjFrequencyHz-1)>.02||(!irregular&&Math.Abs(bad.PjFrequencyHz-.32786885)>.001)||(irregular&&Math.Abs(bad.PjFrequencyHz-.88435374)>.001))return 1;
#else
 double rate;bool uniform=JitterDecomposition.TryUniformEdgeRate(tie.IdealEdgeTimesSeconds,out rate);
 if(irregular){if(uniform)return 2;Console.WriteLine("PASS irregular transitions withheld from uniform FFT");}
 else {if(!uniform||Math.Abs(rate-10)>1e-6)return 3;var corrected=JitterDecomposition.Analyze(tie.TieSeconds,rate);Console.WriteLine("uniform edge rate={0:R}, PJ={1:R}",rate,corrected.PjFrequencyHz);if(Math.Abs(corrected.PjFrequencyHz-1)>.07)return 4;Console.WriteLine("PASS edge rate excludes idle capture time");}
#endif
 }
 return 0;}}
