// Actual ModulatedSignal, synthetic child sources; no WPF/DAC/board.
using System;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static int passed, failed;
    private static void Check(string name, Func<bool> test)
    {
        bool ok=false; try { ok=test(); } catch(Exception e) { Console.WriteLine("  " + e.GetType().Name + ": " + e.Message); }
        Console.WriteLine("[" + (ok?"PASS":"FAIL") + "] " + name); if(ok) passed++; else failed++;
    }
    private sealed class Child : ISampleSource
    {
        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }
        public double[] Values; public bool NullNext, TooMany, ThrowNext, ThrowReset;
        public Child(double rate, params double[] values) { SampleRateHz=rate; Values=values; }
        public void Reset() { if (ThrowReset) throw new InvalidOperationException("child reset failed"); SamplesEmitted=0; }
        public double[] Generate(int count)
        {
            if (ThrowNext) { ThrowNext=false; throw new InvalidOperationException("child generate failed"); }
            if (NullNext) { NullNext=false; return null; }
            if (TooMany) { TooMany=false; return new double[count+1]; }
            int n=(int)Math.Min(count,Math.Max(0L,Values.Length-SamplesEmitted)); var a=new double[n];
            for(int i=0;i<n;i++) a[i]=Values[(int)SamplesEmitted++]; return a;
        }
    }
    private static bool Throws(Action action)
    { try { action(); } catch(InvalidOperationException) { return true; } return false; }
    private static ModulatedSignal Make(ModulationMode mode, Child c, double dev=0.25)
    {
        double fs=c.SampleRateHz, fc=fs/10;
        switch(mode) {
            case ModulationMode.Amplitude: return ModulatedSignal.Am(fs,fc,1,c,dev);
            case ModulationMode.Frequency: return ModulatedSignal.Fm(fs,fc,1,c,dev);
            case ModulationMode.Phase: return ModulatedSignal.Pm(fs,fc,1,c,dev);
            case ModulationMode.Fsk: return ModulatedSignal.Fsk(fs,fc,fs/5,1,c);
            case ModulationMode.Bpsk: return ModulatedSignal.Bpsk(fs,fc,1,c);
            case ModulationMode.Ask: return ModulatedSignal.Ask(fs,fc,1,c,dev);
            case ModulationMode.DsbSc: return ModulatedSignal.DsbSc(fs,fc,1,c);
            case ModulationMode.MultiFsk: return ModulatedSignal.MultiFsk(fs,new double[] {fc,fs/5,fs/4},1,c);
            case ModulationMode.Qpsk: return ModulatedSignal.Qpsk(fs,fc,1,c);
            default: throw new Exception("unexpected mode");
        }
    }
    private static bool Finite(double[] a)
    { if(a==null) return false; foreach(double x in a) if(double.IsNaN(x)||double.IsInfinity(x)) return false; return true; }
    private static bool NonfiniteChild(ModulationMode mode, double bad)
    {
        var c=new Child(10000, 0, bad, 1); var s=Make(mode,c);
        bool rejected=Throws(() => s.Generate(3));
        bool latched=Throws(() => s.Generate(1));
        if (!rejected || !latched || s.SamplesEmitted!=0) return false;
        c.Values=new double[] {0,1}; s.Reset(); return Finite(s.Generate(2)) && s.SamplesEmitted==2;
    }
    private static bool ChildFailure(string kind)
    {
        var c=new Child(10000,0,1); var s=Make(ModulationMode.Amplitude,c);
        if(kind=="null") c.NullNext=true; else if(kind=="oversized") c.TooMany=true; else c.ThrowNext=true;
        return Throws(() => s.Generate(1)) && s.SamplesEmitted==0 && Throws(() => s.Generate(1));
    }
    private static bool ResetFailure()
    {
        var c=new Child(10000,0,1); var s=Make(ModulationMode.Amplitude,c); c.ThrowReset=true;
        if(!Throws(() => s.Reset()) || !Throws(() => s.Generate(1))) return false;
        c.ThrowReset=false; s.Reset(); return Finite(s.Generate(1));
    }
    private static bool FmRefuses(double sample)
    {
        var c=new Child(10000,sample); var s=ModulatedSignal.Fm(10000,1000,1,c,4000);
        return Throws(() => s.Generate(1)) && s.SamplesEmitted==0 && Throws(() => s.Generate(1));
    }
    private static bool FmSignedWithin()
    {
        var c=new Child(10000,-0.4,-0.25,0.4); var s=ModulatedSignal.Fm(10000,1000,1,c,4000);
        double[] x=s.Generate(3); double phase=0; double[] f={-600,0,2600};
        for(int i=0;i<3;i++){ phase+=2*Math.PI*f[i]/10000; if(Math.Abs(x[i]-Math.Sin(phase))>1e-12) return false; }
        return s.SamplesEmitted==3;
    }
    private static bool PmSameChunk()
    { var s=ModulatedSignal.Pm(10000,1000,1,new Child(10000,0,1),180); return Throws(() => s.Generate(2)) && s.SamplesEmitted==0 && Throws(() => s.Generate(1)); }
    private static bool PmAcrossChunks()
    {
        var c=new Child(10000,0,1); var s=ModulatedSignal.Pm(10000,1000,1,c,180);
        return Finite(s.Generate(1)) && Throws(() => s.Generate(1)) && s.SamplesEmitted==1 && Throws(() => s.Generate(1));
    }
    private static bool PmFirstUnknownAndNegativeValid()
    {
        var s=ModulatedSignal.Pm(10000,1000,1,new Child(10000,100,100,99.6),180);
        return Finite(s.Generate(1)) && Finite(s.Generate(2)) && s.SamplesEmitted==3;
    }
    private static bool PmBoundary()
    { var s=ModulatedSignal.Pm(10000,1000,1,new Child(10000,0,.8),180); return Throws(() => s.Generate(2)); }
    private static bool PmNegativeOutOfBand()
    { var s=ModulatedSignal.Pm(10000,1000,1,new Child(10000,0,-1.4),180); return Throws(() => s.Generate(2)); }
    private static bool PmEmptyChunkKeepsPrior()
    {
        var s=ModulatedSignal.Pm(10000,1000,1,new Child(10000,0,1),180);
        return s.Generate(1).Length==1 && s.Generate(0).Length==0 && Throws(() => s.Generate(1)) && s.SamplesEmitted==1;
    }
    private static bool FmOverflow()
    {
        var s=ModulatedSignal.Fm(10000,1000,1,new Child(10000,2),double.MaxValue);
        return Throws(() => s.Generate(1)) && s.SamplesEmitted==0;
    }
    private static bool CounterOverflow()
    {
        var c=new Child(10000,0); var s=Make(ModulationMode.Amplitude,c);
        typeof(ModulatedSignal).GetProperty("SamplesEmitted").GetSetMethod(true).Invoke(s,new object[] {long.MaxValue});
        return Throws(() => s.Generate(1)) && s.SamplesEmitted==long.MaxValue && Throws(() => s.Generate(1));
    }
    private static bool AmOverflow()
    {
        var s=ModulatedSignal.Am(10000,1000,double.MaxValue,new Child(10000,1),1);
        return Throws(() => s.Generate(1)) && s.SamplesEmitted==0 && Throws(() => s.Generate(1));
    }
    private static bool SilentAmAndLargePm()
    {
        var am=ModulatedSignal.Am(10000,1000,0,new Child(10000,double.MaxValue),double.MaxValue);
        var pm=ModulatedSignal.Pm(10000,1000,1,new Child(10000,0,0),double.MaxValue);
        double[] a=am.Generate(1), p=pm.Generate(2);
        return a.Length==1 && a[0]==0 && Finite(p) && p.Length==2;
    }
    private static bool BucketClamp(ModulationMode mode, bool high)
    {
        double large=high?double.MaxValue:-double.MaxValue;
        var a=Make(mode,new Child(10000,large)); double[] x=a.Generate(1);
        // Independent analytic endpoint: never compare two calls through the
        // same potentially mutated quantizer.
        double frequency=mode==ModulationMode.MultiFsk && high ? 2500 : 1000;
        double angle=2*Math.PI*frequency/10000;
        if(mode==ModulationMode.Qpsk) angle += Math.PI/4 + (high?3:0)*Math.PI/2;
        return Finite(x) && x.Length==1 && Math.Abs(x[0]-Math.Sin(angle))<1e-12;
    }
    private static bool LargeRate()
    {
        double fs=double.MaxValue; var c=new Child(fs,0,0);
        var s=ModulatedSignal.Am(fs,fs/4,1,c,0); double[] x=s.Generate(2);
        return Finite(x) && Math.Abs(x[0]-1)<1e-12 && Math.Abs(x[1])<1e-12;
    }
    private static int Main()
    {
        foreach(ModulationMode mode in Enum.GetValues(typeof(ModulationMode))) {
            ModulationMode m=mode; Check("reject nonfinite child and latch " + m, () => NonfiniteChild(m,double.NaN));
        }
        foreach(double bad in new[] {double.PositiveInfinity,double.NegativeInfinity}) {
            double b=bad; Check("reject infinite FM child " + b, () => NonfiniteChild(ModulationMode.Frequency,b));
            Check("reject infinite QPSK child " + b, () => NonfiniteChild(ModulationMode.Qpsk,b));
        }
        foreach(string kind in new[]{"null","oversized","exception"}) { string k=kind; Check("fault on child " + k, () => ChildFailure(k)); }
        Check("failed child reset keeps generator faulted", ResetFailure);
        Check("FM rejects positive Nyquist", () => FmRefuses(1));
        Check("FM rejects above Nyquist", () => FmRefuses(1.1));
        Check("FM rejects negative Nyquist", () => FmRefuses(-1.5));
        Check("FM rejects arithmetic overflow", FmOverflow);
        Check("FM retains signed in-band and zero frequency", FmSignedWithin);
        Check("PM rejects out-of-band step within chunk", PmSameChunk);
        Check("PM rejects out-of-band step across chunks", PmAcrossChunks);
        Check("PM first sample has no invented previous phase", PmFirstUnknownAndNegativeValid);
        Check("PM rejects exact Nyquist phase step", PmBoundary);
        Check("PM rejects negative out-of-band phase step", PmNegativeOutOfBand);
        Check("PM empty chunk preserves the prior observed phase", PmEmptyChunkKeepsPrior);
        Check("sample count overflow faults before wrap", CounterOverflow);
        Check("AM nonfinite output faults without publishing chunk", AmOverflow);
        Check("silent AM and zero PM offset survive finite large controls", SilentAmAndLargePm);
        Check("QPSK clamps large positive input to last quadrant", () => BucketClamp(ModulationMode.Qpsk,true));
        Check("QPSK clamps large negative input to first quadrant", () => BucketClamp(ModulationMode.Qpsk,false));
        Check("Multi-FSK clamps large positive input to last tone", () => BucketClamp(ModulationMode.MultiFsk,true));
        Check("Multi-FSK clamps large negative input to first tone", () => BucketClamp(ModulationMode.MultiFsk,false));
        Check("huge finite rate keeps phase increment finite", LargeRate);
        Console.WriteLine("MODULATION STREAM PROBE: " + passed + " passed / " + failed + " failed; synthetic only");
        return failed==0?0:1;
    }
}
