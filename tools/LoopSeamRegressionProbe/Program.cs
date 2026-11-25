// Executes the real LoopSeam engine on known periodic and aperiodic vectors.
using System;
using Enf.OcsFFT.Core.Signals;

internal static class LoopSeamRegressionProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail);
        if (ok) passed++; else failed++;
    }
    private static double[] Pulse(int n, int period, int high, int phase)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++) a[i] = ((i + phase) % period) < high ? 1.0 : -1.0;
        return a;
    }
    private static bool Prefix(double[] source, double[] output)
    {
        if (output == null) return false;
        for (int i = 0; i < output.Length; i++)
            if (BitConverter.DoubleToInt64Bits(source[i]) != BitConverter.DoubleToInt64Bits(output[i])) return false;
        return true;
    }
    private static void PulseCase(int n, int high, int phase, int min, int max, int expected, int cycles)
    {
        var a = Pulse(n, 128, high, phase);
        LoopSeam.FirstReturnReport r;
        var output = LoopSeam.CutToFirstReturn(a, min, max, out r);
        Check("pulse p128 high=" + high + " phase=" + phase + " n=" + n + " min=" + min,
              output != null && r.Path == "exact" && output.Length == expected && r.Cycles == cycles && Prefix(a, output),
              "path=" + r.Path + " n=" + (output == null ? -1 : output.Length) + " K=" + r.Cycles + " P=" + r.Period.ToString("F3"));
    }
    private static void Refusal(string name, double[] a, int min, int max)
    {
        LoopSeam.FirstReturnReport r;
        var output = LoopSeam.CutToFirstReturn(a, min, max, out r);
        Check(name, output == null && r.Path == "refused", "path=" + r.Path + " n=" + (output == null ? -1 : output.Length) + " K=" + r.Cycles);
    }
    public static int Main()
    {
        foreach (int high in new[] { 16, 64, 112, 127 })
            foreach (int phase in new[] { 0, 8, 47, 80 })
                PulseCase(1024, high, phase, 16, 512, 128, 1);
        PulseCase(1024, 64, 0, 256, 512, 256, 2);
        PulseCase(1024, 127, 0, 256, 512, 256, 2);
        PulseCase(10000, 64, 8, 16, 512, 128, 1);
        PulseCase(10000, 112, 0, 256, 512, 256, 2);
        var single = new double[1024]; for (int i = 0; i < 700; i++) single[i] = 1;
        Refusal("single long plateau must not invent a loop", single, 16, 512);
        Refusal("constant has no identifiable period", new double[1024], 16, 512);
        var sin = new double[1000]; for (int i = 0; i < sin.Length; i++) sin[i] = Math.Sin(2 * Math.PI * i / 800);
        LoopSeam.FirstReturnReport rs; var sc = LoopSeam.CutToFirstReturn(sin, 256, 1000, out rs);
        Check("1.25-cycle sine retains exact return", sc != null && sc.Length == 800 && rs.Cycles == 1 && Prefix(sin, sc), "path=" + rs.Path + " K=" + rs.Cycles);
        var four = Pulse(1024, 128, 64, 0); LoopSeam.FirstReturnReport rr;
        var realCut = LoopSeam.CutToFirstReturn(four, 16, 512, out rr);
        var clock = DacClock.Solve(240000000, 1000, rr.CutLength, rr.Cycles);
        Check("clock input uses the measured whole-cycle count", realCut != null && rr.Cycles == 1 && clock.Path != "refused"
              && Math.Abs(clock.Fs / 128.0 - 1000.0) < 1.0, "clock=" + clock.Path + " Fs=" + clock.Fs);
        Console.WriteLine("LOOP SEAM REGRESSION: " + passed + " passed / " + failed + " failed (synthetic, no DAC)");
        return failed == 0 ? 0 : 1;
    }
}
