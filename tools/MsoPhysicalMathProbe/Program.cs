using System;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string label) { if(ok) passed++; else { failed++; Console.WriteLine("FAIL " + label); } }
    private static bool Near(double a, double b, double tol=1e-10) { return !double.IsNaN(a) && !double.IsInfinity(a) && Math.Abs(a-b)<=tol*Math.Max(1.0,Math.Abs(b)); }
    private static bool Same(double[] x, params double[] expected) {
        if(x==null || x.Length!=expected.Length) return false;
        for(int i=0;i<x.Length;i++) if(!Near(x[i],expected[i])) return false;
        return true;
    }
    private static bool Unavailable(MsoMathResult r) { return r!=null && r.Samples==null && r.Impact!=null && r.Impact.SummaryText.StartsWith("Unavailable:"); }
    private static void Main() {
        // Cast numeric values deliberately: the same fixture compiles on R525.
        var derivative=(MsoMathOp)11; var integral=(MsoMathOp)12;
        var d10=MsoMathEngine.Evaluate(new[]{1.0,3.0,6.0},null,derivative,10);
        var d20=MsoMathEngine.Evaluate(new[]{1.0,3.0,6.0},null,derivative,20);
        Check(Same(d10.Samples,20,20,30) && Same(d20.Samples,40,40,60), "physical derivative uses sample rate and backward differences");
        Check(Unavailable(MsoMathEngine.Evaluate(new[]{1.0},null,derivative,10)), "a single sample has no derivative interval");
        Check(!MsoMathEngine.UsesSecondOperand(derivative) && !MsoMathEngine.UsesSecondOperand(integral), "physical calculus is unary");
        var i2=MsoMathEngine.Evaluate(new[]{1.0,3.0,5.0},null,integral,2);
        var i4=MsoMathEngine.Evaluate(new[]{1.0,3.0,5.0},null,integral,4);
        Check(Same(i2.Samples,0,1,3) && Same(i4.Samples,0,.5,1.5), "physical integral uses zero origin and trapezoids in seconds");
        Check(Same(MsoMathEngine.Evaluate(new[]{-2.0,-2.0,-2.0},null,integral,2).Samples,0,-1,-2), "integral preserves DC and sign");
        Check(Same(MsoMathEngine.Evaluate(new[]{5.0},null,integral,10).Samples,0), "integral starts at zero with one sample");
        Check(Unavailable(MsoMathEngine.Evaluate(new[]{1.0,double.NaN},null,derivative,10)), "physical derivative refuses NaN input");
        Check(Unavailable(MsoMathEngine.Evaluate(new[]{1.0,2.0},null,integral,0)), "physical integral refuses invalid rate");
        Check(Unavailable(MsoMathEngine.Evaluate(new[]{0.0,double.MaxValue},null,derivative,2)), "physical derivative overflow is unavailable");
        Check(Unavailable(MsoMathEngine.Evaluate(new[]{double.MaxValue,double.MaxValue},null,integral,.1)), "physical integral overflow is unavailable");
        var oldD=MsoMathEngine.Evaluate(new[]{1.0,3.0,6.0},null,MsoMathOp.Derivative,10);
        var oldI=MsoMathEngine.Evaluate(new[]{1.0,3.0,5.0},null,MsoMathOp.IntegralAc,2);
        Check(Same(oldD.Samples,5.0/3,5.0/3,2.5), "legacy normalized derivative stays numerically unchanged");
        Check(Same(oldI.Samples,-2,-2,0), "legacy normalized integral stays numerically unchanged");
        Check(oldD.Impact.SummaryText.ToLowerInvariant().Contains("display") && oldI.Impact.SummaryText.ToLowerInvariant().Contains("display"), "legacy calculus discloses display normalization");
        Check(d10.Samples!=null && d10.Unit.Symbol()=="V/s" && d10.Impact.SummaryText.Contains("V/s")
            && i2.Samples!=null && i2.Unit.Symbol()=="V*s" && i2.Impact.SummaryText.Contains("V*s"),
            "physical calculus tracks the actual input dimension through derivative/integral");
        Check(new MsoMathUnit(-1, -1, false, true).Symbol() == "1/(V*s)"
            && new MsoMathUnit(1, 1, false, true).Symbol() == "V*s",
            "compound units separate products and group composite denominators");
        var a=new[]{1.0,2.0,3.0}; var b=new[]{2.0,4.0,5.0};
        var add=MsoMathEngine.Evaluate(a,b,MsoMathOp.Add,10);
        var mul=MsoMathEngine.Evaluate(a,b,MsoMathOp.Multiply,10);
        var div=MsoMathEngine.Evaluate(a,b,MsoMathOp.Divide,10);
        Check(Same(add.Samples,3,6,8) && Same(mul.Samples,2,8,15) && Same(div.Samples,.5,.5,.6), "legacy add multiply divide values stay unchanged");
        Check(mul.Unit.Symbol()=="V^2" && mul.Impact.SummaryText.Contains("V^2")
            && !mul.Impact.SummaryText.Contains("dB"), "multiply tracks volts squared without comparing incompatible units");
        Check(div.Unit.Symbol()=="1" && div.Impact.SummaryText.Contains("RMS ")
            && !div.Impact.SummaryText.Contains("dB"), "divide tracks cancelled volts as dimensionless");
        Check(Unavailable(MsoMathEngine.Evaluate(a,new[]{1.0,0.0,1.0},MsoMathOp.Divide,10)), "division by zero still refuses");
        Check(Unavailable(MsoMathEngine.Evaluate(a,new[]{1.0,double.PositiveInfinity,1.0},MsoMathOp.Add,10)), "nonfinite B still refuses");
        Check(Unavailable(MsoMathEngine.Evaluate(a,b,(MsoMathOp)777,10)), "unknown operations remain unavailable");
        var high=new[]{1e90,2e90,3e90,4e90};
        var hc=MsoMathEngine.Evaluate(high,new[]{0.0,0.0,0.0,0.0},MsoMathOp.Add,10);
        Check(hc.Samples!=null && Near(hc.Impact.CorrelationWithA,1.0,1e-12), "correlation avoids overflow of variance product");
        var constant=MsoMathEngine.Evaluate(new[]{2.0,2.0,2.0},new[]{0.0,0.0,0.0},MsoMathOp.Add,10);
        Check(constant.Samples!=null && constant.Impact.SummaryText.Contains("numeric r=n/a"), "constant input does not present zero as a measured correlation");
        var tiny=MsoMathEngine.Evaluate(new[]{1e-9,2e-9,3e-9},new[]{0.0,0.0,0.0},MsoMathOp.Add,10);
        Check(tiny.Samples!=null && tiny.Impact.SummaryText.Contains("Span 2E-09"), "small nonzero span is not formatted as zero");
        Check(MsoMathEngine.OperatorSymbol(derivative).Contains("/s") && MsoMathEngine.OperatorSymbol(integral).Contains("*s"), "new operators disclose their source-relative units");
        Check(MsoMathEngine.OperatorSymbol(MsoMathOp.IntegralAc).ToLowerInvariant().Contains("display"), "legacy integral is not presented as a physical integral");
        // Independent scalar oracle on 128 deterministic modest waveforms and rates.
        int bad=0; var random=new Random(6847);
        for(int c=0;c<128;c++) {
            int n=2+random.Next(15); double fs=.5+random.NextDouble()*900; var x=new double[n];
            for(int k=0;k<n;k++) x[k]=random.NextDouble()*8-4;
            var dr=MsoMathEngine.Evaluate(x,null,derivative,fs); var ir=MsoMathEngine.Evaluate(x,null,integral,fs);
            if(dr.Samples==null || ir.Samples==null) { bad++; continue; }
            double acc=0;
            if(!Near(dr.Samples[0],(x[1]-x[0])*fs) || !Near(ir.Samples[0],0)) bad++;
            for(int k=1;k<n;k++) {
                acc+=(x[k-1]+x[k])/(2*fs);
                if(!Near(dr.Samples[k],(x[k]-x[k-1])*fs) || !Near(ir.Samples[k],acc)) bad++;
            }
        }
        Check(bad==0, "128 random traces match independent time-grid calculus oracle: mismatches="+bad);
        Console.WriteLine("MSO PHYSICAL MATH: {0} passed / {1} failed; synthetic only",passed,failed);
        Environment.Exit(failed==0?0:1);
    }
}
