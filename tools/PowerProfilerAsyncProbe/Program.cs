using System;
using System.IO;
using Enf.OcsFFT.Core;

// Real Core plus extracted methods, synthetic controls and a fake dispatcher.
// This is not WPF, SciChart, Windows, a device or metrology.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PowerProfilerAsyncProbe"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-profiler-async-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP"), oldTmp = Environment.GetEnvironmentVariable("TMP"),
            oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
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
            int[] minimum = { 25, 18, 11, 20, 26, 9, 14, 30 };
            int total = 0, failures = 0;
            for (int group = 1; group <= 8; group++)
            {
                int failed;
                int passed = group == 1 ? ProfilerAsyncCoreChecks.Run(out failed)
                    : group == 2 ? ProfilerChartChecks.Run(out failed)
                    : ProfilerWindowChecks.RunAsync(group, scratch, out failed);
                Console.WriteLine("PROF-A{0}: {1} passed / {2} failed", group, passed, failed);
                total += passed; failures += failed;
                if (passed < minimum[group - 1])
                {
                    failures++;
                    Console.WriteLine("  [FAIL] PROF-A{0} did not run its minimum of {1} checks.", group, minimum[group - 1]);
                }
            }
            SelfTestResult power = SelfTest.RunAll(delegate(string line)
            { if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line); }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.",
                power.Passed, power.Failed, power.SkippedCases);
            failures += power.Failed;
            if (power.Passed < 140) { failures++; Console.WriteLine("  [FAIL] Power section ran fewer than 140 checks."); }
            bool ok = failures == 0 && total >= 153;
            Console.WriteLine(ok ? "PROF-A1..A8 PASS ({0} synthetic checks)" : "PROF-A1..A8 FAIL ({0} checks passed)", total);
            Console.WriteLine("Synthetic only: no real WPF/Windows build, chart, device, calibration or full self-test.");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("PROF-A1..A8 ERROR: " + ex);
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
