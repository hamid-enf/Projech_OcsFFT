using System;
using System.IO;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;
using FileSeamRenderProbe;
using SciChart.Data.Numerics;
using SciChart.Charting.Visuals.RenderableSeries;

// Synthetic Core + source-extracted fake chart. NOT WPF, real SciChart,
// Windows/MSBuild, a board, physical continuity or the full self-test.
internal static class Program
{
    private static int ChartCheck()
    {
        FakeChart.Budget(12);
        try
        {
            var chart = new FakeChart();
            int chartPointCap = chart.CaptureSparseBucketBudget(CaptureTraceProjection.MaxBuckets) * 2;
            int budget = CapturePyramidView.LimitBucketsForPoints(4096, chartPointCap);
            if (budget != 3) throw new InvalidOperationException("The chart budget was not reserved before projection.");
            var source = new CaptureData { Samples = new[] { 1.0, 2, 3, 4, 5, 6, 7, 8 },
                Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1 };
            var view = CapturePyramidView.BuildOwned(source, 1024);
            var scratch = new EnvelopeBucket[budget];
            var x = new double[budget * 4]; var y = new double[budget * 4];
            int hidden, edge;
            int points = view.FillTrace(0, 8, budget, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            Array.Resize(ref x, points); Array.Resize(ref y, points);
            if (points != 8 || hidden != 0 || edge != 1 || !double.IsNaN(y[4]))
                throw new InvalidOperationException("The gap-aware projection shape changed.");
            chart.SetCaptureSparseData(0, x, y);
            var series = chart.Series(0);
            if (series.X.Length != points || series.Y.Length != points || !double.IsNaN(series.Y[4])
                || series.X[4] != .4 || series.X[5] != .4 || series.Y[5] != 5)
                throw new InvalidOperationException("The extracted chart refolded or lost a seam marker.");
            if (!chart.InGapMode(0) || chart.HasUniformMirror(0)
                || chart.Line(0).ResamplingMode != ResamplingMode.None || chart.Line(0).DrawNaNAs != LineDrawMode.Gaps)
                throw new InvalidOperationException("The extracted chart's gap or mirror policy changed.");
            Console.WriteLine("Fake chart handoff: 3/3 PASS (not WPF or SciChart)");
            return 3;
        }
        finally { FakeChart.Budget(0); }
    }

    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--exhaustive")
        {
            try { return ExhaustiveOracle.Run() == 1603712 ? 0 : 1; }
            catch (Exception ex) { Console.Error.WriteLine("PYR exhaustive ERROR: " + ex); return 1; }
        }
        if (args.Length == 1 && args[0] == "--benchmark")
        {
            try { return Benchmark.Run(); }
            catch (Exception ex) { Console.Error.WriteLine("PYR benchmark ERROR: " + ex); return 1; }
        }
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PyramidCaptureProbe [--exhaustive|--benchmark]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-pyramid-safety-" + Guid.NewGuid().ToString("N"));
        string oldTemp = Environment.GetEnvironmentVariable("TEMP"), oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            Environment.SetEnvironmentVariable("TEMP", scratch);
            Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");
            int[] corePins = new int[8];
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                for (int i = 0; i < corePins.Length; i++)
                    if (line.StartsWith("  [PASS] PYR-C" + (i + 1) + ":", StringComparison.Ordinal)) corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] coreMinimum = { 5, 4, 4, 10, 8, 8, 5, 1 };
            bool ok = result.Failed == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                bool group = corePins[i] >= coreMinimum[i]; ok &= group;
                Console.WriteLine("PYR-C{0}: Core {1}/{2} {3}", i + 1, corePins[i], coreMinimum[i], group ? "PASS" : "FAIL");
            }
            int oracle = 0, chart = 0;
            if (ok) { oracle = ProjectionOracle.Run(); chart = ChartCheck(); }
            else Console.WriteLine("Independent oracle and fake chart skipped because a required Core group failed.");
            ok &= oracle == 12000 && chart == 3;
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Synthetic only: not WPF, SciChart, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "PYR-C1..C8 PASS" : "PYR-C1..C8 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("PYR-C1..C8 ERROR: " + ex);
            return 1;
        }
        finally
        {
            Environment.SetEnvironmentVariable("TEMP", oldTemp);
            Environment.SetEnvironmentVariable("TMP", oldTmp);
            Environment.SetEnvironmentVariable("TMPDIR", oldTmpDir);
            if (created)
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) { Console.Error.WriteLine("Scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("Scratch cleanup failed: " + scratch); }
            }
        }
    }
}
