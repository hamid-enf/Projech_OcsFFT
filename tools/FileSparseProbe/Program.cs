using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic Core and source-extracted chart/Scope with fake controls.
// NOT WPF/SciChart, a Windows build, a board or the full self-test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return SparseOracle.Run(3000, true);
        if (args.Length != 0) { Console.Error.WriteLine("Usage: FileSparseProbe [--oracle]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-file-sparse-" + Guid.NewGuid().ToString("N"));
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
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
            int[] corePins = new int[3];
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                for (int i = 0; i < corePins.Length; i++)
                    if (line.StartsWith("  [PASS] CAP-D" + (78 + i) + ":", StringComparison.Ordinal)) corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int chartFailed = 0, chartPassed = 0, scopeFailed = 0, scopePassed = 0, oracleResult = 1;
            if (result.Failed == 0)
            {
                chartPassed = FileSeamRenderProbe.ChartChecks.RunSparseCases(out chartFailed);
                scopePassed = LazyCaptureProbe.ScopeChecks.RunSparseCases(scratch, out scopeFailed);
                oracleResult = SparseOracle.Run(1200, false);
            }
            else Console.WriteLine("Fake chart/Scope and oracle skipped because the Capture section failed.");
            int[] coreMinimum = { 6, 6, 11 };
            bool ok = result.Failed == 0 && chartFailed == 0 && scopeFailed == 0 && oracleResult == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                bool group = corePins[i] >= coreMinimum[i];
                Console.WriteLine("CAP-D{0}: Core {1}/{2} {3}", 78 + i, corePins[i], coreMinimum[i], group ? "PASS" : "FAIL");
                ok &= group;
            }
            bool chartGroup = chartPassed >= 13 && chartFailed == 0;
            Console.WriteLine("CAP-D81: fake chart {0}/13 {1}", chartPassed, chartGroup ? "PASS" : "FAIL");
            ok &= chartGroup;
            int[] fakeMinimum = { 6, 7, 7 };
            for (int i = 0; i < fakeMinimum.Length; i++)
            {
                int count = LazyCaptureProbe.ScopeChecks.SparsePins[i];
                bool group = count >= fakeMinimum[i];
                Console.WriteLine("CAP-D{0}: fake Scope {1}/{2} {3}", 82 + i, count, fakeMinimum[i], group ? "PASS" : "FAIL");
                ok &= group;
            }
            Console.WriteLine("CAP-D85: direct oracle {0}", oracleResult == 0 ? "PASS" : "FAIL");
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Fake chart: {0} passed / {1} failed; fake Scope: {2} passed / {3} failed.",
                chartPassed, chartFailed, scopePassed, scopeFailed);
            Console.WriteLine("Synthetic only: not WPF, SciChart rendering, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "CAP-D78..D85 PASS" : "CAP-D78..D85 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D78..D85 ERROR: " + ex);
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
