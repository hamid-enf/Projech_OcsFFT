// Synthetic-only correctness and microbenchmark for the experimental chart.
// The sequential reference is deliberately independent of the product search.
using System;
using System.Diagnostics;
using Enf.OcsFFT.Charting.Native;

internal static class Program
{
    private static bool Reference(NativeTrace trace, double time, double radius, out double edge)
    {
        edge=double.NaN;
        if(trace==null || trace.Mode!=NativeTraceMode.DigitalStep || double.IsNaN(time) || double.IsInfinity(time)
            || double.IsNaN(radius) || double.IsInfinity(radius) || radius<0) return false;
        bool found=false; double best=radius;
        for(int i=1;i<trace.Count;i++)
        {
            double a=trace.YAt(i-1),b=trace.YAt(i);
            if(trace.BreakBefore(i)||double.IsNaN(a)||double.IsInfinity(a)||double.IsNaN(b)||double.IsInfinity(b)||a==b) continue;
            double x=trace.XAt(i), d=Math.Abs(x-time);
            if(d<=best && (!found || d<best)) {found=true;best=d;edge=x;}
        }
        return found;
    }
    private static bool ReferenceVisible(NativeTrace trace, double time, double radius, double lo, double hi, out double edge)
    {
        edge = double.NaN;
        if (trace == null || trace.Mode != NativeTraceMode.DigitalStep || double.IsNaN(time) || double.IsInfinity(time)
            || double.IsNaN(radius) || double.IsInfinity(radius) || radius < 0
            || double.IsNaN(lo) || double.IsInfinity(lo) || double.IsNaN(hi) || double.IsInfinity(hi) || hi < lo) return false;
        bool found = false; double best = radius;
        for (int i = 1; i < trace.Count; i++)
        {
            double x = trace.XAt(i), a = trace.YAt(i - 1), b = trace.YAt(i);
            if (x < lo || x > hi || trace.BreakBefore(i) || double.IsNaN(a) || double.IsInfinity(a)
                || double.IsNaN(b) || double.IsInfinity(b) || a == b) continue;
            double distance = Math.Abs(x - time);
            if (distance <= best && (!found || distance < best)) { found = true; best = distance; edge = x; }
        }
        return found;
    }
    private static bool SameVisible(NativeTrace trace, double time, double radius, double lo, double hi)
    {
        double a, b; bool x = ReferenceVisible(trace, time, radius, lo, hi, out a);
        bool y = NativeDigitalEdges.TryNearest(trace, time, radius, lo, hi, out b);
        return x == y && (x ? BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b) : double.IsNaN(b));
    }
    private static bool Same(NativeTrace trace,double time,double radius)
    {
        double a,b; bool x=Reference(trace,time,radius,out a), y=NativeDigitalEdges.TryNearest(trace,time,radius,out b);
        return x==y && (x ? BitConverter.DoubleToInt64Bits(a)==BitConverter.DoubleToInt64Bits(b) : double.IsNaN(b));
    }
    private static int Main()
    {
        var rng=new Random(460); bool oracle=true; int tests=0;
        for(int trial=0;trial<400;trial++)
        {
            int n=2+rng.Next(500);var x=new double[n];var y=new double[n];var gaps=new bool[n];
            for(int i=0;i<n;i++) {x[i]=i*.001;int k=rng.Next(12);y[i]=k==0?double.NaN:k==1?double.PositiveInfinity:k%2;gaps[i]=rng.Next(17)==0;}
            var trace=new NativeTrace(x,y,gaps,NativeTraceMode.DigitalStep);
            for(int k=0;k<50;k++)
            {
                double time=(rng.NextDouble()*(n+4)-2)*.001, radius=k%7==0?0:rng.NextDouble()*.05;
                oracle &= Same(trace,time,radius); tests++;
            }
            oracle &= Same(trace,double.MaxValue,double.MaxValue) && Same(trace,-double.MaxValue,double.MaxValue)
                && Same(trace,double.NaN,.1) && Same(trace,0,double.PositiveInfinity) && Same(trace,0,-1);
        }
        var tie=new NativeTrace(new[]{0.0,1,2,3},new[]{0.0,1,0,1},null,NativeTraceMode.DigitalStep);
        double at; oracle &= NativeDigitalEdges.TryNearest(tie,1.5,.5,out at) && at==1
            && NativeDigitalEdges.TryNearest(tie,2,0,out at) && at==2 && !NativeDigitalEdges.TryNearest(tie,2.01,0,out at);
        double boundaryX=-501950509.7175947, boundaryTime=929128172.841568, boundaryRadius=1431078682.5591626;
        var roundBoundary=new NativeTrace(new[]{boundaryX-1,boundaryX,0.0},new[]{0.0,1,1},null,NativeTraceMode.DigitalStep);
        bool boundary = boundaryX < boundaryTime-boundaryRadius && Same(roundBoundary,boundaryTime,boundaryRadius)
            && NativeDigitalEdges.TryNearest(roundBoundary,boundaryTime,boundaryRadius,out at) && at==boundaryX;
        Console.WriteLine("["+(boundary?"PASS":"FAIL")+"] large floating-point radius boundary agrees with direct distance");
        oracle &= boundary;
        bool visible = true; int visibleCases = 0;
        for (int trial = 0; trial < 400; trial++)
        {
            int n = 2 + rng.Next(300); var x = new double[n]; var y = new double[n]; var gaps = new bool[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = i * .001; int k = rng.Next(12); y[i] = k == 0 ? double.NaN : k == 1 ? double.PositiveInfinity : k % 2;
                gaps[i] = rng.Next(17) == 0;
            }
            var trace = new NativeTrace(x, y, gaps, NativeTraceMode.DigitalStep);
            for (int k = 0; k < 50; k++)
            {
                double first = rng.NextDouble() * (n - 1) * .001, last = rng.NextDouble() * (n - 1) * .001;
                double lo = Math.Min(first, last), hi = Math.Max(first, last);
                if (k % 5 == 0) lo = x[rng.Next(n)];
                if (k % 7 == 0) hi = x[rng.Next(n)];
                if (hi < lo) { double swap = lo; lo = hi; hi = swap; }
                double time = (rng.NextDouble() * (n + 4) - 2) * .001, radius = k % 9 == 0 ? 0 : rng.NextDouble() * .05;
                visible &= SameVisible(trace, time, radius, lo, hi); visibleCases++;
            }
        }
        double clipped;
        var near = new NativeTrace(new[] { 0.0, .249, .3, .7, .751, 1.0 },
            new[] { 0.0, 1, 0, 0, 1, 1 }, null, NativeTraceMode.DigitalStep);
        visible &= NativeDigitalEdges.TryNearest(near, .25, .1, .25, .75, out clipped) && clipped == .3
            && !NativeDigitalEdges.TryNearest(near, .25, .01, .25, .75, out clipped) && double.IsNaN(clipped)
            && NativeDigitalEdges.TryNearest(tie, 1, 0, 1, 1, out clipped) && clipped == 1
            && !NativeDigitalEdges.TryNearest(tie, 1, 1, double.NaN, 2, out clipped)
            && !NativeDigitalEdges.TryNearest(tie, 1, 1, 2, 1, out clipped);
        Console.WriteLine("[" + (visible ? "PASS" : "FAIL") + "] " + visibleCases
            + " visible-window queries match independent full scan; inclusive boundaries and invalid windows");
        oracle &= visible;
        int count=8192;var xs=new double[count];var ys=new double[count];var seam=new bool[count];
        for(int i=0;i<count;i++){xs[i]=i*.001;ys[i]=i%2;seam[i]=i%97==0;}
        var dense=new NativeTrace(xs,ys,seam,NativeTraceMode.DigitalStep);
        int queries=12000;var q=new double[queries];var want=new double[queries];var found=new bool[queries];
        for(int i=0;i<queries;i++) q[i]=rng.NextDouble()*8.2;
        double temp; for(int i=0;i<100;i++){Reference(dense,q[i],.004,out temp);NativeDigitalEdges.TryNearest(dense,q[i],.004,out temp);}
        var watch=Stopwatch.StartNew();for(int i=0;i<queries;i++) found[i]=Reference(dense,q[i],.004,out want[i]);watch.Stop();long linear=watch.ElapsedMilliseconds;
        watch.Restart();for(int i=0;i<queries;i++){bool actual=NativeDigitalEdges.TryNearest(dense,q[i],.004,out temp);oracle &= actual==found[i] && (!actual || temp==want[i]);}watch.Stop();long product=watch.ElapsedMilliseconds;
        Console.WriteLine("["+(oracle?"PASS":"FAIL")+"] "+tests+" random bounded lookups, exact edges/ties, invalid and extreme inputs plus "+queries+" dense queries equal the sequential oracle");
        Console.WriteLine("SYNTHETIC MICROBENCH: "+queries+" lookups over 8192-point snapshot; reference="+linear+" ms; product="+product+" ms (not WPF/hardware throughput)");
        return oracle?0:1;
    }
}
