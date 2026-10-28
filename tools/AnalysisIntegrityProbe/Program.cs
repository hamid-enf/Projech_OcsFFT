using System;
using System.IO;
using Enf.OcsFFT.Core;

// Focused Windows-bench command for Core capture analysis integrity. This
// does not exercise WPF, the hardware, or the full self-test suite.
internal static class Program
{
    private static int Main()
    {
        int analysisChecks = 0;
        string scratch = null;
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            scratch = Path.Combine(Path.GetTempPath(), "enf-cap-a1-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(scratch) || File.Exists(scratch))
                throw new IOException("The private test directory already exists.");
            Directory.CreateDirectory(scratch);
            created = true;
            // Restrict the older capture-section fixtures to this process's
            // private directory too, never a user's permanent TEMP setting.
            Environment.SetEnvironmentVariable("TEMP", scratch);
            Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");

            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [PASS] CAP-A1:", StringComparison.Ordinal)) analysisChecks++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            if (result.Failed != 0 || analysisChecks < 33)
            {
                Console.WriteLine("CAP-A1 FAIL: {0} analysis checks passed; {1} capture assertions failed.",
                    analysisChecks, result.Failed);
                return 1;
            }
            Console.WriteLine("CAP-A1 PASS: {0} analysis checks; capture section {1} passed, {2} failed; {3} other cases skipped.",
                analysisChecks, result.Passed, result.Failed, result.SkippedCases);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-A1 ERROR: " + ex);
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
                catch (IOException) { Console.Error.WriteLine("CAP-A1: private scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("CAP-A1: private scratch cleanup failed: " + scratch); }
            }
        }
    }
}
