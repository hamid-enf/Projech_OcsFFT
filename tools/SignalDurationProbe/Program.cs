// Synthetic numeric checks against the actual SignalRecipe and SignalFactory.
// No WPF, DAC, device, timing or standards claim.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class SignalDurationProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static SignalRecipe Dc(double fs, double value)
    { return new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs, DcOffset = value }; }
    private static SignalRecipe Sequence(double fs, double duration)
    {
        var recipe = new SignalRecipe { Kind = SignalRecipeKind.Sequence, SampleRateHz = fs };
        recipe.Steps.Add(new SequenceStepRecipe { Recipe = Dc(fs, 1), DurationSec = duration, Repeats = 1 });
        return recipe;
    }
    private static SignalRecipe Burst(double fs, double duration, double period)
    {
        return new SignalRecipe { Kind = SignalRecipeKind.Burst, SampleRateHz = fs,
            BurstDurationSec = duration, BurstPeriodSec = period, BurstCount = 2,
            BurstIdleLevel = -1, Modulator = Dc(fs, 1) };
    }
    private static bool Refused(SignalRecipe r)
    {
        if (r.Validate() == null) return false;
        try { SignalFactory.Create(r); }
        catch (InvalidOperationException) { return true; }
        return false;
    }
    public static int Main()
    {
        Check("sequence rejects NaN duration before factory conversion", Refused(Sequence(1000, double.NaN)));
        Check("sequence rejects infinite duration before factory conversion", Refused(Sequence(1000, double.PositiveInfinity)));
        Check("sequence rejects less than one sample", Refused(Sequence(1000, .0009)));
        Check("sequence rejects finite duration whose product overflows", Refused(Sequence(1000, double.MaxValue)));
        Check("sequence rejects the first unrepresentable Int64 sample count", Refused(Sequence(1, 9223372036854775808.0)));
        SignalRecipe top = Sequence(1, 9223372036854774784.0);
        Check("largest binary64 sample count below Int64 boundary remains buildable", top.Validate() == null && SignalFactory.Create(top) != null);
        Check("zero, NaN and infinite sample rates are rejected across recipe kinds", Refused(Dc(0, 1))
            && Refused(Dc(double.NaN, 1)) && Refused(Dc(double.PositiveInfinity, 1))
            && Refused(Sequence(0, 1)) && Refused(Sequence(double.NaN, 1)) && Refused(Sequence(double.PositiveInfinity, 1)));
        Check("burst rejects NaN length", Refused(Burst(1000, double.NaN, 1)));
        Check("burst rejects NaN period", Refused(Burst(1000, .01, double.NaN)));
        Check("burst rejects infinite or overflow period", Refused(Burst(1000, .01, double.PositiveInfinity))
            && Refused(Burst(1000, .01, double.MaxValue)));
        Check("burst rejects sub-sample length", Refused(Burst(1000, .0009, .01)));
        var seq = Sequence(1000, .0019);
        seq.Steps.Add(new SequenceStepRecipe { Recipe = Dc(1000, 2), DurationSec = .0029, Repeats = 1 });
        double[] q = SignalFactory.Create(seq).Generate(6);
        Check("valid fractional sequence budgets retain previous truncation", q.Length == 6
            && q[0] == 1 && q[1] == 2 && q[2] == 2 && q[3] == 1 && q[4] == 2 && q[5] == 2);
        double[] b = SignalFactory.Create(Burst(1000, .0019, .0039)).Generate(7);
        Check("valid fractional burst and period retain previous truncation", b.Length == 7
            && b[0] == 1 && b[1] == -1 && b[2] == -1 && b[3] == 1 && b[4] == -1 && b[5] == -1 && b[6] == -1);
        double[] equal = SignalFactory.Create(Burst(1000, .002, .002)).Generate(6);
        Check("equal burst length and period remain adjacent with no zero wait", equal.Length == 6
            && equal[0] == 1 && equal[1] == 1 && equal[2] == 1 && equal[3] == 1 && equal[4] == -1);
        MethodInfo conversion = typeof(SignalRecipe).GetMethod("TryDurationSamples", BindingFlags.NonPublic | BindingFlags.Static);
        var random = new Random(441); bool exact = conversion != null, below = conversion != null;
        if (conversion != null) for (int i = 0; i < 5000; i++)
        {
            // Powers of two and quarter-sample fractions make every input
            // exactly representable: the expected integer is independent of
            // the product's truncating cast.
            int rate = 1 << random.Next(0, 14), whole = random.Next(1, 1000000), quarter = random.Next(0, 4);
            double seconds = (whole + quarter / 4.0) / rate;
            object[] args = { seconds, (double)rate, 0L };
            exact &= (bool)conversion.Invoke(null, args) && (long)args[2] == whole;
            args = new object[] { .5 / rate, (double)rate, 0L };
            below &= !(bool)conversion.Invoke(null, args);
        }
        Check("5000 exactly representable duration budgets truncate to independent integer expectations", exact);
        Check("5000 half-sample durations are refused across sample rates", below);
        Console.WriteLine("SIGNAL DURATION: " + pass + " passed / " + fail + " failed (synthetic; no device/WPF)");
        return fail == 0 ? 0 : 1;
    }
}
