using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

class ScopePairProbe
{
    static int failures;
    static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) failures++;
    }
    static bool Same(double[] a, double[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i] && !(double.IsNaN(a[i]) && double.IsNaN(b[i]))) return false;
        return true;
    }
    static void Main()
    {
        foreach (AcquireMode mode in new[] { AcquireMode.HighRes, AcquireMode.PeakDetect })
        {
            var engine = new ScopeAcquisition.StreamPairs();
            var actual = new List<double>();
            var source = new double[101];
            for (int i = 0; i < source.Length; i++) source[i] = i - 50;
            source[7] = double.NaN;
            int[] chunks = { 1, 3, 2, 11, 1, 7, 4 };
            int at = 0, k = 0;
            while (at < source.Length)
            {
                int count = Math.Min(chunks[k++ % chunks.Length], source.Length - at);
                var part = new double[count]; Array.Copy(source, at, part, 0, count);
                actual.AddRange(engine.Process(part, mode));
                engine.Process(new double[0], mode);
                at += count;
            }
            double[] expected = mode == AcquireMode.HighRes ? ScopeAcquisition.HighRes(source) : ScopeAcquisition.PeakDetect(source);
            Check(Same(actual.ToArray(), expected), mode + " split/empty-chunk output equals whole-stream pairs");
        }
        var peak = new ScopeAcquisition.StreamPairs();
        Check(peak.Process(new double[] { 1 }, AcquireMode.PeakDetect).Length == 0, "peak retains an odd first sample");
        double[] pair = peak.Process(new double[] { 9 }, AcquireMode.PeakDetect);
        Check(Same(pair, new double[] { 1, 9 }), "peak emits both values when the pair completes");
        var seam = new ScopeAcquisition.StreamPairs();
        seam.Process(new double[] { 1 }, AcquireMode.HighRes);
        seam.Reset();
        Check(seam.Process(new double[] { 9 }, AcquireMode.HighRes).Length == 0
            && seam.Process(new double[] { 11 }, AcquireMode.HighRes)[0] == 10,
            "known wire seam discards a partial pair");
        var modes = new ScopeAcquisition.StreamPairs();
        modes.Process(new double[] { 1 }, AcquireMode.PeakDetect);
        modes.Process(new double[] { 7 }, AcquireMode.Sample);
        Check(modes.Process(new double[] { 9 }, AcquireMode.PeakDetect).Length == 0,
            "mode switch does not inherit a stale peak carry");
        double[] ng = ScopeAcquisition.PeakDetect(new double[] { 1, double.NaN, double.PositiveInfinity, 2, 3, 4 });
        Check(double.IsNaN(ng[0]) && double.IsNaN(ng[1]) && double.IsNaN(ng[2])
            && double.IsNaN(ng[3]) && ng[4] == 3 && ng[5] == 4,
            "peak detect preserves NaN and Infinity holes, and recovers");
        double[] hi = ScopeAcquisition.HighRes(new double[] { double.MaxValue, double.MaxValue,
            -double.MaxValue, double.MaxValue, double.Epsilon, double.Epsilon });
        Check(hi[0] == double.MaxValue && hi[1] == 0 && hi[2] == double.Epsilon,
            "high-res mean avoids overflow without losing tiny equal pairs");
        var avg = new ScopeAcquisition.StreamAverager(4);
        double[] blended = avg.Process(new double[] { double.MaxValue, -double.MaxValue, 0 });
        var align = new ScopeAcquisition.Averager(4);
        align.Process(new double[] { double.MaxValue });
        double aligned = align.Process(new double[] { -double.MaxValue })[0];
        Check(!double.IsInfinity(blended[1]) && Math.Abs(blended[1] / double.MaxValue - .2) < 1e-15
            && !double.IsInfinity(blended[2]) && Math.Abs(aligned / double.MaxValue - .2) < 1e-15,
            "both EMA variants blend opposite finite extremes without overflow");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }
}
