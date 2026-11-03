// Actual ScopeChannel; long synthetic chunks with a synchronized mid-chunk writer.
using System;
using System.Threading;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private const int Length = 8000000;
    private static double[] Input()
    { var d = new double[Length]; for (int i = 0; i < d.Length; i++) d[i] = (i & 1) == 0 ? 1.0 : 2.0; return d; }
    private static bool WaitStart(double[] input, double first)
    { return SpinWait.SpinUntil(delegate { return Volatile.Read(ref input[0]) == first; }, 5000); }
    private static void Coupling()
    {
        var ch = new ScopeChannel(); ch.SetSampleRate(200000000); ch.Configure(1, ChannelCoupling.DC, false, false, 2, 0);
        var a = Input(); var t = new Thread(delegate() { ch.Process(a); }); t.Start();
        bool began = WaitStart(a, 2) && Volatile.Read(ref a[a.Length - 1]) == 2;
        ch.Configure(1, ChannelCoupling.GND, false, false, 2, 0); t.Join();
        bool all = true; for (int i=0; i<a.Length; i++) if (a[i] != ((i & 1) == 0 ? 2 : 4)) { all=false; break; }
        Check("coupling and scale remain the initial configuration for a whole running chunk", began && all);
        var next = new double[] { 1, 2 }; ch.Process(next);
        Check("new coupling applies to the next chunk", next[0] == 0 && next[1] == 0);
    }
    private static void Bandwidth()
    {
        var ch = new ScopeChannel(); ch.SetSampleRate(200000000); ch.Configure(1, ChannelCoupling.DC, false, false, 2, 0);
        var a = Input(); var t = new Thread(delegate() { ch.Process(a); }); t.Start();
        bool began = WaitStart(a, 2) && Volatile.Read(ref a[a.Length - 1]) == 2;
        ch.Configure(1, ChannelCoupling.DC, true, false, 2, 0); t.Join();
        bool all = true; for (int i=0; i<a.Length; i++) if (a[i] != ((i & 1) == 0 ? 2 : 4)) { all=false; break; }
        Check("bandwidth switch cannot split one chunk between bypass and filtering", began && all);
        var next = new double[] { 1, 2 }; ch.Process(next);
        Check("new bandwidth setting applies to the next chunk", next[0] > 0 && next[0] < 2);
    }
    private static void Rate()
    {
        const double fs = 200000000; double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * ScopeChannel.BwLimitHz / fs);
        var ch = new ScopeChannel(); ch.SetSampleRate(fs); ch.Configure(1, ChannelCoupling.DC, true, false);
        var a = Input(); var t = new Thread(delegate() { ch.Process(a); }); t.Start();
        bool began = WaitStart(a, alpha) && Volatile.Read(ref a[a.Length - 1]) == 2;
        ch.SetSampleRate(500000000); t.Join();
        bool all = true; double state = 0;
        for (int i=0; i<a.Length; i++)
        { double raw = (i & 1) == 0 ? 1 : 2; state += alpha * (raw - state); if (Math.Abs(a[i]-state) > 1e-12) { all=false; break; } }
        Check("sample-rate coefficient is constant throughout the running chunk", began && all);
    }
    private static void HighPassRate()
    {
        const double fs = 100; double alpha = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz / fs);
        var ch = new ScopeChannel(); ch.SetSampleRate(fs); ch.Configure(1, ChannelCoupling.AC, false, false);
        var a = Input(); var t = new Thread(delegate() { ch.Process(a); }); t.Start();
        bool began = WaitStart(a, alpha) && Volatile.Read(ref a[a.Length - 1]) == 2;
        ch.SetSampleRate(200); t.Join();
        bool all = true; double state = 0, previous = 0;
        for (int i=0; i<a.Length; i++)
        { double raw = (i & 1) == 0 ? 1 : 2; state = alpha * (state + raw - previous); previous = raw;
          if (Math.Abs(a[i]-state) > 1e-12) { all=false; break; } }
        Check("AC high-pass coefficient is constant throughout the running chunk", began && all);
    }
    private static void ConfigGate()
    {
        var ch = new ScopeChannel(); ch.Configure(1, ChannelCoupling.DC, false, false);
        object gate = typeof(ScopeChannel).GetField("_frontEndConfigGate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ch);
        var data = new double[] { 1, 2 };
        using (var started = new ManualResetEvent(false)) using (var done = new ManualResetEvent(false))
        {
            var t = new Thread(delegate() { started.Set(); ch.Process(data); done.Set(); });
            bool blocked;
            lock (gate)
            {
                t.Start(); bool began = started.WaitOne(1000);
                blocked = began && !done.WaitOne(100);
                // Same thread owns the reentrant gate, as a writer would.
                ch.Configure(1, ChannelCoupling.DC, false, true, 2, 5);
            }
            bool ended = t.Join(5000);
            Check("chunk snapshot waits for an in-progress configuration and reads the complete new bundle",
                blocked && ended && data[0] == -7 && data[1] == -9);
        }
    }
    private static void AtomicBundle()
    {
        var ch = new ScopeChannel(); bool stop = false; int writes = 0;
        ch.Configure(1, ChannelCoupling.DC, false, false, 1, 0);
        var writer = new Thread(delegate() {
            while (!Volatile.Read(ref stop)) {
                ch.Configure(1, ChannelCoupling.DC, false, false, 1, 0);
                ch.Configure(1, ChannelCoupling.DC, false, true, 2, 5);
                Interlocked.Increment(ref writes);
            }
        }); writer.Start(); bool ready = SpinWait.SpinUntil(delegate { return Volatile.Read(ref writes) >= 10; }, 3000);
        int firstWriteCount = Volatile.Read(ref writes); bool all = true;
        for (int j=0; j<2000; j++) {
            var x = new double[1024]; for (int i=0; i<x.Length; i++) x[i] = 1;
            ch.Process(x); double expected = x[0];
            if (expected != 1 && expected != -7) { all=false; break; }
            for (int i=1; i<x.Length; i++) if (x[i] != expected) { all=false; break; }
            if (!all) break;
        }
        bool writerProgress = Volatile.Read(ref writes) > firstWriteCount;
        Volatile.Write(ref stop, true); writer.Join();
        Check("concurrent multi-field configuration never creates a hybrid chunk", ready && writerProgress && all);
    }
    public static int Main()
    {
        Coupling(); Bandwidth(); Rate(); HighPassRate(); ConfigGate(); AtomicBundle();
        Console.WriteLine("SCOPE FRONTEND SNAPSHOT: " + pass + " passed / " + fail + " failed (synthetic, no hardware)");
        return fail == 0 ? 0 : 1;
    }
}
