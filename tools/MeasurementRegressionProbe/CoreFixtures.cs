// Synthetic pulse-state fixtures; analytical waveform expectations only.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal static class MeasurementCoreFixtures
{
    private static int pass, fail;
    private static void Check(string name, bool ok, IeeePulseReport r)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " bimodal=" + r.IsBimodal
            + " base=" + r.Vbase.ToString("G6", CultureInfo.InvariantCulture)
            + " top=" + r.Vtop.ToString("G6", CultureInfo.InvariantCulture)
            + " overshoot=" + r.OvershootPosPercent.ToString("G6", CultureInfo.InvariantCulture));
        if (ok) pass++; else fail++;
    }
    private static IeeePulseReport Analyze(double[] samples)
    { return IeeePulseMetrics.Analyze(samples, 48000, ThresholdSet.Relative10_50_90(), IeeeReferenceMode.Ieee181TopBase); }
    public static int Main()
    {
        foreach (double cycles in new[] { 4.0, 17.0, 31.37, 100.3 })
        {
            var sine = new double[8192];
            for (int i = 0; i < sine.Length; i++) sine[i] = 1.7 + .7 * Math.Sin(2 * Math.PI * cycles * i / sine.Length + .31);
            var r = Analyze(sine);
            Check("sine " + cycles + " cycles: do not call sinusoidal peaks flat pulse states", !r.IsBimodal
                && r.Vbase == r.Vmin && r.Vtop == r.Vmax && r.OvershootPosPercent == 0, r);
        }
        var triangle = new double[8192];
        for (int i = 0; i < triangle.Length; i++) { double t = (i % 400) / 400.0; triangle[i] = t < .5 ? -1 + 4 * t : 3 - 4 * t; }
        var tri = Analyze(triangle); Check("triangle has no two flat pulse states", !tri.IsBimodal, tri);
        foreach (int duty in new[] { 10, 50, 90 })
        {
            var square = new double[8000]; int state = 0x1537;
            for (int i = 0; i < square.Length; i++)
            {
                int phase = i % 200; state = (state * 1103515245 + 12345) & 0x7fffffff;
                double noise = ((state % 1001) / 1000.0 - .5) * .02;
                square[i] = phase < duty * 2 ? 1 + noise : noise;
                if (phase == 0) square[i] = 1.10; // observed positive ringing, one real sample
                if (phase == duty * 2) square[i] = -.05;
            }
            var r = Analyze(square);
            Check("pulse " + duty + "% duty with 1% noise and ringing keeps both states", r.IsBimodal
                && Math.Abs(r.Vbase) < .025 && Math.Abs(r.Vtop - 1) < .025
                && r.OvershootPosPercent > 7 && r.OvershootPosPercent < 13, r);
        }
        Console.WriteLine("MEASUREMENT CORE FIXTURES: " + pass + " passed / " + fail + " failed (synthetic, not a standards-conformance claim)");
        return fail == 0 ? 0 : 1;
    }
}
