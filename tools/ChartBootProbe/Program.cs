using System;
using System.Threading;
using Enf.OcsFFT.Charting;
static class Program
{
    static int pass,fail;
    static void Check(string name,bool ok) { Console.WriteLine((ok?"PASS ":"FAIL ")+name); if(ok)pass++;else fail++; }
    static int Main()
    {
        var lazy=new LazyChartInitialization(); int calls=0;
        lazy.EnsureInitialized();
        Check("no callback means no bootstrap",!lazy.IsInitialized);
        lazy.Configure(delegate { Interlocked.Increment(ref calls); Thread.SpinWait(50000); });
        Check("configuration does not bootstrap",calls==0 && !lazy.IsInitialized);
        Thread[] threads=new Thread[16]; for(int i=0;i<threads.Length;i++) {threads[i]=new Thread(lazy.EnsureInitialized);threads[i].Start();}
        foreach(var thread in threads) thread.Join();
        Check("concurrent first use initializes exactly once",calls==1 && lazy.IsInitialized);
        bool duplicate=false; try {lazy.Configure(delegate {});} catch(InvalidOperationException) {duplicate=true;}
        Check("duplicate configuration rejected",duplicate);
        var retry=new LazyChartInitialization(); int attempts=0; retry.Configure(delegate {if(++attempts==1)throw new Exception("test");});
        bool fault=false; try {retry.EnsureInitialized();} catch(Exception) {fault=true;}
        Check("failure propagated without marking success",fault && !retry.IsInitialized);
        retry.EnsureInitialized(); Check("failed bootstrap can be retried",attempts==2 && retry.IsInitialized);
        var recursive=new LazyChartInitialization(); recursive.Configure(recursive.EnsureInitialized); bool detected=false;
        try {recursive.EnsureInitialized();} catch(InvalidOperationException) {detected=true;}
        Check("recursive initialization rejected",detected && !recursive.IsInitialized);
        Console.WriteLine("RESULT "+pass+" passed / "+fail+" failed; no WPF or SciChart execution"); return fail==0?0:1;
    }
}
