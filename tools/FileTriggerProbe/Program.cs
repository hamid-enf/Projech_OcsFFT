using System;
using System.IO;
using Enf.OcsFFT.Core;

// Focused synthetic Core and source-extracted UI handlers with fake
// controls/dispatcher. Not a Windows/WPF, physical-board or full test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--emit-oracle") return FileTriggerProbe.TriggerOracle.Emit();
        if (args.Length != 0) { Console.Error.WriteLine("Usage: FileTriggerProbe [--emit-oracle]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-file-trigger-probe-" + Guid.NewGuid().ToString("N"));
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
            int pins = 0;
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [PASS] CAP-D3", StringComparison.Ordinal)) pins++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            Console.WriteLine("File-trigger Core pins: {0}; capture section: {1} passed / {2} failed; {3} other cases skipped.",
                pins, result.Passed, result.Failed, result.SkippedCases);
            if (pins < 55 || result.Failed != 0)
            {
                Console.WriteLine("Source-extracted fake Scope: skipped because Capture failed.");
                Console.WriteLine("CAP-D31..D37 FAIL");
                return 1;
            }
            int fakeFailed;
            int fakePassed = FileTriggerProbe.ScopeChecks.Run(scratch, out fakeFailed);
            if (fakePassed < 54 || fakeFailed != 0)
            {
                Console.WriteLine("CAP-D31..D37 FAIL");
                return 1;
            }
            Console.WriteLine("CAP-D31..D37 PASS");
            Console.WriteLine("Synthetic only: not WPF, a Windows build, a board, or the full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D31..D37 ERROR: " + ex);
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
