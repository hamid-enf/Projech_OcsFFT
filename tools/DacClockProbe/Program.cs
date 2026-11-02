// Independent exhaustive register-pair oracle for the DAC clock model.
// These are synthetic numerical checks, not a board, calibrated clock, or DAC test.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class DacClockProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) pass++; else fail++; }
    private static double BruteError(double timclk, double target, int length, int cycles)
    {
        double ideal = (timclk / target) * (cycles / (double)length); double best = double.PositiveInfinity;
        // Enumerate every allowed first register factor. For that factor,
        // monotonicity leaves at most the adjacent floor/ceil second factors.
        for (int a = 1; a <= 65536; a++)
        {
            int maxB = Math.Min(65536, int.MaxValue / a); if (maxB < 1) break;
            double at = ideal / a; int lo = at < 1 ? 1 : (at >= maxB ? maxB : (int)Math.Floor(at));
            for (int b = lo; b <= Math.Min(maxB, lo + 1); b++)
            {
                long divider = (long)a * b;
                double f = (timclk / divider) * (cycles / (double)length);
                double err = Math.Abs(f - target); if (err < best) best = err;
            }
        }
        return best;
    }
    private static int Benchmark()
    {
        var cases = new[] { Tuple.Create("normal-exact-4096", 1000.0, 4096),
            Tuple.Create("normal-approx-4096", 997.0, 4096), Tuple.Create("low-4096", 0.0003, 4096),
            Tuple.Create("low-wide-65535", 0.0013, 65535), Tuple.Create("below-reach-65535", 1e-9, 65535) };
        foreach (var item in cases)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var plan = DacClock.SelectPoints(240000000.0, item.Item2, DacClock.WaveShapeKind.Sine, 16, item.Item3);
            sw.Stop();
            Console.WriteLine("DACBENCH|" + item.Item1 + "|" + sw.ElapsedMilliseconds + "|" + plan.Ok + "|" + plan.Points
                + "|" + (plan.Plan == null ? "none" : plan.Plan.Path));
        }
        return 0;
    }
    private static int EmitOracle()
    {
        var rng = new Random(449); const double clk = 240000000.0;
        for (int i = 0; i < 160; i++)
        {
            double ideal = i < 4 ? new double[] { 65536.01, 65537.0, 1590248465.0, int.MaxValue - 9.0 }[i]
                : 65536.0 + rng.NextDouble() * (int.MaxValue - 100.0 - 65536.0);
            int length = 16 + rng.Next(485), cycles = 1 + rng.Next(12);
            double target = (clk / ideal) * (cycles / (double)length);
            var plan = DacClock.Solve(clk, target, length, cycles);
            long d = plan.Path == "refused" ? -1 : (long)(plan.Psc + 1) * (plan.Arr + 1);
            Console.WriteLine("DACORACLE|" + clk.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "|" + target.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + length + "|" + cycles + "|" + d);
        }
        return 0;
    }
    private static int EmitSelection()
    {
        var inputs = new[] { Tuple.Create(0.0013, 65535), Tuple.Create(0.0000314159, 4096),
            Tuple.Create(0.000273123456789, 4096), Tuple.Create(0.0031415926535, 4096),
            Tuple.Create(97.123456789, 600), Tuple.Create(997.0, 1200) };
        foreach (var item in inputs)
        {
            var result = DacClock.SelectPoints(240000000.0, item.Item1, DacClock.WaveShapeKind.Sine, 16, item.Item2);
            long d = result.Ok ? (long)(result.Plan.Psc + 1) * (result.Plan.Arr + 1) : -1;
            Console.WriteLine("DACSELECT|" + item.Item1.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "|" + item.Item2 + "|" + result.Ok + "|" + result.Points + "|" + d);
        }
        return 0;
    }
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--benchmark") return Benchmark();
        if (args.Length == 1 && args[0] == "--emit-oracle") return EmitOracle();
        if (args.Length == 1 && args[0] == "--emit-selection") return EmitSelection();
        if (args.Length != 0) return 2;
        const double clk = 240000000.0;
        var exact = DacClock.Solve(clk, 1000, 16, 1);
        Check("exact clock still produces an in-range balanced divider", exact.Path == "exact"
            && exact.Fout == 1000 && (exact.Psc + 1) * (exact.Arr + 1) == 15000 && exact.DmaBytes == 32);
        double goal = clk / (16.0 * 1590248465.0);
        var distant = DacClock.Solve(clk, goal, 16, 1);
        Check("nearest factorable divider may lie outside plus/minus two", distant.Path == "approx"
            && (long)(distant.Psc + 1) * (distant.Arr + 1) == 1590248462L
            && Math.Abs(Math.Abs(distant.Fout - goal) - BruteError(clk, goal, 16, 1)) < 1e-15);
        var almost = DacClock.Solve(clk, 1000.0000005, 16, 1);
        Check("a nonzero model frequency error is never labeled exact", almost.Path == "approx"
            && almost.ErrorHz != 0 && almost.Fout != almost.TargetHz);
        bool refused = true;
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.0, -1.0 })
        {
            var a = DacClock.Solve(clk, bad, 16, 1); var b = DacClock.Solve(bad, 1000, 16, 1);
            var c = DacClock.SelectPoints(clk, bad, DacClock.WaveShapeKind.Sine, 16, 16);
            var d = DacClock.SelectPoints(bad, 1000, DacClock.WaveShapeKind.Sine, 16, 16);
            refused &= a.Path == "refused" && b.Path == "refused" && !c.Ok && !d.Ok
                && !string.IsNullOrEmpty(a.Refusal) && !string.IsNullOrEmpty(b.Refusal)
                && !string.IsNullOrEmpty(c.Refusal) && !string.IsNullOrEmpty(d.Refusal);
        }
        Check("nonfinite and nonpositive clock/target refuse in both entry points", refused);
        var tiny = DacClock.SelectPoints(clk, 1e-300, DacClock.WaveShapeKind.Sine, 16, 16);
        Check("selector cannot wrap an unreachable divider into a false plan", !tiny.Ok && tiny.Refusal != null);
        var smallCap = DacClock.SelectPoints(clk, 1000, DacClock.WaveShapeKind.Sine, 1, 15);
        var minBeyond = DacClock.SelectPoints(clk, 20000, DacClock.WaveShapeKind.Square, 1000, 4096);
        var hugeMin = DacClock.SelectPoints(clk, 20000, DacClock.WaveShapeKind.Sine, 65536, 100000);
        Check("selector honors hardware min/max and 16-bit table capacity", !smallCap.Ok && !minBeyond.Ok && !hugeMin.Ok);
        var overspec = DacClock.SelectPoints(1010000.0, 60000.0, DacClock.WaveShapeKind.Sine, 16, 16);
        Check("selector does not publish a plan with an actual DAC rate above spec", !overspec.Ok || !overspec.Plan.RateAboveSpec);
        var normal = DacClock.SelectPoints(clk, 997, DacClock.WaveShapeKind.Sine, 16, 1200);
        var lowWide = DacClock.SelectPoints(clk, 0.0013, DacClock.WaveShapeKind.Sine, 16, 65535);
        Check("selector keeps improving approximate plans instead of hiding sub-picohertz differences",
            normal.Ok && normal.Points == 74 && lowWide.Ok && lowWide.Points == 697
            && (long)(lowWide.Plan.Psc + 1) * (lowWide.Plan.Arr + 1) == 264871427L);
        var rng = new Random(448); int cases = 0, failures = 0; string first = "";
        for (int i = 0; i < 128; i++)
        {
            double ideal = 65536.0 + rng.NextDouble() * (int.MaxValue - 100.0 - 65536.0);
            int length = 16 + rng.Next(485); double target = clk / (length * ideal);
            var plan = DacClock.Solve(clk, target, length, 1); double best = BruteError(clk, target, length, 1);
            double got = plan.Path == "refused" ? double.PositiveInfinity : Math.Abs(plan.Fout - target);
            bool ok = plan.Path != "refused" && Math.Abs(got - best) <= Math.Max(1e-18, target * 1e-15)
                && plan.Psc >= 0 && plan.Psc < 65536 && plan.Arr >= 0 && plan.Arr < 65536;
            if (!ok) { failures++; if (first.Length == 0) first = "i=" + i + " ideal=" + ideal.ToString("R") + " got=" + got.ToString("R") + " best=" + best.ToString("R"); }
            cases++;
        }
        Check("random divider plans match exhaustive register-factor reference", failures == 0, "cases=" + cases + " failed=" + failures + " " + first);
        Console.WriteLine("DAC CLOCK PROBE: " + pass + " passed / " + fail + " failed; numerical model only");
        return fail == 0 ? 0 : 1;
    }
}
