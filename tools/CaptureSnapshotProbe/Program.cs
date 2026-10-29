using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic capture readers and source-extracted handlers with fake controls.
// Not Windows/WPF, a board, an authenticated file or the full self-test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return ReaderOracle.Run();
        if (args.Length != 0) { Console.Error.WriteLine("Usage: CaptureSnapshotProbe [--oracle]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-snapshot-probe-" + Guid.NewGuid().ToString("N"));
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
                    if (line.StartsWith("  [PASS] CAP-D" + (46 + i) + ":", StringComparison.Ordinal))
                        corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] coreMinimum = { 4, 3, 4, 4, 10, 0, 0, 8 };
            int[] uiMinimum = { 0, 0, 0, 0, 0, 4, 6, 2 };
            int uiFailed = 0, uiPassed = 0;
            if (result.Failed == 0)
                uiPassed = LazyCaptureProbe.ScopeChecks.RunSnapshotCases(scratch, out uiFailed);
            else Console.WriteLine("Fake Scope skipped because the Capture section failed.");

            bool ok = result.Failed == 0 && uiFailed == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                int ui = LazyCaptureProbe.ScopeChecks.SnapshotPins[i];
                bool group = corePins[i] >= coreMinimum[i] && ui >= uiMinimum[i];
                Console.WriteLine("CAP-D{0}: Core {1}/{2}, fake Scope {3}/{4} {5}", 46 + i,
                    corePins[i], coreMinimum[i], ui, uiMinimum[i], group ? "PASS" : "FAIL");
                ok &= group;
            }
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Snapshot fake Scope: {0} passed / {1} failed.", uiPassed, uiFailed);
            Console.WriteLine("Synthetic only: not WPF, a Windows build, a board or the full self-test.");
            Console.WriteLine(ok ? "CAP-D46..D53 PASS" : "CAP-D46..D53 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D46..D53 ERROR: " + ex);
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
