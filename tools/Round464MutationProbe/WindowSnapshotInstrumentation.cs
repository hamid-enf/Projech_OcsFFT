// Only linked against specially instrumented scratch Core assemblies.
// The hook intentionally mutates the caller array just after Array.Copy.
using System;
using Enf.OcsFFT.Core.Fft;
internal static class Program
{
    private static bool Batch()
    {
        var x=new double[64];var w=new double[64];for(int i=0;i<64;i++){x[i]=Math.Sin(2*Math.PI*i/16);w[i]=1;}
        try {var r=StftAnalyzer.Analyze(x,1000,WindowKind.Rect,64,16,null,false,false,w);
            return double.IsNaN(w[0]) && !double.IsNaN(r.Db[0][4]);}catch(ArgumentException){return false;}
    }
    private static bool Stream()
    {
        var x=new double[64];var w=new double[64];for(int i=0;i<64;i++){x[i]=Math.Sin(2*Math.PI*i/16);w[i]=1;}
        try {var engine=new StftStreamer(64,16,WindowKind.Rect,1000,null,false,false,w);var rows=engine.Feed(x,0,x.Length);
            return double.IsNaN(w[0]) && rows.Count==1 && !double.IsNaN(rows[0][4]);}catch(ArgumentException){return false;}
    }
    public static int Main()
    {bool a=Batch(),b=Stream();Console.WriteLine("["+(a?"PASS":"FAIL")+"] batch validates the copied window after caller mutation");
     Console.WriteLine("["+(b?"PASS":"FAIL")+"] streamer validates the copied window after caller mutation");return a&&b?0:1;}
}
