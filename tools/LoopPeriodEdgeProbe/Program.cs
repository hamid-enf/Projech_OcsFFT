// Independent autocorrelation oracle for the boundary of LoopSeam's search.
// No DAC, hardware, WPF, or antialiasing guarantee.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class LoopPeriodEdgeProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static double Correlation(double[] x, int lag)
    {
        double mean = 0, sum = 0; foreach (double v in x) mean += v; mean /= x.Length;
        for (int i = 0; i + lag < x.Length; i++) sum += (x[i] - mean) * (x[i + lag] - mean);
        return sum / (x.Length - lag);
    }
    private static void Boundary(double period, double phase)
    {
        double[] x = new double[64]; for (int i = 0; i < x.Length; i++) x[i] = Math.Sin(2 * Math.PI * i / period + phase);
        int edge = x.Length / 2; bool maxAtEdge = true;
        double m = Correlation(x, edge - 1), c = Correlation(x, edge), p = Correlation(x, edge + 1);
        for (int lag = 2; lag < edge; lag++) if (Correlation(x, lag) > c) maxAtEdge = false;
        double den = m - 2*c + p; double frac = den == 0 ? 0 : .5 * (m - p) / den;
        frac = Math.Max(-.5, Math.Min(.5, frac));
        double strength; double actual = LoopSeam.EstimatePeriod(x, out strength); double expected = edge + frac;
        Check("last search lag uses real next autocorrelation (p=" + period + ", phase=" + phase + ")",
            maxAtEdge && Math.Abs(actual - expected) < 1e-10 && strength > .75,
            "actual=" + actual.ToString("R") + " oracle=" + expected.ToString("R"));
    }
    public static int Main()
    {
        Boundary(31, 0); Boundary(31.5, 0); Boundary(31.75, .5); Boundary(32, 1); Boundary(32.25, 1); Boundary(33, 1.5);
        double[] interior = new double[128]; for (int i = 0; i < interior.Length; i++) interior[i] = Math.Sin(2*Math.PI*i/16);
        double strength; double p = LoopSeam.EstimatePeriod(interior, out strength);
        Check("interior period remains near 16 samples", Math.Abs(p - 16) < .5 && strength > .75);
        double[] dc = new double[64]; for (int i = 0; i < dc.Length; i++) dc[i] = 3;
        Check("constant table still refuses period", LoopSeam.EstimatePeriod(dc, out strength) == 0 && strength == 0);
        Console.WriteLine("LOOP PERIOD EDGE: " + pass + " passed / " + fail + " failed (synthetic; no device)");
        return fail == 0 ? 0 : 1;
    }
}
