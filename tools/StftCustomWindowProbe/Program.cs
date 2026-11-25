// Synthetic custom-window validation, ownership and independent direct DFT.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;
internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok,string detail="")
    {Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail);if(ok)pass++;else fail++;}
    private static bool Bad(Action a,bool length=false)
    {try{a();return false;}catch(ArgumentException e){return !length || e.Message.IndexOf("custom window must hold",StringComparison.OrdinalIgnoreCase)>=0;}catch(Exception){return false;}}
    private static double[] Window(int n) {var w=new double[n];for(int i=0;i<n;i++)w[i]=.5+.5*Math.Cos(2*Math.PI*i/n);return w;}
    private static double RefDb(double[] x,double[] w,int n,int start,int bin)
    {
        double re=0,im=0,sum=0;for(int i=0;i<n;i++){double angle=2*Math.PI*bin*i/n;re+=x[start+i]*w[i]*Math.Cos(angle);im-=x[start+i]*w[i]*Math.Sin(angle);sum+=w[i];}
        double amp=Math.Sqrt(re*re+im*im)/(n*(sum/n));if(bin!=0 && bin!=n/2)amp*=2;
        return amp>1e-12?20*Math.Log10(amp):-240;
    }
    private static void MainTests()
    {
        int n=64,hop=16;double[] samples=new double[200];for(int i=0;i<samples.Length;i++)samples[i]=.2+Math.Sin(2*Math.PI*7*i/n);
        var shortWindow=new double[n-1];
        Check("batch rejects a short custom window with a descriptive ArgumentException",Bad(()=>StftAnalyzer.Analyze(samples,1000,WindowKind.Rect,n,hop,null,false,false,shortWindow),true));
        Check("streamer rejects a short custom window with a descriptive ArgumentException",Bad(()=>new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,shortWindow),true));
        var invalid=Window(n);invalid[10]=double.NaN;
        Check("both custom-window entry points reject nonfinite coefficients",Bad(()=>StftAnalyzer.Analyze(samples,1000,WindowKind.Rect,n,hop,null,false,false,invalid))
            && Bad(()=>new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,invalid)));
        Check("both custom-window entry points reject zero coherent gain",Bad(()=>StftAnalyzer.Analyze(samples,1000,WindowKind.Rect,n,hop,null,false,false,new double[n]))
            && Bad(()=>new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,new double[n])));
        var extra=new double[n+3];Array.Copy(Window(n),extra,n);extra[n]=double.NaN;
        bool extraOk=true;try{StftAnalyzer.Analyze(samples,1000,WindowKind.Rect,n,hop,null,false,false,extra);
            new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,extra);}catch{extraOk=false;}
        Check("extra custom coefficients beyond fftSize retain legacy ignore behavior",extraOk);
        var owned=Window(n);var frozen=(double[])owned.Clone();var stream=new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,owned);
        for(int i=0;i<owned.Length;i++)owned[i]=0;var first=stream.Feed(samples,0,samples.Length);
        var control=new StftStreamer(n,hop,WindowKind.Rect,1000,null,false,false,frozen).Feed(samples,0,samples.Length);
        bool isolated=first.Count==control.Count;for(int f=0;f<first.Count&&isolated;f++)for(int k=0;k<first[f].Length;k++)isolated &= first[f][k]==control[f][k];
        Check("streamer keeps its validated snapshot after caller mutation",isolated && first.Count>0);
        bool equal=true,oracle=true;int cells=0;var rng=new Random(463);
        foreach(int size in new[]{16,32,64,128})
        {
            int h=size/4;var data=new double[size*3];var window=new double[size];
            for(int i=0;i<data.Length;i++)data[i]=(rng.NextDouble()-.5)*2;
            for(int i=0;i<size;i++)window[i]=.2+rng.NextDouble();
            var batch=StftAnalyzer.Analyze(data,8000,WindowKind.Hann,size,h,null,false,true,window);
            var streaming=new StftStreamer(size,h,WindowKind.Hann,8000,null,false,true,window);
            var rows=new List<double[]>();for(int at=0;at<data.Length;){int take=Math.Min(1+rng.Next(23),data.Length-at);rows.AddRange(streaming.Feed(data,at,take));at+=take;}
            equal &= rows.Count==batch.FrameCount;
            for(int f=0;f<batch.FrameCount;f++)for(int k=0;k<batch.Bins;k++)
            {equal &= rows[f][k]==batch.Db[f][k];double expected=RefDb(data,window,size,f*h,k);
             oracle &= Math.Abs(expected-batch.Db[f][k])<1e-8;cells++;}
        }
        Check("custom-window batch and irregular streaming chunks remain bit-identical",equal);
        Check("custom-window spectra agree with independent direct DFT",oracle,"cells="+cells);
    }
    public static int Main(){MainTests();Console.WriteLine("CUSTOM STFT: "+pass+" passed / "+fail+" failed; synthetic only");return fail==0?0:1;}
}
