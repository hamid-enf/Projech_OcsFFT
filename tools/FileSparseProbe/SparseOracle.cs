// Independent small-array oracle around the real file reader; not WPF.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

internal static class SparseOracle
{
    private static uint _state = 0x6D219A3Bu;
    private static int Next(int max)
    { _state = unchecked(_state * 1664525u + 1013904223u); return (int)((_state >> 1) % (uint)max); }
    private static string Numbers<T>(IList<T> values)
    {
        var text = new string[values.Count];
        for (int i = 0; i < text.Length; i++) text[i] = Convert.ToString(values[i], CultureInfo.InvariantCulture);
        return string.Join(",", text);
    }
    private static bool Same(double x, double y) { return x == y || (double.IsNaN(x) && double.IsNaN(y)); }

    // Enumerate each bucket's contents directly, independently of the
    // product's streaming state machine and read-chunk boundaries.
    private static bool Direct(double[] input, int[] seams, int budget, double[] actual, long[] indices,
        int stride, int hidden, int edges)
    {
        int step = input.Length == 0 ? 1 : (input.Length + budget - 1) / budget;
        if (step != stride || actual.Length != indices.Length || actual.Length > 2 * budget) return false;
        var want = new List<double>(); var where = new List<long>(); int h = 0, e = 0;
        for (int first = 0; first < input.Length; first += step)
        {
            int end = Math.Min(input.Length, first + step);
            bool internalSeam = false, edge = false, nonfinite = false;
            foreach (int seam in seams)
            {
                if (seam <= 0 || seam >= input.Length) continue;
                if (seam == first) edge = true;
                if (first < seam && seam < end) internalSeam = true;
            }
            for (int i = first; i < end; i++)
                if (double.IsNaN(input[i]) || double.IsInfinity(input[i])) nonfinite = true;
            if (internalSeam || nonfinite)
            {
                want.Add(double.NaN); where.Add(first); h++; continue;
            }
            if (edge) { want.Add(double.NaN); where.Add(first); e++; }
            int best = first;
            for (int i = first + 1; i < end; i++)
                if (Math.Abs(input[i]) > Math.Abs(input[best])) best = i;
            want.Add(input[best]); where.Add(best);
        }
        if (h != hidden || e != edges || want.Count != actual.Length) return false;
        for (int i = 0; i < want.Count; i++)
            if (!Same(want[i], actual[i]) || where[i] != indices[i]) return false;
        foreach (int seam in seams)
        {
            if (seam <= 0 || seam >= input.Length) continue;
            bool have = false; long previous = 0;
            for (int i = 0; i < actual.Length; i++)
            {
                if (double.IsNaN(actual[i])) { have = false; continue; }
                if (double.IsInfinity(actual[i]) || (have && previous < seam && indices[i] >= seam)) return false;
                previous = indices[i]; have = true;
            }
        }
        return true;
    }

    internal static int Run(int cases, bool emit)
    {
        string dir = Path.Combine(Path.GetTempPath(), "enf-sparse-oracle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "case.enfcap");
        _state = 0x6D219A3Bu;
        try
        {
            for (int id = 0; id < cases; id++)
            {
                // The first three cases straddle the 8192-double I/O chunk.
                int count = id < 3 ? 8191 + id : Next(129);
                int budget = 1 + Next(Math.Min(64, Math.Max(1, count + 2)));
                var samples = new double[count];
                for (int i = 0; i < count; i++)
                {
                    int choose = Next(41);
                    samples[i] = choose == 0 ? double.NaN : choose == 1 ? double.PositiveInfinity
                        : choose == 2 ? double.NegativeInfinity : Next(21) - 10;
                }
                var seamList = new List<int>();
                int gapCount = count == 0 ? 0 : Next(9);
                for (int i = 0; i < gapCount; i++) seamList.Add(Next(count + 1));
                seamList.Sort();
                var gaps = new CaptureGap[seamList.Count];
                for (int i = 0; i < gaps.Length; i++) gaps[i] = new CaptureGap(seamList[i], 1);
                CaptureFile.Save(path, new CaptureData { Samples = samples, SampleRateHz = 10,
                    SourceType = "sparse/oracle", CreatedUtc = DateTime.UtcNow, Gaps = gaps, GapsTotalMissing = gaps.Length });
                var expected = CaptureFile.ReadHeader(path);
                CaptureFile.CaptureHeaderInfo actualHeader; int stride, hidden, edges; long[] indices;
                double[] result = CaptureFile.LoadGapAwareDecimatedChecked(path, budget, expected,
                    CancellationToken.None, out stride, out indices, out actualHeader, out hidden, out edges);
                int[] seams = seamList.ToArray();
                if (!Direct(samples, seams, budget, result, indices, stride, hidden, edges))
                {
                    Console.Error.WriteLine("CAP-D85 independent direct oracle mismatch at case " + id);
                    return 1;
                }
                if (emit)
                    Console.WriteLine(id + "|" + budget + "|" + Numbers(samples) + "|" + Numbers(seams) + "|"
                        + stride + "|" + Numbers(indices) + "|" + Numbers(result) + "|" + hidden + "|" + edges);
            }
            if (!emit) Console.WriteLine("  [PASS] CAP-D85: independent direct oracle " + cases + "/" + cases
                + ", including chunk-boundary inputs");
            return 0;
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
