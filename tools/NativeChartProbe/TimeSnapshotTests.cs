// Pure adapter and ownership tests; no WPF, hardware or acquisition.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static bool RejectTimeSnapshot(double rate, string[] names, double[][] values, bool[][] breaks)
    {
        try { new NativeTimeSnapshot(rate, names, values, breaks); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void TimeSnapshotTests()
    {
        double payloadNan = BitConverter.Int64BitsToDouble(unchecked((long)0x7ff8000000000042UL));
        var a = new[] { -0.0, 1.25, payloadNan, double.PositiveInfinity, -3.0 };
        var b = new[] { 2.0, -2.0, 0.5, double.NegativeInfinity, 8.0 };
        var breakA = new[] { false, false, false, false, true };
        var names = new[] { "A", "B" };
        var snap = new NativeTimeSnapshot(8.0, names, new[] { a, b }, new[] { breakA, null });
        NativeTrace ta = snap.Document.SeriesAt(0).Trace, tb = snap.Document.SeriesAt(1).Trace;
        Check(snap.SampleRateHz == 8 && snap.SampleCount == 5 && snap.SeriesCount == 2
            && snap.HasFiniteValues && snap.NonFiniteCountAt(0) == 2 && snap.NonFiniteCountAt(1) == 1
            && snap.BreakCountAt(0) == 1 && snap.BreakCountAt(1) == 0,
            "time snapshot reports original series, nonfinite gaps and explicit breaks separately");
        bool exact = true;
        for (int i = 0; i < a.Length; i++)
            exact &= ta.XAt(i) == i / 8.0 && tb.XAt(i) == i / 8.0
                && BitConverter.DoubleToInt64Bits(ta.YAt(i)) == BitConverter.DoubleToInt64Bits(a[i])
                && BitConverter.DoubleToInt64Bits(tb.YAt(i)) == BitConverter.DoubleToInt64Bits(b[i]);
        Check(exact && ta.BreakBefore(4) && !tb.BreakBefore(4),
            "time snapshot keeps every original value bitwise and source i/fs time including signed zero and NaN payload");
        a[1] = 500; b[0] = 900; breakA[4] = false; names[0] = "OTHER";
        Check(ta.YAt(1) == 1.25 && tb.YAt(0) == 2 && ta.BreakBefore(4) && snap.Document.SeriesAt(0).Name == "A",
            "time snapshot is isolated from later owner array, break and name mutations");
        Check(snap.Document.Fit.YMin < -3 && snap.Document.Fit.YMax > 8
            && snap.Document.Fit.XMin == 0 && snap.Document.Fit.XMax == .5,
            "common fit encloses all finite original channels with display-only margin");
        var gaps = new NativeTimeSnapshot(4, new[] { "G" },
            new[] { new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity } }, null);
        Check(!gaps.HasFiniteValues && gaps.NonFiniteCountAt(0) == 3 && gaps.Document.Fit.YMin == -1
            && gaps.Document.Fit.YMax == 1 && double.IsNaN(gaps.Document.SeriesAt(0).Trace.YAt(0)),
            "all-special input uses a disclosed empty view without inventing finite samples");
        var high = new NativeTimeSnapshot(1, new[] { "H" }, new[] { new[] { 1e9, 1e9 } }, null);
        Check(high.Document.Fit.IsValid && high.Document.Fit.YMax == 1e9 && high.Document.Fit.YMin < 1e9,
            "constant boundary-valued signal receives a bounded valid fit");
        double[] max = new double[NativeTrace.MaxSamples];
        var maxSnap = new NativeTimeSnapshot(48000, new[] { "MAX" }, new[] { max }, null);
        Check(maxSnap.SampleCount == 8192 && maxSnap.Document.SeriesAt(0).Trace.XAt(8191) == 8191.0 / 48000,
            "snapshot accepts the 8192-original-sample boundary without downsampling");
        Check(RejectTimeSnapshot(0, new[] { "A" }, new[] { new double[2] }, null)
            && RejectTimeSnapshot(double.NaN, new[] { "A" }, new[] { new double[2] }, null)
            && RejectTimeSnapshot(double.PositiveInfinity, new[] { "A" }, new[] { new double[2] }, null)
            && RejectTimeSnapshot(double.MaxValue, new[] { "A" }, new[] { new double[2] }, null),
            "invalid or unrepresentable sample rates refuse instead of guessing time coordinates");
        Check(RejectTimeSnapshot(1, null, new[] { new double[2] }, null)
            && RejectTimeSnapshot(1, new[] { "A", "a" }, new[] { new double[2], new double[2] }, null)
            && RejectTimeSnapshot(1, new[] { "A", "B" }, new[] { new double[2], new double[3] }, null)
            && RejectTimeSnapshot(1, new[] { "A" }, new[] { new double[8193] }, null)
            && RejectTimeSnapshot(1, new[] { "A" }, new[] { new double[2] }, new[] { new bool[1] })
            && RejectTimeSnapshot(1, new[] { "A" }, new[] { new[] { 0.0, 1e9 + 1 } }, null),
            "ambiguous names, unequal lengths, invalid seams, capacity and unbounded values are refused");
        bool oracle = true; var rng = new Random(426);
        for (int trial = 0; trial < 250; trial++)
        {
            int n = 2 + rng.Next(150); double rate = 1 + rng.Next(1000000);
            var x = new double[n]; var y = new double[n]; var seams = new bool[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = rng.Next(15) == 0 ? double.NaN : (rng.NextDouble() - .5) * 1000;
                y[i] = rng.Next(15) == 0 ? double.NegativeInfinity : (rng.NextDouble() - .5) * 1000;
                seams[i] = rng.Next(19) == 0;
            }
            var sample = new NativeTimeSnapshot(rate, new[] { "A", "B" }, new[] { x, y }, new[] { seams, null });
            for (int i = 0; i < n; i++)
                oracle &= sample.Document.SeriesAt(0).Trace.XAt(i) == i / rate
                    && BitConverter.DoubleToInt64Bits(sample.Document.SeriesAt(0).Trace.YAt(i)) == BitConverter.DoubleToInt64Bits(x[i])
                    && BitConverter.DoubleToInt64Bits(sample.Document.SeriesAt(1).Trace.YAt(i)) == BitConverter.DoubleToInt64Bits(y[i])
                    && sample.Document.SeriesAt(0).Trace.BreakBefore(i) == seams[i];
        }
        Check(oracle, "250 randomized two-series snapshots match an independent original-index and bitwise oracle");
    }
}
