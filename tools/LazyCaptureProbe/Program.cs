using System;
using System.IO;
using Enf.OcsFFT.Core;

// Targeted synthetic Core tests and source-extracted handlers with fake
// controls. This is NOT the full suite, Windows/WPF, a physical capture,
// or a verification that a file or acquisition was continuous.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--emit-maps") return MappingOracle.Emit();
        if (args.Length != 0) { Console.Error.WriteLine("Usage: LazyCaptureProbe [--emit-maps]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-lazy-probe-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            // The older capture-section tests use Path.GetTempPath(). Keep
            // their fixtures in this process's private directory only.
            Environment.SetEnvironmentVariable("TEMP", scratch);
            Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");

            int corePins = 0;
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [PASS] CAP-D21:", StringComparison.Ordinal)
                    || line.StartsWith("  [PASS] CAP-D22:", StringComparison.Ordinal)
                    || line.StartsWith("  [PASS] CAP-D26:", StringComparison.Ordinal)) corePins++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            Console.WriteLine("Lazy Core pins: {0}; capture section: {1} passed / {2} failed; {3} other cases skipped.",
                corePins, result.Passed, result.Failed, result.SkippedCases);
            if (corePins < 35 || result.Failed != 0)
            {
                // Do not run the fake UI against a Core already known to be
                // broken: unexpected callbacks could contaminate later tests.
                Console.WriteLine("Source-extracted fake Scope: skipped because Capture failed.");
                Console.WriteLine("CAP-D21..D30 FAIL");
                return 1;
            }
            int fakeFailed;
            int fakePassed = LazyCaptureProbe.ScopeChecks.Run(scratch, out fakeFailed);
            Console.WriteLine("Source-extracted fake Scope: {0} passed / {1} failed.", fakePassed, fakeFailed);
            if (fakePassed < 101 || fakeFailed != 0)
            {
                Console.WriteLine("CAP-D21..D30 FAIL");
                return 1;
            }
            Console.WriteLine("CAP-D21..D30 PASS");
            Console.WriteLine("Synthetic only: not WPF, a Windows build, a board or the full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D21..D30 ERROR: " + ex);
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
