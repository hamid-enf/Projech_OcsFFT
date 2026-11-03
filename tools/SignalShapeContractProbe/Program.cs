// Independent discrete shape/grid checks on the real generators. The DFT is
// a synthetic discrete-time example, not a measurement of a physical DAC.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class SignalShapeContractProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-12; }
    private static double BinMagnitude(double[] x, int bin)
    {
        double re = 0, im = 0;
        for (int i = 0; i < x.Length; i++)
        { double p = 2 * Math.PI * bin * i / x.Length; re += x[i]*Math.Cos(p); im -= x[i]*Math.Sin(p); }
        return 2 * Math.Sqrt(re*re + im*im) / x.Length;
    }
    public static int Main()
    {
        double[] triangle = new SignalGenerator(16, new[] { new Tone(1, 1, 0, WaveShape.Triangle, .5) }, 0, 0, 1).Generate(16);
        double[] table = DacClock.GenerateShape(DacClock.WaveShapeKind.Triangle, 16, 1, 0);
        Check("tone triangle begins low and climbs", Near(triangle[0], -1) && Near(triangle[4], 0)
            && Near(triangle[8], 1) && Near(triangle[12], 0));
        Check("legacy DAC helper triangle begins high and descends", Near(table[0], 1) && Near(table[4], 0)
            && Near(table[8], -1) && Near(table[12], 0));
        bool opposite = true; for (int i = 0; i < 16; i++) opposite &= Near(triangle[i], -table[i]);
        Check("two triangle APIs differ by half a cycle", opposite);
        var square = new SignalGenerator(64, new[] { new Tone(4, 1, 1, WaveShape.Square, .25) }, 0, 0, 1).Generate(16);
        double mean = 0; foreach (double v in square) mean += v / square.Length;
        Check("25 percent square duty retains its DC component", Near(mean, -.5), "sampled period mean=" + mean);
        var high = new SignalGenerator(64, new[] { new Tone(20, 1, 1, WaveShape.Square, .25) }, 0, 0, 1).Generate(64);
        double folded = BinMagnitude(high, 4);
        Check("point-sampled square has a folded 4 Hz component", folded > .2 && folded < .5,
            "20 Hz fundamental, 64 Hz sample rate; DFT bin 4 amplitude=" + folded.ToString("0.000"));
        var sine = new SignalGenerator(64, new[] { new Tone(20, 1, 0, WaveShape.Sine, .5) }, 0, 0, 1).Generate(64);
        Check("bin-centred sine has no corresponding 4 Hz component", BinMagnitude(sine, 4) < 1e-12);
        Console.WriteLine("SIGNAL SHAPE: " + pass + " passed / " + fail + " failed (synthetic; no WPF/board)");
        return fail == 0 ? 0 : 1;
    }
}
