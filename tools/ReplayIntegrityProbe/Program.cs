using System;
using System.IO;
using Enf.OcsFFT.Core;

// One small command for the user's Windows bench. This runs the actual Core
// capture/session section, not WPF, hardware, or the full self-test suite.
internal static class Program
{
    private static int Main()
    {
        int replayChecks = 0;
        string scratch = null;
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            scratch = Path.Combine(Path.GetTempPath(), "enf-cap-r1-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(scratch) || File.Exists(scratch))
                throw new IOException("The private test directory already exists.");
            Directory.CreateDirectory(scratch);
            created = true;
            // Isolate the older capture-section fixtures too. This is only
            // this process's environment, never the user's permanent TEMP.
            Environment.SetEnvironmentVariable("TEMP", scratch);
            Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");

            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [PASS] CAP-R1:", StringComparison.Ordinal)) replayChecks++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            if (result.Failed != 0 || replayChecks < 25)
            {
                Console.WriteLine("CAP-R1 FAIL: {0} replay checks passed; {1} capture assertions failed.",
                    replayChecks, result.Failed);
                return 1;
            }
            Console.WriteLine("CAP-R1 PASS: {0} replay checks; capture section {1} passed, {2} failed; {3} other cases skipped.",
                replayChecks, result.Passed, result.Failed, result.SkippedCases);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-R1 ERROR: " + ex);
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
                catch (IOException) { Console.Error.WriteLine("CAP-R1: private scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("CAP-R1: private scratch cleanup failed: " + scratch); }
            }
        }
    }
}
