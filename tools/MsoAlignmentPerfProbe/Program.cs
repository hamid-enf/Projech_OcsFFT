using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Signals;
using MsoAlignmentLegacy;

// Synthetic compatibility and ownership checks. This is not a WPF/board test.
internal static class Program
{
    private delegate MixedCapture Aligner(double[][] a, double af, uint[] d, double df,
        int lanes, int limit, out string note);
    private sealed class Outcome
    {
        internal MixedCapture Capture;
        internal string Note;
        internal Exception Error;
    }
    private static long analogCompared, wordsCompared;
    private static int currentGroup, groupCases;
    private static string currentCase;

    private static Outcome Run(Aligner f, double[][] a, double af, uint[] d, double df, int lanes, int limit)
    {
        var o = new Outcome();
        try { o.Capture = f(a, af, d, df, lanes, limit, out o.Note); }
        catch (Exception ex) { o.Error = ex; }
        return o;
    }
    private static long Bits(double v) { return BitConverter.DoubleToInt64Bits(v); }
    private static bool SameNumber(double a, double b, bool semanticNaN)
    {
        return Bits(a) == Bits(b) || (semanticNaN && double.IsNaN(a) && double.IsNaN(b));
    }
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("MSO-P" + currentGroup + " " + currentCase + ": " + message);
    }
    private static double[][] CloneRows(double[][] rows)
    {
        if (rows == null) return null;
        var result = new double[rows.Length][];
        for (int c = 0; c < rows.Length; c++) result[c] = rows[c] == null ? null : (double[])rows[c].Clone();
        return result;
    }
    private static void Unchanged(double[][] rows, double[][] before, uint[] words, uint[] beforeWords)
    {
        Require((rows == null) == (before == null), "analog input nullness changed");
        if (rows != null)
        {
            Require(rows.Length == before.Length, "analog input count changed");
            for (int c = 0; c < rows.Length; c++)
            {
                Require((rows[c] == null) == (before[c] == null), "input row nullness changed");
                if (rows[c] == null) continue;
                Require(rows[c].Length == before[c].Length, "input row length changed");
                for (int i = 0; i < rows[c].Length; i++)
                    Require(Bits(rows[c][i]) == Bits(before[c][i]), "input sample changed at " + c + "/" + i);
            }
        }
        Require((words == null) == (beforeWords == null), "digital input nullness changed");
        if (words != null)
        {
            Require(words.Length == beforeWords.Length, "digital input length changed");
            for (int i = 0; i < words.Length; i++) Require(words[i] == beforeWords[i], "input word changed at " + i);
        }
    }
    private static void CompareCaptures(MixedCapture old, MixedCapture actual, bool semanticNaN)
    {
        Require(old != null && actual != null, "missing result");
        Require(old.SampleCount == actual.SampleCount, "sample count changed");
        Require(old.LaneCount == actual.LaneCount, "lane count changed");
        Require(old.AnalogChannelCount == actual.AnalogChannelCount, "analog count changed");
        Require(Bits(old.SampleRateHz) == Bits(actual.SampleRateHz), "sample rate changed");
        for (int c = 0; c < old.AnalogChannelCount; c++)
        {
            Require(old.Analog[c].Length == actual.Analog[c].Length, "analog row length changed");
            for (int i = 0; i < old.SampleCount; i++)
            {
                if (!SameNumber(old.Analog[c][i], actual.Analog[c][i], semanticNaN))
                    throw new InvalidOperationException("MSO-P" + currentGroup + " " + currentCase +
                        ": sample differs at " + c + "/" + i + " old=" + Bits(old.Analog[c][i]).ToString("X16")
                        + " new=" + Bits(actual.Analog[c][i]).ToString("X16"));
                analogCompared++;
            }
        }
        Require(old.Words.Length == actual.Words.Length, "digital length changed");
        for (int i = 0; i < old.Words.Length; i++)
        {
            Require(old.Words[i] == actual.Words[i], "digital word differs at " + i);
            wordsCompared++;
        }
    }
    private static void Owned(MixedCapture result, double[][] rows, uint[] words)
    {
        Require(!object.ReferenceEquals(result.Words, words), "output aliases input words");
        Require(!object.ReferenceEquals(result.Analog, rows), "output aliases input rows");
        for (int c = 0; c < result.AnalogChannelCount; c++)
        {
            if (rows != null) for (int j = 0; j < rows.Length; j++)
                Require(!object.ReferenceEquals(result.Analog[c], rows[j]), "output analog aliases input");
            for (int j = 0; j < c; j++)
                Require(!object.ReferenceEquals(result.Analog[c], result.Analog[j]), "output channels alias each other");
        }
    }
    // R476: the legacy values/grid stay compatible, but a generated domain
    // must no longer be advertised as a measured/rendered trace. Accept only
    // these two deliberate note changes; all other changes still fail.
    private static bool CompatibleNote(string oldNote, string current)
    {
        if (oldNote == current) return true;
        return (oldNote == "analog capture + auto-threshold comparator lanes (digital LA idle)"
                && current == "analog capture (digital LA idle; auto-threshold comparator derived, not displayed as LA)")
            || (oldNote == "digital LA capture (analog scope tap idle — showing 3.3 V D0/D1 monitor)"
                && current == "digital LA capture (analog scope tap idle; 3.3 V D0/D1 monitor derived, not displayed as CH)");
    }
    private static void Compare(string label, double[][] a, double af, uint[] d, double df,
        int lanes, int limit, bool semanticNaN)
    {
        currentCase = label;
        double[][] saved = CloneRows(a);
        uint[] savedWords = d == null ? null : (uint[])d.Clone();
        Outcome old = Run(LegacyAlignment.AlignStreams, a, af, d, df, lanes, limit);
        Unchanged(a, saved, d, savedWords);
        Outcome actual = Run(MixedCapture.AlignStreams, a, af, d, df, lanes, limit);
        Unchanged(a, saved, d, savedWords);
        Require((old.Error == null) == (actual.Error == null), "success/refusal changed");
        Require(CompatibleNote(old.Note, actual.Note), "alignment note changed beyond the explicit derived-domain wording");
        if (old.Error != null)
        {
            Require(old.Error.GetType() == actual.Error.GetType(), "exception type changed");
            Require(old.Error.Message == actual.Error.Message, "exception message changed");
        }
        else
        {
            CompareCaptures(old.Capture, actual.Capture, semanticNaN);
            bool hasAnalog = a != null && a.Length > 0 && a[0] != null && a[0].Length > 0;
            bool hasDigital = d != null && d.Length > 0;
            Require(actual.Capture.AnalogMonitorIsDerived == (!hasAnalog && hasDigital), "analog origin flag differs");
            Require(actual.Capture.DigitalComparatorIsDerived == (hasAnalog && !hasDigital), "digital origin flag differs");
            Owned(actual.Capture, a, d);
            // Mutating returned storage must not mutate the source or the other result.
            if (actual.Capture.AnalogChannelCount > 0 && actual.Capture.SampleCount > 0)
            {
                double value = actual.Capture.Analog[0][0];
                long oldValue = Bits(old.Capture.Analog[0][0]);
                actual.Capture.Analog[0][0] = 123456789.25;
                Unchanged(a, saved, d, savedWords);
                Require(Bits(old.Capture.Analog[0][0]) == oldValue, "results share analog storage");
                actual.Capture.Analog[0][0] = value;
            }
            if (actual.Capture.SampleCount > 0)
            {
                uint value = actual.Capture.Words[0], oldValue = old.Capture.Words[0];
                actual.Capture.Words[0] ^= 0xffffffffu;
                Unchanged(a, saved, d, savedWords);
                Require(old.Capture.Words[0] == oldValue, "results share digital storage");
                actual.Capture.Words[0] = value;
            }
        }
        groupCases++;
    }
    private static double Finite(Random r, int i)
    {
        switch (i % 13)
        {
            case 0: return 0.0; case 1: return -0.0;
            case 2: return double.Epsilon; case 3: return -double.Epsilon;
            case 4: return double.MaxValue; case 5: return -double.MaxValue;
            case 6: return 1e-300; case 7: return -1e-300;
            default: return (r.NextDouble() - 0.5) * 1e150;
        }
    }
    private static double[][] Rows(Random r, int trial, bool sameLengths, bool safe)
    {
        int channels = 1 + r.Next(4), length = 1 + r.Next(90);
        var rows = new double[channels][];
        for (int c = 0; c < channels; c++)
        {
            int n = sameLengths ? length : 1 + r.Next(90);
            rows[c] = new double[n];
            for (int i = 0; i < n; i++) rows[c][i] = safe ? (r.NextDouble() - 0.5) * 100.0 : Finite(r, trial + c * 7 + i);
        }
        if (!sameLengths && channels > 1 && trial % 19 == 0) rows[1] = rows[0];
        return rows;
    }
    private static uint[] Words(Random r, int n)
    {
        var words = new uint[n];
        for (int i = 0; i < n; i++) words[i] = unchecked(((uint)r.Next() << 1) ^ (uint)r.Next());
        if (n > 1) words[n / 2] |= 0x8000u;
        return words;
    }
    private static int Limit(Random r, int k)
    {
        int[] specials = { -8, 0, 1, 15, 16, 17, 63, 128, int.MaxValue };
        return k % 3 == 0 ? specials[r.Next(specials.Length)] : r.Next(1, 160);
    }
    private static void Begin(int group) { currentGroup = group; groupCases = 0; currentCase = ""; }
    private static void End(int expected)
    {
        Require(groupCases == expected, "fixture count changed: " + groupCases + " != " + expected);
        Console.WriteLine("MSO-P{0} PASS: {1} cases", currentGroup, groupCases);
    }
    private static void EqualGrid()
    {
        Begin(1); var r = new Random(10601); double[] rates = { 0.1, 1, 1000, 1e9, 1e300 };
        for (int i = 0; i < 1200; i++)
        {
            double fs = rates[r.Next(rates.Length)];
            Compare("equal " + i, Rows(r, i, false, false), fs, Words(r, 1 + r.Next(100)), fs,
                r.Next(-2, 20), Limit(r, i), false);
        }
        End(1200);
    }
    private static readonly double[,] Pairs = {
        { 2, 1 }, { 5, 3 }, { 1.0000000000000002, 1 }, { 1000000, 0.3 },
        { 1001, 1000 }, { 1e300, 1e-100 }, { 9007199254740992.0, 4503599627370495.0 },
        { 0.9, 0.3 }, { double.MaxValue, double.Epsilon }
    };
    private static void UnequalGrid(bool analogFast, int group)
    {
        Begin(group); var r = new Random(10601 + group);
        for (int i = 0; i < 1200; i++)
        {
            int j = i % Pairs.GetLength(0); double fast = Pairs[j, 0], slow = Pairs[j, 1];
            Compare((analogFast ? "digital hold " : "analog interpolation ") + i,
                Rows(r, i, false, false), analogFast ? fast : slow, Words(r, 1 + r.Next(100)),
                analogFast ? slow : fast, r.Next(-2, 20), Limit(r, i), false);
        }
        End(1200);
    }
    private static void Nonfinite()
    {
        Begin(4); var r = new Random(10604);
        double[] unusual = { double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            BitConverter.Int64BitsToDouble(unchecked((long)0x7ff8000000000042UL)),
            BitConverter.Int64BitsToDouble(unchecked((long)0xfff8000000000137UL)) };
        for (int i = 0; i < 400; i++)
        {
            double[][] rows = Rows(r, i, true, true);
            rows[0][rows[0].Length - 1] = unusual[i % unusual.Length];
            if (rows[0].Length > 1) rows[0][0] = unusual[(i + 1) % unusual.Length];
            double af = i % 3 == 0 ? 1000 : (i % 3 == 1 ? 2000 : 1000);
            double df = i % 3 == 0 ? 1000 : (i % 3 == 1 ? 1000 : 2000);
            uint[] words = Words(r, 1 + r.Next(100));
            // NaN payload/sign is not a portable arithmetic contract; other bits must match.
            Compare("non-finite " + i, rows, af, words, df, 16, 16, true);
            MixedCapture candidate; string note, reason;
            bool accepted = MsoLiveAlignmentGuard.TryAlign(rows, af, words, df, 16, 16,
                out candidate, out note, out reason);
            Require(!accepted && candidate == null && note == null && reason != null && reason.Contains("non-finite"),
                "live validation accepted a non-finite input outside or inside the crop");
        }
        End(400);
    }
    private static void SingleStream()
    {
        Begin(5); var r = new Random(10605);
        for (int i = 0; i < 600; i++)
        {
            bool analogOnly = (i & 1) == 0;
            Compare("single stream " + i, analogOnly ? Rows(r, i, false, false) : null,
                analogOnly ? 1000 : double.NaN, analogOnly ? null : Words(r, 1 + r.Next(100)),
                analogOnly ? double.NaN : 1000, r.Next(-2, 20), Limit(r, i), false);
        }
        End(600);
    }
    private static void InvalidAndShapes()
    {
        Begin(6); var r = new Random(10606);
        double[] rates = { 0, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            double.Epsilon, 1e-300, 0.1, 1, 1000, double.MaxValue };
        for (int i = 0; i < 800; i++)
        {
            double[][] a = null; uint[] d = null;
            switch (i % 8)
            {
                case 0: break;
                case 1: a = new double[0][]; d = new uint[0]; break;
                case 2: a = new[] { (double[])null, new double[] { 1 } }; d = Words(r, 4); break;
                case 3: a = new[] { new double[0], new double[] { 1 } }; d = Words(r, 4); break;
                case 4: a = new[] { new double[] { 1, -0.0 }, null, new double[] { 3 } }; d = Words(r, 80); break;
                case 5: a = new[] { new double[] { 1 }, new double[] { 2 }, new double[] { 3 }, new double[] { 4 }, new double[] { 5 } }; d = Words(r, 1); break;
                case 6: a = Rows(r, i, false, false); break;
                default: d = Words(r, 1 + r.Next(10)); break;
            }
            Compare("shape/rate " + i, a, rates[(i / 3) % rates.Length], d, rates[(i / 5) % rates.Length],
                (i % 25) - 4, Limit(r, i), false);
        }
        End(800);
    }
    private static void LiveGuard()
    {
        Begin(7); var r = new Random(10607);
        for (int i = 0; i < 600; i++)
        {
            double[][] rows = Rows(r, i, true, true); uint[] words = Words(r, 1 + r.Next(100));
            double af = i % 3 == 1 ? 2000 : 1000, df = i % 3 == 2 ? 2000 : 1000;
            int lanes = 1 + r.Next(16), limit = 16 + r.Next(100);
            double[][] saved = CloneRows(rows); uint[] savedWords = (uint[])words.Clone();
            MixedCapture expected, actual; string expectedNote, expectedReason, actualNote, reason;
            bool oldAccepted = LegacyLiveAlignmentGuard.TryAlign(rows, af, words, df, lanes, limit,
                out expected, out expectedNote, out expectedReason);
            currentCase = "live " + i;
            bool accepted = MsoLiveAlignmentGuard.TryAlign(rows, af, words, df, lanes, limit,
                out actual, out actualNote, out reason);
            Require(oldAccepted && accepted && expectedReason == reason && reason == null && actualNote == expectedNote,
                "live guard result/note changed");
            CompareCaptures(expected, actual, false); Owned(actual, rows, words); Unchanged(rows, saved, words, savedWords);
            groupCases++;
        }
        End(600);
    }
    private static bool IdenticalWithoutCounters(MixedCapture a, MixedCapture b)
    {
        if (a == null || b == null || a.SampleCount != b.SampleCount || a.LaneCount != b.LaneCount
            || a.AnalogChannelCount != b.AnalogChannelCount || Bits(a.SampleRateHz) != Bits(b.SampleRateHz)) return false;
        for (int c = 0; c < a.AnalogChannelCount; c++)
            for (int i = 0; i < a.SampleCount; i++) if (Bits(a.Analog[c][i]) != Bits(b.Analog[c][i])) return false;
        for (int i = 0; i < a.SampleCount; i++) if (a.Words[i] != b.Words[i]) return false;
        return true;
    }
    private static void LongAndConcurrent()
    {
        Begin(8); var r = new Random(10608);
        for (int i = 0; i < 18; i++)
        {
            int n = 4097 + i * 127; var rows = new double[4][];
            for (int c = 0; c < rows.Length; c++)
            {
                rows[c] = new double[n - c * 11];
                for (int j = 0; j < rows[c].Length; j++) rows[c][j] = Finite(r, i + j + c);
            }
            Compare("long " + i, rows, i % 3 == 1 ? 2000 : 1000, Words(r, n - 5),
                i % 3 == 2 ? 2000 : 1000, 16, n - 200, false);
        }
        var shared = new[] { new double[4097], new double[4097] }; var w = Words(r, 4097);
        for (int i = 0; i < shared[0].Length; i++) { shared[0][i] = i * 0.125; shared[1][i] = -i * 0.25; }
        currentCase = "64 concurrent readers"; string note;
        MixedCapture expected = LegacyAlignment.AlignStreams(shared, 1000, w, 2000, 16, 4097, out note);
        int errors = 0;
        Parallel.For(0, 64, delegate(int i)
        {
            string actualNote;
            MixedCapture actual = MixedCapture.AlignStreams(shared, 1000, w, 2000, 16, 4097, out actualNote);
            if (actualNote != note || !IdenticalWithoutCounters(expected, actual)) Interlocked.Increment(ref errors);
        });
        Require(errors == 0, "stable input concurrent result differs"); groupCases++;
        End(19);
    }
    private static double Measure(Aligner f, double[][] a, uint[] d, double af, double df, int n, ref long sink)
    {
        string note; var watch = Stopwatch.StartNew();
        MixedCapture value = f(a, af, d, df, 16, n, out note);
        watch.Stop();
        sink ^= Bits(value.Analog[0][value.SampleCount / 2]) ^ value.Words[value.SampleCount / 3];
        GC.KeepAlive(value); return watch.Elapsed.TotalMilliseconds;
    }
    private static MixedCapture OldGuarded(double[][] a, double af, uint[] d, double df,
        int lanes, int limit, out string note)
    {
        MixedCapture value; string reason;
        if (!LegacyLiveAlignmentGuard.TryAlign(a, af, d, df, lanes, limit, out value, out note, out reason))
            throw new InvalidOperationException("legacy guard: " + reason);
        return value;
    }
    private static MixedCapture CurrentGuarded(double[][] a, double af, uint[] d, double df,
        int lanes, int limit, out string note)
    {
        MixedCapture value; string reason;
        if (!MsoLiveAlignmentGuard.TryAlign(a, af, d, df, lanes, limit, out value, out note, out reason))
            throw new InvalidOperationException("current guard: " + reason);
        return value;
    }
    private static void BenchmarkCase(int channels, double af, double df, string label, bool guarded)
    {
        const int n = 524288; var a = new double[channels][]; var d = new uint[n];
        for (int c = 0; c < channels; c++)
        {
            a[c] = new double[n];
            for (int i = 0; i < n; i++) a[c][i] = Math.Sin((i + c) * 0.01);
        }
        for (int i = 0; i < n; i++) d[i] = (uint)(i * 257);
        currentCase = "benchmark " + label; string oldNote, newNote;
        Aligner before = guarded ? (Aligner)OldGuarded : LegacyAlignment.AlignStreams;
        Aligner after = guarded ? (Aligner)CurrentGuarded : MixedCapture.AlignStreams;
        MixedCapture old = before(a, af, d, df, 16, n, out oldNote);
        MixedCapture fresh = after(a, af, d, df, 16, n, out newNote);
        Require(oldNote == newNote && IdenticalWithoutCounters(old, fresh), "benchmark output differs");
        old = null; fresh = null;
        long sink = 0; for (int i = 0; i < 3; i++)
        {
            Measure(before, a, d, af, df, n, ref sink);
            Measure(after, a, d, af, df, n, ref sink);
        }
        var baseline = new double[9]; var optimized = new double[9];
        for (int i = 0; i < 9; i++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            if ((i & 1) == 0)
            {
                baseline[i] = Measure(before, a, d, af, df, n, ref sink);
                optimized[i] = Measure(after, a, d, af, df, n, ref sink);
            }
            else
            {
                optimized[i] = Measure(after, a, d, af, df, n, ref sink);
                baseline[i] = Measure(before, a, d, af, df, n, ref sink);
            }
        }
        Array.Sort(baseline); Array.Sort(optimized);
        Console.WriteLine("BENCH {0} {1} ch={2} n={3} median ms legacy={4:F3} current={5:F3} sink={6}",
            guarded ? "guarded" : "direct", label, channels, n, baseline[4], optimized[4], sink);
    }
    private static int Main(string[] args)
    {
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            if (args.Length > 1 || (args.Length == 1 && args[0] != "--bench"))
            {
                Console.Error.WriteLine("Usage: MsoAlignmentPerfProbe [--bench]"); return 2;
            }
            EqualGrid(); UnequalGrid(true, 2); UnequalGrid(false, 3); Nonfinite();
            SingleStream(); InvalidAndShapes(); LiveGuard(); LongAndConcurrent();
            Console.WriteLine("MSO-P1..P8 PASS: {0} analog values and {1} digital words compared; NaN payloads excluded.",
                analogCompared, wordsCompared);
            if (args.Length == 1)
            {
                foreach (bool guarded in new[] { false, true })
                {
                    BenchmarkCase(2, 1000000, 1000000, "equal", guarded);
                    BenchmarkCase(2, 2000000, 1000000, "analog faster", guarded);
                    BenchmarkCase(2, 1000000, 2000000, "digital faster", guarded);
                    BenchmarkCase(2, 1000000, 1000000.0000000001, "near rate", guarded);
                    BenchmarkCase(4, 1000000, 1000000, "equal", guarded);
                    BenchmarkCase(4, 2000000, 1000000, "analog faster", guarded);
                    BenchmarkCase(4, 1000000, 2000000, "digital faster", guarded);
                }
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("MSO-P FAIL: " + ex); return 1; }
    }
}
