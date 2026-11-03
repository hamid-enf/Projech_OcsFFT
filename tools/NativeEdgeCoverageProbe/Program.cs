// Actual NativeDigitalEdges, independently checked against an interval oracle.
// No WPF, capture, physical clock or decoder semantics are implied.
using System;
using Enf.OcsFFT.Charting.Native;

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string name)
    {
        if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + name); }
    }
    private static bool Find(NativeTrace trace, double t, double radius, double lo, double hi, out double edge)
    {
#if BASELINE_ADAPTER
        // Exact R527-and-earlier surface helper; used only to measure baseline.
        return NativeDigitalEdges.TryNearest(trace, t, radius, lo, hi, out edge);
#else
        return NativeDigitalEdges.TryNearestCovered(trace, t, radius, lo, hi, out edge);
#endif
    }
    private static bool Known(double[] y, bool[] seams, int i)
    { return !seams[i] && !double.IsNaN(y[i-1]) && !double.IsInfinity(y[i-1])
        && !double.IsNaN(y[i]) && !double.IsInfinity(y[i]); }

    // Brute force every candidate and every sample interval. A gap matters
    // iff its open interior overlaps the target-to-edge interval. This does
    // not use the product's binary searches or connected-component scan.
    private static bool Oracle(double[] x, double[] y, bool[] seam, double t, double r,
        double lo, double hi, out double expected)
    {
        expected=double.NaN;
        if (t < lo || t > hi || t < x[0] || t > x[x.Length-1]) return false;
        double best=double.PositiveInfinity;
        for (int i=1;i<x.Length;i++)
        {
            if (!Known(y,seam,i) || y[i-1]==y[i] || x[i]<lo || x[i]>hi) continue;
            double dist=Math.Abs(x[i]-t);
            if (dist>r || dist>=best) continue;
            double a=Math.Min(x[i],t), b=Math.Max(x[i],t); bool covered=true;
            for (int j=1;j<x.Length;j++)
                if (Math.Max(a,x[j-1]) < Math.Min(b,x[j]) && !Known(y,seam,j)) { covered=false; break; }
            if (covered) { best=dist; expected=x[i]; }
        }
        return !double.IsNaN(expected);
    }
    private static NativeTrace Trace(double[] x,double[] y,bool[] seams)
    { return new NativeTrace(x,y,seams,NativeTraceMode.DigitalStep); }
    private static bool Case(double[] x,double[] y,bool[] seams,double t,double r,double lo,double hi,
                             bool expected,double value)
    {
        double edge; bool ok=Find(Trace(x,y,seams),t,r,lo,hi,out edge);
        return ok==expected && (ok ? edge==value : double.IsNaN(edge));
    }
    private static void Main()
    {
        double[] x={0,1,2,3,4,5,6}, y={0,1,1,1,0,0,0};
        bool[] seam={false,false,true,false,false,false,false};
        Check(Case(x,y,seam,2.1,1.2,0,6,false,0),"seam blocks a near edge on the other side");
        Check(Case(x,y,seam,2.1,2,0,6,true,4),"farther covered edge wins over nearer cross-seam edge");
        Check(Case(x,y,seam,1.9,1.1,0,6,false,0),"target inside interrupted interval cannot snap");
        Check(Case(x,y,seam,1,0,0,6,true,1),"actual edge at an exact sample remains eligible");
        Check(Case(x,y,seam,4.1,.1,0,6,true,4),"inclusive radius retains a covered edge");
        Check(Case(x,y,seam,4,0,4,6,true,4),"edge on the viewport boundary is eligible");
        Check(Case(x,y,seam,3.9,1,4,6,false,0),"cursor outside viewport is refused");
        Check(Case(x,y,seam,-.1,3,-1,6,false,0),"cursor outside record is refused");
        double[] y2={0,1,double.NaN,1,0,0,0}; var no=new bool[7];
        Check(Case(x,y2,no,2,1.1,0,6,false,0),"nonfinite target does not snap across missing samples");
        Check(Case(x,y2,no,2.875,1.2,0,6,false,0),"target inside nonfinite interval does not snap");
        Check(Case(x,y2,no,3.1,2.2,0,3.5,false,0),"missing samples block an edge on the far side");
        Check(Case(x,y2,no,1,0,0,6,true,1),"actual edge next to a later gap remains eligible");
        bool[] seamRight={false,false,false,true,false,false,false};
        Check(Case(x,y,seamRight,1.9,2.2,1.5,6,false,0),"right-hand seam blocks a later edge");
        double[] y3={0,1,0,1,0,0,0};
        Check(Case(x,y3,no,2.5,.5,0,6,true,2),"covered equal-distance ties select earlier time");
        Check(Case(x,y3,no,2.5,.499,0,6,false,0),"covered edge beyond radius is not selected");
        Check(Case(x,y3,no,0,1,0,6,true,1) && Case(x,y3,no,4,0,0,6,true,4),
            "record endpoints and exact-radius edges are handled without extrapolation");
        Check(Case(x,y3,no,2.9,.2,0,2.95,false,0),"edge outside the viewport is excluded even within radius");
        double oldEdge;
        Check(NativeDigitalEdges.TryNearest(Trace(x,y,seam),2.1,1.2,0,6,out oldEdge) && oldEdge==1,
            "legacy distance-only helper remains backward compatible");
        double edge;
        Check(!Find(null,1,1,0,6,out edge) && double.IsNaN(edge),"null trace is rejected");
        Check(!Find(Trace(x,y3,no),double.NaN,1,0,6,out edge)
            && !Find(Trace(x,y3,no),1,-1,0,6,out edge)
            && !Find(Trace(x,y3,no),1,double.PositiveInfinity,0,6,out edge),"invalid target or radius is rejected");
        Check(!Find(Trace(x,y3,no),1,1,double.NaN,6,out edge)
            && !Find(Trace(x,y3,no),1,1,4,3,out edge),"invalid viewport is rejected");
        var analog=new NativeTrace(new[]{0.0,1.0},new[]{0.0,1.0},null,NativeTraceMode.Analog);
        Check(!Find(analog,.5,1,0,1,out edge),"analog trace is rejected");

        var rng=new Random(528); bool random=true;
        for (int n=0;n<6000;n++)
        {
            int count=4+rng.Next(60); var xs=new double[count]; var ys=new double[count]; var breaks=new bool[count];
            for (int i=0;i<count;i++)
            {
                if (i>0) xs[i]=xs[i-1]+(1+rng.Next(4))*.125;
                int k=rng.Next(10); ys[i]=k==0 ? double.NaN : (k==1 ? double.PositiveInfinity : (k & 1));
                breaks[i]=rng.Next(8)==0;
            }
            int l=rng.Next(count-1), h=l+1+rng.Next(count-l-1);
            double min=xs[l], max=xs[h], t;
            int j=rng.Next(count);
            if (j==count-1 || rng.Next(4)==0) t=xs[j];
            else t=xs[j]+(xs[j+1]-xs[j])*(rng.Next(1,4)*.25);
            if (rng.Next(20)==0) t=xs[0]-.125;
            double radius=rng.Next(0,25)*.125;
            double expected; bool found=Find(Trace(xs,ys,breaks),t,radius,min,max,out edge);
            bool want=Oracle(xs,ys,breaks,t,radius,min,max,out expected);
            if (found!=want || (found ? edge!=expected : !double.IsNaN(edge))) { random=false; break; }
        }
        Check(random,"6000 nonuniform gap, seam, radius and viewport cases match brute-force interval oracle");
        var bx=new double[8192]; var by=new double[8192]; var bs=new bool[8192];
        for(int i=0;i<bx.Length;i++) { bx[i]=i*.25; by[i]=i%2; }
        bs[4000]=true;
        double oracleEdge; bool f=Find(Trace(bx,by,bs),1000.125,3,0,bx[bx.Length-1],out edge);
        bool o=Oracle(bx,by,bs,1000.125,3,0,bx[bx.Length-1],out oracleEdge);
        Check(f==o && (!f || edge==oracleEdge),"full 8192-sample trace respects a seam and real edge indices");
        Console.WriteLine("NATIVE EDGE COVERAGE: {0} passed / {1} failed; display only",passed,failed);
        Environment.ExitCode=failed==0 ? 0 : 1;
    }
}
