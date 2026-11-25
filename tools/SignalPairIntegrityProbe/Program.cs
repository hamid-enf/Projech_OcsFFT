// Synthetic unequal/fragmented source fixtures against the actual Core pair and
// math APIs. This is not a WPF, audio, DAC, timing or hardware capture test.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class SignalPairIntegrityProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static bool Near(double a, double b) { return Math.Abs(a-b) < 1e-10; }
    private static bool Safe(Func<bool> test)
    { try { return test(); } catch (Exception) { return false; } }
    private static bool Values(double[] a, double start, int count)
    { if (a == null || a.Length != count) return false; for (int i=0;i<count;i++) if (a[i] != start+i) return false; return true; }
    private static int Pending(DualChannelSource p, string side)
    { PropertyInfo x=typeof(DualChannelSource).GetProperty("PendingSamples"+side); return x==null ? -1 : (int)x.GetValue(p,null); }
    private static bool Fault(DualChannelSource p)
    { PropertyInfo x=typeof(DualChannelSource).GetProperty("IsFaulted"); return x!=null && (bool)x.GetValue(p,null); }
    private static double[] Snapshot(DualChannelSource p, string side)
    { MethodInfo m=typeof(DualChannelSource).GetMethod("SnapshotPending"+side); return m==null ? null : (double[])m.Invoke(p,null); }
    private sealed class Source : ISampleSource
    {
        readonly double start; readonly int[] chunks; int part; double[] reused;
        public int Calls; public bool Throw, Oversize, ReturnNull, Reuse, LieAfterGenerate, ThrowOnReset;
        public double SampleRateHz { get { return 64; } }
        public long SamplesEmitted { get; private set; }
        public Source(double start, params int[] chunks) { this.start=start; this.chunks=chunks; }
        public double[] Generate(int count)
        {
            Calls++; if (Throw) throw new InvalidOperationException("injected source failure");
            if (ReturnNull) return null;
            int cap = part < chunks.Length ? chunks[part++] : count;
            int n = Oversize ? count+1 : Math.Min(count, cap);
            var a = Reuse && reused != null && reused.Length == n ? reused : new double[n];
            if (Reuse) reused=a;
            for (int i=0;i<n;i++) a[i]=start+SamplesEmitted+i;
            SamplesEmitted+=n+(LieAfterGenerate ? 1 : 0); return a;
        }
        public void Reset() { if(ThrowOnReset) throw new InvalidOperationException("injected reset failure"); SamplesEmitted=0; part=0; Calls=0; }
    }
    private static bool Refuse(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }
    private static bool Reject(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
    private static bool MathEqual()
    {
        double[] a={1,2,-3}, b={4,-2,.5};
        foreach (SignalLabMathOp op in Enum.GetValues(typeof(SignalLabMathOp)))
        {
            var x=SignalLabDacPlanner.ComputeMath(a,b,op);
            for(int i=0;i<a.Length;i++)
            {
                double e=op==SignalLabMathOp.Subtract ? a[i]-b[i] :
                    op==SignalLabMathOp.Multiply ? a[i]*b[i] :
                    op==SignalLabMathOp.AmModulate ? a[i]*(1+.5*b[i]) :
                    op==SignalLabMathOp.EnvelopeMax ? Math.Max(a[i],b[i]) :
                    op==SignalLabMathOp.SoftClipSum ? 3*Math.Tanh((a[i]+b[i])/3) : a[i]+b[i];
                if(x.Length!=3 || !Near(x[i],e)) return false;
            }
        }
        return true;
    }
    private static bool ShortMathRefused()
    {
        foreach (SignalLabMathOp op in Enum.GetValues(typeof(SignalLabMathOp)))
            if (!Refuse(()=>SignalLabDacPlanner.ComputeMath(new double[]{1,2,3},new double[]{4},op))) return false;
        return true;
    }
    private static bool Preserve(bool aAhead)
    {
        var a = aAhead ? new Source(100,4,2) : new Source(100,2,4);
        var b = aAhead ? new Source(10,2,4) : new Source(10,4,2);
        var p=new DualChannelSource(a,b,0); var x=p.GeneratePair(4);
        if (!Values(x[0],100,2) || !Values(x[1],10,2) || p.SamplesEmitted!=2 ||
            Pending(p,"A")!=(aAhead?2:0) || Pending(p,"B")!=(aAhead?0:2)) return false;
        var y=p.GeneratePair(4);
        return Values(y[0],102,4) && Values(y[1],12,4) && p.SamplesEmitted==6 && Pending(p,"A")==0 && Pending(p,"B")==0;
    }
    private static bool DryWait()
    {
        var a=new Source(100); var b=new Source(10,0,0,4);
        var p=new DualChannelSource(a,b,0); var first=p.GeneratePair(4); var second=p.GeneratePair(4);
        if(first[0].Length!=0 || first[1].Length!=0 || second[0].Length!=0 || second[1].Length!=0 || a.Calls!=1 || Pending(p,"A")!=4) return false;
        var last=p.GeneratePair(4);
        return Values(last[0],100,4) && Values(last[1],10,4) && p.SamplesEmitted==4 && a.Calls==1;
    }
    private static bool Mutual()
    {
        var p=new DualChannelSource(new Source(1,2,2),new Source(10,4,2),.5);
        var x=p.GeneratePair(4); if(!Values(x[0],1,2) || x[1].Length!=2 || !Near(x[1][0],15) || !Near(x[1][1],22)) return false;
        var y=p.GeneratePair(2); return Values(y[0],3,2) && y[1].Length==2 && Near(y[1][0],30) && Near(y[1][1],39) && p.SamplesEmitted==4;
    }
    private static bool View(bool math)
    {
        var p=new DualChannelSource(new Source(100,4,2),new Source(10,2,4),0);
        ISampleSource view=math ? p.MathView(SignalLabMathOp.Subtract) : p.SummedView();
        var x=view.Generate(4); var y=view.Generate(4);
        if(x.Length!=2 || y.Length!=4 || view.SamplesEmitted!=6 || p.SamplesEmitted!=6) return false;
        for(int i=0;i<2;i++) if(x[i]!=(math ? 90 : 110+2*i)) return false;
        for(int i=0;i<4;i++) if(y[i]!=(math ? 90 : 114+2*i)) return false;
        return true;
    }
    private static bool FailureRetained()
    {
        var a=new Source(100); var b=new Source(10){ Throw=true }; var p=new DualChannelSource(a,b,0);
        if(!Reject(()=>p.GeneratePair(4)) || !Fault(p) || Pending(p,"A")!=4 || !Values(Snapshot(p,"A"),100,4)
            || !Reject(()=>p.GeneratePair(4))) return false;
        b.Throw=false; p.Reset();
        if (Fault(p) || Pending(p,"A")!=0 || Pending(p,"B")!=0) return false;
        var x=p.GeneratePair(4); var y=p.GeneratePair(4);
        return Values(x[0],100,4) && Values(x[1],10,4) && Values(y[0],104,4)
            && Values(y[1],14,4) && p.SamplesEmitted==8;
    }
    private static bool FailedReset(bool failA)
    {
        var a=new Source(100); var b=new Source(10,0,4); var p=new DualChannelSource(a,b,0);
        var dry=p.GeneratePair(4); if(dry[0].Length!=0 || Pending(p,"A")!=4) return false;
        if(failA)a.ThrowOnReset=true;else b.ThrowOnReset=true;
        if(!Reject(()=>p.Reset()) || !Fault(p) || !Values(Snapshot(p,"A"),100,4) || !Reject(()=>p.GeneratePair(4)))return false;
        a.ThrowOnReset=b.ThrowOnReset=false;p.Reset();
        if(Fault(p) || Pending(p,"A")!=0) return false;
        p.GeneratePair(4);var next=p.GeneratePair(4);
        return Values(next[0],100,4) && Values(next[1],10,4);
    }
    private static bool IqPair()
    {
        var src=new IqSignal(64,4,4,17,.8); var refsrc=new IqSignal(64,4,4,17,.8);
        var p=new DualChannelSource(src.IChannel,src.QChannel,0);var ri=refsrc.IChannel;var rq=refsrc.QChannel;
        foreach(int n in new[]{1,3,17,2,64,7})
        {
            var actual=p.GeneratePair(n);var ai=ri.Generate(n);var aq=rq.Generate(n);
            for(int i=0;i<n;i++)if(actual[0][i]!=ai[i] || actual[1][i]!=aq[i])return false;
        }
        p.Reset();ri.Reset();rq.Reset();var after=p.GeneratePair(7);var r0=ri.Generate(7);var r1=rq.Generate(7);
        for(int i=0;i<7;i++)if(after[0][i]!=r0[i] || after[1][i]!=r1[i])return false;
        return p.SamplesEmitted==7 && !Fault(p);
    }
    private static bool Malformed(bool nullReturn)
    {
        var b=new Source(10); b.ReturnNull=nullReturn; b.Oversize=!nullReturn;
        var p=new DualChannelSource(new Source(100),b,0);
        return Reject(()=>p.GeneratePair(4)) && Fault(p) && Pending(p,"A")==4 && (nullReturn || Pending(p,"B")==5);
    }
    private static bool ReusedArray()
    {
        var a=new Source(100){ Reuse=true }; var b=new Source(10,0,8); var p=new DualChannelSource(a,b,0);
        var first=p.GeneratePair(4);
        if(first[0].Length!=0 || !Values(Snapshot(p,"A"),100,4)) return false;
        var next=p.GeneratePair(8);
        return Values(next[0],100,8) && Values(next[1],10,8) && p.SamplesEmitted==8;
    }
    private sealed class RateSource : ISampleSource
    {
        public double SampleRateHz { get; private set; } public long SamplesEmitted { get { return 0; } }
        public RateSource(double rate) { SampleRateHz=rate; }
        public double[] Generate(int n) { return new double[0]; } public void Reset() { }
    }
    private sealed class RandomSource : ISampleSource
    {
        readonly Random rng; readonly double start;
        public double SampleRateHz { get { return 64; } }
        public long SamplesEmitted { get; private set; }
        public RandomSource(int seed,double start){rng=new Random(seed);this.start=start;}
        public double[] Generate(int count)
        { int n=rng.Next(count+1); var a=new double[n];for(int i=0;i<n;i++)a[i]=start+SamplesEmitted+i;SamplesEmitted+=n;return a; }
        public void Reset(){SamplesEmitted=0;}
    }
    private static bool Randomized()
    {
        for(int seed=1;seed<=100;seed++)
        {
            var a=new RandomSource(seed,100); var b=new RandomSource(seed+10000,10);
            var p=new DualChannelSource(a,b,0); var counts=new Random(seed+20000); long emitted=0;
            for(int tick=0;tick<100;tick++)
            {
                int count=counts.Next(1,9); var pair=p.GeneratePair(count); int n=pair[0].Length;
                if(n>count || !Values(pair[0],100+emitted,n) || !Values(pair[1],10+emitted,n)) return false;
                emitted+=n;
                int pa=(int)(a.SamplesEmitted-emitted), pb=(int)(b.SamplesEmitted-emitted);
                if(p.SamplesEmitted!=emitted || Pending(p,"A")!=pa || Pending(p,"B")!=pb ||
                    !Values(Snapshot(p,"A"),100+emitted,pa) || !Values(Snapshot(p,"B"),10+emitted,pb)) return false;
            }
        }
        return true;
    }
    public static int Main()
    {
        Check("all six math formulas unchanged for equal lengths",Safe(MathEqual));
        Check("all math operations reject a shorter B rather than zero padding",Safe(ShortMathRefused));
        Check("math rejects null and an empty/mismatched B",Safe(()=>Refuse(()=>SignalLabDacPlanner.ComputeMath(new double[]{1},null,SignalLabMathOp.Multiply))
            && Refuse(()=>SignalLabDacPlanner.ComputeMath(new double[]{1},new double[0],SignalLabMathOp.Sum))
            && Refuse(()=>SignalLabDacPlanner.ComputeMath(new double[]{1},new double[]{2,3},SignalLabMathOp.Sum))));
        Check("both empty inputs give an empty result",Safe(()=>SignalLabDacPlanner.ComputeMath(new double[0],new double[0],SignalLabMathOp.Sum).Length==0));
        Check("A-ahead buffered without loss or phantom pairs",Safe(()=>Preserve(true)));
        Check("B-ahead buffered without loss or phantom pairs",Safe(()=>Preserve(false)));
        Check("dry peer retains data and does not repull an ahead source",Safe(DryWait));
        Check("pending tails survive same-source array reuse",Safe(ReusedArray));
        Check("random fragmented streams preserve both indexed ledgers across 10,000 ticks",Safe(Randomized));
        Check("mutual AM pairs only matching observed samples",Safe(Mutual));
        Check("sum view emits and counts only matched samples",Safe(()=>View(false)));
        Check("math view emits and counts only matched samples",Safe(()=>View(true)));
        Check("both channel rates must be equal, positive and finite",Safe(()=> {
            foreach(double r in new[]{0.0,-1.0,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                if(!Refuse(()=>new DualChannelSource(new RateSource(r),new RateSource(r),0)))return false;
            return Refuse(()=>new DualChannelSource(new RateSource(64),new RateSource(63),0)); }));
        Check("zero request does not read either source",Safe(()=> { var a=new Source(0); var b=new Source(0); var empty=new DualChannelSource(a,b,0);
            var zero=empty.GeneratePair(0); return zero[0].Length==0 && zero[1].Length==0 && a.Calls==0 && b.Calls==0; }));
        Check("source fault holds previous peer data and requires reset",Safe(FailureRetained));
        Check("failed A reset retains pending and faults until a successful reset",Safe(()=>FailedReset(true)));
        Check("failed B reset retains pending and faults until a successful reset",Safe(()=>FailedReset(false)));
        Check("IQ twin views remain paired across varying ticks and reset",Safe(IqPair));
        Check("null return faults rather than silently inventing samples",Safe(()=>Malformed(true)));
        Check("oversized return faults and retains observed arrays",Safe(()=>Malformed(false)));
        Check("inconsistent source counter faults with observed samples retained",Safe(()=> { var a=new Source(100); var b=new Source(10){ LieAfterGenerate=true };
            var pair=new DualChannelSource(a,b,0); return Reject(()=>pair.GeneratePair(4)) && Fault(pair)
                && Values(Snapshot(pair,"A"),100,4) && Values(Snapshot(pair,"B"),10,4); }));
        Check("out-of-band source advance faults instead of claiming coherence",Safe(()=> { var a=new Source(0); var b=new Source(0);
            var ext=new DualChannelSource(a,b,0); a.Generate(1); return Reject(()=>ext.GeneratePair(2)) && Fault(ext)
                && a.Calls==1 && b.Calls==0 && Pending(ext,"A")==0; }));
        Check("already-skewed source counters cannot form a fresh pair",Safe(()=> { var lead=new Source(0); lead.Generate(1);
            return Refuse(()=>new DualChannelSource(lead,new Source(0),0)); }));
        Console.WriteLine("SIGNAL PAIR: "+pass+" passed / "+fail+" failed (synthetic only; no board or WPF)");
        return fail==0?0:1;
    }
}
