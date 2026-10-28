using System;
using System.IO;
using Enf.OcsFFT.Core;

// Focused Windows-bench command for Core Live MSO numeric integrity. This
// does not exercise WPF, the hardware, or the full self-test suite.
internal static class Program
{
    private static int Main()
    {
        int msoChecks = 0;
        string scratch = null;
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            scratch = Path.Combine(Path.GetTempPath(), "enf-cap-m6-" + Guid.NewGuid().ToString("N"));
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
                if (line.StartsWith("  [PASS] CAP-M6:", StringComparison.Ordinal)) msoChecks++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            if (result.Failed != 0 || msoChecks < 80)
            {
                Console.WriteLine("CAP-M6 FAIL: {0} MSO checks passed; {1} capture assertions failed.",
                    msoChecks, result.Failed);
                return 1;
            }
            Console.WriteLine("CAP-M6 PASS: {0} MSO checks; capture section {1} passed, {2} failed; {3} other cases skipped.",
                msoChecks, result.Passed, result.Failed, result.SkippedCases);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-M6 ERROR: " + ex);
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
                catch (IOException) { Console.Error.WriteLine("CAP-M6: private scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("CAP-M6: private scratch cleanup failed: " + scratch); }
            }
        }
    }
}
