using System;
using System.IO;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;

// Source-extracted fake chart/Scope and synthetic Core; NOT WPF/SciChart,
// a Windows solution build, physical continuity, a board or full self-test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return ProjectionOracle.Run();
        if (args.Length == 1 && args[0] == "--fixture") return WriteVisualFixture();
        if (args.Length != 0) { Console.Error.WriteLine("Usage: FileSeamRenderProbe [--oracle|--fixture]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-file-seam-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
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
                    if (line.StartsWith("  [PASS] CAP-D" + (62 + i) + ":", StringComparison.Ordinal)) corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] coreMinimum = { 5, 6, 12, 7, 0, 0, 0, 0 };
            int[] fakeMinimum = { 0, 0, 0, 0, 15, 6, 14, 11 };
            int chartPassed = 0, chartFailed = 0, scopePassed = 0, scopeFailed = 0;
            if (result.Failed == 0)
            {
                chartPassed = FileSeamRenderProbe.ChartChecks.Run(out chartFailed);
                scopePassed = LazyCaptureProbe.ScopeChecks.RunTraceCases(scratch, out scopeFailed);
            }
            else Console.WriteLine("Fake chart and Scope skipped because the Capture section failed.");
            bool ok = result.Failed == 0 && chartFailed == 0 && scopeFailed == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                int fake = i == 4 ? chartPassed : LazyCaptureProbe.ScopeChecks.TracePins[i];
                bool group = corePins[i] >= coreMinimum[i] && fake >= fakeMinimum[i];
                Console.WriteLine("CAP-D{0}: Core {1}/{2}, fake {3}/{4} {5}", 62 + i,
                    corePins[i], coreMinimum[i], fake, fakeMinimum[i], group ? "PASS" : "FAIL");
                ok &= group;
            }
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Fake chart: {0} passed / {1} failed; fake Scope: {2} passed / {3} failed.",
                chartPassed, chartFailed, scopePassed, scopeFailed);
            Console.WriteLine("Synthetic only: not WPF, real SciChart rendering, a Windows build, board or full self-test.");
            Console.WriteLine(ok ? "CAP-D62..D69 PASS" : "CAP-D62..D69 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D62..D69 ERROR: " + ex);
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

    // Optional, tiny, synthetic visual fixture outside the repository. It
    // has a KNOWN declared seam; it says nothing about an actual acquisition.
    private static int WriteVisualFixture()
    {
        string path = Path.Combine(Path.GetTempPath(), "enf-trace-seam-" + Guid.NewGuid().ToString("N") + ".enfcap");
        bool created = false;
        try
        {
            using (var reservation = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            created = true;
            var values = new double[64];
            for (int i = 0; i < values.Length; i++) values[i] = i < 32 ? 1 : -1;
            CaptureFile.Save(path, new CaptureData { Samples = values, SampleRateHz = 64, SourceType = "synthetic-seam",
                CreatedUtc = DateTime.UtcNow, Gaps = new[] { new CaptureGap(32, 16) }, GapsTotalMissing = 16 });
            CaptureData check = CaptureFile.LoadBounded(path, 64);
            int[] seams = CaptureGapBoundaries.ForWindow(check, 64, 0, 64);
            if (check.Samples.Length != 64 || seams.Length != 1 || seams[0] != 32 || check.Samples[31] != 1 || check.Samples[32] != -1)
                throw new InvalidDataException("Fixture round trip failed.");
            Console.WriteLine("Synthetic seam fixture: " + path);
            return 0;
        }
        catch (Exception ex)
        {
            if (created) { try { File.Delete(path); } catch (Exception) { } }
            Console.Error.WriteLine("Could not create synthetic fixture: " + ex.Message);
            return 1;
        }
    }
}
