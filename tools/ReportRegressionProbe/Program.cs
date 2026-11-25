// Regression probes for confirmed findings in Debugs_v0.1.zip.
// Links the production source files. The scope and limitations of this
// console-only probe are documented in README.md.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static void Check(string name, bool ok)
    {
        Console.WriteLine("[{0}] {1}", ok ? "PASS" : "FAIL", name);
        if (ok) _passed++; else _failed++;
    }

    private static bool Same(double[] a, double[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static double[] Join(double[] a, double[] b)
    {
        var result = new double[a.Length + b.Length];
        Array.Copy(a, 0, result, 0, a.Length);
        Array.Copy(b, 0, result, a.Length, b.Length);
        return result;
    }

    private static string Bits(double[] samples, int samplesPerBit)
    {
        string bits = "";
        for (int i = 0; i < samples.Length; i += samplesPerBit)
            bits += samples[i] == 0 ? "0" : "1";
        return bits;
    }

    private static void Prbs()
    {
        int[] orders = { 23, 25, 30 };
        string[] heads = { "11111111111111111100000000000000",
                           "11111111111111111111110000000000",
                           "10100101110110011111101011010000" };
        for (int i = 0; i < orders.Length; i++)
        {
            int order = orders[i];
            var p = new PrbsGenerator(20000, 5000, order);
            Check("PN" + order + " corrected bit prefix", Bits(p.Generate(128), 4) == heads[i]);
            var split = new PrbsGenerator(10000, 1234, order);
            double[] chunked = Join(split.Generate(157), split.Generate(3843));
            double[] whole = new PrbsGenerator(10000, 1234, order).Generate(4000);
            Check("PN" + order + " fractional-rate chunk continuity", Same(chunked, whole));
            split.Reset();
            Check("PN" + order + " reset replays and counts samples",
                  split.SamplesEmitted == 0 && Same(split.Generate(4000), whole)
                  && split.SamplesEmitted == 4000);
        }
        bool rejected = false;
        try { new PrbsGenerator(20000, 5000, 26); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Check("unsupported PN26 remains rejected", rejected);
    }

    private static void Iq()
    {
        var iq = new IqSignal(48000, 16, 4500, 17, 0.9);
        ISampleSource a = iq.IChannel, b = iq.QChannel;
        double[] originalA = a.Generate(2001);
        double[] originalB = b.Generate(2001);
        a.Generate(375); b.Generate(375);
        Check("I/Q reports emitted counts before reset", a.SamplesEmitted == 2376 && b.SamplesEmitted == 2376);
        a.Reset();
        Check("I/Q reset clears both shared view counters", a.SamplesEmitted == 0 && b.SamplesEmitted == 0);
        Check("I/Q first channel replays after shared reset", Same(a.Generate(2001), originalA));
        Check("I/Q paired channel replays after shared reset", Same(b.Generate(2001), originalB));
        // Reset while a single half is pending must discard the cache and
        // replay both halves, including the first symbol and fractional phase.
        a.Generate(13);
        b.Reset();
        Check("pending reset clears both view counters", a.SamplesEmitted == 0 && b.SamplesEmitted == 0);
        Check("pending reset replays I", Same(a.Generate(2001), originalA));
        Check("pending reset replays Q", Same(b.Generate(2001), originalB));
        var single = new IqSignal(96000, 64, 7200, 0, 1).QChannel;
        double[] first = single.Generate(777);
        single.Generate(123);
        single.Reset();
        Check("standalone Q default-seed reset is deterministic", single.SamplesEmitted == 0 && Same(first, single.Generate(777)));
        bool rejected = false;
        try { new IqSignal(48000, 4, 3000, 1, double.NaN); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Check("I/Q rejects a non-finite peak amplitude", rejected);
    }

    private static FaultInjectionSource Noise(int seed, double sigma)
    {
        return new FaultInjectionSource(new SignalGenerator(1000, new Tone[0], 0, 0, 1),
            sigma, 0, 0, 1, seed);
    }

    private static bool Finite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static void Fault()
    {
        // (634785765 * 1664525 + 1013904223) mod 2^32 = 0.
        // This forces the first Box-Muller radius uniform to exactly zero.
        var edge = Noise(634785765, 1);
        double[] first = edge.Generate(4);
        Check("Box-Muller zero-uniform edge remains finite", Finite(first[0]) && Finite(first[1]));
        edge.Reset();
        Check("zero-uniform seed replays after reset", Same(first, edge.Generate(4)));
        var full = Noise(42, 0.25);
        var chunked = Noise(42, 0.25);
        double[] one = full.Generate(10001);
        double[] parts = Join(chunked.Generate(17), chunked.Generate(9984));
        bool finite = true;
        double sum = 0, squares = 0;
        foreach (double x in one) { finite &= Finite(x); sum += x; squares += x * x; }
        Check("normal-seed noise is finite and chunk invariant", finite && Same(one, parts));
        Check("normal-seed noise has plausible mean and variance", Math.Abs(sum / one.Length) < 0.02
            && squares / one.Length > 0.055 && squares / one.Length < 0.070);
        bool badSigma = false, badDroop = false, badRunt = false;
        try { Noise(1, double.NaN); } catch (ArgumentOutOfRangeException) { badSigma = true; }
        try { new FaultInjectionSource(new SignalGenerator(1000, new Tone[0], 0, 0, 1), 1, double.PositiveInfinity, 0, 1, 1); }
        catch (ArgumentOutOfRangeException) { badDroop = true; }
        try { new FaultInjectionSource(new SignalGenerator(1000, new Tone[0], 0, 0, 1), 1, 0, 0, double.NaN, 1); }
        catch (ArgumentOutOfRangeException) { badRunt = true; }
        Check("fault parameters reject non-finite sigma/droop/runt", badSigma && badDroop && badRunt);
    }

    private static void Arb()
    {
        var history = new ArbEditStack(4);
        double[] current = { 1, 2 };
        history.Push(current, "edit");
        current = new double[] { 5, 6 };
        double[] restored; string label;
        bool okUndo = history.Undo(current, out restored, out label);
        Check("undo restores the pre-edit table and label", okUndo && label == "edit" && Same(restored, new double[] { 1, 2 }));
        current = restored;
        bool okRedo = history.Redo(current, out restored, out label);
        Check("redo restores the actual post-edit table", okRedo && label == "edit" && Same(restored, new double[] { 5, 6 }));
        current = restored;
        Check("undo after redo restores the original table",
            history.Undo(current, out restored, out label) && Same(restored, new double[] { 1, 2 }));

        var isolated = new ArbEditStack(1);
        double[] before = { 7 }, after = { 8 };
        isolated.Push(before, "x"); before[0] = -100;
        isolated.Undo(after, out restored, out label); after[0] = -200;
        Check("undo snapshot is isolated from caller mutation", restored[0] == 7);
        double[] previous = restored;
        isolated.Redo(previous, out restored, out label); previous[0] = -300;
        Check("redo snapshot is isolated from caller mutation", restored[0] == 8);
        isolated.Undo(restored, out previous, out label);
        Check("redo saves an isolated state for the next undo", previous[0] == 7);
        isolated.Push(previous, "new");
        Check("new edit clears redo", !isolated.CanRedo && !isolated.Redo(null, out restored, out label));
        bool nullRejected = false;
        try { isolated.Undo(null, out restored, out label); }
        catch (ArgumentNullException) { nullRejected = true; }
        Check("null current is refused without changing live history", nullRejected && isolated.CanUndo);
        var meta = new ArbEditStack(3);
        double[] authored = { 1, 2 }; meta.Push(authored, "stereo", 48000.125, "original");
        authored[0] = 9;
        double rate; string note;
        bool metaUndo = meta.Undo(new double[] { 5, 6 }, 96000.25, "stereo L",
            out restored, out label, out rate, out note);
        Check("undo restores table, exact rate, and provenance together", metaUndo
            && Same(restored, new double[] { 1, 2 }) && rate == 48000.125 && note == "original" && label == "stereo");
        bool metaRedo = meta.Redo(restored, rate, note, out previous, out label, out rate, out note);
        Check("redo restores the post-edit rate and provenance", metaRedo
            && Same(previous, new double[] { 5, 6 }) && rate == 96000.25 && note == "stereo L");
        bool metaAgain = meta.Undo(previous, rate, note, out restored, out label, out rate, out note);
        Check("metadata survives repeated undo/redo", metaAgain && rate == 48000.125 && note == "original");
        isolated.Clear();
        Check("clear empties both directions", !isolated.CanUndo && !isolated.CanRedo
            && !isolated.Undo(null, out restored, out label));

        // Independent model: a bounded timeline + cursor, rather than two
        // stacks. Exercises capacity, history forks and round trips.
        const int cap = 7;
        var tested = new ArbEditStack(cap);
        var timeline = new List<double[]> { new double[] { 0, 100 } };
        int cursor = 0;
        current = (double[])timeline[0].Clone();
        var random = new Random(20261101);
        bool correct = true;
        for (int step = 1; step <= 10000 && correct; step++)
        {
            int op = random.Next(100);
            if (op < 54)
            {
                tested.Push(current, "edit " + step);
                if (cursor + 1 < timeline.Count) timeline.RemoveRange(cursor + 1, timeline.Count - cursor - 1);
                current = new double[] { step, -step };
                timeline.Add((double[])current.Clone()); cursor++;
                if (timeline.Count > cap + 1) { timeline.RemoveAt(0); cursor--; }
            }
            else if (op < 77)
            {
                bool actual = tested.Undo(current, out restored, out label);
                bool expected = cursor > 0;
                if (expected) { cursor--; current = restored; }
                correct = actual == expected && (!expected || Same(current, timeline[cursor]));
            }
            else
            {
                bool actual = tested.Redo(current, out restored, out label);
                bool expected = cursor + 1 < timeline.Count;
                if (expected) { cursor++; current = restored; }
                correct = actual == expected && (!expected || Same(current, timeline[cursor]));
            }
            correct &= tested.CanUndo == (cursor > 0) && tested.CanRedo == (cursor + 1 < timeline.Count);
        }
        Check("10,000 edits/undo/redo match independent bounded timeline", correct);
    }

    // A test input, not a replacement for the production sequence engine.
    private sealed class Ramp : ISampleSource
    {
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get; private set; }
        public double[] Generate(int count)
        {
            var result = new double[count];
            for (int i = 0; i < count; i++) result[i] = 1 + ((SamplesEmitted + i) % 3);
            SamplesEmitted += count;
            return result;
        }
        public void Reset() { SamplesEmitted = 0; }
    }

    private static void Sequence()
    {
        try
        {
            var eq = SequenceSource.Burst(new Ramp(), 2, 2, 3, -1);
            double[] want = { 1, 2, 1, 2, 1, 2, -1, -1, -1 };
            Check("equal burst/period produces the requested adjacent bursts", Same(eq.Generate(9), want));
            eq.Reset();
            Check("equal burst/period is chunk invariant and resettable", Same(Join(eq.Generate(3), eq.Generate(6)), want));
        }
        catch (Exception ex)
        {
            Check("equal burst/period produces adjacent bursts (" + ex.GetType().Name + ")", false);
            Check("equal burst/period is chunk invariant and resettable", false);
        }
        var gaps = SequenceSource.Burst(new Ramp(), 2, 3, 3, -1);
        double[] gapWant = { 1, 2, -1, 1, 2, -1, 1, 2, -1, -1, -1 };
        Check("positive burst gaps retain existing semantics", Same(gaps.Generate(gapWant.Length), gapWant));
        bool shortPeriod = false;
        try { SequenceSource.Burst(new Ramp(), 3, 2, 1, 0); }
        catch (ArgumentOutOfRangeException) { shortPeriod = true; }
        Check("burst shorter period remains rejected", shortPeriod);
        var trigger = new SequenceSource(1000, new List<SequenceStep> {
            SequenceStep.Waveform(new Ramp(), 3, 1), SequenceStep.Wait(2, -1)
        }, SequenceAdvanceMode.Trigger);
        Check("trigger hold returns requested held values", Same(trigger.Generate(5), new double[] { 1, 2, 3, 3, 3 }));
        Check("trigger hold counts both played and held samples", trigger.SamplesEmitted == 5);
        Check("continued trigger hold counts more samples", Same(trigger.Generate(2), new double[] { 3, 3 }) && trigger.SamplesEmitted == 7);
        trigger.SoftwareTrigger();
        Check("trigger release plays next step and counts it", Same(trigger.Generate(2), new double[] { -1, -1 }) && trigger.SamplesEmitted == 9);
        trigger.Reset();
        Check("trigger sequence reset clears count", trigger.SamplesEmitted == 0);
    }

    private static void Format()
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        Check("one-decimal duty shows digits, not the literal 1", 12.34.ToString("0.0", ci) == "12.3"
            && 98.76.ToString("0.0", ci) == "98.8" && 0.0.ToString("0.0", ci) == "0.0");
        Check("former numeric format is not equivalent", 12.34.ToString("0.1", ci) != "12.3");
    }

    private static bool RejectNonFinite(string expression, int sample)
    {
        try { ExpressionEvaluator.Sample(expression, 10, 5); return false; }
        catch (ArgumentException ex) { return ex.Message.Contains("sample " + sample); }
    }

    private static void Expression()
    {
        Check("expression sampling rejects non-finite first sample", RejectNonFinite("1/t", 0));
        Check("expression sampling reports a later failing index", RejectNonFinite("1/(n-3)", 3));
        Check("expression sampling rejects NaN and overflow", RejectNonFinite("sqrt(-1)", 0)
            && RejectNonFinite("exp(n*1000)", 1));
        Check("finite expressions remain unchanged", Same(ExpressionEvaluator.Sample("n/fs", 10, 4),
            new double[] { 0, 0.1, 0.2, 0.3 }));
        Check("scalar evaluation retains IEEE semantics", double.IsPositiveInfinity(ExpressionEvaluator.Evaluate("1/0", 0, 0, 10)));
        double[] legacy = ExpressionEvaluator.SampleChannels("1/(n-2)", new string[0], new double[0][], 10, 4);
        Check("channel legacy hold-last mode remains unchanged", Same(legacy, new double[] { -0.5, -1, -1, 1 }));
        bool strict = false, correctParameter = false;
        try { ExpressionEvaluator.SampleChannels("1/(n-2)", new string[0], new double[0][], 10, 4, true); }
        catch (ArgumentException ex) { strict = ex.Message.Contains("sample 2"); }
        try { ExpressionEvaluator.SampleChannels("1", new string[0], new double[0][], double.NaN, 1); }
        catch (ArgumentOutOfRangeException ex) { correctParameter = ex.ParamName == "sampleRateHz"; }
        Check("channel strict mode rejects the failing sample", strict);
        Check("channel invalid rate names the correct parameter", correctParameter);
    }

    private static bool ParseTableOk(string text, params double[] expected)
    {
        double[] values; string error;
        return SignalTableParser.TryParse(text, out values, out error) && error == null && Same(values, expected);
    }
    private static bool ParseTableBad(string text, int item, string token)
    {
        double[] values; string error;
        return !SignalTableParser.TryParse(text, out values, out error) && values != null && values.Length == 0
            && error != null && error.Contains("item " + item) && error.Contains(token);
    }
    private static void Tables()
    {
        var prior = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            var commaCulture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
            commaCulture.NumberFormat.NumberDecimalSeparator = ",";
            System.Threading.Thread.CurrentThread.CurrentCulture = commaCulture;
            Check("numeric lists use invariant decimals under a comma-decimal culture",
                System.Threading.Thread.CurrentThread.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," && ParseTableOk("1.25, -2.5; .125\n1e3\t+4", 1.25, -2.5, .125, 1000, 4));
            Check("comma is explicitly a separator rather than a guessed decimal", ParseTableOk("1,25", 1, 25));
            Check("whitespace, repeated separators, empty and null have deterministic meaning",
                ParseTableOk(" ,;\t\n -3 ; 2 \u2003 4 ,,", -3, 2, 4)
                && ParseTableOk("") && ParseTableOk(null));
            Check("invalid middle token refuses the entire list instead of dropping it", ParseTableBad("1, 2x, 3", 2, "2x"));
            Check("invalid trailing token refuses the entire list", ParseTableBad("-4 2 blah", 3, "blah"));
            Check("NaN and infinities are not accepted as table samples",
                ParseTableBad("NaN 1", 1, "NaN") && ParseTableBad("1 Infinity", 2, "Infinity")
                && ParseTableBad("1 -Infinity 2", 2, "-Infinity"));
            Check("overflow exponent is refused with its token position", ParseTableBad("1 1e999", 2, "1e999"));
            Check("hex, embedded signs and decimal-point mistakes are refused",
                ParseTableBad("0x10", 1, "0x10") && ParseTableBad("1+2", 1, "1+2")
                && ParseTableBad("1..2", 1, "1..2"));
            Check("a long bad token is bounded in the diagnostic", ParseTableBad(new string('x', 1000), 1, new string('x', 40)));
            string[] valid = { "1e-9", "-3.5E+2", "+1", ".5", "2." };
            Check("signed scientific notation and fractional forms stay supported",
                ParseTableOk(string.Join(";", valid), 1e-9, -350, 1, .5, 2));
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = prior; }
    }

    private static int Main(string[] args)
    {
        if (args.Length == 0) { Prbs(); Iq(); Fault(); Arb(); Sequence(); Format(); Expression(); Tables(); }
        else if (args[0] == "prbs") Prbs();
        else if (args[0] == "iq") Iq();
        else if (args[0] == "fault") Fault();
        else if (args[0] == "arb") Arb();
        else if (args[0] == "sequence") Sequence();
        else if (args[0] == "format") Format();
        else if (args[0] == "expression") Expression();
        else if (args[0] == "tables") Tables();
        else
        {
            Console.Error.WriteLine("Unknown probe group: " + args[0]);
            return 2;
        }
        Console.WriteLine("Report regression probe: {0} passed, {1} failed", _passed, _failed);
        return _failed == 0 ? 0 : 1;
    }
}
