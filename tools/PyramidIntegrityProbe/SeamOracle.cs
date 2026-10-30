// Independent boolean-grid oracle for selected-window seam identity.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

internal static class SeamOracle
{
    private static CaptureGap[] Ledger(bool[] positions, Random random, out long total)
    {
        var gaps = new List<CaptureGap>(); total = 0;
        for (int i = 0; i < positions.Length; i++)
        {
            if (!positions[i]) continue;
            int copies = random.Next(1, 4);
            for (int c = 0; c < copies; c++)
            {
                long missing = random.Next(1, 5); total += missing; gaps.Add(new CaptureGap(i, missing));
            }
        }
        return gaps.ToArray();
    }
    internal static int Run()
    {
        const int cases = 5000; var rng = new Random(914247); int matched = 0, changed = 0, outsideOnly = 0, seams = 0;
        for (int test = 0; test < cases; test++)
        {
            int n = rng.Next(2, 258); var original = new bool[n + 1]; var current = new bool[n + 1];
            for (int i = 0; i <= n; i++) original[i] = rng.Next(13) == 0;
            Array.Copy(original, current, original.Length);
            int start = rng.Next(n + 1), end = rng.Next(n + 1);
            if (start > end) { int t = start; start = end; end = t; }
            int edits = rng.Next(0, 7);
            for (int i = 0; i < edits; i++) { int at = rng.Next(n + 1); current[at] = !current[at]; }
            long total; var data = new CaptureData { Samples = new double[n], SampleRateHz = 10 };
            data.Gaps = Ledger(original, rng, out total); data.GapsTotalMissing = total;
            var view = CapturePyramidView.BuildOwned(data, long.MaxValue);
            data.Gaps = Ledger(current, rng, out total); data.GapsTotalMissing = total;
            int[] actual = CaptureGapBoundaries.ForWindow(data, n, start, end - start);
            var expectedRelative = new List<int>(); bool expectedMatch = true, anyChange = false;
            for (int i = 0; i <= n; i++)
            {
                anyChange |= current[i] != original[i];
                if (i > start && i < end)
                {
                    if (current[i]) expectedRelative.Add(i - start);
                    if (current[i] != original[i]) expectedMatch = false;
                }
            }
            if (actual.Length != expectedRelative.Count) throw new InvalidOperationException("ForWindow count differs from grid at " + test);
            for (int i = 0; i < actual.Length; i++)
                if (actual[i] != expectedRelative[i]) throw new InvalidOperationException("ForWindow seam differs from grid at " + test);
            if (view.MatchesWindowSeams(start, end - start, actual) != expectedMatch)
                throw new InvalidOperationException("Snapshot comparison differs from grid at " + test);
            seams += actual.Length;
            if (expectedMatch) { matched++; if (anyChange) outsideOnly++; } else changed++;
        }
        if (matched < 500 || changed < 500 || outsideOnly < 100 || seams < 1000)
            throw new InvalidOperationException("The randomized seam oracle missed an important category.");
        Console.WriteLine("Independent seam grid: {0} windows, {1} matched, {2} changed, {3} outside-only, {4} current interior seams.",
            cases, matched, changed, outsideOnly, seams);
        return cases;
    }
}
