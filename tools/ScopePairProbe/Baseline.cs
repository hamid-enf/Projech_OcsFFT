using System;
using Enf.OcsFFT.Core.Signals;
class Baseline
{
    static int Main()
    {
        double[] a = {1,2,3}, b = {4,5,6};
        var x = ScopeAcquisition.HighRes(a); var y = ScopeAcquisition.HighRes(b);
        var p = ScopeAcquisition.PeakDetect(a); var q = ScopeAcquisition.PeakDetect(b);
        var n = ScopeAcquisition.PeakDetect(new double[] {1,double.NaN});
        double hi = ScopeAcquisition.HighRes(new double[] {double.MaxValue,double.MaxValue})[0];
        var stream = new ScopeAcquisition.StreamAverager(4);
        double ema = stream.Process(new double[] {double.MaxValue,-double.MaxValue})[1];
        var aligned = new ScopeAcquisition.Averager(4);
        aligned.Process(new double[] {double.MaxValue});
        double ema2 = aligned.Process(new double[] {-double.MaxValue})[0];
        Console.WriteLine("split HighRes: {0},{1} (2 outputs, should be 3)", x[0], y[0]);
        Console.WriteLine("split Peak: {0},{1},{2},{3} (4 outputs, should be 6)", p[0],p[1],q[0],q[1]);
        Console.WriteLine("Peak [1,NaN]: {0},{1}", n[0],n[1]);
        Console.WriteLine("HighRes mean(max,max): {0}", hi);
        Console.WriteLine("EMA stream/aligned max to -max: {0}/{1}", ema, ema2);
        return x.Length == 1 && y.Length == 1 && p.Length == 2 && q.Length == 2
            && n[0] == 1 && n[1] == 1 && double.IsInfinity(hi)
            && double.IsInfinity(ema) && double.IsInfinity(ema2) ? 0 : 1;
    }
}
