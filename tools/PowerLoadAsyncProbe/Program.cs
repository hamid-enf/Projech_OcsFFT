using System;
using System.IO;
using Enf.OcsFFT.Core;

// Uses the actual Core and product-extracted handlers with fake controls and a
// synthetic dispatcher. It is not WPF, a Windows build, hardware or metrology.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PowerLoadAsyncProbe"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-power-load-" + Guid.NewGuid().ToString("N"));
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

            int[] minimum = { 12, 12, 8, 16, 12, 18, 10, 30 };
            int total = 0, failures = 0;
            for (int group = 1; group <= 8; group++)
            {
                int failed;
                int passed = group == 1 ? PowerLoadCoreCases.Run(scratch, out failed)
                    : PowerWindowChecks.RunLoadAsync(group, scratch, out failed);
                Console.WriteLine("LOAD-A{0}: {1} passed / {2} failed", group, passed, failed);
                total += passed; failures += failed;
                if (passed < minimum[group - 1])
                {
                    failures++;
                    Console.WriteLine("  [FAIL] LOAD-A{0} did not run its minimum of {1} checks.", group, minimum[group - 1]);
                }
            }
            SelfTestResult power = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.",
                power.Passed, power.Failed, power.SkippedCases);
            failures += power.Failed;
            if (power.Passed < 132) { failures++; Console.WriteLine("  [FAIL] Power section ran fewer than 132 checks."); }
            bool ok = failures == 0 && total >= 118;
            Console.WriteLine(ok ? "LOAD-A1..A8 PASS ({0} synthetic checks)" : "LOAD-A1..A8 FAIL ({0} checks passed)", total);
            Console.WriteLine("Synthetic only: no real WPF/Windows build, hardware, physical alignment, calibration or full self-test.");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("LOAD-A1..A8 ERROR: " + ex);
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
