// The actual Measurement Suite UpdateRainflow method is extracted below.
// UI is a stand-in; Core RainflowAnalysis is the product implementation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Signals;
internal sealed class FakeText { public string Text = ""; }
internal static class EngineeringFormat
{
    public static string Format(double x, string unit) { return x.ToString("0.###", CultureInfo.InvariantCulture) + " " + unit; }
}
internal sealed class MeasurementRainflowHarness
{
    private const int MaxRainflowSamples = 262144;
    private const int MaxRainflowScanSamples = 4194304;
    private double[] _samples, _rainflowRef;
    private int _rainflowStart, _rainflowEnd;
    internal DspConditionMode Mode = DspConditionMode.Raw;
    internal readonly FakeText RainflowText = new FakeText();
    private DspConditionMode SelectedDspMode() { return Mode; }
    // INSERT_METHOD
    internal string Run(double[] samples, int start, int end)
    { _samples = samples; UpdateRainflow(start, end); return RainflowText.Text; }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static string Number(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static int Oracle()
    {
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            string[] sections = line.Split('|'); string[] values = sections[3].Split(','); var wave = new double[values.Length];
            for (int i = 0; i < wave.Length; i++) wave[i] = double.Parse(values[i], CultureInfo.InvariantCulture);
            try
            {
                RainflowReport r = RainflowAnalysis.AnalyzeBounded(wave, int.Parse(sections[0], CultureInfo.InvariantCulture),
                    int.Parse(sections[1], CultureInfo.InvariantCulture), int.Parse(sections[2], CultureInfo.InvariantCulture));
                var cycles = new List<string>();
                foreach (RainflowCycle c in r.Cycles) cycles.Add(Number(c.Range) + "," + Number(c.Mean) + "," + Number(c.Count));
                Console.WriteLine(r.ReversalCount + "|" + r.FullCycles + "|" + r.HalfCycles + "|" + Number(r.MaxRange) + "|" + string.Join(";", cycles.ToArray()));
            }
            catch (ArgumentException) { Console.WriteLine("REFUSED"); }
        }
        return 0;
    }
    private static int Benchmark()
    {
        var sparse = new double[4194304]; sparse[12345] = 1;
        var dense = new double[262144]; for (int i = 0; i < dense.Length; i++) dense[i] = i % 2;
        foreach (double[] wave in new[] { sparse, dense })
        {
            var watch = Stopwatch.StartNew(); var r = RainflowAnalysis.AnalyzeBounded(wave, 0, wave.Length, 262144); watch.Stop();
            Console.WriteLine("synthetic scan samples=" + wave.Length + " reversals=" + r.ReversalCount + " ms=" + watch.ElapsedMilliseconds);
        }
        return 0;
    }
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--oracle") return Oracle();
        if (args.Length > 0 && args[0] == "--benchmark") return Benchmark();
        var h = new MeasurementRainflowHarness();
        string minimal = h.Run(new[] { 0.0, 2.0, 0.0 }, 0, 2);
        Check("inclusive three-point gate is analyzed", minimal.Contains("max range: 2 V"), minimal.Replace('\r',' ').Replace('\n',' '));
        string gated = h.Run(new[] { 9.0, 0, 2, 0, 9 }, 1, 3);
        Check("gate boundaries exclude values outside the requested interval", gated.Contains("max range: 2 V"));
        var shortWave = new double[262144]; shortWave[1] = 1;
        string exactCap = h.Run(shortWave, 0, shortWave.Length - 1);
        Check("the existing limit retains an off-grid peak", exactCap.Contains("max range: 1 V"));
        var spike = new double[262145]; spike[1] = 1;
        string full = h.Run(spike, 0, spike.Length - 1);
        Check("above the old cap an off-grid peak is analyzed, never stride-dropped", full.Contains("max range: 1 V"), full.Replace('\r',' ').Replace('\n',' '));
        var bad = new double[262145]; bad[1] = double.NaN;
        string nonfinite = h.Run(bad, 0, bad.Length - 1);
        Check("a nonfinite value between old stride positions is refused", nonfinite.StartsWith("Refused", StringComparison.Ordinal));
        var noisy = new double[262147]; for (int i = 0; i < noisy.Length; i++) noisy[i] = i % 2;
        string tooMany = h.Run(noisy, 0, noisy.Length - 1);
        Check("too many reversals are refused instead of decimated", tooMany.StartsWith("Refused", StringComparison.Ordinal)
            && tooMany.Contains("reversal"), tooMany.Replace('\r',' ').Replace('\n',' '));
        var huge = new double[4194305];
        string tooLong = h.Run(huge, 0, huge.Length - 1);
        Check("a gate beyond the scan budget is explicitly refused", tooLong.StartsWith("Refused", StringComparison.Ordinal)
            && tooLong.Contains("scan"), tooLong.Replace('\r',' ').Replace('\n',' '));
        h.Mode = DspConditionMode.AcCoupled;
        string conditioned = h.Run(new[] { 0.0, 1.0, 0.0, 1.0 }, 0, 3);
        Check("result identifies its conditioned input domain", conditioned.Contains("conditioned") && conditioned.Contains("AcCoupled"));
        bool invalid = false;
        try { string text = h.Run(new[] { 0.0, 1.0, 0.0, 1.0 }, -1, 3); invalid = text.StartsWith("Refused", StringComparison.Ordinal); }
        catch (ArgumentException) { } catch (IndexOutOfRangeException) { }
        Check("invalid gate indices refuse without indexing outside the capture", invalid);
        var tiny = new[] { 0.0, 1e-200, 0.0 };
        var oldTiny = RainflowAnalysis.Analyze(tiny); var boundedTiny = RainflowAnalysis.AnalyzeBounded(tiny, 0, tiny.Length, 3);
        Check("tiny finite extrema survive underflow in both Core entry points", oldTiny.ReversalCount == 3 && boundedTiny.ReversalCount == 3
            && oldTiny.MaxRange == 1e-200 && boundedTiny.MaxRange == 1e-200);
        var large = new[] { 1e308, 1.1e308, 1e308 };
        var largeA = RainflowAnalysis.Analyze(large); var largeB = RainflowAnalysis.AnalyzeBounded(large, 0, 3, 3);
        bool finiteMean = largeA.Cycles.Count == 2 && largeB.Cycles.Count == 2;
        foreach (RainflowCycle cycle in largeA.Cycles) finiteMean &= !double.IsInfinity(cycle.Mean) && cycle.Mean > 1e308 && cycle.Mean < 1.1e308;
        foreach (RainflowCycle cycle in largeB.Cycles) finiteMean &= !double.IsInfinity(cycle.Mean) && cycle.Mean > 1e308 && cycle.Mean < 1.1e308;
        Check("representable large means do not overflow their intermediate sum", finiteMean);
        bool refuseA = false, refuseB = false; var unrepresentable = new[] { double.MaxValue, -double.MaxValue, double.MaxValue };
        try { RainflowAnalysis.Analyze(unrepresentable); } catch (ArgumentException) { refuseA = true; }
        try { RainflowAnalysis.AnalyzeBounded(unrepresentable, 0, 3, 3); } catch (ArgumentException) { refuseB = true; }
        Check("unrepresentable cycle ranges are refused, not reported as Infinity", refuseA && refuseB);
        Console.WriteLine("RAINFLOW INTEGRITY: " + pass + " passed / " + fail + " failed; actual method with fake UI, no board/WPF");
        return fail == 0 ? 0 : 1;
    }
}
