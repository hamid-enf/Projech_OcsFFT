// Independent rational-time oracle against real Core generators and factory.
// Synthetic numeric tests only: not WPF, hardware or continuous analog output.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class SignalSweepProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static bool Near(double a, double b) { return !double.IsNaN(a) && Math.Abs(a - b) < 2e-10; }
    private static bool LinearOracle(int numerator, int denominator, bool bidir, SweepMode mode)
    {
        const double fs = 64, start = 2, end = 13;
        double period = (double)numerator / denominator / fs;
        var sweep = new SweepGenerator(fs, start, end, period, 1, 0.25, mode, 2, bidir);
        double[] actual = sweep.Generate(257); double phase = 0; double twoPi = 2 * Math.PI;
        for (int n = 0; n < actual.Length; n++)
        {
            int rem = (n * denominator) % numerator;
            double r = (double)rem / numerator;
            double frac = bidir ? (r <= .5 ? 2*r : 2*(1-r)) : r;
            double f = mode == SweepMode.Linear ? start + (end - start) * frac : start * Math.Pow(end/start, frac);
            phase = (phase + twoPi * f / fs) % twoPi;
            double expected = .25 + (1 + frac) * Math.Sin(phase);
            if (!Near(actual[n], expected)) return false;
        }
        return true;
    }
    private static bool LegacyIntegralExact(SweepMode mode, bool bidir)
    {
        const double fs = 64, periodSamples = 20, start = 2, end = 13, twoPi = 2 * Math.PI;
        var sweep = new SweepGenerator(fs, start, end, periodSamples/fs, 1, .25, mode, 2, bidir);
        var actual = sweep.Generate(10000); long position = 0; double phase = 0;
        foreach (double sample in actual)
        {
            double raw = position / periodSamples;
            double frac = bidir ? (raw <= .5 ? 2*raw : 2*(1-raw)) : raw;
            double f = mode == SweepMode.Linear ? start + (end-start)*frac : start*Math.Pow(end/start, frac);
            phase += twoPi*f/fs;
            if (phase >= twoPi) phase -= twoPi * Math.Floor(phase/twoPi);
            if (phase < 0) phase += twoPi;
            double expected = .25 + (1+frac)*Math.Sin(phase);
            if (BitConverter.DoubleToInt64Bits(sample) != BitConverter.DoubleToInt64Bits(expected)) return false;
            position++; if (position >= periodSamples) position = 0;
        }
        return true;
    }
    private static bool ListOracle(int numerator, int denominator)
    {
        const double fs = 64; double[] f = { 2, 7, 13 }, amplitudes = { .5, 1, 2 };
        var sweep = new ListSweepGenerator(fs, f, amplitudes, (double)numerator / denominator / fs, 1, .25);
        double[] actual = sweep.Generate(257); double phase = 0, twoPi = 2 * Math.PI;
        int loop = numerator * f.Length;
        for (int n = 0; n < actual.Length; n++)
        {
            int point = ((n * denominator) % loop) / numerator;
            phase = (phase + twoPi * f[point] / fs) % twoPi;
            if (!Near(actual[n], .25 + amplitudes[point] * Math.Sin(phase))) return false;
        }
        return true;
    }
    private static ISampleSource ZeroSweep(bool list)
    {
        try
        {
            if (list) return (ISampleSource)Activator.CreateInstance(typeof(ListSweepGenerator),
                new object[] { 64.0, new double[] { 2, 7 }, null, 2.5/64, 1.0, 0.0, true });
            return (ISampleSource)Activator.CreateInstance(typeof(SweepGenerator),
                new object[] { 64.0, 2.0, 13.0, 2.5/64, 1.0, 0.0, SweepMode.Linear, double.NaN, false, true });
        }
        catch (MissingMethodException) { return null; }
    }
    private static SignalRecipe Recipe(SweepMode mode)
    {
        return new SignalRecipe { Kind = SignalRecipeKind.Sweep, SampleRateHz = 64, SweepStartHz = 2,
            SweepEndHz = 13, SweepPeriodSec = 2.5 / 64, SweepMode = mode, SweepDwellSec = 2.5 / 64,
            SweepListHz = new double[] { 2, 7 }, SweepStepCount = 2, SweepAmplitudeStart = 1, SweepAmplitudeEnd = 1 };
    }
    private static bool ZeroOracle(bool list)
    {
        ISampleSource source = ZeroSweep(list); if (source == null) return false;
        double[] actual = source.Generate(257); double phase = 0, twoPi = 2 * Math.PI;
        for (int n = 0; n < actual.Length; n++)
        {
            if (!Near(actual[n], Math.Sin(phase))) return false;
            int rem = (n * 2) % (list ? 10 : 5);
            double f = list ? (rem < 5 ? 2 : 7) : 2 + (13 - 2) * ((double)rem / 5);
            phase = (phase + twoPi * f / 64) % twoPi;
        }
        return true;
    }
    private static bool Refused(Action action)
    { try { action(); return false; } catch (ArgumentOutOfRangeException) { return true; } }
    private static bool ChunkAndReset(ISampleSource a, ISampleSource b)
    {
        if (a == null || b == null) return false;
        double[] whole = a.Generate(257); var split = new List<double>();
        foreach (int n in new[] { 0, 1, 8, 3, 100, 145 }) split.AddRange(b.Generate(n));
        if (split.Count != whole.Length) return false;
        for (int i = 0; i < whole.Length; i++) if (whole[i] != split[i]) return false;
        b.Reset(); double[] replay = b.Generate(whole.Length);
        if (b.SamplesEmitted != whole.Length) return false;
        for (int i = 0; i < whole.Length; i++) if (whole[i] != replay[i]) return false;
        return true;
    }
    public static int Main()
    {
        Check("fractional linear sweep carries remainder across loop", LinearOracle(5, 2, false, SweepMode.Linear));
        Check("fractional exponential bidirectional sweep carries remainder", LinearOracle(11, 4, true, SweepMode.Exponential));
        Check("fractional list dwell carries remainder across full list", ListOracle(5, 2));
        bool many = true; int cases = 0;
        foreach (int denominator in new[] { 2, 4, 8, 16 })
            for (int numerator = denominator + 1; numerator <= denominator + 33; numerator += 2)
            {
                many &= LinearOracle(numerator, denominator, false, SweepMode.Linear);
                many &= LinearOracle(numerator, denominator, true, SweepMode.Exponential);
                many &= ListOracle(numerator, denominator); cases += 3;
            }
        Check("rational oracle across linear, exponential, bidirectional and list", many, "cases=" + cases);
        var legacy = new SweepGenerator(64, 2, 13, 4.0/64, 1, 0, SweepMode.Linear);
        var oldList = new ListSweepGenerator(64, new[] { 2.0, 7.0 }, 4.0/64, 1, 0);
        Check("legacy constructors retain the advance-first phase", Near(legacy.Generate(1)[0], Math.Sin(2*Math.PI*2/64))
            && Near(oldList.Generate(1)[0], Math.Sin(2*Math.PI*2/64)));
        Check("integer-period legacy waveform stays bit-identical for 40k points", LegacyIntegralExact(SweepMode.Linear, false)
            && LegacyIntegralExact(SweepMode.Linear, true) && LegacyIntegralExact(SweepMode.Exponential, false)
            && LegacyIntegralExact(SweepMode.Exponential, true));
        Check("sub-sample cycles use modulo without asserting analog fidelity", LinearOracle(5, 8, false, SweepMode.Linear)
            && ListOracle(5, 8));
        var extreme = new SweepGenerator(1e308, 1e-307, 1e307, 4e-308, 1, 0, SweepMode.Exponential);
        var extremeDown = new SweepGenerator(1e308, 1e307, 1e-307, 4e-308, 1, 0, SweepMode.Exponential);
        bool finite = true; foreach (double v in extreme.Generate(12)) finite &= !double.IsNaN(v) && !double.IsInfinity(v);
        foreach (double v in extremeDown.Generate(12)) finite &= !double.IsNaN(v) && !double.IsInfinity(v);
        Check("finite exponential endpoints do not overflow their frequency ratio", finite);
        ISampleSource zero = ZeroSweep(false), zeroList = ZeroSweep(true);
        Check("explicit phase-zero sweep and list start at DC", zero != null && zeroList != null
            && zero.Generate(1)[0] == 0 && zeroList.Generate(1)[0] == 0);
        Check("phase-zero sweep and list follow the independent carrier recurrence", ZeroOracle(false) && ZeroOracle(true));
        Check("fractional sweep is chunk-continuous and resettable in legacy and zero modes", ChunkAndReset(
            new SweepGenerator(64, 2, 13, 2.5/64, 1, 0, SweepMode.Linear),
            new SweepGenerator(64, 2, 13, 2.5/64, 1, 0, SweepMode.Linear))
            && ChunkAndReset(ZeroSweep(false), ZeroSweep(false)) && ChunkAndReset(ZeroSweep(true), ZeroSweep(true)));
        FieldInfo field = typeof(SignalRecipe).GetField("SweepZeroPhase");
        bool recipeRoundTrip = field != null, legacyFallback = field != null, factory = field != null;
        if (field != null)
        {
            foreach (SweepMode mode in new[] { SweepMode.Linear, SweepMode.Exponential, SweepMode.List, SweepMode.Step })
            {
                SignalRecipe r = Recipe(mode); field.SetValue(r, true);
                Dictionary<string, object> d = r.ToDict();
                recipeRoundTrip &= d.ContainsKey("sweep_zero_phase") && (bool)field.GetValue(SignalRecipe.FromDict(d));
                try { factory &= SignalFactory.Create(r).Generate(1)[0] == 0; } catch (Exception) { factory = false; }
                d.Remove("sweep_zero_phase");
                legacyFallback &= !(bool)field.GetValue(SignalRecipe.FromDict(d));
            }
        }
        Check("default recipe omits the new opt-in serialization key", !Recipe(SweepMode.Linear).ToDict().ContainsKey("sweep_zero_phase"));
        Check("sweep phase option survives recipe round-trip", recipeRoundTrip);
        Check("old recipes without phase key retain legacy origin", legacyFallback);
        Check("factory passes phase option to linear exponential list and step", factory);
        Check("sweep constructors refuse nonfinite periods and underflowed grids", Refused(delegate { new SweepGenerator(64, 2, 13, double.NaN, 1, 0, SweepMode.Linear); })
            && Refused(delegate { new SweepGenerator(64, 2, 13, double.PositiveInfinity, 1, 0, SweepMode.Linear); })
            && Refused(delegate { new SweepGenerator(1e-300, 1e-301, 2e-301, 1e-300, 1, 0, SweepMode.Linear); }));
        Check("list constructor rejects nonfinite dwell and frequency", Refused(delegate { new ListSweepGenerator(64, new[] { 2.0 }, double.NaN, 1, 0); })
            && Refused(delegate { new ListSweepGenerator(64, new[] { double.NaN }, .1, 1, 0); })
            && Refused(delegate { new ListSweepGenerator(64, new[] { 2.0 }, double.PositiveInfinity, 1, 0); }));
        SignalRecipe invalid = Recipe(SweepMode.Linear); invalid.SweepPeriodSec = double.NaN;
        SignalRecipe invalidList = Recipe(SweepMode.List); invalidList.SweepDwellSec = double.PositiveInfinity;
        SignalRecipe invalidFrequency = Recipe(SweepMode.List); invalidFrequency.SweepListHz = new[] { double.NaN };
        Check("recipe rejects nonfinite sweep timing and list frequency", invalid.Validate() != null
            && invalidList.Validate() != null && invalidFrequency.Validate() != null);
        SignalRecipe tooLarge = Recipe(SweepMode.Linear); tooLarge.SweepPeriodSec = 9007199254740994.0 / 64;
        SignalRecipe tooLargeList = Recipe(SweepMode.List); tooLargeList.SweepDwellSec = 9007199254740994.0 / 64;
        Check("unrepresentable double sample grids are refused before generation", tooLarge.Validate() != null
            && tooLargeList.Validate() != null
            && Refused(delegate { new SweepGenerator(64, 2, 13, 9007199254740994.0/64, 1, 0, SweepMode.Linear); })
            && Refused(delegate { new ListSweepGenerator(64, new[] { 2.0, 7.0 }, 9007199254740994.0/64, 1, 0); }));
        Console.WriteLine("SIGNAL SWEEP: " + pass + " passed / " + fail + " failed (synthetic; no WPF/board)");
        return fail == 0 ? 0 : 1;
    }
}
